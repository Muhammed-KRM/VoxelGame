#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Stratocraft.Core.Constants;

namespace Stratocraft.Core.Modding
{
    /// <summary>
    /// Urun kartlari, tarifler ve plan eslestirme kurallari icin kanonik 64-bit etiket bitmaskeleri.
    /// </summary>
    public static class ModTagBits
    {
        public const ulong None = 0UL;
        public const ulong TimberPlank = 1UL << 0;
        public const ulong StructuralWood = 1UL << 1;
        public const ulong RoofCovering = 1UL << 2;
        public const ulong Thatch = 1UL << 3;
        public const ulong Fastener = 1UL << 4;
        public const ulong Mortar = 1UL << 5;
        public const ulong Stone = 1UL << 6;
        public const ulong Log = 1UL << 7;
        public const ulong WallElement = 1UL << 8;
        public const ulong FloorElement = 1UL << 9;
    }

    /// <summary>
    /// Sanal plan [B]/[N] yuva rolleri icin deterministik FNV-1a karma sabitleri.
    /// </summary>
    public static class ModPlanSlotRoles
    {
        public static readonly uint WallSegment = ModContentId.ComputeFnv1a32("wall_segment");
        public static readonly uint RoofSheathing = ModContentId.ComputeFnv1a32("roof_sheathing");
        public static readonly uint FloorPlank = ModContentId.ComputeFnv1a32("floor_plank");
        public static readonly uint WallLog = ModContentId.ComputeFnv1a32("wall_log");
        public static readonly uint RidgeBeam = ModContentId.ComputeFnv1a32("ridge_beam");
        public static readonly uint PostColumn = ModContentId.ComputeFnv1a32("post_column");
        public static readonly uint StoneFooting = ModContentId.ComputeFnv1a32("stone_footing");
    }

    /// <summary>
    /// Yazarlik (Authoring) fazindaki PhysicalProductCard, RecipeDefinitionCard ve BlueprintFulfillmentRule
    /// kayitlarini oturum basinda deterministik ve 0-GC duz dizilere derleyen saf C# cekirdek kayit defteri.
    /// </summary>
    public sealed class ModRegistry
    {
        private readonly Dictionary<string, PhysicalProductCard> _productsByCanonicalId =
            new Dictionary<string, PhysicalProductCard>(StringComparer.Ordinal);

        private readonly Dictionary<string, RecipeDefinitionCard> _recipesByCanonicalId =
            new Dictionary<string, RecipeDefinitionCard>(StringComparer.Ordinal);

        private readonly Dictionary<uint, BlueprintFulfillmentRule> _rulesByRoleHash =
            new Dictionary<uint, BlueprintFulfillmentRule>();

        private CompiledProductRecord[] _compiledProducts = Array.Empty<CompiledProductRecord>();
        private CompoundColliderShape[] _compiledColliders = Array.Empty<CompoundColliderShape>();
        private StudioBoneSocket[] _compiledSockets = Array.Empty<StudioBoneSocket>();
        private uint[] _compiledFulfillRoleHashes = Array.Empty<uint>();

        private CompiledRecipeRecord[] _compiledRecipes = Array.Empty<CompiledRecipeRecord>();
        private RecipeIngredientSpec[] _compiledRecipeIngredients = Array.Empty<RecipeIngredientSpec>();
        private BlueprintFulfillmentRule[] _compiledBlueprintRules = Array.Empty<BlueprintFulfillmentRule>();

        private readonly Dictionary<uint, ushort> _runtimeIdByHash = new Dictionary<uint, ushort>();
        private readonly Dictionary<string, ushort> _runtimeIdByCanonical =
            new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<uint, ushort> _recipeRuntimeIdByHash = new Dictionary<uint, ushort>();
        private readonly Dictionary<uint, int> _ruleIndexByRoleHash = new Dictionary<uint, int>();

        private bool _isCompiled;

