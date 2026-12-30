#nullable enable
using System;

namespace Stratocraft.Character
{
    /// <summary>
    /// [F2] Genel Test Menusu kategorileri.
    /// Kural 7: Oyuna yeni bir ozellik/istasyon/sistem eklendiginde buraya veya mevcut bir kategoriye
    /// yeni bir <see cref="F2TestScenarioId"/> kaydi ve calistirici dal eklenmelidir.
    /// </summary>
    public enum F2TestCategoryId : byte
    {
        BuildingSchools = 0,
        WoodAndMillingU1U3 = 1,
        BrickAndKilnU4 = 2,
        CarryPalletBenchDoorU2U5U6 = 3,
        SiteStationsAndLogisticsR1R6 = 4,
        WorldToolsAndModes = 5
    }

    public enum F2TestScenarioId : int
    {
        // U1 / U3 — Agac Turleri, 1:1 Cap & Kerf Kereste
        U1_ThickThinThickLogWallParkour = 101,
        U3_SawhorseAndMixedDiameterLogs = 102,
        U1_MultiSpeciesLogShowcase = 103,
        U3_SawhorsePartialKerfUnload = 111,
        U3_SawmillOmegaJamAndBundleOverflow = 112,
        U3_PendingFastening2of4Cancel = 113,
        U1_DecayWillowVsIronwoodRainPit = 114,
        U1_FireBurnRateAndPlasterShield = 115,
        U3_HingedDoorAndShoringDoubleConfirm = 116,

        // U4 — Tugla / Kiremit Kaliplama, Kurutma & Firin (ve Alan 1 Kagir/Yikim)
        U4_FullBrickAndTileProductionLine = 201,
        U4_PlaceBrickMold1 = 202,
        U4_PlaceBrickMold4 = 203,
        U4_PlaceCurvedTileMold = 204,
        U4_PlaceBrickDryingRack = 205,
        U4_PlaceClampKiln = 206,
        U4_DryingRackEmptyAndHalfFilled = 601,
        U4_FastDryAllRacksPlus900s = 602,
        U4_ClampKilnWetOverrideSteamTest = 603,
        Masonry_FreshUndoVsExpired = 211,
        Masonry_LoadLockAndPlasterStack = 212,
        Masonry_SledgeAndTntCollapse = 213,
        Masonry_CreativeVsSurvivalIntegrity = 214,

        // U2 / U5 / U6 — Fiziksel Tasima, Palet, Montaj Tezgahi & Bilesik Kapi (ve Alan 6 Lojistik)
        U2_PhysicalCarryAndHodParkour = 301,
        U2_PalletsEmptyFullAndPalletSled = 302,
        U5_CarpentryAndBlacksmithBenches = 303,
        U6_CompositeDoorSturdyAndOverload = 304,
        U2_Dec02AndBagCapRegression = 311,
        R5_WheelbarrowPotLifeAndMaterialIdQuickDump = 312,
        U4_ClampKilnMudToggleRainAndPartialHod = 313,
        U2_CreativeExitPurgeAndPalletBundleCap = 314,

        // R1–R6 — Santiye Istasyonlari, Betonarme (Alan 3), Celik/Tas/Kemer (Alan 4) & Plan/Iskele/Kapi (Alan 5)
        R6_FullSiteStationsParkour = 401,
        R6_ConcreteMixingTrough = 402,
        R6_MortarSlakingTrough = 403,
        R6_MasonryKiln = 404,
        R6_GlassPotFurnace = 405,
        R6_HandQuernStone = 406,
        R6_SiteBrazier = 407,
        R6_SiteTarpaulinShed = 408,
        R3_BlowoutPreWarning = 411,
        R3_SolidifiedBucketChisel = 412,
        R3_BrazierExtinguishFrost = 413,
        R3_VolumeWeightedAirVoid = 414,
        R3_WheelbarrowBucketPotLife = 415,
        R3_CreativeVsSurvivalBucketIsolation = 416,
        Steel_BoltProgressionAndThermal = 421,
        Steel_CorrosionAndDismantle = 422,
        Quarry_FeatherWedgeAndChiselTable = 423,
        Arch_CenteringStripAndKeystone = 424,
        Plan_MultiStoryShrinkAndCompleteDag = 431,
        Scaffold_ThreePointCascadeAndFall = 432,
        Door_BoltInsideBreakJambLintelGlass = 433,
        Interior_LargeRoomChimneyAndOxygen = 434,

        // Ortam, Zaman, Kayit, Mod Kisayollari (ve Alan 7 Kazi/Toprak/Kristal/Cokme/Save)
        Tool_ToggleCreativeF4 = 501,
        Tool_TogglePhysicsFreezeShiftF4 = 502,
        Tool_CycleWeather = 503,
        Tool_CycleThermalFreezing = 504,
        Tool_TimeScale1x = 505,
        Tool_TimeScale10x = 506,
        Tool_TimeScale60x = 507,
        Tool_TimeScale300x = 508,
        Tool_SaveV5F6 = 509,
        Tool_LoadV5ShiftF9 = 510,
        Tool_GiveStarterToolsKit = 511,
        Tool_ToggleHudToasts = 512,
        Excavation_RealYieldAndNoSnap = 521,
        Soil_FourModesUndoAndWater = 522,
        Crystal_ExactQ24_8AndCreativeMask = 523,
        Collapse_FiveSchoolsHysteresisAndDec04 = 524,
        Village_ProxyAndAtomicSaveV5 = 525,
        RC_FoundationTiersShowcase = 604,
        Collapse_MasonryAndConcreteCantileverLab = 605,
        Wind_StormBft9AndParapetTest = 606,
        Machinery_SteamExcavatorAndRunesShowcase = 607
    }

