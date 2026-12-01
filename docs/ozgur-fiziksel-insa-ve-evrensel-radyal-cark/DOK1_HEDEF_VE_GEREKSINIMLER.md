# DOK1 — Hedef ve Gereksinim Dokümanı: Özgür Fiziksel İnşa, Tepe Kiriş Beşiği & Evrensel ARK Tarzı Radyal Çark

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1 (Aktif):** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Hedef, Felsefe, İş Paketleri ve Kabul Kriterleri
> - **DOK2:** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Kod Debug Akışı ve Tüm `14` "Tıkla-Tıkla Geç" Envanteri
> - **DOK3:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Radyal Menü HCI Literatürü, 6 Referans Oyun & Ahşap Karkas Mühendisliği
> - **DOK4:** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz R1..R6 Adım Adım Teknik Plan ve Test Matrisi

---

## 1. Vizyon ve Temel Tasarım Felsefesi ("Sıfır Yapay Şablon — Tek Hakem Gerçek Fizik")

Bu çalışma paketinin amacı, oyuncuyu karmaşık marangozluk modları ve yapay "Çatı / Döşeme" kalıpları arasında kaybolmaktan kurtarıp iki temel ilkeyi birleştirmektir:

1. **Minecraft + Gerçek Fizik Özgürlüğü:**
   - Oyunda yapay *"Çatı Aracı / Döşeme Modu / Hazır Ev Kalıbı"* dayatması olmayacaktır. Oyuncunun elinde **gerçek yapı taşları** (`Dikili Sütun`, `Kiriş / Mertek / Payanda`, `Kalas / Tahta`, `Saz Demeti`, `Taş / Harç`) bulunur.
   - Oyuncu ister düz teraslı kulübe, ister tek eğimli sundurma, ister klasik beşik çatı, ister kule, ister köprü, ister A-frame barınak kurabilmelidir. Hayal gücünü kısıtlayan yapay kurallar değil, yalnızca **gerçek dünya fiziği** (`TimberStaticEquilibriumSolver` + `ReducedAemBondEvaluator`) sınır koyar:
     - **Hiçbir parça havada kalamaz.**
     - **Taşıyıcı olmadan geniş açıklık geçilemez; alttaki kiriş veya sütun kırılırsa üstündeki kaplama da gerçek fizikle çöker.**
   - **Yağmur ve Oda Yalıtımı:** Sistem *"sahip olunan parça `RoofSlope` türünde mi?"* diye yapay etiket aramaz. Oyuncunun/odanın başının üstünde **gerçek fiziksel kapalı yüzey** (tahta, saz, kütük, taş) varsa yağmur kesilir; dört yan + üst kapalıysa oda ısınır.

2. **Sezgisel Akıllı Başlangıç + Sıfır Tıkla-Tıkla Geç (Evrensel ARK Çarkı):**
   - Yeni başlayan veya doğrudan oynayan kişi **"Şimdi bu sütunun tepesine hangi oluğu açacaktım?"** diye düşünmemelidir. Dikili bir sütunun **tepesine** baltayla bakıldığında sistem otomatik olarak **`Tepe Kiriş Beşiği (U-Oluk)`** seçeneğini parlatır; ama oyuncuyu asla kilitlemez. İsteyen **`[V Basılı Tut]` Radyal Çarktan** saniyesinde başka işleme geçebilir.
   - Oyunun **hiçbir yerinde** eski *"bir tuşa 6 kere arka arkaya basıp sırayla dönme"* (tıkla-tıkla geç) mekaniği kalmayacaktır. Kod tabanında tespit edilen **14 ayrı döngüsel sistemin tamamı** tek merkezden yönetilen, **ARK: Survival Evolved / Rust** tarzı **gerçek pasta-dilimli dairesel radyal çarka** taşınacaktır.

---

## 2. İş Paketleri (`İP-1 .. İP-5`)