        public bool IsCompiled => _isCompiled;
        public int ProductCount => _compiledProducts.Length;
        public int RecipeCount => _compiledRecipes.Length;
        public int BlueprintRuleCount => _compiledBlueprintRules.Length;

        public ReadOnlySpan<CompiledProductRecord> Products => _compiledProducts;
        public ReadOnlySpan<CompiledRecipeRecord> Recipes => _compiledRecipes;
        public ReadOnlySpan<BlueprintFulfillmentRule> BlueprintRules => _compiledBlueprintRules;

        public void RegisterProduct(PhysicalProductCard card)
        {
            if (card == null)
                throw new ArgumentNullException(nameof(card));
            if (!card.ModContentId.IsValid)
                throw new ArgumentException("PhysicalProductCard must have a valid ModContentId.", nameof(card));

            _productsByCanonicalId[card.ModContentId.CanonicalId] = card;
            _isCompiled = false;
        }

        public void RegisterRecipe(RecipeDefinitionCard recipe)
        {
            if (recipe == null)
                throw new ArgumentNullException(nameof(recipe));
            if (!recipe.RecipeId.IsValid)
                throw new ArgumentException("RecipeDefinitionCard must have a valid RecipeId.", nameof(recipe));

            _recipesByCanonicalId[recipe.RecipeId.CanonicalId] = recipe;
            _isCompiled = false;
        }

        public void RegisterBlueprintRule(BlueprintFulfillmentRule rule)
        {
            if (rule.SlotRoleHash32 == 0u)
                throw new ArgumentException("BlueprintFulfillmentRule.SlotRoleHash32 cannot be 0.", nameof(rule));

            _rulesByRoleHash[rule.SlotRoleHash32] = rule;
            _isCompiled = false;
        }

        /// <summary>
        /// Tum urun kartlarini, tarifleri ve plan kurallarini kayit sirasindan bagimsiz olarak
        /// deterministik duz dizilere derler.
        /// </summary>
        public void Compile()
        {
            CompileProducts();
            CompileRecipes();
            CompileBlueprintRules();
            _isCompiled = true;
        }

        public bool TryGetByRuntimeId(ushort runtimeId, out CompiledProductRecord record)
        {
            if (runtimeId == 0 || runtimeId > _compiledProducts.Length)
            {
                record = default;
                return false;
            }

            record = _compiledProducts[runtimeId - 1];
            return true;
        }

        public bool TryGetByContentId(ModContentId id, out CompiledProductRecord record)
        {
            if (!id.IsValid)
            {
                record = default;
                return false;
            }

            return TryGetByContentHash(id.ContentHash32, out record);
        }

        public bool TryGetByContentHash(uint contentHash32, out CompiledProductRecord record)
        {
            if (contentHash32 != 0u && _runtimeIdByHash.TryGetValue(contentHash32, out ushort runtimeId))
                return TryGetByRuntimeId(runtimeId, out record);

            record = default;
            return false;
        }

        public bool TryGetByCanonicalId(string canonicalId, out CompiledProductRecord record)
        {
            if (!string.IsNullOrEmpty(canonicalId) && _runtimeIdByCanonical.TryGetValue(canonicalId, out ushort runtimeId))
                return TryGetByRuntimeId(runtimeId, out record);

            record = default;
            return false;
        }

        public bool TryGetColliders(ushort runtimeId, out ReadOnlySpan<CompoundColliderShape> colliders)
        {
            if (runtimeId == 0 || runtimeId > _compiledProducts.Length)
            {
                colliders = ReadOnlySpan<CompoundColliderShape>.Empty;
                return false;
            }

            ref readonly CompiledProductRecord rec = ref _compiledProducts[runtimeId - 1];
            colliders = rec.ColliderCount == 0
                ? ReadOnlySpan<CompoundColliderShape>.Empty
                : new ReadOnlySpan<CompoundColliderShape>(_compiledColliders, rec.ColliderStartIndex, rec.ColliderCount);
            return true;
        }

