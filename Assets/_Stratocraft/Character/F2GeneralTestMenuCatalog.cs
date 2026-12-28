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

        // U4 — Tugla / Kiremit Kaliplama, Kurutma & Firin
        U4_FullBrickAndTileProductionLine = 201,
        U4_PlaceBrickMold1 = 202,
        U4_PlaceBrickMold4 = 203,
        U4_PlaceCurvedTileMold = 204,
        U4_PlaceBrickDryingRack = 205,
        U4_PlaceClampKiln = 206,

        // U2 / U5 / U6 — Fiziksel Tasima, Palet, Montaj Tezgahi & Bilesik Kapi
        U2_PhysicalCarryAndHodParkour = 301,
        U2_PalletsEmptyFullAndPalletSled = 302,
        U5_CarpentryAndBlacksmithBenches = 303,
        U6_CompositeDoorSturdyAndOverload = 304,

        // R1–R6 — Santiye Istasyonlari & Lojistik
        R6_FullSiteStationsParkour = 401,
        R6_ConcreteMixingTrough = 402,
        R6_MortarSlakingTrough = 403,
        R6_MasonryKiln = 404,
        R6_GlassPotFurnace = 405,
        R6_HandQuernStone = 406,
        R6_SiteBrazier = 407,
        R6_SiteTarpaulinShed = 408,

        // Ortam, Zaman, Kayit & Mod Kisayollari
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
        Tool_ToggleHudToasts = 512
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
        public const int MaxSearchResults = 64;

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
                "Taşınan/kırılan parçaların ve palet sayılarının birebir döndüğünü doğrula.")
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
