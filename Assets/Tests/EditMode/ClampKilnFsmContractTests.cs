#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Logging;
using Stratocraft.Interaction;
using Stratocraft.Physics.Materials;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 2 (DOK4 §5 &amp; Bug #1): ClampKiln 8-Durumlu Acik FSM + Prompt == Action + IWorldInteractable Sozlesme Testleri.
    /// Hem Unity 6 EditMode hem de .NET 10 StandaloneCoreTests altinda kosar:
    /// 1) Enum.GetValues&lt;ClampKilnFsmState&gt; 8 durum tamligi (Empty -> Loading -> ReadyToSeal -> SealedNeedsFuel -> SealedReadyToFire -> Firing -> Cooldown -> Done),
    /// 2) Empty -> Loading -> 12/16 eksik -> 16/16+yakit eksik -> atesleyici eksik -> dolu el -> ReadyToFire -> Firing -> Cooldown -> Done tam yasam dongusu Prompt == Action dogrulamasi,
    /// 3) Bug #1: Kurutma rafindan alinan kuru GreenBrickStack (&lt;=%8 nem) icin ASLA "ISLAK &gt;%8" uretmemesi; gercek &gt;%8 nemde [E] engel + [Shift+E] "Zorla Islak" uretmesi; bos ocakta cifte [E] rozeti uretmemesi,
    /// 4) Siva oncesi ve siva sonrasi (MudSealed) yakit acik / tugla kilitli net etiket + ActionTraceCategory.Station / Interact kaydi,
    /// 5) InteractionRouter + ClampKilnWorldInteractable DEC-01 (bakmadan [E] reddi) + 0 B/kare kararli-durum GC Alloc garantisi.
    /// </summary>
    [TestFixture]
    public sealed class ClampKilnFsmContractTests
    {
        private static InteractionContext MakeAimedCtx(
            InventoryItemKind hotbarItem = InventoryItemKind.Empty,
            ushort hotbarCount = 0,
            byte carryKindCode = 0,
            InventoryItemKind carriedItem = InventoryItemKind.Empty,
            ushort carriedCount = 0,
            float carriedMoisture01 = 0f,
            bool handsOccupied = false,
            bool isCreative = false,
            bool isShiftHeld = false,
            int frameIndex = 1)
        {
            return new InteractionContext(
                cameraOrigin: new Vector3(0f, 1.6f, -2.0f),
                cameraForward: Vector3.UnitZ,
                hitPoint: new Vector3(0f, 0.8f, 0f),
                hitNormal: -Vector3.UnitZ,
                hitDistanceM: 2.0f,
                hasDirectCrosshairHit: true,
                activeHotbarItem: hotbarItem,
                activeHotbarCount: hotbarCount,
                activeCarryKindCode: carryKindCode,
                carriedPrimaryItem: carriedItem,
                carriedTotalCount: carriedCount,
                carriedMoisture01: carriedMoisture01,
                hasHandsOccupied: handsOccupied,
                isCreativeMode: isCreative,
                isShiftHeld: isShiftHeld,
                holdElapsedSec: 0f,
                frameIndex: frameIndex);
        }

        private static void AssertNeverEmitsAtesle950C(in InteractionEvaluation eval, string contextLabel)
        {
            for (int i = 0; i < eval.BadgeCount; i++)
            {
                InteractionBadgeSpec b = eval[i];
                Assert.That(b.ShortLabel, Is.Not.EqualTo("Atesle 950C"),
                    $"[{contextLabel}] Eksik/engelli kosulda ASLA 'Atesle 950C' rozeti uretilmemelidir!");
                Assert.That((ClampKilnCommandCode)b.CommandCode, Is.Not.EqualTo(ClampKilnCommandCode.IgniteSealed950C),
                    $"[{contextLabel}] IgniteSealed950C komutu acik olmamalidir!");
            }
        }

        private static InteractionExecutionResult AssertPromptMatchesAction(
            ClampKilnWorldInteractable interactable,
            in InteractionContext ctx,
            InteractionCommandKind key,
            bool expectedExecutable,
            ClampKilnCommandCode expectedCommandCode = ClampKilnCommandCode.None,
            ushort expectedBlockedReason = InteractionReasonCodes.None,
            string? expectedLabelSubstring = null)
        {
            InteractionEvaluation eval = default;
            interactable.Evaluate(in ctx, ref eval);

            bool found = eval.TryResolveCommand(key, out InteractionCommandSpec cmd);
            Assert.That(found, Is.True, $"Evaluate() icinde {key} icin bir rozet/karar uretilmeliydi!");
            Assert.That(cmd.IsExecutable, Is.EqualTo(expectedExecutable),
                $"Prompt IsExecutable ({cmd.IsExecutable}, label='{cmd.ShortLabel}') != beklenen ({expectedExecutable})!");

            if (expectedLabelSubstring != null)
            {
                Assert.That(cmd.ShortLabel, Does.Contain(expectedLabelSubstring));
            }

            if (expectedExecutable)
            {
                Assert.That((ClampKilnCommandCode)cmd.CommandCode, Is.EqualTo(expectedCommandCode));
            }
            else if (expectedBlockedReason != InteractionReasonCodes.None)
            {
                Assert.That(cmd.ReasonCode, Is.EqualTo(expectedBlockedReason));
            }

            InteractionExecutionResult exec = interactable.Execute(in ctx, in cmd);
            Assert.That(exec.Succeeded, Is.EqualTo(cmd.IsExecutable),
                $"PROMPT != ACTION IHLALI! Prompt IsExecutable={cmd.IsExecutable} ('{cmd.ShortLabel}') iken Execute Succeeded={exec.Succeeded} ('{exec.FeedbackMessage}')!");

            if (expectedExecutable)
            {
                Assert.That(exec.Outcome, Is.EqualTo(ActionTraceOutcome.Executed));
            }
            else
            {
                Assert.That(exec.Outcome, Is.EqualTo(ActionTraceOutcome.Blocked));
                if (expectedBlockedReason != InteractionReasonCodes.None)
                {
                    Assert.That(exec.ReasonCode, Is.EqualTo(expectedBlockedReason));
                }
            }

            return exec;
        }

        [Test]
        public void ClampKilnFsmState_EnumGetValues_HasExact8CanonicalStates()
        {
            ClampKilnFsmState[] states = (ClampKilnFsmState[])Enum.GetValues(typeof(ClampKilnFsmState));
            Assert.That(states.Length, Is.EqualTo(8));
            Assert.That((byte)ClampKilnFsmState.Empty, Is.EqualTo(0));
            Assert.That((byte)ClampKilnFsmState.Loading, Is.EqualTo(1));
            Assert.That((byte)ClampKilnFsmState.ReadyToSeal, Is.EqualTo(2));
            Assert.That((byte)ClampKilnFsmState.SealedNeedsFuel, Is.EqualTo(3));
            Assert.That((byte)ClampKilnFsmState.SealedReadyToFire, Is.EqualTo(4));
            Assert.That((byte)ClampKilnFsmState.Firing, Is.EqualTo(5));
            Assert.That((byte)ClampKilnFsmState.Cooldown, Is.EqualTo(6));
            Assert.That((byte)ClampKilnFsmState.Done, Is.EqualTo(7));
        }

        [Test]
        public void FullLifecycle_Empty_Loading_12Of16_16NeedsFuel_MissingIgniter_FullHands_ReadyToFire_Firing_Cooldown_Done_PromptEqualsAction()
        {
            var trace = new ActionTraceRingBuffer(128);
            ClampKilnRecord initial = BrickAndCeramicProcessCore.CreateEmptyClampKiln(isPermanentMasonryKiln: false);
            var kiln = new ClampKilnWorldInteractable(kilnEntityId: 42u, initialRecord: in initial, traceSink: trace);

            // 1) EMPTY (0/64 tugla, 0/4 yakit)
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Empty));
            InteractionContext emptyHandsCtx = MakeAimedCtx(frameIndex: 1);
            InteractionEvaluation evalEmpty = default;
            kiln.Evaluate(in emptyHandsCtx, ref evalEmpty);
            AssertNeverEmitsAtesle950C(in evalEmpty, "Empty");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingBricks,
                expectedLabelSubstring: "Tugla 0/16");

            // Bug #1 regresyonu: Bos ocakta ayni anda 2 celiskili [E] rozeti ASLA uretilmez!
            int primaryEBadgeCount = 0;
            for (int i = 0; i < evalEmpty.BadgeCount; i++)
            {
                if (evalEmpty[i].CommandKind == InteractionCommandKind.PrimaryUseE) primaryEBadgeCount++;
            }
            Assert.That(primaryEBadgeCount, Is.EqualTo(1), "Bos ocakta yalnizca TEK [E] rozeti uretilmelidir!");

            // 2) LOADING: 3 parti x 4 kuru tugla (GreenBrickStack, %5 nem <= %8) -> 4 -> 8 -> 12/16 eksik!
            InteractionContext dryBricksInHandsCtx = MakeAimedCtx(
                carryKindCode: ClampKilnEvalInput.CarryKindGreenBrickStack,
                carriedItem: InventoryItemKind.AdobeBrick,
                carriedCount: 4,
                carriedMoisture01: 0.05f,
                handsOccupied: true,
                frameIndex: 2);

            for (int batch = 1; batch <= 3; batch++)
            {
                AssertPromptMatchesAction(
                    kiln, in dryBricksInHandsCtx, InteractionCommandKind.PrimaryUseE,
                    expectedExecutable: true,
                    expectedCommandCode: ClampKilnCommandCode.LoadDryBricks,
                    expectedLabelSubstring: "Kuru Tugla Diz");
                Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Loading));
            }
            Assert.That(kiln.LocalRecordRef.TotalLoadedBricks, Is.EqualTo(12));

            // 3) 12/16 EKSIK TUGLA: Eller bosken (hatta yakit ve cakmaktasi varken bile!) ASLA "Atesle 950C" uretmez -> "Tugla 12/16"
            kiln.LocalEnvRef.HasFlintInInventory = true;
            InteractionEvaluation eval12 = default;
            kiln.Evaluate(in emptyHandsCtx, ref eval12);
            AssertNeverEmitsAtesle950C(in eval12, "12/16 MissingBricks");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingBricks,
                expectedLabelSubstring: "Tugla 12/16");

            // 4) 16/16 TUGLA -> READY TO SEAL (sivasiz, yakit 0/4 eksik)
            AssertPromptMatchesAction(
                kiln, in dryBricksInHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.LoadDryBricks);
            Assert.That(kiln.LocalRecordRef.TotalLoadedBricks, Is.EqualTo(16));
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.ReadyToSeal));

            // Sivasizken yakit eksik -> "Yakit 0/4"
            InteractionEvaluation evalUnsealedNoFuel = default;
            kiln.Evaluate(in emptyHandsCtx, ref evalUnsealedNoFuel);
            Assert.That(evalUnsealedNoFuel.HeaderTitle, Does.Contain("Sivasiz:Yakit+Tugla Acik"));
            AssertNeverEmitsAtesle950C(in evalUnsealedNoFuel, "Unsealed 16/16 Fuel 0/4");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingFuel,
                expectedLabelSubstring: "Yakit 0/4");

            // Kil ile siva kapatma: sivadan once rozet acikca "Siva (Yakit Acik)" gosterir!
            InteractionContext holdClayCtx = MakeAimedCtx(
                hotbarItem: InventoryItemKind.ClayLump,
                hotbarCount: 2,
                frameIndex: 5);
            AssertPromptMatchesAction(
                kiln, in holdClayCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.SealWithMud,
                expectedLabelSubstring: "Siva (Yakit Acik)");

            // 5) SEALED NEEDS FUEL (16/16 tugla + sivali + yakit 0/4 eksik!)
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.SealedNeedsFuel));
            InteractionEvaluation evalSealedNoFuel = default;
            kiln.Evaluate(in emptyHandsCtx, ref evalSealedNoFuel);
            Assert.That(evalSealedNoFuel.HeaderTitle, Does.Contain("Sivali 950C:Yakit Acik, Tugla Kilitli"));
            AssertNeverEmitsAtesle950C(in evalSealedNoFuel, "SealedNeedsFuel 0/4");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingFuel,
                expectedLabelSubstring: "Yakit 0/4 (Acik)");

            // Sivaliyken kuru tugla eklemeye calismak engellenir ("Sivali (Shift+E Ac)"), ama [Shift+E] "Siva Ac" calisir!
            AssertPromptMatchesAction(
                kiln, in dryBricksInHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.TargetAlreadySealed,
                expectedLabelSubstring: "Sivali");

            // Sivaliyken ates agzindan 4x yakit eklenir ("Ates Agzi Yakit") -> SEALED READY TO FIRE!
            InteractionContext holdFirewoodCtx = MakeAimedCtx(
                hotbarItem: InventoryItemKind.SplitFirewood,
                hotbarCount: 8,
                frameIndex: 6);
            for (int f = 0; f < 4; f++)
            {
                AssertPromptMatchesAction(
                    kiln, in holdFirewoodCtx, InteractionCommandKind.PrimaryUseE,
                    expectedExecutable: true,
                    expectedCommandCode: ClampKilnCommandCode.AddFuel,
                    expectedLabelSubstring: "Ates Agzi Yakit");
            }
            Assert.That(kiln.LocalRecordRef.FuelUnitsLoaded, Is.EqualTo(4));
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.SealedReadyToFire));

            // 6) ATESLEYICI EKSIK: Flint yok, kuru Torch yok -> ASLA "Atesle 950C" uretmez ("Atesleyici Yok" & "Mesale Islak")!
            kiln.LocalEnvRef.HasFlintInInventory = false;
            kiln.LocalEnvRef.HasDryTorchActive = false;
            kiln.LocalEnvRef.IsTorchWetBlocked = false;
            InteractionEvaluation evalNoIgn = default;
            kiln.Evaluate(in emptyHandsCtx, ref evalNoIgn);
            AssertNeverEmitsAtesle950C(in evalNoIgn, "MissingIgniter");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingIgniter,
                expectedLabelSubstring: "Atesleyici Yok");

            kiln.LocalEnvRef.IsTorchWetBlocked = true;
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.MissingIgniter,
                expectedLabelSubstring: "Mesale Islak");
            kiln.LocalEnvRef.IsTorchWetBlocked = false;

            // 7) DOLU EL REDDI: Cakmaktasi var ama kucakta kova/yuk tasiyor -> ASLA "Atesle 950C" uretmez ("Eller Dolu")!
            kiln.LocalEnvRef.HasFlintInInventory = true;
            InteractionContext carryingBucketCtx = MakeAimedCtx(
                carryKindCode: 8, // DualBuckets
                carriedItem: InventoryItemKind.QuicklimePowder,
                carriedCount: 1,
                handsOccupied: true,
                frameIndex: 8);
            InteractionEvaluation evalFullHands = default;
            kiln.Evaluate(in carryingBucketCtx, ref evalFullHands);
            AssertNeverEmitsAtesle950C(in evalFullHands, "FullHands");
            AssertPromptMatchesAction(
                kiln, in carryingBucketCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.HandsOccupied,
                expectedLabelSubstring: "Eller Dolu");

            // 8) SEALED READY TO FIRE + CAKMAKTASI + BOS EL -> "Atesle 950C" -> FIRING!
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.IgniteSealed950C,
                expectedLabelSubstring: "Atesle 950C");
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Firing));

            // 9) FIRING: Yanarken [E] ve [K] engellidir
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.KilnCurrentlyFiring,
                expectedLabelSubstring: "Yaniyor");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.DismantleK,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.KilnTooHot);

            // 10) Pisme tamamlanir (950C) -> COOLDOWN (>= 65C)
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(
                ref kiln.LocalRecordRef,
                dtSeconds: BrickAndCeramicProcessCore.ClampKilnFiringDurationSec,
                forcedTargetTempC: 950f,
                ambientTempC: 20f);
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Cooldown));
            Assert.That(kiln.LocalRecordRef.RemainingToUnload, Is.EqualTo(16));

            // Cooldown sirasinda ciplak el [E] engelli ("Sicak"), Masa yoksa [Shift+E] engelli ("Demir Masa Yok")
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.KilnTooHot,
                expectedLabelSubstring: "Sicak");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.AlternateUseShiftE,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.MissingIronTongs,
                expectedLabelSubstring: "Demir Masa Yok");

            // Demir Masa hazirken [Shift+E] sicak bosaltir (4 adet: 16 -> 12)
            kiln.LocalEnvRef.HasIronTongsReady = true;
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.AlternateUseShiftE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.UnloadHotWithTongs,
                expectedLabelSubstring: "Masa ile Al");
            Assert.That(kiln.LocalRecordRef.RemainingToUnload, Is.EqualTo(12));

            // 11) Soguma (< 65C) -> DONE!
            BrickAndCeramicProcessCore.StepKilnFiringAndCooldown(ref kiln.LocalRecordRef, dtSeconds: 660f, ambientTempC: 20f);
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Done));

            // Eller doluyken pismis tugla bosaltma engellenir ("Eller Dolu")
            AssertPromptMatchesAction(
                kiln, in carryingBucketCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.HandsOccupied,
                expectedLabelSubstring: "Eller Dolu");

            // Kalan 12 pismis tuglayi 3x4 bosaltma sirasinda [K] "Once Bosalt" ile engellidir
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.DismantleK,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.KilnNotEmptyForDismantle);

            for (int u = 0; u < 3; u++)
            {
                AssertPromptMatchesAction(
                    kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                    expectedExecutable: true,
                    expectedCommandCode: ClampKilnCommandCode.UnloadCoolBricks,
                    expectedLabelSubstring: "Tugla Al");
            }
            Assert.That(kiln.LocalRecordRef.RemainingToUnload, Is.EqualTo(0));

            // 0 tugla kaldiginda [E] "Bosaltildi" engelli, [K] "Sok" calisir!
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: ClampKilnReasonCodes.NothingToUnload,
                expectedLabelSubstring: "Bosaltildi");
            AssertPromptMatchesAction(
                kiln, in emptyHandsCtx, InteractionCommandKind.DismantleK,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.DismantleEmptyKiln,
                expectedLabelSubstring: "Sok");
            Assert.That(kiln.IsDismantled, Is.True);

            // ActionTraceCategory.Station olaylari hem Executed hem Blocked olarak kaydedilmis olmalidir
            Assert.That(trace.Count, Is.GreaterThanOrEqualTo(15));
            Span<ActionTraceEvent> events = stackalloc ActionTraceEvent[64];
            int copied = trace.CopyRecent(events);
            bool sawStationExec = false;
            bool sawStationBlock = false;
            for (int i = 0; i < copied; i++)
            {
                if (events[i].Category == ActionTraceCategory.Station)
                {
                    if (events[i].Outcome == ActionTraceOutcome.Executed) sawStationExec = true;
                    if (events[i].Outcome == ActionTraceOutcome.Blocked) sawStationBlock = true;
                }
            }
            Assert.That(sawStationExec, Is.True);
            Assert.That(sawStationBlock, Is.True);
        }

        [Test]
        public void Bug1_WetVsDryGreenBrickStack_AndUnsealWithdraw_PromptEqualsAction()
        {
            ClampKilnRecord initial = BrickAndCeramicProcessCore.CreateEmptyClampKiln();
            var kiln = new ClampKilnWorldInteractable(7u, in initial);

            // 1) Islak yas tugla (%22 > %8): [E] engelli ("ISLAK >%8"), [Shift+E] acik ("Zorla Islak")
            InteractionContext wetCtx = MakeAimedCtx(
                carryKindCode: ClampKilnEvalInput.CarryKindGreenBrickStack,
                carriedItem: InventoryItemKind.AdobeBrick,
                carriedCount: 4,
                carriedMoisture01: 0.22f,
                handsOccupied: true);

            AssertPromptMatchesAction(
                kiln, in wetCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: false,
                expectedBlockedReason: InteractionReasonCodes.WetBrickBlocked,
                expectedLabelSubstring: "ISLAK >%8");

            AssertPromptMatchesAction(
                kiln, in wetCtx, InteractionCommandKind.AlternateUseShiftE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.ForceLoadWetBricks,
                expectedLabelSubstring: "Zorla Islak");
            Assert.That(kiln.LocalRecordRef.TotalLoadedBricks, Is.EqualTo(4));
            Assert.That(kiln.LocalRecordRef.HasWetBrickSteamWarning, Is.True);

            // 2) [Shift+E] Geri Al -> 4 islak tugla geri cekilir, ocak tekrar Empty (0/64) olur
            InteractionContext emptyHands = MakeAimedCtx();
            AssertPromptMatchesAction(
                kiln, in emptyHands, InteractionCommandKind.AlternateUseShiftE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.WithdrawUnfiredBricks,
                expectedLabelSubstring: "Geri Al");
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.Empty));

            // 3) Kurutma rafindan alinan TAM KURU GreenBrickStack (%5 <= %8): [E] "Kuru Tugla Diz" ACIK olmali!
            InteractionContext driedRackBricksCtx = MakeAimedCtx(
                carryKindCode: ClampKilnEvalInput.CarryKindGreenBrickStack,
                carriedItem: InventoryItemKind.AdobeBrick,
                carriedCount: 4,
                carriedMoisture01: 0.05f,
                handsOccupied: true);

            AssertPromptMatchesAction(
                kiln, in driedRackBricksCtx, InteractionCommandKind.PrimaryUseE,
                expectedExecutable: true,
                expectedCommandCode: ClampKilnCommandCode.LoadDryBricks,
                expectedLabelSubstring: "Kuru Tugla Diz");
            Assert.That(kiln.LocalRecordRef.HasWetBrickSteamWarning, Is.False);
        }

        [Test]
        public void InteractionRouter_Integration_Dec01LookingAwayRejected_AndSteadyStateZeroGcAlloc()
        {
            var trace = new ActionTraceRingBuffer(256);
            var router = new InteractionRouter(traceSink: trace);
            ClampKilnRecord initial = BrickAndCeramicProcessCore.CreateEmptyClampKiln();
            initial.TotalLoadedBricks = 16;
            initial.MudSealed = true;
            initial.FuelUnitsLoaded = 2; // SealedNeedsFuel (2/4)
            var kiln = new ClampKilnWorldInteractable(99u, in initial, traceSink: trace);
            kiln.LocalEnvRef.HasFlintInInventory = true;

            Vector3 kilnPos = new Vector3(0f, 0.7f, 2.2f);
            Vector3 kilnHalfExt = new Vector3(0.85f, 0.70f, 0.85f);

            // 1) DEC-01: Oyuncu arkaya (-Z) bakarken 2.2m uzaktaki ocaga [E] basarsa NoTarget doner ve yakit DEGISMEZ!
            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), -Vector3.UnitZ, frameIndex: 10);
            bool hitLookingAway = router.SubmitObbCandidate(kiln, kilnPos, Quaternion.Identity, kilnHalfExt);
            router.CommitCrosshairFrame(activeHotbarItem: InventoryItemKind.SplitFirewood, activeHotbarCount: 4);
            Assert.That(hitLookingAway, Is.False);

            InteractionExecutionResult awayRes = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
            Assert.That(awayRes.Outcome, Is.EqualTo(ActionTraceOutcome.NoTarget));
            Assert.That(kiln.LocalRecordRef.FuelUnitsLoaded, Is.EqualTo(2));

            // 2) Merkeze (+Z, ocaga dogru) bakarken [E] basinca ates agzindan yakit eklenir (2 -> 3 -> 4 -> SealedReadyToFire)!
            Vector3 aimDir = Vector3.Normalize(kilnPos - new Vector3(0f, 1.6f, 0f));
            for (int step = 0; step < 2; step++)
            {
                router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), aimDir, frameIndex: 11 + step);
                Assert.That(router.SubmitObbCandidate(kiln, kilnPos, Quaternion.Identity, kilnHalfExt), Is.True);
                router.CommitCrosshairFrame(activeHotbarItem: InventoryItemKind.SplitFirewood, activeHotbarCount: 4);
                InteractionExecutionResult fuelRes = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
                Assert.That(fuelRes.Succeeded, Is.True);
            }
            Assert.That(kiln.CurrentFsmState, Is.EqualTo(ClampKilnFsmState.SealedReadyToFire));

            // 3) Kararli-durum 0 B/kare GC Alloc testi (.NET 10 JIT + GC sayac isinmasi + 256 kare olcum)
            RunSteadyStateHoverFrames(router, kiln, kilnPos, kilnHalfExt, aimDir, startFrame: 20, frameCount: 256);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long empty0 = GC.GetAllocatedBytesForCurrentThread();
            long empty1 = GC.GetAllocatedBytesForCurrentThread();

            InteractionContext steadyCtx = MakeAimedCtx(frameIndex: 350);
            InteractionEvaluation steadyEval = default;
            kiln.Evaluate(in steadyCtx, ref steadyEval);
            long eval0 = GC.GetAllocatedBytesForCurrentThread();
            for (int e = 0; e < 256; e++)
            {
                kiln.Evaluate(in steadyCtx, ref steadyEval);
            }
            long eval1 = GC.GetAllocatedBytesForCurrentThread();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            RunSteadyStateHoverFrames(router, kiln, kilnPos, kilnHalfExt, aimDir, startFrame: 400, frameCount: 256);
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(eval1 - eval0, Is.EqualTo(0L),
                $"ClampKilnEvaluator.Evaluate 256 karede 0 B GC uretmelidir (emptyDelta={empty1 - empty0})!");
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L),
                $"ClampKilnEvaluator + ClampKilnWorldInteractable + InteractionRouter kararli-durum Evaluate dongusu 0 B/kare GC uretmelidir (emptyDelta={empty1 - empty0}, evalDelta={eval1 - eval0})!");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunSteadyStateHoverFrames(
            InteractionRouter router,
            ClampKilnWorldInteractable kiln,
            Vector3 kilnPos,
            Vector3 kilnHalfExt,
            Vector3 aimDir,
            int startFrame,
            int frameCount)
        {
            Vector3 origin = new Vector3(0f, 1.6f, 0f);
            for (int f = 0; f < frameCount; f++)
            {
                router.BeginCrosshairFrame(origin, aimDir, frameIndex: startFrame + f);
                router.SubmitObbCandidate(kiln, kilnPos, Quaternion.Identity, kilnHalfExt);
                router.CommitCrosshairFrame();
            }
        }
    }
}