        public bool TryGetSockets(ushort runtimeId, out ReadOnlySpan<StudioBoneSocket> sockets)
        {
            if (runtimeId == 0 || runtimeId > _compiledProducts.Length)
            {
                sockets = ReadOnlySpan<StudioBoneSocket>.Empty;
                return false;
            }

            ref readonly CompiledProductRecord rec = ref _compiledProducts[runtimeId - 1];
            sockets = rec.SocketCount == 0
                ? ReadOnlySpan<StudioBoneSocket>.Empty
                : new ReadOnlySpan<StudioBoneSocket>(_compiledSockets, rec.SocketStartIndex, rec.SocketCount);
            return true;
        }

        public bool TryGetFulfillRoleHashes(ushort runtimeId, out ReadOnlySpan<uint> roleHashes)
        {
            if (runtimeId == 0 || runtimeId > _compiledProducts.Length)
            {
                roleHashes = ReadOnlySpan<uint>.Empty;
                return false;
            }

            ref readonly CompiledProductRecord rec = ref _compiledProducts[runtimeId - 1];
            roleHashes = rec.FulfillRoleCount == 0
                ? ReadOnlySpan<uint>.Empty
                : new ReadOnlySpan<uint>(_compiledFulfillRoleHashes, rec.FulfillRoleStartIndex, rec.FulfillRoleCount);
            return true;
        }

        public bool TryGetRecipe(ushort recipeRuntimeId, out CompiledRecipeRecord recipe)
        {
            if (recipeRuntimeId == 0 || recipeRuntimeId > _compiledRecipes.Length)
            {
                recipe = default;
                return false;
            }

            recipe = _compiledRecipes[recipeRuntimeId - 1];
            return true;
        }

        public bool TryGetRecipeByContentId(ModContentId recipeId, out CompiledRecipeRecord recipe)
        {
            if (recipeId.IsValid && _recipeRuntimeIdByHash.TryGetValue(recipeId.ContentHash32, out ushort runtimeId))
                return TryGetRecipe(runtimeId, out recipe);

            recipe = default;
            return false;
        }

        public bool TryGetRecipeIngredients(ushort recipeRuntimeId, out ReadOnlySpan<RecipeIngredientSpec> ingredients)
        {
            if (recipeRuntimeId == 0 || recipeRuntimeId > _compiledRecipes.Length)
            {
                ingredients = ReadOnlySpan<RecipeIngredientSpec>.Empty;
                return false;
            }

            ref readonly CompiledRecipeRecord rec = ref _compiledRecipes[recipeRuntimeId - 1];
            ingredients = rec.InputCount == 0
                ? ReadOnlySpan<RecipeIngredientSpec>.Empty
                : new ReadOnlySpan<RecipeIngredientSpec>(_compiledRecipeIngredients, rec.InputStartIndex, rec.InputCount);
            return true;
        }

        public bool TryGetBlueprintRule(uint slotRoleHash32, out BlueprintFulfillmentRule rule)
        {
            if (slotRoleHash32 != 0u && _ruleIndexByRoleHash.TryGetValue(slotRoleHash32, out int idx))
            {
                rule = _compiledBlueprintRules[idx];
                return true;
            }

            rule = default;
            return false;
        }

