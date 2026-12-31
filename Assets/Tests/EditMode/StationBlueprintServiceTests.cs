#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Stations;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Logging;
using Stratocraft.Stations;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 3 (Bug #4): StationBlueprintService sozlesme ve yasam dongusu testleri.
    /// 6 eski aninda-spawn mimari istasyonun TAMAMI (+ HandQuernStone) icin:
    /// Empty -> PreviewGhost -> PlacedGhost -> PartialSlots (Yesil Tik) ->
    /// ReadyToAssemble -> Assembling -> Completed yasam dongusu,
    /// yanlis malzeme reddi, [K] iptal/iade, Prompt == Action degerlendirmesi
    /// ve ActionTraceCategory.Station 0-GC kayit dogrulamasi.
    /// </summary>
    [TestFixture]
    public sealed class StationBlueprintServiceTests
    {
        private static readonly StationBlueprintKind[] SixLegacyInstantStations =
        {
            StationBlueprintKind.MasonryKiln,
            StationBlueprintKind.GlassPotFurnace,
            StationBlueprintKind.MasonsChiselTable,
            StationBlueprintKind.SteelRebarBench,
            StationBlueprintKind.ConcreteMixingTrough,
            StationBlueprintKind.MortarSlakingTrough
        };

        [Test]
        public void AllSixLegacyInstantStations_CompleteFullLifecycle_WithGreenTicks_AssemblyAndActionTrace()
        {
            var specs = new StationBlueprintSlotSpec[StationBlueprintService.MaxSlotsPerSite];
            Span<StationBlueprintSnapshot> completedBuf = stackalloc StationBlueprintSnapshot[4];
            Span<ActionTraceEvent> events = stackalloc ActionTraceEvent[64];

            foreach (StationBlueprintKind kind in SixLegacyInstantStations)
            {
                var trace = new ActionTraceRingBuffer(256);
                var svc = new StationBlueprintService(trace, assemblyDurationSec: 1.2f);

                Assert.That(svc.HasActivePreview, Is.False, $"{kind}: baslangicta aktif onizleme olmamali.");
                Assert.That(svc.ActiveSiteCount, Is.EqualTo(0));

                // 1) Empty -> PreviewGhost
                bool started = svc.BeginPlacementPreview(kind, initialYawDeg: 0f, frameIndex: 10);
                Assert.That(started, Is.True, $"{kind}: BeginPlacementPreview basarili olmali.");
                Assert.That(svc.HasActivePreview, Is.True);
                Assert.That(svc.ActivePreviewKind, Is.EqualTo(kind));

                // [R] 45 derece dondurme
                Assert.That(svc.RotatePreview(45f, frameIndex: 11), Is.True);
                Assert.That(svc.ActivePreviewYawDegrees, Is.EqualTo(45f).Within(1e-4f));

                // 2) PreviewGhost -> PlacedGhost
                var placePos = new Vector3(12f, 2f, -8f);
                bool committed = svc.TryCommitPreviewAt(placePos, out uint siteId, out string commitFb, frameIndex: 12);
                Assert.That(committed, Is.True, $"{kind}: TryCommitPreviewAt basarili olmali ({commitFb}).");
                Assert.That(siteId, Is.GreaterThan(0u));
                Assert.That(svc.HasActivePreview, Is.False);
                Assert.That(svc.ActiveSiteCount, Is.EqualTo(1));

                Assert.That(svc.TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot placedSnap), Is.True);
                Assert.That(placedSnap.Stage, Is.EqualTo(StationBlueprintStage.PlacedGhost));
                Assert.That(placedSnap.FilledSlotCount, Is.EqualTo((byte)0));
                Assert.That(placedSnap.TotalSlotCount, Is.GreaterThanOrEqualTo((byte)4), $"{kind}: en az 4 ayri bilesen yuvasi olmali.");
                Assert.That(placedSnap.FilledSlotMask, Is.EqualTo((ushort)0));

                // Eksik parcalar varken erken montaj RED!
                bool earlyAssemble = svc.TryBeginAssembly(siteId, out _, frameIndex: 13);
                Assert.That(earlyAssemble, Is.False, $"{kind}: yuvalar dolmadan montaj baslamamali!");

                // 3) PlacedGhost -> PartialSlots (her dogru parca icin yesil tik) -> ReadyToAssemble
                int specCount = svc.CopySlotSpecs(kind, specs);
                Assert.That(specCount, Is.EqualTo(placedSnap.TotalSlotCount));

                for (int s = 0; s < specCount; s++)
                {
                    bool delivered = svc.TryDeliverMaterial(
                        siteId,
                        specs[s].PrimaryItem,
                        specs[s].RequiredCount,
                        out StationBlueprintDeliveryResult delRes,
                        frameIndex: 20 + s,
                        preferredSlotIndex: s);

                    Assert.That(delivered, Is.True, $"{kind} slot #{s} ({specs[s].LabelTr}): dogru malzeme kabul edilmeli.");
                    Assert.That(delRes.Accepted, Is.True);
                    Assert.That(delRes.MatchedSlotIndex, Is.EqualTo((byte)s));
                    Assert.That(delRes.ConsumedCount, Is.EqualTo(specs[s].RequiredCount));

                    Assert.That(svc.TryGetSlotState(siteId, s, out StationBlueprintSlotState slotState), Is.True);
                    Assert.That(slotState.IsFilled, Is.True, $"{kind} slot #{s}: yesil tik (IsFilled) aktif olmali!");

                    Assert.That(svc.TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot midSnap), Is.True);
                    Assert.That(midSnap.IsSlotFilled(s), Is.True, $"{kind} slot #{s}: FilledSlotMask biti set olmali!");
                    Assert.That(midSnap.FilledSlotCount, Is.EqualTo((byte)(s + 1)));

                    StationBlueprintStage expectedStage = (s + 1 == specCount)
                        ? StationBlueprintStage.ReadyToAssemble
                        : StationBlueprintStage.PartialSlots;
                    Assert.That(midSnap.Stage, Is.EqualTo(expectedStage), $"{kind} slot #{s}: beklenen durum {expectedStage}.");
                }

                // 4) ReadyToAssemble -> Assembling (kisa montaj animasyonu)
                bool beganAsm = svc.TryBeginAssembly(siteId, out string asmFb, frameIndex: 50);
                Assert.That(beganAsm, Is.True, $"{kind}: TryBeginAssembly basarili olmali ({asmFb}).");

                Assert.That(svc.TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot asmStartSnap), Is.True);
                Assert.That(asmStartSnap.Stage, Is.EqualTo(StationBlueprintStage.Assembling));
                Assert.That(asmStartSnap.AssemblyProgress01, Is.EqualTo(0f).Within(1e-4f));

                int midDone = svc.StepAssembly(0.6f, completedBuf, frameIndex: 51);
                Assert.That(midDone, Is.EqualTo(0), $"{kind}: yari surede montaj henuz bitmemeli.");
                Assert.That(svc.TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot asmMidSnap), Is.True);
                Assert.That(asmMidSnap.AssemblyProgress01, Is.EqualTo(0.5f).Within(1e-3f));

                // 5) Assembling -> Completed
                int finalDone = svc.StepAssembly(0.7f, completedBuf, frameIndex: 52);
                Assert.That(finalDone, Is.EqualTo(1), $"{kind}: sure dolunca montaj tamamlanmali.");
                Assert.That(completedBuf[0].SiteId, Is.EqualTo(siteId));
                Assert.That(completedBuf[0].Kind, Is.EqualTo(kind));
                Assert.That(completedBuf[0].Stage, Is.EqualTo(StationBlueprintStage.Completed));
                Assert.That(completedBuf[0].AssemblyProgress01, Is.EqualTo(1f).Within(1e-4f));

                // Gercek istasyon spawn edilip site kapatilir
                Assert.That(svc.TryMarkCompletedSpawned(siteId, spawnedStationEntityId: 900u + (uint)kind, frameIndex: 53), Is.True);
                Assert.That(svc.ActiveSiteCount, Is.EqualTo(0));

                // ActionTraceCategory.Station kayitlarini dogrula
                int evCount = trace.CopyRecent(events);
                Assert.That(evCount, Is.GreaterThanOrEqualTo(specCount + 5));

                bool sawPlaced = false;
                bool sawPartial = false;
                bool sawReady = false;
                bool sawAssembling = false;
                bool sawCompleted = false;
                for (int e = 0; e < evCount; e++)
                {
                    Assert.That(events[e].Category, Is.EqualTo(ActionTraceCategory.Station),
                        $"{kind}: tum sablon gecisleri ActionTraceCategory.Station olarak kaydedilmeli!");
                    if (events[e].NewState == (byte)StationBlueprintStage.PlacedGhost) sawPlaced = true;
                    if (events[e].NewState == (byte)StationBlueprintStage.PartialSlots) sawPartial = true;
                    if (events[e].NewState == (byte)StationBlueprintStage.ReadyToAssemble) sawReady = true;
                    if (events[e].NewState == (byte)StationBlueprintStage.Assembling) sawAssembling = true;
                    if (events[e].NewState == (byte)StationBlueprintStage.Completed) sawCompleted = true;
                }

                Assert.That(sawPlaced && sawPartial && sawReady && sawAssembling && sawCompleted, Is.True,
                    $"{kind}: tum durum gecisleri ActionTraceCategory.Station icinde gorulmeli!");
            }
        }

        [Test]
        public void WrongMaterialDelivery_IsRejected_DoesNotSetGreenTick_AndLogsBlockedStationTrace()
        {
            Span<ActionTraceEvent> events = stackalloc ActionTraceEvent[32];

            foreach (StationBlueprintKind kind in SixLegacyInstantStations)
            {
                var trace = new ActionTraceRingBuffer(64);
                var svc = new StationBlueprintService(trace);

                Assert.That(svc.BeginPlacementPreview(kind, 90f, frameIndex: 1), Is.True);
                Assert.That(svc.TryCommitPreviewAt(Vector3.Zero, out uint siteId, out _, frameIndex: 2), Is.True);

                // Hicbir istasyon sablonunun kabul etmedigi alakasiz malzeme: FoodWildBerries & WeaponSword
                InventoryItemKind[] wrongItems = { InventoryItemKind.FoodWildBerries, InventoryItemKind.WeaponSword, InventoryItemKind.PotionHealth };
                foreach (InventoryItemKind wrong in wrongItems)
                {
                    bool accepted = svc.TryDeliverMaterial(siteId, wrong, 1, out StationBlueprintDeliveryResult res, frameIndex: 3);
                    Assert.That(accepted, Is.False, $"{kind}: yanlis malzeme ({wrong}) kesinlikle reddedilmeli!");
                    Assert.That(res.Accepted, Is.False);
                    Assert.That(res.ReasonCode, Is.EqualTo(StationBlueprintReasonCodes.WrongMaterial));
                    Assert.That(res.StageAfter, Is.EqualTo(StationBlueprintStage.PlacedGhost));
                }

                Assert.That(svc.TryGetSiteSnapshot(siteId, out StationBlueprintSnapshot snap), Is.True);
                Assert.That(snap.FilledSlotCount, Is.EqualTo((byte)0));
                Assert.That(snap.FilledSlotMask, Is.EqualTo((ushort)0));

                // Blocked ActionTraceCategory.Station kaydini dogrula
                int evCount = trace.CopyRecent(events);
                bool foundBlockedWrongMat = false;
                for (int i = 0; i < evCount; i++)
                {
                    if (events[i].Category == ActionTraceCategory.Station &&
                        events[i].Outcome == ActionTraceOutcome.Blocked &&
                        events[i].ReasonCode == StationBlueprintReasonCodes.WrongMaterial)
                    {
                        foundBlockedWrongMat = true;
                        break;
                    }
                }
                Assert.That(foundBlockedWrongMat, Is.True, $"{kind}: yanlis malzeme reddi ActionTraceCategory.Station (Blocked) olarak loglanmali!");
            }
        }

        [Test]
        public void PromptEvaluation_MatchesActualExecution_AndCancelRefundsDeliveredParts()
        {
            var trace = new ActionTraceRingBuffer(64);
            var svc = new StationBlueprintService(trace);

            Assert.That(svc.BeginPlacementPreview(StationBlueprintKind.ConcreteMixingTrough, 0f, frameIndex: 1), Is.True);
            Assert.That(svc.TryCommitPreviewAt(new Vector3(4f, 1f, 3f), out uint siteId, out _, frameIndex: 2), Is.True);

            // Yanlis elde -> Blocked rozet
            var wrongCtx = new InteractionContext(
                Vector3.Zero, Vector3.UnitZ, new Vector3(4f, 1f, 3f), Vector3.UnitY, 2.0f,
                activeHotbarItem: InventoryItemKind.WeaponSword, activeHotbarCount: 1);
            InteractionEvaluation eval = default;
            svc.EvaluateSiteInteraction(siteId, in wrongCtx, ref eval);
            Assert.That(eval.HasBlockedCommand(InteractionCommandKind.PrimaryUseE, out ushort reason), Is.True);
            Assert.That(reason, Is.EqualTo(StationBlueprintReasonCodes.WrongMaterial));

            // Dogru elde (TimberPlank) -> calistirilabilir Parca Yerlestir rozeti
            var plankCtx = new InteractionContext(
                Vector3.Zero, Vector3.UnitZ, new Vector3(4f, 1f, 3f), Vector3.UnitY, 2.0f,
                activeHotbarItem: InventoryItemKind.TimberPlank, activeHotbarCount: 3);
            svc.EvaluateSiteInteraction(siteId, in plankCtx, ref eval);
            Assert.That(eval.HasExecutableCommand(InteractionCommandKind.PrimaryUseE), Is.True);

            // 2 kalas yerlestirip [K] ile iptal -> 2 kalas iade edilmeli!
            Assert.That(svc.TryDeliverMaterial(siteId, InventoryItemKind.TimberPlank, 1, out _, frameIndex: 3), Is.True);
            Assert.That(svc.TryDeliverMaterial(siteId, InventoryItemKind.TimberPlank, 1, out _, frameIndex: 4), Is.True);

            Span<(InventoryItemKind Item, ushort Count)> refundBuf = stackalloc (InventoryItemKind, ushort)[8];
            int refundEntries = svc.CopyDeliveredItemsForRefund(siteId, refundBuf);
            Assert.That(refundEntries, Is.EqualTo(2));
            Assert.That(refundBuf[0].Item, Is.EqualTo(InventoryItemKind.TimberPlank));
            Assert.That(refundBuf[1].Item, Is.EqualTo(InventoryItemKind.TimberPlank));

            Assert.That(svc.TryCancelOrDismantleSite(siteId, out _, frameIndex: 5), Is.True);
            Assert.That(svc.ActiveSiteCount, Is.EqualTo(0));
        }

        [Test]
        public void AllArchitecturalStationTypes_HaveValidBlueprintKindAndSlots()
        {
            ArchitecturalStationType[] allTypes = (ArchitecturalStationType[])Enum.GetValues(typeof(ArchitecturalStationType));
            Assert.That(allTypes.Length, Is.GreaterThanOrEqualTo(7));

            foreach (ArchitecturalStationType st in allTypes)
            {
                StationBlueprintKind kind = StationBlueprintKindExtensions.FromArchitecturalStationType(st);
                Assert.That(kind, Is.Not.EqualTo(StationBlueprintKind.None), $"{st} icin StationBlueprintKind eslesmesi eksik!");
                Assert.That(StationBlueprintKindExtensions.TryToArchitecturalStationType(kind, out ArchitecturalStationType back), Is.True);
                Assert.That(back, Is.EqualTo(st));

                ReadOnlySpan<StationBlueprintSlotSpec> specs = StationBlueprintService.GetSlotSpecsSpan(kind);
                Assert.That(specs.Length, Is.GreaterThanOrEqualTo(3), $"{kind} icin bilesen yuvalari eksik!");
            }
        }

        [Test]
        public void HotPath_EvaluateSnapshotAndStepAssembly_ZeroGcAllocation()
        {
            var trace = new ActionTraceRingBuffer(64);
            var svc = new StationBlueprintService(trace, assemblyDurationSec: 2.0f);
            Assert.That(svc.BeginPlacementPreview(StationBlueprintKind.MasonryKiln, 0f, frameIndex: 1), Is.True);
            Assert.That(svc.TryCommitPreviewAt(new Vector3(1f, 0f, 2f), out uint siteId, out _, frameIndex: 2), Is.True);

            var ctx = new InteractionContext(
                Vector3.Zero, Vector3.UnitZ, new Vector3(1f, 0f, 2f), Vector3.UnitY, 2.0f,
                activeHotbarItem: InventoryItemKind.RoughStoneChunk, activeHotbarCount: 4);
            InteractionEvaluation eval = default;
            Span<StationBlueprintSnapshot> snaps = stackalloc StationBlueprintSnapshot[4];
            Span<StationBlueprintSnapshot> doneBuf = stackalloc StationBlueprintSnapshot[4];

            // JIT isinma (2 tur)
            for (int w = 0; w < 2; w++)
            {
                svc.EvaluateSiteInteraction(siteId, in ctx, ref eval);
                svc.CopyActiveSiteSnapshots(snaps);
                svc.StepAssembly(0.016f, doneBuf, frameIndex: 3 + w);
            }

            long b1 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) svc.EvaluateSiteInteraction(siteId, in ctx, ref eval);
            long evalAlloc = GC.GetAllocatedBytesForCurrentThread() - b1;

            long b2 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) svc.CopyActiveSiteSnapshots(snaps);
            long snapAlloc = GC.GetAllocatedBytesForCurrentThread() - b2;

            long b3 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++) svc.StepAssembly(0.016f, doneBuf, frameIndex: 100 + i);
            long stepAlloc = GC.GetAllocatedBytesForCurrentThread() - b3;

            Assert.That(evalAlloc, Is.EqualTo(0L), $"EvaluateSiteInteraction 0 B GC olmali (olculen: {evalAlloc} B)!");
            Assert.That(snapAlloc, Is.EqualTo(0L), $"CopyActiveSiteSnapshots 0 B GC olmali (olculen: {snapAlloc} B)!");
            Assert.That(stepAlloc, Is.EqualTo(0L), $"StepAssembly 0 B GC olmali (olculen: {stepAlloc} B)!");
        }
    }
}
