#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz U2 &amp; Faz U3 (DOK1 IP-2 / IP-5, DOK3 §2, DOK4 §3–§4 &amp; §8.4) Sozlesme Testleri:
    /// - T-U07..T-U12: 2B daire-kerf paketleme (12/5/3 mm), L_kesim &lt;= L_kutuk, diyagonal siniri, SplitFirewood reddi,
    ///   &gt;=10x10 cm Flitch &amp; &gt;=0.50 m fiziksel kisa tahta kurallari, I=bh^3/12 &amp; Euler-Tetmajer burkulma, TimberPlankAndCabinSystems delegasyonu.
    /// - T-U25..T-U30: Envanter CarryTier/PocketMaxStack=0 temizligi, PhysicalCarryState iki-el kilidi &amp; [G] birakma,
    ///   BrickHod tek-el merdiven istisnasi, bos/dolu kova gecisi, 3 alt-girdili karisik kalas &amp; 950 kg kutuk yuvarlama,
    ///   [F4] CreativeExitDropList tahliyesi, Save/Load v5 binary round-trip ve 0 B GC kararli-durum dogrulamasi.
    /// </summary>
    [TestFixture]
    public sealed class PhysicalCarryAndCrossSectionTests
    {
        private readonly List<string> _capturedLogs = new(64);

        [SetUp]
        public void SetUp()
        {
            _capturedLogs.Clear();
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            RevisionDiagnosticLogger.TestSink = msg => _capturedLogs.Add(msg);
        }

        [TearDown]
        public void TearDown()
        {
            RevisionDiagnosticLogger.TestSink = null;
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            _capturedLogs.Clear();
        }

        // =========================================================================
        // T-U07: Kerf 12/5/3 mm 2B Dairesel Paketleme Kesin Sayisal Matrisi
        // =========================================================================
        [Test]
        public void T_U07_KerfCirclePacking_MatchesExactVerifiedCounts_AndEmitsValidDisjointCenters()
        {
            (string Label, float DMin, float LogLen, float W, float T, int ExpRive, int ExpSaw, int ExpMill)[] cases =
            {
                // Birch O20 cm x 3.0 m (D_inner = 18.0 cm)
                ("Birch_O20_12x3",  0.20f, 3.0f, 0.12f, 0.03f,  3,  3,  4),
                ("Birch_O20_20x20", 0.20f, 3.0f, 0.20f, 0.20f,  0,  0,  0),

                // Pine O36 cm x 4.0 m (D_inner = 32.4 cm)
                ("Pine_O36_15x3",   0.36f, 4.0f, 0.15f, 0.03f,  8, 10, 10),
                ("Pine_O36_10x10",  0.36f, 4.0f, 0.10f, 0.10f,  4,  4,  5),
                ("Pine_O36_20x20",  0.36f, 4.0f, 0.20f, 0.20f,  1,  1,  1),

                // Oak O64 cm x 6.0 m (D_inner = 57.6 cm)
                ("Oak_O64_15x3",    0.64f, 6.0f, 0.15f, 0.03f, 31, 40, 40),
                ("Oak_O64_20x5",    0.64f, 6.0f, 0.20f, 0.05f, 14, 16, 16),
                ("Oak_O64_20x20",   0.64f, 6.0f, 0.20f, 0.20f,  2,  4,  4)
            };

            Span<Vector2> centers = stackalloc Vector2[64];

            foreach (var c in cases)
            {
                int cRive = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                    c.DMin, c.LogLen, c.W, c.T, c.LogLen, TimberCrossSectionPlanner.KerfRiveM,
                    centers, out int offRive, out _);
                Assert.That(cRive, Is.EqualTo(c.ExpRive), $"{c.Label} Rive (12mm) count mismatch.");
                if (cRive > 0)
                {
                    Assert.That(offRive, Is.GreaterThanOrEqualTo(1));
                    AssertCentersInsideCircleAndDisjoint(centers.Slice(0, cRive), c.DMin, c.W, c.T, TimberCrossSectionPlanner.KerfRiveM, c.Label);
                }

                int cSaw = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                    c.DMin, c.LogLen, c.W, c.T, c.LogLen, TimberCrossSectionPlanner.KerfFrameSawM,
                    centers, out int offSaw, out _);
                Assert.That(cSaw, Is.EqualTo(c.ExpSaw), $"{c.Label} FrameSaw (5mm) count mismatch.");
                if (cSaw > 0)
                {
                    Assert.That(offSaw, Is.GreaterThanOrEqualTo(1));
                    AssertCentersInsideCircleAndDisjoint(centers.Slice(0, cSaw), c.DMin, c.W, c.T, TimberCrossSectionPlanner.KerfFrameSawM, c.Label);
                }

                int cMill = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                    c.DMin, c.LogLen, c.W, c.T, c.LogLen, TimberCrossSectionPlanner.KerfSawmillM,
                    centers, out int offMill, out _);
                Assert.That(cMill, Is.EqualTo(c.ExpMill), $"{c.Label} Sawmill (3mm) count mismatch.");
                if (cMill > 0)
                {
                    Assert.That(offMill, Is.GreaterThanOrEqualTo(1));
                    AssertCentersInsideCircleAndDisjoint(centers.Slice(0, cMill), c.DMin, c.W, c.T, TimberCrossSectionPlanner.KerfSawmillM, c.Label);
                }
            }

            // Boydan bolme carpani M = floor(L_kutuk / L_kesim): O36x4m -> 2.0m = 20 adet; O64x6m -> 3.0m = 80 adet
            int pineHalfCut = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                0.36f, 4.0f, 0.15f, 0.03f, 2.0f, TimberCrossSectionPlanner.KerfFrameSawM,
                centers, out _, out _);
            Assert.That(pineHalfCut, Is.EqualTo(20));

            int oakHalfCut = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                0.64f, 6.0f, 0.15f, 0.03f, 3.0f, TimberCrossSectionPlanner.KerfFrameSawM,
                centers, out _, out _);
            Assert.That(oakHalfCut, Is.EqualTo(80));
        }

        // =========================================================================
        // T-U08: L_kesim <= L_kutuk, Kosegen Siniri, 6 Sablon, Hewing ve Konik Kutuk
        // =========================================================================
        [Test]
        public void T_U08_CutLengthDiagonalPresetsHewingAndBenchLimits_EnforcedStrictly()
        {
            // 2.0 m kutukten 3.0 m tahta cikmaz!
            int overLenCount = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                0.40f, 2.0f, 0.15f, 0.03f, 3.0f, TimberCrossSectionPlanner.KerfFrameSawM,
                Span<Vector2>.Empty, out _, out _);
            Assert.That(overLenCount, Is.EqualTo(0));

            Assert.That(TimberCrossSectionPlanner.TryCreateFreeSpec(
                TimberWoodSpecies.Pine, 0.15f, 0.03f, cutLengthM: 3.0f, sourceLogLengthM: 2.0f,
                moisture01: 0.2f, TimberMillingTier.FrameSaw, out _, out string lenReason), Is.False);
            Assert.That(lenReason, Is.Not.Empty);

            // Serbest kesit sinir disi kontrolleri (w: 2..60 cm, t: 1.5..60 cm, L >= 0.50 m)
            Assert.That(TimberCrossSectionPlanner.TryCreateFreeSpec(
                TimberWoodSpecies.Pine, 0.005f, 0.03f, 2.0f, 3.0f, 0.2f, TimberMillingTier.FrameSaw, out _, out _), Is.False);
            Assert.That(TimberCrossSectionPlanner.TryCreateFreeSpec(
                TimberWoodSpecies.Pine, 0.15f, 0.005f, 2.0f, 3.0f, 0.2f, TimberMillingTier.FrameSaw, out _, out _), Is.False);
            Assert.That(TimberCrossSectionPlanner.TryCreateFreeSpec(
                TimberWoodSpecies.Pine, 0.15f, 0.03f, 0.35f, 3.0f, 0.2f, TimberMillingTier.FrameSaw, out _, out _), Is.False);
            Assert.That(TimberCrossSectionPlanner.TryCreateFreeSpec(
                TimberWoodSpecies.Pine, 0.18f, 0.04f, 2.5f, 3.0f, 0.2f, TimberMillingTier.FrameSaw, out TimberBoardSpec validFree, out _), Is.True);
            Assert.That(validFree.WidthM, Is.EqualTo(0.18f).Within(1e-5f));

            // 6 hazir sablon ([1]..[6]) dogrulamasi
            Assert.That(TimberCrossSectionPlanner.PresetCount, Is.EqualTo(6));
            (TimberSectionPreset Preset, float ExpW, float ExpT)[] presets =
            {
                (TimberSectionPreset.Board3x10Cm,  0.10f, 0.03f),
                (TimberSectionPreset.Board3x15Cm,  0.15f, 0.03f),
                (TimberSectionPreset.Plank5x20Cm,  0.20f, 0.05f),
                (TimberSectionPreset.Post10x10Cm,  0.10f, 0.10f),
                (TimberSectionPreset.Beam15x15Cm,  0.15f, 0.15f),
                (TimberSectionPreset.Column20x20Cm,0.20f, 0.20f)
            };
            foreach (var p in presets)
            {
                TimberBoardSpec ps = TimberCrossSectionPlanner.CreatePresetSpec(p.Preset, TimberWoodSpecies.Oak, 4.0f);
                Assert.That(ps.WidthM, Is.EqualTo(p.ExpW).Within(1e-5f));
                Assert.That(ps.ThicknessM, Is.EqualTo(p.ExpT).Within(1e-5f));
            }

            // Tier 1 Hewing (Kare Yontma): O64 Mese'den bile merkezden yalnizca 1 masif kiris cikar (4 degil!)
            TimberBoardSpec hewSpec = TimberCrossSectionPlanner.CreatePresetSpec(
                TimberSectionPreset.Column20x20Cm, TimberWoodSpecies.Oak, 6.0f, 0.25f, TimberMillingTier.Hew);
            Span<Vector2> hewCenter = stackalloc Vector2[4];
            TimberMillingPlanResult hewPlan = TimberCrossSectionPlanner.PlanMilling(in hewSpec, 0.64f, 6.0f, hewCenter, emitLog: true);
            Assert.That(hewPlan.TotalBoards, Is.EqualTo(1));
            Assert.That(hewCenter[0], Is.EqualTo(Vector2.Zero));
            Assert.That(hewPlan.SawdustUnits, Is.EqualTo(0));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[U3-MILL]"));

            // Konik kutuk en dar uc capi & > 6.5m manuel sehpa reddi (U2-1 & U2-10)
            Assert.That(TimberCrossSectionPlanner.ResolveEffectiveMinDiameter(0.42f, 0.34f), Is.EqualTo(0.34f).Within(1e-5f));
            Assert.That(TimberCrossSectionPlanner.ValidateLogLengthForBench(8.0f, hasSawmillExtensionCarriage: false, out string benchErr), Is.False);
            Assert.That(benchErr, Does.Contain("6.5"));
            Assert.That(TimberCrossSectionPlanner.ValidateLogLengthForBench(8.0f, hasSawmillExtensionCarriage: true, out _), Is.True);
        }

        // =========================================================================
        // T-U09: SplitFirewood ve Kutuk-Disi Girdilerin Bicki/Hizardan Reddi ([U3-MILL])
        // =========================================================================
        [Test]
        public void T_U09_SplitFirewoodAndNonLogInputs_RejectedAsBoardMillingSource_WithU3MillLog()
        {
            _capturedLogs.Clear();
            bool firewoodAllowed = TimberCrossSectionPlanner.ValidateMillingSourceItem(
                CanonicalInventoryItemIds.SplitFirewood, out string firewoodReason, emitLog: true);
            Assert.That(firewoodAllowed, Is.False);
            Assert.That(firewoodReason, Does.Contain("SplitFirewood"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[U3-MILL]"));
            Assert.That(_capturedLogs[0], Does.Contain("DECISION=REJECT"));

            Assert.That(TimberCrossSectionPlanner.ValidateMillingSourceItem(
                CanonicalInventoryItemIds.Stick, out _, emitLog: false), Is.False);
            Assert.That(TimberCrossSectionPlanner.ValidateMillingSourceItem(
                CanonicalInventoryItemIds.FiredBrick, out _, emitLog: false), Is.False);

            Assert.That(TimberCrossSectionPlanner.ValidateMillingSourceItem(
                CanonicalInventoryItemIds.LogDebarked, out string okReason, emitLog: true), Is.True);
            Assert.That(okReason, Is.Empty);
        }

        // =========================================================================
        // T-U10: >= 10x10 cm Flitch Kurtarma ve >= 0.50 m Kisa Tahta vs Yakacak Fire
        // =========================================================================
        [Test]
        public void T_U10_ReusableFlitchRecovery_AndTrimRemainderShortBoardVsFirewood()
        {
            // O64 cm Mese'den tek 15x15 cm kiris yontuldugunda ust/alt/yan kalin kapaklar >= 10x10 cm Flitch olarak kurtarilir
            TimberBoardSpec singleBeam = TimberCrossSectionPlanner.CreatePresetSpec(
                TimberSectionPreset.Beam15x15Cm, TimberWoodSpecies.Oak, 6.0f, 0.25f, TimberMillingTier.Hew);
            TimberMillingPlanResult beamPlan = TimberCrossSectionPlanner.PlanMilling(in singleBeam, 0.64f, 6.0f, Span<Vector2>.Empty);
            Assert.That(beamPlan.TotalBoards, Is.EqualTo(1));
            Assert.That(beamPlan.ReusableFlitchCount, Is.GreaterThanOrEqualTo(2));

            // O64 cm Mese'den Rive ile 2 adet 20x20 cm cikarildiginda ust ve alt 17.6 cm'lik kapaklar 2 adet Flitch verir
            TimberCrossSectionPlanner.PackBoardsInLogCircle(
                0.64f, 6.0f, 0.20f, 0.20f, 6.0f, TimberCrossSectionPlanner.KerfRiveM,
                Span<Vector2>.Empty, out int riveOffcut, out int riveFlitches);
            Assert.That(riveFlitches, Is.EqualTo(2));
            Assert.That(riveOffcut, Is.GreaterThanOrEqualTo(1));

            // O64 cm Mese tamamen 40 adet 15x3 cm tahtayla dolduruldugunda >=10x10 cm bos kapak kalmaz (Flitch = 0)
            TimberCrossSectionPlanner.PackBoardsInLogCircle(
                0.64f, 6.0f, 0.15f, 0.03f, 6.0f, TimberCrossSectionPlanner.KerfFrameSawM,
                Span<Vector2>.Empty, out int fullPackOffcut, out int fullPackFlitches);
            Assert.That(fullPackFlitches, Is.EqualTo(0));
            Assert.That(fullPackOffcut, Is.GreaterThanOrEqualTo(1));

            // DOK1 U2-5: 4.0 m tahtayi 2.3 m acikliga caktiginda kalan 1.7 m (>= 0.50 m) fiziksel kisa tahta olur
            var board4m = new TimberBoardSpec(TimberWoodSpecies.Oak, 0.15f, 0.03f, 4.00f, moisture01: 0.16f, (byte)TimberMillingTier.FrameSaw);
            bool hasShortBoard = TimberCrossSectionPlanner.EvaluateBoardTrimRemainder(
                in board4m, usedSpanLengthM: 2.30f, out TimberBoardSpec remBoard, out int remFirewood);
            Assert.That(hasShortBoard, Is.True);
            Assert.That(remFirewood, Is.EqualTo(0));
            Assert.That(remBoard.Species, Is.EqualTo(TimberWoodSpecies.Oak));
            Assert.That(remBoard.WidthM, Is.EqualTo(0.15f).Within(1e-5f));
            Assert.That(remBoard.ThicknessM, Is.EqualTo(0.03f).Within(1e-5f));
            Assert.That(remBoard.LengthM, Is.EqualTo(1.70f).Within(1e-4f));
            Assert.That(remBoard.Moisture01, Is.EqualTo(0.16f).Within(1e-5f));

            // < 0.50 m fire (2.60 m - 2.30 m = 0.30 m) fiziksel tahta olmaz; SplitFirewood olur
            var board2m6 = new TimberBoardSpec(TimberWoodSpecies.Oak, 0.20f, 0.05f, 2.60f, moisture01: 0.16f, (byte)TimberMillingTier.FrameSaw);
            bool hasTinyBoard = TimberCrossSectionPlanner.EvaluateBoardTrimRemainder(
                in board2m6, usedSpanLengthM: 2.30f, out _, out int tinyFirewood);
            Assert.That(hasTinyBoard, Is.False);
            Assert.That(tinyFirewood, Is.GreaterThanOrEqualTo(1));
        }

        // =========================================================================
        // T-U11: Kesit Mukavemeti (I = b*h^3/12 -> 16x, W = b*h^2/6 -> 4x) & Burkulma
        // =========================================================================
        [Test]
        public void T_U11_SectionMechanics_5x20Orientation16xStiffness4xStrength_AndEulerTetmajerBuckling()
        {
            // 5x20 cm kalas: Yatik (b=0.20, h=0.05) vs Dik kiris (b=0.05, h=0.20)
            TimberSectionProperties flatProps = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Pine, widthB: 0.20f, heightH: 0.05f, effectiveColumnLengthM: 3.0f, moisture01: 0.12f);
            TimberSectionProperties edgeProps = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Pine, widthB: 0.05f, heightH: 0.20f, effectiveColumnLengthM: 3.0f, moisture01: 0.12f);

            Assert.That(flatProps.SectionModulusW, Is.EqualTo(83.3333e-6f).Within(1e-7f));
            Assert.That(edgeProps.SectionModulusW, Is.EqualTo(333.3333e-6f).Within(1e-7f));
            Assert.That(edgeProps.BendingInertiaI / flatProps.BendingInertiaI, Is.EqualTo(16.0f).Within(1e-3f));
            Assert.That(edgeProps.SectionModulusW / flatProps.SectionModulusW, Is.EqualTo(4.0f).Within(1e-3f));
            Assert.That(edgeProps.YieldBendingMomentNm / flatProps.YieldBendingMomentNm, Is.EqualTo(4.0f).Within(1e-3f));

            // Euler-Tetmajer sutun burkulmasi: 3x10 cm x 4.0 m narin cita vs 20x20 cm x 4.0 m masif sutun
            TimberSectionProperties slenderSlat = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Pine, widthB: 0.10f, heightH: 0.03f, effectiveColumnLengthM: 4.0f, moisture01: 0.12f);
            TimberSectionProperties heavyColumn = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Pine, widthB: 0.20f, heightH: 0.20f, effectiveColumnLengthM: 4.0f, moisture01: 0.12f);

            Assert.That(slenderSlat.SlendernessLambda, Is.GreaterThan(450.0f));
            Assert.That(heavyColumn.SlendernessLambda, Is.LessThan(75.0f));
            Assert.That(heavyColumn.EulerTetmajerCriticalLoadN, Is.GreaterThan(slenderSlat.EulerTetmajerCriticalLoadN * 300.0f));

            // Nem etkisi (DOK3 §1: kuru ahsap yas ahsaptan %18-22 daha mukavemetli ve daha hafif)
            TimberSectionProperties greenOak = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Oak, 0.15f, 0.15f, 3.0f, moisture01: 1.0f);
            TimberSectionProperties dryOak = TimberCrossSectionPlanner.ComputeSectionProperties(
                TimberWoodSpecies.Oak, 0.15f, 0.15f, 3.0f, moisture01: 0.0f);
            Assert.That(dryOak.YieldBendingMomentNm / greenOak.YieldBendingMomentNm, Is.EqualTo(1.0f / 0.82f).Within(1e-3f));
            Assert.That(TimberCrossSectionPlanner.ComputeBoardMassKg(TimberWoodSpecies.Oak, 0.15f, 0.15f, 3.0f, 0.0f),
                Is.LessThan(TimberCrossSectionPlanner.ComputeBoardMassKg(TimberWoodSpecies.Oak, 0.15f, 0.15f, 3.0f, 1.0f)));
        }

        // =========================================================================
        // T-U12: TimberPlankAndCabinSystems Delegasyonu, Hizar Duraklama & CutProgress
        // =========================================================================
        [Test]
        public void T_U12_TimberPlankAndCabinSystems_DelegatesToPlanner_AndPreservesContinuousProgress()
        {
            var pineSawmillSpec = new TimberBoardSpec(
                TimberWoodSpecies.Pine, 0.15f, 0.03f, 4.0f, 0.25f, (byte)TimberMillingTier.Sawmill);

            // Hizar torku yetersizken (omega < 0.45 rad/s) uretmez ve ilerlemeyi korur (U2-9)
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(
                in pineSawmillSpec, 0.36f, 4.0f, currentStep: 0, windmillOmegaRadSec: 0.20f,
                out _, out int stalledBoards, out _, out _, out _, out bool stalledDone);
            Assert.That(stalledDone, Is.False);
            Assert.That(stalledBoards, Is.EqualTo(0));

            // Tork yeterliyken (>= 0.45 rad/s) 2B kerf paketlemeyle tam 10 tahta uretir + [U3-MILL] loglar
            _capturedLogs.Clear();
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(
                in pineSawmillSpec, 0.36f, 4.0f, currentStep: 0, windmillOmegaRadSec: 0.90f,
                out _, out int millBoards, out int millOffcut, out _, out int millSawdust, out bool millDone, emitLog: true);
            Assert.That(millDone, Is.True);
            Assert.That(millBoards, Is.EqualTo(10));
            Assert.That(millOffcut, Is.GreaterThanOrEqualTo(1));
            Assert.That(millSawdust, Is.GreaterThanOrEqualTo(1));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[U3-MILL]"));

            // Surekli kesim: %45'te birakinca SawCutProgress01 korunur; cikis paleti doluyken OutputBlocked ile duraklar (U2-2 & U2-6)
            var oakFrameSawSpec = new TimberBoardSpec(
                TimberWoodSpecies.Oak, 0.15f, 0.03f, 4.0f, 0.25f, (byte)TimberMillingTier.FrameSaw);
            float progress = 0.45f;
            bool blockedDone = TimberPlankAndCabinSystems.StepContinuousPlankMilling(
                in oakFrameSawSpec, 0.36f, 4.0f, dt: 2.0f, windmillOmegaRadSec: 0f,
                isOutputPalletFull: true, isToolIntact: true, ref progress, out _, out bool outputBlocked);
            Assert.That(blockedDone, Is.False);
            Assert.That(outputBlocked, Is.True);
            Assert.That(progress, Is.EqualTo(0.45f).Within(1e-5f));

            bool finished = TimberPlankAndCabinSystems.StepContinuousPlankMilling(
                in oakFrameSawSpec, 0.36f, 4.0f, dt: 60.0f, windmillOmegaRadSec: 0f,
                isOutputPalletFull: false, isToolIntact: true, ref progress, out TimberMillingPlanResult donePlan, out outputBlocked);
            Assert.That(finished, Is.True);
            Assert.That(outputBlocked, Is.False);
            Assert.That(progress, Is.EqualTo(0f).Within(1e-5f));
            Assert.That(donePlan.TotalBoards, Is.EqualTo(10));

            // Geriye uyumlu eski imza kontrolu (kanonik referans kesitiyle Planner uzerinden 2 / 4 / 6)
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(PlankMillingTier.PrimitiveRivingAndAdze, 1, 0f,
                out _, out int legRive, out _, out _, out bool legRiveDone);
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(PlankMillingTier.FrameHandSaw, 1, 0f,
                out _, out int legSaw, out _, out _, out bool legSawDone);
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(PlankMillingTier.WindmillMechanicalSawmill, 0, 1.0f,
                out _, out int legMill, out _, out _, out bool legMillDone);
            Assert.That(legRiveDone && legSawDone && legMillDone, Is.True);
            Assert.That(legRive, Is.EqualTo(2));
            Assert.That(legSaw, Is.EqualTo(4));
            Assert.That(legMill, Is.EqualTo(6));
        }

        // =========================================================================
        // T-U25: Envanter CarryTier Temizligi — Tugla/Tas/Kiremit/Kalas 0 Sizinti
        // =========================================================================
        [Test]
        public void T_U25_InventoryCarryTierCleanup_BlocksBricksStonesTilesAndPlanksInSurvival_KeepsCreativeBypass()
        {
            int[] movedToHandsAndArmsIds =
            {
                CanonicalInventoryItemIds.FiredBrick,      // 74
                CanonicalInventoryItemIds.AdobeBrick,      // 67
                CanonicalInventoryItemIds.RoofTile,        // 75
                CanonicalInventoryItemIds.RoughStoneChunk, // 9
                CanonicalInventoryItemIds.LimestoneChunk,  // 69
                CanonicalInventoryItemIds.TimberPlank      // 64
            };

            foreach (int id in movedToHandsAndArmsIds)
            {
                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(id, out ItemCarrySpec spec), Is.True);
                Assert.That(spec.CarryTier, Is.EqualTo(CarryTier.HandsAndArms), $"Item #{id} ({spec.CanonicalName}) must be HandsAndArms.");
                Assert.That(spec.PocketMaxStack, Is.EqualTo((ushort)0), $"Item #{id} ({spec.CanonicalName}) must have PocketMaxStack=0.");
                Assert.That(spec.AllowsPocketOrBackpack, Is.False);
            }

            int[] neverInSurvivalBagOrHotbarIds =
            {
                CanonicalInventoryItemIds.FiredBrick,
                CanonicalInventoryItemIds.AdobeBrick,
                CanonicalInventoryItemIds.RoofTile,
                CanonicalInventoryItemIds.RoughStoneChunk,
                CanonicalInventoryItemIds.LimestoneChunk,
                CanonicalInventoryItemIds.TimberPlank,
                CanonicalInventoryItemIds.AshlarBlock
            };

            foreach (int id in neverInSurvivalBagOrHotbarIds)
            {
                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(id, 0, isCreativeMode: false), Is.EqualTo(0));
                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(id, 0, isCreativeMode: true),
                    Is.EqualTo(InventoryWeightAndEncumbranceSystem.CreativeFallbackPocketStack));

                foreach (bool isHotbar in new[] { false, true })
                {
                    bool survivalOk = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                        id, 0, 0, 1, 0f, isCreativeMode: false, isHotbar: isHotbar, out string reason);
                    Assert.That(survivalOk, Is.False, $"Item #{id} leaked into Survival {(isHotbar ? "Hotbar" : "Backpack")}!");
                    Assert.That(reason, Is.Not.Empty);

                    bool creativeOk = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                        id, 0, 0, 1, 50f, isCreativeMode: true, isHotbar: isHotbar, out string creativeReason);
                    Assert.That(creativeOk, Is.True, $"Item #{id} must keep [F4] Creative bypass.");
                    Assert.That(creativeReason, Is.Empty);
                }
            }
        }

        // =========================================================================
        // T-U26: PhysicalCarryState Merkezi Iki-El Kilidi & [G] EmergencyDropAll
        // =========================================================================
        [Test]
        public void T_U26_PhysicalCarryState_CentralizedLockAcrossAllKinds_AndEmergencyDropGUnlocksWithoutLoss()
        {
            CarryKind[] twoHandKinds =
            {
                CarryKind.BrickStack,
                CarryKind.GreenBrickStack,
                CarryKind.HackBoard,
                CarryKind.AshlarBlock,
                CarryKind.RoofTileStack,
                CarryKind.CementSack,
                CarryKind.GlassPane,
                CarryKind.EmptyPallet,
                CarryKind.CompositeDoor,
                CarryKind.FurnitureObj,
                CarryKind.MoldCrate
            };

            foreach (CarryKind kind in twoHandKinds)
            {
                var state = default(PhysicalCarryState);
                Assert.That(state.TryPickupBulkOrSingleObject(
                    kind, CanonicalInventoryItemIds.FiredBrick, count: 1, unitMassKg: 12.0f, moisture01: 0.22f), Is.True);

                Assert.That(state.Kind, Is.EqualTo(kind));
                Assert.That(state.IsCarrying, Is.True);
                Assert.That(state.IsTwoHandsLocked, Is.True, $"{kind} must lock both hands.");
                Assert.That(state.CanOpenMenus(), Is.False);
                Assert.That(state.CanUseTools(), Is.False);
                Assert.That(state.CanSwitchHotbar(), Is.False);
                Assert.That(state.CanClimbLadder(), Is.False);
                Assert.That(state.TotalMassKg, Is.GreaterThanOrEqualTo(12.0f));

                // Ikinci uyumsuz bir yuk almaya calismak reddedilir ve [U2-CARRY] op=Block uretir
                _capturedLogs.Clear();
                Assert.That(state.TryPickupRoundLog(3, 0.25f, 2.0f, 40.0f), Is.False);
                Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                Assert.That(_capturedLogs[0], Does.Contain("[U2-CARRY]"));
                Assert.That(_capturedLogs[0], Does.Contain("op=Block"));

                // [G] Acil birakma: 0 silinme + eller aninda acilir
                _capturedLogs.Clear();
                PhysicalCarryDropBatch dropped = state.EmergencyDropAll();
                Assert.That(dropped.Count, Is.GreaterThanOrEqualTo(1));
                Assert.That(dropped.Item0.Entry.Count, Is.EqualTo((ushort)1));
                Assert.That(state.Kind, Is.EqualTo(CarryKind.None));
                Assert.That(state.IsTwoHandsLocked, Is.False);
                Assert.That(state.CanOpenMenus(), Is.True);
                Assert.That(state.CanUseTools(), Is.True);
                Assert.That(state.CanClimbLadder(), Is.True);
                Assert.That(state.TotalMassKg, Is.EqualTo(0f));
                Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                Assert.That(_capturedLogs[0], Does.Contain("[U2-CARRY]"));
                Assert.That(_capturedLogs[0], Does.Contain("op=Drop"));
            }

            // Islak GreenBrick sert dusurulunce (U3-5) ClayLump hamuruna geri doner, adet korunur
            var wetState = default(PhysicalCarryState);
            Assert.That(wetState.TryPickupBulkOrSingleObject(
                CarryKind.GreenBrickStack, CanonicalInventoryItemIds.AdobeBrick, count: 4, unitMassKg: 3.8f, moisture01: 0.22f), Is.True);
            PhysicalCarryDropBatch wetDrop = wetState.EmergencyDropAll(deformWetGreenBrickToClay: true);
            Assert.That(wetDrop.Count, Is.EqualTo(1));
            Assert.That(wetDrop.Item0.DegradedToClayLump, Is.True);
            Assert.That(wetDrop.Item0.Entry.ItemKindId, Is.EqualTo((ushort)CanonicalInventoryItemIds.ClayLump));
            Assert.That(wetDrop.Item0.Entry.Count, Is.EqualTo((ushort)4));
        }

        // =========================================================================
        // T-U27: BrickHod Tek-El Merdiven Istisnasi & Palete [E] Bosaltma
        // =========================================================================
        [Test]
        public void T_U27_BrickHodOneHandLadderException_AllowsLadderWhileBlockingToolsAndMenus()
        {
            var carry = default(PhysicalCarryState);
            Assert.That(carry.TryPickupBulkOrSingleObject(
                CarryKind.BrickHod, CanonicalInventoryItemIds.FiredBrick, count: 12, unitMassKg: 3.20f), Is.True);

            Assert.That(carry.Kind, Is.EqualTo(CarryKind.BrickHod));
            // 3.50 kg bos Hod + 12 * 3.20 kg tugla = 41.90 kg
            Assert.That(carry.TotalMassKg, Is.EqualTo(41.90f).Within(1e-3f));

            // Tek-el merdiven istisnasi: Merdiven tirmanilabilir, ancak alet/silah/hotbar/menu KILITLI!
            Assert.That(carry.IsTwoHandsLocked, Is.False);
            Assert.That(carry.IsHandsOrShoulderLocked, Is.True);
            Assert.That(carry.CanClimbLadder(), Is.True);
            Assert.That(carry.CanOperateDoorHandleOrBolt(), Is.True);
            Assert.That(carry.CanUseTools(), Is.False);
            Assert.That(carry.CanOpenMenus(), Is.False);
            Assert.That(carry.CanSwitchHotbar(), Is.False);

            // 13. tugla Hod kapasitesini (12) asar
            Assert.That(carry.TryLoadIntoBrickHod(CanonicalInventoryItemIds.FiredBrick, 1), Is.False);

            // Toplam yuk > 60 kg (or. 25 kg sirt cantasi + 41.9 kg Hod = 66.9 kg) olursa fiziki agirlik bandi merdiveni kapatir
            Assert.That(carry.CanClimbLadder(additionalBackpackMassKg: 25.0f, isCreativeMode: false), Is.False);

            // Palete [E] ile 12 tugla bosaltildiginda bos BrickHod (3.50 kg) omuzda kalir
            int deposited = carry.TryDepositMatchingUnits(CanonicalInventoryItemIds.FiredBrick, 12, out float depKg);
            Assert.That(deposited, Is.EqualTo(12));
            Assert.That(depKg, Is.EqualTo(38.40f).Within(1e-3f));
            Assert.That(carry.Kind, Is.EqualTo(CarryKind.BrickHod));
            Assert.That(carry.TotalMassKg, Is.EqualTo(PhysicalCarryState.BrickHodTareMassKg).Within(1e-4f));
        }

        // =========================================================================
        // T-U28: Bos vs Dolu Kova Gecisi & Cift Kova (DualBuckets) 2-El Siniri
        // =========================================================================
        [Test]
        public void T_U28_EmptyVsFullBucketTransition_AndDualBucketsTwoHandCap()
        {
            // Bos kova (subId=0) cantaya girer (PocketMaxStack=2); dolu kova (subId!=0) cantaya ASLA girmez
            Assert.That(InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ToolFluidBucket, subId: 0, currentQty: 0, addQty: 2,
                currentBagMassKg: 0f, isCreativeMode: false, isHotbar: false, out _), Is.True);

            Assert.That(InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ToolFluidBucket, subId: 1, currentQty: 0, addQty: 1,
                currentBagMassKg: 0f, isCreativeMode: false, isHotbar: false, out _), Is.False);
            Assert.That(InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ToolFluidBucket, subId: 1, currentQty: 0, addQty: 1,
                currentBagMassKg: 0f, isCreativeMode: false, isHotbar: true, out _), Is.False);

            // Cantadaki 3 bos kovayi sirayla su/harcla doldurma: ilk 2'si DualBuckets el kilidine gecer, 3.'su silinmeden yere birakilir
            int pocketEmptyBuckets = 3;
            var carry = default(PhysicalCarryState);

            Assert.That(carry.TransitionFilledPocketBucket(ref pocketEmptyBuckets, filledSubId: 1, filledBucketMassKg: 14.0f, out _), Is.True);
            Assert.That(carry.TransitionFilledPocketBucket(ref pocketEmptyBuckets, filledSubId: 2, filledBucketMassKg: 20.0f, out _), Is.True);
            Assert.That(pocketEmptyBuckets, Is.EqualTo(1));
            Assert.That(carry.Kind, Is.EqualTo(CarryKind.DualBuckets));
            Assert.That(carry.IsTwoHandsLocked, Is.True);
            Assert.That(carry.TotalUnitCount, Is.EqualTo(2));
            Assert.That(carry.SubEntryCount, Is.EqualTo(2));
            Assert.That(carry.TotalMassKg, Is.EqualTo(34.0f).Within(1e-3f));
            Assert.That(carry.CanClimbLadder(), Is.False);

            bool thirdInHand = carry.TransitionFilledPocketBucket(
                ref pocketEmptyBuckets, filledSubId: 1, filledBucketMassKg: 14.0f, out PhysicalCarryDropItem groundOverflow);
            Assert.That(thirdInHand, Is.False);
            Assert.That(pocketEmptyBuckets, Is.EqualTo(0));
            Assert.That(groundOverflow.Entry.ItemKindId, Is.EqualTo((ushort)CanonicalInventoryItemIds.ToolFluidBucket));
            Assert.That(groundOverflow.Entry.SubId, Is.EqualTo((ushort)1));
            Assert.That(groundOverflow.Entry.Count, Is.EqualTo((ushort)1));
        }

        // =========================================================================
        // T-U29: 3 Alt-Girdili Karisik Agac Kalas Tasima & 950 kg Kutuk Yuvarlama
        // =========================================================================
        [Test]
        public void T_U29_MixedWoodBoardCarryUpTo3SubEntries_And950KgLogShoulderVsGroundRoll()
        {
            // Gelecek 14-tur Willow(0)..Palm(13) ID'leriyle tam uyumlu 3 farkli agac/kesit tahta kucaklama (DOK1 U5-9)
            var carry = default(PhysicalCarryState);
            Assert.That(carry.TryPickupTimberBoard(woodSpeciesId: 9, widthM: 0.15f, thicknessM: 0.03f, lengthM: 4.0f, unitMassKg: 13.5f, moisture01: 0.15f), Is.True);
            Assert.That(carry.TryPickupTimberBoard(woodSpeciesId: 4, widthM: 0.20f, thicknessM: 0.05f, lengthM: 3.0f, unitMassKg: 16.5f, moisture01: 0.18f), Is.True);
            Assert.That(carry.TryPickupTimberBoard(woodSpeciesId: 13, widthM: 0.10f, thicknessM: 0.10f, lengthM: 2.5f, unitMassKg: 12.0f, moisture01: 0.22f), Is.True);

            Assert.That(carry.Kind, Is.EqualTo(CarryKind.TimberBoardStack));
            Assert.That(carry.IsTwoHandsLocked, Is.True);
            Assert.That(carry.SubEntryCount, Is.EqualTo(3));
            Assert.That(carry.TotalUnitCount, Is.EqualTo(3));
            Assert.That(carry.TotalMassKg, Is.EqualTo(42.0f).Within(1e-3f));

            Assert.That(carry.TryGetSubEntry(0, out PhysicalCarrySubEntry e0) && e0.WoodSpeciesId == 9 && MathF.Abs(e0.LengthM - 4.0f) < 1e-4f, Is.True);
            Assert.That(carry.TryGetSubEntry(1, out PhysicalCarrySubEntry e1) && e1.WoodSpeciesId == 4 && MathF.Abs(e1.WidthOrDiameterM - 0.20f) < 1e-4f, Is.True);
            Assert.That(carry.TryGetSubEntry(2, out PhysicalCarrySubEntry e2) && e2.WoodSpeciesId == 13 && MathF.Abs(e2.ThicknessM - 0.10f) < 1e-4f, Is.True);

            // 4. kalas (maks 3 adet / 3 alt-girdi) reddedilir
            Assert.That(carry.TryPickupTimberBoard(woodSpeciesId: 1, widthM: 0.12f, thicknessM: 0.03f, lengthM: 2.0f, unitMassKg: 5.0f), Is.False);

            // Eller doluyken yerde agir kutuk yuvarlanamaz
            Assert.That(carry.CanRollHeavyLog(950.0f, 0f, out _, out _), Is.False);
            carry.EmergencyDropAll();

            // 950 kg yas Mese (O55 cm x 4.0 m) tek kisi omuza ALINAMAZ (> 125 kg), ama duz zeminde 0.20x hizla YUVARLANABILIR (U5-10)
            Assert.That(carry.TryPickupRoundLog(woodSpeciesId: 9, diameterM: 0.55f, lengthM: 4.0f, massKg: 950.0f), Is.False);
            Assert.That(carry.CanRollHeavyLog(950.0f, upslopeAngleDeg: 4.0f, out float rollSpeed, out string rollErr), Is.True);
            Assert.That(rollSpeed, Is.EqualTo(0.20f).Within(1e-5f));
            Assert.That(rollErr, Is.Empty);

            // Yokus yukari (> 12 derece) 950 kg kutuk yuvarlama reddedilir
            Assert.That(carry.CanRollHeavyLog(950.0f, upslopeAngleDeg: 20.0f, out _, out string uphillErr), Is.False);
            Assert.That(uphillErr, Is.Not.Empty);
        }

        // =========================================================================
        // T-U30: [F4] CreativeExitDropList, Save/Load v5 Binary & 0 B GC Steady-State
        // =========================================================================
        [Test]
        public void T_U30_CreativeExitDropList_SaveLoadV5RoundTrip_AndZeroGcSteadyState()
        {
            // 1) [F4] Creative modda omuzlanmis 950 kg kutuk + cantadaki yasak B/C esyalari Survival'a geciste silinmeden yere birakilir
            var state = default(PhysicalCarryState);
            Assert.That(state.TryPickupRoundLog(9, 0.55f, 4.0f, 950.0f, isCreativeMode: true), Is.True);

            Span<InventorySlotCarryView> bagSlots = stackalloc InventorySlotCarryView[6];
            bagSlots[0] = new InventorySlotCarryView(CanonicalInventoryItemIds.ToolAxe, 0, 1, isHotbar: true);            // gecerli (1.90 kg)
            bagSlots[1] = new InventorySlotCarryView(CanonicalInventoryItemIds.WroughtIronNail, 0, 50, isHotbar: false);  // gecerli (2.00 kg)
            bagSlots[2] = new InventorySlotCarryView(CanonicalInventoryItemIds.ToolFluidBucket, 0, 2, isHotbar: false);   // bos kova gecerli (4.00 kg)
            bagSlots[3] = new InventorySlotCarryView(CanonicalInventoryItemIds.FiredBrick, 0, 16, isHotbar: true);        // YASAK -> 16 adet yere!
            bagSlots[4] = new InventorySlotCarryView(CanonicalInventoryItemIds.AshlarBlock, 0, 4, isHotbar: false);       // YASAK -> 4 adet yere!
            bagSlots[5] = new InventorySlotCarryView(CanonicalInventoryItemIds.ToolFluidBucket, 1, 2, isHotbar: false);   // dolu kova YASAK -> 2 adet yere!

            Span<PhysicalCarryDropItem> evicted = stackalloc PhysicalCarryDropItem[8];
            int dropRecords = state.CreativeExitDropList(bagSlots, evicted);

            Assert.That(state.Kind, Is.EqualTo(CarryKind.None), "Oversized 950 kg creative log must be dropped on Creative exit.");
            Assert.That(dropRecords, Is.EqualTo(4)); // 1x 950kg log + 16x FiredBrick + 4x AshlarBlock + 2x FullBucket
            Assert.That(bagSlots[0].Count, Is.EqualTo(1));
            Assert.That(bagSlots[1].Count, Is.EqualTo(50));
            Assert.That(bagSlots[2].Count, Is.EqualTo(2));
            Assert.That(bagSlots[3].Count, Is.EqualTo(0));
            Assert.That(bagSlots[4].Count, Is.EqualTo(0));
            Assert.That(bagSlots[5].Count, Is.EqualTo(0));

            Assert.That(evicted[0].SourceKind, Is.EqualTo(CarryKind.RoundLog));
            Assert.That(evicted[1].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalInventoryItemIds.FiredBrick));
            Assert.That(evicted[1].Entry.Count, Is.EqualTo((ushort)16));
            Assert.That(evicted[2].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalInventoryItemIds.AshlarBlock));
            Assert.That(evicted[2].Entry.Count, Is.EqualTo((ushort)4));
            Assert.That(evicted[3].Entry.ItemKindId, Is.EqualTo((ushort)CanonicalInventoryItemIds.ToolFluidBucket));
            Assert.That(evicted[3].Entry.SubId, Is.EqualTo((ushort)1));
            Assert.That(evicted[3].Entry.Count, Is.EqualTo((ushort)2));

            // 2) Save/Load v5 104-bayt Binary Round-Trip (karisik 2 kalas + CompositeDoor ID)
            var savedCarry = default(PhysicalCarryState);
            Assert.That(savedCarry.TryPickupTimberBoard(12, 0.18f, 0.045f, 3.60f, 23.4f, 0.14f, (byte)TimberMillingTier.Sawmill), Is.True);
            Assert.That(savedCarry.TryPickupTimberBoard(1, 0.12f, 0.030f, 2.80f, 6.7f, 0.19f, (byte)TimberMillingTier.Rive), Is.True);

            Span<byte> binBuf = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
            int written = savedCarry.WriteToSpan(binBuf);
            Assert.That(written, Is.EqualTo(PhysicalCarryState.BinarySerializedSizeBytes));
            Assert.That(PhysicalCarryState.TryReadFromSpan(binBuf, out PhysicalCarryState loadedCarry), Is.True);
            Assert.That(loadedCarry.Kind, Is.EqualTo(CarryKind.TimberBoardStack));
            Assert.That(loadedCarry.SubEntryCount, Is.EqualTo(2));
            Assert.That(loadedCarry.TotalMassKg, Is.EqualTo(savedCarry.TotalMassKg).Within(1e-4f));
            Assert.That(loadedCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry s0) &&
                        savedCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry o0) && s0.Equals(o0), Is.True);
            Assert.That(loadedCarry.TryGetSubEntry(1, out PhysicalCarrySubEntry s1) &&
                        savedCarry.TryGetSubEntry(1, out PhysicalCarrySubEntry o1) && s1.Equals(o1), Is.True);

            // 3) Steady-state 0 B GC Alloc dogrulamasi (Faz U2 + Faz U3 birlikte)
            long allocated = MeasureSteadyStateU2U3ZeroGcBytes();
            Assert.That(allocated, Is.EqualTo(0L), "Steady-state PhysicalCarryState, CarrySpec/Bag checks, and TimberCrossSectionPlanner must allocate 0 B.");
        }

        private static void AssertCentersInsideCircleAndDisjoint(
            ReadOnlySpan<Vector2> centers,
            float dMin,
            float w,
            float t,
            float kerf,
            string label)
        {
            float r = 0.5f * TimberCrossSectionPlanner.BarkFreeDiameterRatio * dMin;
            float halfW = 0.5f * w;
            float halfT = 0.5f * t;

            for (int i = 0; i < centers.Length; i++)
            {
                Vector2 c = centers[i];
                float maxX = MathF.Abs(c.X) + halfW;
                float maxY = MathF.Abs(c.Y) + halfT;
                float cornerDist = MathF.Sqrt(maxX * maxX + maxY * maxY);
                Assert.That(cornerDist, Is.LessThanOrEqualTo(r + 1e-4f),
                    $"{label}: Board #{i} corner ({maxX:F4},{maxY:F4}) protrudes outside bark-free radius {r:F4}.");

                for (int j = i + 1; j < centers.Length; j++)
                {
                    Vector2 o = centers[j];
                    bool sepX = MathF.Abs(c.X - o.X) >= w + kerf - 1e-4f;
                    bool sepY = MathF.Abs(c.Y - o.Y) >= t + kerf - 1e-4f;
                    Assert.That(sepX || sepY, Is.True,
                        $"{label}: Boards #{i} {c} and #{j} {o} overlap or violate kerf {kerf:F4}.");
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyStateU2U3ZeroGcBytes()
        {
            Span<Vector2> centers = stackalloc Vector2[48];
            Span<byte> saveBytes = stackalloc byte[PhysicalCarryState.BinarySerializedSizeBytes];
            var carry = default(PhysicalCarryState);
            var boardSpec = new TimberBoardSpec(TimberWoodSpecies.Pine, 0.15f, 0.03f, 4.0f, 0.20f, (byte)TimberMillingTier.FrameSaw);

            // JIT Warmup
            for (int w = 0; w < 12; w++)
            {
                _ = InventoryWeightAndEncumbranceSystem.EvaluateInsertIntoBagOrHotbar(
                    CanonicalInventoryItemIds.FiredBrick, 0, 0, 1, 10f, false, false, emitDiagnosticLog: false, out _);
                carry.TryPickupTimberBoard(4, 0.15f, 0.03f, 4.0f, 12.0f, emitLog: false);
                carry.WriteToSpan(saveBytes);
                _ = PhysicalCarryState.TryReadFromSpan(saveBytes, out _);
                _ = carry.EmergencyDropAll(emitLog: false);
                _ = TimberCrossSectionPlanner.PackBoardsInLogCircle(0.36f, 4.0f, 0.15f, 0.03f, 4.0f, 0.005f, centers, out _, out _);
                _ = TimberCrossSectionPlanner.ComputeSectionProperties(TimberWoodSpecies.Pine, 0.05f, 0.20f, 3.5f, 0.12f);
                TimberPlankAndCabinSystems.EvaluatePlankMillingStep(in boardSpec, 0.36f, 4.0f, 1, 0f, out _, out _, out _, out _, out _, out _, emitLog: false);
            }

            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            float sink = 0f;

            for (int iter = 0; iter < 300; iter++)
            {
                if (!InventoryWeightAndEncumbranceSystem.EvaluateInsertIntoBagOrHotbar(
                        CanonicalInventoryItemIds.FiredBrick, 0, 0, 1, 10f, false, (iter & 1) == 0, emitDiagnosticLog: false, out _))
                {
                    sink += 0.25f;
                }

                carry.TryPickupTimberBoard(4, 0.15f, 0.03f, 4.0f, 12.0f, emitLog: false);
                carry.TryPickupTimberBoard(9, 0.20f, 0.05f, 3.0f, 18.0f, emitLog: false);
                sink += carry.TotalMassKg;
                carry.WriteToSpan(saveBytes);
                if (PhysicalCarryState.TryReadFromSpan(saveBytes, out PhysicalCarryState restored))
                    sink += restored.SubEntryCount;
                PhysicalCarryDropBatch batch = carry.EmergencyDropAll(emitLog: false);
                sink += batch.TotalDroppedUnitCount;

                int packed = TimberCrossSectionPlanner.PackBoardsInLogCircle(
                    0.64f, 6.0f, 0.15f, 0.03f, 6.0f, 0.005f, centers, out int off, out int fl);
                sink += packed + off + fl;

                TimberSectionProperties sec = TimberCrossSectionPlanner.ComputeSectionProperties(
                    TimberWoodSpecies.Oak, 0.05f, 0.20f, 3.5f, 0.12f);
                sink += sec.YieldBendingMomentNm * 1e-4f;
            }

            long after = GC.GetAllocatedBytesForCurrentThread();
            if (sink < 0f) Assert.Fail();
            return after - before;
        }
    }
}
