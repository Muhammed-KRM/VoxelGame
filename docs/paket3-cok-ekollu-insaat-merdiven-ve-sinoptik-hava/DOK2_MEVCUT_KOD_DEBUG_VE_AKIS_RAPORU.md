# 🔍 DOK 2 — Mevcut Kod Debug ve Akış Raporu (`Şu Anki Sistem Satır Satır Nasıl Çalışıyor?`)

> **Doküman Navigasyonu:**
> [DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | **[DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** | [DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

Bu rapor; araştırma aşamasında doğrudan okunan mevcut kaynak kodun gerçek çağrı sırasını, veri yapılarını ve tespit edilen somut hataları satır numaralarıyla belgelemektedir.

---

## 1. Çok Katlı Planlayıcı, Merdiven, Dik Tırmanma ve Katalog HUD Akışı

### 1.1 Merdivenlerin Neden Hâlâ Eksik Kaldığının Adım Adım Akışı

```
[N] UI (+ Kat / Oda Sürükle)
   │
   ├─► SelectOrExtrudeStory() (ParametricArchitect.cs:1304-1359)
   │      └─ ExtrudeStoryFromBelow() (:1406-1467) -> TryAddRoomRect(..., autoEnsureStairs:false)
   │      └─ Sonunda tek kez AutoEnsureStairwellsForAllStories() (:1464)
   │
   ├─► Oda Sürükleme Bırakma (ParametricArchitect.cs:1215)
   │      └─ ModularPlanGraph.TryAddRoomRectFullHeightToStory(activeStory, ...) (ModularBuildingPlanGraph.cs:717-750)
   │             └─ TryAddRoomRectInternal(..., autoEnsureStairs: true) (:784-975)
   │                    └─ AutoEnsureStairwellsForAllStoriesInternal(rebuildIfAdded:false) (:969)
   │
   └─► RebuildTopologyAndPostsSinglePass() (:1779)
          └─ ValidateAndRelocateStairwells() (:2710-2752)
                 └─ HATA A: Span<ModularStairwellSpec> byStory[MaxStories] ile kat başına MAX 1 yuva!
                 └─ HATA B: 1×2 boş çift yoksa merdiven sessizce düşürülür (:2750)!
```

1. **Veri Yapısı Sınırı ([ModularBuildingPlanGraph.cs](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs)):**
   - `MaxStories = 4` (`:195`), `GridDim = 24` (`:193`), `HalfModuleM = 1.60f` (`:184`).
   - `ModularStairwellSpec` (`:128-134`) yalnızca `OriginCell`, `FromStory`, `Direction4`, `IsValid` alanlarını içerir; **`1×1` dik merdiven (`StairKind` / `VerticalLadderHatch`) veya `ComponentId` alanı yoktur.**
   - `private readonly ModularStairwellSpec[] _stairwellSlots = new ModularStairwellSpec[MaxStories];` (`:243`) ve `UndoSnapshot.Stairwells` (`:298`) **tüm bina genelinde toplam en fazla 4 merdiven** tutabilir.
2. **Ayrık Kanat / İkinci Kule Körlüğü ([`AutoEnsureStairwellsForAllStoriesInternal`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs#L2654-L2708) & [`ValidateAndRelocateStairwells`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs#L2710-L2752)):**
   - `AutoEnsureStairwellsForAllStoriesInternal` her `s = 0 .. StoryCount - 2` katı için `_stairwellSlots` içinde `FromStory == s` olan **ilk geçerli merdiveni** görür görmez `continue` (`:2676`) ile atlar; aynı katta ikinci bir ayrık kanat veya solid duvarla bölünmüş kapalı oda grubu olsa bile ikinci merdiven **asla aranmaz**.
   - `ValidateAndRelocateStairwells` ise `:2712-2723` satırlarında slotları `byStory[st.FromStory]` dizisine ezerek sıkıştırır; dolayısıyla bir katta birden fazla merdiven saklamak şu an mimari olarak imkânsızdır.
3. **`1×2` Merdiven Sığmayan Küçük/Pahlı Odalarda Sessiz İptal ([`IsValidStairwellPlacement`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs#L2754-L2793)):**
   - Her merdiven için `cell` (`c0`) ve `second = StepCellDir4(cell, direction4)` (`c1`) olmak üzere **iki bitişik hücrede**:
     - Hem `fromStory` hem `fromStory + 1` katında `OccupiedRoom` (`:2784`),
     - Her ikisinde de `CornerChamferMask.None` (`:2786`),
     - Aralarında `PartitionInterior` duvarı olmaması (`:2788`),
     - Ve `fromStory > 0` iken `cell` başlangıcının alt kat merdiven deliği (`prevC0` veya `prevC1`) ile çakışmaması (`:2774`) şart koşulur.
   - `1×1`, `2×1` veya içten bölünmüş/pahlanmış `2×2` üst katlarda bu şartı sağlayan `1×2` çift kalmadığında `TryFindBestSwitchbackStairwell` (`:2795-2867`) ve `TryFindNearestValidStairwell` `false` döner ve **kat merdivensiz kalır**.
4. **İyi Haber — Emitter Zaten Çoklu Merdivene Hazır ([`PostAndFillLogCabinEmitter.cs`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L2514-L2545)):**
   - `EmitModularStoryFloorDeckAndStairs` (`:2459-2897`) içindeki döşeme boşluğu açma (`:2514`) ve merdiven yayımı (`:2882`) döngüleri zaten tüm `graph.Stairwells` listesini dönüyor; ancak şu an her `st` için koşulsuz 2 hücreyi (`c0` ve `c1`) kesip 13 basamaklı merdiven üretiyor (`EmitModularStaircase13Step`, `:2965-3119`). `ModularStairKind.VerticalLadderHatch` ayrımı eklendiğinde yalnızca tek hücre (`c0`) kesilip dik merdiven üretilebilir.
   - Ayrıca `TryAddWallLine` (`ModularBuildingPlanGraph.cs:992-1107`), `TryResizeWallByGridSteps` (`:1254-1275`) ve `TryToggleCornerChamfer45` (`:1109-1139`) çağrıları mevcut merdiveni doğrulasa da boşa düşen bir kat veya duvarla bölünen yeni oda için `AutoEnsureStairwellsForAllStoriesInternal` çağırmaz.

### 1.2 Mevcut Tırmanma ve Ekol Seçici Durumu
- **Basit Merdiven Fiziği ([`Stage1TimberSiteRigController.cs`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L1302-L1477)):**
  - `SimpleWoodenLadder = 4` (`:700`, `3.40m`, `12°`), `IsHoldingOnLadder` (`:747`), `[W]` `3.2f * dt` tırmanma + tepede öne adım (`:1406-1420`), `[S]` `3.0f * dt` iniş (`:1422-1431`), tuş yokken `_heldLadderY` asılı kalma (`:1433-1451`) ve `[Space]` `5.4f` atlama (`:1398-1404`).
  - [`Stage1InteractivePlayController.cs:4398-4495`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4398-L4495) içinde iki geçişli yerçekimi kilidi yalnızca `_timberSiteRigCtrl.RigCount > 0 && !isCreativeFlying` iken çalışır (`:4445`, `:4481`). Yapı içi `VerticalLadderHatch` hacimleri de buraya kaydedildiğinde aynı tırmanma fiziğini sıfır tekrarla paylaşır.
- **Hardcoded Tek Emitter ([`Stage1TimberBlueprintPlannerController.ParametricArchitect.cs`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L40)):**
  - `_postAndFillEmitter = new()` sabit olarak çağrılır (`:515-524`); `DrawParametricArchitectHud` (`:1743-2385`) içinde `BuildingSchoolPlanKind` seçici butonları yoktur.

### 1.3 Yaratıcı Katalog / Modal HUD Çakışması Kök Nedeni ([`Stage1InteractivePlayController.cs:11158-11223`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11158-L11223))
- `DrawCreativeCatalogGUI` (`Stage1VisualHotbarAndInventoryUi.cs:6971-6985`) önce (`:11160`) ortada `820×500` penceresini çizer (`y = 110..610`).
- Ardından `:11168` `hudInteractionBlocked` hesaplanır, ancak hemen altındaki iki blok bu bayrağı kontrol **etmez**:
  - **`:11183-11187`:** `!string.IsNullOrEmpty(_lastTimberPreviewHudHint) && !_isPlayerDeathScreenOpen && !_escapeMenuCtrl.IsMenuOpen && !isArchitectPlannerHud` -> `HAZIR HEDEF` bandını `y = 118..148` arasında kataloğun üstüne boyar.
  - **`:11188-11191`:** `_blueprintPlannerCtrl.DrawBlueprintStabilityHud(...)` -> `PLAN AYAKTA (%)` kutusunu (`Screen.width - 496, 156, 480×108`) ve ortadaki crosshair DAG etiketini (`DrawFpsCrosshairDagTargetLabel`, `Screen.height * 0.5f + 26`) kataloğun sağ ve orta üstüne çizer ve `:2581` içinde fare tıklamalarını (`ConsumedClickThisFrame = true`) yutar.
  - Benzer şekilde `:11202-11223` kılıç duruşu HUD bandı da `!hudInteractionBlocked` / `!IsCreativeCatalogOpen` kontrolü içermez.

---

## 2. Atmosfer, Hidroloji, Rüzgâr ve 6 Hava Aleti Tam Akışı & 11 Bulunan Hata

### 2.1 Çalışan Canlı Veri Akışı
1. [`Stage1InteractivePlayController.cs:11575, 12223-12423`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12223-L12423): Gerçek zamanda `5 Hz` (`0.20s`) aralıkla `ComputeStableSubsteps` (`1x..600x`) -> `RecenterAroundWorldXZ` -> `_regionalAtmosphereSystem.StepAtmosphere` çalışır.
2. [`RegionalAtmosphereSimulationSystem.cs:668-952`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/RegionalAtmosphereSimulationSystem.cs#L668-L952) (`32×32` hücre × `64m = 2048m×2048m`, `AtmosphereCellState = 36 B`): Solar + ENSO (`Jin 1997`) -> yüzey ısınması -> Tetens/Dalton buharlaşma -> basınç/sıcaklık gradyanı rüzgârı -> Yarı-Lagrange adveksiyon -> orografik yükselme/Föhn -> LCL -> Kessler yağış -> Stull `Tw` fazı + CAPE (`> 1000 J/kg` şimşek).
3. Çıktılar canlı olarak 5 yere akar:
   - **Bulut & Yağış Shader'ı:** `ExtractAoiWindow9x9` (`16 B × 81`) -> `Stage1AtmosphereCloudAndRainRenderer` -> `StratocraftProceduralClouds.shader` (`0.0 MB` VRAM).
   - **3B Yerel Rüzgâr & Değirmen:** `DynamicWindFieldSystem.EvaluateLocal3DWind` -> oyuncu sürüklenmesi (`>= 12 m/s`), ok sapması, Beaufort dalgaları ve Betz `Stage1WindmillController` (`Cp <= 0.34`, `8.5 rad/s` yelken yırtılması).
   - **Hidroloji & Kar:** 2-halkalı `StepSingleChunkCloudHydrology` (`SoilMoisture 0..255`, `FluidCell16.Water` birikimi, `SweMm` kar + erime, `WorldHydrologyLedger` 32m off-screen kayıt).
   - **Beden Isısı (`ThermalAndBiologySystem`):** JAG/TI Wind Chill, `clo` kıyafet katmanları, ıslanma/donma (`T_wc <= -4°C`), metal ısı köprüsü.
   - **6 Hava Aleti (`PlacedWeatherInstrumentsSystem`):** [`StepPlacedWeatherInstrumentsTelemetry`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12746-L12821) her `0.20s` aralıkla 6 aleti günceller ve 3B ibre/pervaneleri döndürür.

### 2.2 Doğrulanmış 11 Kritik Hata ve Eksik Halka Tablosu

| # | Dosya ve Satır | Bulunan Somut Hata / Eksik | Oynanışa Etkisi |
| :-: | :--- | :--- | :--- |
| **1** | [`RegionalAtmosphereSimulationSystem.cs:710-714, 745-762`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/RegionalAtmosphereSimulationSystem.cs#L710-L714) | **Gezici Sinoptik Siklon/Antisiklon, Cephe ve Boundary Nem Akışı Yok:** `_seaLevelPressureAnomHpa` yalnızca anlık `thermalLow + latentCloudLow + vaporLow + ensoPressure`; Coriolis sapması (`f × v`) ve rüzgârüstü sınırdan (`cx=0`) giren cephe/nem yok. | Başlangıç vadisi (`Zümrüt Vadisi`, `alt≈6m`, `sea=0`) birkaç oyun saatinde kuru ve yağışsız statik dengeye kilitlenir; rüzgâr sürekli `5–8 m/s` Batı eser, doğal fırtına/kar/şimşek neredeyse oluşmaz. |
| **2** | [`RegionalAtmosphereSimulationSystem.cs:710`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/RegionalAtmosphereSimulationSystem.cs#L710) | **Gündüz Termal Alçak Paradoksu:** Güneşli öğleden sonra yüzey ısınınca `-0.38*(Ts - baseSeaTempC)` basıncı `-4..-6 hPa` aşağı çeker, gece tekrar çıkar. | Barometre her güneşli öğleden sonra "basınç düşüyor" gibi yanlış işaret verir. |
| **3** | [`WorldLooseBuildSystem.cs:586`](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/WorldLooseBuildSystem.cs#L586) | **Barometre 3 Saatlik Tampon Zaman Birimi Hatası:** `const double historyShiftIntervalGameSec = 2700.0;` (4 slot = `10.800 sn` yorumda 3 oyun saati sanılmış). Oysa `SecondsPerInGameDay = 3600.0` olduğu için `3 oyun saati = 450 sn` (`4 × 112.5 sn`). | Barometre `P3` tarihi **3 oyun saati yerine 3 TAM OYUN GÜNÜ (45–180 gerçek dakika)** geriden gelir; `dP/3sa` hep `~0` kalır, FitzRoy fırtına uyarısı çalışmaz! |
| **4** | [`WeatherForecastInstrumentsSystem.cs:485-489`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/WeatherForecastInstrumentsSystem.cs#L485-L489) & [`WorldHydrologyLedger.cs:144`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/WorldHydrologyLedger.cs#L144) | **24 Saat (`86400s`) vs Oyun Günü (`3600s`) Birim Hatası:** Yağmur ölçer `Rolling24h` ve buharlaşma gün kesri `3600s` yerine `86400s` ile bölünür; ayrıca `DryGapTimerGameSec` (`WorldLooseBuildSystem.cs:360`) hiç artırılmaz. | 24 saatlik yağış sönümlenmesi 24 oyun günü sürer ve sağanak sayacı iki fırtına arasında otomatik sıfırlanmaz. |
| **5** | [`RegionalAtmosphereSimulationSystem.cs:1216`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/RegionalAtmosphereSimulationSystem.cs#L1216) | **İlkbahar Gün 1 -> Kış Gündönümü Faz Hatası:** `ResolveSeasonFromDayOfYear` Gün `0..90` için *İlkbahar* dönerken, güneş eğikliği `sin(2π*(day-80)/365)` Gün `0`'da `-23.0°` (`seasonalFactor = -0.981`) üretir. | Oyunun ilk günü ("İlkbahar Gün 1") derin kış güneşiyle (`6.2°C`) başlar ve bahar CAPE fırtınaları baskılanır. |
| **6** | [`WeatherForecastInstrumentsSystem.cs:457`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/WeatherForecastInstrumentsSystem.cs#L457) & [`Stage1InteractivePlayController.cs:12786`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12786) | **Rüzgâr Pusulası 180° Ters:** `Atan2(vx, vz)` rüzgârın *geldiği* değil *gittiği* yönü hesaplar (+X Batı rüzgârı `90° Doğu` gösteriyor). | Rüzgâr Gülü gerçek rüzgâr yönünün tam tersini gösterir. |
| **7** | [`DynamicWindFieldSystem.cs:198-204`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/DynamicWindFieldSystem.cs#L198-L204) | **Yamaca Bağlı Sahte Hidrostatik Rüzgâr:** `gradHpaPerKm` deniz seviyesine indirgenmiş basınç yerine `StationPressureHpa` farkını alır. | Dik dağ/tepe yamaçlarında 100m rakım farkı `~120 hPa/km` sahte gradyan üretip sakin havada `12 m/s` rüzgâr sağanağı basar! |
| **8** | [`Stage1InteractivePlayController.cs:6803-6815`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6803-L6815) | **Biyom Sıcaklık Kopukluğu & Çift Gece Soğuması:** `|biomeBaseTemp - 20| >= 4` iken (Orman, Buzul, Kanyon vb.) `_currentPlayerAtmosphereCell.AirTempCelsius` yoksayılır; `20±4` aralığında ise hem atmosferin `-6.8°C` soğuması hem `EvaluateAmbientTemperatureCelsius(..., isNightTime)` içindeki `-6.5°C` iki kez uygulanır. | Soğuk cephe/mevsim değişimi orman/buzulda oyuncuyu hiç etkilemez; vadide gün batımında yapay `-6.5°C` basamak atlaması olur. |
| **9** | [`Stage1InteractivePlayController.cs:1549-1551`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1549-L1551) & `:6799` | **Başlangıç Tazeliği & Bağlantısız `SeasonAndWeatherSystem`:** `RefreshAllTerrainFromSampler()` varsayılan `reinitializeAtmosphere: false` ile çağrılır; `BindRegionalAtmosphere` hiç çağrılmaz. | Oyun başında sahte test okyanusu/dağ profilinin artık bulutu kalır; `_seasonWeatherSystem.PrecipitationIntensity01` daima `0` döner. |
| **10** | [`Stage1InteractivePlayController.cs:12754-12787`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12754-L12787) | **Anemometre 2B Ham Okuma & Barometre Rakım Tutarsızlığı:** Anemometre 3B kapalı alan/kule düzeltmeli `EvaluateLocal3DWind` yerine ham 2B hücre rüzgârını okur; Barometre 64m ortalama rakımlı hücre basıncını cihazın tam Y kotuyla indirger. | Evin içine konulan anemometre dışarısı gibi dönmeye devam eder; tepeye konulan barometrede `±1–4 hPa` yapay sapma olur. |
| **11** | [`StratocraftProceduralClouds.shader:296-327`](file:///d:/oyun/Assets/_Stratocraft/Rendering/StratocraftProceduralClouds.shader) & [`Stage1InteractivePlayController.cs:12450-12521`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12450-L12521) | **İç Mekân Yağmuru & 3B Yıldırım Eksikliği:** Yağış perdesinde gökyüzü açıklık maskesi olmadığından `> 2.5m` derin odaların içine yağmur çizilir; yıldırımda gök flaşı+gürültü var ama 3B şimşek yayı ve `IgnitedTarget` ateş yakması yok. | Kapalı evde yağmur damlası görünür; yıldırım görsel yayı eksiktir. |

---

## 3. Fiziksel İnşaat Motoru, Hazır Altyapı & Ekoller İçin Eksik Köprüler

Kod incelemesi çok önemli bir gerçeği ortaya çıkardı: **Taş, tuğla, kemer, kürlenme, 9 ekol malzemeleri (`126..152`) ve istasyon şemalarının önemli bir çekirdek kısmı halihazırda yazılmış ancak çalışma zamanı fizik döngüsüne bağlanmamış durumdadır.**

### 3.1 Mevcut Hazır Yapıtaşları vs Eksik Runtime Bağlantıları

1. **Tek-Parça Fizik & Çarpışma (`RigidTimberTypes.cs`, `XpbdRigidTimberSolver.cs`, `UniversalCollisionAndSupportSolver.cs`):**
   - [`RigidTimberPieceKind`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L30-L41) şu an yalnızca `9` ahşap türüne (`Log..RoofSheathing`) sahip; `StoneCourse/Ashlar`, `BrickCourse`, `ArchVoussoir`, `ArchKeystone`, `Formwork`, `ShoringProp`, `RebarCage`, `ConcreteBeam/Slab`, `SteelHBeam`, `SteelDeck` türleri yok.
   - [`RigidStructurePiece`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L335-L412) ve [`CornerBond4Interface`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L458-L505) içinde `MaterialId`, `ArchitecturalSchool`, `MortarType`, `CureRatio01`, `TemporarySupportFlags`, `VibrationQuality01` alanları eksik.
   - **Avantaj:** `UniversalCollisionAndSupportSolver.IsBoxShape` (`:275-281`) ve `XpbdRigidTimberSolver` tüm prizmatik/kutu parçalar için 15-eksenli SAT + 8-köşeli Jacobi zemin çarpışmasını zaten çalıştırıyor; [`Stage1RigidTimberBridge.cs:10456-10519`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10456-L10519) içindeki **`ShapeKind == 2` (`_pieceCustomLocalTris`)** kancası özel kemer/kalıp/H-profil üçgenlerini doğrudan mevcut `16×16m` statik chunk pişirme hattına (`RebuildSingleBakedTimberChunk`, `:10671-10870`) alabiliyor.
2. **Harç & Yığma Kütüphanesi Çalışma Zamanına Bağlı Değil ([`TimberStaticEquilibriumSolver.cs`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs)):**
   - `EvaluateMasonrySpanAndArchRule` (`:76-154`, `MaxUnreinforcedFlatMasonrySpanMeters = 2.50f`), `CanStripArchOrFormworkSafely` (`:160-173`) ve `StepMortarCuringDetailed` (`:201-301`) saf C# kütüphanesi olarak yazılmış ama **`Assets/_Stratocraft/` içinde hiçbir runtime çağrıcısı yok**.
   - Aktif ada çözücüsü `EvaluateDirtyIslandWithSnow` (`:316-1039`) şu an yalnızca `WoodSpeciesPhysicsLut` eğilme momenti kontrolü (`:895-926`) yapıyor; basınç ezilmesi, Heyman kemer itkisi/kilit taşı kontrolü, ıslak harç dayanım çarpanı (`0.28 + 0.72 * c^0.75`) ve betonarme/çelik çekme-basınç kuralları bağlı değil.
   - [`ReducedAemBondEvaluator.cs`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/ReducedAemBondEvaluator.cs) `MortarBonded` bağını sabit tam kürlenmiş dayanımla çözüyor; `CureRatio01` ölçeklemesi ve `SteelTorqueBolt` / `ConcreteMonolithicPour` / `KeystoneLock` bağ türleri eksik.
3. **Sıva Kürlenme Sayacı Bug'ı ([`Stage1RigidTimberBridge.cs:7485-7488`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7485-L7488)):**
   - `TryApplyInteriorWallPlasterAimed` hedeflenen duvar kütüklerine `ClayStrawPlasterWet` atıyor ancak `TryApplyInteriorWallPlasterNear` (`:7550`) gibi `_wetPlasterCount++` artırmıyor; `StepWallPlasterCuring` (`:7573`) `_wetPlasterCount <= 0` gördüğünde erken döndüğü için hedefli sıva kendi başına kurumuyor.
4. **Hazır Şema, Malzeme, İstasyon & Eşya Altyapısı:**
   - [`UnifiedStructureTypes.cs`](file:///d:/oyun/Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs): `ArchitecturalSchool` (`0..10`), `StructuralElementRole` (`0..63`), `MortarConstants` (`Clay 120/300s`, `Lime 240/600s`, `Horasan 180/450s`, `PortlandConcrete 90/300/600s`) ve 256'lık `StructureMaterialCatalog` tam tanımlı.
   - [`MaterialIdCatalog.cs:217-296, 339-366, 591-617`](file:///d:/oyun/Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs#L217-L296): `126..152` malzemelerinin tamamı tanımlı, RGB renkleri ve `IsCrystalVacuumImmune == true` koruması aktif.
   - [`Stage1TimberSiteRigController.cs:46-132`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L46-L132) (`SiteStationAndPileRegistry`) + [`PrimitiveSurvivalCraftingCatalog.cs`](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs): `MasonryKiln`, `MasonsChiselTable`, `GlassPotFurnace`, `SteelRebarBench` istasyon profilleri ve `30 + 36` tarif verisi tanımlı; ancak oyuncunun bu yeni istasyonları doğrudan kullanacağı `[T]`/`[I]` tarif, istasyon dünyaya kurulum + işleme akışı ve [`PhysicalItemMeshFactory.cs`](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/PhysicalItemMeshFactory.cs) içinde eşyalara özel prosedürel 3B modeller (`AshlarBlock`, `FiredBrick`, `WoodenArchCentering`, `FreshConcreteBucket`, `SteelRebarBundle`, `TelescopicShoringProp`, `SteelHBeamColumn`, `ToolConcreteVibrator`, `ToolTorqueWrench` vb. şu an jenerik küp/külçe/çekiç yedeğine bağlı) henüz yazılmamıştır.
