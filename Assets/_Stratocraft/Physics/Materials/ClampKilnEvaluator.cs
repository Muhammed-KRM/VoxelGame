#nullable enable
using System;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Interaction;
using Stratocraft.Contracts.Items;

namespace Stratocraft.Physics.Materials
{
    /// <summary>
    /// Faz 2 (DOK4 §5 &amp; Bug #1): Sahra Tugla Ocagi (ClampKiln) ve Kalici Kagir Firin (MasonryKiln)
    /// icin 8 durumlu acik sonlu durum makinesi (FSM).
    /// </summary>
    public enum ClampKilnFsmState : byte
    {
        Empty = 0,             // 0/64 tugla (!IsLit && !IsFiringComplete && TotalLoadedBricks <= 0)
        Loading = 1,           // 1..15/64 tugla (< MinClampKilnBricks = 16)
        ReadyToSeal = 2,       // >= 16 tugla + sivasiz (!MudSealed) — siva oncesi yakit/tugla acik
        SealedNeedsFuel = 3,   // >= 16 tugla + sivali (MudSealed) + yakit eksik (< reqFuel) — ates agzindan yakit acik
        SealedReadyToFire = 4, // >= 16 tugla + sivali (MudSealed) + yakit tam (>= reqFuel) — atesleyici + bos el ile 950C hazir
        Firing = 5,            // IsLit && !IsFiringComplete
        Cooldown = 6,          // IsFiringComplete && RemainingToUnload > 0 && CoolDownTempC >= 65C
        Done = 7               // IsFiringComplete && (RemainingToUnload <= 0 || CoolDownTempC < 65C)
    }

    /// <summary>
    /// ClampKilnEvaluator.Evaluate() tarafindan uretilen ve Execute() tarafindan birebir yurutulen
    /// kanonik istasyon komut kodlari (Prompt == Action tek dogruluk kaynagi).
    /// </summary>
    public enum ClampKilnCommandCode : byte
    {
        None = 0,
        LoadDryBricks = 1,         // [E] Kuru Tugla / Kiremit Diz (<= %8 nem)
        ForceLoadWetBricks = 2,    // [Shift+E] Zorla Islak (> %8 nem, buhar patlamasi riski)
        WithdrawUnfiredBricks = 3, // [Shift+E] Geri Al (sivasiz ocaktan pismemis tugla cek)
        AddFuel = 4,               // [E] Yakit Ekle (+1) — siva oncesi VE siva sonrasi ates agzindan
        SealWithMud = 5,           // [E] Siva (Yakit Acik) — camurla dis kabugu kapat (950C tavan)
        UnsealMud = 6,             // [Shift+E] Siva Ac — tugla eklemek/cikarmak icin sivayi kir
        IgniteSealed950C = 7,      // [E] Atesle 950C — YALNIZCA MudSealed && >=16 tugla && >=reqFuel && atesleyici && bos el!
        IgniteUnsealed720C = 8,    // [E] Atesle 720C — sivasiz yarim pisirme (ASLA "Atesle 950C" yazmaz!)
        UnloadCoolBricks = 9,      // [E] Tugla Al / Kiremit Al (< 65C pismis urun bosalt)
        UnloadHotWithTongs = 10,   // [Shift+E] Masa ile Al (>= 65C Demir Masa veya [F4] ile sicak bosalt)
        DismantleEmptyKiln = 11,   // [K] Sok (0 tugla ve < 65C soguk ocagi sok)
        AddFuelBatch4 = 12         // [Shift+E] Yakit +4 (bos veya kalici kagir ocakta toplu yakit)
    }

    /// <summary>
    /// ClampKiln ozel engel/red neden kodlari (standart InteractionReasonCodes sabitlerini genisletir).
    /// </summary>
    public static class ClampKilnReasonCodes
    {
        public const ushort KilnFull64 = 101;
        public const ushort FuelFull64 = 102;
        public const ushort MixedTileAndBrick = 103;
        public const ushort KilnCurrentlyFiring = 104;
        public const ushort KilnTooHot = 105;
        public const ushort MissingIronTongs = 106;
        public const ushort NothingToUnload = 107;
        public const ushort KilnNotEmptyForDismantle = 108;
        public const ushort RainExtinguishedSpark = 109;
    }

