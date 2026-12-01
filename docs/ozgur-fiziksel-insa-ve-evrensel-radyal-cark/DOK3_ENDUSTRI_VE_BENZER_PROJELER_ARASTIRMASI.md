# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1:** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Hedef, Felsefe, İş Paketleri ve Kabul Kriterleri
> - **DOK2:** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Kod Debug Akışı ve Tüm `14` "Tıkla-Tıkla Geç" Envanteri
> - **DOK3 (Aktif):** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Radyal Menü HCI Literatürü, 6 Referans Oyun & Ahşap Karkas Mühendisliği
> - **DOK4:** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz R1..R6 Adım Adım Teknik Plan ve Test Matrisi

---

## 1. Radyal Menü (Pie Menu / Marking Menu) HCI & UX Literatürü

### 1.1. Fitts Yasası, Hick–Hyman Yasası ve Doğrusal Döngüye Göre Matematiksel Üstünlük
- **Callahan, Hopkins, Weiser & Shneiderman (1988 — *An Empirical Comparison of Pie vs. Linear Menus*):** Dairesel pasta menüleri merkeze eşit uzaklıkta ($\approx 110\text{–}170\text{ px}$) geniş açısal hedefler ($45^\circ\text{–}90^\circ$) sunduğu için fare hedefleme süresi **Fitts Yasası** uyarınca doğrusallardan (`~%15–20` daha hızlı ve `%40` daha az hata) üstündür.
- **Kurtenbach & Buxton (1993 — *Marking Menus*):** "Tıkla-tıkla geç" sistemlerinde oyuncu `N` seçenek arasında ortalama `N / 2` kez tuşa basıp her seferinde HUD metnini okuyup durdurmak zorundadır ($O(N)$ arama maliyeti + aşırı bilişsel yük). Buna karşılık pasta dilimli radyal menüde seçim yönü (**kuzey, doğu, güneybatı...**) kas hafızasına (`spatial chunking`) yerleşir ve **`4–8` dilim** için seçim süresi sabit **$O(1) \approx 220\text{–}350\text{ ms}$** olur.
- **Altın Kurallar (Endüstri Standardı):**
  1. **Tek Halkada İdeal Dilim Sayısı:** En yüksek doğruluk **`4` ile `8` dilim** arasındadır (`16` dilimi tek halkaya basmak açıyı $22.5^\circ$'ye düşürür ve hata oranını katlar).
  2. **Çoklu Öğelerde İç İçe Alt Çark (Nested Sub-Radial):** `10–16` seçenekli durumlarda (`16` Madde Kristali Şekli, `10` Bıçkı Tarifi, `9-Ekol`) `4` ana kategoriye bölünüp seçilen kategori üzerinde alt dilim açmak (`Rust` & `ARK` modeli) açısal hassasiyeti $45^\circ\text{–}90^\circ$ bandında tutar.
  3. **Merkez Ölü Bölge (`Deadzone` `r < 32–36 px`):** Oyuncu yanlışlıkla `[V]` bastığında fareyi kıpırdatmadan bırakırsa işlem yapılmadan/iptal edilerek kapanmalıdır.
  4. **Bırak-Seç (Hold-Release) + Görsel Dilim Büyümesi:** Hover edilen dilimin dış yarıçapının `+8..12 px` büyümesi ve merkez dairede tek satır net isim/maliyet görünmesi seçimi kesinleştirir.

---

## 2. Benzer Oyunların Karşılaştırmalı Analizi (`6` Referans Oyun)

| Oyun | Çözülen Problem | Kullanılan UX / Mekanik | Stratocraft İçin Alınacak Ders |
| :--- | :--- | :--- | :--- |
| **ARK: Survival Evolved / Ascended** | Çoklu yapı/dinazor/alet kipleri | `[E / T Basılı Tut]` ile ekran ortasında pasta dilimli çark; merkezde açıklama; fare kaydırıp bırakınca seçim | **Evrensel Çark Motoru (`İP-3`):** Tüm tıkla-geç tuşlarını (`[V]`, `[G]`, `[R]`) bu pasta dilimi standardına çekmek |
| **Rust** | Building Plan ile 10+ yapı parçası arasında hızlı geçiş | `Sağ Tık Basılı Tut` ile anlık dairesel pasta çarkı; alt katman/upgrade için tek merkezli halka | **`16` Şekil / `9-Ekol` Alt Çarkları:** Kalabalık katalogları tek halkaya sıkıştırmamak, hızlı erişimli dilimlere bölmek |
| **Sons of the Forest** | Yapay "çatı şablonu" olmadan kütük/tahta ile özgür inşaat | Kütüğü dikey direğe, yatay kirişe veya **eğimli merteğe** fiziksel uçlara bakarak koyma; yarım kalasları tek tek veya yüzey olarak çakma | **Sıfır Yapay Çatı (`İP-2`):** "Çatı Modu"nu silmek; kütüğün eğimli mertek olabilmesi; kalasın desteklere paralel oturması |
| **Valheim** | Oyuncuya hangi yapının taşıyıcı hangisinin çökeceğini anlatma | Yere dokunan mavi -> yeşil -> sarı -> kırmızı yük rengi; `26° / 45°` kiriş ve serbest tahta/direk özgürlüğü | **Fiziksel Hakemlik (`İP-2`):** Şekil serbest ama yerçekimi ve renkli statik stres (`TimberStaticEquilibriumSolver`) her zaman aktif |
| **Medieval Engineers / Space Engineers** | Özgür kiriş/blok kombinasyonlarının gerçek fizikle test edilmesi | Bütünleşik yapısal bütünlük grafı (`Structural Integrity`); alttaki kolon gidince üstünün bağımsız parçalar gibi devrilmesi | **Kısıtsız Tasarım + Gerçek Çöküş:** Oyuncu kule, köprü, sundurma ne kurarsa kursun taşıyıcı kırılınca fiziksel yıkım çalışır |
| **Minecraft** | Yaratıcı sınırı olmaması | "Çatı bloğu" diye ayrı kilit yoktur; oyuncu merdiven, yarım blok, tam blokla kendi çatısını/terasını tasarlar | **Fiziksel Parça Özgürlüğü:** Düz çatı, tek eğim, beşik çatı veya kule hepsi aynı kütük/kalas/saz parçalarından doğar |

### 2.1. Voksel Arazi Düzleme & Şeffaf Fırça Önizlemesi — Endüstri Standardı
- **Astroneer (Terrain Tool):** Doğal doldurma (*Add*), düzleştirme (*Flatten*) ve yumuşatma (*Smooth*) arasında net ayrım yapar; yüzeydeki düzlem hedefini oyuncunun görüşünü kapatmayan **ince dairesel halkayla** gösterir.
- **Enshrouded / Valheim (Rake & Hoe):** Çukur kapatma ve tarla/temel açmada hedef noktanın yüksekliğini çevredeki ortalama zemine (`rim height`) kilitleyerek istemsiz tümsek oluşumunu önler; önizleme katı blok değil, düşük opaklıklı (`%25–35` alpha) ince konturdur.
- **7 Days to Die (Shape Radial Menu):** `20+` mimari şekli tek listede sıralamak yerine alt-kategorili radyal çarkta (`Bloklar`, `Rampalar`, `Kemer/Sütun`, `Detay`) sunar ve bloğu yarı-saydam hayaletle gösterir.

---

## 3. Gerçek Hayat Geleneksel Ahşap Karkas (Timber Framing & Log Joinery) Mühendisliği

Gerçek dünyada ahşap karkas ve kütük yapı ustalığında sütun tepesine kiriş koymak neden basit ama duvar geçmesi zıvanalıdır?

1. **Sütun Tepesi Kiriş Beşiği (`Post-Top Saddle / Forked Post`):**
   - Geleneksel ahşap yapılarda (ve ilkel kütük sundurmalarda) dikey sütunun tepesine baltayla **U şeklinde yarım ay yatak (beşik)** oyulur.
   - Yatay **saçak kirişi** veya **mahya kirişi** bu U-beşiğin içine **doğrudan üstten oturtulur** ve ahşap çivi/kama (`peg`) ile sabitlenir. Yük doğrudan direğin eksenine dikey basınç ($\sigma_c = N / A$) olarak aktığı için uçta ince zıvana dili açmaya **gerek yoktur**.
   - **Stratocraft Karşılığı (`İP-1`):** Sütunun tepesine (`±0.40m`) baltayla bakıldığında sistemin ilk olarak **Tepe Kiriş Beşiği (U-Oluk)** önermesi hem gerçekçidir hem oyuncu için son derece sezgiseldir.

2. **Duvar Kütüğü (`Pièce-sur-Pièce` Dikey Oluk + Zıvana):**
   - İki dikili direğin **yan gövdesi** arasına konan duvar kütükleri yerçekimine paralel değil yan sürtünmeye direndiği için direk yanındaki **Dikey Oluk (`Groove`)** içine uçtaki **Zıvana Dili (`Tenon`)** ile kaydırılır. Duvarlarda bu gerçekçilik korunur.

3. **Eğimli Mertek (`Rafter`) & Kuş Ağzı (`Birdsmouth`) Oturuşu:**
   - Yüksek mahya kirişinden alçak saçak kirişine inen kütükler (mertekler) yatay değildir; iki kirişin üst yüzeyine eğimli olarak dayanır ve yatay açılma kuvvetini (`outward thrust = (q \cdot L^2) / (8 \cdot h)`) kiriş/gergi bağıyla taşır.
   - **Stratocraft Karşılığı (`İP-2`):** Farklı yükseklikteki iki desteğe bakıldığında kütüğün açılı mertek olarak yerleştirilebilmesi, ardından kalas/sazın bu merteklere paralel kaplanması gerçek marangozlukla birebir örtüşür.

4. **Fiziksel Çatı & Yalıtım Prensibi:**
   - Gerçekte "Çatı" diye tek parça büyülü bir etiket yoktur; eğimli veya düz kirişlerin üzerini su geçirmez tahta/zona/saz katmanı ile kapladığında yağmur içeri girmez, yan duvarlar da kapalıysa içeride ısı birikir.

---

## 4. Stratocraft İçin Mimari Çıkarımlar Özeti

| Problem | Seçilen Endüstri / Mühendislik Çözümü | Stratocraft Uygulaması |
| :--- | :--- | :--- |
| "Sütun tepesine hangi oluk?" | Bölgesel bağlamsal balta + `Post-Top Saddle` | Tepede `Tepe Kiriş Beşiği`, gövdede `Dikey Oluk`, yan kiriş kotunda `Yan Kiriş Yuvası` — çarktan her an değiştirilebilir |
| "Yapay çatı/döşeme modu" | *Sons of the Forest* + *Minecraft* parça özgürlüğü | Yapay mod yok: Kalas/Saz desteklere göre düz veya eğimli yüzey olur; `Tekil Tahta` ile tam serbestlik |
| `14` ayrı tıkla-geç tuşu | *ARK / Rust* Pasta-Dilimli Çark + Kurtenbach *Marking Menu* | Tek `UnifiedRadialWheelController` (`GL` pasta dilimleri + `34 px` deadzone + nested alt çark), `0` VRAM, `0` GC |
| Kalabalık menüler (`10–22` öğe) | Halka başına `<= 8` dilim kuralı | Alt çark / kategori dilimleri (`22` Kristal şekli -> `4` kategori, `10` Bıçkı tarifi -> `2` kategori) |
| Çukurda toprak tümsek yapması | *Enshrouded / Valheim* çevre kotu kilidi | Toprak çarkında `🧱 Zeminle Düz Kapat (Flush)` modu: `3×3` çevre kotunu aşmadan kapatır |
| `[C]` Dev opak yeşil çalı önizleme | *Astroneer* ince halka + şeffaf hologram | Doğal/vakum modunda zemine düz `0.04m` şeffaf halka; mimaride `alpha ~ 0.30` hologram |
