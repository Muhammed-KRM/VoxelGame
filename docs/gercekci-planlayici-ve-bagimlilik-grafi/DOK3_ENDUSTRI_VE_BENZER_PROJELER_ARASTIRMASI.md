[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **DOK3: Endüstri ve Literatür Araştırması** | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

# DOK3 — Endüstri, Gerçek Hayat Ahşap Mühendisliği ve Benzer Projeler Araştırması

> **Amaç ve Kapsam:** Bu doküman; Stratocraft'ın `[N]` İzometrik Mimari Planlayıcısı, gerçekçi ahşap çatı/iskelet üreticisi, doğrusal-olmayan reaktif inşa bağımlılık grafı (*Build Dependency DAG*) ve çift kaynaklı giriş (*Dual Input*) mimarisi için **gerçek dünya marangozluk/yapı mühendisliği kurallarını**, **öncü oyunların UX/mimari çözümlerini** ve **açık kaynak Unity/C# referans algoritmalarını** karşılaştırmalı olarak inceler. Son bölümdeki **"Kabul Et / Uyarla / Reddet" Mimari Karar Matrisi**, doğrudan [DOK4](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) uygulama fazlarına somut tasarım girdisi sağlar.

---

## 1. Gerçek Hayat Ahşap ve Kütük Ev Mühendisliği (*The Real-Life Golden Rule*)

Stratocraft'ın temel tasarım anayasası *"Gerçek hayatta fiziksel olarak nasıl inşa ediliyorsa ve ne mümkünse, oyunda da o geçerlidir"* ilkesine dayanır. Aşağıdaki alt bölümler, geleneksel ve modern mühendislik standartlarına (IRC, Eurocode 5, *Timber Frame Engineering Council* ve Fransız-Kanada *Pièce-sur-Pièce* literatürü) dayanarak bir kütük/ahşap evin temelden mahyaya gerçek yapı fiziğini tanımlar.

### 1.1 Sütunlu ve Oluklu Kütük Yapım (*Pièce-sur-Pièce* / *Post-and-Fill* / *Timber Framing*)

*Pièce-sur-Pièce* (*post-and-plank* / *poteaux et pièce coulissante*), ağır ahşap iskelet (*timber framing*) ile yatay dolgu kütüklerini birleştiren hibrit bir yapı sistemidir. Saf yığma kütük (*saddle-notch*) evlerden farklı olarak tüm düşey çatı/kat yükünü **dikey taşıyıcı direkler (*posts*)** üstlenir; yatay kütükler ise iki direk arasındaki açıklığı dolduran rüzgâr/yanal yük perdesi (*infill panel*) olarak çalışır.

#### A. Gerçek Temel Kazısı, Don Hattı ve Kazık Gömülmesi (*Post Embedment & Footing*)
Direklerin doğrudan çim veya gevşek toprak üstüne "havada oturur gibi" bırakılması gerçek mühendislikte imkânsızdır; rüzgâr kaldırma kuvveti (*uplift*), yanal devrilme momenti ve don kabarması (*frost heave*) yapıyı ilk mevsimde bozar:
1. **Kazı Derinliği (`0.50 m – 1.20 m`):** Standart direk-karkas (*post-frame / pole barn*) mühendisliğinde direk çukuru, bölgesel don hattının (*frost line*) altına inecek şekilde en az `0.50 m` (ılıman zemin / hafif kulübe) ile `0.90 m – 1.20 m` (soğuk iklim / çok katlı yapı) derinlikte kazılır.
2. **Taş / Çakıl Yastıklama (*Gravel Drainage Pad & Footing Cookie*):** Çukur tabanına `10–20 cm` kalınlığında kırma taş/çakıl drenaj yatağı ve yassı taban taşı (*footing pad*) serilir. Bu katman hem direğin noktasal basıncını zemine yayar (zımbalama/batma önlenir) hem de ahşap tabanında su birikerek çürümeyi hızlandıran kılcal nemi (*capillary break*) keser.
3. **Sıkıştırılmış Dolgu (*Tamped Backfill*):** Direk şaküle (düşey eksene) alındıktan sonra çukur çevresi taş-toprak karışımıyla katman katman sıkıştırılır; böylece direk temelde **ankastre (moment aktaran)** mesnet davranışı kazanır.

#### B. Neden `96` Saçma Direk Değil, Yalnızca Yük Taşıyan Düğümlerde Direk Olur?
Gerçek marangozlukta bir duvar boyunca her `0.8–1.0 m`'de bir direk dizilmez. Mevcut yamuk çokgen üreticilerinde görülen `96` direk / `~1000` parça patlaması hem gerçek mühendisliğe hem de oyun akışına aykırıdır. Gerçek *Pièce-sur-Pièce* yapılarda direkler yalnızca **4 yapısal düğüm kuralına** göre yerleştirilir:

| Direk Konum Kuralı | Mühendislik Nedeni | Tipik Mesafe / Standart |
| :--- | :--- | :--- |
| **1. Dış Köşeler (*Corner Posts*)** | İki dik duvarın rüzgâr kesme kuvvetini (*racking shear*) ve köşe çatı yükünü temele indirir. | Zorunlu her 90° veya 45° köşe düğümü |
| **2. İç Duvar T/L Kavşakları (*Intersection Posts*)** | Bölme duvarlarının dış kabuğa ve kat kirişlerine bağlandığı düğüm noktalarıdır. | Oda birleşim düğümleri |
| **3. Kapı ve Pencere Söve Direkleri (*King / Jamb Posts*)** | Açıklık kenarındaki kesik yatay kütüklerin yanal olarak dışarı fırlamasını engeller; lento (*header*) yükünü taşır. | Açıklık genişliği (`1.0–1.4 m` kapı, `0.9–1.2 m` pencere) |
| **4. Maksimum Açıklık Ara Direkleri (*Intermediate Bay Posts*)** | Yatay dolgu kütükleri rüzgâr altında yüz-yüklü levha (*face-loaded panel*) gibi eğilir. Açıklık `~3.2–3.6 m`'yi aşarsa hem yatay kütükler esner hem üst kiriş/döşeme sehim (*deflection*) sınırını geçer. | **İdeal modül:** `1.6 m` (yarım aks) veya `3.2 m` (tam aks); **mutlak üst sınır:** `<= 3.6 m` |

> **Sayısal Karşılaştırma:** `6.4 m × 6.4 m` iki katlı bir kare evde gerçek marangozluk kuralıyla (`3.2 m` tam aks + kapı söveleri + iç taşıyıcı dikme) yalnızca **`12–16` adet kesintisiz ana direk** gerekir; `96` adet gereksiz direk yerine her biri anlamlı yük taşıyan bu düğümler hem gerçekçiliği hem FPS inşasındaki tatmini katlar.

#### C. Oluk / Zıvana (*Sliding Groove & Tenon*) ve Diferansiyel Oturma (*Settling*)
- **Kayan Oluk (*Pièce-sur-Pièce en Coulisse*):** Dikey direklerin içe bakan yüzlerine balta/iskarpela ile `4–6 cm` (veya derin-sığ takma tekniğinde `11 cm / 6 cm`) derinliğinde düşey kanal (*key-dado / groove*) oyulur; yatay dolgu kütüklerinin uçlarına bu kanala girecek zıvana dilleri (*tenons*) yontulur.
- **Neden Sabit Çivi Yerine Oluk?** Ahşap boyuna lif yönünde neredeyse hiç çekmez (`~%0.1`), ancak enine lif yönünde kururken `%3–%5` büzülür. Dikey direk boyu sabit kalırken yatay kütük duvarı yıllar içinde aşağı oturur. Düşey oluk, yatay kütüklerin direğe asılı kalıp arada boşluk oluşturmadan aşağı kaymasına (*sliding settlement*) olanak tanır; kapı/pencere üstlerinde ise sıkışmayı önleyen oturma payı (*header settling gap*) bırakılır.
- **Kat Kirişleri (*Girders & Joists*) ve 2. Kat Döşeme Kalasları:**
  - Kesintisiz dikey direklerin kat kotunda (`~3.0–3.2 m`) açılan omuzlu yan zıvanalarına (*housed side mortise*) ana kat kirişleri (*girders*) oturtulup ahşap kavela (*peg*) ile kilitlenir.
  - Eurocode 5 / C24 yapısal yumuşak ağaç açıklık tablolarına göre `45 × 145 mm` kesitli döşeme kirişleri `400 mm` aralıkla **`3.05 m`**, `45 × 170 mm` kesitli kirişler `600 mm` aralıkla **`3.20 m`** net açıklığı güvenle geçer.
  - Döşeme kalasları (`~2.0 m – 3.2 m` boyunda) daima **iki komşu kiriş veya duvar üst başlığına tam mesnetlenecek** biçimde serilir; havada serbest ucu kalan konsol kalas ancak altında destek kirişi varsa mümkündür.

#### D. Gerçek Çatı İskeleti, `0.24 m × 0.045 m` Çatı Tahtaları ve L/T Vadi-Sırt Geometrisi
Gerçek bir ahşap çatı iskeleti, tek parça plastik/voksel levhalardan değil birbirine yük aktaran beş katmandan oluşur:
1. **Kalkan Duvarları (*Gable End Walls*):** Beşik çatının iki ucunda, çatı eğimine (`~30°–35°`, Stratocraft standardı `32°`) uygun olarak yukarı doğru kademeli daralan üçgen duvar kütükleri ve merkezde mahyayı taşıyan **kalkan babası (*king post*)**.
2. **Mahya Kirişi (*Ridge Beam*) ve Aşıklar (*Purlins*):**
   - Yapısal mahya kirişi (*structural ridge beam*) uçlarda kalkan babalarına ve geniş açıklıklarda ara dikmelere (*struts*) oturur; merteklerin üst uçlarını taşır.
   - Desteksiz mahya tahtası (*ridge board*) kullanıldığında ise merteklerin dış duvarları dışa itmesini ($H_{\text{thrust}} = \frac{W_{\text{roof}}}{2 \tan\theta}$) dengelemek için alt uçları birbirine bağlayan **gergi kirişleri (*ceiling joists / collar ties*)** zorunludur.
3. **Mertekler (*Rafters*):**
   - **Normal Mertekler (*Common Rafters*):** Dış duvar üst başlığından (kuş ağzı kertiği — *birdsmouth notch* ile oturarak) `90°` dik açıyla mahyaya çıkan ana eğik taşıyıcılar.
   - **Sırt Mertekleri (*Hip Rafters*):** Dış köşeden (kırma çatı veya L/T dış köşesi) mahyaya diyagonal uzanan, iki çatı eğiminin dışa bakan sırtını oluşturan derin kesitli mertekler.
   - **Vadi Mertekleri (*Valley Rafters*):** L, T, U veya H planlı birleşik evlerin **içbükey (*re-entrant*) köşesinde** iki çatı kanadının kesiştiği oluğu taşıyan, su ve kar yükü topladığı için çift/derin kesitli diyagonal mertekler.
   - **Kısa/Kırpık Mertekler (*Jack Rafters*):** Sırt merteğine oturan *Hip Jack*, vadi merteğinden mahyaya çıkan *Valley Jack* ve iki diyagonal arasında kalan *Cripple Jack* mertekleri.
4. **Çatı Tahtaları (*Sheathing Planks — `0.24 m × 0.045 m`*):**
   - Gerçek ahşap çatıda kaplama, devasa monolitik levhalar halinde değil, merteklere dik uzanan **standart genişlikte (`0.24 m` genişlik, `0.045 m` kalınlık)** tahtalarla sıra sıra çakılır.
   - Her tahtanın iki ucu mutlaka komşu mertek eksenlerine oturur (*bay-clamped*); ısıl/nem genleşmesi ve çakışma önlenmesi için tahta sıraları arasında ve mertek ek yerlerinde **`6–8 mm` derz boşluğu** bırakılır (Stratocraft kanonik `[F2]` standardı: `canonicalPlankW = 0.24 m`, `slopeRowPitch = 0.246 m`, `6–8 mm` derz).
   - Her mertek-tahta kesişiminde kenarlarda `~15 cm` (`6 inç`), ara merteklerde `~30 cm` (`12 inç`) aralıkla çivileme yapılır.
5. **Mahya Kapağı (*Ridge Cap Board*):** İki eğik yüzeyin tepe birleşimindeki derzi yağmurdan mühürleyen üst kapak tahtası.

---

### 1.2 Gerçek Hayatta Neyin Mümkün Olup Neyin Olmadığı?

```mermaid
flowchart LR
    A["2B Kat Planı Geometrisi"] --> B{"Köşe Açıları ve Modül?"}
    B -->|"90° Dikdörtgen / L / T / U / H\n(1.6m / 3.2m Izgara)"| C["Eş-Eğimli Düzlemsel Çatı\n45° Vadi & Sırt Mertekleri\n%100 Standart 0.24m Tahta"]
    B -->|"45° Düzenli Pah / Sekizgen\n(Eşit Kenar Simetrisi)"| D["Düzlemsel 22.5°/45° Kırma\nSabit Açı Kesimli Tahtalar\nSıfır Bükülme"]
    B -->|"Keyfi Yamuk Çokgen\n(Örn: 73°, 114°, Kaymış Köşe)"| E["YASAK / FİZİKSEL ÇÖKÜŞ\n• Bükülü (Non-Planar) Yüzey\n• 'Bastard' Bileşik Kesimler\n• Saçak Kotu Bozulması\n• Havada Kalan Kalkan Direkleri"]
```

**Düz kütük ve düz dikdörtgen `0.24 m × 0.045 m` tahtalarla rastgele yamuk açılı çokgenlerde neden düzlemsel çatı yapılamaz?**
1. **Bükülü Düzlem (*Twisted Plane / Hyperbolic Paraboloid*) Tuzağı:** Dört köşesi paralel olmayan bir yamukta (*trapezoid / skewed quad*) karşıt iki duvar arasındaki mesafe boyunca mahya sabit yükseklikte tutulursa, çatı eğimi duvar boyunca sürekli değişmek zorunda kalır. Bu yüzey artık düz bir Euclidean düzlemi değil, bükülmüş bir hiperbolik paraboloiddir. Rijit ahşap mertekler ve düz `0.24 m` kalaslar bükülmez; düz tahta döşendiğinde bir uçta havada boşluk, diğer uçta iç içe geçme (*interpenetration*) kaçınılmazdır.
2. **"Bastard" (Düzensiz) Sırt/Vadi Açıları ve Saçak Kırılması:** Eğim sabit tutulmaya çalışılırsa (Straight Skeleton yaklaşımı), bu kez komşu duvarların saçak kotları (*fascia line*) uyuşmaz, her kısa mertek (*jack rafter*) benzersiz bir 3B bileşik gönye açısı (*compound bevel & miter*) gerektirir ve üçgenleşen yüzlerde standart dikdörtgen tahtaların `%25–%40`'ı fireye gider.
3. **Sınırlayıcı Kutu (*AABB*) Mahya Hilesinin Çöküşü:** Basit oyun çözücüleri yamuk bir çokgene dikdörtgen AABB üzerinden mahya yerleştirdiğinde, kalkan direkleri eğik duvar hattının dışında (**havada**) kalır ve çatı kalasları duvar sınırından dışarı taşar (mevcut kodda gözlenen yamuk çatı + havada `1.5 m` direk hatasının doğrudan geometrik sebebi).

**Buna karşılık gerçek hayatta sıfır sapmayla inşa edilen formlar:**
- **90° Dikdörtgen ve Çok Odalı Birleşik Yapılar (`L`, `T`, `U`, `H`, Avlulu):** Tüm kanatlar aynı modüler ızgaraya (`1.6 m` yarım aks / `3.2 m` tam aks) ve **Eş-Eğim Kuralına (*Equal-Pitch Rule*, `32°`)** uyduğunda, iki dik kanadın kesiştiği her iç köşede vadi merteği (*valley rafter*) planda tam **`45°`** iz düşümle yükselir. Kanat genişlikleri eşitse mahyalar aynı kotta temizce birleşir; yan kanat darsa (*unequal span*), yan kanadın mahyası ana çatı eğimine temiz bir *T-valley* (üçgen oturma) ile saplanır. Tüm çatı yüzeyleri %100 düzlemseldir ve standart `0.24 m × 0.045 m` tahtalar vadi/sırt hattında temiz `45°` gönye kesimiyle sıfır boşlukla oturur.
- **45° Pahlı Köşeler ve Düzgün Sekizgenler:** Köşe açısı tam `135°` (45° pah) ve duvar ekseni modüler adımla hizalı olduğunda, tüm kırma (*hip*) yüzeyleri yine tam düzlemsel kalır ve standart kırma mertek geometrisiyle üretilir.

---

## 2. Rakip Oyunların Detaylı Mimari ve UX Analizi

İyi bir inşa sisteminin başarısı yalnızca mühendislik doğruluğundan değil, oyuncunun zihnindeki planı **en az sürtünmeyle (*zero friction*)** ekrana aktarabilmesinden gelir. Endüstrinin en başarılı 6 inşa sistemi iki ayrı aşamaya göre analiz edilmiştir: **İzometrik Planlama UX'i** (*V Rising*, *The Riftbreaker*, *Tiny Glade*) ve **Fiziksel İnşa / Yapısal Yük UX'i** (*Sons of the Forest*, *Valheim*, *Enshrouded*).

### 2.1 V Rising — İzometrik Modüler Izgara, Akıllı Kapalı Oda ve Otomatik Kesit (*Cutaway*)
* **Katı Izgara = Sıfır Boşluk ve Sıfır Eğrilik:** Tüm temel ve duvarlar tek tip kare ızgaraya kilitlenir; oyuncu köşe hizalama veya açı ayarı ile uğraşmaz. İki oda yan yana geldiğinde duvarlar kusursuz birleşir; iç bölmeler kapı kasası (*doorframe*) ile ayrılarak açık akış korunur.
* **Otomatik Kapalı Oda ve Akıllı Çatı Tespiti (*Enclosed Room Detection*):** Duvar halkası kapandığı ve taban hücreleri dolduğu anda oyun ek zahmet istemeden çatıyı otomatik olarak çözer ve oda sınırları değiştikçe çatıyı gerçek zamanlı yeniden hesaplar. Kapalı oda algısı aynı zamanda oynanış kuralına (*Confined Room* üretim bonusu / Stratocraft'ta kış soğuk izolasyonu ve şömine ısısı) doğrudan bağlanır.
* **Çok Katlı Otomatik Kesit (*Dynamic Cutaway / Occlusion Capping*):** İzometrik kamerada üst kat veya çatı asla oyuncunun çalışma alanını örtmez. Aktif kat seçildiğinde veya oyuncu/imleç iç mekana odaklandığında üstteki çatı ve kameraya bakan ön duvarlar otomatik şeffaflaşır ya da kesilir.
* **Stratocraft'a Çıkarım:** `[N]` Planlama modunda `PageUp / PageDown` ile aktif kat değiştirildiğinde, üst kat ve çatı otomatik olarak kesit/soluk moda alınmalı; kapalı oda çevresi oluştuğu anda döşeme ve L/T/U/H birleşimli çatı anında gerçek mertek + `0.24 m` tahta iskeletiyle çözülmelidir.

### 2.2 The Riftbreaker — İzometrik Sürükle-Bırak Hatlar ve Sarsıntı (*Jiggle*) Toleransı
* **Zemin Düzlemine Raycast + Kuantizasyon:** İzometrik kamera açısından ekran imleci engebeli araziye değil, plan referans düzlemine (veya ızgara taban kotuna) projekte edilerek kuantize edilir; böylece arazi eğimi yüzünden duvarlar kaymaz.
* **Sürükle-Bırak Duvar Hattı ve Alan Hayaletleri (*Holosigns*):** Tek tek direk/parça tıklamak yerine sol tuşa basılı tutup sürükleyerek bir seferde duvar hattı veya dikdörtgen alan önizlenir. Geçerli yerler mavi/yeşil, çakışan veya imkânsız yerler kırmızı geri bildirim verir; fare tuşu bırakıldığında onaylanır.
* **Sarsıntı (*Jiggle*) Toleransı ve Eksen Kilidi:** İzometrik sürüklemede küçük el titremeleri hattın bir kare sola/sağa sıçramasına yol açar. *The Riftbreaker* topluluk geri bildirimlerinden çıkan en iyi pratik: sürükleme sırasında belirli bir piksel/hücre histerezisi (*deadzone*) uygulamak ve duvar hattını baskın `X` veya `Z` eksenine (veya `Shift` ile 45° eksene) kilitlemektir.
* **Stratocraft'a Çıkarım:** `[1] Oda Sürükle` ve `[2] Duvar Hattı` araçlarında `1.6 m` modüler ızgara kuantizasyonu + histerezisli eksen kilidi + bırakınca anında 3B iskelet güncellemesi benimsenmelidir.

### 2.3 Sons of the Forest — Fiziksel Parça Yerleştirme, Dinamik Yuva ve Doğrusal-Olmayan İnşa
* **Çift Zihinsel Mod (*Preset Ghost* + *Freeform Contextual Ghost*):** Oyuncu ister komple bir hayalet plan (*blueprint*) yerleştirir, ister elindeki kütüğü mevcut yapılara yaklaştırdığında ortaya çıkan bağlamsal beyaz çizgiler/oklarla parça parça ekler.
* **Doğrusal-Olmayan Kurulum (*Non-Linear Any-Order Assembly*):** Oyuncuyu "önce tüm temelleri bitir, sonra tüm duvarları bitir" gibi yapay bir sıraya hapsetmez. Oyuncu bir köşedeki iki direği diktiği anda, diğer köşeler henüz boş olsa bile o iki direğin arasına yatay duvar kütüğü veya üst kiriş yuvası **anında açılır ve parlar**.
* **Elde Taşınan Malzemeye Göre Akıllı Yakalama (*Dynamic Snapping*):** Elde kütük varken yalnızca kütüğün oturabileceği yuvalar, elde kalas varken yalnızca döşeme/çatı tahtası yuvaları canlanır; parça yaklaştığında hizalama ve kesim otomatik sezilir.
* **Zayıf Yönü (Stratocraft'ın Üstünlüğü):** *Sons of the Forest*'ta direklere gerçek 3B oluk açılmaz ve kütükler direklerin içine geçebilir (*clipping*). Stratocraft, *Sons of the Forest*'ın doğrusal-olmayan akıcı kurulum hissini **gerçek temel çukuru + balta oluğu/zıvanası + sıfır iç içe geçme + çivileme** mühendisliğiyle birleştirecektir.

### 2.4 Valheim, Enshrouded ve Tiny Glade — Yük İletimi, Çatı Birleşimi ve Sezgisel Manipülasyon

| Oyun | Öne Çıkan Mimari / UX Gücü | Zayıf Yönü / Tuzak | Stratocraft İçin Karar |
| :--- | :--- | :--- | :--- |
| **Valheim** | Topraktan başlayan renk kodlu yapısal yük yolu (`Mavi/Temel -> Yeşil -> Sarı -> Kırmızı`); büyük açıklıklarda gerçekçi ara dikme ve kiriş zorunluluğu. | Çatı mertek/panel snap noktalarını yüksekten hizalamak zahmetli; bazen oyuncunun göremediği temas kopukluğu ani yıkıma yol açar. | Planlama anında **anlaşılır yük/açıklık uyarısı** (`>3.6 m` açıklıkta otomatik ara dikme ekleme) ve inşa anında `Ground -> Post -> Beam -> Roof` grafı korunur; sürpriz çökme yerine planda ön-doğrulama yapılır. |
| **Enshrouded** | Voksel ölçeğinde sürtünmesiz oda ekleme ve tek tıkla duvar/çatı bloğu yerleştirme/silme hızı. | Katı yapısal yük fiziği yoktur (havada yüzen yapılar oluşabilir); çatı blokları sabit prefab olduğu için birleşimler bloksu görünür. | Hızlı oda/duvar silme ve ekleme rahatlığı alınır; **havada yüzen yapı yasağı** ve **gerçek tekil `0.24 m` tahta çatı** kesinlikle korunur. |
| **Tiny Glade** | Bir duvar kenarını çekip uzattığınızda tüm çatı, sırt ve vadi geometrisinin anında ve sıfır hata mesajıyla akıcı biçimde yeniden şekillenmesi; tek hareketle silme/büyütme. | Tamamen kozmetik/fiziksizdir; gerçek kereste/kütük parçalarına ayrılmaz. | **Kenar çekerek ızgara adımıyla büyütme/küçültme** ve her hamlede çatının anında temiz yeniden çözülmesi (asla `Error Pause` veya bozuk geometri üretmeden) UX standardı olarak benimsenir. |

---

## 3. Açık Kaynak Projeler, Veri Yapıları ve Çekirdek Algoritmalar

Bu bölümde dört açık kaynak Unity/C# projesinin mimari katmanları incelenmekte; ardından Stratocraft için üç kritik algoritmanın (**Modüler Hücre-Kenar Çatı Çözücüsü**, **Reaktif İnşa Bağımlılık Grafı (DAG)** ve **Çift Giriş Tekil Tüketim Deseni**) tam mühendislik tasarımı verilmektedir.

### 3.1 Açık Kaynak Unity/C# Mimari Referansları

| Açık Kaynak Proje | Temel Sınıflar ve Katman Ayrımı | Mimari Prensip | Stratocraft İçin Doğrudan Ders |
| :--- | :--- | :--- | :--- |
| **`Syomus/ProceduralToolkit`** | `BuildingGenerator`, `IRoofPlanner` / `RoofPlanner`, `IRoofConstructor` / `ProceduralRoofConstructor`, `FacadePlanner`, `StraightSkeletonGenerator` (Tom Kelly 2014 tabanlı) | **Strateji Arayüzü Ayrımı:** Plan verisi (*Blueprint/Plan*), geometri çözücü (*Planner*) ve 3B örgü/parça üretici (*Constructor*) birbirinden tamamen ayrık arayüzlerle (`IRoofPlanner`, `IRoofConstructor`) çalışır. | **Katman ayrımını KABUL ET** (`GridPlanData -> RoofGrammarSolver -> TimberPieceEmitter`). Ancak `StraightSkeletonGenerator`'ı genel keyfi çokgenlerde ana çözücü olarak kullanmayı **REDDET** (yamuk çokgenlerde `0.24 m` ahşap kalas ve mertek hizalamasını bozar). |
| **`ShakhzodHD/BuildingPlacementGridSystem`** | `GridData` (saf C# veri katmanı), `PlacementSystem` (durum makinesi: *Placement / Removal / Idle*), `InputManager` (raycast + `OnClicked`/`OnExit` olayları) | **Görselden Bağımsız `GridData`:** Izgara doluluk kontrolü, çok hücreli alan çakışma testi ve ekleme/silme işlemleri MonoBehaviour veya sahne objelerinden bağımsız saf veri sözlüğü/dizisinde tutulur. | İzometrik planlayıcıdaki oda/duvar/açıklık durumunu `MonoBehaviour` kontrolcüsünden ayırıp saf C# **`ModularHouseGrid`** sınıfına taşı; böylece `.NET` birim testlerinde Unity olmadan %100 deterministik test edilir. |
| **`Consumedgrub2/UnityGridPrefabProcGenSystem`** | `ProcGenSystem/` (çekirdek kütüphane) ve `ProcGenTestProject/` (örnek sahne); `ProcGenGrid`, `RoomDefinition` (`ScriptableObject`), `ProcGenSolver`, kapı *post-process* | **Assembly / Paket İzolasyonu ve Komşuluk Kuralları:** Çekirdek üretici UI'dan tamamen ayrı bir derleme/klasörde durur; odalar arası ortak sınırlar (*shared boundary*) son işleme adımında otomatik kapı/geçit yuvasına dönüştürülür. | İki bitişik oda çizildiğinde ortak iç kenarın otomatik **iç bölme duvarı + geçiş kapısı** olarak çözümlenmesi kuralını ve `Stratocraft.Core` / `Stratocraft.Character` assembly ayrımını güçlendir. |
| **`nothingTVatYT/ProceduralStructures`** | `RoadMarker` yerleşim hattı, çok katlı katman birleştirici (*Floors -> Walls -> Internal Stairs -> Ceilings -> Roofs*) | **Tek Boru Hattı (*Unified Pipeline*):** Aynı yapısal üretici hem tekil bina hem de sokak/yerleşim bütünü üretir; katlar arası merdiven boşluğu plan verisinden türetilir. | Stratocraft'ın **Tek Sistem Anayasasını** (`[N]` Oyuncu Planı == `[F2]` Şablon == Köy/Kasaba Binaları) aynı `ModularHouseGrid -> TimberPieceEmitter` hattında birleştir; çok katlıda merdiven boşluğunu 2. kat döşemesinden otomatik oy. |

---

### 3.2 Modüler Hücre-Kenar (*Cell-Edge*) Çatı Bitmask Çözücüsü (`16/47-Case` + L/T Vadi-Sırt)

Keyfi çokgenlerde kırılan Straight Skeleton yerine, **modüler hücre ızgarası (`1.6 m × 1.6 m` alt-hücre veya `3.2 m × 3.2 m` oda hücresi)** üzerinde çalışan deterministik **Hücre-Kenar Çatı Grameri** sıfır taşmalı, %100 düzlemsel ahşap çatı üretir.

#### A. Neden 16-Case Yetmez, 47-Case (8-Komşu Blob) + Dikdörtgen Kanat Ayrıştırması Gerekir?
* **16-Case (4-Bit Ortogonal: K, D, G, B):** Sadece 4 ana yön komşusuna bakar. Düz kenarları (saçak/kalkan) bulur ama bir **L** veya **T** birleşiminin iç köşesinde diyagonal komşunun boş olduğunu göremediği için **vadi (*valley*)** ile **düz yüzey** arasındaki farkı ayırt edemez.
* **47-Case (8-Bit Blob Bitmask):** 4 ortogonal + 4 diyagonal komşuyu (`8 bit`, simetri indirgemesiyle `47` benzersiz topoloji) değerlendirir:

```text
  [KB (128)]  [K (1)]     [KD (2)]
  [B  (64)]   [Hücre]     [D  (4)]
  [GB (32)]   [G (16)]    [GD (8)]
```

* **Kritik Topoloji Kuralları:**
  1. **Dış Köşe (*Hip / Outer Corner*):** İki komşu ortogonal kenar boşsa (ör. `K=0` ve `B=0`, `G=1` ve `D=1`) -> Kırma çatıda `45°` **Sırt Merteği (*Hip Rafter*)** veya beşik çatıda saçak+kalkan köşesi.
  2. **İçbükey Re-Entrant Köşe (*Valley / Inner Corner* — L, T, U, H Birleşimi):** İki komşu ortogonal hücre dolu ama aralarındaki diyagonal boşsa (ör. `K=1, D=1` fakat `KD=0`) -> Bu köşeden içeriye doğru tam `45°` açıyla yükselen **Vadi Merteği (*Valley Rafter*)** zorunludur.
  3. **2-Hücre Mesafe ve Mesafe Dönüşümü (*Distance-to-Eave Height Field*):** Yalnızca 1-hücre bitmask'i `T` kavşaklarındaki farklı genişlikteki kanatların mahya yüksekliğini belirlemeye yetmez. Bunun yerine her dolu hücre köşesinin/merkezinin en yakın saçak kenarına olan ortogonal mesafesi $d(x, z)$ hesaplanır (basit $O(W \cdot H)$ *Manhattan / Chebyshev* 2-geçişli mesafe dönüşümü, **0-GC**):
     $$y_{\text{roof}}(x, z) = y_{\text{eave}} + d(x, z) \cdot \tan(\theta_{\text{pitch}}), \qquad \theta_{\text{pitch}} = 32^\circ$$

#### B. Düzlemsel Kanatlar Üzerinden Sıfır-Taşmalı Mertek ve `0.24 m` Tahta Üretimi
Bu yükseklik alanı $y_{\text{roof}}(x, z)$ matematiksel olarak **ortogonal Straight Skeleton'un (Eş-Eğimli Dikdörtgen Birleşimi)** tam karşılığıdır, fakat **hiçbir zaman yamuk/bükülü yüzey üretemez** çünkü tüm kenarlar `0° / 90°` (veya opsiyonel `45°` pah) eksenindedir:

```mermaid
flowchart TD
    S1["1. ModularHouseGrid\n(1.6m Hücre Matrisi: bool[] occupied)"] --> S2["2. 8-Komşu Bitmask + 2-Geçişli\nSaçak Mesafe Alanı d(x,z) (0-GC)"]
    S2 --> S3["3. Çatı Yüzey Bölgeleri (RoofFacets)\n• Her yüz sabit 32° düzlem (N/S/E/W + 45° Pah)\n• L/T iç köşelerinde tam 45° Vadi Hattı\n• Dış köşelerde Kalkan veya 45° Sırt Hattı"]
    S3 --> S4["4. Mertek Üretici (Rafter Emitter)\n• Common Rafter (<= 1.6m aks)\n• Hip & Valley Diagonal Rafters\n• Kırpılmış Jack Rafters (Vadi/Sırt hattında biter)"]
    S4 --> S5["5. Gerçek 0.24m × 0.045m Tahta Üretici\n• slopeRowPitch = 0.246m (+6mm sıra derzi)\n• ComputeClampedBayPlankInterval (+8mm aks derzi)\n• Vadi/Sırt hattında kesin sınır kırpma (0 taşma)"]
    S5 --> S6["6. Mahya Kapağı (RidgeCapBoard)\n& Kalkan Üçgen Kütükleri (Gable Logs)"]
```

- **Çakışma ve Taşma Garantisi:** Her `0.24 m × 0.045 m` çatı tahtası, bağlı olduğu düzlemsel `RoofFacet`'in saçak ekseni boyunca `slopeRowPitch = 0.246 m` adımla ilerler; her mertek aralığında (`bay`) tahta uzunluğu yalnızca iki komşu mertek (veya mertek ile 45° vadi/sırt kesişim noktası) arasına **kesin olarak kırpılır (`ComputeClampedBayPlankInterval`)**. Böylece `[F2]` şablon evi, köy/kasaba evleri ve oyuncunun çizdiği L/T/U/H çok odalı evlerin tamamı **birebir aynı `0.24 m` tahta ve `0.000 m` çakışma** standardını garantiler.

---

### 3.3 Reaktif İnşa Bağımlılık Grafı (*Directed Acyclic Graph — Kahn's Topological Frontier*)

Mevcut sabit 4-aşama kilidi (*"önce tüm 1. aşama bitsin, sonra 2. aşama açılsın"*), gerçek hayattaki şantiye akışıyla çelişir. Gerçekte bir marangoz 2 çukur kazıp 2 direk diktiğinde, diğer çukurları kazmadan da bu iki direğin arasına duvar kütüklerini dizmeye başlayabilir.

Bu davranışı **0-GC** ve **`O(deg)`** maliyetle sağlayan endüstri standardı veri yapısı, **CSR (*Compressed Sparse Row*) depolamalı Dinamik Kahn Topolojik Sınır (*Topological Frontier*) Grafıdır**.

#### A. Düğüm Bağımlılık Kuralları (Gerçek Hayat Fizik Zinciri)

| Yapı Düğümü (`NodeType`) | Zorunlu Ön Koşullar (`Prerequisites`) | Başlangıç `inDegree` | Ne Zaman `Ready` (Parlayan) Olur? |
| :--- | :--- | :---: | :--- |
| **`DigPit` (Temel Çukuru)** | Yok (Zemin kökü) | `0` | Plan onaylandığı anda (`T0`) tüm çukurlar **anında `Ready`**. |
| **`Post` (Ana Direk)** | Kendi `DigPit` düğümü | `1` | Yalnızca kendi çukuru kazıldığı anda (`1 -> 0`). |
| **`PostGroove` (Balta Oluğu / Zıvana)** | Bağlı `Post` düğümü | `1` | Direk dikildiği anda balta eldeyken parlar (veya kütük öncesi gereksinim). |
| **`WallLog[row=0]` (1. Sıra Duvar Kütüğü)** | Sol `Post` (ve oluğu) + Sağ `Post` (ve oluğu) | `2` | İki uç direğin ikisi de hazır olduğu anda (`2 -> 1 -> 0`). |
| **`WallLog[row=k]` (`k.` Sıra Duvar Kütüğü)** | Aynı aksın `WallLog[row=k-1]` alt kütüğü | `1` | Bir alt kütük oturtulduğu anda (`1 -> 0`). |
| **`GirderBeam` (Kat / Üst Kirişi)** | Destekleyen 2 (veya ara dikmeli 3) `Post` | `2..3` | Tüm taşıyıcı direkleri dikildiği anda (`inDegree -> 0`). |
| **`FloorPlank` (Döşeme Kalası)** | Altındaki Sol `GirderBeam` + Sağ `GirderBeam` | `2` | Her iki mesnet kirişi konduğu anda (`2 -> 0`). |
| **`RidgeBeam` (Mahya Kirişi)** | Kalkan babaları / destek direkleri | `2..k` | Mahya destekleri tamamlandığı anda. |
| **`Rafter` (Mertek)** | Alt `WallPlate/Beam` + Üst `RidgeBeam` (veya Vadi/Sırt Merteği) | `2` | Hem alt duvar başlığı hem üst mahya/vadi hazır olduğunda. |
| **`RoofPlank` (`0.24 m` Çatı Tahtası)** | Sol `Rafter` + Sağ `Rafter` (ve opsiyonel alt sıra tahta) | `2` | Kendi mertek aralığının iki merteği konduğu anda. |
| **`RidgeCap` (Mahya Kapağı)** | Karşılıklı en üst `RoofPlank` sıraları | `2` | Çatının tepe tahtaları tamamlandığında. |

#### B. `0-GC` CSR Veri Yapısı ve `O(deg)` Olay Akışı
Klasik `List<List<int>>` veya her kare tüm düğümleri tarayan `O(N²)` döngüler yerine, plan onaylandığında bir kez ayrılan (veya yeniden kullanılan önceden tahsisli havuzlu) **düz CSR dizileri** kullanılır:

```csharp
// 0-GC Statik/Havuzlu CSR Bağımlılık Grafı (kavramsal C# şeması)
public struct BuildDependencyDag
{
    public int NodeCount;
    // CSR: Düğüm u tamamlandığında etkilenen çocuklar: DependentIds[DepOffset[u] .. DepOffset[u+1])
    public int[] DepOffset;         // Uzunluk: NodeCount + 1
    public int[] DependentIds;      // Uzunluk: EdgeCount
    public byte[] InitialInDegree;  // Orijinal ön koşul sayısı (geri alma / doğrulama için)
    public byte[] CurrentInDegree;  // Kalan eksik ön koşul sayısı (0 => Ready!)
    public byte[] NodeState;        // 0 = Locked, 1 = Ready, 2 = Built

    // Hazır (Ready) düğümlerin O(1) ekleme/silme için Sparse-Set / Swap-Back listesi
    public int[] ReadyList;         // Sadece anlık parlayan düğüm ID'leri
    public int[] ReadyIndexOf;      // NodeId -> ReadyList indeksi (-1 ise listede yok)
    public int ReadyCount;
}
```

* **Bir Parça Yerleştirildiğinde (`OnNodeBuilt(int u)` — `O(deg(u))`, `0 B` GC):**
  1. `u` düğümü `ReadyList`'ten *swap-back* ile `O(1)`'de çıkarılır ve `NodeState[u] = Built` yapılır.
  2. Yalnızca `u`'nun çocukları (`DepOffset[u] .. DepOffset[u+1]`) gezilir:
     - Her çocuk `v` için `CurrentInDegree[v]--`.
     - Eğer `CurrentInDegree[v] == 0` ve `NodeState[v] == Locked` ise -> `NodeState[v] = Ready`, `ReadyList`'e `O(1)` eklenir!
* **Bir Parça Söküldüğünde veya Yıkıldığında (`OnNodeRemoved(int u)` — Simetrik Geri Sarma):**
  1. `NodeState[u] = (CurrentInDegree[u] == 0) ? Ready : Locked` (eğer `Ready` ise tekrar `ReadyList`'e döner).
  2. `u`'nun henüz inşa edilmemiş (`Locked`/`Ready`) tüm çocukları `v` için `CurrentInDegree[v]++`; `NodeState[v] == Ready` idiyse `ReadyList`'ten `O(1)` çıkarılıp tekrar `Locked` olur.
* **Elde Tutulan Alete Göre Vurgu ve Görsel Katmanlar:**
  - `ReadyList` halihazırda yalnızca inşaya hazır düğümleri (`~10–60` eleman) tuttuğu için, hologram çizicisi her kare `ReadyList` üzerinde dolaşır:
    - **Kilitli düğümler (`Locked`):** Soluk rehber (`alpha ~0.08`) — evin silüeti kaybolmaz.
    - **Hazır düğümler (`Ready`):** Parlak yarı-saydam + keskin kontur (`alpha ~0.30 / 0.90`).
    - **Alet Eşleşmesi (*Tool-Aware Pulse*):** Oyuncunun elindeki eşya `ToolKind` (`Shovel -> DigPit`, `Log -> Post/WallLog/Beam`, `Axe -> PostGroove`, `Plank -> FloorPlank/RoofPlank`) ile düğümün `RequiredTool` alanı eşleşiyorsa ekstra altın/nabız vurgusu uygulanır.

```mermaid
stateDiagram-v2
    [*] --> Locked : inDegree > 0\n(Soluk Silüet alpha ~0.08)
    [*] --> Ready : inDegree == 0\n(T0: Tüm DigPit Çukurları)
    Locked --> Ready : Ön Koşul Bitti\ninDegree 1 → 0\n(Anında Parlar + ReadyList O(1))
    Ready --> Built : Oyuncu Fiziksel\nParçayı Yerleştirdi\n(Çocuklara inDegree-- Yay)
    Ready --> Locked : Ön Koşul Söküldü\ninDegree 0 → 1\n(ReadyList'ten Çıkar)
    Built --> Ready : Parça Söküldü / Kırıldı\n(Çocuklara inDegree++ Yay)
```

---

### 3.4 Çift Giriş (*Dual Input*) Tekil Tüketim ve Kaynak Bastırma Deseni

Unity projelerinde `activeInputHandler: 2` (**Both** — Legacy `UnityEngine.Input` + `Unity.InputSystem`) aktifken hem gerçek fiziksel klavye/fare hem de otomasyon/MCP testleri (`Keyboard.current` / `Mouse.current` enjeksiyonu) desteklenmek istendiğinde, endüstride çok iyi bilinen **"Ardışık Kare Çift Tetikleme (*Frame `F` / `F+1` Double-Toggle*)"** hatası doğar:

#### A. Çakışmanın Anatomisi
1. **Kare `F` (`Update`):** Gerçek klavyeden `N` veya `F5` tuşuna basıldığında Legacy `UnityEngine.Input.GetKeyDown(KeyCode.N)` **`true`** döner -> Planlayıcı **açılır**.
2. **Aynı Fiziksel Basışın `InputSystem.onAfterUpdate` Kuyruğu:** `Unity.InputSystem` olay döngüsü aynı tuş basışını `Keyboard.current.nKey.wasPressedThisFrame == true` olarak yakalar ve bir sonraki kareye terfi ettirmek üzere `_pendingKeyDown[N] = true` bayrağına yazar.
3. **Kare `F+1` (`Update`):** Bekleyen kuyruk terfi eder (`_activeKeyDownFrame[N] = F+1`) -> `GetKeyDown(KeyCode.N)` **aynı fiziksel basış için ikinci kez `true` döner** -> Planlayıcı anında **kapanır** (ekranda 1 karelik titreme / *flicker*).

#### B. Endüstri Standardı Çözüm: Tekil Tüketim + Kaynak Bastırma (*Single-Event Edge-Coalescing Broker*)
1. **Kare İçi ve Kareler Arası Bastırma Penceresi (*Same-Press Coalescing*):**
   - `StratocraftDualInput` içinde her `KeyCode` (ve fare tuşu) için `int[] _lastLegacyDownFrame` ve `bool[] _legacyHeld` takip edilir.
   - **Kural 1 (Legacy Önceliği ve Pendings Temizliği):** Kare `F`'de `UnityEngine.Input.GetKeyDown(kc)` `true` döndüğünde, aynı anda `_pendingKeyDown[idx] = false` ve `_activeKeyDownFrame[idx] = -1` sıfırlanır ve `_lastLegacyDownFrame[idx] = F` kaydedilir.
   - **Kural 2 (Gecikmeli InputSystem Yankı Bastırma):** `PromotePendingForFrame()` çalışırken (Kare `F+1`), eğer `Time.frameCount - _lastLegacyDownFrame[idx] <= 1` **veya** `UnityEngine.Input.GetKey(kc)` zaten `true` iken `InputSystem` üzerinden gelen basış yeni bir fiziksel bırakma (`Up`) görmediyse, bu olay aynı donanım basışının yankısıdır ve **bastırılır (terfi ettirilmez)**!
   - **Kural 3 (Simüle Edilmiş Girişin Korunması):** Otomatik PlayTest / MCP yalnızca `InputSystem.QueueStateEvent` ile `Keyboard.current` enjekte ettiğinde Legacy `Input.GetKeyDown` ve `Input.GetKey` her zaman `false` kaldığından, simüle tuşlar bastırmaya takılmadan tam olarak **1 kare** tetiklenir.
2. **Tüketilebilir Kenar (*ConsumeKeyDown*):** Birden fazla kontrolcünün (ör. `Stage1InteractivePlayController` ve `Stage1TimberBlueprintPlannerController`) aynı karede `N`, `F5` veya `ESC` tuşunu iki kez işlemesini önlemek için, tuşu işleyen üst sistem `ConsumeKeyDown(KeyCode)` çağırarak o karenin geri kalanında diğer dinleyicileri susturur.
3. **Unity `PlayerInput` Notu:** İleride tamamen yeni Input System aksiyon haritalarına (`InputAction`) geçilirse, her callback başında `if (!context.performed) return;` kontrolü zorunludur (`Started` + `Performed` çift tetiklemesini önler).

---

## 4. Stratocraft İçin "Kabul Et / Uyarla / Reddet" Mimari Karar Matrisi

Aşağıdaki matris, araştırılan tüm gerçek dünya kurallarını, oyun UX pratiklerini ve açık kaynak algoritmaları doğrudan [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) için bağlayıcı mimari kararlara dönüştürür:

| # | Konu / Algoritma / UX Özelliği | Kaynak / Referans | Karar | Mühendislik Gerekçesi | `DOK4` Doğrudan Uygulama Hedefi |
| :-: | :--- | :--- | :---: | :--- | :--- |
| **1** | **Gerçek *Pièce-sur-Pièce* Düğüm Kuralı** (Köşe + Kavşak + Söve + `<= 3.6 m` ara dikme) | Timber Frame Eng. / *Pièce-sur-Pièce* | **KABUL ET** | `96` saçma direk üretimini ortadan kaldırır; her direk gerçek düşey ve yanal yük taşır, parça sayısını gerçekçi `12–24` direk bandına çeker. | `ModularHouseGrid` + `PostAndFillLogCabinEmitter` direk yerleştirme kuralı (`1.6 m / 3.2 m` aks, `MaxSpan = 3.6 m`). |
| **2** | **Keyfi Açılı Yamuk Çokgenler & Genel *Straight Skeleton* Çatısı** | `Syomus/ProceduralToolkit` (*StraightSkeleton*), Serbest Köşe Sürükleme | **REDDET** | Düz kütük + `0.24 m` düz kalasla yamuk açılarda düzlemsel çatı yapılamaz; bükülü yüzler, havada kalkan direkleri ve `aspect ratio drift` hataları doğurur. | Serbest yamuk vertex sürüklemesini ve AABB yamuk çatı hilesini kaldır; yalnızca `90°` dikdörtgen/L/T/U/H ve opsiyonel `45°` düzenli pah destekle. |
| **3** | **`47-Case` (8-Komşu) + Saçak Mesafe Alanlı Modüler Çatı Çözücüsü** | 8-Bit Blob Autotiling + Eş-Eğimli (`32°`) Vadi/Sırt Marangozluğu | **UYARLA** | L, T, U, H çok odalı birleşimlerde tam `45°` vadi/sırt mertekleri ve %100 düzlemsel yüzeyler verir; `0-GC` düz dizilerle çalışır. | Yeni `ModularRoofGrammarSolver` sınıfı (`Stratocraft.Core` / saf C#); `[N]` planı, `[F2]` şablonu ve yerleşim spawner'ı ortak kullanır. |
| **4** | **Gerçek `0.24 m × 0.045 m` Mertek-Arası Kırpılmış Çatı Tahtaları** | Gerçek Çatı Kaplaması + Stratocraft `[F2]` `ComputeClampedBayPlankInterval` | **KABUL ET** | `0.484 m` dev kutu levhalar yerine her mertek aralığına `6–8 mm` derzle oturan gerçek tekil tahtalar ve `RidgeCapBoard` sağlar (`maxOverlap = 0.000 m`). | `PostAndFillLogCabinEmitter` içindeki `2x` geniş çatı kutusunu kaldırıp `0.24 m × 0.045 m` (`slopeRowPitch = 0.246 m`) tahta emisyonuna geçir. |
| **5** | **İzometrik Oda Sürükle + Duvar Hattı + Otomatik Kat Kesiti (*Cutaway*)** | *V Rising*, *The Riftbreaker*, *Tiny Glade* | **UYARLA** | Oyuncunun sıfır sürtünmeyle tek/çok odalı ev çizmesini, kenar çekip `1.6 m` adımla büyütmesini (hata/donma olmadan) ve üst katları kesit olarak görmesini sağlar. | `[N]` Planlayıcı araç çubuğunu `[1] Oda Sürükle`, `[2] Duvar Hattı`, `[3] Kapı/Pencere/Merdiven`, `[4] Hazır Başlangıç` + `PageUp/PageDown` otomatik kat kesitiyle yenile. |
| **6** | **Katı 4-Aşama İnşa Kilidi (`Oto(A1) -> A2 -> A3 -> A4`)** | Eski Stratocraft Planlayıcı | **REDDET** | Oyuncuyu tüm çukurları bitirmeden ilk direği dikmekten veya iki direk arasına duvar koymaktan alıkoyar; gerçek şantiye akışına aykırıdır. | Sabit aşama filtresini sök; yerine düğüm bazlı reaktif bağımlılık grafı koy. |
| **7** | **CSR Depolamalı Reaktif İnşa Bağımlılık Grafı (Kahn *Topological Frontier*)** | *Sons of the Forest* Non-Linear Assembly + Zero-Alloc Kahn DAG | **KABUL ET** | 2 çukur kazıldığında yalnızca o 2 direği, o 2 direk dikildiğinde yalnızca aralarındaki 1. sıra duvar kütüğünü ve kirişi `O(deg)` / `0-GC` ile anında parlatır; mevcut kazma/hizalama/oluk/çivileme yardımcılarıyla tam uyumludur. | Yeni `TimberBuildDependencyDag` sınıfı (`DepOffset[]`, `DependentIds[]`, `CurrentInDegree[]`, `ReadyList[]`) + alet-duyarlı (`Shovel/Log/Axe/Plank`) hologram vurgusu. |
| **8** | **Görselden Ayrık Saf C# `GridData` ve Strateji Katmanları** | `ShakhzodHD/BuildingPlacementGridSystem`, `Syomus/ProceduralToolkit`, `Consumedgrub2` | **KABUL ET** | Plan verisi, çatı çözücüsü, DAG durumu ve Unity hologram çizicisini ayırır; `.NET` birim testlerinde %100 deterministik doğrulama ve `0 B` GC sağlar. | `ModularHouseGrid` (Veri) -> `ModularRoofGrammarSolver` + `PostAndFillLogCabinEmitter` (Çözücü) -> `TimberBuildDependencyDag` (İnşa Grafı) -> `Stage1TimberBlueprintPlannerController` (UI/Hologram). |
| **9** | **Tekil Tüketimli & Kaynak Bastırmalı Çift Giriş Köprüsü** | Unity `activeInputHandler: 2` *Same-Press Edge-Coalescing* Deseni | **KABUL ET** | Gerçek klavyede `N` / `F5` tuşlarının `F` ve `F+1` karelerinde çift tetiklenip planlayıcıyı anında kapatmasını kesin olarak çözer; MCP/InputSystem testlerini bozmaz. | `StratocraftDualInput.cs` içine `_lastLegacyDownFrame` yankı bastırma + `ConsumeKeyDown` ekle; `N`/`F5` regresyon kontrat testi yaz. |
| **10** | **Planlama Anında Yük/Açıklık Ön-Doğrulaması & Asla `Error Pause` Atmama Kuralı** | *Valheim* Yük Yolu + *Tiny Glade* Kesintisiz Geri Bildirim | **UYARLA** | Açıklık `> 3.6 m` olduğunda oyuncuyu ceza/çökme ile durdurmak yerine otomatik ara dikme ekler veya net Türkçe uyarı gösterir; `Debug.LogError` ile Unity Editor'ı asla dondurmaz. | `ScaleUniformFromCornerDrag` içindeki `Debug.LogError` kalıntısını kaldır; `TimberBlueprintStructuralAnalyzer` ile kesintisiz canlı `SAĞLAM / UYARI` geri bildirimi ver. |

---

## 5. Kaynakça ve Doğrulanmış Referanslar

1. **Gerçek Hayat Ahşap & Kütük Yapı Mühendisliği:**
   - *Pièce-sur-Pièce* (Post-and-Fill / *en coulisse*) geleneksel ve modern mühendislik ilkeleri: dikey direk yük yoğunlaşması, kayan kanal (*key-dado / sliding groove*) ve `%3–%5` enine ahşap oturma (*differential settlement*) toleransları (*Parks Canada / Traditional Timber Framing & Log Construction Engineering*).
   - *Post-Frame / Pole Barn Foundation Standards*: don hattı altı kazık gömme derinlikleri (`0.50–1.20 m`), kırma taş drenaj yastıklaması (*gravel capillary break*) ve taban yastığı (*footing pad*).
   - *Eurocode 5 / C24 Metric Timber Floor Joist Span Tables*: `400 mm` ve `600 mm` aks aralıklarında `2.0 m – 3.2 m` döşeme kirişi taşıma kesitleri (`45 × 145 mm` – `45 × 195 mm`).
   - *Roof Framing Geometry (ThisIsCarpentry / Traditional Stick Framing)*: *Common*, *Hip*, *Valley* ve *Jack* mertek geometrisi, L/T çatı kesişimlerinde **Eş-Eğim Kuralı (*Equal-Pitch Rule*)**, `45°` plan iz düşümü, aşık (*purlin*) destekleri ve tahta kaplama genleşme derzi (`1/8"–5/16"`, `3–8 mm`).
   - *Straight Skeleton vs. Constructible Timber Carpentry*: Tom Kelly (2014), *"Unwritten Procedural Modeling with the Straight Skeleton"*; eğik/non-orthogonal çokgenlerde bükülü yüzler (*hyperbolic paraboloid*), *bastard hip/valley* bileşik kesim sorunları ve dikdörtgen kaplama tahtalarında `%25–%40` fire analizi.
2. **Oyun Endüstrisi Referans Analizleri:**
   - *V Rising* (Stunlock Studios): modüler kare ızgara, otomatik kapalı oda ve çatı algılaması (*Enclosed Room / Confined Room*), dinamik çok katlı kamera kesiti (*Cutaway*).
   - *The Riftbreaker* (EXOR Studios): izometrik zemin düzlemi raycast + ızgara kuantizasyonu, sürükle-bırak duvar hattı (*holosign*) ve sarsıntı (*jiggle*) toleransı.
   - *Sons of the Forest* (Endnight Games): hibrit hayalet rehber (*preset* + *freeform contextual ghost*), dinamik parça yakalama ve doğrusal-olmayan kurulum (*non-linear assembly*).
   - *Valheim* (Iron Gate Studio), *Enshrouded* (Keen Games) ve *Tiny Glade* (Pounce Light): topraktan yukarı yapısal yük iletimi, voksel ekleme/silme hızı ve sıfır-sürtünmeli canlı prosedürel çatı adaptasyonu.
3. **Açık Kaynak Projeler ve Bilgisayar Bilimi Algoritmaları:**
   - `Syomus/ProceduralToolkit` (GitHub): `BuildingGenerator`, `IRoofPlanner`, `ProceduralRoofConstructor`, `StraightSkeletonGenerator`.
   - `ShakhzodHD/BuildingPlacementGridSystem` (GitHub): `GridData`, `PlacementSystem`, `InputManager` ayrık ızgara mimarisi.
   - `Consumedgrub2/UnityGridPrefabProcGenSystem` (GitHub): `ProcGenSystem` / `ProcGenTestProject` paket izolasyonu, oda soket kuralları ve kapı *post-process* aşaması.
   - `nothingTVatYT/ProceduralStructures` (GitHub): katmanlı çok katlı bina + yerleşim/sokak prosedürel birleştiricisi.
   - *47-Tile (8-Bit Blob) Autotiling & Orthogonal Distance-Field Roof Grammars*: 8-komşu bitmask topoloji indirgemesi ve L/T iç köşe vadi çözümü.
   - *Kahn's Topological Sort (1962) with Compressed Sparse Row (CSR) Zero-Allocation Buffers*: oyun motorlarında `O(deg)` reaktif bağımlılık grafı değerlendirmesi.
   - *Unity Dual Input (`activeInputHandler: 2`) Frame-Deduplication & Event Phase Guards*: Legacy `Input` ve `Unity.InputSystem` (`Keyboard.current` / `InputSystem.onAfterUpdate`) eşzamanlı kullanımında tekil tüketim deseni.