### İP-1: Sütun Tepesi 3B Kiriş Beşiği (`TopSaddle`) & Bölgesel Balta Önceliği
- **Amaç:** Dikili sütunun en tepesine kiriş/mahya koymayı 100% doğal ve gerçekçi hale getirmek.
- **Tasarım Kuralları:**
  - Dikili sütunun **en üst ucuna (`±0.35m`–`0.40m`)** `[2]` Balta ile bakıldığında ilk önerilen işlem **`Tepe Kiriş Beşiği (U-Oluk)`** olur (`2` vuruşta gerçek 3B oyulmuş U-yatak açılır).
  - `[R]` ile yönü `45°` döndürülebilir; karşıda başka bir direk varsa otomatik ona hizalanır.
  - **Zıvana Dili Muafiyeti:** Sütunun **tepe U-beşiğine** üstten oturan yatay kütük/mahya için **ayrıca uç yontma (`TenonEndMask`) zorunlu değildir** — kütük zaten tepedeki beşiğe oturur ve gerçek ahşap çivi/beşik bağıyla (`SaddleNotch` / `Pegged`) kilitlenir. *(Duvar gibi yan oluğa sokulan kütüklerde zıvana açma gerçekçiliği korunur.)*
  - **Özgürlük Garantisi:** Tepeye bakınca ilk olarak *Tepe Kiriş Beşiği* önerilir, ancak oyuncu *"Ben bu ucun fazlasını budamak istiyorum"* veya *"Yan duvar oluğu açacağım"* derse `[V Basılı Tut]` çarkından anında seçebilir.

### İP-2: Eğimli Kütük (Mertek & Çapraz Payanda) + Yapay Modsuz Kalas/Saz Yüzeyleri
- **Amaç:** "Çatı Modu / Döşeme Modu" gibi yapay ayrımları kaldırıp gerçek yapı parçalarıyla sınırsız mimari kurabilmek.
- **Tasarım Kuralları:**
  - **Eğimli Kütük (Mertek / Payanda):** Omuzda veya el arabasında kütük varken iki farklı yükseklikteki destek (ör. alçak saçak kirişi/sütunu ↔ yüksek mahya kirişi/sütunu) arasına bakıldığında kütük açılı **mertek veya çapraz payanda** olarak doğrudan bağlanabilir.
  - **Bağlamdan Anlayan Kalas / Saz Yüzeyleri:** Kalas veya Saz Demeti elindeyken yapay *"Döşeme mi Çatı mı?"* seçimi gerekmez:
    - Baktığın iki destek **aynı kottaysa (`|Δy| <= 0.25m`)** → düz yatay yüzey (**döşeme / düz tavan**) olarak oturur.
    - Baktığın iki destek **farklı kottaysa (`0.25m < |Δy| <= 4.5m`)** → iki kirişin/merteğin eğimine tam paralel **eğimli çatı kaplaması** olarak oturur.
    - Baktığın iki destek **dikey direkse** → **kalas duvar / korkuluk** olarak çakılabilir.
    - **Desteksiz boş havaya** bakıldığında yerleşim **kırmızı uyarıyla reddedilir**.
  - **Serbest / Tekil Tahta Özgürlüğü:** Oyuncu çarktan `Tekil Tahta / Serbest Açı` seçerek korkuluk, raf, sundurma kenarı veya kendine özgü yamalar yapabilir (tek şart: en az bir katı yüzeye veya yapı parçasına temas).

### İP-3: Gerçek ARK/Rust Tarzı Evrensel Pasta-Dilimli Radyal Çark (`UnifiedRadialWheelController`)
- **Amaç:** Eski dikdörtgen `GUI.Box` kartları yerine gerçek pasta dilimli (`pie-slice`), açısal kas hafızasına dayalı, sıfır VRAM ve sıfır GC'li tek çark altyapısı kurmak.
- **Tasarım Kuralları:**
  - **Tetikleme:** Bağlama göre **`[V Basılı Tut]`** (veya kılıç için `[G Basılı Tut]`, taş yontma için `[R]` anlık çark) ile `>= 0.12 sn` içinde ekran ortasında dairesel pasta çarkı açılır, kamera döngüsü kilitlenir, serbest fare gelir.
  - **Bırak-Seç Ergonomisi:** Fareyi istediğin dilime kaydır (dilim parlar, hafifçe dışa büyür, merkezdeki dairede 1 satır net açıklama yazar) → **tuşu bırak** → seçim tıklama gerektirmeden anında uygulanır (merkezdeki `34 px` ölü bölgede bırakılırsa iptal edilir).
  - **İç İçe Alt Çark (Nested Sub-Wheel):** `10–16` seçenekli durumlarda (`16` Madde Kristali şekli, `10` Bıçkı tarifi, `9-Ekol` malzeme/kesit) halka karmaşasını önlemek için `4–8` ana dilim + alt kategori dilimi kullanılır.
  - **Görsel & Performans Kısıtları:** `0` yeni PNG/doku asset (`< 16.0 MB` VRAM bütçesi bozulmaz), `0 B/kare` kararlı-durum GC (önceden ayrılmış değer tipli `RadialSliceSpec[]` tamponu + `GL.TRIANGLES` çizimi).

