#nullable enable
using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Stratocraft.Core.Modding
{
    public enum BlueprintDrawMode : byte
    {
        SinglePoint = 0,
        ChainLine = 1,
        RectArea = 2,
        ParametricShell = 3,
        CapturedStamp = 4
    }

    public enum BlueprintTabTarget : byte
    {
        None = 0,
        PlanTab1 = 1,
        SiteTab2 = 2,
        InteriorTab3 = 3
    }

    public enum RecipeProcessMode : byte
    {
        InstantBind = 0,
        ToolStrikes = 1,
        ThermalCurve = 2,
        TimeDry = 3
    }

    /// <summary>
    /// Bir plan yuvasinin (SlotRoleHash32) hangi fiziksel esya veya etiketle tamamlanacagini
    /// belirleyen 0-GC eslestirme kurali.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct BlueprintFulfillmentRule
    {
        public uint SlotRoleHash32;
        public ulong AcceptedTagMask;
        public uint SpecificItemRuntimeId;
        public float PositionToleranceM;
        public float AngleToleranceDeg;
        public byte RequiresFastenedBond;
        public byte Reserved0;
        public ushort Reserved1;
    }

    /// <summary>
    /// Derlenmis uretim tarifinin tek bir girdi yuvasini temsil eden 0-GC unmanaged yapi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct RecipeIngredientSpec
    {
        public ushort ItemRuntimeId;
        public ushort Count;
        public uint ItemContentHash32;
        public ulong AcceptedTagMask;
    }

    /// <summary>
    /// Veri odakli 0-GC uretim tarifi kaydi.
    /// Tum girdiler duz RecipeIngredientSpec[] havuzundan [InputStartIndex, InputCount] ile okunur.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct CompiledRecipeRecord
    {
        public ushort RecipeRuntimeId;
        public byte ProcessMode;
        public byte InputCount;
        public uint RecipeContentHash32;
        public uint StationTagHash32;
        public ushort InputStartIndex;
        public ushort OutputItemRuntimeId;
        public ushort OutputCount;
        public ushort RequiredToolTagMask;
        public float OptimalTempC;
        public float DurationSec;
    }

    /// <summary>
    /// Yazarlik (Authoring) fazinda tarif girdisi tanimi.
    /// </summary>
    public readonly struct RecipeIngredientAuthoring
    {
        public readonly ModContentId ItemId;
        public readonly ushort Count;
        public readonly ulong AcceptedTagMask;

        public RecipeIngredientAuthoring(ModContentId itemId, ushort count, ulong acceptedTagMask = 0UL)
        {
            ItemId = itemId;
            Count = count == 0 ? (ushort)1 : count;
            AcceptedTagMask = acceptedTagMask;
        }
    }

    /// <summary>
    /// Yazarlik (Authoring) fazinda tanimlanan ve ModRegistry tarafindan CompiledRecipeRecord'a derlenen tarif karti.
    /// </summary>
    public sealed class RecipeDefinitionCard
    {
        public ModContentId RecipeId { get; set; }
        public string StationTag { get; set; } = "cloth_mat";
        public RecipeProcessMode ProcessMode { get; set; } = RecipeProcessMode.InstantBind;
        public RecipeIngredientAuthoring[] Ingredients { get; set; } = Array.Empty<RecipeIngredientAuthoring>();
        public ModContentId OutputItemId { get; set; }
        public ushort OutputCount { get; set; } = 1;
        public ushort RequiredToolTagMask { get; set; }
        public float OptimalTempC { get; set; } = 20f;
        public float DurationSec { get; set; }
        public int SortOrder { get; set; }
    }

    /// <summary>
    /// Sabit switch-case bloklari yerine 0-GC veri odakli plan tamamlama eslestiricisi.
    /// </summary>
    public static class BlueprintFulfillmentMatcher
    {
        public static bool MatchesRule(
            in BlueprintFulfillmentRule rule,
            Vector3 slotWorldPos,
            Quaternion slotWorldRot,
            Vector3 placedWorldPos,
            Quaternion placedWorldRot,
            uint placedProductRuntimeId,
            ulong placedProductTagMask,
            bool placedIsFastened)
        {
            if (rule.RequiresFastenedBond != 0 && !placedIsFastened)
                return false;

            if (rule.SpecificItemRuntimeId != 0u && rule.SpecificItemRuntimeId != placedProductRuntimeId)
                return false;

            if (rule.AcceptedTagMask != 0UL && (placedProductTagMask & rule.AcceptedTagMask) == 0UL)
                return false;

            float posTol = rule.PositionToleranceM < 0f ? 0f : rule.PositionToleranceM;
            float distSq = Vector3.DistanceSquared(slotWorldPos, placedWorldPos);
            if (distSq > posTol * posTol)
                return false;

            float angleTolDeg = rule.AngleToleranceDeg < 0f ? 0f : rule.AngleToleranceDeg;
            if (angleTolDeg >= 360f)
                return true;

            Quaternion normSlot = NormalizeSafe(slotWorldRot);
            Quaternion normPlaced = NormalizeSafe(placedWorldRot);
            float dot = MathF.Abs(Quaternion.Dot(normSlot, normPlaced));
            if (dot > 1f)
                dot = 1f;

            float minCosHalf = MathF.Cos((angleTolDeg * 0.5f) * (MathF.PI / 180f));
            return dot >= minCosHalf;
        }

        private static Quaternion NormalizeSafe(Quaternion q)
        {
            float lenSq = q.LengthSquared();
            if (lenSq <= 1e-12f)
                return Quaternion.Identity;
            return Quaternion.Normalize(q);
        }
    }
}
