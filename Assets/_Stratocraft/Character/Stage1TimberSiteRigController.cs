#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Concrete;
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
    /// Saf C# (.NET 10 ve Unity ortak) Tas/Cam/Celik Istasyonlari ve Santiye Malzeme Yigini (SiteMaterialPile) kayit/simulasyon cekirdegi (0 B/kare GC).
    /// </summary>
    public sealed class SiteStationAndPileRegistry
    {
        public const int MaxSitePiles = 64;
        public const int MaxArchitecturalStations = 64;
        public const int MaxTrackedWindmills = 16;

        public const float StandardPileSupplyRadiusMeters = MortarConstants.SitePileRadiusMeters;          // 8.0m
        public const float CraneBoostedPileSupplyRadiusMeters = MortarConstants.SitePileCraneRadiusMeters; // 14.0m
        public const float MinFurnaceCombustibleClearanceMeters = 1.20f;

        private readonly SiteMaterialPileRecord[] _sitePiles = new SiteMaterialPileRecord[MaxSitePiles];
        private readonly ArchitecturalStationRecord[] _stations = new ArchitecturalStationRecord[MaxArchitecturalStations];
        private readonly byte[] _windmillClinkerInputBatches = new byte[MaxTrackedWindmills];
        private readonly byte[] _windmillReadyCementBags = new byte[MaxTrackedWindmills];
        private readonly float[] _windmillClinkerWorkSec = new float[MaxTrackedWindmills];
        private uint _nextId = 1u;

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
            PrimitiveCraftOutputId.CrushedLimeAggregate
        };

        private static readonly PrimitiveCraftOutputId[] MortarSlakingTroughProfiles =
        {
            PrimitiveCraftOutputId.SlakedLimePaste,
            PrimitiveCraftOutputId.LimeMortarMix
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
        public uint LastModifiedPileId { get; private set; }

        public ReadOnlySpan<SiteMaterialPileRecord> SitePilesSpan => _sitePiles;
        public ReadOnlySpan<ArchitecturalStationRecord> StationsSpan => _stations;

        public void ClearAll()
        {
            Array.Clear(_sitePiles, 0, _sitePiles.Length);
            Array.Clear(_stations, 0, _stations.Length);
            Array.Clear(_windmillClinkerInputBatches, 0, _windmillClinkerInputBatches.Length);
            Array.Clear(_windmillReadyCementBags, 0, _windmillReadyCementBags.Length);
            Array.Clear(_windmillClinkerWorkSec, 0, _windmillClinkerWorkSec.Length);
            ActiveSitePileCount = 0;
            ActiveArchitecturalStationCount = 0;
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

        public int BulkDepositIntoPile(uint pileId, int amountToDeposit)
        {
            if (amountToDeposit <= 0) return 0;
            for (int i = 0; i < _sitePiles.Length; i++)
            {
                ref SiteMaterialPileRecord pile = ref _sitePiles[i];
                if (!pile.IsActive || pile.Id != pileId) continue;
                int free = Math.Max(0, pile.MaxCapacity - pile.CurrentCount);
                int added = Math.Min(free, amountToDeposit);
                pile.CurrentCount += added;
                if (added > 0) LastModifiedPileId = pileId;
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
                LastModifiedPileId = pileId;
                return true;
            }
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
                    bool mixerRunning = st.IsContinuousMixerRunning || maxWindmillOmegaRadPerSec > 0.55f;
                    ConcreteMixKind mixKind = st.ActiveConcreteMix != ConcreteMixKind.None
                        ? st.ActiveConcreteMix
                        : ConcreteMixKind.StructuralC25;
                    st.PotLifeRemainingSec = ConcreteMixChemistryEvaluator.StepPotLifeSeconds(
                        mixKind,
                        st.PotLifeRemainingSec,
                        dt,
                        mixerRunning,
                        out bool justExpired,
                        isCreativeMode,
                        emitLogOnExpire: true);
                    if (justExpired)
                    {
                        st.ReadyOutputCount = 0;
                        st.IsSolidifiedExpiredBatch = true;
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
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);
        private readonly GameObject?[] _stationVisuals = new GameObject?[SiteStationAndPileRegistry.MaxArchitecturalStations];
        private readonly GameObject?[] _pileVisuals = new GameObject?[SiteStationAndPileRegistry.MaxSitePiles];
        private readonly GameObject?[] _pileFillVisuals = new GameObject?[SiteStationAndPileRegistry.MaxSitePiles];
        private readonly int[] _pileVisualRenderedCounts = new int[SiteStationAndPileRegistry.MaxSitePiles];
        private Material? _lastSharedVoxelMat;
        private uint _nextRigId = 1;
        private float _heldLadderY;
        private float _pendingStationStaminaDrain;

        public readonly SiteStationAndPileRegistry StationsAndPiles = new();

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

            StationsAndPiles.ClearAll();
        }

        public void StepStationsAndPiles(float dt, float maxWindmillOmegaRadPerSec = 0f, bool isCreativeMode = false)
        {
            StationsAndPiles.StepStationsAndWindmillClinker(dt, maxWindmillOmegaRadPerSec, isCreativeMode);
            RefreshAllDirtySitePileVisuals(_lastSharedVoxelMat);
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

            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            for (int i = 0; i < span.Length; i++)
            {
                if (!span[i].IsActive || span[i].Id != stationId) continue;
                if (_stationVisuals[i] != null) UnityEngine.Object.Destroy(_stationVisuals[i]);

                GameObject go = new GameObject($"SiteStation_{stationType}_{stationId}");
                go.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDeg, 0f));
                _meshScratch.Clear();
                BuildStationMesh(_meshScratch, stationType);
                Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Station_{stationType}_{stationId}");
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                if (sharedVoxelMat != null) mr.sharedMaterial = sharedVoxelMat;
                BoxCollider bc = go.AddComponent<BoxCollider>();
                if (stationType == ArchitecturalStationType.MasonryKiln || stationType == ArchitecturalStationType.GlassPotFurnace)
                {
                    bc.center = new Vector3(0f, 0.78f, 0f);
                    bc.size = new Vector3(1.50f, 1.56f, 1.50f);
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

                // Sabit alt palet / tekne cercevesi (stok degisse de yeniden uretilmez)
                _meshScratch.Clear();
                BuildSitePileBaseMesh(_meshScratch, pileKind);
                Mesh baseMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_SitePileBase_{pileKind}_{pileId}");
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
            if (_pileVisualRenderedCounts[slotIdx] == pile.CurrentCount) return;

            _pileVisualRenderedCounts[slotIdx] = pile.CurrentCount;

            if (pile.CurrentCount <= 0)
            {
                if (fillGo.activeSelf) fillGo.SetActive(false);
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
            BuildSitePileDynamicFillMesh(_meshScratch, in pile);
            Mesh? existing = mf.sharedMesh;
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch,
                $"Mesh_SitePileFill_{pile.Kind}_{pile.Id}",
                existing);
        }

        private static byte ResolveDefaultMaterialForPileKind(SiteMaterialPileKind kind) => kind switch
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
                    // Ahşap bordür çerçeveli hafriyat alanı
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.84f), new Vector3(0.84f, 0.10f, -0.76f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.84f, 0f,  0.76f), new Vector3(0.84f, 0.10f,  0.84f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3(-0.84f, 0f, -0.76f), new Vector3(-0.76f, 0.10f, 0.76f), MaterialIdCatalog.OakWood);
                    EmitBox(dst, new Vector3( 0.76f, 0f, -0.76f), new Vector3( 0.84f, 0.10f, 0.76f), MaterialIdCatalog.OakWood);
                    break;
                default:
                    // Standart ahşap şantiye paleti (alt kızaklar + üst tahtalar)
                    EmitBox(dst, new Vector3(-0.80f, 0f, -0.76f), new Vector3(-0.66f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.07f, 0f, -0.76f), new Vector3( 0.07f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3( 0.66f, 0f, -0.76f), new Vector3( 0.80f, 0.08f, 0.76f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(dst, new Vector3(-0.82f, 0.08f, -0.80f), new Vector3(0.82f, 0.14f, 0.80f), MaterialIdCatalog.OakWood);
                    break;
            }
        }

        private static void BuildSitePileDynamicFillMesh(List<FacetedVoxelTriangle> dst, in SiteMaterialPileRecord pile)
        {
            int cap = Math.Max(1, pile.MaxCapacity);
            int cur = Math.Clamp(pile.CurrentCount, 0, cap);
            if (cur <= 0) return;

            float ratio = cur / (float)cap;
            byte fillMat = pile.MaterialId != 0 ? pile.MaterialId : ResolveDefaultMaterialForPileKind(pile.Kind);

            switch (pile.Kind)
            {
                case SiteMaterialPileKind.MortarTrough:
                case SiteMaterialPileKind.ConcreteMixingTrough:
                {
                    float topY = Mathf.Lerp(0.22f, 0.63f, ratio);
                    EmitBox(dst, new Vector3(-0.72f, 0.18f, -0.38f), new Vector3(0.72f, topY, 0.38f), fillMat);
                    break;
                }
                case SiteMaterialPileKind.StoneBrickPallet:
                {
                    // 4x4 = 16 blokluk 4 katman (toplam 64): stok azaldikca ust katmanlar blok-blok acikca eksilir!
                    int visibleBlocks = Math.Clamp((int)MathF.Ceiling(ratio * 32.0f), 1, 32);
                    const int cols = 4;
                    const int rows = 2;
                    const int perLayer = cols * rows; // 8 blok/katman * 4 katman = 32 gorsel blok (her 2 tugla = 1 gorunur blok)
                    const float bw = 0.33f;
                    const float bd = 0.64f;
                    const float bh = 0.17f;
                    for (int b = 0; b < visibleBlocks; b++)
                    {
                        int layer = b / perLayer;
                        int rem = b % perLayer;
                        int col = rem % cols;
                        int row = rem / cols;
                        float x0 = -0.70f + col * (bw + 0.025f);
                        float z0 = -0.66f + row * (bd + 0.04f);
                        float y0 = 0.14f + layer * (bh + 0.01f);
                        EmitBox(dst, new Vector3(x0, y0, z0), new Vector3(x0 + bw, y0 + bh, z0 + bd), fillMat);
                    }
                    break;
                }
                case SiteMaterialPileKind.LogStack:
                {
                    int visibleLogs = Math.Clamp((int)MathF.Ceiling(ratio * 12.0f), 1, 12);
                    for (int idx = 0; idx < visibleLogs; idx++)
                    {
                        int layer = idx / 4;
                        int col = idx % 4;
                        float cx = -0.54f + col * 0.36f + (layer % 2) * 0.06f;
                        float y0 = 0.14f + layer * 0.24f;
                        EmitBox(dst, new Vector3(cx - 0.15f, y0, -0.74f), new Vector3(cx + 0.15f, y0 + 0.22f, 0.74f), fillMat);
                    }
                    break;
                }
                case SiteMaterialPileKind.TimberStack:
                {
                    int layers = Math.Clamp((int)MathF.Ceiling(ratio * 8.0f), 1, 8);
                    for (int l = 0; l < layers; l++)
                    {
                        float y0 = 0.14f + l * 0.095f;
                        float inset = (l == layers - 1 && ratio < 0.99f) ? Mathf.Lerp(0.45f, 0f, (ratio * 8.0f) - (layers - 1)) : 0f;
                        EmitBox(dst, new Vector3(-0.72f, y0, -0.74f), new Vector3(0.72f - inset, y0 + 0.075f, 0.74f), fillMat);
                    }
                    break;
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
                        EmitBox(dst, new Vector3(-0.92f, y, z - 0.08f), new Vector3(0.92f, y + 0.14f, z + 0.08f), fillMat);
                    }
                    break;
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
                        float y0 = 0.14f + layer * 0.16f;
                        EmitBox(dst, new Vector3(x0, y0, z0), new Vector3(x0 + 0.62f, y0 + 0.14f, z0 + 0.58f), fillMat);
                    }
                    break;
                }
                case SiteMaterialPileKind.SpoilPile:
                {
                    float h = Mathf.Lerp(0.16f, 0.78f, ratio);
                    float wBase = Mathf.Lerp(0.42f, 0.74f, ratio);
                    EmitBox(dst, new Vector3(-wBase, 0.06f, -wBase), new Vector3(wBase, 0.06f + h * 0.55f, wBase), fillMat);
                    float wTop = wBase * 0.60f;
                    EmitBox(dst, new Vector3(-wTop, 0.06f + h * 0.55f, -wTop), new Vector3(wTop, 0.06f + h, wTop), fillMat);
                    break;
                }
            }
        }

        private static Vector3 GetScaffoldMiniPalletWorldPos(SiteRigInstance rig)
        {
            Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
            return rig.Position + rot * new Vector3(0.56f, ScaffoldPlatformHeightM, 0.56f);
        }

        /// <summary>
        /// Faz R4.2A: Oyuncunun <paramref name="maxDistM"/> mesafesindeki en yakin WoodScaffolding ust kat mini-paletini bulur (0-GC).
        /// </summary>
        public bool TryFindNearbyScaffoldMiniPallet(
            Vector3 playerPos,
            float maxDistM,
            out int rigIdx,
            out int brickCount,
            out int mortarCount)
        {
            rigIdx = -1;
            brickCount = 0;
            mortarCount = 0;
            float bestSq = maxDistM * maxDistM;

            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                if (rig.Kind != TimberSiteRigKind.WoodScaffolding) continue;

                Vector3 palletWorld = GetScaffoldMiniPalletWorldPos(rig);
                float dSq = (playerPos - palletWorld).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    rigIdx = i;
                }
            }

            if (rigIdx < 0) return false;
            brickCount = _rigs[rigIdx].MiniBrickCount;
            mortarCount = _rigs[rigIdx].MiniMortarCount;
            return true;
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
            byte brickMat = rig.MiniBrickMaterialId != 0 ? rig.MiniBrickMaterialId : MaterialIdCatalog.FiredClayBrick;

            // Sol tarafta istiflenmis tugla yigini (2x3 = 6 tugla/katman, 4 katman = 24 tugla)
            int bricks = Math.Clamp(rig.MiniBrickCount, 0, ScaffoldMiniPalletMaxBricks);
            for (int b = 0; b < bricks; b++)
            {
                int layer = b / 6;
                int rem = b % 6;
                int col = rem % 2;
                int row = rem / 2;
                float x0 = -0.32f + col * 0.16f;
                float z0 = -0.30f + row * 0.20f;
                float y0 = 0.06f + layer * 0.095f;
                EmitBox(_meshScratch, new Vector3(x0, y0, z0), new Vector3(x0 + 0.14f, y0 + 0.085f, z0 + 0.18f), brickMat);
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

        public bool TryCycleNearestStationProfile(Vector3 playerPos, out string feedback)
        {
            feedback = string.Empty;
            int stIdx = FindNearestStationIndex(playerPos, 3.4f);
            if (stIdx < 0) return false;
            ArchitecturalStationRecord st = StationsAndPiles.StationsSpan[stIdx];
            return StationsAndPiles.CycleStationProfile(st.Id, 1, out _, out feedback);
        }

        public bool TryGetNearestStationHudHint(Vector3 playerPos, out string hudHint)
        {
            hudHint = string.Empty;
            int stIdx = FindNearestStationIndex(playerPos, 3.4f);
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
            out string feedback)
        {
            feedback = string.Empty;
            int idx = FindNearestRig(playerPos, 3.8f);
            if (idx < 0)
            {
                return TryDismantleNearestStationKeyK(playerPos, holsterCtrl, miningCtrl, out feedback);
            }
            SiteRigInstance rig = _rigs[idx];
            if (!holsterCtrl.IsCreativeMode &&
                rig.PayloadKind != HoistPayloadKind.None &&
                rig.PayloadKind != HoistPayloadKind.TimberLog &&
                rig.LoadedItemCount > 0 &&
                rig.LoadedItemKind != 0)
            {
                holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                    (InventoryItemKind)rig.LoadedItemKind,
                    rig.LoadedItemSubId,
                    rig.LoadedItemCount,
                    miningCtrl);
            }
            if (!holsterCtrl.IsCreativeMode && rig.Kind == TimberSiteRigKind.WoodScaffolding)
            {
                if (rig.MiniBrickCount > 0)
                {
                    holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FiredBrick, 0, rig.MiniBrickCount, miningCtrl);
                    rig.MiniBrickCount = 0;
                }
                if (rig.MiniMortarCount > 0)
                {
                    holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.MortarBucket, 0, rig.MiniMortarCount, miningCtrl);
                    rig.MiniMortarCount = 0;
                }
            }
            RefundRigMaterials(rig, holsterCtrl, miningCtrl);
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
            out string feedback)
        {
            feedback = string.Empty;
            int stIdx = FindNearestStationIndex(playerPos, 3.4f);
            if (stIdx < 0) return false;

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
                switch (removedType)
                {
                    case ArchitecturalStationType.MasonryKiln:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Stone, 4, miningCtrl);
                        break;
                    case ArchitecturalStationType.MasonsChiselTable:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.RoughStoneChunk, MaterialIdCatalog.Stone, 2, miningCtrl);
                        break;
                    case ArchitecturalStationType.GlassPotFurnace:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FiredBrick, 0, 4, miningCtrl);
                        break;
                    case ArchitecturalStationType.SteelRebarBench:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WroughtIronBar, 0, 2, miningCtrl);
                        break;
                    case ArchitecturalStationType.HandQuernStone:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.HandQuernStone, 0, 1, miningCtrl);
                        break;
                    case ArchitecturalStationType.ConcreteMixingTrough:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.ConcreteMixingTrough, 0, 1, miningCtrl);
                        break;
                    case ArchitecturalStationType.MortarSlakingTrough:
                        holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.MortarSlakingTrough, 0, 1, miningCtrl);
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
            out string feedback)
        {
            feedback = string.Empty;
            int idx = FindNearestRig(playerPos, 3.8f);
            if (idx < 0)
            {
                if (!eHeldContinuous &&
                    TryInteractWithNearestStation(playerPos, shiftHeld, holsterCtrl, miningCtrl, out feedback))
                {
                    return true;
                }
                return false;
            }

            SiteRigInstance rig = _rigs[idx];
            if (rig.Kind == TimberSiteRigKind.WoodScaffolding || rig.Kind == TimberSiteRigKind.SimpleWoodenLadder)
            {
                if (!eHeldContinuous &&
                    TryInteractWithNearestStation(playerPos, shiftHeld, holsterCtrl, miningCtrl, out feedback))
                {
                    return true;
                }
                return false;
            }

            // Rampa veya Gin Pole'a GERCEK kutuk veya coklu santiye yuku baglama
            if (!rig.HasLoadedPayload)
            {
                if (eHeldContinuous) return false;

                if (rig.Kind == TimberSiteRigKind.GinPoleHoist && holsterCtrl != null)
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

                    holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(itemKind, subId, deliverCount, miningCtrl);
                    feedback = $"📦 {deliverCount}× {HoistPayloadCatalog.GetTurkishLabel(deliveredKind)} üst katta vinç sepetinden teslim alındı!";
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

        private int FindNearestRig(Vector3 pos, float maxDist)
        {
            int best = -1;
            float bestSq = maxDist * maxDist;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SiteRigInstance rig = _rigs[i];
                Vector3 segA = rig.Position;
                Vector3 segB = rig.Position;
                switch (rig.Kind)
                {
                    case TimberSiteRigKind.GinPoleHoist:
                    {
                        float topH = rig.MaxLiftHeightM > 1.0f ? rig.MaxLiftHeightM : DefaultGinPoleLiftHeightM;
                        segB = rig.Position + Vector3.up * topH;
                        break;
                    }
                    case TimberSiteRigKind.WoodScaffolding:
                        segB = rig.Position + Vector3.up * (ScaffoldPlatformHeightM + 0.85f);
                        break;
                    case TimberSiteRigKind.SimpleWoodenLadder:
                    {
                        Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                        float leanRad = SimpleLadderLeanDeg * Mathf.Deg2Rad;
                        segA = rig.Position + rot * new Vector3(0f, 0f, -0.35f);
                        segB = segA + rot * new Vector3(0f, Mathf.Cos(leanRad) * SimpleLadderHeightM, Mathf.Sin(leanRad) * SimpleLadderHeightM);
                        break;
                    }
                    case TimberSiteRigKind.ParbuckleRamp2To1:
                    {
                        Quaternion rot = Quaternion.Euler(0f, rig.YawDeg, 0f);
                        segA = rig.Position + rot * new Vector3(0f, 0.05f, -2.5f);
                        segB = rig.Position + rot * new Vector3(0f, 3.35f, 1.9f);
                        break;
                    }
                }

                Vector3 ab = segB - segA;
                float abLenSq = ab.sqrMagnitude;
                float t = abLenSq > 1e-6f ? Mathf.Clamp01(Vector3.Dot(pos - segA, ab) / abLenSq) : 0f;
                Vector3 closest = segA + ab * t;
                float dSq = (pos - closest).sqrMagnitude;

                if (rig.HasLoadedPayload && rig.HoistedLogGo != null)
                {
                    float logDSq = (pos - rig.HoistedLogGo.transform.position).sqrMagnitude;
                    if (logDSq < dSq) dSq = logDSq;
                }

                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }
            return best;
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

        private static void RefundRigMaterials(SiteRigInstance rig, Stage1HolsterAndBackpackController holster, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (rig.Kind == TimberSiteRigKind.SimpleWoodenLadder)
            {
                holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.SimpleWoodenLadder, 0, 1, miningCtrl);
                return;
            }
            if (rig.Kind == TimberSiteRigKind.WoodScaffolding && rig.BuiltFromPackagedKit)
            {
                holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.ModularScaffoldingKit, 0, 1, miningCtrl);
                return;
            }
            if (rig.Kind == TimberSiteRigKind.GinPoleHoist && (rig.IsPulleyCraneKit || rig.BuiltFromPackagedKit))
            {
                holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.PulleyCraneKit, 0, 1, miningCtrl);
                return;
            }

            int sticks = rig.Kind == TimberSiteRigKind.WoodScaffolding ? 4 : 2;
            int fiber = rig.Kind == TimberSiteRigKind.GinPoleHoist ? 4 : 2;
            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.Stick, 0, sticks, miningCtrl);
            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.PlantFiber, 0, fiber, miningCtrl);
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

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private int FindNearestStationIndex(Vector3 pos, float maxDistM)
        {
            ReadOnlySpan<ArchitecturalStationRecord> span = StationsAndPiles.StationsSpan;
            float bestSq = maxDistM * maxDistM;
            int best = -1;
            for (int i = 0; i < span.Length; i++)
            {
                ref readonly ArchitecturalStationRecord st = ref span[i];
                if (!st.IsActive) continue;
                Vector3 stPos = new Vector3(st.Position.X, st.Position.Y, st.Position.Z);
                float dSq = (pos - stPos).sqrMagnitude;
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }
            return best;
        }

        public bool TryInteractWithNearestStation(
            Vector3 playerPos,
            bool shiftHeld,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback)
        {
            feedback = string.Empty;
            int stIdx = FindNearestStationIndex(playerPos, 3.4f);
            if (stIdx < 0) return false;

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

            // 1) Hazir ciktilar varsa once topla
            if (st.ReadyOutputCount > 0 &&
                StationsAndPiles.TryCollectStationOutput(st.Id, out PrimitiveCraftOutputId outId, out int collectedCount))
            {
                VisualInventorySlot outSlot = Stage1VisualHotbarAndInventoryUi.BuildSlotForCraftOutput(outId);
                if (outSlot.IsEmpty)
                {
                    if (PrimitiveSurvivalCraftingCatalog.TryResolveCanonicalOutputItemId(outId, out int canonicalId) && canonicalId > 0)
                    {
                        outSlot = new VisualInventorySlot { Kind = (InventoryItemKind)canonicalId, SubId = 0, Count = collectedCount, Durability01 = 1f };
                    }
                    else
                    {
                        outSlot = new VisualInventorySlot { Kind = InventoryItemKind.AshlarBlock, SubId = 0, Count = collectedCount, Durability01 = 1f };
                    }
                }
                inv.TryAddHarvestedWorldItem(outSlot.Kind, outSlot.SubId, collectedCount, miningCtrl, outSlot.ShapeDna);
                string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in outSlot);
                feedback = $"📦 {SiteStationAndPileRegistry.GetStationTurkishName(st.StationType)}: +{collectedCount}× {itemName} alındı!";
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
                                StationsAndPiles.TryStrikeOrOperateStation(st.Id, false, false, isCreativeMode: true, out _, out _, out feedback);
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
                    if (inv.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true) >= 2 &&
                        inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 1)
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, 2, miningCtrl, ignoreSubId: true);
                        inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 1, miningCtrl, ignoreSubId: true);
                        return true;
                    }
                    missingMessage = "⚠️ Pişmiş Tuğla / Kiremit (950°C) için 2× Kil Topağı + 1× Kum Öbeği gerekir!";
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

                case PrimitiveCraftOutputId.LeadedGlassPane:
                    if (inv.CountItemInInventory(InventoryItemKind.SandPile, 0, ignoreSubId: true) >= 2)
                    {
                        inv.TryConsumeItemFromInventory(InventoryItemKind.SandPile, 0, 2, miningCtrl, ignoreSubId: true);
                        return true;
                    }
                    missingMessage = "⚠️ Kurşunlu Cam (1150°C) için 2× Kum Öbeği gerekir!";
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
