#nullable enable
using System;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Logging;
using Stratocraft.Items;
using CanonicalKind = Stratocraft.Contracts.Items.InventoryItemKind;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// Faz U2 (DOK1 IP-5 §5.1–§5.4 &amp; DOK4 §3): Evrensel envantersiz fiziksel tasima turleri.
    /// </summary>
    public enum CarryKind : byte
    {
        None = 0,
        RoundLog = 1,
        TimberBoardStack = 2,
        BrickStack = 3,
        GreenBrickStack = 4,
        HackBoard = 5,
        AshlarBlock = 6,
        RoofTileStack = 7,
        DualBuckets = 8,
        CementSack = 9,
        GlassPane = 10,
        BrickHod = 11,
        EmptyPallet = 12,
        CompositeDoor = 13,
        FurnitureObj = 14,
        MoldCrate = 15,
        ShippingCrate = 16
    }

    /// <summary>
    /// Faz U2 (DOK1 U5-9): Karisik tur/kesit ahsap kalas, cift kova veya Hod icerigi icin 0-GC alt-girdi kaydi.
    /// <see cref="WoodSpeciesId"/> byte olarak tutulur; Willow..Palm (0..13+) genislemesiyle tam uyumludur.
    /// </summary>
    public struct PhysicalCarrySubEntry : IEquatable<PhysicalCarrySubEntry>
    {
        public ushort ItemKindId;
        public ushort SubId;
        public byte WoodSpeciesId;
        public byte MillingTier;
        public ushort Count;
        public float WidthOrDiameterM;
        public float ThicknessM;
        public float LengthM;
        public float Moisture01;
        public float UnitMassKg;
        public uint CompositeOrEntityId;

        public readonly float TotalEntryMassKg => Count > 0 && UnitMassKg > 0f ? UnitMassKg * Count : 0f;

        public readonly bool MatchesStackKey(
            ushort itemKindId,
            ushort subId,
            byte woodSpeciesId,
            byte millingTier,
            float widthOrDiameterM,
            float thicknessM,
            float lengthM)
        {
            return ItemKindId == itemKindId &&
                   SubId == subId &&
                   WoodSpeciesId == woodSpeciesId &&
                   MillingTier == millingTier &&
                   MathF.Abs(WidthOrDiameterM - widthOrDiameterM) <= 1e-4f &&
                   MathF.Abs(ThicknessM - thicknessM) <= 1e-4f &&
                   MathF.Abs(LengthM - lengthM) <= 1e-4f;
        }

        public readonly bool Equals(PhysicalCarrySubEntry other)
        {
            return ItemKindId == other.ItemKindId &&
                   SubId == other.SubId &&
                   WoodSpeciesId == other.WoodSpeciesId &&
                   MillingTier == other.MillingTier &&
                   Count == other.Count &&
                   MathF.Abs(WidthOrDiameterM - other.WidthOrDiameterM) <= 1e-5f &&
                   MathF.Abs(ThicknessM - other.ThicknessM) <= 1e-5f &&
                   MathF.Abs(LengthM - other.LengthM) <= 1e-5f &&
                   MathF.Abs(Moisture01 - other.Moisture01) <= 1e-5f &&
                   MathF.Abs(UnitMassKg - other.UnitMassKg) <= 1e-4f &&
                   CompositeOrEntityId == other.CompositeOrEntityId;
        }

        public override readonly bool Equals(object? obj)
        {
            return obj is PhysicalCarrySubEntry other && Equals(other);
        }

        public override readonly int GetHashCode()
        {
            return HashCode.Combine(ItemKindId, SubId, WoodSpeciesId, MillingTier, Count, CompositeOrEntityId);
        }
    }

    /// <summary>
    /// [G] Acil birakma veya [F4] Yaratici moddan cikis sirasinda yere/palete fiziksel olarak birakilan kayit (0 silinme!).
    /// </summary>
    public readonly struct PhysicalCarryDropItem
    {
        public readonly CarryKind SourceKind;
        public readonly PhysicalCarrySubEntry Entry;
        public readonly bool DegradedToClayLump;

        public PhysicalCarryDropItem(CarryKind sourceKind, in PhysicalCarrySubEntry entry, bool degradedToClayLump = false)
        {
            SourceKind = sourceKind;
            Entry = entry;
            DegradedToClayLump = degradedToClayLump;
        }
    }

    /// <summary>
    /// [G] <see cref="PhysicalCarryState.EmergencyDropAll"/> sonucunda en fazla 4 fiziksel parcayi (3 alt-girdi + tasiyici Hod/HackBoard)
    /// 0-GC yigin ustunde donduren sabit paket.
    /// </summary>
    public struct PhysicalCarryDropBatch
    {
        public int Count;
        public PhysicalCarryDropItem Item0;
        public PhysicalCarryDropItem Item1;
        public PhysicalCarryDropItem Item2;
        public PhysicalCarryDropItem Item3;

        public readonly PhysicalCarryDropItem this[int index] => index switch
        {
            0 => Item0,
            1 => Item1,
            2 => Item2,
            3 => Item3,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public readonly int TotalDroppedUnitCount
        {
            get
            {
                int total = 0;
                if (Count > 0) total += Item0.Entry.Count;
                if (Count > 1) total += Item1.Entry.Count;
                if (Count > 2) total += Item2.Entry.Count;
                if (Count > 3) total += Item3.Entry.Count;
                return total;
            }
        }

        internal void Push(in PhysicalCarryDropItem item)
        {
            switch (Count)
            {
                case 0: Item0 = item; Count = 1; break;
                case 1: Item1 = item; Count = 2; break;
                case 2: Item2 = item; Count = 3; break;
                case 3: Item3 = item; Count = 4; break;
            }
        }
    }

    /// <summary>
    /// [F4] Yaratici moddan Survival moduna geciste canta/hotbar yuvalarini 0-GC taramak icin hafif yuva gorunumu.
    /// </summary>
    public struct InventorySlotCarryView
    {
        public int ItemKindId;
        public int SubId;
        public int Count;
        public bool IsHotbar;

        public InventorySlotCarryView(int itemKindId, int subId, int count, bool isHotbar)
        {
            ItemKindId = itemKindId;
            SubId = subId;
            Count = count;
            IsHotbar = isHotbar;
        }
    }

    /// <summary>
    /// Faz U2 (DOK1 IP-5 &amp; DOK4 §3): Merkezi 0-GC iki-el kilidi ve fiziksel kucak/omuz tasima durum makinesi.
    /// - En fazla 3 karisik alt-girdi (<see cref="MaxSubEntries"/>) ile farkli agac turu/kesitte kalas veya cift kova tasima.
    /// - <see cref="CarryKind.BrickHod"/> ozel tek-el merdiven istisnasi (<see cref="CanClimbLadder"/> = true, alet/menu kilitli).
    /// - [G] <see cref="EmergencyDropAll"/> ile sifir veri kaybiyla aninda elleri bosaltma.
    /// - [F4] -> Survival gecisinde <see cref="CreativeExitDropList(Span{InventorySlotCarryView}, Span{PhysicalCarryDropItem}, bool)"/> ile gecersiz B/C esyalarini silmeden yere birakma.
    /// </summary>
    public struct PhysicalCarryState
    {
        public const string LogTag = "[U2-CARRY]";
        public const int MaxSubEntries = 3;
        public const byte BinarySerializationVersion = 5;
        public const int BinarySerializedSizeBytes = 104;

        public const float EmergencyDropUnlockTransitionSec = 0.10f;
        public const float MaxSoloShoulderLogMassKg = 125.0f;
        public const float MaxStandardShoulderLogLengthM = 2.50f;
        public const float MaxLightShoulderLogLengthM = 4.50f;
        public const float MaxLightLongLogMassKg = 85.0f;
        public const float MaxTwoPersonHookMassKg = 260.0f;
        public const float MaxTwoPersonHookLogLengthM = 7.50f;
        public const float MaxTimberBoardStackMassKg = 85.0f;
        public const int MaxTimberBoardStackUnits = 3;
        public const int MaxBareHandBricks = 4;
        public const int MaxBareHandRoofTiles = 4;
        public const int MaxDualBuckets = 2;
        public const int MaxBrickHodBricks = 12;
        public const int MaxBrickHodTiles = 10;
        public const int MaxBrickHodAshlar = 3;
        public const float BrickHodTareMassKg = 3.50f;
        public const float HackBoardTareMassKg = 1.80f;
        public const float EmptyPalletMassKg = 18.0f;
        public const float MaxGroundRollLogMassKg = 1800.0f;
        public const float MaxGroundRollUpslopeDeg = 12.0f;
        public const float HeavyLogRollSpeedMultiplier = 0.20f;

        private CarryKind _kind;
        private byte _subEntryCount;
        private float _carrierTareMassKg;
        private PhysicalCarrySubEntry _entry0;
        private PhysicalCarrySubEntry _entry1;
        private PhysicalCarrySubEntry _entry2;

        public readonly CarryKind Kind => _kind;
        public readonly int SubEntryCount => _subEntryCount;
        public readonly float CarrierTareMassKg => _carrierTareMassKg;
        public readonly bool IsCarrying => _kind != CarryKind.None;

        /// <summary>
        /// Her iki elin de fiziksel yukle dolu olup olmadigi.
        /// <see cref="CarryKind.BrickHod"/> omuzda tek elle dengelendigi icin 1 eli merdiven basamaklari icin serbest birakir.
        /// </summary>
        public readonly bool IsTwoHandsLocked => _kind != CarryKind.None && _kind != CarryKind.BrickHod;

        /// <summary>
        /// Hotbar gecisi, el aletleri ve menuleri kilitleyen genel fiziksel yuk aktiflik bayragi (BrickHod dahil).
        /// </summary>
        public readonly bool IsHandsOrShoulderLocked => _kind != CarryKind.None;

        public readonly int TotalUnitCount
        {
            get
            {
                int sum = 0;
                if (_subEntryCount > 0) sum += _entry0.Count;
                if (_subEntryCount > 1) sum += _entry1.Count;
                if (_subEntryCount > 2) sum += _entry2.Count;
                return sum;
            }
        }

        public readonly float TotalMassKg
        {
            get
            {
                if (_kind == CarryKind.None)
                    return 0f;

                float total = _carrierTareMassKg > 0f ? _carrierTareMassKg : 0f;
                if (_subEntryCount > 0) total += _entry0.TotalEntryMassKg;
                if (_subEntryCount > 1) total += _entry1.TotalEntryMassKg;
                if (_subEntryCount > 2) total += _entry2.TotalEntryMassKg;
                return total;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanOpenMenus()
        {
            return _kind == CarryKind.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanUseTools()
        {
            return _kind == CarryKind.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanSwitchHotbar()
        {
            return _kind == CarryKind.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanOperateDoorHandleOrBolt()
        {
            return _kind == CarryKind.None || _kind == CarryKind.BrickHod;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanBodyNudgeUnboltedDoor()
        {
            return true;
        }

        /// <summary>
        /// DOK1 §5.1–§5.2: Iki el doluyken merdiven tirmanilamaz; yalnizca eller bosken veya
        /// <see cref="CarryKind.BrickHod"/> tek-el omuz istisnasinda (toplam kutle &lt;= 60 kg ise) tirmanilabilir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanClimbLadder(float additionalBackpackMassKg = 0f, bool isCreativeMode = false)
        {
            if (isCreativeMode)
                return true;

            if (_kind != CarryKind.None && _kind != CarryKind.BrickHod)
                return false;

            float safeBag = additionalBackpackMassKg > 0f && !float.IsNaN(additionalBackpackMassKg)
                ? additionalBackpackMassKg
                : 0f;
            float combinedMass = TotalMassKg + safeBag;
            return combinedMass <= InventoryWeightAndEncumbranceSystem.HeavyBandMaxMassKg + 1e-4f;
        }

        /// <summary>
        /// DOK1 §5.4 U5-10: Omuza alinamayacak kadar agir (or. 950 kg yas Mese) kutugun yerde yuvarlanip yuvarlanamayacagi.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool CanRollHeavyLog()
        {
            return _kind == CarryKind.None;
        }

        public readonly bool CanRollHeavyLog(
            float logMassKg,
            float upslopeAngleDeg,
            out float rollSpeedMultiplier,
            out string rejectReason)
        {
            rollSpeedMultiplier = 0f;
            if (_kind != CarryKind.None)
            {
                rejectReason = "Eller dolu iken yerde agir kutuk yuvarlanamaz; once [G] ile eldeki yuku birakin.";
                return false;
            }

            if (logMassKg <= 0f || float.IsNaN(logMassKg))
            {
                rejectReason = "Gecersiz kutuk kutlesi.";
                return false;
            }

            if (logMassKg > MaxGroundRollLogMassKg)
            {
                rejectReason = "Kutuk tek basina yerde yuvarlanamayacak kadar dev; once baltayla bolun.";
                return false;
            }

            if (upslopeAngleDeg > MaxGroundRollUpslopeDeg)
            {
                rejectReason = "Yokus yukari agir kutuk yuvarlanamaz! Bolun veya LogAndSteelCart kullanin.";
                return false;
            }

            rollSpeedMultiplier = HeavyLogRollSpeedMultiplier;
            rejectReason = string.Empty;
            return true;
        }

        public readonly bool TryGetSubEntry(int index, out PhysicalCarrySubEntry entry)
        {
            if ((uint)index >= (uint)_subEntryCount)
            {
                entry = default;
                return false;
            }

            entry = index switch
            {
                0 => _entry0,
                1 => _entry1,
                _ => _entry2
            };
            return true;
        }

        public readonly int CopySubEntries(Span<PhysicalCarrySubEntry> destination)
        {
            int toCopy = Math.Min(_subEntryCount, destination.Length);
            if (toCopy > 0) destination[0] = _entry0;
            if (toCopy > 1) destination[1] = _entry1;
            if (toCopy > 2) destination[2] = _entry2;
            return toCopy;
        }

        /// <summary>
        /// DOK1 §1.3 &amp; §5.2: Yuvarlak kutuk omuzlama (tek kisi &lt;=125 kg ve &lt;=2.5m; hafif &lt;=85 kg ise &lt;=4.5m; 2 kisilik kanca veya [F4] genisletmeli).
        /// </summary>
        public bool TryPickupRoundLog(
            byte woodSpeciesId,
            float diameterM,
            float lengthM,
            float massKg,
            float moisture01 = 0.35f,
            bool hasTwoPersonHaulerHook = false,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (_kind != CarryKind.None)
            {
                LogBlockedIfNeeded(emitLog, "HandsAlreadyLocked", CarryKind.RoundLog, massKg);
                return false;
            }

            if (diameterM <= 0.04f || lengthM <= 0.10f || massKg <= 0f || float.IsNaN(massKg))
            {
                LogBlockedIfNeeded(emitLog, "InvalidLogGeometry", CarryKind.RoundLog, massKg);
                return false;
            }

            if (!isCreativeMode)
            {
                float maxMass = hasTwoPersonHaulerHook ? MaxTwoPersonHookMassKg : MaxSoloShoulderLogMassKg;
                float maxLen = hasTwoPersonHaulerHook
                    ? MaxTwoPersonHookLogLengthM
                    : (massKg <= MaxLightLongLogMassKg ? MaxLightShoulderLogLengthM : MaxStandardShoulderLogLengthM);

                if (massKg > maxMass + 1e-3f)
                {
                    LogBlockedIfNeeded(emitLog, "LogMassExceedsShoulderLimit", CarryKind.RoundLog, massKg);
                    return false;
                }

                if (lengthM > maxLen + 1e-3f)
                {
                    LogBlockedIfNeeded(emitLog, "LogLengthExceedsShoulderLimit", CarryKind.RoundLog, massKg);
                    return false;
                }
            }

            _kind = CarryKind.RoundLog;
            _carrierTareMassKg = 0f;
            _subEntryCount = 1;
            _entry0 = new PhysicalCarrySubEntry
            {
                ItemKindId = (ushort)CanonicalKind.LogDebarked,
                SubId = woodSpeciesId,
                WoodSpeciesId = woodSpeciesId,
                MillingTier = 0,
                Count = 1,
                WidthOrDiameterM = diameterM,
                ThicknessM = diameterM,
                LengthM = lengthM,
                Moisture01 = Math.Clamp(moisture01, 0f, 1f),
                UnitMassKg = massKg,
                CompositeOrEntityId = 0
            };
            _entry1 = default;
            _entry2 = default;

            LogPickupIfNeeded(emitLog);
            return true;
        }

        /// <summary>
        /// DOK1 §5.4 U5-9: En fazla 3 alt-girdiye kadar karisik agac turu ve kesitli tahta/kalas kucaklama/omuzlama.
        /// </summary>
        public bool TryPickupTimberBoard(
            byte woodSpeciesId,
            float widthM,
            float thicknessM,
            float lengthM,
            float unitMassKg,
            float moisture01 = 0.20f,
            byte millingTier = 2,
            bool isCreativeMode = false,
            bool emitLog = true)
        {
            if (_kind != CarryKind.None && _kind != CarryKind.TimberBoardStack)
            {
                LogBlockedIfNeeded(emitLog, "IncompatibleActiveCarryKind", CarryKind.TimberBoardStack, unitMassKg);
                return false;
            }

            if (widthM <= 0.01f || thicknessM <= 0.005f || lengthM < 0.50f - 1e-4f || unitMassKg <= 0f || float.IsNaN(unitMassKg))
            {
                LogBlockedIfNeeded(emitLog, "InvalidBoardSpec", CarryKind.TimberBoardStack, unitMassKg);
                return false;
            }

            int currentUnits = _kind == CarryKind.TimberBoardStack ? TotalUnitCount : 0;
            float currentMass = _kind == CarryKind.TimberBoardStack ? TotalMassKg : 0f;
            if (!isCreativeMode)
            {
                if (currentUnits + 1 > MaxTimberBoardStackUnits)
                {
                    LogBlockedIfNeeded(emitLog, "BoardStackCountCapReached", CarryKind.TimberBoardStack, currentMass + unitMassKg);
                    return false;
                }

                if (currentMass + unitMassKg > MaxTimberBoardStackMassKg + 1e-3f)
                {
                    LogBlockedIfNeeded(emitLog, "BoardStackMassCapReached", CarryKind.TimberBoardStack, currentMass + unitMassKg);
                    return false;
                }
            }

            var candidate = new PhysicalCarrySubEntry
            {
                ItemKindId = (ushort)CanonicalKind.TimberPlank,
                SubId = woodSpeciesId,
                WoodSpeciesId = woodSpeciesId,
                MillingTier = millingTier,
                Count = 1,
                WidthOrDiameterM = widthM,
                ThicknessM = thicknessM,
                LengthM = lengthM,
                Moisture01 = Math.Clamp(moisture01, 0f, 1f),
                UnitMassKg = unitMassKg,
                CompositeOrEntityId = 0
            };

            if (_kind == CarryKind.None)
            {
                _kind = CarryKind.TimberBoardStack;
                _carrierTareMassKg = 0f;
                _subEntryCount = 1;
                _entry0 = candidate;
                _entry1 = default;
                _entry2 = default;
                LogPickupIfNeeded(emitLog);
                return true;
            }

            if (!TryMergeOrAppendSubEntry(in candidate))
            {
                LogBlockedIfNeeded(emitLog, "MaxThreeMixedSubEntriesReached", CarryKind.TimberBoardStack, currentMass + unitMassKg);
                return false;
            }

            LogPickupIfNeeded(emitLog);
            return true;
        }

        /// <summary>
        /// DOK1 §5.4 U5-8: Dolu su/harc/beton kovalarini (maks 2 el = 2 kova) fiziksel el kilidine alir.
        /// </summary>
        public bool TryPickupFullBucket(
            ushort bucketItemKindId,
            ushort fluidOrMixSubId,
            float unitMassKg = 0f,
            bool emitLog = true)
        {
            if (bucketItemKindId == (ushort)CanonicalKind.ToolFluidBucket && fluidOrMixSubId == 0)
            {
                LogBlockedIfNeeded(emitLog, "EmptyBucketBelongsInPocketOrHandTool", CarryKind.DualBuckets, 2.0f);
                return false;
            }

            if (_kind != CarryKind.None && _kind != CarryKind.DualBuckets)
            {
                LogBlockedIfNeeded(emitLog, "HandsAlreadyLocked", CarryKind.DualBuckets, unitMassKg);
                return false;
            }

            int existingBuckets = _kind == CarryKind.DualBuckets ? TotalUnitCount : 0;
            if (existingBuckets >= MaxDualBuckets)
            {
                LogBlockedIfNeeded(emitLog, "DualBucketHandsFull", CarryKind.DualBuckets, TotalMassKg);
                return false;
            }

            float resolvedMass = unitMassKg > 0f
                ? unitMassKg
                : MasterItemRegistry.GetUnitMassKg(bucketItemKindId, fluidOrMixSubId);
            if (resolvedMass <= 0f)
                resolvedMass = 14.0f;

            var entry = new PhysicalCarrySubEntry
            {
                ItemKindId = bucketItemKindId,
                SubId = fluidOrMixSubId,
                Count = 1,
                UnitMassKg = resolvedMass
            };

            if (_kind == CarryKind.None)
            {
                _kind = CarryKind.DualBuckets;
                _carrierTareMassKg = 0f;
                _subEntryCount = 1;
                _entry0 = entry;
                _entry1 = default;
                _entry2 = default;
            }
            else if (!TryMergeOrAppendSubEntry(in entry))
            {
                LogBlockedIfNeeded(emitLog, "DualBucketSubSlotsFull", CarryKind.DualBuckets, TotalMassKg + resolvedMass);
                return false;
            }

            LogPickupIfNeeded(emitLog);
            return true;
        }

        /// <summary>
        /// DOK1 §5.4 U5-8: Cantadaki bos su kovasi (subId=0) dolduruldugu anda cantadan cikarir;
        /// ellerde yer varsa <see cref="CarryKind.DualBuckets"/> olarak ele verir, eller doluysa silmeden yere birakir.
        /// </summary>
        public bool TransitionFilledPocketBucket(
            ref int pocketEmptyBucketCount,
            ushort filledSubId,
            float filledBucketMassKg,
            out PhysicalCarryDropItem overflowGroundDrop,
            bool emitLog = true)
        {
            overflowGroundDrop = default;
            if (pocketEmptyBucketCount <= 0 || filledSubId == 0)
                return false;

            pocketEmptyBucketCount--;
            float resolvedMass = filledBucketMassKg > 0f
                ? filledBucketMassKg
                : MasterItemRegistry.GetUnitMassKg((int)CanonicalKind.ToolFluidBucket, filledSubId);

            if (TryPickupFullBucket((ushort)CanonicalKind.ToolFluidBucket, filledSubId, resolvedMass, emitLog))
                return true;

            var droppedEntry = new PhysicalCarrySubEntry
            {
                ItemKindId = (ushort)CanonicalKind.ToolFluidBucket,
                SubId = filledSubId,
                Count = 1,
                UnitMassKg = resolvedMass
            };
            overflowGroundDrop = new PhysicalCarryDropItem(CarryKind.DualBuckets, in droppedEntry);
            if (emitLog)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(TransitionFilledPocketBucket),
                    $"op=Drop reason=HandsFullOnBucketFill kind={CarryKind.DualBuckets} count=1 massKg={resolvedMass:F2} locked={IsTwoHandsLocked}");
            }
            return false;
        }

        /// <summary>
        /// Tugla, yesil tugla, kiremit, kesme tas, cimento cuvali, cam levha, bos palet, kalip kasasi, mobilya veya bilesik kapi yukleme.
        /// </summary>
        public bool TryPickupBulkOrSingleObject(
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
            if (carryKind == CarryKind.None || count == 0)
                return false;

            if (itemKindId == 0 &&
                carryKind != CarryKind.MoldCrate &&
                carryKind != CarryKind.EmptyPallet &&
                carryKind != CarryKind.BrickHod)
            {
                LogBlockedIfNeeded(emitLog, "ZeroItemKindIdRejected", carryKind, unitMassKg * count);
                return false;
            }

            if (carryKind == CarryKind.BrickHod)
            {
                if (_kind != CarryKind.None)
                {
                    LogBlockedIfNeeded(emitLog, "HandsAlreadyLocked", CarryKind.BrickHod, BrickHodTareMassKg);
                    return false;
                }

                _kind = CarryKind.BrickHod;
                _carrierTareMassKg = BrickHodTareMassKg;
                _subEntryCount = 0;
                _entry0 = default;
                _entry1 = default;
                _entry2 = default;
                if (itemKindId != 0 && itemKindId != (ushort)CanonicalKind.BrickHod)
                {
                    return TryLoadIntoBrickHod(itemKindId, count, unitMassKg, subId, moisture01, emitLog);
                }

                LogPickupIfNeeded(emitLog);
                return true;
            }

            if (_kind != CarryKind.None && _kind != carryKind)
            {
                LogBlockedIfNeeded(emitLog, "HandsAlreadyLocked", carryKind, unitMassKg * count);
                return false;
            }

            int maxAllowedUnits = ResolveMaxUnitsForKind(carryKind);
            int currentUnits = _kind == carryKind ? TotalUnitCount : 0;
            if (!isCreativeMode && currentUnits + count > maxAllowedUnits)
            {
                LogBlockedIfNeeded(emitLog, "CarryUnitCapExceeded", carryKind, TotalMassKg);
                return false;
            }

            float resolvedUnitMass = ResolveFallbackUnitMass(carryKind, itemKindId, subId, unitMassKg);
            float projectedMass = (_kind == carryKind ? TotalMassKg : (carryKind == CarryKind.HackBoard ? HackBoardTareMassKg : 0f))
                                  + resolvedUnitMass * count;
            float maxObjectMass = hasTwoPersonHaulerHook ? MaxTwoPersonHookMassKg : MaxSoloShoulderLogMassKg;
            if (!isCreativeMode && projectedMass > maxObjectMass + 1e-3f)
            {
                LogBlockedIfNeeded(emitLog, "ObjectTooHeavyForSoloCarry", carryKind, projectedMass);
                return false;
            }

            var entry = new PhysicalCarrySubEntry
            {
                ItemKindId = itemKindId,
                SubId = subId,
                Count = count,
                Moisture01 = Math.Clamp(moisture01, 0f, 1f),
                UnitMassKg = resolvedUnitMass,
                CompositeOrEntityId = compositeOrEntityId
            };

            if (_kind == CarryKind.None)
            {
                _kind = carryKind;
                _carrierTareMassKg = carryKind == CarryKind.HackBoard ? HackBoardTareMassKg : 0f;
                _subEntryCount = 1;
                _entry0 = entry;
                _entry1 = default;
                _entry2 = default;
            }
            else if (!TryMergeOrAppendSubEntry(in entry))
            {
                LogBlockedIfNeeded(emitLog, "MaxThreeMixedSubEntriesReached", carryKind, projectedMass);
                return false;
            }

            LogPickupIfNeeded(emitLog);
            return true;
        }

        /// <summary>
        /// Omuzdaki <see cref="CarryKind.BrickHod"/> icine tugla (maks 12 — FiredBrick/AdobeBrick ayri kimlik &amp; nemle),
        /// kiremit (maks 10), kesme tas (maks 3) veya harc kovasi (maks 2) yukler.
        /// </summary>
        public bool TryLoadIntoBrickHod(
            ushort itemKindId,
            ushort addCount,
            float unitMassKg = 0f,
            ushort subId = 0,
            float moisture01 = 0f,
            bool emitLog = true)
        {
            if (_kind != CarryKind.BrickHod || addCount == 0 || itemKindId == 0)
            {
                LogBlockedIfNeeded(emitLog, "BrickHodNotEquippedOrInvalidItem", CarryKind.BrickHod, 0f);
                return false;
            }

            int maxHodUnits = itemKindId switch
            {
                (ushort)CanonicalKind.AshlarBlock => MaxBrickHodAshlar,
                (ushort)CanonicalKind.RoofTile => MaxBrickHodTiles,
                (ushort)CanonicalKind.MortarBucket => MaxDualBuckets,
                _ => MaxBrickHodBricks
            };

            if (TotalUnitCount + addCount > maxHodUnits)
            {
                LogBlockedIfNeeded(emitLog, "BrickHodCapacityExceeded", CarryKind.BrickHod, TotalMassKg);
                return false;
            }

            float resolvedMass = unitMassKg > 0f
                ? unitMassKg
                : MasterItemRegistry.GetUnitMassKg(itemKindId, subId);
            if (resolvedMass <= 0f)
                resolvedMass = 3.20f;

            var entry = new PhysicalCarrySubEntry
            {
                ItemKindId = itemKindId,
                SubId = subId,
                Count = addCount,
                Moisture01 = Math.Clamp(moisture01, 0f, 1f),
                UnitMassKg = resolvedMass
            };

            if (!TryMergeOrAppendSubEntry(in entry))
            {
                LogBlockedIfNeeded(emitLog, "BrickHodMixedSlotsFull", CarryKind.BrickHod, TotalMassKg);
                return false;
            }

            LogPickupIfNeeded(emitLog);
            return true;
        }

        /// <summary>
        /// Son alt-girdiden en fazla <paramref name="maxUnitsToWithdraw"/> birimi gercek kimligi (<see cref="PhysicalCarrySubEntry.ItemKindId"/>,
        /// <see cref="PhysicalCarrySubEntry.SubId"/>, <see cref="PhysicalCarrySubEntry.Moisture01"/>, uzunluk vb.) ile cikarir (0-GC).
        /// </summary>
        public bool TryWithdrawLastUnitsWithDetails(
            int maxUnitsToWithdraw,
            out PhysicalCarrySubEntry withdrawnEntry,
            bool keepEmptyBrickHod = false,
            bool emitLog = false)
        {
            withdrawnEntry = default;
            if (_kind == CarryKind.None || maxUnitsToWithdraw <= 0 || _subEntryCount == 0)
                return false;

            int lastIdx = _subEntryCount - 1;
            PhysicalCarrySubEntry cur = GetEntryDirect(lastIdx);
            int take = Math.Min(cur.Count, maxUnitsToWithdraw);
            if (take <= 0)
                return false;

            withdrawnEntry = cur;
            withdrawnEntry.Count = (ushort)take;

            cur.Count = (ushort)(cur.Count - take);
            if (cur.Count == 0)
                RemoveSubEntryAt(lastIdx);
            else
                SetEntryDirect(lastIdx, in cur);

            if (_subEntryCount == 0 && (!keepEmptyBrickHod || _kind != CarryKind.BrickHod))
            {
                _kind = CarryKind.None;
                _carrierTareMassKg = 0f;
            }

            if (emitLog)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(TryWithdrawLastUnitsWithDetails),
                    $"op=Withdraw kind={_kind} item={withdrawnEntry.ItemKindId} count={take} massKg={TotalMassKg:F2} locked={IsTwoHandsLocked}");
            }
            return true;
        }

        /// <summary>
        /// Omuzdaki yuvarlak kutuk veya ilk alt-girdi geometrisini tek kaynak uzerinde gunceller (0-GC).
        /// </summary>
        public bool TryUpdatePrimaryGeometry(float lengthM, float diameterM)
        {
            if (_subEntryCount <= 0)
                return false;

            PhysicalCarrySubEntry e = _entry0;
            if (lengthM > 0.05f && !float.IsNaN(lengthM))
                e.LengthM = lengthM;
            if (diameterM > 0.04f && !float.IsNaN(diameterM))
            {
                e.WidthOrDiameterM = diameterM;
                if (_kind == CarryKind.RoundLog)
                    e.ThicknessM = diameterM;
            }
            _entry0 = e;
            return true;
        }

        /// <summary>
        /// Palete veya tezgaha [E] ile elden / BrickHod'dan malzeme bosaltir.
        /// BrickHod icindeki yuk tamamen bosalsa bile bos BrickHod omuzda kalmaya devam eder.
        /// </summary>
        public int TryDepositMatchingUnits(
            ushort expectedItemKindId,
            int maxUnitsToDeposit,
            out float depositedMassKg,
            bool emitLog = true)
        {
            depositedMassKg = 0f;
            if (_kind == CarryKind.None || maxUnitsToDeposit <= 0 || _subEntryCount == 0)
                return 0;

            int remainingGoal = maxUnitsToDeposit;
            int totalDeposited = 0;

            for (int i = _subEntryCount - 1; i >= 0 && remainingGoal > 0; i--)
            {
                PhysicalCarrySubEntry cur = GetEntryDirect(i);
                if (expectedItemKindId != 0 && cur.ItemKindId != expectedItemKindId)
                    continue;

                int take = Math.Min(cur.Count, remainingGoal);
                cur.Count = (ushort)(cur.Count - take);
                remainingGoal -= take;
                totalDeposited += take;
                depositedMassKg += take * cur.UnitMassKg;

                if (cur.Count == 0)
                    RemoveSubEntryAt(i);
                else
                    SetEntryDirect(i, in cur);
            }

            if (totalDeposited > 0)
            {
                if (_subEntryCount == 0 && _kind != CarryKind.BrickHod)
                {
                    _kind = CarryKind.None;
                    _carrierTareMassKg = 0f;
                }

                if (emitLog)
                {
                    RevisionDiagnosticLogger.LogEvent(
                        LogTag,
                        nameof(TryDepositMatchingUnits),
                        $"op=PalletDeposit kind={_kind} count={totalDeposited} massKg={TotalMassKg:F2} locked={IsTwoHandsLocked}");
                }
            }

            return totalDeposited;
        }

        /// <summary>
        /// DOK1 §5.2 &amp; §5.4 U5-2 / U3-5: [G] Acil birakma.
        /// Eldeki/omuzdaki TUM yuku sifir silinmeyle <see cref="PhysicalCarryDropBatch"/> olarak onune birakir ve elleri aninda acar.
        /// </summary>
        public PhysicalCarryDropBatch EmergencyDropAll(bool deformWetGreenBrickToClay = false, bool emitLog = true)
        {
            var batch = default(PhysicalCarryDropBatch);
            if (_kind == CarryKind.None)
                return batch;

            CarryKind droppedKind = _kind;
            float droppedMassKg = TotalMassKg;

            for (int i = 0; i < _subEntryCount; i++)
            {
                PhysicalCarrySubEntry entry = GetEntryDirect(i);
                bool degraded = false;
                if (deformWetGreenBrickToClay &&
                    droppedKind == CarryKind.GreenBrickStack &&
                    entry.Moisture01 > 0.10f)
                {
                    entry.ItemKindId = (ushort)CanonicalKind.ClayLump;
                    degraded = true;
                }
                batch.Push(new PhysicalCarryDropItem(droppedKind, in entry, degraded));
            }

            if (droppedKind == CarryKind.BrickHod)
            {
                var hodCarrier = new PhysicalCarrySubEntry
                {
                    ItemKindId = (ushort)CanonicalKind.BrickHod,
                    Count = 1,
                    UnitMassKg = BrickHodTareMassKg
                };
                batch.Push(new PhysicalCarryDropItem(CarryKind.BrickHod, in hodCarrier));
            }
            else if (droppedKind == CarryKind.HackBoard && _carrierTareMassKg > 0f)
            {
                var boardCarrier = new PhysicalCarrySubEntry
                {
                    ItemKindId = (ushort)CanonicalKind.TimberPlank,
                    Count = 1,
                    UnitMassKg = _carrierTareMassKg
                };
                batch.Push(new PhysicalCarryDropItem(CarryKind.HackBoard, in boardCarrier));
            }

            _kind = CarryKind.None;
            _subEntryCount = 0;
            _carrierTareMassKg = 0f;
            _entry0 = default;
            _entry1 = default;
            _entry2 = default;

            if (emitLog)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(EmergencyDropAll),
                    $"op=Drop kind={droppedKind} count={batch.TotalDroppedUnitCount} massKg={droppedMassKg:F2} locked=false");
            }

            return batch;
        }

        /// <summary>
        /// DOK1 §5.4 U5-4: [F4] Yaratici Mod kapatilip Survival moduna gecildiginde:
        /// 1) Eger aktif <see cref="PhysicalCarryState"/> Survival solo sinirini asiyorsa (or. 950 kg kutuk) yere birakir,
        /// 2) Canta ve Hotbar'daki Survival'da yasak B/C sinifi esyalari (Tugla, Kesme Tas, Kalas, Dolu Kova vb.) ve 35 kg / istif fazlalarini
        ///    TEK BIR ADET BILE SILMEDEN <paramref name="outDrops"/> icine tahliye eder.
        /// </summary>
        public int CreativeExitDropList(
            Span<InventorySlotCarryView> bagAndHotbarSlots,
            Span<PhysicalCarryDropItem> outDrops,
            bool emitLog = true)
        {
            int dropCount = 0;

            // 1) Aktif tasima yuku Survival solo tavanini asiyorsa (or. [F4] ile omuzlanmis 950 kg kutuk veya >3 kalas)
            if (_kind != CarryKind.None && ExceedsSurvivalCarryLimits())
            {
                PhysicalCarryDropBatch activeDrops = EmergencyDropAll(deformWetGreenBrickToClay: false, emitLog: false);
                for (int i = 0; i < activeDrops.Count && dropCount < outDrops.Length; i++)
                {
                    outDrops[dropCount++] = activeDrops[i];
                }
            }

            // 2) Canta + Hotbar icindeki Survival'da yasak (PocketMaxStack == 0) veya 35.0 kg asan yuvalari tahliye et
            float runningSurvivalBagKg = 0f;
            for (int i = 0; i < bagAndHotbarSlots.Length; i++)
            {
                ref InventorySlotCarryView slot = ref bagAndHotbarSlots[i];
                if (slot.Count <= 0 || slot.ItemKindId <= 0)
                    continue;

                int survivalPocketMax = InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(
                    slot.ItemKindId,
                    slot.SubId,
                    isCreativeMode: false);
                float unitKg = InventoryWeightAndEncumbranceSystem.GetUnitMassKg(slot.ItemKindId, slot.SubId);

                int keepQty = 0;
                if (survivalPocketMax > 0)
                {
                    int cappedBySlot = Math.Min(slot.Count, survivalPocketMax);
                    if (unitKg > 1e-5f)
                    {
                        float availKg = MathF.Max(0f, InventoryWeightAndEncumbranceSystem.BackpackMaxMassKg - runningSurvivalBagKg);
                        int cappedByMass = (int)MathF.Floor((availKg + 1e-4f) / unitKg);
                        keepQty = Math.Clamp(Math.Min(cappedBySlot, cappedByMass), 0, slot.Count);
                    }
                    else
                    {
                        keepQty = cappedBySlot;
                    }
                }

                int evictQty = slot.Count - keepQty;
                runningSurvivalBagKg += keepQty * unitKg;

                if (evictQty > 0)
                {
                    if (dropCount < outDrops.Length)
                    {
                        slot.Count = keepQty;
                        var evictedEntry = new PhysicalCarrySubEntry
                        {
                            ItemKindId = (ushort)slot.ItemKindId,
                            SubId = (ushort)slot.SubId,
                            Count = (ushort)evictQty,
                            UnitMassKg = unitKg
                        };
                        outDrops[dropCount++] = new PhysicalCarryDropItem(
                            ClassifyDefaultCarryKindForItem(slot.ItemKindId, slot.SubId),
                            in evictedEntry);
                    }
                }
            }

            if (emitLog && dropCount > 0)
            {
                RevisionDiagnosticLogger.LogEvent(
                    LogTag,
                    nameof(CreativeExitDropList),
                    $"op=Drop reason=CreativeExitEviction kind={_kind} count={dropCount} massKg={runningSurvivalBagKg:F2} locked={IsTwoHandsLocked}");
            }

            return dropCount;
        }

        /// <summary>
        /// Save/Load v5 uyumlu 0-GC sabit 104 baytlik binary yazici (DOK1 U5-7 &amp; DOK4 §8.2).
        /// </summary>
        public readonly int WriteToSpan(Span<byte> destination)
        {
            if (destination.Length < BinarySerializedSizeBytes)
                return 0;

            destination[0] = BinarySerializationVersion;
            destination[1] = (byte)_kind;
            destination[2] = _subEntryCount;
            destination[3] = 0;
            BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(4, 4), BitConverter.SingleToInt32Bits(_carrierTareMassKg));

            WriteEntryToSpan(in _entry0, destination.Slice(8, 32));
            WriteEntryToSpan(in _entry1, destination.Slice(40, 32));
            WriteEntryToSpan(in _entry2, destination.Slice(72, 32));
            return BinarySerializedSizeBytes;
        }

        public static bool TryReadFromSpan(ReadOnlySpan<byte> source, out PhysicalCarryState state)
        {
            state = default;
            if (source.Length < BinarySerializedSizeBytes)
                return false;

            byte ver = source[0];
            if (ver < 4 || ver > BinarySerializationVersion)
                return false;

            byte rawKind = source[1];
            if (rawKind > (byte)CarryKind.ShippingCrate)
                return false;

            byte count = source[2];
            if (count > MaxSubEntries)
                return false;

            state._kind = (CarryKind)rawKind;
            state._subEntryCount = count;
            state._carrierTareMassKg = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(source.Slice(4, 4)));
            state._entry0 = ReadEntryFromSpan(source.Slice(8, 32));
            state._entry1 = ReadEntryFromSpan(source.Slice(40, 32));
            state._entry2 = ReadEntryFromSpan(source.Slice(72, 32));
            return true;
        }

        public static CarryKind ClassifyDefaultCarryKindForItem(int itemKindId, int subId = 0)
        {
            byte code = MasterItemRegistry.ResolveDefaultCarryKindCode(itemKindId, subId);
            return code != 0 && code <= (byte)CarryKind.ShippingCrate
                ? (CarryKind)code
                : CarryKind.FurnitureObj;
        }

        private readonly bool ExceedsSurvivalCarryLimits()
        {
            if (_kind == CarryKind.RoundLog)
            {
                float maxLen = TotalMassKg <= MaxLightLongLogMassKg ? MaxLightShoulderLogLengthM : MaxStandardShoulderLogLengthM;
                return TotalMassKg > MaxSoloShoulderLogMassKg + 1e-3f || _entry0.LengthM > maxLen + 1e-3f;
            }

            if (_kind == CarryKind.TimberBoardStack)
            {
                return TotalUnitCount > MaxTimberBoardStackUnits || TotalMassKg > MaxTimberBoardStackMassKg + 1e-3f;
            }

            return TotalMassKg > MaxSoloShoulderLogMassKg + 1e-3f ||
                   (_kind != CarryKind.BrickHod && TotalUnitCount > ResolveMaxUnitsForKind(_kind));
        }

        private static int ResolveMaxUnitsForKind(CarryKind kind)
        {
            return kind switch
            {
                CarryKind.RoundLog => 1,
                CarryKind.TimberBoardStack => MaxTimberBoardStackUnits,
                CarryKind.BrickStack => MaxBareHandBricks,
                CarryKind.GreenBrickStack => MaxBareHandBricks,
                CarryKind.HackBoard => MaxBareHandBricks,
                CarryKind.AshlarBlock => 1,
                CarryKind.RoofTileStack => MaxBareHandRoofTiles,
                CarryKind.DualBuckets => MaxDualBuckets,
                CarryKind.CementSack => 1,
                CarryKind.GlassPane => 1,
                CarryKind.BrickHod => MaxBrickHodBricks,
                CarryKind.EmptyPallet => 1,
                CarryKind.CompositeDoor => 1,
                CarryKind.FurnitureObj => 1,
                CarryKind.MoldCrate => 1,
                CarryKind.ShippingCrate => 1,
                _ => 0
            };
        }

        private static float ResolveFallbackUnitMass(CarryKind kind, ushort itemKindId, ushort subId, float explicitMassKg)
        {
            if (explicitMassKg > 0f && !float.IsNaN(explicitMassKg))
                return explicitMassKg;

            if (itemKindId > 0)
            {
                float tableMass = MasterItemRegistry.GetUnitMassKg(itemKindId, subId);
                if (tableMass > 0f)
                    return tableMass;
            }

            return kind switch
            {
                CarryKind.EmptyPallet => EmptyPalletMassKg,
                CarryKind.GreenBrickStack or CarryKind.HackBoard => 3.80f,
                CarryKind.BrickStack => 3.20f,
                CarryKind.AshlarBlock => 36.0f,
                CarryKind.RoofTileStack => 3.20f,
                CarryKind.CementSack => 25.0f,
                CarryKind.GlassPane => 6.0f,
                CarryKind.CompositeDoor => 24.0f,
                CarryKind.MoldCrate => 4.0f,
                CarryKind.ShippingCrate => 4.0f,
                _ => 12.0f
            };
        }

        private bool TryMergeOrAppendSubEntry(in PhysicalCarrySubEntry incoming)
        {
            for (int i = 0; i < _subEntryCount; i++)
            {
                PhysicalCarrySubEntry existing = GetEntryDirect(i);
                if (existing.MatchesStackKey(
                        incoming.ItemKindId,
                        incoming.SubId,
                        incoming.WoodSpeciesId,
                        incoming.MillingTier,
                        incoming.WidthOrDiameterM,
                        incoming.ThicknessM,
                        incoming.LengthM) &&
                    existing.CompositeOrEntityId == incoming.CompositeOrEntityId &&
                    MathF.Abs(existing.Moisture01 - incoming.Moisture01) <= 0.05f)
                {
                    existing.Count = (ushort)(existing.Count + incoming.Count);
                    SetEntryDirect(i, in existing);
                    return true;
                }
            }

            if (_subEntryCount >= MaxSubEntries)
                return false;

            SetEntryDirect(_subEntryCount, in incoming);
            _subEntryCount++;
            return true;
        }

        private readonly PhysicalCarrySubEntry GetEntryDirect(int index)
        {
            return index switch
            {
                0 => _entry0,
                1 => _entry1,
                _ => _entry2
            };
        }

        private void SetEntryDirect(int index, in PhysicalCarrySubEntry value)
        {
            switch (index)
            {
                case 0: _entry0 = value; break;
                case 1: _entry1 = value; break;
                case 2: _entry2 = value; break;
            }
        }

        private void RemoveSubEntryAt(int index)
        {
            if (index < 0 || index >= _subEntryCount)
                return;

            if (index == 0)
            {
                _entry0 = _entry1;
                _entry1 = _entry2;
            }
            else if (index == 1)
            {
                _entry1 = _entry2;
            }

            _entry2 = default;
            _subEntryCount--;
        }

        private readonly void LogPickupIfNeeded(bool emitLog)
        {
            if (!emitLog) return;
            RevisionDiagnosticLogger.LogEvent(
                LogTag,
                "Pickup",
                $"op=Pickup kind={_kind} count={TotalUnitCount} massKg={TotalMassKg:F2} locked={IsTwoHandsLocked}");
        }

        private readonly void LogBlockedIfNeeded(bool emitLog, string reason, CarryKind attemptedKind, float attemptedMassKg)
        {
            if (!emitLog) return;
            RevisionDiagnosticLogger.LogEvent(
                LogTag,
                "Block",
                $"op=Block reason={reason} activeKind={_kind} attemptedKind={attemptedKind} count={TotalUnitCount} massKg={attemptedMassKg:F2} locked={IsTwoHandsLocked}");
        }

        private static void WriteEntryToSpan(in PhysicalCarrySubEntry e, Span<byte> dst)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(0, 2), e.ItemKindId);
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(2, 2), e.SubId);
            dst[4] = e.WoodSpeciesId;
            dst[5] = e.MillingTier;
            BinaryPrimitives.WriteUInt16LittleEndian(dst.Slice(6, 2), e.Count);
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(8, 4), BitConverter.SingleToInt32Bits(e.WidthOrDiameterM));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(12, 4), BitConverter.SingleToInt32Bits(e.ThicknessM));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(16, 4), BitConverter.SingleToInt32Bits(e.LengthM));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(20, 4), BitConverter.SingleToInt32Bits(e.Moisture01));
            BinaryPrimitives.WriteInt32LittleEndian(dst.Slice(24, 4), BitConverter.SingleToInt32Bits(e.UnitMassKg));
            BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(28, 4), e.CompositeOrEntityId);
        }

        private static PhysicalCarrySubEntry ReadEntryFromSpan(ReadOnlySpan<byte> src)
        {
            return new PhysicalCarrySubEntry
            {
                ItemKindId = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(0, 2)),
                SubId = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(2, 2)),
                WoodSpeciesId = src[4],
                MillingTier = src[5],
                Count = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(6, 2)),
                WidthOrDiameterM = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(8, 4))),
                ThicknessM = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(12, 4))),
                LengthM = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(16, 4))),
                Moisture01 = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(20, 4))),
                UnitMassKg = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(src.Slice(24, 4))),
                CompositeOrEntityId = BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(28, 4))
            };
        }
    }
}
