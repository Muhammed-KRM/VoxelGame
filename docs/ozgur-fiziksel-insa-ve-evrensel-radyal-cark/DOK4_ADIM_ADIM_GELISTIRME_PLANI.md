# DOK4 — Adım Adım Teknik Geliştirme ve Doğrulama Planı

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1:** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Hedef, Felsefe, İş Paketleri ve Kabul Kriterleri
> - **DOK2:** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Kod Debug Akışı ve Tüm `14` "Tıkla-Tıkla Geç" Envanteri
> - **DOK3:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Radyal Menü HCI Literatürü, 6 Referans Oyun & Ahşap Karkas Mühendisliği
> - **DOK4 (Aktif):** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz R1..R6 Adım Adım Teknik Plan ve Test Matrisi

---

## 1. Faz Sırası ve Bağımlılık Diyagramı

```mermaid
flowchart LR
    R1["Faz R1<br/>Evrensel ARK Pasta-Dilimli<br/>Radyal Cark Motoru<br/>(UnifiedRadialWheelController)"] --> R2["Faz R2<br/>Sutun Tepesi 3B Kiris Besigi<br/>(TopSaddle) & Bolgesel Balta"]
    R2 --> R3["Faz R3<br/>Eğimli Mertek/Payanda Kutuk<br/>& Yapay Modsuz Kalas/Saz"]
    R1 --> R4["Faz R4<br/>Insa & 6 Atolye Istasyonu<br/>+ 9-Ekol Cark Entegrasyonu"]
    R1 --> R5["Faz R5<br/>Kristal (16), Kilic Durusu [G],<br/>Tas Yontma [R] & [F4] Carklari"]
    R3 --> R6["Faz R6<br/>Birim Testleri (T01..T18),<br/>PlayMode Audit & Kalite Kapisi"]
    R4 --> R6
    R5 --> R6
```

---

## 2. Faz R1 — Evrensel ARK Tarzı Pasta-Dilimli Radyal Çark Motoru

### Hedef Dosyalar
- **Yeni:** `Assets/_Stratocraft/Character/UnifiedRadialWheelController.cs`
- **Güncellenecek:** `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`, `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs`

### Veri Yapıları ve `0 MB VRAM` / `0 B GC` Çizim Mimarisi
1. **`RadialWheelContextId` Enum (Tüm `14` Sistemi Kapsar):**
   - `AxeCarpentry`, `PlankOrThatchSurface`, `RealLogPlacement`, `BlueprintPlanner`, `SawhorseRecipes`, `ArchitecturalStationRecipes`, `MindBuild9Ekol`, `MatterCrystalModeAndShapes`, `SoilBackfillMode`, `SwordStancesAndHalfSword`, `StoneKnappingMolds`, `CreativeDebugWeatherAndTime`.
2. **`RadialSliceSpec` (Değer Tipli Struct — Önceden Ayrılmış `RadialSliceSpec[10]` Havuzu):**
   - Alanlar: `int ActionId`, `string Label`, `string SubLabel`, `Color AccentColor`, `bool IsActiveCurrent`, `bool IsLocked`, `bool OpensSubWheel`.
   - Merkez açıklama ve etiket metinleri her açılışta mevcut önbellek dizilerine yazılır → **kararlı durumda `0 B/kare` GC alloc**.
3. **Gerçek Pasta Dilimi Çizimi (`GL.Begin(GL.TRIANGLES)` + `Hidden/Internal-Colored`):**
   - `OnGUI` veya kamera post-UI geçişinde `Event.current.type == EventType.Repaint` anında ekran ortasında (`cx, cy`) iç yarıçap `rInner = 46 px` (`deadzone = 36 px`), dış yarıçap `rOuter = 178 px` (hover olan dilimde `+14 px` büyüyerek `192 px`) olacak şekilde her dilim `10` açısal üçgen şeritle pürüzsüz pasta dilimi olarak çizilir.
   - Dilimler arası `2.5°` boşluk / ayırıcı koyu çizgi, hover dilimde parlak altın/yeşil dış yay şeridi, merkez dairede seçili dilimin adı + kısa açıklaması + `Geri (Sağ Tık)` alt-çark ipucu gösterilir.
   - **0 Yeni Doku Asset'i:** `Shader.Find("Hidden/Internal-Colored")` ile tek önbellekli `Material` (`VRAM +0.00 MB`).