    public readonly struct F2TestCategoryInfo
    {
        public readonly F2TestCategoryId Id;
        public readonly string Label;
        public readonly string Subtitle;

        public F2TestCategoryInfo(F2TestCategoryId id, string label, string subtitle)
        {
            Id = id;
            Label = label;
            Subtitle = subtitle;
        }
    }

    public readonly struct F2TestScenarioEntry
    {
        public readonly F2TestScenarioId Id;
        public readonly F2TestCategoryId Category;
        public readonly string Badge;
        public readonly string Title;
        public readonly string Subtitle;
        public readonly string HowToTestHint;
        public readonly bool ClosesMenuOnRun;

        public F2TestScenarioEntry(
            F2TestScenarioId id,
            F2TestCategoryId category,
            string badge,
            string title,
            string subtitle,
            string howToTestHint,
            bool closesMenuOnRun = true)
        {
            Id = id;
            Category = category;
            Badge = badge;
            Title = title;
            Subtitle = subtitle;
            HowToTestHint = howToTestHint;
            ClosesMenuOnRun = closesMenuOnRun;
        }
    }

    /// <summary>
    /// Saf C#, 0-GC sabit test katalogu. Hem Unity 6 [F2] Genel Test Menusu hem .NET 10 testleri paylasir.
    /// </summary>
    public static class F2GeneralTestMenuCatalog
    {
        public const int MaxSearchResults = 96;

        private static readonly F2TestCategoryInfo[] s_Categories =
        {
            new(F2TestCategoryId.BuildingSchools,
                "🏗️ Bina Ekolleri (5×10)",
                "5 yapı ekolü × 10 aşama · hayalet önizleme veya anında kurulum"),
            new(F2TestCategoryId.WoodAndMillingU1U3,
                "🪵 Ağaç & Kereste (U1/U3)",
                "14 ağaç türü, 1:1 çap sürekliliği, kalın-ince-kalın & bıçkı kerf planlayıcı"),
            new(F2TestCategoryId.BrickAndKilnU4,
                "🧱 Tuğla, Kiremit & Fırın (U4)",
                "Kalıplama, kurutma rafı (%22→%5), yağmur/don & sahra tuğla ocağı"),
            new(F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "📦 Taşıma, Tezgâh & Kapı",
                "İki-el kilidi, 64'lü palet/kızak, montaj tezgâhları & bileşik kapı tork testi"),
            new(F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "🧰 Şantiye İstasyonları (R1–R6)",
                "Harç/beton teknesi, kireç-tuğla fırını, cam ocağı, değirmen, mangal & branda"),
            new(F2TestCategoryId.WorldToolsAndModes,
                "🌤️ Ortam, Zaman & Modlar",
                "[F4] Yaratıcı, fizik dondurma, hava/sıcaklık, zaman hızı, Save v5 & alet kiti")
        };

