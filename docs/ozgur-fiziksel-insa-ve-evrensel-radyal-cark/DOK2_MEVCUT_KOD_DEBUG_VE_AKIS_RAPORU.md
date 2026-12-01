# DOK2 — Mevcut Kod Debug, Akış Raporu ve Tam "Tıkla-Tıkla Geç" Envanteri

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1:** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Hedef, Felsefe, İş Paketleri ve Kabul Kriterleri
> - **DOK2 (Aktif):** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Kod Debug Akışı ve Tüm `14` "Tıkla-Tıkla Geç" Envanteri
> - **DOK3:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Radyal Menü HCI Literatürü, 6 Referans Oyun & Ahşap Karkas Mühendisliği
> - **DOK4:** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz R1..R6 Adım Adım Teknik Plan ve Test Matrisi

---

## 1. Mevcut Sütun Tepesi, Kiriş & Çatı Akışı Kök Neden Analizi

### 1.1. Sütunun En Tepesine Baltayla Bakınca Neden Kafa Karışıyor?
- **`TryInspectPostForAutoAxeMode` (`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:4104-4166`):**
  - Balta elindeyken sütuna bakıldığında `bondCount >= 2` ve vuruş noktası en üst bağın `0.14m` üstündeyse (`L4145`) sistem doğrudan `shouldUseSafeTrim = true` (**Budama / Direk Kesme**) öneriyor. Yani oyuncu tam tepeye kiriş koymak isterken balta "fazla direk ucunu keseyim" moduna geçiyor.
  - Eğer sütun yeni dikildiyse (`GrooveSectorMask == 0`, `L4160`), `surfY` yüksekliği `>= 2.15m` olsa bile `shouldUseMortise` devreye girmiyor — oyuncu tepede kiriş yuvası yerine dikey duvar oluğu görüyor.
- **Tepe Kiriş Beşiği Eksikliği (`EmitCarvedLogPrism`, `Stage1RigidTimberBridge.cs:3488-3625`):**
  - `PieceCarpentryProfile` yalnızca `GrooveSectorMask` (yan dikey oluk), `SideMortise` (yan kiriş cebi), `EndSaddleNotchMask` (yatay kütük eyer kertiği) ve `TenonEndMask` (uç zıvana dili) alanlarına sahiptir; sütunun tepesini U şeklinde oyan bir **`TopSaddle`** (Tepe Beşiği) profili ve geometrisi yoktur.
- **Zorunlu Zıvana Engeli (`EvaluateSmartHorizontalPlacement`, `Stage1RigidTimberBridge.cs:927-1285`):**
  - Kütük yerleştirmede iki direk arasına konacak kiriş de uçlarında `TenonEndMask` bekliyor; oysa sütun tepesindeki beşik zaten kütüğü üstten kucakladığı için ayrı zıvana dili gereksiz sürtünme yaratıyor.

### 1.2. Yapay "Döşeme / Çatı" Modları ve Eğimli Kütük Eksikliği
- **Kalas/Saz Mod Kilidi (`Stage1TimberPlacementPreviewController.cs:1465-1549` & `Stage1RigidTimberBridge.cs:1712-1844`):**
  - Kalas veya Saz Demeti elindeyken `_plankCarpentryMode` (`0: Döşeme`, `1: Merdiven`, `2: Çatı`) üzerinden ayrı mod seçilmektedir (`TryEvaluateAndPlacePlankCarpentry`).
  - `mode == 2` yalnızca paralel alçak kiriş + yüksek mahya arasına önceden tanımlı `30°`–benzeri çatı merteği üretir; oyuncu kendi belirlediği eğimli merteklerin üstüne veya iki direk arasına korkuluk/duvar olarak kalas yerleştiremez.
- **Kütük Yalnızca Yatay veya Dikeydir:**
  - `EvaluateSmartHorizontalPlacement` iki nokta arasında yalnızca yatay duvar/kiriş çözer; alçak destekten yüksek desteğe giden **eğimli mertek / çapraz payanda** yerleştirmesi yoktur.