4. **Tetikleme & Giriş Koruması:**
   - Bağlama göre `[V]` (inşa/alet/istasyon/kristal/toprak), `[G]` (kılıç duruşları), `[R]` (taş yontma kalıpları) basıldığında:
     - `>= 0.13 sn` basılı tut → çark açılır, kamera döngüsü kilitlenir, serbest fare gelir → fareyi dilime kaydırıp **tuşu bırak** → seçim uygulanır (`_suppressActionUntilFrame = Time.frameCount + 3`).
     - Kısa bas-çek (`< 0.13 sn`): Kullanıcı kararı `K-2`'ye göre eski tıkla-geç yerine çarkı **"açık tut (tıkla seç / sağ tıkla veya tekrar basınca kapat)"** kipinde çalıştırır; yani tıkla-tıkla geç tamamen kalkar.
   - `Esc` veya `Sağ Tık`: Alt çarktaysa ana çarka döner; ana çarktaysa hiçbir değişiklik yapmadan kapatır.

---

## 3. Faz R2 — Sütun Tepesi 3B Kiriş Beşiği (`TopSaddle`) & Bölgesel Balta Önceliği

### Hedef Dosyalar
- `Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs`
- `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs`
- `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs`

### Adım Adım Teknik Değişiklikler
1. **`PieceCarpentryProfile` Genişletmesi (`RigidTimberTypes.cs`):**
   - `public byte TopSaddleAxisMask;` (`0 = Yok`, `1 = 0°/180° (+X/-X)`, `2 = 45°/225°`, `3 = 90°/270° (+Z/-Z)`, `4 = 135°/315°` veya bitmask `1..8` ile karşıt çiftler).
   - **Bellek uyumluluğu:** Struct blitable kalır, toplam boyut artışı ihmal edilebilir (`1 byte`).
2. **`AxeCarpentryToolMode` Güncellemesi (`Stage1RigidTimberBridge.cs:3727`):**
   - Yeni mod: `TopBeamSaddle = 5` (**"Tepe Kiriş Beşiği (U-Oluk)"**).
   - Çark dilimleri (`6` dilim, ideal `<= 8` halka):
     1. `✨ Akıllı Otomatik` (baktığın yere göre seçer)
     2. `🪓 Tepe Kiriş Beşiği (U-Oluk)`
     3. `🧱 Dikey Duvar Oluğu`
     4. `🔩 Yan Kiriş Yuvası & Kertik`
     5. `🪵 Kütük Boy Kesme`
     6. `✂️ Fazla Direk Ucu Budama`
3. **Bölgesel Akıllı Balta Önceliği (`TryInspectPostForAutoAxeMode` — `Stage1RigidTimberBridge.cs:4104`):**
   - Dikili sütuna (`RigidTimberPieceKind.Post`) bakıldığında `hitPt.y` ile sütun uç koordinatları karşılaştırılır:
     - **Bölge 1 — Tepe Ucu (`hitPt.y >= topY - 0.42f`):** Varsayılan ilk seçenek **`TopBeamSaddle`**. Karşı direk varsa `[R]` otomatik ona hizalanır; oyuncu `[R]` ile `45°` adımlarla (`4` eksen çifti) kendisi de çevirebilir. *Not: Artık tepeye bakıldığında otomatik `Budama` dayatılmaz; budama sadece direğin üstünde zaten kiriş/çatı bağı varken o bağın üstünde taşan artığa bakılıyorsa veya çarktan elle `Budama` seçilirse çalışır.*
     - **Bölge 2 — Orta Yan Gövde (`footY + 0.35f .. topY - 0.45f`):** Varsayılan **`VerticalWallGroove`** (duvar örme oluğu).
     - **Bölge 3 — Planlı Ara Kat Kiriş Kotu:** Varsayılan **`SideMortiseAndNotch`** (kat kirişi yuvası).
4. **3B U-Beşik Geometrisi (`EmitCarvedLogPrism` — `Stage1RigidTimberBridge.cs:3488`):**
   - `carp.TopSaddleAxisMask != 0` ise `yMax - 0.19f .. yMax` bandında sütunun eksen boyunca iki yan kabuk kulakçığı korunur, ortadaki şerit `0.19m` aşağı oyularak içi açık `MaterialIdCatalog.WoodPlank` yarım-ay / U-yatak şeklinde üretilir (`0` yeni doku VRAM!).
