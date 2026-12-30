#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Stratocraft.Core.Construction;
using Stratocraft.Inventory.Systems;

namespace Stratocraft.Character
{
    public enum LatheOutputProfile : byte
    {
        Plate = 0,
        ShaftAxle = 1,
        RivetSet = 2,
        CopperWireSpool = 3
    }

    public struct LatheWorkpieceState
    {
        public bool IsOccupied;
        public LatheOutputProfile Profile;
        public float TempCelsius;
        public float Progress01;
        public float TorqueNm;
    }

    public struct LatheStationRecord
    {
        public uint LatheId;
        public Vector3 Position;
        public float YawDeg;
        public LatheWorkpieceState Workpiece;
        public bool IsActive;
    }

    public enum MechanicalSubAssemblyRecipe : byte
    {
        GearWheel = 0,
        SteamPiston = 1,
        PressureSafetyValve = 2
    }

    public struct MechanicalBenchRecord
    {
        public uint BenchId;
        public Vector3 Position;
        public float YawDeg;
        public MechanicalSubAssemblyRecipe ActiveRecipe;
        public byte PlacedSlotMask;
        public byte RequiredSlotMask;
        public byte FastenCount;
        public float Rust01;
        public byte QualityPct;
        public bool IsActive;
    }

    public enum BoilerFuelKind : byte
    {
        Wood = 0,
        Charcoal = 1,
        Coal = 2
    }

    public enum BoilerStepEvent : byte
    {
        None = 0,
        SteamLeakLockout = 1,
        Exploded = 2,
        Froze = 3,
        Thawed = 4,
        ValveVented = 5
    }

    public struct BoilerExplosionReport
    {
        public bool Triggered;
        public float RadiusM;
        public float CoreRadiusM;
        public float MaxDamageHp;
        public float KnockbackSpeedMps;
        public float FireChance01;
        public int DebrisCountMin;
        public int DebrisCountMax;
        public int RolledDebrisCount;
        public bool RolledFire;
    }

    public struct SteamBoilerState
    {
        public uint BoilerId;
        public float WaterLiters;
        public float FuelUnits;
        public BoilerFuelKind FuelKind;
        public float WaterTempC;
        public float PressureBar;
        public float SaltFouling01;
        public float HullIntegrity01;
        public float FreezeAccumSec;
        public float OverpressureTimerSec;
        public float PreheatElapsedSec;
        public bool HasSafetyValve;
        public bool IsValveClogged;
        public bool IsFrozen;
        public bool IsLit;
        public bool IsDamperOpen;
        public bool IsLeakLockedOut;
        public bool IsExploded;

        public const float MaxWaterLiters = 120.0f;
        public const float WorkingPressureMinBar = 4.0f;
        public const float WorkingPressureMaxBar = 8.0f;
        public const float ValveVentPressureBar = 8.8f;
        public const float RupturePressureBar = 10.5f;
        public const float ExplosionCountdownSec = 6.0f;

        public const float DryFireTempRateCPerSec = 8.5f;
        public const float DryFireMaxTempC = 420.0f;
        public const float DryFireHullDamagePerSec = 0.045f;

        public const float SaltFoulingPerLiter = 0.004f;
        public const float FreshWaterFlushLiters = 20.0f;
        public const float FreshWaterFlushCleanAmount = 0.25f;

        public const float FreezeThresholdSec = 120.0f;
        public const float FreezeHullDamage = 0.18f;
        public const float FrozenHighFireDamagePerSec = 0.02f;
        public const float GentleThawDurationSec = 25.0f;

        public const float ScaldRangeM = 2.5f;
        public const float ScaldHalfAngleDeg = 30.0f;
        public const float ScaldDamageHpPerSec = 14.0f;

        public const float IdleWarmKeepMinTempC = 85.0f;
        public const float IdleFuelPerMinute = 0.25f;
        public const float IdleWaterLitersPerMinute = 0.50f;
        public const float UnlitCoolingRateCPerSec = 0.45f;

        public const float PatchKitHullRestore = 0.35f;

        public const float ExplosionRadiusM = 7.0f;
        public const float ExplosionCoreRadiusM = 3.0f;
        public const float ExplosionMaxDamageHp = 85.0f;
        public const float ExplosionKnockbackMps = 11.0f;
        public const float ExplosionFireChance01 = 0.40f;
        public const int ExplosionDebrisMin = 4;
        public const int ExplosionDebrisMax = 6;
    }

    public struct SteamEngineRecord
    {
        public uint EngineId;
        public int TorqueNodeId;
        public Vector3 Position;
        public float YawDeg;
        public SteamBoilerState Boiler;
        public bool HighTorqueGear;
        public bool RelaySwitchOn;
        public byte RelayWireLengthM;
        public float Wear01;
        public byte QualityPct;
        public float FlywheelRpm;
        public bool IsActive;
    }

    public enum ExcavatorAssemblyStage : byte
    {
        YardBayOnly = 0,
        ChassisPlaced = 1,
        EngineMounted = 2,
        BoomAndBucketComplete = 3
    }

    public struct SteamExcavatorRecord
    {
        public uint ExcavatorId;
        public Vector3 Position;
        public float YawDeg;
        public float TurretYawDeg;
        public float BoomPitchDeg;
        public float BucketCurlDeg;
        public float SlopeDeg;
        public ExcavatorAssemblyStage Stage;
        public SteamBoilerState Boiler;
        public float BucketFilledM3;
        public float Wear01;
        public byte QualityPct;
        public bool RatchetBrakeLocked;
        public float ForwardSpeedMps;
        public bool IsActive;
    }

    public enum HighRiseLogisticsUnitKind : byte
    {
        TowerCrane163 = 1,
        ConcretePump164 = 2,
        RopeHoist165 = 3
    }

    public struct HighRiseLogisticsRecord
    {
        public uint UnitId;
        public byte UnitKind;
        public Vector3 Position;
        public float YawDeg;
        public float HeightM;
        public float PayloadKg;
        public float PipePotLifeRemSec;
        public bool IsPipeClogged;
        public bool SafetyGateClosed;
        public float Wear01;
        public SteamBoilerState Boiler;
        public bool IsActive;
    }

    public enum TimeRuneKind : byte
    {
        None = 0,
        Drying6x = 1,
        FlameTime4x = 2,
        Cooling4x = 3
    }

    public struct TimeRuneStoneRecord
    {
        public uint RuneId;
        public byte RuneKind;
        public Vector3 Position;
        public float RemainingChargeSec;
        public bool IsActive;
    }

    public struct SteamRockDrillState
    {
        public float HoseLengthM;
        public float ContinuousUseSec;
        public float CooldownRemainingSec;
        public float Wear01;
        public bool IsOverheated;
    }

    public struct MachineryV7Record
    {
        public LatheWorkpieceState[] Lathes;
        public MechanicalBenchRecord[] AssemblyBenches;
        public SteamEngineRecord[] SteamEngines;
        public SteamExcavatorRecord[] Excavators;
        public HighRiseLogisticsRecord[] LogisticsUnits;
        public TimeRuneStoneRecord[] TimeRunes;
        /// <summary>Tek dunya geneli toplam acik saha hafriyat hacmi (A.0b SpoilPileRecord[] ile ayri sayilmaz/ciftlenmez!).</summary>
        public float ExcavationSpoilTotalM3;
    }

    public readonly struct ItemCountRequirement
    {
        public readonly int ItemKindId;
        public readonly int Count;

        public ItemCountRequirement(int itemKindId, int count)
        {
            ItemKindId = itemKindId;
            Count = count;
        }
    }

    /// <summary>
    /// BOLUM E (E.1..E.10) saf C#, 0-GC kararli durum makine/buhar/disli/ekskavator/yuksek-kat/run kontrolcusu.
    /// Bilgisayar/modern elektronik icermez; yaratici modda hicbir kirlenme damgasi uretmez.
    /// </summary>
    public sealed class Stage1SteamMachineryController
    {
        public const string LogTag = "[E-MACHINERY]";
        public const uint SaveV7TailMagic = 0x52563753u; // 'RV7S' (Stage1RigidTimberBridge.RevisionV7TailMagic)
        public const int SaveV7Version = 7;

        // E.2 Torna ve percin tezgahi sabitleri
        public const float LathePlateMinTempC = 700.0f;
        public const float LathePlateCoolingPerSec = 11.0f;
        public const float LatheMinTorqueForFastNm = 25.0f;
        public const float LatheFastRatePerSec = 0.24f;
        public const float LatheManualFallbackRatePerSec = 0.11f;
        public const int LatheRivetOutputCount = 4;

        // E.3 Montaj tezgahi sabitleri
        public const byte GearWheelRequiredSlotMask = 0x0F;
        public const byte SteamPistonRequiredSlotMask = 0x0F;
        public const byte PressureSafetyValveRequiredSlotMask = 0x07;
        public const byte RequiredFastenCount = 4;
        public const float BenchRainRustDurationSec = 900.0f;
        public const float BenchMaxRustQualityPenalty = 35.0f;
        public const byte MinQualityPct = 50;
        public const byte MaxQualityPct = 100;

        // E.5 Buhar motoru & role sabitleri
        public const float RelayMaxWireLengthM = 24.0f;
        public const float GearShiftRunningRpmThreshold = 0.1f;
        public const float GearShiftRunningWearPenalty = 0.02f;