        private void CompileProducts()
        {
            int count = _productsByCanonicalId.Count;
            if (count > ushort.MaxValue)
                throw new InvalidOperationException($"ModRegistry product limit ({ushort.MaxValue}) exceeded.");

            var sortedCards = new List<PhysicalProductCard>(count);
            foreach (PhysicalProductCard card in _productsByCanonicalId.Values)
                sortedCards.Add(card);

            sortedCards.Sort(CompareCardsDeterministic);

            int totalColliders = 0;
            int totalSockets = 0;
            int totalRoles = 0;
            for (int i = 0; i < sortedCards.Count; i++)
            {
                PhysicalProductCard c = sortedCards[i];
                totalColliders += c.Colliders != null ? c.Colliders.Length : 0;
                totalSockets += c.Sockets != null ? c.Sockets.Length : 0;
                totalRoles += c.FulfillsPlanSlotRoleHashes != null ? c.FulfillsPlanSlotRoleHashes.Length : 0;
            }

            _compiledProducts = new CompiledProductRecord[sortedCards.Count];
            _compiledColliders = totalColliders > 0 ? new CompoundColliderShape[totalColliders] : Array.Empty<CompoundColliderShape>();
            _compiledSockets = totalSockets > 0 ? new StudioBoneSocket[totalSockets] : Array.Empty<StudioBoneSocket>();
            _compiledFulfillRoleHashes = totalRoles > 0 ? new uint[totalRoles] : Array.Empty<uint>();

            _runtimeIdByHash.Clear();
            _runtimeIdByCanonical.Clear();

            int colliderCursor = 0;
            int socketCursor = 0;
            int roleCursor = 0;

            for (int i = 0; i < sortedCards.Count; i++)
            {
                PhysicalProductCard card = sortedCards[i];
                ushort runtimeId = (ushort)(i + 1);

                int colCount = card.Colliders != null ? card.Colliders.Length : 0;
                int colStart = colCount > 0 ? colliderCursor : 0;
                if (colCount > 0)
                {
                    Array.Copy(card.Colliders!, 0, _compiledColliders, colliderCursor, colCount);
                    colliderCursor += colCount;
                }

                int sockCount = card.Sockets != null ? card.Sockets.Length : 0;
                int sockStart = sockCount > 0 ? socketCursor : 0;
                if (sockCount > 0)
                {
                    Array.Copy(card.Sockets!, 0, _compiledSockets, socketCursor, sockCount);
                    socketCursor += sockCount;
                }

                int roleCount = card.FulfillsPlanSlotRoleHashes != null ? card.FulfillsPlanSlotRoleHashes.Length : 0;
                int roleStart = roleCount > 0 ? roleCursor : 0;
                if (roleCount > 0)
                {
                    Array.Copy(card.FulfillsPlanSlotRoleHashes!, 0, _compiledFulfillRoleHashes, roleCursor, roleCount);
                    roleCursor += roleCount;
                }

                _compiledProducts[i] = new CompiledProductRecord
                {
                    RuntimeId = runtimeId,
                    Kind = card.Kind,
                    DefaultMaterialId = card.MaterialId,
                    ContentHash32 = card.ModContentId.ContentHash32,
                    Capabilities = card.Capabilities,
                    TagMask = card.TagMask,
                    BoundsMeters = card.BoundsMeters,
                    MassKg = card.MassKg,
                    CenterOfMassLocal = card.CenterOfMassLocal,
                    GravityScale = card.GravityScale,
                    StaticFrictionMu = card.StaticFrictionMu,
                    DynamicFrictionMu = card.DynamicFrictionMu,
                    Restitution = card.Restitution,
                    Porosity01 = card.Porosity01,
                    WaterAbsorptionRate = card.WaterAbsorptionRate,
                    Flammability = card.Flammability,
                    MeltingPointC = card.MeltingPointC,
                    ColliderStartIndex = colStart,
                    ColliderCount = (ushort)colCount,
                    BlueprintTab = card.BlueprintTargetTab,
                    BlueprintDrawMode = card.BlueprintDrawMode,
                    MaxStackSize = card.MaxStackSize == 0 ? (ushort)64 : card.MaxStackSize,
                    IsBuildableInBlueprint = card.IsBuildableInBlueprint ? (byte)1 : (byte)0,
                    ReservedPadding = 0,
                    SocketStartIndex = sockStart,
                    SocketCount = (ushort)sockCount,
                    FulfillRoleCount = (ushort)roleCount,
                    FulfillRoleStartIndex = roleStart
                };

                _runtimeIdByHash[card.ModContentId.ContentHash32] = runtimeId;
                _runtimeIdByCanonical[card.ModContentId.CanonicalId] = runtimeId;
            }
        }

