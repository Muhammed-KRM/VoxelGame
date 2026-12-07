#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class ChunkBakedTimberAndSpatialIndexTests
    {
        [Test]
        public void SpatialIndex_MultiChunkAabb_UpsertMoveRemove_DeduplicatesCleanly()
        {
            var index = new TimberChunkSpatialIndex(initialChunkCapacity: 32, initialPieceCapacity: 32);
            var outBuf = new int[64];
            var visitStamp = new int[64];
            int stamp = 0;

            // 1) 2x2 chunk sinirini (cx=0..1, cz=0..1) kaplayan parca #10
            index.UpsertPiece(10, new Vector3(15.0f, 0.0f, 15.0f), new Vector3(17.0f, 2.5f, 17.0f));
            Assert.That(index.ActiveChunkCount, Is.EqualTo(4), "Piece straddling (16,16) must occupy 4 chunks (2x2).");
            Assert.That(index.IndexedPieceCount, Is.EqualTo(1));

            // 2x2 bolgenin tamamini sorgula -> #10 yalnizca 1 kez donmeli (dedup!)
            int count = index.QueryAabbXZ(14.0f, 14.0f, 18.0f, 18.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(count, Is.EqualTo(1), "Multi-chunk piece must be deduplicated to a single result.");
            Assert.That(outBuf[0], Is.EqualTo(10));

            // 2) Yalnizca (0,0) chunk'inda oturan parca #11 ekle
            index.UpsertPiece(11, new Vector3(2.0f, 0.0f, 2.0f), new Vector3(4.0f, 1.0f, 4.0f));
            Assert.That(index.ActiveChunkCount, Is.EqualTo(4));
            Assert.That(index.IndexedPieceCount, Is.EqualTo(2));

            int bothCount = index.QueryAabbXZ(0.5f, 0.5f, 20.0f, 20.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(bothCount, Is.EqualTo(2));
            Assert.That(Contains(outBuf, bothCount, 10), Is.True);
            Assert.That(Contains(outBuf, bothCount, 11), Is.True);

            int farCornerCount = index.QueryAabbXZ(16.5f, 16.5f, 18.0f, 18.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(farCornerCount, Is.EqualTo(1));
            Assert.That(outBuf[0], Is.EqualTo(10));

            // 3) #10'u negatif koordinatlardaki 2x2 sinira (-16,-16) tasi -> eski (1,0),(0,1),(1,1) kovalari bosalip serbest kalmali!
            index.UpsertPiece(10, new Vector3(-17.0f, 0.0f, -17.0f), new Vector3(-15.0f, 2.5f, -15.0f));
            Assert.That(index.ActiveChunkCount, Is.EqualTo(5), "Old (1,0),(0,1),(1,1) empty buckets must be reclaimed; (0,0) + 4 negative chunks = 5.");
            Assert.That(index.IndexedPieceCount, Is.EqualTo(2));

            int oldCornerCount = index.QueryAabbXZ(16.5f, 16.5f, 18.0f, 18.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(oldCornerCount, Is.EqualTo(0), "Moved piece must no longer appear in old chunk (1,1).");

            int negCount = index.QueryAabbXZ(-18.0f, -18.0f, -14.0f, -14.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(negCount, Is.EqualTo(1), "Moved multi-chunk piece in negative coords must appear exactly once.");
            Assert.That(outBuf[0], Is.EqualTo(10));

            // 4) Ayni chunk araliginda konum guncellemesi (fast no-op) 0 B GC yapmali
            long upsertAlloc = MeasureSameChunkUpsertAllocBytes(index);
            Assert.That(upsertAlloc, Is.EqualTo(0L), "Same-chunk UpsertPiece fast path must allocate 0 bytes.");

            // 5) Tum parcalari kaldir -> indeks tamamen bosalmali
            index.RemovePiece(10);
            index.RemovePiece(11);
            index.RemovePiece(10); // idempotent double remove
            Assert.That(index.ActiveChunkCount, Is.EqualTo(0));
            Assert.That(index.IndexedPieceCount, Is.EqualTo(0));
            Assert.That(index.QueryAabbXZ(-32.0f, -32.0f, 32.0f, 32.0f, outBuf.AsSpan(), visitStamp, ref stamp), Is.EqualTo(0));
        }

        [Test]
        public void SpatialIndex_QueryRayXZ_HitsTargetPlankChunks_AndDeduplicates()
        {
            var index = new TimberChunkSpatialIndex(initialChunkCapacity: 64, initialPieceCapacity: 64);
            var outBuf = new int[64];
            var visitStamp = new int[64];
            int stamp = 0;

            // Isin (2, 10, 2) -> (42, 10, 42) boyunca chunk'lar: (0,0), (1,1), (2,2)
            index.UpsertPiece(0, new Vector3(4.0f, 9.0f, 4.0f), new Vector3(6.0f, 10.0f, 6.0f));       // (0,0)
            index.UpsertPiece(1, new Vector3(15.5f, 9.0f, 15.5f), new Vector3(17.5f, 10.0f, 17.5f));   // (0,0),(1,0),(0,1),(1,1) straddler
            index.UpsertPiece(2, new Vector3(36.0f, 9.0f, 36.0f), new Vector3(38.0f, 10.0f, 38.0f));   // (2,2)

            // Isin disinda uzak tuzak kalaslar
            index.UpsertPiece(3, new Vector3(-40.0f, 9.0f, 50.0f), new Vector3(-38.0f, 10.0f, 52.0f)); // (-3,3)
            index.UpsertPiece(4, new Vector3(80.0f, 9.0f, -20.0f), new Vector3(82.0f, 10.0f, -18.0f)); // (5,-2)

            // Sinir yaninda (z=16.1, cx=0, cz=1) kalas — z=15.95'ten gecen yatay isin yalnizca padM >= 0.25 ile yakalamali
            index.UpsertPiece(5, new Vector3(6.0f, 9.0f, 16.1f), new Vector3(8.0f, 10.0f, 16.5f));     // (0,1)

            // A) Pozitif capraz isin
            Vector3 diagDir = Vector3.Normalize(new Vector3(1.0f, 0.0f, 1.0f));
            float diagLen = MathF.Sqrt(40.0f * 40.0f + 40.0f * 40.0f);
            int hitCount = index.QueryRayXZ(new Vector3(2.0f, 10.0f, 2.0f), diagDir, diagLen, padM: 0.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(hitCount, Is.EqualTo(3), "Diagonal ray must hit pieces 0, 1 (deduped), and 2 only.");
            Assert.That(Contains(outBuf, hitCount, 0), Is.True);
            Assert.That(Contains(outBuf, hitCount, 1), Is.True);
            Assert.That(Contains(outBuf, hitCount, 2), Is.True);
            Assert.That(Contains(outBuf, hitCount, 3), Is.False);
            Assert.That(Contains(outBuf, hitCount, 4), Is.False);

            // B) Ters negatif capraz isin
            int revCount = index.QueryRayXZ(new Vector3(42.0f, 10.0f, 42.0f), -diagDir, diagLen, padM: 0.0f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(revCount, Is.EqualTo(3), "Reverse diagonal ray must hit the exact same 3 unique pieces.");
            Assert.That(Contains(outBuf, revCount, 0), Is.True);
            Assert.That(Contains(outBuf, revCount, 1), Is.True);
            Assert.That(Contains(outBuf, revCount, 2), Is.True);

            // C) Yatay sinir yakini isin + padM = 0.30m -> (0,1)'deki #5 parcasini yakalamali!
            int padCount = index.QueryRayXZ(new Vector3(2.0f, 10.0f, 15.95f), Vector3.UnitX, maxDist: 10.0f, padM: 0.30f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(Contains(outBuf, padCount, 5), Is.True, "Padded XZ ray near chunk border must include adjacent chunk piece #5.");
            Assert.That(Contains(outBuf, padCount, 3), Is.False);

            // D) Tam dikey isin (0, -1, 0) -> yalnizca origin altindaki chunk
            int vertCount = index.QueryRayXZ(new Vector3(37.0f, 25.0f, 37.0f), -Vector3.UnitY, maxDist: 30.0f, padM: 0.10f, outBuf.AsSpan(), visitStamp, ref stamp);
            Assert.That(vertCount, Is.EqualTo(1));
            Assert.That(outBuf[0], Is.EqualTo(2));

            // E) QueryRayXZ steady-state 0 B GC dogrulamasi
            long rayAlloc = MeasureQueryRayAllocBytes(index, diagDir, diagLen, outBuf, visitStamp, ref stamp, out int checksum);
            Assert.That(checksum, Is.GreaterThan(0));
            Assert.That(rayAlloc, Is.EqualTo(0L), "Steady-state QueryRayXZ must allocate 0 bytes.");
        }

        [Test]
        public void UniversalWorldSurfaceResolver_50kPieces_WithSpatialIndex_Exact2ndFloorHit_WallBounce_ZeroGc()
        {
            const int totalPieces = 50_100;
            var pieces = new RigidStructurePiece[totalPieces];
            var removed = new byte[totalPieces];
            var spatialIndex = new TimberChunkSpatialIndex(initialChunkCapacity: 2048, initialPieceCapacity: totalPieces);

            // 1) Dunya genelinde dagilmis 50.097 adet bina parcasi (250+ ev, 16x16m chunk izgarasina yayili)
            //    Ana test evi (cx=0, cz=0 -> X=8, Z=8) ile cakismamasi icin X >= 32m veya Z >= 32m bolgelerine yerlestirilir.
            int idx = 0;
            for (int house = 0; house < 251 && idx < totalPieces - 3; house++)
            {
                int gridX = (house % 16) - 8;
                int gridZ = (house / 16) - 8;
                if (gridX == 0 && gridZ == 0)
                {
                    gridX = 9;
                }
                float baseX = gridX * 32.0f + 8.0f;
                float baseZ = gridZ * 32.0f + 8.0f;

                for (int local = 0; local < 200 && idx < totalPieces - 3; local++)
                {
                    float lx = (local % 10) * 0.45f - 2.0f;
                    float ly = 32.5f + ((local / 50) * 2.6f);
                    float lz = ((local / 10) % 5) * 0.55f - 1.1f;

                    pieces[idx] = RigidStructurePiece.Create(
                        (uint)(1000 + idx),
                        RigidTimberPieceKind.Plank,
                        TimberWoodSpecies.Pine,
                        2.20f,
                        0.20f,
                        new Vector3(baseX + lx, ly, baseZ + lz),
                        Quaternion.Identity,
                        RigidTimberState.StaticAnchored);
                    pieces[idx].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
                    spatialIndex.UpsertPiece(idx, in pieces[idx]);
                    idx++;
                }
            }

            // 2) Showcase test evi (cx=0, cz=0): 1. kat kalasi (top=33.73m), 2. kat kalasi (top=36.41m), dikey duvar (X=9.35m)
            int floor1Idx = idx++;
            pieces[floor1Idx] = RigidStructurePiece.Create(
                900_001u,
                RigidTimberPieceKind.Plank,
                TimberWoodSpecies.Pine,
                2.20f,
                0.20f,
                new Vector3(8.0f, 33.7075f, 8.0f),
                Quaternion.Identity,
                RigidTimberState.StaticAnchored);
            pieces[floor1Idx].HalfExtents = new Vector3(1.10f, 0.0225f, 1.10f); // top = 33.73m
            spatialIndex.UpsertPiece(floor1Idx, in pieces[floor1Idx]);

            int floor2Idx = idx++;
            pieces[floor2Idx] = RigidStructurePiece.Create(
                900_002u,
                RigidTimberPieceKind.Plank,
                TimberWoodSpecies.Pine,
                2.20f,
                0.20f,
                new Vector3(8.0f, 36.3875f, 8.0f),
                Quaternion.Identity,
                RigidTimberState.StaticAnchored);
            pieces[floor2Idx].HalfExtents = new Vector3(1.10f, 0.0225f, 1.10f); // top = 36.41m
            spatialIndex.UpsertPiece(floor2Idx, in pieces[floor2Idx]);

            int wallIdx = idx++;
            pieces[wallIdx] = RigidStructurePiece.Create(
                900_003u,
                RigidTimberPieceKind.Log,
                TimberWoodSpecies.Oak,
                2.60f,
                0.44f,
                new Vector3(9.35f, 37.50f, 8.0f),
                Quaternion.Identity,
                RigidTimberState.StaticAnchored);
            pieces[wallIdx].HalfExtents = new Vector3(0.22f, 1.30f, 1.10f);
            spatialIndex.UpsertPiece(wallIdx, in pieces[wallIdx]);

            Assert.That(idx, Is.EqualTo(totalPieces));
            Assert.That(spatialIndex.IndexedPieceCount, Is.EqualTo(totalPieces));
            Assert.That(spatialIndex.ActiveChunkCount, Is.GreaterThanOrEqualTo(200));

            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindPieces(pieces, totalPieces, removed);
            resolver.BindSpatialIndex(spatialIndex);

            // 3) 2. kat kalas isabeti + 1. kat kalas isabeti dogrulamasi
            Vector3 probeFloor2 = new Vector3(8.50f, 37.20f, 8.0f);
            Assert.That(
                resolver.TrySampleHighestSupportBelow(probeFloor2, searchCeilingY: 37.50f, itemRadiusM: 0.08f, out WorldSurfaceHit floor2Hit),
                Is.True);
            Assert.That(floor2Hit.SupportPieceIdx, Is.EqualTo(floor2Idx));
            Assert.That(floor2Hit.SurfaceY, Is.EqualTo(36.41f).Within(0.01f));

            Vector3 probeFloor1 = new Vector3(8.00f, 34.40f, 8.0f);
            Assert.That(
                resolver.TrySampleHighestSupportBelow(probeFloor1, searchCeilingY: 35.00f, itemRadiusM: 0.08f, out WorldSurfaceHit floor1Hit),
                Is.True);
            Assert.That(floor1Hit.SupportPieceIdx, Is.EqualTo(floor1Idx));
            Assert.That(floor1Hit.SurfaceY, Is.EqualTo(33.73f).Within(0.01f));

            // 4) Yatay duvar carpmasi & sekme dogrulamasi
            Vector3 prevPos = new Vector3(8.80f, 36.70f, 8.0f);
            Vector3 nextPos = new Vector3(9.45f, 36.70f, 8.0f);
            Vector3 throwVel = new Vector3(2.35f, 0.0f, 0.0f);
            bool wallHit = resolver.TryResolveHorizontalItemCollision(prevPos, ref nextPos, ref throwVel, itemRadiusM: 0.08f);
            Assert.That(wallHit, Is.True, "Item thrown toward wall must bounce with spatial index bound.");
            Assert.That(nextPos.X, Is.LessThan(9.16f));
            Assert.That(throwVel.X, Is.LessThan(0.0f));

            // 5) Brute-force fallback (spatialIndex == null) ile birebir sonuc esitligi
            resolver.BindSpatialIndex(null);
            Assert.That(
                resolver.TrySampleHighestSupportBelow(probeFloor2, searchCeilingY: 37.50f, itemRadiusM: 0.08f, out WorldSurfaceHit bruteHit),
                Is.True);
            Assert.That(bruteHit.SupportPieceIdx, Is.EqualTo(floor2Hit.SupportPieceIdx));
            Assert.That(bruteHit.SurfaceY, Is.EqualTo(floor2Hit.SurfaceY).Within(1e-5f));

            // 6) Spatial index tekrar bagla -> warmup -> 1.000'er dikey + yatay sorguda 0 B GC!
            resolver.BindSpatialIndex(spatialIndex);
            long resolverAlloc = Measure50kResolverQueriesAllocBytes(resolver, probeFloor2, prevPos, floor2Idx, out int hitTotal);
            Assert.That(hitTotal, Is.EqualTo(2000), "All 1,000 2nd-floor + 1,000 wall bounce queries must succeed.");
            Assert.That(resolverAlloc, Is.EqualTo(0L),
                "50,100-piece spatial-indexed surface & horizontal collision queries must allocate 0 bytes after warmup.");
        }

        [Test]
        public void TwoStoryHouse_SillBeamsMortisedIntoTallFoundationPosts_PlusYardStack_ZeroDynamicLeaks()
        {
            const int houseIslandId = 22;
            const float halfX = 3.20f;
            const float halfZ = 2.40f;
            const float storyH = 2.60f;
            const float embedDepth = 1.50f;
            const float sillDiam = 0.28f;
            const float sillY = 0.045f;
            const float beamDiam = 0.36f;
            const float secondFloorBeamY = storyH + 0.085f;

            var pieces = new List<RigidStructurePiece>(160);
            var soils = new List<SoilEmbedProfile>(16);
            var bonds = new List<CornerBond4Interface>(320);
            uint nextPid = 14330u;
            uint nextBid = 1u;

            Quaternion qAxisX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            Quaternion qAxisZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
            Quaternion qPlankX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);

            // 1) 8-piece RestingUnfastened construction yard lumber stack (islandId = 0, 2 skids + 6 planks on flat ground Y=0)
            for (int sk = -1; sk <= 1; sk += 2)
            {
                var skid = RigidStructurePiece.Create(
                    nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 0.90f, 0.20f,
                    new Vector3(4.55f, 0.04f, 1.25f + sk * 0.72f), Quaternion.Identity, RigidTimberState.RestingUnfastened);
                skid.HalfExtents = new Vector3(0.45f, 0.04f, 0.07f);
                skid.IslandId = 0;
                pieces.Add(skid);
            }
            for (int layer = 0; layer < 2; layer++)
            {
                float py = 0.08f + (layer + 0.5f) * 0.045f;
                for (int col = -1; col <= 1; col++)
                {
                    var stPlank = RigidStructurePiece.Create(
                        nextPid++, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                        new Vector3(4.55f + col * 0.26f, py, 1.25f), Quaternion.Identity, RigidTimberState.RestingUnfastened);
                    stPlank.HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
                    stPlank.IslandId = 0;
                    pieces.Add(stPlank);
                }
            }

            // 2) 8 tall 2-story Cobblestone-embedded foundation posts (CoM at Y = +1.91m..+2.60m >> sillY = 0.045m!)
            Vector3[] postXZ =
            {
                new Vector3(-halfX, 0f, -halfZ),
                new Vector3( halfX, 0f, -halfZ),
                new Vector3( halfX, 0f,  halfZ),
                new Vector3(-halfX, 0f,  halfZ),
                new Vector3(-halfX, 0f,  0f),
                new Vector3( halfX, 0f,  0f),
                new Vector3(-1.05f, 0f, -halfZ),
                new Vector3( 1.05f, 0f, -halfZ)
            };
            float cornerTotalH = embedDepth + storyH * 2f + 0.12f;
            float ridgeTotalH = embedDepth + storyH * 2f + 1.40f + 0.12f;
            float jambTotalH = embedDepth + storyH + 0.12f;
            float[] postLens = { cornerTotalH, cornerTotalH, cornerTotalH, cornerTotalH, ridgeTotalH, ridgeTotalH, jambTotalH, jambTotalH };
            float[] postDiams = { 0.54f, 0.54f, 0.54f, 0.54f, 0.48f, 0.48f, 0.42f, 0.42f };
            int[] postIdx = new int[8];

            var flatSoil = new FlatSoilSampler(0.0f);

            for (int c = 0; c < 8; c++)
            {
                var post = RigidStructurePiece.Create(
                    nextPid++, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, postLens[c], postDiams[c],
                    new Vector3(postXZ[c].X, postLens[c] * 0.5f - embedDepth, postXZ[c].Z), Quaternion.Identity, RigidTimberState.StaticAnchored);
                post.IslandId = houseIslandId;
                postIdx[c] = pieces.Count;
                pieces.Add(post);

                SoilEmbedProfile prof = SoilEmbedmentEvaluator.SampleAndBuildProfile(
                    in post, flatSoil, compactionFactor: 0.94f, hasStoneCollar: true);
                soils.Add(prof);
            }

            void AddSeatBond(int idxA, int idxB, TimberJoineryKind joinery, float diam, Vector3 pos)
            {
                RigidStructurePiece pA = pieces[idxA];
                RigidStructurePiece pB = pieces[idxB];
                CornerBond4Interface b = ReducedAemBondEvaluator.CreateInterface(
                    nextBid++, in pA, in pB, pos, Vector3.UnitY, diam * 0.5f, diam * 0.5f, joinery);
                b.LoadRole = StructuralBondLoadRole.LoadBearingVerticalOrSeat;
                bonds.Add(b);
            }

            // 3) Heavy 2nd-floor & eave beams created BEFORE 1st-floor sill beams (exact Stage 5 -> Stage 6 order!)
            int fMid = pieces.Count;
            var fMidPiece = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 6.75f, beamDiam, new Vector3(0f, secondFloorBeamY, -halfZ), qAxisX);
            fMidPiece.IslandId = houseIslandId;
            pieces.Add(fMidPiece);
            int bMid = pieces.Count;
            var bMidPiece = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 6.75f, beamDiam, new Vector3(0f, secondFloorBeamY, halfZ), qAxisX);
            bMidPiece.IslandId = houseIslandId;
            pieces.Add(bMidPiece);

            AddSeatBond(postIdx[0], fMid, TimberJoineryKind.SideMortisePegged, beamDiam, new Vector3(-halfX, secondFloorBeamY, -halfZ));
            AddSeatBond(postIdx[1], fMid, TimberJoineryKind.SideMortisePegged, beamDiam, new Vector3(halfX, secondFloorBeamY, -halfZ));
            AddSeatBond(postIdx[6], fMid, TimberJoineryKind.Pegged, beamDiam, new Vector3(-1.05f, secondFloorBeamY, -halfZ));
            AddSeatBond(postIdx[7], fMid, TimberJoineryKind.Pegged, beamDiam, new Vector3(1.05f, secondFloorBeamY, -halfZ));
            AddSeatBond(postIdx[3], bMid, TimberJoineryKind.SideMortisePegged, beamDiam, new Vector3(-halfX, secondFloorBeamY, halfZ));
            AddSeatBond(postIdx[2], bMid, TimberJoineryKind.SideMortisePegged, beamDiam, new Vector3(halfX, secondFloorBeamY, halfZ));

            // Add heavy upper wall logs onto posts (> 15,000 kg superstructure load on corner posts!)
            for (int row = 0; row < 12; row++)
            {
                float ly = 2.80f + row * 0.22f;
                int fLog = pieces.Count;
                var lpF = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 6.2f, 0.46f, new Vector3(0f, ly, -halfZ), qAxisX);
                lpF.IslandId = houseIslandId;
                pieces.Add(lpF);
                AddSeatBond(postIdx[0], fLog, TimberJoineryKind.GroovedChannel, 0.46f, new Vector3(-halfX, ly, -halfZ));
                AddSeatBond(postIdx[1], fLog, TimberJoineryKind.GroovedChannel, 0.46f, new Vector3(halfX, ly, -halfZ));

                int bLog = pieces.Count;
                var lpB = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 6.2f, 0.46f, new Vector3(0f, ly, halfZ), qAxisX);
                lpB.IslandId = houseIslandId;
                pieces.Add(lpB);
                AddSeatBond(postIdx[3], bLog, TimberJoineryKind.GroovedChannel, 0.46f, new Vector3(-halfX, ly, halfZ));
                AddSeatBond(postIdx[2], bLog, TimberJoineryKind.GroovedChannel, 0.46f, new Vector3(halfX, ly, halfZ));
            }

            // 4) Stage 6: 1st-floor sill frame + all 57 nailed 1st-floor planks
            int fSillHdr = pieces.Count;
            var fSillP = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 6.70f, sillDiam, new Vector3(0f, sillY, -halfZ), qAxisX);
            fSillP.IslandId = houseIslandId;
            pieces.Add(fSillP);

            int bSillHdr = pieces.Count;
            var bSillP = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 6.70f, sillDiam, new Vector3(0f, sillY, halfZ), qAxisX);
            bSillP.IslandId = houseIslandId;
            pieces.Add(bSillP);

            AddSeatBond(postIdx[0], fSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(-halfX, sillY, -halfZ));
            AddSeatBond(postIdx[1], fSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(halfX, sillY, -halfZ));
            AddSeatBond(postIdx[6], fSillHdr, TimberJoineryKind.Pegged, sillDiam, new Vector3(-1.05f, sillY, -halfZ));
            AddSeatBond(postIdx[7], fSillHdr, TimberJoineryKind.Pegged, sillDiam, new Vector3(1.05f, sillY, -halfZ));
            AddSeatBond(postIdx[3], bSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(-halfX, sillY, halfZ));
            AddSeatBond(postIdx[2], bSillHdr, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(halfX, sillY, halfZ));

            float[] joistXs = { -3.20f, -1.60f, 0.00f, 1.60f, 3.20f };
            int[] sillJoists = new int[joistXs.Length];
            for (int j = 0; j < joistXs.Length; j++)
            {
                int sj = pieces.Count;
                var sjP = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 5.00f, sillDiam, new Vector3(joistXs[j], sillY, 0f), qAxisZ);
                sjP.IslandId = houseIslandId;
                pieces.Add(sjP);
                sillJoists[j] = sj;

                if (j == 0)
                {
                    AddSeatBond(postIdx[0], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(-halfX, sillY, -halfZ));
                    AddSeatBond(postIdx[4], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(-halfX, sillY, 0f));
                    AddSeatBond(postIdx[3], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(-halfX, sillY, halfZ));
                }
                else if (j == joistXs.Length - 1)
                {
                    AddSeatBond(postIdx[1], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(halfX, sillY, -halfZ));
                    AddSeatBond(postIdx[5], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(halfX, sillY, 0f));
                    AddSeatBond(postIdx[2], sj, TimberJoineryKind.SideMortisePegged, sillDiam, new Vector3(halfX, sillY, halfZ));
                }
                else
                {
                    AddSeatBond(fSillHdr, sj, TimberJoineryKind.Pegged, sillDiam, new Vector3(joistXs[j], sillY, -halfZ));
                    AddSeatBond(bSillHdr, sj, TimberJoineryKind.Pegged, sillDiam, new Vector3(joistXs[j], sillY, halfZ));
                }
            }

            int sillAux = pieces.Count;
            var sillAuxP = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.90f, sillDiam, new Vector3(1.10f, sillY, 0f), qAxisZ);
            sillAuxP.IslandId = houseIslandId;
            pieces.Add(sillAuxP);
            AddSeatBond(fSillHdr, sillAux, TimberJoineryKind.Pegged, sillDiam, new Vector3(1.10f, sillY, -halfZ));
            AddSeatBond(bSillHdr, sillAux, TimberJoineryKind.Pegged, sillDiam, new Vector3(1.10f, sillY, halfZ));

            void AddFloorPlank(float cx, float cz, float len, int supA, float supAX, int supB, float supBX)
            {
                int pIdx = pieces.Count;
                var pl = RigidStructurePiece.Create(nextPid++, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, len, 0.20f, new Vector3(cx, 0.2075f, cz), qPlankX);
                pl.HalfExtents = new Vector3(0.12f, 0.0225f, len * 0.5f);
                pl.IslandId = houseIslandId;
                pieces.Add(pl);
                AddSeatBond(supA, pIdx, TimberJoineryKind.IronNailed, 0.16f, new Vector3(supAX, 0.185f, cz));
                AddSeatBond(supB, pIdx, TimberJoineryKind.IronNailed, 0.16f, new Vector3(supBX, 0.185f, cz));
            }

            const int deckRows = 19;
            float startRowZ = -((deckRows - 1) * 0.5f) * 0.242f;
            for (int r = 0; r < deckRows; r++)
            {
                float lz = startRowZ + r * 0.242f;
                AddFloorPlank(-2.12f, lz, 2.20f, sillJoists[0], -3.14f, sillJoists[1], -1.60f);
                AddFloorPlank( 0.09f, lz, 2.20f, sillJoists[2],  0.00f, sillAux,        1.10f);
                AddFloorPlank( 2.21f, lz, 2.02f, sillJoists[3],  1.60f, sillJoists[4],  3.14f);
            }

            RigidStructurePiece[] pieceArr = pieces.ToArray();
            SoilEmbedProfile[] soilArr = soils.ToArray();
            CornerBond4Interface[] bondArr = bonds.ToArray();
            var eqSolver = new TimberStaticEquilibriumSolver();

            int wokenStructural = eqSolver.EvaluateDirtyIsland(houseIslandId, pieceArr, soilArr, bondArr, Vector3.Zero, currentTick: 21);
            int wokenResting = XpbdRigidTimberSolver.WakeUnsupportedRestingPieces(pieceArr, flatSoil);

            Assert.That(wokenStructural, Is.EqualTo(0), "Intact 2-story house must have ZERO waking sill beams or 1st-floor planks!");
            Assert.That(wokenResting, Is.EqualTo(0), "Level construction yard lumber stack must have ZERO waking resting pieces!");
        }

        [Test]
        public void XpbdStep2b_72DynamicPlanksIn4800PieceVillage_Under5MsPerTick_ZeroGc_AndSettlesFast()
        {
            const int totalPieces = 4800;
            const int dynamicCount = 72;
            var pieces = new RigidStructurePiece[totalPieces];
            var bonds = Array.Empty<CornerBond4Interface>();
            var flatSoil = new FlatSoilSampler(0.0f);
            Quaternion qPlankX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);

            // 1) 400 dense nearby static pieces inside the same house footprint [-4..4, 0..7, -4..4]
            int idx = 0;
            for (int s = 0; s < 400; s++)
            {
                float sx = ((s % 10) - 4.5f) * 0.75f;
                float sy = 1.60f + ((s / 50) * 0.55f);
                float sz = (((s / 10) % 5) - 2.0f) * 1.10f;
                pieces[idx] = RigidStructurePiece.Create(
                    (uint)(20_000 + idx), RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 3.20f, 0.42f,
                    new Vector3(sx, sy, sz), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f), RigidTimberState.StaticAnchored);
                idx++;
            }

            // 2) Remaining 4,328 village static pieces across neighboring buildings
            while (idx < totalPieces - dynamicCount)
            {
                int h = idx / 220;
                float hx = ((h % 6) + 1) * 18.0f;
                float hz = ((h / 6) + 1) * 18.0f;
                pieces[idx] = RigidStructurePiece.Create(
                    (uint)(20_000 + idx), RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                    new Vector3(hx + (idx % 7) * 0.4f, 0.5f + (idx % 5) * 0.6f, hz + (idx % 9) * 0.4f), qPlankX, RigidTimberState.StaticAnchored);
                pieces[idx].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
                idx++;
            }

            // 3) 72 DynamicActive falling planks/beams inside the target house (Y = 0.25m..0.85m above ground)
            int dynStart = idx;
            for (int d = 0; d < dynamicCount; d++)
            {
                float dx = ((d % 9) - 4) * 0.72f;
                float dy = 0.22f + (d % 4) * 0.14f;
                float dz = ((d / 9) - 3.5f) * 0.55f;
                pieces[idx] = RigidStructurePiece.Create(
                    (uint)(50_000 + d), RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                    new Vector3(dx, dy, dz), qPlankX, RigidTimberState.DynamicActive);
                pieces[idx].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
                idx++;
            }

            var solver = new XpbdRigidTimberSolver();

            // Warmup + steady-state 0 B GC measurement
            _ = solver.StepActiveDynamics(pieces, bonds, flatSoil, 1f / 60f, currentTick: 1);
            long allocBytes = MeasureXpbdStepAllocBytes(solver, pieces, bonds, flatSoil);
            Assert.That(allocBytes, Is.EqualTo(0L), "XpbdRigidTimberSolver.StepActiveDynamics must allocate 0 bytes in steady state!");

            // Reset the 72 dynamic pieces to measure full 20-tick active Step 2b throughput + settle tick count
            for (int d = 0; d < dynamicCount; d++)
            {
                int pIdx = dynStart + d;
                float dx = ((d % 9) - 4) * 0.72f;
                float dy = 0.22f + (d % 4) * 0.14f;
                float dz = ((d / 9) - 3.5f) * 0.55f;
                pieces[pIdx].Position = new Vector3(dx, dy, dz);
                pieces[pIdx].Rotation = qPlankX;
                pieces[pIdx].LinearVelocity = Vector3.Zero;
                pieces[pIdx].AngularVelocity = Vector3.Zero;
                pieces[pIdx].State = RigidTimberState.DynamicActive;
                pieces[pIdx].InvMass = 1.0f / MathF.Max(1.0f, pieces[pIdx].MassKg);
                pieces[pIdx].SleepTimerSec = 0f;
            }

            Stopwatch sw = Stopwatch.StartNew();
            const int timedTicks = 20;
            for (int t = 0; t < timedTicks; t++)
            {
                solver.StepActiveDynamics(pieces, bonds, flatSoil, 1f / 60f, currentTick: 10 + t);
            }
            sw.Stop();
            double avgMsPerTick = sw.Elapsed.TotalMilliseconds / timedTicks;
            Assert.That(avgMsPerTick, Is.LessThan(5.0),
                $"72 dynamic pieces in 4,800-piece village took {avgMsPerTick:F3} ms/tick (must be < 5.0 ms/tick)!");

            int remaining = dynamicCount;
            int totalTicks = timedTicks;
            while (remaining > 0 && totalTicks < 130)
            {
                remaining = solver.StepActiveDynamics(pieces, bonds, flatSoil, 1f / 60f, currentTick: 10 + totalTicks);
                totalTicks++;
            }
            Assert.That(remaining, Is.EqualTo(0), $"All 72 fallen planks must settle cleanly to sleep (settled at tick {totalTicks})!");
            Assert.That(totalTicks, Is.LessThanOrEqualTo(120), $"Fallen planks took {totalTicks} ticks to settle (must be <= 120 ticks)!");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureXpbdStepAllocBytes(
            XpbdRigidTimberSolver solver,
            RigidStructurePiece[] pieces,
            CornerBond4Interface[] bonds,
            IVoxelSoilSampler soil)
        {
            for (int w = 0; w < 4; w++)
            {
                solver.StepActiveDynamics(pieces, bonds, soil, 1f / 60f, currentTick: 2 + w);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 6; i++)
            {
                solver.StepActiveDynamics(pieces, bonds, soil, 1f / 60f, currentTick: 6 + i);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private sealed class FlatSoilSampler : IVoxelSoilSampler
        {
            private readonly float _groundY;
            public FlatSoilSampler(float groundY) => _groundY = groundY;

            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                materialId = MaterialIdCatalog.Cobblestone;
                return worldY <= _groundY;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                surfaceY = _groundY;
                materialId = MaterialIdCatalog.Dirt;
                return true;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSameChunkUpsertAllocBytes(TimberChunkSpatialIndex index)
        {
            Vector3 min = new Vector3(-16.8f, 0.2f, -16.8f);
            Vector3 max = new Vector3(-15.2f, 2.7f, -15.2f);
            for (int w = 0; w < 64; w++)
            {
                index.UpsertPiece(10, min, max);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
            {
                index.UpsertPiece(10, min, max);
            }
            return GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureQueryRayAllocBytes(
            TimberChunkSpatialIndex index,
            Vector3 diagDir,
            float diagLen,
            int[] outBuf,
            int[] visitStamp,
            ref int stamp,
            out int checksum)
        {
            Vector3 origin = new Vector3(2.0f, 10.0f, 2.0f);
            Span<int> outSpan = outBuf;
            for (int w = 0; w < 64; w++)
            {
                index.QueryRayXZ(origin, diagDir, diagLen, padM: 0.35f, outSpan, visitStamp, ref stamp);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            int sum = 0;
            for (int i = 0; i < 200; i++)
            {
                sum += index.QueryRayXZ(origin, diagDir, diagLen, padM: 0.35f, outSpan, visitStamp, ref stamp);
            }
            long delta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            checksum = sum;
            return delta;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long Measure50kResolverQueriesAllocBytes(
            UniversalWorldSurfaceResolver resolver,
            Vector3 probeFloor2,
            Vector3 prevPos,
            int floor2Idx,
            out int hitTotal)
        {
            for (int w = 0; w < 64; w++)
            {
                resolver.TrySampleHighestSupportBelow(probeFloor2, 37.50f, 0.08f, out _);
                Vector3 wpNext = new Vector3(9.45f, 36.70f, 8.0f);
                Vector3 wpVel = new Vector3(2.35f, 0.0f, 0.0f);
                resolver.TryResolveHorizontalItemCollision(prevPos, ref wpNext, ref wpVel, 0.08f);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            int hits = 0;
            for (int iter = 0; iter < 1000; iter++)
            {
                if (resolver.TrySampleHighestSupportBelow(probeFloor2, 37.50f, 0.08f, out WorldSurfaceHit h) &&
                    h.SupportPieceIdx == floor2Idx)
                {
                    hits++;
                }

                Vector3 iterNext = new Vector3(9.45f, 36.70f, 8.0f);
                Vector3 iterVel = new Vector3(2.35f, 0.0f, 0.0f);
                if (resolver.TryResolveHorizontalItemCollision(prevPos, ref iterNext, ref iterVel, 0.08f) &&
                    iterVel.X < 0f)
                {
                    hits++;
                }
            }
            long delta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            hitTotal = hits;
            return delta;
        }

        private static bool Contains(int[] arr, int count, int value)
        {
            for (int i = 0; i < count; i++)
            {
                if (arr[i] == value)
                    return true;
            }
            return false;
        }
    }
}
