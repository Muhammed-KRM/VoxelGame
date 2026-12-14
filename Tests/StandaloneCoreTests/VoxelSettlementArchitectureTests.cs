#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class VoxelSettlementArchitectureTests
    {
        private const int ChunkVoxelLen = 16 * 16 * 256;

        private static (uint[] voxels, ushort[] fluids) GenerateFullChunk(int cx, int cz)
        {
            uint[] voxels = new uint[ChunkVoxelLen];
            ushort[] fluids = new ushort[ChunkVoxelLen];
            StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunkInto(cx, cz, voxels, fluids);
            return (voxels, fluids);
        }

        [Test]
        public void WorldGen_ZeroStaticVoxelHouseCubes_PreservesCurtainWallsLanternsAndFarmFences()
        {
            // 1) Koy evi parseli (0, -9): statik voksel ev kubu veya mikro-voksel (ShapeID 63) mobilya ASLA basilmamali!
            var (villageVox, _) = GenerateFullChunk(0, -9);
            int legacyHouseBlocks = 0;
            for (int i = 0; i < villageVox.Length; i++)
            {
                uint raw = villageVox[i];
                if (raw == 0u) continue;
                byte shape = VoxelBitUtility.GetShapeId(raw);
                if (shape == VoxelBitUtility.ChiseledMicroVoxelShapeId ||
                    shape == ArchitecturalShapeCatalog.KitRoofShingle45 ||
                    shape == ArchitecturalShapeCatalog.KitDiningTable ||
                    shape == ArchitecturalShapeCatalog.KitBedHeadboard ||
                    shape == ArchitecturalShapeCatalog.KitStorageChest)
                {
                    legacyHouseBlocks++;
                }
            }
            Assert.That(legacyHouseBlocks, Is.EqualTo(0),
                "WorldGen must NOT stamp static voxel house cubes or legacy micro-voxel furniture into village chunks.");

            // 2) Metropol dis perde sur halkasi korunmali (City center (0, 36), min offset -23 -> cz = 13, cx = 4)
            Assert.That(SettlementLayoutSystem.TryGetSettlementCoveringChunk(0, 36, out SettlementDescriptor city), Is.True);
            int wallCx = city.CenterChunkX + 4;
            int wallCz = city.CenterChunkZ + MacroCityDistrictPlanner.CurtainWallMinOffset;
            var (wallVox, _) = GenerateFullChunk(wallCx, wallCz);
            int merlonCount = 0;
            int rusticatedCount = 0;
            for (int i = 0; i < wallVox.Length; i++)
            {
                uint raw = wallVox[i];
                if (raw == 0u) continue;
                byte shape = VoxelBitUtility.GetShapeId(raw);
                if (shape == ArchitecturalShapeCatalog.BattlementMerlon) merlonCount++;
                else if (shape == ArchitecturalShapeCatalog.KitRusticatedStoneWall) rusticatedCount++;
            }
            Assert.That(rusticatedCount, Is.GreaterThan(20), "City outer curtain wall stone courses must be preserved.");
            Assert.That(merlonCount, Is.GreaterThan(0), "City curtain wall battlement merlons must be preserved.");

            // 3) Tarla parseli cit ve ekinleri korunmali (Guney Koyu icinde bir tarla chunk'i bul)
            Assert.That(SettlementLayoutSystem.TryGetSettlementCoveringChunk(0, -9, out SettlementDescriptor village), Is.True);
            bool foundFarmChunk = false;
            int farmFenceOrCropCount = 0;
            for (int dz = -village.FootprintRadiusChunks; dz <= village.FootprintRadiusChunks && !foundFarmChunk; dz++)
            {
                for (int dx = -village.FootprintRadiusChunks; dx <= village.FootprintRadiusChunks && !foundFarmChunk; dx++)
                {
                    if (!SettlementLayoutSystem.IsFarmPlotChunk(in village, dx, dz)) continue;
                    foundFarmChunk = true;
                    var (farmVox, _) = GenerateFullChunk(village.CenterChunkX + dx, village.CenterChunkZ + dz);
                    for (int i = 0; i < farmVox.Length; i++)
                    {
                        uint raw = farmVox[i];
                        if (raw != 0u && VoxelBitUtility.GetShapeId(raw) == ArchitecturalShapeCatalog.KitWellAndFence)
                        {
                            farmFenceOrCropCount++;
                        }
                    }
                }
            }
            Assert.That(foundFarmChunk, Is.True, "Village must contain at least one farm plot chunk.");
            Assert.That(farmFenceOrCropCount, Is.GreaterThan(20), "Farm plot fences and 3D crops must be preserved.");
        }

        [Test]
        public void UnifiedSettlementStructureSpawner_SpawnsCanonicalPlanksBeamsFixtures_AndEmitsDistantLod()
        {
            var spawner = new UnifiedSettlementStructureSpawner();
            var sink = new SettlementPhysicalBufferSink();
            var horizonEntries = new List<SettlementHorizonLodEntry>(64);

            // Guney Koyu merkezine (chunk 0, -9 -> dunya Z ~ -144) odaklan
            var villageFocus = new Vector3(8f, 100f, -144f);
            int spawnedFirst = spawner.SyncVisibleSettlements(
                sink,
                villageFocus,
                horizonEntries,
                lod0RadiusMeters: UnifiedSettlementStructureSpawner.Lod0PhysicalRadiusMeters,
                lod2RadiusMeters: UnifiedSettlementStructureSpawner.Lod2HorizonRadiusMeters);

            Assert.That(spawnedFirst, Is.GreaterThan(0), "Starting showcase village within 96m LOD0 must materialize physical buildings.");

            // Idempotentlik: ayni odakta ikinci cagri sifir yeni bina uretmeli
            int spawnedSecond = spawner.SyncVisibleSettlements(sink, villageFocus, horizonEntries);
            Assert.That(spawnedSecond, Is.EqualTo(0), "SyncVisibleSettlements must be idempotent for already spawned sites.");

            // Fiziksel parca envanteri: direk, kiris, 0.24x0.045x2.20m kalas & cati kaplamasi, 0 Flags |= 2!
            int postCount = 0;
            int beamCount = 0;
            int floorPlankCount = 0;
            int roofSheathingCount = 0;
            int nailedPlanks = 0;

            for (int i = 0; i < sink.Pieces.Count; i++)
            {
                RigidStructurePiece p = sink.Pieces[i];
                switch (p.Kind)
                {
                    case RigidTimberPieceKind.Post:
                        postCount++;
                        break;
                    case RigidTimberPieceKind.Beam:
                        beamCount++;
                        break;
                    case RigidTimberPieceKind.Plank:
                    case RigidTimberPieceKind.RoofSheathing:
                        if (p.Kind == RigidTimberPieceKind.Plank) floorPlankCount++;
                        else roofSheathingCount++;

                        Assert.That(p.Flags & 2, Is.EqualTo(0),
                            $"Plank/RoofSheathing piece {p.PieceId} must NEVER use Flags |= 2 fake ground anchor!");
                        float plankLen = p.HalfExtents.X * 2f;
                        float plankThick = p.HalfExtents.Y * 2f;
                        float plankWidth = p.HalfExtents.Z * 2f;
                        Assert.That(plankLen, Is.InRange(0.25f, UnifiedSettlementStructureSpawner.CanonicalPlankLengthM + 0.005f),
                            $"Bay-clamped plank length must be within [0.25, {UnifiedSettlementStructureSpawner.CanonicalPlankLengthM}]m to prevent coplanar Z-fighting.");
                        Assert.That(plankThick, Is.EqualTo(UnifiedSettlementStructureSpawner.CanonicalPlankThicknessM).Within(0.005f));
                        bool isCanonicalOrRidgeCapWidth =
                            MathF.Abs(plankWidth - UnifiedSettlementStructureSpawner.CanonicalPlankWidthM) <= 0.005f ||
                            (p.Kind == RigidTimberPieceKind.RoofSheathing &&
                             MathF.Abs(plankWidth - UnifiedSettlementStructureSpawner.RidgeCapWidthM) <= 0.005f);
                        Assert.That(isCanonicalOrRidgeCapWidth, Is.True,
                            $"Unexpected plank/sheathing width {plankWidth:F3}m (expected {UnifiedSettlementStructureSpawner.CanonicalPlankWidthM:F3}m or ridge cap {UnifiedSettlementStructureSpawner.RidgeCapWidthM:F3}m).");
                        if (sink.BoxNailPairCounts[i] >= 2) nailedPlanks++;
                        break;
                }
            }

            Assert.That(postCount, Is.GreaterThanOrEqualTo(6));
            Assert.That(sink.SoilProfiles.Count, Is.EqualTo(postCount), "Every settlement post must have a real SoilEmbedProfile.");
            Assert.That(beamCount, Is.GreaterThanOrEqualTo(5));
            Assert.That(floorPlankCount, Is.GreaterThan(10));
            Assert.That(roofSheathingCount, Is.GreaterThan(10));
            Assert.That(nailedPlanks, Is.EqualTo(floorPlankCount + roofSheathingCount));

            // Etkilesimli ic mekan mobilyalari (HingedWoodDoor, BedFrame, StorageChest, TableAndBench)
            bool hasDoor = false, hasBed = false, hasChest = false, hasTable = false;
            for (int i = 0; i < sink.Fixtures.Count; i++)
            {
                switch (sink.Fixtures[i].Kind)
                {
                    case TimberInteriorCraftKind.HingedWoodDoor: hasDoor = true; break;
                    case TimberInteriorCraftKind.BedFrame: hasBed = true; break;
                    case TimberInteriorCraftKind.StorageChest: hasChest = true; break;
                    case TimberInteriorCraftKind.TableAndBench: hasTable = true; break;
                }
            }
            Assert.That(hasDoor && hasBed && hasChest && hasTable, Is.True,
                "Settlement houses must spawn interactive HingedWoodDoor, BedFrame, StorageChest, and TableAndBench fixtures.");

            // Uzak LOD1/LOD2 ufuk siluetleri (ornegin Bati Kasabasi veya Kuzey Sehir menzilinde)
            var farHorizon = new List<SettlementHorizonLodEntry>(64);
            var farSpawner = new UnifiedSettlementStructureSpawner();
            farSpawner.SyncVisibleSettlements(
                new SettlementPhysicalBufferSink(),
                new Vector3(0f, 100f, 0f),
                farHorizon,
                lod0RadiusMeters: 64f,
                lod2RadiusMeters: 512f);
            Assert.That(farHorizon.Count, Is.GreaterThan(0),
                "Distant settlements outside LOD0 must emit lightweight LOD1/LOD2 horizon silhouette entries.");
        }

        [Test]
        public void UnifiedSettlementStructureSpawner_ChoppingLoadBearingFloorBeam_CollapsesOverheadPlanks()
        {
            var site = new UnifiedSettlementSiteSpec(
                chunkX: 0,
                chunkZ: -9,
                archetype: UnifiedSettlementArchetype.VillageHouseLogForest,
                tier: SettlementTier.Village,
                biomeId: 0,
                worldCenterX: 8.0f,
                worldBaseY: 100.0f,
                worldCenterZ: -136.0f,
                yawDegrees: 0f,
                footprintHalfExtentX: 3.2f,
                footprintHalfExtentZ: 2.2f,
                deterministicSeed: 4242u,
                isRuin: false,
                storyCount: 1);

            var spawner = new UnifiedSettlementStructureSpawner();
            var sink = new SettlementPhysicalBufferSink();
            int spawnedPieces = spawner.SpawnSingleSitePhysical(in site, sink);
            Assert.That(spawnedPieces, Is.GreaterThan(30));

            RigidStructurePiece[] pieces = sink.Pieces.ToArray();
            SoilEmbedProfile[] soils = sink.SoilProfiles.ToArray();
            CornerBond4Interface[] bonds = sink.Bonds.ToArray();
            int islandId = pieces[0].IslandId;

            // 1) Saglam yerlesim evi gercek TimberStaticEquilibriumSolver altinda 0 cokme ile ayakta durmali
            var solver = new TimberStaticEquilibriumSolver();
            int initialWoken = solver.EvaluateDirtyIsland(islandId, pieces, soils, bonds, Vector3.Zero, currentTick: 1);
            Assert.That(initialWoken, Is.EqualTo(0), "Intact physical settlement house must stand with zero collapsed pieces.");

            // 2) Zemin tasiyici orta kirisi (Beam, Y ~ 100.22, X ~ 8.0) baltayla kes!
            int targetBeamIdx = -1;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Kind == RigidTimberPieceKind.Beam &&
                    MathF.Abs(pieces[i].Position.Y - 100.22f) < 0.25f &&
                    MathF.Abs(pieces[i].Position.X - 8.0f) < 0.35f)
                {
                    targetBeamIdx = i;
                    break;
                }
            }
            Assert.That(targetBeamIdx, Is.GreaterThanOrEqualTo(0), "Center load-bearing floor joist must exist.");

            uint choppedBeamId = pieces[targetBeamIdx].PieceId;
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(bonds, choppedBeamId);
            pieces[targetBeamIdx].State = RigidTimberState.DynamicActive;
            pieces[targetBeamIdx].InvMass = 1.0f / MathF.Max(1.0f, pieces[targetBeamIdx].MassKg);

            // 3) Dengeyi yeniden coz: kesilen kirisin ustundeki 0.24x0.045x2.20m zemin kalaslari gercekten cokmeli!
            int collapsedAfterChop = solver.EvaluateDirtyIsland(islandId, pieces, soils, bonds, Vector3.Zero, currentTick: 2);
            int collapsedFloorPlanks = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Kind == RigidTimberPieceKind.Plank &&
                    pieces[i].State == RigidTimberState.DynamicActive)
                {
                    collapsedFloorPlanks++;
                }
            }

            Assert.That(collapsedAfterChop, Is.GreaterThan(0),
                "Chopping a settlement load-bearing floor joist must wake unsupported pieces.");
            Assert.That(collapsedFloorPlanks, Is.GreaterThan(0),
                "Overhead 0.24x0.045x2.20m floor planks resting on the chopped joist must collapse to DynamicActive!");
        }

        [Test]
        public void BloomeryTopologicalValidator_EnforcesHollow3DCavity_ReportsLeak_ScalesCapacity_AndRejectsSolidPile()
        {
            Span<int> matched = stackalloc int[32];

            // 1) Ici bos tas+kil halka -> gecerli topoloji, pozitif ic hacim ve kapasite
            var hollowRing = new LoosePartPoint[15];
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (MathF.PI * 0.25f);
                hollowRing[i] = new LoosePartPoint
                {
                    InstanceId = 10 + i,
                    Kind = LooseBuildPartKind.RoughStoneChunk,
                    Position = new Vector3(MathF.Cos(ang) * 0.48f, (i & 1) == 0 ? 0.02f : 0.42f, MathF.Sin(ang) * 0.48f)
                };
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = i * (MathF.PI / 3f);
                hollowRing[8 + i] = new LoosePartPoint
                {
                    InstanceId = 30 + i,
                    Kind = LooseBuildPartKind.ClayLump,
                    Position = new Vector3(MathF.Cos(ang) * 0.44f, 0.25f, MathF.Sin(ang) * 0.44f)
                };
            }
            hollowRing[14] = new LoosePartPoint
            {
                InstanceId = 50,
                Kind = LooseBuildPartKind.ClayTuyerePipe,
                Position = new Vector3(0.48f, 0.10f, 0f)
            };

            MindValidationResult validRes = MindStructureClusterValidator.ValidateCluster(
                MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, hollowRing, matched);
            Assert.That(validRes.IsValid, Is.True, validRes.FeedbackMessage);
            Assert.That(validRes.CavityCellCount, Is.GreaterThan(0));
            Assert.That(validRes.SmeltingCapacityMultiplier, Is.GreaterThanOrEqualTo(1.0f));
            Assert.That(validRes.MaxTempC, Is.GreaterThan(1000f));

            // 2) Merkezi dolu katı taş yığını -> KESINLIKLE REDDEDILMELI!
            var solidPile = new LoosePartPoint[14];
            for (int i = 0; i < 8; i++)
            {
                solidPile[i] = new LoosePartPoint
                {
                    InstanceId = 100 + i,
                    Kind = LooseBuildPartKind.RoughStoneChunk,
                    Position = new Vector3((i - 3.5f) * 0.015f, 0.02f, 0f)
                };
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = i * (MathF.PI / 3f);
                solidPile[8 + i] = new LoosePartPoint
                {
                    InstanceId = 200 + i,
                    Kind = LooseBuildPartKind.ClayLump,
                    Position = new Vector3(MathF.Cos(ang) * 0.12f, 0.04f, MathF.Sin(ang) * 0.12f)
                };
            }
            MindValidationResult solidRes = MindStructureClusterValidator.ValidateCluster(
                MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, solidPile, matched);
            Assert.That(solidRes.IsValid, Is.False, "Solid stone pile with no hollow interior cavity must be rejected!");

            // 3) Dogrudan 3B topoloji izgarasi: kucuk vs buyuk kapali firin kapasite olceklemesi + sizinti koordinati + port zorunlulugu
            var smallGrid = new DenseTopologicalCellGrid(9, 9, 9);
            smallGrid.BuildHollowFurnaceBox(2, 1, 2, 4, 4, 4); // 1x2x1 = 2 ic hacim hucresi
            TopologicalValidationResult smallTopo = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(smallGrid, 3, 2, 3);
            Assert.That(smallTopo.IsValid, Is.True, smallTopo.Feedback);

            var largeGrid = new DenseTopologicalCellGrid(11, 11, 11);
            largeGrid.BuildHollowFurnaceBox(2, 1, 2, 6, 6, 6); // 3x4x3 = 36 ic hacim hucresi
            TopologicalValidationResult largeTopo = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(largeGrid, 4, 2, 4);
            Assert.That(largeTopo.IsValid, Is.True, largeTopo.Feedback);
            Assert.That(largeTopo.CavityCellCount, Is.GreaterThan(smallTopo.CavityCellCount));
            Assert.That(largeTopo.CapacityMultiplier, Is.GreaterThan(smallTopo.CapacityMultiplier),
                "Smelting capacity must scale with enclosed 3D interior volume.");
            Assert.That(largeTopo.ComputedMaxTempC, Is.GreaterThan(smallTopo.ComputedMaxTempC));

            // 4) Duvar deligi (sizinti) -> LeakDetected == true ve sizinti koordinati raporlanmali
            smallGrid.SetCell(4, 2, 3, TopologicalCellKind.EmptyAir);
            TopologicalValidationResult leakTopo = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(smallGrid, 3, 2, 3);
            Assert.That(leakTopo.IsValid, Is.False);
            Assert.That(leakTopo.LeakDetected, Is.True, "Open hole in furnace wall must trigger bounded BFS leak detection.");

            // 5) Baca veya tuyere portu eksik firin -> reddedilmeli
            var noTuyereGrid = new DenseTopologicalCellGrid(9, 9, 9);
            noTuyereGrid.BuildHollowFurnaceBox(2, 1, 2, 4, 4, 4);
            noTuyereGrid.SetCell(2, 2, 3, TopologicalCellKind.ValidShell); // tuyere portunu kapat
            TopologicalValidationResult noTuyereTopo = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(noTuyereGrid, 3, 2, 3);
            Assert.That(noTuyereTopo.IsValid, Is.False, "Furnace missing air intake tuyere port must fail validation.");
        }
    }
}
