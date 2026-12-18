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
        private StudioPrimitivePart[] _compiledPrimitives = Array.Empty<StudioPrimitivePart>();
        private uint[] _compiledFulfillRoleHashes = Array.Empty<uint>();
        private readonly ushort[] _runtimeIdByVanillaArchetype = new ushort[256];

        private CompiledRecipeRecord[] _compiledRecipes = Array.Empty<CompiledRecipeRecord>();
        private RecipeIngredientSpec[] _compiledRecipeIngredients = Array.Empty<RecipeIngredientSpec>();
        private BlueprintFulfillmentRule[] _compiledBlueprintRules = Array.Empty<BlueprintFulfillmentRule>();

        private readonly Dictionary<uint, ushort> _runtimeIdByHash = new Dictionary<uint, ushort>();
        private readonly Dictionary<string, ushort> _runtimeIdByCanonical =
            new Dictionary<string, ushort>(StringComparer.Ordinal);
        private readonly Dictionary<uint, ushort> _recipeRuntimeIdByHash = new Dictionary<uint, ushort>();
        private readonly Dictionary<uint, int> _ruleIndexByRoleHash = new Dictionary<uint, int>();

        private bool _isCompiled;

        private static readonly object s_SharedLock = new object();
        private static ModRegistry? s_Shared;

        /// <summary>
        /// Tekil varsayilan cekirdek ModRegistry ornegi (VanillaCoreCardsBootstrap yuklu ve derlenmis).
        /// Sahne baslatilmadan once bile 0-GC katalog sorgulari icin guvenle kullanilabilir.
        /// </summary>
        public static ModRegistry Shared
        {
            get
            {
                ModRegistry? inst = s_Shared;
                if (inst != null && inst._isCompiled)
                    return inst;

                lock (s_SharedLock)
                {
                    if (s_Shared == null)
                    {
                        var created = new ModRegistry();
                        VanillaCoreCardsBootstrap.RegisterCoreCards(created);
                        created.Compile();
                        s_Shared = created;
                    }
                    else if (!s_Shared._isCompiled)
                    {
                        s_Shared.Compile();
                    }
                    return s_Shared;
                }
            }
        }

        public static void SetShared(ModRegistry registry)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));
            if (!registry._isCompiled)
                registry.Compile();
            lock (s_SharedLock)
            {
                s_Shared = registry;
            }
        }

        private string[] _compiledCanonicalIds = Array.Empty<string>();
        private string[] _compiledDisplayNameKeys = Array.Empty<string>();
        private string[] _compiledRecipeCanonicalIds = Array.Empty<string>();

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

        public bool TryGetByVanillaArchetype(byte archetypeId, out CompiledProductRecord record)
        {
            ushort runtimeId = _runtimeIdByVanillaArchetype[archetypeId];
            if (runtimeId != 0)
                return TryGetByRuntimeId(runtimeId, out record);

            record = default;
            return false;
        }

        public bool TryGetProductByVanillaArchetype(byte archetypeId, out CompiledProductRecord record)
        {
            return TryGetByVanillaArchetype(archetypeId, out record);
        }

        public bool TryGetCanonicalId(ushort runtimeId, out string canonicalId)
        {
            if (runtimeId == 0 || runtimeId > _compiledCanonicalIds.Length)
            {
                canonicalId = string.Empty;
                return false;
            }
            canonicalId = _compiledCanonicalIds[runtimeId - 1];
            return true;
        }

        public bool TryGetDisplayNameKey(ushort runtimeId, out string displayNameKey)
        {
            if (runtimeId == 0 || runtimeId > _compiledDisplayNameKeys.Length)
            {
                displayNameKey = string.Empty;
                return false;
            }
            displayNameKey = _compiledDisplayNameKeys[runtimeId - 1];
            return true;
        }

        public bool TryGetRecipeCanonicalId(ushort recipeRuntimeId, out string canonicalId)
        {
            if (recipeRuntimeId == 0 || recipeRuntimeId > _compiledRecipeCanonicalIds.Length)
            {
                canonicalId = string.Empty;
                return false;
            }
            canonicalId = _compiledRecipeCanonicalIds[recipeRuntimeId - 1];
            return true;
        }

        public int CopyRecipesByStation(uint stationTagHash32, Span<CompiledRecipeRecord> destination)
        {
            int written = 0;
            for (int i = 0; i < _compiledRecipes.Length && written < destination.Length; i++)
            {
                if (_compiledRecipes[i].StationTagHash32 == stationTagHash32)
                    destination[written++] = _compiledRecipes[i];
            }
            return written;
        }

        public bool TryGetPrimitives(ushort runtimeId, out ReadOnlySpan<StudioPrimitivePart> primitives)
        {
            if (runtimeId == 0 || runtimeId > _compiledProducts.Length)
            {
                primitives = ReadOnlySpan<StudioPrimitivePart>.Empty;
                return false;
            }

            ref readonly CompiledProductRecord rec = ref _compiledProducts[runtimeId - 1];
            primitives = rec.PrimitiveCount == 0
                ? ReadOnlySpan<StudioPrimitivePart>.Empty
                : new ReadOnlySpan<StudioPrimitivePart>(_compiledPrimitives, rec.PrimitiveStartIndex, rec.PrimitiveCount);
            return true;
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
            int totalPrimitives = 0;
            for (int i = 0; i < sortedCards.Count; i++)
            {
                PhysicalProductCard c = sortedCards[i];
                totalColliders += c.Colliders != null ? c.Colliders.Length : 0;
                totalSockets += c.Sockets != null ? c.Sockets.Length : 0;
                totalRoles += c.FulfillsPlanSlotRoleHashes != null ? c.FulfillsPlanSlotRoleHashes.Length : 0;
                totalPrimitives += c.Primitives != null ? c.Primitives.Length : 0;
            }

            _compiledProducts = new CompiledProductRecord[sortedCards.Count];
            _compiledCanonicalIds = new string[sortedCards.Count];
            _compiledDisplayNameKeys = new string[sortedCards.Count];
            _compiledColliders = totalColliders > 0 ? new CompoundColliderShape[totalColliders] : Array.Empty<CompoundColliderShape>();
            _compiledSockets = totalSockets > 0 ? new StudioBoneSocket[totalSockets] : Array.Empty<StudioBoneSocket>();
            _compiledPrimitives = totalPrimitives > 0 ? new StudioPrimitivePart[totalPrimitives] : Array.Empty<StudioPrimitivePart>();
            _compiledFulfillRoleHashes = totalRoles > 0 ? new uint[totalRoles] : Array.Empty<uint>();

            _runtimeIdByHash.Clear();
            _runtimeIdByCanonical.Clear();
            Array.Clear(_runtimeIdByVanillaArchetype, 0, _runtimeIdByVanillaArchetype.Length);

            int colliderCursor = 0;
            int socketCursor = 0;
            int primitiveCursor = 0;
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

                int primCount = card.Primitives != null ? card.Primitives.Length : 0;
                int primStart = primCount > 0 ? primitiveCursor : 0;
                if (primCount > 0)
                {
                    Array.Copy(card.Primitives!, 0, _compiledPrimitives, primitiveCursor, primCount);
                    primitiveCursor += primCount;
                }

                int roleCount = card.FulfillsPlanSlotRoleHashes != null ? card.FulfillsPlanSlotRoleHashes.Length : 0;
                int roleStart = roleCount > 0 ? roleCursor : 0;
                if (roleCount > 0)
                {
                    Array.Copy(card.FulfillsPlanSlotRoleHashes!, 0, _compiledFulfillRoleHashes, roleCursor, roleCount);
                    roleCursor += roleCount;
                }

                Vector3 resolvedCoM = card.CenterOfMassLocal;
                Vector3 resolvedInertia = card.InertiaDiagonalLocal;
                if (colCount > 0)
                {
                    MassInertiaCalculator.ComputeCompoundMassProperties(
                        new ReadOnlySpan<CompoundColliderShape>(_compiledColliders, colStart, colCount),
                        card.MassKg,
                        out Vector3 autoCoM,
                        out Vector3 autoInertia);
                    if (resolvedCoM == Vector3.Zero) resolvedCoM = autoCoM;
                    if (resolvedInertia == Vector3.Zero) resolvedInertia = autoInertia;
                }
                else if (resolvedInertia == Vector3.Zero)
                {
                    resolvedInertia = MassInertiaCalculator.ComputeAnalyticalBoxInertia(card.BoundsMeters, card.MassKg);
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
                    CenterOfMassLocal = resolvedCoM,
                    InertiaDiagonalLocal = resolvedInertia,
                    GravityScale = card.GravityScale,
                    BuoyancyRatio = card.BuoyancyRatio,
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
                    VanillaArchetypeId = card.VanillaArchetypeId,
                    SocketStartIndex = sockStart,
                    SocketCount = (ushort)sockCount,
                    FulfillRoleCount = (ushort)roleCount,
                    FulfillRoleStartIndex = roleStart,
                    PrimitiveStartIndex = primStart,
                    PrimitiveCount = (ushort)primCount,
                    ReservedTail = 0
                };

                _runtimeIdByHash[card.ModContentId.ContentHash32] = runtimeId;
                _runtimeIdByCanonical[card.ModContentId.CanonicalId] = runtimeId;
                _compiledCanonicalIds[i] = card.ModContentId.CanonicalId;
                _compiledDisplayNameKeys[i] = card.DisplayNameKey ?? string.Empty;
                if (card.VanillaArchetypeId < 255)
                {
                    _runtimeIdByVanillaArchetype[card.VanillaArchetypeId] = runtimeId;
                }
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
            _compiledRecipeCanonicalIds = new string[sortedRecipes.Count];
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
                _compiledRecipeCanonicalIds[i] = r.RecipeId.CanonicalId;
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
                VanillaArchetypeId = 59,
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
                        Kind = StudioSocketKind.LeftHandGrip,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("support_left"),
                        LocalPosition = new Vector3(0f, 0f, 0.35f),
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
                    },
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.NailOrPinAnchor,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_end_b"),
                        LocalPosition = new Vector3(0f, 0.0225f, 0.95f),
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
                VanillaArchetypeId = 61,
                MaxStackSize = 4,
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
                },
                Sockets = BuildStandardSockets(twoHanded: true, hasNailAnchors: true, isToolOrWeapon: false, new Vector3(0.55f, 0.18f, 0.85f))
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
                VanillaArchetypeId = 89,
                MaxStackSize = 1,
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
                VanillaArchetypeId = 63,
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
                VanillaArchetypeId = 64,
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
                MassKg = 4.0f,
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
                VanillaArchetypeId = 57,
                MaxStackSize = 4,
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
                MassKg = 6.5f,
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
                VanillaArchetypeId = 5,
                MaxStackSize = 4,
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
                SlotRoleHash32 = ModPlanSlotRoles.FloorPlank,
                AcceptedTagMask = ModTagBits.FloorElement | ModTagBits.TimberPlank,
                SpecificItemRuntimeId = 0u,
                PositionToleranceM = 0.18f,
                AngleToleranceDeg = 15.0f,
                RequiresFastenedBond = 1
            });

            registry.RegisterBlueprintRule(new BlueprintFulfillmentRule
            {
                SlotRoleHash32 = ModPlanSlotRoles.RoofSheathing,
                AcceptedTagMask = ModTagBits.RoofCovering,
                SpecificItemRuntimeId = 0u,
                PositionToleranceM = 0.18f,
                AngleToleranceDeg = 15.0f,
                RequiresFastenedBond = 1
            });

            RegisterStructuralPlankAndStationCards(registry);
            RegisterInteriorFixtureCards(registry);
            RegisterRemainingVanillaArchetypes(registry);
            RegisterCompleteInventoryItemCards(registry);
            RegisterCoreRecipes(registry);
        }

        private static StudioBoneSocket[] BuildStandardSockets(
            bool twoHanded,
            bool hasNailAnchors,
            bool isToolOrWeapon,
            Vector3 boundsM)
        {
            float hz = System.Math.Max(0.05f, boundsM.Z * 0.42f);
            float hy = boundsM.Y * 0.5f;
            var list = new List<StudioBoneSocket>(4)
            {
                new StudioBoneSocket
                {
                    Kind = StudioSocketKind.RightHandGrip,
                    SocketNameHash32 = ModContentId.ComputeFnv1a32("grip_right"),
                    LocalPosition = new Vector3(0f, 0f, twoHanded ? -hz * 0.35f : 0f),
                    LocalRotation = Quaternion.Identity,
                    AxisDirection = Vector3.UnitZ
                }
            };

            if (twoHanded)
            {
                list.Add(new StudioBoneSocket
                {
                    Kind = StudioSocketKind.LeftHandGrip,
                    SocketNameHash32 = ModContentId.ComputeFnv1a32("support_left"),
                    LocalPosition = new Vector3(0f, 0f, hz * 0.35f),
                    LocalRotation = Quaternion.Identity,
                    AxisDirection = Vector3.UnitZ
                });
            }

            if (hasNailAnchors)
            {
                list.Add(new StudioBoneSocket
                {
                    Kind = StudioSocketKind.NailOrPinAnchor,
                    SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_end_a"),
                    LocalPosition = new Vector3(0f, hy, -hz),
                    LocalRotation = Quaternion.Identity,
                    AxisDirection = -Vector3.UnitY
                });
                list.Add(new StudioBoneSocket
                {
                    Kind = StudioSocketKind.NailOrPinAnchor,
                    SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_end_b"),
                    LocalPosition = new Vector3(0f, hy, hz),
                    LocalRotation = Quaternion.Identity,
                    AxisDirection = -Vector3.UnitY
                });
            }

            if (isToolOrWeapon)
            {
                list.Add(new StudioBoneSocket
                {
                    Kind = boundsM.Y >= 0.55f ? StudioSocketKind.HolsterBack : StudioSocketKind.HolsterWaist,
                    SocketNameHash32 = ModContentId.ComputeFnv1a32("holster_anchor"),
                    LocalPosition = Vector3.Zero,
                    LocalRotation = Quaternion.Identity,
                    AxisDirection = Vector3.UnitY
                });
            }

            return list.ToArray();
        }

        private static void RegisterStructuralPlankAndStationCards(ModRegistry registry)
        {
            Vector3 plankSize = new Vector3(0.24f, 0.045f, 2.20f);
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "floor_plank"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.floor_plank",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.TimberPlank | ModTagBits.StructuralWood | ModTagBits.FloorElement,
                BoundsMeters = plankSize,
                MassKg = 11.5f,
                GravityScale = 1.0f,
                BuoyancyRatio = 1.35f,
                StaticFrictionMu = 0.65f,
                DynamicFrictionMu = 0.50f,
                Restitution = 0.08f,
                Flammability = 0.75f,
                MeltingPointC = 320f,
                MaterialId = MaterialIdCatalog.WoodPlank,
                VanillaArchetypeId = 255,
                MaxStackSize = 32,
                SortOrder = 2,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.ChainLine,
                FulfillsPlanSlotRoleHashes = new[] { ModPlanSlotRoles.FloorPlank },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.WoodPlank,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = plankSize * 0.5f
                    }
                },
                Sockets = BuildStandardSockets(twoHanded: true, hasNailAnchors: true, isToolOrWeapon: false, plankSize)
            });

            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("stratocraft", "roof_sheathing"),
                Kind = ModContentKind.ItemOrBlock,
                DisplayNameKey = "item.stratocraft.roof_sheathing",
                Capabilities = ProductCapabilityFlags.Solid |
                               ProductCapabilityFlags.PlaceableInWorld |
                               ProductCapabilityFlags.Pickupable |
                               ProductCapabilityFlags.Burnable |
                               ProductCapabilityFlags.ObeysCoMTipping |
                               ProductCapabilityFlags.ObeysSlopeSliding |
                               ProductCapabilityFlags.BuildableInBlueprint |
                               ProductCapabilityFlags.AllowsFastening,
                TagMask = ModTagBits.TimberPlank | ModTagBits.StructuralWood | ModTagBits.RoofCovering,
                BoundsMeters = plankSize,
                MassKg = 10.8f,
                GravityScale = 1.0f,
                BuoyancyRatio = 1.35f,
                StaticFrictionMu = 0.65f,
                DynamicFrictionMu = 0.50f,
                Restitution = 0.08f,
                Flammability = 0.75f,
                MeltingPointC = 320f,
                MaterialId = MaterialIdCatalog.WoodPlank,
                VanillaArchetypeId = 255,
                MaxStackSize = 32,
                SortOrder = 3,
                IsBuildableInBlueprint = true,
                BlueprintTargetTab = BlueprintTabTarget.PlanTab1,
                BlueprintDrawMode = BlueprintDrawMode.ChainLine,
                FulfillsPlanSlotRoleHashes = new[] { ModPlanSlotRoles.RoofSheathing },
                Colliders = new[]
                {
                    new CompoundColliderShape
                    {
                        Kind = CompoundColliderKind.OrientedBox,
                        PhysicsMaterialId = MaterialIdCatalog.WoodPlank,
                        LayerMaskFlags = 1,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        HalfExtentsOrRadius = plankSize * 0.5f
                    }
                },
                Sockets = BuildStandardSockets(twoHanded: true, hasNailAnchors: true, isToolOrWeapon: false, plankSize)
            });

            // Cekirdek zanaat istasyon kartlari
            (string path, byte matId, float massKg, Vector3 size)[] stations =
            {
                ("station_sawhorse_bench",   MaterialIdCatalog.OakWood,        28.0f, new Vector3(1.40f, 0.85f, 0.65f)),
                ("station_mortar_trough",    MaterialIdCatalog.OakWood,        22.0f, new Vector3(1.10f, 0.52f, 0.65f)),
                ("station_bloomery_furnace", MaterialIdCatalog.Stone,         240.0f, new Vector3(1.20f, 1.85f, 1.20f)),
                ("station_campfire",         MaterialIdCatalog.Stone,          45.0f, new Vector3(1.10f, 0.35f, 1.10f)),
                ("station_lime_brick_kiln",  MaterialIdCatalog.FiredClayBrick, 320.0f, new Vector3(1.60f, 1.90f, 1.60f))
            };

            for (int i = 0; i < stations.Length; i++)
            {
                var st = stations[i];
                registry.RegisterProduct(new PhysicalProductCard
                {
                    ModContentId = ModContentId.Create("stratocraft", st.path),
                    Kind = ModContentKind.StructureElement,
                    DisplayNameKey = $"station.stratocraft.{st.path}",
                    Capabilities = ProductCapabilityFlags.Solid |
                                   ProductCapabilityFlags.PlaceableInWorld |
                                   ProductCapabilityFlags.BuildableInBlueprint |
                                   ProductCapabilityFlags.AllowsFastening,
                    TagMask = st.matId == MaterialIdCatalog.OakWood ? ModTagBits.StructuralWood : ModTagBits.Stone,
                    BoundsMeters = st.size,
                    MassKg = st.massKg,
                    GravityScale = 1.0f,
                    StaticFrictionMu = 0.80f,
                    DynamicFrictionMu = 0.65f,
                    Restitution = 0.04f,
                    MaterialId = st.matId,
                    VanillaArchetypeId = 255,
                    MaxStackSize = 1,
                    SortOrder = 200 + i,
                    IsBuildableInBlueprint = true,
                    BlueprintTargetTab = BlueprintTabTarget.SiteTab2,
                    BlueprintDrawMode = BlueprintDrawMode.SinglePoint,
                    Colliders = new[]
                    {
                        new CompoundColliderShape
                        {
                            Kind = CompoundColliderKind.OrientedBox,
                            PhysicsMaterialId = st.matId,
                            LayerMaskFlags = 1,
                            LocalCenter = Vector3.Zero,
                            LocalRotation = Quaternion.Identity,
                            HalfExtentsOrRadius = st.size * 0.5f
                        }
                    },
                    Sockets = BuildStandardSockets(twoHanded: true, hasNailAnchors: true, isToolOrWeapon: false, st.size)
                });
            }
        }

        private static void RegisterInteriorFixtureCards(ModRegistry registry)
        {
            // 19 Ic Mekan Mobilya ve Tesisat Karti (TimberInteriorCraftKind 1..19 ile birebir)
            (string path, byte matId, float massKg, Vector3 size, bool wallFastened)[] fixtures =
            {
                ("fixture_hinged_wood_door",       MaterialIdCatalog.WoodPlank,      26.0f, new Vector3(0.95f, 2.05f, 0.08f), true),
                ("fixture_window_shutter",         MaterialIdCatalog.WoodPlank,       9.5f, new Vector3(0.92f, 0.92f, 0.06f), true),
                ("fixture_bed_frame",              MaterialIdCatalog.WoodPlank,      42.0f, new Vector3(1.10f, 0.62f, 2.10f), false),
                ("fixture_storage_chest",          MaterialIdCatalog.WoodPlank,      34.0f, new Vector3(1.05f, 0.65f, 0.60f), false),
                ("fixture_table_and_bench",        MaterialIdCatalog.WoodPlank,      38.0f, new Vector3(1.60f, 0.78f, 0.85f), false),
                ("fixture_wall_torch_sconce",      MaterialIdCatalog.OakWood,         2.4f, new Vector3(0.18f, 0.52f, 0.24f), true),
                ("fixture_weapon_rack",            MaterialIdCatalog.WoodPlank,      14.0f, new Vector3(1.20f, 0.90f, 0.16f), true),
                ("fixture_wooden_pulley_wheel",    MaterialIdCatalog.OakWood,        16.0f, new Vector3(0.55f, 0.55f, 0.22f), true),
                ("fixture_stair_flight_kit",       MaterialIdCatalog.WoodPlank,      95.0f, new Vector3(1.15f, 2.80f, 3.20f), true),
                ("fixture_mortar_mixing_trough",   MaterialIdCatalog.OakWood,        24.0f, new Vector3(1.10f, 0.52f, 0.65f), false),
                ("fixture_firewood_drying_rack",   MaterialIdCatalog.WoodPlank,      18.0f, new Vector3(1.30f, 1.15f, 0.50f), false),
                ("fixture_hearth_pot_and_drying_pole", MaterialIdCatalog.Steel,      11.0f, new Vector3(1.10f, 1.25f, 0.45f), true),
                ("fixture_rain_water_barrel",      MaterialIdCatalog.OakWood,        26.0f, new Vector3(0.72f, 0.95f, 0.72f), false),
                ("fixture_pantry_shelf_and_jars",  MaterialIdCatalog.WoodPlank,      28.0f, new Vector3(1.25f, 1.65f, 0.42f), true),
                ("fixture_woven_rug_and_hide_mat", MaterialIdCatalog.TacticalCloth,   4.5f, new Vector3(1.80f, 0.03f, 1.20f), false),
                ("fixture_root_cellar_trapdoor",   MaterialIdCatalog.WoodPlank,      20.0f, new Vector3(1.10f, 0.08f, 1.10f), true),
                ("fixture_oil_tallow_lamp",        MaterialIdCatalog.Bronze,          1.8f, new Vector3(0.22f, 0.34f, 0.22f), false),
                ("fixture_stair_railing_segment",  MaterialIdCatalog.WoodPlank,      15.0f, new Vector3(1.60f, 0.95f, 0.12f), true),
                ("fixture_mechanical_sawmill",     MaterialIdCatalog.OakWood,       115.0f, new Vector3(2.20f, 1.45f, 1.20f), true)
            };

            for (int i = 0; i < fixtures.Length; i++)
            {
                var fx = fixtures[i];
                registry.RegisterProduct(new PhysicalProductCard
                {
                    ModContentId = ModContentId.Create("stratocraft", fx.path),
                    Kind = ModContentKind.StructureElement,
                    DisplayNameKey = $"fixture.stratocraft.{fx.path}",
                    Capabilities = ProductCapabilityFlags.Solid |
                                   ProductCapabilityFlags.PlaceableInWorld |
                                   ProductCapabilityFlags.Pickupable |
                                   ProductCapabilityFlags.ObeysCoMTipping |
                                   ProductCapabilityFlags.ObeysSlopeSliding |
                                   ProductCapabilityFlags.BuildableInBlueprint |
                                   ProductCapabilityFlags.AllowsFastening,
                    TagMask = ModTagBits.StructuralWood,
                    BoundsMeters = fx.size,
                    MassKg = fx.massKg,
                    GravityScale = 1.0f,
                    BuoyancyRatio = fx.matId == MaterialIdCatalog.Steel || fx.matId == MaterialIdCatalog.Bronze ? 0.25f : 1.20f,
                    StaticFrictionMu = 0.72f,
                    DynamicFrictionMu = 0.56f,
                    Restitution = 0.05f,
                    Flammability = fx.matId == MaterialIdCatalog.Steel || fx.matId == MaterialIdCatalog.Bronze ? 0.0f : 0.70f,
                    MaterialId = fx.matId,
                    VanillaArchetypeId = 255,
                    MaxStackSize = 1,
                    SortOrder = 300 + i,
                    IsBuildableInBlueprint = true,
                    BlueprintTargetTab = BlueprintTabTarget.InteriorTab3,
                    BlueprintDrawMode = BlueprintDrawMode.SinglePoint,
                    Colliders = new[]
                    {
                        new CompoundColliderShape
                        {
                            Kind = CompoundColliderKind.OrientedBox,
                            PhysicsMaterialId = fx.matId,
                            LayerMaskFlags = 1,
                            LocalCenter = Vector3.Zero,
                            LocalRotation = Quaternion.Identity,
                            HalfExtentsOrRadius = fx.size * 0.5f
                        }
                    },
                    Sockets = BuildStandardSockets(twoHanded: fx.massKg >= 8f, hasNailAnchors: fx.wallFastened, isToolOrWeapon: false, fx.size)
                });
            }
        }

        private static void RegisterCoreRecipes(ModRegistry registry)
        {
            ModContentId oakLog = ModContentId.Create("stratocraft", "oak_log");
            ModContentId plank = ModContentId.Create("stratocraft", "wood_plank");
            ModContentId stick = ModContentId.Create("stratocraft", "natural_stick");
            ModContentId firewood = ModContentId.Create("stratocraft", "split_firewood");
            ModContentId fiber = ModContentId.Create("stratocraft", "plant_fiber");
            ModContentId leaf = ModContentId.Create("stratocraft", "leaf_pile");
            ModContentId clay = ModContentId.Create("stratocraft", "clay_lump");
            ModContentId sand = ModContentId.Create("stratocraft", "sand_mound");
            ModContentId stone = ModContentId.Create("stratocraft", "rough_stone_chunk");
            ModContentId flint = ModContentId.Create("stratocraft", "flint_stone");
            ModContentId hide = ModContentId.Create("stratocraft", "raw_hide_roll");
            ModContentId ironBar = ModContentId.Create("stratocraft", "wrought_iron_bar");
            ModContentId peg = ModContentId.Create("stratocraft", "wooden_peg");
            ModContentId nail = ModContentId.Create("stratocraft", "wrought_iron_nail");
            ModContentId charcoal = ModContentId.Create("stratocraft", "charcoal_chunk");
            ModContentId crushedOre = ModContentId.Create("stratocraft", "crushed_ore_gravel");
            ModContentId rawMeat = ModContentId.Create("stratocraft", "raw_meat_cut");

            // --- Sawhorse: 3-tier Plank Milling ---
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_riving"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[] { new RecipeIngredientAuthoring(oakLog, 1, ModTagBits.Log) },
                OutputItemId = plank,
                OutputCount = 2,
                RequiredToolTagMask = 1, // Adze / Wedge
                OptimalTempC = 20f,
                DurationSec = 2.0f,
                SortOrder = 1
            });
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_from_oak_log"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[] { new RecipeIngredientAuthoring(oakLog, 1, ModTagBits.Log) },
                OutputItemId = plank,
                OutputCount = 4,
                RequiredToolTagMask = 2, // Frame Hand Saw
                OptimalTempC = 20f,
                DurationSec = 1.5f,
                SortOrder = 2
            });
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_wood_plank_windmill_sawmill"),
                StationTag = "sawhorse",
                ProcessMode = RecipeProcessMode.ToolStrikes,
                Ingredients = new[] { new RecipeIngredientAuthoring(oakLog, 1, ModTagBits.Log) },
                OutputItemId = plank,
                OutputCount = 6,
                RequiredToolTagMask = 4, // Windmill Mechanical Sawmill
                OptimalTempC = 20f,
                DurationSec = 0.8f,
                SortOrder = 3
            });

            // --- Cloth Mat Core Recipes ---
            void RegCloth(string id, ModContentId output, ushort outCount, params RecipeIngredientAuthoring[] ings)
            {
                registry.RegisterRecipe(new RecipeDefinitionCard
                {
                    RecipeId = ModContentId.Create("stratocraft", id),
                    StationTag = "cloth_mat",
                    ProcessMode = RecipeProcessMode.InstantBind,
                    Ingredients = ings,
                    OutputItemId = output,
                    OutputCount = outCount,
                    DurationSec = 0.8f,
                    SortOrder = 20
                });
            }

            RegCloth("recipe_wooden_peg_from_wood_plank", peg, 8, new RecipeIngredientAuthoring(plank, 1, ModTagBits.TimberPlank));
            RegCloth("recipe_wooden_peg_from_flint_stick", peg, 4, new RecipeIngredientAuthoring(flint, 1), new RecipeIngredientAuthoring(stick, 1));
            RegCloth("recipe_stone_pickaxe", ModContentId.Create("stratocraft", "tool_primitive_pickaxe"), 1,
                new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "knapped_pickaxe_head"), 1),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_stone_axe", ModContentId.Create("stratocraft", "tool_primitive_axe"), 1,
                new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "knapped_axe_head"), 1),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_stone_hammer", ModContentId.Create("stratocraft", "tool_primitive_hammer"), 1,
                new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "knapped_hammer_head"), 1),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 2));
            RegCloth("recipe_stone_knife", ModContentId.Create("stratocraft", "tool_primitive_knife"), 1,
                new RecipeIngredientAuthoring(ModContentId.Create("stratocraft", "knapped_knife_blade"), 1),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_stone_adze", ModContentId.Create("stratocraft", "tool_adze"), 1,
                new RecipeIngredientAuthoring(flint, 1),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_clay_tuyere", ModContentId.Create("stratocraft", "clay_tuyere_pipe"), 1,
                new RecipeIngredientAuthoring(clay, 2),
                new RecipeIngredientAuthoring(sand, 1));
            RegCloth("recipe_clay_crucible", ModContentId.Create("stratocraft", "clay_crucible_pot"), 1,
                new RecipeIngredientAuthoring(clay, 3),
                new RecipeIngredientAuthoring(sand, 1));
            RegCloth("recipe_leather_bellows", ModContentId.Create("stratocraft", "leather_bellows"), 1,
                new RecipeIngredientAuthoring(hide, 2),
                new RecipeIngredientAuthoring(stick, 2),
                new RecipeIngredientAuthoring(fiber, 2));
            RegCloth("recipe_wooden_wheel", ModContentId.Create("stratocraft", "wooden_wheel"), 1,
                new RecipeIngredientAuthoring(firewood, 3),
                new RecipeIngredientAuthoring(fiber, 2));
            RegCloth("recipe_thatch_bundle", ModContentId.Create("stratocraft", "thatch_bundle"), 2,
                new RecipeIngredientAuthoring(leaf, 4),
                new RecipeIngredientAuthoring(stick, 1),
                new RecipeIngredientAuthoring(fiber, 2));
            RegCloth("recipe_wattle_panel", ModContentId.Create("stratocraft", "wattle_weave_panel"), 1,
                new RecipeIngredientAuthoring(stick, 4),
                new RecipeIngredientAuthoring(clay, 2),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_wrought_iron_nails", nail, 16,
                new RecipeIngredientAuthoring(ironBar, 1));
            RegCloth("recipe_frame_hand_saw", ModContentId.Create("stratocraft", "tool_hand_saw"), 1,
                new RecipeIngredientAuthoring(ironBar, 1),
                new RecipeIngredientAuthoring(stick, 2),
                new RecipeIngredientAuthoring(fiber, 1));
            RegCloth("recipe_mortar_trough_kit", ModContentId.Create("stratocraft", "station_mortar_trough"), 1,
                new RecipeIngredientAuthoring(firewood, 2),
                new RecipeIngredientAuthoring(clay, 1),
                new RecipeIngredientAuthoring(fiber, 2));
            RegCloth("recipe_sawhorse_kit", ModContentId.Create("stratocraft", "station_sawhorse_bench"), 1,
                new RecipeIngredientAuthoring(firewood, 3),
                new RecipeIngredientAuthoring(stick, 2),
                new RecipeIngredientAuthoring(fiber, 2));

            // --- Sawhorse: 19 Interior Fixture Recipes (with real fasteners: Nails / Dowels + Hammer/Axe) ---
            void RegFixture(string id, string fixturePath, ushort logs, ushort planks, ushort sticks, ushort fibers, ushort fasteners, int sortOrder)
            {
                var ings = new List<RecipeIngredientAuthoring>(5);
                if (logs > 0) ings.Add(new RecipeIngredientAuthoring(oakLog, logs, ModTagBits.Log));
                if (planks > 0) ings.Add(new RecipeIngredientAuthoring(plank, planks, ModTagBits.TimberPlank));
                if (sticks > 0) ings.Add(new RecipeIngredientAuthoring(stick, sticks));
                if (fibers > 0) ings.Add(new RecipeIngredientAuthoring(fiber, fibers));
                if (fasteners > 0) ings.Add(new RecipeIngredientAuthoring(peg, fasteners, ModTagBits.Fastener));
                registry.RegisterRecipe(new RecipeDefinitionCard
                {
                    RecipeId = ModContentId.Create("stratocraft", id),
                    StationTag = "sawhorse",
                    ProcessMode = RecipeProcessMode.ToolStrikes,
                    Ingredients = ings.ToArray(),
                    OutputItemId = ModContentId.Create("stratocraft", fixturePath),
                    OutputCount = 1,
                    RequiredToolTagMask = 1, // Hammer / Axe
                    OptimalTempC = 20f,
                    DurationSec = 1.5f,
                    SortOrder = sortOrder
                });
            }

            RegFixture("recipe_fixture_hinged_wood_door", "fixture_hinged_wood_door", 0, 4, 2, 2, 4, 101);
            RegFixture("recipe_fixture_window_shutter", "fixture_window_shutter", 0, 2, 1, 1, 2, 102);
            RegFixture("recipe_fixture_bed_frame", "fixture_bed_frame", 0, 4, 2, 4, 4, 103);
            RegFixture("recipe_fixture_storage_chest", "fixture_storage_chest", 0, 6, 0, 2, 6, 104);
            RegFixture("recipe_fixture_table_and_bench", "fixture_table_and_bench", 1, 3, 2, 0, 4, 105);
            RegFixture("recipe_fixture_wall_torch_sconce", "fixture_wall_torch_sconce", 0, 0, 3, 1, 1, 106);
            RegFixture("recipe_fixture_weapon_rack", "fixture_weapon_rack", 0, 2, 2, 0, 2, 107);
            RegFixture("recipe_fixture_wooden_pulley_wheel", "fixture_wooden_pulley_wheel", 1, 0, 2, 2, 2, 108);
            RegFixture("recipe_fixture_stair_flight_kit", "fixture_stair_flight_kit", 0, 6, 2, 2, 8, 109);
            RegFixture("recipe_fixture_mortar_mixing_trough", "fixture_mortar_mixing_trough", 1, 3, 2, 1, 4, 110);
            RegFixture("recipe_fixture_firewood_drying_rack", "fixture_firewood_drying_rack", 0, 2, 4, 1, 2, 111);
            RegFixture("recipe_fixture_hearth_pot_and_drying_pole", "fixture_hearth_pot_and_drying_pole", 0, 0, 3, 2, 2, 112);
            RegFixture("recipe_fixture_rain_water_barrel", "fixture_rain_water_barrel", 0, 5, 2, 2, 4, 113);
            RegFixture("recipe_fixture_pantry_shelf_and_jars", "fixture_pantry_shelf_and_jars", 0, 3, 2, 1, 4, 114);
            RegFixture("recipe_fixture_woven_rug_and_hide_mat", "fixture_woven_rug_and_hide_mat", 0, 0, 0, 6, 0, 115);
            RegFixture("recipe_fixture_root_cellar_trapdoor", "fixture_root_cellar_trapdoor", 0, 4, 2, 2, 4, 116);
            RegFixture("recipe_fixture_oil_tallow_lamp", "fixture_oil_tallow_lamp", 0, 0, 1, 2, 0, 117);
            RegFixture("recipe_fixture_stair_railing_segment", "fixture_stair_railing_segment", 0, 2, 4, 0, 4, 118);
            RegFixture("recipe_fixture_mechanical_sawmill", "fixture_mechanical_sawmill", 2, 6, 4, 4, 8, 119);

            // --- Mortar Trough, Bloomery, Campfire ---
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_cob_mortar_mix"),
                StationTag = "mortar_trough",
                ProcessMode = RecipeProcessMode.TimeDry,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(clay, 2),
                    new RecipeIngredientAuthoring(sand, 1),
                    new RecipeIngredientAuthoring(fiber, 1)
                },
                OutputItemId = ModContentId.Create("stratocraft", "cob_mortar"),
                OutputCount = 4,
                DurationSec = 4.0f,
                SortOrder = 200
            });
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_bloomery_iron_bloom"),
                StationTag = "bloomery",
                ProcessMode = RecipeProcessMode.ThermalCurve,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(crushedOre, 4),
                    new RecipeIngredientAuthoring(charcoal, 6)
                },
                OutputItemId = ModContentId.Create("stratocraft", "iron_bloom_sponge"),
                OutputCount = 1,
                OptimalTempC = 1250f,
                DurationSec = 45.0f,
                SortOrder = 210
            });
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_campfire_cooked_meat"),
                StationTag = "campfire",
                ProcessMode = RecipeProcessMode.ThermalCurve,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(rawMeat, 1)
                },
                OutputItemId = ModContentId.Create("stratocraft", "cooked_meat_cut"),
                OutputCount = 1,
                OptimalTempC = 220f,
                DurationSec = 12.0f,
                SortOrder = 220
            });
            registry.RegisterRecipe(new RecipeDefinitionCard
            {
                RecipeId = ModContentId.Create("stratocraft", "recipe_stone_campfire_ring"),
                StationTag = "campfire",
                ProcessMode = RecipeProcessMode.InstantBind,
                Ingredients = new[]
                {
                    new RecipeIngredientAuthoring(stone, 4, ModTagBits.Stone),
                    new RecipeIngredientAuthoring(stick, 3)
                },
                OutputItemId = ModContentId.Create("stratocraft", "station_campfire"),
                OutputCount = 1,
                DurationSec = 1.0f,
                SortOrder = 221
            });
        }

        private static ushort ResolveVanillaMaxStackSize(byte archetypeId)
        {
            return archetypeId switch
            {
                0 => 1,
                1 => 24,
                2 => 8,
                3 => 24,
                4 => 32,
                5 => 4,
                6 => 24,
                7 => 16,
                8 => 8,
                9 => 12,
                10 => 12,
                11 => 12,
                12 => 8,
                13 => 8,
                14 => 16,
                15 => 8,
                16 => 16,
                17 => 16,
                18 => 16,
                19 => 24,
                20 => 8,
                21 => 24,
                22 => 8,
                23 => 8,
                24 => 4,
                25 => 4,
                26 => 1,
                27 => 4,
                28 => 6,
                29 => 24,
                30 => 1,
                31 => 8,
                32 => 24,
                33 => 24,
                >= 34 and <= 44 => 1,
                45 => 16,
                46 => 16,
                47 => 16,
                48 => 16,
                >= 49 and <= 55 => 1,
                56 => 8,
                57 => 4,
                58 => 1,
                59 => 1,
                60 => 1,
                61 => 4,
                62 => 1,
                63 => 128,
                64 => 256,
                65 => 256,
                66 => 1,
                67 => 4,
                68 => 4,
                69 => 1,
                70 => 1,
                71 => 1,
                72 => 1,
                73 => 1,
                74 => 1,
                75 => 6,
                76 => 1,
                77 => 1,
                78 => 1,
                79 => 1,
                80 => 4,
                81 => 1,
                82 => 2,
                83 => 1,
                84 => 1,
                85 => 1,
                86 => 1,
                87 => 1,
                88 => 6,
                89 => 1,
                90 => 1,
                91 => 1,
                92 => 1,
                93 => 2,
                94 => 1,
                95 => 1,
                _ => 16
            };
        }

        private static bool IsToolOrWeaponArchetype(byte archetypeId)
        {
            return (archetypeId >= 34 && archetypeId <= 37) ||
                   (archetypeId >= 53 && archetypeId <= 55) ||
                   (archetypeId >= 69 && archetypeId <= 71) ||
                   archetypeId == 84 ||
                   archetypeId == 85 ||
                   (archetypeId >= 91 && archetypeId <= 93) ||
                   archetypeId == 95;
        }

        private static readonly (byte ArchetypeId, string Path, byte MaterialId, float MassKg, Vector3 BoundsM, float BuoyancyRatio, ulong TagMask)[] s_RemainingArchetypeSpecs =
        {
            (0,  "architectural_block",                  MaterialIdCatalog.StoneBrick,           24.00f, new Vector3(0.50f, 0.50f, 0.50f), 0.25f, ModTagBits.Stone | ModTagBits.WallElement),
            (1,  "natural_stick",                        MaterialIdCatalog.OakWood,               0.35f, new Vector3(0.05f, 0.05f, 0.85f), 1.45f, ModTagBits.StructuralWood),
            (2,  "split_firewood",                       MaterialIdCatalog.OakWood,               1.20f, new Vector3(0.10f, 0.09f, 0.50f), 1.35f, ModTagBits.StructuralWood),
            (3,  "leaf_pile",                            MaterialIdCatalog.ThatchTile,            0.25f, new Vector3(0.45f, 0.14f, 0.45f), 1.60f, ModTagBits.Thatch),
            (4,  "plant_fiber",                          MaterialIdCatalog.ThatchTile,            0.15f, new Vector3(0.18f, 0.06f, 0.28f), 1.40f, ModTagBits.Fastener),
            (6,  "flint_stone",                          MaterialIdCatalog.Basalt,                0.45f, new Vector3(0.12f, 0.08f, 0.14f), 0.30f, ModTagBits.Stone),
            (7,  "quartz_crystal_cluster",               MaterialIdCatalog.QuartzGem,             0.85f, new Vector3(0.16f, 0.22f, 0.16f), 0.32f, ModTagBits.Stone),
            (8,  "ore_bearing_rock",                     MaterialIdCatalog.IronOre,               2.50f, new Vector3(0.22f, 0.18f, 0.22f), 0.20f, ModTagBits.Stone),
            (9,  "dirt_clod",                            MaterialIdCatalog.Dirt,                  1.50f, new Vector3(0.20f, 0.16f, 0.20f), 0.55f, ModTagBits.None),
            (10, "sand_mound",                           MaterialIdCatalog.Sand,                  1.50f, new Vector3(0.26f, 0.12f, 0.26f), 0.45f, ModTagBits.None),
            (11, "clay_lump",                            MaterialIdCatalog.Clay,                  1.25f, new Vector3(0.20f, 0.14f, 0.20f), 0.50f, ModTagBits.Mortar),
            (12, "knapped_axe_head",                     MaterialIdCatalog.Basalt,                0.95f, new Vector3(0.06f, 0.14f, 0.20f), 0.30f, ModTagBits.Stone),
            (13, "knapped_pickaxe_head",                 MaterialIdCatalog.Basalt,                1.05f, new Vector3(0.05f, 0.10f, 0.28f), 0.30f, ModTagBits.Stone),
            (14, "knapped_knife_blade",                  MaterialIdCatalog.Basalt,                0.35f, new Vector3(0.03f, 0.05f, 0.22f), 0.30f, ModTagBits.Stone),
            (15, "knapped_hammer_head",                  MaterialIdCatalog.Basalt,                1.25f, new Vector3(0.10f, 0.10f, 0.16f), 0.30f, ModTagBits.Stone),
            (16, "raw_meat_cut",                         MaterialIdCatalog.Clay,                  0.65f, new Vector3(0.16f, 0.06f, 0.22f), 0.92f, ModTagBits.None),
            (17, "cooked_meat_cut",                      MaterialIdCatalog.OakWood,               0.55f, new Vector3(0.15f, 0.06f, 0.21f), 0.95f, ModTagBits.None),
            (18, "burnt_charred_meat",                   MaterialIdCatalog.Coal,                  0.40f, new Vector3(0.14f, 0.05f, 0.19f), 1.05f, ModTagBits.None),
            (19, "wild_berry_cluster",                   MaterialIdCatalog.QuartzGem,             0.18f, new Vector3(0.12f, 0.09f, 0.12f), 1.02f, ModTagBits.None),
            (20, "raw_hide_roll",                        MaterialIdCatalog.LeatherPadding,        1.40f, new Vector3(0.16f, 0.16f, 0.42f), 1.15f, ModTagBits.None),
            (21, "charcoal_chunk",                       MaterialIdCatalog.Coal,                  0.45f, new Vector3(0.14f, 0.10f, 0.16f), 1.25f, ModTagBits.None),
            (22, "roasted_cracked_ore",                  MaterialIdCatalog.CopperOre,             1.85f, new Vector3(0.18f, 0.14f, 0.18f), 0.22f, ModTagBits.Stone),
            (23, "crushed_ore_gravel",                   MaterialIdCatalog.CrushedLimeAggregate,  2.50f, new Vector3(0.20f, 0.10f, 0.20f), 0.25f, ModTagBits.Stone),
            (24, "clay_tuyere_pipe",                     MaterialIdCatalog.FiredClayBrick,        2.60f, new Vector3(0.14f, 0.14f, 0.52f), 0.45f, ModTagBits.Mortar),
            (25, "clay_crucible_pot",                    MaterialIdCatalog.FiredClayBrick,        2.20f, new Vector3(0.22f, 0.24f, 0.22f), 0.55f, ModTagBits.Mortar),
            (26, "leather_bellows",                      MaterialIdCatalog.LeatherPadding,        3.40f, new Vector3(0.32f, 0.18f, 0.48f), 1.10f, ModTagBits.None),
            (27, "iron_bloom_sponge",                    MaterialIdCatalog.IronOre,               4.80f, new Vector3(0.24f, 0.18f, 0.24f), 0.14f, ModTagBits.None),
            (28, "wrought_iron_bar",                     MaterialIdCatalog.Steel,                 3.20f, new Vector3(0.08f, 0.05f, 0.34f), 0.13f, ModTagBits.None),
            (29, "slag_glass_shard",                     MaterialIdCatalog.NaturalObsidian,       0.55f, new Vector3(0.12f, 0.08f, 0.14f), 0.38f, ModTagBits.Stone),
            (30, "wooden_wheel",                         MaterialIdCatalog.OakWood,               7.50f, new Vector3(0.76f, 0.14f, 0.76f), 1.38f, ModTagBits.StructuralWood),
            (31, "metal_ingot_bar",                      MaterialIdCatalog.Bronze,                2.90f, new Vector3(0.08f, 0.05f, 0.32f), 0.12f, ModTagBits.None),
            (32, "wild_bush_foliage",                    MaterialIdCatalog.Grass,                 0.50f, new Vector3(0.42f, 0.42f, 0.42f), 1.45f, ModTagBits.Thatch),
            (33, "wild_bush_bare_roots",                 MaterialIdCatalog.OakWood,               0.35f, new Vector3(0.34f, 0.24f, 0.34f), 1.30f, ModTagBits.StructuralWood),
            (34, "tool_primitive_axe",                   MaterialIdCatalog.OakWood,               1.90f, new Vector3(0.12f, 0.72f, 0.24f), 0.85f, ModTagBits.StructuralWood),
            (35, "tool_primitive_pickaxe",               MaterialIdCatalog.OakWood,               2.20f, new Vector3(0.12f, 0.76f, 0.34f), 0.80f, ModTagBits.StructuralWood),
            (36, "tool_primitive_knife",                 MaterialIdCatalog.OakWood,               0.48f, new Vector3(0.05f, 0.32f, 0.08f), 0.90f, ModTagBits.StructuralWood),
            (37, "tool_primitive_hammer",                MaterialIdCatalog.OakWood,               1.95f, new Vector3(0.14f, 0.46f, 0.18f), 0.78f, ModTagBits.StructuralWood),
            (38, "weather_barometer",                    MaterialIdCatalog.Bronze,                1.10f, new Vector3(0.18f, 0.18f, 0.08f), 0.35f, ModTagBits.None),
            (39, "weather_thermometer",                  MaterialIdCatalog.Bronze,                0.60f, new Vector3(0.08f, 0.28f, 0.05f), 0.45f, ModTagBits.None),
            (40, "weather_hygrometer",                   MaterialIdCatalog.Bronze,                0.75f, new Vector3(0.16f, 0.16f, 0.07f), 0.45f, ModTagBits.None),
            (41, "weather_anemometer",                   MaterialIdCatalog.Steel,                 1.45f, new Vector3(0.28f, 0.42f, 0.28f), 0.30f, ModTagBits.None),
            (42, "weather_rain_gauge",                   MaterialIdCatalog.CopperOre,             0.85f, new Vector3(0.16f, 0.32f, 0.16f), 0.65f, ModTagBits.None),
            (43, "metal_lightning_rod",                  MaterialIdCatalog.Steel,                 4.50f, new Vector3(0.10f, 1.40f, 0.10f), 0.14f, ModTagBits.None),
            (44, "windmill_sail_panel",                  MaterialIdCatalog.TacticalCloth,         6.20f, new Vector3(0.80f, 0.08f, 2.10f), 1.45f, ModTagBits.StructuralWood),
            (45, "wild_grain_bundle",                    MaterialIdCatalog.ThatchTile,            0.75f, new Vector3(0.22f, 0.18f, 0.55f), 1.50f, ModTagBits.Thatch),
            (46, "milled_flour",                         MaterialIdCatalog.TacticalCloth,         1.00f, new Vector3(0.20f, 0.24f, 0.20f), 1.05f, ModTagBits.None),
            (47, "crushed_ore_powder",                   MaterialIdCatalog.IronOre,               1.20f, new Vector3(0.18f, 0.10f, 0.18f), 0.30f, ModTagBits.None),
            (48, "crushed_flux_powder",                  MaterialIdCatalog.Limestone,             1.00f, new Vector3(0.18f, 0.10f, 0.18f), 0.45f, ModTagBits.None),
            (49, "woven_cloth_tunic",                    MaterialIdCatalog.TacticalCloth,         1.30f, new Vector3(0.48f, 0.58f, 0.24f), 1.25f, ModTagBits.None),
            (50, "oiled_leather_windbreaker",            MaterialIdCatalog.LeatherPadding,        2.10f, new Vector3(0.50f, 0.62f, 0.26f), 1.15f, ModTagBits.None),
            (51, "heavy_fur_winter_parka",               MaterialIdCatalog.CreatureFurAsh,        3.10f, new Vector3(0.54f, 0.68f, 0.30f), 1.20f, ModTagBits.None),
            (52, "fur_lined_winter_boots",               MaterialIdCatalog.CreatureFurAsh,        1.40f, new Vector3(0.28f, 0.26f, 0.32f), 1.10f, ModTagBits.None),
            (53, "tool_hand_saw",                        MaterialIdCatalog.Steel,                 1.25f, new Vector3(0.05f, 0.18f, 0.62f), 0.40f, ModTagBits.None),
            (54, "tool_adze",                            MaterialIdCatalog.Steel,                 1.55f, new Vector3(0.14f, 0.64f, 0.22f), 0.65f, ModTagBits.None),
            (55, "tool_trowel",                          MaterialIdCatalog.Steel,                 0.55f, new Vector3(0.11f, 0.08f, 0.28f), 0.35f, ModTagBits.None),
            (56, "wooden_wedge_stake",                   MaterialIdCatalog.OakWood,               1.10f, new Vector3(0.08f, 0.42f, 0.08f), 1.35f, ModTagBits.StructuralWood),
            (58, "lime_paste_bucket",                    MaterialIdCatalog.LimeWashPlaster,      14.00f, new Vector3(0.32f, 0.34f, 0.32f), 0.72f, ModTagBits.Mortar),
            (60, "wattle_weave_panel",                   MaterialIdCatalog.WattleDaubPanelBlock, 10.00f, new Vector3(0.12f, 1.40f, 1.80f), 1.28f, ModTagBits.WallElement | ModTagBits.StructuralWood),
            (62, "carpentry_kit_crate",                  MaterialIdCatalog.WoodPlank,            12.00f, new Vector3(0.60f, 0.45f, 0.60f), 1.30f, ModTagBits.StructuralWood),
            (65, "bent_iron_nail_pin",                   MaterialIdCatalog.Steel,                 0.04f, new Vector3(0.02f, 0.02f, 0.09f), 0.12f, ModTagBits.Fastener),

            // --- Faz R1: Tum 66..95 Fiziksel Esya Arketip Kartlari (89 = oak_log RegisterCoreCards icinde kayitlidir) ---
            (66, "ashlar_block",                         MaterialIdCatalog.CutAshlarStone,       36.00f, new Vector3(0.50f, 0.25f, 0.25f), 0.22f, ModTagBits.Stone | ModTagBits.WallElement),
            (67, "fired_brick",                          MaterialIdCatalog.FiredClayBrick,        3.20f, new Vector3(0.24f, 0.07f, 0.115f), 0.35f, ModTagBits.Stone | ModTagBits.WallElement),
            (68, "roof_tile",                            MaterialIdCatalog.RoofClayTile,          3.20f, new Vector3(0.26f, 0.04f, 0.40f), 0.38f, ModTagBits.RoofCovering),
            (69, "tool_mason_chisel",                    MaterialIdCatalog.Steel,                 0.90f, new Vector3(0.04f, 0.04f, 0.24f), 0.15f, ModTagBits.None),
            (70, "tool_chalk_line",                      MaterialIdCatalog.OakWood,               0.60f, new Vector3(0.10f, 0.08f, 0.14f), 0.95f, ModTagBits.None),
            (71, "tool_plumb_and_level",                 MaterialIdCatalog.TreatedTimberBeam,     0.80f, new Vector3(0.06f, 0.18f, 0.65f), 1.10f, ModTagBits.StructuralWood),
            (72, "mortar_bucket",                        MaterialIdCatalog.LimeWashPlaster,      20.00f, new Vector3(0.34f, 0.36f, 0.34f), 0.42f, ModTagBits.Mortar),
            (73, "rammed_earth_mix_bucket",              MaterialIdCatalog.RammedEarthCompacted, 22.00f, new Vector3(0.34f, 0.36f, 0.34f), 0.40f, ModTagBits.Mortar),
            (74, "wooden_arch_centering",                MaterialIdCatalog.FormworkTimberBoard,  35.00f, new Vector3(1.40f, 0.75f, 0.36f), 1.20f, ModTagBits.StructuralWood),
            (75, "floor_joist_iron_strap",               MaterialIdCatalog.IronTieBeamBlock,      2.20f, new Vector3(0.08f, 0.06f, 0.48f), 0.14f, ModTagBits.Fastener),
            (76, "portland_cement_bag",                  MaterialIdCatalog.TacticalCloth,        25.00f, new Vector3(0.42f, 0.16f, 0.62f), 0.45f, ModTagBits.Mortar),
            (77, "fresh_concrete_bucket",                MaterialIdCatalog.WetPortlandConcrete,  22.00f, new Vector3(0.34f, 0.36f, 0.34f), 0.38f, ModTagBits.Mortar),
            (78, "steel_rebar_bundle",                   MaterialIdCatalog.SteelRebarMesh,       38.00f, new Vector3(0.26f, 0.18f, 2.20f), 0.13f, ModTagBits.None),
            (79, "timber_wedge_shoring_prop",            MaterialIdCatalog.OakWood,              20.00f, new Vector3(0.22f, 2.40f, 0.22f), 1.25f, ModTagBits.StructuralWood),
            (80, "steel_anchor_bolt_set",                MaterialIdCatalog.Steel,                 3.50f, new Vector3(0.18f, 0.12f, 0.28f), 0.13f, ModTagBits.Fastener),
            (81, "steel_h_beam_column",                  MaterialIdCatalog.StructuralSteelHBeam,140.00f, new Vector3(0.24f, 3.00f, 0.24f), 0.13f, ModTagBits.WallElement),
            (82, "steel_guy_wire_brace",                 MaterialIdCatalog.Steel,                 8.00f, new Vector3(0.28f, 0.10f, 0.38f), 0.15f, ModTagBits.Fastener),
            (83, "steel_x_brace_and_deck",               MaterialIdCatalog.CorrugatedSteelDeck,  55.00f, new Vector3(0.90f, 0.12f, 2.20f), 0.14f, ModTagBits.FloorElement),
            (84, "iron_tamping_rod",                     MaterialIdCatalog.Steel,                 4.20f, new Vector3(0.18f, 1.35f, 0.06f), 0.14f, ModTagBits.None),
            (85, "blacksmith_box_spanner_and_drift_pin", MaterialIdCatalog.Steel,                 3.20f, new Vector3(0.12f, 0.06f, 0.48f), 0.14f, ModTagBits.None),
            (86, "timber_formwork_board",                MaterialIdCatalog.FormworkTimberBoard,  16.00f, new Vector3(0.08f, 0.60f, 1.80f), 1.28f, ModTagBits.StructuralWood),
            (87, "sliding_earth_formwork",               MaterialIdCatalog.FormworkTimberBoard,  38.00f, new Vector3(0.52f, 0.65f, 1.80f), 1.18f, ModTagBits.StructuralWood),
            (88, "cement_clinker_nodule",                MaterialIdCatalog.Basalt,                3.00f, new Vector3(0.20f, 0.16f, 0.22f), 0.30f, ModTagBits.Stone),
            (90, "heavy_site_rig_kit",                   MaterialIdCatalog.TreatedTimberBeam,    65.00f, new Vector3(1.20f, 0.65f, 2.00f), 1.15f, ModTagBits.StructuralWood),
            (91, "wooden_formwork_mallet",               MaterialIdCatalog.OakWood,               2.40f, new Vector3(0.16f, 0.52f, 0.22f), 1.25f, ModTagBits.StructuralWood),
            (92, "resonance_compaction_staff",           MaterialIdCatalog.QuartzGem,             4.80f, new Vector3(0.16f, 1.48f, 0.16f), 0.45f, ModTagBits.None),
            (93, "quarry_feather_and_wedges",            MaterialIdCatalog.Steel,                 2.80f, new Vector3(0.14f, 0.08f, 0.24f), 0.14f, ModTagBits.None),
            (94, "brick_hod_carrier",                    MaterialIdCatalog.OakWood,               3.50f, new Vector3(0.38f, 1.25f, 0.42f), 1.22f, ModTagBits.StructuralWood),
            (95, "hauler_carry_hook",                    MaterialIdCatalog.Steel,                 2.60f, new Vector3(0.28f, 0.12f, 0.95f), 0.25f, ModTagBits.None)
        };

        private static readonly (string Path, byte MaterialId, float MassKg, ushort MaxStack, Vector3 BoundsM, bool IsToolOrWeapon)[] s_CompleteExtraItemCards =
        {
            ("weapon_sword",                        MaterialIdCatalog.Steel,                 1.40f,  1, new Vector3(0.14f, 0.04f, 0.95f), true),
            ("tool_pickaxe",                        MaterialIdCatalog.Steel,                 2.20f,  1, new Vector3(0.42f, 0.08f, 0.82f), true),
            ("tool_axe",                            MaterialIdCatalog.Steel,                 1.90f,  1, new Vector3(0.24f, 0.06f, 0.78f), true),
            ("tool_micro_chisel",                   MaterialIdCatalog.Steel,                 0.40f,  1, new Vector3(0.03f, 0.03f, 0.18f), true),
            ("tool_fluid_flask",                    MaterialIdCatalog.LeatherPadding,        0.30f,  4, new Vector3(0.14f, 0.22f, 0.09f), false),
            ("tool_fluid_bucket",                   MaterialIdCatalog.OakWood,               2.00f,  2, new Vector3(0.32f, 0.34f, 0.32f), false),
            ("tool_fluid_cauldron",                 MaterialIdCatalog.Steel,                 8.00f,  1, new Vector3(0.54f, 0.42f, 0.54f), false),
            ("armor_helmet",                        MaterialIdCatalog.Steel,                 2.50f,  1, new Vector3(0.26f, 0.28f, 0.28f), false),
            ("armor_chestplate",                    MaterialIdCatalog.Steel,                11.00f,  1, new Vector3(0.52f, 0.58f, 0.30f), false),
            ("armor_vambrace",                      MaterialIdCatalog.Steel,                 2.20f,  1, new Vector3(0.22f, 0.16f, 0.34f), false),
            ("armor_greaves",                       MaterialIdCatalog.Steel,                 4.50f,  1, new Vector3(0.34f, 0.48f, 0.26f), false),
            ("potion_health",                       MaterialIdCatalog.RubyGem,               0.25f,  8, new Vector3(0.08f, 0.16f, 0.08f), false),
            ("potion_stamina",                      MaterialIdCatalog.EmeraldGem,            0.25f,  8, new Vector3(0.08f, 0.16f, 0.08f), false),
            ("medical_bandage",                     MaterialIdCatalog.TacticalCloth,         0.10f, 12, new Vector3(0.10f, 0.08f, 0.10f), false),
            ("food_clean_water",                    MaterialIdCatalog.QuartzGem,             0.80f,  8, new Vector3(0.10f, 0.22f, 0.10f), false),
            ("weapon_katana",                       MaterialIdCatalog.Steel,                 1.30f,  1, new Vector3(0.10f, 0.04f, 1.02f), true),
            ("weapon_greatsword",                   MaterialIdCatalog.Steel,                 3.20f,  1, new Vector3(0.28f, 0.05f, 1.48f), true),
            ("weapon_rapier",                       MaterialIdCatalog.Steel,                 1.10f,  1, new Vector3(0.14f, 0.12f, 1.08f), true),
            ("scroll_martial_stance",               MaterialIdCatalog.TacticalCloth,         0.15f,  4, new Vector3(0.06f, 0.06f, 0.28f), false),
            ("tool_shovel",                         MaterialIdCatalog.Steel,                 2.00f,  1, new Vector3(0.24f, 0.08f, 1.15f), true),
            ("tool_earth_tamper",                   MaterialIdCatalog.OakWood,               6.50f,  1, new Vector3(0.26f, 1.18f, 0.26f), true),
            ("timber_beam",                         MaterialIdCatalog.TreatedTimberBeam,    50.00f,  1, new Vector3(0.24f, 0.24f, 2.80f), false),
            ("grooved_timber_post",                 MaterialIdCatalog.GroovedLogTimber,     55.00f,  1, new Vector3(0.28f, 3.00f, 0.28f), false),
            ("temporary_wood_brace",                MaterialIdCatalog.WoodPlank,            14.00f,  1, new Vector3(0.16f, 0.12f, 1.90f), false),
            ("wood_shingle",                        MaterialIdCatalog.TimberShingleRoof,     0.60f, 16, new Vector3(0.18f, 0.025f, 0.42f), false),
            ("adobe_brick",                         MaterialIdCatalog.AdobeBrickBlock,       5.00f,  2, new Vector3(0.30f, 0.10f, 0.15f), false),
            ("chinking_moss_clay",                  MaterialIdCatalog.StrawChinkingBundle,   3.50f,  6, new Vector3(0.24f, 0.14f, 0.30f), false),
            ("limestone_chunk",                     MaterialIdCatalog.Limestone,             6.50f,  4, new Vector3(0.32f, 0.24f, 0.32f), false),
            ("quicklime_powder",                    MaterialIdCatalog.Limestone,            25.00f,  1, new Vector3(0.40f, 0.16f, 0.58f), false),
            ("slaked_lime_paste",                   MaterialIdCatalog.LimeWashPlaster,      14.00f,  1, new Vector3(0.32f, 0.34f, 0.32f), false),
            ("iron_hardware",                       MaterialIdCatalog.Steel,                 0.80f, 12, new Vector3(0.14f, 0.06f, 0.22f), false),
            ("glass_pane",                          MaterialIdCatalog.LeadedGlassPane,       6.00f,  1, new Vector3(0.85f, 0.85f, 0.04f), false),
            ("rope_and_pulley",                     MaterialIdCatalog.OakWood,               4.50f,  2, new Vector3(0.26f, 0.16f, 0.34f), false),
            ("modular_scaffolding_kit",             MaterialIdCatalog.TreatedTimberBeam,    65.00f,  1, new Vector3(1.90f, 2.00f, 1.90f), false),
            ("pulley_crane_kit",                    MaterialIdCatalog.TreatedTimberBeam,   140.00f,  1, new Vector3(1.40f, 2.80f, 1.40f), false),
            ("door_kit",                            MaterialIdCatalog.WoodPlank,            22.00f,  1, new Vector3(0.95f, 2.05f, 0.08f), false),
            ("window_kit",                          MaterialIdCatalog.WoodPlank,            12.00f,  1, new Vector3(0.92f, 0.92f, 0.08f), false),
            ("interior_furniture_kit",              MaterialIdCatalog.WoodPlank,            28.00f,  1, new Vector3(0.85f, 0.65f, 0.85f), false),
            ("simple_wooden_ladder",                MaterialIdCatalog.OakWood,              18.00f,  1, new Vector3(0.56f, 3.40f, 0.12f), false),
            ("belted_work_lantern",                 MaterialIdCatalog.Bronze,                1.10f,  1, new Vector3(0.14f, 0.26f, 0.14f), false),
            ("tripod_site_floodlight",              MaterialIdCatalog.Bronze,                8.50f,  1, new Vector3(0.65f, 1.65f, 0.65f), false),
            ("pozzolana_volcanic_ash",              MaterialIdCatalog.FiredClayBrick,        1.20f, 12, new Vector3(0.22f, 0.12f, 0.22f), false),
            ("crushed_gravel_aggregate",            MaterialIdCatalog.CrushedLimeAggregate,  2.50f,  8, new Vector3(0.26f, 0.14f, 0.26f), false),
            ("grobeton_leveling_bucket",            MaterialIdCatalog.WetPortlandConcrete,  22.00f,  1, new Vector3(0.34f, 0.36f, 0.34f), false),
            ("roman_pozzolana_concrete_bucket",     MaterialIdCatalog.LimeMortarStoneWall,  21.00f,  1, new Vector3(0.34f, 0.36f, 0.34f), false),
            ("hydraulic_resonance_concrete_bucket", MaterialIdCatalog.CuredReinforcedConcrete, 23.00f, 1, new Vector3(0.34f, 0.36f, 0.34f), false),
            ("iron_screw_jack_prop",                MaterialIdCatalog.Steel,                26.00f,  1, new Vector3(0.24f, 2.40f, 0.24f), false),
            ("log_and_steel_cart",                  MaterialIdCatalog.TreatedTimberBeam,    45.00f,  1, new Vector3(1.25f, 0.85f, 2.40f), false),
            ("site_tarpaulin_shed",                 MaterialIdCatalog.TacticalCloth,        14.00f,  1, new Vector3(2.40f, 2.10f, 2.40f), false),
            ("straw_shipping_crate",                MaterialIdCatalog.ThatchTile,            4.00f,  1, new Vector3(0.62f, 0.44f, 0.48f), false),
            ("hand_quern_stone",                    MaterialIdCatalog.Stone,                32.00f,  1, new Vector3(0.58f, 0.42f, 0.58f), false),
            ("concrete_mixing_trough",              MaterialIdCatalog.OakWood,              42.00f,  1, new Vector3(1.35f, 0.58f, 0.82f), false),
            ("mortar_slaking_trough",               MaterialIdCatalog.OakWood,              38.00f,  1, new Vector3(1.25f, 0.55f, 0.76f), false),
            ("site_brazier",                        MaterialIdCatalog.Steel,                18.00f,  1, new Vector3(0.52f, 0.78f, 0.52f), false),
            ("waterwheel_assembly",                 MaterialIdCatalog.OakWood,             120.00f,  1, new Vector3(0.65f, 2.80f, 2.80f), false),
            ("mechanical_auto_bellows",             MaterialIdCatalog.LeatherPadding,       24.00f,  1, new Vector3(0.62f, 0.55f, 0.95f), false),
            ("continuous_paddle_mixer",             MaterialIdCatalog.Steel,                48.00f,  1, new Vector3(1.30f, 0.72f, 0.80f), false)
        };

        private static void RegisterCompleteInventoryItemCards(ModRegistry registry)
        {
            for (int i = 0; i < s_CompleteExtraItemCards.Length; i++)
            {
                var item = s_CompleteExtraItemCards[i];
                Vector3 half = item.BoundsM * 0.5f;
                bool twoHanded = item.MassKg >= 3.0f || item.BoundsM.Z >= 0.90f || item.BoundsM.Y >= 0.75f;
                registry.RegisterProduct(new PhysicalProductCard
                {
                    ModContentId = ModContentId.Create(ModContentId.DefaultNamespace, item.Path),
                    Kind = ModContentKind.ItemOrBlock,
                    DisplayNameKey = $"item.stratocraft.{item.Path}",
                    Capabilities = ProductCapabilityFlags.Solid |
                                   ProductCapabilityFlags.PlaceableInWorld |
                                   ProductCapabilityFlags.Pickupable |
                                   ProductCapabilityFlags.ObeysCoMTipping |
                                   ProductCapabilityFlags.ObeysSlopeSliding |
                                   (item.IsToolOrWeapon ? ProductCapabilityFlags.Swingable : ProductCapabilityFlags.None),
                    TagMask = ModTagBits.None,
                    BoundsMeters = item.BoundsM,
                    MassKg = item.MassKg,
                    CenterOfMassLocal = Vector3.Zero,
                    GravityScale = 1.0f,
                    BuoyancyRatio = item.MaterialId == MaterialIdCatalog.Steel || item.MaterialId == MaterialIdCatalog.Bronze ? 0.15f : 0.85f,
                    StaticFrictionMu = 0.65f,
                    DynamicFrictionMu = 0.50f,
                    Restitution = 0.06f,
                    MaterialId = item.MaterialId,
                    VanillaArchetypeId = 255,
                    MaxStackSize = item.MaxStack,
                    SortOrder = 400 + i,
                    Colliders = new[]
                    {
                        new CompoundColliderShape
                        {
                            Kind = CompoundColliderKind.OrientedBox,
                            PhysicsMaterialId = item.MaterialId,
                            LayerMaskFlags = 1,
                            LocalCenter = Vector3.Zero,
                            LocalRotation = Quaternion.Identity,
                            HalfExtentsOrRadius = half
                        }
                    },
                    Sockets = BuildStandardSockets(twoHanded, hasNailAnchors: false, isToolOrWeapon: item.IsToolOrWeapon, item.BoundsM)
                });
            }
        }

        private static void RegisterRemainingVanillaArchetypes(ModRegistry registry)
        {
            for (int i = 0; i < s_RemainingArchetypeSpecs.Length; i++)
            {
                var spec = s_RemainingArchetypeSpecs[i];
                Vector3 half = spec.BoundsM * 0.5f;
                bool isTool = IsToolOrWeaponArchetype(spec.ArchetypeId);
                bool twoHanded = spec.MassKg >= 3.0f || spec.BoundsM.Z >= 0.70f || spec.BoundsM.Y >= 0.65f;
                bool hasNailAnchors = (spec.TagMask & (ModTagBits.WallElement | ModTagBits.FloorElement | ModTagBits.RoofCovering)) != 0UL;
                registry.RegisterProduct(new PhysicalProductCard
                {
                    ModContentId = ModContentId.Create(ModContentId.DefaultNamespace, spec.Path),
                    Kind = spec.ArchetypeId == 65 ? ModContentKind.Fastener : ModContentKind.ItemOrBlock,
                    DisplayNameKey = $"item.stratocraft.{spec.Path}",
                    Capabilities = ProductCapabilityFlags.Solid |
                                   ProductCapabilityFlags.PlaceableInWorld |
                                   ProductCapabilityFlags.Pickupable |
                                   ProductCapabilityFlags.ObeysCoMTipping |
                                   ProductCapabilityFlags.ObeysSlopeSliding |
                                   ProductCapabilityFlags.AllowsFastening |
                                   (isTool ? ProductCapabilityFlags.Swingable : ProductCapabilityFlags.None),
                    TagMask = spec.TagMask,
                    BoundsMeters = spec.BoundsM,
                    MassKg = spec.MassKg,
                    CenterOfMassLocal = Vector3.Zero,
                    GravityScale = 1.0f,
                    BuoyancyRatio = spec.BuoyancyRatio,
                    StaticFrictionMu = 0.65f,
                    DynamicFrictionMu = 0.50f,
                    Restitution = 0.06f,
                    MaterialId = spec.MaterialId,
                    VanillaArchetypeId = spec.ArchetypeId,
                    MaxStackSize = ResolveVanillaMaxStackSize(spec.ArchetypeId),
                    SortOrder = 1 + spec.ArchetypeId,
                    Colliders = new[]
                    {
                        new CompoundColliderShape
                        {
                            Kind = CompoundColliderKind.OrientedBox,
                            PhysicsMaterialId = spec.MaterialId,
                            LayerMaskFlags = 1,
                            LocalCenter = Vector3.Zero,
                            LocalRotation = Quaternion.Identity,
                            HalfExtentsOrRadius = half
                        }
                    },
                    Sockets = BuildStandardSockets(twoHanded, hasNailAnchors, isTool, spec.BoundsM)
                });
            }
        }
    }
}