5. **Zıvanasız Tepe Kirişi Oturuşu (`EvaluateSmartHorizontalPlacement`):**
   - Yatay kütüğün her iki ucundaki destek kontrolünde:
     - Destek ucu **Tepe Beşiği (`TopSaddleAxisMask != 0`)** veya **Yan Kiriş Yuvası (`SideMortise`)** üzerine oturuyorsa **`TenonEndMask` zorunluluğu aranmaz**! Yalnızca dikey duvar oluğuna (`VerticalWallGroove`) geçecek duvar kütükleri için elle zıvana dili (`TenonEndMask`) açılması istenir.
   - Kütük yerleştirmede iki tepe beşiği arasına bakıldığında kütük uçları direk merkezlerinin üstündeki U-beşik eksenine milimetrik oturur ve `TimberJoineryKind.SaddleNotch` bağı kurulur.

---

## 4. Faz R3 — Eğimli Mertek / Payanda Kütüğü & Yapay Modsuz Kalas / Saz Yüzeyleri

### Hedef Dosyalar
- `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs`
- `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs`
- `Assets/_Stratocraft/Physics/RigidTimber/TimberCabinInteriorSystem.cs`

### Teknik Tasarım
1. **Eğimli Kütük (Mertek & Çapraz Payanda) Yerleştirme (`EvaluateInclinedTimberBetweenSupports`):**
   - Kütük (omuzda / el arabasında) tutulurken oyuncu iki desteğe (alçak saçak kirişi/tepe beşiği ile yüksek mahya kirişi/direği) hizalı bakarsa ve kot farkı `|yA - yB| > 0.25m` ise sistem bunu reddetmez:
   - Kütüğü `A` noktasından `B` noktasına eğimli **Mertek / Payanda (`RigidTimberPieceKind.Rafter` veya eğimli `Beam`)** olarak önizler (`2` uçta `TimberJoineryKind.Pegged` bağıyla her iki desteğe kilitlenir; net boy gerekiyorsa kalan parça yere düşer veya `[M]` ölçüsü birebir çalışır).
2. **Yapay "Çatı / Döşeme Modu"nun Silinmesi (`TryEvaluateUnifiedSurfacePlankOrThatch`):**
   - `TimberPlank` veya `ThatchBundle` eldeyken çarkta yalnızca **3 gerçek fiziksel seçenek** bulunur:
     1. **`✨ Bağlama Göre Otomatik Yüzey` (Varsayılan):** Baktığın iki komşu taşıyıcının (`Beam`, `RidgeOrTieBeam`, `Rafter`, üst `WallLog`, `Post`) kot farkına göre:
        - `|yA - yB| <= 0.25m` → **Yatay Döşeme / Düz Tavan** (`4× Kalas` veya `2× Saz`),
        - `0.25m < |yA - yB| <= 4.5m` → **Eğimli Çatı Kaplaması** (iki kirişe tam paralel eğim + saçak taşması, `4× Kalas` veya `2× Saz`),
        - İki dikey direk arası → **Kalas Duvar / Korkuluk** (`2–4× Kalas`).
        - **Destek yoksa (havaya bakılıyorsa):** Kırmızı uyarı: `"❌ Havada duramaz! Önce altına kiriş veya sütun kur."`
     2. **`🪵 Tekil Tahta / Serbest Açı` (`1× Kalas` veya `1× Saz`):** `[R]` ile yatay/dikey/eğimli döndürülür; yalnızca en az bir mevcut katı yapı parçasına veya zemine temas ediyorsa yerleşir (havada bırakılamaz), gerçek fizik bağı (`Pinned` / `Pegged`) alır. Korkuluk, rampa veya özgün tasarımlar için tam Minecraft özgürlüğü sağlar.
     3. **`🪜 Kat Merdiveni` (`1× StairKit`):** Eğimli yürüyüş merdiveni.
3. **Etiket-Bağımsız Yağmur ve Sıcak Oda Kontrolü (`TimberCabinInteriorSystem.cs`):**
   - Yağmur koruması ve kapalı oda tespitinde yalnızca `RigidTimberPieceKind.Rafter` değil, oyuncunun/odanın üst izdüşümünde yer alan her katı ahşap/saz/kütük örtü (`Rafter`, `FloorDeck`, yoğun `WallLog` tavanı, `WoodPlank` / `ThatchTile` parçaları) geçerli **fiziksel üst örtü** sayılır.

---

## 5. Faz R4 — Tüm İnşa & Atölye Döngülerinin Evrensel Çarka Taşınması (`#1–#7`, `#9`)