    /// <summary>
    /// ClampKilnEvaluator.Evaluate() icin sifir-GC oyuncu ve tasima durumu girisi.
    /// </summary>
    public readonly struct ClampKilnEvalInput
    {
        public const byte CarryKindNone = 0;
        public const byte CarryKindBrickStack = 3;
        public const byte CarryKindGreenBrickStack = 4;
        public const byte CarryKindHackBoard = 5;
        public const byte CarryKindRoofTileStack = 7;
        public const byte CarryKindBrickHod = 11;

        public const byte TargetKindClampKiln = 3;
        public const byte PromptCategoryStation = 1;

        public const byte GlyphPickupHand = 0;
        public const byte GlyphPlaceDown = 2;
        public const byte GlyphIgniteFire = 3;
        public const byte GlyphMoldBrick = 4;
        public const byte GlyphDismantleRecycle = 5;
        public const byte GlyphBlockedStop = 10;

        public readonly uint KilnEntityId;
        public readonly byte ActiveCarryKindCode;
        public readonly bool IsAnyPhysicalCarryActive;
        public readonly InventoryItemKind CarriedItemKind;
        public readonly ushort CarriedCount;
        public readonly float CarriedMoisture01;
        public readonly bool CarriedIsBrickOrTile;
        public readonly bool CarriedIsTile;
        public readonly int MaxUnfiredWithdrawTake;
        public readonly int FreeFiredUnloadHands;
        public readonly InventoryItemKind ActiveHotbarItem;
        public readonly ushort ActiveHotbarCount;
        public readonly bool HasFlintInInventory;
        public readonly bool HasDryTorchActive;
        public readonly bool IsTorchWetBlocked;
        public readonly bool HasIronTongsReady;
        public readonly bool IsCreativeMode;
        public readonly int FrameIndex;

        public ClampKilnEvalInput(
            uint kilnEntityId,
            byte activeCarryKindCode = 0,
            bool isAnyPhysicalCarryActive = false,
            InventoryItemKind carriedItemKind = InventoryItemKind.Empty,
            ushort carriedCount = 0,
            float carriedMoisture01 = 0f,
            bool carriedIsBrickOrTile = false,
            bool carriedIsTile = false,
            int maxUnfiredWithdrawTake = BrickAndCeramicProcessCore.MaxHandGreenBrickCarry,
            int freeFiredUnloadHands = BrickAndCeramicProcessCore.MaxHandGreenBrickCarry,
            InventoryItemKind activeHotbarItem = InventoryItemKind.Empty,
            ushort activeHotbarCount = 0,
            bool hasFlintInInventory = false,
            bool hasDryTorchActive = false,
            bool isTorchWetBlocked = false,
            bool hasIronTongsReady = false,
            bool isCreativeMode = false,
            int frameIndex = 0)
        {
            KilnEntityId = kilnEntityId;
            ActiveCarryKindCode = activeCarryKindCode;
            IsAnyPhysicalCarryActive = isAnyPhysicalCarryActive || activeCarryKindCode != 0 || carriedCount > 0;
            CarriedItemKind = carriedItemKind;
            CarriedCount = carriedCount;
            CarriedMoisture01 = carriedMoisture01;
            CarriedIsBrickOrTile = carriedIsBrickOrTile;
            CarriedIsTile = carriedIsTile;
            MaxUnfiredWithdrawTake = maxUnfiredWithdrawTake;
            FreeFiredUnloadHands = freeFiredUnloadHands;
            ActiveHotbarItem = activeHotbarItem;
            ActiveHotbarCount = activeHotbarCount;
            HasFlintInInventory = hasFlintInInventory || (activeHotbarItem == InventoryItemKind.FlintStone && activeHotbarCount > 0);
            HasDryTorchActive = hasDryTorchActive;
            IsTorchWetBlocked = isTorchWetBlocked;
            HasIronTongsReady = hasIronTongsReady || (activeHotbarItem == InventoryItemKind.IronTongs && activeHotbarCount > 0);
            IsCreativeMode = isCreativeMode;
            FrameIndex = frameIndex;
        }

        public static ClampKilnEvalInput FromInteractionContext(
            uint kilnEntityId,
            in ClampKilnRecord kiln,
            in InteractionContext ctx,
            bool hasFlintInInventory = false,
            bool hasDryTorchActive = false,
            bool isTorchWetBlocked = false,
            bool hasIronTongsReady = false)
        {
            byte ck = ctx.ActiveCarryKindCode;
            bool anyCarry = ctx.HasHandsOccupied || ck != CarryKindNone || ctx.CarriedTotalCount > 0;
            bool isHod = ck == CarryKindBrickHod;
            bool hodHasBrickOrTile =
                ctx.CarriedPrimaryItem == InventoryItemKind.AdobeBrick ||
                ctx.CarriedPrimaryItem == InventoryItemKind.FiredBrick ||
                ctx.CarriedPrimaryItem == InventoryItemKind.RoofTile;

            bool isBrickOrTile = ctx.CarriedTotalCount > 0 && (
                ck == CarryKindBrickStack ||
                ck == CarryKindGreenBrickStack ||
                ck == CarryKindHackBoard ||
                ck == CarryKindRoofTileStack ||
                (isHod && hodHasBrickOrTile));

            bool isTile = ck == CarryKindRoofTileStack || ctx.CarriedPrimaryItem == InventoryItemKind.RoofTile;

            int maxWithdraw = !anyCarry
                ? BrickAndCeramicProcessCore.MaxHandGreenBrickCarry
                : (isHod && (ctx.CarriedTotalCount == 0 || hodHasBrickOrTile)
                    ? Math.Max(0, BrickAndCeramicProcessCore.BrickHodUnloadCapacity - ctx.CarriedTotalCount)
                    : (isBrickOrTile
                        ? Math.Max(0, BrickAndCeramicProcessCore.MaxHandGreenBrickCarry - ctx.CarriedTotalCount)
                        : 0));

            byte expectedFiredCarry = kiln.IsTileBatch ? CarryKindRoofTileStack : CarryKindBrickStack;
            int freeUnload = !anyCarry
                ? BrickAndCeramicProcessCore.MaxHandGreenBrickCarry
                : (ck == expectedFiredCarry
                    ? Math.Max(0, BrickAndCeramicProcessCore.MaxHandGreenBrickCarry - ctx.CarriedTotalCount)
                    : 0);

            return new ClampKilnEvalInput(
                kilnEntityId: kilnEntityId,
                activeCarryKindCode: ck,
                isAnyPhysicalCarryActive: anyCarry,
                carriedItemKind: ctx.CarriedPrimaryItem,
                carriedCount: ctx.CarriedTotalCount,
                carriedMoisture01: ctx.CarriedMoisture01,
                carriedIsBrickOrTile: isBrickOrTile,
                carriedIsTile: isTile,
                maxUnfiredWithdrawTake: maxWithdraw,
                freeFiredUnloadHands: freeUnload,
                activeHotbarItem: ctx.ActiveHotbarItem,
                activeHotbarCount: ctx.ActiveHotbarCount,
                hasFlintInInventory: hasFlintInInventory,
                hasDryTorchActive: hasDryTorchActive,
                isTorchWetBlocked: isTorchWetBlocked,
                hasIronTongsReady: hasIronTongsReady,
                isCreativeMode: ctx.IsCreativeMode,
                frameIndex: ctx.FrameIndex);
        }
    }