        private void CompileRecipes()
        {
            int count = _recipesByCanonicalId.Count;
            if (count > ushort.MaxValue)
                throw new InvalidOperationException($"ModRegistry recipe limit ({ushort.MaxValue}) exceeded.");

            var sortedRecipes = new List<RecipeDefinitionCard>(count);
            foreach (RecipeDefinitionCard recipe in _recipesByCanonicalId.Values)
                sortedRecipes.Add(recipe);

            sortedRecipes.Sort(CompareRecipesDeterministic);

            int totalInputs = 0;
            for (int i = 0; i < sortedRecipes.Count; i++)
            {
                RecipeDefinitionCard r = sortedRecipes[i];
                totalInputs += r.Ingredients != null ? r.Ingredients.Length : 0;
            }

            _compiledRecipes = new CompiledRecipeRecord[sortedRecipes.Count];
            _compiledRecipeIngredients = totalInputs > 0 ? new RecipeIngredientSpec[totalInputs] : Array.Empty<RecipeIngredientSpec>();
            _recipeRuntimeIdByHash.Clear();

            int inputCursor = 0;
            for (int i = 0; i < sortedRecipes.Count; i++)
            {
                RecipeDefinitionCard r = sortedRecipes[i];
                ushort recipeRuntimeId = (ushort)(i + 1);
                int inCount = r.Ingredients != null ? r.Ingredients.Length : 0;
                if (inCount > byte.MaxValue)
                    throw new InvalidOperationException($"Recipe '{r.RecipeId}' exceeds 255 inputs.");

                int inStart = inCount > 0 ? inputCursor : 0;
                for (int k = 0; k < inCount; k++)
                {
                    RecipeIngredientAuthoring ing = r.Ingredients![k];
                    ushort ingRuntimeId = 0;
                    if (ing.ItemId.IsValid)
                        _runtimeIdByHash.TryGetValue(ing.ItemId.ContentHash32, out ingRuntimeId);

                    _compiledRecipeIngredients[inputCursor++] = new RecipeIngredientSpec
                    {
                        ItemRuntimeId = ingRuntimeId,
                        Count = ing.Count,
                        ItemContentHash32 = ing.ItemId.ContentHash32,
                        AcceptedTagMask = ing.AcceptedTagMask
                    };
                }

                ushort outputRuntimeId = 0;
                if (r.OutputItemId.IsValid)
                    _runtimeIdByHash.TryGetValue(r.OutputItemId.ContentHash32, out outputRuntimeId);

                string normStation = string.IsNullOrWhiteSpace(r.StationTag)
                    ? "cloth_mat"
                    : r.StationTag.Trim().ToLowerInvariant();

                _compiledRecipes[i] = new CompiledRecipeRecord
                {
                    RecipeRuntimeId = recipeRuntimeId,
                    ProcessMode = (byte)r.ProcessMode,
                    InputCount = (byte)inCount,
                    RecipeContentHash32 = r.RecipeId.ContentHash32,
                    StationTagHash32 = ModContentId.ComputeFnv1a32(normStation),
                    InputStartIndex = (ushort)inStart,
                    OutputItemRuntimeId = outputRuntimeId,
                    OutputCount = r.OutputCount == 0 ? (ushort)1 : r.OutputCount,
                    RequiredToolTagMask = r.RequiredToolTagMask,
                    OptimalTempC = r.OptimalTempC,
                    DurationSec = r.DurationSec
                };

                _recipeRuntimeIdByHash[r.RecipeId.ContentHash32] = recipeRuntimeId;
            }
        }