- **Bıçkı Sehpası (`#5`, `10` tarif):** Ana çarkta `2` kategori (`🪵 Kalas & Yapı Merdiveni`, `🚪 Kapı, Pencere & Ev İçi Kitleri`) → seçilen kategorinin alt çarkında en fazla `5–6` tarif; fareyi bırakınca aktif tarif ayarlanır.
- **6 Mimari Atölye İstasyonu (`#6`, `BuildingSiteLogisticsController.cs`):** İstasyon önünde `[V Basılı Tut]` atölye kimliğine göre (`Harç Teknesi`, `Tuğla Fırını`, `Taşçı`, `Cam Ocağı`, `Çelik Hadde`, `Bıçkı`) aktif tarifleri pasta dilimlerine döker, `SetStationProfileByIndex(uint stationId, int profileIdx)` ile doğrudan tek seferde ayarlar.
- **9-Ekol & Modüler İnşa (`#7`, `Stage1MindBuildingController.cs` + `Stage1WorldLooseBuildController.cs`):** Eski `[V]` / `[G]` / `[R]` karmaşası kalkar. Tek `[V Basılı Tut]` çarkında `Yapı Parçası` seçilirken alt dilimlerde `Malzeme (6: Çam, Demir Odunu, Taş, Bazalt, Mermer, Çelik-Obsidyen)` ve `Kesit (İnce / Standart / Ağır)` tek hareketle seçilir (`[R]` sadece `90°` döndürmeye ayrılır!).
- **Toprak / Kil / Kum Zemin Dolgu (`#9`, `Stage1InteractivePlayController.cs:373, 4076, 8417`):**
  - `enum SoilPlacementMode { FlushLevelWithGround = 0, NaturalMound = 1, SlopeBlend = 2, LooseClod = 3 }` eklenir; eski `bool _soilVoxelBackfillMode` bu 4-kipli radyal çarka taşınır.
  - **`FlushLevelWithGround` Algoritması (`TryPlaceSoilWithMode`):** Tıklanan çukur hücresi (`wx, wy, wz`) etrafındaki `3×3` halkanın ortalama dolu zemin kotu (`rimY`) örneklenir (`SampleSurroundingRimSurfaceY`). Eklenecek voksel `wy > rimY` ise veya üst hücreyi tümsek yapacak seviyedeyse `rimY` kotuna kilitlenerek (`Surface Nets` yoğunluk/komşu dengesiyle) çukuru çevre zeminle sıfıra sıfır düz kapatır.
  - **`NaturalMound`:** Serbest tepecik/set yığar; **`SlopeBlend`:** Ön/arka kotları lineer eğimle bağlar; **`LooseClod`:** Kömür ocağı/Bloomery için 3B serbest topak bırakır.

---

## 6. Faz R5 — Madde Kristali (`#8` + Şeffaf Önizleme + `22` Şekil), Kılıç Duruşları (`#10`), Taş Yontma (`#11`), Tekerlek (`İP-8`) & `[F4]` Çarkları (`#12–#14`)

- **Madde Kristali (`#8`, `Stage1MatterCrystalAndMiningController.cs`, `HybridSurfaceNetsAndShapeMesher.cs`):**
  - **Görüş Dostu Şeffaf Önizleme (`İP-7`):** `_placementGhostGo` üzerindeki opak `SharedVoxelMaterial` kaldırılır; yerine önbellekli **yarı-saydam hologram materyali** (`alpha ~ 0.28–0.34`, `ZWrite = Off`, `0` yeni doku VRAM) atanır.
    - **Doğal / Düzleme / Vakum Modları:** Yeşil dikenli `FacetedCrystalSpire (7)` ve dev `rXZ * 1.90f` kütlesi silinir; bunun yerine zeminin/hedefin hemen üstüne oturan ince **`0.04m` yüksekliğinde dairesel hedef halkası + merkez artı** (`EmitGroundTargetRing`) çizilir (`0` görüş kapatma).
    - **Mimari Mod:** Seçili şeklin gerçek geometrisi şeffaf (`alpha ~ 0.30`) yeşil/sarı/turuncu/kırmızı stres rengiyle çizilir.
  - **Genişletilmiş `22`-Şekil Kataloğu & 4 Kategorili Alt Çark:** `ShapeWheelCycle` dizisine `ArchitecturalShapeCatalog.cs:35-40`'taki `15..20` (`ArrowSlitWall = 15`, `ButtressSupport = 16`, `CorniceMolding = 17`, `GothicArchHalf = 18`, `GratingFrame = 19`, `TrophyPlinth = 20`) eklenir ve `HybridSurfaceNetsAndShapeMesher` üçgen üreticileri doğrulanır. `[C]` açıkken `[V Basılı Tut]` ana çarkta:
    1. `🌿 Doğal Arazi Fırçası`
    2. `📐 Yer Düzleme (Astroneer)`
    3. `🧱 Blok & Duvarlar` *(Alt Çark: `Tam Küp`, `Yarım Döşeme`, `Çeyrek Kiriş`, `Ok Mazgalı (15)`, `Korniş (17)`, `Izgara Kafes (19)`)*
    4. `⛰️ Rampa & Çatı Köşeleri` *(Alt Çark: `45° Rampa`, `22.5° Alt/Üst Rampa`, `45° İç/Dış Çatı Köşesi`, `Merdiven`)*
    5. `🏛️ Kemer, Sütun & Detay` *(Alt Çark: `Sekizgen Sütun`, `Kemer Taşı`, `Kilit Taşı`, `Gotik Kemer (18)`, `Dış Payanda (16)`, `Sütun Kaidesi (20)`, `Mazgal (6)`, `Kristal Sivri (7)`, `Mikro-Blok (63)`)*
    6. `🎯 Vakum & Fırça Yarıçapı (1..5m)` *(Alt Çark)*
    *(Mevcut `[Alt]` `3×6` malzeme paleti korunur.)*