    /// <summary>
    /// Faz 2 Tek Karar Fonksiyonu (Prompt == Action):
    /// Hem 0-Tofu HUD rozetleri (TryPopulateAimedU4SiteRigBadges / InteractionRouter) hem de
    /// [E] / [Shift+E] / [K] eylem yurutucusu (TryHandleInteractU4SiteRig / ClampKilnWorldInteractable)
    /// YALNIZCA bu sinifin Evaluate() ciktisini tuketir.
    /// </summary>
    public static class ClampKilnEvaluator
    {
        private const int MaxCachedFuelReq = 16;
        private static readonly string[] MissingBrickBadges = BuildMissingBrickBadges();
        private static readonly string[,] MissingFuelUnsealedBadges = BuildMissingFuelBadges(isSealed: false);
        private static readonly string[,] MissingFuelSealedBadges = BuildMissingFuelBadges(isSealed: true);

        [ThreadStatic] private static ulong _tlsCachedHeaderSig;
        [ThreadStatic] private static string? _tlsCachedHeaderText;
        [ThreadStatic] private static ulong _tlsCachedTempSig;
        [ThreadStatic] private static string? _tlsCachedTempText;

        private static string[] BuildMissingBrickBadges()
        {
            var arr = new string[BrickAndCeramicProcessCore.MinClampKilnBricks];
            for (int i = 0; i < arr.Length; i++)
            {
                arr[i] = $"Tugla {i}/{BrickAndCeramicProcessCore.MinClampKilnBricks}";
            }
            return arr;
        }

