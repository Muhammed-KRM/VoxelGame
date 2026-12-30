#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class AlanBCollapseEngine5N1KTests
    {
        private static RigidStructurePiece MakePiece(
            uint id,
            int islandId,
            RigidTimberPieceKind kind,
            Vector3 pos,
            Vector3 halfExtents,
            bool grounded,
            float massKg = 25f)
        {
            return new RigidStructurePiece
            {
                PieceId = id,
                IslandId = islandId,
                Kind = kind,
                State = RigidTimberState.StaticAnchored,
                Flags = grounded ? (byte)2 : (byte)0,
                Position = pos,
                Rotation = Quaternion.Identity,
                HalfExtents = halfExtents,
                LengthM = MathF.Max(halfExtents.X, MathF.Max(halfExtents.Y, halfExtents.Z)) * 2f,
                DiameterM = MathF.Min(halfExtents.X, MathF.Min(halfExtents.Y, halfExtents.Z)) * 2f,
                MassKg = massKg,
                InvMass = 0f
            };
        }

        private static CornerBond4Interface MakeBond(
            uint bondId,
            in RigidStructurePiece a,
            in RigidStructurePiece b,
            TimberJoineryKind joinery = TimberJoineryKind.MortarBonded)
        {
            Vector3 mid = (a.Position + b.Position) * 0.5f;
            Vector3 la = mid - a.Position;
            Vector3 lb = mid - b.Position;
            return new CornerBond4Interface
            {
                BondId = bondId,
                PieceA = a.PieceId,
                PieceB = b.PieceId,
                Joinery = joinery,
                LoadRole = StructuralBondLoadRole.LoadBearingVerticalOrSeat,
                CornerBrokenMask = 0,
                IsActive = 1,
                LocalA0 = la, LocalA1 = la, LocalA2 = la, LocalA3 = la,
                LocalB0 = lb, LocalB1 = lb, LocalB2 = lb, LocalB3 = lb
            };
        }

        private static string FindRepoRoot()
        {
            string dir = TestContext.CurrentContext.TestDirectory;
            for (int i = 0; i < 8; i++)
            {
                if (File.Exists(Path.Combine(dir, "DECISIONS.md")))
                    return dir;
                DirectoryInfo? parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            throw new DirectoryNotFoundException("Could not locate repo root (DECISIONS.md).");
        }

        [Test]
        public void B1_GroundTunnelConstants_AndDynamicRadiusContract_VerifiedInBridge()
        {
            string bridgePath = Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs");
            string src = File.ReadAllText(bridgePath);

            Assert.That(src, Does.Contain("TunnelStepM = 0.40f"));
            Assert.That(src, Does.Contain("TunnelConsecVoidSteps = 4"));
            Assert.That(src, Does.Contain("TunnelVoidRatioLimit = 0.60f"));
            Assert.That(src, Does.Contain("GroundLossTolM = 0.35f"));
            Assert.That(src, Does.Contain("_maxIndexedPieceHalfExtXZ + 0.60f"));
            Assert.That(src, Does.Contain("HasStaticAnchoredConcreteSlabUnder"));
            Assert.That(src, Does.Contain("MarkIslandPlayerModified(_pieces[i].IslandId)"));
        }

        [Test]
        public void B2_NoHorizontalOrDownwardMasonryGlue_UnsupportedNeighborFalls()
        {
            // Sol tugla yere bagli, sag tugla yataydan bagli (altinda destek yok) -> dusmeli!
            var pieces = new[]
            {
                MakePiece(1, 10, RigidTimberPieceKind.MasonryBlock, new Vector3(0f, 0.1125f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: true),
                MakePiece(2, 10, RigidTimberPieceKind.MasonryBlock, new Vector3(0.45f, 0.1125f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: false),
                // Yerdeki tuglanin ustundeki sasirtmali tugla -> AYAKTA KALMALI!
                MakePiece(3, 10, RigidTimberPieceKind.MasonryBlock, new Vector3(0.20f, 0.3375f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: false)
            };
            var bonds = new[]
            {
                MakeBond(1, in pieces[0], in pieces[1]),
                MakeBond(2, in pieces[0], in pieces[2])
            };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.FiredClayBrick, MaterialIdCatalog.FiredClayBrick, MaterialIdCatalog.FiredClayBrick };
            var roles = new byte[] { (byte)StructuralElementRole.EnglishBondBrickWall, (byte)StructuralElementRole.EnglishBondBrickWall, (byte)StructuralElementRole.EnglishBondBrickWall };
            var mortars = new byte[] { (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime };
            var cures = new float[] { 1f, 1f, 1f };
            var temp = new byte[3];
            var mixes = new byte[3];
            var meta = new byte[3];
            var warns = new byte[3];

            var solver = new TimberStaticEquilibriumSolver();
            int woken = solver.EvaluateDirtyIslandWithSnow(
                10, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);

            Assert.That(woken, Is.GreaterThanOrEqualTo(1));
            Assert.That(pieces[0].State, Is.EqualTo(RigidTimberState.StaticAnchored));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.DynamicActive), "Yatay yan tugla havada asili kalamaz!");
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.StaticAnchored), "Sasirtmali ust tugla (0.20m <= 0.24m) ayakta kalmali!");
        }

        [Test]
        public void B3_InvertedPyramidOverturns_WhileWideWallStaysAnchored()
        {
            // Dar 1-tugla kok uzerinde disa tasan 3 sira ters piramit -> devrilmeli!
            var pieces = new[]
            {
                MakePiece(1, 20, RigidTimberPieceKind.MasonryBlock, new Vector3(0.00f, 0.1125f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: true, 12f),
                MakePiece(2, 20, RigidTimberPieceKind.MasonryBlock, new Vector3(0.18f, 0.3375f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: false, 12f),
                MakePiece(3, 20, RigidTimberPieceKind.MasonryBlock, new Vector3(0.36f, 0.5625f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: false, 12f),
                MakePiece(4, 20, RigidTimberPieceKind.MasonryBlock, new Vector3(0.54f, 0.7875f, 0f), new Vector3(0.225f, 0.1125f, 0.11f), grounded: false, 12f)
            };
            var bonds = new[]
            {
                MakeBond(1, in pieces[0], in pieces[1]),
                MakeBond(2, in pieces[1], in pieces[2]),
                MakeBond(3, in pieces[2], in pieces[3])
            };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.FiredClayBrick, MaterialIdCatalog.FiredClayBrick, MaterialIdCatalog.FiredClayBrick, MaterialIdCatalog.FiredClayBrick };
            var roles = new byte[] { (byte)StructuralElementRole.EnglishBondBrickWall, (byte)StructuralElementRole.EnglishBondBrickWall, (byte)StructuralElementRole.EnglishBondBrickWall, (byte)StructuralElementRole.EnglishBondBrickWall };
            var mortars = new byte[] { (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime };
            var cures = new float[] { 1f, 1f, 1f, 1f };
            var temp = new byte[4];
            var mixes = new byte[4];
            var meta = new byte[4];
            var warns = new byte[4];

            var solver = new TimberStaticEquilibriumSolver();
            solver.EvaluateDirtyIslandWithSnow(
                20, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);

            Assert.That(pieces[0].State, Is.EqualTo(RigidTimberState.StaticAnchored));
            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive), "Ters piramit ucu devrilmeli!");
        }

        [Test]
        public void B4_DualFootArch_RequiresTwoArchSpringings_NoKeystoneLockBypass()
        {
            Assert.That((byte)StructuralElementRole.ArchSpringing, Is.EqualTo(64));

            var pieces = new[]
            {
                MakePiece(1, 30, RigidTimberPieceKind.MasonryBlock, new Vector3(-1.0f, 0.8f, 0f), new Vector3(0.25f, 0.8f, 0.25f), grounded: true, 80f),
                MakePiece(2, 30, RigidTimberPieceKind.MasonryBlock, new Vector3(1.0f, 0.8f, 0f), new Vector3(0.25f, 0.8f, 0.25f), grounded: true, 80f),
                MakePiece(3, 30, RigidTimberPieceKind.ArchVoussoir, new Vector3(-0.55f, 1.75f, 0f), new Vector3(0.25f, 0.20f, 0.22f), grounded: false, 30f),
                MakePiece(4, 30, RigidTimberPieceKind.ArchKeystone, new Vector3(0.0f, 1.90f, 0f), new Vector3(0.22f, 0.22f, 0.22f), grounded: false, 32f),
                MakePiece(5, 30, RigidTimberPieceKind.ArchVoussoir, new Vector3(0.55f, 1.75f, 0f), new Vector3(0.25f, 0.20f, 0.22f), grounded: false, 30f)
            };
            // Legacy KeystoneLock isaretli olsa bile tek ayak kaldiginda kurtarmamali!
            pieces[3].NotchFlags = TimberJoineryKind.KeystoneLock;

            var bonds = new[]
            {
                MakeBond(1, in pieces[0], in pieces[2]),
                MakeBond(2, in pieces[2], in pieces[3]),
                MakeBond(3, in pieces[3], in pieces[4]),
                MakeBond(4, in pieces[4], in pieces[1])
            };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone };
            var roles = new byte[]
            {
                (byte)StructuralElementRole.ArchSpringing,
                (byte)StructuralElementRole.ArchSpringing,
                (byte)StructuralElementRole.ArchVoussoir,
                (byte)StructuralElementRole.ArchKeystone,
                (byte)StructuralElementRole.ArchVoussoir
            };
            var mortars = new byte[] { (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime };
            var cures = new float[] { 1f, 1f, 1f, 1f, 1f };
            var temp = new byte[5];
            var mixes = new byte[5];
            var meta = new byte[5];
            var warns = new byte[5];

            var solver = new TimberStaticEquilibriumSolver();
            // 1) Iki ArchSpringing saglamken kemer ayakta durur
            int wokenHealthy = solver.EvaluateDirtyIslandWithSnow(
                30, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);
            Assert.That(wokenHealthy, Is.EqualTo(0));
            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            // 2) Sag ayagi (piece 2) kes -> legacy KeystoneLock bypass YOK, kemer AYNI KAREDE coker!
            pieces[1].Flags = 0;
            int wokenBroken = solver.EvaluateDirtyIslandWithSnow(
                30, pieces, soil, bonds, Vector3.Zero, 2, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);
            Assert.That(wokenBroken, Is.GreaterThanOrEqualTo(3));
            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That((warns[3] & TimberStaticEquilibriumSolver.WarningFlagImmediateCollapse) != 0, Is.True);
        }

        [Test]
        public void B4_ArchUncuredWithoutCentering_CollapsesImmediately()
        {
            var pieces = new[]
            {
                MakePiece(1, 31, RigidTimberPieceKind.MasonryBlock, new Vector3(-1.0f, 0.8f, 0f), new Vector3(0.25f, 0.8f, 0.25f), grounded: true, 80f),
                MakePiece(2, 31, RigidTimberPieceKind.MasonryBlock, new Vector3(1.0f, 0.8f, 0f), new Vector3(0.25f, 0.8f, 0.25f), grounded: true, 80f),
                MakePiece(3, 31, RigidTimberPieceKind.ArchVoussoir, new Vector3(-0.55f, 1.75f, 0f), new Vector3(0.25f, 0.20f, 0.22f), grounded: false, 30f),
                MakePiece(4, 31, RigidTimberPieceKind.ArchKeystone, new Vector3(0.0f, 1.90f, 0f), new Vector3(0.22f, 0.22f, 0.22f), grounded: false, 32f),
                MakePiece(5, 31, RigidTimberPieceKind.ArchVoussoir, new Vector3(0.55f, 1.75f, 0f), new Vector3(0.25f, 0.20f, 0.22f), grounded: false, 30f)
            };
            var bonds = new[]
            {
                MakeBond(1, in pieces[0], in pieces[2]),
                MakeBond(2, in pieces[2], in pieces[3]),
                MakeBond(3, in pieces[3], in pieces[4]),
                MakeBond(4, in pieces[4], in pieces[1])
            };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone };
            var roles = new byte[] { (byte)StructuralElementRole.ArchSpringing, (byte)StructuralElementRole.ArchSpringing, (byte)StructuralElementRole.ArchVoussoir, (byte)StructuralElementRole.ArchKeystone, (byte)StructuralElementRole.ArchVoussoir };
            var mortars = new byte[] { (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime };
            var cures = new float[] { 1f, 1f, 0.30f, 0.30f, 0.30f }; // < 0.45!
            var temp = new byte[5];
            var mixes = new byte[5];
            var meta = new byte[5];
            var warns = new byte[5];

            var solver = new TimberStaticEquilibriumSolver();
            solver.EvaluateDirtyIslandWithSnow(
                31, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);

            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive), "Kur < %45 ve kalipsiz kemer aninda cokmeli!");
        }

        [Test]
        public void B5b_ConcreteFlexuralStrength_12CanonicalValues_And10PercentCureFloor()
        {
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.Grobeton, 0.28f, 0.28f, 1f), Is.EqualTo(20128.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.Grobeton, 0.35f, 0.45f, 1f), Is.EqualTo(73426.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.Grobeton, 1.00f, 0.16f, 1f), Is.EqualTo(17971.0).Within(2.0));

            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.RomanPozzolana, 0.28f, 0.28f, 1f), Is.EqualTo(36901.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.RomanPozzolana, 0.35f, 0.45f, 1f), Is.EqualTo(134614.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.RomanPozzolana, 1.00f, 0.16f, 1f), Is.EqualTo(32947.0).Within(2.0));

            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 0.28f, 0.28f, 1f), Is.EqualTo(50319.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 0.35f, 0.45f, 1f), Is.EqualTo(183565.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 1.00f, 0.16f, 1f), Is.EqualTo(44928.0).Within(2.0));

            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.HydraulicResonanceC40, 0.28f, 0.28f, 1f), Is.EqualTo(80511.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.HydraulicResonanceC40, 0.35f, 0.45f, 1f), Is.EqualTo(293704.0).Within(2.0));
            Assert.That(TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.HydraulicResonanceC40, 1.00f, 0.16f, 1f), Is.EqualTo(71885.0).Within(2.0));

            // %10 taban ve %135 tasarimsal konsol carpani
            double c25ZeroCure = TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 0.28f, 0.28f, 0.0f);
            double c25FullCure = TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 0.28f, 0.28f, 1.0f);
            Assert.That(c25ZeroCure, Is.EqualTo(c25FullCure * 0.10).Within(1.0));

            double c25Designed = TimberStaticEquilibriumSolver.ComputeConcreteFlexuralCapacityNm(ConcreteMixKind.StructuralC25, 0.28f, 0.28f, 1.0f, isDesignedCantilever: true);
            Assert.That(c25Designed, Is.EqualTo(c25FullCure * 1.35).Within(1.0));
        }

        [Test]
        public void B5a_And_B5b_ConcreteBeamCantilever_StrainCrackTimer_AndNoHudText()
        {
            Assert.That(TimberStaticEquilibriumSolver.WarningCrackStrainDurationSec, Is.EqualTo(1.50f));

            // Normal kirişte 1.65m konsol (>1.40m) -> B.5a kirar; tasarimsal konsolda (<=1.80m limit) -> ayakta kalir!
            var pieces = new[]
            {
                MakePiece(1, 40, RigidTimberPieceKind.ConcreteElement, new Vector3(-1.0f, 1.2f, 0f), new Vector3(0.18f, 1.2f, 0.18f), grounded: true, 400f),
                MakePiece(2, 40, RigidTimberPieceKind.ConcreteElement, new Vector3(0.85f, 1.2f, 0f), new Vector3(0.18f, 1.2f, 0.18f), grounded: true, 400f),
                MakePiece(3, 40, RigidTimberPieceKind.ConcreteElement, new Vector3(0.5f, 2.6f, 0f), new Vector3(2.0f, 0.20f, 0.15f), grounded: false, 600f)
            };
            var b1 = MakeBond(1, in pieces[0], in pieces[2], TimberJoineryKind.ConcreteMonolithicPour);
            var b2 = MakeBond(2, in pieces[1], in pieces[2], TimberJoineryKind.ConcreteMonolithicPour);
            // Mesnet temas merkezini gercek kolon merkezinde (x=-1.0 / x=+0.85) tut -> leftCant=0.50m, rightCant=1.65m!
            Vector3 lb1 = new Vector3(pieces[0].Position.X - pieces[2].Position.X, -0.20f, 0f);
            Vector3 lb2 = new Vector3(pieces[1].Position.X - pieces[2].Position.X, -0.20f, 0f);
            b1.LocalB0 = lb1; b1.LocalB1 = lb1; b1.LocalB2 = lb1; b1.LocalB3 = lb1;
            b2.LocalB0 = lb2; b2.LocalB1 = lb2; b2.LocalB2 = lb2; b2.LocalB3 = lb2;
            var bonds = new[] { b1, b2 };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete };
            var roles = new byte[] { (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam };
            var mortars = new byte[] { (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete };
            var cures = new float[] { 1f, 1f, 0.60f }; // %60 kur -> dikmesiz warning crack!
            var temp = new byte[3];
            var mixes = new byte[] { (byte)ConcreteMixKind.StructuralC25, (byte)ConcreteMixKind.StructuralC25, (byte)ConcreteMixKind.Grobeton };
            var meta = new byte[] { 0, 0, (byte)PieceStructuralMetaFlags.IsDesignedCantilever };
            var warns = new byte[3];

            var solver = new TimberStaticEquilibriumSolver();
            solver.EvaluateDirtyIslandWithSnow(
                40, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);

            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.StaticAnchored), "Tasarimsal konsol (1.80m) ayakta kalmali ve %60 kurde diegetic uyari vermeli!");
            Assert.That((warns[2] & TimberStaticEquilibriumSolver.WarningFlagStrainCrack) != 0, Is.True);
            Assert.That((warns[2] & TimberStaticEquilibriumSolver.WarningFlagLevelingBedOnly) != 0, Is.True, "Grobeton uyarisi isaretlenmeli!");

            // Ayni kiriş tasarimsal konsol olmadan (limit 1.40m) -> kirilmali!
            meta[2] = 0;
            warns[2] = 0;
            solver.EvaluateDirtyIslandWithSnow(
                40, pieces, soil, bonds, Vector3.Zero, 2, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // HUD'da "Kiris Catliyor" yasak!
            string bridgeSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            string playSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs"));
            Assert.That(bridgeSrc, Does.Not.Contain("Kiriş Çatlıyor"));
            Assert.That(playSrc, Does.Not.Contain("Kiriş Çatlıyor"));
        }

        [Test]
        public void B6_SlabBiaxial_ThreeCornerLCornerDiagonalFails()
        {
            // 4m x 4m doseme, 3 koseden destekli -> bos 4. kosenin hipotenuse mesafesi ~2.83m > 1.40m -> kirilmali!
            var pieces = new[]
            {
                MakePiece(1, 50, RigidTimberPieceKind.ConcreteElement, new Vector3(-2f, 1.2f, -2f), new Vector3(0.2f, 1.2f, 0.2f), grounded: true, 400f),
                MakePiece(2, 50, RigidTimberPieceKind.ConcreteElement, new Vector3(2f, 1.2f, -2f), new Vector3(0.2f, 1.2f, 0.2f), grounded: true, 400f),
                MakePiece(3, 50, RigidTimberPieceKind.ConcreteElement, new Vector3(-2f, 1.2f, 2f), new Vector3(0.2f, 1.2f, 0.2f), grounded: true, 400f),
                MakePiece(4, 50, RigidTimberPieceKind.ConcreteElement, new Vector3(0f, 2.48f, 0f), new Vector3(2.0f, 0.08f, 2.0f), grounded: false, 1500f)
            };
            var bonds = new[]
            {
                MakeBond(1, in pieces[0], in pieces[3], TimberJoineryKind.ConcreteMonolithicPour),
                MakeBond(2, in pieces[1], in pieces[3], TimberJoineryKind.ConcreteMonolithicPour),
                MakeBond(3, in pieces[2], in pieces[3], TimberJoineryKind.ConcreteMonolithicPour)
            };
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[] { MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete };
            var roles = new byte[4];
            var mortars = new byte[] { (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete };
            var cures = new float[] { 1f, 1f, 1f, 1f };
            var temp = new byte[4];
            var mixes = new byte[] { (byte)ConcreteMixKind.StructuralC25, (byte)ConcreteMixKind.StructuralC25, (byte)ConcreteMixKind.StructuralC25, (byte)ConcreteMixKind.StructuralC25 };
            var meta = new byte[4];
            var warns = new byte[4];

            var solver = new TimberStaticEquilibriumSolver();
            solver.EvaluateDirtyIslandWithSnow(
                50, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns);

            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive), "3-koseli L-kose slab bos 4. kose > 1.40m -> kirilmali!");
        }

        [Test]
        public void B7_SkyscraperWind_AndOutriggerBelow50Pct_TriggersOverturn()
        {
            // 10 katli dar kule (y=0..29.5m) -> Bft firtina (30 m/s) + hasarli outrigger (1/4) -> devrilmeli!
            int count = 12;
            var pieces = new RigidStructurePiece[count];
            var bonds = new CornerBond4Interface[count - 1];
            for (int i = 0; i < count; i++)
            {
                pieces[i] = MakePiece(
                    (uint)(i + 1),
                    60,
                    RigidTimberPieceKind.ConcreteElement,
                    new Vector3(0f, i * 2.95f, 0f),
                    new Vector3(0.5f, 1.4f, 2.0f),
                    grounded: i == 0,
                    massKg: 500f);
                if (i > 0)
                {
                    bonds[i - 1] = MakeBond((uint)i, in pieces[i - 1], in pieces[i], TimberJoineryKind.ConcreteMonolithicPour);
                }
            }
            var soil = Array.Empty<SoilEmbedProfile>();
            var mats = new byte[count];
            Array.Fill(mats, MaterialIdCatalog.CuredReinforcedConcrete);
            var roles = new byte[count];
            var mortars = new byte[count];
            Array.Fill(mortars, (byte)MortarType.PortlandConcrete);
            var cures = new float[count];
            Array.Fill(cures, 1f);
            var temp = new byte[count];
            var mixes = new byte[count];
            Array.Fill(mixes, (byte)ConcreteMixKind.StructuralC25);
            var meta = new byte[count];
            var warns = new byte[count];

            var solver = new TimberStaticEquilibriumSolver();
            solver.EvaluateDirtyIslandWithSnow(
                60, pieces, soil, bonds, Vector3.Zero, 1, 0f,
                mats, roles, mortars, cures, temp, mixes, meta, warns,
                groundWind10mMps: 30f,
                groundWindDirXZ: new Vector2(1f, 0f),
                plannedOutriggerCount: 4,
                intactOutriggerCount: 1);

            Assert.That(pieces[count - 1].State, Is.EqualTo(RigidTimberState.DynamicActive), "Gokdelen siddetli ruzgar + r<0.50 ile devrilmeli!");
            Assert.That((warns[0] & TimberStaticEquilibriumSolver.WarningFlagWindSway) != 0, Is.True);
        }

        [Test]
        public void B8_Hull129NoOverflow_DynamicCascade_AndF2Scenario605Registered()
        {
            // 132 ayri yere bagli parca (128 ekstrem nokta ustu) -> 0 IndexOutOfRangeException!
            const int n = 132;
            var pieces = new RigidStructurePiece[n];
            for (int i = 0; i < n; i++)
            {
                float ang = (MathF.PI * 2f * i) / n;
                pieces[i] = MakePiece(
                    (uint)(i + 1),
                    70,
                    RigidTimberPieceKind.ConcreteElement,
                    new Vector3(MathF.Cos(ang) * 10f, 1.5f, MathF.Sin(ang) * 10f),
                    new Vector3(0.25f, 1.5f, 0.25f),
                    grounded: true,
                    massKg: 200f);
            }
            var solver = new TimberStaticEquilibriumSolver();
            Assert.DoesNotThrow(() => solver.EvaluateDirtyIslandWithSnow(
                70, pieces, Array.Empty<SoilEmbedProfile>(), Array.Empty<CornerBond4Interface>(),
                Vector3.Zero, 1, 0f,
                ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<float>.Empty, ReadOnlySpan<byte>.Empty,
                ReadOnlySpan<byte>.Empty, ReadOnlySpan<byte>.Empty));

            // F2:605 katalog kaydi kontrolu
            Assert.That((int)F2TestScenarioId.Collapse_MasonryAndConcreteCantileverLab, Is.EqualTo(605));
            Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(F2TestScenarioId.Collapse_MasonryAndConcreteCantileverLab, out F2TestScenarioEntry entry), Is.True);
            Assert.That(entry.Title, Is.Not.Empty);

            // Solver dosyasi icinde hullPts[129] ve dinamik kaskad dogrulamasi
            string solverSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Physics", "RigidTimber", "TimberStaticEquilibriumSolver.cs"));
            Assert.That(solverSrc, Does.Contain("stackalloc Vector2[129]"));
            Assert.That(solverSrc, Does.Contain("Math.Clamp(islandMaxStories, 4, SkyscraperMaxWindStories)"));
            Assert.That(solverSrc, Does.Not.Contain("ap.NotchFlags == TimberJoineryKind.KeystoneLock"));

            // Uyuyan catlak sayacinin early return oncesinde oldugunu ve sure dolumunda sonsuz dongu yerine gercek cokme yaptigini dogrula
            string bridgeSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1RigidTimberBridge.cs"));
            int crackIdx = bridgeSrc.IndexOf("if (_hasWarningCrackPieces)", StringComparison.Ordinal);
            int sleepIdx = bridgeSrc.IndexOf("if (!_hasDynamicPieces)", crackIdx, StringComparison.Ordinal);
            Assert.That(crackIdx, Is.GreaterThan(0));
            Assert.That(sleepIdx, Is.GreaterThan(crackIdx), "_hasWarningCrackPieces sayaci if (!_hasDynamicPieces) oncesinde calismali!");
            Assert.That(bridgeSrc, Does.Contain("_pieceWarningCrackExpired[i] = 1;"));
            Assert.That(bridgeSrc, Does.Contain("if (_pieceWarningCrackExpired[i] != 0)"));
            Assert.That(bridgeSrc, Does.Contain("_pieces[i].State = RigidTimberState.DynamicActive;"));

            // Acik 10m zemin ruzgari (kapali kabin/parapet siperi ONCESI) beslendigini dogrula
            string playSrc = File.ReadAllText(Path.Combine(FindRepoRoot(), "Assets", "_Stratocraft", "Character", "Stage1InteractivePlayController.cs"));
            Assert.That(playSrc, Does.Contain("_currentPlayerAtmosphereCell.WindVelX"));
            Assert.That(playSrc, Does.Not.Contain("SetGroundWind10m(_currentPlayerLocalWind3D.SpeedMps"));
        }
    }
}
