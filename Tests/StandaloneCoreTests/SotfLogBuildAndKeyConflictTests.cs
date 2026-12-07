#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class SotfLogBuildAndKeyConflictTests
    {
        private sealed class FlatSoilSampler : IVoxelSoilSampler
        {
            private readonly float _groundY;
            public FlatSoilSampler(float groundY) => _groundY = groundY;

            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                materialId = worldY <= _groundY ? MaterialIdCatalog.Dirt : MaterialIdCatalog.Air;
                return worldY <= _groundY;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                _ = referenceY;
                surfaceY = _groundY;
                materialId = MaterialIdCatalog.Dirt;
                return true;
            }
        }

        [SetUp]
        public void SetUp()
        {
            SotfStructureCollisionRegistry.ResetOnSubsystemRegistration();
        }

        [TearDown]
        public void TearDown()
        {
            SotfStructureCollisionRegistry.ResetOnSubsystemRegistration();
        }

        [Test]
        public void ProgressiveCourseObbs_GrowMonotonicallyAcrossCourses_AndReachFullWallHeight()
        {
            Span<SolidStructureObb> obbs = stackalloc SolidStructureObb[3];
            byte reqCourses = SotfStructuralBuildMechanics.GetDefaultRequiredCourses(ModularBuildPieceKind.PlankWall2x2m);
            Assert.That(reqCourses, Is.EqualTo((byte)5));

            float prevHalfHeight = 0f;
            for (byte course = 1; course <= reqCourses; course++)
            {
                var node = new ModularPlacedPieceNode
                {
                    InstanceId = 1,
                    Kind = ModularBuildPieceKind.PlankWall2x2m,
                    Position = new Vector3(0f, 64f, 0f),
                    Rotation = Quaternion.Identity,
                    GroundFloorY = 64f,
                    MaterialKind = BuildStructuralMaterialKind.PineTimber,
                    ThicknessKind = BuildSectionThickness.Standard,
                    CompletedCourses = course,
                    RequiredCourses = reqCourses,
                    IsGrounded = true
                };

                int count = SotfStructuralBuildMechanics.EmitPieceSolidObbs(in node, obbs);
                Assert.That(count, Is.EqualTo(1));
                Assert.That(obbs[0].HalfExtents.Y, Is.GreaterThan(prevHalfHeight));
                prevHalfHeight = obbs[0].HalfExtents.Y;
            }

            Assert.That(prevHalfHeight, Is.EqualTo(1.00f).Within(0.05f));
        }

        [Test]
        public void FreeformSotfLogStacking_SnapsPostsAtTwoMeters_StacksHorizontalWallCourses_AndLocksTopBeam()
        {
            Span<LoosePartPoint> logs = stackalloc LoosePartPoint[8];
            PhysicalItemShapeDna baseDna = new PhysicalItemShapeDna(1u, 0ul, 1.0f, 0, 0u);
            const float groundY = 50.0f;

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.VerticalSupportColumn,
                in baseDna,
                new Vector3(0f, groundY, 0f),
                Vector3.UnitY,
                userYawDegrees: 0f,
                ReadOnlySpan<LoosePartPoint>.Empty,
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                out Vector3 postAPos,
                out Quaternion postARot,
                out PhysicalItemShapeDna postADna,
                out _,
                out _);

            logs[0] = new LoosePartPoint
            {
                InstanceId = 1,
                Kind = LooseBuildPartKind.FallenTreeLog,
                Position = postAPos,
                Rotation = postARot,
                ShapeDna = postADna
            };

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.VerticalSupportColumn,
                in baseDna,
                new Vector3(2.18f, groundY, 0.08f),
                Vector3.UnitY,
                userYawDegrees: 0f,
                logs.Slice(0, 1),
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                out Vector3 postBPos,
                out Quaternion postBRot,
                out PhysicalItemShapeDna postBDna,
                out bool postBSnapped,
                out _);

            Assert.That(postBSnapped, Is.True);
            float postSpan2D = Vector2.Distance(new Vector2(postAPos.X, postAPos.Z), new Vector2(postBPos.X, postBPos.Z));
            Assert.That(postSpan2D, Is.EqualTo(2.0f).Within(0.03f));

            logs[1] = new LoosePartPoint
            {
                InstanceId = 2,
                Kind = LooseBuildPartKind.FallenTreeLog,
                Position = postBPos,
                Rotation = postBRot,
                ShapeDna = postBDna
            };

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.HorizontalWallCourse,
                in baseDna,
                new Vector3(1.0f, groundY, 0.0f),
                Vector3.UnitY,
                userYawDegrees: 0f,
                logs.Slice(0, 2),
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                out Vector3 course1Pos,
                out Quaternion course1Rot,
                out PhysicalItemShapeDna course1Dna,
                out bool course1Snapped,
                out _);

            Assert.That(course1Snapped, Is.True);
            logs[2] = new LoosePartPoint
            {
                InstanceId = 3,
                Kind = LooseBuildPartKind.FallenTreeLog,
                Position = course1Pos,
                Rotation = course1Rot,
                ShapeDna = course1Dna
            };

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.HorizontalMainBeam,
                in baseDna,
                new Vector3(1.0f, groundY + 1.8f, 0.0f),
                Vector3.UnitY,
                userYawDegrees: 0f,
                logs.Slice(0, 3),
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                out Vector3 beamPos,
                out _,
                out _,
                out bool beamSnapped,
                out _);

            Assert.That(beamSnapped, Is.True);
            Assert.That(beamPos.Y, Is.GreaterThan(groundY + 1.85f));
        }

        [Test]
        public void BreakingLoadBearingPost_CascadesUpperBeamPlankAndRafterInto3DGravityFall()
        {
            const float groundY = 60.0f;
            var eqSolver = new TimberStaticEquilibriumSolver();
            var xpbd = new XpbdRigidTimberSolver();
            var soil = new FlatSoilSampler(groundY);
            Quaternion horizX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);

            RigidStructurePiece post = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Ironwood, 3.0f, 0.36f, new Vector3(0f, groundY + 1.5f, 0f), Quaternion.Identity);
            post.Flags |= 2;
            RigidStructurePiece beam = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Ironwood, 2.2f, 0.30f, new Vector3(0f, groundY + 3.10f, 0f), horizX);
            RigidStructurePiece plank = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.24f, new Vector3(0f, groundY + 3.27f, 0f), Quaternion.Identity);
            plank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);
            RigidStructurePiece rafter = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.4f, 0.22f, new Vector3(0f, groundY + 4.10f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.25f));

            RigidStructurePiece[] pieces = { post, beam, plank, rafter };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in post, in beam, new Vector3(0f, groundY + 3.0f, 0f), Vector3.UnitY, 0.14f, 0.14f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(2u, in beam, in plank, new Vector3(0f, groundY + 3.25f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(3u, in plank, in rafter, new Vector3(0f, groundY + 3.30f, 0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            Assert.That(eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));

            // Alt direk kirilir -> ustteki 3 eleman da DynamicActive olur ve asagi ivmelenir
            pieces[0].State = RigidTimberState.DynamicActive;
            pieces[0].Flags = 0;
            bonds[0].IsActive = 0;
            int woken = eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2);
            Assert.That(woken, Is.EqualTo(3));

            RigidStructurePiece[] falling = { pieces[1], pieces[2] };
            float initialPlankY = falling[1].Position.Y;
            for (int step = 0; step < 12; step++)
            {
                xpbd.StepActiveDynamics(falling, bonds, soil, 0.02f, 10 + step);
            }
            Assert.That(falling[1].Position.Y, Is.LessThan(initialPlankY - 0.15f));
        }

        [Test]
        public void UniversalWorldSurfaceResolver_BlocksWalls_AllowsDoorwayOpening_AndSupportsUpperPlankFloor()
        {
            RigidStructurePiece solidWall = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 2.0f, 0.28f, new Vector3(10f, 51f, 10f), Quaternion.Identity);
            solidWall.Flags |= 2;
            solidWall.HalfExtents = new Vector3(1.0f, 1.0f, 0.15f);

            RigidStructurePiece leftJamb = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.0f, 0.28f, new Vector3(19.25f, 51f, 10f), Quaternion.Identity);
            leftJamb.Flags |= 2;
            leftJamb.HalfExtents = new Vector3(0.25f, 1.0f, 0.15f);

            RigidStructurePiece rightJamb = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.0f, 0.28f, new Vector3(20.75f, 51f, 10f), Quaternion.Identity);
            rightJamb.Flags |= 2;
            rightJamb.HalfExtents = new Vector3(0.25f, 1.0f, 0.15f);

            RigidStructurePiece upperPlank = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Oak, 2.20f, 0.24f, new Vector3(30f, 52.40f, 10f), Quaternion.Identity);
            upperPlank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.60f);

            RigidStructurePiece[] pieces = { solidWall, leftJamb, rightJamb, upperPlank };
            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(pieces, pieces.Length, null, null, 0, null, null);

            Vector3 wStart = new Vector3(10f, 51f, 9.2f);
            Vector3 wEnd = new Vector3(10f, 51f, 10.2f);
            Vector3 wVel = wEnd - wStart;
            Assert.That(resolver.TryResolveHorizontalItemCollision(wStart, ref wEnd, ref wVel, 0.30f), Is.True);

            Vector3 jStart = new Vector3(19.25f, 51f, 9.2f);
            Vector3 jEnd = new Vector3(19.25f, 51f, 10.2f);
            Vector3 jVel = jEnd - jStart;
            Assert.That(resolver.TryResolveHorizontalItemCollision(jStart, ref jEnd, ref jVel, 0.24f), Is.True);

            Vector3 dStart = new Vector3(20.00f, 51f, 9.2f);
            Vector3 dEnd = new Vector3(20.00f, 51f, 10.8f);
            Vector3 dVel = dEnd - dStart;
            Assert.That(resolver.TryResolveHorizontalItemCollision(dStart, ref dEnd, ref dVel, 0.24f), Is.False);

            Assert.That(resolver.TrySampleHighestSupportBelow(new Vector3(30f, 53.0f, 10f), 53.0f, 0.15f, out WorldSurfaceHit hit), Is.True);
            Assert.That(hit.SurfaceY, Is.EqualTo(52.4225f).Within(0.01f));
        }

        [Test]
        public void BuildPlacementCancel_And_Pt04KeybindingConflictMatrix_ZeroOverlapAcrossBAltTRVGXQAndEscapeModalHierarchy()
        {
            Assert.That(
                Stage1InputConflictPolicy.EvaluateBuildPlacementCancel(
                    isBuildPlacementActive: true, escapePressed: true, qPressed: false, rightMousePressed: false, anyHotbarSlotKeyPressed: false, modalOrCrystalOpened: false),
                Is.EqualTo(BuildPlacementCancelReason.EscapeKey));
            Assert.That(
                Stage1InputConflictPolicy.EvaluateBuildPlacementCancel(
                    isBuildPlacementActive: true, escapePressed: false, qPressed: true, rightMousePressed: false, anyHotbarSlotKeyPressed: false, modalOrCrystalOpened: false),
                Is.EqualTo(BuildPlacementCancelReason.QKey));
            Assert.That(
                Stage1InputConflictPolicy.EvaluateBuildPlacementCancel(
                    isBuildPlacementActive: true, escapePressed: false, qPressed: false, rightMousePressed: true, anyHotbarSlotKeyPressed: false, modalOrCrystalOpened: false),
                Is.EqualTo(BuildPlacementCancelReason.RightMouseCancel));
            Assert.That(
                Stage1InputConflictPolicy.EvaluateBuildPlacementCancel(
                    isBuildPlacementActive: true, escapePressed: false, qPressed: false, rightMousePressed: false, anyHotbarSlotKeyPressed: true, modalOrCrystalOpened: false),
                Is.EqualTo(BuildPlacementCancelReason.HotbarSlotSwitch));

            Assert.That(
                Stage1InputConflictPolicy.ResolveKeyB(new GameplayInputContextSnapshot { IsCrystalActive = true, IsModularBuildModeActive = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.ToggleRecipeBook));
            Assert.That(
                Stage1InputConflictPolicy.ResolveKeyB(new GameplayInputContextSnapshot { ShiftHeld = true, IsCrystalActive = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.CycleCrystalMaterial));
            Assert.That(
                Stage1InputConflictPolicy.ResolveKeyT(new GameplayInputContextSnapshot { IsCrystalActive = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.OpenMindAndSotfBuildMenu));
            Assert.That(
                Stage1InputConflictPolicy.ResolveKeyV(new GameplayInputContextSnapshot { IsModularBuildModeActive = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.CycleActiveBuildPiece));
            Assert.That(
                Stage1InputConflictPolicy.ResolveKeyX(new GameplayInputContextSnapshot { IsHoldingSword = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.ToggleSwordHalfSwording));
            Assert.That(
                Stage1InputConflictPolicy.CanTriggerCombatDodgeOnAlt(new GameplayInputContextSnapshot { IsCrystalActive = true }),
                Is.False);
            Assert.That(
                Stage1InputConflictPolicy.ResolveEscapePress(new GameplayInputContextSnapshot { IsMindBuildMenuOpen = true, IsModularBuildModeActive = true }),
                Is.EqualTo(ResolvedGameplayKeyAction.CloseTopmostModal));

            Assert.That(SurvivalRecipeBookCatalog.TryFindEntryById("mind_sotf_multimaterial_statics", out SurvivalRecipeBookEntry staticsEntry), Is.True);
            Assert.That(staticsEntry.StepByStepGuide, Does.Contain("Kolon"));

            string shaderPath = ResolveRepoRelativePath(Path.Combine("Assets", "_Stratocraft", "Rendering", "Shaders", "StratocraftGhostPreview.shader"));
            Assert.That(File.Exists(shaderPath), Is.True);
            string shaderSrc = File.ReadAllText(shaderPath);
            Assert.That(shaderSrc, Does.Contain("Transparent+20"));
            Assert.That(shaderSrc, Does.Contain("ZWrite Off"));
        }

        private static string ResolveRepoRelativePath(string relativeSubPath)
        {
            string? dir = AppContext.BaseDirectory;
            for (int depth = 0; depth < 10 && !string.IsNullOrEmpty(dir); depth++)
            {
                string candidate = Path.Combine(dir, relativeSubPath);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            return Path.GetFullPath(relativeSubPath);
        }
    }
}
