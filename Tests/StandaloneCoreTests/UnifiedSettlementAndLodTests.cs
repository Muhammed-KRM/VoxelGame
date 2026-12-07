#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Birlesik Yerlesim Kulturleri (SettlementLayoutSystem.ResolveVillageCulturalStyle &amp; ResolveBiomeStyle),
    /// Egimli Arazi Kaidesi (TerrainPlinthSolver), Karar A3 (StructuralNode64) ve Sehir Olcegi 0-GC Parsel Akisi testleri.
    /// </summary>
    [TestFixture]
    public sealed class UnifiedSettlementAndLodTests
    {
        [SetUp]
        public void SetUp()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            StratocraftFloatingIslandWorldGen.InfiniteProceduralWorldMode = true;
            SettlementLayoutSystem.ClearThreadCacheForTests();
        }

        [Test]
        public void T03_VillageAndPlayerStructures_ShareCrystalImmunityAndRigidTimberBonding()
        {
            // Karar A3 Dalga C kancasi: Koy evi ve oyuncu yapisi StructuralNode64 semasinda %100 Kristal bagisiktir
            var villageWall = StructuralNode64.Create(
                nodeId: 1u,
                posX: 40.5f,
                posY: 96.45f,
                posZ: 40.5f,
                school: ArchitecturalSchool.LogCabin,
                role: StructuralElementRole.NotchedWallLog,
                materialId: MaterialIdCatalog.ChinkedLogBlock,
                anchor: AnchorType.FirmDrySoilOrClay,
                mortar: MortarType.None,
                instantCure: true);

            Assert.That(villageWall.IsCrystalImmune, Is.True);
            Assert.That(MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in villageWall, crystalTier: 5, out _, out _), Is.False);

            // Tekil otorite (TimberStaticEquilibriumSolver): Koy zemin kutugune oyuncu ust kutuk bagladiginda kararli kalir
            RigidStructurePiece baseLog = RigidStructurePiece.Create(
                1u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 4.0f, 0.36f,
                new Vector3(40.5f, 96.18f, 40.5f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f),
                RigidTimberState.StaticAnchored,
                TimberJoineryKind.SaddleNotch);
            baseLog.Flags |= 2;

            RigidStructurePiece playerLog = RigidStructurePiece.Create(
                2u, RigidTimberPieceKind.Log, TimberWoodSpecies.Pine, 4.0f, 0.36f,
                new Vector3(40.5f, 96.54f, 40.5f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f),
                RigidTimberState.StaticAnchored,
                TimberJoineryKind.SaddleNotch);

            RigidStructurePiece[] pieces = { baseLog, playerLog };
            CornerBond4Interface[] bonds =
            {
                ReducedAemBondEvaluator.CreateInterface(
                    1u, in baseLog, in playerLog, new Vector3(40.5f, 96.36f, 40.5f), Vector3.UnitY, 0.18f, 0.18f, TimberJoineryKind.SaddleNotch)
            };

            var solver = new TimberStaticEquilibriumSolver();
            int woken = solver.EvaluateDirtyIsland(0, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 1);
            Assert.That(woken, Is.EqualTo(0));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.StaticAnchored));
        }

        [Test]
        public void T18_BiomeStylesVillageCulturesAndThreeTierSettlements_ResolveAuthenticProfilesAndMonuments()
        {
            // 1) 4 Koy Kultur Uslubu (SettlementLayoutSystem.ResolveVillageCulturalStyle)
            Assert.That(SettlementLayoutSystem.ResolveVillageCulturalStyle(biomeId: 0), Is.EqualTo(VillageCulturalStyle.LogForest));
            Assert.That(SettlementLayoutSystem.ResolveVillageCulturalStyle(biomeId: 2), Is.EqualTo(VillageCulturalStyle.StoneHighland));
            Assert.That(SettlementLayoutSystem.ResolveVillageCulturalStyle(biomeId: 1), Is.EqualTo(VillageCulturalStyle.MixedTimberFrame));
            Assert.That(SettlementLayoutSystem.ResolveVillageCulturalStyle(biomeId: 6), Is.EqualTo(VillageCulturalStyle.AdobeAndEarth));

            // 2) Biyom Usluplari (SettlementLayoutSystem.ResolveBiomeStyle)
            SettlementBiomeStyleProfile forestStyle = SettlementLayoutSystem.ResolveBiomeStyle(biomeId: 0, SettlementTier.Village);
            Assert.That(forestStyle.PrimarySchool, Is.EqualTo(ArchitecturalSchool.LogCabin));

            SettlementBiomeStyleProfile highlandStyle = SettlementLayoutSystem.ResolveBiomeStyle(biomeId: 2, SettlementTier.Village);
            Assert.That(highlandStyle.PrimarySchool, Is.EqualTo(ArchitecturalSchool.StoneMasonry));
            Assert.That(highlandStyle.PrimaryMortar, Is.EqualTo(MortarType.Lime));

            SettlementBiomeStyleProfile coldStyle = SettlementLayoutSystem.ResolveBiomeStyle(biomeId: 4, SettlementTier.Village);
            Assert.That(coldStyle.RoofPitchDegrees, Is.GreaterThanOrEqualTo(45f), "Cold mountain biome must enforce steep snow-shedding roof.");
            Assert.That(coldStyle.RafterSpacingMeters, Is.LessThanOrEqualTo(0.85f), "Cold mountain biome must enforce dense rafter spacing.");

            // 3) Kasaba (MacroRegion (-1, 0)): Han/Taverna (ArcadedInn) ve cok katli konaklar
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(-1, 0, out SettlementDescriptor town), Is.True);
            Assert.That(town.Tier, Is.EqualTo(SettlementTier.Town));

            bool foundInn = false;
            bool foundMultiStory = false;
            var sites = new UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];
            for (int dz = -town.FootprintRadiusChunks; dz <= town.FootprintRadiusChunks; dz++)
            {
                for (int dx = -town.FootprintRadiusChunks; dx <= town.FootprintRadiusChunks; dx++)
                {
                    int sc = SettlementLayoutSystem.PopulateUnifiedChunkSites(town.CenterChunkX + dx, town.CenterChunkZ + dz, sites);
                    for (int s = 0; s < sc; s++)
                    {
                        if (sites[s].Archetype == UnifiedSettlementArchetype.ArcadedInn) foundInn = true;
                        if (SettlementLayoutSystem.GetSiteStoryCount(in sites[s]) >= 2) foundMultiStory = true;
                    }
                }
            }
            Assert.That(foundInn, Is.True, "Town must contain an ArcadedInn.");
            Assert.That(foundMultiStory, Is.True, "Town must contain 2+ story structures.");

            // 4) Sehir (MacroRegion (0, -1)): Saray, Tapinak, Han, Surlar, 4 Kapi ve Burclar
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, -1, out SettlementDescriptor city), Is.True);
            Assert.That(city.Tier, Is.EqualTo(SettlementTier.City));

            var archCounts = new Dictionary<UnifiedSettlementArchetype, int>();
            for (int dz = -city.FootprintRadiusChunks; dz <= city.FootprintRadiusChunks; dz++)
            {
                for (int dx = -city.FootprintRadiusChunks; dx <= city.FootprintRadiusChunks; dx++)
                {
                    int sc = SettlementLayoutSystem.PopulateUnifiedChunkSites(city.CenterChunkX + dx, city.CenterChunkZ + dz, sites);
                    for (int s = 0; s < sc; s++)
                    {
                        var a = sites[s].Archetype;
                        archCounts[a] = archCounts.TryGetValue(a, out int prev) ? prev + 1 : 1;
                    }
                }
            }

            int palaces = archCounts.GetValueOrDefault(UnifiedSettlementArchetype.CityPalace) +
                          archCounts.GetValueOrDefault(UnifiedSettlementArchetype.GrandCityPalace) +
                          archCounts.GetValueOrDefault(UnifiedSettlementArchetype.GrandCityPalaceSlice);
            int temples = archCounts.GetValueOrDefault(UnifiedSettlementArchetype.DomedMosqueTemple) +
                          archCounts.GetValueOrDefault(UnifiedSettlementArchetype.GrandDomedTemple);
            int walls = archCounts.GetValueOrDefault(UnifiedSettlementArchetype.CityWallSegment) +
                        archCounts.GetValueOrDefault(UnifiedSettlementArchetype.CityCurtainWallSegment);
            int towers = archCounts.GetValueOrDefault(UnifiedSettlementArchetype.MeadHallWatchtower) +
                         archCounts.GetValueOrDefault(UnifiedSettlementArchetype.CityBastionTower);

            Assert.That(palaces, Is.GreaterThanOrEqualTo(1));
            Assert.That(temples, Is.GreaterThanOrEqualTo(1));
            Assert.That(archCounts.GetValueOrDefault(UnifiedSettlementArchetype.ArcadedInn), Is.GreaterThanOrEqualTo(1));
            Assert.That(walls, Is.GreaterThanOrEqualTo(16));
            Assert.That(archCounts.GetValueOrDefault(UnifiedSettlementArchetype.CityGatehouse), Is.GreaterThanOrEqualTo(4));
            Assert.That(towers, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void T19_TerrainPlinthSolver_SlopedHillside_SelectsSteppedPlinthAndRejectsExtremeCliffs()
        {
            const float centerX = 80.0f;
            const float centerZ = 120.0f;
            static float SlopedTerrainY(float wx, float wz)
            {
                _ = wx;
                float localZ = wz - centerZ;
                float t = Math.Clamp((localZ + 2.0f) / 4.0f, 0f, 1f);
                return 100.0f - (2.4f * t);
            }

            TerrainPlinthSolution plinth = TerrainPlinthSolver.SampleAndSolve(
                centerX, centerZ, halfExtentX: 3.0f, halfExtentZ: 2.0f, yawDegrees: 0f, SlopedTerrainY);

            Assert.That(plinth.Mode, Is.EqualTo(TerrainPlinthMode.SteppedMasonryPlinth));
            Assert.That(plinth.DeltaHeightMeters, Is.EqualTo(2.4f).Within(0.01f));
            Assert.That(plinth.MinGroundY, Is.EqualTo(97.6f).Within(0.01f));
            Assert.That(plinth.MaxGroundY, Is.EqualTo(100.0f).Within(0.01f));
            Assert.That(plinth.FloorElevationY, Is.GreaterThanOrEqualTo(plinth.MaxGroundY + 0.30f));

            // Duz zemin -> StandardFooting
            TerrainPlinthSolution flat = TerrainPlinthSolver.SampleAndSolve(
                centerX, centerZ, 2.0f, 2.0f, 0f, (_, _) => 96.0f);
            Assert.That(flat.Mode, Is.EqualTo(TerrainPlinthMode.StandardFooting));

            // Cok sarp ucurum (Δh = 8.0m > 3.5m, kiyi diregi kapali) -> RejectedTooSteep
            TerrainPlinthSolution cliff = TerrainPlinthSolver.SampleAndSolve(
                centerX, centerZ, 2.0f, 2.0f, 0f, (_, wz) => wz > centerZ ? 88.0f : 96.0f, allowTimberStilts: false);
            Assert.That(cliff.Mode, Is.EqualTo(TerrainPlinthMode.RejectedTooSteep));
        }

        [Test]
        public void T21_CityScalePlotStreaming_ZeroGcAndUnder1500UsWindowBudget()
        {
            Assert.That(SettlementLayoutSystem.TryGetSettlementInMacroRegion(0, -1, out SettlementDescriptor city), Is.True);
            Assert.That(city.Tier, Is.EqualTo(SettlementTier.City));

            var sites = new UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];

            // Warmup (TLS cache otursun)
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    _ = SettlementLayoutSystem.PopulateUnifiedChunkSites(city.CenterChunkX + dx, city.CenterChunkZ + dz, sites);
                }
            }

            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            int totalPlots = 0;
            for (int dz = -2; dz <= 2; dz++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    totalPlots += SettlementLayoutSystem.PopulateUnifiedChunkSites(city.CenterChunkX + dx, city.CenterChunkZ + dz, sites);
                }
            }
            double elapsedMs = (double)(Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            long memDelta = GC.GetAllocatedBytesForCurrentThread() - memBefore;

            Assert.That(totalPlots, Is.GreaterThan(0));
            Assert.That(elapsedMs, Is.LessThanOrEqualTo(1.5),
                $"5x5 active city window plot streaming must finish under 1.5 ms, measured {elapsedMs:F3} ms.");
            Assert.That(memDelta, Is.EqualTo(0L),
                $"Steady-state city plot streaming must allocate 0 B GC, measured {memDelta} B.");
        }
    }
}
