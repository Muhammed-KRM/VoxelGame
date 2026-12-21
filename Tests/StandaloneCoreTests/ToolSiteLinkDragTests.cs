#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R4.3 Deterministik .NET 10 Birim ve Sozlesme Testleri:
    /// - ToolSiteLinkDragSession: &lt;= 5.5 m ve |ΔY| &lt;= 1.6 m bag gecerliligi; &gt; 5.5 m veya mini-palet/vinc olmadan
    ///   |ΔY| &gt; 1.6 m oldugunda otomatik kopma (justBroke == true, [R4-SITELINK] Break); iskele mini-paleti ile ust kat insasi
    /// - Hold-Drag-Release: running-bond (sasirtmali) yuva geometrisi, stok tukenmesi ve desteksiz zeminde
    ///   GreenValid / YellowWarn / RedInvalid durum gecisleri, CommitRelease gercek stok dusumu + [R4-DRAG] logu, ToolChalkLine 12° snap
    /// - BrickHod kapasiteleri (12 FiredBrick / 3 AshlarBlock / 2 MortarBucket), DropAllCarriedLoadsToWorld [R4-DROP] dogrulamasi,
    ///   LogAndSteelCart agir kiris tasima ve Merdiven 3-nokta temas engeli (omuz kutugu / iki-el kova / &gt; 60 kg reddi, BrickHod &lt;= 60 kg izni + [R4-LADDER])
    /// - UpdateTetherValidation ve UpdateHoldDrag uzerinde steady-state 0 B GC Alloc garantisi
    /// </summary>
    [TestFixture]
    public sealed class ToolSiteLinkDragTests
    {
        private static readonly Func<Vector3, bool> CachedHalfSpanSupportCheck = IsPositiveHalfSupported;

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
        // 1) Site-Link Menzil (<= 5.5m) & Kat Farki (|ΔY| <= 1.6m) Gecerlilik ve Otomatik Kopma ([R4-SITELINK])
        // =========================================================================
        [Test]
        public void R4_01_SiteLinkTether_ValidInside5_5mAnd1_6mFloorDelta_AutoBreaksOutsideWithSiteLinkLogs()
        {
            var session = new ToolSiteLinkDragSession();
            Vector3 anchor = new(10.0f, 12.0f, -4.0f);

            // Baslangic menzil ici baglanti (3.0 m yatay, 0.5 m dikey -> <= 5.5 m & <= 1.6 m)
            bool attached = session.TryAttachSiteLinkInRange(
                DragBuildToolMode.MasonryTrowel,
                anchorWorldPos: anchor,
                playerPos: anchor + new Vector3(3.0f, 0.5f, 0.0f),
                primaryPileId: 11u,
                secondaryTroughId: 22u,
                scaffoldMiniPalletRigId: 0u,
                hasActiveCraneOrScaffoldMiniPallet: false,
                out string attachFail);

            Assert.That(attached, Is.True, attachFail);
            Assert.That(session.IsLinked, Is.True);
            Assert.That(session.LinkedToolMode, Is.EqualTo(DragBuildToolMode.MasonryTrowel));
            Assert.That(_capturedLogs, Has.Some.Contains("[R4-SITELINK]").And.Contains("action=Attach"));

            // Sinir icinde hareket (5.40 m, |ΔY| = 1.55 m): bag korunur, justBroke == false
            _capturedLogs.Clear();
            bool validAtBoundary = session.UpdateTetherValidation(
                anchor + new Vector3(5.15f, 1.55f, 0.0f), // sqrt(5.15^2 + 1.55^2) = 5.378 m <= 5.5 m, |ΔY| = 1.55 <= 1.6 m
                hasActiveCraneOrScaffoldMiniPallet: false,
                out bool brokeInside,
                out string insideReason);

            Assert.That(validAtBoundary, Is.True);
            Assert.That(brokeInside, Is.False);
            Assert.That(insideReason, Is.Empty);
            Assert.That(session.IsLinked, Is.True);
            Assert.That(_capturedLogs, Is.Empty);

            // (a) 5.5 m mesafe asimi -> otomatik kopma (justBroke == true) + [R4-SITELINK] OverRadius5_5m
            bool validOverDist = session.UpdateTetherValidation(
                anchor + new Vector3(5.65f, 0.0f, 0.0f),
                hasActiveCraneOrScaffoldMiniPallet: false,
                out bool brokeOnDistance,
                out string distBreakReason);

            Assert.That(validOverDist, Is.False);
            Assert.That(brokeOnDistance, Is.True);
            Assert.That(session.IsLinked, Is.False);
            Assert.That(distBreakReason, Does.Contain("5.5 m"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-SITELINK]").And.Contain("action=Break").And.Contain("reason=OverRadius5_5m"));

            // Kopmus bagda sonraki kareler tekrar kopma veya log spam uretmez
            _capturedLogs.Clear();
            bool validAfterBreak = session.UpdateTetherValidation(
                anchor + new Vector3(8.0f, 0.0f, 0.0f),
                hasActiveCraneOrScaffoldMiniPallet: false,
                out bool brokeAgain,
                out _);
            Assert.That(validAfterBreak, Is.False);
            Assert.That(brokeAgain, Is.False);
            Assert.That(_capturedLogs, Is.Empty);

            // (b) Yatayda yakin (1.0 m) fakat mini-palet/vinc olmadan ust kata cikis (|ΔY| = 2.40 m > 1.6 m) -> otomatik kopma
            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                anchorWorldPos: anchor,
                primaryPileId: 11u,
                secondaryTroughId: 22u), Is.True);
            Assert.That(session.BeginHoldDrag(anchor + new Vector3(1.0f, 0.0f, 0.0f)), Is.True);
            Assert.That(session.IsDragging, Is.True);

            _capturedLogs.Clear();
            bool validOverFloor = session.UpdateTetherValidation(
                anchor + new Vector3(1.0f, 2.40f, 0.0f), // 3D dist = 2.60 m <= 5.5 m, fakat |ΔY| = 2.40 m > 1.6 m!
                hasActiveCraneOrScaffoldMiniPallet: false,
                out bool brokeOnFloorDelta,
                out string floorBreakReason);

            Assert.That(validOverFloor, Is.False);
            Assert.That(brokeOnFloorDelta, Is.True);
            Assert.That(session.IsLinked, Is.False);
            Assert.That(session.IsDragging, Is.False, "Tether break must cleanly cancel any in-flight drag preview.");
            Assert.That(floorBreakReason, Does.Contain("1.6 m"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-SITELINK]").And.Contain("action=Break").And.Contain("reason=OverFloorDelta1_6m"));
        }

        // =========================================================================
        // 2) Iskele Mini-Paleti (ScaffoldingMiniPalletState) ile Ust Kat Site-Link & Drag-Build
        // =========================================================================
        [Test]
        public void R4_02_ScaffoldingMiniPallet_EnablesUpperFloorSiteLinkAndDragBuild_WithRealMiniPalletStockDeduction()
        {
            var miniPallet = new ScaffoldingMiniPalletState
            {
                BrickMaterialId = MaterialIdCatalog.FiredClayBrick
            };

            // Kapasite sinirlari: maks 24 tugla + 2 harc kovasi
            Assert.That(miniPallet.TryDeposit(addBricks: 30, addMortar: 5, out int depBricks, out int depMortar), Is.True);
            Assert.That(depBricks, Is.EqualTo(ScaffoldingMiniPalletState.MaxMiniBricks));
            Assert.That(depMortar, Is.EqualTo(ScaffoldingMiniPalletState.MaxMiniMortar));
            Assert.That(miniPallet.MiniBrickCount, Is.EqualTo(24));
            Assert.That(miniPallet.MiniMortarCount, Is.EqualTo(2));
            Assert.That(miniPallet.HasAnyStock, Is.True);

            var session = new ToolSiteLinkDragSession();
            Vector3 groundAnchor = new(0f, 10.0f, 0f);
            Vector3 upperFloorPlayer = new(2.2f, 13.8f, 0.5f); // |ΔY| = 3.8 m > 1.6 m, yatay mesafe ~2.26 m <= 5.5 m

            // Mini-palet olmadan ayni ust kat noktasinda baglanti reddedilir
            bool rejectedWithoutMiniPallet = session.TryAttachSiteLinkInRange(
                DragBuildToolMode.MasonryTrowel,
                groundAnchor,
                upperFloorPlayer,
                primaryPileId: 1u,
                secondaryTroughId: 2u,
                scaffoldMiniPalletRigId: 0u,
                hasActiveCraneOrScaffoldMiniPallet: false,
                out string rejectReason);
            Assert.That(rejectedWithoutMiniPallet, Is.False);
            Assert.That(rejectReason, Does.Contain("Kat farkı").And.Contain("İskele Mini-Paleti"));

            // Iskele Mini-Paleti (rigId = 7) ile ust katta baglanti kurulur ve kopmadan korunur
            bool attachedWithMiniPallet = session.TryAttachSiteLinkInRange(
                DragBuildToolMode.MasonryTrowel,
                groundAnchor,
                upperFloorPlayer,
                primaryPileId: 1u,
                secondaryTroughId: 2u,
                scaffoldMiniPalletRigId: 7u,
                hasActiveCraneOrScaffoldMiniPallet: true,
                out string attachReason);

            Assert.That(attachedWithMiniPallet, Is.True, attachReason);
            Assert.That(session.LinkState.HasUpperFloorReach, Is.True);
            Assert.That(session.LinkState.ScaffoldMiniPalletRigId, Is.EqualTo(7u));

            bool staysValidUpperFloor = session.UpdateTetherValidation(
                upperFloorPlayer,
                hasActiveCraneOrScaffoldMiniPallet: true,
                out bool justBroke,
                out _);
            Assert.That(staysValidUpperFloor, Is.True);
            Assert.That(justBroke, Is.False);

            // Ust katta 5 tuglalik Hold-Drag-Release -> CommitRelease + Mini-Palet stok dusumu (5 tugla, 2 harc)
            Vector3 wallStart = new(1.0f, 13.8f, 0.0f);
            float pitch = CourseAssistPreviewSession.DefaultBrickLengthM + CourseAssistPreviewSession.DefaultMortarJointGapM;
            Vector3 wallEnd = wallStart + new Vector3(pitch * 5.0f, 0.0f, 0.0f); // Floor((5.0 + 0.5)) = 5 tugla yuvasi

            Assert.That(session.BeginHoldDrag(wallStart, DragBuildToolMode.MasonryTrowel), Is.True);
            int previewCount = session.UpdateHoldDrag(
                wallEnd,
                primaryStockAvailable: miniPallet.MiniBrickCount,
                secondaryStockAvailable: miniPallet.MiniMortarCount,
                isCreativeMode: false);

            Assert.That(previewCount, Is.EqualTo(5));
            Assert.That(session.GreenValidCount, Is.EqualTo(5));
            Assert.That(session.CommitRelease(out int committedCount), Is.True);
            Assert.That(committedCount, Is.EqualTo(5));
            Assert.That(session.LastCommittedPrimaryCost, Is.EqualTo(5));
            Assert.That(session.LastCommittedSecondaryCost, Is.EqualTo(2)); // 4 tugla/kova -> 5 tugla icin 2 harc birimi

            Assert.That(miniPallet.TryConsume(session.LastCommittedPrimaryCost, session.LastCommittedSecondaryCost), Is.True);
            Assert.That(miniPallet.MiniBrickCount, Is.EqualTo(19));
            Assert.That(miniPallet.MiniMortarCount, Is.EqualTo(0));
        }

        // =========================================================================
        // 3) Hold-Drag-Release: Running-Bond Geometri, Green/Yellow/Red Durumlari & CommitRelease ([R4-DRAG])
        // =========================================================================
        [Test]
        public void R4_03_HoldDragRelease_RunningBondGeometry_GreenYellowRedStatuses_AndCommitReleaseDeduction()
        {
            var registry = new SiteStationAndPileRegistry();
            Assert.That(registry.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet,
                MaterialIdCatalog.FiredClayBrick,
                new Vector3(0f, 0f, 0f),
                initialCount: 4,
                out uint brickPileId), Is.True);
            Assert.That(registry.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.MortarTrough,
                MaterialIdCatalog.LimeWashPlaster,
                new Vector3(0.8f, 0f, 0f),
                initialCount: 2,
                out uint mortarPileId), Is.True);

            var session = new ToolSiteLinkDragSession();
            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                new Vector3(0f, 0f, 0f),
                primaryPileId: brickPileId,
                secondaryTroughId: mortarPileId), Is.True);

            // (a) 2 katli Running-Bond (sasirtmali sira): ust sira (r=1) alt siraya (r=0) gore tam 0.5 * pitch kaydirilmalidir
            float expectedPitch = CourseAssistPreviewSession.DefaultBrickLengthM + CourseAssistPreviewSession.DefaultMortarJointGapM;
            Vector3 start = new(0f, 0f, 0f);
            Vector3 end3Cols = new(expectedPitch * 3.0f, 0f, 0f); // Floor((3.0 + 0.5)) = 3 sutun

            Assert.That(session.BeginHoldDrag(
                start,
                DragBuildToolMode.MasonryTrowel,
                surfaceNormalWorld: Vector3.UnitY,
                isAshlar: false,
                staggerHalfBlock: false,
                courseRowCount: 2), Is.True);

            int twoRowCount = session.UpdateHoldDrag(end3Cols, primaryStockAvailable: 12, secondaryStockAvailable: 4, isCreativeMode: false);
            Assert.That(twoRowCount, Is.EqualTo(6));
            ReadOnlySpan<DragGhostSlot> twoRowSlots = session.GhostSlots;
            Assert.That(twoRowSlots[1].Center.X - twoRowSlots[0].Center.X, Is.EqualTo(expectedPitch).Within(1e-4f));
            Assert.That(twoRowSlots[3].Center.X - twoRowSlots[0].Center.X, Is.EqualTo(expectedPitch * 0.5f).Within(1e-4f),
                "Second course row in running bond must stagger by exactly half a brick pitch.");
            Assert.That(twoRowSlots[3].Center.Y - twoRowSlots[0].Center.Y, Is.EqualTo(CourseAssistPreviewSession.DefaultBrickHeightM).Within(1e-4f));
            session.Cancel();

            // (b) Stok tukenmesi + desteksiz yuva -> GreenValid / YellowWarn / RedInvalid ayrimi
            // 7 yuva surukleyelim: yuva 2 (merkezi X = 2.5 * pitch) desteksiz bosluk (RedInvalid), kalan 6 destekli yuva icin yalnizca 4 tugla stogu var!
            // Beklenen:
            //   Slot 0 (destekli, rem 4->3): GreenValid
            //   Slot 1 (destekli, rem 3->2): GreenValid
            //   Slot 2 (DESTEKSIZ):          RedInvalid (stok tuketmez!)
            //   Slot 3 (destekli, rem 2->1): GreenValid
            //   Slot 4 (destekli, rem 1->0): YellowWarn (son tugla / stok tukenme siniri!)
            //   Slot 5 (destekli, rem 0):    RedInvalid (stok bitti!)
            //   Slot 6 (destekli, rem 0):    RedInvalid (stok bitti!)
            Vector3 end7Cols = new(expectedPitch * 7.0f, 0f, 0f);
            Assert.That(session.BeginHoldDrag(start, DragBuildToolMode.MasonryTrowel, courseRowCount: 1), Is.True);

            registry.TryGetSitePileById(brickPileId, out SiteMaterialPileRecord brickPileBefore);
            registry.TryGetSitePileById(mortarPileId, out SiteMaterialPileRecord mortarPileBefore);

            int slotCount = session.UpdateHoldDrag(
                end7Cols,
                primaryStockAvailable: brickPileBefore.CurrentCount,   // 4 tugla
                secondaryStockAvailable: mortarPileBefore.CurrentCount, // 2 harc
                isCreativeMode: false,
                supportCheck: pos => MathF.Abs(pos.X - expectedPitch * 2.5f) > 0.05f);

            Assert.That(slotCount, Is.EqualTo(7));
            Assert.That(session.GreenValidCount, Is.EqualTo(3));
            Assert.That(session.YellowWarnCount, Is.EqualTo(1));
            Assert.That(session.RedInvalidCount, Is.EqualTo(3));
            Assert.That(session.ValidCommittableCount, Is.EqualTo(4));

            ReadOnlySpan<DragGhostSlot> preview = session.GhostSlots;
            Assert.That(preview[0].Status, Is.EqualTo(DragSlotStatus.GreenValid));
            Assert.That(preview[1].Status, Is.EqualTo(DragSlotStatus.GreenValid));
            Assert.That(preview[2].Status, Is.EqualTo(DragSlotStatus.RedInvalid));
            Assert.That(preview[2].PrimaryCost, Is.EqualTo((byte)0));
            Assert.That(preview[3].Status, Is.EqualTo(DragSlotStatus.GreenValid));
            Assert.That(preview[4].Status, Is.EqualTo(DragSlotStatus.YellowWarn));
            Assert.That(preview[5].Status, Is.EqualTo(DragSlotStatus.RedInvalid));
            Assert.That(preview[6].Status, Is.EqualTo(DragSlotStatus.RedInvalid));

            // InstancedGhostCourseRenderer saf C# renk paleti eslesmesi
            Assert.That(GhostCourseColorPalette.GetStatusRgba(DragSlotStatus.GreenValid), Is.EqualTo(GhostCourseColorPalette.GreenValidRgba));
            Assert.That(GhostCourseColorPalette.GetStatusRgba(DragSlotStatus.YellowWarn), Is.EqualTo(GhostCourseColorPalette.YellowWarnRgba));
            Assert.That(GhostCourseColorPalette.GetStatusRgba(DragSlotStatus.RedInvalid), Is.EqualTo(GhostCourseColorPalette.RedInvalidRgba));

            // (c) CommitRelease: yalnizca 4 gecerli yuvayi onaylar, gercek palet/tekne stogunu duser ve [R4-DRAG] loglar
            _capturedLogs.Clear();
            bool committed = session.CommitRelease(out int validCommitted);
            Assert.That(committed, Is.True);
            Assert.That(validCommitted, Is.EqualTo(4));
            Assert.That(session.LastCommittedCount, Is.EqualTo(4));
            Assert.That(session.LastCommittedPrimaryCost, Is.EqualTo(4));
            Assert.That(session.LastCommittedSecondaryCost, Is.EqualTo(1)); // 4 tugla = tam 1 harc kovasi birimi
            Assert.That(session.IsDragging, Is.False);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0],
                Does.Contain("[R4-DRAG]")
                    .And.Contain("action=CommitRelease")
                    .And.Contain("validCount=4")
                    .And.Contain("green=3")
                    .And.Contain("yellow=1")
                    .And.Contain("red=3"));

            Assert.That(registry.TryConsumeFromSpecificSitePile(brickPileId, session.LastCommittedPrimaryCost, out int remBricks), Is.True);
            Assert.That(remBricks, Is.EqualTo(0));
            Assert.That(registry.LastModifiedPileId, Is.EqualTo(brickPileId));

            Assert.That(registry.TryConsumeFromSpecificSitePile(mortarPileId, session.LastCommittedSecondaryCost, out int remMortar), Is.True);
            Assert.That(remMortar, Is.EqualTo(1));
            Assert.That(registry.LastModifiedPileId, Is.EqualTo(mortarPileId));

            // (d) Faz R4.5 zorunlu harc kurali: Survival modda 8 tugla var fakat yalnizca 1 harc kovasi (4 sarj) varsa
            //     ilk 4 yuva GreenValid, harcsiz kalan son 2 yuva ise DragSlotStatus.RedNoStock (RedInvalid) olarak engellenir!
            Assert.That(session.BeginHoldDrag(start, DragBuildToolMode.MasonryTrowel), Is.True);
            int mortarWarnSlots = session.UpdateHoldDrag(
                new Vector3(expectedPitch * 6.0f, 0f, 0f),
                primaryStockAvailable: 8, // bol tugla
                secondaryStockAvailable: 1, // yalnizca 4 tuglalik harc
                isCreativeMode: false);
            Assert.That(mortarWarnSlots, Is.EqualTo(6));
            Assert.That(session.GreenValidCount, Is.EqualTo(4));
            Assert.That(session.YellowWarnCount, Is.EqualTo(0));
            Assert.That(session.RedInvalidCount, Is.EqualTo(2));
            Assert.That(session.LastBlockReason, Is.EqualTo(DragBlockReason.SecondaryStockExhausted));
            ReadOnlySpan<DragGhostSlot> mortarCheckSlots = session.GhostSlots;
            Assert.That(mortarCheckSlots[4].Status, Is.EqualTo(DragSlotStatus.RedNoStock));
            Assert.That(mortarCheckSlots[5].Status, Is.EqualTo(DragSlotStatus.RedNoStock));
            session.Cancel();
        }

        // =========================================================================
        // 4) ToolChalkLine (81) 2-Kazik Dogrultu ve 12° Eksen Yakalama (ChalkLineSnapState)
        // =========================================================================
        [Test]
        public void R4_04_ToolChalkLine_TwoStakePlacement_SnapsHoldDragWithin12Degrees_AndPreservesFreeAimOutside()
        {
            var session = new ToolSiteLinkDragSession();
            Assert.That(session.AttachSiteLink(DragBuildToolMode.MasonryTrowel, Vector3.Zero, primaryPileId: 1u), Is.True);

            // 1. tik ilk kazigi koyar (henuz aktif degil), 2. tik +X ekseninde 8 m cirpi ipini aktiflestirir
            Assert.That(session.PlaceChalkStake(new Vector3(0f, 0f, 0f)), Is.False);
            Assert.That(session.ChalkLine.HasPendingFirstStake, Is.True);
            Assert.That(session.ChalkLine.IsActive, Is.False);

            Assert.That(session.PlaceChalkStake(new Vector3(8f, 0f, 0f)), Is.True);
            Assert.That(session.ChalkLine.IsActive, Is.True);
            Assert.That(session.ChalkLine.LineLengthM, Is.EqualTo(8.0f).Within(1e-4f));

            // 8° sapmali surukleme (<= 12°) ve baslangici eksene 0.25 m yakin (<= 0.65 m) -> tam +X cirpi eksenine kilitlenir!
            float angle8Rad = 8.0f * (MathF.PI / 180.0f);
            Vector3 nearAxisStart = new(0.20f, 0f, 0.25f);
            Vector3 offBy8DegEnd = nearAxisStart + new Vector3(MathF.Cos(angle8Rad) * 3.0f, 0f, MathF.Sin(angle8Rad) * 3.0f);

            Assert.That(session.BeginHoldDrag(nearAxisStart, DragBuildToolMode.MasonryTrowel), Is.True);
            int snappedSlots = session.UpdateHoldDrag(offBy8DegEnd, primaryStockAvailable: 20, secondaryStockAvailable: 5, isCreativeMode: false);

            Assert.That(snappedSlots, Is.GreaterThanOrEqualTo(7));
            Assert.That(session.IsChalkSnapped, Is.True);
            Assert.That(session.EffectiveStartWorld.Z, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(session.EffectiveEndWorld.Z, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(Vector3.Distance(session.ActiveCourseDirection, Vector3.UnitX), Is.LessThan(1e-4f));

            ReadOnlySpan<DragGhostSlot> aligned = session.GhostSlots;
            for (int i = 0; i < aligned.Length; i++)
            {
                Assert.That(aligned[i].Center.Z, Is.EqualTo(0f).Within(1e-4f), $"Slot {i} must lie strictly on snapped chalk axis.");
            }
            session.Cancel();

            // 35° sapmali (> 12°) ve bitisi eksenden uzak surukleme -> snap devreye girmez, serbest yon korunur
            float angle35Rad = 35.0f * (MathF.PI / 180.0f);
            Vector3 freeEnd = new(MathF.Cos(angle35Rad) * 3.0f, 0f, MathF.Sin(angle35Rad) * 3.0f); // Z ~= 1.72 m > 0.65 m
            Assert.That(session.BeginHoldDrag(Vector3.Zero, DragBuildToolMode.MasonryTrowel), Is.True);
            session.UpdateHoldDrag(freeEnd, primaryStockAvailable: 20, secondaryStockAvailable: 5, isCreativeMode: false);

            Assert.That(session.IsChalkSnapped, Is.False);
            Assert.That(session.ActiveCourseDirection.Z, Is.GreaterThan(0.50f));
            session.Cancel();

            session.ClearChalkLine();
            Assert.That(session.ChalkLine.IsActive, Is.False);
        }

        // =========================================================================
        // 5) BrickHod Kapasiteleri (12/3/2), [G] DropAllCarriedLoadsToWorld ([R4-DROP]) & Agir Araba
        // =========================================================================
        [Test]
        public void R4_05_BrickHodCapacities_EmergencyDropAllToWorld_AndHeavySteelCartBinding()
        {
            Assert.That(CanonicalInventoryItemIds.BrickHod, Is.EqualTo(131));
            Assert.That(CanonicalInventoryItemIds.LogAndSteelCart, Is.EqualTo(132));

            var carry = new ShoulderAndBrickHodCarryCore();

            // (a) 12 FiredBrick kapasite tavani + karisik malzeme reddi
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Bricks, amount: 15, out int loadedBricks, out _), Is.True);
            Assert.That(loadedBricks, Is.EqualTo(12));
            Assert.That(carry.IsCarryingBrickHod, Is.True);
            Assert.That(carry.BrickHodCount, Is.EqualTo(12));
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Bricks, amount: 1, out int extraBricks, out _), Is.False);
            Assert.That(extraBricks, Is.EqualTo(0));
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.MortarBuckets, amount: 1, out _, out _), Is.False,
                "BrickHod must reject mixing mortar buckets while loaded with bricks.");

            // [G] Acil Yuk Birakma: 12 tuglayi sifir kayipla yere birakir ve [R4-DROP] loglar
            _capturedLogs.Clear();
            int droppedBricks = carry.DropAllCarriedLoadsToWorld(
                new Vector3(4.0f, 11.0f, -2.0f),
                out string brickDropSummary,
                out bool wasHeavyBricks);
            Assert.That(droppedBricks, Is.EqualTo(12));
            Assert.That(wasHeavyBricks, Is.True);
            Assert.That(carry.IsCarryingBrickHod, Is.False);
            Assert.That(carry.BrickHodCount, Is.EqualTo(0));
            Assert.That(brickDropSummary, Does.Contain("BrickHod(Bricksx12)"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-DROP]").And.Contain("action=DropAll").And.Contain("count=12"));

            // (b) 3 AshlarBlock kapasite tavani + kismi cekme (TryWithdrawFromBrickHod)
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Ashlar, amount: 5, out int loadedAshlar, out _), Is.True);
            Assert.That(loadedAshlar, Is.EqualTo(3));
            Assert.That(carry.BrickHodCount, Is.EqualTo(3));
            Assert.That(carry.TryWithdrawFromBrickHod(3, out BrickHodPayloadKind withdrawnKind, out int withdrawnAshlar), Is.True);
            Assert.That(withdrawnKind, Is.EqualTo(BrickHodPayloadKind.Ashlar));
            Assert.That(withdrawnAshlar, Is.EqualTo(3));
            Assert.That(carry.IsCarryingBrickHod, Is.False);

            // (c) 2 MortarBucket kapasite tavani
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.MortarBuckets, amount: 4, out int loadedMortar, out _), Is.True);
            Assert.That(loadedMortar, Is.EqualTo(2));
            Assert.That(carry.BrickHodCount, Is.EqualTo(2));
            carry.ClearBrickHod();

            // (d) Omuz kutugu + iki-el esya birlikte [G] acil birakma (0 kayip + [R4-DROP]) ve bos elde 0 log
            carry.IsCarryingShoulderLog = true;
            carry.ShoulderLogExactLengthM = 3.20f;
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Bricks, 4, out _, out _), Is.False,
                "Cannot load BrickHod while carrying a heavy shoulder log.");

            _capturedLogs.Clear();
            int droppedCombo = carry.DropAllCarriedLoadsToWorld(
                new Vector3(1f, 2f, 3f),
                out string comboSummary,
                out bool wasHeavyCombo,
                includeActiveTwoHandSlot: true,
                activeTwoHandItemKindId: CanonicalInventoryItemIds.MortarBucket,
                activeTwoHandItemCount: 1);
            Assert.That(droppedCombo, Is.EqualTo(2));
            Assert.That(wasHeavyCombo, Is.True);
            Assert.That(carry.IsCarryingAnyShoulderCargo, Is.False);
            Assert.That(comboSummary, Does.Contain("RoundLog").And.Contain("TwoHandItem"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-DROP]").And.Contain("count=2"));

            _capturedLogs.Clear();
            Assert.That(carry.DropAllCarriedLoadsToWorld(Vector3.Zero, out _, out bool emptyHeavy), Is.EqualTo(0));
            Assert.That(emptyHeavy, Is.False);
            Assert.That(_capturedLogs, Is.Empty);

            // (e) LogAndSteelCart agir celik H-kiris tasima (maks 3 kiris / 480 kg, kutleye duyarli hiz/fren)
            LogArchCartState cart = LogArchCartState.CreateEmpty(cartId: 1u);
            float emptyPull = cart.PullSpeedMultiplier;
            float emptyBrake = cart.BrakeResponseFactor;
            Assert.That(LogArchCartPhysics.TryBindHeavyBeam(
                ref cart, CartCargoKind.SteelHBeamColumn, pieceId: 101u, lengthM: 4.0f, massKg: 140f, cgOffsetFromAxleM: 0.1f, currentTick: 1, out _), Is.True);
            Assert.That(LogArchCartPhysics.TryBindHeavyBeam(
                ref cart, CartCargoKind.SteelHBeamColumn, pieceId: 102u, lengthM: 4.0f, massKg: 140f, cgOffsetFromAxleM: 0.1f, currentTick: 2, out _), Is.True);
            Assert.That(LogArchCartPhysics.TryBindHeavyBeam(
                ref cart, CartCargoKind.SteelHBeamColumn, pieceId: 103u, lengthM: 4.0f, massKg: 140f, cgOffsetFromAxleM: 0.1f, currentTick: 3, out _), Is.True);
            Assert.That(cart.BoundHeavyBeamCount, Is.EqualTo((byte)3));
            Assert.That(cart.PullSpeedMultiplier, Is.LessThan(emptyPull));
            Assert.That(cart.BrakeResponseFactor, Is.LessThan(emptyBrake));
            Assert.That(LogArchCartPhysics.TryBindHeavyBeam(
                ref cart, CartCargoKind.TimberBeam, pieceId: 104u, lengthM: 3.5f, massKg: 50f, cgOffsetFromAxleM: 0f, currentTick: 4, out _), Is.False,
                "4th heavy beam must be rejected at 3-slot cap.");
        }

        // =========================================================================
        // 6) Dik Merdiven 3-Nokta Temas Kurali: Kutuk / Iki-El Kova / >60 kg Reddi, BrickHod <=60 kg Izni ([R4-LADDER])
        // =========================================================================
        [Test]
        public void R4_06_VerticalLadderThreePointContact_BlocksShoulderLogTwoHandBucketsAndOver60Kg_AllowsBrickHodUnder60Kg()
        {
            var carry = new ShoulderAndBrickHodCarryCore();
            var bridge = new Stage1PlayerMovementBridge();

            // (a) Omuz kutugu -> RED + ayrik [R4-LADDER] logu (basili tutarken 0 spam)
            carry.IsCarryingShoulderLog = true;
            _capturedLogs.Clear();
            bool logAllowed = bridge.EvaluateVerticalLadderThreePointGate(
                carry,
                isCreativeMode: false,
                totalCarriedMassKg: carry.TotalShoulderCargoMassKg,
                isActiveHandsSingleOrFreeForLadder: true,
                isAttemptingVerticalAscent: true,
                out string logBlockReason);
            Assert.That(logAllowed, Is.False);
            Assert.That(logBlockReason, Is.Not.Empty);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-LADDER]").And.Contain("action=BlockVerticalLadder"));

            // Basili tutulan 2. karede ayni engel tekrar log spamlamaz
            Assert.That(bridge.EvaluateVerticalLadderThreePointGate(
                carry, false, carry.TotalShoulderCargoMassKg, true, isAttemptingVerticalAscent: true, out _), Is.False);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            carry.ClearAllShoulderCargo();
            bridge.ResetVerticalLadderBlockState();

            // (b) Uzun kalas destesi -> RED
            carry.CarriedShoulderKind = ShoulderTimberKind.LongPlankStack;
            carry.ShoulderPlankCount = 2;
            Assert.That(carry.CanClimbVerticalLadderWithCurrentLoad(
                isCreativeMode: false,
                totalCarriedMassKg: carry.TotalShoulderCargoMassKg,
                isActiveHandsSingleOrFreeForLadder: true,
                out _), Is.False);
            carry.ClearAllShoulderCargo();

            // (c) Iki elle tasinan harc/sivi kovasi veya kesme tas -> RED; tek elli mala veya bos kova -> SERBEST
            bool filledFluidBucketSingleHand = ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                CanonicalInventoryItemIds.ToolFluidBucket, activeItemSubId: 1, activeItemCount: 1);
            bool mortarBucketSingleHand = ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                CanonicalInventoryItemIds.MortarBucket, activeItemSubId: 0, activeItemCount: 1);
            bool ashlarInHandsSingleHand = ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                CanonicalInventoryItemIds.AshlarBlock, activeItemSubId: 0, activeItemCount: 1);
            bool emptyBucketSingleHand = ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                CanonicalInventoryItemIds.ToolFluidBucket, activeItemSubId: 0, activeItemCount: 1);
            bool trowelSingleHand = ShoulderAndBrickHodCarryCore.IsActiveHandsSingleOrFreeForLadderPure(
                CanonicalInventoryItemIds.ToolTrowel, activeItemSubId: 0, activeItemCount: 1);

            Assert.That(filledFluidBucketSingleHand, Is.False);
            Assert.That(mortarBucketSingleHand, Is.False);
            Assert.That(ashlarInHandsSingleHand, Is.False);
            Assert.That(emptyBucketSingleHand, Is.True);
            Assert.That(trowelSingleHand, Is.True);

            _capturedLogs.Clear();
            bool twoHandBucketAllowed = bridge.EvaluateVerticalLadderThreePointGate(
                carry,
                isCreativeMode: false,
                totalCarriedMassKg: 20.0f,
                isActiveHandsSingleOrFreeForLadder: mortarBucketSingleHand,
                isAttemptingVerticalAscent: true,
                out string bucketReason);
            Assert.That(twoHandBucketAllowed, Is.False);
            Assert.That(bucketReason, Does.Contain("3-nokta"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-LADDER]"));
            bridge.ResetVerticalLadderBlockState();

            // (d) BrickHod <= 60 kg (12 FiredBrick = 3.5 + 38.4 = 41.9 kg; 2 MortarBuckets = 3.5 + 40.0 = 43.5 kg) + tek el mala -> IZIN VERILIR!
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Bricks, 12, out _, out _), Is.True);
            Assert.That(carry.BrickHodMassKg, Is.EqualTo(41.9f).Within(0.05f));
            Assert.That(carry.BrickHodMassKg, Is.LessThanOrEqualTo(60.0f));

            bool brickHod12Allowed = bridge.EvaluateVerticalLadderThreePointGate(
                carry,
                isCreativeMode: false,
                totalCarriedMassKg: carry.BrickHodMassKg + 0.55f, // + ToolTrowel
                isActiveHandsSingleOrFreeForLadder: trowelSingleHand,
                isAttemptingVerticalAscent: true,
                out string hodAllowReason);
            Assert.That(brickHod12Allowed, Is.True, hodAllowReason);
            Assert.That(hodAllowReason, Is.Empty);

            carry.ClearBrickHod();
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.MortarBuckets, 2, out _, out _), Is.True);
            Assert.That(carry.BrickHodMassKg, Is.EqualTo(43.5f).Within(0.05f));
            Assert.That(carry.CanClimbVerticalLadderWithCurrentLoad(
                isCreativeMode: false,
                totalCarriedMassKg: carry.BrickHodMassKg,
                isActiveHandsSingleOrFreeForLadder: true,
                out _), Is.True, "BrickHod carrying 2 mortar buckets (43.5 kg <= 60 kg) keeps 1 hand free for 3-point ladder climb.");

            // (e) > 60 kg asimi (ornegin BrickHod icinde 2 veya 3 AshlarBlock: 3.5 + 72.0 = 75.5 kg > 60 kg) -> RED!
            carry.ClearBrickHod();
            Assert.That(carry.TryLoadBrickHod(BrickHodPayloadKind.Ashlar, 2, out _, out _), Is.True);
            Assert.That(carry.BrickHodMassKg, Is.GreaterThan(60.0f));

            _capturedLogs.Clear();
            bool over60Allowed = bridge.EvaluateVerticalLadderThreePointGate(
                carry,
                isCreativeMode: false,
                totalCarriedMassKg: carry.BrickHodMassKg,
                isActiveHandsSingleOrFreeForLadder: true,
                isAttemptingVerticalAscent: true,
                out string over60Reason);
            Assert.That(over60Allowed, Is.False);
            Assert.That(over60Reason, Does.Contain("60 kg"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-LADDER]"));
        }

        // =========================================================================
        // 7) Steady-State 0 B GC Alloc Garantisi (UpdateTetherValidation & UpdateHoldDrag)
        // =========================================================================
        [Test]
        public void R4_07_UpdateTetherValidation_And_UpdateHoldDrag_AllocateZeroBytesSteadyState()
        {
            var session = new ToolSiteLinkDragSession();
            Vector3 anchor = new(5.0f, 10.0f, 5.0f);

            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                anchorWorldPos: anchor,
                primaryPileId: 1u,
                secondaryTroughId: 2u,
                scaffoldMiniPalletRigId: 0u,
                hasUpperFloorReach: false), Is.True);

            session.SetChalkLine(new Vector3(0f, 10f, 5f), new Vector3(12f, 10f, 5f));
            Assert.That(session.BeginHoldDrag(
                new Vector3(1.0f, 10.0f, 5.0f),
                DragBuildToolMode.MasonryTrowel,
                surfaceNormalWorld: Vector3.UnitY,
                isAshlar: false,
                staggerHalfBlock: false,
                courseRowCount: 2), Is.True);

            long tetherAllocBytes = MeasureUpdateTetherValidationAllocBytes(session, anchor);
            Assert.That(tetherAllocBytes, Is.EqualTo(0L),
                "ToolSiteLinkDragSession.UpdateTetherValidation must allocate 0 bytes in steady state.");

            long dragAllocBytes = MeasureUpdateHoldDragAllocBytes(session);
            Assert.That(dragAllocBytes, Is.EqualTo(0L),
                "ToolSiteLinkDragSession.UpdateHoldDrag must allocate 0 bytes in steady state.");
        }

        // =========================================================================
        // 8) Faz R4.5: 2B Yatay + Dikey Sakullu Duvar Surukleme (Merdiven Basamaklanmasi Sifir) & Zorunlu Harc Kurali
        // =========================================================================
        [Test]
        public void R4_5_2DMasonryWallDrag_HorizontalAndVerticalCourses_NoStairStep_RequiresMortar()
        {
            var session = new ToolSiteLinkDragSession();
            Vector3 wallStart = new(2.0f, 10.0f, -3.5f);
            float pitchX = CourseAssistPreviewSession.DefaultBrickLengthM + CourseAssistPreviewSession.DefaultMortarJointGapM;
            float rowPitchY = CourseAssistPreviewSession.DefaultBrickHeightM;

            // 5 yatay sutun x 4 dikey sira = 20 tuglalik 2B hedef nokta
            Vector3 wallEnd2D = wallStart + new Vector3(pitchX * 5.0f, rowPitchY * 3.25f, 0f);

            // (a) Survival modda SecondaryTroughId bagli degilken (secondaryTroughId = 0) tum yuvalar RedNoStock ve Commit engellenir
            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                anchorWorldPos: wallStart,
                primaryPileId: 101u,
                secondaryTroughId: 0u), Is.True);

            Assert.That(session.BeginHoldDrag(
                wallStart,
                DragBuildToolMode.MasonryTrowel,
                fallbackDirectionWorld: Vector3.UnitX,
                lockFallbackHorizontalAxis: true), Is.True);

            int noLinkSlots = session.UpdateHoldDrag(
                wallEnd2D,
                primaryStockAvailable: 32,
                secondaryStockAvailable: 8,
                isCreativeMode: false);

            Assert.That(noLinkSlots, Is.EqualTo(20));
            Assert.That(session.CurrentDragCols, Is.EqualTo(5));
            Assert.That(session.CurrentDragRows, Is.EqualTo(4));
            Assert.That(session.LastBlockReason, Is.EqualTo(DragBlockReason.MissingSecondaryLink));
            Assert.That(session.ValidCommittableCount, Is.EqualTo(0));
            Assert.That(session.RedInvalidCount, Is.EqualTo(20));
            Assert.That(session.CommitRelease(out int committedWithoutLink), Is.False);
            Assert.That(committedWithoutLink, Is.EqualTo(0));

            // (b) Creative modda eksik harc baglantisi ve 0 harc stogu bypass edilir (tum 2B izgara GreenValid)
            Assert.That(session.BeginHoldDrag(
                wallStart,
                DragBuildToolMode.MasonryTrowel,
                fallbackDirectionWorld: Vector3.UnitX,
                lockFallbackHorizontalAxis: true), Is.True);
            int creativeSlots = session.UpdateHoldDrag(
                wallEnd2D,
                primaryStockAvailable: 0,
                secondaryStockAvailable: 0,
                isCreativeMode: true);
            Assert.That(creativeSlots, Is.EqualTo(20));
            Assert.That(session.GreenValidCount, Is.EqualTo(20));
            Assert.That(session.RedInvalidCount, Is.EqualTo(0));
            Assert.That(session.CommitRelease(out int creativeCommitted), Is.True);
            Assert.That(creativeCommitted, Is.EqualTo(20));

            // (c) Survival modda Harc Teknesi bagli fakat harc stogu 0 ise tum yuvalar RedNoStock ve Commit engellenir
            Assert.That(session.AttachSiteLink(
                DragBuildToolMode.MasonryTrowel,
                anchorWorldPos: wallStart,
                primaryPileId: 101u,
                secondaryTroughId: 202u), Is.True);

            Assert.That(session.BeginHoldDrag(
                wallStart,
                DragBuildToolMode.MasonryTrowel,
                fallbackDirectionWorld: Vector3.UnitX,
                lockFallbackHorizontalAxis: true), Is.True);

            int zeroMortarSlots = session.UpdateHoldDrag(
                wallEnd2D,
                primaryStockAvailable: 32,
                secondaryStockAvailable: 0,
                isCreativeMode: false);
            Assert.That(zeroMortarSlots, Is.EqualTo(20));
            Assert.That(session.LastBlockReason, Is.EqualTo(DragBlockReason.SecondaryStockExhausted));
            Assert.That(session.ValidCommittableCount, Is.EqualTo(0));
            Assert.That(session.RedInvalidCount, Is.EqualTo(20));
            Assert.That(session.CommitRelease(out int committedZeroMortar), Is.False);
            Assert.That(committedZeroMortar, Is.EqualTo(0));

            // (d) Survival modda hem Tugla Paleti hem Harc Teknesi yeterli stokla bagliyken:
            //     rows >= 3, cols >= 3, ayni dikey duvar duzlemi (Z sabit), running-bond X sasirtmasi ve SIFIR merdiven basamaklanmasi!
            Assert.That(session.BeginHoldDrag(
                wallStart,
                DragBuildToolMode.MasonryTrowel,
                fallbackDirectionWorld: Vector3.UnitX,
                lockFallbackHorizontalAxis: true), Is.True);

            _capturedLogs.Clear();
            int valid2DSlots = session.UpdateHoldDrag(
                wallEnd2D,
                primaryStockAvailable: 32,
                secondaryStockAvailable: 8, // 8 * 4 = 32 sarj >= 20 tugla
                isCreativeMode: false);

            Assert.That(valid2DSlots, Is.EqualTo(20));
            Assert.That(session.CurrentDragRows, Is.GreaterThanOrEqualTo(3));
            Assert.That(session.CurrentDragCols, Is.GreaterThanOrEqualTo(3));
            Assert.That(session.GreenValidCount, Is.EqualTo(20));
            Assert.That(session.RedInvalidCount, Is.EqualTo(0));

            Assert.That(session.TryEmitDrag2DLogIfChanged(), Is.True);
            Assert.That(session.TryEmitDrag2DLogIfChanged(), Is.False, "Unchanged 2D drag state must not spam logs.");
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R4-DRAG-2D]").And.Contain("rows=4").And.Contain("cols=5"));

            int cols = session.CurrentDragCols;
            int rows = session.CurrentDragRows;
            ReadOnlySpan<DragGhostSlot> grid = session.GhostSlots;
            Vector3 originSlotCenter = grid[0].Center;

            for (int r = 0; r < rows; r++)
            {
                float expectedStaggerX = ((r & 1) != 0) ? (pitchX * 0.5f) : 0f;
                float expectedY = originSlotCenter.Y + (r * rowPitchY);

                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    Vector3 center = grid[idx].Center;

                    // Dik eksende (Z) sifir sapma: tamami tek sakullu dikey duvar duzleminde!
                    Assert.That(center.Z, Is.EqualTo(wallStart.Z).Within(1e-4f),
                        $"Slot (r={r}, c={c}) drifted out of vertical wall plane.");

                    // Her sira kendi yuksekliginde duz yatay, ust sira merdiven gibi ileri kacmaz (r=2,c=0 ile r=0,c=0 ayni X'tedir!)
                    float expectedX = originSlotCenter.X + (c * pitchX) + expectedStaggerX;
                    Assert.That(center.X, Is.EqualTo(expectedX).Within(1e-4f),
                        $"Slot (r={r}, c={c}) violated plumb running-bond X coordinate (stair-stepping detected).");
                    Assert.That(center.Y, Is.EqualTo(expectedY).Within(1e-4f),
                        $"Slot (r={r}, c={c}) Y height mismatch.");
                    Assert.That(grid[idx].Status, Is.EqualTo(DragSlotStatus.GreenValid));
                }
            }

            // Acik merdiven basamaklanmasi karsi-kaniti: 2. sira (r=2) 0. sutun tam olarak 0. sira (r=0) 0. sutunun ustundedir!
            Assert.That(grid[2 * cols + 0].Center.X, Is.EqualTo(grid[0].Center.X).Within(1e-4f));
            Assert.That(grid[3 * cols + 0].Center.X, Is.EqualTo(grid[1 * cols + 0].Center.X).Within(1e-4f));

            Assert.That(session.CommitRelease(out int committed2D), Is.True);
            Assert.That(committed2D, Is.EqualTo(20));
            Assert.That(session.LastCommittedPrimaryCost, Is.EqualTo(20));
            Assert.That(session.LastCommittedSecondaryCost, Is.EqualTo(5)); // 20 / 4 = 5 harc birimi
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureUpdateTetherValidationAllocBytes(ToolSiteLinkDragSession session, Vector3 anchor)
        {
            // JIT isinma
            _ = session.UpdateTetherValidation(anchor + new Vector3(1.5f, 0.4f, -1.0f), false, out _, out _);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                float offset = (i & 15) * 0.20f; // 0.0 .. 3.0 m (<= 5.5 m menzil icinde)
                float dy = ((i & 3) - 1) * 0.45f; // -0.45 .. +0.90 m (<= 1.6 m kat farki icinde)
                bool ok = session.UpdateTetherValidation(
                    anchor + new Vector3(offset, dy, 1.1f),
                    hasActiveCraneOrScaffoldMiniPallet: false,
                    out bool broke,
                    out _);
                if (!ok || broke)
                {
                    throw new InvalidOperationException("Tether unexpectedly broke inside valid steady-state benchmark envelope.");
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureUpdateHoldDragAllocBytes(ToolSiteLinkDragSession session)
        {
            // JIT isinma
            _ = session.UpdateHoldDrag(new Vector3(4.5f, 10.0f, 5.1f), 16, 4, false, CachedHalfSpanSupportCheck);
            _ = session.UpdateHoldDrag(new Vector3(5.2f, 10.0f, 6.8f), 6, 1, false, null);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                float spanX = 2.0f + (i % 10) * 0.45f;
                float spanZ = (i & 1) == 0 ? 5.05f : 6.90f; // cift adimlarda cirpi ipi snap aktif, tek adimlarda serbest aci
                int primaryStock = 4 + (i % 12);
                int secondaryStock = i % 4;
                Func<Vector3, bool>? supportFn = (i & 2) == 0 ? CachedHalfSpanSupportCheck : null;

                int count = session.UpdateHoldDrag(
                    new Vector3(spanX, 10.0f, spanZ),
                    primaryStock,
                    secondaryStock,
                    isCreativeMode: false,
                    supportCheck: supportFn);
                if (count <= 0)
                {
                    throw new InvalidOperationException("Expected non-zero preview slots during UpdateHoldDrag 0-GC benchmark.");
                }
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static bool IsPositiveHalfSupported(Vector3 slotCenter) => slotCenter.X <= 4.80f;
    }
}