### 1.3. Mevcut `[V]` Çarkının Neden ARK Gibi Hissettirmediği
- **`Stage1TimberPlacementPreviewController.cs:195-290` & `429-479`:**
  1. `UpdateRadialWheelInput` yalnızca `5` bağlamı (`BlueprintDraw`, `AxeCarpentry`, `PlankCarpentry`, `RealLogOrientation`, `SawhorseRecipes`) tanır.
  2. `< 0.16 sn` kısa basımlarda `ApplyShortTapKeyV` (`L260`) hâlâ eski **tıkla-tıkla geç** döngüsünü çalıştırır.
  3. `DrawRadialWheelOnGui` (`L429-479`) gerçek dairesel pasta dilimi (`pie wedge`) yerine çember üzerine yerleştirilmiş dikdörtgen `GUI.Box` kartları çizer ve oyunun diğer `9` döngüsel sistemine hiç bağlı değildir.

### 1.4. Toprak Dolgusunun Çukuru Düz Kapatamama Kök Nedeni (`İP-6`)
- **`Stage1InteractivePlayController.cs:373, 4076-4083, 8417-8468`:**
  - Şu an elde toprak/kil/kum varken yalnızca tek bir `bool _soilVoxelBackfillMode` bayrağı vardır (`Zemin Dolgu` ↔ `Serbest Topak`).
  - `TryPlaceCrystalImmuneSoilVoxelFromHand()` (`L8425-8456`) ışının değdiği noktaya `normal * 0.38f` offsetiyle ham tam voksel koyar; çukurun kenar kotunu (`3×3` çevre zemini) örnekleyip seviyeyi kitleyen bir **Tesviye / Düz Kapatma (Flush)** veya **Eğim** kuralı yoktur. Bu yüzden oyuncu bir çukuru kapatmak istediğinde yer ya tümsek yapar ya da çukur kalır ve mecburen `[C]` Astroneer düzleme açmak zorunda kalır.

### 1.5. `[C]` Kristal "Opak Büyük Çalı" Kök Nedeni & Kilitli `15..20` Şekilleri (`İP-7`)
- **`Stage1MatterCrystalAndMiningController.cs:3329-3385`:**
  1. `L3335`: `mr.sharedMaterial = sharedMat;` — Önizleme nesnesine yarı-saydam hologram materyali yerine dünyanın **%100 opak arazi materyali** (`SharedVoxelMaterial`) atanıyor!
  2. `L3351`: `StructuralPreviewColor.GreenSafe => MaterialIdCatalog.Grass;` — Güvenli renkte materyal kodu yeşil **çimen (`Grass`)** seçiliyor!
  3. `L3360`: `byte shape = showBuild ? (effectiveBuildShape == 0 ? (byte)7 : effectiveBuildShape) ...` — Doğal fırça seçiliyken şekil olarak sivri dikenli **`FacetedCrystalSpire (7)`** kullanılıyor!
  4. `L3379`: `localScale = new Vector3(rXZ * 1.90f, 0.34f, rXZ * 1.90f);` — Fırça yarıçapına bağlı olarak `4–6 metre` eninde dev, opak yeşil çimen-diken kütlesi kameranın önünü tamamen kapatıyor ve oyuncunun kırdığı/koyduğu yeri görmesini engelliyor.
- **Kilitli Mimari Şekiller (`Stage1MatterCrystalAndMiningController.cs:41` vs `ArchitecturalShapeCatalog.cs:35-40`):**
  - `ArchitecturalShapeCatalog.cs` içinde `15..20` (`ArrowSlitWall = 15`, `ButtressSupport = 16`, `CorniceMolding = 17`, `GothicArchHalf = 18`, `GratingFrame = 19`, `TrophyPlinth = 20`) sabitleri tanımlı olduğu halde `ShapeWheelCycle` (`L41`) dizisi yalnızca `{ 0, 1..14, 63 }` şekillerini içeriyor; bu 6 ek mimari şekil kullanıcıya hiç sunulmuyor.

