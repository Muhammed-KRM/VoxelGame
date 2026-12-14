# DOK1 — Hedef ve Gereksinimler: Gerçekçi İzometrik Mimari Planlayıcı (`[N]`) ve Dinamik Doğrusal-Olmayan İnşa Bağımlılık Grafı (`Build Dependency DAG`)

**DOK1: Hedef ve Gereksinimler** | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **İlgili Üst Mimari Referanslar (Göreceli Bağlantılar):**
> - [Gerçekçi Çok Katlı Kütük Ev ve Fiziksel Marangozluk — DOK1](../gercekci-cok-katli-kutuk-ev-ve-marangozluk/DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [Birleşik Gerçekçi Fiziksel İnşaat, Mimari ve Yerleşim — DOK1](../gercekci-insaat-ve-mimari-sistemi/DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [Evrensel Fizik Kapısı, 3B SAT Çarpışma ve Sabitleme — DOK1](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md)

---

## 1. Vizyon ve "Gerçek Hayat" Anayasası (`Sıfır Belirsizlik` İlkesi)

### 1.1. Başat Tasarım Hakemi: *"Gerçek Hayatta Nasıl Yapılıyorsa Öyle"*

Bu paketteki her tasarım, geometri, kullanıcı arayüzü ve inşa sırası sorusunun **tek bir hakemi** vardır:

1. **Gerçek hayatta fiziksel olarak mümkünse -> Temiz ve eksiksiz destekle:** Geleneksel dikmeli-oluklu ahşap marangozlukta (*Pièce-sur-Pièce / Post-and-Beam*) düz kütükler, zıvanalı kirişler, mertekler ve düz biçilmiş `0.24 m × 0.045 m` marangoz tahtalarıyla inşa edilebilen her yapı (tek odalı kulübeden çok katlı `L`, `T`, `U`, `H` ve iç avlulu birleşik konaklara, destekli sundurmalara ve gerçek `45°` kırma köşe pahlarına kadar) planda pürüzsüz çizilir ve gerçek ahşap parçalara `%100` çözümlenir.
2. **Gerçek hayatta fiziksel olarak mümkün değilse -> Yasakla veya gerçekçi karşılığına dönüştür:** Düz kütük ve düz tahtalarla yapılması imkânsız olan rastgele yamuk açılı poligonlar, burulmuş (*warped / non-planar*) çatı yüzeyleri, havada asılı direkler, altı boşta uçan üst kat duvarları ve kendi kendini kesen duvarlar planlama anında engellenir.
3. **Mevcut oyun davranışı gerçek hayattan farklıysa -> Eski davranışı temizce değiştir:**
   - Eski planlayıcıdaki düz kütükle üretilemeyen `5-Gen / 6-Gen / Uz.6` konut şablonları ve rastgele dar/geniş açılı serbest poligon köşeleri kaldırılır.
   - İzometrik plandaki "yekpare kalın maket levha çatı" gösterimi kaldırılıp gerçek mertek + **`0.24 m` çatı tahtası** dizilimine geçirilir.
   - FPS inşasındaki yapay "katı 4-aşama kilidi" (*tüm evin direkleri bitmeden tek bir duvar kütüğü bile koyamama*) tamamen kaldırılıp gerçek şantiyedeki **yerel fiziksel destek bağımlılık grafına (`Build Dependency DAG`)** geçirilir.

### 1.2. Tek Sistem Kuralı (`[N]` Planı == FPS Elle İnşa == `[F2]` Şablon Evi == Köy/Kasaba Binaları)

Stratocraft'ta dört ayrı ev sistemi yoktur; **tek bir kanonik marangozluk mimarisi** vardır:

> [!IMPORTANT]
> **Kanonik Eşitlik Yasası:**
> `İzometrik [N] Planındaki Ev` **==** `Oyuncunun FPS'te Kürek/Balta/Kütük/Kalasla Elle Kurduğu Ev` **==** `[F2] Şablon Evi` **==** `Dünyadaki Köy ve Kasaba Binaları`

Her dört yolda da üretilen ve doğrulanan yapı parçaları **birebir aynı ölçü ve birleşim kurallarına** uyar:

| Yapı Elemanı | Kanonik Teknik Rol | Fiziksel Ölçü ve Marangozluk Kuralı |
| :--- | :--- | :--- |
| **Temel Çukuru** | `DigPit` | Zemin altında `0.65 m` standart planlı gömülme (`>= 0.50 m`, çok katlı tam boy dev ağaçlarda `~1.50 m`'ye kadar); taş/toprak sıkıştırmalı (`Flags \|= 2`) devrilmez ankraj. |
| **Ana Taşıyıcı Direk** | `Post` | `Ø 0.34 m` çap; köşe ve aks birleşimlerinde dikey kolon. Komşu duvar yönlerine baltayla `10 cm` derinlikli 3B dikey oluk (`Groove`), kiriş hizalarında yan zıvana (`Side Mortise`) açılır. |
| **Duvar Dolgu Kütüğü** | `WallLog` | `Ø 0.28 m` çap; iki komşu direğin karşılıklı olukları arasına aşağıdan yukarıya sıra sıra (`Course 0, 1, 2...`) *Swing-In* hareketiyle sıfır iç içe geçmeyle (`0 mm` clipping) oturur. |
| **Kat & Saçak Kirişi** | `FloorBeam` / `WallPlate` | `Ø 0.30 m` çap (`TieBeam` gergi kirişi `Ø 0.22 m`); maksimum desteksiz güvenli açıklık **`<= 3.60 m`** (modüler planlama adımı `3.20 m`), yan zıvana + ahşap kavela (`Peg`) bağlantılı. |
| **Mahya & Vadi Merteği** | `RidgeBeam` / `Rafter` / `ValleyRafter` | Mahya `Ø 0.26–0.30 m`, eğimli mertekler `Ø 0.22 m`; maksimum mertek aks aralığı **`<= 1.80 m`** (`DefaultRafterBaySpanM`), kuş ağzı kertik (`Birdsmouth`) ile saçak kirişine oturur. |
| **Döşeme & Çatı Tahtası** | `FloorPlank` / `RoofSheathingPlank` | **`0.24 m` genişlik × `0.045 m` kalınlık** (`2.20 m` standart boy veya omuzdaki uzun kalasın tam boyu + `offcut` iadesi); döşemede `+6 mm` (`0.246 m` adım), çatıda `+6..8 mm` (`0.246–0.248 m` adım) genleşme derzi, **`maxOverlap = 0.000 m`**, gerçek demir çivi başları (`Nail`). |
| **Mahya Kapak Tahtası** | `RidgeCapBoard` | İki ters çatı eğiminin tepede birleştiği mahya sırtını yağmur/kardan kapatan kanonik tepe tahtası (`0.000 m` çakışma). |
| **Kat Merdiveni** | `Staircase13Step` | `1.60 m × 3.20 m` standart merdiven kuyusu boşluğu içinde **`13-basamak`** yan limon kirişli (`Stringer`) yürünebilir ahşap kat merdiveni (`>= 2.10 m` baş kurtarma yüksekliği). |

### 1.3. Fiziksel Mümkünlük Süzgeci (Neler Serbest, Neler Yasak?)

Oyuncunun çizdiği her plan, gerçek marangozluk fiziği süzgecinden anlık olarak geçer:

| Geometri / Senaryo | Gerçek Hayatta Düz Kütük & Düz Tahtayla Mümkün mü? | Planlayıcı (`[N]`) Kararı ve Kesin Davranışı |
| :--- | :---: | :--- |
| **Modüler Dikdörtgen Oda (`1.60 m` / `3.20 m` ızgara)** | **EVET** | Tam desteklenir (`min 3.20 m × 3.20 m` ana oda; bitişik hol/sundurma için `min 1.60 m × 3.20 m`). |
| **Birleşik Çok Odalı `L`, `T`, `U`, `H`, `+` ve İç Avlulu (`O`) Evler** | **EVET** | Tam desteklenir. Bitişen odalar tek birleşik yapıya kaynaşır; tüm çatı yüzeyleri `%100` düzlemseldir, kesişimler gerçek **Mahya + Vadi Merteği (`Valley Rafter`)** ve kırpılmış `0.24 m` tahtalarla çözülür. |
| **Planın Arazide İstediğin Yöne (`0°..360°`) Bakması** | **EVET** | Evin tümü arazide vadiye, yola veya manzaraya paralel serbest bir ana eksen açısıyla (`PrimaryYaw`, `R` / `Shift+R`) yerleştirilebilir; ancak evin **kendi yerel ekseninde** duvarlar tam gönyelidir (`90°`). |
| **Destekli Sundurma / Veranda ve `<= 1.60 m` Üst Kat Cumbası (`Jetty`)** | **EVET** | Altında direk olan sundurmalar sınırsız; konsol kirişle taşan üst kat cumbası en fazla `1.60 m` (1 yarım-modül) çıkma olarak desteklenir. |
| **Simetrik Gerçek `45°` Kırma Köşe Pahı (`Chamfered Bay`)** | **EVET** | Yalnızca tam `45°` (`135°` iç açı, `1.60 m × √2 ≈ 2.26 m` standart köşe kenarı) opsiyonel marangozluk pahı olarak desteklenir; kırma mertek (`Hip Rafter`) üzerinde düz `0.24 m` tahtalar yan açılı kesimle düzlemsel oturur. |
| **Rastgele Yamuk Açılar (`17°`, `38°`, `63°` vb.) ve `5-Gen / 6-Gen / Uz.6` Yamuk Evler** | **HAYIR** | **YASAK / KALDIRILDI.** Düz mertekler üzerinde hiperbolik burulma (*twisted roof surface*) ve yamuk zıvana yarattığı için çizim aracı modüler `90°` (ve opsiyonel `45°` pah) gönyeye kilitlenir. |
| **Havada Asılı Direk veya Altı Boşta Uçan Üst Kat Odası** | **HAYIR** | **YASAK.** Zemine ulaşmayan direk otomatik olarak sağlam arazi kotuna (`SampleGroundY - EmbedDepth`) uzatılır; alt katta duvar/kolon desteği olmayan (`> 1.60 m` konsolu aşan) üst kat alanı kırmızı uyarı verir ve altına otomatik dış taşıyıcı direk eklenmedikçe onaylanmaz. |
| **`> 3.60 m` Desteksiz Uzun Kiriş / Duvar Açıklığı** | **HAYIR** (Sarkar/Kırılır) | Planlayıcı `> 3.60 m` olan her duvar ve kiriş hattını gerçek hayattaki gibi `<= 3.20 m` modüler açıklıklara bölerek otomatik taşıyıcı ara dikme (`Intermediate Post`) yerleştirir; `> 4.20 m` geniş salonlarda iç taşıyıcı dikme veya makas gergi kirişi (`TieBeam`) ekler. |

---

## 2. İzometrik Planlama UX'i (`[N]` Modu — *V Rising* & *The Riftbreaker* Akıcılığı, Önce Plan Sonra İnşa)

Oyuncu inşaata başlamadan önce **`[N]`** tuşuna basarak şantiyeye kuşbakışı (izometrik/perspektif yörünge kamerasıyla) yükselir, istediği çok odalı ve çok katlı evi saniyeler içinde sıfır takılmayla tasarlar, isterse **`[F5]`** ile içine inip göz hizasından gezer ve onayladığında gerçek dünyada parça parça inşa eder.

### 2.1. Tek Tıkla Geçiş, Giriş İzolasyonu ve Kamera Kontrolleri

| Tuş / Girdi | Eylem | Kesin Davranış ve Sınır Kuralları (Sıfır Belirsizlik) |
| :--- | :--- | :--- |
| **`N`** | Plan Modu Aç / Kapat (Planı Onayla) | **Tek basış = Tek geçiş** (`StratocraftDualInput` kare-bazlı yükselen kenar kilidi). `Update` ve `OnGUI` aynı karede tuşu **asla** iki kez tüketip modu açtığı karede geri kapatmaz. Açıldığında FPS silah/alet kullanımı, saldırı, zıplama, hotbar, nişangâh, saat ve yaratıcı HUD `%100` gizlenir ve kilitlenir. Tekrar `N`'ye (veya üst bardaki **`İnşaya Başla [N]`** butonuna) basıldığında geçerli plan şantiyeye kilitlenir ve FPS moduna dönülür. |
| **`F5`** | İzometrik Kuşbakışı `<->` FPS Yerinde Bakış | **Tek basışla anında çalışır.** Plan Modundan çıkmadan kamerayı oyuncunun göz hizasına indirir; oyuncu planlanan odaların içinde yürüyüp tavan yüksekliğini, merdiven baş mesafesini ve pencere manzarasını canlı hologram içinde test eder. Tekrar `F5` basıldığında kamera kaldığı kuşbakışı konum ve açısına geri döner. |
| **`W A S D`** *(+ `Shift`)* | Yatay Kamera Kaydırma (`Pan`) | Kameranın yatay bakış yönüne göre şantiye üzerinde pürüzsüz kayar (`Shift` basılıyken `2×` hız). Şantiye merkezinden `64 m` yarıçap dışına savrulmaz. |
| **`Sağ Tık Basılı + Sürükle`** | Kamera Yörünge Dönüşü (`Orbit`) | Fare hareketi `>= 6 px` olduğunda odak noktası etrafında `360°` yatay (`Yaw`) ve `25°..80°` dikey (`Pitch`) döner. *(Hareket `< 6 px` ve süre `< 0.20 sn` olan kısa sağ tıklama kamera döndürmez; aktif çizimi iptal eder veya üzerine gelinen öğeyi siler — sürükleme ile tıklama birbirine asla karışmaz!)* |
| **`Fare Tekerleği`** | Yakınlaştır / Uzaklaştır (`Zoom`) | Odak noktasına `6.0 m` (detay/çatı tahtası inceleme) ile `48.0 m` (büyük konak genel görünümü) arasında sönümlü yakınlaşır; FPS hotbar slotunu **değiştirmez**. |
| **`PageUp` / `PageDown`** | Aktif Kat Seçimi + *V Rising* Otomatik Kesit | Aktif çalışma katını `1. Kat` `<->` `2. Kat` `<->` `3. Kat` `<->` `4. Kat` `<->` `Çatı` arasında değiştirir. **Otomatik Kesit Kuralı:** Oyuncu en üst katın altındaki bir kata indiğinde (`ActiveStory < StoryCount - 1`), üstteki katların döşemesi, duvarları ve çatısı otomatik olarak kesit görünümüne (`%5` silüet / gizli) geçer; böylece alt katın iç bölmeleri ve merdiveni engelsiz çizilir. Üst bardaki `Kesit: Oto / Tam Bina` butonuyla istenirse tüm katlar aynı anda tam görünür yapılabilir. |
| **`Ctrl + Z`** *(ve `Ctrl + Y`)* | Geri Al / İleri Al | Oda ekleme, oda birleştirme, duvar çekme, açıklık değiştirme, kenar sürükleme ve silme işlemlerini en az `32` adım geriye/ileriye `0-GC` olarak geri alır. |
| **`ESC`** | Kademeli İptal | **1. Öncelik:** Aktif bir oda/duvar sürüklemesi varsa yalnızca o anki sürüklemeyi iptal eder. **2. Öncelik:** Seçili bir duvar/kenar varsa seçimi kaldırır. **3. Öncelik:** Boştayken basılırsa onaylı planı silmeden Plan Modunu kapatıp FPS'e döner (aynı karede oyun Pause menüsünü **açmaz**). |
| **`R`** *(+ `Shift + R`)* | Plan Yerleşim Yönü / Merdiven Yönü | İlk odayı koyarken tüm evin araziye göre ana bakış açısını (`15°`, `Shift+R` ile `5°`) döndürür; `[3] Açıklık` aracında merdiven önizlemesindeyken merdiven çıkış yönünü `90°` döndürür. |

### 2.2. İzometrik Planlama Araçları (`[1]..[4]`)

Üst araç çubuğu sade, okunaklı ve Türkçe 4 ana araçtan oluşur (klavyeden `1`, `2`, `3`, `4` tuşlarıyla veya fareyle tek tıkla seçilir):

```mermaid
flowchart LR
    T1["[1] Oda Sürükle\n(Varsayılan: Modüler Oda & L/T/U Birleşim)"] --> G["Tek Birleşik HousePlanGraph\n(1.6m / 3.2m Gönyeli Izgara)"]
    T2["[2] Duvar Hattı\n(İç Bölme, Sundurma & Dış Uzantı)"] --> G
    T3["[3] Açıklık\n(Kapı / 1-2 Pencere / Geçit / 13-Basamak Merdiven)"] --> G
    T4["[4] Hazır Başlangıç\n(4-Gen / L-Konak Damgala -> Özelleştir)"] --> G
    G --> E["Gerçekçi Marangozluk Çözücü\n(Direk + Duvar + Kiriş + Vadi/Mahya Mertek + 0.24m Çatı Tahtası)"]
    E --> A["Canlı 0-GC Statik Analiz\n(>3.6m Oto Ara Dikme | 0 Çökme | 0 Error Pause)"]
```

#### 1. `[1] Oda Sürükle` (Varsayılan Açılış Aracı)
- **Boş Zeminde Sürükleme:** Oyuncu boş zeminde `Sol Tık Basılı -> Sürükle -> Bırak` yaptığında `1.60 m` modüler ızgaraya mıknatıslanan (`min 3.20 m × 3.20 m`) dikdörtgen bir oda oluşur. Canlı önizlemede zeminde net metre ölçüleri (`ör. 6.4m × 4.8m`), köşe ve `<= 3.20 m` aralıklı ara direkler, duvar kütükleri, kirişler, `<= 1.80 m` aralıklı mertekler ve **gerçek `0.24 m` genişlikli çatı tahtaları** anında görünür.
- **Bitişik Oda Sürükleme (Tek Birleşik `L`, `T`, `U`, `H`, Avlulu Ev):** Mevcut bir odanın herhangi bir dış duvarına bitişik yeni bir dikdörtgen oda sürüklendiğinde:
  1. İki oda ayrı kopuk kutular olarak kalmaz; **tek birleşik ev planına (`2B Grid Union`)** dönüşür.
  2. İki odanın paylaştığı eski dış duvar kesiti otomatik olarak **kapılı iç bölme duvarına (`InteriorWall`)** dönüşür (çift duvar veya üst üste binmiş direk üretilmez).
  3. Çatı geometrisi anında **gerçek L / T / U Vadi-Mahya (`Valley Rafter + Ridge Beam`) birleşimiyle** yeniden çözülür; iki çatı eğiminin kesiştiği vadi hattında `0.24 m` çatı tahtaları sıfır iç içe geçmeyle (`0.000 m` overlap) temizce kırpılır.

#### 2. `[2] Duvar Hattı` (Dış Uzantı ve İç Oda Bölme)
- Izgara düğümleri boyunca `Tıkla -> Sürükle -> Tıkla` zinciriyle çalışır (`90°` gönye kilitli; dış köşede `Shift` ile opsiyonel gerçek `45°` kırma köşe pahı).
- **İç Bölme:** Bir odanın içinden duvardan duvara çekildiğinde odayı iki ayrı odaya böler ve birleşim düğümlerine taşıyıcı dikme atar.
- **Dış Kapalı Oda:** Dışarıya çekilen duvar zinciri eve geri kapanıp kapalı bir alan oluşturduğu anda otomatik olarak oda tavanı/döşemesi ve birleşik çatı üretilir; çok katlı yapıda üst kata henüz merdiven yoksa üst barda Türkçe merdiven hatırlatması gösterilir.
- **Açık Sundurma / Rüzgâr Duvarı:** Kapanmamış dış duvar hattı çatı üretmeden geçerli bir direkli-oluklu dış duvar/çit olarak kalır (asla poligon hatası vermez).

#### 3. `[3] Açıklık` (Kapı, Pencere, İç Geçit & `13-Basamak` Merdiven)
- **Dış Duvar Bölmesine (`Bay`) Sol Tık Döngüsü:**
  `Dolu Duvar` $\rightarrow$ `Kapı (alt 3 sıra kütük açılır, üst lento kalır)` $\rightarrow$ `1 Pencere (orta 2 sıra açılır, alt denizlik + üst lento kalır)` $\rightarrow$ `2 Pencere (yalnızca bölme boyu >= 3.20 m ise)` $\rightarrow$ `Dolu Duvar`.
- **İç Bölme Duvarına Sol Tık Döngüsü:**
  `Kapılı Bölme` $\rightarrow$ `Geniş Açık Geçit (kemer/lento altı tam açık)` $\rightarrow$ `Dolu Bölme` $\rightarrow$ `Kapılı Bölme`.
- **Çok Katlıda İç Zemine Sol Tık (`13-Basamak` Merdiven):**
  `Kat >= 2` iken fare iç oda zemini üzerine geldiğinde `1.60 m × 3.20 m` merdiven kuyusu önizlemesi görünür (`R` ile `90°` yön döner). Tıklandığında üst kat döşeme kalaslarında otomatik kuyu boşluğu açılır, kuyu çevresine taşıyıcı kuyu kirişleri (`Trimmer/Header Beam`) ve `13-basamak` merdiven yerleştirilir.

#### 4. Boyutlandırma (`Kenar Sürükleme` & `Ctrl` Orantılı Ölçekleme) ve Sorunsuz Silme
- **Kenar / Duvar Sürükleme:** Herhangi bir oda duvarının 3B tutamacını (`Handle`) sürükleyerek odayı `1.60 m` (veya `3.20 m`) ızgara adımıyla büyüt/küçült. Çatı, mertekler, `0.24 m` tahtalar ve ara dikmeler anlık güncellenir.
- **`LeftCtrl + Sürükle` Orantılı Büyütme/Küçültme:** Tüm evi en/boy oranını koruyarak modüler adımlarla ölçekler. Min (`3.20 m`) veya maks (`32.0 m`) sınıra ulaştığında sessizce kelepçelenir; **asla hata kutusu açmaz veya oyunu dondurmaz**.
- **Silme (`Delete` / `Alt + Sol Tık` / Kısa `Sağ Tık` / Üst Bar `Silgi`):**
  - İç bölme silinirse iki oda birleşir (açıklık `> 4.20 m` ise gerekli iç taşıyıcı dikme korunur).
  - Sonradan eklenmiş bir oda silinirse, kalan evle arasındaki eski ortak duvar otomatik olarak tekrar **kapalı dış duvara** dönüşür ve çatı temizce kapanır.

#### 5. `[4] Hazır Başlangıç` (Hazır Ev Damgası)
- İsteyen oyuncu sıfırdan çizmek yerine tek tıkla `%100` statik onaylı bir başlangıç planı (`Avcı Kulübesi 1-Kat`, `Aile Evi 2-Kat`, `L-Konak 2-Kat`, `T-Atölye Evi 2-Kat`) damgalar ve ardından `[1] Oda Sürükle` / `[2] Duvar Hattı` / `[3] Açıklık` araçlarıyla üzerine yeni odalar ekleyerek dilediği gibi özelleştirir.

### 2.3. Tüm Kullanıcı Senaryoları ve Uç Durumlar Karar Matrisi (Sıfır Cevapsız Senaryo)

| # | Kullanıcı Eylemi / Uç Senaryo | Planlayıcının Kesin ve Deterministik Davranışı |
| :-: | :--- | :--- |
| **S-01** | Boş zeminde yanlışlıkla çok kısa (`< 0.80 m`) tıklayıp bırakma | Hayalet veya sıfır boyutlu parça üretilmez; tıklama temizce yoksayılır. `0.80 m..3.20 m` arası sürükleme otomatik `3.20 m × 3.20 m` en küçük geçerli odaya mıknatıslanır. |
| **S-02** | Mevcut odayla kısmen üst üste binen yeni bir oda sürükleme | `2B Izgara Birleşimi (Cell Union)` uygulanır: çakışan iç bölgede çift duvar veya iç içe direk oluşmaz, dışarı taşan bölge mevcut odayı L/T biçiminde genişletir ve ortak kesit iç bölmeye dönüşür. |
| **S-03** | 4 kanatla ortada üstü açık bir **İç Avlu (O-Plan)** kapatma | Dış çevre ve iç avlu çevresi iki ayrı kapalı duvar halkası olarak çözülür; çatı dört kanat boyunca dört vadi + dört mahya halkası olarak avlu içine ve dış saçaklara yağmur akıtacak şekilde düzlemsel kapanır, avlunun üstü açık kalır. |
| **S-04** | Eğimli yamaçta (`ΔY > 0.5 m`) geniş ev çizme | Evin zemin döşeme kotu (`BaseGroundY`) en yüksek sağlam köşeye hizalanır; alçakta kalan yamaç tarafındaki tüm çevre ve ara ana direklerin boyu sağlam toprağa `>= 0.65 m` gömülecek şekilde otomatik aşağı uzatılır (hiçbir direk havada asılı kalmaz). |
| **S-05** | `2. Kat`ta alt kat duvarlarının dışına taşan oda sürükleme | Alt kat dış duvarından `<= 1.60 m` taşan kısım gerçekçi **Konsol Cumba (`Supported Jetty`)** olarak kabul edilir; `> 1.60 m` boşluğa taşan kısım kırmızı taralı gösterilir ve ya `1.60 m` sınırına kırpılır ya da altına zemin kat dış taşıyıcı direkleri (`Porch Columns`) otomatik eklenir. |
| **S-06** | `2. Kat` dış duvarına `[3] Açıklık` ile tıklayıp kapı açmaya çalışma | Altında yürünebilir bir balkon/sundurma döşemesi yoksa boşluğa açılan kapı fiziksel tehlike olduğu için döngü `Kapı` adımını atlar (`Dolu -> 1 Pencere -> 2 Pencere -> Dolu`); balkon varsa balkon kapısına izin verir. |
| **S-07** | Kapılı/pencereli bir dış duvarın önüne dışarıdan yeni bir oda ekleme | Eski dış duvar iç bölmeye dönüşürken üzerindeki mevcut `Kapı` iç oda kapısı olarak korunur; üzerindeki dış `Pencere`ler ise otomatik kaldırılıp normal iç bölme duvarına dönüştürülür. |
| **S-08** | Merdiven bulunan bir odayı daraltma veya odayı silme | Oda daraltılırken merdiven kuyusu (`1.60 m × 3.20 m`) yeni sınıra sığıyorsa korur, sığmıyorsa en yakın geçerli iç yuvaya kaydırır; sığacak hiçbir yuva kalmazsa merdiveni kaldırıp üst barda *"Üst kat merdiveni sığmadı — yeni yuva seçin"* uyarısı verir (`0` çökme). |
| **S-09** | Yarısı FPS'te fiziksel olarak inşa edilmiş bir evin `[N]` planını sonradan açıp düzenleme | Fiziksel inşa edilmiş parçalar (`IsBuilt == true`) planda kilitli yeşil/altın mühürle korunur; oyuncu henüz inşa edilmemiş duvarları değiştirebilir veya mevcut eve yeni oda/üst kat ekleyebilir, ancak inşa edilmiş fiziksel parçaları plan silgisiyle yok edemez (FPS'te balta ile sökülür). |
| **S-10** | Su kütlesi, dik uçurum veya dev kaya/engel üzerine oda sürükleme | Geçersiz zemin hücreleri kırmızı işaretlenir, Türkçe durum şeridi net nedeni yazar (*"Güneybatı köşe derin su üzerinde — planı karaya çekin"*) ve onay butonu geçerli zemine çekilene kadar pasifleşir (**asla** Unity `Exception` veya `Error Pause` üretmez). |

---

## 3. Dinamik Doğrusal-Olmayan İnşa Bağımlılık Grafı (`Build Dependency DAG` — *Sons of the Forest* Fiziksel Kurulum)

Plan onaylanıp (`[N]`) FPS moduna geçildiğinde oyuncu yapay bir bilgisayar sırasına zorlanmaz; **gerçek bir marangoz şantiyesinde hangi parça fiziksel olarak desteğini almışsa o parça o anda kurulabilir!**

### 3.1. Katı 4-Aşama Kilidinin Kaldırılması ve Yerel Fiziksel Ön-Koşul Yasası

> [!WARNING]
> **Eski Yapay Kilit Kaldırılmıştır:**
> Oyuncuyu *"önce tüm binanın 12 direğini dik, tek bir direk eksikse hiçbir duvara kütük koyamazsın; tüm duvarlar bitmeden tek bir kiriş veya mertek çakamazsın"* diye kilitleyen doğrusal `Stage 1 -> Stage 2 -> Stage 3 -> Stage 4` bariyeri **tamamen kaldırılmıştır**.

Yeni sistemde her plan öğesi bir **Yönlü Çevrimsiz Graf (`Build Dependency DAG`)** düğümüdür ve yalnızca `3` durumdan birinde bulunur:
- **`Locked` (Kilitli Gelecek Parça):** Altındaki fiziksel taşıyıcı ön-koşul parçaları henüz kurulmamış.
- **`Ready` (Şu An Kurulabilir Parça):** Fiziksel olarak oturduğu/bağlandığı yerel ön-koşul düğümlerinin **tamamı** tamamlanmış (`Completed`); oyuncu isterse hemen şimdi kurabilir.
- **`Completed` (İnşa Edilmiş):** Gerçek `RigidTimber` fiziksel parçası dünyaya yerleşmiş (hologram gizlenir).

```mermaid
flowchart TD
    P1["DigPit #1 (Temel Çukuru)\n[T0'da Hemen READY]"] --> C1["Post #1 (Ana Direk)\n[Çukur #1 kazılınca READY]"]
    P2["DigPit #2 (Temel Çukuru)\n[T0'da Hemen READY]"] --> C2["Post #2 (Ana Direk)\n[Çukur #2 kazılınca READY]"]
    P3["DigPit #3..#8 (Diğer Çukurlar)\n[Kazılmasa bile READY kalır, #1-#2'yi ENGELLEMEZ!]"]

    C1 --> W0["WallLog (Bölme 1-2, 1. Sıra)\n[Post #1 + Post #2 dikilince ANINDA READY!]"]
    C2 --> W0
    W0 --> W1["WallLog (Bölme 1-2, 2. Sıra)\n[1. Sıra konunca READY]"]
    W1 --> WK["WallLog (Bölme 1-2, k+1. Sıra)\n[k. Sıra konunca READY]"]

    C1 --> B12["Beam 1-2 (Üst Yan/Yastık Kirişi)\n[Post #1 ve Post #2 kiriş kotundaysa ANINDA READY!]"]
    C2 --> B12
    C34["Karşı Kiriş (Beam 3-4)\n[Tamamlandığında]"] --> FP["0.24m Döşeme Tahtaları (Bölge 12-34)\n[İki kirişi hazır olan her kare BAĞIMSIZ READY!]"]
    B12 --> FP

    B12 --> R1["Mertek #1 (Rafter #1)\n[Alt yastık kirişi + Üst mahya desteği hazırsa READY]"]
    B12 --> R2["Mertek #2 (Rafter #2)\n[Alt yastık kirişi + Üst mahya desteği hazırsa READY]"]
    MG["Mahya Kirişi / Mahya Desteği"] --> R1
    MG --> R2
    R1 --> RP["0.24m Çatı Tahtası Yuvaları (Mertek #1-#2 Arası)\n[Komşu 2 mertek dikildiği an BAĞIMSIZ READY!]"]
    R2 --> RP
    RP --> RC["RidgeCapBoard (Mahya Kapak Tahtası)\n[İki yamacın tepe sırası bitince READY]"]
```

### 3.2. Parça Türüne Göre Kesin `Ready` Ön-Koşul Kuralları ve Doğrusal-Olmayan Senaryolar

Her bir yapı elemanının ne zaman `Ready` olup parlayacağı **sıfır belirsizlikle** aşağıdaki yerel fiziksel kurallara bağlıdır:

| Hedef Yapı Düğümü | `Ready` Olması İçin Gereken **Yegâne** Yerel Ön-Koşullar | Diğer Bölgeler Eksikken Ne Olur? (Doğrusal-Olmayan Özgürlük) |
| :--- | :--- | :--- |
| **`DigPit[i]`** *(Temel Çukuru)* | **`T0` (Başlangıç): Ön-koşul yok!** | Plan onaylandığı saniye şantiyedeki **tüm** temel çukurları aynı anda altın/turuncu zemin halkasıyla `Ready` parlar. |
| **`Post[i]`** *(Zemin Ana Direği)* | Yalnızca kendi altındaki **`DigPit[i]`** çukurunun kazılmış olması. | Oyuncu 8 çukurdan **sadece 2'sini** kazıp 6'sını bıraktıysa: kazılmayan 6 çukur parlamaya devam eder; kazılan o **2 çukurun direk (`Post`) hologramları anında yanar**! |
| **`WallLog[bay, k=0]`** *(1. Sıra Taban Duvar Kütüğü)* | O duvar bölmesinin (`bay`) yalnızca kendi sol ve sağ direğinin (**`Post[A]` ve `Post[B]`**) dikilmiş ve sıkıştırılmış olması. *(Balta eldeyken oluk rehberi aktifleşir).* | Evin geri kalan 6 direği dikilmemiş, hatta çukurları bile kazılmamış olsa dahi, dikilen o 2 direğin arasındaki **1. sıra duvar kütüğü yuvası anında parlar**! |
| **`WallLog[bay, k>0]`** *(`k+1.` Sıra Duvar Kütüğü)* | Aynı duvar bölmesindeki bir alt sıra kütüğün (**`WallLog[bay, k-1]`**) yerleşmiş olması *(kapı üstü lentoda ise iki yan kapı direğinin dikili olması)*. | Oyuncu isterse tek bir duvar cephesini 1. sıradan çatıya kadar tam örüp bitirirken yan cephe hiç başlamamış olabilir; her bölme kendi `k -> k+1` sırasıyla bağımsız yükselir. |
| **`Beam[A, B]`** *(Kat / Saçak / Gergi Kirişi)* | İki uçtaki taşıyıcı direğin (**`Post[A]` ve `Post[B]`**) dikilmiş ve boylarının kiriş oturma kotuna (`BeamSeatY`) ulaşmış olması. | O iki direğin arasındaki duvar kütükleri **henüz hiç dizilmemiş olsa bile** (gerçek *Post-and-Beam* iskelet marangozluğunda olduğu gibi!) iki direk arasına üst yan kiriş (`Beam`) yuvası **hemen parlar** ve takılabilir! |
| **`UpperPost[i, s]`** *(Üst Kat Ek Direği — varsa)* | Alt kat direğinin (`Post[i, s-1]`) veya oturduğu taşıyıcı kat kirişi düğümünün tamamlanmış olması. *(Tam boy `12–15 m` tek parça kesintisiz ağaç dikildiyse üst kat direk düğümleri otomatik `Completed` sayılır!)* | Tam boy ağaç diken oyuncu 2. ve 3. katta tekrar direk dikmekle uğraşmaz; üst kat duvar ve kiriş ön-koşulları o kolon için doğrudan sağlanmış olur. |
| **`FloorPlank[zone, j]`** *(`0.24 m` Döşeme Tahtası)* | O döşeme şeridinin oturduğu karşılıklı **iki taşıyıcı kat kirişinin (`Beam L` ve `Beam R`)** tamamlanmış olması. | Evin yalnızca tek bir odasının iki kirişi konduğunda, diğer odaların kirişleri yokken **o odanın `0.24 m` döşeme tahtası yuvaları anında parlar** ve döşenebilir. |
| **`Staircase13Step`** *(`13-Basamak` Merdiven)* | Alt basış zemininin (zemin veya alt kat döşemesi) ve üst çıkış kuyu kirişinin (`Header Beam`) tamamlanmış olması. | Oyuncu evin dış duvarlarını kapatmadan önce merdiveni hemen kurup üst kat kiriş ve çatı montajına kendi yaptığı merdivenden yürüyerek çıkabilir! |
| **`RidgeBeam[m]`** *(Mahya Kirişi)* | İki ucundaki mahya taşıyıcı dikmelerinin (`GablePost` / `KingPost` / kalkan desteği) tamamlanmış olması. | Çok kanatlı L/T evde hazır olan kanadın mahyası diğer kanadı beklemeden bağımsız kurulabilir. |
| **`Rafter[r]`** *(Eğimli Mertek / Vadi Merteği)* | Alt ucundaki saçak yastık kirişinin (`WallPlate / Eave Beam`) ve üst ucundaki mahya/vadi kirişinin (`RidgeBeam` / `ValleyRafter`) tamamlanmış olması. | Hazır olan kiriş açıklığındaki her bir mertek tek tek bağımsız olarak `Ready` parlar. |
| **`RoofSheathingPlank[bay, row]`** *(`0.24 m` Çatı Tahtası)* | Tahtanın çivilendiği **komşu iki merteğin (`Rafter[r]` ve `Rafter[r+1]`)** tamamlanmış olması. | Çatıda sadece **2 komşu mertek** dikildiği anda, çatının diğer 14 merteği henüz konmamış olsa bile **o iki merteğin arasındaki `0.24 m` çatı tahtası yuvaları anında bağımsız olarak parlar**! |
| **`RidgeCapBoard[seg]`** *(Mahya Kapak Tahtası)* | O mahya diliminin sol ve sağ yamacındaki en üst sıra `0.24 m` çatı tahtalarının tamamlanmış olması. | Tamamlanan çatı diliminin sırtı hemen kapatılabilir. |
| **Fiziksel Söküm / Yıkım Geri Geçişi** | Tamamlanmış bir parça (`Completed`) baltayla sökülür veya yıkılırsa kendisi `Ready` olur; ona bağımlı henüz kurulmamış üst `Ready` yuvalar anında `Locked` (`alpha ~0.08`) durumuna geri çekilir. | Havada desteksiz parlayan hiçbir `Ready` yuva kalmaz; zaten kurulmuş fiziksel parçalar ise gerçek `TimberStaticEquilibriumSolver` / `XpbdRigidTimberSolver` statik ve yıkım fiziğine tabidir. |

### 3.3. Görsel Katman Hiyerarşisi ve Eldeki Alete Göre Akıllı Vurgu (`Tool-Aware Smart Highlight`)

Şantiyede yüzlerce parçanın gözü yormaması, ancak oyuncunun hem **evin bütün silüetini** hem **şu an kurulabilir tüm yuvaları** hem de **elindeki aletle hemen yapabileceği işi** tek bakışta görmesi için `0-GC` GPU-instanced hologram 4 görsel katmanla çizilir:

| Düğüm Görsel Katmanı | Dolgu Opaklığı (`Fill Alpha`) | Kontur Opaklığı (`Line Alpha`) | Renk & Görsel Davranış |
| :--- | :---: | :---: | :--- |
| **1. `Completed` (İnşa Edildi)** | `0.00` *(Gizli)* | `0.00` *(Gizli)* | Hologram tamamen kapanır; yalnızca gerçek 3B oyuklu ahşap mesh ve demir çivi başları görünür. |
| **2. `Locked` (Gelecek Parçalar)** | **`~0.08`** | **`~0.18`** | Çok soluk, dingin buz-mavisi/gri hayalet tel-hacim. Evin toplam şeklini ve çatısını kaybetmezsin, görüşü asla kapatmaz ve gözü yormaz. |
| **3. `Ready` (Kurulabilir Tüm Parçalar)** | **`~0.30`** | **`~0.90`** | Canlı camgöbeği/yeşil parlak dolgu + keskin dış kontur (`DigPit` zemin halkalarında altın/turuncu çember). Şu an şantiyede yapılabilecek tüm işleri gösterir. |
| **4. `Ready + ToolMatch` (Eldeki Aletle Eşleşen Hazır Parçalar)** | **`0.38 .. 0.52`** *(Yumuşak Nabız)* | **`1.00`** *(Parlak Altın)* | Eldeki alet/malzemeyle **hemen şu saniye** uygulanabilecek hazır yuvalar sıcak altın/kehribar nabızla öne çıkar; nişangâhın baktığı en yakın yuvada net Türkçe ölçü ve aksiyon etiketi görünür. |

#### Eldeki Alete Göre Akıllı Vurgu Eşleşmesi:
1. **Kürek (`Shovel`) Eldeyken:** Kazılmayı bekleyen tüm `Ready` **`DigPit` (Temel Çukuru)** halkaları ve dikilmiş ama henüz toprağı sıkıştırılmamış direk dipleri altın nabızla parlar.
2. **Kütük (`TimberLog` — Omuzda, El Arabasında veya Parbuckle/GinPole Vinç Askısında) Eldeyken:** Tüm `Ready` **`Post` (Direk)**, olukları açılmış **`WallLog` (Duvar Kütüğü)**, zıvanaları açılmış **`Beam` / `RidgeBeam` (Kiriş)** ve **`Rafter` (Mertek)** yuvaları altın nabızla parlar ve kesilecek net metreyi (`🪵 3.20m kullanılacak | 8.80m artacak`) gösterir.
3. **Balta / Keser (`Axe` / `ToolAdze`) Eldeyken:** Dikilmiş direkler üzerinde, şu an `Ready` bekleyen bir duvar kütüğü veya kirişin bağlanabilmesi için açılması gereken **3B Dikey Oluk (`Groove`)** ve **Yan Zıvana (`Side Mortise`)** yüzeyleri tam vuruş hizasında altın kesim rehberiyle parlar!
4. **Kalas (`TimberPlank` — Elde / Omuz Yığınında) Eldeyken:** İki kirişi hazır **`0.24 m` Döşeme Tahtası (`FloorPlank`)**, iki merteği hazır **`0.24 m` Çatı Tahtası (`RoofSheathingPlank`)**, **`RidgeCapBoard`** ve **`13-Basamak Merdiven`** yuvaları altın nabızla parlar.

### 3.4. Mevcut Yardımcı İnşa Mekaniklerinin (`Build-Assist`) %100 Korunması

Doğrusal-olmayan `Build Dependency DAG`, mevcut oyundaki tüm dokunsal inşa yardımcılarını **sıfır gerilemeyle** bütün `Ready` düğüm kümesi üzerinde çalıştırır:

- **Otomatik Doğru Çukur Noktasını Kazma:** Oyuncu kürekle herhangi bir `Ready` `DigPit` halkasının yakınında (`<= 1.20 m`) kazı yaptığında çukur merkezi planlanan direk eksenine milimetrik mıknatıslanır (`TryFindNearestUnbuiltPost` artık tek bir sıradaki direğe değil, en yakın herhangi bir `Ready` `DigPit` düğümüne kilitlenir).
- **Direği Yuvaya Otomatik Hizalayıp Gömme:** Kazılmış çukura kütük tutulduğunda `Ready` `Post` yuvasına dikey eksende otomatik hizalanır ve planlanan gömülme derinliğine (`PlannedEmbedDepthM`) tam oturur.
- **Balta 3B Oluk / Zıvana Açma ve Sıfır-Fire Kesim:** Baltayla direğe vurulduğunda aktif `Ready` duvar/kiriş komşuluğunun tam yönünde ve yüksekliğinde gerçek 3B oyuk açılır; kütük araya sürüldüğünde (*Swing-In*) tam açıklık boyunda kesilir ve artan sağlam kütük (`offcut`) yanına yere düşer.
- **Kalas Hizalama ve Gerçek Demir Çivileme:** Kalasla herhangi bir `Ready` döşeme veya çatı tahtası yuvasına tıklandığında `0.24 m × 0.045 m` tahta mertek/kiriş üst düzlemine `0.00°` düz oturur, `0.246 m` derz adımıyla sıfır çakışmalı (`0.000 m` overlap) yerleşir ve çivi başları (`Nail`) görünür şekilde çakılır.

---

## 4. Kabul Kriterleri (`AK-01 .. AK-20`), Performans ve Donmuş Dosya Kısıtları

### 4.1. Nicel ve Doğrulanabilir Kabul Kriterleri (`AK-01 .. AK-20`)

| Kod | Gereksinim Başlığı | Kabul ve Doğrulama Ölçütü (`PASS` Şartı) |
| :-: | :--- | :--- |
| **`AK-01`** | **Tek Sistem Kanonik Ölçü Eşitliği** | `[N]` Planı, FPS elle inşa, `[F2]` şablon evi ve Köy/Kasaba binaları birebir aynı `0.24 m × 0.045 m` tahta ölçüsünü (`0.246 m` sıra adımı, `maxOverlap = 0.000 m`), `Ø 0.34 m` direk, `Ø 0.28 m` duvar kütüğü, `Ø 0.30 m` kiriş ve `Ø 0.22 m` (`<= 1.80 m` aralıklı) mertek kurallarını kullanır. |
| **`AK-02`** | **Fiziksel Mümkünlük Süzgeci** | Yamuk açılı poligonlar, `5-Gen / 6-Gen / Uz.6` çarpık çatılar ve havada asılı direkler üretilemez; planlayıcı yalnızca `1.60 m / 3.20 m` modüler gönyeli (`90°` + opsiyonel simetrik `45°` pah) tek ve birleşik (`L`, `T`, `U`, `H`, `O`) yapıları üretir. |
| **`AK-03`** | **`[N]` Tek Tıkla Geçiş & Tam İzolasyon** | `N` tuşuna tek basışta Plan Modu açılır, tek basışta kapanır (`0` çift tetiklenme / aynı karede geri kapanma); açıkken savaş, hotbar, crosshair, saat ve FPS inşa önizlemesi `%100` izole edilir. |
| **`AK-04`** | **`[F5]` Tek Basışla Yerinde FPS Bakış** | Plan Modundayken `F5` tek basışta oyuncuyu plan hologramının içine göz hizasına indirir, tekrar `F5` tek basışta aynı izometrik kamera açısına geri çıkarır. |
| **`AK-05`** | **İzometrik Kamera & *V Rising* Kat Kesiti** | `WASD` pan, `Sağ Tık Sürükle` orbit (kısa tıklamadan `>= 6 px` eşiğiyle ayrışmış), `Tekerlek` zoom ve `PageUp/PageDown` ile aktif kat seçildiğinde üst katları otomatik gizleyen kesit görünümü sorunsuz çalışır. |
| **`AK-06`** | **`[1] Oda Sürükle` & Gerçek `0.24 m` Çatı Tahtası** | Boş zeminde sürükleme ile `1.60 m` ızgaralı dikdörtgen oda, otomatik köşe/ara direkler, duvarlar, kirişler, mertekler ve yekpare levha yerine gerçek `0.24 m` çatı tahtası dizilimi tek çekişte üretilir. |
| **`AK-07`** | **Bitişik Oda Birleşimi (`L/T/U/O`) & Vadi-Mahya Çatı** | Mevcut odaya bitişik yeni oda sürüklendiğinde tek birleşik plana kaynaşır; ortak duvar otomatik kapılı iç bölme olur (çift duvar oluşmaz) ve çatı vadi merteği (`Valley Rafter`) + mahya birleşimiyle `0.000 m` çakışmalı çözülür. |
| **`AK-08`** | **`[2] Duvar Hattı` İç Bölme & Kapalı Oda Algısı** | Izgara boyunca dış uzantı ve iç oda bölme duvarı çekilir; duvar zinciri kapalı bir oda oluşturduğunda tavan/döşeme ve çatı otomatik tamamlanır, çok katlıda merdiven ihtiyacı kontrol edilir. |
| **`AK-09`** | **`[3] Açıklık` Döngüsü & `13-Basamak` Merdiven** | Duvar bölmesine tıklama `Kapı <-> 1 Pencere <-> 2 Pencere <-> Dolu` döngüsünü (2. kat balkonsuz dış duvarda kapısız) çalıştırır; çok katlı iç odaya `13-basamak` merdiven yerleştirildiğinde üst kat döşeme boşluğu otomatik açılır. |
| **`AK-10`** | **Kenar Boyutlandırma, `Ctrl` Ölçekleme & Silme** | Duvar kenarı sürükleme ve `LeftCtrl` orantılı ölçekleme `1.60 m / 3.20 m` adımlarla sıfır hatayla çalışır; `Delete` / `Sağ Tık` / `Silgi` ile iç bölme veya ek oda silindiğinde ortak duvar tekrar dış duvara kapanır (`0` hata kutusu, `0` donma). |
| **`AK-11`** | **`[4] Hazır Başlangıç` Damgası & Özelleştirme** | Tek tıkla `4-Gen` veya `L-Ev` başlangıç planı damgalanır ve üzerine `[1] Oda Sürükle` ile yeni oda eklenip büyütülebilir. |
| **`AK-12`** | **`Ctrl+Z` Geri Alma & `ESC` Kademeli İptal** | `Ctrl+Z` tüm planlama işlemlerini en az `32` adım atomik geri alır; `ESC` aktif çizim varken yalnızca çizimi iptal eder, boştayken Pause menüsünü açmadan temizce FPS'e döner. |
| **`AK-13`** | **Planlama Anında Gerçekçi Fizik Kontrolü** | `> 3.60 m` açıklıklara otomatik taşıyıcı ara dikme eklenir; tüm geçerli planlarda `CollapseCount = 0` sağlanır; geçersiz zeminde net Türkçe açıklama gösterilir ve **hiçbir senaryoda** Unity `Error Pause` / `Exception` oluşmaz. |
| **`AK-14`** | **`Build Dependency DAG` — `T0` & Kısmi Kazı Özgürlüğü** | Plan onaylandığında tüm `DigPit` halkaları aynı anda `Ready` parlar. Oyuncu 8 çukurdan yalnızca 2'sini kazdığında, diğer 6 çukur parlamaya devam ederken kazılan o 2 çukurun `Post` (direk) hologramları anında `Ready` olup yanar. |
| **`AK-15`** | **Kısmi İskelette Anında `1. Sıra Duvar` & `Yan Kiriş`** | Diğer 6 direk henüz dikilmemişken yalnızca 2 komşu direk dikildiği anda, bu 2 direğin arasındaki **1. sıra `WallLog`** yuvası ve (direk boyu kiriş kotundaysa) üst **`Beam`** yuvası anında `Ready` olup parlamaya başlar. |
| **`AK-16`** | **Bağımsız `k -> k+1` Duvar, Döşeme ve `0.24 m` Çatı Tahtası** | Bir duvar bölmesinin `k.` sırası konunca `k+1.` sırası; iki kirişi tamamlanan bölgenin döşeme tahtaları; komşu iki merteği dikilen bölgenin **`0.24 m` çatı tahtası yuvaları** binanın geri kalanını beklemeden bağımsız `Ready` olur. |
| **`AK-17`** | **3 Katmanlı Hologram & Alete Göre Akıllı Nabız** | `Locked` gelecek parçalar `alpha ~0.08`, tüm `Ready` parçalar `alpha ~0.30 / 0.90` ile çizilir; elde Kürek (`DigPit`), Kütük (`Post/WallLog/Beam/Rafter`), Balta (`Groove/SideMortise` bekleyen direk) veya Kalas (`FloorPlank/RoofSheathingPlank/Stair`) varken eşleşen `Ready` yuvalar altın nabızla vurgulanır. |
| **`AK-18`** | **Mevcut Fiziksel İnşa Yardımcılarının Korunması** | Kürekle otomatik çukur merkezleme, direği yuvaya otomatik hizalayıp gömme, baltayla 3B oluk/zıvana açma + sıfır-fire `offcut` kesim ve kalas çivileme mekaniklerinin tamamı DAG'ın tüm `Ready` düğümleriyle birebir çalışır. |
| **`AK-19`** | **`0-GC` Çizim, VRAM ve Bellek Bütçeleri** | Kararlı durumda planlama, `TimberBlueprintStructuralAnalyzer`, DAG güncellemesi ve `Graphics.DrawMeshInstanced` hologram çizimi **`0 B/kare` GC Alloc** üretir (`nodeGoCount = 0`, `leakedMeshes = 0`); toplam kaplama VRAM **`< 16.0 MB`**, RAM **`< 2.500 MB`**, kare hızı **`>= 60 FPS`** korunur. |
| **`AK-20`** | **Derleme, Kontrat Testleri & Donmuş Sıvı Koruması** | Unity 6 (`6000.6.7f1`) ve `.NET 10` test paketi **`0 Error / 0 Warning`** ile derlenir ve geçer; hiçbir dosyada sabit sürücü/kullanıcı yolu bulunmaz; `Assets/_Stratocraft/Voxel/Fluids/` altındaki `4` dondurulmuş akışkan dosyasında **`0 diff`** korunur. |

### 4.2. Değişmez Performans, Taşınabilirlik ve Donmuş Dosya Kısıtları

1. **`0 B/kare` Kararlı-Durum GC Tahsisi:** `Build Dependency DAG` komşuluk listeleri, `Ready` bit-maskeleri ve GPU instance matris tamponları önceden tahsisli düz diziler (`Array` / `Span` / yeniden kullanılan `List` kapasitesi) üzerinde çalışır; her karede `LINQ`, `foreach` kutulaması, `new GameObject` veya `string` birleştirmesi yasaktır.
2. **Kaplama VRAM ve RAM Bütçesi:** Yeni hiçbir disk dokusu (`.png`/`.tga`) eklenmez; tüm plan hologramları, alet vurgu halkaları ve 3B ahşap/çivi geometrileri mevcut prosedürel tepe rengi + `SharedVoxelMaterial` / `0-GC` instanced materyal bütçesi içinde kalır (**`< 16.0 MB` VRAM**, **`< 2.500 MB` RAM**).
3. **Dondurulmuş 4 Akışkan Dosyası (`0 Diff` Kuralı):** `Assets/_Stratocraft/Voxel/Fluids/` dizinindeki 4 dondurulmuş sıvı dosyası (`FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs`) kesinlikle değiştirilmez (`git diff` = `0`).
4. **İki Bilgisayarlı Taşınabilirlik (`0` Mutlak Yol):** Hiçbir doküman, kod veya test dosyasında sürücü harfli veya kullanıcı adına bağlı sabit mutlak yol kullanılmaz; tüm bağlantılar depo içi göreceli yollarla tanımlanır.