        private static string[,] BuildMissingFuelBadges(bool isSealed)
        {
            var arr = new string[MaxCachedFuelReq + 1, MaxCachedFuelReq + 1];
            string suffix = isSealed ? " (Acik)" : string.Empty;
            for (int req = 0; req <= MaxCachedFuelReq; req++)
            {
                for (int cur = 0; cur <= MaxCachedFuelReq; cur++)
                {
                    arr[cur, req] = $"Yakit {cur}/{req}{suffix}";
                }
            }
            return arr;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsKilnFuelItem(InventoryItemKind kind) =>
            kind == InventoryItemKind.SplitFirewood ||
            kind == InventoryItemKind.CharcoalChunk ||
            kind == InventoryItemKind.CoalChunk;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsKilnMudSealantItem(InventoryItemKind kind) =>
            kind == InventoryItemKind.ClayLump ||
            kind == InventoryItemKind.CobMudBall;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float NormalizeCarriedBrickMoisture(float rawMoisture01)
        {
            return rawMoisture01 > 0.0001f
                ? Math.Clamp(rawMoisture01, 0f, 1f)
                : BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int ComputeEffectiveRequiredFuel(in ClampKilnRecord kiln)
        {
            return BrickAndCeramicProcessCore.ComputeRequiredKilnFuel(
                Math.Max(BrickAndCeramicProcessCore.MinClampKilnBricks, kiln.TotalLoadedBricks),
                kiln.IsPermanentMasonryKiln);
        }

        /// <summary>
        /// ClampKilnRecord kaydindan deterministik 8 durumlu FSM durumunu cozer (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ClampKilnFsmState ResolveState(in ClampKilnRecord kiln)
        {
            if (kiln.IsFiringComplete)
            {
                return kiln.RemainingToUnload > 0 && kiln.CoolDownTempC >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC
                    ? ClampKilnFsmState.Cooldown
                    : ClampKilnFsmState.Done;
            }
            if (kiln.IsLit) return ClampKilnFsmState.Firing;
            if (kiln.TotalLoadedBricks <= 0) return ClampKilnFsmState.Empty;
            if (kiln.TotalLoadedBricks < BrickAndCeramicProcessCore.MinClampKilnBricks) return ClampKilnFsmState.Loading;
            if (!kiln.MudSealed && !kiln.IsPermanentMasonryKiln) return ClampKilnFsmState.ReadyToSeal;
            return kiln.FuelUnitsLoaded < ComputeEffectiveRequiredFuel(in kiln)
                ? ClampKilnFsmState.SealedNeedsFuel
                : ClampKilnFsmState.SealedReadyToFire;
        }

        /// <summary>
        /// Tek karar noktasi: Ocagin durumunu ve oyuncunun el/envanter/atesleyici durumunu birlikte degerlendirip
        /// hem HUD rozetlerini hem de yurutulecek/engellenecek komutlari ayni InteractionEvaluation icine yazar (0-GC).
        /// </summary>
        public static ClampKilnFsmState Evaluate(
            in ClampKilnRecord kiln,
            in ClampKilnEvalInput input,
            ref InteractionEvaluation evaluation)
        {
            ClampKilnFsmState state = ResolveState(in kiln);
            int reqFuel = ComputeEffectiveRequiredFuel(in kiln);
            evaluation.Clear(
                headerTitle: GetOrFormatHeaderTitle(in kiln, input.KilnEntityId, state, reqFuel),
                targetEntityId: input.KilnEntityId,
                targetKindCode: ClampKilnEvalInput.TargetKindClampKiln,
                targetStateCode: (byte)state);

            if (state == ClampKilnFsmState.Firing)
            {
                string burningLbl = GetOrFormatTempBadge(0, (int)MathF.Round(kiln.CurrentTempC));
                AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", burningLbl, ClampKilnReasonCodes.KilnCurrentlyFiring, 1);
                AddBlockedBadge(ref evaluation, InteractionCommandKind.DismantleK, "[K]", "Sicak >=65C", ClampKilnReasonCodes.KilnTooHot, 4);
                return state;
            }

            if (state == ClampKilnFsmState.Cooldown || state == ClampKilnFsmState.Done)
            {
                EvaluatePostFiring(in kiln, in input, state, ref evaluation);
                return state;
            }

            EvaluatePreIgnition(in kiln, in input, reqFuel, ref evaluation);
            return state;
        }

        private static void EvaluatePostFiring(
            in ClampKilnRecord kiln,
            in ClampKilnEvalInput input,
            ClampKilnFsmState state,
            ref InteractionEvaluation evaluation)
        {
            if (kiln.RemainingToUnload <= 0)
            {
                AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Bosaltildi", ClampKilnReasonCodes.NothingToUnload, 1);
                float maxTemp = MathF.Max(kiln.CurrentTempC, kiln.CoolDownTempC);
                if (maxTemp >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.DismantleK, "[K]", GetOrFormatTempBadge(1, (int)MathF.Round(maxTemp)), ClampKilnReasonCodes.KilnTooHot, 4);
                }
                else
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.DismantleK, ClampKilnCommandCode.DismantleEmptyKiln, ClampKilnEvalInput.GlyphDismantleRecycle, "[K]", "Sok", 2);
                }
                return;
            }

