#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Data;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class ModCoreRegistryTests
    {
        [Test]
        public void TM01_ModContentId_DeterministicFnv1a_NormalizationAndValidity()
        {
            ModContentId a = ModContentId.Create("  StratoCraft ", " Wood_Plank ");
            ModContentId b = ModContentId.Parse("STRATOCRAFT:wood_plank");
            ModContentId c = ModContentId.Parse("wood_plank");

            Assert.That(a.IsValid, Is.True);
            Assert.That(a.Namespace, Is.EqualTo("stratocraft"));
            Assert.That(a.Path, Is.EqualTo("wood_plank"));
            Assert.That(a.CanonicalId, Is.EqualTo("stratocraft:wood_plank"));
            Assert.That(a.ContentHash32, Is.Not.EqualTo(0u));

            Assert.That(b, Is.EqualTo(a));
            Assert.That(c, Is.EqualTo(a));
            Assert.That(b.ContentHash32, Is.EqualTo(a.ContentHash32));
            Assert.That(c.ContentHash32, Is.EqualTo(a.ContentHash32));

            ModContentId modItem = ModContentId.Create("ornekmod", "cedar_beam");
            Assert.That(modItem.IsValid, Is.True);
            Assert.That(modItem.ContentHash32, Is.Not.EqualTo(0u));
            Assert.That(modItem.ContentHash32, Is.Not.EqualTo(a.ContentHash32));
            Assert.That(modItem, Is.Not.EqualTo(a));

            Assert.That(ModContentId.TryParse(null, out _), Is.False);
            Assert.That(ModContentId.TryParse("   ", out _), Is.False);
            Assert.That(ModContentId.TryParse("a:b:c", out _), Is.False);
            Assert.That(ModContentId.TryParse(":only_path", out _), Is.False);
            Assert.That(ModContentId.TryParse("only_ns:", out _), Is.False);
            Assert.That(ModContentId.Invalid.IsValid, Is.False);
        }

        [Test]
        public void TM02_VanillaCoreCardsBootstrap_LoadsEssentialCards_AndAlignsWithStackableItemSlot()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();

            Assert.That(registry.IsCompiled, Is.True);
            Assert.That(registry.ProductCount, Is.GreaterThanOrEqualTo(7));
            Assert.That(Marshal.SizeOf<StackableItemSlot>(), Is.EqualTo(16));
            AssertUnmanagedBlittable<CompiledProductRecord>();
            AssertUnmanagedBlittable<CompoundColliderShape>();
            AssertUnmanagedBlittable<StudioBoneSocket>();
            AssertUnmanagedBlittable<CompiledRecipeRecord>();
            AssertUnmanagedBlittable<RecipeIngredientSpec>();
            AssertUnmanagedBlittable<BlueprintFulfillmentRule>();

            string[] requiredIds =
            {
                "stratocraft:wood_plank",
                "stratocraft:thatch_bundle",
                "stratocraft:oak_log",
                "stratocraft:wooden_peg",
                "stratocraft:wrought_iron_nail",
                "stratocraft:cob_mortar",
                "stratocraft:rough_stone_chunk"
            };

            foreach (string canonical in requiredIds)
            {
                ModContentId contentId = ModContentId.Parse(canonical);
                Assert.That(registry.TryGetByContentId(contentId, out CompiledProductRecord rec), Is.True, $"Missing card: {canonical}");
                Assert.That(rec.RuntimeId, Is.GreaterThan(0));
                Assert.That(rec.ContentHash32, Is.EqualTo(contentId.ContentHash32));
                Assert.That(rec.MassKg, Is.GreaterThan(0f));

                var slot = new StackableItemSlot(rec.RuntimeId, 1, rec.MaxStackSize);
                Assert.That(slot.IsEmpty, Is.False);
                Assert.That(registry.TryGetByRuntimeId(slot.ItemId, out CompiledProductRecord bySlot), Is.True);
                Assert.That(bySlot.ContentHash32, Is.EqualTo(rec.ContentHash32));
            }

            Assert.That(registry.TryGetByCanonicalId("stratocraft:wood_plank", out CompiledProductRecord plank), Is.True);
            Assert.That(plank.DefaultMaterialId, Is.EqualTo(MaterialIdCatalog.WoodPlank));
            Assert.That(plank.BoundsMeters.X, Is.EqualTo(0.24f).Within(1e-5f));
            Assert.That(plank.BoundsMeters.Y, Is.EqualTo(0.045f).Within(1e-5f));
            Assert.That(plank.BoundsMeters.Z, Is.EqualTo(2.20f).Within(1e-5f));
            Assert.That(plank.Capabilities.HasFlag(ProductCapabilityFlags.AllowsFastening), Is.True);
            Assert.That(plank.Capabilities.HasFlag(ProductCapabilityFlags.BuildableInBlueprint), Is.True);
            Assert.That(plank.IsBuildableInBlueprint, Is.EqualTo(1));

            Assert.That(registry.TryGetColliders(plank.RuntimeId, out ReadOnlySpan<CompoundColliderShape> plankColliders), Is.True);
            Assert.That(plankColliders.Length, Is.EqualTo(1));
            Assert.That(plankColliders[0].Kind, Is.EqualTo(CompoundColliderKind.OrientedBox));

            Assert.That(registry.TryGetSockets(plank.RuntimeId, out ReadOnlySpan<StudioBoneSocket> plankSockets), Is.True);
            Assert.That(plankSockets.Length, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void TM03_ReverseRegistrationOrder_ProducesBitIdenticalCompiledRecords()
        {
            PhysicalProductCard modCardA = CreateModdedCard("ornekmod", "cedar_plank", 9.8f, 10);
            PhysicalProductCard modCardB = CreateModdedCard("ornekmod", "basalt_lintel", 64.0f, 10);
            PhysicalProductCard modCardC = CreateModdedCard("ornekmod", "copper_rivet", 0.05f, 10);

            RecipeDefinitionCard recipe1 = new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("ornekmod", "recipe_cedar_plank"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[] { new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "oak_log"), 1, ModTagBits.Log) },
                OutputItemId = modCardA.ModContentId,
                OutputCount = 3,
                SortOrder = 10
            };

            RecipeDefinitionCard recipe2 = new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("ornekmod", "recipe_copper_rivet"),
                StationTag = "anvil",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[] { new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "wrought_iron_nail"), 2, ModTagBits.Fastener) },
                OutputItemId = modCardC.ModContentId,
                OutputCount = 6,
                SortOrder = 10
            };

            var forward = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(forward);
            forward.RegisterProduct(modCardA);
            forward.RegisterProduct(modCardB);
            forward.RegisterProduct(modCardC);
            forward.RegisterRecipe(recipe1);
            forward.RegisterRecipe(recipe2);
            forward.Compile();

            var reverse = new ModRegistry();
            reverse.RegisterRecipe(recipe2);
            reverse.RegisterRecipe(recipe1);
            reverse.RegisterProduct(modCardC);
            reverse.RegisterProduct(modCardB);
            reverse.RegisterProduct(modCardA);
            VanillaCoreCardsBootstrap.RegisterCoreCards(reverse);
            reverse.Compile();

            Assert.That(reverse.ProductCount, Is.EqualTo(forward.ProductCount));
            Assert.That(reverse.RecipeCount, Is.EqualTo(forward.RecipeCount));
            Assert.That(reverse.BlueprintRuleCount, Is.EqualTo(forward.BlueprintRuleCount));

            ReadOnlySpan<CompiledProductRecord> fp = forward.Products;
            ReadOnlySpan<CompiledProductRecord> rp = reverse.Products;
            for (int i = 0; i < fp.Length; i++)
            {
                AssertRecordsBitIdentical(fp[i], rp[i]);

                Assert.That(forward.TryGetColliders(fp[i].RuntimeId, out ReadOnlySpan<CompoundColliderShape> fc), Is.True);
                Assert.That(reverse.TryGetColliders(rp[i].RuntimeId, out ReadOnlySpan<CompoundColliderShape> rc), Is.True);
                Assert.That(rc.Length, Is.EqualTo(fc.Length));
                for (int k = 0; k < fc.Length; k++)
                    AssertUnmanagedBitIdentical(fc[k], rc[k]);
            }

            ReadOnlySpan<CompiledRecipeRecord> fr = forward.Recipes;
            ReadOnlySpan<CompiledRecipeRecord> rr = reverse.Recipes;
            for (int i = 0; i < fr.Length; i++)
                AssertUnmanagedBitIdentical(fr[i], rr[i]);

            ReadOnlySpan<BlueprintFulfillmentRule> fRules = forward.BlueprintRules;
            ReadOnlySpan<BlueprintFulfillmentRule> rRules = reverse.BlueprintRules;
            for (int i = 0; i < fRules.Length; i++)
                AssertUnmanagedBitIdentical(fRules[i], rRules[i]);
        }

        [Test]
        public void TM04_ZeroGcAllocationLoop_QueriesProduceZeroManagedBytes()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("stratocraft:wood_plank", out CompiledProductRecord plank), Is.True);
            ModContentId plankId = ModContentId.Create("stratocraft", "wood_plank");
            ModContentId recipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log");
            Assert.That(registry.TryGetRecipeByContentId(recipeId, out CompiledRecipeRecord recipe), Is.True);
            Assert.That(registry.TryGetBlueprintRule(ModPlanSlotRoles.WallSegment, out BlueprintFulfillmentRule rule), Is.True);

            Vector3 slotPos = new Vector3(4f, 1f, 2f);
            Quaternion slotRot = Quaternion.Identity;
            Vector3 placedPos = new Vector3(4.05f, 1.01f, 2.02f);
            Quaternion placedRot = Quaternion.Identity;

            // Tier-1 JIT + OSR warmup
            int warmupMatches = RunZeroGcQueryLoop(
                registry,
                plank.RuntimeId,
                plankId,
                recipe.RecipeRuntimeId,
                in rule,
                slotPos,
                slotRot,
                placedPos,
                placedRot,
                iterations: 2_000);
            Assert.That(warmupMatches, Is.EqualTo(2_000));
            System.Threading.Thread.Sleep(30);
            _ = RunZeroGcQueryLoop(
                registry,
                plank.RuntimeId,
                plankId,
                recipe.RecipeRuntimeId,
                in rule,
                slotPos,
                slotRot,
                placedPos,
                placedRot,
                iterations: 64);

            _ = GC.GetAllocatedBytesForCurrentThread();
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();

            int matchCount = RunZeroGcQueryLoop(
                registry,
                plank.RuntimeId,
                plankId,
                recipe.RecipeRuntimeId,
                in rule,
                slotPos,
                slotRot,
                placedPos,
                placedRot,
                iterations: 10_000);

            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            long allocDelta = allocAfter - allocBefore;

            Assert.That(matchCount, Is.EqualTo(10_000));
            Assert.That(allocDelta, Is.EqualTo(0L));
        }

        private static int RunZeroGcQueryLoop(
            ModRegistry registry,
            ushort plankRuntimeId,
            ModContentId plankId,
            ushort recipeRuntimeId,
            in BlueprintFulfillmentRule rule,
            Vector3 slotPos,
            Quaternion slotRot,
            Vector3 placedPos,
            Quaternion placedRot,
            int iterations)
        {
            int matchCount = 0;
            for (int i = 0; i < iterations; i++)
            {
                if (registry.TryGetByRuntimeId(plankRuntimeId, out CompiledProductRecord recA) &&
                    registry.TryGetByContentId(plankId, out CompiledProductRecord recB) &&
                    registry.TryGetByContentHash(recA.ContentHash32, out _) &&
                    registry.TryGetColliders(recB.RuntimeId, out ReadOnlySpan<CompoundColliderShape> cols) &&
                    registry.TryGetSockets(recB.RuntimeId, out ReadOnlySpan<StudioBoneSocket> socks) &&
                    registry.TryGetFulfillRoleHashes(recB.RuntimeId, out ReadOnlySpan<uint> roles) &&
                    registry.TryGetRecipe(recipeRuntimeId, out CompiledRecipeRecord recRecipe) &&
                    registry.TryGetRecipeIngredients(recRecipe.RecipeRuntimeId, out ReadOnlySpan<RecipeIngredientSpec> ings) &&
                    registry.TryGetBlueprintRule(ModPlanSlotRoles.WallSegment, out BlueprintFulfillmentRule wallRule) &&
                    cols.Length > 0 &&
                    socks.Length > 0 &&
                    roles.Length > 0 &&
                    ings.Length > 0 &&
                    BlueprintFulfillmentMatcher.MatchesRule(in wallRule, slotPos, slotRot, placedPos, placedRot, recA.RuntimeId, recA.TagMask, true))
                {
                    matchCount++;
                }
            }

            return matchCount;
        }

        [Test]
        public void TM19_CompiledRecipeRecord_LookupAndIngredientsResolveCorrectly()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();

            ModContentId sawRecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log");
            Assert.That(registry.TryGetRecipeByContentId(sawRecipeId, out CompiledRecipeRecord sawRecipe), Is.True);
            Assert.That(sawRecipe.RecipeRuntimeId, Is.GreaterThan(0));
            Assert.That(sawRecipe.StationTagHash32, Is.EqualTo(ModContentId.ComputeFnv1a32("sawhorse")));
            Assert.That(sawRecipe.ProcessMode, Is.EqualTo((byte)RecipeProcessMode.ToolStrikes));
            Assert.That(sawRecipe.OutputCount, Is.EqualTo(4));

            Assert.That(registry.TryGetByCanonicalId("stratocraft:wood_plank", out CompiledProductRecord plank), Is.True);
            Assert.That(registry.TryGetByCanonicalId("stratocraft:oak_log", out CompiledProductRecord oakLog), Is.True);
            Assert.That(sawRecipe.OutputItemRuntimeId, Is.EqualTo(plank.RuntimeId));

            Assert.That(registry.TryGetRecipeIngredients(sawRecipe.RecipeRuntimeId, out ReadOnlySpan<RecipeIngredientSpec> ingredients), Is.True);
            Assert.That(ingredients.Length, Is.EqualTo(1));
            Assert.That(ingredients[0].ItemRuntimeId, Is.EqualTo(oakLog.RuntimeId));
            Assert.That(ingredients[0].Count, Is.EqualTo(1));
            Assert.That(ingredients[0].AcceptedTagMask, Is.EqualTo(ModTagBits.Log));
        }

        [Test]
        public void TM20_BlueprintFulfillmentMatcher_RejectsUnfastenedPlank_AndAcceptsModdedTaggedBlockWhenFastened()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);

            PhysicalProductCard moddedTimberBlock = CreateModdedCard("ornekmod", "ashlar_timber_wall", 22.0f, 10);
            moddedTimberBlock.TagMask = ModTagBits.StructuralWood | ModTagBits.WallElement;
            moddedTimberBlock.Capabilities |= ProductCapabilityFlags.BuildableInBlueprint | ProductCapabilityFlags.AllowsFastening;
            moddedTimberBlock.IsBuildableInBlueprint = true;
            moddedTimberBlock.BlueprintTargetTab = BlueprintTabTarget.PlanTab1;
            moddedTimberBlock.BlueprintDrawMode = BlueprintDrawMode.ChainLine;
            moddedTimberBlock.FulfillsPlanSlotRoleHashes = new[] { ModPlanSlotRoles.WallSegment };
            registry.RegisterProduct(moddedTimberBlock);

            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("stratocraft:wood_plank", out CompiledProductRecord vanillaPlank), Is.True);
            Assert.That(registry.TryGetByCanonicalId("ornekmod:ashlar_timber_wall", out CompiledProductRecord moddedBlock), Is.True);
            Assert.That(registry.TryGetByCanonicalId("stratocraft:thatch_bundle", out CompiledProductRecord thatch), Is.True);
            Assert.That(registry.TryGetBlueprintRule(ModPlanSlotRoles.WallSegment, out BlueprintFulfillmentRule wallRule), Is.True);
            Assert.That(wallRule.RequiresFastenedBond, Is.EqualTo(1));

            Vector3 slotPos = new Vector3(10f, 2f, 5f);
            Quaternion slotRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f);

            // Sabitlenmemis (placedIsFastened = false) vanilya kalas reddedilmeli
            bool unfastenedPlankOk = BlueprintFulfillmentMatcher.MatchesRule(
                in wallRule,
                slotPos,
                slotRot,
                slotPos,
                slotRot,
                vanillaPlank.RuntimeId,
                vanillaPlank.TagMask,
                placedIsFastened: false);
            Assert.That(unfastenedPlankOk, Is.False);

            // Sabitlenmis (placedIsFastened = true) modlu etiketli blok pozisyon/aci toleransi icinde kabul edilmeli
            Vector3 slightlyOffsetPos = slotPos + new Vector3(0.20f, 0.05f, -0.15f);
            Quaternion slightlyRotated = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f + (10f * MathF.PI / 180f));
            bool fastenedModdedOk = BlueprintFulfillmentMatcher.MatchesRule(
                in wallRule,
                slotPos,
                slotRot,
                slightlyOffsetPos,
                slightlyRotated,
                moddedBlock.RuntimeId,
                moddedBlock.TagMask,
                placedIsFastened: true);
            Assert.That(fastenedModdedOk, Is.True);

            // Yanlis etiket (thatch_bundle duvar degil cati ortusu) sabitli olsa bile reddedilmeli
            bool wrongTagOk = BlueprintFulfillmentMatcher.MatchesRule(
                in wallRule,
                slotPos,
                slotRot,
                slotPos,
                slotRot,
                thatch.RuntimeId,
                thatch.TagMask,
                placedIsFastened: true);
            Assert.That(wrongTagOk, Is.False);

            // Pozisyon toleransi (0.65m) disinda reddedilmeli
            bool outOfPosTol = BlueprintFulfillmentMatcher.MatchesRule(
                in wallRule,
                slotPos,
                slotRot,
                slotPos + new Vector3(1.0f, 0f, 0f),
                slotRot,
                moddedBlock.RuntimeId,
                moddedBlock.TagMask,
                placedIsFastened: true);
            Assert.That(outOfPosTol, Is.False);

            // Aci toleransi (18 deg) disinda reddedilmeli
            Quaternion tooRotated = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f + (35f * MathF.PI / 180f));
            bool outOfAngleTol = BlueprintFulfillmentMatcher.MatchesRule(
                in wallRule,
                slotPos,
                slotRot,
                slotPos,
                tooRotated,
                moddedBlock.RuntimeId,
                moddedBlock.TagMask,
                placedIsFastened: true);
            Assert.That(outOfAngleTol, Is.False);
        }

        private static PhysicalProductCard CreateModdedCard(string ns, string path, float massKg, int sortOrder)
        {
            return new PhysicalProductCard
            {
                ModContentId = ModContentId.Create(ns, path),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = $"item.{ns}.{path}",
                Capabilities = ProductCapabilityFlags.Solid | ProductCapabilityFlags.Pickupable | ProductCapabilityFlags.PlaceableInWorld,
                TagMask = ModTagBits.StructuralWood,
                BoundsMeters = new Vector3(0.40f, 0.40f, 1.20f),
                MassKg = massKg,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.70f,
                DynamicFrictionMu = 0.55f,
                Restitution = 0.05f,
                MaterialId = MaterialIdCatalog.TreatedTimberBeam,
                MaxStackSize = 32,
                SortOrder = sortOrder,
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.TreatedTimberBeam,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.20f, 0.20f, 0.60f)
                    }
                }
            };
        }

        private static void AssertUnmanagedBlittable<T>() where T : unmanaged
        {
            Assert.That(Marshal.SizeOf<T>(), Is.GreaterThan(0));
        }

        private static void AssertRecordsBitIdentical(in CompiledProductRecord a, in CompiledProductRecord b)
        {
            AssertUnmanagedBitIdentical(a, b);
        }

        private static unsafe void AssertUnmanagedBitIdentical<T>(T a, T b) where T : unmanaged
        {
            int size = sizeof(T);
            byte* pa = (byte*)&a;
            byte* pb = (byte*)&b;
            for (int i = 0; i < size; i++)
            {
                Assert.That(pb[i], Is.EqualTo(pa[i]), $"Byte mismatch at offset {i} for {typeof(T).Name}");
            }
        }
    }
}