- **Fare Tekerleği `Slot 0 <-> Slot 1` Düzeltmesi (`İP-8`, `Stage1HolsterAndBackpackController.cs:327-337`):**
  - `SelectedHotbarIndex` (`-1` = Boş El `Slot 0`, `0..8` = `Slot 1..9`) toplam **`10` yuva** üzerinden döndürülür:
    ```csharp
    int cur10 = InventoryUi.SelectedHotbarIndex + 1; // 0=Bos El, 1..9=Slot 1..9
    int next10 = (cur10 + dir + 10) % 10;
    InventoryUi.SelectHotbarSlot(next10 - 1);
    ```
  - Böylece `Slot 0 -> 1 -> 2 -> ... -> 9 -> 0` ve tersi eksiksiz çalışır; `Slot 1` artık asla atlanmaz.
- **Kılıç Dövüş Duruşları (`#10`, `Stage1DirectionalCombatBridge.cs`):**
  - Kılıç eldeyken `[G Basılı Tut]` (veya `[V Basılı Tut]`): `4` Dojo Duruşu (`Demir Dağ`, `Turna`, `Şahin`, `Yıldırım Iaido` — kilitli olanlar soluk + kilit simgesiyle) + `⚔️ Yarı-Kılıç (Halbschwert)` tek çarkta! (Mevcut `[X]` kısa yolu istenirse ek olarak korunabilir.)
- **Taş Yontma (`#11`, `Stage1StoneKnappingController.cs`):**
  - Yerdeki taşa `[R]` basınca `[1..4]` rakam aramak yerine anında 4-dilimli `⛏️ Kazma Başı / 🪓 Balta Başı / 🔪 Bıçak Ağzı / 🥄 Mızrak-Kürek Ağzı` çarkı açılır.
- **`[F4]` Geliştirici Test Çarkı (`#12–#14`):**
  - `[F4]` açıkken `[F11 Basılı Tut]` veya çark kısayolu üzerinden `6` Hava Durumu, Mağara Katmanları (`75m / 54m / 12.2m`) ve Zaman Ölçeği (`1x..600x`) seçilebilir (`[F11]` / `[F12]` / `[`-`]` hızlı tuşları koruma bayrağına bağlı kalır).

---

## 7. Faz R6 — Doğrulama, Birim Test Matrisi (`T01..T18`) & Kalite Kapısı

### Birim & Entegrasyon Testleri (`Tests/StandaloneCoreTests/`)

