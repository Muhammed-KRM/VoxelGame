#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class RoofAndNailContractTests
    {
        [Test]
        public void QuerySingleChunk_StrictlyIsolatesTargetChunkFromAllEightNeighbors()
        {
            var index = new TimberChunkSpatialIndex(initialChunkCapacity: 32, initialPieceCapacity: 2048);

            // 3x3 yogun koy penceresi: her chunk merkezine 120 parca (toplam 1080 parca)
            const int perChunk = 120;
            int nextIdx = 0;
            var targetExpected = new HashSet<int>();

            for (int cz = -1; cz <= 1; cz++)
            {
                for (int cx = -1; cx <= 1; cx++)
                {
                    float baseX = cx * 16f + 2f;
                    float baseZ = cz * 16f + 2f;
                    for (int k = 0; k < perChunk; k++)
                    {
                        float px = baseX + (k % 10) * 1.1f;
                        float pz = baseZ + (k / 10) * 1.0f;
                        var half = new Vector3(0.45f, 0.05f, 0.12f);
                        var pos = new Vector3(px, 100f, pz);
                        index.UpsertPiece(nextIdx, pos - half, pos + half);
                        if (cx == 0 && cz == 0)
                        {
                            targetExpected.Add(nextIdx);
                        }
                        nextIdx++;
                    }
                }
            }

            // List<int> overload
            var listResult = new List<int>(256);
            int listCount = index.QuerySingleChunk(0, 0, listResult);
            Assert.That(listCount, Is.EqualTo(perChunk), "QuerySingleChunk(List) must return ONLY target chunk pieces, never 3x3 neighbors.");
            Assert.That(listResult.Count, Is.EqualTo(perChunk));
            Assert.That(index.GetSingleChunkBucketCount(0, 0), Is.EqualTo(perChunk));
            for (int i = 0; i < listResult.Count; i++)
            {
                Assert.That(targetExpected.Contains(listResult[i]), Is.True,
                    $"Unexpected neighbor piece index {listResult[i]} leaked into QuerySingleChunk(0, 0).");
            }

            // Span<int> zero-GC overload
            int[] spanBuf = new int[256];
            int spanCount = index.QuerySingleChunk(0, 0, spanBuf);
            Assert.That(spanCount, Is.EqualTo(perChunk), "QuerySingleChunk(Span) must return ONLY target chunk pieces.");
            for (int i = 0; i < spanCount; i++)
            {
                Assert.That(targetExpected.Contains(spanBuf[i]), Is.True);
            }

            // Eski +-0.5f AABB sorgusunun 3x3=9 chunk (1080 parca) sismesine sebep oldugunu da kanitla
            int[] bigBuf = new int[2048];
            int[] stamps = new int[2048];
            int stampCounter = 0;
            int oldOverQueryCount = index.QueryAabbXZ(-0.5f, -0.5f, 16.5f, 16.5f, bigBuf, stamps, ref stampCounter);
            Assert.That(oldOverQueryCount, Is.EqualTo(perChunk * 9),
                "Sanity check: +-0.5m QueryAabbXZ covers 3x3=9 chunks, which QuerySingleChunk cleanly avoids.");

            // Bos chunk -> 0
            Assert.That(index.QuerySingleChunk(7, -4, listResult), Is.EqualTo(0));
            Assert.That(listResult.Count, Is.EqualTo(0));
        }

        [TestCase(6.4f, false)]
        [TestCase(7.2f, false)]
        [TestCase(3.2f, true)]
        [TestCase(3.6f, true)]
        public void BayClampingHelper_ProducesZeroOverlapAndCleanGapAcrossAllSpans(float spanX, bool isOpenPavilion)
        {
            float halfX = spanX * 0.5f;
            float[] roofPosts;
            if (isOpenPavilion)
            {
                roofPosts = new[] { -halfX, 0f, +halfX };
            }
            else
            {
                const float doorBayHalfX = 0.72f;
                roofPosts = new[]
                {
                    -halfX,
                    0.5f * (-halfX - doorBayHalfX),
                    -doorBayHalfX,
                    +doorBayHalfX,
                    0.5f * (+halfX + doorBayHalfX),
                    +halfX
                };
            }

            // 1) Cati kaplama bay'leri (dis bay'lerde +0.12m sacak tasmasi, 8mm derz)
            int roofBays = roofPosts.Length - 1;
            float prevMaxX = float.NegativeInfinity;
            float totalRoofBoardLen = 0f;
            for (int b = 0; b < roofBays; b++)
            {
                UnifiedSettlementStructureSpawner.ComputeClampedBayPlankInterval(
                    roofPosts[b],
                    roofPosts[b + 1],
                    isFirstBay: b == 0,
                    isLastBay: b == roofBays - 1,
                    outerOverhangM: UnifiedSettlementStructureSpawner.RoofEaveOverhangXM,
                    seamGapM: UnifiedSettlementStructureSpawner.RoofBaySeamGapM,
                    out float cx,
                    out float len,
                    out float minX,
                    out float maxX);

                Assert.That(len, Is.InRange(0.25f, UnifiedSettlementStructureSpawner.CanonicalPlankLengthM));
                Assert.That(maxX - minX, Is.EqualTo(len).Within(1e-4f));
                Assert.That(0.5f * (minX + maxX), Is.EqualTo(cx).Within(1e-4f));
                totalRoofBoardLen += len;

                if (b > 0)
                {
                    float gap = minX - prevMaxX;
                    float overlap = MathF.Max(0f, prevMaxX - minX);
                    Assert.That(overlap, Is.EqualTo(0f).Within(1e-5f), $"Roof bay {b - 1}->{b} must have 0.000m overlap.");
                    Assert.That(gap, Is.GreaterThanOrEqualTo(0.004f - 1e-5f), $"Roof bay {b - 1}->{b} gap must be >= 4mm.");
                }
                prevMaxX = maxX;
            }
            Assert.That(totalRoofBoardLen, Is.LessThanOrEqualTo(spanX + 2f * UnifiedSettlementStructureSpawner.RoofEaveOverhangXM),
                "Sum of roof plank lengths in a row must never exceed roof span + overhangs.");

            // 2) Zemin doseme bay'leri (0m tasma, 6mm derz)
            float[] floorJoists = isOpenPavilion
                ? new[] { -halfX, 0f, +halfX }
                : new[] { -halfX, -halfX * 0.5f, 0f, +halfX * 0.5f, +halfX };
            int floorBays = floorJoists.Length - 1;
            prevMaxX = float.NegativeInfinity;
            for (int b = 0; b < floorBays; b++)
            {
                UnifiedSettlementStructureSpawner.ComputeClampedBayPlankInterval(
                    floorJoists[b],
                    floorJoists[b + 1],
                    isFirstBay: b == 0,
                    isLastBay: b == floorBays - 1,
                    outerOverhangM: 0f,
                    seamGapM: UnifiedSettlementStructureSpawner.FloorBaySeamGapM,
                    out _,
                    out float len,
                    out float minX,
                    out float maxX);

                Assert.That(len, Is.InRange(0.25f, UnifiedSettlementStructureSpawner.CanonicalPlankLengthM));
                if (b > 0)
                {
                    float gap = minX - prevMaxX;
                    float overlap = MathF.Max(0f, prevMaxX - minX);
                    Assert.That(overlap, Is.EqualTo(0f).Within(1e-5f), $"Floor bay {b - 1}->{b} must have 0.000m overlap.");
                    Assert.That(gap, Is.GreaterThanOrEqualTo(0.004f - 1e-5f), $"Floor bay {b - 1}->{b} gap must be >= 4mm.");
                }
                prevMaxX = maxX;
            }
        }

        [TestCase(UnifiedSettlementArchetype.VillageHouseLogForest, 3.2f, 2.6f, 1)]
        [TestCase(UnifiedSettlementArchetype.VillageHouseLogForest, 3.6f, 2.9f, 2)]
        [TestCase(UnifiedSettlementArchetype.MarketStall, 1.7f, 1.5f, 1)]
        public void SpawnSingleSitePhysical_ZeroCoplanarOverlap_CleanGableAndRidgeCap_AndEquilibriumStands(
            UnifiedSettlementArchetype archetype,
            float footprintHalfX,
            float footprintHalfZ,
            byte stories)
        {
            var logs = new List<(string Msg, bool IsFail)>();
            UnifiedSettlementStructureSpawner.ContractLogSink = (msg, isFail) => logs.Add((msg, isFail));
            try
            {
                var site = new UnifiedSettlementSiteSpec(
                    chunkX: 2,
                    chunkZ: -5,
                    archetype: archetype,
                    tier: SettlementTier.Village,
                    biomeId: 0,
                    worldCenterX: 40f,
                    worldBaseY: 100f,
                    worldCenterZ: -72f,
                    yawDegrees: 0f,
                    footprintHalfExtentX: footprintHalfX,
                    footprintHalfExtentZ: footprintHalfZ,
                    deterministicSeed: 777u,
                    isRuin: false,
                    storyCount: stories);

                var spawner = new UnifiedSettlementStructureSpawner();
                var sink = new SettlementPhysicalBufferSink();
                int count = spawner.SpawnSingleSitePhysical(in site, sink);
                Assert.That(count, Is.GreaterThan(20));

                // 1) [ROOF-CONTRACT] loglari: 0 FAIL, >= 1 PASS
                bool hasPass = false;
                for (int i = 0; i < logs.Count; i++)
                {
                    Assert.That(logs[i].IsFail, Is.False, $"Contract failure logged: {logs[i].Msg}");
                    if (logs[i].Msg.Contains("[ROOF-CONTRACT][PASS]", StringComparison.Ordinal))
                    {
                        hasPass = true;
                    }
                }
                Assert.That(hasPass, Is.True, "Expected [ROOF-CONTRACT][PASS] summary log for spawned structure.");

                // 2) RidgeBeam uzunlugu <= spanX + 0.24m (8cm tasma yok) ve RidgeCapBoard mevcut
                bool isPavilion = archetype == UnifiedSettlementArchetype.MarketStall;
                float expectedSpanX = isPavilion
                    ? Math.Clamp(footprintHalfX * 2f, 3.2f, 3.6f)
                    : Math.Clamp(MathF.Max(6.4f, footprintHalfX * 2f), 6.4f, 7.2f);

                int ridgeBeamCount = 0;
                int ridgeCapCount = 0;
                float ridgeBeamY = 0f;
                var endRafterXs = new List<float>();

                for (int i = 0; i < sink.Pieces.Count; i++)
                {
                    RigidStructurePiece p = sink.Pieces[i];
                    if (p.Kind == RigidTimberPieceKind.RidgeBeam)
                    {
                        ridgeBeamCount++;
                        ridgeBeamY = p.Position.Y;
                        Assert.That(p.LengthM, Is.EqualTo(expectedSpanX + 0.24f).Within(0.01f),
                            "RidgeBeam must be trimmed flush to roof edges (+-(halfX + 0.12m)).");
                    }
                    else if (p.Kind == RigidTimberPieceKind.RoofSheathing &&
                             MathF.Abs(p.HalfExtents.Z * 2f - UnifiedSettlementStructureSpawner.RidgeCapWidthM) <= 0.01f)
                    {
                        ridgeCapCount++;
                    }
                    else if (p.Kind == RigidTimberPieceKind.Rafter)
                    {
                        endRafterXs.Add(p.Position.X - site.WorldCenterX);
                    }
                }
                Assert.That(ridgeBeamCount, Is.EqualTo(1));
                Assert.That(ridgeCapCount, Is.GreaterThanOrEqualTo(2), "Village roof must include bay-clamped RidgeCapBoard segments.");

                // 3) Ayni (Kind, Y, Z) sirasindaki tum komsu kalaslar arasinda 0mm overlap kontrolu
                var rows = new Dictionary<(RigidTimberPieceKind Kind, int Qy, int Qz), List<(float MinX, float MaxX)>>();
                for (int i = 0; i < sink.Pieces.Count; i++)
                {
                    RigidStructurePiece p = sink.Pieces[i];
                    if (p.Kind != RigidTimberPieceKind.Plank && p.Kind != RigidTimberPieceKind.RoofSheathing)
                        continue;

                    int qy = (int)MathF.Round(p.Position.Y * 50f);
                    int qz = (int)MathF.Round(p.Position.Z * 50f);
                    var key = (p.Kind, qy, qz);
                    if (!rows.TryGetValue(key, out List<(float MinX, float MaxX)>? segs))
                    {
                        segs = new List<(float MinX, float MaxX)>(8);
                        rows[key] = segs;
                    }
                    float lx = p.Position.X - site.WorldCenterX;
                    segs.Add((lx - p.HalfExtents.X, lx + p.HalfExtents.X));
                }

                Assert.That(rows.Count, Is.GreaterThan(4));
                foreach (KeyValuePair<(RigidTimberPieceKind Kind, int Qy, int Qz), List<(float MinX, float MaxX)>> kv in rows)
                {
                    List<(float MinX, float MaxX)> segs = kv.Value;
                    segs.Sort((a, b) => a.MinX.CompareTo(b.MinX));
                    for (int s = 1; s < segs.Count; s++)
                    {
                        float gap = segs[s].MinX - segs[s - 1].MaxX;
                        Assert.That(gap, Is.GreaterThanOrEqualTo(0.004f - 1e-4f),
                            $"Coplanar overlap detected in {kv.Key.Kind} row (qy={kv.Key.Qy}, qz={kv.Key.Qz}): prevMax={segs[s - 1].MaxX:F4}, nextMin={segs[s].MinX:F4}");
                    }
                }

                // 4) Kapali evlerde kalkan duvar kutukleri cati kaplamasi altinda (y_top <= sheathingBottomY(z_end) - 0.015f)
                //    ve uc mertekler kalkan kutuklerinden ayrik olmali
                if (!isPavilion)
                {
                    float roofPitchRad = 32.0f * (MathF.PI / 180.0f);
                    float cosPitch = MathF.Cos(roofPitchRad);
                    float tanPitch = MathF.Tan(roofPitchRad);
                    float sheathingBottomAtRidge = ridgeBeamY + 0.07f / cosPitch;
                    float plateWorldY = site.WorldBaseY + stories * UnifiedSettlementStructureSpawner.StoryHeightMeters;

                    for (int i = 0; i < sink.Pieces.Count; i++)
                    {
                        RigidStructurePiece p = sink.Pieces[i];
                        if (p.Kind == RigidTimberPieceKind.Log && p.Position.Y > plateWorldY + 0.05f)
                        {
                            float zEnd = p.LengthM * 0.5f;
                            float yTop = p.Position.Y + p.DiameterM * 0.5f;
                            float allowedTopY = sheathingBottomAtRidge - zEnd * tanPitch - 0.015f;
                            Assert.That(yTop, Is.LessThanOrEqualTo(allowedTopY + 0.002f),
                                $"Gable top log pokes into roof sheathing: yTop={yTop:F3} > allowed={allowedTopY:F3}");
                            Assert.That(yTop, Is.LessThanOrEqualTo(ridgeBeamY - 0.08f - 0.014f),
                                "Gable top log must clear the underside of the ridge beam.");

                            float gableLocalX = p.Position.X - site.WorldCenterX;
                            for (int r = 0; r < endRafterXs.Count; r++)
                            {
                                float dx = MathF.Abs(endRafterXs[r] - gableLocalX);
                                Assert.That(dx, Is.GreaterThanOrEqualTo(0.175f),
                                    $"End rafter at x={endRafterXs[r]:F3} intersects gable log at x={gableLocalX:F3} (dx={dx:F3}m).");
                            }
                        }
                    }
                }

                // 5) Gercek TimberStaticEquilibriumSolver altinda 0 cokme ile ayakta durmali
                RigidStructurePiece[] pieces = sink.Pieces.ToArray();
                SoilEmbedProfile[] soils = sink.SoilProfiles.ToArray();
                CornerBond4Interface[] bonds = sink.Bonds.ToArray();
                int islandId = pieces[0].IslandId;
                var solver = new TimberStaticEquilibriumSolver();
                int woken = solver.EvaluateDirtyIsland(islandId, pieces, soils, bonds, Vector3.Zero, currentTick: 1);
                Assert.That(woken, Is.EqualTo(0), "Repaired settlement house must stand with 0 collapsed pieces.");
            }
            finally
            {
                UnifiedSettlementStructureSpawner.ContractLogSink = null;
            }
        }
    }
}
