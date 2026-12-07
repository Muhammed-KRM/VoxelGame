#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// PT-02 (3 Katmanli Gercekci Yerlesimler: Koy / Kasaba / Sehir + Daginik Ev Spam'inin Kaldirilmasi) ve
    /// PT-05 (Tekil RigidStructurePiece + UniversalWorldSurfaceResolver + TimberStaticEquilibriumSolver Carpisma ve Destek) testleri.
    /// </summary>
    [TestFixture]
    public sealed class SettlementAndBuildingCollisionTests
    {
        [SetUp]
        public void SetUp()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode = true;
            SettlementLayoutSystem.ClearThreadCacheForTests();
        }

        [Test]
        public void ScatteredHouseSpam_IsEliminated_AndStarterValleyHasZeroRandomHouses()
        {
            for (int cz = -3; cz <= 3; cz++)
            {
                for (int cx = -3; cx <= 3; cx++)
                {
                    Assert.That(
                        StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(cx, cz, out _),
                        Is.False,
                        $"Starter valley chunk ({cx},{cz}) must not spawn random scattered houses!");
                }
            }

            int totalScanned = 0;
            int chunksWithSites = 0;
            int orphanHouseChunksOutsideSettlement = 0;

            for (int cz = -24; cz < 24; cz++)
            {
                for (int cx = -24; cx < 24; cx++)
                {
                    totalScanned++;
                    bool hasSite = StratocraftFloatingIslandWorldGen.TryGetChunkModularStructureSite(cx, cz, out _);
                    if (!hasSite) continue;

                    chunksWithSites++;
                    if (!SettlementLayoutSystem.TryGetSettlementCoveringChunk(cx, cz, out _))
                    {
                        orphanHouseChunksOutsideSettlement++;
                    }
                }
            }

            Assert.That(orphanHouseChunksOutsideSettlement, Is.EqualTo(0),
                "Every settlement building chunk must belong to an organized Village, Town, or City settlement!");
            Assert.That(chunksWithSites, Is.GreaterThan(30),
                "World must still contain rich settlements (Village, Town, City).");
            Assert.That((float)chunksWithSites / totalScanned, Is.LessThan(0.15f),
                "Settlements must remain clustered rather than scattered across every chunk!");
        }

        [Test]
        public void ThreeTierSettlements_VillageTownCity_PopulateUnifiedChunkSites_WithRoadsPlazasWellsAndFarms()
        {
            // 1) KOY (Village) — MacroRegion (0, 0)
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, 0, out SettlementDescriptor village), Is.True);
            Assert.That(village.Tier, Is.EqualTo(SettlementTier.Village));

            var villageCounts = CountUnifiedArchetypes(in village, out int villageRoadChunks, out int villageFarmChunks);
            int villageHouses = GetCount(villageCounts, UnifiedSettlementArchetype.VillageHouse) +
                                GetCount(villageCounts, UnifiedSettlementArchetype.VillageHouseLogForest) +
                                GetCount(villageCounts, UnifiedSettlementArchetype.VillageHouseStoneHighland) +
                                GetCount(villageCounts, UnifiedSettlementArchetype.VillageHouseMixedTimber) +
                                GetCount(villageCounts, UnifiedSettlementArchetype.VillageHouseAdobeEarth) +
                                GetCount(villageCounts, UnifiedSettlementArchetype.TownHouseTwoStory);

            Assert.That(villageHouses, Is.GreaterThanOrEqualTo(4), "Village must have aligned residential houses.");
            Assert.That(GetCount(villageCounts, UnifiedSettlementArchetype.VillageWell), Is.GreaterThanOrEqualTo(1), "Village must have a central square well.");
            Assert.That(GetCount(villageCounts, UnifiedSettlementArchetype.WindmillTower), Is.GreaterThanOrEqualTo(1), "Village must have a windmill.");
            Assert.That(villageFarmChunks, Is.GreaterThanOrEqualTo(2), "Village must have farm plots.");
            Assert.That(villageRoadChunks, Is.GreaterThanOrEqualTo(5), "Village must have roads & central square.");

            // 2) KASABA (Town) — MacroRegion (-1, 0)
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(-1, 0, out SettlementDescriptor town), Is.True);
            Assert.That(town.Tier, Is.EqualTo(SettlementTier.Town));

            var townCounts = CountUnifiedArchetypes(in town, out int townRoadChunks, out int townFarmChunks);
            Assert.That(GetCount(townCounts, UnifiedSettlementArchetype.BlacksmithForge), Is.GreaterThanOrEqualTo(1));
            Assert.That(GetCount(townCounts, UnifiedSettlementArchetype.MarketStall), Is.GreaterThanOrEqualTo(2));
            Assert.That(GetCount(townCounts, UnifiedSettlementArchetype.WindmillTower), Is.GreaterThanOrEqualTo(1));
            Assert.That(townFarmChunks, Is.GreaterThanOrEqualTo(2));
            Assert.That(townRoadChunks, Is.GreaterThanOrEqualTo(9));

            // 3) SEHIR (City) — MacroRegion (0, -1)
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, -1, out SettlementDescriptor city), Is.True);
            Assert.That(city.Tier, Is.EqualTo(SettlementTier.City));

            var cityCounts = CountUnifiedArchetypes(in city, out int cityRoadChunks, out _);
            int totalPalaceSites = GetCount(cityCounts, UnifiedSettlementArchetype.CityPalace) +
                                   GetCount(cityCounts, UnifiedSettlementArchetype.GrandCityPalace) +
                                   GetCount(cityCounts, UnifiedSettlementArchetype.GrandCityPalaceSlice);
            int totalGatehouses = GetCount(cityCounts, UnifiedSettlementArchetype.CityGatehouse);
            Assert.That(totalPalaceSites, Is.GreaterThanOrEqualTo(1), "City must contain a palace complex.");
            Assert.That(totalGatehouses, Is.GreaterThanOrEqualTo(4), "City must have 4 cardinal gatehouses.");
            Assert.That(cityRoadChunks, Is.GreaterThanOrEqualTo(20), "City must have multi-chunk stone roads.");

            var (plazaVoxels, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(
                city.CenterChunkX, city.CenterChunkZ);
            int pavedCells = 0;
            for (int lz = 0; lz < 16; lz++)
            {
                for (int lx = 0; lx < 16; lx++)
                {
                    int idx = (city.AnchorBaseY << 8) | (lz << 4) | lx;
                    byte mat = VoxelBitUtility.GetMaterialId(plazaVoxels[idx]);
                    if (mat != MaterialIdCatalog.Air)
                    {
                        pavedCells++;
                    }
                }
            }
            Assert.That(pavedCells, Is.GreaterThanOrEqualTo(128));
        }

        [Test]
        public void PT05_RigidTimberHouseShell_BlocksWallsAndJambs_PassesOpenDoorway_SupportsPlankFloor_AndOpensWhenWallRemoved()
        {
            const float groundY = 96.0f;
            const float floorTopY = groundY + 0.40f;
            float[] testYaws = { 0f, 90f, 180f, 270f };

            foreach (float yawDeg in testYaws)
            {
                Quaternion siteRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDeg * (MathF.PI / 180f));
                Vector3 houseOrigin = new Vector3(64.0f, groundY, 64.0f);
                Vector3 ToWorld(float lx, float ly, float lz) =>
                    houseOrigin + Vector3.Transform(new Vector3(lx, ly, lz), siteRot);

                var pieces = new List<RigidStructurePiece>(32);
                uint nextId = 1u;

                // 0.24 x 0.045 x 2.20m bireysel doseme kalaslari (-1.92..+1.92m)
                for (int p = -8; p <= 8; p++)
                {
                    var plank = RigidStructurePiece.Create(
                        nextId++,
                        RigidTimberPieceKind.Plank,
                        TimberWoodSpecies.Oak,
                        lengthM: 2.20f,
                        diameterM: 0.24f,
                        position: ToWorld(p * 0.24f, 0.40f - 0.0225f, 0.0f),
                        rotation: siteRot,
                        initialState: RigidTimberState.StaticAnchored,
                        notchFlags: TimberJoineryKind.IronNailed);
                    plank.HalfExtents = new Vector3(0.12f, 0.0225f, 2.00f);
                    pieces.Add(plank);
                }

                // Arka duvar (Z = +1.94), Bati duvar (X = -1.94), Dogu duvar (X = +1.94)
                void AddSolidWall(Vector3 localCenter, Vector3 halfExt)
                {
                    var wall = RigidStructurePiece.Create(
                        nextId++,
                        RigidTimberPieceKind.Log,
                        TimberWoodSpecies.Pine,
                        lengthM: halfExt.Y * 2f,
                        diameterM: 0.28f,
                        position: ToWorld(localCenter.X, localCenter.Y, localCenter.Z),
                        rotation: siteRot,
                        initialState: RigidTimberState.StaticAnchored,
                        notchFlags: TimberJoineryKind.SaddleNotch);
                    wall.Flags |= 2;
                    wall.HalfExtents = halfExt;
                    pieces.Add(wall);
                }

                int backWallIdx = pieces.Count;
                AddSolidWall(new Vector3(0.0f, 1.40f, 1.94f), new Vector3(2.00f, 1.00f, 0.16f));
                AddSolidWall(new Vector3(-1.94f, 1.40f, 0.0f), new Vector3(0.16f, 1.00f, 2.00f));
                AddSolidWall(new Vector3(1.94f, 1.40f, 0.0f), new Vector3(0.16f, 1.00f, 2.00f));

                // On cephe (Z = -1.94): X = -1.00 merkezli 0.96m acik kapi boslugu, sol sove [-1.94..-1.48], sag sove + on duvar [-0.52..+1.94]
                AddSolidWall(new Vector3(-1.72f, 1.40f, -1.94f), new Vector3(0.24f, 1.00f, 0.16f));
                AddSolidWall(new Vector3(0.72f, 1.40f, -1.94f), new Vector3(1.24f, 1.00f, 0.16f));

                RigidStructurePiece[] pieceArr = pieces.ToArray();
                byte[] removedFlags = new byte[pieceArr.Length];
                var resolver = new UniversalWorldSurfaceResolver();
                resolver.BindWorldSources(pieceArr, pieceArr.Length, removedFlags, null, 0, null, null);

                // 1) ACIK KAPIDAN GECIS (X = -1.00, Z: -2.60 -> -1.20): engel olmamali
                Vector3 doorStart = ToWorld(-1.00f, 1.10f, -2.60f);
                Vector3 doorEnd = ToWorld(-1.00f, 1.10f, -1.20f);
                Vector3 doorVel = doorEnd - doorStart;
                bool doorHit = resolver.TryResolveHorizontalItemCollision(doorStart, ref doorEnd, ref doorVel, itemRadiusM: 0.28f);
                Assert.That(doorHit, Is.False, $"Yaw={yawDeg}: Open doorway center must allow unobstructed passage!");

                // 2) ON SAG DUVAR (X = +1.00) ve KAPI SAG SOVESI (X = -0.35) %100 ENGELLI
                Vector3 winStart = ToWorld(1.00f, 1.10f, -2.55f);
                Vector3 winEnd = ToWorld(1.00f, 1.10f, -1.50f);
                Vector3 winVel = winEnd - winStart;
                Assert.That(resolver.TryResolveHorizontalItemCollision(winStart, ref winEnd, ref winVel, itemRadiusM: 0.28f), Is.True,
                    $"Yaw={yawDeg}: Solid front wall must block horizontal passage!");

                Vector3 jambStart = ToWorld(-0.35f, 1.10f, -2.55f);
                Vector3 jambEnd = ToWorld(-0.35f, 1.10f, -1.50f);
                Vector3 jambVel = jambEnd - jambStart;
                Assert.That(resolver.TryResolveHorizontalItemCollision(jambStart, ref jambEnd, ref jambVel, itemRadiusM: 0.24f), Is.True,
                    $"Yaw={yawDeg}: Door jamb must block horizontal passage!");

                // 3) ARKA, BATI, DOGU DUVARLAR %100 ENGELLI
                Vector3 backStart = ToWorld(-0.80f, 1.10f, 2.55f);
                Vector3 backEnd = ToWorld(-0.80f, 1.10f, 1.45f);
                Vector3 backVel = backEnd - backStart;
                Assert.That(resolver.TryResolveHorizontalItemCollision(backStart, ref backEnd, ref backVel, itemRadiusM: 0.28f), Is.True,
                    $"Yaw={yawDeg}: Back wall must block passage!");

                // 4) 0.24x0.045x2.20m KALAS DOSEME YURUME DESTEGI (+0.40m)
                Vector3 floorProbe = ToWorld(0.0f, 1.20f, 0.0f);
                Assert.That(resolver.TrySampleHighestSupportBelow(floorProbe, floorProbe.Y, 0.15f, out WorldSurfaceHit hit), Is.True);
                Assert.That(hit.SurfaceY, Is.EqualTo(floorTopY).Within(0.02f),
                    $"Yaw={yawDeg}: Individual 0.24x0.045m floor planks must support standing at {floorTopY:F2}m!");

                // 5) ARKA DUVAR KIRILDIGINDA GEDIK ANINDA ACILIR
                removedFlags[backWallIdx] = 1;
                Vector3 breachStart = ToWorld(-0.80f, 1.10f, 2.55f);
                Vector3 breachEnd = ToWorld(-0.80f, 1.10f, 1.45f);
                Vector3 breachVel = breachEnd - breachStart;
                Assert.That(resolver.TryResolveHorizontalItemCollision(breachStart, ref breachEnd, ref breachVel, itemRadiusM: 0.28f), Is.False,
                    $"Yaw={yawDeg}: Broken/removed wall piece must immediately clear collision!");
            }
        }

        [Test]
        public void CityGatehouseArchway_AllowsCenterRoadPassage_BlocksFlankingTowers_AndPopulateUnifiedSitesIsZeroGc()
        {
            const float groundY = 96.0f;
            Vector3 origin = new Vector3(200.0f, groundY, 200.0f);

            // Sol kule (X = -2.4), Sag kule (X = +2.4), Ust kemer koprusu (Y = 3.8..4.8) -> orta 2.4m cadde gecidi acik
            RigidStructurePiece leftTower = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 4.0f, 1.6f,
                origin + new Vector3(-2.4f, 2.0f, 0.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            leftTower.Flags |= 2;
            leftTower.HalfExtents = new Vector3(0.90f, 2.00f, 1.80f);

            RigidStructurePiece rightTower = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 4.0f, 1.6f,
                origin + new Vector3(2.4f, 2.0f, 0.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            rightTower.Flags |= 2;
            rightTower.HalfExtents = new Vector3(0.90f, 2.00f, 1.80f);

            RigidStructurePiece archBridge = RigidStructurePiece.Create(
                3u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 6.4f, 1.0f,
                origin + new Vector3(0.0f, 4.3f, 0.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            archBridge.HalfExtents = new Vector3(3.20f, 0.50f, 1.80f);

            RigidStructurePiece[] gatePieces = { leftTower, rightTower, archBridge };
            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(gatePieces, gatePieces.Length, null, null, 0, null, null);

            // Orta cadde gecidi (Y = 1.1m << 3.8m kemer tavan): %100 acik
            Vector3 roadA = origin + new Vector3(0.0f, 1.10f, -3.0f);
            Vector3 roadB = origin + new Vector3(0.0f, 1.10f, 3.0f);
            Vector3 roadV = roadB - roadA;
            Assert.That(resolver.TryResolveHorizontalItemCollision(roadA, ref roadB, ref roadV, 0.34f), Is.False);

            // Yan kuleler: %100 kati engel
            Vector3 towA = origin + new Vector3(-2.4f, 1.10f, -3.0f);
            Vector3 towB = origin + new Vector3(-2.4f, 1.10f, 0.0f);
            Vector3 towV = towB - towA;
            Assert.That(resolver.TryResolveHorizontalItemCollision(towA, ref towB, ref towV, 0.34f), Is.True);

            // Steady-state 0 B GC yerlesim parsel sorgusu
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, 0, out SettlementDescriptor village), Is.True);
            var siteBuf = new UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];
            _ = SettlementLayoutSystem.PopulateUnifiedChunkSites(village.CenterChunkX, village.CenterChunkZ - 1, siteBuf);

            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            int totalSites = 0;
            for (int iter = 0; iter < 32; iter++)
            {
                totalSites += SettlementLayoutSystem.PopulateUnifiedChunkSites(village.CenterChunkX, village.CenterChunkZ - 1, siteBuf);
            }
            long memDelta = GC.GetAllocatedBytesForCurrentThread() - memBefore;
            Assert.That(totalSites, Is.GreaterThanOrEqualTo(32));
            Assert.That(memDelta, Is.EqualTo(0L), $"Expected 0 B steady-state GC for PopulateUnifiedChunkSites, got {memDelta} B");
        }

        private static Dictionary<UnifiedSettlementArchetype, int> CountUnifiedArchetypes(
            in SettlementDescriptor settlement,
            out int roadChunks,
            out int farmChunks)
        {
            var counts = new Dictionary<UnifiedSettlementArchetype, int>();
            roadChunks = 0;
            farmChunks = 0;
            Span<UnifiedSettlementSiteSpec> buf = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];

            int r = settlement.FootprintRadiusChunks;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int cx = settlement.CenterChunkX + dx;
                    int cz = settlement.CenterChunkZ + dz;

                    int n = SettlementLayoutSystem.PopulateUnifiedChunkSites(cx, cz, buf);
                    for (int i = 0; i < n; i++)
                    {
                        UnifiedSettlementArchetype k = buf[i].Archetype;
                        counts[k] = counts.TryGetValue(k, out int prev) ? prev + 1 : 1;
                    }

                    if (SettlementLayoutSystem.IsFarmPlotChunk(in settlement, dx, dz))
                    {
                        farmChunks++;
                    }

                    bool hasRoad = false;
                    for (int lz = 0; lz < 16 && !hasRoad; lz += 2)
                    {
                        for (int lx = 0; lx < 16; lx += 2)
                        {
                            if (SettlementLayoutSystem.IsRoadOrPlazaColumn(in settlement, dx, dz, lx, lz, out _))
                            {
                                hasRoad = true;
                                break;
                            }
                        }
                    }
                    if (hasRoad) roadChunks++;
                }
            }

            return counts;
        }

        private static int GetCount(Dictionary<UnifiedSettlementArchetype, int> map, UnifiedSettlementArchetype kind) =>
            map.TryGetValue(kind, out int c) ? c : 0;
    }
}
