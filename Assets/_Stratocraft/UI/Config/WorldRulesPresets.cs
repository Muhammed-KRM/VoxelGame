#nullable enable
using System;

namespace Stratocraft.UI.Config
{
    /// <summary>
    /// DOK1 Bolum 3.2: 5 hazir onayar (Gercekci, Standart, Rahat, Hardcore, Yaratici)
    /// ve elle degistirilen tek bir kaydiricida otomatik Ozel algilayicisi.
    /// </summary>
    public static class WorldRulesPresets
    {
        private static readonly WorldPresetKind[] StandardPresets =
        {
            WorldPresetKind.Gercekci,
            WorldPresetKind.Standart,
            WorldPresetKind.Rahat,
            WorldPresetKind.Hardcore,
            WorldPresetKind.Yaratici
        };

        public static WorldRulesConfig CreatePreset(WorldPresetKind preset, string? worldName = null, int? seed = null)
        {
            var cfg = new WorldRulesConfig();
            ApplyPreset(cfg, preset, preserveIdentityFields: false);
            if (!string.IsNullOrWhiteSpace(worldName))
            {
                cfg.WorldDisplayName = worldName!.Trim();
            }

            if (seed.HasValue)
            {
                cfg.WorldSeed = seed.Value;
            }

            cfg.ClampAndValidate();
            return cfg;
        }

        public static void ApplyPreset(WorldRulesConfig target, WorldPresetKind preset, bool preserveIdentityFields = true)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            string prevName = target.WorldDisplayName;
            int prevSeed = target.WorldSeed;
            IslandScaleKind prevScale = target.IslandScale;
            float prevWorldSizeKm = target.WorldSizeKm;
            float prevBiomScale = target.BiomScale;
            StartingSeasonKind prevSeason = target.StartingSeason;

            if (preset == WorldPresetKind.Ozel)
            {
                target.ActivePreset = WorldPresetKind.Ozel;
                target.ClampAndValidate();
                return;
            }

            // Taban degerler (Gercekci — Anayasa varsayilani)
            target.ActivePreset = preset;
            target.GlobalClimateTempOffsetC = 0.0f;
            target.DayNightCycleMinutes = 30.0f;
            target.AllowHostTimeScaleControl = true;
            target.ResourceAbundanceMultiplier = 1.00f;
            target.ResourceRespawnMultiplier = 1.00f;

            target.EnableEnvironmentalEffects = true;
            target.CalorieDrainMultiplier = 1.00f;
            target.ThirstDrainMultiplier = 1.00f;
            target.BodyTempSensitivityMultiplier = 1.00f;
            target.FoodSpoilageMultiplier = 1.00f;
            target.RainSpoilageMultiplier = 1.00f;
            target.StartingHp = 100;
            target.StaminaDrainMultiplier = 1.00f;
            target.ToolDurabilityLossMultiplier = 1.00f;
            target.NaturalHealthRegenMultiplier = 1.00f;

            target.StructuralCollapseMode = CollapseRuleMode.TamFizik;
            target.StructuralLoadStrengthMultiplier = 1.00f;
            target.MortarAndConcreteCuringMultiplier = 1.00f;
            target.EnableRainBinderSpoilage = true;
            target.CarryWeightCapacityMultiplier = 1.00f;
            target.EncumbranceEnabled = true;
            target.MiningAndBuildSpeedMultiplier = 1.00f;
            target.BuildResourceMultiplier = 1.00f;
            target.OfflineDecayEnabled = true;
            target.AllowCustomAnvilWeaponDesign = true;

            target.GlobalDisasterFrequencyMultiplier = 1.00f;
            target.GlobalDisasterDamageMultiplier = 1.00f;
            target.BloodMoonIntervalDays = 3;
            target.EnableDisasterTitans = true;
            target.TitanSgpScaleMultiplier = 1.00f;
            target.ExtremeWeatherFrequencyMultiplier = 1.00f;

            target.CombatDifficultySubPreset = 2; // Normal
            target.CreatureAggressionMultiplier = 1.00f;
            target.CreatureHealthMultiplier = 1.00f;
            target.CreatureDamageMultiplier = 1.00f;
            target.PlayerCombatDamageMultiplier = 1.00f;
            target.FriendlyFire = false;
            target.SingleplayerDungeonBossHpCap = 1.30f;
            target.EnableLimbSeveranceAndRegionalDamage = true;
            target.PetTamingAndIncubationMultiplier = 1.00f;

