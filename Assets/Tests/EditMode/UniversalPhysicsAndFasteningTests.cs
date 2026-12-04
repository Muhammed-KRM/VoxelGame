#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class UniversalPhysicsAndFasteningTests
    {
        private sealed class FlatGroundSoilSampler : IVoxelSoilSampler
        {
            private readonly float _groundY;

            public FlatGroundSoilSampler(float groundY = 0f)
            {
                _groundY = groundY;
            }

            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                if (worldY <= _groundY)
                {
                    materialId = MaterialIdCatalog.Dirt;
                    return true;
                }
                materialId = MaterialIdCatalog.Air;
                return false;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                surfaceY = _groundY;
                materialId = MaterialIdCatalog.Dirt;
                return true;
            }
        }

        [Test]
        public void T_F01_ObbVsObb_AlignedAndRotated_DetectsExactPenetrationAndNormal()
        {
            // 0 deg eksen hizali ust uste kutular
            var a0 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 1.05f, 0f), Quaternion.Identity, new Vector3(1.0f, 0.2f, 1.0f));
            var b0 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 0.90f, 0f), Quaternion.Identity, new Vector3(1.0f, 0.2f, 1.0f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsObb(in a0, in b0, out float pen0, out Vector3 n0), Is.True);
            Assert.That(pen0, Is.EqualTo(0.05f).Within(1e-4f));
            Assert.That(n0.Y, Is.GreaterThan(0.99f)); // B -> A (+Y)

            // 37 deg dondurulmus ust uste kutular
            Quaternion rot37 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 37f * MathF.PI / 180f);
            var a37 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 1.04f, 0f), rot37, new Vector3(2.2f, 0.1f, 0.24f));
            var b37 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 0.96f, 0f), Quaternion.Identity, new Vector3(1.0f, 0.1f, 1.0f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsObb(in a37, in b37, out float pen37, out Vector3 n37), Is.True);
            Assert.That(pen37, Is.EqualTo(0.02f).Within(1e-4f));
            Assert.That(n37.Y, Is.GreaterThan(0.99f));

            // 90 deg dikey kesismis kirisler
            Quaternion rot90Z = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            var a90 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0.45f, 0f, 0f), rot90Z, new Vector3(0.2f, 1.0f, 0.2f));
            var b90 = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 0f, 0f), Quaternion.Identity, new Vector3(0.2f, 1.0f, 0.2f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsObb(in a90, in b90, out float pen90, out Vector3 n90), Is.True);
            Assert.That(pen90, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(n90.X, Is.GreaterThan(0.99f)); // B -> A (+X)
        }

        [Test]
        public void T_F02_ObbVsObb_NonIntersectingEdgeProximity_ReturnsFalse()
        {
            // AABB'leri ortusen ama 45 deg dondurulmus olduklari icin gercekte ayrilan iki kutu
            Quaternion rot45 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.25f);
            float halfDiag = MathF.Sqrt(2f) * 0.5f; // ~0.7071
            var a = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 0f, 0f), rot45, new Vector3(1.0f, 0.4f, 1.0f));
            var b = OrientedBox3D.FromPositionRotationSize(
                new Vector3(halfDiag * 2f + 0.03f, 0f, 0f), rot45, new Vector3(1.0f, 0.4f, 1.0f));

            bool hit = UniversalCollisionAndSupportSolver.TryTestObbVsObb(in a, in b, out float pen, out _);
            Assert.That(hit, Is.False);
            Assert.That(pen, Is.EqualTo(0f));

            // 37 deg dondurulmus uzun kalaslar yaklasik paralel ayrilma
            Quaternion rot37 = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 37f * MathF.PI / 180f);
            Vector3 normal37 = Vector3.Transform(Vector3.UnitZ, rot37);
            var c = OrientedBox3D.FromPositionRotationSize(
                Vector3.Zero, rot37, new Vector3(2.2f, 0.045f, 0.24f));
            var d = OrientedBox3D.FromPositionRotationSize(
                normal37 * 0.26f, rot37, new Vector3(2.2f, 0.045f, 0.24f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsObb(in c, in d, out _, out _), Is.False);
        }

        [Test]
        public void T_F03_ObbVsCylinder_InclinedRafterHitAndMiss()
        {
            // 35 deg egimli silindir mertek (yerel Y ekseni uzunluk ekseni)
            float angle35 = 35f * MathF.PI / 180f;
            Quaternion rafterRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(MathF.PI * 0.5f - angle35));
            var rafter = new FiniteCylinder3D(
                center: new Vector3(0f, 2.0f, 0f),
                unitAxis: Vector3.Transform(Vector3.UnitY, rafterRot),
                halfLength: 1.5f,
                radius: 0.09f);

            // Egime dik ust normal: (-sin 35, cos 35, 0) veya (+sin 35, cos 35, 0)
            Vector3 slopeNormal = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, rafter.UnitAxis));
            if (slopeNormal.Y < 0f) slopeNormal = -slopeNormal;

            Quaternion plankRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Asin(Math.Clamp(-slopeNormal.X, -1f, 1f)));
            // Mertege 0.015m gomulu kalas (radius 0.09 + plank halfThickness 0.0225 = 0.1125; mesafe 0.0975 -> pen 0.015)
            var hitPlank = OrientedBox3D.FromPositionRotationSize(
                rafter.Center + slopeNormal * 0.0975f,
                plankRot,
                new Vector3(0.24f, 0.045f, 2.20f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(
                in hitPlank, in rafter, out float penHit, out Vector3 nHit, out _), Is.True);
            Assert.That(penHit, Is.EqualTo(0.015f).Within(0.002f));
            Assert.That(Vector3.Dot(nHit, slopeNormal), Is.GreaterThan(0.95f));

            // 0.05m boslukla ustte duran kalas -> MISS
            var missPlank = OrientedBox3D.FromPositionRotationSize(
                rafter.Center + slopeNormal * 0.16f,
                plankRot,
                new Vector3(0.24f, 0.045f, 2.20f));

            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(
                in missPlank, in rafter, out _, out _), Is.False);

            // Dikey silindir ust kapaginin 0.02m ustunde (duz kapak disi) -> MISS (kapsul degil sonlu silindir)
            var post = new FiniteCylinder3D(new Vector3(0f, 1.0f, 0f), Vector3.UnitY, halfLength: 1.0f, radius: 0.15f);
            var abovePost = OrientedBox3D.FromPositionRotationSize(
                new Vector3(0f, 2.045f, 0f), Quaternion.Identity, new Vector3(0.4f, 0.045f, 0.4f));
            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsCylinder(
                in abovePost, in post, out _, out _), Is.False);
        }

        [Test]
        public void T_F04_ObbVsVoxelChecker_DetectsSolidFloorAndSkipsAir()
        {
            VoxelSolidPredicate floorAtY9 = (_, wy, _) => wy <= 9;

            var touchingBox = OrientedBox3D.FromPositionRotationSize(
                new Vector3(2.5f, 10.01f, 2.5f), Quaternion.Identity, new Vector3(2.2f, 0.045f, 0.24f));
            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsVoxelChecker(
                in touchingBox, floorAtY9, out float pen, out Vector3 normal, skinMeters: 0.001f), Is.True);
            Assert.That(pen, Is.GreaterThan(0.01f));
            Assert.That(normal.Y, Is.GreaterThan(0.99f));

            var floatingBox = OrientedBox3D.FromPositionRotationSize(
                new Vector3(2.5f, 10.10f, 2.5f), Quaternion.Identity, new Vector3(2.2f, 0.045f, 0.24f));
            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsVoxelChecker(
                in floatingBox, floorAtY9, out _, out _, skinMeters: 0.001f), Is.False);
        }

        [Test]
        public void T_F05_EvaluateUnfastenedStability_BalancedFlatPlank_ReturnsRestingStable()
        {
            var ground = new FlatGroundSoilSampler(0f);
            var plank = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(0f, 0.0225f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.RestingUnfastened);
            plank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            int count = UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                in plank, ReadOnlySpan<RigidStructurePiece>.Empty, -1, ground, out ContactManifold4 manifold);
            Assert.That(count, Is.EqualTo(4));

            UnfastenedStabilityResult res = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                plank.Position, plank.MassKg, in manifold, plank.EffectiveFrictionMu);
            Assert.That(res.Outcome, Is.EqualTo(UnfastenedOutcome.RestingStable));
            Assert.That(res.SignedStabilityMarginMeters, Is.GreaterThan(0.05f));
        }

        [Test]
        public void T_F06_EvaluateUnfastenedStability_80PercentOverhang_ReturnsTipOverEdge()
        {
            // Destek kirisi x in [-0.30, +0.14], uzerindeki 2.20m kalasin CoM'u x = +0.80 (%80 konsol!)
            var beam = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak,
                lengthM: 1.0f, diameterM: 0.44f,
                position: new Vector3(-0.08f, 1.0f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.StaticAnchored);
            beam.HalfExtents = new Vector3(0.22f, 0.10f, 0.50f);

            var plank = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(0.80f, 1.1225f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.RestingUnfastened);
            plank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            RigidStructurePiece[] scene = { beam, plank };
            int count = UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                in plank, scene, 1, soilSampler: null, out ContactManifold4 manifold);
            Assert.That(count, Is.GreaterThanOrEqualTo(2));

            UnfastenedStabilityResult res = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                plank.Position, plank.MassKg, in manifold, plank.EffectiveFrictionMu);
            Assert.That(res.Outcome, Is.EqualTo(UnfastenedOutcome.TipOverEdge));
            Assert.That(res.SignedStabilityMarginMeters, Is.LessThan(-0.50f));
            Assert.That(res.TorqueDirectionWorld.Length(), Is.GreaterThan(1.0f));
        }

        [Test]
        public void T_F07_EvaluateUnfastenedStability_Inclined30DegRafters_ReturnsSlideDownSlope()
        {
            // 30 deg egimli iki paralel mertek (Z=-0.6 ve Z=+0.6), kalas uzerlerinde dengeli ama tan(30)=0.577 > 0.42!
            float angle30 = 30f * MathF.PI / 180f;
            Quaternion rafterRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(MathF.PI * 0.5f - angle30));
            Vector3 rafterAxis = Vector3.Transform(Vector3.UnitY, rafterRot);
            Vector3 slopeNormal = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, rafterAxis));
            if (slopeNormal.Y < 0f) slopeNormal = -slopeNormal;

            var r1 = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine,
                lengthM: 3.0f, diameterM: 0.16f,
                position: new Vector3(0f, 2.5f, -0.60f),
                rotation: rafterRot,
                initialState: RigidTimberState.StaticAnchored);
            var r2 = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine,
                lengthM: 3.0f, diameterM: 0.16f,
                position: new Vector3(0f, 2.5f, 0.60f),
                rotation: rafterRot,
                initialState: RigidTimberState.StaticAnchored);

            Quaternion plankRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Asin(Math.Clamp(-slopeNormal.X, -1f, 1f)));
            var plank = RigidStructurePiece.Create(
                3u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(0f, 2.5f, 0f) + slopeNormal * (0.08f + 0.0225f),
                rotation: plankRot,
                initialState: RigidTimberState.RestingUnfastened);
            plank.HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);

            RigidStructurePiece[] scene = { r1, r2, plank };
            int count = UniversalCollisionAndSupportSolver.CollectObbSupportContacts(
                in plank, scene, 2, soilSampler: null, out ContactManifold4 manifold);
            Assert.That(count, Is.EqualTo(4));

            UnfastenedStabilityResult res = UniversalCollisionAndSupportSolver.EvaluateUnfastenedStability(
                plank.Position, plank.MassKg, in manifold, plank.EffectiveFrictionMu);
            Assert.That(res.Outcome, Is.EqualTo(UnfastenedOutcome.SlideDownSlope));
            Assert.That(res.SlopeAngleRad, Is.EqualTo(angle30).Within(0.03f));
            Assert.That(res.DownhillDirectionWorld.Y, Is.LessThan(-0.3f));
        }

        [Test]
        public void T_F08_XpbdSolver_UnfastenedPlankSlidesDown30DegStaticRaftersWithoutTunneling()
        {
            float angle30 = 30f * MathF.PI / 180f;
            Quaternion rafterRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(MathF.PI * 0.5f - angle30));
            Vector3 rafterAxis = Vector3.Transform(Vector3.UnitY, rafterRot);
            Vector3 slopeNormal = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, rafterAxis));
            if (slopeNormal.Y < 0f) slopeNormal = -slopeNormal;
            // Tam egim duzlemine paralel asagi yon:
            Vector3 slopeDownhill = -Vector3.UnitY - slopeNormal * Vector3.Dot(-Vector3.UnitY, slopeNormal);
            slopeDownhill = Vector3.Normalize(slopeDownhill);

            var r1 = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine,
                lengthM: 4.0f, diameterM: 0.16f,
                position: new Vector3(0f, 3.0f, -0.60f),
                rotation: rafterRot,
                initialState: RigidTimberState.StaticAnchored);
            var r2 = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine,
                lengthM: 4.0f, diameterM: 0.16f,
                position: new Vector3(0f, 3.0f, 0.60f),
                rotation: rafterRot,
                initialState: RigidTimberState.StaticAnchored);

            Quaternion plankRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.Asin(Math.Clamp(-slopeNormal.X, -1f, 1f)));
            Vector3 startPos = new Vector3(0f, 3.0f, 0f) + slopeNormal * (0.08f + 0.0225f) - slopeDownhill * 0.60f;
            var plank = RigidStructurePiece.Create(
                3u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: startPos,
                rotation: plankRot,
                initialState: RigidTimberState.DynamicActive);
            plank.HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);

            RigidStructurePiece[] pieces = { r1, r2, plank };
            var solver = new XpbdRigidTimberSolver();
            var ground = new FlatGroundSoilSampler(-10f);

            for (int f = 0; f < 45; f++)
            {
                solver.StepActiveDynamics(pieces, Span<CornerBond4Interface>.Empty, ground, 1f / 60f, f);
            }

            Vector3 endPos = pieces[2].Position;
            float downhillProgress = Vector3.Dot(endPos - startPos, slopeDownhill);
            // Mertek duzleminden uzaklik (tunneling olmamali: ~0.08 + 0.0225 = 0.1025 civari kalmali)
            float heightAboveRafterCenterline = Vector3.Dot(endPos - r1.Position, slopeNormal);

            Assert.That(downhillProgress, Is.GreaterThan(0.20f),
                "Baglanmamis kalas 30° mertekler uzerinde asagi dogru kaymalidir.");
            Assert.That(heightAboveRafterCenterline, Is.GreaterThan(0.075f),
                "Kalas 30° statik mertek silindirlerinin icinden gecmemelidir (tunneling yok).");
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void T_F09_XpbdSolver_WakeUnsupportedRestingPieces_WakesWhenSupportRemoved()
        {
            var ground = new FlatGroundSoilSampler(0f);

            var beam = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak,
                lengthM: 2.0f, diameterM: 0.30f,
                position: new Vector3(0f, 2.0f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.StaticAnchored);
            beam.HalfExtents = new Vector3(1.0f, 0.15f, 0.30f);

            var plankOnBeam = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(0f, 2.1725f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.RestingUnfastened);
            plankOnBeam.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            var plankOnGround = RigidStructurePiece.Create(
                3u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(5f, 0.0225f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.RestingUnfastened);
            plankOnGround.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            RigidStructurePiece[] pieces = { beam, plankOnBeam, plankOnGround };

            int wokenInitial = XpbdRigidTimberSolver.WakeUnsupportedRestingPieces(pieces, ground);
            Assert.That(wokenInitial, Is.EqualTo(0));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.RestingUnfastened));
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.RestingUnfastened));

            // Kiris kirilip dinamige gecince ustundeki kalas uyanmali, yerdeki kalas uyumaya devam etmeli
            pieces[0].State = RigidTimberState.DynamicActive;
            int wokenAfterBreak = XpbdRigidTimberSolver.WakeUnsupportedRestingPieces(pieces, ground);
            Assert.That(wokenAfterBreak, Is.EqualTo(1));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.RestingUnfastened));
        }

        [Test]
        public void T_F10_TimberStaticEquilibriumSolver_RestingUnfastenedNotFalselyGroundedAndWakesWhenSupportBreaks()
        {
            var solver = new TimberStaticEquilibriumSolver();

            // Zemin ankrajli olmayan havada bir kiris (yikilacak) + ustunde RestingUnfastened kalas
            var floatingBeam = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.22f,
                position: new Vector3(0f, 3.0f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.StaticAnchored);
            floatingBeam.IslandId = 7;
            floatingBeam.HalfExtents = new Vector3(1.10f, 0.11f, 0.20f);

            var unfastenedPlank = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine,
                lengthM: 2.20f, diameterM: 0.24f,
                position: new Vector3(0f, 3.1325f, 0f),
                rotation: Quaternion.Identity,
                initialState: RigidTimberState.RestingUnfastened);
            unfastenedPlank.IslandId = 7;
            unfastenedPlank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            RigidStructurePiece[] pieces = { floatingBeam, unfastenedPlank };
            int woken = solver.EvaluateDirtyIsland(
                7, pieces, Span<SoilEmbedProfile>.Empty, Span<CornerBond4Interface>.Empty, Vector3.Zero, 1L);

            Assert.That(woken, Is.EqualTo(2));
            Assert.That(pieces[0].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void T_F11_FastenerMatrix_WoodPegHammerAllowedAndMissingHammerRejected()
        {
            FasteningEvalResult allowed = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.Wood,
                SubstrateMaterialClass.Wood,
                FastenerAvailabilityFlags.WoodenPeg,
                HandToolAvailabilityFlags.Hammer,
                hasPreCutJoinery: false,
                isCreativeMode: false);

            Assert.That(allowed.IsAllowed, Is.True);
            Assert.That(allowed.ChosenFastener, Is.EqualTo(FastenerKind.WoodenPeg));
            Assert.That(allowed.RequiredTool, Is.EqualTo(HandToolAvailabilityFlags.Hammer));
            Assert.That(allowed.RequiredStrikesPerContact, Is.EqualTo(3));
            Assert.That(allowed.ResultJoineryKind, Is.EqualTo(TimberJoineryKind.Pegged));
            Assert.That(allowed.ExpectedShearLimitMultiplier, Is.EqualTo(0.45f).Within(1e-4f));
            Assert.That(allowed.YieldsSalvageOnDismantle, Is.False);

            FasteningEvalResult missingHammer = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.Wood,
                SubstrateMaterialClass.Wood,
                FastenerAvailabilityFlags.WoodenPeg,
                HandToolAvailabilityFlags.None,
                hasPreCutJoinery: false,
                isCreativeMode: false);

            Assert.That(missingHammer.IsAllowed, Is.False);
            Assert.That(missingHammer.FeedbackReason, Does.Contain("Çekiç"));
        }

        [Test]
        public void T_F12_FastenerMatrix_NailIntoStoneRejectedAndStoneMortarTrowelAllowed()
        {
            FasteningEvalResult nailIntoStone = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.Wood,
                SubstrateMaterialClass.StoneOrBrick,
                FastenerAvailabilityFlags.WroughtIronNail,
                HandToolAvailabilityFlags.Hammer,
                hasPreCutJoinery: false,
                isCreativeMode: false);

            Assert.That(nailIntoStone.IsAllowed, Is.False);
            Assert.That(nailIntoStone.FeedbackReason, Does.Contain("Taş"));

            // Creative Mode da tas yuzeye yalnizca civi ile cakmayi reddeder; ama normal Creative'de harc/dubel secer
            FasteningEvalResult creativeOnlyNail = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.Wood,
                SubstrateMaterialClass.StoneOrBrick,
                FastenerAvailabilityFlags.WroughtIronNail,
                HandToolAvailabilityFlags.None,
                hasPreCutJoinery: false,
                isCreativeMode: true);
            Assert.That(creativeOnlyNail.IsAllowed, Is.False);

            FasteningEvalResult creativeWood = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.Wood,
                SubstrateMaterialClass.Wood,
                FastenerAvailabilityFlags.None,
                HandToolAvailabilityFlags.None,
                hasPreCutJoinery: false,
                isCreativeMode: true);
            Assert.That(creativeWood.IsAllowed, Is.True);
            Assert.That(creativeWood.ChosenFastener, Is.EqualTo(FastenerKind.WroughtIronNail));

            FasteningEvalResult stoneMortar = FastenerCompatibilityMatrix.EvaluateFastening(
                SubstrateMaterialClass.StoneOrBrick,
                SubstrateMaterialClass.StoneOrBrick,
                FastenerAvailabilityFlags.WetMortar,
                HandToolAvailabilityFlags.Trowel,
                hasPreCutJoinery: false,
                isCreativeMode: false);

            Assert.That(stoneMortar.IsAllowed, Is.True);
            Assert.That(stoneMortar.ChosenFastener, Is.EqualTo(FastenerKind.WetMortar));
            Assert.That(stoneMortar.RequiredTool, Is.EqualTo(HandToolAvailabilityFlags.Trowel));
            Assert.That(stoneMortar.RequiredStrikesPerContact, Is.EqualTo(2));
            Assert.That(stoneMortar.ResultJoineryKind, Is.EqualTo(TimberJoineryKind.MortarBonded));
        }

        [Test]
        public void T_F13_FastenerMatrix_DismantleSalvage_PeggedShattersAndIronNailedReturnsOne()
        {
            int pegSalvage = FastenerCompatibilityMatrix.EvaluateDismantleSalvage(
                TimberJoineryKind.Pegged, seed: 42u, out DismantleSalvageResult pegDetails);
            Assert.That(pegSalvage, Is.EqualTo(0));
            Assert.That(pegDetails.Shattered, Is.True);

            int intactCount = 0;
            int bentCount = 0;
            for (uint s = 0; s < 100; s++)
            {
                int count = FastenerCompatibilityMatrix.EvaluateDismantleSalvage(
                    TimberJoineryKind.IronNailed, s, out DismantleSalvageResult nailDetails);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(nailDetails.Shattered, Is.False);
                if (nailDetails.IsIntactNail) intactCount++;
                if (nailDetails.IsBentNail) bentCount++;
            }

            Assert.That(intactCount + bentCount, Is.EqualTo(100));
            Assert.That(intactCount, Is.InRange(50, 90));
            Assert.That(bentCount, Is.InRange(10, 50));
        }

        [Test]
        public void T_F14_ReducedAemBondEvaluator_PeggedBreaksEarlierThanIronNailed()
        {
            var post = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Pine,
                lengthM: 2.5f, diameterM: 0.24f, Vector3.Zero, Quaternion.Identity);
            var beam = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Pine,
                lengthM: 2.2f, diameterM: 0.20f, new Vector3(1.0f, 1.0f, 0f), Quaternion.Identity);

            CornerBond4Interface pegBond = ReducedAemBondEvaluator.CreateInterface(
                1u, in post, in beam, new Vector3(0f, 1.0f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.Pegged);
            CornerBond4Interface nailBond = ReducedAemBondEvaluator.CreateInterface(
                2u, in post, in beam, new Vector3(0f, 1.0f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed);

            // Ayni substep ve kesme kuvveti: Pegged (cohesion 5.8e5) kirilirken IronNailed (cohesion 2.3e6) saglam kalir
            float h = 1f / 720f;
            float lambdaTForMidStress = 1.0e6f * (pegBond.ContactAreaM2 * 0.25f) * (h * h);

            pegBond.LambdaT0 = lambdaTForMidStress;
            pegBond.LambdaT1 = lambdaTForMidStress;
            pegBond.LambdaT2 = lambdaTForMidStress;
            pegBond.LambdaT3 = lambdaTForMidStress;

            nailBond.LambdaT0 = lambdaTForMidStress;
            nailBond.LambdaT1 = lambdaTForMidStress;
            nailBond.LambdaT2 = lambdaTForMidStress;
            nailBond.LambdaT3 = lambdaTForMidStress;

            bool pegBroke = ReducedAemBondEvaluator.EvaluateAndFractureCorners(ref pegBond, h, 1, 10L);
            bool nailBroke = ReducedAemBondEvaluator.EvaluateAndFractureCorners(ref nailBond, h, 1, 10L);

            Assert.That(pegBroke, Is.True);
            Assert.That(pegBond.IsActive, Is.EqualTo(0));
            Assert.That(nailBroke, Is.False);
            Assert.That(nailBond.IsActive, Is.EqualTo(1));
        }
    }
}
