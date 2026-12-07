#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Modding;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class Wave3And4PhysicsAndModStandardTests
    {
        private static ModRegistry CreateCompiledVanillaRegistry()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();
            ModRegistry.SetShared(registry);
            return registry;
        }

        [Test]
        public void BeamCut_BreaksLoadBearingBonds_AndCollapsesOverheadFloorPlanks()
        {
            const int islandId = 1;
            Quaternion qAxisZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
            Quaternion qPlankAlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);

            // 4 gomulu direk + 2 paralel kat kirisi (x = -0.80m ve x = +0.80m, aralik 1.60m <= 1.85m)
            // + 3 adet 0.24 x 0.045 x 2.20 m doseme kalasi + 1 yan duvar kutugu
            var pieces = new RigidStructurePiece[10];
            var soils = new SoilEmbedProfile[4];
            var bonds = new List<CornerBond4Interface>(24);
            uint nextBondId = 1;

            Vector3[] postPositions =
            {
                new Vector3(-0.80f, 1.30f, -1.80f),
                new Vector3(-0.80f, 1.30f,  1.80f),
                new Vector3( 0.80f, 1.30f, -1.80f),
                new Vector3( 0.80f, 1.30f,  1.80f)
            };

            for (int p = 0; p < 4; p++)
            {
                uint pid = (uint)(100 + p);
                pieces[p] = RigidStructurePiece.Create(
                    pid,
                    RigidTimberPieceKind.Post,
                    TimberWoodSpecies.Oak,
                    4.10f,
                    0.48f,
                    postPositions[p],
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.SideMortisePegged);
                pieces[p].IslandId = islandId;
                soils[p] = new SoilEmbedProfile
                {
                    PieceId = pid,
                    EmbedDepthM = 1.50f,
                    DirDepthPosX = 1.50f,
                    DirDepthNegX = 1.50f,
                    DirDepthPosZ = 1.50f,
                    DirDepthNegZ = 1.50f,
                    DirSoilMatPosX = MaterialIdCatalog.Cobblestone,
                    DirSoilMatNegX = MaterialIdCatalog.Cobblestone,
                    DirSoilMatPosZ = MaterialIdCatalog.Cobblestone,
                    DirSoilMatNegZ = MaterialIdCatalog.Cobblestone,
                    CompactionFactor = 0.94f,
                    HasStoneCollar = 1,
                    LastDecision = SoilEmbedDecision.ElasticBalanced,
                    ResistMomentPosX = 85000f,
                    ResistMomentNegX = 85000f,
                    ResistMomentPosZ = 85000f,
                    ResistMomentNegZ = 85000f
                };
            }

            // Sol Kiris (idx 4) ve Sag Kiris (idx 5 — kesilecek tasiyici kiris!)
            pieces[4] = RigidStructurePiece.Create(
                200u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.00f, 0.34f,
                new Vector3(-0.80f, 2.60f, 0f), qAxisZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SideMortisePegged);
            pieces[4].IslandId = islandId;

            pieces[5] = RigidStructurePiece.Create(
                201u, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.00f, 0.34f,
                new Vector3(0.80f, 2.60f, 0f), qAxisZ, RigidTimberState.StaticAnchored, TimberJoineryKind.SideMortisePegged);
            pieces[5].IslandId = islandId;

            // Yan duvar kutugu (idx 6 — yanal dikis ile kalasa bagli olsa bile kalasi havada tutmamali!)
            pieces[6] = RigidStructurePiece.Create(
                202u, RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 3.60f, 0.38f,
                new Vector3(-0.80f, 2.82f, -0.52f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f),
                RigidTimberState.StaticAnchored, TimberJoineryKind.GroovedChannel);
            pieces[6].IslandId = islandId;

            void AddBond(int idxA, int idxB, Vector3 contactW, TimberJoineryKind joinery, StructuralBondLoadRole role)
            {
                CornerBond4Interface cb = ReducedAemBondEvaluator.CreateInterface(
                    nextBondId++, in pieces[idxA], in pieces[idxB], contactW, Vector3.UnitY, 0.10f, 0.10f, joinery);
                cb.LoadRole = role;
                bonds.Add(cb);
            }

            AddBond(0, 4, new Vector3(-0.80f, 2.60f, -1.80f), TimberJoineryKind.SideMortisePegged, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
            AddBond(1, 4, new Vector3(-0.80f, 2.60f,  1.80f), TimberJoineryKind.SideMortisePegged, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
            AddBond(2, 5, new Vector3( 0.80f, 2.60f, -1.80f), TimberJoineryKind.SideMortisePegged, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
            AddBond(3, 5, new Vector3( 0.80f, 2.60f,  1.80f), TimberJoineryKind.SideMortisePegged, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
            AddBond(0, 6, new Vector3(-0.80f, 2.82f, -0.52f), TimberJoineryKind.GroovedChannel, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

            // 3 adet 0.24 x 0.045 x 2.20 m doseme kalasi (idx 7, 8, 9), 0 adet Flags |= 2!
            for (int k = 0; k < 3; k++)
            {
                int pIdx = 7 + k;
                float pz = -0.242f + k * 0.242f;
                pieces[pIdx] = RigidStructurePiece.Create(
                    (uint)(300 + k),
                    RigidTimberPieceKind.Plank,
                    TimberWoodSpecies.Pine,
                    2.20f,
                    0.20f,
                    new Vector3(0f, 2.7925f, pz),
                    qPlankAlongX,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.IronNailed);
                pieces[pIdx].IslandId = islandId;
                pieces[pIdx].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
                pieces[pIdx].Flags = 0;

                // Her kalas sol ve sag kirise LoadBearingVerticalOrSeat olarak civilidir
                AddBond(4, pIdx, new Vector3(-0.80f, 2.77f, pz), TimberJoineryKind.IronNailed, StructuralBondLoadRole.LoadBearingVerticalOrSeat);
                AddBond(5, pIdx, new Vector3( 0.80f, 2.77f, pz), TimberJoineryKind.IronNailed, StructuralBondLoadRole.LoadBearingVerticalOrSeat);

                // Komsular arasi yanal kalas-kalas dikis civisi (LateralStitchOnly)
                if (k > 0)
                {
                    AddBond(pIdx - 1, pIdx, new Vector3(0f, 2.7925f, pz - 0.121f), TimberJoineryKind.IronNailed, StructuralBondLoadRole.LateralStitchOnly);
                }
            }
            // Yan duvar kutugune yanal dikis (LateralStitchOnly)
            AddBond(6, 7, new Vector3(-0.80f, 2.7925f, -0.36f), TimberJoineryKind.IronNailed, StructuralBondLoadRole.LateralStitchOnly);

            var solver = new TimberStaticEquilibriumSolver();
            CornerBond4Interface[] bondArr = bonds.ToArray();

            // 1) Saglam durumda 0 parca uyanmali (tum kalaslar StaticAnchored)
            int intactWoken = solver.EvaluateDirtyIsland(islandId, pieces, soils, bondArr, Vector3.Zero, currentTick: 1L);
            Assert.That(intactWoken, Is.EqualTo(0), "Intact 2-beam floor with 0.24x0.045x2.20m planks must remain StaticAnchored.");
            for (int k = 7; k <= 9; k++)
            {
                Assert.That(pieces[k].State, Is.EqualTo(RigidTimberState.StaticAnchored));
            }

            // 2) Sag tasiyici kiris (idx 5, PieceId 201) kesilir -> tum baglari koparilir ve kiris duser
            TimberStaticEquilibriumSolver.BreakAllBondsForPiece(bondArr, pieces[5].PieceId);
            pieces[5].State = RigidTimberState.DynamicActive;
            pieces[5].InvMass = 1.0f / pieces[5].MassKg;

            int wokenAfterBeamCut = solver.EvaluateDirtyIsland(islandId, pieces, soils, bondArr, Vector3.Zero, currentTick: 2L);
            Assert.That(wokenAfterBeamCut, Is.GreaterThanOrEqualTo(3),
                "Cutting one load-bearing joist must wake all 3 overhead 0.24x0.045x2.20m floor planks despite lateral stitches.");

            for (int k = 7; k <= 9; k++)
            {
                Assert.That(pieces[k].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"Floor plank #{k} must collapse to DynamicActive when its supporting joist is cut!");
                Assert.That(pieces[k].InvMass, Is.GreaterThan(0f));
            }
        }

        [Test]
        public void PlankFloor_DoesNotUseFlagsBit2AsGroundAnchor()
        {
            const int islandId = 7;
            var pieces = new RigidStructurePiece[3];

            // Gomulu saglam bir direk (yalnizca yanal LateralStitchOnly ile kalasa bagli!)
            pieces[0] = RigidStructurePiece.Create(
                10u, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 3.5f, 0.45f,
                new Vector3(-1.2f, 1.0f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            pieces[0].IslandId = islandId;
            pieces[0].Flags = 2;

            // Flags |= 2 hilesi verilmis ama altinda tasiyici olmayan Plank ve RoofSheathing!
            pieces[1] = RigidStructurePiece.Create(
                11u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                new Vector3(0f, 2.5f, 0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            pieces[1].IslandId = islandId;
            pieces[1].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
            pieces[1].Flags = 2; // Yasakli bayrak!

            pieces[2] = RigidStructurePiece.Create(
                12u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                new Vector3(0.3f, 4.2f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.55f), RigidTimberState.StaticAnchored);
            pieces[2].IslandId = islandId;
            pieces[2].HalfExtents = new Vector3(0.12f, 0.0225f, 1.10f);
            pieces[2].Flags = 2; // Yasakli bayrak!

            CornerBond4Interface lateralOnly = ReducedAemBondEvaluator.CreateInterface(
                1u, in pieces[0], in pieces[1], new Vector3(-1.1f, 2.5f, 0f), Vector3.UnitX, 0.08f, 0.08f, TimberJoineryKind.IronNailed);
            lateralOnly.LoadRole = StructuralBondLoadRole.LateralStitchOnly;
            var bonds = new[] { lateralOnly };

            var solver = new TimberStaticEquilibriumSolver();
            int woken = solver.EvaluateDirtyIsland(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, currentTick: 10L);

            Assert.That(woken, Is.EqualTo(2));
            Assert.That(pieces[1].State, Is.EqualTo(RigidTimberState.DynamicActive),
                "Plank with Flags |= 2 and no vertical support MUST NOT gain ground-anchor BFS status.");
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive),
                "RoofSheathing with Flags |= 2 and no vertical support MUST NOT gain ground-anchor BFS status.");
        }

        [Test]
        public void WorldItem_StopsOnBuildingUpperFloorAndTerrain_NeverPassesThrough()
        {
            // 1) Arazi chunk'i: y <= 32 kati tas (ust yuzey ~32.5m..33.0m)
            uint[] chunk = new uint[16 * 16 * 256];
            uint stoneVox = VoxelBitUtility.PackStandard(MaterialIdCatalog.Stone, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
            for (int y = 1; y <= 32; y++)
            {
                for (int z = 0; z < 16; z++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        chunk[(y << 8) | (z << 4) | x] = stoneVox;
                    }
                }
            }
            var worldChunks = new Dictionary<(int cx, int cz), uint[]> { [(0, 0)] = chunk };

            // 2) 1. kat doseme kalasi (ust yuzey = 33.73m), 2. kat doseme kalasi (ust yuzey = 36.41m) ve dikey duvar kutugu
            var pieces = new RigidStructurePiece[3];
            var removed = new byte[3];

            pieces[0] = RigidStructurePiece.Create(
                501u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                new Vector3(8.0f, 33.7075f, 8.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            pieces[0].HalfExtents = new Vector3(1.10f, 0.0225f, 1.10f); // top = 33.73m

            pieces[1] = RigidStructurePiece.Create(
                502u, RigidTimberPieceKind.Plank, TimberWoodSpecies.Pine, 2.20f, 0.20f,
                new Vector3(8.0f, 36.3875f, 8.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            pieces[1].HalfExtents = new Vector3(1.10f, 0.0225f, 1.10f); // top = 36.41m

            pieces[2] = RigidStructurePiece.Create(
                503u, RigidTimberPieceKind.Log, TimberWoodSpecies.Oak, 2.60f, 0.44f,
                new Vector3(9.35f, 37.50f, 8.0f), Quaternion.Identity, RigidTimberState.StaticAnchored);
            pieces[2].HalfExtents = new Vector3(0.22f, 1.30f, 1.10f);

            // 2. katta masa OBB'si (ust yuzey = 37.19m)
            var fixtureObbs = new[]
            {
                OrientedBox3D.FromPositionRotationHalfExtents(
                    new Vector3(8.0f, 36.80f, 8.0f), Quaternion.Identity, new Vector3(0.45f, 0.39f, 0.45f))
            };
            var fixtureMats = new[] { MaterialIdCatalog.WoodPlank };

            var resolver = new UniversalWorldSurfaceResolver();
            resolver.BindWorldSources(pieces, pieces.Length, removed, fixtureObbs, 1, fixtureMats, worldChunks);

            // A) Bina disindaki acik arazi -> voksel arazi yuzeyinde durur (SupportPieceIdx == -1)
            Assert.That(resolver.TrySampleHighestSupportBelow(
                new Vector3(2.5f, 35.0f, 2.5f), searchCeilingY: 35.5f, itemRadiusM: 0.08f, out WorldSurfaceHit terrainHit), Is.True);
            Assert.That(terrainHit.SupportPieceIdx, Is.EqualTo(-1));
            Assert.That(terrainHit.SurfaceY, Is.InRange(32.0f, 33.2f));

            // B) 1. kat icinde (masa ve 2. katin ALTINDA, searchCeilingY = 35.0f) -> 1. kat kalasinda durur, topraga GECMEZ!
            Assert.That(resolver.TrySampleHighestSupportBelow(
                new Vector3(8.0f, 34.4f, 8.0f), searchCeilingY: 35.0f, itemRadiusM: 0.08f, out WorldSurfaceHit floor1Hit), Is.True);
            Assert.That(floor1Hit.SupportPieceIdx, Is.EqualTo(0));
            Assert.That(floor1Hit.SurfaceY, Is.EqualTo(33.73f).Within(0.02f));

            // C) 2. katta masa disinda -> 2. kat kalasinda durur (36.41m)
            Assert.That(resolver.TrySampleHighestSupportBelow(
                new Vector3(8.75f, 37.2f, 8.0f), searchCeilingY: 37.5f, itemRadiusM: 0.08f, out WorldSurfaceHit floor2Hit), Is.True);
            Assert.That(floor2Hit.SupportPieceIdx, Is.EqualTo(1));
            Assert.That(floor2Hit.SurfaceY, Is.EqualTo(36.41f).Within(0.02f));

            // D) 2. katta masa ustunde -> masa OBB yuzeyinde durur (SupportPieceIdx == -2, ~37.19m)
            Assert.That(resolver.TrySampleHighestSupportBelow(
                new Vector3(8.0f, 37.8f, 8.0f), searchCeilingY: 38.0f, itemRadiusM: 0.08f, out WorldSurfaceHit tableHit), Is.True);
            Assert.That(tableHit.SupportPieceIdx, Is.EqualTo(-2));
            Assert.That(tableHit.SurfaceY, Is.EqualTo(37.19f).Within(0.02f));

            // E) [Q] ile duvara firlatilan esya duvardan gecmez, 0.22 sekme ile geri doner!
            Vector3 prevPos = new Vector3(8.80f, 36.70f, 8.0f);
            Vector3 nextPos = new Vector3(9.45f, 36.70f, 8.0f);
            Vector3 throwVel = new Vector3(2.35f, 0f, 0f);
            bool wallHit = resolver.TryResolveHorizontalItemCollision(prevPos, ref nextPos, ref throwVel, itemRadiusM: 0.08f);
            Assert.That(wallHit, Is.True, "Thrown WorldItem must collide with structural wall OBB instead of tunneling.");
            Assert.That(nextPos.X, Is.LessThan(9.16f));
            Assert.That(throwVel.X, Is.LessThan(0f), "Horizontal velocity must bounce back off the wall.");

            // F) ModProductPhysicsSimulator ile 2. kat kalasina oturan esya, altindaki 2. kat kalasi yikilinca 1. kata duser!
            var simBody = new ModProductPhysicsBody
            {
                Position = new Vector3(8.75f, 37.00f, 8.0f),
                Rotation = Quaternion.Identity,
                LinearVelocity = new Vector3(0f, -1.5f, 0f),
                BoundsMeters = new Vector3(0.16f, 0.16f, 0.16f),
                BaseMassKg = 2.5f,
                EffectiveMassKg = 2.5f,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.45f,
                DynamicFrictionMu = 0.35f,
                Restitution = 0.10f
            };
            for (int step = 0; step < 60; step++)
            {
                ModProductPhysicsSimulator.StepBodyWithSurfaceQuery(ref simBody, 1f / 60f, resolver);
            }
            Assert.That(ModProductPhysicsSimulator.IsBodySupported(in simBody, resolver, 0.05f, out _), Is.True);
            Assert.That(simBody.Position.Y, Is.EqualTo(36.41f + 0.08f).Within(0.03f));

            // Altindaki 2. kat kalasi (pieces[1]) coker -> destek kaybolur -> esya uyanip 1. kata (33.73m) duser!
            pieces[1].State = RigidTimberState.DynamicActive;
            Assert.That(ModProductPhysicsSimulator.IsBodySupported(in simBody, resolver, 0.05f, out _), Is.False);
            for (int step = 0; step < 90; step++)
            {
                ModProductPhysicsSimulator.StepBodyWithSurfaceQuery(ref simBody, 1f / 60f, resolver);
            }
            Assert.That(simBody.Position.Y, Is.EqualTo(33.73f + 0.08f).Within(0.04f),
                "When upper-floor plank collapses, item must wake and drop onto the 1st-floor deck, not hover or tunnel through terrain.");
        }

        [Test]
        public void OptionalPlankPreview_RequiresUserConfirm_AndPreservesManualPlacement()
        {
            ModRegistry registry = CreateCompiledVanillaRegistry();
            var session = new OptionalPlankGridPreviewSession();
            Span<OptionalPlankGhostSlot> emittedBuffer = stackalloc OptionalPlankGhostSlot[32];

            // Varsayilan olarak kapali -> manuel serbest tekil kalas yerlestirme her zaman varsayilandir
            Assert.That(session.IsActive, Is.False);
            Assert.That(session.PlankCount, Is.EqualTo(0));

            // 1) Onizleme acilir: 1.60m sira genisligi x 2.20m kiris acikligi -> 6 adet hayalet kalas, dunyaya 0 parca yazilir!
            session.BeginSession(OptionalPlankPreviewKind.FloorPlank);
            int ghostCount = session.UpdateSpan(
                spanStartWorld: new Vector3(0f, 2.865f, 0f),
                rowAdvanceAxisWorld: Vector3.UnitZ,
                plankLengthAxisWorld: Vector3.UnitX,
                surfaceNormalWorld: Vector3.UnitY,
                rowSpanWidthM: 1.60f,
                plankSpanLengthM: 2.20f,
                registry: registry);

            Assert.That(session.IsActive, Is.True);
            Assert.That(ghostCount, Is.EqualTo(6));
            Assert.That(session.RequiredPlankCount, Is.EqualTo(6));
            Assert.That(session.RequiredFastenerCount, Is.EqualTo(24));

            ReadOnlySpan<OptionalPlankGhostSlot> ghosts = session.GhostSlots;
            for (int i = 0; i < ghosts.Length; i++)
            {
                Assert.That(ghosts[i].SizeMeters.X, Is.EqualTo(0.24f).Within(1e-4f));
                Assert.That(ghosts[i].SizeMeters.Y, Is.EqualTo(0.045f).Within(1e-4f));
                Assert.That(ghosts[i].SizeMeters.Z, Is.EqualTo(2.20f).Within(1e-4f));
                Assert.That(ghosts[i].SlotRoleHash32, Is.EqualTo(ModPlanSlotRoles.FloorPlank));
            }

            // 2) Yetersiz kalas veya civi varken onay reddedilir (0 parca uretilir, oturum aktif kalir)
            bool failNoNails = session.TryConfirmAndEmit(
                availablePlanks: 10,
                availableFasteners: 3,
                confirmedOut: emittedBuffer,
                out int failEmitted,
                out int failConsumedPlanks,
                out int failConsumedFasteners,
                out _);
            Assert.That(failNoNails, Is.False);
            Assert.That(failEmitted, Is.EqualTo(0));
            Assert.That(failConsumedPlanks, Is.EqualTo(0));
            Assert.That(failConsumedFasteners, Is.EqualTo(0));
            Assert.That(session.IsActive, Is.True);

            // 3) [ESC] Iptal -> 0 parca yazilir ve oyuncu serbest manuel yerlestirmeye doner
            session.Cancel();
            Assert.That(session.IsActive, Is.False);
            Assert.That(session.PlankCount, Is.EqualTo(0));

            // 4) Yeniden acip acik kullanici onayi ([Enter]) verildiginde tam 6x 0.24x0.045x2.20m kalas ve 24x civi tuketilip uretilir
            session.BeginSession(OptionalPlankPreviewKind.FloorPlank);
            session.UpdateSpan(new Vector3(0f, 2.865f, 0f), Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, 1.60f, 2.20f, registry);
            bool ok = session.TryConfirmAndEmit(
                availablePlanks: 12,
                availableFasteners: 30,
                confirmedOut: emittedBuffer,
                out int emittedCount,
                out int consumedPlanks,
                out int consumedFasteners,
                out _);
            Assert.That(ok, Is.True);
            Assert.That(emittedCount, Is.EqualTo(6));
            Assert.That(consumedPlanks, Is.EqualTo(6));
            Assert.That(consumedFasteners, Is.EqualTo(24));
            Assert.That(session.IsActive, Is.False);
        }

        [Test]
        public void VanillaCoreCards_DrivesInventoryAndBloomeryTopology()
        {
            ModRegistry registry = CreateCompiledVanillaRegistry();

            // 1) Tum 66 vanilya arketipi (0..65) ModRegistry PhysicalProductCard kartlarindan okunur
            for (byte archId = 0; archId < 66; archId++)
            {
                Assert.That(registry.TryGetProductByVanillaArchetype(archId, out CompiledProductRecord rec), Is.True,
                    $"Vanilla archetype #{archId} must be registered in ModRegistry.");
                Assert.That(rec.MaxStackSize, Is.GreaterThanOrEqualTo(1));
                Assert.That(rec.MassKg, Is.GreaterThan(0f));
            }

            // Kanonik 0.24 x 0.045 x 2.20 m kalas & cati kaplamasi + 0.18m / 15° siki plan eslesme kurallari
            Assert.That(registry.TryGetByContentId(ModContentId.Create("stratocraft", "wood_plank"), out CompiledProductRecord plankCard), Is.True);
            Assert.That(plankCard.BoundsMeters.X, Is.EqualTo(0.24f).Within(1e-4f));
            Assert.That(plankCard.BoundsMeters.Y, Is.EqualTo(0.045f).Within(1e-4f));
            Assert.That(plankCard.BoundsMeters.Z, Is.EqualTo(2.20f).Within(1e-4f));

            Assert.That(registry.TryGetBlueprintRule(ModPlanSlotRoles.FloorPlank, out BlueprintFulfillmentRule floorRule), Is.True);
            Assert.That(floorRule.PositionToleranceM, Is.EqualTo(0.18f).Within(1e-4f));
            Assert.That(floorRule.AngleToleranceDeg, Is.EqualTo(15f).Within(1e-4f));

            // Bicki kalas bicme ciktisi & 19 mobilya sabitleyici/alet gereksinimleri ModRegistry uzerinden gelir
            TimberPlankAndCabinSystems.EvaluatePlankMillingStep(
                PlankMillingTier.FrameHandSaw,
                currentStep: 1,
                windmillOmegaRadSec: 0f,
                out _,
                out int producedPlanks,
                out _,
                out _,
                out bool millCompleted,
                registry: registry);
            Assert.That(millCompleted, Is.True);
            Assert.That(producedPlanks, Is.GreaterThanOrEqualTo(4));

            Assert.That(TimberCabinInteriorSystem.TryGetFixtureProductRecord(
                TimberInteriorCraftKind.HingedWoodDoor, out CompiledProductRecord doorCard, registry), Is.True);
            Assert.That(doorCard.MassKg, Is.GreaterThan(5f));

            // 2) Bloomery firini TopologicalMultiblockSolver ile gercek 3B kapali ic hacim, port, sizinti ve kapasite dogrular
            var smallGrid = new DenseTopologicalCellGrid(9, 9, 9);
            smallGrid.BuildHollowFurnaceBox(2, 1, 2, 4, 4, 4);
            TopologicalValidationResult smallValid = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(smallGrid, 3, 2, 3);
            Assert.That(smallValid.IsValid, Is.True, smallValid.Feedback);

            var largeGrid = new DenseTopologicalCellGrid(11, 11, 11);
            largeGrid.BuildHollowFurnaceBox(2, 1, 2, 6, 6, 6);
            TopologicalValidationResult largeValid = MindStructureClusterValidator.ValidateBloomeryTopologyGrid(largeGrid, 4, 2, 4);
            Assert.That(largeValid.IsValid, Is.True, largeValid.Feedback);
            Assert.That(largeValid.CapacityMultiplier, Is.GreaterThan(smallValid.CapacityMultiplier));

            // Kati tas yigini reddedilir
            Span<int> matched = stackalloc int[32];
            var solidPile = new LoosePartPoint[14];
            for (int i = 0; i < 14; i++)
            {
                solidPile[i] = new LoosePartPoint
                {
                    InstanceId = i + 1,
                    Kind = i < 8 ? LooseBuildPartKind.RoughStoneChunk : LooseBuildPartKind.ClayLump,
                    Position = new Vector3((i % 3) * 0.04f, 0.03f, (i / 3) * 0.04f)
                };
            }
            MindValidationResult solidRes = MindStructureClusterValidator.ValidateCluster(
                MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, solidPile, matched);
            Assert.That(solidRes.IsValid, Is.False, "Solid stone/clay pile without enclosed 3D cavity must be rejected.");
        }
    }
}