        private static readonly F2TestScenarioEntry[] s_Scenarios =
        {
            // U1 / U3
            new(F2TestScenarioId.U1_ThickThinThickLogWallParkour,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U1",
                "Kalın–İnce–Kalın Kütük Duvar Parkuru",
                "Üst üste Meşe Ø50 cm → Söğüt Ø18 cm → Meşe Ø50 cm + 4 tür devrik kütük",
                "Ortadaki ince söğüt gövdesini ve yanlardaki farklı çaplı kütüklerin [E] ile taşınırken çapını koruduğunu kontrol et."),
            new(F2TestScenarioId.U3_SawhorseAndMixedDiameterLogs,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U3",
                "Bıçkı Sehpası + Karışık Çaplı Kütükler",
                "SawhorseBench + Ø18 cm Huş (2.6 m) + Ø48 cm Meşe (4.0 m) + El Testeresi",
                "Sehpanın yanında [V] çarkından 5×10 / 20×20 kesit seç, 2B altın çember/kırmızı-yeşil önizlemeyi gör ve [E] ile biç."),
            new(F2TestScenarioId.U1_MultiSpeciesLogShowcase,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U1",
                "8 Ağaç Türü Çap & Renk Vitrini",
                "Söğüt, Huş, Ladin, Sarıçam, Sedir, Meşe, Ceviz & Palmiye (Ø18–72 cm)",
                "Türler arası renk/LUT farkını ve 1:1 gerçek çap sürekliliğini yan yana incele; balta/omuzlama ile dene."),
            new(F2TestScenarioId.U3_SawhorsePartialKerfUnload,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U3",
                "Bıçkı Sehpası %60 Kerf & [Shift+R] İndirme",
                "SawhorseBench + Ø42 cm Meşe (3.2m) + El Testeresi + Balta",
                "Biçmeye başla, [Shift+R] ile yarım kesik kütüğü indirip farklı kesit kilidi & kerf korunumunu doğrula."),
            new(F2TestScenarioId.U3_SawmillOmegaJamAndBundleOverflow,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U3",
                "Bıçkı Değirmeni Omega Sıkışma & Taşma",
                "Sawmill + Su Çarkı + 24'lü kalas istifi & Ø46 cm Meşe kütükler",
                "Düşük torkta (<0.45 rad/s) sıkışmayı ve 13.+ tahtanın silinmeden paketlenip taşma kontrolünü test et."),
            new(F2TestScenarioId.U3_PendingFastening2of4Cancel,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U3",
                "Kısmi Çivileme (2/4) & İptal/Eğik Çivi",
                "2 dikme + 2.4m kiriş + Çekiç + 16 Çivi + 8 Kavela",
                "Çakım ortasında [ESC]/[Q] iptalini ve unseated iadesi / locked floor-ceil sağlam-eğik ayrımını test et."),
            new(F2TestScenarioId.U1_DecayWillowVsIronwoodRainPit,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U1",
                "Söğüt vs Demir Ağaç Yağmur & Çukur Çürüme",
                "Açık yağmur altında Söğüt (Sınıf 5) ve Demir Ağaç (Sınıf 1) direkler",
                "Zamanı [60x/300x] hızlandır; Sınıf 5'in ~2.5/1.2 günde, zemin/su temaslı daha hızlı çürüdüğünü gör."),
            new(F2TestScenarioId.U1_FireBurnRateAndPlasterShield,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U1",
                "Tür Bazlı Yanma Hızı & Sıva Kalkanı",
                "Çıplak Söğüt vs Meşe vs Sıvalı kütük duvar + yanan SiteBrazier",
                "BurnRate (0.0085/sn taban) ve Chink (0.65x) / Sıva (0.25x) yanma koruması farkını karşılaştır."),
            new(F2TestScenarioId.U3_HingedDoorAndShoringDoubleConfirm,
                F2TestCategoryId.WoodAndMillingU1U3,
                "U3",
                "Menteşeli Kapı [K] & Payanda Çift-Onay",
                "Ahşap kapı + payandalı taşıyıcı direk + Balta",
                "Kapıyı [K] ile söküp fiziksel taşınmasını (buharlaşmama) ve taşıyıcı parçada 3.0s 2-tık güvenliğini test et."),

            // U4
            new(F2TestScenarioId.U4_FullBrickAndTileProductionLine,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "Tam Tuğla & Kiremit Üretim Hattı",
                "3 kalıp + korumalı/açık kurutma rafı + kuru & ıslak ClampKiln + kil/kum/kömür",
                "Kalıp → kurutma → fırın akışını gör; zamanı [60x/300x] hızlandırıp %22→%5 kurumayı ve ıslak buhar patlamasını test et."),
            new(F2TestScenarioId.U4_PlaceBrickMold1,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "Tekli Tuğla Kalıbı (BrickMold1)",
                "Önüne tek gözlü ahşap tuğla kalıbı yerleştir",
                "Kil ve kum ile doldurma/sıyırma/çıkarma adımını test et."),
            new(F2TestScenarioId.U4_PlaceBrickMold4,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "4'lü Tuğla Kalıbı (BrickMold4)",
                "Önüne dört gözlü üretim kalıbı yerleştir",
                "Hızlı seri ham tuğla dökümünü ve kalıbın fırına girmediğini doğrula."),
            new(F2TestScenarioId.U4_PlaceCurvedTileMold,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "Kiremit Kalıbı (CurvedTileMold)",
                "Önüne oluklu/kavisli çatı kiremiti kalıbı yerleştir",
                "Eğri kil kiremit şekillendirme ve kurutma hattına aktarımı dene."),
            new(F2TestScenarioId.U4_PlaceBrickDryingRack,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "Tuğla Kurutma Rafı (BrickDryingRack)",
                "Önüne yağmur korumalı kurutma rafı kur",
                "Yağmurlu havada sundurmalı/açık raf farkını ve nem düşüşünü ([60x]) test et."),
            new(F2TestScenarioId.U4_PlaceClampKiln,
                F2TestCategoryId.BrickAndKilnU4,
                "U4",
                "Sahra Tuğla Ocağı (ClampKiln — 16 Kuru)",
                "16 kuru tuğla (%4 nem), yakıt ve çamur sıvalı hazır fırın kur",
                "Zamanı hızlandırıp 950°C pişirim sonucunu ve soğuma sonrası tuğla çıkışını test et."),
            new(F2TestScenarioId.U4_DryingRackEmptyAndHalfFilled,
                F2TestCategoryId.BrickAndKilnU4,
                "C.6",
                "Kurutma Rafı: Boş (0/24) & Yarı Dolu (12/24)",
                "Yan yana 0/24 boş ve 12/24 dolu kurutma rafı kur (3×8 çıta teması)",
                "Boş rafta sıfır sahte tuğla olduğunu ve yarı dolu rafta tuğlaların ±0.30 m çıtalara 0 mm gömülmeyle oturduğunu kontrol et."),
            new(F2TestScenarioId.U4_FastDryAllRacksPlus900s,
                F2TestCategoryId.BrickAndKilnU4,
                "C.7",
                "Tüm Rafları Hızlı Kurut (+900 sn / +15 dk)",
                "Sahadaki tüm kurutma raflarını tek seferde +15 dk (900 sn) ileri sar",
                "Nem %22→%5 düşüşünü ve #4A3321 → #8F6B46 → #D6B682 renk geçişini anında doğrula."),
            new(F2TestScenarioId.U4_ClampKilnWetOverrideSteamTest,
                F2TestCategoryId.BrickAndKilnU4,
                "C.10",
                "Ocak Islak Yükleme ([Shift+E]) & Buhar Patlaması",
                "16 ıslak tuğlalı (%20 nem) sıvasız ocak + yakıt; buhar spalling testi",
                "Ateşle ve 120°C üstünde buhar patlamasını, SteamSpallingOccurred sıfırlama ve <65°C soğumasını test et."),
            new(F2TestScenarioId.Masonry_FreshUndoVsExpired,
                F2TestCategoryId.BrickAndKilnU4,
                "A1",
                "Taze Harç Geri Sökme (0.02f) vs Prizli",
                "Tuğla paleti (64/64) + Harç teknesi + Mala + Taşçı Keskisi",
                "Yeni koyduğun tuğlayı ilk anlarda geri al; kür >=0.15f olduktan sonra keskiyle (%75/%25) sökümü doğrula."),
            new(F2TestScenarioId.Masonry_LoadLockAndPlasterStack,
                F2TestCategoryId.BrickAndKilnU4,
                "A1",
                "Üst Yük Kilidi & Sıva/Boya Soyma Katmanı",
                "Taş kâgir ev (Aşama 6) + Taşçı Keskisi + Mala + Kireç/Boya",
                "Duvara sıva/boya sür; keski [LMB] ile boya→badana→sıva→blok sırasıyla soyulmasını ve üst yük kilidini dene."),
            new(F2TestScenarioId.Masonry_SledgeAndTntCollapse,
                F2TestCategoryId.BrickAndKilnU4,
                "A1",
                "Balyoz (3.0s Çift Tık) & Kurulmuş TNT Yıkım",
                "Taş/tuğla test duvarı + canlı 3.0s fitilli TNT şarjı + Taşçı Keskisi",
                "TNT'yi [E] 2.5s basılı tutup imha et veya patlamasını/LOS 0.35x zayıflamasını izle; balyoz 3.0s onayını test et."),
            new(F2TestScenarioId.Masonry_CreativeVsSurvivalIntegrity,
                F2TestCategoryId.BrickAndKilnU4,
                "A1",
                "Creative [F4] vs Survival Bütünlük Testi",
                "Kâgir palet + kuru/taze tuğlalar + Taşçı Keskisi",
                "[F4] açıp kapat; mevcut Survival tuğlaların cure=1.0 taşlaşmadığını ve Creative parçanın 0 drop verdiğini doğrula."),

            // U2 / U5 / U6
            new(F2TestScenarioId.U2_PhysicalCarryAndHodParkour,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "U2",
                "İki-El Fiziksel Taşıma & BrickHod Parkuru",
                "Pişmiş tuğla, kerpiç, kiremit, ham taş, 2.4 m kalas & BrickHod",
                "Survival'da [E] ile al → cebe değil iki eline gelir; [G] ile 0.1 s bırak; BrickHod tek eli serbest bırakır."),
            new(F2TestScenarioId.U2_PalletsEmptyFullAndPalletSled,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "U2",
                "Paletler (0/64 & 64/64) + PalletSled",
                "Boş tuğla paleti, dolu 64/64 kırmızı tuğla, gri kesme taş paleti & kızak",
                "Boş palette [E] dizme ve [P] taşımayı; dolu palette (223 kg) Survival [P] reddini & PalletSled'i test et."),
            new(F2TestScenarioId.U5_CarpentryAndBlacksmithBenches,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "U5",
                "Marangoz & Demirci Montaj Tezgâhları",
                "CarpentryAssemblyBench (hazır ahşap parçalı) + BlacksmithWeldingBench + çivi/çekiç",
                "Tezgâh üstündeki parçaları gör; çekiç+çiviyle [E] sabitle, [K] ile sök (BentIronNail) ve geri dönüşümü dene."),
            new(F2TestScenarioId.U6_CompositeDoorSturdyAndOverload,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "U6",
                "Bileşik Kapı: Sağlam Meşe vs Kırılan Çelik",
                "Sol: 38 kg Meşe Z-kuşaklı kapı (IronHinge×2) · Sağ: 140 kg Çelik / ince çıta",
                "Soldaki meşe kapıyı [E] ile aç/kapat; sağdaki aşırı ağır kapının ince çıtayı kırıp 84°–86° devrildiğini gör."),
            new(F2TestScenarioId.U2_Dec02AndBagCapRegression,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "A6",
                "DEC-02 Fiziksel Taşıma & 35 kg Tavan Testi",
                "Yere tuğla, kalas, kesme taş, kiremit & çimento çuvalı + BrickHod",
                "Survival ve [F4]'te ağır parçaların cebe girmeyip ele geldiğini ve toplam 35 kg tavanını doğrula."),
            new(F2TestScenarioId.R5_WheelbarrowPotLifeAndMaterialIdQuickDump,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "A6",
                "El Arabası Beton Pot-Life & MaterialId Dökme",
                "El arabası + dolu taze beton kovası + farklı 2 taş/tuğla paleti",
                "Beton kovasını arabaya yükle; zamanı hızlandırarak Pot-Life akışını ve doğru palete Quick-Dump ayrımını test et."),
            new(F2TestScenarioId.U4_ClampKilnMudToggleRainAndPartialHod,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "A6",
                "ClampKiln Çamur Aç/Kapa, Yağmur & BrickHod",
                "Boş ClampKiln + BrickHod + kuru/ıslak tuğla + kil + yağmur açılışı",
                "Çamur sıva kapatıp açmayı, yağmurda açık fırının sönmesini ve BrickHod ile kısmi yüklemeyi test et."),
            new(F2TestScenarioId.U2_CreativeExitPurgeAndPalletBundleCap,
                F2TestCategoryId.CarryPalletBenchDoorU2U5U6,
                "A6",
                "Creative Çıkış Temizliği & 64'lü Palet Sınırı",
                "Boş + 64/64 dolu palet + PalletSled + karışım kontrol seti",
                "Creative ve Survival malzemelerin aynı palette karışmadığını ve sökümde taşma/silinme olmadığını dene."),

            // R1-R6
            new(F2TestScenarioId.R6_FullSiteStationsParkour,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Tüm Şantiye İstasyonları Parkuru (9 İstasyon)",
                "Beton/Harç tekneleri, Değirmen, Mangal, Branda, Fırın, Cam Ocağı, Taşçı & Donatı",
                "Yan yana kurulan tüm R1–R6 istasyonlarının .glb modellerini ve [E] / [Shift+E] etkileşimlerini tek seferde dene."),
            new(F2TestScenarioId.R6_ConcreteMixingTrough,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Beton Karışım Teknesi (ConcreteMixingTrough)",
                "Önüne 4 beton karışımı hazırlanabilen tekne kur",
                "[Shift+E] karışım modu seç, [E] ile doldur/karıştır."),
            new(F2TestScenarioId.R6_MortarSlakingTrough,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Harç & Kireç Söndürme Teknesi",
                "Önüne MortarSlakingTrough kur",
                "Kireç söndürme ve harç hazırlama ([E] / [Shift+E]) adımlarını test et."),
            new(F2TestScenarioId.R6_MasonryKiln,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Kâgir Fırın (MasonryKiln — 900/950/1450°C)",
                "Kireç, tuğla ve çimento klinker pişirim fırını",
                "[Shift+E] ile hedef pişirim profili seçip [E] ile çalıştır."),
            new(F2TestScenarioId.R6_GlassPotFurnace,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Cam Ergitme Ocağı (GlassPotFurnace)",
                "1150°C kurşunlu/potaslı pencere camı ocağı",
                "Kum/potas yükleyip cam levha üretimini dene."),
            new(F2TestScenarioId.R6_HandQuernStone,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "El Değirmeni (HandQuernStone)",
                "Puzolan, taş tozu ve un öğütme istasyonu",
                "[E] ile öğütme animasyonu ve çıktısını dene."),
            new(F2TestScenarioId.R6_SiteBrazier,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Şantiye Mangalı (SiteBrazier)",
                "Donmaya karşı beton/harç koruma ısı kaynağı",
                "Kış/don testi ([F11]) sırasında yakıp çevresel koruma etkisini kontrol et."),
            new(F2TestScenarioId.R6_SiteTarpaulinShed,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "R6",
                "Şantiye Brandası (SiteTarpaulinShed)",
                "Yağmura karşı malzeme ve taze harç sundurması",
                "Yağmurlu havada altındaki malzemelerin/tuğlaların korunduğunu doğrula."),
            new(F2TestScenarioId.R3_BlowoutPreWarning,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "Beton Kalıp Patlama (Blowout) Ön Uyarısı",
                "Betonarme Aşama 4 + Beton Teknesi + Şişleme Çubuğu & Tokmak",
                "Payandasız kalıba taze beton dökerek patlama öncesi uyarıyı ve patlama sonrası fill=0.0f sıfırlamasını izle."),
            new(F2TestScenarioId.R3_SolidifiedBucketChisel,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "Taşlaşmış Kova Keskiyle Kurtarma (+1 Moloz)",
                "Taşlaşmış beton kovası + Taşçı Keskisi + Taş Çekiç",
                "Taşlaşmış kovayı sağ tıkla keski/çekiç vurarak 3 vuruşta kurtar (+1 moloz + temiz boş kova)."),
            new(F2TestScenarioId.R3_BrazierExtinguishFrost,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "SiteBrazier Sönme & -10°C Don Hasarı",
                "Dondurucu hava (-28°C) + yanan SiteBrazier + Betonarme temel + C40",
                "Mangal yakınında T_local>=+15°C kürlenmeyi, sönünce 30s atalet & C25 don hasarını (C40 bağışık) dene."),
            new(F2TestScenarioId.R3_VolumeWeightedAirVoid,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "Hacim-Ağırlıklı AirVoid & Sıkıştırma Eğrisi",
                "Betonarme eleman + IronTampingRod + WoodenFormworkMallet + ResonanceStaff",
                "Aynı kalıba sıkıştırma sonrası tekrar döküm yapıp sürekli AirVoid eğrisinin (0.55x–1.00x) korunduğunu gör."),
            new(F2TestScenarioId.R3_WheelbarrowBucketPotLife,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "El Arabası Beton Kovası Pot-Life Sayacı",
                "El arabası + dolu taze beton kovası + ContinuousPaddleMixer + zaman testi",
                "Araba içindeki kovanın [60x]'te katılaştığını; yalnız fiziksel mil bağlı çalışan mikserin durdurduğunu gör."),
            new(F2TestScenarioId.R3_CreativeVsSurvivalBucketIsolation,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A3",
                "Creative vs Survival Beton Kovası İzolasyonu",
                "Yerde Survival ve Creative C25 kovaları + Beton Teknesi + Maşa",
                "[F4] açıp kapat; Survival kovanın Pot-Life'ının durmadığını ve sıcak transferde IronTongs korumasını test et."),
            new(F2TestScenarioId.Steel_BoltProgressionAndThermal,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A4",
                "Çelik Cıvata Tork (0→1→2) & Isı/Burkulma",
                "Çelik iskelet Aşama 4 + Lokma Anahtar + SiteBrazier",
                "Unbolted→Snug→FullTorque cıvata aşamalarını, üst yükte gevşetme kilidini ve >650°C ısı hasarını dene."),
            new(F2TestScenarioId.Steel_CorrosionAndDismantle,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A4",
                "Çelik Paslanma (corrosion01) & [K] Söküm",
                "Açık yağmurlu çelik çerçeve + Çelik X-Çapraz/Deck + Lokma Anahtar",
                "Yağmurda boyasız çeliğin paslanmasını ([300x]), tel fırça/boya korumasını ve SteelBeamStack taşımayı test et."),
            new(F2TestScenarioId.Quarry_FeatherWedgeAndChiselTable,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A4",
                "Taş Ocağı Kama & MasonsChiselTable",
                "QuarryWedgeSite + MasonsChiselTable + QuarryFeatherAndWedges + Keski + Çekiç",
                "Delme→kama→su→çekiç sırasını, [E] kama iadesi anti-dupe'u ve masada Survival malzeme tüketimini test et."),
            new(F2TestScenarioId.Arch_CenteringStripAndKeystone,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A4",
                "Taş Kemer Kalıbı & Keystone/Heyman Yıkımı",
                "Taş kemer istasyonu + WoodenArchCentering + Kesme Taş + Taşçı Keskisi",
                "Kemer kilidi (Keystone), ada birleşmesi ve erken kalıp sökümünde düşme/moloz davranışını test et."),
            new(F2TestScenarioId.Plan_MultiStoryShrinkAndCompleteDag,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A5",
                "4-Kat Plan (2.95m), Küçültme & Tamamlama",
                "2 katlı tam plan DAG + [N] planlayıcı ipucu",
                "4 kat (2.95m), merdivensiz onay engeli, 3→1 küçültme uyarısı ve %100'de kamera çıkışını test et."),
            new(F2TestScenarioId.Scaffold_ThreePointCascadeAndFall,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A5",
                "İskele Kulesi, 3-Nokta Merdiven & Düşüş",
                "2 katlı WoodScaffolding + El Merdiveni + tuğla + harç",
                "Korkuluksuz düşüş (>3.5m), mini-palet DEC-01 raycast ve alt iskele yıkılınca zincirleme çökmeyi dene."),
            new(F2TestScenarioId.Door_BoltInsideBreakJambLintelGlass,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A5",
                "Bileşik Kapı İç Sürgü, Söve/Lento & Cam",
                "Ahşap çerçeveli kapı + Balta + GlassPane + [Shift+E] kilit testi",
                "İçeriden [Shift+E] sürgüleme, dışarıdan kırma, söve/lento sökümü ve kırık cam onarımını test et."),
            new(F2TestScenarioId.Interior_LargeRoomChimneyAndOxygen,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "A5",
                "Geniş Kapalı Salon, Baca & O₂ Tüketimi",
                "Kapalı 2 katlı ahşap ev (Aşama 10) + Şömine + Odun",
                "Ateş yakıp oksijen/duman birikimini; O₂<=0.12'de sönme ve kapı açınca temiz hava girişini doğrula."),

            // World Tools & Modes
            new(F2TestScenarioId.Tool_ToggleCreativeF4,
                F2TestCategoryId.WorldToolsAndModes,
                "MOD",
                "Yaratıcı Mod Aç / Kapat ([F4])",
                "∞ Can/EP, uçuş (çift Space) ve [Tab] tam katalog",
                "Survival kısıtları (ağırlık/iki-el kilidi) ile Yaratıcı mod arasında hızlı geçiş yap.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_TogglePhysicsFreezeShiftF4,
                F2TestCategoryId.WorldToolsAndModes,
                "FİZ",
                "Fizik Dondurma Aç / Kapat ([Shift+F4])",
                "Sabitsiz koyulan parçaların kaymasını/devrilmesini geçici dondur",
                "Ayrıntılı parça hizalama veya fotoğraf çekimi için açık/kapalı dene.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_GiveStarterToolsKit,
                F2TestCategoryId.WorldToolsAndModes,
                "KİT",
                "Temel İnşaat Alet & Çivi Kiti Ver",
                "Balta, Kazma, Kürek, Çekiç, El Testeresi, Mala, 64 Çivi & 32 Kavela",
                "Tüm test parkurlarında anında kullanmak üzere cepteki temel aletleri yeniler.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_CycleWeather,
                F2TestCategoryId.WorldToolsAndModes,
                "HAVA",
                "Hava Durumunu Değiştir",
                "Otomatik → Yağmur → Fırtına → Kar → Tipi → Güneşli",
                "Kurutma rafı ıslanma/erime ve branda korumasını test etmek için yağmura geçir.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_CycleThermalFreezing,
                F2TestCategoryId.WorldToolsAndModes,
                "ISI",
                "Sıcaklık / Donma Test Modu Değiştir",
                "Normal ↔ Aşırı Soğuk / Donma testi",
                "SiteBrazier mangal ve ıslak tuğla donma (<0°C) davranışını test et.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_TimeScale1x,
                F2TestCategoryId.WorldToolsAndModes,
                "ZMN",
                "Zaman Hızı: 1× (Normal)",
                "Gerçek zamanlı simülasyon hızına dön",
                "Hızlı kurutma/fırınlama testinden sonra normal akışa döner.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_TimeScale10x,
                F2TestCategoryId.WorldToolsAndModes,
                "ZMN",
                "Zaman Hızı: 10×",
                "Orta hızlandırma",
                "Harç sertleşmesi ve gündüz/gece geçişini izlemek için ideal.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_TimeScale60x,
                F2TestCategoryId.WorldToolsAndModes,
                "ZMN",
                "Zaman Hızı: 60×",
                "Hızlı kurutma & fırınlama testi",
                "Tuğla kurutma rafı (%22→%5) ve ClampKiln ısınmasını kısa sürede gör.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_TimeScale300x,
                F2TestCategoryId.WorldToolsAndModes,
                "ZMN",
                "Zaman Hızı: 300×",
                "Çok hızlı süreç testi",
                "Tam pişirim ve uzun beton kürlenmesi testleri için kullan.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_ToggleHudToasts,
                F2TestCategoryId.WorldToolsAndModes,
                "HUD",
                "Ekran Bildirim Yazıları (Toast) Aç / Kapat",
                "Üstte beliren kısa bilgi/çarpma bildirimlerini açıp kapatır (Ayarlara kaydedilir)",
                "Ekranın önünü kapatan bildirimleri gizlemek için kapat; [ESC] ayarlarından da değişir.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_SaveV5F6,
                F2TestCategoryId.WorldToolsAndModes,
                "KAYIT",
                "Dünyayı Kaydet (Save v5 — [F6])",
                "Chunk, yapı, istasyon, palet ve elde taşınan yükü diske kaydet",
                "Yaptığın parkuru kaydet ve değişiklik sonrası [Shift+F9] ile geri yüklemeyi doğrula.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Tool_LoadV5ShiftF9,
                F2TestCategoryId.WorldToolsAndModes,
                "KAYIT",
                "Kaydı Geri Yükle (Load v5 — [Shift+F9])",
                "Son Save v5 kaydını sahneye geri yükle",
                "Taşınan/kırılan parçaların ve palet sayılarının birebir döndüğünü doğrula."),
            new(F2TestScenarioId.Excavation_RealYieldAndNoSnap,
                F2TestCategoryId.WorldToolsAndModes,
                "A7",
                "Kürek Kazısı Gerçek Verim & Sıfır Snap",
                "Kürek + Kazma + toprak/kil/kum/çakıl alanı & işaretli çukur",
                "Görünmez 0.65m snap olmadan gerçek density/127 Q24.8 verimini ve kürek aşınmasını doğrula."),
            new(F2TestScenarioId.Soil_FourModesUndoAndWater,
                F2TestCategoryId.WorldToolsAndModes,
                "A7",
                "[V] 4 Toprak Modu, 15s Ctrl+Z & Su İtme",
                "Toprak/kum/kil topakları + kürek + FlushLevel/Mound/Slope/Clod",
                "[V] ile 4 modu değiştir, 15s içinde Ctrl+Z geri alımını ve su kenarı tesviyesini test et."),
            new(F2TestScenarioId.Crystal_ExactQ24_8AndCreativeMask,
                F2TestCategoryId.WorldToolsAndModes,
                "A7",
                "[C] Madde Kristali Q24.8 & Creative Mask",
                "Açık zemin + kil/toprak topakları + [F4] Creative karşılaştırma",
                "64u çekip 256u koyma dupe'unun kapandığını ve Creative vokselden Survival drop gelmediğini doğrula."),
            new(F2TestScenarioId.Collapse_FiveSchoolsHysteresisAndDec04,
                F2TestCategoryId.WorldToolsAndModes,
                "A7",
                "5 Ekol Çökme, Warning1500ms & DEC-04 Enkaz",
                "Yan yana ahşap, taş, betonarme & çelik kolonlar + Kürek/Balyoz",
                "Altı kazılan tüm ekollerin Warning1500ms histerezis ile çöküp doğru malzemeye ayrıldığını test et."),
            new(F2TestScenarioId.Village_ProxyAndAtomicSaveV5,
                F2TestCategoryId.WorldToolsAndModes,
                "A7",
                "Köy Proxy & Atomik Save/Load v5/v6 Testi",
                "Tamamlanmış 2 katlı yapı + istasyon + yerde eşyalar + anlık Save v5",
                "Diske atomik (.tmp→CRC32→.bak) yazıp [Shift+F9] sonrası Frame 0 çökmesi olmadığını doğrula."),
            new(F2TestScenarioId.RC_FoundationTiersShowcase,
                F2TestCategoryId.WorldToolsAndModes,
                "A.11",
                "Temel Kademeleri T1–T4 & Gökdelen Vitrini",
                "T1 (1–2 kat), T2 (3–4 kat), T3 (5–8 kat kazıklı) & T4 (9–24 kat anakaya soketli + denge kirişli) özet",
                "1–24 kat boşluksuz temel derinliği, 1.0 m sütun kazı kapısı, vinç bom kot farkı ve anakaya soket hesabını test et."),
            new(F2TestScenarioId.Collapse_MasonryAndConcreteCantileverLab,
                F2TestCategoryId.WorldToolsAndModes,
                "B.8",
                "Tuğla, Çift-Ayak Kemer & Beton Konsol Lab",
                "Şaşırtmalı tuğla duvar, ArchSpringing=64 çift-ayaklı kemer, C25 tasarımsal konsol kiriş + Balyoz/TNT/Kürek",
                "Tek ayağı veya alt sırayı balyozla kes; yatay tuğla tutunmamasını, kemer çöküşünü ve 1.50s fiziksel çatlağı test et."),
            new(F2TestScenarioId.Wind_StormBft9AndParapetTest,
                F2TestCategoryId.WorldToolsAndModes,
                "D.5",
                "Fırtına Bft 9 (21 m/s) & Çift Parapet Parkuru",
                "0.90 m alçak + 1.20 m tam parapet, kapalı kabin, sakin 13 m/s gökdelen platformu (13↔21 geçiş)",
                "Tekrar çalıştırarak 13↔21 m/s canlı geçiş yap; [Ctrl] çömelme, parapet arkası 0 N ve [F2:503] sıfırlamayı test et.",
                closesMenuOnRun: false),
            new(F2TestScenarioId.Machinery_SteamExcavatorAndRunesShowcase,
                F2TestCategoryId.SiteStationsAndLogisticsR1R6,
                "E.10",
                "1800'ler Buharlı Makine, Ekskavatör & Zaman Rünleri",
                "Torna (170), Montaj (171), Buhar Motoru (159), Ekskavatör (162), Vinç/Pompa/Asansör (163–165), Kaya Delgisi (148) & 3 Rün (166–168)",
                "1410°C taş kömürü dökümünü, sıcak/soğuk torna, pas/temizlik, kazan basınç/patlama, 1:1.25 hafriyat yığınını ve 6×/4×/4× rünleri canlı dene.")
        };

