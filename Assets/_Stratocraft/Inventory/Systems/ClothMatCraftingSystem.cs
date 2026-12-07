#nullable enable
using System;
using Stratocraft.Core.Modding;
using Stratocraft.Inventory.Data;

namespace Stratocraft.Inventory.Systems
{
    public enum ClothCenterCraftOutput : byte
    {
        None = 0,
        StonePickaxe = 1,
        StoneAxe = 2,
        StoneHammer = 3,
        StoneKnife = 4,
        LeafBandage = 5,
        LeatherBellows = 6,
        WoodenWheel = 7,
        WoodenBucket = 8,
        ClayTuyerePipe = 9,
        ClayCruciblePot = 10,
        IronPickaxe = 11,
        IronAxe = 12,
        IronHammer = 13,
        IronSword = 14,
        StoneShovel = 15,
        WattleWallPanel = 16,
        ThatchRoofBundle = 17,
        PrimitiveWattleDoor = 18,
        PrimitiveWindowShutter = 19,
        LeafBedroll = 20,
        SawhorseKit = 21,
        PrimitiveStoneAdze = 22,
        WoodenPlasterTrowel = 23,
        WoodenSplittingWedges = 24,
        PrimitiveMortarTroughKit = 25,
        FrameHandSaw = 26,
        WoodenDowelPegs = 27,
        WroughtIronNails = 28
    }

    public struct ClothCenterInputItem
    {
        public PhysicalItemArchetype Archetype;
        public int Count;
        public PhysicalItemShapeDna ShapeDna;
    }

    public readonly struct ClothCenterConsumeEntry
    {
        public readonly PhysicalItemArchetype Archetype;
        public readonly int Count;

        public ClothCenterConsumeEntry(PhysicalItemArchetype archetype, int count)
        {
            Archetype = archetype;
            Count = count;
        }
    }

    public struct ClothCenterCraftEvaluation
    {
        public ClothCenterCraftOutput Output;
        public ushort MatchedRecipeRuntimeId;
        public PhysicalItemShapeDna InheritedOutputDna;
        public string OutputDisplayName;
        public string HintOrActionMessage;
        public bool IsReadyToBind;

        public bool IsCraftable => IsReadyToBind;
        public string ThoughtHint => HintOrActionMessage ?? string.Empty;

        // ModRegistry / veri odakli genel tuketim yuvalari (0 B GC)
        public ClothCenterConsumeEntry ConsumeSlot0;
        public ClothCenterConsumeEntry ConsumeSlot1;
        public ClothCenterConsumeEntry ConsumeSlot2;
        public ClothCenterConsumeEntry ConsumeSlot3;
        public int ConsumeSlotCount;
        public int OutputCount;

