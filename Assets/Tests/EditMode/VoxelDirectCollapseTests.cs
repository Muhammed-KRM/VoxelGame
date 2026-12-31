#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Construction;
using Stratocraft.Contracts.Telemetry;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Tests.EditMode
{
    /// <summary>
    /// Faz 4 (DOK4 §7 &amp; Bug #6): Voxel-Direct Ground Truth Collapse, 1.10m cevre temel perdesi hayalet hull engeli,
    /// supportCount == 0 kosulsuz cokmesi (&lt; 10 parca radye dahil), ActionTraceCategory.Collapse telemetrisi ve
    /// StructuralPieceKind (0..18 == RigidTimberPieceKind, TimberBrace = 5 + 19..27 acik v7 rolleri) sozlesme testleri.
    /// </summary>
    [TestFixture]
    public sealed class VoxelDirectCollapseTests
    {
        private static Dictionary<(int cx, int cz), uint[]> BuildSolidVoxelWorld(
            int minCx,
            int maxCx,
            int minCz,
            int maxCz,
            int topSolidVoxelY,
            int chunkHeightY = 64)
        {
            var chunks = new Dictionary<(int cx, int cz), uint[]>();
            uint solidDirt = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.Dirt,
                VoxelBitUtility.FullDensity,
                shapeId: 0,
                rot24: 0,
                origin: default,
                dmg4: 0);

            for (int cx = minCx; cx <= maxCx; cx++)
            {
                for (int cz = minCz; cz <= maxCz; cz++)
                {
                    var vox = new uint[chunkHeightY * 256];
                    for (int y = 1; y <= topSolidVoxelY && y < chunkHeightY; y++)
                    {
                        int yOff = y << 8;
                        for (int col = 0; col < 256; col++)
                        {
                            vox[yOff | col] = solidDirt;
                        }
                    }
                    chunks[(cx, cz)] = vox;
                }
            }
            return chunks;
        }

        private static RigidStructurePiece CreateBoxPiece(
            uint id,
            int islandId,
            RigidTimberPieceKind kind,
            Vector3 center,
            Vector3 halfExtents,
            bool grounded,
            float massKg)
        {
            return new RigidStructurePiece
            {
                PieceId = id,
                IslandId = islandId,
                State = RigidTimberState.StaticAnchored,
                Kind = kind,
                Species = TimberWoodSpecies.Oak,
                NotchFlags = TimberJoineryKind.ConcreteMonolithicPour,
                Flags = grounded ? RigidStructurePiece.FlagGroundedAnchor : (byte)0,
                Position = center,
                Rotation = Quaternion.Identity,
                HalfExtents = halfExtents,
                LengthM = MathF.Max(halfExtents.X, MathF.Max(halfExtents.Y, halfExtents.Z)) * 2f,
                DiameterM = MathF.Min(halfExtents.X, MathF.Min(halfExtents.Y, halfExtents.Z)) * 2f,
                MassKg = massKg,
                InvMass = 0f
            };
        }

        private static CornerBond4Interface CreateLoadBond(
            uint bondId,
            in RigidStructurePiece a,
            in RigidStructurePiece b,
            Vector3 worldContact)
        {
            Vector3 la = worldContact - a.Position;
            Vector3 lb = worldContact - b.Position;
            return new CornerBond4Interface
            {
                BondId = bondId,
                PieceA = a.PieceId,
                PieceB = b.PieceId,
                Joinery = TimberJoineryKind.ConcreteMonolithicPour,
                LoadRole = StructuralBondLoadRole.LoadBearingVerticalOrSeat,
                ContactAreaM2 = 0.16f,
                LocalA0 = la, LocalA1 = la, LocalA2 = la, LocalA3 = la,
                LocalB0 = lb, LocalB1 = lb, LocalB2 = lb, LocalB3 = lb,
                CornerBrokenMask = 0,
                IsActive = 1
            };
        }

        /// <summary>
        /// Gercekci 2-katli betonarme ev kurar:
        /// -1.60..-1.10m radye temel (ConcreteFoundationSlab) + 4 adet 1.10m cevre temel perdesi (ConcreteStemWall)
        /// + 0.55m bakim basamagi + -0.16..0.00m subasman plak + Kat 0 ve Kat 1 kolon, kiris, beton doseme ve tugla duvarlar.
        /// </summary>
        private static void BuildTwoStoryReinforcedConcreteHouse(
            float baseY,
            out RigidStructurePiece[] pieces,
            out CornerBond4Interface[] bonds)
        {
            const int isl = 77;
            var pList = new List<RigidStructurePiece>(32);
            var bList = new List<CornerBond4Interface>(64);
            uint nextPid = 1;
            uint nextBid = 1;

            // 1) Radye temel plagi (-1.60m .. -1.10m, center = baseY - 1.35m, 5.40m x 0.50m x 5.40m)
            var raft = CreateBoxPiece(
                nextPid++, isl, RigidTimberPieceKind.ConcreteElement,
                new Vector3(8f, baseY - 1.35f, 8f),
                new Vector3(2.70f, 0.25f, 2.70f),
                grounded: true, massKg: 8500f);
            pList.Add(raft);

            // 2) 4 adet 1.10m cevre temel perdesi (-1.10m .. -0.16m, stemNetH = 0.94m, 0.35m kalinlik — Flags |= 2 ile dogar!)
            float stemY = baseY - 1.10f + 0.47f;
            var stemS = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, stemY, 8f - 2.525f), new Vector3(2.70f, 0.47f, 0.175f), grounded: true, massKg: 1400f);
            var stemN = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, stemY, 8f + 2.525f), new Vector3(2.70f, 0.47f, 0.175f), grounded: true, massKg: 1400f);
            var stemW = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f - 2.525f, stemY, 8f), new Vector3(0.175f, 0.47f, 2.70f), grounded: true, massKg: 1400f);
            var stemE = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f + 2.525f, stemY, 8f), new Vector3(0.175f, 0.47f, 2.70f), grounded: true, massKg: 1400f);
            pList.Add(stemS); pList.Add(stemN); pList.Add(stemW); pList.Add(stemE);

            bList.Add(CreateLoadBond(nextBid++, in raft, in stemS, new Vector3(8f, baseY - 1.10f, 8f - 2.525f)));
            bList.Add(CreateLoadBond(nextBid++, in raft, in stemN, new Vector3(8f, baseY - 1.10f, 8f + 2.525f)));
            bList.Add(CreateLoadBond(nextBid++, in raft, in stemW, new Vector3(8f - 2.525f, baseY - 1.10f, 8f)));
            bList.Add(CreateLoadBond(nextBid++, in raft, in stemE, new Vector3(8f + 2.525f, baseY - 1.10f, 8f)));

            // 3) 0.55m bakim basamagi (-1.10m .. -0.55m) + Subasman 1. kat zemin dosemesi (-0.16m .. 0.00m)
            var sumpStep = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, baseY - 0.825f, 8f - 2.10f), new Vector3(0.45f, 0.275f, 0.25f), grounded: true, massKg: 300f);
            var subFloor = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, baseY - 0.08f, 8f), new Vector3(2.70f, 0.08f, 2.70f), grounded: true, massKg: 2600f);
            pList.Add(sumpStep);
            pList.Add(subFloor);
            bList.Add(CreateLoadBond(nextBid++, in raft, in sumpStep, new Vector3(8f, baseY - 1.10f, 8f - 2.10f)));
            bList.Add(CreateLoadBond(nextBid++, in stemS, in subFloor, new Vector3(8f, baseY - 0.16f, 8f - 2.525f)));
            bList.Add(CreateLoadBond(nextBid++, in stemN, in subFloor, new Vector3(8f, baseY - 0.16f, 8f + 2.525f)));
            bList.Add(CreateLoadBond(nextBid++, in stemW, in subFloor, new Vector3(8f - 2.525f, baseY - 0.16f, 8f)));
            bList.Add(CreateLoadBond(nextBid++, in stemE, in subFloor, new Vector3(8f + 2.525f, baseY - 0.16f, 8f)));

            // 4) Kat 0 (4 kose betonarme kolon: -1.60m .. +2.60m -> len = 4.20m, he.Y = 2.10m)
            Vector2[] corners =
            {
                new Vector2(8f - 2.40f, 8f - 2.40f),
                new Vector2(8f + 2.40f, 8f - 2.40f),
                new Vector2(8f - 2.40f, 8f + 2.40f),
                new Vector2(8f + 2.40f, 8f + 2.40f)
            };

            var colS0 = new RigidStructurePiece[4];
            for (int c = 0; c < 4; c++)
            {
                colS0[c] = CreateBoxPiece(
                    nextPid++, isl, RigidTimberPieceKind.ConcreteElement,
                    new Vector3(corners[c].X, baseY + 0.50f, corners[c].Y),
                    new Vector3(0.20f, 2.10f, 0.20f),
                    grounded: true, massKg: 1600f);
                pList.Add(colS0[c]);
                bList.Add(CreateLoadBond(nextBid++, in raft, in colS0[c], new Vector3(corners[c].X, baseY - 1.10f, corners[c].Y)));
                bList.Add(CreateLoadBond(nextBid++, in subFloor, in colS0[c], new Vector3(corners[c].X, baseY - 0.08f, corners[c].Y)));
            }

            // 5) Kat 1 kirisler (y = +2.78m) + Kat 1 betonarme doseme (y = +3.06m, 0.20m kalinlik)
            float b1Y = baseY + 2.78f;
            var beam1S = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, b1Y, 8f - 2.40f), new Vector3(2.60f, 0.18f, 0.18f), grounded: false, massKg: 900f);
            var beam1N = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, b1Y, 8f + 2.40f), new Vector3(2.60f, 0.18f, 0.18f), grounded: false, massKg: 900f);
            var beam1W = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f - 2.40f, b1Y, 8f), new Vector3(0.18f, 0.18f, 2.60f), grounded: false, massKg: 900f);
            var beam1E = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f + 2.40f, b1Y, 8f), new Vector3(0.18f, 0.18f, 2.60f), grounded: false, massKg: 900f);
            pList.Add(beam1S); pList.Add(beam1N); pList.Add(beam1W); pList.Add(beam1E);

            bList.Add(CreateLoadBond(nextBid++, in colS0[0], in beam1S, new Vector3(corners[0].X, baseY + 2.60f, corners[0].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[1], in beam1S, new Vector3(corners[1].X, baseY + 2.60f, corners[1].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[2], in beam1N, new Vector3(corners[2].X, baseY + 2.60f, corners[2].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[3], in beam1N, new Vector3(corners[3].X, baseY + 2.60f, corners[3].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[0], in beam1W, new Vector3(corners[0].X, baseY + 2.60f, corners[0].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[2], in beam1W, new Vector3(corners[2].X, baseY + 2.60f, corners[2].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[1], in beam1E, new Vector3(corners[1].X, baseY + 2.60f, corners[1].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS0[3], in beam1E, new Vector3(corners[3].X, baseY + 2.60f, corners[3].Y)));

            float d1Y = baseY + 3.08f;
            var deck1 = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, d1Y, 8f), new Vector3(2.60f, 0.12f, 2.60f), grounded: false, massKg: 3400f);
            pList.Add(deck1);
            bList.Add(CreateLoadBond(nextBid++, in beam1S, in deck1, new Vector3(8f, baseY + 2.96f, 8f - 2.40f)));
            bList.Add(CreateLoadBond(nextBid++, in beam1N, in deck1, new Vector3(8f, baseY + 2.96f, 8f + 2.40f)));
            bList.Add(CreateLoadBond(nextBid++, in beam1W, in deck1, new Vector3(8f - 2.40f, baseY + 2.96f, 8f)));
            bList.Add(CreateLoadBond(nextBid++, in beam1E, in deck1, new Vector3(8f + 2.40f, baseY + 2.96f, 8f)));

            // 6) Kat 2 kolonlar (+3.20m .. +5.60m), cati hatil kirisleri (+5.78m) ve cati betonarme tabliyesi (+6.08m)
            var colS1 = new RigidStructurePiece[4];
            for (int c = 0; c < 4; c++)
            {
                colS1[c] = CreateBoxPiece(
                    nextPid++, isl, RigidTimberPieceKind.ConcreteElement,
                    new Vector3(corners[c].X, baseY + 4.40f, corners[c].Y),
                    new Vector3(0.20f, 1.20f, 0.20f),
                    grounded: false, massKg: 950f);
                pList.Add(colS1[c]);
                bList.Add(CreateLoadBond(nextBid++, in deck1, in colS1[c], new Vector3(corners[c].X, baseY + 3.20f, corners[c].Y)));
                bList.Add(CreateLoadBond(nextBid++, in colS0[c], in colS1[c], new Vector3(corners[c].X, baseY + 2.95f, corners[c].Y)));
            }

            float b2Y = baseY + 5.78f;
            var beam2S = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, b2Y, 8f - 2.40f), new Vector3(2.60f, 0.18f, 0.18f), grounded: false, massKg: 900f);
            var beam2N = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, b2Y, 8f + 2.40f), new Vector3(2.60f, 0.18f, 0.18f), grounded: false, massKg: 900f);
            var beam2W = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f - 2.40f, b2Y, 8f), new Vector3(0.18f, 0.18f, 2.60f), grounded: false, massKg: 900f);
            var beam2E = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f + 2.40f, b2Y, 8f), new Vector3(0.18f, 0.18f, 2.60f), grounded: false, massKg: 900f);
            pList.Add(beam2S); pList.Add(beam2N); pList.Add(beam2W); pList.Add(beam2E);

            bList.Add(CreateLoadBond(nextBid++, in colS1[0], in beam2S, new Vector3(corners[0].X, baseY + 5.60f, corners[0].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[1], in beam2S, new Vector3(corners[1].X, baseY + 5.60f, corners[1].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[2], in beam2N, new Vector3(corners[2].X, baseY + 5.60f, corners[2].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[3], in beam2N, new Vector3(corners[3].X, baseY + 5.60f, corners[3].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[0], in beam2W, new Vector3(corners[0].X, baseY + 5.60f, corners[0].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[2], in beam2W, new Vector3(corners[2].X, baseY + 5.60f, corners[2].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[1], in beam2E, new Vector3(corners[1].X, baseY + 5.60f, corners[1].Y)));
            bList.Add(CreateLoadBond(nextBid++, in colS1[3], in beam2E, new Vector3(corners[3].X, baseY + 5.60f, corners[3].Y)));

            var roofDeck = CreateBoxPiece(nextPid++, isl, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, baseY + 6.08f, 8f), new Vector3(2.60f, 0.12f, 2.60f), grounded: false, massKg: 3400f);
            pList.Add(roofDeck);
            bList.Add(CreateLoadBond(nextBid++, in beam2S, in roofDeck, new Vector3(8f, baseY + 5.96f, 8f - 2.40f)));
            bList.Add(CreateLoadBond(nextBid++, in beam2N, in roofDeck, new Vector3(8f, baseY + 5.96f, 8f + 2.40f)));
            bList.Add(CreateLoadBond(nextBid++, in beam2W, in roofDeck, new Vector3(8f - 2.40f, baseY + 5.96f, 8f)));
            bList.Add(CreateLoadBond(nextBid++, in beam2E, in roofDeck, new Vector3(8f + 2.40f, baseY + 5.96f, 8f)));

            pieces = pList.ToArray();
            bonds = bList.ToArray();
        }

        [Test]
        public void UnderminedRaft_With110cmStemWalls_AndTwoStoryConcreteHouse_Collapses100PercentDynamicActive_ZeroFloatingPieces()
        {
            // Surface Nets topSolidVoxelY = 20 -> baseY = 20.50f, pit kazisi [-1.60m .. 0.00m] -> raftBotY = 18.90f
            const float baseY = 20.50f;
            Dictionary<(int cx, int cz), uint[]> worldChunks = BuildSolidVoxelWorld(-1, 2, -1, 2, topSolidVoxelY: 20);
            var voxelReader = new ChunkMapWorldVoxelReader(worldChunks);

            // Spawn anindaki -1.60m temel cukuru kazisi (gy = 18..20 hava, gy = 17 saglam cukur tabani!)
            voxelReader.CarveAxisAlignedBoxAir(
                new Vector3(8f - 2.70f - 0.35f, baseY - 1.60f, 8f - 2.70f - 0.35f),
                new Vector3(8f + 2.70f + 0.35f, baseY - 0.05f, 8f + 2.70f + 0.35f));

            BuildTwoStoryReinforcedConcreteHouse(baseY, out RigidStructurePiece[] pieces, out CornerBond4Interface[] bonds);
            var removed = new byte[pieces.Length];
            var traceRing = new ActionTraceRingBuffer(64);
            var solver = new TimberStaticEquilibriumSolver { ActionTraceSink = traceRing };

            // ADIM 1: Saglam cukur tabaninda radye voksel-desteklidir, 2 katli betonarme ev %100 ayakta kalir!
            GroundSupportProbeResult intactProbe = VoxelDirectGroundSupportEvaluator.ProbeSlabGroundSupport3x3(voxelReader, in pieces[0]);
            Assert.That(intactProbe.IsUndermined, Is.False);
            Assert.That(intactProbe.SupportRatio01, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(
                VoxelDirectGroundSupportEvaluator.HasVoxelBackedAnchoredConcreteSlabUnder(
                    voxelReader, pieces, removed, 8f, baseY - 1.10f, 8f - 2.525f, excludeIdx: 1),
                Is.True,
                "Saglam radye temel ustundeki 1.10m cevre perde voksel-destekli radye tarafindan korunmalidir.");

            VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors(
                voxelReader, pieces, removed, actionTraceSink: traceRing, frameIndex: 10);
            int intactWoken = solver.EvaluateDirtyIsland(77, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 10);
            Assert.That(intactWoken, Is.EqualTo(0), "Alt vokselleri dolu olan 2 katli betonarme ev kendi kendine cokmemelidir!");
            for (int i = 0; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.StaticAnchored), $"Parca #{i} saglam temelde StaticAnchored kalmali.");
            }

            // ADIM 2: Radye temelin ALTINDAKI zemin vokselleri kazilir (bayat MeshCollider yok, dogrudan IWorldVoxelReader!)
            int carvedUnderRaft = voxelReader.CarveAxisAlignedBoxAir(
                new Vector3(8f - 3.20f, baseY - 3.20f, 8f - 3.20f),
                new Vector3(8f + 3.20f, baseY - 1.60f, 8f + 3.20f));
            Assert.That(carvedUnderRaft, Is.GreaterThan(0));

            // Dizi sirasindan bagimsiz olarak HasVoxelBackedAnchoredConcreteSlabUnder ANINDA false donmelidir!
            Assert.That(
                VoxelDirectGroundSupportEvaluator.HasVoxelBackedAnchoredConcreteSlabUnder(
                    voxelReader, pieces, removed, 8f, baseY - 1.10f, 8f - 2.525f, excludeIdx: 1),
                Is.False,
                "Altindaki vokseller bosalan radye plak Flags &= ~2 olmadan ONCE bile cevre perdeyi/kolonu koruyamaz!");

            int stripped = VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors(
                voxelReader, pieces, removed, actionTraceSink: traceRing, frameIndex: 25);
            Assert.That(stripped, Is.GreaterThanOrEqualTo(9), "Radye, 4 adet 1.10m cevre perde, basamak ve 4 kolon ankraji kalkmali!");

            int collapseWoken = solver.EvaluateDirtyIsland(77, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 25);
            Assert.That(solver.LastEvaluatedSupportCount, Is.EqualTo(0), "Alt kazisi sonrasi supportCount == 0 olmalidir!");
            Assert.That(collapseWoken, Is.EqualTo(pieces.Length));

            int dynamicCount = 0;
            int floatingAnchoredCount = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].State == RigidTimberState.DynamicActive) dynamicCount++;
                if (pieces[i].State == RigidTimberState.StaticAnchored) floatingAnchoredCount++;
            }

            Assert.That(floatingAnchoredCount, Is.EqualTo(0), "SIFIR havada asili parca kalmalidir!");
            Assert.That(dynamicCount, Is.EqualTo(pieces.Length), "Radye + 1.10m cevre perde + 2 katli betonarme %100 DynamicActive olmalidir!");

            // ActionTraceCategory.Collapse telemetri kaniti
            Span<ActionTraceEvent> traces = stackalloc ActionTraceEvent[32];
            int copied = traceRing.CopyRecent(traces);
            Assert.That(copied, Is.GreaterThan(0));
            bool sawAnchorLossTrace = false;
            bool sawZeroSupportCollapseTrace = false;
            for (int t = 0; t < copied; t++)
            {
                if (traces[t].Category != ActionTraceCategory.Collapse) continue;
                if (traces[t].ReasonCode == CollapseTraceReason.AnchorLostVoxelUndermined) sawAnchorLossTrace = true;
                if (traces[t].ReasonCode == CollapseTraceReason.ZeroSupportUnconditionalCollapse &&
                    traces[t].TargetId == 77u &&
                    traces[t].NewState == 0 &&
                    traces[t].NumericPayload == pieces.Length)
                {
                    sawZeroSupportCollapseTrace = true;
                }
            }
            Assert.That(sawAnchorLossTrace, Is.True, "Anchor kaybinda ActionTraceCategory.Collapse (AnchorLostVoxelUndermined) logu dusmeli.");
            Assert.That(sawZeroSupportCollapseTrace, Is.True, "Sifir-destek cokmesinde ActionTraceCategory.Collapse (cluster=77, supportCount=0, dynamicCount=N) logu dusmeli.");
        }

        [Test]
        public void SingleSmallRaftSlab_Under10Pieces_AndUnder2MetersHeight_CollapsesImmediatelyWhenUndermined()
        {
            Dictionary<(int cx, int cz), uint[]> worldChunks = BuildSolidVoxelWorld(0, 1, 0, 1, topSolidVoxelY: 12);
            var voxelReader = new ChunkMapWorldVoxelReader(worldChunks);

            // Tekil (< 10 parca, yukseklik 0.50m < 2.0m!) radye plak (botY = 13.00f -> gy = 12 kati voksel ustunde)
            var pieces = new[]
            {
                CreateBoxPiece(
                    id: 101,
                    islandId: 5,
                    kind: RigidTimberPieceKind.ConcreteElement,
                    center: new Vector3(6f, 13.25f, 6f),
                    halfExtents: new Vector3(1.80f, 0.25f, 1.80f),
                    grounded: true,
                    massKg: 3800f)
            };
            var traceRing = new ActionTraceRingBuffer(16);
            var solver = new TimberStaticEquilibriumSolver { ActionTraceSink = traceRing };

            // 1) Saglam voksel uzerinde tekil radye plak (Asama 1 yeni dokulmus temel) cokmez!
            Assert.That(VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors(voxelReader, pieces), Is.EqualTo(0));
            Assert.That(solver.EvaluateDirtyIsland(5, pieces, Span<SoilEmbedProfile>.Empty, Span<CornerBond4Interface>.Empty, Vector3.Zero, 1), Is.EqualTo(0));
            Assert.That(pieces[0].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            // 2) Altindaki vokseller kazildiginda < 10 parca ve < 2.0m yukseklik olmasina ragmen aninda DynamicActive olur!
            voxelReader.CarveAxisAlignedBoxAir(new Vector3(3f, 10f, 3f), new Vector3(9f, 13f, 9f));
            int stripped = VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors(
                voxelReader, pieces, actionTraceSink: traceRing, frameIndex: 2);
            Assert.That(stripped, Is.EqualTo(1));
            Assert.That((pieces[0].Flags & RigidStructurePiece.FlagGroundedAnchor), Is.EqualTo(0));

            int woken = solver.EvaluateDirtyIsland(5, pieces, Span<SoilEmbedProfile>.Empty, Span<CornerBond4Interface>.Empty, Vector3.Zero, 2);
            Assert.That(woken, Is.EqualTo(1));
            Assert.That(solver.LastEvaluatedSupportCount, Is.EqualTo(0));
            Assert.That(pieces[0].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void PerimeterStemWalls_110cm_DoNotHoldTwoStorySuperstructureInMidAir_WhenColumnsBroken()
        {
            const float baseY = 20.50f;
            BuildTwoStoryReinforcedConcreteHouse(baseY, out RigidStructurePiece[] pieces, out CornerBond4Interface[] bonds);
            var solver = new TimberStaticEquilibriumSolver();

            // Kat 0'daki 4 tasiyici kolondan 3'unu kir (yalnizca tek kose kolonu kalsin);
            // 4 adet 1.10m cevre temel perdesi (ConcreteStemWall, Flags & 2) HALA SAGLAM!
            // Eski kodda 4 cevre perde kendi merkezlerini supportPts'e ekleyip sahte kose zarfi olusturuyordu!
            int brokenCols = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                StructuralPieceKind sk = StructuralPieceSaveMigration.ResolvePieceStructuralKind(in pieces[i]);
                if (sk == StructuralPieceKind.ConcreteColumn && pieces[i].Position.Y < baseY + 2.0f)
                {
                    if (brokenCols < 3)
                    {
                        TimberStaticEquilibriumSolver.BreakAllBondsForPiece(bonds, pieces[i].PieceId);
                        pieces[i].State = RigidTimberState.DynamicActive;
                        pieces[i].Flags = 0;
                        brokenCols++;
                    }
                }
            }
            Assert.That(brokenCols, Is.EqualTo(3));

            int woken = solver.EvaluateDirtyIsland(77, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 50);
            Assert.That(woken, Is.GreaterThan(0), "3 kolonu kirilan 2 katli ust yapi 1.10m cevre perdeler tarafindan havada tutulamaz!");

            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Position.Y > baseY + 0.50f)
                {
                    Assert.That(
                        pieces[i].State,
                        Is.EqualTo(RigidTimberState.DynamicActive),
                        $"Ust kat parcasi #{i} (Y={pieces[i].Position.Y:F2}) havada asili kalamaz!");
                }
            }
        }

        [Test]
        public void StructuralPieceKind_0To18_SaveLoadV6Compatibility_TimberBrace5_AndLosslessBlueprintMapping()
        {
            Assert.That((byte)StructuralPieceKind.TimberBrace, Is.EqualTo(5), "TimberBrace = 5 (eski RigidTimberPieceKind.Brace = 5) birebir korunmalidir!");
            Assert.That((byte)StructuralPieceKind.ConcreteFoundationSlab, Is.EqualTo(21));
            Assert.That((byte)StructuralPieceKind.ConcreteStemWall, Is.EqualTo(22));
            Assert.That((byte)StructuralPieceKind.ConcreteColumn, Is.EqualTo(23));
            Assert.That((byte)StructuralPieceKind.ConcreteBeam, Is.EqualTo(24));
            Assert.That((byte)StructuralPieceKind.ConcreteSlabDeck, Is.EqualTo(25));

            // 1) 0..18 RigidTimberPieceKind birebir uyumluluk + Save/Load binary round-trip
            RigidTimberPieceKind[] legacyKinds = (RigidTimberPieceKind[])Enum.GetValues(typeof(RigidTimberPieceKind));
            Assert.That(legacyKinds.Length, Is.EqualTo(19));

            foreach (RigidTimberPieceKind legacy in legacyKinds)
            {
                byte rawByte = (byte)legacy;
                Assert.That(rawByte, Is.LessThanOrEqualTo(18));

                if (legacy != RigidTimberPieceKind.ConcreteElement)
                {
                    StructuralPieceKind upgraded = StructuralPieceSaveMigration.UpgradeFromSaveV6(
                        rawByte, new Vector3(0.25f, 0.25f, 0.25f), isGrounded: false);
                    Assert.That((byte)upgraded, Is.EqualTo(rawByte), $"Legacy kind {legacy} ({rawByte}) birebir korunmali!");
                    Assert.That(StructuralPieceSaveMigration.ToRigidTimberPieceKind(upgraded), Is.EqualTo(legacy));
                }

                // Binary Save/Load kayit uyumlulugu (WritePieceBinaryRecord -> TryReadPieceBinaryRecord)
                var recordIn = new BridgePieceBinaryRecord
                {
                    Piece = CreateBoxPiece(500u + rawByte, 1, legacy, new Vector3(1f, 2f, 3f), new Vector3(0.3f, 0.3f, 0.3f), grounded: true, massKg: 50f),
                    MaterialId = MaterialIdCatalog.OakWood,
                    ConcreteMix = ConcreteMixKind.StructuralC25,
                    LinkedSlurryPuddleIdx = -1,
                    WoodSpeciesId = (byte)TimberWoodSpecies.Oak,
                    RealWidthM = 0.6f,
                    RealThicknessM = 0.6f
                };

                using var ms = new MemoryStream();
                using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WritePieceBinaryRecord(bw, in recordIn, Stage1RigidTimberBridge.BinaryFormatVersion);
                }
                ms.Position = 0;
                using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
                bool readOk = Stage1RigidTimberBridge.TryReadPieceBinaryRecord(
                    br,
                    Stage1RigidTimberBridge.BinaryFormatVersion,
                    triScratch: null,
                    out BridgePieceBinaryRecord recordOut,
                    out BinarySaveReadStatus status);

                Assert.That(readOk, Is.True);
                Assert.That(status, Is.EqualTo(BinarySaveReadStatus.Success));
                Assert.That((byte)recordOut.Piece.Kind, Is.EqualTo(rawByte));
            }

            // 2) v6 ConcreteElementLegacy (15) -> v7 acik betonarme rolleri (21..25 + RebarCage=14) deterministik yukseltme
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(2.70f, 0.25f, 2.70f), isGrounded: true),
                Is.EqualTo(StructuralPieceKind.ConcreteFoundationSlab));
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(2.70f, 0.12f, 2.70f), isGrounded: false),
                Is.EqualTo(StructuralPieceKind.ConcreteSlabDeck));
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(2.70f, 0.47f, 0.175f), isGrounded: true),
                Is.EqualTo(StructuralPieceKind.ConcreteStemWall));
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(0.20f, 1.45f, 0.20f), isGrounded: true),
                Is.EqualTo(StructuralPieceKind.ConcreteColumn));
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(2.60f, 0.18f, 0.18f), isGrounded: false),
                Is.EqualTo(StructuralPieceKind.ConcreteBeam));
            Assert.That(
                StructuralPieceSaveMigration.UpgradeFromSaveV6(15, new Vector3(0.04f, 1.40f, 0.04f), isGrounded: true, materialId: MaterialIdCatalog.SteelRebarMesh),
                Is.EqualTo(StructuralPieceKind.RebarCage));

            // 3) MapRigidKindToBlueprintKind kayipli '_ => WallLog' ezmesinin kalktiginin kaniti
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(StructuralPieceKind.ConcreteColumn), Is.EqualTo(BlueprintPieceKind.Post));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(StructuralPieceKind.ConcreteFoundationSlab), Is.EqualTo(BlueprintPieceKind.FloorDeck));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(StructuralPieceKind.ConcreteSlabDeck), Is.EqualTo(BlueprintPieceKind.FloorDeck));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(StructuralPieceKind.ConcreteBeam), Is.EqualTo(BlueprintPieceKind.FloorBeam));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.SteelHBeam), Is.EqualTo(BlueprintPieceKind.Post));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.SteelDeck), Is.EqualTo(BlueprintPieceKind.FloorDeck));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.ShoringProp), Is.EqualTo(BlueprintPieceKind.Post));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.LadderRungFrame), Is.EqualTo(BlueprintPieceKind.FloorDeck));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.ArchVoussoir), Is.EqualTo(BlueprintPieceKind.RidgeOrTieBeam));
            Assert.That(Stage1RigidTimberBridge.MapRigidKindToBlueprintKind(RigidTimberPieceKind.ArchKeystone), Is.EqualTo(BlueprintPieceKind.RidgeOrTieBeam));
        }

        [Test]
        public void VoxelDirectProbe_AndCollapseTrace_ZeroGcAllocationOnHotPath()
        {
            Dictionary<(int cx, int cz), uint[]> worldChunks = BuildSolidVoxelWorld(0, 0, 0, 0, topSolidVoxelY: 10);
            var voxelReader = new ChunkMapWorldVoxelReader(worldChunks);
            var pieces = new[]
            {
                CreateBoxPiece(1, 1, RigidTimberPieceKind.ConcreteElement, new Vector3(8f, 11.25f, 8f), new Vector3(2.0f, 0.25f, 2.0f), grounded: true, massKg: 4000f)
            };
            var removed = new byte[1];
            var ring = new ActionTraceRingBuffer(32);

            // Tier-1/Tier-2 JIT warmup (>= 512 iterasyon ile .NET 10 100-cagri Tiered PGO esigi isinmada gecilir)
            for (int w = 0; w < 512; w++)
            {
                VoxelDirectGroundSupportEvaluator.ProbeSlabGroundSupport3x3(voxelReader, in pieces[0]);
                VoxelDirectGroundSupportEvaluator.IsGroundedNonPostPieceUnderminedByVoxels(voxelReader, pieces, removed, 0);
                CollapseTraceReason.RecordCollapseEvent(ring, w, 0, 0, 1, 1, 0, 1, CollapseTraceReason.ZeroSupportUnconditionalCollapse, utcTicks: 639027000000000000L);
            }

            // .NET Tiered JIT: call-counting 100 ms gecikmesinden sonra Tier-1'e terfi eder; bekleyip tekrar isit.
            System.Threading.Thread.Sleep(300);
            for (int w = 0; w < 512; w++)
            {
                VoxelDirectGroundSupportEvaluator.ProbeSlabGroundSupport3x3(voxelReader, in pieces[0]);
                VoxelDirectGroundSupportEvaluator.IsGroundedNonPostPieceUnderminedByVoxels(voxelReader, pieces, removed, 0);
                CollapseTraceReason.RecordCollapseEvent(ring, w, 0, 0, 1, 1, 0, 1, CollapseTraceReason.ZeroSupportUnconditionalCollapse, utcTicks: 639027000000000000L);
            }
            System.Threading.Thread.Sleep(300);

            _ = GC.GetAllocatedBytesForCurrentThread();
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                VoxelDirectGroundSupportEvaluator.ProbeSlabGroundSupport3x3(voxelReader, in pieces[0]);
            }
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                VoxelDirectGroundSupportEvaluator.IsGroundedNonPostPieceUnderminedByVoxels(voxelReader, pieces, removed, 0);
            }
            long b2 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 128; i++)
            {
                CollapseTraceReason.RecordCollapseEvent(ring, i, 0, 0, 1, 1, 0, 1, CollapseTraceReason.ZeroSupportUnconditionalCollapse, utcTicks: 639027000000000000L);
            }
            long b3 = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(b1 - b0, Is.EqualTo(0L), "ProbeSlabGroundSupport3x3 0 B olmali");
            Assert.That(b2 - b1, Is.EqualTo(0L), "IsGroundedNonPostPieceUnderminedByVoxels 0 B olmali");
            // Interface dispatch uzerinden tek seferlik (<= 24 B) runtime-ici sabit maliyet kabul edilir; 128 cagri = 0 B/cagri (per-call alloc YOK).
            Assert.That(b3 - b2, Is.LessThanOrEqualTo(24L), "RecordCollapseEvent cagri basina heap tahsisi yapmamali");
        }
    }
}