| Test ID | Kapsam | Doğrulanan İnvariant |
| :--- | :--- | :--- |
| `T01` | Bölgesel Balta Önceliği | Yeni dikili sütunun tepesine (`topY - 0.25m`) bakınca `TopBeamSaddle`; gövdeye bakınca `VerticalWallGroove` döner |
| `T02` | `TopSaddle` + Kiriş Zıvana Muafiyeti | İki `TopSaddle` açılmış direk tepesine `TenonEndMask == 0` kütük yerleştirilebilir ve `StaticAnchored` bağlanır |
| `T03` | Duvar Oluğu Zıvana Koruması | Dikey duvar oluğuna `TenonEndMask == 0` kütük konulması reddedilmeye devam eder (`0` regresyon) |
| `T04` | Eğimli Mertek Denge Testi | Alçak kiriş (`2.6m`) ↔ yüksek mahya (`4.1m`) arası konan eğimli mertek `TimberStaticEquilibriumSolver`'da `%100` ayakta kalır |
| `T05` | Modsuz Kalas/Saz Otomatik Yüzey | Yatay iki kiriş arasında düz döşeme, eğimli iki kiriş arasında eğimli çatı, boş havada RED üretir |
| `T06` | Alt Taşıyıcı Kırılınca Çöküş | Eğimli mertek veya alt direk kaldırılınca üstündeki serbest tahtalar/çatı havada kalmaz, çöker |
| `T07` | Fiziksel Yağmur & Isı Yalıtımı | Düz ahşap tavanlı (özel çatı parçası olmayan) kulübe `IsSheltered == true` ve `WarmRoom == true` olur |
| `T08` | Radyal Açı & Deadzone Matematiği | `r < 36 px` için `-1` (iptal); `4/6/8` dilim için açı-dilim eşlemesi `%100` deterministik |
| `T09` | İstasyon / Kristal / Kılıç Doğrudan Seçim | `SetStationProfileByIndex`, `SetCrystalShapeId`, `SetMartialStanceDirect` alt/ana indeksleri döngüsüz atar |
| `T10` | Toprak Çukuru Düz Kapatma (`Flush`) | `SoilPlacementMode.FlushLevelWithGround` ile çukur kapatıldığında çevre zemin kotunu (`rimY`) aşmaz, tümsek yapmaz |
| `T11` | Kristal Şeffaf Halka & `22` Şekil (`15..20`) | Doğal modda şeffaf ince halka (`height <= 0.06m`) çizilir; `15..20` mimari şekilleri geçerli mesh üretir |
| `T12` | Tekerlek `0 <-> 1` Tam `10`-Yuva Döngüsü | `SelectedHotbarIndex = -1` iken `+1` ilerleyiş `0` (`Slot 1`), `0` iken `-1` geri geliş `-1` (`Slot 0`) döndürür |
| `T13` | Bütçe & Sıvı Donukluğu | `0` yeni doku (`VRAM < 16.0 MB`), `0 B/kare` GC, `4` sıvı dosyası `0 diff` |

### Değişecek & Eklenecek Dosya Özeti
1. `Assets/_Stratocraft/Character/UnifiedRadialWheelController.cs` *(Yeni)*
2. `Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs` *(Tepe beşiği maskesi)*
3. `Assets/_Stratocraft/Physics/RigidTimber/TimberCabinInteriorSystem.cs` *(Fiziksel üst örtü yalıtımı)*
4. `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` *(`TopSaddle` geometrisi/önceliği, eğimli mertek, modsuz yüzey yerleştirme)*
5. `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs` *(Eski kutu çarkın yerine `UnifiedRadialWheelController` bağlanması, kalas/kütük hayaletleri)*
6. `Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs` & `Assets/_Stratocraft/Voxel/Meshing/HybridSurfaceNetsAndShapeMesher.cs` *(Şeffaf hologram/halka önizleme & `15..20` şekilleri)*
7. `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` *(Fare tekerleği `10`-yuvalı `0 <-> 1` düzeltmesi)*
8. `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs`, `BuildingSiteLogisticsController.cs`, `Stage1MindBuildingController.cs`, `Stage1WorldLooseBuildController.cs`, `Stage1DirectionalCombatBridge.cs`, `Stage1StoneKnappingController.cs`, `Stage1InteractivePlayController.cs` *(Evrensel çark sağlayıcıları + `4`-modlu Toprak `Flush` çarkı)*
9. `Tests/StandaloneCoreTests/FreeBuildAndRadialWheelTests.cs` *(Yeni — `T01..T13` NUnit testleri)*

### Kalite Kapısı Hedefleri
- `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release`: **%100 PASS (`0` hata / `0` uyarı)**
- Unity 6 `script_recompile` & `console_get`: **`0 Error / 0 Warning`**
- Canlı PlayMode `script_eval`: Sütun tepesi U-beşik -> zıvanasız kiriş -> eğimli mertek -> modsuz kalas/saz yüzey -> radyal çark `14` sistem testi **PASS**
- **Bütçe & Koruma:** `VRAM < 16.0 MB` (`0` yeni doku), `0 B/kare` GC Alloc, `4` dondurulmuş sıvı dosyası `0 diff`.