### İP-4: Oyundaki TÜM "Tıkla-Tıkla Geç" Sistemlerinin Çarka Taşınması
- Kod taramasıyla tespit edilen tüm **`14`** tıkla-geç sisteminin (`DOK2` tam envanteri) eksiksiz biçimde tek evrensel çark mimarisine geçirilmesi:
  - Çekirdek İnşa & Zanaat (`5`): Balta kipleri, Kalas/Saz yerleşim seçenekleri, Kütük duruş/yön, `[N]` Ev Planı araçları/katları, Bıçkı Sehpası tarifleri.
  - Kodda Ekstra Tespit Edilen Oynanış Sistemleri (`6`): 6 Mimari Atölye İstasyonu, 9-Ekol/Modüler İnşa (`Parça + Malzeme + Kalınlık`), Madde Kristali (`Doğal/Mimari 16 Şekil + Yarıçap + Malzeme`), Toprak Dolgu ↔ Serbest Topak, Kılıç Dojo Duruşları + Yarı-Kılıç + Kılıç Türü, Taş Yontma Kalıp Seçimi.
  - `[F4]` Yaratıcı / Test Araçları (`3`): Hava Durumu/Termal Kipleri, Biyom/Mağara/Arena Teleportu, Zaman Ölçeği.

### İP-5: Görsel & İnteraktif Öğretilebilirlik (HUD ve Önizleme Uyumu)
- Tüm alt/üst HUD metinlerinden eski `[V] Kip` / `[G] Değiştir` / `[Shift+V]` spam yönlendirmeleri kaldırılacak; yerine bağlama göre **`[V Basılı Tut] Çark`**, **`[R] Yön (45°)`**, **`[M] Ölç`** gibi net ifadeler yazılacak.
- Sütun tepesine bakıldığında yarı-saydam yeşil U-beşik hayaleti + `"🪓 Tepe Kiriş Beşiği (U-Oluk) — Sol Tıkla Aç"` etiketi görünecek.

### İP-6: Toprak / Kil / Kum Yerleştirme Radyal Çarkı (Düz Kapatma + Doğal Yığma + Eğim + Serbest Topak)
- **Sorun:** Çukur veya temel kazısı kapatılırken tek bir voksel dolgu modu tümsek veya basamak çıkarıyor; oyuncu zemini düzlemek için mecburen `[C]` Madde Kristali'ni açmak zorunda kalıyor.
- **Tasarım Kuralları:**
  - Elinde Toprak, Çimenli Toprak, Kil, Kum veya Çakıl varken `[V Basılı Tut]` ile **4-Dilimli Toprak Çarkı** açılır:
    1. **`🧱 Çukuru Zeminle Düz Kapat (Tesviye / Flush)`:** Çevre zemin yüksekliğini (`3×3` halka) baz alır ve çukuru çevre kotunu aşmadan sıfıra sıfır düz kapatır.
    2. **`⛰️ Doğal Tepecik / Yığma`:** Oyuncu set, höyük veya tepecik yapmak istediğinde serbestçe üst üste yığar.
    3. **`📐 Eğimli Yamaç Doldur`:** İki farklı yükseklik arasında yürünebilir rampa/şev doldurur.
    4. **`🪨 Serbest Topak Bırak`:** Kömür Ocağı, Bloomery sıvası veya yere stoklamak için fiziksel 3B topak olarak bırakır.