            if (input.FreeFiredUnloadHands <= 0)
            {
                AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Eller Dolu", InteractionReasonCodes.HandsOccupied, 1);
                if (state == ClampKilnFsmState.Cooldown)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, "[Shift+E]", "Eller Dolu", InteractionReasonCodes.HandsOccupied, 3);
                }
            }
            else if (state == ClampKilnFsmState.Cooldown)
            {
                if (input.IsCreativeMode)
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.UnloadHotWithTongs, ClampKilnEvalInput.GlyphPickupHand, "[E]", kiln.IsTileBatch ? "Kiremit Al" : "Tugla Al", 2);
                }
                else
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", GetOrFormatTempBadge(1, (int)MathF.Round(kiln.CoolDownTempC)), ClampKilnReasonCodes.KilnTooHot, 1);
                }

                if (input.HasIronTongsReady || input.IsCreativeMode)
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, ClampKilnCommandCode.UnloadHotWithTongs, ClampKilnEvalInput.GlyphPickupHand, "[Shift+E]", "Masa ile Al", 2);
                }
                else
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, "[Shift+E]", "Demir Masa Yok", ClampKilnReasonCodes.MissingIronTongs, 3);
                }
            }
            else
            {
                AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.UnloadCoolBricks, ClampKilnEvalInput.GlyphPickupHand, "[E]", kiln.IsTileBatch ? "Kiremit Al" : "Tugla Al", 2);
            }

            AddBlockedBadge(ref evaluation, InteractionCommandKind.DismantleK, "[K]", "Once Bosalt", ClampKilnReasonCodes.KilnNotEmptyForDismantle, 4);
        }

        private static void EvaluatePreIgnition(
            in ClampKilnRecord kiln,
            in ClampKilnEvalInput input,
            int reqFuel,
            ref InteractionEvaluation evaluation)
        {
            bool isMudSealed = kiln.MudSealed || kiln.IsPermanentMasonryKiln;
            bool canUnsealMud = kiln.MudSealed && !kiln.IsPermanentMasonryKiln;
            float effMoist = NormalizeCarriedBrickMoisture(input.CarriedMoisture01);
            bool carryingWetBricks = input.CarriedIsBrickOrTile &&
                                     input.CarriedCount > 0 &&
                                     effMoist > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01;
            bool holdingFuel = !input.IsAnyPhysicalCarryActive &&
                               input.ActiveHotbarCount > 0 &&
                               IsKilnFuelItem(input.ActiveHotbarItem);
            bool holdingSealant = !input.IsAnyPhysicalCarryActive &&
                                  input.ActiveHotbarCount > 0 &&
                                  IsKilnMudSealantItem(input.ActiveHotbarItem);

            // 1) Birincil [E] Karari
            if (input.IsAnyPhysicalCarryActive)
            {
                if (input.CarriedIsBrickOrTile && input.CarriedCount > 0)
                {
                    if (canUnsealMud)
                    {
                        AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Sivali (Shift+E Ac)", InteractionReasonCodes.TargetAlreadySealed, 1);
                    }
                    else if (kiln.TotalLoadedBricks >= BrickAndCeramicProcessCore.MaxClampKilnBricks)
                    {
                        AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Ocak Dolu 64/64", ClampKilnReasonCodes.KilnFull64, 1);
                    }
                    else if (kiln.TotalLoadedBricks > 0 && kiln.IsTileBatch != input.CarriedIsTile)
                    {
                        AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", kiln.IsTileBatch ? "Kiremit Dizili" : "Tugla Dizili", ClampKilnReasonCodes.MixedTileAndBrick, 1);
                    }
                    else if (carryingWetBricks)
                    {
                        AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "ISLAK >%8", InteractionReasonCodes.WetBrickBlocked, 1);
                    }
                    else
                    {
                        AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.LoadDryBricks, ClampKilnEvalInput.GlyphPlaceDown, "[E]", input.CarriedIsTile ? "Kiremit Diz" : "Kuru Tugla Diz", 2);
                    }
                }
                else
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Eller Dolu", InteractionReasonCodes.HandsOccupied, 1);
                }
            }
            else if (holdingFuel)
            {
                if (kiln.FuelUnitsLoaded >= 64)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", "Yakit Dolu 64/64", ClampKilnReasonCodes.FuelFull64, 1);
                }
                else
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.AddFuel, ClampKilnEvalInput.GlyphPlaceDown, "[E]", isMudSealed ? "Ates Agzi Yakit" : "Yakit Ekle", 2);
                }
            }
            else if (!isMudSealed && holdingSealant)
            {
                if (kiln.TotalLoadedBricks <= 0)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", GetMissingBrickLabel(0), InteractionReasonCodes.MissingBricks, 1);
                }
                else
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.SealWithMud, ClampKilnEvalInput.GlyphMoldBrick, "[E]", "Siva (Yakit Acik)", 2);
                }
            }
            else
            {
                bool hasIgniter = input.IsCreativeMode || input.HasFlintInInventory || input.HasDryTorchActive;
                if (kiln.TotalLoadedBricks < BrickAndCeramicProcessCore.MinClampKilnBricks)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", GetMissingBrickLabel(kiln.TotalLoadedBricks), InteractionReasonCodes.MissingBricks, 1);
                }
                else if (kiln.FuelUnitsLoaded < reqFuel)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", GetMissingFuelLabel(kiln.FuelUnitsLoaded, reqFuel, isMudSealed), InteractionReasonCodes.MissingFuel, 1);
                }
                else if (!hasIgniter)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, "[E]", input.IsTorchWetBlocked ? "Mesale Islak" : "Atesleyici Yok", InteractionReasonCodes.MissingIgniter, 1);
                }
                else if (isMudSealed)
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.IgniteSealed950C, ClampKilnEvalInput.GlyphIgniteFire, "[E]", "Atesle 950C", 2);
                }
                else
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.PrimaryUseE, ClampKilnCommandCode.IgniteUnsealed720C, ClampKilnEvalInput.GlyphIgniteFire, "[E]", "Atesle 720C", 2);
                }
            }

            // 2) Ikincil [Shift+E] Karari
            if (canUnsealMud)
            {
                AddActionBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, ClampKilnCommandCode.UnsealMud, ClampKilnEvalInput.GlyphDismantleRecycle, "[Shift+E]", "Siva Ac", 3);
            }
            else if (!isMudSealed && carryingWetBricks)
            {
                if (kiln.TotalLoadedBricks >= BrickAndCeramicProcessCore.MaxClampKilnBricks)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, "[Shift+E]", "Ocak Dolu 64/64", ClampKilnReasonCodes.KilnFull64, 3);
                }
                else if (kiln.TotalLoadedBricks > 0 && kiln.IsTileBatch != input.CarriedIsTile)
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, "[Shift+E]", "Tur Farkli", ClampKilnReasonCodes.MixedTileAndBrick, 3);
                }
                else
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, ClampKilnCommandCode.ForceLoadWetBricks, ClampKilnEvalInput.GlyphPlaceDown, "[Shift+E]", "Zorla Islak", 3);
                }
            }
            else if (!isMudSealed && kiln.TotalLoadedBricks > 0)
            {
                if (input.MaxUnfiredWithdrawTake > 0)
                {
                    AddActionBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, ClampKilnCommandCode.WithdrawUnfiredBricks, ClampKilnEvalInput.GlyphPickupHand, "[Shift+E]", "Geri Al", 3);
                }
                else
                {
                    AddBlockedBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, "[Shift+E]", "Eller Dolu", InteractionReasonCodes.HandsOccupied, 3);
                }
            }
            else if (holdingFuel && kiln.FuelUnitsLoaded < 64)
            {
                AddActionBadge(ref evaluation, InteractionCommandKind.AlternateUseShiftE, ClampKilnCommandCode.AddFuelBatch4, ClampKilnEvalInput.GlyphPlaceDown, "[Shift+E]", "Yakit +4", 3);
            }

            // 3) [K] Sokum Karari
            float currentMaxTemp = MathF.Max(kiln.CurrentTempC, kiln.CoolDownTempC);
            if (kiln.TotalLoadedBricks > 0)
            {
                AddBlockedBadge(ref evaluation, InteractionCommandKind.DismantleK, "[K]", "Tugla Var", ClampKilnReasonCodes.KilnNotEmptyForDismantle, 4);
            }
            else if (currentMaxTemp >= BrickAndCeramicProcessCore.SafeBareHandUnloadTempC)
            {
                AddBlockedBadge(ref evaluation, InteractionCommandKind.DismantleK, "[K]", GetOrFormatTempBadge(1, (int)MathF.Round(currentMaxTemp)), ClampKilnReasonCodes.KilnTooHot, 4);
            }
            else
            {
                AddActionBadge(ref evaluation, InteractionCommandKind.DismantleK, ClampKilnCommandCode.DismantleEmptyKiln, ClampKilnEvalInput.GlyphDismantleRecycle, "[K]", "Sok", 4);
            }
        }

        public static string BuildBlockedFeedback(
            in ClampKilnRecord kiln,
            in ClampKilnEvalInput input,
            ushort reasonCode)
        {
            int reqFuel = ComputeEffectiveRequiredFuel(in kiln);
            return reasonCode switch
            {
                InteractionReasonCodes.MissingBricks =>
                    $"Atesleme Eksigi: Tugla {kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MinClampKilnBricks} (en az {BrickAndCeramicProcessCore.MinClampKilnBricks} kuru tugla dizin).",
                InteractionReasonCodes.MissingFuel =>
                    (kiln.MudSealed || kiln.IsPermanentMasonryKiln)
                        ? $"Atesleme Eksigi: Yakit {kiln.FuelUnitsLoaded}/{reqFuel} — ates agzi aciktir, siva kirmadan [E] ile odun/komur ekleyebilirsiniz!"
                        : $"Atesleme Eksigi: Yakit {kiln.FuelUnitsLoaded}/{reqFuel} — hotbar'dan odun/komur secip [E] ile ekleyin.",
                InteractionReasonCodes.MissingIgniter =>
                    input.IsTorchWetBlocked
                        ? "Mesale sirilsiklam (>=%70 islaklik) — kuru Mesale veya Cakmaktasi (FlintStone) gerekli!"
                        : "Atesleyici Yok: Envanterde Cakmaktasi (FlintStone) veya elde kuru Mesale gerekli!",
                InteractionReasonCodes.HandsOccupied =>
                    "Eller Dolu: Once elinizdeki yuku [X]/[G] ile birakin!",
                InteractionReasonCodes.WetBrickBlocked =>
                    $"Tugla islak (%{NormalizeCarriedBrickMoisture(input.CarriedMoisture01) * 100f:0} > %8) — kurutma rafinda kurutun veya [Shift+E] ile zorla yukleyin!",
                InteractionReasonCodes.TargetAlreadySealed =>
                    "Ocak camurla sivali: Tugla eklemek/cikarmak icin [Shift+E] Siva Ac basin (yakit icin siva acmaya gerek yoktur, ates agzi aciktir).",
                ClampKilnReasonCodes.KilnFull64 =>
                    $"Ocak kapasitesi dolu ({kiln.TotalLoadedBricks}/{BrickAndCeramicProcessCore.MaxClampKilnBricks})!",
                ClampKilnReasonCodes.FuelFull64 =>
                    "Ocagin yakit haznesi dolu (64/64)!",
                ClampKilnReasonCodes.MixedTileAndBrick =>
                    "Ayni ocak partisinde tugla ve kavisli kiremit karistirilamaz!",
                ClampKilnReasonCodes.KilnCurrentlyFiring =>
                    $"Ocak hala yaniyor ({kiln.CurrentTempC:0}C, %{kiln.FiringProgress01 * 100f:0}) — pisme bitene kadar bekleyin!",
                ClampKilnReasonCodes.KilnTooHot =>
                    $"Firin cok sicak ({MathF.Max(kiln.CurrentTempC, kiln.CoolDownTempC):0}C >= 65C) — sogumasini bekleyin veya Demir Masa ile [Shift+E] kullanin!",
                ClampKilnReasonCodes.MissingIronTongs =>
                    $"Firin sicak ({kiln.CoolDownTempC:0}C >= 65C) — sicak bosaltma icin hotbar'da Demirci Masasi (IronTongs) gerekli!",
                ClampKilnReasonCodes.NothingToUnload =>
                    "Ocaktaki tum pismis tuglalar bosaltildi — [K] ile bos ocagi sokebilirsiniz.",
                ClampKilnReasonCodes.KilnNotEmptyForDismantle =>
                    kiln.IsFiringComplete
                        ? $"Firinda {kiln.RemainingToUnload} pismis urun var — sokmeden once bosaltin!"
                        : $"Firinda {kiln.TotalLoadedBricks} pismemis tugla var — once [Shift+E] ile geri alin, sonra [K] ile sokun!",
                _ => "Bu eylem mevcut ocak durumunda yapilamaz."
            };
        }

        public static string FormatPromptSummary(in InteractionEvaluation evaluation)
        {
            if (evaluation.BadgeCount <= 0) return evaluation.HeaderTitle;
            Span<char> scratch = stackalloc char[256];
            int pos = 0;
            AppendSpan(evaluation.HeaderTitle.AsSpan(), scratch, ref pos);
            AppendSpan("\n".AsSpan(), scratch, ref pos);
            for (int i = 0; i < evaluation.BadgeCount; i++)
            {
                if (i > 0) AppendSpan(" | ".AsSpan(), scratch, ref pos);
                InteractionBadgeSpec b = evaluation[i];
                if (b.IsBlocked) AppendSpan("[X] ".AsSpan(), scratch, ref pos);
                AppendSpan(b.KeyBadge.AsSpan(), scratch, ref pos);
                AppendSpan(" ".AsSpan(), scratch, ref pos);
                AppendSpan(b.ShortLabel.AsSpan(), scratch, ref pos);
            }
            return new string(scratch.Slice(0, pos));
        }

        private static void AppendSpan(ReadOnlySpan<char> src, Span<char> dst, ref int pos)
        {
            int rem = dst.Length - pos;
            if (rem <= 0 || src.IsEmpty) return;
            int copy = src.Length < rem ? src.Length : rem;
            src.Slice(0, copy).CopyTo(dst.Slice(pos, copy));
            pos += copy;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddActionBadge(
            ref InteractionEvaluation eval,
            InteractionCommandKind kind,
            ClampKilnCommandCode cmdCode,
            byte glyph,
            string keyBadge,
            string shortLabel,
            byte priorityRank)
        {
            eval.TryAddBadge(new InteractionBadgeSpec(
                kind, (byte)cmdCode, ClampKilnEvalInput.PromptCategoryStation, glyph,
                keyBadge, shortLabel, priorityRank, isBlocked: false, requiresHold: false, holdDurationSec: 0f, reasonCode: InteractionReasonCodes.None));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void AddBlockedBadge(
            ref InteractionEvaluation eval,
            InteractionCommandKind kind,
            string keyBadge,
            string shortLabel,
            ushort reasonCode,
            byte priorityRank)
        {
            eval.TryAddBadge(new InteractionBadgeSpec(
                kind, (byte)ClampKilnCommandCode.None, ClampKilnEvalInput.PromptCategoryStation, ClampKilnEvalInput.GlyphBlockedStop,
                keyBadge, shortLabel, priorityRank, isBlocked: true, requiresHold: false, holdDurationSec: 0f, reasonCode: reasonCode));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string GetMissingBrickLabel(int loaded) =>
            MissingBrickBadges[Math.Clamp(loaded, 0, BrickAndCeramicProcessCore.MinClampKilnBricks - 1)];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static string GetMissingFuelLabel(int loaded, int req, bool isSealed)
        {
            if ((uint)loaded <= MaxCachedFuelReq && (uint)req <= MaxCachedFuelReq)
            {
                return isSealed ? MissingFuelSealedBadges[loaded, req] : MissingFuelUnsealedBadges[loaded, req];
            }
            return isSealed ? $"Yakit {loaded}/{req} (Acik)" : $"Yakit {loaded}/{req}";
        }

        private static string GetOrFormatTempBadge(int prefixKind, int roundedTempC)
        {
            ulong sig = ((ulong)(uint)prefixKind << 32) | (uint)(roundedTempC + 1024);
            if (_tlsCachedTempText != null && _tlsCachedTempSig == sig) return _tlsCachedTempText;
            string text = prefixKind == 0 ? $"Yaniyor {roundedTempC}C" : $"Sicak {roundedTempC}C";
            _tlsCachedTempSig = sig;
            _tlsCachedTempText = text;
            return text;
        }

        private static string GetOrFormatHeaderTitle(
            in ClampKilnRecord kiln,
            uint id,
            ClampKilnFsmState state,
            int reqFuel)
        {
            uint flags = (kiln.MudSealed ? 1u : 0u) |
                         (kiln.IsPermanentMasonryKiln ? 2u : 0u) |
                         (kiln.IsLit ? 4u : 0u) |
                         (kiln.IsFiringComplete ? 8u : 0u) |
                         (kiln.HasWetBrickSteamWarning ? 16u : 0u);
            int tempKey = state == ClampKilnFsmState.Firing
                ? (int)MathF.Round(kiln.CurrentTempC)
                : (int)MathF.Round(kiln.CoolDownTempC);
            int pctKey = state == ClampKilnFsmState.Firing
                ? (int)MathF.Round(kiln.FiringProgress01 * 100f)
                : kiln.RemainingToUnload;

            ulong sig = ((ulong)id & 0xFFFFUL)
                      | (((ulong)(uint)kiln.TotalLoadedBricks & 0x7FUL) << 16)
                      | (((ulong)(uint)kiln.FuelUnitsLoaded & 0x7FUL) << 23)
                      | (((ulong)(uint)reqFuel & 0x3FUL) << 30)
                      | (((ulong)flags & 0x1FUL) << 36)
                      | (((ulong)(uint)state & 0xFUL) << 41)
                      | (((ulong)(uint)(tempKey + 512) & 0xFFFUL) << 45)
                      | (((ulong)(uint)(pctKey & 0x7F)) << 57);

            if (_tlsCachedHeaderText != null && _tlsCachedHeaderSig == sig) return _tlsCachedHeaderText;

            string prefix = kiln.IsPermanentMasonryKiln ? "Kagir Firin" : "Sahra Ocagi";
            string wetWarn = kiln.HasWetBrickSteamWarning && !kiln.IsFiringComplete ? " [ISLAK RISK]" : string.Empty;
            string title = state switch
            {
                ClampKilnFsmState.Firing =>
                    $"{prefix} #{id} (Yaniyor {tempKey}C | %{pctKey} | {(kiln.MudSealed || kiln.IsPermanentMasonryKiln ? "950C" : "Sivasiz 720C")}){wetWarn}",
                ClampKilnFsmState.Cooldown =>
                    $"{prefix} #{id} (Soguyor {tempKey}C | Kalan:{kiln.RemainingToUnload})",
                ClampKilnFsmState.Done =>
                    kiln.RemainingToUnload > 0
                        ? $"{prefix} #{id} (Pisti <65C | Kalan:{kiln.RemainingToUnload})"
                        : $"{prefix} #{id} (Bosaltildi 0/{BrickAndCeramicProcessCore.MaxClampKilnBricks})",
                _ => kiln.IsPermanentMasonryKiln
                    ? $"{prefix} #{id} (Tugla:{kiln.TotalLoadedBricks}/64 | Yakit:{kiln.FuelUnitsLoaded}/{reqFuel} | 950C){wetWarn}"
                    : (kiln.MudSealed
                        ? $"{prefix} #{id} (Tugla:{kiln.TotalLoadedBricks}/64 | Yakit:{kiln.FuelUnitsLoaded}/{reqFuel} | Sivali 950C:Yakit Acik, Tugla Kilitli){wetWarn}"
                        : $"{prefix} #{id} (Tugla:{kiln.TotalLoadedBricks}/64 | Yakit:{kiln.FuelUnitsLoaded}/{reqFuel} | Sivasiz:Yakit+Tugla Acik){wetWarn}")
            };

            _tlsCachedHeaderSig = sig;
            _tlsCachedHeaderText = title;
            return title;
        }
    }
}
