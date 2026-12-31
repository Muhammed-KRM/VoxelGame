#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Items;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Dalga Q1 / Q2 / Q3 (feat/qa-deepening-fixes) deterministik .NET 10 regresyon ve sozlesme testleri.
    /// Tum P0/P1 hata duzeltmelerini, derinlestirilen mekanikleri ve 0 B/kare GC garantisini dogrular.
    /// </summary>
    [TestFixture]
    public sealed class QaDeepeningRegressionTests
    {
        private const uint TrailingSidecarSentinel = 0x494E5452u;

        private readonly struct FlatProbe : ITerrainProbeSource
        {
            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = 20f,
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }

        private static string FindRepoRoot()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Stratocraft.sln")) ||
                    Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Stratocraft")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            Assert.Fail("Repository root could not be resolved dynamically.");
            return string.Empty;
        }

        [Test]
        public void QA_01_HudNotificationStack_PriorityOrdering_Max3Visible_Expiry_AndZeroGcSteadyState()
        {
            var stack = new Stage1HudNotificationStack();
            stack.Push("Bilgi 1", HudToastSeverity.Info, 4.0f);
            stack.Push("Basari ✅", Stage1HudNotificationStack.ClassifyFeedbackSeverity("✅ Tamamlandı"), 4.0f);
            stack.Push("Uyari ⚠️", Stage1HudNotificationStack.ClassifyFeedbackSeverity("⚠️ Eksik malzeme"), 4.0f);
            stack.Push("Hata ❌", Stage1HudNotificationStack.ClassifyFeedbackSeverity("❌ Engellendi"), 4.0f);

            var visible = new HudToastEntry[Stage1HudNotificationStack.MaxVisibleLines];
            int count = stack.CopyTopVisibleNonAlloc(visible);
            Assert.That(count, Is.EqualTo(3));
            Assert.That(visible[0].Severity, Is.EqualTo(HudToastSeverity.Error));
            Assert.That(visible[1].Severity, Is.EqualTo(HudToastSeverity.Warning));
            Assert.That(visible[2].Severity, Is.EqualTo(HudToastSeverity.Success));

            long allocBytes = MeasureToastStackZeroGc(stack, visible);
            Assert.That(allocBytes, Is.EqualTo(0L), "HudNotificationStack Tick + CopyTopVisibleNonAlloc must allocate 0 B/frame.");

            stack.Tick(5.0f);
            Assert.That(stack.ActiveCount, Is.EqualTo(0));
            Assert.That(stack.CopyTopVisibleNonAlloc(visible), Is.EqualTo(0));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureToastStackZeroGc(Stage1HudNotificationStack stack, HudToastEntry[] scratch)
        {
            for (int w = 0; w < 8; w++)
            {
                stack.Tick(0.001f);
                _ = stack.CopyTopVisibleNonAlloc(scratch);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                stack.Tick(0.001f);
                _ = stack.CopyTopVisibleNonAlloc(scratch);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void QA_02_ModalInputPolicy_TruthTable_CursorLock_OnGuiEvents_AndSurvivalDebugKeyLock()
        {
            Assert.That(Stage1ModalInputPolicy.NeedsUnlockedCursor(ActiveModalFlags.None), Is.False);
            Assert.That(Stage1ModalInputPolicy.ShouldRelockCursorOnLeftClick(ActiveModalFlags.None), Is.True);

            ActiveModalFlags[] cursorUnlockingModals =
            {
                ActiveModalFlags.EscapeMenu,
                ActiveModalFlags.RecipeBook,
                ActiveModalFlags.BackpackOrCatalog,
                ActiveModalFlags.CreativeCatalog,
                ActiveModalFlags.ModStudio,
                ActiveModalFlags.StoneKnapping,
                ActiveModalFlags.BodyInspect,
                ActiveModalFlags.RadialWheel,
                ActiveModalFlags.DownedBleedOut,
                ActiveModalFlags.DeathScreen,
                ActiveModalFlags.ChestWindow
            };

            foreach (ActiveModalFlags m in cursorUnlockingModals)
            {
                Assert.That(Stage1ModalInputPolicy.NeedsUnlockedCursor(m), Is.True, $"Modal {m} must unlock cursor.");
                Assert.That(Stage1ModalInputPolicy.AcceptsOnGuiMouseEvents(m), Is.True, $"Modal {m} must accept OnGUI mouse events.");
                Assert.That(Stage1ModalInputPolicy.ShouldRelockCursorOnLeftClick(m), Is.False, $"Modal {m} must NEVER relock cursor on LMB.");
                Assert.That(Stage1ModalInputPolicy.BlocksPlayerMovement(m), Is.True, $"Modal {m} must block WASD/Sprint/Prone.");
                Assert.That(Stage1ModalInputPolicy.BlocksWorldHudOverlay(m), Is.True, $"Modal {m} must block world HUD overlay.");
                Assert.That(Stage1ModalInputPolicy.BlocksConsumablesAndHotkeys(m), Is.True, $"Modal {m} must block consumables/armor.");
            }

            // [F7..F12] Gelistirici kisayol kilidi: Hayatta Kalma modunda ASLA calismaz!
            Assert.That(Stage1ModalInputPolicy.AllowsDestructiveDebugHotkey(isCreativeMode: false, ctrlHeld: false, shiftHeld: false), Is.False);
            Assert.That(Stage1ModalInputPolicy.AllowsDestructiveDebugHotkey(isCreativeMode: false, ctrlHeld: true, shiftHeld: true), Is.False);
            Assert.That(Stage1ModalInputPolicy.AllowsDestructiveDebugHotkey(isCreativeMode: true, ctrlHeld: false, shiftHeld: false), Is.False);
            Assert.That(Stage1ModalInputPolicy.AllowsDestructiveDebugHotkey(isCreativeMode: true, ctrlHeld: true, shiftHeld: false), Is.False);
            Assert.That(Stage1ModalInputPolicy.AllowsDestructiveDebugHotkey(isCreativeMode: true, ctrlHeld: true, shiftHeld: true), Is.True);
        }

        [Test]
        public void QA_03_DifficultyPreset_EasyAndPeacefulAggro_NotClampedTo1_AndPerformanceFlagsAndRebind()
        {
            // Kolay (0.70x) ve Ozel Bariscil (0.00x) asla 1.0f'ye kelepcelenmemeli!
            Assert.That(Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(0, 0.00f), Is.EqualTo(0.00f).Within(1e-5f));
            Assert.That(Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(1, 0.70f), Is.EqualTo(0.70f).Within(1e-5f));
            Assert.That(Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(5, 0.00f), Is.EqualTo(0.00f).Within(1e-5f));
            Assert.That(Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(5, 0.35f), Is.EqualTo(0.35f).Within(1e-5f));
            Assert.That(Stage1ModalInputPolicy.ComputeEffectiveCreatureAggression(4, 2.00f), Is.EqualTo(2.00f).Within(1e-5f));

            // 6 performans ayarinin tam bitmask kalicilik round-trip'i
            int origMask = Stage1GameSettings.PackPerformanceFlagsMask();
            try
            {
                Stage1GameSettings.EnableSubChunkPartialMeshing = false;
                Stage1GameSettings.EnableUndergroundCaveCulling = true;
                Stage1GameSettings.EnableDistantHorizonLod = false;
                Stage1GameSettings.EnableBurstAndAsyncBakeMesh = true;
                Stage1GameSettings.EnableFlowFieldAndSpatialBoids = false;
                Stage1GameSettings.EnableViewConeChunkStreaming = true;
                int packed = Stage1GameSettings.PackPerformanceFlagsMask();

                Stage1GameSettings.UnpackPerformanceFlagsMask(0);
                Stage1GameSettings.UnpackPerformanceFlagsMask(packed);

                Assert.That(Stage1GameSettings.EnableSubChunkPartialMeshing, Is.False);
                Assert.That(Stage1GameSettings.EnableUndergroundCaveCulling, Is.True);
                Assert.That(Stage1GameSettings.EnableDistantHorizonLod, Is.False);
                Assert.That(Stage1GameSettings.EnableBurstAndAsyncBakeMesh, Is.True);
                Assert.That(Stage1GameSettings.EnableFlowFieldAndSpatialBoids, Is.False);
                Assert.That(Stage1GameSettings.EnableViewConeChunkStreaming, Is.True);
            }
            finally
            {
                Stage1GameSettings.UnpackPerformanceFlagsMask(origMask);
            }

            // Rebinding: eski varsayilan tus (E=101) yerine F=102 atandiginda E=101 kesinlikle false donmeli!
            Assert.That(Stage1GameSettings.IsBoundKeyTriggered(boundKeyCode: 102, pressedKeyCode: 101), Is.False);
            Assert.That(Stage1GameSettings.IsBoundKeyTriggered(boundKeyCode: 102, pressedKeyCode: 102), Is.True);
        }

        [Test]
        public void QA_04_CrosshairPromptArbiter_SingleSlotPriority_DynamicBannerAndArenaLayout_ZeroGc()
        {
            var arbiter = new Stage1CrosshairPromptArbiter();
            arbiter.BeginFrame();
            arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityGenericInteraction, "Genel");
            arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityWeatherInstrument, "Hava");
            arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityCampfireOrCooking, "Kamp");
            arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityWheelbarrowOrCart, "El Arabasi", 520f, 52f);

            Assert.That(arbiter.HasSubmission, Is.True);
            Assert.That(arbiter.SubmissionCountThisFrame, Is.EqualTo(4));
            Assert.That(arbiter.BestPriority, Is.EqualTo(Stage1CrosshairPromptArbiter.PriorityWheelbarrowOrCart));
            Assert.That(arbiter.BestText, Is.EqualTo("El Arabasi"));

            // 1280x720 cozunurlukte vitals/hotbar ile cakismama + F3 kapaliyken arena kutusu yanlis kaymama
            float y720 = Stage1CrosshairPromptArbiter.ComputeSafeCrosshairBoxY(720f, 52f, 210f);
            Assert.That(y720 + 52f, Is.LessThanOrEqualTo(720f - 210f));

            float swordY = Stage1CrosshairPromptArbiter.ComputeSafeSwordBannerY(720f, activeVitalsStackTopOffsetFromBottom: 215f, bannerHeight: 44f);
            Assert.That(swordY + 44f, Is.LessThanOrEqualTo(720f - 215f));

            float arenaNoF3 = Stage1CrosshairPromptArbiter.ComputeSafeArenaOverlayY(1280f, boxX: 300f, rawBoxY: 80f, isDebugF3PanelVisible: false);
            Assert.That(arenaNoF3, Is.EqualTo(80f).Within(1e-4f));
            float arenaWithF3 = Stage1CrosshairPromptArbiter.ComputeSafeArenaOverlayY(1280f, boxX: 300f, rawBoxY: 80f, isDebugF3PanelVisible: true);
            Assert.That(arenaWithF3, Is.EqualTo(184f).Within(1e-4f));

            long allocBytes = MeasureCrosshairArbiterZeroGc(arbiter);
            Assert.That(allocBytes, Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureCrosshairArbiterZeroGc(Stage1CrosshairPromptArbiter arbiter)
        {
            for (int w = 0; w < 8; w++)
            {
                arbiter.BeginFrame();
                arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityCampfireOrCooking, "Camp");
                arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityWheelbarrowOrCart, "Cart");
            }
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                arbiter.BeginFrame();
                arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityCampfireOrCooking, "Camp");
                arbiter.Submit(Stage1CrosshairPromptArbiter.PriorityWheelbarrowOrCart, "Cart");
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void QA_05_SaveLoadV4_PieceSettlementFlagsRoundTrip_AndExplicitZeroSlurryClear()
        {
            var pVillageUntouched = new BridgePieceBinaryRecord
            {
                Piece = RigidStructurePiece.Create(
                    1001u, RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 2.0f, 0.28f,
                    new Vector3(10f, 20f, 5f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch),
                MaterialId = MaterialIdCatalog.OakWood,
                PlankStripCount = 1,
                CureRatio01 = 1f,
                FillRatio01 = 1f,
                LinkedSlurryPuddleIdx = -1,
                SettlementFlags = 0x01 // Koy dokunulmazligi (bit0=1, bit1=0)
            };
            var pVillageModified = pVillageUntouched;
            pVillageModified.Piece.PieceId = 1002u;
            pVillageModified.SettlementFlags = 0x03; // Oyuncu mudahale etti (bit0=1, bit1=1)

            var revPayload = RevisionV4SavePayload.CreateDefault();
            revPayload.HasExplicitSlurryState = true;
            revPayload.SlurryPuddles = null; // 0 birikinti kaydedildi

            var snap = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 1010u,
                NextBondId = 10u,
                NextIslandId = 2,
                Pieces = new[] { pVillageUntouched, pVillageModified },
                Bonds = Array.Empty<CornerBond4Interface>(),
                RevisionV4 = revPayload
            };

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snap, Stage1RigidTimberBridge.BinaryFormatVersion);
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus status);
            Assert.That(ok, Is.True);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.Success));
            Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSidecarSentinel), "Trailing sidecar stream cursor must align exactly.");

            Assert.That(loaded.Pieces!.Length, Is.EqualTo(2));
            Assert.That(loaded.Pieces[0].SettlementFlags, Is.EqualTo((byte)0x01));
            Assert.That(loaded.Pieces[1].SettlementFlags, Is.EqualTo((byte)0x03));
            Assert.That(loaded.RevisionV4.HasExplicitSlurryState, Is.True);

            // Eski dunyada kalan bayat slurry birikintisi, 0-puddle acik kaydi yuklenince temizlenmeli!
            var liveSlurry = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            liveSlurry.InjectPour(
                new Vector3(5f, 64f, 5f), ConcreteMixKind.StructuralC25, 24f,
                false, 0f, 0f, (_, _) => 64f);
            Assert.That(liveSlurry.ActivePuddleCount, Is.EqualTo(1));

            loaded.RevisionV4.RestoreLiveSystemsPure(liveSlurry, null, out int rp, out _, out _, out _, emitDiagnosticLog: false);
            Assert.That(rp, Is.EqualTo(0));
            Assert.That(liveSlurry.ActivePuddleCount, Is.EqualTo(0), "Stale slurry puddles must be cleared when loading a save with 0 saved puddles.");
        }

        [Test]
        public void QA_06_PerPieceRainShelter_AndRainBinderSpoilage_ExposedDegradesWhileShedProtects_ZeroGc()
        {
            Assert.That(Stage1RigidTimberBridge.EvaluatePieceRainShelterPure(underRain: false, insideTarpaulinShed: false, hasOverheadRoofPiece: false), Is.True);
            Assert.That(Stage1RigidTimberBridge.EvaluatePieceRainShelterPure(underRain: true, insideTarpaulinShed: false, hasOverheadRoofPiece: false), Is.False);
            Assert.That(Stage1RigidTimberBridge.EvaluatePieceRainShelterPure(underRain: true, insideTarpaulinShed: true, hasOverheadRoofPiece: false), Is.True);
            Assert.That(Stage1RigidTimberBridge.EvaluatePieceRainShelterPure(underRain: true, insideTarpaulinShed: false, hasOverheadRoofPiece: true), Is.True);

            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryRegisterTarpaulinShed(new Vector3(0f, 10f, 0f), 0f, out _), Is.True);
            Assert.That(reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.CementAndLimeStack, MaterialIdCatalog.WetPortlandConcrete,
                new Vector3(0.5f, 10f, 0.5f), initialCount: 10, out uint shelteredPileId), Is.True);
            Assert.That(reg.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.CementAndLimeStack, MaterialIdCatalog.WetPortlandConcrete,
                new Vector3(12.0f, 10f, 0f), initialCount: 10, out uint exposedPileId), Is.True);

            int totalSpoiled = 0;
            for (int step = 0; step < 20; step++)
            {
                reg.StepRainBinderSpoilage(1.0f, isRaining: true, out int newlySpoiled);
                totalSpoiled += newlySpoiled;
            }

            Assert.That(totalSpoiled, Is.EqualTo(1));
            Assert.That(reg.IsSitePileSpoiled(shelteredPileId), Is.False);
            Assert.That(reg.GetSitePileBinderStrengthMultiplier(shelteredPileId), Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(reg.IsSitePileSpoiled(exposedPileId), Is.True);
            Assert.That(reg.GetSitePileBinderStrengthMultiplier(exposedPileId), Is.EqualTo(0.15f).Within(1e-5f));

            // Yagmur durduktan sonra bozulma sifirlanmamali!
            reg.StepRainBinderSpoilage(60.0f, isRaining: false, out _);
            Assert.That(reg.IsSitePileSpoiled(exposedPileId), Is.True);

            long allocBytes = MeasureRainSpoilageZeroGc(reg);
            Assert.That(allocBytes, Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureRainSpoilageZeroGc(SiteStationAndPileRegistry reg)
        {
            for (int w = 0; w < 8; w++) reg.StepRainBinderSpoilage(0.016f, isRaining: true, out _);
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++) reg.StepRainBinderSpoilage(0.016f, isRaining: true, out _);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [Test]
        public void QA_07_StationOutputPeekCommit_NeverSilentlyDeletes_AndHotbarEnforces35KgCap()
        {
            var reg = new SiteStationAndPileRegistry();
            Assert.That(reg.TryPlaceArchitecturalStation(
                ArchitecturalStationType.ConcreteMixingTrough,
                new Vector3(0f, 10f, 0f), 0f,
                false, true, true, 5f, false,
                out uint stId, out _), Is.True);
            Assert.That(reg.TryLoadStationInput(stId, rawUnits: 2, fuelUnits: 0, attachBellows: false, out _), Is.True);
            Assert.That(reg.TryStrikeOrOperateStation(stId, false, false, isCreativeMode: true, out _, out int produced, out _), Is.True);
            Assert.That(produced, Is.GreaterThan(0));

            // Peek must NOT clear ReadyOutputCount
            Assert.That(reg.TryPeekStationOutput(stId, out _, out int readyBefore), Is.True);
            Assert.That(readyBefore, Is.EqualTo(produced));
            Assert.That(reg.TryPeekStationOutput(stId, out _, out int readyStill), Is.True);
            Assert.That(readyStill, Is.EqualTo(produced));

            // Partial commit only deducts actually delivered count
            Assert.That(reg.TryCommitStationOutputCollected(stId, 1), Is.True);
            if (produced > 1)
            {
                Assert.That(reg.TryPeekStationOutput(stId, out _, out int rem), Is.True);
                Assert.That(rem, Is.EqualTo(produced - 1));
            }

            // Hotbar 35 kg mass cap check (QA-AK-10)
            bool hotbarOverCap = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.FiredBrick,
                subId: 0,
                currentQty: 0,
                addQty: 2,
                currentBagMassKg: 32.0f,
                isCreativeMode: false,
                isHotbar: true,
                out string hotbarReject);
            Assert.That(hotbarOverCap, Is.False, "Hotbar must NOT bypass the 35.0 kg survival mass ceiling.");
            Assert.That(hotbarReject, Does.Contain("35"));
        }

        [Test]
        public void QA_08_LogAndSteelCart_SteelCargoResolvesToSteelRigidPiece_NeverWoodenLog()
        {
            Assert.That(LogArchCartPhysics.IsSteelCargoKind(CartCargoKind.SteelHBeamColumn), Is.True);
            Assert.That(LogArchCartPhysics.IsSteelCargoKind(CartCargoKind.SteelXBraceAndDeck), Is.True);
            Assert.That(LogArchCartPhysics.IsSteelCargoKind(CartCargoKind.RoundLog), Is.False);

            LogArchCartPhysics.ResolveUnloadRigidSpec(CartCargoKind.SteelHBeamColumn, out RigidTimberPieceKind hKind, out StructuralElementRole hRole, out byte hMat);
            Assert.That(hKind, Is.EqualTo(RigidTimberPieceKind.SteelHBeam));
            Assert.That(hRole, Is.EqualTo(StructuralElementRole.SteelHBeamColumn));
            Assert.That(hMat, Is.EqualTo(MaterialIdCatalog.StructuralSteelHBeam));
            Assert.That(hKind, Is.Not.EqualTo(RigidTimberPieceKind.Log));

            LogArchCartPhysics.ResolveUnloadRigidSpec(CartCargoKind.SteelXBraceAndDeck, out RigidTimberPieceKind xKind, out StructuralElementRole xRole, out byte xMat);
            Assert.That(xKind, Is.EqualTo(RigidTimberPieceKind.SteelDeck));
            Assert.That(xRole, Is.EqualTo(StructuralElementRole.SteelXBrace));
            Assert.That(xMat, Is.EqualTo(MaterialIdCatalog.CorrugatedSteelDeck));
        }

        [Test]
        public void QA_09_SteelFrameEmitter_MasonryWallBlocks_RequireMasonryTool_NotSteelBeamAndWrench()
        {
            var graph = new ModularBuildingPlanGraph();
            var probe = new FlatProbe();
            graph.StampStarterPreset(StarterPresetKind.FamilyHouse2Story, Vector2.Zero, 0f, in probe);
            graph.TrySetBuildingSchool(BuildingSchoolPlanKind.ReinforcedConcrete);
            graph.TrySetSteelFrameVariant(true);

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = true };
            var elements = new List<PlanElementEmit>(512);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macros = new List<PlannerMacroVolume>(256);
            var dagEmits = new List<StructuredPlanEmit>(512);
            var dagEdges = new List<DagEdgePair>(1024);

            emitter.EmitModular(graph, new ModularRoofFramingSolver(), new ModularRoofFramingResult(),
                elements, zones, openings, macros, dagEmits, dagEdges);

            int masonryWallDagNodes = 0;
            for (int i = 0; i < dagEmits.Count; i++)
            {
                if (dagEmits[i].ElementKind == PlanElementKind.MasonryWallBlock)
                {
                    masonryWallDagNodes++;
                    Assert.That(
                        dagEmits[i].PrimaryTool,
                        Is.EqualTo(DagRequiredTool.MasonryBlockAndMortar),
                        $"SteelFrame MasonryWallBlock node #{dagEmits[i].NodeId} must accept MasonryBlockAndMortar (not SteelBeamAndWrench).");
                }
            }
            Assert.That(masonryWallDagNodes, Is.GreaterThan(0));
        }

        [Test]
        public void QA_10_ConcreteMixingTroughRecipes_AndAll12RevisionItemsInCraftingAndCreativeCatalog()
        {
            // ConcreteMixingTrough 4 karisim recete denetimi
            Assert.That(SiteStationAndPileRegistry.EvaluateConcreteMixRecipeRequirements(
                ConcreteMixKind.RomanPozzolana, 1, 1, availablePozzolanaUnits: 0, 0,
                out _, out _, out int reqPozz, out _, out string pozzMissing), Is.False);
            Assert.That(reqPozz, Is.EqualTo(1));
            Assert.That(pozzMissing, Is.Not.Empty);

            Assert.That(SiteStationAndPileRegistry.EvaluateConcreteMixRecipeRequirements(
                ConcreteMixKind.HydraulicResonanceC40, 2, 2, 0, availableResonanceUnits: 1,
                out _, out _, out _, out _, out _), Is.True);

            // 12 Faz R1/R6 esyasi (ID 131..142) uretim katalogu & Yaratıcı Katalog varligi
            string uiSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1VisualHotbarAndInventoryUi.cs"));
            int[] r1R6Ids =
            {
                CanonicalInventoryItemIds.BrickHod,
                CanonicalInventoryItemIds.LogAndSteelCart,
                CanonicalInventoryItemIds.SiteTarpaulinShed,
                CanonicalInventoryItemIds.StrawShippingCrate,
                CanonicalInventoryItemIds.HandQuernStone,
                CanonicalInventoryItemIds.ConcreteMixingTrough,
                CanonicalInventoryItemIds.MortarSlakingTrough,
                CanonicalInventoryItemIds.SiteBrazier,
                CanonicalInventoryItemIds.WaterwheelAssembly,
                CanonicalInventoryItemIds.MechanicalAutoBellows,
                CanonicalInventoryItemIds.ContinuousPaddleMixer,
                CanonicalInventoryItemIds.HaulerCarryHook
            };

            Assert.That(PrimitiveSurvivalCraftingCatalog.RevisionLogisticsAndStationRecipes.Length, Is.EqualTo(12));
            foreach (int itemId in r1R6Ids)
            {
                Assert.That(
                    PrimitiveSurvivalCraftingCatalog.TryGetRevisionLogisticsOrStationRecipe(itemId, out ConcreteChemistryItemRecipe recipe),
                    Is.True,
                    $"Item #{itemId} missing from RevisionLogisticsAndStationRecipes.");
                Assert.That(
                    PrimitiveSurvivalCraftingCatalog.TryResolveCanonicalOutputItemId(recipe.OutputId, out int resolvedId),
                    Is.True);
                Assert.That(resolvedId, Is.EqualTo(itemId));

                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(itemId, out ItemCarrySpec spec), Is.True);
                Assert.That(MasterItemRegistry.IsRepresentedInCreativeCatalog((InventoryItemKind)itemId), Is.True,
                    $"Item {spec.CanonicalName} (#{itemId}) missing from MasterItemRegistry Creative Catalog.");
            }
        }

        [Test]
        public void QA_11_WaterwheelRiverFlow_PowersPaddleMixer_AndRecipeBookHasZeroAnachronisms()
        {
            var reg = new SiteStationAndPileRegistry();
            int wheelId = reg.RegisterTorqueNode(MechanicalTorqueNetworkSystem.NodeKind.Waterwheel, new Vector3(0f, 10f, 0f));
            int mixerId = reg.RegisterTorqueNode(MechanicalTorqueNetworkSystem.NodeKind.PaddleMixer, new Vector3(3.0f, 10f, 0f));
            Assert.That(wheelId, Is.GreaterThanOrEqualTo(0));
            Assert.That(mixerId, Is.GreaterThanOrEqualTo(0));
            Assert.That(reg.TryLinkTorqueShaft(wheelId, mixerId, out _, out _), Is.True);

            reg.StepTorqueNetwork(0.5f, localWindSpeedMps: 0f, riverFlowSpeedMps: 2.2f, riverWaterDepthM: 1.5f);
            Assert.That(reg.TorqueNetwork.IsMixerPoweredAtPos(3.0f, 10f, 0f), Is.True,
                "Waterwheel with live river flow must power linked ContinuousPaddleMixer.");
            Assert.That(reg.GetTorqueNetworkSummary(), Does.Not.Contain("Bos"));

            // SurvivalRecipeBookCatalog sifir anakronizm taramasi
            string[] forbiddenLegacyNames =
            {
                "PlywoodSheathingPanel",
                "TelescopicShoringProp",
                "ToolConcreteVibrator",
                "ToolTorqueWrench",
                "MortarMixingTrough"
            };
            ReadOnlySpan<SurvivalRecipeBookEntry> allEntries = SurvivalRecipeBookCatalog.AllEntries;
            for (int i = 0; i < allEntries.Length; i++)
            {
                string blob = $"{allEntries[i].Title} {allEntries[i].IngredientsOrSource} {allEntries[i].ToolOrKeybind} {allEntries[i].StepByStepGuide}";
                foreach (string legacy in forbiddenLegacyNames)
                {
                    Assert.That(blob, Does.Not.Contain(legacy),
                        $"Anachronistic legacy name '{legacy}' still present in SurvivalRecipeBookCatalog entry '{allEntries[i].Id}'.");
                }
            }
        }

        [Test]
        public void QA_12_ToolSiteLinkDragSession_MasonryTrowelHud_UnifiedToRmbHoldDragAndTapPlaster()
        {
            var session = new ToolSiteLinkDragSession();
            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                new Vector3(0f, 0f, 0f),
                primaryPileId: 11u,
                secondaryTroughId: 22u), Is.True);

            string hud = session.BuildTetherHudSummary();
            Assert.That(hud, Does.Contain("Sağ Tık Basılı Tut + Sürükle"));
            Assert.That(hud, Does.Contain("Sıva/Badana"));
            Assert.That(hud, Does.Not.Contain("Sol Tık Basılı Tut"));
        }
    }
}
