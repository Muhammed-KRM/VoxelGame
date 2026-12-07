#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class ValheimSotfModularBuildTests
    {
        private sealed class FlatGroundSoilSampler : IVoxelSoilSampler
        {
            private readonly float _groundY;
            public FlatGroundSoilSampler(float groundY) => _groundY = groundY;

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

        [Test]
        public void AllThirteenModularGlbAssets_IncludingGableWall45Deg_ExistWithColor0_AndZeroEmbeddedTextures()
        {
            Assert.That(ValheimSotfModularGraphSolver.ModularPieceCount, Is.EqualTo(13));

            string[] expectedFileNames =
            {
                "mod_log_beam_2m.glb",
                "mod_log_pillar_3m.glb",
                "mod_plank_wall_2x2m.glb",
                "mod_plank_doorway_2x2m.glb",
                "mod_plank_window_2x2m.glb",
                "mod_plank_floor_2x2m.glb",
                "mod_stone_foundation_2x2m.glb",
                "mod_stone_arch_pillar_3m.glb",
                "mod_roof_rafter_26deg_2x2m.glb",
                "mod_roof_rafter_45deg_2x2m.glb",
                "mod_roof_ridge_2m.glb",
                "mod_diagonal_brace_2m.glb",
                "mod_gable_wall_45deg_2m.glb"
            };

            for (int i = 0; i < ValheimSotfModularGraphSolver.ModularPieceCount; i++)
            {
                ModularBuildPieceKind kind = (ModularBuildPieceKind)i;
                Assert.That(ValheimSotfModularGraphSolver.GetPieceGlbFileName(kind), Is.EqualTo(expectedFileNames[i]));
                Assert.That(ValheimSotfModularGraphSolver.ResolveModularGlbFileName(kind), Is.EqualTo(expectedFileNames[i]));

                ModularGlbAuditReport report = ValheimSotfModularGraphSolver.AuditModularGlbFile(kind);
                Assert.That(report.ExistsOnDisk, Is.True, $"Missing modular GLB for {kind} ({report.ResolvedPath})");
                Assert.That(report.HasValidGlbHeader, Is.True, $"Invalid glTF 2.0 binary header in {expectedFileNames[i]}");
                Assert.That(report.HasPositionAttribute, Is.True, $"Missing POSITION in {expectedFileNames[i]}");
                Assert.That(report.HasNormalAttribute, Is.True, $"Missing NORMAL in {expectedFileNames[i]}");
                Assert.That(report.HasColor0Attribute, Is.True, $"Missing UV-free COLOR_0 vertex colors in {expectedFileNames[i]}");
                Assert.That(report.EmbeddedTextureCount, Is.EqualTo(0), $"Expected 0 embedded textures in {expectedFileNames[i]}");
                Assert.That(report.EmbeddedImageCount, Is.EqualTo(0), $"Expected 0 embedded images in {expectedFileNames[i]}");
                Assert.That(report.FileSizeBytes, Is.GreaterThan(8_000L), $"Unexpectedly small GLB for {expectedFileNames[i]}");
            }
        }

        [Test]
        public void AllFourOrganicFloraGlbAssets_ExistWithColor0_AndZeroEmbeddedTextures()
        {
            Assert.That(OrganicTreeCanopyVisualSystem.FloraAssetCount, Is.EqualTo(4));

            string[] expectedFloraFiles =
            {
                "flora_nordic_pine_canopy.glb",
                "flora_snow_pine_canopy.glb",
                "flora_ancient_oak_canopy.glb",
                "flora_tree_root_buttress.glb"
            };

            for (int i = 0; i < OrganicTreeCanopyVisualSystem.FloraAssetCount; i++)
            {
                OrganicFloraKind kind = (OrganicFloraKind)i;
                Assert.That(OrganicTreeCanopyVisualSystem.GetFloraGlbFileName(kind), Is.EqualTo(expectedFloraFiles[i]));

                FloraGlbAuditReport report = OrganicTreeCanopyVisualSystem.AuditFloraGlbFile(kind);
                Assert.That(report.ExistsOnDisk, Is.True, $"Missing flora GLB for {kind} ({report.ResolvedPath})");
                Assert.That(report.HasValidGlbHeader, Is.True, $"Invalid glTF 2.0 binary header in {expectedFloraFiles[i]}");
                Assert.That(report.HasPositionAttribute, Is.True, $"Missing POSITION in {expectedFloraFiles[i]}");
                Assert.That(report.HasNormalAttribute, Is.True, $"Missing NORMAL in {expectedFloraFiles[i]}");
                Assert.That(report.HasColor0Attribute, Is.True, $"Missing COLOR_0 vertex colors in {expectedFloraFiles[i]}");
                Assert.That(report.EmbeddedTextureCount, Is.EqualTo(0), $"Expected 0 embedded textures in {expectedFloraFiles[i]}");
                Assert.That(report.EmbeddedImageCount, Is.EqualTo(0), $"Expected 0 embedded images in {expectedFloraFiles[i]}");
                Assert.That(report.FileSizeBytes, Is.GreaterThan(12_000L), $"Unexpectedly small flora GLB for {expectedFloraFiles[i]}");
            }
        }

        [Test]
        public void OrganicTreeCanopyVisualSystem_SpawnsBiomes_RemovesFelledTrees_AndReusesPoolWithZeroGc()
        {
            Assert.That(
                OrganicTreeCanopyVisualSystem.SelectCanopyKindForTree(biomeId: 0, isPine: false, crownBaseY: 102f),
                Is.EqualTo(OrganicFloraKind.AncientOakCanopy));
            Assert.That(
                OrganicTreeCanopyVisualSystem.SelectCanopyKindForTree(biomeId: 5, isPine: true, crownBaseY: 100f),
                Is.EqualTo(OrganicFloraKind.NordicPineCanopy));
            Assert.That(
                OrganicTreeCanopyVisualSystem.SelectCanopyKindForTree(biomeId: 4, isPine: true, crownBaseY: 114f),
                Is.EqualTo(OrganicFloraKind.SnowPineCanopy));

            var treeSys = new OrganicTreeCanopyVisualSystem();
            ReadOnlySpan<OrganicTreePlacementSpec> specs = stackalloc OrganicTreePlacementSpec[]
            {
                new OrganicTreePlacementSpec(worldX: 4.5f, baseY: 96f, crownBaseY: 103f, worldZ: 11.5f, trunkHeight: 7, biomeId: 0, isPine: false),
                new OrganicTreePlacementSpec(worldX: 12.5f, baseY: 97f, crownBaseY: 105f, worldZ: 11.5f, trunkHeight: 8, biomeId: 4, isPine: true)
            };

            int spawned = treeSys.SpawnOrSyncChunkTrees(0, 0, specs);
            Assert.That(spawned, Is.EqualTo(2));
            Assert.That(treeSys.ActiveTreeCount, Is.EqualTo(2));

            int felled = treeSys.NotifyTreeTruncatedOrFelledAt(wx: 4, wy: 98, wz: 11);
            Assert.That(felled, Is.EqualTo(1));
            Assert.That(treeSys.ActiveTreeCount, Is.EqualTo(1));

            int released = treeSys.ReleaseChunkTrees(0, 0);
            Assert.That(released, Is.EqualTo(1));
            Assert.That(treeSys.ActiveTreeCount, Is.EqualTo(0));

            _ = treeSys.SpawnOrSyncChunkTrees(0, 0, specs);
            _ = treeSys.ReleaseChunkTrees(0, 0);

            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int iter = 0; iter < 64; iter++)
            {
                _ = treeSys.SpawnOrSyncChunkTrees(0, 0, specs);
                _ = treeSys.ReleaseChunkTrees(0, 0);
            }
            long memDelta = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Assert.That(memDelta, Is.EqualTo(0L), $"Expected 0 B steady-state GC allocation in OrganicTreeCanopyVisualSystem, got {memDelta} B");
        }

        [Test]
        public void Individual024x0045x220Planks_And_RoofSheathing_AreBoxShaped_NonOverlapping_AndSupportedByJoistBeams()
        {
            const float groundY = 96.0f;
            Quaternion horizZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);

            RigidStructurePiece postA = RigidStructurePiece.Create(1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.4f, 0.30f, new Vector3(-1.0f, groundY + 1.2f, -1.0f), Quaternion.Identity);
            postA.Flags |= 2;
            RigidStructurePiece postB = RigidStructurePiece.Create(2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.4f, 0.30f, new Vector3(-1.0f, groundY + 1.2f, 1.0f), Quaternion.Identity);
            postB.Flags |= 2;
            RigidStructurePiece joist = RigidStructurePiece.Create(3u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 2.4f, 0.24f, new Vector3(-1.0f, groundY + 2.45f, 0.0f), horizZ);

            // 2 adet yan yana 0.24 x 0.045 x 2.20m doseme kalasi (0.005m dilatasyon boslugu ile cakismasiz)
            RigidStructurePiece plank0 = RigidStructurePiece.Create(4u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.24f, new Vector3(-1.0f, groundY + 2.5925f, -0.125f), Quaternion.Identity);
            plank0.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);
            RigidStructurePiece plank1 = RigidStructurePiece.Create(5u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.24f, new Vector3(-1.0f, groundY + 2.5925f, 0.125f), Quaternion.Identity);
            plank1.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            // 45° cati kaplama kalasi (RoofSheathing: 0.24 x 0.045 x 2.20m)
            RigidStructurePiece sheathing = RigidStructurePiece.Create(
                6u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine, 2.20f, 0.24f,
                new Vector3(-1.0f, groundY + 3.40f, 0.0f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.25f));
            sheathing.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);

            Assert.That(UniversalCollisionAndSupportSolver.IsBoxShape(in plank0), Is.True);
            Assert.That(UniversalCollisionAndSupportSolver.IsBoxShape(in sheathing), Is.True);

            OrientedBox3D obb0 = OrientedBox3D.FromPiece(in plank0);
            OrientedBox3D obb1 = OrientedBox3D.FromPiece(in plank1);
            Assert.That(UniversalCollisionAndSupportSolver.TryTestObbVsObb(in obb0, in obb1, out _, out _), Is.False,
                "Adjacent 0.24m planks spaced at 0.25m centers must have zero interpenetration!");

            RigidStructurePiece[] pieces = { postA, postB, joist, plank0, plank1 };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in postA, in joist, new Vector3(-1.0f, groundY + 2.4f, -1.0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(2u, in postB, in joist, new Vector3(-1.0f, groundY + 2.4f, 1.0f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.SideMortisePegged),
                ReducedAemBondEvaluator.CreateInterface(3u, in joist, in plank0, new Vector3(-1.0f, groundY + 2.57f, -0.125f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(4u, in joist, in plank1, new Vector3(-1.0f, groundY + 2.57f, 0.125f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            var eqSolver = new TimberStaticEquilibriumSolver();
            Assert.That(eqSolver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));
            Assert.That(pieces[3].State, Is.EqualTo(RigidTimberState.StaticAnchored));
            Assert.That(pieces[4].State, Is.EqualTo(RigidTimberState.StaticAnchored));
        }

        [Test]
        public void SupportRemovalCascade_BreakingPost_DetachesUpperPlanksAndRafterWith3DGravityAndAngularTumble()
        {
            const float groundY = 96.0f;
            var eqSolver = new TimberStaticEquilibriumSolver();
            var xpbd = new XpbdRigidTimberSolver();
            var soil = new FlatGroundSoilSampler(groundY);

            RigidStructurePiece post = RigidStructurePiece.Create(101u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 2.8f, 0.34f, new Vector3(10f, groundY + 1.4f, 10f), Quaternion.Identity);
            post.Flags |= 2;
            RigidStructurePiece plank = RigidStructurePiece.Create(102u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.24f, new Vector3(10f, groundY + 2.85f, 10f), Quaternion.Identity);
            plank.HalfExtents = new Vector3(1.10f, 0.0225f, 0.12f);
            RigidStructurePiece rafter = RigidStructurePiece.Create(
                103u, RigidTimberPieceKind.Rafter, TimberWoodSpecies.Pine, 2.60f, 0.22f,
                new Vector3(10.4f, groundY + 3.80f, 10f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.25f));

            RigidStructurePiece[] tower = { post, plank, rafter };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(1u, in post, in plank, new Vector3(10f, groundY + 2.82f, 10f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed),
                ReducedAemBondEvaluator.CreateInterface(2u, in plank, in rafter, new Vector3(10f, groundY + 2.88f, 10f), Vector3.UnitY, 0.12f, 0.12f, TimberJoineryKind.IronNailed)
            };

            Assert.That(eqSolver.EvaluateDirtyIsland(0, tower, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1), Is.EqualTo(0));

            float startRafterY = tower[2].Position.Y;
            Quaternion startRafterRot = tower[2].Rotation;

            // Alt direk kirilir -> ust kalas ve mertek kaskadla DynamicActive olur ve XPBD ile 3B devrilerek duser
            tower[0].State = RigidTimberState.DynamicActive;
            tower[0].Flags = 0;
            bonds[0].IsActive = 0;

            int cascaded = eqSolver.EvaluateDirtyIsland(0, tower, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2);
            Assert.That(cascaded, Is.EqualTo(2));
            Assert.That(tower[1].State, Is.EqualTo(RigidTimberState.DynamicActive));
            Assert.That(tower[2].State, Is.EqualTo(RigidTimberState.DynamicActive));
            tower[2].AngularVelocity = new Vector3(0.9f, 0.2f, -1.3f);

            RigidStructurePiece[] falling = { tower[1], tower[2] };
            falling[1].AngularVelocity = tower[2].AngularVelocity;
            for (int step = 0; step < 20; step++)
            {
                xpbd.StepActiveDynamics(falling, bonds, soil, 0.02f, 10 + step);
            }

            Assert.That(falling[1].Position.Y, Is.LessThan(startRafterY - 0.30f), "Detached rafter must fall downward under 3D gravity.");
            float quatDot = MathF.Abs(Quaternion.Dot(startRafterRot, falling[1].Rotation));
            Assert.That(quatDot, Is.LessThan(0.9995f), "Detached rafter must tumble under 3D angular velocity.");
        }

        [Test]
        public void WorldGen_StarterValleyHasZeroScatteredHouses_AndNaturalTreesHaveZeroCubeLeafVoxels()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            SettlementLayoutSystem.ClearThreadCacheForTests();

            Assert.That(StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(0, 0, out _), Is.False);
            Assert.That(StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(-2, -1, out _), Is.False);
            Assert.That(StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(1, 1, out _), Is.False);
            Assert.That(StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(2, -2, out _), Is.False);

            var (treeChunkVoxels, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(0, 0);
            int cubeLeafCount = 0;
            int trunkVoxelCount = 0;
            for (int y = 90; y < StratocraftFloatingIslandWorldGen.MaxEditableVoxelY; y++)
            {
                int yBase = y << 8;
                for (int col = 0; col < 256; col++)
                {
                    uint raw = treeChunkVoxels[yBase | col];
                    if (raw == 0u || VoxelBitUtility.GetOriginState(raw) != BlokKokenDurumu.DogalKutle) continue;
                    byte mat = VoxelBitUtility.GetMaterialId(raw);
                    byte shp = VoxelBitUtility.GetShapeId(raw);
                    if (shp == 1 && (mat == MaterialIdCatalog.Grass || mat == MaterialIdCatalog.GlowingMoss))
                    {
                        cubeLeafCount++;
                    }
                    else if (shp == 2 && (mat == MaterialIdCatalog.OakWood || mat == MaterialIdCatalog.Ironwood || mat == MaterialIdCatalog.SpiritWood))
                    {
                        trunkVoxelCount++;
                    }
                }
            }
            Assert.That(cubeLeafCount, Is.EqualTo(0), "BuildVoxelTree must not stamp 1m3 green cube leaf voxels!");
            Assert.That(trunkVoxelCount, Is.GreaterThanOrEqualTo(6), "BuildVoxelTree must preserve natural voxel tree trunks for felling!");
        }
    }
}
