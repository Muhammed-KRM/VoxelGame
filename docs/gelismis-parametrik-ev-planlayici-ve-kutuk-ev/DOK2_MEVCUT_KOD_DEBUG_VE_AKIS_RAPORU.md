# 🔍 DOK2 — Mevcut Kod Debug, Ekran Görüntüsü Forensiği ve Akış Raporu

> **Üst Navigasyon (4'lü Doküman Seti):**
> [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | **[DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Mevcut Sistem Nasıl Çalışıyor? (Veri Akışı Özeti)

```mermaid
flowchart TD
    U["Oyuncu Girdisi ([N] Plan Modu / AutoHouseShell)"] --> P1["EmitAutoHouseShellItems (Sadece 4 Kose c00..c11)"]
    P1 --> P2["EmitWallRunItems + EmitFloorDeckItem + EmitGableRoofItems"]
    P2 -->|"225 adet BlueprintNodeItem tek listeye"| P3["_nodes (Hepsi Ayni Anda Cizilir!)"]
    P3 -->|"Her kare / parca sayisi degisince"| P4["SyncBuiltNodesFromWorld -> HasStaticPieceMatchingBlueprint"]
    P4 -->|"0.18m sabit kalas merkezi kontrolu"| P5["%89 Takilir Kalir (Plan Hic Silinmez!)"]
    F2["[F2] SpawnStagedTwoStoryHouse (Stage 7)"] --> R1["EmitSlopeSheathingRows (FloorToInt + b==0 silme)"]
```

Mevcut planlama ve kütük ev inşası iki ana dosyaya dağılmış durumdadır:
1. **[`Stage1TimberBlueprintPlannerController.cs`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs):**
   - `BlueprintDrawTool` (`L16–25`): `WallLine`, `RectRoom`, `FloorDeckArea`, `GableRoofArea`, `DoorOrWindowCut`, `StairwellHole`, `HipRoofArea`, `AutoHouseShell`.
   - `EmitAutoHouseShellItems` (`L1495–1765`): Yalnızca **4 köşeli dikdörtgen** (`c00..c11`) kabul eder; duvarları, iç ızgarayı, tek merdiven deliğini ve çatıyı tek seferde `_nodes` listesine düz olarak basar. Sonradan duvar çekme, çokgen köşe sayısı veya iç oda düzeni kavramı yoktur.
2. **[`Stage1RigidTimberBridge.cs`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs):**
   - `SpawnStagedTwoStoryHouse` (`L3753+`): `[F2]` 10 aşamalı kanonik evi kurar (`L4408+` Aşama 7 çatı kalasları).
   - `HasStaticPieceMatchingBlueprint` (`L10229–10309`): Plan düğümlerinin dünyada inşa edilip edilmediğini denetler.

---

## 2. 5 Ekran Görüntüsünden ve Koddan Kanıtlanan 6 Kök Neden

### `KN-1`: Evin Ortasından Çatıya Çıkan Garip `7,4m` Sütun
- **Belirti:** 3. ve 5. ekran görüntüsünde çatının/evin ortasından dikey uzanan dev sarı/mavi sütun hedefleri görünüyor ve HUD sürekli `"Parlayan noktaya 7,4m Ana Direk dik"` uyarısında kalıyor.
- **Kesin Kod Kök Nedeni:**
  - [`Stage1TimberBlueprintPlannerController.cs:1974–1998`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1974-L1998): `EmitGableRoofItems` içindeki `AddRidgePostIfMissing` fonksiyonu yalnızca ön (`frontRidgeMid`) ve arka (`backRidgeMid`) mahya noktalarına değil, **`L1997`** satırında doğrudan evin iç ortasına da yerden çatı mahyasına kadar (`ridgeTopY - (gY - 0.5m) ≈ 7.4m`) dikey bir direk ekliyor:
    ```csharp
    AddRidgePostIfMissing(frontRidgeMid);
    if (lenF > 4.0f) AddRidgePostIfMissing((frontRidgeMid + backRidgeMid) * 0.5f); // <-- Odanın ortasına 7.4m direk!
    AddRidgePostIfMissing(backRidgeMid);
    ```
  - Ayrıca [`L1631–1659`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1631-L1659) `lenF > 3.6m` ve `lenR > 3.2m` iken katlar boyunca iç kesişime tam boy ek dikmeler (`storyCount * StoryHeightM + DefaultPostEmbedM`) ekiyor; `[F2]` evinin veya tek hacimli salonun iç kiriş düzeniyle örtüşmüyor.

### `KN-2`: `[F2]` Çatı Tahtalarının Bozuk / Delikli Görünmesi (Mahya Boşluğu + Dev Baca Deliği)
- **Belirti:** Önceki ve 4. görselde `[F2]` evinin çatısı tek parça sağlam görünmek yerine mahya tepesinde yarık ve baca yanında devasa bir boşluk/delikle çıkıyor.
- **Kesin Kod Kök Nedenleri (`Stage1RigidTimberBridge.cs`):**
  1. **Mahya Tepesinde Açık V-Boşluk ([`L4435–4455`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4435-L4455)):**
     - `slopeRowCount = Mathf.FloorToInt(slopeSpan / plankPitch)` kullanıldığı için kalan kesir (`0 – 0.24 m`) kadar mahyanın tam üst sırası eksik kalıyor; iki yamaç tepede birbirine kavuşmuyor ve tepeyi örten bir **Mahya Kapak Kalası (`RidgeCapBoard`)** eklenmiyor.
  2. **Baca Yanındaki Devasa `1.775 m` Delik ([`L4457–4462`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4457-L4462)):**
     ```csharp
     if (hasChimneyOnThisSlope && b == 0 && rowSpineLocal.z >= 0.96f && rowSpineLocal.z <= 2.00f)
     {
         continue;
     }
     ```
     - Sol çatı açıklığı `b == 0` tek kalasla **`x0 = -3.38m` ile `x1 = -1.605m` (`1.775 m` genişlik)** arasını kapatıyor; baca sadece `~0.68 m` genişlikte olmasına rağmen `continue;` o sıradaki **tüm `1.775 m` kalası** atladığı için bacanın sağında `> 1 m` kocaman bir açık pencere/delik kalıyor! Doğrusu: kalas bacaya kadar (`x0 -> chimMinX - 0.04m`) ve bacanın sağından (`chimMaxX + 0.04m -> x1`) iki kısa parçaya bölünerek bacayı sıfır boşlukla sarmalıdır.
  3. **Planlayıcıda Mertek (`Rafter`) Olmaması ([`Stage1TimberBlueprintPlannerController.cs:2069–2105`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2069-L2105)):**
     - Planlayıcının `EmitGableRoofItems` metodu hiç `Rafter` (eğimli mertek) üretmeden doğrudan havaya `96` tane `RoofSlope` tahtası koyuyor. Oyuncu mertek çakmadan çatı kaplayamaz; mertek + kaplama sırası kopuk.

### `KN-3`: Ev Tam Yapılsa Bile Planın Asla Kaybolmaması (`184/227`, `201/247`)
- **Kesin Kod Kök Nedenleri:**
  1. **Sert `18 cm` Tekil Merkez Toleransı ([`Stage1RigidTimberBridge.cs:10266–10271`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10266-L10271)):**
     - `HasStaticPieceMatchingBlueprint`, `FloorDeck` (39 kalas) ve `RoofSlope` (96 kalas) yuvalarının her birini `PlankBlueprintSlotPosToleranceM = 0.18f` içinde birebir merkez eşleşmesiyle arıyor. Oyuncunun dizdiği veya `[F2]` evinin kalas adımı/yönü/uzunluğu `19 cm` farklılaştığı anda tüm döşeme ve çatı kalasları yeşil tel kafes olarak kalıyor (3. ve 5. görseldeki tavan/zemin kalas hayaletleri).
  2. **Kapı/Pencere Sarı Çerçeveleri & Şömine Rehberi Hiç Kontrol Edilmiyor ([`Stage1TimberBlueprintPlannerController.cs:2544–2561`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2544-L2561)):**
     - `SyncBuiltNodesFromWorld` yalnızca `_nodes` dizisini döngüye alıyor; kapı takıldığında `_openingMarkers` içindeki sarı kapı çerçevelerini, pencere takıldığında turkuaz çerçeveleri ve şömine kurulduğunda `_autoHouseHearthGuideGo` nesnesini hiç denetlemiyor ve gizlemiyor (2. ve 3. görsel).
  3. **Otomatik Kapanma / Tamamlanma Yok (`0` Otomatik Temizlik):**
     - Tüm `_nodes` parçaları `IsBuilt == true` olduğunda bile `ClearAllNodes()` çağrılmıyor; üstelik HUD (`DrawBlueprintStabilityHud`) açık kalmaya devam ediyor.

### `KN-4`: Plan Oluştururken `225` Üst Üste Yeşil Tel Kafes Karmaşası
- `Stage1TimberBlueprintPlannerController` sahnedeki tüm direk, duvar, kiriş, döşeme ve çatı tahtalarını aynı `LineRenderer`/hologram havuzuna basıyor; oyuncu hangi parçayı önce koyacağını ve yapının iç derinliğini göremiyor (1. görsel).

### `KN-5`: Yalnızca Dikdörtgen Destekleyen Sabit Şema (Çokgen, Köşe Çekme ve Oda Düzeni Yok)
- Tüm çizim ve düzenleme `c00..c11` dört noktalı dikdörtgen varsayımına kilitli (`EmitAutoHouseShellItems`); `6`-gen / uzatılmış `6`-gen / `8`-gen çokgen ayak izi, yerleştirilmiş plandan köşe/kenar tutup uzatma, kat sayısı artırınca çatının ve duvarların kendini uyarlaması ve seçilebilir iç oda bölmeleri mevcut sistemde **hiç yok**.

### `KN-6`: Plan-Üstü İnşa ("Üstüne Yapma") Kopukluğu
- Oyuncu elinde direk/kütük/kalas varken plan hayaletine baktığında aşamalı yuva rehberliği yok; özellikle eğimli mertek/çatı tahtası ve çokgen duvar köşeleri planla akıllı kilitlenemiyor.

---

## 3. Özet Teşhis Tablosu

| Sorun | Mevcut Durum (Dosya & Satır) | Hedef Çözüm (`DOK4`) |
| :--- | :--- | :--- |
| Garip `7,4m` Orta Direk | `Stage1TimberBlueprintPlannerController.cs:1997` + `1631` | Orta mahya direğini kaldır; makas/kalkan dikmesi + açıklığa bağlı akıllı kolon kuralı (`Faz P1/P2`). |
| `[F2]` Çatı Yarık & Baca Deliği | `Stage1RigidTimberBridge.cs:4436, 4459` | Mahya üst sırası + `RidgeCapBoard` ekle; baca etrafında kalası sol/sağ iki parçaya böl (`Faz P1`). |
| Planın Kaybolmaması | `Bridge.cs:10266`, `Planner.cs:2544` | Bölgesel OBB/alan kapsama eşleşmesi (`>=%85`), `_openingMarkers` & şömine silme, `%100` otomatik kapanma (`Faz P1`). |
| `225` Tel Kafes Yığını | `Planner.cs` tek düz liste | 4 Aşamalı katman filtresi + temiz silüet (`Faz P4`). |
| Dikdörtgen Kilidi & Düzenlenemez Plan | `EmitAutoHouseShellItems` `c00..c11` | `HousePlanGraph` (`4/6/8`-gen, uzatılmış, L) + canlı köşe/kenar çekme + `StraightSkeleton` çatı + iç odalar (`Faz P2/P3`). |
