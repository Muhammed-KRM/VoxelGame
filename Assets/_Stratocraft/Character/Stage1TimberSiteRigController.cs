#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
#if UNITY_5_3_OR_NEWER
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
#endif
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    /// <summary>
    /// Santiye malzeme yigini turu (8.0m standart / 14.0m vinc destekli otomatik besleme).
    /// </summary>
    public enum SiteMaterialPileKind : byte
    {
        LogStack = 0,             // Kutuk Istifi (kapasite 16)
        StoneBrickPallet = 1,     // Tas / Tugla Paleti (kapasite 64)
        TimberStack = 2,          // Kereste / Kalas Istifi (kapasite 48)
        MortarTrough = 3,         // Harc Teknesi (kapasite 32)
        SteelAndRebarRack = 4,    // Celik H-Kiris & Donati Rafi (kapasite 24)
        CementAndLimeStack = 5,   // Cimento & Kirec Cuvali Istifi (kapasite 32)
        ConcreteMixingTrough = 6, // Taze Beton Teknesi (kapasite 32)
        SpoilPile = 7             // Hafriyat / Toprak & Moloz Yigini (kapasite 64)
    }

    /// <summary>
    /// Faz R4.2A: Iskele ust kat mini-paleti (saf C# / .NET 10 + Unity ortak, 0-GC).
    /// Maksimum 24 tugla/tas + 2 harc kovasi tutar.
    /// </summary>
    public struct ScaffoldingMiniPalletState
    {
        public const int MaxMiniBricks = 24;
        public const int MaxMiniMortar = 2;

        public int MiniBrickCount;
        public int MiniMortarCount;
        public byte BrickMaterialId;

        public readonly bool HasAnyStock => MiniBrickCount > 0 || MiniMortarCount > 0;

        public bool TryDeposit(int addBricks, int addMortar, out int depositedBricks, out int depositedMortar)
        {
            depositedBricks = 0;
            depositedMortar = 0;
            if (addBricks <= 0 && addMortar <= 0) return false;

            if (addBricks > 0)
            {
                int freeB = Math.Max(0, MaxMiniBricks - MiniBrickCount);
                depositedBricks = Math.Min(freeB, addBricks);
                MiniBrickCount += depositedBricks;
            }
            if (addMortar > 0)
            {
                int freeM = Math.Max(0, MaxMiniMortar - MiniMortarCount);
                depositedMortar = Math.Min(freeM, addMortar);
                MiniMortarCount += depositedMortar;
            }

            return depositedBricks > 0 || depositedMortar > 0;
        }

        public bool TryConsume(int takeBricks, int takeMortar)
        {
            if (takeBricks < 0 || takeMortar < 0) return false;
            if (takeBricks == 0 && takeMortar == 0) return false;
            if (MiniBrickCount < takeBricks || MiniMortarCount < takeMortar) return false;

            MiniBrickCount -= takeBricks;
            MiniMortarCount -= takeMortar;
            return true;
        }
    }

    /// <summary>
    /// Santiye Malzeme Yigini kaydi (0-GC value type).
    /// </summary>
    public struct SiteMaterialPileRecord
    {
        public uint Id;
        public SiteMaterialPileKind Kind;
        public byte MaterialId;
        public SysVec3 Position;
        public int CurrentCount;
        public int MaxCapacity;
        public bool IsActive;
    }

    /// <summary>
    /// Benzersiz tas, cam ve celik isleme istasyonlari (Bicki ve Harc tezgahlari Stage1TimberInteriorController altinda tekillestirilmistir).
    /// </summary>
    public enum ArchitecturalStationType : byte
    {
        MasonryKiln = 2,
        MasonsChiselTable = 3,
        GlassPotFurnace = 4,
        SteelRebarBench = 5,
        HandQuernStone = 6,
        ConcreteMixingTrough = 7,
        MortarSlakingTrough = 8
    }

    /// <summary>
    /// Tas / Cam / Celik / Beton-Harc mimari istasyon calisma zamani durumu (0-GC value type).
    /// </summary>
    public struct ArchitecturalStationRecord
    {
        public uint Id;
        public ArchitecturalStationType StationType;
        public SysVec3 Position;
        public float YawDegrees;
        public byte SelectedProfileIndex;
        public byte LoadedRawCount;
        public byte FuelCount;
        public byte ReadyOutputCount;
        public PrimitiveCraftOutputId ActiveOutputId;
        public float CurrentTempCelsius;
        public float TargetTempCelsius;
        public float ProcessProgressSec;
        public float ProcessRequiredSec;
        public byte CurrentToolStrikes;
        public byte RequiredToolStrikes;
        public bool IsLit;
        public bool HasBellowsAttached;
        public bool IsActive;
        public ConcreteMixKind ActiveConcreteMix;
        public float PotLifeRemainingSec;
        public float PotLifeTotalSec;
        public bool IsContinuousMixerRunning;
        public bool IsSolidifiedExpiredBatch;
        public bool PendingSteamBurst;
    }

    /// <summary>
    /// Faz R5.2–R5.5: Santiye Branda Sundurmasi (SiteTarpaulinShed) kaydi (0-GC deger tipi).
    /// Acik yagmur altindaki PortlandCementBag / QuicklimePowder cuvallarini ve calisma alanini korur.
    /// </summary>
    public struct SiteTarpaulinShedRecord
    {
        public uint Id;
        public SysVec3 Position;
        public float YawDegrees;
        public float ShelterRadiusM;
        public float CanopyHeightM;
        public bool IsActive;
    }

    /// <summary>
    /// Faz R5.2–R5.5: Santiye Mangali (SiteBrazier) kaydi (0-GC deger tipi).
    /// Yakitli ve yanar durumda 4.5 m yaricapli donma-koruma / isitma alani uretir.
    /// </summary>
    public struct SiteBrazierRecord
    {
        public uint Id;
        public SysVec3 Position;
        public float HeatRadiusM;
        public byte FuelCount;
        public float BurnRemainingSec;
        public bool IsLit;
        public bool IsActive;

        public readonly bool IsActivelyHeating => IsActive && IsLit && (BurnRemainingSec > 0f || FuelCount > 0);
    }

    /// <summary>
    /// Saf C# (.NET 10 ve Unity ortak) Tas/Cam/Celik Istasyonlari ve Santiye Malzeme Yigini (SiteMaterialPile) kayit/simulasyon cekirdegi (0 B/kare GC).
    /// </summary>
    public sealed class SiteStationAndPileRegistry
    {
        public const string LogTagStation = "[R5-STATION]";
        public const int MaxSitePiles = 64;
        public const int MaxArchitecturalStations = 64;
        public const int MaxTrackedWindmills = 16;
        public const int MaxTarpaulinSheds = 16;
        public const int MaxSiteBraziers = 16;
        public const int MaxBrickMolds = 32;
        public const int MaxBrickDryingRacks = 16;
        public const int MaxSlotsPerDryingRack = 24;
        public const int MaxClampKilns = 16;
        public const int MaxTemperingPits = 16;
        public const int MaxPalletSleds = 16;
        public const int MaxQuarryWedgeSites = 16;
        public const int RecentXpCellRingSize = 16;
        public const double QuarryXpCellCooldownSeconds = 120.0;
        public const float EmptyPalletMassKg = PhysicalCarryState.EmptyPalletMassKg; // 18.0 kg
        public const float DefaultPalletSledHaulSpeedMultiplier = 0.42f;
        public const float MaxPalletSledUpslopeDeg = 14.0f;

        /// <summary>
        /// Alan 4: Tas ocagi kama/tuy (QuarryFeatherAndWedges) yarma noktasi kaydi (0-GC, Save/Load uyumlu).
        /// </summary>
        public struct QuarryWedgeSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public QuarryWedgeSplitState SplitState;
            public int InsertedWedgeCount;
            public bool HasWaterFill;
            public float ColdDrillAccum;
            public bool IsActive;
        }

        private struct RecentXpCellEntry
        {
            public int CellX;
            public int CellY;
            public int CellZ;
            public double LastAwardedTimeSec;
            public bool IsValid;
        }

        /// <summary>
        /// Faz U4: Sahada yerlestirilen ahsap tugla/kiremit kalibi kaydi (0-GC). Kalip ASLA firina girmez!
        /// </summary>
        public struct BrickMoldSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public BrickMoldInstance Mold;
            public byte LoadedClaySubId;
            public bool IsActive;
        }

        /// <summary>
        /// Alan C.2 (Q-C2): Ucretsiz Kil Yogurma Cukuru kaydi (0-GC). 2 ham kil + 1 kum + 1 su (+1 lif) -> 4 yogrulmus kil (SubId=1).
        /// </summary>
        public struct TemperingPitSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public bool HasBatch;
            public bool IsAdobeMix;
            public byte ClayUnits;
            public byte SandUnits;
            public byte FiberUnits;
            public bool HasWater;
            public bool IsActive;
        }

        /// <summary>
        /// Faz U4: Kurutma rafi (IsSheltered=true) veya acik hava hack sirasi (IsSheltered=false) (0-GC).
        /// </summary>
        public struct BrickDryingRackSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public float YawDegrees;
            public bool IsSheltered;
            public int OccupiedSlotCount;
            public bool IsActive;
        }

        /// <summary>
        /// Faz U4: Sahadaki ClampKiln (16..64 kuru yesil tugla) kaydi (0-GC).
        /// </summary>
        public struct ClampKilnSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public ClampKilnRecord Kiln;
            public bool IsActive;
        }

        /// <summary>
        /// Faz U2/U4: Dolu paleti Survival'da fiziksel olarak cekmek icin Palet Kizagi (PalletSled) kaydi (0-GC).
        /// </summary>
        public struct PalletSledSiteRecord
        {
            public uint Id;
            public SysVec3 Position;
            public float YawDegrees;
            public uint LoadedPileId;
            public bool IsActive;
        }

        public const float DefaultTarpaulinShedShelterRadiusM = 2.60f;
        public const float DefaultTarpaulinShedCanopyHeightM = 2.30f;
        public const float DefaultSiteBrazierHeatRadiusM = ConcreteMixConstants.SiteBrazierProtectionRadiusM; // 4.5m
        public const float SiteBrazierPeakWarmthBonusC = 18.0f;
        public const float SiteBrazierSecondsPerFuelUnit = 180.0f;
        public const float AutoBellowsKilnLinkRadiusM = 4.50f;

        public const float StandardPileSupplyRadiusMeters = MortarConstants.SitePileRadiusMeters;          // 8.0m
        public const float CraneBoostedPileSupplyRadiusMeters = MortarConstants.SitePileCraneRadiusMeters; // 14.0m
        public const float MinFurnaceCombustibleClearanceMeters = 1.20f;

        private readonly SiteMaterialPileRecord[] _sitePiles = new SiteMaterialPileRecord[MaxSitePiles];
        private readonly float[] _pileRainMoisture01 = new float[MaxSitePiles];
        private readonly byte[] _pileSpoiledFlags = new byte[MaxSitePiles];
        private readonly ArchitecturalStationRecord[] _stations = new ArchitecturalStationRecord[MaxArchitecturalStations];
        private readonly SiteTarpaulinShedRecord[] _tarpaulinSheds = new SiteTarpaulinShedRecord[MaxTarpaulinSheds];
        private readonly SiteBrazierRecord[] _siteBraziers = new SiteBrazierRecord[MaxSiteBraziers];
        private readonly BrickMoldSiteRecord[] _brickMolds = new BrickMoldSiteRecord[MaxBrickMolds];
        private readonly BrickDryingRackSiteRecord[] _dryingRacks = new BrickDryingRackSiteRecord[MaxBrickDryingRacks];
        private readonly DryingBrickSlot[] _dryingRackSlots = new DryingBrickSlot[MaxBrickDryingRacks * MaxSlotsPerDryingRack];
        private readonly byte[] _dryingRackSlotOccupied = new byte[MaxBrickDryingRacks * MaxSlotsPerDryingRack];
        private readonly ClampKilnSiteRecord[] _clampKilns = new ClampKilnSiteRecord[MaxClampKilns];
        private readonly TemperingPitSiteRecord[] _temperingPits = new TemperingPitSiteRecord[MaxTemperingPits];
        private readonly PalletSledSiteRecord[] _palletSleds = new PalletSledSiteRecord[MaxPalletSleds];
        private readonly QuarryWedgeSiteRecord[] _quarryWedgeSites = new QuarryWedgeSiteRecord[MaxQuarryWedgeSites];
        private readonly RecentXpCellEntry[] _recentXpCells = new RecentXpCellEntry[RecentXpCellRingSize];
        private int _recentXpCellWriteIdx;
        private readonly Ashlar4FaceState[] _stationAshlarStates = new Ashlar4FaceState[MaxArchitecturalStations];
        private readonly PotashGlassBatch[] _stationGlassBatches = new PotashGlassBatch[MaxArchitecturalStations];
        private readonly HeatedSteelForgeState[] _stationSteelForgeStates = new HeatedSteelForgeState[MaxArchitecturalStations];
        private readonly ClampKilnRecord[] _masonryKilnCeramicBatches = new ClampKilnRecord[MaxArchitecturalStations];
        private readonly byte[] _masonryKilnHasCeramicBatch = new byte[MaxArchitecturalStations];
        private readonly byte[] _windmillClinkerInputBatches = new byte[MaxTrackedWindmills];
        private readonly byte[] _windmillReadyCementBags = new byte[MaxTrackedWindmills];
        private readonly float[] _windmillClinkerWorkSec = new float[MaxTrackedWindmills];

        // Faz R5.2: MechanicalTorqueNetworkSystem paralel dugum metadata dizileri (0-GC sabit dizi)
        private readonly SysVec3[] _torqueNodePositions = new SysVec3[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly uint[] _torqueNodeLinkedStationIds = new uint[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly int[] _crusherInputItemIds = new int[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly int[] _crusherInputCounts = new int[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly int[] _crusherOutputItemIds = new int[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly int[] _crusherOutputCounts = new int[MechanicalTorqueNetworkSystem.MaxNodes];

        private readonly StringBuilder _torqueSummaryScratch = new StringBuilder(128);
        private string _cachedTorqueSummary = "TORK AGI: Bos (0 dugum / 0 mil)";
        private int _cachedTorqueNodeCount = -1;
        private int _cachedTorqueLinkCount = -1;
        private uint _cachedTorqueRunningMask = uint.MaxValue;
        private uint _nextId = 1u;

        public readonly MechanicalTorqueNetworkSystem TorqueNetwork = new();
        public readonly SiteBomTrackerBuffer SiteBomTracker = new();

        private static readonly PrimitiveCraftOutputId[] MasonryKilnProfiles =
        {
            PrimitiveCraftOutputId.QuicklimePowder,
            PrimitiveCraftOutputId.FiredClayBrick,
            PrimitiveCraftOutputId.RoofClayTile,
            PrimitiveCraftOutputId.EnglishBondBrickMasonry,
            PrimitiveCraftOutputId.CementClinkerNodule
        };

        private static readonly PrimitiveCraftOutputId[] MasonsChiselProfiles =
        {
            PrimitiveCraftOutputId.CutAshlarStone,
            PrimitiveCraftOutputId.DressedMarbleBlock,
            PrimitiveCraftOutputId.CrushedLimeAggregate,
            PrimitiveCraftOutputId.PozzolanaVolcanicAsh,
            PrimitiveCraftOutputId.PortlandCementBag
        };

        private static readonly PrimitiveCraftOutputId[] GlassFurnaceProfiles =
        {
            PrimitiveCraftOutputId.LeadedGlassPane
        };

        private static readonly PrimitiveCraftOutputId[] SteelRebarProfiles =
        {
            PrimitiveCraftOutputId.SteelRebarBundle,
            PrimitiveCraftOutputId.TimberWedgeShoringProp,
            PrimitiveCraftOutputId.SteelAnchorBoltSet,
            PrimitiveCraftOutputId.SteelHBeamColumn,
            PrimitiveCraftOutputId.SteelGuyWireBrace,
            PrimitiveCraftOutputId.SteelXBraceAndDeck,
            PrimitiveCraftOutputId.FloorJoistIronStrap,
            PrimitiveCraftOutputId.IronTampingRod,
            PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin
        };

        private static readonly PrimitiveCraftOutputId[] HandQuernStoneProfiles =
        {
            PrimitiveCraftOutputId.PortlandCementBag,
            PrimitiveCraftOutputId.CrushedLimeAggregate,
            PrimitiveCraftOutputId.PozzolanaVolcanicAsh
        };

        private static readonly PrimitiveCraftOutputId[] MortarSlakingTroughProfiles =
        {
            PrimitiveCraftOutputId.SlakedLimePaste,
            PrimitiveCraftOutputId.LimeMortarMix,
            PrimitiveCraftOutputId.AdobeBrickBlock
        };

        private static readonly PrimitiveCraftOutputId[] ConcreteMixingTroughProfiles =
        {
            PrimitiveCraftOutputId.FreshConcreteBucket,
            PrimitiveCraftOutputId.GrobetonLevelingBucket,
            PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket,
            PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket
        };

        public int ActiveSitePileCount { get; private set; }
        public int ActiveArchitecturalStationCount { get; private set; }
        public int ActiveTarpaulinShedCount { get; private set; }
        public int ActiveSiteBrazierCount { get; private set; }
        public int ActiveBrickMoldCount { get; private set; }
        public int ActiveDryingRackCount { get; private set; }
        public int ActiveClampKilnCount { get; private set; }
        public int ActiveTemperingPitCount { get; private set; }
        public int ActivePalletSledCount { get; private set; }
        public int ActiveQuarryWedgeSiteCount { get; private set; }
        public uint LastModifiedPileId { get; private set; }

        public ReadOnlySpan<SiteMaterialPileRecord> SitePilesSpan => _sitePiles;
        public ReadOnlySpan<ArchitecturalStationRecord> StationsSpan => _stations;
        public ReadOnlySpan<SiteTarpaulinShedRecord> TarpaulinShedsSpan => _tarpaulinSheds;
        public ReadOnlySpan<SiteBrazierRecord> SiteBraziersSpan => _siteBraziers;
        public ReadOnlySpan<BrickMoldSiteRecord> BrickMoldsSpan => _brickMolds;
        public ReadOnlySpan<BrickDryingRackSiteRecord> DryingRacksSpan => _dryingRacks;
        public ReadOnlySpan<ClampKilnSiteRecord> ClampKilnsSpan => _clampKilns;
        public ReadOnlySpan<TemperingPitSiteRecord> TemperingPitsSpan => _temperingPits;
        public ReadOnlySpan<PalletSledSiteRecord> PalletSledsSpan => _palletSleds;
        public ReadOnlySpan<QuarryWedgeSiteRecord> QuarryWedgeSitesSpan => _quarryWedgeSites;

        public void ClearAll()
        {
            Array.Clear(_sitePiles, 0, _sitePiles.Length);
            Array.Clear(_pileRainMoisture01, 0, _pileRainMoisture01.Length);
            Array.Clear(_pileSpoiledFlags, 0, _pileSpoiledFlags.Length);
            Array.Clear(_stations, 0, _stations.Length);
            Array.Clear(_tarpaulinSheds, 0, _tarpaulinSheds.Length);
            Array.Clear(_siteBraziers, 0, _siteBraziers.Length);
            Array.Clear(_brickMolds, 0, _brickMolds.Length);
            Array.Clear(_dryingRacks, 0, _dryingRacks.Length);
            Array.Clear(_dryingRackSlots, 0, _dryingRackSlots.Length);
            Array.Clear(_dryingRackSlotOccupied, 0, _dryingRackSlotOccupied.Length);
            Array.Clear(_clampKilns, 0, _clampKilns.Length);
            Array.Clear(_temperingPits, 0, _temperingPits.Length);
            Array.Clear(_palletSleds, 0, _palletSleds.Length);
            Array.Clear(_quarryWedgeSites, 0, _quarryWedgeSites.Length);
            Array.Clear(_recentXpCells, 0, _recentXpCells.Length);
            _recentXpCellWriteIdx = 0;
            Array.Clear(_stationAshlarStates, 0, _stationAshlarStates.Length);
            Array.Clear(_stationGlassBatches, 0, _stationGlassBatches.Length);
            Array.Clear(_stationSteelForgeStates, 0, _stationSteelForgeStates.Length);
            Array.Clear(_masonryKilnCeramicBatches, 0, _masonryKilnCeramicBatches.Length);
            Array.Clear(_masonryKilnHasCeramicBatch, 0, _masonryKilnHasCeramicBatch.Length);
            Array.Clear(_windmillClinkerInputBatches, 0, _windmillClinkerInputBatches.Length);
            Array.Clear(_windmillReadyCementBags, 0, _windmillReadyCementBags.Length);
            Array.Clear(_windmillClinkerWorkSec, 0, _windmillClinkerWorkSec.Length);
            Array.Clear(_torqueNodePositions, 0, _torqueNodePositions.Length);
            Array.Clear(_torqueNodeLinkedStationIds, 0, _torqueNodeLinkedStationIds.Length);
            Array.Clear(_crusherInputItemIds, 0, _crusherInputItemIds.Length);
            Array.Clear(_crusherInputCounts, 0, _crusherInputCounts.Length);
            Array.Clear(_crusherOutputItemIds, 0, _crusherOutputItemIds.Length);
            Array.Clear(_crusherOutputCounts, 0, _crusherOutputCounts.Length);
            TorqueNetwork.Clear();
            SiteBomTracker.Clear();
            _cachedTorqueNodeCount = -1;
            _cachedTorqueLinkCount = -1;
            _cachedTorqueRunningMask = uint.MaxValue;
            _cachedTorqueSummary = "TORK AGI: Bos (0 dugum / 0 mil)";
            ActiveSitePileCount = 0;
            ActiveArchitecturalStationCount = 0;
            ActiveTarpaulinShedCount = 0;
            ActiveSiteBrazierCount = 0;
            ActiveBrickMoldCount = 0;
            ActiveDryingRackCount = 0;
            ActiveClampKilnCount = 0;
            ActiveTemperingPitCount = 0;
            ActivePalletSledCount = 0;
            ActiveQuarryWedgeSiteCount = 0;
            LastModifiedPileId = 0u;
            _nextId = 1u;
        }

        public static int GetDefaultPileCapacity(SiteMaterialPileKind kind) => kind switch
        {
            SiteMaterialPileKind.LogStack => 16,
            SiteMaterialPileKind.StoneBrickPallet => 64,
            SiteMaterialPileKind.TimberStack => 48,
            SiteMaterialPileKind.MortarTrough => 32,
            SiteMaterialPileKind.SteelAndRebarRack => 24,
            SiteMaterialPileKind.CementAndLimeStack => 32,
            SiteMaterialPileKind.ConcreteMixingTrough => 32,
            SiteMaterialPileKind.SpoilPile => 64,
            _ => 32
        };

        public bool TryGetSitePileById(uint pileId, out SiteMaterialPileRecord record)
        {
            if (pileId != 0u)
            {
                for (int i = 0; i < _sitePiles.Length; i++)
                {
                    if (_sitePiles[i].IsActive && _sitePiles[i].Id == pileId)
                    {
                        record = _sitePiles[i];
                        return true;
                    }
                }
            }
            record = default;
            return false;
        }

        public bool TryFindNearestSitePile(
            SysVec3 pos,
            float maxDistM,
            out SiteMaterialPileRecord record,
            SiteMaterialPileKind? filterKind = null,
            bool requireStock = false)
        {
            record = default;
            float bestSq = maxDistM * maxDistM;
            int bestIdx = -1;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive) continue;
                if (filterKind.HasValue && pile.Kind != filterKind.Value) continue;
                if (requireStock && pile.CurrentCount <= 0) continue;

                float dSq = SysVec3.DistanceSquared(pos, pile.Position);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;
            record = _sitePiles[bestIdx];
            return true;
        }

        public bool TryFindNearestSitePileByMaterial(
            SysVec3 pos,
            float maxDistM,
            byte materialId,
            out SiteMaterialPileRecord record,
            bool requireStock = false)
        {
            record = default;
            float bestSq = maxDistM * maxDistM;
            int bestIdx = -1;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive) continue;
                if (materialId != 0 && pile.MaterialId != materialId) continue;
                if (requireStock && pile.CurrentCount <= 0) continue;

                float dSq = SysVec3.DistanceSquared(pos, pile.Position);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;
            record = _sitePiles[bestIdx];
            return true;
        }

        public bool TryConsumeFromSpecificSitePile(uint pileId, int requiredCount, out int remainingInPile)
        {
            remainingInPile = 0;
            if (pileId == 0u) return false;
            if (requiredCount <= 0) return true;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Id != pileId) continue;
                if (pile.CurrentCount < requiredCount)
                {
                    remainingInPile = pile.CurrentCount;
                    return false;
                }
                pile.CurrentCount -= requiredCount;
                remainingInPile = pile.CurrentCount;
                if (pile.CurrentCount <= 0)
                {
                    pile.CurrentCount = 0;
                    // DOK1 U4-5: 0/64 bosalinca paletin kilitli MaterialId'si sifirlanir (baska malzeme icin tekrar kullanilabilir)
                    if (pile.Kind == SiteMaterialPileKind.StoneBrickPallet)
                    {
                        pile.MaterialId = MaterialIdCatalog.Air;
                    }
                }
                LastModifiedPileId = pileId;
                return true;
            }
            return false;
        }

        public bool TryCreateSiteMaterialPile(
            SiteMaterialPileKind kind,
            byte materialId,
            SysVec3 position,
            int initialCount,
            out uint pileId)
        {
            pileId = 0u;
            int slot = -1;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (!_sitePiles[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0) return false;

            int cap = GetDefaultPileCapacity(kind);
            pileId = _nextId++;
            _sitePiles[slot] = new SiteMaterialPileRecord
            {
                Id = pileId,
                Kind = kind,
                MaterialId = materialId,
                Position = position,
                CurrentCount = Math.Clamp(initialCount, 0, cap),
                MaxCapacity = cap,
                IsActive = true
            };
            ActiveSitePileCount++;
            LastModifiedPileId = pileId;
            return true;
        }

        public bool TrySetSitePileStockForTest(uint pileId, int targetCount, byte materialId = 0)
        {
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (!_sitePiles[i].IsActive || _sitePiles[i].Id != pileId) continue;
                int cap = _sitePiles[i].MaxCapacity;
                _sitePiles[i].CurrentCount = Math.Clamp(targetCount, 0, cap);
                if (materialId != 0) _sitePiles[i].MaterialId = materialId;
                LastModifiedPileId = pileId;
                return true;
            }
            return false;
        }

        public bool TryRelocateSiteMaterialPile(uint pileId, SysVec3 newPosition, out SiteMaterialPileKind kind)
        {
            kind = SiteMaterialPileKind.StoneBrickPallet;
            if (pileId == 0u) return false;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Id != pileId) continue;
                pile.Position = newPosition;
                kind = pile.Kind;
                LastModifiedPileId = pileId;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Alan 6 P1: Bos palet (CurrentCount == 0) veya birebir MaterialId eslesmesi sartini zorunlu kilan
        /// guvenli toplu yigin aktarimi.
        /// </summary>
        public int BulkDepositIntoPile(uint pileId, int amountToDeposit, byte incomingMaterialId)
        {
            if (amountToDeposit <= 0) return 0;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Id != pileId) continue;

                bool isEmptyPallet = pile.CurrentCount == 0;
                bool exactMaterialMatch = incomingMaterialId != MaterialIdCatalog.Air && pile.MaterialId == incomingMaterialId;
                if (!isEmptyPallet && !exactMaterialMatch)
                {
                    return 0;
                }

                int free = Math.Max(0, pile.MaxCapacity - pile.CurrentCount);
                int added = Math.Min(free, amountToDeposit);
                if (added > 0)
                {
                    if (isEmptyPallet && incomingMaterialId != MaterialIdCatalog.Air)
                    {
                        pile.MaterialId = incomingMaterialId;
                    }
                    pile.CurrentCount += added;
                    LastModifiedPileId = pileId;
                }
                return added;
            }
            return 0;
        }

        public bool TryConsumeFromNearestSitePile(
            SysVec3 buildPos,
            byte materialId,
            int requiredCount,
            bool hasHoistBoostInRange,
            out int remainingInPile,
            out float effectiveRadiusMeters)
        {
            return TryConsumeFromNearestSitePileWithId(
                buildPos, materialId, requiredCount, hasHoistBoostInRange,
                out _, out remainingInPile, out effectiveRadiusMeters);
        }

        public bool TryConsumeFromNearestSitePileWithId(
            SysVec3 buildPos,
            byte materialId,
            int requiredCount,
            bool hasHoistBoostInRange,
            out uint consumedPileId,
            out int remainingInPile,
            out float effectiveRadiusMeters)
        {
            consumedPileId = 0u;
            remainingInPile = 0;
            effectiveRadiusMeters = hasHoistBoostInRange ? CraneBoostedPileSupplyRadiusMeters : StandardPileSupplyRadiusMeters;
            if (requiredCount <= 0) return true;

            int bestIdx = -1;
            float bestDistSq = float.MaxValue;
            float rSq = effectiveRadiusMeters * effectiveRadiusMeters;

            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.CurrentCount < requiredCount) continue;
                if (materialId != 0 && pile.MaterialId != materialId) continue;

                float distSq = SysVec3.DistanceSquared(buildPos, pile.Position);
                if (distSq <= rSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            _sitePiles[bestIdx].CurrentCount -= requiredCount;
            consumedPileId = _sitePiles[bestIdx].Id;
            remainingInPile = _sitePiles[bestIdx].CurrentCount;
            if (_sitePiles[bestIdx].CurrentCount <= 0)
            {
                _sitePiles[bestIdx].CurrentCount = 0;
                if (_sitePiles[bestIdx].Kind == SiteMaterialPileKind.StoneBrickPallet)
                {
                    _sitePiles[bestIdx].MaterialId = MaterialIdCatalog.Air;
                }
            }
            LastModifiedPileId = consumedPileId;
            return true;
        }

        public bool TryWithdrawFromSitePile(uint pileId, int maxAmount, out byte materialId, out int withdrawnCount)
        {
            materialId = MaterialIdCatalog.Air;
            withdrawnCount = 0;
            if (maxAmount <= 0) return false;

            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Id != pileId || pile.CurrentCount <= 0) continue;
                int take = Math.Min(maxAmount, pile.CurrentCount);
                pile.CurrentCount -= take;
                materialId = pile.MaterialId;
                withdrawnCount = take;
                if (pile.CurrentCount <= 0)
                {
                    pile.CurrentCount = 0;
                    if (pile.Kind == SiteMaterialPileKind.StoneBrickPallet)
                    {
                        pile.MaterialId = MaterialIdCatalog.Air;
                    }
                }
                LastModifiedPileId = pileId;
                return true;
            }
            return false;
        }

        public const string LogTagR75GlbBind = "[R7.5-GLB-BIND]";
        public const string TarpaulinShedGlbAssetId = "SiteTarpaulinShed";
        public const string SiteBrazierGlbAssetId = "SiteBrazier";

        public static bool TryResolveRevisionGlbAssetIdForStation(ArchitecturalStationType stationType, out string assetId)
        {
            switch (stationType)
            {
                case ArchitecturalStationType.HandQuernStone:
                    assetId = "HandQuernStone";
                    return true;
                case ArchitecturalStationType.ConcreteMixingTrough:
                    assetId = "ConcreteMixingTrough";
                    return true;
                case ArchitecturalStationType.MortarSlakingTrough:
                    assetId = "MortarSlakingTrough";
                    return true;
                default:
                    assetId = string.Empty;
                    return false;
            }
        }

        public static bool TryResolveRevisionGlbAssetIdForTorqueNode(MechanicalTorqueNetworkSystem.NodeKind nodeKind, out string assetId)
        {
            switch (nodeKind)
            {
                case MechanicalTorqueNetworkSystem.NodeKind.Waterwheel:
                    assetId = "WaterwheelAssembly";
                    return true;
                case MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer:
                    assetId = "ContinuousPaddleMixer";
                    return true;
                case MechanicalTorqueNetworkSystem.NodeKind.AutoBellows:
                    assetId = "MechanicalAutoBellows";
                    return true;
                case MechanicalTorqueNetworkSystem.NodeKind.LatheBench:
                    assetId = "LatheAndAnvilStation";
                    return true;
                case MechanicalTorqueNetworkSystem.NodeKind.SteamEngine:
                    assetId = "SteamEngineBlock";
                    return true;
                default:
                    assetId = string.Empty;
                    return false;
            }
        }

        public static bool TryResolveRevisionGlbAssetIdForTroughPile(SiteMaterialPileKind pileKind, byte materialId, out string assetId)
        {
            if (pileKind == SiteMaterialPileKind.ConcreteMixingTrough ||
                (pileKind == SiteMaterialPileKind.MortarTrough && materialId == MaterialIdCatalog.WetPortlandConcrete))
            {
                assetId = "ConcreteMixingTrough";
                return true;
            }
            if (pileKind == SiteMaterialPileKind.MortarTrough)
            {
                assetId = "MortarSlakingTrough";
                return true;
            }
            assetId = string.Empty;
            return false;
        }

        public static CraftStationKind MapStationTypeToCatalogKind(ArchitecturalStationType stationType) => stationType switch
        {
            ArchitecturalStationType.MasonryKiln => CraftStationKind.LimeAndBrickKiln,
            ArchitecturalStationType.MasonsChiselTable => CraftStationKind.MasonsChiselTable,
            ArchitecturalStationType.GlassPotFurnace => CraftStationKind.GlassPotFurnace,
            ArchitecturalStationType.SteelRebarBench => CraftStationKind.SteelRebarBench,
            ArchitecturalStationType.HandQuernStone => CraftStationKind.HandQuernStone,
            ArchitecturalStationType.ConcreteMixingTrough => CraftStationKind.ConcreteMixingTrough,
            ArchitecturalStationType.MortarSlakingTrough => CraftStationKind.MortarSlakingTrough,
            _ => CraftStationKind.MasonsChiselTable
        };

        public static string GetStationTurkishName(ArchitecturalStationType stationType) => stationType switch
        {
            ArchitecturalStationType.MasonryKiln => "Kireç, Tuğla & Çimento Fırını (900/950/1450°C)",
            ArchitecturalStationType.MasonsChiselTable => "Taşçı Yontma Tezgâhı",
            ArchitecturalStationType.GlassPotFurnace => "Cam Ergitme Ocağı (1150°C)",
            ArchitecturalStationType.SteelRebarBench => "Çelik Hadde & Donatı Tezgâhı",
            ArchitecturalStationType.HandQuernStone => "El Değirmeni Taşı (Klinker → Portland Çimentosu)",
            ArchitecturalStationType.ConcreteMixingTrough => "Beton Karma Teknesi (4 Karışım & Pot-Life)",
            ArchitecturalStationType.MortarSlakingTrough => "Kireç Söndürme & Harç Teknesi (CaO+Su → Ca(OH)₂)",
            _ => "Mimari İşleme İstasyonu"
        };

        public static ReadOnlySpan<PrimitiveCraftOutputId> GetStationProfileOutputs(ArchitecturalStationType stationType) => stationType switch
        {
            ArchitecturalStationType.MasonryKiln => MasonryKilnProfiles,
            ArchitecturalStationType.MasonsChiselTable => MasonsChiselProfiles,
            ArchitecturalStationType.GlassPotFurnace => GlassFurnaceProfiles,
            ArchitecturalStationType.SteelRebarBench => SteelRebarProfiles,
            ArchitecturalStationType.HandQuernStone => HandQuernStoneProfiles,
            ArchitecturalStationType.ConcreteMixingTrough => ConcreteMixingTroughProfiles,
            ArchitecturalStationType.MortarSlakingTrough => MortarSlakingTroughProfiles,
            _ => MasonsChiselProfiles
        };

        public static ConcreteMixKind ResolveMixKindForOutput(PrimitiveCraftOutputId outputId) => outputId switch
        {
            PrimitiveCraftOutputId.GrobetonLevelingBucket => ConcreteMixKind.Grobeton,
            PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket => ConcreteMixKind.RomanPozzolana,
            PrimitiveCraftOutputId.FreshConcreteBucket => ConcreteMixKind.StructuralC25,
            PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket => ConcreteMixKind.HydraulicResonanceC40,
            _ => ConcreteMixKind.None
        };

        public static bool IsThermalFurnaceStation(ArchitecturalStationType stationType) =>
            stationType == ArchitecturalStationType.MasonryKiln ||
            stationType == ArchitecturalStationType.GlassPotFurnace;

        public bool TryPlaceArchitecturalStation(
            ArchitecturalStationType stationType,
            SysVec3 position,
            float yawDegrees,
            bool isEnclosedInterior,
            bool isOnNonCombustibleFloor,
            bool hasChimneyOrVent,
            float distanceToCombustibleWallMeters,
            bool hasStoneFirebackOrCollar,
            out uint stationId,
            out string feedback)
        {
            stationId = 0u;
            if (IsThermalFurnaceStation(stationType))
            {
                if (!isOnNonCombustibleFloor)
                {
                    feedback = "⚠️ Yüksek sıcaklıklı fırın yanıcı ahşap döşeme üstüne kurulamaz (taş/tuğla zemin gerekir)!";
                    return false;
                }
                if (isEnclosedInterior && !hasChimneyOrVent)
                {
                    feedback = "⚠️ Kapalı iç mekânda fırın kurmak için baca veya duman menfezi zorunludur!";
                    return false;
                }
                if (!hasStoneFirebackOrCollar && distanceToCombustibleWallMeters < MinFurnaceCombustibleClearanceMeters)
                {
                    feedback = "⚠️ Yanıcı ahşap duvara 1.20m'den yakın fırın için taş yangın kalkanı gerekir!";
                    return false;
                }
            }

            int slot = -1;
            for (int i = 0; i < _stations.Length; i++)
            {
                if (!_stations[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0)
            {
                feedback = "⚠️ Şantiye istasyon kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<PrimitiveCraftOutputId> profiles = GetStationProfileOutputs(stationType);
            PrimitiveCraftOutputId defaultOut = profiles.Length > 0 ? profiles[0] : PrimitiveCraftOutputId.CutAshlarStone;
            ConfigureStationRecipeParams(stationType, defaultOut, out float targetTemp, out float procSec, out byte reqStrikes);

            stationId = _nextId++;
            _stations[slot] = new ArchitecturalStationRecord
            {
                Id = stationId,
                StationType = stationType,
                Position = position,
                YawDegrees = NormalizeYaw360(yawDegrees),
                SelectedProfileIndex = 0,
                LoadedRawCount = 0,
                FuelCount = 0,
                ReadyOutputCount = 0,
                ActiveOutputId = defaultOut,
                CurrentTempCelsius = 20.0f,
                TargetTempCelsius = targetTemp,
                ProcessProgressSec = 0.0f,
                ProcessRequiredSec = procSec,
                CurrentToolStrikes = 0,
                RequiredToolStrikes = reqStrikes,
                IsLit = false,
                HasBellowsAttached = stationType == ArchitecturalStationType.GlassPotFurnace,
                IsActive = true,
                ActiveConcreteMix = ResolveMixKindForOutput(defaultOut)
            };
            ActiveArchitecturalStationCount++;
            feedback = $"🛠️ {GetStationTurkishName(stationType)} kuruldu! ([Sağ Tık] Hammadde Yükle | [V] Profil Seç | [Sol Tık] İşle/Yak | [E] Al)";
            return true;
        }

        public bool CycleStationProfile(
            uint stationId,
            int delta,
            out PrimitiveCraftOutputId selectedOutput,
            out string feedback)
        {
            selectedOutput = PrimitiveCraftOutputId.None;
            feedback = string.Empty;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId) continue;

                ReadOnlySpan<PrimitiveCraftOutputId> profiles = GetStationProfileOutputs(st.StationType);
                if (profiles.Length == 0) return false;

                int next = ((int)st.SelectedProfileIndex + delta) % profiles.Length;
                if (next < 0) next += profiles.Length;
                st.SelectedProfileIndex = (byte)next;
                st.ActiveOutputId = profiles[next];
                st.ActiveConcreteMix = ResolveMixKindForOutput(st.ActiveOutputId);
                st.CurrentToolStrikes = 0;
                ConfigureStationRecipeParams(st.StationType, st.ActiveOutputId, out st.TargetTempCelsius, out st.ProcessRequiredSec, out st.RequiredToolStrikes);
                selectedOutput = st.ActiveOutputId;

                string outTitle;
                if (st.StationType == ArchitecturalStationType.ConcreteMixingTrough && st.ActiveConcreteMix != ConcreteMixKind.None)
                {
                    ConcreteMixProfile prof = ConcreteMixConstants.GetProfile(st.ActiveConcreteMix);
                    outTitle = $"{prof.DisplayName} [{prof.VolumetricRatioLabel} | Pot-Life: {(int)(prof.PotLifeSeconds / 60f)} dk]";
                }
                else if (PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(st.ActiveOutputId, out ConcreteChemistryItemRecipe chemRec))
                {
                    outTitle = $"{chemRec.DisplayName} (×{chemRec.OutputCount})";
                }
                else if (PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(st.ActiveOutputId, out BuildingProcessRecipe rec))
                {
                    outTitle = $"{rec.DisplayName} [{rec.IngredientsSummary}]";
                }
                else
                {
                    outTitle = st.ActiveOutputId.ToString();
                }
                feedback = $"🔄 {GetStationTurkishName(st.StationType)} Profil [{next + 1}/{profiles.Length}]: {outTitle}";
                return true;
            }
            return false;
        }

        public bool TryLoadStationInput(
            uint stationId,
            int rawUnits,
            int fuelUnits,
            bool attachBellows,
            out string feedback)
        {
            feedback = string.Empty;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId) continue;

                if (attachBellows && !st.HasBellowsAttached)
                {
                    st.HasBellowsAttached = true;
                    feedback = $"💨 {GetStationTurkishName(st.StationType)} üzerine Deri Körük takıldı (1450 °C Çimento Klinkeri kilidi açıldı)!";
                    return true;
                }

                if (rawUnits > 0)
                {
                    st.LoadedRawCount = (byte)Math.Clamp(st.LoadedRawCount + rawUnits, 0, 32);
                }
                if (fuelUnits > 0)
                {
                    st.FuelCount = (byte)Math.Clamp(st.FuelCount + fuelUnits, 0, 32);
                }

                feedback = $"📥 {GetStationTurkishName(st.StationType)}: Hammadde={st.LoadedRawCount}, Yakıt={st.FuelCount} yüklendi.";
                return true;
            }
            return false;
        }

        public bool TryStrikeOrOperateStation(
            uint stationId,
            bool isSparkIgnition,
            bool isBellowsPump,
            bool isCreativeMode,
            out PrimitiveCraftOutputId producedOutput,
            out int producedCount,
            out string feedback)
        {
            producedOutput = PrimitiveCraftOutputId.None;
            producedCount = 0;
            feedback = string.Empty;

            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId) continue;

                if (IsThermalFurnaceStation(st.StationType))
                {
                    if (isCreativeMode)
                    {
                        st.IsLit = true;
                        st.HasBellowsAttached = true;
                        st.CurrentTempCelsius = Math.Max(st.TargetTempCelsius, 1450.0f);
                        int yield = ResolveStationBatchYield(st.ActiveOutputId);
                        st.ReadyOutputCount = (byte)Math.Clamp(st.ReadyOutputCount + yield, 0, 64);
                        if (st.LoadedRawCount > 0) st.LoadedRawCount--;
                        producedOutput = st.ActiveOutputId;
                        producedCount = yield;
                        feedback = $"🔥 [F4] {GetStationTurkishName(st.StationType)} anında {st.TargetTempCelsius:0} °C pişirdi -> +{yield} hazır ([E] Al)!";
                        return true;
                    }

                    if (!st.IsLit)
                    {
                        if (!isSparkIgnition)
                        {
                            feedback = "⚠️ Fırını yakmak için elinize Çakmaktaşı alıp [Sol Tık] kıvılcım çakın!";
                            return false;
                        }
                        if (st.FuelCount == 0)
                        {
                            feedback = "⚠️ Fırında yakıt yok! [Sağ Tık] ile Odun veya Odun Kömürü yükleyin.";
                            return false;
                        }
                        st.IsLit = true;
                        st.CurrentTempCelsius = Math.Max(st.CurrentTempCelsius, 420.0f);
                        feedback = $"🔥 {GetStationTurkishName(st.StationType)} tutuşturuldu! Hedef: {st.TargetTempCelsius:0} °C.";
                        return true;
                    }

                    if (isBellowsPump)
                    {
                        if (st.TargetTempCelsius >= 1400.0f && !st.HasBellowsAttached)
                        {
                            feedback = "⚠️ 1450 °C Çimento Klinkeri için fırına önce [Sağ Tık] ile Deri Körük takmalısınız!";
                            return false;
                        }
                        float maxReachable = st.HasBellowsAttached ? 1500.0f : 1020.0f;
                        st.CurrentTempCelsius = Math.Min(maxReachable, st.CurrentTempCelsius + 145.0f);
                        feedback = $"💨 Körük pompalandı -> Fırın sıcaklığı: {st.CurrentTempCelsius:0} °C / {st.TargetTempCelsius:0} °C";
                        return true;
                    }

                    feedback = $"🔥 Fırın çalışıyor: {st.CurrentTempCelsius:0} °C / {st.TargetTempCelsius:0} °C (İlerleme: {st.ProcessProgressSec:0.0}/{st.ProcessRequiredSec:0.0} sn, Hazır: {st.ReadyOutputCount})";
                    return true;
                }

                if (st.StationType == ArchitecturalStationType.ConcreteMixingTrough && st.IsSolidifiedExpiredBatch)
                {
                    st.IsSolidifiedExpiredBatch = false;
                    st.ReadyOutputCount = 0;
                    st.PotLifeRemainingSec = 0f;
                    st.PotLifeTotalSec = 0f;
                    feedback = "⛏️ Teknedeki donmuş beton kırılıp temizlendi — yeni karışım hazırlanabilir!";
                    return true;
                }

                if (!isCreativeMode && st.LoadedRawCount == 0)
                {
                    feedback = $"⚠️ {GetStationTurkishName(st.StationType)} boş! Önce [E] ile hammadde koyun ([Shift+E]/[R] ile profil seçin).";
                    return false;
                }

                byte req = Math.Max((byte)1, st.RequiredToolStrikes);
                bool hotForge = st.StationType == ArchitecturalStationType.SteelRebarBench && st.FuelCount > 0;
                st.CurrentToolStrikes = (isCreativeMode || hotForge) ? req : (byte)(st.CurrentToolStrikes + 1);
                if (st.CurrentToolStrikes < req)
                {
                    feedback = st.StationType switch
                    {
                        ArchitecturalStationType.HandQuernStone => $"🪨 El Değirmeni taşı çevriliyor ({st.CurrentToolStrikes}/{req} tur | Dayanıklılık harcanır)...",
                        ArchitecturalStationType.MortarSlakingTrough => $"💨 Sönmemiş kireç suyla söndürülüyor ({st.CurrentToolStrikes}/{req})...",
                        ArchitecturalStationType.ConcreteMixingTrough => $"🪣 Beton harcı karıştırılıyor ({st.CurrentToolStrikes}/{req})...",
                        _ => $"🔨 {GetStationTurkishName(st.StationType)} işleniyor ({st.CurrentToolStrikes}/{req} vuruş)..."
                    };
                    return true;
                }

                st.CurrentToolStrikes = 0;
                if (!isCreativeMode && hotForge && st.FuelCount > 0)
                {
                    st.FuelCount--;
                }
                if (!isCreativeMode && st.LoadedRawCount > 0)
                {
                    st.LoadedRawCount--;
                }
                int batchYield = ResolveStationBatchYield(st.ActiveOutputId);
                st.ReadyOutputCount = (byte)Math.Clamp(st.ReadyOutputCount + batchYield, 0, 64);
                producedOutput = st.ActiveOutputId;
                producedCount = batchYield;

                if (st.StationType == ArchitecturalStationType.MortarSlakingTrough &&
                    st.ActiveOutputId == PrimitiveCraftOutputId.SlakedLimePaste)
                {
                    st.PendingSteamBurst = true;
                    feedback = $"💨 Egzotermik Kireç Söndürme tamamlandı! Buhar çıkışı ile +{batchYield}× Sönmüş Kireç Macunu (Ca(OH)₂) hazır ([E] ile al)!";
                    return true;
                }

                if (st.StationType == ArchitecturalStationType.ConcreteMixingTrough)
                {
                    ConcreteMixKind mixKind = ResolveMixKindForOutput(st.ActiveOutputId);
                    if (mixKind == ConcreteMixKind.None) mixKind = ConcreteMixKind.StructuralC25;
                    st.ActiveConcreteMix = mixKind;
                    st.IsSolidifiedExpiredBatch = false;
                    ConcretePotLifeState pot = ConcreteMixChemistryEvaluator.StartPotLife(mixKind, emitLog: true);
                    st.PotLifeTotalSec = pot.TotalPotLifeSeconds;
                    st.PotLifeRemainingSec = pot.RemainingSeconds;
                    string mixTitle = ConcreteMixConstants.GetDisplayName(mixKind);
                    feedback = $"🪣 {mixTitle} karıştırıldı -> +{batchYield} kova hazır! (Pot-Life: {(int)(pot.TotalPotLifeSeconds / 60f)} dk | [E] ile al)";
                    return true;
                }

                feedback = $"✅ {GetStationTurkishName(st.StationType)} tamamlandı -> +{batchYield} hazır ([E] ile al)!";
                return true;
            }
            return false;
        }

        /// <summary>
        /// Dalga Q3.1 (QA-AK-22): Acikta kalan CementAndLimeStack yiginlarinin yagmur altinda gercek nem/topaklanma
        /// bozulmasini 0 B/kare GC ile ilerletir. SiteTarpaulinShed altindaki yiginlar %0 bozulur.
        /// </summary>
        public void StepRainBinderSpoilage(float dt, bool isRaining, out int newlySpoiledPileCount)
        {
            newlySpoiledPileCount = 0;
            if (dt <= 0f || !float.IsFinite(dt) || ActiveSitePileCount <= 0) return;

            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Kind != SiteMaterialPileKind.CementAndLimeStack || pile.CurrentCount <= 0)
                {
                    if (!pile.IsActive)
                    {
                        _pileRainMoisture01[i] = 0f;
                        _pileSpoiledFlags[i] = 0;
                    }
                    continue;
                }

                if (_pileSpoiledFlags[i] != 0)
                {
                    continue; // Kalici topaklanma: yagmur durunca sifirlanmaz!
                }

                bool sheltered = IsPointProtectedBySiteTarpaulinShed(pile.Position);
                if (isRaining && !sheltered)
                {
                    _pileRainMoisture01[i] = Math.Clamp(_pileRainMoisture01[i] + dt * 0.08f, 0f, 1.0f);
                    if (_pileRainMoisture01[i] >= 1.0f)
                    {
                        _pileSpoiledFlags[i] = 1;
                        newlySpoiledPileCount++;
                        RevisionDiagnosticLogger.LogEvent(
                            "[R5-RAIN]",
                            nameof(StepRainBinderSpoilage),
                            $"SpoiledBinderPile id={pile.Id} mat={pile.MaterialId} count={pile.CurrentCount} sheltered=false");
                    }
                }
                else if (_pileRainMoisture01[i] > 0f)
                {
                    float dryRate = IsPointWarmedBySiteBrazier(pile.Position) ? 0.06f : 0.02f;
                    _pileRainMoisture01[i] = Math.Max(0f, _pileRainMoisture01[i] - dt * dryRate);
                }
            }
        }

        public bool IsSitePileSpoiled(uint pileId)
        {
            if (pileId == 0u) return false;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (_sitePiles[i].IsActive && _sitePiles[i].Id == pileId)
                {
                    return _pileSpoiledFlags[i] != 0;
                }
            }
            return false;
        }

        public float GetSitePileRainMoisture01(uint pileId)
        {
            if (pileId == 0u) return 0f;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (_sitePiles[i].IsActive && _sitePiles[i].Id == pileId)
                {
                    return _pileRainMoisture01[i];
                }
            }
            return 0f;
        }

        public float GetSitePileBinderStrengthMultiplier(uint pileId)
        {
            if (pileId == 0u) return 1.0f;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (_sitePiles[i].IsActive && _sitePiles[i].Id == pileId)
                {
                    if (_pileSpoiledFlags[i] == 0) return 1.0f;
                    return _sitePiles[i].MaterialId == MaterialIdCatalog.LimeWashPlaster ? 0.0f : 0.15f;
                }
            }
            return 1.0f;
        }

        /// <summary>
        /// Dalga Q3.2 (QA-AK-24): ConcreteMixingTrough 4 beton karisimi icin gercek recete girdi dogrulamasi.
        /// </summary>
        public static bool EvaluateConcreteMixRecipeRequirements(
            ConcreteMixKind mixKind,
            int availableCementBags,
            int availableAggregateUnits,
            int availablePozzolanaUnits,
            int availableResonanceUnits,
            out int reqCement,
            out int reqAggregate,
            out int reqPozzolana,
            out int reqResonance,
            out string missingReason)
        {
            reqCement = 1;
            reqAggregate = 1;
            reqPozzolana = 0;
            reqResonance = 0;
            switch (mixKind)
            {
                case ConcreteMixKind.Grobeton:
                    reqCement = 1;
                    reqAggregate = 2;
                    break;
                case ConcreteMixKind.RomanPozzolana:
                    reqCement = 1;
                    reqAggregate = 1;
                    reqPozzolana = 1;
                    break;
                case ConcreteMixKind.HydraulicResonanceC40:
                    reqCement = 2;
                    reqAggregate = 2;
                    reqResonance = 1;
                    break;
                default:
                    reqCement = 1;
                    reqAggregate = 2;
                    break;
            }

            if (availableCementBags < reqCement)
            {
                missingReason = $"Eksik bağlayıcı: {reqCement}× Çimento/Kireç gerekir (Mevcut: {availableCementBags}).";
                return false;
            }
            if (availableAggregateUnits < reqAggregate)
            {
                missingReason = $"Eksik agrega/kum: {reqAggregate}× Kum/Çakıl gerekir (Mevcut: {availableAggregateUnits}).";
                return false;
            }
            if (availablePozzolanaUnits < reqPozzolana)
            {
                missingReason = $"Eksik puzolan: {reqPozzolana}× Volkanik Kül (Pozzolana) gerekir.";
                return false;
            }
            if (availableResonanceUnits < reqResonance)
            {
                missingReason = $"Eksik katkı: {reqResonance}× Rezonans Kristali gerekir.";
                return false;
            }
            missingReason = string.Empty;
            return true;
        }

        public bool TryPeekStationOutput(
            uint stationId,
            out PrimitiveCraftOutputId outputId,
            out int readyCount)
        {
            outputId = PrimitiveCraftOutputId.None;
            readyCount = 0;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref readonly ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId || st.ReadyOutputCount == 0) continue;
                outputId = st.ActiveOutputId;
                readyCount = st.ReadyOutputCount;
                return true;
            }
            return false;
        }

        public bool TryCommitStationOutputCollected(uint stationId, int consumedCount)
        {
            if (consumedCount <= 0) return false;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId || st.ReadyOutputCount == 0) continue;
                int actual = Math.Min(consumedCount, (int)st.ReadyOutputCount);
                st.ReadyOutputCount = (byte)(st.ReadyOutputCount - actual);
                return actual > 0;
            }
            return false;
        }

        public bool TryCollectStationOutput(
            uint stationId,
            out PrimitiveCraftOutputId outputId,
            out int collectedCount)
        {
            outputId = PrimitiveCraftOutputId.None;
            collectedCount = 0;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId || st.ReadyOutputCount == 0) continue;

                outputId = st.ActiveOutputId;
                collectedCount = st.ReadyOutputCount;
                st.ReadyOutputCount = 0;
                return true;
            }
            return false;
        }

        public bool TryRemoveArchitecturalStation(uint stationId, out ArchitecturalStationType removedType)
        {
            removedType = default;
            for (int i = 0; i < _stations.Length; i++)
            {
                if (!_stations[i].IsActive || _stations[i].Id != stationId) continue;
                removedType = _stations[i].StationType;
                _stations[i] = default;
                if (ActiveArchitecturalStationCount > 0) ActiveArchitecturalStationCount--;
                return true;
            }
            return false;
        }

        public void StepStationsAndWindmillClinker(
            float dt,
            float maxWindmillOmegaRadPerSec = 0f,
            bool isCreativeMode = false)
        {
            if (dt <= 0f) return;

            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive) continue;

                if (st.StationType == ArchitecturalStationType.ConcreteMixingTrough &&
                    st.ReadyOutputCount > 0 &&
                    st.PotLifeRemainingSec > 0f)
                {
                    // Alan 3 P0: Milsiz/uzaktan 14m yel degirmeni pot-life dondurma kisayolu kaldirildi.
                    // Yalnizca tekneye dogrudan fiziksel mil bagiyla calisan PaddleMixer (>= 20 Nm) bagliysa durur.
                    bool torqueMixerPowered = TorqueNetwork.IsMixerPoweredAtPos(st.Position.X, st.Position.Y, st.Position.Z);
                    st.IsContinuousMixerRunning = torqueMixerPowered;
                    bool mixerRunning = torqueMixerPowered;
                    if (mixerRunning)
                    {
                        st.PotLifeRemainingSec = MechanicalTorqueNetworkSystem.AdvanceConcretePotLifeSeconds(
                            st.PotLifeRemainingSec,
                            dt,
                            isMixerPowered: true);
                    }
                    else
                    {
                        ConcreteMixKind mixKind = st.ActiveConcreteMix != ConcreteMixKind.None
                            ? st.ActiveConcreteMix
                            : ConcreteMixKind.StructuralC25;
                        st.PotLifeRemainingSec = ConcreteMixChemistryEvaluator.StepPotLifeSeconds(
                            mixKind,
                            st.PotLifeRemainingSec,
                            dt,
                            isContinuousMixerRunning: false,
                            out bool justExpired,
                            isCreativeMode,
                            emitLogOnExpire: true);
                        if (justExpired)
                        {
                            st.ReadyOutputCount = 0;
                            st.IsSolidifiedExpiredBatch = true;
                        }
                    }
                    continue;
                }

                if (!IsThermalFurnaceStation(st.StationType)) continue;

                if (!st.IsLit)
                {
                    st.CurrentTempCelsius = Math.Max(20.0f, st.CurrentTempCelsius - dt * 18.0f);
                    continue;
                }

                if (!isCreativeMode && st.FuelCount == 0 && st.ProcessProgressSec <= 0.01f)
                {
                    st.IsLit = false;
                    continue;
                }

                float naturalPeak = st.HasBellowsAttached
                    ? Math.Max(st.TargetTempCelsius, 1460.0f)
                    : 980.0f;
                if (isCreativeMode)
                {
                    st.CurrentTempCelsius = Math.Max(st.TargetTempCelsius, 1460.0f);
                }
                else if (st.CurrentTempCelsius < naturalPeak)
                {
                    st.CurrentTempCelsius = Math.Min(naturalPeak, st.CurrentTempCelsius + dt * 42.0f);
                }

                if (st.LoadedRawCount > 0 && st.CurrentTempCelsius >= st.TargetTempCelsius - 15.0f)
                {
                    float speedMult = isCreativeMode ? 12.0f : 1.0f;
                    st.ProcessProgressSec += dt * speedMult;
                    if (st.ProcessProgressSec >= Math.Max(1.0f, st.ProcessRequiredSec))
                    {
                        st.ProcessProgressSec = 0.0f;
                        st.LoadedRawCount--;
                        if (!isCreativeMode && st.FuelCount > 0) st.FuelCount--;
                        int yield = ResolveStationBatchYield(st.ActiveOutputId);
                        st.ReadyOutputCount = (byte)Math.Clamp(st.ReadyOutputCount + yield, 0, 64);
                    }
                }
            }

            if (ActiveSiteBrazierCount > 0)
            {
                for (int b = 0; b < _siteBraziers.Length; b++)
                {
                    ref SiteBrazierRecord br = ref _siteBraziers[b];
                    if (!br.IsActive || !br.IsLit) continue;
                    if (isCreativeMode)
                    {
                        if (br.BurnRemainingSec < SiteBrazierSecondsPerFuelUnit)
                            br.BurnRemainingSec = SiteBrazierSecondsPerFuelUnit;
                        continue;
                    }

                    if (br.BurnRemainingSec > 0f)
                    {
                        br.BurnRemainingSec = Math.Max(0f, br.BurnRemainingSec - dt);
                    }

                    if (br.BurnRemainingSec <= 0f)
                    {
                        if (br.FuelCount > 0)
                        {
                            br.FuelCount--;
                            br.BurnRemainingSec = SiteBrazierSecondsPerFuelUnit;
                            RevisionDiagnosticLogger.LogEvent(
                                LogTagStation,
                                nameof(StepStationsAndWindmillClinker),
                                $"BrazierFuelStep id={br.Id} remFuel={br.FuelCount} burnSec={br.BurnRemainingSec:F0}");
                        }
                        else
                        {
                            br.IsLit = false;
                            RevisionDiagnosticLogger.LogEvent(
                                LogTagStation,
                                nameof(StepStationsAndWindmillClinker),
                                $"BrazierExtinguished id={br.Id}");
                        }
                    }
                }
            }

            float millSpeed = isCreativeMode ? 8.0f : Math.Max(0f, maxWindmillOmegaRadPerSec);
            if (millSpeed > 0.15f)
            {
                for (int w = 0; w < MaxTrackedWindmills; w++)
                {
                    if (_windmillClinkerInputBatches[w] == 0) continue;
                    _windmillClinkerWorkSec[w] += dt * (isCreativeMode ? 10.0f : Math.Clamp(millSpeed / 2.2f, 0.25f, 2.5f));
                    if (_windmillClinkerWorkSec[w] >= 12.0f)
                    {
                        _windmillClinkerWorkSec[w] = 0f;
                        _windmillClinkerInputBatches[w]--;
                        _windmillReadyCementBags[w] = (byte)Math.Clamp(_windmillReadyCementBags[w] + 4, 0, 64);
                    }
                }
            }
        }

        public bool TryLoadWindmillClinker(int windmillIndex, int batchesToLoad, out int totalQueued)
        {
            totalQueued = 0;
            if ((uint)windmillIndex >= MaxTrackedWindmills || batchesToLoad <= 0) return false;
            int free = 16 - _windmillClinkerInputBatches[windmillIndex];
            int add = Math.Clamp(batchesToLoad, 0, free);
            if (add <= 0)
            {
                totalQueued = _windmillClinkerInputBatches[windmillIndex];
                return false;
            }
            _windmillClinkerInputBatches[windmillIndex] = (byte)(_windmillClinkerInputBatches[windmillIndex] + add);
            totalQueued = _windmillClinkerInputBatches[windmillIndex];
            return true;
        }

        public bool TryCollectWindmillCement(int windmillIndex, out int collectedCementBags)
        {
            collectedCementBags = 0;
            if ((uint)windmillIndex >= MaxTrackedWindmills || _windmillReadyCementBags[windmillIndex] == 0)
            {
                return false;
            }
            collectedCementBags = _windmillReadyCementBags[windmillIndex];
            _windmillReadyCementBags[windmillIndex] = 0;
            return true;
        }

        public bool TryConsumePendingSteamBurst(out SysVec3 stationPos)
        {
            for (int i = 0; i < _stations.Length; i++)
            {
                if (_stations[i].IsActive && _stations[i].PendingSteamBurst)
                {
                    _stations[i].PendingSteamBurst = false;
                    stationPos = _stations[i].Position;
                    return true;
                }
            }
            stationPos = default;
            return false;
        }

        // ---------------------------------------------------------------- Faz R5.2-R5.5: Mekanik Tork Agi (0-GC)

        public int RegisterTorqueNode(
            MechanicalTorqueNetworkSystem.NodeKind kind,
            SysVec3 position,
            uint linkedStationId = 0u,
            bool autoLinkWithinRange = false)
        {
            int nodeId = TorqueNetwork.AddNode(kind, position.X, position.Y, position.Z);
            if (nodeId < 0) return -1;

            _torqueNodePositions[nodeId] = position;
            _torqueNodeLinkedStationIds[nodeId] = linkedStationId;
            _crusherInputItemIds[nodeId] = 0;
            _crusherInputCounts[nodeId] = 0;
            _crusherOutputItemIds[nodeId] = 0;
            _crusherOutputCounts[nodeId] = 0;

            int autoLinks = autoLinkWithinRange ? TorqueNetwork.AutoLinkWithinRange(nodeId) : 0;
            RevisionDiagnosticLogger.LogEvent(
                MechanicalTorqueNetworkSystem.LogTag,
                nameof(RegisterTorqueNode),
                $"Register node={nodeId} kind={kind} linkedStation={linkedStationId} autoLinks={autoLinks} activeNodes={TorqueNetwork.ActiveNodeCount}");
            return nodeId;
        }

        public bool UnregisterTorqueNode(int nodeId)
        {
            if (!TorqueNetwork.RemoveNode(nodeId)) return false;
            if ((uint)nodeId < MechanicalTorqueNetworkSystem.MaxNodes)
            {
                _torqueNodePositions[nodeId] = default;
                _torqueNodeLinkedStationIds[nodeId] = 0u;
                _crusherInputItemIds[nodeId] = 0;
                _crusherInputCounts[nodeId] = 0;
                _crusherOutputItemIds[nodeId] = 0;
                _crusherOutputCounts[nodeId] = 0;
            }
            return true;
        }

        public bool TryLinkTorqueShaft(
            int nodeA,
            int nodeB,
            out MechanicalTorqueNetworkSystem.LinkResult result,
            out string feedback)
        {
            result = TorqueNetwork.TryLink(nodeA, nodeB);
            if (result == MechanicalTorqueNetworkSystem.LinkResult.Linked)
            {
                float dist = TorqueNetwork.DistanceBetweenNodesM(nodeA, nodeB);
                feedback = $"⚙️ Mekanik mil bağlandı (Düğüm #{nodeA} <-> #{nodeB}, {dist:F1}m / {MechanicalTorqueNetworkSystem.MaxShaftLengthM:F1}m)!";
                return true;
            }

            feedback = result switch
            {
                MechanicalTorqueNetworkSystem.LinkResult.TooFar => $"⚠️ Mekanik mil en fazla {MechanicalTorqueNetworkSystem.MaxShaftLengthM:F1}m uzanabilir!",
                MechanicalTorqueNetworkSystem.LinkResult.Duplicate => "ℹ️ Bu iki tork düğümü zaten mil ile bağlı.",
                MechanicalTorqueNetworkSystem.LinkResult.LinkTableFull => "⚠️ Şantiye mekanik mil kapasitesi dolu!",
                _ => "⚠️ Geçersiz tork düğümü bağlantısı!"
            };
            return false;
        }

        public bool UnlinkTorqueShaft(int nodeA, int nodeB) => TorqueNetwork.Unlink(nodeA, nodeB);

        public bool TryLoadCrusherInput(int crusherNodeId, int inputItemKindId, int count)
        {
            if (!TorqueNetwork.IsValidNode(crusherNodeId) ||
                TorqueNetwork.GetNodeKind(crusherNodeId) != MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher ||
                count <= 0 ||
                !MechanicalTorqueNetworkSystem.TryGetCrusherRecipe(inputItemKindId, out _))
            {
                return false;
            }

            if (_crusherInputCounts[crusherNodeId] > 0 && _crusherInputItemIds[crusherNodeId] != inputItemKindId)
            {
                return false;
            }

            _crusherInputItemIds[crusherNodeId] = inputItemKindId;
            _crusherInputCounts[crusherNodeId] = Math.Clamp(_crusherInputCounts[crusherNodeId] + count, 0, 64);
            RevisionDiagnosticLogger.LogEvent(
                LogTagStation,
                nameof(TryLoadCrusherInput),
                $"CrusherLoad node={crusherNodeId} item={inputItemKindId} queued={_crusherInputCounts[crusherNodeId]}");
            return true;
        }

        public bool TryCollectCrusherOutput(int crusherNodeId, out int outputItemKindId, out int outputCount)
        {
            outputItemKindId = 0;
            outputCount = 0;
            if ((uint)crusherNodeId >= MechanicalTorqueNetworkSystem.MaxNodes || _crusherOutputCounts[crusherNodeId] <= 0)
            {
                return false;
            }

            outputItemKindId = _crusherOutputItemIds[crusherNodeId];
            outputCount = _crusherOutputCounts[crusherNodeId];
            _crusherOutputCounts[crusherNodeId] = 0;
            RevisionDiagnosticLogger.LogEvent(
                LogTagStation,
                nameof(TryCollectCrusherOutput),
                $"CrusherCollect node={crusherNodeId} item={outputItemKindId} count={outputCount}");
            return true;
        }

        /// <summary>
        /// Mekanik tork agini (Yel Degirmeni / Su Carki -> Otomatik Koruk / Kirici / Surekli Mikser) 0-GC adimlar.
        /// </summary>
        public void StepTorqueNetwork(
            float dt,
            float localWindSpeedMps = 0f,
            float riverFlowSpeedMps = 0f,
            float riverWaterDepthM = 0f)
        {
            if (TorqueNetwork.ActiveNodeCount <= 0) return;

            for (int n = 0; n < MechanicalTorqueNetworkSystem.MaxNodes; n++)
            {
                MechanicalTorqueNetworkSystem.NodeKind k = TorqueNetwork.GetNodeKind(n);
                if (k == MechanicalTorqueNetworkSystem.NodeKind.Windmill)
                {
                    TorqueNetwork.SetWindSample(n, localWindSpeedMps);
                }
                else if (k == MechanicalTorqueNetworkSystem.NodeKind.Waterwheel)
                {
                    TorqueNetwork.SetRiverFlowSample(n, riverFlowSpeedMps, riverWaterDepthM);
                }
            }

            TorqueNetwork.Step();

            if (dt <= 0f || !float.IsFinite(dt)) return;

            float bellowsRadiusSq = AutoBellowsKilnLinkRadiusM * AutoBellowsKilnLinkRadiusM;
            for (int n = 0; n < MechanicalTorqueNetworkSystem.MaxNodes; n++)
            {
                MechanicalTorqueNetworkSystem.NodeKind k = TorqueNetwork.GetNodeKind(n);
                if (k == MechanicalTorqueNetworkSystem.NodeKind.AutoBellows && TorqueNetwork.IsNodeRunning(n))
                {
                    int targetKilnIdx = FindTargetKilnForBellowsNode(n, bellowsRadiusSq);
                    if (targetKilnIdx >= 0)
                    {
                        ref ArchitecturalStationRecord kiln = ref _stations[targetKilnIdx];
                        if (!kiln.HasBellowsAttached) kiln.HasBellowsAttached = true;
                        if (kiln.IsLit)
                        {
                            TorqueNetwork.StepKilnTemperature(n, ref kiln.CurrentTempCelsius, dt);
                        }
                    }
                }
                else if (k == MechanicalTorqueNetworkSystem.NodeKind.StoneCrusher &&
                         TorqueNetwork.IsNodeRunning(n) &&
                         _crusherInputCounts[n] > 0)
                {
                    if (TorqueNetwork.StepCrusher(
                            n,
                            dt,
                            _crusherInputItemIds[n],
                            _crusherInputCounts[n],
                            out int consumed,
                            out int outKind,
                            out int produced) &&
                        produced > 0)
                    {
                        _crusherInputCounts[n] = Math.Max(0, _crusherInputCounts[n] - consumed);
                        _crusherOutputItemIds[n] = outKind;
                        _crusherOutputCounts[n] = Math.Clamp(_crusherOutputCounts[n] + produced, 0, 128);
                        RevisionDiagnosticLogger.LogEvent(
                            LogTagStation,
                            nameof(StepTorqueNetwork),
                            $"CrusherProduced node={n} outItem={outKind} +{produced} ready={_crusherOutputCounts[n]} remIn={_crusherInputCounts[n]}");
                    }
                }
            }

            // ContinuousPaddleMixer -> ConcreteMixingTrough Pot-Life duraklatma gecis senkronu (0-GC)
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.StationType != ArchitecturalStationType.ConcreteMixingTrough) continue;
                bool powered = TorqueNetwork.IsMixerPoweredAtPos(st.Position.X, st.Position.Y, st.Position.Z);
                if (st.IsContinuousMixerRunning != powered)
                {
                    st.IsContinuousMixerRunning = powered;
                    RevisionDiagnosticLogger.LogEvent(
                        MechanicalTorqueNetworkSystem.LogTag,
                        nameof(StepTorqueNetwork),
                        $"MixerPotLifeLock stationId={st.Id} powered={powered} potLifeRemSec={st.PotLifeRemainingSec:F0}");
                }
            }
        }

        private int FindTargetKilnForBellowsNode(int bellowsNodeId, float maxRadiusSq)
        {
            uint linkedId = _torqueNodeLinkedStationIds[bellowsNodeId];
            if (linkedId != 0u)
            {
                for (int i = 0; i < _stations.Length; i++)
                {
                    if (_stations[i].IsActive &&
                        _stations[i].Id == linkedId &&
                        IsThermalFurnaceStation(_stations[i].StationType))
                    {
                        return i;
                    }
                }
            }

            SysVec3 nodePos = _torqueNodePositions[bellowsNodeId];
            int bestIdx = -1;
            float bestSq = maxRadiusSq;
            for (int i = 0; i < _stations.Length; i++)
            {
                ref readonly ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || !IsThermalFurnaceStation(st.StationType)) continue;
                float dSq = SysVec3.DistanceSquared(nodePos, st.Position);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        /// <summary>
        /// Kararli durumda 0 B GC: yalnizca dugum/mil sayisi veya calisan tuketici maskesi degistiginde ozet stringi yeniler.
        /// </summary>
        public string GetTorqueNetworkSummary()
        {
            int activeNodes = TorqueNetwork.ActiveNodeCount;
            int links = TorqueNetwork.LinkCount;
            uint runningMask = 0u;
            int sources = 0;
            int runningConsumers = 0;
            int totalConsumers = 0;

            for (int i = 0; i < MechanicalTorqueNetworkSystem.MaxNodes; i++)
            {
                MechanicalTorqueNetworkSystem.NodeKind k = TorqueNetwork.GetNodeKind(i);
                if (k == MechanicalTorqueNetworkSystem.NodeKind.None) continue;
                if (MechanicalTorqueNetworkSystem.IsSourceKind(k))
                {
                    sources++;
                }
                else if (MechanicalTorqueNetworkSystem.IsConsumerKind(k))
                {
                    totalConsumers++;
                    if (TorqueNetwork.IsNodeRunning(i))
                    {
                        runningMask |= 1u << i;
                        runningConsumers++;
                    }
                }
            }

            if (activeNodes == _cachedTorqueNodeCount &&
                links == _cachedTorqueLinkCount &&
                runningMask == _cachedTorqueRunningMask)
            {
                return _cachedTorqueSummary;
            }

            _cachedTorqueNodeCount = activeNodes;
            _cachedTorqueLinkCount = links;
            _cachedTorqueRunningMask = runningMask;
            _torqueSummaryScratch.Clear();
            _torqueSummaryScratch
                .Append("TORK AGI: ")
                .Append(sources).Append(" kaynak | ")
                .Append(links).Append(" mil | ")
                .Append(runningConsumers).Append('/').Append(totalConsumers).Append(" makine aktif");
            _cachedTorqueSummary = _torqueSummaryScratch.ToString();
            return _cachedTorqueSummary;
        }

        // ---------------------------------------------------------------- Faz R5.2-R5.5: Branda Sundurma & Santiye Mangali

        public bool TryRegisterTarpaulinShed(
            SysVec3 position,
            float yawDegrees,
            out uint shedId,
            float shelterRadiusM = DefaultTarpaulinShedShelterRadiusM,
            float canopyHeightM = DefaultTarpaulinShedCanopyHeightM)
        {
            shedId = 0u;
            int slot = -1;
            for (int i = 0; i < _tarpaulinSheds.Length; i++)
            {
                if (!_tarpaulinSheds[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0) return false;

            shedId = _nextId++;
            _tarpaulinSheds[slot] = new SiteTarpaulinShedRecord
            {
                Id = shedId,
                Position = position,
                YawDegrees = NormalizeYaw360(yawDegrees),
                ShelterRadiusM = Math.Clamp(shelterRadiusM, 1.0f, 6.0f),
                CanopyHeightM = Math.Clamp(canopyHeightM, 1.4f, 4.5f),
                IsActive = true
            };
            ActiveTarpaulinShedCount++;
            RevisionDiagnosticLogger.LogEvent(
                LogTagStation,
                nameof(TryRegisterTarpaulinShed),
                $"TarpaulinShedPlaced id={shedId} radiusM={_tarpaulinSheds[slot].ShelterRadiusM:F2} active={ActiveTarpaulinShedCount}");
            return true;
        }

        public bool TryRemoveTarpaulinShed(uint shedId)
        {
            if (shedId == 0u) return false;
            for (int i = 0; i < _tarpaulinSheds.Length; i++)
            {
                if (!_tarpaulinSheds[i].IsActive || _tarpaulinSheds[i].Id != shedId) continue;
                _tarpaulinSheds[i] = default;
                if (ActiveTarpaulinShedCount > 0) ActiveTarpaulinShedCount--;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryRemoveTarpaulinShed),
                    $"TarpaulinShedRemoved id={shedId} active={ActiveTarpaulinShedCount}");
                return true;
            }
            return false;
        }

        public bool IsPointProtectedBySiteTarpaulinShed(SysVec3 worldPos)
        {
            if (ActiveTarpaulinShedCount <= 0) return false;
            for (int i = 0; i < _tarpaulinSheds.Length; i++)
            {
                ref readonly SiteTarpaulinShedRecord shed = ref _tarpaulinSheds[i];
                if (!shed.IsActive) continue;
                float dx = worldPos.X - shed.Position.X;
                float dz = worldPos.Z - shed.Position.Z;
                if (dx * dx + dz * dz > shed.ShelterRadiusM * shed.ShelterRadiusM) continue;
                if (worldPos.Y >= shed.Position.Y - 0.50f && worldPos.Y <= shed.Position.Y + shed.CanopyHeightM + 0.35f)
                {
                    return true;
                }
            }
            return false;
        }

        public bool TryRegisterSiteBrazier(
            SysVec3 position,
            int initialFuel,
            bool startLit,
            out uint brazierId,
            float heatRadiusM = DefaultSiteBrazierHeatRadiusM)
        {
            brazierId = 0u;
            int slot = -1;
            for (int i = 0; i < _siteBraziers.Length; i++)
            {
                if (!_siteBraziers[i].IsActive)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0) return false;

            int clampedFuel = Math.Clamp(initialFuel, 0, 32);
            bool lit = startLit && clampedFuel > 0;
            float burnSec = 0f;
            if (lit)
            {
                clampedFuel = Math.Max(0, clampedFuel - 1);
                burnSec = SiteBrazierSecondsPerFuelUnit;
            }

            brazierId = _nextId++;
            _siteBraziers[slot] = new SiteBrazierRecord
            {
                Id = brazierId,
                Position = position,
                HeatRadiusM = Math.Clamp(heatRadiusM, 1.5f, 8.0f),
                FuelCount = (byte)clampedFuel,
                BurnRemainingSec = burnSec,
                IsLit = lit,
                IsActive = true
            };
            ActiveSiteBrazierCount++;
            RevisionDiagnosticLogger.LogEvent(
                LogTagStation,
                nameof(TryRegisterSiteBrazier),
                $"SiteBrazierPlaced id={brazierId} lit={lit} fuel={clampedFuel} radiusM={_siteBraziers[slot].HeatRadiusM:F1} active={ActiveSiteBrazierCount}");
            return true;
        }

        public bool TryIgniteSiteBrazier(uint brazierId, bool isCreativeMode = false)
        {
            if (brazierId == 0u) return false;
            for (int i = 0; i < _siteBraziers.Length; i++)
            {
                ref SiteBrazierRecord br = ref _siteBraziers[i];
                if (!br.IsActive || br.Id != brazierId) continue;
                if (br.IsLit) return true;
                if (!isCreativeMode && br.FuelCount == 0 && br.BurnRemainingSec <= 0f) return false;
                if (!isCreativeMode && br.BurnRemainingSec <= 0f && br.FuelCount > 0)
                {
                    br.FuelCount--;
                    br.BurnRemainingSec = SiteBrazierSecondsPerFuelUnit;
                }
                else if (isCreativeMode)
                {
                    br.BurnRemainingSec = SiteBrazierSecondsPerFuelUnit;
                }
                br.IsLit = true;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryIgniteSiteBrazier),
                    $"BrazierLit id={brazierId} fuel={br.FuelCount} burnSec={br.BurnRemainingSec:F0}");
                return true;
            }
            return false;
        }

        public bool TryRemoveSiteBrazier(uint brazierId)
        {
            if (brazierId == 0u) return false;
            for (int i = 0; i < _siteBraziers.Length; i++)
            {
                if (!_siteBraziers[i].IsActive || _siteBraziers[i].Id != brazierId) continue;
                _siteBraziers[i] = default;
                if (ActiveSiteBrazierCount > 0) ActiveSiteBrazierCount--;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryRemoveSiteBrazier),
                    $"SiteBrazierRemoved id={brazierId} active={ActiveSiteBrazierCount}");
                return true;
            }
            return false;
        }

        public bool IsPointWarmedBySiteBrazier(SysVec3 worldPos)
        {
            if (ActiveSiteBrazierCount <= 0) return false;
            for (int i = 0; i < _siteBraziers.Length; i++)
            {
                ref readonly SiteBrazierRecord br = ref _siteBraziers[i];
                if (!br.IsActivelyHeating) continue;
                float rSq = br.HeatRadiusM * br.HeatRadiusM;
                if (SysVec3.DistanceSquared(worldPos, br.Position) <= rSq)
                {
                    return true;
                }
            }
            return false;
        }

        public bool TryGetSiteBrazierWarmthBonus(SysVec3 worldPos, out float warmthBonusC)
        {
            warmthBonusC = 0f;
            if (ActiveSiteBrazierCount <= 0) return false;

            float bestBonus = 0f;
            for (int i = 0; i < _siteBraziers.Length; i++)
            {
                ref readonly SiteBrazierRecord br = ref _siteBraziers[i];
                if (!br.IsActivelyHeating || br.HeatRadiusM <= 0.01f) continue;
                float dSq = SysVec3.DistanceSquared(worldPos, br.Position);
                float rSq = br.HeatRadiusM * br.HeatRadiusM;
                if (dSq > rSq) continue;

                float dist = MathF.Sqrt(dSq);
                float t = 1.0f - (dist / br.HeatRadiusM);
                float bonus = 4.0f + (SiteBrazierPeakWarmthBonusC - 4.0f) * t;
                if (bonus > bestBonus) bestBonus = bonus;
            }

            warmthBonusC = bestBonus;
            return bestBonus > 0f;
        }

        // ---------------------------------------------------------------- Faz R5.2-R5.5: Toplu Yakit & Tasci Toplu Yontma

        public bool TryBatchFeedStationFuel(
            uint stationId,
            int fuelUnitsToAdd,
            out int addedFuelUnits,
            out int newTotalFuel,
            out string feedback,
            int maxFuelCapacity = 32)
        {
            addedFuelUnits = 0;
            newTotalFuel = 0;
            feedback = string.Empty;
            if (stationId == 0u || fuelUnitsToAdd <= 0) return false;

            int cap = Math.Clamp(maxFuelCapacity, 1, byte.MaxValue);
            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId) continue;
                if (!IsThermalFurnaceStation(st.StationType) && st.StationType != ArchitecturalStationType.SteelRebarBench)
                {
                    feedback = "⚠️ Bu istasyon yakıt kullanmıyor.";
                    return false;
                }

                int free = Math.Max(0, cap - st.FuelCount);
                addedFuelUnits = Math.Min(free, fuelUnitsToAdd);
                if (addedFuelUnits <= 0)
                {
                    newTotalFuel = st.FuelCount;
                    feedback = $"ℹ️ {GetStationTurkishName(st.StationType)} yakıt haznesi dolu ({st.FuelCount}/{cap}).";
                    return false;
                }

                st.FuelCount = (byte)(st.FuelCount + addedFuelUnits);
                newTotalFuel = st.FuelCount;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryBatchFeedStationFuel),
                    $"BatchFuel stationId={st.Id} type={st.StationType} added={addedFuelUnits} totalFuel={st.FuelCount}/{cap}");
                feedback = $"🔥 {GetStationTurkishName(st.StationType)}: +{addedFuelUnits} yakıt toplu yüklendi (Toplam: {st.FuelCount}/{cap})!";
                return true;
            }

            for (int b = 0; b < _siteBraziers.Length; b++)
            {
                ref SiteBrazierRecord br = ref _siteBraziers[b];
                if (!br.IsActive || br.Id != stationId) continue;
                int free = Math.Max(0, cap - br.FuelCount);
                addedFuelUnits = Math.Min(free, fuelUnitsToAdd);
                if (addedFuelUnits <= 0)
                {
                    newTotalFuel = br.FuelCount;
                    feedback = $"ℹ️ Şantiye Mangalı yakıt haznesi dolu ({br.FuelCount}/{cap}).";
                    return false;
                }

                br.FuelCount = (byte)(br.FuelCount + addedFuelUnits);
                newTotalFuel = br.FuelCount;
                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryBatchFeedStationFuel),
                    $"BatchFuel brazierId={br.Id} added={addedFuelUnits} totalFuel={br.FuelCount}/{cap}");
                feedback = $"🔥 Şantiye Mangalı: +{addedFuelUnits} yakıt yüklendi (Toplam: {br.FuelCount}/{cap})!";
                return true;
            }

            return false;
        }

        public bool TryBatchChiselAtMasonsTable(
            uint stationId,
            int requestedBatches,
            bool isCreativeMode,
            out PrimitiveCraftOutputId outputId,
            out int completedBatches,
            out int totalProducedCount,
            out string feedback)
        {
            outputId = PrimitiveCraftOutputId.None;
            completedBatches = 0;
            totalProducedCount = 0;
            feedback = string.Empty;
            if (stationId == 0u || requestedBatches <= 0) return false;

            for (int i = 0; i < _stations.Length; i++)
            {
                ref ArchitecturalStationRecord st = ref _stations[i];
                if (!st.IsActive || st.Id != stationId) continue;
                if (st.StationType != ArchitecturalStationType.MasonsChiselTable)
                {
                    feedback = "⚠️ Toplu taş yontma yalnızca Taşçı Yontma Tezgâhında yapılabilir!";
                    return false;
                }

                int clampedReq = Math.Clamp(requestedBatches, 1, 16);
                int runnable = isCreativeMode ? clampedReq : Math.Min(clampedReq, (int)st.LoadedRawCount);
                if (runnable <= 0)
                {
                    feedback = "⚠️ Taşçı Yontma Tezgâhında yüklü kaba taş yok!";
                    return false;
                }

                int perBatchYield = ResolveStationBatchYield(st.ActiveOutputId);
                int maxOutputRoom = Math.Max(0, 64 - st.ReadyOutputCount);
                int maxByRoom = perBatchYield > 0 ? maxOutputRoom / perBatchYield : 0;
                int actualBatches = Math.Min(runnable, maxByRoom);
                if (actualBatches <= 0)
                {
                    feedback = "⚠️ Taşçı Yontma Tezgâhı çıktı alanı dolu — önce [E] ile hazır taşları toplayın!";
                    return false;
                }

                if (!isCreativeMode)
                {
                    st.LoadedRawCount = (byte)Math.Max(0, st.LoadedRawCount - actualBatches);
                }

                int produced = actualBatches * perBatchYield;
                st.ReadyOutputCount = (byte)Math.Clamp(st.ReadyOutputCount + produced, 0, 64);
                st.CurrentToolStrikes = 0;
                outputId = st.ActiveOutputId;
                completedBatches = actualBatches;
                totalProducedCount = produced;

                RevisionDiagnosticLogger.LogEvent(
                    LogTagStation,
                    nameof(TryBatchChiselAtMasonsTable),
                    $"MasonsBatch stationId={st.Id} output={outputId} batches={actualBatches} produced={produced} ready={st.ReadyOutputCount} remRaw={st.LoadedRawCount}");
                feedback = $"⚒️ Taşçı Tezgâhı toplu yontma: {actualBatches} parti -> +{produced}× {outputId} hazır ([E] ile al)!";
                return true;
            }

            return false;
        }

        // ---------------------------------------------------------------- Faz R5.2-R5.5: Site BOM Yigin Taramasi (<= 12 m, 0-GC)

        public static bool TryResolveSiteBomCategoryForPile(in SiteMaterialPileRecord pile, out SiteBomCategory category)
        {
            switch (pile.Kind)
            {
                case SiteMaterialPileKind.LogStack:
                    category = SiteBomCategory.Logs;
                    return true;
                case SiteMaterialPileKind.StoneBrickPallet:
                    category = SitePileMeshBuilder.IsLargeDressedStoneBlockMaterial(pile.MaterialId)
                        ? SiteBomCategory.Ashlar
                        : SiteBomCategory.Bricks;
                    return true;
                case SiteMaterialPileKind.TimberStack:
                    category = (pile.MaterialId == MaterialIdCatalog.FormworkTimberBoard ||
                                pile.MaterialId == MaterialIdCatalog.PlywoodOsbPanel)
                        ? SiteBomCategory.Formwork
                        : SiteBomCategory.Planks;
                    return true;
                case SiteMaterialPileKind.MortarTrough:
                    category = SiteBomCategory.MortarBuckets;
                    return true;
                case SiteMaterialPileKind.SteelAndRebarRack:
                    category = pile.MaterialId == MaterialIdCatalog.SteelRebarMesh
                        ? SiteBomCategory.Rebar
                        : (pile.MaterialId == MaterialIdCatalog.IronGrating
                            ? SiteBomCategory.SteelXBraces
                            : SiteBomCategory.SteelHColumns);
                    return true;
                case SiteMaterialPileKind.CementAndLimeStack:
                    category = SiteBomCategory.CementBags;
                    return true;
                case SiteMaterialPileKind.ConcreteMixingTrough:
                    category = SiteBomCategory.ConcreteBuckets;
                    return true;
                default:
                    category = default;
                    return false;
            }
        }

        public bool RefreshSiteBomFromNearbyPiles(
            SysVec3 origin,
            float radiusM = SiteBomTrackerBuffer.MaxBomRadiusM,
            SiteBomTrackerBuffer? targetBuffer = null)
        {
            SiteBomTrackerBuffer bom = targetBuffer ?? SiteBomTracker;
            float effRadius = float.IsFinite(radiusM)
                ? Math.Clamp(radiusM, 0f, SiteBomTrackerBuffer.MaxBomRadiusM)
                : SiteBomTrackerBuffer.MaxBomRadiusM;
            float effRadiusSq = effRadius * effRadius;

            bom.BeginStockScan();
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.CurrentCount <= 0) continue;
                float dSq = SysVec3.DistanceSquared(origin, pile.Position);
                if (dSq > effRadiusSq) continue;
                if (!TryResolveSiteBomCategoryForPile(in pile, out SiteBomCategory cat)) continue;
                bom.AddStockSource(cat, pile.CurrentCount, MathF.Sqrt(dSq));
            }
            return bom.CommitStockScan();
        }

        private static void ConfigureStationRecipeParams(
            ArchitecturalStationType stationType,
            PrimitiveCraftOutputId outputId,
            out float targetTempC,
            out float processSec,
            out byte requiredStrikes)
        {
            if (stationType == ArchitecturalStationType.HandQuernStone)
            {
                targetTempC = 0f;
                processSec = 2.0f;
                requiredStrikes = 3;
                return;
            }
            if (stationType == ArchitecturalStationType.MortarSlakingTrough)
            {
                targetTempC = 0f;
                processSec = 3.0f;
                requiredStrikes = 1;
                return;
            }
            if (stationType == ArchitecturalStationType.ConcreteMixingTrough)
            {
                targetTempC = 0f;
                processSec = 2.5f;
                requiredStrikes = 2;
                return;
            }

            if (PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(outputId, out BuildingProcessRecipe rec))
            {
                targetTempC = rec.RequiredTempCelsius;
                processSec = Math.Max(1.5f, rec.ProcessingSeconds);
                requiredStrikes = IsThermalFurnaceStation(stationType) ? (byte)0 : (byte)2;
                return;
            }

            targetTempC = stationType == ArchitecturalStationType.MasonryKiln ? 900.0f
                : (stationType == ArchitecturalStationType.GlassPotFurnace ? 1150.0f : 0.0f);
            processSec = IsThermalFurnaceStation(stationType) ? 30.0f : 2.0f;
            requiredStrikes = IsThermalFurnaceStation(stationType) ? (byte)0 : (byte)2;
        }

        private static int ResolveStationBatchYield(PrimitiveCraftOutputId outputId)
        {
            if (PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(outputId, out ConcreteChemistryItemRecipe chemRec))
            {
                return Math.Max(1, (int)chemRec.OutputCount);
            }
            if (PrimitiveSurvivalCraftingCatalog.TryGetBuildingProcessRecipe(outputId, out BuildingProcessRecipe rec))
            {
                return Math.Max(1, (int)rec.OutputCount);
            }
            return 2;
        }

        private static float NormalizeYaw360(float deg)
        {
            float r = deg % 360.0f;
            return r < 0f ? r + 360.0f : r;
        }

        // =====================================================================
        // FAZ U2 & U4: PALET [E] DIZME, DOLU [P] REDDI, PALET KIZAGI & KIRILMA
        // =====================================================================

        public static byte MapCarryItemToSitePileMaterialId(ushort itemKindId) => itemKindId switch
        {
            CanonicalInventoryItemIds.FiredBrick => MaterialIdCatalog.FiredClayBrick,
            CanonicalInventoryItemIds.AdobeBrick => MaterialIdCatalog.AdobeBrickBlock,
            CanonicalInventoryItemIds.RoofTile => MaterialIdCatalog.RoofClayTile,
            CanonicalInventoryItemIds.AshlarBlock => MaterialIdCatalog.CutAshlarStone,
            CanonicalInventoryItemIds.RoughStoneChunk => MaterialIdCatalog.Stone,
            CanonicalInventoryItemIds.LimestoneChunk => MaterialIdCatalog.Limestone,
            CanonicalInventoryItemIds.TimberPlank or CanonicalInventoryItemIds.TimberFormworkBoard => MaterialIdCatalog.WoodPlank,
            CanonicalInventoryItemIds.LogDebarked or CanonicalInventoryItemIds.TimberBeam or CanonicalInventoryItemIds.GroovedTimberPost => MaterialIdCatalog.OakWood,
            _ => MaterialIdCatalog.Air
        };

        public static ushort MapSitePileMaterialIdToCanonicalItemId(byte materialId) => materialId switch
        {
            MaterialIdCatalog.FiredClayBrick or MaterialIdCatalog.EnglishBondBrickMasonry => CanonicalInventoryItemIds.FiredBrick,
            MaterialIdCatalog.AdobeBrickBlock => CanonicalInventoryItemIds.AdobeBrick,
            MaterialIdCatalog.RoofClayTile => CanonicalInventoryItemIds.RoofTile,
            MaterialIdCatalog.CutAshlarStone or MaterialIdCatalog.DressedMarbleBlock => CanonicalInventoryItemIds.AshlarBlock,
            MaterialIdCatalog.Limestone => CanonicalInventoryItemIds.LimestoneChunk,
            MaterialIdCatalog.Stone or MaterialIdCatalog.Cobblestone => CanonicalInventoryItemIds.RoughStoneChunk,
            MaterialIdCatalog.WoodPlank => CanonicalInventoryItemIds.TimberPlank,
            MaterialIdCatalog.FormworkTimberBoard => CanonicalInventoryItemIds.TimberFormworkBoard,
            byte woodMat when MaterialIdCatalog.IsNaturalTreeWoodMaterial(woodMat) => CanonicalInventoryItemIds.LogDebarked,
            _ => CanonicalInventoryItemIds.FiredBrick
        };

        public static bool IsItemCompatibleWithPileKind(SiteMaterialPileKind pileKind, ushort itemKindId) => pileKind switch
        {
            SiteMaterialPileKind.StoneBrickPallet => itemKindId is
                CanonicalInventoryItemIds.FiredBrick or
                CanonicalInventoryItemIds.AdobeBrick or
                CanonicalInventoryItemIds.RoofTile or
                CanonicalInventoryItemIds.AshlarBlock or
                CanonicalInventoryItemIds.RoughStoneChunk or
                CanonicalInventoryItemIds.LimestoneChunk,
            SiteMaterialPileKind.TimberStack => itemKindId is
                CanonicalInventoryItemIds.TimberPlank or
                CanonicalInventoryItemIds.TimberFormworkBoard,
            SiteMaterialPileKind.LogStack => itemKindId is
                CanonicalInventoryItemIds.LogDebarked or
                CanonicalInventoryItemIds.TimberBeam or
                CanonicalInventoryItemIds.GroovedTimberPost,
            _ => false
        };

        /// <summary>
        /// DOK1 §4.1: [F2] ve HUD icin ayrik palet etiketi ve RGB rengi (Tugla terakota kirmizi, Kesme Tas acik gri/krem, Kiremit kavisli kirmizi).
        /// </summary>
        public static void ResolveDistinctPalletLabelAndRgb(
            in SiteMaterialPileRecord pile,
            out string label,
            out byte r,
            out byte g,
            out byte b)
        {
            if (pile.Kind == SiteMaterialPileKind.StoneBrickPallet)
            {
                if (pile.CurrentCount <= 0 && pile.MaterialId == MaterialIdCatalog.Air)
                {
                    label = "📦 Boş Palet (0/64 — Tuğla / Kesme Taş / Kiremit)";
                    r = 186; g = 156; b = 112;
                    return;
                }
                switch (pile.MaterialId)
                {
                    case MaterialIdCatalog.CutAshlarStone:
                    case MaterialIdCatalog.DressedMarbleBlock:
                    case MaterialIdCatalog.Limestone:
                        label = "⬜ Kesme Taş Paleti";
                        r = 207; g = 198; b = 178;
                        return;
                    case MaterialIdCatalog.RoofClayTile:
                        label = "🏠 Kiremit Paleti";
                        r = 178; g = 76; b = 50;
                        return;
                    case MaterialIdCatalog.AdobeBrickBlock:
                        label = "🟫 Kerpiç Paleti";
                        r = 204; g = 178; b = 104;
                        return;
                    default:
                        label = "🧱 Tuğla Paleti";
                        r = 188; g = 92; b = 62;
                        return;
                }
            }
            if (pile.Kind == SiteMaterialPileKind.TimberStack)
            {
                label = "📏 Kereste / Kalas İstifi";
                r = 184; g = 142; b = 92;
                return;
            }
            if (pile.Kind == SiteMaterialPileKind.LogStack)
            {
                label = "🪵 Kütük İstifi";
                r = 136; g = 98; b = 64;
                return;
            }
            label = pile.Kind.ToString();
            r = 180; g = 180; b = 180;
        }

        public static float ComputePalletTotalMassKg(in SiteMaterialPileRecord pile)
        {
            if (pile.CurrentCount <= 0) return EmptyPalletMassKg;
            ushort itemId = MapSitePileMaterialIdToCanonicalItemId(pile.MaterialId);
            float unitKg = InventoryWeightAndEncumbranceSystem.GetUnitMassKg(itemId, 0);
            if (unitKg <= 0f) unitKg = 3.20f;
            return EmptyPalletMassKg + pile.CurrentCount * unitKg;
        }

        /// <summary>
        /// DOK1 §4.2 &amp; T-U19/T-U20: Eldeki fiziksel yukten veya BrickHod'dan dogrudan [E] ile bos veya uyumlu palete dizme.
        /// [F4] Yaratici modda isCreativeInstantFill=true ile tek tikta 64/64 (MaxCapacity) doldurur.
        /// Malzeme uyumsuzlugunda sari/kirmizi uyari ve [U2-CARRY] op=PalletReject logu uretir!
        /// </summary>
        public bool TryDepositFromCarryIntoSitePile(
            uint pileId,
            ref PhysicalCarryState carry,
            int maxUnits,
            out int depositedCount,
            out string feedback,
            bool isCreativeInstantFill = false,
            byte creativeFillMaterialId = 0)
        {
            depositedCount = 0;
            feedback = string.Empty;
            int idx = FindSitePileSlotById(pileId);
            if (idx < 0)
            {
                feedback = "⚠️ Hedef şantiye paleti bulunamadı!";
                return false;
            }

            ref SiteMaterialPileRecord pile = ref _sitePiles[idx];
            int freeSpace = Math.Max(0, pile.MaxCapacity - pile.CurrentCount);

            if (isCreativeInstantFill)
            {
                if (freeSpace <= 0)
                {
                    feedback = $"ℹ️ Palet zaten dolu ({pile.CurrentCount}/{pile.MaxCapacity}).";
                    return false;
                }
                if (pile.CurrentCount == 0 && pile.MaterialId == MaterialIdCatalog.Air)
                {
                    pile.MaterialId = creativeFillMaterialId != 0
                        ? creativeFillMaterialId
                        : SitePileMeshBuilder.ResolveDefaultMaterialForPileKind(pile.Kind);
                }
                pile.CurrentCount = pile.MaxCapacity;
                depositedCount = freeSpace;
                LastModifiedPileId = pileId;
                ResolveDistinctPalletLabelAndRgb(in pile, out string lblC, out _, out _, out _);
                feedback = $"★ [F4] {lblC} tek tıkla dolduruldu ({pile.CurrentCount}/{pile.MaxCapacity})!";
                return true;
            }

            if (!carry.IsCarrying || carry.SubEntryCount <= 0)
            {
                feedback = "⚠️ Palete dizmek için kucağınızda/BrickHod'da tuğla, taş, kiremit veya kalas olmalıdır.";
                return false;
            }

            if (freeSpace <= 0)
            {
                feedback = $"⚠️ Palet dolu ({pile.CurrentCount}/{pile.MaxCapacity})!";
                return false;
            }

            if (!carry.TryGetSubEntry(0, out PhysicalCarrySubEntry firstEntry) || firstEntry.ItemKindId == 0)
            {
                feedback = "⚠️ Eldeki yük paletle uyumlu değil.";
                return false;
            }

            if (!IsItemCompatibleWithPileKind(pile.Kind, firstEntry.ItemKindId))
            {
                feedback = $"⚠️ Bu malzeme {pile.Kind} paletine dizilemez!";
                RevisionDiagnosticLogger.LogEvent(
                    PhysicalCarryState.LogTag,
                    nameof(TryDepositFromCarryIntoSitePile),
                    $"op=PalletReject reason=IncompatiblePileKind pileId={pileId} pileKind={pile.Kind} itemId={firstEntry.ItemKindId}");
                return false;
            }

            byte incomingMat = MapCarryItemToSitePileMaterialId(firstEntry.ItemKindId);
            if (pile.CurrentCount > 0 && pile.MaterialId != MaterialIdCatalog.Air && pile.MaterialId != incomingMat)
            {
                ResolveDistinctPalletLabelAndRgb(in pile, out string existingLabel, out _, out _, out _);
                feedback = $"⚠️ Bu palet {existingLabel} için; farklı malzeme için boş palet kullanın!";
                RevisionDiagnosticLogger.LogEvent(
                    PhysicalCarryState.LogTag,
                    nameof(TryDepositFromCarryIntoSitePile),
                    $"op=PalletReject reason=MaterialMismatch pileId={pileId} pileMat={pile.MaterialId} incomingMat={incomingMat}");
                return false;
            }

            int want = maxUnits > 0 ? Math.Min(maxUnits, freeSpace) : freeSpace;
            int taken = carry.TryDepositMatchingUnits(firstEntry.ItemKindId, want, out float depMassKg, emitLog: true);
            if (taken <= 0)
            {
                feedback = "⚠️ Elden palete aktarılacak eşleşen malzeme bulunamadı.";
                return false;
            }

            if (pile.CurrentCount == 0 || pile.MaterialId == MaterialIdCatalog.Air)
            {
                pile.MaterialId = incomingMat;
            }
            pile.CurrentCount += taken;
            depositedCount = taken;
            LastModifiedPileId = pileId;

            ResolveDistinctPalletLabelAndRgb(in pile, out string updatedLabel, out _, out _, out _);
            feedback = $"📦 {updatedLabel}: +{taken} adet çapraz istife dizildi ({pile.CurrentCount}/{pile.MaxCapacity} | {depMassKg:F1} kg aktarıldı)!";
            return true;
        }

        /// <summary>
        /// DOK1 §4.2 &amp; T-U21: Survival modda dolu palet ([P] isinlamasi) yasaktir (64 tugla + 18 kg = ~223 kg)!
        /// Yalnizca bos palet (18 kg, iki elle), [F4] Yaratici Mod veya Palet Kizagi (PalletSled) uzerinden tasinabilir.
        /// </summary>
        public bool CanRelocateSiteMaterialPile(
            uint pileId,
            bool isCreativeMode,
            bool usingPalletSled,
            out float totalPalletMassKg,
            out string rejectReason)
        {
            totalPalletMassKg = 0f;
            rejectReason = string.Empty;
            int idx = FindSitePileSlotById(pileId);
            if (idx < 0)
            {
                rejectReason = "⚠️ Taşınacak şantiye paleti bulunamadı!";
                return false;
            }

            ref readonly SiteMaterialPileRecord pile = ref _sitePiles[idx];
            totalPalletMassKg = ComputePalletTotalMassKg(in pile);
            if (isCreativeMode || usingPalletSled || pile.CurrentCount <= 0)
            {
                return true;
            }

            int roundedKg = (int)MathF.Round(totalPalletMassKg);
            rejectReason = $"⚠️ Dolu palet ({roundedKg} kg — {pile.CurrentCount}/{pile.MaxCapacity}) elle taşınamaz! El arabası, BrickHod, Palet Kızağı (PalletSled) veya Makaralı Vinç (GinPoleHoist) kullanın.";
            RevisionDiagnosticLogger.LogEvent(
                PhysicalCarryState.LogTag,
                nameof(CanRelocateSiteMaterialPile),
                $"op=PalletReject reason=LoadedPalletTeleportBlocked pileId={pileId} count={pile.CurrentCount} massKg={totalPalletMassKg:F1}");
            return false;
        }

        public bool TryRelocateSiteMaterialPile(
            uint pileId,
            SysVec3 newPosition,
            bool isCreativeMode,
            bool usingPalletSled,
            out SiteMaterialPileKind kind,
            out string feedback)
        {
            kind = SiteMaterialPileKind.StoneBrickPallet;
            if (!CanRelocateSiteMaterialPile(pileId, isCreativeMode, usingPalletSled, out float massKg, out string reject))
            {
                feedback = reject;
                return false;
            }
            if (!TryRelocateSiteMaterialPile(pileId, newPosition, out kind))
            {
                feedback = "⚠️ Taşınacak şantiye paleti bulunamadı!";
                return false;
            }
            feedback = usingPalletSled
                ? $"🛷 Palet Kızağı (PalletSled) ile palet ({massKg:F0} kg) fiziksel olarak taşındı!"
                : $"📦 Boş/Yaratıcı Palet ({massKg:F0} kg) yeni konuma yerleştirildi!";
            return true;
        }

        /// <summary>
        /// DOK1 U4-1 &amp; T-U22: Dolu palet kirildiginda veya alti kazildiginda icindeki TUM (or. 64) tugla
        /// tek bir adet bile silinmeden fiziksel yigin kaydi olarak yere duser!
        /// </summary>
        public bool TryBreakOrUndermineSitePile(
            uint pileId,
            Span<PhysicalCarryDropItem> outDroppedItems,
            out int droppedEntryCount,
            out int totalDroppedUnits,
            out string feedback)
        {
            droppedEntryCount = 0;
            totalDroppedUnits = 0;
            feedback = string.Empty;
            int idx = FindSitePileSlotById(pileId);
            if (idx < 0)
            {
                feedback = "⚠️ Kırılacak palet bulunamadı.";
                return false;
            }

            ref SiteMaterialPileRecord pile = ref _sitePiles[idx];
            int count = pile.CurrentCount;
            byte matId = pile.MaterialId;
            ushort itemId = MapSitePileMaterialIdToCanonicalItemId(matId);
            float unitKg = InventoryWeightAndEncumbranceSystem.GetUnitMassKg(itemId, 0);
            if (unitKg <= 0f) unitKg = 3.20f;

            if (count > 0 && outDroppedItems.Length > 0)
            {
                var entry = new PhysicalCarrySubEntry
                {
                    ItemKindId = itemId,
                    SubId = matId,
                    Count = (ushort)Math.Min(count, ushort.MaxValue),
                    UnitMassKg = unitKg
                };
                outDroppedItems[0] = new PhysicalCarryDropItem(
                    PhysicalCarryState.ClassifyDefaultCarryKindForItem(itemId, 0),
                    in entry);
                droppedEntryCount = 1;
                totalDroppedUnits = count;
            }

            pile.CurrentCount = 0;
            pile.MaterialId = MaterialIdCatalog.Air;
            pile.IsActive = false;
            ActiveSitePileCount = Math.Max(0, ActiveSitePileCount - 1);
            LastModifiedPileId = pileId;

            RevisionDiagnosticLogger.LogEvent(
                PhysicalCarryState.LogTag,
                nameof(TryBreakOrUndermineSitePile),
                $"op=PalletBreakZeroLoss pileId={pileId} droppedUnits={totalDroppedUnits} itemId={itemId}");
            feedback = totalDroppedUnits > 0
                ? $"💥 Palet kırıldı — içindeki {totalDroppedUnits} adet malzeme tek bir kayıp olmadan yere saçıldı!"
                : "💥 Boş palet kırıldı.";
            return true;
        }

        // --- Palet Kizagi (PalletSled) Fiziksel Tasima ---
        public bool TryCreatePalletSled(SysVec3 position, float yawDeg, out uint sledId)
        {
            sledId = 0u;
            for (int i = 0; i < _palletSleds.Length; i++)
            {
                if (_palletSleds[i].IsActive) continue;
                sledId = _nextId++;
                _palletSleds[i] = new PalletSledSiteRecord
                {
                    Id = sledId,
                    Position = position,
                    YawDegrees = NormalizeYaw360(yawDeg),
                    LoadedPileId = 0u,
                    IsActive = true
                };
                ActivePalletSledCount++;
                return true;
            }
            return false;
        }

        public bool TryLoadPalletOntoSled(uint sledId, uint pileId, out string feedback)
        {
            feedback = string.Empty;
            int sIdx = FindPalletSledSlotById(sledId);
            int pIdx = FindSitePileSlotById(pileId);
            if (sIdx < 0 || pIdx < 0)
            {
                feedback = "⚠️ Palet Kızağı veya hedef palet bulunamadı.";
                return false;
            }
            if (_palletSleds[sIdx].LoadedPileId != 0u)
            {
                feedback = "⚠️ Palet Kızağı üzerinde zaten yüklü bir palet var!";
                return false;
            }
            float distSq = SysVec3.DistanceSquared(_palletSleds[sIdx].Position, _sitePiles[pIdx].Position);
            if (distSq > 3.5f * 3.5f)
            {
                feedback = "⚠️ Palet Kızağını dolu paletin altına/yanına (<= 3.5m) yanaştırın.";
                return false;
            }

            _palletSleds[sIdx].LoadedPileId = pileId;
            _sitePiles[pIdx].Position = _palletSleds[sIdx].Position + new SysVec3(0f, 0.26f, 0f);
            float massKg = ComputePalletTotalMassKg(in _sitePiles[pIdx]);
            feedback = $"🛷 Palet (#{pileId}, {massKg:F0} kg) Palet Kızağına yüklendi — fiziksel olarak çekilebilir!";
            return true;
        }

        public bool TryMovePalletSled(
            uint sledId,
            SysVec3 targetPos,
            float upslopeAngleDeg,
            out float speedMultiplier,
            out string feedback)
        {
            speedMultiplier = 0f;
            feedback = string.Empty;
            int sIdx = FindPalletSledSlotById(sledId);
            if (sIdx < 0)
            {
                feedback = "⚠️ Palet Kızağı bulunamadı.";
                return false;
            }
            if (upslopeAngleDeg > MaxPalletSledUpslopeDeg)
            {
                feedback = "⚠️ Yokuş çok dik (> 14°) — yüklü Palet Kızağı yukarı çekilemez! Makaralı Vinç (GinPoleHoist) kullanın.";
                return false;
            }

            _palletSleds[sIdx].Position = targetPos;
            uint loadedPileId = _palletSleds[sIdx].LoadedPileId;
            if (loadedPileId != 0u)
            {
                TryRelocateSiteMaterialPile(loadedPileId, targetPos + new SysVec3(0f, 0.26f, 0f), isCreativeMode: false, usingPalletSled: true, out _, out _);
                speedMultiplier = DefaultPalletSledHaulSpeedMultiplier;
            }
            else
            {
                speedMultiplier = 0.85f;
            }
            return true;
        }

        public bool TryUnloadPalletFromSled(uint sledId, SysVec3 groundPos, out uint unloadedPileId)
        {
            unloadedPileId = 0u;
            int sIdx = FindPalletSledSlotById(sledId);
            if (sIdx < 0 || _palletSleds[sIdx].LoadedPileId == 0u) return false;
            unloadedPileId = _palletSleds[sIdx].LoadedPileId;
            _palletSleds[sIdx].LoadedPileId = 0u;
            TryRelocateSiteMaterialPile(unloadedPileId, groundPos, isCreativeMode: false, usingPalletSled: true, out _, out _);
            return true;
        }

        // =====================================================================
        // FAZ U4: TUGLA/KIREMIT KALIBI, KURUTMA RAFI, CLAMP KILN & DERINLESTIRME
        // =====================================================================

        public bool TryPlaceBrickMold(BrickMoldKind kind, SysVec3 position, out uint moldId)
        {
            moldId = 0u;
            for (int i = 0; i < _brickMolds.Length; i++)
            {
                if (_brickMolds[i].IsActive) continue;
                BrickMoldInstance inst = default;
                if (!BrickAndCeramicProcessCore.TryPlaceMold(ref inst, kind)) return false;
                moldId = _nextId++;
                _brickMolds[i] = new BrickMoldSiteRecord
                {
                    Id = moldId,
                    Position = position,
                    Mold = inst,
                    IsActive = true
                };
                ActiveBrickMoldCount++;
                return true;
            }
            return false;
        }

        public bool TryRemoveBrickMold(uint moldId, out BrickMoldKind removedKind)
        {
            removedKind = BrickMoldKind.BrickMold1;
            for (int i = 0; i < _brickMolds.Length; i++)
            {
                if (!_brickMolds[i].IsActive || _brickMolds[i].Id != moldId) continue;
                removedKind = _brickMolds[i].Mold.MoldKind;
                _brickMolds[i] = default;
                if (ActiveBrickMoldCount > 0) ActiveBrickMoldCount--;
                return true;
            }
            return false;
        }

        public bool TryRemoveBrickDryingRack(uint rackId)
        {
            for (int i = 0; i < _dryingRacks.Length; i++)
            {
                if (!_dryingRacks[i].IsActive || _dryingRacks[i].Id != rackId) continue;
                _dryingRacks[i] = default;
                int baseSlot = i * MaxSlotsPerDryingRack;
                for (int s = 0; s < MaxSlotsPerDryingRack; s++)
                {
                    _dryingRackSlotOccupied[baseSlot + s] = 0;
                    _dryingRackSlots[baseSlot + s] = default;
                }
                if (ActiveDryingRackCount > 0) ActiveDryingRackCount--;
                return true;
            }
            return false;
        }

        public bool TryPeekDryingRackSlot(uint rackId, int localSlotIdx, out DryingBrickSlot slot)
        {
            slot = default;
            if ((uint)localSlotIdx >= MaxSlotsPerDryingRack) return false;
            for (int i = 0; i < _dryingRacks.Length; i++)
            {
                if (!_dryingRacks[i].IsActive || _dryingRacks[i].Id != rackId) continue;
                int idx = i * MaxSlotsPerDryingRack + localSlotIdx;
                if (_dryingRackSlotOccupied[idx] == 0) return false;
                slot = _dryingRackSlots[idx];
                return true;
            }
            return false;
        }

        public bool TryRemoveClampKiln(uint kilnId)
        {
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (!_clampKilns[i].IsActive || _clampKilns[i].Id != kilnId) continue;
                _clampKilns[i] = default;
                if (ActiveClampKilnCount > 0) ActiveClampKilnCount--;
                return true;
            }
            return false;
        }

        public void ClearClampKilnRubbleAfterEmit(uint kilnId)
        {
            int idx = FindClampKilnSlotById(kilnId);
            if (idx >= 0) _clampKilns[idx].Kiln.BrickRubbleCount = 0;
        }

        public bool TryStepBrickMoldOperation(
            uint moldId,
            bool sandStep,
            bool fillClayStep,
            bool strikeStep,
            bool demoldStep,
            bool isAdobeMix,
            float temperProgress01,
            Span<DryingBrickSlot> outDemoldedSlots,
            out DemoldResult demoldResult,
            out string feedback)
        {
            demoldResult = default;
            feedback = string.Empty;
            int idx = FindBrickMoldSlotById(moldId);
            if (idx < 0)
            {
                feedback = "⚠️ Ahşap kalıp bulunamadı.";
                return false;
            }

            ref BrickMoldInstance mold = ref _brickMolds[idx].Mold;
            if (sandStep)
            {
                if (mold.IsDestroyedByFire) return false;
                if (mold.State != BrickMoldState.Placed && mold.State != BrickMoldState.Demolded && mold.State != BrickMoldState.Sanded)
                    return false;
                mold.State = BrickMoldState.Sanded;
                mold.WasSanded = true;
                feedback = "🏜️ Kalıp içi ince kumla kumlandı — kil yapışmadan çıkacak!";
                return true;
            }
            if (fillClayStep)
            {
                if (!BrickAndCeramicProcessCore.TryFillMoldWithClay(ref mold, isAdobeMix, temperProgress01, out bool skippedSand))
                {
                    feedback = "⚠️ Bu kalıba seçilen kil hamuru basılamaz!";
                    return false;
                }
                feedback = skippedSand
                    ? "⚠️ Uyarı: Kalıp kumlanmadan kil basıldı — çıkarırken %50 yapışma riski!"
                    : "🧱 Yoğrulmuş kil kalıba basıldı — üstünü sıyırın.";
                return true;
            }
            if (strikeStep)
            {
                if (!BrickAndCeramicProcessCore.TryStrikeFlat(ref mold)) return false;
                feedback = "📏 Kalıp üstü düz sıyrıldı — ters çevirip çıkarabilirsiniz (kalıp fırına girmez!).";
                return true;
            }
            if (demoldStep)
            {
                if (!BrickAndCeramicProcessCore.TryDemold(ref mold, outDemoldedSlots, out demoldResult, emitLog: true))
                    return false;
                feedback = demoldResult.RuinedStuckCount > 0
                    ? $"⚠️ {demoldResult.IntactGreenCount} yeşil tuğla çıktı, {demoldResult.RuinedStuckCount} yapıştı (ClayLump geri döndü). Kalıp sağlam!"
                    : $"✅ {demoldResult.IntactGreenCount} sağlam yeşil tuğla/kiremit (%22 nem) çıkarıldı — kurutma rafına dizin!";
                return true;
            }
            return false;
        }

        public bool TryPlaceBrickDryingRack(SysVec3 position, float yawDeg, bool isSheltered, out uint rackId)
        {
            rackId = 0u;
            for (int i = 0; i < _dryingRacks.Length; i++)
            {
                if (_dryingRacks[i].IsActive) continue;
                rackId = _nextId++;
                _dryingRacks[i] = new BrickDryingRackSiteRecord
                {
                    Id = rackId,
                    Position = position,
                    YawDegrees = NormalizeYaw360(yawDeg),
                    IsSheltered = isSheltered,
                    OccupiedSlotCount = 0,
                    IsActive = true
                };
                int baseSlot = i * MaxSlotsPerDryingRack;
                Array.Clear(_dryingRackSlots, baseSlot, MaxSlotsPerDryingRack);
                Array.Clear(_dryingRackSlotOccupied, baseSlot, MaxSlotsPerDryingRack);
                ActiveDryingRackCount++;
                return true;
            }
            return false;
        }

        public bool TryLoadGreenBrickIntoDryingRack(uint rackId, in DryingBrickSlot greenSlot, out int slotLocalIndex, bool isHighWindStorm = false)
        {
            slotLocalIndex = -1;
            int rIdx = FindDryingRackSlotById(rackId);
            if (rIdx < 0) return false;
            int baseSlot = rIdx * MaxSlotsPerDryingRack;
            ReadOnlySpan<byte> occSpan = _dryingRackSlotOccupied.AsSpan(baseSlot, MaxSlotsPerDryingRack);
            int s = BrickAndCeramicProcessCore.SelectDryingRackSlotIndex(occSpan, isHighWindStorm);
            if (s < 0) return false;
            DryingBrickSlot copy = greenSlot;
            copy.IsSheltered = _dryingRacks[rIdx].IsSheltered || IsPointProtectedBySiteTarpaulinShed(_dryingRacks[rIdx].Position);
            _dryingRackSlots[baseSlot + s] = copy;
            _dryingRackSlotOccupied[baseSlot + s] = 1;
            _dryingRacks[rIdx].OccupiedSlotCount++;
            slotLocalIndex = s;
            return true;
        }

        /// <summary>
        /// Alan C.7 (Q-C9): Raftaki catlamis (#5A544E -> BrickRubble=145) ve erimis (ClayLump SubId=0) yuvalari temizler (softlock yok).
        /// </summary>
        public int TryClearDamagedSlotsFromDryingRack(uint rackId, out int crackedRubbleCount, out int meltedClayCount)
        {
            crackedRubbleCount = 0;
            meltedClayCount = 0;
            int rIdx = FindDryingRackSlotById(rackId);
            if (rIdx < 0) return 0;
            int baseSlot = rIdx * MaxSlotsPerDryingRack;
            for (int s = 0; s < MaxSlotsPerDryingRack; s++)
            {
                if (_dryingRackSlotOccupied[baseSlot + s] == 0) continue;
                ref readonly DryingBrickSlot slot = ref _dryingRackSlots[baseSlot + s];
                if (!slot.IsCracked && !slot.IsMelted) continue;
                if (slot.IsCracked) crackedRubbleCount++;
                else meltedClayCount++;
                _dryingRackSlotOccupied[baseSlot + s] = 0;
                _dryingRackSlots[baseSlot + s] = default;
                _dryingRacks[rIdx].OccupiedSlotCount = Math.Max(0, _dryingRacks[rIdx].OccupiedSlotCount - 1);
            }
            return crackedRubbleCount + meltedClayCount;
        }

        public bool IsPointWarmedByLitClampKiln(SysVec3 worldPos, float radiusM = BrickAndCeramicProcessCore.DryingHeatSourceRadiusM)
        {
            if (ActiveClampKilnCount <= 0) return false;
            float rSq = radiusM * radiusM;
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (!_clampKilns[i].IsActive || !_clampKilns[i].Kiln.IsLit) continue;
                if (SysVec3.DistanceSquared(worldPos, _clampKilns[i].Position) <= rSq) return true;
            }
            return false;
        }

        public void StepAllDryingRacks(
            float dtSeconds,
            float ambientTempC,
            bool isRaining,
            float rainIntensity01,
            out int meltedClayLumpsReturned,
            out int frostCrackedCount,
            float windBeaufort = 0f)
        {
            meltedClayLumpsReturned = 0;
            frostCrackedCount = 0;
            if (dtSeconds <= 0f || ActiveDryingRackCount <= 0) return;

            bool highWindStorm = isRaining && windBeaufort >= 8.0f;
            for (int r = 0; r < _dryingRacks.Length; r++)
            {
                if (!_dryingRacks[r].IsActive || _dryingRacks[r].OccupiedSlotCount <= 0) continue;
                bool sheltered = _dryingRacks[r].IsSheltered || IsPointProtectedBySiteTarpaulinShed(_dryingRacks[r].Position);
                // Alan C.7 (Q-C9): 4.0m yaricap icinde yanan mangal veya yanan ClampKiln
                bool nearHeat = IsPointWarmedBySiteBrazier(_dryingRacks[r].Position) ||
                                IsPointWarmedByLitClampKiln(_dryingRacks[r].Position, BrickAndCeramicProcessCore.DryingHeatSourceRadiusM);
                int baseSlot = r * MaxSlotsPerDryingRack;

                for (int s = 0; s < MaxSlotsPerDryingRack; s++)
                {
                    if (_dryingRackSlotOccupied[baseSlot + s] == 0) continue;
                    ref DryingBrickSlot slot = ref _dryingRackSlots[baseSlot + s];
                    // Q-C9: >=8 Bofor firtinada yatay savrulan yagmur yalnizca dis 12 yuvayi (col==0,3) islatir; ic 12 korunaklidir.
                    bool slotSheltered = sheltered && !(highWindStorm && BrickAndCeramicProcessCore.IsDryingRackSlotOuterWindExposed(s));
                    slot.IsSheltered = slotSheltered;
                    DryingStepOutcome res = BrickAndCeramicProcessCore.StepDryingSlot(
                        ref slot, dtSeconds, ambientTempC, isRaining, nearHeat, rainIntensity01, emitLog: true);
                    meltedClayLumpsReturned += res.ReturnedClayLumps;
                    if (res.JustCrackedFromFrost) frostCrackedCount++;
                }
            }
        }

        public int TryWithdrawDriedSlotsFromRack(uint rackId, Span<DryingBrickSlot> destination, bool requireFullyDry = true)
        {
            int rIdx = FindDryingRackSlotById(rackId);
            if (rIdx < 0 || destination.Length <= 0) return 0;
            int baseSlot = rIdx * MaxSlotsPerDryingRack;
            int taken = 0;
            for (int s = 0; s < MaxSlotsPerDryingRack && taken < destination.Length; s++)
            {
                if (_dryingRackSlotOccupied[baseSlot + s] == 0) continue;
                ref readonly DryingBrickSlot slot = ref _dryingRackSlots[baseSlot + s];
                if (slot.IsMelted || slot.IsCracked) continue;
                if (requireFullyDry && !(slot.IsFullyDriedForKiln || slot.IsFinishedAdobeBrick)) continue;
                destination[taken++] = slot;
                _dryingRackSlotOccupied[baseSlot + s] = 0;
                _dryingRackSlots[baseSlot + s] = default;
                _dryingRacks[rIdx].OccupiedSlotCount = Math.Max(0, _dryingRacks[rIdx].OccupiedSlotCount - 1);
            }
            return taken;
        }

        /// <summary>
        /// Wave 3B: Kurutma rafindan kanonik nem esigi (&lt;= KilnSafeMoistureThreshold01 = 0.08f) altindaki kuru tugla/kiremitleri ceker (0-GC).
        /// </summary>
        public int TryWithdrawDryBricksFromRack(uint rackId, Span<DryingBrickSlot> destination, float maxMoisture01 = BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01)
        {
            int rIdx = FindDryingRackSlotById(rackId);
            if (rIdx < 0 || destination.Length <= 0) return 0;
            int baseSlot = rIdx * MaxSlotsPerDryingRack;
            int taken = 0;
            float limit = maxMoisture01 + 1e-4f;
            for (int s = 0; s < MaxSlotsPerDryingRack && taken < destination.Length; s++)
            {
                if (_dryingRackSlotOccupied[baseSlot + s] == 0) continue;
                ref readonly DryingBrickSlot slot = ref _dryingRackSlots[baseSlot + s];
                if (slot.IsMelted || slot.IsCracked) continue;
                if (slot.Moisture01 > limit) continue;
                destination[taken++] = slot;
                _dryingRackSlotOccupied[baseSlot + s] = 0;
                _dryingRackSlots[baseSlot + s] = default;
                _dryingRacks[rIdx].OccupiedSlotCount = Math.Max(0, _dryingRacks[rIdx].OccupiedSlotCount - 1);
            }
            return taken;
        }

        public bool TryPlaceTemperingPit(SysVec3 position, out uint pitId, out string feedback)
        {
            pitId = 0u;
            for (int i = 0; i < _temperingPits.Length; i++)
            {
                if (_temperingPits[i].IsActive) continue;
                pitId = _nextId++;
                _temperingPits[i] = new TemperingPitSiteRecord
                {
                    Id = pitId,
                    Position = position,
                    IsActive = true
                };
                ActiveTemperingPitCount++;
                feedback = $"🪹 Kil Yoğurma Çukuru (#{pitId}) ücretsiz açıldı — [E] 3.5 sn basılı tutarak 4× Yoğrulmuş Kil (SubId=1) üretin!";
                return true;
            }
            feedback = "⚠️ Sahada aktif Kil Yoğurma Çukuru kapasitesi dolu (16/16).";
            return false;
        }

        public bool TryRemoveTemperingPit(uint pitId, out TemperingPitSiteRecord removed)
        {
            removed = default;
            for (int i = 0; i < _temperingPits.Length; i++)
            {
                if (!_temperingPits[i].IsActive || _temperingPits[i].Id != pitId) continue;
                removed = _temperingPits[i];
                _temperingPits[i] = default;
                if (ActiveTemperingPitCount > 0) ActiveTemperingPitCount--;
                return true;
            }
            return false;
        }

        public bool TryFindTemperingPitSlotById(uint pitId)
        {
            for (int i = 0; i < _temperingPits.Length; i++)
            {
                if (_temperingPits[i].IsActive && _temperingPits[i].Id == pitId) return true;
            }
            return false;
        }

        public bool TryToggleBrickMoldRecipe(uint moldId, out bool isAdobeBatch, out bool rejectedCurvedTile)
        {
            isAdobeBatch = false;
            rejectedCurvedTile = false;
            int idx = FindBrickMoldSlotById(moldId);
            if (idx < 0) return false;
            ref BrickMoldInstance mold = ref _brickMolds[idx].Mold;
            if (mold.MoldKind == BrickMoldKind.CurvedTileMold)
            {
                rejectedCurvedTile = true;
                return true;
            }
            mold.IsAdobeBatch = !mold.IsAdobeBatch;
            isAdobeBatch = mold.IsAdobeBatch;
            return true;
        }

        public bool TryCompleteAtomicBrickMoldHold(
            uint moldId,
            bool isAdobeMix,
            bool usedRawClay,
            Span<DryingBrickSlot> outGreenUnits,
            out DemoldResult result,
            byte loadedClaySubId)
        {
            result = default;
            int idx = FindBrickMoldSlotById(moldId);
            if (idx < 0) return false;
            if (!BrickAndCeramicProcessCore.TryCompleteAtomicMoldHold(
                    ref _brickMolds[idx].Mold, isAdobeMix, usedRawClay, outGreenUnits, out result, emitLog: true))
            {
                return false;
            }
            _brickMolds[idx].LoadedClaySubId = loadedClaySubId;
            return true;
        }

        public bool TryPlaceEmptyClampKilnAtSite(SysVec3 position, out uint kilnId, out string feedback)
        {
            kilnId = 0u;
            feedback = string.Empty;
            // Alan C.9 (Q-C11): Iki ocak arasi min 2.2 m mesafe (1.92x1.92m govde + 0.28m koridor)
            float minDistSq = BrickAndCeramicProcessCore.MinClampKilnSpacingMeters * BrickAndCeramicProcessCore.MinClampKilnSpacingMeters;
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (!_clampKilns[i].IsActive) continue;
                if (SysVec3.DistanceSquared(position, _clampKilns[i].Position) < minDistSq)
                {
                    feedback = "⚠️ Başka bir ocağa çok yakın (min 2.2 m mesafe gerekir)!";
                    return false;
                }
            }
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (_clampKilns[i].IsActive) continue;
                kilnId = _nextId++;
                ClampKilnRecord emptyKiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln(isPermanentMasonryKiln: false);
                emptyKiln.FuelUnitsLoaded = 4; // Q-C11: Kurulumdaki 4x yarik odun dogrudan baslangic yakit yatagi olur (cift odeme yok!)
                _clampKilns[i] = new ClampKilnSiteRecord
                {
                    Id = kilnId,
                    Position = position,
                    Kiln = emptyKiln,
                    IsActive = true
                };
                ActiveClampKilnCount++;
                feedback = $"🔥 Boş Sahra Ocağı (#{kilnId} · 0/64 · Yakıt: 4/4 hazır!)";
                return true;
            }
            feedback = "⚠️ Sahada aktif Clamp Kiln kapasitesi dolu.";
            return false;
        }

        /// <summary>
        /// Alan C.10 (Q-C13, R2-QC1, R2-QC3): Elde tasinan tuglalari sonuk ClampKiln icine artimli yukler (0-GC).
        /// Nem &gt; 0.08f iken confirmWetLoadOverride == false ise reddeder; [Shift+E] ile zorla yuklenebilir.
        /// </summary>
        public bool TryLoadCarriedBrickIntoClampKiln(
            uint kilnId,
            int brickCount,
            float batchMoisture01,
            bool isTileBatch,
            bool confirmWetLoadOverride,
            out int loadedCount,
            out bool wetSteamRiskWarning,
            out string feedback)
        {
            loadedCount = 0;
            wetSteamRiskWarning = false;
            feedback = string.Empty;
            if (brickCount <= 0)
            {
                feedback = "⚠️ Yüklenecek tuğla yok!";
                return false;
            }

            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }

            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            if (kiln.IsLit || kiln.IsFiringComplete)
            {
                feedback = "⚠️ Ocak yanıyor veya pişirme tamamlandı — yeni tuğla yüklenemez!";
                return false;
            }
            int free = Math.Max(0, BrickAndCeramicProcessCore.MaxClampKilnBricks - kiln.TotalLoadedBricks);
            if (free <= 0)
            {
                feedback = $"⚠️ Ocak dolu ({kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks}) — yanındaki BOŞ ocağa yükleyin veya [E] ile ateşleyin!";
                return false;
            }
            if (!kiln.IsPermanentMasonryKiln && kiln.MudSealed)
            {
                feedback = "⚠️ Ocak çamurla sıvalı! Sıvayı açıp tuğla eklemek için [Shift+E] basın (veya ateşlemek için [E]).";
                return false;
            }

            if (kiln.TotalLoadedBricks > 0 && kiln.IsTileBatch != isTileBatch)
            {
                feedback = "⚠️ Bu ocakta farklı ürün tipi (tuğla/kiremit) dizili!";
                return false;
            }

            int toLoad = Math.Min(brickCount, free);
            float clampedMoist = Math.Clamp(batchMoisture01, 0f, 1f);
            if (!BrickAndCeramicProcessCore.TryLoadBricksIntoClampKiln(
                    ref kiln,
                    toLoad,
                    clampedMoist,
                    isTileBatch,
                    confirmWetLoadOverride,
                    out wetSteamRiskWarning))
            {
                feedback = wetSteamRiskWarning
                    ? $"🔒 Tuğla ıslak (%{clampedMoist * 100f:0} > %8) — kurutun veya [Shift+E] ile zorla yükleyin!"
                    : "⚠️ Tuğla ocağa yüklenemedi!";
                return false;
            }

            loadedCount = toLoad;
            string unitName = isTileBatch ? "kiremit" : "tuğla";
            feedback = wetSteamRiskWarning
                ? $"⚠️ ZORLA YÜKLENDİ: {loadedCount}× ISLAK {unitName} (%{clampedMoist * 100f:0} nem > %8) — 100–204°C BUHAR PATLAMASI riski! ({kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks})"
                : $"🧱 {loadedCount}× kuru {unitName} (%{clampedMoist * 100f:0} nem) ocağa dizildi! (Tuğla: {kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks})";
            return true;
        }

        public bool TryWithdrawUnfiredBricksFromClampKilnAtSite(
            uint kilnId,
            int maxCount,
            out int withdrawnCount,
            out bool isTileBatch,
            out float avgMoisture01,
            out string feedback)
        {
            withdrawnCount = 0;
            isTileBatch = false;
            avgMoisture01 = BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01;
            feedback = string.Empty;
            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }
            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            if (!BrickAndCeramicProcessCore.TryWithdrawUnfiredBricksFromClampKiln(
                    ref kiln, maxCount, out withdrawnCount, out isTileBatch, out avgMoisture01))
            {
                feedback = kiln.MudSealed
                    ? "⚠️ Ocak çamurla sıvalı — önce [Shift+E] ile sıvayı açın, ardından tekrar [Shift+E] ile geri alın!"
                    : "⚠️ Geri alınabilecek pişmemiş tuğla yok!";
                return false;
            }
            feedback = $"♻️ {withdrawnCount}× pişmemiş {(isTileBatch ? "kiremit" : "tuğla")} (%{avgMoisture01 * 100f:0} nem) geri alındı! (Kalan: {kiln.TotalLoadedBricks}/64)";
            return true;
        }

        public bool TryAddFuelToClampKilnAtSite(uint kilnId, int fuelUnits, out string feedback)
        {
            feedback = string.Empty;
            if (fuelUnits <= 0) return false;
            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }

            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            if (kiln.IsLit || kiln.IsFiringComplete)
            {
                feedback = "⚠️ Ocak yanıyor veya pişirme bitti — yeni yakıt eklenemez!";
                return false;
            }

            int addable = Math.Min(fuelUnits, Math.Max(0, 64 - kiln.FuelUnitsLoaded));
            if (addable <= 0)
            {
                feedback = "⚠️ Ocağın yakıt haznesi dolu (64/64)!";
                return false;
            }

            if (!BrickAndCeramicProcessCore.TryAddFuelToClampKiln(ref kiln, addable))
            {
                feedback = "⚠️ Yakıt eklenemedi!";
                return false;
            }

            int req = BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(
                Math.Max(BrickAndCeramicProcessCore.MinClampKilnBricks, kiln.TotalLoadedBricks),
                kiln.IsPermanentMasonryKiln);
            feedback = $"🪵 Sahra Tuğla Ocağına (+{addable}) yakıt eklendi! (Yakıt: {kiln.FuelUnitsLoaded} / min {req})";
            return true;
        }

        public bool TryMudSealClampKilnAtSite(uint kilnId, out string feedback)
        {
            feedback = string.Empty;
            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }

            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            if (kiln.IsPermanentMasonryKiln)
            {
                feedback = "⚠️ Kalıcı tuğla fırın (MasonryKiln) çamur sıvası gerektirmez!";
                return false;
            }
            if (kiln.IsLit || kiln.IsFiringComplete)
            {
                feedback = "⚠️ Yanan veya pişmiş ocak çamurla sıvanamaz/açılamaz!";
                return false;
            }
            if (!kiln.MudSealed && kiln.TotalLoadedBricks <= 0)
            {
                feedback = "⚠️ Çamurla sıvamadan önce ocağa kuru tuğla dizin!";
                return false;
            }

            if (!BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln))
            {
                feedback = "⚠️ Ocak çamur sıvası durumu değiştirilemedi!";
                return false;
            }

            feedback = kiln.MudSealed
                ? "🧱 Ocak dış kabuğu çamurla sıvandığı için 950°C terakota sıcaklığına ulaşabilir (ateş ağzı ve baca açık bırakıldı)!"
                : "🧱 Ocak çamur sıvası kırılıp açıldı (0 kil iadesi) — artık tuğla veya yakıt düzenleyebilirsiniz!";
            return true;
        }

        public bool TryUnsealClampKilnMudAtSite(uint kilnId, out string feedback)
        {
            feedback = string.Empty;
            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }

            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            if (kiln.IsPermanentMasonryKiln)
            {
                feedback = "⚠️ Kalıcı tuğla fırın (MasonryKiln) çamur sıvası açmayı gerektirmez!";
                return false;
            }
            if (kiln.IsLit || kiln.IsFiringComplete)
            {
                feedback = "⚠️ Yanan veya pişmiş ocağın çamur sıvası açılamaz!";
                return false;
            }
            if (!kiln.MudSealed)
            {
                feedback = "ℹ️ Ocak zaten sıvasız — [E] ile doğrudan tuğla/yakıt ekleyebilirsiniz.";
                return false;
            }

            if (!BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln))
            {
                feedback = "⚠️ Çamur sıva açılamadı!";
                return false;
            }

            feedback = "🧱 Çamur sıva açıldı — artık [E] ile tuğla/yakıt ekleyebilirsiniz!";
            return true;
        }

        public bool TryAssembleClampKilnAtSite(
            SysVec3 position,
            ReadOnlySpan<DryingBrickSlot> slots,
            int fuelUnits,
            bool mudSealed,
            out uint kilnId,
            out string feedback)
        {
            kilnId = 0u;
            feedback = string.Empty;
            if (!BrickAndCeramicProcessCore.TryAssembleClampKiln(slots, fuelUnits, mudSealed, out ClampKilnRecord kiln, isPermanentMasonryKiln: false, emitLog: true))
            {
                feedback = "⚠️ Clamp Kiln için 16..64 arası yeşil tuğla/kiremit ve yeterli yakıt (1 yakıt / 4 tuğla) gerekir!";
                return false;
            }
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (_clampKilns[i].IsActive) continue;
                kilnId = _nextId++;
                _clampKilns[i] = new ClampKilnSiteRecord
                {
                    Id = kilnId,
                    Position = position,
                    Kiln = kiln,
                    IsActive = true
                };
                ActiveClampKilnCount++;
                feedback = kiln.HasWetBrickSteamWarning
                    ? $"⚠️ Clamp Kiln (#{kilnId}, {kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks} tuğla) kuruldu ancak {kiln.WetBricksAboveSafeThreshold} ıslak tuğla (>%8 nem) 100–204°C'de buhar patlaması riski taşıyor!" +
                      (mudSealed ? " (Sıvalı — eklemek için [Shift+E] aç, yakmak için [E])" : string.Empty)
                    : (mudSealed
                        ? $"🔥 Çamur sıvalı Clamp Kiln (#{kilnId}, {kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks} tuğla) yakılmaya hazır! ([E] Ateşle · Tuğla eklemek için [Shift+E] sıvayı aç)"
                        : $"⚠️ Sıvasız Clamp Kiln (#{kilnId}, {kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks} tuğla): çamurla sıvanmazsa 720°C'yi geçemez (yarı pişmiş çıkar)!");
                return true;
            }
            feedback = "⚠️ Sahada aktif Clamp Kiln kapasitesi dolu.";
            return false;
        }

        public bool TryIgniteClampKilnAtSite(uint kilnId)
        {
            int idx = FindClampKilnSlotById(kilnId);
            return idx >= 0 && BrickAndCeramicProcessCore.TryIgniteKiln(ref _clampKilns[idx].Kiln);
        }

        public void StepAllClampKilns(
            float dtSeconds,
            float forcedTargetTempC = BrickAndCeramicProcessCore.StandardKilnTargetTempC,
            float ambientTempC = 20f,
            float rainIntensity01 = 0f)
        {
            if (dtSeconds <= 0f || ActiveClampKilnCount <= 0) return;
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (!_clampKilns[i].IsActive) continue;
                if (rainIntensity01 >= BrickAndCeramicProcessCore.ClampKilnRainExtinguishThreshold01)
                {
                    BrickAndCeramicProcessCore.TryApplyRainToClampKiln(ref _clampKilns[i].Kiln, rainIntensity01);
                }
                BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref _clampKilns[i].Kiln, dtSeconds, forcedTargetTempC, ambientTempC, emitLog: true);
            }
        }

        public bool TryUnloadClampKilnAtSite(
            uint kilnId,
            int requestedCount,
            bool usingIronTongs,
            out KilnUnloadAttemptResult result,
            out int woodAshCollected,
            out string feedback)
        {
            result = default;
            woodAshCollected = 0;
            feedback = string.Empty;
            int idx = FindClampKilnSlotById(kilnId);
            if (idx < 0)
            {
                feedback = "⚠️ Clamp Kiln bulunamadı.";
                return false;
            }

            ref ClampKilnRecord kiln = ref _clampKilns[idx].Kiln;
            result = BrickAndCeramicProcessCore.TryUnloadFiredBricks(ref kiln, requestedCount, usingIronTongs, emitLog: true);
            if (result.BurnDamageHp > 0f)
            {
                feedback = $"🔥 YANIK ({result.BurnDamageHp:F0} HP)! Fırın hâlâ {kiln.CoolDownTempC:F0}°C sıcak — < 65°C soğumasını bekleyin veya Demir Maşa kullanın!";
                return false;
            }
            if (!result.Succeeded)
            {
                feedback = $"⚠️ Fırın ({kiln.CoolDownTempC:F0}°C) çıplak elle boşaltmak için fazla sıcak veya pişirme bitmedi.";
                return false;
            }

            if (kiln.WoodAshEmitted > 0)
            {
                woodAshCollected = kiln.WoodAshEmitted;
                kiln.WoodAshEmitted = 0;
            }
            feedback = woodAshCollected > 0
                ? $"🧱 Fırından +{result.UnloadedCount} pişmiş tuğla ve +{woodAshCollected}× Odun Külü (WoodAsh — Potas hammaddesi!) alındı!"
                : $"🧱 Fırından +{result.UnloadedCount} pişmiş tuğla alındı (Kalan: {result.RemainingInKiln}).";
            return true;
        }

        /// <summary>
        /// DOK1 §3.1 &amp; T-U23: Kalici MasonryKiln YALNIZCA kurumus yesil tugla/kiremit kabul eder;
        /// ham "2 Kil + 1 Kum" kisayolu Survival'da kesin olarak reddedilir!
        /// </summary>
        public bool TryLoadDriedGreenBricksIntoMasonryKiln(
            uint stationId,
            ReadOnlySpan<DryingBrickSlot> driedSlots,
            int fuelUnits,
            out string feedback)
        {
            feedback = string.Empty;
            int stIdx = FindStationSlotById(stationId);
            if (stIdx < 0 || _stations[stIdx].StationType != ArchitecturalStationType.MasonryKiln)
            {
                feedback = "⚠️ Hedef MasonryKiln bulunamadı.";
                return false;
            }
            if (!BrickAndCeramicProcessCore.TryAssembleClampKiln(
                    driedSlots, fuelUnits, mudSealed: true, out ClampKilnRecord batch, isPermanentMasonryKiln: true, emitLog: true))
            {
                feedback = "⚠️ MasonryKiln ham kil kabul etmez! Önce Kalıp (BrickMold/CurvedTileMold) -> Kurutma Rafı (%22->%5) ile 16..64 kurumuş yeşil tuğla/kiremit hazırlayın.";
                return false;
            }
            _masonryKilnCeramicBatches[stIdx] = batch;
            _masonryKilnHasCeramicBatch[stIdx] = 1;
            _stations[stIdx].LoadedRawCount = (byte)Math.Min(255, driedSlots.Length);
            _stations[stIdx].FuelCount = (byte)Math.Min(255, _stations[stIdx].FuelCount + fuelUnits);
            feedback = batch.HasWetBrickSteamWarning
                ? $"⚠️ MasonryKiln'e {driedSlots.Length} yeşil tuğla yüklendi (%40 yakıt tasarrufu), ancak {batch.WetBricksAbove10Pct} ıslak tuğla buhar patlaması riski taşıyor!"
                : $"🔥 MasonryKiln'e {driedSlots.Length} kurumuş yeşil tuğla/kiremit yüklendi (%40 yakıt tasarrufu)!";
            return true;
        }

        /// <summary>
        /// DOK1 §3.3 &amp; KN-11: MasonryKiln ham kil kisayolunu reddeder; yalnizca kurumus yesil tugla/kiremit gecit verir.
        /// </summary>
        public static bool ValidateMasonryKilnAllowsRawClayShortcut(bool isCreativeMode, out string rejectReason)
        {
            if (isCreativeMode)
            {
                rejectReason = string.Empty;
                return true;
            }
            rejectReason = "⚠️ MasonryKiln ham 2× Kil + 1× Kum kısayolunu kabul etmez! Sıra: Yoğurma -> BrickMold1/4 veya CurvedTileMold -> BrickDryingRack (%22→%5) -> Fırın (950°C)!";
            return false;
        }

        // --- Derinlestirilmis Istasyon Cekirdekleri (4-Face Ashlar, Potash Glass, >900C Steel) ---
        public bool TryStepMasonsChisel4FaceAshlar(
            uint stationId,
            int faceIndex,
            bool hasMasonChisel,
            bool hasHammer,
            float progressDelta01,
            out int stoneChipsDropped,
            out bool ashlarCompleted)
        {
            stoneChipsDropped = 0;
            ashlarCompleted = false;
            int stIdx = FindStationSlotById(stationId);
            if (stIdx < 0 || _stations[stIdx].StationType != ArchitecturalStationType.MasonsChiselTable)
                return false;
            if (!_stationAshlarStates[stIdx].HasRoughQuarryBlock)
            {
                // Alan 4 P0: Stoksuz bedava blok dogurma fallback'i kaldirildi.
                if (_stations[stIdx].LoadedRawCount == 0)
                {
                    return false;
                }
                _stations[stIdx].LoadedRawCount--;
                _stationAshlarStates[stIdx] = BrickAndCeramicProcessCore.CreateAshlarStateFromRoughBlock();
            }
            bool ok = BrickAndCeramicProcessCore.TryChiselAshlarFace(
                ref _stationAshlarStates[stIdx], faceIndex, hasMasonChisel, hasHammer, progressDelta01, out stoneChipsDropped, emitLog: true);
            ashlarCompleted = _stationAshlarStates[stIdx].IsCompletedAshlar;
            if (ashlarCompleted)
            {
                _stations[stIdx].ReadyOutputCount++;
                _stationAshlarStates[stIdx] = default;
            }
            return ok;
        }

        public GlassMeltStatus TryStepPotashGlassFurnaceBatch(
            uint stationId,
            in PotashGlassBatch incomingBatch,
            float dtSeconds,
            out PotashGlassBatch updatedBatch)
        {
            updatedBatch = incomingBatch;
            int stIdx = FindStationSlotById(stationId);
            if (stIdx < 0 || _stations[stIdx].StationType != ArchitecturalStationType.GlassPotFurnace)
                return GlassMeltStatus.InvalidMix;
            _stationGlassBatches[stIdx] = incomingBatch;
            GlassMeltStatus status = BrickAndCeramicProcessCore.StepPotashGlassMelting(ref _stationGlassBatches[stIdx], dtSeconds);
            updatedBatch = _stationGlassBatches[stIdx];
            return status;
        }

        public bool TryStepHeatedSteelRebarBenchStrike(
            uint stationId,
            SteelForgeProductKind productKind,
            int ironStockUnits,
            float heatedTempC,
            bool hasTongs,
            bool hasForgeHammer,
            out bool rejectedColdBelow900C,
            out bool forgeCompleted)
        {
            rejectedColdBelow900C = false;
            forgeCompleted = false;
            int stIdx = FindStationSlotById(stationId);
            if (stIdx < 0 || _stations[stIdx].StationType != ArchitecturalStationType.SteelRebarBench)
                return false;
            ref HeatedSteelForgeState st = ref _stationSteelForgeStates[stIdx];
            int minRequiredIron = BrickAndCeramicProcessCore.GetRequiredIronStockForSteelProduct(productKind);
            if (st.IronStockUnits == 0 || st.ProductKind != productKind || st.IsCompleted)
            {
                // Alan 4 P0: Gercek stok 0/yetersizken bedava celik partisi dogurma fallback'i kaldirildi.
                int availableStock = Math.Min(ironStockUnits, (int)_stations[stIdx].LoadedRawCount);
                if (ironStockUnits < minRequiredIron || availableStock < minRequiredIron)
                {
                    return false;
                }
                _stations[stIdx].LoadedRawCount = (byte)Math.Max(0, _stations[stIdx].LoadedRawCount - availableStock);
                st = BrickAndCeramicProcessCore.CreateSteelForgeBatch(productKind, availableStock, heatedTempC);
            }
            else if (st.IronStockUnits < minRequiredIron)
            {
                return false;
            }
            else if (heatedTempC > st.CurrentTempC)
            {
                st.CurrentTempC = heatedTempC;
            }

            bool ok = BrickAndCeramicProcessCore.TryApplyHeatedSteelForgeStrike(
                ref st, hasTongs, hasForgeHammer, out rejectedColdBelow900C, emitLog: true);
            forgeCompleted = st.IsCompleted;
            if (forgeCompleted)
            {
                _stations[stIdx].ReadyOutputCount++;
            }
            return ok;
        }

        private int FindQuarryWedgeSiteSlotById(uint siteId)
        {
            if (siteId == 0u) return -1;
            for (int i = 0; i < _quarryWedgeSites.Length; i++)
            {
                if (_quarryWedgeSites[i].IsActive && _quarryWedgeSites[i].Id == siteId) return i;
            }
            return -1;
        }

        private bool ShouldAwardQuarryCellXp(SysVec3 worldPos, double nowTimeSec)
        {
            int cx = (int)MathF.Floor(worldPos.X / 2.0f);
            int cy = (int)MathF.Floor(worldPos.Y / 2.0f);
            int cz = (int)MathF.Floor(worldPos.Z / 2.0f);
            for (int i = 0; i < _recentXpCells.Length; i++)
            {
                if (!_recentXpCells[i].IsValid) continue;
                if (_recentXpCells[i].CellX == cx && _recentXpCells[i].CellY == cy && _recentXpCells[i].CellZ == cz)
                {
                    if ((nowTimeSec - _recentXpCells[i].LastAwardedTimeSec) < QuarryXpCellCooldownSeconds)
                    {
                        return false;
                    }
                    _recentXpCells[i].LastAwardedTimeSec = nowTimeSec;
                    return true;
                }
            }
            _recentXpCells[_recentXpCellWriteIdx] = new RecentXpCellEntry
            {
                CellX = cx,
                CellY = cy,
                CellZ = cz,
                LastAwardedTimeSec = nowTimeSec,
                IsValid = true
            };
            _recentXpCellWriteIdx = (_recentXpCellWriteIdx + 1) % _recentXpCells.Length;
            return true;
        }

        public bool TryCreateQuarryWedgeSite(SysVec3 position, out uint siteId, out string feedback)
        {
            siteId = 0u;
            for (int i = 0; i < _quarryWedgeSites.Length; i++)
            {
                if (_quarryWedgeSites[i].IsActive) continue;
                siteId = _nextId++;
                _quarryWedgeSites[i] = new QuarryWedgeSiteRecord
                {
                    Id = siteId,
                    Position = position,
                    SplitState = QuarryWedgeSplitState.CreateDefault(requiredHoles: 4, requiredStrikes: 6),
                    HasWaterFill = false,
                    ColdDrillAccum = 0f,
                    IsActive = true
                };
                ActiveQuarryWedgeSiteCount++;
                feedback = $"⛏️ Taş ocağı kama noktası (#{siteId}) açıldı (0/4 delik).";
                return true;
            }
            feedback = "⚠️ Taş ocağı kama noktası kapasitesi dolu!";
            return false;
        }

        public bool TryStepQuarryWedgeSite(
            uint siteId,
            bool drillHoleStep,
            bool insertWedgesStep,
            bool hammerStrikeStep,
            bool fillWaterStep,
            float ambientTempC,
            double nowTimeSec,
            out bool blockSplitCompleted,
            out float toolWearDelta01,
            out bool grantXp,
            out string feedback,
            int wedgesConsumed = 0)
        {
            blockSplitCompleted = false;
            toolWearDelta01 = 0f;
            grantXp = false;
            feedback = string.Empty;
            int idx = FindQuarryWedgeSiteSlotById(siteId);
            if (idx < 0)
            {
                feedback = "⚠️ Hedef taş ocağı kama noktası bulunamadı.";
                return false;
            }

            ref QuarryWedgeSiteRecord rec = ref _quarryWedgeSites[idx];
            if (fillWaterStep && !rec.HasWaterFill && rec.SplitState.DrilledHoleCount > 0 && !rec.SplitState.HasSplitRoughBlock)
            {
                rec.HasWaterFill = true;
                rec.SplitState.RequiredStrikes = Math.Max(2, rec.SplitState.RequiredStrikes - 1);
                feedback = $"💧 Kama delikleri su ile dolduruldu (gerekli darbe: {rec.SplitState.RequiredStrikes}).";
                return true;
            }

            bool effectiveDrillStep = drillHoleStep;
            if (drillHoleStep && ambientTempC < 0.0f && rec.SplitState.DrilledHoleCount < rec.SplitState.RequiredHoleCount)
            {
                rec.ColdDrillAccum += 0.75f;
                if (rec.ColdDrillAccum < 1.0f)
                {
                    feedback = $"❄️ Soğuk kaya ({ambientTempC:0.0}°C < 0°C, 0.75× verim): delik ilerlemesi %{rec.ColdDrillAccum * 100f:0}.";
                    return true;
                }
                rec.ColdDrillAccum -= 1.0f;
            }

            bool wasSplit = rec.SplitState.HasSplitRoughBlock;
            bool wasWedgesInserted = rec.SplitState.WedgesInserted;
            bool ok = BrickAndCeramicProcessCore.TryStepQuarryFeatherAndWedges(
                ref rec.SplitState,
                effectiveDrillStep,
                insertWedgesStep,
                hammerStrikeStep);
            if (!ok)
            {
                feedback = rec.SplitState.DrilledHoleCount < rec.SplitState.RequiredHoleCount
                    ? $"⚠️ Önce 4 deliği tamamlayın ({rec.SplitState.DrilledHoleCount}/{rec.SplitState.RequiredHoleCount})."
                    : (!rec.SplitState.WedgesInserted
                        ? "⚠️ Önce demir kamaları deliklere çakın."
                        : "⚠️ Kaya zaten yarıldı.");
                return false;
            }

            if (!wasWedgesInserted && rec.SplitState.WedgesInserted)
            {
                // Anti-dupe: yalnizca gercekten tuketilen kama adedi iade icin kaydedilir.
                rec.InsertedWedgeCount = Math.Max(0, wedgesConsumed);
            }

            if (!wasSplit && rec.SplitState.HasSplitRoughBlock)
            {
                blockSplitCompleted = true;
                toolWearDelta01 = 0.01f; // Alan 4: %1/blok asinma
                grantXp = ShouldAwardQuarryCellXp(rec.Position, nowTimeSec);
                feedback = grantXp
                    ? $"🪨 Kaya yarıldı! Kaba kesme taş bloğu çıkarıldı (#{siteId})."
                    : $"🪨 Kaya yarıldı! Kaba kesme taş bloğu çıkarıldı (#{siteId}, XP beklemede: 120s).";
            }
            else if (!wasWedgesInserted && rec.SplitState.WedgesInserted)
            {
                feedback = $"🔩 Kamalar çakıldı ({rec.SplitState.DrilledHoleCount} delik, kayıtlı kama: {rec.InsertedWedgeCount}) — şimdi çekiçle {rec.SplitState.RequiredStrikes} darbe vurun (veya su döküp -1 darbe kazanın).";
            }
            else if (drillHoleStep)
            {
                feedback = $"⛏️ Delik açıldı: {rec.SplitState.DrilledHoleCount}/{rec.SplitState.RequiredHoleCount}";
            }
            else if (hammerStrikeStep)
            {
                feedback = $"🔨 Kama darbesi: {rec.SplitState.HammerStrikes}/{rec.SplitState.RequiredStrikes}";
            }
            return true;
        }

        public bool TryRefundQuarryWedges(uint siteId, out int refundedWedges, out string feedback)
        {
            refundedWedges = 0;
            feedback = string.Empty;
            int idx = FindQuarryWedgeSiteSlotById(siteId);
            if (idx < 0) return false;
            ref QuarryWedgeSiteRecord rec = ref _quarryWedgeSites[idx];
            if (!rec.SplitState.WedgesInserted || rec.SplitState.HasSplitRoughBlock)
            {
                feedback = "⚠️ Bu noktada geri alınabilir takılı kama yok.";
                return false;
            }
            int actualRefund = rec.InsertedWedgeCount;
            rec.InsertedWedgeCount = 0;
            rec.SplitState.WedgesInserted = false;
            rec.SplitState.HammerStrikes = 0;
            if (actualRefund <= 0)
            {
                feedback = "⚠️ Bu noktada geri alınabilir tüketilmiş kama yok.";
                return false;
            }
            refundedWedges = actualRefund;
            feedback = $"🔩 {refundedWedges}× demir kama %100 sağlam geri alındı (#{siteId})!";
            return true;
        }

        public bool TryRemoveQuarryWedgeSite(uint siteId)
        {
            int idx = FindQuarryWedgeSiteSlotById(siteId);
            if (idx < 0) return false;
            _quarryWedgeSites[idx] = default;
            if (ActiveQuarryWedgeSiteCount > 0) ActiveQuarryWedgeSiteCount--;
            return true;
        }

        private int FindSitePileSlotById(uint pileId)
        {
            if (pileId == 0u) return -1;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                if (_sitePiles[i].IsActive && _sitePiles[i].Id == pileId) return i;
            }
            return -1;
        }

        private int FindStationSlotById(uint stationId)
        {
            if (stationId == 0u) return -1;
            for (int i = 0; i < _stations.Length; i++)
            {
                if (_stations[i].IsActive && _stations[i].Id == stationId) return i;
            }
            return -1;
        }

        private int FindBrickMoldSlotById(uint moldId)
        {
            if (moldId == 0u) return -1;
            for (int i = 0; i < _brickMolds.Length; i++)
            {
                if (_brickMolds[i].IsActive && _brickMolds[i].Id == moldId) return i;
            }
            return -1;
        }

        private int FindDryingRackSlotById(uint rackId)
        {
            if (rackId == 0u) return -1;
            for (int i = 0; i < _dryingRacks.Length; i++)
            {
                if (_dryingRacks[i].IsActive && _dryingRacks[i].Id == rackId) return i;
            }
            return -1;
        }

        private int FindClampKilnSlotById(uint kilnId)
        {
            if (kilnId == 0u) return -1;
            for (int i = 0; i < _clampKilns.Length; i++)
            {
                if (_clampKilns[i].IsActive && _clampKilns[i].Id == kilnId) return i;
            }
            return -1;
        }

        private int FindPalletSledSlotById(uint sledId)
        {
            if (sledId == 0u) return -1;
            for (int i = 0; i < _palletSleds.Length; i++)
            {
                if (_palletSleds[i].IsActive && _palletSleds[i].Id == sledId) return i;
            }
            return -1;
        }
    }

    public enum HoistPayloadKind : byte
    {
        None = 0,
        TimberLog = 1,
        ConcreteBucketBatch = 2,
        MasonryPallet = 3,
        RebarBundle = 4,
        SteelBeam = 5
    }

    public static class HoistPayloadCatalog
    {
        public static float EstimatePayloadMassKg(HoistPayloadKind kind, int count)
        {
            int c = Math.Max(1, count);
            return kind switch
            {
                HoistPayloadKind.ConcreteBucketBatch => Math.Clamp(c * 22f, 40f, 240f),
                HoistPayloadKind.MasonryPallet => Math.Clamp(c * 12f, 40f, 240f),
                HoistPayloadKind.RebarBundle => Math.Clamp(c * 32f, 45f, 240f),
                HoistPayloadKind.SteelBeam => Math.Clamp(c * 40f, 50f, 240f),
                HoistPayloadKind.TimberLog => Math.Clamp(c * 90f, 60f, 280f),
                _ => 120f
            };
        }

        public static string GetTurkishLabel(HoistPayloadKind kind) => kind switch
        {
            HoistPayloadKind.ConcreteBucketBatch => "Taze Beton Kovası Grubu",
            HoistPayloadKind.MasonryPallet => "Tuğla / Taş Paleti",
            HoistPayloadKind.RebarBundle => "Donatı Demiri Demeti",
            HoistPayloadKind.SteelBeam => "Çelik Kiriş / Sac Paketi",
            HoistPayloadKind.TimberLog => "Yapı Kütüğü",
            _ => "Boş Sepet"
        };
    }

    /// <summary>
    /// Faz R4.5: Şantiye paletleri (StoneBrickPallet, TimberStack vb.) için dünya-uzayı derz/ek yeri
    /// kayması üretmeyen (0 doku kayması, +0.0 MB VRAM) ayrı ayrı 3B prizma tuğla, kesme taş ve çıtalı kalas
    /// istif üreteci. Saf C# (.NET 10 + Unity 6 ortak, 0 B/kare steady-state GC).
    /// </summary>
    public static class SitePileMeshBuilder
    {
        public const float PalletDeckTopY = 0.1405f;

        public static byte ResolveDefaultMaterialForPileKind(SiteMaterialPileKind kind) => kind switch
        {
            SiteMaterialPileKind.LogStack => MaterialIdCatalog.OakWood,
            SiteMaterialPileKind.StoneBrickPallet => MaterialIdCatalog.FiredClayBrick,
            SiteMaterialPileKind.TimberStack => MaterialIdCatalog.WoodPlank,
            SiteMaterialPileKind.MortarTrough => MaterialIdCatalog.LimeWashPlaster,
            SiteMaterialPileKind.SteelAndRebarRack => MaterialIdCatalog.StructuralSteelHBeam,
            SiteMaterialPileKind.CementAndLimeStack => MaterialIdCatalog.Limestone,
            SiteMaterialPileKind.ConcreteMixingTrough => MaterialIdCatalog.WetPortlandConcrete,
            SiteMaterialPileKind.SpoilPile => MaterialIdCatalog.Dirt,
            _ => MaterialIdCatalog.WoodPlank
        };

        /// <summary>
        /// StratocraftUberShader.hlsl içindeki duvar derz ızgarasını (isMasonryMat: 120,123,126,127,128,130,132,137,146,147)
        /// ve biyom falez boyamasını (1,8,14) tetiklemeyen tek parça derzsiz pişmiş terakota / kesme taş / mermer
        /// görsel MaterialID karşılığını döndürür. (Oyun mantığındaki pile.MaterialId değişmez.)
        /// </summary>
        public static byte ResolveJointFreePalletBlockMaterial(byte rawMatId) => rawMatId switch
        {
            0 or MaterialIdCatalog.FiredClayBrick or MaterialIdCatalog.EnglishBondBrickMasonry or MaterialIdCatalog.RoofClayTile
                => MaterialIdCatalog.PlasterPaintTerracotta, // RGB(188, 92, 62) pişmiş tuğla kırmızısı, sıfır derz çizgisi
            MaterialIdCatalog.AdobeBrickBlock or MaterialIdCatalog.CobMudBrick or MaterialIdCatalog.RammedEarthCompacted or MaterialIdCatalog.DriedRammedEarth
                => MaterialIdCatalog.StrawChinkingBundle,    // RGB(204, 178, 104) derzsiz kerpiç tonu
            MaterialIdCatalog.CutAshlarStone or MaterialIdCatalog.LimeMortarStoneWall or MaterialIdCatalog.Limestone or MaterialIdCatalog.CrushedLimeAggregate
                => MaterialIdCatalog.Limestone,              // RGB(207, 198, 178) derzsiz kesme kireçtaşı
            MaterialIdCatalog.DressedMarbleBlock or MaterialIdCatalog.Marble
                => MaterialIdCatalog.PlasterPaintWhite,      // RGB(242, 238, 230) derzsiz ve biyom-bağımsız beyaz mermer
            MaterialIdCatalog.StoneBrick or MaterialIdCatalog.Stone or MaterialIdCatalog.Cobblestone or MaterialIdCatalog.WetPortlandConcrete or MaterialIdCatalog.CuredReinforcedConcrete
                => MaterialIdCatalog.Stalagnate,             // RGB(118, 114, 124) derzsiz gri yontma taş
            MaterialIdCatalog.ObsidianBrick
                => MaterialIdCatalog.NaturalObsidian,
            _ => rawMatId
        };

        /// <summary>
        /// Kereste istiflerinde (TimberStack) dünya-uzayı 0.25m duvar tahtası ek yerlerini (121,141,142,152)
        /// tetiklemeyen saf 3B ahşap damarlı veya metalik görsel MaterialID karşılığını döndürür.
        /// </summary>
        public static byte ResolveJointFreeTimberPlankMaterial(byte rawMatId) => rawMatId switch
        {
            0 or MaterialIdCatalog.WoodPlank or MaterialIdCatalog.FormworkTimberBoard or MaterialIdCatalog.PlywoodOsbPanel
                or MaterialIdCatalog.TreatedTimberBeam or MaterialIdCatalog.ChinkedLogBlock or MaterialIdCatalog.GroovedLogTimber
                or MaterialIdCatalog.TimberShingleRoof
                => MaterialIdCatalog.OakWood, // ProcMode=2 saf 3B ahşap damarı, sıfır dünya-uzayı duvar derzi
            MaterialIdCatalog.SteelRebarMesh or MaterialIdCatalog.ReinforcedSteelBlock or MaterialIdCatalog.StructuralSteelHBeam
                or MaterialIdCatalog.IronTieBeamBlock or MaterialIdCatalog.IronGrating
                => MaterialIdCatalog.Steel,
            _ => rawMatId
        };

        public static bool IsLargeDressedStoneBlockMaterial(byte rawMatId) => rawMatId switch
        {
            MaterialIdCatalog.CutAshlarStone or MaterialIdCatalog.DressedMarbleBlock or MaterialIdCatalog.Marble
                or MaterialIdCatalog.Limestone or MaterialIdCatalog.StoneBrick or MaterialIdCatalog.LimeMortarStoneWall
                or MaterialIdCatalog.ObsidianBrick or MaterialIdCatalog.Stone or MaterialIdCatalog.Cobblestone
                or MaterialIdCatalog.Basalt or MaterialIdCatalog.CuredReinforcedConcrete
                => true,
            _ => false
        };

        /// <summary>
        /// Palet veya teknenin anlık stok sayısına göre dinamik 3B doluluk üçgenlerini üretir ve
        /// üretilen ayrık 3B blok/tuğla/kalas sayısını (<c>emittedBlockCount</c>) döndürür.
        /// </summary>
        public static int BuildDynamicFillMesh(List<FacetedVoxelTriangle> dst, in SiteMaterialPileRecord pile)
        {
            int cap = Math.Max(1, pile.MaxCapacity);
            int cur = Math.Clamp(pile.CurrentCount, 0, cap);
            if (cur <= 0) return 0;

            float ratio = cur / (float)cap;
            byte fillMat = pile.MaterialId != 0 ? pile.MaterialId : ResolveDefaultMaterialForPileKind(pile.Kind);
            int seedBase = (int)(pile.Id * 19u);

            switch (pile.Kind)
            {
                case SiteMaterialPileKind.MortarTrough:
                case SiteMaterialPileKind.ConcreteMixingTrough:
                {
                    float topY = 0.22f + (0.63f - 0.22f) * ratio;
                    EmitPrismBox(dst, new SysVec3(-0.72f, 0.18f, -0.38f), new SysVec3(0.72f, topY, 0.38f), fillMat, seedBase, uniformShade: true);
                    return 1;
                }

                case SiteMaterialPileKind.StoneBrickPallet:
                {
                    byte blockVisualMat = ResolveJointFreePalletBlockMaterial(fillMat);
                    if (IsLargeDressedStoneBlockMaterial(fillMat))
                    {
                        // Kesme Taş / İşlenmiş Mermer Paleti: 8 blok/katman × 4 katman = maks 32 ayrı 3B blok,
                        // ~0.018 m hava boşluklu, 90° çapraz istifli (cross-tie, 0.774×0.774 m tam kare izdüşüm, sıfır taşma).
                        int visibleStoneBlocks = Math.Clamp((int)MathF.Ceiling(ratio * 32.0f), 1, 32);
                        const int stonePerLayer = 8;
                        const float stoneW = 0.180f;
                        const float stoneGap = 0.018f;
                        const float stoneL = 2.0f * stoneW + stoneGap; // 0.378 m
                        const float stoneH = 0.120f;
                        const float stoneLayerGapY = 0.005f;
                        const float stoneSpan = 2.0f * stoneL + stoneGap; // 0.774 m == 4*stoneW + 3*stoneGap
                        const float startXZ = -0.5f * stoneSpan;

                        for (int b = 0; b < visibleStoneBlocks; b++)
                        {
                            int layer = b / stonePerLayer;
                            int rem = b % stonePerLayer;
                            float y0 = PalletDeckTopY + layer * (stoneH + stoneLayerGapY);

                            if ((layer & 1) == 0)
                            {
                                int col = rem % 2;
                                int row = rem / 2;
                                float x0 = startXZ + col * (stoneL + stoneGap);
                                float z0 = startXZ + row * (stoneW + stoneGap);
                                EmitPrismBox(dst, new SysVec3(x0, y0, z0), new SysVec3(x0 + stoneL, y0 + stoneH, z0 + stoneW), blockVisualMat, seedBase + b);
                            }
                            else
                            {
                                // Üst katman 90° çapraz istif (4×2 blok, Z ekseni boyunca)
                                int col = rem % 4;
                                int row = rem / 4;
                                float x0 = startXZ + col * (stoneW + stoneGap);
                                float z0 = startXZ + row * (stoneL + stoneGap);
                                EmitPrismBox(dst, new SysVec3(x0, y0, z0), new SysVec3(x0 + stoneW, y0 + stoneH, z0 + stoneL), blockVisualMat, seedBase + b);
                            }
                        }
                        return visibleStoneBlocks;
                    }

                    // Pişmiş Tuğla / Kerpiç Paleti: Gerçek boyutlu ayrı ayrı 3B tuğlalar (0.236 × 0.075 × 0.110 m),
                    // aralarında 0.016 m fiziksel hava boşluğu, kat başına 4×4 = 16 tuğla (maks 64 görünür 3B tuğla),
                    // tek katmanlarda 90° çapraz istif (8×2, 4*L+3*g == 8*W+7*g = 0.992 m ve 4*W+3*g == 2*L+g = 0.488 m -> 0.000 m sarkmasız tam kilit!).
                    int visibleBricks = Math.Clamp((int)MathF.Ceiling(ratio * 64.0f), 1, 64);
                    const int bricksPerLayer = 16;
                    const float brickW = 0.110f;
                    const float brickGap = 0.016f;
                    const float brickL = 2.0f * brickW + brickGap; // 0.236 m (~0.22-0.24 m gerçek tuğla boyu)
                    const float brickH = 0.075f;
                    const float brickLayerGapY = 0.004f;
                    const float packSpanX = 4.0f * brickL + 3.0f * brickGap; // 0.992 m (palet [-0.82..+0.82] içinde)
                    const float packSpanZ = 4.0f * brickW + 3.0f * brickGap; // 0.488 m (palet [-0.80..+0.80] içinde)
                    const float packStartX = -0.5f * packSpanX;
                    const float packStartZ = -0.5f * packSpanZ;

                    for (int b = 0; b < visibleBricks; b++)
                    {
                        int layer = b / bricksPerLayer;
                        int rem = b % bricksPerLayer;
                        float y0 = PalletDeckTopY + layer * (brickH + brickLayerGapY);

                        if ((layer & 1) == 0)
                        {
                            // Çift katman (0, 2): 4×4 = 16 boyuna (X ekseni) tuğla
                            int col = rem % 4;
                            int row = rem / 4;
                            float x0 = packStartX + col * (brickL + brickGap);
                            float z0 = packStartZ + row * (brickW + brickGap);
                            EmitPrismBox(dst, new SysVec3(x0, y0, z0), new SysVec3(x0 + brickL, y0 + brickH, z0 + brickW), blockVisualMat, seedBase + b);
                        }
                        else
                        {
                            // Tek katman (1, 3): 90° çapraz istif (cross-tie) — 8×2 = 16 enine (Z ekseni) tuğla
                            int col = rem % 8;
                            int row = rem / 8;
                            float x0 = packStartX + col * (brickW + brickGap);
                            float z0 = packStartZ + row * (brickL + brickGap);
                            EmitPrismBox(dst, new SysVec3(x0, y0, z0), new SysVec3(x0 + brickW, y0 + brickH, z0 + brickL), blockVisualMat, seedBase + b);
                        }
                    }
                    return visibleBricks;
                }

                case SiteMaterialPileKind.LogStack:
                {
                    int visibleLogs = Math.Clamp((int)MathF.Ceiling(ratio * 12.0f), 1, 12);
                    for (int idx = 0; idx < visibleLogs; idx++)
                    {
                        int layer = idx / 4;
                        int col = idx % 4;
                        float cx = -0.54f + col * 0.36f + (layer % 2) * 0.06f;
                        float y0 = PalletDeckTopY + layer * 0.24f;
                        EmitPrismBox(dst, new SysVec3(cx - 0.15f, y0, -0.74f), new SysVec3(cx + 0.15f, y0 + 0.22f, 0.74f), fillMat, seedBase + idx);
                    }
                    return visibleLogs;
                }

                case SiteMaterialPileKind.TimberStack:
                {
                    // Tek parça levha yerine kat başına 5 yan yana ayrı 3B kalas (~0.022 m fiziksel hava boşluğu)
                    // ve katmanlar arasında 3 adet enine ahşap kurutma çıtası (maks 8 kat × 5 = 40 kalas).
                    byte plankVisualMat = ResolveJointFreeTimberPlankMaterial(fillMat);
                    const byte stickerMat = MaterialIdCatalog.Ironwood;
                    int visiblePlanks = Math.Clamp((int)MathF.Ceiling(ratio * 40.0f), 1, 40);
                    const int planksPerLayer = 5;
                    const float plankW = 0.256f;
                    const float plankGap = 0.022f; // ~0.02 m fiziksel hava boşluğu
                    const float plankH = 0.052f;
                    const float stickerH = 0.018f;
                    const float plankHalfLen = 0.73f;
                    const float totalWidthX = planksPerLayer * plankW + (planksPerLayer - 1) * plankGap; // 1.368 m
                    const float startX = -0.5f * totalWidthX;

                    int layerCount = (visiblePlanks + planksPerLayer - 1) / planksPerLayer;
                    for (int l = 0; l < layerCount; l++)
                    {
                        int planksInLayer = Math.Min(planksPerLayer, visiblePlanks - l * planksPerLayer);
                        float y0 = PalletDeckTopY + l * (plankH + stickerH);

                        if (l > 0)
                        {
                            float stickerX0 = startX - 0.010f;
                            float stickerX1 = startX + planksInLayer * plankW + (planksInLayer - 1) * plankGap + 0.010f;
                            for (int s = 0; s < 3; s++)
                            {
                                float zCenter = (s - 1) * 0.52f; // -0.52, 0.00, +0.52 m enine çıtalar
                                EmitPrismBox(
                                    dst,
                                    new SysVec3(stickerX0, y0 - stickerH, zCenter - 0.022f),
                                    new SysVec3(stickerX1, y0, zCenter + 0.022f),
                                    stickerMat,
                                    seedBase + 500 + l * 7 + s);
                            }
                        }

                        for (int c = 0; c < planksInLayer; c++)
                        {
                            float x0 = startX + c * (plankW + plankGap);
                            int plankIdx = l * planksPerLayer + c;
                            EmitPrismBox(
                                dst,
                                new SysVec3(x0, y0, -plankHalfLen),
                                new SysVec3(x0 + plankW, y0 + plankH, plankHalfLen),
                                plankVisualMat,
                                seedBase + plankIdx);
                        }
                    }
                    return visiblePlanks;
                }

                case SiteMaterialPileKind.SteelAndRebarRack:
                {
                    int bars = Math.Clamp((int)MathF.Ceiling(ratio * 12.0f), 1, 12);
                    for (int b = 0; b < bars; b++)
                    {
                        int layer = b / 4;
                        int col = b % 4;
                        float z = -0.45f + col * 0.30f;
                        float y = 0.22f + layer * 0.18f;
                        EmitPrismBox(dst, new SysVec3(-0.92f, y, z - 0.08f), new SysVec3(0.92f, y + 0.14f, z + 0.08f), fillMat, seedBase + b);
                    }
                    return bars;
                }

                case SiteMaterialPileKind.CementAndLimeStack:
                {
                    int bags = Math.Clamp((int)MathF.Ceiling(ratio * 16.0f), 1, 16);
                    for (int b = 0; b < bags; b++)
                    {
                        int layer = b / 4;
                        int rem = b % 4;
                        int col = rem % 2;
                        int row = rem / 2;
                        float x0 = -0.66f + col * 0.68f;
                        float z0 = -0.64f + row * 0.66f;
                        float y0 = PalletDeckTopY + layer * 0.16f;
                        EmitPrismBox(dst, new SysVec3(x0, y0, z0), new SysVec3(x0 + 0.62f, y0 + 0.14f, z0 + 0.58f), fillMat, seedBase + b);
                    }
                    return bags;
                }

                case SiteMaterialPileKind.SpoilPile:
                {
                    float h = 0.16f + (0.78f - 0.16f) * ratio;
                    float wBase = 0.42f + (0.74f - 0.42f) * ratio;
                    EmitPrismBox(dst, new SysVec3(-wBase, 0.06f, -wBase), new SysVec3(wBase, 0.06f + h * 0.55f, wBase), fillMat, seedBase, uniformShade: true);
                    float wTop = wBase * 0.60f;
                    EmitPrismBox(dst, new SysVec3(-wTop, 0.06f + h * 0.55f, -wTop), new SysVec3(wTop, 0.06f + h, wTop), fillMat, seedBase + 1, uniformShade: true);
                    return 2;
                }

                default:
                    return 0;
            }
        }

        public static void EmitPrismBox(
            List<FacetedVoxelTriangle> dst,
            SysVec3 min,
            SysVec3 max,
            byte matId,
            int blockSeed,
            bool uniformShade = false)
        {
            byte topShade = 215;
            byte zFaceShade = 215;
            byte xFaceShade = 215;
            byte botShade = 195;
            byte sideAo = 255;
            byte botAo = 255;

            if (!uniformShade)
            {
                uint h = (uint)blockSeed * 747796405u + 2891336453u;
                h = ((h >> ((int)(h >> 28) + 4)) ^ h) * 277803737u;
                int jitter = (int)((h >> 8) & 31u) - 15; // [-15..+16] doğal fırınlama/damar ton farkı
                topShade = (byte)Math.Clamp(228 + jitter, 176, 252);
                zFaceShade = (byte)Math.Clamp(208 + jitter, 156, 236);
                xFaceShade = (byte)Math.Clamp(190 + jitter, 140, 220);
                botShade = (byte)Math.Clamp(166 + jitter, 120, 198);
                sideAo = 238;
                botAo = 176;
            }

            EmitPrismQuad(dst, new SysVec3(min.X, min.Y, min.Z), new SysVec3(min.X, max.Y, min.Z), new SysVec3(max.X, max.Y, min.Z), new SysVec3(max.X, min.Y, min.Z), new SysVec3(0f, 0f, -1f), matId, zFaceShade, sideAo);
            EmitPrismQuad(dst, new SysVec3(max.X, min.Y, max.Z), new SysVec3(max.X, max.Y, max.Z), new SysVec3(min.X, max.Y, max.Z), new SysVec3(min.X, min.Y, max.Z), new SysVec3(0f, 0f, 1f), matId, zFaceShade, sideAo);
            EmitPrismQuad(dst, new SysVec3(min.X, min.Y, max.Z), new SysVec3(min.X, max.Y, max.Z), new SysVec3(min.X, max.Y, min.Z), new SysVec3(min.X, min.Y, min.Z), new SysVec3(-1f, 0f, 0f), matId, xFaceShade, sideAo);
            EmitPrismQuad(dst, new SysVec3(max.X, min.Y, min.Z), new SysVec3(max.X, max.Y, min.Z), new SysVec3(max.X, max.Y, max.Z), new SysVec3(max.X, min.Y, max.Z), new SysVec3(1f, 0f, 0f), matId, xFaceShade, sideAo);
            EmitPrismQuad(dst, new SysVec3(min.X, max.Y, min.Z), new SysVec3(min.X, max.Y, max.Z), new SysVec3(max.X, max.Y, max.Z), new SysVec3(max.X, max.Y, min.Z), new SysVec3(0f, 1f, 0f), matId, topShade, 255);
            EmitPrismQuad(dst, new SysVec3(min.X, min.Y, max.Z), new SysVec3(min.X, min.Y, min.Z), new SysVec3(max.X, min.Y, min.Z), new SysVec3(max.X, min.Y, max.Z), new SysVec3(0f, -1f, 0f), matId, botShade, botAo);
        }

        private static void EmitPrismQuad(
            List<FacetedVoxelTriangle> dst,
            SysVec3 va,
            SysVec3 vb,
            SysVec3 vc,
            SysVec3 vd,
            SysVec3 vn,
            byte matId,
            byte facetShade,
            byte ao)
        {
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = facetShade, AmbientOcclusion = ao });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = facetShade, AmbientOcclusion = ao });
        }
    }

#if UNITY_5_3_OR_NEWER
    public enum TimberSiteRigKind : byte
    {
        WoodScaffolding = 0,
        ParbuckleRamp2To1 = 1,
        GinPoleHoist = 2,
        SimpleWoodenLadder = 4
    }

    public struct ArchitectLadderVolume
    {
        public Vector3 BaseWorldPos;
        public float YawDeg;
        public float HeightM;
        public uint OwnerToken;
        public bool IsActive;
    }

    /// <summary>
    /// Asama 1.3: Survival Şantiye Kaldırma & Erişim Araçları (0 yeni doku VRAM):
    /// - Ahşap İskele (2x2x2m yürünebilir platform + tırmanma merdiveni, %100 iadeli söküm)
    /// - Parbuckle 2:1 Eğik Kütük Rampası (2 sırık + 2 lif halat, geri kaymayan mandallı 3B yuvarlama)
    /// - Gin Pole Makaralı Vinç (A-çerçeve + makara çarkı + gerdirme ipi, 3. kata dikey kiriş çekme)
    /// - Ahşap El Merdiveni (3.40m, 12° eğimli taşınabilir tırmanma merdiveni, %100 iadeli söküm)
    /// </summary>
    public sealed class Stage1TimberSiteRigController
    {
        public const float ScaffoldPlatformHeightM = 2.04f;
        public const int ScaffoldMiniPalletMaxBricks = ScaffoldingMiniPalletState.MaxMiniBricks;
        public const int ScaffoldMiniPalletMaxMortar = ScaffoldingMiniPalletState.MaxMiniMortar;
        public const float DefaultGinPoleLiftHeightM = 10.5f;
        public const float PulleyCraneLiftHeightM = 14.0f;
        public const float MaxHoistLiftHeight = PulleyCraneLiftHeightM;
        public const float SimpleLadderHeightM = 3.40f;
        public const float SimpleLadderLeanDeg = 12.0f;

        public sealed class SiteRigInstance
        {
            public uint RigId;
            public TimberSiteRigKind Kind;
            public Vector3 Position;
            public float YawDeg;
            public GameObject? RootGo;
            public GameObject? HoistedLogGo;
            public TimberHoistState HoistState;
            public float MaxLiftHeightM;
            public bool IsPulleyCraneKit;
            public bool BuiltFromPackagedKit;
            public bool HasLoadedLog;
            public HoistPayloadKind PayloadKind;
            public byte LoadedItemKind;
            public byte LoadedItemSubId;
            public int LoadedItemCount;
            public byte LoadedMaterialId;
            public float LoadedLogLengthM;
            public float LoadedLogDiamM;
            public byte LoadedWoodMat;

            // Faz R4.2A: WoodScaffolding entegre ust kat mini-paleti (maks 24 tugla + 2 harc kovasi)
            public int MiniBrickCount;
            public int MiniMortarCount;
            public byte MiniBrickMaterialId = MaterialIdCatalog.FiredClayBrick;
            public GameObject? MiniPalletVisualGo;
            public GameObject? MiniPalletFillGo;
            public int RenderedMiniBrickCount = -1;
            public int RenderedMiniMortarCount = -1;

            public bool HasLoadedPayload => HasLoadedLog || PayloadKind != HoistPayloadKind.None;
            public bool HasScaffoldMiniPalletStock => Kind == TimberSiteRigKind.WoodScaffolding && (MiniBrickCount > 0 || MiniMortarCount > 0);
        }

        private readonly List<SiteRigInstance> _rigs = new(16);
        private readonly ArchitectLadderVolume[] _archLadders = new ArchitectLadderVolume[16];
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(1024);
        private readonly GameObject?[] _stationVisuals = new GameObject?[SiteStationAndPileRegistry.MaxArchitecturalStations];
        private readonly GameObject?[] _pileVisuals = new GameObject?[SiteStationAndPileRegistry.MaxSitePiles];
        private readonly GameObject?[] _pileFillVisuals = new GameObject?[SiteStationAndPileRegistry.MaxSitePiles];
        private readonly GameObject?[] _tarpaulinShedVisuals = new GameObject?[SiteStationAndPileRegistry.MaxTarpaulinSheds];
        private readonly GameObject?[] _siteBrazierVisuals = new GameObject?[SiteStationAndPileRegistry.MaxSiteBraziers];
        private readonly GameObject?[] _brickMoldVisuals = new GameObject?[SiteStationAndPileRegistry.MaxBrickMolds];
        private readonly GameObject?[] _brickMoldFillVisuals = new GameObject?[SiteStationAndPileRegistry.MaxBrickMolds];
        private readonly GameObject?[] _dryingRackVisuals = new GameObject?[SiteStationAndPileRegistry.MaxBrickDryingRacks];
        private readonly GameObject?[] _dryingRackBricksVisuals = new GameObject?[SiteStationAndPileRegistry.MaxBrickDryingRacks];
        private readonly uint[] _dryingRackVisualStateHash = new uint[SiteStationAndPileRegistry.MaxBrickDryingRacks];
        private readonly GameObject?[] _clampKilnVisuals = new GameObject?[SiteStationAndPileRegistry.MaxClampKilns];
        private readonly uint[] _clampKilnVisualStateHash = new uint[SiteStationAndPileRegistry.MaxClampKilns];
        private readonly GameObject?[] _palletSledVisuals = new GameObject?[SiteStationAndPileRegistry.MaxPalletSleds];
        private readonly GameObject?[] _quarryWedgeVisuals = new GameObject?[SiteStationAndPileRegistry.MaxQuarryWedgeSites];
        private readonly GameObject?[] _torqueNodeVisuals = new GameObject?[MechanicalTorqueNetworkSystem.MaxNodes];
        private readonly int[] _pileVisualRenderedCounts = new int[SiteStationAndPileRegistry.MaxSitePiles];

        private static bool TryLoadRealRevisionGlbMesh(string assetId, out Mesh? glbMesh, out int triCount)
        {
            Mesh? loaded = StructureRoleGlbRegistry.LoadConstructionRevisionGlbMeshCached(assetId);
            if (loaded != null &&
                loaded.vertexCount > 0 &&
                !loaded.name.StartsWith("ArchFallback_", StringComparison.Ordinal))
            {
                glbMesh = loaded;
                triCount = loaded.subMeshCount > 0 ? (int)(loaded.GetIndexCount(0) / 3u) : (loaded.vertexCount / 3);
                return true;
            }

            glbMesh = null;
            triCount = 0;
            return false;
        }

        private static void LogRevisionGlbBindOnce(string caller, string assetId, bool usedGlb, int tris)
        {
            RevisionDiagnosticLogger.LogEvent(
                SiteStationAndPileRegistry.LogTagR75GlbBind,
                caller,
                $"assetId={assetId} usedGlb={usedGlb} tris={tris}");
        }
        private Material? _lastSharedVoxelMat;
        private uint _nextRigId = 1;
        private float _heldLadderY;
        private float _pendingStationStaminaDrain;

        public readonly SiteStationAndPileRegistry StationsAndPiles = new();
        public MechanicalTorqueNetworkSystem TorqueNetwork => StationsAndPiles.TorqueNetwork;
        public SiteBomTrackerBuffer SiteBomTracker => StationsAndPiles.SiteBomTracker;

        public Stage1TimberSiteRigController()
        {
            for (int i = 0; i < _pileVisualRenderedCounts.Length; i++)
            {
                _pileVisualRenderedCounts[i] = -1;
            }
        }

        public int RigCount => _rigs.Count;
        public int ActiveArchLadderCount { get; private set; }
        public bool IsHoldingOnLadder { get; private set; }

        public float ConsumePendingStaminaDrain()
        {
            float d = _pendingStationStaminaDrain;
            _pendingStationStaminaDrain = 0f;
            return d;
        }

        public void ClearArchitectLadderVolumes()
        {
            Array.Clear(_archLadders, 0, _archLadders.Length);
            ActiveArchLadderCount = 0;
        }

        public bool RegisterOrUpdateArchitectLadderVolume(uint ownerToken, Vector3 baseWorldPos, float yawDeg, float heightM)
        {
            if (ownerToken == 0u) return false;

            int freeIdx = -1;
            for (int i = 0; i < _archLadders.Length; i++)
            {
                if (_archLadders[i].IsActive)
                {
                    if (_archLadders[i].OwnerToken == ownerToken)
                    {
                        _archLadders[i].BaseWorldPos = baseWorldPos;
                        _archLadders[i].YawDeg = yawDeg;
                        _archLadders[i].HeightM = Mathf.Max(1.0f, heightM);
                        return true;
                    }
                }
                else if (freeIdx < 0)
                {
                    freeIdx = i;
                }
            }

            if (freeIdx < 0) return false;
            _archLadders[freeIdx] = new ArchitectLadderVolume
            {
                BaseWorldPos = baseWorldPos,
                YawDeg = yawDeg,
                HeightM = Mathf.Max(1.0f, heightM),
                OwnerToken = ownerToken,
                IsActive = true
            };
            ActiveArchLadderCount++;
            return true;
        }

        public bool UnregisterArchitectLadderVolume(uint ownerToken)
        {
            if (ownerToken == 0u) return false;
            for (int i = 0; i < _archLadders.Length; i++)
            {
                if (_archLadders[i].IsActive && _archLadders[i].OwnerToken == ownerToken)
                {
                    _archLadders[i] = default;
                    if (ActiveArchLadderCount > 0) ActiveArchLadderCount--;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Faz M4: Oyuncu 2. veya 3. katta dururken 12.5m yakinindaki Parbuckle Rampa veya Gin Pole Vincin
        /// tepesine cekilip mandallanmis gercek kutugu 1:1 onizleme ve oluga surme icin okur/tuketir!
        /// </summary>
        public bool TryPeekCompletedHoistLog(Vector3 playerPos, float maxRadius, out float lengthM, out float diameterM, out byte woodMat)
        {
            lengthM = 0f;
            diameterM = 0.42f;
            woodMat = MaterialIdCatalog.OakWood;
            float bestSq = maxRadius * maxRadius;
            int bestIdx = -1;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance r = _rigs[i];
                if (!r.HasLoadedLog || r.HoistState.IsCompleted == 0) continue;
                // Yukari cekilmis kutuk yalnizca ust katta / iskelede (rampa veya vincin teslimat kotunda) duran oyuncuya onizleme acar;
                // zemin katta veya bahcede Bos El ile dolasirken ekranda hayalet direk cikarmaz!
                if (playerPos.y < r.Position.y + 1.60f) continue;
                float dx = r.Position.x - playerPos.x;
                float dz = r.Position.z - playerPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;
            SiteRigInstance chosen = _rigs[bestIdx];
            lengthM = Mathf.Clamp(chosen.LoadedLogLengthM, 1.0f, 16.0f);
            diameterM = Mathf.Clamp(chosen.LoadedLogDiamM, 0.34f, 0.56f);
            woodMat = chosen.LoadedWoodMat != 0 ? chosen.LoadedWoodMat : MaterialIdCatalog.OakWood;
            return true;
        }

        public bool TryConsumeCompletedHoistLog(Vector3 playerPos, float maxRadius, out float lengthM, out float diameterM, out byte woodMat)
        {
            lengthM = 0f;
            diameterM = 0.42f;
            woodMat = MaterialIdCatalog.OakWood;
            float bestSq = maxRadius * maxRadius;
            int bestIdx = -1;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance r = _rigs[i];
                if (!r.HasLoadedLog || r.HoistState.IsCompleted == 0) continue;
                if (playerPos.y < r.Position.y + 1.60f) continue;
                float dx = r.Position.x - playerPos.x;
                float dz = r.Position.z - playerPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0) return false;
            SiteRigInstance chosen = _rigs[bestIdx];
            lengthM = Mathf.Clamp(chosen.LoadedLogLengthM, 1.0f, 16.0f);
            diameterM = Mathf.Clamp(chosen.LoadedLogDiamM, 0.34f, 0.56f);
            woodMat = chosen.LoadedWoodMat != 0 ? chosen.LoadedWoodMat : MaterialIdCatalog.OakWood;
            chosen.HasLoadedLog = false;
            chosen.PayloadKind = HoistPayloadKind.None;
            chosen.LoadedItemCount = 0;
            if (chosen.HoistedLogGo != null)
            {
                UnityEngine.Object.Destroy(chosen.HoistedLogGo);
                chosen.HoistedLogGo = null;
            }
            return true;
        }

        public void Clear() => DisposeAll();

        public void DisposeAll()
        {
            for (int i = 0; i < _rigs.Count; i++)
            {
                if (_rigs[i].RootGo != null) UnityEngine.Object.Destroy(_rigs[i].RootGo);
            }
            _rigs.Clear();
            ClearArchitectLadderVolumes();
            IsHoldingOnLadder = false;
            _heldLadderY = 0f;

            for (int i = 0; i < _stationVisuals.Length; i++)
            {
                if (_stationVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_stationVisuals[i]);
                    _stationVisuals[i] = null;
                }
            }

            for (int i = 0; i < _pileVisuals.Length; i++)
            {
                if (_pileVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_pileVisuals[i]);
                    _pileVisuals[i] = null;
                }
                _pileFillVisuals[i] = null;
                _pileVisualRenderedCounts[i] = -1;
            }

            for (int i = 0; i < _tarpaulinShedVisuals.Length; i++)
            {
                if (_tarpaulinShedVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_tarpaulinShedVisuals[i]);
                    _tarpaulinShedVisuals[i] = null;
                }
            }

            for (int i = 0; i < _siteBrazierVisuals.Length; i++)
            {
                if (_siteBrazierVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_siteBrazierVisuals[i]);
                    _siteBrazierVisuals[i] = null;
                }
            }

            for (int i = 0; i < _brickMoldVisuals.Length; i++)
            {
                if (_brickMoldVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_brickMoldVisuals[i]);
                    _brickMoldVisuals[i] = null;
                }
                _brickMoldFillVisuals[i] = null;
            }

            for (int i = 0; i < _dryingRackVisuals.Length; i++)
            {
                if (_dryingRackVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_dryingRackVisuals[i]);
                    _dryingRackVisuals[i] = null;
                }
                _dryingRackBricksVisuals[i] = null;
                _dryingRackVisualStateHash[i] = 0u;
            }

            for (int i = 0; i < _clampKilnVisuals.Length; i++)
            {
                if (_clampKilnVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_clampKilnVisuals[i]);
                    _clampKilnVisuals[i] = null;
                }
                _clampKilnVisualStateHash[i] = 0u;
            }

            for (int i = 0; i < _palletSledVisuals.Length; i++)
            {
                if (_palletSledVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_palletSledVisuals[i]);
                    _palletSledVisuals[i] = null;
                }
            }

            for (int i = 0; i < _quarryWedgeVisuals.Length; i++)
            {
                if (_quarryWedgeVisuals[i] != null)
                {
                    UnityEngine.Object.Destroy(_quarryWedgeVisuals[i]);
                    _quarryWedgeVisuals[i] = null;
                }
            }

            for (int i = 0; i < _torqueNodeVisuals.Length; i++)
            {
                if (_torqueNodeVisuals[i] != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_torqueNodeVisuals[i]);
                    else UnityEngine.Object.DestroyImmediate(_torqueNodeVisuals[i]);
                    _torqueNodeVisuals[i] = null;
                }
            }

            StationsAndPiles.ClearAll();
        }

        /// <summary>
        /// Dalga Q2.3 (QA-AK-19): [F2] santiye kurulumunun dunya genelini silmek yerine yalnizca radiusM (14m)
        /// icindeki iskele/istasyon/yigin/branda/mangal/tork nesnelerini temizlemesini saglar.
        /// </summary>
        public int DisposeWithinRadius(Vector3 center, float radiusM)
        {
            float rSq = radiusM * radiusM;
            int removed = 0;

            for (int i = _rigs.Count - 1; i >= 0; i--)
            {
                Vector3 d = _rigs[i].Position - center;
                d.y = 0f;
                if (d.sqrMagnitude > rSq) continue;
                if (_rigs[i].HoistedLogGo != null) UnityEngine.Object.Destroy(_rigs[i].HoistedLogGo);
                if (_rigs[i].RootGo != null) UnityEngine.Object.Destroy(_rigs[i].RootGo);
                _rigs.RemoveAt(i);
                removed++;
            }

            Span<uint> toRemoveIds = stackalloc uint[64];
            int rmCount = 0;
            ReadOnlySpan<ArchitecturalStationRecord> stSpan = StationsAndPiles.StationsSpan;
            for (int i = 0; i < stSpan.Length && rmCount < toRemoveIds.Length; i++)
            {
                if (!stSpan[i].IsActive) continue;
                float dx = stSpan[i].Position.X - center.x;
                float dz = stSpan[i].Position.Z - center.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    toRemoveIds[rmCount++] = stSpan[i].Id;
                    if (_stationVisuals[i] != null)
                    {
                        UnityEngine.Object.Destroy(_stationVisuals[i]);
                        _stationVisuals[i] = null;
                    }
                }
            }
            for (int k = 0; k < rmCount; k++)
            {
                if (StationsAndPiles.TryRemoveArchitecturalStation(toRemoveIds[k], out _)) removed++;
            }

            rmCount = 0;
            ReadOnlySpan<SiteTarpaulinShedRecord> shedSpan = StationsAndPiles.TarpaulinShedsSpan;
            for (int i = 0; i < shedSpan.Length && rmCount < toRemoveIds.Length; i++)
            {
                if (!shedSpan[i].IsActive) continue;
                float dx = shedSpan[i].Position.X - center.x;
                float dz = shedSpan[i].Position.Z - center.z;
                if (dx * dx + dz * dz <= rSq) toRemoveIds[rmCount++] = shedSpan[i].Id;
            }
            for (int k = 0; k < rmCount; k++)
            {
                if (TryRemoveSiteTarpaulinShed(toRemoveIds[k])) removed++;
            }

            rmCount = 0;
            ReadOnlySpan<SiteBrazierRecord> bzSpan = StationsAndPiles.SiteBraziersSpan;
            for (int i = 0; i < bzSpan.Length && rmCount < toRemoveIds.Length; i++)
            {
                if (!bzSpan[i].IsActive) continue;
                float dx = bzSpan[i].Position.X - center.x;
                float dz = bzSpan[i].Position.Z - center.z;
                if (dx * dx + dz * dz <= rSq) toRemoveIds[rmCount++] = bzSpan[i].Id;
            }
            for (int k = 0; k < rmCount; k++)
            {
                if (TryRemoveSiteBrazier(toRemoveIds[k])) removed++;
            }

            ReadOnlySpan<SiteMaterialPileRecord> pileSpan = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < pileSpan.Length; i++)
            {
                if (!pileSpan[i].IsActive) continue;
                float dx = pileSpan[i].Position.X - center.x;
                float dz = pileSpan[i].Position.Z - center.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    if (_pileVisuals[i] != null)
                    {
                        UnityEngine.Object.Destroy(_pileVisuals[i]);
                        _pileVisuals[i] = null;
                    }
                    _pileFillVisuals[i] = null;
                    _pileVisualRenderedCounts[i] = -1;
                    if (StationsAndPiles.TryWithdrawFromSitePile(pileSpan[i].Id, pileSpan[i].CurrentCount, out _, out _))
                    {
                        removed++;
                    }
                }
            }

            for (int n = 0; n < _torqueNodeVisuals.Length; n++)
            {
                if (_torqueNodeVisuals[n] == null) continue;
                Vector3 d = _torqueNodeVisuals[n]!.transform.position - center;
                d.y = 0f;
                if (d.sqrMagnitude <= rSq && UnregisterTorqueNode(n)) removed++;
            }

            return removed;
        }

        public bool TryGetNearestTorqueHudSummary(Vector3 playerPos, float maxDistM, out string summary)
        {
            summary = string.Empty;
            if (StationsAndPiles.TorqueNetwork.ActiveNodeCount <= 0) return false;
            float maxSq = maxDistM * maxDistM;
            for (int i = 0; i < _torqueNodeVisuals.Length; i++)
            {
                if (_torqueNodeVisuals[i] == null) continue;
                if ((_torqueNodeVisuals[i]!.transform.position - playerPos).sqrMagnitude <= maxSq)
                {
                    summary = GetTorqueNetworkSummary();
                    return true;
                }
            }
            return false;
        }

        public bool TryInteractNearestTorqueNode(Vector3 playerPos, out string feedback, UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Merkezi '+' OBB raycast olmadan tork dugumu etkilesimi yok.
            if (playerCam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(playerCam);
            int aimed = -1;
            int secondNearest = -1;
            float bestDist = 3.8f;
            float secondSq = 12.0f * 12.0f;

            for (int i = 0; i < _torqueNodeVisuals.Length; i++)
            {
                GameObject? go = _torqueNodeVisuals[i];
                if (go == null) continue;
                Transform tr = go.transform;
                Vector3 center = tr.position + Vector3.up * 0.55f;
                if (SingleCrosshairRaycaster.TryIntersectRayObb(
                    ray, center, tr.rotation, new Vector3(0.55f, 0.55f, 0.55f), bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    aimed = i;
                }
            }
            if (aimed < 0) return false;

            Vector3 nearPos = _torqueNodeVisuals[aimed]!.transform.position;
            for (int i = 0; i < _torqueNodeVisuals.Length; i++)
            {
                if (i == aimed || _torqueNodeVisuals[i] == null) continue;
                float dSq = (_torqueNodeVisuals[i]!.transform.position - nearPos).sqrMagnitude;
                if (dSq < secondSq)
                {
                    secondSq = dSq;
                    secondNearest = i;
                }
            }

            if (secondNearest >= 0 && TryLinkTorqueShaft(aimed, secondNearest, out _, out string linkMsg))
            {
                SpawnTorqueShaftVisual(nearPos, _torqueNodeVisuals[secondNearest]!.transform.position);
                feedback = $"⚙️ {linkMsg} | {GetTorqueNetworkSummary()}";
                return true;
            }

            feedback = $"⚙️ {GetTorqueNetworkSummary()}";
            return true;
        }

        private void SpawnTorqueShaftVisual(Vector3 posA, Vector3 posB)
        {
            Vector3 mid = (posA + posB) * 0.5f + Vector3.up * 0.65f;
            Vector3 dir = posB - posA;
            float len = dir.magnitude;
            if (len < 0.25f) return;

            GameObject shaftGo = new GameObject("TorqueShaft_Visual");
            shaftGo.transform.position = mid;
            shaftGo.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir / len);

            _meshScratch.Clear();
            EmitBox(_meshScratch, new Vector3(-0.06f, -len * 0.5f, -0.06f), new Vector3(0.06f, len * 0.5f, 0.06f), MaterialIdCatalog.OakWood);
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_TorqueShaft");
            shaftGo.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = shaftGo.AddComponent<MeshRenderer>();
            if (_lastSharedVoxelMat != null) mr.sharedMaterial = _lastSharedVoxelMat;
        }

        /// <summary>
        /// Dalga Q1.3 (QA-AK-09): Katman 2/3 esyalarini asla sessizce silmeyen 3-kademeli teslimat boru hatti:
        /// 1) Cep/Hotbar (Creative veya Tier-1) -> 2) 4m icindeki uyumlu SiteMaterialPile -> 3) Fiziksel dunya dususu!
        /// </summary>
        public int DeliverItemOrExternalFallback(
            Stage1HolsterAndBackpackController? holsterCtrl,
            Stage1MatterCrystalAndMiningController? miningCtrl,
            InventoryItemKind kind,
            byte subId,
            int count,
            Vector3 dropOriginPos,
            PhysicalItemShapeDna shapeDna,
            out string deliveryChannel)
        {
            deliveryChannel = "envanter";
            if (count <= 0 || kind == InventoryItemKind.Empty) return 0;

            int delivered = 0;
            // DEC-02: [F4] Yaratici modda bile agir/fiziksel esyalar cep/hotbar envanterine ZORLA konulamaz!
            bool allowsPocket = InventoryWeightAndEncumbranceSystem.TryGetCarrySpec((int)kind, subId, out ItemCarrySpec spec) && spec.AllowsPocketOrBackpack;

            if (allowsPocket && holsterCtrl != null && holsterCtrl.InventoryUi != null && miningCtrl != null)
            {
                if (holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(kind, subId, count, miningCtrl, shapeDna))
                {
                    return count;
                }
            }

            // Kademe 2: 4.0 m icindeki uyumlu SiteMaterialPile yiginina aktar (kesin MaterialId eslesmesiyle)
            int remaining = count - delivered;
            if (remaining > 0 && Stage1WheelbarrowController.TryMapItemKindToSitePileKind(kind, out SiteMaterialPileKind targetPileKind))
            {
                byte incomingMat = SiteStationAndPileRegistry.MapCarryItemToSitePileMaterialId((ushort)kind);
                ReadOnlySpan<SiteMaterialPileRecord> piles = StationsAndPiles.SitePilesSpan;
                float bestSq = 4.0f * 4.0f;
                uint bestPileId = 0u;
                for (int i = 0; i < piles.Length; i++)
                {
                    if (!piles[i].IsActive || piles[i].Kind != targetPileKind || piles[i].CurrentCount >= piles[i].MaxCapacity) continue;
                    if (piles[i].CurrentCount > 0 && (incomingMat == MaterialIdCatalog.Air || piles[i].MaterialId != incomingMat)) continue;
                    Vector3 pPos = new Vector3(piles[i].Position.X, piles[i].Position.Y, piles[i].Position.Z);
                    float dSq = (pPos - dropOriginPos).sqrMagnitude;
                    if (dSq <= bestSq)
                    {
                        bestSq = dSq;
                        bestPileId = piles[i].Id;
                    }
                }
                if (bestPileId != 0u)
                {
                    int deposited = StationsAndPiles.BulkDepositIntoPile(bestPileId, remaining, incomingMat);
                    if (deposited > 0)
                    {
                        RefreshSitePileVisual(bestPileId, _lastSharedVoxelMat);
                        delivered += deposited;
                        remaining -= deposited;
                        deliveryChannel = "şantiye paleti";
                    }
                }
            }

            // Kademe 3: Kalan tum parcalari fiziksel dunya nesnesi olarak yere birak (ASLA silme!)
            if (remaining > 0 && miningCtrl != null)
            {
                Vector3 safeDrop = dropOriginPos + new Vector3(0f, 0.45f, 0f);
                miningCtrl.SpawnPhysicalWorldItem(safeDrop, kind, subId, remaining, shapeDna, _lastSharedVoxelMat);
                delivered += remaining;
                deliveryChannel = delivered == remaining ? "zemin düşüşü" : "palet + zemin";
            }

            return delivered;
        }

        public void StepStationsAndPiles(float dt, float maxWindmillOmegaRadPerSec = 0f, bool isCreativeMode = false)
        {
            StationsAndPiles.StepStationsAndWindmillClinker(dt, maxWindmillOmegaRadPerSec, isCreativeMode);
            RefreshAllDirtySitePileVisuals(_lastSharedVoxelMat);
            RefreshAllDirtyU4Visuals(_lastSharedVoxelMat);
        }

        // ---------------------------------------------------------------- Faz R5.2-R5.5 & R7.5: Unity Sahne & PlayMode Yardimcilari

        public int RegisterTorqueNode(
            MechanicalTorqueNetworkSystem.NodeKind kind,
            Vector3 worldPos,
            uint linkedStationId = 0u,
            bool autoLinkWithinRange = false) =>
            RegisterTorqueNode(kind, worldPos, 0f, _lastSharedVoxelMat, linkedStationId, autoLinkWithinRange);

        public int RegisterTorqueNode(
            MechanicalTorqueNetworkSystem.NodeKind kind,
            Vector3 worldPos,
            float yawDeg,
            Material? sharedVoxelMat,
            uint linkedStationId = 0u,
            bool autoLinkWithinRange = false)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            int nodeId = StationsAndPiles.RegisterTorqueNode(
                kind,
                new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                linkedStationId,
                autoLinkWithinRange);
            if (nodeId >= 0 &&
                (uint)nodeId < (uint)_torqueNodeVisuals.Length &&
                SiteStationAndPileRegistry.TryResolveRevisionGlbAssetIdForTorqueNode(kind, out string torqueAssetId))
            {
                if (_torqueNodeVisuals[nodeId] != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(_torqueNodeVisuals[nodeId]);
                    else UnityEngine.Object.DestroyImmediate(_torqueNodeVisuals[nodeId]);
                }

                GameObject go = new GameObject($"TorqueStation_{torqueAssetId}_{nodeId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));

                Mesh m;
                bool usedGlb = TryLoadRealRevisionGlbMesh(torqueAssetId, out Mesh? glbMesh, out int tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                }
                else
                {
                    _meshScratch.Clear();
                    BuildTorqueNodeFallbackMesh(_meshScratch, kind);
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_TorqueStation_{torqueAssetId}_{nodeId}");
                }

                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? effMat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (effMat != null) mr.sharedMaterial = effMat;

                BoxCollider bc = go.AddComponent<BoxCollider>();
                if (kind == MechanicalTorqueNetworkSystem.NodeKind.Waterwheel)
                {
                    bc.center = new Vector3(0f, 1.42f, 0f);
                    bc.size = new Vector3(1.54f, 2.85f, 2.60f);
                }
                else if (kind == MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer)
                {
                    bc.center = new Vector3(0f, 0.59f, 0f);
                    bc.size = new Vector3(1.96f, 1.18f, 1.14f);
                }
                else
                {
                    bc.center = new Vector3(0f, 0.52f, 0f);
                    bc.size = new Vector3(1.24f, 1.05f, 1.64f);
                }

                _torqueNodeVisuals[nodeId] = go;
                LogRevisionGlbBindOnce(nameof(RegisterTorqueNode), torqueAssetId, usedGlb, tris);
            }
            return nodeId;
        }

        public bool UnregisterTorqueNode(int nodeId)
        {
            bool removed = StationsAndPiles.UnregisterTorqueNode(nodeId);
            if (removed && (uint)nodeId < (uint)_torqueNodeVisuals.Length && _torqueNodeVisuals[nodeId] != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_torqueNodeVisuals[nodeId]);
                else UnityEngine.Object.DestroyImmediate(_torqueNodeVisuals[nodeId]);
                _torqueNodeVisuals[nodeId] = null;
            }
            return removed;
        }

        public bool TryLinkTorqueShaft(int nodeA, int nodeB) =>
            StationsAndPiles.TryLinkTorqueShaft(nodeA, nodeB, out _, out _);

        public bool TryLinkTorqueShaft(
            int nodeA,
            int nodeB,
            out MechanicalTorqueNetworkSystem.LinkResult result,
            out string feedback) =>
            StationsAndPiles.TryLinkTorqueShaft(nodeA, nodeB, out result, out feedback);

        public bool UnlinkTorqueShaft(int nodeA, int nodeB) => StationsAndPiles.UnlinkTorqueShaft(nodeA, nodeB);

        public bool TryLoadCrusherInput(int crusherNodeId, int inputItemKindId, int count) =>
            StationsAndPiles.TryLoadCrusherInput(crusherNodeId, inputItemKindId, count);

        public bool TryCollectCrusherOutput(int crusherNodeId, out int outputItemKindId, out int outputCount) =>
            StationsAndPiles.TryCollectCrusherOutput(crusherNodeId, out outputItemKindId, out outputCount);

        public void StepTorqueNetwork(
            float dt,
            float localWindSpeedMps = 0f,
            float riverFlowSpeedMps = 0f,
            float riverWaterDepthM = 0f) =>
            StationsAndPiles.StepTorqueNetwork(dt, localWindSpeedMps, riverFlowSpeedMps, riverWaterDepthM);

        public string GetTorqueNetworkSummary() => StationsAndPiles.GetTorqueNetworkSummary();

        public bool IsMixerPoweredAtPos(Vector3 worldPos, float radiusM = MechanicalTorqueNetworkSystem.MixerPowerRadiusM) =>
            StationsAndPiles.TorqueNetwork.IsMixerPoweredAtPos(worldPos.x, worldPos.y, worldPos.z, radiusM);

        public bool IsPointProtectedBySiteTarpaulinShed(Vector3 worldPos) =>
            StationsAndPiles.IsPointProtectedBySiteTarpaulinShed(new SysVec3(worldPos.x, worldPos.y, worldPos.z));

        public bool IsPointWarmedBySiteBrazier(Vector3 worldPos) =>
            StationsAndPiles.IsPointWarmedBySiteBrazier(new SysVec3(worldPos.x, worldPos.y, worldPos.z));

        public bool TryGetSiteBrazierWarmthBonus(Vector3 worldPos, out float warmthBonusC) =>
            StationsAndPiles.TryGetSiteBrazierWarmthBonus(new SysVec3(worldPos.x, worldPos.y, worldPos.z), out warmthBonusC);

        public bool TryPlaceSiteTarpaulinShed(
            Vector3 worldPos,
            float yawDeg,
            Material? sharedVoxelMat,
            out uint shedId,
            out string feedback,
            float shelterRadiusM = SiteStationAndPileRegistry.DefaultTarpaulinShedShelterRadiusM)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!StationsAndPiles.TryRegisterTarpaulinShed(
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    yawDeg,
                    out shedId,
                    shelterRadiusM))
            {
                feedback = "⚠️ Şantiye branda sundurma kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<SiteTarpaulinShedRecord> span = StationsAndPiles.TarpaulinShedsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != shedId) continue;
                if (_tarpaulinShedVisuals[i] != null) UnityEngine.Object.Destroy(_tarpaulinShedVisuals[i]);

                GameObject go = new GameObject($"SiteTarpaulinShed_{shedId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));

                Mesh m;
                bool usedGlb = TryLoadRealRevisionGlbMesh(SiteStationAndPileRegistry.TarpaulinShedGlbAssetId, out Mesh? glbMesh, out int tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                }
                else
                {
                    _meshScratch.Clear();
                    // 4 kose ahsap direk + egimli branda sundurma catisi (0 yeni doku VRAM yedek mesh)
                    EmitBox(_meshScratch, new Vector3(-1.35f, 0f, -1.05f), new Vector3(-1.23f, 2.15f, -0.93f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 1.23f, 0f, -1.05f), new Vector3( 1.35f, 2.15f, -0.93f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-1.35f, 0f,  0.93f), new Vector3(-1.23f, 2.30f,  1.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 1.23f, 0f,  0.93f), new Vector3( 1.35f, 2.30f,  1.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-1.42f, 2.15f, -1.12f), new Vector3(1.42f, 2.32f, 1.12f), MaterialIdCatalog.StrawChinkingBundle);
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_SiteTarpaulinShed_{shedId}");
                }

                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? mat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (mat != null) mr.sharedMaterial = mat;
                BoxCollider shedCol = go.AddComponent<BoxCollider>();
                shedCol.center = new Vector3(0f, 1.15f, 0f);
                shedCol.size = new Vector3(2.75f, 2.30f, 2.15f);
                _tarpaulinShedVisuals[i] = go;
                LogRevisionGlbBindOnce(nameof(TryPlaceSiteTarpaulinShed), SiteStationAndPileRegistry.TarpaulinShedGlbAssetId, usedGlb, tris);
                break;
            }

            feedback = $"⛺ Şantiye Branda Sundurması kuruldu ({shelterRadiusM:F1}m yağmur koruma alanı)!";
            return true;
        }

        public bool TryRemoveSiteTarpaulinShed(uint shedId)
        {
            ReadOnlySpan<SiteTarpaulinShedRecord> span = StationsAndPiles.TarpaulinShedsSpan;
            int slot = -1;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i].IsActive && span[i].Id == shedId)
                {
                    slot = i;
                    break;
                }
            }
            if (!StationsAndPiles.TryRemoveTarpaulinShed(shedId)) return false;
            if (slot >= 0 && _tarpaulinShedVisuals[slot] != null)
            {
                UnityEngine.Object.Destroy(_tarpaulinShedVisuals[slot]);
                _tarpaulinShedVisuals[slot] = null;
            }
            return true;
        }

        public bool TryPlaceSiteBrazier(
            Vector3 worldPos,
            int initialFuel,
            bool startLit,
            Material? sharedVoxelMat,
            out uint brazierId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!StationsAndPiles.TryRegisterSiteBrazier(
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    initialFuel,
                    startLit,
                    out brazierId))
            {
                feedback = "⚠️ Şantiye mangalı kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<SiteBrazierRecord> span = StationsAndPiles.SiteBraziersSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != brazierId) continue;
                if (_siteBrazierVisuals[i] != null) UnityEngine.Object.Destroy(_siteBrazierVisuals[i]);

                GameObject go = new GameObject($"SiteBrazier_{brazierId}");
                go.transform.position = worldPos;

                Mesh m;
                bool usedGlb = TryLoadRealRevisionGlbMesh(SiteStationAndPileRegistry.SiteBrazierGlbAssetId, out Mesh? glbMesh, out int tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                }
                else
                {
                    _meshScratch.Clear();
                    // Uc ayakli demir mangal haznesi + kor yatagi (0 yeni doku VRAM yedek mesh)
                    EmitBox(_meshScratch, new Vector3(-0.34f, 0f, -0.34f), new Vector3(-0.24f, 0.56f, -0.24f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3( 0.24f, 0f, -0.34f), new Vector3( 0.34f, 0.56f, -0.24f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3(-0.05f, 0f,  0.24f), new Vector3( 0.05f, 0.56f,  0.34f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3(-0.40f, 0.54f, -0.40f), new Vector3(0.40f, 0.86f, 0.40f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3(-0.30f, 0.80f, -0.30f), new Vector3(0.30f, 0.94f, 0.30f), MaterialIdCatalog.PlasterPaintTerracotta);
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_SiteBrazier_{brazierId}");
                }

                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? mat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (mat != null) mr.sharedMaterial = mat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 0.48f, 0f);
                bc.size = new Vector3(0.86f, 0.96f, 0.86f);
                _siteBrazierVisuals[i] = go;
                LogRevisionGlbBindOnce(nameof(TryPlaceSiteBrazier), SiteStationAndPileRegistry.SiteBrazierGlbAssetId, usedGlb, tris);
                break;
            }

            feedback = startLit && initialFuel > 0
                ? $"🔥 Şantiye Mangalı yakıldı ({SiteStationAndPileRegistry.DefaultSiteBrazierHeatRadiusM:F1}m donma-koruma & ısınma alanı)!"
                : "🪵 Şantiye Mangalı kuruldu (yakıt yükleyip tutuşturun)!";
            return true;
        }

        public bool TryRemoveSiteBrazier(uint brazierId)
        {
            ReadOnlySpan<SiteBrazierRecord> span = StationsAndPiles.SiteBraziersSpan;
            int slot = -1;
            for (int i = 0; i < span.Length; i++)
            {
                if (span[i].IsActive && span[i].Id == brazierId)
                {
                    slot = i;
                    break;
                }
            }
            if (!StationsAndPiles.TryRemoveSiteBrazier(brazierId)) return false;
            if (slot >= 0 && _siteBrazierVisuals[slot] != null)
            {
                UnityEngine.Object.Destroy(_siteBrazierVisuals[slot]);
                _siteBrazierVisuals[slot] = null;
            }
            return true;
        }

        // =====================================================================
        // FAZ U4 & U7: TUGLA KALIBI, KURUTMA RAFI, CLAMP KILN & PALET KIZAGI 3B BAGLANTILARI
        // =====================================================================

        public bool TryPlaceBrickMoldVisual(
            BrickMoldKind kind,
            Vector3 worldPos,
            Material? sharedVoxelMat,
            out uint moldId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!StationsAndPiles.TryPlaceBrickMold(kind, new SysVec3(worldPos.x, worldPos.y, worldPos.z), out moldId))
            {
                feedback = "⚠️ Sahada aktif ahşap tuğla kalıbı kapasitesi dolu!";
                return false;
            }

            string glbId = kind switch
            {
                BrickMoldKind.BrickMold4 => "BrickMold4",
                BrickMoldKind.BrickMold6 => string.Empty, // 1:1 3x2 ayri prosedurel kalip (BrickMold4 GLB paylasilmaz!)
                BrickMoldKind.CurvedTileMold => "CurvedTileMold",
                _ => "BrickMold1"
            };
            Vector3 targetMoldOuter = kind switch
            {
                BrickMoldKind.BrickMold4 => new Vector3(0.530f, 0.090f, 0.300f),
                BrickMoldKind.BrickMold6 => new Vector3(0.779f, 0.090f, 0.300f),
                BrickMoldKind.CurvedTileMold => new Vector3(0.268f, 0.090f, 0.398f),
                _ => new Vector3(0.281f, 0.090f, 0.166f)
            };
            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> span = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != moldId) continue;
                if (_brickMoldVisuals[i] != null) UnityEngine.Object.Destroy(_brickMoldVisuals[i]);
                _brickMoldFillVisuals[i] = null;

                GameObject go = new GameObject($"BrickMold_{kind}_{moldId}");
                go.transform.position = worldPos;
                Mesh m;
                Mesh? glbMesh = null;
                int tris = 0;
                bool usedGlb = !string.IsNullOrEmpty(glbId) && TryLoadRealRevisionGlbMesh(glbId, out glbMesh, out tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                    Vector3 bsz = m.bounds.size;
                    bool needsScale = bsz.x > 0.001f && bsz.y > 0.001f && bsz.z > 0.001f &&
                        (Mathf.Abs(bsz.x - targetMoldOuter.x) / targetMoldOuter.x > 0.12f ||
                         Mathf.Abs(bsz.y - targetMoldOuter.y) / targetMoldOuter.y > 0.12f ||
                         Mathf.Abs(bsz.z - targetMoldOuter.z) / targetMoldOuter.z > 0.12f);
                    if (needsScale)
                    {
                        go.transform.localScale = new Vector3(
                            targetMoldOuter.x / bsz.x,
                            targetMoldOuter.y / bsz.y,
                            targetMoldOuter.z / bsz.z);
                    }
                }
                else
                {
                    _meshScratch.Clear();
                    BuildBrickMoldFrameFallbackMesh(_meshScratch, kind);
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_BrickMold_{moldId}");
                }
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? mat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (mat != null) mr.sharedMaterial = mat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                Vector3 invScale = new Vector3(
                    1f / Mathf.Max(0.01f, go.transform.localScale.x),
                    1f / Mathf.Max(0.01f, go.transform.localScale.y),
                    1f / Mathf.Max(0.01f, go.transform.localScale.z));
                bc.center = new Vector3(0f, targetMoldOuter.y * 0.5f * invScale.y, 0f);
                bc.size = new Vector3(
                    (targetMoldOuter.x + 0.012f) * invScale.x,
                    (targetMoldOuter.y + 0.006f) * invScale.y,
                    (targetMoldOuter.z + 0.012f) * invScale.z);

                GameObject fillGo = new GameObject("BrickMoldFill");
                fillGo.transform.SetParent(go.transform, false);
                fillGo.AddComponent<MeshFilter>();
                MeshRenderer fillMr = fillGo.AddComponent<MeshRenderer>();
                if (mat != null) fillMr.sharedMaterial = mat;
                fillGo.SetActive(false);

                _brickMoldVisuals[i] = go;
                _brickMoldFillVisuals[i] = fillGo;
                LogRevisionGlbBindOnce(nameof(TryPlaceBrickMoldVisual), glbId, usedGlb, tris);
                break;
            }

            feedback = $"🧱 Ahşap Kalıp ({kind}, #{moldId}) kuruldu — önce kumlayın, sonra yoğrulmuş kil basın!";
            return true;
        }

        private static void BuildBrickMoldFrameFallbackMesh(List<FacetedVoxelTriangle> dst, BrickMoldKind kind)
        {
            // 5N1K Hata #4: 1:1 gercek tugla (0.225 x 0.075 x 0.110m) ve kiremit (0.210 x 0.065 x 0.340m) olculeri
            const float wall = 0.024f;
            const float div = 0.016f;
            const float floorH = 0.012f;
            const float h = 0.090f;

            int cols = kind == BrickMoldKind.BrickMold6 ? 3 : (kind == BrickMoldKind.BrickMold4 ? 2 : 1);
            int rows = (kind == BrickMoldKind.BrickMold4 || kind == BrickMoldKind.BrickMold6) ? 2 : 1;
            float cellW = kind == BrickMoldKind.CurvedTileMold ? 0.220f : 0.233f;
            float cellD = kind == BrickMoldKind.CurvedTileMold ? 0.350f : 0.118f;
            float outerX = cols * cellW + (cols - 1) * div + wall * 2f;
            float outerZ = rows * cellD + (rows - 1) * div + wall * 2f;
            float hx = outerX * 0.5f;
            float hz = outerZ * 0.5f;

            // 4 dis duvar + ince taban tahtasi
            EmitBox(dst, new Vector3(-hx, 0f, -hz), new Vector3(hx, h, -hz + wall), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3(-hx, 0f, hz - wall), new Vector3(hx, h, hz), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3(-hx, 0f, -hz + wall), new Vector3(-hx + wall, h, hz - wall), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3(hx - wall, 0f, -hz + wall), new Vector3(hx, h, hz - wall), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3(-hx, 0f, -hz), new Vector3(hx, floorH, hz), MaterialIdCatalog.WoodPlank);

            // Ara bolme citalari (2x2 veya 3x2)
            for (int c = 1; c < cols; c++)
            {
                float bx0 = -hx + wall + c * cellW + (c - 1) * div;
                EmitBox(dst, new Vector3(bx0, floorH, -hz + wall), new Vector3(bx0 + div, h, hz - wall), MaterialIdCatalog.OakWood);
            }
            for (int r = 1; r < rows; r++)
            {
                float bz0 = -hz + wall + r * cellD + (r - 1) * div;
                EmitBox(dst, new Vector3(-hx + wall, floorH, bz0), new Vector3(hx - wall, h, bz0 + div), MaterialIdCatalog.OakWood);
            }
        }

        public void RefreshBrickMoldFillVisual(uint moldId, Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> span = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != moldId) continue;
                GameObject? parentGo = _brickMoldVisuals[i];
                if (parentGo == null) return;

                GameObject? fillGo = _brickMoldFillVisuals[i];
                if (fillGo == null)
                {
                    Transform? existingChild = parentGo.transform.Find("BrickMoldFill");
                    if (existingChild != null)
                    {
                        fillGo = existingChild.gameObject;
                    }
                    else
                    {
                        fillGo = new GameObject("BrickMoldFill");
                        fillGo.transform.SetParent(parentGo.transform, false);
                        fillGo.AddComponent<MeshFilter>();
                        fillGo.AddComponent<MeshRenderer>();
                    }
                    _brickMoldFillVisuals[i] = fillGo;
                }

                BrickMoldState state = span[i].Mold.State;
                if (state == BrickMoldState.None || state == BrickMoldState.Placed || state == BrickMoldState.Demolded)
                {
                    if (fillGo.activeSelf) fillGo.SetActive(false);
                    return;
                }

                if (!fillGo.activeSelf) fillGo.SetActive(true);
                Material? mat = sharedMat ?? _lastSharedVoxelMat;
                MeshRenderer? fillMr = fillGo.GetComponent<MeshRenderer>();
                if (fillMr != null && mat != null && fillMr.sharedMaterial != mat)
                {
                    fillMr.sharedMaterial = mat;
                }

                MeshFilter? mf = fillGo.GetComponent<MeshFilter>();
                if (mf == null) return;

                _meshScratch.Clear();
                BuildBrickMoldFillMesh(_meshScratch, in span[i].Mold);
                mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                    _meshScratch,
                    $"Mesh_BrickMoldFill_{moldId}",
                    mf.sharedMesh);
                return;
            }
        }

        private static void BuildBrickMoldFillMesh(List<FacetedVoxelTriangle> dst, in BrickMoldInstance mold)
        {
            BrickMoldKind kind = mold.MoldKind;
            int cols = kind == BrickMoldKind.BrickMold6 ? 3 : (kind == BrickMoldKind.BrickMold4 ? 2 : 1);
            int rows = (kind == BrickMoldKind.BrickMold4 || kind == BrickMoldKind.BrickMold6) ? 2 : 1;

            const float wall = 0.024f;
            const float div = 0.016f;
            float cellW = kind == BrickMoldKind.CurvedTileMold ? 0.220f : 0.233f;
            float cellD = kind == BrickMoldKind.CurvedTileMold ? 0.350f : 0.118f;
            float outerX = cols * cellW + (cols - 1) * div + wall * 2f;
            float outerZ = rows * cellD + (rows - 1) * div + wall * 2f;
            float innerHalfX = outerX * 0.5f - wall;
            float innerHalfZ = outerZ * 0.5f - wall;
            float divGap = div;

            byte clayMat = mold.IsAdobeBatch ? MaterialIdCatalog.CobMudBrick : MaterialIdCatalog.Dirt;

            for (int r = 0; r < rows; r++)
            {
                float z0 = -innerHalfZ + r * (cellD + divGap);
                float z1 = z0 + cellD;
                for (int c = 0; c < cols; c++)
                {
                    float x0 = -innerHalfX + c * (cellW + divGap);
                    float x1 = x0 + cellW;

                    switch (mold.State)
                    {
                        case BrickMoldState.Sanded:
                            // Kalip ic tabaninda ince ayirici kum tabakasi
                            EmitBox(dst, new Vector3(x0, 0.009f, z0), new Vector3(x1, 0.024f, z1), MaterialIdCatalog.Sand);
                            break;

                        case BrickMoldState.ClayFilled:
                        {
                            // Tasmis koyu islak kil hamuru + ustte bombeli tepe
                            EmitBox(dst, new Vector3(x0, 0.010f, z0), new Vector3(x1, 0.088f, z1), clayMat);
                            float insetX = Mathf.Min(0.022f, cellW * 0.18f);
                            float insetZ = Mathf.Min(0.016f, cellD * 0.20f);
                            EmitBox(dst, new Vector3(x0 + insetX, 0.088f, z0 + insetZ), new Vector3(x1 - insetX, 0.108f, z1 - insetZ), clayMat);
                            break;
                        }

                        case BrickMoldState.StruckFlat:
                            // Cerceveyle hemzemin, keskin kenarli siyirilmis yas tugla blogu
                            if (kind == BrickMoldKind.CurvedTileMold)
                            {
                                float midX = 0.5f * (x0 + x1);
                                EmitBox(dst, new Vector3(x0, 0.010f, z0), new Vector3(midX - 0.04f, 0.064f, z1), clayMat);
                                EmitBox(dst, new Vector3(midX - 0.04f, 0.018f, z0), new Vector3(midX + 0.04f, 0.082f, z1), clayMat);
                                EmitBox(dst, new Vector3(midX + 0.04f, 0.010f, z0), new Vector3(x1, 0.064f, z1), clayMat);
                            }
                            else
                            {
                                EmitBox(dst, new Vector3(x0, 0.010f, z0), new Vector3(x1, 0.083f, z1), clayMat);
                            }
                            break;
                    }
                }
            }
        }

        public bool TryStepBrickMoldVisual(
            uint moldId,
            bool sandStep,
            bool fillClayStep,
            bool strikeStep,
            bool demoldStep,
            bool isAdobeMix,
            float temperProgress01,
            Span<DryingBrickSlot> outDemoldedSlots,
            out DemoldResult demoldResult,
            out string feedback)
        {
            bool ok = StationsAndPiles.TryStepBrickMoldOperation(
                moldId, sandStep, fillClayStep, strikeStep, demoldStep,
                isAdobeMix, temperProgress01, outDemoldedSlots, out demoldResult, out feedback);
            if (ok)
            {
                RefreshBrickMoldFillVisual(moldId, _lastSharedVoxelMat);
            }
            return ok;
        }

        public bool TryPlaceBrickDryingRackVisual(
            Vector3 worldPos,
            float yawDeg,
            bool isSheltered,
            Material? sharedVoxelMat,
            out uint rackId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!StationsAndPiles.TryPlaceBrickDryingRack(new SysVec3(worldPos.x, worldPos.y, worldPos.z), yawDeg, isSheltered, out rackId))
            {
                feedback = "⚠️ Sahada aktif Tuğla Kurutma Rafı kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> span = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != rackId) continue;
                if (_dryingRackVisuals[i] != null) UnityEngine.Object.Destroy(_dryingRackVisuals[i]);
                _dryingRackBricksVisuals[i] = null;
                _dryingRackVisualStateHash[i] = 0u;

                GameObject go = new GameObject($"BrickDryingRack_{rackId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));
                Mesh m;
                bool usedGlb = TryLoadRealRevisionGlbMesh("BrickDryingRack", out Mesh? glbMesh, out int tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                }
                else
                {
                    _meshScratch.Clear();
                    EmitBox(_meshScratch, new Vector3(-1.05f, 0f, -0.52f), new Vector3(-0.95f, 2.05f, -0.42f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.95f, 0f, -0.52f), new Vector3( 1.05f, 2.05f, -0.42f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-1.05f, 0f,  0.42f), new Vector3(-0.95f, 2.05f,  0.52f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.95f, 0f,  0.42f), new Vector3( 1.05f, 2.05f,  0.52f), MaterialIdCatalog.OakWood);
                    for (int tier = 0; tier < 3; tier++)
                    {
                        float yTop = 0.491f + tier * 0.46f;
                        EmitBox(_meshScratch, new Vector3(-1.02f, yTop - 0.032f, -0.38f), new Vector3(1.02f, yTop, -0.22f), MaterialIdCatalog.WoodPlank);
                        EmitBox(_meshScratch, new Vector3(-1.02f, yTop - 0.032f,  0.22f), new Vector3(1.02f, yTop,  0.38f), MaterialIdCatalog.WoodPlank);
                    }
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_BrickDryingRack_{rackId}");
                }
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? mat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (mat != null) mr.sharedMaterial = mat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 1.075f, 0f);
                bc.size = new Vector3(2.20f, 2.15f, 1.15f);

                GameObject bricksGo = new GameObject("DryingRackBricks");
                bricksGo.transform.SetParent(go.transform, false);
                bricksGo.AddComponent<MeshFilter>();
                MeshRenderer bricksMr = bricksGo.AddComponent<MeshRenderer>();
                if (mat != null) bricksMr.sharedMaterial = mat;
                bricksGo.SetActive(false);

                _dryingRackVisuals[i] = go;
                _dryingRackBricksVisuals[i] = bricksGo;
                LogRevisionGlbBindOnce(nameof(TryPlaceBrickDryingRackVisual), "BrickDryingRack", usedGlb, tris);
                break;
            }

            feedback = isSheltered
                ? $"🪵 Gölgelikli Tuğla Kurutma Rafı (#{rackId}, 24 yuva) kuruldu — yağmur korumalı!"
                : $"🪵 Açık Hava Tuğla Kurutma Rafı (#{rackId}, 24 yuva) kuruldu — yağmurdan korumak için Branda Sundurma altına alın!";
            return true;
        }

        private uint ComputeDryingRackVisualSignature(uint rackId, int occupiedSlotCount)
        {
            uint h = 2166136261u ^ (uint)occupiedSlotCount;
            if (occupiedSlotCount <= 0)
                return h;

            for (int s = 0; s < SiteStationAndPileRegistry.MaxSlotsPerDryingRack; s++)
            {
                uint code = 0u;
                if (StationsAndPiles.TryPeekDryingRackSlot(rackId, s, out DryingBrickSlot slot))
                {
                    if (slot.IsMelted) code = 1u;
                    else if (slot.IsCracked) code = 5u;                      // Don catlagi kul grisi (#5A544E)
                    else if (slot.Moisture01 > 0.14f) code = 2u;             // Koyu islak kahve (#4A3321)
                    else if (slot.Moisture01 > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01) code = 3u; // Orta kahve (#8F6B46)
                    else code = 4u;                                          // Kuru saman sarisi (#D6B682) <= 0.08f

                    if (slot.IsTile) code |= 8u;
                }
                h = (h ^ code) * 16777619u;
            }
            return h == 0u ? 1u : h;
        }

        private static uint ComputeClampKilnVisualSignature(in ClampKilnRecord kiln)
        {
            uint h = 2166136261u;
            h = (h ^ (uint)kiln.TotalLoadedBricks) * 16777619u;
            h = (h ^ (kiln.MudSealed ? 1u : 0u)) * 16777619u;
            h = (h ^ (kiln.IsLit ? 2u : 0u)) * 16777619u;
            h = (h ^ (kiln.IsFiringComplete ? 4u : 0u)) * 16777619u;
            h = (h ^ (kiln.RemainingToUnload > 0 ? 8u : 0u)) * 16777619u;
            h = (h ^ (kiln.PeakTempC >= 820f ? 16u : 0u)) * 16777619u;
            return h == 0u ? 1u : h;
        }

        /// <summary>
        /// Wave 3B: 4 ahsap raf katinda kuruyan gercek 3B tuglalari cizer.
        /// Nem &gt; 0.08f iken koyu islak kahve (Dirt/AdobeBrickBlock), &lt;= 0.08f olunca acik kuru ten (Sand)!
        /// Durum degismediginde 0 B GC alloc yapar.
        /// </summary>
        public void RefreshDryingRackBricksVisual(uint rackId, Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> span = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != rackId) continue;
                RefreshDryingRackBricksVisualAtSlot(i, in span[i], sharedMat ?? _lastSharedVoxelMat);
                return;
            }
        }

        private void RefreshDryingRackBricksVisualAtSlot(
            int rackSlotIdx,
            in SiteStationAndPileRegistry.BrickDryingRackSiteRecord rec,
            Material? sharedMat)
        {
            GameObject? parentGo = _dryingRackVisuals[rackSlotIdx];
            if (parentGo == null) return;

            uint sig = ComputeDryingRackVisualSignature(rec.Id, rec.OccupiedSlotCount);
            if (_dryingRackBricksVisuals[rackSlotIdx] != null && _dryingRackVisualStateHash[rackSlotIdx] == sig)
                return;

            GameObject? bricksGo = _dryingRackBricksVisuals[rackSlotIdx];
            if (bricksGo == null)
            {
                Transform? existingChild = parentGo.transform.Find("DryingRackBricks");
                if (existingChild != null)
                {
                    bricksGo = existingChild.gameObject;
                }
                else
                {
                    bricksGo = new GameObject("DryingRackBricks");
                    bricksGo.transform.SetParent(parentGo.transform, false);
                    bricksGo.AddComponent<MeshFilter>();
                    bricksGo.AddComponent<MeshRenderer>();
                }
                _dryingRackBricksVisuals[rackSlotIdx] = bricksGo;
            }

            _dryingRackVisualStateHash[rackSlotIdx] = sig;

            if (rec.OccupiedSlotCount <= 0)
            {
                if (bricksGo.activeSelf) bricksGo.SetActive(false);
                return;
            }

            if (!bricksGo.activeSelf) bricksGo.SetActive(true);
            MeshRenderer? mr = bricksGo.GetComponent<MeshRenderer>();
            if (mr != null && sharedMat != null && mr.sharedMaterial != sharedMat)
            {
                mr.sharedMaterial = sharedMat;
            }
            MeshFilter? mf = bricksGo.GetComponent<MeshFilter>();
            if (mf == null) return;

            _meshScratch.Clear();
            for (int s = 0; s < SiteStationAndPileRegistry.MaxSlotsPerDryingRack; s++)
            {
                if (!StationsAndPiles.TryPeekDryingRackSlot(rec.Id, s, out DryingBrickSlot slot)) continue;

                // Alan C.6 (Q-C8): 3x8 = 24 yuva (0.491, 0.951, 1.411 m; ±0.30 m dis cita merkezleri; 0 mm gomulme)
                BrickAndCeramicProcessCore.GetDryingRackSlotLocalPose(s, out float xCenter, out float shelfTopY, out float zCenter);

                byte matId;
                if (slot.IsMelted)
                    matId = MaterialIdCatalog.Clay;
                else if (slot.IsCracked)
                    matId = MaterialIdCatalog.Stone; // #5A544E kul grisi don catlagi
                else if (slot.Moisture01 > 0.14f)
                    matId = MaterialIdCatalog.Dirt;  // #4A3321 koyu islak
                else if (slot.Moisture01 > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01)
                    matId = MaterialIdCatalog.AdobeBrickBlock; // #8F6B46 orta kahve
                else
                    matId = MaterialIdCatalog.Sand;  // #D6B682 kuru saman sarisi

                float halfW = slot.IsTile ? 0.120f : 0.1125f;
                float halfD = slot.IsTile ? 0.080f : 0.055f;
                float height = slot.IsMelted ? 0.025f : (slot.IsTile ? 0.045f : 0.075f);

                EmitBox(
                    _meshScratch,
                    new Vector3(xCenter - halfW, shelfTopY, zCenter - halfD),
                    new Vector3(xCenter + halfW, shelfTopY + height, zCenter + halfD),
                    matId);
            }

            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch,
                $"Mesh_DryingRackBricks_{rec.Id}",
                mf.sharedMesh);
        }

        /// <summary>
        /// Wave 3B: Periyodik 0-GC U4 gorsel guncelleyici (nem 0.08f esigini gecince raf tuglalari acik tene doner, firin pisince kor soner).
        /// </summary>
        public void RefreshAllDirtyU4Visuals(Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            Material? mat = sharedMat ?? _lastSharedVoxelMat;

            if (StationsAndPiles.ActiveDryingRackCount > 0)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
                for (int i = 0; i < racks.Length; i++)
                {
                    if (!racks[i].IsActive || _dryingRackVisuals[i] == null) continue;
                    RefreshDryingRackBricksVisualAtSlot(i, in racks[i], mat);
                }
            }

            if (StationsAndPiles.ActiveClampKilnCount > 0)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
                for (int i = 0; i < kilns.Length; i++)
                {
                    if (!kilns[i].IsActive || _clampKilnVisuals[i] == null) continue;
                    ref readonly ClampKilnRecord k = ref kilns[i].Kiln;
                    uint sig = ComputeClampKilnVisualSignature(in k);
                    if (_clampKilnVisualStateHash[i] == sig) continue;
                    _clampKilnVisualStateHash[i] = sig;
                    BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, k.MudSealed, k.IsLit, k.IsFiringComplete, mat, kilns[i].Id, k.TotalLoadedBricks, k.PeakTempC);
                }
            }
        }

        public bool TryLoadGreenBrickIntoDryingRackVisual(uint rackId, in DryingBrickSlot greenSlot, out int slotLocalIndex)
        {
            bool ok = StationsAndPiles.TryLoadGreenBrickIntoDryingRack(rackId, in greenSlot, out slotLocalIndex);
            if (ok)
            {
                RefreshDryingRackBricksVisual(rackId, _lastSharedVoxelMat);
            }
            return ok;
        }

        /// <summary>
        /// Foto #10 kok-neden duzeltmesi: Egimli arazide firin/palet koselerinin havada kalmamasi icin
        /// taban ayak izinin 4 kosesini + merkezini asagi raycast ile tarayip en dusuk gecerli zemin Y degerine
        /// hafif gomulu (-0.02m) olarak oturtur.
        /// </summary>
        private static Vector3 ComputeGroundedPlacementPos(Vector3 worldPos, float halfX, float halfZ, float maxDropM = 0.55f)
        {
            const float probeUpM = 0.90f;
            float rayLen = probeUpM + maxDropM;
            float minAcceptedY = worldPos.y - maxDropM;
            float maxAcceptedY = worldPos.y + 0.15f;

            float minHitY = float.MaxValue;
            int validHits = 0;

            Span<Vector2> offsets = stackalloc Vector2[5]
            {
                new Vector2(0f, 0f),
                new Vector2(-halfX, -halfZ),
                new Vector2( halfX, -halfZ),
                new Vector2(-halfX,  halfZ),
                new Vector2( halfX,  halfZ)
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 origin = new Vector3(worldPos.x + offsets[i].x, worldPos.y + probeUpM, worldPos.z + offsets[i].y);
                if (UnityEngine.Physics.Raycast(origin, Vector3.down, out RaycastHit hit, rayLen, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.normal.y < 0.35f) continue;
                    if (hit.point.y < minAcceptedY || hit.point.y > maxAcceptedY) continue;
                    if (hit.point.y < minHitY) minHitY = hit.point.y;
                    validHits++;
                }
            }

            if (validHits > 0)
            {
                worldPos.y = minHitY - 0.02f;
            }
            return worldPos;
        }

        public bool TryPlaceEmptyClampKilnVisual(
            Vector3 worldPos,
            Material? sharedVoxelMat,
            out uint kilnId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            worldPos = ComputeGroundedPlacementPos(worldPos, halfX: 0.95f, halfZ: 0.95f);
            if (!StationsAndPiles.TryPlaceEmptyClampKilnAtSite(
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    out kilnId,
                    out feedback))
            {
                return false;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> span = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != kilnId) continue;
                if (_clampKilnVisuals[i] != null) UnityEngine.Object.Destroy(_clampKilnVisuals[i]);

                GameObject go = new GameObject($"ClampKiln_{kilnId}");
                go.transform.position = worldPos;
                BuildClampKilnProceduralMesh(go, mudSealed: false, isLit: false, isComplete: false, sharedVoxelMat ?? _lastSharedVoxelMat, kilnId, loadedBricks: 0);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 0.72f, 0f);
                bc.size = new Vector3(1.92f, 1.56f, 1.92f);
                _clampKilnVisuals[i] = go;
                _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in span[i].Kiln);
                break;
            }
            return true;
        }

        public bool TryAssembleClampKilnVisual(
            Vector3 worldPos,
            ReadOnlySpan<DryingBrickSlot> slots,
            int fuelUnits,
            bool mudSealed,
            Material? sharedVoxelMat,
            out uint kilnId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            worldPos = ComputeGroundedPlacementPos(worldPos, halfX: 0.95f, halfZ: 0.95f);
            if (!StationsAndPiles.TryAssembleClampKilnAtSite(
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    slots,
                    fuelUnits,
                    mudSealed,
                    out kilnId,
                    out feedback))
            {
                return false;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> span = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != kilnId) continue;
                if (_clampKilnVisuals[i] != null) UnityEngine.Object.Destroy(_clampKilnVisuals[i]);

                GameObject go = new GameObject($"ClampKiln_{kilnId}");
                go.transform.position = worldPos;
                BuildClampKilnProceduralMesh(go, mudSealed, isLit: false, isComplete: false, sharedVoxelMat ?? _lastSharedVoxelMat, kilnId, span[i].Kiln.TotalLoadedBricks);
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 0.72f, 0f);
                bc.size = new Vector3(1.92f, 1.56f, 1.92f);
                _clampKilnVisuals[i] = go;
                _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in span[i].Kiln);
                break;
            }
            return true;
        }

        private void BuildClampKilnProceduralMesh(GameObject go, bool mudSealed, bool isLit, bool isComplete, Material? mat, uint kilnId, int loadedBricks = 0, float peakTempC = 20f)
        {
            _meshScratch.Clear();
            // Alan C.9 (Q-C14): Pismemis veya <820C ocakta KIRMIZI pismis tugla/baca YASAKTIR!
            bool allowRedFired = isComplete && peakTempC >= 820f;
            byte outerMat = mudSealed ? MaterialIdCatalog.CobMudBrick : (allowRedFired ? MaterialIdCatalog.FiredClayBrick : MaterialIdCatalog.Sand);
            byte stackMat = allowRedFired ? MaterialIdCatalog.FiredClayBrick : (mudSealed ? MaterialIdCatalog.CobMudBrick : MaterialIdCatalog.Sand);
            byte lintelMat = allowRedFired ? MaterialIdCatalog.FiredClayBrick : (mudSealed ? MaterialIdCatalog.CobMudBrick : MaterialIdCatalog.Stone);
            // Tas temel etegi (-0.34m .. +0.02m)
            EmitBox(_meshScratch, new Vector3(-0.97f, -0.34f, -0.97f), new Vector3(0.97f, 0.02f, 0.97f), MaterialIdCatalog.Stone);
            // Alt yan ayak + arka duvar (onde ACIK kemerli ates agzi!)
            EmitBox(_meshScratch, new Vector3(-0.95f, 0.0f, -0.95f), new Vector3(-0.34f, 0.60f, 0.95f), outerMat);
            EmitBox(_meshScratch, new Vector3( 0.34f, 0.0f, -0.95f), new Vector3( 0.95f, 0.60f, 0.95f), outerMat);
            EmitBox(_meshScratch, new Vector3(-0.34f, 0.0f,  0.10f), new Vector3( 0.34f, 0.60f, 0.95f), outerMat);
            // Ates agzi kemeri / lento (ust kapatma)
            EmitBox(_meshScratch, new Vector3(-0.42f, 0.50f, -0.98f), new Vector3( 0.42f, 0.68f, 0.12f), lintelMat);
            // Ic ates haznesi tabani ve odun izgara (#5C3D24 -> OakWood) veya yanan kor (MagmaBlock)
            byte chamberMat = isLit ? MaterialIdCatalog.MagmaBlock : (allowRedFired ? MaterialIdCatalog.Coal : MaterialIdCatalog.OakWood);
            EmitBox(_meshScratch, new Vector3(-0.30f, 0.02f, -0.82f), new Vector3( 0.30f, isLit ? 0.36f : 0.18f, 0.08f), chamberMat);
            // Orta tugla istifi govdesi (yuklenen tugla miktarina gore 0.60..1.12m orantili dolar)
            float stackTopY = loadedBricks > 0
                ? Mathf.Lerp(0.66f, 1.12f, Mathf.Clamp01(loadedBricks / 64f))
                : 0.60f;
            if (loadedBricks > 0)
            {
                EmitBox(_meshScratch, new Vector3(-0.80f, 0.60f, -0.80f), new Vector3(0.80f, stackTopY, 0.80f), stackMat);
            }
            // 5N1K Hata #2: Kapak ve baca SABIT 1.08m yerine istifin ustune (stackTopY - 0.03m) tam oturur!
            // 0 tugla varken yuzen bos kapak ASLA cizilmez.
            if (loadedBricks > 0 && (mudSealed || isLit || isComplete))
            {
                float capBaseY = Mathf.Max(0.60f, stackTopY - 0.03f);
                float capTopY = capBaseY + 0.34f;
                float chimTopY = capTopY + 0.20f;
                EmitBox(_meshScratch, new Vector3(-0.56f, capBaseY, -0.56f), new Vector3( 0.56f, capTopY, 0.56f), outerMat);
                // Acik baca cercevesi (4 kenar, ortasi delik)
                EmitBox(_meshScratch, new Vector3(-0.32f, capTopY, -0.32f), new Vector3( 0.32f, chimTopY, -0.20f), lintelMat);
                EmitBox(_meshScratch, new Vector3(-0.32f, capTopY,  0.20f), new Vector3( 0.32f, chimTopY,  0.32f), lintelMat);
                EmitBox(_meshScratch, new Vector3(-0.32f, capTopY, -0.20f), new Vector3(-0.20f, chimTopY,  0.20f), lintelMat);
                EmitBox(_meshScratch, new Vector3( 0.20f, capTopY, -0.20f), new Vector3( 0.32f, chimTopY,  0.20f), lintelMat);
                if (isLit)
                {
                    EmitBox(_meshScratch, new Vector3(-0.18f, capTopY, -0.18f), new Vector3(0.18f, capTopY + 0.14f, 0.18f), MaterialIdCatalog.MagmaBlock);
                }
            }
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_ClampKiln_{kilnId}", mf.sharedMesh);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
        }

        public bool TryDismantleAimedU4SiteRigKeyK(
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback)
        {
            feedback = string.Empty;
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id))
                return false;

            if (kind == 1)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
                for (int i = 0; i < molds.Length; i++)
                {
                    if (!molds[i].IsActive || molds[i].Id != id) continue;
                    // Wave 3B (#12): Kalip 1x TimberPlank'a bozulmaz! Fiziksel CarryKind.MoldCrate olarak gercek kalip iade edilir.
                    if (holsterCtrl.IsAnyPhysicalCarryActive)
                    {
                        feedback = "⚠️ Eller dolu — ahşap kalıbı sağlam almak için önce [G] ile elini boşalt!";
                        return true;
                    }
                    BrickMoldKind mk = molds[i].Mold.MoldKind;
                    bool hadClayInside = molds[i].Mold.State == BrickMoldState.ClayFilled || molds[i].Mold.State == BrickMoldState.StruckFlat;
                    Vector3 mp = new Vector3(molds[i].Position.X, molds[i].Position.Y, molds[i].Position.Z);
                    if (_brickMoldVisuals[i] != null) { UnityEngine.Object.Destroy(_brickMoldVisuals[i]); _brickMoldVisuals[i] = null; }
                    _brickMoldFillVisuals[i] = null;
                    if (StationsAndPiles.TryRemoveBrickMold(id, out _))
                    {
                        holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                            CarryKind.MoldCrate,
                            itemKindId: 0,
                            count: 1,
                            unitMassKg: 4.0f,
                            subId: (ushort)mk,
                            moisture01: 0f,
                            compositeOrEntityId: id,
                            emitLog: false);
                        holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                        if (hadClayInside)
                        {
                            // Alan C.3 (Q-C3): Kalip sokumunde icindeki kilin SubId'si (1=yogrulmus, 0=ham) korunur!
                            miningCtrl.SpawnPhysicalWorldItem(mp + Vector3.up * 0.25f, InventoryItemKind.ClayLump, molds[i].LoadedClaySubId, 1, default, _lastSharedVoxelMat);
                        }
                        feedback = hadClayInside
                            ? $"♻️ Ahşap Kalıp ({mk} #{id}) sağlam olarak iki eline alındı + içindeki 1× Kil zemine bırakıldı!"
                            : $"♻️ Ahşap Kalıp ({mk} #{id}) sağlam olarak iki eline alındı — istediğin yere tekrar kurabilirsin!";
                        return true;
                    }
                }
            }
            else if (kind == 2)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
                for (int i = 0; i < racks.Length; i++)
                {
                    if (!racks[i].IsActive || racks[i].Id != id) continue;
                    if (racks[i].OccupiedSlotCount > 0)
                    {
                        feedback = $"⚠️ Kurutma Rafı dolu ({racks[i].OccupiedSlotCount} tuğla var) — sökmeden önce [E] ile tuğlaları alın!";
                        return true;
                    }
                    Vector3 rp = new Vector3(racks[i].Position.X, racks[i].Position.Y, racks[i].Position.Z);
                    if (_dryingRackVisuals[i] != null) { UnityEngine.Object.Destroy(_dryingRackVisuals[i]); _dryingRackVisuals[i] = null; }
                    _dryingRackBricksVisuals[i] = null;
                    _dryingRackVisualStateHash[i] = 0u;
                    if (StationsAndPiles.TryRemoveBrickDryingRack(id))
                    {
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.WoodenStake, 0, 2, rp + Vector3.up * 0.25f, default, out _);
                        feedback = $"♻️ Boş Tuğla Kurutma Rafı (#{id}) söküldü (+2× Ahşap Kazık iade)!";
                        return true;
                    }
                }
            }
            else if (kind == 3)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
                for (int i = 0; i < kilns.Length; i++)
                {
                    if (!kilns[i].IsActive || kilns[i].Id != id) continue;
                    ref readonly ClampKilnRecord k = ref kilns[i].Kiln;
                    // Alan C.15 (Q-C12): Kesin [K] kontrol sirasi: (1) pismis kalan -> (2) pismemis yuklu -> (3) yanma/sicaklik >= 65C
                    if (k.RemainingToUnload > 0)
                    {
                        feedback = $"⚠️ Fırında {k.RemainingToUnload} pişmiş tuğla var — sökmeden önce boşaltın!";
                        return true;
                    }
                    if (!k.IsFiringComplete && k.TotalLoadedBricks > 0)
                    {
                        feedback = $"⚠️ Fırında {k.TotalLoadedBricks} pişmemiş tuğla var — [Shift+E] ile geri alın, sonra [K] sökün!";
                        return true;
                    }
                    if (k.IsLit || k.CurrentTempC >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC || k.CoolDownTempC >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC)
                    {
                        feedback = $"🔥 Fırın çok sıcak ({k.CurrentTempC:0}°C ≥ 65°C)! Soğumasını bekleyin!";
                        return true;
                    }
                    int refundFuel = !k.IsFiringComplete ? k.FuelUnitsLoaded : 0;
                    Vector3 kp = new Vector3(kilns[i].Position.X, kilns[i].Position.Y, kilns[i].Position.Z);
                    if (_clampKilnVisuals[i] != null) { UnityEngine.Object.Destroy(_clampKilnVisuals[i]); _clampKilnVisuals[i] = null; }
                    _clampKilnVisualStateHash[i] = 0u;
                    if (StationsAndPiles.TryRemoveClampKiln(id))
                    {
                        if (refundFuel > 0)
                        {
                            DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.SplitFirewood, 0, refundFuel, kp + Vector3.up * 0.30f, default, out _);
                        }
                        feedback = refundFuel > 0
                            ? $"♻️ Sahra Tuğla Ocağı (#{id}) söküldü (+{refundFuel}× Odun yakıt iade)!"
                            : $"♻️ Sahra Tuğla Ocağı (#{id}) söküldü!";
                        return true;
                    }
                }
            }
            return false;
        }

        public bool TryIgniteClampKilnVisual(uint kilnId)
            => StationsAndPiles.TryIgniteClampKilnAtSite(kilnId);

        public bool TryUnloadClampKilnVisual(
            uint kilnId,
            int requestedCount,
            bool usingIronTongs,
            out KilnUnloadAttemptResult result,
            out int woodAshCollected,
            out string feedback)
            => StationsAndPiles.TryUnloadClampKilnAtSite(kilnId, requestedCount, usingIronTongs, out result, out woodAshCollected, out feedback);

        public bool TryCreatePalletSledVisual(
            Vector3 worldPos,
            float yawDeg,
            Material? sharedVoxelMat,
            out uint sledId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!StationsAndPiles.TryCreatePalletSled(new SysVec3(worldPos.x, worldPos.y, worldPos.z), yawDeg, out sledId))
            {
                feedback = "⚠️ Sahada aktif Palet Kızağı kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> span = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != sledId) continue;
                if (_palletSledVisuals[i] != null) UnityEngine.Object.Destroy(_palletSledVisuals[i]);

                GameObject go = new GameObject($"PalletSled_{sledId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));
                Mesh m;
                bool usedGlb = TryLoadRealRevisionGlbMesh("PalletSled", out Mesh? glbMesh, out int tris);
                if (usedGlb && glbMesh != null)
                {
                    m = glbMesh;
                }
                else
                {
                    _meshScratch.Clear();
                    EmitBox(_meshScratch, new Vector3(-0.62f, 0f, -0.92f), new Vector3(-0.50f, 0.14f, 0.92f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.50f, 0f, -0.92f), new Vector3( 0.62f, 0.14f, 0.92f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.64f, 0.12f, -0.70f), new Vector3(0.64f, 0.18f, 0.70f), MaterialIdCatalog.WoodPlank);
                    tris = _meshScratch.Count;
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_PalletSled_{sledId}");
                }
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? mat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (mat != null) mr.sharedMaterial = mat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.center = new Vector3(0f, 0.16f, 0f);
                bc.size = new Vector3(1.32f, 0.32f, 1.90f);
                _palletSledVisuals[i] = go;
                LogRevisionGlbBindOnce(nameof(TryCreatePalletSledVisual), "PalletSled", usedGlb, tris);
                break;
            }

            feedback = $"🛷 Palet Kızağı (#{sledId}) kuruldu — dolu paleti yükleyip çekebilirsiniz (≤14° eğim)!";
            return true;
        }

        // =====================================================================
        // WP-3: U4 KALIP / KURUTMA RAFI / CLAMP KILN / PALET KIZAGI — KATI OBB + [E] ETKILESIM + HUD
        // =====================================================================

        public void AppendSiteRigSolidObbs(OrientedBox3D[] destObbs, byte[] destMats, ref int count)
        {
            if (destObbs == null || destMats == null || count >= destObbs.Length) return;

            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < racks.Length && count < destObbs.Length; i++)
            {
                if (!racks[i].IsActive) continue;
                var p = racks[i].Position;
                Quaternion q = Quaternion.Euler(0f, racks[i].YawDegrees, 0f);
                destObbs[count] = OrientedBox3D.FromPositionRotationSize(
                    new SysVec3(p.X, p.Y + 1.05f, p.Z),
                    new System.Numerics.Quaternion(q.x, q.y, q.z, q.w),
                    new SysVec3(2.12f, 2.10f, 1.08f));
                destMats[count] = MaterialIdCatalog.OakWood;
                count++;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < kilns.Length && count < destObbs.Length; i++)
            {
                if (!kilns[i].IsActive) continue;
                var p = kilns[i].Position;
                destObbs[count] = OrientedBox3D.FromPositionRotationSize(
                    new SysVec3(p.X, p.Y + 0.72f, p.Z),
                    System.Numerics.Quaternion.Identity,
                    new SysVec3(1.90f, 1.44f, 1.90f));
                destMats[count] = MaterialIdCatalog.FiredClayBrick;
                count++;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < sleds.Length && count < destObbs.Length; i++)
            {
                if (!sleds[i].IsActive) continue;
                var p = sleds[i].Position;
                Quaternion q = Quaternion.Euler(0f, sleds[i].YawDegrees, 0f);
                destObbs[count] = OrientedBox3D.FromPositionRotationSize(
                    new SysVec3(p.X, p.Y + 0.16f, p.Z),
                    new System.Numerics.Quaternion(q.x, q.y, q.z, q.w),
                    new SysVec3(1.32f, 0.32f, 1.90f));
                destMats[count] = MaterialIdCatalog.OakWood;
                count++;
            }

            ReadOnlySpan<ArchitecturalStationRecord> stations = StationsAndPiles.StationsSpan;
            for (int i = 0; i < stations.Length && count < destObbs.Length; i++)
            {
                if (!stations[i].IsActive) continue;
                var p = stations[i].Position;
                Quaternion q = Quaternion.Euler(0f, stations[i].YawDegrees, 0f);
                destObbs[count] = OrientedBox3D.FromPositionRotationSize(
                    new SysVec3(p.X, p.Y + 0.45f, p.Z),
                    new System.Numerics.Quaternion(q.x, q.y, q.z, q.w),
                    new SysVec3(1.68f, 0.90f, 1.12f));
                destMats[count] = MaterialIdCatalog.Stone;
                count++;
            }
        }

        private static void ResolveBrickMoldObb(in SiteStationAndPileRegistry.BrickMoldSiteRecord rec, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            bool isMultiCavity = rec.Mold.MoldKind == BrickMoldKind.BrickMold4 || rec.Mold.MoldKind == BrickMoldKind.BrickMold6;
            center = new Vector3(rec.Position.X, rec.Position.Y + 0.055f, rec.Position.Z);
            rot = Quaternion.identity;
            halfExtents = isMultiCavity ? new Vector3(0.36f, 0.065f, 0.16f) : new Vector3(0.21f, 0.065f, 0.10f);
        }

        private static void ResolveDryingRackObb(in SiteStationAndPileRegistry.BrickDryingRackSiteRecord rec, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(rec.Position.X, rec.Position.Y + 1.075f, rec.Position.Z);
            rot = Quaternion.Euler(0f, rec.YawDegrees, 0f);
            halfExtents = new Vector3(1.10f, 1.075f, 0.575f);
        }

        private static void ResolveClampKilnObb(in SiteStationAndPileRegistry.ClampKilnSiteRecord rec, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(rec.Position.X, rec.Position.Y + 0.78f, rec.Position.Z);
            rot = Quaternion.identity;
            halfExtents = new Vector3(0.96f, 0.78f, 0.96f);
        }

        private static void ResolvePalletSledObb(in SiteStationAndPileRegistry.PalletSledSiteRecord rec, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(rec.Position.X, rec.Position.Y + 0.16f, rec.Position.Z);
            rot = Quaternion.Euler(0f, rec.YawDegrees, 0f);
            halfExtents = new Vector3(0.66f, 0.16f, 0.95f);
        }

        private static void ResolveSiteStationObb(in ArchitecturalStationRecord st, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(st.Position.X, st.Position.Y + 0.45f, st.Position.Z);
            rot = Quaternion.Euler(0f, st.YawDegrees, 0f);
            halfExtents = new Vector3(0.84f, 0.45f, 0.56f);
        }

        private static void ResolveSiteRigObb(SiteRigInstance rig, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            Quaternion baseRot = Quaternion.Euler(0f, rig.YawDeg, 0f);
            switch (rig.Kind)
            {
                case TimberSiteRigKind.GinPoleHoist:
                {
                    float topH = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                    center = rig.Position + Vector3.up * (topH * 0.5f);
                    rot = baseRot;
                    halfExtents = new Vector3(0.68f, topH * 0.5f, 0.68f);
                    break;
                }
                case TimberSiteRigKind.WoodScaffolding:
                {
                    float h = ScaffoldPlatformHeightM + 0.95f;
                    center = rig.Position + Vector3.up * (h * 0.5f);
                    rot = baseRot;
                    halfExtents = new Vector3(1.15f, h * 0.5f, 1.15f);
                    break;
                }
                case TimberSiteRigKind.SimpleWoodenLadder:
                {
                    rot = baseRot * Quaternion.Euler(SimpleLadderLeanDeg, 0f, 0f);
                    center = rig.Position + baseRot * new Vector3(0f, SimpleLadderHeightM * 0.5f, 0.35f);
                    halfExtents = new Vector3(0.45f, SimpleLadderHeightM * 0.5f, 0.18f);
                    break;
                }
                default: // ParbuckleRamp2To1
                {
                    rot = baseRot;
                    center = rig.Position + baseRot * new Vector3(0f, 1.70f, -0.30f);
                    halfExtents = new Vector3(1.10f, 1.75f, 2.35f);
                    break;
                }
            }
        }

        private static void ResolveTarpaulinShedObb(in SiteTarpaulinShedRecord shed, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(shed.Position.X, shed.Position.Y + 1.15f, shed.Position.Z);
            rot = Quaternion.Euler(0f, shed.YawDegrees, 0f);
            halfExtents = new Vector3(1.38f, 1.15f, 1.08f);
        }

        private static void ResolveSiteBrazierObb(in SiteBrazierRecord brazier, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(brazier.Position.X, brazier.Position.Y + 0.48f, brazier.Position.Z);
            rot = Quaternion.identity;
            halfExtents = new Vector3(0.43f, 0.48f, 0.43f);
        }

        private static void ResolveSitePileObb(in SiteMaterialPileRecord pile, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            rot = Quaternion.identity;
            switch (pile.Kind)
            {
                case SiteMaterialPileKind.MortarTrough:
                case SiteMaterialPileKind.ConcreteMixingTrough:
                    center = new Vector3(pile.Position.X, pile.Position.Y + 0.36f, pile.Position.Z);
                    halfExtents = new Vector3(0.86f, 0.36f, 0.52f);
                    break;
                case SiteMaterialPileKind.SteelAndRebarRack:
                    center = new Vector3(pile.Position.X, pile.Position.Y + 0.45f, pile.Position.Z);
                    halfExtents = new Vector3(0.84f, 0.45f, 0.70f);
                    break;
                case SiteMaterialPileKind.SpoilPile:
                    center = new Vector3(pile.Position.X, pile.Position.Y + 0.35f, pile.Position.Z);
                    halfExtents = new Vector3(0.84f, 0.35f, 0.84f);
                    break;
                default:
                {
                    float h = pile.CurrentCount > 0
                        ? Mathf.Clamp(0.18f + (pile.CurrentCount / (float)Mathf.Max(1, pile.MaxCapacity)) * 0.72f, 0.22f, 0.90f)
                        : 0.16f;
                    center = new Vector3(pile.Position.X, pile.Position.Y + h * 0.5f, pile.Position.Z);
                    halfExtents = new Vector3(0.84f, h * 0.5f, 0.80f);
                    break;
                }
            }
        }

        public void SubmitU4ObbCandidates(SingleCrosshairRaycaster raycaster, float maxDist = 4.2f)
        {
            if (raycaster == null) return;

            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < molds.Length; i++)
            {
                if (!molds[i].IsActive) continue;
                ResolveBrickMoldObb(in molds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.U4BrickMold, (int)molds[i].Id, i, c, r, h, maxDist));
            }

            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < racks.Length; i++)
            {
                if (!racks[i].IsActive) continue;
                ResolveDryingRackObb(in racks[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.U4BrickDryingRack, (int)racks[i].Id, i, c, r, h, maxDist));
            }

            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < kilns.Length; i++)
            {
                if (!kilns[i].IsActive) continue;
                ResolveClampKilnObb(in kilns[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.U4ClampKiln, (int)kilns[i].Id, i, c, r, h, maxDist));
            }

            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < sleds.Length; i++)
            {
                if (!sleds[i].IsActive) continue;
                ResolvePalletSledObb(in sleds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.U4PalletSled, (int)sleds[i].Id, i, c, r, h, maxDist));
            }
        }

        public void SubmitSiteRigAndStationObbCandidates(SingleCrosshairRaycaster raycaster, float maxDist = 3.8f)
        {
            if (raycaster == null) return;

            for (int i = 0; i < _rigs.Count; i++)
            {
                ResolveSiteRigObb(_rigs[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.SiteRigOrCrane, i, -1, c, r, h, maxDist));
            }

            ReadOnlySpan<ArchitecturalStationRecord> stations = StationsAndPiles.StationsSpan;
            for (int i = 0; i < stations.Length; i++)
            {
                if (!stations[i].IsActive) continue;
                ResolveSiteStationObb(in stations[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.SiteStation, (int)stations[i].Id, i, c, r, h, maxDist));
            }

            ReadOnlySpan<SiteTarpaulinShedRecord> sheds = StationsAndPiles.TarpaulinShedsSpan;
            for (int i = 0; i < sheds.Length; i++)
            {
                if (!sheds[i].IsActive) continue;
                ResolveTarpaulinShedObb(in sheds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.SiteTarpaulinOrBrazier, (int)sheds[i].Id, 0, c, r, h, maxDist));
            }

            ReadOnlySpan<SiteBrazierRecord> braziers = StationsAndPiles.SiteBraziersSpan;
            for (int i = 0; i < braziers.Length; i++)
            {
                if (!braziers[i].IsActive) continue;
                ResolveSiteBrazierObb(in braziers[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.SiteTarpaulinOrBrazier, (int)braziers[i].Id, 1, c, r, h, maxDist));
            }
        }

        public void SubmitSitePileObbCandidates(SingleCrosshairRaycaster raycaster, float maxDist = 3.8f)
        {
            if (raycaster == null) return;

            ReadOnlySpan<SiteMaterialPileRecord> piles = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < piles.Length; i++)
            {
                if (!piles[i].IsActive) continue;
                ResolveSitePileObb(in piles[i], out Vector3 c, out Quaternion r, out Vector3 h);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(CrosshairTargetKind.SitePileOrPallet, (int)piles[i].Id, i, c, r, h, maxDist));
            }
        }

        /// <summary>
        /// Merkezi '+' nisangahi dogrudan aktif bir ClampKiln uzerinde mi? (BrickHod [E]/[Shift+E] oncelik kontrolu icin.)
        /// </summary>
        public bool HasAimedClampKiln(UnityEngine.Camera? cam, float maxDist = 4.2f)
            => TryFindBestAimedU4Entity(Vector3.zero, cam, maxDist, out int kind, out _) && kind == 3;

        private bool TryFindBestAimedU4Entity(
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            float maxDist,
            out int entityKind, // 1=Mold, 2=DryingRack, 3=ClampKiln, 4=PalletSled
            out uint entityId)
        {
            entityKind = 0;
            entityId = 0u;
            // DEC-01: Sifir koni (dot >= 0.82/0.86)! Yalnizca merkezi '+' 3B OBB slab kesisimi + duvar/arazi okluzyonu.
            if (cam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            int bestKind = 0;
            uint bestId = 0u;

            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < molds.Length; i++)
            {
                if (!molds[i].IsActive) continue;
                ResolveBrickMoldObb(in molds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestKind = 1;
                    bestId = molds[i].Id;
                }
            }

            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < racks.Length; i++)
            {
                if (!racks[i].IsActive) continue;
                ResolveDryingRackObb(in racks[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestKind = 2;
                    bestId = racks[i].Id;
                }
            }

            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < kilns.Length; i++)
            {
                if (!kilns[i].IsActive) continue;
                ResolveClampKilnObb(in kilns[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestKind = 3;
                    bestId = kilns[i].Id;
                }
            }

            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < sleds.Length; i++)
            {
                if (!sleds[i].IsActive) continue;
                ResolvePalletSledObb(in sleds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestKind = 4;
                    bestId = sleds[i].Id;
                }
            }

            entityKind = bestKind;
            entityId = bestId;
            return bestKind != 0;
        }

        /// <summary>
        /// 5N1K Hata #3 &amp; #6: Kalip disina tasan yas tuglalari duvar/istasyon icine girmeden
        /// tekil (count=1, SubId=1, FlagUnfiredClay, StageByte=56) olarak spawnlar.
        /// </summary>
        private static void SpawnOverflowGreenBricksOutsideMold(
            Vector3 moldPos,
            Vector3 playerPos,
            int count,
            InventoryItemKind greenKind,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedMat)
        {
            Vector3 toPlayer = playerPos - moldPos;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 1e-4f) toPlayer = Vector3.forward;
            toPlayer.Normalize();
            Vector3 side = new Vector3(-toPlayer.z, 0f, toPlayer.x);

            PhysicalItemShapeDna wetDna = new PhysicalItemShapeDna
            {
                Flags = PhysicalItemShapeDna.FlagUnfiredClay,
                StageByte = (byte)Mathf.Clamp(Mathf.RoundToInt(BrickAndCeramicProcessCore.InitialGreenMoisture01 * 255f), 20, 255)
            };

            for (int u = 0; u < count; u++)
            {
                float lat = (u - (count - 1) * 0.5f) * 0.26f;
                Vector3 candPos = moldPos + toPlayer * 0.58f + side * lat + Vector3.up * 0.08f;
                bool blocked = UnityEngine.Physics.CheckBox(candPos + Vector3.up * 0.04f, new Vector3(0.11f, 0.04f, 0.06f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (blocked)
                {
                    candPos = moldPos + toPlayer * 0.42f + Vector3.up * 0.12f;
                    blocked = UnityEngine.Physics.CheckBox(candPos + Vector3.up * 0.04f, new Vector3(0.11f, 0.04f, 0.06f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    if (blocked)
                    {
                        candPos = playerPos + Vector3.up * 0.15f + side * (lat * 0.5f);
                    }
                }
                miningCtrl.SpawnPhysicalWorldItem(candPos, greenKind, subId: 1, count: 1, wetDna, sharedMat);
            }
        }

        public bool TryPopulateAimedU4SiteRigBadges(
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            Stage1HolsterAndBackpackController holsterCtrl,
            WorldInteractionPromptBuilder builder)
        {
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id))
                return false;

            if (kind == 1)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
                for (int i = 0; i < molds.Length; i++)
                {
                    if (!molds[i].IsActive || molds[i].Id != id) continue;
                    string recipe = molds[i].Mold.IsAdobeBatch ? "Kerpic" : "Kil";
                    if (_activeMoldHoldId == id)
                    {
                        float prog = Mathf.Clamp01(_activeMoldHoldTimerSec / MathF.Max(0.01f, _activeMoldHoldReqSec));
                        string stage = _activeMoldHoldTimerSec < 0.60f ? "Kumla" : (_activeMoldHoldTimerSec < 1.45f ? "Kil Bas" : (_activeMoldHoldTimerSec < 2.05f ? "Siyir" : "Cikar"));
                        builder.SetActiveHold(prog, $"Kaliplaniyor ({stage}) %{prog * 100f:0}", InteractionActionGlyph.MoldBrick);
                        return true;
                    }
                    int cost = BrickAndCeramicProcessCore.ComputeMoldMaterialCost(molds[i].Mold.MoldKind);
                    builder.SetHeaderTitle($"Ahsap Kalip ({molds[i].Mold.MoldKind} #{id} - {recipe})");
                    if (holsterCtrl.IsAnyPhysicalCarryActive)
                    {
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", "DOLU", 1, isBlocked: true);
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.CycleMode, "[R]", "Tarif", 3);
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[K]", "DOLU", 1, isBlocked: true);
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[X]", "Birak", 4);
                    }
                    else
                    {
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.MoldBrick, "[E 2.5s]", $"Kalipla ({cost}x)", 2, isHoldAction: true);
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.CycleMode, "[R]", "Tarif", 3);
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Al", 4);
                    }
                    return true;
                }
            }
            else if (kind == 2)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
                for (int i = 0; i < racks.Length; i++)
                {
                    if (!racks[i].IsActive || racks[i].Id != id) continue;
                    int total = racks[i].OccupiedSlotCount;
                    int dryCnt = 0;
                    for (int s = 0; s < SiteStationAndPileRegistry.MaxSlotsPerDryingRack; s++)
                    {
                        if (StationsAndPiles.TryPeekDryingRackSlot(id, s, out DryingBrickSlot slot) &&
                            slot.Moisture01 <= BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01)
                            dryCnt++;
                    }
                    builder.SetHeaderTitle($"Kurutma Rafi #{id} ({total}/24 | Kuru:{dryCnt})");
                    if (holsterCtrl.PhysicalCarry.IsCarrying && holsterCtrl.PhysicalCarry.Kind == CarryKind.GreenBrickStack)
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[E]", "Diz", 2);
                    else if (dryCnt > 0)
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PickupHand, "[E]", "Kuru Al", 2);
                    else
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.WaterDrop, "[E]", "Kuruyor", 3);
                    builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Sok", 4);
                    return true;
                }
            }
            else if (kind == 3)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
                for (int i = 0; i < kilns.Length; i++)
                {
                    if (!kilns[i].IsActive || kilns[i].Id != id) continue;
                    ref readonly ClampKilnRecord k = ref kilns[i].Kiln;
                    builder.SetHeaderTitle($"Sahra Ocagi #{id} ({k.TotalLoadedBricks}/64 | Yakit:{k.FuelUnitsLoaded})");
                    if (k.IsFiringComplete)
                    {
                        if (k.RemainingToUnload <= 0)
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Sok", 4);
                        else if (k.CoolDownTempC > BrickAndCeramicProcessCore.HotKilnBurnTempThresholdC)
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PickupHand, "[Shift+E]", "Masa Al", 2);
                        else
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PickupHand, "[E]", "Tugla Al", 2);
                    }
                    else if (k.IsLit)
                    {
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", $"Yaniyor {k.CurrentTempC:0}C", 1, isBlocked: true);
                    }
                    else if (k.TotalLoadedBricks <= 0)
                    {
                        if (holsterCtrl.PhysicalCarry.IsCarrying && holsterCtrl.PhysicalCarry.Kind == CarryKind.GreenBrickStack)
                        {
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", "ISLAK >%8", 1, isBlocked: true);
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[Shift+E]", "Zorla Islak", 3);
                        }
                        else
                        {
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[E]", "Tugla/Yakit", 2);
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", "Tugla Yok", 1, isBlocked: true);
                        }
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Sok", 4);
                    }
                    else
                    {
                        bool carryingWet = holsterCtrl.PhysicalCarry.IsCarrying && holsterCtrl.PhysicalCarry.Kind == CarryKind.GreenBrickStack;
                        if (carryingWet)
                        {
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.BlockedStop, "[E]", "ISLAK >%8", 1, isBlocked: true);
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PlaceDown, "[Shift+E]", "Zorla Islak", 3);
                        }
                        else if (k.MudSealed)
                        {
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.IgniteFire, "[E]", "Atesle 950C", 2);
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[Shift+E]", "Siva Ac", 3);
                        }
                        else
                        {
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.IgniteFire, "[E]", "Yukle/Yak", 2);
                            builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.PickupHand, "[Shift+E]", "Geri Al", 3);
                        }
                        builder.SubmitSimple(InteractionPromptCategory.Station, InteractionActionGlyph.DismantleRecycle, "[K]", "Sok", 4);
                    }
                    return true;
                }
            }
            else if (kind == 4)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
                for (int i = 0; i < sleds.Length; i++)
                {
                    if (!sleds[i].IsActive || sleds[i].Id != id) continue;
                    builder.SetHeaderTitle($"Palet Kizagi #{id}");
                    builder.SubmitSimple(InteractionPromptCategory.VehicleMachine, InteractionActionGlyph.DriveWheel, "[E]",
                        sleds[i].LoadedPileId != 0u ? "Indir" : "Yukle", 2);
                    return true;
                }
            }
            return false;
        }

        public bool TryGetAimedU4SiteRigPrompt(Vector3 playerPos, UnityEngine.Camera? cam, out string promptText)
        {
            promptText = string.Empty;
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id))
                return false;

            if (kind == 1)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
                for (int i = 0; i < molds.Length; i++)
                {
                    if (!molds[i].IsActive || molds[i].Id != id) continue;
                    int cost = BrickAndCeramicProcessCore.ComputeMoldMaterialCost(molds[i].Mold.MoldKind);
                    string recipe = molds[i].Mold.IsAdobeBatch ? "Kerpiç (#D6B682)" : "Kil (#B84A32)";
                    string fiber = molds[i].Mold.IsAdobeBatch ? $" + {cost}× Lif" : string.Empty;
                    if (_activeMoldHoldId == id)
                    {
                        float prog = Mathf.Clamp01(_activeMoldHoldTimerSec / MathF.Max(0.01f, _activeMoldHoldReqSec));
                        int filled = Mathf.Clamp(Mathf.RoundToInt(prog * 10f), 0, 10);
                        string bar = new string('█', filled) + new string('░', 10 - filled);
                        string stage = _activeMoldHoldTimerSec < 0.60f ? "Kumla" : (_activeMoldHoldTimerSec < 1.45f ? "Kil Bas" : (_activeMoldHoldTimerSec < 2.05f ? "Sıyır" : "Çıkar"));
                        promptText = $"🧱 Kalıplanıyor ({stage})... %{prog * 100f:0} [{bar}]\nBırakma — [E] basılı tut (bırakırsan malzeme harcanmaz)";
                    }
                    else if (_lastMoldRejectId == id && Time.unscaledTime < _lastMoldRejectUntilTime && !string.IsNullOrEmpty(_lastMoldRejectText))
                    {
                        promptText = $"🧱 Ahşap Kalıp ({molds[i].Mold.MoldKind} #{id} · Tarif: {recipe})\n{_lastMoldRejectText}";
                    }
                    else
                    {
                        promptText = $"🧱 Ahşap Kalıp ({molds[i].Mold.MoldKind} #{id} · Tarif: {recipe})\n[E] 2.5s Basılı Tut ({cost}× Kil + {cost}× Kum{fiber}, otomatik kumlama) | [R] Tarif | [K] Kalıbı Al";
                    }
                    return true;
                }
            }
            else if (kind == 2)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
                for (int i = 0; i < racks.Length; i++)
                {
                    if (!racks[i].IsActive || racks[i].Id != id) continue;
                    string sh = racks[i].IsSheltered ? "Korumalı" : "Açık Hava";
                    int dryCnt = 0, wetCnt = 0;
                    float avgMoist = 0f;
                    int total = racks[i].OccupiedSlotCount;
                    if (total > 0)
                    {
                        for (int s = 0; s < SiteStationAndPileRegistry.MaxSlotsPerDryingRack; s++)
                        {
                            if (!StationsAndPiles.TryPeekDryingRackSlot(id, s, out DryingBrickSlot slot)) continue;
                            avgMoist += slot.Moisture01;
                            if (slot.Moisture01 <= BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01) dryCnt++; else wetCnt++;
                        }
                        avgMoist /= Math.Max(1, dryCnt + wetCnt);
                    }
                    promptText = $"🪵 Kurutma Rafı (#{id} · {sh} · {total}/24 | Kuru:{dryCnt} Islak:{wetCnt} Ort.Nem:%{avgMoist * 100f:0})\n[E] Eldeki Yaş Tuğlayı Diz / Kuru Tuğla Al (≤%8) | [K] Sök";
                    return true;
                }
            }
            else if (kind == 3)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
                for (int i = 0; i < kilns.Length; i++)
                {
                    if (!kilns[i].IsActive || kilns[i].Id != id) continue;
                    ref readonly ClampKilnRecord k = ref kilns[i].Kiln;
                    int reqFuel = BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(
                        Math.Max(BrickAndCeramicProcessCore.MinClampKilnBricks, k.TotalLoadedBricks),
                        k.IsPermanentMasonryKiln);
                    string durum;
                    string action;
                    if (k.IsFiringComplete)
                    {
                        durum = k.RemainingToUnload > 0 ? $"Pişti ({k.CurrentTempC:0}°C · Kalan:{k.RemainingToUnload})" : "Pişti (Boş)";
                        if (k.RemainingToUnload <= 0)
                            action = "[K] Boş Ocağı Sök";
                        else if (k.CoolDownTempC > BrickAndCeramicProcessCore.HotKilnBurnTempThresholdC)
                            action = $"[Shift+E] Demir Maşa ile Al ({k.CoolDownTempC:0}°C — Sıcak!)";
                        else if (k.CoolDownTempC >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC)
                            action = $"[Shift+E] Maşa ile Al / <65°C Bekle ({k.CoolDownTempC:0}°C)";
                        else
                            action = "[E] Pişmiş Tuğlaları İki Ele Al";
                    }
                    else if (k.IsLit)
                    {
                        float remSec = MathF.Max(0f, BrickAndCeramicProcessCore.ClampKilnFiringDurationSec * (1f - Math.Clamp(k.FiringProgress01, 0f, 1f)));
                        int remMin = (int)(remSec / 60f);
                        int remS = (int)(remSec % 60f);
                        durum = $"Yanıyor ({k.CurrentTempC:0}°C · %{k.FiringProgress01 * 100f:0} · Kalan {remMin} dk {remS} sn)";
                        action = "Pişirme sürüyor — tamamlanmasını bekleyin";
                    }
                    else if (k.TotalLoadedBricks <= 0)
                    {
                        durum = k.MudSealed ? "Boş (Sıvalı)" : "Boş";
                        action = k.MudSealed
                            ? "[Shift+E] Sıvayı Aç | [K] Sök"
                            : "[E] Tuğla/Yakıt Ekle | [K] Sök";
                    }
                    else if (k.TotalLoadedBricks >= BrickAndCeramicProcessCore.MinClampKilnBricks && k.FuelUnitsLoaded >= reqFuel)
                    {
                        bool isFull = k.TotalLoadedBricks >= BrickAndCeramicProcessCore.MaxClampKilnBricks;
                        string fullTag = isFull ? "Dolu · " : string.Empty;
                        durum = k.MudSealed ? $"Hazır ({fullTag}Sıvalı)" : $"Hazır ({fullTag}Sıvasız)";
                        action = k.MudSealed
                            ? "[E] Ateşle (950°C) | [Shift+E] Sıvayı Aç → tekrar [Shift+E] Geri Al | [K] Sök"
                            : (isFull
                                ? "[E] Ateşle / Çamur Sıva | [Shift+E] Pişmemiş Tuğla Geri Al | [K] Sök"
                                : $"[E] Ateşle (≤720°C) / Tuğla Ekle · Kil ile Sıva | [Shift+E] Geri Al ({k.TotalLoadedBricks}/64)");
                    }
                    else
                    {
                        bool isFull = k.TotalLoadedBricks >= BrickAndCeramicProcessCore.MaxClampKilnBricks;
                        string baseStatus = k.TotalLoadedBricks < BrickAndCeramicProcessCore.MinClampKilnBricks ? "Eksik Tuğla" : "Yakıt Gerekli";
                        durum = k.MudSealed
                            ? $"{baseStatus} ({(isFull ? "Dolu · " : string.Empty)}Sıvalı)"
                            : (isFull ? $"{baseStatus} (Dolu)" : baseStatus);
                        if (k.MudSealed)
                        {
                            action = $"[Shift+E] Sıvayı Aç → tekrar [Shift+E] Geri Al ({k.TotalLoadedBricks}/64) | [E] Yakıt";
                        }
                        else
                        {
                            action = $"[E] Tuğla/Yakıt/Sıva ({k.TotalLoadedBricks}/64) | [Shift+E] Geri Al / Zorla Islak";
                        }
                    }
                    string wetTag = k.HasWetBrickSteamWarning && !k.IsFiringComplete ? " ⚠️ Islak Tuğla (>%8)" : string.Empty;
                    promptText = $"🔥 Sahra Tuğla Ocağı (ClampKiln #{id})\nTuğla: {k.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks} | Yakıt: {k.FuelUnitsLoaded} | Durum: {durum}{wetTag}\n{action}";
                    return true;
                }
            }
            else if (kind == 4)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
                for (int i = 0; i < sleds.Length; i++)
                {
                    if (!sleds[i].IsActive || sleds[i].Id != id) continue;
                    string load = sleds[i].LoadedPileId != 0u
                        ? $"Yüklü Palet #{sleds[i].LoadedPileId} — [E] İndir"
                        : "Boş — [E] Yakındaki Paleti Yükle";
                    promptText = $"🛷 Palet Kızağı (#{id}) — {load}";
                    return true;
                }
            }
            return false;
        }

        public float LastU4BurnDamageHp { get; private set; }
        public bool LastU4DroppedHotBrick { get; private set; }
        public bool LastU4TorchExtinguished { get; private set; }
        public InventoryItemKind LastU4DroppedBrickKind { get; private set; }
        public byte LastU4DroppedBrickSubId { get; private set; }
        public Vector3 LastU4DroppedBrickPos { get; private set; }

        private uint _activeMoldHoldId;
        private float _activeMoldHoldTimerSec;
        private float _activeMoldHoldReqSec = BrickAndCeramicProcessCore.SingleHoldMoldDurationSec;
        private Vector3 _activeMoldHoldStartPlayerPos;
        private uint _lastMoldRejectId;
        private float _lastMoldRejectUntilTime;
        private string _lastMoldRejectText = string.Empty;

        public bool IsBrickMoldHoldActive => _activeMoldHoldId != 0u;

        public bool TryGetAimedClampKilnId(Vector3 playerPos, UnityEngine.Camera? cam, out uint kilnId)
        {
            kilnId = 0u;
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id) || kind != 3)
                return false;
            kilnId = id;
            return true;
        }

        /// <summary>
        /// Alan C.4 (Q-C4): Tek kesintisiz 2.50s ([F4]: 0.50s) [E] basili tutma zamanlayicisi.
        /// Erken birakma / >1.2m uzaklasma durumunda 0 malzeme tuketimiyle iptal edilir.
        /// </summary>
        public bool StepBrickMoldHoldInteract(
            bool holdE,
            bool keyEJustPressed,
            float dt,
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedMat,
            out string feedback)
        {
            feedback = string.Empty;
            if (!holdE)
            {
                if (_activeMoldHoldId != 0u)
                {
                    _activeMoldHoldId = 0u;
                    _activeMoldHoldTimerSec = 0f;
                    feedback = "Kalıplama iptal edildi (malzeme tüketilmedi).";
                }
                return false;
            }

            if (_activeMoldHoldId != 0u && Vector3.Distance(playerPos, _activeMoldHoldStartPlayerPos) > 1.2f)
            {
                _activeMoldHoldId = 0u;
                _activeMoldHoldTimerSec = 0f;
                feedback = "Kalıplama iptal edildi — çok uzaklaştın (malzeme tüketilmedi).";
                return false;
            }

            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id) || kind != 1)
            {
                if (_activeMoldHoldId != 0u)
                {
                    _activeMoldHoldId = 0u;
                    _activeMoldHoldTimerSec = 0f;
                    feedback = "Kalıplama iptal edildi (malzeme tüketilmedi).";
                }
                return false;
            }

            if (_activeMoldHoldId == 0u || keyEJustPressed || _activeMoldHoldId != id)
            {
                if (!ValidateBrickMoldMaterialsForHold(id, holsterCtrl, out feedback))
                {
                    _activeMoldHoldId = 0u;
                    _activeMoldHoldTimerSec = 0f;
                    _lastMoldRejectId = id;
                    _lastMoldRejectText = feedback;
                    _lastMoldRejectUntilTime = Time.unscaledTime + 3.0f;
                    holsterCtrl.InventoryUi.ShowCarryRejectToast(feedback);
                    return true;
                }
                _activeMoldHoldId = id;
                _activeMoldHoldTimerSec = 0f;
                _activeMoldHoldStartPlayerPos = playerPos;
            }

            float reqSec = holsterCtrl.IsCreativeMode
                ? BrickAndCeramicProcessCore.SingleHoldMoldCreativeDurationSec
                : BrickAndCeramicProcessCore.SingleHoldMoldDurationSec;
            _activeMoldHoldReqSec = reqSec;
            _activeMoldHoldTimerSec += MathF.Max(0f, dt);
            if (_activeMoldHoldTimerSec < reqSec)
            {
                float pct = Math.Clamp(_activeMoldHoldTimerSec / reqSec, 0f, 1f) * 100f;
                string stage = _activeMoldHoldTimerSec < 0.60f ? "Kumla" : (_activeMoldHoldTimerSec < 1.45f ? "Kil Bas" : (_activeMoldHoldTimerSec < 2.05f ? "Sıyır" : "Çıkar"));
                feedback = $"🧱 Kalıplanıyor ({stage})... %{pct:0}";
                return true;
            }

            _activeMoldHoldId = 0u;
            _activeMoldHoldTimerSec = 0f;
            return CompleteBrickMoldAtomicAtSite(id, holsterCtrl, miningCtrl, sharedMat, out feedback);
        }

        private bool ValidateBrickMoldMaterialsForHold(uint id, Stage1HolsterAndBackpackController holsterCtrl, out string feedback)
        {
            feedback = string.Empty;
            // 5N1K Hata #3 ([F4] dahil!): Eller doluyken kaliba basma ve icine tugla sikismasi KESIN ENGELLENIR!
            if (holsterCtrl.IsAnyPhysicalCarryActive)
            {
                feedback = "Eller dolu — once [X]/[G] ile birakin!";
                return false;
            }
            if (holsterCtrl.IsCreativeMode) return true;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < molds.Length; i++)
            {
                if (!molds[i].IsActive || molds[i].Id != id) continue;
                BrickMoldKind mk = molds[i].Mold.MoldKind;
                bool isTile = mk == BrickMoldKind.CurvedTileMold;
                bool isAdobe = !isTile && molds[i].Mold.IsAdobeBatch;
                int cost = BrickAndCeramicProcessCore.ComputeMoldMaterialCost(mk);
                int sandAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true);
                int clayAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true);
                int fiberAvail = isAdobe ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) : cost;
                if (sandAvail < cost || clayAvail < cost || fiberAvail < cost)
                {
                    string fibTxt = isAdobe ? $" + {cost}× Lif ({fiberAvail}/{cost})" : string.Empty;
                    feedback = $"⚠️ Eksik Malzeme ({mk}): {cost}× Kil ({clayAvail}/{cost}) + {cost}× Kum ({sandAvail}/{cost}){fibTxt}";
                    return false;
                }
                return true;
            }
            return false;
        }

        private bool CompleteBrickMoldAtomicAtSite(
            uint id,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedMat,
            out string feedback)
        {
            feedback = string.Empty;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> molds = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < molds.Length; i++)
            {
                if (!molds[i].IsActive || molds[i].Id != id) continue;
                Vector3 moldPos = new Vector3(molds[i].Position.X, molds[i].Position.Y, molds[i].Position.Z);
                BrickMoldKind mk = molds[i].Mold.MoldKind;
                bool isTile = mk == BrickMoldKind.CurvedTileMold;
                bool isAdobe = !isTile && molds[i].Mold.IsAdobeBatch;
                int cost = BrickAndCeramicProcessCore.ComputeMoldMaterialCost(mk);
                bool usedRawClay = false;

                if (!holsterCtrl.IsCreativeMode)
                {
                    int sandAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true);
                    int clayAvail = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true);
                    int fiberAvail = isAdobe ? holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) : cost;
                    if (sandAvail < cost || clayAvail < cost || fiberAvail < cost)
                    {
                        string fibTxt = isAdobe ? $" + {cost}× Lif ({fiberAvail}/{cost})" : string.Empty;
                        feedback = $"⚠️ Eksik Malzeme ({mk}): {cost}× Kil ({clayAvail}/{cost}) + {cost}× Kum ({sandAvail}/{cost}){fibTxt}";
                        return true;
                    }
                    if (!holsterCtrl.InventoryUi.TryConsumeTemperedThenRawClay(cost, miningCtrl, out int rawUsed, out _))
                    {
                        feedback = $"⚠️ Eksik Kil ({cost}× gerekli)!";
                        return true;
                    }
                    usedRawClay = rawUsed > 0;
                    holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, cost, miningCtrl, ignoreSubId: true);
                    if (isAdobe)
                    {
                        holsterCtrl.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, cost, miningCtrl, ignoreSubId: true);
                    }
                }

                Span<DryingBrickSlot> outSlots = stackalloc DryingBrickSlot[6];
                byte claySubId = usedRawClay ? (byte)0 : (byte)1;
                if (!StationsAndPiles.TryCompleteAtomicBrickMoldHold(id, isAdobe, usedRawClay, outSlots, out DemoldResult res, claySubId))
                {
                    feedback = "⚠️ Kalıplama tamamlanamadı!";
                    return true;
                }

                if (res.IntactGreenCount > 0)
                {
                    InventoryItemKind greenKind = isTile ? InventoryItemKind.RoofTile : InventoryItemKind.AdobeBrick;
                    CarryKind greenCarry = isTile ? CarryKind.RoofTileStack : CarryKind.GreenBrickStack;
                    int maxHandTake = Math.Min(res.IntactGreenCount, PhysicalCarryState.MaxBareHandBricks);
                    int overflow = res.IntactGreenCount - maxHandTake;
                    bool picked = holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                        greenCarry,
                        (ushort)greenKind,
                        (ushort)Math.Clamp(maxHandTake, 1, ushort.MaxValue),
                        unitMassKg: isTile ? 3.2f : 3.8f,
                        subId: 0,
                        moisture01: BrickAndCeramicProcessCore.InitialGreenMoisture01,
                        emitLog: false);
                    if (picked)
                    {
                        holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                        if (overflow > 0)
                        {
                            SpawnOverflowGreenBricksOutsideMold(
                                moldPos, _activeMoldHoldStartPlayerPos, overflow, greenKind, miningCtrl, sharedMat ?? _lastSharedVoxelMat);
                            feedback = $"{maxHandTake}× yaş tuğla ele alındı (+{overflow}× kalıp dışına bırakıldı!)";
                        }
                        else
                        {
                            feedback = $"{maxHandTake}× yaş tuğla (%22 nem) iki ele alındı! Kurutma Rafına dizin.";
                        }
                    }
                    else
                    {
                        SpawnOverflowGreenBricksOutsideMold(
                            moldPos, _activeMoldHoldStartPlayerPos, res.IntactGreenCount, greenKind, miningCtrl, sharedMat ?? _lastSharedVoxelMat);
                        feedback = $"Eller dolu — {res.IntactGreenCount}× yaş tuğla kalıp dışına bırakıldı.";
                    }
                    if (usedRawClay)
                    {
                        feedback += " ⚠️ Ham kil: pişirmede +%20 çatlama riski!";
                    }
                }
                return true;
            }
            return false;
        }

        /// <summary>
        /// Alan C.2 (Q-C1, Q-C2): 3.50s (F4: 0.50s) yoğurma bitiminde 2 ham kil (SubId=0) + 1 kum + 1 su (+1 lif) atomik olarak
        /// tuketilir ve kesin olarak 4× yogrulmus kil (ClayLump SubId=1, %0 ekstra catlak riski) uretilir.
        /// </summary>
        public bool TryCompleteTemperingPitBatch(
            uint pitId,
            bool isAdobeMix,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController? miningCtrl,
            out string feedback)
        {
            feedback = string.Empty;
            if (!StationsAndPiles.TryFindTemperingPitSlotById(pitId))
            {
                feedback = "⚠️ Kil Yoğurma Çukuru bulunamadı.";
                return false;
            }

            if (!holsterCtrl.IsCreativeMode)
            {
                Stage1VisualHotbarAndInventoryUi inv = holsterCtrl.InventoryUi;
                int rawClay = inv.CountRawClayInInventory();
                int sand = inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true);
                int fiber = isAdobeMix ? inv.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) : 1;
                if (rawClay < 2 || sand < 1 || fiber < 1)
                {
                    feedback = isAdobeMix
                        ? $"⚠️ Eksik Malzeme: 2× Ham Kil ({rawClay}/2) + 1× Kum ({sand}/1) + 1× Lif ({fiber}/1) + 1× Su"
                        : $"⚠️ Eksik Malzeme: 2× Ham Kil ({rawClay}/2) + 1× Kum ({sand}/1) + 1× Su";
                    return false;
                }
                if (!inv.TryConsumeWaterCharge(miningCtrl))
                {
                    feedback = "⚠️ Su yok! Matara (5) / Kova (24) / Kazan (25) doldurun";
                    return false;
                }
                inv.TryConsumeClayRawOnly(2, miningCtrl);
                inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true);
                if (isAdobeMix)
                {
                    inv.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, miningCtrl, ignoreSubId: true);
                }
            }

            holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                InventoryItemKind.ClayLump,
                subId: 1,
                count: BrickAndCeramicProcessCore.TemperingPitOutputCount,
                miningCtrl: miningCtrl,
                autoEquipIfHandEmpty: false);

            feedback = "🪹 Kil yoğruldu: +4× Yoğrulmuş Kil (SubId=1, %0 ekstra çatlak!)";
            return true;
        }

        public bool TryToggleAimedBrickMoldRecipeKeyR(Vector3 playerPos, UnityEngine.Camera? cam, out string feedback)
        {
            feedback = string.Empty;
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id) || kind != 1)
                return false;
            if (!StationsAndPiles.TryToggleBrickMoldRecipe(id, out bool isAdobeBatch, out bool rejectedCurvedTile))
                return false;
            if (rejectedCurvedTile)
            {
                feedback = "🚫 Kiremit kalıbına kerpiç basılamaz!";
                return true;
            }
            feedback = isAdobeBatch
                ? $"🧱 Tarif: Kerpiç (#D6B682 — Lif + Kil + Kum)"
                : $"🧱 Tarif: Kil (#B84A32 — Kil + Kum)";
            return true;
        }

        public bool TryHandleInteractU4SiteRig(
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            bool shiftHeld,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedMat,
            out string feedback,
            bool hasIronTongsReady = false,
            bool isRainingUnsheltered = false,
            float playerWetness01 = 0f,
            bool torchActive = false,
            float windBeaufort = 0f)
        {
            LastU4BurnDamageHp = 0f;
            LastU4DroppedHotBrick = false;
            LastU4TorchExtinguished = false;
            feedback = string.Empty;
            if (!TryFindBestAimedU4Entity(playerPos, cam, 4.2f, out int kind, out uint id))
                return false;

            if (kind == 1)
            {
                // Alan C.4 (Q-C4): [E] basili tutma zamanlayicisini StepBrickMoldHoldInteract yonetir (2.50s / F4: 0.50s).
                return StepBrickMoldHoldInteract(
                    holdE: true,
                    keyEJustPressed: true,
                    dt: 0f,
                    playerPos,
                    cam,
                    holsterCtrl,
                    miningCtrl,
                    sharedMat,
                    out feedback);
            }
            else if (kind == 2)
            {
                // Alan C.7 (Q-C9): [Shift+E] veya bos elle hasarli (catlak/erimis) yuvalari once temizle (softlock yok!)
                if (shiftHeld || !holsterCtrl.IsAnyPhysicalCarryActive)
                {
                    int cleared = StationsAndPiles.TryClearDamagedSlotsFromDryingRack(id, out int crackedRub, out int meltedClay);
                    if (cleared > 0)
                    {
                        if (crackedRub > 0)
                            DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.BrickRubble, 0, crackedRub, playerPos + Vector3.up * 0.25f, default, out _);
                        if (meltedClay > 0)
                            DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.ClayLump, 0, meltedClay, playerPos + Vector3.up * 0.25f, default, out _);
                        RefreshDryingRackBricksVisual(id, sharedMat ?? _lastSharedVoxelMat);
                        feedback = $"🧹 {crackedRub}× çatlak moloz (145) + {meltedClay}× erimiş kil temizlendi!";
                        return true;
                    }
                }

                // Wave 3B (#13): Elde GreenBrickStack/RoofTileStack varsa dogrudan CarryCore'dan rafa diz (sahte ClayLump uretme YOK!).
                CarryKind activeCarry = holsterCtrl.PhysicalCarry.Kind;
                if (activeCarry == CarryKind.GreenBrickStack || activeCarry == CarryKind.RoofTileStack || activeCarry == CarryKind.HackBoard)
                {
                    if (holsterCtrl.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry carriedEntry) && carriedEntry.Count > 0)
                    {
                        bool isTile = activeCarry == CarryKind.RoofTileStack || carriedEntry.ItemKindId == (ushort)InventoryItemKind.RoofTile;
                        float carriedMoisture = carriedEntry.Moisture01 > 0.001f
                            ? carriedEntry.Moisture01
                            : BrickAndCeramicProcessCore.InitialGreenMoisture01;
                        bool highWindStorm = isRainingUnsheltered && windBeaufort >= 8.0f;
                        int toLoad = carriedEntry.Count;
                        int loaded = 0;
                        for (int b = 0; b < toLoad; b++)
                        {
                            DryingBrickSlot slotToLoad = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: isTile, isSheltered: false, initialTempC: 20f);
                            slotToLoad.Moisture01 = carriedMoisture;
                            if (!StationsAndPiles.TryLoadGreenBrickIntoDryingRack(id, in slotToLoad, out _, highWindStorm))
                                break;
                            loaded++;
                        }
                        if (loaded > 0)
                        {
                            holsterCtrl.PhysicalCarryRef.TryDepositMatchingUnits(carriedEntry.ItemKindId, loaded, out _, emitLog: false);
                            if (!holsterCtrl.PhysicalCarry.IsCarrying)
                            {
                                holsterCtrl.CarryCore.ClearAllShoulderCargo();
                            }
                            holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                            RefreshDryingRackBricksVisual(id, sharedMat ?? _lastSharedVoxelMat);
                            int remInHands = holsterCtrl.PhysicalCarry.TotalUnitCount;
                            feedback = remInHands > 0
                                ? $"🪵 Eldeki {loaded}× {(isTile ? "yaş kiremit" : "yaş tuğla")} (%{carriedMoisture * 100f:0} nem) Kurutma Rafına dizildi (rafta yer kalmadı, elde {remInHands} kaldı)!"
                                : $"🪵 Eldeki {loaded}× {(isTile ? "yaş kiremit" : "yaş tuğla")} (%{carriedMoisture * 100f:0} nem) Kurutma Rafına dizildi — ≤%8 kuruyunca açık tene döner!";
                            return true;
                        }
                        feedback = "⚠️ Kurutma Rafı dolu (24/24 yuva)!";
                        return true;
                    }
                }

                if (holsterCtrl.IsAnyPhysicalCarryActive)
                {
                    feedback = "⚠️ Kurutma Rafından kuru tuğla almak için ellerin boş olmalı ([G] ile elindeki yükü bırak)!";
                    return true;
                }

                // Eller bos: <= 0.08f kuru tuglalari dogrudan CarryCore 2 ele cek (DEC-02: [F4] dahil!)
                Span<DryingBrickSlot> dried = stackalloc DryingBrickSlot[PhysicalCarryState.MaxBareHandBricks];
                int taken = StationsAndPiles.TryWithdrawDryBricksFromRack(id, dried, maxMoisture01: BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01);
                if (taken > 0)
                {
                    bool isTile = dried[0].IsTile;
                    float moistSum = 0f;
                    for (int t = 0; t < taken; t++) moistSum += dried[t].Moisture01;
                    float avgMoist = moistSum / taken;
                    InventoryItemKind outItemKind = isTile ? InventoryItemKind.RoofTile : InventoryItemKind.AdobeBrick;
                    CarryKind outCarryKind = isTile ? CarryKind.RoofTileStack : CarryKind.GreenBrickStack;
                    RefreshDryingRackBricksVisual(id, sharedMat ?? _lastSharedVoxelMat);

                    if (holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                            outCarryKind,
                            (ushort)outItemKind,
                            (ushort)Math.Clamp(taken, 1, ushort.MaxValue),
                            unitMassKg: 3.2f,
                            subId: 0,
                            moisture01: avgMoist,
                            emitLog: false))
                    {
                        holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                        feedback = $"✅ Kurutma Rafından {taken}× kuru {(isTile ? "kiremit" : "yeşil tuğla")} (%{avgMoist * 100f:0} nem) iki eline alındı! ([E] ClampKiln'e yükle, [G] bırak)";
                    }
                    else
                    {
                        miningCtrl.SpawnPhysicalWorldItem(playerPos + Vector3.up * 0.25f, outItemKind, 0, taken, default, sharedMat ?? _lastSharedVoxelMat);
                        feedback = $"✅ Kurutma Rafından {taken}× kuru {(isTile ? "kiremit" : "yeşil tuğla")} önüne bırakıldı!";
                    }
                    return true;
                }

                ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> racks = StationsAndPiles.DryingRacksSpan;
                int occ = 0;
                for (int r = 0; r < racks.Length; r++)
                {
                    if (racks[r].IsActive && racks[r].Id == id) { occ = racks[r].OccupiedSlotCount; break; }
                }
                feedback = occ > 0
                    ? $"🪵 Raftaki {occ} tuğla henüz kurumadı (>%8 nem, koyu kahve) — kuruyup açık tene dönmesini bekleyin ([60×] hızlandırabilirsiniz)!"
                    : "🪵 Kurutma Rafı BOŞ (0/24)!";
                return true;
            }
            else if (kind == 3)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> kilns = StationsAndPiles.ClampKilnsSpan;
                for (int i = 0; i < kilns.Length; i++)
                {
                    if (!kilns[i].IsActive || kilns[i].Id != id) continue;
                    ref readonly ClampKilnRecord k = ref kilns[i].Kiln;
                    if (!k.IsLit && !k.IsFiringComplete)
                    {
                        CarryKind activeCarry = holsterCtrl.PhysicalCarry.Kind;
                        bool carryingBricksOrTiles =
                            activeCarry == CarryKind.GreenBrickStack ||
                            activeCarry == CarryKind.BrickStack ||
                            activeCarry == CarryKind.RoofTileStack ||
                            activeCarry == CarryKind.HackBoard ||
                            activeCarry == CarryKind.BrickHod;

                        // (1) MudSealed && shiftHeld -> YALNIZCA sivayi ac (ikinci eylem yapilmaz!)
                        if (shiftHeld && !k.IsPermanentMasonryKiln && k.MudSealed)
                        {
                            if (StationsAndPiles.TryUnsealClampKilnMudAtSite(id, out feedback))
                            {
                                ref readonly ClampKilnRecord unsealedKiln = ref StationsAndPiles.ClampKilnsSpan[i].Kiln;
                                if (_clampKilnVisuals[i] != null)
                                {
                                    BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, unsealedKiln.MudSealed, isLit: false, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, unsealedKiln.TotalLoadedBricks, unsealedKiln.PeakTempC);
                                    _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in unsealedKiln);
                                }
                            }
                            return true;
                        }

                        // (2) !MudSealed && shiftHeld && carryingWetBricks && freeSpace > 0 -> Zorla islak tugla yukle!
                        if (shiftHeld && !k.MudSealed && carryingBricksOrTiles &&
                            holsterCtrl.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry wetEntry) &&
                            wetEntry.Count > 0 &&
                            wetEntry.Moisture01 > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01 &&
                            k.TotalLoadedBricks < BrickAndCeramicProcessCore.MaxClampKilnBricks)
                        {
                            bool isTile = activeCarry == CarryKind.RoofTileStack || wetEntry.ItemKindId == (ushort)InventoryItemKind.RoofTile;
                            if (StationsAndPiles.TryLoadCarriedBrickIntoClampKiln(
                                    id, wetEntry.Count, wetEntry.Moisture01, isTile, confirmWetLoadOverride: true,
                                    out int loadedCount, out _, out feedback) && loadedCount > 0)
                            {
                                holsterCtrl.PhysicalCarryRef.TryDepositMatchingUnits(wetEntry.ItemKindId, loadedCount, out _, emitLog: false);
                                if (!holsterCtrl.PhysicalCarry.IsCarrying) holsterCtrl.CarryCore.ClearAllShoulderCargo();
                                else if (holsterCtrl.PhysicalCarry.Kind == CarryKind.BrickHod)
                                {
                                    holsterCtrl.CarryCore.BrickHodCount = holsterCtrl.PhysicalCarry.TotalUnitCount;
                                    if (holsterCtrl.CarryCore.BrickHodCount <= 0) holsterCtrl.CarryCore.ClearBrickHod();
                                }
                                holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                                ref readonly ClampKilnRecord updatedKiln = ref StationsAndPiles.ClampKilnsSpan[i].Kiln;
                                if (_clampKilnVisuals[i] != null)
                                {
                                    BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, updatedKiln.MudSealed, isLit: false, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, updatedKiln.TotalLoadedBricks, updatedKiln.PeakTempC);
                                    _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in updatedKiln);
                                }
                            }
                            return true;
                        }

                        // (3) !MudSealed && shiftHeld && TotalLoadedBricks > 0 && (carry == None || kuru tugla yer var) -> Pismemis tugla geri al (R2-QC1)!
                        if (shiftHeld && !k.MudSealed && k.TotalLoadedBricks > 0)
                        {
                            int maxTake = activeCarry == CarryKind.None
                                ? PhysicalCarryState.MaxBareHandBricks
                                : (activeCarry == CarryKind.BrickHod
                                    ? Math.Max(0, BrickAndCeramicProcessCore.BrickHodUnloadCapacity - holsterCtrl.PhysicalCarry.TotalUnitCount)
                                    : (carryingBricksOrTiles
                                        ? Math.Max(0, PhysicalCarryState.MaxBareHandBricks - holsterCtrl.PhysicalCarry.TotalUnitCount)
                                        : 0));
                            if (maxTake > 0 && StationsAndPiles.TryWithdrawUnfiredBricksFromClampKilnAtSite(
                                    id, maxTake, out int withdrawn, out bool wTile, out float wMoist, out feedback) && withdrawn > 0)
                            {
                                InventoryItemKind wKind = wTile ? InventoryItemKind.RoofTile : InventoryItemKind.AdobeBrick;
                                CarryKind wCarry = wTile ? CarryKind.RoofTileStack : CarryKind.GreenBrickStack;
                                holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                                    wCarry, (ushort)wKind, (ushort)Math.Clamp(withdrawn, 1, ushort.MaxValue),
                                    unitMassKg: 3.2f, subId: 0, moisture01: wMoist, emitLog: false);
                                holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                                ref readonly ClampKilnRecord afterWithdraw = ref StationsAndPiles.ClampKilnsSpan[i].Kiln;
                                if (_clampKilnVisuals[i] != null)
                                {
                                    BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, afterWithdraw.MudSealed, isLit: false, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, afterWithdraw.TotalLoadedBricks, afterWithdraw.PeakTempC);
                                    _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in afterWithdraw);
                                }
                                return true;
                            }
                        }

                        // (4) Elde fiziksel tugla/kiremit (normal [E]) -> Kuru yukle (DEC-02: hotbar bypass SILINDI!)
                        if (carryingBricksOrTiles)
                        {
                            if (holsterCtrl.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry entry) && entry.Count > 0)
                            {
                                if (activeCarry == CarryKind.BrickHod &&
                                    entry.ItemKindId != (ushort)InventoryItemKind.AdobeBrick &&
                                    entry.ItemKindId != (ushort)InventoryItemKind.FiredBrick &&
                                    entry.ItemKindId != (ushort)InventoryItemKind.RoofTile)
                                {
                                    feedback = "⚠️ Tuğla Teknesi'nde (BrickHod) tuğla/kiremit yok — yalnızca tuğla veya kiremit ocağa yüklenebilir!";
                                    return true;
                                }
                                bool isTile = activeCarry == CarryKind.RoofTileStack || entry.ItemKindId == (ushort)InventoryItemKind.RoofTile;
                                float batchMoist = entry.Moisture01 > 0.0001f
                                    ? entry.Moisture01
                                    : (activeCarry == CarryKind.GreenBrickStack ? BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01 : 0.05f);
                                bool loadedOk = StationsAndPiles.TryLoadCarriedBrickIntoClampKiln(
                                    id,
                                    entry.Count,
                                    batchMoist,
                                    isTile,
                                    confirmWetLoadOverride: shiftHeld,
                                    out int loadedCount,
                                    out _,
                                    out feedback);
                                if (loadedOk && loadedCount > 0)
                                {
                                    holsterCtrl.PhysicalCarryRef.TryDepositMatchingUnits(entry.ItemKindId, loadedCount, out _, emitLog: false);
                                    if (!holsterCtrl.PhysicalCarry.IsCarrying)
                                    {
                                        holsterCtrl.CarryCore.ClearAllShoulderCargo();
                                    }
                                    else if (holsterCtrl.PhysicalCarry.Kind == CarryKind.BrickHod)
                                    {
                                        holsterCtrl.CarryCore.BrickHodCount = holsterCtrl.PhysicalCarry.TotalUnitCount;
                                        if (holsterCtrl.CarryCore.BrickHodCount <= 0)
                                        {
                                            holsterCtrl.CarryCore.ClearBrickHod();
                                        }
                                    }
                                    holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                                    ref readonly ClampKilnRecord updatedKiln = ref StationsAndPiles.ClampKilnsSpan[i].Kiln;
                                    if (_clampKilnVisuals[i] != null)
                                    {
                                        BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, updatedKiln.MudSealed, isLit: false, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, updatedKiln.TotalLoadedBricks, updatedKiln.PeakTempC);
                                        _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in updatedKiln);
                                    }
                                }
                                return true;
                            }
                        }

                        if (holsterCtrl.IsAnyPhysicalCarryActive)
                        {
                            feedback = "⚠️ Ocağa yalnızca tuğla/kiremit yüklenebilir veya boş elle yakıt/ateşleme yapılır ([G] ile elini boşalt)!";
                            return true;
                        }

                        VisualInventorySlot held = holsterCtrl.InventoryUi.GetActiveHotbarSlot();

                        // (5) Elde yakit (SplitFirewood / CharcoalChunk) varsa yakit ekle!
                        if (!held.IsEmpty && (held.Kind == InventoryItemKind.SplitFirewood || held.Kind == InventoryItemKind.CharcoalChunk))
                        {
                            int addFuel = shiftHeld ? Math.Min(4, Math.Max(1, held.Count)) : 1;
                            if (StationsAndPiles.TryAddFuelToClampKilnAtSite(id, addFuel, out feedback))
                            {
                                if (!holsterCtrl.IsCreativeMode)
                                {
                                    holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(addFuel);
                                }
                                else
                                {
                                    feedback += " [F4 Yaratıcı: Yakıt tüketilmedi]";
                                }
                            }
                            return true;
                        }

                        // (6) Elde kil/camur (ClayLump / CobMudBall) varsa ve sivasizsa camur siva (0 tuglada RED!)
                        if (!k.MudSealed && !held.IsEmpty && (held.Kind == InventoryItemKind.ClayLump || held.Kind == InventoryItemKind.CobMudBall))
                        {
                            if (k.TotalLoadedBricks <= 0)
                            {
                                feedback = "Ocak boş (0/64) — önce kuru tuğla yükleyin!";
                                return true;
                            }
                            if (StationsAndPiles.TryMudSealClampKilnAtSite(id, out feedback))
                            {
                                if (!holsterCtrl.IsCreativeMode)
                                {
                                    holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1);
                                }
                                else
                                {
                                    feedback += " [F4 Yaratıcı: Kil tüketilmedi]";
                                }
                                ref readonly ClampKilnRecord sealedKiln = ref StationsAndPiles.ClampKilnsSpan[i].Kiln;
                                if (_clampKilnVisuals[i] != null)
                                {
                                    BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, sealedKiln.MudSealed, isLit: false, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, sealedKiln.TotalLoadedBricks, sealedKiln.PeakTempC);
                                    _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in sealedKiln);
                                }
                            }
                            return true;
                        }

                        // (7) Atesleme denemesi (Q-C15: Wetness01 >= 0.70f islak mesale engeli, yagmur %50, tekil cakmaktasi -%5)
                        int reqFuel = BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(
                            Math.Max(BrickAndCeramicProcessCore.MinClampKilnBricks, k.TotalLoadedBricks),
                            k.IsPermanentMasonryKiln);
                        bool hasFlint = holsterCtrl.InventoryUi.CountItemInInventory(InventoryItemKind.FlintStone, 0, ignoreSubId: true) > 0;
                        bool hasDryTorch = torchActive && playerWetness01 < BrickAndCeramicProcessCore.TorchDrenchedWetnessThreshold01;
                        bool hasIgniter = holsterCtrl.IsCreativeMode || hasFlint || hasDryTorch;

                        if (k.TotalLoadedBricks < BrickAndCeramicProcessCore.MinClampKilnBricks || k.FuelUnitsLoaded < reqFuel || !hasIgniter)
                        {
                            string missIgn = !hasIgniter ? " · Ateşleyici yok (Çakmaktaşı veya kuru Meşale)" : string.Empty;
                            feedback = $"🔒 Ateşleme Eksikleri: Tuğla {k.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MinClampKilnBricks} · Yakıt {k.FuelUnitsLoaded}/{reqFuel}{missIgn}";
                            return true;
                        }

                        if (!holsterCtrl.IsCreativeMode && !hasDryTorch && hasFlint)
                        {
                            holsterCtrl.InventoryUi.TryConsumeSingleFlintWear(miningCtrl, 0.05f);
                        }
                        if (!holsterCtrl.IsCreativeMode && isRainingUnsheltered && (Time.frameCount & 1) == 1)
                        {
                            if (hasDryTorch)
                            {
                                LastU4TorchExtinguished = true;
                                feedback = "🌧️ Yağmurda kıvılcım tutmadı — Meşale söndü!";
                            }
                            else
                            {
                                feedback = "🌧️ Yağmurda kıvılcım tutmadı! (Çakmaktaşı -%5)";
                            }
                            return true;
                        }

                        bool wasMudSealed = k.MudSealed;
                        bool hadWetWarn = k.HasWetBrickSteamWarning;
                        int totalBricks = k.TotalLoadedBricks;
                        bool lit = TryIgniteClampKilnVisual(id);
                        if (lit && _clampKilnVisuals[i] != null)
                        {
                            BuildClampKilnProceduralMesh(_clampKilnVisuals[i]!, mudSealed: wasMudSealed, isLit: true, isComplete: false, sharedMat ?? _lastSharedVoxelMat, id, totalBricks, k.PeakTempC);
                            _clampKilnVisualStateHash[i] = ComputeClampKilnVisualSignature(in StationsAndPiles.ClampKilnsSpan[i].Kiln);
                        }
                        if (lit)
                        {
                            feedback = hadWetWarn
                                ? $"🔥 Sahra Tuğla Ocağı (#{id}) yakıldı — ⚠️ DİKKAT: İçinde ıslak (>%8 nem) tuğla var, 100–204°C'de buhar patlaması olacak!"
                                : (wasMudSealed
                                    ? $"🔥 YANIYOR: 20°C / 950°C — Kalan: 18 dk 0 sn"
                                    : $"🔥 YANIYOR (Sıvasız): 20°C / 720°C — Kalan: 18 dk 0 sn");
                        }
                        else
                        {
                            feedback = "⚠️ Ocak ateşlenemedi (tuğla ve yakıt miktarını kontrol edin)!";
                        }
                        return true;
                    }
                    if (k.IsFiringComplete)
                    {
                        bool isTile = k.IsTileBatch;
                        InventoryItemKind firedKind = isTile ? InventoryItemKind.RoofTile : InventoryItemKind.FiredBrick;
                        CarryKind firedCarry = isTile ? CarryKind.RoofTileStack : CarryKind.BrickStack;
                        byte outSubId = k.Outcome switch
                        {
                            KilnFiringOutcome.OverfiredClinker => 2,
                            KilnFiringOutcome.UnderfiredSoft => 3,
                            _ => 0
                        };
                        CarryKind activeCarry = holsterCtrl.PhysicalCarry.Kind;
                        if (activeCarry != CarryKind.None && activeCarry != firedCarry)
                        {
                            feedback = "⚠️ Eller dolu — pişmiş tuğlaları iki eline almak için önce [G] ile elini boşalt!";
                            return true;
                        }
                        int alreadyHeld = activeCarry == firedCarry ? holsterCtrl.PhysicalCarry.TotalUnitCount : 0;
                        int freeHands = Math.Max(0, PhysicalCarryState.MaxBareHandBricks - alreadyHeld);
                        if (freeHands <= 0)
                        {
                            feedback = "⚠️ İki elin zaten 4 tuğla ile dolu — önce [E] ile palete diz veya [G] ile bırak!";
                            return true;
                        }

                        // Alan C.14 (Q-C17): Yalnizca IronTongs (143) hazirken veya [F4]'te sicak bosaltma!
                        bool usingTongs = holsterCtrl.IsCreativeMode || (shiftHeld && hasIronTongsReady);
                        TryUnloadClampKilnVisual(id, freeHands, usingTongs, out KilnUnloadAttemptResult res, out int ash, out feedback);
                        Vector3 kp = new Vector3(kilns[i].Position.X, kilns[i].Position.Y, kilns[i].Position.Z);
                        if (res.BurnDamageHp > 0f && !holsterCtrl.IsCreativeMode)
                        {
                            LastU4BurnDamageHp = res.BurnDamageHp;
                            LastU4DroppedHotBrick = res.DroppedHotBrick;
                            LastU4DroppedBrickKind = firedKind;
                            LastU4DroppedBrickSubId = outSubId;
                            LastU4DroppedBrickPos = kp + Vector3.up * 0.45f;
                        }
                        if (res.UnloadedCount > 0)
                        {
                            if (holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                                    firedCarry,
                                    (ushort)firedKind,
                                    (ushort)Math.Clamp(res.UnloadedCount, 1, ushort.MaxValue),
                                    unitMassKg: 3.2f,
                                    subId: outSubId,
                                    moisture01: 0f,
                                    emitLog: false))
                            {
                                holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                                feedback += " → İki eline alındı ([E] palete diz / [G] bırak)!";
                            }
                            else
                            {
                                miningCtrl.SpawnPhysicalWorldItem(kp + Vector3.up * 0.35f, firedKind, outSubId, res.UnloadedCount, default, sharedMat ?? _lastSharedVoxelMat);
                                feedback += " → Eller dolu; pişmiş tuğlalar ocağın yanına bırakıldı!";
                            }
                            // Q-C17: Ilk basarili bosaltmada WoodAsh (144) ve BrickRubble (145) TEK SEFER spawn!
                            int rubble = StationsAndPiles.ClampKilnsSpan[i].Kiln.BrickRubbleCount;
                            if (rubble > 0)
                            {
                                miningCtrl.SpawnPhysicalWorldItem(kp + Vector3.up * 0.25f, InventoryItemKind.BrickRubble, 0, rubble, default, sharedMat ?? _lastSharedVoxelMat);
                                StationsAndPiles.ClearClampKilnRubbleAfterEmit(id);
                            }
                        }
                        if (ash > 0)
                        {
                            miningCtrl.SpawnPhysicalWorldItem(kp + Vector3.up * 0.25f, InventoryItemKind.WoodAsh, 0, ash, default, sharedMat ?? _lastSharedVoxelMat);
                        }
                        return true;
                    }
                    feedback = $"🔥 Ocak hâlâ yanıyor ({k.CurrentTempC:0}°C, %{k.FiringProgress01 * 100f:0}) — soğumasını bekleyin!";
                    return true;
                }
            }
            else if (kind == 4)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
                for (int i = 0; i < sleds.Length; i++)
                {
                    if (!sleds[i].IsActive || sleds[i].Id != id) continue;
                    if (sleds[i].LoadedPileId != 0u)
                    {
                        Vector3 dropPos = playerPos + (cam != null ? cam.transform.forward : Vector3.forward) * 1.8f;
                        dropPos.y = sleds[i].Position.Y;
                        if (TryUnloadPalletFromSledVisual(id, dropPos, out uint unloadedId))
                        {
                            feedback = $"🛷 Palet #{unloadedId} kızaktan yere indirildi!";
                            return true;
                        }
                    }
                    else if (TryFindNearestSitePile(new Vector3(sleds[i].Position.X, sleds[i].Position.Y, sleds[i].Position.Z), 3.6f, out uint nearPileId, out _))
                    {
                        return TryLoadPalletOntoSledVisual(id, nearPileId, out feedback);
                    }
                    feedback = "🛷 Kızak boş — yüklemek için 3.6 m içinde bir şantiye paleti olmalı!";
                    return true;
                }
            }
            return false;
        }

        public bool TryLoadPalletOntoSledVisual(uint sledId, uint pileId, out string feedback)
        {
            if (!StationsAndPiles.TryLoadPalletOntoSled(sledId, pileId, out feedback))
                return false;
            SyncPalletAndSledVisualPositions(sledId, pileId);
            return true;
        }

        public bool TryMovePalletSledVisual(
            uint sledId,
            Vector3 targetPos,
            float upslopeAngleDeg,
            out float speedMultiplier,
            out string feedback)
        {
            if (!StationsAndPiles.TryMovePalletSled(
                    sledId,
                    new SysVec3(targetPos.x, targetPos.y, targetPos.z),
                    upslopeAngleDeg,
                    out speedMultiplier,
                    out feedback))
            {
                return false;
            }

            uint loadedPileId = 0u;
            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < sleds.Length; i++)
            {
                if (!sleds[i].IsActive || sleds[i].Id != sledId) continue;
                loadedPileId = sleds[i].LoadedPileId;
                if (_palletSledVisuals[i] != null)
                {
                    _palletSledVisuals[i]!.transform.position = targetPos;
                }
                break;
            }
            if (loadedPileId != 0u)
            {
                SyncPalletAndSledVisualPositions(sledId, loadedPileId);
            }
            return true;
        }

        public bool TryUnloadPalletFromSledVisual(uint sledId, Vector3 groundPos, out uint unloadedPileId)
        {
            if (!StationsAndPiles.TryUnloadPalletFromSled(sledId, new SysVec3(groundPos.x, groundPos.y, groundPos.z), out unloadedPileId))
                return false;
            SyncPalletAndSledVisualPositions(sledId, unloadedPileId);
            return true;
        }

        private void SyncPalletAndSledVisualPositions(uint sledId, uint pileId)
        {
            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> sleds = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < sleds.Length; i++)
            {
                if (!sleds[i].IsActive || sleds[i].Id != sledId) continue;
                if (_palletSledVisuals[i] != null)
                {
                    SysVec3 sp = sleds[i].Position;
                    _palletSledVisuals[i]!.transform.position = new Vector3(sp.X, sp.Y, sp.Z);
                }
                break;
            }
            ReadOnlySpan<SiteMaterialPileRecord> piles = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < piles.Length; i++)
            {
                if (!piles[i].IsActive || piles[i].Id != pileId) continue;
                if (_pileVisuals[i] != null)
                {
                    SysVec3 pp = piles[i].Position;
                    _pileVisuals[i]!.transform.position = new Vector3(pp.X, pp.Y, pp.Z);
                }
                break;
            }
        }

        public bool TryFindNearestBrickMold(Vector3 searchPos, float maxDist, out uint moldId)
        {
            moldId = 0u;
            float bestSq = maxDist * maxDist;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickMoldSiteRecord> span = StationsAndPiles.BrickMoldsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                float dx = span[i].Position.X - searchPos.x;
                float dz = span[i].Position.Z - searchPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestSq) { bestSq = dSq; moldId = span[i].Id; }
            }
            return moldId != 0u;
        }

        public bool TryFindNearestDryingRack(Vector3 searchPos, float maxDist, out uint rackId)
        {
            rackId = 0u;
            float bestSq = maxDist * maxDist;
            ReadOnlySpan<SiteStationAndPileRegistry.BrickDryingRackSiteRecord> span = StationsAndPiles.DryingRacksSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                float dx = span[i].Position.X - searchPos.x;
                float dz = span[i].Position.Z - searchPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestSq) { bestSq = dSq; rackId = span[i].Id; }
            }
            return rackId != 0u;
        }

        public bool TryFindNearestClampKiln(Vector3 searchPos, float maxDist, out uint kilnId)
        {
            kilnId = 0u;
            float bestSq = maxDist * maxDist;
            ReadOnlySpan<SiteStationAndPileRegistry.ClampKilnSiteRecord> span = StationsAndPiles.ClampKilnsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                float dx = span[i].Position.X - searchPos.x;
                float dz = span[i].Position.Z - searchPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestSq) { bestSq = dSq; kilnId = span[i].Id; }
            }
            return kilnId != 0u;
        }

        public bool TryFindNearestPalletSled(Vector3 searchPos, float maxDist, out uint sledId)
        {
            sledId = 0u;
            float bestSq = maxDist * maxDist;
            ReadOnlySpan<SiteStationAndPileRegistry.PalletSledSiteRecord> span = StationsAndPiles.PalletSledsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                float dx = span[i].Position.X - searchPos.x;
                float dz = span[i].Position.Z - searchPos.z;
                float dSq = dx * dx + dz * dz;
                if (dSq < bestSq) { bestSq = dSq; sledId = span[i].Id; }
            }
            return sledId != 0u;
        }

        public bool TryBatchFeedStationFuel(
            uint stationId,
            int fuelUnitsToAdd,
            out int addedFuelUnits,
            out int newTotalFuel,
            out string feedback) =>
            StationsAndPiles.TryBatchFeedStationFuel(stationId, fuelUnitsToAdd, out addedFuelUnits, out newTotalFuel, out feedback);

        public bool TryBatchFeedNearestStationFuel(
            Vector3 playerPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            int maxFuelItems,
            out int addedFuelUnits,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            addedFuelUnits = 0;
            feedback = string.Empty;
            // DEC-01: Merkezi '+' OBB raycast olmadan toplu yakit besleme yapilmaz.
            if (maxFuelItems <= 0 || holsterCtrl == null || playerCam == null) return false;

            uint targetId = 0u;
            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.8f);
            if (stIdx >= 0)
            {
                ref readonly ArchitecturalStationRecord st = ref StationsAndPiles.StationsSpan[stIdx];
                if (SiteStationAndPileRegistry.IsThermalFurnaceStation(st.StationType) ||
                    st.StationType == ArchitecturalStationType.SteelRebarBench)
                {
                    targetId = st.Id;
                }
            }

            if (targetId == 0u && StationsAndPiles.ActiveSiteBrazierCount > 0)
            {
                targetId = FindAimedSiteBrazierId(playerCam, 3.8f, out _);
            }

            if (targetId == 0u) return false;

            if (holsterCtrl.IsCreativeMode)
            {
                return StationsAndPiles.TryBatchFeedStationFuel(targetId, maxFuelItems * 2, out addedFuelUnits, out _, out feedback);
            }

            Stage1VisualHotbarAndInventoryUi inv = holsterCtrl.InventoryUi;
            int totalFuelUnits = 0;
            int remainingItems = Math.Clamp(maxFuelItems, 1, 16);
            while (remainingItems > 0)
            {
                if (inv.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, 1, miningCtrl, ignoreSubId: true))
                {
                    totalFuelUnits += 3;
                    remainingItems--;
                }
                else if (inv.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, miningCtrl, ignoreSubId: true))
                {
                    totalFuelUnits += 2;
                    remainingItems--;
                }
                else if (inv.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 1, miningCtrl, ignoreSubId: true))
                {
                    totalFuelUnits += 1;
                    remainingItems--;
                }
                else
                {
                    break;
                }
            }

            if (totalFuelUnits <= 0)
            {
                feedback = "⚠️ Çantada toplu beslenecek Odun Kömürü, Yarma Odun veya Dal yok!";
                return false;
            }

            return StationsAndPiles.TryBatchFeedStationFuel(targetId, totalFuelUnits, out addedFuelUnits, out _, out feedback);
        }

        public bool TryBatchChiselAtMasonsTable(
            uint stationId,
            int requestedBatches,
            bool isCreativeMode,
            out PrimitiveCraftOutputId outputId,
            out int completedBatches,
            out int totalProducedCount,
            out string feedback) =>
            StationsAndPiles.TryBatchChiselAtMasonsTable(
                stationId,
                requestedBatches,
                isCreativeMode,
                out outputId,
                out completedBatches,
                out totalProducedCount,
                out feedback);

        public bool TryBatchChiselNearestMasonsTable(
            Vector3 playerPos,
            int maxBatches,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out int producedCount,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            producedCount = 0;
            feedback = string.Empty;
            // DEC-01: Merkezi '+' OBB raycast olmadan toplu yontma tetiklenmez.
            if (maxBatches <= 0 || holsterCtrl == null || playerCam == null) return false;

            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.6f);
            if (stIdx < 0) return false;

            ref readonly ArchitecturalStationRecord st = ref StationsAndPiles.StationsSpan[stIdx];
            if (st.StationType != ArchitecturalStationType.MasonsChiselTable) return false;

            bool isCreative = holsterCtrl.IsCreativeMode;
            Stage1VisualHotbarAndInventoryUi inv = holsterCtrl.InventoryUi;
            if (!isCreative)
            {
                bool hasChiselOrHammer =
                    inv.CountItemInInventory(InventoryItemKind.ToolMasonChisel, 0, ignoreSubId: true) > 0 ||
                    inv.CountItemInInventory(InventoryItemKind.ToolMicroChisel, 0, ignoreSubId: true) > 0 ||
                    inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0;
                if (!hasChiselOrHammer)
                {
                    feedback = "⚒️ Toplu yontma için çantada Taşçı Keskisi (ToolMasonChisel) veya Çekiç gerekir!";
                    return false;
                }

                int desiredLoad = Math.Clamp(maxBatches, 1, 16) - st.LoadedRawCount;
                for (int k = 0; k < desiredLoad; k++)
                {
                    if (!TryConsumeStationRawBatch(st.ActiveOutputId, inv, miningCtrl, false, out int loaded, out _)) break;
                    StationsAndPiles.TryLoadStationInput(st.Id, loaded, 0, attachBellows: false, out _);
                }
            }

            if (!StationsAndPiles.TryBatchChiselAtMasonsTable(
                    st.Id,
                    maxBatches,
                    isCreative,
                    out _,
                    out int completedBatches,
                    out producedCount,
                    out feedback))
            {
                return false;
            }

            if (!isCreative && completedBatches > 0)
            {
                _pendingStationStaminaDrain += completedBatches * 4.0f;
            }
            return true;
        }

        /// <summary>
        /// 12 m icindeki tum aktif SiteMaterialPileRecord yiginlarini (ve iskele mini-paletlerini) tarayip
        /// SiteBomTrackerBuffer'i 0-GC gunceller; yalnizca stok degisince [R5-BOM] loglar ve true doner.
        /// </summary>
        public bool RefreshSiteBomFromNearbyPiles(
            Vector3 origin,
            float radiusM = SiteBomTrackerBuffer.MaxBomRadiusM,
            SiteBomTrackerBuffer? targetBuffer = null,
            bool includeScaffoldMiniPallets = true)
        {
            SiteBomTrackerBuffer bom = targetBuffer ?? SiteBomTracker;
            float effRadius = float.IsFinite(radiusM)
                ? Mathf.Clamp(radiusM, 0f, SiteBomTrackerBuffer.MaxBomRadiusM)
                : SiteBomTrackerBuffer.MaxBomRadiusM;
            float effRadiusSq = effRadius * effRadius;

            bom.BeginStockScan();
            ReadOnlySpan<SiteMaterialPileRecord> piles = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < piles.Length; i++)
            {
                ref readonly SiteMaterialPileRecord pile = ref piles[i];
                if (!pile.IsActive || pile.CurrentCount <= 0) continue;
                float dx = pile.Position.X - origin.x;
                float dy = pile.Position.Y - origin.y;
                float dz = pile.Position.Z - origin.z;
                float dSq = dx * dx + dy * dy + dz * dz;
                if (dSq > effRadiusSq) continue;
                if (!SiteStationAndPileRegistry.TryResolveSiteBomCategoryForPile(in pile, out SiteBomCategory cat)) continue;
                bom.AddStockSource(cat, pile.CurrentCount, Mathf.Sqrt(dSq));
            }

            if (includeScaffoldMiniPallets)
            {
                for (int i = 0; i < _rigs.Count; i++)
                {
                    SiteRigInstance rig = _rigs[i];
                    if (rig.Kind != TimberSiteRigKind.WoodScaffolding || !rig.HasScaffoldMiniPalletStock) continue;
                    Vector3 pWorld = GetScaffoldMiniPalletWorldPos(rig);
                    float dSq = (pWorld - origin).sqrMagnitude;
                    if (dSq > effRadiusSq) continue;
                    float dist = Mathf.Sqrt(dSq);
                    if (rig.MiniBrickCount > 0)
                    {
                        SiteBomCategory bCat = SitePileMeshBuilder.IsLargeDressedStoneBlockMaterial(rig.MiniBrickMaterialId)
                            ? SiteBomCategory.Ashlar
                            : SiteBomCategory.Bricks;
                        bom.AddStockSource(bCat, rig.MiniBrickCount, dist);
                    }
                    if (rig.MiniMortarCount > 0)
                    {
                        bom.AddStockSource(SiteBomCategory.MortarBuckets, rig.MiniMortarCount, dist);
                    }
                }
            }

            return bom.CommitStockScan();
        }

        public bool TryBuildArchitecturalStation(
            ArchitecturalStationType stationType,
            Vector3 worldPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedVoxelMat,
            out string feedback)
        {
            if (!isCreativeMode && !TryConsumeStationMaterials(stationType, holsterCtrl, miningCtrl, out string missingMsg))
            {
                feedback = missingMsg;
                return false;
            }

            if (!StationsAndPiles.TryPlaceArchitecturalStation(
                    stationType,
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    yawDeg,
                    isEnclosedInterior: false,
                    isOnNonCombustibleFloor: true,
                    hasChimneyOrVent: true,
                    distanceToCombustibleWallMeters: 2.0f,
                    hasStoneFirebackOrCollar: true,
                    out uint stationId,
                    out feedback))
            {
                return false;
            }

            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != stationId) continue;
                if (_stationVisuals[i] != null) UnityEngine.Object.Destroy(_stationVisuals[i]);

                GameObject go = new GameObject($"SiteStation_{stationType}_{stationId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));

                Mesh m;
                if (SiteStationAndPileRegistry.TryResolveRevisionGlbAssetIdForStation(stationType, out string stationGlbId))
                {
                    bool usedGlb = TryLoadRealRevisionGlbMesh(stationGlbId, out Mesh? glbMesh, out int tris);
                    if (usedGlb && glbMesh != null)
                    {
                        m = glbMesh;
                    }
                    else
                    {
                        _meshScratch.Clear();
                        BuildStationMesh(_meshScratch, stationType);
                        tris = _meshScratch.Count;
                        m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Station_{stationType}_{stationId}");
                    }
                    LogRevisionGlbBindOnce(nameof(TryBuildArchitecturalStation), stationGlbId, usedGlb, tris);
                }
                else
                {
                    _meshScratch.Clear();
                    BuildStationMesh(_meshScratch, stationType);
                    m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Station_{stationType}_{stationId}");
                }

                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material? effMat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (effMat != null) mr.sharedMaterial = effMat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                if (stationType == ArchitecturalStationType.MasonryKiln || stationType == ArchitecturalStationType.GlassPotFurnace)
                {
                    bc.center = new Vector3(0f, 0.78f, 0f);
                    bc.size = new Vector3(1.50f, 1.56f, 1.50f);
                }
                else if (stationType == ArchitecturalStationType.HandQuernStone)
                {
                    bc.center = new Vector3(0f, 0.51f, 0f);
                    bc.size = new Vector3(0.96f, 1.02f, 0.96f);
                }
                else if (stationType == ArchitecturalStationType.ConcreteMixingTrough)
                {
                    bc.center = new Vector3(0f, 0.35f, 0f);
                    bc.size = new Vector3(1.86f, 0.70f, 1.10f);
                }
                else if (stationType == ArchitecturalStationType.MortarSlakingTrough)
                {
                    bc.center = new Vector3(0f, 0.32f, 0f);
                    bc.size = new Vector3(1.66f, 0.64f, 0.96f);
                }
                else
                {
                    bc.center = new Vector3(0f, 0.48f, 0f);
                    bc.size = new Vector3(1.60f, 0.96f, 0.96f);
                }
                _stationVisuals[i] = go;
                break;
            }
            return true;
        }

        public bool TryPlaceSiteMaterialPile(
            SiteMaterialPileKind pileKind,
            byte materialId,
            Vector3 worldPos,
            Material? sharedVoxelMat,
            out uint pileId,
            out string feedback)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            float footHalfX = (pileKind == SiteMaterialPileKind.MortarTrough || pileKind == SiteMaterialPileKind.ConcreteMixingTrough) ? 0.84f : 0.82f;
            float footHalfZ = (pileKind == SiteMaterialPileKind.MortarTrough || pileKind == SiteMaterialPileKind.ConcreteMixingTrough) ? 0.50f
                : (pileKind == SiteMaterialPileKind.SteelAndRebarRack ? 0.68f : (pileKind == SiteMaterialPileKind.SpoilPile ? 0.84f : 0.80f));
            worldPos = ComputeGroundedPlacementPos(worldPos, footHalfX, footHalfZ);
            byte effMat = materialId != 0 ? materialId : ResolveDefaultMaterialForPileKind(pileKind);
            if (!StationsAndPiles.TryCreateSiteMaterialPile(
                    pileKind,
                    effMat,
                    new SysVec3(worldPos.x, worldPos.y, worldPos.z),
                    initialCount: 0,
                    out pileId))
            {
                feedback = "⚠️ Şantiye malzeme yığını kapasitesi dolu!";
                return false;
            }

            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != pileId) continue;
                if (_pileVisuals[i] != null) UnityEngine.Object.Destroy(_pileVisuals[i]);

                GameObject go = new GameObject($"SiteMaterialPile_{pileKind}_{pileId}");
                go.transform.position = worldPos;

                // Sabit alt palet / tekne cercevesi (SitePileMeshBuilder tugla/kalas paletleri %100 korunur;
                // yalnizca MortarTrough / ConcreteMixingTrough ana tekne govdesi varsa R6 .glb modelini oncelikli kullanir)
                Mesh baseMesh;
                if (SiteStationAndPileRegistry.TryResolveRevisionGlbAssetIdForTroughPile(pileKind, effMat, out string troughGlbId))
                {
                    bool usedGlb = TryLoadRealRevisionGlbMesh(troughGlbId, out Mesh? glbMesh, out int tris);
                    if (usedGlb && glbMesh != null)
                    {
                        baseMesh = glbMesh;
                    }
                    else
                    {
                        _meshScratch.Clear();
                        BuildSitePileBaseMesh(_meshScratch, pileKind);
                        tris = _meshScratch.Count;
                        baseMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_SitePileBase_{pileKind}_{pileId}");
                    }
                    LogRevisionGlbBindOnce(nameof(TryPlaceSiteMaterialPile), troughGlbId, usedGlb, tris);
                }
                else
                {
                    _meshScratch.Clear();
                    BuildSitePileBaseMesh(_meshScratch, pileKind);
                    baseMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_SitePileBase_{pileKind}_{pileId}");
                }
                go.AddComponent<MeshFilter>().sharedMesh = baseMesh;
                MeshRenderer baseMr = go.AddComponent<MeshRenderer>();
                Material? effSharedMat = sharedVoxelMat ?? _lastSharedVoxelMat;
                if (effSharedMat != null) baseMr.sharedMaterial = effSharedMat;

                BoxCollider bc = go.AddComponent<BoxCollider>();
                if (pileKind == SiteMaterialPileKind.MortarTrough || pileKind == SiteMaterialPileKind.ConcreteMixingTrough)
                {
                    bc.center = new Vector3(0f, 0.38f, 0f);
                    bc.size = new Vector3(1.70f, 0.76f, 1.04f);
                }
                else
                {
                    bc.center = new Vector3(0f, 0.42f, 0f);
                    bc.size = new Vector3(1.64f, 0.84f, 1.64f);
                }

                // Dinamik stok yigini / tekne doluluk cocuk nesnesi (yalnizca stok degistiginde yenilenir -> 0-GC idle!)
                GameObject fillGo = new GameObject("FillMesh");
                fillGo.transform.SetParent(go.transform, false);
                fillGo.AddComponent<MeshFilter>();
                MeshRenderer fillMr = fillGo.AddComponent<MeshRenderer>();
                if (effSharedMat != null) fillMr.sharedMaterial = effSharedMat;
                fillGo.SetActive(false);

                _pileVisuals[i] = go;
                _pileFillVisuals[i] = fillGo;
                _pileVisualRenderedCounts[i] = -1;
                RefreshSitePileVisualAtSlot(i, in span[i], effSharedMat);
                break;
            }

            feedback = $"📦 Şantiye Malzeme Yığını ({pileKind}) kuruldu! (5.5m Site-Link / 8m-14m Otomatik Besleme)";
            return true;
        }

        public bool TryFillSiteMaterialPileVisualForTest(uint pileId, int targetCount, byte materialId = 0, Material? sharedVoxelMat = null)
        {
            if (!StationsAndPiles.TrySetSitePileStockForTest(pileId, targetCount, materialId))
            {
                return false;
            }
            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != pileId) continue;
                RefreshSitePileVisualAtSlot(i, in span[i], sharedVoxelMat ?? _lastSharedVoxelMat);
                return true;
            }
            return false;
        }

        public bool TryFindNearestSitePile(Vector3 worldPos, float maxRadius, out uint pileId, out SiteMaterialPileKind kind)
        {
            pileId = 0u;
            kind = SiteMaterialPileKind.StoneBrickPallet;
            float bestDistSq = maxRadius * maxRadius;
            SysVec3 p = new SysVec3(worldPos.x, worldPos.y, worldPos.z);
            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly SiteMaterialPileRecord rec = ref span[i];
                if (!rec.IsActive) continue;
                float dSq = SysVec3.DistanceSquared(p, rec.Position);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    pileId = rec.Id;
                    kind = rec.Kind;
                }
            }
            return pileId != 0u;
        }

        public bool TryRelocateSiteMaterialPile(
            uint pileId,
            Vector3 newWorldPos,
            out string feedback,
            bool isCreativeMode = false,
            bool usingPalletSled = false)
        {
            newWorldPos = ComputeGroundedPlacementPos(newWorldPos, halfX: 0.82f, halfZ: 0.80f);
            SysVec3 sysPos = new SysVec3(newWorldPos.x, newWorldPos.y, newWorldPos.z);
            if (!StationsAndPiles.TryRelocateSiteMaterialPile(
                    pileId, sysPos, isCreativeMode, usingPalletSled, out SiteMaterialPileKind kind, out feedback))
            {
                return false;
            }

            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != pileId) continue;
                if (_pileVisuals[i] != null)
                {
                    _pileVisuals[i]!.transform.position = newWorldPos;
                }
                break;
            }

            feedback = usingPalletSled
                ? $"🛷 Palet Kızağı ile taşındı: {kind} (#{pileId}) -> yeni konuma yerleştirildi!"
                : $"📦 Palet taşındı: {kind} (#{pileId}) -> yeni konuma yerleştirildi!";
            return true;
        }

        public bool TryFindAimedSitePile(UnityEngine.Camera? cam, float maxDist, out uint pileId, out SiteMaterialPileKind kind)
        {
            pileId = 0u;
            kind = SiteMaterialPileKind.StoneBrickPallet;
            if (cam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist, 0.02f);
            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly SiteMaterialPileRecord rec = ref span[i];
                if (!rec.IsActive) continue;
                ResolveSitePileObb(in rec, out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    pileId = rec.Id;
                    kind = rec.Kind;
                }
            }
            return pileId != 0u;
        }

        /// <summary>
        /// Faz U2 (DOK1 §4.2) &amp; DEC-01: Oyuncunun kucagindaki veya BrickHod'daki tugla/tas/kiremit/kalas yukunu
        /// yalnizca merkezi '+' ile dogrudan bakilan bos veya uyumlu palete [E] ile 64'luk capraz istif olarak dizer!
        /// [F4] Yaratici Modda [Shift+E] ile tek tikta 64/64 tam doldurur.
        /// </summary>
        public bool TryDepositFromHolsterCarryIntoNearestPallet(
            Vector3 searchPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            bool shiftHeld,
            Material? sharedVoxelMat,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Bakissiz 3.8m yakinliktan palete bosaltma KESIN YASAK!
            if (playerCam == null || !TryFindAimedSitePile(playerCam, 3.8f, out uint pileId, out _))
                return false;

            bool creativeInstant = holsterCtrl.IsCreativeMode && shiftHeld;
            if (!creativeInstant && !holsterCtrl.PhysicalCarry.IsCarrying)
                return false;

            bool ok = StationsAndPiles.TryDepositFromCarryIntoSitePile(
                pileId,
                ref holsterCtrl.PhysicalCarryRef,
                maxUnits: creativeInstant ? 64 : 12,
                out int deposited,
                out feedback,
                isCreativeInstantFill: creativeInstant);
            if (ok && deposited > 0)
            {
                if (!holsterCtrl.PhysicalCarry.IsCarrying)
                {
                    holsterCtrl.CarryCore.ClearAllShoulderCargo();
                }
                RefreshSitePileVisual(pileId, sharedVoxelMat ?? _lastSharedVoxelMat);
                holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                return true;
            }
            return !string.IsNullOrEmpty(feedback);
        }

        /// <summary>
        /// Faz R4.2A: Verilen santiye yigini veya harc/beton teknesinin 3B doluluk gorselini yalnizca stok degistiginde gunceller (0-GC idle).
        /// Stok tuketildikce palet siralari / tekne harc seviyesi gozle gorulur bicimde kuculur!
        /// </summary>
        public void RefreshSitePileVisual(uint pileId, Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            if (pileId == 0u) return;

            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != pileId) continue;
                RefreshSitePileVisualAtSlot(i, in span[i], sharedMat ?? _lastSharedVoxelMat);
                return;
            }
        }

        /// <summary>
        /// Stok sayisi degisen tum aktif yiginlarin 3B doluluk mesh'ini gunceller; degisiklik yoksa 0 B GC alloc yapar.
        /// </summary>
        public void RefreshAllDirtySitePileVisuals(Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            if (StationsAndPiles.ActiveSitePileCount == 0) return;

            ReadOnlySpan<SiteMaterialPileRecord> span = StationsAndPiles.SitePilesSpan;
            Material? mat = sharedMat ?? _lastSharedVoxelMat;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                if (_pileVisuals[i] == null || _pileFillVisuals[i] == null) continue;
                if (_pileVisualRenderedCounts[i] == span[i].CurrentCount) continue;
                RefreshSitePileVisualAtSlot(i, in span[i], mat);
            }
        }

        private void RefreshSitePileVisualAtSlot(int slotIdx, in SiteMaterialPileRecord pile, Material? sharedMat)
        {
            if ((uint)slotIdx >= (uint)_pileFillVisuals.Length) return;
            GameObject? fillGo = _pileFillVisuals[slotIdx];
            if (fillGo == null) return;
            int prevRendered = _pileVisualRenderedCounts[slotIdx];
            if (prevRendered == pile.CurrentCount) return;

            _pileVisualRenderedCounts[slotIdx] = pile.CurrentCount;

            if (pile.CurrentCount <= 0)
            {
                if (fillGo.activeSelf) fillGo.SetActive(false);
                if (prevRendered > 0)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        "[R4.5-PALLET]",
                        nameof(BuildSitePileDynamicFillMesh),
                        $"pileId={pile.Id} kind={pile.Kind} mat={pile.MaterialId} count=0/{pile.MaxCapacity} emittedBlockCount=0");
                }
                return;
            }

            if (!fillGo.activeSelf) fillGo.SetActive(true);
            MeshRenderer? mr = fillGo.GetComponent<MeshRenderer>();
            if (mr != null && sharedMat != null && mr.sharedMaterial != sharedMat)
            {
                mr.sharedMaterial = sharedMat;
            }

            MeshFilter? mf = fillGo.GetComponent<MeshFilter>();
            if (mf == null) return;

            _meshScratch.Clear();
            int emittedBlockCount = BuildSitePileDynamicFillMesh(_meshScratch, in pile);
            Mesh? existing = mf.sharedMesh;
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch,
                $"Mesh_SitePileFill_{pile.Kind}_{pile.Id}",
                existing);

            RevisionDiagnosticLogger.LogEvent(
                "[R4.5-PALLET]",
                nameof(BuildSitePileDynamicFillMesh),
                $"pileId={pile.Id} kind={pile.Kind} mat={pile.MaterialId} count={pile.CurrentCount}/{pile.MaxCapacity} emittedBlockCount={emittedBlockCount} tris={_meshScratch.Count}");
        }

        private static byte ResolveDefaultMaterialForPileKind(SiteMaterialPileKind kind) =>
            SitePileMeshBuilder.ResolveDefaultMaterialForPileKind(kind);

        private static void BuildSitePileBaseMesh(List<FacetedVoxelTriangle> dst, SiteMaterialPileKind kind)
        {
            switch (kind)
            {
                case SiteMaterialPileKind.MortarTrough:
                case SiteMaterialPileKind.ConcreteMixingTrough:
                {
                    bool isConcrete = kind == SiteMaterialPileKind.ConcreteMixingTrough;
                    byte wallMat = isConcrete ? MaterialIdCatalog.FormworkTimberBoard : MaterialIdCatalog.WoodPlank;
                    byte baseMat = isConcrete ? MaterialIdCatalog.TreatedTimberBeam : MaterialIdCatalog.OakWood;
                    // Foto #10: Egimli arazide tekne koselerinin havada kalmamasi icin taban etegi (-0.28m .. 0.0m)
                    EmitBox(dst, new Vector3(-0.84f, -0.28f, -0.50f), new Vector3(0.84f, 0.0f, 0.50f), baseMat);
                    // Ahşap/çelik çemberli harç veya beton teknesi gövdesi (içi boş — dinamik dolgu üstte çizilir)
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.50f), new Vector3(0.84f, 0.18f, 0.50f), baseMat);
                    EmitBox(dst, new Vector3(-0.84f, 0.18f, -0.50f), new Vector3(-0.74f, 0.68f, 0.50f), wallMat);
                    EmitBox(dst, new Vector3( 0.74f, 0.18f, -0.50f), new Vector3( 0.84f, 0.68f, 0.50f), wallMat);
                    EmitBox(dst, new Vector3(-0.74f, 0.18f, -0.50f), new Vector3( 0.74f, 0.68f, -0.40f), wallMat);
                    EmitBox(dst, new Vector3(-0.74f, 0.18f,  0.40f), new Vector3( 0.74f, 0.68f,  0.50f), wallMat);
                    if (isConcrete)
                    {
                        EmitBox(dst, new Vector3(-0.86f, 0.56f, -0.52f), new Vector3(0.86f, 0.62f, -0.49f), MaterialIdCatalog.Steel);
                        EmitBox(dst, new Vector3(-0.86f, 0.56f,  0.49f), new Vector3(0.86f, 0.62f,  0.52f), MaterialIdCatalog.Steel);
                    }
                    break;
                }
                case SiteMaterialPileKind.SteelAndRebarRack:
                    // Foto #10: Celik A-raf zemin gomme ayaklari (-0.28m .. 0.0m)
                    EmitBox(dst, new Vector3(-0.82f, -0.28f, -0.68f), new Vector3(-0.70f, 0.0f, 0.68f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3( 0.70f, -0.28f, -0.68f), new Vector3( 0.82f, 0.0f, 0.68f), MaterialIdCatalog.Steel);
                    // Çelik profil / donatı taşıyıcı A-rafı (2 yan ayak + 2 enine kiriş)
                    EmitBox(dst, new Vector3(-0.82f, 0f, -0.68f), new Vector3(-0.70f, 0.16f, 0.68f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3( 0.70f, 0f, -0.68f), new Vector3( 0.82f, 0.16f, 0.68f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3(-0.82f, 0.16f, -0.68f), new Vector3(-0.72f, 0.86f, -0.58f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3(-0.82f, 0.16f,  0.58f), new Vector3(-0.72f, 0.86f,  0.68f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3( 0.72f, 0.16f, -0.68f), new Vector3( 0.82f, 0.86f, -0.58f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3( 0.72f, 0.16f,  0.58f), new Vector3( 0.82f, 0.86f,  0.68f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3(-0.82f, 0.14f, -0.64f), new Vector3( 0.82f, 0.22f, -0.54f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.82f, 0.14f,  0.54f), new Vector3( 0.82f, 0.22f,  0.64f), MaterialIdCatalog.TreatedTimberBeam);
                    break;
                case SiteMaterialPileKind.SpoilPile:
                    // Foto #10: Egimli arazide hafriyat alani bordur/toprak taban etegi (-0.28m .. 0.02m)
                    EmitBox(dst, new Vector3(-0.84f, -0.28f, -0.84f), new Vector3(0.84f, 0.02f, 0.84f), MaterialIdCatalog.Dirt);
                    // Ahşap bordür çerçeveli hafriyat alanı
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.84f), new Vector3(0.84f, 0.10f, -0.76f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.84f, 0f,  0.76f), new Vector3(0.84f, 0.10f,  0.84f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.76f), new Vector3(-0.76f, 0.10f, 0.76f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3( 0.76f, 0f, -0.76f), new Vector3( 0.84f, 0.10f, 0.76f), MaterialIdCatalog.OakWood);
                    break;
                default:
                    // Foto #10: Egimli arazide palet kizaklarinin havada kalmamasi icin yeralti etegi (-0.28m .. 0.0m)
                    EmitBox(dst, new Vector3(-0.80f, -0.28f, -0.76f), new Vector3(-0.66f, 0.0f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.07f, -0.28f, -0.76f), new Vector3( 0.07f, 0.0f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3( 0.66f, -0.28f, -0.76f), new Vector3( 0.80f, 0.0f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    // Standart ahşap şantiye paleti (alt kızaklar + üst tahtalar)
                    EmitBox(dst, new Vector3(-0.80f, 0f, -0.76f), new Vector3(-0.66f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.07f, 0f, -0.76f), new Vector3( 0.07f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3( 0.66f, 0f, -0.76f), new Vector3( 0.80f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.82f, 0.08f, -0.80f), new Vector3(0.82f, 0.14f, 0.80f), MaterialIdCatalog.OakWood);
                    break;
            }
        }

        private static int BuildSitePileDynamicFillMesh(List<FacetedVoxelTriangle> dst, in SiteMaterialPileRecord pile)
        {
            return SitePileMeshBuilder.BuildDynamicFillMesh(dst, in pile);
        }

        private static Vector3 GetScaffoldMiniPalletWorldPos(SiteRigInstance rig)
        {
            Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
            return rig.Position + rot * new Vector3(0.56f, ScaffoldPlatformHeightM, 0.56f);
        }

        /// <summary>
        /// DEC-01: Yalnizca merkezi '+' raycast + okluzyon kilidiyle bakilan WoodScaffolding ust kat mini-paletini bulur (0-GC).
        /// </summary>
        public bool TryFindAimedScaffoldMiniPallet(
            UnityEngine.Camera? cam,
            float maxDistM,
            out int rigIdx,
            out int brickCount,
            out int mortarCount)
        {
            rigIdx = -1;
            brickCount = 0;
            mortarCount = 0;
            if (cam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDistM, 0.02f);
            Vector3 halfExtents = new Vector3(0.42f, 0.36f, 0.42f);

            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind != TimberSiteRigKind.WoodScaffolding) continue;
                Vector3 palletWorld = GetScaffoldMiniPalletWorldPos(rig) + new Vector3(0f, 0.24f, 0f);
                Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, palletWorld, rot, halfExtents, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    rigIdx = i;
                }
            }

            if (rigIdx < 0) return false;
            brickCount = _rigs[rigIdx].MiniBrickCount;
            mortarCount = _rigs[rigIdx].MiniMortarCount;
            return true;
        }

        /// <summary>
        /// Faz R4.2A: DEC-01 uyumlu olarak <paramref name="playerCam"/> verildiginde merkezi '+' raycast kullanir;
        /// yalnizca kamera verilmezse uyumluluk icin false dondurur (saf yakinlik kisayolu kaldirildi).
        /// </summary>
        public bool TryFindNearbyScaffoldMiniPallet(
            Vector3 playerPos,
            float maxDistM,
            out int rigIdx,
            out int brickCount,
            out int mortarCount,
            UnityEngine.Camera? playerCam = null)
        {
            if (playerCam != null)
            {
                return TryFindAimedScaffoldMiniPallet(playerCam, maxDistM, out rigIdx, out brickCount, out mortarCount);
            }
            rigIdx = -1;
            brickCount = 0;
            mortarCount = 0;
            return false;
        }

        // --- Alan 4: QuarryFeatherAndWedges Canli Tas Ocagi Kama Baglantisi ---
        private static void ResolveQuarryWedgeSiteObb(in SiteStationAndPileRegistry.QuarryWedgeSiteRecord rec, out Vector3 center, out Quaternion rot, out Vector3 halfExtents)
        {
            center = new Vector3(rec.Position.X, rec.Position.Y + 0.30f, rec.Position.Z);
            rot = Quaternion.identity;
            halfExtents = new Vector3(0.75f, 0.38f, 0.75f);
        }

        public bool TryFindAimedQuarryWedgeSite(UnityEngine.Camera? cam, float maxDist, out uint siteId)
        {
            siteId = 0u;
            if (cam == null) return false;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist, 0.02f);
            ReadOnlySpan<SiteStationAndPileRegistry.QuarryWedgeSiteRecord> span = StationsAndPiles.QuarryWedgeSitesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive) continue;
                ResolveQuarryWedgeSiteObb(in span[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    siteId = span[i].Id;
                }
            }
            return siteId != 0u;
        }

        private void BuildQuarryWedgeProceduralMesh(GameObject go, in SiteStationAndPileRegistry.QuarryWedgeSiteRecord rec, Material? mat)
        {
            _meshScratch.Clear();
            // Ana kaya kutlesi (-0.24m zemin gomme etegi ile)
            EmitBox(_meshScratch, new Vector3(-0.70f, -0.24f, -0.60f), new Vector3(0.70f, 0.44f, 0.60f), MaterialIdCatalog.Stone);
            int holes = Math.Min(4, rec.SplitState.DrilledHoleCount);
            for (int h = 0; h < holes; h++)
            {
                float x = -0.42f + h * 0.28f;
                byte holeMat = rec.SplitState.WedgesInserted
                    ? MaterialIdCatalog.Steel
                    : (rec.HasWaterFill ? MaterialIdCatalog.PackedIce : MaterialIdCatalog.Coal);
                float topY = rec.SplitState.WedgesInserted ? 0.60f : 0.46f;
                EmitBox(_meshScratch, new Vector3(x - 0.04f, 0.42f, -0.04f), new Vector3(x + 0.04f, topY, 0.04f), holeMat);
            }
            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_QuarryWedge_{rec.Id}", mf.sharedMesh);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
        }

        public bool TryCreateOrStepQuarryWedgeSiteVisual(
            Vector3 worldPos,
            bool drillHoleStep,
            bool insertWedgesStep,
            bool hammerStrikeStep,
            bool fillWaterStep,
            float ambientTempC,
            Material? sharedVoxelMat,
            out uint siteId,
            out bool blockSplitCompleted,
            out float toolWearDelta01,
            out bool grantXp,
            out string feedback,
            UnityEngine.Camera? playerCam = null,
            int wedgesConsumed = 0)
        {
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            siteId = 0u;
            blockSplitCompleted = false;
            toolWearDelta01 = 0f;
            grantXp = false;
            feedback = string.Empty;

            // DEC-01: 1.6m kure aramasi kaldirildi! Yalnizca merkezi '+' OBB raycast + okluzyon.
            if (playerCam != null)
            {
                TryFindAimedQuarryWedgeSite(playerCam, 4.2f, out siteId);
            }

            bool createdNewSite = false;
            if (siteId == 0u)
            {
                // Bos alana vurunca ok==false donulecek yetim GameObject/kayit olusturma.
                if (!drillHoleStep)
                {
                    feedback = "⚠️ Nişangâhınız (+) aktif bir taş ocağı kama noktasına bakmıyor (önce delik açın).";
                    return false;
                }
                Vector3 grounded = ComputeGroundedPlacementPos(worldPos, 0.70f, 0.60f);
                if (!StationsAndPiles.TryCreateQuarryWedgeSite(new SysVec3(grounded.x, grounded.y, grounded.z), out siteId, out feedback))
                {
                    return false;
                }
                createdNewSite = true;
            }

            bool ok = StationsAndPiles.TryStepQuarryWedgeSite(
                siteId,
                drillHoleStep,
                insertWedgesStep,
                hammerStrikeStep,
                fillWaterStep,
                ambientTempC,
                Time.realtimeSinceStartupAsDouble,
                out blockSplitCompleted,
                out toolWearDelta01,
                out grantXp,
                out feedback,
                wedgesConsumed);

            if (!ok)
            {
                if (createdNewSite)
                {
                    StationsAndPiles.TryRemoveQuarryWedgeSite(siteId);
                    siteId = 0u;
                }
                return false;
            }

            ReadOnlySpan<SiteStationAndPileRegistry.QuarryWedgeSiteRecord> span = StationsAndPiles.QuarryWedgeSitesSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != siteId) continue;
                if (blockSplitCompleted)
                {
                    if (_quarryWedgeVisuals[i] != null) UnityEngine.Object.Destroy(_quarryWedgeVisuals[i]);
                    _quarryWedgeVisuals[i] = null;
                    StationsAndPiles.TryRemoveQuarryWedgeSite(siteId);
                }
                else
                {
                    if (_quarryWedgeVisuals[i] == null)
                    {
                        GameObject go = new GameObject($"QuarryWedgeSite_{siteId}");
                        go.transform.position = new Vector3(span[i].Position.X, span[i].Position.Y, span[i].Position.Z);
                        _quarryWedgeVisuals[i] = go;
                    }
                    BuildQuarryWedgeProceduralMesh(_quarryWedgeVisuals[i]!, in span[i], sharedVoxelMat ?? _lastSharedVoxelMat);
                }
                break;
            }
            return true;
        }

        public bool TryRefundQuarryWedgesAimedKeyE(
            UnityEngine.Camera? cam,
            out int refundedWedges,
            out string feedback)
        {
            refundedWedges = 0;
            feedback = string.Empty;
            if (!TryFindAimedQuarryWedgeSite(cam, 4.0f, out uint siteId)) return false;
            bool ok = StationsAndPiles.TryRefundQuarryWedges(siteId, out refundedWedges, out feedback);
            if (ok)
            {
                ReadOnlySpan<SiteStationAndPileRegistry.QuarryWedgeSiteRecord> span = StationsAndPiles.QuarryWedgeSitesSpan;
                for (int i = 0; i < span.Length; i++)
                {
                    if (!span[i].IsActive || span[i].Id != siteId) continue;
                    if (_quarryWedgeVisuals[i] != null)
                    {
                        BuildQuarryWedgeProceduralMesh(_quarryWedgeVisuals[i]!, in span[i], _lastSharedVoxelMat);
                    }
                    break;
                }
            }
            return ok;
        }

        public bool TryGetScaffoldMiniPalletAnchor(
            int rigIdx,
            out uint rigId,
            out Vector3 worldPos,
            out int brickCount,
            out int mortarCount)
        {
            if ((uint)rigIdx >= (uint)_rigs.Count || _rigs[rigIdx].Kind != TimberSiteRigKind.WoodScaffolding)
            {
                rigId = 0u;
                worldPos = Vector3.zero;
                brickCount = 0;
                mortarCount = 0;
                return false;
            }
            SiteRigInstance rig = _rigs[rigIdx];
            rigId = rig.RigId;
            worldPos = GetScaffoldMiniPalletWorldPos(rig);
            brickCount = rig.MiniBrickCount;
            mortarCount = rig.MiniMortarCount;
            return true;
        }

        public bool TryFindScaffoldRigIndexById(uint rigId, out int rigIdx)
        {
            rigIdx = -1;
            if (rigId == 0u) return false;
            for (int i = 0; i < _rigs.Count; i++)
            {
                if (_rigs[i].Kind == TimberSiteRigKind.WoodScaffolding && _rigs[i].RigId == rigId)
                {
                    rigIdx = i;
                    return true;
                }
            }
            return false;
        }

        public bool TryDepositIntoScaffoldMiniPallet(int rigIdx, int addBricks, int addMortar)
        {
            return TryDepositIntoScaffoldMiniPallet(rigIdx, addBricks, addMortar, out _, out _);
        }

        public bool TryDepositIntoScaffoldMiniPallet(
            int rigIdx,
            int addBricks,
            int addMortar,
            out int depositedBricks,
            out int depositedMortar)
        {
            depositedBricks = 0;
            depositedMortar = 0;
            if ((uint)rigIdx >= (uint)_rigs.Count) return false;
            SiteRigInstance rig = _rigs[rigIdx];
            if (rig.Kind != TimberSiteRigKind.WoodScaffolding) return false;
            if (addBricks <= 0 && addMortar <= 0) return false;

            if (addBricks > 0)
            {
                int freeB = Math.Max(0, ScaffoldMiniPalletMaxBricks - rig.MiniBrickCount);
                depositedBricks = Math.Min(freeB, addBricks);
                rig.MiniBrickCount += depositedBricks;
            }
            if (addMortar > 0)
            {
                int freeM = Math.Max(0, ScaffoldMiniPalletMaxMortar - rig.MiniMortarCount);
                depositedMortar = Math.Min(freeM, addMortar);
                rig.MiniMortarCount += depositedMortar;
            }

            if (depositedBricks <= 0 && depositedMortar <= 0) return false;
            RefreshScaffoldMiniPalletVisual(rig, _lastSharedVoxelMat);
            return true;
        }

        public bool TryConsumeFromScaffoldMiniPallet(int rigIdx, int takeBricks, int takeMortar)
        {
            if ((uint)rigIdx >= (uint)_rigs.Count) return false;
            SiteRigInstance rig = _rigs[rigIdx];
            if (rig.Kind != TimberSiteRigKind.WoodScaffolding) return false;
            if (takeBricks < 0 || takeMortar < 0 || (takeBricks == 0 && takeMortar == 0)) return false;
            if (rig.MiniBrickCount < takeBricks || rig.MiniMortarCount < takeMortar) return false;

            rig.MiniBrickCount -= takeBricks;
            rig.MiniMortarCount -= takeMortar;
            RefreshScaffoldMiniPalletVisual(rig, _lastSharedVoxelMat);
            return true;
        }

        public void RefreshScaffoldMiniPalletVisual(int rigIdx, Material? sharedMat = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            if ((uint)rigIdx >= (uint)_rigs.Count) return;
            RefreshScaffoldMiniPalletVisual(_rigs[rigIdx], sharedMat ?? _lastSharedVoxelMat);
        }

        private void EnsureScaffoldMiniPalletBaseVisual(SiteRigInstance rig, Material? sharedMat)
        {
            if (rig.Kind != TimberSiteRigKind.WoodScaffolding || rig.RootGo == null) return;
            if (rig.MiniPalletVisualGo != null) return;

            GameObject baseGo = new GameObject($"ScaffoldMiniPallet_{rig.RigId}");
            baseGo.transform.SetParent(rig.RootGo.transform, false);
            baseGo.transform.localPosition = new Vector3(0.56f, ScaffoldPlatformHeightM, 0.56f);

            _meshScratch.Clear();
            // Iskele platformu kosesinde 0.72 x 0.72m kompakt ahsap mini-palet tabani
            EmitBox(_meshScratch, new Vector3(-0.36f, 0f, -0.36f), new Vector3(0.36f, 0.06f, 0.36f), MaterialIdCatalog.OakWood);
            EmitBox(_meshScratch, new Vector3(-0.36f, 0.06f, -0.36f), new Vector3(-0.32f, 0.11f, 0.36f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(_meshScratch, new Vector3( 0.32f, 0.06f, -0.36f), new Vector3( 0.36f, 0.11f, 0.36f), MaterialIdCatalog.TreatedTimberBeam);
            Mesh baseMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_ScaffoldMiniPalletBase_{rig.RigId}");
            baseGo.AddComponent<MeshFilter>().sharedMesh = baseMesh;
            MeshRenderer baseMr = baseGo.AddComponent<MeshRenderer>();
            if (sharedMat != null) baseMr.sharedMaterial = sharedMat;

            BoxCollider bc = baseGo.AddComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.24f, 0f);
            bc.size = new Vector3(0.76f, 0.48f, 0.76f);

            GameObject fillGo = new GameObject("MiniPalletFillMesh");
            fillGo.transform.SetParent(baseGo.transform, false);
            fillGo.AddComponent<MeshFilter>();
            MeshRenderer fillMr = fillGo.AddComponent<MeshRenderer>();
            if (sharedMat != null) fillMr.sharedMaterial = sharedMat;
            fillGo.SetActive(false);

            rig.MiniPalletVisualGo = baseGo;
            rig.MiniPalletFillGo = fillGo;
            rig.RenderedMiniBrickCount = 0;
            rig.RenderedMiniMortarCount = 0;
        }

        private void RefreshScaffoldMiniPalletVisual(SiteRigInstance rig, Material? sharedMat)
        {
            if (rig.Kind != TimberSiteRigKind.WoodScaffolding) return;
            EnsureScaffoldMiniPalletBaseVisual(rig, sharedMat);
            if (rig.MiniPalletFillGo == null) return;

            if (rig.RenderedMiniBrickCount == rig.MiniBrickCount &&
                rig.RenderedMiniMortarCount == rig.MiniMortarCount)
            {
                return;
            }

            rig.RenderedMiniBrickCount = rig.MiniBrickCount;
            rig.RenderedMiniMortarCount = rig.MiniMortarCount;

            if (rig.MiniBrickCount <= 0 && rig.MiniMortarCount <= 0)
            {
                if (rig.MiniPalletFillGo.activeSelf) rig.MiniPalletFillGo.SetActive(false);
                return;
            }

            if (!rig.MiniPalletFillGo.activeSelf) rig.MiniPalletFillGo.SetActive(true);
            MeshRenderer? mr = rig.MiniPalletFillGo.GetComponent<MeshRenderer>();
            if (mr != null && sharedMat != null && mr.sharedMaterial != sharedMat)
            {
                mr.sharedMaterial = sharedMat;
            }

            MeshFilter? mf = rig.MiniPalletFillGo.GetComponent<MeshFilter>();
            if (mf == null) return;

            _meshScratch.Clear();
            byte rawBrickMat = rig.MiniBrickMaterialId != 0 ? rig.MiniBrickMaterialId : MaterialIdCatalog.FiredClayBrick;
            byte brickVisualMat = SitePileMeshBuilder.ResolveJointFreePalletBlockMaterial(rawBrickMat);

            // Sol tarafta istiflenmis derzsiz 3B tugla yigini (3 kare cift = 6 tugla/katman, 4 katman = 24 tugla, 90° çapraz istifli)
            int bricks = Math.Clamp(rig.MiniBrickCount, 0, ScaffoldMiniPalletMaxBricks);
            const float miniW = 0.095f;
            const float miniGap = 0.014f;
            const float miniL = 2.0f * miniW + miniGap; // 0.204 m
            const float miniH = 0.068f;
            for (int b = 0; b < bricks; b++)
            {
                int layer = b / 6;
                int rem = b % 6;
                int pairIdx = rem / 2; // 0..2 (Z boyunca 3 kare hücre)
                int sub = rem % 2;     // Hücre içi 0..1 tuğla
                float cellX = -0.272f;
                float cellZ = -0.320f + pairIdx * (miniL + miniGap);
                float y0 = 0.0605f + layer * (miniH + 0.004f);
                if ((layer & 1) == 0)
                {
                    float z0 = cellZ + sub * (miniW + miniGap);
                    SitePileMeshBuilder.EmitPrismBox(
                        _meshScratch,
                        new SysVec3(cellX, y0, z0),
                        new SysVec3(cellX + miniL, y0 + miniH, z0 + miniW),
                        brickVisualMat,
                        (int)(rig.RigId * 13u) + b);
                }
                else
                {
                    float x0 = cellX + sub * (miniW + miniGap);
                    SitePileMeshBuilder.EmitPrismBox(
                        _meshScratch,
                        new SysVec3(x0, y0, cellZ),
                        new SysVec3(x0 + miniW, y0 + miniH, cellZ + miniL),
                        brickVisualMat,
                        (int)(rig.RigId * 13u) + b);
                }
            }

            // Sag tarafta 1..2 adet harc kovasi (ahsap kova govdesi + kirec harci ust yuzeyi)
            int mortars = Math.Clamp(rig.MiniMortarCount, 0, ScaffoldMiniPalletMaxMortar);
            for (int m = 0; m < mortars; m++)
            {
                float zCenter = m == 0 ? -0.14f : 0.16f;
                EmitBox(_meshScratch, new Vector3(0.06f, 0.06f, zCenter - 0.12f), new Vector3(0.30f, 0.30f, zCenter + 0.12f), MaterialIdCatalog.OakWood);
                EmitBox(_meshScratch, new Vector3(0.08f, 0.24f, zCenter - 0.10f), new Vector3(0.28f, 0.32f, zCenter + 0.10f), MaterialIdCatalog.LimeWashPlaster);
            }

            Mesh? existing = mf.sharedMesh;
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch,
                $"Mesh_ScaffoldMiniPalletFill_{rig.RigId}",
                existing);
        }

        /// <summary>
        /// Verilen dunya konumunun 1.65m yatay (XZ) veya dogrudan platform BoxCollider'i icindeki en yakin
        /// Ahsap Iskele kulesinin en ust yurunebilir platform kotunu (Position.y + 2.04m) ve hizali XZ merkezini dondurur (0-GC).
        /// </summary>
        public bool TrySampleSupportingScaffoldTopY(Vector3 queryWorldPos, out float topSurfaceY, out Vector3 snappedCenterXZ)
        {
            topSurfaceY = 0f;
            snappedCenterXZ = Vector3.zero;
            const float maxRadiusSq = 1.65f * 1.65f;
            const float sameColumnSq = 0.65f * 0.65f;

            int closestIdx = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind != TimberSiteRigKind.WoodScaffolding) continue;

                Quaternion invRot = Quaternion.Inverse(Quaternion.Euler(0f, rig.YawDeg, 0f));
                Vector3 local = invRot * (queryWorldPos - rig.Position);
                float dx = queryWorldPos.x - rig.Position.x;
                float dz = queryWorldPos.z - rig.Position.z;
                float dSq = dx * dx + dz * dz;
                bool insideObb = Mathf.Abs(local.x) <= 1.25f && Mathf.Abs(local.z) <= 1.25f;
                if (!insideObb && dSq > maxRadiusSq) continue;

                float rigTopY = rig.Position.y + ScaffoldPlatformHeightM;
                float vertPenalty = (queryWorldPos.y >= rig.Position.y - 0.40f && queryWorldPos.y <= rigTopY + 1.10f)
                    ? Mathf.Abs(queryWorldPos.y - rigTopY) * 0.25f
                    : 2.0f;
                float score = dSq + vertPenalty;
                if (score < bestScore)
                {
                    bestScore = score;
                    closestIdx = i;
                }
            }
            if (closestIdx < 0) return false;

            SiteRigInstance anchor = _rigs[closestIdx];
            float highestTopY = anchor.Position.y + ScaffoldPlatformHeightM;
            Vector3 columnPos = anchor.Position;

            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind != TimberSiteRigKind.WoodScaffolding) continue;

                float cdx = rig.Position.x - columnPos.x;
                float cdz = rig.Position.z - columnPos.z;
                if (cdx * cdx + cdz * cdz > sameColumnSq) continue;

                float candidateTopY = rig.Position.y + ScaffoldPlatformHeightM;
                if (candidateTopY > highestTopY)
                {
                    highestTopY = candidateTopY;
                    columnPos = rig.Position;
                }
            }

            topSurfaceY = highestTopY;
            snappedCenterXZ = new Vector3(columnPos.x, highestTopY, columnPos.z);
            return true;
        }

        /// <summary>
        /// Survival envanterindeki Ahşap El Merdivenini (SimpleWoodenLadder) 3.40m / +12° eğimle yerleştirir.
        /// </summary>
        public bool TryPlaceSimpleWoodenLadder(
            Vector3 groundPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Material? sharedMat,
            out string feedback)
        {
            if (!isCreativeMode)
            {
                if (holster == null ||
                    !holster.InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.SimpleWoodenLadder, 0, 1, ignoreSubId: true))
                {
                    feedback = "🪜 Envanterde Ahşap El Merdiveni yok! ([I] Bez Örtüde 3× Dal + 2× Bitki Lifi ile üretebilirsiniz.)";
                    return false;
                }
            }

            return TryBuildSiteRig(
                TimberSiteRigKind.SimpleWoodenLadder,
                groundPos,
                yawDeg,
                isCreativeMode,
                holster!,
                sharedMat,
                out feedback,
                materialsAlreadyConsumed: true);
        }

        /// <summary>
        /// Survival malzeme kuraliyla yeni santiye araci kurar (Yaratici Modda bedava, Survival'da gercek malzeme gerekir).
        /// </summary>
        public bool TryBuildSiteRig(
            TimberSiteRigKind kind,
            Vector3 worldPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holsterCtrl,
            Material? sharedVoxelMat,
            out string feedback,
            bool materialsAlreadyConsumed = false,
            bool isPulleyCraneKit = false,
            bool isModularScaffoldingKit = false)
        {
            if (!isCreativeMode && !materialsAlreadyConsumed && !TryConsumeRigMaterials(kind, holsterCtrl, out string missingMsg))
            {
                feedback = missingMsg;
                return false;
            }

            bool placedViaKit = isPulleyCraneKit ||
                                isModularScaffoldingKit ||
                                kind == TimberSiteRigKind.SimpleWoodenLadder ||
                                (kind == TimberSiteRigKind.WoodScaffolding &&
                                 materialsAlreadyConsumed &&
                                 holsterCtrl != null &&
                                 holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ModularScaffoldingKit);

            uint id = _nextRigId++;
            var rig = new SiteRigInstance
            {
                RigId = id,
                Kind = kind,
                Position = worldPos,
                YawDeg = yawDeg,
                BuiltFromPackagedKit = placedViaKit
            };

            GameObject root = new GameObject($"SiteRig_{kind}_{id}");
            root.transform.position = worldPos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            rig.RootGo = root;

            _meshScratch.Clear();
            switch (kind)
            {
                case TimberSiteRigKind.WoodScaffolding:
                    BuildScaffoldingMesh(_meshScratch);
                    AttachScaffoldingColliders(root.transform);
                    feedback = "🪜 Ahşap İskele (2×2×2m, üst üste istiflenebilir + 3 kenar korkuluklu) kuruldu! Üstüne tırmanıp çıkabilir, [K] ile %100 iadeyle sökebilirsiniz.";
                    break;
                case TimberSiteRigKind.ParbuckleRamp2To1:
                    BuildParbuckleRampMesh(_meshScratch);
                    rig.HoistState = TimberHoistPhysics.CreateParbuckleRamp(id, 0, 180f, 3.2f, 32f);
                    feedback = "🪵 Parbuckle 2:1 Eğik Rampa kuruldu (2 sırık + halat)! [E] ile kütük yükleyip [E Basılı Tut] ile yukarı yuvarlayın (bırakınca mandal tutar)!";
                    break;
                case TimberSiteRigKind.GinPoleHoist:
                {
                    float liftHeightM = isPulleyCraneKit ? PulleyCraneLiftHeightM : DefaultGinPoleLiftHeightM;
                    int sheaves = isPulleyCraneKit ? 6 : 4;
                    rig.MaxLiftHeightM = liftHeightM;
                    rig.IsPulleyCraneKit = isPulleyCraneKit;
                    BuildGinPoleMesh(_meshScratch, liftHeightM);
                    rig.HoistState = TimberHoistPhysics.CreateGinPole(id, 0, 180f, liftHeightM, sheaves);
                    feedback = isPulleyCraneKit
                        ? $"🏗️ Makaralı Şantiye Vinci ({liftHeightM:F1}m) kuruldu! [E] ile kiriş bağlayıp [E Basılı Tut] ile 4. kat / çatıya kadar çekin!"
                        : $"🏗️ Gin Pole Makaralı Vinç ({liftHeightM:F1}m) kuruldu! [E] ile kiriş bağlayıp [E Basılı Tut] ile 3./4. kata çekin!";
                    break;
                }
                case TimberSiteRigKind.SimpleWoodenLadder:
                    BuildSimpleWoodenLadderMesh(_meshScratch);
                    AttachSimpleLadderCollider(root.transform);
                    feedback = "🪜 Ahşap El Merdiveni (3.40m, +12° eğim) dayandı! [W]/[S] ile tırmanın (bırakınca tutunur), [Space] ile atlayın, [K] ile %100 iadeli sökün.";
                    break;
                default:
                    feedback = string.Empty;
                    break;
            }

            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Rig_{kind}_{id}");
            root.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = root.AddComponent<MeshRenderer>();
            if (sharedVoxelMat != null) mr.sharedMaterial = sharedVoxelMat;

            if (kind == TimberSiteRigKind.WoodScaffolding)
            {
                EnsureScaffoldMiniPalletBaseVisual(rig, sharedVoxelMat ?? _lastSharedVoxelMat);
            }

            _rigs.Add(rig);
            return true;
        }

        public bool HasActiveCraneInRange(Vector3 worldPos, float rangeMeters = 14.0f)
        {
            float rSq = rangeMeters * rangeMeters;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind != TimberSiteRigKind.GinPoleHoist) continue;
                float dx = rig.Position.x - worldPos.x;
                float dz = rig.Position.z - worldPos.z;
                if (dx * dx + dz * dz <= rSq)
                {
                    return true;
                }
            }
            return false;
        }

        public bool TryCycleNearestStationProfile(Vector3 playerPos, out string feedback, UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Merkezi '+' OBB raycast olmadan istasyon profili degistirilmez.
            if (playerCam == null) return false;
            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.6f);
            if (stIdx < 0) return false;
            ArchitecturalStationRecord st = StationsAndPiles.StationsSpan[stIdx];
            return StationsAndPiles.CycleStationProfile(st.Id, 1, out _, out feedback);
        }

        public bool TryGetNearestStationHudHint(Vector3 playerPos, out string hudHint, UnityEngine.Camera? playerCam = null)
        {
            hudHint = string.Empty;
            // DEC-01: Bakissiz istasyon HUD ipucu YOK; yalnizca '+' isini isabetinde gosterilir.
            if (playerCam == null) return false;
            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.6f);
            if (stIdx < 0) return false;
            ref readonly ArchitecturalStationRecord st = ref StationsAndPiles.StationsSpan[stIdx];
            string stName = SiteStationAndPileRegistry.GetStationTurkishName(st.StationType);

            if (st.StationType == ArchitecturalStationType.ConcreteMixingTrough)
            {
                ConcreteMixKind mixKind = st.ActiveConcreteMix != ConcreteMixKind.None
                    ? st.ActiveConcreteMix
                    : SiteStationAndPileRegistry.ResolveMixKindForOutput(st.ActiveOutputId);
                if (mixKind == ConcreteMixKind.None) mixKind = ConcreteMixKind.StructuralC25;
                string shortMix = mixKind switch
                {
                    ConcreteMixKind.Grobeton => "Grobeton 1:3:6",
                    ConcreteMixKind.RomanPozzolana => "Roma Puzolan 1:1.5:3",
                    ConcreteMixKind.HydraulicResonanceC40 => "Hidrolik C40 1:1.5:2",
                    _ => "Yapısal C25 1:2:3"
                };
                if (st.IsSolidifiedExpiredBatch)
                {
                    hudHint = "🧱 Beton Teknesi [DONMUŞ — Pot-Life Doldu!] — [E] Temizle | [R] Karışım | [K] Sök";
                    return true;
                }
                if (st.ReadyOutputCount > 0)
                {
                    int mins = Mathf.FloorToInt(st.PotLifeRemainingSec / 60f);
                    int secs = Mathf.FloorToInt(st.PotLifeRemainingSec % 60f);
                    hudHint = $"🪣 Beton Teknesi [{shortMix}] HAZIR:{st.ReadyOutputCount} Pot-Life {mins:D2}:{secs:D2} — [E] Al | [R] Karışım";
                    return true;
                }
                hudHint = $"🪣 Beton Teknesi [{shortMix}] (Ham:{st.LoadedRawCount}) — [E] Karıştır | [Shift+E]/[R] 4 Karışım | [K] Sök";
                return true;
            }

            if (st.StationType == ArchitecturalStationType.MortarSlakingTrough)
            {
                string slkOut = st.ActiveOutputId == PrimitiveCraftOutputId.SlakedLimePaste ? "Sönmüş Kireç" : "Kireç Harcı";
                hudHint = st.ReadyOutputCount > 0
                    ? $"💨 Kireç Teknesi [{slkOut}] HAZIR:{st.ReadyOutputCount}× — [E] Al | [Shift+E]/[R] Tarif | [K] Sök"
                    : $"💨 Kireç Teknesi [{slkOut}] (Ham:{st.LoadedRawCount}) — [E] CaO+Su Söndür | [Shift+E]/[R] Tarif | [K] Sök";
                return true;
            }

            if (st.StationType == ArchitecturalStationType.HandQuernStone)
            {
                string qOut = st.ActiveOutputId == PrimitiveCraftOutputId.PortlandCementBag ? "Portland Çimento" : "Kırık Agrega";
                hudHint = st.ReadyOutputCount > 0
                    ? $"🪨 El Değirmeni [{qOut}] HAZIR:{st.ReadyOutputCount}× — [E] Al | [Shift+E]/[R] Tarif | [K] Sök"
                    : $"🪨 El Değirmeni [{qOut}] (Ham:{st.LoadedRawCount} {st.CurrentToolStrikes}/3) — [E] Öğüt | [Shift+E]/[R] Tarif | [K] Sök";
                return true;
            }

            string outName = st.ActiveOutputId.ToString();
            hudHint = st.ReadyOutputCount > 0
                ? $"🏭 {stName} [{outName}] HAZIR: {st.ReadyOutputCount}× — [E] Topla | [Shift+E]/[R] Tarif Değiştir | [K] Sök"
                : $"🏭 {stName} [{outName}] (Ham:{st.LoadedRawCount} Yakıt:{st.FuelCount} {st.CurrentTempCelsius:0}°C) — [E] Yükle/İşle | [Shift+E]/[R] Tarif | [K] Sök";
            return true;
        }

        public bool TryDismantleNearestRigKeyK(
            Vector3 playerPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Kamera '+' OBB raycast olmadan [K] ile hicbir vinc/iskele/istasyon sokulmez!
            if (playerCam == null) return false;
            int idx = FindAimedRig(playerPos, playerCam, 3.8f);
            if (idx < 0)
            {
                return TryDismantleNearestStationKeyK(playerPos, holsterCtrl, miningCtrl, out feedback, playerCam);
            }
            SiteRigInstance rig = _rigs[idx];
            if (!holsterCtrl.IsCreativeMode &&
                rig.PayloadKind != HoistPayloadKind.None &&
                rig.PayloadKind != HoistPayloadKind.TimberLog &&
                rig.LoadedItemCount > 0 &&
                rig.LoadedItemKind != 0)
            {
                DeliverItemOrExternalFallback(
                    holsterCtrl, miningCtrl, (InventoryItemKind)rig.LoadedItemKind, rig.LoadedItemSubId,
                    rig.LoadedItemCount, rig.Position, default, out _);
            }
            if (!holsterCtrl.IsCreativeMode && rig.Kind == TimberSiteRigKind.WoodScaffolding)
            {
                if (rig.MiniBrickCount > 0)
                {
                    DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.FiredBrick, 0, rig.MiniBrickCount, rig.Position, default, out _);
                    rig.MiniBrickCount = 0;
                }
                if (rig.MiniMortarCount > 0)
                {
                    DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.MortarBucket, 0, rig.MiniMortarCount, rig.Position, default, out _);
                    rig.MiniMortarCount = 0;
                }
            }
            RefundRigMaterials(rig, holsterCtrl, miningCtrl, this);
            if (rig.HoistedLogGo != null) UnityEngine.Object.Destroy(rig.HoistedLogGo);
            if (rig.RootGo != null) UnityEngine.Object.Destroy(rig.RootGo);
            _rigs.RemoveAt(idx);
            IsHoldingOnLadder = false;
            feedback = $"♻️ {rig.Kind} [K] ile %100 malzeme iadesiyle söküldü!";
            return true;
        }

        private bool TryDismantleNearestStationKeyK(
            Vector3 playerPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            if (playerCam == null) return false;
            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.6f);
            if (stIdx < 0)
            {
                // DEC-01: SiteTarpaulinShed ve SiteBrazier [K] sokumu yalnizca merkezi '+' OBB isabetiyle!
                uint bestShedId = FindAimedTarpaulinShedId(playerCam, 3.8f, out Vector3 shedPos);
                if (bestShedId != 0u && TryRemoveSiteTarpaulinShed(bestShedId))
                {
                    DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.SiteTarpaulinShed, 0, 1, shedPos, default, out string ch);
                    feedback = $"♻️ Şantiye Branda Sundurması [K] ile söküldü -> {ch}!";
                    return true;
                }

                uint bestBzId = FindAimedSiteBrazierId(playerCam, 3.6f, out Vector3 bzPos);
                if (bestBzId != 0u && TryRemoveSiteBrazier(bestBzId))
                {
                    DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.SiteBrazier, 0, 1, bzPos, default, out string ch);
                    feedback = $"♻️ Şantiye Mangalı [K] ile söküldü -> {ch}!";
                    return true;
                }
                return false;
            }

            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            ArchitecturalStationRecord st = span[stIdx];
            if (!StationsAndPiles.TryRemoveArchitecturalStation(st.Id, out ArchitecturalStationType removedType))
            {
                return false;
            }

            if (_stationVisuals[stIdx] != null)
            {
                UnityEngine.Object.Destroy(_stationVisuals[stIdx]);
                _stationVisuals[stIdx] = null;
            }

            if (holsterCtrl != null && holsterCtrl.InventoryUi != null)
            {
                Vector3 stPos = new Vector3(st.Position.X, st.Position.Y, st.Position.Z);
                switch (removedType)
                {
                    case ArchitecturalStationType.MasonryKiln:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Stone, 4, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.MasonsChiselTable:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Stone, 2, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.GlassPotFurnace:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.FiredBrick, 0, 4, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.SteelRebarBench:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.WroughtIronBar, 0, 2, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.HandQuernStone:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.HandQuernStone, 0, 1, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.ConcreteMixingTrough:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.ConcreteMixingTrough, 0, 1, stPos, default, out _);
                        break;
                    case ArchitecturalStationType.MortarSlakingTrough:
                        DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, InventoryItemKind.MortarSlakingTrough, 0, 1, stPos, default, out _);
                        break;
                }
            }

            feedback = $"♻️ {SiteStationAndPileRegistry.GetStationTurkishName(removedType)} [K] ile %100 malzeme iadesiyle söküldü!";
            return true;
        }

        /// <summary>
        /// [E] ile Rampa veya Gin Pole'a kütük yükler / halat çekerek 3B yukarı kaldırır;
        /// yakınında MasonryKiln / MasonsChiselTable / Cam Ocağı / Çelik Tezgâhı varsa profil seçer, yükler, yakar, işler ve ürün alır!
        /// </summary>
        public bool TryInteractWithRig(
            Vector3 playerPos,
            bool shiftHeld,
            bool eHeldContinuous,
            float dt,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Material? sharedVoxelMat,
            Stage1LogArchCartController? logCartCtrl,
            Stage1StructuralCollapseBridge? collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Kamera '+' OBB raycast olmadan hicbir santiye duzenegi/istasyonu/paleti etkilesime girmez.
            if (playerCam == null) return false;

            if (!eHeldContinuous &&
                (holsterCtrl.PhysicalCarry.IsCarrying || (holsterCtrl.IsCreativeMode && shiftHeld)) &&
                TryDepositFromHolsterCarryIntoNearestPallet(playerPos, holsterCtrl, shiftHeld, sharedVoxelMat, out feedback, playerCam))
            {
                return true;
            }
            // Not: U4 etkilesimi Stage1InteractivePlayController'da PlayerCamera ile dogrudan cagrildigindan burada Camera.main kullanilmaz.

            int idx = FindAimedRig(playerPos, playerCam, 3.8f);
            if (idx < 0)
            {
                if (!eHeldContinuous &&
                    TryInteractWithNearestStation(playerPos, shiftHeld, holsterCtrl, miningCtrl, out feedback, playerCam))
                {
                    return true;
                }
                return false;
            }

            SiteRigInstance rig = _rigs[idx];
            if (rig.Kind == TimberSiteRigKind.WoodScaffolding || rig.Kind == TimberSiteRigKind.SimpleWoodenLadder)
            {
                if (!eHeldContinuous &&
                    TryInteractWithNearestStation(playerPos, shiftHeld, holsterCtrl, miningCtrl, out feedback, playerCam))
                {
                    return true;
                }
                return false;
            }

            // Rampa veya Gin Pole'a GERCEK kutuk veya coklu santiye yuku baglama
            if (!rig.HasLoadedPayload)
            {
                if (eHeldContinuous) return false;

                if (rig.Kind == TimberSiteRigKind.GinPoleHoist)
                {
                    VisualInventorySlot heldPayload = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                    if (!heldPayload.IsEmpty && TryResolveHoistPayloadSpec(heldPayload.Kind, out HoistPayloadKind payloadKind, out int maxBatch, out byte payloadMat))
                    {
                        int desiredBatch = shiftHeld ? maxBatch : Math.Min(maxBatch, Math.Max(1, heldPayload.Count));
                        int loadCount = holsterCtrl.IsCreativeMode ? maxBatch : Math.Min(desiredBatch, heldPayload.Count);
                        if (loadCount > 0 && (holsterCtrl.IsCreativeMode || holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(loadCount)))
                        {
                            float payloadLiftHeightM = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                            int payloadSheaves = rig.IsPulleyCraneKit ? 6 : 4;
                            float massKg = HoistPayloadCatalog.EstimatePayloadMassKg(payloadKind, loadCount);
                            rig.HasLoadedLog = false;
                            rig.PayloadKind = payloadKind;
                            rig.LoadedItemKind = (byte)heldPayload.Kind;
                            rig.LoadedItemSubId = heldPayload.SubId;
                            rig.LoadedItemCount = loadCount;
                            rig.LoadedMaterialId = payloadMat;
                            rig.HoistState = TimberHoistPhysics.CreateGinPole(rig.RigId, 0, massKg, payloadLiftHeightM, payloadSheaves);
                            SpawnHoistedPayloadVisual(rig, sharedVoxelMat, payloadKind, payloadMat);
                            string rigLabel = rig.IsPulleyCraneKit ? "Şantiye Vinci" : "Gin Pole";
                            feedback = $"🏗️ {loadCount}× {HoistPayloadCatalog.GetTurkishLabel(payloadKind)} {rigLabel} sepetine yüklendi ({payloadLiftHeightM:F1}m)! [E Basılı Tut] ile yukarı çekin.";
                            return true;
                        }
                    }
                }

                float realLen = 0f;
                float realDiam = 0.42f;
                byte realMat = MaterialIdCatalog.OakWood;
                bool acquiredRealLog = false;

                if (logCartCtrl != null && logCartCtrl.TryConsumeBoundLogForPlacement(out float cLen, out float cDiam, out byte cMat))
                {
                    realLen = cLen;
                    realDiam = cDiam;
                    realMat = cMat;
                    acquiredRealLog = true;
                }
                else if (collapseBridge != null && collapseBridge.TryPeekFallenTreeLogForCartExact(rig.Position, 6.0f, out int fIdx, out byte fMat, out _, out float fExactLen, out float fDiam, out _))
                {
                    collapseBridge.CommitDetachFallenTreeLogForCart(fIdx);
                    realLen = fExactLen;
                    realDiam = fDiam;
                    realMat = fMat;
                    acquiredRealLog = true;
                }
                else if (rigidTimberBridge != null && rigidTimberBridge.TryPeekFallenPieceForCartExact(rig.Position, 6.0f, out int rIdx, out byte rMat, out _, out float rExactLen, out float rDiam, out _))
                {
                    rigidTimberBridge.CommitDetachFallenPieceForCart(rIdx);
                    realLen = rExactLen;
                    realDiam = rDiam;
                    realMat = rMat;
                    acquiredRealLog = true;
                }
                else if (holsterCtrl != null && holsterCtrl.IsCreativeMode)
                {
                    realLen = 4.4f;
                    realDiam = 0.44f;
                    realMat = MaterialIdCatalog.OakWood;
                    acquiredRealLog = true;
                }

                if (!acquiredRealLog)
                {
                    feedback = "⚠️ Önce Kütük El Arabasıyla (veya devrik ağaçtan) rampanın/vincin 5m yakınına gerçek bir kütük getirin!";
                    return true;
                }

                rig.HasLoadedLog = true;
                rig.PayloadKind = HoistPayloadKind.TimberLog;
                rig.LoadedItemKind = (byte)InventoryItemKind.LogDebarked;
                rig.LoadedItemSubId = 0;
                rig.LoadedItemCount = 1;
                rig.LoadedMaterialId = realMat != 0 ? realMat : MaterialIdCatalog.OakWood;
                rig.LoadedLogLengthM = Mathf.Clamp(realLen, 1.5f, 14.0f);
                rig.LoadedLogDiamM = Mathf.Clamp(realDiam, 0.34f, 0.56f);
                rig.LoadedWoodMat = realMat != 0 ? realMat : MaterialIdCatalog.OakWood;
                float estMassKg = rig.LoadedLogLengthM * 24f;
                float liftHeightM = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                int sheaves = rig.IsPulleyCraneKit ? 6 : 4;
                rig.HoistState = rig.Kind == TimberSiteRigKind.ParbuckleRamp2To1
                    ? TimberHoistPhysics.CreateParbuckleRamp(rig.RigId, 0, estMassKg, 3.2f, 30f)
                    : TimberHoistPhysics.CreateGinPole(rig.RigId, 0, estMassKg, liftHeightM, sheaves);
                SpawnHoistedLogVisual(rig, sharedVoxelMat);
                feedback = rig.Kind == TimberSiteRigKind.ParbuckleRamp2To1
                    ? $"🪢 Gerçek kütük ({rig.LoadedLogLengthM:F2}m) Parbuckle 2:1 rampasına sarıldı! [E Basılı Tut] ile 2. kata yuvarlayın (bırakınca mandal tutar)."
                    : $"🪢 Gerçek kütük ({rig.LoadedLogLengthM:F2}m) {(rig.IsPulleyCraneKit ? "Şantiye Vinci" : "Gin Pole")} kancasına bağlandı ({liftHeightM:F1}m)! [E Basılı Tut] ile üst kata çekin.";
                return true;
            }

            if (eHeldContinuous && rig.HoistState.IsCompleted == 0)
            {
                float prevProg = rig.HoistState.ProgressM;
                TimberHoistPhysics.StepHoist(ref rig.HoistState, pullInput01: 1.0f, dt: Mathf.Max(0.016f, dt));
                UpdateHoistedLogTransform(rig);
                if (rig.HoistState.IsCompleted == 0 && rig.HoistState.ProgressM <= prevProg + 1e-5f)
                {
                    feedback = $"⚠️ Bu kütük ({rig.LoadedLogLengthM:F1}m, {rig.HoistState.LogMassKg:0}kg) bu rampa için çok ağır! Daha kısa kesin veya 4 makaralı Gin Pole Vinç kullanın.";
                    return true;
                }
                float pct = Mathf.Clamp01(rig.HoistState.ProgressM / Mathf.Max(0.1f, rig.HoistState.RampLengthM)) * 100f;
                if (rig.HoistState.IsCompleted != 0)
                {
                    feedback = rig.PayloadKind != HoistPayloadKind.None && rig.PayloadKind != HoistPayloadKind.TimberLog
                        ? $"✅ {rig.LoadedItemCount}× {HoistPayloadCatalog.GetTurkishLabel(rig.PayloadKind)} üst kata ulaştı! [E] ile teslim alın."
                        : "✅ Kütük üst kata ulaştı ve mandalla kilitlendi! Üst kata çıkıp doğrudan oluğa sürebilir veya [E] ile döşemeye indirebilirsiniz.";
                }
                else
                {
                    feedback = $"🪢 Halat çekiliyor... %{pct:0} ({rig.HoistState.ProgressM:F1}m / {rig.HoistState.RampLengthM:F1}m | Gerilim: {rig.HoistState.RopeTensionN:0} N)";
                }
                return true;
            }

            if (rig.HoistState.IsCompleted != 0)
            {
                if (rig.PayloadKind != HoistPayloadKind.None && rig.PayloadKind != HoistPayloadKind.TimberLog)
                {
                    InventoryItemKind itemKind = (InventoryItemKind)rig.LoadedItemKind;
                    byte subId = rig.LoadedItemSubId;
                    int deliverCount = Math.Max(1, rig.LoadedItemCount);
                    HoistPayloadKind deliveredKind = rig.PayloadKind;

                    rig.HasLoadedLog = false;
                    rig.PayloadKind = HoistPayloadKind.None;
                    rig.LoadedItemCount = 0;
                    if (rig.HoistedLogGo != null)
                    {
                        UnityEngine.Object.Destroy(rig.HoistedLogGo);
                        rig.HoistedLogGo = null;
                    }

                    int delivered = DeliverItemOrExternalFallback(holsterCtrl, miningCtrl, itemKind, subId, deliverCount, rig.Position + Vector3.up * 1.2f, default, out string ch);
                    feedback = $"📦 {delivered}× {HoistPayloadCatalog.GetTurkishLabel(deliveredKind)} üst katta vinç sepetinden teslim edildi ({ch})!";
                    return true;
                }

                // Eger oyuncu tepede mandalli bekleyen kutugu [E] ile cozmek isterse ust kat dosemesinin ustune gercek kutuk olarak indirir!
                // (Veya oyuncu dogrudan 2./3. kata cikip iki oluklu direk arasina [Sol Tik] yaparsa dogrudan askidan alip oluga surer!)
                rig.HasLoadedLog = false;
                rig.PayloadKind = HoistPayloadKind.None;
                rig.LoadedItemCount = 0;
                if (rig.HoistedLogGo != null)
                {
                    UnityEngine.Object.Destroy(rig.HoistedLogGo);
                    rig.HoistedLogGo = null;
                }

                Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                float liftTopM = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                float topY = rig.Kind == TimberSiteRigKind.ParbuckleRamp2To1 ? 3.35f : (liftTopM + 0.25f);
                float fwdOff = rig.Kind == TimberSiteRigKind.ParbuckleRamp2To1 ? 1.85f : 1.35f;
                Vector3 deliverPos = rig.Position + rot * new Vector3(0f, topY, fwdOff);
                if (rigidTimberBridge != null)
                {
                    deliverPos.y = Mathf.Max(deliverPos.y, rigidTimberBridge.ResolveSupportingSurfaceY(deliverPos.x, deliverPos.z, deliverPos.y + 1.0f) + 0.35f);
                }

                if (collapseBridge != null)
                {
                    Vector3 logDir = rot * Vector3.right;
                    collapseBridge.SpawnExactLengthFallenLog(deliverPos, logDir, rig.LoadedWoodMat, rig.LoadedLogLengthM, rig.LoadedLogDiamM, sharedVoxelMat);
                    feedback = $"🏗️ Kütük ({rig.LoadedLogLengthM:F2}m) üst kat döşemesine indirildi! ([E] Omuzla veya doğrudan rampa tepesindeyken oluğa [Sol Tık] sürebilirsiniz)";
                }
                else
                {
                    holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.LogDebarked, rig.LoadedWoodMat, 2, miningCtrl);
                    feedback = "🪵 Üst kata çıkarılan kiriş teslim alındı!";
                }
                return true;
            }

            return false;
        }

        /// <summary>
        /// Ust uste istiflenmis ahsap iskele platformlarinin (2.04m / 4.08m / 6.12m / 8.16m+) ustunde yurume,
        /// 3 kenar korkuluk sinirlamasi ve hem iskele hem ahsap el merdiveninde tutunmali kesintisiz tirmanma (0 B GC).
        /// </summary>
        public void ResolvePlayerScaffoldCollision(
            Transform playerTransform,
            float playerRadius,
            ref float verticalVelocity,
            ref byte isGroundedFlag)
        {
            Vector3 pPos = playerTransform.position;
            bool wHeld = Input.GetKey(KeyCode.W);
            bool sHeld = Input.GetKey(KeyCode.S);
            bool spaceDown = Input.GetKeyDown(KeyCode.Space);

            bool onAnyLadder = false;
            bool onSimpleLadder = false;
            float maxLadderCeilingY = float.NegativeInfinity;
            float minLadderFloorY = float.PositiveInfinity;
            float simpleLadderCeilingY = float.NegativeInfinity;
            float simpleLadderLocalZ = 0f;
            Vector3 simpleLadderForward = Vector3.forward;

            bool foundPlatform = false;
            float bestPlatformY = float.NegativeInfinity;
            int bestPlatformIdx = -1;
            Quaternion bestPlatformRot = Quaternion.identity;
            Quaternion bestPlatformInvRot = Quaternion.identity;

            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind == TimberSiteRigKind.SimpleWoodenLadder)
                {
                    Quaternion rigRot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                    Quaternion invRot = Quaternion.Inverse(rigRot);
                    Vector3 local = invRot * (pPos - rig.Position);

                    if (local.y >= -0.22f && local.y <= 3.45f)
                    {
                        float t = Mathf.Clamp01(local.y / 3.3257f);
                        float ladderFaceZ = Mathf.Lerp(-0.35f, 0.36f, t);
                        if (Mathf.Abs(local.x) <= 0.48f + playerRadius &&
                            local.z >= ladderFaceZ - 0.58f && local.z <= ladderFaceZ + 0.48f)
                        {
                            float rigFloorY = rig.Position.y;
                            float rigCeilY = rig.Position.y + 3.35f;
                            onAnyLadder = true;
                            onSimpleLadder = true;
                            if (rigCeilY > maxLadderCeilingY) maxLadderCeilingY = rigCeilY;
                            if (rigFloorY < minLadderFloorY) minLadderFloorY = rigFloorY;
                            if (rigCeilY > simpleLadderCeilingY)
                            {
                                simpleLadderCeilingY = rigCeilY;
                                simpleLadderLocalZ = local.z;
                                simpleLadderForward = rigRot * Vector3.forward;
                            }
                        }
                    }
                    continue;
                }

                if (rig.Kind != TimberSiteRigKind.WoodScaffolding) continue;

                Quaternion scafRot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                Quaternion scafInvRot = Quaternion.Inverse(scafRot);
                Vector3 scafLocal = scafInvRot * (pPos - rig.Position);

                if (Mathf.Abs(scafLocal.x) > 1.08f + playerRadius || Mathf.Abs(scafLocal.z) > 1.08f + playerRadius)
                    continue;

                float rigTopY = rig.Position.y + ScaffoldPlatformHeightM;

                // 1) Entegre on merdiven seridi (z: -1.32..-0.62, y: -0.22..2.16m) -> ust uste iskelelerde
                // alt iskele platformu ust iskele merdivenine gecisi engellemez!
                if (Mathf.Abs(scafLocal.x) <= 0.75f + playerRadius &&
                    scafLocal.z <= -0.62f && scafLocal.z >= -1.32f &&
                    scafLocal.y >= -0.22f && scafLocal.y <= ScaffoldPlatformHeightM + 0.12f)
                {
                    onAnyLadder = true;
                    if (rigTopY > maxLadderCeilingY) maxLadderCeilingY = rigTopY;
                    if (rig.Position.y < minLadderFloorY) minLadderFloorY = rig.Position.y;
                }

                // 2) Ust yurunebilir platform (y = +2.04m, 2x2m)
                if (scafLocal.y >= 1.62f && scafLocal.y <= 2.18f && verticalVelocity <= 0.65f)
                {
                    if (!foundPlatform || rigTopY > bestPlatformY)
                    {
                        foundPlatform = true;
                        bestPlatformY = rigTopY;
                        bestPlatformIdx = i;
                        bestPlatformRot = scafRot;
                        bestPlatformInvRot = scafInvRot;
                    }
                }
            }

            if (ActiveArchLadderCount > 0)
            {
                for (int i = 0; i < _archLadders.Length; i++)
                {
                    if (!_archLadders[i].IsActive) continue;
                    ref readonly ArchitectLadderVolume lv = ref _archLadders[i];
                    Quaternion lvRot = Quaternion.Euler(0f, lv.YawDeg, 0f);
                    Vector3 local = Quaternion.Inverse(lvRot) * (pPos - lv.BaseWorldPos);
                    if (local.y >= -0.20f && local.y <= lv.HeightM + 0.15f &&
                        Mathf.Abs(local.x) <= 0.46f + playerRadius &&
                        Mathf.Abs(local.z) <= 0.56f + playerRadius)
                    {
                        float rigFloorY = lv.BaseWorldPos.y;
                        float rigCeilY = lv.BaseWorldPos.y + lv.HeightM;
                        onAnyLadder = true;
                        onSimpleLadder = true;
                        if (rigCeilY > maxLadderCeilingY) maxLadderCeilingY = rigCeilY;
                        if (rigFloorY < minLadderFloorY) minLadderFloorY = rigFloorY;
                        if (rigCeilY > simpleLadderCeilingY)
                        {
                            simpleLadderCeilingY = rigCeilY;
                            simpleLadderLocalZ = local.z;
                            simpleLadderForward = lvRot * Vector3.forward;
                        }
                    }
                }
            }

            if (onAnyLadder)
            {
                if (spaceDown)
                {
                    IsHoldingOnLadder = false;
                    verticalVelocity = 5.4f;
                    isGroundedFlag = 0;
                    return;
                }

                if (wHeld)
                {
                    pPos.y = Mathf.Min(maxLadderCeilingY, pPos.y + 3.2f * Time.deltaTime);
                    if (onSimpleLadder && pPos.y >= simpleLadderCeilingY - 0.12f && simpleLadderLocalZ < 0.72f)
                    {
                        pPos += simpleLadderForward * (2.2f * Time.deltaTime);
                        pPos.y = Mathf.Max(pPos.y, simpleLadderCeilingY + 0.02f);
                    }
                    verticalVelocity = 0f;
                    isGroundedFlag = 1;
                    IsHoldingOnLadder = true;
                    _heldLadderY = pPos.y;
                    playerTransform.position = pPos;
                    return;
                }

                if (sHeld)
                {
                    pPos.y = Mathf.Max(minLadderFloorY, pPos.y - 3.0f * Time.deltaTime);
                    verticalVelocity = 0f;
                    isGroundedFlag = 1;
                    IsHoldingOnLadder = pPos.y > minLadderFloorY + 0.05f;
                    _heldLadderY = pPos.y;
                    playerTransform.position = pPos;
                    return;
                }

                if (IsHoldingOnLadder ||
                    (verticalVelocity <= 0.65f &&
                     pPos.y > minLadderFloorY + 0.08f &&
                     pPos.y <= maxLadderCeilingY + 0.05f))
                {
                    if (IsHoldingOnLadder && Mathf.Abs(pPos.y - _heldLadderY) < 0.20f)
                    {
                        pPos.y = _heldLadderY;
                    }
                    else
                    {
                        _heldLadderY = pPos.y;
                    }
                    verticalVelocity = 0f;
                    isGroundedFlag = 1;
                    IsHoldingOnLadder = true;
                    playerTransform.position = pPos;
                    return;
                }

                IsHoldingOnLadder = false;
            }
            else
            {
                IsHoldingOnLadder = false;
            }

            if (foundPlatform && bestPlatformIdx >= 0)
            {
                SiteRigInstance bestRig = _rigs[bestPlatformIdx];
                Vector3 local = bestPlatformInvRot * (pPos - bestRig.Position);
                if (local.z > -0.95f && local.z < 1.08f && Mathf.Abs(local.x) < 1.08f)
                {
                    local.x = Mathf.Clamp(local.x, -0.86f, 0.86f);
                    local.z = Mathf.Min(local.z, 0.86f);
                    Vector3 clampedWorld = bestRig.Position + bestPlatformRot * local;
                    pPos.x = clampedWorld.x;
                    pPos.z = clampedWorld.z;
                }
                pPos.y = bestPlatformY;
                verticalVelocity = 0f;
                isGroundedFlag = 1;
                playerTransform.position = pPos;
            }
        }

        private int FindAimedRig(Vector3 playerPos, UnityEngine.Camera? cam, float maxDist)
        {
            if (cam == null || _rigs.Count == 0) return -1;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            int best = -1;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            for (int i = 0; i < _rigs.Count; i++)
            {
                ResolveSiteRigObb(_rigs[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    best = i;
                }
            }
            return best;
        }

        private int FindAimedStationIndex(Vector3 playerPos, UnityEngine.Camera? cam, float maxDist)
        {
            if (cam == null) return -1;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            int best = -1;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly ArchitecturalStationRecord st = ref span[i];
                if (!st.IsActive) continue;
                ResolveSiteStationObb(in st, out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    best = i;
                }
            }
            return best;
        }

        private uint FindAimedTarpaulinShedId(UnityEngine.Camera? cam, float maxDist, out Vector3 shedPos)
        {
            shedPos = Vector3.zero;
            if (cam == null) return 0u;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            ReadOnlySpan<SiteTarpaulinShedRecord> sheds = StationsAndPiles.TarpaulinShedsSpan;
            uint bestId = 0u;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            for (int i = 0; i < sheds.Length; i++)
            {
                if (!sheds[i].IsActive) continue;
                ResolveTarpaulinShedObb(in sheds[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestId = sheds[i].Id;
                    shedPos = new Vector3(sheds[i].Position.X, sheds[i].Position.Y, sheds[i].Position.Z);
                }
            }
            return bestId;
        }

        private uint FindAimedSiteBrazierId(UnityEngine.Camera? cam, float maxDist, out Vector3 brazierPos)
        {
            brazierPos = Vector3.zero;
            if (cam == null) return 0u;
            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            ReadOnlySpan<SiteBrazierRecord> braziers = StationsAndPiles.SiteBraziersSpan;
            uint bestId = 0u;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDist);
            for (int i = 0; i < braziers.Length; i++)
            {
                if (!braziers[i].IsActive) continue;
                ResolveSiteBrazierObb(in braziers[i], out Vector3 c, out Quaternion r, out Vector3 h);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, c, r, h, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestId = braziers[i].Id;
                    brazierPos = new Vector3(braziers[i].Position.X, braziers[i].Position.Y, braziers[i].Position.Z);
                }
            }
            return bestId;
        }

        private static bool TryResolveHoistPayloadSpec(
            InventoryItemKind kind,
            out HoistPayloadKind payloadKind,
            out int maxBatch,
            out byte materialId)
        {
            switch (kind)
            {
                case InventoryItemKind.FreshConcreteBucket:
                    payloadKind = HoistPayloadKind.ConcreteBucketBatch;
                    maxBatch = 8;
                    materialId = MaterialIdCatalog.WetPortlandConcrete;
                    return true;
                case InventoryItemKind.FiredBrick:
                    payloadKind = HoistPayloadKind.MasonryPallet;
                    maxBatch = 16;
                    materialId = MaterialIdCatalog.FiredClayBrick;
                    return true;
                case InventoryItemKind.AshlarBlock:
                    payloadKind = HoistPayloadKind.MasonryPallet;
                    maxBatch = 16;
                    materialId = MaterialIdCatalog.CutAshlarStone;
                    return true;
                case InventoryItemKind.RoofTile:
                    payloadKind = HoistPayloadKind.MasonryPallet;
                    maxBatch = 16;
                    materialId = MaterialIdCatalog.RoofClayTile;
                    return true;
                case InventoryItemKind.SteelRebarBundle:
                    payloadKind = HoistPayloadKind.RebarBundle;
                    maxBatch = 4;
                    materialId = MaterialIdCatalog.SteelRebarMesh;
                    return true;
                case InventoryItemKind.SteelHBeamColumn:
                case InventoryItemKind.SteelXBraceAndDeck:
                    payloadKind = HoistPayloadKind.SteelBeam;
                    maxBatch = 4;
                    materialId = MaterialIdCatalog.StructuralSteelHBeam;
                    return true;
                default:
                    payloadKind = HoistPayloadKind.None;
                    maxBatch = 0;
                    materialId = 0;
                    return false;
            }
        }

        private void SpawnHoistedPayloadVisual(SiteRigInstance rig, Material? sharedMat, HoistPayloadKind payloadKind, byte payloadMat)
        {
            if (rig.HoistedLogGo != null) UnityEngine.Object.Destroy(rig.HoistedLogGo);
            GameObject go = new GameObject($"HoistedPayload_{payloadKind}_{rig.RigId}");
            if (rig.RootGo != null) go.transform.SetParent(rig.RootGo.transform, false);

            _meshScratch.Clear();
            switch (payloadKind)
            {
                case HoistPayloadKind.ConcreteBucketBatch:
                    EmitBox(_meshScratch, new Vector3(-0.42f, -0.25f, -0.42f), new Vector3(0.42f, 0.25f, 0.42f), MaterialIdCatalog.Steel);
                    EmitBox(_meshScratch, new Vector3(-0.34f, 0.05f, -0.34f), new Vector3(0.34f, 0.30f, 0.34f), payloadMat);
                    break;
                case HoistPayloadKind.MasonryPallet:
                    EmitBox(_meshScratch, new Vector3(-0.55f, -0.24f, -0.55f), new Vector3(0.55f, -0.14f, 0.55f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.48f, -0.14f, -0.48f), new Vector3(0.48f, 0.36f, 0.48f), payloadMat);
                    break;
                case HoistPayloadKind.RebarBundle:
                    EmitBox(_meshScratch, new Vector3(-1.45f, -0.14f, -0.14f), new Vector3(1.45f, 0.14f, 0.14f), MaterialIdCatalog.SteelRebarMesh);
                    break;
                case HoistPayloadKind.SteelBeam:
                    EmitBox(_meshScratch, new Vector3(-1.80f, -0.18f, -0.18f), new Vector3(1.80f, 0.18f, 0.18f), MaterialIdCatalog.StructuralSteelHBeam);
                    break;
                default:
                    EmitBox(_meshScratch, new Vector3(-2.1f, -0.22f, -0.22f), new Vector3(2.1f, 0.22f, 0.22f), MaterialIdCatalog.OakWood);
                    break;
            }

            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_HoistedPayload_{rig.RigId}");
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;

            rig.HoistedLogGo = go;
            UpdateHoistedLogTransform(rig);
        }

        private void SpawnHoistedLogVisual(SiteRigInstance rig, Material? sharedMat)
        {
            if (rig.HoistedLogGo != null) UnityEngine.Object.Destroy(rig.HoistedLogGo);
            GameObject go = new GameObject($"HoistedLog_{rig.RigId}");
            if (rig.RootGo != null) go.transform.SetParent(rig.RootGo.transform, false);

            _meshScratch.Clear();
            EmitBox(_meshScratch, new Vector3(-2.1f, -0.22f, -0.22f), new Vector3(2.1f, 0.22f, 0.22f), MaterialIdCatalog.OakWood);
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_HoistedLog_{rig.RigId}");
            go.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;

            rig.HoistedLogGo = go;
            UpdateHoistedLogTransform(rig);
        }

        private static void UpdateHoistedLogTransform(SiteRigInstance rig)
        {
            if (rig.HoistedLogGo == null) return;
            float t = Mathf.Clamp01(rig.HoistState.ProgressM / Mathf.Max(0.1f, rig.HoistState.RampLengthM));
            if (rig.Kind == TimberSiteRigKind.ParbuckleRamp2To1)
            {
                // Egik 2 sirik uzerinde (z: -2.4 -> +1.8, y: 0.35 -> 3.35) yuvarlanarak cikar!
                float z = Mathf.Lerp(-2.4f, 1.8f, t);
                float y = Mathf.Lerp(0.38f, 3.40f, t);
                rig.HoistedLogGo.transform.localPosition = new Vector3(0f, y, z);
                rig.HoistedLogGo.transform.localRotation = Quaternion.Euler(t * 720f, 0f, 0f);
            }
            else
            {
                // Gin Pole / Makarali Vinc: dikey olarak 0.45m -> MaxLiftHeightM (10.5m / 14.0m) yukari ceker!
                float maxLiftM = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                rig.HoistedLogGo.transform.localPosition = new Vector3(0f, Mathf.Lerp(0.45f, maxLiftM, t), 0.75f);
                rig.HoistedLogGo.transform.localRotation = Quaternion.identity;
            }
        }

        private static bool TryConsumeRigMaterials(TimberSiteRigKind kind, Stage1HolsterAndBackpackController holster, out string missing)
        {
            missing = string.Empty;
            var ui = holster.InventoryUi;
            if (kind == TimberSiteRigKind.SimpleWoodenLadder)
            {
                if (!ui.TryConsumeItemFromInventory(InventoryItemKind.SimpleWoodenLadder, 0, 1, ignoreSubId: true))
                {
                    missing = "🪜 Envanterde Ahşap El Merdiveni yok! ([I] Bez Örtüde 3× Dal + 2× Bitki Lifi ile üretebilirsiniz.)";
                    return false;
                }
                return true;
            }
            if (kind == TimberSiteRigKind.WoodScaffolding)
            {
                if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 4))
                {
                    missing = "🪜 Ahşap İskele için en az 4x Dal/Sırık (+ 2x Kalas + 2x Lif) gerekir!";
                    return false;
                }
                ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 2);
                return true;
            }
            if (kind == TimberSiteRigKind.ParbuckleRamp2To1)
            {
                if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2))
                {
                    missing = "🪢 Parbuckle 2:1 Rampa için en az 2x Uzun Sırık + 2x Lif Halat gerekir!";
                    return false;
                }
                ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 2);
                return true;
            }
            // Gin Pole
            if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 2) &&
                !ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood, 2))
            {
                missing = "🏗️ Gin Pole Vinç için en az 2x Uzun Direk/Meşe + 4x Lif Halat gerekir!";
                return false;
            }
            ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 4);
            return true;
        }

        private static void RefundRigMaterials(SiteRigInstance rig, Stage1HolsterAndBackpackController holster, Stage1MatterCrystalAndMiningController miningCtrl, Stage1TimberSiteRigController rigCtrl)
        {
            if (rig.Kind == TimberSiteRigKind.SimpleWoodenLadder)
            {
                rigCtrl.DeliverItemOrExternalFallback(holster, miningCtrl, InventoryItemKind.SimpleWoodenLadder, 0, 1, rig.Position, default, out _);
                return;
            }
            if (rig.Kind == TimberSiteRigKind.WoodScaffolding && rig.BuiltFromPackagedKit)
            {
                rigCtrl.DeliverItemOrExternalFallback(holster, miningCtrl, InventoryItemKind.ModularScaffoldingKit, 0, 1, rig.Position, default, out _);
                return;
            }
            if (rig.Kind == TimberSiteRigKind.GinPoleHoist && (rig.IsPulleyCraneKit || rig.BuiltFromPackagedKit))
            {
                rigCtrl.DeliverItemOrExternalFallback(holster, miningCtrl, InventoryItemKind.PulleyCraneKit, 0, 1, rig.Position, default, out _);
                return;
            }

            int sticks = rig.Kind == TimberSiteRigKind.WoodScaffolding ? 4 : 2;
            int fiber = rig.Kind == TimberSiteRigKind.GinPoleHoist ? 4 : 2;
            rigCtrl.DeliverItemOrExternalFallback(holster, miningCtrl, InventoryItemKind.Stick, 0, sticks, rig.Position, default, out _);
            rigCtrl.DeliverItemOrExternalFallback(holster, miningCtrl, InventoryItemKind.PlantFiber, 0, fiber, rig.Position, default, out _);
        }

        private static void AttachScaffoldingColliders(Transform root)
        {
            CreateBoxColliderChild(
                root,
                "ScaffoldDeckCollider",
                new Vector3(0f, ScaffoldPlatformHeightM - 0.06f, 0f),
                new Vector3(2.04f, 0.12f, 2.04f),
                Quaternion.identity);
            CreateBoxColliderChild(
                root,
                "GuardrailLeftCollider",
                new Vector3(-0.95f, ScaffoldPlatformHeightM + 0.55f, 0f),
                new Vector3(0.14f, 0.90f, 2.00f),
                Quaternion.identity);
            CreateBoxColliderChild(
                root,
                "GuardrailRightCollider",
                new Vector3(0.95f, ScaffoldPlatformHeightM + 0.55f, 0f),
                new Vector3(0.14f, 0.90f, 2.00f),
                Quaternion.identity);
            CreateBoxColliderChild(
                root,
                "GuardrailBackCollider",
                new Vector3(0f, ScaffoldPlatformHeightM + 0.55f, 0.95f),
                new Vector3(2.00f, 0.90f, 0.14f),
                Quaternion.identity);
        }

        private static void AttachSimpleLadderCollider(Transform root)
        {
            float leanRad = SimpleLadderLeanDeg * Mathf.Deg2Rad;
            Vector3 baseLocal = new Vector3(0f, 0f, -0.35f);
            Vector3 dirLocal = new Vector3(0f, Mathf.Cos(leanRad), Mathf.Sin(leanRad));
            CreateBoxColliderChild(
                root,
                "SimpleLadderCollider",
                baseLocal + dirLocal * (SimpleLadderHeightM * 0.5f),
                new Vector3(0.58f, SimpleLadderHeightM, 0.10f),
                Quaternion.Euler(SimpleLadderLeanDeg, 0f, 0f));
        }

        private static void CreateBoxColliderChild(Transform parent, string childName, Vector3 localPos, Vector3 size, Quaternion localRot)
        {
            GameObject child = new GameObject(childName);
            child.transform.SetParent(parent, false);
            child.transform.localPosition = localPos;
            child.transform.localRotation = localRot;
            BoxCollider bc = child.AddComponent<BoxCollider>();
            bc.size = size;
            bc.isTrigger = false;
        }

        private static void BuildSimpleWoodenLadderMesh(List<FacetedVoxelTriangle> dst)
        {
            Quaternion leanRot = Quaternion.Euler(SimpleLadderLeanDeg, 0f, 0f);
            Vector3 baseLocal = new Vector3(0f, 0f, -0.35f);
            Vector3 upSlope = leanRot * Vector3.up;

            // 2 yan ahşap dikme (~0.58m toplam genişlik, 3.40m eğimli boy, +12° +Z eğim)
            Vector3 midCenter = baseLocal + upSlope * (SimpleLadderHeightM * 0.5f);
            EmitRotatedBox(dst, midCenter + new Vector3(-0.26f, 0f, 0f), new Vector3(0.03f, SimpleLadderHeightM * 0.5f, 0.035f), leanRot, MaterialIdCatalog.OakWood);
            EmitRotatedBox(dst, midCenter + new Vector3( 0.26f, 0f, 0f), new Vector3(0.03f, SimpleLadderHeightM * 0.5f, 0.035f), leanRot, MaterialIdCatalog.OakWood);

            // 11 eşit aralıklı ahşap basamak
            for (int r = 0; r < 11; r++)
            {
                float s = 0.28f + r * 0.284f;
                EmitRotatedBox(dst, baseLocal + upSlope * s, new Vector3(0.24f, 0.024f, 0.024f), leanRot, MaterialIdCatalog.WoodPlank);
            }
        }

        private static void EmitRotatedBox(List<FacetedVoxelTriangle> dst, Vector3 center, Vector3 halfExtents, Quaternion rot, byte matId)
        {
            Vector3 rx = rot * Vector3.right;
            Vector3 ry = rot * Vector3.up;
            Vector3 rz = rot * Vector3.forward;

            Vector3 p000 = center - rx * halfExtents.x - ry * halfExtents.y - rz * halfExtents.z;
            Vector3 p001 = center - rx * halfExtents.x - ry * halfExtents.y + rz * halfExtents.z;
            Vector3 p010 = center - rx * halfExtents.x + ry * halfExtents.y - rz * halfExtents.z;
            Vector3 p011 = center - rx * halfExtents.x + ry * halfExtents.y + rz * halfExtents.z;
            Vector3 p100 = center + rx * halfExtents.x - ry * halfExtents.y - rz * halfExtents.z;
            Vector3 p101 = center + rx * halfExtents.x - ry * halfExtents.y + rz * halfExtents.z;
            Vector3 p110 = center + rx * halfExtents.x + ry * halfExtents.y - rz * halfExtents.z;
            Vector3 p111 = center + rx * halfExtents.x + ry * halfExtents.y + rz * halfExtents.z;

            EmitQuad(dst, p000, p010, p110, p100, -rz, matId);
            EmitQuad(dst, p101, p111, p011, p001,  rz, matId);
            EmitQuad(dst, p001, p011, p010, p000, -rx, matId);
            EmitQuad(dst, p100, p110, p111, p101,  rx, matId);
            EmitQuad(dst, p010, p011, p111, p110,  ry, matId);
            EmitQuad(dst, p001, p000, p100, p101, -ry, matId);
        }

        private static void BuildScaffoldingMesh(List<FacetedVoxelTriangle> dst)
        {
            // 4 kose dikmesi (2.0m boy)
            EmitBox(dst, new Vector3(-0.98f, 0f, -0.98f), new Vector3(-0.86f, 2.85f, -0.86f), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3( 0.86f, 0f, -0.98f), new Vector3( 0.98f, 2.85f, -0.86f), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3(-0.98f, 0f,  0.86f), new Vector3(-0.86f, 2.85f,  0.98f), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3( 0.86f, 0f,  0.86f), new Vector3( 0.98f, 2.85f,  0.98f), MaterialIdCatalog.OakWood);
            // Ust yurunebilir kalas platformu (y = 2.0m) + korkuluklar
            EmitBox(dst, new Vector3(-1.02f, 1.92f, -1.02f), new Vector3(1.02f, 2.04f, 1.02f), MaterialIdCatalog.WoodPlank);
            EmitBox(dst, new Vector3(-1.00f, 2.75f,  0.88f), new Vector3(1.00f, 2.85f, 0.98f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(dst, new Vector3(-1.00f, 2.75f, -0.98f), new Vector3(-0.90f, 2.85f, 0.98f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(dst, new Vector3( 0.90f, 2.75f, -0.98f), new Vector3( 1.00f, 2.85f, 0.98f), MaterialIdCatalog.TreatedTimberBeam);
            // Entegre on merdiven basamaklari
            for (int r = 0; r < 6; r++)
            {
                float ry = 0.30f + r * 0.30f;
                EmitBox(dst, new Vector3(-0.40f, ry, -1.02f), new Vector3(0.40f, ry + 0.06f, -0.92f), MaterialIdCatalog.WoodPlank);
            }
        }

        private static void BuildParbuckleRampMesh(List<FacetedVoxelTriangle> dst)
        {
            // 2 paralel egik sirik (z: -2.5 -> +1.9, y: 0 -> 3.2m)
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 1.15f;
                for (int seg = 0; seg < 8; seg++)
                {
                    float t0 = seg / 8f;
                    float t1 = (seg + 1) / 8f;
                    Vector3 min = new Vector3(x - 0.10f, Mathf.Lerp(0.05f, 3.10f, t0), Mathf.Lerp(-2.5f, 1.9f, t0));
                    Vector3 max = new Vector3(x + 0.10f, Mathf.Lerp(0.05f, 3.10f, t1) + 0.16f, Mathf.Lerp(-2.5f, 1.9f, t1));
                    EmitBox(dst, min, max, MaterialIdCatalog.OakWood);
                }
            }
            // Ust mandal kirisi
            EmitBox(dst, new Vector3(-1.35f, 3.15f, 1.80f), new Vector3(1.35f, 3.32f, 1.98f), MaterialIdCatalog.TreatedTimberBeam);
        }

        private static void BuildGinPoleMesh(List<FacetedVoxelTriangle> dst, float liftHeightM = DefaultGinPoleLiftHeightM)
        {
            float frameTopY = Mathf.Max(6.80f, liftHeightM + 0.60f);
            // A-cerceve 2 uzun direk (11.1m Gin Pole / 14.6m Pulley Crane) + ara yatay kusaklar
            EmitBox(dst, new Vector3(-1.20f, 0f, -0.15f), new Vector3(-0.96f, frameTopY, 0.15f), MaterialIdCatalog.OakWood);
            EmitBox(dst, new Vector3( 0.96f, 0f, -0.15f), new Vector3( 1.20f, frameTopY, 0.15f), MaterialIdCatalog.OakWood);
            for (float braceY = 3.20f; braceY < frameTopY - 1.20f; braceY += 3.20f)
            {
                EmitBox(dst, new Vector3(-1.02f, braceY, -0.10f), new Vector3(1.02f, braceY + 0.16f, 0.10f), MaterialIdCatalog.TreatedTimberBeam);
            }
            // Ust makara kirisi + ahsap makara carki
            EmitBox(dst, new Vector3(-1.30f, frameTopY - 0.25f, -0.18f), new Vector3(1.30f, frameTopY + 0.02f, 0.95f), MaterialIdCatalog.TreatedTimberBeam);
            EmitBox(dst, new Vector3(-0.18f, frameTopY - 0.65f,  0.55f), new Vector3(0.18f, frameTopY - 0.25f, 0.95f), MaterialIdCatalog.WoodPlank);
        }

        private static bool TryConsumeStationMaterials(
            ArchitecturalStationType stationType,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string missingMessage)
        {
            missingMessage = string.Empty;
            Stage1VisualHotbarAndInventoryUi inv = holsterCtrl.InventoryUi;
            switch (stationType)
            {
                case ArchitecturalStationType.MasonryKiln:
                    if (!inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 4, miningCtrl, ignoreSubId: true))
                    {
                        missingMessage = "⚠️ Kireç, Tuğla & Çimento Fırını için en az 4x Taş gerekli!";
                        return false;
                    }
                    return true;
                case ArchitecturalStationType.MasonsChiselTable:
                    if (!inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 2, miningCtrl, ignoreSubId: true))
                    {
                        missingMessage = "⚠️ Taşçı Yontma Tezgâhı için 2x Düz Kaya / Taş gerekli!";
                        return false;
                    }
                    return true;
                case ArchitecturalStationType.GlassPotFurnace:
                    if (!inv.TryConsumeItemFromInventory(InventoryItemKind.FiredBrick, 0, 4, miningCtrl, ignoreSubId: true) &&
                        !inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.FiredClayBrick, 4, miningCtrl) &&
                        !inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 4, miningCtrl, ignoreSubId: true))
                    {
                        missingMessage = "⚠️ Cam Ergitme Ocağı için 4x Pişmiş Tuğla / Taş gerekli!";
                        return false;
                    }
                    return true;
                case ArchitecturalStationType.SteelRebarBench:
                    if (!TryConsumeSteelOrIronUnits(inv, miningCtrl, 2, includeHardware: true))
                    {
                        missingMessage = "⚠️ Çelik Hadde & Donatı Tezgâhı için 2× Çelik / Demir Külçe veya Demir Donanım gerekir!";
                        return false;
                    }
                    return true;
                case ArchitecturalStationType.HandQuernStone:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.HandQuernStone, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 2, miningCtrl, ignoreSubId: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ El Değirmeni Taşı için 1× El Değirmeni Taşı veya 2× Kaba Taş gerekir!";
                    return false;
                case ArchitecturalStationType.ConcreteMixingTrough:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.ConcreteMixingTrough, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 3, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.TimberFormworkBoard, 0, 2, miningCtrl, ignoreSubId: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Beton Karma Teknesi için 1× Beton Karma Teknesi veya 3× Kalas / 2× Kalıp Tahtası gerekir!";
                    return false;
                case ArchitecturalStationType.MortarSlakingTrough:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.MortarSlakingTrough, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 2, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 2, miningCtrl, ignoreSubId: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Kireç Söndürme Teknesi için 1× Kireç Söndürme Teknesi veya 2× Kalas/Taş gerekir!";
                    return false;
                default:
                    return true;
            }
        }

        private static void BuildStationMesh(List<FacetedVoxelTriangle> dst, ArchitecturalStationType stationType)
        {
            switch (stationType)
            {
                case ArchitecturalStationType.MasonryKiln:
                    EmitBox(dst, new Vector3(-0.75f, 0f, -0.75f), new Vector3(0.75f, 0.95f, 0.75f), MaterialIdCatalog.StoneBrick);
                    EmitBox(dst, new Vector3(-0.45f, 0.95f, -0.45f), new Vector3(0.45f, 1.55f, 0.45f), MaterialIdCatalog.FiredClayBrick);
                    break;
                case ArchitecturalStationType.MasonsChiselTable:
                    EmitBox(dst, new Vector3(-0.70f, 0f, -0.45f), new Vector3(0.70f, 0.82f, 0.45f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(dst, new Vector3(-0.76f, 0.82f, -0.50f), new Vector3(0.76f, 0.96f, 0.50f), MaterialIdCatalog.Limestone);
                    break;
                case ArchitecturalStationType.GlassPotFurnace:
                    EmitBox(dst, new Vector3(-0.68f, 0f, -0.68f), new Vector3(0.68f, 1.05f, 0.68f), MaterialIdCatalog.FiredClayBrick);
                    EmitBox(dst, new Vector3(-0.32f, 1.05f, -0.32f), new Vector3(0.32f, 1.65f, 0.32f), MaterialIdCatalog.Basalt);
                    break;
                case ArchitecturalStationType.SteelRebarBench:
                    EmitBox(dst, new Vector3(-0.85f, 0f, -0.42f), new Vector3(0.85f, 0.84f, 0.42f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.88f, 0.84f, -0.45f), new Vector3(0.88f, 0.94f, 0.45f), MaterialIdCatalog.SteelRebarMesh);
                    break;
                case ArchitecturalStationType.HandQuernStone:
                    // Alt taban ahsap sehpa + alt/ust ogutme tasi + ahsap cevirme kolu
                    EmitBox(dst, new Vector3(-0.48f, 0f, -0.48f), new Vector3(0.48f, 0.55f, 0.48f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.42f, 0.55f, -0.42f), new Vector3(0.42f, 0.76f, 0.42f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(dst, new Vector3(-0.36f, 0.76f, -0.36f), new Vector3(0.36f, 0.94f, 0.36f), MaterialIdCatalog.Limestone);
                    EmitBox(dst, new Vector3(0.24f, 0.94f, -0.05f), new Vector3(0.32f, 1.24f, 0.05f), MaterialIdCatalog.TreatedTimberBeam);
                    break;
                case ArchitecturalStationType.MortarSlakingTrough:
                    // Kirec sondurme ahşap teknesi + beyaz kirec macunu yatagi
                    EmitBox(dst, new Vector3(-0.78f, 0f, -0.46f), new Vector3(0.78f, 0.24f, 0.46f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.78f, 0.24f, -0.46f), new Vector3(-0.68f, 0.68f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(dst, new Vector3(0.68f, 0.24f, -0.46f), new Vector3(0.78f, 0.68f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(dst, new Vector3(-0.68f, 0.24f, -0.46f), new Vector3(0.68f, 0.68f, -0.36f), MaterialIdCatalog.WoodPlank);
                    EmitBox(dst, new Vector3(-0.68f, 0.24f, 0.36f), new Vector3(0.68f, 0.68f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(dst, new Vector3(-0.66f, 0.24f, -0.34f), new Vector3(0.66f, 0.52f, 0.34f), MaterialIdCatalog.LimeWashPlaster);
                    break;
                case ArchitecturalStationType.ConcreteMixingTrough:
                    // Agir ahsap + celik cemberli beton karma teknesi + islak beton bulamaci yatagi
                    EmitBox(dst, new Vector3(-0.92f, 0f, -0.54f), new Vector3(0.92f, 0.28f, 0.54f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.92f, 0.28f, -0.54f), new Vector3(-0.80f, 0.74f, 0.54f), MaterialIdCatalog.FormworkTimberBoard);
                    EmitBox(dst, new Vector3(0.80f, 0.28f, -0.54f), new Vector3(0.92f, 0.74f, 0.54f), MaterialIdCatalog.FormworkTimberBoard);
                    EmitBox(dst, new Vector3(-0.80f, 0.28f, -0.54f), new Vector3(0.80f, 0.74f, -0.42f), MaterialIdCatalog.FormworkTimberBoard);
                    EmitBox(dst, new Vector3(-0.80f, 0.28f, 0.42f), new Vector3(0.80f, 0.74f, 0.54f), MaterialIdCatalog.FormworkTimberBoard);
                    EmitBox(dst, new Vector3(-0.78f, 0.28f, -0.40f), new Vector3(0.78f, 0.58f, 0.40f), MaterialIdCatalog.WetPortlandConcrete);
                    EmitBox(dst, new Vector3(-0.94f, 0.62f, -0.56f), new Vector3(0.94f, 0.68f, 0.56f), MaterialIdCatalog.Steel);
                    break;
            }
        }

        private static void BuildTorqueNodeFallbackMesh(List<FacetedVoxelTriangle> dst, MechanicalTorqueNetworkSystem.NodeKind kind)
        {
            switch (kind)
            {
                case MechanicalTorqueNetworkSystem.NodeKind.Waterwheel:
                    EmitBox(dst, new Vector3(-0.68f, 0f, -0.55f), new Vector3(-0.54f, 1.52f, 0.55f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3( 0.44f, 0f, -0.55f), new Vector3( 0.58f, 1.52f, 0.55f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.72f, 1.40f, -0.08f), new Vector3( 0.77f, 1.54f, 0.08f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3(-0.38f, 0.24f, -1.24f), new Vector3( 0.16f, 2.72f, 1.24f), MaterialIdCatalog.FormworkTimberBoard);
                    break;
                case MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer:
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.48f), new Vector3( 0.84f, 0.36f, 0.48f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.78f, 0.36f, -0.42f), new Vector3( 0.78f, 0.94f, 0.42f), MaterialIdCatalog.Steel);
                    EmitBox(dst, new Vector3(-0.68f, 0.94f, -0.44f), new Vector3( 0.68f, 1.16f, 0.44f), MaterialIdCatalog.FormworkTimberBoard);
                    EmitBox(dst, new Vector3(-0.98f, 0.58f, -0.06f), new Vector3( 0.98f, 0.70f, 0.06f), MaterialIdCatalog.Steel);
                    break;
                case MechanicalTorqueNetworkSystem.NodeKind.AutoBellows:
                    EmitBox(dst, new Vector3(-0.56f, 0f, -0.72f), new Vector3( 0.56f, 0.34f, 0.44f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.48f, 0.34f, -0.60f), new Vector3(-0.04f, 0.96f, 0.32f), MaterialIdCatalog.LeatherPadding);
                    EmitBox(dst, new Vector3( 0.04f, 0.34f, -0.60f), new Vector3( 0.48f, 0.88f, 0.32f), MaterialIdCatalog.LeatherPadding);
                    EmitBox(dst, new Vector3(-0.08f, 0.38f,  0.32f), new Vector3( 0.08f, 0.50f, 0.82f), MaterialIdCatalog.Bronze);
                    break;
            }
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        public bool TryInteractWithNearestStation(
            Vector3 playerPos,
            bool shiftHeld,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Merkezi '+' OBB raycast olmadan istasyon / mangal / tork dugumu etkilesimi yok!
            if (playerCam == null) return false;
            int stIdx = FindAimedStationIndex(playerPos, playerCam, 3.6f);
            if (stIdx < 0)
            {
                // DEC-01: Yalnizca dogrudan bakilan SiteBrazier veya Tork dugumu ile etkilesim!
                uint aimedBrazierId = FindAimedSiteBrazierId(playerCam, 3.8f, out _);
                if (aimedBrazierId != 0u)
                {
                    if (TryBatchFeedNearestStationFuel(playerPos, holsterCtrl, miningCtrl, shiftHeld ? 6 : 2, out int addedFuel, out string fuelFb, playerCam) && addedFuel > 0)
                    {
                        StationsAndPiles.TryIgniteSiteBrazier(aimedBrazierId, holsterCtrl.IsCreativeMode);
                        feedback = fuelFb;
                        return true;
                    }
                    ReadOnlySpan<SiteBrazierRecord> braziers = StationsAndPiles.SiteBraziersSpan;
                    for (int b = 0; b < braziers.Length; b++)
                    {
                        if (!braziers[b].IsActive || braziers[b].Id != aimedBrazierId || braziers[b].IsLit) continue;
                        if (StationsAndPiles.TryIgniteSiteBrazier(aimedBrazierId, holsterCtrl.IsCreativeMode))
                        {
                            feedback = "🔥 Şantiye Mangalı yeniden tutuşturuldu (4.5 m donma koruması aktif)!";
                            return true;
                        }
                        feedback = "⚠️ Şantiye Mangalında yakıt kalmadı — elinize Odun/Kömür alıp [E] ile besleyin!";
                        return true;
                    }
                }
                return TryInteractNearestTorqueNode(playerPos, out feedback, playerCam);
            }

            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            ArchitecturalStationRecord st = span[stIdx];
            Stage1VisualHotbarAndInventoryUi inv = holsterCtrl.InventoryUi;
            VisualInventorySlot held = inv.GetActiveHotbarSlot();
            bool isCreative = holsterCtrl.IsCreativeMode;

            // [Shift+E]: Profil degistir (Quicklime / FiredClayBrick / RoofClayTile / CutAshlarStone vb.)
            if (shiftHeld)
            {
                return StationsAndPiles.CycleStationProfile(st.Id, 1, out _, out feedback);
            }

            // 1) Hazir ciktilar varsa once Peek -> Deliver -> Commit (QA-AK-09: sifir sessiz silinme!)
            if (st.ReadyOutputCount > 0 &&
                StationsAndPiles.TryPeekStationOutput(st.Id, out PrimitiveCraftOutputId outId, out int readyCount))
            {
                VisualInventorySlot outSlot = Stage1VisualHotbarAndInventoryUi.BuildSlotForCraftOutput(outId);
                if (outSlot.IsEmpty)
                {
                    if (PrimitiveSurvivalCraftingCatalog.TryResolveCanonicalOutputItemId(outId, out int canonicalId) && canonicalId > 0)
                    {
                        outSlot = new VisualInventorySlot { Kind = (InventoryItemKind)canonicalId, SubId = 0, Count = readyCount, Durability01 = 1f };
                    }
                    else
                    {
                        outSlot = new VisualInventorySlot { Kind = InventoryItemKind.AshlarBlock, SubId = 0, Count = readyCount, Durability01 = 1f };
                    }
                }
                Vector3 dropPos = new Vector3(st.Position.X, st.Position.Y, st.Position.Z);
                if (!isCreative &&
                    outSlot.Kind == InventoryItemKind.FreshConcreteBucket &&
                    holsterCtrl.CarryCore.TryPickupPhysicalFullBucket(
                        (ushort)outSlot.Kind, outSlot.SubId, 18.0f, emitLog: false) &&
                    StationsAndPiles.TryCommitStationOutputCollected(st.Id, 1))
                {
                    feedback = $"🪣 {SiteStationAndPileRegistry.GetStationTurkishName(st.StationType)}: 1× Taze Beton Kovası iki eline alındı! (Kalıba [RMB] ile dök, [G] ile bırak)";
                    return true;
                }
                int deliveredCount = DeliverItemOrExternalFallback(
                    holsterCtrl, miningCtrl, outSlot.Kind, outSlot.SubId, readyCount, dropPos, outSlot.ShapeDna, out string channel);
                if (deliveredCount > 0 && StationsAndPiles.TryCommitStationOutputCollected(st.Id, deliveredCount))
                {
                    string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in outSlot);
                    feedback = $"📦 {SiteStationAndPileRegistry.GetStationTurkishName(st.StationType)}: +{deliveredCount}× {itemName} teslim edildi ({channel})!";
                    return true;
                }
                feedback = $"⚠️ {SiteStationAndPileRegistry.GetStationTurkishName(st.StationType)} çıktısı teslim edilemedi — ürünler istasyonda korundu ({readyCount} adet).";
                return true;
            }

            bool isThermal = SiteStationAndPileRegistry.IsThermalFurnaceStation(st.StationType);

            // 2) Termal firin veya SteelRebarBench: Koruk takma / Yakit yukleme
            if (isThermal || st.StationType == ArchitecturalStationType.SteelRebarBench)
            {
                if (isThermal && !held.IsEmpty && held.Kind == InventoryItemKind.LeatherBellows && !st.HasBellowsAttached)
                {
                    if (!isCreative && !inv.TryConsumeActiveHotbarSlot(1))
                        return false;
                    return StationsAndPiles.TryLoadStationInput(st.Id, 0, 0, attachBellows: true, out feedback);
                }

                if (!held.IsEmpty &&
                    (held.Kind == InventoryItemKind.CharcoalChunk ||
                     held.Kind == InventoryItemKind.SplitFirewood ||
                     held.Kind == InventoryItemKind.Stick))
                {
                    int addFuel = held.Kind == InventoryItemKind.CharcoalChunk ? 3 : 2;
                    if (!isCreative && !inv.TryConsumeActiveHotbarSlot(1))
                        return false;
                    return StationsAndPiles.TryLoadStationInput(st.Id, 0, addFuel, attachBellows: false, out feedback);
                }
            }

            // 3) Hammadde yukleme (bos ise veya elde uygun hammadde varsa — isleme aleti tutmuyorsa)
            bool holdingFlint = !held.IsEmpty && held.Kind == InventoryItemKind.FlintStone;
            bool holdingBellows = !held.IsEmpty && held.Kind == InventoryItemKind.LeatherBellows;
            bool holdingOperateTool = !held.IsEmpty &&
                (held.Kind == InventoryItemKind.ToolStoneHammer ||
                 held.Kind == InventoryItemKind.ToolMasonChisel ||
                 held.Kind == InventoryItemKind.ToolMicroChisel ||
                 held.Kind == InventoryItemKind.BlacksmithBoxSpannerAndDriftPin ||
                 held.Kind == InventoryItemKind.ToolPickaxe);
            if (!holdingFlint && !holdingBellows && !holdingOperateTool && (st.LoadedRawCount == 0 || !held.IsEmpty))
            {
                if (TryConsumeStationRawBatch(st.ActiveOutputId, inv, miningCtrl, isCreative, out int rawUnitsLoaded, out string missingRawMsg))
                {
                    int autoFuel = 0;
                    if ((isThermal || st.StationType == ArchitecturalStationType.SteelRebarBench) && st.FuelCount == 0)
                    {
                        if (isCreative ||
                            inv.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                            inv.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            autoFuel = isThermal ? 2 : 1;
                        }
                    }

                    StationsAndPiles.TryLoadStationInput(st.Id, rawUnitsLoaded, autoFuel, attachBellows: false, out string loadMsg);

                    if (!isThermal)
                    {
                        if (st.StationType == ArchitecturalStationType.MasonsChiselTable)
                        {
                            bool hasChisel = inv.CountItemInInventory(InventoryItemKind.ToolMasonChisel, 0, ignoreSubId: true) > 0 ||
                                             inv.CountItemInInventory(InventoryItemKind.ToolMicroChisel, 0, ignoreSubId: true) > 0;
                            if (isCreative || hasChisel)
                            {
                                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: isCreative, out _, out _, out feedback);
                                return true;
                            }
                        }
                        else if (st.StationType == ArchitecturalStationType.SteelRebarBench)
                        {
                            bool hasHammer = inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0 ||
                                             inv.CountItemInInventory(InventoryItemKind.BlacksmithBoxSpannerAndDriftPin, 0, ignoreSubId: true) > 0;
                            if (isCreative)
                            {
                                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: true, out _, out _, out feedback);
                                return true;
                            }
                            if (hasHammer)
                            {
                                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: false, out _, out _, out feedback);
                                return true;
                            }
                        }
                    }

                    feedback = loadMsg;
                    return true;
                }
                else if (st.LoadedRawCount == 0)
                {
                    feedback = missingRawMsg;
                    return true;
                }
            }

            // 4) Termal firin: Yakma veya koruk pompalama / durum okuma
            if (isThermal)
            {
                if (!st.IsLit)
                {
                    bool hasFlint = holdingFlint || inv.CountItemInInventory(InventoryItemKind.FlintStone, 0, ignoreSubId: true) > 0;
                    if (!isCreative && st.FuelCount == 0)
                    {
                        if (inv.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                            inv.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            StationsAndPiles.TryLoadStationInput(st.Id, 0, 2, attachBellows: false, out _);
                        }
                    }
                    StationsAndPiles.TryStrikeOrOperateStation(st.Id, isSparkIgnition: hasFlint, isBellowsPump: false, isCreativeMode: isCreative, out _, out _, out feedback);
                    return true;
                }

                bool canPumpBellows = holdingBellows || (st.HasBellowsAttached && st.TargetTempCelsius >= 1400f);
                StationsAndPiles.TryStrikeOrOperateStation(st.Id, isSparkIgnition: false, isBellowsPump: canPumpBellows, isCreativeMode: isCreative, out _, out _, out feedback);
                return true;
            }

            // 5) Mekanik tezgah / El Degirmeni / Kirec Sondurme / Beton Karma Teknesi
            if (st.StationType == ArchitecturalStationType.HandQuernStone)
            {
                if (!isCreative)
                {
                    _pendingStationStaminaDrain += 14.0f;
                }
                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: isCreative, out _, out _, out feedback);
                return true;
            }

            if (st.StationType == ArchitecturalStationType.MortarSlakingTrough ||
                st.StationType == ArchitecturalStationType.ConcreteMixingTrough)
            {
                if (st.IsSolidifiedExpiredBatch && !isCreative)
                {
                    bool hasChiselOrHammer =
                        (!held.IsEmpty && (held.Kind == InventoryItemKind.ToolMasonChisel || held.Kind == InventoryItemKind.ToolStoneHammer || held.Kind == InventoryItemKind.ToolPickaxe)) ||
                        inv.CountItemInInventory(InventoryItemKind.ToolMasonChisel, 0, ignoreSubId: true) > 0 ||
                        inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0;
                    if (!hasChiselOrHammer)
                    {
                        feedback = "⛏️ Teknedeki donmuş betonu kırmak için Taşçı Keskisi (ToolMasonChisel) veya Çekiç gerekir!";
                        return true;
                    }
                }
                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: isCreative, out _, out _, out feedback);
                return true;
            }

            if (st.StationType == ArchitecturalStationType.MasonsChiselTable && !isCreative)
            {
                bool hasMasonChisel =
                    (!held.IsEmpty && (held.Kind == InventoryItemKind.ToolMasonChisel || held.Kind == InventoryItemKind.ToolMicroChisel)) ||
                    inv.CountItemInInventory(InventoryItemKind.ToolMasonChisel, 0, ignoreSubId: true) > 0;
                bool hasStrikeTool = hasMasonChisel ||
                    inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0 ||
                    inv.CountItemInInventory(InventoryItemKind.ToolPickaxe, 0, ignoreSubId: true) > 0;
                if (!hasStrikeTool)
                {
                    feedback = "⚒️ Taşçı Yontma Tezgâhı için çantada Taşçı Keskisi (ToolMasonChisel) veya Çekiç/Kazma gerekir!";
                    return true;
                }

                // Tasci Keskisi tek vuruşta hassas kesme taş çıkarır!
                if (hasMasonChisel)
                {
                    StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: false, out _, out _, out _);
                }
            }
            else if (st.StationType == ArchitecturalStationType.SteelRebarBench && !isCreative)
            {
                bool hasHammerOrWrench =
                    (!held.IsEmpty && (held.Kind == InventoryItemKind.ToolStoneHammer || held.Kind == InventoryItemKind.BlacksmithBoxSpannerAndDriftPin || held.Kind == InventoryItemKind.ToolPickaxe)) ||
                    inv.CountItemInInventory(InventoryItemKind.ToolStoneHammer, 0, ignoreSubId: true) > 0 ||
                    inv.CountItemInInventory(InventoryItemKind.BlacksmithBoxSpannerAndDriftPin, 0, ignoreSubId: true) > 0 ||
                    inv.CountItemInInventory(InventoryItemKind.ToolPickaxe, 0, ignoreSubId: true) > 0;
                if (!hasHammerOrWrench)
                {
                    feedback = "🔨 Çelik Hadde & Donatı Tezgâhı için çantada veya elde Çekiç (ToolStoneHammer) gerekir!";
                    return true;
                }
            }

            StationsAndPiles.TryStrikeOrOperateStation(st.Id, isSparkIgnition: false, isBellowsPump: false, isCreativeMode: isCreative, out _, out _, out feedback);
            return true;
        }

        private static int CountSteelOrIronUnits(Stage1VisualHotbarAndInventoryUi inv, bool includeHardware)
        {
            int total = inv.CountItemInInventory(InventoryItemKind.MetalIngot, 3)
                      + inv.CountItemInInventory(InventoryItemKind.MetalIngot, 2)
                      + inv.CountItemInInventory(InventoryItemKind.WroughtIronBar, 0, ignoreSubId: true);
            if (includeHardware)
            {
                total += inv.CountItemInInventory(InventoryItemKind.IronHardware, 0, ignoreSubId: true);
            }
            return total;
        }

        private static bool TryConsumeSteelOrIronUnits(
            Stage1VisualHotbarAndInventoryUi inv,
            Stage1MatterCrystalAndMiningController miningCtrl,
            int requiredCount,
            bool includeHardware)
        {
            if (requiredCount <= 0) return true;
            if (CountSteelOrIronUnits(inv, includeHardware) < requiredCount) return false;

            int rem = requiredCount;
            while (rem > 0)
            {
                if (inv.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, 3, 1, miningCtrl)) { rem--; continue; }
                if (inv.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, 2, 1, miningCtrl)) { rem--; continue; }
                if (inv.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronBar, 0, 1, miningCtrl, ignoreSubId: true)) { rem--; continue; }
                if (includeHardware && inv.TryConsumeItemFromInventory(InventoryItemKind.IronHardware, 0, 1, miningCtrl, ignoreSubId: true)) { rem--; continue; }
                break;
            }
            return rem == 0;
        }

        private static bool TryConsumeStationRawBatch(
            PrimitiveCraftOutputId activeOutput,
            Stage1VisualHotbarAndInventoryUi inv,
            Stage1MatterCrystalAndMiningController miningCtrl,
            bool isCreative,
            out int rawUnitsLoaded,
            out string missingMessage)
        {
            rawUnitsLoaded = 1;
            missingMessage = string.Empty;
            if (isCreative) return true;

            switch (activeOutput)
            {
                case PrimitiveCraftOutputId.QuicklimePowder:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.LimestoneChunk, 0, 2, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Limestone, 2, miningCtrl) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Limestone, 2, miningCtrl))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Sönmemiş Kireç (900°C) için 2× Kireçtaşı (Limestone ID=20) gerekir!";
                    return false;

                case PrimitiveCraftOutputId.FiredClayBrick:
                case PrimitiveCraftOutputId.RoofClayTile:
                case PrimitiveCraftOutputId.EnglishBondBrickMasonry:
                    // Faz U4 (DOK1 §3.1, KN-10): MasonryKiln Survival'da ham 2 Kil + 1 Kum kisayolunu KABUL ETMEZ!
                    // Yalnizca kalip (BrickMold1/4 / CurvedTileMold) -> Kurutma Rafi (%22->%5) -> kurumus yesil tugla/kiremit kabul edilir.
                    SiteStationAndPileRegistry.ValidateMasonryKilnAllowsRawClayShortcut(isCreativeMode: false, out missingMessage);
                    return false;

                case PrimitiveCraftOutputId.CementClinkerNodule:
                    if (inv.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true) >= 1 &&
                        (inv.CountItemInInventory(InventoryItemKind.LimestoneChunk, 0, ignoreSubId: true) >= 2 ||
                         inv.CountItemInInventory(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Limestone) >= 2 ||
                         inv.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Limestone) >= 2))
                    {
                        if (!inv.TryConsumeItemFromInventory(InventoryItemKind.LimestoneChunk, 0, 2, miningCtrl, ignoreSubId: true) &&
                            !inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Limestone, 2, miningCtrl))
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Limestone, 2, miningCtrl);
                        }
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, 1, miningCtrl, ignoreSubId: true);
                        return true;
                    }
                    missingMessage = "⚠️ Çimento Klinkeri (1450°C) için 2× Kireçtaşı + 1× Kil Topağı gerekir!";
                    return false;

                case PrimitiveCraftOutputId.PortlandCementBag:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.CementClinkerNodule, 0, 2, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.PortlandCementBag, 1, 2, miningCtrl))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Portland Çimentosu öğütmek için 2× Çimento Klinkeri (1450°C Fırın çıktısı) gerekir!";
                    return false;

                case PrimitiveCraftOutputId.SlakedLimePaste:
                    if (inv.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true) >= 2 &&
                        inv.CountItemInInventory(InventoryItemKind.ToolFluidBucket, 1) >= 1)
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.QuicklimePowder, 0, 2, miningCtrl, ignoreSubId: true);
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ToolFluidBucket, 1, 1, miningCtrl);
                        // Kova kalici iade edilir (Bos Kova)
                        inv.TryAddHarvestedWorldItem(InventoryItemKind.ToolFluidBucket, 0, 1, miningCtrl);
                        return true;
                    }
                    missingMessage = "⚠️ Kireç Söndürme (CaO + Su → Ca(OH)₂) için 2× Sönmemiş Kireç Tozu + 1× Su Kovası gerekir!";
                    return false;

                case PrimitiveCraftOutputId.LimeMortarMix:
                    if (inv.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true) >= 1 &&
                        inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 2 &&
                        inv.CountItemInInventory(InventoryItemKind.ToolFluidBucket, 1) >= 1)
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, 1, miningCtrl, ignoreSubId: true);
                        inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 2, miningCtrl, ignoreSubId: true);
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ToolFluidBucket, 1, 1, miningCtrl);
                        return true;
                    }
                    missingMessage = "⚠️ Kireç Harcı Kovası için 1× Sönmüş Kireç + 2× Kum + 1× Su Kovası gerekir!";
                    return false;

                case PrimitiveCraftOutputId.GrobetonLevelingBucket:
                case PrimitiveCraftOutputId.FreshConcreteBucket:
                case PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket:
                case PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket:
                {
                    bool needsPozzolana = activeOutput == PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket;
                    bool needsQuartz = activeOutput == PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket;
                    int cementNeed = activeOutput == PrimitiveCraftOutputId.GrobetonLevelingBucket ? 1 : 2;
                    bool hasBinder = needsPozzolana
                        ? (inv.CountItemInInventory(InventoryItemKind.SlakedLimePaste, 0, ignoreSubId: true) >= 1 &&
                           inv.CountItemInInventory(InventoryItemKind.PozzolanaVolcanicAsh, 0, ignoreSubId: true) >= 1)
                        : inv.CountItemInInventory(InventoryItemKind.PortlandCementBag, 0) >= cementNeed;
                    bool hasAgg = inv.CountItemInInventory(InventoryItemKind.CrushedGravelAggregate, 0, ignoreSubId: true) >= 1 ||
                                  inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 1;
                    bool hasWater = inv.CountItemInInventory(InventoryItemKind.ToolFluidBucket, 1) >= 1;
                    bool hasQuartz = !needsQuartz || inv.CountItemInInventory(InventoryItemKind.OreChunk, MaterialIdCatalog.QuartzGem) >= 1;

                    if (hasBinder && hasAgg && hasWater && hasQuartz)
                    {
                        if (needsPozzolana)
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.SlakedLimePaste, 0, 1, miningCtrl, ignoreSubId: true);
                            inv.TryConsumeItemFromInventory(InventoryItemKind.PozzolanaVolcanicAsh, 0, 1, miningCtrl, ignoreSubId: true);
                        }
                        else
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.PortlandCementBag, 0, cementNeed, miningCtrl);
                        }
                        if (!inv.TryConsumeItemFromInventory(InventoryItemKind.CrushedGravelAggregate, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true);
                        }
                        if (needsQuartz)
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.OreChunk, MaterialIdCatalog.QuartzGem, 1, miningCtrl);
                        }
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ToolFluidBucket, 1, 1, miningCtrl);
                        return true;
                    }

                    missingMessage = activeOutput switch
                    {
                        PrimitiveCraftOutputId.GrobetonLevelingBucket => "⚠️ Grobeton (1:3:6) için 1× Portland Çimentosu + 1× Çakıl/Kum + 1× Su Kovası gerekir!",
                        PrimitiveCraftOutputId.RomanPozzolanaConcreteBucket => "⚠️ Roma Puzolan Betonu için 1× Sönmüş Kireç + 1× Puzolan Külü + 1× Çakıl/Kum + 1× Su Kovası gerekir!",
                        PrimitiveCraftOutputId.HydraulicResonanceConcreteBucket => "⚠️ Hidrolik Rezonans Betonu (C40) için 2× Portland Çimentosu + 1× Kuvars + 1× Çakıl/Kum + 1× Su Kovası gerekir!",
                        _ => "⚠️ Yapısal Beton (C25, 1:2:3) için 2× Portland Çimentosu + 1× Çakıl/Kum + 1× Su Kovası gerekir!"
                    };
                    return false;
                }

                case PrimitiveCraftOutputId.DressedMarbleBlock:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Marble, 1, miningCtrl) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Marble, 1, miningCtrl))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ İşlenmiş Mermer için 1× Doğal Mermer gerekir!";
                    return false;

                case PrimitiveCraftOutputId.CutAshlarStone:
                case PrimitiveCraftOutputId.CrushedLimeAggregate:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.LimestoneChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone, 1, miningCtrl) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Cobblestone, 1, miningCtrl) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Limestone, 1, miningCtrl))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Kesme Taş / Kemer Taşı yontmak için 1× Kaba Taş veya Kireçtaşı gerekir!";
                    return false;

                case PrimitiveCraftOutputId.PozzolanaVolcanicAsh:
                    if (inv.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Basalt, 1, miningCtrl) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, 1, miningCtrl, ignoreSubId: true) ||
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, 1, miningCtrl, ignoreSubId: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Puzolan Volkanik Külü öğütmek için 1× Kömür / Bazalt / Taş veya Kil Topağı gerekir!";
                    return false;

                case PrimitiveCraftOutputId.AdobeBrickBlock:
                    if (inv.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true) >= 2 &&
                        (inv.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true) >= 1 ||
                         inv.CountItemInInventory(InventoryItemKind.ThatchBundle, 0, ignoreSubId: true) >= 1 ||
                         inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 1))
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, 2, miningCtrl, ignoreSubId: true);
                        if (!inv.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, miningCtrl, ignoreSubId: true) &&
                            !inv.TryConsumeItemFromInventory(InventoryItemKind.ThatchBundle, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true);
                        }
                        return true;
                    }
                    missingMessage = "⚠️ Kerpiç Tuğla (Adobe) için 2× Kil Topağı + 1× Bitki Lifi / Saman / Kum gerekir!";
                    return false;

                case PrimitiveCraftOutputId.LeadedGlassPane:
                    // Alan C.15 (Q-C17): Odun Kulu (WoodAsh=144) ilk sirada potas olarak kabul edilir!
                    if (inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 2 &&
                        (inv.CountItemInInventory(InventoryItemKind.WoodAsh, 0, ignoreSubId: true) >= 1 ||
                         inv.CountItemInInventory(InventoryItemKind.PozzolanaVolcanicAsh, 0, ignoreSubId: true) >= 1 ||
                         inv.CountItemInInventory(InventoryItemKind.CharcoalChunk, 0, ignoreSubId: true) >= 1) &&
                        inv.CountItemInInventory(InventoryItemKind.QuicklimePowder, 0, ignoreSubId: true) >= 1)
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 2, miningCtrl, ignoreSubId: true);
                        if (!inv.TryConsumeItemFromInventory(InventoryItemKind.WoodAsh, 0, 1, miningCtrl, ignoreSubId: true) &&
                            !inv.TryConsumeItemFromInventory(InventoryItemKind.PozzolanaVolcanicAsh, 0, 1, miningCtrl, ignoreSubId: true))
                        {
                            inv.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, 1, miningCtrl, ignoreSubId: true);
                        }
                        inv.TryConsumeItemFromInventory(InventoryItemKind.QuicklimePowder, 0, 1, miningCtrl, ignoreSubId: true);
                        return true;
                    }
                    missingMessage = "⚠️ Potaslı Cam (1150–1350°C) için 2× Kum + 1× Odun Külü/Potas + 1× Kireç gerekir (Potassız saf kum 1700°C'de erimez)!";
                    return false;

                case PrimitiveCraftOutputId.SteelRebarBundle:
                case PrimitiveCraftOutputId.SteelXBraceAndDeck:
                    if (TryConsumeSteelOrIronUnits(inv, miningCtrl, 2, includeHardware: false))
                    {
                        return true;
                    }
                    missingMessage = activeOutput == PrimitiveCraftOutputId.SteelRebarBundle
                        ? "⚠️ İnşaat Demiri Paketi (Rebar) için 2× Çelik / Demir Külçe gerekir!"
                        : "⚠️ Çelik X-Çapraz & Trapez Sac için 2× Çelik / Demir Külçe gerekir!";
                    return false;

                case PrimitiveCraftOutputId.TimberWedgeShoringProp:
                {
                    int metal = CountSteelOrIronUnits(inv, includeHardware: true);
                    int osb = inv.CountItemInInventory(InventoryItemKind.TimberFormworkBoard, 0, ignoreSubId: true)
                            + inv.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.PlywoodOsbPanel)
                            + inv.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true)
                            + inv.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank);
                    if (metal >= 2 && osb >= 2)
                    {
                        TryConsumeSteelOrIronUnits(inv, miningCtrl, 2, includeHardware: true);
                        int remOsb = 2;
                        while (remOsb > 0)
                        {
                            if (inv.TryConsumeItemFromInventory(InventoryItemKind.TimberFormworkBoard, 0, 1, miningCtrl, ignoreSubId: true)) { remOsb--; continue; }
                            if (inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.PlywoodOsbPanel, 1, miningCtrl)) { remOsb--; continue; }
                            if (inv.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, 1, miningCtrl, ignoreSubId: true)) { remOsb--; continue; }
                            if (inv.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank, 1, miningCtrl)) { remOsb--; continue; }
                            break;
                        }
                        return true;
                    }
                    missingMessage = $"⚠️ Kamalı Ahşap Dikme için 2× Çelik/Demir ({metal}/2) + 2× Kalıp Tahtası veya Kalas ({osb}/2) gerekir!";
                    return false;
                }

                case PrimitiveCraftOutputId.SteelHBeamColumn:
                    if (TryConsumeSteelOrIronUnits(inv, miningCtrl, 3, includeHardware: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Çelik H/I Kolon & Kiriş için 3× Çelik / Demir Külçe (veya Donanım) gerekir!";
                    return false;

                case PrimitiveCraftOutputId.SteelAnchorBoltSet:
                case PrimitiveCraftOutputId.FloorJoistIronStrap:
                case PrimitiveCraftOutputId.SteelGuyWireBrace:
                    if (TryConsumeSteelOrIronUnits(inv, miningCtrl, 1, includeHardware: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Ankraj / Gergi Halatı / Şeridi için 1× Çelik / Demir Külçe veya Donanım gerekir!";
                    return false;

                case PrimitiveCraftOutputId.IronTampingRod:
                case PrimitiveCraftOutputId.BlacksmithBoxSpannerAndDriftPin:
                    if (TryConsumeSteelOrIronUnits(inv, miningCtrl, 2, includeHardware: true))
                    {
                        return true;
                    }
                    missingMessage = activeOutput == PrimitiveCraftOutputId.IronTampingRod
                        ? "⚠️ Demir Beton Şişi için 2× Çelik / Demir Külçe veya Donanım gerekir!"
                        : "⚠️ Demirci Lokma Anahtarı için 1× Çelik/Demir Külçe + 1× Demir Donanım/Külçe gerekir!";
                    return false;

                default:
                    if (TryConsumeSteelOrIronUnits(inv, miningCtrl, 1, includeHardware: true))
                    {
                        return true;
                    }
                    missingMessage = "⚠️ Çelik Donatı Tezgâhı için 1× Çelik / Dövme Demir Külçesi gerekir!";
                    return false;
            }
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
        }
    }
#endif
}
