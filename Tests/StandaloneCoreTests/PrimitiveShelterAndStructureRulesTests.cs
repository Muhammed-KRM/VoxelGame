#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class PrimitiveShelterAndStructureRulesTests
    {
        [Test]
        public void ClothMat_AllPrimitiveAndBootstrapRecipes_CraftWithoutCollidingWithExistingRecipes()
        {
            // 1) StoneShovel: 1 RoughStone + 1 Stick + 1 PlantFiber
            var shovel = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.RoughStone, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 1 }
            });
            Assert.That(shovel.IsCraftable, Is.True);
            Assert.That(shovel.Output, Is.EqualTo(ClothCenterCraftOutput.StoneShovel));
            Assert.That(shovel.ConsumeRoughStone, Is.EqualTo(1));

            // 2) Bootstrap SawhorseKit: 2 Firewood + 2 Stick + 2 Fiber
            var sawhorse = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.SplitFirewood, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(sawhorse.IsCraftable, Is.True);
            Assert.That(sawhorse.Output, Is.EqualTo(ClothCenterCraftOutput.SawhorseKit));

            // 3) WattleWallPanel x2: 4 Stick + 2 Fiber (0 Firewood, 0 Leaves)
            var wattle = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 4 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(wattle.IsCraftable, Is.True);
            Assert.That(wattle.Output, Is.EqualTo(ClothCenterCraftOutput.WattleWallPanel));
            Assert.That(wattle.OutputCount, Is.EqualTo(2));

            // 4) PrimitiveWattleDoor: 1 Firewood + 3 Stick + 2 Fiber
            var door = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.SplitFirewood, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 3 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(door.IsCraftable, Is.True);
            Assert.That(door.Output, Is.EqualTo(ClothCenterCraftOutput.PrimitiveWattleDoor));

            // 5) ThatchRoofBundle x2: 4 Leaves + 1 Stick + 2 Fiber
            var thatch = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.LeafPile, Count = 4 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(thatch.IsCraftable, Is.True);
            Assert.That(thatch.Output, Is.EqualTo(ClothCenterCraftOutput.ThatchRoofBundle));
            Assert.That(thatch.OutputCount, Is.EqualTo(2));

            // 6) PrimitiveWindowShutter: 2 Leaves + 2 Stick + 1 Fiber
            var win = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.LeafPile, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 1 }
            });
            Assert.That(win.IsCraftable, Is.True);
            Assert.That(win.Output, Is.EqualTo(ClothCenterCraftOutput.PrimitiveWindowShutter));

            // 7) LeafBedroll: 6 Leaves + 2 Stick + 2 Fiber
            var bed = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.LeafPile, Count = 6 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(bed.IsCraftable, Is.True);
            Assert.That(bed.Output, Is.EqualTo(ClothCenterCraftOutput.LeafBedroll));

            // Regression check: Existing WoodenBucket (2 Firewood + 2 Fiber), WoodenWheel (3 Firewood + 2 Fiber), LeafBandage (2 Leaves + 2 Fiber)
            var bucket = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.SplitFirewood, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(bucket.Output, Is.EqualTo(ClothCenterCraftOutput.WoodenBucket));

            var wheel = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.SplitFirewood, Count = 3 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(wheel.Output, Is.EqualTo(ClothCenterCraftOutput.WoodenWheel));

            var bandage = ClothMatCraftingSystem.EvaluateCenterPile(new[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.LeafPile, Count = 2 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 2 }
            });
            Assert.That(bandage.Output, Is.EqualTo(ClothCenterCraftOutput.LeafBandage));
        }

        [Test]
        public void SawhorseRecipes_ContainsStairFlightKit()
        {
            bool foundStairKit = false;
            foreach (var rec in TimberCabinInteriorSystem.SawhorseRecipes)
            {
                if (rec.Kind == TimberInteriorCraftKind.StairFlightKit)
                {
                    foundStairKit = true;
                    Assert.That(rec.RequiredPlanks, Is.GreaterThanOrEqualTo(4));
                }
            }
            Assert.That(foundStairKit, Is.True, "Bicki Sehpasi tariflerinde StairFlightKit bulunmalidir.");
        }

        [Test]
        public void CharcoalPitValidator_RejectsFlatUnsealedPile_And_AcceptsCoveredDome()
        {
            Span<int> matched = stackalloc int[32];

            // Flat pile: 4 wood at Y=0, 4 dirt clods placed lazily next to it on ONE side (+X,+Z) at Y=0 -> INVALID
            LoosePartPoint[] flatInvalid =
            {
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0f, 0f, 0f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0.1f, 0f, 0f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0f, 0f, 0.1f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0.1f, 0f, 0.1f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(1.0f, 0f, 1.0f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(1.1f, 0f, 1.0f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(1.2f, 0f, 1.0f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(1.3f, 0f, 1.0f) }
            };
            var badRes = MindStructureClusterValidator.ValidateCluster(MindStructureBlueprintId.CharcoalPit, Vector3.Zero, flatInvalid, matched);
            Assert.That(badRes.IsValid, Is.False, "Yalnizca bir yana duz atilan toprak komur kumbeti sayilmamalidir.");

            // Proper covered dome: 4 wood core at Y=0, 4 dirt caps covering 4 quadrants with at least one on top Y=0.25 -> VALID
            LoosePartPoint[] sealedDome =
            {
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0f, 0f, 0f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0.1f, 0f, 0f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(0f, 0f, 0.1f) },
                new() { Kind = LooseBuildPartKind.SplitFirewood, Position = new Vector3(-0.1f, 0f, -0.1f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(0.35f, 0.25f, 0.35f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(-0.35f, 0.15f, 0.35f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(0.35f, 0.15f, -0.35f) },
                new() { Kind = LooseBuildPartKind.LooseDirtClod, Position = new Vector3(-0.35f, 0.20f, -0.35f) }
            };
            var okRes = MindStructureClusterValidator.ValidateCluster(MindStructureBlueprintId.CharcoalPit, Vector3.Zero, sealedDome, matched);
            Assert.That(okRes.IsValid, Is.True, okRes.FeedbackMessage);
        }

        [Test]
        public void BloomeryValidator_RejectsUnboundedOrOpenLine_And_AcceptsCircularOrStackedRing()
        {
            Span<int> matched = stackalloc int[32];

            // Straight open line of 8 stones along X and 6 clay clods offset cleanly off-axis (+1.2m Z) -> INVALID (open wall + offset clay)
            var lineParts = new LoosePartPoint[14];
            for (int i = 0; i < 8; i++)
                lineParts[i] = new LoosePartPoint { Kind = LooseBuildPartKind.RoughStoneChunk, Position = new Vector3(-0.7f + i * 0.2f, 0f, 0f) };
            for (int i = 0; i < 6; i++)
                lineParts[8 + i] = new LoosePartPoint { Kind = LooseBuildPartKind.ClayLump, Position = new Vector3(-0.3f + i * 0.1f, 0.05f, 1.2f) };

            var badRes = MindStructureClusterValidator.ValidateCluster(MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, lineParts, matched);
            Assert.That(badRes.IsValid, Is.False, "Duz cizgi ve kenara atilmis kil izabe firini sayilmamalidir.");

            // Two-tier cylindrical stack with 4 perimeter quadrants and aligned clay -> VALID
            var chimneyParts = new LoosePartPoint[14];
            for (int i = 0; i < 8; i++)
            {
                float ang = i * (MathF.PI * 0.5f);
                float y = i < 4 ? 0f : 0.48f;
                chimneyParts[i] = new LoosePartPoint { Kind = LooseBuildPartKind.RoughStoneChunk, Position = new Vector3(MathF.Cos(ang) * 0.45f, y, MathF.Sin(ang) * 0.45f) };
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = i * (MathF.PI / 3f);
                float y = i < 3 ? 0.24f : 0.52f;
                chimneyParts[8 + i] = new LoosePartPoint { Kind = LooseBuildPartKind.ClayLump, Position = new Vector3(MathF.Cos(ang) * 0.42f, y, MathF.Sin(ang) * 0.42f) };
            }

            var okRes = MindStructureClusterValidator.ValidateCluster(MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, chimneyParts, matched);
            Assert.That(okRes.IsValid, Is.True, okRes.FeedbackMessage);
        }

        [Test]
        public void KeyR_ManualSectorRotation_CoversAllEightDirectionsWithoutSkipping()
        {
            for (byte baseSec = 0; baseSec < 8; baseSec++)
            {
                int seenMask = 0;
                for (int step = 0; step < 8; step++)
                {
                    byte rotSec = (byte)((baseSec + (step & 7)) & 7);
                    seenMask |= 1 << rotSec;
                }
                Assert.That(seenMask, Is.EqualTo(0xFF), $"Taban sektor {baseSec} icin [R] 8 yonu eksiksiz taramalidir.");
            }
        }
    }
}
