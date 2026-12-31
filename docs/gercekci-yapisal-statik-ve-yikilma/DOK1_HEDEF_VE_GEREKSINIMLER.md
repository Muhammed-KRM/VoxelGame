# DOK1 — Hedef ve Gereksinimler: Gerçekçi Yapısal Statik, Zemin Geri Dolgusu ve Yıkılma Sistemi

> **Doküman Seti Gezinme:** **[DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)** | [DOK2: Mevcut Kod Debug & Akış](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Yönetici Özeti ve Vizyon

Stratocraft dünyasında bir bina yalnızca üst üste dizilmiş görsel bloklar değildir; yerçekimine, rüzgâra, patlamalara ve balyoz darbelerine karşı kendi ağırlığını temele kadar kesintisiz biçimde taşıması gereken fiziksel bir yapıdır. Oyuncularımız bir betonarme evin zemin kattaki ön kolonlarını ve duvarlarını yıktığında, üstteki iki katın havada asılı kalmasını değil, tıpkı gerçek hayatta olduğu gibi ön cephenin çatlayarak, eğilerek ve arka taşıyıcıları da zorlayarak aşağı çökmesini bekler. Aynı şekilde, temeli kazılmış bir ev bittiğinde etrafında açık bir hendek kalmamalı; şömine bacası daha kimse dokunmadan 32 derece yana yatmış halde çatıya saplanmamalı; arazi düzlenirken veya TNT patlatılırken arka planda havada asılı kalmış toprak, kaya veya yaprak küpleri görünmemelidir.

Bu doküman, Stratocraft için **"Oyunda Hiçbir Şey Uçamaz"** fizik anayasasını, canlı testlerde tespit edilen 3 kritik saha hatası ile havada asılı voxel sorununun kesin kabul kriterlerini, her mekanik için 5N1K gerçekçilik karar tablolarını, 5 yapı ekolünün malzeme yasalarını ve performans bütçelerini tanımlar.

---

## 2. "Oyunda Hiçbir Şey Uçamaz" Fizik Anayasası

Aşağıdaki 5 temel ilke, Stratocraft'taki tüm yapı, mobilya/donatı ve arazi mekaniklerinin değişmez anayasasıdır:

1. **Kesintisiz Yük Yolu İlkesi:** Dünyadaki her sabit yapı elemanı, kendi ağırlığını ve üzerinde taşıdığı tüm üst yükleri (üst katlar, mobilyalar, kar/afet yükleri) kesintisiz bir taşıyıcı zincir üzerinden gerçek, dolu ve kazılmamış arazi zeminine (veya anakayaya) aktarmak zorundadır. Altı boşalan hiçbir parça havada asılı kalamaz.
2. **Gerçek Kuvvet ve Moment Dengesi İlkesi ($\sum \vec{F} = 0$, $\sum \vec{M} = 0$):** Bir parçanın ayakta durması için yalnızca bir yere "dokunması" yetmez. Taşıyıcı elemanların eksenel basınç/çekme, kesme, eğilme momenti ve burulma gerilmeleri o malzemenin gerçek mühendislik sınırları içinde kalmalıdır. Tek bir tuğla koca bir betonarme kirişi tutamaz; 3.40 metrelik desteksiz bir betonarme döşeme arka kolonlara tutunup havada asılı kalamaz.
3. **Kısmi ve Kademeli Yıkılma İlkesi:** Bir yapının yalnızca bir köşesi veya ön cephesi zayıflatıldığında, binanın tamamı tek parça halinde devrilmek zorunda değildir; aşırı zorlanan kesitlerde önce çatlak ve ses uyarısı oluşur, ardından ilgili kiriş/döşeme/kolon mafsallaşarak kırılır ve kopan kısım kendi dinamik ağırlığıyla aşağı düşerek altındaki parçalara darbe uygular.
4. **Sıfır Hayalet Donatı ve Temiz Zemin İlkesi:** Şömine, baca, merdiven ve tesisat elemanları yapı iskeletinin içinden hayalet gibi geçemez; bağlı oldukları döşeme ve çatıya fiziksel ankrajlarla tutunur, altlarındaki destek giderse gerçek çarpışma ile düşerler. Temel çukurları yapı tamamlandığında açık hendek bırakmaz.
5. **Sıfır Uçan Arazi Parçası İlkesi:** Şantiye düzleme, temel kazısı, el kazması veya TNT patlaması sonrasında anakaradan kopan hiçbir toprak, kaya, maden veya ağaç/yaprak kümesi havada asılı kalamaz; ya enkaz olarak aşağı düşer ya da temizlenir.

---

## 3. Canlı Saha Hataları ve Kesin Kabul Kriterleri

Canlı Unity 6 PlayMode testlerinde ekran görüntüleriyle tespit edilen 4 ana sorunun hedef kabul kriterleri aşağıdadır:

| Hata Kodu | Gözlenen Canlı Hata | Hedef Beklenen Davranış (Kabul Kriteri) |
| :--- | :--- | :--- |
| **HATA-1 (Baca)** | Betonarme ev doğduğunda (daha kimse dokunmadan) taş şömine bacası `32°` yana yatmış şekilde çatının içinden geçip dışarı saplanmış halde donup kalıyor. | Şömine ve bacası yapı doğduğu andan itibaren tam dik (`0°` eğim) durur; taban döşemesine ankrajlı, kat/çatı geçişinde gerçek baca boşluğuna (yaka/bilezik) bağlıdır. Altı veya yan taşıyıcıları yıkılmadan asla devrilmez; yıkılırsa duvar/çatı çarpışmasıyla gerçekçi düşer. |
| **HATA-2 (Temel Backfill)** | Ev inşa edildiğinde (`[F2]` Anında Spawn, `[F2]` Canlı İnşa veya Oyuncu FPS) bina çevresinde `-1.60 m` derinliğinde ve `0.35 m` genişliğinde açık kazı hendeği kalıyor; oyuncu ve eşyalar çukura düşüyor. | Temel perdesi ve subasman tamamlandığında, bina çevresindeki açık hendek otomatik olarak sıkıştırılmış zemin toprağı ile doğal arazi kotuna geri doldurulur (`0` açık hendek, subasman altı boşluksuz). Oyuncu FPS inşasında da temel perdesi bitince hendek kapatılır (veya tek adım geri dolgu ile tamamlanır). |
| **HATA-3 (Uçan Ön Cephe / Konsol)** | 2 katlı betonarme evin zemin kattaki ön kolonları ve ön duvarları yıkıldığında, üstteki 2 katın ön cephesi (3.40 m desteksiz konsol, kolonlar ve çatı dahil) havada asılı kalıyor. | Zemin ön kolonları ve duvarları kırıldığında, 1. kat döşemesi ve ön kirişleri `3.40 m` desteksiz konsol + üst kat ağırlığını taşıyamaz; `0.5–1.5 sn` içinde çatlama/ses uyarısıyla kırılarak üst 2 katın ön cephesiyle birlikte aşağı çöker. Arka taraf ancak kendi `P-M-V` kesit kapasitesi yeterliyse ayakta kalır; yetmiyorsa domino etkisiyle o da yıkılır. |
| **HATA-4 (Yüzen Voxel Parçaları)** | Şantiye düzleme, temel kazısı veya TNT patlaması sonrası arka planda havada asılı tekil toprak, kaya ve ağaç/yaprak vokselleri kalıyor. | Herhangi bir kazı, düzleme veya patlama sonrasında anakaraya bağlantısı kopan tüm voxel adaları anında tespit edilir; küçük parçalar (`<= 16` voxel) temizlenir/enkaza dönüşür, büyük kütleler düşen kaya/toprak kümesi olarak aşağı iner. Arka planda `0` yüzen voxel kalır. |

---

## 4. 5N1K Gerçekçilik ve UX Karar Tabloları

> **Tasarım Kuralı:** Aşağıdaki tablolar doğrudan oyuncunun yaşayacağı gerçek hayat deneyimini tanımlar; teknik uygulama detayları [DOK4](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) dokümanındadır.

### 4.1 Mekanik 1: Taşıyıcı Sistem, Konsol ve Kısmi Çökme (3B Statik Denge)

- **Ne:** Tüm yapı elemanlarının (kolon, kiriş, döşeme, duvar, çatı) ağırlık, eğilme, kesme ve burkulma dengesinin gerçek mühendislik kurallarıyla hesaplanması.
- **Neden:** Binaların havada asılı kalmasını bitirmek, stratejik yıkım (kuşatma, balyoz, TNT) ve gerçekçi mimari tasarım hissi vermek.
- **Ne Zaman:** Yalnızca yapıya bir parça eklendiğinde, kırıldığında, hasar aldığında, altındaki toprak kazıldığında veya kalıp söküldüğünde (sakin duran yapılarda sıfır işlem).
- **Nerede:** Oyundaki tüm yapı adalarında (5 yapı ekolünün tamamı).
- **Nasıl:** Yapıdaki yükler ve momentler bir bütün olarak çözülür; dayanım sınırını aşan ilk kesitler uyarıyla çatlar, kırılır ve kalan yapı yeni dengeye göre tekrar kontrol edilir.
- **Kim:** Oyuncu (inşa/yıkım), kuşatma silahları/TNT, yaratıklar/bosslar ve afetler.

| Neler Yapılabilir? (İzin Verilen Gerçekçi Davranışlar) | Neler Yapılamaz? (Yasaklanan Gerçekdışı Davranışlar) |
| :--- | :--- |
| Betonarme veya çelik bir balkonu, arkada sağlam kolon ve kirişlere ankrajlı olmak şartıyla mühendislik sınırına kadar (betonarmede `~1.4–1.8 m`, çelikte `~2.4 m`) konsol olarak uzatabilirsiniz. | Zemin kattaki tüm ön kolonları yıktıktan sonra üstteki 2 katı `3.4 m` boyunca havada asılı tutamazsınız. |
| Geniş bir odada ara bölme (taşıyıcı olmayan) bir tuğla duvarı yıktığınızda, yükü taşıyan betonarme/çelik kolonlar sağlamsa bina ayakta kalmaya devam eder. | Tek bir tuğlanın veya ince bir ahşap çıtanın üzerine koca bir betonarme kirişi ya da üst katı oturtamazsınız. |
| Bir köşe kolonunu balyozla zayıflattığınızda, o köşede önce çatlak sesi ve görsel çatlak uyarısı görürsünüz; tam kırıldığında yalnızca o köşe ve üzerindeki desteklenmeyen cephe çöker. | Üst kattaki bir döşeme veya kiriş, kendisinden aşağıdaki bir kolonu yukarıdan "ip gibi asarak" havada tutamaz. |
| Yıkılan üst kat parçaları aşağı düşerken alt kattaki döşemelere veya zayıf duvarlara çarparak domino etkisiyle ikincil kırılmalar oluşturabilir. | Temeli tamamen kazılmış bir bina, altındaki tek bir köşe çıkıntısına veya yan duvar sürtünmesine tutunarak havada donup kalamaz. |
| Sağlam bırakılmış arka çekirdek (örneğin arka 4 kolon ve kirişleri), ön cephe koptuktan sonra kendi yükünü güvenle taşıyabiliyorsa yarı-yıkık harabe halinde ayakta kalabilir. | Bir elemanın ağırlığının yarısının hesaptan "buharlaşması" nedeniyle aşırı ince ve uzun kolonlar sınırsız kat taşıyamaz. |

### 4.2 Mekanik 2: Temel Kazısı ve Otomatik Toprak Geri Dolgusu (Backfill)

- **Ne:** Bina temeli için açılan çukurun, temel perdesi ve subasman tamamlandıktan sonra dış çevresinin tekrar doğal toprakla doldurulup sıkıştırılması.
- **Neden:** Gerçek inşaatta temel çukuru çalışma payı için binadan biraz geniş kazılır, beton dökülüp su yalıtımı/perde bitince çevre hendek tekrar toprakla kapatılır; açık bırakılmaz.
- **Ne Zaman:**
  - `[F2]` Anında Ev Kurulumunda: Temel aşaması tamamlanır tamamlanmaz otomatik.
  - `[F2]` Canlı Adım-Adım İnşada: Temel perdesi ve subasman kalıpları söküldüğü aşamada görünür biçimde.
  - Oyuncu FPS İnşasında: Oyuncu temel perdesini kapatıp subasmanı tamamladığında (veya kürekle/dolgu onayıyla) çevre hendek doldurulur.
- **Nerede:** Temel çukurunun kazıldığı çevre şeridi (bina dış yüzeyi ile kazı sınırı arasındaki `0.35 m` hendek ve subasman altı boşluk).
- **Nasıl:** Kazı sırasında kaydedilen yerel doğal zemin malzemesi (toprak/çim/kum) yalnızca boş hava kalan hendek alanına geri yazılır; temel betonuna, bodrum içine veya kapı eşiğine taşmaz.
- **Kim:** İnşaat boru hattı (otomatik) ve oyuncu (FPS inşa / kürek).

| Neler Yapılabilir? (İzin Verilen Gerçekçi Davranışlar) | Neler Yapılamaz? (Yasaklanan Gerçekdışı Davranışlar) |
| :--- | :--- |
| Temel kazısı aşamasında işçi/oyuncu rahat çalışabilsin diye temel çevresinde `0.35 m` çalışma hendeği geçici olarak açık kalır. | İnşaatı bitmiş bir evin etrafında `-1.60 m` derinliğinde açık hendek ve ölüm tuzağı çukur bırakılamaz. |
| Temel perdesi ve subasman bittiğinde çevre hendek çevredeki doğal zemin rengine ve dokusuna uygun toprakla pürüzsüzce kapanır. | Geri dolgu toprağı temel betonunun, kapı girişinin, bodrum katının veya evin iç odalarının içine taşamaz. |
| Oyuncu isterse sonradan kürek veya kazmayla doldurulmuş bu toprağı yeniden kazıp temele ulaşabilir (örneğin kuşatma sırasında temel altını oymak için). | Geri dolgu toprağı "kırılmaz anakaya" haline gelemez; normal toprak gibi kazılabilir olmalıdır. |
| Subasman altındaki temel boşluğu dolu ve destekli olduğu için zemin kat döşemesi ve üzerindeki şömine/mobilyalar sarsılmadan oturur. | Subasman altı boş kalıp `0.25 sn` sonra zemin ankrajının kopmasına ve ev içi eşyaların düşmesine yol açamaz. |

### 4.3 Mekanik 3: Şömine ve Baca Ankrajı ile Çatı Geçişi

- **Ne:** Şömine ve dikey baca şaftının gerçek bir yapısal eleman gibi zemine oturması, kat ve çatı döşemelerinden tanımlı baca boşluğu ile geçmesi ve yanal ankrajlarla sabitlenmesi.
- **Neden:** Bacanın dokunulmadan yana yatmasını önlemek, duman ve yangın estetiğini gerçek mimariye oturtmak, yıkım sırasında gerçekçi devrilme sağlamak.
- **Ne Zaman:** Ev içi donatıların kurulduğu aşamada ve her yapısal değişiklik anında.
- **Nerede:** Şömine tabanı (zemin kat), ara kat geçişi ve çatı baca çıkışı.
- **Nasıl:** Baca şaftı çatı ve döşeme plakalarında uygun bir boşluk (veya yaka bileziği) ile hizalanır; tabanı sağlam zemine/subasmana, gövdesi ise yan duvara ve çatı yakasına bağlanır.
- **Kim:** Ev plan üreticisi, donatı sistemi ve yapısal çözücü.

| Neler Yapılabilir? (İzin Verilen Gerçekçi Davranışlar) | Neler Yapılamaz? (Yasaklanan Gerçekdışı Davranışlar) |
| :--- | :--- |
| Şömine ve baca ev kurulduğunda tam dik (`0°`) ve sarsılmaz şekilde yerine oturur; baca tepesi çatıdan temiz bir yaka ile dışarı çıkar. | Ev doğar doğmaz şömine `6 cm` yükseklik farkı yüzünden devrilme moduna geçip `32°` yana yatmış halde donup kalamaz. |
| Oyuncu şöminenin altındaki döşemeyi ve yanındaki taşıyıcı duvarı yıkarsa, bağlantısı kopan baca gerçekçi şekilde kırılıp enkaz olarak düşer. | Baca şaftı betonarme döşeme ve çatı plakalarının içinden hiç boşluk yokmuş gibi hayalet olarak geçemez. |
| Düşen veya devrilen bir şömine parçası duvarlara ve zemine çarparak durur; havada veya duvarın içinde çapraz saplanmış halde kilitlenmez. | `7.5 m` yüksekliğindeki taş bacanın çarpışma kutusu `1.9 m` gibi kısa varsayılıp devrilme fiziği bozulamaz. |

### 4.4 Mekanik 4: Arazi Kazısı, TNT ve Yüzen Voxel Temizliği

- **Ne:** Şantiye düzleme, temel kazısı ve TNT patlamaları sonrasında ana araziyle bağlantısı kesilen tüm havadaki voxel parçalarının otomatik tespiti ve temizlenmesi/düşürülmesi.
- **Neden:** Gökyüzünde asılı kalmış tekil toprak blokları, kesilmiş ağaç yaprakları ve havada duran kaya kabukları oyunun gerçekçilik hissini anında bozar.
- **Ne Zaman:** Her şantiye düzleme, temel kazısı, el kazısı ve TNT patlaması işleminin hemen ardından.
- **Nerede:** Değişikliğe uğrayan arazi bölgesi ve çevresindeki komşu sınır kuşağı.
- **Nasıl:** Kazı yapılan bölgenin çevresinde bağlantılı bileşen taraması yapılır; ana zeminle bağı kopan küçük artıklar temizlenir/enkaza dönüşür, büyük kopuk kütleler düşen kaya/toprak kümesi olarak aşağı iner.
- **Kim:** Arazi düzleme aracı, temel kazı sistemi, TNT patlama sistemi ve yapısal çökme köprüsü.

| Neler Yapılabilir? (İzin Verilen Gerçekçi Davranışlar) | Neler Yapılamaz? (Yasaklanan Gerçekdışı Davranışlar) |
| :--- | :--- |
| Şantiye düzleme aracı bir tepeyi tıraşladığında, kenarda kalan ağaçların gövdesi kesilirse dalları ve yaprakları da tamamen temizlenir veya devrilir. | Şantiye kenarında gövdesi silinmiş ağaçların yaprakları gökyüzünde yeşil bulut gibi asılı kalamaz. |
| TNT ile bir yamacı patlattığınızda, üstte altı tamamen oyulan ince kaya veya toprak kabuğu kraterin içine çöker. | Patlama kraterinin üstünde havada süzülen tekil toprak veya taş küpleri kalamaz. |
| Doğal derin mağaraların kalın kaya tavanları, dört yandan ana kayaya bağlı olduğu sürece kendi kendine çökmeden güvenle ayakta kalır. | Kazı alanının dışındaki kopuk vokseller yapay bir "gökyüzü anakayası" etiketiyle sonsuza kadar havada kilitlenemez. |

---

## 5. 5 Yapı Ekolü İçin Gerçek Malzeme Kuralları

Stratocraft'taki 5 yapı ekolü, gerçek mühendislik standartlarına (Eurocode 2, 3, 5, 6 — detaylı tablolar [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) içinde) dayanan belirgin yapısal karakterlere sahip olacaktır:

| Yapı Ekolü | Ana Malzeme Karakteri | Güçlü Yönü | Zayıf Yönü & Kırılma Tarzı | Maksimum Desteksiz Açıklık / Konsol Hissi |
| :--- | :--- | :--- | :--- | :--- |
| **1. Kütük / Ahşap (Timber)** | Hafif (`~420 kg/m³`), esnek, lif yönünde hem basınç hem çekme taşır. | Hızlı kurulum, esneme payı yüksek, yıkılmadan önce belirgin sarkma ve gıcırtı uyarısı. | Düşük elastisite modülü (`11 GPa`), zayıf kesme ve birleşim gevşemesi; çok katlı ağır yüklere dayanmaz. | Açıklık `~3.2–4.0 m`, konsol `~1.0 m` |
| **2. Yığma / Tuğla (Masonry)** | Orta-ağır (`~1800 kg/m³`), basınçta iyi, çekmede çok zayıf (harç bağlı). | Duvar olarak yüksek dikey yük taşır; harç kalitesine göre kesme dayanımı artar. | Çekme ve eğilme neredeyse sıfır; altındaki destek gidince kemerlenemeyen tuğlalar hızla sırayla dökülür. | Kemersiz açıklık `~0.8 m` (lento gerekir), konsol `<= 0.24 m` |
| **3. Kesme Taş (Ashlar Stone)** | Çok ağır (`~2400 kg/m³`), çok yüksek basınç dayanımı. | Kalın kale duvarları, kemerler ve tonozlar için ideal; darbelere dirençli. | Çok ağır olduğu için zayıf temelde çökme riski yüksek; çekme dayanımı düşük, gevrek kırılır. | Kemersiz açıklık `~1.0 m`, konsol `<= 0.30 m` |
| **4. Betonarme (Reinforced Concrete)** | Ağır (`2500 kg/m³`), beton basınç + çelik donatı çekme taşır (kompozit). | Rijit çerçeve davranışı, çok katlı yapılar, yüksek kesme ve eğilme momenti kapasitesi. | Donatı sınırını aşan aşırı konsol veya zemin kolon kaybında mafsallaşma, çatlama ve blok halinde ağır çökme. | Açıklık `~4.2–6.0 m`, konsol `~1.4–1.8 m` |
| **5. Çelik İskelet (Steel Frame)** | Çok yoğun (`7850 kg/m³`) ama ince kesitli, çok yüksek rijitlik (`210 GPa`) ve çekme/basınç eşitliği. | En uzun açıklıklar, en geniş konsollar, yüksek süneklik ve darbe enerjisi sönümü. | İnce uzun kolonlarda Euler burkulması ve kaynak/cıvata düğüm kopması; yüksek maliyet. | Açıklık `~6.4–8.0 m`, konsol `~2.4 m` |

---

## 6. Performans ve Kaynak Bütçeleri

Yeni statik çözücü, oyunun 60 FPS akıcılığını ve bellek bütçesini kesinlikle bozmayacaktır. Aşağıdaki bütçeler Stratocraft için **hedeflenen mimari bütçelerdir**:

| Metrik | Hedef Bütçe | Açıklama ve Garanti Mekanizması |
| :--- | :--- | :--- |
| **Boşta (Uyuyan Yapı) CPU Maliyeti** | **`0.00 ms / kare`** | Hiçbir parça eklenmediği/kırılmadığı sürece yapılar "Uyuyan Ada" (Sleeping Island) modundadır; çözücü hiç çalışmaz. |
| **Olay Anı Statik Çözüm Süresi** | **`< 1.5 ms / olay`** | `1600+` tuğlalı 2 katlı bir ev, Süper-Eleman birleştirme ile `~60–100` yapısal düğüme indirgenir ve Unity Burst `IJob` + CSR Seyrek PCG ile çözülür. |
| **Çöp Toplayıcı (GC Alloc)** | **`0 B / kare`** | Çözücü döngüsünde sıfır managed `new` tahsisi; tüm çalışma tamponları `NativeArray<T>` ve önceden ayrılmış havuzlardır. |
| **Ek Kaplama VRAM Bütçesi** | **`+0.0 MB`** (Toplam `< 16.0 MB`) | Yeni kaplama/doku gerektirmez; mevcut `StratocraftUberShader` ve çatlak/renk kanalları kullanılır. |
| **Oyun RAM Bütçesi** | **`< 2.500 MB`** | Adalar arası yeniden kullanılan tekil CSR çalışma tamponu (`< 2 MB` tepe bellek). |
| **Derleme ve Mimari Hijyen** | **`0 Error / 0 Warning`** | Ratchet satır tavanlarına tam uyum, yeni dosyalar `<= 800` satır, `DEC-05` 6 akışkan dosyasında `0 diff`. |

---

## 7. Oyun Modları ve Kapsam Sınırları

- **Hayatta Kalma (Survival):** Tüm 5 anayasa maddesi %100 aktiftir. Yıkım, çatlak uyarısı, domino darbesi, temel geri dolgusu ve yüzen voxel temizliği tam çalışır.
- **`[F4]` Yaratıcı Mod (Creative):** Oyuncu yapıyı serbestçe kurabilir; ancak statik kurallar yine gerçekçi çalışır (istemli olarak test amaçlı "Statik Kilidi Duraklat" seçeneği yalnızca `[F2]` test menüsünde açıkça seçilirse devreye girer; varsayılan olarak `[F4]`'te de hiçbir şey uçmaz).
- **Kapsam Dışı / Kilitli Sınır (`DEC-05`):** Su/lav akışkan simülasyonuna ait 6 dondurulmuş dosya (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) bu çalışma kapsamında **kesinlikle değiştirilmeyecektir (`0 diff`)**.
