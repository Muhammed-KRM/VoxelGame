#nullable enable
using System;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Inventory;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using SysVec3 = System.Numerics.Vector3;
#if UNITY_5_3_OR_NEWER
using System.Collections.Generic;
using Stratocraft.Character.Data;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Rendering;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.WorldGen.Generators;
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
using UnityEngine.Rendering;
#endif

namespace Stratocraft.Character
{
    /// <summary>
    /// Omuzda tasinan agir yapisal yuk veya tugla/harc teknesi (BrickHod) turu.
    /// </summary>
    public enum ShoulderTimberKind : byte
    {
        None = 0,
        RoundLog = 1,
        LongPlankStack = 2,
        BrickHodCarrier = 3
    }

    /// <summary>
    /// Faz R4.2A: Omuz Tugla/Harc Teknesi (BrickHod — ID 131) icindeki yuk turu ve tavan kapasiteleri.
    /// Tek eli bos biraktigi icin 3-nokta merdiven tirmanisina (toplam kutle &lt;= 60 kg iken) izin verir!
    /// </summary>
    public enum BrickHodPayloadKind : byte
    {
        None = 0,
        Bricks = 1,        // Maks 12 FiredBrick / AdobeBrick
        Ashlar = 2,        // Maks 3 AshlarBlock
        MortarBuckets = 3  // Maks 2 MortarBucket
    }

    /// <summary>
    /// Faz R4.2A: Saf C# (.NET 10 ve Unity ortak, 0-GC) Omuz Kutuk/Kalas + BrickHod Tasima,
    /// [G] Acil Yuk Birakma ([R4-DROP]) ve Dik Merdiven 3-Nokta Temas Kontrol Cekirdegi.
    /// </summary>
    public sealed class ShoulderAndBrickHodCarryCore
    {
        public const string LogTagDrop = "[R4-DROP]";
        public const string LogTagLadder = "[R4-LADDER]";
        public const string LogTagR75GlbBind = "[R7.5-GLB-BIND]";
        public const string BrickHodGlbAssetId = "BrickHod";

        public const int MaxShoulderPlankCount = 3;
        public const int MaxBrickHodBricks = 12;
        public const int MaxBrickHodAshlar = 3;
        public const int MaxBrickHodMortarBuckets = 2;
        public const float EmptyBrickHodMassKg = 3.50f;
        public const float MaxLadderClimbMassKg = InventoryWeightAndEncumbranceSystem.HeavyBandMaxMassKg; // 60.0f

        public ShoulderTimberKind CarriedShoulderKind { get; set; }
        public int ShoulderPlankCount { get; set; }
        public readonly float[] ShoulderPlankLengths = new float[MaxShoulderPlankCount];
        public byte ShoulderLogMaterialId { get; set; }
        public float ShoulderLogExactLengthM { get; set; } = 2.4f;
        public float ShoulderLogDiameterM { get; set; } = 0.42f;
        public byte ShoulderLogTenonEndMask { get; set; }

        public BrickHodPayloadKind BrickHodPayload { get; set; }
        public int BrickHodCount { get; set; }
        public byte BrickHodMaterialId { get; set; } = MaterialIdCatalog.FiredClayBrick;

        // Faz U2 (DOK1 IP-5 & DOK4 §3): Merkezi 0-GC iki-el kilidi ve fiziksel tasima durum makinesi
        private PhysicalCarryState _physicalCarry;
        public ref PhysicalCarryState PhysicalCarryRef => ref _physicalCarry;
        public PhysicalCarryState PhysicalCarry => _physicalCarry;
        public float EmergencyDropUnlockTimerSec { get; private set; }

        public bool IsCarryingRoundLog => CarriedShoulderKind == ShoulderTimberKind.RoundLog || _physicalCarry.Kind == CarryKind.RoundLog;
        public bool IsCarryingLongPlanks => (CarriedShoulderKind == ShoulderTimberKind.LongPlankStack && ShoulderPlankCount > 0) ||
                                            _physicalCarry.Kind == CarryKind.TimberBoardStack;
        public bool IsCarryingBrickHod => (CarriedShoulderKind == ShoulderTimberKind.BrickHodCarrier && BrickHodCount > 0 && BrickHodPayload != BrickHodPayloadKind.None) ||
                                          _physicalCarry.Kind == CarryKind.BrickHod;

        public bool IsAnyPhysicalCarryActive => _physicalCarry.IsCarrying || IsCarryingShoulderLog || IsCarryingBrickHod;
        public bool IsCarryingOneHandBucket =>
            _physicalCarry.IsCarrying &&
            _physicalCarry.Kind == CarryKind.DualBuckets &&
            _physicalCarry.TotalUnitCount == 1;
        public bool IsTwoHandsLockedByCarry => (_physicalCarry.IsTwoHandsLocked && !IsCarryingOneHandBucket) || IsCarryingShoulderLog;
        public bool CanSwitchHotbar => _physicalCarry.CanSwitchHotbar() && !IsCarryingShoulderLog && !IsCarryingBrickHod && EmergencyDropUnlockTimerSec <= 0f;
        public bool CanUseToolsOrWeapons => _physicalCarry.CanUseTools() && !IsCarryingShoulderLog && !IsCarryingBrickHod && EmergencyDropUnlockTimerSec <= 0f;
        public bool CanUseOffHandOrBucketPour => IsCarryingOneHandBucket || CanUseToolsOrWeapons;
        public bool CanOpenMenus => (_physicalCarry.CanOpenMenus() || IsCarryingOneHandBucket) && !IsCarryingShoulderLog && !IsCarryingBrickHod;

        public void StepEmergencyDropUnlockTimer(float dtSeconds)
        {
            if (EmergencyDropUnlockTimerSec > 0f && dtSeconds > 0f)
            {
                EmergencyDropUnlockTimerSec = MathF.Max(0f, EmergencyDropUnlockTimerSec - dtSeconds);
            }
        }

        public bool CanRollHeavyLog(
            float logMassKg,
            float upslopeAngleDeg,
            out float rollSpeedMultiplier,
            out string rejectReason)
        {
            if (IsCarryingShoulderLog || IsCarryingBrickHod)
            {
                rollSpeedMultiplier = 0f;
                rejectReason = "Eller dolu iken yerde agir kutuk yuvarlanamaz; once [G] ile eldeki yuku birakin.";
                return false;
            }
            return _physicalCarry.CanRollHeavyLog(logMassKg, upslopeAngleDeg, out rollSpeedMultiplier, out rejectReason);
        }

        /// <summary>
        /// Yalnizca agir ahsap kutuk veya uzun kalas destesi (BrickHod haric — BrickHod 1 eli bos birakir!).
        /// </summary>
        public bool IsCarryingShoulderLog
        {
            get => CarriedShoulderKind == ShoulderTimberKind.RoundLog ||
                   (CarriedShoulderKind == ShoulderTimberKind.LongPlankStack && ShoulderPlankCount > 0) ||
                   _physicalCarry.Kind == CarryKind.RoundLog ||
                   _physicalCarry.Kind == CarryKind.TimberBoardStack;
            set
            {
                if (value)
                {
                    if (CarriedShoulderKind != ShoulderTimberKind.RoundLog && CarriedShoulderKind != ShoulderTimberKind.LongPlankStack)
                    {
                        BrickHodPayload = BrickHodPayloadKind.None;
                        BrickHodCount = 0;
                        CarriedShoulderKind = ShoulderTimberKind.RoundLog;
                    }
                    if (!_physicalCarry.IsCarrying)
                    {
                        float estMass = Math.Clamp(ShoulderLogExactLengthM * 16.0f, 18.0f, 68.0f);
                        _physicalCarry.TryPickupRoundLog(
                            woodSpeciesId: 9,
                            diameterM: Math.Clamp(ShoulderLogDiameterM, 0.12f, 0.85f),
                            lengthM: Math.Clamp(ShoulderLogExactLengthM, 0.50f, 4.50f),
                            massKg: estMass,
                            isCreativeMode: true,
                            emitLog: false);
                    }
                }
                else
                {
                    if (CarriedShoulderKind == ShoulderTimberKind.RoundLog || CarriedShoulderKind == ShoulderTimberKind.LongPlankStack)
                    {
                        CarriedShoulderKind = ShoulderTimberKind.None;
                        ShoulderPlankCount = 0;
                    }
                    if (_physicalCarry.Kind == CarryKind.RoundLog || _physicalCarry.Kind == CarryKind.TimberBoardStack)
                    {
                        _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
                    }
                }
            }
        }

        public bool IsCarryingAnyShoulderCargo => IsCarryingShoulderLog || IsCarryingBrickHod || _physicalCarry.IsCarrying;

        public float ShoulderTimberMassKg =>
            IsCarryingLongPlanks
                ? (_physicalCarry.Kind == CarryKind.TimberBoardStack
                    ? _physicalCarry.TotalMassKg
                    : Math.Clamp(ShoulderPlankCount * ShoulderLogExactLengthM * 14.0f, 12.0f, 65.0f))
                : (IsCarryingRoundLog
                    ? (_physicalCarry.Kind == CarryKind.RoundLog
                        ? _physicalCarry.TotalMassKg
                        : Math.Clamp(ShoulderLogExactLengthM * 16.0f, 18.0f, 68.0f))
                    : 0f);

        public float BrickHodMassKg =>
            IsCarryingBrickHod
                ? (_physicalCarry.Kind == CarryKind.BrickHod
                    ? _physicalCarry.TotalMassKg
                    : EmptyBrickHodMassKg + BrickHodCount * GetBrickHodUnitMassKg(BrickHodPayload))
                : 0f;

        public float TotalShoulderCargoMassKg =>
            _physicalCarry.IsCarrying
                ? MathF.Max(_physicalCarry.TotalMassKg, ShoulderTimberMassKg + BrickHodMassKg)
                : ShoulderTimberMassKg + BrickHodMassKg;

        public static int GetBrickHodMaxCapacity(BrickHodPayloadKind kind) => kind switch
        {
            BrickHodPayloadKind.Bricks => MaxBrickHodBricks,
            BrickHodPayloadKind.Ashlar => MaxBrickHodAshlar,
            BrickHodPayloadKind.MortarBuckets => MaxBrickHodMortarBuckets,
            _ => 0
        };

        public static float GetBrickHodUnitMassKg(BrickHodPayloadKind kind) => kind switch
        {
            BrickHodPayloadKind.Bricks => 3.20f,
            BrickHodPayloadKind.Ashlar => 36.00f,
            BrickHodPayloadKind.MortarBuckets => 20.00f,
            _ => 0f
        };

        public static int MapBrickHodPayloadToCanonicalItemId(BrickHodPayloadKind kind) => kind switch
        {
            BrickHodPayloadKind.Bricks => CanonicalInventoryItemIds.FiredBrick,
            BrickHodPayloadKind.Ashlar => CanonicalInventoryItemIds.AshlarBlock,
            BrickHodPayloadKind.MortarBuckets => CanonicalInventoryItemIds.MortarBucket,
            _ => CanonicalInventoryItemIds.Empty
        };

        public static bool TryMapCanonicalItemIdToBrickHodPayload(int canonicalItemId, out BrickHodPayloadKind kind)
        {
            switch (canonicalItemId)
            {
                case CanonicalInventoryItemIds.FiredBrick:
                case CanonicalInventoryItemIds.AdobeBrick:
                    kind = BrickHodPayloadKind.Bricks;
                    return true;
                case CanonicalInventoryItemIds.AshlarBlock:
                    kind = BrickHodPayloadKind.Ashlar;
                    return true;
                case CanonicalInventoryItemIds.MortarBucket:
                    kind = BrickHodPayloadKind.MortarBuckets;
                    return true;
                default:
                    kind = BrickHodPayloadKind.None;
                    return false;
            }
        }

        public static string GetBrickHodPayloadTurkishName(BrickHodPayloadKind kind) => kind switch
        {
            BrickHodPayloadKind.Bricks => "Pişmiş Tuğla",
            BrickHodPayloadKind.Ashlar => "Kesme Taş",
            BrickHodPayloadKind.MortarBuckets => "Harç Kovası",
            _ => "Boş"
        };

        public void ClearTimberCarry()
        {
            if (CarriedShoulderKind == ShoulderTimberKind.RoundLog || CarriedShoulderKind == ShoulderTimberKind.LongPlankStack)
            {
                CarriedShoulderKind = ShoulderTimberKind.None;
            }
            ShoulderPlankCount = 0;
            ShoulderLogExactLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            if (_physicalCarry.Kind == CarryKind.RoundLog || _physicalCarry.Kind == CarryKind.TimberBoardStack)
            {
                _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
            }
        }

        public void ClearBrickHod()
        {
            if (CarriedShoulderKind == ShoulderTimberKind.BrickHodCarrier)
            {
                CarriedShoulderKind = ShoulderTimberKind.None;
            }
            BrickHodPayload = BrickHodPayloadKind.None;
            BrickHodCount = 0;
            if (_physicalCarry.Kind == CarryKind.BrickHod)
            {
                _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
            }
        }

        public void ClearAllShoulderCargo()
        {
            CarriedShoulderKind = ShoulderTimberKind.None;
            ShoulderPlankCount = 0;
            ShoulderLogExactLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            BrickHodPayload = BrickHodPayloadKind.None;
            BrickHodCount = 0;
            if (_physicalCarry.IsCarrying)
            {
                _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
            }
        }

        public bool TryPickupPhysicalRoundLog(
            byte woodSpeciesId,
            byte materialId,
            float diameterM,
            float lengthM,
            float massKg,
            float moisture01 = 0.35f,
            bool hasTwoPersonHaulerHook = false,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (!_physicalCarry.TryPickupRoundLog(
                    woodSpeciesId, diameterM, lengthM, massKg, moisture01,
                    hasTwoPersonHaulerHook, isCreativeMode, emitLog))
            {
                return false;
            }
            CarriedShoulderKind = ShoulderTimberKind.RoundLog;
            ShoulderLogMaterialId = materialId;
            ShoulderLogExactLengthM = lengthM;
            ShoulderLogDiameterM = diameterM;
            ShoulderPlankCount = 0;
            return true;
        }

        /// <summary>
        /// Faz U2 (DOK1 U5-9): En fazla 3 farkli agac turu/kesitli ahsap kalasi ayni anda kucakla/omuzla.
        /// </summary>
        public bool TryPickupPhysicalTimberBoard(
            byte woodSpeciesId,
            byte materialId,
            float widthM,
            float thicknessM,
            float lengthM,
            float unitMassKg,
            float moisture01 = 0.20f,
            byte millingTier = 2,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (!_physicalCarry.TryPickupTimberBoard(
                    woodSpeciesId, widthM, thicknessM, lengthM, unitMassKg,
                    moisture01, millingTier, isCreativeMode, emitLog))
            {
                return false;
            }
            CarriedShoulderKind = ShoulderTimberKind.LongPlankStack;
            ShoulderLogMaterialId = materialId;
            if (ShoulderPlankCount < MaxShoulderPlankCount)
            {
                ShoulderPlankLengths[ShoulderPlankCount] = lengthM;
                ShoulderPlankCount++;
            }
            ShoulderLogExactLengthM = MathF.Max(ShoulderLogExactLengthM, lengthM);
            return true;
        }

        public bool TryPickupPhysicalBulkOrObject(
            CarryKind carryKind,
            ushort itemKindId,
            ushort count = 1,
            float unitMassKg = 0f,
            ushort subId = 0,
            float moisture01 = 0f,
            uint compositeOrEntityId = 0,
            bool hasTwoPersonHaulerHook = false,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (IsCarryingShoulderLog)
                return false;
            return _physicalCarry.TryPickupBulkOrSingleObject(
                carryKind, itemKindId, count, unitMassKg, subId, moisture01,
                compositeOrEntityId, hasTwoPersonHaulerHook, isCreativeMode, emitLog);
        }

        public bool TryPickupPhysicalFullBucket(
            ushort bucketItemKindId,
            ushort fluidOrMixSubId,
            float unitMassKg = 0f,
            bool emitLog = true)
        {
            if (IsCarryingShoulderLog)
                return false;
            return _physicalCarry.TryPickupFullBucket(bucketItemKindId, fluidOrMixSubId, unitMassKg, emitLog);
        }

        /// <summary>
        /// DEC-02: Agir/fiziksel esyalari (tugla, kerpic, kiremit, kesme tas, dolu beton/harc kovasi,
        /// celik kiris, kutuk/kalas, kapi) dogrudan fiziksel ellere atomik olarak yerlestirir.
        /// allowReplaceExisting=true ([F4] Creative) iken mevcut yuku sifir animasyon kilidiyle temizce degistirir.
        /// </summary>
        public bool TryEquipPhysicalCarryAtomically(
            ushort itemKindId,
            ushort subId = 0,
            int requestedCount = 1,
            bool allowReplaceExisting = true,
            bool isCreativeMode = true)
        {
            if (itemKindId == CanonicalInventoryItemIds.Empty)
                return false;

            int safeReq = Math.Max(1, requestedCount);

            bool isFilledBucket =
                itemKindId == CanonicalInventoryItemIds.FreshConcreteBucket ||
                itemKindId == CanonicalInventoryItemIds.GrobetonLevelingBucket ||
                itemKindId == CanonicalInventoryItemIds.RomanPozzolanaConcreteBucket ||
                itemKindId == CanonicalInventoryItemIds.HydraulicResonanceConcreteBucket ||
                itemKindId == CanonicalInventoryItemIds.MortarBucket ||
                itemKindId == CanonicalInventoryItemIds.RammedEarthMixBucket ||
                (itemKindId == CanonicalInventoryItemIds.ToolFluidBucket && subId != 0);

            if (isFilledBucket)
            {
                int bucketGoal = Math.Clamp(safeReq, 1, PhysicalCarryState.MaxDualBuckets);
                if (allowReplaceExisting)
                {
                    ClearAllShoulderCargo();
                    EmergencyDropUnlockTimerSec = 0f;
                }
                else if (IsCarryingShoulderLog || IsCarryingBrickHod ||
                         (_physicalCarry.IsCarrying && _physicalCarry.Kind != CarryKind.DualBuckets) ||
                         (_physicalCarry.Kind == CarryKind.DualBuckets && _physicalCarry.TotalUnitCount >= PhysicalCarryState.MaxDualBuckets))
                {
                    return false;
                }

                int added = 0;
                for (int i = 0; i < bucketGoal; i++)
                {
                    if (TryPickupPhysicalFullBucket(itemKindId, subId, unitMassKg: 0f, emitLog: false))
                        added++;
                    else
                        break;
                }
                return added > 0;
            }

            if (itemKindId == CanonicalInventoryItemIds.FiredBrick ||
                itemKindId == CanonicalInventoryItemIds.AdobeBrick ||
                itemKindId == CanonicalInventoryItemIds.RoofTile)
            {
                CarryKind targetKind = itemKindId == CanonicalInventoryItemIds.RoofTile
                    ? CarryKind.RoofTileStack
                    : (itemKindId == CanonicalInventoryItemIds.AdobeBrick && subId == 1
                        ? CarryKind.GreenBrickStack
                        : CarryKind.BrickStack);
                int maxCap = targetKind == CarryKind.RoofTileStack
                    ? PhysicalCarryState.MaxBareHandRoofTiles
                    : PhysicalCarryState.MaxBareHandBricks;
                float moisture = targetKind == CarryKind.GreenBrickStack ? 0.22f : 0f;
                int desiredCount = Math.Clamp(safeReq, 1, maxCap);

                bool canTopUpSameStack =
                    _physicalCarry.IsCarrying &&
                    _physicalCarry.Kind == targetKind &&
                    _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry curEntry) &&
                    curEntry.ItemKindId == itemKindId &&
                    curEntry.SubId == subId &&
                    _physicalCarry.TotalUnitCount < maxCap;

                if (allowReplaceExisting)
                {
                    if (canTopUpSameStack && safeReq == 1)
                    {
                        desiredCount = 1;
                    }
                    else
                    {
                        ClearAllShoulderCargo();
                        EmergencyDropUnlockTimerSec = 0f;
                    }
                }
                else
                {
                    if (IsCarryingShoulderLog || IsCarryingBrickHod)
                        return false;
                    if (_physicalCarry.IsCarrying)
                    {
                        if (!canTopUpSameStack)
                            return false;
                        desiredCount = Math.Min(desiredCount, maxCap - _physicalCarry.TotalUnitCount);
                    }
                }

                return TryPickupPhysicalBulkOrObject(
                    targetKind,
                    itemKindId,
                    count: (ushort)Math.Max(1, desiredCount),
                    unitMassKg: 0f,
                    subId: subId,
                    moisture01: moisture,
                    isCreativeMode: isCreativeMode,
                    emitLog: false);
            }

            if (itemKindId == CanonicalInventoryItemIds.AshlarBlock ||
                itemKindId == CanonicalInventoryItemIds.SteelHBeamColumn ||
                itemKindId == CanonicalInventoryItemIds.SteelXBraceAndDeck)
            {
                if (allowReplaceExisting)
                {
                    ClearAllShoulderCargo();
                    EmergencyDropUnlockTimerSec = 0f;
                }
                else if (IsAnyPhysicalCarryActive)
                {
                    return false;
                }

                return TryPickupPhysicalBulkOrObject(
                    CarryKind.AshlarBlock,
                    itemKindId,
                    count: 1,
                    unitMassKg: 0f,
                    subId: subId,
                    isCreativeMode: isCreativeMode,
                    emitLog: false);
            }

            if (itemKindId == CanonicalInventoryItemIds.LogDebarked ||
                itemKindId == CanonicalInventoryItemIds.TimberBeam ||
                itemKindId == CanonicalInventoryItemIds.GroovedTimberPost)
            {
                if (allowReplaceExisting)
                {
                    ClearAllShoulderCargo();
                    EmergencyDropUnlockTimerSec = 0f;
                }
                else if (IsAnyPhysicalCarryActive)
                {
                    return false;
                }

                byte logMat = subId != 0 ? (byte)subId : MaterialIdCatalog.OakWood;
                return TryPickupPhysicalRoundLog(
                    woodSpeciesId: 9,
                    materialId: logMat,
                    diameterM: 0.34f,
                    lengthM: 2.40f,
                    massKg: 48.0f,
                    moisture01: 0.25f,
                    hasTwoPersonHaulerHook: false,
                    isCreativeMode: isCreativeMode,
                    emitLog: false);
            }

            if (itemKindId == CanonicalInventoryItemIds.TimberPlank ||
                itemKindId == CanonicalInventoryItemIds.TimberFormworkBoard)
            {
                if (allowReplaceExisting)
                {
                    if (!IsCarryingLongPlanks || ShoulderPlankCount >= MaxShoulderPlankCount)
                    {
                        ClearAllShoulderCargo();
                        EmergencyDropUnlockTimerSec = 0f;
                    }
                }
                else if (IsAnyPhysicalCarryActive && (!IsCarryingLongPlanks || ShoulderPlankCount >= MaxShoulderPlankCount))
                {
                    return false;
                }

                byte plankMat = subId != 0 ? (byte)subId : MaterialIdCatalog.WoodPlank;
                int boardsToAdd = Math.Clamp(safeReq, 1, MaxShoulderPlankCount - ShoulderPlankCount);
                int addedBoards = 0;
                for (int i = 0; i < boardsToAdd; i++)
                {
                    if (TryPickupPhysicalTimberBoard(
                            woodSpeciesId: 9,
                            materialId: plankMat,
                            widthM: 0.20f,
                            thicknessM: 0.04f,
                            lengthM: 2.40f,
                            unitMassKg: 11.0f,
                            moisture01: 0.18f,
                            millingTier: 2,
                            isCreativeMode: isCreativeMode,
                            emitLog: false))
                    {
                        addedBoards++;
                    }
                    else
                    {
                        break;
                    }
                }
                return addedBoards > 0;
            }

            if (itemKindId == CanonicalInventoryItemIds.DoorKit)
            {
                if (allowReplaceExisting)
                {
                    ClearAllShoulderCargo();
                    EmergencyDropUnlockTimerSec = 0f;
                }
                else if (IsAnyPhysicalCarryActive)
                {
                    return false;
                }

                return TryPickupPhysicalBulkOrObject(
                    CarryKind.CompositeDoor,
                    itemKindId,
                    count: 1,
                    unitMassKg: 28.0f,
                    subId: subId,
                    isCreativeMode: isCreativeMode,
                    emitLog: false);
            }

            if (itemKindId == CanonicalInventoryItemIds.BrickHod)
            {
                if (allowReplaceExisting)
                {
                    ClearAllShoulderCargo();
                    EmergencyDropUnlockTimerSec = 0f;
                }
                else if (IsAnyPhysicalCarryActive)
                {
                    return false;
                }

                return TryPickupPhysicalBulkOrObject(
                    CarryKind.BrickHod,
                    itemKindId,
                    count: 1,
                    unitMassKg: EmptyBrickHodMassKg,
                    subId: subId,
                    isCreativeMode: isCreativeMode,
                    emitLog: false);
            }

            return false;
        }

        /// <summary>
        /// Faz U2 ([G] Acil Birakma — 0.10 s acilma gecisi, sifir kayip; islak yesil tugla sert dususte ClayLump'a doner).
        /// </summary>
        public PhysicalCarryDropBatch EmergencyDropPhysicalCarry(
            bool deformWetGreenBrickToClay = false,
            bool emitLog = true)
        {
            PhysicalCarryDropBatch batch = _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay, emitLog);
            CarriedShoulderKind = ShoulderTimberKind.None;
            ShoulderPlankCount = 0;
            ShoulderLogExactLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            BrickHodPayload = BrickHodPayloadKind.None;
            BrickHodCount = 0;
            if (batch.Count > 0)
            {
                EmergencyDropUnlockTimerSec = PhysicalCarryState.EmergencyDropUnlockTransitionSec;
            }
            return batch;
        }

        /// <summary>
        /// Save/Load v5 kancasi: aktif fiziksel tasima durumunu 104 B olarak yazar (0-GC).
        /// </summary>
        public int WriteActiveCarryStateV5(Span<byte> destination)
        {
            return _physicalCarry.WriteToSpan(destination);
        }

        /// <summary>
        /// Save/Load v5 kancasi: kaydedilmis aktif fiziksel tasima durumunu geri yukler ve omuz durumunu senkronlar.
        /// </summary>
        public void RestorePhysicalCarryState(in PhysicalCarryState loaded)
        {
            ClearAllShoulderCargo();
            _physicalCarry = loaded;
            if (loaded.Kind == CarryKind.RoundLog && loaded.TryGetSubEntry(0, out PhysicalCarrySubEntry logEntry))
            {
                CarriedShoulderKind = ShoulderTimberKind.RoundLog;
                ShoulderLogExactLengthM = logEntry.LengthM > 0.1f ? logEntry.LengthM : 2.4f;
                ShoulderLogDiameterM = logEntry.WidthOrDiameterM > 0.05f ? logEntry.WidthOrDiameterM : 0.42f;
            }
            else if (loaded.Kind == CarryKind.TimberBoardStack)
            {
                CarriedShoulderKind = ShoulderTimberKind.LongPlankStack;
                int n = Math.Min(MaxShoulderPlankCount, loaded.SubEntryCount);
                ShoulderPlankCount = 0;
                for (int i = 0; i < n; i++)
                {
                    if (loaded.TryGetSubEntry(i, out PhysicalCarrySubEntry bEntry))
                    {
                        ShoulderPlankLengths[ShoulderPlankCount++] = bEntry.LengthM > 0.1f ? bEntry.LengthM : 2.0f;
                    }
                }
            }
            else if (loaded.Kind == CarryKind.BrickHod)
            {
                CarriedShoulderKind = ShoulderTimberKind.BrickHodCarrier;
                if (loaded.TryGetSubEntry(0, out PhysicalCarrySubEntry hEntry) &&
                    TryMapCanonicalItemIdToBrickHodPayload(hEntry.ItemKindId, out BrickHodPayloadKind pk))
                {
                    BrickHodPayload = pk;
                    BrickHodCount = loaded.TotalUnitCount;
                }
            }
        }

        public bool TryReadActiveCarryStateV5(ReadOnlySpan<byte> source)
        {
            if (!PhysicalCarryState.TryReadFromSpan(source, out PhysicalCarryState loaded))
                return false;

            RestorePhysicalCarryState(in loaded);
            return true;
        }

        public bool TryLoadBrickHod(
            BrickHodPayloadKind payloadKind,
            int amount,
            out int loadedCount,
            out string feedback,
            byte materialId = 0)
        {
            loadedCount = 0;
            feedback = string.Empty;

            if (payloadKind == BrickHodPayloadKind.None || amount <= 0)
            {
                feedback = "⚠️ Tuğla Teknesine (BrickHod) yüklemek için geçerli malzeme gerekir (Tuğla/Kesme Taş/Harç Kovası).";
                return false;
            }
            if (IsCarryingShoulderLog || (_physicalCarry.IsCarrying && _physicalCarry.Kind != CarryKind.BrickHod))
            {
                feedback = "⚠️ İki elin fiziksel yükle doluyken BrickHod yüklenemez — önce [G] ile bırakın.";
                return false;
            }
            if (IsCarryingBrickHod && BrickHodPayload != payloadKind)
            {
                feedback = $"⚠️ Tuğla Teknesinde zaten {GetBrickHodPayloadTurkishName(BrickHodPayload)} var — farklı malzeme karıştırılamaz!";
                return false;
            }

            int cap = GetBrickHodMaxCapacity(payloadKind);
            int free = Math.Max(0, cap - BrickHodCount);
            if (free <= 0)
            {
                feedback = $"⚠️ Tuğla Teknesi (BrickHod) dolu ({BrickHodCount}/{cap} {GetBrickHodPayloadTurkishName(payloadKind)})!";
                return false;
            }

            loadedCount = Math.Min(free, amount);
            BrickHodPayload = payloadKind;
            BrickHodCount += loadedCount;
            CarriedShoulderKind = ShoulderTimberKind.BrickHodCarrier;
            BrickHodMaterialId = materialId != 0
                ? materialId
                : (payloadKind == BrickHodPayloadKind.Ashlar
                    ? MaterialIdCatalog.CutAshlarStone
                    : (payloadKind == BrickHodPayloadKind.MortarBuckets
                        ? MaterialIdCatalog.LimeWashPlaster
                        : MaterialIdCatalog.FiredClayBrick));

            ushort itemId = (ushort)MapBrickHodPayloadToCanonicalItemId(payloadKind);
            if (_physicalCarry.Kind != CarryKind.BrickHod)
            {
                _physicalCarry.TryPickupBulkOrSingleObject(
                    CarryKind.BrickHod, itemId, (ushort)loadedCount, GetBrickHodUnitMassKg(payloadKind),
                    subId: 0, emitLog: false);
            }
            else
            {
                _physicalCarry.TryLoadIntoBrickHod(itemId, (ushort)loadedCount, GetBrickHodUnitMassKg(payloadKind), subId: 0, emitLog: false);
            }

            feedback = $"🧱 Omuz Tuğla Teknesi (BrickHod): +{loadedCount}× {GetBrickHodPayloadTurkishName(payloadKind)} yüklendi ({BrickHodCount}/{cap} | {BrickHodMassKg:0.0} kg | 1 el merdiven için serbest!).";
            return true;
        }

        public bool TryWithdrawFromBrickHod(int amount, out BrickHodPayloadKind withdrawnKind, out int withdrawnCount)
        {
            withdrawnKind = BrickHodPayloadKind.None;
            withdrawnCount = 0;
            if (!IsCarryingBrickHod || amount <= 0) return false;

            withdrawnKind = BrickHodPayload;
            withdrawnCount = Math.Min(amount, BrickHodCount);
            BrickHodCount -= withdrawnCount;
            if (_physicalCarry.Kind == CarryKind.BrickHod)
            {
                _physicalCarry.TryDepositMatchingUnits(
                    (ushort)MapBrickHodPayloadToCanonicalItemId(withdrawnKind),
                    withdrawnCount,
                    out _,
                    emitLog: false);
            }
            if (BrickHodCount <= 0)
            {
                ClearBrickHod();
            }
            return withdrawnCount > 0;
        }

        /// <summary>
        /// Aktif eldeki esyanin dik merdivende 3-nokta temasina (bos el veya tek el) izin verip vermedigini 0-GC cozumler.
        /// Iki elle tasinan harc/beton/su kovalari, kesme tas bloklari, agir kirisler ve cift-el kiliclar reddedilir.
        /// </summary>
        public static bool IsActiveHandsSingleOrFreeForLadderPure(int activeItemKindId, byte activeItemSubId, int activeItemCount)
        {
            if (activeItemKindId <= 0 || activeItemCount <= 0) return true;
            if (activeItemKindId == CanonicalInventoryItemIds.BrickHod) return true;

            if (activeItemKindId == CanonicalInventoryItemIds.ToolFluidBucket && activeItemSubId != 0) return false;
            if (activeItemKindId == CanonicalInventoryItemIds.ToolFluidCauldron) return false;
            if (activeItemKindId == CanonicalInventoryItemIds.WeaponGreatsword) return false;

            if (InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(activeItemKindId, activeItemSubId, out ItemCarrySpec spec))
            {
                if (spec.CarryTier == CarryTier.ExternalWorldOnly)
                {
                    return false;
                }
                if (spec.CarryTier == CarryTier.HandsAndArms &&
                    (spec.UnitMassKg >= 10.0f ||
                     activeItemKindId == CanonicalInventoryItemIds.TimberFormworkBoard ||
                     activeItemKindId == CanonicalInventoryItemIds.WoodenArchCentering ||
                     activeItemKindId == CanonicalInventoryItemIds.SlidingEarthFormwork))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Faz R4.2A: Dik merdiven 3-nokta temas kurali (0-GC).
        /// Omuz kutugu, uzun kalas destesi, iki elle tutulan agir kova/tas/kiris veya >60 kg (ExhaustingOver60) engellenir;
        /// BrickHod (&lt;= 60 kg) 1 eli serbest biraktigi icin izin verilir!
        /// </summary>
        public bool CanClimbVerticalLadderWithCurrentLoad(
            bool isCreativeMode,
            float totalCarriedMassKg,
            bool isActiveHandsSingleOrFreeForLadder,
            out string blockReason)
        {
            if (isCreativeMode)
            {
                blockReason = string.Empty;
                return true;
            }

            if (IsCarryingRoundLog)
            {
                blockReason = "🪜 Omuzda ağır kütük varken dik merdivene tırmanılamaz! ([G] Acil Bırak)";
                return false;
            }
            if (IsCarryingLongPlanks)
            {
                blockReason = "🪜 Omuzda uzun kalas destesi varken dik merdivene tırmanılamaz! ([G] Acil Bırak)";
                return false;
            }
            if (_physicalCarry.IsTwoHandsLocked)
            {
                blockReason = $"🪜 İki elin dolu ({_physicalCarry.Kind}) — dik merdivene tırmanılamaz! BrickHod veya Vinç kullanın ([G] Acil Bırak)";
                return false;
            }
            if (!isActiveHandsSingleOrFreeForLadder)
            {
                blockReason = "🪜 İki elle taşınan ağır yük/kova/taş ile dik merdivene tırmanılamaz (3-nokta teması gerekir)! ([G] Acil Bırak)";
                return false;
            }
            if (totalCarriedMassKg > MaxLadderClimbMassKg ||
                (_physicalCarry.IsCarrying && !_physicalCarry.CanClimbLadder(MathF.Max(0f, totalCarriedMassKg - _physicalCarry.TotalMassKg), isCreativeMode)))
            {
                blockReason = "🪜 Toplam ağırlık 60 kg sınırını aşıyor (Aşırı Yük) — dik merdivene tırmanılamaz! ([G] Acil Bırak)";
                return false;
            }

            blockReason = string.Empty;
            return true;
        }

        /// <summary>
        /// Saf C# (.NET 10 testleri ve Unity ortak): Tum omuz/BrickHod/agir yukleri sifir esya kaybiyla
        /// birakma ozetini olusturur, durumu temizler ve [R4-DROP] logunu yazar.
        /// </summary>
        public int DropAllCarriedLoadsToWorld(
            SysVec3 dropOrigin,
            out string dropSummary,
            out bool wasHoldingHeavyLoad,
            bool includeActiveTwoHandSlot = false,
            int activeTwoHandItemKindId = 0,
            int activeTwoHandItemCount = 0)
        {
            int droppedTotal = 0;
            wasHoldingHeavyLoad = false;
            string summary = string.Empty;

            if (IsCarryingRoundLog)
            {
                droppedTotal += 1;
                wasHoldingHeavyLoad = true;
                summary = $"RoundLog({ShoulderLogExactLengthM:F2}m)";
                ClearTimberCarry();
            }
            else if (IsCarryingLongPlanks)
            {
                int planks = ShoulderPlankCount;
                droppedTotal += planks;
                wasHoldingHeavyLoad = true;
                summary = $"LongPlanks(x{planks})";
                ClearTimberCarry();
            }
            else if (IsCarryingBrickHod)
            {
                BrickHodPayloadKind hodKind = BrickHodPayload;
                int hodCnt = BrickHodCount;
                droppedTotal += hodCnt;
                wasHoldingHeavyLoad = true;
                summary = $"BrickHod({hodKind}x{hodCnt})";
                ClearBrickHod();
            }
            else if (_physicalCarry.IsCarrying)
            {
                CarryKind activeKind = _physicalCarry.Kind;
                PhysicalCarryDropBatch physBatch = EmergencyDropPhysicalCarry(deformWetGreenBrickToClay: true, emitLog: true);
                droppedTotal += Math.Max(1, physBatch.TotalDroppedUnitCount);
                wasHoldingHeavyLoad = true;
                summary = $"{activeKind}(x{physBatch.TotalDroppedUnitCount})";
            }

            if (includeActiveTwoHandSlot && activeTwoHandItemKindId > 0 && activeTwoHandItemCount > 0)
            {
                droppedTotal += activeTwoHandItemCount;
                wasHoldingHeavyLoad = true;
                string handPart = $"TwoHandItem(id={activeTwoHandItemKindId}x{activeTwoHandItemCount})";
                summary = string.IsNullOrEmpty(summary) ? handPart : $"{summary}+{handPart}";
            }

            dropSummary = summary;
            if (droppedTotal > 0)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTagDrop,
                    nameof(DropAllCarriedLoadsToWorld),
                    $"action=DropAll count={droppedTotal} heavy={wasHoldingHeavyLoad} items={dropSummary} pos=({dropOrigin.X:F2},{dropOrigin.Y:F2},{dropOrigin.Z:F2})");
            }
            return droppedTotal;
        }
    }
}

#if UNITY_5_3_OR_NEWER
namespace Stratocraft.Character
{
    /// <summary>
    /// Paket 4 — Fiziksel Govde Kiliflari + Alt Kemer/Kilif Bari (0: Bos El, 1..9: Silah/Alet/Keski/Matara/Blok),
    /// G Tusu 0.0s Kalici Silah Birakma Havuzu (<c>_droppedWorldItems</c> — ASLA eski esyayi yok etmez!) + E ile Geri Alma,
    /// [I] Tusu The Forest Tarzi 3B Fiziksel Kumas Canta Ortusu Uzerinde 24+9 Gercek 3B Esya Modeli ve Serbest 3B Surukle-Birak
    /// (3D Raycast Plane Drag &amp; Drop — 2B Minecraft penceresi YOKTUR!),
    /// [E] Tusu Yalnizca Mesafe Kontroluyle (&lt;=3.5m) 3B CAS Sandigi Kapak Yayi + Dogrudan 3B Sandik Esya Aktarimi ve Ors Kontrolcusu.
    /// </summary>
    public sealed class Stage1HolsterAndBackpackController
    {
        public struct DroppedWorldItemRecord
        {
            public GameObject VisualObject;
            public VisualInventorySlot SlotData;
            public int OriginalSlotIndex;
            public UniqueEquipmentInstance Equipment;
            public Vector3 Velocity;
            public float RestGroundY;
            public Quaternion BaseFlatRotation;
            public float BottomClearanceY;
            public float ItemRadiusM;
            public bool IsSettled;
            public string DisplayName;
        }

        private const int MaxPileVisualInstances = 16;

        private struct MatSlot3DVisualNode
        {
            public Transform SlotRoot;
            public MeshFilter? PadMeshFilter;
            public Transform ItemTransform;
            public MeshFilter ItemMeshFilter;
            public MeshRenderer ItemMeshRenderer;
            public Transform[]? PileTransforms;
            public MeshFilter[]? PileMeshFilters;
            public MeshRenderer[]? PileMeshRenderers;
            public Vector3 BaseLocalPos;
            public InventoryItemKind CachedKind;
            public byte CachedSubId;
            public int CachedCount;
            public uint CachedShapeSeed;
            public ulong CachedKnapMask;
        }

        public readonly BodyHolsterStateMachine HolsterMachine = new();
        public readonly TacticalClothBackpackSystem BackpackSystem = new();
        public readonly Stage1VisualHotbarAndInventoryUi InventoryUi = new();

        private readonly List<FacetedVoxelTriangle> _heldBlockTris = new(64);
        private readonly List<FacetedVoxelTriangle> _matMeshTris = new(160);
        private readonly List<DroppedWorldItemRecord> _droppedWorldItems = new(16);
        private IReadOnlyDictionary<(int cx, int cz), uint[]>? _lastWorldChunks;
        public IWorldSupportSurfaceQuery? WorldSurfaceQuery { get; set; }
        private float _settledSupportCheckAccum;
        private int _lastCheckedStructureGen = -1;
        private readonly Dictionary<int, Mesh> _matItemMeshCache = new(32);

        private GameObject? _heldMaterialBlockGo;
        private GameObject? _heldToolSwingPivot;
        private float _heldToolSwingAnim01 = -1f;
        private const float HeldToolSwingDurationSec = 0.38f;
        private float _heldToolHitStopSec;

        public void TriggerHeldToolSwing(float hitStopSec = 0.035f)
        {
            _heldToolSwingAnim01 = 0f;
            _heldToolHitStopSec = MathF.Max(0f, hitStopSec);
        }

        private void StepHeldToolSwingPivot(float dt)
        {
            if (_heldToolSwingPivot == null) return;
            if (_heldToolSwingAnim01 < 0f)
            {
                _heldToolSwingPivot.transform.localPosition = Vector3.zero;
                _heldToolSwingPivot.transform.localRotation = Quaternion.identity;
                return;
            }
            if (_heldToolHitStopSec > 0f && _heldToolSwingAnim01 >= 0.42f && _heldToolSwingAnim01 <= 0.58f)
            {
                _heldToolHitStopSec -= MathF.Max(0f, dt);
                return;
            }
            _heldToolSwingAnim01 += MathF.Max(0f, dt) / HeldToolSwingDurationSec;
            if (_heldToolSwingAnim01 >= 1f)
            {
                _heldToolSwingAnim01 = -1f;
                _heldToolSwingPivot.transform.localPosition = Vector3.zero;
                _heldToolSwingPivot.transform.localRotation = Quaternion.identity;
                return;
            }
            float t = _heldToolSwingAnim01;
            float pitchDeg;
            float thrust;
            if (t < 0.30f)
            {
                float u = t / 0.30f;
                pitchDeg = Mathf.Lerp(0f, -18f, u);
                thrust = Mathf.Lerp(0f, -0.04f, u);
            }
            else if (t < 0.58f)
            {
                float u = (t - 0.30f) / 0.28f;
                pitchDeg = Mathf.Lerp(-18f, 54f, u);
                thrust = Mathf.Lerp(-0.04f, 0.10f, u);
            }
            else
            {
                float u = (t - 0.58f) / 0.42f;
                pitchDeg = Mathf.Lerp(54f, 0f, u);
                thrust = Mathf.Lerp(0.10f, 0f, u);
            }
            _heldToolSwingPivot.transform.localPosition = new Vector3(0f, -0.04f * Mathf.Sin(t * Mathf.PI), thrust);
            _heldToolSwingPivot.transform.localRotation = Quaternion.Euler(pitchDeg, 0f, 0f);
        }
        private MeshFilter? _heldMaterialBlockMf;
        private GameObject? _heldBlockHandGloveGo;
        private GameObject? _pickaxeHandGloveGo;
        private GameObject? _axeHandGloveGo;
        private byte _lastHeldBlockMat;
        private int _lastHeldVisualMode;
        private uint _lastHeldShapeSeed;

        private GameObject? _holsteredBeltSwordProxy;
        private GameObject? _holsteredBeltPickaxeProxy;
        private GameObject? _holsteredBackAxeProxy;

        // 3B Kumas Canta Ortusu (Karesiz The Forest Yiginlar + Merkez Uretim Cemberi + Sol Ust 3B Zirh Kosesi)
        private enum MatHitZone : byte
        {
            None = 0,
            Hotbar = 1,
            Backpack = 2,
            CenterCraft = 3,
            Armor = 4
        }

        private Transform? _initializedMatRoot;
        private Transform? _dynamicMatSlotsContainer;
        private readonly MatSlot3DVisualNode[] _hotbar3DMatNodes = new MatSlot3DVisualNode[Stage1VisualHotbarAndInventoryUi.HotbarSlotCount];
        private readonly MatSlot3DVisualNode[] _backpack3DMatNodes = new MatSlot3DVisualNode[Stage1VisualHotbarAndInventoryUi.BackpackSlotCount];
        private readonly MatSlot3DVisualNode[] _centerCraft3DMatNodes = new MatSlot3DVisualNode[Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount];
        private readonly MatSlot3DVisualNode[] _armor3DMatNodes = new MatSlot3DVisualNode[Stage1VisualHotbarAndInventoryUi.ArmorSlotCount];
        private MatSlot3DVisualNode _centerPreview3DNode;
        private MatSlot3DVisualNode _dragged3DItemNode;
        private GameObject? _centerLeatherRingGo;
        private GameObject? _lashingFiberAnimGo;
        private float _centerBindingAnimTimer;
        private bool _centerCraftRequestedFromGui;
        private Mesh? _padHoveredMesh;
        private Mesh? _padSelectedHolsterMesh;
        private Mesh? _beltLoopStrapMesh;
        private Mesh? _centerRingMesh;
        private Mesh? _cachedPickaxeMesh;
        private Mesh? _cachedAxeMesh;
        private Material? _cachedSwordMat;
        private Material? _cachedPickaxeMat;
        private Material? _cachedAxeMat;
        private Transform? _cachedForgedBladeChild;
        private bool _swordLegacyChildScanned;

        private int _hoveredMatSlotIndex = -1;
        private MatHitZone _hoveredMatZone = MatHitZone.None;
        private Vector2 _dragStartMousePos;
        private float _dragStartTime;
        private bool _isClickCarryMode;

        private float _backpackTransferRemainingSec;
        private int _pendingBackpackSlotTarget;
        private byte _pendingBackpackMaterialId;

        /// <summary>0 = Bos El, 1 = Kilic, 2 = Kazma, 3 = Balta, 4 = Elde 3B Insa Blogu, 5 = 4x4x4 Mikro-Keski, 6 = Sivi Matarasi.</summary>
        public int ActiveHolsterSlot { get; private set; } = 0;
        public bool IsSlotKeyCycling => false;

        /// <summary>
        /// Aktif kemer yuvasindaki kilic turunu (WeaponSword=Longsword, WeaponKatana=Katana, WeaponGreatsword=Greatsword, WeaponRapier=Rapier) cozumler.
        /// </summary>
        public bool TryResolveEquippedSwordArchetype(out CombatWeaponArchetype weaponArchetype)
        {
            weaponArchetype = CombatWeaponArchetype.Longsword;
            if (IsAnyPhysicalCarryActive) return false;
            VisualInventorySlot activeSlot = InventoryUi.GetActiveHotbarSlot();
            if (activeSlot.IsEmpty) return false;
            return Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(activeSlot.Kind, out weaponArchetype);
        }

        /// <summary>
        /// Aktif kemer yuvasindaki kilic turunu (int)CombatWeaponArchetype olarak cozumler (0=Longsword, 1=Greatsword, 2=Rapier, 3=Katana).
        /// </summary>
        public bool TryResolveEquippedSwordArchetype(out int weaponArchetypeIndex)
        {
            if (TryResolveEquippedSwordArchetype(out CombatWeaponArchetype arch))
            {
                weaponArchetypeIndex = (int)arch;
                return true;
            }
            weaponArchetypeIndex = 0;
            return false;
        }

        public bool TryConsumeActiveMartialStanceScroll(
            Stage1MatterCrystalAndMiningController? miningCtrl,
            out CombatMartialStance unlockedStance)
        {
            bool consumed = InventoryUi.TryConsumeHeldMartialStanceScroll(miningCtrl, out unlockedStance);
            if (consumed && InventoryUi.GetActiveHotbarSlot().IsEmpty)
            {
                ActiveHolsterSlot = 0;
                HolsterMachine.RequestSheatheToEmptyHands();
            }
            return consumed;
        }
        public bool IsBackpackOpen => BackpackSystem.IsBackpackOpen;
        public float HolsterTransitionRemaining => HolsterMachine.RemainingTransitionSeconds;
        public float BackpackTransferRemainingSec => Mathf.Max(_backpackTransferRemainingSec, InventoryUi.ChannelRemainingSec);
        public int DroppedWorldItemCount => _droppedWorldItems.Count;
        public Transform? HeldMaterialBlockTransform => _heldMaterialBlockGo != null ? _heldMaterialBlockGo.transform : null;
        public string HoveredBackpackTooltip { get; private set; } = string.Empty;
        public int CopperIngotCount { get; private set; } = 12;
        public int IronIngotCount { get; private set; } = 12;
        public int MithrilIngotCount { get; private set; } = 12;

        public const int MaxShoulderPlankCount = ShoulderAndBrickHodCarryCore.MaxShoulderPlankCount;
        public readonly ShoulderAndBrickHodCarryCore CarryCore = new();

        public ShoulderTimberKind CarriedShoulderKind
        {
            get => CarryCore.CarriedShoulderKind;
            set => CarryCore.CarriedShoulderKind = value;
        }

        public int ShoulderPlankCount
        {
            get => CarryCore.ShoulderPlankCount;
            set => CarryCore.ShoulderPlankCount = value;
        }

        public float[] ShoulderPlankLengths => CarryCore.ShoulderPlankLengths;

        public bool IsCarryingShoulderLog
        {
            get => CarryCore.IsCarryingShoulderLog;
            set => CarryCore.IsCarryingShoulderLog = value;
        }

        public bool IsCarryingRoundLog => CarryCore.IsCarryingRoundLog;
        public bool IsCarryingLongPlanks => CarryCore.IsCarryingLongPlanks;
        public BrickHodPayloadKind BrickHodPayload => CarryCore.BrickHodPayload;
        public int BrickHodCount => CarryCore.BrickHodCount;
        public bool IsCarryingBrickHod => CarryCore.IsCarryingBrickHod;
        public float BrickHodMassKg => CarryCore.BrickHodMassKg;
        public ref PhysicalCarryState PhysicalCarryRef => ref CarryCore.PhysicalCarryRef;
        public PhysicalCarryState PhysicalCarry => CarryCore.PhysicalCarry;
        public bool IsAnyPhysicalCarryActive => CarryCore.IsAnyPhysicalCarryActive;
        public bool IsCarryingOneHandBucket => CarryCore.IsCarryingOneHandBucket;
        public bool IsTwoHandsLockedByCarry => CarryCore.IsTwoHandsLockedByCarry;
        public bool CanSwitchHotbarNow => CarryCore.CanSwitchHotbar;
        public bool CanUseToolsOrWeaponsNow => CarryCore.CanUseToolsOrWeapons;
        public bool CanUseOffHandOrBucketPourNow => CarryCore.CanUseOffHandOrBucketPour;
        public bool CanOpenMenusNow => CarryCore.CanOpenMenus;
        public float EmergencyDropUnlockRemainingSec => CarryCore.EmergencyDropUnlockTimerSec;

        /// <summary>
        /// DEC-02: [F4] Yaratici katalog tiklamalarinda tugla/kiremit/tas/dolu kova/celik kiris gibi
        /// fiziksel-tek esyalari hotbar yerine dogrudan oyuncunun fiziksel ellerine atomik olarak yerlestirir
        /// (mevcut tasinan yuku temizce degistirir, animasyon kilidi olusturmaz).
        /// </summary>
        public bool TrySpawnCreativePhysicalCarryToHands(
            InventoryItemKind kind,
            byte subId = 0,
            int requestedCount = 1,
            GameObject? playerBodyRoot = null,
            UnityEngine.Camera? playerCamera = null,
            Material? sharedVoxelMat = null)
        {
            return TryEquipPhysicalCarryToHandsInternal(
                kind,
                subId,
                requestedCount,
                allowReplaceExisting: true,
                isCreativeMode: true,
                playerBodyRoot,
                playerCamera,
                sharedVoxelMat);
        }

        private bool TryEquipPhysicalCarryToHandsInternal(
            InventoryItemKind kind,
            byte subId,
            int requestedCount,
            bool allowReplaceExisting,
            bool isCreativeMode,
            GameObject? playerBodyRoot = null,
            UnityEngine.Camera? playerCamera = null,
            Material? sharedVoxelMat = null)
        {
            if (!CarryCore.TryEquipPhysicalCarryAtomically(
                    (ushort)kind,
                    subId,
                    requestedCount,
                    allowReplaceExisting,
                    isCreativeMode))
            {
                return false;
            }

            HolsterMachine.RequestSheatheToEmptyHands();
            ActiveHolsterSlot = 0;
            InventoryUi.SelectHotbarSlot(-1);

            UnityEngine.Camera? camRef = playerCamera ?? _lastShoulderCamera;
            GameObject? bodyRef = playerBodyRoot ?? _lastShoulderBodyRoot;
            Material? matRef = sharedVoxelMat ?? _lastShoulderMat;
            bool isNonShoulderPhysical = CarryCore.PhysicalCarry.IsCarrying && !IsCarryingShoulderLog && !IsCarryingBrickHod;
            bool isFirstPersonClose = camRef != null &&
                (bodyRef == null ||
                 Vector3.Distance(camRef.transform.position, bodyRef.transform.position + Vector3.up * 1.45f) < 0.85f);
            GameObject? attachRoot = (isNonShoulderPhysical && isFirstPersonClose && camRef != null)
                ? camRef.gameObject
                : (bodyRef ?? (camRef != null ? camRef.gameObject : null));
            if (attachRoot != null)
            {
                byte carryMat = IsCarryingBrickHod
                    ? CarryCore.BrickHodMaterialId
                    : (IsCarryingShoulderLog
                        ? CarryCore.ShoulderLogMaterialId
                        : ResolvePhysicalCarryVisualMaterial(CarryCore.PhysicalCarry.Kind, (ushort)kind, subId, 0f));
                EnsureShoulderTimberLogProxyInitialized(attachRoot, matRef, carryMat);
            }
            RecalculateTotalCarriedMassKg(0f);
            return true;
        }

        public bool CanRollHeavyLog(float logMassKg, float upslopeAngleDeg, out float speedMult, out string rejectReason)
            => CarryCore.CanRollHeavyLog(logMassKg, upslopeAngleDeg, out speedMult, out rejectReason);

        public int WriteActivePhysicalCarryV5(Span<byte> destination)
            => CarryCore.WriteActiveCarryStateV5(destination);

        public bool TryReadActivePhysicalCarryV5(ReadOnlySpan<byte> source)
            => CarryCore.TryReadActiveCarryStateV5(source);

        public void RestorePhysicalCarryState(in PhysicalCarryState loaded)
        {
            CarryCore.RestorePhysicalCarryState(in loaded);
            if (CarryCore.IsCarryingAnyShoulderCargo)
            {
                byte matId = CarryCore.IsCarryingBrickHod ? CarryCore.BrickHodMaterialId : CarryCore.ShoulderLogMaterialId;
                if (_lastShoulderBodyRoot != null)
                {
                    EnsureShoulderTimberLogProxyInitialized(_lastShoulderBodyRoot, _lastShoulderMat, matId);
                }
            }
            else
            {
                _wasCarryingBrickHodVisual = false;
                if (_shoulderTimberLogProxyGo != null && _shoulderTimberLogProxyGo.activeSelf)
                {
                    _shoulderTimberLogProxyGo.SetActive(false);
                }
            }
            RecalculateTotalCarriedMassKg(0f);
        }

        public byte ShoulderLogMaterialId
        {
            get => CarryCore.ShoulderLogMaterialId;
            set => CarryCore.ShoulderLogMaterialId = value;
        }

        public float ShoulderLogExactLengthM
        {
            get => CarryCore.ShoulderLogExactLengthM;
            set => CarryCore.ShoulderLogExactLengthM = value;
        }

        public float ShoulderLogDiameterM
        {
            get => CarryCore.ShoulderLogDiameterM;
            set => CarryCore.ShoulderLogDiameterM = value;
        }

        public byte ShoulderLogTenonEndMask
        {
            get => CarryCore.ShoulderLogTenonEndMask;
            set => CarryCore.ShoulderLogTenonEndMask = value;
        }

        public float ShoulderLogMassKg => CarryCore.TotalShoulderCargoMassKg;

        /// <summary>
        /// Aktif elin dik merdiven 3-nokta temasi icin uygun olup olmadigini (bos el, tek el alet veya omuzda BrickHod) dondurur.
        /// </summary>
        public bool IsActiveHandsSingleOrFreeForLadder
        {
            get
            {
                VisualInventorySlot activeSlot = InventoryUi.GetActiveHotbarSlot();
                if (activeSlot.IsEmpty) return true;
                return ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                    (int)activeSlot.Kind,
                    activeSlot.SubId,
                    activeSlot.Count);
            }
        }

        private GameObject? _shoulderTimberLogProxyGo;
        private CarryKind _lastBuiltPhysicalCarryKind;
        private ushort _lastBuiltPhysicalCarryItemId;
        private ushort _lastBuiltPhysicalCarryCount;
        private ushort _lastBuiltPhysicalCarrySubId;
        private int _lastBuiltPhysicalCarryTotalUnits;
        private byte _lastBuiltPhysicalCarryMoisturePct;
        private bool _lastBuiltAttachedToCamera;
        private GameObject? _lastShoulderBodyRoot;
        private UnityEngine.Camera? _lastShoulderCamera;
        private Material? _lastShoulderMat;
        private Mesh? _cachedShoulderBrickHodSourceMesh;
        private Mesh? _cachedShoulderBrickHodGlbMesh;
        private int _cachedShoulderBrickHodTris;
        private bool _wasCarryingBrickHodVisual;

        public void ClearCarriedShoulderLog()
        {
            CarryCore.ClearTimberCarry();
            if (!CarryCore.IsCarryingAnyShoulderCargo && _shoulderTimberLogProxyGo != null && _shoulderTimberLogProxyGo.activeSelf)
            {
                _shoulderTimberLogProxyGo.SetActive(false);
            }
        }

        public bool TryLoadBrickHod(
            BrickHodPayloadKind payloadKind,
            int count,
            out int loadedCount,
            out string feedback,
            byte materialId = 0,
            GameObject? playerBodyRoot = null,
            Material? sharedVoxelMat = null)
        {
            if (!CarryCore.TryLoadBrickHod(payloadKind, count, out loadedCount, out feedback, materialId))
            {
                return false;
            }
            EnsureShoulderTimberLogProxyInitialized(playerBodyRoot ?? _lastShoulderBodyRoot, sharedVoxelMat ?? _lastShoulderMat, CarryCore.BrickHodMaterialId);
            RecalculateTotalCarriedMassKg(0f);
            return true;
        }

        public bool TryWithdrawFromBrickHod(
            int count,
            out BrickHodPayloadKind withdrawnKind,
            out int withdrawnCount,
            GameObject? playerBodyRoot = null,
            Material? sharedVoxelMat = null)
        {
            if (!CarryCore.TryWithdrawFromBrickHod(count, out withdrawnKind, out withdrawnCount))
            {
                return false;
            }

            if (IsCarryingBrickHod)
            {
                EnsureShoulderTimberLogProxyInitialized(playerBodyRoot ?? _lastShoulderBodyRoot, sharedVoxelMat ?? _lastShoulderMat, CarryCore.BrickHodMaterialId);
            }
            else
            {
                _wasCarryingBrickHodVisual = false;
                if (_shoulderTimberLogProxyGo != null && _shoulderTimberLogProxyGo.activeSelf)
                {
                    _shoulderTimberLogProxyGo.SetActive(false);
                }
            }

            RecalculateTotalCarriedMassKg(0f);
            return true;
        }

        /// <summary>
        /// Faz R4.2A: Dik merdiven 3-nokta temas kurali.
        /// Omuz kutugu, uzun kalas destesi, iki elli kova/tas/kiris veya > 60 kg (ExhaustingOver60) engellenir;
        /// BrickHod (&lt;= 60 kg) 1 eli serbest biraktigi icin izin verilir!
        /// </summary>
        public bool CanClimbVerticalLadderWithCurrentLoad(bool isCreativeMode, out string blockReason)
        {
            return CarryCore.CanClimbVerticalLadderWithCurrentLoad(
                isCreativeMode,
                TotalCarriedMassKg,
                IsActiveHandsSingleOrFreeForLadder,
                out blockReason);
        }

        /// <summary>
        /// Faz R4.2A: [G] Acil Yuk Birakma — omuz kutugu, uzun kalas destesi, BrickHod yuku veya aktif iki elli agir yuku
        /// sifir esya kaybiyla (_droppedWorldItems havuzuna / ayak dibine) birakir ve [R4-DROP] loglar.
        /// </summary>
        public int DropAllCarriedLoadsToWorld(Vector3 dropOrigin, out string dropSummary, out bool wasHoldingHeavyLoad)
        {
            int droppedTotal = 0;
            wasHoldingHeavyLoad = false;
            string summary = string.Empty;
            int scatterIdx = 0;

            if (IsCarryingRoundLog)
            {
                byte mat = ShoulderLogMaterialId != 0 ? ShoulderLogMaterialId : MaterialIdCatalog.OakWood;
                float len = ShoulderLogExactLengthM;
                var slot = new VisualInventorySlot { Kind = InventoryItemKind.LogDebarked, SubId = mat, Count = 1, Durability01 = 1f };
                SpawnDroppedSlotAtFootOrigin(in slot, dropOrigin, scatterIdx++);
                CarryCore.ClearTimberCarry();
                droppedTotal += 1;
                wasHoldingHeavyLoad = true;
                summary = $"RoundLog({len:F2}m)";
            }
            else if (IsCarryingLongPlanks)
            {
                byte mat = ShoulderLogMaterialId != 0 ? ShoulderLogMaterialId : MaterialIdCatalog.WoodPlank;
                int planks = ShoulderPlankCount;
                var slot = new VisualInventorySlot { Kind = InventoryItemKind.TimberPlank, SubId = mat, Count = planks, Durability01 = 1f };
                SpawnDroppedSlotAtFootOrigin(in slot, dropOrigin, scatterIdx++);
                CarryCore.ClearTimberCarry();
                droppedTotal += planks;
                wasHoldingHeavyLoad = true;
                summary = $"LongPlanks(x{planks})";
            }
            else if (IsCarryingBrickHod)
            {
                BrickHodPayloadKind hodKind = BrickHodPayload;
                int hodCnt = BrickHodCount;
                InventoryItemKind itemKind = (InventoryItemKind)ShoulderAndBrickHodCarryCore.MapBrickHodPayloadToCanonicalItemId(hodKind);
                if (itemKind != InventoryItemKind.Empty && hodCnt > 0)
                {
                    var slot = new VisualInventorySlot { Kind = itemKind, SubId = 0, Count = hodCnt, Durability01 = 1f };
                    SpawnDroppedSlotAtFootOrigin(in slot, dropOrigin, scatterIdx++);
                }
                CarryCore.ClearBrickHod();
                droppedTotal += hodCnt;
                wasHoldingHeavyLoad = true;
                summary = $"BrickHod({hodKind}x{hodCnt})";
            }

            if (!IsActiveHandsSingleOrFreeForLadder)
            {
                int selIdx = InventoryUi.SelectedHotbarIndex;
                if (selIdx >= 0 && selIdx < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount && !InventoryUi.HotbarSlots[selIdx].IsEmpty)
                {
                    VisualInventorySlot heavyHandSlot = InventoryUi.HotbarSlots[selIdx];
                    InventoryUi.HotbarSlots[selIdx] = default;
                    SpawnDroppedSlotAtFootOrigin(in heavyHandSlot, dropOrigin, scatterIdx++);
                    droppedTotal += heavyHandSlot.Count;
                    wasHoldingHeavyLoad = true;
                    string handPart = $"TwoHandItem({heavyHandSlot.Kind}x{heavyHandSlot.Count})";
                    summary = string.IsNullOrEmpty(summary) ? handPart : $"{summary}+{handPart}";
                }
            }

            _wasCarryingBrickHodVisual = false;
            if (_shoulderTimberLogProxyGo != null && _shoulderTimberLogProxyGo.activeSelf)
            {
                _shoulderTimberLogProxyGo.SetActive(false);
            }

            RecalculateTotalCarriedMassKg(0f);
            dropSummary = summary;
            if (droppedTotal > 0)
            {
                RevisionDiagnosticLogger.LogEvent(
                    ShoulderAndBrickHodCarryCore.LogTagDrop,
                    nameof(DropAllCarriedLoadsToWorld),
                    $"action=DropAll count={droppedTotal} heavy={wasHoldingHeavyLoad} items={dropSummary} pos=({dropOrigin.x:F2},{dropOrigin.y:F2},{dropOrigin.z:F2})");
            }
            return droppedTotal;
        }

        private void SpawnDroppedSlotAtFootOrigin(in VisualInventorySlot droppedSlot, Vector3 dropOrigin, int scatterIndex)
        {
            if (droppedSlot.IsEmpty || droppedSlot.Count <= 0) return;

            string displayName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in droppedSlot, null);
            int seq = _droppedWorldItems.Count;
            GameObject droppedGo = new GameObject($"DroppedWorldItem_{droppedSlot.Kind}_{seq}");

            float angleRad = (scatterIndex * 72f + seq * 29f) * Mathf.Deg2Rad;
            float radial = 0.42f + (scatterIndex % 3) * 0.16f;
            Vector3 spawnPos = new Vector3(
                dropOrigin.x + Mathf.Cos(angleRad) * radial,
                dropOrigin.y + 0.36f,
                dropOrigin.z + Mathf.Sin(angleRad) * radial);

            PhysicalItemArchetype dropPhysArch = droppedSlot.MapToPhysicalArchetype();
            PhysicalItemShapeDna dropDna = droppedSlot.GetEffectiveShapeDna();
            Mesh? catalogDropMesh = PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh(
                (int)droppedSlot.Kind, droppedSlot.SubId, in dropDna, out Vector3 glbNatScale);
            Mesh itemMesh;
            Quaternion flatYawRot = Quaternion.Euler(0f, seq * 31f, 0f);
            if (catalogDropMesh != null)
            {
                itemMesh = catalogDropMesh;
                PhysicalItemArchetype scaleArch = dropPhysArch != PhysicalItemArchetype.None
                    ? dropPhysArch
                    : (PhysicalItemArchetype)ItemVisualCatalogRegistry.GetEntryRef((int)droppedSlot.Kind).FallbackArchetypeId;
                droppedGo.transform.localScale = scaleArch != PhysicalItemArchetype.None
                    ? PhysicalItemMeshFactory.GetWorldGroundScale(scaleArch, glbNatScale)
                    : glbNatScale * ItemVisualCatalogRegistry.GetEntryRef((int)droppedSlot.Kind).WorldScaleMultiplier;
                droppedGo.transform.rotation = flatYawRot;
            }
            else if (dropPhysArch != PhysicalItemArchetype.None && dropPhysArch != PhysicalItemArchetype.ArchitecturalBlock)
            {
                itemMesh = PhysicalItemMeshFactory.GetOrCreateMesh(dropPhysArch, droppedSlot.SubId, in dropDna, out Vector3 naturalScale);
                droppedGo.transform.localScale = PhysicalItemMeshFactory.GetWorldGroundScale(dropPhysArch, naturalScale);
                droppedGo.transform.rotation = flatYawRot;
            }
            else
            {
                GetSlot3DPoseAndScale(in droppedSlot, isHotbarSlot: false, out _, out Quaternion baseRot, out Vector3 matScale);
                flatYawRot = Quaternion.Euler(0f, seq * 31f, 0f) * baseRot;
                droppedGo.transform.localScale = matScale * 2.8f;
                droppedGo.transform.rotation = flatYawRot;
                itemMesh = GetOrCreate3DMatMeshForSlot(in droppedSlot);
            }

            droppedGo.transform.position = spawnPos;
            droppedGo.AddComponent<MeshFilter>().sharedMesh = itemMesh;
            MeshRenderer mr = droppedGo.AddComponent<MeshRenderer>();
            if (_lastShoulderMat != null) mr.sharedMaterial = _lastShoulderMat;

            Bounds localB = itemMesh != null ? itemMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.25f);
            Vector3 scaledExt = Vector3.Scale(localB.extents, droppedGo.transform.localScale);
            float bottomClearance = Mathf.Max(0.08f, scaledExt.y + 0.03f);
            float itemRadius = Mathf.Clamp(Mathf.Max(scaledExt.x, scaledExt.z) * 0.65f, 0.06f, 0.30f);

            float groundY = dropOrigin.y + bottomClearance;
            if (WorldSurfaceQuery != null &&
                WorldSurfaceQuery.TrySampleHighestSupportBelow(
                    new SysVec3(spawnPos.x, dropOrigin.y + 0.55f, spawnPos.z),
                    dropOrigin.y + 1.2f,
                    itemRadius,
                    out WorldSurfaceHit hit) && hit.HasHit)
            {
                groundY = hit.SurfaceY + bottomClearance;
            }

            _droppedWorldItems.Add(new DroppedWorldItemRecord
            {
                VisualObject = droppedGo,
                SlotData = droppedSlot,
                OriginalSlotIndex = 4,
                Equipment = default,
                Velocity = new Vector3(Mathf.Cos(angleRad) * 0.65f, 0.45f, Mathf.Sin(angleRad) * 0.65f),
                RestGroundY = groundY,
                BaseFlatRotation = flatYawRot,
                BottomClearanceY = bottomClearance,
                ItemRadiusM = itemRadius,
                IsSettled = false,
                DisplayName = displayName
            });
        }

        public bool TryPushShoulderPlank(float exactLengthM, byte woodMat, GameObject? playerBodyRoot = null, Material? sharedVoxelMat = null)
        {
            if (IsCarryingRoundLog) return false;
            if (ShoulderPlankCount >= MaxShoulderPlankCount) return false;
            float clamped = Mathf.Clamp(exactLengthM, 1.0f, 6.0f);
            ShoulderPlankLengths[ShoulderPlankCount++] = clamped;
            CarriedShoulderKind = ShoulderTimberKind.LongPlankStack;
            ShoulderLogMaterialId = woodMat != 0 ? woodMat : MaterialIdCatalog.WoodPlank;
            ShoulderLogExactLengthM = clamped;
            ShoulderLogDiameterM = 0.30f;
            ShoulderLogTenonEndMask = 0;
            HolsterMachine.RequestSheatheToEmptyHands();
            ActiveHolsterSlot = 0;
            InventoryUi.SelectHotbarSlot(-1);
            EnsureShoulderTimberLogProxyInitialized(playerBodyRoot ?? _lastShoulderBodyRoot, sharedVoxelMat ?? _lastShoulderMat, ShoulderLogMaterialId);
            return true;
        }

        public bool TryPopShoulderPlank(out float exactLengthM, out byte woodMat, GameObject? playerBodyRoot = null, Material? sharedVoxelMat = null)
        {
            exactLengthM = 0f;
            woodMat = MaterialIdCatalog.WoodPlank;
            if (!IsCarryingLongPlanks) return false;
            int last = ShoulderPlankCount - 1;
            exactLengthM = ShoulderPlankLengths[last];
            woodMat = ShoulderLogMaterialId != 0 ? ShoulderLogMaterialId : MaterialIdCatalog.WoodPlank;
            ShoulderPlankCount--;
            if (ShoulderPlankCount <= 0)
            {
                ClearCarriedShoulderLog();
            }
            else
            {
                ShoulderLogExactLengthM = ShoulderPlankLengths[ShoulderPlankCount - 1];
                EnsureShoulderTimberLogProxyInitialized(playerBodyRoot ?? _lastShoulderBodyRoot, sharedVoxelMat ?? _lastShoulderMat, woodMat);
            }
            return true;
        }

        private bool _isCreativeMode;
        public bool IsCreativeMode
        {
            get => _isCreativeMode;
            set
            {
                _isCreativeMode = value;
                InventoryUi.IsCreativeMode = value;
            }
        }
        private int _survivalEarnedCrystalTier;

        public float TotalCarriedMassKg => InventoryUi.TotalCarriedMassKg;
        public float CurrentBackpackMassKg => InventoryUi.CurrentBackpackMassKg;
        public EncumbranceBand CurrentEncumbranceBand => InventoryUi.CurrentEncumbranceBand;
        public EncumbranceSnapshot CurrentEncumbranceSnapshot => InventoryUi.CurrentEncumbranceSnapshot;
        public string LastCarryRejectReason => InventoryUi.LastCarryRejectReason;

        /// <summary>
        /// DOK1 §2.2 &amp; R1.2: HotbarSlots[9] + BackpackSlots[24] + Kusanilan Zirh/Giysi[4] + aktif el + Omuz Kutugu/Kalas
        /// toplamini 0 B/kare GC ile hesaplar ve UI/Hareket katmanini tekil kaynakla senkronlar.
        /// </summary>
        public float RecalculateTotalCarriedMassKg(float wetness01 = 0f)
        {
            InventoryUi.IsCreativeMode = _isCreativeMode;
            float hotbarKg = InventoryUi.ComputeHotbarMassKg();
            float backpackKg = InventoryUi.ComputeBackpackMassKg();
            float armorKg = InventoryUi.ComputeEquippedArmorMassKg();

            float legacyStoredKg = 0f;
            var storedList = BackpackSystem.StoredEquipment;
            for (int i = 0; i < storedList.Count; i++)
            {
                legacyStoredKg += Mathf.Max(0f, storedList[i].MassKg);
            }

            // Aktif el yuvasindaki esya zaten HotbarSlots[9] icinde toplandi; yalnizca Hotbar disi kilif silahi aktifse ekle
            float activeNonHotbarHandheldKg = 0f;
            if (ActiveHolsterSlot > 0 && InventoryUi.GetActiveHotbarSlot().IsEmpty)
            {
                activeNonHotbarHandheldKg = Mathf.Max(0f, HolsterMachine.GetHolsteredWeapon((HolsterSlotIndex)ActiveHolsterSlot).MassKg);
            }

            float wetMult = 1.0f + Mathf.Clamp01(wetness01) * 0.10f;
            float totalKg = (hotbarKg + backpackKg + armorKg + legacyStoredKg + activeNonHotbarHandheldKg + ShoulderLogMassKg) * wetMult;
            EncumbranceSnapshot snap = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(totalKg, _isCreativeMode);
            InventoryUi.UpdateCarriedMassSnapshot(totalKg, backpackKg, snap);
            return totalKg;
        }

        public void ToggleCreativeMode(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Transform? playerTransform = null,
            Material? sharedVoxelMat = null)
        {
            IsCreativeMode = !IsCreativeMode;
            if (IsCreativeMode)
            {
                RecalculateTotalCarriedMassKg(0f);
                _survivalEarnedCrystalTier = miningCtrl.CurrentCrystalTier;
                miningCtrl.AwakenOrUpgradeCrystalToTier(5);
                miningCtrl.LastFeedbackText =
                    "★ [F4] YARATICI MOD AKTİF: ∞ Can & Stamina | Çift [Space] Uçuş | [C] Kristal Her Şeyi Kırar | [Tab] Katalog!";
            }
            else
            {
                InventoryUi.IsCreativeCatalogOpen = false;
                int evictedGroups = EvictForbiddenCreativeItemsToGroundOnSurvivalExit(
                    playerTransform ?? (_lastShoulderBodyRoot != null ? _lastShoulderBodyRoot.transform : null),
                    sharedVoxelMat ?? _lastShoulderMat,
                    miningCtrl);
                RecalculateTotalCarriedMassKg(0f);
                miningCtrl.AwakenOrUpgradeCrystalToTier(_survivalEarnedCrystalTier);
                if (miningCtrl.CurrentCrystalTier <= 0)
                {
                    miningCtrl.IsCrystalActive = false;
                }
                miningCtrl.LastFeedbackText = evictedGroups > 0
                    ? $"[F4] HAYATTA KALMA MODU AKTİF: {evictedGroups} B/C sınıfı veya 35 kg üstü yığın silinmeden önünüze yere bırakıldı! (Kristal T{miningCtrl.CurrentCrystalTier})"
                    : $"[F4] HAYATTA KALMA MODU AKTİF: Gerçek kristal kademeniz (T{miningCtrl.CurrentCrystalTier}) ve hayatta kalma kuralları devrede.";
            }
        }

        /// <summary>
        /// Faz U2 (DOK1 U5-4): [F4] Yaratici moddan cikista Survival'da yasak B/C sinifi (PocketMaxStack==0) ve
        /// 35 kg asan esyalari tek bir adet bile silmeden PhysicalCarryState.CreativeExitDropList ile yere birakir.
        /// </summary>
        private int EvictForbiddenCreativeItemsToGroundOnSurvivalExit(
            Transform? playerTransform,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            const int hotbarLen = Stage1VisualHotbarAndInventoryUi.HotbarSlotCount;
            const int bagLen = Stage1VisualHotbarAndInventoryUi.BackpackSlotCount;
            const int totalSlots = hotbarLen + bagLen;
            Span<InventorySlotCarryView> views = stackalloc InventorySlotCarryView[totalSlots];
            Span<PhysicalCarryDropItem> drops = stackalloc PhysicalCarryDropItem[totalSlots + 4];

            for (int i = 0; i < hotbarLen; i++)
            {
                VisualInventorySlot s = InventoryUi.HotbarSlots[i];
                views[i] = new InventorySlotCarryView((int)s.Kind, s.SubId, s.Count, isHotbar: true);
            }
            for (int i = 0; i < bagLen; i++)
            {
                VisualInventorySlot s = InventoryUi.BackpackSlots[i];
                views[hotbarLen + i] = new InventorySlotCarryView((int)s.Kind, s.SubId, s.Count, isHotbar: false);
            }

            int dropCount = CarryCore.PhysicalCarryRef.CreativeExitDropList(views, drops, emitLog: true);
            if (dropCount <= 0) return 0;

            for (int i = 0; i < hotbarLen; i++)
            {
                if (views[i].Count <= 0)
                    InventoryUi.HotbarSlots[i] = default;
                else
                    InventoryUi.HotbarSlots[i].Count = views[i].Count;
            }
            for (int i = 0; i < bagLen; i++)
            {
                if (views[hotbarLen + i].Count <= 0)
                    InventoryUi.BackpackSlots[i] = default;
                else
                    InventoryUi.BackpackSlots[i].Count = views[hotbarLen + i].Count;
            }

            if (!CarryCore.PhysicalCarry.IsCarrying)
            {
                CarryCore.ClearAllShoulderCargo();
            }

            Vector3 dropBase = playerTransform != null
                ? playerTransform.position + playerTransform.forward * 1.4f + Vector3.up * 0.35f
                : Vector3.zero;
            for (int d = 0; d < dropCount; d++)
            {
                PhysicalCarryDropItem item = drops[d];
                if (item.Entry.ItemKindId == 0 || item.Entry.Count == 0) continue;
                Vector3 offset = new Vector3((d % 4 - 1.5f) * 0.28f, (d / 4) * 0.14f, 0f);
                miningCtrl.SpawnPhysicalWorldItem(
                    dropBase + offset,
                    (InventoryItemKind)item.Entry.ItemKindId,
                    (byte)item.Entry.SubId,
                    item.Entry.Count,
                    default,
                    sharedVoxelMat);
            }
            return dropCount;
        }

        /// <summary>
        /// 5N1K Hata #1 &amp; #6: Merkezi PhysicalCarryState yuklerini yere birakir.
        /// - Tekil birimler (FiredBrick/AdobeBrick/RoofTile/AshlarBlock/ClayLump) max 8 ayri DroppedWorldItem (count=1, 2x2 istif).
        /// - Islak yesil tuglalar (Moisture01 &gt; 0.12) sert dususte (hardDropDeformsWetBricks=true) ClayLump olur;
        ///   kontrollu birakmada (false) SubId=1, FlagUnfiredClay, StageByte=round(Moisture01*255) korunur!
        /// </summary>
        public int DropCentralizedPhysicalCarryToWorld(
            Transform playerTransform,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            bool hardDropDeformsWetBricks = true,
            bool snapToGroundSlopeRule = false)
        {
            if (!CarryCore.PhysicalCarry.IsCarrying) return 0;
            PhysicalCarryDropBatch batch = CarryCore.EmergencyDropPhysicalCarry(hardDropDeformsWetBricks, emitLog: true);
            if (batch.Count <= 0) return 0;

            SpawnPhysicalCarryDropBatchInternal(batch, playerTransform, sharedVoxelMat, miningCtrl, snapToGroundSlopeRule);
            RecalculateTotalCarriedMassKg(0f);
            return batch.TotalDroppedUnitCount;
        }

        private static void SpawnPhysicalCarryDropBatchInternal(
            in PhysicalCarryDropBatch batch,
            Transform playerTransform,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            bool snapToGroundSlopeRule)
        {
            Vector3 fwd = new Vector3(playerTransform.forward.x, 0f, playerTransform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = new Vector3(-fwd.z, 0f, fwd.x);
            Vector3 dropBase = playerTransform.position + fwd * 1.15f + Vector3.up * 0.30f;

            float slopeDeg = 0f;
            if (snapToGroundSlopeRule &&
                UnityEngine.Physics.Raycast(dropBase + Vector3.up * 0.8f, Vector3.down, out RaycastHit groundHit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                dropBase = groundHit.point + Vector3.up * 0.04f;
                slopeDeg = Vector3.Angle(groundHit.normal, Vector3.up);
            }

            for (int i = 0; i < batch.Count; i++)
            {
                PhysicalCarryDropItem item = batch[i];
                if (item.Entry.ItemKindId == 0 || item.Entry.Count == 0) continue;

                InventoryItemKind dropKind = (InventoryItemKind)item.Entry.ItemKindId;
                byte dropSub = (byte)item.Entry.SubId;
                float moist01 = item.Entry.Moisture01;
                bool isWetAdobe = dropKind == InventoryItemKind.AdobeBrick && moist01 > 0.08f;

                // 5N1K Egim kurali: >35 deg dik egimde yas tugla kayip bozulur (ClayLump)
                if (snapToGroundSlopeRule && isWetAdobe && moist01 > 0.12f && slopeDeg > 35.0f)
                {
                    dropKind = InventoryItemKind.ClayLump;
                    dropSub = 0;
                    isWetAdobe = false;
                    miningCtrl.LastFeedbackText = "Dik egim (>35°): Yas tugla kayip kil olarak bozuldu!";
                }

                PhysicalItemShapeDna dropDna = default;
                if (isWetAdobe)
                {
                    dropSub = 1;
                    dropDna.Flags = PhysicalItemShapeDna.FlagUnfiredClay;
                    dropDna.StageByte = (byte)Mathf.Clamp(Mathf.RoundToInt(moist01 * 255f), 20, 255);
                }

                bool splitIndividually =
                    dropKind == InventoryItemKind.FiredBrick ||
                    dropKind == InventoryItemKind.AdobeBrick ||
                    dropKind == InventoryItemKind.RoofTile ||
                    dropKind == InventoryItemKind.AshlarBlock ||
                    dropKind == InventoryItemKind.ClayLump;

                if (splitIndividually && item.Entry.Count > 1)
                {
                    int singles = Math.Min((int)item.Entry.Count, 8);
                    int remainder = item.Entry.Count - singles;
                    for (int u = 0; u < singles; u++)
                    {
                        float dx = ((u % 2) - 0.5f) * 0.28f;
                        float dz = (((u / 2) % 2) - 0.5f) * 0.16f;
                        float dy = (u / 4) * 0.085f;
                        Vector3 pos = dropBase + right * (dx + (i - 0.5f) * 0.08f) + fwd * dz + Vector3.up * dy;
                        miningCtrl.SpawnPhysicalWorldItem(pos, dropKind, dropSub, 1, dropDna, sharedVoxelMat);
                    }
                    if (remainder > 0)
                    {
                        miningCtrl.SpawnPhysicalWorldItem(dropBase + Vector3.up * 0.20f, dropKind, dropSub, remainder, dropDna, sharedVoxelMat);
                    }
                }
                else
                {
                    Vector3 pos = dropBase + right * ((i - (batch.Count - 1) * 0.5f) * 0.24f);
                    miningCtrl.SpawnPhysicalWorldItem(pos, dropKind, dropSub, item.Entry.Count, dropDna, sharedVoxelMat);
                }
            }
        }

        /// <summary>
        /// 5N1K Hata #6: [Q] ile kucaktan yalnizca 1 adet yavas/kontrollu birakma (nem korunur).
        /// </summary>
        public bool TryDropSinglePhysicalCarryUnitControlled(
            Transform playerTransform,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback)
        {
            feedback = string.Empty;
            if (!CarryCore.PhysicalCarry.IsCarrying) return false;
            ref PhysicalCarryState pc = ref CarryCore.PhysicalCarryRef;
            if (pc.Kind == CarryKind.MoldCrate || pc.Kind == CarryKind.RoundLog || pc.Kind == CarryKind.CompositeDoor || pc.TotalUnitCount <= 1)
            {
                int total = DropCentralizedPhysicalCarryToWorld(
                    playerTransform, sharedVoxelMat, miningCtrl,
                    hardDropDeformsWetBricks: false, snapToGroundSlopeRule: true);
                feedback = total > 0 ? "Yavasca yere birakildi (nem/sekil korundu)." : string.Empty;
                return total > 0;
            }
            if (pc.TryGetSubEntry(0, out PhysicalCarrySubEntry se) && se.ItemKindId != 0)
            {
                InventoryItemKind dropKind = (InventoryItemKind)se.ItemKindId;
                byte dropSub = (byte)se.SubId;
                float moist01 = se.Moisture01;
                bool isWetAdobe = dropKind == InventoryItemKind.AdobeBrick && moist01 > 0.08f;

                Vector3 fwd = new Vector3(playerTransform.forward.x, 0f, playerTransform.forward.z);
                if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                fwd.Normalize();
                Vector3 dropPos = playerTransform.position + fwd * 1.15f + Vector3.up * 0.30f;
                float slopeDeg = 0f;
                if (UnityEngine.Physics.Raycast(dropPos + Vector3.up * 0.8f, Vector3.down, out RaycastHit groundHit, 3.0f, ~0, QueryTriggerInteraction.Ignore))
                {
                    dropPos = groundHit.point + Vector3.up * 0.04f;
                    slopeDeg = Vector3.Angle(groundHit.normal, Vector3.up);
                }
                if (isWetAdobe && moist01 > 0.12f && slopeDeg > 35.0f)
                {
                    dropKind = InventoryItemKind.ClayLump;
                    dropSub = 0;
                    isWetAdobe = false;
                }
                PhysicalItemShapeDna dropDna = default;
                if (isWetAdobe)
                {
                    dropSub = 1;
                    dropDna.Flags = PhysicalItemShapeDna.FlagUnfiredClay;
                    dropDna.StageByte = (byte)Mathf.Clamp(Mathf.RoundToInt(moist01 * 255f), 20, 255);
                }
                miningCtrl.SpawnPhysicalWorldItem(dropPos, dropKind, dropSub, 1, dropDna, sharedVoxelMat);

                // Kalan adedi yeni carry'ye yaz (nem korunur)
                int remain = Math.Max(0, pc.TotalUnitCount - 1);
                ushort keepKind = se.ItemKindId;
                byte keepSub = (byte)se.SubId;
                float keepMoist = se.Moisture01;
                float keepUnitKg = se.UnitMassKg;
                CarryKind keepCarryKind = pc.Kind;
                CarryCore.EmergencyDropPhysicalCarry(false, emitLog: false);
                if (remain > 0)
                {
                    CarryCore.TryPickupPhysicalBulkOrObject(
                        keepCarryKind, keepKind, (ushort)remain, keepUnitKg, keepSub, keepMoist, emitLog: false);
                }
                RecalculateTotalCarriedMassKg(0f);
                feedback = $"1 adet yavasca yere kondu (kalan: {remain}).";
                return true;
            }
            return false;
        }

        public Stage1HolsterAndBackpackController()
        {
            HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistLeft_Slot1, new UniqueEquipmentInstance { InstanceGuid = 1001UL, ArchetypeItemId = 101, MassKg = 1.85f, SharpnessOrHardness01 = 1.0f });
            HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistRight_Slot2, new UniqueEquipmentInstance { InstanceGuid = 1002UL, ArchetypeItemId = 102, MassKg = 2.40f, SharpnessOrHardness01 = 0.95f });
            HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.BackLeft_Slot3, new UniqueEquipmentInstance { InstanceGuid = 1003UL, ArchetypeItemId = 103, MassKg = 2.10f, SharpnessOrHardness01 = 0.95f });
            HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.BackRight_Slot4, new UniqueEquipmentInstance { InstanceGuid = 1004UL, ArchetypeItemId = 104, MassKg = 0.90f, SharpnessOrHardness01 = 0.80f });
            // Oyuncu oyuna Bos El (Slot 0) ile baslar; aletler bel/sirt kilifinda asilidir!
            ActiveHolsterSlot = 0;
            InventoryUi.SelectHotbarSlot(-1);
            InventoryUi.OnCenterCraftGuiTriggerRequested = () => _centerCraftRequestedFromGui = true;
            InventoryUi.OnRequestPhysicalCarryPickup = (kind, subId, count) =>
                TryEquipPhysicalCarryToHandsInternal(
                    kind,
                    subId,
                    count,
                    allowReplaceExisting: IsCreativeMode,
                    isCreativeMode: IsCreativeMode);
        }

        /// <summary>0-9 kare slot gecisi, G 0.0s Kalici Quick-Drop, [I] 3B Kumas Canta Ortusu ve [E] dunya etkilesimini yurutur.</summary>
        public void StepHolsterBackpackAndWorldInteraction(
            float dt, Transform playerTransform, GameObject? playerBodyRoot, UnityEngine.Camera? playerCamera,
            Transform? backpackMatRoot, Transform? chestLidTransform, Transform? anvilTransform,
            GameObject? swordVisual, GameObject? pickaxeVisual, GameObject? axeVisual, Material? sharedVoxelMat,
            ref CharacterMovementState movementState, ref float cameraPitch, ref float pitchBeforeBackpack,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null,
            Stage1StructuralCollapseBridge? collapseBridge = null,
            IReadOnlyDictionary<(int cx, int cz), uint[]>? worldChunks = null,
            WorldLooseBuildSystem? looseBuildSystem = null,
            bool externalConsumedKeyQ = false,
            bool externalConsumedScrollWheel = false,
            bool suppressShoulderTimberPickup = false)
        {
            if (worldChunks != null) _lastWorldChunks = worldChunks;
            if (playerBodyRoot != null) _lastShoulderBodyRoot = playerBodyRoot;
            if (playerCamera != null) _lastShoulderCamera = playerCamera;
            if (sharedVoxelMat != null) _lastShoulderMat = sharedVoxelMat;
            _ = chestLidTransform;
            HolsterMachine.StepHolster(dt);
            CarryCore.StepEmergencyDropUnlockTimer(dt);

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            // Anayasa §3.1: Yalnizca atanmis Canta tusu (varsayilan [I]) 3B Kumas Canta Ortusunu acar/kapatir (QA-AK-07).
            if (!ctrlHeld && !altHeld && Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyBackpack))
            {
                InventoryUi.IsChestWindowOpen = false;
                looseBuildSystem?.CancelActiveBuildPlacement(this, miningCtrl, emptyHotbarSelectionIfHammer: false);
                ToggleBackpackMat(
                    playerTransform, backpackMatRoot, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat,
                    ref movementState, ref cameraPitch, ref pitchBeforeBackpack, miningCtrl);
            }

            if (BackpackSystem.IsBackpackOpen)
            {
                cameraPitch = Mathf.Lerp(cameraPitch, 48f, dt * 8.5f);
                InventoryUi.ActiveBackpackMatRoot = backpackMatRoot;
                BackpackSystem.StepEquipChannel(dt, out _);
                InventoryUi.StepChannel(dt, miningCtrl);
                StepPendingBackpackChannel(
                    dt, playerTransform, backpackMatRoot, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat,
                    ref movementState, ref cameraPitch, ref pitchBeforeBackpack, miningCtrl);

                EnsureDynamic3DMatSlotsInitialized(backpackMatRoot, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat);
                InventoryUi.SyncWithCrystalStorage(miningCtrl);
                UpdateBackpackMatClickInteraction(dt, playerTransform, playerCamera, backpackMatRoot, sharedVoxelMat, miningCtrl, combatBridge);
                SyncDynamic3DMatVisuals(dt, sharedVoxelMat);
            }
            else
            {
                HoveredBackpackTooltip = string.Empty;
                InventoryUi.HasHovered3DMatSlot = false;
                HandleHotbarScrollWheel(miningCtrl, combatBridge, looseBuildSystem, externalConsumedScrollWheel);
            }

            HandleHolsterSlotHotkeys(miningCtrl, combatBridge, swordVisual != null ? swordVisual.transform : null, looseBuildSystem);
            HandleQuickDropAndInteractHotkeys(
                playerTransform, playerBodyRoot, playerCamera, chestLidTransform, anvilTransform, swordVisual, pickaxeVisual, axeVisual,
                sharedVoxelMat, miningCtrl, combatBridge, collapseBridge, looseBuildSystem, externalConsumedKeyQ, suppressShoulderTimberPickup);
            StepDroppedWorldItemsPhysics(dt);
            SyncHandAndBodyHolsterVisuals(
                playerBodyRoot, playerCamera, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat,
                miningCtrl.SelectedMaterialId, miningCtrl.IsCrystalActive);
        }

        private void HandleHotbarScrollWheel(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            WorldLooseBuildSystem? looseBuildSystem = null,
            bool externalConsumedScrollWheel = false)
        {
            if (!CanSwitchHotbarNow || externalConsumedScrollWheel) return;
            if (miningCtrl.IsCrystalActive || (combatBridge != null && combatBridge.IsCombatConsumingScrollOrQ)) return;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ||
                Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                return;
            }
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) <= 0.001f) return;

            int dir = scroll > 0f ? -1 : 1;
            int nextHotbarIdx = Stage1HotbarScrollHelper.StepHotbarVisualIndex(
                InventoryUi.SelectedHotbarIndex,
                dir,
                Stage1VisualHotbarAndInventoryUi.HotbarSlotCount);
            InventoryUi.SelectHotbarSlot(nextHotbarIdx);
            ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
            _ = looseBuildSystem;
        }

        /// <summary>Secilen Kilif/Hotbar slotuna (0..8) gore eldeki aktif alet/silah/blok durumunu gunceller.</summary>
        public void ApplySelectedInventoryHotbarSlot(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null)
        {
            if (!CanSwitchHotbarNow)
            {
                HolsterMachine.RequestSheatheToEmptyHands();
                ActiveHolsterSlot = 0;
                miningCtrl.IsCrystalActive = false;
                miningCtrl.LastFeedbackText = IsCarryingLongPlanks
                    ? "OMUZDA UZUN KALAS VAR: Silah veya alet kusamazsiniz! [G] veya [Q] ile yere birakin."
                    : (IsCarryingRoundLog
                        ? "OMUZDA AGIR KUTUK VAR: Silah veya alet kusamazsiniz! [G] veya [Q] ile yere birakin."
                        : $"İKİ EL DOLU ({CarryCore.PhysicalCarry.Kind}): Alet/silah/hotbar kilitli! [G] ile anında yere bırakın.");
                return;
            }

            if (InventoryUi.SelectedHotbarIndex < 0)
            {
                HolsterMachine.RequestSheatheToEmptyHands();
                ActiveHolsterSlot = 0;
                miningCtrl.IsCrystalActive = false;
                return;
            }

            VisualInventorySlot slot = InventoryUi.GetActiveHotbarSlot();
            miningCtrl.IsCrystalActive = false;
            if (slot.IsEmpty)
            {
                HolsterMachine.RequestSheatheToEmptyHands();
                ActiveHolsterSlot = 0;
                miningCtrl.LastFeedbackText = $"Kilif Slotu [{InventoryUi.SelectedHotbarIndex + 1}] Bos — [I] 3B Kumas Cantayi acarak bu yuvaya 3B esya surukleyin.";
                return;
            }

            switch (slot.Kind)
            {
                case InventoryItemKind.WeaponSword:
                case InventoryItemKind.WeaponKatana:
                case InventoryItemKind.WeaponGreatsword:
                case InventoryItemKind.WeaponRapier:
                {
                    bool isPrimitiveKnife = slot.Kind == InventoryItemKind.WeaponSword && slot.SubId == 1;
                    Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(slot.Kind, out CombatWeaponArchetype swordArch);
                    Stage1DirectionalCombatBridge.GetWeaponStats(swordArch, out _, out float archMassKg, out _, out _);
                    float effMassKg = isPrimitiveKnife ? 0.55f : archMassKg;
                    HolsterMachine.AssignHolsterSlot(
                        HolsterSlotIndex.WaistLeft_Slot1,
                        new UniqueEquipmentInstance
                        {
                            InstanceGuid = 1001UL + (ulong)swordArch,
                            ArchetypeItemId = (ushort)(101 + (int)swordArch),
                            MassKg = effMassKg,
                            SharpnessOrHardness01 = Mathf.Clamp01(slot.Durability01 <= 0f ? 1.0f : slot.Durability01)
                        });
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.WaistLeft_Slot1);
                    ActiveHolsterSlot = 1;
                    if (isPrimitiveKnife)
                    {
                        ClothMatCraftingSystem.ComputeStoneToolStatsFromQuality(
                            slot.GetEffectiveShapeDna().EffectiveQualityPct, out float maxKnifeDur, out float knifePow);
                        miningCtrl.MaxToolDurability = maxKnifeDur;
                        miningCtrl.CurrentToolQualityMultiplier = knifePow;
                    }
                    else
                    {
                        miningCtrl.CurrentToolQualityMultiplier = 1.0f;
                        if (combatBridge != null && combatBridge.ActiveWeaponArchetype != swordArch)
                        {
                            combatBridge.SetWeaponArchetypeAndStance(swordArch, combatBridge.ActiveMartialStance);
                        }
                    }
                    string wepName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText = $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {wepName} çekildi.";
                    break;
                }

                case InventoryItemKind.ToolPickaxe:
                {
                    if (HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistRight_Slot2).InstanceGuid == 0UL)
                    {
                        HolsterMachine.AssignHolsterSlot(
                            HolsterSlotIndex.WaistRight_Slot2,
                            new UniqueEquipmentInstance { InstanceGuid = 1002UL, ArchetypeItemId = 102, MassKg = slot.SubId == 1 ? 1.65f : 2.40f, SharpnessOrHardness01 = 0.95f });
                    }
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.WaistRight_Slot2);
                    ActiveHolsterSlot = 2;
                    bool isPrimPick = slot.SubId == 1;
                    miningCtrl.CurrentToolTier = isPrimPick ? 1 : Mathf.Max(2, slot.SubId >= 2 ? slot.SubId : 2);
                    if (isPrimPick)
                    {
                        ClothMatCraftingSystem.ComputeStoneToolStatsFromQuality(
                            slot.GetEffectiveShapeDna().EffectiveQualityPct, out float maxPickDur, out float pickPow);
                        miningCtrl.MaxToolDurability = maxPickDur;
                        miningCtrl.CurrentToolQualityMultiplier = pickPow;
                    }
                    else
                    {
                        miningCtrl.MaxToolDurability = miningCtrl.CurrentToolTier >= 3 ? 180f : 120f;
                        miningCtrl.CurrentToolQualityMultiplier = 1.0f;
                    }
                    float pickDur01 = slot.Durability01 <= 0.0001f ? 1.0f : Mathf.Clamp01(slot.Durability01);
                    miningCtrl.CurrentToolDurability = pickDur01 * miningCtrl.MaxToolDurability;
                    string pickLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText =
                        $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {pickLabel} çekildi (Güç: x{miningCtrl.CurrentToolQualityMultiplier:0.00} | Max Dayanıklılık: {miningCtrl.MaxToolDurability:0}).";
                    break;
                }

                case InventoryItemKind.ToolAxe:
                {
                    if (HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.BackLeft_Slot3).InstanceGuid == 0UL)
                    {
                        HolsterMachine.AssignHolsterSlot(
                            HolsterSlotIndex.BackLeft_Slot3,
                            new UniqueEquipmentInstance { InstanceGuid = 1003UL, ArchetypeItemId = 103, MassKg = slot.SubId == 1 ? 1.35f : 2.10f, SharpnessOrHardness01 = 0.95f });
                    }
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackLeft_Slot3);
                    ActiveHolsterSlot = 3;
                    bool isPrimAxe = slot.SubId == 1;
                    miningCtrl.CurrentToolTier = isPrimAxe ? 1 : Mathf.Max(2, slot.SubId >= 2 ? slot.SubId : 2);
                    if (isPrimAxe)
                    {
                        ClothMatCraftingSystem.ComputeStoneToolStatsFromQuality(
                            slot.GetEffectiveShapeDna().EffectiveQualityPct, out float maxAxeDur, out float axePow);
                        miningCtrl.MaxToolDurability = maxAxeDur;
                        miningCtrl.CurrentToolQualityMultiplier = axePow;
                    }
                    else
                    {
                        miningCtrl.MaxToolDurability = 120f;
                        miningCtrl.CurrentToolQualityMultiplier = 1.0f;
                    }
                    float axeDur01 = slot.Durability01 <= 0.0001f ? 1.0f : Mathf.Clamp01(slot.Durability01);
                    miningCtrl.CurrentToolDurability = axeDur01 * miningCtrl.MaxToolDurability;
                    string axeLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText =
                        $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {axeLabel} çekildi (Güç: x{miningCtrl.CurrentToolQualityMultiplier:0.00} | [Sol Tık+Fare] Ağaç & Kütük Kırma).";
                    break;
                }

                case InventoryItemKind.ToolMicroChisel:
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackRight_Slot4);
                    ActiveHolsterSlot = 5;
                    miningCtrl.LastFeedbackText = $"Kilif [{InventoryUi.SelectedHotbarIndex + 1}]: 4x4x4 Mimari Mikro-Keski Elde ([Sol Tik] Mikro-Kup Yont | [Sag Tik] Mikro-Kup Ekle).";
                    break;

                case InventoryItemKind.ToolFluidFlask:
                case InventoryItemKind.ToolFluidBucket:
                case InventoryItemKind.ToolFluidCauldron:
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackRight_Slot4);
                    ActiveHolsterSlot = 6;
                    int curStored = Stage1VisualHotbarAndInventoryUi.GetSlotStoredFluidUnits(in slot);
                    int maxCap = Stage1VisualHotbarAndInventoryUi.GetFluidContainerMaxUnits(slot.Kind);
                    string contName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    string stateTxt = slot.SubId == 0 ? "BOS" : $"{curStored}/{maxCap} Birim Dolu";
                    miningCtrl.LastFeedbackText = $"Kilif [{InventoryUi.SelectedHotbarIndex + 1}]: {contName} ({stateTxt}) — [Sol Tik] Havzadan Doldur | [Sag Tik] Dunyaya Dok.";
                    break;

                case InventoryItemKind.VoxelBlock:
                case InventoryItemKind.MetalIngot:
                    HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackRight_Slot4);
                    ActiveHolsterSlot = 4;
                    byte matToSelect = slot.Kind == InventoryItemKind.MetalIngot
                        ? (slot.SubId == 1 ? MaterialIdCatalog.CopperOre : (slot.SubId == 2 ? MaterialIdCatalog.IronOre : MaterialIdCatalog.MithrilOre))
                        : slot.SubId;
                    if (matToSelect != 0)
                    {
                        miningCtrl.SelectMaterial(matToSelect);
                    }
                    string matLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    if (slot.Kind == InventoryItemKind.VoxelBlock && slot.SubId == MaterialIdCatalog.QuartzGem)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {matLabel} (x{slot.Count}) Elde — [C] veya [Sağ Tık] ile Uyuyan Madde Kristalini Uyandır (3 Kuvars)!";
                    }
                    else
                    {
                        miningCtrl.LastFeedbackText = $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {matLabel} (x{slot.Count}) Elde — [Sağ Tık] Dünyaya Koy | [V] Şekil Değiştir.";
                    }
                    break;

                case InventoryItemKind.ToolStoneHammer:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 7;
                    miningCtrl.CurrentToolTier = slot.SubId == 1 ? 1 : 2;
                    if (slot.SubId == 1)
                    {
                        ClothMatCraftingSystem.ComputeStoneToolStatsFromQuality(
                            slot.GetEffectiveShapeDna().EffectiveQualityPct, out float maxHamDur, out float hamPow);
                        miningCtrl.MaxToolDurability = maxHamDur;
                        miningCtrl.CurrentToolQualityMultiplier = hamPow;
                    }
                    else
                    {
                        miningCtrl.MaxToolDurability = 140f;
                        miningCtrl.CurrentToolQualityMultiplier = 1.0f;
                    }
                    float hamDur01 = slot.Durability01 <= 0.0001f ? 1.0f : Mathf.Clamp01(slot.Durability01);
                    miningCtrl.CurrentToolDurability = hamDur01 * miningCtrl.MaxToolDurability;
                    string hamLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText =
                        $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {hamLabel} Elde — [Sol Tık] Kavrulmuş Cevheri Kır veya Sıcak Sünger Demiri Döv!";
                    break;

                case InventoryItemKind.RoughStoneChunk:
                case InventoryItemKind.LooseDirtClod:
                case InventoryItemKind.SandPile:
                case InventoryItemKind.ClayLump:
                case InventoryItemKind.LeafPile:
                case InventoryItemKind.SplitFirewood:
                case InventoryItemKind.Stick:
                case InventoryItemKind.FlintStone:
                case InventoryItemKind.PlantFiber:
                case InventoryItemKind.KnappedAxeHead:
                case InventoryItemKind.KnappedPickaxeHead:
                case InventoryItemKind.KnappedKnifeBlade:
                case InventoryItemKind.KnappedHammerHead:
                case InventoryItemKind.OreChunk:
                case InventoryItemKind.FoodRawMeat:
                case InventoryItemKind.FoodBurntMeat:
                case InventoryItemKind.RawHide:
                case InventoryItemKind.CharcoalChunk:
                case InventoryItemKind.RoastedOreChunk:
                case InventoryItemKind.CrushedOrePowder:
                case InventoryItemKind.ClayTuyerePipe:
                case InventoryItemKind.LeatherBellows:
                case InventoryItemKind.ClayCruciblePot:
                case InventoryItemKind.IronBloomSponge:
                case InventoryItemKind.WroughtIronBar:
                case InventoryItemKind.SlagShard:
                case InventoryItemKind.WoodenWheel:
                case InventoryItemKind.ToolAdze:
                case InventoryItemKind.ToolHandSaw:
                case InventoryItemKind.ToolTrowel:
                case InventoryItemKind.ToolShovel:
                case InventoryItemKind.ToolChalkLine:
                case InventoryItemKind.ToolMasonChisel:
                case InventoryItemKind.ToolEarthTamper:
                case InventoryItemKind.ToolPlumbAndLevel:
                case InventoryItemKind.TimberPlank:
                case InventoryItemKind.TimberBeam:
                case InventoryItemKind.LogDebarked:
                case InventoryItemKind.WattlePanel:
                case InventoryItemKind.ThatchBundle:
                case InventoryItemKind.CobMudBall:
                case InventoryItemKind.SlakedLimePaste:
                case InventoryItemKind.QuicklimePowder:
                case InventoryItemKind.LimestoneChunk:
                case InventoryItemKind.ChinkingMossClay:
                case InventoryItemKind.WoodenStake:
                case InventoryItemKind.WoodenDowelPeg:
                case InventoryItemKind.WroughtIronNail:
                case InventoryItemKind.BentIronNail:
                case InventoryItemKind.DoorKit:
                case InventoryItemKind.WindowKit:
                case InventoryItemKind.InteriorFurnitureKit:
                case InventoryItemKind.RopeAndPulley:
                case InventoryItemKind.ModularScaffoldingKit:
                case InventoryItemKind.PulleyCraneKit:
                case InventoryItemKind.SimpleWoodenLadder:
                case InventoryItemKind.BrickHod:
                case InventoryItemKind.LogAndSteelCart:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 7;
                    string rawLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    if (slot.Kind == InventoryItemKind.BrickHod)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} Elde — [E] ile Paletten/Tekneden 12 Tuğla / 3 Kesme Taş / 2 Harç Kovası omuzla (1 el merdiven için serbest)!";
                    }
                    else if (slot.Kind == InventoryItemKind.LogAndSteelCart)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} Elde — [Sol Tık]/[E] ile Kütük & Çelik Arabası kur (3 H-Kiriş ~450 kg / 3 Kütük)!";
                    }
                    else if (slot.Kind == InventoryItemKind.FlintStone)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) — Yerdeki taşa bakıp [R] ile Taş Yont | Sönük Kamp Ateşine Tıkla: Kıvılcım Çak!";
                    }
                    else if (slot.Kind == InventoryItemKind.ToolAdze)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} Elde — Bıçkı Sehpası yanında [E]: Kütükten kalas yont ([I] bezinde çakmak+dal+lif ile 0-demir yapılır)!";
                    }
                    else if (slot.Kind == InventoryItemKind.ToolHandSaw)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} Elde — Bıçkı Sehpası yanında [E]: 1 Kütükten 4× Düz Kalas biç!";
                    }
                    else if (slot.Kind == InventoryItemKind.ToolTrowel || slot.Kind == InventoryItemKind.CobMudBall)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Ev iç duvarı yanında [E]: Samanlı Kil Sıva vur!";
                    }
                    else if (slot.Kind == InventoryItemKind.SlakedLimePaste || slot.Kind == InventoryItemKind.QuicklimePowder)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Kurumuş sıvalı duvar yanında [E]: Kireç Badana / Harç Teknesi [Shift+E]!";
                    }
                    else if (slot.Kind == InventoryItemKind.ToolShovel)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} Elde — Toprağa [Sol Tık]: 1.0–1.5m temel direk çukuru kaz!";
                    }
                    else if (slot.Kind == InventoryItemKind.WoodenStake)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Bıçkı Sehpasında [E]: 0-demir ilkel kalas yar!";
                    }
                    else if (slot.Kind == InventoryItemKind.TimberPlank || slot.Kind == InventoryItemKind.WattlePanel || slot.Kind == InventoryItemKind.ThatchBundle)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — [T] Tek Tek Yerleştir | [R] Çevir | [Shift+R] Eğim | [V] Yön Çarkı";
                    }
                    else if (slot.Kind == InventoryItemKind.SimpleWoodenLadder)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Duvara/Kirişe nişan alıp [Sol Tık] ile daya & tırman ([R] Döndür | [K] Sök)!";
                    }
                    else if (slot.Kind == InventoryItemKind.PulleyCraneKit)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Şantiye alanına nişan alıp [Sol Tık] ile 14m Makaralı Vinç kur ([R] Döndür | [K] Sök)!";
                    }
                    else if (slot.Kind == InventoryItemKind.DoorKit || slot.Kind == InventoryItemKind.WindowKit ||
                             slot.Kind == InventoryItemKind.InteriorFurnitureKit)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — Ev içi hedefe nişan alıp [T] veya [Sağ Tık] ile kur | [V] yön/şekil!";
                    }
                    else if (slot.Kind == InventoryItemKind.ClayTuyerePipe || slot.Kind == InventoryItemKind.ClayCruciblePot)
                    {
                        bool isUnfired = (slot.GetEffectiveShapeDna().Flags & PhysicalItemShapeDna.FlagUnfiredClay) != 0;
                        string clayHint = isUnfired
                            ? "ÇİĞ SERAMİK — Yanan Kamp Ateşine [Sağ Tık] ile koyup 12 sn pişir!"
                            : (slot.Kind == InventoryItemKind.ClayTuyerePipe
                                ? "Pişmiş Kil Hava Borusu — İzabe Fırınının alt yanına [Sağ Tık] ile tak!"
                                : "Pişmiş Kil Pota — Bakır izabesi için İzabe Fırınına [Sağ Tık] ile koy!");
                        miningCtrl.LastFeedbackText = $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) — {clayHint}";
                    }
                    else if (WorldLooseBuildSystem.IsLoosePlaceableNaturalItem(slot.Kind))
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — [Sağ Tık] Yere/Fırına/El Arabasına Koy | [R] Döndür | [T] Zihin İnşa";
                    }
                    else if (slot.Kind == InventoryItemKind.OreChunk && slot.SubId == MaterialIdCatalog.QuartzGem)
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) — [C] veya [Sağ Tık] ile Uyuyan Madde Kristaline Yedir ({miningCtrl.AwakeningQuartzFedCount}/3)!";
                    }
                    else
                    {
                        miningCtrl.LastFeedbackText =
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {rawLabel} (x{slot.Count}) Elde — {Stage1VisualHotbarAndInventoryUi.GetSlotUsageHint(in slot)}";
                    }
                    break;

                case InventoryItemKind.PotionHealth:
                case InventoryItemKind.PotionStamina:
                case InventoryItemKind.MedicalBandage:
                case InventoryItemKind.FoodCookedMeat:
                case InventoryItemKind.FoodWildBerries:
                case InventoryItemKind.FoodCleanWater:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 8;
                    string consLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText = $"Kilif [{InventoryUi.SelectedHotbarIndex + 1}]: {consLabel} (x{slot.Count}) Elde — [Sol/Sag Tik] Tuket / Kullan.";
                    break;

                case InventoryItemKind.ScrollMartialStance:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 8;
                    string scrollLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText =
                        $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {scrollLabel} (x{slot.Count}) Elde — [Sol / Sağ Tık] Parşömeni Oku ve Stili Öğren!";
                    break;

                case InventoryItemKind.ArmorHelmet:
                case InventoryItemKind.ArmorChestplate:
                case InventoryItemKind.ArmorVambrace:
                case InventoryItemKind.ArmorGreaves:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 9;
                    string armLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText = $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {armLabel} Elde — [Sağ Tık] Üzerine Giy | [U] Canlı 3B Beden İnceleme ile Gör / Çıkar.";
                    break;

                case InventoryItemKind.PlaceableCampfire:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 10;
                    miningCtrl.LastFeedbackText = $"Kilif [{InventoryUi.SelectedHotbarIndex + 1}]: Kamp Atesi Kiti (x{slot.Count}) Elde — [Sag Tik] Zemine Gercek Kamp Atesi Blogu Kur.";
                    break;

                case InventoryItemKind.PlaceableStoneKiln:
                case InventoryItemKind.StairKit:
                case InventoryItemKind.FireplaceChimneyKit:
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = ItemVisualCatalogRegistry.HolsterSlotRemovedKit;
                    string removedLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    miningCtrl.LastFeedbackText = $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {removedLabel} (sihirli cep kiti) kaldırıldı — şantiyede yerinde inşa edin.";
                    break;

                // BOLUM F: Eksik 61 esyanin tamami tek kaynak ItemVisualCatalogRegistry uzerinden baglandi (0 bos el / 0 takili alet!)
                case InventoryItemKind.ResonanceCrystal:
                case InventoryItemKind.WindmillSailPanel:
                case InventoryItemKind.WildGrainBundle:
                case InventoryItemKind.MilledFlour:
                case InventoryItemKind.CrushedFluxPowder:
                case InventoryItemKind.AdobeBrick:
                case InventoryItemKind.MortarBucket:
                case InventoryItemKind.AshlarBlock:
                case InventoryItemKind.FiredBrick:
                case InventoryItemKind.RoofTile:
                case InventoryItemKind.IronHardware:
                case InventoryItemKind.GlassPane:
                case InventoryItemKind.WoodShingle:
                case InventoryItemKind.TemporaryWoodBrace:
                case InventoryItemKind.RammedEarthMixBucket:
                case InventoryItemKind.GroovedTimberPost:
                case InventoryItemKind.TimberFormworkBoard:
                case InventoryItemKind.WoodenArchCentering:
                case InventoryItemKind.SlidingEarthFormwork:
                case InventoryItemKind.FloorJoistIronStrap:
                case InventoryItemKind.PortlandCementBag:
                case InventoryItemKind.FreshConcreteBucket:
                case InventoryItemKind.SteelRebarBundle:
                case InventoryItemKind.TimberWedgeShoringProp:
                case InventoryItemKind.SteelAnchorBoltSet:
                case InventoryItemKind.SteelHBeamColumn:
                case InventoryItemKind.SteelGuyWireBrace:
                case InventoryItemKind.SteelXBraceAndDeck:
                case InventoryItemKind.IronTampingRod:
                case InventoryItemKind.BlacksmithBoxSpannerAndDriftPin:
                case InventoryItemKind.WoodenFormworkMallet:
                case InventoryItemKind.ResonanceCompactionStaff:
                case InventoryItemKind.QuarryFeatherAndWedges:
                case InventoryItemKind.BeltedWorkLantern:
                case InventoryItemKind.TripodSiteFloodlight:
                case InventoryItemKind.PozzolanaVolcanicAsh:
                case InventoryItemKind.CrushedGravelAggregate:
                case InventoryItemKind.CementClinkerNodule:
                case InventoryItemKind.GrobetonLevelingBucket:
                case InventoryItemKind.RomanPozzolanaConcreteBucket:
                case InventoryItemKind.HydraulicResonanceConcreteBucket:
                case InventoryItemKind.IronScrewJackProp:
                case InventoryItemKind.SiteTarpaulinShed:
                case InventoryItemKind.StrawShippingCrate:
                case InventoryItemKind.HandQuernStone:
                case InventoryItemKind.ConcreteMixingTrough:
                case InventoryItemKind.MortarSlakingTrough:
                case InventoryItemKind.SiteBrazier:
                case InventoryItemKind.WaterwheelAssembly:
                case InventoryItemKind.MechanicalAutoBellows:
                case InventoryItemKind.ContinuousPaddleMixer:
                case InventoryItemKind.HaulerCarryHook:
                case InventoryItemKind.IronTongs:
                case InventoryItemKind.WoodAsh:
                case InventoryItemKind.BrickRubble:
                case InventoryItemKind.ToolSledgehammer:
                case InventoryItemKind.DemolitionChargeTNT:
                case InventoryItemKind.WovenClothTunic:
                case InventoryItemKind.OiledLeatherWindbreaker:
                case InventoryItemKind.HeavyFurWinterParka:
                case InventoryItemKind.FurLinedWinterBoots:
                default:
                {
                    HolsterMachine.RequestSheatheToEmptyHands();
                    byte catalogSlot = ItemVisualCatalogRegistry.ResolveHolsterSlot((int)slot.Kind);
                    ActiveHolsterSlot = catalogSlot != 0 ? catalogSlot : ItemVisualCatalogRegistry.HolsterSlotHandheldItem;
                    string itemLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in slot, combatBridge);
                    string usageHint = Stage1VisualHotbarAndInventoryUi.GetSlotUsageHint(in slot);
                    miningCtrl.LastFeedbackText = slot.Kind switch
                    {
                        InventoryItemKind.ToolSledgehammer =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} Elde — [Sol Tık] Yapı/Tuğla/Beton Kırma (ağır darbe)!",
                        InventoryItemKind.DemolitionChargeTNT =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} (x{slot.Count}) Elde — [Sağ Tık] Yerleştir & Fitille | [Sol Tık] Uzak Patlatma!",
                        InventoryItemKind.IronTongs =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} Elde — Sıcak tuğla/külçe tutma: [E] ile fırından yanmadan boşalt!",
                        InventoryItemKind.WoodAsh =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} (x{slot.Count}) Elde — Cam potası ve kül suyu/harç akı maddesi!",
                        InventoryItemKind.BrickRubble =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} (x{slot.Count}) Elde — Dolgu ve temel altı agrega malzemesi!",
                        InventoryItemKind.BeltedWorkLantern =>
                            $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} Elde — Kemer feneri (karanlıkta ve tünelde aydınlatma)!",
                        _ => !string.IsNullOrEmpty(usageHint)
                            ? $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} (x{slot.Count}) Elde — {usageHint}"
                            : $"Kılıf [{InventoryUi.SelectedHotbarIndex + 1}]: {itemLabel} (x{slot.Count}) Elde."
                    };
                    break;
                }
            }
        }

        /// <summary>Oyuncu hasar aldiginda 3B canta icindeki kanal transferini aninda iptal eder.</summary>
        public void NotifyPlayerDamaged(Stage1MatterCrystalAndMiningController miningCtrl) =>
            NotifyPlayerDamaged(1.0f, miningCtrl);

        /// <summary>Oyuncu hasar aldiginda 3B canta icindeki kanal transferini aninda iptal eder.</summary>
        public void NotifyPlayerDamaged(float damageAmount, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (damageAmount <= 0f) return;
            BackpackSystem.OnDamageTaken(damageAmount);
            bool hadChannel = _backpackTransferRemainingSec > 0f || InventoryUi.IsChannelActive;
            _backpackTransferRemainingSec = 0f;
            _pendingBackpackSlotTarget = 0;
            InventoryUi.CancelActiveChannel();
            if (hadChannel)
            {
                miningCtrl.LastFeedbackText = "HASAR ALINDI! 3B Canta icinden esya kusanma/transfer kanali aninda iptal edildi!";
            }
        }

        public void ToggleBackpackMat(
            Transform playerTransform, Transform? backpackMatRoot,
            GameObject? swordVisual, GameObject? pickaxeVisual, GameObject? axeVisual, Material? sharedVoxelMat,
            ref CharacterMovementState movementState, ref float cameraPitch, ref float pitchBeforeBackpack,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (IsCarryingShoulderLog && !BackpackSystem.IsBackpackOpen)
            {
                miningCtrl.LastFeedbackText = IsCarryingLongPlanks
                    ? "OMUZDA UZUN KALAS VAR: Once yere birakin ([Q] veya [X])!"
                    : "OMUZDA AGIR KUTUK VAR: Once kutugu yere birakin ([Q] veya [X])!";
                return;
            }

            BackpackSystem.ToggleBackpack(ref movementState);
            _backpackTransferRemainingSec = 0f;
            _pendingBackpackSlotTarget = 0;
            _isClickCarryMode = false;
            InventoryUi.CancelActiveChannel();

            if (BackpackSystem.IsBackpackOpen)
            {
                pitchBeforeBackpack = cameraPitch;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                if (backpackMatRoot != null)
                {
                    Vector3 fwd = playerTransform.forward;
                    fwd.y = 0f;
                    fwd = fwd.sqrMagnitude < 0.01f ? Vector3.forward : fwd.normalized;
                    Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                    Vector3 matPos = playerTransform.position + fwd * 1.16f;

                    // Örtünün merkezini ve 4 köşesini + kenar ortalarını tarayarak en yüksek zemin kotunu bul:
                    // Böylece yamaçlarda veya engebeli arazide örtü ASLA yerin içine gömülmez!
                    float maxGroundY = playerTransform.position.y;
                    ReadOnlySpan<float> sampleX = stackalloc float[9] { 0f, -0.95f, 0.95f, -0.95f, 0.95f, 0f, 0f, -0.95f, 0.95f };
                    ReadOnlySpan<float> sampleZ = stackalloc float[9] { 0f, -0.75f, -0.75f, 0.75f, 0.75f, -0.75f, 0.75f, 0f, 0f };
                    for (int s = 0; s < 9; s++)
                    {
                        Vector3 sampleWorld = matPos + right * sampleX[s] + fwd * sampleZ[s];
                        if (_lastWorldChunks != null &&
                            VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                                sampleWorld.x, sampleWorld.z, playerTransform.position.y, 1.95f, _lastWorldChunks,
                                out float analMatY, out _))
                        {
                            maxGroundY = Mathf.Max(maxGroundY, analMatY);
                            continue;
                        }

                        Vector3 probe = sampleWorld + Vector3.up * 2.2f;
                        if (UnityEngine.Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 4.5f))
                        {
                            if (!hit.collider.gameObject.name.Contains("Player", StringComparison.OrdinalIgnoreCase) &&
                                !hit.collider.gameObject.name.Contains("Backpack", StringComparison.OrdinalIgnoreCase))
                            {
                                maxGroundY = Mathf.Max(maxGroundY, hit.point.y);
                            }
                        }
                    }

                    matPos.y = Mathf.Max(maxGroundY + 0.22f, playerTransform.position.y + 0.16f);
                    backpackMatRoot.position = matPos;
                    // Örtüyü oyuncunun kamerasına doğru hafifçe (-14°) eğimli ve 1.68x büyük ser: hem çok net görünür hem de zemine girmez!
                    backpackMatRoot.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(-14f, 0f, 0f);
                    backpackMatRoot.localScale = new Vector3(1.68f, 1.68f, 1.68f);
                    backpackMatRoot.gameObject.SetActive(true);
                    InventoryUi.ActiveBackpackMatRoot = backpackMatRoot;

                    EnsureDynamic3DMatSlotsInitialized(backpackMatRoot, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat);
                    InventoryUi.SyncWithCrystalStorage(miningCtrl);
                    InventoryUi.RefreshCenterCraftEvaluation();
                    SyncDynamic3DMatVisuals(0.016f, sharedVoxelMat, forceInstant: true);
                }
                miningCtrl.LastFeedbackText =
                    "[I] The Forest Çanta Örtüsü açıldı! Yığınlara [Sol Tık] ile ortaya parça koyun, [R] ile iple bağlayın, [1..9] ile kemere takın, [Q] ile yere bırakın.";
            }
            else
            {
                _centerBindingAnimTimer = 0f;
                _centerCraftRequestedFromGui = false;
                InventoryUi.IsChestWindowOpen = false;
                InventoryUi.HasHovered3DMatSlot = false;
                if (!InventoryUi.CursorHeldSlot.IsEmpty)
                {
                    InventoryUi.ReturnCursorHeldItemToOriginOrInventory(miningCtrl);
                }
                InventoryUi.ReturnAllCenterItemsToInventory(
                    miningCtrl,
                    playerTransform.position + playerTransform.forward * 0.85f,
                    sharedVoxelMat);
                cameraPitch = pitchBeforeBackpack;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                if (backpackMatRoot != null) backpackMatRoot.gameObject.SetActive(false);
            }
        }

        // ====================================================================================================
        // KARESIZ THE FOREST 3B KUMAS CANTA ORTUSU + COKLU 3B FIZIKSEL YIGINLAR + MERKEZ 0.85SN BAGLAMA MOTORU
        // ====================================================================================================

        private static readonly Vector3 CenterCraftLocalOrigin = new Vector3(0.02f, 0.036f, 0.05f);

        private static readonly Vector3[] OrganicBackpackPileAnchors =
        {
            // Üst kenar (Dallar, Odunlar, Yapraklar, Lifler için geniş doğal alanlar)
            new(-0.34f, 0.036f, 0.37f), new(-0.14f, 0.036f, 0.39f), new(0.08f, 0.036f, 0.39f),
            new(0.30f, 0.036f, 0.38f),  new(0.50f, 0.036f, 0.35f),  new(0.64f, 0.036f, 0.25f),
            // Sağ kanat (Taşlar, Çakmaktaşları, Yontulmuş Başlıklar, Cevherler)
            new(0.66f, 0.036f, 0.08f),  new(0.64f, 0.036f, -0.09f), new(0.54f, 0.036f, -0.21f),
            new(0.46f, 0.036f, 0.20f),  new(0.48f, 0.036f, 0.02f),  new(0.42f, 0.036f, -0.15f),
            // Sol kanat (Zırh köşesinin altı ve iç sol — Yemekler, İksirler, Deri, Kil, Kum, Toprak)
            new(-0.38f, 0.036f, 0.21f), new(-0.42f, 0.036f, 0.04f), new(-0.40f, 0.036f, -0.14f),
            new(-0.58f, 0.036f, -0.04f),new(-0.56f, 0.036f, -0.19f),new(-0.24f, 0.036f, -0.19f),
            // İç çember çevresi yedek yığın noktaları (Merkez dairesine taşmadan!)
            new(-0.24f, 0.036f, 0.24f), new(0.27f, 0.036f, 0.24f),  new(0.28f, 0.036f, -0.18f),
            new(-0.08f, 0.036f, -0.21f),new(0.11f, 0.036f, -0.21f), new(0.66f, 0.036f, -0.23f)
        };

        public static Vector3 GetHotbarMatSlotLocalPos(int index) =>
            new Vector3(-0.52f + index * 0.13f, 0.038f, -0.37f);

        public static Vector3 GetBackpackMatSlotLocalPos(int index) =>
            OrganicBackpackPileAnchors[Mathf.Clamp(index, 0, OrganicBackpackPileAnchors.Length - 1)];

        public static Vector3 GetArmorCornerSlotLocalPos(int armorIndex) => armorIndex switch
        {
            0 => new Vector3(-0.62f, 0.040f, 0.37f), // Kafa (Miğfer)
            1 => new Vector3(-0.62f, 0.040f, 0.23f), // Gövde (Göğüslük)
            2 => new Vector3(-0.49f, 0.040f, 0.37f), // Kollar (Kolçak)
            _ => new Vector3(-0.49f, 0.040f, 0.23f)  // Bacaklar (Dizlik)
        };

        public static Vector3 GetCenterCraftSlotLocalPos(int centerIdx)
        {
            float angle = (centerIdx / (float)Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount) * Mathf.PI * 2f + 0.35f;
            const float r = 0.095f;
            return CenterCraftLocalOrigin + new Vector3(Mathf.Cos(angle) * r, 0.006f, Mathf.Sin(angle) * r * 0.85f);
        }

        public static Vector3 GetAssemblyInputMatSlotLocalPos(int index) => GetCenterCraftSlotLocalPos(index);
        public static Vector3 GetAssemblyOutputMatSlotLocalPos() => CenterCraftLocalOrigin;

        private void EnsureDynamic3DMatSlotsInitialized(
            Transform? backpackMatRoot,
            GameObject? swordVisual,
            GameObject? pickaxeVisual,
            GameObject? axeVisual,
            Material? sharedMat)
        {
            if (backpackMatRoot == null) return;
            if (_initializedMatRoot == backpackMatRoot && _dynamicMatSlotsContainer != null) return;

            _initializedMatRoot = backpackMatRoot;

            for (int i = 0; i < backpackMatRoot.childCount; i++)
            {
                Transform ch = backpackMatRoot.GetChild(i);
                if (ch.name.StartsWith("MatZone", StringComparison.OrdinalIgnoreCase))
                {
                    ch.gameObject.SetActive(false);
                }
            }

            Transform? existingContainer = backpackMatRoot.Find("Dynamic3DMatSlotsRoot");
            if (existingContainer != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(existingContainer.gameObject);
                else UnityEngine.Object.DestroyImmediate(existingContainer.gameObject);
            }

            CacheOriginalHandWeaponMeshesAndMaterials(swordVisual, pickaxeVisual, axeVisual);

            _beltLoopStrapMesh ??= BuildThinLeatherStrapMesh(MaterialIdCatalog.OakWood, "Mesh_3DBeltLoop_Normal");
            _padHoveredMesh ??= BuildThinLeatherStrapMesh(MaterialIdCatalog.GoldOre, "Mesh_3DBeltLoop_Hovered");
            _padSelectedHolsterMesh ??= BuildThinLeatherStrapMesh(MaterialIdCatalog.CopperOre, "Mesh_3DBeltLoop_Selected");
            _centerRingMesh ??= BuildStitchedCenterCircleRingMesh("Mesh_3DCenterCraftRing");

            GameObject containerGo = new GameObject("Dynamic3DMatSlotsRoot");
            containerGo.transform.SetParent(backpackMatRoot, false);
            containerGo.transform.localPosition = Vector3.zero;
            containerGo.transform.localRotation = Quaternion.identity;
            _dynamicMatSlotsContainer = containerGo.transform;

            // Merkez Üretim Çemberi İnce Deri Dikiş Halkası (Kare DEĞİL, dairesel dikiş izi!)
            _centerLeatherRingGo = new GameObject("CenterCraftingLeatherRing");
            _centerLeatherRingGo.transform.SetParent(_dynamicMatSlotsContainer, false);
            _centerLeatherRingGo.transform.localPosition = CenterCraftLocalOrigin + new Vector3(0f, -0.028f, 0f);
            _centerLeatherRingGo.transform.localRotation = Quaternion.identity;
            _centerLeatherRingGo.transform.localScale = Vector3.one;
            _centerLeatherRingGo.AddComponent<MeshFilter>().sharedMesh = _centerRingMesh;
            MeshRenderer ringMr = _centerLeatherRingGo.AddComponent<MeshRenderer>();
            if (sharedMat != null) ringMr.sharedMaterial = sharedMat;

            // 0.85sn Fiziksel İp Bağlama Animasyonu İçin 3B Bitki Lifi Sarımı
            _lashingFiberAnimGo = new GameObject("CenterLashingFiberAnim3D");
            _lashingFiberAnimGo.transform.SetParent(_dynamicMatSlotsContainer, false);
            MeshFilter lashMf = _lashingFiberAnimGo.AddComponent<MeshFilter>();
            MeshRenderer lashMr = _lashingFiberAnimGo.AddComponent<MeshRenderer>();
            var lashDna = PhysicalItemShapeDna.CreateNatural(0x77AA31u, 100);
            lashMf.sharedMesh = PhysicalItemMeshFactory.GetOrCreateMesh(PhysicalItemArchetype.PlantFiber, 0, in lashDna, out _);
            if (sharedMat != null) lashMr.sharedMaterial = sharedMat;
            _lashingFiberAnimGo.SetActive(false);

            // 1) Ön İnce Deri Kemer Halkaları (HotbarSlots[0..8] -> Tuş 1..9)
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; i++)
            {
                _hotbar3DMatNodes[i] = CreateMatSlot3DNode(
                    _dynamicMatSlotsContainer,
                    $"MatBeltLoop_{i + 1}",
                    GetHotbarMatSlotLocalPos(i),
                    showLeatherStrap: true,
                    enableMultiPile: true,
                    sharedMat);
            }

            // 2) Karesiz Doğal Kumaş Yığınları (BackpackSlots[0..23] — Boşken hiçbir kare/pad görünmez!)
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; i++)
            {
                _backpack3DMatNodes[i] = CreateMatSlot3DNode(
                    _dynamicMatSlotsContainer,
                    $"MatOrganicPile_{i}",
                    GetBackpackMatSlotLocalPos(i),
                    showLeatherStrap: false,
                    enableMultiPile: true,
                    sharedMat);
            }

            // 3) Sol Üst 3B Zırh Köşesi (4 Zırh Yuvası — 2B Zırh penceresinin yerini alır!)
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.ArmorSlotCount; i++)
            {
                _armor3DMatNodes[i] = CreateMatSlot3DNode(
                    _dynamicMatSlotsContainer,
                    $"MatArmorCorner_{i}",
                    GetArmorCornerSlotLocalPos(i),
                    showLeatherStrap: true,
                    enableMultiPile: false,
                    sharedMat);
            }

            // 4) Merkez Üretim Dairesi Parçaları (CenterCraftSlots[0..5]) + Hazır Önizleme Modeli
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount; i++)
            {
                _centerCraft3DMatNodes[i] = CreateMatSlot3DNode(
                    _dynamicMatSlotsContainer,
                    $"MatCenterPiece_{i}",
                    GetCenterCraftSlotLocalPos(i),
                    showLeatherStrap: false,
                    enableMultiPile: true,
                    sharedMat);
            }

            _centerPreview3DNode = CreateMatSlot3DNode(
                _dynamicMatSlotsContainer,
                "MatCenterReadyPreview",
                CenterCraftLocalOrigin + new Vector3(0f, 0.042f, 0f),
                showLeatherStrap: false,
                enableMultiPile: false,
                sharedMat);

            // 5) Fareyle Havada Sürüklenen 3B Eşya Modeli (_dragged3DItemNode)
            _dragged3DItemNode = CreateMatSlot3DNode(
                _dynamicMatSlotsContainer,
                "MatDragged3DItemProxy",
                new Vector3(0f, 0.095f, 0f),
                showLeatherStrap: false,
                enableMultiPile: false,
                sharedMat);
            _dragged3DItemNode.SlotRoot.gameObject.SetActive(false);
        }

        private void CacheOriginalHandWeaponMeshesAndMaterials(
            GameObject? swordVisual,
            GameObject? pickaxeVisual,
            GameObject? axeVisual)
        {
            if (swordVisual != null && !_swordLegacyChildScanned)
            {
                _swordLegacyChildScanned = true;
                MeshRenderer? mr = swordVisual.GetComponent<MeshRenderer>() ?? swordVisual.GetComponentInChildren<MeshRenderer>(true);
                if (mr != null) _cachedSwordMat = mr.sharedMaterial;
                Transform? socketBlade = swordVisual.transform.Find("Socket_VoxelBlade");
                _cachedForgedBladeChild = socketBlade != null
                    ? socketBlade
                    : swordVisual.transform.Find("Forged16x32x4_DamascusSteelBlade");
            }
            if (pickaxeVisual != null && _cachedPickaxeMesh == null)
            {
                MeshFilter? mf = pickaxeVisual.GetComponentInChildren<MeshFilter>(true);
                if (mf != null && mf.sharedMesh != null) _cachedPickaxeMesh = mf.sharedMesh;
                MeshRenderer? mr = pickaxeVisual.GetComponentInChildren<MeshRenderer>(true);
                if (mr != null) _cachedPickaxeMat = mr.sharedMaterial;
            }
            if (axeVisual != null && _cachedAxeMesh == null)
            {
                Mesh? glbAxe = PhysicalItemMeshFactory.TryLoadRawItemCatalogGlb("item_tool_axe_iron.glb");
                MeshFilter? mf = axeVisual.GetComponentInChildren<MeshFilter>(true);
                if (glbAxe != null)
                {
                    _cachedAxeMesh = glbAxe;
                    if (mf != null) mf.sharedMesh = glbAxe;
                }
                else if (mf != null && mf.sharedMesh != null)
                {
                    _cachedAxeMesh = mf.sharedMesh;
                }
                MeshRenderer? mr = axeVisual.GetComponentInChildren<MeshRenderer>(true);
                if (mr != null) _cachedAxeMat = mr.sharedMaterial;
            }
        }

        private void ApplyEquippedSwordHandVisual(
            GameObject swordRoot,
            in VisualInventorySlot activeHandSlot,
            Material? sharedVoxelMat)
        {
            MeshFilter? mf = swordRoot.GetComponent<MeshFilter>() ?? swordRoot.GetComponentInChildren<MeshFilter>(true);
            if (mf == null) return;
            MeshRenderer? mr = mf.GetComponent<MeshRenderer>();

            bool isPrimitiveKnife = activeHandSlot.Kind == InventoryItemKind.WeaponSword && activeHandSlot.SubId == 1;
            if (isPrimitiveKnife)
            {
                if (_cachedForgedBladeChild != null && _cachedForgedBladeChild.gameObject.activeSelf)
                {
                    _cachedForgedBladeChild.gameObject.SetActive(false);
                }
                if ((swordRoot.transform.localScale - Vector3.one).sqrMagnitude > 1e-5f)
                {
                    swordRoot.transform.localScale = Vector3.one;
                }
                PhysicalItemShapeDna dna = activeHandSlot.GetEffectiveShapeDna();
                Mesh knifeMesh = PhysicalItemMeshFactory.GetOrCreateMesh(PhysicalItemArchetype.ToolPrimitiveKnife, 1, in dna, out _);
                if (mf.sharedMesh != knifeMesh) mf.sharedMesh = knifeMesh;
                if (mr != null && sharedVoxelMat != null && mr.sharedMaterial != sharedVoxelMat)
                {
                    mr.sharedMaterial = sharedVoxelMat;
                }
                return;
            }

            if (!Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(activeHandSlot.Kind, out CombatWeaponArchetype swordArch))
            {
                swordArch = CombatWeaponArchetype.Longsword;
            }

            if (_cachedForgedBladeChild != null && _cachedForgedBladeChild.gameObject.activeSelf)
            {
                _cachedForgedBladeChild.gameObject.SetActive(false);
            }

            ApplySwordArchetypeVisualMesh(swordRoot, swordArch, sharedVoxelMat ?? _cachedSwordMat, applyCombatScale: true);
        }

        /// <summary>
        /// Elde tutulan kilic ve bel kilifi icin tek gercek 3B dovme kilic .glb mesh'ini ve celik parlaklikli
        /// direct-RGB materyalini uygular (0 B/kare kararli durum).
        /// </summary>
        public static void ApplySwordArchetypeVisualMesh(
            GameObject targetGo,
            CombatWeaponArchetype archetype,
            Material? fallbackSharedMat,
            bool applyCombatScale)
        {
            if (targetGo == null) return;
            MeshFilter? mf = targetGo.GetComponent<MeshFilter>() ?? targetGo.GetComponentInChildren<MeshFilter>(true);
            if (mf == null) return;
            MeshRenderer? mr = mf.GetComponent<MeshRenderer>();

            Mesh archMesh = GetOrCreateSwordArchetypeMesh(archetype);
            if (mf.sharedMesh != archMesh)
            {
                mf.sharedMesh = archMesh;
            }

            Material? steelRgbMat = Stage1DirectionalCombatBridge.ResolveForgedWeaponSteelMaterial(fallbackSharedMat);
            Material? finalMat = steelRgbMat != null ? steelRgbMat : fallbackSharedMat;
            if (mr != null && finalMat != null && mr.sharedMaterial != finalMat)
            {
                mr.sharedMaterial = finalMat;
            }

            if (applyCombatScale)
            {
                Stage1DirectionalCombatBridge.GetWeaponStats(archetype, out _, out _, out _, out Vector3 archScale);
                if ((targetGo.transform.localScale - archScale).sqrMagnitude > 1e-5f)
                {
                    targetGo.transform.localScale = archScale;
                }
            }
        }

        private static Mesh GetOrCreateSwordArchetypeMesh(CombatWeaponArchetype archetype)
        {
            return Stage1DirectionalCombatBridge.GetOrLoadForgedSwordMesh(archetype);
        }

        private static void ApplyCustomKnappedOrMetalMeshToToolVisual(
            GameObject toolRoot,
            bool isCustomKnappedPrimitive,
            PhysicalItemArchetype primitiveArchetype,
            in PhysicalItemShapeDna dna,
            Mesh? cachedMetalMesh,
            Material? cachedMetalMat,
            Material? sharedVoxelMat)
        {
            MeshFilter? mf = toolRoot.GetComponentInChildren<MeshFilter>(true);
            if (mf == null) return;
            MeshRenderer? mr = mf.GetComponent<MeshRenderer>();

            if (isCustomKnappedPrimitive)
            {
                Mesh customMesh = PhysicalItemMeshFactory.GetOrCreateMesh(primitiveArchetype, 1, in dna, out _);
                if (mf.sharedMesh != customMesh)
                {
                    mf.sharedMesh = customMesh;
                }
                if (mr != null && sharedVoxelMat != null && mr.sharedMaterial != sharedVoxelMat)
                {
                    mr.sharedMaterial = sharedVoxelMat;
                }
            }
            else if (cachedMetalMesh != null)
            {
                if (mf.sharedMesh != cachedMetalMesh)
                {
                    mf.sharedMesh = cachedMetalMesh;
                }
                if (mr != null && cachedMetalMat != null && mr.sharedMaterial != cachedMetalMat)
                {
                    mr.sharedMaterial = cachedMetalMat;
                }
            }
        }

        private MatSlot3DVisualNode CreateMatSlot3DNode(
            Transform parent,
            string name,
            Vector3 localPos,
            bool showLeatherStrap,
            bool enableMultiPile,
            Material? sharedMat)
        {
            GameObject rootGo = new GameObject(name);
            rootGo.transform.SetParent(parent, false);
            rootGo.transform.localPosition = localPos;
            rootGo.transform.localRotation = Quaternion.identity;

            MeshFilter? padMf = null;
            if (showLeatherStrap)
            {
                GameObject strapGo = new GameObject("LeatherBeltStrap3D");
                strapGo.transform.SetParent(rootGo.transform, false);
                strapGo.transform.localPosition = new Vector3(0f, -0.026f, 0f);
                strapGo.transform.localScale = new Vector3(0.092f, 0.004f, 0.024f);
                padMf = strapGo.AddComponent<MeshFilter>();
                padMf.sharedMesh = _beltLoopStrapMesh;
                MeshRenderer padMr = strapGo.AddComponent<MeshRenderer>();
                if (sharedMat != null) padMr.sharedMaterial = sharedMat;
            }

            int instCount = enableMultiPile ? MaxPileVisualInstances : 1;
            Transform[] pileTr = new Transform[instCount];
            MeshFilter[] pileMf = new MeshFilter[instCount];
            MeshRenderer[] pileMr = new MeshRenderer[instCount];

            for (int k = 0; k < instCount; k++)
            {
                GameObject itemGo = new GameObject(k == 0 ? "Item3DModel_0" : $"PileItem3D_{k}");
                itemGo.transform.SetParent(rootGo.transform, false);
                itemGo.transform.localPosition = new Vector3(0f, 0.028f, 0f);
                MeshFilter mf = itemGo.AddComponent<MeshFilter>();
                MeshRenderer mr = itemGo.AddComponent<MeshRenderer>();
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                itemGo.SetActive(false);

                pileTr[k] = itemGo.transform;
                pileMf[k] = mf;
                pileMr[k] = mr;
            }

            return new MatSlot3DVisualNode
            {
                SlotRoot = rootGo.transform,
                PadMeshFilter = padMf,
                ItemTransform = pileTr[0],
                ItemMeshFilter = pileMf[0],
                ItemMeshRenderer = pileMr[0],
                PileTransforms = pileTr,
                PileMeshFilters = pileMf,
                PileMeshRenderers = pileMr,
                BaseLocalPos = localPos,
                CachedKind = InventoryItemKind.Empty,
                CachedSubId = 0,
                CachedCount = 0
            };
        }

        private Mesh BuildThinLeatherStrapMesh(byte matId, string meshName)
        {
            _matMeshTris.Clear();
            HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f),
                matId: matId,
                shapeId: 1,
                rotationState: 0,
                damageState: 1,
                _matMeshTris);
            return HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_matMeshTris, meshName);
        }

        private Mesh BuildStitchedCenterCircleRingMesh(string meshName)
        {
            _matMeshTris.Clear();
            const int segs = 20;
            const float rInner = 0.175f;
            const float rOuter = 0.192f;
            const float yTop = 0.004f;

            for (int i = 0; i < segs; i++)
            {
                if ((i & 1) == 1) continue; // Kesikli deri dikiş halkası estetiği!
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 0.72f) / segs) * Mathf.PI * 2f;

                var p0 = new System.Numerics.Vector3(Mathf.Cos(a0) * rInner, yTop, Mathf.Sin(a0) * rInner);
                var p1 = new System.Numerics.Vector3(Mathf.Cos(a0) * rOuter, yTop, Mathf.Sin(a0) * rOuter);
                var p2 = new System.Numerics.Vector3(Mathf.Cos(a1) * rOuter, yTop, Mathf.Sin(a1) * rOuter);
                var p3 = new System.Numerics.Vector3(Mathf.Cos(a1) * rInner, yTop, Mathf.Sin(a1) * rInner);

                HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(p0, p2, p1, MaterialIdCatalog.OakWood, 195, 220, _matMeshTris);
                HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(p0, p3, p2, MaterialIdCatalog.OakWood, 195, 220, _matMeshTris);
            }
            return HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_matMeshTris, meshName);
        }

        private void SyncDynamic3DMatVisuals(float dt, Material? sharedMat, bool forceInstant = false)
        {
            if (_dynamicMatSlotsContainer == null) return;

            if (_initializedMatRoot != null)
            {
                InventoryUi.CenterCraftWorldPos = _initializedMatRoot.TransformPoint(CenterCraftLocalOrigin);
            }

            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; i++)
            {
                bool isHovered = _hoveredMatZone == MatHitZone.Hotbar && _hoveredMatSlotIndex == i;
                bool isSelected = InventoryUi.SelectedHotbarIndex == i;
                UpdateSingleMatSlot3DNode(
                    ref _hotbar3DMatNodes[i],
                    in InventoryUi.HotbarSlots[i],
                    isHovered,
                    isSelected,
                    isCompactZone: true,
                    dt,
                    sharedMat,
                    forceInstant);
            }

            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; i++)
            {
                bool isHovered = _hoveredMatZone == MatHitZone.Backpack && _hoveredMatSlotIndex == i;
                UpdateSingleMatSlot3DNode(
                    ref _backpack3DMatNodes[i],
                    in InventoryUi.BackpackSlots[i],
                    isHovered,
                    isSelected: false,
                    isCompactZone: false,
                    dt,
                    sharedMat,
                    forceInstant);
            }

            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.ArmorSlotCount; i++)
            {
                bool isHovered = _hoveredMatZone == MatHitZone.Armor && _hoveredMatSlotIndex == i;
                UpdateSingleMatSlot3DNode(
                    ref _armor3DMatNodes[i],
                    in InventoryUi.EquippedArmorSlots[i],
                    isHovered,
                    isSelected: !InventoryUi.EquippedArmorSlots[i].IsEmpty,
                    isCompactZone: true,
                    dt,
                    sharedMat,
                    forceInstant);
            }

            InventoryUi.RefreshCenterCraftEvaluation();
            float bindProgress01 = _centerBindingAnimTimer > 0f
                ? 1f - Mathf.Clamp01(_centerBindingAnimTimer / 0.85f)
                : 0f;

            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount; i++)
            {
                bool isHovered = _hoveredMatZone == MatHitZone.CenterCraft && _hoveredMatSlotIndex == i;
                Vector3 baseCenterPos = GetCenterCraftSlotLocalPos(i);
                if (_centerCraft3DMatNodes[i].SlotRoot != null)
                {
                    Vector3 converged = Vector3.Lerp(
                        baseCenterPos,
                        CenterCraftLocalOrigin + new Vector3(0f, 0.025f, 0f),
                        Mathf.SmoothStep(0f, 1f, bindProgress01));
                    _centerCraft3DMatNodes[i].SlotRoot.localPosition = converged;
                }

                UpdateSingleMatSlot3DNode(
                    ref _centerCraft3DMatNodes[i],
                    in InventoryUi.CenterCraftSlots[i],
                    isHovered,
                    isSelected: false,
                    isCompactZone: false,
                    dt,
                    sharedMat,
                    forceInstant);
            }

            if (_lashingFiberAnimGo != null)
            {
                if (_centerBindingAnimTimer > 0f)
                {
                    _lashingFiberAnimGo.SetActive(true);
                    float spinRad = bindProgress01 * Mathf.PI * 6f;
                    float orbitR = Mathf.Lerp(0.088f, 0.014f, bindProgress01);
                    _lashingFiberAnimGo.transform.localPosition = CenterCraftLocalOrigin + new Vector3(
                        Mathf.Cos(spinRad) * orbitR,
                        0.048f + Mathf.Sin(bindProgress01 * Mathf.PI) * 0.022f,
                        Mathf.Sin(spinRad) * orbitR);
                    _lashingFiberAnimGo.transform.localRotation = Quaternion.Euler(35f, bindProgress01 * 1080f, 20f);
                    _lashingFiberAnimGo.transform.localScale = Vector3.one * Mathf.Lerp(0.32f, 0.16f, bindProgress01);
                }
                else if (_lashingFiberAnimGo.activeSelf)
                {
                    _lashingFiberAnimGo.SetActive(false);
                }
            }

            bool centerReady = InventoryUi.ActiveCenterCraftEval.IsCraftable && !InventoryUi.CenterCraftPreviewSlot.IsEmpty && _centerBindingAnimTimer <= 0f;
            VisualInventorySlot previewToShow = centerReady ? InventoryUi.CenterCraftPreviewSlot : default;
            UpdateSingleMatSlot3DNode(
                ref _centerPreview3DNode,
                in previewToShow,
                isHovered: _hoveredMatZone == MatHitZone.CenterCraft,
                isSelected: centerReady,
                isCompactZone: false,
                dt,
                sharedMat,
                forceInstant);

            if (!InventoryUi.CursorHeldSlot.IsEmpty)
            {
                _dragged3DItemNode.SlotRoot.gameObject.SetActive(true);
                UpdateSingleMatSlot3DNode(
                    ref _dragged3DItemNode,
                    in InventoryUi.CursorHeldSlot,
                    isHovered: true,
                    isSelected: false,
                    isCompactZone: false,
                    dt,
                    sharedMat,
                    forceInstant: true);
            }
            else if (_dragged3DItemNode.SlotRoot != null && _dragged3DItemNode.SlotRoot.gameObject.activeSelf)
            {
                _dragged3DItemNode.SlotRoot.gameObject.SetActive(false);
            }
        }

        private void UpdateSingleMatSlot3DNode(
            ref MatSlot3DVisualNode node,
            in VisualInventorySlot slot,
            bool isHovered,
            bool isSelected,
            bool isCompactZone,
            float dt,
            Material? sharedMat,
            bool forceInstant)
        {
            if (node.PadMeshFilter != null)
            {
                node.PadMeshFilter.sharedMesh = isHovered
                    ? _padHoveredMesh
                    : (isSelected ? _padSelectedHolsterMesh : _beltLoopStrapMesh);
            }

            Transform[]? pileTr = node.PileTransforms;
            MeshFilter[]? pileMf = node.PileMeshFilters;
            MeshRenderer[]? pileMr = node.PileMeshRenderers;
            if (pileTr == null || pileMf == null || pileMr == null) return;

            if (slot.IsEmpty || slot.Count <= 0)
            {
                for (int k = 0; k < pileTr.Length; k++)
                {
                    if (pileTr[k].gameObject.activeSelf) pileTr[k].gameObject.SetActive(false);
                }
                node.CachedKind = InventoryItemKind.Empty;
                node.CachedSubId = 0;
                node.CachedCount = 0;
                node.CachedShapeSeed = 0u;
                node.CachedKnapMask = 0UL;
                return;
            }

            PhysicalItemShapeDna baseDna = slot.GetEffectiveShapeDna();
            uint effSeed = baseDna.EffectiveSeed;
            ulong effMask = baseDna.KnapMask64;
            int visibleInstances = Mathf.Clamp(slot.Count, 1, pileTr.Length);
            bool needRebuildMeshes = node.CachedKind != slot.Kind ||
                                     node.CachedSubId != slot.SubId ||
                                     node.CachedShapeSeed != effSeed ||
                                     node.CachedKnapMask != effMask ||
                                     node.CachedCount != visibleInstances ||
                                     pileMf[0].sharedMesh == null;

            if (needRebuildMeshes)
            {
                node.CachedKind = slot.Kind;
                node.CachedSubId = slot.SubId;
                node.CachedShapeSeed = effSeed;
                node.CachedKnapMask = effMask;
                node.CachedCount = visibleInstances;

                PhysicalItemArchetype physArch = slot.MapToPhysicalArchetype();
                bool hasPerPieceDna = physArch != PhysicalItemArchetype.None && physArch != PhysicalItemArchetype.ArchitecturalBlock;

                bool isForgedSwordSlot = Stage1VisualHotbarAndInventoryUi.IsSwordKind(slot.Kind) &&
                                         !(slot.Kind == InventoryItemKind.WeaponSword && slot.SubId == 1);
                Material? targetMat = isForgedSwordSlot
                    ? (Stage1DirectionalCombatBridge.ResolveForgedWeaponSteelMaterial(sharedMat) ?? sharedMat)
                    : sharedMat;

                for (int k = 0; k < visibleInstances; k++)
                {
                    if (hasPerPieceDna && k > 0)
                    {
                        PhysicalItemShapeDna pieceDna = baseDna.DeriveStackInstance(k);
                        pileMf[k].sharedMesh = PhysicalItemMeshFactory.GetOrCreateMesh(physArch, slot.SubId, in pieceDna, out _);
                    }
                    else
                    {
                        pileMf[k].sharedMesh = GetOrCreate3DMatMeshForSlot(in slot);
                    }

                    if (targetMat != null && pileMr[k] != null && pileMr[k].sharedMaterial != targetMat)
                    {
                        pileMr[k].sharedMaterial = targetMat;
                    }
                }
            }

            GetSlot3DPoseAndScale(in slot, isCompactZone, out Vector3 restOffset, out Quaternion restRot, out Vector3 baseScale);
            float hoverLiftY = isHovered ? 0.024f : 0f;
            float hoverScaleMult = isHovered ? 1.12f : 1.0f;

            for (int k = 0; k < pileTr.Length; k++)
            {
                if (k >= visibleInstances)
                {
                    if (pileTr[k].gameObject.activeSelf) pileTr[k].gameObject.SetActive(false);
                    continue;
                }

                if (!pileTr[k].gameObject.activeSelf) pileTr[k].gameObject.SetActive(true);

                ComputeNaturalPileInstanceOffset(slot.Kind, k, visibleInstances, isCompactZone, out Vector3 pileOff, out Quaternion pileRot);
                Vector3 targetPos = restOffset + pileOff + new Vector3(0f, hoverLiftY, 0f);
                Quaternion targetRot = restRot * pileRot;
                if (isHovered && k == visibleInstances - 1)
                {
                    targetRot = targetRot * Quaternion.Euler(0f, Mathf.Sin(Time.unscaledTime * 4.5f) * 8f, 0f);
                }
                Vector3 targetScale = baseScale * hoverScaleMult;

                if (forceInstant)
                {
                    pileTr[k].localPosition = targetPos;
                    pileTr[k].localRotation = targetRot;
                    pileTr[k].localScale = targetScale;
                }
                else
                {
                    float t = Mathf.Clamp01(dt * 16f);
                    pileTr[k].localPosition = Vector3.Lerp(pileTr[k].localPosition, targetPos, t);
                    pileTr[k].localRotation = Quaternion.Slerp(pileTr[k].localRotation, targetRot, t);
                    pileTr[k].localScale = Vector3.Lerp(pileTr[k].localScale, targetScale, t);
                }
            }
        }

        private static void ComputeNaturalPileInstanceOffset(
            InventoryItemKind kind,
            int instanceIndex,
            int totalShown,
            bool isCompactZone,
            out Vector3 localOffset,
            out Quaternion localRotDelta)
        {
            if (instanceIndex <= 0 || totalShown <= 1)
            {
                localOffset = Vector3.zero;
                localRotDelta = Quaternion.identity;
                return;
            }

            float spreadScale = isCompactZone ? 0.45f : 1.0f;
            if (kind == InventoryItemKind.Stick || kind == InventoryItemKind.SplitFirewood)
            {
                // Dal ve yarma odunlar The Forest gibi yan yana ve üst üste piramit demet halinde dizilir!
                int row = instanceIndex / 4;
                int col = instanceIndex % 4;
                float xOff = ((col - 1.5f) * 0.022f + (row & 1) * 0.009f) * spreadScale;
                float yOff = row * 0.015f;
                float zOff = (((instanceIndex * 37) % 5) - 2) * 0.006f * spreadScale;
                float yaw = (((instanceIndex * 53) % 15) - 7) * 1.4f;
                localOffset = new Vector3(xOff, yOff, zOff);
                localRotDelta = Quaternion.Euler(0f, yaw, 0f);
                return;
            }

            if (kind == InventoryItemKind.LeafPile || kind == InventoryItemKind.PlantFiber || kind == InventoryItemKind.RawHide)
            {
                float golden = instanceIndex * 2.39996f;
                float rad = 0.016f * Mathf.Sqrt(instanceIndex) * spreadScale;
                localOffset = new Vector3(Mathf.Cos(golden) * rad, instanceIndex * 0.0045f, Mathf.Sin(golden) * rad);
                localRotDelta = Quaternion.Euler(0f, (instanceIndex * 47f) % 360f, 0f);
                return;
            }

            // Taşlar, çakmaktaşları, cevherler, toprak, meyveler: doğal altın-açı kümesi halinde üst üste öbeklenir!
            float gAngle = instanceIndex * 2.39996f;
            int layer = instanceIndex / 6;
            int inLayer = instanceIndex % 6;
            float r = (0.021f * Mathf.Sqrt(inLayer + 1) * (1f - layer * 0.18f)) * spreadScale;
            localOffset = new Vector3(
                Mathf.Cos(gAngle) * r,
                layer * 0.018f + (inLayer & 1) * 0.003f,
                Mathf.Sin(gAngle) * r);
            localRotDelta = Quaternion.Euler(
                ((instanceIndex * 19) % 14) - 7f,
                (instanceIndex * 67f) % 360f,
                ((instanceIndex * 29) % 14) - 7f);
        }

        private static void GetSlot3DPoseAndScale(
            in VisualInventorySlot slot,
            bool isHotbarSlot,
            out Vector3 localOffset,
            out Quaternion localRot,
            out Vector3 localScale)
        {
            float slotScaleFactor = isHotbarSlot ? 0.84f : 1.0f;
            PhysicalItemArchetype physArch = slot.MapToPhysicalArchetype();
            if (physArch != PhysicalItemArchetype.None && physArch != PhysicalItemArchetype.ArchitecturalBlock)
            {
                System.Numerics.Vector3 nat = PhysicalItemMeshFactory.ComputeNaturalVariantScale(physArch, slot.GetEffectiveShapeDna());
                Vector3 natScale = new Vector3(nat.X, nat.Y, nat.Z);
                float yaw = ((slot.GetEffectiveShapeDna().EffectiveSeed % 9u) * 14f) - 42f;
                bool isLongTool = physArch == PhysicalItemArchetype.ToolPrimitiveAxe ||
                                  physArch == PhysicalItemArchetype.ToolPrimitivePickaxe ||
                                  physArch == PhysicalItemArchetype.ToolPrimitiveKnife ||
                                  physArch == PhysicalItemArchetype.ToolPrimitiveHammer;
                localOffset = new Vector3(0f, 0.032f, 0f);
                localRot = isLongTool ? Quaternion.Euler(84f, 28f + yaw * 0.25f, 0f) : Quaternion.Euler(6f, 24f + yaw, -4f);
                float fitFactor = isLongTool ? 0.28f : 0.38f;
                localScale = natScale * (fitFactor * slotScaleFactor);
                return;
            }

            switch (slot.Kind)
            {
                case InventoryItemKind.WeaponSword:
                    localOffset = new Vector3(0f, 0.026f, -0.02f);
                    localRot = Quaternion.Euler(88f, 38f, 0f);
                    localScale = new Vector3(0.14f, 0.14f, 0.14f) * slotScaleFactor;
                    break;

                case InventoryItemKind.WeaponKatana:
                    localOffset = new Vector3(0f, 0.026f, -0.02f);
                    localRot = Quaternion.Euler(88f, 34f, 6f);
                    localScale = new Vector3(0.14f, 0.15f, 0.14f) * slotScaleFactor;
                    break;

                case InventoryItemKind.WeaponGreatsword:
                    localOffset = new Vector3(0f, 0.028f, -0.02f);
                    localRot = Quaternion.Euler(88f, 42f, 0f);
                    localScale = new Vector3(0.165f, 0.175f, 0.165f) * slotScaleFactor;
                    break;

                case InventoryItemKind.WeaponRapier:
                    localOffset = new Vector3(0f, 0.026f, -0.02f);
                    localRot = Quaternion.Euler(88f, 30f, 0f);
                    localScale = new Vector3(0.135f, 0.155f, 0.135f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ScrollMartialStance:
                    localOffset = new Vector3(0f, 0.032f, 0f);
                    localRot = Quaternion.Euler(8f, 28f, 84f);
                    localScale = new Vector3(0.32f, 0.32f, 0.32f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolPickaxe:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(88f, 32f, 0f);
                    localScale = new Vector3(0.24f, 0.24f, 0.24f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolAxe:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(88f, -28f, 0f);
                    localScale = new Vector3(0.24f, 0.24f, 0.24f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolMicroChisel:
                    localOffset = new Vector3(0f, 0.026f, 0f);
                    localRot = Quaternion.Euler(82f, 30f, 12f);
                    localScale = new Vector3(0.42f, 0.42f, 0.42f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolFluidFlask:
                case InventoryItemKind.FoodCleanWater:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(8f, 22f, -6f);
                    localScale = new Vector3(0.42f, 0.42f, 0.42f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolFluidBucket:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(6f, 18f, -4f);
                    localScale = new Vector3(0.38f, 0.38f, 0.38f) * slotScaleFactor;
                    break;

                case InventoryItemKind.ToolFluidCauldron:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(4f, 14f, -3f);
                    localScale = new Vector3(0.36f, 0.36f, 0.36f) * slotScaleFactor;
                    break;

                case InventoryItemKind.PotionHealth:
                case InventoryItemKind.PotionStamina:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(6f, 24f, -4f);
                    localScale = new Vector3(0.46f, 0.46f, 0.46f) * slotScaleFactor;
                    break;

                case InventoryItemKind.MedicalBandage:
                    localOffset = new Vector3(0f, 0.026f, 0f);
                    localRot = Quaternion.Euler(4f, 20f, 0f);
                    localScale = new Vector3(0.48f, 0.48f, 0.48f) * slotScaleFactor;
                    break;

                case InventoryItemKind.PlaceableCampfire:
                    localOffset = new Vector3(0f, 0.028f, 0f);
                    localRot = Quaternion.Euler(78f, 26f, 0f);
                    localScale = new Vector3(0.34f, 0.34f, 0.34f) * slotScaleFactor;
                    break;

                default: // VoxelBlock ve diger mimari bloklar
                    float stackHeightMult = Mathf.Lerp(0.85f, 1.35f, Mathf.Clamp01(slot.Count / 24f));
                    localOffset = new Vector3(0f, 0.042f * stackHeightMult, 0f);
                    localRot = Quaternion.Euler(0f, 24f, 0f);
                    localScale = new Vector3(0.076f, 0.076f * stackHeightMult, 0.076f) * slotScaleFactor;
                    break;
            }
        }

        private Mesh GetOrCreate3DMatMeshForSlot(in VisualInventorySlot slot)
        {
            if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(slot.Kind) &&
                !(slot.Kind == InventoryItemKind.WeaponSword && slot.SubId == 1) &&
                Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(slot.Kind, out CombatWeaponArchetype matSwordArch))
            {
                return GetOrCreateSwordArchetypeMesh(matSwordArch);
            }
            if (slot.Kind == InventoryItemKind.ToolPickaxe && slot.SubId == 0 && _cachedPickaxeMesh != null) return _cachedPickaxeMesh;
            if (slot.Kind == InventoryItemKind.ToolAxe && slot.SubId == 0 && _cachedAxeMesh != null) return _cachedAxeMesh;

            if (slot.Kind == InventoryItemKind.ArmorHelmet ||
                slot.Kind == InventoryItemKind.ArmorChestplate ||
                slot.Kind == InventoryItemKind.ArmorVambrace ||
                slot.Kind == InventoryItemKind.ArmorGreaves)
            {
                int armorZone = Stage1VisualHotbarAndInventoryUi.GetArmorSlotIndexForItemKind(slot.Kind);
                byte armorTier = slot.SubId == 0 ? (byte)4 : slot.SubId;
                string glbName = GlbHierarchyLoader.ResolveArmorSlotGlbFileName(armorZone, armorTier);
                Mesh? glbArmorMesh = GlbHierarchyLoader.LoadArmorSlotMeshCached(glbName);
                if (glbArmorMesh != null)
                {
                    return glbArmorMesh;
                }
            }

            PhysicalItemShapeDna slotDna = slot.GetEffectiveShapeDna();
            Mesh? catalogItemMesh = PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh(
                (int)slot.Kind, slot.SubId, in slotDna, out _);
            if (catalogItemMesh != null)
            {
                return catalogItemMesh;
            }

            PhysicalItemArchetype physArch = slot.MapToPhysicalArchetype();
            if (physArch != PhysicalItemArchetype.None && physArch != PhysicalItemArchetype.ArchitecturalBlock)
            {
                return PhysicalItemMeshFactory.GetOrCreateMesh(physArch, slot.SubId, in slotDna, out _);
            }

            int cacheKey = ((int)slot.Kind << 8) | slot.SubId;
            if (_matItemMeshCache.TryGetValue(cacheKey, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            // PT-07: Kılıc ve kazma disindaki ozel alet/kap/iksir/mesale/parsomen esyalari icin Blender 4.2 GLB modellerini yukle
            Mesh? catalogGlbMesh = TryLoadSpecialSlotCatalogGlbMesh(in slot);
            if (catalogGlbMesh != null)
            {
                _matItemMeshCache[cacheKey] = catalogGlbMesh;
                return catalogGlbMesh;
            }

            _matMeshTris.Clear();
            switch (slot.Kind)
            {
                case InventoryItemKind.WeaponSword:
                case InventoryItemKind.WeaponKatana:
                case InventoryItemKind.WeaponGreatsword:
                case InventoryItemKind.WeaponRapier:
                {
                    Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(slot.Kind, out CombatWeaponArchetype arch);
                    return GetOrCreateSwordArchetypeMesh(arch);
                }

                case InventoryItemKind.ScrollMartialStance:
                    EmitProceduralMartialScrollTris(slot.SubId, _matMeshTris);
                    break;

                case InventoryItemKind.ToolPickaxe:
                case InventoryItemKind.ToolAxe:
                case InventoryItemKind.ToolMicroChisel:
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f),
                        slot.SubId == 1 ? MaterialIdCatalog.Cobblestone : MaterialIdCatalog.Steel,
                        7, 0, 0, _matMeshTris);
                    break;

                case InventoryItemKind.ToolFluidFlask:
                case InventoryItemKind.ToolFluidBucket:
                case InventoryItemKind.ToolFluidCauldron:
                {
                    byte emptyMat = slot.Kind == InventoryItemKind.ToolFluidCauldron
                        ? MaterialIdCatalog.Bronze
                        : (slot.Kind == InventoryItemKind.ToolFluidBucket ? MaterialIdCatalog.OakWood : MaterialIdCatalog.Marble);
                    byte flaskMat = slot.SubId == 2
                        ? MaterialIdCatalog.MagmaBlock
                        : (slot.SubId == 1 ? MaterialIdCatalog.AstralOre : emptyMat);
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), flaskMat, 6, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.MetalIngot:
                {
                    byte ingotMat = slot.SubId switch
                    {
                        1 => MaterialIdCatalog.CopperOre,
                        2 => MaterialIdCatalog.IronOre,
                        3 => MaterialIdCatalog.MithrilOre,
                        _ => MaterialIdCatalog.Steel
                    };
                    EmitProceduralIngotPyramidTris(ingotMat, _matMeshTris);
                    break;
                }

                case InventoryItemKind.OreChunk:
                {
                    byte oreMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.GoldOre;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), oreMat, 7, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.RoughStoneChunk:
                {
                    byte stoneMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.Stone;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), stoneMat, 63, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.LooseDirtClod:
                {
                    byte dirtMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.Dirt;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), dirtMat, 63, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.SplitFirewood:
                {
                    byte woodMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.OakWood;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), woodMat, 7, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.Stick:
                {
                    byte stickMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.Ironwood;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), stickMat, 63, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.FlintStone:
                case InventoryItemKind.KnappedAxeHead:
                case InventoryItemKind.KnappedPickaxeHead:
                case InventoryItemKind.KnappedKnifeBlade:
                {
                    byte flintMat = slot.Kind == InventoryItemKind.KnappedPickaxeHead ? MaterialIdCatalog.Cobblestone : MaterialIdCatalog.Basalt;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), flintMat, 6, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.PlantFiber:
                {
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), MaterialIdCatalog.GlowingMoss, 63, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.PlaceableStoneKiln:
                {
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), MaterialIdCatalog.PrimitiveStoneKilnBlock, 7, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.ArmorHelmet:
                case InventoryItemKind.ArmorChestplate:
                case InventoryItemKind.ArmorVambrace:
                case InventoryItemKind.ArmorGreaves:
                {
                    byte armorMat = slot.SubId switch
                    {
                        1 => MaterialIdCatalog.OakWood,
                        2 => MaterialIdCatalog.Ironwood,
                        3 => MaterialIdCatalog.Bronze,
                        4 => MaterialIdCatalog.Steel,
                        5 => MaterialIdCatalog.MithrilOre,
                        _ => MaterialIdCatalog.Steel
                    };
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), armorMat, 6, 0, 0, _matMeshTris);
                    break;
                }

                case InventoryItemKind.PotionHealth:
                case InventoryItemKind.PotionStamina:
                case InventoryItemKind.MedicalBandage:
                case InventoryItemKind.FoodCookedMeat:
                case InventoryItemKind.FoodWildBerries:
                case InventoryItemKind.FoodCleanWater:
                case InventoryItemKind.PlaceableCampfire:
                {
                    byte consMat = slot.Kind == InventoryItemKind.PlaceableCampfire
                        ? MaterialIdCatalog.CampfireBlock
                        : (slot.Kind == InventoryItemKind.PotionHealth ? MaterialIdCatalog.RedDiamondGem : MaterialIdCatalog.AstralOre);
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), consMat, 6, 0, 0, _matMeshTris);
                    break;
                }

                default: // VoxelBlock
                {
                    byte blockMat = slot.SubId != 0 ? slot.SubId : MaterialIdCatalog.Stone;
                    byte shape = (blockMat == MaterialIdCatalog.OakWood || blockMat == MaterialIdCatalog.Ironwood) ? (byte)7 : (byte)1;
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                        new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), blockMat, shape, 0, 0, _matMeshTris);
                    break;
                }
            }

            Mesh created = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_matMeshTris, $"Mesh_3DMatItem_{slot.Kind}_{slot.SubId}");
            _matItemMeshCache[cacheKey] = created;
            return created;
        }

        private static Mesh? TryLoadSpecialSlotCatalogGlbMesh(in VisualInventorySlot slot)
        {
            PhysicalItemShapeDna dna = slot.GetEffectiveShapeDna();
            return PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh((int)slot.Kind, slot.SubId, in dna, out _);
        }

        private static void AddUberShaderBoxTris(
            List<FacetedVoxelTriangle> tris,
            System.Numerics.Vector3 center,
            System.Numerics.Vector3 halfExtents,
            byte matId,
            byte sharpness,
            byte ao = 242)
        {
            var b0 = center + new System.Numerics.Vector3(-halfExtents.X, -halfExtents.Y, -halfExtents.Z);
            var b1 = center + new System.Numerics.Vector3(halfExtents.X, -halfExtents.Y, -halfExtents.Z);
            var b2 = center + new System.Numerics.Vector3(halfExtents.X, -halfExtents.Y, halfExtents.Z);
            var b3 = center + new System.Numerics.Vector3(-halfExtents.X, -halfExtents.Y, halfExtents.Z);

            var t0 = center + new System.Numerics.Vector3(-halfExtents.X, halfExtents.Y, -halfExtents.Z);
            var t1 = center + new System.Numerics.Vector3(halfExtents.X, halfExtents.Y, -halfExtents.Z);
            var t2 = center + new System.Numerics.Vector3(halfExtents.X, halfExtents.Y, halfExtents.Z);
            var t3 = center + new System.Numerics.Vector3(-halfExtents.X, halfExtents.Y, halfExtents.Z);

            byte sideSharp = (byte)Mathf.Max(90, sharpness - 18);
            // +Y & -Y
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(t0, t3, t2, matId, sharpness, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(t0, t2, t1, matId, sharpness, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, b1, b2, matId, sideSharp, (byte)(ao - 12), tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, b2, b3, matId, sideSharp, (byte)(ao - 12), tris);
            // -Z & +Z
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, t0, t1, matId, sharpness, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, t1, b1, matId, sharpness, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b2, t2, t3, matId, sharpness, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b2, t3, b3, matId, sharpness, ao, tris);
            // +X & -X
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b1, t1, t2, matId, sideSharp, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b1, t2, b2, matId, sideSharp, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b3, t3, t0, matId, sideSharp, ao, tris);
            HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b3, t0, b0, matId, sideSharp, ao, tris);
        }

        private static void EmitProceduralMartialScrollTris(byte stanceSubId, List<FacetedVoxelTriangle> tris)
        {
            CombatMartialStance stance = Stage1VisualHotbarAndInventoryUi.ResolveScrollMartialStance(stanceSubId);
            byte sealMat = stance switch
            {
                CombatMartialStance.Iaido_QuickDraw => MaterialIdCatalog.RubyGem,
                CombatMartialStance.Fencing_Punta => MaterialIdCatalog.MithrilOre,
                CombatMartialStance.TwoHand_Juggernaut => MaterialIdCatalog.CopperOre,
                _ => MaterialIdCatalog.SapphireGem
            };

            // Rulo parsomen govdesi + ahsap cubuklar + altin uclar + muhur mumu
            AddUberShaderBoxTris(tris, new(0f, 0f, 0f), new(0.095f, 0.24f, 0.095f), MaterialIdCatalog.Sand, 145);
            AddUberShaderBoxTris(tris, new(0f, 0.26f, 0f), new(0.115f, 0.028f, 0.115f), MaterialIdCatalog.OakWood, 165);
            AddUberShaderBoxTris(tris, new(0f, -0.26f, 0f), new(0.115f, 0.028f, 0.115f), MaterialIdCatalog.OakWood, 165);
            AddUberShaderBoxTris(tris, new(0f, 0.31f, 0f), new(0.042f, 0.024f, 0.042f), MaterialIdCatalog.GoldOre, 228);
            AddUberShaderBoxTris(tris, new(0f, -0.31f, 0f), new(0.042f, 0.024f, 0.042f), MaterialIdCatalog.GoldOre, 228);
            AddUberShaderBoxTris(tris, new(0f, 0f, 0f), new(0.104f, 0.040f, 0.104f), sealMat, 220);
            AddUberShaderBoxTris(tris, new(0f, 0f, -0.112f), new(0.056f, 0.056f, 0.020f), sealMat, 238);
        }

        private static void EmitProceduralIngotPyramidTris(byte matId, List<FacetedVoxelTriangle> tris)
        {
            ReadOnlySpan<int> layerCounts = stackalloc int[3] { 3, 2, 1 };
            for (int layer = 0; layer < layerCounts.Length; layer++)
            {
                int n = layerCounts[layer];
                float yBase = layer * 0.042f;
                float startOffset = -(n - 1) * 0.042f;
                for (int rz = 0; rz < n; rz++)
                {
                    for (int rx = 0; rx < n; rx++)
                    {
                        var c = new System.Numerics.Vector3(startOffset + rx * 0.084f, yBase, startOffset + rz * 0.084f);
                        var b0 = c + new System.Numerics.Vector3(-0.035f, 0f, -0.020f);
                        var b1 = c + new System.Numerics.Vector3(0.035f, 0f, -0.020f);
                        var b2 = c + new System.Numerics.Vector3(0.035f, 0f, 0.020f);
                        var b3 = c + new System.Numerics.Vector3(-0.035f, 0f, 0.020f);

                        var t0 = c + new System.Numerics.Vector3(-0.026f, 0.038f, -0.014f);
                        var t1 = c + new System.Numerics.Vector3(0.026f, 0.038f, -0.014f);
                        var t2 = c + new System.Numerics.Vector3(0.026f, 0.038f, 0.014f);
                        var t3 = c + new System.Numerics.Vector3(-0.026f, 0.038f, 0.014f);

                        byte shade = (byte)(195 + ((rx + rz + layer) % 3) * 18);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(t0, t3, t2, matId, shade, 245, tris);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(t0, t2, t1, matId, shade, 245, tris);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, t0, t1, matId, (byte)(shade - 20), 230, tris);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b0, t1, b1, matId, (byte)(shade - 25), 230, tris);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b2, t2, t3, matId, (byte)(shade - 20), 230, tris);
                        HybridSurfaceNetsAndShapeMesher.AddFacetedTriangle(b2, t3, b3, matId, (byte)(shade - 25), 230, tris);
                    }
                }
            }
        }

        private bool TryHit3DMatSlot(Vector3 localHit, out MatHitZone zone, out int slotIndex, out Vector3 slotLocalCenter)
        {
            zone = MatHitZone.None;
            slotIndex = -1;
            slotLocalCenter = Vector3.zero;

            if (localHit.x < -0.74f || localHit.x > 0.78f || localHit.z < -0.50f || localHit.z > 0.50f)
            {
                return false;
            }

            // 1) Ön Deri Kemer Şeridi: HotbarSlots[0..8] -> Tuş 1..9
            if (localHit.z <= -0.28f && localHit.z >= -0.48f && Mathf.Abs(localHit.x) <= 0.60f)
            {
                int idx = Mathf.Clamp(Mathf.RoundToInt((localHit.x - (-0.52f)) / 0.13f), 0, Stage1VisualHotbarAndInventoryUi.HotbarSlotCount - 1);
                zone = MatHitZone.Hotbar;
                slotIndex = idx;
                slotLocalCenter = GetHotbarMatSlotLocalPos(idx);
                return true;
            }

            // 2) Sol Üst 3B Zırh Köşesi (4 Zırh Yuvası)
            if (localHit.x <= -0.43f && localHit.z >= 0.16f)
            {
                int bestArm = 0;
                float bestArmDist = float.MaxValue;
                for (int a = 0; a < Stage1VisualHotbarAndInventoryUi.ArmorSlotCount; a++)
                {
                    Vector3 ap = GetArmorCornerSlotLocalPos(a);
                    float d = Vector2.Distance(new Vector2(localHit.x, localHit.z), new Vector2(ap.x, ap.z));
                    if (d < bestArmDist)
                    {
                        bestArmDist = d;
                        bestArm = a;
                    }
                }
                if (bestArmDist <= 0.11f)
                {
                    zone = MatHitZone.Armor;
                    slotIndex = bestArm;
                    slotLocalCenter = GetArmorCornerSlotLocalPos(bestArm);
                    return true;
                }
            }

            // 3) Merkez Üretim Çemberi (Dairesel Deri Dikiş Alanı)
            float distToCenterCircle = Vector2.Distance(
                new Vector2(localHit.x, localHit.z),
                new Vector2(CenterCraftLocalOrigin.x, CenterCraftLocalOrigin.z));
            if (distToCenterCircle <= 0.205f)
            {
                int bestCenterIdx = 0;
                float bestCenterDist = float.MaxValue;
                for (int c = 0; c < Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount; c++)
                {
                    Vector3 cp = GetCenterCraftSlotLocalPos(c);
                    float d = Vector2.Distance(new Vector2(localHit.x, localHit.z), new Vector2(cp.x, cp.z));
                    if (!InventoryUi.CenterCraftSlots[c].IsEmpty) d *= 0.72f;
                    if (d < bestCenterDist)
                    {
                        bestCenterDist = d;
                        bestCenterIdx = c;
                    }
                }
                zone = MatHitZone.CenterCraft;
                slotIndex = bestCenterIdx;
                slotLocalCenter = !InventoryUi.CenterCraftSlots[bestCenterIdx].IsEmpty
                    ? GetCenterCraftSlotLocalPos(bestCenterIdx)
                    : CenterCraftLocalOrigin;
                return true;
            }

            // 4) Karesiz Doğal Kumaş Yığınları (Dolu yığınlara öncelik ver, sürükleme sırasında boş noktalara da bırakılabilsin!)
            int bestPile = -1;
            float bestPileScore = float.MaxValue;
            bool draggingAnything = !InventoryUi.CursorHeldSlot.IsEmpty;

            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; i++)
            {
                bool occupied = !InventoryUi.BackpackSlots[i].IsEmpty;
                if (!occupied && !draggingAnything) continue;

                Vector3 pp = GetBackpackMatSlotLocalPos(i);
                float d = Vector2.Distance(new Vector2(localHit.x, localHit.z), new Vector2(pp.x, pp.z));
                float hitRadius = occupied ? 0.135f : 0.145f;
                if (d > hitRadius) continue;

                float score = occupied ? d * 0.78f : d;
                if (score < bestPileScore)
                {
                    bestPileScore = score;
                    bestPile = i;
                }
            }

            if (bestPile >= 0)
            {
                zone = MatHitZone.Backpack;
                slotIndex = bestPile;
                slotLocalCenter = GetBackpackMatSlotLocalPos(bestPile);
                return true;
            }

            return false;
        }

        private void StartOrCompleteCenterLashing(
            float dt,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge)
        {
            if (_centerCraftRequestedFromGui)
            {
                _centerCraftRequestedFromGui = false;
                if (InventoryUi.ActiveCenterCraftEval.IsCraftable && _centerBindingAnimTimer <= 0f)
                {
                    _centerBindingAnimTimer = 0.85f;
                    miningCtrl.LastFeedbackText = $"🧵 İple Bağlanıyor (0.85sn): {InventoryUi.ActiveCenterCraftEval.ThoughtHint}...";
                }
            }

            if (Input.GetKeyDown(KeyCode.R) && InventoryUi.ActiveCenterCraftEval.IsCraftable && _centerBindingAnimTimer <= 0f)
            {
                _centerBindingAnimTimer = 0.85f;
                miningCtrl.LastFeedbackText = $"🧵 İple Bağlanıyor (0.85sn): {InventoryUi.ActiveCenterCraftEval.ThoughtHint}...";
            }

            if (_centerBindingAnimTimer > 0f)
            {
                if (!InventoryUi.ActiveCenterCraftEval.IsCraftable)
                {
                    _centerBindingAnimTimer = 0f;
                    return;
                }

                _centerBindingAnimTimer -= dt;
                if (_centerBindingAnimTimer <= 0f)
                {
                    _centerBindingAnimTimer = 0f;
                    if (InventoryUi.TryCommitCenterCraft(miningCtrl, out VisualInventorySlot crafted))
                    {
                        // Eğer kemerde yeni bir yuvaya yerleştiyse doğrudan seç ki oyuncu anında elinde görebilsin
                        for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
                        {
                            if (InventoryUi.HotbarSlots[h].Kind == crafted.Kind &&
                                InventoryUi.HotbarSlots[h].SubId == crafted.SubId &&
                                InventoryUi.HotbarSlots[h].ShapeDna.EffectiveSeed == crafted.ShapeDna.EffectiveSeed)
                            {
                                InventoryUi.SelectHotbarSlot(h);
                                break;
                            }
                        }
                        ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                        miningCtrl.LastFeedbackText =
                            $"🛠️ FİZİKSEL BAĞLAMA TAMAMLANDI: +1 {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in crafted, combatBridge)}!";
                    }
                }
            }
        }

        private void UpdateBackpackMatClickInteraction(
            float dt,
            Transform playerTransform,
            UnityEngine.Camera? cam,
            Transform? matRoot,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge)
        {
            StartOrCompleteCenterLashing(dt, miningCtrl, combatBridge);

            if (cam == null || matRoot == null) return;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            Plane matPlane = new Plane(matRoot.up, matRoot.position + matRoot.up * 0.04f);
            if (!matPlane.Raycast(ray, out float enter) || enter > 6.5f)
            {
                _hoveredMatSlotIndex = -1;
                _hoveredMatZone = MatHitZone.None;
                InventoryUi.HasHovered3DMatSlot = false;
                HoveredBackpackTooltip = string.Empty;

                if (!InventoryUi.CursorHeldSlot.IsEmpty &&
                    ((_isClickCarryMode && Input.GetMouseButtonDown(0)) || (!_isClickCarryMode && Input.GetMouseButtonUp(0))))
                {
                    DropCursorHeldItemOutsideMat(playerTransform, cam, sharedVoxelMat, miningCtrl, combatBridge);
                }
                return;
            }

            Vector3 worldHit = ray.GetPoint(enter);
            Vector3 local = matRoot.InverseTransformPoint(worldHit);

            if (!InventoryUi.CursorHeldSlot.IsEmpty && _dragged3DItemNode.SlotRoot != null)
            {
                Vector3 clampedLocal = new Vector3(
                    Mathf.Clamp(local.x, -0.82f, 0.84f),
                    0.095f,
                    Mathf.Clamp(local.z, -0.60f, 0.56f));
                _dragged3DItemNode.SlotRoot.localPosition = Vector3.Lerp(
                    _dragged3DItemNode.SlotRoot.localPosition,
                    clampedLocal,
                    Mathf.Clamp01(dt * 24f));
            }

            bool OutsideClothBounds = local.x < -0.74f || local.x > 0.78f || local.z < -0.50f || local.z > 0.50f;
            bool hasSlot = TryHit3DMatSlot(local, out MatHitZone hitZone, out int slotIdx, out Vector3 slotCenterLocal);
            if (!hasSlot)
            {
                _hoveredMatSlotIndex = -1;
                _hoveredMatZone = MatHitZone.None;
                InventoryUi.HasHovered3DMatSlot = false;
                HoveredBackpackTooltip = (!InventoryUi.CursorHeldSlot.IsEmpty && OutsideClothBounds)
                    ? "[Örtü Dışına Bırak] Eşyayı Yere Bırak"
                    : string.Empty;

                if (!InventoryUi.CursorHeldSlot.IsEmpty &&
                    ((_isClickCarryMode && Input.GetMouseButtonDown(0)) || (!_isClickCarryMode && Input.GetMouseButtonUp(0))))
                {
                    if (OutsideClothBounds)
                    {
                        DropCursorHeldItemOutsideMat(playerTransform, cam, sharedVoxelMat, miningCtrl, combatBridge);
                    }
                    else
                    {
                        InventoryUi.ReturnCursorHeldItemToOriginOrInventory(miningCtrl);
                        _isClickCarryMode = false;
                    }
                }
                return;
            }

            _hoveredMatSlotIndex = slotIdx;
            _hoveredMatZone = hitZone;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            // A) Sol Üst 3B Zırh Köşesi Etkileşimi
            if (hitZone == MatHitZone.Armor)
            {
                VisualInventorySlot armSlot = InventoryUi.EquippedArmorSlots[slotIdx];
                string armSlotTitle = Stage1VisualHotbarAndInventoryUi.GetArmorSlotName(slotIdx);
                InventoryUi.HasHovered3DMatSlot = true;
                InventoryUi.Hovered3DMatWorldPos = matRoot.TransformPoint(slotCenterLocal);
                if (!armSlot.IsEmpty)
                {
                    string armName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in armSlot, combatBridge);
                    InventoryUi.Hovered3DMatTitle = $"🛡️ {armSlotTitle}: {armName}";
                    InventoryUi.Hovered3DMatDetail = "[Sol/Sağ Tık] Zırhı Çıkarıp Çanta Örtüsüne Koy";
                }
                else
                {
                    InventoryUi.Hovered3DMatTitle = $"🛡️ {armSlotTitle} (Zırhsız)";
                    InventoryUi.Hovered3DMatDetail = "Çantadaki bir zırha tıklayarak veya buraya sürükleyerek kuşanabilirsiniz.";
                }

                if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) ||
                    (Input.GetMouseButtonUp(0) && !InventoryUi.CursorHeldSlot.IsEmpty && !_isClickCarryMode))
                {
                    InventoryUi.HandleArmorSlotClick(slotIdx, Input.GetMouseButtonDown(1) ? 1 : 0, miningCtrl);
                    _isClickCarryMode = false;
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                }
                return;
            }

            // B) Merkez Üretim Çemberi Etkileşimi (The Forest Tarzı Ortada Birleştirme!)
            if (hitZone == MatHitZone.CenterCraft)
            {
                InventoryUi.RefreshCenterCraftEvaluation();
                InventoryUi.HasHovered3DMatSlot = true;
                InventoryUi.Hovered3DMatWorldPos = matRoot.TransformPoint(CenterCraftLocalOrigin);

                if (InventoryUi.ActiveCenterCraftEval.IsCraftable && !InventoryUi.CenterCraftPreviewSlot.IsEmpty)
                {
                    string previewName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in InventoryUi.CenterCraftPreviewSlot, combatBridge);
                    InventoryUi.Hovered3DMatTitle = $"🛠️ HAZIR: {previewName}";
                    InventoryUi.Hovered3DMatDetail = "[Sol Tık veya R] Lifle Sıkıca Bağla (0.85sn)  |  [Sağ Tık] Parçaları Geri Çek";
                }
                else if (!InventoryUi.CenterCraftSlots[slotIdx].IsEmpty)
                {
                    ref readonly VisualInventorySlot cSlot = ref InventoryUi.CenterCraftSlots[slotIdx];
                    InventoryUi.Hovered3DMatTitle = $"Merkezdeki Parça: {Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in cSlot, combatBridge)} (x{cSlot.Count})";
                    InventoryUi.Hovered3DMatDetail = !string.IsNullOrEmpty(InventoryUi.ActiveCenterCraftEval.ThoughtHint)
                        ? $"{InventoryUi.ActiveCenterCraftEval.ThoughtHint}  |  [Sağ Tık] Yığına Geri Gönder"
                        : "[Sağ Tık] Yığına Geri Gönder";
                }
                else
                {
                    InventoryUi.Hovered3DMatTitle = "🧵 Merkez Birleştirme Çemberi";
                    InventoryUi.Hovered3DMatDetail = "Örtüdeki 3B yığınlara [Sol Tık] basarak parçaları ortaya koyun (Dal + Yontulmuş Taş Başlık + Bitki Lifi).";
                }

                // Sürüklenen bir eşya merkeze bırakıldıysa merkeze ekle
                if (!InventoryUi.CursorHeldSlot.IsEmpty &&
                    ((_isClickCarryMode && Input.GetMouseButtonDown(0)) || (!_isClickCarryMode && Input.GetMouseButtonUp(0))))
                {
                    VisualInventorySlot held = InventoryUi.CursorHeldSlot;
                    InventoryUi.CursorHeldSlot = default;
                    _isClickCarryMode = false;
                    // Önce boş merkez yuvasına yerleştir
                    bool placedInCenter = false;
                    for (int c = 0; c < Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount; c++)
                    {
                        if (!InventoryUi.CenterCraftSlots[c].IsEmpty && InventoryUi.CenterCraftSlots[c].CanStackWith(in held))
                        {
                            InventoryUi.CenterCraftSlots[c].Count += held.Count;
                            placedInCenter = true;
                            break;
                        }
                    }
                    if (!placedInCenter)
                    {
                        for (int c = 0; c < Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount; c++)
                        {
                            if (InventoryUi.CenterCraftSlots[c].IsEmpty)
                            {
                                InventoryUi.CenterCraftSlots[c] = held;
                                placedInCenter = true;
                                break;
                            }
                        }
                    }
                    if (!placedInCenter)
                    {
                        InventoryUi.CursorHeldSlot = held;
                        InventoryUi.ReturnCursorHeldItemToOriginOrInventory(miningCtrl);
                    }
                    InventoryUi.RefreshCenterCraftEvaluation();
                    InventoryUi.PushUiCountsToCrystalStorage(miningCtrl);
                    return;
                }

                // Sağ Tık: Merkezdeki parçayı yığına geri gönder
                if (Input.GetMouseButtonDown(1) && InventoryUi.CursorHeldSlot.IsEmpty && _centerBindingAnimTimer <= 0f)
                {
                    int targetC = !InventoryUi.CenterCraftSlots[slotIdx].IsEmpty ? slotIdx : -1;
                    if (targetC < 0)
                    {
                        for (int c = Stage1VisualHotbarAndInventoryUi.CenterCraftSlotCount - 1; c >= 0; c--)
                        {
                            if (!InventoryUi.CenterCraftSlots[c].IsEmpty) { targetC = c; break; }
                        }
                    }
                    if (targetC >= 0)
                    {
                        int retCount = shift ? InventoryUi.CenterCraftSlots[targetC].Count : 1;
                        InventoryUi.TryReturnCenterItemToPiles(targetC, retCount, miningCtrl);
                    }
                    return;
                }

                // Sol Tık: Tarif hazırsa 0.85sn 3B ip bağlama animasyonunu başlat!
                if (Input.GetMouseButtonDown(0) && InventoryUi.CursorHeldSlot.IsEmpty && _centerBindingAnimTimer <= 0f)
                {
                    if (InventoryUi.ActiveCenterCraftEval.IsCraftable)
                    {
                        _centerBindingAnimTimer = 0.85f;
                        miningCtrl.LastFeedbackText = $"🧵 İple Bağlanıyor (0.85sn): {InventoryUi.ActiveCenterCraftEval.ThoughtHint}...";
                    }
                    else if (!InventoryUi.CenterCraftSlots[slotIdx].IsEmpty)
                    {
                        InventoryUi.TryReturnCenterItemToPiles(slotIdx, 1, miningCtrl);
                    }
                }
                return;
            }

            // C) Doğal 3B Yığınlar (Backpack) ve Ön Deri Kemer Halkaları (Hotbar [1..9])
            bool isHotbar = hitZone == MatHitZone.Hotbar;
            VisualInventorySlot[] srcArr = isHotbar ? InventoryUi.HotbarSlots : InventoryUi.BackpackSlots;

            // Üzerine gelinen yığındayken [1..9] tuşuna basılırsa doğrudan o kemer halkasına tak/değiştir!
            if (InventoryUi.CursorHeldSlot.IsEmpty && !isHotbar && (uint)slotIdx < (uint)srcArr.Length && !srcArr[slotIdx].IsEmpty)
            {
                for (int k = 0; k < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; k++)
                {
                    if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k))
                    {
                        VisualInventorySlot swapTmp = InventoryUi.HotbarSlots[k];
                        InventoryUi.HotbarSlots[k] = srcArr[slotIdx];
                        srcArr[slotIdx] = swapTmp;
                        InventoryUi.SelectHotbarSlot(k);
                        ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                        return;
                    }
                }
            }

            // [Q] (1 Adet) veya [Ctrl+Q] (Tüm Yığın) ile fiziksel olarak dünyaya bırakma (Yerde taş yontmak için çok pratik!)
            if (Input.GetKeyDown(KeyCode.Q) && InventoryUi.CursorHeldSlot.IsEmpty)
            {
                bool dropAllStack = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if ((uint)slotIdx < (uint)srcArr.Length && !srcArr[slotIdx].IsEmpty)
                {
                    int dropCount = dropAllStack ? srcArr[slotIdx].Count : 1;
                    VisualInventorySlot toDrop = srcArr[slotIdx];
                    toDrop.Count = dropCount;
                    srcArr[slotIdx].Count -= dropCount;
                    if (srcArr[slotIdx].Count <= 0) srcArr[slotIdx] = default;
                    SyncDroppedSpecialItemState(in toDrop, srcArr[slotIdx].IsEmpty, miningCtrl);
                    InventoryUi.PushUiCountsToCrystalStorage(miningCtrl);
                    if (isHotbar) ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    SpawnDroppedSlotInWorld(in toDrop, playerTransform, cam, sharedVoxelMat, combatBridge, miningCtrl);
                }
                return;
            }

            VisualInventorySlot hoveredSlot = isHotbar
                ? InventoryUi.HotbarSlots[slotIdx]
                : InventoryUi.BackpackSlots[slotIdx];

            string zoneHeader = isHotbar ? $"[Kemer Halkası {slotIdx + 1}]" : "[Kumaş Örtü Yığını]";

            if (!hoveredSlot.IsEmpty)
            {
                string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in hoveredSlot, combatBridge);
                HoveredBackpackTooltip = $"{zoneHeader} {itemName} (x{hoveredSlot.Count})";
                InventoryUi.HasHovered3DMatSlot = true;
                InventoryUi.Hovered3DMatWorldPos = matRoot.TransformPoint(slotCenterLocal);
                InventoryUi.Hovered3DMatTitle = $"{zoneHeader}  {itemName}  [x{hoveredSlot.Count}]";
                InventoryUi.Hovered3DMatDetail =
                    "[Sol Tık] Ortaya 1 Parça Koy | [Sol Tık+Sürükle] Taşı | [1..9] Kemere Tak | [Q] Yere Bırak";
            }
            else
            {
                InventoryUi.HasHovered3DMatSlot = isHotbar && !InventoryUi.CursorHeldSlot.IsEmpty;
                if (InventoryUi.HasHovered3DMatSlot)
                {
                    InventoryUi.Hovered3DMatWorldPos = matRoot.TransformPoint(slotCenterLocal);
                    InventoryUi.Hovered3DMatTitle = $"[Kemer Halkası {slotIdx + 1}] Boş";
                    InventoryUi.Hovered3DMatDetail = "Sürüklediğiniz eşyayı buraya bırakarak kemere takın.";
                }
            }

            // Sağ Tık: Zırh ise kuşan, yığın ise 1 adedini direkt ortaya at
            if (Input.GetMouseButtonDown(1) && InventoryUi.CursorHeldSlot.IsEmpty && !hoveredSlot.IsEmpty)
            {
                if (Stage1VisualHotbarAndInventoryUi.IsArmorKind(hoveredSlot.Kind))
                {
                    int armIdx = Stage1VisualHotbarAndInventoryUi.GetArmorSlotIndexForItemKind(hoveredSlot.Kind);
                    if (armIdx >= 0)
                    {
                        VisualInventorySlot oldArm = InventoryUi.EquippedArmorSlots[armIdx];
                        InventoryUi.EquippedArmorSlots[armIdx] = hoveredSlot;
                        InventoryUi.EquippedArmorSlots[armIdx].Count = 1;
                        srcArr[slotIdx] = oldArm;
                        ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                        return;
                    }
                }
                InventoryUi.TryMovePileItemToCenter(isHotbar, slotIdx, 1, miningCtrl);
                if (isHotbar) ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                return;
            }

            // Sol Tık Basma: Sürükleme başlat (Eğer sürüklemeden hızlı bırakılırsa The Forest gibi ortaya 1 parça koyar!)
            if (Input.GetMouseButtonDown(0))
            {
                if (!InventoryUi.CursorHeldSlot.IsEmpty)
                {
                    InventoryUi.Complete3DMatSlotDrop(
                        isHotbar,
                        slotIdx,
                        miningCtrl,
                        () => ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge));
                    _isClickCarryMode = false;
                    return;
                }

                if (!hoveredSlot.IsEmpty)
                {
                    if (InventoryUi.Begin3DMatSlotDrag(isHotbar, slotIdx, miningCtrl))
                    {
                        _dragStartMousePos = Input.mousePosition;
                        _dragStartTime = Time.unscaledTime;
                        _isClickCarryMode = false;
                        if (_dragged3DItemNode.SlotRoot != null)
                        {
                            _dragged3DItemNode.SlotRoot.localPosition = slotCenterLocal + new Vector3(0f, 0.085f, 0f);
                        }
                    }
                }
                else if (isHotbar)
                {
                    InventoryUi.SelectHotbarSlot(slotIdx);
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                }
            }

            // Sol Tık Bırakma: Hızlı tek tık ise ortaya parça gönder (veya kemerdeki aletse kuşan); sürüklendiyse hedefe bırak!
            if (Input.GetMouseButtonUp(0) && !InventoryUi.CursorHeldSlot.IsEmpty && !_isClickCarryMode)
            {
                bool sameSlotAsOrigin = (isHotbar == InventoryUi.DragOriginIsHotbar) && (slotIdx == InventoryUi.DragOriginSlotIndex);
                bool wasQuickClick = (Time.unscaledTime - _dragStartTime) < 0.26f &&
                                     Vector2.Distance(Input.mousePosition, _dragStartMousePos) < 14f;

                if (sameSlotAsOrigin && wasQuickClick)
                {
                    // Önce yuvaya geri koy
                    InventoryUi.Complete3DMatSlotDrop(
                        targetIsHotbar: isHotbar,
                        targetSlotIndex: slotIdx,
                        miningCtrl,
                        () => ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge));

                    VisualInventorySlot restored = srcArr[slotIdx];
                    if (Stage1VisualHotbarAndInventoryUi.IsArmorKind(restored.Kind))
                    {
                        int armIdx = Stage1VisualHotbarAndInventoryUi.GetArmorSlotIndexForItemKind(restored.Kind);
                        if (armIdx >= 0)
                        {
                            VisualInventorySlot oldArm = InventoryUi.EquippedArmorSlots[armIdx];
                            InventoryUi.EquippedArmorSlots[armIdx] = restored;
                            InventoryUi.EquippedArmorSlots[armIdx].Count = 1;
                            srcArr[slotIdx] = oldArm;
                        }
                    }
                    else if (isHotbar && !shift &&
                             (restored.Kind == InventoryItemKind.ToolPickaxe ||
                              restored.Kind == InventoryItemKind.ToolAxe ||
                              Stage1VisualHotbarAndInventoryUi.IsSwordKind(restored.Kind) ||
                              restored.Kind == InventoryItemKind.ToolStoneHammer ||
                              restored.Kind == InventoryItemKind.FlintStone))
                    {
                        InventoryUi.SelectHotbarSlot(slotIdx);
                        ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    }
                    else
                    {
                        int moveCount = shift ? Mathf.Min(restored.Count, 3) : 1;
                        InventoryUi.TryMovePileItemToCenter(isHotbar, slotIdx, moveCount, miningCtrl);
                        if (isHotbar) ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    }
                    return;
                }

                InventoryUi.Complete3DMatSlotDrop(
                    isHotbar,
                    slotIdx,
                    miningCtrl,
                    () => ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge));
            }
        }

        private void HandleHolsterSlotHotkeys(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null,
            Transform? swordPivot = null,
            WorldLooseBuildSystem? looseBuildSystem = null)
        {
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))
            {
                return;
            }

            if (!CanSwitchHotbarNow)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha2) ||
                    Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Alpha4) ||
                    Input.GetKeyDown(KeyCode.Alpha5) || Input.GetKeyDown(KeyCode.Alpha6) ||
                    Input.GetKeyDown(KeyCode.Alpha7) || Input.GetKeyDown(KeyCode.Alpha8) ||
                    Input.GetKeyDown(KeyCode.Alpha9))
                {
                    miningCtrl.LastFeedbackText = IsCarryingLongPlanks
                        ? "OMUZDA UZUN KALAS VAR: Silah veya alet kusamazsiniz! [G] veya [Q] ile yere birakin."
                        : (IsCarryingRoundLog
                            ? "OMUZDA AGIR KUTUK VAR: Silah veya alet kusamazsiniz! [G] veya [Q] ile yere birakin."
                            : $"İKİ EL DOLU ({CarryCore.PhysicalCarry.Kind}): Hotbar [1..9] kilitli! Önce [G] ile yere bırakın.");
                    return;
                }
            }

            if (Input.GetKeyDown(KeyCode.Alpha0) || Input.GetKeyDown(KeyCode.H))
            {
                looseBuildSystem?.CancelActiveBuildPlacement(this, miningCtrl, emptyHotbarSelectionIfHammer: false);
                float sheatheSec = HolsterMachine.RequestSheatheToEmptyHands();
                ActiveHolsterSlot = 0;
                InventoryUi.SelectHotbarSlot(-1);
                miningCtrl.IsCrystalActive = false;
                miningCtrl.LastFeedbackText = $"El Bosaltildi -> [0: Bos El] (Kilifa koyma: {sheatheSec:F2}s). [1..9 / Tekerlek] ile kilif secin.";
                return;
            }

            int pressedSlotIdx = -1;
            if (Input.GetKeyDown(KeyCode.Alpha1)) pressedSlotIdx = 0;
            else if (Input.GetKeyDown(KeyCode.Alpha2)) pressedSlotIdx = 1;
            else if (Input.GetKeyDown(KeyCode.Alpha3)) pressedSlotIdx = 2;
            else if (Input.GetKeyDown(KeyCode.Alpha4)) pressedSlotIdx = 3;
            else if (Input.GetKeyDown(KeyCode.Alpha5)) pressedSlotIdx = 4;
            else if (Input.GetKeyDown(KeyCode.Alpha6)) pressedSlotIdx = 5;
            else if (Input.GetKeyDown(KeyCode.Alpha7)) pressedSlotIdx = 6;
            else if (Input.GetKeyDown(KeyCode.Alpha8)) pressedSlotIdx = 7;
            else if (Input.GetKeyDown(KeyCode.Alpha9)) pressedSlotIdx = 8;

            if (pressedSlotIdx < 0) return;
            _ = swordPivot;

            // [1] tusu (ve diger tum 1..9 slot tuslari) artik asla kilic arketipi dondurmez (!IsSlotKeyCycling);
            // dogrudan ilgili kemer yuvasini secer, zaten eldeyse silahi/aleti kilifina geri koyup Bos El'e (Slot 0) gecer!
            if (InventoryUi.SelectedHotbarIndex == pressedSlotIdx && ActiveHolsterSlot != 0)
            {
                looseBuildSystem?.CancelActiveBuildPlacement(this, miningCtrl, emptyHotbarSelectionIfHammer: false);
                float sheatheSec = HolsterMachine.RequestSheatheToEmptyHands();
                ActiveHolsterSlot = 0;
                InventoryUi.SelectHotbarSlot(-1);
                miningCtrl.IsCrystalActive = false;
                miningCtrl.LastFeedbackText = $"Kilif [{pressedSlotIdx + 1}] geri konuldu ({sheatheSec:F2}s) -> [0: Bos El]";
                return;
            }

            InventoryUi.SelectHotbarSlot(pressedSlotIdx);
            ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
        }

        /// <summary>
        /// Yalnizca oyuncunun kemer [1..9] yuvalarinda gercekten bir Kilic varsa onu eline ceker.
        /// Envanterde kilic yoksa ASLA yoktan kilic uretmez ve false doner ([G] tusu icin).
        /// </summary>
        public bool TryDrawOwnedSwordFromHotbar(Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (!CanUseToolsOrWeaponsNow) return false;
            if (!InventoryUi.TrySelectExistingSwordSlot()) return false;

            if (HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistLeft_Slot1).InstanceGuid == 0UL)
            {
                HolsterMachine.AssignHolsterSlot(
                    HolsterSlotIndex.WaistLeft_Slot1,
                    new UniqueEquipmentInstance { InstanceGuid = 1001UL, ArchetypeItemId = 101, MassKg = 1.85f, SharpnessOrHardness01 = 1.0f });
            }
            HolsterMachine.RequestDrawSlot(HolsterSlotIndex.WaistLeft_Slot1);
            ActiveHolsterSlot = 1;
            miningCtrl.IsCrystalActive = false;
            return true;
        }

        public void ForceDrawSwordSlot1(Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (!CanUseToolsOrWeaponsNow) return;
            if (HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistLeft_Slot1).InstanceGuid == 0UL)
            {
                HolsterMachine.AssignHolsterSlot(
                    HolsterSlotIndex.WaistLeft_Slot1,
                    new UniqueEquipmentInstance { InstanceGuid = 1001UL, ArchetypeItemId = 101, MassKg = 1.85f, SharpnessOrHardness01 = 1.0f });
            }
            HolsterMachine.RequestDrawSlot(HolsterSlotIndex.WaistLeft_Slot1);
            InventoryUi.SelectSwordSlotOrFirst();
            ActiveHolsterSlot = 1;
            miningCtrl.IsCrystalActive = false;
        }

        private void HandleQuickDropAndInteractHotkeys(
            Transform playerTransform, GameObject? playerBodyRoot, UnityEngine.Camera? playerCamera,
            Transform? chestLidTransform, Transform? anvilTransform, GameObject? swordVisual,
            GameObject? pickaxeVisual, GameObject? axeVisual, Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Stage1StructuralCollapseBridge? collapseBridge = null,
            WorldLooseBuildSystem? looseBuildSystem = null,
            bool externalConsumedKeyQ = false,
            bool suppressShoulderTimberPickup = false)
        {
            // Omuzda kutuk tasirken [E] tusu kapilari acmak icin serbest birakildi; kutugu yere birakmak yalnizca [Q] veya atanmis QuickDrop tusu iledir!
            bool dropLogPressed = (!externalConsumedKeyQ && Input.GetKeyDown(KeyCode.Q)) ||
                                  Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyQuickDrop);
            if (IsCarryingShoulderLog && dropLogPressed)
            {
                if (IsCarryingLongPlanks)
                {
                    Vector3 fwdXZ = new Vector3(playerTransform.forward.x, 0f, playerTransform.forward.z);
                    if (fwdXZ.sqrMagnitude < 0.01f) fwdXZ = Vector3.forward;
                    fwdXZ.Normalize();
                    Vector3 dropBase = playerTransform.position + fwdXZ * 1.25f + new Vector3(0f, 0.35f, 0f);
                    for (int pi = 0; pi < ShoulderPlankCount; pi++)
                    {
                        collapseBridge?.SpawnExactLengthFallenPlank(
                            dropBase + Vector3.up * (pi * 0.09f), fwdXZ, ShoulderLogMaterialId, ShoulderPlankLengths[pi], sharedVoxelMat);
                    }
                    int droppedCnt = ShoulderPlankCount;
                    ClearCarriedShoulderLog();
                    miningCtrl.LastFeedbackText = $"🪵 OMUZDAKİ {droppedCnt}× UZUN KALAS YERE BIRAKILDI ([Q]/[X])!";
                }
                else
                {
                    collapseBridge?.SpawnDroppedTimberLogFromShoulder(playerTransform.position, playerTransform.forward, ShoulderLogMaterialId, sharedVoxelMat, ShoulderLogExactLengthM, ShoulderLogTenonEndMask);
                    ClearCarriedShoulderLog();
                    miningCtrl.LastFeedbackText = "🪵 OMUZDAKİ KÜTÜK YERE BIRAKILDI ([Q]/[X]): Aletler serbest!";
                }
                return;
            }

            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            _ = looseBuildSystem;

            // 5N1K Hata #6: Fiziksel kucak tasima aktifken [Q] (1 adet yavas) ve [X] (tumunu yavas) birakma
            // hotbar drop / Halbschwert / el arabasi tuslarini bastirir ve nemi korur!
            if (CarryCore.PhysicalCarry.IsCarrying && !IsCarryingShoulderLog)
            {
                bool qControlled = !externalConsumedKeyQ && !BackpackSystem.IsBackpackOpen && Input.GetKeyDown(KeyCode.Q);
                bool xControlled = !BackpackSystem.IsBackpackOpen && !altHeld && Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyQuickDrop);
                if (qControlled)
                {
                    if (TryDropSinglePhysicalCarryUnitControlled(playerTransform, sharedVoxelMat, miningCtrl, out string fbQ) && !string.IsNullOrEmpty(fbQ))
                    {
                        miningCtrl.LastFeedbackText = fbQ;
                    }
                    return;
                }
                if (xControlled)
                {
                    int droppedAll = DropCentralizedPhysicalCarryToWorld(
                        playerTransform, sharedVoxelMat, miningCtrl,
                        hardDropDeformsWetBricks: false, snapToGroundSlopeRule: true);
                    miningCtrl.LastFeedbackText = droppedAll > 0
                        ? $"Kucaktaki {droppedAll} yuk yavasca yere kondu (nem korundu)."
                        : string.Empty;
                    return;
                }
            }

            bool combatConsumingQ = combatBridge != null && combatBridge.IsCombatConsumingScrollOrQ;
            bool qDropPressed = !externalConsumedKeyQ && !BackpackSystem.IsBackpackOpen && !combatConsumingQ && Input.GetKeyDown(KeyCode.Q);

            // PT-04: Elde Kilic varken yalin [X] tusu Yari-Kilic (Halbschwert) tutusunu acar/kapatir; kilici yere atmaz!
            VisualInventorySlot activeSlotForX = InventoryUi.GetActiveHotbarSlot();
            bool isHoldingSwordNow = ActiveHolsterSlot == 1 ||
                                     (!activeSlotForX.IsEmpty && Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(activeSlotForX.Kind, out _));
            ResolvedGameplayKeyAction xAction = Stage1InputConflictPolicy.ResolveKeyX(new GameplayInputContextSnapshot
            {
                ShiftHeld = shiftHeld,
                CtrlHeld = ctrlHeld,
                AltHeld = altHeld,
                IsHoldingSword = isHoldingSwordNow,
                IsBackpackOpen = BackpackSystem.IsBackpackOpen
            });
            bool xQuickDropAllowed = xAction == ResolvedGameplayKeyAction.DropFullHotbarStack &&
                                     Stage1GameSettings.KeyQuickDrop == KeyCode.X &&
                                     Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyQuickDrop);
            bool customNonXQuickDrop = Stage1GameSettings.KeyQuickDrop != KeyCode.X && Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyQuickDrop);
            bool shiftGQuickDrop = Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyMartialStance) &&
                                   shiftHeld && !ctrlHeld && !altHeld;
            bool quickDropPressed = !BackpackSystem.IsBackpackOpen && !altHeld &&
                                    (xQuickDropAllowed || customNonXQuickDrop || shiftGQuickDrop);
            if (qDropPressed || quickDropPressed)
            {
                int selIdx = InventoryUi.SelectedHotbarIndex;
                if (selIdx >= 0 && selIdx < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount &&
                    !InventoryUi.HotbarSlots[selIdx].IsEmpty)
                {
                    bool dropAll = quickDropPressed || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                    int dropCount = dropAll ? InventoryUi.HotbarSlots[selIdx].Count : 1;
                    VisualInventorySlot toDrop = InventoryUi.HotbarSlots[selIdx];
                    toDrop.Count = dropCount;
                    InventoryUi.HotbarSlots[selIdx].Count -= dropCount;
                    bool slotEmptied = InventoryUi.HotbarSlots[selIdx].Count <= 0;
                    if (slotEmptied) InventoryUi.HotbarSlots[selIdx] = default;

                    SyncDroppedSpecialItemState(in toDrop, slotEmptied, miningCtrl);
                    InventoryUi.PushUiCountsToCrystalStorage(miningCtrl);
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    SpawnDroppedSlotInWorld(in toDrop, playerTransform, playerCamera, sharedVoxelMat, combatBridge, miningCtrl);
                    return;
                }
                else if (qDropPressed)
                {
                    miningCtrl.LastFeedbackText = "Yere atmak icin [1..9] ile dolu bir yuva secin ([Q] 1 Adet | [Ctrl+Q] Tum Yigin).";
                    return;
                }
            }

            if (!Input.GetKeyDown(Stage1GameSettings.KeyInteract) && !Input.GetKeyDown(KeyCode.E)) return;

            // [E] ONCELIK 0: Yerdeki Uzun Kalaslari (omuzda 1..3 deste) veya Kesilmis Kutugu (<= 4.25m) Omuzlama!
            if (!IsCarryingRoundLog && !CarryCore.PhysicalCarry.IsTwoHandsLocked && !suppressShoulderTimberPickup)
            {
                Vector3 rayOrigin = playerCamera != null ? playerCamera.transform.position : playerTransform.position + Vector3.up * 1.5f;
                Vector3 rayDir = playerCamera != null ? playerCamera.transform.forward : playerTransform.forward;
                if (collapseBridge != null &&
                    ShoulderPlankCount < MaxShoulderPlankCount &&
                    collapseBridge.TryPickupFallenLongPlank(rayOrigin, rayDir, 2.85f, out byte plankMat, out float plankLen))
                {
                    TryPushShoulderPlank(plankLen, plankMat, playerBodyRoot, sharedVoxelMat);
                    miningCtrl.LastFeedbackText = $"🪵 UZUN KALAS OMUZLANDI ({ShoulderPlankCount}/{MaxShoulderPlankCount} | {plankLen:F2}m): Çatı/döşemeye [Sol Tık] tek tek döşe veya [Q/X] bırak!";
                    return;
                }
                if (!IsCarryingShoulderLog && collapseBridge != null &&
                    collapseBridge.TryPickupBuckedTimberLogExactWithTenon(rayOrigin, rayDir, 2.85f, out byte logMat, out float pickedExactLen, out float pickedDiam, out byte pickedTenon))
                {
                    IsCarryingShoulderLog = true;
                    ShoulderLogMaterialId = logMat;
                    ShoulderLogExactLengthM = pickedExactLen;
                    ShoulderLogDiameterM = pickedDiam;
                    ShoulderLogTenonEndMask = pickedTenon;
                    HolsterMachine.RequestSheatheToEmptyHands();
                    ActiveHolsterSlot = 0;
                    InventoryUi.SelectHotbarSlot(-1);
                    EnsureShoulderTimberLogProxyInitialized(playerBodyRoot, sharedVoxelMat, logMat);
                    miningCtrl.LastFeedbackText = $"🪵 KÜTÜK OMUZLANDI ({pickedExactLen:F2}m): [V] Dik/Yatay | [Sol Tık] Oluklara/Kirişe Yerleştir | [Q/X] Yere Bırak!";
                    return;
                }
            }

            // [E] ONCELIK 0.5: Oyuncunun dogrudan baktigi yerdeki dogal/dusmus 3B esyayi ANINDA (0.0s gecikmesiz) ele/cantaya alma
            if (miningCtrl.TryPickupAimedDroppedWorldItemInstant(playerCamera, playerTransform.position, this, combatBridge))
            {
                return;
            }

            // [E] ONCELIK 1: Yerdeki fiziksel 3B esyayi ([Q] ile birakilan silah/alet/blok/esya) geri alma (<= 2.95m)
            int nearestIdx = -1;
            float bestDist = 3.2f;
            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                if (_droppedWorldItems[i].VisualObject == null)
                {
                    _droppedWorldItems.RemoveAt(i);
                    continue;
                }
                float d = Vector3.Distance(playerTransform.position, _droppedWorldItems[i].VisualObject.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    nearestIdx = i;
                }
            }

            if (nearestIdx >= 0)
            {
                DroppedWorldItemRecord rec = _droppedWorldItems[nearestIdx];
                VisualInventorySlot pickedSlot = rec.SlotData;
                if (pickedSlot.IsEmpty)
                {
                    pickedSlot = new VisualInventorySlot
                    {
                        Kind = rec.OriginalSlotIndex == 2 ? InventoryItemKind.ToolPickaxe : (rec.OriginalSlotIndex == 3 ? InventoryItemKind.ToolAxe : InventoryItemKind.WeaponSword),
                        Count = 1,
                        Durability01 = 1.0f
                    };
                }

                if (!InventoryUi.TryInsertPickedUpSlot(in pickedSlot, miningCtrl, out bool placedInHotbar, out int placedIdx))
                {
                    miningCtrl.LastFeedbackText = !string.IsNullOrEmpty(InventoryUi.LastCarryRejectReason)
                        ? InventoryUi.LastCarryRejectReason
                        : "CANTA DOLU! Yerdeki esyayi almak icin once [I] cantada veya [Q] ile yer acin.";
                    return;
                }

                _droppedWorldItems.RemoveAt(nearestIdx);
                if (rec.VisualObject != null) UnityEngine.Object.Destroy(rec.VisualObject);

                RestorePickedUpSpecialItemState(in pickedSlot, rec.Equipment);
                if (placedInHotbar && (InventoryUi.SelectedHotbarIndex < 0 || InventoryUi.SelectedHotbarIndex == placedIdx))
                {
                    InventoryUi.SelectHotbarSlot(placedIdx);
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                }

                miningCtrl.LastFeedbackText = $"Yerden Alindi [E]: {rec.DisplayName} x{pickedSlot.Count} (Kalan Yerdeki Esya: {_droppedWorldItems.Count})";
                return;
            }

            // [E] ONCELIK 2: Ors Bakim, Katalizorlu Madde Kristali Rezonans Evrimi (T1..T5) ve Kulce ile Alet Dovme (<= 3.8m)
            bool nearAnvil = anvilTransform != null && Vector3.Distance(playerTransform.position, anvilTransform.position) <= 3.8f;
            if (nearAnvil)
            {
                miningCtrl.CurrentToolDurability = miningCtrl.MaxToolDurability;
                InventoryUi.UpdateSelectedToolDurability(1.0f);
                if (miningCtrl.LooseRubbleShardCount >= 4 && miningCtrl.CrystalStorage.MaxTotalBlocksCapacity > 0)
                {
                    miningCtrl.LooseRubbleShardCount -= 4;
                    miningCtrl.CrystalStorage.TryDepositMassQ24_8(MaterialIdCatalog.Stone, CrystalMassStorageData.OneBlockQ24_8);
                    InventoryUi.SyncWithCrystalStorage(miningCtrl);
                    miningCtrl.LastFeedbackText = $"ORS GERI DONUSUMU (4:1 Kutle Korunumu): 4x Tas Moloz -> +1 Ham Tas! (Kalan Moloz: {miningCtrl.LooseRubbleShardCount})";
                    return;
                }

                if (IsCreativeMode && miningCtrl.CurrentCrystalTier < 5)
                {
                    miningCtrl.AwakenOrUpgradeCrystalToTier(miningCtrl.CurrentCrystalTier + 1);
                    miningCtrl.LastFeedbackText =
                        $"★ [YARATICI ÖRS EVRİMİ]: Madde Kristali Kademe T{miningCtrl.CurrentCrystalTier} ({miningCtrl.CrystalStorage.MaxTotalBlocksCapacity} Blok) seviyesine yükseltildi!";
                    return;
                }

                // Secili Alet Yukseltme (Ilkel T1 Aleti 2x Bakir/Demir Kulce ile T2 Metale Dovme veya T2 -> T3/T4)
                if (TryUpgradeSelectedToolAtAnvil(miningCtrl, combatBridge, out string toolUpgradeMsg))
                {
                    miningCtrl.LastFeedbackText = toolUpgradeMsg;
                    return;
                }

                string crystalHint = miningCtrl.CurrentCrystalTier <= 0
                    ? "Madde Kristali Uykuda (Elinize Doğal Kuvars alıp [C] ile 3 Kuvars yedirerek uyandırın!)"
                    : "Madde Kristali T2..T5 yükseltmeleri yalnızca Canlı ve Boss Rezonans Kristalleri ile yapılır.";
                miningCtrl.LastFeedbackText =
                    $"🔨 ÖRS BAKIMI: Alet Dayanıklılığı %100 Onarıldı! | {crystalHint}";
                return;
            }

            miningCtrl.LastFeedbackText =
                "Etkileşim [E]: Yerdeki bir eşyaya doğrudan bakıp [E]'ye basın (<=2.85m) veya Çömelip [Ctrl+E Basılı Tut] ile avuçla toprak/kum/kil kazın.";
        }

        private bool TryUpgradeSelectedToolAtAnvil(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            out string msg)
        {
            msg = string.Empty;
            int sel = InventoryUi.SelectedHotbarIndex;
            if ((uint)sel >= Stage1VisualHotbarAndInventoryUi.HotbarSlotCount) return false;

            ref VisualInventorySlot slot = ref InventoryUi.HotbarSlots[sel];
            if (slot.IsEmpty) return false;

            // Ors yaninda elde Dovme Demir Lama (WroughtIronBar) tutarken [E] ile ozel kilic arketipleri dovme!
            if (slot.Kind == InventoryItemKind.WroughtIronBar)
            {
                int wroughtTotal = InventoryUi.CountItemInInventory(InventoryItemKind.WroughtIronBar, 0, ignoreSubId: true);
                int charcoalTotal = InventoryUi.CountItemInInventory(InventoryItemKind.CharcoalChunk, 0, ignoreSubId: true);
                InventoryItemKind forgedSwordKind = InventoryItemKind.Empty;
                int consumeBars = 0;
                int consumeCharcoal = 0;
                string swordDesc = string.Empty;

                if (wroughtTotal >= 5)
                {
                    forgedSwordKind = InventoryItemKind.WeaponGreatsword;
                    consumeBars = 5;
                    swordDesc = "Ağır Çift El Kılıcı (Zweihänder — 5.60 kg)";
                }
                else if (wroughtTotal >= 3 && charcoalTotal >= 1)
                {
                    forgedSwordKind = InventoryItemKind.WeaponKatana;
                    consumeBars = 3;
                    consumeCharcoal = 1;
                    swordDesc = "Katana (Katlanmış Çelik Samuray Kılıcı — 1.35 kg)";
                }
                else if (wroughtTotal >= 2)
                {
                    forgedSwordKind = InventoryItemKind.WeaponRapier;
                    consumeBars = 2;
                    swordDesc = "İnce Eskrim Kılıcı (Rapier — 0.95 kg)";
                }

                if (forgedSwordKind != InventoryItemKind.Empty)
                {
                    InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.WroughtIronBar, 0, consumeBars, miningCtrl, ignoreSubId: true);
                    if (consumeCharcoal > 0)
                    {
                        InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.CharcoalChunk, 0, consumeCharcoal, miningCtrl, ignoreSubId: true);
                    }

                    var forgedSlot = new VisualInventorySlot
                    {
                        Kind = forgedSwordKind,
                        SubId = 0,
                        Count = 1,
                        Durability01 = 1.0f,
                        ShapeDna = PhysicalItemShapeDna.CreateNatural(((uint)forgedSwordKind * 2654435761u) ^ 0x51A7u, 100)
                    };

                    if (InventoryUi.HotbarSlots[sel].IsEmpty)
                    {
                        InventoryUi.HotbarSlots[sel] = forgedSlot;
                    }
                    else
                    {
                        InventoryUi.TryInsertPickedUpSlot(in forgedSlot, miningCtrl, out _, out _);
                    }

                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    msg = $"🔨 ÖRSTE USTA KILIÇ DÖVÜLDÜ: {consumeBars}x Dövme Demir{(consumeCharcoal > 0 ? " + 1x Odun Kömürü" : string.Empty)} -> +1 {swordDesc}!";
                    return true;
                }
                return false;
            }

            if (slot.Kind != InventoryItemKind.ToolPickaxe &&
                slot.Kind != InventoryItemKind.ToolAxe &&
                !Stage1VisualHotbarAndInventoryUi.IsSwordKind(slot.Kind))
            {
                return false;
            }

            // Ilkel T1 Aleti (SubId=1) -> 2x Demir veya 2x Bakir Kulce ile T2 Metal Alete (SubId=0) dov
            if (slot.SubId == 1)
            {
                byte ingotSub = 0;
                if (InventoryUi.CountItemInInventory(InventoryItemKind.MetalIngot, 2) >= 2) ingotSub = 2;
                else if (InventoryUi.CountItemInInventory(InventoryItemKind.MetalIngot, 1) >= 2) ingotSub = 1;
                if (ingotSub == 0) return false;

                InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, ingotSub, 2, miningCtrl);
                if (ingotSub == 1) CopperIngotCount = Mathf.Max(0, CopperIngotCount - 2);
                else IronIngotCount = Mathf.Max(0, IronIngotCount - 2);

                slot.SubId = 0;
                slot.Durability01 = 1.0f;
                ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                msg = $"🔨 METAL DÖVME TAMAMLANDI: İlkel alet 2x {(ingotSub == 1 ? "Bakır" : "Demir")} Külçe ile T2 Metal Alete yükseltildi!";
                return true;
            }

            // T2 Kazmayi (SubId=0) -> 3x Demir Kulce ile T3 Celik Kazmaya (SubId=3) veya T3 -> 3x Mithril Kulce ile T4 Mithril Kazmaya (SubId=4) yukselt
            if (slot.Kind == InventoryItemKind.ToolPickaxe)
            {
                if (slot.SubId == 0 && InventoryUi.CountItemInInventory(InventoryItemKind.MetalIngot, 2) >= 3)
                {
                    InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, 2, 3, miningCtrl);
                    IronIngotCount = Mathf.Max(0, IronIngotCount - 3);
                    slot.SubId = 3;
                    slot.Durability01 = 1.0f;
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    msg = "🔨 ÇELİK KAZMA DÖVÜLDÜ: 3x Demir Külçe tüketildi -> Kademe T3 Kazma (Ametist, Yakut, Mithril kazılabilir)!";
                    return true;
                }
                if ((slot.SubId == 0 || slot.SubId == 3) && InventoryUi.CountItemInInventory(InventoryItemKind.MetalIngot, 3) >= 3)
                {
                    InventoryUi.TryConsumeItemFromInventory(InventoryItemKind.MetalIngot, 3, 3, miningCtrl);
                    MithrilIngotCount = Mathf.Max(0, MithrilIngotCount - 3);
                    slot.SubId = 4;
                    slot.Durability01 = 1.0f;
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    msg = "🔨 MİTHRİL KAZMA DÖVÜLDÜ: 3x Mithril Külçe tüketildi -> Kademe T4 Kazma (Obsidyen, Astral ve Kızıl Elmas kazılabilir)!";
                    return true;
                }
            }

            return false;
        }

        private void StepPendingBackpackChannel(
            float dt, Transform playerTransform, Transform? matRoot,
            GameObject? swordVisual, GameObject? pickaxeVisual, GameObject? axeVisual, Material? sharedVoxelMat,
            ref CharacterMovementState movementState, ref float cameraPitch, ref float pitchBeforeBackpack,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (_backpackTransferRemainingSec <= 0f || _pendingBackpackSlotTarget == 0) return;

            _backpackTransferRemainingSec = Mathf.Max(0f, _backpackTransferRemainingSec - dt);
            miningCtrl.LastFeedbackText = $"3B Canta Kanal Transferi: {_backpackTransferRemainingSec:0.1}s kaldi (Hasar alinirsa iptal olur)...";
            if (_backpackTransferRemainingSec > 0f) return;

            int targetSlot = _pendingBackpackSlotTarget;
            _pendingBackpackSlotTarget = 0;

            if (targetSlot == 2)
            {
                ActiveHolsterSlot = 2;
                InventoryUi.SelectHotbarSlot(1);
                HolsterMachine.RequestDrawSlot(HolsterSlotIndex.WaistRight_Slot2);
                miningCtrl.IsCrystalActive = false;
                miningCtrl.LastFeedbackText = "Cantadan [2] Demir Kazma kusandi (1.5sn Kanal Tamamlandi)! SOL TIK ile cevher/kaya kirin.";
            }
            else if (targetSlot == 3)
            {
                ActiveHolsterSlot = 3;
                InventoryUi.SelectHotbarSlot(2);
                HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackLeft_Slot3);
                miningCtrl.IsCrystalActive = false;
                miningCtrl.LastFeedbackText = "Cantadan [3] Demir Balta kusandi (1.5sn Kanal Tamamlandi)! SOL TIK ile odun/ahsap kirin.";
            }
            else if (targetSlot == 4)
            {
                miningCtrl.SelectMaterial(_pendingBackpackMaterialId);
                miningCtrl.IsCrystalActive = false;
                ActiveHolsterSlot = 4;
                HolsterMachine.RequestDrawSlot(HolsterSlotIndex.BackRight_Slot4);
                string matName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(_pendingBackpackMaterialId);
                miningCtrl.LastFeedbackText = $"Cantadan [{matName}] secildi (3.0sn Kristal Transfer Kanali Tamamlandi | Stok: {miningCtrl.CrystalStorage.GetCount(_pendingBackpackMaterialId)})!";
            }
            ToggleBackpackMat(
                playerTransform, matRoot, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat,
                ref movementState, ref cameraPitch, ref pitchBeforeBackpack, miningCtrl);
        }

        private void SyncHandAndBodyHolsterVisuals(
            GameObject? playerBodyRoot, UnityEngine.Camera? playerCamera,
            GameObject? swordVisual, GameObject? pickaxeVisual, GameObject? axeVisual,
            Material? sharedVoxelMat, byte selectedMat, bool crystalActive)
        {
            if (playerCamera != null) _lastShoulderCamera = playerCamera;
            if (playerBodyRoot != null) _lastShoulderBodyRoot = playerBodyRoot;
            bool carryingAnyShoulder = CarryCore.IsCarryingAnyShoulderCargo;
            bool carryingPhysicalTwoHand = CarryCore.PhysicalCarry.IsCarrying && !IsCarryingShoulderLog && !IsCarryingBrickHod;
            if (carryingPhysicalTwoHand)
            {
                ushort pItemId = 0;
                ushort pCount = 1;
                ushort pSubId = 0;
                float pMoisture = 0f;
                int pTotalUnits = CarryCore.PhysicalCarry.TotalUnitCount;
                if (CarryCore.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se))
                {
                    pItemId = se.ItemKindId;
                    pCount = se.Count;
                    pSubId = se.SubId;
                    pMoisture = se.Moisture01;
                }
                byte pMoisturePct = (byte)Mathf.Clamp(Mathf.RoundToInt(pMoisture * 100f), 0, 100);
                bool isFirstPersonClose = playerCamera != null &&
                    (playerBodyRoot == null ||
                     Vector3.Distance(playerCamera.transform.position, playerBodyRoot.transform.position + Vector3.up * 1.45f) < 0.85f);
                bool preferCameraParent = isFirstPersonClose && playerCamera != null;

                if (_shoulderTimberLogProxyGo == null ||
                    CarryCore.PhysicalCarry.Kind != _lastBuiltPhysicalCarryKind ||
                    pItemId != _lastBuiltPhysicalCarryItemId ||
                    pCount != _lastBuiltPhysicalCarryCount ||
                    pSubId != _lastBuiltPhysicalCarrySubId ||
                    pTotalUnits != _lastBuiltPhysicalCarryTotalUnits ||
                    pMoisturePct != _lastBuiltPhysicalCarryMoisturePct ||
                    preferCameraParent != _lastBuiltAttachedToCamera)
                {
                    byte carryMat = ResolvePhysicalCarryVisualMaterial(CarryCore.PhysicalCarry.Kind, pItemId, pSubId, pMoisture);
                    GameObject? rootRef = preferCameraParent
                        ? playerCamera!.gameObject
                        : (playerBodyRoot ?? _lastShoulderBodyRoot ?? (playerCamera != null ? playerCamera.gameObject : null));
                    EnsureShoulderTimberLogProxyInitialized(rootRef, sharedVoxelMat ?? _lastShoulderMat, carryMat);
                }
            }
            else if (!carryingAnyShoulder)
            {
                _lastBuiltPhysicalCarryKind = CarryKind.None;
                _lastBuiltPhysicalCarryItemId = 0;
                _lastBuiltPhysicalCarryCount = 0;
                _lastBuiltPhysicalCarrySubId = 0;
                _lastBuiltPhysicalCarryTotalUnits = 0;
                _lastBuiltPhysicalCarryMoisturePct = 0;
            }
            if (_shoulderTimberLogProxyGo != null)
            {
                if (!carryingAnyShoulder && _shoulderTimberLogProxyGo.activeSelf)
                {
                    _shoulderTimberLogProxyGo.SetActive(false);
                }
                else if (carryingAnyShoulder && !_shoulderTimberLogProxyGo.activeSelf)
                {
                    _shoulderTimberLogProxyGo.SetActive(true);
                }
            }

            if (IsCarryingShoulderLog || (carryingPhysicalTwoHand && !CarryCore.CanUseToolsOrWeapons))
            {
                if (swordVisual != null) swordVisual.SetActive(false);
                if (pickaxeVisual != null) pickaxeVisual.SetActive(false);
                if (axeVisual != null) axeVisual.SetActive(false);
                if (_heldMaterialBlockGo != null) _heldMaterialBlockGo.SetActive(false);
                UpdateBodyHolsteredWeaponProxies(playerBodyRoot, playerCamera, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat, 0);
                return;
            }

            int shownSlot = crystalActive ? 0 : ActiveHolsterSlot;
            float drawProgress01 = 1f - Mathf.Clamp01(HolsterTransitionRemaining / 0.45f);
            float drawDropY = (1f - drawProgress01) * -0.28f;
            float drawPitchAdd = (1f - drawProgress01) * 42f;

            CacheOriginalHandWeaponMeshesAndMaterials(swordVisual, pickaxeVisual, axeVisual);
            VisualInventorySlot activeHandSlot = InventoryUi.GetActiveHotbarSlot();

            if (swordVisual != null)
            {
                swordVisual.SetActive(shownSlot == 1);
                if (shownSlot == 1)
                {
                    ApplyEquippedSwordHandVisual(swordVisual, in activeHandSlot, sharedVoxelMat);
                }
            }
            if (pickaxeVisual != null)
            {
                pickaxeVisual.SetActive(shownSlot == 2);
                if (shownSlot == 2)
                {
                    ApplyCustomKnappedOrMetalMeshToToolVisual(
                        pickaxeVisual,
                        activeHandSlot.Kind == InventoryItemKind.ToolPickaxe && activeHandSlot.SubId == 1,
                        PhysicalItemArchetype.ToolPrimitivePickaxe,
                        activeHandSlot.GetEffectiveShapeDna(),
                        _cachedPickaxeMesh,
                        _cachedPickaxeMat,
                        sharedVoxelMat);
                    EnsureToolHandGauntlet(pickaxeVisual.transform, ref _pickaxeHandGloveGo, sharedVoxelMat, new Vector3(0f, -0.10f, 0.04f));
                    if (HolsterTransitionRemaining > 0.01f)
                    {
                        pickaxeVisual.transform.localPosition = new Vector3(0f, drawDropY, 0f);
                    }
                }
            }
            if (axeVisual != null)
            {
                axeVisual.SetActive(shownSlot == 3);
                if (shownSlot == 3)
                {
                    ApplyCustomKnappedOrMetalMeshToToolVisual(
                        axeVisual,
                        activeHandSlot.Kind == InventoryItemKind.ToolAxe && activeHandSlot.SubId == 1,
                        PhysicalItemArchetype.ToolPrimitiveAxe,
                        activeHandSlot.GetEffectiveShapeDna(),
                        _cachedAxeMesh,
                        _cachedAxeMat,
                        sharedVoxelMat);
                    EnsureToolHandGauntlet(axeVisual.transform, ref _axeHandGloveGo, sharedVoxelMat, new Vector3(0f, -0.10f, 0.04f));
                    if (HolsterTransitionRemaining > 0.01f)
                    {
                        axeVisual.transform.localPosition = new Vector3(0f, drawDropY, 0f);
                    }
                }
            }

            UpdateBodyHolsteredWeaponProxies(playerBodyRoot, playerCamera, swordVisual, pickaxeVisual, axeVisual, sharedVoxelMat, shownSlot);

            if (shownSlot != 4 && shownSlot != 5 && shownSlot != 6 && shownSlot != 7 && shownSlot != 8 && shownSlot != 9 && shownSlot != 10 && shownSlot != 11)
            {
                if (_heldMaterialBlockGo != null) _heldMaterialBlockGo.SetActive(false);
                return;
            }
            // 5N1K Hata #8: Daima aktif HeldToolSwingPivot (FPS'te kamera altinda, ASLA swordVisual altinda degil!)
            Transform? baseFpsParent = playerCamera != null
                ? playerCamera.transform
                : (playerBodyRoot != null ? playerBodyRoot.transform : null);
            if (baseFpsParent == null) return;
            if (_heldToolSwingPivot == null)
            {
                _heldToolSwingPivot = new GameObject("HeldToolSwingPivot");
                _heldToolSwingPivot.transform.SetParent(baseFpsParent, false);
            }
            else if (_heldToolSwingPivot.transform.parent != baseFpsParent)
            {
                _heldToolSwingPivot.transform.SetParent(baseFpsParent, false);
            }
            if (!_heldToolSwingPivot.activeSelf) _heldToolSwingPivot.SetActive(true);
            StepHeldToolSwingPivot(Time.unscaledDeltaTime);

            if (_heldMaterialBlockGo == null)
            {
                _heldMaterialBlockGo = new GameObject("HeldMaterialBlock_Slot4");
                _heldMaterialBlockGo.transform.SetParent(_heldToolSwingPivot.transform, false);
                _heldMaterialBlockMf = _heldMaterialBlockGo.AddComponent<MeshFilter>();
                var mr = _heldMaterialBlockGo.AddComponent<MeshRenderer>();
                if (sharedVoxelMat != null) mr.sharedMaterial = sharedVoxelMat;
            }
            else if (_heldMaterialBlockGo.transform.parent != _heldToolSwingPivot.transform)
            {
                _heldMaterialBlockGo.transform.SetParent(_heldToolSwingPivot.transform, false);
            }
            MeshRenderer? heldMr = _heldMaterialBlockGo.GetComponent<MeshRenderer>();
            if (heldMr != null && sharedVoxelMat != null && heldMr.sharedMaterial == null)
            {
                heldMr.sharedMaterial = sharedVoxelMat;
            }
            _heldMaterialBlockGo.SetActive(true);
            EnsureToolHandGauntlet(_heldMaterialBlockGo.transform, ref _heldBlockHandGloveGo, sharedVoxelMat, new Vector3(0.04f, -0.14f, -0.08f));

            VisualInventorySlot activeUiSlot = InventoryUi.GetActiveHotbarSlot();
            if (activeUiSlot.Kind == InventoryItemKind.ScrollMartialStance)
            {
                if (_heldBlockHandGloveGo != null && _heldBlockHandGloveGo.activeSelf)
                {
                    _heldBlockHandGloveGo.SetActive(false);
                }
                Mesh scrollMesh = GetOrCreate3DMatMeshForSlot(in activeUiSlot);
                if (_heldMaterialBlockMf != null && _heldMaterialBlockMf.sharedMesh != scrollMesh)
                {
                    _heldMaterialBlockMf.sharedMesh = scrollMesh;
                    _lastHeldVisualMode = -1;
                }
                _heldMaterialBlockGo.transform.localPosition = new Vector3(0.29f, -0.20f + drawDropY, 0.52f);
                _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(28f + drawPitchAdd, -22f, 68f);
                _heldMaterialBlockGo.transform.localScale = new Vector3(0.24f, 0.24f, 0.24f);
                return;
            }

            PhysicalItemShapeDna heldDna = activeUiSlot.GetEffectiveShapeDna();
            ref readonly ItemVisualCatalogEntry heldCat = ref ItemVisualCatalogRegistry.GetEntryRef((int)activeUiSlot.Kind);
            Mesh? directGlbHeldMesh = PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh(
                (int)activeUiSlot.Kind, activeUiSlot.SubId, in heldDna, out Vector3 glbNaturalScale);
            if (directGlbHeldMesh != null)
            {
                if (_heldMaterialBlockMf != null &&
                    (_heldMaterialBlockMf.sharedMesh != directGlbHeldMesh || _lastHeldShapeSeed != heldDna.EffectiveSeed))
                {
                    _heldMaterialBlockMf.sharedMesh = directGlbHeldMesh;
                    _lastHeldShapeSeed = heldDna.EffectiveSeed;
                    _lastHeldVisualMode = -1;
                }

                Vector3 gripPos = heldCat.IsValid
                    ? new Vector3(heldCat.HandGripPosX, heldCat.HandGripPosY + drawDropY, heldCat.HandGripPosZ)
                    : new Vector3(0.30f, -0.22f + drawDropY, 0.54f);
                Quaternion gripRot = heldCat.IsValid
                    ? Quaternion.Euler(heldCat.HandGripRotX + drawPitchAdd, heldCat.HandGripRotY, heldCat.HandGripRotZ)
                    : Quaternion.Euler(14f + drawPitchAdd, 24f, -6f);
                _heldMaterialBlockGo.transform.localPosition = gripPos;
                _heldMaterialBlockGo.transform.localRotation = gripRot;

                Vector3 bSz = directGlbHeldMesh.bounds.size;
                float maxDim = Mathf.Max(0.01f, Mathf.Max(bSz.x, Mathf.Max(bSz.y, bSz.z)));
                float targetMeters = heldCat.IsValid && heldCat.HandMaxMeters > 0.05f ? heldCat.HandMaxMeters : 0.24f;
                _heldMaterialBlockGo.transform.localScale = glbNaturalScale * (targetMeters / maxDim);
                if (_heldBlockHandGloveGo != null && _heldBlockHandGloveGo.activeSelf)
                {
                    _heldBlockHandGloveGo.SetActive(false);
                }
                return;
            }

            PhysicalItemArchetype heldPhysArch = activeUiSlot.MapToPhysicalArchetype();
            if (shownSlot != 5 && shownSlot != 6 && heldPhysArch != PhysicalItemArchetype.None && heldPhysArch != PhysicalItemArchetype.ArchitecturalBlock)
            {
                Mesh physMesh = PhysicalItemMeshFactory.GetOrCreateMesh(heldPhysArch, activeUiSlot.SubId, in heldDna, out Vector3 naturalScale);
                if (_heldMaterialBlockMf != null &&
                    (_heldMaterialBlockMf.sharedMesh != physMesh || _lastHeldShapeSeed != heldDna.EffectiveSeed))
                {
                    _heldMaterialBlockMf.sharedMesh = physMesh;
                    _lastHeldShapeSeed = heldDna.EffectiveSeed;
                    _lastHeldVisualMode = -1;
                }

                bool isStickOrHammer = heldPhysArch == PhysicalItemArchetype.NaturalStick ||
                                       heldPhysArch == PhysicalItemArchetype.ToolPrimitiveHammer ||
                                       heldPhysArch == PhysicalItemArchetype.ClayTuyerePipe ||
                                       activeUiSlot.Kind == InventoryItemKind.ToolSledgehammer ||
                                       activeUiSlot.Kind == InventoryItemKind.IronTongs;
                if (heldCat.IsValid)
                {
                    _heldMaterialBlockGo.transform.localPosition = new Vector3(
                        heldCat.HandGripPosX, heldCat.HandGripPosY + drawDropY, heldCat.HandGripPosZ);
                    _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(
                        heldCat.HandGripRotX + drawPitchAdd, heldCat.HandGripRotY, heldCat.HandGripRotZ);
                }
                else if (isStickOrHammer)
                {
                    _heldMaterialBlockGo.transform.localPosition = new Vector3(0.30f, -0.22f + drawDropY, 0.56f);
                    _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(58f + drawPitchAdd, -14f, 10f);
                }
                else
                {
                    _heldMaterialBlockGo.transform.localPosition = new Vector3(0.31f, -0.21f + drawDropY, 0.54f);
                    _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(14f + drawPitchAdd, 28f, -6f);
                }

                // Elde tutulan kutuk/tas/cevher parcalari gercek insan avucunun icine (~20-44cm) dogal oturmali
                Vector3 handScale = naturalScale;
                if (physMesh != null)
                {
                    Vector3 worldSz = Vector3.Scale(physMesh.bounds.size, handScale);
                    float maxDim = Mathf.Max(0.01f, Mathf.Max(worldSz.x, Mathf.Max(worldSz.y, worldSz.z)));
                    float maxHandMeters = heldCat.IsValid && heldCat.HandMaxMeters > 0.05f
                        ? heldCat.HandMaxMeters
                        : (isStickOrHammer ? 0.34f : 0.21f);
                    if (maxDim > maxHandMeters)
                    {
                        handScale *= (maxHandMeters / maxDim);
                    }
                }
                _heldMaterialBlockGo.transform.localScale = handScale;
                if (_heldBlockHandGloveGo != null && _heldBlockHandGloveGo.activeSelf)
                {
                    _heldBlockHandGloveGo.SetActive(false);
                }
                return;
            }

            if (_heldBlockHandGloveGo != null && _heldBlockHandGloveGo.activeSelf)
            {
                _heldBlockHandGloveGo.SetActive(false);
            }

            // PT-07: Keski (Slot 5), Matara/Kova/Kazan (Slot 6), Iksir/Bandaj/Su (Slot 8), Zirh (Slot 9) ve Mesale/Kamp Atesi (Slot 10)
            // icin dogrudan Blender 4.2 yuksek detayli 3B katalog mesh'ini kullan (basit sekizgen kutu cizme!)
            bool useCatalogSlotMesh = shownSlot == 5 ||
                                      shownSlot == 6 ||
                                      shownSlot == 9 ||
                                      shownSlot == 10 ||
                                      activeUiSlot.Kind == InventoryItemKind.PotionHealth ||
                                      activeUiSlot.Kind == InventoryItemKind.PotionStamina ||
                                      activeUiSlot.Kind == InventoryItemKind.MedicalBandage ||
                                      activeUiSlot.Kind == InventoryItemKind.FoodCleanWater;
            if (useCatalogSlotMesh && !activeUiSlot.IsEmpty)
            {
                Mesh specialMesh = GetOrCreate3DMatMeshForSlot(in activeUiSlot);
                if (_heldMaterialBlockMf != null && _heldMaterialBlockMf.sharedMesh != specialMesh)
                {
                    _heldMaterialBlockMf.sharedMesh = specialMesh;
                    _lastHeldVisualMode = -1;
                }

                Vector3 catScale = Vector3.one * 0.78f;
                if (specialMesh != null)
                {
                    Vector3 bSz = specialMesh.bounds.size;
                    float maxB = Mathf.Max(0.01f, Mathf.Max(bSz.x, Mathf.Max(bSz.y, bSz.z)));
                    float targetMeters = activeUiSlot.Kind switch
                    {
                        InventoryItemKind.ToolMicroChisel => 0.26f,
                        InventoryItemKind.PlaceableCampfire => 0.34f,
                        InventoryItemKind.ToolFluidCauldron => 0.25f,
                        InventoryItemKind.ToolFluidBucket => 0.23f,
                        InventoryItemKind.ToolFluidFlask or InventoryItemKind.FoodCleanWater => 0.19f,
                        InventoryItemKind.PotionHealth or InventoryItemKind.PotionStamina => 0.17f,
                        InventoryItemKind.MedicalBandage => 0.14f,
                        _ => 0.22f
                    };
                    catScale = Vector3.one * (targetMeters / maxB);
                }

                _heldMaterialBlockGo.transform.localPosition = new Vector3(0.30f, -0.22f + drawDropY, 0.54f);
                _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(14f + drawPitchAdd, 24f, -6f);
                _heldMaterialBlockGo.transform.localScale = catScale;
                return;
            }

            byte emptyContMat = activeUiSlot.Kind == InventoryItemKind.ToolFluidCauldron
                ? MaterialIdCatalog.Bronze
                : (activeUiSlot.Kind == InventoryItemKind.ToolFluidBucket ? MaterialIdCatalog.OakWood : MaterialIdCatalog.Marble);
            byte displayMat = shownSlot == 5
                ? MaterialIdCatalog.Steel
                : (shownSlot == 6
                    ? (activeUiSlot.SubId == 2 ? MaterialIdCatalog.MagmaBlock : (activeUiSlot.SubId == 1 ? MaterialIdCatalog.AstralOre : emptyContMat))
                    : selectedMat);
            byte displayShape = shownSlot == 5
                ? (byte)7
                : (shownSlot == 6 ? (byte)6 : (byte)1);

            // 3B Insa Blogu /Tas Firin Kiti tutusu (avuc icine oturan kompakt 18cm blok!)
            _heldMaterialBlockGo.transform.localPosition = new Vector3(0.32f, -0.22f + drawDropY, 0.54f);
            _heldMaterialBlockGo.transform.localRotation = Quaternion.Euler(14f + drawPitchAdd, 32f, -8f);
            _heldMaterialBlockGo.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);

            int heldVisualKey = (shownSlot << 8) | (int)activeUiSlot.Kind;
            if (_heldMaterialBlockMf != null && (_lastHeldBlockMat != displayMat || _lastHeldVisualMode != heldVisualKey || _heldMaterialBlockMf.sharedMesh == null))
            {
                _lastHeldBlockMat = displayMat;
                _lastHeldVisualMode = heldVisualKey;
                _heldBlockTris.Clear();
                HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), displayMat, displayShape, 0, 0, _heldBlockTris);
                Mesh? existing = _heldMaterialBlockMf.sharedMesh != null &&
                                 _heldMaterialBlockMf.sharedMesh.name.StartsWith("Mesh_HeldMaterialBlock", StringComparison.Ordinal)
                    ? _heldMaterialBlockMf.sharedMesh
                    : null;
                _heldMaterialBlockMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_heldBlockTris, "Mesh_HeldMaterialBlock", existing);
            }
        }

        private void EnsureToolHandGauntlet(Transform toolParent, ref GameObject? gloveGo, Material? sharedMat, Vector3 localOffset)
        {
            // Eski sahte kutu eldivenler devre disi: tum alet/esyalar artik karakterin GERCEK insan elleriyle kavranir!
            if (gloveGo != null && gloveGo.activeSelf)
            {
                gloveGo.SetActive(false);
            }
        }

        private bool TryGetOrBuildShoulderBrickHodGlbMesh(out Mesh? shoulderAlignedMesh, out int triCount)
        {
            Mesh? rawGlb = StructureRoleGlbRegistry.LoadConstructionRevisionGlbMeshCached(ShoulderAndBrickHodCarryCore.BrickHodGlbAssetId);
            if (rawGlb == null ||
                rawGlb.vertexCount <= 0 ||
                rawGlb.name.StartsWith("ArchFallback_", StringComparison.Ordinal))
            {
                shoulderAlignedMesh = null;
                triCount = 0;
                return false;
            }

            if (_cachedShoulderBrickHodGlbMesh != null && ReferenceEquals(_cachedShoulderBrickHodSourceMesh, rawGlb))
            {
                shoulderAlignedMesh = _cachedShoulderBrickHodGlbMesh;
                triCount = _cachedShoulderBrickHodTris;
                return true;
            }

            // BrickHod.glb BottomCenter_Zero (sap ucu Y=0, deri omuz yastigi Socket_Shoulder_Mount Y=0.87m, Z=-0.04m)
            // oldugu icin #366 omuz localPosition ofsetini %100 koruyarak yastik merkezini yerel (0,0,0) omuz noktasina hizala (tek seferlik onbellek -> 0 B/kare GC).
            Mesh shifted = UnityEngine.Object.Instantiate(rawGlb);
            shifted.name = "Mesh_BrickHod_GlbShoulderMount";
            Vector3[] verts = shifted.vertices;
            Vector3 mountShift = new Vector3(0f, -0.87f, 0.04f);
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] += mountShift;
            }
            shifted.vertices = verts;
            shifted.RecalculateBounds();

            _cachedShoulderBrickHodSourceMesh = rawGlb;
            _cachedShoulderBrickHodGlbMesh = shifted;
            _cachedShoulderBrickHodTris = shifted.subMeshCount > 0 ? (int)(shifted.GetIndexCount(0) / 3u) : (shifted.vertexCount / 3);
            shoulderAlignedMesh = shifted;
            triCount = _cachedShoulderBrickHodTris;
            return true;
        }

        private void EnsureShoulderTimberLogProxyInitialized(GameObject? playerBodyRoot, Material? sharedMat, byte woodMat)
        {
            if (playerBodyRoot != null)
            {
                if (playerBodyRoot.GetComponent<UnityEngine.Camera>() is UnityEngine.Camera passedCam)
                    _lastShoulderCamera = passedCam;
                else
                    _lastShoulderBodyRoot = playerBodyRoot;
            }
            if (sharedMat != null) _lastShoulderMat = sharedMat;
            playerBodyRoot ??= _lastShoulderBodyRoot;
            sharedMat ??= _lastShoulderMat;
            if (playerBodyRoot == null) return;
            Transform bodyTr = playerBodyRoot.transform;
            Transform? pelvisPivot = bodyTr.Find("RigIK_PelvisRoot");
            Transform? spinePivot = pelvisPivot != null ? pelvisPivot.Find("RigIK_SpineTorsoPivot") : null;
            Transform attachParent = spinePivot != null ? spinePivot : bodyTr;

            if (_shoulderTimberLogProxyGo == null)
            {
                _shoulderTimberLogProxyGo = new GameObject("ShoulderCarriedTimberLogProxy");
                _shoulderTimberLogProxyGo.transform.SetParent(attachParent, false);
                _shoulderTimberLogProxyGo.AddComponent<MeshFilter>();
                var mr = _shoulderTimberLogProxyGo.AddComponent<MeshRenderer>();
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
            }
            else
            {
                if (_shoulderTimberLogProxyGo.transform.parent != attachParent)
                {
                    _shoulderTimberLogProxyGo.transform.SetParent(attachParent, false);
                }
                if (sharedMat != null)
                {
                    var mr = _shoulderTimberLogProxyGo.GetComponent<MeshRenderer>();
                    if (mr != null && mr.sharedMaterial == null) mr.sharedMaterial = sharedMat;
                }
            }

            bool isNonShoulderPhysical = CarryCore.PhysicalCarry.IsCarrying && !IsCarryingShoulderLog && !IsCarryingBrickHod;
            bool isOneHandBucket = CarryCore.IsCarryingOneHandBucket;
            bool isDualBuckets = isNonShoulderPhysical && CarryCore.PhysicalCarry.Kind == CarryKind.DualBuckets && !isOneHandBucket;
            bool isBrickOrTileStack = isNonShoulderPhysical &&
                                      (CarryCore.PhysicalCarry.Kind == CarryKind.BrickStack ||
                                       CarryCore.PhysicalCarry.Kind == CarryKind.GreenBrickStack ||
                                       CarryCore.PhysicalCarry.Kind == CarryKind.RoofTileStack ||
                                       _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.AdobeBrick ||
                                       _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.FiredBrick ||
                                       _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.RoofTile);
            bool attachedToCamera = spinePivot == null && attachParent.GetComponent<UnityEngine.Camera>() != null;
            _lastBuiltAttachedToCamera = attachedToCamera;

            if (_shoulderTimberLogProxyGo.TryGetComponent<MeshRenderer>(out MeshRenderer proxyMr))
            {
                proxyMr.shadowCastingMode = attachedToCamera ? ShadowCastingMode.Off : ShadowCastingMode.On;
            }

            if (isOneHandBucket)
            {
                // 5N1K Hata #5: 1-El dolu beton/harc kovasi — 75 FOV guvenli bandi, hotbar USTUNDE, '+' acik!
                _shoulderTimberLogProxyGo.transform.localPosition = attachedToCamera
                    ? new Vector3(0.34f, -0.24f, 0.52f)
                    : (spinePivot != null ? new Vector3(0.30f, 0.14f, 0.42f) : new Vector3(0.30f, 1.06f, 0.42f));
                _shoulderTimberLogProxyGo.transform.localRotation = attachedToCamera
                    ? Quaternion.Euler(8f, -14f, 0f)
                    : Quaternion.Euler(4f, -8f, 0f);
                _shoulderTimberLogProxyGo.transform.localScale = Vector3.one;
            }
            else if (isDualBuckets)
            {
                // Cift kova: hotbar ustu guvenli bant (merkezi '+' nisangahi acik)
                _shoulderTimberLogProxyGo.transform.localPosition = attachedToCamera
                    ? new Vector3(0.0f, -0.27f, 0.55f)
                    : (spinePivot != null ? new Vector3(0.0f, 0.10f, 0.42f) : new Vector3(0.0f, 1.02f, 0.42f));
                _shoulderTimberLogProxyGo.transform.localRotation = attachedToCamera
                    ? Quaternion.Euler(6f, 0f, 0f)
                    : Quaternion.identity;
                _shoulderTimberLogProxyGo.transform.localScale = Vector3.one;
            }
            else if (isBrickOrTileStack)
            {
                // 5N1K Hata #5: 2-El tugla/kerpic/kiremit istifi — hotbar USTUNDE (y=-0.25m, 75 FOV alt kenar -0.318m), '+' acik!
                _shoulderTimberLogProxyGo.transform.localPosition = attachedToCamera
                    ? new Vector3(0.0f, -0.25f, 0.56f)
                    : (spinePivot != null ? new Vector3(0.0f, 0.10f, 0.44f) : new Vector3(0.0f, 1.02f, 0.44f));
                _shoulderTimberLogProxyGo.transform.localRotation = attachedToCamera
                    ? Quaternion.Euler(12f, 0f, 0f)
                    : Quaternion.Euler(4f, 0f, 0f);
                _shoulderTimberLogProxyGo.transform.localScale = Vector3.one;
            }
            else if (isNonShoulderPhysical)
            {
                // 5N1K Hata #5: Kalip / palet / kapi vb. — hotbar arkasina gomulmeden net gorunur (y=-0.26m)
                _shoulderTimberLogProxyGo.transform.localPosition = attachedToCamera
                    ? new Vector3(0.0f, -0.26f, 0.58f)
                    : (spinePivot != null ? new Vector3(0.0f, 0.10f, 0.46f) : new Vector3(0.0f, 1.02f, 0.46f));
                _shoulderTimberLogProxyGo.transform.localRotation = attachedToCamera
                    ? Quaternion.Euler(6f, 0f, 0f)
                    : Quaternion.identity;
                _shoulderTimberLogProxyGo.transform.localScale = Vector3.one;
            }
            else if (IsCarryingBrickHod)
            {
                _shoulderTimberLogProxyGo.transform.localPosition = spinePivot != null
                    ? new Vector3(0.28f, 0.56f, -0.04f)
                    : new Vector3(0.28f, 1.46f, -0.04f);
                _shoulderTimberLogProxyGo.transform.localRotation = Quaternion.Euler(14f, 8f, -10f);
                _shoulderTimberLogProxyGo.transform.localScale = Vector3.one;
            }
            else
            {
                _shoulderTimberLogProxyGo.transform.localPosition = spinePivot != null
                    ? new Vector3(0.32f, 0.54f, -0.15f)
                    : new Vector3(0.32f, 1.44f, -0.15f);
                _shoulderTimberLogProxyGo.transform.localRotation = Quaternion.Euler(78f, 12f, -8f);
                _shoulderTimberLogProxyGo.transform.localScale = IsCarryingLongPlanks
                    ? Vector3.one
                    : new Vector3(0.38f, 1.05f, 0.38f);
            }

            MeshFilter mf = _shoulderTimberLogProxyGo.GetComponent<MeshFilter>();
            if (IsCarryingBrickHod)
            {
                if (TryGetOrBuildShoulderBrickHodGlbMesh(out Mesh? hodGlbMesh, out int hodTris) && hodGlbMesh != null)
                {
                    mf.sharedMesh = hodGlbMesh;
                    if (!_wasCarryingBrickHodVisual)
                    {
                        _wasCarryingBrickHodVisual = true;
                        RevisionDiagnosticLogger.LogEvent(
                            ShoulderAndBrickHodCarryCore.LogTagR75GlbBind,
                            nameof(EnsureShoulderTimberLogProxyInitialized),
                            $"assetId={ShoulderAndBrickHodCarryCore.BrickHodGlbAssetId} usedGlb=True tris={hodTris}");
                    }
                    _shoulderTimberLogProxyGo.SetActive(true);
                    return;
                }
            }
            else
            {
                _wasCarryingBrickHodVisual = false;
            }

            _heldBlockTris.Clear();
            byte actualMat = woodMat != 0 ? woodMat : MaterialIdCatalog.OakWood;
            if (IsCarryingBrickHod)
            {
                // Ahsap V-tekne omuz tasiyicisi (BrickHod) + uzun tutma sapi + icindeki gorunur tugla/kesme tas/harc kovasi yigini (yedek prosedurel mesh)!
                EmitBoxTris(_heldBlockTris, new SysVec3(-0.03f, -0.58f, -0.03f), new SysVec3(0.03f, 0.04f, 0.03f), MaterialIdCatalog.TreatedTimberBeam);
                EmitBoxTris(_heldBlockTris, new SysVec3(-0.22f, 0.02f, -0.26f), new SysVec3(0.22f, 0.07f, 0.26f), MaterialIdCatalog.OakWood);
                EmitBoxTris(_heldBlockTris, new SysVec3(-0.24f, 0.07f, -0.26f), new SysVec3(-0.19f, 0.30f, 0.26f), MaterialIdCatalog.WoodPlank);
                EmitBoxTris(_heldBlockTris, new SysVec3( 0.19f, 0.07f, -0.26f), new SysVec3( 0.24f, 0.30f, 0.26f), MaterialIdCatalog.WoodPlank);
                EmitBoxTris(_heldBlockTris, new SysVec3(-0.20f, 0.07f, -0.28f), new SysVec3( 0.20f, 0.28f, -0.23f), MaterialIdCatalog.WoodPlank);

                if (BrickHodPayload == BrickHodPayloadKind.Bricks)
                {
                    int cnt = Mathf.Clamp(BrickHodCount, 1, ShoulderAndBrickHodCarryCore.MaxBrickHodBricks);
                    for (int b = 0; b < cnt; b++)
                    {
                        int layer = b / 4;
                        int rem = b % 4;
                        int col = rem % 2;
                        int row = rem / 2;
                        float x0 = -0.17f + col * 0.175f;
                        float z0 = -0.21f + row * 0.215f;
                        float y0 = 0.07f + layer * 0.085f;
                        EmitBoxTris(_heldBlockTris, new SysVec3(x0, y0, z0), new SysVec3(x0 + 0.155f, y0 + 0.075f, z0 + 0.195f), MaterialIdCatalog.FiredClayBrick);
                    }
                }
                else if (BrickHodPayload == BrickHodPayloadKind.Ashlar)
                {
                    int cnt = Mathf.Clamp(BrickHodCount, 1, ShoulderAndBrickHodCarryCore.MaxBrickHodAshlar);
                    for (int a = 0; a < cnt; a++)
                    {
                        float y0 = 0.07f + a * 0.13f;
                        EmitBoxTris(_heldBlockTris, new SysVec3(-0.16f, y0, -0.20f), new SysVec3(0.16f, y0 + 0.12f, 0.20f), MaterialIdCatalog.CutAshlarStone);
                    }
                }
                else if (BrickHodPayload == BrickHodPayloadKind.MortarBuckets)
                {
                    int cnt = Mathf.Clamp(BrickHodCount, 1, ShoulderAndBrickHodCarryCore.MaxBrickHodMortarBuckets);
                    for (int m = 0; m < cnt; m++)
                    {
                        float zCenter = m == 0 ? -0.11f : 0.11f;
                        EmitDetailedWoodenBucketTris(_heldBlockTris, 0f, 0.18f, zCenter, MaterialIdCatalog.LimeWashPlaster);
                    }
                }

                if (!_wasCarryingBrickHodVisual)
                {
                    _wasCarryingBrickHodVisual = true;
                    RevisionDiagnosticLogger.LogEvent(
                        ShoulderAndBrickHodCarryCore.LogTagR75GlbBind,
                        nameof(EnsureShoulderTimberLogProxyInitialized),
                        $"assetId={ShoulderAndBrickHodCarryCore.BrickHodGlbAssetId} usedGlb=False tris={_heldBlockTris.Count}");
                }
            }
            else if (IsCarryingLongPlanks)
            {
                int cnt = Mathf.Clamp(ShoulderPlankCount, 1, MaxShoulderPlankCount);
                for (int pi = 0; pi < cnt; pi++)
                {
                    float ox = (pi - (cnt - 1) * 0.5f) * 0.08f;
                    float oz = pi * 0.06f;
                    float halfL = Mathf.Clamp(ShoulderPlankLengths[pi], 1.0f, 5.0f) * 0.5f;
                    EmitBoxTris(
                        _heldBlockTris,
                        new System.Numerics.Vector3(ox - 0.14f, -halfL, oz - 0.03f),
                        new System.Numerics.Vector3(ox + 0.14f, halfL, oz + 0.03f),
                        MaterialIdCatalog.WoodPlank);
                }
            }
            else if (isNonShoulderPhysical)
            {
                _lastBuiltPhysicalCarryKind = CarryCore.PhysicalCarry.Kind;
                _lastBuiltPhysicalCarryItemId = 0;
                _lastBuiltPhysicalCarryCount = 1;
                _lastBuiltPhysicalCarrySubId = 0;
                _lastBuiltPhysicalCarryTotalUnits = CarryCore.PhysicalCarry.TotalUnitCount;
                float carriedMoisture01 = 0f;
                if (CarryCore.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry seMeta))
                {
                    _lastBuiltPhysicalCarryItemId = seMeta.ItemKindId;
                    _lastBuiltPhysicalCarryCount = seMeta.Count;
                    _lastBuiltPhysicalCarrySubId = seMeta.SubId;
                    carriedMoisture01 = seMeta.Moisture01;
                }
                _lastBuiltPhysicalCarryMoisturePct = (byte)Mathf.Clamp(Mathf.RoundToInt(carriedMoisture01 * 100f), 0, 100);

                if (CarryCore.PhysicalCarry.Kind == CarryKind.DualBuckets)
                {
                    byte primaryLiquidMat = ResolveBucketLiquidMaterial(_lastBuiltPhysicalCarryItemId, _lastBuiltPhysicalCarrySubId);
                    if (isOneHandBucket)
                    {
                        // 1-El dolu ahsap kova + demir cember + sivi yuzeyi (gri beton / beyaz kirec harci / su)
                        EmitDetailedWoodenBucketTris(_heldBlockTris, 0f, 0f, 0f, primaryLiquidMat);
                    }
                    else
                    {
                        byte secondLiquidMat = primaryLiquidMat;
                        if (CarryCore.PhysicalCarry.TryGetSubEntry(1, out PhysicalCarrySubEntry seSecond))
                        {
                            secondLiquidMat = ResolveBucketLiquidMaterial(seSecond.ItemKindId, seSecond.SubId);
                        }
                        EmitDetailedWoodenBucketTris(_heldBlockTris, -0.34f, 0f, 0f, primaryLiquidMat);
                        EmitDetailedWoodenBucketTris(_heldBlockTris,  0.34f, 0f, 0f, secondLiquidMat);
                    }
                }
                else if (CarryCore.PhysicalCarry.Kind == CarryKind.EmptyPallet)
                {
                    // Ahsap izgarali palet (3 alt takoz + 4 ust tahta)
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.34f, 0.00f, -0.24f), new SysVec3(-0.28f, 0.045f, 0.24f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.03f, 0.00f, -0.24f), new SysVec3( 0.03f, 0.045f, 0.24f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBoxTris(_heldBlockTris, new SysVec3( 0.28f, 0.00f, -0.24f), new SysVec3( 0.34f, 0.045f, 0.24f), MaterialIdCatalog.TreatedTimberBeam);
                    for (int slat = 0; slat < 4; slat++)
                    {
                        float z0 = -0.23f + slat * 0.125f;
                        EmitBoxTris(_heldBlockTris, new SysVec3(-0.36f, 0.045f, z0), new SysVec3(0.36f, 0.068f, z0 + 0.095f), MaterialIdCatalog.OakWood);
                    }
                }
                else if (CarryCore.PhysicalCarry.Kind == CarryKind.MoldCrate)
                {
                    // Kompakt acik ustlu ahsap tugla kalibi cercevesi (beton perde levhasi DEGIL!)
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.22f, 0.00f, -0.10f), new SysVec3( 0.22f, 0.09f, -0.075f), MaterialIdCatalog.OakWood);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.22f, 0.00f,  0.075f), new SysVec3( 0.22f, 0.09f,  0.10f), MaterialIdCatalog.OakWood);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.22f, 0.00f, -0.075f), new SysVec3(-0.195f, 0.09f, 0.075f), MaterialIdCatalog.OakWood);
                    EmitBoxTris(_heldBlockTris, new SysVec3( 0.195f, 0.00f, -0.075f), new SysVec3( 0.22f, 0.09f, 0.075f), MaterialIdCatalog.OakWood);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.012f, 0.00f, -0.075f), new SysVec3(0.012f, 0.09f, 0.075f), MaterialIdCatalog.TreatedTimberBeam);
                }
                else if (CarryCore.PhysicalCarry.Kind == CarryKind.CompositeDoor)
                {
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.32f, -0.24f, -0.025f), new SysVec3(0.32f, 0.28f, 0.025f), MaterialIdCatalog.WoodPlank);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.32f, -0.16f, -0.035f), new SysVec3(0.32f, -0.10f, 0.035f), MaterialIdCatalog.OakWood);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.32f,  0.14f, -0.035f), new SysVec3(0.32f,  0.20f, 0.035f), MaterialIdCatalog.OakWood);
                }
                else if (CarryCore.PhysicalCarry.Kind == CarryKind.RoofTileStack ||
                         _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.RoofTile)
                {
                    // Kavisli terracotta cati kiremitleri — ayrik istifli, ufkun altinda!
                    int tileCount = Mathf.Clamp(CarryCore.PhysicalCarry.TotalUnitCount, 1, PhysicalCarryState.MaxBareHandRoofTiles);
                    for (int t = 0; t < tileCount; t++)
                    {
                        float yBase = 0.020f + t * 0.028f;
                        float xShift = (t & 1) == 0 ? 0f : 0.008f;
                        EmitCurvedRoofTileTris(_heldBlockTris, xShift, yBase, 0f, MaterialIdCatalog.RoofClayTile);
                    }
                }
                else if (CarryCore.PhysicalCarry.Kind == CarryKind.BrickStack ||
                         CarryCore.PhysicalCarry.Kind == CarryKind.GreenBrickStack ||
                         _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.AdobeBrick ||
                         _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.FiredBrick)
                {
                    // Gercek oranli 0.225 x 0.075 x 0.110 m ayrik tugla istifi (2x2 alt-ust sirali, '+' nisangahi %100 acik!)
                    const float brickL = 0.225f;
                    const float brickH = 0.075f;
                    const float brickW = 0.110f;
                    const float gapY = 0.009f;
                    const float gapZ = 0.012f;

                    int brickCount = Mathf.Clamp(
                        Mathf.Max(1, CarryCore.PhysicalCarry.TotalUnitCount),
                        1,
                        PhysicalCarryState.MaxBareHandBricks);
                    byte brickMat = ResolvePhysicalCarryVisualMaterial(
                        CarryCore.PhysicalCarry.Kind,
                        _lastBuiltPhysicalCarryItemId,
                        _lastBuiltPhysicalCarrySubId,
                        carriedMoisture01);

                    for (int b = 0; b < brickCount; b++)
                    {
                        int row = b / 2;       // 0 = alt sira, 1 = ust sira (en fazla 2 kat -> toplam 0.159m)
                        int depthIdx = b % 2;  // 0 = on tugla, 1 = arka tugla
                        float y0 = 0.020f + row * (brickH + gapY);
                        float zCenter = brickCount == 1
                            ? 0f
                            : (depthIdx == 0 ? -(brickW * 0.5f + gapZ * 0.5f) : (brickW * 0.5f + gapZ * 0.5f));
                        float xOffset = row == 1 ? 0.008f : 0f;
                        EmitBoxTris(
                            _heldBlockTris,
                            new SysVec3(xOffset - brickL * 0.5f, y0, zCenter - brickW * 0.5f),
                            new SysVec3(xOffset + brickL * 0.5f, y0 + brickH, zCenter + brickW * 0.5f),
                            brickMat);
                    }
                }
                else if (_lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.SteelHBeamColumn ||
                         _lastBuiltPhysicalCarryItemId == (ushort)InventoryItemKind.SteelXBraceAndDeck)
                {
                    // Gercek H-profil celik kiris kesiti (ust flans + govde + alt flans)
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.48f, 0.02f, -0.07f), new SysVec3(0.48f, 0.045f, 0.07f), MaterialIdCatalog.StructuralSteelHBeam);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.48f, 0.045f, -0.015f), new SysVec3(0.48f, 0.125f, 0.015f), MaterialIdCatalog.IronTieBeamBlock);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.48f, 0.125f, -0.07f), new SysVec3(0.48f, 0.150f, 0.07f), MaterialIdCatalog.StructuralSteelHBeam);
                }
                else
                {
                    // Kesme tas (AshlarBlock) veya diger tekil blok (orantili, ufkun altinda)
                    byte pMat = ResolvePhysicalCarryVisualMaterial(
                        CarryCore.PhysicalCarry.Kind,
                        _lastBuiltPhysicalCarryItemId,
                        _lastBuiltPhysicalCarrySubId,
                        carriedMoisture01);
                    EmitBoxTris(_heldBlockTris, new SysVec3(-0.16f, 0.01f, -0.10f), new SysVec3(0.16f, 0.17f, 0.10f), pMat);
                }
            }
            else
            {
                HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                    new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), actualMat, shapeId: 7, rotationState: 0, damageState: 0, _heldBlockTris);
                HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                    new System.Numerics.Vector3(-0.5f, 0.5f, -0.5f), actualMat, shapeId: 7, rotationState: 0, damageState: 0, _heldBlockTris);
            }
            Mesh? existingProxyMesh = mf.sharedMesh != null &&
                                      mf.sharedMesh.name.StartsWith("Mesh_ShoulderCarriedTimberLog", StringComparison.Ordinal)
                ? mf.sharedMesh
                : null;
            mf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_heldBlockTris, "Mesh_ShoulderCarriedTimberLog", existingProxyMesh);
            _shoulderTimberLogProxyGo.SetActive(true);
        }

        private static byte ResolveBucketLiquidMaterial(ushort itemKindId, ushort subId)
        {
            if (itemKindId == (ushort)InventoryItemKind.MortarBucket)
                return MaterialIdCatalog.LimeWashPlaster;
            if (itemKindId == (ushort)InventoryItemKind.FreshConcreteBucket ||
                itemKindId == (ushort)InventoryItemKind.GrobetonLevelingBucket ||
                itemKindId == (ushort)InventoryItemKind.RomanPozzolanaConcreteBucket ||
                itemKindId == (ushort)InventoryItemKind.HydraulicResonanceConcreteBucket)
                return MaterialIdCatalog.WetPortlandConcrete;
            if (itemKindId == (ushort)InventoryItemKind.RammedEarthMixBucket)
                return MaterialIdCatalog.RammedEarthCompacted;
            if (itemKindId == (ushort)InventoryItemKind.ToolFluidBucket)
            {
                if (subId == 2) return MaterialIdCatalog.MagmaBlock;
                if (subId == 1) return MaterialIdCatalog.FiniteWaterSurface;
            }
            return MaterialIdCatalog.WetPortlandConcrete;
        }

        private static byte ResolvePhysicalCarryVisualMaterial(
            CarryKind kind,
            ushort itemKindId,
            ushort subId = 0,
            float moisture01 = 0f)
        {
            if (kind == CarryKind.DualBuckets) return ResolveBucketLiquidMaterial(itemKindId, subId);
            if (kind == CarryKind.EmptyPallet || kind == CarryKind.MoldCrate) return MaterialIdCatalog.OakWood;
            if (kind == CarryKind.GreenBrickStack)
                return moisture01 > 0.12f ? MaterialIdCatalog.Dirt : MaterialIdCatalog.Clay;
            if (kind == CarryKind.RoofTileStack || itemKindId == (ushort)InventoryItemKind.RoofTile)
                return MaterialIdCatalog.RoofClayTile;
            if (itemKindId == (ushort)InventoryItemKind.AdobeBrick)
                return subId == 1 ? MaterialIdCatalog.Dirt : MaterialIdCatalog.AdobeBrickBlock;
            if (itemKindId == (ushort)InventoryItemKind.FiredBrick)
                return MaterialIdCatalog.FiredClayBrick;
            if (itemKindId == (ushort)InventoryItemKind.RoughStoneChunk || itemKindId == (ushort)InventoryItemKind.LimestoneChunk)
                return MaterialIdCatalog.Stone;
            if (itemKindId == (ushort)InventoryItemKind.AshlarBlock)
                return MaterialIdCatalog.CutAshlarStone;
            if (itemKindId == (ushort)InventoryItemKind.SteelHBeamColumn || itemKindId == (ushort)InventoryItemKind.SteelXBraceAndDeck)
                return MaterialIdCatalog.StructuralSteelHBeam;
            return MaterialIdCatalog.FiredClayBrick;
        }

        /// <summary>
        /// 8-kenarli ahsap kova govdesi + 2 koyu demir cember + demir tasma sapi + ic yuzey sivi diski (0-GC).
        /// </summary>
        private static void EmitDetailedWoodenBucketTris(
            List<FacetedVoxelTriangle> dst,
            float cx,
            float cy,
            float cz,
            byte liquidMatId)
        {
            const int sides = 8;
            const float yBot = -0.115f;
            const float yTop = 0.115f;
            const float rBot = 0.088f;
            const float rTop = 0.112f;
            const float rInnerTop = 0.098f;
            const float yLiq = 0.094f;
            const float rLiq = 0.097f;

            static void AddQuad(
                List<FacetedVoxelTriangle> t,
                SysVec3 a, SysVec3 b, SysVec3 c, SysVec3 d,
                SysVec3 n, byte m, byte shade = 218)
            {
                t.Add(new FacetedVoxelTriangle { V0 = a, V1 = b, V2 = c, Normal = n, MaterialId = m, FacetShade = shade, AmbientOcclusion = 255 });
                t.Add(new FacetedVoxelTriangle { V0 = a, V1 = c, V2 = d, Normal = n, MaterialId = m, FacetShade = shade, AmbientOcclusion = 255 });
            }

            static void EmitCylinderBand(
                List<FacetedVoxelTriangle> t,
                float ox, float oy, float oz,
                float bandY0, float bandY1,
                float bandR0, float bandR1,
                byte matId, byte shade)
            {
                const int segs = 8;
                for (int k = 0; k < segs; k++)
                {
                    float a0 = k * (MathF.PI * 2f / segs);
                    float a1 = (k + 1) * (MathF.PI * 2f / segs);
                    float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                    float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                    float am = (a0 + a1) * 0.5f;
                    SysVec3 nOut = new SysVec3(MathF.Cos(am), 0f, MathF.Sin(am));

                    SysVec3 p00 = new SysVec3(ox + c0 * bandR0, oy + bandY0, oz + s0 * bandR0);
                    SysVec3 p01 = new SysVec3(ox + c0 * bandR1, oy + bandY1, oz + s0 * bandR1);
                    SysVec3 p11 = new SysVec3(ox + c1 * bandR1, oy + bandY1, oz + s1 * bandR1);
                    SysVec3 p10 = new SysVec3(ox + c1 * bandR0, oy + bandY0, oz + s1 * bandR0);
                    AddQuad(t, p00, p01, p11, p10, nOut, matId, (byte)(shade - (k & 1) * 14));
                }
            }

            // 1) Ahsap fici govdesi (alt/ust konik)
            EmitCylinderBand(dst, cx, cy, cz, yBot, yTop, rBot, rTop, MaterialIdCatalog.OakWood, 224);

            // 2) Ust ve alt demir cemberler (IronTieBeamBlock — koyu dovme demir)
            EmitCylinderBand(dst, cx, cy, cz, -0.074f, -0.052f, 0.098f, 0.101f, MaterialIdCatalog.IronTieBeamBlock, 210);
            EmitCylinderBand(dst, cx, cy, cz,  0.052f,  0.074f, 0.111f, 0.115f, MaterialIdCatalog.IronTieBeamBlock, 210);

            // 3) Ic ahsap duvar ust kenari + ust agiz dudagi + ic sivi diski + alt kapak
            SysVec3 liqCenter = new SysVec3(cx, cy + yLiq, cz);
            SysVec3 botCenter = new SysVec3(cx, cy + yBot, cz);
            for (int k = 0; k < sides; k++)
            {
                float a0 = k * (MathF.PI * 2f / sides);
                float a1 = (k + 1) * (MathF.PI * 2f / sides);
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
                float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                float am = (a0 + a1) * 0.5f;
                SysVec3 nIn = new SysVec3(-MathF.Cos(am), 0f, -MathF.Sin(am));

                // Ust agiz halkasi (+Y)
                SysVec3 out0 = new SysVec3(cx + c0 * rTop, cy + yTop, cz + s0 * rTop);
                SysVec3 in0 = new SysVec3(cx + c0 * rInnerTop, cy + yTop, cz + s0 * rInnerTop);
                SysVec3 in1 = new SysVec3(cx + c1 * rInnerTop, cy + yTop, cz + s1 * rInnerTop);
                SysVec3 out1 = new SysVec3(cx + c1 * rTop, cy + yTop, cz + s1 * rTop);
                AddQuad(dst, out0, in0, in1, out1, new SysVec3(0f, 1f, 0f), MaterialIdCatalog.WoodPlank, 232);

                // Ic agiz duvarlari (sivi ustunden ust kenara)
                SysVec3 inBot0 = new SysVec3(cx + c0 * rLiq, cy + yLiq, cz + s0 * rLiq);
                SysVec3 inBot1 = new SysVec3(cx + c1 * rLiq, cy + yLiq, cz + s1 * rLiq);
                AddQuad(dst, inBot1, in1, in0, inBot0, nIn, MaterialIdCatalog.TreatedTimberBeam, 185);

                // Dolu sivi ust yuzeyi (gri beton / beyaz kirec harci / su)
                dst.Add(new FacetedVoxelTriangle
                {
                    V0 = liqCenter,
                    V1 = inBot1,
                    V2 = inBot0,
                    Normal = new SysVec3(0f, 1f, 0f),
                    MaterialId = liquidMatId,
                    FacetShade = 242,
                    AmbientOcclusion = 255
                });

                // Alt kapak (-Y)
                SysVec3 b0 = new SysVec3(cx + c0 * rBot, cy + yBot, cz + s0 * rBot);
                SysVec3 b1 = new SysVec3(cx + c1 * rBot, cy + yBot, cz + s1 * rBot);
                dst.Add(new FacetedVoxelTriangle
                {
                    V0 = botCenter,
                    V1 = b0,
                    V2 = b1,
                    Normal = new SysVec3(0f, -1f, 0f),
                    MaterialId = MaterialIdCatalog.TreatedTimberBeam,
                    FacetShade = 175,
                    AmbientOcclusion = 255
                });
            }

            // 4) Alcak demir tasima sapi (kulaklar + kemer tutamac — gorusu kapatmaz)
            EmitBoxTris(dst, new SysVec3(cx - rTop - 0.012f, cy + yTop - 0.012f, cz - 0.010f), new SysVec3(cx - rTop + 0.004f, cy + yTop + 0.046f, cz + 0.010f), MaterialIdCatalog.IronTieBeamBlock);
            EmitBoxTris(dst, new SysVec3(cx + rTop - 0.004f, cy + yTop - 0.012f, cz - 0.010f), new SysVec3(cx + rTop + 0.012f, cy + yTop + 0.046f, cz + 0.010f), MaterialIdCatalog.IronTieBeamBlock);
            EmitBoxTris(dst, new SysVec3(cx - rTop - 0.006f, cy + yTop + 0.038f, cz - 0.008f), new SysVec3(cx + rTop + 0.006f, cy + yTop + 0.052f, cz + 0.008f), MaterialIdCatalog.Steel);
        }

        /// <summary>
        /// Gercek kavisli terracotta cati kiremidi (4 segmentli kemer profili, 0-GC).
        /// </summary>
        private static void EmitCurvedRoofTileTris(
            List<FacetedVoxelTriangle> dst,
            float cx,
            float yBase,
            float cz,
            byte matId)
        {
            const float halfLenX = 0.145f; // 0.29m uzunluk
            const float halfSpanZ = 0.082f; // 0.164m genislik
            const float archRise = 0.036f;
            const float thick = 0.014f;
            const int segs = 4;

            for (int i = 0; i < segs; i++)
            {
                float u0 = (float)i / segs;
                float u1 = (float)(i + 1) / segs;
                float z0 = cz + Mathf.Lerp(-halfSpanZ, halfSpanZ, u0);
                float z1 = cz + Mathf.Lerp(-halfSpanZ, halfSpanZ, u1);
                float y0 = yBase + MathF.Sin(u0 * MathF.PI) * archRise;
                float y1 = yBase + MathF.Sin(u1 * MathF.PI) * archRise;
                float ym = (y0 + y1) * 0.5f;
                float zm = (z0 + z1) * 0.5f;
                float dz = MathF.Max(0.01f, (z1 - z0) * 0.5f);

                EmitBoxTris(
                    dst,
                    new SysVec3(cx - halfLenX, ym, zm - dz),
                    new SysVec3(cx + halfLenX, ym + thick, zm + dz),
                    matId);
            }
        }

        private static void EmitBoxTris(List<FacetedVoxelTriangle> dst, System.Numerics.Vector3 min, System.Numerics.Vector3 max, byte matId)
        {
            static void Q(List<FacetedVoxelTriangle> t, System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c, System.Numerics.Vector3 d, System.Numerics.Vector3 n, byte m)
            {
                t.Add(new FacetedVoxelTriangle { V0 = a, V1 = b, V2 = c, Normal = n, MaterialId = m, FacetShade = 215, AmbientOcclusion = 255 });
                t.Add(new FacetedVoxelTriangle { V0 = a, V1 = c, V2 = d, Normal = n, MaterialId = m, FacetShade = 215, AmbientOcclusion = 255 });
            }
            Q(dst, new(min.X, min.Y, min.Z), new(min.X, max.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, min.Y, min.Z), new(0, 0, -1), matId);
            Q(dst, new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z), new(min.X, min.Y, max.Z), new(0, 0, 1), matId);
            Q(dst, new(min.X, min.Y, max.Z), new(min.X, max.Y, max.Z), new(min.X, max.Y, min.Z), new(min.X, min.Y, min.Z), new(-1, 0, 0), matId);
            Q(dst, new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(max.X, max.Y, max.Z), new(max.X, min.Y, max.Z), new(1, 0, 0), matId);
            Q(dst, new(min.X, max.Y, min.Z), new(min.X, max.Y, max.Z), new(max.X, max.Y, max.Z), new(max.X, max.Y, min.Z), new(0, 1, 0), matId);
            Q(dst, new(min.X, min.Y, max.Z), new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, min.Y, max.Z), new(0, -1, 0), matId);
        }

        private void UpdateBodyHolsteredWeaponProxies(
            GameObject? playerBodyRoot, UnityEngine.Camera? playerCamera,
            GameObject? swordVisual, GameObject? pickaxeVisual, GameObject? axeVisual,
            Material? sharedMat, int shownSlot)
        {
            if (playerBodyRoot == null) return;
            Transform bodyTr = playerBodyRoot.transform;
            Transform? pelvisPivot = bodyTr.Find("RigIK_PelvisRoot");
            Transform? spinePivot = pelvisPivot != null ? pelvisPivot.Find("RigIK_SpineTorsoPivot") : null;

            Transform waistParent = pelvisPivot != null ? pelvisPivot : bodyTr;
            Transform backParent = spinePivot != null ? spinePivot : bodyTr;

            Vector3 swordLocalPos = pelvisPivot != null ? new Vector3(-0.23f, -0.06f, -0.04f) : new Vector3(-0.26f, 0.72f, -0.05f);
            Vector3 pickaxeLocalPos = pelvisPivot != null ? new Vector3(0.23f, -0.06f, -0.04f) : new Vector3(0.26f, 0.72f, -0.05f);
            Vector3 axeLocalPos = spinePivot != null ? new Vector3(-0.16f, 0.30f, -0.24f) : new Vector3(-0.18f, 1.15f, -0.24f);

            if (_holsteredBeltSwordProxy == null && swordVisual != null)
            {
                _holsteredBeltSwordProxy = CreateHolsterAttachmentProxy(waistParent, "Holster_WaistLeft_Sword", swordVisual, swordLocalPos, Quaternion.Euler(65f, 0f, -12f), sharedMat);
            }
            else if (_holsteredBeltSwordProxy != null && _holsteredBeltSwordProxy.transform.parent != waistParent)
            {
                _holsteredBeltSwordProxy.transform.SetParent(waistParent, false);
                _holsteredBeltSwordProxy.transform.localPosition = swordLocalPos;
                _holsteredBeltSwordProxy.transform.localRotation = Quaternion.Euler(65f, 0f, -12f);
            }

            if (_holsteredBeltPickaxeProxy == null && pickaxeVisual != null)
            {
                _holsteredBeltPickaxeProxy = CreateHolsterAttachmentProxy(waistParent, "Holster_WaistRight_Pickaxe", pickaxeVisual, pickaxeLocalPos, Quaternion.Euler(65f, 0f, 12f), sharedMat);
            }
            else if (_holsteredBeltPickaxeProxy != null && _holsteredBeltPickaxeProxy.transform.parent != waistParent)
            {
                _holsteredBeltPickaxeProxy.transform.SetParent(waistParent, false);
                _holsteredBeltPickaxeProxy.transform.localPosition = pickaxeLocalPos;
                _holsteredBeltPickaxeProxy.transform.localRotation = Quaternion.Euler(65f, 0f, 12f);
            }

            if (_holsteredBackAxeProxy == null && axeVisual != null)
            {
                _holsteredBackAxeProxy = CreateHolsterAttachmentProxy(backParent, "Holster_BackLeft_Axe", axeVisual, axeLocalPos, Quaternion.Euler(0f, 90f, 145f), sharedMat);
            }
            else if (_holsteredBackAxeProxy != null && _holsteredBackAxeProxy.transform.parent != backParent)
            {
                _holsteredBackAxeProxy.transform.SetParent(backParent, false);
                _holsteredBackAxeProxy.transform.localPosition = axeLocalPos;
                _holsteredBackAxeProxy.transform.localRotation = Quaternion.Euler(0f, 90f, 145f);
            }

            bool isFirstPersonCameraClose = playerCamera != null &&
                                            Vector3.Distance(playerCamera.transform.position, bodyTr.position + Vector3.up * 1.45f) < 0.85f;
            ShadowCastingMode targetShadowMode = isFirstPersonCameraClose ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;

            bool showBeltSword = shownSlot != 1 &&
                                 InventoryUi.HasAnySwordInHotbar() &&
                                 HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistLeft_Slot1).InstanceGuid != 0UL;
            if (showBeltSword && _holsteredBeltSwordProxy != null)
            {
                for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
                {
                    ref readonly VisualInventorySlot hs = ref InventoryUi.HotbarSlots[h];
                    if (!hs.IsEmpty && Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(hs.Kind, out CombatWeaponArchetype beltArch))
                    {
                        ApplySwordArchetypeVisualMesh(_holsteredBeltSwordProxy, beltArch, sharedMat, applyCombatScale: false);
                        break;
                    }
                }
            }
            UpdateHolsterProxyVisibilityAndShadow(
                _holsteredBeltSwordProxy,
                showBeltSword,
                targetShadowMode);
            UpdateHolsterProxyVisibilityAndShadow(
                _holsteredBeltPickaxeProxy,
                shownSlot != 2 &&
                InventoryUi.HasItemInHotbar(InventoryItemKind.ToolPickaxe) &&
                HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistRight_Slot2).InstanceGuid != 0UL,
                targetShadowMode);
            UpdateHolsterProxyVisibilityAndShadow(
                _holsteredBackAxeProxy,
                shownSlot != 3 &&
                InventoryUi.HasItemInHotbar(InventoryItemKind.ToolAxe) &&
                HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.BackLeft_Slot3).InstanceGuid != 0UL,
                targetShadowMode);
        }

        private static void UpdateHolsterProxyVisibilityAndShadow(GameObject? proxy, bool visible, ShadowCastingMode shadowMode)
        {
            if (proxy == null) return;
            if (proxy.activeSelf != visible) proxy.SetActive(visible);
            if (visible && proxy.TryGetComponent<MeshRenderer>(out MeshRenderer mr) && mr.shadowCastingMode != shadowMode)
            {
                mr.shadowCastingMode = shadowMode;
            }
        }

        private static GameObject? CreateHolsterAttachmentProxy(
            Transform bodyParent, string proxyName, GameObject sourceVisual, Vector3 localPos, Quaternion localRot, Material? sharedMat)
        {
            MeshFilter? srcMf = sourceVisual.GetComponentInChildren<MeshFilter>();
            if (srcMf == null || srcMf.sharedMesh == null) return null;

            GameObject go = new GameObject(proxyName);
            go.transform.SetParent(bodyParent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = new Vector3(0.78f, 0.78f, 0.78f);
            go.AddComponent<MeshFilter>().sharedMesh = srcMf.sharedMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;
            return go;
        }

        public static string GetActiveSlotWeaponName(int slot) => slot switch
        {
            1 => "1: Celik Uzun Kilic (1.85 kg)",
            2 => "2: Demir Kazma (2.40 kg)",
            3 => "3: Demir Balta (2.10 kg)",
            4 => "4: Elde 3B Insa Blogu / Moloz",
            5 => "5: 4x4x4 Mimari Mikro-Keski",
            6 => "6: Kristal Sivi Matarasi",
            _ => "0: Bos El (Atik Hareket)"
        };

        /// <summary>Ekran altindaki fiziksel Kemer/Sirt Kilifi Hotbar HUD metnini uretir.</summary>
        public string FormatHolsterBarSummary(Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (IsCarryingBrickHod)
            {
                int cap = ShoulderAndBrickHodCarryCore.GetBrickHodMaxCapacity(BrickHodPayload);
                string hodLabel = ShoulderAndBrickHodCarryCore.GetBrickHodPayloadTurkishName(BrickHodPayload);
                return $">> [OMUZDA TUĞLA TEKNESİ (BrickHod): {BrickHodCount}/{cap} {hodLabel} | {BrickHodMassKg:0.0} kg | 1 El Serbest] <<  ([E] Boşalt/İskeleye Koy | [G] Acil Bırak)";
            }
            if (IsCarryingShoulderLog)
            {
                return IsCarryingLongPlanks
                    ? $">> [OMUZDA {ShoulderPlankCount}× UZUN KALAS] <<  ([Q]/[G] ile yere bırak | [Shift+Q] Tutuş)"
                    : ">> [OMUZDA AĞIR KÜTÜK (+32 kg)] <<  ([Q]/[G] ile yere bırak | Silah/Alet Kuşanılamaz)";
            }

            string s0 = ActiveHolsterSlot == 0 ? ">>[0: BOS EL]<<" : "[0: Bos El]";
            string s1 = HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistLeft_Slot1).InstanceGuid == 0UL
                ? "[1: (Yerde)]"
                : (ActiveHolsterSlot == 1 ? ">>[1: KILIC]<<" : "[1: Kilic]");
            string s2 = HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistRight_Slot2).InstanceGuid == 0UL
                ? "[2: (Yerde)]"
                : (ActiveHolsterSlot == 2 ? ">>[2: KAZMA]<<" : "[2: Kazma]");
            string s3 = HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.BackLeft_Slot3).InstanceGuid == 0UL
                ? "[3: (Yerde)]"
                : (ActiveHolsterSlot == 3 ? ">>[3: BALTA]<<" : "[3: Balta]");
            string matName = Stage1MatterCrystalAndMiningController.GetMaterialDisplayName(miningCtrl.SelectedMaterialId);
            string s4 = ActiveHolsterSlot == 4 ? $">>[6-9: {matName}]<<" : $"[4: Keski] [5: Matara] [6-9: {matName}]";
            string drawInfo = HolsterTransitionRemaining > 0.01f ? $" (Cekiliyor: {HolsterTransitionRemaining:0.1}s)" : string.Empty;
            return $"{s0}  {s1}  {s2}  {s3}  {s4}{drawInfo}";
        }

        private void DropCursorHeldItemOutsideMat(
            Transform playerTransform,
            UnityEngine.Camera? cam,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge)
        {
            if (InventoryUi.CursorHeldSlot.IsEmpty) return;

            VisualInventorySlot droppedSlot = InventoryUi.ConsumeCursorHeldItemForDrop(miningCtrl);
            _isClickCarryMode = false;

            SyncDroppedSpecialItemState(in droppedSlot, slotCompletelyEmptied: true, miningCtrl);
            ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
            SpawnDroppedSlotInWorld(in droppedSlot, playerTransform, cam, sharedVoxelMat, combatBridge, miningCtrl);
        }

        private void SyncDroppedSpecialItemState(
            in VisualInventorySlot droppedSlot,
            bool slotCompletelyEmptied,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (droppedSlot.Kind == InventoryItemKind.MetalIngot)
            {
                if (droppedSlot.SubId == 1) CopperIngotCount = Mathf.Max(0, CopperIngotCount - droppedSlot.Count);
                else if (droppedSlot.SubId == 2) IronIngotCount = Mathf.Max(0, IronIngotCount - droppedSlot.Count);
                else if (droppedSlot.SubId == 3) MithrilIngotCount = Mathf.Max(0, MithrilIngotCount - droppedSlot.Count);
            }
            if (!slotCompletelyEmptied) return;

            if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(droppedSlot.Kind) && !HasAnySwordInInventory())
            {
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistLeft_Slot1, default);
                if (ActiveHolsterSlot == 1) ActiveHolsterSlot = 0;
            }
            else if (droppedSlot.Kind == InventoryItemKind.ToolPickaxe && !HasAnyItemOfKindInInventory(InventoryItemKind.ToolPickaxe))
            {
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistRight_Slot2, default);
                if (ActiveHolsterSlot == 2) ActiveHolsterSlot = 0;
            }
            else if (droppedSlot.Kind == InventoryItemKind.ToolAxe && !HasAnyItemOfKindInInventory(InventoryItemKind.ToolAxe))
            {
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.BackLeft_Slot3, default);
                if (ActiveHolsterSlot == 3) ActiveHolsterSlot = 0;
            }
            miningCtrl.IsCrystalActive = false;
        }

        private void RestorePickedUpSpecialItemState(in VisualInventorySlot pickedSlot, UniqueEquipmentInstance eq)
        {
            if (pickedSlot.Kind == InventoryItemKind.MetalIngot)
            {
                if (pickedSlot.SubId == 1) CopperIngotCount += pickedSlot.Count;
                else if (pickedSlot.SubId == 2) IronIngotCount += pickedSlot.Count;
                else if (pickedSlot.SubId == 3) MithrilIngotCount += pickedSlot.Count;
            }
            else if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(pickedSlot.Kind) &&
                     HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistLeft_Slot1).InstanceGuid == 0UL)
            {
                Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(pickedSlot.Kind, out CombatWeaponArchetype pickedArch);
                Stage1DirectionalCombatBridge.GetWeaponStats(pickedArch, out _, out float archMassKg, out _, out _);
                UniqueEquipmentInstance swordEq = eq.InstanceGuid != 0UL
                    ? eq
                    : new UniqueEquipmentInstance { InstanceGuid = 1001UL + (ulong)pickedArch, ArchetypeItemId = (ushort)(101 + (int)pickedArch), MassKg = archMassKg, SharpnessOrHardness01 = 1.0f };
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistLeft_Slot1, swordEq);
            }
            else if (pickedSlot.Kind == InventoryItemKind.ToolPickaxe &&
                     HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.WaistRight_Slot2).InstanceGuid == 0UL)
            {
                UniqueEquipmentInstance pickEq = eq.InstanceGuid != 0UL
                    ? eq
                    : new UniqueEquipmentInstance { InstanceGuid = 1002UL, ArchetypeItemId = 102, MassKg = 2.40f, SharpnessOrHardness01 = 1.0f };
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.WaistRight_Slot2, pickEq);
            }
            else if (pickedSlot.Kind == InventoryItemKind.ToolAxe &&
                     HolsterMachine.GetHolsteredWeapon(HolsterSlotIndex.BackLeft_Slot3).InstanceGuid == 0UL)
            {
                UniqueEquipmentInstance axeEq = eq.InstanceGuid != 0UL
                    ? eq
                    : new UniqueEquipmentInstance { InstanceGuid = 1003UL, ArchetypeItemId = 103, MassKg = 2.10f, SharpnessOrHardness01 = 1.0f };
                HolsterMachine.AssignHolsterSlot(HolsterSlotIndex.BackLeft_Slot3, axeEq);
            }
        }

        private bool HasAnySwordInInventory()
        {
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; i++)
            {
                if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(InventoryUi.HotbarSlots[i].Kind) && InventoryUi.HotbarSlots[i].Count > 0) return true;
            }
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; i++)
            {
                if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(InventoryUi.BackpackSlots[i].Kind) && InventoryUi.BackpackSlots[i].Count > 0) return true;
            }
            return false;
        }

        private bool HasAnyItemOfKindInInventory(InventoryItemKind kind)
        {
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; i++)
            {
                if (InventoryUi.HotbarSlots[i].Kind == kind && InventoryUi.HotbarSlots[i].Count > 0) return true;
            }
            for (int i = 0; i < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; i++)
            {
                if (InventoryUi.BackpackSlots[i].Kind == kind && InventoryUi.BackpackSlots[i].Count > 0) return true;
            }
            return false;
        }

        private void SpawnDroppedSlotInWorld(
            in VisualInventorySlot droppedSlot,
            Transform playerTransform,
            UnityEngine.Camera? cam,
            Material? sharedVoxelMat,
            Stage1DirectionalCombatBridge? combatBridge,
            Stage1MatterCrystalAndMiningController miningCtrl)
        {
            if (droppedSlot.IsEmpty || droppedSlot.Count <= 0) return;

            string displayName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in droppedSlot, combatBridge);
            int seq = _droppedWorldItems.Count;
            GameObject droppedGo = new GameObject($"DroppedWorldItem_{droppedSlot.Kind}_{seq}");

            Vector3 fwd = cam != null
                ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up)
                : Vector3.ProjectOnPlane(playerTransform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.001f) fwd = playerTransform.forward;
            fwd.Normalize();

            float scatterRad = (seq * 37f) * Mathf.Deg2Rad;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 spawnPos = playerTransform.position + Vector3.up * 1.08f + fwd * 0.72f + right * (Mathf.Sin(scatterRad) * 0.18f);
            Vector3 launchVel = fwd * 2.35f + Vector3.up * 1.25f + right * (Mathf.Cos(scatterRad) * 0.35f);

            float groundY = playerTransform.position.y + 0.14f;
            int terrainMask = LayerMask.GetMask("VoxelTerrain");
            int castMask = terrainMask != 0 ? terrainMask : UnityEngine.Physics.DefaultRaycastLayers;
            Vector3 landingProbe = playerTransform.position + fwd * 1.25f + Vector3.up * 1.6f;
            if (UnityEngine.Physics.Raycast(landingProbe, Vector3.down, out RaycastHit hit, 12f, castMask, QueryTriggerInteraction.Ignore))
            {
                groundY = hit.point.y + 0.14f;
            }

            droppedGo.transform.position = spawnPos;
            PhysicalItemArchetype dropPhysArch = droppedSlot.MapToPhysicalArchetype();
            PhysicalItemShapeDna dropDna = droppedSlot.GetEffectiveShapeDna();
            Mesh? catalogDropMesh = PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh(
                (int)droppedSlot.Kind, droppedSlot.SubId, in dropDna, out Vector3 glbNatScale);
            Mesh itemMesh;
            Quaternion flatYawRot;
            if (catalogDropMesh != null)
            {
                itemMesh = catalogDropMesh;
                bool isLongCatalogTool = Stage1VisualHotbarAndInventoryUi.IsSwordKind(droppedSlot.Kind) ||
                                         droppedSlot.Kind == InventoryItemKind.ToolPickaxe ||
                                         droppedSlot.Kind == InventoryItemKind.ToolAxe ||
                                         droppedSlot.Kind == InventoryItemKind.ToolShovel ||
                                         droppedSlot.Kind == InventoryItemKind.IronTampingRod ||
                                         droppedSlot.Kind == InventoryItemKind.WoodenFormworkMallet ||
                                         droppedSlot.Kind == InventoryItemKind.ResonanceCompactionStaff;
                Quaternion restPose = isLongCatalogTool ? Quaternion.Euler(86f, 0f, 0f) : Quaternion.identity;
                flatYawRot = Quaternion.Euler(0f, playerTransform.eulerAngles.y + seq * 23f, 0f) * restPose;
                PhysicalItemArchetype scaleArch = dropPhysArch != PhysicalItemArchetype.None
                    ? dropPhysArch
                    : (PhysicalItemArchetype)ItemVisualCatalogRegistry.GetEntryRef((int)droppedSlot.Kind).FallbackArchetypeId;
                droppedGo.transform.localScale = scaleArch != PhysicalItemArchetype.None
                    ? PhysicalItemMeshFactory.GetWorldGroundScale(scaleArch, glbNatScale)
                    : glbNatScale * ItemVisualCatalogRegistry.GetEntryRef((int)droppedSlot.Kind).WorldScaleMultiplier;
                droppedGo.transform.rotation = flatYawRot;
            }
            else if (dropPhysArch != PhysicalItemArchetype.None && dropPhysArch != PhysicalItemArchetype.ArchitecturalBlock)
            {
                itemMesh = PhysicalItemMeshFactory.GetOrCreateMesh(dropPhysArch, droppedSlot.SubId, in dropDna, out Vector3 naturalScale);
                bool layFlat = dropPhysArch == PhysicalItemArchetype.ToolPrimitiveAxe ||
                               dropPhysArch == PhysicalItemArchetype.ToolPrimitivePickaxe ||
                               dropPhysArch == PhysicalItemArchetype.ToolPrimitiveKnife ||
                               dropPhysArch == PhysicalItemArchetype.ToolPrimitiveHammer ||
                               dropPhysArch == PhysicalItemArchetype.ToolSledgehammerItem ||
                               dropPhysArch == PhysicalItemArchetype.IronTongsItem;
                Quaternion restPose = layFlat ? Quaternion.Euler(86f, 0f, 0f) : Quaternion.identity;
                flatYawRot = Quaternion.Euler(0f, playerTransform.eulerAngles.y + seq * 23f, 0f) * restPose;
                droppedGo.transform.localScale = PhysicalItemMeshFactory.GetWorldGroundScale(dropPhysArch, naturalScale);
                droppedGo.transform.rotation = flatYawRot;
            }
            else
            {
                GetSlot3DPoseAndScale(in droppedSlot, isHotbarSlot: false, out _, out Quaternion baseRot, out Vector3 matScale);
                float worldScaleFactor = droppedSlot.Kind switch
                {
                    _ when Stage1VisualHotbarAndInventoryUi.IsSwordKind(droppedSlot.Kind) => 3.2f,
                    InventoryItemKind.ToolPickaxe or InventoryItemKind.ToolAxe => 3.2f,
                    InventoryItemKind.VoxelBlock => 3.4f,
                    _ => 2.8f
                };
                flatYawRot = Quaternion.Euler(0f, playerTransform.eulerAngles.y + seq * 23f, 0f) * baseRot;
                droppedGo.transform.localScale = matScale * worldScaleFactor;
                droppedGo.transform.rotation = flatYawRot;
                itemMesh = GetOrCreate3DMatMeshForSlot(in droppedSlot);
            }

            var mf = droppedGo.AddComponent<MeshFilter>();
            mf.sharedMesh = itemMesh;
            var mr = droppedGo.AddComponent<MeshRenderer>();
            bool isDroppedForgedSword = Stage1VisualHotbarAndInventoryUi.IsSwordKind(droppedSlot.Kind) &&
                                        !(droppedSlot.Kind == InventoryItemKind.WeaponSword && droppedSlot.SubId == 1);
            Material? dropMat = isDroppedForgedSword
                ? (Stage1DirectionalCombatBridge.ResolveForgedWeaponSteelMaterial(sharedVoxelMat) ?? sharedVoxelMat)
                : sharedVoxelMat;
            if (dropMat != null) mr.sharedMaterial = dropMat;

            // Olceklenmis ve dondurulmus mesh'in gercek alt sinir yuksekligini (BottomClearanceY) ve yatay yaricapini hesapla
            Bounds localB = itemMesh != null ? itemMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            Vector3 scaledExt = Vector3.Scale(localB.extents, droppedGo.transform.localScale);
            Vector3 rUp = flatYawRot * Vector3.up;
            Vector3 rRt = flatYawRot * Vector3.right;
            Vector3 rFw = flatYawRot * Vector3.forward;
            float rotHalfY = Mathf.Abs(rRt.y) * scaledExt.x + Mathf.Abs(rUp.y) * scaledExt.y + Mathf.Abs(rFw.y) * scaledExt.z;
            Vector3 rotCenterOffset = flatYawRot * Vector3.Scale(localB.center, droppedGo.transform.localScale);
            float bottomClearance = Mathf.Max(0.08f, rotHalfY - rotCenterOffset.y + 0.03f);
            float itemRadius = Mathf.Clamp(Mathf.Max(scaledExt.x, scaledExt.z) * 0.65f, 0.06f, 0.30f);

            // Firlatma baslangic noktasi duvarin arkasinda dogmasin diye hemen yatay carpisma kontrolu yap
            if (WorldSurfaceQuery != null)
            {
                Vector3 chestOrigin = playerTransform.position + Vector3.up * 1.08f;
                SysVec3 sPrev = new SysVec3(chestOrigin.x, chestOrigin.y, chestOrigin.z);
                SysVec3 sNext = new SysVec3(spawnPos.x, spawnPos.y, spawnPos.z);
                SysVec3 sVel = new SysVec3(launchVel.x, launchVel.y, launchVel.z);
                if (WorldSurfaceQuery.TryResolveHorizontalItemCollision(sPrev, ref sNext, ref sVel, itemRadius))
                {
                    spawnPos = new Vector3(sNext.X, sNext.Y, sNext.Z);
                    launchVel = new Vector3(sVel.X, sVel.Y, sVel.Z);
                    droppedGo.transform.position = spawnPos;
                }

                float initCeilY = playerTransform.position.y + 1.35f;
                if (WorldSurfaceQuery.TrySampleHighestSupportBelow(
                        new SysVec3(landingProbe.x, playerTransform.position.y + 0.35f, landingProbe.z),
                        initCeilY,
                        itemRadius,
                        out WorldSurfaceHit initHit) && initHit.HasHit)
                {
                    groundY = initHit.SurfaceY + bottomClearance;
                }
                else
                {
                    groundY = playerTransform.position.y - 32f;
                }
            }
            else if (_lastWorldChunks != null &&
                VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                    landingProbe.x, landingProbe.z, playerTransform.position.y, 2.25f, _lastWorldChunks, out float initSurfY, out _))
            {
                groundY = initSurfY + bottomClearance;
            }
            else
            {
                groundY = playerTransform.position.y + bottomClearance;
            }

            UniqueEquipmentInstance eq = default;
            int origSlot = 4;
            if (Stage1VisualHotbarAndInventoryUi.IsSwordKind(droppedSlot.Kind))
            {
                origSlot = 1;
                Stage1VisualHotbarAndInventoryUi.TryMapSwordKindToArchetype(droppedSlot.Kind, out CombatWeaponArchetype dropArch);
                Stage1DirectionalCombatBridge.GetWeaponStats(dropArch, out _, out float dropMassKg, out _, out _);
                eq = new UniqueEquipmentInstance { InstanceGuid = 1001UL + (ulong)dropArch, ArchetypeItemId = (ushort)(101 + (int)dropArch), MassKg = dropMassKg, SharpnessOrHardness01 = 1.0f };
            }
            else if (droppedSlot.Kind == InventoryItemKind.ToolPickaxe)
            {
                origSlot = 2;
                eq = new UniqueEquipmentInstance { InstanceGuid = 1002UL, ArchetypeItemId = 102, MassKg = 2.40f, SharpnessOrHardness01 = 1.0f };
            }
            else if (droppedSlot.Kind == InventoryItemKind.ToolAxe)
            {
                origSlot = 3;
                eq = new UniqueEquipmentInstance { InstanceGuid = 1003UL, ArchetypeItemId = 103, MassKg = 2.10f, SharpnessOrHardness01 = 1.0f };
            }

            _droppedWorldItems.Add(new DroppedWorldItemRecord
            {
                VisualObject = droppedGo,
                SlotData = droppedSlot,
                OriginalSlotIndex = origSlot,
                Equipment = eq,
                Velocity = launchVel,
                RestGroundY = groundY,
                BaseFlatRotation = flatYawRot,
                BottomClearanceY = bottomClearance,
                ItemRadiusM = itemRadius,
                IsSettled = false,
                DisplayName = displayName
            });

            miningCtrl.LastFeedbackText = $"Yere Atildi: {displayName} x{droppedSlot.Count} -> Yaklasip [E] ile geri alabilirsiniz.";
        }

        public void DropSlotIntoWorldDirect(
            in VisualInventorySlot droppedSlot,
            Transform playerTransform,
            UnityEngine.Camera? cam,
            Material? sharedVoxelMat,
            Stage1MatterCrystalAndMiningController miningCtrl,
            IReadOnlyDictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (worldChunks != null) _lastWorldChunks = worldChunks;
            SpawnDroppedSlotInWorld(in droppedSlot, playerTransform, cam, sharedVoxelMat, null, miningCtrl);
        }

        public void StepDroppedItemsForWorld(float dt, IReadOnlyDictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (worldChunks != null) _lastWorldChunks = worldChunks;
            StepDroppedWorldItemsPhysics(dt);
        }

        public bool TryGetLastDroppedItemPose(out Vector3 position, out Quaternion rotation, out bool isSettled)
        {
            if (_droppedWorldItems.Count > 0)
            {
                DroppedWorldItemRecord rec = _droppedWorldItems[_droppedWorldItems.Count - 1];
                if (rec.VisualObject != null)
                {
                    position = rec.VisualObject.transform.position;
                    rotation = rec.VisualObject.transform.rotation;
                    isSettled = rec.IsSettled;
                    return true;
                }
            }
            position = Vector3.zero;
            rotation = Quaternion.identity;
            isSettled = false;
            return false;
        }

        public bool OwnsAnyFlintStone()
        {
            return HasAnyItemOfKindInInventory(InventoryItemKind.FlintStone);
        }

        /// <summary>
        /// Oyuncu yerdeki bir tasa bakip [R] tusuna bastiginda elinde degilse ama kemerinde ([1..9]) veya
        /// cantasinda ([I]) Cakmaktasi varsa otomatik olarak eline ceker ve yontmayi puruzsuz baslatir!
        /// </summary>
        public bool TryAutoEquipFlintForKnapping(
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null)
        {
            if (InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.FlintStone)
            {
                miningCtrl.IsCrystalActive = false;
                return true;
            }

            // 1) Kemerde [1..9] Cakmaktasi varsa dogrudan o yuvayi sec
            for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
            {
                if (InventoryUi.HotbarSlots[h].Kind == InventoryItemKind.FlintStone && InventoryUi.HotbarSlots[h].Count > 0)
                {
                    InventoryUi.SelectHotbarSlot(h);
                    miningCtrl.IsCrystalActive = false;
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    return true;
                }
            }

            // 2) Cantada [I] Cakmaktasi varsa bos bir kemer yuvasina (yoksa secili/son kemer yuvasina takasla) cek ve sec
            for (int b = 0; b < Stage1VisualHotbarAndInventoryUi.BackpackSlotCount; b++)
            {
                if (InventoryUi.BackpackSlots[b].Kind == InventoryItemKind.FlintStone && InventoryUi.BackpackSlots[b].Count > 0)
                {
                    int targetHotbar = -1;
                    for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
                    {
                        if (InventoryUi.HotbarSlots[h].IsEmpty)
                        {
                            targetHotbar = h;
                            break;
                        }
                    }
                    if (targetHotbar < 0)
                    {
                        targetHotbar = InventoryUi.SelectedHotbarIndex >= 0
                            ? InventoryUi.SelectedHotbarIndex
                            : (Stage1VisualHotbarAndInventoryUi.HotbarSlotCount - 1);
                    }

                    VisualInventorySlot prevHotbar = InventoryUi.HotbarSlots[targetHotbar];
                    InventoryUi.HotbarSlots[targetHotbar] = InventoryUi.BackpackSlots[b];
                    InventoryUi.BackpackSlots[b] = prevHotbar;
                    InventoryUi.SelectHotbarSlot(targetHotbar);
                    miningCtrl.IsCrystalActive = false;
                    ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                    return true;
                }
            }

            return false;
        }

        public int FindAimedPlayerDroppedItemIndex(UnityEngine.Camera? cam, Vector3 playerPos, float maxReach = 3.25f)
        {
            if (_droppedWorldItems.Count == 0) return -1;
            Vector3 rayOrigin = cam != null ? cam.transform.position : playerPos + new Vector3(0f, 1.52f, 0f);
            Vector3 rayDir = cam != null ? cam.transform.forward : Vector3.forward;
            if (rayDir.sqrMagnitude < 0.001f) rayDir = Vector3.forward;
            rayDir.Normalize();

            int bestIdx = -1;
            float bestScore = float.MaxValue;
            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                DroppedWorldItemRecord rec = _droppedWorldItems[i];
                if (rec.VisualObject == null) continue;

                Vector3 itemPos = rec.VisualObject.transform.position;
                float distToPlayer = Vector3.Distance(playerPos + new Vector3(0f, 0.85f, 0f), itemPos);
                float distToCam = Vector3.Distance(rayOrigin, itemPos);
                if (distToPlayer > maxReach && distToCam > maxReach + 0.50f) continue;

                Vector3 toItem = itemPos - rayOrigin;
                float along = Vector3.Dot(toItem, rayDir);
                if (along < -0.20f || along > maxReach + 0.60f) continue;

                Vector3 closestOnRay = rayOrigin + rayDir * Mathf.Max(0f, along);
                float perpDist = Vector3.Distance(closestOnRay, itemPos);
                float allowedRadius = distToPlayer <= 1.55f ? 0.78f : 0.62f;
                if (perpDist > allowedRadius) continue;

                float score = perpDist * 2.2f + Mathf.Max(0f, along) * 0.30f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public bool TryGetPlayerDroppedItemLabel(int index, out string label, out int count)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count || _droppedWorldItems[index].VisualObject == null)
            {
                label = string.Empty;
                count = 0;
                return false;
            }
            DroppedWorldItemRecord rec = _droppedWorldItems[index];
            label = rec.DisplayName;
            count = Mathf.Max(1, rec.SlotData.Count);
            return true;
        }

        public bool TryFindAimedPlayerDroppedStone(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            float maxReach,
            out int bestIdx,
            out float bestScore)
        {
            bestIdx = -1;
            bestScore = float.MaxValue;
            if (_droppedWorldItems.Count == 0) return false;

            Vector3 rayOrigin = cam != null ? cam.transform.position : playerPos + new Vector3(0f, 1.52f, 0f);
            Vector3 rayDir = cam != null ? cam.transform.forward : Vector3.forward;
            if (rayDir.sqrMagnitude < 0.001f) rayDir = Vector3.forward;
            rayDir.Normalize();

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                DroppedWorldItemRecord rec = _droppedWorldItems[i];
                if (rec.VisualObject == null) continue;
                if (!Stage1MatterCrystalAndMiningController.IsKnappableStoneItem(rec.SlotData.Kind, rec.SlotData.SubId)) continue;

                Vector3 itemPos = rec.VisualObject.transform.position;
                float distToPlayer = Vector3.Distance(playerPos + new Vector3(0f, 0.85f, 0f), itemPos);
                float distToCam = Vector3.Distance(rayOrigin, itemPos);
                if (distToPlayer > maxReach && distToCam > maxReach + 0.55f) continue;

                Vector3 toItem = itemPos - rayOrigin;
                float along = Vector3.Dot(toItem, rayDir);
                if (along < -0.20f || along > maxReach + 0.65f) continue;

                Vector3 closestOnRay = rayOrigin + rayDir * Mathf.Max(0f, along);
                float perpDist = Vector3.Distance(closestOnRay, itemPos);
                float allowedRadius = distToPlayer <= 1.65f ? 0.85f : 0.72f;
                if (perpDist > allowedRadius) continue;

                float score = perpDist * 2.1f + Mathf.Max(0f, along) * 0.30f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            return bestIdx >= 0;
        }

        public bool TryGetPlayerDroppedStoneInfo(
            int index,
            out Vector3 worldPos,
            out byte matId,
            out PhysicalItemShapeDna dna)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count || _droppedWorldItems[index].VisualObject == null)
            {
                worldPos = Vector3.zero;
                matId = MaterialIdCatalog.Stone;
                dna = default;
                return false;
            }
            DroppedWorldItemRecord rec = _droppedWorldItems[index];
            worldPos = rec.VisualObject.transform.position;
            matId = rec.SlotData.SubId != 0 ? rec.SlotData.SubId : MaterialIdCatalog.Stone;
            dna = rec.SlotData.GetEffectiveShapeDna();
            return true;
        }

        public void SetPlayerDroppedItemVisibility(int index, bool visible)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            GameObject? go = _droppedWorldItems[index].VisualObject;
            if (go != null)
            {
                MeshRenderer? mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = visible;
            }
        }

        public void SavePartialKnappingOnPlayerDroppedStone(int index, PhysicalItemShapeDna updatedDna)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            DroppedWorldItemRecord rec = _droppedWorldItems[index];
            rec.SlotData.ShapeDna = updatedDna;
            if (rec.VisualObject != null)
            {
                MeshRenderer? mr = rec.VisualObject.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = true;
                if ((updatedDna.Flags & PhysicalItemShapeDna.FlagCustomKnapMask) != 0 &&
                    updatedDna.KnapMask64 != 0UL &&
                    updatedDna.KnapMask64 != ulong.MaxValue)
                {
                    MeshFilter? mf = rec.VisualObject.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        byte stoneMat = rec.SlotData.SubId != 0 ? rec.SlotData.SubId : MaterialIdCatalog.Stone;
                        mf.sharedMesh = PhysicalItemMeshFactory.BuildInteractiveKnappingSlabMesh(
                            updatedDna.KnapMask64, 0UL, stoneMat, -1, -1, 0f);
                        rec.VisualObject.transform.localScale = Vector3.one;
                    }
                }
            }
            _droppedWorldItems[index] = rec;
        }

        public void ConsumeOnePlayerDroppedStoneAt(int index)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            DroppedWorldItemRecord rec = _droppedWorldItems[index];
            if (rec.SlotData.Count > 1 && rec.VisualObject != null)
            {
                rec.SlotData.Count -= 1;
                rec.SlotData.ShapeDna = PhysicalItemShapeDna.CreateFromWorldCoord(
                    Mathf.RoundToInt(rec.VisualObject.transform.position.x * 4f),
                    Mathf.RoundToInt(rec.VisualObject.transform.position.y * 4f),
                    Mathf.RoundToInt(rec.VisualObject.transform.position.z * 4f),
                    (uint)(index * 997 + rec.SlotData.Count));
                byte stoneMat = rec.SlotData.SubId != 0 ? rec.SlotData.SubId : MaterialIdCatalog.Stone;
                PhysicalItemShapeDna dna = rec.SlotData.ShapeDna;
                Mesh freshMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                    PhysicalItemArchetype.RoughStone, stoneMat, in dna, out Vector3 natScale);
                MeshFilter? mf = rec.VisualObject.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = freshMesh;
                MeshRenderer? mr = rec.VisualObject.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = true;
                rec.VisualObject.transform.localScale = PhysicalItemMeshFactory.GetWorldGroundScale(PhysicalItemArchetype.RoughStone, natScale);
                _droppedWorldItems[index] = rec;
                return;
            }

            if (rec.VisualObject != null)
            {
                UnityEngine.Object.Destroy(rec.VisualObject);
            }
            _droppedWorldItems.RemoveAt(index);
        }

        private void StepDroppedWorldItemsPhysics(float dt)
        {
            if (_droppedWorldItems.Count == 0 || dt <= 0f) return;

            _settledSupportCheckAccum += dt;
            int curStructGen = WorldSurfaceQuery is UniversalWorldSurfaceResolver resolver
                ? resolver.StructureDirtyGeneration
                : -1;
            bool structureChanged = curStructGen >= 0 && curStructGen != _lastCheckedStructureGen;
            bool shouldRecheckSettled = structureChanged || _settledSupportCheckAccum >= 0.15f;
            if (shouldRecheckSettled)
            {
                _settledSupportCheckAccum = 0f;
                _lastCheckedStructureGen = curStructGen;
            }

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                DroppedWorldItemRecord rec = _droppedWorldItems[i];
                if (rec.VisualObject == null)
                {
                    _droppedWorldItems.RemoveAt(i);
                    continue;
                }

                float clearance = rec.BottomClearanceY > 0.01f ? rec.BottomClearanceY : 0.14f;
                float itemRadius = rec.ItemRadiusM > 0.02f ? rec.ItemRadiusM : 0.12f;

                if (rec.IsSettled)
                {
                    if (shouldRecheckSettled && WorldSurfaceQuery != null)
                    {
                        Vector3 settledPos = rec.VisualObject.transform.position;
                        float bottomY = settledPos.y - clearance;
                        bool hasSup = WorldSurfaceQuery.TrySampleHighestSupportBelow(
                            new SysVec3(settledPos.x, bottomY + 0.04f, settledPos.z),
                            bottomY + 0.25f,
                            itemRadius,
                            out WorldSurfaceHit supHit) && supHit.HasHit;

                        if (!hasSup || supHit.SurfaceY < bottomY - 0.08f)
                        {
                            rec.IsSettled = false;
                            rec.RestGroundY = hasSup ? (supHit.SurfaceY + clearance) : (settledPos.y - 64f);
                            rec.Velocity = new Vector3(0f, -0.15f, 0f);
                            _droppedWorldItems[i] = rec;
                        }
                        else
                        {
                            continue;
                        }
                    }
                    else
                    {
                        continue;
                    }
                }

                rec.Velocity.y -= 9.81f * dt;
                rec.Velocity.x *= Mathf.Max(0f, 1f - 1.35f * dt);
                rec.Velocity.z *= Mathf.Max(0f, 1f - 1.35f * dt);

                Vector3 curPos = rec.VisualObject.transform.position;
                Vector3 nextPos = curPos + rec.Velocity * dt;
                Vector3 surfNormal = Vector3.up;
                bool hasSupportSurface = false;

                if (WorldSurfaceQuery != null)
                {
                    // 1) Yatay carpisma: bina duvarlari, direkler, mobilya ve voksel duvarlarindan ~0.22 sekme ile doner
                    SysVec3 sPrev = new SysVec3(curPos.x, curPos.y, curPos.z);
                    SysVec3 sNext = new SysVec3(nextPos.x, nextPos.y, nextPos.z);
                    SysVec3 sVel = new SysVec3(rec.Velocity.x, rec.Velocity.y, rec.Velocity.z);
                    if (WorldSurfaceQuery.TryResolveHorizontalItemCollision(sPrev, ref sNext, ref sVel, itemRadius))
                    {
                        nextPos = new Vector3(sNext.X, sNext.Y, sNext.Z);
                        rec.Velocity = new Vector3(sVel.X, sVel.Y, sVel.Z);
                    }

                    // 2) Dikey destek yuzeyi: 1./2. kat kalaslari, silindir kirisler, masalar, sandiklar ve arazi
                    float searchCeilY = Mathf.Max(curPos.y, nextPos.y) - clearance + 0.35f;
                    if (WorldSurfaceQuery.TrySampleHighestSupportBelow(
                            new SysVec3(nextPos.x, curPos.y, nextPos.z),
                            searchCeilY,
                            itemRadius,
                            out WorldSurfaceHit hit) && hit.HasHit)
                    {
                        rec.RestGroundY = hit.SurfaceY + clearance;
                        surfNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                        hasSupportSurface = true;
                    }
                }
                else if (_lastWorldChunks != null &&
                    VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                        nextPos.x, nextPos.z, curPos.y, 2.35f, _lastWorldChunks, out float dynSurfY, out Vector3 dynNormal))
                {
                    rec.RestGroundY = dynSurfY + clearance;
                    surfNormal = dynNormal;
                    hasSupportSurface = true;
                }
                else
                {
                    hasSupportSurface = true;
                }

                if (hasSupportSurface && nextPos.y <= rec.RestGroundY)
                {
                    nextPos.y = rec.RestGroundY;
                    if (Mathf.Abs(rec.Velocity.y) > 1.55f)
                    {
                        rec.Velocity.y = -rec.Velocity.y * UniversalWorldSurfaceResolver.DefaultHorizontalRestitution;
                        rec.Velocity.x *= 0.62f;
                        rec.Velocity.z *= 0.62f;
                    }
                    else
                    {
                        rec.Velocity.y = 0f;
                        rec.Velocity.x *= Mathf.Max(0f, 1f - 9.0f * dt);
                        rec.Velocity.z *= Mathf.Max(0f, 1f - 9.0f * dt);
                        if ((rec.Velocity.x * rec.Velocity.x + rec.Velocity.z * rec.Velocity.z) <= 0.06f)
                        {
                            rec.Velocity = Vector3.zero;
                            rec.IsSettled = true;
                        }
                    }

                    if (surfNormal.y >= 0.35f)
                    {
                        Quaternion slopeTilt = Quaternion.FromToRotation(Vector3.up, surfNormal);
                        rec.VisualObject.transform.rotation = slopeTilt * rec.BaseFlatRotation;
                    }
                }
                rec.VisualObject.transform.position = nextPos;
                _droppedWorldItems[i] = rec;
            }
        }
    }
}
#endif

namespace Stratocraft.Character
{
    /// <summary>Boş El (Slot 0 = -1) dahil tam 10 yuvalı fare tekerleği geçiş yardımcısı.</summary>
    public static class Stage1HotbarScrollHelper
    {
        public static int StepHotbarVisualIndex(int currentSelectedHotbarIndex, int dir, int hotbarSlotCount = 9)
        {
            int count = hotbarSlotCount > 0 ? hotbarSlotCount : 9;
            int totalWithEmpty = count + 1; // 0 = Bos El (-1), 1..count = Slot 1..9 (0..8)
            int curVisual = currentSelectedHotbarIndex < 0 ? 0 : (currentSelectedHotbarIndex + 1);
            if (curVisual >= totalWithEmpty) curVisual = totalWithEmpty - 1;
            int step = dir >= 0 ? 1 : -1;
            int nextVisual = (curVisual + step + totalWithEmpty) % totalWithEmpty;
            return nextVisual - 1;
        }
    }
}
