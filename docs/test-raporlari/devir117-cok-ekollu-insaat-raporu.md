# Devir #117 — Gerçekçi Çok Ekollü İnşaat Tamamlama, Hata Temizliği, Survival Zinciri ve Canlı PlayMode Test Raporu

- **Devir / Tarih:** `Devir #117` (`2026-12-17T21:20:00+03:00`)
- **Genel Durum:** **PASS (`554 / 554` `.NET 10 Release` (`0 Error / 0 Warning`), Unity `6000.6.7f1` `recompile` `0 Error / 0 Warning`, Canlı PlayMode `PT01..PT10` `%100 PASS`, `4` Dondurulmuş Akışkan Dosyası `0 diff`)**
- **4'lü Mimari Dokümantasyon Seti:**
  - [DOK1: Hedef ve Gereksinimler](../gercekci-cok-ekollu-insaat-tamamlama/DOK1_HEDEF_VE_GEREKSINIMLER.md)
  - [DOK2: Mevcut Kod Debug ve Akış Raporu](../gercekci-cok-ekollu-insaat-tamamlama/DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
  - [DOK3: Endüstri ve Benzer Projeler Araştırması](../gercekci-cok-ekollu-insaat-tamamlama/DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
  - [DOK4: Adım Adım Geliştirme Planı](../gercekci-cok-ekollu-insaat-tamamlama/DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Çözülen Ekran Görüntüsü Hataları & Tamamlanan Mekanikler

### 1.1. Tüm Ekollerdeki Yapısal ve Geometri Hataları
1. **Şantiye Pedi Sıvı Temizliği (`Stage1InteractivePlayController.cs`):** `PrepareConstructionSitePadAndKit`, 4 dondurulmuş akışkan dosyasına hiç dokunmadan `_fluidChunks` (`FluidCell16`) içindeki en yüksek sıvıyı ölçer (pad yüksekliğiyle uyumlu `chosenTopY + 12` tavanıyla), ped hacmindeki sıvı hücrelerini temizler ve oyuncuyu ped üstüne kaldırarak gömülme/su basmasını engeller (`PT01` `padWater=0`).
2. **`maxBondsPerPiece = 64` & OBB Temas Filtresi (`Stage1RigidTimberBridge.UniversalPhysics.cs`, `TimberStaticEquilibriumSolver.cs`):** 13 basamaklı merdiven ve 2. kat döşeme kalaslarının kirişlere bağlanamayıp düşmesine yol açan `maxBondsPerPiece = 12` sınırı `64`'e çıkarıldı; AABB yerine `TryComputeObbTouchContact` ve dikey yük aktarım korumalarıyla `StoneMasonry` `dyn=21` ve `Betonarme Gable` `dyn=83` çöküşleri tamamen giderildi (`dyn=0`).
3. **1. Kat Zemin Döşemeleri (`ReinforcedConcretePlanEmitter.cs`, `NotchedLogCabinEmitter.cs`, `MasonryPlanEmitter.cs`):** `SteelFrame`, `LogCabinNotched` ve `StoneMasonry` için `story == 0` taban döşemesi/plağı eklendi; şömine ve mobilyaların devrilip bacanın duvarı delmesi önlendi.
4. **Kapı Net Yüksekliği $\ge 2.28\text{ m}$, Sıfır Z-Fighting Lentolar & Tavan Kirişi Altı Sıfır Yarık:** Tüm ekollerde 1. kat duvar kapısı bitmiş döşeme üstünden $\ge 2.28\text{ m}$ net geçişe ayarlandı (`1.80 m` kapsül akıcı geçer); lento kotundaki duvar blokları kırpılarak Z-fighting ve pencere üstü boşluklar kapatıldı; adaptif son duvar sırası ve `NotchedLogCabinEmitter` yarım-sıra kapama kütüğü ile tavan kirişi altındaki tüm yatay yarıklar kapatıldı.
5. **Eğimli Kiremit Çatı & Düz Teras Çatı Erişimi:** `Betonarme` / `Çelik` yapılarda `FlatTerrace` yanında `Gable`/`Hip` eğimli `RoofClayTile`/`CorrugatedSteelDeck` çatı desteği eklendi; `FlatTerrace` çatısına `1×1 VerticalLadderHatch` çıkışı (`ConcreteElement`/`SteelHBeam` merdiven rayı taraması, içe dönük yönlendirme ve kafa çarpma istisnası dahil) yürüyerek çıkılabilir hale getirildi.

### 1.2. Çift Kulvarlı Survival İnşaat, İstasyonlar, Lojistik & Kalıcılık
1. **Gerçekçi Betonarme Döngüsü (`Stage1RigidTimberBridge.cs`):** Kolonlarda 4 yüzlü çevre kalıbı + radye/döşeme hasır donatısı; `FreshConcreteBucket` ile kalıp içi yükselen sıvı beton dökümü (`0.25 -> 1.00` `_pieceFillRatio01`); `ToolConcreteVibrator` (`TryApplyConcreteVibratorWithFeedback`) ile `%55` dayanım kilidinin `1.00`'a açılması; `[K]` ile erken kalıp/dikme söküm uyarısı ve ikinci `[K]` basışında gerçek XPBD çöküşü, tam kür sonrası `%100` kalıp iadesi.
2. **Serbest/Planlı Tuğla-Taş Örme & `[Tab]`/`[Enter]` Sıra Önizleme (`CourseAssistPreviewSession.cs`):** `MortarBucket` + `ToolTrowel` + `FiredBrick`/`AshlarBlock` + `ToolMasonChisel` ile serbest ve planlı örme; `[Tab]`/`[V]` ile şaşırtmalı (running-bond `1.30×` kesme dayanımlı) sıra veya döküm hayaleti ve `[Enter]` ile envanter/`SiteMaterialPile` üzerinden gerçek malzeme tüketerek hızlı inşa (`0 B` GC Alloc).
3. **Evrensel Sıva & 8-Renkli Mineral Boya (`MaterialIdCatalog.cs` `200..207`, `bake_material_lut.py`, `StratocraftUberShader.hlsl`):** `Log`, `MasonryBlock` ve `ConcreteElement` duvarlarda kaba/ince sıva (`EmitWallPlasterCoatBox`) ve `[R]` ile seçilen 8 mineral boya rengi (`PlasterPaintWhite..PlasterPaintBurgundy`, `+0.0 MB` yeni doku) + `[Shift+Tık]` tam duvar yüzeyi süpürme + `[F2]` Aşama 9–10 sıvalı/boyalı bitiş.
4. **Kopuk İstasyonlar, Araçlar, Vinç, El Arabası & Save/Load v3:** `[B]` `OnBuildArchitecturalStationAction` aboneliği (`MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench`, `GlassPotFurnace`) + Yel Değirmeni klinker öğütme; `ChinkingMossClay`, `ToolTorqueWrench`, `SteelGuyWireBrace` bağlantıları; çoklu yük (`ConcreteBucketBatch`, `MasonryPallet`, `RebarBundle`, `SteelBeam`) destekli `PulleyCraneKit` (`14.0m`) ve genişletilmiş `Stage1WheelbarrowController`; `BinaryFormatVersion = 3` ile tüm kürlenme/harç/dolum/sıva/boya verilerinin kayıpsız saklanması.

---

## 2. Doğrulama Sonuçları

| Katman | Komut / Kapsam | Sonuç | Detay |
| :--- | :--- | :--- | :--- |
| **Standalone `.NET 10` Release** | `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release --nologo` (`TreatWarningsAsErrors=true`) | **554 / 554 PASS** | `0` başarısız, `0` atlanan, `0` uyarı (`MultiSchoolCompletionContractTests` `T01..T14` dahil, son kod değişikliği sonrası koşuldu) |
| **Unity 6 (`6000.6.7f1`) Derleme** | `unity recompile --project-path . --format json` | **0 Error / 0 Warning** | PlayMode sonrası temiz derleme |
| **Canlı PlayMode (`PT01..PT10`)** | Gerçek girdi & ekran görüntüsü denetimi (`5` ekol + survival RC/tuğla/sıva/boya/istasyon/vinç/Save-Load v3) | **10 / 10 PASS** | Konsol `0` hata / `0` uyarı, `FPS = 111.0`, `GC = +0/+0/+0`, Texture2D VRAM `~5.34 MB < 16.0 MB`, RAM `1.31 GB < 2.5 GB` |
| **4 Dondurulmuş Akışkan Dosyası** | `git diff --stat -- ...Fluid*.cs / StratocraftFluidSurface.shader` | **0 diff** | Kesinlikle değiştirilmedi |
| **Taşınabilirlik / Yollar** | `Select-String` sabit yol denetimi | **0 sabit yol** | Kod, test ve betiklerde sabit disk/kullanıcı yolu yok |
