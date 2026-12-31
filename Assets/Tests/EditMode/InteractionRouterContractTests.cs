#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Logging;
using Stratocraft.Interaction;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 2 Sozlesme Testleri:
    /// 1) Prompt == Action (Evaluate -> Badge[8] -> WorldInteractionPromptBuilder -> Execute),
    /// 2) DEC-01 / Bug #3 bakmadan [E] alma reddi + duvar okluzyonu + Holster kaynak kod bekcisi,
    /// 3) OnHoverEnter / OnHoverExit yasam dongusu + IModalInputGate kilidi,
    /// 4) 0 B/frame steady-state GC Alloc garantisi,
    /// 5) ActionTraceCategory.Interact onay/red telemetri kaydi.
    /// </summary>
    [TestFixture]
    public sealed class InteractionRouterContractTests
    {
        private sealed class FakeModalGate : IModalInputGate
        {
            public bool IsWorldInputBlocked { get; set; }
            public bool IsTypingInSearchField { get; set; }
            public string ActiveModalName { get; set; } = string.Empty;
        }

        private sealed class FakePlayerInput : IPlayerInputSource
        {
            public int PressedKeyCode;
            public int PressedMouseButton = -1;
            public bool IsShiftHeld { get; set; }

            public bool GetKeyDown(int keyCode) => keyCode != 0 && keyCode == PressedKeyCode;
            public bool GetKey(int keyCode) => keyCode != 0 && keyCode == PressedKeyCode;
            public bool GetKeyUp(int keyCode) => false;
            public bool GetMouseButtonDown(int button) => button >= 0 && button == PressedMouseButton;
            public bool GetMouseButton(int button) => button >= 0 && button == PressedMouseButton;

            public void Clear()
            {
                PressedKeyCode = 0;
                PressedMouseButton = -1;
                IsShiftHeld = false;
            }
        }

        private sealed class MockStationInteractable : IWorldInteractable
        {
            public const byte CmdLoad = 11;
            public const byte CmdForceWet = 12;
            public const byte CmdDismantle = 13;
            public const byte CmdHoldScoop = 14;

            public uint InteractableEntityId { get; }
            public byte CrosshairTargetKindCode { get; }
            public byte StateCode { get; set; } = 1;
            public bool BlockPrimaryLoad { get; set; }
            public bool RequireHoldOnPrimary { get; set; }
            public float PrimaryHoldDurationSec { get; set; } = 1.0f;

            public int HoverEnterCount { get; private set; }
            public int HoverExitCount { get; private set; }
            public int ExecuteCount { get; private set; }
            public InteractionCommandSpec LastExecutedCommand { get; private set; }

            public MockStationInteractable(uint entityId, byte kindCode = 6)
            {
                InteractableEntityId = entityId;
                CrosshairTargetKindCode = kindCode;
            }

            public void OnHoverEnter(in InteractionContext ctx) => HoverEnterCount++;
            public void OnHoverExit(uint previousEntityId) => HoverExitCount++;

            public void Evaluate(in InteractionContext ctx, ref InteractionEvaluation evaluation)
            {
                evaluation.HeaderTitle = "Sahra Ocagi";
                evaluation.TargetStateCode = StateCode;

                if (BlockPrimaryLoad)
                {
                    evaluation.TryAddBadge(new InteractionBadgeSpec(
                        commandKind: InteractionCommandKind.PrimaryUseE,
                        commandCode: CmdLoad,
                        promptCategoryCode: (byte)InteractionPromptCategory.BlockedReason,
                        actionGlyphCode: (byte)InteractionActionGlyph.BlockedStop,
                        keyBadge: "[E]",
                        shortLabel: "Eller Dolu",
                        priorityRank: 1,
                        isBlocked: true,
                        reasonCode: InteractionReasonCodes.HandsOccupied));
                }
                else
                {
                    evaluation.TryAddBadge(new InteractionBadgeSpec(
                        commandKind: InteractionCommandKind.PrimaryUseE,
                        commandCode: RequireHoldOnPrimary ? CmdHoldScoop : CmdLoad,
                        promptCategoryCode: (byte)InteractionPromptCategory.Station,
                        actionGlyphCode: (byte)InteractionActionGlyph.MoldBrick,
                        keyBadge: RequireHoldOnPrimary ? "[E 1.0s]" : "[E]",
                        shortLabel: RequireHoldOnPrimary ? "Kaz" : "Tugla Yukle",
                        priorityRank: 2,
                        isBlocked: false,
                        requiresHold: RequireHoldOnPrimary,
                        holdDurationSec: RequireHoldOnPrimary ? PrimaryHoldDurationSec : 0f));
                }

                evaluation.TryAddBadge(new InteractionBadgeSpec(
                    commandKind: InteractionCommandKind.AlternateUseShiftE,
                    commandCode: CmdForceWet,
                    promptCategoryCode: (byte)InteractionPromptCategory.BlockedReason,
                    actionGlyphCode: (byte)InteractionActionGlyph.BlockedStop,
                    keyBadge: "[Shift+E]",
                    shortLabel: "Islak Tugla",
                    priorityRank: 1,
                    isBlocked: true,
                    reasonCode: InteractionReasonCodes.WetBrickBlocked));

                evaluation.TryAddBadge(new InteractionBadgeSpec(
                    commandKind: InteractionCommandKind.DismantleK,
                    commandCode: CmdDismantle,
                    promptCategoryCode: (byte)InteractionPromptCategory.Station,
                    actionGlyphCode: (byte)InteractionActionGlyph.DismantleRecycle,
                    keyBadge: "[K]",
                    shortLabel: "Sok",
                    priorityRank: 4,
                    isBlocked: false));
            }

            public InteractionExecutionResult Execute(in InteractionContext ctx, in InteractionCommandSpec command)
            {
                ExecuteCount++;
                LastExecutedCommand = command;
                byte before = StateCode;
                StateCode = (byte)(StateCode + 1);
                return InteractionExecutionResult.Executed(
                    stateBefore: before,
                    stateAfter: StateCode,
                    feedbackMessage: command.ShortLabel,
                    numericPayload: command.CommandCode);
            }
        }

        [Test]
        public void PromptEqualsAction_RouterExecutesOnlyEvaluatedUnblockedCommands_AndSyncsToPromptBuilder()
        {
            var trace = new ActionTraceRingBuffer(64);
            var router = new InteractionRouter(trace);
            var station = new MockStationInteractable(entityId: 404u, kindCode: 6);
            var promptBuilder = new WorldInteractionPromptBuilder();

            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), Vector3.UnitZ, frameIndex: 10);
            bool hit = router.SubmitObbCandidate(station, new Vector3(0f, 1.6f, 2.0f), Quaternion.Identity, new Vector3(0.4f, 0.4f, 0.4f), 4.0f);
            Assert.That(hit, Is.True);
            router.CommitCrosshairFrame(
                activeHotbarItem: InventoryItemKind.AdobeBrick,
                activeHotbarCount: 4,
                carriedPrimaryItem: InventoryItemKind.AdobeBrick,
                carriedTotalCount: 4,
                activeCarryKindCode: 3);

            // 1) Prompt == Action rozet transferi (0-Tofu)
            Assert.That(router.ActiveBadgeCount, Is.EqualTo(3));
            promptBuilder.BeginFrame();
            bool submitted = Stage1InteractionRouterBridge.SubmitRouterBadgesToPromptBuilder(router, promptBuilder);
            Assert.That(submitted, Is.True);
            Assert.That(promptBuilder.HeaderTitle, Is.EqualTo("Sahra Ocagi"));
            int visible = promptBuilder.ResolveVisibleBadges(promptMode: 0, categoryMask: 0b0011_1111, isF3Open: false);
            Assert.That(visible, Is.EqualTo(3));
            Assert.That(promptBuilder.GetVisibleBadge(0).IsBlocked, Is.True); // PriorityRank=1 en basta
            Assert.That(promptBuilder.GetVisibleBadge(1).KeyBadge, Is.EqualTo("[E]"));
            Assert.That(promptBuilder.GetVisibleBadge(2).KeyBadge, Is.EqualTo("[K]"));

            // 2) [E] -> Evaluate() tarafindan onaylanan CmdLoad komutu calisir
            InteractionExecutionResult resE = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
            Assert.That(resE.Succeeded, Is.True);
            Assert.That(resE.Outcome, Is.EqualTo(ActionTraceOutcome.Executed));
            Assert.That(station.ExecuteCount, Is.EqualTo(1));
            Assert.That(station.LastExecutedCommand.CommandCode, Is.EqualTo(MockStationInteractable.CmdLoad));

            // 3) [Shift+E] -> Evaluate() engelli (WetBrickBlocked) oldugu icin Execute() ASLA cagrilmaz!
            InteractionExecutionResult resShiftE = router.DispatchCommand(InteractionCommandKind.AlternateUseShiftE);
            Assert.That(resShiftE.Succeeded, Is.False);
            Assert.That(resShiftE.Outcome, Is.EqualTo(ActionTraceOutcome.Blocked));
            Assert.That(resShiftE.ReasonCode, Is.EqualTo(InteractionReasonCodes.WetBrickBlocked));
            Assert.That(station.ExecuteCount, Is.EqualTo(1));

            // 4) [RMB] -> Evaluate() bu komut icin rozet uretmediginden Execute() ASLA cagrilmaz!
            InteractionExecutionResult resRmb = router.DispatchCommand(InteractionCommandKind.SecondaryRmb);
            Assert.That(resRmb.Succeeded, Is.False);
            Assert.That(resRmb.Outcome, Is.EqualTo(ActionTraceOutcome.Blocked));
            Assert.That(resRmb.ReasonCode, Is.EqualTo(InteractionReasonCodes.NoMatchingCommand));
            Assert.That(station.ExecuteCount, Is.EqualTo(1));

            // 5) Hold gerektiren komut erken basista reddedilir, sure dolunca calisir
            station.RequireHoldOnPrimary = true;
            station.PrimaryHoldDurationSec = 0.75f;
            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), Vector3.UnitZ, frameIndex: 11);
            router.SubmitObbCandidate(station, new Vector3(0f, 1.6f, 2.0f), Quaternion.Identity, new Vector3(0.4f, 0.4f, 0.4f), 4.0f);
            router.CommitCrosshairFrame(holdElapsedSec: 0.25f);
            InteractionExecutionResult earlyHold = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
            Assert.That(earlyHold.Outcome, Is.EqualTo(ActionTraceOutcome.Blocked));
            Assert.That(earlyHold.ReasonCode, Is.EqualTo(InteractionReasonCodes.HoldNotCompleted));
            Assert.That(station.ExecuteCount, Is.EqualTo(1));

            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), Vector3.UnitZ, frameIndex: 12);
            router.SubmitObbCandidate(station, new Vector3(0f, 1.6f, 2.0f), Quaternion.Identity, new Vector3(0.4f, 0.4f, 0.4f), 4.0f);
            router.CommitCrosshairFrame(holdElapsedSec: 0.80f);
            InteractionExecutionResult fullHold = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
            Assert.That(fullHold.Outcome, Is.EqualTo(ActionTraceOutcome.Executed));
            Assert.That(station.ExecuteCount, Is.EqualTo(2));
            Assert.That(station.LastExecutedCommand.CommandCode, Is.EqualTo(MockStationInteractable.CmdHoldScoop));
        }

        [Test]
        public void Dec01_LookingAwayOrBehindOrOccluded_RejectsInteractAndNeverPicksUpBlindly()
        {
            var trace = new ActionTraceRingBuffer(64);
            var router = new InteractionRouter(trace);
            var input = new FakePlayerInput();
            var behindItem = new MockStationInteractable(entityId: 701u, kindCode: 13);
            var sideItem = new MockStationInteractable(entityId: 702u, kindCode: 13);
            var occludedItem = new MockStationInteractable(entityId: 703u, kindCode: 13);

            // Kamera +Z yonune bakiyor; esyalar arkada (-Z, 0.8m), yanda (+X, 0.9m) ve duvarin arkasinda (+Z, 2.2m, duvar=1.2m)
            router.BeginCrosshairFrame(
                rayOrigin: new Vector3(0f, 1.6f, 0f),
                rayForward: Vector3.UnitZ,
                frameIndex: 20,
                maxReachM: 3.5f,
                worldOcclusionDistanceM: 1.2f);
            Assert.That(router.SubmitObbCandidate(behindItem, new Vector3(0f, 1.6f, -0.8f), Quaternion.Identity, new Vector3(0.25f, 0.25f, 0.25f), 3.2f), Is.False);
            Assert.That(router.SubmitObbCandidate(sideItem, new Vector3(0.9f, 1.6f, 0.2f), Quaternion.Identity, new Vector3(0.25f, 0.25f, 0.25f), 3.2f), Is.False);
            Assert.That(router.SubmitObbCandidate(occludedItem, new Vector3(0f, 1.6f, 2.2f), Quaternion.Identity, new Vector3(0.25f, 0.25f, 0.25f), 3.2f), Is.False);
            router.CommitCrosshairFrame();

            Assert.That(router.CurrentTarget, Is.Null);
            Assert.That(router.ActiveBadgeCount, Is.EqualTo(0));

            // Oyuncu bakmadan [E] basiyor -> 0 toplama + ActionTraceCategory.Interact NoTarget kaydi!
            input.PressedKeyCode = InteractionInputKeyBindings.Default.InteractKeyCode;
            bool polled = router.PollAndDispatch(input, InteractionInputKeyBindings.Default, out InteractionCommandKind triggered, out InteractionExecutionResult res);
            Assert.That(polled, Is.True);
            Assert.That(triggered, Is.EqualTo(InteractionCommandKind.PrimaryUseE));
            Assert.That(res.Succeeded, Is.False);
            Assert.That(res.Outcome, Is.EqualTo(ActionTraceOutcome.NoTarget));
            Assert.That(res.ReasonCode, Is.EqualTo(InteractionReasonCodes.LookingAwayRejectedDec01));
            Assert.That(behindItem.ExecuteCount, Is.EqualTo(0));
            Assert.That(sideItem.ExecuteCount, Is.EqualTo(0));
            Assert.That(occludedItem.ExecuteCount, Is.EqualTo(0));

            // HasDirectCrosshairHit == false zorla reddedilir
            var fakeCtx = new InteractionContext(Vector3.Zero, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitY, 1.0f, hasDirectCrosshairHit: false, frameIndex: 21);
            router.ResolveTargetAndEvaluate(behindItem, in fakeCtx);
            Assert.That(router.CurrentTarget, Is.Null);

            // Simdi gercekten bakinca OnHoverEnter -> Execute -> uzaklasinca OnHoverExit
            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), Vector3.UnitZ, frameIndex: 22, maxReachM: 3.5f, worldOcclusionDistanceM: 3.5f);
            Assert.That(router.SubmitObbCandidate(occludedItem, new Vector3(0f, 1.6f, 2.2f), Quaternion.Identity, new Vector3(0.25f, 0.25f, 0.25f), 3.2f), Is.True);
            router.CommitCrosshairFrame();
            Assert.That(router.CurrentTarget, Is.SameAs(occludedItem));
            Assert.That(occludedItem.HoverEnterCount, Is.EqualTo(1));
            Assert.That(occludedItem.HoverExitCount, Is.EqualTo(0));

            router.BeginCrosshairFrame(new Vector3(0f, 1.6f, 0f), -Vector3.UnitZ, frameIndex: 23, maxReachM: 3.5f, worldOcclusionDistanceM: 3.5f);
            router.CommitCrosshairFrame();
            Assert.That(router.CurrentTarget, Is.Null);
            Assert.That(occludedItem.HoverExitCount, Is.EqualTo(1));
        }

        [Test]
        public void Bug3RegressionGuard_HolsterController_MustNotHaveBlind32mProximityPickupFallback()
        {
            string repoRoot = ResolveRepoRoot();
            string holsterPath = Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1HolsterAndBackpackController.cs");
            Assert.That(File.Exists(holsterPath), Is.True);
            string src = File.ReadAllText(holsterPath);

            Assert.That(src, Does.Not.Contain("float bestDist = 3.2f;"),
                "Bug #3 regresyonu! Stage1HolsterAndBackpackController icinde kor 3.2m mesafe fallback'i yeniden eklenemez!");
            Assert.That(src, Does.Contain("int aimedIdx = FindAimedPlayerDroppedItemIndex(playerCamera, playerTransform.position, 3.15f);"),
                "Stage1HolsterAndBackpackController [E] yerden alma yalnizca merkez crosshair hedefi kullanmalidir!");
            Assert.That(src, Does.Contain("SingleCrosshairObbMath.TryIntersectRayObb("),
                "FindAimedPlayerDroppedItemIndex DEC-01 3B Ray-OBB slab kesisimi kullanmalidir!");
        }

        [Test]
        public void ModalInputGate_BlocksWorldInteraction_AndRecordsActionTraceInteract()
        {
            var trace = new ActionTraceRingBuffer(64);
            var modalGate = new FakeModalGate { IsWorldInputBlocked = true, ActiveModalName = "EscapeMenu" };
            var router = new InteractionRouter(trace, modalGate);
            var station = new MockStationInteractable(entityId: 901u);

            router.BeginCrosshairFrame(Vector3.Zero, Vector3.UnitZ, frameIndex: 30);
            router.SubmitObbCandidate(station, new Vector3(0f, 0f, 2f), Quaternion.Identity, new Vector3(0.5f, 0.5f, 0.5f), 4f);
            router.CommitCrosshairFrame();

            InteractionExecutionResult blockedByModal = router.DispatchCommand(InteractionCommandKind.PrimaryUseE);
            Assert.That(blockedByModal.Outcome, Is.EqualTo(ActionTraceOutcome.RejectedByModal));
            Assert.That(blockedByModal.ReasonCode, Is.EqualTo(InteractionReasonCodes.ModalBlocked));
            Assert.That(station.ExecuteCount, Is.EqualTo(0));

            Span<ActionTraceEvent> recent = stackalloc ActionTraceEvent[8];
            int copied = trace.CopyRecent(recent);
            Assert.That(copied, Is.EqualTo(1));
            Assert.That(recent[0].Category, Is.EqualTo(ActionTraceCategory.Interact));
            Assert.That(recent[0].Outcome, Is.EqualTo(ActionTraceOutcome.RejectedByModal));
            Assert.That(recent[0].TargetEntityId, Is.EqualTo(901u));
            Assert.That(recent[0].ReasonCode, Is.EqualTo(InteractionReasonCodes.ModalBlocked));
            Assert.That(recent[0].InputActionCode, Is.EqualTo((byte)InteractionCommandKind.PrimaryUseE));

            // Arama kutusunda yazarken de dunya etkilesimi kilitli kalir
            modalGate.IsWorldInputBlocked = false;
            modalGate.IsTypingInSearchField = true;
            InteractionExecutionResult blockedBySearch = router.DispatchCommand(InteractionCommandKind.DismantleK);
            Assert.That(blockedBySearch.Outcome, Is.EqualTo(ActionTraceOutcome.RejectedByModal));
            Assert.That(station.ExecuteCount, Is.EqualTo(0));
        }

        [Test]
        public void ActionTraceInteract_LogsApprovedAndRejectedEventsWithFullMetadata()
        {
            var trace = new ActionTraceRingBuffer(64);
            var router = new InteractionRouter(trace);
            var station = new MockStationInteractable(entityId: 515u, kindCode: 6);

            // 1) Bakmadan [E] -> NoTarget
            router.BeginCrosshairFrame(Vector3.Zero, -Vector3.UnitZ, frameIndex: 100);
            router.SubmitObbCandidate(station, new Vector3(0f, 0f, 2f), Quaternion.Identity, new Vector3(0.4f, 0.4f, 0.4f), 4f);
            router.CommitCrosshairFrame(activeHotbarItem: InventoryItemKind.FlintStone, activeHotbarCount: 1);
            router.DispatchCommand(InteractionCommandKind.PrimaryUseE);

            // 2) Bakarak engelli [Shift+E] -> Blocked
            router.BeginCrosshairFrame(Vector3.Zero, Vector3.UnitZ, frameIndex: 101);
            router.SubmitObbCandidate(station, new Vector3(0f, 0f, 2f), Quaternion.Identity, new Vector3(0.4f, 0.4f, 0.4f), 4f);
            router.CommitCrosshairFrame(activeHotbarItem: InventoryItemKind.FlintStone, activeHotbarCount: 1);
            router.DispatchCommand(InteractionCommandKind.AlternateUseShiftE);

            // 3) Bakarak onayli [E] -> Executed
            router.DispatchCommand(InteractionCommandKind.PrimaryUseE);

            Span<ActionTraceEvent> events = stackalloc ActionTraceEvent[8];
            int count = trace.CopyRecent(events);
            Assert.That(count, Is.EqualTo(3));

            Assert.That(events[0].Category, Is.EqualTo(ActionTraceCategory.Interact));
            Assert.That(events[0].Outcome, Is.EqualTo(ActionTraceOutcome.NoTarget));
            Assert.That(events[0].FrameIndex, Is.EqualTo(100));
            Assert.That(events[0].HeldItemKindId, Is.EqualTo((ushort)InventoryItemKind.FlintStone));

            Assert.That(events[1].Category, Is.EqualTo(ActionTraceCategory.Interact));
            Assert.That(events[1].Outcome, Is.EqualTo(ActionTraceOutcome.Blocked));
            Assert.That(events[1].TargetEntityId, Is.EqualTo(515u));
            Assert.That(events[1].ReasonCode, Is.EqualTo(InteractionReasonCodes.WetBrickBlocked));
            Assert.That(events[1].ChosenCommandCode, Is.EqualTo(MockStationInteractable.CmdForceWet));

            Assert.That(events[2].Category, Is.EqualTo(ActionTraceCategory.Interact));
            Assert.That(events[2].Outcome, Is.EqualTo(ActionTraceOutcome.Executed));
            Assert.That(events[2].TargetEntityId, Is.EqualTo(515u));
            Assert.That(events[2].StationStateBefore, Is.EqualTo(1));
            Assert.That(events[2].StationStateAfter, Is.EqualTo(2));
            Assert.That(events[2].ChosenCommandCode, Is.EqualTo(MockStationInteractable.CmdLoad));
            Assert.That(events[2].EvaluatedBadgeCount, Is.EqualTo(3));
        }

        [Test]
        public void InteractionRouter_SteadyStateHotPath_ZeroGcAllocationPerFrame()
        {
            var trace = new ActionTraceRingBuffer(1024);
            var modalGate = new Stage1ModalInputGate();
            var router = new InteractionRouter(trace, modalGate);
            var station = new MockStationInteractable(entityId: 888u);
            var input = new FakePlayerInput();
            var bindings = InteractionInputKeyBindings.Default;
            var promptBuilder = new WorldInteractionPromptBuilder();

            // Tier-1 JIT + OSR + GC sayaci isinmasi
            RunZeroGcHotFrames(modalGate, router, station, promptBuilder, input, in bindings, startFrame: 0, frameCount: 256);
            long w0 = GC.GetAllocatedBytesForCurrentThread();
            long w1 = GC.GetAllocatedBytesForCurrentThread();

            long before1 = GC.GetAllocatedBytesForCurrentThread();
            RunZeroGcHotFrames(modalGate, router, station, promptBuilder, input, in bindings, startFrame: 300, frameCount: 1000);
            long after1 = GC.GetAllocatedBytesForCurrentThread();

            long before2 = GC.GetAllocatedBytesForCurrentThread();
            RunZeroGcHotFrames(modalGate, router, station, promptBuilder, input, in bindings, startFrame: 1300, frameCount: 1000);
            long after2 = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after1 - before1, Is.EqualTo(0L),
                $"Run1: w={w1 - w0}, run1={after1 - before1}, run2={after2 - before2}");
            Assert.That(after2 - before2, Is.EqualTo(0L),
                $"Run2: w={w1 - w0}, run1={after1 - before1}, run2={after2 - before2}");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunZeroGcHotFrames(
            Stage1ModalInputGate modalGate,
            InteractionRouter router,
            MockStationInteractable station,
            WorldInteractionPromptBuilder promptBuilder,
            FakePlayerInput input,
            in InteractionInputKeyBindings bindings,
            int startFrame,
            int frameCount)
        {
            for (int i = 0; i < frameCount; i++)
            {
                int frameIndex = startFrame + i;
                modalGate.Update(ActiveModalFlags.None);
                router.BeginCrosshairFrame(Vector3.Zero, Vector3.UnitZ, frameIndex: frameIndex);
                router.SubmitObbCandidate(station, new Vector3(0f, 0f, 2f), Quaternion.Identity, new Vector3(0.5f, 0.5f, 0.5f), 4f);
                router.CommitCrosshairFrame(activeHotbarItem: InventoryItemKind.AdobeBrick, activeHotbarCount: 2);

                promptBuilder.BeginFrame();
                Stage1InteractionRouterBridge.SubmitRouterBadgesToPromptBuilder(router, promptBuilder);
                int vis = promptBuilder.ResolveVisibleBadges(0, 0b0011_1111, false);
                if (vis <= 0) Assert.Fail("Rozet bekleniyordu.");

                if ((i & 3) == 0)
                {
                    input.PressedKeyCode = bindings.InteractKeyCode;
                    router.PollAndDispatch(input, in bindings, out _, out _);
                    input.Clear();
                }
                else
                {
                    router.PollAndDispatch(input, in bindings, out _, out _);
                }
            }
        }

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
    }
}
