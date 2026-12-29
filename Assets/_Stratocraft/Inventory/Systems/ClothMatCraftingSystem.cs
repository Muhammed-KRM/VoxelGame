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
        WroughtIronNails = 28,
        SimpleWoodenLadder = 29,
        ModularScaffoldingKit = 30,
        PulleyCraneKit = 31,
        WindmillSailPanel = 32,
        WeatherBarometer = 33,
        WeatherThermometer = 34,
        WeatherHygrometer = 35,
        WeatherWindVaneAnemometer = 36,
        WeatherRainGauge = 37,
        MetalLightningRod = 38,
        WovenClothTunic = 39,
        OiledLeatherWindbreaker = 40,
        HeavyFurWinterParka = 41,
        FurLinedWinterBoots = 42,
        ToolMicroChisel = 43,
        ToolMasonChisel = 44,
        ToolMasonTrowel = 45,
        ToolChalkLine = 46,
        ToolPlumbAndLevel = 47,
        WoodenArchCentering = 48,
        FloorJoistIronStrap = 49,
        PlywoodSheathingPanel = 50,
        SlidingEarthFormwork = 51,
        PortlandCementBag = 52,
        SteelRebarBundle = 53,
        TelescopicShoringProp = 54,
        SteelAnchorBoltSet = 55,
        SteelHBeamColumn = 56,
        SteelGuyWireBrace = 57,
        SteelXBraceAndDeck = 58,
        IronTampingRod = 59,
        ToolTorqueWrench = 60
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
            int sticks = 0, firewood = 0, fibers = 0, leaves = 0, hides = 0, clay = 0, sand = 0, wroughtBars = 0, roughStones = 0, flints = 0, planks = 0;
            int wheels = 0, wroughtNails = 0, bentNails = 0, ingots = 0, quartz = 0, hammers = 0, plywoods = 0, clinkers = 0, otherCount = 0;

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
                    case PhysicalItemArchetype.WoodenWheel:
                        wheels += it.Count;
                        break;
                    case PhysicalItemArchetype.WroughtIronNailPin:
                        wroughtNails += it.Count;
                        break;
                    case PhysicalItemArchetype.BentIronNailPin:
                        bentNails += it.Count;
                        break;
                    case PhysicalItemArchetype.MetalIngotBar:
                        ingots += it.Count;
                        break;
                    case PhysicalItemArchetype.QuartzCrystalCluster:
                        quartz += it.Count;
                        break;
                    case PhysicalItemArchetype.ToolPrimitiveHammer:
                        hammers += it.Count;
                        break;
                    case (PhysicalItemArchetype)86: // PhysicalItemMeshFactory.PlywoodSheathingPanelItem
                        plywoods += it.Count;
                        break;
                    case (PhysicalItemArchetype)88: // PhysicalItemMeshFactory.CementClinkerItem
                        clinkers += it.Count;
                        break;
                    default:
                        otherCount += it.Count;
                        break;
                }
            }

            int totalHeads = pickHead + axeHead + hamHead + knifeHead;
            if (totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 && leaves == 0 &&
                hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 && planks == 0 &&
                wheels == 0 && wroughtNails == 0 && bentNails == 0 && ingots == 0 && quartz == 0 && hammers == 0 &&
                plywoods == 0 && clinkers == 0 && otherCount == 0)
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

            // 0A) Cekic Destekli Ozel Tarifler:
            // - Egilmis Demir Civi Duzeltme: 2x BentIronNail + 1x Cekic -> 2x WroughtIronNail (Cekic harcanmaz!)
            // - Portland Cimento Klinkeri Ogutme: 2x CementClinker + 1x Cekic/Tas -> 4x PortlandCementBag
            // - Celik Donati Paketi: 2x MetalIngotBar + 1x Cekic -> 4x SteelRebarBundle (Cekic harcanmaz!)
            if (clinkers > 0 && totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 && leaves == 0 &&
                hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && flints == 0 && planks == 0 &&
                wheels == 0 && wroughtNails == 0 && bentNails == 0 && ingots == 0 && quartz == 0 && plywoods == 0)
            {
                if (clinkers >= 2 && hammers >= 1)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PortlandCementBag,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xCE3E4701u, 100),
                        OutputDisplayName = "4× Portland Çimento Torbası (Klinker Öğütme)",
                        HintOrActionMessage = "🪨 HAZIR: 4× Portland Çimento Torbası — [İple Bağla / R] ile öğüt! (Çekiciniz harcanmaz)",
                        IsReadyToBind = true,
                        OutputCount = 4
                    };
                    eval.SetConsumeCount((PhysicalItemArchetype)88, 2);
                    return eval;
                }
                if (clinkers >= 2 && roughStones >= 1 && hammers == 0)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PortlandCementBag,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xCE3E4702u, 100),
                        OutputDisplayName = "4× Portland Çimento Torbası (Taşla Ezme)",
                        HintOrActionMessage = "🪨 HAZIR: 4× Portland Çimento Torbası — [İple Bağla / R] ile öğüt!",
                        IsReadyToBind = true,
                        ConsumeRoughStone = 1,
                        OutputCount = 4
                    };
                    eval.SetConsumeCount((PhysicalItemArchetype)88, 2);
                    return eval;
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Portland Çimentosu Öğütme: 2× Çimento Klinkeri + 1× Çekiç (veya Kaba Taş)"
                };
            }

            if (bentNails > 0 || hammers > 0)
            {
                if (ingots >= 2 && hammers >= 1 && totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 &&
                    leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 &&
                    flints == 0 && planks == 0 && wheels == 0 && wroughtNails == 0 && bentNails == 0 && quartz == 0 && plywoods == 0)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.SteelRebarBundle,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x8EBA8004u, 100),
                        OutputDisplayName = "4× İnşaat Demiri Paketi (SteelRebarBundle)",
                        HintOrActionMessage = "🔩 HAZIR: 4× İnşaat Demiri Paketi — [İple Bağla / R] ile döv! (Çekiciniz harcanmaz)",
                        IsReadyToBind = true,
                        OutputCount = 4
                    };
                    eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 2);
                    return eval;
                }

                if (totalHeads == 0 && sticks == 0 && firewood == 0 && fibers == 0 && leaves == 0 &&
                    hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 && planks == 0 &&
                    wheels == 0 && wroughtNails == 0 && ingots == 0 && quartz == 0 && plywoods == 0)
                {
                    if (bentNails >= 2 && hammers >= 1)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WroughtIronNails,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x4E41494Cu, 100),
                            OutputDisplayName = "2× Dövme Demir Çivi (Eğik Çivi Düzeltme)",
                            HintOrActionMessage = "🔨 HAZIR: 2× Dövme Demir Çivi — [İple Bağla / R] ile düzelt! (Çekiciniz harcanmaz)",
                            IsReadyToBind = true,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.BentIronNailPin, 2);
                        return eval;
                    }
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.None,
                        IsReadyToBind = false,
                        HintOrActionMessage = "💭 Çekiç Tarifleri: 2× Eğik Çivi -> 2× Çivi | 2× Klinker -> 4× Çimento | 2× Çelik Külçe -> 4× Rebar"
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Çekiçle birleştirmek için yalnızca Eğik Çivi, Çimento Klinkeri veya Çelik Külçe koyun."
                };
            }

            // 0B) Mikro-Keski (4x4x4 Mikro-Voksel Yontma): 1x Cakmaktasi + 1x Yontulmus Bicak Agzi + 1x Kuru Dal
            if (knifeHead == 1 && flints > 0 && totalHeads == 1 &&
                firewood == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 &&
                roughStones == 0 && planks == 0 && wheels == 0 && wroughtNails == 0 && ingots == 0 && quartz == 0)
            {
                if (flints >= 1 && sticks >= 1 && fibers == 0)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ToolMicroChisel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC415E104u, 100),
                        OutputDisplayName = "Mimari Mikro-Keski (4×4×4 Yontma)",
                        HintOrActionMessage = "🪨 HAZIR: Mimari Mikro-Keski — [İple Bağla / R] ile üret! (4×4×4 mikro-voksel oyar)",
                        IsReadyToBind = true,
                        ConsumeFlintStone = 1,
                        ConsumeKnifeBlade = 1,
                        ConsumeStick = 1,
                        OutputCount = 1
                    };
                    return eval;
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Mikro-Keski için: 1× Çakmaktaşı + 1× Taş Bıçak Ağzı + 1× Kuru Dal (0 Lif)"
                };
            }

            // 0C) Makarali Santiye Vinci Kiti (14.0m Palanga), Ahsap Kemer Kalibi veya Kontrplak/OSB Perde Levha:
            if ((wheels > 0 || wroughtNails > 0) && ingots == 0 && plywoods == 0 && clinkers == 0)
            {
                if (totalHeads == 0 && firewood == 0 && fibers == 0 && leaves == 0 && hides == 0 &&
                    clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 &&
                    ingots == 0 && quartz == 0)
                {
                    if (wheels >= 1 && planks == 0 && sticks >= 3 && wroughtNails >= 2)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.PulleyCraneKit,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC8A4E014u, 100),
                            OutputDisplayName = "Makaralı Şantiye Vinci Kiti (14.0m)",
                            HintOrActionMessage = "🏗️ HAZIR: Makaralı Şantiye Vinci Kiti — [İple Bağla / R] ile üret!",
                            IsReadyToBind = true,
                            ConsumeStick = 3,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.WoodenWheel, 1);
                        eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 2);
                        return eval;
                    }
                    if (wheels == 0 && planks >= 4 && sticks == 0 && wroughtNails >= 2)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.PlywoodSheathingPanel,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x05B14102u, 100),
                            OutputDisplayName = "2× Kontrplak / OSB Kalıp & Perde Levhası",
                            HintOrActionMessage = "🪵 HAZIR: 2× Kontrplak / OSB Levha — [İple Bağla / R] ile çak!",
                            IsReadyToBind = true,
                            ConsumeWoodPlank = 4,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 2);
                        return eval;
                    }
                    if (wheels == 0 && planks >= 3 && sticks >= 1 && wroughtNails >= 2)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WoodenArchCentering,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xA4C40074u, 100),
                            OutputDisplayName = "Ahşap Kemer Kalıbı (WoodenArchCentering)",
                            HintOrActionMessage = "🏛️ HAZIR: Ahşap Kemer Kalıbı — [İple Bağla / R] ile bağla! (Kilit taşı + harç küründen sonra [K] iade)",
                            IsReadyToBind = true,
                            ConsumeWoodPlank = 3,
                            ConsumeStick = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 2);
                        return eval;
                    }
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.None,
                        IsReadyToBind = false,
                        HintOrActionMessage = "💭 Vinç (3 Dal + 1 Tekerlek + 2 Çivi) | Kemer Kalıbı (3 Kalas + 1 Dal + 2 Çivi) | 2× OSB Kalıp (4 Kalas + 2 Çivi)"
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Makaralı Vinç / Kemer Kalıbı / OSB Levha için fazla malzemeyi [Sağ Tık] ile geri çekin."
                };
            }

            // 0D) 5 Meteoroloji Aleti + Metal Paratoner + Betonarme & Celik Karkas Elemanlari
            if (ingots > 0 || quartz > 0)
            {
                if (totalHeads == 0 && leaves == 0 && hides == 0 && sand == 0 && flints == 0 && planks == 0)
                {
                    if (ingots >= 1 && wroughtBars >= 1 && fibers >= 2 && quartz == 0 && sticks == 0 && firewood == 0 && clay == 0 && roughStones == 0 && plywoods == 0 && wroughtNails == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.IronTampingRod,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xB1B8A701u, 100),
                            OutputDisplayName = "Demir Beton Şişleme Çubuğu (IronTampingRod)",
                            HintOrActionMessage = "🔩 HAZIR: Demir Beton Şişleme Çubuğu — [İple Bağla / R] ile üret!",
                            IsReadyToBind = true,
                            ConsumeWroughtIronBar = 1,
                            ConsumePlantFiber = 2,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        return eval;
                    }
                    if (ingots >= 1 && wroughtBars >= 1 && fibers == 0 && quartz == 0 && sticks == 0 && firewood == 0 && clay == 0 && roughStones == 0 && plywoods == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.ToolTorqueWrench,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x708C4E01u, 100),
                            OutputDisplayName = "Çelik Tork Anahtarı (ToolTorqueWrench)",
                            HintOrActionMessage = "🔧 HAZIR: Çelik Tork Anahtarı — [İple Bağla / R] ile üret!",
                            IsReadyToBind = true,
                            ConsumeWroughtIronBar = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        if (wroughtNails >= 1) eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 1);
                        return eval;
                    }
                    if (ingots >= 2 && plywoods >= 2 && quartz == 0 && sticks == 0 && firewood == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && wroughtNails == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.TelescopicShoringProp,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x54081462u, 100),
                            OutputDisplayName = "2× Teleskopik Çelik Dikme + Tabliye Kalıbı",
                            HintOrActionMessage = "🏗️ HAZIR: 2× Teleskopik Çelik Dikme — [İple Bağla / R] ile kur!",
                            IsReadyToBind = true,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 2);
                        eval.SetConsumeCount((PhysicalItemArchetype)86, 2);
                        return eval;
                    }
                    if (ingots >= 1 && wroughtNails >= 2 && quartz == 0 && sticks == 0 && firewood == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && plywoods == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.SteelAnchorBoltSet,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xA4C40802u, 100),
                            OutputDisplayName = "2× Çelik Ankraj Bulon Seti",
                            HintOrActionMessage = "🔩 HAZIR: 2× Çelik Ankraj Bulon Seti — [İple Bağla / R] ile döv!",
                            IsReadyToBind = true,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 2);
                        return eval;
                    }
                    if (ingots >= 1 && fibers >= 2 && quartz == 0 && sticks == 0 && firewood == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && plywoods == 0 && wroughtNails == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.SteelGuyWireBrace,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x604718E2u, 100),
                            OutputDisplayName = "2× Geçici Çelik Halat Gergisi",
                            HintOrActionMessage = "🪢 HAZIR: 2× Çelik Halat Gergisi — [İple Bağla / R] ile ör!",
                            IsReadyToBind = true,
                            ConsumePlantFiber = 2,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        return eval;
                    }
                    if (ingots >= 3 && quartz == 0 && sticks == 0 && firewood == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && plywoods == 0 && wroughtNails == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.SteelHBeamColumn,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x4BE43002u, 100),
                            OutputDisplayName = "2× H/I Profil Çelik Kolon & Kiriş",
                            HintOrActionMessage = "🏗️ HAZIR: 2× Çelik H-Profil Kolon/Kiriş — [İple Bağla / R] ile haddele!",
                            IsReadyToBind = true,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 3);
                        return eval;
                    }
                    if (ingots == 2 && quartz == 0 && sticks == 0 && firewood == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && plywoods == 0 && wroughtNails == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.SteelXBraceAndDeck,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xDEC40002u, 100),
                            OutputDisplayName = "2× Çelik X-Çapraz & Trapez Sac Tabliye",
                            HintOrActionMessage = "🧱 HAZIR: 2× Çelik X-Çapraz & Trapez Sac — [İple Bağla / R] ile bas!",
                            IsReadyToBind = true,
                            OutputCount = 2
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 2);
                        return eval;
                    }
                    if (ingots >= 2 && quartz >= 1 && firewood >= 1 && sticks == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0 && plywoods == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WeatherBarometer,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xBA403E7Eu, 100),
                            OutputDisplayName = "Pirinç Aneroid Barometre (Zambretti A-Z)",
                            HintOrActionMessage = "🧭 HAZIR: Barometre — [İple Bağla / R] ile üret! (Zemine [Sağ Tık] ile dikilir)",
                            IsReadyToBind = true,
                            ConsumeFirewood = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 2);
                        eval.SetConsumeCount(PhysicalItemArchetype.QuartzCrystalCluster, 1);
                        return eval;
                    }
                    if (ingots >= 1 && quartz >= 1 && sticks >= 1 && firewood == 0 && fibers == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WeatherThermometer,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x7E4303E7u, 100),
                            OutputDisplayName = "Sıvı Sütunlu Termometre (°C Min/Maks)",
                            HintOrActionMessage = "🌡️ HAZIR: Termometre — [İple Bağla / R] ile üret! (Zemine [Sağ Tık] ile dikilir)",
                            IsReadyToBind = true,
                            ConsumeStick = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        eval.SetConsumeCount(PhysicalItemArchetype.QuartzCrystalCluster, 1);
                        return eval;
                    }
                    if (ingots == 0 && quartz >= 1 && fibers >= 1 && firewood >= 1 && sticks == 0 && clay == 0 && wroughtBars == 0 && roughStones == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WeatherHygrometer,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x496803E7u, 100),
                            OutputDisplayName = "Higrometre / Psikrometre (%RH & LCL)",
                            HintOrActionMessage = "💧 HAZIR: Higrometre — [İple Bağla / R] ile üret! (Zemine [Sağ Tık] ile dikilir)",
                            IsReadyToBind = true,
                            ConsumePlantFiber = 1,
                            ConsumeFirewood = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.QuartzCrystalCluster, 1);
                        return eval;
                    }
                    if (ingots >= 1 && wroughtBars >= 1 && sticks >= 2 && quartz == 0 && firewood == 0 && fibers == 0 && clay == 0 && roughStones == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WeatherWindVaneAnemometer,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xA4E303E7u, 100),
                            OutputDisplayName = "Rüzgâr Gülü + Kepçeli Anemometre (Beaufort 0-12)",
                            HintOrActionMessage = "🌬️ HAZIR: Rüzgâr Gülü & Anemometre — [İple Bağla / R] ile üret!",
                            IsReadyToBind = true,
                            ConsumeWroughtIronBar = 1,
                            ConsumeStick = 2,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        return eval;
                    }
                    if (ingots >= 1 && quartz >= 1 && clay >= 1 && firewood == 0 && sticks == 0 && fibers == 0 && wroughtBars == 0 && roughStones == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.WeatherRainGauge,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5A146A06u, 100),
                            OutputDisplayName = "Ölçekli Yağmur Ölçer / Plüviyometre (mm)",
                            HintOrActionMessage = "🌧️ HAZIR: Yağmur Ölçer — [İple Bağla / R] ile üret! (Açık gökyüzüne dikilir)",
                            IsReadyToBind = true,
                            ConsumeClayLump = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 1);
                        eval.SetConsumeCount(PhysicalItemArchetype.QuartzCrystalCluster, 1);
                        return eval;
                    }
                    if (ingots >= 2 && wroughtBars >= 1 && roughStones >= 1 && quartz == 0 && firewood == 0 && sticks == 0 && fibers == 0 && clay == 0)
                    {
                        var eval = new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.MetalLightningRod,
                            InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x1164700Du, 100),
                            OutputDisplayName = "Topraklamalı Metal Paratoner Direği (24m Kalkan)",
                            HintOrActionMessage = "⚡ HAZIR: Metal Paratoner — [İple Bağla / R] ile üret! (Çatıya/tepeye dikilir)",
                            IsReadyToBind = true,
                            ConsumeWroughtIronBar = 1,
                            ConsumeRoughStone = 1,
                            OutputCount = 1
                        };
                        eval.SetConsumeCount(PhysicalItemArchetype.MetalIngotBar, 2);
                        return eval;
                    }
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Çelik/Hava: H-Kolon(3 Külçe) | X-Sac(2 Külçe) | Dikme(2 Külçe+2 OSB) | Tork(Külçe+Lama) | ŞişlemeÇubuğu(Külçe+Lama+2 Lif) | Barometre(2 Külçe+Kuvars+Odun)"
                };
            }

            // 0E) Kayar Toprak Kalibi (SlidingEarthFormwork): 2x Kontrplak/OSB + 2x Kiriş/Odun + (2x Çivi veya 1x Demir Donanım/Lama)
            if (plywoods > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && sand == 0 && flints == 0 && clay == 0 && roughStones == 0 && planks == 0 && sticks == 0 && fibers == 0)
            {
                if (plywoods >= 2 && firewood >= 2 && wroughtNails >= 2 && wroughtBars == 0)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.SlidingEarthFormwork,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x511DE401u, 100),
                        OutputDisplayName = "Kayar Toprak / Beton Kalıbı (SlidingEarthFormwork)",
                        HintOrActionMessage = "🧱 HAZIR: Kayar Kalıp — [İple Bağla / R] ile kur! (Tokmak/Priz sonrası [Shift+E] sökülür)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 2,
                        OutputCount = 1
                    };
                    eval.SetConsumeCount((PhysicalItemArchetype)86, 2);
                    eval.SetConsumeCount(PhysicalItemArchetype.WroughtIronNailPin, 2);
                    return eval;
                }
                if (plywoods >= 2 && firewood >= 2 && wroughtBars >= 1)
                {
                    var eval = new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.SlidingEarthFormwork,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x511DE401u, 100),
                        OutputDisplayName = "Kayar Toprak / Beton Kalıbı (SlidingEarthFormwork)",
                        HintOrActionMessage = "🧱 HAZIR: Kayar Kalıp — [İple Bağla / R] ile kur! (Tokmak/Priz sonrası [Shift+E] sökülür)",
                        IsReadyToBind = true,
                        ConsumeFirewood = 2,
                        ConsumeWroughtIronBar = 1,
                        OutputCount = 1
                    };
                    eval.SetConsumeCount((PhysicalItemArchetype)86, 2);
                    return eval;
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Kayar Toprak/Beton Kalıbı: 2× OSB Levha + 2× Kiriş/Odun + 2× Demir Çivi (veya 1× Demir Donanım)"
                };
            }

            // 1..4) Yontulmus Tas Baslik + Kuru Dal + Bitki Lifi -> Tas Aletler (%Kalite ve KnapMask64 mirasli!)
            if (totalHeads == 1 && firewood == 0 && leaves == 0 && hides == 0 && roughStones == 0 && flints == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && planks == 0)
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

            // 4B) Kaba Tas / Kirectasi Aletleri (0 Metal):
            // - 1x Tas + 2x Dal + 2x Lif -> Kirec Ipi & Kazik Seti (ToolChalkLine)
            // - 1x Tas + 1x Dal + 2x Lif -> Sakul & Su Terazisi (ToolPlumbAndLevel)
            // - 1x Tas + 1x Dal + 1x Lif -> Ilkel Tas Kurek (StoneShovel)
            if (roughStones > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && firewood == 0 && flints == 0)
            {
                if (roughStones >= 1 && sticks >= 2 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ToolChalkLine,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC4A14101u, 100),
                        OutputDisplayName = "Kireç İpi & Kazık Seti (90° Gönye)",
                        HintOrActionMessage = "📏 HAZIR: Kireç İpi & Kazık Seti — [İple Bağla / R] ile bağla! (Duvar ekseni & 90° köşe hizalar)",
                        IsReadyToBind = true,
                        ConsumeRoughStone = 1,
                        ConsumeStick = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (roughStones >= 1 && sticks == 1 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ToolPlumbAndLevel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x7103B001u, 100),
                        OutputDisplayName = "Şakul & Su Terazisi",
                        HintOrActionMessage = "📐 HAZIR: Şakul & Su Terazisi — [İple Bağla / R] ile bağla! (Duvar diklik & kot kontrolü)",
                        IsReadyToBind = true,
                        ConsumeRoughStone = 1,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (roughStones >= 1 && sticks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.StoneShovel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5704E101u, 100),
                        OutputDisplayName = "İlkel Taş Kürek (Sığ 1.0m Hendek)",
                        HintOrActionMessage = "🛠️ HAZIR: İlkel Taş Kürek — [İple Bağla / R] ile bağla! (+1 Lif=Şakul | +1 Dal+1 Lif=Kireç İpi)",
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
                    HintOrActionMessage = "💭 Taş + Dal + Lif: Kürek (1+1+1) | Şakul Terazisi (1+1+2) | Kireç İpi (1+2+2)"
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

            // 6) Ham Deri Tarifleri (Yelken Kanadi, Deri Koruk & Kis Giysileri):
            // - 1x Ham Deri + 2x Kuru Dal + 2x Lif -> Yel Degirmeni Yelken Kanadi
            // - 2x Ham Deri + 2x Yaprak + 2x Lif -> Kurk Astarli Kis Cizmesi
            // - 2x Ham Deri + 2x (Odun/Dal) + 2x Lif -> El Yapimi Deri Koruk
            // - 3x Ham Deri + 2x Lif -> Agir Kurk Kis Parkasi (1.45 clo)
            // - 2x Ham Deri + 2x Lif -> Yagli Deri Ruzgarlik (0.80 clo)
            if (hides > 0 && totalHeads == 0 && roughStones == 0 && flints == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && planks == 0)
            {
                if (hides == 1 && sticks >= 2 && fibers >= 2 && firewood == 0 && leaves == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WindmillSailPanel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5A11FA41u, 100),
                        OutputDisplayName = "Yel Değirmeni Yelken Kanadı",
                        HintOrActionMessage = "⛵ HAZIR: Yel Değirmeni Yelken Kanadı — [İple Bağla / R] ile dik! (4 adet -> [T] Yel Değirmeni)",
                        IsReadyToBind = true,
                        ConsumeRawHide = 1,
                        ConsumeStick = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (hides >= 2 && leaves >= 2 && fibers >= 2 && firewood == 0 && sticks == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.FurLinedWinterBoots,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xB0075145u, 100),
                        OutputDisplayName = "Kürk Astarlı Kış Çizmesi (1.45 clo)",
                        HintOrActionMessage = "🥾 HAZIR: Kürk Astarlı Kış Çizmesi — [İple Bağla / R] ile dik!",
                        IsReadyToBind = true,
                        ConsumeRawHide = 2,
                        ConsumeLeafPile = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                bool hasWood = firewood >= 2 || sticks >= 2;
                if (hides >= 2 && hasWood && fibers >= 2 && leaves == 0)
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
                if (hides >= 3 && fibers >= 2 && firewood == 0 && sticks == 0 && leaves == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.HeavyFurWinterParka,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xFA84A145u, 100),
                        OutputDisplayName = "Ağır Kürk Kış Parkası (1.45 clo)",
                        HintOrActionMessage = "🧥 HAZIR: Ağır Kürk Kış Parkası — [İple Bağla / R] ile dik!",
                        IsReadyToBind = true,
                        ConsumeRawHide = 3,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                if (hides == 2 && fibers >= 2 && firewood == 0 && sticks == 0 && leaves == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.OiledLeatherWindbreaker,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x011ED800u, 100),
                        OutputDisplayName = "Yağlı Deri Rüzgârlık Pelerin (0.80 clo)",
                        HintOrActionMessage = "🧥 HAZIR: Yağlı Deri Rüzgârlık — [İple Bağla / R] ile dik!",
                        IsReadyToBind = true,
                        ConsumeRawHide = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Ham Deri: Yelken (1 Deri+2 Dal+2 Lif) | Körük (2 Deri+2 Odun/Dal+2 Lif) | Rüzgârlık (2 Deri+2 Lif) | Parka (3 Deri+2 Lif) | Çizme (2 Deri+2 Yaprak+2 Lif)"
                };
            }

            // 7 & 8 & Ilkel Yapi Kitleri (Yarma Odun + Dal + Lif):
            // - 2x Yarma Odun + 2x Dal + 2x Lif -> Bicki / Marangoz Sehpasi Kiti (Bootstrap!)
            // - 1x Yarma Odun + 3x Dal + 2x Lif -> Ilkel Orgu Kapi
            // - 4x Dal (0 Odun) + 2x Lif -> 2x Cit/Orgu Duvar Paneli
            // - 3x Dal (0 Odun) + 2x Lif -> Ahsap El Merdiveni (SimpleWoodenLadder, 0 Demir!)
            // - 2x Yarma Odun (0 Dal) + 2x Lif -> Ilkel Ahsap Su Kovasi
            // - Toplam 3x Odun/Dal (en az 1 Odun) + 2x Lif -> Ahsap Tekerlek
            int totalWood = firewood + sticks;
            if (totalWood > 0 && totalHeads == 0 && leaves == 0 && hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 && planks == 0)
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
                if (firewood == 0 && sticks == 3 && fibers >= 2)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.SimpleWoodenLadder,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x1ADD3401u, 100),
                        OutputDisplayName = "Ahşap El Merdiveni (3.4m — 0 Demir)",
                        HintOrActionMessage = "🪜 HAZIR: Ahşap El Merdiveni (3.4m) — [İple Bağla / R] ile bağla! (+1 Dal eklerseniz 2× Örgü Duvar olur)",
                        IsReadyToBind = true,
                        ConsumeStick = 3,
                        ConsumePlantFiber = 2,
                        OutputCount = 1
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
                        HintOrActionMessage = $"💭 Merdiven (3 Dal+2 Lif) / Örgü Duvar (4 Dal+2 Lif) / Tekerlek (3 Odun+2 Lif) / Sehpa (2 Odun+2 Dal+2 Lif) — +{needWood}x Odun/Dal, +{needFiber}x Lif"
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

            // 10B) Kalas Kombinasyonlari:
            // - 1x WroughtIronBar + 1x TimberPlankBoard + 1x PlantFiber -> Cerceve El Testeresi (Tier 1 ToolHandSaw)
            // - 4x TimberPlankBoard + 2x PlantFiber (0 Dal) -> 2x Kontrplak / OSB Kalıp & Perde Levhası
            // - 3x TimberPlankBoard + 1x WroughtIronBar + 1x NaturalStick (0 Lif) -> Ahsap Kemer Kalibi (WoodenArchCentering)
            // - 4x NaturalStick + 2x TimberPlankBoard + 2x PlantFiber -> 2x Moduler Ahsap Iskele Kiti
            if (planks > 0 && totalHeads == 0 && clay == 0 && sand == 0 && leaves == 0 && hides == 0 && roughStones == 0 && flints == 0 && firewood == 0 && plywoods == 0 && clinkers == 0)
            {
                if (wroughtBars >= 1 && planks >= 1 && fibers >= 1 && sticks == 0)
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
                if (planks >= 4 && fibers >= 2 && sticks == 0 && wroughtBars == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.PlywoodSheathingPanel,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x05B14102u, 100),
                        OutputDisplayName = "2× Kontrplak / OSB Kalıp & Perde Levhası",
                        HintOrActionMessage = "🪵 HAZIR: 2× Kontrplak / OSB Levha — [İple Bağla / R] ile ör!",
                        IsReadyToBind = true,
                        ConsumeWoodPlank = 4,
                        ConsumePlantFiber = 2,
                        OutputCount = 2
                    };
                }
                if (planks >= 3 && wroughtBars >= 1 && sticks >= 1 && fibers == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WoodenArchCentering,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xA4C40074u, 100),
                        OutputDisplayName = "Ahşap Kemer Kalıbı (WoodenArchCentering)",
                        HintOrActionMessage = "🏛️ HAZIR: Ahşap Kemer Kalıbı — [İple Bağla / R] ile üret! (Kemer taşlarını Kilit Taşına kadar taşır)",
                        IsReadyToBind = true,
                        ConsumeWoodPlank = 3,
                        ConsumeWroughtIronBar = 1,
                        ConsumeStick = 1,
                        OutputCount = 1
                    };
                }
                if (sticks >= 4 && planks >= 2 && fibers >= 2 && wroughtBars == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ModularScaffoldingKit,
                        InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0x5CAFF01Du, 100),
                        OutputDisplayName = "2× Modüler Ahşap İskele Kiti",
                        HintOrActionMessage = "🪜 HAZIR: 2× Ahşap İskele Kiti — [İple Bağla / R] ile bağla! (2×2×2m istiflenebilir platform)",
                        IsReadyToBind = true,
                        ConsumeStick = 4,
                        ConsumeWoodPlank = 2,
                        ConsumePlantFiber = 2,
                        OutputCount = 2
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Kalas: El Testeresi (Lama+Kalas+Lif) | 2× OSB Kalıp (4 Kalas+2 Çivi/Lif) | Kemer Kalıbı (3 Kalas+Lama+Dal) | 2× İskele (4 Dal+2 Kalas+2 Lif)"
                };
            }

            // 11..14) T2 Dovme Demir Aletler, Tasci Keskisi, Demir Mala, Gergi Seridi & Silah (WroughtIronBar)
            if (wroughtBars > 0 && totalHeads == 0 && clay == 0 && sand == 0 && leaves == 0 && hides == 0 && planks == 0)
            {
                bool hasHandle = sticks >= 1 || firewood >= 1;
                if (roughStones > 0)
                {
                    if (wroughtBars >= 1 && roughStones >= 1 && hasHandle && fibers == 0)
                    {
                        return new ClothCenterCraftEvaluation
                        {
                            Output = ClothCenterCraftOutput.ToolMasonChisel,
                            InheritedOutputDna = headDna.WithTemperature(0),
                            OutputDisplayName = "Taşçı Keskisi & Gönye (ToolMasonChisel)",
                            HintOrActionMessage = "⚒️ HAZIR: Taşçı Keskisi — [İple Bağla / R] ile üret! (Taşçı Tezgâhında kesme & kemer taşı yontar)",
                            IsReadyToBind = true,
                            ConsumeWroughtIronBar = 1,
                            ConsumeRoughStone = 1,
                            ConsumeFirewood = firewood >= 1 ? 1 : 0,
                            ConsumeStick = firewood >= 1 ? 0 : 1,
                            OutputCount = 1
                        };
                    }
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.None,
                        IsReadyToBind = false,
                        HintOrActionMessage = "💭 Taşçı Keskisi için: 1× Dövme Demir + 1× Kaba Taş + 1× Odun/Dal (0 Lif)"
                    };
                }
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
                if (wroughtBars == 1 && firewood >= 1 && sticks == 0 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.ToolMasonTrowel,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Demir Taşçı Malası (ToolTrowel)",
                        HintOrActionMessage = "🧱 HAZIR: Demir Taşçı Malası — [İple Bağla / R] ile bağla! (Kireç & Horasan harcıyla taş/tuğla örer)",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        ConsumeFirewood = 1,
                        ConsumePlantFiber = 1,
                        OutputCount = 1
                    };
                }
                if (wroughtBars == 1 && sticks >= 1 && fibers >= 1)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.IronPickaxe,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "Dövme Demir Kazma (T2)",
                        HintOrActionMessage = "⛏️ HAZIR: Dövme Demir Kazma — [İple Bağla / R] ile bağla!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        ConsumeStick = 1,
                        ConsumePlantFiber = 1
                    };
                }
                if (wroughtBars >= 2 && !hasHandle && fibers == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.FloorJoistIronStrap,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "4× Döşeme Gergi Şeridi (FloorJoistIronStrap)",
                        HintOrActionMessage = "🔩 HAZIR: 4× Döşeme Gergi Şeridi — [İple Bağla / R] ile döv! (Duvar-kiriş gergi ankrajı)",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 2,
                        OutputCount = 4
                    };
                }
                if (wroughtBars == 1 && !hasHandle && fibers == 0)
                {
                    return new ClothCenterCraftEvaluation
                    {
                        Output = ClothCenterCraftOutput.WroughtIronNails,
                        InheritedOutputDna = headDna.WithTemperature(0),
                        OutputDisplayName = "12× Dövme Demir Çivi (+1 Lama = 4× Gergi Şeridi)",
                        HintOrActionMessage = "🔩 HAZIR: 12× Dövme Demir Çivi — [İple Bağla / R] ile ayır!",
                        IsReadyToBind = true,
                        ConsumeWroughtIronBar = 1,
                        OutputCount = 12
                    };
                }
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = "💭 Dövme Demir: 1 Lama->12 Çivi | 2 Lama->4 Gergi Şeridi | +Odun+Lif->Mala | +Taş+Odun->Taşçı Keskisi | +Dal+Lif->Kazma"
                };
            }

            // 15) Saf Bitki Lifi Dokuma: 6x Bitki Lifi -> Dokuma Kumas Iclik / Tunik (0.45 clo)
            if (fibers >= 6 && totalHeads == 0 && sticks == 0 && firewood == 0 && leaves == 0 &&
                hides == 0 && clay == 0 && sand == 0 && wroughtBars == 0 && roughStones == 0 && flints == 0 && planks == 0)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.WovenClothTunic,
                    InheritedOutputDna = PhysicalItemShapeDna.CreateNatural(0xC1074045u, 100),
                    OutputDisplayName = "Dokuma Kumaş İçlik / Tunik (0.45 clo)",
                    HintOrActionMessage = "👕 HAZIR: Dokuma Kumaş İçlik — [İple Bağla / R] ile ör!",
                    IsReadyToBind = true,
                    ConsumePlantFiber = 6,
                    OutputCount = 1
                };
            }

            if (sticks > 0 || fibers > 0)
            {
                return new ClothCenterCraftEvaluation
                {
                    Output = ClothCenterCraftOutput.None,
                    IsReadyToBind = false,
                    HintOrActionMessage = fibers > 0 && sticks == 0
                        ? $"💭 Dokuma Kumaş İçlik için 6× Bitki Lifi (Şu an: {fibers}/6) veya Taş Başlık + Dal + Lif koyun"
                        : "💭 Alet bağlamak için ortaya Yontulmuş Taş Başlık + Kuru Dal + Bitki Lifi koyun"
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
