# 🎯 DOK1 — Hedef ve Gereksinim Dokümanı: Parametrik Çokgen Ev Planlayıcı, Katmanlı İnşa UX & Kusursuz Sütunlu Kütük Ev

> **Üst Navigasyon (4'lü Doküman Seti):**
> **[DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)** | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Vizyon ve Aşamalı Öncelik Stratejisi (*Template-First*)

Bu paketin amacı; şu an hem görsel olarak karmaşık olan (`225` üst üste tel kafes), hem evin ortasına garip `7,4m` direk çıkaran, hem ev bitse bile ekrandan silinmeyen, hem de sadece sabit dikdörtgen basabilen `[N]` planlayıcıyı **tamamen baştan düşünerek** oyuncunun işini olağanüstü kolaylaştıran **Parametrik Çokgen Ev Planlayıcısı ve Katmanlı Plan-Üstü İnşa Sistemi**ne dönüştürmektir.

### Öncelik Sırası (Tek Ekol Mükemmeliyeti -> Hızlı Çoğaltma)
1. **1. Öncelik (Bu Paket — Çekirdek Motor + 1. Ekol):** Önce **Sütunlu Kütük Ev (`LogPostAndFill`)** ile yeni **Parametrik Çokgen Planlayıcı + Aşamalı Üstüne İnşa UX + `[F2]` Çatı Düzeltmesi** `%100` kusursuz, akıcı ve hatasız çalışır hâle getirilir.
2. **2. Öncelik (Sonraki Adımlar — Tak-Çalıştır Ekoller):** Sütunlu kütük ev üzerinde doğrulanan bu ortak planlayıcı motoru (`HousePlanGraph` + `IBuildingSchoolPlanEmitter`) doğrudan diğer yapı ekollerine bağlanır:
   - **Sütunsuz Tek Katlı Yığma Kütük Ev (`LogCabinNotched` / Çantı)**
   - **Taş Ev (`StoneMasonry`) & Tuğla Ev (`BrickMasonry`)**
   - **Betonarme & Çelik Ev (`ReinforcedConcreteAndSteel`)**
   - **Toprak / Kerpiç (`AdobeAndCob` / `RammedEarth`) & Anıtsal (`MonumentalArchDome`)**

> [!IMPORTANT]
> Tüm mimari tasarım kararları mevcut [`Stage1RigidTimberBridge`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs) tekil fiziksel hakemi, [`ModRegistry.Shared`](../../Assets/_Stratocraft/Core/Modding/ModRegistry.cs) kart/tarif altyapısı ve `Devir #108` (`Faz M1–M6`) `60–100+ FPS` performans bütçesi üzerine kuruludur.

---

## 2. İş Paketleri ve Oyuncu Deneyimi Kuralları (`İP-1 .. İP-7`)

### `İP-1` Doğrudan Ev Çizme Modu & Ölçeğe Göre Otomatik Mimari Dönüşüm
- **Köşeden Köşeye Sürükle -> Tam Ev:** Oyuncu 1. köşeye tıklar → fareyi sürükler → 2. köşeye tıklar (veya merkezden yarıçap çeker). Çatı, dış duvarlar, kapı/pencereler, kat kirişleri ve taşıyıcı sütunlar anlık canlı önizlemede belirir.
- **Boyuta Bağlı Akıllı Yapısal Dönüşüm:**
  - Küçük kulübe (`<= 3.8 m` açıklık): İç sütunsuz temiz tek hacim, hafif mertek + gergi veya basit mahya kirişi.
  - Orta boy ev (`3.8 m – 7.5 m`): Ön/arka cephede ara direkler; kat döşemesinde `<= 1.85 m` aralıklı kirişler; **odanın ortasından çatıya çıkan garip tek parça `7,4m` direk YASAKTIR**.
  - Büyük konak (`> 7.5 m` açıklık): Yük aktarım eşiği gerektiriyorsa otomatik taşıyıcı iç dikme ızgarası (yalnızca döşeme/çatı kiriş düğümüne kadar kat-kat veya tam boy kolon) ve çift kuşak / makaslı çatı (`KingPostTruss` / Kırma Çatı) devreye girer.

### `İP-2` Çokgen & Parametrik Şekil Seçimi (`4 / 5 / 6`-gen, Uzatılmış Altıgen, `8`-gen, L-Şekli)
- Oyuncu `[N]` Plan Modu sol **Mimar Şeridi** içinden şekil seçebilir:
  1. **Dikdörtgen (`4` Köşe):** Klasik köşeden köşeye sürükleme.
  2. **Beşgen (`5` Köşe):** Simetrik veya bir duvarı çok uzun diğer kenarı kısa asimetrik 5-gen evler.
  3. **Altıgen (`6` Köşe) & Uzatılmış Altıgen:** Normal 6-gen ya da **paralel orta iki duvarı daha uzun çekilmiş 6-gen** (uzun meclis/salon evi); paralel kenar uzunluğu ile yan kol açısı/uzunluğu parametre olarak ayarlanır.
  4. **Sekizgen (`8` Köşe / Kule):** Savunma kulesi veya merkezi çardak/salon planı.
  5. **L-Tipi Kanatlı Ev:** Ana blok + birleşen yan kanat; iki çatının kesişme mahyası (*valley*) otomatik çözülür.
- **Tek Tuşla Boyut / Duvar / Kat Ayarı:** Plan kilitlenmeden önce veya kilitlendikten sonra **Mimar Şeridi**, **Tut-Sürükle** ve **Seçili Duvar Mini Kutusu** ile **duvar uzunluğu**, **genişlik**, **kat sayısı (`1 / 2 / 3 / 4` kat)**, **çatı tipi (Beşik / Kırma / Tek Eğim / Düz Teras)** ve **çatı eğim açısı** değiştirilebilir.

### `İP-3` Canlı Köşe/Duvar Tutup Uzatma + Seçili Duvar Mini Kutusu (*Tiny Glade* / *Sims* Modeli)
- Plan yere yerleştirildikten sonra **bozulup baştan çizmek gerekmez** ve Şantiye Mimar Kamerası sayesinde evin en uzak duvarı bile rahatça seçilir:
  - **Köşe Tut-Çek:** Herhangi bir köşe küresini tutup sürükle -> bağlı iki duvar anlık uzar/kısalır, üstünde canlı metre (`7.2 m`) yazar.
  - **Duvar Kenarı Tut-Çek:** Herhangi bir duvarı tutup ileri/geri çek -> duvar paralel kayar, bitişik iki yan duvar otomatik uzar/kısalır (`[Ctrl]` ile simetri/90° kilitlenir, `[Ctrl]` bırakınca asimetrik olur).
  - **Seçili Duvar Mini Kutusu (`K-3`):** Herhangi bir duvara tek tıkladığında (sarı parlar) hemen yanında açılan mini kutuda **`Uzunluk (m)` (`+/-` veya sayı)**, **`Kapı Ekle/Kaldır`**, **`Pencere Ekle/Kaldır`**, **`Çatı Kenarı: Eğimli / Kalkan`** seçilir.
  - Kenar/köşe her değiştiğinde **iç sütunlar, ara dikmeler, pencere sayısı/dağılımı, iç oda bölmeleri ve çokgen çatı iskeleti (`Straight Skeleton`) gerçek zamanlı yeniden hesaplanır**. Zaten fiziksel olarak örülmüş bir duvar kaydırılırsa eski duvar kırmızı söküm uyarısıyla işaretlenir.

### `İP-4` Opsiyonel Otomatik İç Oda Düzenleri & Mevcut Yapı ile Birleşme (`K-4`)
- Oyuncu plan üzerinde **"İç Odalar: KAPALI (Boş Salon)"** veya hazır **İç Oda Düzeni Şablonları** arasında seçim yapabilir ya da **Elle İç Duvar** çizebilir:
  1. `Açık Plan (Odasız / Tek Salon)`
  2. `Merkez Koridor + Karşılıklı Odalar` (Giriş holü, sağ/sol odalar + koridordan geçen kapılar)
  3. `L-Salon + Arka Yatak Odaları` (Büyük şömineli oturma odası + 1–2 özel oda + kiler köşesi)
  4. `Atölye + Depo + Üst Kat Yaşam Alanı` (Zanaat istasyonları için alt hol, üstte dinlenme/yatak odası)
  5. `Elle İç Duvar Çiz` (Kilitli/yeni dış duvardan diğer duvara bölme çekme, tıklanan yere kapı koyma)
- Seçilen iç düzen otomatik olarak bölme duvarlarını, her odaya açılan kapı boşluklarını ve 2+ katlıysa **gerçek yürünür merdiven boşluğunu** ekler.
- **Önce Dış Kabuk Sonra İç Plan & Plan Birleştirme:** Bitmiş evin içinde `[N]` açıldığında sistem mevcut fiziksel `Stage1RigidTimberBridge` duvarlarını **otomatik kilitli dış sınır (`BuiltBoundary`)** olarak tanır. Dışarıdan yeni oda/kanat mevcut planın veya bitmiş evin duvarına `<= 0.45 m` yaklaştırıldığında mıknatısla **tek `HousePlanGraph` içinde birleşir**, ortak duvar iç duvara dönüşür ve çatılar **L/T kesişim deresiyle** tek çatı olarak kaynaşır.

### `İP-5` Aşamalı (Katmanlı) "Üstüne İnşa Etme" Deneyimi
- Eski `225` parçanın tamamını aynı anda yeşil çizgi yığınına çeviren görünüm kaldırılır.
- Plan onaylandığında sahnede temiz bir **dış hacim silüeti** + yalnızca **aktif aşamanın hedef parçaları** parlak görünür:
  - **Aşama 1 — Taşıyıcı Direkler (ve Alt Taban):** Köşe + ara direk hedefleri.
  - **Aşama 2 — Duvarlar & Kapı/Pencere Boşlukları:** Yatay kütük duvar sıraları; kapı/pencere yerleri temiz açıklık konturu olarak.
  - **Aşama 3 — Kat Kirişleri & Döşeme Kalasları:** Kiriş hatları + tekil döşeme alanı (üstten bakıldığında kalas dizilimi).
  - **Aşama 4 — Çatı İskeleti (Mertek + Mahya) & Çatı Kaplaması:** Önce mertek/mahya hedefleri, sonra çatı kalasları/sazı.
- **Akıllı Yuvaya Oturma + Serbestlik:** Elinde direk, kütük veya kalas varken aktif aşama hedefine baktığında parça kusursuz hizalanıp renkli onay verir; oyuncu isterse `[Alt]` ile veya plan dışına bakarak serbest inşa özgürlüğünü kullanmaya devam eder, isterse katman sekmesini ileri/geri alıp sıradışı sırayla inşa edebilir.

### `İP-6` Bölgesel Kapsama Eşleştirmesi & Planın Gerçekten Kaybolması
- **Milimetrik `18 cm` Merkez Dayatmasının Sonu:** Kalaslar veya çatı tahtaları `19 cm` farklı bir aralıkla veya ters sırada dizilse bile, planlanan döşeme/çatı bölgesinin **alan örtüşmesi (`Coverage >= %85`)** sağlandığında o bölgenin hayaletleri **tamamen yeşil-tamamlandı olarak söndürülür**.
- **Açıklık & Şömine Rehberlerinin Silinmesi:**
  - Kapı boşluğuna `HingedDoor` veya eşik kapandığında sarı kapı çerçevesi (`_openingMarkers`), pencere boşluğuna `WindowShutter` takıldığında turkuaz çerçeve, şömine kurulduğunda şömine rehberi **anında silinir**.
- **Otomatik Kapanma + Tek Tuşla Tamamla/Gizle:**
  - Plan `%100` kapsama ulaştığında kısa kutlama bildirimiyle **tüm hayalet çizgiler, çerçeveler, şömine rehberi ve üst/sağ plan HUD panelleri tamamen temizlenir**.
  - Ayrıca oyuncu evi kendi tarzında değiştirip bitirdiyse tek tuşla **`Planı Bitir / Temizle`** diyerek kalan hayaletleri anında silebilir.

### `İP-7` `[F2]` Çatı Bozulmasının & Görünüm Kusurlarının Kesin Düzeltilmesi
- `[F2]` Test Evi'nin Aşama 7 çatısında mahya tepesinde oluşan açık V-boşluk (`FloorToInt` eksiği + mahya kapak tahtası yokluğu) ve bacanın yanında dev `1.775 m` deliği açan hatalı tahta silme mantığı ([`Stage1RigidTimberBridge.cs:4436, 4459`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4436-L4459)) tamamen düzeltilir; çatının **birebir boşluksuz gerçek tahtalardan** oluşması garanti altına alınır.

---

## 2.5. Kilitlenen UX, Kamera ve Birleştirme Kararları (`K-1 .. K-4`)

| Karar ID | Konu | Kesinleşen Tasarım Kuralı |
| :--- | :--- | :--- |
| **`K-1`** | **`[N]` Şantiye Mimar Kamerası** | `[N]` açıldığında karakterden yumuşakça yukarı-çapraz kuşbakışı/izometrik **Şantiye Mimar Kamerasına** (`35°–85°`, `WASD` kaydır, Sağ Tık döndür, Tekerlek zoom, Survival modunda `~30 m` şantiye yarıçap sınırı) geçilir. **Kat Kesiti (*Floor Cutaway*)** ile seçili katın üstü gizlenir/yarı saydamlaşır; **`[F5]`** ile tek tuşta karakter göz hizası (FPS) önizlemeye inilip çıkılır; `[N]`'den çıkınca fiziksel inşa için karaktere dönülür. |
| **`K-2`** | **Giriş Noktası & Sol Mimar Şeridi** | **`[N]`** doğrudan Tam Mimari Planlayıcıyı açar (`[B]` Sekme 1 burayı açan kısayoldur). Sol kenarda kategorili **Mimar Şeridi** bulunur: `1. Yapı Ekolü` (`Sütunlu Kütük` aktif; `Yığma/Taş/Beton` sırayla açılır), `2. Ayak İzi Şekli` (`4/5/6/Uzatılmış 6/8`-gen, `L-Tipi`, `Serbest`), `3. Kat (1–4) & Çatı`, `4. İç Oda Düzeni` (`Boş / Merkez Koridor / L-Salon / Atölye / Elle İç Duvar`). |
| **`K-3`** | **Çift Kontrollü Duvar & Çokgen Düzenleme** | Fareyle köşe/duvar tutup sürükleme **ve** duvara tek tıklayınca yanında açılan **Seçili Duvar Mini Kutusu** (`Uzunluk (m)`, `Kapı Ekle/Kaldır`, `Pencere Ekle/Kaldır`, `Çatı Kenarı: Eğimli / Kalkan`) birlikte çalışır. Asimetrik `5`-gen ve uzak duvarlar da zahmetsizce ayarlanır. |
| **`K-4`** | **Mevcut Yapı Tanıma & Plan Birleştirme** | Önce dış duvarları yapıp sonra iç oda eklemek için içeride `[N]` açıldığında mevcut `Stage1RigidTimberBridge` duvarları **kilitli dış sınır (`BuiltBoundary`)** olarak okunur. Dışarıdan yeni oda/kanat `<= 0.45 m` yaklaşınca otomatik mıknatıslanır; ortak duvar iç duvara döner ve çatılar **L/T kesişim deresiyle (`Straight Skeleton`)** tek çatı olarak birleşir. |

---

## 3. Kabul Kriterleri (`AK-01 .. AK-16`)

| Kod | Kriter | Ölçüt |
| :--- | :--- | :--- |
| `AK-01` | `[F2]` Aşama 7–10 çatı kalas sürekliliği | Mahya tepesinde `<= 0.02 m` kapaklı tam örtüşme; baca yanında yalnızca baca kesiti (`~0.70m`) kadar boşluk, **dev delik sıfır**. |
| `AK-02` | Garip `7,4m` orta direğin yokluğu | `4–12m` Beşik/Kırma çatılı normal evlerde oda ortasından çatıya çıkan tek parça `7,4m` dikme **oluşturulmaz**. |
| `AK-03` | Planın `%100` tamamlanınca silinmesi | Ev bitirildiğinde tüm tel kafesler, sarı/turkuaz kapı-pencere çerçeveleri, şömine rehberi ve `SIRADAKİ ADIM` HUD'u **tamamen kaybolur**. |
| `AK-04` | Alan/kapsama tabanlı döşeme & çatı eşleşmesi | Kalaslar `0.18m` dışı kayık dizilse bile `>= %85` alan kaplandığında yuva tamamlandı sayılır. |
| `AK-05` | Çokgen ev planları | `4`-gen, `6`-gen, **Uzatılmış `6`-gen**, `8`-gen ve `L`-tipi ayak izi çizilebilir. |
| `AK-06` | Canlı köşe & duvar sürükleyerek düzenleme | Yere konmuş planda köşe veya kenar sürüklenince komşu duvarlar, kat kirişleri, iç odalar ve çatı **gerçek zamanlı** güncellenir. |
| `AK-07` | Kat sayısı & çatı tipi kontrolü | `1–4` kat, Beşik (`Gable`), Kırma (`Hip`), Tek Eğim (`Shed`) ve Düz Teras seçilebilir. |
| `AK-08` | Boyuta göre otomatik strüktür adaptasyonu | Küçük ev iç sütunsuz; geniş açıklık (`> 3.6–4.0m`) otomatik taşıyıcı ara direk ve kiriş ağı ekler. |
| `AK-09` | Otomatik iç oda düzenleri | Açık Salon, Merkez Koridor, L-Salon + Yatak Odaları, Atölye + Yaşam şablonları seçilip gerçek bölme duvarı + kapı + merdiven boşluğu üretir. |
| `AK-10` | Aşamalı katman görünümü | Aynı anda `225` çizgi yerine yalnızca aktif inşa aşaması (`Direk -> Duvar -> Kiriş/Döşeme -> Çatı`) net parlar. |
| `AK-11` | Akıllı plan-üstü yapışma & özgürlük | Elde kütük/direk/kalas varken aktif aşama yuvasına kilitlenir; serbest koyma her zaman korunur. |
| `AK-12` | `[F2]` <-> `[N]` plan tam uyumu | Bir `[N]` planının üstüne `[F2]` veya elle `LogPostAndFill` ev kurulduğunda plan `%100` tamamlanıp temizlenir. |
| `AK-13` | Ekol genişletilebilirliği (`IBuildingSchoolPlanEmitter`) | Plan veri modeli (`HousePlanGraph`) sütunlu kütük evden bağımsızdır; sıradaki yığma kütük, taş ve betonarme ekolleri yalnızca yeni emitter ile eklenir. |
| `AK-14` | Sıfır ek doku VRAM & Sıfır GC | `< 16.0 MB` VRAM korunur, plan açıkken ve inşa ederken sabit `0 B/kare` steady-state GC. |
| `AK-15` | Performans bütçesi | Plan görünürken ve inşa ederken `>= 60–100+ FPS` (`Faz M1–M6` bütçesi korunur). |
| `AK-16` | Regresyon & Koruma | `.NET 10` testleri %100 PASS (`0 Warning`), Unity 6 `0 Error / 0 Warning`, `4` dondurulmuş sıvı dosyası `0 diff`. |
| `AK-17` | `[N]` Şantiye Mimar Kamerası (`K-1`) | `[N]` modunda `30 m` yarıçaplı kuşbakışı/orbit/zoom kamera çalışır; kat kesiti üst katları gizler; `[F5]` anında FPS önizlemeye inip çıkar. |
| `AK-18` | `5`-gen Asimetrik Duvar & Mini Kutu (`K-3`) | Asimetrik `5`-gen çizilebilir; duvara tıklayınca açılan mini kutudan duvar uzunluğu, kapı/pencere ve çatı kenarı (Eğimli/Kalkan) değiştirilir. |
| `AK-19` | Bitmiş Dış Kabuğa Sonradan İç Oda (`K-4`) | Mevcut fiziksel dış duvarların içinde `[N]` açılınca sınırlar kilitli okunur ve sıfırdan dış duvar istemeden iç oda/merdiven planı eklenir. |
| `AK-20` | İki Planın / Kanadın Tek Çatıda Birleşmesi (`K-4`) | Bitişen (`<= 0.45 m`) iki plan mıknatıslanıp tek `HousePlanGraph` olur; ortak duvar iç duvara dönüşür ve L/T çatı kesintisiz birleşir. |
