#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R4.5 — Tum 5 Insaat Ekolunde (TimberFrame, LogCabinNotched, StoneMasonry, ReinforcedConcrete, SteelFrame)
    /// ve DeckLeaf Asili Kalma Korumasinda TimberStaticEquilibriumSolver.EvaluateDirtyIslandWithSnow Cokme Testleri.
    /// </summary>
    [TestFixture]
    public sealed class StructuralCollapseAllSchoolsTests
    {
        private static readonly Quaternion HorizontalAlongX =
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);

        private static readonly Quaternion HorizontalAlongZ =
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);

        private static void RemovePieceAndBreakBonds(
            Span<RigidStructurePiece> pieces,
            int pieceIndex,
            Span<CornerBond4Interface> bonds)
        {
            uint pieceId = pieces[pieceIndex].PieceId;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(bonds, pieceId);
            pieces[pieceIndex].State = RigidTimberState.DynamicActive;
            pieces[pieceIndex].IslandId = 0;
            pieces[pieceIndex].Position = new Vector3(0f, -9999f, 0f);
        }

        [Test]
        public void R45_01_TimberFrame_GroundPostsBroken_WakesUpperBeamsAndRoofIntoDynamicActive()
        {
            const int islandId = 4501;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..3: 4 zemin kose diregi (Flags = 2)
            var postNW = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.30f, new Vector3(-1.6f, 1.5f, -1.6f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var postNE = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.30f, new Vector3(1.6f, 1.5f, -1.6f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var postSW = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.30f, new Vector3(-1.6f, 1.5f, 1.6f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var postSE = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.0f, 0.30f, new Vector3(1.6f, 1.5f, 1.6f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            postNW.Flags |= 2;
            postNE.Flags |= 2;
            postSW.Flags |= 2;
            postSE.Flags |= 2;

            // 4..6: Ust yastik kirisleri + gergi kirisi (Flags = 0)
            var beamNorth = RigidStructurePiece.Create(5u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 3.4f, 0.28f, new Vector3(0f, 3.14f, -1.6f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.JoistPocket);
            var beamSouth = RigidStructurePiece.Create(6u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 3.4f, 0.28f, new Vector3(0f, 3.14f, 1.6f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.JoistPocket);
            var tieBeam = RigidStructurePiece.Create(7u, RigidTimberPieceKind.TieBeam, TimberWoodSpecies.Oak, 3.4f, 0.24f, new Vector3(0f, 3.20f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);

            // 7..10: Cati mertekleri, mahya ve cati kaplamasi (Flags = 0)
            var rafterWest = RigidStructurePiece.Create(8u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.4f, 0.20f, new Vector3(-0.8f, 3.95f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.75f), RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var rafterEast = RigidStructurePiece.Create(9u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.4f, 0.20f, new Vector3(0.8f, 3.95f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.75f), RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var ridge = RigidStructurePiece.Create(10u, RigidTimberPieceKind.RidgeBeam, TimberWoodSpecies.Oak, 3.4f, 0.22f, new Vector3(0f, 4.65f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var roofSheathing = RigidStructurePiece.Create(11u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine, 3.2f, 0.10f, new Vector3(0f, 4.10f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            roofSheathing.HalfExtents = new Vector3(1.5f, 0.05f, 1.6f);

            RigidStructurePiece[] pieces =
            {
                postNW, postNE, postSW, postSE,
                beamNorth, beamSouth, tieBeam,
                rafterWest, rafterEast, ridge, roofSheathing
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in pieces[0], in pieces[4], new Vector3(-1.6f, 3.0f, -1.6f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.JoistPocket),
                ReducedAemBondEvaluator.CreateInterface(2u, in pieces[1], in pieces[4], new Vector3(1.6f, 3.0f, -1.6f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.JoistPocket),
                ReducedAemBondEvaluator.CreateInterface(3u, in pieces[2], in pieces[5], new Vector3(-1.6f, 3.0f, 1.6f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.JoistPocket),
                ReducedAemBondEvaluator.CreateInterface(4u, in pieces[3], in pieces[5], new Vector3(1.6f, 3.0f, 1.6f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.JoistPocket),
                ReducedAemBondEvaluator.CreateInterface(5u, in pieces[4], in pieces[6], new Vector3(0f, 3.16f, -1.6f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(6u, in pieces[5], in pieces[6], new Vector3(0f, 3.16f, 1.6f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(7u, in pieces[4], in pieces[7], new Vector3(-1.5f, 3.25f, -1.2f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(8u, in pieces[5], in pieces[8], new Vector3(1.5f, 3.25f, 1.2f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(9u, in pieces[7], in pieces[9], new Vector3(-0.1f, 4.60f, -1.2f), Vector3.UnitY, 0.10f, 0.10f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(10u, in pieces[8], in pieces[9], new Vector3(0.1f, 4.60f, 1.2f), Vector3.UnitY, 0.10f, 0.10f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(11u, in pieces[7], in pieces[10], new Vector3(-0.9f, 4.05f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(12u, in pieces[8], in pieces[10], new Vector3(0.9f, 4.05f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 1L, roofSnowLoadKgPerSqM: 10f);
            Assert.That(wokenIntact, Is.EqualTo(0), "Intact TimberFrame structure must remain in StaticAnchored equilibrium.");

            // Tum zemin direklerini kir
            for (int p = 0; p < 4; p++)
            {
                RemovePieceAndBreakBonds(pieces, p, bonds);
            }

            int wokenCollapsed = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 2L, roofSnowLoadKgPerSqM: 10f);
            Assert.That(wokenCollapsed, Is.EqualTo(7), "All 7 upper beams and roof elements must wake on ground post removal.");
            for (int i = 4; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"TimberFrame upper piece #{pieces[i].PieceId} ({pieces[i].Kind}) failed to wake into DynamicActive.");
                Assert.That(pieces[i].InvMass, Is.GreaterThan(0f));
            }
        }

        [Test]
        public void R45_02_LogCabinNotched_GroundNotchWallLogsRemoved_WakesUpperLogCoursesAndRoof()
        {
            const int islandId = 4502;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..3: Zemin kertikli taban kutuk sirasi (Flags = 2)
            var gNorth = RigidStructurePiece.Create(201u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(0f, 0.15f, -1.5f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var gSouth = RigidStructurePiece.Create(202u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(0f, 0.15f, 1.5f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var gWest = RigidStructurePiece.Create(203u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(-1.5f, 0.30f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var gEast = RigidStructurePiece.Create(204u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(1.5f, 0.30f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            gNorth.Flags |= 2;
            gSouth.Flags |= 2;
            gWest.Flags |= 2;
            gEast.Flags |= 2;

            // 4..7: Orta sira kertikli duvar kutukleri (Flags = 0)
            var mNorth = RigidStructurePiece.Create(205u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(0f, 0.60f, -1.5f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var mSouth = RigidStructurePiece.Create(206u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(0f, 0.60f, 1.5f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var mWest = RigidStructurePiece.Create(207u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(-1.5f, 0.90f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var mEast = RigidStructurePiece.Create(208u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 3.4f, 0.30f, new Vector3(1.5f, 0.90f, 0f), HorizontalAlongZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);

            // 8..10: Ust cati mertekleri ve kaplama (Flags = 0)
            var rafterL = RigidStructurePiece.Create(209u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.2f, 0.20f, new Vector3(-0.75f, 1.55f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.70f), RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var rafterR = RigidStructurePiece.Create(210u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.2f, 0.20f, new Vector3(0.75f, 1.55f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.70f), RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            var roofDeck = RigidStructurePiece.Create(211u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine, 3.0f, 0.10f, new Vector3(0f, 1.70f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            roofDeck.HalfExtents = new Vector3(1.4f, 0.05f, 1.5f);

            RigidStructurePiece[] pieces =
            {
                gNorth, gSouth, gWest, gEast,
                mNorth, mSouth, mWest, mEast,
                rafterL, rafterR, roofDeck
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            CornerBond4Interface[] bonds =
            {
                // Orta X kutukleri her iki kosede zemin Z kutuklerine saddle-notch ile oturur
                ReducedAemBondEvaluator.CreateInterface(21u, in pieces[2], in pieces[4], new Vector3(-1.5f, 0.45f, -1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(22u, in pieces[3], in pieces[4], new Vector3(1.5f, 0.45f, -1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(23u, in pieces[2], in pieces[5], new Vector3(-1.5f, 0.45f, 1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(24u, in pieces[3], in pieces[5], new Vector3(1.5f, 0.45f, 1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                // Ust Z kutukleri her iki kosede orta X kutuklerine saddle-notch ile oturur
                ReducedAemBondEvaluator.CreateInterface(25u, in pieces[4], in pieces[6], new Vector3(-1.5f, 0.75f, -1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(26u, in pieces[5], in pieces[6], new Vector3(-1.5f, 0.75f, 1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(27u, in pieces[4], in pieces[7], new Vector3(1.5f, 0.75f, -1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(28u, in pieces[5], in pieces[7], new Vector3(1.5f, 0.75f, 1.5f), Vector3.UnitY, 0.15f, 0.15f, TimberJoineryKind.SaddleNotch),
                // Cati mertekleri ve kaplamasi
                ReducedAemBondEvaluator.CreateInterface(29u, in pieces[6], in pieces[8], new Vector3(-1.5f, 1.05f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(30u, in pieces[7], in pieces[9], new Vector3(1.5f, 1.05f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.SaddleNotch),
                ReducedAemBondEvaluator.CreateInterface(31u, in pieces[8], in pieces[10], new Vector3(-0.8f, 1.65f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(32u, in pieces[9], in pieces[10], new Vector3(0.8f, 1.65f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 1L, roofSnowLoadKgPerSqM: 0f);
            Assert.That(wokenIntact, Is.EqualTo(0), "Intact LogCabinNotched courses must stand.");

            // Zemin kutuk sirasinin tamamini sok/kir
            for (int g = 0; g < 4; g++)
            {
                RemovePieceAndBreakBonds(pieces, g, bonds);
            }

            int wokenCollapsed = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 2L, roofSnowLoadKgPerSqM: 0f);
            Assert.That(wokenCollapsed, Is.EqualTo(7), "All upper notched log courses and roof pieces must wake into DynamicActive.");
            for (int i = 4; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"LogCabinNotched upper piece #{pieces[i].PieceId} ({pieces[i].Kind}) failed to collapse.");
            }
        }

        [Test]
        public void R45_03_StoneMasonry_GroundCoursesAndPiersRemoved_WakesUpperStoneCoursesAndRoof()
        {
            const int islandId = 4503;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..1: Zemin tas ayaklar / alt kagir siralar (Flags = 2)
            var pierWest = RigidStructurePiece.Create(301u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.2f, 0.9f, new Vector3(-1.4f, 0.60f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            pierWest.HalfExtents = new Vector3(0.45f, 0.60f, 0.45f);
            pierWest.MassKg = 680f;
            pierWest.Flags |= 2;

            var pierEast = RigidStructurePiece.Create(302u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.2f, 0.9f, new Vector3(1.4f, 0.60f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            pierEast.HalfExtents = new Vector3(0.45f, 0.60f, 0.45f);
            pierEast.MassKg = 680f;
            pierEast.Flags |= 2;

            // 2..4: Ust tas siralar + tas lento (Flags = 0)
            var upperStoneWest = RigidStructurePiece.Create(303u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.2f, 0.9f, new Vector3(-1.4f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            upperStoneWest.HalfExtents = new Vector3(0.45f, 0.60f, 0.45f);
            upperStoneWest.MassKg = 640f;

            var upperStoneEast = RigidStructurePiece.Create(304u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 1.2f, 0.9f, new Vector3(1.4f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            upperStoneEast.HalfExtents = new Vector3(0.45f, 0.60f, 0.45f);
            upperStoneEast.MassKg = 640f;

            var stoneLintel = RigidStructurePiece.Create(305u, RigidTimberPieceKind.MasonryBlock, TimberWoodSpecies.Oak, 3.2f, 0.45f, new Vector3(0f, 2.65f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.MortarBonded);
            stoneLintel.HalfExtents = new Vector3(1.65f, 0.25f, 0.40f);
            stoneLintel.MassKg = 720f;

            // 5..7: Ahsap cati kirisi ve cati kaplamasi (Flags = 0)
            var roofBeam = RigidStructurePiece.Create(306u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 3.2f, 0.26f, new Vector3(0f, 3.05f, 0f), HorizontalAlongX, RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var rafter = RigidStructurePiece.Create(307u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.0f, 0.20f, new Vector3(0f, 3.55f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.55f), RigidTimberState.StaticAnchored, TimberJoineryKind.Pegged);
            var roofCover = RigidStructurePiece.Create(308u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine, 3.0f, 0.10f, new Vector3(0f, 3.45f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.IronNailed);
            roofCover.HalfExtents = new Vector3(1.45f, 0.05f, 0.80f);

            RigidStructurePiece[] pieces =
            {
                pierWest, pierEast,
                upperStoneWest, upperStoneEast, stoneLintel,
                roofBeam, rafter, roofCover
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(41u, in pieces[0], in pieces[2], new Vector3(-1.4f, 1.20f, 0f), Vector3.UnitY, 0.35f, 0.35f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(42u, in pieces[1], in pieces[3], new Vector3(1.4f, 1.20f, 0f), Vector3.UnitY, 0.35f, 0.35f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(43u, in pieces[2], in pieces[4], new Vector3(-1.4f, 2.40f, 0f), Vector3.UnitY, 0.30f, 0.30f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(44u, in pieces[3], in pieces[4], new Vector3(1.4f, 2.40f, 0f), Vector3.UnitY, 0.30f, 0.30f, TimberJoineryKind.MortarBonded),
                ReducedAemBondEvaluator.CreateInterface(45u, in pieces[2], in pieces[5], new Vector3(-1.4f, 2.92f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(46u, in pieces[3], in pieces[5], new Vector3(1.4f, 2.92f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(47u, in pieces[5], in pieces[6], new Vector3(0f, 3.18f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged),
                ReducedAemBondEvaluator.CreateInterface(48u, in pieces[5], in pieces[7], new Vector3(-1.2f, 3.20f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(49u, in pieces[5], in pieces[7], new Vector3(1.2f, 3.20f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            byte[] mats =
            {
                MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone,
                MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone, MaterialIdCatalog.CutAshlarStone,
                MaterialIdCatalog.OakWood, MaterialIdCatalog.OakWood, MaterialIdCatalog.WoodPlank
            };
            byte[] roles =
            {
                (byte)StructuralElementRole.StonePlinthFoundation, (byte)StructuralElementRole.StonePlinthFoundation,
                (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.AshlarMasonryWall, (byte)StructuralElementRole.StoneOrWoodLintel,
                (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam
            };
            byte[] mortars =
            {
                (byte)MortarType.Lime, (byte)MortarType.Lime,
                (byte)MortarType.Lime, (byte)MortarType.Lime, (byte)MortarType.Lime,
                (byte)MortarType.None, (byte)MortarType.None, (byte)MortarType.None
            };
            float[] cures = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
            byte[] tempFlags = new byte[pieces.Length];

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f,
                mats, roles, mortars, cures, tempFlags);
            Assert.That(wokenIntact, Is.EqualTo(0), "Intact StoneMasonry piers, lintel, and roof must stand.");

            // Zemin tas ayaklari kir
            RemovePieceAndBreakBonds(pieces, 0, bonds);
            RemovePieceAndBreakBonds(pieces, 1, bonds);

            int wokenCollapsed = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f,
                mats, roles, mortars, cures, tempFlags);
            Assert.That(wokenCollapsed, Is.EqualTo(6), "All 6 upper stone courses and roof pieces must collapse into DynamicActive.");
            for (int i = 2; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"StoneMasonry upper piece #{pieces[i].PieceId} failed to wake into DynamicActive.");
            }
        }

        [Test]
        public void R45_04A_ReinforcedConcrete_AllGroundColumnsRemoved_WakesUpperSlabColumnsBeamsAndRoof()
        {
            const int islandId = 4504;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..3: 4 dikey zemin betonarme kolonu (HalfExtents.Y = 1.50 >= 0.22 * 1.4, Flags = 2)
            Vector3 colHalf = new Vector3(0.22f, 1.50f, 0.22f);
            var gCol0 = RigidStructurePiece.Create(401u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(-2.4f, 1.50f, -2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            var gCol1 = RigidStructurePiece.Create(402u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(2.4f, 1.50f, -2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            var gCol2 = RigidStructurePiece.Create(403u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(-2.4f, 1.50f, 2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            var gCol3 = RigidStructurePiece.Create(404u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(2.4f, 1.50f, 2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            gCol0.HalfExtents = colHalf; gCol0.MassKg = 820f; gCol0.Flags |= 2;
            gCol1.HalfExtents = colHalf; gCol1.MassKg = 820f; gCol1.Flags |= 2;
            gCol2.HalfExtents = colHalf; gCol2.MassKg = 820f; gCol2.Flags |= 2;
            gCol3.HalfExtents = colHalf; gCol3.MassKg = 820f; gCol3.Flags |= 2;

            // 4..5: 1. kat betonarme kirisleri (Flags = 0)
            var rcBeamN = RigidStructurePiece.Create(405u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 5.2f, 0.40f, new Vector3(0f, 3.20f, -2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcBeamN.HalfExtents = new Vector3(2.60f, 0.20f, 0.22f);
            rcBeamN.MassKg = 540f;

            var rcBeamS = RigidStructurePiece.Create(406u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 5.2f, 0.40f, new Vector3(0f, 3.20f, 2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcBeamS.HalfExtents = new Vector3(2.60f, 0.20f, 0.22f);
            rcBeamS.MassKg = 540f;

            // 6: 1. kat yatay betonarme doseme tabliyesi (Flags = 0)
            var floorSlab = RigidStructurePiece.Create(407u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 5.2f, 0.24f, new Vector3(0f, 3.52f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            floorSlab.HalfExtents = new Vector3(2.60f, 0.12f, 2.60f);
            floorSlab.MassKg = 1600f;

            // 7..8: Ust kat kolonlari (Flags = 0) + 9: Teras cati tabliyesi (Flags = 0)
            var uCol0 = RigidStructurePiece.Create(408u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(-2.4f, 5.14f, -2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            uCol0.HalfExtents = colHalf; uCol0.MassKg = 780f;

            var uCol1 = RigidStructurePiece.Create(409u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(2.4f, 5.14f, 2.4f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            uCol1.HalfExtents = colHalf; uCol1.MassKg = 780f;

            var roofSlab = RigidStructurePiece.Create(410u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 5.2f, 0.24f, new Vector3(0f, 6.76f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            roofSlab.HalfExtents = new Vector3(2.60f, 0.12f, 2.60f);
            roofSlab.MassKg = 1400f;

            RigidStructurePiece[] pieces =
            {
                gCol0, gCol1, gCol2, gCol3,
                rcBeamN, rcBeamS, floorSlab,
                uCol0, uCol1, roofSlab
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(51u, in pieces[0], in pieces[4], new Vector3(-2.4f, 3.0f, -2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(52u, in pieces[1], in pieces[4], new Vector3(2.4f, 3.0f, -2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(53u, in pieces[2], in pieces[5], new Vector3(-2.4f, 3.0f, 2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(54u, in pieces[3], in pieces[5], new Vector3(2.4f, 3.0f, 2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(55u, in pieces[4], in pieces[6], new Vector3(0f, 3.40f, -2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(56u, in pieces[5], in pieces[6], new Vector3(0f, 3.40f, 2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(57u, in pieces[4], in pieces[7], new Vector3(-2.4f, 3.64f, -2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(58u, in pieces[5], in pieces[8], new Vector3(2.4f, 3.64f, 2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(59u, in pieces[7], in pieces[9], new Vector3(-2.4f, 6.64f, -2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(60u, in pieces[8], in pieces[9], new Vector3(2.4f, 6.64f, 2.4f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour)
            };

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f);
            Assert.That(wokenIntact, Is.EqualTo(0), "Intact 2-story ReinforcedConcrete frame must stand.");

            // Tum zemin kolonlarini kir
            for (int c = 0; c < 4; c++)
            {
                RemovePieceAndBreakBonds(pieces, c, bonds);
            }

            int wokenCollapsed = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenCollapsed, Is.EqualTo(6), "All upper floor beams, slab, upper columns, and roof slab must collapse.");
            for (int i = 4; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"ReinforcedConcrete upper element #{pieces[i].PieceId} failed to wake into DynamicActive.");
            }
        }

        [Test]
        public void R45_04B_ReinforcedConcrete_GroundRebarColumnCagesAloneCannotHoldUpperBuildingWhenConcreteShellRemoved()
        {
            const int islandId = 4505;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..1: Zemin temel pabuclari (ConcreteElement, Flags = 2 — SAGLAM KALIYOR!)
            var footingA = RigidStructurePiece.Create(421u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 1.2f, 1.2f, new Vector3(-2.0f, 0.20f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            footingA.HalfExtents = new Vector3(0.60f, 0.20f, 0.60f);
            footingA.MassKg = 500f;
            footingA.Flags |= 2;

            var footingB = RigidStructurePiece.Create(422u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 1.2f, 1.2f, new Vector3(2.0f, 0.20f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            footingB.HalfExtents = new Vector3(0.60f, 0.20f, 0.60f);
            footingB.MassKg = 500f;
            footingB.Flags |= 2;

            // 2..3: Zemin RebarColumnCage donatisi (Flags = 2 bile olsa ne kok olabilir ne de pabuctan ust kata BFS tasiyabilir!)
            var rebarA = RigidStructurePiece.Create(423u, RigidTimberPieceKind.RebarCage, TimberWoodSpecies.Oak, 2.8f, 0.28f, new Vector3(-2.0f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rebarA.HalfExtents = new Vector3(0.14f, 1.40f, 0.14f);
            rebarA.MassKg = 45f;
            rebarA.Flags |= 2;

            var rebarB = RigidStructurePiece.Create(424u, RigidTimberPieceKind.RebarCage, TimberWoodSpecies.Oak, 2.8f, 0.28f, new Vector3(2.0f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rebarB.HalfExtents = new Vector3(0.14f, 1.40f, 0.14f);
            rebarB.MassKg = 45f;
            rebarB.Flags |= 2;

            // 4..5: Zemin tasiyici beton kolon kabuklari (ConcreteElement, Flags = 2)
            var shellColA = RigidStructurePiece.Create(425u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 2.8f, 0.44f, new Vector3(-2.0f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            shellColA.HalfExtents = new Vector3(0.22f, 1.40f, 0.22f);
            shellColA.MassKg = 760f;
            shellColA.Flags |= 2;

            var shellColB = RigidStructurePiece.Create(426u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 2.8f, 0.44f, new Vector3(2.0f, 1.80f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            shellColB.HalfExtents = new Vector3(0.22f, 1.40f, 0.22f);
            shellColB.MassKg = 760f;
            shellColB.Flags |= 2;

            // 6..7: Ust kat betonarme doseme + ust kat kolonu (Flags = 0)
            var upperSlab = RigidStructurePiece.Create(427u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 4.6f, 0.24f, new Vector3(0f, 3.35f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            upperSlab.HalfExtents = new Vector3(2.30f, 0.12f, 1.50f);
            upperSlab.MassKg = 1350f;

            var upperCol = RigidStructurePiece.Create(428u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 2.6f, 0.40f, new Vector3(0f, 4.77f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            upperCol.HalfExtents = new Vector3(0.20f, 1.30f, 0.20f);
            upperCol.MassKg = 620f;

            RigidStructurePiece[] pieces =
            {
                footingA, footingB,
                rebarA, rebarB,
                shellColA, shellColB,
                upperSlab, upperCol
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            // Hem RebarCage hem ConcreteElement kabuk pabuclara ve ust tabliyeye bagli
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(71u, in pieces[0], in pieces[2], new Vector3(-2.0f, 0.40f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(72u, in pieces[1], in pieces[3], new Vector3(2.0f, 0.40f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(73u, in pieces[2], in pieces[6], new Vector3(-2.0f, 3.22f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(74u, in pieces[3], in pieces[6], new Vector3(2.0f, 3.22f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(75u, in pieces[0], in pieces[4], new Vector3(-2.0f, 0.40f, 0f), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(76u, in pieces[1], in pieces[5], new Vector3(2.0f, 0.40f, 0f), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(77u, in pieces[4], in pieces[6], new Vector3(-2.0f, 3.22f, 0f), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(78u, in pieces[5], in pieces[6], new Vector3(2.0f, 3.22f, 0f), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(79u, in pieces[6], in pieces[7], new Vector3(0f, 3.47f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour)
            };

            byte[] mats =
            {
                MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete,
                MaterialIdCatalog.SteelRebarMesh, MaterialIdCatalog.SteelRebarMesh,
                MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete,
                MaterialIdCatalog.CuredReinforcedConcrete, MaterialIdCatalog.CuredReinforcedConcrete
            };
            byte[] roles =
            {
                (byte)StructuralElementRole.StonePlinthFoundation, (byte)StructuralElementRole.StonePlinthFoundation,
                (byte)StructuralElementRole.RebarColumnCage, (byte)StructuralElementRole.RebarColumnCage,
                (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam,
                (byte)StructuralElementRole.TimberRingBeam, (byte)StructuralElementRole.TimberRingBeam
            };
            byte[] mortars =
            {
                (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete,
                (byte)MortarType.None, (byte)MortarType.None,
                (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete,
                (byte)MortarType.PortlandConcrete, (byte)MortarType.PortlandConcrete
            };
            float[] cures = { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f };
            byte[] tempFlags = new byte[pieces.Length];

            int wokenWithShell = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f,
                mats, roles, mortars, cures, tempFlags);
            Assert.That(wokenWithShell, Is.EqualTo(0), "Concrete column shells + rebar cages must hold upper structure.");

            // YALNIZCA beton kolon kabuklarini kir; temel pabuclari ve RebarColumnCage donatilari yerinde kalsin!
            RemovePieceAndBreakBonds(pieces, 4, bonds);
            RemovePieceAndBreakBonds(pieces, 5, bonds);

            int wokenBareRebar = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f,
                mats, roles, mortars, cures, tempFlags);
            Assert.That(wokenBareRebar, Is.GreaterThanOrEqualTo(2),
                "Bare RebarColumnCage at ground level must NOT hold upper concrete floors up alone.");
            Assert.That(pieces[6].State, Is.EqualTo(RigidTimberState.DynamicActive), "Upper concrete slab must collapse when concrete column shell is removed.");
            Assert.That(pieces[7].State, Is.EqualTo(RigidTimberState.DynamicActive), "Upper column must collapse when concrete column shell is removed.");
        }

        [Test]
        public void R45_04C_ReinforcedConcrete_RemovingCornerColumns_TriggersCoMOverturnCollapse()
        {
            const int islandId = 4506;
            var solver = new TimberStaticEquilibriumSolver();

            // 4 zemin betonarme kose kolonu (Flags = 2, HalfExtents.Y = 1.60 >= 0.24 * 1.4) + 9 ust kat elemani (toplam 13 parca, maxY - minY = 6.2m >= 4.5m)
            var pieces = new RigidStructurePiece[13];
            Vector2[] corners =
            {
                new Vector2(-3.0f, -3.0f),
                new Vector2(3.0f, -3.0f),
                new Vector2(3.0f, 3.0f),
                new Vector2(-3.0f, 3.0f)
            };

            for (int c = 0; c < 4; c++)
            {
                var col = RigidStructurePiece.Create(
                    (uint)(450 + c),
                    RigidTimberPieceKind.ConcreteElement,
                    TimberWoodSpecies.Oak,
                    3.2f,
                    0.48f,
                    new Vector3(corners[c].X, 1.60f, corners[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.ConcreteMonolithicPour);
                col.HalfExtents = new Vector3(0.24f, 1.60f, 0.24f);
                col.MassKg = 900f;
                col.Flags |= 2;
                pieces[c] = col;
            }

            // 4: 1. kat ana monolitik cerceve tabliyesi (Flags = 0)
            var slab1 = RigidStructurePiece.Create(454u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 6.2f, 0.30f, new Vector3(0f, 3.35f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            slab1.HalfExtents = new Vector3(3.10f, 0.15f, 3.10f);
            slab1.MassKg = 2400f;
            pieces[4] = slab1;

            // 5..8: 2. kat betonarme kolonlari (Flags = 0)
            for (int c = 0; c < 4; c++)
            {
                var uCol = RigidStructurePiece.Create(
                    (uint)(455 + c),
                    RigidTimberPieceKind.ConcreteElement,
                    TimberWoodSpecies.Oak,
                    3.0f,
                    0.44f,
                    new Vector3(corners[c].X, 5.00f, corners[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.ConcreteMonolithicPour);
                uCol.HalfExtents = new Vector3(0.22f, 1.50f, 0.22f);
                uCol.MassKg = 800f;
                pieces[5 + c] = uCol;
            }

            // 9..12: 2. kat kirisleri ve 3. kat cati parapet/teras kutleleri (Flags = 0, Y = 6.65..7.80 -> maxY - minY >= 4.5m)
            for (int k = 0; k < 4; k++)
            {
                var topElem = RigidStructurePiece.Create(
                    (uint)(459 + k),
                    RigidTimberPieceKind.ConcreteElement,
                    TimberWoodSpecies.Oak,
                    6.0f,
                    0.36f,
                    new Vector3(0f, 6.65f + (k * 0.38f), 0f),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.ConcreteMonolithicPour);
                topElem.HalfExtents = new Vector3(3.00f, 0.16f, 3.00f);
                topElem.MassKg = 1500f;
                pieces[9 + k] = topElem;
            }

            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            var bonds = new CornerBond4Interface[16];
            int bi = 0;
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(100 + bi), in pieces[c], in pieces[4], new Vector3(corners[c].X, 3.20f, corners[c].Y), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(100 + bi), in pieces[4], in pieces[5 + c], new Vector3(corners[c].X, 3.50f, corners[c].Y), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(100 + bi), in pieces[5 + c], in pieces[9], new Vector3(corners[c].X, 6.50f, corners[c].Y), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            for (int k = 0; k < 3; k++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(100 + bi), in pieces[9 + k], in pieces[10 + k], new Vector3(0f, 6.80f + (k * 0.38f), 0f), Vector3.UnitY, 0.24f, 0.24f, TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(100 + bi), in pieces[5], in pieces[10], new Vector3(corners[0].X, 6.50f, corners[0].Y), Vector3.UnitY, 0.22f, 0.22f, TimberJoineryKind.ConcreteMonolithicPour);

            int wokenAllFour = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f);
            Assert.That(wokenAllFour, Is.EqualTo(0), "4-corner anchored multi-story ReinforcedConcrete building must stand.");

            // 1 kose kolonunu (-3, +3 -> index 3) kir: CoM (0,0) kalan 3 kolonun diyagonal sinirina duser ve kesilen koseye devrilir!
            RemovePieceAndBreakBonds(pieces, 3, bonds);

            int wokenOverturn = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenOverturn, Is.EqualTo(12), "Removing 1 corner concrete column must overturn all 12 remaining pieces.");
            for (int i = 0; i < pieces.Length; i++)
            {
                if (i == 3) continue;
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"RC piece #{pieces[i].PieceId} should wake during CoM overturn.");
            }
            // Kesilen (-X, +Z) kosesine dogru devrilme hizi uretilmeli
            Assert.That(pieces[12].LinearVelocity.X, Is.LessThan(0f));
            Assert.That(pieces[12].LinearVelocity.Z, Is.GreaterThan(0f));
        }

        [Test]
        public void R45_05A_SteelFrame_GroundSteelColumnsRemoved_WakesUpperSteelDeckAndSteelBeamsColumns()
        {
            const int islandId = 4507;
            var solver = new TimberStaticEquilibriumSolver();

            // 0..3: 4 dikey zemin SteelHBeam kolonu (HalfExtents.Y = 1.60 >= 0.18 * 1.4, Flags = 2)
            Vector3 hColHalf = new Vector3(0.18f, 1.60f, 0.18f);
            var sCol0 = RigidStructurePiece.Create(501u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.36f, new Vector3(-3.0f, 1.60f, -3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            var sCol1 = RigidStructurePiece.Create(502u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.36f, new Vector3(3.0f, 1.60f, -3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            var sCol2 = RigidStructurePiece.Create(503u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.36f, new Vector3(-3.0f, 1.60f, 3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            var sCol3 = RigidStructurePiece.Create(504u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.36f, new Vector3(3.0f, 1.60f, 3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            sCol0.HalfExtents = hColHalf; sCol0.MassKg = 440f; sCol0.Flags |= 2;
            sCol1.HalfExtents = hColHalf; sCol1.MassKg = 440f; sCol1.Flags |= 2;
            sCol2.HalfExtents = hColHalf; sCol2.MassKg = 440f; sCol2.Flags |= 2;
            sCol3.HalfExtents = hColHalf; sCol3.MassKg = 440f; sCol3.Flags |= 2;

            // 4..5: 1. kat yatay SteelHBeam kirisleri (Flags = 0)
            var girderN = RigidStructurePiece.Create(505u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 6.2f, 0.32f, new Vector3(0f, 3.36f, -3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            girderN.HalfExtents = new Vector3(3.10f, 0.16f, 0.16f);
            girderN.MassKg = 350f;

            var girderS = RigidStructurePiece.Create(506u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 6.2f, 0.32f, new Vector3(0f, 3.36f, 3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            girderS.HalfExtents = new Vector3(3.10f, 0.16f, 0.16f);
            girderS.MassKg = 350f;

            // 6: 1. kat SteelDeck (Flags = 0)
            var deck1 = RigidStructurePiece.Create(507u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 6.2f, 0.08f, new Vector3(0f, 3.58f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            deck1.HalfExtents = new Vector3(3.10f, 0.04f, 3.10f);
            deck1.MassKg = 290f;

            // 7..8: Ust kat dikey SteelHBeam kolonlari (Flags = 0) + 9: Ust cati kirisi + 10: Cati SteelDeck (Flags = 0)
            var uSteelColA = RigidStructurePiece.Create(508u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.0f, 0.36f, new Vector3(-3.0f, 5.02f, -3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            uSteelColA.HalfExtents = new Vector3(0.18f, 1.50f, 0.18f);
            uSteelColA.MassKg = 400f;

            var uSteelColB = RigidStructurePiece.Create(509u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.0f, 0.36f, new Vector3(3.0f, 5.02f, 3.0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            uSteelColB.HalfExtents = new Vector3(0.18f, 1.50f, 0.18f);
            uSteelColB.MassKg = 400f;

            var roofGirder = RigidStructurePiece.Create(510u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 8.5f, 0.32f, new Vector3(0f, 6.68f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            roofGirder.HalfExtents = new Vector3(3.10f, 0.16f, 3.10f);
            roofGirder.MassKg = 380f;

            var roofDeck = RigidStructurePiece.Create(511u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 6.2f, 0.08f, new Vector3(0f, 6.90f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            roofDeck.HalfExtents = new Vector3(3.10f, 0.04f, 3.10f);
            roofDeck.MassKg = 280f;

            RigidStructurePiece[] pieces =
            {
                sCol0, sCol1, sCol2, sCol3,
                girderN, girderS, deck1,
                uSteelColA, uSteelColB, roofGirder, roofDeck
            };
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(201u, in pieces[0], in pieces[4], new Vector3(-3.0f, 3.20f, -3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(202u, in pieces[1], in pieces[4], new Vector3(3.0f, 3.20f, -3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(203u, in pieces[2], in pieces[5], new Vector3(-3.0f, 3.20f, 3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(204u, in pieces[3], in pieces[5], new Vector3(3.0f, 3.20f, 3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(205u, in pieces[4], in pieces[6], new Vector3(0f, 3.54f, -3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(206u, in pieces[5], in pieces[6], new Vector3(0f, 3.54f, 3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(207u, in pieces[4], in pieces[7], new Vector3(-3.0f, 3.52f, -3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(208u, in pieces[5], in pieces[8], new Vector3(3.0f, 3.52f, 3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(209u, in pieces[7], in pieces[9], new Vector3(-3.0f, 6.52f, -3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(210u, in pieces[8], in pieces[9], new Vector3(3.0f, 6.52f, 3.0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(211u, in pieces[9], in pieces[10], new Vector3(0f, 6.86f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt)
            };

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f);
            Assert.That(wokenIntact, Is.EqualTo(0), "Intact 2-story SteelFrame must stand.");

            // Tum zemin celik kolonlarini sok
            for (int c = 0; c < 4; c++)
            {
                RemovePieceAndBreakBonds(pieces, c, bonds);
            }

            int wokenCollapsed = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenCollapsed, Is.EqualTo(7), "All 7 upper SteelDeck panels, SteelHBeam girders, and upper steel columns must collapse.");
            for (int i = 4; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"SteelFrame upper piece #{pieces[i].PieceId} ({pieces[i].Kind}) failed to wake into DynamicActive.");
            }
        }

        [Test]
        public void R45_05B_SteelFrame_RemovingCornerSteelColumns_TriggersCoMOverturnCollapse()
        {
            const int islandId = 4508;
            var solver = new TimberStaticEquilibriumSolver();

            // 4 zemin dikey SteelHBeam kolonu (Flags = 2) + 8 ust yapi celik kiris/kolon/deck elemani (toplam 12 parca, yukseklik farki >= 5.5m)
            var pieces = new RigidStructurePiece[12];
            Vector2[] corners =
            {
                new Vector2(-3.2f, -3.2f),
                new Vector2(3.2f, -3.2f),
                new Vector2(3.2f, 3.2f),
                new Vector2(-3.2f, 3.2f)
            };

            for (int c = 0; c < 4; c++)
            {
                var col = RigidStructurePiece.Create(
                    (uint)(550 + c),
                    RigidTimberPieceKind.SteelHBeam,
                    TimberWoodSpecies.Ironwood,
                    3.2f,
                    0.36f,
                    new Vector3(corners[c].X, 1.60f, corners[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.SteelTorqueBolt);
                col.HalfExtents = new Vector3(0.18f, 1.60f, 0.18f);
                col.MassKg = 450f;
                col.Flags |= 2;
                pieces[c] = col;
            }

            // 4: 1. kat ana celik cerceve izgara kirisi (Flags = 0)
            var ringGirder1 = RigidStructurePiece.Create(554u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 6.6f, 0.32f, new Vector3(0f, 3.36f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            ringGirder1.HalfExtents = new Vector3(3.30f, 0.16f, 3.30f);
            ringGirder1.MassKg = 680f;
            pieces[4] = ringGirder1;

            // 5: 1. kat SteelDeck (Flags = 0)
            var deck1 = RigidStructurePiece.Create(555u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 6.4f, 0.08f, new Vector3(0f, 3.58f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            deck1.HalfExtents = new Vector3(3.20f, 0.04f, 3.20f);
            deck1.MassKg = 340f;
            pieces[5] = deck1;

            // 6..9: 2. kat celik kolonlar (Flags = 0)
            for (int c = 0; c < 4; c++)
            {
                var uCol = RigidStructurePiece.Create(
                    (uint)(556 + c),
                    RigidTimberPieceKind.SteelHBeam,
                    TimberWoodSpecies.Ironwood,
                    3.2f,
                    0.34f,
                    new Vector3(corners[c].X, 5.12f, corners[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.SteelTorqueBolt);
                uCol.HalfExtents = new Vector3(0.17f, 1.60f, 0.17f);
                uCol.MassKg = 420f;
                pieces[6 + c] = uCol;
            }

            // 10..11: Cati celik kirisi ve cati SteelDeck (Y = 6.88..7.12 -> maxY - minY = 5.52m >= 4.5m)
            var roofRing = RigidStructurePiece.Create(560u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 6.6f, 0.32f, new Vector3(0f, 6.88f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            roofRing.HalfExtents = new Vector3(3.30f, 0.16f, 3.30f);
            roofRing.MassKg = 680f;
            pieces[10] = roofRing;

            var roofDeck = RigidStructurePiece.Create(561u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 6.4f, 0.08f, new Vector3(0f, 7.12f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            roofDeck.HalfExtents = new Vector3(3.20f, 0.04f, 3.20f);
            roofDeck.MassKg = 340f;
            pieces[11] = roofDeck;

            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = islandId;

            var bonds = new CornerBond4Interface[14];
            int bi = 0;
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(250 + bi), in pieces[c], in pieces[4], new Vector3(corners[c].X, 3.20f, corners[c].Y), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt);
                bi++;
            }
            bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(250 + bi), in pieces[4], in pieces[5], new Vector3(0f, 3.54f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.SteelTorqueBolt);
            bi++;
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(250 + bi), in pieces[4], in pieces[6 + c], new Vector3(corners[c].X, 3.52f, corners[c].Y), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt);
                bi++;
            }
            for (int c = 0; c < 4; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(250 + bi), in pieces[6 + c], in pieces[10], new Vector3(corners[c].X, 6.72f, corners[c].Y), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt);
                bi++;
            }
            bonds[bi] = ReducedAemBondEvaluator.CreateInterface((uint)(250 + bi), in pieces[10], in pieces[11], new Vector3(0f, 7.06f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.SteelTorqueBolt);

            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f);
            Assert.That(wokenIntact, Is.EqualTo(0), "4-corner anchored multi-story SteelFrame must stand.");

            // (+3.2, +3.2 -> index 2) kose celik kolonunu sok -> CoM devrilmesi tetiklenmeli!
            RemovePieceAndBreakBonds(pieces, 2, bonds);

            int wokenOverturn = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenOverturn, Is.EqualTo(11), "Removing corner steel column must trigger CoM overturn across all 11 remaining pieces.");
            for (int i = 0; i < pieces.Length; i++)
            {
                if (i == 2) continue;
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"SteelFrame piece #{pieces[i].PieceId} failed to wake during CoM overturn.");
            }
            // Kesilen (+X, +Z) kosesine dogru devrilme hizi uretilmeli
            Assert.That(pieces[11].LinearVelocity.X, Is.GreaterThan(0f));
            Assert.That(pieces[11].LinearVelocity.Z, Is.GreaterThan(0f));
        }

        [Test]
        public void R45_06_DeckLeafAntiHang_UpperSteelDeckOrHorizontalConcreteSlabCannotSuspendBeamBeneathIt()
        {
            var solver = new TimberStaticEquilibriumSolver();

            // --- Bolum A: SteelDeck asla kendisinin altindaki desteksiz kirisi yukaridan asili tutamaz ---
            const int steelIsland = 4509;
            var colLeft = RigidStructurePiece.Create(601u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.0f, 0.36f, new Vector3(-2.0f, 1.50f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            colLeft.HalfExtents = new Vector3(0.18f, 1.50f, 0.18f); colLeft.MassKg = 420f; colLeft.Flags |= 2;

            var colRight = RigidStructurePiece.Create(602u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.0f, 0.36f, new Vector3(2.0f, 1.50f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            colRight.HalfExtents = new Vector3(0.18f, 1.50f, 0.18f); colRight.MassKg = 420f; colRight.Flags |= 2;

            var girderLeft = RigidStructurePiece.Create(603u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.32f, new Vector3(-2.0f, 3.16f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            girderLeft.HalfExtents = new Vector3(0.16f, 0.16f, 1.60f); girderLeft.MassKg = 280f;

            var girderRight = RigidStructurePiece.Create(604u, RigidTimberPieceKind.SteelHBeam, TimberWoodSpecies.Ironwood, 3.2f, 0.32f, new Vector3(2.0f, 3.16f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            girderRight.HalfExtents = new Vector3(0.16f, 0.16f, 1.60f); girderRight.MassKg = 280f;

            var upperSteelDeck = RigidStructurePiece.Create(605u, RigidTimberPieceKind.SteelDeck, TimberWoodSpecies.Ironwood, 4.4f, 0.08f, new Vector3(0f, 3.40f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.SteelTorqueBolt);
            upperSteelDeck.HalfExtents = new Vector3(2.20f, 0.04f, 1.60f); upperSteelDeck.MassKg = 240f;
            upperSteelDeck.Flags |= 2; // Yanlislikla Flags=2 verilmis olsa bile SteelDeck yer ankraji alamaz!

            RigidStructurePiece[] steelPieces = { colLeft, colRight, girderLeft, girderRight, upperSteelDeck };
            for (int i = 0; i < steelPieces.Length; i++) steelPieces[i].IslandId = steelIsland;

            CornerBond4Interface[] steelBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(301u, in steelPieces[0], in steelPieces[2], new Vector3(-2.0f, 3.00f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(302u, in steelPieces[1], in steelPieces[3], new Vector3(2.0f, 3.00f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(303u, in steelPieces[2], in steelPieces[4], new Vector3(-2.0f, 3.34f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt),
                ReducedAemBondEvaluator.CreateInterface(304u, in steelPieces[3], in steelPieces[4], new Vector3(2.0f, 3.34f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SteelTorqueBolt)
            };

            Assert.That(
                solver.EvaluateDirtyIslandWithSnow(steelIsland, steelPieces, Span<SoilEmbedProfile>.Empty, steelBonds, Vector3.Zero, 1L, 0f),
                Is.EqualTo(0));

            // Sag kolonu sok -> sag kiris (Y=3.16 < Y_deck=3.40 - 0.08) ustteki SteelDeck'ten asili KALAMAZ!
            RemovePieceAndBreakBonds(steelPieces, 1, steelBonds);
            int wokenRightBeam = solver.EvaluateDirtyIslandWithSnow(
                steelIsland, steelPieces, Span<SoilEmbedProfile>.Empty, steelBonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenRightBeam, Is.GreaterThanOrEqualTo(1));
            Assert.That(steelPieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive),
                "Unsupported beam beneath SteelDeck must NOT hang suspended from SteelDeck.");

            // Sol kolonu da sok (sifir zemin destegi) -> hem sol kiris hem SteelDeck duser!
            RemovePieceAndBreakBonds(steelPieces, 0, steelBonds);
            int wokenZeroGroundSteel = solver.EvaluateDirtyIslandWithSnow(
                steelIsland, steelPieces, Span<SoilEmbedProfile>.Empty, steelBonds, Vector3.Zero, 3L, 0f);
            Assert.That(wokenZeroGroundSteel, Is.GreaterThanOrEqualTo(2));
            Assert.That(steelPieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(steelPieces[4].State, Is.EqualTo(RigidTimberState.DynamicActive),
                "SteelDeck with zero ground support below must collapse even if Flags=2 was set.");

            // --- Bolum B: Yatay ConcreteElement doseme (Flags=0) altindaki desteksiz kirisi yukaridan asili tutamaz ---
            const int rcIsland = 4510;
            var rcColL = RigidStructurePiece.Create(611u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(-2.0f, 1.50f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcColL.HalfExtents = new Vector3(0.22f, 1.50f, 0.22f); rcColL.MassKg = 800f; rcColL.Flags |= 2;

            var rcColR = RigidStructurePiece.Create(612u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.0f, 0.44f, new Vector3(2.0f, 1.50f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcColR.HalfExtents = new Vector3(0.22f, 1.50f, 0.22f); rcColR.MassKg = 800f; rcColR.Flags |= 2;

            var rcBeamL = RigidStructurePiece.Create(613u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.2f, 0.40f, new Vector3(-2.0f, 3.20f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcBeamL.HalfExtents = new Vector3(0.22f, 0.20f, 1.60f); rcBeamL.MassKg = 480f;

            var rcBeamR = RigidStructurePiece.Create(614u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 3.2f, 0.40f, new Vector3(2.0f, 3.20f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rcBeamR.HalfExtents = new Vector3(0.22f, 0.20f, 1.60f); rcBeamR.MassKg = 480f;

            var horizConcreteSlab = RigidStructurePiece.Create(615u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak, 4.4f, 0.24f, new Vector3(0f, 3.52f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            horizConcreteSlab.HalfExtents = new Vector3(2.20f, 0.12f, 1.60f); // HalfExtents.Y (0.12) <= Min(2.20, 1.60) * 0.45 (0.72) -> DeckLeaf!
            horizConcreteSlab.MassKg = 1300f;

            RigidStructurePiece[] rcPieces = { rcColL, rcColR, rcBeamL, rcBeamR, horizConcreteSlab };
            for (int i = 0; i < rcPieces.Length; i++) rcPieces[i].IslandId = rcIsland;

            CornerBond4Interface[] rcBonds =
            {
                ReducedAemBondEvaluator.CreateInterface(311u, in rcPieces[0], in rcPieces[2], new Vector3(-2.0f, 3.00f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(312u, in rcPieces[1], in rcPieces[3], new Vector3(2.0f, 3.00f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(313u, in rcPieces[2], in rcPieces[4], new Vector3(-2.0f, 3.40f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour),
                ReducedAemBondEvaluator.CreateInterface(314u, in rcPieces[3], in rcPieces[4], new Vector3(2.0f, 3.40f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.ConcreteMonolithicPour)
            };

            Assert.That(
                solver.EvaluateDirtyIslandWithSnow(rcIsland, rcPieces, Span<SoilEmbedProfile>.Empty, rcBonds, Vector3.Zero, 1L, 0f),
                Is.EqualTo(0));

            // Sag kolonu sok -> sag kiris (Y=3.20 < Y_slab=3.52 - 0.08) yatay beton dosemeden asili KALAMAZ!
            RemovePieceAndBreakBonds(rcPieces, 1, rcBonds);
            int wokenRightConcreteBeam = solver.EvaluateDirtyIslandWithSnow(
                rcIsland, rcPieces, Span<SoilEmbedProfile>.Empty, rcBonds, Vector3.Zero, 2L, 0f);
            Assert.That(wokenRightConcreteBeam, Is.GreaterThanOrEqualTo(1));
            Assert.That(rcPieces[3].State, Is.EqualTo(RigidTimberState.DynamicActive),
                "Unsupported beam beneath horizontal ConcreteElement slab must NOT hang suspended.");

            // Sol kolonu da sok (sifir zemin destegi) -> hem sol kiris hem yatay beton doseme duser!
            RemovePieceAndBreakBonds(rcPieces, 0, rcBonds);
            int wokenZeroGroundRc = solver.EvaluateDirtyIslandWithSnow(
                rcIsland, rcPieces, Span<SoilEmbedProfile>.Empty, rcBonds, Vector3.Zero, 3L, 0f);
            Assert.That(wokenZeroGroundRc, Is.GreaterThanOrEqualTo(2));
            Assert.That(rcPieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(rcPieces[4].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }
    }
}