### İP-7: `[C]` Madde Kristali Görüş Dostu Şeffaf Önizleme & Genişletilmiş `22`-Şekil Kataloğu
- **Sorun:** Kristal açıkken nişangâh önünde oluşan yeşil, opak ve dikenli dev "çalı" benzeri önizleme oyuncunun baktığı zemini/bloğu kapatıyor; ayrıca şekil kataloğundaki `15..20` mimari şekilleri çarkta erişilebilir değil.
- **Tasarım Kuralları:**
  - Opak çimen dokulu dev dikenli önizleme tamamen kaldırılır.
  - **Doğal / Düzleme / Vakum Modları:** Zemine düz oturan ince (`height ~ 0.04m`), **yarı-saydam hedef halkası (`alpha ~ 0.30`) + merkez hedef çizgisi** gösterilir; oyuncu kırdığı veya koyduğu vokseli kusursuz görür.
  - **Mimari Şekil Modu:** Seçili şeklin gerçek geometrisi `alpha ~ 0.28–0.34` **şeffaf hologram + ince kenar vurgusuyla** çizilir (`0` yeni doku VRAM).
  - **Genişletilmiş `22`-Şekil Kataloğu:** Mevcut `0` (Doğal) + `1..14` + `63` (Mikro) setine ek olarak katalogda tanımlı `15..20` mimari şekilleri de açılır: `15: Ok Mazgalı / İnce Duvar`, `16: Dış Payanda`, `17: Korniş / Saçak Silmesi`, `18: Yarım Gotik Kemer`, `19: Izgara / Pencere Kafesi`, `20: Sütun Kaidesi` — tümü `4` kategorili alt çark üzerinden tek tıkla seçilir.

### İP-8: Fare Tekerleği `Slot 0 -> Slot 1` Atlama Hatasının Giderilmesi
- **Sorun:** Karakter Boş El (`Slot 0`) durumundayken fare tekerleği ileri çevrildiğinde `Slot 1`'i atlayıp doğrudan `Slot 2`'ye geçiyor ve tekerlekle `Slot 0`'a dönülemiyor.
- **Tasarım Kuralı:** Kemer + Boş El tam **`10`-yuvalı (`0 <-> 1 <-> 2 <-> ... <-> 9 <-> 0`)** kesintisiz tekerlek döngüsüne oturtulacaktır.

---

## 3. Oyuncu Deneyimi Senaryoları (5 Dakikada Özgür İnşa)

1. **Senaryo 1 — Düz Teraslı Kulübe:** Oyuncu 4 direk diker → baltayla direk tepelerine bakınca kendiliğinden çıkan *Tepe Kiriş Beşiği*'ni 2 vuruşta açar → uzun kirişleri uç yontmadan tepeye koyar → eline Kalas alır (hiçbir moda basmadan) yatay kirişlerin arasına bakıp tıkladığında düz ahşap tavanı kapatır. Yağmur artık içeri girmez.
2. **Senaryo 2 — Tek Eğimli Sundurma (Özgür Tasarım):** Ön direkleri `2.2m`, arka direkleri `3.4m` bırakır → tepe beşiklerini açar → arka yüksek kiriş ile ön alçak kiriş arasına eğimli mertek kütükleri koyar → kalası veya sazı eğimli merteklere tutar → eğime tam paralel sundurma çatısı oluşur.
3. **Senaryo 3 — Kılıç Ustası & Kristal Kullanıcısı:** Kılıç elindeyken `[G Basılı Tut]` ile 4 Dojo stilinden istediğini tek harekette seçer; Madde Kristali açıkken `[V Basılı Tut]` pasta çarkından `Doğal Fırça` veya alt çarktan `45° Rampa / Kubbe` seçer — 16 kez `Shift+V` basmak zorunda kalmaz.

---

## 4. Kabul Kriterleri (`AK-01 .. AK-16`)