            target.PvpMode = PvpRuleMode.YalnizcaKlanSavasi;
            target.DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
            target.OfflineRaidShieldEnabled = true;
            target.OfflineClanShieldHours = 48;
            target.OfflineSleeperMode = OfflineSleeperRuleMode.KaliciKorumali;
            target.MaxClanMembers = 25;
            target.ClanTerritoryBudgetMultiplier = 1.00f;
            target.SiegePrepMinutes = 5;
            target.SiegeActiveMinutes = 60;
            target.PetCapMode = PetCapRuleMode.Sinirsiz;
            target.HardcorePermadeath = false;

            switch (preset)
            {
                case WorldPresetKind.Gercekci:
                    // Yukaridaki Anayasa varsayilanlari birebir gecerli
                    break;

                case WorldPresetKind.Standart:
                    target.CalorieDrainMultiplier = 0.80f;
                    target.ThirstDrainMultiplier = 0.80f;
                    target.BodyTempSensitivityMultiplier = 0.80f;
                    target.FoodSpoilageMultiplier = 0.80f;
                    target.RainSpoilageMultiplier = 0.80f;
                    target.StaminaDrainMultiplier = 0.85f;
                    target.ToolDurabilityLossMultiplier = 0.85f;
                    target.NaturalHealthRegenMultiplier = 1.20f;

                    target.StructuralCollapseMode = CollapseRuleMode.TamFizik;
                    target.StructuralLoadStrengthMultiplier = 1.25f;
                    target.MortarAndConcreteCuringMultiplier = 0.65f;
                    target.EnableRainBinderSpoilage = true;
                    target.CarryWeightCapacityMultiplier = 1.25f;
                    target.MiningAndBuildSpeedMultiplier = 1.25f;
                    target.BuildResourceMultiplier = 0.90f;

                    target.GlobalDisasterFrequencyMultiplier = 0.85f;
                    target.GlobalDisasterDamageMultiplier = 0.85f;
                    target.BloodMoonIntervalDays = 4;
                    target.ExtremeWeatherFrequencyMultiplier = 0.85f;

                    target.CombatDifficultySubPreset = 2;
                    target.CreatureAggressionMultiplier = 0.90f;
                    target.CreatureHealthMultiplier = 0.90f;
                    target.CreatureDamageMultiplier = 0.85f;
                    target.PlayerCombatDamageMultiplier = 1.10f;
                    target.PetTamingAndIncubationMultiplier = 1.25f;

                    target.DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
                    target.OfflineClanShieldHours = 72;
                    break;

                case WorldPresetKind.Rahat:
                    target.ResourceAbundanceMultiplier = 1.75f;
                    target.ResourceRespawnMultiplier = 1.75f;

                    target.CalorieDrainMultiplier = 0.40f;
                    target.ThirstDrainMultiplier = 0.40f;
                    target.BodyTempSensitivityMultiplier = 0.40f;
                    target.FoodSpoilageMultiplier = 0.35f;
                    target.RainSpoilageMultiplier = 0.00f;
                    target.StartingHp = 150;
                    target.StaminaDrainMultiplier = 0.50f;
                    target.ToolDurabilityLossMultiplier = 0.50f;
                    target.NaturalHealthRegenMultiplier = 1.75f;

                    target.StructuralCollapseMode = CollapseRuleMode.Esnek;
                    target.StructuralLoadStrengthMultiplier = 2.00f;
                    target.MortarAndConcreteCuringMultiplier = 0.25f;
                    target.EnableRainBinderSpoilage = false;
                    target.CarryWeightCapacityMultiplier = 2.00f;
                    target.EncumbranceEnabled = false;
                    target.MiningAndBuildSpeedMultiplier = 2.00f;
                    target.BuildResourceMultiplier = 0.65f;
                    target.OfflineDecayEnabled = false;

                    target.GlobalDisasterFrequencyMultiplier = 0.40f;
                    target.GlobalDisasterDamageMultiplier = 0.50f;
                    target.BloodMoonIntervalDays = 7;
                    target.ExtremeWeatherFrequencyMultiplier = 0.45f;

                    target.CombatDifficultySubPreset = 1; // Kolay
                    target.CreatureAggressionMultiplier = 0.50f;
                    target.CreatureHealthMultiplier = 0.70f;
                    target.CreatureDamageMultiplier = 0.50f;
                    target.PlayerCombatDamageMultiplier = 1.35f;
                    target.EnableLimbSeveranceAndRegionalDamage = false;
                    target.PetTamingAndIncubationMultiplier = 2.00f;

                    target.PvpMode = PvpRuleMode.Kapali;
                    target.DeathLootMode = DeathLootRuleMode.Mod3EsyaKorunur;
                    target.OfflineClanShieldHours = 120;
                    target.OfflineSleeperMode = OfflineSleeperRuleMode.YokOlur;
                    break;

                case WorldPresetKind.Hardcore:
                    target.ResourceAbundanceMultiplier = 0.75f;
                    target.ResourceRespawnMultiplier = 0.75f;

                    target.CalorieDrainMultiplier = 1.35f;
                    target.ThirstDrainMultiplier = 1.35f;
                    target.BodyTempSensitivityMultiplier = 1.35f;
                    target.FoodSpoilageMultiplier = 1.35f;
                    target.RainSpoilageMultiplier = 1.50f;
                    target.StartingHp = 100;
                    target.StaminaDrainMultiplier = 1.25f;
                    target.ToolDurabilityLossMultiplier = 1.35f;
                    target.NaturalHealthRegenMultiplier = 0.65f;

                    target.StructuralCollapseMode = CollapseRuleMode.TamFizik;
                    target.StructuralLoadStrengthMultiplier = 0.85f;
                    target.MortarAndConcreteCuringMultiplier = 1.25f;
                    target.EnableRainBinderSpoilage = true;
                    target.CarryWeightCapacityMultiplier = 0.85f;
                    target.EncumbranceEnabled = true;
                    target.MiningAndBuildSpeedMultiplier = 0.90f;
                    target.BuildResourceMultiplier = 1.25f;
                    target.OfflineDecayEnabled = true;

                    target.GlobalDisasterFrequencyMultiplier = 1.50f;
                    target.GlobalDisasterDamageMultiplier = 1.50f;
                    target.BloodMoonIntervalDays = 2;
                    target.TitanSgpScaleMultiplier = 1.50f;
                    target.ExtremeWeatherFrequencyMultiplier = 1.50f;

                    target.CombatDifficultySubPreset = 4; // Kabus
                    target.CreatureAggressionMultiplier = 1.50f;
                    target.CreatureHealthMultiplier = 1.50f;
                    target.CreatureDamageMultiplier = 1.60f;
                    target.PlayerCombatDamageMultiplier = 0.90f;
                    target.FriendlyFire = true;
                    target.SingleplayerDungeonBossHpCap = 1.60f;

                    target.PvpMode = PvpRuleMode.TamPvp;
                    target.DeathLootMode = DeathLootRuleMode.Mod2TamYagma;
                    target.OfflineRaidShieldEnabled = true;
                    target.OfflineClanShieldHours = 24;
                    target.OfflineSleeperMode = OfflineSleeperRuleMode.KaliciYagmalanabilir;
                    target.HardcorePermadeath = true;
                    break;

                case WorldPresetKind.Yaratici:
                    target.ResourceAbundanceMultiplier = 5.00f;
                    target.ResourceRespawnMultiplier = 5.00f;

                    target.EnableEnvironmentalEffects = false;
                    target.CalorieDrainMultiplier = 0.00f;
                    target.ThirstDrainMultiplier = 0.00f;
                    target.BodyTempSensitivityMultiplier = 0.00f;
                    target.FoodSpoilageMultiplier = 0.00f;
                    target.RainSpoilageMultiplier = 0.00f;
                    target.StartingHp = 500;
                    target.StaminaDrainMultiplier = 0.00f;
                    target.ToolDurabilityLossMultiplier = 0.00f;
                    target.NaturalHealthRegenMultiplier = 3.00f;

                    target.StructuralCollapseMode = CollapseRuleMode.Kapali;
                    target.StructuralLoadStrengthMultiplier = 3.00f;
                    target.MortarAndConcreteCuringMultiplier = 0.05f;
                    target.EnableRainBinderSpoilage = false;
                    target.CarryWeightCapacityMultiplier = 5.00f;
                    target.EncumbranceEnabled = false;
                    target.MiningAndBuildSpeedMultiplier = 5.00f;
                    target.BuildResourceMultiplier = 0.25f;
                    target.OfflineDecayEnabled = false;

                    target.GlobalDisasterFrequencyMultiplier = 0.00f;
                    target.GlobalDisasterDamageMultiplier = 0.25f;
                    target.BloodMoonIntervalDays = 0;
                    target.EnableDisasterTitans = false;
                    target.ExtremeWeatherFrequencyMultiplier = 0.00f;

                    target.CombatDifficultySubPreset = 0; // Bariscil
                    target.CreatureAggressionMultiplier = 0.00f;
                    target.CreatureHealthMultiplier = 0.50f;
                    target.CreatureDamageMultiplier = 0.00f;
                    target.PlayerCombatDamageMultiplier = 3.00f;
                    target.EnableLimbSeveranceAndRegionalDamage = false;
                    target.PetTamingAndIncubationMultiplier = 5.00f;

                    target.PvpMode = PvpRuleMode.Kapali;
                    target.DeathLootMode = DeathLootRuleMode.Mod3EsyaKorunur;
                    target.OfflineRaidShieldEnabled = true;
                    target.OfflineClanShieldHours = 168;
                    target.OfflineSleeperMode = OfflineSleeperRuleMode.YokOlur;
                    target.HardcorePermadeath = false;
                    break;
            }

