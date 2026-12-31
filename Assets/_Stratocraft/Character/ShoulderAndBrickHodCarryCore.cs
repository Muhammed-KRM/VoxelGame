#nullable enable
using System;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Items;
using CanonicalKind = Stratocraft.Contracts.Items.InventoryItemKind;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    public enum ShoulderTimberKind : byte { None = 0, RoundLog = 1, LongPlankStack = 2, BrickHodCarrier = 3 }

    public enum BrickHodPayloadKind : byte
    {
        None = 0,
        Bricks = 1,        // Maks 12 FiredBrick / AdobeBrick
        Ashlar = 2,        // Maks 3 AshlarBlock
        MortarBuckets = 3  // Maks 2 MortarBucket
    }

    /// <summary>
    /// Saf C# (.NET 10 ve Unity ortak, 0-GC) tekil fiziksel tasima cephesi.
    /// Tum kutuk, kalas, BrickHod, kova, tugla, kasa ve kalip durumu YALNIZCA <see cref="PhysicalCarryState"/>
    /// uzerinden tutulur; cift state / senkronizasyon yamasi YOKTUR.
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
        public const float MaxLadderClimbMassKg = InventoryWeightAndEncumbranceSystem.HeavyBandMaxMassKg;

        public const ushort TraceReasonPickup = 1;
        public const ushort TraceReasonDeposit = 2;
        public const ushort TraceReasonEmergencyDrop = 3;
        public const ushort TraceReasonClear = 4;
        public const ushort TraceReasonBrickHodLoad = 5;
        public const ushort TraceReasonBrickHodWithdraw = 6;
        public const ushort TraceReasonRestore = 7;
        public const ushort TraceReasonBlocked = 8;
        public const ushort TraceReasonSingleDrop = 9;

        private PhysicalCarryState _physicalCarry;
        private float _preferredLogLengthM = 2.4f;
        private float _preferredLogDiameterM = 0.42f;
        private byte _brickHodMaterialOverride;
        private int _traceFrameIndex;

        public readonly float[] ShoulderPlankLengths = new float[MaxShoulderPlankCount];
        public byte ShoulderLogMaterialId { get; set; }
        public byte ShoulderLogTenonEndMask { get; set; }
        public IActionTraceSink? ActionTraceSink { get; set; }

        public void SetTraceFrameIndex(int frameIndex) => _traceFrameIndex = frameIndex;
        public ref PhysicalCarryState PhysicalCarryRef => ref _physicalCarry;
        public PhysicalCarryState PhysicalCarry => _physicalCarry;
        public float EmergencyDropUnlockTimerSec { get; private set; }

        public ShoulderTimberKind CarriedShoulderKind
        {
            get => _physicalCarry.Kind switch
            {
                CarryKind.RoundLog => ShoulderTimberKind.RoundLog,
                CarryKind.TimberBoardStack => ShoulderTimberKind.LongPlankStack,
                CarryKind.BrickHod => ShoulderTimberKind.BrickHodCarrier,
                _ => ShoulderTimberKind.None
            };
            set
            {
                if (value == CarriedShoulderKind) return;
                if (value == ShoulderTimberKind.None)
                {
                    if (_physicalCarry.Kind is CarryKind.RoundLog or CarryKind.TimberBoardStack or CarryKind.BrickHod)
                        ClearPhysicalCarryInternal(TraceReasonClear);
                    return;
                }
                ClearPhysicalCarryInternal(TraceReasonClear);
                if (value == ShoulderTimberKind.RoundLog)
                {
                    _physicalCarry.TryPickupRoundLog(9, Math.Clamp(_preferredLogDiameterM, 0.12f, 0.85f),
                        Math.Clamp(_preferredLogLengthM, 0.50f, 4.50f), Math.Clamp(_preferredLogLengthM * 16.0f, 18.0f, 68.0f),
                        isCreativeMode: true, emitLog: false);
                    EmitCarryTrace(CarryKind.None, _physicalCarry.Kind, (ushort)CanonicalKind.LogDebarked, _physicalCarry.TotalUnitCount, TraceReasonPickup);
                }
                else if (value == ShoulderTimberKind.LongPlankStack)
                {
                    _physicalCarry.TryPickupTimberBoard(9, 0.20f, 0.04f, Math.Clamp(_preferredLogLengthM, 0.50f, 6.0f),
                        11.0f, 0.18f, 2, isCreativeMode: true, emitLog: false);
                    SyncPlankLengthsArrayFromCarry();
                    EmitCarryTrace(CarryKind.None, _physicalCarry.Kind, (ushort)CanonicalKind.TimberPlank, _physicalCarry.TotalUnitCount, TraceReasonPickup);
                }
                else if (value == ShoulderTimberKind.BrickHodCarrier)
                {
                    _physicalCarry.TryPickupBulkOrSingleObject(CarryKind.BrickHod, (ushort)CanonicalKind.BrickHod,
                        count: 1, unitMassKg: EmptyBrickHodMassKg, emitLog: false);
                    EmitCarryTrace(CarryKind.None, _physicalCarry.Kind, (ushort)CanonicalKind.BrickHod, 0, TraceReasonPickup);
                }
            }
        }

        public int ShoulderPlankCount
        {
            get => _physicalCarry.Kind == CarryKind.TimberBoardStack ? Math.Min(MaxShoulderPlankCount, _physicalCarry.TotalUnitCount) : 0;
            set
            {
                int target = Math.Clamp(value, 0, MaxShoulderPlankCount);
                if (target == 0)
                {
                    if (_physicalCarry.Kind == CarryKind.TimberBoardStack)
                    {
                        ClearPhysicalCarryInternal(TraceReasonClear);
                        SyncPlankLengthsArrayFromCarry();
                    }
                    return;
                }
                if (_physicalCarry.Kind != CarryKind.TimberBoardStack) ClearPhysicalCarryInternal(TraceReasonClear);
                int cur = _physicalCarry.Kind == CarryKind.TimberBoardStack ? _physicalCarry.TotalUnitCount : 0;
                while (cur < target)
                {
                    float len = ShoulderPlankLengths[cur] > 0.50f ? ShoulderPlankLengths[cur] : Math.Clamp(_preferredLogLengthM, 1.0f, 5.0f);
                    if (!_physicalCarry.TryPickupTimberBoard(9, 0.20f, 0.04f, len, 11.0f, 0.18f, 2, isCreativeMode: true, emitLog: false)) break;
                    cur = _physicalCarry.TotalUnitCount;
                }
                while (cur > target && _physicalCarry.TryWithdrawLastUnitsWithDetails(1, out _, keepEmptyBrickHod: false, emitLog: false))
                    cur = _physicalCarry.TotalUnitCount;
                SyncPlankLengthsArrayFromCarry();
            }
        }

        public float ShoulderLogExactLengthM
        {
            get => (_physicalCarry.Kind is CarryKind.RoundLog or CarryKind.TimberBoardStack) &&
                   _physicalCarry.TryGetSubEntry(_physicalCarry.SubEntryCount - 1, out PhysicalCarrySubEntry se) &&
                   se.LengthM > 0.05f ? se.LengthM : _preferredLogLengthM;
            set
            {
                _preferredLogLengthM = value;
                if (_physicalCarry.Kind == CarryKind.RoundLog) _physicalCarry.TryUpdatePrimaryGeometry(value, _preferredLogDiameterM);
            }
        }

        public float ShoulderLogDiameterM
        {
            get => _physicalCarry.Kind == CarryKind.RoundLog &&
                   _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) &&
                   se.WidthOrDiameterM > 0.04f ? se.WidthOrDiameterM : _preferredLogDiameterM;
            set
            {
                _preferredLogDiameterM = value;
                if (_physicalCarry.Kind == CarryKind.RoundLog) _physicalCarry.TryUpdatePrimaryGeometry(_preferredLogLengthM, value);
            }
        }

        public BrickHodPayloadKind BrickHodPayload =>
            _physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TotalUnitCount > 0 &&
            _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) &&
            TryMapCanonicalItemIdToBrickHodPayload(se.ItemKindId, out BrickHodPayloadKind pk)
                ? pk : BrickHodPayloadKind.None;

        public int BrickHodCount
        {
            get => _physicalCarry.Kind == CarryKind.BrickHod ? _physicalCarry.TotalUnitCount : 0;
            set
            {
                if (_physicalCarry.Kind != CarryKind.BrickHod) return;
                int cur = _physicalCarry.TotalUnitCount;
                if (value <= 0) ClearBrickHod();
                else if (value < cur) _physicalCarry.TryDepositMatchingUnits(0, cur - value, out _, emitLog: false);
            }
        }

        public ushort BrickHodPrimaryItemKindId =>
            _physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.ItemKindId : (ushort)0;
        public ushort BrickHodPrimarySubId =>
            _physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.SubId : (ushort)0;
        public float BrickHodPrimaryMoisture01 =>
            _physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.Moisture01 : 0f;

        public byte BrickHodMaterialId
        {
            get
            {
                if (_brickHodMaterialOverride != 0) return _brickHodMaterialOverride;
                if (_physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se))
                {
                    if (se.ItemKindId == (ushort)CanonicalKind.AdobeBrick)
                        return se.Moisture01 > 0.08f || se.SubId == 1 ? MaterialIdCatalog.Dirt : MaterialIdCatalog.AdobeBrickBlock;
                    if (se.ItemKindId == (ushort)CanonicalKind.AshlarBlock) return MaterialIdCatalog.CutAshlarStone;
                    if (se.ItemKindId == (ushort)CanonicalKind.MortarBucket) return MaterialIdCatalog.LimeWashPlaster;
                    if (se.ItemKindId == (ushort)CanonicalKind.RoofTile) return MaterialIdCatalog.RoofClayTile;
                }
                return MaterialIdCatalog.FiredClayBrick;
            }
            set => _brickHodMaterialOverride = value;
        }

        public bool IsCarryingRoundLog => _physicalCarry.Kind == CarryKind.RoundLog;
        public bool IsCarryingLongPlanks => _physicalCarry.Kind == CarryKind.TimberBoardStack && _physicalCarry.TotalUnitCount > 0;
        public bool IsCarryingBrickHod => _physicalCarry.Kind == CarryKind.BrickHod && _physicalCarry.TotalUnitCount > 0;
        public bool IsAnyPhysicalCarryActive => _physicalCarry.IsCarrying;
        public bool IsCarryingOneHandBucket => _physicalCarry.Kind == CarryKind.DualBuckets && _physicalCarry.TotalUnitCount == 1;
        public bool IsTwoHandsLockedByCarry => _physicalCarry.IsTwoHandsLocked && !IsCarryingOneHandBucket;
        public bool CanSwitchHotbar => _physicalCarry.CanSwitchHotbar() && EmergencyDropUnlockTimerSec <= 0f;
        public bool CanUseToolsOrWeapons => _physicalCarry.CanUseTools() && EmergencyDropUnlockTimerSec <= 0f;
        public bool CanUseOffHandOrBucketPour => IsCarryingOneHandBucket || CanUseToolsOrWeapons;
        public bool CanOpenMenus => _physicalCarry.CanOpenMenus() || IsCarryingOneHandBucket;
        public bool IsCarryingAnyShoulderCargo => _physicalCarry.IsCarrying;
        public float ShoulderTimberMassKg => IsCarryingShoulderLog ? _physicalCarry.TotalMassKg : 0f;
        public float BrickHodMassKg => IsCarryingBrickHod ? _physicalCarry.TotalMassKg : 0f;
        public float TotalShoulderCargoMassKg => _physicalCarry.TotalMassKg;

        public bool IsCarryingShoulderLog
        {
            get => _physicalCarry.Kind == CarryKind.RoundLog ||
                   (_physicalCarry.Kind == CarryKind.TimberBoardStack && _physicalCarry.TotalUnitCount > 0);
            set
            {
                if (value)
                {
                    if (_physicalCarry.Kind is not (CarryKind.RoundLog or CarryKind.TimberBoardStack))
                        CarriedShoulderKind = ShoulderTimberKind.RoundLog;
                }
                else if (_physicalCarry.Kind is CarryKind.RoundLog or CarryKind.TimberBoardStack)
                {
                    ClearTimberCarry();
                }
            }
        }

        private void EmitCarryTrace(
            CarryKind oldKind, CarryKind newKind, ushort itemKindId, int unitCount, ushort reasonCode,
            ActionTraceOutcome outcome = ActionTraceOutcome.Executed, uint targetEntityId = 0u)
        {
            IActionTraceSink? sink = ActionTraceSink;
            if (sink == null) return;
            ActionTraceEvent evt = ActionTraceEvent.Create(
                ActionTraceCategory.Carry, _traceFrameIndex, targetEntityId, (byte)oldKind, (byte)newKind,
                reasonCode, unitCount, outcome, heldItemKindId: itemKindId,
                heldCount: (ushort)Math.Clamp(unitCount, 0, ushort.MaxValue), carryKindCode: (byte)newKind);
            sink.Record(in evt);
        }

        private void ClearPhysicalCarryInternal(ushort reasonCode)
        {
            CarryKind prev = _physicalCarry.Kind;
            if (prev == CarryKind.None) return;
            ushort prevItem = _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.ItemKindId : (ushort)0;
            int prevUnits = _physicalCarry.TotalUnitCount;
            _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
            EmitCarryTrace(prev, CarryKind.None, prevItem, prevUnits, reasonCode);
        }

        private void SyncPlankLengthsArrayFromCarry()
        {
            Array.Clear(ShoulderPlankLengths, 0, ShoulderPlankLengths.Length);
            if (_physicalCarry.Kind != CarryKind.TimberBoardStack) return;
            int outIdx = 0;
            for (int i = 0; i < _physicalCarry.SubEntryCount && outIdx < MaxShoulderPlankCount; i++)
            {
                if (!_physicalCarry.TryGetSubEntry(i, out PhysicalCarrySubEntry se)) continue;
                float len = se.LengthM > 0.1f ? se.LengthM : 2.0f;
                for (int r = 0; r < Math.Max(1, (int)se.Count) && outIdx < MaxShoulderPlankCount; r++)
                    ShoulderPlankLengths[outIdx++] = len;
            }
        }

        private bool PrepareExclusiveCarrySlot(bool allowReplaceExisting)
        {
            if (allowReplaceExisting) { ClearAllShoulderCargo(); EmergencyDropUnlockTimerSec = 0f; return true; }
            return !IsAnyPhysicalCarryActive;
        }

        public void StepEmergencyDropUnlockTimer(float dtSeconds)
        {
            if (EmergencyDropUnlockTimerSec > 0f && dtSeconds > 0f)
                EmergencyDropUnlockTimerSec = MathF.Max(0f, EmergencyDropUnlockTimerSec - dtSeconds);
        }

        public bool CanRollHeavyLog(float logMassKg, float upslopeAngleDeg, out float rollSpeedMultiplier, out string rejectReason)
            => _physicalCarry.CanRollHeavyLog(logMassKg, upslopeAngleDeg, out rollSpeedMultiplier, out rejectReason);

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
            BrickHodPayloadKind.Bricks => (int)CanonicalKind.FiredBrick,
            BrickHodPayloadKind.Ashlar => (int)CanonicalKind.AshlarBlock,
            BrickHodPayloadKind.MortarBuckets => (int)CanonicalKind.MortarBucket,
            _ => (int)CanonicalKind.Empty
        };

        public static bool TryMapCanonicalItemIdToBrickHodPayload(int canonicalItemId, out BrickHodPayloadKind kind)
        {
            kind = canonicalItemId switch
            {
                (int)CanonicalKind.FiredBrick or (int)CanonicalKind.AdobeBrick => BrickHodPayloadKind.Bricks,
                (int)CanonicalKind.AshlarBlock => BrickHodPayloadKind.Ashlar,
                (int)CanonicalKind.MortarBucket => BrickHodPayloadKind.MortarBuckets,
                _ => BrickHodPayloadKind.None
            };
            return kind != BrickHodPayloadKind.None;
        }

        public static string GetBrickHodPayloadTurkishName(BrickHodPayloadKind kind, ushort itemKindId = 0, float moisture01 = 0f)
        {
            if (itemKindId == (ushort)CanonicalKind.AdobeBrick)
                return moisture01 > 0.08f ? "Islak Kerpiç" : "Kuru Kerpiç";
            if (itemKindId == (ushort)CanonicalKind.RoofTile) return "Kiremit";
            return kind switch
            {
                BrickHodPayloadKind.Bricks => "Pişmiş Tuğla",
                BrickHodPayloadKind.Ashlar => "Kesme Taş",
                BrickHodPayloadKind.MortarBuckets => "Harç Kovası",
                _ => "Boş"
            };
        }

        public void ClearTimberCarry()
        {
            _preferredLogLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            if (_physicalCarry.Kind is CarryKind.RoundLog or CarryKind.TimberBoardStack)
                ClearPhysicalCarryInternal(TraceReasonClear);
            SyncPlankLengthsArrayFromCarry();
        }

        public void ClearBrickHod()
        {
            _brickHodMaterialOverride = 0;
            if (_physicalCarry.Kind == CarryKind.BrickHod) ClearPhysicalCarryInternal(TraceReasonClear);
        }

        public void ClearAllShoulderCargo()
        {
            _preferredLogLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            _brickHodMaterialOverride = 0;
            ClearPhysicalCarryInternal(TraceReasonClear);
            SyncPlankLengthsArrayFromCarry();
        }

        public bool TryPickupPhysicalRoundLog(
            byte woodSpeciesId, byte materialId, float diameterM, float lengthM, float massKg,
            float moisture01 = 0.35f, bool hasTwoPersonHaulerHook = false, bool isCreativeMode = false, bool emitLog = true)
        {
            CarryKind prev = _physicalCarry.Kind;
            if (!_physicalCarry.TryPickupRoundLog(woodSpeciesId, diameterM, lengthM, massKg, moisture01, hasTwoPersonHaulerHook, isCreativeMode, emitLog))
            {
                EmitCarryTrace(prev, prev, (ushort)CanonicalKind.LogDebarked, _physicalCarry.TotalUnitCount, TraceReasonBlocked, ActionTraceOutcome.Blocked);
                return false;
            }
            ShoulderLogMaterialId = materialId;
            _preferredLogLengthM = lengthM;
            _preferredLogDiameterM = diameterM;
            SyncPlankLengthsArrayFromCarry();
            EmitCarryTrace(prev, _physicalCarry.Kind, (ushort)CanonicalKind.LogDebarked, _physicalCarry.TotalUnitCount, TraceReasonPickup);
            return true;
        }

        public bool TryPickupPhysicalTimberBoard(
            byte woodSpeciesId, byte materialId, float widthM, float thicknessM, float lengthM, float unitMassKg,
            float moisture01 = 0.20f, byte millingTier = 2, bool isCreativeMode = false, bool emitLog = true)
        {
            CarryKind prev = _physicalCarry.Kind;
            if (!_physicalCarry.TryPickupTimberBoard(woodSpeciesId, widthM, thicknessM, lengthM, unitMassKg, moisture01, millingTier, isCreativeMode, emitLog))
            {
                EmitCarryTrace(prev, prev, (ushort)CanonicalKind.TimberPlank, _physicalCarry.TotalUnitCount, TraceReasonBlocked, ActionTraceOutcome.Blocked);
                return false;
            }
            ShoulderLogMaterialId = materialId;
            _preferredLogLengthM = MathF.Max(_preferredLogLengthM, lengthM);
            SyncPlankLengthsArrayFromCarry();
            EmitCarryTrace(prev, _physicalCarry.Kind, (ushort)CanonicalKind.TimberPlank, _physicalCarry.TotalUnitCount, TraceReasonPickup);
            return true;
        }

        public bool TryPopPhysicalTimberBoard(out float exactLengthM)
        {
            exactLengthM = 0f;
            if (_physicalCarry.Kind != CarryKind.TimberBoardStack) return false;
            CarryKind prev = _physicalCarry.Kind;
            if (!_physicalCarry.TryWithdrawLastUnitsWithDetails(1, out PhysicalCarrySubEntry removed, keepEmptyBrickHod: false, emitLog: false))
                return false;
            exactLengthM = removed.LengthM > 0.1f ? removed.LengthM : _preferredLogLengthM;
            SyncPlankLengthsArrayFromCarry();
            EmitCarryTrace(prev, _physicalCarry.Kind, (ushort)CanonicalKind.TimberPlank, _physicalCarry.TotalUnitCount, TraceReasonDeposit);
            return true;
        }

        public bool TryPickupPhysicalBulkOrObject(
            CarryKind carryKind, ushort itemKindId, ushort count = 1, float unitMassKg = 0f, ushort subId = 0,
            float moisture01 = 0f, uint compositeOrEntityId = 0, bool hasTwoPersonHaulerHook = false,
            bool isCreativeMode = false, bool emitLog = true)
        {
            CarryKind prev = _physicalCarry.Kind;
            bool ok = _physicalCarry.TryPickupBulkOrSingleObject(
                carryKind, itemKindId, count, unitMassKg, subId, moisture01,
                compositeOrEntityId, hasTwoPersonHaulerHook, isCreativeMode, emitLog);
            EmitCarryTrace(prev, _physicalCarry.Kind, itemKindId, _physicalCarry.TotalUnitCount,
                ok ? TraceReasonPickup : TraceReasonBlocked,
                ok ? ActionTraceOutcome.Executed : ActionTraceOutcome.Blocked, compositeOrEntityId);
            return ok;
        }

        public bool TryPickupPhysicalFullBucket(ushort bucketItemKindId, ushort fluidOrMixSubId, float unitMassKg = 0f, bool emitLog = true)
        {
            CarryKind prev = _physicalCarry.Kind;
            bool ok = _physicalCarry.TryPickupFullBucket(bucketItemKindId, fluidOrMixSubId, unitMassKg, emitLog);
            EmitCarryTrace(prev, _physicalCarry.Kind, bucketItemKindId, _physicalCarry.TotalUnitCount,
                ok ? TraceReasonPickup : TraceReasonBlocked,
                ok ? ActionTraceOutcome.Executed : ActionTraceOutcome.Blocked);
            return ok;
        }

        public void NotifySingleUnitDroppedTrace(CarryKind oldKind, ushort itemKindId)
            => EmitCarryTrace(oldKind, _physicalCarry.Kind, itemKindId, _physicalCarry.TotalUnitCount, TraceReasonSingleDrop);

        public static bool IsBucketCarryItemId(ushort itemKindId, ushort subId = 0) =>
            MasterItemRegistry.IsBucketRaw(itemKindId, subId);

        public bool TryEquipPhysicalCarryAtomically(
            ushort itemKindId, ushort subId = 0, int requestedCount = 1, bool allowReplaceExisting = true, bool isCreativeMode = true)
        {
            if (itemKindId == (ushort)CanonicalKind.Empty) return false;
            int safeReq = Math.Max(1, requestedCount);

            if (IsBucketCarryItemId(itemKindId, subId))
            {
                int bucketGoal = Math.Clamp(safeReq, 1, PhysicalCarryState.MaxDualBuckets);
                if (allowReplaceExisting) { ClearAllShoulderCargo(); EmergencyDropUnlockTimerSec = 0f; }
                else if ((_physicalCarry.IsCarrying && _physicalCarry.Kind != CarryKind.DualBuckets) ||
                         (_physicalCarry.Kind == CarryKind.DualBuckets && _physicalCarry.TotalUnitCount >= PhysicalCarryState.MaxDualBuckets))
                    return false;

                int added = 0;
                for (int i = 0; i < bucketGoal && TryPickupPhysicalFullBucket(itemKindId, subId, 0f, emitLog: false); i++) added++;
                return added > 0;
            }

            if (itemKindId is (ushort)CanonicalKind.FiredBrick or (ushort)CanonicalKind.AdobeBrick or (ushort)CanonicalKind.RoofTile)
            {
                CarryKind targetKind = itemKindId == (ushort)CanonicalKind.RoofTile
                    ? CarryKind.RoofTileStack
                    : (itemKindId == (ushort)CanonicalKind.AdobeBrick && subId == 1 ? CarryKind.GreenBrickStack : CarryKind.BrickStack);
                int maxCap = targetKind == CarryKind.RoofTileStack ? PhysicalCarryState.MaxBareHandRoofTiles : PhysicalCarryState.MaxBareHandBricks;
                int desiredCount = Math.Clamp(safeReq, 1, maxCap);
                bool canTopUp = _physicalCarry.IsCarrying && _physicalCarry.Kind == targetKind &&
                                _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry curEntry) &&
                                curEntry.ItemKindId == itemKindId && curEntry.SubId == subId &&
                                _physicalCarry.TotalUnitCount < maxCap;
                if (allowReplaceExisting)
                {
                    if (canTopUp && safeReq == 1) desiredCount = 1;
                    else { ClearAllShoulderCargo(); EmergencyDropUnlockTimerSec = 0f; }
                }
                else if (_physicalCarry.IsCarrying)
                {
                    if (!canTopUp) return false;
                    desiredCount = Math.Min(desiredCount, maxCap - _physicalCarry.TotalUnitCount);
                }
                return TryPickupPhysicalBulkOrObject(targetKind, itemKindId, (ushort)Math.Max(1, desiredCount),
                    0f, subId, targetKind == CarryKind.GreenBrickStack ? 0.22f : 0f, isCreativeMode: isCreativeMode, emitLog: false);
            }

            if (itemKindId is (ushort)CanonicalKind.AshlarBlock or (ushort)CanonicalKind.SteelHBeamColumn or (ushort)CanonicalKind.SteelXBraceAndDeck)
                return PrepareExclusiveCarrySlot(allowReplaceExisting) &&
                       TryPickupPhysicalBulkOrObject(CarryKind.AshlarBlock, itemKindId, 1, 0f, subId, isCreativeMode: isCreativeMode, emitLog: false);

            if (itemKindId is (ushort)CanonicalKind.LogDebarked or (ushort)CanonicalKind.TimberBeam or (ushort)CanonicalKind.GroovedTimberPost)
                return PrepareExclusiveCarrySlot(allowReplaceExisting) &&
                       TryPickupPhysicalRoundLog(9, subId != 0 ? (byte)subId : MaterialIdCatalog.OakWood, 0.34f, 2.40f, 48.0f, 0.25f, false, isCreativeMode, emitLog: false);

            if (itemKindId is (ushort)CanonicalKind.TimberPlank or (ushort)CanonicalKind.TimberFormworkBoard)
            {
                if ((!IsCarryingLongPlanks || ShoulderPlankCount >= MaxShoulderPlankCount) && !PrepareExclusiveCarrySlot(allowReplaceExisting))
                    return false;
                byte plankMat = subId != 0 ? (byte)subId : MaterialIdCatalog.WoodPlank;
                int boardsToAdd = Math.Clamp(safeReq, 1, MaxShoulderPlankCount - ShoulderPlankCount);
                int addedBoards = 0;
                for (int i = 0; i < boardsToAdd && TryPickupPhysicalTimberBoard(9, plankMat, 0.20f, 0.04f, 2.40f, 11.0f, 0.18f, 2, isCreativeMode, emitLog: false); i++)
                    addedBoards++;
                return addedBoards > 0;
            }

            if (itemKindId == (ushort)CanonicalKind.DoorKit)
                return PrepareExclusiveCarrySlot(allowReplaceExisting) &&
                       TryPickupPhysicalBulkOrObject(CarryKind.CompositeDoor, itemKindId, 1, 28.0f, subId, isCreativeMode: isCreativeMode, emitLog: false);
            if (itemKindId == (ushort)CanonicalKind.BrickHod)
                return PrepareExclusiveCarrySlot(allowReplaceExisting) &&
                       TryPickupPhysicalBulkOrObject(CarryKind.BrickHod, itemKindId, 1, EmptyBrickHodMassKg, subId, isCreativeMode: isCreativeMode, emitLog: false);
            if (itemKindId == (ushort)CanonicalKind.StrawShippingCrate)
                return PrepareExclusiveCarrySlot(allowReplaceExisting) &&
                       TryPickupPhysicalBulkOrObject(CarryKind.ShippingCrate, itemKindId, 1, 4.0f, subId, isCreativeMode: isCreativeMode, emitLog: false);

            return false;
        }

        public PhysicalCarryDropBatch EmergencyDropPhysicalCarry(bool deformWetGreenBrickToClay = false, bool emitLog = true)
        {
            CarryKind prev = _physicalCarry.Kind;
            ushort prevItem = _physicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.ItemKindId : (ushort)0;
            PhysicalCarryDropBatch batch = _physicalCarry.EmergencyDropAll(deformWetGreenBrickToClay, emitLog);
            _preferredLogLengthM = 2.4f;
            ShoulderLogTenonEndMask = 0;
            _brickHodMaterialOverride = 0;
            SyncPlankLengthsArrayFromCarry();
            if (batch.Count > 0)
            {
                EmergencyDropUnlockTimerSec = PhysicalCarryState.EmergencyDropUnlockTransitionSec;
                EmitCarryTrace(prev, CarryKind.None, prevItem, batch.TotalDroppedUnitCount, TraceReasonEmergencyDrop);
            }
            return batch;
        }

        public int WriteActiveCarryStateV5(Span<byte> destination) => _physicalCarry.WriteToSpan(destination);

        public void RestorePhysicalCarryState(in PhysicalCarryState loaded)
        {
            CarryKind prev = _physicalCarry.Kind;
            _brickHodMaterialOverride = 0;
            _physicalCarry = loaded;
            if (loaded.Kind == CarryKind.RoundLog && loaded.TryGetSubEntry(0, out PhysicalCarrySubEntry logEntry))
            {
                _preferredLogLengthM = logEntry.LengthM > 0.1f ? logEntry.LengthM : 2.4f;
                _preferredLogDiameterM = logEntry.WidthOrDiameterM > 0.05f ? logEntry.WidthOrDiameterM : 0.42f;
            }
            SyncPlankLengthsArrayFromCarry();
            ushort item = loaded.TryGetSubEntry(0, out PhysicalCarrySubEntry se) ? se.ItemKindId : (ushort)0;
            EmitCarryTrace(prev, loaded.Kind, item, loaded.TotalUnitCount, TraceReasonRestore);
        }

        public bool TryReadActiveCarryStateV5(ReadOnlySpan<byte> source)
        {
            if (!PhysicalCarryState.TryReadFromSpan(source, out PhysicalCarryState loaded)) return false;
            RestorePhysicalCarryState(in loaded);
            return true;
        }

        public bool TryLoadBrickHodItem(
            ushort canonicalItemId, int amount, out int loadedCount, out string feedback,
            ushort subId = 0, float moisture01 = 0f, byte materialId = 0)
        {
            loadedCount = 0;
            feedback = string.Empty;
            if (!TryMapCanonicalItemIdToBrickHodPayload(canonicalItemId, out BrickHodPayloadKind payloadKind) || amount <= 0)
            {
                feedback = "⚠️ Tuğla Teknesine (BrickHod) yüklemek için geçerli malzeme gerekir (Tuğla/Kerpiç/Kesme Taş/Harç Kovası).";
                return false;
            }
            if (_physicalCarry.IsCarrying && _physicalCarry.Kind != CarryKind.BrickHod)
            {
                EmitCarryTrace(_physicalCarry.Kind, _physicalCarry.Kind, canonicalItemId, _physicalCarry.TotalUnitCount, TraceReasonBlocked, ActionTraceOutcome.Blocked);
                feedback = "⚠️ İki elin fiziksel yükle doluyken BrickHod yüklenemez — önce [G] ile bırakın.";
                return false;
            }
            if (IsCarryingBrickHod && BrickHodPayload != payloadKind)
            {
                EmitCarryTrace(_physicalCarry.Kind, _physicalCarry.Kind, canonicalItemId, _physicalCarry.TotalUnitCount, TraceReasonBlocked, ActionTraceOutcome.Blocked);
                feedback = $"⚠️ Tuğla Teknesinde zaten {GetBrickHodPayloadTurkishName(BrickHodPayload, BrickHodPrimaryItemKindId, BrickHodPrimaryMoisture01)} var — farklı malzeme karıştırılamaz!";
                return false;
            }

            int cap = GetBrickHodMaxCapacity(payloadKind);
            int free = Math.Max(0, cap - BrickHodCount);
            if (free <= 0)
            {
                feedback = $"⚠️ Tuğla Teknesi (BrickHod) dolu ({BrickHodCount}/{cap} {GetBrickHodPayloadTurkishName(payloadKind, canonicalItemId, moisture01)})!";
                return false;
            }

            int tryLoad = Math.Min(free, amount);
            CarryKind prev = _physicalCarry.Kind;
            float unitKg = GetBrickHodUnitMassKg(payloadKind);
            bool ok = _physicalCarry.Kind != CarryKind.BrickHod
                ? _physicalCarry.TryPickupBulkOrSingleObject(CarryKind.BrickHod, canonicalItemId, (ushort)tryLoad, unitKg, subId, moisture01, emitLog: false)
                : _physicalCarry.TryLoadIntoBrickHod(canonicalItemId, (ushort)tryLoad, unitKg, subId, moisture01, emitLog: false);
            if (!ok)
            {
                EmitCarryTrace(prev, _physicalCarry.Kind, canonicalItemId, _physicalCarry.TotalUnitCount, TraceReasonBlocked, ActionTraceOutcome.Blocked);
                feedback = "⚠️ Tuğla Teknesi (BrickHod) farklı malzeme alt-yuvaları dolu (maks 3 ayrı grup)!";
                return false;
            }

            loadedCount = tryLoad;
            if (materialId != 0) _brickHodMaterialOverride = materialId;
            EmitCarryTrace(prev, _physicalCarry.Kind, canonicalItemId, _physicalCarry.TotalUnitCount, TraceReasonBrickHodLoad);
            feedback = $"🧱 Omuz Tuğla Teknesi (BrickHod): +{loadedCount}× {GetBrickHodPayloadTurkishName(payloadKind, canonicalItemId, moisture01)} yüklendi ({BrickHodCount}/{cap} | {BrickHodMassKg:0.0} kg | 1 el merdiven için serbest!).";
            return true;
        }

        public bool TryLoadBrickHod(
            BrickHodPayloadKind payloadKind, int amount, out int loadedCount, out string feedback,
            byte materialId = 0, ushort explicitItemKindId = 0, ushort subId = 0, float moisture01 = 0f)
        {
            ushort resolvedItemId = explicitItemKindId != 0
                ? explicitItemKindId
                : (payloadKind == BrickHodPayloadKind.Bricks &&
                   materialId is MaterialIdCatalog.AdobeBrickBlock or MaterialIdCatalog.CobMudBrick or MaterialIdCatalog.Clay or MaterialIdCatalog.Dirt
                    ? (ushort)CanonicalKind.AdobeBrick
                    : (ushort)MapBrickHodPayloadToCanonicalItemId(payloadKind));
            return TryLoadBrickHodItem(resolvedItemId, amount, out loadedCount, out feedback, subId, moisture01, materialId);
        }

        public bool TryWithdrawFromBrickHodItem(
            int amount, out ushort withdrawnItemKindId, out ushort withdrawnSubId, out float withdrawnMoisture01, out int withdrawnCount)
        {
            withdrawnItemKindId = 0; withdrawnSubId = 0; withdrawnMoisture01 = 0f; withdrawnCount = 0;
            if (!IsCarryingBrickHod || amount <= 0) return false;
            CarryKind prev = _physicalCarry.Kind;
            if (!_physicalCarry.TryWithdrawLastUnitsWithDetails(amount, out PhysicalCarrySubEntry entry, keepEmptyBrickHod: false, emitLog: false))
                return false;
            withdrawnItemKindId = entry.ItemKindId;
            withdrawnSubId = entry.SubId;
            withdrawnMoisture01 = entry.Moisture01;
            withdrawnCount = entry.Count;
            if (_physicalCarry.TotalUnitCount <= 0) ClearBrickHod();
            EmitCarryTrace(prev, _physicalCarry.Kind, withdrawnItemKindId, _physicalCarry.TotalUnitCount, TraceReasonBrickHodWithdraw);
            return withdrawnCount > 0;
        }

        public bool TryWithdrawFromBrickHod(int amount, out BrickHodPayloadKind withdrawnKind, out int withdrawnCount)
        {
            withdrawnKind = BrickHodPayloadKind.None; withdrawnCount = 0;
            if (!IsCarryingBrickHod || amount <= 0) return false;
            int remaining = amount, totalTaken = 0;
            BrickHodPayloadKind firstKind = BrickHodPayload;
            while (remaining > 0 && TryWithdrawFromBrickHodItem(remaining, out ushort itemId, out _, out _, out int taken) && taken > 0)
            {
                if (firstKind == BrickHodPayloadKind.None) TryMapCanonicalItemIdToBrickHodPayload(itemId, out firstKind);
                totalTaken += taken; remaining -= taken;
            }
            withdrawnKind = firstKind; withdrawnCount = totalTaken;
            return totalTaken > 0;
        }

        public static bool IsActiveHandsSingleOrFreeForLadderPure(int activeItemKindId, byte activeItemSubId, int activeItemCount)
        {
            if (activeItemKindId <= 0 || activeItemCount <= 0 || activeItemKindId == (int)CanonicalKind.BrickHod) return true;
            if ((activeItemKindId == (int)CanonicalKind.ToolFluidBucket && activeItemSubId != 0) ||
                activeItemKindId is (int)CanonicalKind.ToolFluidCauldron or (int)CanonicalKind.WeaponGreatsword)
                return false;
            if (InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(activeItemKindId, activeItemSubId, out ItemCarrySpec spec))
            {
                if (spec.CarryTier == CarryTier.ExternalWorldOnly) return false;
                if (spec.CarryTier == CarryTier.HandsAndArms &&
                    (spec.UnitMassKg >= 10.0f ||
                     activeItemKindId is (int)CanonicalKind.TimberFormworkBoard or (int)CanonicalKind.WoodenArchCentering or (int)CanonicalKind.SlidingEarthFormwork))
                    return false;
            }
            return true;
        }

        public bool CanClimbVerticalLadderWithCurrentLoad(
            bool isCreativeMode, float totalCarriedMassKg, bool isActiveHandsSingleOrFreeForLadder, out string blockReason)
        {
            if (isCreativeMode) { blockReason = string.Empty; return true; }
            if (IsCarryingRoundLog) { blockReason = "🪜 Omuzda ağır kütük varken dik merdivene tırmanılamaz! ([G] Acil Bırak)"; return false; }
            if (IsCarryingLongPlanks) { blockReason = "🪜 Omuzda uzun kalas destesi varken dik merdivene tırmanılamaz! ([G] Acil Bırak)"; return false; }
            if (_physicalCarry.IsTwoHandsLocked) { blockReason = $"🪜 İki elin dolu ({_physicalCarry.Kind}) — dik merdivene tırmanılamaz! BrickHod veya Vinç kullanın ([G] Acil Bırak)"; return false; }
            if (!isActiveHandsSingleOrFreeForLadder) { blockReason = "🪜 İki elle taşınan ağır yük/kova/taş ile dik merdivene tırmanılamaz (3-nokta teması gerekir)! ([G] Acil Bırak)"; return false; }
            if (totalCarriedMassKg > MaxLadderClimbMassKg ||
                (_physicalCarry.IsCarrying && !_physicalCarry.CanClimbLadder(MathF.Max(0f, totalCarriedMassKg - _physicalCarry.TotalMassKg), isCreativeMode)))
            {
                blockReason = "🪜 Toplam ağırlık 60 kg sınırını aşıyor (Aşırı Yük) — dik merdivene tırmanılamaz! ([G] Acil Bırak)";
                return false;
            }
            blockReason = string.Empty;
            return true;
        }

        public int DropAllCarriedLoadsToWorld(
            SysVec3 dropOrigin, out string dropSummary, out bool wasHoldingHeavyLoad,
            bool includeActiveTwoHandSlot = false, int activeTwoHandItemKindId = 0, int activeTwoHandItemCount = 0)
        {
            int droppedTotal = 0;
            wasHoldingHeavyLoad = false;
            string summary = string.Empty;

            if (IsCarryingRoundLog) { droppedTotal += 1; wasHoldingHeavyLoad = true; summary = $"RoundLog({ShoulderLogExactLengthM:F2}m)"; ClearTimberCarry(); }
            else if (IsCarryingLongPlanks) { int p = ShoulderPlankCount; droppedTotal += p; wasHoldingHeavyLoad = true; summary = $"LongPlanks(x{p})"; ClearTimberCarry(); }
            else if (IsCarryingBrickHod) { BrickHodPayloadKind hk = BrickHodPayload; int hc = BrickHodCount; droppedTotal += hc; wasHoldingHeavyLoad = true; summary = $"BrickHod({hk}x{hc})"; ClearBrickHod(); }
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
                RevisionDiagnosticLogger.LogEvent(LogTagDrop, nameof(DropAllCarriedLoadsToWorld),
                    $"action=DropAll count={droppedTotal} heavy={wasHoldingHeavyLoad} items={dropSummary} pos=({dropOrigin.X:F2},{dropOrigin.Y:F2},{dropOrigin.Z:F2})");
            }
            return droppedTotal;
        }
    }
}
