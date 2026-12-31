#nullable enable
using System;
using System.IO;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Items;
using CanonicalKind = Stratocraft.Contracts.Items.InventoryItemKind;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 1 (DOK4 §4): Drop -> Pickup Round-Trip, Tekil PhysicalCarryState, Bug #2 QuicklimePowder,
    /// BrickHod AdobeBrick vs FiredBrick veri koruma, StrawShippingCrate vs BrickMold4 ayirimi ve ActionTrace Carry testleri.
    /// </summary>
    [TestFixture]
    public sealed class ItemCarryRoundTripTests
    {
        private static string ResolveRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 10; i++)
            {
                if (File.Exists(Path.Combine(dir, "DECISIONS.md")) &&
                    Directory.Exists(Path.Combine(dir, "Assets", "_Stratocraft")))
                {
                    return dir;
                }
                DirectoryInfo? parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            return Directory.GetCurrentDirectory();
        }

        [Test]
        public void QuicklimePowder_And_SlakedLimePaste_RoundTrip_SingleHandBucket_PreservesIdentityAndMass()
        {
            // Bug #2: QuicklimePowder (70) ve SlakedLimePaste (71) hem yerde hem tek elde KOVA (DualBuckets) olarak tasinir!
            ref readonly MasterItemDefinition qlDef = ref MasterItemRegistry.Get(CanonicalKind.QuicklimePowder);
            Assert.That(qlDef.IsBucket, Is.True);
            Assert.That(qlDef.CarryMode, Is.EqualTo(ItemCarryMode.OneHandBucket));
            Assert.That(qlDef.HoldMaterialId, Is.EqualTo(MaterialIdCatalog.LimePlaster));
            Assert.That(qlDef.HoldMaterialId, Is.Not.EqualTo(MaterialIdCatalog.FiredClayBrick));
            Assert.That(qlDef.UnitMassKg, Is.EqualTo(12.0f).Within(1e-3f));
            Assert.That(MasterItemRegistry.ResolveHoldMaterialId((ushort)CanonicalKind.QuicklimePowder), Is.EqualTo(MaterialIdCatalog.LimePlaster));
            Assert.That(MasterItemRegistry.ResolveHoldMaterialId((ushort)CanonicalKind.SlakedLimePaste), Is.EqualTo(MaterialIdCatalog.LimePlaster));

            Assert.That(PhysicalCarryState.ClassifyDefaultCarryKindForItem((int)CanonicalKind.QuicklimePowder),
                Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(PhysicalCarryState.ClassifyDefaultCarryKindForItem((int)CanonicalKind.SlakedLimePaste),
                Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(ShoulderAndBrickHodCarryCore.IsBucketCarryItemId((ushort)CanonicalKind.QuicklimePowder), Is.True);
            Assert.That(ShoulderAndBrickHodCarryCore.IsBucketCarryItemId((ushort)CanonicalKind.SlakedLimePaste), Is.True);

            var core = new ShoulderAndBrickHodCarryCore();
            Assert.That(core.TryEquipPhysicalCarryAtomically((ushort)CanonicalKind.QuicklimePowder, 0, 1), Is.True);
            Assert.That(core.PhysicalCarry.Kind, Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(core.IsCarryingOneHandBucket, Is.True);
            Assert.That(core.IsTwoHandsLockedByCarry, Is.False);
            Assert.That(core.CanOpenMenus, Is.True);

            float initialMass = core.TotalShoulderCargoMassKg;
            Assert.That(initialMass, Is.EqualTo(12.0f).Within(1e-3f));

            // Save/Load v5 round-trip
            Span<byte> buf = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
            Assert.That(core.WriteActiveCarryStateV5(buf), Is.EqualTo(PhysicalCarryState.BinarySerializedSizeBytes));
            var restored = new ShoulderAndBrickHodCarryCore();
            Assert.That(restored.TryReadActiveCarryStateV5(buf), Is.True);
            Assert.That(restored.PhysicalCarry.Kind, Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(restored.TotalShoulderCargoMassKg, Is.EqualTo(initialMass).Within(1e-3f));

            // Drop -> Pickup round-trip
            PhysicalCarryDropBatch drop = restored.EmergencyDropPhysicalCarry(deformWetGreenBrickToClay: false, emitLog: false);
            Assert.That(drop.Count, Is.EqualTo(1));
            Assert.That(drop[0].SourceKind, Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(drop[0].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalKind.QuicklimePowder));
            Assert.That(drop[0].Entry.Count, Is.EqualTo((ushort)1));
            Assert.That(drop[0].Entry.UnitMassKg, Is.EqualTo(initialMass).Within(1e-3f));

            Assert.That(restored.TryPickupPhysicalFullBucket(drop[0].Entry.ItemKindId, drop[0].Entry.SubId, drop[0].Entry.UnitMassKg, emitLog: false), Is.True);
            Assert.That(restored.PhysicalCarry.Kind, Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(restored.TotalShoulderCargoMassKg, Is.EqualTo(initialMass).Within(1e-3f));
            Assert.That(restored.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry after), Is.True);
            Assert.That(after.ItemKindId, Is.EqualTo((ushort)CanonicalKind.QuicklimePowder));
        }

        [Test]
        public void BrickHod_PreservesAdobeBrickVsFiredBrick_AndMoisture_AcrossLoadWithdrawDropPickup()
        {
            var core = new ShoulderAndBrickHodCarryCore();

            // 1) Islak AdobeBrick (4x, %22 nem) + Kuru AdobeBrick (3x, %4 nem) + FiredBrick (5x, %0 nem) = 12 tugla
            Assert.That(core.TryLoadBrickHodItem((ushort)CanonicalKind.AdobeBrick, 4, out int l1, out _, subId: 1, moisture01: 0.22f), Is.True);
            Assert.That(core.TryLoadBrickHodItem((ushort)CanonicalKind.AdobeBrick, 3, out int l2, out _, subId: 0, moisture01: 0.04f), Is.True);
            Assert.That(core.TryLoadBrickHodItem((ushort)CanonicalKind.FiredBrick, 5, out int l3, out _, subId: 0, moisture01: 0.00f), Is.True);
            Assert.That(l1 + l2 + l3, Is.EqualTo(12));
            Assert.That(core.BrickHodCount, Is.EqualTo(12));
            Assert.That(core.BrickHodPayload, Is.EqualTo(BrickHodPayloadKind.Bricks));
            Assert.That(core.PhysicalCarry.SubEntryCount, Is.EqualTo(3));
            float fullMass = core.BrickHodMassKg;
            Assert.That(fullMass, Is.EqualTo(ShoulderAndBrickHodCarryCore.EmptyBrickHodMassKg + 12 * 3.20f).Within(0.05f));

            // 2) Sondan cekme: once 5 FiredBrick, sonra 3 kuru AdobeBrick, sonra 4 islak AdobeBrick gercek kimlik + nem ile doner!
            Assert.That(core.TryWithdrawFromBrickHodItem(5, out ushort idA, out ushort subA, out float mA, out int cntA), Is.True);
            Assert.That(idA, Is.EqualTo((ushort)CanonicalKind.FiredBrick));
            Assert.That(cntA, Is.EqualTo(5));
            Assert.That(mA, Is.EqualTo(0f).Within(1e-4f));

            Assert.That(core.TryWithdrawFromBrickHodItem(3, out ushort idB, out ushort subB, out float mB, out int cntB), Is.True);
            Assert.That(idB, Is.EqualTo((ushort)CanonicalKind.AdobeBrick));
            Assert.That(subB, Is.EqualTo((ushort)0));
            Assert.That(mB, Is.EqualTo(0.04f).Within(1e-3f));
            Assert.That(cntB, Is.EqualTo(3));

            Assert.That(core.TryWithdrawFromBrickHodItem(4, out ushort idC, out ushort subC, out float mC, out int cntC), Is.True);
            Assert.That(idC, Is.EqualTo((ushort)CanonicalKind.AdobeBrick));
            Assert.That(subC, Is.EqualTo((ushort)1));
            Assert.That(mC, Is.EqualTo(0.22f).Within(1e-3f));
            Assert.That(cntC, Is.EqualTo(4));
            Assert.That(core.IsCarryingBrickHod, Is.False);

            // 3) Geri yukle -> EmergencyDropAll -> her alt-girdi kendi kimligiyle + BrickHod tasiyicisi ile iner!
            Assert.That(core.TryLoadBrickHodItem(idC, cntC, out _, out _, subC, mC), Is.True);
            Assert.That(core.TryLoadBrickHodItem(idA, cntA, out _, out _, subA, mA), Is.True);
            float expectedDropMass = core.TotalShoulderCargoMassKg;

            PhysicalCarryDropBatch batch = core.EmergencyDropPhysicalCarry(deformWetGreenBrickToClay: false, emitLog: false);
            Assert.That(batch.Count, Is.EqualTo(3)); // 2 sub-entries + 1 BrickHod carrier
            Assert.That(batch[0].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalKind.AdobeBrick));
            Assert.That(batch[0].Entry.Moisture01, Is.EqualTo(0.22f).Within(1e-3f));
            Assert.That(batch[1].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalKind.FiredBrick));
            Assert.That(batch[2].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalKind.BrickHod));

            float sumDroppedMass = batch[0].Entry.TotalEntryMassKg + batch[1].Entry.TotalEntryMassKg + batch[2].Entry.TotalEntryMassKg;
            Assert.That(sumDroppedMass, Is.EqualTo(expectedDropMass).Within(0.05f));
        }

        [Test]
        public void StrawShippingCrate_And_BrickMold4_AreStrictlyDistinct_AndNeverMutateOrVanishOnDropPickup()
        {
            // 1) StrawShippingCrate (134) -> CarryKind.ShippingCrate (ASLA MoldCrate degil!)
            Assert.That(MasterItemRegistry.ResolveDefaultCarryKindCode((int)CanonicalKind.StrawShippingCrate),
                Is.EqualTo((byte)CarryKind.ShippingCrate));
            Assert.That(MasterItemRegistry.ResolveDefaultCarryKindCode((int)WorldPhysicalObjectId.BrickMold4),
                Is.EqualTo((byte)CarryKind.MoldCrate));
            Assert.That(PhysicalCarryState.ClassifyDefaultCarryKindForItem((int)CanonicalKind.StrawShippingCrate),
                Is.EqualTo(CarryKind.ShippingCrate));

            var crateCore = new ShoulderAndBrickHodCarryCore();
            Assert.That(crateCore.TryEquipPhysicalCarryAtomically((ushort)CanonicalKind.StrawShippingCrate, 0, 1), Is.True);
            Assert.That(crateCore.PhysicalCarry.Kind, Is.EqualTo(CarryKind.ShippingCrate));
            float crateMass = crateCore.TotalShoulderCargoMassKg;
            Assert.That(crateMass, Is.EqualTo(4.0f).Within(0.05f));

            // Save/Load v5 ShippingCrate round-trip
            Span<byte> crateBuf = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
            Assert.That(crateCore.WriteActiveCarryStateV5(crateBuf), Is.EqualTo(PhysicalCarryState.BinarySerializedSizeBytes));
            var crateRestored = new ShoulderAndBrickHodCarryCore();
            Assert.That(crateRestored.TryReadActiveCarryStateV5(crateBuf), Is.True);
            Assert.That(crateRestored.PhysicalCarry.Kind, Is.EqualTo(CarryKind.ShippingCrate));

            // Drop -> Pickup
            PhysicalCarryDropBatch crateDrop = crateRestored.EmergencyDropPhysicalCarry(emitLog: false);
            Assert.That(crateDrop.Count, Is.EqualTo(1));
            Assert.That(crateDrop[0].SourceKind, Is.EqualTo(CarryKind.ShippingCrate));
            Assert.That(crateDrop[0].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalKind.StrawShippingCrate));
            Assert.That(crateRestored.TryPickupPhysicalBulkOrObject(
                CarryKind.ShippingCrate, crateDrop[0].Entry.ItemKindId, crateDrop[0].Entry.Count, crateDrop[0].Entry.UnitMassKg, emitLog: false), Is.True);
            Assert.That(crateRestored.PhysicalCarry.Kind, Is.EqualTo(CarryKind.ShippingCrate));
            Assert.That(crateRestored.TotalShoulderCargoMassKg, Is.EqualTo(crateMass).Within(0.05f));

            // 2) BrickMold4 (CarryKind.MoldCrate, ItemKindId=0, SubId=1) -> drop & re-pickup preserves MoldKind SubId=1 & 4.0 kg!
            const ushort brickMold4SubId = 1;
            var moldCore = new ShoulderAndBrickHodCarryCore();
            Assert.That(moldCore.TryPickupPhysicalBulkOrObject(
                CarryKind.MoldCrate, itemKindId: 0, count: 1, unitMassKg: 4.0f, subId: brickMold4SubId, emitLog: false), Is.True);
            Assert.That(moldCore.PhysicalCarry.Kind, Is.EqualTo(CarryKind.MoldCrate));
            Assert.That(moldCore.IsTwoHandsLockedByCarry, Is.True);
            Assert.That(moldCore.TotalShoulderCargoMassKg, Is.EqualTo(4.0f).Within(0.05f));

            PhysicalCarryDropBatch moldDrop = moldCore.EmergencyDropPhysicalCarry(emitLog: false);
            Assert.That(moldDrop.Count, Is.EqualTo(1));
            Assert.That(moldDrop[0].SourceKind, Is.EqualTo(CarryKind.MoldCrate));
            Assert.That(moldDrop[0].Entry.SubId, Is.EqualTo(brickMold4SubId));
            Assert.That(moldDrop[0].Entry.Count, Is.EqualTo((ushort)1));
            Assert.That(moldDrop[0].Entry.UnitMassKg, Is.EqualTo(4.0f).Within(0.05f));

            Assert.That(moldCore.TryPickupPhysicalBulkOrObject(
                CarryKind.MoldCrate, itemKindId: 0, count: 1, unitMassKg: moldDrop[0].Entry.UnitMassKg, subId: moldDrop[0].Entry.SubId, emitLog: false), Is.True);
            Assert.That(moldCore.PhysicalCarry.Kind, Is.EqualTo(CarryKind.MoldCrate));
            Assert.That(moldCore.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry moldAfter), Is.True);
            Assert.That(moldAfter.SubId, Is.EqualTo(brickMold4SubId));

            // 3) ItemKindId == 0 MUST be rejected for normal bulk carry kinds (no silent vanishing on drop!)
            var invalidState = default(PhysicalCarryState);
            Assert.That(invalidState.TryPickupBulkOrSingleObject(CarryKind.BrickStack, itemKindId: 0, count: 1, emitLog: false), Is.False);
            Assert.That(invalidState.TryPickupBulkOrSingleObject(CarryKind.ShippingCrate, itemKindId: 0, count: 1, emitLog: false), Is.False);
        }

        [Test]
        public void SingleSourceOfTruth_ThinProperties_And_ActionTraceCarry_ZeroGcIdle()
        {
            var ring = new ActionTraceRingBuffer(64);
            var core = new ShoulderAndBrickHodCarryCore { ActionTraceSink = ring };
            core.SetTraceFrameIndex(42);

            // Mutate _physicalCarry directly via ref -> thin properties MUST reflect immediately with zero sync lag!
            Assert.That(core.PhysicalCarryRef.TryPickupBulkOrSingleObject(
                CarryKind.BrickHod, (ushort)CanonicalKind.AdobeBrick, count: 6, unitMassKg: 3.2f, subId: 1, moisture01: 0.20f, emitLog: false), Is.True);
            Assert.That(core.CarriedShoulderKind, Is.EqualTo(ShoulderTimberKind.BrickHodCarrier));
            Assert.That(core.IsCarryingBrickHod, Is.True);
            Assert.That(core.BrickHodPayload, Is.EqualTo(BrickHodPayloadKind.Bricks));
            Assert.That(core.BrickHodCount, Is.EqualTo(6));
            Assert.That(core.BrickHodPrimaryItemKindId, Is.EqualTo((ushort)CanonicalKind.AdobeBrick));
            Assert.That(core.IsAnyPhysicalCarryActive, Is.True);
            Assert.That(core.CanSwitchHotbar, Is.False);

            // Transition emits ActionTraceCategory.Carry
            _ = core.EmergencyDropPhysicalCarry(emitLog: false);
            Assert.That(core.CarriedShoulderKind, Is.EqualTo(ShoulderTimberKind.None));
            Assert.That(core.BrickHodCount, Is.EqualTo(0));
            Assert.That(core.IsAnyPhysicalCarryActive, Is.False);

            Span<ActionTraceEvent> recent = stackalloc ActionTraceEvent[8];
            int count = ring.CopyRecent(recent);
            Assert.That(count, Is.GreaterThanOrEqualTo(1));
            Assert.That(recent[count - 1].Category, Is.EqualTo(ActionTraceCategory.Carry));
            Assert.That(recent[count - 1].OldState, Is.EqualTo((byte)CarryKind.BrickHod));
            Assert.That(recent[count - 1].NewState, Is.EqualTo((byte)CarryKind.None));
            Assert.That(recent[count - 1].ReasonCode, Is.EqualTo(ShoulderAndBrickHodCarryCore.TraceReasonEmergencyDrop));

            // 0 B/frame idle check (warm up 1 full idle tick + GC counter before measuring 120 steady-state frames)
            core.StepEmergencyDropUnlockTimer(1.0f);
            bool acc = false;
            int sum = 0;
            for (int w = 0; w < 2; w++)
            {
                core.SetTraceFrameIndex(90 + w);
                core.StepEmergencyDropUnlockTimer(0.016f);
                acc ^= core.IsAnyPhysicalCarryActive ^ core.IsTwoHandsLockedByCarry ^ core.CanSwitchHotbar;
                sum += (int)core.CarriedShoulderKind + core.BrickHodCount;
            }
            _ = GC.GetAllocatedBytesForCurrentThread();
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++) core.SetTraceFrameIndex(100 + f);
            long a1 = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++) core.StepEmergencyDropUnlockTimer(0.016f);
            long a2 = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++) acc ^= core.IsAnyPhysicalCarryActive ^ core.IsTwoHandsLockedByCarry ^ core.CanSwitchHotbar;
            long a3 = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++) sum += (int)core.CarriedShoulderKind + core.BrickHodCount;
            long a4 = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(sum, Is.EqualTo(0));
            Assert.That(acc, Is.False);
            Assert.That(a4 - a0, Is.EqualTo(0L), $"d1={a1 - a0}, d2={a2 - a1}, d3={a3 - a2}, d4={a4 - a3}");
        }

        [Test]
        public void SourceContracts_QuicklimeVisualNotRedBrick_And_MoldCrateSlowDropPlacesRealMold()
        {
            string repoRoot = ResolveRepoRoot();
            string holsterSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1HolsterAndBackpackController.cs"));
            string playCtrlSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs"));

            // Bug #2: ResolvePhysicalCarryVisualMaterial reads MasterItemRegistry.ResolveHoldMaterialId and NEVER falls back to FiredClayBrick!
            int rvIdx = holsterSrc.IndexOf("private static byte ResolvePhysicalCarryVisualMaterial(", StringComparison.Ordinal);
            Assert.That(rvIdx, Is.GreaterThan(0));
            string rvBody = holsterSrc.Substring(rvIdx, Math.Min(700, holsterSrc.Length - rvIdx));
            Assert.That(rvBody, Does.Contain("MasterItemRegistry.ResolveHoldMaterialId"));
            Assert.That(rvBody, Does.Not.Contain("FiredClayBrick"));

            // [Q]/[X] MoldCrate slow drop invokes OnPlaceCarriedBrickMoldRequested instead of silently vanishing!
            Assert.That(holsterSrc, Does.Contain("OnPlaceCarriedBrickMoldRequested"));
            Assert.That(playCtrlSrc, Does.Contain("OnPlaceCarriedBrickMoldRequested"));
            Assert.That(playCtrlSrc, Does.Contain("StrawShippingCrate"));
        }
    }
}