            if (preserveIdentityFields)
            {
                target.WorldDisplayName = prevName;
                target.WorldSeed = prevSeed;
                target.IslandScale = prevScale;
                target.WorldSizeKm = prevWorldSizeKm;
                target.BiomScale = prevBiomScale;
                target.StartingSeason = prevSeason;
            }

            target.ClampAndValidate();
        }

        public static void ApplyCombatDifficultySubPreset(WorldRulesConfig target, int subPreset)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            int clamped = subPreset < 0 ? 0 : (subPreset > 4 ? 4 : subPreset);
            target.CombatDifficultySubPreset = clamped;
            switch (clamped)
            {
                case 0: // Bariscil
                    target.CreatureAggressionMultiplier = 0.00f;
                    target.CreatureHealthMultiplier = 0.65f;
                    target.CreatureDamageMultiplier = 0.00f;
                    break;
                case 1: // Kolay
                    target.CreatureAggressionMultiplier = 0.70f;
                    target.CreatureHealthMultiplier = 0.75f;
                    target.CreatureDamageMultiplier = 0.60f;
                    break;
                case 2: // Normal
                    target.CreatureAggressionMultiplier = 1.00f;
                    target.CreatureHealthMultiplier = 1.00f;
                    target.CreatureDamageMultiplier = 1.00f;
                    break;
                case 3: // Zor
                    target.CreatureAggressionMultiplier = 1.45f;
                    target.CreatureHealthMultiplier = 1.50f;
                    target.CreatureDamageMultiplier = 1.50f;
                    break;
                case 4: // Kabus
                    target.CreatureAggressionMultiplier = 2.00f;
                    target.CreatureHealthMultiplier = 2.25f;
                    target.CreatureDamageMultiplier = 2.20f;
                    break;
            }