### 1.6. Fare Tekerleğinin `Slot 0`'dan `Slot 1`'i Atlayıp `Slot 2`'ye Geçme Kök Nedeni (`İP-8`)
- **`Stage1HolsterAndBackpackController.cs:327-333`:**
  - Oyuncuda Boş El aktifken `InventoryUi.SelectedHotbarIndex == -1` değerindedir (`L353`).
  - `L331`: `int cur = InventoryUi.SelectedHotbarIndex < 0 ? 0 : InventoryUi.SelectedHotbarIndex;` — Boş El (`-1`) iken `cur` değerini **`0` (`Slot 1`'in indeksi!)** olarak kabul ediyor.
  - `L332`: `int next = (cur + dir + 9) % 9;` — Fare tekerleği aşağı/ileri çevrildiğinde (`dir = +1`), `(0 + 1) % 9 = 1` oluyor ve `SelectHotbarSlot(1)` çağrılıyor. `SelectedHotbarIndex == 1` UI'da **`Slot 2`** olduğu için oyuncu `0`'dan direkt `2`'ye atlıyor (`Slot 1` tamamen atlanıyor!) ve `9` modülo yüzünden tekerlekle Boş El (`0`)'a geri dönemiyor.

---

## 2. Kod Tabanındaki TÜM "Tıkla-Tıkla Geç" Sistemleri Envanteri (`14` Sistem)

Aşağıdaki tabloda **konuştuklarımıza ek olarak tüm C# karakter/inşa/savaş/UI dosyaları taranarak bulunan 9 ekstra sistem** dahil toplam **14 sistem** tam dosya ve satır referanslarıyla listelenmiştir:

| # | Sistem / Özellik | Durum | Mevcut Dosya & Satır | Mevcut Tuş & Davranış | Seçenek Sayısı | Hedef Çark Dönüşümü |
| :---: | :--- | :--- | :--- | :--- | :---: | :--- |
| **1** | **Balta Marangozluk Kipleri** | Bilinen | `Stage1TimberPlacementPreviewController.cs:123-130, 336-344`; `Stage1RigidTimberBridge.cs:3727-3731` | `[V]` kısa basım (4 kip döngüsü) + `[V]` tut kutu çarkı (`5` öğe) | `5` *(Tepe Beşiği eklenecek -> `6`)* | `[V Basılı Tut]` ARK Pasta Çarkı (`Otomatik`, `Tepe Beşiği`, `Dikey Oluk`, `Yan Kiriş`, `Kesim`, `Budama`) |
| **2** | **Kalas / Saz Yerleştirme Kipleri** | Bilinen | `Stage1TimberPlacementPreviewController.cs:143-148, 346-352, 1465-1549`; `Stage1RigidTimberBridge.cs:1712-1844` | `[V]` ile `Döşeme -> Merdiven -> Çatı` sırayla döner | `3` | Yapay "Döşeme/Çatı" kalkar; Çark: `Otomatik Yüzey (Destekten Anlar) / Tekil Serbest Tahta / Merdiven` |
| **3** | **Kütük Yönelim & Taşıma** | Bilinen | `Stage1TimberPlacementPreviewController.cs:149-153, 404-406`; `Stage1WorldLooseBuildController.cs:430-433, 617-620` | `[V]` (`Dikey / Yatay`), serbestte `[R]` (`CycleLogPlacementOrientation`) | `2–3` | `[V Basılı Tut]` Pasta Çarkı: `Otomatik Bağlam (Direk/Kiriş/Mertek)`, `Dikey Direk`, `Yatay/Eğimli Kiriş`, `Duvar Kütüğü` |
| **4** | **`[N]` 3B Ev Planı Araçları & Kat** | Bilinen | `Stage1TimberBlueprintPlannerController.cs:68, 84, 151, 349-355`; `Stage1TimberPlacementPreviewController.cs:115-122` | `[V]` araç (`6`), `[H]` kat (`3`), `[J]` ara direk (`2`) | `6 + 3 + 2` | `[V Basılı Tut]` Ana Çark (`6` Araç) + Alt Dilim (`1./2./3. Kat`, `Ara Direk Aç/Kapat`, `Geri Al`) |
| **5** | **Bıçkı Sehpası Tarif Döngüsü** | Bilinen | `Stage1TimberInteriorController.cs:48, 72-85, 360-366`; `Stage1TimberPlacementPreviewController.cs:154` | Bıçkı başında `[V]` tek tek tarif döner | `10` | `[V Basılı Tut]` Pasta Çarkı (`Yapı Kalas/Merdiven` vs `Kapı/Pencere/Mobilya Kitleri` 2 kategori veya sayfa) |
| **6** | **6 Mimari Atölye İstasyonu Tarifleri** *(Harç Teknesi, Tuğla Fırını, Taşçı, Cam Ocağı, Çelik Hadde, Bıçkı)* | **EKSTRA BULUNDU** | `BuildingSiteLogisticsController.cs:43, 1061, 1801-1816`; `Stage1InteractivePlayController.cs:4087` | İstasyon başında `[V]` / `[Shift+V]` (`CycleStationProfile`) | İstasyon başına `3–8` | İstasyona bakıp `[V Basılı Tut]` → o istasyona özel ARK Tarif Pasta Çarkı |
| **7** | **9-Ekol & Modüler İnşa (Parça + Malzeme + Kesit)** | **EKSTRA BULUNDU** | `Stage1MindBuildingController.cs:487, 676-700`; `Stage1WorldLooseBuildController.cs:246-265, 424-428, 1906-1938` | `[V]`/`[Shift+V]` parça/kalınlık, `[G]` malzeme (`6`), `[R]` kesit (`3`) | `~10 parça × 6 malzeme × 3 kesit` | 3 ayrı tuşa basma biter: Tek `[V Basılı Tut]` çarkta Parça + Alt Çarkta Malzeme (`6`) & Kesit (`3`) |
| **8** | **Madde Kristali (`[C]`): `22` Şekil + Doğal/Mimari/Düzleme + Yarıçap + Malzeme + Opak Önizleme** | **EKSTRA BULUNDU** | `Stage1MatterCrystalAndMiningController.cs:41, 181, 213, 251, 528-585, 3335-3385`; `ArchitecturalShapeCatalog.cs:35-40` | `[V]` doğal↔mimari↔düzleme, `[Shift+V]` 16 şekil döngüsü (`15..20` kapalı!), dev opak çalı önizleme | `22 şekil (0, 1..20, 63) + 5 yarıçap + 18 malzeme` | `[V Basılı Tut]` Ana Çark + 4 Kategorili Alt Çark (`15..20` şekilleri açılır) + görüşü kapatmayan ince **şeffaf halka/hologram** |
| **9** | **Toprak / Kil / Kum Zemin Dolgu (Düz Kapatma ↔ Yığma ↔ Eğim ↔ Topak)** | **EKSTRA BULUNDU** | `Stage1InteractivePlayController.cs:373, 4071-4083, 8417-8468` | Toprak eldeyken `[V]` sadece `Dolgu <-> Topak` değiştirir; düz kapatma/tesviye yok | `2 -> 4` | `[V Basılı Tut]` 4-Dilimli Toprak Çarkı (`🧱 Düz Kapat/Flush`, `⛰️ Doğal Yığma`, `📐 Eğimli Doldur`, `🪨 Serbest Topak`) |
| **10** | **Kılıç Dövüş Duruşları (`[G]`), Yarı-Kılıç (`[X]`) & Tür (`[F8]`)** | **EKSTRA BULUNDU** | `Stage1DirectionalCombatBridge.cs:766, 843-883, 925-937`; `Stage1InteractivePlayController.cs:4811-4862` | `[G]` ile 4 Dojo duruşu sırayla döner; `[X]` yarı-kılıç; `[F8]` 4 kılıç türü | `4 + 1 + 4` | Kılıç elde `[G Basılı Tut]` / `[V Basılı Tut]` Pasta Çarkı: `4` Dojo Duruşu (kilit durumu görünür) + `Yarı-Kılıç` |
| **11** | **Taş Yontma (`[R]`) Kalıp Seçimi** | **EKSTRA BULUNDU** | `Stage1StoneKnappingController.cs:233, 351-367` | Yerdeki taşta `[R]` sonrası `[1..4]` tuşu aranır | `4` | Taşta `[R]` basınca anında 4-Dilimli Kalıp Pasta Çarkı (`Kazma / Balta / Bıçak / Kürek-Mızrak`) |
| **12** | **`[F4]` Hava Durumu (`[Shift+F11]`) & Termal Test (`[F11]`)** | **EKSTRA (F4/Debug)** | `Stage1InteractivePlayController.cs:4869-4879` | `[Shift+F11]` ile 6 hava kipi tek tek dönülür | `6 + N` | Geliştirici Çarkı (`[F4]` içi opsiyonel) altında anında hava seçimi (`[F11]` hızlı kısayolu korunur) |
| **13** | **`[F4]` Biyom/Mağara (`[F12]`), Arena (`[F10]`) & Uzuv (`[F9]`)** | **EKSTRA (F4/Debug)** | `Stage1InteractivePlayController.cs:4863-4886` | `[F12]` bas-bas-geç ile katman/biyom gezer | `3–6` | Geliştirici Çarkı alt dilimi (`Sığ Mağara`, `Orta`, `Magma`, `Köy`, `Şehir`) + hızlı kısayol korunumu |
| **14** | **Dinamik Zaman Ölçeği (`[` / `]` / `Backspace`)** | **EKSTRA (F4/Debug)** | `Stage1InteractivePlayController.cs:4795-4805` | `[` ve `]` tuşlarına basarak adım adım hız değiştirme | `6 kademe` (`1x..600x`) | Geliştirici Çarkında tek hareketle `1x / 10x / 60x / 240x / 600x` seçimi |

---

## 3. Mevcut Dağınık Tuş & Döngü Akışı Şeması

```mermaid
flowchart TD
    INP["Oyuncu Tusa Basar: V / Shift+V / G / R / F11 / F12"] --> SPLIT{"Baglam Kontrolu (7 Ayri Sinifa Dagilmis)"}

    SPLIT -->|"Kristal Acik [C]"| CRY["Stage1MatterCrystalAndMiningController<br/>V: Dogal/Mimari | Shift+V: 16 Sekil Sirayla"]
    SPLIT -->|"9-Ekol Insa Acik [Alpha6]"| MIND["Stage1MindBuildingController + LooseBuild<br/>V/Shift+V: Parca | G: 6 Malzeme | R: 3 Kalinlik"]
    SPLIT -->|"Elinde Toprak/Kil"| SOIL["Stage1InteractivePlayController<br/>V: Zemin Dolgu <-> Serbest Topak"]
    SPLIT -->|"Atolye Istasyonu Onu"| LOG["BuildingSiteLogisticsController<br/>V/Shift+V: 3-8 Istasyon Tarifi Sirayla"]
    SPLIT -->|"Elinde Balta/Kalas/Kutuk/Plan"| PREV["Stage1TimberPlacementPreviewController<br/>V Kisa: Eski Dongu | V Tut: Kutu Cark"]
    SPLIT -->|"Elinde Kilic"| CMB["Stage1DirectionalCombatBridge<br/>G: 4 Dojo Stili Sirayla | X: Yari-Kilic"]
    SPLIT -->|"Yerdeki Tas [R]"| KNAP["Stage1StoneKnappingController<br/>1..4 Rakam Tuslari ile Kalip Secimi"]

    CRY --> PROB["SORUN: Tikla-Tikla Gec Spam + Tutarsiz Tuslar + Gorsel Olmayan Secim"]
    MIND --> PROB
    SOIL --> PROB
    LOG --> PROB
    PREV --> PROB
    CMB --> PROB
    KNAP --> PROB
```

### Mevcut Kod Debug Özeti (Kök Sorunlar)
1. **7 Ayrı Çevrim Merkezi:** Yukarıdaki şemada görüldüğü üzere `V`, `Shift+V`, `G`, `R` döngüleri birbirinden habersiz 7 ayrı controller içine dağılmış durumda.
2. **Yapay Mod Ayrımı:** `Stage1TimberPlacementPreviewController` ve `Stage1RigidTimberBridge`, gerçek dünya geometrisine (destek kotu farkına) bakmak yerine kullanıcıya manuel mod seçtiriyor; aynı durum direk tepesinde U-beşik yerine budamaya atlamada da geçerli.
3. **Öğrenme Maliyeti:** Oyuncu eline her yeni alet veya malzeme aldığında "bunun tuşu `[V]` miydi, `[G]` miydi, `[Shift+V]` miydi, `[1..4]` müydü?" diye düşünmek zorunda kalıyor.
