# 🛠️ DOK4 — Adım Adım Geliştirme ve Doğrulama Planı

> **Üst Navigasyon (4'lü Doküman Seti):**
> [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **[DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)**

---

## 1. Dönüşüm Yol Haritası ve Faz Bağımlılıkları

```mermaid
flowchart LR
    P1["Faz P1: Acil Cati & Temizleme\n(7.4m Direk Sil, F2 Cati, Kapsama=Sil)"] --> P2["Faz P2: Cokgen HousePlanGraph\n(4/6/8-gen, Uzatilmis, Kose Cekme, Cati)"]
    P2 --> P3["Faz P3: Ic Oda Bolucu\n(Bos, Koridor, L-Salon, Atolye)"]
    P3 --> P4["Faz P4: Katmanli Insa & Sutunlu Kutuk Ev\n(4-Asama UX + Snap + %100 Calisir Ekol 1)"]
    P4 --> P6["Faz P6: Kalite Kapisi & PlayTest\n(.NET 10 + PlayMode 60-100+ FPS)"]
    P6 -.->|"Sonraki Adim (Ayri Onay)"| P5["Faz P5: Yigma Kutuk -> Tas -> Beton"]
```

> **Stratejik Kural:** Önce **Faz P1 -> P4 + P6** ile **Parametrik Çokgen Ev Planlayıcı + Katmanlı Plan-Üstü İnşa + 1. Ekol: Sütunlu Kütük Ev (`LogPostAndFill`)** `%100` kusursuz hâle getirilecektir. Yığma kütük, taş ve beton ekolleri (`Faz P5`) bu çekirdek kusursuzlaştıktan hemen sonra tak-çalıştır olarak eklenecektir.

---

## 2. Eklenecek / Değişecek Dosyalar ve Çekirdek Veri Yapıları

### Saf C# Çekirdek Plan Motoru (`Assets/_Stratocraft/Core/Construction/` — `.NET 10` Test Edilebilir, `0 B` GC)
1. **`HousePlanGraph.cs`**
   - `FootprintPreset`: `Rectangle4`, `Pentagon5`, `Hexagon6`, `ElongatedHexagon6`, `Octagon8`, `LShape`, `FreePolygon`
   - `RoofStylePreset`: `Gable`, `Hip`, `Shed`, `FlatTerrace`
   - `InteriorLayoutPreset`: `EmptyOpenHall`, `CenterCorridorRooms`, `LHallAndBedrooms`, `WorkshopAndLiving`, `ManualInteriorWalls`
   - `PlanVertex2D`, `PlanWallEdge` (uzunluk, kalınlık, kapı/pencere açıklıkları, dış/iç/kilitli-mevcut duvar bayrağı, `IsGableEnd`), `PlanStoryLayer`, `PlanRoomCell`
   - Canlı düzenleme & birleştirme API'leri:
     - `CreateFromTwoCorners(Vector2 a, Vector2 b, FootprintPreset preset, float sideRatio)`
     - `MoveVertex(int vertexIdx, Vector2 newPos, bool orthoSnap)`
     - `DragWallEdgeNormal(int edgeIdx, float deltaOffset, bool preserveParallel)`
     - `SetWallEdgeLength(int edgeIdx, float targetLengthM)`
     - `SetWallEdgeOpenings(int edgeIdx, bool hasDoor, int windowCount, bool isGableEnd)`
     - `SetStoryCount(int stories)` / `SetRoofStyle(RoofStylePreset style, float pitchDeg)`
     - `ImportBuiltBoundary(IReadOnlyList<BuiltWallSegment> physicalWalls)` (dışı bitmiş evin duvarlarını kilitli sınır olarak okuma)
     - `TrySnapAndMergeWing(HousePlanGraph incomingWing, float snapRadiusM = 0.45f)` (iki planı/kanadı birleştirme, ortak duvarı iç duvara çevirme)
     - `RebuildStructuralGridAndOpenings()` (boyuta göre otomatik taşıyıcı iç sütun/kiriş ağı, mertek aralıkları `<= 1.85m`, kalkan dikmeleri — **sıfır `7,4m` garip orta direk**)
2. **`StraightSkeletonRoofSolver.cs`**
   - Herhangi bir dışbükey/düzgün çokgen (4-gen, uzatılmış 6-gen, 8-gen, L-tipi) için 2D Straight Skeleton + Beşik (`Gable`) / Kırma (`Hip`) / Tek Eğim (`Shed`) mertek düzlemleri, mahya hatları, kalkan dikme noktaları ve baca/kapak boşluğu olmadan kapanan çatı yüzey alanlarını hesaplar.
3. **`PolygonRoomPartitioner.cs`**
   - Seçilen `InteriorLayoutPreset`'e göre çokgen kat alanını orantılı odalara böler; bölme duvarlarını, kapı geçişlerini (`DoorOpening`) ve 2+ katlarda çakışmayan `StairwellOpening` merdiven boşluğunu `HousePlanGraph` içine yazar.
4. **`IBuildingSchoolPlanEmitter.cs` & `PostAndFillLogCabinEmitter.cs`**
   - `HousePlanGraph`'ı somut `BlueprintNodeSpec` hedeflerine + **alan/bölge kapsama kutularına (`PlanCoverageZone`: döşeme/çatı OBB)** dönüştürür.
   - İlk tam uygulama: `PostAndFillLogCabinEmitter` (Sütunlu Kütük Ev — direk, eşik/kuşak/kat kirişleri, duvar kütükleri, kapı/pencere boşluğu lentoları, mertek + mahya + çatı tahtaları).

### Unity Köprü ve UX Katmanı
5. **`Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs`** (`K-1` Şantiye Mimar Kamerası)
   - `[N]` açıldığında karakterden yumuşakça yukarı-çapraz kuşbakışı/izometrik moda (`35°–85°`, `WASD` pan, Sağ Tık yörünge, Tekerlek zoom) geçer; Survival modunda `~30 m` şantiye yarıçapını korur.
   - **Kat Kesiti (*Floor Cutaway*):** Seçili `ActiveEditStoryIndex` üstündeki katların ve çatının görsel hayaletlerini/parçalarını geçici gizler/saydamlaştırır.
   - **`[F5]` Anlık FPS Önizleme:** Tek tuşla karakter göz hizasına iner/çıkar.
6. **`Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs`**
   - **Sol Mimar Şeridi UI (`K-2`):** Yapı Ekolü (`Sütunlu Kütük` aktif + gelecek ekoller), Ayak İzi (`4/5/6/Uzatılmış 6/8`-gen, `L-Tipi`, `Serbest`), Kat (`1–4`), Çatı (`Beşik/Kırma/Tek Eğim/Düz`), İç Oda Düzeni (`Boş/Koridor/L-Salon/Atölye/Elle`). `[B]` Sekme 1 burayı açan kısayoldur.
   - **Aşamalı Katman Filtresi (`BlueprintBuildStage`: `1: Direkler`, `2: Duvarlar`, `3: Kiriş & Döşeme`, `4: Mertek & Çatı`):** Tüm `225` tel kafesi aynı anda çizmek yerine yalnızca aktif aşamanın parçalarını ve hafif ana hacim dış konturunu çizer.
   - **Canlı Düzenleme Tutamaçları + Seçili Duvar Mini Kutusu (`K-3`):** Plan yere konduktan sonra köşe/kenar `Sol Tık Sürükle` ile canlı uzatılır; tek tıklanan duvarın yanında **`Uzunluk (m)`**, **`Kapı`**, **`Pencere`**, **`Eğimli/Kalkan`** mini kutusu açılır.
   - **Mevcut Yapı Sınırı & Otomatik Plan Birleştirme (`K-4`):** `Stage1RigidTimberBridge` üzerindeki bitmiş duvarları kilitli sınır olarak okur; dışarıdan gelen plan/kanat `<= 0.45 m` yaklaşınca otomatik birleşir.
   - **Bölgesel Kapsama Eşleştirmesi + Otomatik Temizlenme:** Döşeme ve çatı kalasları `>= %85` alan örtüşmesiyle tamamlanır; `_openingMarkers` ve şömine rehberi ilgili eleman takılınca anında silinir; `%100` olunca plan + HUD otomatik kapanır; ayrıca HUD/çark üzerinden tek tuşla `Planı Tamamla / Sil` eklenir.
7. **`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs`**
   - `[F2]` Aşama 7 çatı hatası düzeltilir: son sıra tam mahyaya ulaşır + **Mahya Kapak Tahtası (`RidgeCapBoard`)** eklenir; baca boşluğu `b == 0` sırasındaki tüm `1.775m` tahtayı silmek yerine bacanın sol ve sağına **iki kısa kalas** keserek bacayı sıkıca sarar.
   - Çokgen çatı ve eğimli mertek/kalas hedeflerine akıllı plan-üstü yapışma (`EvaluateBlueprintSnap`) eklenir; alan kapsama sorgusu `ComputePlanZoneCoverageRatio` sunulur.

---

## 3. Faz Faz Uygulama Planı (`Faz P1 .. P6`)

### Faz P1 — Acil Kök Düzeltmeler (`[F2]` Çatı + `7,4m` Direk + Plan Silinmesi)
1. [`Stage1TimberBlueprintPlannerController.cs:1997`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1997): Orta odaya dikilen `if (lenF > 4.0f) AddRidgePostIfMissing(...)` garip `7,4m` direk kodunu kaldır; `L1631` iç dikmelerini yalnızca kat kiriş düğümüne kadar ve gerçek açıklık eşiğine (`> 4.4 m`) bağla.
2. [`Stage1RigidTimberBridge.cs:4435–4500`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4435-L4500): `[F2]` Aşama 7 çatısında mahya üst boşluğunu ek son sıra + `RidgeCapBoard` ile kapat; baca kesimini tek tam sırayı atlamak yerine bacanın sol/sağ kenarına göre `segLeft` ve `segRight` iki parça olarak üret.
3. [`Stage1RigidTimberBridge.cs:10229–10309`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10229-L10309) & [`Stage1TimberBlueprintPlannerController.cs:2544–2561`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2544-L2561): Döşeme ve çatı kaplaması için `PlanCoverageZone` (`>= %85` alan örtüşmesi) ekle; kapı/pencere/şömine yerleştirilince `_openingMarkers` & `_autoHouseHearthGuideGo` temizle; `%100` tamamlanınca planı otomatik kapat (`Planı Gizle / Tamamla` butonu/tuşu dahil).

### Faz P2 — Parametrik Çokgen Plan Motoru & Şantiye Mimar Kamerası (`HousePlanGraph` + `StraightSkeletonRoofSolver` + `ArchitectSiteCameraController`)
1. `HousePlanGraph` ve `StraightSkeletonRoofSolver` sınıflarını saf C# olarak yaz (`Assets/_Stratocraft/Core/Construction/`).
2. `4`-gen, **`5`-gen (asimetrik duvar destekli)**, `6`-gen, **Uzatılmış `6`-gen**, `8`-gen ve `L`-tipi şablonları, kat sayısı (`1..4`), duvar boyu ayarını (`SetWallEdgeLength` + **Seçili Duvar Mini Kutusu**) ve canlı **köşe / duvar sürükleyerek yeniden hesaplama** mekaniğini bağla.
3. **`ArchitectSiteCameraController`** (`[N]` Şantiye Mimar Kamerası: `30 m` yarıçap koruması, `WASD`/orbit/zoom, Kat Kesiti, `[F5]` FPS önizleme) ve **Sol Mimar Şeridi** (`[B]` Sekme 1 kısayoluyla) arayüzünü ekle.
4. Açıklık büyüklüğüne göre otomatik strüktürel adaptasyonu (`<= 3.8m` iç sütunsuz, `> 3.8m` kat içi ara direk + kiriş ağı, çok geniş çatıda gergi + makas) kur.

### Faz P3 — Otomatik İç Oda Bölücü, Düzen Şablonları & Plan Birleştirme
1. `PolygonRoomPartitioner` ile 5 düzeni (`Açık Plan`, `Merkez Koridor`, `L-Salon + Yatak Odaları`, `Atölye + Yaşam`, `Elle İç Duvar`) implemente et.
2. Her iç duvar birleşimine otomatik geçilebilir kapı, her dış odaya pencere ve çok katlılarda merdiven boşluğu yerleştir.
3. **`ImportBuiltBoundary` + `TrySnapAndMergeWing` (`<= 0.45 m`):** Bitmiş evin dış duvarlarını kilitli sınır olarak okuyup içine oda eklemeyi ve bitişen yeni planı L/T çatı ile birleştirmeyi bağla.

### Faz P4 — Katmanlı Plan-Üstü İnşa & Kusursuz Sütunlu Kütük Ev (`LogPostAndFill`)
1. `PostAndFillLogCabinEmitter` ile `HousePlanGraph`'ı gerçek direk, oluk, zıvana, duvar kütüğü, kiriş, kalas döşeme, mertek, mahya ve çatı tahtası yuvalarına çevir.
2. Sahne render katmanını **4 Aşamalı Katmanlı Görünüme** geçir (aktif aşama parlar, kalan yapı ince dış silüet olarak kalır; oyuncu istediğinde serbest inşa veya aşama atlama yapabilir).
3. Elinde direk/kütük/kalas/saz varken aktif aşama yuvasına pürüzsüz yapışma + `OptionalPlankGridPreviewSession` uyumunu tamamla.

### Faz P5 — Sonraki Ekollerin Tak-Çalıştır Bağlanması *(Kütük Ev Tam Bitip Onaylandıktan Sonra)*
- `NotchedLogCabinEmitter` (Sütunsuz Tek Katlı Yığma Kütük Ev) → `StoneMasonryEmitter` (Taş Ev) → `ReinforcedConcreteEmitter` (Betonarme/Çelik) → `AdobeCobRammedEarthEmitter` + `93..115` inşaat aletleri.

### Faz P6 — Doğrulama Matrisi & Kalite Kapısı (`T-P01 .. T-P18`)

| Test ID | Doğrulama Kapsamı | Hedef Sonuç |
| :--- | :--- | :--- |
| `T-P01..T-P04` | `.NET 10`: `4/6/Uzatılmış6/8`-gen + `MoveVertex` + `DragWallEdge` + `StraightSkeletonRoofSolver` | Tüm köşe çekmelerde sıfır çökme, sıfır dejenere üçgen, su sızdırmaz çatı düzlemleri |
| `T-P05..T-P07` | `.NET 10`: `PolygonRoomPartitioner` 4 oda düzeni + merdiven boşluğu + kapı erişilebilirliği (`BFS`) | Tüm odalara kapı erişimi %100, koridor dışı çakışma yok |
| `T-P08..T-P10` | `.NET 10`: `PostAndFillLogCabinEmitter` açıklığa göre iç sütun adaptasyonu & `0` adet `7,4m` hayali direk | `3.5m` evde 0 iç direk; `8m` evde kat kiriş düğümlü iç direk; `7,4m` mahya direği yok |
| `T-P11..T-P13` | Unity PlayMode: `[F2]` Aşama 7–10 çatı tamlığı + baca etrafı kesimi | Mahya kapaklı tam örtüşme, baca yanında dev delik yok (`0 Error / 0 Warning`) |
| `T-P14..T-P16` | Unity PlayMode: `[N]` çokgen çizim -> köşe/duvar uzatma -> katmanlı inşa -> `%100` tamamlanınca tam kaybolma | Tüm hayalet çizgiler, `_openingMarkers` & şömine rehberi `%100` silinir; HUD kapanır |
| `T-P17..T-P18` | Performans & Koruma Gates: `.NET 10` tam paket + `Fluids 0 diff` + `60–100+ FPS` + `0 B/kare` GC | `459+` test PASS, `0` sıvı diff, `< 16 MB` VRAM, `0` Unity Console Error |
| `T-P19..T-P20` | `.NET 10` & PlayMode: `5`-gen asimetrik duvar çekme + Seçili Duvar Mini Kutusu + `ArchitectSiteCameraController` (`30m` yarıçap + `[F5]` FPS önizleme) | Uzak duvar seçimi sorunsuz, asimetrik `5`-gen çatı su sızdırmaz kapanır |
| `T-P21..T-P22` | `.NET 10` & PlayMode: Bitmiş dış kabuğun içine sonradan iç oda ekleme (`ImportBuiltBoundary`) & bitişen 2 planın L/T çatıda birleşmesi (`TrySnapAndMergeWing`) | Ortak duvar iç duvara döner, çatılar L/T dereyle tek parça birleşir |