            target.ActivePreset = DetectMatchingPreset(target);
            target.ClampAndValidate();
        }

        public static WorldPresetKind DetectMatchingPreset(WorldRulesConfig rules)
        {
            if (rules == null)
            {
                return WorldPresetKind.Ozel;
            }

            for (int i = 0; i < StandardPresets.Length; i++)
            {
                WorldPresetKind candidate = StandardPresets[i];
                WorldRulesConfig template = CreatePreset(candidate);
                if (MatchesRuleParameters(rules, template))
                {
                    return candidate;
                }
            }

            return WorldPresetKind.Ozel;
        }

        private static bool MatchesRuleParameters(WorldRulesConfig a, WorldRulesConfig b)
        {
            return Approx(a.GlobalClimateTempOffsetC, b.GlobalClimateTempOffsetC) &&
                   Approx(a.DayNightCycleMinutes, b.DayNightCycleMinutes) &&
                   a.AllowHostTimeScaleControl == b.AllowHostTimeScaleControl &&
                   Approx(a.ResourceAbundanceMultiplier, b.ResourceAbundanceMultiplier) &&
                   Approx(a.ResourceRespawnMultiplier, b.ResourceRespawnMultiplier) &&
                   a.EnableEnvironmentalEffects == b.EnableEnvironmentalEffects &&
                   Approx(a.CalorieDrainMultiplier, b.CalorieDrainMultiplier) &&
                   Approx(a.ThirstDrainMultiplier, b.ThirstDrainMultiplier) &&
                   Approx(a.BodyTempSensitivityMultiplier, b.BodyTempSensitivityMultiplier) &&
                   Approx(a.FoodSpoilageMultiplier, b.FoodSpoilageMultiplier) &&
                   Approx(a.RainSpoilageMultiplier, b.RainSpoilageMultiplier) &&
                   a.StartingHp == b.StartingHp &&
                   Approx(a.StaminaDrainMultiplier, b.StaminaDrainMultiplier) &&
                   Approx(a.ToolDurabilityLossMultiplier, b.ToolDurabilityLossMultiplier) &&
                   Approx(a.NaturalHealthRegenMultiplier, b.NaturalHealthRegenMultiplier) &&
                   a.StructuralCollapseMode == b.StructuralCollapseMode &&
                   Approx(a.StructuralLoadStrengthMultiplier, b.StructuralLoadStrengthMultiplier) &&
                   Approx(a.MortarAndConcreteCuringMultiplier, b.MortarAndConcreteCuringMultiplier) &&
                   a.EnableRainBinderSpoilage == b.EnableRainBinderSpoilage &&
                   Approx(a.CarryWeightCapacityMultiplier, b.CarryWeightCapacityMultiplier) &&
                   a.EncumbranceEnabled == b.EncumbranceEnabled &&
                   Approx(a.MiningAndBuildSpeedMultiplier, b.MiningAndBuildSpeedMultiplier) &&
                   Approx(a.BuildResourceMultiplier, b.BuildResourceMultiplier) &&
                   a.OfflineDecayEnabled == b.OfflineDecayEnabled &&
                   a.AllowCustomAnvilWeaponDesign == b.AllowCustomAnvilWeaponDesign &&
                   Approx(a.GlobalDisasterFrequencyMultiplier, b.GlobalDisasterFrequencyMultiplier) &&
                   Approx(a.GlobalDisasterDamageMultiplier, b.GlobalDisasterDamageMultiplier) &&
                   a.BloodMoonIntervalDays == b.BloodMoonIntervalDays &&
                   a.EnableDisasterTitans == b.EnableDisasterTitans &&
                   Approx(a.TitanSgpScaleMultiplier, b.TitanSgpScaleMultiplier) &&
                   Approx(a.ExtremeWeatherFrequencyMultiplier, b.ExtremeWeatherFrequencyMultiplier) &&
                   a.CombatDifficultySubPreset == b.CombatDifficultySubPreset &&
                   Approx(a.CreatureAggressionMultiplier, b.CreatureAggressionMultiplier) &&
                   Approx(a.CreatureHealthMultiplier, b.CreatureHealthMultiplier) &&
                   Approx(a.CreatureDamageMultiplier, b.CreatureDamageMultiplier) &&
                   Approx(a.PlayerCombatDamageMultiplier, b.PlayerCombatDamageMultiplier) &&
                   a.FriendlyFire == b.FriendlyFire &&
                   Approx(a.SingleplayerDungeonBossHpCap, b.SingleplayerDungeonBossHpCap) &&
                   a.EnableLimbSeveranceAndRegionalDamage == b.EnableLimbSeveranceAndRegionalDamage &&
                   Approx(a.PetTamingAndIncubationMultiplier, b.PetTamingAndIncubationMultiplier) &&
                   a.PvpMode == b.PvpMode &&
                   a.DeathLootMode == b.DeathLootMode &&
                   a.OfflineRaidShieldEnabled == b.OfflineRaidShieldEnabled &&
                   a.OfflineClanShieldHours == b.OfflineClanShieldHours &&
                   a.OfflineSleeperMode == b.OfflineSleeperMode &&
                   a.MaxClanMembers == b.MaxClanMembers &&
                   Approx(a.ClanTerritoryBudgetMultiplier, b.ClanTerritoryBudgetMultiplier) &&
                   a.SiegePrepMinutes == b.SiegePrepMinutes &&
                   a.SiegeActiveMinutes == b.SiegeActiveMinutes &&
                   a.PetCapMode == b.PetCapMode &&
                   a.HardcorePermadeath == b.HardcorePermadeath;
        }

        private static bool Approx(float x, float y)
        {
            return Math.Abs(x - y) <= 0.0015f;
        }
    }
}