        // Geriye donuk test uyumlulugu icin hesaplanan ozellikler (sabit 15 alan yerine genel yuvalardan okur)
        public int ConsumePickaxeHead
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.KnappedPickaxeHead);
            set => SetConsumeCount(PhysicalItemArchetype.KnappedPickaxeHead, value);
        }
        public int ConsumeAxeHead
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.KnappedAxeHead);
            set => SetConsumeCount(PhysicalItemArchetype.KnappedAxeHead, value);
        }
        public int ConsumeHammerHead
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.KnappedHammerHead);
            set => SetConsumeCount(PhysicalItemArchetype.KnappedHammerHead, value);
        }
        public int ConsumeKnifeBlade
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.KnappedKnifeBlade);
            set => SetConsumeCount(PhysicalItemArchetype.KnappedKnifeBlade, value);
        }
        public int ConsumeStick
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.NaturalStick);
            set => SetConsumeCount(PhysicalItemArchetype.NaturalStick, value);
        }
        public int ConsumeFirewood
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.SplitFirewood);
            set => SetConsumeCount(PhysicalItemArchetype.SplitFirewood, value);
        }
        public int ConsumePlantFiber
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.PlantFiber);
            set => SetConsumeCount(PhysicalItemArchetype.PlantFiber, value);
        }
        public int ConsumeLeafPile
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.LeafPile);
            set => SetConsumeCount(PhysicalItemArchetype.LeafPile, value);
        }
        public int ConsumeRawHide
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.RawHideRoll);
            set => SetConsumeCount(PhysicalItemArchetype.RawHideRoll, value);
        }
        public int ConsumeClayLump
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.ClayLump);
            set => SetConsumeCount(PhysicalItemArchetype.ClayLump, value);
        }
        public int ConsumeSandPile
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.SandMound);
            set => SetConsumeCount(PhysicalItemArchetype.SandMound, value);
        }
        public int ConsumeWroughtIronBar
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.WroughtIronBar);
            set => SetConsumeCount(PhysicalItemArchetype.WroughtIronBar, value);
        }
        public int ConsumeRoughStone
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.RoughStone);
            set => SetConsumeCount(PhysicalItemArchetype.RoughStone, value);
        }
        public int ConsumeFlintStone
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.FlintStone);
            set => SetConsumeCount(PhysicalItemArchetype.FlintStone, value);
        }
        public int ConsumeWoodPlank
        {
            readonly get => GetConsumeCount(PhysicalItemArchetype.TimberPlankBoard);
            set => SetConsumeCount(PhysicalItemArchetype.TimberPlankBoard, value);
        }

        public readonly int GetConsumeCount(PhysicalItemArchetype archetype)
        {
            int total = 0;
            if (ConsumeSlotCount > 0 && ConsumeSlot0.Archetype == archetype) total += ConsumeSlot0.Count;
            if (ConsumeSlotCount > 1 && ConsumeSlot1.Archetype == archetype) total += ConsumeSlot1.Count;
            if (ConsumeSlotCount > 2 && ConsumeSlot2.Archetype == archetype) total += ConsumeSlot2.Count;
            if (ConsumeSlotCount > 3 && ConsumeSlot3.Archetype == archetype) total += ConsumeSlot3.Count;
            return total;
        }

        public readonly bool TryGetConsumeSlot(int index, out PhysicalItemArchetype archetype, out int count)
        {
            if ((uint)index >= (uint)ConsumeSlotCount)
            {
                archetype = PhysicalItemArchetype.None;
                count = 0;
                return false;
            }

            ClothCenterConsumeEntry e = index switch
            {
                0 => ConsumeSlot0,
                1 => ConsumeSlot1,
                2 => ConsumeSlot2,
                _ => ConsumeSlot3
            };
            archetype = e.Archetype;
            count = e.Count;
            return count > 0 && archetype != PhysicalItemArchetype.None;
        }

        public void SetConsumeCount(PhysicalItemArchetype archetype, int count)
        {
            if (count <= 0 || archetype == PhysicalItemArchetype.None) return;
            if (ConsumeSlotCount > 0 && ConsumeSlot0.Archetype == archetype) { ConsumeSlot0 = new ClothCenterConsumeEntry(archetype, count); return; }
            if (ConsumeSlotCount > 1 && ConsumeSlot1.Archetype == archetype) { ConsumeSlot1 = new ClothCenterConsumeEntry(archetype, count); return; }
            if (ConsumeSlotCount > 2 && ConsumeSlot2.Archetype == archetype) { ConsumeSlot2 = new ClothCenterConsumeEntry(archetype, count); return; }
            if (ConsumeSlotCount > 3 && ConsumeSlot3.Archetype == archetype) { ConsumeSlot3 = new ClothCenterConsumeEntry(archetype, count); return; }

            var entry = new ClothCenterConsumeEntry(archetype, count);
            switch (ConsumeSlotCount)
            {
                case 0: ConsumeSlot0 = entry; ConsumeSlotCount = 1; break;
                case 1: ConsumeSlot1 = entry; ConsumeSlotCount = 2; break;
                case 2: ConsumeSlot2 = entry; ConsumeSlotCount = 3; break;
                case 3: ConsumeSlot3 = entry; ConsumeSlotCount = 4; break;
            }
        }
    }

    /// <summary>
    /// Faz 2.2 (Asama 2.4): Kumas canta ortasina (Center Circle) konulan 3B parcalari degerlendirir,
    /// eksik baglama malzemesi varsa dusunce ipucu uretir, tam ise yontulmus basligin KnapMask64 + %Kalite
    /// DNA'sini uretilen kazma/balta/cekic/bicaga birebir miras aktarir!
    /// </summary>
    public static class ClothMatCraftingSystem
    {
        /// <summary>
        /// ModRegistry uzerindeki "cloth_mat" tariflerini 0-GC ile eslestirerek genel RecipeIngredientSpec bazli
        /// degerlendirme yapar (modlu ve vanilya tarifleri tek boru hattindan akar).
        /// </summary>
        public static bool TryMatchModRegistryClothRecipe(
            ReadOnlySpan<ClothCenterInputItem> centerItems,
            out CompiledRecipeRecord matchedRecipe,
            ModRegistry? registry = null)
        {
            ModRegistry reg = registry ?? ModRegistry.Shared;
            uint clothStationHash = ModContentId.ComputeFnv1a32("cloth_mat");
            ReadOnlySpan<CompiledRecipeRecord> recipes = reg.Recipes;

            Span<int> archetypeCounts = stackalloc int[256];
            int distinctCount = 0;
            for (int i = 0; i < centerItems.Length; i++)
            {
                ClothCenterInputItem it = centerItems[i];
                if (it.Count <= 0 || it.Archetype == PhysicalItemArchetype.None) continue;
                byte aid = (byte)it.Archetype;
                if (archetypeCounts[aid] == 0) distinctCount++;
                archetypeCounts[aid] += it.Count;
            }

            if (distinctCount == 0)
            {
                matchedRecipe = default;
                return false;
            }

            for (int r = 0; r < recipes.Length; r++)
            {
                ref readonly CompiledRecipeRecord rec = ref recipes[r];
                if (rec.StationTagHash32 != clothStationHash || rec.InputCount == 0) continue;
                if (!reg.TryGetRecipeIngredients(rec.RecipeRuntimeId, out ReadOnlySpan<RecipeIngredientSpec> ings)) continue;
                if (ings.Length != distinctCount) continue;

                bool allMatched = true;
                for (int k = 0; k < ings.Length; k++)
                {
                    ref readonly RecipeIngredientSpec ing = ref ings[k];
                    int available = 0;
                    if (ing.ItemRuntimeId != 0 && reg.TryGetByRuntimeId(ing.ItemRuntimeId, out CompiledProductRecord prod) && prod.VanillaArchetypeId < 255)
                    {
                        available = archetypeCounts[prod.VanillaArchetypeId];
                    }
                    else if (ing.AcceptedTagMask != 0UL)
                    {
                        for (int a = 0; a < 255; a++)
                        {
                            if (archetypeCounts[a] > 0 &&
                                reg.TryGetProductByVanillaArchetype((byte)a, out CompiledProductRecord cand) &&
                                (cand.TagMask & ing.AcceptedTagMask) != 0UL)
                            {
                                available += archetypeCounts[a];
                            }
                        }
                    }

                    if (available < ing.Count)
                    {
                        allMatched = false;
                        break;
                    }
                }

                if (allMatched)
                {
                    matchedRecipe = rec;
                    return true;
                }
            }

            matchedRecipe = default;
            return false;
        }

        public static ClothCenterCraftEvaluation EvaluateCenterPile(ReadOnlySpan<ClothCenterInputItem> centerItems)
        {
            ClothCenterCraftEvaluation eval = EvaluateCenterPileCore(centerItems);
            if (eval.IsReadyToBind && eval.MatchedRecipeRuntimeId == 0 &&
                TryMatchModRegistryClothRecipe(centerItems, out CompiledRecipeRecord regRec))
            {
                eval.MatchedRecipeRuntimeId = regRec.RecipeRuntimeId;
            }
            return eval;
        }

        private static ClothCenterCraftEvaluation EvaluateCenterPileCore(ReadOnlySpan<ClothCenterInputItem> centerItems)
        {
            int pickHead = 0, axeHead = 0, hamHead = 0, knifeHead = 0;
            int sticks = 0, firewood = 0, fibers = 0, leaves = 0, hides = 0, clay = 0, sand = 0, wroughtBars = 0, roughStones = 0, flints = 0, planks = 0, otherCount = 0;

            PhysicalItemShapeDna headDna = PhysicalItemShapeDna.CreateNatural(0x51A70C22u, 100);
            bool capturedHeadDna = false;

            for (int i = 0; i < centerItems.Length; i++)
            {
                ClothCenterInputItem it = centerItems[i];
                if (it.Count <= 0 || it.Archetype == PhysicalItemArchetype.None) continue;

                switch (it.Archetype)
                {
                    case PhysicalItemArchetype.KnappedPickaxeHead:
                        pickHead += it.Count;
                        if (!capturedHeadDna) { headDna = it.ShapeDna; capturedHeadDna = true; }
                        break;
                    case PhysicalItemArchetype.KnappedAxeHead:
                        axeHead += it.Count;
                        if (!capturedHeadDna) { headDna = it.ShapeDna; capturedHeadDna = true; }
                        break;
                    case PhysicalItemArchetype.KnappedHammerHead:
                        hamHead += it.Count;
                        if (!capturedHeadDna) { headDna = it.ShapeDna; capturedHeadDna = true; }
                        break;
                    case PhysicalItemArchetype.KnappedKnifeBlade:
                        knifeHead += it.Count;
                        if (!capturedHeadDna) { headDna = it.ShapeDna; capturedHeadDna = true; }
                        break;
                    case PhysicalItemArchetype.NaturalStick:
                        sticks += it.Count;
                        break;
                    case PhysicalItemArchetype.SplitFirewood:
                        firewood += it.Count;
                        break;
                    case PhysicalItemArchetype.PlantFiber:
                        fibers += it.Count;
                        break;
                    case PhysicalItemArchetype.LeafPile:
                        leaves += it.Count;
                        break;
                    case PhysicalItemArchetype.RawHideRoll:
                        hides += it.Count;
                        break;
                    case PhysicalItemArchetype.ClayLump:
                        clay += it.Count;
                        break;
                    case PhysicalItemArchetype.SandMound:
                        sand += it.Count;
                        break;
                    case PhysicalItemArchetype.WroughtIronBar:
                        wroughtBars += it.Count;
                        if (!capturedHeadDna) { headDna = it.ShapeDna; capturedHeadDna = true; }
                        break;
                    case PhysicalItemArchetype.RoughStone:
                        roughStones += it.Count;
                        break;
                    case PhysicalItemArchetype.FlintStone:
                        flints += it.Count;
                        break;
                    case PhysicalItemArchetype.TimberPlankBoard:
                        planks += it.Count;
                        break;
                    default:
                        otherCount += it.Count;
                        break;
                }
            }

            int totalHeads = pickHead + axeHead + hamHead + knifeHead;
            if (totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 && leaves == 0 &&
                hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 && planks == 0 && otherCount == 0)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    OutputDisplayName = string.Empty,
                    HintOrActionMessage = "Bezin üzerindeki 3B yığınlara [Sol Tık] yaparak malzemeleri ortaya koyun ve iple bağlayın."
                };
            }

            if (otherCount > 0)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    OutputDisplayName = string.Empty,
                    HintOrActionMessage = "💭 Ortada çanta içi birleştirmeye uymayan fazladan malzeme var ([Sağ Tık] ile yığına geri çekin)."
                };
            }

            if (totalHeads > 1)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    OutputDisplayName = string.Empty,
                    HintOrActionMessage = "💭 Aynı anda tek bir yontulmuş taş başlık bağlanabilir ([Sağ Tık] ile fazla başlığı geri çekin)."
                };
            }

            // 1..4) Yontulmus Tas Baslik + Kuru Dal + Bitki Lifi -> Tas Aletler (%Kalite ve KnapMask64 mirasli!)
            if (totalHeads == 1 && firewood == 0 && leaves == 0 && hides == 0 && roughStones == 0)
            {
                bool isHammer = hamHead == 1;
                int reqStick = 1;
                int reqFiber = isHammer ? 2 : 1;

                ClothCenterCraftOutput targetOut = pickHead == 1
                    ? ClothCenterCraftOutput.StonePickaxe
                    : (axeHead == 1
                        ? ClothCenterCraftOutput.StoneAxe
                        : (hamHead == 1 ? ClothCenterCraftOutput.StoneHammer : ClothCenterCraftOutput.StoneKnife));

                byte qualPct = headDna.EffectiveQualityPct;
                string toolName = targetOut switch
                {
                    ClothCenterCraftOutput.StonePickaxe => $"Taş Kazma (Kalite: %{qualPct})",
                    ClothCenterCraftOutput.StoneAxe => $"Taş Balta (Kalite: %{qualPct})",
                    ClothCenterCraftOutput.StoneHammer => $"Ağır Taş Çekiç (Kalite: %{qualPct})",
                    _ => $"Keskin Taş Bıçak (Kalite: %{qualPct})"
                };

                if (sticks >= reqStick && fibers >= reqFiber)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = targetOut,
                        InheritedOutputDna = headDna,
                        OutputDisplayName = toolName,
                        HintOrActionMessage = $"🛠️ HAZIR: {toolName} — [İple Bağla / R] ile üret!",
                        IsReadyToBind = true,
                        ConsumePickaxeHead = pickHead > 0 ? 1 : 0,
                        ConsumeAxeHead = axeHead > 0 ? 1 : 0,
                        ConsumeHammerHead = hamHead > 0 ? 1 : 0,
                        ConsumeKnifeBlade = knifeHead > 0 ? 1 : 0,
                        ConsumeStick = reqStick,
                        ConsumePlantFiber = reqFiber
                    };
                }

                int missStick = Math.Max(0, reqStick - sticks);
                int missFiber = Math.Max(0, reqFiber - fibers);
                string needMsg = (missStick > 0 && missFiber > 0)
                    ? $"💭 {toolName} için: +{missStick}x Kuru Dal ve +{missFiber}x Bitki Lifi gerekli"
                    : (missStick > 0
                        ? $"💭 Sap takmak için +{missStick}x Kuru Dal gerekli"
                        : $"💭 Sıkıca bağlamak için +{missFiber}x Bitki Lifi gerekli");

                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    OutputDisplayName = toolName,
                    HintOrActionMessage = needMsg
                };
            }

            // 4B) Ilkel Tas Kurek (0 Metal, Maks 1.0m Sig Temel Hendegi): 1x Kaba Tas + 1x Kuru Dal + 1x Bitki Lifi
            if (roughStones > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && firewood == 0 && flints == 0)
            {
                if (roughStones >= 1 && sticks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.StoneShovel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5704E101u, 100),
                        OutputDisplayName = "İlkel Taş Kürek (Sığ 1.0m Hendek)",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Taş Kürek — [İple Bağla / R] ile bağla! (Tek katlı kulübe çukuru açar)",
                        IsReadyToBind = true,
                        ConsumeRoughStone = 1,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 İlkel Taş Kürek için: 1x Kaba Taş + 1x Kuru Dal + 1x Bitki Lifi gerekli"
                };
            }

            // 4C) Ilkel Tas Keser / Adze veya Mese Kavela (0 Demir):
            // - 1x Cakmak Tasi + 1x Kuru Dal + 1x Bitki Lifi -> Ilkel Tas Keser
            // - 1x Cakmak Tasi + 1x Kuru Dal (0 Lif) -> 4x Mese Kavela Pimi
            if (flints > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && firewood == 0 && roughStones == 0)
            {
                if (flints >= 1 && sticks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PrimitiveStoneAdze,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xAD2E0001u, 100),
                        OutputDisplayName = "İlkel Taş Keser (0 Demir Kalas Yontucu)",
                        HintOrActionMessage = "🪓 HAZIR: İlkel Taş Keser — [İple Bağla / R] ile bağla! (Bıçkı Sehpasında kütükten düz kalas yontar)",
                        IsReadyToBind = true,
                        ConsumeFlintStone = 1,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                if (flints >= 1 && sticks >= 1 && fibers == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenDowelPegs,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xD0AE1097u, 100),
                        OutputDisplayName = "4× Meşe Kavela Pimi (0 Demir)",
                        HintOrActionMessage = "🪵 HAZIR: 4× Meşe Kavela — [İple Bağla / R] ile yont! (+1 Bitki Lifi eklerseniz Taş Keser olur)",
                        IsReadyToBind = true,
                        ConsumeFlintStone = 1,
                        ConsumeStick = 1,
                        OutputCount = 4
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Çakmaktaşı Tarifleri: +1 Kuru Dal -> 4× Meşe Kavela | +1 Kuru Dal + 1× Bitki Lifi -> Taş Keser"
                };
            }

            // 4D) 0-Demir Harc Teknesi Kiti (Ilk gun siva hazirlama): 2x Yarma Odun + 1x Kil Topagi + 2x Bitki Lifi
            if (firewood >= 2 && clay >= 1 && totalHeads == 0 && leaves == 0 && hides == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0)
            {
                if (fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PrimitiveMortarTroughKit,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x40A7A007u, 100),
                        OutputDisplayName = "Ahşap Harç Teknesi Kiti (0 Demir)",
                        HintOrActionMessage = "🥣 HAZIR: Ahşap Harç Teknesi — [İple Bağla / R] ile üret! (Samanlı Kil Sıva & Kireç Badana yoğurur)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 2,
                        ConsumeClayLump = 1,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Harç Teknesi için: 2x Yarma Odun + 1x Kil Topağı + 2x Bitki Lifi gerekli"
                };
            }

            // 5) Yaprak + Dal + Lif Tarifleri:
            // - 6x Yaprak + 2x Dal + 2x Lif -> Ilkel Yaprak Dosek (Yatak)
            // - 4x Yaprak + 1x Dal + 2x Lif -> 2x Saz/Yaprak Cati Demeti
            // - 2x Yaprak + 2x Dal + 1x Lif -> Ilkel Dal Pencere Kepengi
            // - 2x Yaprak + 2x Lif (Dal yok) -> Bitkisel Sargi Bezi
            if (leaves > 0 && totalHeads == 0 && firewood == 0 && hides == 0 && roughStones == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && flints == 0)
            {
                if (sticks >= 2 && leaves >= 6 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.LeafBedroll,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xBED10110u, 100),
                        OutputDisplayName = "İlkel Yaprak Döşek (Uyku & Dirilme)",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Yaprak Döşek — [İple Bağla / R] ile ör!",
                        IsReadyToBind = true,
                        ConsumeLeafPile = 6,
                        ConsumeStick = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (sticks == 1 && leaves >= 4 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ThatchRoofBundle,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x74A7C402u, 100),
                        OutputDisplayName = "2× Saz / Yaprak Çatı Demeti",
                        HintOrActionMessage = "🛠️ HAZIR: 2× Saz Çatı Demeti — [İple Bağla / R] ile bağla! (İstersen çatı için 1 demet yeterli/2 önerilir)",
                        IsReadyToBind = true,
                        ConsumeLeafPile = 4,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 2,
                        OutputCount = 2
                    };
                }
                if (sticks >= 2 && leaves >= 2 && leaves < 4 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PrimitiveWindowShutter,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x54077E41u, 100),
                        OutputDisplayName = "İlkel Dal Pencere Kepengi",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Pencere Kepengi — [İple Bağla / R] ile ör!",
                        IsReadyToBind = true,
                        ConsumeLeafPile = 2,
                        ConsumeStick = 2,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                if (sticks == 0 && leaves >= 2 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.LeafBandage,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xBA4DA6E1u, 100),
                        OutputDisplayName = "Bitkisel Sargı Bezi",
                        HintOrActionMessage = "🛠️ HAZIR: Bitkisel Sargı Bezi — [İple Bağla / R] ile sar!",
                        IsReadyToBind = true,
                        ConsumeLeafPile = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = sticks >= 2
                        ? $"💭 Yaprak Döşek (6 Yaprak+2 Dal+2 Lif) veya Kepenk (2 Yaprak+2 Dal+1 Lif) için malzemeleri tamamlayın (Şu an: {leaves} Yaprak, {sticks} Dal, {fibers} Lif)"
                        : (sticks == 1
                            ? $"💭 2× Saz Çatı Demeti için: 4x Yaprak + 1x Dal + 2x Lif gerekli (Şu an: {leaves}/4 Yaprak, {fibers}/2 Lif)"
                            : $"💭 Sargı Bezi için: {Math.Max(0, 2 - leaves)}x Yaprak, {Math.Max(0, 2 - fibers)}x Lif (Çatı için 1 Dal, Döşek için 2 Dal+6 Yaprak ekleyin)")
                };
            }

            // 6) Deri Koruk (Faz 2.4): 2x Ham Deri + 2x (Yarma Odun veya Kuru Dal) + 2x Bitki Lifi
            if (hides > 0 && totalHeads == 0 && leaves == 0 && roughStones == 0 && flints == 0)
            {
                bool hasWood = firewood >= 2 || sticks >= 2;
                if (hides >= 2 && hasWood && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.LeatherBellows,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xBE11055u, 100),
                        OutputDisplayName = "El Yapımı Deri Körük",
                        HintOrActionMessage = "🛠️ HAZIR: El Yapımı Deri Körük — [İple Bağla / R] ile dik!",
                        IsReadyToBind = true,
                        ConsumeRawHide = 2,
                        ConsumeFirewood = firewood >= 2 ? 2 : 0,
                        ConsumeStick = firewood >= 2 ? 0 : 2,
                        ConsumePlantFiber = 2
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Deri Körük için: 2x Ham Deri + 2x Odun/Dal + 2x Bitki Lifi gerekli"
                };
            }

            // 7 & 8 & Ilkel Yapi Kitleri (Yarma Odun + Dal + Lif):
            // - 2x Yarma Odun + 2x Dal + 2x Lif -> Bicki / Marangoz Sehpasi Kiti (Bootstrap!)
            // - 1x Yarma Odun + 3x Dal + 2x Lif -> Ilkel Orgu Kapi
            // - 4x Dal (0 Odun) + 2x Lif -> 2x Cit/Orgu Duvar Paneli
            // - 2x Yarma Odun (0 Dal) + 2x Lif -> Ilkel Ahsap Su Kovasi
            // - Toplam 3x Odun/Dal (en az 1 Odun) + 2x Lif -> Ahsap Tekerlek
            int totalWood = firewood + sticks;
            if (totalWood > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0)
            {
                if (firewood == 1 && sticks == 1 && fibers == 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenPlasterTrowel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x70AE1001u, 100),
                        OutputDisplayName = "Ahşap Sıva Malası (0 Demir)",
                        HintOrActionMessage = "🧱 HAZIR: Ahşap Sıva Malası — [İple Bağla / R] ile bağla! (İç duvara kil sıva sürer)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 1,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                if (firewood == 1 && sticks == 0 && fibers == 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenSplittingWedges,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x7ED6E004u, 100),
                        OutputDisplayName = "4× Meşe Yarma Kaması (0 Demir)",
                        HintOrActionMessage = "🪵 HAZIR: 4× Ahşap Kama — [İple Bağla / R] ile yont! (Bıçkı Sehpasında kütükten ilkel kalas yarar)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 4
                    };
                }
                if (firewood >= 2 && sticks >= 2 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.SawhorseKit,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5A045E01u, 100),
                        OutputDisplayName = "Marangoz Bıçkı Sehpası Kiti",
                        HintOrActionMessage = "🛠️ HAZIR: Bıçkı Sehpası Kiti — [İple Bağla / R] ile kur! (Kapı/Pencere/Kalas üretim tezgâhı)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 2,
                        ConsumeStick = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (firewood == 1 && sticks >= 3 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PrimitiveWattleDoor,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xD0041111u, 100),
                        OutputDisplayName = "İlkel Örgü Dal Kapı",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Örgü Kapı — [İple Bağla / R] ile bağla! (Kapı boşluğuna takılır)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 1,
                        ConsumeStick = 3,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (firewood == 0 && sticks >= 4 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WattleWallPanel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x0A771E02u, 100),
                        OutputDisplayName = "2× İlkel Çit / Dal Örgü Duvar",
                        HintOrActionMessage = "🛠️ HAZIR: 2× Örgü Duvar Paneli — [İple Bağla / R] ile ör! (Oluksuz direk arasına konur)",
                        IsReadyToBind = true,
                        ConsumeStick = 4,
                        ConsumePlantFiber = 2,
                        OutputCount = 2
                    };
                }
                if (firewood == 2 && sticks == 0 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenBucket,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xB0C4E701u, 100),
                        OutputDisplayName = "İlkel Ahşap Su Kovası",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Ahşap Kova — [İple Bağla / R] ile bağla! (Ahşap Tekerlek için +1 Odun/Dal daha ekleyin)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (firewood >= 1 && totalWood >= 3 && fibers >= 2)
                {
                    int takeFirewood = Math.Min(firewood, 3);
                    int takeSticks = 3 - takeFirewood;
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenWheel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x77EE1100u, 100),
                        OutputDisplayName = "Ahşap El Arabası Tekerleği",
                        HintOrActionMessage = "🛠️ HAZIR: Ahşap Tekerlek — [Sol Tık / R] ile bağla! (Bıçkı Sehpası: 2 Odun+2 Dal+2 Lif)",
                        IsReadyToBind = true,
                        ConsumeFirewood = takeFirewood,
                        ConsumeStick = takeSticks,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (firewood > 0 || (sticks >= 2 && fibers > 0))
                {
                    int needWood = Math.Max(0, 3 - totalWood);
                    int needFiber = Math.Max(0, 2 - fibers);
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.None,
                        IsReadyToBind = false,
                        HintOrActionMessage = $"💭 Tekerlek (3 Odun+2 Lif) / Bıçkı Sehpası (2 Odun+2 Dal+2 Lif) / Örgü Duvar (4 Dal+2 Lif) — +{needWood}x Odun/Dal, +{needFiber}x Lif"
                    };
                }
            }

            // 9 & 10) Cig Kil Seramik Sekillendirme (Kamp atesinde 12 sn pisirilir):
            // 2x Kil + 1x Kum -> Kil Hava Borusu (Tuyere) | 3x Kil + 1x Kum (veya 2x Kil + 2x Kum) -> Kil Pota
            if ((clay > 0 || sand > 0) && totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 && leaves == 0 && hides == 0 && wroughtBars == 0 && roughStones == 0)
            {
                if (clay >= 3 && sand >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ClayCruciblePot,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC70C1B1Eu, 100).WithFlags(PhysicalItemShapeDna.FlagUnfiredClay),
                        OutputDisplayName = "Çiğ Kil Pota",
                        HintOrActionMessage = "🏺 HAZIR: Çiğ Kil Pota — [İple Bağla / R] ile şekillendir (Sonra Kamp Ateşinde 12 sn pişir!)",
                        IsReadyToBind = true,
                        ConsumeClayLump = 3,
                        ConsumeSandPile = 1
                    };
                }
                if (clay >= 2 && sand >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ClayCruciblePot,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC70C1B1Eu, 100).WithFlags(PhysicalItemShapeDna.FlagUnfiredClay),
                        OutputDisplayName = "Çiğ Kil Pota",
                        HintOrActionMessage = "🏺 HAZIR: Çiğ Kil Pota — [İple Bağla / R] ile şekillendir (Sonra Kamp Ateşinde 12 sn pişir!)",
                        IsReadyToBind = true,
                        ConsumeClayLump = 2,
                        ConsumeSandPile = 2
                    };
                }
                if (clay >= 2 && sand >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ClayTuyerePipe,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x70E7E01Au, 100).WithFlags(PhysicalItemShapeDna.FlagUnfiredClay),
                        OutputDisplayName = "Çiğ Kil Hava Borusu",
                        HintOrActionMessage = "🏺 HAZIR: Çiğ Kil Hava Borusu — [İple Bağla / R] ile şekillendir (Pota için +1 Kil/Kum ekle | Sonra Ateşte 12 sn pişir!)",
                        IsReadyToBind = true,
                        ConsumeClayLump = 2,
                        ConsumeSandPile = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Seramik Kalıp: Kil Hava Borusu (2x Kil + 1x Kum) veya Kil Pota (3x Kil + 1x Kum)"
                };
            }

            // 10B) Cerceve El Testeresi (Tier 1 ToolHandSaw): 1x WroughtIronBar + 1x TimberPlankBoard + 1x PlantFiber (IronPickaxe ile %0 cakisma!)
            if (planks > 0 && totalHeads == 0 && clay == 0 && sand == 0 && leaves == 0 && hides == 0 && roughStones == 0 && flints == 0 && sticks == 0 && firewood == 0)
            {
                if (wroughtBars >= 1 && planks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.FrameHandSaw,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x4A5D5A31u, 100),
                        OutputDisplayName = "Çerçeve El Testeresi (Tier 1)",
                        HintOrActionMessage = "🪚 HAZIR: Çerçeve El Testeresi — [İple Bağla / R] ile üret! (Bıçkı Sehpasında 4× ince kalas biçer)",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        ConsumeWoodPlank = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Çerçeve El Testeresi için: 1× Dövme Demir Lama + 1× Kalas/Tahta + 1× Bitki Lifi gerekir"
                };
            }

            // 11..14) T2 Dovme Demir Aletler & Silah (WroughtIronBar + Dal/Odun + Bitki Lifi)
            if (wroughtBars > 0 && totalHeads == 0 && clay == 0 && sand == 0 && leaves == 0 && hides == 0 && roughStones == 0 && planks == 0)
            {
                bool hasHandle = sticks >= 1 || firewood >= 1;
                if (wroughtBars >= 3 && hasHandle && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.IronSword,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Dövme Demir Uzun Kılıç (T2)",
                        HintOrActionMessage = "⚔️ HAZIR: Dövme Demir Uzun Kılıç — [İple Bağla / R] ile kabzayı sar!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 3,
                        ConsumeStick = sticks >= 1 ? 1 : 0,
                        ConsumeFirewood = sticks >= 1 ? 0 : 1,
                        ConsumePlantFiber = 1
                    };
                }
                if (wroughtBars == 2 && firewood >= 1 && sticks == 0 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.IronHammer,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Dövme Demir Çekiç (T2)",
                        HintOrActionMessage = "🔨 HAZIR: Dövme Demir Çekiç — [İple Bağla / R] ile bağla!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 2,
                        ConsumeFirewood = 1,
                        ConsumePlantFiber = 1
                    };
                }
                if (wroughtBars == 2 && sticks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.IronAxe,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Dövme Demir Balta (T2)",
                        HintOrActionMessage = "🪓 HAZIR: Dövme Demir Balta — [İple Bağla / R] ile bağla!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 2,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 1
                    };
                }
                if (wroughtBars == 1 && hasHandle && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.IronPickaxe,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Dövme Demir Kazma (T2)",
                        HintOrActionMessage = "⛏️ HAZIR: Dövme Demir Kazma — [İple Bağla / R] ile bağla!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        ConsumeStick = sticks >= 1 ? 1 : 0,
                        ConsumeFirewood = sticks >= 1 ? 0 : 1,
                        ConsumePlantFiber = 1
                    };
                }
                if (wroughtBars >= 1 && !hasHandle && fibers == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WroughtIronNails,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "12× Dövme Demir Çivi",
                        HintOrActionMessage = "🔩 HAZIR: 12× Dövme Demir Çivi — [İple Bağla / R] ile döverek ayır!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        OutputCount = 12
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Dövme Demir: 1x Lama -> 12x Çivi | +Dal+Lif -> Kazma | 2x Lama+Dal+Lif -> Balta | 2x Lama+Odun+Lif -> Çekiç"
                };
            }

            if (sticks > 0 || fibers > 0)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Alet bağlamak için ortaya Yontulmuş Taş Başlık + Kuru Dal + Bitki Lifi koyun"
                };
            }

            return default;
        }

        /// <summary>
        /// Basligin %35..%100 Kalite degerinden alet dayanikliligi (22..85) ve kazi hizi carpani (0.45x..1.15x) hesaplar.
        /// </summary>
        public static void ComputeStoneToolStatsFromQuality(
            byte qualityPct,
            out float maxDurability,
            out float miningPowerMultiplier)
        {
            float q01 = Math.Clamp(qualityPct == 0 ? 1.0f : (qualityPct * 0.01f), 0.35f, 1.00f);
            float t = Math.Clamp((q01 - 0.35f) / 0.65f, 0f, 1f);
            maxDurability = 22.0f + (85.0f - 22.0f) * t;
            miningPowerMultiplier = 0.45f + (1.15f - 0.45f) * t;
        }
    }
}
