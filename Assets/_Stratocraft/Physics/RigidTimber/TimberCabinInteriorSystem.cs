#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;

namespace Stratocraft.Physics.RigidTimber
{
    public enum TimberInteriorCraftKind : byte
    {
        WoodPlanks4 = 0,
        HingedWoodDoor = 1,
        WindowShutter = 2,
        BedFrame = 3,
        StorageChest = 4,
        TableAndBench = 5,
        WallTorchSconce = 6,
        WeaponRack = 7,
        WoodenPulleyWheel = 8,
        StairFlightKit = 9,
        MortarMixingTrough = 10,
        FirewoodDryingRack = 11,
        HearthPotAndDryingPole = 12,
        RainWaterBarrel = 13,
        PantryShelfAndJars = 14,
        WovenRugAndHideMat = 15,
        RootCellarTrapdoor = 16,
        OilTallowLamp = 17,
        StairRailingSegment = 18,
        MechanicalSawmill = 19
    }

    public readonly struct TimberInteriorRecipe
    {
        public readonly TimberInteriorCraftKind Kind;
        public readonly ModContentId ProductContentId;
        public readonly ModContentId RecipeContentId;
        public readonly string DisplayName;
        public readonly int RequiredOakLogs;
        public readonly int RequiredPlanks;
        public readonly int RequiredSticks;
        public readonly int RequiredFiber;
        public readonly int RequiredFasteners;
        public readonly bool RequiresHammerOrAxe;
        public readonly int RequiredAxeStrikes;

        public TimberInteriorRecipe(
            TimberInteriorCraftKind kind,
            string displayName,
            int oakLogs,
            int planks,
            int sticks,
            int fiber,
            int strikes,
            int fasteners = 0,
            bool requiresHammerOrAxe = true,
            string canonicalProductPath = "",
            string canonicalRecipePath = "")
        {
            Kind = kind;
            ProductContentId = string.IsNullOrEmpty(canonicalProductPath)
                ? default
                : ModContentId.Create(ModContentId.DefaultNamespace, canonicalProductPath);
            RecipeContentId = string.IsNullOrEmpty(canonicalRecipePath)
                ? default
                : ModContentId.Create(ModContentId.DefaultNamespace, canonicalRecipePath);
            DisplayName = displayName;
            RequiredOakLogs = oakLogs;
            RequiredPlanks = planks;
            RequiredSticks = sticks;
            RequiredFiber = fiber;
            RequiredFasteners = fasteners;
            RequiresHammerOrAxe = requiresHammerOrAxe;
            RequiredAxeStrikes = strikes;
        }
    }

    /// <summary>
    /// Asama 2: Kütük ev içi yalıtım (Chinking), kapalı oda sızdırmazlığı (SealFactor),
    /// şömine/baca ısınması & duman/O2 kontrolü ve Bıçkı Sehpası (Sawhorse) basit marangozluk tarifleri.
    /// </summary>
    public struct CabinInteriorThermalState
    {
        public int TotalWallLogs;
        public int ChinkedWallLogs;
        public int TotalOpenings;
        public int ClosedDoorsOrShutters;
        public byte HasRoofOverhead;
        public byte HasLitFireplace;
        public byte HasRoofChimneyFlue;
        public float SealFactor01;          // 0.0 .. 1.0 (>= 0.70 -> EnclosedRoom!)
        public float IndoorTempDeltaC;      // Disaridan kac derece daha sicak
        public byte SmokeHazardWarning;     // 1 ise: kapali odada bacasiz ates -> CO/O2 uyarisi!
        public bool IsEnclosedWarmRoom => HasRoofOverhead != 0 && SealFactor01 >= 0.70f;
    }