        private void CompileBlueprintRules()
        {
            var sortedRules = new List<BlueprintFulfillmentRule>(_rulesByRoleHash.Count);
            foreach (BlueprintFulfillmentRule rule in _rulesByRoleHash.Values)
                sortedRules.Add(rule);

            sortedRules.Sort(CompareRulesDeterministic);

            _compiledBlueprintRules = sortedRules.ToArray();
            _ruleIndexByRoleHash.Clear();
            for (int i = 0; i < _compiledBlueprintRules.Length; i++)
                _ruleIndexByRoleHash[_compiledBlueprintRules[i].SlotRoleHash32] = i;
        }

        private static int CompareCardsDeterministic(PhysicalProductCard a, PhysicalProductCard b)
        {
            int cmp = a.SortOrder.CompareTo(b.SortOrder);
            if (cmp != 0) return cmp;
            cmp = a.ModContentId.ContentHash32.CompareTo(b.ModContentId.ContentHash32);
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.ModContentId.CanonicalId, b.ModContentId.CanonicalId);
        }

        private static int CompareRecipesDeterministic(RecipeDefinitionCard a, RecipeDefinitionCard b)
        {
            int cmp = a.SortOrder.CompareTo(b.SortOrder);
            if (cmp != 0) return cmp;
            cmp = a.RecipeId.ContentHash32.CompareTo(b.RecipeId.ContentHash32);
            if (cmp != 0) return cmp;
            return string.CompareOrdinal(a.RecipeId.CanonicalId, b.RecipeId.CanonicalId);
        }

