# 📌 DOK 1 — Hedef ve Gereksinim Dokümanı (`Gerçekçi Çok-Ekollü İnşaat Tamamlama: Çift Hatlı El İnşaatı, Kalıp/Beton/Sıva/Boya & Şantiye Lojistiği`)

> **Doküman Navigasyonu:**
> **[DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** | [DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Büyük Resim, Vizyon ve Stratocraft Çift Hatlı Tasarım Felsefesi

Devir #116 itibarıyla 4 ana inşaat ekolünün (`LogPostAndFill`, `LogCabinNotched`, `StoneMasonry`, `ReinforcedConcrete` / `SteelFrame`) planlama topolojisi, CSR DAG sırası ve `[F2]` kademeli önizleme hattı çalışır hâle getirilmiştir. Ancak canlı oyuncu deneyimi ve kod denetimi; **[F2] şantiye zemini su taşması, 1. kat tabliye eksikliği, kapı geçidi/çatı üstü boşlukları, Z-fighting lentolar, merdiven basamaklarının `maxBondsPerPiece = 12` sınırı yüzünden düşmesi, yarım kalıp/donatı, bağlanmamış sıvı beton/vibratör/mala/keski/fırın/vinç sistemleri ve sıva/boya eksikliği** nedeniyle ekollerin gerçek bir hayatta kalma oyununda **baştan sona elle oynanabilirliğini** ciddi biçimde kısıtladığını göstermektedir.

Bu faz kümesinin temel vizyonu, tüm yapı ekollerini **sıfırdan gerçek malzemeyle, fizik kurallarını asla atlamadan, ancak oyuncuyu tekrarlayan tıklama yorgunluğuna (`repetitive click strain`) sokmadan** tamamlanabilir kılmaktır.

### 1.1 Stratocraft Çift Hatlı UX Felsefesi (El İnşaatı + Gerçek Malzemeli Hızlı Yardım)

> [!IMPORTANT]
> **Çift Hatlı Gerçekçilik Yasası (`DUAL-TRACK-01`):**
> 1. **Hat 1 — %100 Tekil El İnşaatı (Zorunlu Temel):** Oyundaki her yapı elemanı tek tek elde gerçek malzeme ve gerçek aletlerle yapılabilir olmalıdır:
>    - **Betonarme:** Kazı (`ToolShovel`) → 4 yüzeyli kalıp (`PlywoodSheathingPanel`) + dikme (`TelescopicShoringProp`) → donatı demiri (`SteelRebarBundle`) → sıvı beton dökümü (`FreshConcreteBucket`, `0.25 → 1.0` dolum) → vibratör şişleme (`ToolConcreteVibrator`) → Nurse-Saul priz alma → güvenli kür eşiğinde kalıp/dikme sökümü (`[K]`, `%100` iade; erken sökümde XPBD çökme!).
>    - **Kâgir (Taş/Tuğla):** Harç teknesinden harç (`MortarBucket` + `ToolTrowel`) → tuğla/kesme taş örme (`FiredBrick`/`AshlarBlock`, running-bond şaşırtmalı) → kemer kalıbı (`WoodenArchCentering`) + voussoir/kilit taşı → kür sonrası kalıp sökümü.
>    - **Bitirme:** Tüm duvar ekollerinde (`MasonryBlock`, `ConcreteElement`, `Log`) kaba/ince sıva → sıva kuruma → `8` renkli `Color32` mineral boya.
> 2. **Hat 2 — Opsiyonel Gerçek Malzemeli Hızlı Yardım (`[Tab]`/`[V]` Önizle → `[Enter]` Onayla veya `[Shift]` Sürekli Süpürme):**
>    - Hızlı yardım **asla** havadan sahte blok yaratmaz, fizik/kürlenme/harç/malzeme kurallarını atlamaz!
>    - Bir sıra tuğla, bir duvar yüzü sıva/boya veya bir kalıp içi beton dökümü; envanterden/kovadan/el arabasından **orantılı gerçek malzeme, harç ve dayanıklılık tüketerek** tek seferde aynı DAG/XPBD parçalarını üretir.

### 1.2 Kırmızı Çizgiler ve Değişmez Bütçe Kuralları

| Kısıt Alanı | Zorunlu Sınır / Kural |
| :--- | :--- |
| **Dondurulmuş Sıvı Dosyaları (4 Adet)** | `FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs` dosyalarına **KESİNLİKLE dokunulmaz (`0 diff`)**. |
| **Kaplama VRAM Bütçesi** | **`< 16.0 MB` toplam (`+0.0 MB` yeni doku)**. Sıva ve 8 renkli boya tamamen UV-free `Color32` vertex kanalları, mevcut `256×16` LUT ve `SharedVoxelMaterial` üzerinden çözülür. |
| **Kararlı Durum GC Tahsisi** | **`0 B/kare`** (`ReadOnlySpan`, önceden tahsisli tamponlar, Unity Update döngüsünde LINQ/boxing yok). |
| **Derleme Kalitesi** | Unity 6 (`6000.6.7f1`) ve `.NET 10 Release` (`TreatWarningsAsErrors=true`): **`0 Error / 0 Warning`**. |
| **Taşınabilirlik** | Tüm yollar repo-göreceli (`../../Assets/...` veya `$PSScriptRoot`); yerel sürücü/kullanıcı klasörü içeren sabit mutlak yollar yasak. |

---

## 2. İş Paketleri (`İP-1 .. İP-8`)

### `İP-1` — Şantiye Sıvı Temizliği, Bağ Kapasitesi Düzeltmesi ve 1. Kat Zemin Tabliyeleri

1. **Şantiye Alanı `_fluidChunks` Temizliği (Dondurulmuş Dosyalara Dokunmadan):**
   - `Stage1InteractivePlayController.PrepareConstructionSitePadAndKit` yalnızca `_worldChunks` içindeki su/lav/asit voksellerini kontrol edip temizlemektedir; 16-bit sonlu akışkan simülasyonu `_fluidChunks` (`Dictionary<(int cx, int cz), ushort[]>`) içinde yaşadığından şantiye düzlenince su evin içine geri taşmaktadır.
   - Çözüm: Dondurulmuş 4 sıvı dosyasına **hiç dokunulmadan**, `Stage1InteractivePlayController` içinde şantiye alanı (`[minWx..maxWx, minWz..maxWz]`) ve çevresi için `_fluidChunks` okunup `maxWaterY` hesabına katılacak, pad üstü ve `padTopY + 1 .. clearTop` aralığındaki `_fluidChunks` hücreleri sıfırlanıp `_dirtyFluidChunks` işaretlenecektir.
2. **`maxBondsPerPiece` Bağ Düşürme Hatasının Giderimi:**
   - `Stage1RigidTimberBridge.UniversalPhysics.cs` içindeki `SpawnStagedSchoolHouseFromEmits` fonksiyonunda `const int maxBondsPerPiece = 12;` limiti; yoğun 2. kat döşeme kirişi, kalasları ve 13 basamaklı merdiven limonluklarında 12. bağdan sonraki basamakların/kalasların bağsız kalıp `ReevaluateStaticEquilibrium` anında aşağı düşmesine yol açmaktadır.
   - Çözüm: `maxBondsPerPiece` değeri **`>= 64`** seviyesine çıkarılacak (veya `bondCounts` üst sınırı dinamik bağ önceliğiyle: önce dikey taşıyıcı oturuşlar, sonra yanal dikişler olacak şekilde genişletilecek), böylece tüm 13 basamak ve tüm döşeme kalasları/tabliyeleri `100%` bağlanacaktır.
3. **Tüm Ekollerde 1. Kat (`Story == 0`) Zemin Tabliyesi / Döşemesi:**
   - Şu an `ReinforcedConcretePlanEmitter` yalnızca `!steel` (Betonarme) modunda `ConcreteFoundationSlab` üretirken; **Çelik İskelet (`IsSteelFrameVariant == true`)**, **Yığma Çantı (`LogCabinNotched`)** ve **Taş/Tuğla (`StoneMasonry`)** 1. katta doğrudan toprak/çimen üstünde kalmaktadır.
   - Çözüm:
     - **Çelik İskelet:** Zemin katta (`story == 0`) radye/grobeton subasman + çelik ankraj plakalı beton zemin tabliyesi (`ConcreteFoundationSlab`, `IsGrounded = true`) üretilecektir.
     - **Yığma Çantı (`LogCabinNotched`):** `story == 0` için yerden nem kesen alçak taban kirişi/kütük yastığı üstüne `FloorPlank` zemin döşemesi üretilecektir (`story == 0` kapı eşiği altında `0.16m` temiz kotla).
     - **Taş/Tuğla (`StoneMasonry`):** `story == 0` için taş blokaj / kesme taş döşeme (`MasonryWallBlock` veya taş `FloorPlank` taş kaplama tabakası, `IsGrounded = true`) üretilecektir.

---

### `İP-2` — Ekoller Arası Kritik Geometrik Düzeltmeler (Kapı Yüksekliği, Z-Fighting, Çatı Altı Boşluğu & Çatı Seçenekleri)

1. **1. Kat Kapı Açıklığı Net Geçiş Yüksekliği (`>= 2.28m` vs `1.80m` Oyuncu Kapsülü):**
   - Betonarme, Çelik İskelet, Taş/Tuğla ve Yığma Çantı emitörlerinde `bayBaseY` değerinin `Posts[A/B].GroundY` nedeniyle `BaseGroundY` altına çekilmesi (`Graph.BaseGroundY - 1.60f`), `openTopRelY = 2.26f` hesabını aşağı kaydırarak zemin döşemesi üstündeki net kapı geçişini `1.80m` oyuncu kapsülüne göre sıkıştırmakta ve kapı çarpmasına yol açmaktadır.
   - Çözüm: Kapı ve pencere açıklık kotları (`openingBaseY`, `openTopRelY`) **zemin kat döşeme üst kotundan (`storyBaseY + groundSlabTopOffset`)** referans alınacak; `storyBaseY` altı subasman/temel duvarı yalnızca taşıyıcı temel eteği olarak örülecek, böylece net kapı açıklığı tüm ekollerde **`>= 2.28m`** garantilenecektir (`HingedDoor` `doorHeightM = 2.16m` ile `>= 0.12m` üst pay kalır).
2. **Sıfır Z-Fighting Betonarme & Taş Lentolar:**
   - `ReinforcedConcretePlanEmitter` ve `MasonryPlanEmitter` içindeki kurs döngüsünde `relY >= openTopRelY` olduğunda hem `EmitReinforcedLintelBeam` / `EmitFlatStoneLintel` hem de **aynı satırda (`if (!inHoleY)`) tam boy duvar bloğu** üretilmektedir; iki eş-düzlemli kutu aynı hacimde Z-fighting üretir.
   - Çözüm: Lento/kemer kursu yüksekliğindeki duvar blokları yalnızca açıklığın solunda (`[wallTMin .. openT0 - bearing]`) ve sağında (`[openT1 + bearing .. wallTMax]`) veya lentonun üstündeki sıradan başlatılacak; lento kutusu ile duvar bloğu **asla** üst üste binmeyecektir (`0.000m` çakışma).
3. **Kat Üstü Kiriş Altı Adaptif Son Sıra (Sıfır Gökyüzü Boşluğu):**
   - `CourseHeightM = 0.45f` (`ReinforcedConcretePlanEmitter`) ve `CourseHeightM = 0.33f` (`MasonryPlanEmitter`) sabit adımlı olduğu için `3.10m` kat yüksekliğinde son sıranın üstü ile tavan kirişi (`FloorBeam`) altı arasında `0.26m`'ye varan açık gökyüzü şeridi kalmaktadır.
   - Çözüm: Son duvar sırası ile `storyTopY - beamHalfH` arasındaki kalan boşluk `>= 0.08m` ise tam olarak kalan net yüksekliğe (`remH`) göre **adaptif son duvar/hatıl dolgu sırası** üretilecek; böylece duvar ile tavan kirişi arasında sıfır gökyüzü aralığı kalacaktır.
4. **Yığma Çantı (`LogCabinNotched`) 1.–2. Kat Duvar Boşluğu Kapanışı:**
   - `NotchedLogCabinEmitter` içinde X ve Z duvarlarının yarım kurs `staggerY = coursePitch * 0.5f` kaydırması ve sabit `maxLogCenterY` kesmesi nedeniyle bir eksendeki üst kütük ile kat üst yastığı (`FloorBeam`) arasında `0.18m`'yi bulan boşluk oluşmaktadır.
   - Çözüm: X ve Z eksenlerinin son kursunda üst yastık altı (`storyTopY - beamRadius`) ile temas edecek şekilde yarım-çaplı kalkan/yastık altı sızdırmazlık kütüğü (`half-log` / adaptif üst sıra) eklenecek ve kasa (`BuckFrame`) üst kotu `storyTopY - beamRadius` ile tam birleşecektir.
5. **Eğimli Kiremit Çatı Seçeneği + Teras Çıkış Kapağı & Parapet Koruması:**
   - `ModularBuildingPlanGraph.TrySetBuildingSchool` ve `BuildStagedSchoolBlueprint`, Betonarme/Çelik ekolünü zorla `FlatTerrace` moduna kilitlediğinde oyuncu eğimli kiremit çatı seçeneğini deneyimleyememektedir. Ayrıca `Stage1RigidTimberBridge.UniversalPhysics.cs` (`RoofSheathing`) Betonarme okulunda her zaman beton/çelik malzeme atamaktadır.
   - Çözüm:
     - `[N]` Planlayıcı ve `[F2]` üzerinden Betonarme/Çelik ekolünde de **`FlatTerrace` (varsayılan) ↔ `Gable`/`Hip` (Kiremit Çatı)** serbestçe seçilebilecek; eğimli çatıda `RoofSheathing` gerçek **`MaterialIdCatalog.RoofClayTile`** (Betonarme) veya **`CorrugatedSteelDeck`** (Çelik İskelet) kullanacaktır.
     - `FlatTerrace` modunda en üst kat merdiveni çatı terasına (`VerticalLadderHatch` / teras kapağı boşluğu) çıkabiliyorsa teras plakasında merdiven deliği (`_stairCutMask`) bırakılacak ve teras çevresindeki `0.90m` parapet duvarları güvenlik korkuluğu olarak kesintisiz örülecektir.

---

### `İP-3` — Gerçekçi Kalıp, Tabliye Donatısı, Sıvı Beton Dökümü, Vibratör ve Nurse-Saul Kür/Söküm Fiziği

1. **4 Yüzeyli Çevre Kalıbı + Döşeme Kenar/Alt Kalıbı (`FormworkPanel`):**
   - Betonarme kolonlarda yalnızca tek yüzde 1 kalıp paneli yerine **4 yüzeyli kapalı kolon kalıp kutusu** (`+X, -X, +Z, -Z` ince `FormworkThicknessM = 0.05m` paneller) ve kat kiriş/döşeme kenarlarında alt + yan kalıp panelleri üretilecektir.
2. **Temel ve Kat Döşemesinde Gerçek Donatı Hasırı (`RebarCage`):**
   - Yalnızca kolonlarda değil, `ConcreteFoundationSlab` (radye temel) ve `ConcreteSlabDeck` (kat/teras döşemesi) düğümlerinden önce **yatay çelik donatı hasırı (`RebarCage`, `MaterialIdCatalog.SteelRebarMesh`)** DAG adımı olarak üretilecektir.
3. **Sıvı Beton Dökümü (`_pieceFillRatio01`: `0.25 → 1.0` Kademeli Dolum):**
   - `FreshConcreteBucket` ile kalıp içine beton döküldüğünde eleman tek tıkta katı blok olarak belirmez; her kova dökümünde `_pieceFillRatio01` (`0.25f` artışla `0.25 → 0.50 → 0.75 → 1.00`) yükselir, görsel yüksekliği/dolumu yükselir ve `WetPortlandConcrete` (`146`) parlak/ıslak tonuyla görünür.
   - `[Tab]` / `[V]` hızlı yardım seçilirse, bitişik aynı tür kalıp/döşeme yuvaları için hayalet önizleme açılır ve `[Enter]` ile **gerçek `FreshConcreteBucket` kovaları orantılı tüketilerek** döküm yapılır.
4. **Beton Vibratörü (`ToolConcreteVibrator`) Tıklama Bağlantısı:**
   - Mevcut `Stage1RigidTimberBridge.TryApplyConcreteVibratorToPiece(int pieceIdx)` metodu `Stage1InteractivePlayController` sol/sağ tıklamasına bağlanacaktır.
   - Taze betona (`WetPortlandConcrete` ve `_pieceCureRatio01 < 0.45`) vibratör uygulandığında ses/titreşim geri bildirimi ile `TemporarySupportFlags.IsVibratedConcrete` bayrağı açılır; vibratör uygulanmayan beton Nurse-Saul olgunluğunda `%55` dayanım tavanında kalırken vibrasyonlu beton `%100` dayanıma ulaşır.
5. **Nurse-Saul Kürlenme & Erken Kalıp/Dikme Sökümünde Gerçek Çökme:**
   - `[K]` söküm tuşunda `TimberStaticEquilibriumSolver.CanStripArchOrFormworkSafely` ve `CanStripConcreteFormworkOrShoring` bağlanacaktır:
     - Kolon/kiriş yan kalıbı: `cureRatio01 >= 0.22f` güvenli,
     - Döşeme altı teleskopik dikme (`ShoringProp`): `cureRatio01 >= 0.75f` güvenli,
     - Güvenli eşik sonrası sökümde **`%100` malzeme iadesi** (`PlywoodSheathingPanel`, `TelescopicShoringProp`),
     - **Erken sökümde** (oyuncu uyarıya rağmen ikinci kez `[K]` basarsa veya zorla sökerse) taze beton üzerindeki destek kalktığı için XPBD adasında **`UncuredConcreteOrEarthRequiresFormwork` çökmesi tetiklenir**!

---

### `İP-4` — Kâgir (Taş/Tuğla) Elle Örme, Çift Hatlı Sıra Önizleme, Taşçı Keskisi & Kemer Kalıbı Sökümü

1. **Serbest ve Plan-Kılavuzlu Tuğla/Taş + Harç Örme (`MortarBucket` + `ToolTrowel` + `FiredBrick`/`AshlarBlock`):**
   - Oyuncu yalnızca `[N]` plan düğümünde değil, dünyada serbest olarak da önce zemin/blok üstüne `MortarBucket` + `ToolTrowel` ile taze harç yatağı serip üzerine `FiredBrick` veya `AshlarBlock` koyarak **gerçek şaşırtmalı (`running bond`) duvar** örebilecektir.
   - Her konan tuğla/taş `MortarType.Lime` veya `MortarType.Horasan` ile başlar (`cure01 = 0.15f` survival) ve `StepStructuralMortarAndConcreteCuring` ile kürlenir; yağmur altında açık `Lime` harcı yıkanır (`Horasan` bağışık).
2. **`[Tab]` / `[V]` Sıra-Bazlı Kâgir Hızlı Yardım (`OptionalMasonryCoursePreview` → `[Enter]`):**
   - `OptionalPlankGridPreviewSession` mimarisiyle birebir uyumlu şekilde; elinde `FiredBrick` veya `AshlarBlock` varken `[Tab]` (veya `[V]` çarkı) basıldığında hedef duvar boyunca tek sıra (`1 course`) şaşırtmalı tuğla/taş hayalet önizlemesi açılır.
   - `[Enter]` ile onaylandığında çantadaki/el arabasındaki **gerçek tuğla/taş + `MortarBucket` harcı blok sayısı kadar orantılı tüketilerek** sıra örülür; eksik malzeme varsa yalnızca elde olan kadar blok konur.
3. **`ToolMasonChisel` & Kemer Kalıbı (`WoodenArchCentering`) Sökümü:**
   - `ToolMasonChisel` dünya üstündeki `RoughStoneChunk` / duvar bloklarını yontma veya kilit taşı/kemer taşı (`ArchVoussoirStone`, `ArchKeystone`) şekillendirme aksiyonuna bağlanır.
   - Kemer kalıbı `[K]` ile sökülürken `CanStripArchOrFormworkSafely(..., isArchCentering: true, hasKeystoneLocked)` denetlenir: kilit taşı (`ArchKeystone`) konmadan veya harç kürlenmeden (`cure01 < 0.35`) kalıp sökülürse kemer taşları XPBD fiziğiyle çöker; kilit taşı + kür tamamlandıktan sonra söküldüğünde `WoodenArchCentering` **`%100` iade edilir** ve kemer kendi basıncıyla ayakta kalır.

---

### `İP-5` — Evrensel Duvar Sıvası (`Kaba`/`İnce`) ve 8 Renkli `Color32` Mineral Boya Sistemi

1. **Tüm Duvar Türlerine Evrensel Sıva (`MasonryBlock`, `ConcreteElement`, `Log`):**
   - `Stage1RigidTimberBridge.TryApplyInteriorWallPlasterAimed` ve `EmitPieceCompleteLocalTriangles` içindeki yalnızca `Log` (silindir) kısıtı kaldırılacaktır.
   - **Kaba Sıva (`CobMudBall` / `Lime` harç + `ToolTrowel`):** `WallPlasterStage.ClayStrawPlasterWet (2)` → şömine/güneş kurutmasıyla `ClayStrawPlasterCured (3)`. Box (`MasonryBlock`, `ConcreteElement`) ve kütük (`Log`) yüzeylerinin tamamında `0.015m` kabuk olarak render edilir.
   - **İnce Sıva / Kireç Badana (`SlakedLimePaste` / `QuicklimePowder` + `ToolTrowel`):** `WallPlasterStage.LimeWashedPlaster (4)` — yalnızca kurumuş kaba sıva (`>= ClayStrawPlasterCured`) veya temizlenmiş taş/beton/tuğla üstüne uygulanabilir.
2. **8 Renkli `Color32` Vertex Boya Sistemi (`[R]` Renk Seç + `[Shift]` Tüm Duvar Yüzü Süpürme):**
   - **`+0.0 MB` Doku VRAM:** `Stage1RigidTimberBridge` içinde parça başına `_piecePaintColorId` (`byte`, `0 = Boyasız/Doğal`, `1..8 = 8 Mineral Boya`) tutulur.
   - **8 Kanonik Renk Paleti (`MaterialId 200..207`):** `1: Kireç Beyazı (200 / PlasterPaintWhite)`, `2: Aşı Toprağı / Terracotta (201 / PlasterPaintTerracotta)`, `3: Sarı Okra (202 / PlasterPaintOchre)`, `4: Adaçayı Yeşili (203 / PlasterPaintSage)`, `5: Çivit Mavisi (204 / PlasterPaintIndigo)`, `6: Kömür Antrasit (205 / PlasterPaintCharcoal)`, `7: Krem / Kumtaşı (206 / PlasterPaintCream)`, `8: Bordo Kırmızı (207 / PlasterPaintBurgundy)`.
   - Boyama aleti/fırçası/kovası eldeyken `[R]` ile aktif renk döngülenir (HUD'da renk önizleme etiketiyle); **tek tık** tek parçayı boyar, **`[Shift]` + tık** aynı düzlemdeki bitişik duvar yüzünü (`MasonryBlock`/`ConcreteElement`/`Log`, kova hakkı kadar tüketerek) boyar.
   - Shader/Mesh tarafında boyalı parçalar `MaterialIdCatalog.LimeWashPlaster` (`144`) veya doğrudan `Color32` / LUT + `FacetShade` modülasyonu üzerinden mevcut `StratocraftUberShader.hlsl` sözleşmesini bozmadan (`0` yeni doku) renklenir.
3. **`[F2]` Aşama 9 ve 10 Sıva/Boya Görünümü:**
   - `[F2]` Aşama 9 ("Sıvalı & Yalıtımlı Ev") ve Aşama 10 ("Tam Yaşayan Ev") tüm ekollerde (`LogPostAndFill`, `LogCabinNotched`, `StoneMasonry`, `ReinforcedConcrete`, `SteelFrame`) duvar parçalarına gerçek sıva + kireç badana/mineral boya uygular ve baked/individual chunk meshlerini yeniler.

---

### `İP-6` — Bağlanmamış Hayatta Kalma İstasyonları ve Şantiye Aletlerinin Bağlanması

1. **`OnBuildArchitecturalStationAction` Aboneliği ve 3+1 İstasyon Kurulumu:**
   - `Stage1InteractivePlayController` içinde `_recipeBookUi.OnBuildArchitecturalStationAction` olayına abone olunarak:
     - `ArchitecturalStationType.MasonryKiln` (Kireç `900°C`, Tuğla/Kiremit `950°C`, Çimento Klinkeri `1450°C` + körük)
     - `ArchitecturalStationType.MasonsChiselTable` (Kesme taş, Mermer, Kırma agrega, Çimento öğütme)
     - `ArchitecturalStationType.SteelRebarBench` (Rebar, Dikme, Ankraj, H-Kolon, X-Sac, Vibratör, Tork Anahtarı)
     - `ArchitecturalStationType.GlassPotFurnace` (Kurşunlu cam `1150°C`)
     istasyonları `[B]` Rehber Kitabından doğrudan hayalet önizleme / malzeme tüketimli kurulum (`_timberSiteRigCtrl.TryBuildArchitecturalStation`) akışına bağlanacaktır.
   - Ayrıca dünya üzerinde kurulu `Windmill` istasyonlarının yanına gidildiğinde `[E]` / `[Shift+E]` ile `SiteStationAndPileRegistry.TryLoadWindmillClinker` ve `TryCollectWindmillCement` üzerinden klinker öğütüp `PortlandCementBag` üretimi bağlanacaktır.
2. **Bağlanmamış 3 Aletin Tam Oyun İçi İşlevi:**
   - **`ChinkingMossClay`:** Kütük ev duvar derzlerine (`LogCabinNotched` ve `LogPostAndFill`) uygulandığında `_carpentryProfiles[idx].ChinkedSeamMask` bitlerini işaretler, derz arası yosun/kil dolgusunu render eder ve termal sızdırmazlığı (`SealFactor01 >= 0.70`) artırır.
   - **`SteelGuyWireBrace`:** `SteelFrame` dikili `SteelHColumn` kolonlarına geçici rüzgâr gergisi olarak bağlanır (`StructuralElementRole.SteelGuyWireBrace`); kalıcı `SteelXBrace` takıldıktan sonra `[Shift+E]` / `[K]` ile **`%100` iade edilir**.
   - **`ToolTorqueWrench`:** `SteelHColumn`, `FloorBeam` (çelik) ve `SteelXBrace` bulonlarını `Snug-Tight` geçici durumdan `Tam Tork` (`TimberJoineryKind.SteelTorqueBolt`, `TemporarySupportFlags.IsCompactedOrCured`) rijit kilidine yükseltir; sıkılmamış çelik bulonlar XPBD/denge analizinde yarı kapasitede sayılır.

---

### `İP-7` — Şantiye Lojistiği (Çoklu Yük Vinci & El Arabası) ve Binary Save/Load Kalıcılığı

1. **`PulleyCraneKit` Çoklu Malzeme Kaldırma (14.0m'ye Kadar):**
   - `Stage1TimberSiteRigController` içindeki `SiteRigInstance` yalnızca `HasLoadedLog` tutmak yerine genel bir `HoistPayloadKind` (`None`, `TimberLog`, `ConcreteBucketBatch`, `MasonryPallet`, `RebarBundle`, `SteelBeam`) ve `LoadedItemKind`/`LoadedItemSubId`/`LoadedItemCount`/`LoadedMaterialId` yapısına kavuşturulacaktır.
   - Oyuncu `PulleyCraneKit` (veya `GinPoleHoist`) vinç sepetine yerde el arabasından veya elinden **taze beton kovaları, tuğla/taş paleti, rebar demeti veya çelik H-kiriş** yükleyip `[E Basılı Tut]` ile `14.0m` (4. kat / teras) kotuna çekebilecek, üst kattan teslim alıp doğrudan döşeme/duvar kurabilecektir.
2. **El Arabası (`Stage1WheelbarrowController`) Çoklu İnşaat Malzemesi Taşıma:**
   - `IsStorableInWheelbarrow` listesine `FreshConcreteBucket`, `MortarBucket`, `FiredBrick`, `AshlarBlock`, `RoofTile`, `PortlandCementBag`, `SteelRebarBundle`, `PlywoodSheathingPanel`, `TelescopicShoringProp`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SteelAnchorBoltSet`, `ChinkingMossClay` eklenecek ve `36` yuvaya kadar yüklenip şantiyeye taşınabilecektir.
3. **Binary Save/Load Kalıcılığı (`BinaryFormatVersion = 3`):**
   - `Stage1RigidTimberBridge.WriteBinaryState` ve `ReadBinaryState` (geriye dönük `formatVersion <= 2` okuma uyumluluğu korunarak!) şu parça dizilerini de kaydedip geri yükleyecektir:
     - `_pieceRole[i]` (`byte`)
     - `_pieceMortarType[i]` (`byte`)
     - `_pieceCureRatio01[i]` (`float`)
     - `_pieceMaturityDegSec[i]` (`float`)
     - `_pieceTempFlags[i]` (`byte`)
     - `_pieceFillRatio01[i]` (`float`)
     - `_piecePaintColorId[i]` (`byte`)

---

### `İP-8` — Otomatik `.NET 10` Sözleşme Testleri ve Gerçek Oyuncu Unity PlayMode Doğrulaması

1. **`.NET 10 Release` (`TreatWarningsAsErrors=true`) Sözleşme Testleri:**
   - Tüm yeni geometri, bağ kapasitesi, kalıp/donatı/döküm/vibrasyon/Nurse-Saul kür/söküm çökme, kâgir running-bond/sıva/8-renk boya, vinç çoklu yük, el arabası ve Binary Save/Load v3 roundtrip kuralları `Tests/StandaloneCoreTests/` altında saf C# birim/sözleşme testleriyle doğrulanacaktır.
2. **Gerçek Oyuncu Unity PlayMode Test Protokolü & Görsel Denetim:**
   - Sadece `[F2]` değil, sıfırdan hayatta kalma envanteriyle gerçek oyuncu bakışından (`0` compile error, `0` console error, `4` sıvı dosyasında `0 diff`) adım adım inşa, döküm, vibrasyon, harçlı tuğla örme, `[Tab]`/`[Enter]` hızlı yardım, sıva + 8 renk boya, istasyon üretimi ve yüksek çözünürlüklü ekran görüntüsü denetimi yapılacaktır.

---

## 3. Doğrulanabilir Kabul Kriterleri (`AK-01 .. AK-24`)

| Kod | İP | Kriter ve Ölçülebilir Başarı Koşulu | Doğrulama Yöntemi |
| :--- | :--- | :--- | :--- |
| **AK-01** | `İP-1` | Şantiye pad düzleme (`PrepareConstructionSitePadAndKit`) su/lav kenarında kurulduğunda pad içi ve üstü `_fluidChunks` tamamen `0` (kuru) kalır; 4 dondurulmuş sıvı dosyası `git diff` **`0` satır** değişir. | Unity PlayMode + `git diff` |
| **AK-02** | `İP-1` | `SpawnStagedSchoolHouseFromEmits` içinde `maxBondsPerPiece >= 64`; 2 katlı tüm ekollerde 13 merdiven basamağı + tüm kat döşeme kalas/tabliyelerinin `CollapseCount == 0` olarak ayakta kalması. | `.NET 10` + Unity PlayMode |
| **AK-03** | `İP-1` | `SteelFrame`, `LogCabinNotched` ve `StoneMasonry` ekollerinin 1. katında (`Story == 0`) tam kapalı zemin tabliyesi/döşemesi üretilir (`> 0` zemin elemanı). | `.NET 10` Emit testi + PlayMode |
| **AK-04** | `İP-2` | Tüm ekollerde (`PostAndFill`, `Notched`, `StoneMasonry`, `ReinforcedConcrete`, `SteelFrame`) 1. kat kapı net geçiş yüksekliği zemin tabliyesi üstünden **`>= 2.28m`** (`1.80m` kapsül takılmadan geçer). | `.NET 10` geometri testi + PlayMode yürüme testi |
| **AK-05** | `İP-2` | Betonarme ve Taş/Tuğla duvarlarında kapı/pencere lentosu ile duvar blokları arasında `0` eş-düzlemli çakışma (sıfır Z-fighting). | `.NET 10` AABB örtüşme testi + Screenshot |
| **AK-06** | `İP-2` | Betonarme ve Taş/Tuğla üst duvar sırası ile kat kirişi altı arasında `<= 0.01m` boşluk (sıfır gökyüzü yarığı). | `.NET 10` Y-boşluk testi + Screenshot |
| **AK-07** | `İP-2` | `NotchedLogCabinEmitter` 1. ve 2. kat birleşiminde X ve Z duvarlarının her ikisinde de üst yastık altı tam kapalıdır (`gap <= 0.02m`). | `.NET 10` Y-boşluk testi + Screenshot |
| **AK-08** | `İP-2` | Betonarme/Çelik ekolünde `FlatTerrace` yanında `Gable`/`Hip` eğimli kiremit/trapez çatı seçilebilir; `FlatTerrace` çatı merdiveni varsa teras plağında açık çıkış deliği + `0.90m` parapet bulunur. | `.NET 10` çatı testi + PlayMode |
| **AK-09** | `İP-3` | Betonarme kolonlarda 4 yüzeyli kalıp kutusu (`4` `FormworkPanel`), kiriş/döşemede kenar/alt kalıp ve `ConcreteFoundationSlab` + `ConcreteSlabDeck` için `RebarCage` hasırı üretilir. | `.NET 10` DAG & Emit testi |
| **AK-10** | `İP-3` | Sıvı beton dökümünde `_pieceFillRatio01` `0.25 → 1.00` adımlarında ilerler (`WetPortlandConcrete` materyali); `[Tab]`/`[Enter]` hızlı yardım gerçek kova tüketerek dökümü tamamlar. | `.NET 10` + Unity PlayMode |
| **AK-11** | `İP-3` | `ToolConcreteVibrator` tıklaması aktif beton parçada `IsVibratedConcrete` bitini işaretler; vibrasyonlu beton `cureRatio01 = 1.0`'a ulaşırken vibrasyonsuz beton `<= 0.55f` tavanında kalır. | `.NET 10` + Unity PlayMode |
| **AK-12** | `İP-3` | Kür eşiği dolmadan (`< 0.22` yan kalıp / `< 0.75` döşeme dikmesi) sökümde uyarı + erken sökümde XPBD çökme; eşik sonrası sökümde `%100` kalıp/dikme iadesi çalışır. | `.NET 10` + Unity PlayMode |
| **AK-13** | `İP-4` | Serbest & planlı kâgirde `MortarBucket` + `ToolTrowel` + `FiredBrick`/`AshlarBlock` ile tekil şaşırtmalı duvar örülür; `Lime` harcı açık yağmurda yıkanır, `Horasan` dayanıklıdır. | `.NET 10` + Unity PlayMode |
| **AK-14** | `İP-4` | Tuğla/taş eldeyken `[Tab]`/`[V]` sıra hayalet önizlemesi açılır ve `[Enter]` gerçek malzeme + harç tüketerek tek sırayı (`running bond`) örer. | `.NET 10` + Unity PlayMode |
| **AK-15** | `İP-4` | `ToolMasonChisel` dünya üstü taş/kemer taşı işler; kemer kalıbı (`WoodenArchCentering`) kilit taşı/kür olmadan sökülürse kemer çöker, kilit sonrası sökümde `%100` iade olur. | `.NET 10` + Unity PlayMode |
| **AK-16** | `İP-5` | `MasonryBlock`, `ConcreteElement` ve `Log` duvarlarının hepsine Kaba Sıva (`CobMudBall`) ve kuruduktan sonra İnce Sıva/Kireç Badana (`SlakedLimePaste`) uygulanır ve mesh üzerinde görünür. | `.NET 10` + Unity PlayMode + Screenshot |
| **AK-17** | `İP-5` | 8 renkli `Color32` mineral boya `[R]` ile seçilir, tek tık tek parçayı, `[Shift]`+tık aynı düzlemdeki duvar yüzünü malzeme tüketerek boyar; VRAM artışı **`+0.0 MB`**. | Unity PlayMode + VRAM bütçe kontrolü |
| **AK-18** | `İP-5` | `[F2]` Aşama 9 ve 10 tüm ekollerde bitmiş sıva/boya görünümünü (`WallPlasterStage` + boya rengi) sahneye uygular. | Unity PlayMode + Screenshot |
| **AK-19** | `İP-6` | `[B]` Rehber Kitabındaki `MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench` (ve `GlassPotFurnace`) kurma düğmeleri `OnBuildArchitecturalStationAction` üzerinden gerçek istasyon kurar; `Windmill` klinker öğütüp `PortlandCementBag` üretir. | Unity PlayMode + `.NET 10` |
| **AK-20** | `İP-6` | `ChinkingMossClay` (kütük derz yalıtımı), `SteelGuyWireBrace` (geçici gergi + `%100` iade) ve `ToolTorqueWrench` (çelik bulon tam tork kilidi) oyun içinde çalışır. | `.NET 10` + Unity PlayMode |
| **AK-21** | `İP-7` | `PulleyCraneKit` 14.0m'ye kadar beton kovası, tuğla paleti, donatı demeti ve çelik H-kiriş kaldırıp üst katta teslim eder; el arabası tüm yeni inşaat malzemelerini (`36` yuva) taşır. | `.NET 10` + Unity PlayMode |
| **AK-22** | `İP-7` | `WriteBinaryState` / `ReadBinaryState` (`v3`) `_pieceRole`, `_pieceMortarType`, `_pieceCureRatio01`, `_pieceMaturityDegSec`, `_pieceTempFlags`, `_pieceFillRatio01`, `_piecePaintColorId` alanlarını kayıpsız saklar ve `v1/v2` kayıtlarını kırmaz. | `.NET 10` Binary roundtrip testi |
| **AK-23** | `İP-8` | `.NET 10 Release` (`TreatWarningsAsErrors=true`) tüm yeni + mevcut testler **`0 Error / 0 Warning`** ve `%100 PASS` geçer; kararlı durum GC Alloc **`0 B/kare`**. | `dotnet test -c Release` |
| **AK-24** | `İP-8` | Unity `script_recompile` `0` hata; canlı PlayMode protokolünde tüm 5 ekol ve gerçek oyuncu elle inşa adımları (`PT01..PT10`) 0 Console Error ve görsel kanıtlarla doğrulanır. | Unity PlayMode + Screenshot |