    /// <summary>
    /// Gercekci baca hava cekisi (Stack Draft), yanma oksijeni (O2) ve duman geri tepme durumu (0 GC).
    /// Baca cikisi veya ocak hava girisi tikanirsa duman odaya dolup O2 tukenir ve ates bogulup soner.
    /// </summary>
    public struct ChimneyCombustionState
    {
        public float Oxygen01;           // 1.0 = temiz hava; <= 0.12 = ates bogulup soner!
        public float StackDraft01;       // 0.0 .. 1.0 yukari baca cekis gucu
        public float IndoorSmoke01;      // 0.0 .. 1.0 tikanma nedeniyle iceri tepen duman yogunlugu
        public byte HasAirIntake;        // 1 = ocak onunde temiz hava girisi var
        public byte HasClearExhaust;     // 1 = baca ust cikis delikleri dis havaya acik
        public byte ExtinguishedByChoke; // 1 = bu adimda bogulma sonucu sondu
    }

    public static class TimberCabinInteriorSystem
    {
        public static readonly TimberInteriorRecipe[] SawhorseRecipes =
        {
            new(TimberInteriorCraftKind.WoodPlanks4,          "Kalas Biç/Yar (İlkel:2 | Testere:4 | Hızar:6)", oakLogs: 1, planks: 0, sticks: 0, fiber: 0, strikes: 2, fasteners: 0, requiresHammerOrAxe: true,  canonicalProductPath: "wood_plank",                          canonicalRecipePath: "recipe_wood_plank_from_oak_log"),
            new(TimberInteriorCraftKind.HingedWoodDoor,       "Menteşeli Ahşap Kapı",                         oakLogs: 0, planks: 4, sticks: 2, fiber: 2, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_hinged_wood_door",            canonicalRecipePath: "recipe_fixture_hinged_wood_door"),
            new(TimberInteriorCraftKind.WindowShutter,        "Ahşap Pencere Kepengi",                        oakLogs: 0, planks: 2, sticks: 1, fiber: 1, strikes: 1, fasteners: 2, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_window_shutter",              canonicalRecipePath: "recipe_fixture_window_shutter"),
            new(TimberInteriorCraftKind.BedFrame,             "Ahşap Yatak (SpawnPoint)",                     oakLogs: 0, planks: 4, sticks: 2, fiber: 4, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_bed_frame",                   canonicalRecipePath: "recipe_fixture_bed_frame"),
            new(TimberInteriorCraftKind.StorageChest,         "Ahşap Sandık (16 Yuva)",                       oakLogs: 0, planks: 6, sticks: 0, fiber: 2, strikes: 2, fasteners: 6, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_storage_chest",               canonicalRecipePath: "recipe_fixture_storage_chest"),
            new(TimberInteriorCraftKind.TableAndBench,        "Ahşap Masa & Bank",                            oakLogs: 1, planks: 3, sticks: 2, fiber: 0, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_table_and_bench",             canonicalRecipePath: "recipe_fixture_table_and_bench"),
            new(TimberInteriorCraftKind.WallTorchSconce,      "Duvar Meşale Askısı",                          oakLogs: 0, planks: 0, sticks: 3, fiber: 1, strikes: 1, fasteners: 1, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_wall_torch_sconce",           canonicalRecipePath: "recipe_fixture_wall_torch_sconce"),
            new(TimberInteriorCraftKind.WeaponRack,           "Duvar Alet / Silah Rafı",                      oakLogs: 0, planks: 2, sticks: 2, fiber: 0, strikes: 1, fasteners: 2, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_weapon_rack",                 canonicalRecipePath: "recipe_fixture_weapon_rack"),
            new(TimberInteriorCraftKind.WoodenPulleyWheel,    "Ahşap Makara Çarkı (Vinç)",                    oakLogs: 1, planks: 0, sticks: 2, fiber: 2, strikes: 2, fasteners: 2, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_wooden_pulley_wheel",         canonicalRecipePath: "recipe_fixture_wooden_pulley_wheel"),
            new(TimberInteriorCraftKind.StairFlightKit,       "Kat Merdiveni Kiti (13 Basamak)",              oakLogs: 0, planks: 6, sticks: 2, fiber: 2, strikes: 2, fasteners: 8, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_stair_flight_kit",            canonicalRecipePath: "recipe_fixture_stair_flight_kit"),
            new(TimberInteriorCraftKind.MortarMixingTrough,   "Ahşap Harç Teknesi (Kil Sıva)",                oakLogs: 1, planks: 3, sticks: 2, fiber: 1, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_mortar_mixing_trough",        canonicalRecipePath: "recipe_fixture_mortar_mixing_trough"),
            new(TimberInteriorCraftKind.FirewoodDryingRack,   "Şömine Yanı Odun Kurutma Rafı",                oakLogs: 0, planks: 2, sticks: 4, fiber: 1, strikes: 1, fasteners: 2, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_firewood_drying_rack",        canonicalRecipePath: "recipe_fixture_firewood_drying_rack"),
            new(TimberInteriorCraftKind.HearthPotAndDryingPole,"Ocak Kazanı & Kurutma Sırığı",                oakLogs: 0, planks: 0, sticks: 3, fiber: 2, strikes: 1, fasteners: 2, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_hearth_pot_and_drying_pole",  canonicalRecipePath: "recipe_fixture_hearth_pot_and_drying_pole"),
            new(TimberInteriorCraftKind.RainWaterBarrel,      "Çemberli Yağmur Suyu Fıçısı",                  oakLogs: 0, planks: 5, sticks: 2, fiber: 2, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_rain_water_barrel",           canonicalRecipePath: "recipe_fixture_rain_water_barrel"),
            new(TimberInteriorCraftKind.PantryShelfAndJars,   "Kiler Rafı & Toprak Küpler",                   oakLogs: 0, planks: 3, sticks: 2, fiber: 1, strikes: 1, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_pantry_shelf_and_jars",       canonicalRecipePath: "recipe_fixture_pantry_shelf_and_jars"),
            new(TimberInteriorCraftKind.WovenRugAndHideMat,   "Hasır / Post Zemin Halısı",                    oakLogs: 0, planks: 0, sticks: 0, fiber: 6, strikes: 1, fasteners: 0, requiresHammerOrAxe: false, canonicalProductPath: "fixture_woven_rug_and_hide_mat",      canonicalRecipePath: "recipe_fixture_woven_rug_and_hide_mat"),
            new(TimberInteriorCraftKind.RootCellarTrapdoor,   "Zemin Altı Kiler Kapağı",                      oakLogs: 0, planks: 4, sticks: 2, fiber: 2, strikes: 2, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_root_cellar_trapdoor",        canonicalRecipePath: "recipe_fixture_root_cellar_trapdoor"),
            new(TimberInteriorCraftKind.OilTallowLamp,        "Dumansız İç Mekan Yağ Kandili",                oakLogs: 0, planks: 0, sticks: 1, fiber: 2, strikes: 1, fasteners: 0, requiresHammerOrAxe: false, canonicalProductPath: "fixture_oil_tallow_lamp",             canonicalRecipePath: "recipe_fixture_oil_tallow_lamp"),
            new(TimberInteriorCraftKind.StairRailingSegment,  "Merdiven & Galeri Korkuluğu",                  oakLogs: 0, planks: 2, sticks: 4, fiber: 0, strikes: 1, fasteners: 4, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_stair_railing_segment",       canonicalRecipePath: "recipe_fixture_stair_railing_segment"),
            new(TimberInteriorCraftKind.MechanicalSawmill,    "Yel Değirmenli Mekanik Hızar",                 oakLogs: 2, planks: 6, sticks: 4, fiber: 4, strikes: 3, fasteners: 8, requiresHammerOrAxe: true,  canonicalProductPath: "fixture_mechanical_sawmill",          canonicalRecipePath: "recipe_fixture_mechanical_sawmill")
        };

        /// <summary>
        /// Magic SubId (1..16) yerine kanonik ModRegistry PhysicalProductCard kaydini 0-GC cozer.
        /// </summary>
        public static bool TryGetFixtureProductRecord(
            TimberInteriorCraftKind kind,
            out CompiledProductRecord product,
            ModRegistry? registry = null)
        {
            int idx = (int)kind;
            if ((uint)idx >= (uint)SawhorseRecipes.Length)
            {
                product = default;
                return false;
            }
            ModContentId cid = SawhorseRecipes[idx].ProductContentId;
            return (registry ?? ModRegistry.Shared).TryGetByContentId(cid, out product);
        }

        public static bool TryGetFixtureModRecipe(
            TimberInteriorCraftKind kind,
            out CompiledRecipeRecord recipe,
            ModRegistry? registry = null)
        {
            int idx = (int)kind;
            if ((uint)idx >= (uint)SawhorseRecipes.Length)
            {
                recipe = default;
                return false;
            }
            ModContentId rid = SawhorseRecipes[idx].RecipeContentId;
            return (registry ?? ModRegistry.Shared).TryGetRecipeByContentId(rid, out recipe);
        }

        /// <summary>
        /// DOK1 AK-05 & DOK5 Bolum 3.4:
        /// - Chinking (yosun/kil derz dolgusu) yapilmamissa kütük ev yalnizca yagmuru keser, ruzgar sizdirir (SealFactor < 0.70).
        /// - Chinking + kapali kapi/kepenk sonrasi SealFactor >= 0.70 olur ve sicak kapali oda (EnclosedRoom) aktiflesir.
        /// - Somine yakildiginda baca varsa +22 C isitir ve duman = 0; baca yoksa kapali odada duman/O2 uyarisi verir!
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void EvaluateCabinThermalAndSmoke(ref CabinInteriorThermalState state)
        {
            if (state.HasRoofOverhead == 0)
            {
                state.SealFactor01 = 0f;
                state.IndoorTempDeltaC = state.HasLitFireplace != 0 ? 4.0f : 0f;
                state.SmokeHazardWarning = 0;
                return;
            }

            float chinkRatio = state.TotalWallLogs > 0
                ? Math.Clamp((float)state.ChinkedWallLogs / state.TotalWallLogs, 0f, 1f)
                : 0f;
            float openingSeal = state.TotalOpenings > 0
                ? Math.Clamp((float)state.ClosedDoorsOrShutters / state.TotalOpenings, 0f, 1f)
                : 1f;

            // DOK1 AK-05: Chinking %0 ise SealFactor maks 0.25 (kapali sicak oda sayilmaz!)
            state.SealFactor01 = Math.Clamp(chinkRatio * 0.75f + openingSeal * 0.25f, 0f, 1f);

            if (state.HasLitFireplace != 0)
            {
                if (state.HasRoofChimneyFlue != 0)
                {
                    state.SmokeHazardWarning = 0;
                    state.IndoorTempDeltaC = 6.0f + 18.0f * state.SealFactor01; // Tam yalitimsiz +6 C, tam yalitimli +24 C!
                }
                else
                {
                    // Bacasiz ates: kapaliysa duman ve CO/O2 tehlikesi!
                    state.SmokeHazardWarning = state.SealFactor01 >= 0.55f ? (byte)1 : (byte)0;
                    state.IndoorTempDeltaC = 5.0f + 10.0f * state.SealFactor01;
                }
            }
            else
            {
                state.SmokeHazardWarning = 0;
                state.IndoorTempDeltaC = 4.5f * state.SealFactor01; // Ruzgar kesme (Wind Chill korumasi)
            }
        }

        /// <summary>
        /// Baca cekisi (Stack Effect), yanma oksijeni ve tikanma durumunda duman geri tepip atesi bogmasini adimlar (0 GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ChimneyCombustionState StepChimneyCombustion(
            in ChimneyCombustionState prev,
            bool isLit,
            bool hasAirIntake,
            bool hasClearFlueExhaust,
            float chimneyHeightM,
            float dt)
        {
            float safeDt = dt > 0f ? (dt < 0.25f ? dt : 0.25f) : 0f;
            ChimneyCombustionState next = prev;
            next.HasAirIntake = hasAirIntake ? (byte)1 : (byte)0;
            next.HasClearExhaust = hasClearFlueExhaust ? (byte)1 : (byte)0;
            next.ExtinguishedByChoke = 0;

            float oxygen = Math.Clamp(next.Oxygen01 <= 0f && isLit ? 1.0f : next.Oxygen01, 0f, 1f);
            float smoke = Math.Clamp(next.IndoorSmoke01, 0f, 1f);

            if (!isLit)
            {
                next.StackDraft01 = 0f;
                next.Oxygen01 = Math.Clamp(oxygen + 0.38f * safeDt, 0f, 1f);
                next.IndoorSmoke01 = Math.Clamp(smoke - 0.24f * safeDt, 0f, 1f);
                return next;
            }

            if (hasAirIntake && hasClearFlueExhaust)
            {
                float targetDraft = Math.Clamp(0.55f + Math.Max(1.0f, chimneyHeightM) * 0.06f, 0.55f, 1.0f);
                next.StackDraft01 = next.StackDraft01 + (targetDraft - next.StackDraft01) * Math.Clamp(safeDt * 3.5f, 0f, 1f);
                next.Oxygen01 = Math.Clamp(oxygen + 0.30f * safeDt, 0f, 1f);
                next.IndoorSmoke01 = Math.Clamp(smoke - 0.35f * safeDt, 0f, 1f);
            }
            else if (!hasClearFlueExhaust)
            {
                // Baca yukaridan tikanmissa duman iceri basar, O2 duser!
                next.StackDraft01 = Math.Max(0f, next.StackDraft01 - 2.5f * safeDt);
                next.IndoorSmoke01 = Math.Clamp(smoke + 0.28f * safeDt, 0f, 1f);
                next.Oxygen01 = Math.Clamp(oxygen - 0.22f * safeDt, 0f, 1f);
            }
            else
            {
                // Hava girisi kapatilmissa oksijen hizla tukenir
                next.StackDraft01 = Math.Max(0.05f, next.StackDraft01 - 2.0f * safeDt);
                next.IndoorSmoke01 = Math.Clamp(smoke + 0.10f * safeDt, 0f, 1f);
                next.Oxygen01 = Math.Clamp(oxygen - 0.32f * safeDt, 0f, 1f);
            }

            if (next.Oxygen01 <= 0.12f)
            {
                next.ExtinguishedByChoke = 1;
                next.StackDraft01 = 0f;
            }
            return next;
        }

        /// <summary>
        /// Euler aci isaret hatalarina bagisik, her bina yonu icin disa ve yukari bakan cati yamaci normali hesaplar (A-cati garantisi).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static System.Numerics.Vector3 ComputeGableRoofSlopeNormal(
            System.Numerics.Vector3 ridgeDir,
            System.Numerics.Vector3 slopeTowardRidgeHorizontalDir,
            float halfWidth,
            float ridgeRise)
        {
            System.Numerics.Vector3 fNorm = System.Numerics.Vector3.Normalize(
                new System.Numerics.Vector3(ridgeDir.X, 0f, ridgeDir.Z));
            System.Numerics.Vector3 rNorm = System.Numerics.Vector3.Normalize(
                new System.Numerics.Vector3(slopeTowardRidgeHorizontalDir.X, 0f, slopeTowardRidgeHorizontalDir.Z));
            System.Numerics.Vector3 upSlope = System.Numerics.Vector3.Normalize(
                new System.Numerics.Vector3(rNorm.X * halfWidth, ridgeRise, rNorm.Z * halfWidth));
            System.Numerics.Vector3 n = System.Numerics.Vector3.Normalize(
                System.Numerics.Vector3.Cross(fNorm, upSlope));
            return n.Y < 0f ? -n : n;
        }
    }
}