        // E.6 & E.7 Buharli ekskavator sabitleri
        public const int MaxSteamExcavators = 8;
        public const float ExcavatorMaxClimbSlopeDeg = 18.0f;
        public const float ExcavatorEmptyMassKg = 940.0f;
        public const float ExcavatorLoadedMassKg = 2500.0f;
        public const float ExcavatorBucketCapacityM3 = 1.25f;
        public const float ExcavatorBankToLooseSwellRatio = 1.25f;
        public const float ExcavatorReachMinM = 2.8f;
        public const float ExcavatorReachMaxM = 6.2f;
        public const float ExcavatorBoomPitchMinDeg = -25.0f;
        public const float ExcavatorBoomPitchMaxDeg = 55.0f;
        public const float ExcavatorBucketCurlMinDeg = 0.0f;
        public const float ExcavatorBucketCurlMaxDeg = 110.0f;

        // E.7 On isitma tablosu (120 L kazan)
        public const float PreheatCoalSec = 45.0f;
        public const float PreheatCoalFuelUnits = 2.0f;
        public const float PreheatCoalWaterLiters = 6.0f;
        public const float PreheatCharcoalSec = 62.0f;
        public const float PreheatCharcoalFuelUnits = 3.0f;
        public const float PreheatCharcoalWaterLiters = 8.0f;
        public const float PreheatWoodSec = 88.0f;
        public const float PreheatWoodFuelUnits = 5.0f;
        public const float PreheatWoodWaterLiters = 10.0f;

        // E.8 Kucuk vs buyuk yigin koprusu
        public const int SmallSpoilPileMaxUnits = 64;
        public const float SmallSpoilUnitVolumeM3 = 0.25f;

        // E.9 Yuksek kat makineleri (A.5 ile birebir) & kaya delgisi & 3 zaman runu
        public const float TowerCraneFootprintM = 4.0f;
        public const float TowerCraneHeightM = 28.0f;
        public const float TowerCraneHookReachM = 80.0f;
        public const float TowerCraneLiftSpeedMps = 4.5f;
        public const float TowerCraneCapacityKg = 1500.0f;

        public const float ConcretePumpWidthM = 3.2f;
        public const float ConcretePumpDepthM = 2.4f;
        public const float ConcretePumpHeightM = 2.8f;
        public const float ConcretePumpVerticalReachM = 75.0f;
        public const float ConcretePumpHorizontalReachM = 40.0f;
        public const float ConcretePumpFlowRateLpm = 120.0f;
        public const float ConcretePumpSupportIntervalM = 6.0f;
        public const float ConcretePumpFlushWaterLiters = 40.0f;

        public const float RopeHoistWidthM = 2.0f;
        public const float RopeHoistDepthM = 1.8f;
        public const float RopeHoistHeightM = 2.4f;
        public const float RopeHoistMaxRailM = 80.0f;
        public const float RopeHoistSpeedMps = 4.0f;
        public const int RopeHoistMaxPlayers = 2;
        public const float RopeHoistMaxCargoKg = 400.0f;

        public const float SteamRockDrillMaxHoseM = 15.0f;
        public const float SteamRockDrillSpeedMul = 2.0f;
        public const float SteamRockDrillWaterLpm = 0.35f;
        public const float SteamRockDrillFuelPerMin = 0.20f;
        public const float SteamRockDrillContinuousLimitSec = 25.0f;
        public const float SteamRockDrillCooldownSec = 10.0f;
        public const float SteamRockDrillOverheatWearPerSec = 0.015f;

        public const float DryingRuneMultiplier = 6.0f;
        public const float FlameTimeRuneMultiplier = 4.0f;
        public const float CoolingRuneMultiplier = 4.0f;
        public const float RuneChargePerCrystalSec = 600.0f;
        public const float RuneMaxChargeSec = 1800.0f;
        public const float RuneEffectRadiusM = 6.50f;

        // E.10 Asinma egrisi
        public const float ActiveLoadWearPerSec = 0.00018f;
        public const int MaxSerializedRecordsPerArray = 256;