        public static ReadOnlySpan<F2TestCategoryInfo> Categories => s_Categories;
        public static ReadOnlySpan<F2TestScenarioEntry> AllScenarios => s_Scenarios;

        public static int CountScenariosInCategory(F2TestCategoryId category)
        {
            if (category == F2TestCategoryId.BuildingSchools)
            {
                return 50; // 5 ekol x 10 asama
            }
            int count = 0;
            for (int i = 0; i < s_Scenarios.Length; i++)
            {
                if (s_Scenarios[i].Category == category) count++;
            }
            return count;
        }

        public static bool TryGetScenario(F2TestScenarioId id, out F2TestScenarioEntry entry)
        {
            for (int i = 0; i < s_Scenarios.Length; i++)
            {
                if (s_Scenarios[i].Id == id)
                {
                    entry = s_Scenarios[i];
                    return true;
                }
            }
            entry = default;
            return false;
        }

        public static int CopyScenariosForCategory(F2TestCategoryId category, Span<F2TestScenarioEntry> dest)
        {
            int written = 0;
            for (int i = 0; i < s_Scenarios.Length && written < dest.Length; i++)
            {
                if (s_Scenarios[i].Category == category)
                {
                    dest[written++] = s_Scenarios[i];
                }
            }
            return written;
        }

        public static int CopySearchMatches(string? query, Span<F2TestScenarioEntry> dest)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return 0;
            }
            string q = query.Trim();
            int written = 0;
            for (int i = 0; i < s_Scenarios.Length && written < dest.Length; i++)
            {
                ref readonly F2TestScenarioEntry e = ref s_Scenarios[i];
                if (ContainsIgnoreCase(e.Title, q) ||
                    ContainsIgnoreCase(e.Subtitle, q) ||
                    ContainsIgnoreCase(e.Badge, q) ||
                    ContainsIgnoreCase(e.HowToTestHint, q))
                {
                    dest[written++] = e;
                }
            }
            return written;
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
            => !string.IsNullOrEmpty(haystack) &&
               haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
