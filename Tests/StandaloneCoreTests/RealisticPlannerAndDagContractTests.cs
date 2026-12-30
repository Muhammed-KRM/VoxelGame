#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R6 (Wave 3) — DOK4 §7.2 kanonik birim test matrisi (T01..T20).
    /// DualInputCoalescerState, ModularBuildingPlanGraph, CanonicalCarpentrySpec,
    /// ModularRoofFramingSolver, PostAndFillLogCabinEmitter, BlueprintDependencyDag ve
    /// TimberBlueprintStructuralAnalyzer kontratlarini Unity gerektirmeden .NET 10 altinda dogrular.
    /// </summary>
    [TestFixture]
    public sealed class RealisticPlannerAndDagContractTests
    {
        private const int KeyEscape = 27;
        private const int KeyN = 110;
        private const int KeyF5 = 286;

        private static readonly StarterPresetKind[] AllStarterPresets =
        {
            StarterPresetKind.HunterCabin1Story,
            StarterPresetKind.FamilyHouse2Story,
            StarterPresetKind.LManor2Story,
            StarterPresetKind.TWorkshop2Story
        };

        private static readonly RoofStylePreset[] AllRoofStyles =
        {
            RoofStylePreset.Gable,
            RoofStylePreset.Hip,
            RoofStylePreset.Shed,
            RoofStylePreset.FlatTerrace
        };

        private struct MockLegacyInputSource : ILegacyInputSource
        {
            public int KeyDownCode;
            public int KeyHeldCode;
            public int MouseDownButton;
            public int MouseHeldButton;

            public static MockLegacyInputSource Idle => new()
            {
                KeyDownCode = -1,
                KeyHeldCode = -1,
                MouseDownButton = -1,
                MouseHeldButton = -1
            };

            public bool GetKeyDown(int keyCode) => keyCode >= 0 && keyCode == KeyDownCode;
            public bool GetKey(int keyCode) => keyCode >= 0 && keyCode == KeyHeldCode;
            public bool GetMouseButtonDown(int button) => button >= 0 && button == MouseDownButton;
            public bool GetMouseButton(int button) => button >= 0 && button == MouseHeldButton;
        }

        private readonly struct SlopedTerrainProbeSource : ITerrainProbeSource
        {
            public readonly float BaseY;
            public readonly float SlopePerMeterX;
            public readonly float MinX;
            public readonly float MaxX;

            public SlopedTerrainProbeSource(float baseY, float minX, float maxX, float deltaY)
            {
                BaseY = baseY;
                MinX = minX;
                MaxX = maxX;
                SlopePerMeterX = (maxX > minX) ? (deltaY / (maxX - minX)) : 0f;
            }

            public TerrainProbeResult Sample(Vector2 worldXZ)
            {
                float clampedX = Math.Clamp(worldXZ.X, MinX, MaxX);
                return new TerrainProbeResult
                {
                    GroundY = BaseY + (clampedX - MinX) * SlopePerMeterX,
                    IsWater = false,
                    IsSteepCliff = false,
                    IsBlockedObstacle = false
                };
            }
        }

        private readonly struct WaterBoundaryTerrainProbeSource : ITerrainProbeSource
        {
            public readonly float WaterStartX;

            public WaterBoundaryTerrainProbeSource(float waterStartX)
            {
                WaterStartX = waterStartX;
            }

            public TerrainProbeResult Sample(Vector2 worldXZ) => new()
            {
                GroundY = 0f,
                IsWater = worldXZ.X >= WaterStartX,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }

        private static BlueprintPieceKind MapKind(PlanElementKind kind) => kind switch
        {
            PlanElementKind.Post => BlueprintPieceKind.Post,
            PlanElementKind.WallLog => BlueprintPieceKind.WallLog,
            PlanElementKind.FloorBeam => BlueprintPieceKind.FloorBeam,
            PlanElementKind.RidgeOrTieBeam => BlueprintPieceKind.RidgeOrTieBeam,
            PlanElementKind.FloorPlank => BlueprintPieceKind.FloorDeck,
            PlanElementKind.Rafter => BlueprintPieceKind.RoofSlope,
            PlanElementKind.RoofSheathing => BlueprintPieceKind.RoofSlope,
            _ => BlueprintPieceKind.WallLog
        };

        private static int FillBlueprintNodes(
            List<PlanElementEmit> emitted,
            ref BlueprintNodeSpec[] nodes,
            ref BlueprintNodeEvaluation[] evals)
        {
            int count = emitted.Count;
            if (nodes.Length < count)
            {
                nodes = new BlueprintNodeSpec[count];
                evals = new BlueprintNodeEvaluation[count];
            }

            for (int i = 0; i < count; i++)
            {
                PlanElementEmit el = emitted[i];
                nodes[i] = new BlueprintNodeSpec
                {
                    Id = (uint)(i + 1),
                    Kind = MapKind(el.Kind),
                    Position = el.Position,
                    Rotation = el.Rotation,
                    LengthM = el.LengthM,
                    DiameterM = el.DiameterM,
                    HalfExtents = el.HalfExtents,
                    Species = TimberWoodSpecies.Oak,
                    IsGrounded = el.IsGrounded,
                    PlannedEmbedDepthM = el.IsGrounded ? CanonicalCarpentrySpec.DefaultPostEmbedDepthM : 0f,
                    IsBuilt = false
                };
            }

            return count;
        }

        // =========================================================================
        // T01 .. T03 : DUAL INPUT COALESCER CONTRACT TESTS (FAZ R1)
        // =========================================================================

        [Test]
        public void DualInput_KeyboardN_LegacyAndInputSystem_F_FPlus1_ZeroDoubleToggle()
        {
            var coalescer = new DualInputCoalescerState();
            Span<int> tracked = stackalloc int[] { KeyN };

            // 10 ardisik gercek donanim [N] tus basisi: her basista F karesinde Legacy + onAfterUpdate,
            // F+1 karesinde gecikmis InputSystem yankisi simule edilir.
            bool plannerOpen = false;
            int totalQueryTrue = 0;

            for (int cycle = 0; cycle < 10; cycle++)
            {
                int frameF = 100 + cycle * 10;
                int cycleTriggers = 0;

                // Kare F: Legacy GetKeyDown(N) = true, GetKey(N) = true
                var legacyF = MockLegacyInputSource.Idle;
                legacyF.KeyDownCode = KeyN;
                legacyF.KeyHeldCode = KeyN;
                coalescer.BeginFrame(frameF, tracked, in legacyF);

                // Ayni karede onAfterUpdate uzerinden InputSystem donanim kenari gelir
                coalescer.RecordInputSystemKeyPress(KeyN, frameF, isFromRealHardwareDevice: true);

                if (coalescer.QueryKeyDown(KeyN, out DualInputSource srcF))
                {
                    Assert.That(srcF, Is.EqualTo(DualInputSource.LegacyHardware));
                    Assert.That(coalescer.ConsumeKeyDown(KeyN, out _), Is.True);
                    plannerOpen = !plannerOpen;
                    cycleTriggers++;
                    totalQueryTrue++;
                }

                // Kare F sonrasinda (Promote sonrasi) gelen ikinci bir InputSystem callback yankisi
                coalescer.RecordInputSystemKeyPress(KeyN, frameF + 1, isFromRealHardwareDevice: true);

                // Kare F+1: Legacy GetKeyDown(N) artik false, tus hala basili veya birakilmis
                var legacyF1 = MockLegacyInputSource.Idle;
                legacyF1.KeyHeldCode = (cycle & 1) == 0 ? KeyN : -1;
                coalescer.BeginFrame(frameF + 1, tracked, in legacyF1);
                if (coalescer.QueryKeyDown(KeyN, out _))
                {
                    plannerOpen = !plannerOpen;
                    cycleTriggers++;
                    totalQueryTrue++;
                }

                // Kare F+2: Tus tamamen birakildi + gecikmis yanki denemesi
                coalescer.RecordInputSystemKeyRelease(KeyN, frameF + 2);
                var legacyF2 = MockLegacyInputSource.Idle;
                coalescer.BeginFrame(frameF + 2, tracked, in legacyF2);
                if (coalescer.QueryKeyDown(KeyN, out _))
                {
                    plannerOpen = !plannerOpen;
                    cycleTriggers++;
                    totalQueryTrue++;
                }

                Assert.That(cycleTriggers, Is.EqualTo(1),
                    $"Cycle {cycle} triggered {cycleTriggers} times across [F, F+2] (expected strictly 1).");
                bool expectedOpen = (cycle % 2) == 0;
                Assert.That(plannerOpen, Is.EqualTo(expectedOpen));
            }

            Assert.That(totalQueryTrue, Is.EqualTo(10));
            Assert.That(coalescer.KeyToggleBounceCount, Is.EqualTo(0), "Zero bounce required across F / F+1.");
            Assert.That(coalescer.SuppressedEchoCount, Is.GreaterThanOrEqualTo(10));
        }

        [Test]
        public void DualInput_KeyboardF5_And_DualGuiButton_RealMouseDownUp_SingleTriggerOnly()
        {
            var coalescer = new DualInputCoalescerState();
            Span<int> tracked = stackalloc int[] { KeyF5 };

            // Bolum A: F5 klavye F / F+1 tek gecis kontrolu
            int f5Transitions = 0;
            var legacyKeyF = MockLegacyInputSource.Idle;
            legacyKeyF.KeyDownCode = KeyF5;
            legacyKeyF.KeyHeldCode = KeyF5;
            coalescer.BeginFrame(200, tracked, in legacyKeyF);
            coalescer.RecordInputSystemKeyPress(KeyF5, 200, isFromRealHardwareDevice: true);

            if (coalescer.ConsumeKeyDown(KeyF5, out DualInputSource f5Source))
            {
                Assert.That(f5Source, Is.EqualTo(DualInputSource.LegacyHardware));
                f5Transitions++;
            }

            coalescer.RecordInputSystemKeyPress(KeyF5, 201, isFromRealHardwareDevice: true);
            var legacyKeyF1 = MockLegacyInputSource.Idle;
            coalescer.BeginFrame(201, tracked, in legacyKeyF1);
            if (coalescer.QueryKeyDown(KeyF5, out _))
            {
                f5Transitions++;
            }

            Assert.That(f5Transitions, Is.EqualTo(1), "F5 keyboard press across F/F+1 must toggle strictly once.");
            Assert.That(coalescer.KeyToggleBounceCount, Is.EqualTo(0));

            // Bolum B: DualGuiButton gercek OS fare tiklamasi: MouseDown(F) -> Repaint(F+1..F+3) -> MouseUp(F+4)
            int guiButtonTriggers = 0;

            // Kare F (300): Gercek OS MouseDown (IMGUI GUI.Button yalnizca hotControl alir, tetiklemez)
            var mouseDownF = MockLegacyInputSource.Idle;
            mouseDownF.MouseDownButton = 0;
            mouseDownF.MouseHeldButton = 0;
            coalescer.BeginFrame(300, tracked, in mouseDownF);
            coalescer.RecordInputSystemMousePress(0, 300, isFromRealHardwareDevice: true);

            bool simHitF = coalescer.CanTriggerSimulatedGuiHit(
                button: 0,
                currentOsMouseHeld: true,
                osMouseDownThisFrame: true,
                simMouseDownThisFrame: true);
            Assert.That(simHitF, Is.False, "Real OS MouseDown at F must never trigger simulated GUI hit.");
            if (simHitF) guiButtonTriggers++;

            // Kare F+1 (301) .. F+3 (303): Gercek fare basili tutulurken Repaint (GetMouseButtonDown artik false!)
            for (int f = 301; f <= 303; f++)
            {
                var mouseHeld = MockLegacyInputSource.Idle;
                mouseHeld.MouseHeldButton = 0;
                coalescer.RecordInputSystemMousePress(0, f, isFromRealHardwareDevice: true);
                coalescer.BeginFrame(f, tracked, in mouseHeld);

                bool simHitHeld = coalescer.CanTriggerSimulatedGuiHit(
                    button: 0,
                    currentOsMouseHeld: true,
                    osMouseDownThisFrame: false,
                    simMouseDownThisFrame: true);
                Assert.That(simHitHeld, Is.False, $"Frame {f} Repaint while OS mouse held must suppress simulated GUI hit.");
                if (simHitHeld) guiButtonTriggers++;
            }

            // Kare F+4 (304): Gercek OS MouseUp -> GUI.Button EventType.MouseUp uzerinden tam 1 kez true doner!
            var mouseUp = MockLegacyInputSource.Idle;
            coalescer.BeginFrame(304, tracked, in mouseUp);
            coalescer.RecordInputSystemMouseRelease(0, 304);
            coalescer.RecordInputSystemMousePress(0, 304, isFromRealHardwareDevice: true);

            bool simHitAtRelease = coalescer.CanTriggerSimulatedGuiHit(
                button: 0,
                currentOsMouseHeld: false,
                osMouseDownThisFrame: false,
                simMouseDownThisFrame: true);
            Assert.That(simHitAtRelease, Is.False, "2-frame post-release suppression must block simulated echo on MouseUp frame.");

            // Gercek IMGUI GUI.Button MouseUp tetiklemesi:
            guiButtonTriggers++;
            coalescer.MarkGuiButtonConsumed(304, wasSimulated: false);

            // Kare F+5 (305) & F+6 (306): Bitis sonrasi 2-kare yanki penceresi
            for (int f = 305; f <= 306; f++)
            {
                var idle = MockLegacyInputSource.Idle;
                coalescer.BeginFrame(f, tracked, in idle);
                bool simHitPost = coalescer.CanTriggerSimulatedGuiHit(0, false, false, simMouseDownThisFrame: true);
                Assert.That(simHitPost, Is.False, $"Post-release frame {f} must remain suppressed.");
                if (simHitPost) guiButtonTriggers++;
            }

            Assert.That(guiButtonTriggers, Is.EqualTo(1), "Real OS mouse click on DualGuiButton must fire strictly 1 time.");
        }

        [Test]
        public void DualInput_SimulatedInputSystemPress_TriggersOnce_AndConsumeBlocksPeers()
        {
            var coalescer = new DualInputCoalescerState();
            Span<int> tracked = stackalloc int[] { KeyEscape, KeyN };
            var idleLegacy = MockLegacyInputSource.Idle;

            // Saf InputSystem simule tus basimi (Legacy tamamen false)
            coalescer.RecordInputSystemKeyPress(KeyEscape, frameIndex: 400, isFromRealHardwareDevice: false);
            coalescer.BeginFrame(400, tracked, in idleLegacy);

            // 1. Dinleyici (Planlayici ESC yakalayicisi): true alir ve ConsumeKeyDown cagirir
            Assert.That(coalescer.QueryKeyDown(KeyEscape, out DualInputSource src1), Is.True);
            Assert.That(src1, Is.EqualTo(DualInputSource.InputSystemSimulated));
            Assert.That(coalescer.ConsumeKeyDown(KeyEscape, out DualInputSource consumedSrc), Is.True);
            Assert.That(consumedSrc, Is.EqualTo(DualInputSource.InputSystemSimulated));

            // 2. Dinleyici (ayni karede Pause menusu ESC kontrolu): Consume sonrasi kesinlikle false alir!
            Assert.That(coalescer.QueryKeyDown(KeyEscape, out DualInputSource src2), Is.False);
            Assert.That(src2, Is.EqualTo(DualInputSource.None));
            Assert.That(coalescer.ConsumeKeyDown(KeyEscape, out _), Is.False);

            // Sonraki karelerde (401, 402) kendiliginden tekrar tetiklenmez (tam 1 kare!)
            coalescer.BeginFrame(401, tracked, in idleLegacy);
            Assert.That(coalescer.QueryKeyDown(KeyEscape, out _), Is.False);
            coalescer.BeginFrame(402, tracked, in idleLegacy);
            Assert.That(coalescer.QueryKeyDown(KeyEscape, out _), Is.False);

            // Saf InputSystem simule fare GUI tiklamasi + MarkGuiButtonConsumed peer bloklama
            coalescer.RecordInputSystemMousePress(0, frameIndex: 410, isFromRealHardwareDevice: false);
            coalescer.BeginFrame(410, tracked, in idleLegacy);

            Assert.That(coalescer.QueryMouseDown(0, out DualInputSource mSrc), Is.True);
            Assert.That(mSrc, Is.EqualTo(DualInputSource.InputSystemSimulated));
            Assert.That(coalescer.CanTriggerSimulatedGuiHit(0, false, false, simMouseDownThisFrame: true), Is.True);

            coalescer.MarkGuiButtonConsumed(410, wasSimulated: true);
            Assert.That(coalescer.CanTriggerSimulatedGuiHit(0, false, false, simMouseDownThisFrame: true), Is.False);
            Assert.That(coalescer.QueryMouseDown(0, out _), Is.False);

            coalescer.BeginFrame(411, tracked, in idleLegacy);
            Assert.That(coalescer.QueryMouseDown(0, out _), Is.False);
        }

        // =========================================================================
        // T04 .. T13 : MODULAR BUILDING PLAN GRAPH CONTRACT TESTS (FAZ R2)
        // =========================================================================

        [Test]
        public void ModularGrid_TinyClickIgnored_And_MinRoomClampedTo320x320()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // < 0.80m kisa tiklama / mikro-surukleme tamamen yoksayilir (Cells == 0)
            bool tinyDrag = graph.TryAddRoomRectWorldDrag(
                story: 0,
                worldStartXZ: new Vector2(1.0f, 1.0f),
                worldEndXZ: new Vector2(1.55f, 1.45f),
                in flat);

            Assert.That(tinyDrag, Is.False);
            Assert.That(graph.OccupiedCells.Count, Is.EqualTo(0));
            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(0));
            Assert.That(graph.Posts.Count, Is.EqualTo(0));

            // 1.60m x 1.60m (1x1 hucre) ilk oda otomatik 3.20m x 3.20m (2x2 hucre) olarak acilir
            bool firstRoom = graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(0, 0), in flat);
            Assert.That(firstRoom, Is.True);
            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(4), "First 1x1 room must clamp to 2x2 cells.");

            Vector2 size = graph.LocalBoundsMaxXZ - graph.LocalBoundsMinXZ;
            Assert.That(size.X, Is.EqualTo(3.20f).Within(1e-4f));
            Assert.That(size.Y, Is.EqualTo(3.20f).Within(1e-4f));
            Assert.That(graph.Posts.Count, Is.EqualTo(4));
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);
        }

        [Test]
        public void ModularGrid_AdjacentRoomUnion_L_T_U_H_SharedWallInteriorDoor_StripsWindow()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // Ana govde: 6x2 hucre (9.6m x 3.2m -> x: 0..5, z: 0..1)
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in flat), Is.True);

            // Kuzey dis duvarindaki (z = 3.2m) 3 bolmeyi bul:
            // Bati bolmeye (x: 0..3.2m) Door, Orta bolmeye (x: 3.2..6.4m) SingleWindow koy, Dogu bolmeyi (x: 6.4..9.6m) Solid birak
            int westNorthBayId = -1;
            int midNorthBayId = -1;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (MathF.Abs(b.LocalA.Y - 3.20f) < 1e-3f && MathF.Abs(b.LocalB.Y - 3.20f) < 1e-3f)
                {
                    float midX = 0.5f * (b.LocalA.X + b.LocalB.X);
                    if (midX < 3.20f) westNorthBayId = b.BayId;
                    else if (midX < 6.40f) midNorthBayId = b.BayId;
                }
            }

            Assert.That(westNorthBayId, Is.GreaterThan(0));
            Assert.That(midNorthBayId, Is.GreaterThan(0));
            Assert.That(graph.TrySetWallOpening(westNorthBayId, WallOpeningKind.Door), Is.True);
            Assert.That(graph.TrySetWallOpening(midNorthBayId, WallOpeningKind.SingleWindow), Is.True);

            // 1) Orta bolmeye (x: 2..3, z: 2..3) bitisik oda ekle -> T-Plan! Pencereli eski dis duvar InteriorPartition olur ve penceresi kaldirilir!
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(2, 2), new CellCoord(3, 3), in flat), Is.True);
            ModularWallBay sharedMid = FindSingleBayAtSegment(graph, 0, new Vector2(3.20f, 3.20f), new Vector2(6.40f, 3.20f));
            Assert.That(sharedMid.EdgeKind, Is.EqualTo(ModularEdgeKind.InteriorPartition));
            Assert.That(sharedMid.Opening, Is.EqualTo(WallOpeningKind.Solid), "Exterior window on shared wall must be stripped.");

            // 2) Bati bolmeye (x: 0..1, z: 2..3) bitisik oda ekle -> eski dis kapi KORUNUR!
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(1, 3), in flat), Is.True);
            ModularWallBay sharedWest = FindSingleBayAtSegment(graph, 0, new Vector2(0f, 3.20f), new Vector2(3.20f, 3.20f));
            Assert.That(sharedWest.EdgeKind, Is.EqualTo(ModularEdgeKind.InteriorPartition));
            Assert.That(sharedWest.Opening, Is.EqualTo(WallOpeningKind.Door), "Existing door on shared wall must be preserved.");

            // 3) Yeni L / U / H birlesimi: Dogu Solid bolmeye (x: 4..5, z: -2..-1 guney + z: 2..3 kuzey) ve Bati guneye (x: 0..1, z: -2..-1) kanatlar ekle -> H-Plan!
            //    Solid dis duvara yeni oda eklendiginde ortak duvara otomatik ic Door acilir!
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(4, -2), new CellCoord(5, -1), in flat), Is.True); // L-benzeri guneydogu kol
            ModularWallBay sharedSouthEast = FindSingleBayAtSegment(graph, 0, new Vector2(6.40f, 0f), new Vector2(9.60f, 0f));
            Assert.That(sharedSouthEast.EdgeKind, Is.EqualTo(ModularEdgeKind.InteriorPartition));
            Assert.That(sharedSouthEast.Opening, Is.EqualTo(WallOpeningKind.Door), "Solid shared wall must auto-open interior door.");

            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, -2), new CellCoord(1, -1), in flat), Is.True); // U-alt kollar
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(4, 2), new CellCoord(5, 3), in flat), Is.True);   // H-tamamlama

            // Cift duvar / cakisan bay kontrolu: Hicbir iki bay ayni katta ayni orta noktayi paylasamaz (0 cakisma!)
            AssertZeroDuplicateWallBays(graph);
        }

        [Test]
        public void ModularGrid_EnclosedCourtyard_OPlan_OuterAndInnerRings_OpenCenter()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // 6x6 dis halka (0..5 x 0..5), merkezde 2x2 (2..3 x 2..3) acik ic avlu (O-Plan)
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in flat), Is.True); // Guney kanat
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 4), new CellCoord(5, 5), in flat), Is.True); // Kuzey kanat
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(1, 3), in flat), Is.True); // Bati kanat
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(4, 2), new CellCoord(5, 3), in flat), Is.True); // Dogu kanat

            Assert.That(graph.GetOccupiedCellCount(0), Is.EqualTo(32));
            Assert.That(graph.HasEnclosedCourtyard(0), Is.True);

            // Merkez 2x2 hucreler bos (Occupied == false) ve avlu olarak isaretli
            for (int cz = 2; cz <= 3; cz++)
            {
                for (int cx = 2; cx <= 3; cx++)
                {
                    var cell = new CellCoord(cx, cz);
                    Assert.That(graph.IsCellOccupied(0, cell), Is.False);
                    Assert.That(graph.IsCourtyardCell(0, cell), Is.True);
                }
            }

            // Hem dis cevre (0..9.6m) hem ic avlu halkasi (3.2..6.4m) Exterior duvar olmalidir
            int outerExteriorBays = 0;
            int innerCourtyardExteriorBays = 0;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.EdgeKind != ModularEdgeKind.Exterior) continue;

                Vector2 mid = 0.5f * (b.LocalA + b.LocalB);
                bool onOuter = MathF.Abs(mid.X) < 1e-3f || MathF.Abs(mid.X - 9.60f) < 1e-3f ||
                               MathF.Abs(mid.Y) < 1e-3f || MathF.Abs(mid.Y - 9.60f) < 1e-3f;
                bool onInner = ((MathF.Abs(mid.X - 3.20f) < 1e-3f || MathF.Abs(mid.X - 6.40f) < 1e-3f) && mid.Y >= 3.20f - 1e-3f && mid.Y <= 6.40f + 1e-3f) ||
                               ((MathF.Abs(mid.Y - 3.20f) < 1e-3f || MathF.Abs(mid.Y - 6.40f) < 1e-3f) && mid.X >= 3.20f - 1e-3f && mid.X <= 6.40f + 1e-3f);

                if (onOuter) outerExteriorBays++;
                if (onInner) innerCourtyardExteriorBays++;
            }

            Assert.That(outerExteriorBays, Is.GreaterThanOrEqualTo(12));
            Assert.That(innerCourtyardExteriorBays, Is.EqualTo(4), "All 4 inner courtyard walls must be Exterior.");

            // Cati cozucu avlunun ortasini (3.45m..6.15m x 3.45m..6.15m) acik gokyuzu birakir!
            var solver = new ModularRoofFramingSolver();
            var roofRes = new ModularRoofFramingResult();
            foreach (RoofStylePreset style in new[] { RoofStylePreset.Gable, RoofStylePreset.Hip })
            {
                graph.RoofStyle = style;
                solver.Solve(graph, roofRes);
                Assert.That(roofRes.Planks.Count, Is.GreaterThan(0));

                for (int i = 0; i < roofRes.Planks.Count; i++)
                {
                    Vector3 c = roofRes.Planks[i].CenterLocal;
                    bool insideOpenCourtyard = c.X > 3.45f && c.X < 6.15f && c.Z > 3.45f && c.Z < 6.15f;
                    Assert.That(insideOpenCourtyard, Is.False,
                        $"O-Plan ({style}) roof plank #{i} at ({c.X:F2}, {c.Z:F2}) intruded into open courtyard!");
                }
            }
        }

        [Test]
        public void ModularGrid_SlopedTerrain_ExtendsDownslopePostsToSolidEmbed_ZeroFloating()
        {
            var graph = new ModularBuildingPlanGraph();
            // x = 0.0m -> GroundY = 10.0m, x = 6.4m -> GroundY = 11.8m (DeltaY = 1.80m yamac!)
            var slope = new SlopedTerrainProbeSource(baseY: 10.0f, minX: 0f, maxX: 6.40f, deltaY: 1.80f);

            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 2), in slope), Is.True);
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);
            // A.2 contract: BaseGroundY aligns to min(valid occupied corner groundY), not max.
            Assert.That(graph.BaseGroundY, Is.EqualTo(10.00f).Within(1e-3f), "BaseGroundY must align to minValidGroundY (A.2).");

            int downslopePostCount = 0;
            int upslopePostCount = 0;

            for (int i = 0; i < graph.Posts.Count; i++)
            {
                ModularPostSpec p = graph.Posts[i];
                Assert.That(p.IsGrounded, Is.True);
                float expectedGroundY = slope.Sample(p.WorldXZ).GroundY;
                Assert.That(p.GroundY, Is.EqualTo(expectedGroundY).Within(1e-3f));

                // Tum temel direkleri Min(BaseGroundY, GroundY) - 0.65m kotuna gomulur (0 havada direk!)
                float expectedAnchorY = MathF.Min(graph.BaseGroundY, expectedGroundY);
                Assert.That(p.BaseY, Is.LessThanOrEqualTo(expectedGroundY - 0.65f + 1e-4f),
                    $"Post #{p.PostId} at X={p.LocalXZ.X:F2} floating! BaseY={p.BaseY:F2}, GroundY={expectedGroundY:F2}");
                Assert.That(p.BaseY, Is.EqualTo(expectedAnchorY - 0.65f).Within(1e-3f));

                if (p.LocalXZ.X < 0.05f)
                {
                    downslopePostCount++;
                    Assert.That(p.BaseY, Is.EqualTo(10.0f - 0.65f).Within(1e-3f));
                }
                else if (p.LocalXZ.X > 6.35f)
                {
                    upslopePostCount++;
                    Assert.That(p.BaseY, Is.EqualTo(10.0f - 0.65f).Within(1e-3f));
                }
            }

            Assert.That(downslopePostCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(upslopePostCount, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ModularGrid_UpperStoryJetty_160mAllowed_Over160mAddsPorchColumns()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // Zemin kat: 3x3 (4.8m x 4.8m -> x: 0..2, z: 0..2)
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(2, 2), in flat), Is.True);

            // 1) Ust katta 1.60m (1 hucre: x=3) cikma -> SupportedJetty onayli, PorchColumn gerekmez
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(3, 2), in flat), Is.True);
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);
            Assert.That(graph.GetCellFlags(1, new CellCoord(3, 1)) & GridCellFlags.SupportedJetty,
                Is.EqualTo(GridCellFlags.SupportedJetty));
            Assert.That(CountPostsWithRole(graph, PostRoleFlags.PorchColumn), Is.EqualTo(0));

            // 2) Ust katta 3.20m (2 hucre: x=4) cikma -> altina otomatik PorchColumn uretilir!
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(4, 2), in flat), Is.True);
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);
            Assert.That(graph.GetCellFlags(1, new CellCoord(4, 1)) & GridCellFlags.SupportedPorch,
                Is.EqualTo(GridCellFlags.SupportedPorch));
            Assert.That(CountPostsWithRole(graph, PostRoleFlags.PorchColumn), Is.GreaterThan(0),
                "> 1.60m overhang on valid terrain must automatically add grounded PorchColumn supports.");

            // 3) Gecersiz arazi (x >= 6.40m su) uzerine 3.20m cikma -> dogrulama uyarisi verir!
            var waterUnderOverhang = new WaterBoundaryTerrainProbeSource(waterStartX: 6.30f);
            graph.RebuildTopologyAndPostsSinglePass(in waterUnderOverhang);
            Assert.That(graph.Validation.IsValidForConfirm, Is.False);
            Assert.That(graph.Validation.UnsupportedUpperCellCount, Is.GreaterThan(0));
        }

        [Test]
        public void ModularGrid_UpperStoryExteriorOpening_SkipsDoorWithoutBalcony()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // Balkonsuz 2 katli ev: Zemin ve 2. kat ayni (0..3 x 0..3) ayak izinde
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 3), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(3, 3), in flat), Is.True);

            int upperSouthBayId = FindFirstStorySouthBayId(graph, story: 1);
            Assert.That(upperSouthBayId, Is.GreaterThan(0));
            Assert.That(graph.TryGetWallBay(upperSouthBayId, out ModularWallBay noBalconyBay), Is.True);
            Assert.That(noBalconyBay.HasBalconyOutside, Is.False);
            Assert.That(noBalconyBay.Opening, Is.EqualTo(WallOpeningKind.Solid));

            // Balkonsuz 2. kat dis duvarinda TryCycleWallOpening Door adimini atlayip dogrudan SingleWindow acar!
            Assert.That(graph.TryCycleWallOpening(upperSouthBayId), Is.True);
            Assert.That(graph.TryGetWallBay(upperSouthBayId, out ModularWallBay cycledNoBalcony), Is.True);
            Assert.That(cycledNoBalcony.Opening, Is.EqualTo(WallOpeningKind.SingleWindow));
            Assert.That(graph.TrySetWallOpening(upperSouthBayId, WallOpeningKind.Door), Is.False);

            // Zemin kati guneye uzatarak (z: -2..-1) 2. katin guney dis duvarinin onunde balkon/teras olustur!
            Assert.That(graph.TrySetWallOpening(upperSouthBayId, WallOpeningKind.Solid), Is.True);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, -2), new CellCoord(3, -1), in flat), Is.True);

            int balconySouthBayId = FindFirstStorySouthBayId(graph, story: 1);
            Assert.That(graph.TryGetWallBay(balconySouthBayId, out ModularWallBay withBalconyBay), Is.True);
            Assert.That(withBalconyBay.HasBalconyOutside, Is.True);

            // Balkonlu 2. kat dis duvarinda TryCycleWallOpening Solid -> Door acar!
            Assert.That(graph.TryCycleWallOpening(balconySouthBayId), Is.True);
            Assert.That(graph.TryGetWallBay(balconySouthBayId, out ModularWallBay cycledWithBalcony), Is.True);
            Assert.That(cycledWithBalcony.Opening, Is.EqualTo(WallOpeningKind.Door));
        }

        [Test]
        public void ModularGrid_Valid45DegChamferCorner_ProducesPlanarHip_RejectsSkewed()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // L-plan: (0,0)..(3,2) ana oda + (4,0)..(5,1) dogu kanat
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 2), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(4, 0), new CellCoord(5, 1), in flat), Is.True);

            // Icbukey / ic kose (3, 1) ve duz kenar hucresi (1, 0) pahlanamaz!
            Assert.That(graph.TryToggleCornerChamfer45(0, new CellCoord(3, 1)), Is.False, "Concave junction must reject chamfer.");
            Assert.That(graph.TryToggleCornerChamfer45(0, new CellCoord(1, 0)), Is.False, "Non-corner edge cell must reject chamfer.");

            // Gecerli disbukey dis kose (0, 2) (-X, +Z Kuzeybati dis kose) pahlanir!
            Assert.That(graph.TryToggleCornerChamfer45(0, new CellCoord(0, 2)), Is.True);
            Assert.That(graph.GetCellChamfer(0, new CellCoord(0, 2)), Is.EqualTo(CornerChamferMask.CutNorthWest));

            int chamferBayCount = 0;
            float expectedChamferSpan = ModularBuildingPlanGraph.HalfModuleM * MathF.Sqrt(2f); // ~2.26274m
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                Vector2 dir = Vector2.Normalize(b.LocalB - b.LocalA);
                float absX = MathF.Abs(dir.X);
                float absZ = MathF.Abs(dir.Y);

                bool isOrtho = (absX < 1e-4f && MathF.Abs(absZ - 1f) < 1e-4f) ||
                               (absZ < 1e-4f && MathF.Abs(absX - 1f) < 1e-4f);
                bool isExact45 = MathF.Abs(absX - MathF.Sqrt(0.5f)) < 1e-4f &&
                                 MathF.Abs(absZ - MathF.Sqrt(0.5f)) < 1e-4f;

                Assert.That(isOrtho || isExact45, Is.True, $"Skewed non-45/90 wall bay detected: dir=({dir.X:F4},{dir.Y:F4})");

                if (b.EdgeKind == ModularEdgeKind.ChamferExterior45)
                {
                    chamferBayCount++;
                    Assert.That(b.SpanM, Is.EqualTo(expectedChamferSpan).Within(1e-3f));
                }
            }
            Assert.That(chamferBayCount, Is.EqualTo(1));

            // Pahli planda Hip ve Gable cati %100 duzlemsel ve sifir cakismali uretilir
            var solver = new ModularRoofFramingSolver();
            var roofRes = new ModularRoofFramingResult();
            foreach (RoofStylePreset style in new[] { RoofStylePreset.Hip, RoofStylePreset.Gable })
            {
                graph.RoofStyle = style;
                solver.Solve(graph, roofRes);
                Assert.That(roofRes.Facets.Count, Is.GreaterThan(0));
                Assert.That(roofRes.MaxPlaneDeviationM, Is.LessThan(1e-4f));
                Assert.That(roofRes.MaxPlankOverlapM, Is.EqualTo(0f));
            }
        }

        [Test]
        public void ModularGrid_SinglePassPostEmitter_MacroEqualsFpsPosts_No96PostExplosion()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            var elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            foreach (StarterPresetKind preset in new[] { StarterPresetKind.FamilyHouse2Story, StarterPresetKind.LManor2Story })
            {
                graph.StampStarterPreset(preset, Vector2.Zero, 0f, in flat);
                emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

                int fpsPosts = 0;
                int fpsGroundedPosts = 0;
                for (int i = 0; i < elements.Count; i++)
                {
                    if (elements[i].Kind == PlanElementKind.Post)
                    {
                        fpsPosts++;
                        if (elements[i].IsGrounded) fpsGroundedPosts++;
                    }
                }

                int macroPosts = 0;
                for (int i = 0; i < macroVolumes.Count; i++)
                {
                    if (macroVolumes[i].Kind == PlanElementKind.Post) macroPosts++;
                }

                Assert.That(macroPosts, Is.EqualTo(fpsPosts), $"{preset}: macroPostCount must equal fpsPostCount.");
                Assert.That(fpsGroundedPosts, Is.EqualTo(graph.Posts.Count), $"{preset}: emitter must never invent extra grounded posts.");
                Assert.That(graph.Posts.Count, Is.InRange(12, 24), $"{preset}: Posts.Count={graph.Posts.Count} must be in [12..24] (no 96-post explosion).");
            }
        }

        [Test]
        public void ModularGrid_Resize_UniformScale_EraseWing_StairwellRelocate_InvalidTerrain()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // 1) Ctrl Orantili Olcekleme: 6x4 (9.6m x 6.4m, aspect=1.5) -> +3 yarim-modul -> 9x6 (14.4m x 9.6m, aspect=1.5, diff=0.000 <= 0.03)
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 3), in flat), Is.True);
            Vector2 oldSize = graph.LocalBoundsMaxXZ - graph.LocalBoundsMinXZ;
            float oldAspect = oldSize.X / oldSize.Y;

            int eastBayId = FindExteriorBayWithOutwardNormal(graph, story: 0, wantEast: true);
            Assert.That(eastBayId, Is.GreaterThan(0));
            Assert.That(graph.TryResizeWallByGridSteps(eastBayId, deltaHalfModules: 3, uniformScaleAll: true, in flat), Is.True);

            Vector2 newSize = graph.LocalBoundsMaxXZ - graph.LocalBoundsMinXZ;
            float newAspect = newSize.X / newSize.Y;
            Assert.That(newSize.X, Is.GreaterThan(oldSize.X));
            Assert.That(MathF.Abs(newAspect - oldAspect), Is.LessThanOrEqualTo(0.03f));

            // 2) Ek oda silindiginde ortak duvar tekrar Exterior olur; BuiltLocked hucre silinemez!
            graph.Clear();
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(2, 0), new CellCoord(2, 1), in flat), Is.True);

            ModularWallBay sharedBeforeErase = FindSingleBayAtSegment(graph, 0, new Vector2(3.20f, 0f), new Vector2(3.20f, 3.20f));
            Assert.That(sharedBeforeErase.EdgeKind, Is.EqualTo(ModularEdgeKind.InteriorPartition));

            Assert.That(graph.TryEraseCellOrEdge(0, new CellCoord(2, 0), -1, in flat), Is.True);
            Assert.That(graph.TryEraseCellOrEdge(0, new CellCoord(2, 1), -1, in flat), Is.True);

            ModularWallBay revertedExterior = FindSingleBayAtSegment(graph, 0, new Vector2(3.20f, 0f), new Vector2(3.20f, 3.20f));
            Assert.That(revertedExterior.EdgeKind, Is.EqualTo(ModularEdgeKind.Exterior));

            // BuiltLocked hucre (0, 0) silinemez
            Span<Vector3> lockedPos = stackalloc Vector3[] { new Vector3(0.80f, 0.50f, 0.80f) };
            graph.LockBuiltRegionsFromNodes(lockedPos);
            Assert.That(graph.GetCellFlags(0, new CellCoord(0, 0)) & GridCellFlags.BuiltLocked, Is.EqualTo(GridCellFlags.BuiltLocked));
            Assert.That(graph.TryEraseCellOrEdge(0, new CellCoord(0, 0), -1, in flat), Is.False);
            Assert.That(graph.IsCellOccupied(0, new CellCoord(0, 0)), Is.True);

            // 3) Merdiven kuyusu: oda daraltilinca en yakin gecerli 1x2 yuvaya kayar; ust kat silinince temizlenir
            graph.Clear();
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 1), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(3, 1), in flat), Is.True);
            Assert.That(graph.TryPlaceOrRotateStairwell(0, new CellCoord(3, 0), direction4: 0), Is.True);
            Assert.That(graph.Stairwells.Count, Is.EqualTo(1));
            Assert.That(graph.Stairwells[0].OriginCell, Is.EqualTo(new CellCoord(3, 0)));

            // x = 3 sutununu daralt -> merdiven x <= 2 icine otomatik tasinir!
            int shrinkEastBay = FindExteriorBayWithOutwardNormal(graph, story: 0, wantEast: true);
            Assert.That(graph.TryResizeWallByGridSteps(shrinkEastBay, deltaHalfModules: -1, uniformScaleAll: false, in flat), Is.True);
            Assert.That(graph.Stairwells.Count, Is.EqualTo(1));
            Assert.That(graph.Stairwells[0].IsValid, Is.True);
            Assert.That(graph.Stairwells[0].OriginCell.X, Is.LessThan(3));

            // Ust kattaki tum hucreleri sil -> bina 1 kata duser, merdiven temizce kaldirilir
            for (int cx = 0; cx <= 2; cx++)
            {
                for (int cz = 0; cz <= 1; cz++)
                {
                    graph.TryEraseCellOrEdge(1, new CellCoord(cx, cz), -1, in flat);
                }
            }
            Assert.That(graph.StoryCount, Is.EqualTo(1));
            Assert.That(graph.Stairwells.Count, Is.EqualTo(0));

            // 4) Su hucresi / gecersiz arazi -> IsValidForConfirm == false, PrimaryIssueCode == 1 (Water)
            var waterProbe = new WaterBoundaryTerrainProbeSource(waterStartX: 1.50f);
            graph.Clear();
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(1, 1), in waterProbe), Is.True);
            Assert.That(graph.Validation.IsValidForConfirm, Is.False);
            Assert.That(graph.Validation.InvalidTerrainCellCount, Is.GreaterThan(0));
            Assert.That(graph.Validation.PrimaryIssueCode, Is.EqualTo((byte)1));
        }

        [Test]
        public void ModularGrid_UndoRedo_32Steps_ExactRoundTrip_ZeroGc()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // Baslangic durumu S_0: 2x2 temel oda (0..1 x 0..1)
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(1, 1), in flat), Is.True);
            GraphDigest digest0 = CaptureGraphDigest(graph);

            // Tam 32 ardisik gecerli mutasyon uygula (16 yeni hucre ekleme + 16 aciklik cevirme = 32 Undo adimi!)
            for (int step = 0; step < 16; step++)
            {
                int cx = 2 + (step % 8);
                int cz = step / 8;
                bool added = graph.TryAddRoomRect(0, new CellCoord(cx, cz), new CellCoord(cx, cz), in flat);
                Assert.That(added, Is.True, $"Mutation step {step} (add cell) failed.");
            }

            for (int step = 0; step < 16; step++)
            {
                int targetBayId = graph.WallBays[step % graph.WallBays.Count].BayId;
                bool cycled = graph.TryCycleWallOpening(targetBayId);
                Assert.That(cycled, Is.True, $"Mutation step {16 + step} (cycle opening) failed.");
            }

            GraphDigest digest32 = CaptureGraphDigest(graph);
            Assert.That(digest32.OccupiedCount, Is.EqualTo(digest0.OccupiedCount + 16));

            // JIT isinmasi: 1 Undo + 1 Redo
            Assert.That(graph.TryUndo(), Is.True);
            Assert.That(graph.TryRedo(), Is.True);

            // Kararli durumda 32 TryUndo() + 32 TryRedo() -> 0 B GC ve %100 birebir durum esitligi!
            // Not: NUnit Assert.That(bool, Is.True) her cagrida Constraint nesnesi tahsis ettigi icin
            // olcum bolgesi icinde yalnizca saf boolean toplama kullanilir.
            bool allUndosSucceeded = true;
            bool allRedosSucceeded = true;

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 32; i++)
            {
                if (!graph.TryUndo()) allUndosSucceeded = false;
            }
            GraphDigest afterUndo32 = CaptureGraphDigest(graph);

            for (int i = 0; i < 32; i++)
            {
                if (!graph.TryRedo()) allRedosSucceeded = false;
            }
            bool extraRedo = graph.TryRedo();
            GraphDigest afterRedo32 = CaptureGraphDigest(graph);

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(allUndosSucceeded, Is.True);
            Assert.That(allRedosSucceeded, Is.True);
            Assert.That(extraRedo, Is.False);
            Assert.That(afterUndo32, Is.EqualTo(digest0), "32x Undo must restore exact initial cell & opening state.");
            Assert.That(afterRedo32, Is.EqualTo(digest32), "32x Redo must restore exact 32nd-step cell & opening state.");
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0),
                $"32x Undo/Redo round-trip allocated {allocAfter - allocBefore} bytes (expected 0 B).");
        }

        // =========================================================================
        // T14 .. T16 : CANONICAL ROOF FRAMING & STRUCTURAL ANALYZER TESTS (FAZ R3)
        // =========================================================================

        [Test]
        public void ModularRoofSolver_GableHipShedFlat_L_T_U_O_ZeroFloatingPosts_45DegValleys()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var solver = new ModularRoofFramingSolver();
            var result = new ModularRoofFramingResult();

            string[] shapeNames = { "Rect", "L", "T", "U", "O" };
            float invSqrt2 = MathF.Sqrt(0.5f);

            for (int shapeIdx = 0; shapeIdx < shapeNames.Length; shapeIdx++)
            {
                StampCanonicalTopologyShape(graph, shapeIdx, in flat);
                bool hasConcaveValley = shapeIdx >= 1; // L, T, U, O

                foreach (RoofStylePreset style in AllRoofStyles)
                {
                    graph.RoofStyle = style;
                    solver.Solve(graph, result);

                    string label = $"{shapeNames[shapeIdx]}/{style}";
                    Assert.That(result.Facets.Count, Is.GreaterThan(0), $"{label} produced 0 facets.");
                    Assert.That(result.Rafters.Count, Is.GreaterThan(0), $"{label} produced 0 rafters.");
                    Assert.That(result.Planks.Count, Is.GreaterThan(0), $"{label} produced 0 planks.");
                    Assert.That(result.FloatingGablePostCount, Is.EqualTo(0), $"{label} has floating gable posts!");
                    Assert.That(result.MaxPlaneDeviationM, Is.LessThan(1e-4f), $"{label} non-planar deviation={result.MaxPlaneDeviationM}.");

                    if (hasConcaveValley && (style == RoofStylePreset.Gable || style == RoofStylePreset.Hip))
                    {
                        Assert.That(result.ValleyRafterCount, Is.GreaterThan(0), $"{label} must emit 45-degree ValleyRafters.");

                        int checkedValleys = 0;
                        for (int r = 0; r < result.Rafters.Count; r++)
                        {
                            RoofRafterSpec raf = result.Rafters[r];
                            if (raf.Role != RoofRafterRole.Valley) continue;
                            checkedValleys++;

                            Vector2 horiz = new Vector2(raf.TopLocal.X - raf.BottomLocal.X, raf.TopLocal.Z - raf.BottomLocal.Z);
                            float hLen = horiz.Length();
                            Assert.That(hLen, Is.GreaterThan(0.20f), $"{label} degenerate valley rafter.");
                            Vector2 hUnit = horiz / hLen;
                            Assert.That(MathF.Abs(hUnit.X), Is.EqualTo(invSqrt2).Within(1e-3f), $"{label} valley X not 45 deg.");
                            Assert.That(MathF.Abs(hUnit.Y), Is.EqualTo(invSqrt2).Within(1e-3f), $"{label} valley Z not 45 deg.");
                        }
                        Assert.That(checkedValleys, Is.EqualTo(result.ValleyRafterCount));
                    }
                }
            }
        }

        [Test]
        public void ModularRoofSolver_Individual024x0045Planks_0246Pitch_0008Gap_RidgeCap_ZeroOverlap()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var solver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            var elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            foreach (StarterPresetKind preset in new[] { StarterPresetKind.FamilyHouse2Story, StarterPresetKind.LManor2Story })
            {
                foreach (RoofStylePreset style in new[] { RoofStylePreset.Gable, RoofStylePreset.Hip })
                {
                    graph.StampStarterPreset(preset, Vector2.Zero, 0f, in flat);
                    graph.RoofStyle = style;
                    emitter.EmitModular(graph, solver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);

                    string label = $"{preset}/{style}";
                    Assert.That(roofResult.Planks.Count, Is.GreaterThan(20), $"{label} plank count too low.");
                    if (roofResult.Ridges.Count > 0)
                    {
                        Assert.That(roofResult.RidgeCaps.Count, Is.GreaterThan(0), $"{label} missing RidgeCapBoards.");
                    }
                    else
                    {
                        // Kare (6.4m x 6.4m) piramit Hip catida 4 sirt mertegi tek tepe noktasinda bulusur (yatay mahya boyu = 0m)
                        Assert.That(style, Is.EqualTo(RoofStylePreset.Hip));
                        Assert.That(roofResult.HipRafterCount, Is.GreaterThanOrEqualTo(4));
                    }
                    Assert.That(roofResult.MaxPlankOverlapM, Is.EqualTo(0.000f), $"{label} 3D OBB plank overlap={roofResult.MaxPlankOverlapM:F5}m.");
                    Assert.That(roofResult.GableClipCount, Is.EqualTo(0), $"{label} gable logs clipped through roof.");

                    // Cati tahtalari: WidthM <= 0.2401f, ThicknessM == 0.045f
                    int verifiedRowPitchPairs = 0;
                    int verifiedBayGapPairs = 0;

                    for (int i = 0; i < roofResult.Planks.Count; i++)
                    {
                        RoofPlankSpec p = roofResult.Planks[i];
                        Assert.That(p.WidthM, Is.LessThanOrEqualTo(0.2401f), $"{label} plank #{i} width={p.WidthM:F4}m > 0.24m.");
                        Assert.That(p.ThicknessM, Is.EqualTo(0.045f).Within(1e-5f), $"{label} plank #{i} thickness={p.ThicknessM:F4}m.");
                    }

                    // Ayni yuzey uzerinde ardisik tam-genislik (0.24m) satirlar arasi adim == 0.246m ve ayni satirda komsu bay derzi >= 0.008m
                    for (int f = 0; f < roofResult.Facets.Count; f++)
                    {
                        RoofFacetSpec facet = roofResult.Facets[f];
                        for (int i = 0; i < roofResult.Planks.Count; i++)
                        {
                            RoofPlankSpec a = roofResult.Planks[i];
                            if (a.FacetId != facet.FacetId) continue;

                            for (int j = i + 1; j < roofResult.Planks.Count; j++)
                            {
                                RoofPlankSpec b = roofResult.Planks[j];
                                if (b.FacetId != facet.FacetId) continue;

                                if (b.RowIndex == a.RowIndex + 1 &&
                                    a.WidthM >= 0.2399f && b.WidthM >= 0.2399f &&
                                    MathF.Abs(Vector3.Dot(b.CenterLocal - a.CenterLocal, facet.EaveDirLocal)) < 0.05f)
                                {
                                    float pitch = Vector3.Dot(b.CenterLocal - a.CenterLocal, facet.UpSlopeDirLocal);
                                    Assert.That(pitch, Is.EqualTo(0.246f).Within(1e-3f), $"{label} row pitch mismatch.");
                                    verifiedRowPitchPairs++;
                                }

                                if (b.RowIndex == a.RowIndex)
                                {
                                    float along = MathF.Abs(Vector3.Dot(b.CenterLocal - a.CenterLocal, facet.EaveDirLocal));
                                    float edgeGap = along - 0.5f * (a.LengthM + b.LengthM);
                                    if (edgeGap > 0f && edgeGap < 0.05f)
                                    {
                                        Assert.That(edgeGap, Is.EqualTo(0.008f).Within(1e-3f), $"{label} bay seam gap={edgeGap:F4}m.");
                                        verifiedBayGapPairs++;
                                    }
                                }
                            }
                        }
                    }

                    Assert.That(verifiedRowPitchPairs, Is.GreaterThan(0), $"{label} verified 0 row pitch pairs.");
                    Assert.That(verifiedBayGapPairs, Is.GreaterThan(0), $"{label} verified 0 bay seam gap pairs.");

                    // Doseme tahtalari da Width <= 0.2401m ve Thickness == 0.045m
                    int floorPlankCount = 0;
                    for (int i = 0; i < elements.Count; i++)
                    {
                        PlanElementEmit el = elements[i];
                        if (el.Kind != PlanElementKind.FloorPlank) continue;
                        floorPlankCount++;
                        Assert.That(el.DiameterM, Is.LessThanOrEqualTo(0.2401f));
                        Assert.That(el.HalfExtents.Y * 2f, Is.EqualTo(0.045f).Within(1e-4f));
                    }
                    Assert.That(floorPlankCount, Is.GreaterThan(0));
                }
            }
        }

        [Test]
        public void ModularRoofSolver_MatchesCanonicalF2Constants_And_ZeroCollapseInAnalyzer()
        {
            // 1) CanonicalCarpentrySpec sabitlerinin [F2] / Settlement ile birebir esitligi
            Assert.That(CanonicalCarpentrySpec.PostDiameterM, Is.EqualTo(0.34f));
            Assert.That(CanonicalCarpentrySpec.WallLogDiameterM, Is.EqualTo(0.28f));
            Assert.That(CanonicalCarpentrySpec.BeamDiameterM, Is.EqualTo(0.30f));
            Assert.That(CanonicalCarpentrySpec.TieBeamDiameterM, Is.EqualTo(0.22f));
            Assert.That(CanonicalCarpentrySpec.RidgeBeamDiameterM, Is.EqualTo(0.28f));
            Assert.That(CanonicalCarpentrySpec.RafterDiameterM, Is.EqualTo(0.22f));
            Assert.That(CanonicalCarpentrySpec.PlankWidthM, Is.EqualTo(0.24f));
            Assert.That(CanonicalCarpentrySpec.PlankThicknessM, Is.EqualTo(0.045f));
            Assert.That(CanonicalCarpentrySpec.FloorRowPitchM, Is.EqualTo(0.246f));
            Assert.That(CanonicalCarpentrySpec.RoofRowPitchM, Is.EqualTo(0.246f));
            Assert.That(CanonicalCarpentrySpec.RoofBaySeamGapM, Is.EqualTo(0.008f));
            Assert.That(CanonicalCarpentrySpec.FloorBaySeamGapM, Is.EqualTo(0.006f));
            Assert.That(CanonicalCarpentrySpec.RidgeCapWidthM, Is.EqualTo(0.32f));
            Assert.That(CanonicalCarpentrySpec.RidgeCapSeamGapM, Is.EqualTo(0.012f));
            Assert.That(CanonicalCarpentrySpec.DefaultRoofPitchDeg, Is.EqualTo(32.0f));
            Assert.That(CanonicalCarpentrySpec.DefaultRafterBaySpanM, Is.EqualTo(1.60f));

            Assert.That(UnifiedSettlementStructureSpawner.CanonicalPlankWidthM, Is.EqualTo(CanonicalCarpentrySpec.PlankWidthM));
            Assert.That(UnifiedSettlementStructureSpawner.CanonicalPlankThicknessM, Is.EqualTo(CanonicalCarpentrySpec.PlankThicknessM));
            Assert.That(UnifiedSettlementStructureSpawner.RoofBaySeamGapM, Is.EqualTo(CanonicalCarpentrySpec.RoofBaySeamGapM));
            Assert.That(UnifiedSettlementStructureSpawner.FloorBaySeamGapM, Is.EqualTo(CanonicalCarpentrySpec.FloorBaySeamGapM));
            Assert.That(UnifiedSettlementStructureSpawner.RidgeCapWidthM, Is.EqualTo(CanonicalCarpentrySpec.RidgeCapWidthM));
            Assert.That(PostAndFillLogCabinEmitter.CanonicalPlankWidthM, Is.EqualTo(CanonicalCarpentrySpec.PlankWidthM));
            Assert.That(PostAndFillLogCabinEmitter.CanonicalPlankThickM, Is.EqualTo(CanonicalCarpentrySpec.PlankThicknessM));

            // 2) Tum 4 StarterPresetKind x 4 RoofStylePreset x 1..4 kat = 64 kombinasyon yapisal analiz kontrolu!
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            var elements = new List<PlanElementEmit>(2048);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(2048);
            var dagEmits = new List<StructuredPlanEmit>(2048);
            var dagEdges = new List<DagEdgePair>(4096);

            var nodesBuf = new BlueprintNodeSpec[2048];
            var evalsBuf = new BlueprintNodeEvaluation[2048];
            var failures = new List<string>();
            int checkedCombinations = 0;

            foreach (StarterPresetKind preset in AllStarterPresets)
            {
                for (int stories = 1; stories <= 4; stories++)
                {
                    foreach (RoofStylePreset roof in AllRoofStyles)
                    {
                        ConfigureStarterPresetForStories(graph, preset, stories, roof, in flat);
                        Assert.That(graph.StoryCount, Is.EqualTo(stories));

                        emitter.EmitModular(
                            graph, roofSolver, roofResult,
                            elements, zones, openings, macroVolumes, dagEmits, dagEdges);
                        Assert.That(elements.Count, Is.GreaterThan(0), $"{preset}/{stories}F/{roof} emitted 0 elements.");

                        int nodeCount = FillBlueprintNodes(elements, ref nodesBuf, ref evalsBuf);
                        BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                            nodesBuf.AsSpan(0, nodeCount),
                            evalsBuf.AsSpan(0, nodeCount));

                        checkedCombinations++;
                        if (summary.CollapseCount != 0 || !summary.WillStand)
                        {
                            string diag = TimberBlueprintStructuralAnalyzer.FormatLastFailureSummary(8);
                            int firstFailIdx = -1;
                            for (int ni = 0; ni < nodeCount; ni++)
                            {
                                if (evalsBuf[ni].WillCollapse) { firstFailIdx = ni; break; }
                            }
                            string firstPos = firstFailIdx >= 0
                                ? $"first=#{nodesBuf[firstFailIdx].Id}({nodesBuf[firstFailIdx].Kind} pos={nodesBuf[firstFailIdx].Position} len={nodesBuf[firstFailIdx].LengthM:F2} he={nodesBuf[firstFailIdx].HalfExtents})"
                                : "";
                            failures.Add($"{preset} {stories}F {roof} (n={nodeCount}): Collapse={summary.CollapseCount}, Primary={summary.PrimaryFailure}, {firstPos}, Diag=[{diag}]");
                        }
                    }
                }
            }

            Assert.That(checkedCombinations, Is.EqualTo(64));
            Assert.That(failures, Is.Empty, "T16 structural collapse failures across 64 combinations:\n" + string.Join("\n", failures));
        }

        // =========================================================================
        // T17 .. T19 : REACTIVE BUILD DEPENDENCY DAG CONTRACT TESTS (FAZ R4)
        // =========================================================================

        [Test]
        public void BuildDependencyDag_T0AllPitsReady_Dig2Of8Pits_UnlocksOnlyThose2Posts()
        {
            // 6x2 hucre (9.6m x 3.2m, duz duvar) -> tam 8 adet L0_FoundationPit ve 8 adet zemin L1_Post uretir!
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in flat), Is.True);
            Assert.That(graph.Posts.Count, Is.EqualTo(8));

            var dag = BuildDagFromGraph(graph, out _, out _);

            // T0: Tum 8 L0_FoundationPit ReadyToDig, diger tum Post/Wall/Beam/Roof dugumleri Locked!
            int totalPits = 0;
            var pitIds = new List<int>(8);
            ReadOnlySpan<BlueprintDagNode> nodesT0 = dag.Nodes;
            for (int i = 0; i < nodesT0.Length; i++)
            {
                if (nodesT0[i].Layer == DagLayer.L0_FoundationPit)
                {
                    totalPits++;
                    pitIds.Add(i);
                    Assert.That(nodesT0[i].State, Is.EqualTo(DagNodeState.ReadyToDig));
                }
                else
                {
                    Assert.That(nodesT0[i].State, Is.EqualTo(DagNodeState.Locked),
                        $"Node #{i} ({nodesT0[i].Layer}) must be Locked at T0.");
                }
            }

            Assert.That(totalPits, Is.EqualTo(8));
            Assert.That(dag.ReadyDigCount, Is.EqualTo(8));
            Assert.That(dag.ReadyBuildCount, Is.EqualTo(0));
            Assert.That(dag.BuiltCount, Is.EqualTo(0));

            // Yalnizca 2 cukur kazildiginda (MarkBuilt): ReadyDigCount == 6, ReadyBuildCount == 2 (sadece o 2 direk!)
            Assert.That(dag.MarkBuilt(pitIds[0]), Is.True);
            Assert.That(dag.MarkBuilt(pitIds[1]), Is.True);

            Assert.That(dag.ReadyDigCount, Is.EqualTo(6));
            Assert.That(dag.ReadyBuildCount, Is.EqualTo(2));
            Assert.That(dag.BuiltCount, Is.EqualTo(2));

            int postChild0 = dag.GetDependents(pitIds[0])[0];
            int postChild1 = dag.GetDependents(pitIds[1])[0];

            ReadOnlySpan<BlueprintDagNode> nodesAfter = dag.Nodes;
            for (int i = 0; i < nodesAfter.Length; i++)
            {
                if (i == pitIds[0] || i == pitIds[1])
                {
                    Assert.That(nodesAfter[i].State, Is.EqualTo(DagNodeState.Built));
                }
                else if (i == postChild0 || i == postChild1)
                {
                    Assert.That(nodesAfter[i].Layer, Is.EqualTo(DagLayer.L1_Post));
                    Assert.That(nodesAfter[i].State, Is.EqualTo(DagNodeState.ReadyToBuild));
                }
                else if (nodesAfter[i].Layer == DagLayer.L0_FoundationPit)
                {
                    Assert.That(nodesAfter[i].State, Is.EqualTo(DagNodeState.ReadyToDig));
                }
                else
                {
                    Assert.That(nodesAfter[i].State, Is.EqualTo(DagNodeState.Locked));
                }
            }
        }

        [Test]
        public void BuildDependencyDag_Build2AdjacentPosts_UnlocksWallLogCourse0AndFloorBeam()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in flat), Is.True);
            Assert.That(graph.Posts.Count, Is.EqualTo(8));

            var dag = BuildDagFromGraph(graph, out _, out _);

            // Ilk WallBay'in iki komsu uc diregini (PostIndexA, PostIndexB) bul
            ModularWallBay targetBay = graph.WallBays[0];
            int postDagA = FindGroundedPostDagId(dag, graph.Posts[targetBay.PostIndexA].WorldXZ);
            int postDagB = FindGroundedPostDagId(dag, graph.Posts[targetBay.PostIndexB].WorldXZ);
            Assert.That(postDagA, Is.GreaterThanOrEqualTo(0));
            Assert.That(postDagB, Is.GreaterThanOrEqualTo(0));
            Assert.That(postDagA, Is.Not.EqualTo(postDagB));

            int pitDagA = dag.GetPrerequisites(postDagA)[0];
            int pitDagB = dag.GetPrerequisites(postDagB)[0];

            // Diger 6 cukura hic dokunmadan yalnizca bu 2 cukuru kaz ve bu 2 komsu diregi insa et!
            Assert.That(dag.MarkBuilt(pitDagA), Is.True);
            Assert.That(dag.MarkBuilt(pitDagB), Is.True);
            Assert.That(dag.ReadyDigCount, Is.EqualTo(6));

            Assert.That(dag.MarkBuilt(postDagA), Is.True);
            Assert.That(dag.MarkBuilt(postDagB), Is.True);
            Assert.That(dag.ReadyDigCount, Is.EqualTo(6), "Remaining 6 pits must still be untouched ReadyToDig.");

            // Bu bolmedeki WallLog(course=0) VE ust FloorBeam/WallPlate AYNI ANDA ReadyToBuild olmali;
            // course >= 1 ise hala Locked kalmali!
            int course0Id = -1;
            int course1Id = -1;
            int bayBeamId = -1;

            ReadOnlySpan<BlueprintDagNode> nodes = dag.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].WallBayId != targetBay.BayId) continue;

                if (nodes[i].Layer == DagLayer.L2a_WallLog)
                {
                    if (nodes[i].CourseIndex == 0) course0Id = i;
                    else if (nodes[i].CourseIndex == 1) course1Id = i;
                }
                else if (nodes[i].Layer == DagLayer.L2b_FloorBeamOrPlate)
                {
                    bayBeamId = i;
                }
            }

            Assert.That(course0Id, Is.GreaterThanOrEqualTo(0));
            Assert.That(course1Id, Is.GreaterThanOrEqualTo(0));
            Assert.That(bayBeamId, Is.GreaterThanOrEqualTo(0));

            Assert.That(dag.GetNode(course0Id).State, Is.EqualTo(DagNodeState.ReadyToBuild),
                "WallLog(course=0) must unlock immediately when its 2 endpoint posts are built.");
            Assert.That(dag.GetNode(bayBeamId).State, Is.EqualTo(DagNodeState.ReadyToBuild),
                "Top FloorBeam/WallPlate must unlock in parallel from its 2 endpoint posts (independent of WallLogs).");
            Assert.That(dag.GetNode(course1Id).State, Is.EqualTo(DagNodeState.Locked),
                "WallLog(course=1) must remain Locked until course=0 is built.");
        }

        [Test]
        public void BuildDependencyDag_KToKPlus1Wall_FloorDeck_2RaftersUnlock024RoofPlanks_AndRollback()
        {
            // 2 katli 4x2 (6.4m x 3.2m) Gable bina: duvar siralari, 2. kat doseme tahtalari ve 0.24m cati tahtalari
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            Assert.That(graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 1), in flat), Is.True);
            Assert.That(graph.TryAddRoomRect(1, new CellCoord(0, 0), new CellCoord(3, 1), in flat), Is.True);
            graph.RoofStyle = RoofStylePreset.Gable;

            var dag = BuildDagFromGraph(graph, out _, out _);

            // 1) WallLog(k) -> WallLog(k+1) zinciri
            ModularWallBay bay0 = graph.WallBays[0];
            int course0 = FindBayWallCourseDagId(dag, bay0.BayId, courseIndex: 0);
            int course1 = FindBayWallCourseDagId(dag, bay0.BayId, courseIndex: 1);
            int course2 = FindBayWallCourseDagId(dag, bay0.BayId, courseIndex: 2);
            Assert.That(course0, Is.GreaterThanOrEqualTo(0));
            Assert.That(course1, Is.GreaterThanOrEqualTo(0));
            Assert.That(course2, Is.GreaterThanOrEqualTo(0));

            BuildAncestorsOnly(dag, course0);
            Assert.That(dag.GetNode(course0).State, Is.EqualTo(DagNodeState.ReadyToBuild));
            Assert.That(dag.GetNode(course1).State, Is.EqualTo(DagNodeState.Locked));

            Assert.That(dag.MarkBuilt(course0), Is.True);
            Assert.That(dag.GetNode(course1).State, Is.EqualTo(DagNodeState.ReadyToBuild));
            Assert.That(dag.GetNode(course2).State, Is.EqualTo(DagNodeState.Locked));

            Assert.That(dag.MarkBuilt(course1), Is.True);
            Assert.That(dag.GetNode(course2).State, Is.EqualTo(DagNodeState.ReadyToBuild));

            // 2) 2 tasiyici kiris -> aralarindaki 0.24m doseme tahtalari (L3_FloorDeckOrStair) acilir
            int sampleFloorPlank = FindSampleNodeWithTwoDistinctParents(
                dag, DagLayer.L3_FloorDeckOrStair, PlanElementKind.FloorPlank, out int beamLeft, out int beamRight);
            Assert.That(sampleFloorPlank, Is.GreaterThanOrEqualTo(0));

            BuildAncestorsOnly(dag, beamLeft);
            BuildAncestorsOnly(dag, beamRight);
            Assert.That(dag.MarkBuilt(beamLeft), Is.True);
            Assert.That(dag.GetNode(sampleFloorPlank).State, Is.EqualTo(DagNodeState.Locked));

            Assert.That(dag.MarkBuilt(beamRight), Is.True);
            Assert.That(dag.GetNode(sampleFloorPlank).State, Is.EqualTo(DagNodeState.ReadyToBuild),
                "2 supporting floor beams must unlock their 0.24m floor deck planks.");

            // 3) Yalnizca 2 komsu mertek -> aralarindaki tum 0.24m cati tahtalari (L4b_RoofPlank) acilir (diger mertekler kilitli!)
            int sampleRoofPlank = FindSampleNodeWithTwoDistinctParents(
                dag, DagLayer.L4b_RoofPlank, PlanElementKind.RoofSheathing, out int rafterLeft, out int rafterRight);
            Assert.That(sampleRoofPlank, Is.GreaterThanOrEqualTo(0));
            Assert.That(dag.GetNode(rafterLeft).ElementKind, Is.EqualTo(PlanElementKind.Rafter));
            Assert.That(dag.GetNode(rafterRight).ElementKind, Is.EqualTo(PlanElementKind.Rafter));

            BuildAncestorsOnly(dag, rafterLeft);
            BuildAncestorsOnly(dag, rafterRight);
            Assert.That(dag.MarkBuilt(rafterLeft), Is.True);
            Assert.That(dag.GetNode(sampleRoofPlank).State, Is.EqualTo(DagNodeState.Locked));

            Assert.That(dag.MarkBuilt(rafterRight), Is.True);

            // Bu iki mertek arasindaki tum cati tahtalarini say (hepsi ReadyToBuild olmali, diger bay'lerdeki mertek/tahtalar Locked kalmali!)
            var unlockedBayPlanks = new List<int>();
            int lockedOtherRoofPlanks = 0;
            ReadOnlySpan<BlueprintDagNode> nodes = dag.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].Layer != DagLayer.L4b_RoofPlank) continue;
                ReadOnlySpan<int> pre = dag.GetPrerequisites(i);
                if (pre.Length == 2 &&
                    ((pre[0] == rafterLeft && pre[1] == rafterRight) || (pre[0] == rafterRight && pre[1] == rafterLeft)))
                {
                    unlockedBayPlanks.Add(i);
                    Assert.That(nodes[i].State, Is.EqualTo(DagNodeState.ReadyToBuild));
                }
                else if (nodes[i].State == DagNodeState.Locked)
                {
                    lockedOtherRoofPlanks++;
                }
            }

            Assert.That(unlockedBayPlanks.Count, Is.GreaterThanOrEqualTo(4));
            Assert.That(lockedOtherRoofPlanks, Is.GreaterThan(0), "Roof planks in unbuilt rafter bays must remain Locked.");

            // 4) Simetrik O(deg) geri alma (MarkUnbuilt): mertek sokuldugunde insa edilmemis 0.24m cati tahtalari aninda Locked'a doner!
            Assert.That(dag.MarkUnbuilt(rafterRight), Is.True);
            Assert.That(dag.GetNode(rafterRight).State, Is.EqualTo(DagNodeState.ReadyToBuild));

            for (int i = 0; i < unlockedBayPlanks.Count; i++)
            {
                int pId = unlockedBayPlanks[i];
                Assert.That(dag.GetNode(pId).State, Is.EqualTo(DagNodeState.Locked),
                    $"RoofPlank #{pId} must revert to Locked immediately when supporting rafter is unbuilt.");
                Assert.That(dag.IsInReadyList(pId), Is.False);
            }
        }

        // =========================================================================
        // T20 : FULL PIPELINE STEADY-STATE ZERO-GC CONTRACT TEST (FAZ R6)
        // =========================================================================

        [Test]
        public void SteadyState_GridRebuild_RoofSolve_Analyzer_DagPropagation_ZeroGcBytes()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            var elements = new List<PlanElementEmit>(2048);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(2048);
            var dagEmits = new List<StructuredPlanEmit>(2048);
            var dagEdges = new List<DagEdgePair>(4096);

            var nodesBuf = new BlueprintNodeSpec[2048];
            var evalsBuf = new BlueprintNodeEvaluation[2048];
            var dag = new BlueprintDependencyDag(initialNodeCapacity: 2048, initialEdgeCapacity: 4096);

            graph.StampStarterPreset(StarterPresetKind.LManor2Story, Vector2.Zero, 0f, in flat);

            Vector3 aimOrigin = new Vector3(0f, 1.70f, -6.0f);
            Vector3 aimDir = Vector3.UnitZ;
            Vector3 hitPoint = new Vector3(0f, 0f, -3.2f);

            // Isinma (warmup): tum ThreadStatic ve on-tahsisli tamponlari + Tiered JIT'i kararli boyuta getir
            for (int w = 0; w < 12; w++)
            {
                RunSingleFullPipelineCycle(
                    graph, in flat, roofSolver, roofResult, emitter,
                    elements, zones, openings, macroVolumes, dagEmits, dagEdges,
                    ref nodesBuf, ref evalsBuf, dag, aimOrigin, aimDir, hitPoint);
            }

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int cycle = 0; cycle < 100; cycle++)
            {
                RunSingleFullPipelineCycle(
                    graph, in flat, roofSolver, roofResult, emitter,
                    elements, zones, openings, macroVolumes, dagEmits, dagEdges,
                    ref nodesBuf, ref evalsBuf, dag, aimOrigin, aimDir, hitPoint);
            }

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long allocatedBytes = allocAfter - allocBefore;

            Assert.That(allocatedBytes, Is.EqualTo(0),
                $"100 full steady-state pipeline cycles allocated {allocatedBytes} bytes (expected strictly 0 B).");
        }

        [Test]
        public void ModularGrid_RoofStyle_TrySetRoofStyle_UndoRedo_ZeroGc()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);

            // 1) Hazir baslangic sablonu duz zeminde onaylanabilir ve varsayilan Besik (Gable) cati ile gelir
            graph.StampStarterPreset(StarterPresetKind.LManor2Story, Vector2.Zero, 0f, in flat);
            Assert.That(graph.RoofStyle, Is.EqualTo(RoofStylePreset.Gable));
            Assert.That(graph.Validation.InvalidTerrainCellCount, Is.EqualTo(0));
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);

            // Ayni stili tekrar secmek yeni undo adimi eklemez
            Assert.That(graph.TrySetRoofStyle(RoofStylePreset.Gable), Is.False);

            // Gable -> Hip -> Shed gecisleri 32 adimli undo halkasina kaydedilir
            Assert.That(graph.TrySetRoofStyle(RoofStylePreset.Hip), Is.True);
            Assert.That(graph.RoofStyle, Is.EqualTo(RoofStylePreset.Hip));
            Assert.That(graph.TrySetRoofStyle(RoofStylePreset.Shed), Is.True);
            Assert.That(graph.RoofStyle, Is.EqualTo(RoofStylePreset.Shed));

            // JIT isinmasi
            Assert.That(graph.TryUndo(), Is.True);
            Assert.That(graph.TryRedo(), Is.True);

            // Kararli durum: 2x Undo (Shed -> Hip -> Gable) + 2x Redo (Gable -> Hip -> Shed) => 0 B GC!
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            bool u1 = graph.TryUndo();
            RoofStylePreset rAfterU1 = graph.RoofStyle;
            bool u2 = graph.TryUndo();
            RoofStylePreset rAfterU2 = graph.RoofStyle;
            bool rd1 = graph.TryRedo();
            RoofStylePreset rAfterRd1 = graph.RoofStyle;
            bool rd2 = graph.TryRedo();
            RoofStylePreset rAfterRd2 = graph.RoofStyle;
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(u1 && u2 && rd1 && rd2, Is.True);
            Assert.That(rAfterU1, Is.EqualTo(RoofStylePreset.Hip), "Undo 1 must restore Hip roof.");
            Assert.That(rAfterU2, Is.EqualTo(RoofStylePreset.Gable), "Undo 2 must restore Gable roof.");
            Assert.That(rAfterRd1, Is.EqualTo(RoofStylePreset.Hip), "Redo 1 must restore Hip roof.");
            Assert.That(rAfterRd2, Is.EqualTo(RoofStylePreset.Shed), "Redo 2 must restore Shed roof.");
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0),
                $"RoofStyle Undo/Redo allocated {allocAfter - allocBefore} bytes (expected 0 B).");

            // 2) S-10: Hazir sablon su/gecersiz zemine degiyorsa InvalidTerrainCellCount > 0 ve IsValidForConfirm == false
            var waterRim = new WaterBoundaryTerrainProbeSource(1.5f);
            graph.StampStarterPreset(StarterPresetKind.LManor2Story, Vector2.Zero, 0f, in waterRim);
            Assert.That(graph.Validation.InvalidTerrainCellCount, Is.GreaterThan(0));
            Assert.That(graph.Validation.IsValidForConfirm, Is.False);
        }

        [Test]
        public void StructuralAnalyzer_GableToHipGrowth_ZeroMidSessionReallocGc()
        {
            var graph = new ModularBuildingPlanGraph();
            var flat = new FlatTerrainProbeSource(0f);
            var roofSolver = new ModularRoofFramingSolver();
            var roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            var elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            // Gable dugumlerini hazirla (~665 parca)
            graph.StampStarterPreset(StarterPresetKind.LManor2Story, Vector2.Zero, 0f, in flat);
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);
            var gableNodes = new BlueprintNodeSpec[1024];
            var evals = new BlueprintNodeEvaluation[1024];
            int gableCount = FillBlueprintNodes(elements, ref gableNodes, ref evals);

            // Hip dugumlerini hazirla (~675 parca > gableCount)
            Assert.That(graph.TrySetRoofStyle(RoofStylePreset.Hip), Is.True);
            emitter.EmitModular(graph, roofSolver, roofResult, elements, zones, openings, macroVolumes, dagEmits, dagEdges);
            var hipNodes = new BlueprintNodeSpec[1024];
            int hipCount = FillBlueprintNodes(elements, ref hipNodes, ref evals);

            Assert.That(gableCount, Is.GreaterThan(512));
            Assert.That(hipCount, Is.GreaterThan(gableCount), "Hip roof should emit more nodes than Gable.");

            // Ana is parcaciginda JIT isinmasi
            _ = TimberBlueprintStructuralAnalyzer.AnalyzePlan(gableNodes.AsSpan(0, gableCount), evals.AsSpan(0, gableCount));
            _ = TimberBlueprintStructuralAnalyzer.AnalyzePlan(hipNodes.AsSpan(0, hipCount), evals.AsSpan(0, hipCount));

            // Taze is parcacigi uzerinde bos [ThreadStatic] tamponlarla: once Gable kur, sonra Hip buyumesi 0 B olmali!
            long hipGrowthAllocBytes = -1;
            BlueprintPlanSummary hipSummary = default;
            Exception? threadEx = null;
            var worker = new System.Threading.Thread(() =>
            {
                try
                {
                    var localEvals = new BlueprintNodeEvaluation[1024];
                    _ = TimberBlueprintStructuralAnalyzer.AnalyzePlan(gableNodes.AsSpan(0, gableCount), localEvals.AsSpan(0, gableCount));

                    long b0 = GC.GetAllocatedBytesForCurrentThread();
                    hipSummary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(hipNodes.AsSpan(0, hipCount), localEvals.AsSpan(0, hipCount));
                    long b1 = GC.GetAllocatedBytesForCurrentThread();
                    hipGrowthAllocBytes = b1 - b0;
                }
                catch (Exception ex)
                {
                    threadEx = ex;
                }
            });
            worker.Start();
            worker.Join();

            Assert.That(threadEx, Is.Null);
            Assert.That(hipSummary.WillStand, Is.True);
            Assert.That(hipSummary.CollapseCount, Is.EqualTo(0));
            Assert.That(hipGrowthAllocBytes, Is.EqualTo(0),
                $"Growing structural analysis from {gableCount} (Gable) to {hipCount} (Hip) allocated {hipGrowthAllocBytes} bytes (expected 0 B).");
        }

        // =========================================================================
        // PRIVATE TEST HELPERS (0-GC / DETERMINISTIC)
        // =========================================================================

        private static void RunSingleFullPipelineCycle(
            ModularBuildingPlanGraph graph,
            in FlatTerrainProbeSource flat,
            ModularRoofFramingSolver roofSolver,
            ModularRoofFramingResult roofResult,
            PostAndFillLogCabinEmitter emitter,
            List<PlanElementEmit> elements,
            List<PlanCoverageZoneSpec> zones,
            List<PlanOpeningEmit> openings,
            List<PlannerMacroVolume> macroVolumes,
            List<StructuredPlanEmit> dagEmits,
            List<DagEdgePair> dagEdges,
            ref BlueprintNodeSpec[] nodesBuf,
            ref BlueprintNodeEvaluation[] evalsBuf,
            BlueprintDependencyDag dag,
            Vector3 aimOrigin,
            Vector3 aimDir,
            Vector3 hitPoint)
        {
            graph.RebuildTopologyAndPostsSinglePass(in flat);
            emitter.EmitModular(
                graph, roofSolver, roofResult,
                elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            int count = FillBlueprintNodes(elements, ref nodesBuf, ref evalsBuf);
            BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(
                nodesBuf.AsSpan(0, count),
                evalsBuf.AsSpan(0, count));
            if (!summary.WillStand || summary.CollapseCount != 0)
            {
                Assert.Fail("Steady-state LManor2Story unexpectedly collapsed.");
            }

            dag.BuildFromStructuredEmit(
                CollectionsMarshal.AsSpan(dagEmits),
                CollectionsMarshal.AsSpan(dagEdges));

            int pitId = dag.SelectBestReadyTarget(
                aimOrigin, aimDir, hitPoint, DagRequiredTool.Shovel,
                allowNonMatchingFallback: false, maxDistanceM: 32f, out bool matchDig);
            if (pitId >= 0 && matchDig)
            {
                dag.MarkBuilt(pitId);
                int postId = dag.SelectBestReadyTarget(
                    aimOrigin, aimDir, hitPoint, DagRequiredTool.TimberLog,
                    allowNonMatchingFallback: false, maxDistanceM: 32f, out _);
                if (postId >= 0)
                {
                    dag.MarkBuilt(postId);
                    dag.MarkUnbuilt(postId);
                }
                dag.MarkUnbuilt(pitId);
            }
        }

        private static void ConfigureStarterPresetForStories<TTerrain>(
            ModularBuildingPlanGraph graph,
            StarterPresetKind preset,
            int targetStories,
            RoofStylePreset roofStyle,
            in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource
        {
            graph.StampStarterPreset(preset, Vector2.Zero, 0f, in terrainSampler);

            if (targetStories < graph.StoryCount)
            {
                // Ust katlari temizleyip hedef kat sayisina indir (orn. 2 katli sablonun 1 katli varyanti)
                for (int s = graph.StoryCount - 1; s >= targetStories; s--)
                {
                    for (int cz = -12; cz <= 12; cz++)
                    {
                        for (int cx = -12; cx <= 12; cx++)
                        {
                            var cell = new CellCoord(cx, cz);
                            if (graph.IsCellOccupied(s, cell))
                            {
                                graph.TryEraseCellOrEdge(s, cell, -1, in terrainSampler);
                            }
                        }
                    }
                }
            }
            else if (targetStories > graph.StoryCount)
            {
                // Sablonun kanonik oda dikdortgenlerini (1x1 hucre parcalamasi yapmadan!) targetStories katina tasi
                for (int s = graph.StoryCount; s < targetStories; s++)
                {
                    switch (preset)
                    {
                        case StarterPresetKind.HunterCabin1Story:
                            graph.TryAddRoomRect(s, new CellCoord(-2, -1), new CellCoord(1, 1), in terrainSampler);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-1.60f, -1.60f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(1.60f, -1.60f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-1.60f, 3.20f), WallOpeningKind.SingleWindow);
                            break;
                        case StarterPresetKind.FamilyHouse2Story:
                            graph.TryAddRoomRect(s, new CellCoord(-2, -2), new CellCoord(1, 1), in terrainSampler);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-1.60f, -3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(1.60f, -3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-1.60f, 3.20f), WallOpeningKind.SingleWindow);
                            break;
                        case StarterPresetKind.LManor2Story:
                            graph.TryAddRoomRect(s, new CellCoord(-3, -2), new CellCoord(2, -1), in terrainSampler);
                            graph.TryAddRoomRect(s, new CellCoord(-3, 0), new CellCoord(-2, 1), in terrainSampler);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(0f, -3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(3.20f, -3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-3.20f, 3.20f), WallOpeningKind.SingleWindow);
                            break;
                        case StarterPresetKind.TWorkshop2Story:
                            graph.TryAddRoomRect(s, new CellCoord(-3, 0), new CellCoord(2, 1), in terrainSampler);
                            graph.TryAddRoomRect(s, new CellCoord(-1, -2), new CellCoord(0, -1), in terrainSampler);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(0f, -3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(-3.20f, 3.20f), WallOpeningKind.SingleWindow);
                            SetExteriorBayOpeningAtMidpoint(graph, s, new Vector2(3.20f, 3.20f), WallOpeningKind.SingleWindow);
                            break;
                    }
                }

                // Her ara kat gecisi icin gecerli bir 1x2 merdiven kuyusu yerlestir
                // (Cok katlida ust merdiven alt merdiven boslugunun tam ustune binmesin diye tek/cift katlarda karsi yuvayi sec)
                for (int fromS = 0; fromS < targetStories - 1; fromS++)
                {
                    bool hasStair = false;
                    for (int i = 0; i < graph.Stairwells.Count; i++)
                    {
                        if (graph.Stairwells[i].FromStory == fromS && graph.Stairwells[i].IsValid)
                        {
                            hasStair = true;
                            break;
                        }
                    }

                    if (!hasStair)
                    {
                        bool oddFlight = (fromS & 1) != 0;
                        CellCoord stairCell = preset switch
                        {
                            StarterPresetKind.HunterCabin1Story => oddFlight ? new CellCoord(-2, -1) : new CellCoord(1, -1),
                            StarterPresetKind.FamilyHouse2Story => oddFlight ? new CellCoord(-2, -1) : new CellCoord(1, -1),
                            StarterPresetKind.LManor2Story => oddFlight ? new CellCoord(-3, -2) : new CellCoord(1, -2),
                            _ => oddFlight ? new CellCoord(-3, 0) : new CellCoord(1, 0)
                        };
                        graph.TryPlaceOrRotateStairwell(fromS, stairCell, direction4: 0);
                    }
                }
            }

            graph.RoofStyle = roofStyle;
            graph.RebuildTopologyAndPostsSinglePass(in terrainSampler);
        }

        private static void StampCanonicalTopologyShape<TTerrain>(
            ModularBuildingPlanGraph graph,
            int shapeIdx,
            in TTerrain terrain) where TTerrain : struct, ITerrainProbeSource
        {
            graph.Clear();
            switch (shapeIdx)
            {
                case 0: // Rect (4x3)
                    graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 2), in terrain);
                    break;
                case 1: // L (6x2 + 2x2)
                    graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(1, 3), in terrain);
                    break;
                case 2: // T (6x2 + 2x2)
                    graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(5, 3), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(2, 0), new CellCoord(3, 1), in terrain);
                    break;
                case 3: // U (6x2 + iki yan 2x2 kol)
                    graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(1, 3), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(4, 2), new CellCoord(5, 3), in terrain);
                    break;
                default: // O (6x6 dis halka, ortada 2x2 acik avlu)
                    graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(5, 1), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(0, 4), new CellCoord(5, 5), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(0, 2), new CellCoord(1, 3), in terrain);
                    graph.TryAddRoomRect(0, new CellCoord(4, 2), new CellCoord(5, 3), in terrain);
                    break;
            }
        }

        private static BlueprintDependencyDag BuildDagFromGraph(
            ModularBuildingPlanGraph graph,
            out List<PlanElementEmit> elements,
            out ModularRoofFramingResult roofResult)
        {
            var roofSolver = new ModularRoofFramingSolver();
            roofResult = new ModularRoofFramingResult();
            var emitter = new PostAndFillLogCabinEmitter();

            elements = new List<PlanElementEmit>(1024);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            var macroVolumes = new List<PlannerMacroVolume>(1024);
            var dagEmits = new List<StructuredPlanEmit>(1024);
            var dagEdges = new List<DagEdgePair>(2048);

            emitter.EmitModular(
                graph, roofSolver, roofResult,
                elements, zones, openings, macroVolumes, dagEmits, dagEdges);

            var dag = new BlueprintDependencyDag(
                initialNodeCapacity: Math.Max(512, dagEmits.Count),
                initialEdgeCapacity: Math.Max(1024, dagEdges.Count));
            dag.BuildFromStructuredEmit(
                CollectionsMarshal.AsSpan(dagEmits),
                CollectionsMarshal.AsSpan(dagEdges));
            return dag;
        }

        private static void BuildAncestorsOnly(BlueprintDependencyDag dag, int targetNodeId)
        {
            ReadOnlySpan<int> prereqs = dag.GetPrerequisites(targetNodeId);
            for (int i = 0; i < prereqs.Length; i++)
            {
                int p = prereqs[i];
                if (dag.GetNode(p).State == DagNodeState.Built) continue;
                BuildAncestorsOnly(dag, p);
                Assert.That(dag.MarkBuilt(p), Is.True, $"Failed to build prerequisite #{p} for node #{targetNodeId}.");
            }
        }

        private static int FindGroundedPostDagId(BlueprintDependencyDag dag, Vector2 worldXZ)
        {
            ReadOnlySpan<BlueprintDagNode> nodes = dag.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].Layer != DagLayer.L1_Post) continue;
                if (dag.GetPrerequisites(i).Length == 1 &&
                    dag.GetNode(dag.GetPrerequisites(i)[0]).Layer == DagLayer.L0_FoundationPit &&
                    MathF.Abs(nodes[i].WorldPosition.X - worldXZ.X) < 0.05f &&
                    MathF.Abs(nodes[i].WorldPosition.Z - worldXZ.Y) < 0.05f)
                {
                    return i;
                }
            }
            return -1;
        }

        private static int FindBayWallCourseDagId(BlueprintDependencyDag dag, int wallBayId, int courseIndex)
        {
            ReadOnlySpan<BlueprintDagNode> nodes = dag.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].Layer == DagLayer.L2a_WallLog &&
                    nodes[i].WallBayId == wallBayId &&
                    nodes[i].CourseIndex == courseIndex)
                {
                    return i;
                }
            }
            return -1;
        }

        private static int FindSampleNodeWithTwoDistinctParents(
            BlueprintDependencyDag dag,
            DagLayer layer,
            PlanElementKind kind,
            out int parentA,
            out int parentB)
        {
            ReadOnlySpan<BlueprintDagNode> nodes = dag.Nodes;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i].Layer != layer || nodes[i].ElementKind != kind) continue;
                ReadOnlySpan<int> pre = dag.GetPrerequisites(i);
                if (pre.Length == 2 && pre[0] != pre[1])
                {
                    parentA = pre[0];
                    parentB = pre[1];
                    return i;
                }
            }
            parentA = -1;
            parentB = -1;
            return -1;
        }

        private static ModularWallBay FindSingleBayAtSegment(
            ModularBuildingPlanGraph graph,
            int story,
            Vector2 segA,
            Vector2 segB)
        {
            Vector2 targetMid = 0.5f * (segA + segB);
            int matches = 0;
            ModularWallBay found = default;

            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.StoryIndex != story) continue;
                Vector2 mid = 0.5f * (b.LocalA + b.LocalB);
                if (Vector2.Distance(mid, targetMid) < 0.05f)
                {
                    found = b;
                    matches++;
                }
            }

            Assert.That(matches, Is.EqualTo(1),
                $"Expected strictly 1 wall bay at midpoint ({targetMid.X:F2}, {targetMid.Y:F2}) on story {story}, found {matches}.");
            return found;
        }

        private static void AssertZeroDuplicateWallBays(ModularBuildingPlanGraph graph)
        {
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay a = graph.WallBays[i];
                Vector2 midA = 0.5f * (a.LocalA + a.LocalB);
                for (int j = i + 1; j < graph.WallBays.Count; j++)
                {
                    ModularWallBay b = graph.WallBays[j];
                    if (a.StoryIndex != b.StoryIndex) continue;
                    Vector2 midB = 0.5f * (b.LocalA + b.LocalB);
                    Assert.That(Vector2.Distance(midA, midB), Is.GreaterThan(0.05f),
                        $"Overlapping duplicate WallBays (#{a.BayId} and #{b.BayId}) at ({midA.X:F2}, {midA.Y:F2})!");
                }
            }
        }

        private static int CountPostsWithRole(ModularBuildingPlanGraph graph, PostRoleFlags role)
        {
            int count = 0;
            for (int i = 0; i < graph.Posts.Count; i++)
            {
                if ((graph.Posts[i].Roles & role) != 0) count++;
            }
            return count;
        }

        private static int FindFirstStorySouthBayId(ModularBuildingPlanGraph graph, int story)
        {
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.StoryIndex == story &&
                    b.EdgeKind == ModularEdgeKind.Exterior &&
                    MathF.Abs(b.LocalA.Y) < 1e-3f &&
                    MathF.Abs(b.LocalB.Y) < 1e-3f)
                {
                    return b.BayId;
                }
            }
            return -1;
        }

        private static void SetExteriorBayOpeningAtMidpoint(
            ModularBuildingPlanGraph graph,
            int story,
            Vector2 targetLocalMid,
            WallOpeningKind opening)
        {
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.StoryIndex != story || b.EdgeKind != ModularEdgeKind.Exterior) continue;
                Vector2 mid = 0.5f * (b.LocalA + b.LocalB);
                if (Vector2.Distance(mid, targetLocalMid) < 0.10f)
                {
                    graph.TrySetWallOpening(b.BayId, opening);
                    return;
                }
            }
        }

        private static int FindExteriorBayWithOutwardNormal(ModularBuildingPlanGraph graph, int story, bool wantEast)
        {
            float targetX = wantEast ? graph.LocalBoundsMaxXZ.X : graph.LocalBoundsMinXZ.X;
            for (int i = 0; i < graph.WallBays.Count; i++)
            {
                ModularWallBay b = graph.WallBays[i];
                if (b.StoryIndex == story &&
                    b.EdgeKind == ModularEdgeKind.Exterior &&
                    MathF.Abs(b.LocalA.X - targetX) < 1e-3f &&
                    MathF.Abs(b.LocalB.X - targetX) < 1e-3f)
                {
                    return b.BayId;
                }
            }
            return -1;
        }

        private readonly struct GraphDigest : IEquatable<GraphDigest>
        {
            public readonly int StoryCount;
            public readonly int OccupiedCount;
            public readonly int PostCount;
            public readonly int WallBayCount;
            public readonly int Hash;

            public GraphDigest(int storyCount, int occupiedCount, int postCount, int wallBayCount, int hash)
            {
                StoryCount = storyCount;
                OccupiedCount = occupiedCount;
                PostCount = postCount;
                WallBayCount = wallBayCount;
                Hash = hash;
            }

            public bool Equals(GraphDigest other) =>
                StoryCount == other.StoryCount &&
                OccupiedCount == other.OccupiedCount &&
                PostCount == other.PostCount &&
                WallBayCount == other.WallBayCount &&
                Hash == other.Hash;

            public override bool Equals(object? obj) => obj is GraphDigest d && Equals(d);
            public override int GetHashCode() => Hash;
            public override string ToString() =>
                $"Stories={StoryCount}, Cells={OccupiedCount}, Posts={PostCount}, Bays={WallBayCount}, Hash=0x{Hash:X8}";
        }

        private static GraphDigest CaptureGraphDigest(ModularBuildingPlanGraph graph)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + graph.StoryCount;
                h = h * 31 + (int)graph.RoofStyle;

                int occTotal = 0;
                for (int s = 0; s < graph.StoryCount; s++)
                {
                    for (int cz = -12; cz <= 12; cz++)
                    {
                        for (int cx = -12; cx <= 12; cx++)
                        {
                            var c = new CellCoord(cx, cz);
                            GridCellFlags f = graph.GetCellFlags(s, c);
                            if ((f & GridCellFlags.OccupiedRoom) != 0)
                            {
                                occTotal++;
                                h = h * 31 + ((s << 16) ^ (cx << 8) ^ (cz & 0xFF));
                                h = h * 31 + (int)graph.GetCellChamfer(s, c);
                            }
                        }
                    }
                }

                for (int i = 0; i < graph.WallBays.Count; i++)
                {
                    ModularWallBay b = graph.WallBays[i];
                    h = h * 31 + b.StoryIndex;
                    h = h * 31 + (int)b.EdgeKind;
                    h = h * 31 + (int)b.Opening;
                    h = h * 31 + (int)MathF.Round(b.SpanM * 100f);
                }

                return new GraphDigest(graph.StoryCount, occTotal, graph.Posts.Count, graph.WallBays.Count, h);
            }
        }
    }
}