        // Kanonik tarif & [K] iade tablolari (E.2..E.9)
        public static readonly ItemCountRequirement[] LatheStationRecipe =
        {
            new(CanonicalInventoryItemIds.TimberPlank, 4),
            new(CanonicalInventoryItemIds.WroughtIronBar, 2),
            new(CanonicalInventoryItemIds.WoodenWheel, 1),
            new(CanonicalInventoryItemIds.IronHardware, 1)
        };
        public static readonly ItemCountRequirement[] LatheStationDismantleRefund =
        {
            new(CanonicalInventoryItemIds.TimberPlank, 3),
            new(CanonicalInventoryItemIds.WroughtIronBar, 2),
            new(CanonicalInventoryItemIds.WoodenWheel, 1)
        };
        public static readonly ItemCountRequirement[] AssemblyBenchRecipe =
        {
            new(CanonicalInventoryItemIds.TimberPlank, 4),
            new(CanonicalInventoryItemIds.TimberBeam, 2),
            new(CanonicalInventoryItemIds.WroughtIronBar, 2),
            new(CanonicalInventoryItemIds.IronHardware, 1)
        };
        public static readonly ItemCountRequirement[] AssemblyBenchDismantleRefund =
        {
            new(CanonicalInventoryItemIds.TimberPlank, 3),
            new(CanonicalInventoryItemIds.TimberBeam, 1),
            new(CanonicalInventoryItemIds.WroughtIronBar, 2)
        };
        public static readonly ItemCountRequirement[] SteamBoilerRecipe =
        {
            new(CanonicalInventoryItemIds.ForgedIronPlate, 4),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 2),
            new(CanonicalInventoryItemIds.PressureSafetyValve, 1),
            new(CanonicalInventoryItemIds.CopperWireSpool, 1)
        };
        public static readonly ItemCountRequirement[] BoilerRepairPatchKitRecipe =
        {
            new(CanonicalInventoryItemIds.WroughtIronBar, 1),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 1),
            new(CanonicalInventoryItemIds.CopperWireSpool, 1)
        };
        public static readonly ItemCountRequirement[] MechanicalRelayCoilRecipe =
        {
            new(CanonicalInventoryItemIds.CopperWireSpool, 2),
            new(CanonicalInventoryItemIds.IronHardware, 1)
        };
        public static readonly ItemCountRequirement[] SteamEngineBlockRecipe =
        {
            new(CanonicalInventoryItemIds.SteamBoiler, 1),
            new(CanonicalInventoryItemIds.SteamPiston, 2),
            new(CanonicalInventoryItemIds.GearWheel, 2),
            new(CanonicalInventoryItemIds.MechanicalRelayCoil, 1)
        };
        public static readonly ItemCountRequirement[] HeavyMachineryYardBayRecipe =
        {
            new(CanonicalInventoryItemIds.TimberBeam, 8),
            new(CanonicalInventoryItemIds.ForgedIronPlate, 4),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 2)
        };
        public static readonly ItemCountRequirement[] TrackedChassisKitRecipe =
        {
            new(CanonicalInventoryItemIds.ForgedIronPlate, 8),
            new(CanonicalInventoryItemIds.MachinedShaftAxle, 4),
            new(CanonicalInventoryItemIds.GearWheel, 4),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 4)
        };
        public static readonly ItemCountRequirement[] ExcavatorBoomAndBucketRecipe =
        {
            new(CanonicalInventoryItemIds.ForgedIronPlate, 6),
            new(CanonicalInventoryItemIds.MachinedShaftAxle, 2),
            new(CanonicalInventoryItemIds.RopeAndPulley, 2),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 2)
        };
        public static readonly ItemCountRequirement[] SteamTowerCraneRecipe =
        {
            new(CanonicalInventoryItemIds.SteamEngineBlock, 1),
            new(CanonicalInventoryItemIds.GearWheel, 2),
            new(CanonicalInventoryItemIds.ForgedIronPlate, 2),
            new(CanonicalInventoryItemIds.RopeAndPulley, 4),
            new(CanonicalInventoryItemIds.TimberBeam, 4)
        };
        public static readonly ItemCountRequirement[] SteamConcretePumpRecipe =
        {
            new(CanonicalInventoryItemIds.SteamEngineBlock, 1),
            new(CanonicalInventoryItemIds.SteamPiston, 2),
            new(CanonicalInventoryItemIds.ForgedIronPlate, 4),
            new(CanonicalInventoryItemIds.MachinedShaftAxle, 2),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 2)
        };
        public static readonly ItemCountRequirement[] RopeSiteHoistRecipe =
        {
            new(CanonicalInventoryItemIds.SteamBoiler, 1),
            new(CanonicalInventoryItemIds.GearWheel, 1),
            new(CanonicalInventoryItemIds.RopeAndPulley, 2),
            new(CanonicalInventoryItemIds.TimberPlank, 4),
            new(CanonicalInventoryItemIds.ForgedIronPlate, 2)
        };
        public static readonly ItemCountRequirement[] SteamRockDrillRecipe =
        {
            new(CanonicalInventoryItemIds.SteamPiston, 1),
            new(CanonicalInventoryItemIds.MachinedShaftAxle, 1),
            new(CanonicalInventoryItemIds.CopperWireSpool, 1),
            new(CanonicalInventoryItemIds.RivetFastenerSet, 1),
            new(CanonicalInventoryItemIds.IronHardware, 1)
        };
        public static readonly ItemCountRequirement[] DryingRuneStoneRecipe =
        {
            new(CanonicalInventoryItemIds.ResonanceCrystal, 2),
            new(CanonicalInventoryItemIds.AshlarBlock, 4),
            new(CanonicalInventoryItemIds.CopperWireSpool, 1)
        };
        public static readonly ItemCountRequirement[] FlameTimeRuneStoneRecipe =
        {
            new(CanonicalInventoryItemIds.ResonanceCrystal, 2),
            new(CanonicalInventoryItemIds.AshlarBlock, 4),
            new(CanonicalInventoryItemIds.CoalChunk, 1)
        };
        public static readonly ItemCountRequirement[] CoolingRuneStoneRecipe =
        {
            new(CanonicalInventoryItemIds.ResonanceCrystal, 2),
            new(CanonicalInventoryItemIds.AshlarBlock, 4),
            new(CanonicalInventoryItemIds.GlassPane, 1)
        };

        private readonly List<LatheStationRecord> _lathes = new(8);
        private readonly List<MechanicalBenchRecord> _benches = new(8);
        private readonly List<SteamEngineRecord> _engines = new(8);
        private readonly List<SteamExcavatorRecord> _excavators = new(MaxSteamExcavators);
        private readonly List<HighRiseLogisticsRecord> _logistics = new(8);
        private readonly List<TimeRuneStoneRecord> _runes = new(16);
        private uint _nextId = 1u;

        public IReadOnlyList<LatheStationRecord> Lathes => _lathes;
        public IReadOnlyList<MechanicalBenchRecord> AssemblyBenches => _benches;
        public IReadOnlyList<SteamEngineRecord> SteamEngines => _engines;
        public IReadOnlyList<SteamExcavatorRecord> Excavators => _excavators;
        public IReadOnlyList<HighRiseLogisticsRecord> LogisticsUnits => _logistics;
        public IReadOnlyList<TimeRuneStoneRecord> TimeRunes => _runes;
        public float ExcavationSpoilTotalM3 { get; set; }

        public void Clear()
        {
            _lathes.Clear();
            _benches.Clear();
            _engines.Clear();
            _excavators.Clear();
            _logistics.Clear();
            _runes.Clear();
            ExcavationSpoilTotalM3 = 0f;
            _nextId = 1u;
        }

        // ------------------------------------------------------------------ E.2 Lathe & Anvil

        public static bool StepLatheWork(ref LatheWorkpieceState ws, float dt, out bool finished)
        {
            finished = false;
            if (!ws.IsOccupied || dt <= 0f) return false;

            if (ws.Profile == LatheOutputProfile.Plate)
            {
                ws.TempCelsius = MathF.Max(20.0f, ws.TempCelsius - LathePlateCoolingPerSec * dt);
                if (ws.TempCelsius < LathePlateMinTempC)
                {
                    return false; // Progress01 korunur, tekrar isitinca devam eder!
                }
            }

            float rate = ws.TorqueNm >= LatheMinTorqueForFastNm
                ? LatheFastRatePerSec
                : LatheManualFallbackRatePerSec;
            ws.Progress01 += rate * dt;
            if (ws.Progress01 >= 1.0f)
            {
                ws.Progress01 = 1.0f;
                finished = true;
            }
            return true;
        }

        public static int GetLatheOutputCount(LatheOutputProfile profile) =>
            profile == LatheOutputProfile.RivetSet ? LatheRivetOutputCount : 1;

        public uint PlaceLatheStation(Vector3 position, float yawDeg)
        {
            uint id = _nextId++;
            _lathes.Add(new LatheStationRecord
            {
                LatheId = id,
                Position = position,
                YawDeg = yawDeg,
                IsActive = true
            });
            return id;
        }

        // ------------------------------------------------------------------ E.3 Assembly Bench

        public static byte GetRequiredSlotMask(MechanicalSubAssemblyRecipe recipe) => recipe switch
        {
            MechanicalSubAssemblyRecipe.GearWheel => GearWheelRequiredSlotMask,
            MechanicalSubAssemblyRecipe.SteamPiston => SteamPistonRequiredSlotMask,
            MechanicalSubAssemblyRecipe.PressureSafetyValve => PressureSafetyValveRequiredSlotMask,
            _ => GearWheelRequiredSlotMask
        };

        public static int GetExpectedItemForBenchSlot(MechanicalSubAssemblyRecipe recipe, int slotIndex) => recipe switch
        {
            MechanicalSubAssemblyRecipe.GearWheel => slotIndex switch
            {
                0 => CanonicalInventoryItemIds.MachinedShaftAxle,
                1 => CanonicalInventoryItemIds.ForgedIronPlate,
                2 => CanonicalInventoryItemIds.ForgedIronPlate,
                3 => CanonicalInventoryItemIds.RivetFastenerSet,
                _ => 0
            },
            MechanicalSubAssemblyRecipe.SteamPiston => slotIndex switch
            {
                0 => CanonicalInventoryItemIds.ForgedIronPlate,
                1 => CanonicalInventoryItemIds.MachinedShaftAxle,
                2 => CanonicalInventoryItemIds.RivetFastenerSet,
                3 => CanonicalInventoryItemIds.CopperWireSpool,
                _ => 0
            },
            MechanicalSubAssemblyRecipe.PressureSafetyValve => slotIndex switch
            {
                0 => CanonicalInventoryItemIds.MetalIngot, // SubId=1 Cu
                1 => CanonicalInventoryItemIds.RivetFastenerSet,
                2 => CanonicalInventoryItemIds.IronHardware,
                _ => 0
            },
            _ => 0
        };

        public static bool TryPlaceBenchSlotItem(
            ref MechanicalBenchRecord bench,
            int slotIndex,
            int itemKindId,
            byte subId = 0)
        {
            if (!bench.IsActive || slotIndex < 0 || slotIndex > 3) return false;
            byte req = GetRequiredSlotMask(bench.ActiveRecipe);
            bench.RequiredSlotMask = req;
            byte bit = (byte)(1 << slotIndex);
            if ((req & bit) == 0 || (bench.PlacedSlotMask & bit) != 0) return false;

            int expected = GetExpectedItemForBenchSlot(bench.ActiveRecipe, slotIndex);
            if (expected == 0 || itemKindId != expected) return false;
            if (bench.ActiveRecipe == MechanicalSubAssemblyRecipe.PressureSafetyValve &&
                slotIndex == 0 && subId != 1)
            {
                return false; // Emniyet valfi bakir kulcesi (SubId=1) ister
            }

            bench.PlacedSlotMask |= bit;
            return true;
        }

        public static bool TryFastenBench(ref MechanicalBenchRecord bench, bool holdingBoxSpanner115, out bool completed)
        {
            completed = false;
            if (!holdingBoxSpanner115 || !bench.IsActive) return false;
            if (bench.PlacedSlotMask != bench.RequiredSlotMask || bench.RequiredSlotMask == 0) return false;
            if (bench.FastenCount < RequiredFastenCount) bench.FastenCount++;
            if (bench.FastenCount >= RequiredFastenCount)
            {
                completed = true;
            }
            return true;
        }

        public static void StepBenchRainExposure(ref MechanicalBenchRecord bench, float dt, bool exposedToRain)
        {
            if (!bench.IsActive || !exposedToRain || dt <= 0f) return;
            bench.Rust01 = Math.Clamp(bench.Rust01 + dt / BenchRainRustDurationSec, 0.0f, 1.0f);
            int penalty = (int)MathF.Round(BenchMaxRustQualityPenalty * bench.Rust01);
            bench.QualityPct = (byte)Math.Clamp(MaxQualityPct - penalty, MinQualityPct, MaxQualityPct);
        }

        public static bool TryCleanBenchRust(ref MechanicalBenchRecord bench, bool hasMasonChisel83, bool hasWoodAsh144)
        {
            if (!bench.IsActive || !hasMasonChisel83 || !hasWoodAsh144) return false;
            bench.Rust01 = 0.0f;
            bench.QualityPct = MaxQualityPct;
            return true;
        }

        public static float ComputeQualityTorqueMultiplier(byte qualityPct)
        {
            float q = Math.Clamp(qualityPct / 100.0f, 0.50f, 1.00f);
            return 0.75f + 0.25f * q;
        }

        public static float ComputeQualityWearMultiplier(byte qualityPct)
        {
            float q = Math.Clamp(qualityPct / 100.0f, 0.50f, 1.00f);
            return 1.0f + (1.0f - q) * 1.20f;
        }

        public static float ComputeQualityValveClogMultiplier(byte qualityPct)
        {
            float q = Math.Clamp(qualityPct / 100.0f, 0.50f, 1.00f);
            return 1.0f + (1.0f - q) * 3.00f;
        }

        public static ItemCountRequirement[] GetSubAssemblyDismantleRefund(
            MechanicalSubAssemblyRecipe recipe,
            bool luckyRivetSave) => recipe switch
        {
            MechanicalSubAssemblyRecipe.GearWheel => luckyRivetSave
                ? new[]
                {
                    new ItemCountRequirement(CanonicalInventoryItemIds.MachinedShaftAxle, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.ForgedIronPlate, 2),
                    new ItemCountRequirement(CanonicalInventoryItemIds.RivetFastenerSet, 1)
                }
                : new[]
                {
                    new ItemCountRequirement(CanonicalInventoryItemIds.MachinedShaftAxle, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.ForgedIronPlate, 2)
                },
            MechanicalSubAssemblyRecipe.SteamPiston => luckyRivetSave
                ? new[]
                {
                    new ItemCountRequirement(CanonicalInventoryItemIds.ForgedIronPlate, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.MachinedShaftAxle, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.CopperWireSpool, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.RivetFastenerSet, 1)
                }
                : new[]
                {
                    new ItemCountRequirement(CanonicalInventoryItemIds.ForgedIronPlate, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.MachinedShaftAxle, 1),
                    new ItemCountRequirement(CanonicalInventoryItemIds.CopperWireSpool, 1)
                },
            _ => new[]
            {
                new ItemCountRequirement(CanonicalInventoryItemIds.MetalIngot, 1),
                new ItemCountRequirement(CanonicalInventoryItemIds.IronHardware, 1)
            }
        };

        public uint PlaceAssemblyBench(Vector3 position, float yawDeg, MechanicalSubAssemblyRecipe recipe)
        {
            uint id = _nextId++;
            _benches.Add(new MechanicalBenchRecord
            {
                BenchId = id,
                Position = position,
                YawDeg = yawDeg,
                ActiveRecipe = recipe,
                PlacedSlotMask = 0,
                RequiredSlotMask = GetRequiredSlotMask(recipe),
                FastenCount = 0,
                Rust01 = 0f,
                QualityPct = MaxQualityPct,
                IsActive = true
            });
            return id;
        }

        // ------------------------------------------------------------------ E.4 Steam Boiler

        public static SteamBoilerState CreateBoiler(uint boilerId, bool hasSafetyValve = true) => new()
        {
            BoilerId = boilerId,
            WaterLiters = 0f,
            FuelUnits = 0f,
            FuelKind = BoilerFuelKind.Coal,
            WaterTempC = 20.0f,
            PressureBar = 0f,
            SaltFouling01 = 0f,
            HullIntegrity01 = 1.0f,
            HasSafetyValve = hasSafetyValve
        };

        public static float AddWaterToBoiler(ref SteamBoilerState boiler, float liters, byte waterSubId)
        {
            if (liters <= 0f || boiler.IsExploded) return 0f;
            float room = MathF.Max(0f, SteamBoilerState.MaxWaterLiters - boiler.WaterLiters);
            float added = MathF.Min(room, liters);
            boiler.WaterLiters += added;
            if (waterSubId == 3) // Tuzlu su!
            {
                boiler.SaltFouling01 = Math.Clamp(
                    boiler.SaltFouling01 + added * SteamBoilerState.SaltFoulingPerLiter,
                    0.0f, 1.0f);
            }
            return added;
        }

        public static float FlushBoilerWithFreshWater(ref SteamBoilerState boiler, float freshLiters)
        {
            if (freshLiters <= 0f || boiler.IsExploded) return 0f;
            float cleanSteps = freshLiters / SteamBoilerState.FreshWaterFlushLiters;
            float delta = cleanSteps * SteamBoilerState.FreshWaterFlushCleanAmount;
            float before = boiler.SaltFouling01;
            boiler.SaltFouling01 = MathF.Max(0.0f, boiler.SaltFouling01 - delta);
            return before - boiler.SaltFouling01;
        }

        public static float ComputeBoilerEfficiency(in SteamBoilerState boiler) =>
            Math.Clamp(1.0f - 0.50f * boiler.SaltFouling01, 0.50f, 1.0f);

        public static bool TryRepairBoilerWithPatchKit(ref SteamBoilerState boiler)
        {
            if (boiler.IsExploded) return false;
            boiler.HullIntegrity01 = Math.Clamp(boiler.HullIntegrity01 + SteamBoilerState.PatchKitHullRestore, 0.0f, 1.0f);
            boiler.IsValveClogged = false;
            boiler.IsLeakLockedOut = false;
            return true;
        }

        public static BoilerExplosionReport BuildExplosionReport(uint seed)
        {
            uint h = seed * 747796405u + 2891336453u;
            h = ((h >> ((int)(h >> 28) + 4)) ^ h) * 277803737u;
            float uFire = (h & 0xFFFFu) / 65535.0f;
            int debris = SteamBoilerState.ExplosionDebrisMin +
                         (int)((h >> 16) % (uint)(SteamBoilerState.ExplosionDebrisMax - SteamBoilerState.ExplosionDebrisMin + 1));
            return new BoilerExplosionReport
            {
                Triggered = true,
                RadiusM = SteamBoilerState.ExplosionRadiusM,
                CoreRadiusM = SteamBoilerState.ExplosionCoreRadiusM,
                MaxDamageHp = SteamBoilerState.ExplosionMaxDamageHp,
                KnockbackSpeedMps = SteamBoilerState.ExplosionKnockbackMps,
                FireChance01 = SteamBoilerState.ExplosionFireChance01,
                DebrisCountMin = SteamBoilerState.ExplosionDebrisMin,
                DebrisCountMax = SteamBoilerState.ExplosionDebrisMax,
                RolledDebrisCount = debris,
                RolledFire = uFire < SteamBoilerState.ExplosionFireChance01
            };
        }

        public static float ComputeExplosionDamageAtDistance(float distanceM)
        {
            if (distanceM <= SteamBoilerState.ExplosionCoreRadiusM) return SteamBoilerState.ExplosionMaxDamageHp;
            if (distanceM >= SteamBoilerState.ExplosionRadiusM) return 0f;
            float t = (distanceM - SteamBoilerState.ExplosionCoreRadiusM) /
                      (SteamBoilerState.ExplosionRadiusM - SteamBoilerState.ExplosionCoreRadiusM);
            return SteamBoilerState.ExplosionMaxDamageHp * (1.0f - t);
        }

        public static float ComputeScaldDamage(
            Vector3 ventOrigin,
            Vector3 ventForward,
            Vector3 targetPos,
            bool isVenting,
            float dt)
        {
            if (!isVenting || dt <= 0f) return 0f;
            Vector3 delta = targetPos - ventOrigin;
            float dist = delta.Length();
            if (dist > SteamBoilerState.ScaldRangeM || dist < 0.001f) return 0f;
            float fwdLen = ventForward.Length();
            if (fwdLen < 0.001f) return 0f;
            float cosAngle = Vector3.Dot(delta / dist, ventForward / fwdLen);
            float cosHalf = MathF.Cos(SteamBoilerState.ScaldHalfAngleDeg * (MathF.PI / 180.0f));
            return cosAngle >= cosHalf ? SteamBoilerState.ScaldDamageHpPerSec * dt : 0f;
        }

        public static BoilerStepEvent StepBoiler(
            ref SteamBoilerState boiler,
            float dt,
            float ambientTempC,
            float fuelWaterConsumptionMul,
            float flameTimeRuneMul,
            out BoilerExplosionReport explosion)
        {
            explosion = default;
            if (dt <= 0f || boiler.IsExploded) return BoilerStepEvent.None;

            float eff = ComputeBoilerEfficiency(in boiler);
            float runeMul = flameTimeRuneMul >= 1.0f ? flameTimeRuneMul : 1.0f;
            float mul = MathF.Max(0.1f, fuelWaterConsumptionMul);

            // Donma kontrolu (su dolu, sonuk, ambient < 0 C)
            if (boiler.WaterLiters > 0f && !boiler.IsLit && ambientTempC < 0f)
            {
                if (!boiler.IsFrozen)
                {
                    boiler.FreezeAccumSec += dt;
                    if (boiler.FreezeAccumSec >= SteamBoilerState.FreezeThresholdSec)
                    {
                        boiler.IsFrozen = true;
                        boiler.HullIntegrity01 = MathF.Max(0f, boiler.HullIntegrity01 - SteamBoilerState.FreezeHullDamage);
                        if (boiler.HullIntegrity01 <= 0f)
                        {
                            boiler.IsLit = false;
                            boiler.PressureBar = 0f;
                            boiler.IsLeakLockedOut = true;
                            return BoilerStepEvent.SteamLeakLockout;
                        }
                        return BoilerStepEvent.Froze;
                    }
                }
                return BoilerStepEvent.None;
            }

            if (boiler.IsFrozen && boiler.IsLit)
            {
                if (boiler.IsDamperOpen)
                {
                    boiler.HullIntegrity01 = MathF.Max(0f, boiler.HullIntegrity01 - SteamBoilerState.FrozenHighFireDamagePerSec * dt);
                }
                boiler.FreezeAccumSec -= dt * (SteamBoilerState.FreezeThresholdSec / SteamBoilerState.GentleThawDurationSec);
                if (boiler.FreezeAccumSec <= 0f)
                {
                    boiler.FreezeAccumSec = 0f;
                    boiler.IsFrozen = false;
                    return BoilerStepEvent.Thawed;
                }
                if (boiler.HullIntegrity01 <= 0f)
                {
                    boiler.IsLit = false;
                    boiler.PressureBar = 0f;
                    boiler.IsLeakLockedOut = true;
                    return BoilerStepEvent.SteamLeakLockout;
                }
                return BoilerStepEvent.None;
            }

            // Kuru yanma (WaterLiters <= 0 && IsLit)
            if (boiler.IsLit && boiler.WaterLiters <= 0f)
            {
                boiler.WaterTempC = MathF.Min(
                    SteamBoilerState.DryFireMaxTempC,
                    boiler.WaterTempC + SteamBoilerState.DryFireTempRateCPerSec * dt);
                boiler.HullIntegrity01 = MathF.Max(
                    0f,
                    boiler.HullIntegrity01 - SteamBoilerState.DryFireHullDamagePerSec * dt);
                if (boiler.HullIntegrity01 <= 0f)
                {
                    if (boiler.PressureBar >= SteamBoilerState.WorkingPressureMinBar)
                    {
                        boiler.IsExploded = true;
                        boiler.IsLit = false;
                        boiler.PressureBar = 0f;
                        explosion = BuildExplosionReport(boiler.BoilerId + 17u);
                        return BoilerStepEvent.Exploded;
                    }
                    boiler.IsLit = false;
                    boiler.PressureBar = 0f;
                    boiler.IsLeakLockedOut = true;
                    return BoilerStepEvent.SteamLeakLockout;
                }
                return BoilerStepEvent.None;
            }

            // Normal calisma / isinma
            if (boiler.IsLit && boiler.FuelUnits > 0f && boiler.WaterLiters > 0f)
            {
                float fuelMul = GetFuelHeatMultiplier(boiler.FuelKind);
                float preheatSec = GetPreheatDurationSec(boiler.FuelKind) / runeMul;
                boiler.PreheatElapsedSec += dt;

                float dtMin = dt / 60.0f;
                boiler.FuelUnits = MathF.Max(0f, boiler.FuelUnits - SteamBoilerState.IdleFuelPerMinute * dtMin * mul);
                boiler.WaterLiters = MathF.Max(0f, boiler.WaterLiters - SteamBoilerState.IdleWaterLitersPerMinute * dtMin * mul);

                float targetTemp = boiler.IsDamperOpen ? 195.0f : 115.0f;
                float heatRate = (targetTemp - 20.0f) / MathF.Max(1.0f, preheatSec) * eff * fuelMul;
                boiler.WaterTempC = MathF.Min(targetTemp, boiler.WaterTempC + heatRate * dt);

                if (boiler.WaterTempC >= 100.0f)
                {
                    float targetBar = boiler.IsDamperOpen
                        ? (boiler.HasSafetyValve && !boiler.IsValveClogged ? 7.2f * eff : 11.4f * eff)
                        : 4.5f * eff;
                    boiler.PressureBar = MathF.Min(12.0f, boiler.PressureBar + 0.55f * runeMul * dt);
                    if (boiler.PressureBar > targetBar && !boiler.IsValveClogged)
                    {
                        boiler.PressureBar = MathF.Max(targetBar, boiler.PressureBar - 0.35f * dt);
                    }
                }
            }
            else
            {
                if (boiler.FuelUnits <= 0f) boiler.IsLit = false;
                boiler.WaterTempC = MathF.Max(ambientTempC, boiler.WaterTempC - SteamBoilerState.UnlitCoolingRateCPerSec * dt);
                boiler.PressureBar = MathF.Max(0f, boiler.PressureBar - 0.25f * dt);
            }

            // Emniyet valfi tahliyesi vs asiri basinc patlama
            if (boiler.PressureBar >= SteamBoilerState.ValveVentPressureBar &&
                boiler.HasSafetyValve && !boiler.IsValveClogged)
            {
                boiler.PressureBar = MathF.Max(SteamBoilerState.WorkingPressureMaxBar, boiler.PressureBar - 1.2f * dt);
                boiler.OverpressureTimerSec = 0f;
                return BoilerStepEvent.ValveVented;
            }

            if (boiler.PressureBar >= SteamBoilerState.RupturePressureBar &&
                (!boiler.HasSafetyValve || boiler.IsValveClogged))
            {
                boiler.OverpressureTimerSec += dt;
                if (boiler.OverpressureTimerSec >= SteamBoilerState.ExplosionCountdownSec)
                {
                    boiler.IsExploded = true;
                    boiler.IsLit = false;
                    boiler.HullIntegrity01 = 0f;
                    boiler.PressureBar = 0f;
                    explosion = BuildExplosionReport(boiler.BoilerId + 91u);
                    return BoilerStepEvent.Exploded;
                }
            }
            else
            {
                boiler.OverpressureTimerSec = 0f;
            }

            return BoilerStepEvent.None;
        }

        // ------------------------------------------------------------------ E.5 Steam Engine & Relay

        public static bool CanConnectRelayWire(Vector3 enginePos, Vector3 switchPos) =>
            Vector3.Distance(enginePos, switchPos) <= RelayMaxWireLengthM;

        public static bool TryShiftSteamEngineGear(ref SteamEngineRecord engine, bool highTorqueGear)
        {
            if (engine.HighTorqueGear == highTorqueGear) return false;
            engine.HighTorqueGear = highTorqueGear;
            if (engine.FlywheelRpm > GearShiftRunningRpmThreshold)
            {
                engine.Wear01 = Math.Clamp(engine.Wear01 + GearShiftRunningWearPenalty, 0.0f, 1.0f);
                return true; // asinma cezasi uygulandi (tikirti sesi tetikle)
            }
            return false; // motor duruyordu, ucretsiz gecis
        }

        public uint PlaceSteamEngine(
            Vector3 position,
            float yawDeg,
            MechanicalTorqueNetworkSystem? torqueNet,
            bool creativeInstantStart = false)
        {
            uint id = _nextId++;
            int nodeId = torqueNet != null
                ? torqueNet.AddNode(MechanicalTorqueNetworkSystem.NodeKind.SteamEngine, position.X, position.Y, position.Z)
                : -1;
            SteamBoilerState boiler = CreateBoiler(id, hasSafetyValve: true);
            if (creativeInstantStart)
            {
                ApplyCreativeInstantBoilerStart(ref boiler);
            }
            _engines.Add(new SteamEngineRecord
            {
                EngineId = id,
                TorqueNodeId = nodeId,
                Position = position,
                YawDeg = yawDeg,
                Boiler = boiler,
                HighTorqueGear = true,
                RelaySwitchOn = creativeInstantStart,
                RelayWireLengthM = 0,
                Wear01 = 0f,
                QualityPct = MaxQualityPct,
                FlywheelRpm = creativeInstantStart ? 120.0f : 0f,
                IsActive = true
            });
            return id;
        }

        public void SyncSteamEngineToTorqueNetwork(int engineIndex, MechanicalTorqueNetworkSystem torqueNet)
        {
            if ((uint)engineIndex >= (uint)_engines.Count) return;
            SteamEngineRecord e = _engines[engineIndex];
            if (!e.IsActive || e.TorqueNodeId < 0) return;
            float eff = ComputeWearEfficiency(e.Wear01);
            float torque = e.Boiler.IsExploded || !e.RelaySwitchOn
                ? 0f
                : MechanicalTorqueNetworkSystem.ComputeSteamEngineTorqueNm(
                    e.Boiler.PressureBar, e.HighTorqueGear, e.QualityPct) * eff;
            torqueNet.SetSteamEngineTorqueNm(e.TorqueNodeId, torque);
        }

        // ------------------------------------------------------------------ E.6, E.7, E.8 Steam Excavator

        public static float GetPreheatDurationSec(BoilerFuelKind fuel) => fuel switch
        {
            BoilerFuelKind.Coal => PreheatCoalSec,
            BoilerFuelKind.Charcoal => PreheatCharcoalSec,
            _ => PreheatWoodSec
        };

        public static void GetPreheatConsumption(BoilerFuelKind fuel, out float fuelUnits, out float waterLiters)
        {
            switch (fuel)
            {
                case BoilerFuelKind.Coal:
                    fuelUnits = PreheatCoalFuelUnits;
                    waterLiters = PreheatCoalWaterLiters;
                    break;
                case BoilerFuelKind.Charcoal:
                    fuelUnits = PreheatCharcoalFuelUnits;
                    waterLiters = PreheatCharcoalWaterLiters;
                    break;
                default:
                    fuelUnits = PreheatWoodFuelUnits;
                    waterLiters = PreheatWoodWaterLiters;
                    break;
            }
        }

        private static float GetFuelHeatMultiplier(BoilerFuelKind fuel) => fuel switch
        {
            BoilerFuelKind.Coal => 1.80f,
            BoilerFuelKind.Charcoal => 1.00f,
            _ => 0.55f
        };

        public static void ApplyCreativeInstantBoilerStart(ref SteamBoilerState boiler)
        {
            boiler.WaterLiters = SteamBoilerState.MaxWaterLiters;
            boiler.WaterTempC = 165.0f;
            boiler.PressureBar = 6.2f;
            boiler.IsLit = true;
            boiler.IsFrozen = false;
            boiler.IsLeakLockedOut = false;
            boiler.IsExploded = false;
            boiler.PreheatElapsedSec = 0f;
            boiler.FuelUnits = MathF.Max(boiler.FuelUnits, 8.0f);
        }

        public bool TryPlaceExcavatorBay(
            Vector3 position,
            float yawDeg,
            out uint excavatorId,
            out string feedback)
        {
            excavatorId = 0u;
            int activeCount = 0;
            for (int i = 0; i < _excavators.Count; i++)
            {
                if (_excavators[i].IsActive) activeCount++;
            }
            if (activeCount >= MaxSteamExcavators)
            {
                feedback = $"Bu dünyada en fazla {MaxSteamExcavators} Buharlı Ekskavatör kurulabilir ({activeCount}/{MaxSteamExcavators}). Önce kullanılmayan birini sökün.";
                return false;
            }

            excavatorId = _nextId++;
            _excavators.Add(new SteamExcavatorRecord
            {
                ExcavatorId = excavatorId,
                Position = position,
                YawDeg = yawDeg,
                Stage = ExcavatorAssemblyStage.YardBayOnly,
                Boiler = CreateBoiler(excavatorId, hasSafetyValve: true),
                QualityPct = MaxQualityPct,
                IsActive = true
            });
            feedback = $"Ağır Makine Montaj Sehpası kuruldu ({activeCount + 1}/{MaxSteamExcavators}).";
            return true;
        }

        public bool TryAdvanceExcavatorAssembly(uint excavatorId, int providedKitItemId, bool creativeInstantStart = false)
        {
            int idx = FindExcavatorIndex(excavatorId);
            if (idx < 0) return false;
            SteamExcavatorRecord ex = _excavators[idx];
            if (ex.Stage == ExcavatorAssemblyStage.YardBayOnly && providedKitItemId == CanonicalInventoryItemIds.TrackedChassisKit)
            {
                ex.Stage = ExcavatorAssemblyStage.ChassisPlaced;
            }
            else if (ex.Stage == ExcavatorAssemblyStage.ChassisPlaced && providedKitItemId == CanonicalInventoryItemIds.SteamEngineBlock)
            {
                ex.Stage = ExcavatorAssemblyStage.EngineMounted;
            }
            else if (ex.Stage == ExcavatorAssemblyStage.EngineMounted && providedKitItemId == CanonicalInventoryItemIds.ExcavatorBoomAndBucket)
            {
                ex.Stage = ExcavatorAssemblyStage.BoomAndBucketComplete;
                if (creativeInstantStart)
                {
                    ApplyCreativeInstantBoilerStart(ref ex.Boiler);
                }
            }
            else
            {
                return false;
            }
            _excavators[idx] = ex;
            return true;
        }

        public bool TryDismantleExcavatorStep(uint excavatorId, out int refundedKitItemId, out string feedback)
        {
            refundedKitItemId = 0;
            int idx = FindExcavatorIndex(excavatorId);
            if (idx < 0)
            {
                feedback = "Ekskavatör bulunamadı.";
                return false;
            }
            SteamExcavatorRecord ex = _excavators[idx];
            if (ex.BucketFilledM3 > 0.01f || ex.Boiler.IsLit || ex.Boiler.PressureBar >= 1.0f || ex.Boiler.WaterLiters > 1.0f)
            {
                feedback = "Söküm engellendi: Önce kepçeyi boşaltın, kazanı söndürüp soğutun ve suyunu boşaltın.";
                return false;
            }

            switch (ex.Stage)
            {
                case ExcavatorAssemblyStage.BoomAndBucketComplete:
                    ex.Stage = ExcavatorAssemblyStage.EngineMounted;
                    refundedKitItemId = CanonicalInventoryItemIds.ExcavatorBoomAndBucket;
                    feedback = "Bom ve kepçe kiti (161) söküldü.";
                    break;
                case ExcavatorAssemblyStage.EngineMounted:
                    ex.Stage = ExcavatorAssemblyStage.ChassisPlaced;
                    refundedKitItemId = CanonicalInventoryItemIds.SteamEngineBlock;
                    feedback = "Buhar motoru bloğu (159) söküldü.";
                    break;
                case ExcavatorAssemblyStage.ChassisPlaced:
                    ex.Stage = ExcavatorAssemblyStage.YardBayOnly;
                    refundedKitItemId = CanonicalInventoryItemIds.TrackedChassisKit;
                    feedback = "Paletli şasi kiti (160) söküldü.";
                    break;
                default:
                    ex.IsActive = false;
                    refundedKitItemId = CanonicalInventoryItemIds.HeavyMachineryYardBay;
                    feedback = "Ağır makine montaj sehpası söküldü.";
                    break;
            }
            _excavators[idx] = ex;
            return true;
        }

        public static bool CanExcavatorClimbSlope(float slopeDeg) =>
            MathF.Abs(slopeDeg) <= ExcavatorMaxClimbSlopeDeg;

        public static bool ApplyUphillRatchetBrake(ref SteamExcavatorRecord ex)
        {
            if (ex.SlopeDeg > 1.0f &&
                (ex.Boiler.PressureBar < 2.0f || ex.Boiler.WaterLiters <= 0f || !ex.Boiler.IsLit))
            {
                ex.RatchetBrakeLocked = true;
                ex.ForwardSpeedMps = 0f;
                return true;
            }
            ex.RatchetBrakeLocked = false;
            return false;
        }

        public static bool IsBucketReachInRange(float horizontalDistM, float boomPitchDeg, float bucketCurlDeg) =>
            horizontalDistM >= ExcavatorReachMinM &&
            horizontalDistM <= ExcavatorReachMaxM &&
            boomPitchDeg >= ExcavatorBoomPitchMinDeg &&
            boomPitchDeg <= ExcavatorBoomPitchMaxDeg &&
            bucketCurlDeg >= ExcavatorBucketCurlMinDeg &&
            bucketCurlDeg <= ExcavatorBucketCurlMaxDeg;

        public bool TryExcavateOneVoxel(ref SteamExcavatorRecord ex, float targetHorizontalDistM, out float looseVolumeM3)
        {
            looseVolumeM3 = 0f;
            if (ex.Stage != ExcavatorAssemblyStage.BoomAndBucketComplete) return false;
            if (ex.Boiler.PressureBar < SteamBoilerState.WorkingPressureMinBar || !ex.Boiler.IsLit) return false;
            if (!IsBucketReachInRange(targetHorizontalDistM, ex.BoomPitchDeg, ex.BucketCurlDeg)) return false;

            looseVolumeM3 = 1.00f * ExcavatorBankToLooseSwellRatio; // 1.00 m3 -> 1.25 m3
            ex.BucketFilledM3 = MathF.Min(ExcavatorBucketCapacityM3, ex.BucketFilledM3 + looseVolumeM3);
            return true;
        }

        /// <summary>
        /// E.8 Kopru Kurali: Kucuk SpoilPile (64 birim = 16 m3) doluysa otomatik olarak acik saha ExcavationSpoilPile'a doker.
        /// </summary>
        public float DumpBucketToSpoil(ref SteamExcavatorRecord ex, ref int smallSpoilPileUnits, out int addedSmallUnits)
        {
            addedSmallUnits = 0;
            if (ex.BucketFilledM3 <= 0.001f) return 0f;
            float vol = ex.BucketFilledM3;
            ex.BucketFilledM3 = 0f;

            if (smallSpoilPileUnits < SmallSpoilPileMaxUnits)
            {
                int spaceUnits = SmallSpoilPileMaxUnits - smallSpoilPileUnits;
                int wantUnits = (int)MathF.Floor(vol / SmallSpoilUnitVolumeM3 + 1e-4f);
                int toSmall = Math.Min(spaceUnits, wantUnits);
                smallSpoilPileUnits += toSmall;
                addedSmallUnits = toSmall;
                float overflow = MathF.Max(0f, vol - toSmall * SmallSpoilUnitVolumeM3);
                if (overflow > 0f)
                {
                    ExcavationSpoilTotalM3 += overflow;
                }
                return overflow;
            }

            ExcavationSpoilTotalM3 += vol;
            return vol;
        }

        // ------------------------------------------------------------------ E.9 Drill & Time Runes

        public static bool StepSteamRockDrill(
            ref SteamRockDrillState drill,
            bool triggerHeld,
            float dt,
            out float effectiveBreakSpeedMul)
        {
            effectiveBreakSpeedMul = 0f;
            if (dt <= 0f || drill.HoseLengthM > SteamRockDrillMaxHoseM) return false;

            if (drill.IsOverheated)
            {
                drill.CooldownRemainingSec -= dt;
                if (drill.CooldownRemainingSec <= 0f)
                {
                    drill.CooldownRemainingSec = 0f;
                    drill.ContinuousUseSec = 0f;
                    drill.IsOverheated = false;
                }
                if (triggerHeld)
                {
                    drill.Wear01 = Math.Clamp(drill.Wear01 + SteamRockDrillOverheatWearPerSec * dt, 0.0f, 1.0f);
                }
                return false;
            }

            if (!triggerHeld)
            {
                drill.ContinuousUseSec = MathF.Max(0f, drill.ContinuousUseSec - dt * 1.5f);
                return false;
            }

            drill.ContinuousUseSec += dt;
            if (drill.ContinuousUseSec >= SteamRockDrillContinuousLimitSec)
            {
                drill.IsOverheated = true;
                drill.CooldownRemainingSec = SteamRockDrillCooldownSec;
                return false;
            }

            effectiveBreakSpeedMul = SteamRockDrillSpeedMul * ComputeWearEfficiency(drill.Wear01);
            return true;
        }

        public uint PlaceTimeRuneStone(TimeRuneKind kind, Vector3 position, int initialCrystals = 1)
        {
            uint id = _nextId++;
            float charge = Math.Clamp(initialCrystals * RuneChargePerCrystalSec, 0f, RuneMaxChargeSec);
            _runes.Add(new TimeRuneStoneRecord
            {
                RuneId = id,
                RuneKind = (byte)kind,
                Position = position,
                RemainingChargeSec = charge,
                IsActive = kind != TimeRuneKind.None
            });
            return id;
        }

        public static bool TryRechargeRuneStone(ref TimeRuneStoneRecord rune, int resonanceCrystalCount)
        {
            if (resonanceCrystalCount <= 0 || rune.RemainingChargeSec >= RuneMaxChargeSec) return false;
            rune.RemainingChargeSec = MathF.Min(RuneMaxChargeSec, rune.RemainingChargeSec + resonanceCrystalCount * RuneChargePerCrystalSec);
            return true;
        }

        /// <summary>
        /// E.9 Tek Net Istif Kurali: Ayni fazda runler carpilmaz, mevcut kaynak (orn. SiteBrazier 2.5x) ile
        /// MathF.Max alinir (Drying 6x + Brazier 2.5x => 6.0x!).
        /// </summary>
        public float ComputePhaseTimeMultiplierAtPoint(TimeRuneKind phaseKind, Vector3 worldPos, float baseMultiplier = 1.0f)
        {
            float best = MathF.Max(1.0f, baseMultiplier);
            float rSq = RuneEffectRadiusM * RuneEffectRadiusM;
            for (int i = 0; i < _runes.Count; i++)
            {
                TimeRuneStoneRecord r = _runes[i];
                if (!r.IsActive || r.RuneKind != (byte)phaseKind || r.RemainingChargeSec <= 0f) continue;
                if (Vector3.DistanceSquared(r.Position, worldPos) <= rSq)
                {
                    float mul = phaseKind switch
                    {
                        TimeRuneKind.Drying6x => DryingRuneMultiplier,
                        TimeRuneKind.FlameTime4x => FlameTimeRuneMultiplier,
                        TimeRuneKind.Cooling4x => CoolingRuneMultiplier,
                        _ => 1.0f
                    };
                    best = MathF.Max(best, mul);
                }
            }
            return best;
        }

        public void StepActiveRunes(float dt)
        {
            if (dt <= 0f) return;
            for (int i = 0; i < _runes.Count; i++)
            {
                TimeRuneStoneRecord r = _runes[i];
                if (!r.IsActive || r.RemainingChargeSec <= 0f) continue;
                r.RemainingChargeSec = MathF.Max(0f, r.RemainingChargeSec - dt);
                _runes[i] = r;
            }
        }

        // ------------------------------------------------------------------ E.10 Wear Curve

        public static void StepActiveLoadWear(ref float wear01, float dt, byte qualityPct = MaxQualityPct)
        {
            if (dt <= 0f) return;
            float qMul = ComputeQualityWearMultiplier(qualityPct);
            wear01 = Math.Clamp(wear01 + ActiveLoadWearPerSec * qMul * dt, 0.0f, 1.0f);
        }

        public static float ComputeWearEfficiency(float wear01) =>
            Math.Clamp(1.0f - 0.30f * Math.Clamp(wear01, 0f, 1f), 0.70f, 1.0f);

        public static float ComputeRopeSnapProbabilityPerMinute(float wear01)
        {
            if (wear01 <= 0.60f) return 0f;
            float t = Math.Clamp((wear01 - 0.60f) / 0.40f, 0.0f, 1.0f);
            return t * t * 0.25f;
        }

        public static float ComputeValveClogProbabilityPerMinute(float wear01, float saltFouling01, byte qualityPct = MaxQualityPct)
        {
            if (wear01 <= 0.50f && saltFouling01 <= 0.40f) return 0f;
            float wearTerm = 0.04f * MathF.Max(0f, wear01 - 0.50f) * 2.0f;
            float saltTerm = 0.08f * Math.Clamp(saltFouling01, 0f, 1f);
            return (wearTerm + saltTerm) * ComputeQualityValveClogMultiplier(qualityPct);
        }

        // ------------------------------------------------------------------ E.10 Save v7 (RV7S)

        public MachineryV7Record ExportV7Record()
        {
            var lathes = new LatheWorkpieceState[_lathes.Count];
            for (int i = 0; i < _lathes.Count; i++) lathes[i] = _lathes[i].Workpiece;
            return new MachineryV7Record
            {
                Lathes = lathes,
                AssemblyBenches = _benches.ToArray(),
                SteamEngines = _engines.ToArray(),
                Excavators = _excavators.ToArray(),
                LogisticsUnits = _logistics.ToArray(),
                TimeRunes = _runes.ToArray(),
                ExcavationSpoilTotalM3 = ExcavationSpoilTotalM3
            };
        }

        public void ImportV7Record(in MachineryV7Record rec)
        {
            Clear();
            if (rec.Lathes != null)
            {
                for (int i = 0; i < rec.Lathes.Length; i++)
                {
                    _lathes.Add(new LatheStationRecord
                    {
                        LatheId = _nextId++,
                        Workpiece = rec.Lathes[i],
                        IsActive = true
                    });
                }
            }
            if (rec.AssemblyBenches != null) _benches.AddRange(rec.AssemblyBenches);
            if (rec.SteamEngines != null) _engines.AddRange(rec.SteamEngines);
            if (rec.Excavators != null) _excavators.AddRange(rec.Excavators);
            if (rec.LogisticsUnits != null) _logistics.AddRange(rec.LogisticsUnits);
            if (rec.TimeRunes != null) _runes.AddRange(rec.TimeRunes);
            ExcavationSpoilTotalM3 = MathF.Max(0f, rec.ExcavationSpoilTotalM3);
        }

        public static byte[] SerializeMachineryV7Payload(in MachineryV7Record rec)
        {
            using var ms = new MemoryStream(512);
            using var bw = new BinaryWriter(ms);
            bw.Write(SaveV7Version);
            bw.Write(SaveV7TailMagic);

            LatheWorkpieceState[] lathes = rec.Lathes ?? Array.Empty<LatheWorkpieceState>();
            bw.Write(lathes.Length);
            for (int i = 0; i < lathes.Length; i++)
            {
                bw.Write(lathes[i].IsOccupied);
                bw.Write((byte)lathes[i].Profile);
                bw.Write(lathes[i].TempCelsius);
                bw.Write(lathes[i].Progress01);
                bw.Write(lathes[i].TorqueNm);
            }

            MechanicalBenchRecord[] benches = rec.AssemblyBenches ?? Array.Empty<MechanicalBenchRecord>();
            bw.Write(benches.Length);
            for (int i = 0; i < benches.Length; i++)
            {
                bw.Write(benches[i].BenchId);
                WriteVec3(bw, benches[i].Position);
                bw.Write(benches[i].YawDeg);
                bw.Write((byte)benches[i].ActiveRecipe);
                bw.Write(benches[i].PlacedSlotMask);
                bw.Write(benches[i].RequiredSlotMask);
                bw.Write(benches[i].FastenCount);
                bw.Write(benches[i].Rust01);
                bw.Write(benches[i].QualityPct);
                bw.Write(benches[i].IsActive);
            }

            SteamEngineRecord[] engines = rec.SteamEngines ?? Array.Empty<SteamEngineRecord>();
            bw.Write(engines.Length);
            for (int i = 0; i < engines.Length; i++)
            {
                bw.Write(engines[i].EngineId);
                bw.Write(engines[i].TorqueNodeId);
                WriteVec3(bw, engines[i].Position);
                bw.Write(engines[i].YawDeg);
                WriteBoiler(bw, in engines[i].Boiler);
                bw.Write(engines[i].HighTorqueGear);
                bw.Write(engines[i].RelaySwitchOn);
                bw.Write(engines[i].RelayWireLengthM);
                bw.Write(engines[i].Wear01);
                bw.Write(engines[i].QualityPct);
                bw.Write(engines[i].FlywheelRpm);
                bw.Write(engines[i].IsActive);
            }

            SteamExcavatorRecord[] excavators = rec.Excavators ?? Array.Empty<SteamExcavatorRecord>();
            bw.Write(excavators.Length);
            for (int i = 0; i < excavators.Length; i++)
            {
                bw.Write(excavators[i].ExcavatorId);
                WriteVec3(bw, excavators[i].Position);
                bw.Write(excavators[i].YawDeg);
                bw.Write(excavators[i].TurretYawDeg);
                bw.Write(excavators[i].BoomPitchDeg);
                bw.Write(excavators[i].BucketCurlDeg);
                bw.Write(excavators[i].SlopeDeg);
                bw.Write((byte)excavators[i].Stage);
                WriteBoiler(bw, in excavators[i].Boiler);
                bw.Write(excavators[i].BucketFilledM3);
                bw.Write(excavators[i].Wear01);
                bw.Write(excavators[i].QualityPct);
                bw.Write(excavators[i].RatchetBrakeLocked);
                bw.Write(excavators[i].ForwardSpeedMps);
                bw.Write(excavators[i].IsActive);
            }

            HighRiseLogisticsRecord[] logistics = rec.LogisticsUnits ?? Array.Empty<HighRiseLogisticsRecord>();
            bw.Write(logistics.Length);
            for (int i = 0; i < logistics.Length; i++)
            {
                bw.Write(logistics[i].UnitId);
                bw.Write(logistics[i].UnitKind);
                WriteVec3(bw, logistics[i].Position);
                bw.Write(logistics[i].YawDeg);
                bw.Write(logistics[i].HeightM);
                bw.Write(logistics[i].PayloadKg);
                bw.Write(logistics[i].PipePotLifeRemSec);
                bw.Write(logistics[i].IsPipeClogged);
                bw.Write(logistics[i].SafetyGateClosed);
                bw.Write(logistics[i].Wear01);
                WriteBoiler(bw, in logistics[i].Boiler);
                bw.Write(logistics[i].IsActive);
            }

            TimeRuneStoneRecord[] runes = rec.TimeRunes ?? Array.Empty<TimeRuneStoneRecord>();
            bw.Write(runes.Length);
            for (int i = 0; i < runes.Length; i++)
            {
                bw.Write(runes[i].RuneId);
                bw.Write(runes[i].RuneKind);
                WriteVec3(bw, runes[i].Position);
                bw.Write(runes[i].RemainingChargeSec);
                bw.Write(runes[i].IsActive);
            }

            bw.Write(rec.ExcavationSpoilTotalM3);
            bw.Flush();
            return ms.ToArray();
        }

        public static bool TryDeserializeMachineryV7Payload(
            ReadOnlySpan<byte> payload,
            out MachineryV7Record rec,
            out string warningMessage)
        {
            rec = default;
            warningMessage = string.Empty;
            if (payload.Length < 8)
            {
                warningMessage = "Kayıt Sürüm v0 desteklenmiyor. Temiz Sürüm 7 (RV7S) ile yeni dünya başlatıldı.";
                return false;
            }

            using var ms = new MemoryStream(payload.ToArray());
            using var br = new BinaryReader(ms);
            int fileVersion = br.ReadInt32();
            uint tailMagic = br.ReadUInt32();
            if (fileVersion < SaveV7Version || tailMagic != SaveV7TailMagic)
            {
                warningMessage = $"Kayıt Sürüm v{fileVersion} desteklenmiyor. Temiz Sürüm 7 (RV7S) ile yeni dünya başlatıldı.";
                return false;
            }

            try
            {
                int latheCount = ReadBoundedCount(br);
                var lathes = new LatheWorkpieceState[latheCount];
                for (int i = 0; i < latheCount; i++)
                {
                    lathes[i] = new LatheWorkpieceState
                    {
                        IsOccupied = br.ReadBoolean(),
                        Profile = (LatheOutputProfile)br.ReadByte(),
                        TempCelsius = br.ReadSingle(),
                        Progress01 = br.ReadSingle(),
                        TorqueNm = br.ReadSingle()
                    };
                }

                int benchCount = ReadBoundedCount(br);
                var benches = new MechanicalBenchRecord[benchCount];
                for (int i = 0; i < benchCount; i++)
                {
                    benches[i] = new MechanicalBenchRecord
                    {
                        BenchId = br.ReadUInt32(),
                        Position = ReadVec3(br),
                        YawDeg = br.ReadSingle(),
                        ActiveRecipe = (MechanicalSubAssemblyRecipe)br.ReadByte(),
                        PlacedSlotMask = br.ReadByte(),
                        RequiredSlotMask = br.ReadByte(),
                        FastenCount = br.ReadByte(),
                        Rust01 = br.ReadSingle(),
                        QualityPct = br.ReadByte(),
                        IsActive = br.ReadBoolean()
                    };
                }

                int engineCount = ReadBoundedCount(br);
                var engines = new SteamEngineRecord[engineCount];
                for (int i = 0; i < engineCount; i++)
                {
                    engines[i] = new SteamEngineRecord
                    {
                        EngineId = br.ReadUInt32(),
                        TorqueNodeId = br.ReadInt32(),
                        Position = ReadVec3(br),
                        YawDeg = br.ReadSingle(),
                        Boiler = ReadBoiler(br),
                        HighTorqueGear = br.ReadBoolean(),
                        RelaySwitchOn = br.ReadBoolean(),
                        RelayWireLengthM = br.ReadByte(),
                        Wear01 = br.ReadSingle(),
                        QualityPct = br.ReadByte(),
                        FlywheelRpm = br.ReadSingle(),
                        IsActive = br.ReadBoolean()
                    };
                }

                int exCount = ReadBoundedCount(br);
                var excavators = new SteamExcavatorRecord[exCount];
                for (int i = 0; i < exCount; i++)
                {
                    excavators[i] = new SteamExcavatorRecord
                    {
                        ExcavatorId = br.ReadUInt32(),
                        Position = ReadVec3(br),
                        YawDeg = br.ReadSingle(),
                        TurretYawDeg = br.ReadSingle(),
                        BoomPitchDeg = br.ReadSingle(),
                        BucketCurlDeg = br.ReadSingle(),
                        SlopeDeg = br.ReadSingle(),
                        Stage = (ExcavatorAssemblyStage)br.ReadByte(),
                        Boiler = ReadBoiler(br),
                        BucketFilledM3 = br.ReadSingle(),
                        Wear01 = br.ReadSingle(),
                        QualityPct = br.ReadByte(),
                        RatchetBrakeLocked = br.ReadBoolean(),
                        ForwardSpeedMps = br.ReadSingle(),
                        IsActive = br.ReadBoolean()
                    };
                }

                int logCount = ReadBoundedCount(br);
                var logistics = new HighRiseLogisticsRecord[logCount];
                for (int i = 0; i < logCount; i++)
                {
                    logistics[i] = new HighRiseLogisticsRecord
                    {
                        UnitId = br.ReadUInt32(),
                        UnitKind = br.ReadByte(),
                        Position = ReadVec3(br),
                        YawDeg = br.ReadSingle(),
                        HeightM = br.ReadSingle(),
                        PayloadKg = br.ReadSingle(),
                        PipePotLifeRemSec = br.ReadSingle(),
                        IsPipeClogged = br.ReadBoolean(),
                        SafetyGateClosed = br.ReadBoolean(),
                        Wear01 = br.ReadSingle(),
                        Boiler = ReadBoiler(br),
                        IsActive = br.ReadBoolean()
                    };
                }

                int runeCount = ReadBoundedCount(br);
                var runes = new TimeRuneStoneRecord[runeCount];
                for (int i = 0; i < runeCount; i++)
                {
                    runes[i] = new TimeRuneStoneRecord
                    {
                        RuneId = br.ReadUInt32(),
                        RuneKind = br.ReadByte(),
                        Position = ReadVec3(br),
                        RemainingChargeSec = br.ReadSingle(),
                        IsActive = br.ReadBoolean()
                    };
                }

                float spoilTotal = br.ReadSingle();
                rec = new MachineryV7Record
                {
                    Lathes = lathes,
                    AssemblyBenches = benches,
                    SteamEngines = engines,
                    Excavators = excavators,
                    LogisticsUnits = logistics,
                    TimeRunes = runes,
                    ExcavationSpoilTotalM3 = MathF.Max(0f, spoilTotal)
                };
                return true;
            }
            catch (Exception)
            {
                warningMessage = "Kayıt Sürüm v7 bozuk okundu. Temiz Sürüm 7 (RV7S) ile yeni dünya başlatıldı.";
                rec = default;
                return false;
            }
        }

        private int FindExcavatorIndex(uint excavatorId)
        {
            for (int i = 0; i < _excavators.Count; i++)
            {
                if (_excavators[i].ExcavatorId == excavatorId && _excavators[i].IsActive) return i;
            }
            return -1;
        }

        private static int ReadBoundedCount(BinaryReader br)
        {
            int count = br.ReadInt32();
            if (count < 0 || count > MaxSerializedRecordsPerArray)
                throw new InvalidDataException($"MachineryV7Record count out of bounds: {count}");
            return count;
        }

        private static void WriteVec3(BinaryWriter bw, Vector3 v)
        {
            bw.Write(v.X);
            bw.Write(v.Y);
            bw.Write(v.Z);
        }

        private static Vector3 ReadVec3(BinaryReader br) => new(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());

        private static void WriteBoiler(BinaryWriter bw, in SteamBoilerState b)
        {
            bw.Write(b.BoilerId);
            bw.Write(b.WaterLiters);
            bw.Write(b.FuelUnits);
            bw.Write((byte)b.FuelKind);
            bw.Write(b.WaterTempC);
            bw.Write(b.PressureBar);
            bw.Write(b.SaltFouling01);
            bw.Write(b.HullIntegrity01);
            bw.Write(b.FreezeAccumSec);
            bw.Write(b.OverpressureTimerSec);
            bw.Write(b.PreheatElapsedSec);
            bw.Write(b.HasSafetyValve);
            bw.Write(b.IsValveClogged);
            bw.Write(b.IsFrozen);
            bw.Write(b.IsLit);
            bw.Write(b.IsDamperOpen);
            bw.Write(b.IsLeakLockedOut);
            bw.Write(b.IsExploded);
        }

        private static SteamBoilerState ReadBoiler(BinaryReader br) => new()
        {
            BoilerId = br.ReadUInt32(),
            WaterLiters = br.ReadSingle(),
            FuelUnits = br.ReadSingle(),
            FuelKind = (BoilerFuelKind)br.ReadByte(),
            WaterTempC = br.ReadSingle(),
            PressureBar = br.ReadSingle(),
            SaltFouling01 = br.ReadSingle(),
            HullIntegrity01 = br.ReadSingle(),
            FreezeAccumSec = br.ReadSingle(),
            OverpressureTimerSec = br.ReadSingle(),
            PreheatElapsedSec = br.ReadSingle(),
            HasSafetyValve = br.ReadBoolean(),
            IsValveClogged = br.ReadBoolean(),
            IsFrozen = br.ReadBoolean(),
            IsLit = br.ReadBoolean(),
            IsDamperOpen = br.ReadBoolean(),
            IsLeakLockedOut = br.ReadBoolean(),
            IsExploded = br.ReadBoolean()
        };
    }
}
