#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Modding;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// [B] Hayatta Kalma Tarif ve Malzeme Rehber Kitabindaki 5 ana kategori sekmesi.
    /// </summary>
    public enum SurvivalRecipeBookTab : byte
    {
        MaterialsAndResources = 0,
        ClothAndKnappingRecipes = 1,
        MindBuildingStructures = 2,
        SmithingCookingAndCrystal = 3,
        WeatherAndMaritimeForecast = 4
    }

    /// <summary>
    /// Rehber kitabindaki tek bir malzeme, uretim tarifi, zihin insasi yapisi veya adim adim islem kaydi.
    /// </summary>
    public readonly struct SurvivalRecipeBookEntry
    {
        public readonly string Id;
        public readonly SurvivalRecipeBookTab Tab;
        public readonly string CategoryBadge;
        public readonly string Title;
        public readonly string IngredientsOrSource;
        public readonly string ToolOrKeybind;
        public readonly string StepByStepGuide;

        public string Name => Title;
        public string Description => StepByStepGuide;
        public string RecipeOrLocation => IngredientsOrSource;
        public string KeybindHint => ToolOrKeybind;

        public SurvivalRecipeBookEntry(
            string id,
            SurvivalRecipeBookTab tab,
            string categoryBadge,
            string title,
            string ingredientsOrSource,
            string toolOrKeybind,
            string stepByStepGuide)
        {
            Id = id;
            Tab = tab;
            CategoryBadge = categoryBadge;
            Title = title;
            IngredientsOrSource = ingredientsOrSource;
            ToolOrKeybind = toolOrKeybind;
            StepByStepGuide = stepByStepGuide;
        }
    }

    /// <summary>
    /// Rehber kitabindaki bir sekmenin baslik, aciklama ve giris listesi tanimi.
    /// </summary>
    public readonly struct SurvivalRecipeBookTabDefinition
    {
        public readonly SurvivalRecipeBookTab Tab;
        public readonly int TabIndex;
        public readonly string Title;
        public readonly string ShortTabLabel;
        public readonly string Subtitle;
        public readonly SurvivalRecipeBookEntry[] Entries;

        public SurvivalRecipeBookTabDefinition(
            SurvivalRecipeBookTab tab,
            int tabIndex,
            string title,
            string shortTabLabel,
            string subtitle,
            SurvivalRecipeBookEntry[] entries)
        {
            Tab = tab;
            TabIndex = tabIndex;
            Title = title;
            ShortTabLabel = shortTabLabel;
            Subtitle = subtitle;
            Entries = entries;
        }
    }

    /// <summary>
    /// Paket 2 [B] Hayatta Kalma Rehber Kitabi — 4 sekmeli, saf C# (.NET 10 ve Unity 6 uyumlu)
    /// sifir-GC Turkce malzeme, [I]/[R] craft tarifleri, [T] zihin insasi yapilari ve demircilik/pisirme/kristal katalogu.
    /// </summary>
    public static class SurvivalRecipeBookCatalog
    {
        public const int TabCount = 5;

        private static readonly string[] CachedTabTitles =
        {
            "Malzemeler ve Kaynaklar",
            "[I] / [R] Craft Tarifleri",
            "[T] Zihin İnşası Yapıları",
            "Demircilik, Pişirme & Kristal",
            "Hava & Denizci Tahmini"
        };

        private static readonly string[] CachedShortTabLabels =
        {
            "[1] Malzemeler ve Kaynaklar",
            "[2] [I] / [R] Craft Tarifleri",
            "[3] [T] Zihin İnşası Yapıları",
            "[4] Demircilik, Pişirme & Kristal",
            "[5] Hava & Denizci Tahmini"
        };

        private static readonly string[] CachedTabSubtitles =
        {
            "Doğadaki temel hammaddelerin bulunduğu biyom/mesafe kuralları ve hangi alet veya tuşla çıkarılacağı.",
            "[R] ile yerdeki taşa Çakmaktaşıyla 4 taş başlık yontma ve [I] Kumaş Çanta Bezi üzerindeki tüm birleştirme tarifleri.",
            "Madde Kristali kapalıyken [T] Zihin İnşası Menüsü ile yerdeki gerçek 3B malzeme kümelerini doğrulama ve mühürleme.",
            "Kamp ateşinde pişirme/kavurma, 28 sn kömür ocağı pirolizi, 1250 °C Bloomery izabe fırını, örste dövme, [Shift+E] söndürme ve [C]/[V] Kristal.",
            "5 fiziksel meteoroloji aleti + Metal Paratoner yapımı, Amiral FitzRoy kuralları, Zambretti A-Z, Beaufort 0-12, Psikrometre LCL ve kızıl ufuk rehberi."
        };

        // =====================================================================
        // SEKME 1: MALZEMELER VE KAYNAKLAR
        // =====================================================================
        private static readonly SurvivalRecipeBookEntry[] Tab0MaterialsEntries =
        {
            new(
                id: "mat_clay_lump",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Su Kıyısı Kaynağı",
                title: "Kil Topağı (ClayLump)",
                ingredientsOrSource: "Göl veya deniz kıyısına <= 4m yatay (ve <= 2m dikey) mesafedeki ıslak kum, toprak veya çim zeminler.",
                toolOrKeybind: "Sol Ctrl + [E] (Çömelip Avuçla Kazma) veya Kazma / Kürek [Sol Tık]",
                stepByStepGuide: "Suya <= 4m mesafedeki ıslak sahil/kıyı zemininde eğilip Sol Ctrl + [E] basılı tutarak veya kazma/kürekle kırarak sınırsız çıkarılır. Çiğ Kil Hava Borusu (2 Kil + 1 Kum), Çiğ Kil Pota (3 Kil + 1 Kum), [T]->[2] Kömür Ocağı örtüsü ve [T]->[3] İzabe Fırını (8 Taş + 6 Kil) yapımında kullanılır."),

            new(
                id: "mat_sand_pile",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Kuru Sahil & Çöl",
                title: "Kum Öbeği (SandPile)",
                ingredientsOrSource: "Sudan > 4m uzaktaki kuru sahil şeritleri, kumsallar ve çöl biyomu zeminleri.",
                toolOrKeybind: "Sol Ctrl + [E] (Avuçla Kazma) veya Kazma / Kürek [Sol Tık]",
                stepByStepGuide: "Sudan uzak kuru kum zeminlerde Sol Ctrl + [E] basılı tutularak veya kazma/kürekle kazılarak elde edilir. [I] Çanta Bezi ortasında Çiğ Kil Hava Borusu (2 Kil + 1 Kum) ve Çiğ Kil Pota (3 Kil + 1 Kum) harcına ısıl dayanım kazandırmak için katılır."),

            new(
                id: "mat_dirt_clod",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Yüzey Zemini",
                title: "Toprak Topağı (LooseDirtClod)",
                ingredientsOrSource: "Çim (Grass) ve toprak (Dirt) kaplı tüm yüzey zeminleri.",
                toolOrKeybind: "Sol Ctrl + [E] (Çömelip Avuçla Kazma) veya Kazma / Kürek [Sol Tık]",
                stepByStepGuide: "Çıplak elle Sol Ctrl + [E] basılı tutarak 1.15 sn'de avuçlanır (enerji tüketmez). [T]->[2] Odun Kömürü Ocağının hava almaması için en az 4 adet Toprak veya Kil Topağı ile odun yığınının üzerini örtmekte kullanılır."),

            new(
                id: "mat_rough_stone",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Kaya & Yüzey",
                title: "Kaba Taş Parçası (RoughStoneChunk)",
                ingredientsOrSource: "Yeryüzündeki gevşek taş döküntüleri ve ana kaya (Stone / Cobblestone) katmanları.",
                toolOrKeybind: "Yerden [E] ile Toplama veya T1+ Kazma ile [Sol Tık]",
                stepByStepGuide: "Doğada yerde hazır bulunur ([E]) veya taş blokların kırılmasıyla düşer. Yerdeki Kaba Taşa Çakmaktaşı ile bakıp [R] tuşuna basılarak 4 farklı taş alet başlığı yontulur; ayrıca [T]->[1] Kamp Ateşi taş çemberi (>= 4 taş) ve [T]->[3] İzabe Fırını gövdesi (>= 8 taş) için temel yapı taşıdır."),

            new(
                id: "mat_flint_stone",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Ateşleme & Yontma",
                title: "Çakmaktaşı (FlintStone)",
                ingredientsOrSource: "Yeryüzünde koyu gri sivri taş parçaları olarak doğal bulunur veya çakıl/kaya kazısından düşer.",
                toolOrKeybind: "Yerden [E] ile Toplama | Yontma: [R] | Kıvılcım: [Sol/Sağ Tık]",
                stepByStepGuide: "1) Yerdeki bir Kaba Taşa bakıp [R] tuşuna basarak 8x8 taş yontma oturumunu başlatır. 2) Kamp Ateşi (3 vuruş), Kömür Ocağı (2 vuruş) ve İzabe Fırınını (2 vuruş) kıvılcımla tutuşturur (kıvılcım çakmak için envanterde ikinci bir Çakmaktaşı veya Kaba Taş bulunmalıdır)."),

            new(
                id: "mat_natural_quartz",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Kristal Uyanışı",
                title: "Doğal Kuvars / Rezonans Kuvarsı (QuartzGem)",
                ingredientsOrSource: "Yüzey kayaçlarında ve sığ mağara duvarlarında parlak beyaz-camgöbeği kristal damarları olarak bulunur.",
                toolOrKeybind: "T1+ Taş Kazma ile [Sol Tık] Kazı -> [C] ile Kristale Yedirme",
                stepByStepGuide: "Bilekteki uyuyan Madde Kristalini (Tier 0 -> Tier 1, 500 Blok kapasite) uyandırmak için 3 adet Doğal Kuvars kazılır; elde veya çantadayken [C] (veya [Sağ Tık]) tuşuna 3 kez basılarak kristale yedirilir."),

            new(
                id: "mat_resonance_crystal",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "T2..T5 Boss/Canlı Ganimeti",
                title: "Rezonans Kristali (ResonanceCrystal T2..T5)",
                ingredientsOrSource: "Başlangıç vadisi (r < 75m güvenli bölge) dışındaki Halka 2..5 (Ring 2..5) vahşi canlılarından ve Boss'lardan düşer.",
                toolOrKeybind: "Canlı/Boss Avlama -> [E] ile Al -> Kristal Aktifken [C] ile Güçlendir",
                stepByStepGuide: "Madde Kristali [C] ile aktifken envanterde bir üst kademeye uygun T2..T5 Rezonans Kristali varsa [C] tuşuna basıldığında tüketilir; kristalin vakum yarıçapını, çekim hızını, kapasitesini (T2: 1.500 -> T5: 50.000 Blok) ve [V] Doğal Arazi Fırçası yarıçapını (1.5m -> 3.5m) yükseltir."),

            new(
                id: "mat_stick_and_firewood",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Orman & Ağaç",
                title: "Kuru Dal (Stick) & Yarılmış Odun (SplitFirewood)",
                ingredientsOrSource: "Kuru Dal: Ağaç altlarında yerde ve çalılarda. Yarılmış Odun: Balta ile devrilen ağaç kütüklerinin parçalanmasıyla.",
                toolOrKeybind: "Kuru Dal: [E] veya Çalıya [Sol Tık] | Yarılmış Odun: Baltayla Kütüğe [Sol Tık]",
                stepByStepGuide: "Kuru Dal alet sapı, çadır tipi kamp ateşi kurulumu ve yakıt (+60 sn) olarak kullanılır. Yarılmış Odun ise yüksek kalorili yakıt (+140 sn), Ahşap Su Kovası (2 Odun + 2 Lif), Ahşap Tekerlek (3-4 Odun/Dal + 2 Lif), [T]->[2] Kömür Ocağı ve [T]->[4] El Arabası yapımında kullanılır."),

            new(
                id: "mat_leaf_and_fiber",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Çalı & Bitki",
                title: "Yaprak Öbeği (LeafPile) & Bitki Lifi (PlantFiber)",
                ingredientsOrSource: "Orman çalıları, bodur bitkiler ve ağaç yaprak kümeleri.",
                toolOrKeybind: "Çalılara [E] veya [Sol Tık] (veya [I] Çantada 2 Yaprak -> 1 Bitki Lifi)",
                stepByStepGuide: "Yaprak Öbeği ve Bitki Lifi [T]->[1] Kamp Ateşinin en altına kav (tutuşturucu) olarak konur. Bitki Lifi ayrıca [I] Çanta Bezi ortasında taş/demir alet başlıklarını sapa bağlamak, Deri Körük dikmek ve Sargı Bezi (2 Yaprak + 2 Lif) sarmak için zorunludur."),

            new(
                id: "mat_hide_and_raw_meat",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Avcılık Ganimeti",
                title: "Ham Deri (RawHide) & Çiğ Et (FoodRawMeat)",
                ingredientsOrSource: "Yeryüzü ve mağara canlılarının taş/demir bıçak, balta veya kılıçla avlanmasıyla elde edilir.",
                toolOrKeybind: "Silahla [Sol Tık] Avlama -> [E] ile Toplama",
                stepByStepGuide: "Çiğ Et çiğ yenmez; yanan Kamp Ateşine [Sağ Tık] ile konulup 12 sn pişirilerek Pişmiş Et (+35 Can, +40 Enerji, +0.8 °C ısı) yapılır. Ham Deri ise [I] çanta ortasında Deri Körük (2 Ham Deri + 2 Dal/Odun + 2 Lif) üretiminde kullanılır."),

            new(
                id: "mat_charcoal",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Piroliz Yakıtı",
                title: "Odun Kömürü (CharcoalChunk)",
                ingredientsOrSource: "[T]->[2] Odun Kömürü Ocağında (>= 4 Odun/Dal + >= 4 Toprak/Kil) 28 sn havasız piroliz ile üretilir.",
                toolOrKeybind: "Çakmaktaşı [Sol/Sağ Tık] Tutuştur -> 28 sn İnce Mavi Duman -> [E] Hasat",
                stepByStepGuide: "Normal odun ateşi ~735-820 °C'yi geçemez. Bakır (1085 °C) ve Demir (1230-1250 °C) izabesi için Kömür Ocağından elde edilen 6-8x Odun Kömürü İzabe Fırınına [Sağ Tık] ile üstten doldurulmalıdır."),

            new(
                id: "mat_depth_rock_strata",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Derinlik & Kayaç Katmanı",
                title: "Mağara Kayaç Katmanları (Derinleştikçe Sertleşir)",
                ingredientsOrSource: "Sığ Mağara (Taş / Kırıktaş: T1 Taş Kazma) -> Derin Mağara (Derin Bazalt & Magma Kayası: T2 Demir Kazma) -> Abisal Katman (Doğal Obsidyen: T3+ Kazma).",
                toolOrKeybind: "T1 Taş Kazma: Taş/Kırıktaş | T2 Demir Kazma: Derin Bazalt & Magma | T3+ Kazma: Doğal Obsidyen",
                stepByStepGuide: "Yeraltına inildikçe mağara duvarı kayaçları sertleşir: Sığ katmanlardaki Taş (Stone) ve Kırıktaş (Cobblestone) T1 İlkel Taş Kazma ile kırılır. Orta ve derin mağaralardaki sert Derin Bazalt (Basalt) ile akkor Magma Bloğu (MagmaBlock) katmanlarını kazmak için T2 Dövme Demir Kazma zorunludur. En derindeki su-lav temaslı Doğal Obsidyen (NaturalObsidian) ise T3+ kazma gerektirir."),

            new(
                id: "mat_metal_ores",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Maden & Cevher Damarları",
                title: "Bakır, Kalay, Demir, Altın, Gümüş, Titanyum ve Mithril Cevherleri",
                ingredientsOrSource: "Yüzeydeki mostra (Outcrop) kaya izlerinin altında ve yeraltı mağara katmanlarındaki 3B rölyefli parıltılı damarlarda bulunur.",
                toolOrKeybind: "T1 Taş Kazma -> Bakır/Kalay/Demir | T2 Demir Kazma -> Derin Bazalt & Altın/Gümüş | T3+ -> Doğal Obsidyen & Titanyum/Mithril",
                stepByStepGuide: "Cevher damarları Madde Kristali ile vakumlanamaz; uygun kademedeki kazma ile [Sol Tık] savrularak kırılır: T1 Taş Kazma ile Bakır, Kalay ve ilk Demir Cevheri çıkarılır; Demir Cevheri 1250 °C Bloomery İzabe Fırınında eritilip T2 Demir Kazma yapılarak Derin Bazalt ile Altın, Gümüş ve Ametist damarlarına inilir; T3+ kazma ile Doğal Obsidyen, Titanyum, Mithril, Elmas ve Kızıl Elmas kazılır."),

            new(
                id: "mat_limestone_and_lime_chain",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Kireç & Harç Zinciri (Karar A2)",
                title: "Kireçtaşı (Limestone ID=20) -> Sönmemiş Kireç -> Sönmüş Kireç -> Kireç Harcı (240s / 600s)",
                ingredientsOrSource: "Doğal Kireçtaşı (Limestone ID=20): Karstik Kireçtaşı Düdenleri (Biyom 2), sığ kanyon yamaçları ve Katman 1 mağaralar (T1-T2 Kazma veya T2 Kristal).",
                toolOrKeybind: "Kireç Fırını (900 °C, 35 sn) -> Söndürme Teknesi (+Su, 6 sn) -> Harç Teknesi (+3x Kum + Su) -> Mala [Sol Tık]",
                stepByStepGuide: "4 adımlı gerçekçi harç zinciri: 1) 6x Kireçtaşı (ID=20) + 4x Odun Kömürü Kireç Fırınında 900 °C'de 35 sn yakılarak 4x Sönmemiş Kireç Tozuna (CaO — voksel blok değil, yağmurdan korunmalı!) dönüşür. 2) Söndürme Teknesinde 4x Sönmemiş Kireç + 1x Su Kovası 6 sn buharla 4x Sönmüş Kireç Macunu (Ca(OH)2) olur. 3) 1x Sönmüş Kireç + 3x Kum + Su -> 8x Kireç Harcı (+1x Tuğla Tozu eklenirse suya dayanıklı Horasan Harcı!). 4) Karar A2 Kürlenme Süresi: Survival'da taze kireç harcı 240 sn (4 gerçek dk) içinde yük taşıma eşiğine (CureRatio >= 0.45) ulaşır, 600 sn (10 gerçek dk) sonunda %100 sertleşir (Kil harcı 120 sn / 300 sn; [F4] Yaratıcı Modda harç anında 1.0 kürlenir)."),

            new(
                id: "mat_wattle_adobe_chinking",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Yalıtım & Dolgu (Ekol 1-2)",
                title: "Dal Örgü + Çamur Sıva (Wattle & Daub), Kerpiç (Adobe) ve Yosun/Kil Derz Dolgusu (Chinking)",
                ingredientsOrSource: "Çalı/Kuru Dal + Kıyı Kili (<= 4m su) + Toprak + Saman/Bitki Lifi + Orman/Mağara Yosunu.",
                toolOrKeybind: "[I] Çanta Bezi veya Harç Teknesi -> Kütük/Karkas Duvara [Sol Tık] Uygulama",
                stepByStepGuide: "1) Yosun/Kil Derz Dolgusu (Chinking, ID=133): Ham kütük duvarların arasından rüzgâr sızar (SealFactor = 0.0, ısı yalıtımı 0 °C). 2x Yosun + 1x Kil + 1x Kum ile derzler mühürlendiğinde kapalı sıcak iç mekân (IsEnclosedInterior = true, SealFactor >= 0.70) açılır. 2) Dal Örgü + Çamur Sıva (ID=131): 4x Dal + 2x Kil + 1x Lif ile Ekol 2 ahşap karkas arası hafif rüzgâr/ısı dolgusu yapılır. 3) Kerpiç Tuğla (ID=130): 2x Kil + 2x Toprak + 1x Tahıl/Saman kalıba basılıp kurutulur; yağmurdan geniş çatı saçağıyla korunmalıdır."),

            new(
                id: "mat_ashlar_brick_tile_glass",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Paket 3 Taş & Tuğla (126..144, A3)",
                title: "Kesme Taş, Mermer, Tuğla, Kiremit, Harç & Şantiye Kuralları",
                ingredientsOrSource: "Kireç/Tuğla Fırını (MasonryKiln), Taşçı Yontma Tezgâhı (MasonsChiselTable) ve Kireç Söndürme / Harç Teknesi (MortarSlakingTrough) ile üretilen bloklar (ID 126..144).",
                toolOrKeybind: "Gerçek Aletler & İstasyonlar ([C] Kristal işlenmiş blok üretemez ve vakumlayamaz!)",
                stepByStepGuide: "Karar A3 Anayasası: Kesme Taş (126), İşlenmiş Mermer (127), Pişmiş Tuğla (128), Terracotta Kiremit (129), Kerpiç (130), Wattle & Daub (131), Kireç Harçlı Taş Duvar (132), Derzli Kütük (133), Demir Gergi Kirişi (134), Kurşunlu Mimari Cam (135) ve Ahşap Zona (136..144) bloklarının tamamı [C] Madde Kristaline %100 CrystalImmune yapıdadır; MasonryKiln, MasonsChiselTable ve MortarSlakingTrough üzerinden gerçek işleme zinciriyle üretilir."),

            new(
                id: "mat_portland_cement_and_concrete",
                tab: SurvivalRecipeBookTab.MaterialsAndResources,
                categoryBadge: "Betonarme & Çimento (145..152)",
                title: "Portland Çimentosu (PortlandCementBag, 1450°C Klinker) & Taze Beton (FreshConcreteBucket)",
                ingredientsOrSource: "Klinker = 2× Kireçtaşı + 1× Kil (MasonryKiln 1450°C + Deri Körük) | Öğütme = 2× Klinker -> 4× PortlandCementBag | Taze Beton = 1× Çimento/Klinker + 1× Kum + 1× Taş/Agrega + Su.",
                toolOrKeybind: "MasonryKiln (1450°C) -> El Değirmeni / Taşçı Tezgâhı / Yel Değirmeni -> Beton Karıştırma Teknesi ([E] Taze Beton)",
                stepByStepGuide: "1) MasonryKiln'de [Shift+E] ile Çimento Klinkeri seçin, Deri Körük takıp 1450 °C'de sinterleyin. 2) Çıkan Çimento Klinkerini El Değirmeninde (HandQuernStone), Taşçı Tezgâhında ([Shift+E] Portland Çimentosu) veya Yel Değirmeninde öğütüp PortlandCementBag elde edin. 3) Beton Karıştırma Teknesine (ConcreteMixingTrough) Matara/Kova ile su dökün ve [E] ile 4× Taze Portland Betonu Kovası (FreshConcreteBucket) karıştırın. 4) Nurse-Saul (ASTM C1074) Kürü: Yan kalıp 90 sn (%22.5), döşeme altı Ahşap Takozlu Dikme (TimberWedgeShoringProp) 300 sn (%75) dolunca sökülür; Demir Şişleme Çubuğu (IronTampingRod) veya Rezonans Sıkıştırma Asası (ResonanceCompactionStaff) ile şişlenmeyen beton %55 dayanımda kalır, 0 °C altında hidratasyon durur!")
        };

        // =====================================================================
        // SEKME 2: [I] ÇANTA BEZİ & [R] TAŞ YONTMA TARİFLERİ
        // =====================================================================
        private static readonly SurvivalRecipeBookEntry[] Tab1CraftingEntries =
        {
            new(
                id: "craft_knapping_4_heads",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[R] Fiziksel Taş Yontma",
                title: "4 Taş Alet Başlığı: Kazma, Balta, Bıçak ve Çekiç Başı",
                ingredientsOrSource: "Yerde 1x Kaba Taş Parçası (veya kaya bloğu) + Envanterde/Elde 1x Çakmaktaşı (FlintStone).",
                toolOrKeybind: "Yerdeki Taşa Bak (<= 3.2m) + [R] -> Şablon [1..4] Seç -> [Sol Tık] Yont -> [E] Al",
                stepByStepGuide: "Yerdeki taşa bakıp [R] tuşuna basarak 4 şablondan birini seç: [1] Taş Kazma Başı, [2] Taş Balta Başı, [3] Keskin Taş Bıçak Ağzı, [4] Ağır Taş Çekiç Başı. Çizgi dışındaki fazlalık hücrelere [Sol Tık] ile vurup kır; çizgi içine vurmamaya dikkat ederek (%35..%100 kalite) tamamlanınca [E] ile başlığı al."),

            new(
                id: "craft_primitive_pickaxe",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çanta Ortası (T1 Alet)",
                title: "İlkel Taş Kazma (StonePickaxe — T1)",
                ingredientsOrSource: "1x Yontulmuş Taş Kazma Başı + 1x Kuru Dal + 1x Bitki Lifi",
                toolOrKeybind: "[I] Çantayı Aç -> Parçaları Ortaya [Sol Tık] Koy -> [R / İple Bağla]",
                stepByStepGuide: "Yontulmuş kazma başlığının %Kalite ve 64-bit kırık izi DNA'sı üretilen kazmaya birebir geçer. Sığ kaya katmanlarını, Doğal Kuvarsı ve Bakır, Kalay ile ilk Demir Cevheri damarlarını kazmak için kullanılır."),

            new(
                id: "craft_primitive_axe",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çanta Ortası (T1 Alet)",
                title: "İlkel Taş Balta (StoneAxe — T1)",
                ingredientsOrSource: "1x Yontulmuş Taş Balta Başı + 1x Kuru Dal + 1x Bitki Lifi",
                toolOrKeybind: "[I] Çantayı Aç -> Parçaları Ortaya [Sol Tık] Koy -> [R / İple Bağla]",
                stepByStepGuide: "Ağaçları kesip devirmek ve yerde yatan devrilmiş ağaç kütüklerini [Sol Tık] ile Yarılmış Odun (SplitFirewood) parçalarına ayırmak için kullanılır."),

            new(
                id: "craft_primitive_knife_spear_shovel",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çanta Ortası (Silah & Kazı)",
                title: "İlkel Taş Bıçak / Mızrak & Kürek İşlevi",
                ingredientsOrSource: "1x Yontulmuş Taş Bıçak Ağzı + 1x Kuru Dal + 1x Bitki Lifi (Lif: 2 Yaprak -> 1 Lif veya Çalıdan [E])",
                toolOrKeybind: "[I] Çanta Ortasında [R / İple Bağla] | Yumuşak Zemin Kazısı: Sol Ctrl + [E] veya Kazma/Kürek",
                stepByStepGuide: "Keskin taş ağız Kuru Dal ve Bitki Lifi ile bağlanarak yakın dövüş, mızrak/bıçak saplama ve canlı avlama (Ham Deri & Çiğ Et) silahı üretilir. Toprak, ıslak kil ve kuru kum kazısı ise Sol Ctrl + [E] avuçla kazma veya kazma/kürek darbesiyle yapılır."),

            new(
                id: "craft_stone_hammer",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çanta Ortası (Demircilik)",
                title: "Taş Çekiç (ToolStoneHammer)",
                ingredientsOrSource: "1x Kaba Taş (Yontulmuş Taş Çekiç Başı) + 1x Kuru Dal + 1-2x Bitki Lifi",
                toolOrKeybind: "[R] Şablon 4 (Çekiç Başı) -> [I] Çanta Ortasında Dal + Lif ile [R / İple Bağla]",
                stepByStepGuide: "Demir Çağına geçişin kilit aletidir: 1) Kavrulmuş cevheri düz kayada 3 vuruşta Cevher Tozuna kırar, 2) İzabe Fırını ön kil tıkacını [Sol Tık] ile kırar, 3) 1180 °C Akkor Sünger Demiri örste/düz taşta 8 darbede Dövme Demir Külçesine döver."),

            new(
                id: "craft_clay_tuyere",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Seramik Kalıplama",
                title: "Çiğ Kil Hava Borusu (ClayTuyerePipe)",
                ingredientsOrSource: "2x Kil Topağı (ClayLump) + 1x Kum Öbeği (SandPile)",
                toolOrKeybind: "[I] Çanta Ortasına 2 Kil + 1 Kum Koy -> [R / İple Bağla] -> Kamp Ateşinde 12 sn Pişir",
                stepByStepGuide: "Çanta ortasında çiğ olarak şekillendirilir. İzabe Fırınının yan deliğine [Sağ Tık] ile takılabilmesi için önce yanan Kamp Ateşine [Sağ Tık] ile konulup 12 saniye pişirilerek seramikleştirilmelidir!"),

            new(
                id: "craft_clay_crucible",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Seramik Kalıplama",
                title: "Çiğ Kil Pota (ClayCruciblePot)",
                ingredientsOrSource: "3x Kil Topağı (ClayLump) + 1x Kum Öbeği (SandPile) (veya 2x Kil + 2x Kum)",
                toolOrKeybind: "[I] Çanta Ortasına 3 Kil + 1 Kum Koy -> [R / İple Bağla] -> Kamp Ateşinde 12 sn Pişir",
                stepByStepGuide: "Kamp Ateşinde 12 sn pişirildikten sonra İzabe Fırınına [Sağ Tık] ile yerleştirilir. Fırın içinde 1085 °C'de Kırılmış Bakır Cevherini eritip 2x Saf Bakır Külçe dökmek için kullanılır."),

            new(
                id: "craft_leather_bellows",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] İzabe Donanımı",
                title: "Deri Körük (LeatherBellows)",
                ingredientsOrSource: "2x Ham Deri (RawHide) + 2x Kuru Dal / Yarılmış Odun + 2x Bitki Lifi",
                toolOrKeybind: "[I] Çanta Ortasına 2 Deri + 2 Dal/Odun + 2 Lif Koy -> [R / İple Bağla]",
                stepByStepGuide: "İzabe Fırınına Pişmiş Kil Hava Borusu (Tuyere) takıldıktan sonra üzerine [Sağ Tık] ile monte edilir. Fırın yanarken [E] ile ritmik pompalanarak sıcaklığı 795 °C doğal çekiş sınırından 1250+ °C'ye çıkarır."),

            new(
                id: "craft_wooden_wheel_and_bucket",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Tekerlek & Kova",
                title: "Ahşap Tekerlek (WoodenWheel) & İlkel Ahşap Su Kovası",
                ingredientsOrSource: "Ahşap Tekerlek = 3x Odun/Dal (Yarma Odun, Kuru Dal, Kalas veya Meşe Odunu) + 2x Bitki Lifi | Su Kovası = 2x Yarma Odun + 2x Bitki Lifi",
                toolOrKeybind: "[I] Çantayı Aç -> Ortadaki Beze 3x Odun/Dal + 2x Lif Koy -> [Sol Tık / R] Bağla",
                stepByStepGuide: "1) [I] tuşuyla bez çantanı aç. 2) Çantadan veya kemerden toplam 3 adet Odun/Dal (Kuru Dal, baltayla yarılmış Odun, Kalas veya Meşe Kütüğü) ve 2 adet Bitki Lifini [Sol Tık] ile orta daireye koy. 3) 'HAZIR: Ahşap Tekerlek' yazısı çıkınca üstüne [Sol Tık] yap veya [R] tuşuna bas! 4) Kütük El Arabası (Log Arch) için 2 adet Ahşap Tekerlek üretip yere sol/sağ tekerlek yuvalarına diz. (Not: Dal koymadan tam 2x Yarma Odun + 2x Lif koyarsan İlkel Ahşap Su Kovası verir.)"),

            new(
                id: "craft_t2_iron_tools",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] T2 Demir Çağı Aletleri",
                title: "T2 Dövme Demir Kazma / Balta / Çekiç / Uzun Kılıç",
                ingredientsOrSource: "1..3x Dövme Demir Külçesi (WroughtIronBar) + 1x Dal/Odun + 1x Bitki Lifi (Kazma: 1 Külçe, Balta/Çekiç: 2 Külçe, Kılıç: 3 Külçe)",
                toolOrKeybind: "[I] Çanta Ortasına Dövme Demir Külçesi + Dal/Odun + Lif Koy -> [R / İple Bağla]",
                stepByStepGuide: "Örste 8 darbede dövülen Dövme Demir Külçesi (Lama) çanta ortasında sap ve lifle bağlanarak T2 Demir Kazma (1 Külçe + 1 Dal/Odun + 1 Lif), T2 Demir Balta (2 Külçe + 1 Dal + 1 Lif), T2 Demir Çekiç (2 Külçe + 1 Odun + 1 Lif) ve T2 Demir Kılıç (3 Külçe + 1 Dal/Odun + 1 Lif) üretilir."),

            new(
                id: "craft_bandage_and_kits",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] İlk Yardım & Kitler",
                title: "Bitkisel Sargı Bezi & Taşınabilir İstasyon Kitleri",
                ingredientsOrSource: "Sargı Bezi = 2x Yaprak + 2x Lif | Kamp Ateşi Kiti = 3x Dal + 2x Çakmaktaşı + 1x Lif | Taş Ocak Kiti = 5x Taş + 2x Dal + 1x Toprak",
                toolOrKeybind: "[I] Çanta Ortası veya 3'lü Birleştirme Yuvası -> [R / İple Bağla]",
                stepByStepGuide: "Bitkisel Sargı Bezi kanamayı durdurur ve can yeniler. İstasyon kitleri ise acil durumda çantada hazır taşınabilen alternatif kurulum paketleridir."),

            new(
                id: "craft_windmill_sail_panel",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Değirmen Kanadı",
                title: "Yel Değirmeni Yelken Kanadı (1× Ham Deri + 2× Kuru Dal + 2× Bitki Lifi)",
                ingredientsOrSource: "1x Ham Deri (RawHide) + 2x Kuru Dal (Stick) + 2x Bitki Lifi (PlantFiber).",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla] -> Yere [Sağ Tık] ile 4 Adet Diz -> [T] Yel Değirmeni",
                stepByStepGuide: "[T] Fiziksel Yel Değirmeni rotorunu kurmak için 4 adet Yelken Kanadı üretip yere [Sağ Tık] ile dizin (4 Taş + 4 Odun/Dal/Teker + 4 Yelken Kanadı). Ayrıca fırtınada (> 8.5 rad/s) mekanik şerit freni [Shift+E] ile kilitlenmezse yırtılan değirmen kanatlarını [Sağ Tık] ile onarmak için kullanılır."),

            new(
                id: "craft_winter_layered_garments",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Katmanlı Kış Giysileri (clo)",
                title: "4 Kış Giysisi: Kumaş İçlik, Deri Rüzgârlık, Kürk Parka ve Kürk Çizme",
                ingredientsOrSource: "Kumaş İçlik (0.45 clo) = 6x Bitki Lifi | Deri Rüzgârlık (0.80 clo) = 2x Ham Deri + 2x Lif | Kürk Parka (1.45 clo) = 3x Ham Deri + 2x Lif | Kürk Çizme (1.45 clo) = 2x Ham Deri + 2x Yaprak + 2x Lif.",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla] -> [Sağ Tık] ile Zırh Yuvasına Kuşan",
                stepByStepGuide: "ISO 9920 clo yalıtım sistemi: Dokuma Kumaş İçlik (6× Lif) hızlı kurur. Yağlı Deri Rüzgârlık (2× Deri + 2× Lif) rüzgâr soğuğunu (Wind Chill) %88 keser. Ağır Kürk Parka (3× Deri + 2× Lif, 1.45 clo) ve Kürk Astarlı Çizme (2× Deri + 2× Yaprak + 2× Lif) dondurucu tipide normotermiyi korur."),

            new(
                id: "craft_four_sword_archetypes",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "4 Ayrı Kılıç Arketipi",
                title: "4 Bağımsız Kılıç Eşyası: Uzun Kılıç, Katana, Zweihänder (Ağır Kılıç) ve Rapier",
                ingredientsOrSource: "Uzun Kılıç (WeaponSword) = 3x Dövme Demir + 1x Dal + 1x Lif ([I] Çanta) | Rapier (WeaponRapier) = 2x Dövme Demir (Örs [E]) | Katana (WeaponKatana) = 3x Dövme Demir + 1x Odun Kömürü (Örs [E]) | Zweihänder (WeaponGreatsword) = 5x Dövme Demir (Örs [E]).",
                toolOrKeybind: "[I] Çanta Ortasında Bağlama veya Örs Yanında Dövme Demir Eldeyken [E] | Kemer [1..9] Seçimi",
                stepByStepGuide: "4 kılıç arketipi ayrı fiziksel envanter eşyalarıdır ([1] tuşu kılıç türünü döndürmez, doğrudan 1. kemer yuvasını kuşanır/kınına sokar): 1) Uzun Kılıç (1.85 kg, 175°/sn Turn Cap): Dengeli kesik ve Şövalye Riposte uyumu. 2) Katana (1.35 kg, 220°/sn): Hızlı kavisli namlu ve Iaido şimşek çekiş uyumu. 3) Zweihänder Ağır Kılıç (5.60 kg, 115°/sn): Yüksek postür kırma ve Çift El Yarma uyumu. 4) İnce Eskrim Kılıcı / Rapier (0.95 kg, 260°/sn): Çevik zırh delici Punta saplama uyumu."),

            new(
                id: "craft_ladder_scaffold_crane_chisel",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çatı Erişimi & Keski",
                title: "Ahşap El Merdiveni (3.4m), 2× İskele Kiti, Makaralı Vinç & Mikro-Keski",
                ingredientsOrSource: "El Merdiveni = 3x Dal + 2x Lif | 2× İskele Kiti = 4x Dal + 2x Kalas + 2x Lif | Makaralı Vinç = 3x Dal + 1x Halat & Makara + 2x Dövme Demir Çivi | Mikro-Keski = 1x Çakmaktaşı + 1x Taş Bıçak Ağzı + 1x Dal.",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla] | Kurulan İskele/Vinç/Rampa Sökümü: [K] Sök (%100 İade)",
                stepByStepGuide: "1) 0-Demir Ahşap El Merdiveni (3 Dal + 2 Lif): Çatı katına tırmanmak için 3.4m portatif el merdiveni. 2) 2× Modüler İskele (4 Dal + 2 Kalas + 2 Lif): Üst üste 8m+ istiflenebilen yürünür iskele modülü. 3) Makaralı Vinç (3 Dal + 1 Halat & Makara + 2 Çivi): 14.0m kaldırma yüksekliği sağlar. 4) Mikro-Keski: 4×4×4 mikro-voksel yontma aleti. Tüm kurulu şantiye düzenekleri [K] tuşuyla %100 iadeyle sökülür."),

            new(
                id: "craft_construction_hand_tools",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Marangoz & Sıva Aletleri",
                title: "0-Demir Sıva Malası, Taş Keser, Taş Kürek, Yarma Kaması, Kavela & El Testeresi",
                ingredientsOrSource: "Taş Kürek (1 Kaba Taş + 1 Dal + 1 Lif) | Taş Keser (1 Çakmaktaşı + 1 Dal + 1 Lif) | 4× Meşe Kavela (1 Çakmaktaşı + 1 Dal) | Ahşap Sıva Malası (1 Odun + 1 Dal + 1 Lif) | 4× Yarma Kaması (1 Odun + 1 Lif) | El Testeresi (1 Dövme Demir + 1 Kalas + 1 Lif).",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla]",
                stepByStepGuide: "Tamamı aktif [I] Çanta Bezi tarifleridir: Bıçkı Sehpasında 0-Demir Taş Keser veya Yarma Kamasıyla kütükten 2× kalas, Dövme Demir El Testeresiyle 4× ince kalas biçilir; Ahşap Sıva Malası ve Harç Teknesi (2 Odun + 1 Kil + 2 Lif) ile iç duvara kil sıva & kireç badana vurulur."),

            new(
                id: "craft_doors_windows_stairs_interior",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] / Bıçkı Yapı Kitleri",
                title: "Örgü Duvar, Dal Kapı, Pencere Kepengi, Saz Çatı, Yaprak Döşek, Bıçkı & Harç Teknesi",
                ingredientsOrSource: "2× Örgü Duvar (4 Dal + 2 Lif) | Örgü Dal Kapı (1 Odun + 3 Dal + 2 Lif) | Pencere Kepengi (2 Yaprak + 2 Dal + 1 Lif) | 2× Saz Çatı (4 Yaprak + 1 Dal + 2 Lif) | Yaprak Döşek (6 Yaprak + 2 Dal + 2 Lif) | Bıçkı Sehpası (2 Odun + 2 Dal + 2 Lif) | Harç Teknesi (2 Odun + 1 Kil + 2 Lif).",
                toolOrKeybind: "[I] Çanta / Bıçkı Sehpası ([E] / [Shift+E]) -> [E] Kapı/Kepenk Aç-Kapa | Şantiye Sökümü: [K] Sök",
                stepByStepGuide: "Kapılar, pencereler, düz/L/sarmal merdivenler, halat & makara, sandık, masa, su fıçısı, yağ kandili ve mekanik hızar Bıçkı Sehpasında [E] / [Shift+E] ile üretilir (çivi veya meşe kavela ile sabitlenir). Kurulu iskele, rampa ve vinç düzenekleri [K] tuşuyla %100 iade edilerek sökülür."),

            new(
                id: "craft_bent_nail_straightening",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Çivi Geri Dönüşümü",
                title: "Eğilmiş Demir Çivi Düzeltme (2× Eğik Çivi + 1× Çekiç -> 2× Dövme Demir Çivi)",
                ingredientsOrSource: "2x Eğilmiş Demir Çivi (BentIronNail) + 1x Taş Çekiç veya Demir Çekiç (Çekiç harcanmaz!).",
                toolOrKeybind: "[I] Çanta Bezi Ortasına 2 Eğik Çivi + 1 Çekiç Koy -> [R / İple Bağla]",
                stepByStepGuide: "Yapı sökümünden çıkan Eğilmiş Demir Çiviler atılmaz! [I] çanta ortasına en az 2 adet Eğik Demir Çivi ve 1 adet Taş/Demir Çekiç koyup bağladığınızda 2× sağlam Dövme Demir Çivi elde edersiniz; çekiciniz kesinlikle tüketilmez ve çanta ortasında kalır."),

            new(
                id: "craft_masonry_tools_and_centering",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Taşçı & Kemer Ekipmanları",
                title: "Taşçı Keskisi, Demir Mala, Kireç İpi, Şakul Terazisi, Kemer Kalıbı & Gergi Şeridi",
                ingredientsOrSource: "Taşçı Keskisi = 1 Dövme Demir + 1 Kaba Taş + 1 Odun/Dal | Demir Mala = 1 Dövme Demir + 1 Yarma Odun + 1 Lif | Kireç İpi = 1 Taş + 2 Dal + 2 Lif | Şakul Terazisi = 1 Taş + 1 Dal + 2 Lif | Kemer Kalıbı = 3 Kalas + 1 Dal + 2 Çivi (veya 1 Dövme Demir) | 4× Döşeme Gergi Şeridi = 2 Dövme Demir.",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla]",
                stepByStepGuide: "Taş ve tuğla yığma (Masonry) yapılar için tüm saha aletleri [I] Çanta Bezi ortasında üretilir: 1) Kireç İpi (1 Taş+2 Dal+2 Lif) ve Şakul Terazisi (1 Taş+1 Dal+2 Lif) duvar gönyesini ve dikliğini hizalar. 2) Taşçı Keskisi (1 Demir+1 Taş+1 Odun) Taşçı Tezgâhında tek darbede kesme taş ve kemer taşı yontar. 3) Demir Mala (1 Demir+1 Odun+1 Lif) şaşırtmalı harç duvar örer. 4) Ahşap Kemer Kalıbı (WoodenArchCentering) kilit taşı + kür sonrası [K] ile %100 iade alınır; Döşeme Gergi Şeridi (FloorJoistIronStrap) döşeme kirişini dış duvara bağlar."),

            new(
                id: "craft_rc_formwork_and_steel_cloth",
                tab: SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                categoryBadge: "[I] Kalıp, Çimento & Çelik",
                title: "Betonarme Kalıp (Ahşap Kalıp Tahtası / Kayar Kalıp), Çimento Öğütme, Çelik Donatı, H-Kiriş, Dikme & Şiş/Anahtar",
                ingredientsOrSource: "2× Ahşap Kalıp Tahtası (4 Kalas + 2 Çivi/Lif) | Kayar Kalıp (2 Kalıp + 2 Odun + 2 Çivi/Lama) | 4× Portland Çimentosu (2 Klinker + Çekiç/Taş) | 4× SteelRebarBundle (2 Çelik + Çekiç) | 2× H-Kolon (3 Çelik) | 2× X-Sac (2 Çelik) | 2× Ahşap Takozlu Dikme (2 Çelik + 2 Kalıp) | 2× Ankraj Bulon (1 Çelik + 2 Çivi) | 2× Çelik Halat (1 Çelik + 2 Lif) | Demir Şişleme Çubuğu (1 Çelik + 1 Lama + 2 Lif) | Demirci Lokma & Kama Anahtarı (1 Çelik + 1 Lama).",
                toolOrKeybind: "[I] Çanta Bezi Ortası -> [R / İple Bağla]  |  SteelRebarBench ([Shift+E] Profil, [E] İşle)",
                stepByStepGuide: "Betonarme ve Çelik İskelet parçalarının tamamı hem [I] Bez Örtüde hem de Çelik Hadde & Donatı Tezgâhında (SteelRebarBench) üretilebilir: TimberFormworkBoard ve SlidingEarthFormwork kalıpları [I] Bezinde birleştirilir; 1450°C Çimento Klinkeri El Değirmeni veya Çekiç/Taş ile PortlandCementBag'e öğütülür; SteelRebarBundle, TimberWedgeShoringProp, SteelAnchorBoltSet, SteelHBeamColumn, SteelGuyWireBrace, SteelXBraceAndDeck, IronTampingRod ve BlacksmithBoxSpannerAndDriftPin üretilir.")
        };

        // =====================================================================
        // SEKME 3: [T] ZİHİN İNŞASI YAPILARI
        // =====================================================================
        private static readonly SurvivalRecipeBookEntry[] Tab2MindStructuresEntries =
        {
            new(
                id: "mind_campfire",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [1] Isınma & Pişirme",
                title: "[T]->[1] Kamp Ateşi (Campfire)",
                ingredientsOrSource: "En alta >= 1x Yaprak Öbeği / Bitki Lifi (Kav) + Üzerine >= 3x Kuru Dal / Yarılmış Odun (Opsiyonel: Çevresine >= 4x Kaba Taş).",
                toolOrKeybind: "Yere [Sağ Tık] ile Diz -> [T] Zihin İnşası -> [1] Kamp Ateşi (veya [Sağ Tık / G] Silüet İpucu)",
                stepByStepGuide: "1) Eline Yaprak Öbeği veya Bitki Lifi alıp zemine [Sağ Tık] ile kav bırak. 2) Kavın üzerine/yanına (<= 0.85m) en az 3 adet Kuru Dal veya Odun [Sağ Tık] ile koy (dallar otomatik çadır eğimi alır). 3) İstersen çevresine >= 4 Kaba Taş dizerek +%15 yakıt/rüzgâr koruması kazan. 4) [T] -> [1] ile kümeni doğrula ve Çakmaktaşı ile 3 kez vurarak yak!"),

            new(
                id: "mind_charcoal_pit",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [2] Piroliz Ocağı",
                title: "[T]->[2] Odun Kömürü Ocağı (CharcoalPit)",
                ingredientsOrSource: "En az 4x Kuru Dal / Yarılmış Odun + En az 4x Toprak Topağı / Kil Topağı kümesi.",
                toolOrKeybind: "Yere [Sağ Tık] ile Diz -> [T] Zihin İnşası -> [2] Odun Kömürü Ocağı",
                stepByStepGuide: "1) Yere (~1.85m yarıçap içine) [Sağ Tık] ile en az 4 adet Yarılmış Odun veya Kuru Dal yığ. 2) Odunların yanıp kül olmaması için üzerini/çevresini en az 4 adet Toprak Topağı veya Kil Topağı ile ört. 3) [T] -> [2] bastığında dağınık yığın temizlenip tabanından kütük uçları görünen, tepe baca delikli 3B kubbeli toprak kömür ocağına dönüşür."),

            new(
                id: "mind_bloomery_furnace",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [3] 1250 °C Metalürji",
                title: "[T]->[3] Bloomery İzabe Fırını (BloomeryFurnace)",
                ingredientsOrSource: "En az 8x Kaba Taş Parçası + En az 6x Kil Topağı doğal kümesi (kule dikme şartı yoktur!).",
                toolOrKeybind: "Yere [Sağ Tık] ile Doğal Küme Halinde Ser -> [T] Zihin İnşası -> [3] İlkel İzabe Fırını",
                stepByStepGuide: "1) Yere (~1.85m yarıçap içine) [Sağ Tık] ile en az 8 adet Kaba Taş ve 6 adet Kil Topağı doğal şekilde bırak (üst üste kule dikmek gerekmez). 2) [T] -> [3] seçildiğinde küme mühürlenerek önü oyuncuya bakan taş kemerli kaideli, konik silindirik kil bacalı ve yan üfleme yuvalı gerçek 3B Bloomery İzabe Fırınına dönüşür."),

            new(
                id: "mind_wooden_wheelbarrow",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [4] 36 Yuvalı Lojistik",
                title: "[T]->[4] 36 Yuvalı Ahşap El Arabası (WoodenWheelbarrow)",
                ingredientsOrSource: "1x Ahşap Tekerlek + En az 4-6x Odun/Dal (en az 2 Yarılmış Odun + 2 Kuru Dal) + 2x Bitki Lifi.",
                toolOrKeybind: "Yere [Sağ Tık] ile Diz -> [T] Zihin İnşası -> [4] Ahşap El Arabası",
                stepByStepGuide: "1) Önce [I] çantada 1x Ahşap Tekerlek üret ve [Sağ Tık] ile yere koy. 2) Arkasına tekne ve tutma kolları için Yarılmış Odun + Kuru Dal ve bağlamak için 2x Bitki Lifi diz. 3) [T] -> [4] ile mühürlendiğinde 36 yuvalı gerçek 3B Ahşap El Arabası oluşur; kasasına [Sağ Tık] ile yük koyup [E] ile geri alabilir, arka kollarına bakıp [E] ile sürebilirsin."),

            new(
                id: "mind_physical_windmill_grinder",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [5] Rüzgâr & Öğütme",
                title: "[T]->[5] Fiziksel Yel Değirmeni: 4 Taş Kaide + 4 Ahşap Direk + 4 Yelken Kanat, Betz Verimi ve [Shift+E] Fırtına Freni",
                ingredientsOrSource: "En az 4x Kaba Taş / Taş Kaide + 4x Ahşap Direk / Odun / Çark + 4x Yel Değirmeni Yelken Kanadı (veya 4x Kumaş/Deri + 4x Sopa).",
                toolOrKeybind: "Yere [Sağ Tık] ile Diz -> [T] Zihin İnşası -> [5] Yel Değirmeni | Yükle: [Sağ Tık] | Topla: [E] | Fren: [Shift+E]",
                stepByStepGuide: "1) Hellmann irtifa profili gereği rüzgâr tepelerde vadiden >= 1.3x güçlü eser; duvar arkası rüzgâr gölgesinden ve diğer değirmenlerin 14m iz konisinden kaçınarak açık sırta 4 Taş + 4 Ahşap + 4 Yelken Kanat dizip [T] -> [5] ile mühürle. 2) Betz sınırı (Cp <= 0.34 < 16/27) ve cos^2(Δψ) yönelim torkuyla dönen değirmene [Sağ Tık] ile Tahıl (6.000 J -> 2x Un), Ham Cevher (14.000 J -> Zengin Cevher Tozu) veya Mermer/Kalker (9.000 J -> 2x Kalsiyum Akı Tozu) yükle, [E] ile topla. 3) Şiddetli fırtınada (> 8.5 rad/s) kumaş yelkenlerin yırtılmaması için [Shift+E] ile mekanik şerit frenini kilitle!"),

            new(
                id: "mind_timber_log_structures",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [6..9] Ekol 1 Kütük İnşa",
                title: "[T]->[6..9] Ekol 1 Kertikli Kütük Yığma: 1:1 Hacimli Önizleme, Semer/Kırlangıç Kertik ve Chinking",
                ingredientsOrSource: "Devrilmiş 2m Ağaç Kütükleri (FallenTreeLog) — [E] ile omuzda taşınır (+32 kg) veya Şantiye Yığınından (r <= 8m) otomatik beslenir.",
                toolOrKeybind: "Kütüğü [E] Omuzla -> [R] Yön | [Shift+R] Kertik/Kalınlık | [Sol Tık] 1-2 Vuruşla Kilitle | [ESC/Q/RMB] Anında İptal",
                stepByStepGuide: "Baltayla kestiğin 2m kütükler 1:1 gerçek çapta (%70 doğal ahşap rengi + 4 kademeli Yeşil/Sarı/Turuncu/Kırmızı stres halkası; incecik mavi çubuk yok!) önizlenir. Havada desteksiz veya köşe kertiği (Semer/Kırlangıç) olmadan kütük duramaz; köşede dik açılı 1-2 balta darbesiyle kilitlenir. Sıcak kapalı iç mekân (SealFactor >= 0.70) için kütük aralıkları Yosun/Kil Derz Dolgusu (Chinking) ile mühürlenmelidir."),

            new(
                id: "mind_sotf_multimaterial_statics",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] 4 Ekol & Statik Graf",
                title: "[T] 4 Mimari Ekol (Kütük, Karkas, Taş Yığma, Anıtsal Kemer/Kubbe) ve Gerçek Yapısal Fizik",
                ingredientsOrSource: "Ekol 1 (Kütük/Dal <= 4m) | Ekol 2 (Ahşap Karkas + 45° Payanda <= 6.5m) | Ekol 3 (Taş Yığma + Kireç Harcı <= 8m kemer) | Ekol 4 (Kesme Taş/Mermer + Kemer/Tonoz/Kubbe + Demir Gergi <= 18m).",
                toolOrKeybind: "[T] Menü | [V]/[Shift+V] Parça | [G] Malzeme | [R]/[Shift+R] Döndür & Kalınlık | [Alt+Tekerlek] 15° İnce Açı | [ESC/Q/RMB] İptal",
                stepByStepGuide: "1) Ekol 1-4 Kuralları: Ekol 1'de köşe kertiği; Ekol 2'de Ahşap Kolon-Kiriş + 45° çapraz rüzgâr payandası (yoksa fırtınada devrilir); Ekol 3'te temel hendeği + kireç harcı (Karar A2: 240s yük taşıma / 600s tam kür, Cure < 0.45 ıslakken ağır kat binerse kayar) + >2.2m açıklıkta lento/tahfif kemeri; Ekol 4'te kemer kalıbı + Kilit Taşı (Keystone) + dış payanda veya Demir Gergi Çubuğu (IronTieRod) zorunludur. 2) Karar A1 Yıkım: Temelden tamamen kopuk (d_geo=65535) parça 0.0 sn'de anında düşer; aşırı yüklü (eta >= 1.0) yapı 1.5 sn çatırdama uyarısı sonrası 3B torkla çöker!"),

            new(
                id: "mind_building_stations_kilns",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] Aktif İstasyonlar",
                title: "Aktif Üretim İstasyonları: Kireç/Tuğla Fırını (MasonryKiln), Taşçı Tezgâhı, Harç Teknesi, Bıçkı & Yel Değirmeni",
                ingredientsOrSource: "MasonryKiln (4 Taş -> 900/950 °C) | MasonsChiselTable (2 Taş + Taşçı Keskisi) | Harç Teknesi ([I] 2 Odun + 1 Kil + 2 Lif) | Bıçkı Sehpası ([I] 2 Odun + 2 Dal + 2 Lif) | Kömür Ocağı | Bloomery | Yel Değirmeni.",
                toolOrKeybind: "İstasyon Etkileşimi: [E] Yükle / Yak / İşle / Al  |  [Shift+E] Profil Değiştir (Teknede: Kireç Söndür)  |  [K] Sök",
                stepByStepGuide: "Tam üretim zinciri: 1) MasonryKiln [Shift+E] ile Sönmemiş Kireç (900 °C), Pişmiş Tuğla (950 °C) veya Terracotta Kiremit (950 °C) profilini seçer; hammadde + yakıt yükleyip Çakmaktaşı ile yakılır. 2) Harç Teknesinde [Shift+E] Sönmemiş Kireci suyla söndürerek Sönmüş Kireç Macunu üretir; [E] ile Kireç Harcı, Pişmiş Tuğla eldeyken [E] ile su geçirmez Horasan Harcı (180s/450s) ve Kil Sıva yoğurur. 3) MasonsChiselTable taş ve mermeri Kesme Taş / Kemer Taşına yontar."),

            new(
                id: "mind_masonry_kiln_chisel_horasan",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "Faz 3.3 Taş & Tuğla Zinciri",
                title: "MasonryKiln, MasonsChiselTable & MortarSlakingTrough: Kireç -> Horasan -> Heyman Kemer İnşası",
                ingredientsOrSource: "Kireç Fırını: 2× Kireçtaşı (900°C -> QuicklimePowder) veya 2× Kil + 1× Kum (950°C -> FiredClayBrick / RoofClayTile) | Kireç Söndürme Teknesi: QuicklimePowder + Su ([Shift+E] -> SlakedLimePaste) -> +Kum ([E] -> Kireç Harcı) veya +Pişmiş Tuğla ([E] -> Horasan Harcı) | Taşçı Tezgâhı: Kaba Taş/Mermer -> CutAshlarStone.",
                toolOrKeybind: "[E] Hammadde Yükle / İşle / Ürün Al | [Shift+E] Profil Değiştir / Kireç Söndür | Kemer Kalıbı: Kilit Taşı + Kür (>=0.45) Sonrası [K] İade",
                stepByStepGuide: "1) MasonryKiln'de Kireçtaşı yakıp QuicklimePowder, Kil+Kum pişirip FiredClayBrick ve RoofClayTile elde edin ([Shift+E] profil, [E] yükle/yak/al). 2) MortarSlakingTrough'a kova/matara ile su dökün, [Shift+E] ile QuicklimePowder'ı söndürüp SlakedLimePaste yapın; [E] ile Kireç Harcı kovası veya elinizde Pişmiş Tuğla tutarken [E] ile su geçirmez Horasan Harcı (180s/450s) karın. 3) MasonsChiselTable'da Taşçı Keskisi (ToolMasonChisel) ile tek vuruşta Kesme Taş / Kemer Taşı (CutAshlarStone) yontun. 4) Şantiyede > 2.20m açıklık için önce WoodenArchCentering kurup taşları dizin, tepeye ArchKeystone çakın, harç CureRatio >= 0.45 olunca kalıbı [K] ile %100 iade sökün!"),

            new(
                id: "mind_site_logistics_scaffold_crane",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] Şantiye Lojistiği",
                title: "Ahşap El Merdiveni, Şantiye Yığını (8m / 14m), Yürünebilir İskele, Gin Pole Vinç & El Arabası",
                ingredientsOrSource: "El Merdiveni ([I] 3 Dal + 2 Lif) | İskele (4 Dal/Odun veya [I] 4 Dal + 2 Kalas + 2 Lif -> 2×) | Gin Pole / Makaralı Vinç (2 Direk + 2 Lif veya [I] 3 Dal + 1 Makara + 2 Çivi) | Şantiye Yığını (r <= 8m / Vinçle 14m).",
                toolOrKeybind: "El Arabası [E] Sür | İskele / Rampa / Vinç Sökümü: [K] Sök (%100 İade) | Vinç [E] Yakala & Kaldır",
                stepByStepGuide: "1) El Merdiveni (3.4m) ve üst üste istiflenebilir Ahşap İskele (2×2×2m, iç merdivenli ve korkuluklu) çatı katlarına güvenli erişim sağlar. 2) El Arabası (36 yuva) ve Kütük El Arabası ağır kütükleri taşır. 3) Gin Pole / Makaralı Vinç ağır tomrukları 10.5m–14.0m yüksekliğe kaldırır. 4) Tüm kurulu şantiye düzenekleri yanlışlıkla sökülmemesi için [K] Sök tuşuyla %100 iadeyle toplanır."),

            new(
                id: "mind_interior_fireplace_workshops",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "İç Mekân & Atölye (1.20 m)",
                title: "Merdiven Boşluğu (>= 1.95 m), Şömine/Baca Çekişi ve Bina İçi Atölye Yangın Kuralları (1.20 m)",
                ingredientsOrSource: "Merdiven Boşluğu (>= 1.95 m kafa boşluğu) | Taş Şömine (8 Taş + 4 Kil) | Yatak / Döşek (>= 2.0 m tavan).",
                toolOrKeybind: "Kapı/Kepenk: [E] Aç/Kapa, [Shift+E] Sürgü Kilitle | Yatak: [E] SpawnPoint | Fırın/Ateş: [Shift+E] Söndür",
                stepByStepGuide: "1) Çok Katlı Merdiven: Üst döşemede merdiven açıklığı bırakıldığında >= 1.95 m net kafa açıklığı sağlanır. 2) Şömine & Baca: Bacalı şömine kapalı odayı +18..+26 °C ısıtır ve CO üretmez; bacasız açık ateş kapalı odada duman ve 3.0x O2 tüketimi yaratır. 3) Atölye Bina İçi Kuralları: Kömür Ocağı kapalı odada kesinlikle yasaktır (açık/sundurma gerekir). Bloomery (1250 °C) bina içinde yalnızca taş/kaya zeminde, üstte baca/menfez varken ve yanıcı ahşap duvardan >= 1.20 m uzakta kurulabilir."),

            new(
                id: "mind_6tabs_9schools_and_load_redistribution",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] İnşa & Yük Paylaşımı",
                title: "[T] Zihin İnşası Sekmeleri, Yapısal Yük Paylaşımı & Ek Destekle Tadilat",
                ingredientsOrSource: "[1] Ev Planı [N] | [2] İlkel & Şantiye | [3] Kapı, Mobilya & Ocaklar | [4] Tarifler & Rehber [B].",
                toolOrKeybind: "[T] İnşa Menüsü | [V] Varyant | [R] Döndür | [Sol Tık] Plan/İnşa | [Sağ Tık] Kılavuz/Birim | [K] Sök",
                stepByStepGuide: "1) Yük Yeniden Dağılımı (Redundant Load Path): Bir sütun kırıldığında bina körlemesine çökmez; yük komşu sağlam sütunlara aktarılır. eta_max < 1.0 kalırsa bina ayakta kalır; sınır aşılırsa yalnızca aşırı yüklü yerel kanat 1.5 sn çatırdama uyarısıyla çöker! 2) Şantiye Düzeneklerini Sökme: Kurulu İskele, Rampa veya Vinç düzeneklerini [K] Sök tuşuyla toplayabilirsiniz."),

            new(
                id: "mind_log_arch_cart_and_site_tools",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "[T] -> [2] İlkel & Şantiye",
                title: "[T]->[2] Kütük El Arabası (Log Arch), İskele, Parbuckle Rampa, Gin Pole Vinç, Bıçkı Sehpası & Taş Şömine",
                ingredientsOrSource: "Kütük El Arabası = 2x Ahşap Tekerlek ([I] Bezte 3 Odun/Dal + 2 Lif) + 2x Dal/Odun + 1x Lif | İskele = 4x Dal/Odun | Rampa = 2x Dal/Odun + 1x Lif | Vinç = 2x Dal/Odun + 2x Lif | Bıçkı Sehpası = 2x Dal/Odun | Taş Şömine = 4x Taş + 1x Kil | Yatak = 2x Dal/Odun + 2x Yaprak/Lif.",
                toolOrKeybind: "[T]->[2] Karta [Sol Tık] -> Kılavuz Koy -> Parçaları Yuvalara Diz -> 'Kümeyi Doğrula' | Sök: [K] Sök",
                stepByStepGuide: "1) Önce [I] çantada 3x Odun/Dal + 2x Bitki Lifi birleştirip 2 adet Ahşap Tekerlek üret. 2) [T] -> [2] İlkel & Şantiye sekmesinden Kütük El Arabasına [Sol Tık] yap ve yere materyal yuvalarını gösteren dış çizgi kılavuzu koy. 3) Sol/Sağ tekerlek halkalarının içine Ahşap Tekerlekleri, ortaya Dingil Dalı, öne Çekme Kolu Dalı ve merkeze Bitki Lifi diz. 4) Tüm yuvalar tamam olunca [T] içinden 'Kümeyi Doğrula' butonuna bas. 5) Kurulu iskele/rampa/vinç düzeneklerini iş bitince [K] Sök ile geri alın!"),

            new(
                id: "mind_steel_rebar_bench_and_rc_workflow",
                tab: SurvivalRecipeBookTab.MindBuildingStructures,
                categoryBadge: "Faz 3.4 Betonarme & Çelik",
                title: "SteelRebarBench (Çelik Hadde Tezgâhı), ConcreteMixingTrough Taze Beton & Betonarme / Çelik İskelet",
                ingredientsOrSource: "SteelRebarBench (2× Çelik/Demir Külçe) + Çekiç (ToolStoneHammer) | Beton Karma Teknesi (ConcreteMixingTrough: 1× PortlandCementBag + 1× Kum + 1× Taş/Agrega + Su -> 4× FreshConcreteBucket).",
                toolOrKeybind: "[B]->[3] Tezgâh Kur | [Shift+E] 9 Profil / Beton Modu Seç | [E] Yükle / İşle / Karıştır / Al | [K] Sök",
                stepByStepGuide: "1) SteelRebarBench üzerinde [Shift+E] ile 9 profilden birini seçin: SteelRebarBundle (Donatı), TimberShoringProp (Kalıp Dikmesi), SteelAnchorBoltSet (Ankraj), SteelHBeamColumn (H-Kolon), SteelGuyWireBrace (Halat Gergi), SteelXBraceAndDeck (X-Çapraz & Çelik Döşeme Tabliyesi), FloorJoistIronStrap, ResonanceCompactionStaff (Rezonans Sıkıştırma Asası) veya HeavyForgedSpanner (Dövme Somun Anahtarı). 2) [E] ile Çelik/Demir Külçe (+ kalıp dikmesi için TimberFormworkBoard) yükleyip çekiçle dövün ve alın (kömür/odun yüklüyse tek darbede sıcak döver). 3) Betonarme döşemede önce TimberShoringProp dikme ormanı kurun, donatıyı döşeyip FreshConcreteBucket dökün, ResonanceCompactionStaff ile sıkıştırın (%100 mukavemet) ve 300 sn (%75 kür) dolmadan dikmeyi sökmeyin! 4) Çelik karkasta Ankraj + H-Kolon + Halat Gergi + X-Çapraz/Tabliye kurup HeavyForgedSpanner ile tam tork kilitleyin.")
        };

        // =====================================================================
        // SEKME 4: DEMİRCİLİK, PİŞİRME & KRİSTAL (ADIM ADIM REHBER)
        // =====================================================================
        private static readonly SurvivalRecipeBookEntry[] Tab3GuideEntries =
        {
            new(
                id: "guide_cooking_meat",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Kamp Ateşi (12 sn)",
                title: "1. Et Pişirme (12 sn) ve Kamp Ateşi Yakıt Yönetimi",
                ingredientsOrSource: "Yanan Kamp Ateşi + Çiğ Et (FoodRawMeat) | Yakıt: Kuru Dal (+60 sn), Yarılmış Odun (+140 sn).",
                toolOrKeybind: "Çakmaktaşı ile 3x [Sol/Sağ Tık] Yak -> Çiğ Et ile [Sağ Tık] Koy -> 12 sn Sonra [E] Al",
                stepByStepGuide: "Kamp Ateşini Çakmaktaşıyla 3 vuruşta yak (180 sn başlangıç yakıtı; taş çember varsa +%15 bonus). Çiğ Eti [Sağ Tık] ile közlere koy: 12 sn sonunda altın-kahverengi Pişmiş Et olur ([E] ile al, +35 Can, +40 Enerji). DİKKAT: 26 sn'yi geçerse kömürleşip yanar!"),

            new(
                id: "guide_clay_firing",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Seramik Pişirme (12 sn)",
                title: "2. Çiğ Kil Hava Borusu ve Kil Pota Pişirme (12 sn)",
                ingredientsOrSource: "Yanan Kamp Ateşi + Çiğ Kil Hava Borusu (2 Kil + 1 Kum) veya Çiğ Kil Pota (3 Kil + 1 Kum).",
                toolOrKeybind: "Yanan Kamp Ateşine [Sağ Tık] ile Koy -> 12 sn Bekle -> [E] ile Pişmiş Seramik Al",
                stepByStepGuide: "[I] çantada şekillendirilen kil boru ve pota başlangıçta çiğdir (FlagUnfiredClay) ve doğrudan fırına takılamaz. Yanan Kamp Ateşine [Sağ Tık] ile koyup 12 sn pişirerek dayanıklı seramiğe dönüştürdükten sonra [E] ile al."),

            new(
                id: "guide_ore_roast_and_crush",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Cevher Hazırlama",
                title: "3. Cevher Kavurma (10 sn) ve Taş Çekiçle 3 Vuruşta Kırma",
                ingredientsOrSource: "Ham Bakır / Demir Cevheri + Yanan Kamp Ateşi + Düz Kaya/Örs + Taş Çekiç.",
                toolOrKeybind: "Ateşe [Sağ Tık] (10 sn) -> [E] Al -> Düz Kayaya [Sağ Tık] Koy -> Taş Çekiçle 3x [Sol Tık]",
                stepByStepGuide: "Ham cevheri Kamp Ateşinde 10 sn kavurup [E] ile Kavrulmuş Cevher olarak al. Düz bir kayaya veya Örse [Sağ Tık] ile yerleştirip Taş Çekiçle 3 kez [Sol Tık] vurduğunda 2x Kırılmış Cevher Tozu (CrushedOrePowder) verir ve fırında en yüksek hızda (1.00x) erir."),

            new(
                id: "guide_charcoal_pyrolysis",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Piroliz (28 sn)",
                title: "4. Kömür Ocağı Pirolizi (28 sn — Erken Açma Uyarısı!)",
                ingredientsOrSource: "[T]->[2] Kubbeli Odun Kömürü Ocağı (>= 4 Odun/Dal + >= 4 Toprak/Kil) + Çakmaktaşı.",
                toolOrKeybind: "Çakmaktaşı ile 2x [Sol/Sağ Tık] Tutuştur -> 28 sn Bekle (Mavi Duman) -> [E] Hasat Et",
                stepByStepGuide: "Çakmaktaşı ile 2 vuruşta tutuşturulan ocak 28 sn boyunca kalın gri duman çıkararak için için yanar. KRİTİK: 28 sn dolmadan [E] ile erken açarsan içeri oksijen girer ve tüm odunlar KÜL olur! Duman ince maviye döndüğünde [E] ile açarak 6-8x Odun Kömürü topla."),

            new(
                id: "guide_bloomery_charging",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "İzabe Fırını Yükleme",
                title: "5. İzabe Fırınına Boru + Körük + Kömür + Cevher (Kırılmış/Kavrulmuş/Ham/Blok) Yükleme",
                ingredientsOrSource: "Pişmiş Kil Hava Borusu + Deri Körük (+ Bakır için Pişmiş Kil Pota) + Odun Kömürü + Bakır/Demir Cevheri.",
                toolOrKeybind: "Fırına [Sağ Tık] ile Donanım, Odun Kömürü ve Cevher Yükle",
                stepByStepGuide: "Fırına sırasıyla [Sağ Tık] ile Pişmiş Kil Hava Borusu ve Deri Körük (Bakır için ayrıca Pişmiş Kil Pota) tak. Üstten [Sağ Tık] ile Odun Kömürü (maks 12) ve Bakır/Demir Cevheri (maks 8) doldur. Fırın hem Kırılmış Cevher Tozu (1.00x hız), hem Kavrulmuş Cevher (0.85x hız), hem de doğrudan Ham Cevher veya Cevher Bloğu (0.70x hız) kabul eder!"),

            new(
                id: "guide_bellows_and_plug",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "1250 °C İzabe & Tıkaç",
                title: "6. [E] Ritmik Körük Pompalama, 1250 °C Sünger Demir ve Ön Kil Tıkaç Kırma/Sıvama",
                ingredientsOrSource: "Yanan İzabe Fırını + [E] Körük Pompalama + Taş Çekiç/Kazma + 1x Kil Topağı (Yeniden Mühürleme).",
                toolOrKeybind: "[E / Boş El Sol Tık] Körük (~0.8 sn ritim) -> Çekiç/Kazma [Sol Tık] Ön Tıkacı Kır -> [E] Sünger Demir Al",
                stepByStepGuide: "Fırını Çakmaktaşıyla yakıp ~0.8 sn ritimle [E] basarak körüğü pompala (-1.8 EP). 1085 °C'de Bakır erir ([E] ile 2x Bakır Külçe al); 1230-1250 °C'de Demir indirgenir ve cüruf akar ([E] ile Cüruf al). İçeride Sünger Demir oluştuğunda Çekiç/Kazma ile ön alt kil tıkaca [Sol Tık] vurup kır ve [E] ile 1180 °C Akkor Sünger Demiri çıkar! Sonraki izabe için ön deliği 1x Kil Topağı + [Sağ Tık] ile yeniden sıva."),

            new(
                id: "guide_anvil_forging",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Sıcak Demircilik (8 Darbe)",
                title: "7. Örste veya Düz Kayada 8 Darbede Dövme Demir Külçesi",
                ingredientsOrSource: "1180 °C Akkor Sünger Demir (>= 720 °C) + Örs / Düz Kaya + Taş Çekiç.",
                toolOrKeybind: "Örse/Düz Kayaya [Sağ Tık] Koy -> Taş Çekiç ile 8x [Sol Tık] Döv -> [E] Dövme Demir Külçesi Al",
                stepByStepGuide: "Akkor Sünger Demiri soğumadan (>= 720 °C üstündeyken) Örse veya düz kayaya [Sağ Tık] ile koyup Taş Çekiçle 8 kez [Sol Tık] vurarak cürufu temizle -> Dövme Demir Külçesi (WroughtIronBar) hazır! Eğer 720 °C altına soğursa [E] ile alıp Kamp Ateşinde (8 sn) veya İzabe Fırınında (>= 850 °C) [Sağ Tık] ile yeniden ısıt."),

            new(
                id: "guide_extinguish_fire",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Yakıt Koruma",
                title: "8. [Shift+E] veya Su Dolu Kap ile Ateşi / Fırını Söndürme",
                ingredientsOrSource: "Yanan Kamp Ateşi veya Yanan İzabe Fırını | İsteğe Bağlı: Su Dolu Kap (SubId == 1).",
                toolOrKeybind: "Ateşe/Fırına Bakarken [Shift + E] Bas VEYA Su Dolu Kap ile [Sağ Tık] Yap",
                stepByStepGuide: "Yanmakta olan Kamp Ateşine veya İzabe Fırınına bakarken [Shift + E] tuşuna bastığında ya da elinde su dolu kap (Su Kovası / Matara / Kazan, SubId == 1) ile [Sağ Tık] yaptığında ateş anında söner (IsLit = false). Kalan yakıt/kömür ve pişirme/eritme ilerlemesi tamamen korunur!"),

            new(
                id: "guide_crystal_and_scatter",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "[C] Kristal & Karar A3 Sınırı",
                title: "9. [C] Kristal Evrimi (T0->T5), Doğal Arazi Fırçası ve Karar A3 İşlenmiş Blok Sınırı",
                ingredientsOrSource: "3x Doğal Kuvars (T0 -> T1) | T2..T5 Rezonans Kristali (T1 -> T2..T5) | Yalnızca ham doğal arazi (Toprak, Taş, Kireçtaşı ID=20).",
                toolOrKeybind: "[C] Kristal Aç/Yükselt | [V] Doğal <-> Mimari | [Shift+V / Alt+Tekerlek] Şekil | [Shift+B / Alt] Malzeme | [Shift+T] Vakum Çapı",
                stepByStepGuide: "3x Kuvarsı [C] ile yedirerek kristali T1'e uyandır; T2..T5 Rezonans Kristali ile kapasiteyi yükselt. [V] Doğal Arazi Fırçası <-> Mimari Blok geçişi yapar, [Shift+B] veya [Alt] sağ paletten malzeme seçer (Dodge tetiklemez), [Shift+T] vakum çapını değiştirir. KARAR A3 SINIRI: [C] Madde Kristali YALNIZCA ham doğal maddeleri (toprak, kum, ham taş, Kireçtaşı ID=20) vakumlayıp şekillendirebilir; asla tuğla, harçlı duvar, kertikli kütük veya işlenmiş blok (126..136) üretemez! Kristalle yapılan ham doğal barınaklar (Ekol 0) 0.45x zayıftır ve düşmanlar tarafından [C] ile vakumlanabilir; gerçek Ekol 1..4 yapıları ise [C] Kristal vakumuna %100 bağışıktır."),

            new(
                id: "guide_martial_stance_scrolls_and_posture",
                tab: SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                categoryBadge: "Parşömen, Duruş & Denge",
                title: "10. Kadim Dövüş Duruşu Parşömenleri (ScrollMartialStance), [G] Stil Kilidi, [X] Yarı-Kılıç ve Denge (Posture)",
                ingredientsOrSource: "4 Dövüş Parşömeni (SubId 0..3): Şövalye (HighGuard_VomTag), Iaido (Iaido_QuickDraw), Eskrim (Fencing_Punta) ve Çift El Yarma (TwoHand_Juggernaut).",
                toolOrKeybind: "Parşömen Elde [Sol/Sağ Tık]: Stili Öğren | [G]: Öğrenilen Stiller Arası Geçiş | [X]: Yarı-Kılıç (Halbschwert)",
                stepByStepGuide: "Başlangıçta yalnızca temel Şövalye Duruşu (HighGuard_VomTag) açıktır. Harabelerden, düello ustalarından veya [F4]+[Tab] katalogdan bulunan Dövüş Parşömenleri (ScrollMartialStance) elde [Sol/Sağ Tık] ile okunarak Iaido, Eskrim (Punta) ve Çift El Yarma stilleri kalıcı olarak öğrenilir; temiz vuruş ve kusursuz saptırmalar Ustalık (StanceMastery01) oranını artırır. Savaşta Can/Enerji barının üstünde görünen DENGE (POSTURE) barı 0'a düşerse 1.2 sn Gard Kırılması (Guard Break) oluşur; dar koridorlarda ve plaka zırhlara karşı [X] Yarı-Kılıç (Halbschwert) tutuşu sol eli orta namluya kaydırarak menzili ~0.60m'ye çeker ve zırh delmeyi 1.35x yükseltir.")
        };

        // =====================================================================
        // SEKME 5: HAVA & DENİZCİ TAHMİNİ (5 METEOROLOJİ ALETİ + PARATONER & REHBER)
        // =====================================================================
        private static readonly SurvivalRecipeBookEntry[] Tab4WeatherForecastEntries =
        {
            new(
                id: "weather_instruments_barometer_thermometer",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Meteoroloji Aletleri (1-2)",
                title: "1. Pirinç Aneroid Barometre (WeatherBarometer) & Termometre (WeatherThermometer)",
                ingredientsOrSource: "Barometre = 2x Bakır Külçesi + 1x Doğal Kuvars + 1x Yarılmış Odun | Termometre = 1x Doğal Kuvars + 1x Bakır Külçesi + 1x Kuru Dal.",
                toolOrKeybind: "[I] Çanta Bezi Ortasında [R / İple Bağla] -> Elde İncele veya [Sağ Tık] ile Yerleştir",
                stepByStepGuide: "Barometre (WeatherBarometer), istasyon basıncını hipsometrik formülle deniz seviyesine indirger (P0, hPa) ve 3 saatlik basınç değişimini (dP/3sa) ölçer; üzerindeki sabit pirinç referans ibresiyle basıncın yükseldiği (Rising), durgun kaldığı (Steady) veya düştüğü (Falling) okunur. Termometre (WeatherThermometer) ise anlık hava sıcaklığını (°C) ve son 24 saatlik Min/Maks izini kırmızı sıvı sütunuyla gösterir."),

            new(
                id: "weather_instruments_hygro_wind_raingauge",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Meteoroloji Aletleri (3-5)",
                title: "2. Higrometre/Psikrometre, Rüzgâr Gülü + Anemometre & Yağmur Ölçer (Plüviyometre)",
                ingredientsOrSource: "Higrometre = 1x Kuvars + 1x Lif + 1x Odun | Rüzgâr Gülü + Anemometre = 1x Dövme Demir + 1x Bakır + 2x Dal | Yağmur Ölçer = 1x Kuvars + 1x Kil + 1x Bakır.",
                toolOrKeybind: "[I] Çanta Bezi Ortasında [R / İple Bağla] | Yağmur Ölçer Sıfırlama: [E]",
                stepByStepGuide: "Higrometre/Psikrometre (WeatherHygrometer) kuru ve ıslak hazne sıcaklık farkından bağıl nemi (%RH), çiğ noktasını (Td) ve LCL bulut tabanını ölçer. Rüzgâr Gülü + Anemometre (WeatherWindVaneAnemometer) 8 yön pusulasını (K, KD, D, GD, G, GB, B, KB), rüzgâr hızını (m/s) ve Beaufort 0..12 kademesini gösterir. Yağmur Ölçer / Plüviyometre (WeatherRainGauge) açık gökyüzü altında biriken yağışı (mm) ölçer ve [E] ile sıfırlanır."),

            new(
                id: "weather_metal_lightning_rod",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Yıldırım Kalkanı (Paratoner)",
                title: "3. Metal Paratoner Direği (MetalLightningRod) ve CAPE Şimşek Koruması",
                ingredientsOrSource: "2x Bakır Külçesi (CopperIngot) + 1x Dövme Demir Külçesi (WroughtIronBar) + 1x Kaba Taş Parçası.",
                toolOrKeybind: "[I] Çanta Ortasında [R / İple Bağla] -> Çatıya / Yüksek Noktaya [Sağ Tık] ile Dik",
                stepByStepGuide: "Atmosfer hücresinde konvektif kararsızlık enerjisi CAPE > 1000 J/kg aşıldığında Cumulonimbus fırtına bulutları yıldırım düşürür ve mesafeye bağlı gecikmeli gök gürültüsü (d = 343 m/s * t_gecikme) üretir. Çatıya veya kamp yanına dikilen Metal Paratoner (MetalLightningRod), +24m pozitif öncü skoruyla 24m-32m koruma konisi içindeki tüm yıldırımları ahşap çatı ve ağaçlar yerine kendi üzerine çekip toprağa güvenle deşarj eder."),

            new(
                id: "weather_fitzroy_barometer_rules",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Amiral FitzRoy Yasaları",
                title: "4. Amiral Robert FitzRoy'un Barometre ve Termometre Okuma Kuralları",
                ingredientsOrSource: "Barometre (P0 ve dP/3sa) + Termometre (°C eğilimi) + Rüzgâr Gülü yönü.",
                toolOrKeybind: "Hızlı Düşüş (dP/3sa <= -1.6 hPa) = Fırtına/Yağış | Hızlı Yükseliş (dP/3sa >= +1.6 hPa) = Açan Hava",
                stepByStepGuide: "1) Barometre 3 saatte -1.6 hPa veya daha hızlı düşerken (dP/3sa <= -1.6) sıcaklık yükseliyor ve rüzgâr Güney/Lodos yönüne dönüyorsa nemli sıcak cephe ve sağanak/fırtına kesindir (FitzRoyStormWarning = true). 2) Barometre +1.6 hPa veya daha hızlı yükselirken (dP/3sa >= +1.6) sıcaklık düşüyorsa fırtına arkası berrak ve açık hava gelir. 3) Çok hızlı yükselen basınç ('Uzun süreli iyi hava yavaş yükselir') kısa süreli açmanın ardından yeni bir cephe getirebilir."),

            new(
                id: "weather_zambretti_az_forecaster",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Zambretti Kadranı (A..Z)",
                title: "5. Negretti & Zambra Zambretti Harf Sistemi (A..Z, 1..26 Tahmin Skalası)",
                ingredientsOrSource: "Deniz seviyesi basıncı P0 (950..1050 hPa) + 3 saatlik eğilim (Rising / Steady / Falling) + Mevsim & Rüzgâr.",
                toolOrKeybind: "A..G (1..7): Açık/İyileşen Hava | H..Q (8..17): Değişken/Bulutlu | R..Z (18..26): Yağış ve Fırtına",
                stepByStepGuide: "Zambretti kadranı 26 harften oluşur: Yükselen basınçta (dP/3sa >= +1.6 hPa) ibre A ('Yerleşik Açık ve Çok Güzel Hava') ile G ('İyileşen Açık Hava') arasında kalır. Durgun basınçta (|dP/3sa| < 1.6 hPa) mutlak basınca göre A..Z arası okunur. Hızlı düşen basınçta (dP/3sa <= -1.6 hPa) ise ibre R ('Yağışlı Hava') ile Z ('Şiddetli Fırtına ve Yoğun Sağanak Yağış!') arasına inerek açık ateşi çatı altına alma uyarısı verir."),

            new(
                id: "weather_beaufort_0_to_12_scale",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Beaufort Rüzgâr Ölçeği",
                title: "6. Beaufort 0..12 Rüzgâr Skalası ve Denizci/Kara Karşılıkları",
                ingredientsOrSource: "Anemometre kepçe dönüş hızı (m/s) -> B = clamp(round((v / 0.836)^(2/3)), 0, 12).",
                toolOrKeybind: "0 (< 0.5 m/s): Sakin / Durgun Deniz .. 6: Kuvvetli Meltem .. 8: Fırtına .. 12 (>= 32.7 m/s): Kasırga",
                stepByStepGuide: "Beaufort 0 (< 0.5 m/s): Sakin / Durgun Deniz, duman dik yükselir. Beaufort 1-3 (0.5-5.4 m/s): Esinti, Hafif ve Tatlı Meltem, yapraklar ve ince dallar sallanır. Beaufort 4-6 (5.5-13.8 m/s): Orta, Serin ve Kuvvetli Meltem, su yüzeyinde dalga genliği büyür. Beaufort 7-9 (13.9-24.4 m/s): Fırtınamsı Rüzgâr, Fırtına (Gale) ve Kuvvetli Fırtına. Beaufort 10-11 (24.5-32.6 m/s): Tam ve Şiddetli Fırtına. Beaufort 12 (>= 32.7 m/s): Kasırga (Hurricane)."),

            new(
                id: "weather_psychrometer_lcl_and_fire_shelter",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Psikrometre & LCL Bulut Tabanı",
                title: "7. Psikrometre ile Bulut Tabanı (LCL = 125 * (T - Td)), Yağış Tahmini ve Ateş Koruma",
                ingredientsOrSource: "Kuru Hazne Sıcaklığı (T, °C) + Çiğ Noktası (Td, °C) -> LCL = 125 * (T - Td) metre.",
                toolOrKeybind: "T - Td <= 2 °C -> Alçak Bulut & Yağış | Sağanak (>= 6 mm/sa) -> Açık Ateş ve Fırın Söner!",
                stepByStepGuide: "Psikrometre kuru (T) ve ıslak hazne (Tw) farkından bağıl nemi (%RH) ve çiğ noktasını (Td) bulur. Yükselen nemli havanın yoğuşma tabanı LCL = 125 * (T - Td) formülüyle hesaplanır: T ile Td birbirine yaklaştıkça bulut tabanı alçalır ve yağış başlar. DİKKAT: Üstü açık (HasOpenSkyAbove == true) Kamp Ateşi ve Bloomery İzabe Fırını hafif yağmurda zor ısınır, şiddetli yağmurda (>= 6.0 mm/sa) ise tamamen söner; üstüne çatı/sundurma inşa edilen ateşler sağanakta bile %100 yanmaya devam eder!"),

            new(
                id: "weather_clouds_and_red_sky_sailor_rule",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Bulutlar & Kızıl Ufuk",
                title: "8. Bulut Tipleri, Orografik Yağmur Gölgesi ve Denizci Kızıl Gökyüzü Kuralı",
                ingredientsOrSource: "3B Dünya-Uzayı Bulutları (Cumulus, Cirrus, Cumulonimbus) + Rayleigh Ufuk Saçılması.",
                toolOrKeybind: "\"Akşam kızıllığı güne iyilik, sabah kızıllığı fırtına habercisi\" (Rayleigh Optik Yolu)",
                stepByStepGuide: "1) Bulutlar: Yüksek ince tüy bulutlar (Cirrus) yaklaşan cephenin öncüsüdür; pamuksu Cumulus iyi havayı, koyu tabanlı dev örs bulutu Cumulonimbus ise yalnızca kendi 3B izdüşümü altına yağan sağanak ve şimşeği gösterir. 2) Orografi: Nemli rüzgâr dağın rüzgâr alan yamacına yağış bırakır, arka yamaçta kuru Föhn Yağmur Gölgesi oluşur. 3) Kızıl Gökyüzü Kuralı: Hava sistemleri batıdan doğuya ilerler; akşam batı ufku kızardığında batıdaki hava kuru ve açıktır (iyi hava geliyor), sabah doğu kızardığında ise batıdaki fırtına bulutları alttan aydınlanmaktadır (yağmur/fırtına yaklaşıyor)!"),

            new(
                id: "weather_wetbulb_snow_and_blizzard",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Kar Eşiği & Tipi (Tw)",
                title: "9. Yaş-Termometre (Tw) Kar Eşiği, Kar Savrulması ve Şimşekli Tipi (Thundersnow)",
                ingredientsOrSource: "Stull (2011) Islak Hazne Sıcaklığı Tw <= +1.2 °C (Kuru Kar <= -0.5 °C) + Rüzgâr >= 14 m/s (Tipi) + CAPE >= 450 J/kg.",
                toolOrKeybind: "Higrometre/Termometre Okuma | Çatı Sığınağı & Sundurma İnşası | [Shift+F11] Hava Test Kipi",
                stepByStepGuide: "1) Yaş-Termometre (Tw) Kar Eşiği: Kuru hava sıcaklığı +1.0 °C iken bile bağıl nem düşükse (%RH <= %40 -> Tw < -0.5 °C) yağış süblimleşme soğumasıyla kuru toz kar (Snow) olarak yağar. 2) Çatı & Savrulma: Çatı altlarına dikey kar yağmaz (ChunkSkyOcclusionMap256), fakat >= 7 m/s rüzgârda kar sırtlardan aşınıp duvar diplerine yığılır ve kamp ateşi/güneş ile eriyen kar önce toprağı nemlendirip (SoilMoisture) doygunlukta tatlı suya dönüşür. 3) Şimşekli Tipi (Thundersnow): Kar fırtınasında CAPE >= 450 J/kg aşıldığında nadir kış yıldırımı çakar; üzerinde metal zırh/silah taşıyan açıkta kalan oyuncunun yıldırım çekme riski 4.5 kata kadar artar (24m Paratoner konisi %100 korur)!"),

            new(
                id: "weather_windchill_clo_and_thermal_bridge",
                tab: SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                categoryBadge: "Wind Chill, clo & Termal Köprü",
                title: "10. Rüzgâr Soğuğu (Wind Chill), Duvar Siperi, Islak Giysi Donması ve Metal Termal Köprü",
                ingredientsOrSource: "JAG/TI Wind Chill (Ta <= 10 °C, V > 4.8 km/sa) + ISO 9920 Giysi Yalıtımı (clo) + UniqueEquipmentInstance İç Astar.",
                toolOrKeybind: "[Sol Ctrl] Çömelme (%68 Sürükleme Azaltma) | Duvar Siperi (Swind <= 0.20) | Kamp Ateşinde Kuruma",
                stepByStepGuide: "1) JAG/TI Wind Chill & Siper: -10 °C havada 18 m/s tipi rüzgârı hissedilen sıcaklığı -22 °C'ye düşürür; taş duvar arkasına geçmek (Swind <= 0.20) rüzgâr soğuğunu anında keser ve [Sol Ctrl] ile çömelmek fırtına sürüklemesini >%65 azaltır. 2) Giysi Yalıtımı (clo) & Donma: Kumaş (0.45 clo) ıslandığında yalıtımının %82'sini kaybeder ve dondurucu rüzgârda buz tutarak (FrozenStiffness01) hareket hızını %15 düşürür; Ağır Kürk Parka (1.45 clo) normotermiyi korur. 3) Metal Termal Köprü: < +5 °C soğukta astarsız çıplak metal zırh giymek > 40W iletim ısı kaybıyla (ThermalBridgePenaltyWatts) oyuncuyu hızla dondurur; metal zırha kürk veya deri iç astar takıldığında termal köprü cezası 0.0W olarak tamamen nötralize edilir!")
        };

        private static readonly SurvivalRecipeBookTabDefinition[] CachedTabs =
        {
            new(
                SurvivalRecipeBookTab.MaterialsAndResources,
                0,
                CachedTabTitles[0],
                CachedShortTabLabels[0],
                CachedTabSubtitles[0],
                Tab0MaterialsEntries),
            new(
                SurvivalRecipeBookTab.ClothAndKnappingRecipes,
                1,
                CachedTabTitles[1],
                CachedShortTabLabels[1],
                CachedTabSubtitles[1],
                Tab1CraftingEntries),
            new(
                SurvivalRecipeBookTab.MindBuildingStructures,
                2,
                CachedTabTitles[2],
                CachedShortTabLabels[2],
                CachedTabSubtitles[2],
                Tab2MindStructuresEntries),
            new(
                SurvivalRecipeBookTab.SmithingCookingAndCrystal,
                3,
                CachedTabTitles[3],
                CachedShortTabLabels[3],
                CachedTabSubtitles[3],
                Tab3GuideEntries),
            new(
                SurvivalRecipeBookTab.WeatherAndMaritimeForecast,
                4,
                CachedTabTitles[4],
                CachedShortTabLabels[4],
                CachedTabSubtitles[4],
                Tab4WeatherForecastEntries)
        };

        private static readonly SurvivalRecipeBookEntry[] CachedAllEntries = BuildAllEntries();

        private static SurvivalRecipeBookEntry[] BuildAllEntries()
        {
            int total = Tab0MaterialsEntries.Length +
                        Tab1CraftingEntries.Length +
                        Tab2MindStructuresEntries.Length +
                        Tab3GuideEntries.Length +
                        Tab4WeatherForecastEntries.Length;
            var all = new SurvivalRecipeBookEntry[total];
            int dst = 0;
            for (int t = 0; t < CachedTabs.Length; t++)
            {
                SurvivalRecipeBookEntry[] src = CachedTabs[t].Entries;
                Array.Copy(src, 0, all, dst, src.Length);
                dst += src.Length;
            }
            return all;
        }

        public static ReadOnlySpan<string> TabTitles => CachedTabTitles;
        public static ReadOnlySpan<string> ShortTabLabels => CachedShortTabLabels;
        public static ReadOnlySpan<SurvivalRecipeBookTabDefinition> Tabs => CachedTabs;
        public static ReadOnlySpan<SurvivalRecipeBookEntry> AllEntries => CachedAllEntries;
        public static int TotalEntryCount => CachedAllEntries.Length;

        public static int ClampTabIndex(int tabIndex) => Math.Clamp(tabIndex, 0, TabCount - 1);

        public static string GetTabTitle(int tabIndex) => CachedTabTitles[ClampTabIndex(tabIndex)];
        public static string GetTabTitle(SurvivalRecipeBookTab tab) => GetTabTitle((int)tab);

        public static string GetShortTabLabel(int tabIndex) => CachedShortTabLabels[ClampTabIndex(tabIndex)];
        public static string GetShortTabLabel(SurvivalRecipeBookTab tab) => GetShortTabLabel((int)tab);

        public static string GetTabSubtitle(int tabIndex) => CachedTabSubtitles[ClampTabIndex(tabIndex)];
        public static string GetTabSubtitle(SurvivalRecipeBookTab tab) => GetTabSubtitle((int)tab);

        public static SurvivalRecipeBookTabDefinition GetTabDefinition(int tabIndex) => CachedTabs[ClampTabIndex(tabIndex)];
        public static SurvivalRecipeBookTabDefinition GetTabDefinition(SurvivalRecipeBookTab tab) => GetTabDefinition((int)tab);

        public static ReadOnlySpan<SurvivalRecipeBookEntry> GetEntriesForTab(int tabIndex) => CachedTabs[ClampTabIndex(tabIndex)].Entries;
        public static ReadOnlySpan<SurvivalRecipeBookEntry> GetEntriesForTab(SurvivalRecipeBookTab tab) => GetEntriesForTab((int)tab);

        /// <summary>
        /// IMGUI ve 0-GC dongulerinin dogrudan indeksleyebilmesi icin onceden tahsis edilmis statik diziyi dondurur.
        /// </summary>
        public static SurvivalRecipeBookEntry[] GetEntriesArrayForTab(int tabIndex) => CachedTabs[ClampTabIndex(tabIndex)].Entries;
        public static SurvivalRecipeBookEntry[] GetEntriesArrayForTab(SurvivalRecipeBookTab tab) => GetEntriesArrayForTab((int)tab);

        public static ReadOnlySpan<CompiledRecipeRecord> GetModRegistryRecipes(ModRegistry? registry = null)
        {
            return (registry ?? ModRegistry.Shared).Recipes;
        }

        public static int CopyModRegistryRecipesForStation(
            string stationTag,
            Span<CompiledRecipeRecord> destination,
            ModRegistry? registry = null)
        {
            ModRegistry reg = registry ?? ModRegistry.Shared;
            uint hash = ModContentId.ComputeFnv1a32(string.IsNullOrWhiteSpace(stationTag) ? "cloth_mat" : stationTag.Trim().ToLowerInvariant());
            return reg.CopyRecipesByStation(hash, destination);
        }

        public static bool TryFindEntryById(string id, out SurvivalRecipeBookEntry entry)
        {
            if (!string.IsNullOrEmpty(id))
            {
                string lookupId = id switch
                {
                    _ when string.Equals(id, "mat_ores_all", StringComparison.OrdinalIgnoreCase) => "mat_metal_ores",
                    _ when string.Equals(id, "mind_windmill", StringComparison.OrdinalIgnoreCase) => "mind_physical_windmill_grinder",
                    _ when string.Equals(id, "craft_winter_garments", StringComparison.OrdinalIgnoreCase) => "craft_winter_layered_garments",
                    _ when string.Equals(id, "weather_snow_and_blizzard", StringComparison.OrdinalIgnoreCase) => "weather_wetbulb_snow_and_blizzard",
                    _ when string.Equals(id, "weather_windchill_and_clo", StringComparison.OrdinalIgnoreCase) => "weather_windchill_clo_and_thermal_bridge",
                    _ => id
                };
                for (int i = 0; i < CachedAllEntries.Length; i++)
                {
                    if (string.Equals(CachedAllEntries[i].Id, lookupId, StringComparison.OrdinalIgnoreCase))
                    {
                        entry = CachedAllEntries[i];
                        return true;
                    }
                }
            }
            entry = default;
            return false;
        }

        public static void SearchEntries(string? query, List<SurvivalRecipeBookEntry> destination)
        {
            destination.Clear();
            if (string.IsNullOrWhiteSpace(query))
            {
                for (int i = 0; i < CachedAllEntries.Length; i++)
                {
                    destination.Add(CachedAllEntries[i]);
                }
                return;
            }

            string trimmed = query.Trim();
            for (int i = 0; i < CachedAllEntries.Length; i++)
            {
                ref readonly SurvivalRecipeBookEntry e = ref CachedAllEntries[i];
                if ((!string.IsNullOrEmpty(e.Title) && e.Title.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(e.CategoryBadge) && e.CategoryBadge.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(e.IngredientsOrSource) && e.IngredientsOrSource.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(e.ToolOrKeybind) && e.ToolOrKeybind.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(e.StepByStepGuide) && e.StepByStepGuide.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrEmpty(e.Id) && e.Id.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    destination.Add(e);
                }
            }
        }
    }
}
