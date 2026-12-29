#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Devir #138: Kullanici geri bildirimi 4 kritik hata + regresyon test paketi (T1..T5).
    /// </summary>
    [TestFixture]
    public sealed class UserFeedback4BugsRegressionTests
    {
        private static Vector3 ComputeWorldAabbHalfExtents(Quaternion rot, Vector3 localHe)
        {
            Vector3 ax = Vector3.Transform(Vector3.UnitX, rot);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, rot);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, rot);
            return new Vector3(
                MathF.Abs(ax.X) * localHe.X + MathF.Abs(ay.X) * localHe.Y + MathF.Abs(az.X) * localHe.Z,
                MathF.Abs(ax.Y) * localHe.X + MathF.Abs(ay.Y) * localHe.Y + MathF.Abs(az.Y) * localHe.Z,
                MathF.Abs(ax.Z) * localHe.X + MathF.Abs(ay.Z) * localHe.Y + MathF.Abs(az.Z) * localHe.Z);
        }

        [Test]
        public void T1_ConcreteFoundation_HasDeep160cmEmbedment_AndSegmentedRaft()
        {
            Assert.That(ReinforcedConcretePlanEmitter.FoundationPitDepthM, Is.GreaterThanOrEqualTo(1.50f),
                "Betonarme temel cukur derinligi en az 1.50m (1.60m hedef) olmali.");
            Assert.That(ReinforcedConcretePlanEmitter.FoundationSlabThicknessM, Is.GreaterThanOrEqualTo(0.45f),
                "Betonarme radye temel kalinligi en az 0.45m (0.50m hedef) olmali.");

            const float baseGroundY = 10.0f;
            var graph = new HousePlanGraph();
            ReinforcedConcretePlanEmitter.ConfigureCanonicalTwoStoryHousePlan(graph, Vector2.Zero, baseGroundY);

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            var elements = new List<PlanElementEmit>(2048);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            emitter.Emit(graph, elements, zones, openings);

            int raftCount = 0;
            float lowestFoundationBottomY = float.MaxValue;
            foreach (PlanElementEmit el in elements)
            {
                if (el.Kind == PlanElementKind.ConcreteFoundationSlab)
                {
                    raftCount++;
                    Vector3 worldHe = ComputeWorldAabbHalfExtents(el.Rotation, el.HalfExtents);
                    float spanX = worldHe.X * 2.0f;
                    float spanZ = worldHe.Z * 2.0f;
                    Assert.That(spanX, Is.LessThanOrEqualTo(3.10f),
                        $"Radye temel parcasi X boyutu cok genis ({spanX:F2}m > 3.10m).");
                    Assert.That(spanZ, Is.LessThanOrEqualTo(3.10f),
                        $"Radye temel parcasi Z boyutu cok genis ({spanZ:F2}m > 3.10m).");
                    float botY = el.Position.Y - worldHe.Y;
                    if (botY < lowestFoundationBottomY) lowestFoundationBottomY = botY;
                }
                else if (el.Kind == PlanElementKind.ConcreteColumn && el.StoryIndex == 0 && el.IsGrounded)
                {
                    Vector3 worldHe = ComputeWorldAabbHalfExtents(el.Rotation, el.HalfExtents);
                    float botY = el.Position.Y - worldHe.Y;
                    if (botY < lowestFoundationBottomY) lowestFoundationBottomY = botY;
                }
            }

            Assert.That(raftCount, Is.GreaterThanOrEqualTo(2),
                "Radye temel tek dev plaka olmamali; en az 2 parcali segmente bolunmeli.");
            Assert.That(lowestFoundationBottomY, Is.LessThanOrEqualTo(baseGroundY - 1.50f),
                $"Temel alt kotu {lowestFoundationBottomY:F2}m >= {baseGroundY - 1.50f:F2}m (yeterince derin degil).");
        }

        [Test]
        public void T2_ConcreteWallBricks_AreDiscreteRunningBondBlocks_NotLongStrips()
        {
            var graph = new HousePlanGraph();
            ReinforcedConcretePlanEmitter.ConfigureCanonicalTwoStoryHousePlan(graph, Vector2.Zero, baseGroundY: 10.0f);

            var emitter = new ReinforcedConcretePlanEmitter { IsSteelFrameVariant = false };
            var elements = new List<PlanElementEmit>(2048);
            var zones = new List<PlanCoverageZoneSpec>(32);
            var openings = new List<PlanOpeningEmit>(32);
            emitter.Emit(graph, elements, zones, openings);

            int brickCount = 0;
            float maxLength = 0f;
            float maxHeight = 0f;
            foreach (PlanElementEmit el in elements)
            {
                if (el.Kind != PlanElementKind.MasonryWallBlock) continue;
                brickCount++;
                Vector3 worldHe = ComputeWorldAabbHalfExtents(el.Rotation, el.HalfExtents);
                float lengthM = MathF.Max(worldHe.X, worldHe.Z) * 2.0f;
                float heightM = worldHe.Y * 2.0f;
                if (lengthM > maxLength) maxLength = lengthM;
                if (heightM > maxHeight) maxHeight = heightM;
                Assert.That(lengthM, Is.LessThanOrEqualTo(0.55f),
                    $"Tugla blok uzunlugu cok uzun serit ({lengthM:F3}m > 0.55m).");
                Assert.That(heightM, Is.LessThanOrEqualTo(0.28f),
                    $"Tugla blok yuksekligi cok yuksek ({heightM:F3}m > 0.28m).");
            }

            Assert.That(brickCount, Is.GreaterThan(0), "Kanonik betonarme evde MasonryWallBlock tuglalari uretilmeli.");
            TestContext.Out.WriteLine($"T2 bricks: count={brickCount}, maxLen={maxLength:F3}m, maxH={maxHeight:F3}m, totalEmits={elements.Count}");
        }

        [Test]
        public void T3_HalfUnderminedConcreteBuilding_OverturnsBeforeLastColumn()
        {
            const int islandId = 13803;
            var solver = new TimberStaticEquilibriumSolver();

            // 6 kolonlu (3x2) betonarme bina: x = -3.6, 0.0, +3.6; z = -2.7, +2.7
            Vector2[] colPos =
            {
                new Vector2(-3.6f, -2.7f), // 0: sol arka
                new Vector2(-3.6f,  2.7f), // 1: sol on
                new Vector2( 0.0f, -2.7f), // 2: orta arka
                new Vector2( 0.0f,  2.7f), // 3: orta on
                new Vector2( 3.6f, -2.7f), // 4: sag arka
                new Vector2( 3.6f,  2.7f), // 5: sag on
            };

            // 0..5: zemin kolonlari (Flags=2), 6: sol temel plak (Flags=2), 7: sag temel plak (Flags=2),
            // 8: kat tabliyesi (Flags=0), 9..14: ust kolonlar (Flags=0), 15: cati tabliyesi (Flags=0) => toplam 16 parca
            var pieces = new RigidStructurePiece[16];
            for (int c = 0; c < 6; c++)
            {
                var col = RigidStructurePiece.Create(
                    (uint)(800 + c),
                    RigidTimberPieceKind.ConcreteElement,
                    TimberWoodSpecies.Oak,
                    3.2f,
                    0.40f,
                    new Vector3(colPos[c].X, 1.60f, colPos[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.ConcreteMonolithicPour);
                col.HalfExtents = new Vector3(0.20f, 1.60f, 0.20f);
                col.MassKg = 750f;
                col.Flags |= 2;
                col.IslandId = islandId;
                pieces[c] = col;
            }

            // Sol temel plak (0,1,2 altini kapsayan bolge) ve sag temel plak (4,5 ve sag yariyi kapsayan bolge)
            var leftFdn = RigidStructurePiece.Create(
                806u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak,
                3.6f, 0.50f, new Vector3(-2.0f, -0.25f, 0.0f), Quaternion.Identity,
                RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            leftFdn.HalfExtents = new Vector3(1.80f, 0.25f, 2.70f);
            leftFdn.MassKg = 1400f;
            leftFdn.Flags |= 2;
            leftFdn.IslandId = islandId;
            pieces[6] = leftFdn;

            var rightFdn = RigidStructurePiece.Create(
                807u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak,
                3.0f, 0.50f, new Vector3(2.3f, -0.25f, 0.0f), Quaternion.Identity,
                RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            rightFdn.HalfExtents = new Vector3(1.50f, 0.25f, 2.70f);
            rightFdn.MassKg = 1400f;
            rightFdn.Flags |= 2;
            rightFdn.IslandId = islandId;
            pieces[7] = rightFdn;

            var floorSlab = RigidStructurePiece.Create(
                808u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak,
                7.6f, 0.24f, new Vector3(0f, 3.32f, 0f), Quaternion.Identity,
                RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            floorSlab.HalfExtents = new Vector3(3.80f, 0.12f, 2.90f);
            floorSlab.MassKg = 4200f;
            floorSlab.IslandId = islandId;
            pieces[8] = floorSlab;

            for (int c = 0; c < 6; c++)
            {
                var uCol = RigidStructurePiece.Create(
                    (uint)(809 + c),
                    RigidTimberPieceKind.ConcreteElement,
                    TimberWoodSpecies.Oak,
                    2.8f,
                    0.36f,
                    new Vector3(colPos[c].X, 4.84f, colPos[c].Y),
                    Quaternion.Identity,
                    RigidTimberState.StaticAnchored,
                    TimberJoineryKind.ConcreteMonolithicPour);
                uCol.HalfExtents = new Vector3(0.18f, 1.40f, 0.18f);
                uCol.MassKg = 620f;
                uCol.IslandId = islandId;
                pieces[9 + c] = uCol;
            }

            var roofSlab = RigidStructurePiece.Create(
                815u, RigidTimberPieceKind.ConcreteElement, TimberWoodSpecies.Oak,
                7.6f, 0.24f, new Vector3(0f, 6.36f, 0f), Quaternion.Identity,
                RigidTimberState.StaticAnchored, TimberJoineryKind.ConcreteMonolithicPour);
            roofSlab.HalfExtents = new Vector3(3.80f, 0.12f, 2.90f);
            roofSlab.MassKg = 3600f;
            roofSlab.IslandId = islandId;
            pieces[15] = roofSlab;

            // Baglantilar (tumu LoadBearingVerticalOrSeat)
            var bonds = new CornerBond4Interface[20];
            int bi = 0;
            for (int c = 0; c < 6; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface(
                    (uint)(1000 + bi), in pieces[c], in pieces[8],
                    new Vector3(colPos[c].X, 3.20f, colPos[c].Y), Vector3.UnitY, 0.20f, 0.20f,
                    TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            for (int c = 0; c < 6; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface(
                    (uint)(1000 + bi), in pieces[8], in pieces[9 + c],
                    new Vector3(colPos[c].X, 3.44f, colPos[c].Y), Vector3.UnitY, 0.18f, 0.18f,
                    TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            for (int c = 0; c < 6; c++)
            {
                bonds[bi] = ReducedAemBondEvaluator.CreateInterface(
                    (uint)(1000 + bi), in pieces[9 + c], in pieces[15],
                    new Vector3(colPos[c].X, 6.24f, colPos[c].Y), Vector3.UnitY, 0.18f, 0.18f,
                    TimberJoineryKind.ConcreteMonolithicPour);
                bi++;
            }
            bonds[bi] = ReducedAemBondEvaluator.CreateInterface(
                (uint)(1000 + bi), in pieces[6], in pieces[0],
                new Vector3(-3.6f, 0f, -2.7f), Vector3.UnitY, 0.20f, 0.20f,
                TimberJoineryKind.ConcreteMonolithicPour);
            bi++;
            bonds[bi] = ReducedAemBondEvaluator.CreateInterface(
                (uint)(1000 + bi), in pieces[7], in pieces[4],
                new Vector3(3.6f, 0f, -2.7f), Vector3.UnitY, 0.20f, 0.20f,
                TimberJoineryKind.ConcreteMonolithicPour);

            // 1) Saglam 6 kolonlu bina ayakta kalmali (ve isinma sonrasi 0 B GC)
            int wokenIntact = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 1L, 0f);
            Assert.That(wokenIntact, Is.EqualTo(0), "Saglam 6 kolonlu betonarme bina ASLA kendi kendine yikilmamali.");

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            int wokenSteady = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 2L, 0f);
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(wokenSteady, Is.EqualTo(0));
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0), "Steady-state Convex Hull denge cozucusu 0 B GC olmali.");

            // 2) Sol 3 kolonun (0, 1, 2) ve sol temelin (6) zemin bagini kaldir (son kolon hala ayakta!):
            // Kalan destekler: sag 3 kolon (3:(0,+2.7), 4:(+3.6,-2.7), 5:(+3.6,+2.7)) + sag temel (7: x=[0.8, 3.8]).
            // Ust yapi CoM (~0, 0) kalan konveks zarfin hipotenusunun DISINDADIR (>0.35m) -> ANINDA devrilmeli!
            pieces[0].Flags &= unchecked((byte)~2);
            pieces[1].Flags &= unchecked((byte)~2);
            pieces[2].Flags &= unchecked((byte)~2);
            pieces[6].Flags &= unchecked((byte)~2);

            int wokenOverturn = solver.EvaluateDirtyIslandWithSnow(
                islandId, pieces, Span<SoilEmbedProfile>.Empty, bonds, Vector3.Zero, 3L, 0f);
            Assert.That(wokenOverturn, Is.EqualTo(pieces.Length),
                "Yarisi kazilan 6 kolonlu betonarme bina son kolonu beklemeden devrilmeli.");
            for (int i = 0; i < pieces.Length; i++)
            {
                Assert.That(pieces[i].State, Is.EqualTo(RigidTimberState.DynamicActive),
                    $"Parca #{pieces[i].PieceId} devrilme sirasinda DynamicActive olmali.");
            }
            Assert.That(pieces[15].LinearVelocity.X, Is.LessThan(0f), "Bina kazilan sol tarafa (-X) dogru devrilmeli.");
        }

        [Test]
        public void T4_ToolSledgehammer146_And_TNT147_RegisteredWithValidCarrySpecAndMesh()
        {
            Assert.That(CanonicalInventoryItemIds.ToolSledgehammer, Is.EqualTo(146));
            Assert.That(CanonicalInventoryItemIds.DemolitionChargeTNT, Is.EqualTo(147));

            Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(146, out ItemCarrySpec sledgeSpec), Is.True);
            Assert.That(sledgeSpec.UnitMassKg, Is.EqualTo(6.50f).Within(1e-4f));
            Assert.That(sledgeSpec.CarryTier, Is.EqualTo(CarryTier.PocketClothMat));
            Assert.That(sledgeSpec.PocketMaxStack, Is.EqualTo((ushort)1));

            Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(147, out ItemCarrySpec tntSpec), Is.True);
            Assert.That(tntSpec.UnitMassKg, Is.EqualTo(2.50f).Within(1e-4f));
            Assert.That(tntSpec.CarryTier, Is.EqualTo(CarryTier.PocketClothMat));
            Assert.That(tntSpec.PocketMaxStack, Is.EqualTo((ushort)4));

            PhysicalItemShapeDna sampleDna = PhysicalItemShapeDna.CreateNatural(0x13804u, 100);
            var tris = new List<FacetedVoxelTriangle>(128);
            foreach (PhysicalItemArchetype arch in new[]
            {
                PhysicalItemArchetype.ToolSledgehammerItem,
                PhysicalItemArchetype.DemolitionChargeTntItem
            })
            {
                tris.Clear();
                PhysicalItemMeshFactory.EmitArchetypeTriangles(
                    arch, PhysicalItemMeshFactory.ResolvePrimaryMaterialId(arch, 0), in sampleDna, tris);
                Assert.That(tris.Count, Is.GreaterThan(0), $"{arch} gecerli 3B ucgen uretmeli.");
                for (int i = 0; i < tris.Count; i++)
                {
                    FacetedVoxelTriangle t = tris[i];
                    Assert.That(float.IsFinite(t.V0.X) && float.IsFinite(t.V0.Y) && float.IsFinite(t.V0.Z), Is.True);
                    Assert.That(float.IsFinite(t.V1.X) && float.IsFinite(t.V1.Y) && float.IsFinite(t.V1.Z), Is.True);
                    Assert.That(float.IsFinite(t.V2.X) && float.IsFinite(t.V2.Y) && float.IsFinite(t.V2.Z), Is.True);
                }
            }
        }

        [Test]
        public void T5_ClampKiln_UnsealMudAndLoadBricks_WorksEndToEnd()
        {
            ClampKilnRecord kiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln(isPermanentMasonryKiln: false);
            DryingBrickSlot dryBrick = DryingBrickSlot.CreateGreen(isAdobe: false, isTile: false);
            dryBrick.Moisture01 = BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01;

            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out _), Is.True);
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(1));

            // Camurla siva -> yeni tugla yukleme reddedilmeli
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(kiln.MudSealed, Is.True);
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out string sealedMsg), Is.False);
            Assert.That(sealedMsg, Is.Not.Empty);
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(1));

            // Sivayi ac -> kuru tugla yukleme basarili olmali
            Assert.That(BrickAndCeramicProcessCore.TryMudSealClampKiln(ref kiln), Is.True);
            Assert.That(kiln.MudSealed, Is.False);
            Assert.That(BrickAndCeramicProcessCore.TryLoadBrickIntoClampKiln(ref kiln, in dryBrick, out string loadedMsg), Is.True);
            Assert.That(loadedMsg, Is.Not.Empty);
            Assert.That(kiln.TotalLoadedBricks, Is.EqualTo(2));
        }
    }
}
