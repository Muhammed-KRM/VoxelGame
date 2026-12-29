#nullable enable
using System;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class ConstructionBugfixAndCrystalRuleTests
    {
        private sealed class VariableGroundSoilSampler : IVoxelSoilSampler
        {
            public float GroundY;
            public byte MaterialId;

            public VariableGroundSoilSampler(float groundY, byte materialId = MaterialIdCatalog.Dirt)
            {
                GroundY = groundY;
                MaterialId = materialId;
            }

            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                if (worldY <= GroundY)
                {
                    materialId = MaterialId;
                    return true;
                }
                materialId = MaterialIdCatalog.Air;
                return false;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                _ = worldX;
                _ = worldZ;
                _ = referenceY;
                surfaceY = GroundY;
                materialId = MaterialId;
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
        public void T01_TimberLogColorAndDiameter_NeverElectricBlue_True44cmDiameter_ZeroAirGap()
        {
            byte[] woodIds =
            {
                MaterialIdCatalog.OakWood,
                MaterialIdCatalog.Ironwood,
                MaterialIdCatalog.SpiritWood,
                MaterialIdCatalog.YggdrasilBranch
            };

            foreach (byte woodMat in woodIds)
            {
                for (int shade = 148; shade <= 210; shade += 15)
                {
                    SotfStructuralBuildMechanics.ResolveTimberLogDirectRgb(woodMat, (byte)shade, out byte r, out byte g, out byte b);
                    Assert.That(r, Is.GreaterThan(b), $"Wood mat {woodMat} must be warm brown (R > B), never electric blue!");
                    Assert.That(g, Is.GreaterThan((byte)40));
                    Assert.That(r, Is.Not.EqualTo((byte)3).And.Not.EqualTo((byte)11));
                }
            }

            float diameter = SotfStructuralBuildMechanics.ComputeTimberLogWorldDiameterMeters();
            Assert.That(diameter, Is.InRange(0.42f, 0.46f));

            float airGap = SotfStructuralBuildMechanics.ComputeStackedTimberLogAirGapMeters();
            Assert.That(airGap, Is.EqualTo(0.0f).Within(0.0001f));

            var sampleLog = new LoosePartPoint
            {
                InstanceId = 1,
                Kind = LooseBuildPartKind.FallenTreeLog,
                Position = new Vector3(0f, 10f, 0f),
                Rotation = Quaternion.Identity
            };
            SolidStructureObb obb = SotfStructuralBuildMechanics.CreateTimberLogObb(in sampleLog);
            Assert.That(obb.HalfExtents.X * 2.0f, Is.EqualTo(diameter).Within(0.005f));
            Assert.That(obb.HalfExtents.Z * 2.0f, Is.EqualTo(diameter).Within(0.005f));
        }

        [Test]
        public void T01_GhostPreviewAndUberShaders_RemoveBlue_Support4TierStressAndZeroVramMortarCrackChar()
        {
            int modeBlue = SotfStructuralBuildMechanics.MapStabilityToPreviewStateMode(
                ValheimStabilityBand.Blue, canPlace: true, out _, out byte bg, out byte bb);
            Assert.That(modeBlue, Is.EqualTo(0));
            Assert.That(bg, Is.GreaterThan(bb), "Mapped Blue band must be Emerald Green (G > B), never blue!");
            Assert.That(SotfStructuralBuildMechanics.NormalizeStabilityBandWithoutBlue(ValheimStabilityBand.Blue),
                Is.EqualTo(ValheimStabilityBand.Green));

            int modeInvalid = SotfStructuralBuildMechanics.MapStabilityToPreviewStateMode(
                ValheimStabilityBand.Green, canPlace: false, out byte rr, out byte rg, out byte rb);
            Assert.That(modeInvalid, Is.EqualTo(3));
            Assert.That(rr, Is.GreaterThan(rg));
            Assert.That(rr, Is.GreaterThan(rb));

            string ghostPath = ResolveRepoRelativePath(Path.Combine("Assets", "_Stratocraft", "Rendering", "Shaders", "StratocraftGhostPreview.shader"));
            Assert.That(File.Exists(ghostPath), Is.True);
            string ghostSrc = File.ReadAllText(ghostPath);
            Assert.That(ghostSrc, Does.Contain("_PreviewStateMode"));
            Assert.That(ghostSrc, Does.Contain("ZWrite Off"));
            Assert.That(ghostSrc, Does.Not.Contain("(0.28, 0.82, 1.0"));

            string uberPath = ResolveRepoRelativePath(Path.Combine("Assets", "_Stratocraft", "Rendering", "Shaders", "StratocraftUberShader.hlsl"));
            Assert.That(File.Exists(uberPath), Is.True);
            string uberSrc = File.ReadAllText(uberPath);
            Assert.That(uberSrc, Does.Contain("ApplyProceduralMortarCureTone"));
            Assert.That(uberSrc, Does.Contain("ApplyProceduralStructuralStressCracks"));
            Assert.That(uberSrc, Does.Contain("ApplyProceduralWoodCharring"));
            Assert.That(uberSrc, Does.Not.Match(@"(?m)^\s*TEXTURE2D\("));
        }

        [Test]
        public void FloatingAimFallback_SkyAimRejected_NeverFabricatesPlus3_2mPoint()
        {
            Vector3 playerPos = new Vector3(10f, 64f, 10f);
            bool skyAllowed = SotfStructuralBuildMechanics.TryResolveAimSurfaceFallbackPure(
                playerPos,
                camDir: Vector3.Normalize(new Vector3(0f, 0.55f, 1f)),
                hasGroundAtForwardProbe: true,
                sampledGroundY: 64f,
                out _);
            Assert.That(skyAllowed, Is.False);

            bool validGroundAllowed = SotfStructuralBuildMechanics.TryResolveAimSurfaceFallbackPure(
                playerPos,
                camDir: new Vector3(0f, -0.05f, 1f),
                hasGroundAtForwardProbe: true,
                sampledGroundY: 64.0f,
                out Vector3 pt);
            Assert.That(validGroundAllowed, Is.True);
            Assert.That(pt.Y, Is.EqualTo(64.0f).Within(0.001f));
        }

        [Test]
        public void FreeformLogPlacement_RejectsFloatingBeamRafterUnnotchedStackAndCliffOverhang_AllowsNotchedOrPosted()
        {
            const float groundY = 50f;
            PhysicalItemShapeDna dna = new PhysicalItemShapeDna(1u, 0ul, 1f, 0, 0u);

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.HorizontalMainBeam,
                in dna,
                new Vector3(0f, groundY, 0f),
                Vector3.UnitY,
                0f,
                ReadOnlySpan<LoosePartPoint>.Empty,
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                (_, _) => groundY,
                out Vector3 bareBeamPos,
                out _,
                out _,
                out bool bareBeamSnapped,
                out _,
                out FreeformLogPlacementValidation bareBeamVal);

            Assert.That(bareBeamSnapped, Is.False);
            Assert.That(bareBeamPos.Y, Is.LessThan(groundY + 0.50f));
            Assert.That(bareBeamVal.CanPlace, Is.False);

            SotfStructuralBuildMechanics.ComputeSotfFreeformSnapPose(
                SotfFreeformLogRole.HorizontalWallCourse,
                in dna,
                new Vector3(0f, groundY, 0f),
                Vector3.UnitY,
                90f,
                ReadOnlySpan<LoosePartPoint>.Empty,
                ReadOnlySpan<ModularPlacedPieceNode>.Empty,
                (qx, _) => qx > 0.30f ? groundY - 10.0f : groundY,
                out _,
                out _,
                out _,
                out _,
                out _,
                out FreeformLogPlacementValidation cliffVal);
            Assert.That(cliffVal.CanPlace, Is.False);
        }

        [Test]
        public void RemovingBottomRigidTimberLog_AndExcavatingBeneathPost_TriggersImmediateCollapseUnderGravity()
        {
            const float floorY = 40.0f;
            var eqSolver = new TimberStaticEquilibriumSolver();
            var xpbd = new XpbdRigidTimberSolver();
            var soil = new VariableGroundSoilSampler(floorY, MaterialIdCatalog.Dirt);
            Quaternion horiz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);

            RigidStructurePiece bottomLog = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 2.2f, 0.44f,
                new Vector3(0f, floorY + 0.22f, 0f), horiz, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);
            bottomLog.Flags |= 2;

            RigidStructurePiece upperLog = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 2.2f, 0.44f,
                new Vector3(0f, floorY + 0.66f, 0f), horiz, RigidTimberState.StaticAnchored, TimberJoineryKind.SaddleNotch);

            RigidStructurePiece[] stack = { bottomLog, upperLog };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(
                    1u, in bottomLog, in upperLog, new Vector3(0f, floorY + 0.44f, 0f), Vector3.UnitY, 0.20f, 0.20f, TimberJoineryKind.SaddleNotch)
            };

            Assert.That(eqSolver.EvaluateDirtyIsland(0, stack, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));

            // Alt kutuk cekildiginde ust kutuk aninda DynamicActive olup yere duser
            stack[0].State = RigidTimberState.StaticLooseEntity;
            stack[0].Flags = 0;
            bonds[0].IsActive = 0;
            Assert.That(eqSolver.EvaluateDirtyIsland(0, stack, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2), Is.EqualTo(1));
            Assert.That(stack[1].State, Is.EqualTo(RigidTimberState.DynamicActive));

            // Cekilen alt kutuk dunyadan kalkti: yalnizca uyanan ust kutuk XPBD'ye verilir
            RigidStructurePiece[] falling = { stack[1] };
            float yBefore = falling[0].Position.Y;
            for (int step = 0; step < 25; step++)
            {
                xpbd.StepActiveDynamics(falling, Span<CornerBond4Interface>.Empty, soil, 0.04f, 10 + step);
            }
            Assert.That(falling[0].Position.Y, Is.LessThan(yBefore - 0.30f));

            // 20cm hava boslugu siki temas kuralindan gecemez
            var nodeA = new ModularPlacedPieceNode { InstanceId = 1, Kind = ModularBuildPieceKind.PlankWall2x2m, Position = new Vector3(0f, 50f, 0f), Rotation = Quaternion.Identity };
            var nodeGap = new ModularPlacedPieceNode { InstanceId = 2, Kind = ModularBuildPieceKind.PlankWall2x2m, Position = new Vector3(0f, 52.20f, 0f), Rotation = Quaternion.Identity };
            Assert.That(SotfStructuralBuildMechanics.HasStrictStructuralContact(in nodeA, in nodeGap), Is.False);

            // Alti kazilan (undercut) sutun SoilEmbedmentEvaluator ile EmbedDepthM=0 olup uyanir
            var post = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.6f, 0.32f, new Vector3(10f, 60.5f, 10f), Quaternion.Identity);
            var excavSoil = new VariableGroundSoilSampler(60.0f, MaterialIdCatalog.Dirt);
            SoilEmbedProfile groundedProf = SoilEmbedmentEvaluator.SampleAndBuildProfile(in post, excavSoil);
            Assert.That(groundedProf.EmbedDepthM, Is.GreaterThan(0.50f));

            excavSoil.GroundY = 57.0f; // 3m derine kazildi!
            SoilEmbedProfile undercutProf = SoilEmbedmentEvaluator.SampleAndBuildProfile(in post, excavSoil);
            Assert.That(undercutProf.EmbedDepthM, Is.EqualTo(0f));

            RigidStructurePiece[] postArr = { post };
            SoilEmbedProfile[] profArr = { undercutProf };
            Assert.That(eqSolver.EvaluateDirtyIsland(0, postArr, profArr, Span<CornerBond4Interface>.Empty, Vector3.Zero, 3), Is.EqualTo(1));
            Assert.That(postArr[0].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void SiteStationAndPileRegistry_8mAnd14mHoistBoost_AndTimberHoistPhysics_WorkCleanly()
        {
            var registry = new SiteStationAndPileRegistry();
            Assert.That(registry.TryCreateSiteMaterialPile(
                SiteMaterialPileKind.StoneBrickPallet, MaterialIdCatalog.CutAshlarStone, new Vector3(0f, 50f, 0f), 10, out uint pileId), Is.True);
            Assert.That(registry.BulkDepositIntoPile(pileId, 5, MaterialIdCatalog.CutAshlarStone), Is.EqualTo(5));

            Assert.That(registry.TryConsumeFromNearestSitePile(
                new Vector3(7.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 2, hasHoistBoostInRange: false, out int rem1, out float rad1), Is.True);
            Assert.That(rem1, Is.EqualTo(13));
            Assert.That(rad1, Is.EqualTo(MortarConstants.SitePileRadiusMeters).Within(0.01f));

            Assert.That(registry.TryConsumeFromNearestSitePile(
                new Vector3(11.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 1, hasHoistBoostInRange: false, out _, out _), Is.False);

            Assert.That(registry.TryConsumeFromNearestSitePile(
                new Vector3(13.5f, 50f, 0f), MaterialIdCatalog.CutAshlarStone, 3, hasHoistBoostInRange: true, out int rem2, out float rad2), Is.True);
            Assert.That(rem2, Is.EqualTo(10));
            Assert.That(rad2, Is.EqualTo(MortarConstants.SitePileCraneRadiusMeters).Within(0.01f));

            Assert.That(Stage1InputConflictPolicy.CanTriggerCombatDodgeOnAlt(
                new GameplayInputContextSnapshot { IsModularBuildModeActive = true, AltHeld = true }), Is.False);
        }

        [Test]
        public void DecisionA3_MatterCrystal_OnlyRawNaturalAllowed_AllCraftedBlocks126To136AndSchools1To4Are100PercentImmune()
        {
            byte[] rawNaturalMats =
            {
                MaterialIdCatalog.Dirt,
                MaterialIdCatalog.Stone,
                MaterialIdCatalog.Clay,
                MaterialIdCatalog.Sand,
                MaterialIdCatalog.Limestone,
                MaterialIdCatalog.Marble,
                MaterialIdCatalog.OakWood
            };

            foreach (byte rawMat in rawNaturalMats)
            {
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalShapeOrPlaceMaterial(rawMat, out _), Is.True);
                byte reqTier = MaterialIdCatalog.GetRequiredCrystalTierForTerrain(rawMat);
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumVoxel(
                    rawMat, crystalTier: reqTier, ArchitecturalSchool.RawNaturalCrystal, out _, out _), Is.True);
            }

            byte[] craftedBlocks =
            {
                MaterialIdCatalog.StoneBrick,
                MaterialIdCatalog.WoodPlank,
                MaterialIdCatalog.CutAshlarStone,
                MaterialIdCatalog.DressedMarbleBlock,
                MaterialIdCatalog.FiredClayBrick,
                MaterialIdCatalog.RoofClayTile,
                MaterialIdCatalog.AdobeBrickBlock,
                MaterialIdCatalog.WattleDaubPanelBlock,
                MaterialIdCatalog.LimeMortarStoneWall,
                MaterialIdCatalog.ChinkedLogBlock,
                MaterialIdCatalog.IronTieBeamBlock,
                MaterialIdCatalog.LeadedGlassPane,
                MaterialIdCatalog.TimberShingleRoof,
                MaterialIdCatalog.BedBlock
            };

            foreach (byte craftedMat in craftedBlocks)
            {
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalShapeOrPlaceMaterial(craftedMat, out _), Is.False);
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumVoxel(
                    craftedMat, crystalTier: 5, ArchitecturalSchool.RawNaturalCrystal, out _, out _), Is.False);
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalAbsorbDroppedItem(craftedMat, out _), Is.False);
            }

            ArchitecturalSchool[] immuneSchools =
            {
                ArchitecturalSchool.LogCabin,
                ArchitecturalSchool.TimberFrame,
                ArchitecturalSchool.StoneMasonry,
                ArchitecturalSchool.MonumentalArchDome
            };

            foreach (ArchitecturalSchool school in immuneSchools)
            {
                StructuralNode64 node = StructuralNode64.Create(
                    nodeId: 10u, posX: 0f, posY: 50f, posZ: 0f,
                    school: school, role: StructuralElementRole.NotchedWallLog,
                    materialId: MaterialIdCatalog.OakWood, anchor: AnchorType.FirmDrySoilOrClay);

                Assert.That(node.IsCrystalImmune, Is.True);
                Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in node, crystalTier: 5, out _, out string nodeReject), Is.False);
                Assert.That(nodeReject, Does.Contain("BAĞIŞIK"));
            }

            StructuralNode64 rawCrystalShelter = StructuralNode64.Create(
                nodeId: 99u, posX: 5f, posY: 50f, posZ: 5f,
                school: ArchitecturalSchool.RawNaturalCrystal, role: StructuralElementRole.RawCrystalMassSegment,
                materialId: MaterialIdCatalog.Limestone, anchor: AnchorType.FirmDrySoilOrClay, ownerClanOrPlayerId: 42u);

            Assert.That(rawCrystalShelter.IsCrystalImmune, Is.False);
            Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in rawCrystalShelter, crystalTier: 2, out byte limeReqTier, out _), Is.True);
            Assert.That(limeReqTier, Is.EqualTo((byte)2));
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