| Kod | Kriter | Ölçüt |
| :--- | :--- | :--- |
| `AK-01` | Dikili sütunun en üst `±0.40m` ucuna `[2]` Balta ile bakıldığında ilk öneri | `TopBeamSaddle` (Tepe Kiriş Beşiği) görünür; orta gövdede `VerticalWallGroove` kalır |
| `AK-02` | `TopSaddle` 3B geometrisi | Sütun tepesinde kabuk dudakları + iç `WoodPlank` U-oyuğu render edilir (`0` yeni VRAM) |
| `AK-03` | Tepe beşiği üstüne yatay kiriş koyma | İki `TopSaddle` arası kütük konduğunda `TenonEndMask` olmadan oturur ve `StaticAnchored` bağlanır |
| `AK-04` | Yapay budama çakışması olmaması | Tepeye bakıldığında istenmedikçe otomatik budamaya geçmez; budama çarktan veya kiriş üstü artıktan seçilir |
| `AK-05` | Eğimli mertek / payanda kütük | Farklı kottaki iki destek arasına kütük eğimli olarak bağlanır ve `TimberStaticEquilibriumSolver` yük taşır |
| `AK-06` | Modsuz Kalas/Saz yüzey tespiti | Kalas/Saz ile yatay desteklerde düz döşeme, eğimli desteklerde paralel çatı, dikey direkte duvar oluşur |
| `AK-07` | Fiziksel yerçekimi & havada durmama | Desteksiz havaya Kalas/Saz/Kütük konması reddedilir; alt taşıyıcı yıkılınca üstü çöker |
| `AK-08` | Fiziksel yağmur/ısı yalıtımı | Düz veya eğimli herhangi bir kapalı ahşap/saz/kütük tavan altında yağmur kesilir, 4 yan kapalıysa oda ısınır |
| `AK-09` | Gerçek pasta dilimli radyal çark | Ekran ortasında `GL` pasta dilimleri çizilir; `deadzone` dışında bırak-seç çalışır |
| `AK-10` | Tüm `14` tıkla-geç sisteminin dönüşümü | `DOK2` tablosundaki 14 sistemin hiçbiri eski tıkla-döndür spamına mecbur kalmaz |
| `AK-11` | Bellek & VRAM bütçesi | `0` yeni doku (`VRAM < 16.0 MB`), çark açık/kapalı `0 B/kare` steady-state GC |
| `AK-12` | Derleme & Regresyon | Unity `0 Error / 0 Warning`, tüm Standalone + EditMode testler %100 PASS, `4` sıvı dosyası `0 diff` |
| `AK-13` | Toprak çukuru düz kapatma (`İP-6`) | `Flush` seçiliyken çukur çevre kotuna eşitlenir ve üstte tümsek çıkmaz; `Doğal Yığma` istendiğinde tepe yığar |
| `AK-14` | Kristal şeffaf önizleme (`İP-7`) | Opak çalı görünümü kalkar; doğal/vakumda ince şeffaf hedef halkası, mimaride `alpha ~ 0.30` hologram çizilir |
| `AK-15` | Genişletilmiş `22`-şekil kataloğu (`İP-7`) | `15..20` mimari şekilleri (`Ok Mazgalı..Kaide`) alt çarktan seçilip dünyaya yerleştirilebilir |
| `AK-16` | Fare tekerleği `0 <-> 1` geçişi (`İP-8`) | Boş elden (`0`) ileri çevirince `1`'e, `1`'den geri çevirince `0`'a tam `10`-yuvalı döngüyle geçer |

---

## 5. Uygulamaya Geçmeden Önce Senin Onayını Bekleyen 4 Tasarım Kararı

1. **`K-1` (Kalas / Saz Yerleşim Hızı):** İki kiriş arasına bakınca hem hızlı **`Yüzey Şeridi (4 kalas / 2 saz)`** hem de çarktan seçilebilen **`Tekil Tahta / Serbest Açı` (1 kalas)** ikisi bir arada mı olsun? *(Önerilen: Evet — büyük yüzeyler hızlı kapanır, ince korkuluk/yama detayları tek tahtayla özgürce yapılır.)*
2. **`K-2` (`[V]` Kısa Basım Davranışı):** `[V]`'ye basıp hemen çekmeyi **eski tıkla-geç olarak tamamen silelim mi** (yani `[V]` her zaman çarkı açsın: ya bas-tut-bırak, ya kısa tıkla aç-tıkla seç-kapat)? *(Önerilen: Tamamen silip sadece çark yapmak gerçek ARK hissini verir.)*
3. **`K-3` (Eğimli Kütük / Payanda):** Alçak destek ile yüksek destek arasına bakınca kütüğü doğrudan **eğimli mertek/payanda** olarak yerleştirmeyi bu geliştirme paketine dahil edelim mi? *(Önerilen: Evet, gerçek özgür çatı iskeleti için temel parçadır.)*
4. **`K-4` (`[F4]` Test/Debug Tuşları):** `[F11]` Hava/Termal, `[F12]` Mağara/Biyom ve `[ ]` Zaman Ölçeğini de `[F4]` aktifken tek bir **"Geliştirici Çarkı"**na toplayalım mı, yoksa test hızı için kısayol tuşları ekstra olarak kalsın mı? *(Önerilen: Çarka ekleyelim ama `[F11]`/`[F12]`/`[`-`]` hızlı geliştirici kısayollarını bozmadan koruyalım.)*