        private static int CompareRulesDeterministic(BlueprintFulfillmentRule a, BlueprintFulfillmentRule b)
        {
            int cmp = a.SlotRoleHash32.CompareTo(b.SlotRoleHash32);
            if (cmp != 0) return cmp;
            cmp = a.SpecificItemRuntimeId.CompareTo(b.SpecificItemRuntimeId);
            if (cmp != 0) return cmp;
            return a.AcceptedTagMask.CompareTo(b.AcceptedTagMask);
        }
    }

    /// <summary>
    /// "Vanilla is the First Mod": Stratocraft'in cekirdek yapi ve sabitleme kartlarini,
    /// temel plan kurallarini ve cekirdek zanaat tariflerini ModRegistry'ye kaydeden baslatici.
    /// </summary>
    public static class VanillaCoreCardsBootstrap
    {
        public static void RegisterCoreCards(ModRegistry registry)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            // 1. stratocraft:wood_plank (0.24 x 0.045 x 2.20m tek tip kalas)
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "wood_plank"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.wood_plank",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.TimberPlank | ModTagBits.StructuralWood | ModTagBits.WallElement | ModTagBits.FloorElement | ModTagBits.RoofCovering,
                BoundsMeters = new Vector3(0.24f, 0.045f, 2.20f),
                MassKg = 11.5f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.65f,
                DynamicFrictionMu = 0.50f,
                Restitution = 0.08f,
                Porosity01 = 0.12f,
                WaterAbsorptionRate = 0.04f,
                Flammability = 0.75f,
                MeltingPointC = 320f,
                MaterialId = MaterialIdCatalog.WoodPlank,
                MaxStackSize = 32,
                SortOrder = 0,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.ChainLine,
                FulfillsPlanSlotRoleHashes = new[]
                {
                    ModPlanSlotRoles.WallSegment,
                    ModPlanSlotRoles.RoofSheathing,
                    ModPlanSlotRoles.FloorPlank
                },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.WoodPlank,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.12f, 0.0225f, 1.10f)
                    }
                },
                Sockets = new[]
                {
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.RightHandGrip,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("grip_right"),
                        LocalPosition = new Vector3(0f, 0f, -0.35f),
                        LocalRotation = Quaternion.Identity,
                        AxisDirection = Vector3.UnitZ
                    },
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.NailOrPinAnchor,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_end_a"),
                        LocalPosition = new Vector3(0f, 0.0225f, -0.95f),
                        LocalRotation = Quaternion.Identity,
                        AxisDirection = -Vector3.UnitY
                    }
                }
            });

            // 2. stratocraft:thatch_bundle
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "thatch_bundle"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.thatch_bundle",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening |
                               ProductCapabilityFlags.PorousToWater,
                TagMask = ModTagBits.Thatch | ModTagBits.RoofCovering,
                BoundsMeters = new Vector3(0.55f, 0.18f, 0.85f),
                MassKg = 4.2f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.78f,
                DynamicFrictionMu = 0.64f,
                Restitution = 0.04f,
                Porosity01 = 0.35f,
                WaterAbsorptionRate = 0.18f,
                Flammability = 0.95f,
                MeltingPointC = 240f,
                MaterialId = MaterialIdCatalog.ThatchTile,
                MaxStackSize = 32,
                SortOrder = 0,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.RectArea,
                FulfillsPlanSlotRoleHashes = new[] { ModPlanSlotRoles.RoofSheathing },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.ThatchTile,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.275f, 0.09f, 0.425f)
                    }
                }
            });

            // 3. stratocraft:oak_log
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "oak_log"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.oak_log",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.Log | ModTagBits.StructuralWood | ModTagBits.WallElement,
                BoundsMeters = new Vector3(0.28f, 0.28f, 2.20f),
                MassKg = 48.0f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.70f,
                DynamicFrictionMu = 0.55f,
                Restitution = 0.06f,
                Porosity01 = 0.08f,
                WaterAbsorptionRate = 0.02f,
                Flammability = 0.65f,
                MeltingPointC = 340f,
                MaterialId = MaterialIdCatalog.OakWood,
                MaxStackSize = 16,
                SortOrder = 0,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.ChainLine,
                FulfillsPlanSlotRoleHashes = new[]
                {
                    ModPlanSlotRoles.WallLog,
                    ModPlanSlotRoles.RidgeBeam,
                    ModPlanSlotRoles.PostColumn
                },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.Capsule,
                        PhysicsMaterialId = MaterialIdCatalog.OakWood,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.14f, 1.10f, 0f)
                    }
                }
            });

            // 4. stratocraft:wooden_peg
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "wooden_peg"),
                Kind = ModContentKind.Fastener,
                DisplayNameKey = "item.stratocraft.wooden_peg",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.Swingable,
                TagMask = ModTagBits.Fastener | ModTagBits.StructuralWood,
                BoundsMeters = new Vector3(0.024f, 0.024f, 0.14f),
                MassKg = 0.08f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.60f,
                DynamicFrictionMu = 0.45f,
                Restitution = 0.05f,
                Porosity01 = 0.05f,
                WaterAbsorptionRate = 0.01f,
                Flammability = 0.80f,
                MeltingPointC = 310f,
                MaterialId = MaterialIdCatalog.OakWood,
                MaxStackSize = 128,
                SortOrder = 0,
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.Capsule,
                        PhysicsMaterialId = MaterialIdCatalog.OakWood,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.012f, 0.07f, 0f)
                    }
                }
            });

            // 5. stratocraft:wrought_iron_nail
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "wrought_iron_nail"),
                Kind = ModContentKind.Fastener,
                DisplayNameKey = "item.stratocraft.wrought_iron_nail",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.Pickupable,
                TagMask = ModTagBits.Fastener,
                BoundsMeters = new Vector3(0.012f, 0.012f, 0.10f),
                MassKg = 0.04f,
                CenterOfMassLocal = new Vector3(0f, 0f, -0.01f),
                GravityScale = 1.0f,
                StaticFrictionMu = 0.50f,
                DynamicFrictionMu = 0.40f,
                Restitution = 0.12f,
                Porosity01 = 0f,
                WaterAbsorptionRate = 0f,
                Flammability = 0f,
                MeltingPointC = 1538f,
                MaterialId = MaterialIdCatalog.Steel,
                MaxStackSize = 256,
                SortOrder = 0,
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.Capsule,
                        PhysicsMaterialId = MaterialIdCatalog.Steel,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.006f, 0.05f, 0f)
                    }
                }
            });

            // 6. stratocraft:cob_mortar
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "cob_mortar"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.cob_mortar",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.AllowsFastening |
                               ProductCapabilityFlags.PorousToWater,
                TagMask = ModTagBits.Mortar | ModTagBits.WallElement,
                BoundsMeters = new Vector3(0.32f, 0.20f, 0.32f),
                MassKg = 14.0f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.85f,
                DynamicFrictionMu = 0.72f,
                Restitution = 0.02f,
                Porosity01 = 0.25f,
                WaterAbsorptionRate = 0.14f,
                Flammability = 0f,
                MeltingPointC = 1250f,
                MaterialId = MaterialIdCatalog.CobMudBrick,
                MaxStackSize = 64,
                SortOrder = 0,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.SinglePoint,
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.Sphere,
                        PhysicsMaterialId = MaterialIdCatalog.CobMudBrick,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.16f, 0f, 0f)
                    }
                }
            });

            // 7. stratocraft:rough_stone_chunk
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "rough_stone_chunk"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.rough_stone_chunk",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.Stone | ModTagBits.WallElement,
                BoundsMeters = new Vector3(0.35f, 0.28f, 0.35f),
                MassKg = 18.0f,
                CenterOfMassLocal = Vector3.Zero,
                GravityScale = 1.0f,
                StaticFrictionMu = 0.80f,
                DynamicFrictionMu = 0.65f,
                Restitution = 0.08f,
                Porosity01 = 0.02f,
                WaterAbsorptionRate = 0.005f,
                Flammability = 0f,
                MeltingPointC = 1350f,
                MaterialId = MaterialIdCatalog.Stone,
                MaxStackSize = 64,
                SortOrder = 0,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.SiteTab2,
                BlueprintDrawMode = BlueprintDrawMode.SinglePoint,
                FulfillsPlanSlotRoleHashes = new[]
                {
                    ModPlanSlotRoles.StoneFooting,
                    ModPlanSlotRoles.WallSegment
                },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.Stone,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = new Vector3(0.175f, 0.14f, 0.175f)
                    }
                }
            });

            // Cekirdek plan eslestirme kurallari
            registry.RegisterBlueprintRule(new BlueprintFulfillmentRule
            {
                SlotRoleHash32 = ModPlanSlotRoles.WallSegment,
                AcceptedTagMask = ModTagBits.WallElement,
                SpecificItemRuntimeId = 0u,
                PositionToleranceM = 0.65f,
                AngleToleranceDeg = 18.0f,
                RequiresFastenedBond = 1
            });

            registry.RegisterBlueprintRule(new BlueprintFulfillmentRule
            {
                SlotRoleHash32 = ModPlanSlotRoles.RoofSheathing,
                AcceptedTagMask = ModTagBits.RoofCovering,
                SpecificItemRuntimeId = 0u,
                PositionToleranceM = 0.65f,
                AngleToleranceDeg = 18.0f,
                RequiresFastenedBond = 1
            });

            // Cekirdek zanaat tarifleri
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "oak_log"), 1, ModTagBits.Log)
                },
                OutputItemId = ModContentId.Create("stratocraft", "wood_plank"),
                OutputCount = 4,
                RequiredToolTagMask = 1,
                OptimalTempC = 20f,
                DurationSec = 1.5f,
                SortOrder = 0
            });

            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_wooden_peg_from_wood_plank"),
                StationTag = "cloth_mat",
                ProcessMode = RecipeProcessMode.InstantBind,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "wood_plank"), 1, ModTagBits.TimberPlank)
                },
                OutputItemId = ModContentId.Create("stratocraft", "wooden_peg"),
                OutputCount = 8,
                RequiredToolTagMask = 1,
                OptimalTempC = 20f,
                DurationSec = 0.5f,
                SortOrder = 0
            });
        }
    }
}
