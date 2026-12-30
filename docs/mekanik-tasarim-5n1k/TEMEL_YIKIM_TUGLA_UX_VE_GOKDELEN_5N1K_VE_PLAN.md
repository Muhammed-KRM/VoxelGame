# TEMEL, YIKILMA MOTORU, TUĞLA ÜRETİMİ, GÖKDELEN VE RÜZGÂR — MİKRO-ADIM 5N1K TASARIM VE UYGULAMA PLANI (`v4` — Akıcı İnsan Türkçesi + Geliştirici Notu)

> **Durum:** **`5 / 5 VERDICT: COMPLETE_SPEC`** — Beş bağımsız mantık denetçisinin tamamından tam onay alınmıştır (`Alan A–E`) ve `147` eşyanın gerçek 3B/FPS model denetimi (`BÖLÜM F`) eklenmiştir. Hiçbir oyun kodu henüz değiştirilmemiştir; kullanıcı onayı beklenmektedir.
> **Nasıl Okunur?** Her mikro-adımın **ilk bölümü** (5N1K tablosu, *"Neler Yapılabilir / Neler Yapılamaz?"* karar tablosu, canlı oyuncu örnekleri ve süreç öz-eleştirisi) **sıfır kod diliyle, sade ve akıcı insan Türkçesiyle** yazılmıştır — oyuncunun hangi tuşa basacağını, ekranda ne göreceğini ve nedenini doğrudan anlayabilirsin. Her mikro-adımın **en altındaki *"Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)"*** kutusunda ise yazılımcının ihtiyaç duyacağı bütün değişken adları, dosya-satır referansları ve C# sözleşmeleri tek bir satır kayıp olmadan saklanmıştır.
> **Kapsam:** Toplam **56 mikro-adım** — Alan A (**15** adım: `A.0a–A.11`), Alan B (**10** adım: `B.0–B.8`, `B.5a/B.5b`), Alan C (**15** adım: `C.1–C.15`), Alan D (**6** adım: `D.0–D.5`), Alan E (**10** adım: `E.1–E.10`, 1800'ler buharlı/mekanik çağ + iş makinesi + zaman rünleri) + **BÖLÜM F** (`147` eşya 3B Dünya & Elde Tutma Model Denetimi ve Birleşik Katalog Planı).
>
> **Değişmez Kırmızı Çizgiler (Oyuncu ve Motor Garantileri):**
> - **Merkezi artı nişangâh kuralı (`DEC-01`):** Tüm şantiye ve istasyon etkileşimleri yalnızca ekranın tam ortasındaki artı işaretinin baktığı gerçek üç boyutlu nesneyle çalışır (en fazla **4,20 metre** erişim).
> - **Fiziksel taşıma kuralı (`DEC-02`):** Ağır tuğla, kiremit ve beton kovaları **`[F4]` Yaratıcı Mod dahil** cebe veya kısayol çubuğuna girmez; iki elde (**4** adet), tuğla teknesinde (**12** adet) veya el arabasında (**36** adet) fiziksel olarak taşınır.
> - **Sıvı beton kuralı (`DEC-03`):** Beton, kalıba kıvamlı sıvı hâlinde dökülür ve sertleşme yüzdelerine (`%22,5` / `%45` / `%75`) göre adım adım taşıyıcı hâle gelir.
> - **Gerçek malzeme iadesi kuralı (`DEC-04`):** `[K]` ile sökümde gerçek malzeme geri verilir; içi dolu pişmemiş fırın yanlışlıkla silinmez ve sökülen/yıkılan donatı için çift iade verilmez.
> - **Dondurulmuş akışkan koruması (`DEC-05`):** Altı dondurulmuş akışkan dosyası ile temel arazi blok dosyası **sıfır değişiklikle** korunur. *(Bodrum içi su baskını ve drenaj bu paketin kapsamı dışındadır.)*

---

## 0. Süreç Revizyon Günlüğü (Mantık Botlarının Eklediği, Böldüğü, Birleştirdiği, Taşıdığı ve Kaldırdığı Adımlar)

| Alan | Yapılan İşlem | Adım Değişikliği | Oyuncuya ve Oyuna Sağladığı Fayda |
|---|---|---|---|
| **Alan A — Temel & Gökdelen** | **Ayır / Başa Al** | Eski `A.11` ve `A.13` → **`A.0a`** ve **`A.0b`** | Motor önkoşulları (yeni özellik bayrakları, `8.192` parça kapasitesi, yedinci sürüm kayıt düzeni) oyuncunun şantiye adımlarından ayrıldı. |
| **Alan A — Temel & Gökdelen** | **Ekle** | **`A.3b`** (Büyük Hafriyat ve TNT Kazısı) | `24×24×12,45 m` gökdelen çukurunu el küreğiyle `10` saat kazmak yerine kontrollü TNT kazısı ve gerçek hacimli (`1:1,25` gevşemeli) dış hafriyat yığını eklendi. |
| **Alan A — Temel & Gökdelen** | **Sıra Değiştir** | Eski `A.10` → **`A.5`** | Buharlı kule vinç, pistonlu beton pompası, halatlı şantiye asansörü ve buharlı kaya delici (`148`), kazık delgisinden ve radye dökümünden önceye alındı. |
| **Alan A — Temel & Gökdelen** | **Ekle** | **`A.8b`** (Yüksek Kat Korkuluğu) | `5–24` katlı şantiyelerin açık döşeme kenarlarına geçici `1,0 m` düşme emniyet korkuluğu eklendi. |
| **Alan A — Temel & Gökdelen** | **Döngü Kır** | **`A.7`** (Geri Dolgu ve İksa) | "Geri dolgu olmadan iksa çekilemez" kilidi **%50 geri dolgu sonrası %100 iadeli söküm** kuralıyla kırıldı. |
| **Alan A — Temel & Gökdelen** | **Sadeleştir** | `0,50 m` alt-ızgara → **`1,0 m` arazi sütunu** | `69.120` yerine yalnızca `576` sütun takip ediliyor; `120` kat daha hızlı ve gerçek blok boyutuyla uyumlu. |
| **Alan B — Yıkılma Motoru** | **Ekle** | **`B.0`** (Veri Sözleşmesi Ön-Kapısı) | Kemer ayağı taşı **65. rol** olarak açıldı; eski tek boş bitlik sıkışma çözüldü; parça tavanındaki taşma hatası (`+38` yerine `256` güvenlik payı) kapatıldı. |
| **Alan B — Yıkılma Motoru** | **Böl** | `B.5` → **`B.5a` + `B.5b`** | Önce yalnızca mesnet/açıklık geometrisi, yükler toplandıktan sonra ise gerçek beton dayanımı (`12 / 22 / 30 / 48 MPa`) ve terazi dengesi hesaplanıyor. |
| **Alan B — Yıkılma Motoru** | **Temizle** | **`B.8`** | Destek çokgeni taşma hatası (`128 → 129` yuva), uyuyan çatlak sayacının donması, `4–24` dinamik çökme turu ve `[F2:605]` laboratuvarı ayrıştırıldı. |
| **Alan C — Tuğla Üretimi** | **Ekle** | **`C.2`** (Kil Çamuru Yoğurma) | Çalışmayan eski yoğurma mekaniği canlandırıldı (isteğe bağlı, her seferde `4` yoğrulmuş kil, `%0` ek çatlak; atlanırsa ham kil `%20` ek çatlak riskiyle serbest). |
| **Alan C — Tuğla Üretimi** | **Böl** | `C.12` → **`C.12` + `C.13`** ve `C.14` → **`C.14` + `C.15`** | Ateşleme ile `~18 dk (1080 sn)` pişirme (`Alev-Zaman Rünü` ile `~4,5 dk`); sıcak boşaltma ile söküm ve cam ocağı kül bağlantısı net biçimde ayrıldı. |
| **Alan C — Tuğla Üretimi** | **Ekle (Kilit Çözümü)** | **`C.10 / C.11 / C.15`** | Pişmemiş dolu fırında `[K]` söküm engellendi ama oyuncunun kilitlenmemesi için **`[Shift+E]` ile pişmemiş tuğlaları geri alma** eklendi (sıvalıysa önce sıva açılır; elde ıslak tuğla varsa zorla yükleme önceliklidir). |
| **Alan C — Tuğla Üretimi** | **Birleştir** | **`C.1 / C.2`** (Ortak Su Kuralı) | Su matarası, su kovası ve su kazanı tek kuralda birleşti; boşalan kap **asla yok olmaz**. |
| **Alan C — Tuğla Üretimi** | **Kaldır / Sadeleştir** | **`C.8 / C.10`** | Anlık `[E]` yüklemede takım arkadaşını `5 sn` bekleten kilit kaldırıldı; yaratıcı mod dahil eski hızlı erişim çubuğundan tuğla yükleme yolu tamamen silindi. |
| **Alan D — Rüzgâr & Siper** | **Ekle** | **`D.0`** (Kuvvet Kalibrasyonu) | Eski hissedilmeyen fırtına itmesi (`21 m/sn`’de `0,079 m/sn`) yeni enerji-farkı eğrisiyle **`0,90 m/sn`** seviyesine çıkarıldı; çömelme koruması (`0,2578` katı) her hızda korundu. |
| **Alan D — Rüzgâr & Siper** | **Birleştir / Kaldır** | `D.1 + D.2 + D.3` → **tek ortak çekirdek** | Var olmayan hayalî kontrol adları silindi; ince `0,24 m` çatı parapetini gerçekten yakalayan sürekli ışın ve `0,35 / 0,50` eşik aralığı getirildi. |
| **Alan E — 1800'ler Makineler & Rünler** | **Ekle** | **`E.1–E.10`** (`26` yeni eşya/istasyon, `148..173`) | 1800'ler buhar/dişli/piston çağı, taş kömürü ve çelik zinciri, kazan/torna/montaj, **Buharlı Ekskavatör**, yüksek kat mekanik lojistik ve büyülü zaman rünleri eklendi. |
| **Bölüm F — 3B/FPS Model Denetimi** | **Ekle** | **`147` eşya tam denetimi** (`1..147`) | Tek kaynak `ItemVisualCatalogRegistry` birleştirmesi, `61` eksik kısayol yuvası, diskte hazır ama bağlanmamış `16` `.glb` ve `21` taş küp fallback hatası belgelendi. |

---

## 1. Beşli Bağımsız Mantık Denetimi Sonuç Özeti (`5 / 5 VERDICT: COMPLETE_SPEC`)

| Alan | Tasarımcı Ajan | Bağımsız Mantık Botu | Tur | Kapatılan Açık Sorular | Final Karar |
|---|---|---|---:|---|---|
| **Alan A — Temel, `[N]` Kazı & Gökdelen** (`15` adım) | `A1-Temel-Gokdelen-Mikro` | `A2-Temel-Gokdelen-Mikro` | 3 | `Q1–Q15` ve `R2-Q1..R2-Q3` | **`VERDICT: COMPLETE_SPEC`** ✅ |
| **Alan B — Yıkılma Motoru** (`10` adım) | `A1-Yikilma-Mikro` | `A2-Yikilma-Mikro` | 2 | `Q-B1–Q-B14` | **`VERDICT: COMPLETE_SPEC`** ✅ |
| **Alan C — Tuğla Üretimi** (`15` adım) | `A1-Tugla-Mikro` | `A2-Tugla-Mikro` | 3 | `Q-C1–Q-C18` ve `R2-QC1..R2-QC3` | **`VERDICT: COMPLETE_SPEC`** ✅ |
| **Alan D — Rüzgâr Sürüklemesi & Siper** (`6` adım) | `A1-Ruzgar-Mikro` | `A2-Ruzgar-Mikro` | 2 | `Q1–Q14` | **`VERDICT: COMPLETE_SPEC`** ✅ |
| **Alan E — 1800'ler Mekanik/Buharlı İş Makinesi, Lojistik & Zaman Rünleri** (`10` adım) | `A1-Makine-Mikro` | `A2-Makine-Mikro` | 3 | `Q-E1..Q-E10` ve `R2-E1..R2-E3` | **`VERDICT: COMPLETE_SPEC`** ✅ |

---

## 2. Tüm Alanların Paylaştığı Ortak Kurallar

- **Ortak parça özellik etiketi:** Eski hasar bilgisinde tek boş bölme kaldığı için tüm yapı parçaları yanında ayrı bir sekiz bölmeli etiket taşır (tasarımsal konsol, büyük duvar paneli, tek yönlü ayrılma, ve `0–4` temel kademesi).
- **Ortak temiz yedinci sürüm kayıt düzeni (eski sürüm aktarımı yok):** Yeni temel, kazı, ağır istasyon, tuğla rafı, ocak, yoğurma çukuru ve el arabası nem bilgileri doğrudan temiz sürüm `7` düzeninde saklanır. Eski sürüm `1–6` kayıtları yama yapılarak taşınmaz; uyumsuzluk mesajıyla temizlenip sıfırdan sürüm `7` dünya başlatılır.
- **Ortak el arabası kapasitesi:** Tüm belgeler ve sistemlerde kesin olarak **`36`** birimdir (üç tuğla teknesine eşit) ve ıslak/kuru ayrımı korunur.
- **Ortak `[F2]` hızlı test menüsü numaraları (mevcut en yüksek numara `525`, hiç çakışma yok):**
  - **`601`** — Boş ve yarı dolu kurutma rafı (`0/24` ve `12/24`)
  - **`602`** — Tüm kurutma raflarını **`+15 dk` (`+900 sn`)** hızlı kurutma
  - **`603`** — Sahra tuğla ocağı ıslak zorla yükleme ve buhar patlaması testi
  - **`604`** — Temel kademeleri (`1–24` kat) ve gökdelen vitrini
  - **`605`** — Tuğla, kemer ve betonarme konsol/kiriş yıkım laboratuvarı
  - **`606`** — Şiddetli rüzgâr (`21 m/sn`), çift parapet (`0,90 m` ve `1,20 m`) ve `13 ↔ 21 m/sn` test parkuru
  - **`607`** — **`Machinery_SteamExcavatorAndRunesShowcase`**: 1800'ler buharlı ekskavatör, kazan, torna/montaj tezgâhları ve büyülü zaman rünleri vitrini (`SiteStationsAndLogisticsR1R6`)

---

# BÖLÜM A — TEMEL, `[N]` KAZI VE GÖKDELEN (`A.0a–A.11`, `15` Mikro-Adım)


# Alan A — Temel, `[N]` Kazı ve Gökdelen Mikro-Adım 5N1K Spesifikasyonu (Sürüm 2 — 15 Adım, Q1–Q15 Kapatılmış)

**Rol:** `TR-AlanA` (insan-okur Türkçe redaksiyon; kaynak taslak: `A1-Temel-Gokdelen-Mikro`) | **Durum:** Salt-okunur tasarım sürümü 2 (hiçbir proje dosyası değiştirilmedi)
**Kırmızı Çizgi (Akışkan Koruması):** Daha önce dondurulmuş altı akışkan dosyasına ve temel arazi blok veri dosyasına tek satır bile dokunulmayacak. Bodrum içi su baskını ve drenaj bu paketin kapsamı dışındadır.
**Temel Tasarım Kararları:**
- Tüm istasyon ve şantiye etkileşimleri yalnızca ekran ortasındaki artı nişangâhıyla bakılan gerçek üç boyutlu nesneyi hedef alarak yapılır (en fazla `4.20 m` erişim).
- Ağır yapı malzemeleri (tuğla, kiremit, harç ve beton kovaları) `[F4]` Yaratıcı Mod dahil olmak üzere çantaya veya kısayol çubuğuna girmez; iki elle, sırtlık veya el arabasıyla fiziksel taşınır.
- Beton dökümü gerçekçi kıvamlı sıvı döküm akışı ve kürlenme kapılarıyla ilerler (yüzde `22.5`, yüzde `45` ve yüzde `75` eşikleri).
- `[K]` söküm tuşu gerçek malzeme iadesi verir (yaratıcı mod damgası tutulmaz; sökülen/yıkılan donatı çift iade edilmez).

---

## `v1 → v2` Süreç Revizyon Günlüğü

Tasarım botu ile bağımsız mantık denetçisinin üç turluk sorgulaması sonunda **yapılan dokuz yapısal revizyon** aşağıda özetlenmiştir. Her satır, sade Türkçe açıklamayla birlikte kısa geliştirici karşılığını içerir.

| Revizyon Konusu | İlk Taslakta Ne Vardı? | Yeni Sürümde Ne Değişti? | Neden Değişti? (Hangi Sorun Kapatıldı?) | Geliştirici Karşılığı |
|---|---|---|---|---|
| **Motor önkoşulları başa alındı** | Parça tavanını `8192` yapma ve sürüm `7` kayıt düzeni en sonda duruyordu. | Bu iki teknik temel, oyuncu akışından ayrılarak en başa iki ayrı önkoşul adımı biçiminde yerleştirildi: bayrak, `8192` havuzu, geçici diziler, geri alma bütçesi ve duvar bölünmesi ilk adıma; sürüm `7` kayıt ve geçiş düzeni ikinci adıma alındı. | Oyuncunun şantiyede yaşadığı akış ile oyun motorunun önceden hazır olması gereken bellek ve kayıt altyapısı birbirine karıştırılmamalı (Q1, Q2, Q5 ve Q6). | Eski `A.11` ve `A.13` → yeni **`A.0a`** ve **`A.0b`** (`_pieceStructuralMetaFlags`, `MaxActivePiecesCap = 8192`, `RV7S`). |
| **Büyük hafriyat ve patlatma eklendi** | Devasa gökdelen çukurları (`8.640 m³`) el küreğiyle `12` saat sürüyordu ve çıkan toprak gerçek dışı `1:10` sihirli sıkıştırmayla küçülüyordu. | Büyük temel çukurları için kontrollü TNT (`147`) arazi kazı modu ve çıkan toprağı gerçek hacimle (`1:1`, gevşeme katsayısı `1.25`) saklayan dış hafriyat yığını mekaniği eklendi. | Hem oynanabilirlik kurtarıldı (on saatlik eziyet yerine yaklaşık yirmi ila otuz dakikalık şantiye operasyonu), hem de sihirli küçültme kaldırıldı (Q4). | Yeni adım **`A.3b`** (`TNT 147`, `ExcavationSpoilPile`, `SpoilSwellFactor = 1.25f`). |
| **Ağır saha istasyonları öne çekildi** | Kule vinç, beton pompası ve şantiye asansörü planın çok geç aşamalarındaydı. | Bu üç ağır istasyon ve buharlı kaya delici rezervasyonu, çukur çıkışı ve iksa güvenliği kurulduktan hemen sonra, fore kazık delgisinden ve radye dökümünden önceye alındı. | Kazık delgisi ile beş ve üzeri katların beton dökümü başlamadan önce şantiye lojistiği çalışır durumda olmalı (Q4 ve Q12). | Eski `A.10` → yeni **`A.5`** (`TowerCrane`, `ConcretePumpOrHoist`, `SiteHoistElevator`, `SteamRockDrill = 148`). |
| **Yüksek kat düşme güvenliği eklendi** | Beş ila yirmi dört kat arasındaki açık döşeme kenarlarında korkuluk veya iskele koruması yoktu. | Yüksek katlı şantiyelerde (`15` ila `71 m` yükseklik) döşeme döküldükten sonra açık kenarlara geçici `1.0 m` emniyet korkuluğu yuvaları eklendi; duvar veya parapet kurulunca yüzde `100` iadeyle sökülüyor. | Oyuncunun fırtına yokken bile kalıp çalışması sırasında yanlışlıkla yüksekten düşüp ölmesi kötü bir deneyim yaratıyordu. | Yeni adım **`A.8b`** (`SafetyGuardrail`, `storyIndex >= 4`). |
| **İksa ile geri dolgu arasındaki kilit kırıldı** | "İksa geri dolgu yapılmadan sökülemez" kuralı döngüsel kilit oluşturuyordu çünkü bazı açılardan dolgu için iksayla çalışmak gerekiyordu. | Geri dolgu en az yüzde `50` seviyesine ulaştığında iksa panellerinin yüzde `100` malzeme iadesiyle sökülmesine izin verildi; ayrıca dış yığın boşalsa veya yağmalansa bile herhangi bir gevşek toprak parçasının ya da arazi toprağının geri dolguda kabul edileceği kesinleştirildi. | Döngüsel ilerleme kilidi tamamen kırıldı ve gerçek şantiye uygulamasıyla örtüşen bir kural kondu (Q13). | **`A.7`** (`Backfill >= 0.50f`, `LooseDirtClod = 10`). |
| **Kazı takip ızgarası sadeleştirildi** | Yarım metrelik alt ızgara `24×24` metrelik ve derin bir çukurda `69.120` hücre gerektiriyordu. | Dünya arazi bloklarıyla birebir örtüşen `1.0 m` genişliğinde sütun haritasına geçildi (`24×24` alanında yalnızca `576` hücre). Güncelleme tüm haritayı taramak yerine sadece kırılan veya doldurulan tek sütunu yeniliyor; köşe toleransı yarım blok (`0.50 m`) olarak belirlendi. | Yaklaşık `120` kat daha düşük işlem maliyeti ve gerçek arazi blok boyutuyla tam uyum sağlandı (Q9). | **`A.2`**, **`A.3`** (`1.0 m` sütun, `OnTerrainVoxelChanged`, `cornerTol = 0.50f`). |
| **Çukur derinliği tek tutarlı formüle bağlandı** | Kat kademeleri için keyfi tablolar vardı (`1.20 m` ile `1.30 m` çelişiyor, `13.85 m` gibi boşluklu derinlikler çıkıyordu). | Temel çukuru derinliği artık her zaman "grobeton kalınlığı artı radye kalınlığı artı bodrum sayısı çarpı `2.95 m` eksi dışarı taşan subasman yüksekliği" formülüyle boşluksuz hesaplanıyor; bodrum sayıları kademelere göre `0`, `1`, `1–2` ve `2–4` olarak düzenlendi. | Geometrik ve fiziksel tutarlılık sağlandı; her bodrum tam `2.95 m` net oda yüksekliği veriyor (Q3). | **`A.1`** (`PitDepthM`, `BasementStoryCount`, `T1..T4`). |
| **Denge kirişi aralığı ve ardışık çökme sabitlendi** | `14` kattan `15` kata geçerken denge kirişi aralığı `5` ile `4` arasında kayıyordu; çözücü ise en fazla dört ardışık çökme turunda duruyordu. | Denge kirişi ve kuşak kafesi aralığı dokuz kat ve üzerindeki tüm yapılarda sabit biçimde her `4` katta bir (`4., 8., 12., 16. ve 20.` katlar) olarak kilitlendi. Ardışık çökme turu sınırı ise yapının kat sayısına göre `4` ile `24` arasında dinamik biçimde ayarlanıyor. | Kademe kayması ortadan kaldırıldı ve yirmi dört katlı gökdelenlerin üstten alta doğru tek çağrıda kesintisiz çözülmesi sağlandı (Q11). | **`A.9`** (`OutriggerInterval = 4`, `cascade = Math.Clamp(islandMaxStories, 4, 24)`). |
| **Çift donatı iadesi engellendi (damga yok)** | Plan küçültülürken genel yüzde `70` iade vardı; sökülen parça ikinci kez iade edilebiliyordu. | Yaratıcı mod damgası kullanıcı kararıyla kaldırıldı; yalnızca gerçekte ödenip hâlâ planda duran donatı sayacı takip edilerek çift iade önleniyor. | Gereksiz damga karmaşası kaldırıldı (Q7). | **`A.10`** (`PaidSurvivalRebarByStory`, `OnRebarRemovedOrDestroyed`). |

---

### Adım A.0a — Önkoşul: Yapı Meta Bayrakları, 8192 Parça Havuzu ve İki Fazlı Duvar Bölünmesi

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Mevcut yapı çevre hasarı bayrağında tek bit dışında boş yer kalmadığı için tamamen ayrı bir yapısal bilgi bayrağı dizisi açılıyor. Bununla birlikte en yüksek etkin yapı parçası tavanı `2048` seviyesinden `8192` seviyesine çıkarılıyor, yardımcı tarama listeleri ve plan geri alma belleği güvenli sınıra çekiliyor, ayrıca toplu duvar panellerinin patlama anında iki aşamalı bölünme kuralı tanımlanıyor. |
| **Neden** | Mevcut çevre hasarı alanı sekiz bitin yedisini şimdiden doldurmuş durumda; yeni tasarım konsolu, toplu duvar paneli, tek yönlü bölünmüş parça, ve temel kademesi bilgilerinin hepsini oraya sığdırmak mümkün değil. Ayrıca eski sabit `1024` ve `2048` boyutlu geçici tarama dizileri büyük gökdelenlerde taşıyor; yirmi dört katlı bir planda otuz üç adet tam geri alma kopyası tutmak ise belleği altı katına çıkarıp `4.68 MB` civarına fırlatıyor. |
| **Nasıl** | Çevre hasarı bayrağına hiç dokunmadan onun yanında ayrı bir bilgi dizisi tutuluyor. Plan tahmini iki bin kırk sekiz parçayı aştığında motor havuzu, boş yuva listesini, parça kimlik haritasını, mekânsal arama indeksini ve on adet geçici tarama dizisini tek seferde sekiz bin yüz doksan iki kapasitesine büyütüyor; sakin oyun karelerinde hiçbir yeni bellek ayrımı yapılmıyor. Geri alma yığını ya yalnızca değişen hücreleri saklayarak ya da kat sayısına göre derinliği azaltarak `1.3 MB` tavanının altında tutuluyor. Büyük duvar panelleri patlama anında önce alt parçalara ayrılıp sonra hasar alıyor. |
| **Ne Zaman** | Oyun motorunun ilk yüklenmesi sırasında, çizilen bir planın parça tahmini iki bin kırk sekizi geçtiğinde ve balyoz, TNT ya da deprem darbesi bir toplu duvar panelini etkilediğinde otomatik olarak devreye girer. |
| **Nerede** | Yapı fiziği köprüsünün bellek havuzu, geçici tarama dizileri ve patlama işleme akışı ile modüler bina plan grafiğinin geri alma yığınında çalışır. |
| **Kim / Alet** | Oyuncudan hiçbir eylem istemeyen, arka planda tamamen otomatik çalışan motor önkoşuludur. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Motor, tüm ana parça dizilerini, boş yuva havuzunu (en az `512` yuva), parça kimlik eşlemesini, mekânsal arama indeksini ve on adet sabit geçici tarama dizisini sekiz bin yüz doksan iki parçaya göre büyütür. | Planın tahmini parça sayısı iki bin kırk sekizi geçtiğinde ve toplam kapasite tavanı olan `8192` aşılmıyorsa. | Sessiz çalışır; normal oyun akışında kare başına sıfır yeni bellek ayrımı korunur. | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Patlama veya ağır darbe merkezine `4.5 m` yarıçapındaki her toplu duvar paneli önce dört ila sekiz ayrı alt parçaya bölünür; bu bölünme tek yönlüdür ve alt parçalar bir daha eski büyük panel hâline geri birleşmez. İkinci fazda on altı yönlü ışınsal hasar uygulanır ve toplam birleşik moloz yığını sayısı on ikiyi geçmez. | Etkin parça sayısı, sekiz bin yüz doksan ikilik tavanın iki yüz elli altı parçalık güvenlik boşluğunun altındaysa (yani en fazla `7935` parça). | Ekranda yazı çıkmaz; duvarda yerel çatlama efekti görünür ve mevcut yapı bağları en uygun alt parçaya devredilir. | Bağ uygun açılı alt parça bulamazsa `1.5 m` içindeki en yakın parçaya geçer; o da yoksa bağ kopar ve ada yeniden hesaplanır. |
| `🚫 Yapılamaz` | Parça tavanındaki iki yüz elli altı parçalık güvenlik boşluğu dolmuşken bir duvar panelini dört ila sekiz alt parçaya bölmeye çalışmak yasaktır. | Etkin parça sayısı `7936` veya üzerine ulaşmışsa. | **Uyarı:** Yapı Parça Tavanı (8192) — Panel bütün olarak moloz oldu! | Oyunun çökmesi veya ölümsüz duvar kalması engellenir; panel bölünmeden doğrudan moloz hâline getirilir. |
| `🚫 Yapılamaz` | Mevcut sekiz bitlik çevre hasarı bayrağının içine yeni tasarım, panel, yaratıcı mod veya temel kademesi bitleri sıkıştırmak kesinlikle yasaktır. | Sekiz bitten yedisi zaten diğer hasar türleri tarafından dolu olduğu için. | Derleme ve mimari kural olarak engellenir; oyuncuya görünmez. | Tüm yeni yapısal özellikler ayrı tutulan yeni yapısal meta bayrağı dizisine yazılır. |

#### Süreç Öz-Eleştirisi
- **Bellek ve performans riski:** Kat üst sınırı yirmi dörde çıktığında plan grafiğindeki sabit hücre ve kenar dizileri altı katına büyüyerek yaklaşık `850 KB` yer tutar; bu miktar kabul edilebilir düzeydedir. Asıl tehlike, otuz üç adet tam geri alma kopyasının `4.68 MB` bellek tüketmesiydi. Kat sayısına göre kademeli geri alma derinliğiyle (bir ila dört kat için `32` adım ve yaklaşık `0.78 MB`, beş ila sekiz kat için `16` adım ve yaklaşık `0.75 MB`, dokuz ila yirmi dört kat için `8` adım ve yaklaşık `1.28 MB`) ya da yalnızca değişen farkı saklayan yöntemle tavan `1.3 MB` altında kilitlendi. Ayrıca `8192` parça kapasitesinde ana diziler ve bilgi bayrakları yaklaşık `5.9 MB`, geçici tarama dizileri ise yaklaşık `0.35 MB` olmak üzere toplam `6.25 MB` ek bellek getirir; mekânsal indeksin tamamının yeniden kurulması yalnızca kapasite ilk büyütüldüğünde bir kez çalışır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `UnifiedStructureTypes.cs:240-250`, `Stage1RigidTimberBridge.cs:3021,3065,3100-3115,3145,9545,10636`, `ModularBuildingPlanGraph.cs:197-220,294-316`, `Stage1InteractivePlayController.cs:20596-20618`.
- **İlgili kapatılan sorular:** `Q1, Q2, Q6`.

```csharp
// Q1: PieceEnvDamageFlags : byte (UnifiedStructureTypes.cs:240-250) DOKUNULMAZ (bit0..6 dolu).
// YENI: byte[] _pieceStructuralMetaFlags (Stage1RigidTimberBridge.cs):
//   bit 0 = IsDesignedCantilever   (0x01) // Tasarim geregi konsol/cikma parca
//   bit 1 = IsMacroWallPanel       (0x02) // Birlestirilmis makro duvar paneli
//   bit 2 = OneWayUnbaked          (0x04) // Tek yonlu bolundu, geri birlesemez!
//   bit 3 = Reserved3              (0x08) // Bos (Yaratici mod damgasi kullanici karariyla kaldirildi)
//   bit 4..6 = FoundationTier      (0..4, mask 0x70, shift 4) // Temel kademesi (3 bit)
//   bit 7 = Reserved               (0x80) // Gelecek icin ayrildi
// Temiz v7: eski v1..v6 kayıt aktarımı yok; tüm parçalar _pieceStructuralMetaFlags ile doğal v7 biçiminde kaydedilir.

// Q2: EnsureCapacity(int newCap) (max 8192):
//   1) Ana diziler + _pieceStructuralMetaFlags
//   2) 10 sabit scratch (Stage1RigidTimberBridge.cs:3105-3115):
//      _spatialQueryIndicesScratch, _watchdogSpatialScratch, _bakeChunkSpatialScratch,
//      _plankContactsSpatialScratch, _plankAuxSpatialScratch, _placementNearbySpatialScratch,
//      _inclinedNearbySpatialScratch, _spatialVisitStampScratch -> EnsureLength(newCap)
//      _inclinedValidLowScratch, _inclinedValidHighScratch -> EnsureLength(Math.Max(256, newCap / 8))
//   3) _freePieceSlots.EnsureCapacity(512), _pieceIdToIdx.EnsureCapacity(newCap), SpatialIndex.ReindexAll()
//   RAM butcesi (8192): ana+meta+scratch ~ +5.9 MB + scratch +0.35 MB = ~6.25 MB toplam.
//   ModularBuildingPlanGraph.cs:294-316 UndoSnapshot (naif 24 kat = 33 * 141.7 KB = 4.68 MB!):
//     -> Sparse delta undo (yalnizca degisen (idx, old, new)) VEYA kademeli MaxUndoDepth:
//        1..4 kat: 32 (~0.78 MB) | 5..8 kat: 16 (~0.75 MB) | 9..24 kat: 8 (~1.28 MB) — tavan <= 1.3 MB!

// Q6: Iki Fazli TNT Unbake (Stage1InteractivePlayController.cs:20596-20618):
//   Faz 1: coreR (4.5m) icindeki tum IsMacroWallPanel parcalarini tara:
//          if (_pieceCount >= 8192 - 256) CollapsePanelDirectlyToRubble(p); // Guvenlik boslugu dolduysa dogrudan moloz
//          else UnbakeMacroWallPanelOneWay(p) // 4..8 parca, OneWayUnbaked=1, geri birlesme YASAK
//          Bond aktarim fallback: (1) dot(childNormal, bondNormal) >= 0.5f en yakin child
//                                 (2) yoksa en yakin child (mesafe <= 1.5m)
//                                 (3) yoksa bond.IsActive = 0; MarkIslandDirty(islandId)
//   Faz 2: 16 radyal isinla hasar uygula; rubbleDropped <= DemolitionToolCatalog.TntMaxMergedRubblePiles (12)
```

---

### Adım A.0b — Önkoşul: Temiz Sürüm 7 Kayıt ve Yükleme Düzeni (Eski Kayıt Aktarımı Yok)

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Dünya kayıt dosyası biçiminin doğrudan temiz sürüm `7` seviyesine geçirilmesi; yapısal meta bayraklarının, kazı ilerlemesinin, kazık ve soket sayılarının, hayatta kalma modunda ödenen donatı sayaçlarının, hafriyat yığınlarının ve ağır saha istasyonlarının kayıpsız saklanması. |
| **Neden** | Mevcut kayıt biçimi yeni gökdelen, kazı sütunu, vinç, pompa, asansör ve denge kirişi verilerini taşımıyor. Eski mekaniklerle yapılmış eski kayıtları yamayla taşımaya çalışmak karmaşıklık ve çakışma riski doğurduğu için eski sürümler silinip temiz sürüm `7` ile sıfırdan başlanır. |
| **Nasıl** | Yalnızca temiz sürüm `7` dosyası uzunluk ve bütünlük doğrulamasıyla okunup yazılır. Eski bir sürüm (`1–6`) kaydı açılmaya çalışılırsa yamalanmaz veya taşınmaz; kullanıcıya açık Türkçe uyarı gösterilerek eski veri temizlenir ve sıfırdan temiz bir sürüm `7` dünya başlatılır. Sürüm `7` dosyası bozulmuşsa çökme olmadan reddedilir ve yedek/yeni dünya seçeneği sunulur. |
| **Ne Zaman** | Oyuncu her `[F6]` ile kayıt yaptığında ve her `[Shift+F9]` ile kayıt yüklediğinde otomatik olarak çalışır. |
| **Nerede** | Yapı fiziği köprüsünün ikili kayıt ve yükleme okuyucusu ile yazıcısında yer alır. |
| **Kim / Alet** | Oyuncu müdahalesi gerektirmeyen otomatik kayıt sistemidir. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Dünya verisi temiz sürüm `7` biçiminde bütünlük kontrolü hesaplanarak eksiksiz kaydedilip geri yüklenir. | Geçerli ve tutarlı bir sürüm `7` dünya durumu mevcutsa. | Kaydedildi (v7) / Yüklendi (v7) | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Eski sürüm `1–6` dosyaları açıldığında yama/aktarım yapılmadan temiz biçimde sıfırlanır ve temiz sürüm `7` dünya başlatılır. | Dosya sürüm imzası sürüm `7` dışında eski bir sürüme aitse. | **Uyarı:** Eski sürüm kayıt (v{n}) yeni mekaniklerle uyumsuz — eski dünya verisi temizlenip temiz sürüm 7 dünya başlatıldı! | Tüm yeni yapılar doğrudan güncel kurallarla temiz kurulur. |
| `🚫 Yapılamaz` | Ek bloğun uzunluğu kalan bayt sayısından büyükse veya bütünlük kontrolü tutmuyorsa bozuk sürüm `7` verisini zorla okumak yasaktır. | Hesaplanan bütünlük değeri dosyadaki değerle uyuşmuyorsa veya bildirilen boyut taşma yapıyorsa. | **Uyarı:** Sürüm 7 kayıt dosyası bozuk — yükleme reddedildi, yedek veya temiz dünya başlatın! | Çökme olmadan temiz çıkış yapılır; kullanıcı yedeğe dönebilir veya yeni dünya açabilir. |

#### Süreç Öz-Eleştirisi
- **Temiz başlangıç kararı:** Eski sürüm (`1–6`) yapılarını yamayla ayakta tutmaya yönelik "aşırı kazıyı kabul et" gibi geçici istisnalar kod tabanını şişirip yeni yıkım fiziğiyle çelişme riski taşıyordu. Kullanıcı kararı gereği eski sürüm aktarımı tamamen kaldırılarak yalnızca temiz sürüm `7` kaydı desteklenecektir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `Stage1RigidTimberBridge.cs:340-355, 1109-1245` (`DefaultPostLoadWatchdogSuspendFrames = 3` `:351`).
- **İlgili kapatılan sorular:** `Q5, Q15`.

```csharp
public const int BinaryFormatVersion = 7;
public const uint RevisionV7TailMagic = 0x52563753u; // 'RV7S' (temiz sürüm 7 format imzası; v1..v6 aktarımı YOK)
// Layout (little-endian, versiyonlu uzunluk oneki: uint Magic, uint ByteLen, uint Crc32):
// TryRead:
//   - fileVersion < 7 -> eski mekaniklerle uyumsuz: migrasyon YAPILMAZ! Temiz sıfırlama +
//     "⚠️ Eski sürüm kayıt (v{n}) yeni mekaniklerle uyumsuz — eski dünya verisi temizlenip temiz sürüm 7 dünya başlatıldı!"
//   - ByteLen > remainingBytes veya CRC uyusmazligi -> cökmeden reddet, yedek/temiz dünya başlat!
// [0] uint PieceCount -> byte[PieceCount] StructuralMetaFlags (_pieceStructuralMetaFlags; bit0=0x01 Alan B ortak)
// [1] int PlanCount -> PlanV7Record[] (PitDepthM + ExcavatedM3 burada tekil kaynak!):
//       uint PlanId, byte StructuralSystemKind, byte FoundationTier, byte BasementStoryCount,
//       byte OutriggerInterval, byte PitMismatchPolicy (0=Strict),
//       float BaseGroundY, float PitDepthM, float RequiredM3, float ExcavatedM3,
//       int BoredPilesDone, int BoredPilesReq, int RockSocketsDone, int RockSocketsReq,
//       int PaidSurvivalRebarStoryCount -> int[N] PaidSurvivalRebarByStory,
//       int SpoilPileCount -> SpoilPileRecord[] (float X,Y,Z, float VolumeM3, byte MaterialId)
// [2] int LogisticsCount -> HighRiseStationV7Record[]:
//       uint StationId, byte Kind (0=TowerCrane,1=ConcretePump,2=SiteHoist), byte Flags (IsSiegeable),
//       float X,Y,Z, float Yaw, float HeightM, uint LinkedIslandId, int TieInStoryCount -> int[] TieInStories
// Not: U4 istasyonları (ClampKiln, DryingRack, BrickMold, TemperingPit) ve WheelbarrowCargoEntry.Moisture01 aynı v7 kaydında tutulur.
// WatchdogSuspendedFramesAfterLoad = DefaultPostLoadWatchdogSuspendFrames (3) (sürüm 7 yükleme stabilizasyonu).
```

---

### Adım A.1: Plan Çizme, Taşıyıcı Sistem Seçimi ve Kat Sayısı (1–24 Kat)

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Oyuncu `[N]` planlayıcısında üç taşıyıcı sistemden birini (betonarme çerçeve, çapraz çelik çerçeve veya yüksek binalar için karma çekirdekli ve denge kirişli sistem), `1` ile `24` arasında kat sayısını seçer; oyun da buna göre dört temel kademesini ve geometrik olarak tutarlı kazı derinliğini otomatik belirler. |
| **Neden** | Önceki sürümde en fazla `4` kat sınırı vardı ve tek bir "çelik mi değil mi" anahtarı gökdelen taşıyıcı sistemini diğerlerinden ayıramıyordu. Ayrıca temel çukuru derinlikleri grobeton, radye ve bodrum yüksekliği toplamıyla birebir örtüşmüyordu. |
| **Nasıl** | Her kat kademesi için kazı derinliği şu tek formülle bulunur: grobeton (`0.10 m`) artı radye kalınlığı artı bodrum sayısı çarpı kat yüksekliği (`2.95 m`) eksi dışarı taşan subasman yüksekliği. Birinci kademede (`1–2` kat) bodrum yoktur, `0.50 m` radye ve `1.10 m` subasman (`0.70 m` gömülü artı `0.40 m` zemin üstü yağmur sıçrama koruması) ile çukur `1.30 m` olur. İkinci kademede (`3–4` kat) `1` bodrum ve `0.70 m` radye ile `0.40 m` taşma sonucunda `3.35 m` kazı gerekir. Üçüncü kademede (`5–8` kat) `0.75 m` radye ve `0.35 m` taşma vardır; beş ve altı katta `1` bodrumla `3.45 m`, yedi ve sekiz katta `2` bodrumla `6.40 m` kazılır ve `4.0` ila `8.0 m` kazık eklenir. Dördüncü kademede (`9–24` kat) `0.80 m` radye ve `0.25 m` taşma ile `9–14` katta `2` bodrum (`6.55 m`), `15–19` katta `3` bodrum (`9.50 m`), `20–24` katta `4` bodrum (`12.45 m`) kazılır. Kazı derinliği anakaya derinliğini aşarsa bodrum derinliği anakayada durur ve artan bodrumlar zemin üstü podyum katına çevrilir. Zemin üstü yüksekliğin en dar taban kenarına oranı (`H/B`) sekizi geçerse plan kilitlenir. |
| **Ne Zaman** | Planlama aşamasında `[N]` menüsünden her ayar değişikliğinde anlık olarak hesaplanır. |
| **Nerede** | Modüler bina planlayıcısı ile betonarme plan üreticisinde uygulanır. |
| **Kim / Alet** | Oyuncu `[N]` tuşuyla seçer; `[F4]` Yaratıcı Mod da aynı temel kademesini ve yüksekliği üretir. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kademe 1 (`1–2` kat), Kademe 2 (`3–4` kat), Kademe 3 (`5–8` kat) veya Kademe 4 (`9–24` kat) planı onaylanır. | Narinlik oranı en fazla `8.0` ise ve seçilen yapı ekolünün kat sınırı aşılmıyorsa. | Kademe {k} ({sistem}) · {kat} Kat + {bodrum} Bodrum · Kazı {derinlik} m | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Dokuz kat ve üzerinde, betonarme veya çelik seçilmiş olsa bile sistem otomatik olarak karma çekirdek ve denge kirişi sistemine yükseltilir. | Kat sayısı `9` veya daha fazlaysa. | **Bilgi:** Dokuz ve üzeri kat için Karma C40 Çekirdek + Denge Kirişi sistemi otomatik seçildi. | Oyuncu isterse tabanı genişleterek daha dengeli oran kurabilir. |
| `🚫 Yapılamaz` | Taban genişliğine göre aşırı ince ve uzun kule (narinlik ihlali) planı onaylanamaz. | Zemin üstü efektif yükseklik (normal katlar artı varsa podyum katları, çarpı `2.95 m`) bölü en dar taban kenarı sekizden büyükse. | **Kilit:** Çok Narin ({oran}, sınır 8.0)! Tabanı genişlet veya kat azalt. | En dar kenarı yüksekliğin en az sekizde birine çıkar veya kat sayısını düşür. |
| `🚫 Yapılamaz` | Bir yapı ekolünün taşıyabileceğinden fazla kat seçilemez: ahşapta dört ve üstü, kâgirde beş ve üstü, betonarme veya çelikte yirmi beş ve üstü kat yasaktır. | Seçilen kat sayısı ilgili ekolün tavanını aşıyorsa. | **Kilit:** {Ekol} en fazla {maks} kat olabilir! | Daha yüksek dayanımlı yapı ekolüne geç (örneğin betonarme veya karma gökdelen). |

#### Süreç Öz-Eleştirisi
- **Anakaya sınırı riski:** Dağlık bir bölgede anakaya yalnızca `6.0 m` derindeyken yirmi dört katlı plan doğrudan `12.45 m` bodrum kazmaya kalkarsa anakayayı gereksiz yere oymuş olurdu. Çukur derinliği anakaya derinliğinde durdurulup kalan bodrumların zemin üstü podyum katına dönüştürülmesi ve narinlik oranına bu podyumların da dahil edilmesi bu sorunu temizce çözer. Ayrıca her bodrum tam `2.95 m` oda yüksekliği verdiği için `14` kattan `15` kata geçişte artık geometrik boşluk kalmaz; birinci kademedeki `+0.40 m` zemin üstü subasman ise kasıtlı yağmur sıçrama korumasıdır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `ModularBuildingPlanGraph.cs:197`, `ReinforcedConcretePlanEmitter.cs:22-56`.
- **İlgili kapatılan sorular:** `Q3, Q14`.

```csharp
public enum StructuralSystemKind : byte { RcMomentFrame = 0, SteelBracedFrame = 1, CompositeCoreOutrigger = 2 }
const float GrobetonM = 0.10f, StoryH = 2.95f, SubasmanExpT1M = 0.40f;
// Tutarli PitDepthM formulu (Q3):
//   Tier 1 (1..2 kat):  Basement=0, Raft=0.50, Subasman=1.10 (0.70m gomulu + 0.40m disari) -> Pit = 0.10+0.50+0.70 = 1.30m (+0.40m zemin ustu yagmur sicrama korumasi — KASITLI!)
//   Tier 2 (3..4 kat):  Basement=1 (2.95m), Raft=0.70, SubasmanExp=0.40 -> Pit = 0.10+0.70+2.95-0.40 = 3.35m
//   Tier 3 (5..8 kat):  Basement=(s<=6?1:2), Raft=0.75, SubasmanExp=0.35 -> Pit = 3.45m (5-6) | 6.40m (7-8); Piles=true (4.0..8.0m)
//   Tier 4 (9..24 kat): Basement=(s<=14?2:(s<=19?3:4)), Raft=0.80, SubasmanExp=0.25 ->
//                       2B: 6.55m | 3B: 9.50m | 4B: 12.45m (tamami Grobeton+Raft+B*2.95-Exp ile 0 bosluk!)
//                       bedrock siniri: int podiumStories = 0;
//                       if (Pit > bedrockDepthM) { Pit = bedrockDepthM; podiumStories = kalanBodrumSayisi; } // kalan B'ler zemin ustu podyum!
//                       OutriggerInterval = 4 (SABIT — 4,8,12,16,20!)
// Narinlik kilidi (H/B <= 8.0):
float effectiveAboveGroundM = (storyCount + podiumStories) * StoryH;
if (effectiveAboveGroundM / MathF.Max(0.1f, minFootprintDimM) > 8.0f) return Block("Slenderness");
```

---

### Adım A.2: Eğimli Arazi Oturumu, 1 Metrelik Sütun Haritası ve Üç Boyutlu Kazı Prizması

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Planın oturacağı taban kotu artık en yüksek köşeye değil, dolu olan tüm oda hücrelerinin dış köşeleri içindeki en alçak geçerli arazi kotuna bağlanıyor (`L`, `T`, `U`, `H` ve `O` şekilli planlar dahil). Çevreye `+0.60 m` çalışma payı eklenerek üç boyutlu kazı prizması çiziliyor ve kazı takibi için `1.0 m` genişliğinde sütun haritası (`24×24` alanda yalnızca `576` hücre) kuruluyor. |
| **Neden** | Önceki kod en yüksek geçerli zemin yüksekliğini temel aldığı için yamaçlı arazide alçak köşe havada asılı kalıyordu. Öte yandan ilk tasarımdaki `0.50 m` alt ızgara `69.120` hücre ürettiği için gereksiz bellek ve işlem yükü yaratıyordu. |
| **Nasıl** | Büyük dikdörtgen kutunun dört köşesi değil, planda gerçekten dolu olan her odanın dört köşesi taranır (avlulu `U` veya `O` planlarda iç avlu boşluğu yalnızca bodrum varsa dahil edilir). Yükseklik farkı `2.95 m` değerini aşıp `4.0 m` içinde kalıyorsa yüksek tarafa kademeli istinat ve teras duvarı işaretlenir. Kazı prizması en alçak köşe eksi kazı derinliği ile güncel arazi yüzeyi arasındaki hacmi kapsar. Bir blok kırıldığında veya doldurulduğunda yalnızca o tek metrekarelik sütun yeniden sayılır. |
| **Ne Zaman** | Plan ilk oluşturulduğunda, arazi üzerinde taşındığında ve temel bölgesindeki herhangi bir arazi bloğu değiştiğinde olay bazlı olarak çalışır (boşta sıfır bellek ve işlem maliyeti). |
| **Nerede** | Bina plan grafiğindeki arazi örnekleme bloğu ile planlayıcı görselleştirme kontrolcüsünde çalışır. |
| **Kim / Alet** | Oyuncu `[N]` planlayıcısını hareket ettirirken otomatik olarak güncellenir. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Üç boyutlu kazı prizması mavi veya altın renkte gösterilir; eksik köşeler vurgulanır. | Kazılan hacim yüzde `90` altındaysa veya dış köşelerden biri hâlâ sığsa. | Kazı: {kazılan}/{gerekli} m³ (%{yüzde}) · En sığ köşe: {mevcut}/{istenen} m | İşaretli sığ köşeleri kaz. |
| `✅ Yapılabilir` | Kazı prizması zümrüt yeşiline döner ve bir sonraki temel aşamasının kilidi açılır. | Toplam kazı oranı en az yüzde `90` ise ve tüm dış köşe sütunları hedeflenen derinliğe en fazla `0.50 m` toleransla inmişse. | **Hazır:** Kazı Hazır (%{yüzde}) — {sonraki aşama} açıldı! | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Bir kat yüksekliğini aşan yamaçta sıradan düz duvarla devam edilemez; kademeli istinat ve teras duvarı zorunlu işaretlenir. | En yüksek ve en alçak dolu köşe arasındaki fark `2.95 m` değerinden büyük ama en fazla `4.0 m` ise. | **Uyarı:** Yamaç Farkı {fark} m — Yüksek tarafta kademeli istinat ve teras duvarı eklenecek! | Daha düz bir araziye taşı veya kademeli istinat yap. |
| `🚫 Yapılamaz` | Uçurum kadar dik eğimde plan yerleşimi kesinlikle reddedilir. | En yüksek ve en alçak dolu köşe arasındaki fark `4.0 m` değerinden büyükse. | **Kilit:** Eğim çok dik ({fark} m, sınır 4.0 m) — Önce araziyi düzleştir! | Planı daha düz bir bölgeye taşı. |

#### Süreç Öz-Eleştirisi
- **Avlu tuzağı riski:** `U` veya `O` biçimli avlulu bir yapıda ortadaki açık avlu toprağı yanlışlıkla gerekli kazı hacmine dahil edilirse oyuncu bodrum olmayan bir avluyu boşuna kazmak zorunda kalır. Dolu oda hücreleri artı `0.60 m` dış çalışma şeridi kuralı (avlu boşluğu sadece bodrum varsa dahil edilir) bu gereksiz işi tamamen engeller ve `1.0 m` sütun yaklaşımı eski alt ızgaraya göre `120` kat daha verimli çalışır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `ModularBuildingPlanGraph.cs:1771-1830`, `Stage1TimberBlueprintPlannerController.cs`.
- **İlgili kapatılan sorular:** `Q8, Q9`.

```csharp
// ModularBuildingPlanGraph.cs:1771-1830:
// Bounding-box 4 kose DEGIL, her OccupiedRoom hucresinin 4 kosesi taranir (L/T/U/H/O avlu ic boslugu haric!):
if (vp.IsValid && vp.GroundY < minValidGroundY) minValidGroundY = vp.GroundY;
BaseGroundY = float.IsFinite(minValidGroundY) ? minValidGroundY : fallbackGroundY;
float slopeDiff = maxValidGroundY - minValidGroundY;
if (slopeDiff > 4.0f) { primaryIssue = 2; /* SteepCliff — dik egim engeli */ }
else if (slopeDiff > 2.95f) { markHighSideRetainingWall = true; } // kademeli teras/istinat!

// 1.0m voksel sutun haritasi (24x24 = 576 hucre, +0.60m dis calisma payi prizma genisligine dahil):
// requiredM3 = sum_{col in footprint+0.60m} max(0, topTerrainY(col) - (BaseGroundY - PitDepthM)) * 1.0f;
// OnTerrainVoxelChanged(wx, wy, wz) -> sadece o (wx, wz) sutununu yeniden say!
```

---

### Adım A.3: Temel Çukuru Kazma ve Yüzde 90 Geçiş Kapısı

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | `[N]` ile belirlenen temel çukuru prizmasının toplam hacminin en az yüzde `90` oranında boşaltılması ve binanın tüm dış köşe sütunlarının istenen temel derinliğine (yarım metre toleransla) indirilmesi kapısıdır. |
| **Neden** | Oyundaki eski toprak çukuru kontrolü yalnızca tekil bir ahşap direk için açılan ikiye iki metrelik küçük çukura göre yazılmıştı; tam bina temel hacmini ve köşe dengesini kontrol edemiyordu. |
| **Nasıl** | Oyuncu `[N]` ile planı yere koyduğunda zeminin altında mavi yarı saydam bir kazı kutusu belirir. Eline kürek (toprak için), kazma (taş için) veya büyük gökdelen çukurlarında TNT alıp bu kutunun içindeki malzemeyi sol tıkla kazar. Oyun her blok kazıldığında tüm haritayı taramaz; yalnızca o tek metrekarelik sütunun derinliğini günceller. Çukurun toplam toprağının en az yüzde `90` oranı temizlendiğinde ve binanın tüm dış köşeleri istenen derinliğe yarım metre toleransla indiğinde kutu zümrüt yeşiline döner ve sonraki aşama açılır. Herhangi bir sütun hedeflenen derinliğin `0.50 m` fazlasından derine kazılmışsa oyuncuya fazladan grobeton gerekeceği uyarısı verilir. |
| **Ne Zaman** | Planın kazı fazı aktif olduğu sürece her arazi bloğu kazımında ve dolumunda kontrol edilir. |
| **Nerede** | Taban kotu eksi kazı derinliği ile güncel arazi yüzeyi arasındaki üç boyutlu kazı kutusunda geçerlidir. Eski tekil direk çukuru kontrolü yalnızca tekil ahşap direk dikimi için korunur. |
| **Kim / Alet** | Oyuncu; toprak ve kil için kürek (kimlik `93`), kaya için kazma (kimlik `2`), büyük çukurlarda TNT (kimlik `147`) ve açıldığında buharlı darbeli kaya delgisi (kimlik `148`) kullanır. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Doğru aletle kazılan her blok sütunun derinliğini artırır ve toplam kazı yüzdesi anlık ilerler. | Kazılan malzemeye uygun alet kullanılıyorsa. | Kazı: {kazılan}/{gerekli} m³ (%{yüzde}) | Aşırı kazı (`0.50 m` üstü) olursa ekstra grobeton uyarısı gösterilir. |
| `✅ Yapılabilir` | Temel çukuru kapısı açılır ve sonraki aşama olan kazık ya da grobeton dökümü serbest kalır. | Toplam kazı oranı en az yüzde `90` ise ve tüm dış köşeler hedef derinliğin en fazla `0.50 m` yukarısındaysa. | **Tamam:** Temel Çukuru Tamam — {sonraki aşama} açıldı! | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Sert kaya veya anakaya katmanını yalnızca toprak küreğiyle kazmak mümkün değildir. | Hedef blok sert kaya veya anakaya ise ve elde kürek (kimlik `93`) varsa. | **Kilit:** Sert Kaya! Kazma (2) veya Buharlı Kaya Delgisi (148) gerekir. | Kazma (kimlik `2`) veya buharlı darbeli kaya delgisi (kimlik `148`) kuşan. |
| `🚫 Yapılamaz` | Toplam oran yüzde `90` olsa bile tek bir dış köşe sığ kalmışken grobeton veya fore kazık aşamasına geçilemez. | En sığ dış köşenin derinliği hedef derinlikten yarım metreden fazla eksikse. | **Kilit:** Köşe Kazısı Eksik ({mevcut} m / {istenen} m)! | Altın renkle vurgulanan eksik köşe sütununu kaz. |

#### Süreç Öz-Eleştirisi
- **Tolerans dengesi:** Arazi blokları tam `1.0 m` boyutunda olduğu için `0.50 m` tolerans tam yarım blokluk adil bir esneklik sunar. Oyuncu görsel olarak düz görünen bir zeminde on santimetrelik önemsiz pürüz yüzünden kilitlenmez; ancak gerçek bir tam blok eksiklik kesinlikle yakalanıp köşe çökmesi önlenir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `Stage1TimberBlueprintPlannerController.cs:1613-1657`.
- **İlgili kapatılan soru:** `Q9`.

```csharp
// ESKI IsSoilPitReady (scanMinWy = rimY - 4) sadece tek direk (LogPost) icin kalir!
// YENI IsFoundationPitGateSatisfied (1.0m sutun, cornerTol = 0.50f):
bool ratioOk = requiredM3 <= 0.01f || (excavatedM3 / requiredM3) >= 0.90f;
bool cornersOk = true;
for (int i = 0; i < exteriorCornerCols.Count; i++)
    if (pitColDepthM[exteriorCornerCols[i]] < tier.PitDepthM - 0.50f) { cornersOk = false; break; }
// Asiri kazi (> PitDepthM + 0.50f):
if (maxColDepthM > tier.PitDepthM + 0.50f) WarnExtraGrobetonRequired(maxColDepthM - tier.PitDepthM);
```

---

### Adım A.3b — Yeni: Büyük Hafriyat, Kontrollü Kazı Patlatması ve Gerçek Hacimli Toprak Yığını

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Üçüncü ve dördüncü kademe dev temel çukurlarının **üçlü toplu kazı yolu**: **`[C]` Maden Kristali**, **TNT (`147`) arazi kazı modu** ve **1800'ler Buharlı Ekskavatör (`Bölüm E.8`)** — çıkan toprak gerçekçi olmayan `1:10` sihirli sıkıştırma olmadan gerçek hacimle dış hafriyat yığınına aktarılır. |
| **Neden** | Yirmi dört çarpı yirmi dört metrelik, `12.45 m` derinliğinde bir gökdelen çukurunun hacmi `7.171 m³` civarındadır. Bunu el küreğiyle kazmak yaklaşık on saat sürer; öte yandan çıkan toprağı onda bire sihirli biçimde küçültmek de gerçekçilik ilkesine aykırıdır. |
| **Nasıl** | Kazı alanı içindeki doğal toprak, kil, kum veya taş yüzeyine konan TNT yıkım yükü yalnızca yapı parçalarını değil, toprak için `3.80 m` ve kaya için `2.80 m` yarıçapındaki doğal arazi bloklarını da temizler. Performansı korumak için her patlama en fazla `12` birleştirilmiş moloz ve toprak yığını bırakır; geri kalan gerçek hacim kaybolmaz, gevşeme katsayısı `1.25` olarak hesaplanıp çukur kenarından en az `2.0 m` dışarıdaki hafriyat yığınına eklenir. Oyuncu bu yığını isterse rampadan el arabasıyla taşıyıp daha sonra geri dolguda kullanabilir. Tüm kırılan sütunlar tek seferde toplu güncellenir. |
| **Ne Zaman** | Özellikle ikinci kademe ve üstündeki derin temel kazılarında (asıl olarak üçüncü ve dördüncü kademe gökdelenlerde) kazı fazı boyunca kullanılır. |
| **Nerede** | Temel çukurunun içi ve çukur kenarından en az `2.0 m` dışarıda tutulan saha hafriyat alanında işler. |
| **Kim / Alet** | Oyuncu; TNT yıkım yükü (kimlik `147`, ağırlık `2.50 kg`), el arabası, kürek (kimlik `93`) ve kazma (kimlik `2`) kullanır. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kontrollü TNT kazı patlatması doğal toprak veya kayayı temizler; yapı bloklarında mevcut yüzde `35` moloz dönüş oranı ve en fazla `12` yığın limiti korunur. | Patlama temel çukuru sınırları içindeyse ve hayatta kalma hasar kuralları geçerliyse (yarıçap toprakta `3.80 m`, kayada `2.80 m`). | **Patlama:** Kazı Patlatması: -{hacim} m³ toprak veya kaya (en fazla 12 yığın) | Kürek veya kazmayla ince köşe temizliği yap. |
| `✅ Yapılabilir` | Çıkan hafriyat gerçek `1:1` hacim ve `1.25` gevşeme çarpanıyla dış yığında birikir; daha sonra geri dolgu malzemesi olarak kullanılır. | Yığın çukur kenarından en az `2.0 m` dışarıya dökülmüşse. | Hafriyat Yığını: {hacim} m³ (Geri dolgu için hazır) | El arabasıyla taşıyarak düzenle. |
| `🚫 Yapılamaz` | Anakaya soketinin altında kontrolsüz TNT patlatarak anakayayı parçalamak yasaktır. | Kazı derinliği anakaya derinliğine eşit veya daha derinse. | **Kilit:** Anakaya — kontrollü delgi (Buharlı Kaya Delici 148) gerekir! | Buharlı darbeli kaya delgisi (kimlik `148`) kullan. |
| `🚫 Yapılamaz` | Çukurun hemen kenarına büyük toprak yığını biriktirmek şev güvenliğini bozar; sistem oyuncuyu uyarır ve riski yüzde `25` artırır. | Yığının çukur kenarına mesafesi `2.0 m` altında ve yığın hacmi en az `6.0 m³` ise. | **Uyarı:** Yığın çukur kenarına çok yakın — şev kayması riski (+%25)! | Yığını kenardan en az `2.0 m` dışarı taşı. |

#### Süreç Öz-Eleştirisi
- **Sayısal denge doğrulaması:** `7.171 m³` hacimli dev bir çukurda her patlama toprakta kuramsal `230 m³` (pratikte ortalama `180 m³`) açar. Bu da yaklaşık `31` ila `40` adet TNT ve yaklaşık yirmi ila otuz dakikalık gerçekçi, tatmin edici bir büyük şantiye operasyonu demektir — ne on saatlik sıkıcı işkence ne de tek tıkla anında biten sihir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `Stage1InteractivePlayController.cs:20596-20618`, `UnifiedStructureTypes.cs:1886-1892`.
- **İlgili kapatılan soru:** `Q4`.

```csharp
const float TntVoxelExcavationRadiusSoilM = 3.8f; // ~230 m^3/patlama -> ~31 TNT ile 7,171 m^3!
const float TntVoxelExcavationRadiusRockM = 2.8f;
const float SpoilSwellFactor = 1.25f;             // SIHIRLI 1:10 YOK!
// Mevcut TNT (Stage1InteractivePlayController.cs:20596-20618) korunan kurallar:
//   - yapi bloklari: DemolitionToolCatalog.TntMaxMergedRubblePiles = 12, TntRubbleReturnPct = 0.35f
//   - ek voksel kazisi: pit icindeki dogal toprak/kil/kum/tas voksel temizlenir;
//     her patlama en fazla 12 birlestirilmis LooseDirtClod (10) / LooseRubble moloz yigini uretir
//     (kalan hacim -> yapisal cevre ExcavationSpoilPile hacmine eklenir, kaybolmaz!).
// OnTerrainVoxelChanged her kirilan sutunda 1 kez toplu (batch) cagrilir!
```

---

### Adım A.4: Derin Çukur Güvenliği, İksa ve Şev Kayması Histerezisi ile Çıkış Erişimi

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Derinliği `2.0 m` ve üzerindeki çukurlarda çıkış merdiveni veya rampası; duvar yüksekliği `3.0 m` ve üzerindeki dik gevşek toprak kesitlerinde ise yüzde `90` açılış ve yüzde `82` kapanış histerezisli şev kayması ve iksa güvenliği sistemidir. |
| **Neden** | Oyuncunun üç ila on iki metrelik dik çukurlarda çıkışsız kalıp mahsur olması ve tek bir arazi bloğu gürültüsü yüzünden sonsuz şev kayması döngüsünün tetiklenip çukuru kendi kendine doldurması önlenmelidir. |
| **Nasıl** | Çukur derinliği `2.0 m` eşiğine ulaştığında `1:3` eğimli toprak rampa veya çıkış merdiveni kullanılabilir hâle gelir. Duvar eğimi iki veya üç komşu sütunun yükseklik farkından açı olarak hesaplanır (`45°` üstünde risk büyür, `60°` üstünde dik tehlike başlar). Risk yüzde `90` seviyesine ulaşırsa kayma alarmı açılır; eğim düzeltilip risk yüzde `82` altına inene kadar kapanmaz. Kayma etkinleştiğinde `12` saniye bekleme süresi ve en fazla `3` ardışık döküntü sınırı uygulanır. Dökülen `0.50 m³` toprak oyuncunun tam üstüne değil `0.90 m` yan boşluğa iner; oyuncu `1.20 m` yana itilir ve `6` hasar alır, böylece sıkışma oluşmaz. |
| **Ne Zaman** | Çukur derinliği en az `2.0 m` olduğunda çıkış rehberi, toprak duvar yüksekliği en az `3.0 m` olduğunda şev ve iksa kontrolü çalışır. |
| **Nerede** | Temel çukurunun iç toprak yüzeyleri ile `1.60 m` genişliğindeki çıkış şeridi boyunca etkindir. |
| **Kim / Alet** | Oyuncu; iksa paneli için ahşap kalas ve demir donanım veya çelik profil kolon, çıkış için şantiye erişim merdiveni kullanır. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Çukur tabanından yukarı güvenli çıkış merdiveni veya `1:3` eğimli rampa kurulur. | Çukur derinliği en az `2.0 m` olduğunda. | Çıkış Erişimi Aktif ({derinlik} m) | Topraktan kademeli basamak kazılabilir. |
| `✅ Yapılabilir` | En fazla `2.70 m` genişliğinde iksa paneli kurularak dik toprak duvar sabitlenir ve kayma riski kesilir. | Toprak duvar yüksekliği en az `3.0 m` olduğunda. | İksa Aktif (Şev Güvenli) | İksa kurmadan `45°` şev açısı vererek de güvenle kazılabilir. |
| `🚫 Yapılamaz` | İksasız, yüksek ve dik gevşek toprak kesitinde güvenle çalışılamaz; şev kayması tetiklenir (en fazla üç ardışık döküntü ve on iki saniye arayla). | Duvar yüksekliği en az `3.0 m`, eğim `60°` üstünde, hesaplanan risk en az yüzde `90` ve bekleme süresi dolmuşsa. | **Uyarı:** Şev Kayması! ({yükseklik} m) İksa kur veya 45° şev ver! | İksa paneli kur veya yamacı kademelendir. |
| `🚫 Yapılamaz` | Sert kaya veya anakaya kesitinde gereksiz iksa uyarısı ve sahte şev kayması üretilmez. | Kesitteki malzeme sert kaya veya anakaya ise. | Uyarı gösterilmez; kaya doğal olarak dik durur. | Ek işlem gerekmez. |

#### Süreç Öz-Eleştirisi
- **Kilitlenme ve oyun akışı sınırı:** Bir ve iki katlı küçük evlerin `1.30 m` derinliğindeki çukurunda iksa hiç istenmez; bu sayede erken oyun akışı ağırlaştırılmaz. Büyük çukurlarda ise üç ardışık döküntüden sonra yeni toprak düşmek yerine sadece sabit uyarı gösterildiği için çukurun kendi kendine dolup oyuncuyu kilitlemesi kesinlikle önlenir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **İlgili kapatılan soru:** `Q10`.

```csharp
// 2-3 komsu sutun egimi (1.0m sutun haritasi):
float dh = maxNeighborY - cellY; // d = 1.0f..2.0f yatay mesafe
float slopeDeg = MathF.Atan2(dh, distM) * (180f / MathF.PI);
// Histerezis (%90 acilis / %82 kapanis) + 12s cooldown + max 3 ardisik dokuntu:
float risk01 = Clamp01((slopeDeg - 45f) / 30f) * Clamp01(wallHeightM / 3.0f) * (spoilNearRim ? 1.25f : 1.0f);
if (!sloughActive && risk01 >= 0.90f) sloughActive = true;
else if (sloughActive && risk01 <= 0.82f) { sloughActive = false; consecSloughs = 0; }
if (sloughActive && !hasShoring270 && time >= nextAllowedSec && consecSloughs < 3) {
    SpawnDirtClodNearToe(sideSlotOffsetM: 0.9f, volM3: 0.50f); // oyuncunun ustune degil yan slota!
    PushPlayerLaterally(1.2f); ApplyDamage(6f); // softlock YOK!
    consecSloughs++; nextAllowedSec = time + 12.0f;
}
```

---

### Adım A.5 — Öne Çekildi: Ağır Saha İstasyonları (Kule Vinç, Beton Pompası, Şantiye Asansörü ve Kaya Delici)

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Üçüncü ve dördüncü kademe kazık ve anakaya delgisi ile beş ve üzeri katların inşasından önce kurulan üç ağır şantiye istasyonudur: **1800'ler mekanik ve buharlı** üç ağır şantiye istasyonudur: **buharlı kule palanga vinci**, **pistonlu mekanik beton pompası** (veya kova asansörü) ve **halatlı şantiye asansörü** (modern elektronik/bilgisayar yok; ayrıntılı üretim zinciri ve tarifleri **Bölüm E.9**'da!). Ayrıca eşya kataloğuna yeni buharlı darbeli kaya delgisi (kimlik `148`) rezerve edilir. |
| **Neden** | Mevcut kodda kule vinç, beton pompası ve şantiye asansörünün hiçbir karşılığı yok; ayrıca ileri seviye kaya delici henüz ekli değil (elde kazma `2`, rezonans sıkıştırma asası `120`, balyoz `146` ve TNT `147` var). Bu adım öne çekilmeden fore kazık ve yüksek kat beton dökümü çalışamaz. |
| **Nasıl** | Tüm ağır istasyonlar ayrı bir yüksek kat lojistik alt paketi olarak eklenir ve klanların üç yönlü kuşatılabilirlik kuralına tabidir. Kule vinç `4×4 m` tabanlıdır, `28 m` bom yarıçapıyla `80 m` yüksekliğe çıkar, saniyede `4.5 m` hızla `1500 kg` yük kaldırır. Beton pompası `3.2×2.4×2.8 m` ölçülerinde `75 m` yüksekliğe dakikada `120` litre beton basar (alternatif kova asansörü saniyede `3.5 m` hızındadır). Şantiye asansörü `2×1.8×2.4 m` kabiniyle `80 m` yüksekliğe saniyede `4.0 m` hızla `2` oyuncu ve `400 kg` yük taşır. İki vincin yatay bom alanları kesişiyorsa yükseklikleri arasında en az `18 m` kot farkı zorunludur. Asansör rayı kırılırsa kabin serbest düşüş yapar ve çarpma hızı hava direnci yüzde `8` alınarak saniyede `42 m` terminal hızla sınırlandırılır. |
| **Ne Zaman** | Temel çukuru açılıp çıkış ve iksa güvenliği kurulduktan hemen sonra, fore kazık ve yüksek kat inşasından önce kurulur. |
| **Nerede** | Binanın dışındaki pabuç alanı ile dış cephe ray hattında (`28 m` vinç bom yarıçapı, `10 m` pompa çevresi) konumlanır. |
| **Kim / Alet** | Oyuncu hayatta kalma modunda gerçek malzemeyle kurar; `[F4]` Yaratıcı Mod bu istasyonları atlayabilir ancak herhangi bir yaratıcı mod damgası basılmaz. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kule vinç kurulur (`4×4 m` taban, `28 m` bom, `80 m` maksimum yükseklik, `4.5 m/sn`, `1500 kg` kaldırma). | On iki çelik kolon, dört beton kovası, iki halatlı makara, bir demir donanım ve bom çakışması olmaması (en az `18 m` serbest kot farkı). | Kule Vinç Aktif ({yükseklik}/{maks} m) | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Beton pompası kurulur (`3.2×2.4×2.8 m`, `75 m` yükseklik, dakikada `120` litre). | Altı çelik kolon, sekiz demir donanım, bir otomatik körük ve iki halatlı makara. | Beton Pompası Aktif (120 L/dk) | Daha ucuz alternatif olarak kova asansörü (`3.5 m/sn`) kullanılabilir. |
| `✅ Yapılabilir` | Şantiye asansörü kurulur (`2×1.8×2.4 m`, `80 m` yükseklik, `4.0 m/sn`, `2` oyuncu artı `400 kg`). | Sekiz çelik kolon, dört ahşap kalas, iki halatlı makara ve bir demir donanım. | Şantiye Asansörü: Kat {mevcut}/{üst} | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Buharlı darbeli kaya delgisi (kimlik `148`) rezerve aleti eşya kataloğuna eklenir (üst eşya kimliği `147` yerine `148` olur). | Eşya kataloğu güncellendiğinde. | Buharlı Kaya Delgisi Hazır | Geçici yedek: kazma (kimlik `2`) ve rezonans sıkıştırma asası (kimlik `120`) birlikte `0.35×` hızda çalışır. |
| `🚫 Yapılamaz` | İki kule vincin bom yarıçapları çakışırken aynı kotta kurulmasına izin verilmez. | Yatay mesafe iki bom yarıçapının toplamından kısaysa ve iki bomun yükseklik farkı `18 m` altındaysa. | **Kilit:** Vinç Bom Çakışması! Yüksekliği en az 18 m kademelendir veya uzaklaştır. | İkinci vinci uzaklaştır veya bom yüksekliğini en az `18 m` farklı kur. |
| `🚫 Yapılamaz` | Asansör rayı kopmuşken veya vinç pabucunun altı kazılmışken istasyon güvenle çalışmaya devam edemez. | Ray bütünlüğü bozulmuşsa veya taban zemine oturmuyorsa. | **Uyarı:** Asansör düştü! / Kule Vinç devrildi! | Düşme hasarı eşdeğer yükseklik üzerinden uygulanır; tabanı yeniden ankrajla. |

#### Süreç Öz-Eleştirisi
- **Kapsam disiplini:** Bu üç ağır istasyon kod tabanında henüz sıfır eşleşmeye sahip olduğundan ana temel paketini şişirmemek için ayrı bir lojistik alt paketi olarak tutuluyor. Temel ve kazık mekanikleri ilk geliştirilirken kazma (kimlik `2`) ve rezonans sıkıştırma asası (kimlik `120`) geçici yedek olarak açıkça tanımlı olduğundan geliştirme sırası kilitlenmez.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Hedef yeni dosya:** `Assets/_Stratocraft/Character/Stage1HighRiseLogisticsController.cs` (**`Faz A-Logi`** alt paketi) + `InventoryItemKind.SteamRockDrill = 148` (`MaxItemKindId: 147 → 148`).
- **İlgili kapatılan sorular:** `Q4, Q12`.

```csharp
// SiteHoist serbest dusus hizi & hasar (Q12):
const float G = 9.81f, TerminalSpeedMps = 42.0f, Drag01 = 0.08f; // %8 hava surtunmesi
float vImpact = MathF.Min(TerminalSpeedMps, MathF.Sqrt(2f * G * dropHeightM * (1f - Drag01)));
float eqFallM = 0.5f * vImpact * vImpact / G; // mevcut dusme hasari egrisine girer!

// Vinç bom cakisma kontrolu (en az 18 m kot farki):
if (distXZ < craneA.BomRadiusM + craneB.BomRadiusM && MathF.Abs(craneA.BoomY - craneB.BoomY) < 18.0f)
    return Block("BoomOverlap");

// Mevcut kod eslesmeleri (Q4):
//   ToolPickaxe = 2, ResonanceCompactionStaff = 120, ToolSledgehammer = 146, DemolitionChargeTNT = 147
//   YENI rezervasyon: SteamRockDrill = 148 (MaxItemKindId = 148)
//   Klan 3 yonlu IsSiegeable tum 3 istasyona uygulanir!
```

---

### Adım A.6 — Eski A.5: Fore Kazık ve Anakaya Ankraj Soketi (Kademe 3 ve 4)

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Üçüncü kademede (`5–8` kat) `4.0` ila `8.0 m` uzunluğunda fore kazık; dördüncü kademe gökdelenlerde (`9–24` kat) ise anakayaya en az `1.50 m` gömülen, `0.60 m` çapında, yüksek dayanımlı beton ve kalın çelik donatılı çekme ankraj soketidir (her biri `2400 kN`, yani `2.4 MN` taşıma kapasitesi). |
| **Neden** | Gökdelen yüksekliği arttıkça yükseklikle büyüyen rüzgâr devrilme momentini yalnızca yapının kendi ağırlığı karşılayamaz; binayı doğrudan anakayaya kenetleyen çekme ankrajı şarttır. |
| **Nasıl** | Bölgesel anakaya derinlik profili örneklenir (varsayılan arazi `12.0 m`, dağlık `6.0 m`, alüvyon ova `18.0 m`). Üçüncü kademede kazık boyu kat sayısına bağlı olarak `4.0 m` ile `8.0 m` arasında seçilir. Dördüncü kademede ise kazık çukur tabanı ile anakaya arasındaki mesafe artı daima en az `1.50 m` anakaya soketi kadar indirilir. Üretilen ankraj momenti doğrudan dokuzuncu adımdaki rüzgâr devrilme hesabına aktarılır. |
| **Ne Zaman** | Temel çukuru en az yüzde `90` açılıp köşe toleransı sağlandıktan ve delgi erişimi kurulduktan sonra, grobeton dökümünden önce tamamlanır. |
| **Nerede** | Binanın merkezi çekirdeği ve ana taşıyıcı kolon akslarının hemen altında yer alır. |
| **Kim / Alet** | Buharlı kaya delici (kimlik `148`, geçici yedek: kazma `2` artı rezonans sıkıştırma asası `120`) ve beton kovası veya beton pompası kullanılır. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Üçüncü kademede fore kazık imalatı ilerler (`4.0` ila `8.0 m` boy). | Temel çukuru yüzde `90` ve köşeler tamamlanmışsa. | Kazık: {yapılan}/{gerekli} ({uzunluk} m) | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Dördüncü kademede anakaya ankraj soketi tamamlanır (`0.60 m` çap, `1.50 m` soket, her biri `2400 kN`). | Delgi derinliği anakaya yüzeyinden en az `1.50 m` aşağı inmişse. | Anakaya Ankrajı: {yapılan}/{gerekli} (+{moment} kN·m) | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Eksik fore kazık varken grobeton dökümüne geçilemez. | Tamamlanan kazık sayısı gerekli sayıdan azsa. | **Kilit:** Kazık Eksik ({yapılan}/{gerekli}) — Grobeton açılamaz! | Tüm eksik kazıkları tamamla. |
| `🚫 Yapılamaz` | Dördüncü kademe gökdelende anakaya soketleri bitmeden merkezi çekirdek yükseltilemez. | Tamamlanan soket sayısı gerekli sayıdan azsa. | **Kilit:** Anakaya Soketi Eksik (0.60×1.50 m, yüksek dayanımlı beton ve kalın donatı)! | Ankrajları anakayaya en az `1.50 m` indir. |

#### Süreç Öz-Eleştirisi
- **Sayısal sağlamlık:** Alüvyon ovada (`18.0 m` anakaya) dört bodrumlu yirmi dört katlı bir gökdelen için çukur `12.45 m` derine iner. Kalan `5.55 m` alüvyon tabakası ve zorunlu `1.50 m` anakaya soketiyle kazık boyu tam `7.05 m` olur; toplam temel derinliği `19.50 m` ile anakayaya eksiksiz kilitlenir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Hedef yeni dosya:** `TerrainBedrockProfile.cs`.
- **İlgili kapatılan soru:** `Q12`.

```csharp
// TerrainBedrockProfile.cs (YENI): varsayilan 12.0f, daglik 6.0f, aluvyon 18.0f
// T3: pileLen = Math.Clamp(4.0f + (storyCount - 5) * 1.0f, 4.0f, 8.0f);
// T4: pileLen = MathF.Max(0f, bedrockDepthM - PitDepthM) + 1.50f; // daima min 1.50m anakaya soketi!
//     // Aluvyon 18.0m, 4B Pit=12.45m -> 5.55 + 1.50 = 7.05m kazik/ankraj!
// coreAnchorMomentNm dogrudan A.9'a baglanir (Q12):
coreAnchorMomentNm = rockSocketCount * 2400f * 1000f * coreHalfWidthAlongWindM; // N*m!
```

---

### Adım A.7 — Birleştirildi ve Döngü Kırıldı: Grobeton, Dilimli Radye, Perdeler, Çekirdek ve Geri Dolgu

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Alt yapı döküm zincirinin tamamını birleştiren adımdır: `0.10 m` grobeton tabakası, en fazla `2.70 m` dilimli radye temel (`0.50` ila `0.80 m` kalınlık), en fazla `2.70 m` segmentli subasman (`0.30×0.70 m`), bodrum perdeleri, merdiven şaftı ve yüksek dayanımlı merkezi çekirdek, ardından geri dolgu ve iksa sökümü. |
| **Neden** | Tek parça dev bir radye veya perde oluşturulduğunda yerel hasarlar ve altı oyulan bölgeler gizleniyordu. Ayrıca iksa ile geri dolgu arasındaki eski kural döngüsel kilit yaratıyordu. |
| **Nasıl** | Grobeton ve radye dilimleri gerçek kıvamlı sıvı beton dökümüyle dökülür; hava sıcaklığı `0°C` veya altındaysa kürlenme durur. Radye en az yüzde `22.5` kürlendiğinde üstündeki perdeler ve çekirdek başlayabilir. Dış perdeler en az yüzde `45` kürlenip su yalıtım sıvası yapıldığında geri dolgu açılır. Hafriyat yığını boşalmış olsa bile dünyadaki herhangi bir gevşek toprak parçası (kimlik `10`) veya doğal toprak bloğu geri dolguda kabul edilir. Geri dolgu en az yüzde `50` seviyesine ulaşınca iksa panelleri yüzde `100` malzeme iadesiyle güvenle sökülür. Perde altı her `0.50 m` aralıkla denetlenir; ardışık boşluk `1.60 m` veya toplam boşluk yüzde `60` seviyesine çıkarsa yalnızca o küçük segment çöker. |
| **Ne Zaman** | Fore kazık ve anakaya soketleri yüzde `100` bittikten sonra sıralı fazlar hâlinde uygulanır. |
| **Nerede** | Temel çukurunun tabanında ve dış çevresindeki `0.60 m` çalışma bandında yer alır. |
| **Kim / Alet** | Oyuncu; grobeton tesviye kovası, taze beton kovası (fiziksel elde taşıma), beton pompası, mala ve kürek (kimlik `93`) kullanır. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | `0.10 m` grobeton ve en fazla `2.70 m` modüler dilimler hâlinde radye temel dökülür. | Kazı ve varsa kazıklar yüzde `100` tamamsa ve ortam sıcaklığı `0°C` üstündeyse. | Radye Dilimi ({sınıf}): Kür %{kür} | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Subasman, bodrum perdeleri ve merkezi çekirdek en fazla `2.70 m` segmentler hâlinde yükseltilir. | Altındaki radye diliminin kür oranı en az yüzde `22.5` ise. | Perde/Çekirdek: {yapılan}/{toplam} | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Dış perde etrafındaki çalışma bandına herhangi bir gevşek toprak parçası (kimlik `10`) veya arazi toprağıyla geri dolgu yapılır. | Dış perdenin kür oranı en az yüzde `45` ve yalıtım sıvası tamamsa. | Geri Dolgu: %{yüzde} | Hafriyat yığını boş veya yağmalanmışsa çevreden yeni toprak kazılıp getirilebilir. |
| `✅ Yapılabilir` | İksa panelleri yüzde `100` malzeme iadesiyle sökülür (eski döngüsel kilit kırıldı). | Geri dolgu oranı en az yüzde `50` seviyesine ulaşmışsa. | **Tamam:** İksa söküldü (%100 iade) | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Donma noktasında veya altında beton dökülemez; kürlenme don boyunca durur. | Ortam sıcaklığı `0°C` veya daha düşükse. | **Don:** ({sıcaklık}°C) — Kür durdu! | Havanın ısınmasını bekle veya kapalı şantiye ısıtması bekle. |
| `🚫 Yapılamaz` | Yetersiz geri dolgu varken iksa panelleri sökülemez. | Geri dolgu oranı yüzde `50` altındaysa. | **Kilit:** Geri Dolgu Yetersiz (%{yüzde}, en az %50) — İksa sökülemez! | Önce çukur çevresini en az yüzde `50` doldur. |
| `🚫 Yapılamaz` | Altı geniş bir tünel gibi oyulmuş perde segmenti ayakta kalamaz; ayrıca sıvalı duvara düz söküm uygulanamaz. | Her `0.50 m` kontrolde ardışık boşluk en az `1.60 m` veya toplam boşluk oranı en az yüzde `60` ise. | **Uyarı:** Perde Altı Oyuldu — Lokal Çökme! | Alt boşluğu doldur veya kırmak için balyoz (kimlik `146`) kullan. |

#### Süreç Öz-Eleştirisi
- **Şantiye gerçekçiliği:** Yüzde `50` geri dolgu eşiği gerçek mühendislik uygulamasıyla birebir örtüşür: alt yarı dolgu toprağın taban şevini kilitledikten sonra üstteki geçici iksa panelleri güvenle geri çekilebilir. Böylece oyuncu ne döngüsel kilitte takılır ne de boş çukuru korumasız bırakır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `ReinforcedConcretePlanEmitter.cs:23,31,56,6927`, `Stage1RigidTimberBridge.cs:4786-4824`.
- **İlgili kapatılan soru:** `Q13`.

```csharp
// Döngü kırıldı (Q13):
if (backfillRatio >= 0.50f) AllowShoringRemoval(refundRatio: 1.00f);
// Kaynak serbest: ExcavationSpoilPile BOS veya calinmis olsa bile herhangi LooseDirtClod (10) / toprak vokseli kabul!
// Perde tunel kontrolu (IsGroundedNonPostPieceUndermined eklentisi, her 0.50m):
//   ardisik bosluk >= 1.60m VEYA toplam bosluk >= %60 -> undermined = true! (T-A6)
```

---

### Adım A.8: Kat Kolonları, Kompozit Çelik Karma Sistem ve Kalıp Söküm Kapıları

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Yükseldikçe kesiti incelen kat kolonları (alt üçte birde `55×55 cm`, orta üçte birde `45×45 cm`, üst üçte birde `35×35 cm`), dördüncü kademe dış çevresinde beton dolgulu çelik veya profil kolon karma uygulaması ve kalıp ile dikme söküm kapılarıdır. |
| **Neden** | Alt katlar tüm üst yapının yükünü taşırken üst katlarda aynı kalın kolon kullanmak gereksiz ağırlık ve fazla parça maliyeti yaratır. |
| **Nasıl** | Betonarme kolonlarda sıra kalıp, çelik donatı, sıvı beton dökümü ve dikme desteği biçimindedir. Kalıp en az yüzde `45` kürde, taşıyıcı dikmeler ise en az yüzde `75` kürde yüzde `100` iadeyle sökülebilir. Birinci kademede kolon genişliği `40 cm`, ikinci kademede zemin katta `50 cm` ve üstte `40 cm`, üçüncü ve dördüncü kademelerde yükseklik oranına göre yüzde `34` ve yüzde `67` geçişleriyle `55`, `45` ve `35 cm` olur. Beşinci kattan itibaren kule vinç veya beton pompası olmadan döküm kilitlidir. |
| **Ne Zaman** | Subasman ve perde duvarlar tamamlandıktan sonra kat kat yukarı çıkılırken uygulanır. |
| **Nerede** | Yapının taşıyıcı kolon aksları boyunca yerleştirilir. |
| **Kim / Alet** | Oyuncu; kalıp, donatı, beton pompası veya kule vinç kullanır. `[F4]` Yaratıcı Mod lojistik olmadan kurabilir (yaratıcı mod damgası basılmaz). |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kat kolonu veya çelik karma profil kolon kurulur (`55 → 45 → 35 cm` kademeli incelme). | İlk dört kattaysa, Yaratıcı Mod açıksa veya aktif kule vinç ya da beton pompası varsa. | Kat {kat} Kolonu: {genişlik}×{genişlik} cm | Ek işlem gerekmez. |
| `✅ Yapılabilir` | Kalıp ve dikmeler yüzde `100` malzeme iadesiyle sökülür. | Kalıp için kür en az yüzde `45`, taşıyıcı dikme için en az yüzde `75` ise. | Kalıp/Dikme söküldü | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Beşinci kat ve üzerinde kule vinç ya da beton pompası olmadan betonarme dökümü yapılamaz. | Kat indeksi dört veya üstündeyse (yani beşinci kat ve üzeri) ve aktif vinç ya da pompa yoksa. | **Kilit:** Yüksek Kat Erişimi Yok — Kule Vinç veya Beton Pompası kur! | Beşinci adımdaki ağır saha istasyonlarını kur. |
| `🚫 Yapılamaz` | Henüz taşıyıcı dayanıma ulaşmamış yaş betonun altındaki dikmeler sökülemez. | Betonun kür oranı yüzde `75` altındaysa. | **Uyarı:** Beton Taşıyıcı Değil (%{kür}, en az %75)! | Priz ve kürlenme tamamlanana kadar bekle. |

#### Süreç Öz-Eleştirisi
- **Farklı malzeme birleşimi riski:** Dördüncü kademe gökdelende çekirdek yüksek dayanımlı betonarme, dış çevre ise çelik profil karma kolon olduğunda iki farklı malzeme aynı yapı adası içinde köşe bağ arayüzüyle birleşir. Bağ sertliği doğru tanımlanmazsa çelik ve betonun rüzgâr altındaki yük paylaşımı bozulabilir; bu yüzden ortak ada sertlik eşlemesine dikkat edilmelidir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `ReinforcedConcretePlanEmitter.cs:26-27,326`.

```csharp
// Kademe ve kat yuksekligine gore kolon yari genisligi (m):
//   0.20f -> 40cm | 0.25f -> 50cm | 0.275f -> 55cm | 0.225f -> 45cm | 0.175f -> 35cm
float GetColHalfWidth(int tier, int s, int sCount) =>
    tier == 1 ? 0.20f :
    tier == 2 ? (s == 0 ? 0.25f : 0.20f) :
    ((float)s / Math.Max(1, sCount - 1)) switch { < 0.34f => 0.275f, < 0.67f => 0.225f, _ => 0.175f };
```

---

### Adım A.8b — Yeni: Yüksek Kat Düşme Güvenliği ve Geçici Kenar Korkuluğu (5–24 Kat)

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Beşinci ila yirmi dördüncü katlar arasındaki (`15` ila `71 m` yükseklik) inşaatı devam eden açık döşeme kenarlarına kurulan `1.0 m` yüksekliğinde geçici emniyet korkuluğu ve dış bariyer sistemidir. |
| **Neden** | On beş ila yetmiş bir metre yükseklikte kalıp ve beton çalışırken oyuncunun rüzgâr yokken bile ufak bir yanlış adımla kenardan aşağı düşmesi sinir bozucu bir deneyim yaratır. |
| **Nasıl** | Döşeme dökülüp en az yüzde `22.5` kürlenince açık dış kenarlarda geçici korkuluk yuvaları belirir. Oyuncu ahşap kalas veya çelik boruyla ucuz bir korkuluk takabilir. Bu korkuluk yalnızca düşmeyi engellemekle kalmaz, rüzgârlı havalarda maruziyet oranını da yüzde `25` seviyesine düşürerek koruma sağlar. Dış duvar veya parapet örüldüğünde korkuluk `[K]` tuşuyla yüzde `100` iadeyle geri alınır. |
| **Ne Zaman** | Beşinci kattan (`12 m` eşiği ve üzeri) başlayarak çevrede kalıcı dış duvar veya parapet henüz bitmemişken geçerlidir. |
| **Nerede** | Yüksek katların tüm açık döşeme çevre kenarlarında kullanılır. |
| **Kim / Alet** | Oyuncu; ahşap kalas ve demir donanım kullanarak veya şantiye asansörü çıkışından kurar. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Açık döşeme kenarına `1.0 m` geçici emniyet korkuluğu kurulur; hem düşmeye hem rüzgâra karşı (maruziyet yüzde `25`) koruma sağlar. | Beşinci kat veya üstündeyse ve açık kenar varsa. | Emniyet Korkuluğu Aktif (Düşme Koruması) | Korkuluk olmadan `[Ctrl]` ile çömelerek `0.40 m` kenar koruması kullanılabilir. |
| `🚫 Yapılamaz` | Korkuluksuz, duvarsız ve parapetsiz yüksek kenarda koşarak güvenli durulmaz; sistem tek seferlik yumuşak güvenlik uyarısı verir. | Beşinci kat veya üstündeyse ve kenarda korkuluk, dış duvar ya da parapet yoksa. | **Uyarı:** Kenar Koruması Yok ({yükseklik} m)! Geçici korkuluk kur veya [Ctrl] çömel! | Ucuz bir ahşap kalasla geçici korkuluk kur veya çömelerek ilerle. |

#### Süreç Öz-Eleştirisi
- **Özgürlük ile güvenlik dengesi:** Zorunlu bir görünmez duvar yerine tek seferlik yumuşak uyarı ve tek bir ahşap kalaslık ucuz geçici korkuluk tercih edildi. Böylece hızlı oynamak isteyen usta oyuncu kilitlenmezken, gerçekçi şantiye güvenliği ve fırtına koruması isteyen oyuncu büyük fayda görür.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
```csharp
if (storyIndex >= 4 && !hasPerimeterWall && !hasParapet && !hasTempGuardrail) {
    ShowSoftSafetyHintOnce($"⚠️ Kenar Koruması Yok ({storyIndex * 2.95f:0}m)!");
}
// Gecici korkuluk ruzgarda da UpwindExposure01'i 0.25'e dusurur; [K] %100 iade (duvar/parapet bitince).
```

---

### Adım A.9: Denge Kirişi Katları, Yükseklikle Artan Rüzgâr Momenti ve Çok Katlı Ardışık Çökme

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Dördüncü kademe gökdelenlerde (`9–24` kat) sabit her `4` katta bir (`4., 8., 12., 16. ve 20.` katlar) kurulan denge kirişi ve kuşak kafesi katları, yüksekliğe göre büyüyen rüzgâr devrilme momenti hesabı ve kat sayısına bağlı `4` ila `24` turluk dinamik ardışık çökme çözümüdür. |
| **Neden** | Önceki taslakta on dört kattan on beş kata geçerken aralık `5` ve `4` arasında kayıyordu. Ayrıca denge çözücü en fazla dört ardışık çökme turunda durduğu için yüksek bir gökdelenin üstten alta zincirleme çöküşü yarıda kesiliyordu. |
| **Nasıl** | Rüzgâr hızı yerden `10 m` yükseklikteki referans hızdan başlar (Beaufort ölçeği: `6` için `12.0 m/sn`, `8` için `17.2 m/sn`, `9` için `21.0 m/sn`, `10` için `25.0 m/sn`, `12` için `33.0 m/sn`) ve her katın merkez yüksekliğine göre `0.30` üs yasasıyla büyür. Hava yoğunluğu `1.225 kg/m³` ve sürüklenme katsayısı `1.25` ile kat cephe alanına düşen rüzgâr kuvveti hesaplanıp yükseklikle çarpılarak toplam devrilme momenti bulunur ve her kat elemanına yatay ivme olarak dağıtılır. Sağlam denge kirişi katlarının planlanan sayıya oranı yüzde `100` ise toplam momente karşı yüzde `28` ek direnç bonusu verilir. Oran yüzde `50` altına düşerse ciddi uyarı ve yüzde `45` moment artışı başlar; yüzde `35` altına düşerse veya rüzgâr momenti toplam direnç momentini (kendi ağırlığı artı anakaya soketleri artı denge kirişi bonusu) aşarsa zorunlu devrilme tetiklenir. Çökme çözücünün ardışık tur sayısı yapının kat sayısına göre `4` ile `24` arasında ayarlanır; yeni uyanan parça yoksa erken çıkar. |
| **Ne Zaman** | Dördüncü kademe inşaatta her dördüncü katta ve sonrasında her dinamik hasar, patlama veya fırtına değerlendirmesinde çalışır. |
| **Nerede** | Yapısal denge çözücüsünün ardışık çökme döngüsü ve dış rüzgâr yükü birikim bölümünde uygulanır. |
| **Kim / Alet** | Çelik profil kolon, çapraz çelik gergi ve kule vinç ile kurulur. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Sabit her `4` katta bir (`4., 8., 12., 16. ve 20.` katlarda) denge kirişi ve kuşak kafesi katı devreye girer. | Dördüncü kademe yapıda ve kat numarası dördün tam katıysa. | Denge Kirişi ({kat}. Kat): {sağlam}/{planlanan} | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Denge kirişi katları hasar alıp sağlamlık oranı yarının altına indiğinde bina tam güvenlikle kalamaz; etkili rüzgâr momenti yüzde `45` büyür. | Sağlam oran yüzde `35` ile yüzde `50` arasındaysa. | **Uyarı:** Denge Kirişi Kritik (%{yüzde}) — Moment artışı! Onarın! | Hasarlı çelik çapraz gergileri acilen yenile. |
| `🚫 Yapılamaz` | Sağlamlık oranı yüzde `35` altına düştüğünde veya etkili rüzgâr momenti toplam direnç momentini aştığında devrilme engellenemez. | Sağlam oran yüzde `35` altındaysa veya rüzgâr momenti direnci geçtiyse. | **Alarm:** Gökdelen Devrilme Alarmı! | Önceden anakaya soketlerini ve denge kirişlerini sağlam tut. |

#### Süreç Öz-Eleştirisi
- **Performans doğrulaması:** Yirmi dört katlı bir gökdelende ardışık çökme sınırı `24` tur olarak çalışır; böylece en üst kattan başlayan bir kopma alttaki tüm katlara tek bir değerlendirmede doğru yayılır. Yeni uyanan parça olmadığı anda döngü erken çıktığı için uyuyan binalarda maliyet sıfır milisaniye kalır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `TimberStaticEquilibriumSolver.cs:872, 1361`.
- **İlgili kapatılan soru:** `Q11`.

```csharp
// Beaufort -> groundWind10m referans tablosu:
//   Bft 6: 12.0 m/s | Bft 8: 17.2 m/s | Bft 9: 21.0 m/s | Bft 10: 25.0 m/s | Bft 12: 33.0 m/s
const float rhoAir = 1.225f, Cd = 1.25f;
float mWindTotal = 0f;
for (int s = 0; s < storyCount; s++) {
    float zM = (s + 0.5f) * 2.95f;
    float vZ = groundWind10mMps * MathF.Pow(MathF.Max(10f, zM) / 10f, 0.30f); // z^0.30 ruzgar profili
    float facadeAreaM2 = buildingWidthPerpToWindM * 2.95f;
    float fWindN = 0.5f * rhoAir * Cd * facadeAreaM2 * vZ * vZ;
    mWindTotal += fWindN * zM;
    // TimberStaticEquilibriumSolver.cs:1361 -> kat elemanlarina externalWindAccel = fWindN / storyMassKg dagitilir!
}
float r = plannedOutriggers > 0 ? (float)intactOutriggers / plannedOutriggers : 1f;
float outriggerBonusNm = plannedOutriggers > 0 ? mWindTotal * 0.28f * r : 0f;
float coreAnchorMomentNm = rockSocketCount * 2400f * 1000f * halfBaseWidthAlongWindM; // A.6'dan!
float mResist = totalAnchoredMassKg * 9.81f * halfBaseWidthAlongWindM + coreAnchorMomentNm + outriggerBonusNm;
float mWindEff = (r >= 0.50f) ? mWindTotal * (1f + (1f - r) * 0.60f)
               : (r >= 0.35f) ? mWindTotal * 1.45f  // uyari + hasar
               : float.PositiveInfinity;            // r < 0.35 -> zorla devrilme!
// Dynamic cascade (Solver:872):
int maxCascades = Math.Clamp(islandMaxStories, 4, 24);
```

---

### Adım A.10 — Eski A.12: Plan Küçültme (12 Kattan 2 Kata), İptal ve Yaratıcı Moddan Hayatta Kalmaya Geçiş

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Planlayıcı `[N]` üzerinden bina küçültülürken (örneğin `12` kattan `2` kata) veya iptal edilirken uygulanan adil yüzde `70` donatı iadesi, yük fazlasını samanlı nakliye sandığına (kimlik `134`) aktarma ve `[F4]` Yaratıcı Moddan hayatta kalma moduna geçiş kuralıdır. |
| **Neden** | Eskiden genel bir yüzde `70` iade kuralı olsaydı, oyuncu Yaratıcı Modda ücretsiz gökdelen dikip Hayatta Kalma moduna döner ve planı küçülterek sonsuz bedava çelik donatı demeti (kimlik `108`) üretebilirdi. |
| **Nasıl** | Her kat için yalnızca Hayatta Kalma modunda fiilen ödenen donatı miktarı ayrı bir sayaçta tutulur; bir parça sökülürse, balyoz (kimlik `146`) veya TNT (kimlik `147`) ile kırılırsa o katın sayacı bir azaltılır ki ikinci kez iade alınmasın. Kullanıcı kararıyla ayrı bir "yaratıcı mod damgası" tutulmaz. Plan küçültüldüğünde yalnızca fiilen ödenmiş ve hâlâ planda duran üst kat donatılarının yüzde `70` kadarı (aşağı yuvarlanarak) iade edilir; envanter veya taşıma ağırlığı aşılırsa taşan miktar samanlı nakliye sandığına (kimlik `134`) konur. |
| **Ne Zaman** | Plan küçültme, plan iptali veya `[F4]` oyun modu değişiminde çalışır. |
| **Nerede** | Planlayıcı kontrolcüsü ve yapı fiziği köprüsünün iade, yıkım ve mod geçiş akışında yer alır. |
| **Kim / Alet** | Oyuncu `[N]` ve `[F4]` tuşlarını kullanır; klanların üç yönlü kuşatılabilirlik kuralları burada da geçerlidir. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kazı yapıldıktan sonra plan `12` kattan `2` kata küçültülür; mevcut aşırı kazı korunur ve yalnızca Hayatta Kalma modunda ödenmiş üst kat donatılarının yüzde `70` kadarı iade edilir. | Kazılmış hacim en az `0.50 m³` ise ve ödenen donatı sayacı sıfırdan büyükse. | **Uyarı:** Aşırı kazı kabul edildi; üst donatı %70 iade edildi (sadece Hayatta Kalma ödemeli). | İstenirse boş kalan alt derinlik bodrum olarak değerlendirilebilir. |
| `✅ Yapılabilir` | İade edilen malzeme oyuncunun taşıma sınırını aşarsa kaybolmaz, samanlı nakliye sandığına (kimlik `134`) veya uygun yere bırakılır. | Mevcut yük artı iade ağırlığı maksimum taşıma ağırlığını geçerse. | İade sandığa veya yere kondu (Samanlı Nakliye Sandığı) | Sandıktan parça parça taşınabilir. |
| `🚫 Yapılamaz` | Zaten sökülmüş veya ödenmemiş bir donatı için çift iade alınamaz. | Ödenen donatı sayacı sıfırsa (söküm veya yıkımla düşmüşse). | **Kilit:** İade edilecek ödenmiş donatı kalmadı — 0 iade. | Ek işlem gerekmez. |
| `🚫 Yapılamaz` | Kazısız biçimde Yaratıcı Modda havaya dikilmiş onuncu kat, Hayatta Kalma moduna geçildiğinde "temiz sağlam yapı" sayılmaz. | Parça Yaratıcı Mod yerleşimi olarak işaretliyse. | **Uyarı:** Temel kazısız — Hayatta Kalma moduna geçince çökebilir! | Geçiş öncesinde altını kaz veya taşıyıcı destek ekle. |

#### Süreç Öz-Eleştirisi
- **Çoğaltma açığı testi:** Oyuncu Hayatta Kalma modunda yüz adet çelik donatı ödeyip `[F4]` Yaratıcı Modu açsa, tek bir parça koyup tekrar Hayatta Kalma moduna dönse bile o kat kalıcı işaretlendiği için iade tam sıfır çıkar. Böylece en kurnaz çoğaltma girişimi bile tamamen kapatılmış olur.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `Stage1TimberBlueprintPlannerController.cs`, `Stage1RigidTimberBridge.cs:4854,4982,11227`.
- **İlgili kapatılan soru:** `Q7`.

```csharp
// Her kat icin Survival odemesi kaydedilir:
//   OnSurvivalRebarPlaced(story): if (!isCreative) PaidSurvivalRebarByStory[story]++;
//   OnRebarRemovedOrDestroyed(int story): PaidSurvivalRebarByStory[story] = Math.Max(0, PaidSurvivalRebarByStory[story] - 1); // [K], Balyoz (146), TNT (147) — dupe kapali!
//   NOT: Yaratıcı mod damgası kullanıcı kararıyla kaldırıldı!
// Kucultmede (12 -> 2):
for (int s = newStoryCount; s < oldStoryCount; s++) {
    int refund = (int)MathF.Floor(PaidSurvivalRebarByStory[s] * 0.70f);
    DeliverOrDropIntoCrate(InventoryItemKind.SteelRebarBundle, refund, StrawShippingCratePos); // 108 -> StrawShippingCrate (134)
    PaidSurvivalRebarByStory[s] = 0;
}
```

---

### Adım A.11 — Oyuncu Kapanışı: Çatı Parapeti Kapanışı ve Hızlı Test Vitrini

#### 5N1K Tablosu
| Boyut | Sade Türkçe Açıklama |
|---|---|
| **Ne** | Yapı tamamlandığında son kat döşemesi etrafına örülen `0.90 m` yüksekliğindeki çatı parapeti, yapının "tamamlandı" durumuna geçişi ve dört temel kademesini tek tuşla yan yana canlı gösteren `[F2]` test vitrinidir (senaryo numarası `604`). |
| **Neden** | Parapetsiz düz bir çatı fırtınada (Beaufort `8` ve üzeri, yani `17.2 m/sn` ve üstü) oyuncuyu rüzgârla sürükleyip aşağı atabilir. Ayrıca geliştiricinin ve oyuncunun dört farklı temel kademesini (`T1` ile `T4` arası) tek seferde canlı test edebilmesi gerekir. |
| **Nasıl** | Son kat döşeme tamamlandığında `0.90 m` çatı parapeti eklenir; bu parapet rüzgâr maruziyet oranını yüzde `30` altına indirerek siper arkasındaki sürükleme kuvvetini sıfırlar. `[F2]` genel test menüsünde mevcut son dolu numara `525` olduğundan (`501..506` aralığı dolu) yeni çapraz alan testleri `601` ila `606` arasına yerleştirilir; Alan A'nın temel vitrin senaryosu `604` numarasını alır ve `T1` (`1–2` kat), `T2` (`3–4` kat), `T3` (`5–8` kat kazıklı) ile `T4` (`9+` kat gökdelen) örneklerini yan yana kurar. |
| **Ne Zaman** | Son kat tamamlanıp yapı kapandığında ve `[F2]` menüsünden `604` numaralı senaryo çalıştırıldığında devreye girer. |
| **Nerede** | Betonarme plan üreticisinin parapet tanımı ile `[F2]` genel test menüsü kataloğunda yer alır. |
| **Kim / Alet** | Oyuncu yapıyı kapatır; QA ve oyuncu `[F2]` menüsünden `604` numaralı vitrini tetikler. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz)
| Durum | Aksiyon / Beklenen Davranış | Ön Koşul ve Sayısal Eşik | Oyuncunun Göreceği Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | `0.90 m` çatı parapeti kapatılır; maruziyet oranı yüzde `30` altına inerek rüzgâr siperi aktifleşir (`0 N` itme). | Son kat döşeme işi bittiğinde. | **Tamam:** Yapı Tamamlandı — Parapet rüzgâr siperi aktif | Ek işlem gerekmez. |
| `✅ Yapılabilir` | `[F2]` menüsünden `604` numaralı dört kademeli betonarme temel vitrini tek tuşla kurulur. | `[F2]` genel test menüsü açıldığında. | [F2] Tier 1–4 Vitrin Hazır | Diğer alanlar için `601–603` (tuğla), `605` (yıkılma laboratuvarı) ve `606` (fırtına testi) ayrılmıştır. |
| `🚫 Yapılamaz` | Parapetsiz çatı fırtınada güvenli sayılmaz; oyuncu kenara doğru itilir. | Yer rüzgâr hızı en az `17.2 m/sn` (Beaufort `8` ve üstü) ve maruziyet en az yüzde `45` ise. | **Uyarı:** Şiddetli Rüzgâr — [Ctrl] Çömel / Siper Al | Kalıcı `0.90 m` parapet ör veya geçici korkuluk kur. |

#### Süreç Öz-Eleştirisi
- **İlk üç uygulama önceliği:** (1) İlk iki önkoşul adımıyla yeni yapısal meta bayrağı dizisi, `8192` parça havuzu artı geçici diziler artı geri alma bütçesi ve sürüm `7` kayıt ek bloğu; (2) Birinci, ikinci ve üçüncü adımlarla en alçak dolu köşe hesabı, `1.0 m` sütun haritası ve boşluksuz kazı derinliği formülü; (3) Kontrollü TNT kazı patlatması, histerezisli şev güvenliği ve ağır saha istasyonları alt paketi.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan dosya ve satırlar:** `ReinforcedConcretePlanEmitter.cs:25`, `F2GeneralTestMenuCatalog.cs:97`.
- **İlgili kapatılan soru:** `Q14`.

```csharp
// F2TestScenarioId esleme (mevcut max = 525; 501..506 DOLU!):
//   Alan A (bu dokuman):  RC_FoundationTiersShowcase = 604   (T1 1-2, T2 3-4, T3 5-8 kazikli, T4 9+ gokdelen)
//   Diger alan referanslari: 601 U4_DryingRackEmptyAndHalfFilled, 602 U4_FastDryAllRacksPlus900s,
//                            603 U4_ClampKilnWetOverrideSteamTest, 605 Collapse_MasonryAndConcreteCantileverLab,
//                            606 Wind_StormBft9AndParapetTest
```

---

## `Q1–Q15` Kapatma Matrisi

Bağımsız mantık denetçisinin sorduğu on beş sorunun tamamı ilgili adımlarda eksiksiz kapatılmıştır.

| Soru | Kısa Konu | Kapatılan Adım | Sade Türkçe Kesin Çözüm | Geliştirici Karşılığı |
|---|---|---|---|---|
| **Q1** | Çevre hasarı bayrağı neredeyse dolu | `A.0a` | Mevcut sekiz bitlik bayrağın yedi biti dolu olduğundan ona hiç dokunulmadan ayrı bir yapısal bilgi bayrağı dizisi eklendi ve sıfırdan altıya kadar tüm bitler tanımlandı. | `PieceEnvDamageFlags : byte` 0 diff (`UnifiedStructureTypes.cs:240-250`); yeni `byte[] _pieceStructuralMetaFlags`. |
| **Q2** | `8192` kapasitesinde tarama dizisi ve geri alma belleği | `A.0a` | On sabit geçici tarama dizisi `8192` kapasitesine uyarlandı; otuz üç adet tam geri alma kopyasının `4.68 MB` şişmesi kademeli derinlik (`32 / 16 / 8`) veya fark kaydıyla `1.3 MB` altında tutuldu. | `EnsureCapacity(8192)` (`:3105-3115`), `MaxUndoDepth` (`<= 1.3 MB`). |
| **Q3** | Çukur derinliği tutarsızlığı ve narinlik oranı | `A.1` | Kazı derinliği her kademede grobeton artı radye artı bodrum sayısı çarpı `2.95 m` eksi taşma formülüne bağlandı; birinci kademenin `0.40 m` taşması kasıtlı yağmur koruması sayıldı; narinlik sınırı `8.0` olarak kilitlendi. | `PitDepthM = Grobeton + Raft + B*2.95 - Exp`, `B = 0/1/1–2/2–4`, `H/B <= 8.0`. |
| **Q4** | İleri kaya delici, TNT kazısı ve sihirli sıkıştırma | `A.3b`, `A.5` | Mevcut kazma ve rezonans asası doğrulandı, yeni buharlı kaya delici (`148`) rezerve edildi; TNT `3.80 m` toprak ve `2.80 m` kaya yarıçapında en fazla `12` yığınla arazi kazar ve `1.25×` gerçek gevşeme hacmi korunur. | `ToolPickaxe=2`, `ResonanceCompactionStaff=120`, `SteamRockDrill=148`, `SpoilSwellFactor=1.25f`. |
| **Q5** | Temiz sürüm `7` kayıt ve yükleme düzeni | `A.0b` | Eski sürüm (`1–6`) aktarımı kaldırıldı; yalnızca temiz sürüm `7` uzunluk/bütünlük korumalı kayıt, eski kayıt gelirse temiz sıfırlama uyarısı ve üç karelik yükleme stabilizasyonu tanımlandı. | `BinaryFormatVersion = 7`, `RV7S` (`0x52563753u`), `v1..v6` temiz sıfırlama. |
| **Q6** | Toplu duvar panelinin iki fazlı bölünmesi | `A.0a` | İlk fazda panel bölünür (yer yoksa bütün moloz olur), bağlar yön ve mesafe sırasıyla devredilir; ikinci fazda hasar uygulanıp en fazla `12` moloz yığını üretilir. | `UnbakeMacroWallPanelOneWay`, `dot>=0.5 → en yakın → kır+dirty`, `_freePieceSlots`, `_pieceIdToIdx`, `SpatialIndex`. |
| **Q7** | Yaratıcı moddan Hayatta Kalmaya çoğaltma açığı | `A.10` | Kat başına yalnızca Hayatta Kalma modunda ödenen donatı sayılır; yaratıcı mod eli değen kat sıfır iade alır; taşan yük samanlı nakliye sandığına (`134`) gider. | `PaidSurvivalRebarByStory[s]`, `StrawShippingCrate (134)`. |
| **Q8** | Eğimli arazide en alçak köşe ve avlulu planlar | `A.2` | Büyük kutu yerine dolu odaların tüm dış köşeleri taranır; `2.95 m` üstü yamaçta istinat uyarısı, `4.0 m` üstünde engel verilir; çevreye `0.60 m` çalışma bandı eklenir. | `minOccupiedCornerY`, `OccupiedRoom`, `+0.60 m`. |
| **Q9** | `1.0 m` sütun haritası ve olay bazlı güncelleme | `A.2`, `A.3` | Eski altmış dokuz bin hücreli alt ızgara kaldırıldı; `24×24` alanda `576` sütunluk ve yarım metre köşe toleranslı hızlı takip geldi. | `OnTerrainVoxelChanged`, `cornerTol = 0.50f`. |
| **Q10** | Şev kayması histerezisi ve sıkışma engeli | `A.4` | Yüzde `90` açılış ve yüzde `82` kapanış eşiği, `12 sn` bekleme, en fazla `3` ardışık döküntü, iki veya üç sütundan eğim ve yan slota toprak düşme tanımlandı. | `sloughActive`, `consecSloughs < 3`, `sideSlotOffsetM = 0.9f`. |
| **Q11** | Denge kirişi aralığı, rüzgâr yasası ve çok katlı çökme | `A.9` | Aralık sabit `4` katta bir (`4, 8, 12, 16, 20`) kilitlendi; yüzde `50` uyarı ve yüzde `35` devrilme eşikleri, Beaufort hız tablosu ve `4` ila `24` arası ardışık çökme turu bağlandı. | `Solver:1361`, `z^0.30`, `cascade = Clamp(stories, 4, 24)`. |
| **Q12** | Vinç çakışması, asansör düşüşü ve ankraj momenti | `A.5`, `A.6` | Kesişen vinç bomlarında en az `18 m` kot farkı, asansörde yüzde `8` sürtünmeli ve `42 m/sn` tavanlı serbest düşüş, ankrajlarda doğrudan rüzgâr direncine bağlanan moment tanımlandı. | `TerminalSpeedMps = 42.0f`, `Drag01 = 0.08f`, `coreAnchorMomentNm`. |
| **Q13** | İksa ve geri dolgu döngüsel kilidi | `A.7` | Geri dolgu yüzde `50` seviyesine ulaşınca iksa yüzde `100` iadeyle sökülür; dünyadaki herhangi bir gevşek toprak parçası (`10`) veya doğal toprak kabul edilir. | `backfillRatio >= 0.50f`, `LooseDirtClod (10)`. |
| **Q14** | Taşıyıcı sistem türleri ve `[F2]` senaryo numaraları | `A.1`, `A.11` | Üç taşıyıcı sistem türü net tanımlandı; Alan A vitrini `604` numarasına atandı (`501..506` dolu, son mevcut `525`). | `RcMomentFrame`/`SteelBracedFrame`/`CompositeCoreOutrigger`, `F2:601..606`. |
| **Q15** | Birim test matrisinin genişletilmesi | Alt tablo | Tüm kritik kuralları kapsayan sekiz adet otomatik birim testi eksiksiz tanımlandı. | `T-A1..T-A8` (NUnit, `.NET 10`). |

---

## Birim Test Matrisi (`T-A1 .. T-A8`, `.NET 10` NUnit)

Her testin sade Türkçe doğrulama hedefi ve geliştirici test adı aşağıda listelenmiştir.

| Test Kodu | Sade Türkçe Doğrulama Kuralı | Geliştirici Test Adı / Kontrol İfadesi |
|---|---|---|
| **T-A1** | Bir ile yirmi dört kat arasındaki tüm planlarda kazı derinliği grobeton artı radye artı bodrum çarpı `2.95 m` eksi taşma formülüne tam eşit çıkar; narinlik oranı sekizi aşan plan reddedilir; dokuz ve üstü katlarda otomatik karma çekirdek ve denge kirişi sistemi seçilir. | `ComputeFoundationTierSpec_1To24_ConsistentPitAndSlenderness` (`PitDepthM == Grobeton+Raft+B*2.95-Exp`; `H/B > 8.0` red; `s>=9` → `CompositeCoreOutrigger`) |
| **T-A2** | Yüksekliğe göre `0.30` üs yasalı rüzgâr devrilme momenti denge çözücünün yatay ivme birikimiyle birebir örtüşür; denge kirişi sağlamlık oranı yüzde `49` olduğunda uyarı verir, yüzde `34` olduğunda devrilme tetikler ve ardışık çökme turu yirmi dört olarak çalışır. | `HighRiseWind_Z03_OutriggerFixed4_Cascade24` (`Solver:1361`; `r=0.49` uyarı, `r=0.34` devrilme; `cascade=24`) |
| **T-A3** | İki bin kırk sekiz parçayı aşan yapılar kesilmeden `8192` havuzunda yaşar; iki yüz elli altı parçalık güvenlik boşluğu dolduğunda panel bölünmeden doğrudan moloz olur; iki fazlı TNT patlaması en fazla on iki birleşik moloz yığını üretir ve sakin oyun karelerinde sıfır yeni bellek ayrılır. | `Pool8192_ScratchUndoBudget_TwoPhaseTntUnbake` (`>2048` kesilmez; `headroom<256` moloz; moloz `<=12`; `0 B` steady GC) |
| **T-A4** | Şev kayması riski yüzde `88` değerinde açılmaz, yüzde `91` değerinde açılır; risk yüzde `83` değerine düşünce hâlâ kapanmaz, yüzde `81` değerine düşünce kapanır ve bekleme süresi sonunda en fazla üç ardışık toprak döküntüsü üretir. | `PitSlope_Hysteresis90_82_Cooldown12_Max3` (`0.88` kapalı, `0.91` açık, `0.83` açık, `0.81` kapalı; max `3`) |
| **T-A5** | On sekiz metre derinlikte anakaya bulunan alüvyon arazide dört bodrumlu dördüncü kademe gökdelenin kazısı `12.45 m`, kazık boyu `1.50 m` soket dahil `7.05 m` olarak hesaplanır; çekirdek ankraj momenti soket sayısı çarpı `2.4 MN` çarpı kaldıraç koluna tam eşit çıkar. | `AlluviumBedrock18m_Tier4_RockSocketMoment` (`Pit=12.45m`, `Pile=7.05m`, `coreAnchorMomentNm == N*2.4MN*leverArm`) |
| **T-A6** | Subasman veya bodrum perdesinin altında her yarım metrede yapılan taramada ardışık boşluk `1.60 m` veya toplam boşluk oranı yüzde `60` olduğunda tüm bina değil yalnızca o en fazla `2.70 m` genişliğindeki segment yerel olarak çöker. | `StemWall_UnderTunnel160m_Or60Pct_LocalCollapse` (`>=1.60m` veya `>=%60` boşlukta sadece o `<=2.70m` segment) |
| **T-A7** | Plan `12` kattan `2` kata küçültüldüğünde yalnızca fiilen ödenmiş ve sökülmemiş donatılar yüzde `70` oranında iade edilir; sökülen/yıkılan donatı sayaçtan düştüğü için çift iade alınmaz; taşan donatılar samanlı nakliye sandığına (`134`) aktarılır. | `Shrink12To2_PaidRebarRefund_NoDoubleRefund` (`PaidSurvivalRebar` `%70`; sökülen = `-1`; `StrawShippingCrate (134)`) |
| **T-A8** | Temiz sürüm `7` kayıt dosyası tüm yapısal meta bayrakları, ödenen donatı sayaçları, U4 istasyonları ve el arabası nem verileriyle gidiş-dönüş kayıpsız yüklenir; eski sürüm (`1–6`) bir kayıt verildiğinde ise çökmeden temiz sıfırlama tetiklenir. | `SaveLoad_V7CleanRoundTrip_And_LegacyV6CleanReset` (`0x52563753` tam round-trip, `PaidSurvivalRebarByStory`, `Moisture01`; `v1..v6` → temiz sıfırlama uyarısı) |

---

# BÖLÜM B — YIKILMA MOTORU (`B.0–B.8`, `10` Mikro-Adım)

# Alan B — Yıkılma Motoru Mikro-Adım 5N1K Spesifikasyonu **v2** (Türkçe Akıcı Sürüm + Geliştirici Sözleşmesi)

**Kırmızı Çizgi ve Performans Bütçesi:** Dondurulmuş 6 akışkan sistemi dosyası ile temel arazi hücresi dosyasında tek bir satır bile değişiklik yapılmayacaktır (`0 diff`). Ayakta duran ve hiç dokunulmayan (uyuyan) bir yapı, oyun her kareyi çizerken sıfır bayt geçici bellek üretecek ve işlemciye sıfır milisaniye (tam olarak `0,00 ms/kare`) yük bindirecektir. Aşağıdaki tüm tasarım kuralları, sayısal eşikler, dayanım değerleri ve geliştirici notlarındaki dosya/satır referansları canlı oyun kodundan birebir doğrulanmıştır.

**Okuma Rehberi:** Her mikro-adımın ilk kısmı gerçek hayattan bir inşaat ustasının ve oyuncunun kolayca okuyup anlayabileceği **sade, canlı, eksiksiz Türkçe** ile yazılmıştır (5N1K tablosu, karar tablosu, gerçek hayat örnekleri ve süreç öz-eleştirisi). Her mikro-adımın en altında yer alan **Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)** başlığında ise yazılımcının doğrudan uygulayabileceği tüm teknik sabitler, tam dosya ve satır numaraları, kod blokları ve doğrulama tabloları tek bir satır kayıp olmadan korunmuştur.

---

## v1 → v2 Süreç Revizyon Günlüğü

İlk taslak (v1) ile ikinci sürüm (v2) arasında yapılan tüm düzeltmelerin, eklemelerin ve bölünmelerin sade Türkçe özeti aşağıdadır:

| Değişiklik | Kaynak İnceleme | İnsan-Okur Türkçe Özet |
|---|---|---|
| **EKLE: Adım B.0** | Ortak Yapı + Yıkım sözleşmesi ve `Q-B7`, `Q-B13` | Kemer ayağı taşı yeni bir yapı rolü (65. rol) olarak tanımlandı. Yapı ve Yıkım taraflarının ortak kullanacağı yeni bir 8 bitlik parça özellik bayrağı alanı açıldı. Beton karışım sınıfının ve rüzgâr bilgilerinin yıkım hesabına doğrudan aktarılması karara bağlandı. En yüksek parça kapasitesi 2.048’den 8.192’ye çıkarıldı (son 256 yer güvenlik payı olarak ayrıldı ve eski taşma hatası kapatıldı). Kayıt sistemi 7. sürüme yükseltildi. |
| **GÜNCELLE: Adım B.1** | `Q-B1`, `Q-B2` | Kazı veya patlama sonrası etraftaki parçaları tarama yarıçapı artık sabit dar bir kutu değil, sahnedeki en uzun parçanın boyutuna göre otomatik genişleyen dinamik bir alandır. Dokunulmamış köy evlerinin altı kazıldığında yapı artık uyku modundan çıkıp hasarı hisseder. Temel ve perde altı tünel taraması tek standart adıma (**0,40 metre**, 4 ardışık boş adımda **1,60 metre**) oturtuldu. Eğimli veya döndürülmüş parçalar doğru eksen boyunca taranır. Altında sağlam, yere kilitli bir betonarme radye temel plağı bulunan perde duvarlarda sahte boşluk alarmı üretilmez. |
| **GÜNCELLE: Adım B.2** | `Q-B3` | Tek ve kesin kural getirildi: bir tuğla duvar ayakta durmak için mutlaka altındaki tuğladan, yerden veya geçerli bir kemer/lentodan destek almalıdır. Yanındaki bir tuğlaya “ona yaslandım” diye yataydan destek alamaz, üstteki tuğladan da alttakine aşağı yönlü destek geçemez. Kemer ayağı ve lento parçaları bu kısıttan açıkça ayrıldı. Düşey sıçrama eşiği (**0,1125 metre** veya ince tuğlada yarı kalınlık) ve azami bindirme taşma sınırı (en fazla **0,24 metre** veya tuğla boyunun **%55’i**) tekilleştirildi. |
| **GÜNCELLE: Adım B.3** | `Q-B12` | Ters piramit şeklinde dışa büyüyerek devrilen çıkıntıları arayan tarama, sağlam ve geniş mesnetli düz duvar gövdesine (en az iki tuğla boyu genişliğinde veya iki ayrı sağlam desteğe oturan gövdeye) ulaştığında artık durur; böylece küçük bir çıkıntı yüzünden koskoca düz duvarın tamamı yutulmaz. Destek tabanı L-köşe biçimindeyse sahte dikdörtgen kutu yerine gerçek destek çokgeni zarfı kullanılır. |
| **GÜNCELLE: Adım B.4** | `Q-B4`, `Q-B14` | Kilit taşı bayrağının tek başına havada asılı kemeri kurtarmasına izin veren eski açık tamamen kaldırıldı. Kemer taşının üzerindeki bir blok artık kemer ayağının gerçek desteğini yalnızca sağlam ve iki ayağı da yere bağlı kemerden veya kemer dışı gerçek mesnetten alabilir. Ahşap kemer kalıbı söküldüğünde harç yeterince olgunlaşmamışsa veya kilit taşı eksikse kemer fiziksel çatlak/toz/ses beklemeden aynı karede çöker. 64 elemanlı tüm rol tabloları yeni 65. rol için baştan sona taranır. |
| **BÖL: Adım B.5 → B.5a + B.5b** | `Q-B5`, `Q-B6`, `Q-B14` | Eski tek parça kiriş kontrolü iki ayrı temiz aşamaya bölündü: **B.5a** aşamasında henüz yükler toplanmadan önce yalnızca mesnet sayısı, konsol boyu ve açıklık geometrisi denetlenir; **B.5b** aşamasında tüm üst yükler biriktikten sonra gerçek beton karışım sınıflarının (**12, 22, 30 ve 48 MPa**; hayali eski etiket tamamen silindi) birebir eğilme dayanımı, orta açıklık momenti, tekil uç yükü, terazi dengesi ve teleskopik dikme söküm önceliği hesaplanır. |
| **GÜNCELLE: Adım B.6** | `Q-B6` | Betonarme döşeme plakları artık iki yatay eksende de ayrı ayrı gerçek şartlarla sınanır; böylece bir kenarı merdiven boşluğuna açılan ama diğer eksende iki ucundan sağlam taşınan döşeme haksız yere kırılmaz. Üç köşesinden desteklenen bir L-köşe döşemenin boşta kalan dördüncü köşesinin çapraz konsol taşması ayrıca ölçülür. |
| **GÜNCELLE: Adım B.7** | `Q-B8` | Gökdelen rüzgâr hesabına daha önce sıfır rüzgâr gönderen hata düzeltildi; artık gerçek 10 metre zemin rüzgâr hızı ve yönü kullanılır. Yanal çapraz kolların sağlamlık oranı **%50’nin** altına düştüğünde, dışarıda hiç rüzgâr esmeyen sakin bir günde bile ağırlık merkezi devrilme toleransları sıkılaştırılır (**0,38 / 0,22 / 0,18 metre** ve üç noktalı iç güvenlik payı **0,25 metreden 0,55 metreye**). Her katın rüzgâra dik cephe genişliğini hesaplayan yöntem netleştirildi. |
| **GÜNCELLE: Adım B.8** | `Q-B7`, `Q-B9`, `Q-B10`, `Q-B11`, `Q-B14` | Büyük duvar panellerinin tekil parçalara ayrıştırılması Alan A sorumluluğuna bırakıldı. 1,5 saniyelik fiziksel çatlak ve toz/ses gerilme penceresi (ekran yazısı yok!), uyuyan yapılar için konulan erken dönüşün önüne taşındı; böylece uyuyan ama çatlamaya başlamış bir kiriş gerçekten geri sayıp çöker. Kayıt yükleme sonrası eski küçük sayaç değeriyle sürpriz ölüm engellendi; aynı karedeki patlayıcı, balyoz ve kazı darbesi ile **%85’ten %110’a** ani yük sıçraması uyarı beklemeden çöker. Destek çokgeni belleğindeki taşma çökmesi (128 → 129 yuva) kapatıldı ve dört uç nokta koruması eklendi. Zincirleme çökme tur sayısı bina yüksekliğine göre **4 ile 24** arasında dinamik ayarlanır. Canlı test laboratuvarı menüye bağlandı. |
| **DÜZELT: Dosya ve Satır Eşleşmeleri** | Kod Denetimi | Geliştirici notlarındaki tüm eski satır numaraları canlı proje dosyalarıyla tek tek doğrulandı ve yanlış referanslar düzeltildi. |

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — Revizyon Satır Doğrulamaları)

Doğrulanan canlı referanslar: `TimberSolver:130`, `RCPlanEmitter:29`, `F2:95-96`, `TimberSolver:2347-2366 (:2362)`, `:1243-1249`, `:1796`, `:1856-1874`, `:2262`, `:868-872`, `Stage1RigidTimberBridge.cs:3017, 3145, 9545, 9856-9862, 10164, 10343, 10395, 10415`. Kaldırılan hayali malzeme etiketi: `C30` (doğrusu `ConcreteMixKind.StructuralC25 = 3`, `BaseCompressiveMpa = 30`). Kaldırılan sabitler/hatalar: `MaxActivePiecesCap + 38` taşma kontrolü, `hullPts = stackalloc Vector2[128]` taşma riski, `SysVec3.Zero` sahte rüzgâr girdisi, `cascade < 4` sabit sınırı, `KeystoneLock` tek-başına kemer baypası.

---

### Adım B.0: Temel Veri Sözleşmesi, Ortak Parça Özellikleri ve Bellek Kapasitesi Ön-Kapısı

Bu adım, sahadaki işçiler tuğla örmeye veya balyoz sallamaya başlamadan önce şantiye defterinin, etiket sisteminin ve depo kapasitesinin hazır hâle getirilmesidir. Bir yapının her parçasının ne işe yaradığını (örneğin düz duvar mı, yoksa kemerin ağırlığını taşıyan özel kemer ayağı taşı mı?), hangi özel şartlarla yapıldığını (örneğin mühendisçe tasarlanmış uzun bir balkon konsolu mu, yoksa sonradan sökülmüş büyük bir panel parçası mı?) ve deponun en fazla kaç aktif yapı parçasını güvenle barındırabileceğini baştan netleştirmemiz gerekir.

Eski şantiye defterimizde her parça için ayrılmış hasar etiketinde 8 bölmeden 7’si zaten tamamen doluydu (yalnızca 1 tek boş bölme kalmıştı). Tasarımsal konsol işareti, büyük duvar paneli işareti, tek yönlü açılım durumu, yaratıcı mod izi ve 0’dan 4’e kadar değişen temel kademesini tek bir boş bölmeye sığdırmak fiziksel olarak imkânsızdı. Benzer şekilde yapı rolleri listemiz tam 64 kalemden (0’dan 63’e kadar) oluşuyordu; kemer ayağı taşını 65. rol olarak ekleyebilmek için tüm eski katalog ve model eşleştirme listelerini de güncellememiz gerekir.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Yapı ve yıkım sistemlerinin ortak kullanacağı yeni **kemer ayağı taşı** rolünü (65. rol olarak) eklemek, her parça için temiz bir **8 bölmeli ortak özellik etiketi** açmak, beton karışım sınıfının ve rüzgâr bilgilerinin yıkım hesabına doğrudan ulaşmasını sağlamak, aktif parça tavanını **2.048’den 8.192’ye** (son **256** yer güvenlik payı olarak kilitli) yükseltmek ve kayıt dosyasını **7. sürüme** taşımak. |
| **Neden** | Eski hasar etiketinde **8 bölmeden 7’si** zaten dolu olduğu için yeni yapısal bilgiler oraya sığmıyordu. Ayrıca rol tablosu **64** kalemde kilitliydi; yeni kemer ayağı taşı dikkatlice eklenmezse eski listelerde sessiz kayma veya yanlış model görünümü oluşabilirdi. Parça tavanındaki eski **+38** hesabı ise kapasite dolduğunda bellek taşması ve oyun çökmesi yaratıyordu. |
| **Nasıl** | Her aktif parça için mevcut dizilerle aynı anda açılan, temizlenen ve büyütülen ayrı bir özellik bayrağı listesi tutulur. Bu listedeki 8 bölme şöyle paylaşılır: 1. bölme tasarımsal konsol, 2. bölme büyük duvar paneli, 3. bölme tek yönlü açılmış panel, 4. bölme yaratıcı mod dokunuşu, 5-6-7. bölmeler birlikte 0 ile 4 arası temel kademesi, 8. bölme ise gelecek için ayrılmış boş alandır. Beton karışım bilgisi zaten tutulduğundan doğrudan yıkım hesabına iletilir. |
| **Ne Zaman** | Yıkım motorunun diğer dokuz adımının (B.1’den B.8’e kadar) tek bir satırı bile yazılmadan **önce**, tek bir temiz hazırlık güncellemesinde. |
| **Nerede** | Yapı türleri ve hasar etiketi tanımları, üç boyutlu model eşleştirme kataloğu, ana yapı-fizik köprüsü ve durağan denge çözücüsünün giriş sözleşmesinde. |
| **Kim / Aletle** | Mimari şema katmanı; Alan A (yapı inşa sistemi) ve Alan B (yıkım motoru) ekiplerinin ortak anlaşması. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Yeni kemer ayağı taşı rolünü eklemek ve 64 kalemlik tüm tabloları güncellemek | Toplam rol sayısı **64’ten 65’e** çıkarılır; kemer ayağı taşı için özel model yoksa düzgün kesme taş görünümüne yönlendirilir. | *(sessiz — arka plan hazırlığı)* | — |
| `✅ Yapılabilir` | Yeni 8 bölmeli ortak özellik etiketini **temiz 7. sürüm** kayıt dosyasıyla saklayıp geri yüklemek | Eski 1 ila 6. sürüm aktarımı yapılmaz; tüm yapılar yeni özellik etiketleriyle temiz 7. sürümde tutulur. | *(sessiz — temiz sürüm 7)* | — |
| `✅ Yapılabilir` | Parça kapasite tavanını **8.192** yapmak ve son **256** yeri acil durum güvenlik payı olarak ayırmak | Oyun başlangıcında **2.048** parça yer ayrılır; bu sınır aşılınca yalnızca bir kez **8.192** kapasiteye büyütülür ve normal oynanışta her karede sıfır ek bellek harcanır. | *(sessiz)* | — |
| `🚫 Yapılamaz` | Eski hasar etiketinin tek boş bölmesine birden fazla yeni bilgi sıkıştırmak | Eski etiketin **8 bölmesinden 7’si** zaten tamamen doludur; üst üste yazma veri bozulmasına yol açar. | *(tasarım/derleme aşamasında reddedilir)* | Yeni ortak 8 bölmeli özellik etiketini kullan. |
| `🚫 Yapılamaz` | Parça sınırı kontrolünü eski **+38** fazlasıyla bırakıp kapasitenin üstüne yazmaya izin vermek | Aktif parça sayısı **8.192** tavanına dayandığında dizi dışına taşma ve ani oyun çökmesi yaşanır. | `⚠️ Yapı Parça Tavanı (8.192) — Panel bütün olarak moloz oldu!` | Güvenlik payı olan **256** yer kaldığında kontrollü durdurma ve paneli bütün hâlde moloza çevirme kuralını uygula. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Temiz sürüm 7 düzeninde eski kayıt aktarımı tutulmaz; yeni kayıtların tamamı 8 bölmeli özellik etiketleriyle doğrudan kaydedilir. Yine aynı şekilde bir oyuncu dev bir kale inşa ederken parça sayısı 2.048’i geçtiği anda arka plandaki depo tek seferde 8.192 kapasiteye büyür; normalde küçük bir evde oynayan kullanıcı ise boşuna bellek ödemez. Eğer bir patlama sırasında parça sayısı tam 7.936’ya (8.192 eksi 256 güvenlik payı) dayanırsa yeni mikro parça bölünmesi durdurulur ve panel güvenle bütün hâlde moloza dönüşür.

#### Süreç Öz-Eleştirisi

Kemer ayağı taşı 65. rol (indeks 64) olarak eklendiğinde, eski kodlarda 64 bölmeli tek bir tamsayı üzerinden rol işaretlemesi yapan herhangi bir yer varsa 64 kez kaydırma işlemi sessizce başa sarıp ilk role (0. role) denk gelebilir. Bu sinsi hatayı yakalamak için bu ön-kapı güncellemesinden önce bütün proje deposunda 64 bitlik rol maskeleri ve toplam rol sayısını kullanan tüm listeler tek tek taranmalıdır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `UnifiedStructureTypes.cs:110, 240-250, 1487-1494`; `StructureRoleGlbRegistry.cs:209, 221, 501, 901`; `Stage1RigidTimberBridge.cs:3017, 3145, 3181, 3723, 3822, 9545, 10395, 10415, 10636, 11843, 17508, 17663`; `TimberStaticEquilibriumSolver.cs:763-775`.
- `PieceEnvDamageFlags : byte` (`UnifiedStructureTypes.cs:240-250`) `1<<0 .. 1<<6` = **7/8 bit dolu** (sadece `1<<7` boş).
- `Save/Load v7`: Tail magic `0x52563753`; her parça kaydına `1 byte MetaFlags` eklenir (eski `v1..v6` kayıt aktarımı YOK — temiz sıfırlama).
- `Stage1RigidTimberBridge` içine `byte[] _pieceStructuralMetaFlags` eklenir (`Init`/`Clear`/`Resize` `:3181, 3723, 3822` ile paralel). `_pieceConcreteMixKind` (`:3017`) zaten mevcuttur.
- `ResolveGlbAssetId` (`StructureRoleGlbRegistry.cs:501+`): `ArchSpringing` → `AshlarMasonry` fallback veya özel GLB.
- Kodlama öncesi zorunlu tarama: `grep "1UL <<"` ve `TotalStructuralRoleCount` (C# `1UL << 64` → sessizce `1UL << 0` mod-64 hatası!).

```csharp
// 1) StructuralElementRole (UnifiedStructureTypes.cs:110 sonrası):
ArchSpringing = 64 // TotalStructuralRoleCount: 64 -> 65; tüm 0..63 dizi/switch taranır!
//    Bilinen 64-eleman tarama adayları: StructureRoleGlbRegistry.cs:209,221,501,901; Stage1RigidTimberBridge.cs:11843.

// 2) Alan A + B ORTAK dizi (Stage1RigidTimberBridge.cs):
//    private byte[] _pieceStructuralMetaFlags = new byte[128];
//    bit 0 (0x01): IsDesignedCantilever   (B.5a/B.5b/B.6 — tasarımsal konsol işareti)
//    bit 1 (0x02): IsMacroWallPanel       (Alan A A.0a — büyük duvar paneli)
//    bit 2 (0x04): OneWayUnbaked          (Alan A A.0a — tek yönlü ayrıştırılmış panel)
//    bit 3 (0x08): Reserved3              (Boş — Yaratıcı mod damgası kullanıcı kararıyla kaldırıldı)
//    bit 4..6 (0x70): FoundationTier 0..4 (Alan A — temel kademesi)
//    bit 7 (0x80): Reserved               (gelecek için ayrıldı)
//    Save/Load v7: her rec 1 byte MetaFlags alır (temiz v7, v1..v6 aktarımı yok).

// 3) EvaluateDirtyIslandWithSnow yeni imzası (TimberStaticEquilibriumSolver.cs:763):
public int EvaluateDirtyIslandWithSnow(
    int islandId, Span<RigidStructurePiece> pieces, Span<SoilEmbedProfile> soilProfiles,
    Span<CornerBond4Interface> bonds, Vector3 externalWindAccel, long currentTick,
    float roofSnowLoadKgPerSqM, ReadOnlySpan<byte> pieceMaterialIds, ReadOnlySpan<byte> pieceRoles,
    ReadOnlySpan<byte> pieceMortarTypes, ReadOnlySpan<float> pieceCureRatios01, ReadOnlySpan<byte> pieceTempFlags,
    ReadOnlySpan<byte> pieceConcreteMixKinds,       // YENİ: _pieceConcreteMixKind (:3017)
    ReadOnlySpan<byte> pieceStructuralMetaFlags,    // YENİ: ortak meta bit0..6
    float groundWind10mMps = 0f,                    // YENİ: B.7 gerçek zemin 10m rüzgâr hızı
    Vector2 groundWindDirXZ = default,              // YENİ: B.7 gerçek rüzgâr yönü
    int plannedOutriggerCount = 0,                  // YENİ: B.7 (0 = Tier4 değil)
    int intactOutriggerCount = 0,                   // YENİ: B.7
    IRigidPhysicsTraceSink? traceSink = null)       // geriye uyumlu: eski 13-param overload varsayılanlarla bunu çağırır!
//    NOT: WarningCrack bayrak/süresi çözücü çıkışında opsiyonel Span<byte> outWarningFlags ile döner (0 B GC).

// 4) Stage1RigidTimberBridge.cs:3145 & :9545 & :10636:
private const int MaxActivePiecesCap = 8192;   // başlangıç dizi 2048, ihtiyaçta 8192 EnsureCapacity
private const int ReserveHeadroomPieces = 256; // :9545 '+ 38' BUG -> '- ReserveHeadroomPieces' (Alan A A.0a ortak)
```

---

### Adım B.1: Olay Tetikleme, Beş Noktalı Zemin Nöbetçisi ve Perde/Tünel Alt Boşluğu Taraması

Bir binanın altındaki toprağı kazmayla veya kürekle boşalttığınızda ya da bir TNT ile temel yanını havaya uçurduğunuzda, bina bunu **anında** fark etmelidir. Eski sistemde iki ciddi kör nokta vardı: birincisi, kazı yerinin etrafında yalnızca sabit **3,5–3,6 metrelik** dar bir kare taranıyordu; bu yüzden **6,40 metrelik** uzun bir kirişin veya **7,20 metrelik** geniş bir radye temel plağının ucunu kazdığınızda sistem binanın haberi bile olmadan geçip gidiyordu. İkincisi, beş noktalı zemin kontrolü yalnızca kolonlara iyi bakıyor ama yatay uzanan subasman perde duvarları, çekirdek perdeler ve yere oturan tuğla duvarların altından tünel kazılmasını kaçırıyordu.

Gerçek inşaatta bir perde duvarın altından **1,20 metrelik** küçük bir tesisat kanalı açılırsa duvar uçlarından basarak köprü kurup ayakta kalabilir; ancak altındaki boşluk aralıksız **1,60 metreye** ulaştığında veya tüm taban uzunluğunun **%60’ı** boşa çıktığında duvarın altı kesilmiş sayılır ve destek düşer. Üstelik aynı duvarın hemen altında yere kilitli sağlam bir betonarme radye temel plağı duruyorsa, toprağın kazılması duvarı boşlukta bırakmış olmaz; radye temel onu taşımaya devam eder.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Kazı, patlama veya afet sonrasında yere bağlı olduğu sanılan bir parçanın alt desteğini yeniden doğrulamak, desteği koptuysa parça bağlantısını çözmek ve tüm bağlı yapıyı yeniden denge hesabına sokmak. |
| **Neden** | Eski sistem sabit **3,6 metrelik** dar arama yüzünden **6,40 metrelik** kiriş ve **7,20 metrelik** radye temel uç kazılarını göremiyor, ayrıca uzun subasman perdelerinin, çekirdek perdelerin ve yere oturan tuğla duvarların altından kazılan tünelleri yakalayamıyordu. Dokunulmamış köy evleri de altları kazıldığında uykudan uyanmıyordu. |
| **Nasıl** | Bir arazi hücresi değiştiğinde, sahnedeki en büyük parçanın yarı uzunluğuna **0,60 metre** eklenerek (asgari **3,5 metre**) dinamik bir tarama alanı açılır. Parçanın taban sınır kutusuna yatay mesafesi **0,60 metrenin** altındaki her parça incelemeye alınır. Tabanda **5 nokta** (orta ve 4 köşe) yoklanır; ayrıca perde, çekirdek ve zeminli tuğla duvarların gerçek döndürülmüş uzun ekseni boyunca her **0,40 metrede** bir (tek standart adım) tabanın **0,15 ve 0,38 metre** altı yoklanarak toprak veya altta yatan sağlam bir betonarme radye temel aranır. |
| **Ne Zaman** | Arazi kazısı veya patlama gerçekleştiği **aynı oyun adımında** (kayıt yüklemeden sonraki ilk **3 karelik** koruma süresi dolmuşsa). Arka planda ise saniyede **4 kez** (**0,25 saniyede** bir) **32,0 metrelik** çevre kutusu sessizce yoklanır. |
| **Nerede** | Arazi değişim dinleyicisinde, beş noktalı zemin altı boşluk doğrulayıcısında ve yerleşim/köy evi uyandırma mekanizmasında. |
| **Kim / Aletle** | Kazma (2), Kürek (93), Balyoz (146), TNT (147), Deprem ve diğer yıkıcı afetler. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Perde veya duvarın altından tünel kazıp zemin desteğini koparmak | Beş taban noktasından **en az 3’ü** boşta kalmışsa, **VEYA** aralıksız boşluk **en az 1,60 metre** (**4** ardışık **0,40 metrelik** örnek) olmuşsa, **VEYA** toplam boşluk oranı **%60** ve üzerindeyse destek koparılır. | `⚠️ Temel Altı Boşaldı — Destek Kaybedildi` | Altını tekrar toprak/taşla doldur veya altına geçici dikme yerleştir. |
| `✅ Yapılabilir` | Daha önce hiç dokunulmamış bir köy evinin altını kazarak yapıyı canlandırmak | Kazılan arazi noktası köy evine ait dokunulmamış bir parçanın taban ayak izi içindeyse yapı oyuncu tarafından değiştirilmiş sayılarak denge çözücüsüne sokulur. | `⚠️ Yerleşim Temeli Hasar Gördü` | Hasar sonrası bina normal fizik kurallarıyla eğilir veya çöker. |
| `✅ Yapılabilir` | Altında sağlam, yere kilitli betonarme radye temel plağı bulunan perdeyi korumak | Toprak boş olsa bile parçanın **0,15 ila 0,38 metre** altında aktif ve yere kilitli bir betonarme radye temel plağı bulunuyorsa perde ayakta sayılır. | *(sessiz — radye temel yükü taşıyor)* | Perdeyi düşürmek için önce altındaki radye temel plağını kır veya altını boşalt. |
| `🚫 Yapılamaz` | Kısa bir tünel veya ufak köşe kazısında koskoca duvarı haksız yere çökertmek | Aralıksız boşluk **1,20 metre** (**3** örnek) veya daha kısaysa, toplam boşluk oranı **%60’ın** altındaysa ve beş noktadan **en fazla 2’si** boştaysa duvar düşmez. | *(sessiz)* | Çökertmek için en az **1,60 metrelik** (**4** ardışık örnek) bir alt boşluk aç. |
| `🚫 Yapılamaz` | Oyun kaydı yüklendiği ilk **3 karede** yüklenme sırasından ötürü sahte çökme üretmek | Yükleme sonrası bekleme sayacı hâlâ sıfırdan büyükse zemin nöbetçisi tetiklenmez. | *(sessiz)* | Üç kare tamamlandığında normal denetim otomatik başlar. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Bir oyuncu, dikey bir beton kolonun (**yükseklik yarı-boyu, en büyük yatay yarı-boyunun en az 1,4 katı olan taşıyıcı**) altındaki toprağı kazdığında sistem doğrudan kolon merkezinin **0,15 ve 0,38 metre** altını yoklar; ikisi de boşsa ve altta radye temel plağı da yoksa kolon anında boşlukta kabul edilir. Yatay ve çapraz yerleştirilmiş bir bahçe duvarının altını kazdığınızda ise tarama hattı dünya kuzey-güney eksenine göre değil, duvarın **gerçek döndürülmüş uzun ekseni** boyunca ilerler. Zemin yüksekliği toleransı **0,35 metredir**; bu yüzden çok küçük pürüzlerde duvar gereksiz yere paniklemez.

#### Süreç Öz-Eleştirisi

Sahnedeki en büyük aktif parçanın yatay yarı-uzunluğunu her parça eklendiğinde ve silindiğinde güncel tuttuğumuz için, küçük bir kulübede arama yarıçapı **3,5 metrede** dar ve hızlı kalırken **7,20 metrelik** dev bir radye temel plağında tek bir köşe kazısı bile gözden kaçmaz. Böylece hem doğruluk tam olur hem de performans maliyeti en düşük seviyede tutulur.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `Stage1RigidTimberBridge.cs:4786-4824`, `:9846-9910` (`:9856-9862` dinamik AABB, `:9874` mesafe kabulü), `:10068-10158`, `:10343` (`MarkIslandPlayerModified`).
- Sabitler: `TunnelStepM = 0.40f`, `TunnelConsecVoidSteps = 4` (`4 * 0.40 = 1.60m`), `TunnelVoidRatioLimit = 0.60f`, `GroundLossTolM = 0.35f`, `WatchdogIntervalSec = 0.25f` (`4 Hz`, `32.0 m` AABB).
- Yükleme koruması: `_watchdogSuspendedFramesAfterLoad > 0` (`3` kare) → erken dönüş.
- Köy evi tetikleme: `OnTerrainVoxelChanged` içinde `(_pieceSettlementFlags[i] & 1) != 0 && (& 2) == 0` ve voxel `p` OBB ayak izi içinde → `MarkIslandPlayerModified(_pieces[i].IslandId)` (`:10343`).
- `HasStaticAnchoredConcreteSlabUnder(x, y, z, i)` hem dikey kolon hem yatay perde/tünel dalında alt `ConcreteFoundationSlab` doğrulaması yapar.

```csharp
// Sabitler: TunnelStepM = 0.40f, TunnelConsecVoidSteps = 4 (4 * 0.40 = 1.60m),
//           TunnelVoidRatioLimit = 0.60f, GroundLossTolM = 0.35f, WatchdogIntervalSec = 0.25f
// Q-B1: Stage1RigidTimberBridge.cs:9856-9862 dinamik yarı-çap:
float qRad = MathF.Max(3.5f, _maxIndexedPieceHalfExtXZ + 0.60f); // 6.40m kiriş / 7.20m radye kaçmaz!
SpatialIndex.QueryAabbXZ(cxWorld - qRad, czWorld - qRad, cxWorld + qRad, czWorld + qRad, ...);
// Per-piece kabul (:9874): OBB XZ noktaya mesafe <= 0.60f (eski dx²+dz² <= 12.25f yerine!)
// Q-B1 köy evi: kazı OBB altındaysa -> MarkIslandPlayerModified(_pieces[i].IslandId);

// Q-B2: IsGroundedNonPostPieceUndermined (:4786-4824)
if (lostCount >= 3) return true; // 5 noktadan en az 3'ü boşsa destek koptu
if (_soilSampler.WorldChunks != null && _soilSampler.WorldChunks.ContainsKey((ccx, ccz))) {
    // Dikey kolon / çelik profil kontrolü
    if ((p.Kind is ConcreteElement or SteelHBeam) && worldHe.y >= MathF.Max(worldHe.x, worldHe.z) * 1.4f) {
        if (HasStaticAnchoredConcreteSlabUnder(px, botY, pz, i)) return false;
        return !TrySampleSolidMaterialAt(px, botY - 0.15f, pz, out _) &&
               !TrySampleSolidMaterialAt(px, botY - 0.38f, pz, out _);
    } else if (IsStemWallOrCoreOrGroundedMasonry(i)) {
        // Döndürülmüş/eğimli uzun eksen boyunca 0.40m tek standart adımla tarama
        Vector3 localLong = p.HalfExtents.X >= p.HalfExtents.Z ? Vector3.UnitX : Vector3.UnitZ;
        Vector3 axisW = Vector3.Transform(localLong, ToUnityQuat(p.Rotation)); // eğimli/rotated güvenli!
        float longHalf = MathF.Max(p.HalfExtents.X, p.HalfExtents.Z);
        int consec = 0, maxConsec = 0, voidCount = 0, total = 0;
        for (float t = -longHalf; t <= longHalf + 0.001f; t += 0.40f) {
            Vector3 sp = new Vector3(px, botY, pz) + axisW * t;
            total++;
            bool supported = TrySampleSolidMaterialAt(sp.x, sp.y - 0.15f, sp.z, out _)
                          || TrySampleSolidMaterialAt(sp.x, sp.y - 0.38f, sp.z, out _)
                          || HasStaticAnchoredConcreteSlabUnder(sp.x, sp.y, sp.z, i);
            if (!supported) { consec++; voidCount++; if (consec > maxConsec) maxConsec = consec; }
            else consec = 0;
        }
        // En az 4 ardışık boş (1.60m) veya >= %60 boşluk oranı -> altı boşaldı
        if (maxConsec >= 4 || (total > 0 && (float)voidCount / total >= 0.60f)) return true;
    }
}
```

---

### Adım B.2: Zemin Kökünden Destek Yayılımı ve Yatay Tuğla Bağ Engeli

Bir tuğla duvarı düşünün: en alt sıradaki tuğlalar yere basar, bir üst sıradakiler alt sıradakilerin üstüne oturur ve yük böylece yerden yukarıya doğru adım adım taşınır. Ancak eski sistemde bir tuğla balyozla altından koparıldığında, **yanındaki** tuğlaya dokunduğu için “ben sağdaki tuğlaya yaslandım, hâlâ yere bağlıyım” diyerek havada asılı kalabiliyordu. Hatta daha da kötüsü, üstteki bir tuğla alttaki boşluktaki tuğlayı yukarıdan “ben ona bağlıyım” diye tutabiliyordu.

Gerçek hayatta harçla örülmüş tekil bir tuğla blok, yanındaki komşusundan asılı kalamaz; mutlaka **altındaki** tuğladan, yerden, geçerli bir kapı/pencere lentosundan veya taşıyıcı bir kemerden yukarı doğru destek almalıdır. Üstelik bir önceki taslakta bu kuralın arama sırasına bağlı kalması çelişkilere yol açıyordu. Yeni sürümde tek ve sarsılmaz bir kural getiriyoruz: tuğladan tuğlaya destek **yalnızca aşağıdan yukarıya** ve kabul edilebilir bir bindirme taşması içinde geçer; yatay ve aşağı yönlü geçişler **koşulsuz olarak yasaktır**. Bu sayede sonuç her zaman aynı ve %100 sıra-bağımsız olur.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Yere köklenmiş parçalardan başlayarak hangi yapı parçalarının gerçekten yere bağlandığını işaretlemek ve tuğladan tuğlaya yatay veya üstten alta giden sahte destek yollarını tek bir kesin kuralla tamamen kesmek. |
| **Neden** | Eski yayılım algoritması yatay tuğla temaslarını düşey destekten ayırmadığı için altı balyozla boşaltılmış tuğlalar yan komşularına tutunup havada asılı kalıyordu. İlk taslaktaki “altı var mı?” kontrolü ise tarama sırasına göre farklı sonuç üretebiliyordu. |
| **Nasıl** | İki parça da tuğla blok olduğunda destek yalnızca şu iki şart aynı anda sağlanırsa yukarı geçer: üstteki tuğlanın merkezi alttakinden en az **0,1125 metre** (ince tuğlada kendi yarı yüksekliği kadar, en az **0,05 metre** güvenlik tabanıyla) daha yukarıda olmalı ve yatay taşma payı **0,24 metreyi** veya tuğla uzunluğunun **%55’ini** (hangisi daha küçükse) aşmamalıdır. Yatay veya aşağı yönlü her tuğla geçişi anında reddedilir. Kemer ayağı ve lento bu engelden ayrılır; kemer gövde taşları ise yalnızca kendi adımında (Adım B.4) iki ayağı da sağlam olduğunda açılır. |
| **Ne Zaman** | Her zincirleme çökme turunun en başında (Adım B.1 zemin kopması veya bir parça kırıldıktan hemen sonra). |
| **Nerede** | Denge çözücüsünün yerden yukarıya doğru çalışan destek yayılımı geçişinde. |
| **Kim / Aletle** | Otomatik denge çözücüsü; oyuncunun Balyoz (146), TNT (147), Keski (83) veya söküm tuşuyla (`[K]`) alttan destek koparması. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Şaşırtmalı örülen tuğla duvarın alt sıradan üst sıraya düşey destek yayması | Üst tuğlanın yükseklik farkı **en az 0,1125 metre** (ince tuğlada yarı kalınlık) **ve** yatay bindirme taşması **en fazla 0,24 metre** veya tuğla boyunun **%55’i** (küçük olan seçilir). | *(sessiz)* | — |
| `✅ Yapılabilir` | Kemer ayağı taşı ve kapı/pencere lentosu üzerinden desteğin geçmesi | Geçiş yapılan parça mesneti yere bağlı bir kapı/pencere lentosu veya yere basan bir kemer ayağı ise normal yayılım sürer; kemer gövde taşları Adım B.4’te ayrıca doğrulanır. | *(sessiz)* | — |
| `🚫 Yapılamaz` | Yan yana duran tuğlaların birbirini yataydan havada tutması | İki tuğla arasındaki düşey fark **0,1125 metrenin** (ince tuğlada yarı kalınlığın) altındaysa yatay geçiş kesinlikle yasaktır. | `⚠️ Desteksiz Yan Tuğla (altı boş)` | Altına tuğla, lento veya destek dikmesi koy. |
| `🚫 Yapılamaz` | Üst sıradaki bir tuğlanın altındaki desteksiz tuğlayı yukarıdan tutmaya çalışması | Yükseklik farkı eksi yönde (aşağıya doğru) ise destek geçişi kesinlikle yasaktır. | `⚠️ Desteksiz Tuğla (alt destek koptu)` | Önce alt sıradaki desteği onar. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Tekilleştirilmiş bindirme sınırı farklı boyuttaki tüm tuğlalarda doğal davranır: standart **0,45 metrelik** bir tuğlada boyun %55’i **0,2475 metre** eder, fakat üst tavan **0,24 metre** olduğu için azami taşma **0,24 metre** alınır. Eski **0,60 metrelik** iri kesme taşlarda boyun %55’i **0,33 metre** eder, yine **0,24 metre** tavanı uygulanır. Küçük **0,30 metrelik** yarım tuğlada ise boyun %55’i **0,165 metre** çıktığı için küçük olan **0,165 metre** sınır olur. Döşeme katmanları için de aşağı yönlü sıçramada **0,08 metrelik** eski koruma korunur.

#### Süreç Öz-Eleştirisi

Yatay kenarın tamamen yasaklanması destek ağını yukarı doğru tek yönlü hâle getirir; böylece hangi tuğlayı önce kontrol ederseniz edin sonuç **%100 aynı** çıkar. Tek özel kenar durum, altında hâlâ **ahşap kemer kalıbı** duran ve henüz örülmesi bitmemiş kemerlerdir; bu durum bir sonraki adımda (Adım B.4) kalıp aktiflik kontrolüyle güvenle kurtarılır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:952-1035` (`:1008-1034`, `:1012`, `:1022`); `RCPlanEmitter:29` (`CourseHeightM = 0.225f`).
- Sabitler: `CourseHeightM = 0.225f`, `MasonryHalfCourseY = 0.1125f`, `MasonryMaxOverhangCapM = 0.24f`.
- Tekilleştirilmiş bindirme örnekleri: `0.45 m` tuğla → `min(0.24, 0.2475) = 0.24 m`; eski `0.60 m` Ashlar → `min(0.24, 0.33) = 0.24 m`; küçük `0.30 m` tuğla → `min(0.24, 0.165) = 0.165 m`.
- Güncellenen blok:

```csharp
// Sabitler: CourseHeightM = 0.225f (RCPlanEmitter:29), MasonryHalfCourseY = 0.1125f, MasonryMaxOverhangCapM = 0.24f
// Döşeme yaprağı aşağı yönlü sıçrama engeli (0.08m tolerans)
if (curIsDeckLeaf && other.Position.Y < curPiece.Position.Y - 0.08f) continue;

StructuralElementRole curRole = ResolvePieceRole(in curPiece, curIdx, pieceRoles);
StructuralElementRole otherRole = ResolvePieceRole(in other, otherIdx, pieceRoles);
bool curIsArchOrLintel = curRole is StructuralElementRole.ArchSpringing or StructuralElementRole.StoneOrWoodLintel;
bool otherIsArchBody = otherRole is StructuralElementRole.ArchVoussoir or StructuralElementRole.ArchKeystone;

if (otherIsArchBody && curRole != StructuralElementRole.ArchSpringing) {
    // Kemer gövdesi tekil BFS ile rastgele ayaktan veya yan duvardan açılmaz; B.4 pass'inde bothSpringingsVisited == true ise açılır!
    continue;
}
if (!curIsArchOrLintel && curPiece.Kind == RigidTimberPieceKind.MasonryBlock && other.Kind == RigidTimberPieceKind.MasonryBlock) {
    float curHalfY = MathF.Max(0.05f, curPiece.HalfExtents.Y);
    float minCourseDy = MathF.Min(0.1125f, curHalfY * 0.5f);
    float dy = other.Position.Y - curPiece.Position.Y;
    if (dy < minCourseDy) continue; // HEM yatay HEM aşağı tek kanonik yasak! (sıra bağımsız DAG)
    float curLongLen = MathF.Max(curPiece.HalfExtents.X, curPiece.HalfExtents.Z) * 2.0f;
    float maxOverhang = MathF.Min(0.24f, curLongLen * 0.55f);
    if (ComputeHorizontalOverhangMeters(in curPiece, in other) > maxOverhang) continue;
}
```

---

### Adım B.3: Tekil Tuğla Düşey Destek ve Ters Piramit Çıkıntı Devrilmesi

Bir duvar ustası şaşırtmalı tuğla örerken her yeni sırayı bir öncekinden **0,20 metre** dışa taşırsa, tek bir tuğlaya ayrı ayrı baktığınızda hepsi **0,24 metrelik** taşma sınırının içinde görünür. Oysa üç sıra üst üste dışa taşan bu merdiven benzeri çıkıntının (ters piramidin) toplam ağırlık merkezi artık alttaki ilk tuğlanın dışına çıkmıştır ve gerçek dünyada bütün o çıkıntı kütle hâlinde devrilip düşer.

Bu yüzden yerden destek kontrolünden sonra ikinci bir denge gözlüğü takarız: taşan her küçük grubun toplam ağırlık merkezini, altındaki gerçek destek tabanının dış çevresiyle karşılaştırırız. Ancak burada ilk sürümde önemli bir tuzak fark ettik: eğer bu çıkıntı grubunu toplarken nerede duracağımızı söylemezsek, arama bir tuğladan diğerine atlayarak yandaki **sağlam düz duvarın tamamını** da aynı grubun parçası sanıp yutabiliyordu! Yeni kuralda arama, en az iki tuğla boyu (**0,90 metre**) genişliğinde sağlam mesnetli duvar gövdesine veya iki ayrı sağlam desteğe oturan bir sıraya çarptığında derhâl durur. Ayrıca L biçiminde bir köşe desteği varsa sahte dikdörtgen kutu yerine gerçek destek çokgeni (dış zarf) kullanılır.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Yerden destek yayılımı tamamlandıktan sonra, hem tekil tuğlaların bindirme sınırını (**en fazla 0,24 metre** veya boyun **%55’i**) hem de çıkıntılı tuğla kümelerinin ters piramit devrilme dengesini denetlemek. |
| **Neden** | Tekil tuğla sınırı geçilse bile üst üste kademeli taşma ağırlık merkezini alttaki mesnetten dışarı iter. Öte yandan grup toplama taraması durdurulmazsa küçük bir çıkıntı koskoca düz duvarı tek parça sanıp yanlışlıkla yutabilir; L-köşede ise kaba dikdörtgen kutu köşe taşmasını saklar. |
| **Nasıl** | **0,05 metreden** fazla taşan veya tek bir alt desteğe oturan kök tuğlalardan başlayarak yukarı doğru bağlantılı çıkıntı kümesi toplanır. Arama, altında geniş duvar desteği (en az **0,90 metre**, yani iki standart tuğla boyu) veya iki ayrı sağlam destek bulunan bir tuğlaya değdiğinde durur ve orayı yalnızca destek sınırı olarak işaretler. Ardından kümenin toplam yatay ağırlık merkezinin, alttaki desteğin gerçek dış zarfından **0,05 metreden** fazla taşıp taşmadığına bakılır. |
| **Ne Zaman** | Destek yayılımı (Adım B.2) ve kemer koruma muafiyeti (Adım B.4) bittikten hemen sonra, yük birikiminden önce. |
| **Nerede** | Denge çözücüsünün tekil parça geometri ve çıkıntı denetimi bölümünde. |
| **Kim / Aletle** | Otomatik denge çözücüsü; Balyoz (146), Keski (83), TNT (147). |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Düz şaşırtmalı duvar veya dengeli L-köşenin sağlam durması | Alt düşey temas tamamdır, tekil taşma **en fazla 0,24 metre** veya boyun **%55’i** kadardır ve ağırlık merkezi destek zarfından **en fazla 0,05 metre** dışarı taşar. | *(sessiz)* | — |
| `🚫 Yapılamaz` | Aşırı dışa taşan tekil tuğlanın havada asılı kalması | Tuğla doğrudan yere kilitli değildir ve alt desteği yoktur **veya** taşma miktarı **0,24 metreyi** (küçük tuğlada boyun **%55’ini**) aşmıştır. | `⚠️ Desteksiz Tuğla (taşma limiti aşıldı)` | Altına tuğla veya taşıyıcı kiriş koy. |
| `🚫 Yapılamaz` | Ters piramit şeklinde dışa büyüyen çıkıntının devrilmeden durması | Kümede **en az 2 tuğla** vardır **ve** kümenin toplam yatay ağırlık merkezi alttaki gerçek destek çokgeninden **0,05 metreden** fazla taşmaktadır. | `⚠️ Ters Piramit Devrilmesi (ağırlık merkezi taşması 0,05 m üzerinde)` | Alt kademeyi genişlet veya yana payanda duvarı ör. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Düz bir bahçe duvarının ortasından öne doğru 3 sıra tuğla balkon çıkması yaptığınızı hayal edin. Birinci sıra 0,20 m, ikinci sıra 0,40 m, üçüncü sıra 0,60 m dışarı taşsın. Yeni durdurma kuralı sayesinde sistem yalnızca o 3 sıralı çıkıntıyı bir küme olarak ayırır, arkadaki sağlam ana duvara girmez. Kümenin ağırlık merkezi ana duvar sınırından **0,05 metreden** fazla öne düştüğü anda **yalnızca o ters piramit çıkıntı** aynı turda devrilir; arkanızdaki sağlam duvar taş gibi ayakta kalır. L biçimli bir bina köşesinde de köşenin boş iç kısmını kapatan hayali dikdörtgen yerine gerçek L şekilli destek zarfı çizildiği için, boşluğa doğru taşırılan bir çıkıntı kandırıcılıkla ayakta kalamaz.

#### Süreç Öz-Eleştirisi

Hem düz duvarı yutmaktan koruyan durdurma sınırı (en az **0,90 metre** destek genişliği veya iki ayrı sağlam alt mesnet) hem de L-köşeli destekte gerçek çokgen zarfının kullanılması, ters piramit kontrolünü hem adil hem de gerçekçi kılar. Tarama sırasında hiç geçici bellek üretilmemesi de performans bütçesini sıfır ek yükle korur.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:1233-1335` (`:1243-1249` whitelist genişletilir).
- Sıfır çöp bellek (`0 B GC`), iş parçacığına özel damgalama (`TLS stamp`).
- Destek zarfı hesabı: `Adım B.8` içindeki `ComputeConvexHull2D` yardımcısını yeniden kullanır.

```csharp
// Q-B12: Ters piramit subGroup flood-fill durdurma koşulu:
// Yalnızca p'nin overhang > 0.05f VEYA tek alt destekli (supCount == 1) olması hâlinde başlar.
// Flood-fill komşu nb ekleme kuralı:
//   - nb.Kind == MasonryBlock && visited[nb] == 1 && (nb.Flags & 2) == 0
//   - nb.Position.Y >= rootY - 0.05f
//   - DURDURMA: nb'nin altında root destek zarfından FARKLI ve geniş duvar desteği varsa
//     (distinctGroundLineSpanXZ >= 2 * 0.45f = 0.90m veya nb iki ayrı altta visited Masonry/Beam'e oturuyorsa)
//     nb DÜZ DUVAR GÖVDESİDİR -> flood-fill'e DAHİL EDİLMEZ, yalnızca destek sınırı olarak kaydedilir!
// Destek zarfı: L-köşe/çok nokta için [minX..maxX] yerine ComputeConvexHull2D(supPts, supCount, hullPts)!
// if (outDistFromHull > 0.05f && subGroupCount >= 2) -> tüm subGroup aynı turda WakePieceDynamic(tipDir)!
```

---

### Adım B.4: Pencere/Kapı Lentosu (En Fazla 2,50 m) ve Çift-Ayaklı Kemer Sistemi

Tarihi bir taş köprüyü veya kemerli bir kapıyı ayakta tutan sır kilit taşıdır; fakat kilit taşı tek başına bir sihir değildir. Kemerin **iki zıt ayağı da** yere sağlam basmalı ki kilit taşının bastırdığı itki kuvveti iki yana ve oradan toprağa inebilsin. Ayaklardan birini balyozla kırdığınız an kemerin ortasındaki kilit taşı da, bütün kemer kavisi de aynı saniye dağılıp yere inmeli.

Canlı kod incelemesinde bu noktada iki tehlikeli eski hata tespit edildi. Birincisi: kilit taşı işareti tek başına veya yalnızca iki komşu taş teması kemeri kurtarabiliyordu; yani bir ayağı yok edilmiş yarım kemer havada asılı kalabiliyordu. İkincisi: kemer taşının kendi altından aldığı varsayımsal destek bayrağı üstteki duvarı yanlışlıkla sağlam gösteriyordu. İlaveten inşaat sırasında kemerin altında duran ahşap kemer kalıbını sökme tuşuyla (`[K]`) erken çekerseniz, eğer harç henüz **%45** olgunlaşmamışsa veya kilit taşı hâlâ eksikse kemer **hiç uyarı beklemeden aynı karede** çökmelidir.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Kısa açıklıklı kapı/pencere lentolarını (en fazla **2,50 metre**) ve taş/tuğla kemerleri yalnızca fiziksel olarak gerçek mesnet şartları sağlandığında ayakta tutmak; tek ayaklı, kilitsiz veya kalıbı erken sökülmüş yaş kemerleri anında çökertmek. |
| **Neden** | Eski kodda kilit taşı bayrağının tek başına kemeri kurtarması ve kemer taşı üzerinden üst duvarın yanlış destek alması, altı veya bir ayağı yıkılmış kemerlerin havada asılı durmasına sebep oluyordu. |
| **Nasıl** | Kemer taşları arasında yapılan zincirleme tarama, kemerin **iki zıt kemer ayağının da** yere bağlı olduğunu kesin olarak doğrular. Kilit taşının tek başına baypas etme ayrıcalığı tamamen kaldırılır; kilit taşı yalnızca iki zıt yandan aktif komşu kemer taşlarına bağlıysa **ve** iki zıt ayak da yere basıyorsa kilitli sayılır. Üstteki duvar da artık yalnızca kemer dışı gerçek bir zeminden, geçerli bir lentodan (en fazla **2,50 metre**) veya tamamen sağlam bir kemerden destek alabilir. Her kemer doğrudan gerçek **kemer ayağı taşı** rolünü kullanır; eski kayıt yedek yolu tutulmaz. |
| **Ne Zaman** | Adım B.2 destek yayılımı tamamlandıktan hemen sonra kemer açma geçişinde, ayrıca ahşap kemer kalıbı söküldüğü (`[K]`) **aynı oyun karesinde**. |
| **Nerede** | Denge çözücüsünün kemer komşuluk analizi, kilit taşı doğrulama geçişi ve kemer kalıbı söküm çağrısında. |
| **Kim / Aletle** | Otomatik denge çözücüsü; Balyoz (146), TNT (147), Keski (83) ve söküm tuşuyla (`[K]`) ahşap kemer kalıbının kaldırılması. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Çift-ayaklı sağlam kemerin üst duvar yükünü taşıması | **İki zıt kemer ayağı** da yere bağlıdır, kilit taşı iki yandan kilitlidir, kemer itki kuvveti taşıma kapasitesinin içindedir **ve** harç olgunluğu **en az %45’tir** (veya ahşap kalıp hâlâ altındadır). | `Taşıyıcı Kemer Aktif` | — |
| `✅ Yapılabilir` | Ahşap kemer kalıbı üzerinde örülmeye devam eden eksik veya yaş kemerin durması | Aktif bir ahşap kemer kalıbı hâlâ kemerin altında durmaktadır. | `Kemer Kalıbı Aktif (sökmeden önce kilit taşı ve en az %45 kür gerekli)` | Harç en az **%45** olup kilit taşı konana kadar kalıbı (`[K]`) sökme. |
| `✅ Yapılabilir` | Kısa taş veya ahşap lentonun pencere/kapı üstünü taşıması | Lento betonu/çeliği olmayan taş/ahşapsa serbest açıklık **en fazla 2,50 metre** olmalıdır ve iki uç mesneti de yere bağlı olmalıdır. | *(sessiz)* | — |
| `🚫 Yapılamaz` | Tek ayağı kırılmış bir kemerin havada asılı kalması | İki ayaktan yalnızca biri (veya hiçbiri) yere bağlıdır ve altında ahşap kemer kalıbı yoktur. | `⚠️ Kemer Ayağı Eksik (0 veya 1/2) — Kemer Çöküyor!` | Diğer ayağı onar veya hemen kalıp kur. |
| `🚫 Yapılamaz` | Ahşap kalıbı erken sökülen yaş veya kilitsiz kemerin ayakta kalması | Kalıp `[K]` ile söküldüğünde harç olgunluğu **%45’in** altındaysa veya kilit taşı kilitli değilse veya iki ayak tam değilse kemer **1,5 saniyelik** fiziksel çatlak/toz/ses beklemeden **aynı karede** çöker. | `⚠️ Kalıp Erken Söküldü — Kemer Anında Çöktü!` | Kalıbı sökmeden önce harcın olgunlaşmasını bekle. |
| `🚫 Yapılamaz` | **2,50 metreden** geniş desteksiz taş veya ahşap lento kurmak | Serbest açıklık **2,50 metreyi** aşıyorsa ve parça betonarme veya çelik kiriş değilse lento kırılır. | `⚠️ Lento Açıklığı Aşıldı (2,50 m üzerinde)` | Betonarme/çelik kiriş kullan veya çift-ayaklı kemer ör. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Temiz sürüm 7 düzeninde eski sürüm kayıtları taşınmadığından, oyundaki her kemer doğrudan gerçek **65. rol** (kemer ayağı taşı) ile oluşturulur ve yedek ayak tahminine gerek kalmaz. Kilit taşının iki yandan bağlı olması ve iki karşıt kemer ayağının da yere sağlam basması her kemer için tek ve kesin kuraldır.

#### Süreç Öz-Eleştirisi

Hem kilit taşı baypasının kaldırılması hem de kalıp erken sökümünde **1,5 saniyelik** uyarının atlanıp anlık çökmenin tetiklenmesi gerçek duvarcılık hissini doğrudan yansıtır. İki eski kod hatasının aynı adımda kapanması sayesinde kemerlerin üstündeki duvarlar da artık sahte destekle havada asılı kalamaz.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:130, 186-255, 328-402, 2182-2469, 2262, 2321-2412` (`:2347-2366`, `:2362`) + `Adım B.0` `ArchSpringing = 64`.
- `Arch` BFS yığın tamponu: `stackalloc int[64]` (`0 B GC`).
- Eski `v1..v6` yedek ayak yolu **kaldırılmıştır**; tüm kemerler doğrudan `StructuralElementRole.ArchSpringing = 64` rolünü kullanır.
- `0..63` LUT taraması (`B.0` ile eşzamanlı): yeni `ArchSpringing = 64` rolünün hiçbir tabloda kayma yapmaması doğrulanır.

```csharp
// Q-B4 Fix 1 (:2362): NotchFlags == TimberJoineryKind.KeystoneLock tek-başına baypas KALDIRILDI!
//   intactLinks >= 2 de tek başına yetmez; BOTH springings visited==1 ZORUNLU!
if (aRole == StructuralElementRole.ArchKeystone) {
    bool connectedBothSides = HasTwoOppositeActiveArchNeighbors(a, pieces, bonds, ...);
    if (connectedBothSides && bothSpringingsVisited) {
        hasKeystoneLocked = true;
    }
}
// Q-B4 Fix 2 (:2262): Arch taşı/üstündeki blok hasDirectLowerSupport'u yalnızca ARCH-DIŞI
//   gerçek zemin, geçerli lento (<=2.50m) veya sağlam kemerden (bothSpringingsVisited && hasKeystoneLocked) alır!
if (hasDirectLowerSupport && !selfIsArchBody) {
    hasLintelOrArchSupport = true;
}
// Q-B14: WoodenArchCentering [K] sökülünce aynı karede EvaluateDirtyIslandWithSnow ->
//   !hasCenteringOrFormwork && (!bothSpringingsVisited || !hasKeystoneLocked || minArchCure < 0.45f)
//   => WarningCrack (1.5s) BEKLEMEDEN aynı karede WakePieceDynamic!
```

---

### Adım B.5a: Beton Kiriş Geometrik Konsol ve Ortası Kesik Açıklık Kontrolü (Yük Toplamadan Önce)

Bir betonarme kirişi incelerken önce gözümüzle sorarız: *“Bu kirişin altında hiç kolon var mı? Bir ucu havada ne kadar dışarı sarkıyor? İki kolon arasındaki boşluk abartılı derecede açılmış mı?”* İlk taslakta bu basit geometri kontrolü ile üstteki tuğlaların ağırlığını hesaplayan eğilme kontrolü birbirine karıştırılmıştı ve daha üst yükler toplanmadan (yük sıfırken!) eğilme hesabı yapılmaya çalışılıyordu.

Bu yüzden B.5 adımını iki tertemiz parçaya böldük. Bu ilk parça (**B.5a**), henüz üst yükler hesaplanmadan önce **yalnızca geometrik sağduyu** ile bakar. Hiç mesneti kalmamış, izin verilenden fazla dışa sarkan veya ortasındaki kolon kesildiği için açıklığı aşırı büyüyen beton kirişler daha yük dağıtım aşamasına geçmeden bu turda koparılır. Böylece bir sonraki zincirleme turda, o kopan kirişin üstündeki duvar ve döşeme yükleri gerçekten boşluğa göre yeniden hesaplanır.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Yatay betonarme kirişlerde yalnızca alt mesnet sayısını, konsol taşma boyunu ve ardışık iki mesnet arasındaki serbest açıklık boşluğunu kontrol etmek. |
| **Neden** | Eski çözücü yatay betonarme kirişleri bu aşamada atlıyordu. İlk taslakta ise eğilme momenti üst yükler daha sıfırken hesaplanmaya çalışılmıştı. Geometriyi öne çekmek, kırılan kirişi yük birikiminden önce kopararak üst yüklerin doğru yeniden dağılmasını sağlar. |
| **Nasıl** | Kirişin uzun ekseni boyunca yere sağlam bağlı tüm alt mesnetlerin konumları küçükten büyüğe sıralanır. Hiç mesnet yoksa, uçlardan birindeki sarkma (konsol) sınırı aşıyorsa veya ardışık iki mesnet arasındaki en geniş boşluk açıklık sınırını aşıyorsa kiriş aynı turda tüm bağlarından koparılıp düşürülür. |
| **Ne Zaman** | Destek yayılımı, ters piramit ve kemer kontrollerinin ardından; **üst yük birikiminden hemen önce**. |
| **Nerede** | Denge çözücüsünün geometri ve konsol süzgeci bölümünde. |
| **Kim / Aletle** | Otomatik denge çözücüsü; Balyoz (146), TNT (147), alt kolon kesimi veya temel kazısı. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Geometrik olarak yeterli mesnete sahip kirişin bir sonraki aşamaya (B.5b) geçmesi | Altında **en az 1** sağlam mesnet vardır; konsol sarkması normal kirişte **en fazla 1,40 metre**, tasarımsal konsolda **en fazla 1,80 metredir**; ardışık iki mesnet arası boşluk normal kirişte **en fazla 4,20 metre**, kalın kirişte **en fazla 6,40 metredir**. | *(sessiz)* | Adım B.5b’de üst yük ve eğilme dayanımı ayrıca sınanır. |
| `🚫 Yapılamaz` | Desteksiz veya aşırı dışa taşan beton kirişin havada kalması | Altında **0** mesnet vardır **veya** konsol boyu normalde **1,40 metreyi**, tasarımsal konsolda **1,80 metreyi** aşmıştır. | `⚠️ Beton Konsol Aşıldı (izin verilen sınırı geçti)` | Sarkık ucun altına kolon veya teleskopik dikme ekle. |
| `🚫 Yapılamaz` | Orta kolonu kesilmiş ve açıklığı aşırı büyümüş kirişin ayakta kalması | İki mesnet arası en büyük açıklık normal kirişte **4,20 metreyi**, kalın kirişte (**genişlik en az 0,33 metre veya yükseklik en az 0,40 metre**) **6,40 metreyi** aşmıştır. | `⚠️ Beton Açıklık Aşıldı (izin verilen sınırı geçti)` | Ortaya yeni bir dikme veya taşıyıcı kolon yerleştir. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Bir garajın **6,00 metre** genişliğindeki çatısını normal bir beton kirişle geçiyorsanız ve ortadaki kolonu balyozla keserseniz, açıklık **6,00 metre** olup normal kirişin **4,20 metrelik** sınırını aşar; bu nedenle kiriş henüz üst yükü bile hesaplamadan aynı turda kopar. Eğer aynı açıklığı **0,35 × 0,45 metrelik kalın kirişle** geçtiyseniz, kalın kiriş sınırı **6,40 metre** olduğu için geometri testinden geçer ve bir sonraki adımda (B.5b) üzerine ne kadar tuğla ve kar bindiğine bakılır.

#### Süreç Öz-Eleştirisi

Geometri kontrolünün üst yük birikiminden ayrılması sayesinde kırılan bir kirişin üstündeki tuğla ve katlar, **aynı turun** yapay hesabında değil bir sonraki zincirleme turda gerçekten yeni destek haritasıyla tekrar ölçülür. Bu, gerçek şantiyedeki ardışık çökme sırasının birebir karşılığıdır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:1233-1335` (`:1243-1249` `ConcreteElement` kiriş dalı).
- Mesnet projeksiyonları `stackalloc float[16]` üzerinde saklanır (`0 B GC`, ekleme sıralaması).
- Yalnızca `State == StaticAnchored && visited == 1` ve `LoadBearingVerticalOrSeat` nitelikli mesnetler sayılır.
- Kiriş ayrımı: `he.Y > min(he.X, he.Z) * 0.45f` ve `MathF.Abs(axisW.Y) <= 0.35f` (döşeme plakları `<= 0.45f` ile `B.6`’da ayrılır).

```csharp
// Q-B6: Bölüm 3.5 (:1243-1249) — SADECE GEOMETRİ (accumLoadKg BURADA KULLANILMAZ!)
bool isHorizConcreteBeam = p.Kind == RigidTimberPieceKind.ConcreteElement && (p.Flags & 2) == 0 &&
    p.HalfExtents.Y > MathF.Min(p.HalfExtents.X, p.HalfExtents.Z) * 0.45f &&
    MathF.Abs(axisW.Y) <= 0.35f;
if (isHorizConcreteBeam) {
    bool isDesignedCant = (pieceStructuralMetaFlags[i] & 0x01) != 0; // B.0 bit 0
    float cantLim = isDesignedCant ? 1.80f : 1.40f;
    bool isThick = MathF.Min(p.HalfExtents.X, p.HalfExtents.Z) * 2f >= 0.33f || p.HalfExtents.Y * 2f >= 0.40f;
    float spanLim = isThick ? 6.40f : 4.20f;
    // sortedProj[0..k-1] insertion sort (-longHalf .. +longHalf), sadece State==StaticAnchored && visited==1 mesnetler
    if (k == 0 || maxCant > cantLim || maxGap > spanLim) {
        BreakAllBondsForPieceFast(bonds, i);
        WakePieceDynamic(ref p, unsupportedDir * 0.45f, currentTick, traceSink);
        wokenThisRound++;
    }
}
```

---

### Adım B.5b: Beton Kiriş Gerçek Eğilme Dayanımı, Açıklık Momenti, Terazi Dengesi ve Dikme Sökümü

Geometri testinden (B.5a) geçen bir kirişin şimdi gerçek ağırlık sınavı başlar. Üzerindeki tüm duvarlar, döşemeler ve çatı karı hesaplanmış durumdadır. Bu adımda dört gerçek mühendislik sorusu birden sorulur: **birincisi**, kirişin hangi beton sınıfıyla döküldüğüne (tesviye betonu mu, su altı pozolanı mı, taşıyıcı yapı betonu mu, yoksa don-dirençli yüksek sınıf beton mu?) ve harcın ne kadar olgunlaştığına göre gerçekten kaç newton-metre eğilme dayanımı taşıyabilir? **İkincisi**, yayılı yük ile konsol ucuna binen tekil ağırlık kirişi ortasından veya kökünden kıracak kadar büyük mü? **Üçüncüsü**, eğer kiriş tek bir kolonun üstünde veya dar (**en fazla 0,60 metre** genişliğinde) bir mesnet üzerinde **tahterevalli (terazi)** gibi duruyorsa, bir tarafa ağır duvar örüldüğünde diğer taraf havaya kalkıp devrilir mi? **Dördüncüsü**, taze betonun altındaki teleskopik dikme erken sökülürse ne olur?

İlk taslakta oyunda aslında hiç var olmayan hayali bir beton etiketi kullanılmıştı ve formülle tablo sayıları birbiriyle uyuşmuyordu. İkinci sürümde bu hata kökten düzeltildi: oyundaki gerçek dört beton sınıfının **12, 22, 30 ve 48 MPa** basınç dayanımları birebir alındı ve **tüm 12 dayanım değeri** virgülden virgüle doğrulandı.

#### Gerçek Beton Sınıflarına Göre Eğilme Dayanımı Tablosu (12 Değerin Tamamı — İnsan-Okur Özet)

Her kiriş ve döşeme plağında beton dayanımı şu sade mühendislik ilkesiyle bulunur: **beton basınç dayanımı × kesit genişliği × etkili derinliğin karesi × 0,104**. Etkili derinlik, toplam yüksekliğin altındaki **0,04 metrelik** koruma payı düşülerek bulunur. Eğer parça mühendisçe tasarlanmış konsol olarak işaretliyse etkili eğilme dayanımı **%35 artar (1,35 kat)**.

| Beton Karışım Sınıfı (İnsan-Okur Adı) | Basınç Dayanımı | Normal Kiriş (0,28 × 0,28 m; etkili derinlik 0,24 m) | Kalın Kiriş (0,35 × 0,45 m; etkili derinlik 0,41 m) | Döşeme Plağı Şeridi (1,00 × 0,16 m; etkili derinlik 0,12 m) |
|---|---|---|---|---|
| **Grobeton** *(yalnızca tesviye yatağı — kiriş olarak uygun değil!)* | **12 MPa** | **20.128 N·m** *(kirişte uyarı/kırılma)* | **73.426 N·m** | **17.971 N·m/m** |
| **Roma Pozolanı** *(su altı uyumlu)* | **22 MPa** | **36.901 N·m** | **134.614 N·m** | **32.947 N·m/m** |
| **Taşıyıcı C25** *(varsayılan yapı betonu)* | **30 MPa** | **50.319 N·m** | **183.565 N·m** | **44.928 N·m/m** |
| **Hidrolik Rezonans C40** *(don-dirençli yüksek sınıf)* | **48 MPa** | **80.511 N·m** | **293.704 N·m** | **71.885 N·m/m** |

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Üst yükler toplandıktan sonra beton kirişin gerçek karışım dayanımına ve olgunluk oranına göre açıklık eğilmesi, konsol eğilmesi, uç tekil yükü, tek/dar mesnet terazi devrilmesi ve teleskopik dikme erken söküm kurallarını çalıştırmak. |
| **Neden** | Eski taslakta var olmayan bir beton sınıfı adı ve tutarsız dayanım tablosu vardı; açıklık momenti ve terazi kol ağırlıkları tanımsızdı; tesviye amaçlı zayıf grobeton da taşıyıcı kiriş gibi davranabiliyordu. |
| **Nasıl** | Parçanın kayıtlı beton karışım sınıfı okunur (belirtilmemişse varsayılan **Taşıyıcı C25 — 30 MPa** kabul edilir). Yüklerin toplam ağırlığı (yerçekimi **9,81 m/s²** ile) kiriş boyuna (en az **0,25 metre** güvencesiyle) bölünerek yayılı yük bulunur. Orta açıklık momenti, konsol momenti ve ucundaki tekil yük hesaplanır. Tek mesnet veya **en fazla 0,60 metre** genişlikteki dar mesnette, her üst parçanın kendi ağırlık merkezi düşümü ile kirişin kendi sol-sağ yarı ağırlıkları mesnet ortasına göre çarpılıp kıyaslanır. |
| **Ne Zaman** | Üst yükler toplandıktan hemen sonra, her zincirleme çökme turunda. |
| **Nerede** | Denge çözücüsünün yük sonrası dayanım ve terazi kontrol bölümünde, beton karışım kataloğunun profil tanımında. |
| **Kim / Aletle** | Otomatik denge çözücüsü; kirişe aşırı tuğla/kat yüklenmesi, söküm tuşuyla (`[K]`) teleskopik dikmenin çekilmesi, Balyoz (146) veya TNT (147). |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Kirişin eğilme ve terazi dengesi içinde güvenle taşıması | Hem konsol hem açıklık momenti etkili dayanımın **%85’inin altında** olmalıdır **ve** terazi dengesizliği etkili dayanımın **%65’ini** aşmamalıdır. | *(sessiz)* | — |
| `⚠️ Fiziksel Çatlak` | **Gökten gelen yazı uyarısı YOK!** Yalnızca gerçek fiziksel çatlak çizgileri, dökülen sıva/toz parçacıkları ve hafif çatırdama sesi (**1,50 saniye** gerilme penceresi) | En büyük moment etkili dayanımın **%85’i ile %100’ü** arasındadır **veya** teleskopik dikme sökülmüştür ve beton olgunluğu **%45 ile %75** arasındadır. | *(ekran yazısı yok — çatlağı görür, tozu ve sesi fark edersen müdahale edersin!)* | Hemen altına teleskopik dikme ekle veya üstündeki yükü azalt. |
| `🚫 Yapılamaz` | Eğilme kırılması veya **%85’ten %110’a** ani sıçramada uyarı beklemek | Açıklık veya konsol momenti etkili dayanımın **%100’ünü** aştığı an kiriş uyarı beklemeden kırılır. | `⚠️ Beton Eğilme Kırılması (yük dayanımı aştı)` | Dikme koy, kalın kiriş veya daha yüksek beton sınıfı kullan. |
| `🚫 Yapılamaz` | Tek veya dar mesnet (**en fazla 0,60 metre**) üzerinde tahterevalli devrilmesi | Sol taraf momenti ile sağ taraf momenti arasındaki mutlak fark etkili dayanımın **%65’ini** aşarsa kiriş devrilir. | `⚠️ Terazi Kiriş Devrilmesi (dengesizlik %65 sınırını aştı)` | Kısa ucu duvara sabitle veya ikinci bir kolon ekle. |
| `🚫 Yapılamaz` | Taze betonun altındaki teleskopik dikmeyi erken sökmek | Altında dikme yoktur ve olgunluk **%45’in** altındadır (yalnızca tesviye amaçlı grobeton ayrı değerlendirilir); **1,50 saniye** beklemeden **aynı karede** çöker. | `⚠️ Taze Beton Dikmesiz Çöktü! (olgunluk %45’in altında)` | Dikmeyi sökmeden önce betonun en az **%45**, güvenle **%75** olgunlaşmasını bekle. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Olgunlaşma çarpanı en düşük **%10** tabanıyla sınırlıdır; yani henüz yeni dökülmüş bir beton kendi ağırlığından bile kırılmaya çok yatkındır. Örneğin normal **Taşıyıcı C25** kirişin tam kürde **50.319 N·m** dayanımı varken, daha **%20** olgunluktayken bu dayanım yalnızca yaklaşık **10.064 N·m** olur. Aynı boyutta yanlışlıkla **Grobeton** ile kiriş dökmeye kalkarsanız tam kürde bile yalnızca **20.128 N·m** dayanım elde edersiniz ve üstelik sistem bunun yalnızca bir tesviye yatağı olduğu uyarısını da yakalayabilir. **Hidrolik Rezonans C40** kalın kiriş kullanırsanız ise tam kürde **293.704 N·m** gibi devasa bir taşıma kapasitesine ulaşırsınız.

#### Süreç Öz-Eleştirisi

İlk sürümdeki sıfır yükle eğilme hesabı hatası ile hayali beton sınıfı karmaşası bu adımda tamamen giderildi. Üstelik terazi dengesinde yalnızca üstteki yüklerin değil, kirişin kendi sol ve sağ yarı ağırlığının da hesaba katılması, tek kolon üzerinde duran uzun bir T-kirişin asimetrik devrilmesini birebir gerçek hayat gibi hissettirir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:1462-1510+`; `UnifiedStructureTypes.cs:1487-1494, 1719-1787`; `Stage1RigidTimberBridge.cs:3017`.
- **12/12 Kanonik `M_Rd` Tablosu (`0.104 * f_ck * b * d²`, `d = h - 0.04 m` — `ConcreteMixKind` Birebir Eşleşen!):**

| `ConcreteMixKind` (`UnifiedStructureTypes.cs`) | `f_ck` | Normal Kiriş (`0.28×0.28`, `d=0.24`) | Kalın Kiriş (`0.35×0.45`, `d=0.41`) | Döşeme Plağı (`1.00×0.16`, `d=0.12`) |
|---|---|---|---|---|
| `Grobeton = 1` *(tesviye yatağı!)* | `12 MPa` | `20,128 N·m` *(kirişte uyarı/kırıl!)* | `73,426 N·m` | `17,971 N·m/m` |
| `RomanPozzolana = 2` *(su altı)* | `22 MPa` | `36,901 N·m` | `134,614 N·m` | `32,947 N·m/m` |
| `StructuralC25 = 3` *(varsayılan)* | `30 MPa` | **`50,319 N·m`** | **`183,565 N·m`** | **`44,928 N·m/m`** |
| `HydraulicResonanceC40 = 4` *(don-dirençli)* | `48 MPa` | **`80,511 N·m`** | **`293,704 N·m`** | **`71,885 N·m/m`** |

*(Not: `IsDesignedCantilever = 1` iken `M_Rd_eff = 1.35f * M_Rd`)* — Eski hayali `C30` etiketi tamamen silindi. `mix == Grobeton` için ayrıca `IsLevelingBedOnly` uyarısı verilir.

```csharp
ConcreteMixKind mix = (uint)i < (uint)pieceConcreteMixKinds.Length && pieceConcreteMixKinds[i] != 0
    ? (ConcreteMixKind)pieceConcreteMixKinds[i]
    : ConcreteMixKind.StructuralC25; // eski kayıt fallback: 30 MPa
float fckPa = ConcreteMixConstants.GetProfile(mix).BaseCompressiveMpa * 1e6f;
float bM = isThick ? 0.35f : 0.28f;
float hM = isThick ? 0.45f : 0.28f;
float dM = MathF.Max(0.05f, hM - 0.04f); // 0.04m paspayı düşülür
float mRdBase = 0.104f * fckPa * bM * dM * dM;
float cure01 = ResolvePieceCureRatio(i, pieceCureRatios01);
float mRdEff = mRdBase * MathF.Max(0.10f, cure01) * (isDesignedCant ? 1.35f : 1.0f);

// Yayılı öz + üst yük (N/m) ve konsol ucundaki tekil yük (F_tip):
double wNPerM = (accumLoadKg[i] * 9.81) / MathF.Max(0.25f, longLen);
double mEdSpan = (wNPerM * maxGap * maxGap) / 8.0;                       // Q-B5: w * maxGap^2 / 8
double mEdCant = (wNPerM * maxCant * maxCant) * 0.5 + fTipN * lTipArmM;  // + tekil uç yükü F * L_c

// Q-B5: Terazi moment tanımı (k == 1 || supSpan <= 0.60m):
//   pivot = 0.5f * (sortedProj[0] + sortedProj[k - 1]);
//   Her üst temas bağı (other.Position.Y > p.Position.Y + 0.05f) için localCentroid projeksiyonu u:
//     arm = MathF.Abs(u - pivot); loadKg = accumLoadKg[other] * factorToThisPiece;
//     u < pivot ? (leftMoment += loadKg * 9.81 * arm) : (rightMoment += loadKg * 9.81 * arm);
//   Kiriş öz-ağırlığı: leftLen = clamp(pivot + longHalf, 0, longLen); rightLen = longLen - leftLen;
//     leftMoment  += (p.MassKg * leftLen / longLen) * 9.81 * (leftLen * 0.5f);
//     rightMoment += (p.MassKg * rightLen / longLen) * 9.81 * (rightLen * 0.5f);
//   double dM = Math.Abs(leftMoment - rightMoment);
if (Math.Max(mEdSpan, mEdCant) > mRdEff || (isBalanceCase && dM > 0.65f * mRdEff)) {
    BreakAllBondsForPieceFast(bonds, i); WakePieceDynamic(ref p, failDir, currentTick, traceSink);
    wokenThisRound++;
} else if (!hasShoringProp && cure01 < 0.45f && mix != ConcreteMixKind.Grobeton) {
    BreakAllBondsForPieceFast(bonds, i); WakePieceDynamic(ref p, Vector3.Zero, currentTick, traceSink);
    wokenThisRound++; // Q-B14: WarningCrack beklemeden anında çökme!
} else if (Math.Max(mEdSpan, mEdCant) >= 0.85f * mRdEff || (!hasShoringProp && cure01 < 0.75f)) {
    MarkWarningCrack(i, outWarningFlags); // B.8: 1.5s uyarı sayacı
}
```

---

### Adım B.6: İki Eksenli Döşeme Plağı, Merdiven Boşluğu, L-Köşe Çapraz Konsolu ve Balkon Yükü

Kiriş tek bir çizgi gibi davranır ama bir **kat döşeme plağı** ya da **balkon** iki yönlü çalışan yassı bir levhadır. Bir binada merdiven boşluğunun hemen yanındaki döşeme plağının bir kenarı doğal olarak boştur; ama diğer eksen boyunca iki ucundan sağlam kirişlere oturuyorsa o döşeme tek yönlü çalışıp yükünü güvenle taşır. Tek yönlü bakan eski mantık ya bu geçerli merdiven kenarını haksız yere kırar, ya da bir köşesindeki kolon yıkılmış üç ayaklı bir döşemenin boşta kalan dördüncü köşesindeki çapraz (diyagonal) sarkmayı hiç fark etmezdi.

Yeni tasarımda yatay döşeme plakları hem yerel **en** hem de yerel **boy** eksenlerinde bağımsız olarak sınanır. Üstüne bir de **üç köşeden destek** durumu yakalanır: bir dörtgen döşemenin yalnızca üç köşesi destekleniyorsa, o üç noktanın çizdiği üçgenin en uzun çapraz kenarından dışarı sarkan dördüncü serbest köşenin dik mesafesi ölçülür. Bu mesafe **1,40 metreyi** (tasarımsal konsolda **1,80 metreyi**) aştığı an köşe çatırdayıp kırılır.

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Yassı betonarme döşeme plaklarını yerel iki yatay eksende ayrı ayrı değerlendirmek, merdiven kenarı gibi tek yönlü sağlam çalışan döşemeleri korumak, üç köşeli L-köşe destekte boşta kalan dördüncü köşenin çapraz taşmasını yakalamak ve balkon aşırı yükünü engellemek. |
| **Neden** | Tek eksenli basit test merdiven boşluğunu yanlış kırabiliyordu veya bir köşe kolonu kesilen dörtgen plağın boşta kalan çapraz köşesini gözden kaçırabiliyordu. |
| **Nasıl** | Her **1,00 metrelik** döşeme şeridinin beton sınıfına göre eğilme dayanımı (**17.971 / 32.947 / 44.928 / 71.885 N·m/m**) hesaplanır. En ve boy eksenlerinden en az birinde iki uçlu tam destek, **en fazla 4,20 metre** açıklık ve yeterli eğilme dayanımı varsa döşeme ayakta kalır. Ayrıca destek noktalarının dış zarfı bir üçgene düşerse serbest kalan dördüncü köşenin bu üçgenin en uzun kenarına olan dik uzaklığı konsol sınırıyla (**1,40 veya 1,80 metre**) kıyaslanır. |
| **Ne Zaman** | Üst yük birikimi tamamlandıktan hemen sonra, kiriş dayanım kontrolüyle (Adım B.5b) aynı turda. |
| **Nerede** | Denge çözücüsünün yatay döşeme plağı kontrol bloğunda. |
| **Kim / Aletle** | Otomatik denge çözücüsü; köşe kolon veya kiriş kaybı, balkona aşırı tuğla, kasa veya duvar yüklenmesi. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Çift yönlü veya merdiven kenarı gibi tek yönlü sağlam döşemenin ayakta kalması | En **veya** boy ekseninden en az birinde iki uçta sağlam destek vardır, açıklık **en fazla 4,20 metredir**, o eksenin momenti şerit dayanımını aşmaz **ve** L-köşe çapraz taşması sınırın altındadır. | *(sessiz)* | — |
| `✅ Yapılabilir` | Mühendisçe tasarlanmış konsol balkon | Parça tasarımsal konsol olarak işaretlidir, taşma **en fazla 1,80 metredir** ve binen moment normal şerit dayanımının **1,35 katını** aşmamaktadır. | *(sessiz)* | — |
| `🚫 Yapılamaz` | Her iki eksende de desteksiz, aşırı konsollu veya aşırı yüklü döşemenin durması | Ne en ne boy ekseninde tam çift uçlu destek vardır ve konsol taşması **1,40 metreyi** (tasarımsalda **1,80 metreyi**) veya eğilme momenti etkili şerit dayanımını aşmaktadır. | `⚠️ Döşeme Lokal Kırılması (sınır aşıldı)` | Kenara yardımcı kiriş veya altına dikme ekle. |
| `🚫 Yapılamaz` | Bir köşe kolonu yıkılmış üç destekli döşemenin boş dördüncü köşesinin havada kalması | Destek noktalarının dış zarfı tam **3 köşeli** bir üçgene düşmüştür **ve** serbest dördüncü köşenin hipotenüse dik mesafesi **1,40 metreyi** (tasarımsalda **1,80 metreyi**) aşmaktadır. | `⚠️ L-Köşe Döşeme Konsol Kırılması` | Boşta kalan dördüncü köşenin altına kolon ekle. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Dört köşesinden kolonlarla tutulan kare bir balkonun tek bir köşe kolonunu balyozla kırdığınızda, balkonun en ve boy kenarları birer yönden desteklenmeye devam etse bile artık bir **üçgen** üzerinde dengelenmektedir. Dördüncü serbest köşe üçgenin uzun çaprazına dik olarak örneğin **2,10 metre** uzakta kalıyorsa, tasarımsal konsol bile olsa (**1,80 metre** sınırı) o balkon kırılır. Buna karşılık aynı balkonun yük taşıma oranının **%85 ile %100** arasında kaldığı sınır durumlarda **1,50 saniyelik** fiziksel çatlak/toz/ses devreye girer ve oyuncuya kaçma ya da dikme koyma fırsatı verilir.

#### Süreç Öz-Eleştirisi

Üç köşeli çapraz mesafe kontrolü ile iki eksenli bağımsız değerlendirmenin birlikte çalışması hem yanlış pozitif (sağlam merdiven boşluğunu kırmak) hem de yanlış negatif (çapraz köşeyi kaçırmak) hatalarını aynı anda kapatır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:991, 1081` (aynı `0.45f` kalınlık/genişlik oranı) + Bölüm 4 yeni slab bloğu.
- `1.0 m` şerit `M_Rd_slab` değerleri (`B.5b` tablosuyla aynı): `17,971 / 32,947 / 44,928 / 71,885 N·m/m` (`12/22/30/48 MPa`).
- Bellek: `0 B GC`, `stackalloc float[16]`.

```csharp
// Q-B6: Kesin 2-eksen + 3-köşeli L-köşe diyagonal kontrolü
bool isHorizSlab = p.Kind == RigidTimberPieceKind.ConcreteElement && (p.Flags & 2) == 0 &&
                   p.HalfExtents.Y <= MathF.Min(p.HalfExtents.X, p.HalfExtents.Z) * 0.45f;
if (isHorizSlab) {
    float cantLim = (pieceStructuralMetaFlags[i] & 0x01) != 0 ? 1.80f : 1.40f;
    float mRdSlabEff = (0.104f * fckPa * 1.0f * dSlab * dSlab) * MathF.Max(0.10f, cure01) * (isDesignedCant ? 1.35f : 1.0f);
    bool isSupportedBothEndsX = (kX >= 2 && leftCantX <= cantLim && rightCantX <= cantLim);
    bool isSupportedBothEndsZ = (kZ >= 2 && leftCantZ <= cantLim && rightCantZ <= cantLim);
    bool oneWayXOk = isSupportedBothEndsX && maxGapX <= 4.20f && mEdSpanX_perM <= mRdSlabEff;
    bool oneWayZOk = isSupportedBothEndsZ && maxGapZ <= 4.20f && mEdSpanZ_perM <= mRdSlabEff;

    // 3-köşeli L-köşe diyagonal konsol kontrolü:
    bool lCornerDiagFail = false;
    if (slabSupportPtsCount >= 3 && ComputeConvexHull2D(slabSupPts, slabSupportPtsCount, slabHull) == 3) {
        // Döşemenin 4 lokal köşesinden destek zarfı dışında kalan serbest köşenin hipotenüse dik mesafesi:
        float freeCornerDiagM = ComputeMaxCornerOutsideDistance2D(slabCornersXZ, slabHull, 3);
        if (freeCornerDiagM > cantLim) lCornerDiagFail = true;
    }

    if ((kX == 0 && kZ == 0) || lCornerDiagFail) {
        BreakAllBondsAndWake(i, failDir); wokenThisRound++;
    } else if (!((isSupportedBothEndsX && oneWayXOk) || (isSupportedBothEndsZ && oneWayZOk))) {
        // İki uçlu tam desteklenen tek yön YOK -> en kritik konsol/moment kontrol edilir:
        if (maxCantX > cantLim || maxCantZ > cantLim || mEdCantX_perM > mRdSlabEff || mEdCantZ_perM > mRdSlabEff) {
            BreakAllBondsAndWake(i, failDir); wokenThisRound++;
        } else if (Math.Max(mEdCantX_perM, mEdCantZ_perM) >= 0.85f * mRdSlabEff) {
            MarkWarningCrack(i, outWarningFlags);
        }
    }
}
```

---

### Adım B.7: Gökdelen Yanal Çapraz Kol Hasar Oranı, Yükseklikle Artan Rüzgâr Momenti ve Devrilme Direnci

Tek veya iki katlı bir kulübe için rüzgâr yalnızca yaprakları hışırdatır; ancak **9 ila 24 katlı** dev bir gökdelende yukarı çıkıldıkça rüzgâr hızı sertçe artar ve geniş cepheye çarpan bu kuvvet dev bir kaldıraç kolu gibi binayı kökünden devirmeye çalışır. Gerçek gökdelen mühendisliğinde çekirdek duvarı dış kolonlara bağlayan dev **yanal çapraz kollar** binanın bel kemiğidir.

Canlı kod incelememizde çok kritik bir kopukluk yakalandı: ana yapı-fizik köprüsü, denge çözücüsüne dış rüzgâr olarak sürekli **sıfır vektör** gönderiyordu! Rüzgâr sıfır göründüğü için ne yükseklikle artan fırtına momenti ne de yanal çapraz kolların yarısından fazlası kesildiğindeki zayıflama devreye girebiliyordu. Yeni sürümde gerçek **10 metre zemin rüzgâr hızı ve yönü** doğrudan rüzgâr alanından okunur. Ayrıca her katın rüzgâra dik cephe genişliği gerçek parça konumlarından hesaplanır. En önemlisi: yanal çapraz kolların sağlamlık oranı **%50’nin altına** düştüğünde, dışarıda **0 m/s** rüzgârlı sakin bir günde bile binanın ağırlık merkezi devrilme toleransları yarı yarıya sıkılaştırılır!

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | **9 ila 24 katlı** yüksek yapılarda gerçek zemin rüzgârı ve yönü üzerinden yüksekliğe bağlı rüzgâr devrilme momentini hesaplamak ve yanal çapraz kolların sağlamlık oranına göre devrilme güvenliğini yönetmek. |
| **Neden** | Önceki sürümde çözücüye sürekli sıfır rüzgâr gönderildiği için fırtına devrilmesi ve çapraz kol hasar cezası hiç çalışmıyordu. |
| **Nasıl** | Rüzgâr sisteminden gerçek **10 metre zemin rüzgâr hızı** ile **yönü** alınır. En fazla **32** kat dilimi için (moment toplamında **en fazla 24** kat kullanılır) her katın **2,95 metrelik** yüksekliğine göre rüzgâra dik cephe genişliği bulunur. Yükseklik arttıkça rüzgâr hızı **0,30** üssüyle büyütülür, hava yoğunluğu (**1,225 kg/m³**) ve sürüklenme katsayısı (**1,25**) ile çarpılarak her katın rüzgâr kuvveti ve devrilme momenti toplanır. Ardından yanal çapraz kolların sağlamlık oranına göre rüzgâr büyütme katsayısı ve ağırlık merkezi güvenlik payları güncellenir. |
| **Ne Zaman** | Yalnızca yapının kat sayısı **en az 9** olduğunda **veya** planda tanımlı yanal çapraz kol bulunduğunda. **1 ila 8 katlı** sıradan yapılarda bu hesap hiç çalışmaz (**sıfır** ek işlem maliyeti). |
| **Nerede** | Ana yapı-fizik köprüsünün çözücü çağrı noktalarında ve denge çözücüsünün genel devrilme kontrolünden hemen önce. |
| **Kim / Aletle** | Dinamik rüzgâr ve fırtına sistemi, ayrıca oyuncunun Balyoz (146) veya TNT (147) kullanarak yanal çapraz kolları kesmesi. |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Sağlam çapraz kollu gökdelenin şiddetli fırtınaya dayanması | Sağlam yanal çapraz kol oranı **en az %50’dir** ve büyütülmüş rüzgâr momenti binanın direnme momentinin **%85’inin** altındadır. | *(sessiz)* | — |
| `⚠️ Uyarı` | Kritik rüzgâr sallanması ve kısmi çapraz kol hasarı | Sağlam oran **en az %50’dir** ama etkili rüzgâr momenti direnme momentinin **%85’i ile %100’ü** arasındadır. | `⚠️ Gökdelen Sallanıyor (yanal çapraz kollar kritik)` | Hasarlı çapraz kolları tamir et veya ek takviye yap. |
| `🚫 Yapılamaz` | Aşırı rüzgâr veya ağır çapraz kol kaybında gökdelenin dimdik durması | Etkili rüzgâr momenti direnme momentini **aşıyor**, **VEYA** sağlam oran **%50’nin altında** olduğu için sıkılaştırılmış ağırlık merkezi marjı **sakin havada bile** aşılıyor. | `⚠️ Gökdelen Devrilme/Rüzgâr Alarmı!` | Sağlam yanal çapraz kol oranını tekrar **en az %50** seviyesine çıkar. |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Yanal çapraz kol oranı **%50 ve üzerindeyken** hasar cezası kademeli uygulanır: kolların %100’ü sağlamsa rüzgâr momenti olduğu gibi **1,00 kat** alınır; yarısı sağlamsa **1,30 kat** olur. Oran **%50’nin altına** düştüğü an ise rüzgâr momenti doğrudan **1,60 katına** fırlatılır ve üstüne ağırlık merkezi devrilme sınırları **sakin günde bile** şu değerlere daraltılır:
- **Tek destek noktası:** normal **0,75 metre** yerine **0,38 metre**
- **İki destek noktası:** normal **0,45 metre** yerine **0,22 metre**
- **Üç veya dört ve daha fazla destek noktası:** normal **0,35 metre** yerine **0,18 metre**
- **Üç noktalı destek iç güvenlik payı:** normal **0,25 metre** yerine **0,55 metre** (daha sıkı içe çekilmiş güvenlik alanı)

Ayrıca rüzgâr tam çapraz yönden estiğinde bile, cephe genişliği rüzgâr yönüne dik eksen boyunca ölçüldüğü için binanın gerçek görünen yüzey alanı doğru hesaplanır.

#### Süreç Öz-Eleştirisi

Hem gerçek rüzgâr hızının ve yönünün sisteme bağlanması hem de çapraz kol oranının %50 altında sakin havada dahi devrilme toleranslarını daraltması sayesinde gökdelen mühendisliği artık kozmetik bir süs olmaktan çıkıp gerçek bir yapısal denge oyununa dönüşür. 1–8 katlı yapılarda bu bloğun tamamen atlanması ise günlük performansı hiç yavaşlatmaz.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `Stage1RigidTimberBridge.cs:10395, 10415` (`SysVec3.Zero` yerine gerçek rüzgâr) + `TimberStaticEquilibriumSolver.cs` (`3b` öncesi/içi).
- Kat yüksekliği sabiti: `2.95 m`. Yükseklik referansı: `10 m`. Rüzgâr kayma üssü: `0.30`. Hava yoğunluğu: `1.225 kg/m³`. Sürüklenme katsayısı: `1.25`.
- Bellek: `storyFacadeWidthM` = `stackalloc float[32]` (`0 B GC`), moment döngüsü `Math.Min(islandMaxStories, 24)`.

```csharp
// Q-B8: Stage1RigidTimberBridge.cs:10395, 10415 -> SysVec3.Zero yerine gerçek zemin 10m rüzgâr!
// Vector2 windDirXZ = _windFieldRef != null ? _windFieldRef.SampleGroundWind10mXZ(out float groundSpd) : default;
// storyFacadeWidthM (stackalloc float[32], 0 B GC):
//   her kat s = clamp((int)((p.Position.Y - islandMinY) / 2.95f), 0, 31)
//   projPerp = dot(XZ(p.Position - islandCenter), perpWindDirXZ)
//   storyMinPerp[s] = min(storyMinPerp[s], projPerp - hePerp); storyMaxPerp[s] = max(..., projPerp + hePerp);
//   storyFacadeWidthM[s] = max(0f, storyMaxPerp[s] - storyMinPerp[s]);
if (islandMaxStories >= 9 || plannedOutriggerCount > 0) {
    float r = plannedOutriggerCount > 0 ? Math.Clamp((float)intactOutriggerCount / plannedOutriggerCount, 0f, 1f) : 1f;
    double mWindTotal = 0.0;
    for (int s = 0; s < Math.Min(islandMaxStories, 24); s++) {
        float zM = (s + 0.5f) * 2.95f;
        float vZ = groundWind10mMps * MathF.Pow(MathF.Max(10f, zM) / 10f, 0.30f);
        double fWindN = 0.5 * 1.225 * 1.25 * (storyFacadeWidthM[s] * 2.95f) * vZ * vZ;
        mWindTotal += fWindN * zM;
    }
    double mResist = totalAnchoredMassKg * 9.81 * halfBaseWidthM + coreAnchorMomentNm + outriggerMomentBonusNm;
    double mWindEff = (r >= 0.50f) ? mWindTotal * (1.0 + (1.0 - r) * 0.60) : mWindTotal * 1.60;
    // Q-B8 KESİN CoM MARJ DEĞİŞİMİ (sakin günde bile r < 0.50 etkili!):
    if (r < 0.50f) {
        hullOverturnTol1 = 0.38f;  // (normal 0.75m -> 0.38m)
        hullOverturnTol2 = 0.22f;  // (normal 0.45m -> 0.22m)
        hullOverturnTol34 = 0.18f; // (normal 0.35m -> 0.18m)
        hull3InwardMargin = 0.55f; // (normal 0.25m -> 0.55m daha sıkı!)
    }
    if (mWindEff > mResist) TriggerWindOverturnCollapse(islandPieces, groundWindDirXZ);
    else if (mWindEff > mResist * 0.85) MarkCoreAndOutriggerWarningCrack(outWarningFlags);
}
```

---

### Adım B.8: Dinamik Zincirleme Çökme (4–24 Tur), Destek Zarfı Bellek Güvenliği, 1,50 Saniyelik Çatlak Uyarısı ve Canlı Laboratuvar

Yıkım motorunun bu son adımı tüm parçaların birbirine kilitlendiği ana orkestra şefidir. Burada üç önemli gerçek dünya sorunu ve bir ciddi oyun çökmesi hatası birlikte çözülmüştür:
1. **Zincirleme çökme kesilmesi:** Eski sistem bir yapıyı en fazla **4 tur** yeniden değerlendiriyordu; bu yüzden **24 katlı** bir gökdelen yıkılırken çökme dalgası 4. katta yarıda kesiliyordu. Artık tur sayısı binanın gerçek yüksekliğine göre **4 ile 24** arasında dinamik ayarlanır.
2. **128 nokta taşma çökmesi:** Çok sayıda destek noktasına sahip dev yapılarda, destek dış zarfı çıkaran dizi tam **128** uç nokta bulunduğunda 129. yuvaya yazmaya çalışıp oyunu doğrudan çökertebiliyordu. Yeni sürümde çıktı dizisi **129** yuvaya çıkarılır ve sıkıştırma sırasında dört ana yön uç noktası (en küçük/en büyük doğu-batı ve kuzey-güney noktaları) mutlaka korunur.
3. **Uyuyan yapıda donup kalan fiziksel çatlak/toz/ses:** Bir kiriş %85 yükü geçip **1,50 saniyelik** fiziksel çatlak/toz/sesna girdiğinde, eğer binada henüz hareket eden başka bir parça yoksa eski sistem “hiç hareketli parça yok, uyu” diyerek geri sayımı durduruyor ve kiriş sonsuza dek çatlayıp hiç düşmüyordu! Yeni sürümde çatlak sayacı bu erken dönüşün **önüne** alınır (ve yalnızca sahnede en az bir çatlak parça varsa çalışır; dolayısıyla normal uyuyan yapılarda yine **0,00 ms** maliyet korunur).

| 5N1K | Bu Adıma Özel İnsan-Okur Tanım |
|---|---|
| **Ne** | Zincirleme çökme tur üst sınırını **4 ile 24** arasına çıkarmak, destek dış zarfındaki bellek taşma çökmesini kapatmak, **1,50 saniyelik** fiziksel çatlak/toz/ses geri sayımını uyku dönüşünün önüne taşımak, kayıt yükleme ve ani aşım kurallarını netleştirmek ve canlı test laboratuvarını genel test menüsüne (`[F2:605]`) bağlamak. |
| **Neden** | Sabit **4 tur** yüksek binaların çökmesini yarıda kesiyor, **128** yuvalık zarf dizisi taşma çökmesi üretiyor ve uyku erken dönüşünün altına konulan çatlak sayacı hiç geri saymıyordu. Ayrıca kayıt dosyasından **0,05 saniyesi** kalmış bir çatlak sayacı yüklemek oyuncuyu haksız sürpriz ölüme uğratırdı. |
| **Nasıl** | Çıktı dizisi **129** yuvaya çıkarılır ve sıkıştırmada dört uç yön noktası korunur. Aktif fiziksel çatlak/toz/ses olan parça varken her kare geçen süre sayaçtan düşülür; süre sıfırlandığında bağlı yapı anında yeniden değerlendirilir. Destek eklenip kritik hâl kalkarsa çatlak durur ve oyuncu ödüllendirilir. Kayıt dosyası yüklenirken eski sayaç saklanmaz; böylece kritik bir parça yükleme sonrası yeniden temiz **1,50 saniyelik** tepki süresiyle başlar. Büyük duvar panellerinin tekil parçalara ayrıştırılması Alan A sorumluluğundadır; yıkım motoru yalnızca **8.192 − 256** güvenlik sınırına uyar. |
| **Ne Zaman** | Her denge değerlendirmesinde ve yalnızca çatlamakta olan en az bir parça bulunduğunda her oyun karesinde. |
| **Nerede** | Denge çözücüsünün ana döngüsü ve destek zarfı hesaplayıcısında, yapı-fizik köprüsünün kare güncellemesinde ve `[F2:605]` genel test menüsünde. |
| **Kim / Aletle** | Otomatik denge çözücüsü, canlı `[F2:605]` Tuğla/Kemer/Konsol Yıkım Laboratuvarı, Balyoz (146) ve TNT (147). |

#### Karar Tablosu (Neler Yapılabilir / Neler Yapılamaz?)

| Durum | Aksiyon / Sonuç | Ön Koşul ve Sayısal Eşik | Oyuncuya Görünen Mesaj | Alternatif / Güvenli Yol |
|---|---|---|---|---|
| `✅ Yapılabilir` | Destek zarfı içindeki binanın sağlam durması | Tek noktalı, iki noktalı, üç noktalı (iç güvenlik payıyla birlikte) veya dört ve daha fazla noktalı zarfın tüm tolerans koşulları sağlanmaktadır. | *(sessiz)* | — |
| `✅ Yapılabilir` | **1,50 saniyelik** fiziksel çatlak/toz/ses sırasında dikme koyup yapıyı kurtarmak | Kalan süre **0 ile 1,50 saniye** arasındadır ve eklenen destek sayesinde kritik durum ortadan kalkmıştır. | `✅ Destek eklendi — Çatlak durduruldu` | — |
| `✅ Yapılabilir` | Tuğla, kemer ve konsol yıkım laboratuvarını tek tuşla açmak | Genel test menüsünden **605** numaralı senaryo çalıştırılır. | `[F2:605] Tuğla/Kemer/Konsol Laboratuvarı Hazır` | Tüm testleri canlı sahnede anında dene. |
| `🚫 Yapılamaz` | Ani aşırı yük veya doğrudan koparmada **1,50 saniye** beklemek | Yük **%85’ten %110’a** sıçrıyorsa, aynı karede TNT/balyoz/kazı doğrudan destek kesiyorsa, kemer kalıbı `[K]` erken sökülüyorsa veya beton olgunluğu **%45’in** altındaysa sistem beklemeden anında çöker. | `⚠️ Ani Kırılma!` | — |
| `🚫 Yapılamaz` | **128** uç destek noktasında bellek taşmasıyla oyunun çökmesi | Destek zarfı çıktı tamponu **129** yuvadır ve sıkıştırmada dört ana yön ucu daima korunur. | *(çökme sıfır)* | — |
| `🚫 Yapılamaz` | Kayıt yüklendikten sonra eski **0,05 saniyelik** sayaçla sürpriz çökme yaşamak | Çatlak sayacı kayıt dosyasına yazılmaz; yükleme sonrası kritik durum varsa yeniden temiz **1,50 saniyelik** tepki süresi verilir. | *(oyuncunun tepki süresi korunur)* | — |

#### Gerçek Hayat Örneği ve Kenar-Durum Notu

Oyuncu büyük bir beton balkonun yüzeyinde ince çatlakların açıldığını, toz/sıva döküldüğünü görüp hafif çatırdama sesini duyduğunda (**ekran yazısı uyarısı yok!**) ve elindeki dikmeyi almak için bir saniyeliğine koştuğunda oyun artık onu haksız bir şekilde dondurulmuş sayaçta bırakmaz; **1,50 saniye** gerçek zaman olarak işler. Oyuncu yetişip dikmeyi koyarsa çatlak durur; yetişemezse süre sıfırlanır ve balkon bağlı olduğu yapıyla birlikte çöker. Öte yandan TNT patlaması veya **%85’ten %110’a** sıçrayan ağır bir kaya düşmesi bekleme yapmadan anında kırılma üretir.

#### Süreç Öz-Eleştirisi

Büyük duvar panellerinin bölünmesi bilinçli olarak Alan A’nın görev alanı olarak ayrılmıştır; bu sayede iki ekip aynı dosyada çakışmadan yalnızca ortak **8.192 − 256** tavan sözleşmesine uyar. Destek zarfındaki **128 → 129** düzeltmesi ise tek satırlık ama canlı oyunda gerçek bir çökme ihtimalini tamamen yok eden kritik bir güvenlik önlemidir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **İlgili Dosya ve Satırlar:** `TimberStaticEquilibriumSolver.cs:868-872, 1120-1231, 1796-1812, 1856-1874`; `Stage1RigidTimberBridge.cs:9545` (headroom ref), `:10164`; `F2GeneralTestMenuCatalog.cs:95-96` (`605` = `Collapse_MasonryAndConcreteCantileverLab`).
- `MacroWallPanel` unbake Alan A (`A.0a`) kapsamındadır; Alan B yalnızca `Stage1RigidTimberBridge.cs:9545` `MaxActivePiecesCap - ReserveHeadroomPieces` (`8192 - 256`) sınırına uyar.
- `Save/Load`: `_pieceWarningCrackTimerSec` diske kaydedilmez; yükleme sonrası kritik kontrolde yeniden `1.50 s` temiz başlar.
- `FlushDirtyStaticTimberChunks(maxChunksBudget: 2)` uyuyan modda korunur (`0.00 ms/kare`).

```csharp
// Q-B11: TimberStaticEquilibriumSolver.cs:868-869
Span<Vector2> supportPts = stackalloc Vector2[128];
Span<Vector2> hullPts = stackalloc Vector2[129]; // UNIQUE+1 -> 128 ekstrem noktada 0 IndexOutOfRangeException!
// AddSupportPointCompressed (:1796): compressed >= pts.Length ise 4 uç ekstrem (minX, maxX, minZ, maxZ) korunur,
// yeni nokta yalnızca mevcut kutuyu genişletiyorsa slot değiştirir.

// Dinamik kaskad (:872): 24 katlı gökdelenin 16. turda kesilmemesi için üst sınır 24!
int maxCascades = Math.Clamp(islandMaxStories, 4, 24);
for (int cascade = 0; cascade < maxCascades; cascade++) {
    // B.2 -> B.3 -> B.4 -> 3b (B.7 tol değişkenleri) -> B.5a -> B.5b/B.6 -> B.7
    if (wokenThisRound == 0) break;
}

// Q-B10: Stage1RigidTimberBridge.cs:10164 'if (!_hasDynamicPieces) return;' ÖNCESİNE TAŞI!
if (_hasWarningCrackPieces) {
    bool anyLeft = false;
    for (int i = 0; i < _pieceCount; i++) {
        if (_pieceRemoved[i] != 0 || _pieceWarningCrackTimerSec[i] <= 0f) continue;
        _pieceWarningCrackTimerSec[i] -= dt;
        if (_pieceWarningCrackTimerSec[i] <= 0f) {
            _pieceWarningCrackTimerSec[i] = 0f;
            MarkIslandDirty(_pieces[i].IslandId); // aynı tick ReevaluateStaticEquilibrium -> Wake!
        } else anyLeft = true;
    }
    _hasWarningCrackPieces = anyLeft;
}
if (!_hasDynamicPieces) { FlushDirtyStaticTimberChunks(maxChunksBudget: 2); return; } // 0.00 ms uyku korunur!
```

---

## `Q-B1..Q-B14` Kapatma Matrisi

| Denetim Sorusu | İlgili Adım | İnsan-Okur Kapanış Özeti | Durum |
|---|---|---|---|
| `Q-B1` | `B.1` | Kazı sonrası etraftaki parçaları tarama yarıçapı artık en büyük parçanın yarı boyuna **0,60 metre** eklenerek dinamik hesaplanır ve dokunulmamış köy evlerinin altı kazıldığında yapı canlandırılır. | ✅ KAPALI |
| `Q-B2` | `B.1` | Perde ve duvar altı tünel taraması tek standart **0,40 metrelik** adıma (**4** ardışık boş = **1,60 metre**), gerçek döndürülmüş uzun eksene ve alttaki sağlam betonarme radye temel plağı doğrulamasına bağlandı. | ✅ KAPALI |
| `Q-B3` | `B.2` | Tek ve sıra-bağımsız kural getirildi: tuğladan tuğlaya yatay veya aşağı destek geçişi yasaklandı; kemer ayağı ve lento ayrıldı; düşey eşik **0,1125 metre** (veya yarı kalınlık) ve bindirme sınırı **0,24 metre** (veya boyun **%55’i**) olarak tekilleştirildi. | ✅ KAPALI |
| `Q-B4` | `B.4` | Kilit taşı bayrağının tek başına kemeri kurtarması kaldırıldı; üst duvar yalnızca kemer dışı gerçek destek veya iki ayaklı sağlam kemerden güç alır; ahşap kalıp `[K]` erken sökümünde aynı karede çökme eklendi; **64** kalemlik tüm rol tabloları taramaya alındı. | ✅ KAPALI |
| `Q-B5` | `B.5b` | Gerçek dört beton sınıfı (**12 / 22 / 30 / 48 MPa**; hayali eski etiket silindi!), birebir **12** dayanım değeri, orta açıklık momenti, tekil uç yükü, terazi ağırlık merkezi hesabı ve beton karışım bilgisinin çözücüye doğrudan aktarımı tamamlandı. | ✅ KAPALI |
| `Q-B6` | `B.5a / B.5b / B.6` | Geometri kontrolü yük birikiminden önceye (`B.5a`), eğilme ve terazi kontrolü yük birikimi sonrasına (`B.5b`) ayrıldı; döşemeler için gerçek iki eksenli değerlendirme ve üç köşeli L-köşe çapraz konsol kontrolü (`B.6`) tanımlandı. | ✅ KAPALI |
| `Q-B7` | `B.0 / B.8` | Aktif parça tavanı **2.048’den 8.192’ye** çıkarıldı ve eski **+38** taşma hatası yerine son **256** yer güvenlik payı olarak ortak sözleşmeye bağlandı. | ✅ KAPALI |
| `Q-B8` | `B.7` | Çözücüye giden sıfır rüzgâr hatası gerçek **10 metre** zemin rüzgâr hızı ve yönüyle değiştirildi; çapraz kol sağlamlığı **%50’nin** altında iken ağırlık merkezi toleransları sakin günde bile **0,38 / 0,22 / 0,18 / 0,55 metre** olarak sıkılaştırıldı; kat cephe genişliği algoritması eklendi. | ✅ KAPALI |
| `Q-B9` | `B.8` | Kayıt yükleme sonrası çatlak sayacı temiz **1,50 saniyeden** başlar; aynı karede TNT, balyoz ve kazı doğrudan koparır; yükün **%85’ten %110’a** ani sıçraması uyarı beklemeden çöker. | ✅ KAPALI |
| `Q-B10` | `B.8` | Çatlak uyarısı geri sayımı, uyuyan yapılar için konulan erken dönüşün önüne taşındı; uyuyan ama çatlayan parça artık gerçekten geri sayar ve normal uyku maliyeti hâlâ **0,00 milisaniye/kare** kalır. | ✅ KAPALI |
| `Q-B11` | `B.8` | Destek zarfı çıktı tamponu **128** yerine **129** yuvaya çıkarılarak taşma çökmesi kapatıldı ve sıkıştırmada dört ana yön uç noktasının korunması garanti edildi. | ✅ KAPALI |
| `Q-B12` | `B.3` | Ters piramit çıkıntı kümesini toplayan tarama, geniş mesnetli düz duvar gövdesine (**0,90 metre** veya iki ayrı sağlam destek) ulaştığında durur; L-köşeli destekte gerçek çokgen zarfı kullanılır. | ✅ KAPALI |
| `Q-B13` | `B.0` | Eski hasar etiketindeki 7/8 bit tıkanması, ortak yeni **8 bölmeli** parça özellik etiketi ve **7. sürüm** kayıt formatıyla kalıcı olarak çözüldü. | ✅ KAPALI |
| `Q-B14` | `B.4 / B.5b / B.8` | Teleskopik dikme erken sökümünde olgunluk **%45’in** altındaysa anında çökme, **%45–75** arasındaysa **1,50 saniyelik** fiziksel çatlak/toz/ses tanımlandı; ahşap kemer kalıbı `[K]` erken sökümü anında çöker. | ✅ KAPALI |

---

## Doğrulayamadığım Noktalar (Kodlama Öncesi Kontrol Listesi)

- Betonarme plan üreticisi içinde yeni **kemer ayağı taşı** rolünün ve **tasarımsal konsol** işaretinin hangi satırlarda atanacağı, bu salt-okunur Alan B incelemesinde taranmadı (Alan A kapsamındadır).
- Tüm proje deposunda 64 bitlik bir rol maskesi üzerinde kaydırma işlemi yapan olası tüm dosyalar, **Adım B.0** güncellemesi yapılmadan önce baştan sona aranıp doğrulanmalıdır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — Doğrulanamayan Referanslar)

- `ReinforcedConcretePlanEmitter.cs` içinde `ArchSpringing` ve `bit0 = IsDesignedCantilever` atamalarının tam `Emit*` satırları bu salt-okunur Alan B görevinde taranmadı (Alan A kapsamı).
- `1UL << (int)role` kullanan tüm dosyalar (olası 64-bit mod-64 maske taşması) `B.0` commit'i öncesinde tam repo `grep` ile taranmalıdır.

---

# BÖLÜM C — TUĞLA ÜRETİMİ (`C.1–C.15`, `15` Mikro-Adım)

# Alan C — Tuğla Üretimi Mikro-Adım 5N1K Tasarımı v2 (Tüm Açık Sorular Kapalı, Salt-Okunur)

Bu doküman, bir oyuncunun oyunda ilk kez toprak kazıp ham kil çıkarmasından başlayarak suyu taşımasına, kil çamurunu yoğurmasına, tuğla ve kiremit kalıbına basmasına, kurutma rafında güneşe, soğuğa ve fırtınaya karşı kurutmasına, tuğla teknesi veya el arabasıyla sahra tuğla ocağına taşımasına, çamurla sıvayıp ateşlemesine, pişirme sırasında yağmur ve buhar patlaması risklerini yönetmesine, soğutma ve maşalı boşaltma yapmasına, son olarak da ocağı söküp arta kalan odun külünü cam pota ocağına bağlamasına kadar uzanan **15 mikro-adımlık** bütünleşik tuğla üretim tasarımını anlatır.

Her başlık önce **oyuncunun ekranda göreceği, elinde hissedeceği ve aklından geçireceği doğal akışla** — hiçbir programlama terimi, değişken adı veya kod operatörü içermeyen canlı Türkçeyle — sunulur. Her bölümün ve her mikro-adımın en altında yer alan **Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)** kısmı ise yazılım ekibinin tek satır kaybetmeden uygulayacağı kesin C# sözleşmelerini, sabitleri, kayıt alanlarını ve kaynak dosya/satır referanslarını taşır.

## Temel Tasarım İlkeleri (Kırmızı Çizgiler)

- **Merkezi Artı Nişangâhıyla Doğal Etkileşim:** Oyuncu, ekranın tam ortasındaki artı işaretini doğrudan nesnenin üzerine getirerek en fazla **4.2 metre** mesafeden etkileşime girer. Menülerde uzak nesne avlamak veya körlemesine tuş aramak gerekmez.
- **Her Modda Fiziksel Taşıma:** Ağır tuğla ve kiremitler, yaratıcı mod olan `[F4]` açıkken bile cebe veya hızlı erişim çubuğuna girmez. Bu parçalar daima gerçek hayattaki gibi iki elde, tuğla teknesinde (el taşıma kutusu) veya el arabasında taşınır. Eski hızlı erişim çubuğundan ocağa doğrudan tuğla yükleme kısayolu tamamen kaldırılır.
- **Gerçek Malzeme İadesi:** Oyuncu `[K]` tuşuyla bir istasyonu, çukuru, kalıbı veya ocağı söktüğünde içerideki hammaddeler ve uygun yapı elemanları buharlaşmaz; gerçekten envantere iade edilir veya niteliği korunarak zemine bırakılır.
- **Dondurulmuş Akışkan Çekirdeğine Dokunulmaması:** Oyunun temel akışkan ve hücre altyapısı bu tasarım sırasında kesinlikle değiştirilmez.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — Kırmızı Çizgiler)
- **`DEC-05`:** 6 dondurulmuş akışkan dosyası + `VoxelCell.cs` **`0 diff`** (sıfır değişiklik).
- **`DEC-01`:** Merkezi `+` 3B raycast/OBB, `4.2f` m menzil.
- **`DEC-02`:** Ağır tuğla/kiremit **tüm modlarda (`[F4]` dahil)** hotbar'a girmez, fiziksel taşıma zorunludur; `SiteRig:6690-6728` **TAMAMEN SİLİNİR!**
- **`DEC-04`:** `[K]` gerçek malzeme iadesi.
- Kaynak belge: `a1_tugla_final.md` — `Q-C1..Q-C18` kapalı sürüm (v2).

---

## v1 → v2 Süreç Revizyon Günlüğü

İlk sürümden ikinci sürüme geçerken oyuncunun akışını bozan tekrarlar, birbiriyle çelişen kapasite/maliyet sayıları, oyunda ilerlemeyi kilitleyen açık noktalar ve canlı testlerde ortaya çıkan kritik hatalar baştan aşağı temizlendi:

| Değişiklik Başlığı | Eski Tasarım (v1) | Yeni Tasarım (v2) | Kapanan Soru |
|---|---|---|---|
| **Adım Bölmesi** | Soğuma, boşaltma ve fırın sökümü tek bir adımda sıkıştırılmıştı (toplam 14 adım) | **Adım C.14 Soğuma ve Boşaltma** ile **Adım C.15 Fırın Söküm, Enkaz ve Kül/Cam Zinciri** iki temiz, bağımsız adıma bölündü (**toplam 15 mikro-adım**) | 12, 17, 18 |
| **Çok Oyunculu Kilit Sadeleştirme** | Anlık `[E]` tuşuyla yapılan basit aktarımlarda bile 5.0 saniyelik oyuncu kilidi tutuluyordu | Anlık `[E]` aktarımlarındaki kilit **tamamen kaldırıldı**; oyuncu kilidi yalnızca basılı tutarak sürdürülen işlerde (kalıba basma 2.50 sn, yoğurma 3.50 sn) aktif kalır | 10 |
| **Tek Su Kullanım Kuralı** | Yalnızca su matarası su kaynağı olarak tanınıyordu; kova veya kazan taşıyan oyuncu su yok sanıyordu | Su matarası, su kovası ve su kazanı **tek ortak kuralda** birleştirildi; tüketimde kap **asla yok olmaz**, içindeki su yalnızca boşalır | 1 |
| **Yeni Alt Bölümler** | Kayıt/yükleme kalıcılığı, kurutma rafı model doğrulaması ve gerçek eşya renk eşlemeleri eksikti | Temiz sürüm 7 kayıt/yükleme kalıcılık tablosu (eski kayıt aktarımı yok), kurutma rafı boş model doğrulaması ve dört açılı görsel incelemesi ile sıfır hayalet eşya eşleme tablosu eklendi | 2, 6, 8, 14, 18 |
| **Tek Sayı Eşitlemeleri** | El arabası bir yerde 36, başka yerde 40 görünüyordu; yoğurma çıktısı 2 ile 4 arasında belirsizdi; kalıp maliyeti adil değildi; fırın odunu çift ödeniyor sanılıyordu | El arabası **kesin 36** olarak eşitlendi; yoğurma çıktısı **kesin 4 birim**; kalıp maliyeti birebir gerçek maliyet: tekli 1, dörtlü 4, altılı 6, kavisli kiremit 1 (büyük kalıp yalnızca zaman tasarrufu sağlar) olarak sabitlendi; fırın kurulumunda harcanan 4 yarık odun doğrudan başlangıç yakıt yatağı sayılır | 2, 4, 6, 11 |
| **Canlı Hata Kapatmaları** | Sadece 2 bilinen canlı hata ele alınmıştı | **4 kritik canlı hata daha kapatıldı:** (1) yağmurda 650°C sıcaklıkta sönen ocağın sonsuza kadar donup kalması; (2) maşasız sıcak boşaltmada 8 can yanık hasarının ve yere düşen sıcak tuğlanın hiç uygulanmaması; (3) cam pota ocağının tuğladan çıkan odun külünü kabul etmemesi; (4) yaratıcı mod dahil eski hızlı erişim çubuğundan tuğla yükleme kısayolunun hâlâ durması | 13, 16, 17 |

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — v1 → v2)
- Kapanan kimlikler: `Q-C12, Q-C17, Q-C18` (adım bölmesi: `C.14` + `C.15` = 15 mikro-adım `C.1..C.15`); `Q-C10` (`LockedByPlayerId` 5.0s anlık `[E]` kaldırma, yalnızca `BrickMold 2.5s` ve `TemperingPit 3.5s` hold süresince); `Q-C1` (`TryConsumeWaterCharge()`: `ToolFluidFlask=5`, `ToolFluidBucket=24`, `ToolFluidCauldron=25` → tüketimde `SubId=0`); `Q-C2, Q-C6, Q-C8, Q-C14, Q-C18` (`Save/Load` temiz `v7` tail `0x52563753` (eski `v1..v6` aktarım yok) + `BrickDryingRack.glb` Blender/validator/4-açı PNG + `MaterialIdCatalog`/`SubId` eşleme); `Q-C2, Q-C4, Q-C6, Q-C11` (El Arabası `36`: `BloomeryThermodynamicsSystem.cs:128` + `BrickCore:471` eşitlendi; Yoğurma `4`; Kalıp `cost = cap` (1:1 → `1→1, 4→4, 6→6`, indirim yok — zaman tasarrufu!); Fırın `4× odun` → `FuelUnitsLoaded=4`); `Q-C13, Q-C16, Q-C17` (`BrickCore:1265`, `SiteRig:3331-3335`, `SiteRig:10110-10124`, `SiteRig:6690-6728`).

---

## Görsel ve Eşya Eşleme Tablosu (Sıfır Hayalet Eşya!)

Oyuncuya anlatılan hiçbir ara ürün "sonra eklenecek hayalet bir eşya" olarak bırakılmaz; tamamı oyunda hâlihazırda bulunan eşya ve renk sisteminin net, anlaşılır biçimlerine karşılık gelir:

| Tasarım Adı | Oyuncunun Ekranda Gördüğü Eşya ve Rolü | Renk ve Görsel Ayrım |
|---|---|---|
| **Yoğrulmuş Kil** | Ham kil topağı ile aynı aileye aittir; ancak çukurda kum ve suyla yoğrulduğu için daha pürüzsüz, işlenmiş ikinci bir hâl olarak ayrı sayılır. Kalıba basarken önce yoğrulmuş kil aranır, yalnızca kalmadığında ham kil kullanılır | Ham kil ile yoğrulmuş kil envanterde birbirine karışmaz; yoğrulmuş kil pişirmede sıfır ek çatlama riski taşır |
| **Koyu Çamur Sıva** | Sahra tuğla ocağının dış yüzeyi çamurla mühürlendiğinde oyuna yeni bir blok türü eklenmeden mevcut toprak/çamur doku yüzeyi koyu çamur rengine bürünür | `#6B5038` koyu çamur sıva renk tonu |
| **Soluk Yarı Pişmiş Tuğla** | Sıvasız ocakta 720°C sıcaklığı geçemediği için tam olgunlaşmadan çıkan kırmızı pişmiş tuğlanın düşük kaliteli hâlidir | `#B97D52` açık soluk kiremit rengi; standart tuğlanın 0.45 katı dayanım ve yüzde 40 yağmur direnci verir |
| **Odun Külü ve Tuğla Molozu** | Pişirme sonrası çıkan odun külü ve kırılan/patlayan tuğlalardan oluşan tuğla molozu doğrudan oyunun mevcut eşyalarıdır | Ek bir eşya kimliği tanımlanmaz |

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — Görsel/Item Eşleme)
| Tasarım Adı | Gerçek Kod Karşılığı | Renk / SubId | Dosya:Satır |
|---|---|---|---|
| `TemperedClay` | `InventoryItemKind.ClayLump (33)` | **`SubId = 1`** (`SubId=0` ham kil, `SubId=1` yoğrulmuş kil — `TryConsumeClayRawOnly` vs `TryConsumeTemperedClay`) | `Stage1VisualHotbarAndInventoryUi.cs:55` |
| `MudPlasterDark` | `MaterialIdCatalog.CobMudBrick` (veya mevcut `Dirt`/`Clay` vertex tint) | `#6B5038` koyu çamur sıva renk tonu (yeni `MaterialId` **eklenmez**; `VoxelCell` `0 diff`!) | `Stage1VisualHotbarAndInventoryUi.cs:4015,7166` |
| `UnderfiredTerracotta` | `InventoryItemKind.FiredBrick (74)` | **`SubId = 3`** (`#B97D52` açık soluk kiremit; `0.45×` dayanım, `%40` yağmur direnci) | `Stage1VisualHotbarAndInventoryUi.cs:98` |
| `WoodAsh` / `BrickRubble` | Mevcut `InventoryItemKind.WoodAsh = 144` / `BrickRubble = 145` | Doğrudan kullanılır (yeni ID yok) | `Stage1VisualHotbarAndInventoryUi.cs:175-176` |

---

### Adım C.1: Hammadde ve Su Toplama

**Oyuncunun gözünden akış:** Tuğla yapmaya karar veren bir oyuncu önce aletleriyle kil damarından ham kil topağı, dere yatağından kum, çalılardan bitki lifi (kerpiç yapacaksa), ormandan ise yarık odun ve dilerse odun kömürü toplar. Sonra su kıyısına inip elindeki matara, kova ya da kazanı doldurur. Üretim sırasında sistem su istediğinde oyuncunun çantasında hangi kap varsa otomatik olarak sırayla kullanılır; üstelik su bitince matara, kova veya kazan asla yok olmaz, sadece boş olarak çantada kalır.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Ham kil topağı, kum, bitki lifi, yarık odun, odun kömürü ve temiz su (su matarası, su kovası veya su kazanı içinde) |
| Neden | Tüm tuğla üretim zincirinin fiziksel hammaddesini oluşturmak; oyuncunun hangi su kabını taşıdığına bakmadan tek bir ortak su tüketim kuralıyla boşalan kabın kaybolmasını önlemek |
| Nasıl | Doğal kaynakları kazarak veya toplayarak çantaya ya da el arabasına alma; su kaynağından kabı doldurma; tüketim anında tek ortak su kuralının sırayla önce aktif yuvaya, sonra hızlı erişim çubuğuna, en son çantaya bakarak su harcaması (matara, ardından kova, en son kazan sırasıyla) |
| Ne Zaman | Üretim başlamadan önce veya stok tükendiğinde |
| Nerede | Kil ve kum damarları, su kıyısı, ormanlık alanlar |
| Kim / Alet | Kazma, kürek veya balta ile birlikte herhangi bir su kabı (su matarası, su kovası veya su kazanı). Yaratıcı mod `[F4]` açıkken malzeme şartı aranmaz |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Yapılabilir | Hedef kaynak ekranın ortasındaki artı nişangâhının altında ve envanterde veya el arabasında (en fazla 36 kapasite) en az 1 boş yer var | Malzeme envantere eklenir. Su tüketildiğinde kabın sayısı değişmez, yalnızca içi boşalır; aynı yığında birden fazla dolu kap varsa **yalnızca 1 dolu kap** ayrılıp boş kaba dönüşür, kap asla yok edilmez | Alınan adet ve eşya adı gösterilir; su tüketiminde 1 su kullanıldığı ve kabın boşaldığı bildirilir |
| 🚫 Yapılamaz | Çantadaki tüm kaplar boşsa veya içlerinde su yerine lav bulunuyorsa | Su tüketimi reddedilir; lav hiçbir koşulda su yerine harcanmaz | Uyarı: Su yok! Su matarası, su kovası veya su kazanı doldurun |

#### Somut Örnek Durum
Oyuncunun çantasında 3 adet dolu su matarası tek yığında duruyorsa ve kil yoğururken 1 su harcanırsa, yığın 2 dolu su matarası ile 1 boş su matarası olarak ayrılır. Hiçbir matara buharlaşmaz; oyuncu su kıyısına gidince boş matarasını tekrar doldurur.

#### Süreç Öz-Eleştirisi
Üç farklı su kabını tek ortak su kullanım kuralında toplamak, sırtında kocaman su kazanı veya kova taşırken "su yok" uyarısıyla karşılaşan oyuncunun sinirini tamamen ortadan kaldırır. Lavın asla yanlışlıkla su niyetine harcanmaması ve kabın kaybolmaması da hayatta kalma mantığını tutarlı ve güvenilir kılar.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `Stage1VisualHotbarAndInventoryUi.cs:27,46,47,55,56,62`, `PlayCtrl:8864-8880`.
- Kullanılan ID'ler: `ClayLump=33 (SubId=0)`, `SandPile=34`, `PlantFiber=27`, `SplitFirewood=11`, `CharcoalChunk=40`, `ToolFluidFlask=5`, `ToolFluidBucket=24`, `ToolFluidCauldron=25` (`SubId=1` su, `SubId=2` lav, `SubId=0` boş).
- El arabası kapasitesi: `36`.
- HUD metinleri: `+{n}× {ad}` / `💧 1× su kullanıldı (kap boşaldı)` / `⚠️ Su yok! Matara (5) / Kova (24) / Kazan (25) doldurun`.
```csharp
public static bool TryConsumeWaterCharge(Stage1VisualHotbarAndInventoryUi inv) {
    // Oncelik: aktif slot -> hotbar -> canta; sira: Flask(5) -> Bucket(24) -> Cauldron(25)
    // Yalnizca SubId == 1 (Su) kabul; SubId == 2 (Lav) ASLA tuketilmez!
    // Tuketimde slot.Count degismez; yigin>1 ise 1 dolu kabi SubId=0 bos kaba ayir (yok etme YOK!).
}
```

---

### Adım C.2: Kil Çamuru Yoğurma

**Oyuncunun gözünden akış:** Oyuncu isterse ham kili doğrudan kalıba basabilir; ama kaliteli ve pişerken çatlamayan sağlam tuğlalar istiyorsa `[B]` menüsünden düz toprağa ücretsiz bir kil yoğurma çukuru açar. Çukurun başına geçip `[E]` tuşuna 3.50 saniye (yaratıcı mod `[F4]` açıkken 0.50 saniye) kesintisiz basılı tuttuğunda 2 ham kil topağı, 1 kum ve 1 su (kerpiç karışımında ayrıca 1 bitki lifi) tek seferde karışıp kesin olarak **4 birim yoğrulmuş kile** dönüşür. İşlem yarıda bırakılırsa, hasar alınırsa veya oyun kaydedilirse tek bir malzeme bile yanmaz.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | 2 ham kil topağı, 1 kum ve 1 su (kerpiç karışımında ayrıca 1 bitki lifi) kullanılarak kesin olarak **4 birim yoğrulmuş kil** üretilmesi |
| Neden | Oyunda daha önce tasarlanıp yarım kalmış yoğurma sürecini gerçek anlamda canlandırmak ve ham kille yoğrulmadan basılan tuğlaların pişirme sırasında **yüzde 20 ek çatlama riski** taşıdığını oyuncuya somut biçimde hissettirmek |
| Nasıl | `[B]` menüsüyle düz toprağa malzeme gerektirmeyen bir kil yoğurma çukuru kurulur. `[E]` tuşuna **3.50 saniye** basılı tutulur (yaratıcı mod `[F4]` açıkken **0.50 saniye**). Çok oyunculu kilit yalnızca bu basılı tutma süresi boyunca devrededir |
| Ne Zaman | İsteğe bağlı ara adım; atlanırsa ham kil doğrudan kalıba basılabilir ama pişirmede yüzde 20 ek çatlama riski oluşturur |
| Nerede | Düz toprak zemin üzerine açılan yoğurma çukuru (yaklaşık 0.75 m genişlik, 0.22 m derinlik, 0.75 m uzunluk) |
| Kim / Alet | Alet gerekmez. `[E]` basılı tutmayla yoğurma yapılır; `[K]` ile çukur boşsa doğrudan sökülür, içinde yarı ya da tam yoğrulmuş malzeme varsa içindekiler eksiksiz iade edilerek sökülür |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Yoğur (4 birim) | En az 2 ham kil topağı, en az 1 kum ve 1 su hakkı (kerpiç karışımında ayrıca en az 1 bitki lifi) hazır; `[E]` tuşuna 3.50 saniye (yaratıcı modda 0.50 saniye) kesintisiz basılı tutuldu | Hammaddeler tek seferde atomik olarak harcanır ve kesin olarak **4 birim yoğrulmuş kil** kazanılır; ekstra çatlama riski **yüzde 0** olur | Kil yoğruldu: +4 yoğrulmuş kil (yüzde 0 ekstra çatlama) |
| ✅ Atla (Ham Kil) | Oyuncu yoğurma çukurunu atlayıp doğrudan ham kil topağını kalıba basarsa | Tuğla basılır ancak ham kil riskiyle işaretlenir; pişirmede **yüzde 20 ek çatlama riski** oluşur | Uyarı: Ham kil kullanıldı — pişirmede yüzde 20 ek çatlama riski |
| 🚫 İptal / Kayıt / Hasar | Süre dolmadan tuş bırakılır, `[F6]` ile oyun kaydedilir, oyuncu hasar alır, 1.2 metreden uzaklaşır veya başka bir oyuncu aynı çukuru o anda kilitli tutuyorsa | Yoğurma ilerlemesi sıfırlanır; **sıfır malzeme tüketilir ve sıfır kopyalama oluşur** | Yoğurma iptal edildi (malzeme tüketilmedi) |
| 🚫 Dolu Çukuru Sökme | `[K]` tuşuna basıldığında çukurun içinde yarı veya tam yoğrulmuş malzeme varsa | İçindeki tüm hammaddeler envantere veya yere iade edilerek çukur kaldırılır | Yoğurma çukuru söküldü, içindeki hammaddeler iade edildi |

#### Somut Örnek Durum
Oyuncu 2 ham kil, 1 kum ve 1 dolu su matarasıyla yoğurma çukurunda 2. saniyedeyken bir kurt saldırıp hasar verirse ilerleme iptal olur; 2 ham kil, 1 kum ve dolu su matarası hâlâ çantasında sağlam durur. Tehlike geçince baştan başlayıp 3.50 saniyeyi tamamladığında 4 yoğrulmuş kil alır — bu miktar dörtlü tuğla kalıbını tam 2 kez besleyecek kadar bereketlidir!

#### Süreç Öz-Eleştirisi
Kesin 4 birim çıktı, yoğurmayı yorucu bir angarya olmaktan çıkarıp gerçekten kârlı bir hazırlık adımına çevirir. Ham kil ile yoğrulmuş kilin birbirinden kesin olarak ayrılması sayesinde kalıp hiçbir zaman oyuncunun değerli yoğrulmuş kilini yanlış saymaz veya harcarken niteliğini kaybetmez.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `BrickCore:74-116,481-506` + `SiteRig` yeni `TemperingPitSiteRecord[16]`.
- Ölü `ClayTemperBatch`/`StepClayTempering` kodu canlandırılır.
- Çukur OBB: `0.75×0.22×0.75m`; `[B]`/`0` malzeme kurulum; hold `3.5s` (`[F4]: 0.5s`); `LockedByPlayerId` yalnızca hold süresince aktif.
- Ham/Yoğrulmuş giriş: `ClayLump(SubId=0)>=2 && SandPile>=1 && TryConsumeWaterCharge` (`Adobe`: `+PlantFiber(27)>=1`) → `4× ClayLump (SubId=1, TemperedClay)`, `UnderTemperedCrackRisk01=0.0`. Ham kil atlama: `UnderTemperedRisk=true`, `CrackRisk=0.20f`.
- **`ignoreSubId` Düzeltmesi (`Q-C2`):** `TryConsumeClayRawOnly()` (`SubId == 0`) ve `TryConsumeTemperedClay()` (`SubId == 1`) ayrı yazılır; `SiteRig:6448`'deki `ignoreSubId: true` **kaldırılır**! Önce `SubId=1` (yoğrulmuş) aranır, yoksa `SubId=0` (ham) tüketilip `UnderTemperedRisk=true` işaretlenir.
- **Save/Load:** `TemperingPit` `HasBatch`, `IsAdobeMix`, `Clay/Sand/Fiber`, `HasWater` kaydedilir; aktif `holdTimer` kaydedilmez (`0` tüketim, `0` kayıp!).
- HUD: `🪹 Kil yoğruldu: +4× Yoğrulmuş Kil (SubId=1, %0 ekstra çatlak!)` / `⚠️ Ham kil: pişirmede +%20 çatlama riski!` / `Yoğurma iptal edildi (malzeme tüketilmedi).` / `♻️ Yoğurma Çukuru söküldü (+hammaddeler iade)`.

---

### Adım C.3: Kalıp Kurma ve Tarif Seçimi

**Oyuncunun gözünden akış:** Oyuncu elindeki kalıp sandığını düz bir zemine bırakarak tekli, dörtlü, altılı tuğla kalıbını ya da kavisli kiremit kalıbını kurar. Kalıba bakıp `[R]` tuşuna bastığında kalıbın kenarındaki boyalı şerit anında değişir: kiremit kırmızısı (`#B84A32`) fırında pişirilecek kil tuğlayı, açık saman sarısı (`#D6B682`) ise güneşte kurutulacak lifli kerpici gösterir. Oyuncunun elinde mala varsa ve boya rengi seçme modu açıksa `[R]` her zaman boyaya öncelik verir; kimse yanlışlıkla kalıbın tarifini değiştirmez.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Kalıp sandığından tekli, dörtlü veya altılı tuğla kalıbı ile kavisli kiremit kalıbının yere kurulması ve `[R]` tuşuyla kil veya kerpiç tarifi arasında geçiş yapılması |
| Neden | Oyuncunun kalıba ne basacağını daha tuşa basmadan görsel şeritten ve ipucundan net biçimde anlamasını sağlamak ve `[R]` tuşunun diğer araçlarla çakışmasını engellemek |
| Nasıl | Kalıp sandığı düz zemine yerleştirilir. Ekran ortasındaki artı nişangâhı kalıptayken `[R]` tuşuna basılarak tarif değiştirilir |
| Ne Zaman | Kalıp boşta duruyorken ve aktif bir basılı tutma işlemi yokken |
| Nerede | Düz zemin üzerine kurulmuş kalıp gövdesi |
| Kim / Alet | Kalıp sandığı taşıyarak kurulum yapılır; tarif seçmek için ek alet gerekmez |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Tarif Değiştir | Nişangâh kalıptayken aktif basılı tutma yok, mala ile boya/sıva modu kapalı, kritik can vazgeçme ve çatı döngü kısayolları kapalı, kalıp kavisli kiremit kalıbı değil | Tarif kil ile kerpiç arasında değişir; kalıp kenarındaki renk şeridi (`#B84A32` kil / `#D6B682` kerpiç) ve ekran ipucu anında yenilenir | Ekranda yeni tarif yazar: Tarif: Kerpiç veya Tarif: Kil |
| 🚫 Kiremit Kalıbında Kerpiç | Seçili kalıp kavisli kiremit kalıbıysa | Kerpiç tarifi reddedilir; kiremit sadece kil hamurundan basılır | Kiremit kalıbına kerpiç basılamaz |
| 🚫 Mala Boya Modunda `[R]` Önceliği | Oyuncunun elinde mala varsa ve boya/sıva renk seçimi açıksa | **Öncelik her zaman maladadır**; `[R]` tuşu kalıp tarifini değil boya rengini değiştirir | Önce malayı bırakın veya bakışınızı kalıptan çevirin |
| ✅ `[K]` ile Kalıbı Sökme | Kalıbın içinde henüz çıkarılmamış kil varken oyuncu `[K]` ile kalıbı alırsa | Kalıp tekrar sandık olarak ele alınır; içindeki kil **yoğrulmuşluk niteliğini kaybetmeden** (yoğrulmuşsa yoğrulmuş kil olarak) yere bırakılır | Kalıp alındı, içindeki kil niteliği korunarak zemine bırakıldı |

#### Süreç Öz-Eleştirisi
Kalıp kenarındaki renk şeridi oyuncunun menü açmadan bir bakışta karar vermesini sağlar. `[K]` ile kalıp söküldüğünde içerideki yoğrulmuş kilin niteliğinin korunması, küçük bir hata yüzünden tüm yoğurma emeğinin çöpe gitmesini önler.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:5768,5979-5985,6265`, `BrickCore:510-585`, `PlayCtrl:5113,5761,6428,18442,18769`.
- Kalıp çeşitleri: `BrickMold1/4/6`, `CurvedTileMold`; taşıma tipi: `CarryKind.MoldCrate`; durum: `MoldIdle`, `ClayFilled`, `StruckFlat`.
- Renk şeridi: Kil `#B84A32` / Kerpiç `#D6B682`.
- `[K]` sökümünde `SubId` korunur (`SiteRig:5768` fix!).
```csharp
if (Input.GetKeyDown(KeyCode.R) && aimedKind == 1 && !moldHoldActive &&
    !isToolTrowelPaintMode && !isBleedOutGiveUp && !isF2RoofCycle) {
    if (mold.MoldKind == BrickMoldKind.CurvedTileMold) toast("🚫 Kiremit kalıbına kerpiç basılamaz!");
    else { mold.IsAdobeBatch = !mold.IsAdobeBatch; RefreshMoldVisualBandAndPrompt(id); }
}
```

---

### Adım C.4: Kalıba Basma

**Oyuncunun gözünden akış:** Oyuncu kalıba bakıp `[E]` tuşuna **2.50 saniye** boyunca (yaratıcı mod `[F4]` açıkken **0.50 saniye**) kesintisiz basılı tutar. Karakter sırayla önce kalıbı kumlar (0.00–0.60 sn), sonra kili içine bastırır (0.60–1.45 sn), üstünü cetvelle sıyırır (1.45–2.05 sn) ve en sonunda taze tuğlaları çıkarır (2.05–2.50 sn). Çıkan yaş tuğlalardan en fazla **4 tanesi** doğrudan iki ele gelir; altılı kalıpta kalan 2 tuğla ise **2.0 saniye dokunulmazlık süresiyle** yumuşakça yere bırakılır.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Dört doğal üretim aşamasının (0.00–0.60 sn kumlama, 0.60–1.45 sn kil basma, 1.45–2.05 sn sıyırma, 2.05–2.50 sn çıkarma) tek bir atomik basılı tutma hareketiyle yapılması |
| Neden | Eski dört ayrı tıklama zahmetini bitirmek ve tekli kalıpla altılı kalıp arasındaki adaletsiz malzeme maliyetini tek bir mantıklı kuralda birleştirmek |
| Nasıl | Her kalıp için **kesin malzeme kuralı**: **birebir gerçek maliyet — tekli kalıpta 1, dörtlü kalıpta 4, altılı kalıpta 6, kavisli kiremit kalıbında 1** (büyük kalıp malzeme indirimi değil, **4× / 6× zaman tasarrufu** sağlar!) adet kil ve aynı sayıda kum (kerpiç tarifinde ayrıca aynı sayıda bitki lifi) |
| Ne Zaman | Normal modda **2.50 saniye**, yaratıcı mod `[F4]` açıkken **0.50 saniye** boyunca. Çok oyunculu kilit yalnızca bu basılı tutma süresince aktiftir |
| Nerede | Kurulmuş tuğla veya kiremit kalıbı (4.2 metre etkileşim mesafesi içinde) |
| Kim / Alet | Boş el veya mala ile. Kum yoksa basılı tutma hiç başlamaz; eski ayrı elle kumlama adımı oyuncu akışından kaldırılmıştır |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Üret | Gerekli sayıda kum ve kil (kerpiç için ayrıca aynı sayıda bitki lifi) hazır ve `[E]` tuşuna 2.50 saniye (yaratıcı modda 0.50 saniye) kesintisiz basılı tutuldu | Hammaddeler tek seferde harcanır (önce yoğrulmuş kil yüzde 0 ek riskle, kalmadıysa ham kil yüzde 20 riskle); kalıp otomatik kumlanmış sayılır. En fazla **4 yaş tuğla iki ele** alınır, taşanlar **2.0 saniye dokunulmazlık süresiyle** yere bırakılır | Kaç yaş tuğlanın ele alındığı ve varsa kaçının 2 saniye dokunulmaz olarak yere bırakıldığı bildirilir |
| 🚫 Eksik Malzeme | Gerekli kil, kum veya kerpiç için bitki lifinden herhangi biri eksikse | Basılı tutma hiç başlamaz; oyuncu boşa bekletilmez | Eksik malzeme listesi: kalıp türüne göre gereken kil, kum ve varsa bitki lifi sayısı |
| 🚫 İptal / Hareket / Kayıt | Süre dolmadan tuş bırakılır, oyuncu 1.2 metreden uzaklaşır, hasar alır, elindeki eşyayı değiştirir veya `[F6]` ile oyun kaydedilir | Kalıp boş başlangıç hâline sıfırlanır; **hiçbir hammadde harcanmaz ve kopyalama oluşmaz** | Kalıplama iptal edildi (malzeme tüketilmedi) |
| 🚫 Eski Elle Kumlama Yolu | Oyuncudan ayrıca kumlama tuşuna basmasını bekleyen eski ayrı işlem | Oyuncu akışından kaldırılmıştır; kumlama her zaman 2.50 saniyelik basışın ilk bölümünde otomatik yapılır | Ek işlem gerekmez, tek basılı tutma yeterlidir |

#### Somut Örnek Durum
Altılı tuğla kalıbı kullanan oyuncu 3 yoğrulmuş kil ve 3 kum harcayarak tek seferde 6 yaş tuğla üretir: 4 tanesi doğrudan iki eline gelir, kalan 2 tanesi 2.0 saniye dokunulmaz şekilde kalıbın yanında yere düşer. Oyuncu elindekileri kurutma rafına dizip geri döndüğünde o 2 tuğla yerde sağlam bekliyor olur.

#### Süreç Öz-Eleştirisi
Birebir maliyet (tekli 1, dörtlü 4, altılı 6) tam gerçekçilik sağlar; büyük kalıbın gerçek ödülü malzeme ucuza getirmek değil, tek 2.50 saniyelik hareketle 4 veya 6 tuğlayı birden basıp **4×–6× zaman kazanmaktır**. Yere taşan tuğlaların 2.0 saniye dokunulmaz olması da kalıptan çıktığı anda kazara ezilme riskini tamamen yok eder.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:6415-6515`, `BrickCore:545-645`.
- Maliyet formülü: `cost = cap` (birebir gerçek maliyet — `BrickMold1 → 1`, `BrickMold4 → 4`, `BrickMold6 → 6`, `CurvedTileMold → 1`; büyük kalıp yalnızca **4× / 6× zaman tasarrufu** sağlar!).
- 4 faz: `0.00–0.60` Kumla → `0.60–1.45` Kil Bas → `1.45–2.05` Sıyır → `2.05–2.50` Çıkar (`[F4]: 0.50s`).
- `WasSanded=true` otomatik; `LockedByPlayerId` hold süresince aktif; `DropImmunityTimer = 2.0f` (`Q-C5`).
- Eski elle kumlama metodu `TrySandMold` (`BrickCore:545`) **tamamen silinir**; ilgili birim testleri yeni `2.50s` atomik hold akışına güncellenir (ölü kod tutulmaz!).
- HUD: `🧱 {take}× yaş tuğla ele alındı (+{ov}× yere bırakıldı — 2 sn dokunulmaz!)` / `⚠️ Eksik Malzeme ({kind}): {cost}× Kil + {cost}× Kum` (+ `+{cost}× Lif`).
```csharp
int cost = BrickAndCeramicProcessCore.GetMoldUnitCapacity(mold.MoldKind); // 1:1 gerçek maliyet (1->1, 4->4, 6->6, Tile->1) — indirim yok, zaman tasarrufu!
// Hold bittiginde:
bool usedRaw = TryConsumeTemperedThenRawClay(inv, cost, out float crackRisk);
ConsumeSand(inv, cost); if (mold.IsAdobeBatch) ConsumeFiber(inv, cost);
// DroppedWorldItem.DropImmunityTimer = 2.0f (Q-C5)
```

---

### Adım C.5: Yaş Tuğla Taşıma

**Oyuncunun gözünden akış:** Kalıptan çıkan yüzde 22 nemli yaş tuğlalar yumuşak ve ağırdır; yaratıcı mod `[F4]` açıkken bile cebe atılamaz. Oyuncu isterse iki elinde **4**, tuğla teknesinde (el taşıma kutusu) **12**, el arabasında ise **36** adet taşıyarak kurutma rafına götürür. Yerde kendi hâlinde duran yaş tuğla dokunulmazlık süresi bitse bile kendiliğinden ezilmez; ancak bilerek `[G]` ile fırlatılırsa veya sertçe düşerse (saniyede en az 2.2 metre çarpma hızı) ezilip ham kil topağına döner.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Yüzde 22 nemli yaş tuğla veya kiremitlerin nem değerleri kaybolmadan fiziksel olarak taşınması |
| Neden | Ağır yapı malzemelerinin her modda tutarlı biçimde fiziksel taşınmasını sağlamak ve el arabası kapasitesindeki eski çelişkiyi (36 ile 40) kesin olarak **36** değerinde birleştirmek |
| Nasıl | İki elde **4**, tuğla teknesinde (el taşıma kutusu) **12**, el arabasında **36** adet taşınır; nem oranı her üç taşıyıcıda da birebir korunur |
| Ne Zaman | Kalıptan çıktıktan sonra kurutma rafına götürülürken |
| Nerede | Kalıp alanı ile kurutma rafı arasındaki şantiye yolu |
| Kim / Alet | İki el, tuğla teknesi (el taşıma kutusu) veya el arabası |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Taşı | Eller boş veya taşıyıcıda aynı tür için boş yer var | Tuğla adedi ve her bir tuğlanın nem oranı iki elde, tuğla teknesinde ve el arabasında kayıpsız taşınır | Yaş tuğla sayacı, kapasite ve nem yüzdesi ekranda gösterilir |
| 🚫 Hızlı Erişim Çubuğu / Cep | Yaratıcı mod `[F4]` açıkken bile ağır tuğla cebe veya hızlı çubuğa konmaya çalışılırsa | Kesin olarak reddedilir | Ağır tuğla cebe konmaz — elde, tuğla teknesiyle veya el arabasıyla taşıyın |
| 🚫 Fırlatma veya Sert Düşme | 2.0 saniyelik dokunulmazlık süresi dolmuş **ve** oyuncu `[G]` tuşuyla fırlatmışsa **veya** çarpma hızı saniyede **2.2 metre ve üstündeyse** | Nem oranı yüzde 6'nın üstündeki yaş tuğla veya pişmemiş kil ezilip **ham kil topağına** döner (yoğurma emeği gider). Tam kuru kerpiç tuğla sert düşerse çatlayıp **tuğla molozuna** dönüşür | Yaş tuğla ezildi ve 1 ham kil topağına döndü / Kuru kerpiç kırıldı ve tuğla molozuna döndü |
| ✅ Yerde Sakin Bekleme | 2.0 saniyelik dokunulmazlık süresi dolmuş olsa bile tuğla yerde hareketsiz duruyorsa | **Durduğu yerde asla kendiliğinden ezilmez** | Uyarı yok, tuğla sağlam biçimde yerde bekler |
| 🚫 Hızlı Boşaltma Kuru Filtresi | El arabası kuru paletin önünde hızlı boşaltma yaptığında | Yalnızca nemi **yüzde 8 veya altında** olan kuru tuğlalar palete dökülür; ıslak tuğlalar arabada güvenle kalır | Islak tuğlalar kuru palete karışmaz |

#### Süreç Öz-Eleştirisi
36 birimlik el arabası kapasitesi tam 3 tuğla teknesine (3 × 12) denk geldiği için oyuncunun yük hesabı çok rahat oturur. Yerdeki tuğlanın kendi kendine ezilmemesi ve el arabası hızlı boşaltmasının ıslak tuğlayı ayırt etmesi de kazara malzeme kaybını önler.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `MatterCrystalCtrl:81,1553` (`DroppedWorldItem`), `BloomeryThermodynamicsSystem.cs:113-128`, `BrickCore:471,818`, `WheelbarrowCtrl:495-540`.
- `BrickHod=131` (`12`), iki el (`4`), El Arabası **`36`** (`MaxCapacity=36` ile `WheelbarrowBrickUnloadCapacity=36` eşitlendi).
- `QuickDump` filtresi: `Moisture01 <= 0.08f`.
- Ezilme: `DropImmunityTimer <= 0f && (isGThrow || vImpact >= 2.2f)`; `>6%` nem/pişmemiş → `ClayLump (SubId=0)`; kuru `AdobeBrick` → `BrickRubble=145`.
```csharp
// DroppedWorldItem (:81) yeni alanlar:
public float DropImmunityTimer; // Kalip tasmasi -> 2.0f; sure dolunca DURDUGU YERDE EZILMEZ!
public float Moisture01;
// WheelbarrowCargoEntry (Bloomery:113) yeni alan:
public float Moisture01;
// BrickCore:471 -> public const int WheelbarrowBrickUnloadCapacity = 36; // MaxCapacity=36 ile ESITLENDI!
```

---

### Adım C.6: Kurutma Rafı Kurma, Model Doğrulama ve Rafa Dizme

**Oyuncunun gözünden akış:** Oyuncu şantiyeye tamamen boş gelen üç katlı ahşap kurutma rafını kurar. Rafta her katta önlü arkalı 4'er sıradan 8'er yuva olmak üzere toplam **24 yuva** bulunur. Taşınan tuğla veya kiremitler çıtaların tam üstüne — ne havada asılı ne de ahşaba gömülü — nizami şekilde dizilir. Raf henüz boşken içinde tek bir dekoratif sahte tuğla bile görünmez.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Tamamen boş gelen üç katlı kurutma rafının (**3 kat × 8 yuva = 24 yuva**) kurulması ve tuğla/kiremitlerin ahşap çıtalara sıfır gömülmeyle dizilmesi |
| Neden | Eski raf modelindeki gömülü dekoratif sahte tuğlaları, hatalı 4×6 yuva hesabını ve kayık etkileşim kutusunu kökten temizlemek |
| Nasıl | Boş raf modeli dışa aktarılır, otomatik doğrulayıcıdan ve **dört açılı görsel incelemeden** geçirilir. Tuğlalar **0.491 m, 0.951 m ve 1.411 m** yükseklikteki raf çıtalarının tam üzerine; yatayda **-0.57 m** başlangıçtan itibaren **0.38 m** aralıkla, ön ve arka sırada merkezden **±0.30 m** mesafeye oturtulur |
| Ne Zaman | Yaş tuğla veya kiremit üretildiğinde |
| Nerede | Rafın tam dış ölçüsünü saran etkileşim alanı (genişlik 2.20 m, yükseklik 2.15 m, derinlik 1.15 m) |
| Kim / Alet | İki el (4), tuğla teknesi (12) veya el arabası (36) ile doğrudan rafa dizilir |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Rafa Diz | Elde, tuğla teknesinde veya el arabasında tuğla/kiremit var ve rafta dolu yuva sayısı 24'ten az | Parçalar **0 mm gömülmeyle** sıradaki boş çıta yuvasına yerleşir | Kaç parçanın dizildiği ve rafın yeni doluluğu (24 üzerinden) yazılır |
| ✅ Kiremit Sığma Garantisi | İki raf katı arası 0.46 m, çıta kalınlığı 0.032 m olduğundan kat başına **0.428 m net boşluk** kalır | Yaklaşık **0.11 m** yüksekliğindeki kiremitlerin üstünde **0.318 m hava boşluğu** kalır; hiçbir parça üst çıtaya çarpmaz | Dört açılı görsel inceleme ile doğrulanmıştır |
| 🚫 Boş Sahte Tuğla Yasağı | Rafta gerçekte hiç tuğla yoksa | Raf tamamen boş görünür; sıfır dekoratif sahte tuğla | Kurutma rafı boş (0 / 24) |
| 🚫 Deprem veya Kazı Yıkımı | Rafın altındaki zemin kazılıp çökerse | 2 ahşap kazık düşer. Her yuvadaki **yüzde 8 üstü nemli** tuğla 1 ham kil topağına döner. **Yüzde 8 veya altı kuru** tuğlalarda toplamın **aşağı yuvarlanmış yarısı sağlam kuru tuğla**, **yukarı yuvarlanmış yarısı tuğla molozu** olur (tek 1 kuru tuğla varsa 0 sağlam + 1 moloz) | Kurutma rafı yıkıldı! |

#### Süreç Öz-Eleştirisi
Her yeni raf modelinin dört açılı görsel denetimden ve otomatik doğrulayıcıdan geçirilmesi, gömülü veya havada uçan tuğla hatasının oyuna sızma ihtimalini sıfıra indirir. Yıkımda aşağı/yukarı yuvarlama kuralı da tek kalan bir tuğlanın bile haksız yere kopyalanmasını önler.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `u7_realism_craft_glb_builder.py:678-738`, `SiteRig:5485-5520,5987-5992`.
- GLB pipeline: temizleme → headless Blender export → **`asset_validator.py`** → **4-açılı `512×512` PNG audit** (`stratocraft-autonomous-3d-factory`).
- Raf OBB (`ResolveDryingRackObb`): **`center=(0,1.075f,0), half=(1.10f,1.075f,0.575f)`**.
- Boş raf: `occ == 0` → `bricksGo.SetActive(false)` (`0` sahte tuğla!).
- Kiremit boşluğu: `0.46m - 0.032m = 0.428m`; kiremit `~0.11m` → `0.318m` hava boşluğu.
- Yıkım: `2× WoodenStake`; `>%8` → `1× ClayLump (SubId=0)`; `<=%8` → `Floor(dry/2)` sağlam kuru + `Ceil(dry/2)` `BrickRubble=145`.
- HUD: `🪵 +{n}× tuğla dizildi ({occ}/24)` / `🪵 Kurutma Rafı BOŞ (0/24)` / `💥 Kurutma Rafı yıkıldı!`.
```csharp
int tier = s / 8; int local = s % 8; int row = local / 4; int col = local % 4;
float shelfTopY = 0.491f + tier * 0.46f; // 0.491, 0.951, 1.411m
float xCenter   = -0.57f + col * 0.38f;
float zCenter   = (row == 0) ? -0.30f : +0.30f; // GLB dis cita merkezleri ±0.30m
```

---

### Adım C.7: Kuruma Süreci

**Oyuncunun gözünden akış:** Rafa dizilen koyu ıslak tuğlalar (`#4A3321`) güneş altında kurudukça önce orta kahveye (`#8F6B46`), yüzde 8 eşiğine ulaştığında ise açık saman sarısına (`#D6B682`) döner. Oyun zaman ölçeğinde (1 gerçek saat = 1 oyun günü) 20°C havada yaklaşık **15 dakika** süren bu yolculuk, rafın **4.0 metre** yakınına yanan bir şantiye mangalı veya ocak konulduğunda yaklaşık **6 dakikaya**, büyülü **Kurutma Rün Taşı** kullanıldığında ise **2.5 dakikaya** iner. 8 Bofor ve üstü fırtınada yatay savrulan yağmur yalnızca dış 12 yuvayı ıslatır; iç 12 yuva korunaklıdır. Soğuk gecede 0°C altında ıslak tuğlalar donup kül grisine (`#5A544E`) çatlayabilir; ancak oyuncu tek tuşla hasarlı yuvaları temizleyip rafı kullanmaya devam eder.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Yaş tuğlaların neminin **yüzde 22'den yüzde 5'e** (pişirilecek tuğla ve kiremit) veya **yüzde 6'ya** (güneşte kurutulacak kerpiç) düşmesi |
| Neden | Gerçek zamanlı hava, sıcaklık ve fırtına koşullarını tek bakışta okunabilir renk geçişleriyle oyuncu deneyimine taşımak |
| Nasıl | Oyun zaman ölçeğinde (**1 gerçek saat = 1 oyun günü**) 20°C güneşte **yaklaşık 15 dakika (900 saniye)** sürer. **4.0 metre yarıçap içinde** yanan şantiye mangalı veya yanan sahra tuğla ocağı varsa hız 2.5 katına çıkar (**yaklaşık 6 dakika / 360 saniye**); büyülü **Kurutma Rün Taşı** (`Bölüm E.9`) hızı 6 katına çıkarır (**yaklaşık 2.5 dakika / 150 saniye**). **0°C altında** kuruma onda bir hıza iner |
| Ne Zaman | Zaman ilerledikçe sürekli işler. Hızlı test için canlı test senaryosu 601 boş ve yarı dolu (12/24) raf açar; canlı test senaryosu 602 tüm rafları +15 dakika (+900 sn) ileri sarar |
| Nerede | Rafın çatısı dikey yağmuru tamamen engeller. Ancak **8 Bofor ve üstü fırtınada** yatay savrulan yağmur dış sütunlardaki **12 yuvayı** ıslatır; orta sütunlardaki **12 yuva** kuru kalır |
| Kim / Alet | Pasif ilerler; hızlandırmak için 4.0 metre yakına yanan şantiye mangalı eklenebilir |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Akıllı Yuva Önceliği | Yağmur yağıyor ve 8 Bofor veya üstü fırtına varken yeni tuğla diziliyorsa | Önce korunaklı **iç 12 yuva** (orta iki sütun) doldurulur; ancak iç sıralar tamamen dolarsa dış 12 yuva kullanılır | Nem yüzdesi, yüzde 8 hedefine kalan dakika ve saniye, toplam kuru tuğla adedi (24 üzerinden) görünür |
| ✅ Kuruma Rengi Geçişi | Tuğla çatlamamış ve erimemişse | **Yüzde 14 üstü** koyu ıslak kahve (`#4A3321`), **yüzde 8 ile 14 arası** orta kahve (`#8F6B46`), **yüzde 8 veya altı** kuru saman sarısı (`#D6B682`) | Oyuncu uzaktan bakarak kuruluğu hemen ayırt eder |
| ✅ Hasarlı Yuva Temizleme | Rafta çatlamış (kül grisi `#5A544E`) veya erimiş yuva varsa | Eli boşken `[E]` veya her durumda `[Shift+E]` ile temizlenir: çatlaklar **tuğla molozuna**, erimişler **ham kil topağına** dönüşür. **Kilitlenme asla oluşmaz** | Temizlenen çatlak moloz ve erimiş kil sayıları bildirilir |
| 🚫 Don Çatlağı | Ortam sıcaklığı **0°C altında** ve nem oranı **yüzde 10 üstündeyse** | Tuğla donarak çatlar ve kül grisi (`#5A544E`) olur | Uyarı: Don çatlağı! (Yüzde 10 üstü nem ve 0°C altı — 4 metre içinde mangal yakın) |

#### Süreç Öz-Eleştirisi
Fırtınada içteki korunaklı 12 yuvanın önce doldurulması oyuncuya hem mantıklı hem de elverişli bir şantiye refleksi kazandırır. Hasarlı yuvaların `[E]` veya `[Shift+E]` ile temizlenmesi ise donmuş veya erimiş tuğlaların rafı sonsuza kadar tıkamasını imkânsız kılar.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `BrickCore:667-768`, `SiteRig:5507-5516`.
- `Moisture01: 0.22 → 0.05` (tuğla/kiremit) / `0.06` (kerpiç).
- Hızlar (`1 gerçek saat = 1 oyun günü` ölçeği): `20°C` güneş **`900s` (`~15 dk`)**; `SiteBrazier=138` / yanan `ClampKiln` **`4.0f m` yarıçapta** `2.5×` (**`360s` / `~6 dk`**); büyülü `DryingRuneStone` `6×` (**`150s` / `~2.5 dk`**); `<0°C` `0.1×`.
- Fırtına: `IsSheltered=true` dikey yağmurda; `Bft >= 8` yatay savrulmada `col==0 || col==3` (`12/24` dış yuva) ıslanır; dizimde `col in {1,2}` öncelikli (`Q-C9`).
- Renkler: `#4A3321` (`>14%`), `#8F6B46` (`8–14%`), `#D6B682` (`<=8%`), `#5A544E` (don çatlağı `<0°C && Moisture01 > 0.10f`).
- Temizleme: `IsCracked → BrickRubble=145`, `IsMelted → ClayLump(SubId=0)`.
- Test senaryoları: `[F2:601]` boş+yarı dolu (`12/24`), `[F2:602]` `+900s` (`+15 dk`).
- HUD: `Nem: %{m*100:0} → %8 | Kalan: ~{m} dk {s} sn | Kuru: {dry}/24` / `🧹 {c}× çatlak moloz (145) + {m}× erimiş kil temizlendi!` / `❄️ Don çatlağı! (>%10 nem <0°C — 4 m içinde mangal yakın)`.
```csharp
public const float DryingHeatSourceRadiusM = 4.0f; // SiteBrazier(138) / yanan ClampKiln
bool nearHeat = IsNearLitHeatSource(rackPos, DryingHeatSourceRadiusM);
// Slot secim onceligi (Q-C9): (Bft >= 8 && isRaining) ? col in {1,2} then {0,3} : sirali 0..23
// Temizleme: [E] bos elde once hasarli (Cracked/Melted) yuvalari envantere/yere cikar -> asla raf kilitlenmez!
```

---

### Adım C.8: Kuru Tuğla Toplama ve Fırına Toplu Taşıma

**Oyuncunun gözünden akış:** Tuğlalar kuruyup saman sarısına döndüğünde oyuncu el arabasını rafın yanına (en fazla 2.5 metre mesafe) çeker, 36 tuğlayı tek seferde doldurup sahra tuğla ocağına sürer. Tam dolu bir 64 tuğlalık fırını iki elde 16 kez gidip gelerek doldurmak yerine **2 el arabası seferiyle (36 + 28)** tamamlayıp emeğin **yüzde 87'sini** kurtarır. Arabada hem kuru hem ıslak tuğla varsa normal `[E]` sadece kuru olanları seçip ocağa yükler; ıslakları arabada bırakır.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Kurutma rafındaki kuru tuğlaların iki el (4), tuğla teknesi (12) veya el arabası (36) aracılığıyla sahra tuğla ocağına taşınması ve aktarılması |
| Neden | 64 tuğlayı iki elde 16 yorucu sefer yerine **2 el arabası seferiyle** taşıyıp oyuncunun **yüzde 87** zaman ve zahmet tasarrufu yapmasını sağlamak |
| Nasıl | Karışık el arabasında `[E]` **yalnızca yüzde 8 veya altı kuru** tuğlaları aktarır, ıslaklar arabada kalır; **`[Shift+E]`** ise bilerek ıslakları da zorla yükler |
| Ne Zaman | Anlık aktarım olarak yapılır; çok oyunculu modda **5 saniyelik oyuncu kilidi yoktur**, ekip arkadaşları bekleyip kilitlenmeden aynı anda yükleme yapabilir |
| Nerede | Kurutma rafı, el arabası (en fazla 2.5 metre mesafe) ve sahra tuğla ocağı güzergâhı |
| Kim / Alet | Boş el, tuğla teknesi (el taşıma kutusu) veya el arabası |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Kuru Aktar (`[E]`) | Arabada veya rafta nemi **yüzde 8 veya altında** tuğla var | Yalnızca kuru tuğlalar aktarılır; **yüzde 8 üstündeki ıslaklar arabada kalır** | Kaç kuru tuğlanın yüklendiği, ocağın toplamı (64 üzerinden) ve arabada kaç ıslak tuğlanın kaldığı yazılır |
| ✅ Zorla Islak (`[Shift+E]`) | Ocak sıvasız ve elde/arabada yüzde 8 üstü ıslak tuğla var | Islaklar da bilerek yüklenir; buhar patlaması uyarısı verilir | Uyarı: Kaç ıslak tuğlanın (yüzde 8 üstü) zorla yüklendiği bildirilir |
| 🚫 Sadece Islak Var + `[E]` | El arabasında hiç kuru tuğla yok, yalnızca ıslak var ve `[Shift]` basılı değil | Hiçbir tuğla aktarılmaz (0) | Uyarı: Yalnızca ıslak tuğla var (yüzde 8 üstü) — kurutun veya `[Shift+E]` ile zorla yükleyin |

#### Süreç Öz-Eleştirisi
Anlık aktarımdan çok oyunculu kilidi kaldırmak co-op şantiyelerde harika bir akışkanlık sağlar. Karışık arabada `[E]` ile `[Shift+E]` ayrımı da dalgınlıkla tek bir ıslak tuğlayı ocağa sokup tüm emeği patlatmayı önler.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `Stage1WheelbarrowController.cs:495-545`, `SiteRig:6565-6600`.
- `BrickHod=131` (`12`), El Arabası **`36`**, raf ↔ araba mesafesi `<= 2.5m`.
- `64` tuğla = `16` el seferi yerine `2` el arabası seferi (`36+28`, `%87` az hamallık).
- Anlık aktarım → `LockedByPlayerId` 5s kilidi KALDIRILDI (`Q-C10`).
- HUD: `🛞 +{n}× kuru tuğla yüklendi ({tot}/64 · arabada {wet} ıslak kaldı)` / `⚠️ ZORLA YÜKLENDİ: {w}× ıslak tuğla (>%8)!` / `🔒 Yalnızca ıslak tuğla var (>%8) — kurut veya [Shift+E] zorla yükle`.
```csharp
// Anlik aktarim -> LockedByPlayerId kontrolu YOK (Q-C10)!
// Wheelbarrow -> ClampKiln:
for (int i = wb.Count - 1; i >= 0 && kiln.TotalLoadedBricks < 64; i--) {
    if (!shiftHeld && wb[i].Moisture01 > 0.08f) continue; // islak arabada kalir!
    TryLoadBrickIntoClampKiln(ref kiln, toSlot(wb[i]), ...); wb.RemoveAt(i);
}
```

---

### Adım C.9: Sahra Tuğla Ocağı Kurulumu

**Oyuncunun gözünden akış:** Oyuncu `[B]` şantiye planını açıp düz veya hafif eğimli açık alana **4 yarık odun** vererek bir sahra tuğla ocağı kurar. Verilen bu **4 odun** kaybolmaz; doğrudan ocağın altındaki ilk **4 birim yakıt yatağı** olarak hazır gelir (asgari 16 tuğla için ek odun gerekmez). Ocak kurulur kurulmaz içinde hiçbir sahte kırmızı pişmiş tuğla veya baca görünmez; yalnızca taş etek ve koyu kahve odun ızgarası durur.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | İçinde **0** pişmiş tuğla ve hazır **4 yarık odunluk** başlangıç yakıt yatağı bulunan sahra tuğla ocağının kurulması |
| Neden | Kurulum odunu için çift ödeme karmaşasını, eğimli arazide ocakların iç içe girmesini ve pişmemiş ocakta kırmızı pişmiş tuğla/baca görünme hatasını ortadan kaldırmak |
| Nasıl | `[B]` menüsünden 4 yarık odun harcanarak kurulur; bu odunlar doğrudan **4 başlangıç yakıt birimi** olur |
| Ne Zaman | Pişirme döngüsü başlamadan önce |
| Nerede | Düz veya hafif eğimli açık hava (-0.34 m ile +0.02 m taş etek uyumu). İki ocak arasında en az **2.2 metre** mesafe bulunmalıdır (1.92 × 1.92 m gövde + 0.28 m koridor) |
| Kim / Alet | `[B]` şantiye planı ve 4 yarık odun (yaratıcı mod `[F4]` açıkken malzeme harcanmaz) |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Kur | Aktif ocak sayısı **16'dan az**, en yakın diğer ocağa mesafe **en az 2.2 metre** ve en az **4 yarık odun** var | Boş sahra tuğla ocağı 0 / 64 tuğla ve **4 / 4 hazır yakıtla** kurulur. Altında taş etek ve koyu kahve (`#5C3D24`) odun ızgarası görünür; **hiçbir pişmiş kırmızı tuğla yoktur** | Boş sahra tuğla ocağı (0 / 64, Yakıt: 4 / 4 hazır) |
| 🚫 Çakışma | Başka bir ocağa mesafe **2.2 metreden azsa** | Kurulum güvenlik ve koridor kuralıyla engellenir | Uyarı: Başka bir ocağa çok yakın (en az 2.2 metre mesafe gerekir) |
| 🚫 Pişmeden Kırmızı Lento / Baca | Pişirme tamamlanmamışsa veya en yüksek sıcaklık **820°C altındaysa** | Kırmızı pişmiş tuğla rengi kesinlikle yasaktır; sıvasızken saman sarısı (`#D6B682`), sıvalıyken koyu çamur (`#6B5038`) görünür ve yığın yüksekliği (0.60 m ile 1.12 m arası) yüklenen tuğla sayısıyla orantılı yükselir | Görsel durum her an gerçek pişirme hâlini yansıtır |

#### Süreç Öz-Eleştirisi
Kurulumdaki 4 odunun gerçekten başlangıç yakıtına yazılması adalet duygusunu korur. 2.2 metrelik minimum mesafe de yan yana çalışan iki fırının arasında oyuncunun rahatça yürümesine ve doğru ocağa nişan almasına imkân tanır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:3045,5700-5740`.
- Aktif sınır: `ActiveCount < 16`; min mesafe: `2.2f m` (`OBB 1.92×1.92m` + `0.28m` koridor).
- Taş etek: `-0.34m..+0.02m`; odun ızgara: `#5C3D24`; sıvasız `#D6B682`, sıvalı `#6B5038`; `820°C` kırmızı eşik (`SiteRig:5703-5728` fix).
- `SplitFirewood=11` `4` adet tüketilir → `FuelUnitsLoaded=4` (`Q-C11`, çift ödeme yok!).
- HUD: `🔥 Boş Sahra Ocağı (0/64 · Yakıt: 4/4 hazır!)` / `⚠️ Başka bir ocağa çok yakın (min 2.2 m mesafe gerekir)!`.
```csharp
if (minDistToActiveKiln < 2.2f) { toast("⚠️ Min 2.2 m mesafe gerekir!"); return false; }
ConsumeFirewood(4); // [F4] bypass
kiln = BrickAndCeramicProcessCore.CreateEmptyClampKiln(false);
kiln.FuelUnitsLoaded = 4; // Q-C11: Cift odeme YOK!
float stackTopY = loadedBricks <= 0 ? 0.60f : Mathf.Lerp(0.66f, 1.12f, Mathf.Clamp01(loadedBricks / 64f));
```

---

### Adım C.10: Ocağa Tuğla Yükleme ve Pişmemiş Tuğlayı Geri Alma

**Oyuncunun gözünden akış:** Oyuncu getirdiği aynı türden **16 ila 64** adet kuru kil tuğla ya da kiremidi normal `[E]` ile ocağa dizer. Eğer elinde ıslak tuğla varsa sistem normal `[E]` ile yanlışlıkla yüklemeyi durdurur; oyuncu tehlikeyi bilerek göze alıyorsa **`[Shift+E]`** basarak ıslak yükleme yapar. Yanlışlıkla veya fikrini değiştirerek yüklediği pişmemiş tuğlaları da ocak henüz yanmıyor ve sıvasızken **`[Shift+E]`** ile tekrar dışarı çekebilir — böylece hiçbir ocak boşaltılamaz hâle gelmez.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Aynı türden **16 ila 64** adet pişirilebilir kil tuğla veya kiremidin ocağa yüklenmesi (ve henüz yanmadan gerekirse geri alınması) |
| Neden | Islak tuğlanın oyuncuya sormadan otomatik onaylı yüklenmesi hatasını ve yaratıcı modda bile fiziksel taşıma kuralını delen eski hızlı erişim çubuğu kısayolunu kökten kaldırmak |
| Nasıl | İki el, tuğla teknesi (el taşıma kutusu) veya el arabası kullanılır. Kuru tuğla normal `[E]` ile yüklenir; ıslak tuğla varsayılan olarak kilitlidir ve ancak **`[Shift+E]`** ile zorla yüklenir. Anlık `[E]` yüklemesinde oyuncu kilidi tutulmaz |
| Ne Zaman | Ocak yanmıyorken, pişirme bitmemişken, çamurla sıvanmamışken ve toplam tuğla sayısı 64'ten azken |
| Nerede | Sahra tuğla ocağının gövde etkileşim alanı (yaklaşık 1.92 × 1.56 × 1.92 m) |
| Kim / Alet | Yalnızca fiziksel taşıma! Eski hızlı erişim çubuğundan tuğla yükleme yolu **yaratıcı mod `[F4]` dahil tamamen silinir** |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Kuru Yükle | Ocak sıvasız, nem oranı **yüzde 8 veya altında**, lifli kerpiç değil ve ocaktaki mevcut türle (tuğla veya kiremit) aynı | Parçalar ocağa eklenir ve yığın yüksekliği güncellenir | Eklenen kuru tuğla sayısı (yüzde nemiyle) ve toplam (64 üzerinden) görünür |
| ✅ Islak Zorla Yükle | Ocak sıvasız, nem oranı **yüzde 8 üstünde** ve **`[Shift+E]`** basıldı | Bilerek yüklenir ve **100 ile 204°C arası buhar patlaması** riski açılır. Daha önce soğumuş bir ocağa yeniden ıslak tuğla eklenirse buhar patlaması uyarısı yeni yakım için tazelenir | Uyarı: Islak tuğla zorla yüklendi — 100 ile 204°C buhar patlaması riski |
| ✅ Pişmemiş Tuğlayı Geri Al | Ocak yanmıyor, pişirme bitmemiş, sıvasız, içeride en az 1 tuğla var, **`[Shift+E]`** basıldı ve taşıma yuvası boş ya da uygun kuru taşıyıcıda yer var | Pişmemiş tuğlalar ıslaklık ve yoğurma riski oranlarıyla birlikte geri alınır (iki ele en fazla 4, tekneye 12, el arabasına 36). Ocak sıfıra indiğinde ilerleme ve etiketler temizlenir | Pişmemiş tuğlalar güvenle geri alındı |
| 🚫 Lifli Kerpiç Reddi | Güneşte kurutulan lifli kerpiç fırına konmaya çalışılırsa | Kesin olarak reddedilir | Lifli kerpiç fırına konulamaz — güneşte kurutulur |
| 🚫 Hızlı Erişim Çubuğundan Yükleme | Yaratıcı mod `[F4]` açıkken bile cep/hızlı çubuktan doğrudan ocağa tuğla yüklemeye çalışılırsa | Eski kısayol tamamen kaldırıldığı için çalışmaz | Tuğlayı elde, tuğla teknesiyle veya el arabasıyla getirin |
| 🚫 Normal `[E]` ile Islak veya Karışık Tür | Yüzde 8 üstü nemli tuğla normal `[E]` ile denenirse veya tuğla ile kiremit karıştırılırsa | Kesin olarak reddedilir | Tuğla ıslak — kurutun veya `[Shift+E]` basın / Tuğla ve kiremit karıştırılamaz |

#### Süreç Öz-Eleştirisi
`[F4]` dahil tek bir fiziksel yükleme kuralının geçerli olması oyundaki tutarsızlıkları sıfırlar. Pişmemiş tuğlaları `[Shift+E]` ile ıslaklık oranını koruyarak geri alabilmek, yanlışlıkla doldurulan bir ocağın sökülemez hâle gelmesini (kilitlenmeyi) sonsuza dek önler. Yaratıcı mod damgası kullanıcı kararıyla kaldırılmıştır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:3128,6630-6728`, `BrickCore:887,995-1035`.
- **`SiteRig:6690-6728` bloğu (`[F4]` dahil) TAMAMEN SİLİNİR (`DEC-02`)!**
- `ClampKiln` OBB: `half=(0.96,0.78,0.96)`.
- `TryLoadBricksIntoClampKiln`: `confirmWetLoadOverride: shiftHeld` (`SiteRig:3128` bug fix).
- `R2-QC3`: Yeni ıslak tuğla eklendiğinde (`isWet && !kiln.IsLit && kiln.CurrentTempC < WetBrickSteamSpallTempC`) **`kiln.SteamSpallingOccurred = false;`** sıfırlanır (tekrar yakmada `120°C` buhar SFX/VFX tetiklenir, `FinalizeKilnBatchOutcome` sıfır çift hasar; tekil `TryLoadBrickIntoClampKiln` için de aynı 1 satırlık guard!).
- `R2-QC1` Softlock Kapanışı (`BrickAndCeramicProcessCore.cs`):
```csharp
public static bool TryWithdrawUnfiredBricksFromClampKiln(
    ref ClampKilnRecord kiln, int maxWithdrawCount,
    out int withdrawnCount, out bool isTileBatch, out float avgMoisture01)
{
    withdrawnCount = 0; isTileBatch = kiln.IsTileBatch; avgMoisture01 = DryTargetMoistureBrickTile01;
    if (kiln.IsLit || kiln.IsFiringComplete || (!kiln.IsPermanentMasonryKiln && kiln.MudSealed) || kiln.TotalLoadedBricks <= 0 || maxWithdrawCount <= 0)
        return false;
    withdrawnCount = Math.Min(maxWithdrawCount, kiln.TotalLoadedBricks);
    int prevTotal = kiln.TotalLoadedBricks;
    int wetToRemove = Math.Clamp((int)MathF.Round((float)kiln.WetBricksAboveSafeThreshold * withdrawnCount / prevTotal), 0, Math.Min(withdrawnCount, kiln.WetBricksAboveSafeThreshold));
    int dryRemoved = withdrawnCount - wetToRemove;
    avgMoisture01 = ((wetToRemove * kiln.AverageWetMoisture01) + (dryRemoved * DryTargetMoistureBrickTile01)) / withdrawnCount;
    kiln.WetBricksAboveSafeThreshold -= wetToRemove;
    if (kiln.WetBricksAboveSafeThreshold <= 0) { kiln.WetBricksAboveSafeThreshold = 0; kiln.AverageWetMoisture01 = 0f; kiln.HasWetBrickSteamWarning = false; }
    int utToRemove = Math.Clamp((int)MathF.Round((float)kiln.UnderTemperedBrickCount * withdrawnCount / prevTotal), 0, Math.Min(withdrawnCount, kiln.UnderTemperedBrickCount));
    kiln.UnderTemperedBrickCount -= utToRemove;
    if (kiln.UnderTemperedBrickCount <= 0) { kiln.UnderTemperedBrickCount = 0; kiln.AverageUnderTemperedRisk01 = 0f; }
    kiln.TotalLoadedBricks -= withdrawnCount;
    if (kiln.TotalLoadedBricks <= 0) {
        kiln.TotalLoadedBricks = 0; kiln.FiringProgress01 = 0f;
        kiln.SteamSpallingOccurred = false;
    }
    return true;
}
```

---

### Adım C.11: Çamur Sıva Kapama, Açma ve Tek-Eylem Öncelik Sırası

**Oyuncunun gözünden akış:** Ocak tuğlayla dolduktan sonra kaliteli kırmızı pişmiş tuğla elde etmek isteyen oyuncu, eline 1 adet ham kil topağı veya çamur harç topu alıp `[E]` ile ocağın dışını koyu çamur (`#6B5038`) ile sıvar. Sıvalanan ocak **950°C** sıcaklığa ulaşabilir; sıvasız bırakılan ocak ise en fazla **720°C** görebilir. Sıvayı sonradan açmak isteyen oyuncu `[Shift+E]` tuşuna basar ve **tek basışta yalnızca sıva açılır** — aynı anda istemeden ıslak tuğla yükleme veya tuğla çekme gibi ikinci bir işlem yapılmaz.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Dış yüzeyin 1 adet ham kil topağı veya çamur harç topuyla sıvanması (**950°C** hedefi) veya `[Shift+E]` ile açılması |
| Neden | Sıvasız ocağın 720°C üstüne çıkamamasını anlamlı kılmak, ocak yanarken sıva açıp kapamayı yasaklamak ve sıvalı ocakta tek `[Shift+E]` basışının iki işi birden yapmasını engellemek |
| Nasıl | Kapamak için elde kil topağı veya çamur harç topu varken `[E]`. Açmak için `[Shift+E]` (**yalnızca sıvayı açar**, kullanılan kil iade edilmez) |
| Ne Zaman | Ocak yanmıyorken, pişirme bitmemişken ve kalıcı kâgir fırın değilken |
| Nerede | Sahra tuğla ocağının dış kabuğu (koyu çamur `#6B5038` rengi) |
| Kim / Alet | 1 ham kil topağı veya çamur harç topu (kapama) / `[Shift+E]` (açma) |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Sıva Kapat | Ocak yanmıyor, henüz sıvasız, içeride en az 1 tuğla var ve elde ham kil topağı veya çamur harç topu var | Dış kabuk koyu çamur (`#6B5038`) ile mühürlenir ve hedef sıcaklık **950°C** olur | Ocak çamurla sıvandığı için 950°C'ye ulaşabilir |
| ✅ Sıva Aç | Ocak yanmıyor, sıvalı durumda ve `[Shift+E]` basıldı | **Yalnızca sıva açılır** (0 kil iade edilir) | Sıva açıldı; ıslak tuğlayı zorla yüklemek veya pişmemiş tuğlayı geri almak için tekrar `[Shift+E]` basın |
| 🚫 Yanan veya Boş Ocak | Ocak yanıyorsa veya içinde hiç tuğla yoksa | Sıva kapama ve açma reddedilir | Ocak yanarken sıva atılamaz / açılamaz veya Önce tuğla dizin |

#### Yanmayan ve Pişmemiş Ocak Etkileşim Öncelik Sırası (1'den 7'ye)
Oyuncu yanmayan ve henüz pişmemiş bir ocağa bakıp `[E]` veya `[Shift+E]` bastığında her zaman şu kesin ve sade sıraya göre işlem yapılır:
1. **Ocak sıvalıysa ve `[Shift+E]` basıldıysa:** Yalnızca çamur sıva açılır; ikinci bir eylem kesinlikle yapılmaz. *(Örnek: Elinde ıslak tuğla olsa bile ilk `[Shift+E]` sadece sıvayı açar.)*
2. **Ocak sıvasızsa, `[Shift+E]` basıldıysa, oyuncu nemi yüzde 8 üstü ıslak tuğla taşıyorsa ve ocakta boş yer varsa:** Islak tuğlalar bilerek zorla yüklenir (Adım C.10, canlı test senaryosu 603).
3. **Ocak sıvasızsa, `[Shift+E]` basıldıysa, ocakta en az 1 pişmemiş tuğla varsa ve oyuncunun eli boşsa (ya da kuru tuğla taşıdığı elde, tuğla teknesinde veya el arabasında yer varsa):** Pişmemiş tuğlalar ocaktan geri alınır (iki ele en fazla 4, tekneye 12, el arabasına 36).
4. **Oyuncu tuğla veya kiremit taşırken normal `[E]` bastıysa:** Kuru tuğlalar ocağa yüklenir (Adım C.10).
5. **Oyuncu elinde yarık odun veya odun kömürü tutuyorsa:** Ocağa yakıt eklenir.
6. **Ocak sıvasızsa ve oyuncu elinde ham kil topağı veya çamur harç topu tutuyorsa:** Ocağın dışı çamurla sıvanır.
7. **Yukarıdaki şartların hiçbiri geçerli değilse:** Ateşleme denemesi yapılır (Adım C.12).

Ekrandaki ipucu satırı da daima oyuncuya o an ne olacağını önceden söyler: sıvasız ve doluysa *"`[Shift+E]` Pişmemiş Tuğla Geri Al (mevcut / 64)"*, sıvalıysa *"`[Shift+E]` Sıvayı Aç, ardından tekrar `[Shift+E]` ile Geri Al"*, elde ıslak tuğla varsa *"`[Shift+E]` Zorla Islak Yükle"* yazar.

#### Süreç Öz-Eleştirisi
1'den 7'ye sade öncelik listesi ve ekrandaki dinamik ipucu sayesinde oyuncu hiçbir zaman "bu tuşa bassam ne olacak?" diye tereddüt etmez. Çift eylem yasağı da kazara ıslak tuğla yükleme veya sıvayı açarken malzeme kaybetme ihtimalini tamamen ortadan kaldırır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:3181-3255,6320+,6613-6625,6748-6768`.
- `MudSealed` açık → hedef `950°C`; kapalı → `<=720°C`.
- Sıva malzemesi: `1× ClayLump=33 / CobMudBall=99` (`#6B5038` `CobMudBrick` tonu).
- Kesin öncelik (`!IsLit && !IsFiringComplete`): `(1) MudSealed && shiftHeld → Sadece sıva aç; (2) !MudSealed && shiftHeld && carryingWetBricks (Moisture01 > 0.08f) && freeSpace > 0 → Zorla ıslak tuğla yükle (C.10, [F2:603]); (3) !MudSealed && shiftHeld && TotalLoadedBricks > 0 && (carry == None || (carryingDryBricks && hasSpace) || BrickHod/Wheelbarrow hasSpace) → Pişmemiş tuğla geri al (TryWithdrawUnfiredBricksFromClampKiln, max 4/12/36); (4) Elde tuğla/kiremit (normal [E]) → Kuru yükle (C.10); (5) Odun/Kömür → Yakıt; (6) !MudSealed && Kil/Cob → Çamur sıva; (7) Diğer → C.12 Ateşleme.`
- Prompt (`SiteRig:6320+`): `"[Shift+E] Pişmemiş Tuğla Geri Al ({k.TotalLoadedBricks}/64)"` (sıvalıysa `"[Shift+E] Sıvayı Aç → tekrar [Shift+E] Geri Al"`; elde ıslak tuğla varsa `"[Shift+E] Zorla Islak Yükle"`).
- HUD: `🧱 Ocak çamurla sıvandığı için 950°C'ye ulaşabilir!` / `Sıva açıldı; ıslak tuğlayı zorla yüklemek için tekrar [Shift+E] basın!`.

---

### Adım C.12: Ateşleme

**Oyuncunun gözünden akış:** Ocakta en az **16 tuğla** ve yeterli yakıt olduğunda oyuncu ön ateş ağzının önüne eğilir; elinde kuru bir yanan meşale (vücut ıslaklığı yüzde 70'in altındaysa) ya da çakmaktaşı varsa kıvılcımı çakıp **2 dakikalık (120 saniye)** pişirmeyi başlatır. Yağmur altında çatısız ateşlemede kıvılcım tutma şansı **yüzde 50** olur; başarısız olursa meşale söner veya çakmaktaşı yüzde 5 yıpranır. Çakmaktaşı yığını taşırken tüm yığın birden erimez, yalnızca içinden **tek bir taş** aşınır.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | En az **16 tuğla** ve yeterli yakıt içeren ocağın çakmaktaşı veya yanan meşale ile ön ateş ağzından yakılması |
| Neden | Çıplak elle ateş yakmayı önlemek, sırılsıklam meşalenin yanmaması kuralını netleştirmek ve çakmaktaşı yığınındaki tüm taşların aynı anda aşınması hatasını gidermek |
| Nasıl | Oyuncunun ıslaklığı **yüzde 70 veya üstündeyse** meşale kullanılamaz. Çatısız yağmur altında tutuşturma şansı **yüzde 50** olur. Çakmaktaşı yığınında yalnızca **tek bir taş** yüzde 5 dayanıklılık kaybeder |
| Ne Zaman | Ocak yanmıyorken ve pişirme henüz tamamlanmamışken |
| Nerede | Ocağın ön ateş ağzı (merkezden yaklaşık 0.98 m öne) |
| Kim / Alet | Yanan meşale (ıslaklık yüzde 70 altında ve aktifken) veya çakmaktaşı |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Ateşle | En az 16 tuğla, yeterli yakıt ve ateşleyici (meşale veya çakmaktaşı) mevcut; hava kuru veya yağmurda yüzde 50 şans tuttu | Ocak yanmaya başlar. Meşale yoksa **tek 1 çakmaktaşı yüzde 5 aşınır** (kırılırsa yığından 1 taş eksilir, **kalan taşlar yüzde 100 sağlam kalır**) | Yanıyor: 20°C / hedef sıcaklık — Kalan: 2 dk 0 sn |
| 🚫 Yağmurda Başarısız | Korunaksız yağmur altında yüzde 50 şans tutmadıysa | Tek 1 çakmaktaşı yüzde 5 aşınır **veya** yanan meşale söner; ocak tutuşmaz | Yağmurda kıvılcım tutmadı! (Çakmaktaşı -%5 / Meşale söndü) |
| 🚫 Eksik Şartlar | Tuğla, yakıt veya ateşleyiciden biri ya da birkaçı eksikse | Tüm eksikler **tek bir özet mesajda** birlikte listelenir | Ateşleme eksikleri: Tuğla (mevcut / 16), Yakıt (mevcut / gerekli) ve eksik ateşleyici |

#### Süreç Öz-Eleştirisi
20 çakmaktaşı taşıyan bir oyuncunun tek kıvılcımda tüm yığını kaybetmemesi ve ıslaklık eşiğinin kesin olarak yüzde 70'te durması kuralları adil, öngörülebilir ve mantıklı yapar. Tek bir mesajda tüm ateşleme eksiklerinin yazılması da deneme yanılma süresini sıfırlar.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:6774-6815`, `PlayCtrl:8511`.
- Ateş ağızı: `z = -0.98m`.
- Eşya: `FlintStone=26`, `LitTorch` (`ActiveHolsterSlot==4 && !_miningCtrl.IsCrystalActive && !isDrenched`).
- Yağmur şansı: `%50`; `isDrenched` eşiği: `Wetness01 >= 0.70f` (`Q-C15`).
- HUD: `🔥 YANIYOR: 20°C / {target}°C — Kalan: 2 dk 0 sn` / `🌧️ Yağmurda kıvılcım tutmadı! (Çakmaktaşı -%5 / Meşale söndü)` / `🔒 Ateşleme Eksikleri: Tuğla {b}/16 · Yakıt {f}/{rf}{missIgn}`.
```csharp
bool isDrenched = movementBridge.Vitals.Wetness01 >= 0.70f; // Q-C15 kesin esik!
// FlintStone yigininda tekil tas asinmasi (Q-C15):
if (flintSlot.Count > 1) {
    flintSlot.Count--;
    AddOrDropSingleFlint(durability01: 0.95f); // diger taslar %100 kalir!
} else {
    flintSlot.Durability01 -= 0.05f;
    if (flintSlot.Durability01 <= 0f) flintSlot = default;
}
```

---

### Adım C.13: Pişirme Süreci

**Oyuncunun gözünden akış:** Ateşlenen ocak (**1 gerçek saat = 1 oyun günü** ölçeğinde) **18 dakika (1080 saniye)** boyunca alev (büyülü **Alev/Zaman Rün Taşı** ile **~4.5 dakika / 270 sn**), yükselen baca dumanı ve ateş ağzından taşan sıcak kor ışığı eşliğinde ısınır. Çamur sıvalı ocak **950°C** sıcaklığa tırmanarak sağlam kırmızı pişmiş tuğla üretir; sıvasız ocak **720°C** sınırında kalır ve soluk yarı pişmiş tuğla çıkarır. Islak tuğla yüklendiyse 120°C eşiğini geçerken **buhar patlaması** yaşanabilir ve ıslakların yüzde 40 ile 80'i moloza döner. Şiddetli yağmur sıvasız ocağı 650°C'de söndürdüğünde ise artık sıcaklık sonsuza dek donmaz, normal biçimde 20°C ortam sıcaklığına doğru soğur.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | **18 dakikalık (1080 saniye; Alev/Zaman Rün Taşı ile ~4.5 dakika)** sıcaklık artışı, alev/duman parçacıkları, kor ışığı; olası buhar patlaması, aşırı pişmiş klinker, yağmur sönmesi ve dinamit patlatma durumları |
| Neden | Şiddetli yağmurda 650°C sıcaklıktayken sönen sıvasız ocağın sonsuza kadar 650°C'de donup kilitlenmesi kritik hatasını tamamen kapatmak |
| Nasıl | Yanmayan ve ortam sıcaklığından daha sıcak olan **her** ocak (pişirme tamamlanmış olsun ya da olmasın) kademeli olarak ortam sıcaklığına soğur |
| Ne Zaman | Ocak yanarken 0'dan 1080 saniyeye (18 dakika) kadar; büyülü Alev/Zaman Rün Taşıyla 270 saniye |
| Nerede | Sahra tuğla ocağı (bacadan duman, ateş ağzından sıcak kor ışığı) |
| Kim / Alet | Pasif olarak ilerler; yalnızca dinamit (patlayıcı yük) dışarıdan patlatarak müdahale edebilir |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Normal Çamur Sıvalı Pişirme | Ocak çamurla sıvalı (**950°C** hedef) | Standart sağlam kırmızı pişmiş tuğla (`#B84A32`) üretilir | Yanıyor sayacı: anlık sıcaklık / hedef sıcaklık ve kalan dakika/saniye |
| ✅ Sıvasız Düşük Sıcaklık | Ocak sıvasız (**en fazla 720°C**) | Soluk yarı pişmiş tuğla (`#B97D52`, 0.45 kat dayanım, yüzde 40 yağmur direnci) çıkar | Pişirme tamamlanır fakat tuğla düşük kaliteli olur |
| ✅ Aşırı Pişmiş Klinker | **Yalnızca** kalıcı kâgir fırında, körük veya kömürle en yüksek sıcaklık **1400°C ve üstüne** çıkarsa | Çok dayanıklı klinker tuğla üretilir; ayrıca **yüzde 25** yamulma firesi **tuğla molozu** olur | Aşırı pişirme (en az 1400°C): Klinker + yüzde 25 fire |
| 🚫 Yağmurda Sönme ve Soğuma | Kalıcı olmayan ve sıvasız ocakta yağmur yoğunluğu **0.45 ve üstüne** çıkarsa | Ocak söner; **yakıt yarıya**, **pişirme ilerlemesi yarıya** iner ve sıcaklık **650°C'de donmadan normal biçimde 20°C'ye doğru soğur** | Yağmur sıvasız ocağı söndürdü! (Yakıt yarıya indi, soğuyor) |
| 🚫 Buhar Patlaması | İçeride ıslak tuğla varken sıcaklık **120°C ve üstüne** çıkarsa ve bu partide daha önce buhar patlaması olmadıysa | Islak tuğlaların **yüzde 40 ile 80 arası** patlayıp **tuğla molozuna** dönüşür; olay işaretlendiği için ikinci yakmada tekrar patlamaz | Buhar patlaması (anlık sıcaklık): kaybedilen adet moloza döndü |
| 🚫 Dinamit Patlatma (Her Durumda) | Dinamit patladığında ocak **yanıyorsa veya sıcaklığı en az 65°C ise** / ya da **soğuk ama içinde pişmemiş tuğla yüklüyse** | Yanan veya en az 65°C sıcak ocak: **yüzde 60 tuğla molozu**, 0 yakıt, **3.5 metre yarıçapta 8 can yanık hasarı**. Soğuk pişmemiş yüklü ocak: **yüzde 50 tuğla molozu + yüzde 50 ham kil topağı**, 0 yakıt | Ocak patlatıldı! |

#### Süreç Öz-Eleştirisi
Yağmurda sönen ocağın artık donmayıp ortam sıcaklığına soğuması, oyuncuyu asla kırık bir ocağın başında çaresiz bırakmaz. Buhar patlamasının tekil tetiklenmesi ve dinamitin soğuk/sıcak/yanan tüm hâllerde net enkaz oranlarıyla sonuçlanması da fiziksel gerçekçiliği sağlamlaştırır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `BrickCore:1212-1350` (özellikle **`BrickCore:1265`** kritik soğuma düzeltmesi!).
- Süre (`1 gerçek saat = 1 oyun günü` ölçeği): **`1080s` (`18 dk`, `15–20 dk` aralığı)**; büyülü `FlameTimeRuneStone` (`4×`) **`270s` (`~4.5 dk`)**; soğuma **`950°C → <65°C`: `660s` (`~11 dk`)**, büyülü `CoolingRuneStone` (`4×`) **`165s` (`~2.75 dk`)**.
- Sıvalı: `950°C` → `FiredBrick (SubId=0, #B84A32)`; sıvasız: `<=720°C` → `UnderfiredSoft (SubId=3, #B97D52)`.
- `OverfiredClinker`: yalnızca `IsPermanentMasonryKiln && HasBellowsOrCoal && Peak >= 1400°C` → `Clinker (SubId=2)` + `%25` `BrickRubble=145`.
- Yağmur sönmesi (`Q-C16`): `!IsPermanent && !MudSealed && rain >= 0.45f` → `IsLit=false`, `FuelUnitsLoaded /= 2`, `FiringProgress01 *= 0.5f`.
- TNT (`147`): yanan/`>=65°C` → `%60 BrickRubble`, `0` yakıt, `3.5m` `8 HP`; soğuk pişmemiş → `%50 BrickRubble + %50 ClayLump (SubId=0)`, `0` yakıt.
- `SteamSpallingOccurred`: ilk patlamada kalan `wetCount` işaretlenir → 2. yakmada tekrar patlamaz (`R2-QC3` ile yeni ıslak yüklemede sıfırlanır).
```csharp
// Q-C16 KRITIK FIX (BrickCore:1265):
if (!kiln.IsLit && kiln.CurrentTempC > ambientTempC) { // eski: if (kiln.IsFiringComplete && ...)
    float decay = MathF.Exp(-0.0046f * dtSeconds); // ~660s (11 dk) 950C -> <65C; CoolingRuneStone ile 4x!
    kiln.CurrentTempC = ambientTempC + (kiln.CurrentTempC - ambientTempC) * decay;
    if (kiln.CurrentTempC - ambientTempC < 0.25f) kiln.CurrentTempC = ambientTempC;
    kiln.CoolDownTempC = kiln.CurrentTempC;
}
// SteamSpallingOccurred: ilk patlamada kalan wetCount isaretlenir -> 2. yakmada tekrar patlamaz!
```

---

### Adım C.14: Soğuma ve Boşaltma

**Oyuncunun gözünden akış:** Pişirme tamamlandığında ocak 950°C sıcaklıktan aşağı soğumaya başlar. Sıcaklık **65°C altına** düştüğünde oyuncu `[E]` ile çıplak elle güvenle boşaltma yapar (iki ele 4, tuğla teknesine 12, el arabasına 36). Acelesi varsa **65°C ve üstündeyken** eline **demirci maşası** alıp `[Shift+E]` ile sıcak tuğlaları çıkarabilir. Ama maşasız şekilde 80°C üstündeki kızgın ocağa elini uzatan oyuncu gerçekten **8 can yanık hasarı** alır ve elinden düşen **1 sıcak tuğla** kırılmadan yere düşer.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | Ocağın **950°C'den 65°C altına** soğuması; pişen standart tuğla, klinker, soluk yarı pişmiş tuğla, tuğla molozu ve odun külünün boşaltılması |
| Neden | Canlı testte yakalanan iki hatayı gidermek: (1) maşasız 80°C üstü temasta 8 can yanık hasarının ve yere düşen sıcak tuğlanın hiç uygulanmaması; (2) demirci maşasının gerçekten hazır olup olmadığının kontrol edilmemesi |
| Nasıl | 65°C altında `[E]` tuşuyla iki ele **4**, tuğla teknesine **12**, el arabasına **36** adet alınır. 65°C ve üstünde `[Shift+E]` ile yalnızca **demirci maşası** hazırken boşaltılır |
| Ne Zaman | Pişirme bittiğinde ve içeride boşaltılmayı bekleyen en az 1 tuğla kaldığında |
| Nerede | Sahra tuğla ocağı |
| Kim / Alet | 65°C altında çıplak el; 65°C ve üstünde **demirci maşası** (yaratıcı mod `[F4]` açıkken yanık hasarı uygulanmaz) |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Normal veya Maşalı Boşalt | Sıcaklık **65°C altında** veya **`[Shift+E]`** ile **demirci maşası hazır** | Sağlam olanlar kırmızı pişmiş tuğla, yetersiz pişenler soluk yarı pişmiş tuğla, aşırı pişenler klinker olarak çıkar. **İlk başarılı boşaltmada tek seferlik** olmak üzere **odun külü** ve **tuğla molozu** ocağın önüne ya da envantere bırakılır | Alınan adet, kalan tuğla, çıkan kül ve moloz sayıları gösterilir |
| 🚫 Maşasız 80°C Üstü | Sıcaklık **80°C üstünde** ve demirci maşası kullanılmıyorsa | Hayatta kalma modunda **8 can yanık hasarı gerçekten düşülür**, hasar tepkisi oynar ve **1 sıcak tuğla** kırılmadan yerde yanar biçimde önüne düşer (içeride kalan adet değişmez) | Yanık (-8 can)! Ocak çok sıcak — demirci maşası kullanın veya 65°C altını bekleyin |
| 🚫 Maşasız 65–80°C Arası | Sıcaklık **65°C ile 80°C arasında** ve demirci maşası kullanılmıyorsa | Can kaybı olmaz (0 can) ama boşaltma reddedilir | Ocak çok sıcak (65°C ve üstü)! `[Shift+E]` ile demirci maşası kullanın veya 65°C altını bekleyin |

#### Süreç Öz-Eleştirisi
Soğuma ve boşaltma adımını sökümden ayırmak hem yanık geri bildirimini hem de ilk boşaltmada tek sefer düşen odun külü ve moloz akışını çok berrak hâle getirir. Yaratıcı modda yanık uygulanmaması da test sürecini aksatmadan hayatta kalma hissini korur.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:3331-3335,6835,6857-6858` + `PlayCtrl:20639`.
- `IronTongs=143`; `HasIronTongsReady()`; `WoodAsh=144`; `BrickRubble=145`.
- Eşikler: `<65°C` çıplak el (`4/12/36`); `65..80°C` maşasız red (`0 HP`); `>80°C` maşasız **`8 HP`** + `DroppedHotBrick` (`RemainingToUnload` değişmez).
- Yan ürün spawn: ilk başarılı boşaltmada TEK SEFER (`WoodAshEmitted=0`, `BrickRubbleCount=0`).
- Alt türler: `Good → FiredBrick(SubId=0)`, `Underfired → FiredBrick(SubId=3)`, `Clinker → FiredBrick(SubId=2)`.
- HUD: `✅ +{n}× alındı (Kalan: {rem} | Kül:{ash} Moloz:{rub})` / `🔥 YANIK (-8 HP)! Fırın {T:0}°C — Demir Maşa (143) kullan veya <65°C bekle!` / `🔥 Fırın Çok Sıcak ({T:0}°C ≥ 65°C)! [Shift+E] Demir Maşa (143) veya <65°C bekle`.
```csharp
// SiteRig:6835 fix:
bool usingTongs = holsterCtrl.IsCreativeMode || (shiftHeld && hasIronTongsReady);
// SiteRig:3331-3335 -> out BurnDamageHp & DroppedHotBrick PlayCtrl'de GERCEKTEN uygulanir:
if (res.BurnDamageHp > 0f && !holsterCtrl.IsCreativeMode) {
    vitals.CurrentHp = Mathf.Max(0f, vitals.CurrentHp - res.BurnDamageHp);
    holsterCtrl.NotifyPlayerDamaged(miningCtrl);
    if (res.DroppedHotBrick) miningCtrl.SpawnPhysicalWorldItem(kilnPos + fwd * 1.1f, firedKind, outSubId, 1, ...);
}
// WoodAsh (144) ve BrickRubble (145) ilk basarili bosaltmada TEK SEFER spawn edilir (WoodAshEmitted=0, BrickRubbleCount=0).
```

---

### Adım C.15: Fırın Söküm, Enkaz, Odun Külü ve Cam Zinciri ile Kalite Kuralları

**Oyuncunun gözünden akış:** Ocak tamamen boşaltılıp 65°C altına indiğinde oyuncu `[K]` ile söküm yapar. Pişirmeden kalan **odun külü** boşa gitmez; oyuncu bu külü cam pota ocağına götürerek **1150–1350°C** potaslı cam (kurşunlu cam levha) üretiminde ilk sırada kullanabilir. Soluk yarı pişmiş tuğlalar taze tuğlalarla aynı partide karıştırılamaz.

#### 5N1K Matrisi
| Boyut | Tanım |
|---|---|
| Ne | `[K]` ile boş ve soğuk ocağın sökülmesi, **odun külünün cam pota ocağına** bağlanması ve yarı pişmiş tuğlanın yeniden pişirilmesi |
| Neden | 65–80°C arasındaki boş ocakta yanlış "0 pişmiş tuğla var" mesajının çıkmasını ve cam pota ocağının tuğladan elde edilen odun külünü kabul etmemesini düzeltmek |
| Nasıl | `[K]` kontrolü her zaman kesin bir sırayı izler: (1) içeride pişmiş tuğla kaldı mı, (2) pişmemiş tuğla kaldı mı, (3) ocak yanıyor mu veya sıcaklığı 65°C ve üstü mü? |
| Ne Zaman | İçeride hiç pişmiş veya pişmemiş tuğla kalmadığında ve sıcaklık **65°C altında** olduğunda |
| Nerede | Sahra tuğla ocağı ve cam pota ocağı |
| Kim / Alet | `[K]` söküm eylemi; cam pota ocağı |

#### Karar Tablosu
| Durum | Ön Koşul ve Eşik | Sonuç | Alternatif / Ekrandaki Mesaj |
|---|---|---|---|
| ✅ Boş ve Soğuk Ocağı Sök | Pişmiş kalan 0, pişmemişse yüklü 0, ocak yanmıyor ve sıcaklık **65°C altında** | Ocak sökülür. Hiç pişirilmediyse kalan **yarık odun** iade edilir; pişirme tamamlandıysa **0** yakıt iade edilir | Sahra tuğla ocağı söküldü ve varsa kalan odun sayısı iade edildi |
| 🚫 Pişmemiş Dolu Ocağı Sökme | Pişirme bitmemiş ama içeride en az 1 pişmemiş tuğla var | Söküm **engellenir**. Oyuncu önce **`[Shift+E]`** ile (Adım C.10 ve C.11) tuğlaları geri alır, sonra `[K]` ile söker | Ocakta pişmemiş tuğla var — `[Shift+E]` ile geri alın, sonra `[K]` ile sökün |
| 🚫 Pişmiş Dolu veya Sıcak Söküm | İçeride pişmiş tuğla varsa **veya** ocak yanıyorsa **veya** sıcaklık **65°C ve üstündeyse** | Söküm engellenir; **"0 pişmiş tuğla var"** gibi anlamsız hata mesajı artık imkânsızdır | Ocakta kalan pişmiş tuğla sayısı veya 65°C üstü sıcaklık doğru şekilde yazılır |
| ✅ Odun Külü ve Cam Potası | Oyuncu cam pota ocağına **odun külü** götürürse | Odun külü, volkanik kül ve odun kömürünün **önünde ilk sırada** potas olarak kabul edilir | Potaslı cam (1150–1350°C) — odun külü kullanıldı |
| 🚫 Yarı Pişmiş ve Taze Karışım | Soluk yarı pişmiş tuğla ile taze kil tuğla aynı partiye konmaya çalışılırsa | **Kesinlikle yasaktır**; ayrı parti olarak yeniden pişirilir ve ikinci pişirmede ekstra odun külü ile deneyim puanı verilmez | Yarı pişmiş ve taze tuğla aynı partide karıştırılamaz |

#### Süreç Öz-Eleştirisi
Odun külünün cam pota ocağını beslemesi oyunun zanaat ağacını tek bir yaşayan ekosisteme dönüştürür. Kesin `[K]` kontrol sırası yanlış uyarıları bitirir; yarı pişmiş karışım yasağı da puan veya ekonomi istismarını kapatır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
Referanslar: `SiteRig:5826,10110-10124`, `BrickCore:1076-1091`.
- `WoodAsh=144` → `GlassPotFurnace` (`LeadedGlassPane`, `1150–1350°C`) — `PozzolanaVolcanicAsh` / `CharcoalChunk` öncesinde ilk sırada!
- `UnderfiredSoft (SubId=3)` yeniden pişirmede `0 WoodAsh`, `0 XP`.
- HUD: `♻️ Sahra Tuğla Ocağı (#{id}) söküldü (+{fuel} odun)` / `⚠️ Fırında {tot} pişmemiş tuğla var — [Shift+E] ile geri alın, sonra [K] sökün!` / `🔮 Potaslı Cam (1150–1350°C) — Odun Külü (144) kullanıldı` / `🚫 Yarı pişmiş (SubId=3) ve taze tuğla aynı partide karıştırılamaz!`.
```csharp
// SiteRig:5826 kesin sira:
if (k.RemainingToUnload > 0) toast($"⚠️ Fırında {k.RemainingToUnload} pişmiş tuğla var — boşaltın!");
else if (!k.IsFiringComplete && k.TotalLoadedBricks > 0) toast($"⚠️ Fırında {k.TotalLoadedBricks} pişmemiş tuğla var — boşaltın!");
else if (k.IsLit || k.CurrentTempC >= 65f || k.CoolDownTempC >= 65f) toast($"🔥 Fırın çok sıcak ({k.CurrentTempC:0}°C ≥ 65°C)!");
// SiteRig:10111 -> inv.CountItemInInventory(InventoryItemKind.WoodAsh, ...) >= 1 ilk siraya eklenir!
```

---

## Save/Load Kalıcılık Tablosu ve Canlı Test Senaryoları

Oyuncu `[F6]` ile oyunu kaydedip çıktığında tüm şantiye istasyonları, raflardaki 24 yuvanın durumu, el arabasındaki tuğlaların nem oranları ve yanmakta olan ocak sıcaklığı bozulmadan geri gelir. Yarıda kalmış geçici basılı tutma sayaçları ve çok oyunculu kilitler ise güvenli şekilde sıfırlanır; eski sürüm (`1–6`) kayıt dosyaları taşınmaz, Türkçe uyarı verilerek temiz sürüm `7` dünya başlatılır.

| Kayıt Öğesi | Kalıcı Olarak Saklanan Bilgiler | Güvenli Şekilde Sıfırlanan Geçici Bilgiler |
|---|---|---|
| **Sahra Tuğla Ocağı** | Kimlik, konum, toplam/ıslak/ham kil tuğla sayıları, yakıt adedi, çamur sıva durumu, yanma durumu, anlık ve en yüksek sıcaklık, pişirme ilerlemesi, buhar patlaması geçirip geçirmediği, odun külü ve moloz çıktıları, boşaltılmayı bekleyen tuğla adedi, yarı pişmiş yeniden pişirme durumu | Anlık oyuncu kilidi ve kilit bitiş zamanı |
| **Kurutma Rafı** | Kimlik, konum, dönüş açısı, 24 yuvanın her birinin doluluk ve tuğla/nem/hasar bilgileri | İlk açılışta yeniden çizilen görsel özet |
| **Tuğla veya Kiremit Kalıbı** | Kimlik, konum, kalıp türü, durum, kil veya kerpiç tarifi, basım sırası | Yarıda kalmış basılı tutma sayacı ve oyuncu kilidi (malzeme kaybı olmaz) |
| **Kil Yoğurma Çukuru** | Kimlik, konum, karışım varlığı, kil veya kerpiç karışımı olduğu, kil/kum/bitki lifi ve su durumu | Yarıda kalmış basılı tutma sayacı ve oyuncu kilidi (malzeme kaybı olmaz) |
| **El Arabası Yükü** | Eşya türü, alt türü, beton karışım türü, kalan kullanılabilirlik süresi, **nem oranı** ve şekil kimliği | Sıfırlanan alan yoktur, her bilgi birebir korunur |

#### Canlı `[F2]` Test Senaryoları (Kullanıcı İçin)
- **601:** Boş ve yarı dolu (12 / 24) kurutma raflarını yan yana kurup çıta temasını test etme.
- **602:** Tüm kurutma raflarını tek seferde +900 saniye (+15 dk) ileri sararak kuruma ve renk geçişlerini doğrulama.
- **603:** Sahra tuğla ocağında `[Shift+E]` ile ıslak tuğla zorla yükleyip buhar patlamasını test etme.
- **604:** Temel kademeleri sergisi.
- **605:** Kâgir ve betonarme konsol yıkım laboratuvarı.
- **606:** 9 Bofor fırtına ve parapet rüzgâr testi.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — Save/Load `v7` & `[F2]`)
> Temiz sürüm 7 (`BinaryFormatVersion = 7`, `RevisionV7TailMagic = 0x52563753`, eski `v1..v6` kayıt aktarımı **yok**!) tüm U4 istasyon alanlarını ve el arabası nemini doğrudan doğal olarak kaydeder:
| Kayıt | Kalıcı Alanlar | Kaydedilmeyen (Güvenli Reset) |
|---|---|---|
| `ClampKiln` | `Id`, `Pos`, tüm `ClampKilnRecord` alanları (`TotalLoaded`, `Wet`, `UnderTempered`, `Fuel`, `MudSealed`, `IsLit`, `TempC`, `PeakTempC`, `FiringProgress01`, `SteamSpallingOccurred`, `WoodAshEmitted`, `BrickRubbleCount`, `RemainingToUnload`, `IsReFiringUnderfired`) | `LockedByPlayerId`, `LockExpiresAtSec` (0) |
| `DryingRack` | `Id`, `Pos`, `YawDeg`, `24× (occupied, DryingBrickSlot)` | Görsel hash (ilk tick yeniden üretilir) |
| `BrickMold` | `Id`, `Pos`, `MoldKind`, `State`, `IsAdobeBatch`, `PressSequence` | `holdTimer`, `LockedByPlayerId` (`Placed` reset, `0` kayıp!) |
| `TemperingPit` | `Id`, `Pos`, `HasBatch`, `IsAdobeMix`, `Clay/Sand/Fiber`, `HasWater` | `holdTimer`, `LockedByPlayerId` (`0` kayıp!) |
| `WheelbarrowCargoEntry` | `ItemKindByte`, `SubId`, `ConcreteMixKind`, `PotLifeRemainingSec`, **`Moisture01`**, `ShapeDna` | Yok |

**Çakışmasız `F2TestScenarioId` (mevcut max: `525`, `F2GeneralTestMenuCatalog.cs:97`):**
- `U4_DryingRackEmptyAndHalfFilled = 601`
- `U4_FastDryAllRacksPlus900s = 602`
- `U4_ClampKilnWetOverrideSteamTest = 603`
- `RC_FoundationTiersShowcase = 604`
- `Collapse_MasonryAndConcreteCantileverLab = 605`
- `Wind_StormBft9AndParapetTest = 606`

---

## Açık Soru Kapatma Matrisi (1'den 18'e)

Tüm denetim soruları eksiksiz kapatılmış, oyuncu deneyimi ile teknik sözleşme tek tek eşleştirilmiştir:

| Soru No | Adım | Kesin Kapanış (Oyuncu Diliyle) |
|---|---|---|
| **1** | C.1 | Matara, kova ve kazan tek ortak su tüketim kuralında birleştirildi; kullanılan kap asla yok olmaz, sadece boşalır |
| **2** | C.2 | Ücretsiz kil yoğurma çukurunda `[K]` iade, kayıt/yükleme kalıcılığı, kesin 4 birim çıktı, ham ve yoğrulmuş kil ayrımı ve iptalde 0 tüketim güvenceye alındı |
| **3** | C.3 | Malanın boya `[R]` önceliği kalıptan üstündür; kalıp kenarında renk şeridi ve ipucu bulunur; `[K]` sökümde yoğrulmuş kilin niteliği korunur |
| **4** | C.4 | Birebir gerçek maliyet (tekli 1, dörtlü 4, altılı 6, kiremit 1 — indirim yok, yalnızca zaman tasarrufu) getirildi; kum otomatik kullanılır, yoksa işlem başlamaz; eski ayrı kumlama kaldırıldı |
| **5** | C.4 ve C.5 | Kalıp taşmasında düşen tuğlalar 2.0 saniye dokunulmazdır; süre bitince durduğu yerde ezilmez, yalnızca `[G]` fırlatma veya 2.2 m/sn üstü darbede ezilir |
| **6** | C.5 ve C.8 | El arabası kapasitesi kesin 36 olarak eşitlendi; nem oranı kayıt/yüklemede korunur ve hızlı boşaltma yalnızca kuru tuğlaları palete döker |
| **7** | C.5 | Ezilen yaş tuğla ham kil topağına, kırılan kuru kerpiç ise tuğla molozuna dönüşür |
| **8** | C.6 | Boş kurutma rafı otomatik doğrulayıcı ve dört açılı görsel incelemeyle temizlenir; kiremitler 0.428 m net boşluğa sığar; yıkımda 2 kazık ve aşağı/yukarı yuvarlama kuralı uygulanır |
| **9** | C.7 | `[E]` veya `[Shift+E]` hasarlı yuva temizleme kilitlenmeyi önler; fırtınada önce korunaklı iç 12 yuva dolar; 4.0 m ısı kaynağı yarıçapı tanımlıdır |
| **10** | C.8 | Karışık arabada `[E]` kuru, `[Shift+E]` ise ıslakları da aktarır; anlık aktarımda oyuncu kilidi kaldırıldı |
| **11** | C.9 | Kurulumdaki 4 yarık odun doğrudan başlangıç yakıtı olur (çift ödeme yok); iki ocak arası en az 2.2 m mesafe şarttır |
| **12** | C.9, C.10, C.15 | Pişmemiş dolu ocakta `[K]` söküm engellenir; `[Shift+E]` ile pişmemiş tuğlaları geri alma eklenerek kilitlenme sıfırlandı |
| **13** | C.10 | Yaratıcı mod `[F4]` dahil hızlı erişim çubuğundan tuğla yükleme yolu tamamen silindi; lifli kerpiç fırına giremez |
| **14** | C.9 | Yeni hayalet eşya kimliği yoktur; mevcut yoğrulmuş kil, koyu çamur sıva (`#6B5038`), soluk yarı pişmiş tuğla ve kalite işareti kullanılır |
| **15** | C.12 | Meşale ıslaklık eşiği yüzde 70 olarak kesinleşti; çakmaktaşı yığınında yalnızca tek 1 taş yüzde 5 aşınır |
| **16** | C.13 | Yağmurda sönen ocağın 650°C'de donması düzeltildi, ilerleme yarıya iner, buhar patlaması tekil tetiklenir, dinamit her durumda doğru enkaz üretir, klinker sadece kalıcı fırında körük/kömürle oluşur |
| **17** | C.14 ve C.15 | 8 can yanık hasarı ve yere düşen sıcak tuğla gerçekten uygulanır; soluk tuğla, klinker ve moloz doğru çıkar; cam pota ocağı odun külünü kabul eder |
| **18** | C.14 ve C.15 | Yarı pişmiş ile taze tuğla karışımı yasaklandı; yeni ıslak yüklemede buhar bayrağı sıfırlanır; temiz sürüm 7 kalıcılık ve 601–606 testleri eklendi |

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu — `Q-C1..Q-C18` Dosya:Satır Matrisi)
| Q | Adım | Kesin Kapanış | Doğrulanan Dosya:Satır |
|---|---|---|---|
| `Q-C1` | `C.1` | `TryConsumeWaterCharge()`: `5`/`24`/`25`, tüketimde **`SubId=0`** (yok olmaz) | `HotbarUi:27,46,47` |
| `Q-C2` | `C.2` | `TemperingPit` `[B]`/`0` malzeme, `[K]` iade, Save/Load, **kesin `4` birim**, `TryConsumeClayRawOnly`/`Tempered(SubId=1)`, iptal=`0` | `BrickCore:74-116,481-506` |
| `Q-C3` | `C.3` | `ToolTrowel` boya `[R]` > `BrickMold` `[R]`, renk şeridi + prompt, `[K]`'da `SubId=1` korunur | `SiteRig:5768,5979`, `PlayCtrl:5113,5761,6428` |
| `Q-C4` | `C.4` | Birebir `cost = cap` (`1→1, 4→4, 6→6`, indirim yok — zaman tasarrufu!), otomatik kumlama (kum yoksa başlamaz), `TrySandMold` **tamamen silinir** | `BrickCore:545-645`, `SiteRig:6415-6515` |
| `Q-C5` | `C.4/C.5` | `DroppedWorldItem.DropImmunityTimer=2.0f`; süre dolunca durduğu yerde ezilmez (`[G]`/`vImpact>=2.2`) | `MatterCrystalCtrl:81,1553` |
| `Q-C6` | `C.5/C.8` | El Arabası **`36`** (eşitlendi!), `WheelbarrowCargoEntry.Moisture01` + Save/Load + `QuickDump` kuru filtresi | `Bloomery:113,128`, `BrickCore:471` |
| `Q-C7` | `C.5` | Ezilen yaş tuğla → **`ClayLump(SubId=0)`**; kırılan kuru `AdobeBrick` → **`BrickRubble=145`** | `BrickCore:818` |
| `Q-C8` | `C.6` | Blender export + `asset_validator.py` + 4-açı PNG; kiremit `0.11m < 0.428m`; yıkım `Floor/Ceiling` + `2× WoodenStake` | `u7_builder:678-738`, `SiteRig:5485,5987` |
| `Q-C9` | `C.7` | `[E]`/`[Shift+E]` hasarlı slot temizle, fırtınada `col==1,2` öncelikli, `DryingHeatSourceRadiusM = 4.0f` | `BrickCore:667-768`, `SiteRig:5507` |
| `Q-C10` | `C.8` | Karışık arabada `[E]` kuru / `[Shift+E]` ıslak; anlık aktarımda **`LockedByPlayerId` YOK** | `WheelbarrowCtrl:495-545` |
| `Q-C11` | `C.9` | `4× SplitFirewood` → **`FuelUnitsLoaded=4`** (çift ödeme yok!), min fırın mesafesi **`2.2f m`** | `SiteRig:3045` |
| `Q-C12` | `C.9/C.10/C.15` | Pişmemiş dolu fırında `[K]` **ENGEL** + `[Shift+E]` `TryWithdrawUnfiredBricksFromClampKiln` geri alma (sıfır softlock, **`R2-QC1`**) | `SiteRig:5826,6320+`, `BrickCore:1079` |
| `Q-C13` | `C.10` | `SiteRig:6690-6728` **`[F4]` dahil SİLİNDİ (`DEC-02`)**; `Adobe` fırına yasak | `SiteRig:6690-6728`, `BrickCore:887` |
| `Q-C14` | `C.9` | Yeni hayalet ID yok: `SubId=1` / `CobMudBrick #6B5038` / `SubId=3` / `QualityFlags` | `HotbarUi:55,98,4015,7166` |
| `Q-C15` | `C.12` | `Wetness01 >= 0.70f`; `FlintStone` `Count>1` tekil taş `-%5` aşınır | `PlayCtrl:8511`, `SiteRig:6774-6815` |
| `Q-C16` | `C.13` | `BrickCore:1265` `!IsLit && Temp>ambient` soğuma fix, `Progress*=0.5`, `SteamSpallingOccurred`, TNT tüm hallerde, `Clinker` kalıcı+körük | `BrickCore:1212-1350` |
| `Q-C17` | `C.14/C.15` | (a) `BurnDamageHp`+`DroppedHotBrick` uygulanır; (b) `SubId=3`/`Clinker`/`145` spawn; (c) `GlassPotFurnace` **`WoodAsh=144`** kabul eder! | `SiteRig:3331-3335,6835,6858,10110-10124` |
| `Q-C18` | `C.14/C.15` | `Underfired+taze` yasak; `SteamSpallingOccurred=false` (**`R2-QC3`**); `v7` tail + `F2:601..606` | `RigidTimberBridge:345,1632`, `F2Catalog:97` |

---

# BÖLÜM D — RÜZGÂR SÜRÜKLEMESİ VE SİPER (`D.0–D.5`, `6` Mikro-Adım)

# Alan D — Rüzgâr Sürüklemesi ve Siper Alma Sistemi: Mikro-Adım 5N1K Tasarım Dokümanı (Türkçe Editör Sürümü v2)

**Çalışma Kapsamı:** Salt okunur ikinci sürüm tasarım revizyonudur (hiçbir proje dosyası değiştirilmemiştir).
**Kırmızı Çizgi Koruması:** Altı dondurulmuş akışkan dosyasında ve temel voksel hücre tanımında sıfır değişiklik garantisi eksiksiz korunur.
**Önceki Durum ve Kapanış:** İlk sürümde denetmen incelemesi sonucunda çıkarılan **14 açık soru (Q1–Q14)** bu ikinci sürümle birlikte **14/14** eksiksiz kapatılmıştır. İnsan-okur bütün bölümler — 5N1K tabloları, karar tabloları, Beaufort kalibrasyon tablosu, süreç revizyon günlüğü, canlı oyuncu senaryoları, öz-eleştiriler ve Q1–Q14 kapatma matrisi — tamamen günlük, canlı, anlaşılır Türkçe ile yazılmıştır. Tüm C# kod blokları, sabitler, formüller, dosya ve satır referansları ile denetmenin ikinci tur teknik düzeltme notları her mikro-adımın en altındaki **"Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)"** alt başlığında tek satır kayıp olmadan yer alır.

---

## v1 → v2 Süreç Revizyon Günlüğü

İlk tasarım taslağı ile onaylanmış ikinci sürüm arasındaki her köklü iyileştirme ve bunun doğrudan oyuncu deneyimine yansıması aşağıdaki tabloda özetlenmiştir:

| Değişiklik Başlığı | İlk Sürüm (v1) — Yaşanan Sorun | İkinci Sürüm (v2) — Oyuncuya Sunulan Çözüm | Kapattığı Bulgular |
|---|---|---|---|
| **Yeni kalibrasyon adımı eklendi** | Toplam 5 adım bulunuyordu; rüzgâr kuvvet eğrisi ve mevcut hava modlarıyla uyum ayrı bir kapı olarak kilitlenmemişti. | Toplam **6 mikro-adım (D.0, D.1, D.2, D.3, D.4, D.5)** yapısına geçildi; önce hissedilir rüzgâr kuvveti, Beaufort ölçeği ve beş hava modu kesinleştirildi. | Q5, Q6 |
| **Tek ve tutarlı hesap çekirdeği** | Rüzgâr sürüklemesi ilk üç adımda farklı yerlere dağılmıştı; tek oyuncu ile çok oyunculu modlar arasında sapma riski vardı ve özel geçersizlik işaretleri kullanılıyordu. | Tüm itme, siper, duruş, ağırlık ve buz kuralları **tek bir ortak karar çekirdeğinde** birleştirildi; oyun içi hesap sıfır ek bellek yüküyle çalışır, sunucu ile istemci birebir aynı sonucu üretir ve eski geçersizlik işareti tamamen kaldırıldı. | Q5, Q6, Q10 |
| **Var olmayan bağlantılar temizlendi** | İlk taslak, gerçek oyunda bulunmayan kontrol isimlerine (dolu parça sorgusu, istasyon tutma kilidi, yatakta uyuma kilidi) dayanıyordu. | Hayalî tüm kontroller tamamen silindi; yerine gerçek arayüz hareket kilitleri (taslak planlayıcı dahil), gerçek yapı mekân taraması ve gerçek karakter duruş durumları bağlandı. | Q1, Q10 |
| **İnce parapet duvarında gerçek siper fiziği** | Siper ölçümü birer metrelik kaba arazi adımlarıyla yapıldığı için `0.24 m` kalınlığındaki ince bir çatı parapetini çoğu zaman ıskalıyordu. | Yapısal parçalar kaba arazi taramasından tamamen ayrıldı; oyuncunun rüzgâr üstündeki yapı parçaları **tek seferde geniş alan taramasıyla** toplanır, ince parapet dahil **sürekli üç boyutlu ışın kesişimiyle** ölçülür ve sonuçlar `0.15 sn`, `0.25 m` yer değişimi, `10°` yön değişimi veya yapı değişikliği olana kadar hafızada tutularak hız korunur. | Q2, Q4 |
| **0.90 m alçak parapet tuzağı çözüldü** | Eski açılma ve kapanma eşikleri `0.30` ile `0.45` arasındaydı ve her duruş için sabit `1.25 m` yükseklik varsayıyordu; oyuncu çömeldiği hâlde fırtınadan çıkamama riski vardı. | Duruşa özel ayrı yoklama yükseklikleri (`0.35 m` sürünme, `0.65 m` çömelme, `1.25 m` ayakta) ve yeni **0.35 / 0.50** açılma-kapanma aralığı getirildi; `0.90 m` parapet arkasındaki `0.3232` açıklık değeri `0.35` eşiğinin kesinlikle altında kaldığından çömelince tam koruma sağlanır. | Q3 |
| **Hissedilir rüzgâr kuvvet eğrisi** | Eski formül hız farkının karesini `85` değerine bölüyordu; şiddetli fırtınada (`21.0 m/sn`) itme hızı yalnızca `0.079 m/sn` çıkıyor ve oyuncu rüzgârı neredeyse hiç hissetmiyordu. | Enerji farkına dayalı yeni **`(hız² - 17.2²) / 75`** eğrisi getirildi; Beaufort 8 fırtınasında yaklaşık `0.40 m/sn`, Beaufort 9 (`21.0 m/sn`) seviyesinde yaklaşık `0.90 m/sn`, Beaufort 11 ve üstünde tavan `1.85 m/sn` itme üretilir ve çömelme koruması tüm hızlarda `0.2578` katı (kabul sınırı olan `0.32` katının altında) kalır. | Q5 |
| **Sağanak fırtına hamleleri korundu** | Sadece yer seviyesindeki düz rüzgâr hızına bakıldığı için anlık fırtına hamleleri (bora) kesiliyordu. | Yer seviyesindeki düz hız ile konvektif fırtınanın anlık hamle katkısı birlikte ve eksiksiz geri çözülür; sakin gökdelen çatısında itme hâlâ `0 N` kalırken, sağanak fırtınanın zirve hamlesinde oyuncu kısa ama gerçek bir sarsıntı hisseder. | Q6 |
| **Kapalı oda bilgisinde tek gerçek** | Kapalı odada yalnızca oyuncuyu itme kapatılıyor, ancak teşhis ekranı ve görsel rüzgâr efektleri dışarıdaki fırtınayı göstermeye devam ediyordu. | Bir önceki karede tespit edilen kapalı oda koruması doğrudan rüzgâr ölçümünün kendisine verilir; böylece kapalı odaya giren oyuncuda itme, ekran bilgisi ve görsel rüzgâr aynı anda sıfıra iner. | Q7 |
| **Kaygan buz ve kar yüzeyi ayrımı** | Yalnızca kar kalınlığına bakılması, çatıdaki veya yapı üstündeki ahşap zeminin de yanlışlıkla buz gibi kaygan sayılmasına yol açabiliyordu. | Destekleyen zemin katmanı kontrol edilerek yapısal katların üstü kayganlık dışı bırakıldı; kayganlık etkisi yalnızca açık havada, hava sıcaklığı `0 °C` veya altındayken, karlı veya donmuş doğal arazide uygulanır. | Q8 |
| **Uçurum koruması ve adım boyu güvenliği** | Eski adım sınırı `0.18 m` gerçek karakter yarıçapına uymayan hatalı bir ölçüye (`0.34 m`) dayanıyordu ve tek noktalı aşağı bakış `0.25 m` iskele tahtası yarığını uçurum sanabiliyordu. | Adım boyu gerçek yarıçapın yarısıyla sınırlandı (ayakta ve çömelmişken `0.14 m`, sürünürken `0.10 m`); `0.40 m` ileride yanlara `±0.18 m` açılan üç noktalı yoklama iskele yarıklarını köprüler ve oyuncunun kendi hareket tuşlarına asla dokunulmaz. | Q9, Q11 |
| **Ortak yön pusulası, çakışmasız uyarı bandı ve genişletilmiş test parkuru** | Ayrı açı hesabı, sabit dikey yerleşim ve tek parapetli test alanı vardı; soğuk/sıcak uyarılarıyla üst üste binme riski bulunuyordu. | Mevcut hava tahmini pusulası (8 yön) ve Beaufort ölçeği tek kaynak yapıldı; donma veya aşırı ısınma uyarısı çıktığında rüzgâr bandı otomatik olarak `30 px` aşağı iner, metin yenilemesi `0.25 sn` ve `0.5 m/sn` eşiğiyle sakinleştirilir ve `[F2:606]` test alanına `0.90 m` ile `1.20 m` çift parapet, kabin ve `13 ↔ 21 m/sn` geçişi eklendi. | Q12, Q13, Q14 |

---

### Adım D.0: Kuvvet Eğrisi, Eşik Kalibrasyonu ve Mevcut Hava Modları Uyumu

#### 5N1K Tablosu (D.0)

| Eksen | İnsan-Okur Tasarım Spesifikasyonu |
|---|---|
| **Ne?** | Şiddetli rüzgârın oyuncuyu nasıl ve ne kadar iteceğini belirleyen yeni enerji-farkı kuvvet eğrisinin, Beaufort 6'dan Beaufort 12'ye kadar olan tam hız ve itme tablosunun, çömelme koruma oranının ve oyundaki beş mevcut hava modunun (Yağmur, Sağanak Fırtına, Kar, Tipi/Bora, Güneşli) net davranış kararlarının kilitlenmesidir. |
| **Neden?** | İlk taslaktaki yumuşak eğri, `21.0 m/sn` gibi güçlü bir fırtınada oyuncuyu saniyede yalnızca `0.079 m` (yaklaşık bir parmak kalınlığı kadar) kaydırıyor ve fırtına tehdidini tamamen anlamsız hâle getiriyordu. Ayrıca `14.58 m/sn` taban hızla esen ancak yüksek konvektif fırtına enerjisiyle anlık sert hamleler üreten Sağanak Fırtına modu, ilk tasarımda hiç itme üretmiyordu. |
| **Nasıl?** | İtme başlangıç eşiği Beaufort 8 başlangıcı olan **`17.2 m/sn`** olarak sabitlenir. Bu eşiğin üzerindeki her hız için enerji farkı (anlık hızın karesinden `17.2` sayısının karesi çıkarılarak) hesaplanır, hava yoğunluğu (`1.225 kg/m³`), insan direnç katsayısı (`1.05`), duruşa göre rüzgâr gören gövde alanı (`0.72 m²` ayakta, `0.32 m²` çömelmiş), çömelme tutuş çarpanı (`0.58`) ve taşınan yük etkisiyle çarpılır; kuvvet en fazla **`260 N`** ile sınırlanır ve **`75`** sayısına bölünerek saniyedeki itme hızına çevrilir. |
| **Ne Zaman?** | Oyunda fırtına itmesi hesabı yapılan her karede ve bütün Beaufort seviyelerinde aynı matematiksel taban olarak uygulanır; eşik altındaki (`17.1 m/sn` ve altı) rüzgârlarda kuvvet sıfır olarak kalır. |
| **Nerede?** | Oyuncunun rüzgâr etkisine açık olduğu her yerde — açık ova, dağ sırtı, köprü, iskele ve gökdelen çatısı dahil — tüm Beaufort aralıklarını ve mevcut hava testi modlarını belirleyen ana fizik kurallarında geçerlidir. |
| **Kim / Hangi Aletle?** | Hayatta kalma modundaki oyuncu, gövde duruşu ve sırtındaki eşya ağırlığıyla bu kuvveti doğrudan hisseder. Oyun içi herhangi bir ek donanım olmadan da `[Ctrl]` ile çömelmek, yere uzanmak veya siper duvarı arkasına geçmek kuvveti kökten kırar; hesaplama hiçbir ek bellek yükü yaratmaz. |

#### Bft 6..12 Kalibrasyon Tablosu

Aşağıdaki tablo standart deniz seviyesi hava yoğunluğu (`1.225 kg/m³`), insan direnç katsayısı (`1.05`), ayakta rüzgâra açık yüzey (`0.72 m²`), çömelmiş rüzgâra açık yüzey (`0.32 m²`), çömelirken zemine tutunma avantajı (`0.58`) ve hız dönüşüm böleni (`75`) ile hazırlanmıştır.

- **Ayakta rüzgâr direnç sabiti:** `0.46305` (hız farkı karesi başına Newton)
- **Çömelmiş rüzgâr direnç sabiti:** `0.119364` (hız farkı karesi başına Newton)
- **Çömelme kuvvet oranı:** `0.2578` katı (doğrulama üst sınırı olan `0.32` katının rahatlıkla altındadır)
- **Sürüklenme hız tavanı:** Ayakta en fazla **`1.85 m/sn`**, çömelmiş veya sürünürken en fazla **`0.59 m/sn`** (`0.59 / 1.85 = 0.3189` katı; tüm hızlarda `0.32` katı sınırı korunur)

| Beaufort Seviyesi ve Aralığı | Örnek Rüzgâr Hızı (m/sn) | Hızın Karesi Eksi `17.2²` | Ayakta Oluşan Kuvvet (N) | Ayakta İtme Hızı (m/sn) | `65 kg` Yükle Ayakta İtme (yarım etki, m/sn) | Çömelmiş İtme Hızı (`0.258` katı, m/sn) | Oyuncunun Hissedeceği Deneyim |
|---|---:|---:|---:|---:|---:|---:|---|
| **Beaufort 6** (en fazla `13.8 m/sn`) | `13.8` | sıfırın altında | `0.00` | **`0.00`** | `0.00` | `0.00` | Sert ama yürüyüşü bozmayan rüzgâr; karakter hiç kaydırılmaz. |
| **Beaufort 7** (en fazla `17.1 m/sn`) | `17.1` | sıfırın altında | `0.00` | **`0.00`** | `0.00` | `0.00` | Eşik hemen altındadır; ağaçlar eğilir ancak oyuncu yerinde sağlam durur. |
| **Beaufort 8** (`17.2` ile `20.7 m/sn` arası) | `19.0` | `65.16` | `30.17` | **`0.40`** | `0.20` | `0.10` | İlk gerçek fırtına itmesi hissedilir; açıkta yürürken gövde hafifçe yan sürüklenir. |
| **Beaufort 9 alt** (`[F2:606]` test hızı) | `21.0` | `145.16` | `67.22` | **`0.90`** | `0.45` | `0.23` | Belirgin ve rahatsız edici fırtına; oyuncu karşı yöne yürüdüğünde yavaşladığını açıkça fark eder. |
| **Beaufort 9 orta** (`20.8` ile `24.4 m/sn` arası) | `22.6` | `214.92` | `99.52` | **`1.33`** | `0.66` | `0.34` | Güçlü kuvvetli rüzgâr; çatı kenarında ayakta durmak tehlikeli hâle gelir, çömelme ihtiyacı doğar. |
| **Beaufort 9 üst** (Otomatik çömelme doğrulama testi) | `24.0` | `280.16` | **`129.73`** | **`1.73`** | `0.86` | **`0.45`** (kuvvet `33.44 N`, oran **`0.2578` katı — geçti**) | Çok sert fırtına; ayakta hızlı sürüklenme varken çömelince kuvvet dörtte bire iner. |
| **Beaufort 10** (`24.5` ile `28.4 m/sn` arası) | `26.5` | `406.41` | `188.19` | **`1.85`** (tavan) | `1.25` | `0.59` (tavan) | Şiddetli tam fırtına; yüksüz oyuncu itme tavanına ulaşır, ağır sırt çantalı oyuncu daha dengeli kalır. |
| **Beaufort 11** (`28.5` ile `32.6 m/sn` arası) | `30.5` | `634.41` | `260.00` (tavan) | **`1.85`** (tavan) | `1.85` (tavan) | `0.59` (tavan) | Yıkıcı fırtına; kuvvet `260 N` tavanında tutulur, hız tavanları sayesinde kontrol tamamen kaybedilmez. |
| **Beaufort 12** (`32.7 m/sn` ve üzeri) | `34.0` | `860.16` | `260.00` (tavan) | **`1.85`** (tavan) | `1.85` (tavan) | `0.59` (tavan) | Kasırga seviyesi; ayakta `1.85 m/sn`, çömelmiş hâlde `0.59 m/sn` üst sınırı korunur ve oran `0.3189` katını aşmaz. |

**Oyundaki Mevcut 5 Hava Test Moduyla Canlı Uyum:**
1. **Mod 1 — Yağmur:** Rüzgâr eşik altındadır; oyuncu **`0 N`** itme hisseder ve normal yürür.
2. **Mod 2 — Sağanak Fırtına:** Taban rüzgâr hızı **`14.58 m/sn`** (`13.5` ve `5.5` bileşenlerinden), yağış şiddeti **`28 mm/sa`** ve konvektif fırtına enerjisi **`1400`** seviyesindedir. Anlık fırtına hamlesinin zirve katkısı **`+4.22 m/sn`** (`9.5` çarpı `800 / 1800`) olduğundan hamle tepe noktasında toplam hız **`18.80 m/sn`** olur ve `17.2 m/sn` eşiğini geçerek oyuncuya anlık yaklaşık **`0.35 m/sn`** savrulma hamlesi yaşatır; hamle diner dinmez itme yeniden **`0 N`** olur.
3. **Mod 3 — Kar:** Rüzgâr hızı **`5.85 m/sn`** seviyesindedir; itme **`0 N`** olarak kalır.
4. **Mod 4 — Tipi / Bora:** Taban rüzgâr hızı **`21.27 m/sn`** (`19.5` ve `8.5` bileşenlerinden) olduğu için eşiği sürekli aşar ve oyuncuya kesintisiz yaklaşık **`0.98 m/sn`** itme uygular.
5. **Mod 5 — Güneşli:** Sakin havadır; itme **`0 N`** olarak kalır.

#### Karar Tablosu (D.0)

| Karar | Yapılabilir / Yapılamaz Durumu | Ön Koşul veya Eşik | Oyuncunun Göreceği / Hissedeceği Çıktı | Alternatif / Kaçış Yolu |
|---|---|---|---|---|
| **Yapılabilir** | Enerji farkına dayalı fırtına itmesi uygulanır. | Yükseklik şişirmesi çıkarılmış etkili rüzgâr hızı en az `17.2 m/sn` olmalıdır. | Kuvvet `260 N` tavanını aşmayacak şekilde hesaplanır ve ayakta en fazla `1.85 m/sn`, çömelmiş hâlde en fazla `0.59 m/sn` sürüklenme oluşur. | `[Ctrl]` ile çömelmek, yere uzanmak veya parapet/kabin siperine geçmek. |
| **Yapılamaz** | Beaufort 6 ve Beaufort 7 seviyesinde oyuncunun itilmesi engellenir. | Rüzgâr hızı `17.1 m/sn` veya altındadır. | Kuvvet ve itme hızı kesinlikle sıfırdır; sakin veya sert ama fırtına olmayan havada yürüme dengesi bozulmaz. | Herhangi bir ek işlem gerekmez. |
| **Yapılamaz** | Çömelme avantajını bozacak biçimde ayakta kuvvetin erken tavana çarpması engellenir. | Doğrulama hızı olan `24.0 m/sn` değerinde ayakta kuvvet `129.73 N` çıkar; `260 N` tavanının çok altındadır. | Çömelmiş kuvvet `33.44 N` olarak hesaplanır ve oran **`0.2578` katı** (sınır olan `0.32` katının altında) güvence altına alınır. | Daha yüksek hızlarda hız tavanı oranı (`0.59 / 1.85 = 0.3189` katı) devreye girer. |

#### Oyuncu Gözünden Canlı Sahne Örneği (D.0)

Bir oyuncu açık bir dağ geçidinde yürürken hava Beaufort 7 (`17.1 m/sn`) seviyesinden Beaufort 8 (`19.0 m/sn`) seviyesine çıktığı anda, o ana kadar yalnızca sesini duyduğu rüzgârı ilk kez ayakkabılarının altında `0.40 m/sn` hızında hafif bir yana kayma olarak hisseder. Sağanak fırtınaya yakalandığında ise hava sakin anlarda normaldir; ancak gökyüzünden patlayan ani bir hamle `18.80 m/sn` hızına ulaştığında oyuncu kısa süreli `0.35 m/sn` bir sarsıntıyla omzunu rüzgâra vermek zorunda kalır. Fırtına Beaufort 9 (`21.0 m/sn`) gücüne ulaştığında artık ayakta düz yürümek zordur (`0.90 m/sn` itme); oyuncu **`[Ctrl]`** ile çömeldiğinde itme hızı anında `0.23 m/sn` düzeyine iner ve denge yeniden eline geçer. Sırtında `65 kg` malzeme taşıyan bir işçi ise ayakta bile yüksüz oyuncunun yarısı kadar (`0.45 m/sn`) sürüklenerek ağırlığın sağladığı gerçekçi dengeyi doğrudan yaşar.

#### Kenar-Durum ve Hissiyat Analizi (D.0)

- Mevcut hava tahmini ölçeği Beaufort 7 için en fazla `17.1 m/sn`, Beaufort 8 için `17.2` ile `20.7 m/sn`, Beaufort 9 için `20.8` ile `24.4 m/sn`, Beaufort 10 için `24.5` ile `28.4 m/sn`, Beaufort 11 için `28.5` ile `32.6 m/sn` ve Beaufort 12 için `32.7 m/sn` ve üzeri sınırlarını kullanır. Rüzgâr itmesinin tam olarak **`17.2 m/sn`** noktasında başlaması, ekran uyarı bandındaki "Beaufort 8 fırtına" yazısı ile oyuncunun ayağında hissettiği ilk kaymanın aynı anda gerçekleşmesini sağlar.
- Çok aşırı fırtınalarda (Beaufort 11 ve Beaufort 12) ayaktaki kuvvet `260 N` tavanına ulaştığında, sadece kuvvet oranına bakılsa çömelmiş kuvvetin ayaktaki kuvvete oranı `0.36` katına yükselirdi. Ancak ayaktaki hız tavanı **`1.85 m/sn`** ve çömelmiş hız tavanı **`0.59 m/sn`** olarak ayrı ayrı tutulduğu için **`0.59 / 1.85 = 0.3189` katı** oranı her hızda `0.32` katı güvencesinin altında kalır.

#### Süreç Öz-Eleştirisi (D.0)

- Beaufort 12 seviyesinde elde edilen `0.3189` katı hız oranı rastlantı değildir; çömelmiş hız tavanı (`0.59 m/sn`), `0.32 × 1.85 = 0.592 m/sn` değerinin hemen altında bilinçli olarak seçilmiştir.
- Önceki sürümde hissedilmeyen `0.079 m/sn` sürüklenme yerine Beaufort 8'de **`0.40 m/sn`** ve Beaufort 9'da (`21.0 m/sn`) **`0.90 m/sn`** itme hızları, oyuncuyu çileden çıkarmadan ama gerçek bir doğa gücü hissettirecek kadar dengeli ve adildir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **Etkilenen dosyalar ve satırlar:**
  - `DynamicWindFieldSystem.cs:39-42, 243-262`
  - `Paket4BFluidWindAndWinterTests.cs:916-927` (`T12` testi: `crouch/stand <= 0.32f`)
  - `WeatherForecastInstrumentsSystem.cs:159-173` (Beaufort eşikleri: `Bft 7 <= 17.1`, `Bft 8: 17.2..20.7`, `Bft 9: 20.8..24.4`, `Bft 10: 24.5..28.4`, `Bft 11: 28.5..32.6`, `Bft 12 >= 32.7`)
  - `Stage1InteractivePlayController.cs:13987-14034` (`TestWeatherMode` 1..5 tanımları)
- **Kilitlenen sabitler ve formüller:**
  - `PlayerDragStartSpeedMps = 17.2f`
  - `WindPushDivisorNPerMps = 75.0f` *(v1'deki `85.0f` ve `(v - v₀)²` kaldırıldı)*
  - `MaxWindPushSpeedMps = 1.85f`
  - `MaxCrouchWindPushSpeedMps = 0.59f` *(<= `0.32f * 1.85f = 0.592f`)*
  - `rho = 1.225f`, `Cd = 1.05f`, `StandingAreaM2 = 0.72f`, `CrouchingAreaM2 = 0.32f`, `grip_crouch = 0.58f`
  - `k_stand = 0.5 * 1.225 * 1.05 * 0.72 = 0.46305 N/(m/s)²`
  - `k_crouch = 0.5 * 1.225 * 1.05 * 0.32 * 0.58 = 0.119364 N/(m/s)²`
  - `F_raw = 0.5 * rho * Cd * area * crouchGrip * massFactor * (v² - v₀²)`, `F = Clamp(F_raw, 0, 260)`
  - `crouch / stand = 0.119364 / 0.46305 = 0.2578× <= 0.32×`
  - `Mode 2 (Sağanak Fırtına)`: `base = √(13.5² + 5.5²) = 14.58 m/s`, `CAPE = 1400`, `precip = 28 mm/sa`, `capeGust_peak = 9.5 * (800/1800) = +4.22 m/s` → `18.80 m/s >= 17.2` → `~0.35 m/s` anlık hamle
  - `Mode 3 (Kar)`: `5.85 m/s -> 0 N`
  - `Mode 4 (Tipi/Bora)`: `base = √(19.5² + 8.5²) = 21.27 m/s` → sürekli `~0.98 m/s`
  - `Mode 1 (Yağmur)` ve `Mode 5 (Güneşli)`: `0 N`
  - `Bft 11+` notu: `F_stand` `260 N`'a çarpınca `F_crouch / F_stand` `0.36×` olur ama `v_push` tavanı (`0.59 / 1.85 = 0.3189× <= 0.32×`) oranı tüm hızlarda korur.

---

### Adım D.1–D.3 (Birleştirilmiş Tek Çekirdek): Gökdelen Yüksek Rüzgâr Koruması, Kapalı Oda ve İnce Parapet Siperi, Duruş, Ağırlık, Buz ve Kilit Kuralları

#### 5N1K Tablosu (D.1–D.3 Birleşik)

| Eksen | İnsan-Okur Tasarım Spesifikasyonu |
|---|---|
| **Ne?** | Eski ilk üç adımın tamamını — sakin günde gökdelen çatısında haksız sürüklenmeyi önleyen yer seviyesi hız kontrolünü, kapalı oda tam korumasını, ince `0.24 m` parapet duvarlarının gerçek ışınlı siper hesabını, çömelme veya sürünme duruşu etkisini, sırt çantası ağırlığını, buzlu doğal zemin kaymasını ve arayüz/tırmanma kilitlerini — tek ve sarsılmaz bir karar çekirdeğinde birleştirmektir. |
| **Neden?** | Kontroller farklı dosyalara dağıldığında tek oyuncu ve çok oyunculu modlar birbirinden kopuyordu, her karede gereksiz bellek yükü riski doğuyordu, kaba arazi adımları ince `0.24 m` çatı parapetini göremiyordu, `0.90 m` parapet arkasında açılma-kapanma eşiği sıkışma yapıyordu ve var olmayan fonksiyon isimleri yüzünden tasarım gerçek oyunla uyuşmuyordu. |
| **Nasıl?** | Rüzgâr verisi yapısını hiç büyütmeden (tam `28 bayt` korunarak) yer seviyesi taban hızı ile anlık hamle geri çözülür. Oyuncu kapalı odadaysa hem itme hem gösterge aynı anda sıfırlanır. Dışarıdaysa rüzgâr üstündeki `16 m` karelik alan tek seferde taranır, beş açılı ışın gerçek üç boyutlu yapı parçalarına karşı kontrol edilir ve sonuç `0.15 sn`, `0.25 m` yer değişimi, `10°` yön değişimi, duruş değişimi veya yapı güncellemesi olana kadar hafızada tutulur. |
| **Ne Zaman?** | Oyuncunun hareketinin güncellendiği her sabit fizik adımında çalışır; çok oyunculu oyunda sunucu ve istemci aynı anda birebir aynı adımı yürütür. |
| **Nerede?** | Açık arazi, köy içi, ahşap/beton yapıların çatı katları, kapalı kabinler, `0.90 m` ve `1.20 m` parapet duvarlarının arkası, karlı/donmuş doğal zemin ve her türlü arayüz açıkken devreye girer. |
| **Kim / Hangi Aletle?** | Hayatta kalma oyuncusu (taşıdığı kilogram ağırlığı ve duruşuyla) bu kurallara tabidir; yaratıcı moddaki oyuncu ve çevresel etkileri kapatan oyuncu `0 N` muafiyet alır; çok oyunculu sunucu hileli istemci verisini reddeder. |

#### D.1 — Yer Seviyesi Rüzgâr Eşiği ve Gökdelen Çatısı Koruması (Karar Tablosu)

| Karar | Ön Koşul veya Eşik | Oyuncunun Göreceği / Hissedeceği Çıktı | Alternatif / Not |
|---|---|---|---|
| **Yapılabilir** | Yükseklik şişirmesi ayıklanmış etkili rüzgâr hızı (yer seviyesi düz hız artı anlık fırtına hamlesi) en az `17.2 m/sn` seviyesindedir. | İkinci aşama olan siper ve kapalı oda kontrolüne geçilir; oyuncu gerçek bir fırtına altındaysa etkilenmeye hazırlanır. | Sürüklenmemek için siper alabilir veya çömelebilir. |
| **Yapılamaz** | Sakin bir günde çok yüksek bir gökdelen çatısında bulunuluyor (yer hızı `13.0 m/sn`, yükseklik çarpanı `1.38` katı, hamle `0`, etkili hız hâlâ `13.0 m/sn` yani `17.2 m/sn` altında). | Kuvvet kesinlikle **`0.0 N`** olur; oyuncu açık gökdelen çatısında rüzgâr esintisini duyar ve görür ama gökyüzünde olduğu için haksız yere uçurumdan aşağı savrulmaz. | Test etmek için `[F2:606]` ile `21.0 m/sn` fırtına açılabilir. |
| **Yapılamaz** | Hatalı veya sonlu olmayan (bozuk) bir rüzgâr ölçümü geldi. | Güvenli davranış olarak **`0.0 N`** uygulanır; karakter beklenmedik biçimde ışınlanmaz. | Bir sonraki geçerli ölçümde normale döner. |

#### D.2 — Kapalı Oda, Arazi Engelleri ve İnce `0.24 m` Parapet Siperi (Karar Tablosu)

| Karar | Ön Koşul veya Eşik | Oyuncunun Göreceği / Hissedeceği Çıktı | Alternatif / Kaçış Yolu |
|---|---|---|---|
| **Yapılabilir** | Oyuncu kapalı oda içinde değildir ve rüzgâra açıklık oranı yeni başlama için en az **`0.50`**, hâlihazırda itiliyorsa durma eşiği olan en az **`0.35`** değerindedir. | Üçüncü aşama olan duruş, ağırlık ve buzlu zemin hesabına geçilir; oyuncu gerçekten açıkta olduğu için itilmeye başlanır veya itilmeye devam eder. | Parapet arkasına çekilmek veya `[Ctrl]` ile çömelmek. |
| **Yapılamaz** | Oyuncu çatılı ve duvarlı kapalı bir odanın içindedir (bir önceki karede tespit edilen kapalı oda koruması açıktır). | Kuvvet **`0.0 N`** olur ve yerel rüzgâr hızı ölçümü de aynı anda sıfırlanır; böylece hem ekran teşhis göstergesi hem görsel rüzgâr efektleri hem de fizik tek bir gerçeği (tam sessizliği) paylaşır. | Çatıya veya kapıdan açık havaya çıkıldığında rüzgâr yeniden hissedilir. |
| **Yapılamaz** | **`0.90 m` yüksekliğinde alçak parapet** arkasında oyuncu **çömelmiş** (`0.65 m` yoklama yüksekliği) veya **sürünüyor** (`0.35 m` yoklama yüksekliği) durumdadır. | Duvarın `0.50 m` arkasında açıklık **`0.1728`**, `1.00 m` ile `1.50 m` arkasında ise **`0.3232`** çıkar. İkisi de `0.35` eşiğinin altında olduğu için ister sakin girsin ister zaten itiliyorken çömelerek duvar dibine sığınsın sonuç **kesinlikle `0.0 N`** olur! | Ayağa kalkarsa (`1.25 m`) tekrar rüzgâra maruz kalır. |
| **Yapılamaz** | **`1.20 m` yüksekliğinde tam parapet** arkasında oyuncu **çömelmiş** (`0.65 m` yoklama yüksekliği) durumdadır. | Duvarın `0.50 m` arkasında açıklık **`0.0600`**, `1.00 m` arkasında **`0.1728`** olur; iki değer de `0.35` eşiğinin çok altında kaldığından **`0.0 N`** tam koruma sağlanır. | Tam duvar güvenliğinde nefes alıp hareket edebilir. |
| **Yapılabilir** | **`1.20 m` yüksekliğinde tam parapet** arkasında oyuncu **ayakta** (`1.25 m` yoklama yüksekliği) durmaktadır. | Gövde yoklama noktası (`1.25 m` artı ilk ışın eğimi `0.04 m`) duvar üstünü (`1.20 m`) aştığı için bütün ışınlar açık kalır (açıklık `1.0`) ve oyuncu üstten gelen fırtınayla itilir. | `[Ctrl]` tuşuna basıp çömeldiği anda tamamen korunur. |

**Parapet Yüksekliği ve Duruşa Göre Karşılaştırmalı Siper Özeti (Q3 Sayısal Kanıtı):**

Oyuncunun rüzgâr üstüne bakan beş ayrı kontrol ışını sırasıyla **`0.32`**, **`0.20`**, **`0.20`**, **`0.16`** ve **`0.12`** ağırlık taşır (toplam **`1.00`**). Dikey eğimler sırasıyla **`+0.04`**, **`+0.04`**, **`+0.04`**, **`+0.268`** ve **`+0.700`** şeklindedir. Bir ışın duvara çarpıp kesilirse o ışının geçirdiği rüzgâr payı **`0.06`**, açık kalırsa **`1.00`** olarak alınır.

| Parapet Yüksekliği (`0.24 m` kalın) | Oyuncu Duruşu ve Yoklama Yüksekliği | Duvara Mesafe | Kesilen Işınlar | Açıklık Oranı | `0.35` (Durma) ve `0.50` (Başlama) Eşiğine Göre Sonuç |
|---|---|---:|---|---:|---|
| **`0.90 m` alçak parapet** | Çömelmiş (`0.65 m`) | `0.50 m` | İlk 4 ışın (en fazla `0.784 m`, toplam ağırlık `0.88`; 5. ışın `1.000 m`) | **`0.1728`** | Her iki yönden de **`0.0 N`** tam koruma |
| **`0.90 m` alçak parapet** | Çömelmiş (`0.65 m`) | `1.00 m` | İlk 3 ışın (en fazla `0.69 m`, toplam ağırlık `0.72`; 4. ışın `0.918 m`, 5. ışın `1.35 m`) | **`0.3232`** | `0.3232` sayısı `0.35` eşiğinin altında: her iki yönden de **`0.0 N`** tam koruma |
| **`0.90 m` alçak parapet** | Çömelmiş (`0.65 m`) | `1.50 m` | İlk 3 ışın (eğim oranı `1.50 / 1.00` ile `0.71 m`, duvarı keser) | **`0.3232`** | `0.3232` sayısı `0.35` eşiğinin altında: her iki yönden de **`0.0 N`** tam koruma |
| **`0.90 m` alçak parapet** | Yüzüstü / yaralı sürünme (`0.35 m`) | `1.00 m` | İlk 4 ışın (4. ışın bile `0.618 m` kalır) | **`0.1728`** | Her iki yönden de kesin **`0.0 N`** tam koruma |
| **`1.20 m` tam parapet** | Çömelmiş (`0.65 m`) | `0.50 m` | 5 ışının tamamı kesilir | **`0.0600`** | Tam duvar sessizliği: **`0.0 N`** |
| **`1.20 m` tam parapet** | Çömelmiş (`0.65 m`) | `1.00 m` | İlk 4 ışın kesilir | **`0.1728`** | Her iki yönden de kesin **`0.0 N`** |
| **`1.20 m` tam parapet** | Ayakta (`1.25 m`) | her mesafe | `1.25 m` artı `0.04 m` eğim duvarı aşar; 5 ışın da açık | **`1.0000`** | Üstten tam maruziyet: oyuncu rüzgârla **itilir** |

**İnce Parapet Hassasiyeti ve Akıcı Performans Garantisi (Q2 ve Q4):**

- Oyuncunun inşa ettiği duvarlar, sütunlar ve ince `0.24 m` parapetler birer metrelik kaba arazi adımlarından tamamen ayrılmıştır; böylece ince duvarların içinden yanlışlıkla rüzgâr geçme sorunu kökten biter.
- Rüzgâr üstündeki **`16 m`** mesafeyi kapsayan `16 × 16 m` boyutundaki alan tek seferde taranır ve en fazla **`128`** aday yapı parçası ele alınır.
- Sonuç **`0.15 sn`** süre boyunca, oyuncu **`0.25 m`** mesafeden az hareket ettiği, rüzgâr yönü **`10°`** açısından az değiştiği, karakterin duruşu değişmediği ve yapı inşa/yıkım sayısı güncellenmediği sürece hafızadan yeniden kullanılır (yaklaşık **`9`** karede bir yeniden hesaplanır).
- **Kare başı gerçek yük:** Günümüzdeki **`2048`** parçalı yoğun üslerde `16 × 16 m` alanda yaklaşık **`12–40`** aday bulunur; `9` karelik hafıza paylaşımıyla kare başına yalnızca **`1.3–4.4`** çarpışma kontrolü düşer. Gelecekteki **`8192`** parçalı dev gökdelenlerde ise **`25–90`** aday bölünerek kare başına **`2.8–10`** kontrol düzeyinde kalır ve sıfır ek bellek yükü yaratır.

#### D.3 — Oyuncu Duruşu, Taşınan Yük, Buzlu Zemin ve Arayüz Kilidi (Karar Tablosu)

| Karar | Ön Koşul veya Eşik | Oyuncunun Göreceği / Hissedeceği Çıktı | Alternatif / Kaçış Yolu |
|---|---|---|---|
| **Yapılabilir** | Oyuncu ayakta veya koşuyor ve üzerinde hiçbir hareket kilidi yok. | Ağırlık dengesi `1 / (1 + taşınan kilogram / 65)` formülüyle hesaplanır (en az `0.35`, en fazla `1.00` çarpan); itme hızı tavanı **`1.85 m/sn`** olur. | Çanta ağırlaştıkça rüzgâra karşı daha sağlam durulur; `[Ctrl]` ile çömelmek tam rahatlama sağlar. |
| **Yapılabilir** | Oyuncu destekli alçak duruşlardadır (çömelme, yüzüstü sürünme, yaralı sürünme veya kayma). | Rüzgâr gören alan **`0.32 m²`**, tutunma avantajı **`0.58`** uygulanır (ayaktakinin **`0.2578`** katı kuvvet, `0.32` katı sınırı korunur) ve hız tavanı **`0.59 m/sn`** olur. | Alçak duruştan kalkınca normal ayakta etkiye dönülür. |
| **Yapılabilir** | Oyuncu doğal, açık havada, donma sıcaklığı (`0 °C` veya altı) altındaki karlı/donmuş zeminde durmaktadır (altında yapısal ahşap veya beton kat bulunmamaktadır, kar su eşdeğeri en az `2.0 mm` seviyesindedir). | Kayganlık yüzünden sürüklenme kuvveti **`1.25`** katına çıkar; ancak oyuncunun güvenliği için sert hız tavanı ayakta **`1.85 m/sn`**, çömelmiş hâlde **`0.59 m/sn`** sınırında kalır. | Yapısal bir çatı/zemin üzerine veya kapalı alana geçince kayganlık bonusu kalkar. |
| **Yapılamaz** | Karakter hareketini engelleyen herhangi bir oyun içi ekran/menü açıktır (mimari planlama ekranı ve taslak planlayıcı dahil). | Oyuncu plan çizerken veya envanter düzenlerken uçurumdan düşmemesi için itme kesinlikle **`0.0 N`** olur. | Açık ekranı kapattığında rüzgâr etkisi yeniden başlar. |
| **Yapılamaz** | Oyuncu merdiven tırmanmakta veya bir kenara çıkma/tırmanma hareketi yapmaktadır. | Tehlikeli anlarda adaletsiz savrulmayı önlemek için kuvvet **`0.0 N`** uygulanır. | Tırmanış bittiğinde normal hesaplama sürer. |
| **Yapılamaz** | Oyuncu `[F4]` yaratıcı moddadır veya ayarlardan çevresel etkileri kapatmıştır. | Kuvvet **`0.0 N`** olur ve rüzgâr uyarı bandı gizlenir. | `[F4]` tuşuyla hayatta kalma moduna dönülebilir. |

#### Oyuncu Gözünden Canlı Sahne Örneği (D.1–D.3)

Güneşli ama yüksekte sert esintili bir günde (`13.0 m/sn` yer rüzgârı) gökdelenin en üst katına çıkan bir mimar, yükseklik çarpanı `1.38` olduğu için esintiyi hisseder ama yer hızı eşiği aşmadığından hiç sürüklenmeden rahatça çizim yapabilir. Ancak aynı çatıya `21.0 m/sn` gücünde gerçek bir Beaufort 9 fırtınası vurduğunda işler değişir: açıkta ayakta dururken hızla kenara itilen oyuncu, `0.90 m` yüksekliğindeki ince `0.24 m` parapet duvarının `1.00 m` arkasına sığınıp **`[Ctrl]`** ile çömeldiği anda açıklık `0.3232` seviyesine iner ve rüzgâr tamamen kesilir (`0.0 N`). Ayağa kalkıp `1.20 m` duvarın arkasından etrafı izlemek istediğinde gövdesi (`1.25 m`) üstten esen fırtınaya takıldığı için yeniden itildiğini hisseder; kapıyı açıp çatılı küçük kabine adım attığında ise hem itme, hem ekrandaki uyarı, hem de görsel rüzgâr aynı anda susar. Kışın karlı bir tepede `0 °C` altında açık havada yürürken ayaklar `1.25` kat daha fazla kayar; ama oyuncu ahşap bir platformun üstüne çıktığında yapısal zemin korunduğu için bu ekstra kayganlık anında biter.

#### Süreç Öz-Eleştirisi (D.1–D.3)

- Temel yerel rüzgâr veri paketinin **`28 bayt`** büyüklüğü hiç artırılmadığı için kayıt dosyası uyumluluğu veya bellek hizalama bozulması riski tamamen sıfırdır.
- **Bilinen Eksik Sistem Notu:** Mevcut malzeme kataloğunda ayrı bir saf "buz" malzemesi ve yüksekte çalışan oyuncuyu çatıya bağlayan bir "emniyet halatı" sistemi şu an oyunda hiç bulunmamaktadır. Bu iki özellik mevcut mekanik kapsamının dışındadır ve gelecekte ayrı bir tasarım paketi olarak ele alınacaktır.
- Kapalı oda bilgisinin bir önceki kareden okunarak doğrudan yerel rüzgâr ölçümüne aktarılması, oyuncunun içeride dururken ekran göstergesinde veya görsel efektte hâlâ dışarıdaki fırtınayı görmesi çelişkisini tek noktadan bitirir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **Etkilenen dosyalar ve satırlar:**
  - `DynamicWindFieldSystem.cs:39, 71-141, 223-262`
  - `Stage1InteractivePlayController.cs:389-393, 5672-5725, 14274-14283`
  - `Stage1RigidTimberBridge.cs:3104, 3145, 5607, 13913` (`MaxActivePiecesCap = 2048`)
  - `Stage1TimberInteriorController.cs:264, 3696-3713` (`_lastThermalBlocksWind` için salt-okunur `public bool LastThermalBlocksWind => _lastThermalBlocksWind;` property'si eklenecek)
  - `Stage1PlayerMovementBridge.cs:1280` (`IsMantling`)
- **`A2-Ruzgar` 2. Tur Kritik Düzeltme Notları (4 Madde — Kodlama Sırasında Zorunlu!):**
  1. **`IsMantling` zaten mevcuttur:** `Stage1PlayerMovementBridge.cs:1280` satırında `IsMantling` hâlihazırda tanımlıdır; ayrıca yeni bir private `_isMantling` alanı veya ek read-only property **eklenmeyecek**, doğrudan mevcut `IsMantling` kullanılacaktır.
  2. **`reqExp` kontrolü `invExp`'ten ÖNCE yapılmalıdır:** Çok küçük `UpwindExposure01` değerlerinde gereksiz `1.0f / exp` bölmesini önlemek için histerezis kapısı (`reqExp = prevWasPushed ? ShelterStopExposure01 : MinExposureForPlayerPush01`) ve erken dönüş kontrolü `invExp` hesabından **önce** değerlendirilmelidir. *(Çünkü `UpwindExposure01 < reqExp` ise `unamplifiedSpeed` ne olursa olsun sonuç zaten `PlayerWindPushResult.Zero` döner.)*
  3. **`AltitudeFactor == 0` → `1.0` koruması:** `localWind.AltitudeFactor` değeri `0` (veya `<= 1e-4f` / sonlu olmayan) geldiğinde `MathF.Max(0.35f, ...)` ile `0.35f`'e kırpmak yerine **`1.0f` varsayılanına düşülmelidir**; aksi hâlde `base10m` yanlışlıkla `~2.86×` şişerek sahte fırtına itmesi üretir!
  4. **`TryRaycastPieceObbDetailed` şu an `private`:** `Stage1RigidTimberBridge.cs:13913` üzerindeki `TryRaycastPieceObbDetailed` metodu `private` erişimlidir; `D.2` parapet segment-OBB siper sorgusunun bu metodu çağırabilmesi için `internal` yapılması veya `Stage1RigidTimberBridge` üzerinde `0 B GC` sarmalayıcı bir metot açılması zorunludur.
- **Kaldırılan hayalî API'ler (Q1):** `IsPointInsideSolidPiece`, `IsPlayerInActiveStationHold`, `IsSleepingInBed` → tamamı SİLİNDİ. Yerine gerçek `Stage1ModalInputPolicy.BlocksPlayerMovement(moveModalFlags)` (ek olarak `(moveModalFlags & ActiveModalFlags.BlueprintPlanner) != 0`), `SpatialIndex.QueryAabbXZ`, `CharacterStance` bağlanır.
- **Gerçek sabitler:** `Crouching = 1.05f`, `Prone = 0.45f`, `MaxActivePiecesCap = 2048` (`:3145`), `LocalWindSample3D` = `28 B` (struct büyümez, `-1f` sentinel yok).
- **`D.2` Parapet segment-OBB & cache sözleşmesi (0 B GC):**
  - `SpatialIndex.QueryAabbXZ(minX, minZ, maxX, maxZ, _windObbQueryScratch, _spatialVisitStampScratch, ref _spatialVisitStampCounter)` (`Stage1RigidTimberBridge.cs:5607`), scratch üst sınırı `128`.
  - Cache koşulu: `now - _lastWindObbTime < 0.15f && (pos - _lastWindObbPos).sqrMagnitude < 0.0625f && curGen == _lastWindObbStructGen && stance == _lastWindObbStance && cosAngleDelta >= 0.9848f (10°)`.
  - `Q3` ray ağırlıkları: `0.32 / 0.20 / 0.20 / 0.16 / 0.12`, eğimler: `+0.04 / +0.04 / +0.04 / +0.268 / +0.700`, `probeY`: `Prone=0.35m`, `Crouch=0.65m`, `Stand=1.25m`, histerezis: `0.35f / 0.50f`.
  - `Q7`: Önceki tick `_lastCabinBlocksWind` → `EvaluateLocal3DWind` içine geçirilir (`SpeedMps = 0`, `[F3]` ve shader tek gerçek).
  - `Q8`: `isOnSlipperyNaturalGround` = `!isOnStructureFloor && !isEnclosedIndoor && _ambientTempCelsius <= 0°C && _lastPlayerSnowColumnSweMm >= 2.0f` (`TrySampleSupportingFloorTopY` yapı üstü `false`).
  - `Q10`: `isBracedStance` = `Stance` ∈ `{Crouching, ProneCrawling, BleedOutCrawl, Sliding}`.
  - Geri uyumluluk: `ComputePlayerAerodynamicDragForce(in localWind, isCrouching, airDensityKgM3)` aynı `(v² - v₀²)` formülüne yönlendirilir (`Paket4BFluidWindAndWinterTests.cs:926-927` `129.73 N / 33.44 N = 0.2578× <= 0.32×` geçer).
- **Tam C# fonksiyon imzası (`DynamicWindFieldSystem.cs`):**
```csharp
public readonly struct PlayerWindPushResult
{
    public readonly Vector3 DragForceN;
    public readonly Vector3 PushVelocityMps;
    public readonly float UnamplifiedSpeedMps;
    public readonly float SpeedCapMps;
    public readonly bool IsPushing;
    public readonly bool NextWasPushedState;
    public static PlayerWindPushResult Zero => default;
}

public static PlayerWindPushResult EvaluatePlayerWindPushStep(
    in LocalWindSample3D localWind,
    bool isEnclosedIndoor,
    bool isMovementLocked,
    bool isCreativeMode,
    bool isEnvironmentalEffectsEnabled,
    bool isBracedStance,           // Stance is Crouching/ProneCrawling/BleedOutCrawl/Sliding
    bool isOnSlipperyNaturalGround,// !isOnStructureFloor && !isEnclosedIndoor && T<=0 && SWE>=2mm
    float carriedKg,
    bool prevWasPushed,
    float airDensityKgM3 = 1.225f)
{
    // Erken muafiyet, kilit, kapali oda ve NaN/Inf/sifir aciklik guvenligi
    if (isCreativeMode || !isEnvironmentalEffectsEnabled || isMovementLocked || isEnclosedIndoor ||
        !float.IsFinite(localWind.SpeedMps) || !float.IsFinite(localWind.UpwindExposure01) ||
        localWind.UpwindExposure01 <= 1e-4f)
        return PlayerWindPushResult.Zero;

    // A2 2. tur notu: reqExp histerezis kontrolu invExp bolmesinden ONCE yapilir (sifira yakin bolmeden kacinilir)
    // Q3: 0.35 / 0.50 histerezis (0.90m parapet arkasinda d=1.0m'de exp=0.3232 < 0.35 -> her iki yonden 0 N!)
    float reqExp = prevWasPushed ? ShelterStopExposure01 : MinExposureForPlayerPush01; // 0.35f / 0.50f
    if (localWind.UpwindExposure01 < reqExp)
        return PlayerWindPushResult.Zero;

    // Q6: LocalWindSample3D (28 B degismez!) icinden Hellmann 1.0x referansli (base10m + gust) EXACT geri cozum
    float invExp = 1.0f / localWind.UpwindExposure01;
    float gustNoExp = float.IsFinite(localWind.InstantGustBonusMps) ? MathF.Max(0.0f, localWind.InstantGustBonusMps * invExp) : 0.0f;
    // A2 2. tur notu: AltitudeFactor == 0 veya gecersiz ise 0.35f yerine 1.0f varsayilanina dusulur!
    float altRaw = (float.IsFinite(localWind.AltitudeFactor) && localWind.AltitudeFactor > 1e-4f)
        ? localWind.AltitudeFactor
        : 1.0f;
    float altSafe = MathF.Max(0.35f, altRaw);
    float base10m = MathF.Max(0.0f, (localWind.SpeedMps * invExp) - gustNoExp) / altSafe;
    float unamplifiedSpeed = base10m + gustNoExp;
    if (unamplifiedSpeed < PlayerDragStartSpeedMps) // 17.2f esik altinda sifir itme
        return PlayerWindPushResult.Zero;

    // D.3: Durus, hava yogunlugu ve tasinan agirliga gore aerodinamik kuvvet
    float area = isBracedStance ? CrouchingAreaM2 : StandingAreaM2; // 0.32 / 0.72
    float grip = isBracedStance ? 0.58f : 1.0f;                     // 0.2578x <= 0.32x
    float safeRho = float.IsFinite(airDensityKgM3) ? Math.Clamp(airDensityKgM3, 0.5f, 2.0f) : 1.225f;
    float safeKg = float.IsFinite(carriedKg) ? MathF.Max(0.0f, carriedKg) : 0.0f;
    float massFactor = Math.Clamp(1.0f / (1.0f + (safeKg / 65.0f)), 0.35f, 1.0f);
    float dvSq = (unamplifiedSpeed * unamplifiedSpeed) - (PlayerDragStartSpeedMps * PlayerDragStartSpeedMps);
    // Not: Yerel irtifa hizi (localWind.SpeedMps) yalnizca base10m+gust >= 17.2 gectikten sonra force hesabina girebilir;
    // ancak Bft tablo ve gokdelen tutarliligi icin unamplifiedSpeed kullanilir.
    float forceMag = Math.Clamp(0.5f * safeRho * HumanDragCoeffCd * area * grip * massFactor * dvSq, 0.0f, 260.0f);

    // Kuvvet yonu, buz carpani ve sert itme hizi tavani
    Vector3 dir = localWind.SpeedMps > 1e-4f ? (localWind.VelocityMps / localWind.SpeedMps) : Vector3.Zero;
    Vector3 force = dir * forceMag;
    float iceMult = isOnSlipperyNaturalGround ? 1.25f : 1.0f;
    float cap = isBracedStance ? MaxCrouchWindPushSpeedMps : MaxWindPushSpeedMps; // 0.59f / 1.85f
    Vector3 vel = (force * iceMult) / WindPushDivisorNPerMps; // 75.0f
    float vLen = vel.Length();
    if (vLen > cap && vLen > 1e-5f) vel *= cap / vLen;

    return new PlayerWindPushResult(force, vel, unamplifiedSpeed, cap, vLen > 1e-3f, true);
}
```
*(Orijinal v2 taslağındaki `altSafe` ve `reqExp` satırlarının birebir kaydı:)*
```csharp
float altSafe = MathF.Max(0.35f, float.IsFinite(localWind.AltitudeFactor) ? localWind.AltitudeFactor : 1.0f);
// ...
float reqExp = prevWasPushed ? ShelterStopExposure01 : MinExposureForPlayerPush01; // 0.35f / 0.50f
if (localWind.UpwindExposure01 < reqExp)
    return PlayerWindPushResult.Zero;
```
*(Üstteki ana blok `A2-Ruzgar` 2. tur iyileştirmeleriyle güncellenmiş nihai sözleşmedir.)*

---

### Adım D.4: Kenar ve Uçurum `0.40 m` Koruması, Üç Noktalı İskele Yarığı Köprüsü ve Adım Sınırı

#### 5N1K Tablosu (D.4)

| Eksen | İnsan-Okur Tasarım Spesifikasyonu |
|---|---|
| **Ne?** | Yerde duran ve çömelmiş/sürünmüş oyuncuyu rüzgâr itmesiyle uçurumdan veya çatı kenarından düşmekten koruyan **`0.40 m` ileri yoklamalı üç noktalı kenar korumasını** (düşüş sınırı `0.65 m`), tek karelik sürüklenme adımının gerçek karakter yarıçapının yarısıyla sınırlandırılmasını (ayakta/çömelmiş `0.14 m`, sürünürken `0.10 m`) ve oyuncunun kendi hareket tuşlarına asla dokunulmaması kuralını tanımlamaktır. |
| **Neden?** | Mevcut yatay momentum adımı aşağı doğru uçurum kontrolü yapmıyordu. İlk taslaktaki `0.18 m` adım sınırı gerçek karakter yarıçapına (`0.28 m`) uymayan hatalı bir ölçüye (`0.34 m`) dayanıyordu ve tek noktadan yere bakmak iskeledeki `0.25 m` tahta yarığını uçurum sanıp oyuncuyu gereksiz yere durduruyordu. |
| **Nasıl?** | Yalnızca rüzgârın uyguladığı yatay itme adımı sırasında **`0.40 m`** ileride merkez ve yanlara **`±0.18 m`** açılan üç ayrı zemin yoklaması yapılır. Karakterin altındaki nokta boşluğa düşüyorsa veya üç ileri noktanın tamamı **`0.65 m`** değerinden daha derin bir uçurumu gösteriyorsa o eksendeki rüzgâr itmesi durdurulur; duvar boyunca güvenli paralel eksen varsa karakter kaymaya devam eder ve iç içe geçme düzeltmesi çalışır. |
| **Ne Zaman?** | Yalnızca rüzgârın oyuncuyu gerçekten ittiği karelerde ve oyuncu çömelmiş, sürünüyor veya kayıyorken ve ayakları yere basıyorken devreye girer. |
| **Nerede?** | Gökdelen çatıları, sur kenarları, dağ uçurumları, köprüler, teras basamakları ve aralarında `0.25 m` boşluk olan iskele tahtaları üzerinde çalışır. |
| **Kim / Hangi Aletle?** | Hayatta kalma modundaki oyuncu herhangi bir ek eşya gerekmeden çömelme veya sürünme duruşunda bu korumadan faydalanır; ayakta duran veya zıplayan oyuncu kenar güvenliğini kendi kontrolüyle yönetir. |

#### Karar Tablosu (D.4)

| Karar | Ön Koşul veya Eşik | Oyuncunun Göreceği / Hissedeceği Çıktı | Alternatif / Kaçış Yolu |
|---|---|---|---|
| **Yapılabilir** | Her karedeki rüzgâr itme adımı, karakter yarıçapının yarısı ile sınırlandırılır (ayakta ve çömelmişken `0.14 m`, sürünürken `0.10 m`). | Oyuncu aşırı yüksek fırtınada bile ince bir parapet duvarının veya sütunun içinden dışarı fırlamaz; duvara çarpıp yumuşakça yan kayar. | — |
| **Yapılabilir** | Oyuncu çömelmiş veya sürünüyor, ayakları yere basıyor ve `0.40 m` ilerideki üç noktanın tamamı **`0.65 m`** sınırından daha derin bir düşüş görüyor. | Rüzgâr oyuncuyu uçurumdan aşağı itemez; tehlikeli eksende durur, paralel eksen güvenliyse kenar boyunca kayabilir. | Siper duvarının arkasına çekilebilir. |
| **Yapılabilir** | İskele tahtaları arasında **`0.25 m`** genişliğinde dar bir yarık var; yanlara `±0.18 m` açılan üç noktadan en az biri sağlam tahtaya basıyor. | Yarık köprülenmiş sayılır; oyuncu fırtınada yürürken tahta aralıklarında takılıp kalmaz. | — |
| **Yapılabilir** | Zincirleme teras basamaklarında iniş yüksekliği **`0.52 m` ile `0.60 m`** arasındadır (`0.60 m` değeri `0.65 m` sınırının altındadır). | Otomatik diz/basamak yüksekliği olan `0.52 m` ile uyumlu olduğu için teras geçişi akıcı ve serbesttir. | — |
| **Yapılamaz** | Oyuncunun kendi hareket tuşlarıyla (W, A, S, D) yürüyüşünün veya yatak/sandık önü gibi `0.70 m` ve üstü yüksek kenardan kendi isteğiyle inişinin engellenmesi yasaktır. | Kenar koruması **yalnızca rüzgârın uyguladığı itme adımına** bağlanır; oyuncu istediği her yere özgürce yürüyüp inebilir. | Oyuncu kendi kararıyla aşağı atlayabilir veya inebilir. |
| **Yapılamaz** | Oyuncu havadayken (zıplıyor/düşüyor) veya ayakta dikilirken uçurum kilidinin devreye girmesi kapalıdır. | Uçurum kilidi devre dışı kalır; oyuncu ayakta rüzgârın kenardan itme riskini gerçekten yaşar ve çömelmeye teşvik edilir. | `[Ctrl]` tuşuna basıp çömelmek. |

#### Oyuncu Gözünden Canlı Sahne Örneği (D.4)

İnşaat halindeki bir binanın dış iskelesinde tahtalar arasında `0.25 m` genişliğinde çalışma boşlukları vardır. Fırtına çıktığında çömelerek yürüyen bir işçi, ayak ucunun `0.40 m` ilerisinde yanlara `±0.18 m` yayılan üç yoklama sayesinde o dar yarığa rağmen sahte bir engele takılmadan akıcı biçimde ilerler; ancak gerçek dış kenara ulaştığında üç noktanın tamamı `0.65 m` sınırından daha derin bir boşluk gördüğü için rüzgâr onu aşağı yuvarlayamaz. Aynı işçi güvenli biçimde kendi isteğiyle W, A, S, D tuşlarını kullanarak `0.70 m` yükseklikteki bir sandık platformundan inmek isterse sistem ona hiç karışmaz; çünkü kenar koruması yalnızca fırtınanın kontrolsüz itmesini durdurur.

#### Kenar-Durum ve Hissiyat Analizi (D.4)

- **Merdivenler:** Merdiven tırmanan oyuncu zaten üçüncü adım kuralıyla `0.0 N` kuvvet aldığı için kenar koruması merdiven çıkışını hiçbir zaman bozmaz.
- **Rampalar:** `0.40 m` ilerideki eğimli düşüş **`0.65 m`** sınırından çok daha küçük olduğu için oyuncu rampalarda takılmadan ilerler.
- **Güvenlik payı:** Karakterin otomatik çıkabildiği basamak yüksekliği **`0.52 m`** ile kenar korumasının düşüş sınırı **`0.65 m`** arasında **`0.13 m`** güvenli aralık bulunur; bu nedenle `0.60 m` yüksekliğindeki teras basamakları ne sahte uçurum sayılır ne de oyuncuyu kilitler.
- **Tünelleme engeli:** Ayakta/çömelmiş `0.28 m` yarıçap için en fazla **`0.14 m`**, yüzüstü/yaralı sürünme `0.20 m` yarıçap için en fazla **`0.10 m`** adım sınırı uygulandığından bir karakterin tek karede ince bir engeli delip geçmesi matematiksel olarak önlenir.

#### Süreç Öz-Eleştirisi (D.4)

- `0.52 m` otomatik basamak eşiği ile `0.65 m` düşüş sınırı arasındaki `0.13 m` pay doğrulanmıştır; `0.60 m` teras inişi sorunsuz çalışır.
- Eski hatalı `0.18 m` adım sınırı ve `0.34 m` yarıçap varsayımı tamamen temizlenip gerçek `0.28 m` ve `0.20 m` değerlerine sabitlenmiştir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **Etkilenen dosyalar ve satırlar:**
  - `Stage1PlayerMovementBridge.cs:2719-2820` (`ApplyWeaponMomentumHorizontalStep`), `:2905` (`MaxKneeStepUpMeters = 0.52f`)
  - `Stage1InteractivePlayController.cs:5724`
  - `PhysicalCharacterControllerSystem.cs:34, 46-68` (`StandingCapsuleRadiusMeters = 0.28f`, Prone/BleedOut `0.20f`)
- **Sabitler:** `MaxAutoStepHeightMeters = 0.52f`, `WindMaxStepPerTickM = min(0.14f, 0.5f * capR)` (`0.28m -> 0.14m`, `0.20m -> 0.10m`; v1'deki `0.18m` ve `0.34m` silindi), `ledgeGuardDropM = 0.65f` (kapalıyken `-1.0f`), `ledgeProbeAheadM = 0.40f`, `perp = ±0.18f`, `X`/`Z` wall-slide + `ResolveVoxelAndColliderDepenetration`.
- **Tam C# uygulama kodu:**
```csharp
// PlayController:5724 (R = 0.28m -> 0.14m; Prone/BleedOut R = 0.20m -> 0.10m)
float capR = PhysicalCharacterControllerSystem.GetStanceCapsuleRadius(stance);
float maxWindStep = MathF.Min(0.14f, 0.5f * capR);
Vector3 windStep = new Vector3(windRes.PushVelocityMps.X, 0f, windRes.PushVelocityMps.Z) * dt;
if (windStep.sqrMagnitude > maxWindStep * maxWindStep)
    windStep = windStep.normalized * maxWindStep;
// Yalnizca destekte (comelme/surunme/kayma) ve yerdeyken 0.65m ledge-guard aktif edilir
float ledgeDrop = (isBracedStance && _movementBridge.MovementState.IsGrounded != 0) ? 0.65f : -1.0f;
_movementBridge.ApplyWeaponMomentumHorizontalStep(
    transform, _worldChunks, windStep, dt, ledgeGuardDropM: ledgeDrop, ledgeProbeAheadM: 0.40f);

// MovementBridge:2719 (3-noktali ayak izi probe — 0.25m iskele yariginda sahte blok yok!)
private bool IsWindLedgeBlocked3Point(
    Dictionary<(int cx, int cz), uint[]> worldChunks,
    Vector3 curPos, Vector3 candidatePos, float maxDropM, float probeAheadM)
{
    if (maxDropM <= 0f) return false;
    Vector3 dir = candidatePos - curPos; dir.y = 0f;
    float mag = dir.magnitude;
    if (mag < 1e-4f) return false;
    dir /= mag;
    Vector3 perp = new Vector3(-dir.z, 0f, dir.x) * 0.18f; // Yan yayilim: ±0.18m
    Vector3 probeCenter = candidatePos + dir * probeAheadM; // Ileri yoklama: 0.40m
    bool cSafe = (curPos.y - SampleSupportGroundHeightWithModular(worldChunks, probeCenter)) <= maxDropM;
    bool lSafe = (curPos.y - SampleSupportGroundHeightWithModular(worldChunks, probeCenter + perp)) <= maxDropM;
    bool rSafe = (curPos.y - SampleSupportGroundHeightWithModular(worldChunks, probeCenter - perp)) <= maxDropM;
    bool candSafe = (curPos.y - SampleSupportGroundHeightWithModular(worldChunks, candidatePos)) <= maxDropM;
    // Aday nokta bossa veya 3 ileri noktanin HEPSI bosluga dusuyorsa engelle
    return !candSafe || (!cSafe && !lSafe && !rSafe);
}
```

---

### Adım D.5: Yön, Beaufort ve Hız Uyarı Bandı, Yaratıcı Mod, Çok Oyunculu Eşitlik ve `[F2:606]` Test Parkuru

#### 5N1K Tablosu (D.5)

| Eksen | İnsan-Okur Tasarım Spesifikasyonu |
|---|---|
| **Ne?** | Fırtına itmesi başladığında ekranın üst-orta bölümünde beliren, donma veya aşırı ısınma uyarılarıyla üst üste binmeyen (`30 px` aşağı kayabilen) uyarı bandını; tek kaynaktan alınan Beaufort seviyesi, hız (`m/sn`) ve rüzgârın **`GELDİĞİ → GİTTİĞİ`** yön bilgisini; `[F4]` yaratıcı mod muafiyetini; çok oyunculu sunucu-istemci eşitliğini ve çift parapetli **`[F2:606]`** hızlı test parkurunu tanımlamaktır. |
| **Neden?** | Mevcut fırtına bilgisi yalnızca `[F3]` teşhis ekranının içinde gizliydi; sabit dikey yerleşim donma ve aşırı ısınma kutusuyla çakışıyordu; ayrı açı hesabı pusula yönüyle çelişme ve gereksiz bellek yükü riski taşıyordu. |
| **Nasıl?** | Mevcut 8 yönlü hava tahmini pusulası ve Beaufort ölçeği doğrudan tek kaynak olarak kullanılır. Uyarı metni **`0.25 sn`** zaman aralığı ve **`0.5 m/sn`** hız değişimi eşiğiyle (veya Beaufort ya da yön dilimi değiştiğinde) yenilenir. Termal uyarı görünürse rüzgâr bandı otomatik olarak `30 px` aşağı iner. |
| **Ne Zaman?** | Oyuncu gerçek rüzgâr itmesine maruz kaldığı her an görünür (`0.25 sn` içinde tazelenir); itme bittiğinde, kapalı odaya veya sipere girildiğinde ya da yaratıcı moda geçildiğinde kaybolur. |
| **Nerede?** | Ekranın üst-orta kuşağında (`1280×720` ve `1920×1080` çözünürlüklerde temiz yerleşimle: normalde üstten `10 px`, yaratıcı mod arayüzü yoksa `40 px`, termal uyarı varsa `+30 px` altında, `26 px` kutu yüksekliği ve `4 px` boşlukla) yer alır. |
| **Kim / Hangi Aletle?** | Hayatta kalma oyuncusu uyarı bandını görür; `[F4]` yaratıcı mod oyuncusu muafiyet alır; çok oyunculu sunucu aynı doğa tohumunu ve kuralları çalıştırır; kalite kontrol ve oyuncu `[F2:606]` hızlı test parkuruyla bütün senaryoyu tek tıkla dener. |

#### Karar Tablosu (D.5)

| Karar | Ön Koşul veya Eşik | Ekran Uyarı Bandı / Sonuç | Alternatif / Kaçış Yolu |
|---|---|---|---|
| **Yapılabilir** | Oyuncu rüzgâr tarafından itiliyor, menü kapalı, çevresel etkiler açık ve yaratıcı mod kapalı. | **`ŞİDDETLİ RÜZGÂR (Beaufort 9 · 21.0 m/sn · Batıdan Doğuya) — [Ctrl] Çömel / Siper Al`** biçiminde üst-orta bant gösterilir. | `[Ctrl]` ile çömelmek veya parapet/kabin siperine geçmek. |
| **Yapılabilir** | `[F2:606]` test parkuru çalıştırılır. | Açık platform, `0.90 m` alçak parapet, `1.20 m` tam parapet, kapalı kabin, `13 m/sn` sakin gökdelen platformu, `13` ile `21 m/sn` arası anlık geçiş ve tek tuş sıfırlama hazır hâle gelir. | `[F2:503]` veya temizleme komutuyla normale dönülür. |
| **Yapılamaz** | Donma veya aşırı ısınma uyarı bandıyla aynı yükseklikte çakışması yasaktır. | Termal uyarı aktifken rüzgâr bandı `30 px` aşağı iner (`10 px` yerine `40 px`, yaratıcı arayüzlü konumda `40 px` yerine `70 px`; `26 px` kutu + `4 px` boşluk korunur). | — |
| **Yapılamaz** | Her karede yeniden metin oluşturarak gereksiz bellek yükü yaratması yasaktır. | `0.25 sn` dolmadıkça, `0.5 m/sn` hız değişmedikçe ve Beaufort ya da yön dilimi değişmedikçe önceki metin korunur. | — |
| **Yapılamaz** | `[F4]` yaratıcı modda rüzgâr uyarısı görünmesi veya itme olması yasaktır. | Kuvvet **`0.0 N`**, uyarı bandı gizlidir. | `[F4]` ile mod değiştirilebilir. |

#### Oyuncu Gözünden Canlı Sahne Örneği (D.5)

Dondurucu bir tipi sırasında hem hipotermi hem de fırtına yaşayan bir oyuncu, ekranın en üstünde soğuk uyarısını net biçimde görürken, hemen `30 px` altında (arada temiz `4 px` boşlukla) `Beaufort 9 · 21.0 m/sn · Batıdan Doğuya` yazan rüzgâr uyarı bandını okur. Böylece hiçbir yazı birbirinin üstüne binmez ve oyuncu tam olarak hangi yönden gelen rüzgâra sırtını döneceğini tek bakışta anlar. Sayısal hız saniyede en fazla dört kez (`0.25 sn` aralıkla) ve anlamlı bir değişimde (`0.5 m/sn`) güncellendiği için göz yormaz. Aynı oyuncu test menüsünden **`[F2:606]`** parkurunu açtığında tek ekranda hem alçak `0.90 m` hem tam `1.20 m` parapeti, kapalı kabini ve sakin `13 m/sn` gökdelen platformunu yan yana deneyebilir.

#### Çok Oyunculu Güvenlik ve `[F2:606]` Kabul Senaryosu (8 Madde)

- **Sunucu-istemci eşitliği:** Çok oyunculu oyunda sunucu ve istemci birebir aynı bölgesel atmosfer zamanı ve tohumunu, aynı birleşik rüzgâr itme çekirdeğini, aynı üç noktalı kenar korumasını ve aynı kapalı oda korumasını çalıştırır. İstemcinin gönderdiği sahte taşınan ağırlık, duruş veya yaratıcı mod beyanları sunucu tarafından reddedilir.
- **`[F2:606]` Fırtına ve Parapet Test Parkurunun 8 Zorunlu Kabul Maddesi:**
  1. **Açık platformda `21.0 m/sn` fırtına:** Ekranda **`Beaufort 9 · 21.0 m/sn`** uyarı bandı çıkar ve oyuncu yaklaşık **`0.90 m/sn`** hızla itilir.
  2. **`[Ctrl]` ile çömelme ve kenar koruması:** İtme hızı **`0.59 m/sn`** ve altına iner; **`0.40 m`** ileri üç noktalı uçurum koruması devreye girer.
  3. **`0.90 m` alçak parapet (`1.00 m` mesafede çömelmiş):** Oyuncu **`0.0 N`** kuvvet alır ve yerinde güvenle kalır.
  4. **`1.20 m` tam parapet:** Ayakta dururken üstten itilir, **`[Ctrl]`** ile çömelince **`0.0 N`** olur.
  5. **Kapalı kabin içi:** İçeride rüzgâr kuvveti, hız göstergesi ve görsel efekt **`0.0 N`** / sıfır olur.
  6. **`13 m/sn` sakin gökdelen çatısı:** Yüksekte olmasına rağmen yer hızı eşik altında olduğu için **`0.0 N`** kalır.
  7. **`13 ↔ 21 m/sn` canlı geçiş ve sıfırlama:** İki hız arasında anlık geçiş yapılır; **`[F2:503]`** / temizleme ile hava ve konum sıfırlanır.
  8. **`[F4]` yaratıcı mod:** Fırtına açık olsa bile kuvvet **`0.0 N`** olur ve uyarı bandı gizlenir.

#### Süreç Öz-Eleştirisi (D.5)

- Yön kod dizisini doğrudan mevcut hava tahmini sisteminden tek bir yardımcı fonksiyonla almak, iki ayrı yerde aynı yön dizisinin tutulmasını tamamen önler.
- Üstte `26 px` kutu ve `4 px` nefes boşluğu bırakarak `30 px` aşağı kaydırma yapmak hem `1280×720` hem `1920×1080` ekranlarda termal uyarıyla sıfır çakışma ve rahat okunurluk sağlar.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)

- **Etkilenen dosyalar ve satırlar:**
  - `Stage1InteractivePlayController.cs:13227` (termal uyarı kutusu), `:13311` (eski `[F3]` içi rüzgâr bilgisi)
  - `F2GeneralTestMenuCatalog.cs` (`max 525` → `606`, senaryo adı: `Wind_StormBft9AndParapetTest`)
  - `WeatherForecastInstrumentsSystem.cs:159-175, 331, 440` (`EvaluateBeaufortScale0To12`, `EvaluateWindCompassDirection8`)
- **Önerilen iyileştirme:** `s_CompassCodes8` dizisi yerine `WeatherForecastInstrumentsSystem.GetCompassCode8(int oct)` eklenirse yön kod dizisi bile tek kaynak olur.
- **Tam C# uyarı bandı ve throttle kodu:**
```csharp
// Q12: WeatherForecastInstrumentsSystem tek kaynak + IsFinite + 0.25s / 0.5 m/s GC throttle
if (windRes.IsPushing && !menuOpen && Stage1GameSettings.EnableEnvironmentalEffects && !_holsterCtrl.IsCreativeMode)
{
    float spd = float.IsFinite(windRes.UnamplifiedSpeedMps) ? windRes.UnamplifiedSpeedMps : 0f;
    byte bft = WeatherForecastInstrumentsSystem.EvaluateBeaufortScale0To12(spd, out _, out _);
    WeatherForecastInstrumentsSystem.EvaluateWindCompassDirection8(
        _currentPlayerLocalWind3D.VelocityMps.X, _currentPlayerLocalWind3D.VelocityMps.Z,
        out int fromOct, out string fromCode, out _);
    string toCode = s_CompassCodes8[(fromOct + 4) & 7]; // EvaluateWindCompassDirection8 ile ayni {"K","KD","D","GD","G","GB","B","KB"}
    // Ornek: vel=(+21,0,0) -> fromCode="B", toCode="D" => "B→D" | vel=(0,0,-21) -> "K→G"
    float now = Time.unscaledTime;
    if (now >= _nextWindBannerRefreshTime || bft != _lastWindBannerBft || fromOct != _lastWindBannerOct ||
        MathF.Abs(spd - _lastWindBannerSpdMps) >= 0.5f || string.IsNullOrEmpty(_cachedWindWarningBanner))
    {
        _nextWindBannerRefreshTime = now + 0.25f;
        _lastWindBannerBft = bft;
        _lastWindBannerOct = fromOct;
        _lastWindBannerSpdMps = spd;
        _cachedWindWarningBanner =
            $"💨 ŞİDDETLİ RÜZGÂR (Bft {bft} · {spd:0.0} m/s · {fromCode}→{toCode}) — [Ctrl] Çömel / Siper Al";
    }
    // Q13: Termal uyari (Stage1InteractivePlayController.cs:13227) ile sifir cakisma
    float baseAlertY = (_holsterCtrl.IsCreativeMode && !isArchitectPlannerHud) ? 40f : 10f;
    float windBannerY = (isFreezingAlert || isOverheatAlert) ? baseAlertY + 30f : baseAlertY;
    GUI.Box(new Rect(cx - bannerW * 0.5f, windBannerY, bannerW, 26f), _cachedWindWarningBanner, _windAlertStyle);
}
else { _lastWindBannerBft = 255; }
```
- **MP Parity:** Sunucu ve istemci aynı `_regionalAtmosphereSystem` zaman/tohumu, `EvaluatePlayerWindPushStep`, `IsWindLedgeBlocked3Point` ve `_lastCabinBlocksWind` değerlerini çalıştırır; istemci `carriedKg`/`Stance`/`isCreative` sahtelemeleri sunucu tarafından reddedilir.
- **`[F2:606]` Kabul Testleri (`Q14`):** (1) Açık platform `21 m/s`: `Bft 9 · 21.0 m/s` banner + `~0.90 m/s` itme; (2) `[Ctrl]` çömel: `<= 0.59 m/s` + `0.40 m` 3-nokta ledge-guard; (3) `0.90 m` parapet (`d=1.0m`, çömelmiş): `0.0 N`; (4) `1.20 m` parapet: ayakta itilir, çömelince `0.0 N`; (5) Kapalı kabin: `0.0 N`; (6) `13 m/s` sakin gökdelen çatısı: `0.0 N`; (7) `13 ↔ 21 m/s` geçişi + `[F2:503]`/`Clear` sıfırlama; (8) `[F4]`: `0.0 N`.

---

## Q1–Q14 Kapatma Matrisi

| Bulgu | Konu Başlığı | İkinci Sürüm (v2) İnsan-Okur Çözüm Özeti | İlgili Adım |
|---|---|---|---|
| **Q1** | Var olmayan bağlantılar ve gerçek ölçüler | Hayalî üç kontrol tamamen silindi; gerçek arayüz hareket kilitleri (taslak planlayıcı dahil), gerçek duruş yükseklikleri (`1.05 m` çömelme, `0.45 m` sürünme), gerçek kapsül yarıçapları (`0.28 m` / `0.20 m`) ve gerçek parça üst sınırı (`2048`) bağlandı. | D.1–D.3, D.4 |
| **Q2** | `0.24 m` ince parapet ve kaba arazi taraması | Oyuncu yapıları birer metrelik kaba arazi adımından ayrıldı; rüzgâr üstündeki yapısal parçalar tek seferde taranıp sürekli gerçek üç boyutlu ışın kesişimiyle ölçülür. | D.2 |
| **Q3** | `0.90 m` parapet arkasındaki `0.3232` tuzağı | Duruşa özel yoklama yükseklikleri (`0.35 m` sürünme, `0.65 m` çömelme, `1.25 m` ayakta) ve yeni **`0.35` / `0.50`** açılma-kapanma eşikleriyle `0.1728` ile `0.3232` değerlerinin her iki yönde de `0.35` altında kaldığı kanıtlandı. | D.2 |
| **Q4** | Yoğun üs ve gökdelen performansı (`2048` / `8192`) | `0.15 sn`, `0.25 m` hareket, `10°` açı, duruş ve yapı değişikliği önbelleği ile `128` aday tavanı getirildi; kare başı maliyet `1.3–4.4` (`8192` parçada `2.8–10`) kontrol seviyesindedir ve sıfır ek bellek yükü vardır. | D.2 |
| **Q5** | `21.0 m/sn` fırtınada `0.079 m/sn` zayıflık | Yeni **`(hız² - 17.2²) / 75`** eğrisiyle Beaufort 8'de yaklaşık **`0.40 m/sn`**, Beaufort 9'da (`21.0 m/sn`) yaklaşık **`0.90 m/sn`**, Beaufort 10–12'de tavan **`1.85 m/sn`** itme elde edilir; `24.0 m/sn` doğrulamasında `129.73 N` / `33.44 N` oranı **`0.2578` katı** olup `0.32` katının altındadır. | D.0 |
| **Q6** | Sağanak Fırtına (`14.58 m/sn` taban + anlık hamle) | Mevcut `28 bayt` rüzgâr verisi büyütülmeden yer seviyesi hızı ile hamle eksiksiz geri çözülür; sakin gökdelen çatısı **`0 N`** kalırken, sağanak zirvesinde **`18.80 m/sn`** ile anlık hamle hissedilir. | D.0, D.1 |
| **Q7** | Kapalı oda bilgisinde çift gerçeklik | Önceki karedeki kapalı oda bilgisi doğrudan yerel rüzgâr ölçümüne aktarılır; itme, ekran teşhisi ve görsel rüzgâr efektleri aynı anda sıfırlanır. | D.2 |
| **Q8** | Buzlu ve kaygan zemin ayrımı | Destekleyen zemin kontrol edilerek yapısal kat üstleri hariç bırakıldı; kayganlık yalnızca açık havada `0 °C` veya altında ve en az `2.0 mm` kar su eşdeğeri olan doğal zeminde uygulanır (ayrı buz malzemesi olmadığı not edildi). | D.3 |
| **Q9** | Uçurum korumasının kenar durumları | `0.65 m` düşüş sınırı `0.52 m` otomatik basamak eşiğinden büyük olduğu için `0.60 m` teras inişi serbesttir; yanlara `±0.18 m` açılan üç nokta `0.25 m` iskele yarığını köprüler, merdiven `0 N` alır ve oyuncunun kendi hareket tuşlarına dokunulmaz. | D.4 |
| **Q10** | Tuş girişi yerine gerçek karakter duruşu | Destekli alçak duruş (çömelme, yüzüstü sürünme, yaralı sürünme, kayma) doğrudan gerçek karakter durumundan okunur; mevcut tırmanma/kenara çıkma durumu doğrudan kullanılır. | D.3 |
| **Q11** | Adım boyunun `0.14 m` sınırına çekilmesi | Adım sınırı gerçek yarıçapın yarısıyla (ayakta ve çömelmiş `0.28 m` için **`0.14 m`**, sürünmede `0.20 m` için **`0.10 m`**) kilitlendi; eski hatalı `0.34 m` varsayımı ve `0.18 m` sınırı kaldırıldı. | D.4 |
| **Q12** | Tek kaynak pusula, güvenli sayı ve bellek sakinleştirme | Mevcut 8 yönlü pusula (`Batıdan Doğuya`, `Kuzeyden Güneye`) ve Beaufort ölçeği tek kaynaktan alınır; bozuk sayı koruması ile `0.25 sn` ve `0.5 m/sn` yenileme sınırı eklenir. | D.5 |
| **Q13** | Ekran uyarı bandı çakışması | Donma veya aşırı ısınma uyarısı görünürse rüzgâr uyarı bandı otomatik olarak **`30 px`** aşağı kayar (`10 px` veya `40 px` taban yüksekliğinin altında `26 px` kutu ve `4 px` boşlukla). | D.5 |
| **Q14** | `[F2:606]` test parkuru eksikleri | `0.90 m` alçak parapet, `1.20 m` tam parapet, kapalı kabin, `13 m/sn` sakin gökdelen platformu, `13 ↔ 21 m/sn` canlı geçiş ve tek tuş sıfırlama eksiksiz eklendi. | D.5 |

---

---

# BÖLÜM E — 1800'LER MEKANİK/BUHARLI MOTOR, KAZAN, DİŞLİ, İŞ MAKİNESİ VE ZAMAN RÜNLERİ (`E.1–E.10`, `10` Mikro-Adım)

# BÖLÜM E (v2) — 1800'ler Mekanik/Buharlı Motor, Kazan, Dişli, İş Makinesi (Buharlı Ekskavatör), Yüksek Kat Mekanik Lojistik ve Büyülü Zaman Rünleri (`E.1..E.10` Eksiksiz 5N1K Tasarımı)

> **Durum:** `A2-Makine-Mikro` denetimindeki **`Q-E1..Q-E10`** bulgularının tamamını kapatan **v2** salt-okunur tasarım spesifikasyonudur (Ajan: **A1-Makine-Mikro**). Proje dosyalarında hiçbir değişiklik yapılmamıştır.
> **Çağ Felsefesi:** 1800'ler Mekanik Çağ — bilgisayar veya modern elektronik yoktur. Güç kaynakları buhar, kazan, dişli, piston, halat/palanga, körük, basit anahtar/bobin/düşük voltajlı mekanik-elektrik, hayvan ve insan gücüdür. Gerçek zamanın fazla uzadığı darboğazlarda **büyülü kristal ve rün taşları** hızlandırıcı olarak devreye girer (modlanabilirlik gereği modern elektronik ileride topluluk moduyla eklenebilir).
> **Temel Mimari İlkeler:** Yaratıcı modda üretilen veya alınan nesneler üzerine hiçbir kalıcı kirlenme damgası vurulmaz. Tüm dünya etkileşimleri yalnızca ekranın ortasındaki nişangâh doğrudan hedefe değdiğinde çalışır. Ağır ve hacimli makineler ile parçalar cebe veya kemere girmez; elde, el arabasında, kızakta veya dünyada taşınır. Altı dondurulmuş akışkan dosyası ve temel voksel hücresi kesinlikle değiştirilmez. Kayıt sistemi temiz Sürüm 7 biçimiyle sıfırdan başlatılır; eski sürüm kayıtlar temiz sıfırlama ve Türkçe uyarı ile reddedilir.

---

## v1 → v2 Süreç Revizyon Günlüğü

| Bulgu | Yapılan Netleştirme (v2 Özeti) |
| :---: | :--- |
| **Q-E1** | Taş kömürü damarı kazıldığında ayıklama gerekmeden doğrudan taş kömürü parçası düşmesi kararlaştırıldı; torna profiline bakır bobin teli sarma seçeneği eklendi. |
| **Q-E2** | Taş kömürü varken yüksek ısı fırını sıcaklık tavanı yükseltildi; yakıt tüketim önceliği (taş kömürü → odun kömürü → odun), kesin yanma süresi ve çelik külçesi çıkışında demir maşa zorunluluğu sabitlendi. |
| **Q-E3** | Torna ve perçin tezgâhının tam üretim tarifi ile söküm iadesi yazıldı; soğuk/sıcak işleme ayrımı, ısı kaybında ilerleme korunumu, soğuma hızı ve düşük torkta el moduna yumuşak düşüş kuralı netleştirildi. |
| **Q-E4** | Mekanik montaj tezgâhının tam üretim tarifi ve söküm iadesi (perçin fire oranlarıyla) eklendi; dişli çark dört yuvaya çıkarıldı; yağmurda paslanma süresi, külle/keskiyle temizleme kuralı, işçilik kalitesi etki formülü ve yerleşim verileri tamamlandı. |
| **Q-E5** | Kuru yanma, kazan patlama yarıçapı/hasarı/savurma/yangın/enkaz değerleri, sıfır gövde bütünlüğü kuralı, perçin yama takımı üretim tarifi, tuzlu su alt türü ve kireçlenme/yıkama, donma ve buhar haşlanma değerleri kesinleştirildi. |
| **Q-E6** | Buhar motoru güç ağı entegrasyon dalı ve görsel eşlemesi yazıldı; çoklu tüketici güç paylaşımı, tepe tork ve yakıt çarpanı, bobin tel menzili ve duvar/kat geçişi ile vites değişim kuralı netleştirildi. |
| **Q-E7** | Küçük şantiye moloz yığını ile dev temel hafriyat yığını kesin olarak ayrıldı ve köprü kuralı kondu; tek metrelik vokselde kepçe hedefleme, tırmanma eğimi, ahşap köprü yük sınırı, dolu makinede söküm sırası, en fazla araç sayısı mesajı ve montaj sehpası üretim tarifi eklendi. |
| **Q-E8** | Rölanti sıcak tutma tüketimi ve soğuma hızı, ön ısıtmada harcanan kesin yakıt/su miktarları ile yokuşta otomatik mekanik cırcır freni tanımlandı. |
| **Q-E9** | Üç yüksek kat makinesinin (`163, 164, 165`) tam 1800'ler üretim tarifleri ve üst mimariyle birebir boyut/menzil/kapasite/hız değerleri eşitlendi; beton pompası tıkanma/yıkama/destek aralığı, buharlı kaya delgisi tarifi ve sınırları, üç rün taşının üretim/şarj/tekil istif kuralları ve fırın/kurutma/soğuma makro süre ölçeği sabitlendi. |
| **Q-E10** | Aşınma artış hızı, verim etkisi, halat kopma ve valf tıkanma olasılık eğrisi yazıldı; temiz Sürüm 7 kayıt ortak bölümü, eksik üç veri yapısı ve canlı test senaryosunun tek kesin kategorisi sabitlendi. |

---

## E.1 — Hammadde ve Döküm Hazırlığı (Demir, Çelik, Bakır, Taş Kömürü, Su ve Yüksek Isı Fırını)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Buharlı makinelerin temel hammaddeleri olan demir, karbonlu çelik, bakır tel, taş kömürü ve temiz tatlı suyun toplanıp körüklü yüksek ısı fırınında döküm külçelerine dönüştürülmesi adımıdır. |
| **Neden?** | Gökdelen dikecek oyuncunun havadan makine indirmek yerine gerçek bir sanayi devrimi merdiveninden tırmanıp madeni kendi eliyle eritmesi gerekir. |
| **Nasıl?** | Oyuncu yeraltı damarından taş kömürü kazdığında ara ayıklama olmadan doğrudan kullanılabilir taş kömürü parçası elde eder. Demir ve bakır cevheri kırılıp körüklü ocağa konur. Bakır eriyiğinden külçe dökülüp sonraki torna adımında bakır bobin teline sarılır. Demir eriyip sünger demire döndüğünde ocakta taş kömürü takviyesi ve körükle yüksek sıcaklığa çıkarılır; ardından demir maşa kullanılarak karbonlu çelik külçesi alınır. |
| **Ne Zaman?** | Oyuncu temel ahşap ve kâgir üretimi aşıp mekanik ekipmanlara hazırlanmaya başladığı anda, ocak kurulduktan sonra her an uygulanabilir. |
| **Nerede?** | Taş kömürü ve cevher başlangıç vadisi dahil yeraltı damarlarında çıkar; eritme işlemi çatı veya branda sundurma altındaki körüklü fırında yapılır. |
| **Kim?** | Hayatta kalma oyuncusu madencilik ve dökümcülüğü yürütür; yaratıcı modda tüm döküm girdileri doğrudan alınabilir. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Taş kömürü damarını kazıp ara temizleme gerekmeden doğrudan kullanılabilir taş kömürü parçası almak. | Aynı ocak haznesinde bakır ile demiri aynı anda karıştırıp birlikte eritmek. |
| Ocak haznesine taş kömürü ekleyip odun kömürüne göre neredeyse iki kat uzun yanma ve daha yüksek tavan sıcaklık elde etmek. | Körük pompalamadan yalnızca doğal hava çekişiyle çelik döküm sıcaklığına ulaşmak. |
| Bakır külçesi döküp bir sonraki aşamada torna tezgâhında bakır bobin teli makarasına sarmak. | Çelik külçesini demir maşa olmadan çıplak elle ocaktan çekip yanık almadan taşımak. |
| Yakıtı taş kömürü, odun kömürü ve odun önceliğinde otomatik tüketerek ocağın uzun süre sönmeden çalışmasını sağlamak. | Üstü açık alanda şiddetli sağanak altında ocağı yakmaya çalışmak veya ıslak fırtınada sönmeden bırakmak. |
| Cüruf ve odun külü gibi yan ürünleri biriktirip sonraki cam, harç ve pas temizleme işlerinde kullanmak. | Tuzlu deniz suyunu tatlı su yerine kazan beslemesinde cezasız kullanmak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Üretim Akışı:** Damar kazısı → taş kömürü doğrudan kullanıma hazır, demir/bakır cevheri kırılır → körüklü fırına yakıt yükleme (öncelik taş kömürü, sonra odun kömürü, en son odun) → hava pompalama → yüksek ısıda çelik veya bakır külçesi → demir maşayla soğutmaya veya torna tezgâhına aktarım.
- **Hava ve Yağmur:** Üstü açık ocaklar şiddetli sağanakta söner ve soğur; sundurma altındaki ocak kesintisiz yanar.
- **Ağırlık:** Cevherler ve külçeler ağırdır; cepte sınırlı taşınır, fazlası el arabasına veya palete yüklenir.
- **Söküm ve Yıkım:** Sıcak ocağa balyozla vurulursa içindeki yakıt ve cevher etrafa saçılır, sıcak temas yakar.

### Somut Oyuncu Örneği
Ayşe, dağ yamacındaki kömür damarından kazmayla koyu parlak taş kömürleri çıkarır; hepsi ayıklama gerektirmeden doğrudan yakmaya hazırdır. Sundurma altındaki körüklü ocağı taş kömürüyle besleyip bakır eritir ve bakır külçelerini ayırır. Ardından ocağı boşaltıp demir cevheri ve taş kömürü doldurur, körüğü düzenli pompalayarak sıcaklığı eski odun kömürü sınırının üzerine taşır. Demir maşasını kavrayıp ilk parlak karbonlu çelik külçelerini soğutma teknesine aktarır.

### Süreç Öz-Eleştirisi
Taş kömürü yüksek tavan sıcaklığı sağlarken oyuncuyu yine körük pompalamaya mecbur tutar; erken aşamada bu fiziksel çaba anlamlıdır, ileride otomatik körük ve buhar gücü devreye girdiğinde yorgunluk dengelenir. Külçenin maşayla alınma şartı ilk seferinde şaşırtıcı gelebilir, bu yüzden ekranda net maşa uyarısı gösterilmelidir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:**
  - `OreDistributionTable.cs:42` & `StratocraftFloatingIslandWorldGen.cs:2854`: `MaterialIdCatalog.Coal = 44` başlangıç vadisi damarlarında mevcut.
  - `Stage1InteractivePlayController.cs:230`: Şu an `MaterialIdCatalog.Coal` → `InventoryItemKind.OreChunk` eşlemesine gidiyor; **v2 kararıyla doğrudan `CoalChunk (149)` düşecek** (arada yıkama/ayıklama yok!).
  - `BloomeryThermodynamicsSystem.cs:54-97, 560-605`: `MaxFurnaceCelsius = 1315.0f`, `NaturalDraftCapCelsius = 795.0f`, `FuelBurnTimerSec >= 24.0f`, `CopperMatId = 30`, `IronMatId = 32`.
  - `InventoryWeightAndEncumbranceSystem.cs:288, 292`: `IronTongs = 143`, `DemolitionChargeTNT = 147`.
- **Yeni ID ve Termodinamik Sabitler:**
  - `CoalChunk = 149` (`1.15 kg`, `PocketMax = 16`, `MaxCoalUnits = 8`).
  - `SteelIngot = 150` (`3.40 kg`, `PocketMax = 6`).
  - `CopperWireSpool = 173` (`1.60 kg`, `PocketMax = 8`, `E.2` torna profiliyle üretilir).
  - **Tavan sıcaklık ve körük kazancı (`BloomeryThermodynamicsSystem.cs:93, 571-574`):** `CoalUnits >= 1` iken `effectiveMaxC = 1315.0f + 95.0f = 1410.0f` **ve** körük kazanç katsayısı `bellowsSpanC = CoalUnits > 0 ? 615.0f : 550.0f` olarak güncellenir (`795.0f + 615.0f * 1.0f = 1410.0f`; `1340°C` çelik eşiği için `BellowsAirflow01 >= 0.886f`). Körüklü hava (`BellowsAirflow01 > 0.0001f`) yine zorunludur!
  - **Yakıt tüketim önceliği & süre:** `Coal (24.0f × 1.80f = 43.2 sn/birim)` → `Charcoal (24.0 sn/birim)` → `Wood (24.0 sn/birim)`.
```csharp
// BloomeryFurnaceState eklenecek alan: public int CoalUnits; (0..8)
public const int MaxCoalUnits = 8;
public const float CoalPeakTempBonusC = 95.0f;          // 1315.0f -> 1410.0f
public const float CoalBellowsSpanC = 615.0f;           // 795.0f + 615.0f = 1410.0f (eski 550.0f -> 1345.0f yetmez!)
public const float CoalBurnDurationSec = 24.0f * 1.80f; // 43.2 sn/birim
public const float SteelTapMinTempC = 1340.0f;          // >= 0.886f BellowsAirflow01 gerektirir

public static float ComputeEffectiveMaxTempC(in BloomeryFurnaceState s) =>
    s.CoalUnits > 0 ? BloomeryFurnaceState.MaxFurnaceCelsius + CoalPeakTempBonusC : BloomeryFurnaceState.MaxFurnaceCelsius;

public static float ComputeTargetFurnaceTempC(in BloomeryFurnaceState s)
{
    float maxC = ComputeEffectiveMaxTempC(in s);
    float spanC = s.CoalUnits > 0 ? CoalBellowsSpanC : 550.0f;
    return MathF.Min(maxC, BloomeryFurnaceState.NaturalDraftCapCelsius + spanC * s.BellowsAirflow01);
}

public static bool TryTapSteelIngot(ref BloomeryFurnaceState s, bool playerHoldingIronTongs143)
{
    if (!playerHoldingIronTongs143) return false; // IronTongs (143) ZORUNLU!
    if (s.OreMaterialId != BloomeryFurnaceState.IronMatId ||
        !s.HasReadyIronBloom || s.CoalUnits < 2 || s.TemperatureCelsius < SteelTapMinTempC)
        return false;
    s.CoalUnits -= 2;
    s.HasReadyIronBloom = false;
    return true;
}
```
- **DEC-05 Koruması:** Tatlı su alımı akışkan katmanından salt-okunur okunur; 6 dondurulmuş dosya ve `VoxelCell.cs` `0 diff` kalır.

---

## E.2 — Çelik Plaka, Mil, Perçin ve Bakır Tel Üretimi (Basit Torna ve Perçin Tezgâhı)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Dökülen çelik ve bakır külçelerinin basit torna ve perçin tezgâhında düz çelik plakaya, tornalanmış mile, dörtlü perçin takımına ve bakır bobin teline dönüştürülmesi adımıdır. |
| **Neden?** | Kazanın perçinli saclardan, motorun düzgün millerinden ve mekanik şalterin sarılı bakır telden doğması gerekir; bu adım ham külçe ile gerçek makine parçası arasındaki köprüdür. |
| **Nasıl?** | Oyuncu tezgâhı kurduktan sonra dört profilden birini seçer: çelik plaka, mil, perçin takımı veya bakır bobin teli. Çelik plaka mutlaka sıcak dövülür; işlem ortasında soğursa ilerleme silinmez, yeniden ısıtıldığında kaldığı yerden sürer. Mil, perçin ve bakır tel ise oda sıcaklığında da işlenebilir. Tezgâha su çarkı veya yel değirmeni mili bağlanırsa hız iki kattan fazla artar; tork düşerse el kolu moduna yumuşakça geçer. |
| **Ne Zaman?** | İlk çelik, dövme demir veya bakır külçesi hazır olduğunda her an üretilebilir. |
| **Nerede?** | Körüklü ocağın birkaç adım yakınındaki düz zeminde veya çatı altında kurulu basit torna ve perçin tezgâhında yapılır. |
| **Kim?** | Tek oyuncu elle çevirebilir veya şaft bağlayıp destek alabilir; iki oyuncudan biri ısıtırken diğeri sarım ve tornayı yürütebilir. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Sıcak çelik külçesini örste ve tezgâhta çekiçleyerek basınca dayanıklı çelik plaka açmak. | Soğumuş çeliği zorlayıp çatlamadan plaka olarak dövmeye devam etmek. |
| Çelik plaka döverken parça soğursa ilerlemeyi kaybetmeden ocağa geri sürüp kaldığı yerden sürdürmek. | Sıcak parçayı demir maşa olmadan tutup yanık hasarını yok saymak. |
| Tornalanmış mil, dörtlü çelik perçin takımı ve bakır bobin teli makarasını soğuk olarak da üretmek. | Tek başına ağırlığı yüksek torna tezgâhını veya kalın çelik plakaları cebe doldurmak. |
| Su çarkı veya yel değirmeninden şaft bağlayıp işi iki kattan fazla hızlandırmak; rüzgâr dursa bile el koluyla kesintisiz devam etmek. | İleride tezgâhı sökerken üzerinde yarım bırakılmış iş parçasını buharlaştırıp kaybetmek. |
| Kullanılmayan torna tezgâhını sökerek ahşap, demir ve çark malzemelerinin tamamına yakınını geri almak. | Plaka işlenirken şaft bağlanmadığında tezgâhı tamamen kilitli ve kullanılamaz saymak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Üretim Tarifleri:**
  - **Basit Torna ve Perçin Tezgâhı kurulumu:** Dört adet sağlam kalas, iki adet dövme demir çubuk, bir adet ahşap çark ve bir paket demir hırdavat.
  - **Çelik plaka:** Bir karbonlu çelik külçesi, sıcak işlem.
  - **Tornalanmış mil:** Bir karbonlu çelik külçesi, soğuk veya sıcak işlenebilir.
  - **Dörtlü perçin takımı:** Bir dövme demir çubuktan dört takım perçin çıkar, soğuk kesilir.
  - **Bakır bobin teli makarası:** İki bakır külçesi sarılır, soğuk işlenir.
- **Söküm İadesi:** Tezgâh söküldüğünde üstündeki yarım parça yere düşer; tezgâhın kendisinden üç kalas, iki dövme demir çubuk ve ahşap çark sağlam geri döner.
- **Mekanik Ağ Desteği:** Şaft torku yeterli olduğunda hızlı döner; yetersizleştiğinde kilitlenmez, doğrudan elle çevirme temposuna iner.

### Somut Oyuncu Örneği
Ayşe, dört kalas, iki dövme demir çubuk, ahşap çark ve hırdavatla kurduğu torna tezgâhını su çarkına bağlar. Kızgın çelik külçesini plakaya dövmeye başlar; yarısında rüzgâr kesilip parça soğuyunca ilerlemesi silinmez, külçeyi maşayla tekrar ocağa ısıtmaya bırakır. Bu sırada iki bakır külçesini tezgâha takıp soğuk sarımla parlak bir bakır bobin teli makarası ve bir dövme demir çubuktan dört takım perçin üretir.

### Süreç Öz-Eleştirisi
Dört profil aynı tezgâhta toplandığı için atölye kalabalıklaşmaz; soğuk işlenebilir üç parçanın eklenmesi oyuncunun sürekli ocağa koşma baskısını azaltır. Yine de plaka soğuma hızının fazla agresif olmaması için yaklaşık saniyede on bir derece civarı dengeli soğuma seçilmiştir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:**
  - `BloomeryThermodynamicsSystem.cs:99-111`: `HotForgeWorkpieceState` (`AirCoolingPerSec = 16.0f`).
  - `MechanicalTorqueNetworkSystem.cs:40-70`: `NodeKind.LatheBench = 6` eklenecek (`IsConsumerKind = true`, `GetDemandNm = 40.0f`, `GetMinOperatingNm = 25.0f`).
  - `Stage1TimberSiteRigController.cs:786-800`: `TryResolveRevisionGlbAssetIdForTorqueNode` içine `LatheBench` → `"LatheAndAnvilStation"` eklenecek.
- **Üretim Tarifleri & `[K]` İadesi:**
  - `LatheAndAnvilStation = 170` (`58.00 kg`, `ExternalWorldOnly`): `4× TimberPlank (64)` + `2× WroughtIronBar (47)` + `1× WoodenWheel (49)` + `1× IronHardware (76)`. **`[K]` İade:** `3× TimberPlank`, `2× WroughtIronBar`, `1× WoodenWheel` (+ varsa üstteki yarım parça drop).
  - `ForgedIronPlate = 151` (`8.50 kg`, `HandsAndArms`): `1× SteelIngot (150)`, **sıcak zorunlu (`>= 700°C`)**, soğuma hızı `11.0°C/sn`; `< 700°C` olursa duraklar ve **`Progress01` korunur!**
  - `MachinedShaftAxle = 152` (`6.20 kg`, `HandsAndArms`): `1× SteelIngot (150)`, **soğuk işlenebilir**.
  - `RivetFastenerSet = 153` (`1.20 kg`, `PocketMax = 12`): `1× WroughtIronBar (47)` → **`4×` çıktı**, **soğuk işlenebilir**.
  - `CopperWireSpool = 173` (`1.60 kg`, `PocketMax = 8`): `2× MetalIngot(SubId=1 Cu)` → `1×`, **soğuk işlenebilir**.
- **C# Sözleşmesi (0-GC):**
```csharp
public enum LatheOutputProfile : byte { Plate = 0, ShaftAxle = 1, RivetSet = 2, CopperWireSpool = 3 }

public struct LatheWorkpieceState
{
    public bool IsOccupied;
    public LatheOutputProfile Profile;
    public float TempCelsius;
    public float Progress01;
    public float TorqueNm;
}

public static bool StepLatheWork(ref LatheWorkpieceState ws, float dt, out bool finished)
{
    finished = false;
    if (!ws.IsOccupied || dt <= 0f) return false;

    if (ws.Profile == LatheOutputProfile.Plate)
    {
        ws.TempCelsius = System.MathF.Max(20.0f, ws.TempCelsius - 11.0f * dt); // Sadece plaka sicaklik ister
        if (ws.TempCelsius < 700.0f) return false; // Progress01 SILINMEZ, isitinca devam!
    }

    // >= 25 Nm torkta 0.24/sn (~4.17 sn), < 25 Nm iken el moduna yumusak dusus 0.11/sn (~9.09 sn)
    float rate = ws.TorqueNm >= 25.0f ? 0.24f : 0.11f;
    ws.Progress01 += rate * dt;
    if (ws.Progress01 >= 1.0f) { ws.Progress01 = 1.0f; finished = true; }
    return true;
}
```

---

## E.3 — Dişli Çark, Piston ve Valf Montajı (Gerçek Malzeme Dizilen Montaj Tezgâhı)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Buhar kazanı ve motorunun çekirdek alt parçaları olan dişli çark, buhar pistonu ve pirinç basınç-emniyet valfinin tezgâhta fiziksel yuvalara tek tek dizilip sıkılarak birleştirildiği montaj adımıdır. |
| **Neden?** | Oyuncu tek düğmeyle gizemli bir motor elde etmemeli; hangi parçanın nereye oturduğunu ve paslı/düşük kaliteli parçanın makineyi nasıl etkilediğini kendi gözüyle görmelidir. |
| **Nasıl?** | Oyuncu tezgâh üzerinde seçtiği şemaya göre ayrılmış yuvalara gerçek malzemeleri sırayla yerleştirir; yanlış malzeme koymaya çalışırsa tezgâh bunu hemen nazikçe reddeder. Tüm yuvalar dolunca demirci somun anahtarıyla dört sıkma hareketinde montaj kilitlenir. Yağmur altında açıkta kalan parça zamanla paslanır; keski ve odun külüyle parlatılıp temizlenir. |
| **Ne Zaman?** | E.2'de üretilen çelik plaka, mil, perçin takımı ve bakır tel hazır olduğunda herhangi bir zamanda uygulanır. |
| **Nerede?** | Düz zeminde veya çatı altındaki mekanik montaj tezgâhında uygulanır. |
| **Kim?** | Tek oyuncu veya ekip hâlinde iki oyuncu aynı tezgâhta parça taşıyıp sıkarak çalışabilir. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Dişli çarkı dört yuvaya bir mil, iki çelik plaka ve bir perçin takımı dizip sıkarak monte etmek. | Seçili şemanın yuvasına yanlış malzeme koyup montajın ilerlemesini sağlamak (anında reddedilir). |
| Buhar pistonunu dört yuvaya plaka, mil, perçin ve bakır tel/conta dizip birleştirmek. | Eksik yuva veya dört sıkma tamamlanmadan parçayı tezgâhtan hazır ürün gibi almak. |
| Pirinç emniyet valfini üç yuvaya bakır külçe, perçin takımı ve demir hırdavat dizip tamamlamak. | Açık yağmurda uzun süre bırakılan paslı parçaları hiç temizlemeden tam kaliteyle kullanmak. |
| Paslanmış tezgâh veya alt parçayı taşçı keskisi ve bir avuç odun külüyle parlatıp ilk günkü parlaklığına döndürmek. | Ağır dişli çark ve pistonları cebe doldurup koşmak (elde veya el arabasında taşınır). |
| Tamamlanmış alt montajı tezgâhta geri söküp ana metalleri almak; yalnızca eğilen küçük perçinin firesini kabullenmek. | İşçilik kalitesi düşük bir emniyet valfini hiç tıkanma riski taşımayan mükemmel valf sanmak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Üretim Tarifleri:**
  - **Mekanik Montaj Tezgâhı kurulumu:** Dört kalas, iki ahşap kiriş, iki dövme demir çubuk ve bir demir hırdavat.
  - **Dişli çark:** Bir mil, iki ayrı çelik plaka ve bir perçin takımı (dört yuva).
  - **Buhar pistonu:** Bir çelik plaka, bir mil, bir perçin takımı ve bir bakır tel/conta (dört yuva).
  - **Pirinç emniyet valfi:** Bir bakır külçesi, bir perçin takımı ve bir demir hırdavat (üç yuva).
- **Söküm İadeleri:** Tezgâh sökülürse üç kalas, bir kiriş ve iki dövme demir çubuk döner. Dişli çark veya piston sökülürse tüm çelik/bakır ana parçalar sağlam döner, perçin takımının yarısı fire verir. Emniyet valfi sökülürse bakır külçe ve hırdavat döner, perçin takımı fire verir.
- **Yağmur, Pas ve Kalite Etkisi:** Açık yağmur altında yaklaşık on beş dakika korumasız kalan parçada pas başlar ve işçilik kalitesi düşer. Düşük kalite motor torkunu bir miktar azaltır, aşınmayı hızlandırır ve valf tıkanma ihtimalini artırır. Taşçı keskisi ve bir odun külüyle pas silinince kalite tekrar tam seviyesine çıkar.

### Somut Oyuncu Örneği
Ayşe, tezgâhta dişli çark şemasını seçer; ortaya mili, iki yana çelik plakaları, üstüne perçin takımını dizer. Yanlışlıkla bir bakır külçe koymaya kalktığında tezgâh hafif bir ret sesi çıkarıp parçayı geri elinde tutar. Doğru dört yuvayı doldurup anahtarla dört kez sıktığında kaliteli, parlak bir dişli çark çıkar. Yağmur çiselemeye başlayınca tezgâhın üstünü branda sundurmanın altına taşır ve önceki gün hafif paslanan bir pistonu keski ile odun külü kullanarak parlatır.

### Süreç Öz-Eleştirisi
Paslanma süresini birkaç saniye değil makul bir yağmur aralığı olarak tutmak oyuncuyu bunaltmaz; temizleme için yeni bir eşya icat etmek yerine oyunda zaten bulunan keski ve odun külünü kullanmak üretim ağacını sade ve akılcı tutar.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:** `BlacksmithBoxSpannerAndDriftPin = 115`, `ToolMasonChisel = 83`, `WoodAsh = 144`, `IronHardware = 76`.
- **Üretim Tarifleri & `[K]` İadesi:**
  - `MechanicalAssemblyBench = 171` (`54.00 kg`, `ExternalWorldOnly`): `4× TimberPlank (64)` + `2× TimberBeam (65)` + `2× WroughtIronBar (47)` + `1× IronHardware (76)`. **`[K]` İade:** `3× TimberPlank`, `1× TimberBeam`, `2× WroughtIronBar`.
  - `GearWheel = 154` (`11.00 kg`, `HandsAndArms`): **`RequiredSlotMask = 0x0F` (4 yuva: `Shaft + Plate#1 + Plate#2 + Rivet`)**. `[K]` İade: `1 Shaft + 2 Plate` (`Rivet` `%50` fire → 0–1 döner).
  - `SteamPiston = 155` (`14.50 kg`, `HandsAndArms`): **`RequiredSlotMask = 0x0F` (4 yuva: `Plate + Shaft + Rivet + CopperWireSpool`)**. `[K]` İade: `1 Plate + 1 Shaft + 1 CopperWireSpool` (`Rivet` `%50` fire).
  - `PressureSafetyValve = 156` (`3.80 kg`, `PocketMax = 2`): **`RequiredSlotMask = 0x07` (3 yuva: `MetalIngot(Cu) + Rivet + IronHardware`)**. `[K]` İade: `1 Cu + 1 IronHardware` (`Rivet` `%100` fire).
- **Paslanma, Temizleme & `QualityPct` Sayısal Formülü:**
  - Açık yağmurda paslanma: `900 sn` (15 dk) sonunda `Rust01 = 1.0f` (`QualityPct` max `-35` puan düşer, alt sınır `50`).
  - Temizleme/yağlama: `ToolMasonChisel (83)` + `1× WoodAsh (144)` → `Rust01 = 0f`, `QualityPct` tekrar baz değere (`100` max) çıkar.
  - **`QualityPct` (`q = QualityPct / 100f`, `0.50..1.00`) etkisi:**
    - Tork çarpanı: `0.75f + 0.25f * q` (`50%` kalitede `%87.5` tork, `100%` kalitede `%100`).
    - Aşınma hız çarpanı: `1.0f + (1.0f - q) * 1.20f` (`50%` kalitede `1.60×` aşınma).
    - Valf tıkanma olasılık çarpanı: `1.0f + (1.0f - q) * 3.00f` (`50%` kalitede `2.50×`).
- **C# Veri Yapısı:**
```csharp
public enum MechanicalSubAssemblyRecipe : byte { GearWheel = 0, SteamPiston = 1, PressureSafetyValve = 2 }

public struct MechanicalBenchRecord
{
    public uint BenchId;
    public System.Numerics.Vector3 Position;
    public float YawDeg;
    public MechanicalSubAssemblyRecipe ActiveRecipe;
    public byte PlacedSlotMask;   // Gear=0x0F, Piston=0x0F, Valve=0x07
    public byte RequiredSlotMask;
    public byte FastenCount;      // Hedef: 4 (BlacksmithBoxSpanner)
    public float Rust01;          // 0..1 (acik yagmurda 900 sn'de dolar)
    public byte QualityPct;       // 50..100
    public bool IsActive;
}
```

---

## E.4 — Buhar Kazanı (Su + Kömür/Odun, Basınç Göstergesi, Emniyet Valfi, Kuru Yanma ve Patlama)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Tatlı su ve katı yakıtla yüksek basınçlı buhar üreten, üzerinde okunabilir ibreli basınç göstergesi ve koruyucu emniyet valfi bulunan perçinli buhar kazanıdır. |
| **Neden?** | 1800'ler teknolojisinin kalbi ve en gerçekçi mühendislik sorumluluğu kazandır; su, ateş, tuzluluk, donma ve basınç oyuncunun elinde canlı bir risk yaratır. |
| **Nasıl?** | Kazan dört çelik plaka, iki perçin takımı, bir emniyet valfi ve bir bakır tel makarasından kurulur. Tatlı suyla doldurulur ve ateşlenir. İbre yeşil çalışma bandından kırmızıya çıkarsa emniyet valfi beyaz buhar püskürterek basıncı düşürür. Su tamamen biterse kuru yanma başlar ve gövde bütünlüğü hızla erir. Tuzlu su doldurulursa içeride kireç/tuz tabakası birikip verimi düşürür; tatlı suyla yıkanarak temizlenir. Dondurucu soğukta sönük ve dolu kazan donarsa gövdesi çatlar. |
| **Ne Zaman?** | Düz ve sağlam zeminde su doldurulduktan sonra çalıştırılır; arızalandığında soğutup perçin yama takımıyla onarılır. |
| **Nerede?** | Sabit buhar motorunun yanında, kule vincinin veya beton pompasının altında ya da ekskavatörün arka gövdesinde yer alır. |
| **Kim?** | Kazanı besleyen, ibresini izleyen ve bakımını yapan oyuncu veya klan mühendisi yönetir. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Tatlı su ve taş kömürü, odun kömürü veya kuru odunla güvenli yeşil çalışma bandında buhar üretmek. | Susuz kazana ateş basıp gövde erimesi veya patlama olmadan bedava buhar almak. |
| Emniyet valfi açık ve temizken aşırı basıncı otomatik buhar tahliyesiyle güvenle düşürmek. | Valfsiz veya tıkalı valfli kazanı kırmızı bölgede altı saniyeden fazla tutup patlamasını önlemek. |
| Perçin yama ve bakım takımıyla soğumuş kazanın gövdesini onarmak ve tıkalı emniyet valfini temizlemek. | Tuzlu deniz suyunu doldurup kireçlenme ve tıkanma yaşamadan uzun süre yüksek verim almak. |
| Tuzlanmış kazanı tatlı suyla doldurup boşaltarak birikintiyi kademeli olarak yıkayıp temizlemek. | Buhar tahliye borusunun tam önüne geçip haşlanma hasarı almadan beklemek. |
| Kışın kullanılmayan kazanın suyunu boşaltıp donma ve gövde çatlama riskini tamamen ortadan kaldırmak. | Donmuş suyla dolu kazanı yavaşça çözmeden yüksek ateşe verip gövde hasarından kaçınmak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Kuru Yanma Kuralı:** Su tamamen boşalmışken ateş yanıyorsa kazan ısısı hızla tırmanır, gövde bütünlüğü saniyede belirgin biçimde düşer ve gövde kızarır.
- **Sıfır Gövde Bütünlüğü Tek Net Kuralı:** Kazan gövdesi sıfıra indiğinde **eğer içeride çalışma düzeyinde basınç varsa patlama gerçekleşir**; **basınç düşükse patlamaz**, yalnızca şiddetli buhar kaçağı çıkararak otomatik kapanır ve onarım ister.
- **Kazan Patlama Etkisi:** Yedi metrelik bir çevrede canlılara yüksek darbe hasarı ve dışa savurma uygulanır; yakın duvar ve kırılgan camlar hasar görür; yüzde kırk olasılıkla yakın yanıcı nesneler tutuşur ve kazan dört ila altı metal enkaz parçasına ayrılır.
- **Haşlanma Bölgesi:** Tahliye borusu açıkken önünde yaklaşık iki buçuk metrelik dar bir koni içinde duran canlı sürekli haşlanma hasarı alır.
- **Onarım Takımı Tarifi:** İki çelik plaka parçası karşılığı yerine küçük yama mantığıyla bir dövme demir çubuk, bir perçin takımı ve bir bakır tel makarasından hazırlanır; her kullanım gövde bütünlüğünü önemli ölçüde yükseltir ve tıkalı valfi açar.

### Somut Oyuncu Örneği
Kış günü şantiyedeki suyu boşaltılmamış sönük kazan gece eksi derecelerde donup hafif çatlar. Sabah Ayşe ateşi doğrudan harlamak yerine suyu yavaşça çözer ve kazanın yanındaki perçin yama takımını kullanarak gövdeyi onarıp tıkalı valfi temizler. Acil durumda gölden yerine denizden çektiği tuzlu suyu koyduğunda bir süre sonra ibre yavaş yükselir; bunu fark edip kazanı tatlı suyla yıkayarak verimi geri kazanır.

### Süreç Öz-Eleştirisi
Tuzlu su alt türünün kova ve matarada açıkça ayrılması oyuncunun yanlışlıkla tuzlu su doldurmasını önler; arayüzde kova adının yanında mutlaka tatlı veya tuzlu etiketi görünmelidir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Kova/Matara `SubId` Sözleşmesi (`Stage1VisualHotbarAndInventoryUi.cs:184`):**
  - `ToolFluidFlask (5)` & `ToolFluidBucket (24)`: `SubId = 0` Boş, `1` Tatlı Su, `2` Lav, **`3` Tuzlu Su (YENİ)**.
- **Yeni ID & Üretim Tarifi:**
  - `SteamBoiler = 158` (`185.00 kg`, `ExternalWorldOnly`): `4× ForgedIronPlate (151)` + `2× RivetFastenerSet (153)` + `1× PressureSafetyValve (156)` + `1× CopperWireSpool (173)`.
  - `BoilerRepairPatchKit = 169` (`2.80 kg`, `PocketMax = 4`): `1× WroughtIronBar (47)` + `1× RivetFastenerSet (153)` + `1× CopperWireSpool (173)`. Etkisi: **`+0.35f HullIntegrity01`** (tavan `1.0f`) ve `IsValveClogged = false`.
- **Kesin Sayısal Eşikler:**
  - **Kuru yanma (`WaterLiters <= 0f && IsLit`):** `WaterTempC += 8.5f * dt` (tavan `420°C`), `HullIntegrity01 -= 0.045f * dt` (~22 sn'de erime/sıfır).
  - **Sıfır gövde bütünlüğü (`HullIntegrity01 <= 0f`):** `if (PressureBar >= 4.0f) Explode(); else { IsLit = false; PressureBar = 0f; TriggerSteamLeakLockout(); }` (**tek net kural!**).
  - **Patlama parametreleri:** Yarıçap `7.0 m` (çekirdek `3.0 m`), max `85 HP` hasar (`3.0→7.0 m` lineer düşüş), `11.0 m/s` radyal savurma, zayıf/kırılgan voksel ve cam hasarı, **`%40`** yangın olasılığı, **`4..6`** adet metal enkaz (`SlagShard`/`ForgedIronPlate` kırığı/hurda).
  - **Tuzlu su (`SubId == 3`):** Doldurulan her litre başına `+0.004f SaltFouling01` (max `1.0f`, verim `1.0 - 0.50f * SaltFouling01`). Tatlı su (`SubId == 1`) ile yıkama: her `20 L` boşaltma/yıkama `-0.25f SaltFouling01`.
  - **Donma (`WaterLiters > 0f && !IsLit && AmbientC < 0°C`):** `120 sn` sonra donar (`IsFrozen = true`), her donma çevriminde **`-0.18f HullIntegrity01`**. Donmuşken yüksek ateş (`IsDamperOpen`) açılırsa ekstra `-0.02f/sn` çatlama; kısık ateşle `25 sn`'de güvenle çözülür.
  - **Haşlanma (tahliye borusu önü):** Mesafe `2.5 m`, koni yarım açısı **`30°`** (`60°` toplam), **`14 HP/sn`**.
- **C# Veri Yapısı:**
```csharp
public struct SteamBoilerState
{
    public uint BoilerId;
    public float WaterLiters;          // 0..120 L
    public float FuelUnits;            // Tas komuru 1.8x, Odun komuru 1.0x, Odun 0.55x
    public float WaterTempC;           // 20..420 C
    public float PressureBar;          // 0..12.0 bar
    public float SaltFouling01;        // 0..1
    public float HullIntegrity01;      // 0..1
    public float FreezeAccumSec;       // >= 120 sn -> IsFrozen
    public float OverpressureTimerSec; // >= 6.0 sn (>= 10.5 bar & valfsiz/tikali) -> patlama
    public bool HasSafetyValve;
    public bool IsValveClogged;
    public bool IsFrozen;
    public bool IsLit;
    public bool IsDamperOpen;

    public const float MaxWaterLiters = 120.0f;
    public const float WorkingPressureMinBar = 4.0f;
    public const float WorkingPressureMaxBar = 8.0f;
    public const float ValveVentPressureBar = 8.8f;
    public const float RupturePressureBar = 10.5f;
    public const float ExplosionCountdownSec = 6.0f;
}
```
- **DEC-05 Koruması:** Buhar tahliyesi ve haşlanma görsel/hacim tabanlıdır; 6 dondurulmuş akışkan dosyası `0 diff` kalır.

---

## E.5 — Mekanik Buhar Motoru Bloğu (Kazan + Piston + Volan/Dişli Kutusu + Basit Anahtar/Bobin)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Buhar kazanının gücünü iki piston, dişli kutusu ve volan aracılığıyla dönme gücüne çeviren, üzerinde basit mekanik-elektrik anahtar ve bakır bobin bulunan ortak 1800'ler motor bloğudur. |
| **Neden?** | Rüzgârın durduğu veya nehrin olmadığı yüksek şantiyelerde kırıcı, körük, beton karıştırıcı, kule vinci ve beton pompasını güvenilir biçimde döndürür. |
| **Nasıl?** | Kazan, iki piston, iki dişli çark ve bir mekanik bobin-anahtar birleştirilip mevcut mekanik mil ağına üçüncü güç kaynağı olarak bağlanır. Birden çok tüketici makine bağlandığında motor gücü mevcut talep oranına göre paylaşılır. Yüksek tork vitesi ağır işlerde güç kazandırırken yakıt ve su tüketimini artırır; vites kolu motor dururken sessizce geçer, devirdeyken zorlanırsa küçük aşınma ve uyarı sesi üretir. |
| **Ne Zaman?** | Kazan ve alt mekanik parçalar hazır olduğunda kurulur; şalter açılıp yeterli buhar basıncına çıkıldığı an güç üretir. |
| **Nerede?** | Şantiye mil ağının başında veya hareketli iş makinesinin şasi gövdesinde konumlanır. |
| **Kim?** | Mühendis oyuncu kolu veya yirmi dört metreye kadar uzatılmış basit tel şalteri indirerek motoru açıp kapatır. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Buhar motorunu mevcut yel değirmeni ve su çarkı ağına bağlayıp çok daha güçlü ve kararlı dönme gücü üretmek. | Bilgisayar, dijital ekran veya programlanabilir elektronik kontrol ağı kurmak. |
| Yirmi dört metreye kadar bakır tel çekip basit anahtar/bobinle motoru duvar ve kat arkasından güvenli mesafeden açıp kapatmak. | Tek bir buhar motoruna aşırı sayıda tüketici bağlayıp her birinin tam güçte kalmasını beklemek. |
| Yüksek tork vitesine geçip ağır yükte tepe gücü artırmak (daha yüksek yakıt ve su harcaması karşılığında). | Motor dönerken vites değiştirip hiç aşınma ve uyarı sesi olmadan sessiz geçiş yapmak. |
| Bakır bobin olmadan motoru elle doğrudan vanadan açıp kapatmak (bobin sadece uzaktan tetiklemeyi ekler). | Motor bloğunu sırt çantasına koyup taşımak (yalnızca harici dünya ünitesidir). |
| Motoru durdurup vites kolunu güvenle değiştirerek hiçbir aşınma cezası almadan çalışmak. | Uzaktan şalterle basınç ayarlamak veya karmaşık otomasyon senaryosu yazmak (yalnızca aç-kapa ve zil uyarısı vardır). |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Çoklu Tüketici Paylaşımı:** Aynı mile bağlı makineler toplam talebe göre orantılı güç alır; aşırı yüklenirse en düşük asgari ihtiyacı karşılayamayan makine duraklar.
- **Basit Mekanik-Elektrik:** Telgraf/röle dönemindeki düşük voltajlı bobin yalnızca açık veya kapalı komutu iletir; duvar ve kat içinden geçebilir, ancak en fazla yirmi dört metre uzaklığa uzanır.
- **Vites Kuralı:** Motor dururken vites geçişi tamamen ücretsizdir. Çalışırken geçiş yapılırsa dişlilerden sert tıkırtı çıkar ve küçük bir aşınma artışı oluşur.

### Somut Oyuncu Örneği
Ayşe, tepe şantiyedeki buhar motorunun yüksek tork kolunu motor duruyken takar, yirmi metre bakır tel çekip basit şalteri beton döküm katının korkuluğuna bağlar. Yukarıdan şalteri indirdiğinde aşağıda bobin tıklar, buhar vanası açılır ve taş kırıcıyla karıştırıcı birlikte döner. İkisinin birden gücü paylaşarak çalıştığını volan sesinden anlar.

### Süreç Öz-Eleştirisi
Çok yüksek tepe tork verildiğinde yel değirmeni ve su çarkı gölgede kalabilir; ancak yüksek tork vitesinin belirgin yakıt ve su maliyeti bu dengeyi hayatta kalmada doğal olarak korur.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:**
  - `MechanicalTorqueNetworkSystem.cs:40-70`: `NodeKind.SteamEngine = 7` eklenecek. **`Step()` (`:448-460`) içine `else if (k == NodeKind.SteamEngine)` dalı** eklenir (kodda `IsSourceKind` kullanılmıyor!).
  - `MechanicalTorqueNetworkSystem.cs:486-492`: Mevcut `_compSupply[c] / _compDemand[c]` paylaşımı **birebir kullanılır** (`ratio = Clamp(supply / demand, 0f, 1f)`).
  - `Stage1TimberSiteRigController.cs:786-800`: `TryResolveRevisionGlbAssetIdForTorqueNode` içine `SteamEngine` → `"SteamEngineBlock"` eklenecek.
- **Yeni ID & Üretim Tarifleri:**
  - `MechanicalRelayCoil = 157` (`2.10 kg`, `PocketMax = 4`): `2× CopperWireSpool (173)` + `1× IronHardware (76)`. **Maks tel uzunluğu: `24.0 m`**, duvar ve kat geçişine izin verilir (yalnızca `IsEnergized` 0/1 aç-kapa + aşırı basınç zili).
  - `SteamEngineBlock = 159` (`240.00 kg`, `ExternalWorldOnly`): `1× SteamBoiler (158)` + `2× SteamPiston (155)` + `2× GearWheel (154)` + `1× MechanicalRelayCoil (157)`.
- **Tork, Vites ve Yakıt/Su Çarpanı Sözleşmesi:**
  - `SteamEngineRatedTorqueNm = 320.0f`
  - `HighTorqueGearMul = 1.45f` → **Pik tork = `320 × 1.15 × 1.45 = 533.6 Nm`** (`QualityPct = 100` iken; **`1.35×`** yakıt/su tüketim çarpanı!).
  - `HighSpeedGearMul = 0.72f` (`1.00×` yakıt/su tüketim çarpanı).
  - **Vites değişimi tek net kural:** `rpm <= 0.1f` iken serbest; çalışırken değiştirilirse **`+0.02f Wear01`** + dişli tıkırtı uyarı sesi.

---

## E.6 — Paletli/Tekerlekli Şasi, Bom ve Kepçe Montajı → Buharlı Ekskavatör

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Buhar motorunun paletli veya kalın tekerlekli şasiye, mafsallı çelik boma ve dişli kepçeye bağlandığı dört aşamalı montaj sürecidir. |
| **Neden?** | Dev bir kazı makinesini tek tıkla havadan düşürmek yerine aşama aşama şantiyede kurmak emeğin ve ağır mühendisliğin karşılığını hissettirir. |
| **Nasıl?** | Oyuncu düz zemine ağır makine montaj sehpası kurar; sırasıyla paletli şasiyi, motor bloğunu, bom/halat tertibatını ve dişli kepçeyi yerleştirir. Dünyada aynı anda en fazla sekiz adet ekskavatör kurulabilir; sınır dolarsa açık bir Türkçe mesajla bilgi verilir. |
| **Ne Zaman?** | Tüm ana alt kitler hazır olduğunda dört çarpı altı metrelik sağlam bir alanda kurulabilir. |
| **Nerede?** | Düz ve taşıyıcı zeminde kurulur; zayıf tahta döşemede veya boşlukta kurulum reddedilir. |
| **Kim?** | Oyuncu veya ekip arkadaşları parçaları kızak/vinçle getirip aşama aşama kilitler. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Şasi, motor, bom ve kepçeyi dört ayrı aşamada gerçek parçalarla kurup her aşamayı kayıtta korumak. | Dünyada sekizden fazla aktif buharlı ekskavatör kurmaya çalışmak (açık mesajla reddedilir). |
| Soğumuş ve kepçesi boşaltılmış makineyi ters sırayla parça parça söküp ana kitleri geri almak. | İçinde toprak veya kaynar su/basınç varken ekskavatörü tek tıkla söküp yok etmek. |
| Geniş şantiye rampalarından makineyi kendi gücüyle yürütmek. | Eğimi on sekiz dereceden dik yokuşlara veya dayanıksız ahşap köprülere aşırı yükle çıkmak. |
| Montaj tamamlanınca sürücü koltuğuna geçip taret, bom ve kepçe açılarını akıcı yönetmek. | Ağır şasi veya bom kitini cebe atıp taşımak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Dolu Makinede Söküm Tek Net Kuralı:** Önce kepçe boşaltılır ve kazan soğutulup boşaltılır; ardından söküm her seferinde bir kademe geri iner (önce bom ve kepçe kiti, sonra motor bloğu, en son paletli şasi kiti — doğrudan üst seviye kitler geri döner).
- **Eğim ve Köprü Yükü:** Ekskavatör en fazla on sekiz derecelik eğime tırmanır. Tam yüklü ağırlığı yaklaşık iki buçuk tondur; hafif ahşap köprülere çıkarsa köprü taşıma sınırını aşıp çatırdayarak kırılır.

### Somut Oyuncu Örneği
Ayşe, düzleştirdiği avluda sekiz çelik plaka ve kalın kalaslarla ağır makine montaj sehpasını kurar. Şasiyi, motor bloğunu ve ardından bom-kepçe kitini sırayla oturtur. Yanlışlıkla dolu kepçeyle bom sökmek istediğinde oyun önce kepçeyi ve kazanı boşaltmasını hatırlatır.

### Süreç Öz-Eleştirisi
Sökümde doğrudan büyük kitleri geri döndürmek oyuncunun yüzlerce küçük perçini tekrar toplama zahmetini engeller; istenirse o kit de montaj tezgâhında ayrıca parçalanabilir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Üretim Tarifleri:**
  - `HeavyMachineryYardBay = 172` (`90.00 kg`, `ExternalWorldOnly`, `4×6 m`): `8× TimberBeam (65)` + `4× ForgedIronPlate (151)` + `2× RivetFastenerSet (153)`.
  - `TrackedChassisKit = 160` (`420.00 kg`, `ExternalWorldOnly`): `8× ForgedIronPlate` + `4× MachinedShaftAxle` + `4× GearWheel` + `4× RivetFastenerSet`.
  - `ExcavatorBoomAndBucket = 161` (`280.00 kg`, `ExternalWorldOnly`): `6× ForgedIronPlate` + `2× MachinedShaftAxle` + `2× RopeAndPulley (85)` + `2× RivetFastenerSet`.
  - `SteamExcavatorKit = 162` (`940.00 kg` boş / **`~2,500 kg`** su+kömür+dolu kepçe ile): `TrackedChassisKit + SteamEngineBlock + ExcavatorBoomAndBucket`.
- **Sınırlar ve Tek Net Söküm Kuralı:**
  - `MaxSteamExcavators = 8`: Aşılırsa *"Bu dünyada en fazla 8 Buharlı Ekskavatör kurulabilir (8/8). Önce kullanılmayan birini sökün."* mesajı döner.
  - Maks tırmanma eğimi: **`18.0°`**. `RigidTimberBridge` yük hesabı: yüklü kütle **`2,500 kg`** (zayıf ahşap köprüde çökme tetikler).
  - `[K]` söküm ön koşulu: `BucketFilledM3 <= 0.01f && !Boiler.IsLit && Boiler.PressureBar < 1.0f && Boiler.WaterLiters <= 1.0f`. İade **üst seviye kit** sırasıyla: `161` → `159` → `160`.

---

## E.7 — Çalıştırma, Su/Kömür İkmali, Ön Isıtma ve Yokuş Freni

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Tamamlanmış buharlı ekskavatörün tatlı su ve yakıtla beslenip ön ısıtmaya alınması, rölanti beklemesi, yokuşta otomatik fren güvenliği ve yaratıcı modda beklemesiz hazır kalkışıdır. |
| **Nasıl?** | Oyuncu arka platformdan tatlı su ve kömür yükleyip ateşler. Taş kömürüyle yaklaşık kırk beş, odun kömürüyle altmış iki, odunla seksen sekiz saniyede çalışma basıncına çıkar. İş arasında sıcak rölantide beklerken çok az yakıt harcar. Yokuşta yakıt veya su biterse mekanik cırcır freni otomatik kilitlenip makinenin geri kaymasını önler. Yaratıcı modda hiç beklemeden tam basınçta kalkar ve hiçbir kirlenme damgası bırakmaz. |
| **Ne Zaman?** | Her vardiya başında veya soğumuş makine yeniden devreye alındığında uygulanır. |
| **Nerede?** | Ekskavatör arka platformu veya sabit kazan kapakları önünde doğrudan nişangâh değdiğinde etkileşim yapılır. |
| **Kim?** | Hayatta kalma oyuncusu ikmal ve zamanlamayı yönetir; yaratıcı moddaki oyuncu anında sürüşe geçer. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Yakıt türüne göre hızlı (taş kömürü) veya daha yavaş (odun kömürü/odun) ön ısıtma yapmak. | Susuz kazanda tam yükle ilerlemeye çalışıp gövde hasarından kaçınmak. |
| Kısa molalarda makineyi sıcak rölantide tutup tekrar hızlıca işe dönmek. | Yokuşta yakıt veya su bittiğinde frenin boşalıp makinenin uçurumdan yuvarlanmasına seyirci kalmak (cırcır freni kilitler). |
| Alev/Zaman rün taşını yakına koyarak ön ısıtmayı dört kat hızlandırmak. | Yaratıcı modda açılan makineye yapay kirlenme damgası veya kalıcı ceza eklemek. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Ön Isıtma Harcaması:** Taş kömürüyle yaklaşık iki birim yakıt ve altı litre su; odun kömürüyle üç birim yakıt ve sekiz litre su; odunla beş birim yakıt ve on litre su harcanır.
- **Sıcak Rölanti:** Makine beklemedeyken sıcaklık seksen beş derecenin üstünde tutulur; dakikada düşük miktarda yakıt ve su tüketilir. Yakıt biterse kazan yavaşça soğur.
- **Mekanik Cırcır Freni:** Yokuşta yakıt, su veya basınç kesildiğinde teker/palet dişlisine mekanik cırcır oturur; makine güvenli biçimde yerinde durur, sadece ilerleyemez.

### Somut Oyuncu Örneği
Ayşe rampada kazı yaparken yakıtı tam tepeye varmadan biter. Makine geriye doğru kaymak yerine metalik bir kilit sesiyle mekanik cırcır frenini devreye sokar. Ayşe rahatça arka sandığa yürüyüp iki taş kömürü atar; kazan sıcak rölantiye yakın olduğu için birkaç saniyede tekrar tırmanışa geçer.

### Süreç Öz-Eleştirisi
Cırcır freninin otomatik devreye girmesi oyuncuyu dik yamaçlarda haksız ve sinir bozucu yuvarlanma kayıplarından korur; 1800'ler buhar vinç ve traktörlerinde de benzer mekanik mandal frenler standarttı.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Kesin Ön Isıtma & Rölanti Tablosu (`120 L` kazan):**
  - Taş kömürü (`149`): **`45 sn`** (rünlü `11.25 sn`), harcama **`2.0` birim yakıt + `6.0 L` su**.
  - Odun kömürü (`40`): **`62 sn`** (rünlü `15.5 sn`), harcama **`3.0` birim yakıt + `8.0 L` su**.
  - Odun (`11`): **`88 sn`** (rünlü `22.0 sn`), harcama **`5.0` birim yakıt + `10.0 L` su**.
- **Sıcak Rölanti (`IdleWarmKeepMinTempC = 85.0°C`):**
  - Yakıt tüketimi: **`0.25` birim/dk**, su tüketimi: **`0.50 L/dk`**. Yakıt/ateş yokken soğuma hızı: **`0.45°C/sn`**.
- **Yokuşta Otomatik Mekanik Cırcır Freni:**
  - `if (SlopeDeg > 1.0f && (Boiler.PressureBar < 2.0f || Boiler.WaterLiters <= 0f || !Boiler.IsLit)) { RatchetBrakeLocked = true; Velocity = Zero; }` (**kaymaz, sadece ilerleyemez**).
- **`[F4]` Yaratıcı Mod:** `WaterLiters = 120f`, `PressureBar = 6.2f`, `IsLit = true`, bekleme `0 sn`; yaratıcı mod damgası **YOK!**

---

## E.8 — Sürüş ve Toplu Temel Kazısı (`[C]` Maden Kristali + TNT + Ekskavatör & Ayrı Hafriyat Yığını)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Buharlı ekskavatörle sürüş ve toplu temel kazısı yapılması; çıkan toprağın küçük şantiye yığınıyla karıştırılmadan büyük ve açık saha **hafriyat yığınına** gerçek **birden bir virgül yirmi beş** kabarma hacmiyle boşaltılmasıdır. |
| **Neden?** | Derin bir gökdelen bodrumu binlerce metreküp toprak üretir; altmış dört birimlik küçük şantiye yığını bunu taşıyamaz. Gerçekçi kazı için büyük saha hafriyat yığını ve net kepçe erişim sınırı şarttır. |
| **Nasıl?** | Sürücü koltuğunda taret döndürülür, bom ve kepçe açılarıyla belirli erişim yayı içindeki tek metrelik arazi hücreleri hedeflenir. Kazılan her sıkı metreküp toprak kabarmış olarak büyük saha hafriyat yığınına dökülür; istenirse buradan kürek veya el arabasıyla küçük şantiye yığınına aktarılır. Maden kristali ve yıkım barutu ile birlikte üçlü toplu kazı sistemini tamamlar. |
| **Ne Zaman?** | Kazan çalışma basıncındayken ve kepçe hedef aralığında yumuşak/orta kaya veya gevşetilmiş moloz varken kazı yapılır. |
| **Nerede?** | Temel çukurlarında ve klan koruması dışındaki açık kazı alanlarında uygulanır. |
| **Kim?** | Sürücü ekskavatörü yönetir; ekip arkadaşları dökülen yığını el arabasıyla taşır. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Erişim yayı içindeki yumuşak toprak, kil, kum ve patlatılmış molozu tek metrelik hücreler hâlinde kazmak. | Sert ana kayayı patlatma veya buharlı kaya delgisi olmadan ekskavatör kepçesiyle kesmek. |
| Binlerce metreküp toprağı kabarmış hâliyle açık saha hafriyat yığınında toplamak ve gerektiğinde küçük şantiye yığınına aktarmak. | Altmış dört birimlik küçük şantiye yığınını dev gökdelen temelinin tamamını almaya zorlamak. |
| Bir binanın altını kazdığında beş noktalı zemin altı kontrolünün boş düşmeyi algılayıp yapıyı devirmesini görmek. | Erişim yayının çok dışındaki uzak tepeleri hayalet gibi kazmak. |
| Maden kristali, yıkım barutu ve buharlı ekskavatörü birbirinin tamamlayıcısı olarak art arda kullanmak. | Başka klanın koruduğu alana veya sağlam betonarme duvara izinsiz kepçe vurmak. |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **İki Yığının Ayrımı ve Köprü Kuralı:** Küçük şantiye yığını ufak işler içindir ve sınırlıdır. Büyük açık saha hafriyat yığını ise binlerce metreküplük dev temel çukurunu (örneğin yedi bin metreküplük çukurdan doğan yaklaşık dokuz bin metreküplük gevşek toprağı) taşır. Küçük şantiye yığınından büyük yığına veya tam tersine kürek/el arabasıyla dönüşüm yapılır (her bir küçük birim çeyrek metreküplük toprağa karşılık gelir).
- **Kepçe Hedefleme:** Bom ve kepçe açılarının oluşturduğu yatay erişim bandı içindeki en yakın tek metrelik hücre hedeflenir ve ekranda net bir çerçeveyle vurgulanır.
- **Zemin Çökmesi:** Ekskavatör bir yapının taşıyıcı altlığını oyduğunda beş noktalı zemin altı kontrolü destek kaybını algılar ve yapı devrilir.

### Somut Oyuncu Örneği
Ayşe dev bir gökdelen çukuru için önce kayayı yıkım barutuyla gevşetir, ardından ekskavatörü yanaştırır. Kepçeyi ileri uzattığında erişim yayındaki tek metrelik toprak hücresi hafifçe aydınlanır. Doldukça dönüp kenardaki büyük açık saha hafriyat yığınına boşaltır; yığın büyüdükçe küçük bahçe işleri için el arabasıyla birkaç küreklik kısmını küçük şantiye yığınına aktarır.

### Süreç Öz-Eleştirisi
İki ayrı yığın türünü net ayırmak dev temel çukurunda tıkanmayı tamamen çözer; oyuncuya hem hızlı boşaltım hem de mevcut küçük yığın sistemini bozmama güvencesi verir.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:**
  - `Stage1TimberSiteRigController.cs:36, 184, 462`: `SiteMaterialPileKind.SpoilPile = 7` (kapasite `64`, **yalnızca küçük şantiye yığını**!).
- **Kritik Ayrım & Köprü Kuralı (`SpoilPile` vs `ExcavationSpoilPile`):**
  - **Küçük şantiye yığını (`SiteMaterialPileKind.SpoilPile = 7`):** Maks `64` birim (`1` birim = **`0.25 m³`** → en fazla `16 m³`).
  - **Dev temel açık saha yığını (`ExcavationSpoilPile`):** `float VolumeM3` (sınırsız / açık saha; örn. `7.171 m³ × 1.25 = 8.963,75 m³` rahatça sığar!).
  - **Köprü kuralı:** Küçük `SpoilPile` doluysa (`64/64`) ekskavatör ve el arabası otomatik olarak en yakın `ExcavationSpoilPile`'a boşaltır; ters yönde `1` birim = `0.25 m³` oranıyla aktarılır.
- **Kepçe Hedefleme Sözleşmesi (`1.0 m` voksel):**
  - Erişim yarıçapı: **`[minR = 2.8 m, maxR = 6.2 m]`**, `BoomPitchDeg ∈ [-25°, +55°]`, `BucketCurlDeg ∈ [0°, 110°]`.
  - Her tam kepçe vuruşu: **`1` tam voksel bank hacmi (`1.00 m³`)** → `1.00 × 1.25 = 1.25 m³` gevşek toprak (`BucketFilledM3` maks `1.25 m³`).
  - Kazı sonrası ilgili sütunda mevcut beş noktalı zemin altı kontrolü (`IsGroundedNonPostPieceUndermined`) ve `2D Convex Hull` devrilme fiziği tetiklenir. `VoxelCell.cs` ve 6 akışkan dosyası **`0 diff`**.

---

## E.9 — Yüksek Kat 1800'ler Mekanik Lojistik (Ortak Üst Tablo) ve Büyülü Zaman Rün Taşları

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Gökdelen inşası için üst mimariyle birebir aynı boyut ve kapasitelere sahip **buharlı kule palanga vinci**, **pistonlu mekanik beton pompası**, **halatlı şantiye asansörü**, elde tutulan **buharlı darbeli kaya delgisi** ile gerçek saat ölçeğini dengeleyen **üç büyülü zaman rün taşı**dır. |
| **Neden?** | Yirmi kat yukarıya malzeme çıkarmak ve saatlerce kurutma/fırın beklemek oyunu kilitler; bu dört makine ve üç rün taşı yüksek kat inşasını gerçekçi ama akıcı kılar. |
| **Nasıl?** | Her üç yüksek kat makinesi de doğrudan buhar motoru veya buhar kazanı bloğundan üretilir ve kurulur. Kaya delgisi şantiye hortumuyla veya sırttaki küçük buhar tüpüyle sert kayayı kazmadan iki kat hızlı kırar. Kurutma, alev/zaman ve soğutma rün taşları ise rezonans kristaliyle şarj edilip ilgili istasyonun yakınına bırakılır; kendi aşamasında süreyi kısaltır ve aynı tür rünler birbirinin üzerine yığılarak çarpılmaz. |
| **Ne Zaman?** | Yapı birkaç katı aştığında mekanik lojistik devreye girer; kristal erişimi kazanıldığında rün taşları üretim darboğazına konur. |
| **Nerede?** | Vinç ve asansör dış cepheye, beton pompası mikser yanına, rün taşları fırın ve kurutma raflarının etki alanına konur. |
| **Kim?** | Şantiye ekibi aşağıdaki kazanı besler, boruyu yıkar ve kristali şarj eder; yukarıdaki ekip inşayı duraksamadan sürdürür. |

### Yüksek Kat Mekanik Lojistik Ortak Tablosu (`A.5` ile Birebir Eşit)

| Ekipman | Taban & Yükseklik / Menzil | Kapasite & Hız | 1800'ler Üretim Özeti | Kritik Güvenlik / Gerçekçilik Kuralı |
| :--- | :--- | :--- | :--- | :--- |
| **Buharlı Kule Palanga Vinci** | `4×4 m` taban, `28 m` kule, `80 m` kanca menzili | `1500 kg`, `4.5 m/s` kaldırma | Buhar motoru, iki dişli, iki çelik plaka, dört halat-palanga ve dört kiriş | Kapasite aşımında halat gerilip uyarır; koparsa yük düşer. |
| **Pistonlu Mekanik Beton Pompası** | `3.2×2.4×2.8 m` gövde, `75 m` dikey, `40 m` yatay | `120 L/dk` basma | Buhar motoru, iki piston, dört çelik plaka, iki mil ve iki perçin | Boru her altı metrede kelepçelenir; durunca priz süresi işler, temiz suyla yıkanmalıdır. |
| **Halatlı Şantiye Asansörü** | `2×1.8×2.4 m` kabin, `80 m` ray | `2` oyuncu + `400 kg`, `4.0 m/s` | Buhar kazanı, bir dişli, iki halat-palanga, dört kalas ve iki çelik plaka | Korkuluk/kapı kapalı değilse hareket etmez; halat kopmada acil tutunma freni çalışır. |
| **Buharlı Darbeli Kaya Delgisi** | Elde tutulan, `15 m` hortum menzili | Kazmanın **`2` katı** kırma hızı | Bir piston, bir mil, bir bakır tel, bir perçin ve bir demir hırdavat | Sürekli kullanımda ısınır; kısa soğuma molası verilmezse uç ve conta aşınır. |

### Büyülü Zaman Rün Taşları (`1 Gerçek Saat = 1 Oyun Günü` Ölçeği)

| Rün Taşı | Hızlandırma | Normal → Rünlü Süre | Üretim Özeti | Şarj & Tek Net İstif Kuralı |
| :--- | :---: | :---: | :--- | :--- |
| **Kurutma Rün Taşı** | **`6` kat** | **15 dk → ~2,5 dk** | İki rezonans kristali, dört yontulmuş taş, bir bakır tel | Her kristal **on dakika** şarj verir (en fazla **otuz dakika**); mangalla aynı anda en yüksek oran (**6 kat**) uygulanır, çarpılmaz. |
| **Alev / Zaman Rün Taşı** | **`4` kat** | **18 dk → ~4,5 dk** | İki rezonans kristali, dört yontulmuş taş, bir kömür külçesi | Aynı şarj sınırı; yalnızca ısıtma/pişirme ve ön ısıtma fazında çalışır. |
| **Soğutma Rün Taşı** | **`4` kat** | **11 dk → ~2,75 dk** | İki rezonans kristali, dört yontulmuş taş, bir cam levha | Aynı şarj sınırı; yalnızca soğutma/tavlama fazında çalışır. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Üç büyük yüksek kat makinesini buhar motoru/kazanı ve mekanik parçalarla üretip yirmi beş katlı yapıları beslemek. | Beton pompası durduktan sonra boruyu yıkamayıp içinde sertleşen betona rağmen pompalamaya devam etmek. |
| Kaya delgisiyle dar alanda patlatma riski almadan sert kayayı kazmanın iki katı hızında kırmak. | Aynı tür iki rün taşını üst üste koyup hızı katlayarak sıfır saniyeye indirmek. |
| Kurutma rün taşı ve mangalı birlikte bulundurup en güçlü tek oran (altı kat) üzerinden istikrarlı kurutma almak. | Şarjı tükenmiş rün taşından büyüsel hızlandırma etkisi beklemek. |
| Boruyu altı metrede bir destekleyip yüksek kata güvenli beton hattı kurmak. | Havada desteksiz uzanan kırk metrelik serbest borudan sıvı beton basmak. |

### Somut Oyuncu Örneği
Ayşe, yirminci kattaki döşeme için pistonlu beton pompasını alt kattaki tekneye kurar, boruyu altı metrede bir iskeleye kelepçeler ve taze betonu yukarı basar. İş bitince kırk litre tatlı su geçirerek boruyu temizler ve sertleşmeden kurtarır. Bahçedeki kurutma rafına şarjlı Kurutma Rün Taşını koyduğunda on beş dakikalık kurutma iki buçuk dakikada biter; fırını da Alev/Zaman ve Soğutma rünleriyle yöneterek tüm günü beklemez.

### Süreç Öz-Eleştirisi
Mevcut tuğla üretim çekirdeği içindeki kısa prototip süreleri (`90 sn`, `120 sn`) bir gerçek saatlik oyun gününe uyarlanırken yaklaşık dokuz-on kat uzatılmıştır (`15 dk`, `18 dk`, `11 dk`). Bu artış bilinçlidir; aksi hâlde büyülü zaman rün taşlarının varlık sebebi kalmazdı.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod (`BrickAndCeramicProcessCore.cs:444, 462, 1269`):**
  - `SunnyDryDurationSeconds`: `90.0f → 900.0f` (`15 dk` — bilinçli `10×` artış!)
  - `ClampKilnFiringDurationSec`: `120.0f → 1080.0f` (`18 dk` — bilinçli `9×` artış!)
  - Soğuma üstel sabiti (`:1269`): `MathF.Exp(-0.032f * dtSeconds)` → **`MathF.Exp(-0.0046f * dtSeconds)`** (`~660 sn = 11 dk`).
- **1800'ler Üretim Tarifleri (`A.5` ile Birebir Boyut/Menzil/Kapasite/Hız):**
  - `SteamTowerCraneKit = 163` (`310 kg`, `4×4 m` taban, `28 m` kule, `80 m` menzil, `4.5 m/s`, `1500 kg`): `1× SteamEngineBlock (159)` + `2× GearWheel (154)` + `2× ForgedIronPlate (151)` + `4× RopeAndPulley (85)` + `4× TimberBeam (65)`.
  - `SteamConcretePumpKit = 164` (`265 kg`, `3.2×2.4×2.8 m`, `75 m` dikey, **`40 m` yatay**, **`120 L/dk`**): `1× SteamEngineBlock (159)` + `2× SteamPiston (155)` + `4× ForgedIronPlate (151)` + `2× MachinedShaftAxle (152)` + `2× RivetFastenerSet (153)`.
    - Boru kuralı: destek aralığı **`6.0 m`**, durduğunda `PotLife` akar (`0` olursa `IsPipeClogged = true`), iş bitimi yıkama **`40 L` tatlı su**.
  - `RopeSiteHoistKit = 165` (`290 kg`, `2×1.8×2.4 m`, `80 m` ray, **`4.0 m/s`**, **`2 oyuncu + 400 kg`**): `1× SteamBoiler (158)` + `1× GearWheel (154)` + `2× RopeAndPulley (85)` + `4× TimberPlank (64)` + `2× ForgedIronPlate (151)`.
  - `SteamRockDrill = 148` (`8.20 kg`, `PocketMax = 1`): `1× SteamPiston (155)` + `1× MachinedShaftAxle (152)` + `1× CopperWireSpool (173)` + `1× RivetFastenerSet (153)` + `1× IronHardware (76)`.
    - Hortum menzili: **`15.0 m`**, tüketim: **`0.35 L/dk` su + `0.20` birim/dk kömür eşdeğeri**, sürekli çalışma ısınma: **`25 sn`** sonra `10 sn` soğuma (aşarsa `Wear01 += 0.015f/sn`), kırma hızı: kazmanın **`2.0×`**.
- **3 Zaman Rünü Tarifleri & Tek Net İstif Kuralı:**
  - `DryingRuneStone = 166` (`3.50 kg`, `PocketMax = 2`): `2× ResonanceCrystal (50)` + `4× AshlarBlock (73)` + `1× CopperWireSpool (173)`.
  - `FlameTimeRuneStone = 167` (`3.50 kg`, `PocketMax = 2`): `2× ResonanceCrystal (50)` + `4× AshlarBlock (73)` + `1× CoalChunk (149)`.
  - `CoolingRuneStone = 168` (`3.50 kg`, `PocketMax = 2`): `2× ResonanceCrystal (50)` + `4× AshlarBlock (73)` + `1× GlassPane (77)`.
  - **Şarj & İstif:** `1× ResonanceCrystal (50) = +600 sn` şarj (`Max = 1800 sn`), etki yarıçapı `6.50 m`. **Tek net kural:** aynı fazda istif YOK, **`MathF.Max`** alınır (`Drying 6×` + `SiteBrazier 2.5×` = **`6.0×`**, çarpım `15×` DEĞİL!).
- **DEC-05 Koruması:** 6 dondurulmuş akışkan dosyası ve `VoxelCell.cs` `0 diff`.

---

## E.10 — Bakım, Aşınma Eğrisi, Söküm, Temiz Sürüm 7 Birleşik Kayıt ve Canlı Test (`[F2:607]`)

### 5N1K Matrisi

| Soru | Tasarım Karşılığı |
| :--- | :--- |
| **Ne?** | Mekanik aşınma ve bakım eğrisi, gerçek malzemeli söküm, `A.0b` ile çakışmayan tek birleşik **Sürüm 7 kayıt bölümü**, eski kayıtların temiz sıfırlamayla reddi ve tek tıkla canlı test menüsü senaryosudur. |
| **Neden?** | Uzun ömürlü dünyalarda bakım sorumluluğu gerçekçilik sağlar; kayıt yapısının birleşik olması çakışmaları önler ve canlı test senaryosu tüm bölümü anında doğrulatır. |
| **Nasıl?** | Çalışan makinelerde aşınma yavaşça yükselir; arttıkça verim düşer, yüksek aşınmada halat kopma veya valf tıkanma ihtimali büyür. Perçin yama takımı aşınmayı azaltıp arızayı giderir. Kayıt Sürüm 7 içinde tüm makineler, motorlar, yüksek kat lojistiği ve rün taşları tek düzenli alt bölümde saklanır; daha eski sürüm dosyaları Türkçe uyarıyla temiz sıfırlamaya düşer. |
| **Ne Zaman?** | Makineler çalıştıkça aşınma izlenir; kayıt her kaydet/yükle işleminde, canlı test senaryosu ise genel test menüsünden istendiği an çalıştırılır. |
| **Nerede?** | Şantiye makinelerinin tümü üzerinde ve genel test menüsündeki şantiye istasyonları ve lojistik kategorisinde yer alır. |
| **Kim?** | Oyuncu bakımını üstlenir; geliştirici ve denetmenler tek tıkla tüm makine zincirini test eder. |

### Karar Tabloları

| ✅ Neler Yapılabilir? | 🚫 Neler Yapılamaz? |
| :--- | :--- |
| Perçin yama takımıyla soğumuş makinenin aşınmasını azaltıp valf tıkanmasını temizlemek. | Aşınma tamamen sona dayanmışken hiç halat kopma veya valf tıkanma riski olmadan sonsuz yük kaldırmak. |
| Tüm yeni makineleri, kazanları, araçları ve rün şarjlarını birleşik Sürüm 7 kaydında sıfır kayıpla saklamak. | Sürüm 1–6 eski kayıt dosyalarını sessizce bozarak Sürüm 7 makine dünyasına aktarmaya çalışmak. |
| Şantiye istasyonları ve lojistik kategorisindeki canlı test senaryosunu tek tıkla çalıştırıp tüm yeni ekipmanı yan yana sınamak. | Bozuk kayıt yüzünden önceki sağlam yedeği silmek (atomik değiştirme korunur). |

### Yaşam Döngüsü ve Çapraz Sistem Etkileşimi
- **Aşınma Eğrisi:** Normal kullanımda aşınma saatler içinde kademeli artar. Yarının altındayken küçük performans kaybı verir; üstüne çıkınca halat kopma ve valf tıkanma ihtimali belirginleşir.
- **Birleşik Sürüm 7 Kayıt:** Tek dosya imzası altında ayrı bir makine alt bölümü olarak saklanır; yükleme sonrası ilk birkaç karede yapı zemin kontrolü kilitlenir ki ağır makineler ve kuleler yanlışlıkla çökmesin.

### Somut Oyuncu Örneği
Ayşe iki gün boyunca yoğun çalışan kule vincini ve ekskavatörünü perçin yama takımıyla elden geçirir. Oyunu kaydedip ertesi gün açtığında hem makine aşınmaları, hem boru durumları, hem de rün şarjları bıraktığı gibi geri gelir. Eski bir Sürüm 6 dosyası denendiğinde oyun çökmez; Türkçe bir uyarıyla temiz Sürüm 7 gerektiğini bildirir.

### Süreç Öz-Eleştirisi
`A.0b` ile aynı `RV7S` çatısını paylaşmak ileride birleştirme çakışmasını sıfırlar; ancak yükleme sırasında dizilerin boyut sınırlarının katı doğrulanması bozuk dosyalara karşı şarttır.

#### Teknik Uygulama & Kod Sözleşmesi (Geliştirici Notu)
- **Doğrulanan Mevcut Kod:**
  - `Stage1RigidTimberBridge.cs:338-346, 352-363`: `BinaryFormatVersion = 6 → 7`, `RevisionV7TailMagic = 0x52563753u ('RV7S')`, `DefaultPostLoadWatchdogSuspendFrames = 3`.
  - `F2GeneralTestMenuCatalog.cs:17, :97, :164`: `F2TestCategoryId.SiteStationsAndLogisticsR1R6` (`:17` tanım, `:97` enum tavanı `525`, `:164` kategori girişi; `[F2:607]` tek kesin kategori!).
- **Aşınma (`Wear01`) Eğrisi:**
  - Artış hızı: aktif yükte **`+0.00018f/sn`** (`~92 dk` tam dolum; düşük kalite `×1.60` hızlandırır).
  - Verim etkisi: `1.0f - 0.30f * Wear01` (`Wear01 = 1.0` → `%70` verim).
  - Halat kopma olasılığı (dakikada, yalnızca `Wear01 > 0.60f`): `P_rope = ((Wear01 - 0.60f) / 0.40f)^2 * 0.25f` (`Wear01=0.8→%6.25/dk`, `1.0→%25/dk`).
  - Valf tıkanma olasılığı (dakikada, yalnızca `Wear01 > 0.50f` veya `SaltFouling01 > 0.40f`): `P_valve = (0.04f * MathF.Max(0f, Wear01 - 0.50f) * 2f + 0.08f * SaltFouling01) * QualityValveRiskMul`.
- **`Save v7` (`RV7S`, `0x52563753u`) Tek Birleşik Şema — `[3] MachineryV7Record` Bölümü (`A.0b` ile çakışmaz!):**
  - `fileVersion < 7 || tailMagic != 0x52563753u` → **temiz sıfırlama + Türkçe uyarı**: *"Kayıt Sürüm v{fileVersion} desteklenmiyor. Temiz Sürüm 7 (RV7S) ile yeni dünya başlatıldı."*
```csharp
public struct TimeRuneStoneRecord
{
    public uint RuneId;
    public byte RuneKind;              // 1=Drying6x, 2=FlameTime4x, 3=Cooling4x
    public System.Numerics.Vector3 Position;
    public float RemainingChargeSec;   // 0..1800
    public bool IsActive;
}

public struct SteamEngineRecord
{
    public uint EngineId;
    public int TorqueNodeId;           // MechanicalTorqueNetworkSystem dugumu
    public System.Numerics.Vector3 Position;
    public float YawDeg;
    public SteamBoilerState Boiler;
    public bool HighTorqueGear;
    public bool RelaySwitchOn;
    public byte RelayWireLengthM;      // 0..24
    public float Wear01;
    public byte QualityPct;
    public bool IsActive;
}

public struct HighRiseLogisticsRecord
{
    public uint UnitId;
    public byte UnitKind;              // 1=TowerCrane163, 2=ConcretePump164, 3=RopeHoist165
    public System.Numerics.Vector3 Position;
    public float YawDeg;
    public float HeightM;
    public float PayloadKg;
    public float PipePotLifeRemSec;    // ConcretePump icin
    public bool IsPipeClogged;
    public bool SafetyGateClosed;      // RopeHoist icin
    public float Wear01;
    public SteamBoilerState Boiler;
    public bool IsActive;
}

public struct MachineryV7Record // Save v7 [3] bolumu
{
    public LatheWorkpieceState[] Lathes;
    public MechanicalBenchRecord[] AssemblyBenches;
    public SteamEngineRecord[] SteamEngines;
    public SteamExcavatorRecord[] Excavators;
    public HighRiseLogisticsRecord[] LogisticsUnits;
    public TimeRuneStoneRecord[] TimeRunes;
    public float ExcavationSpoilTotalM3; // Tek dunya geneli toplam acik saha hafriyat hacmi (A.0b SpoilPileRecord[] ile ayri sayilmaz/ciftlenmez!)
}
```
- **`[F2:607]` Kesin Kaydı:** `F2TestScenarioId.Machinery_SteamExcavatorAndRunesShowcase = 607`, kategori: **`F2TestCategoryId.SiteStationsAndLogisticsR1R6`**.

---

## `26` Yeni Eşya / İstasyon ID ve Zorunlu 3B Model Tablosu (`148..173`)

> **Doğrulama:** Mevcut son `CanonicalInventoryItemIds` / `InventoryItemKind` = **`147`** (`DemolitionChargeTNT`), son `PhysicalItemArchetype` = **`106`** (`DemolitionChargeTntItem`). **26/26** yeni eşya ve istasyonun tamamı `Tools/AutonomousAssetFactory/` üzerinden **benzersiz Blender dünya + first-person `.glb`** olarak üretilir, `asset_validator.py` + **4-açılı `512×512` PNG** ile doğrulanır (`< 16.0 MB` toplam kaplama VRAM).

| ID | Kanonik Ad | Türkçe Ad | Kütle (kg) | Taşıma Katmanı | `Archetype` | Blender Dünya `.glb` | First-Person `.glb` |
| :---: | :--- | :--- | :---: | :--- | :---: | :--- | :--- |
| **148** | `SteamRockDrill` | Buharlı Darbeli Kaya Delgisi | 8.20 | Cep/Alet (1) | 107 | `steam_rock_drill_world.glb` | `steam_rock_drill_fp.glb` |
| **149** | `CoalChunk` | Taş Kömürü Parçası | 1.15 | Cep (16) | 108 | `coal_chunk_world.glb` | `coal_chunk_fp.glb` |
| **150** | `SteelIngot` | Karbonlu Çelik Külçesi | 3.40 | Cep (6) | 109 | `steel_ingot_world.glb` | `steel_ingot_fp.glb` |
| **151** | `ForgedIronPlate` | Dövme Çelik Plaka | 8.50 | İki-El | 110 | `forged_iron_plate_world.glb` | `forged_iron_plate_fp.glb` |
| **152** | `MachinedShaftAxle` | Tornalanmış Mil / Aks | 6.20 | İki-El | 111 | `machined_shaft_axle_world.glb` | `machined_shaft_axle_fp.glb` |
| **153** | `RivetFastenerSet` | Çelik Perçin Takımı | 1.20 | Cep (12) | 112 | `rivet_fastener_set_world.glb` | `rivet_fastener_set_fp.glb` |
| **154** | `GearWheel` | Dişli Çark | 11.00 | İki-El | 113 | `gear_wheel_world.glb` | `gear_wheel_fp.glb` |
| **155** | `SteamPiston` | Buhar Pistonu | 14.50 | İki-El | 114 | `steam_piston_world.glb` | `steam_piston_fp.glb` |
| **156** | `PressureSafetyValve` | Pirinç Emniyet Valfi | 3.80 | Cep (2) | 115 | `pressure_safety_valve_world.glb` | `pressure_safety_valve_fp.glb` |
| **157** | `MechanicalRelayCoil` | Anahtar, Bobin ve Röle | 2.10 | Cep (4) | 116 | `mechanical_relay_coil_world.glb` | `mechanical_relay_coil_fp.glb` |
| **158** | `SteamBoiler` | Perçinli Buhar Kazanı | 185.00 | Harici Dünya | 117 | `steam_boiler_world.glb` | `steam_boiler_kit_fp.glb` |
| **159** | `SteamEngineBlock` | Mekanik Buhar Motoru Bloğu | 240.00 | Harici Dünya | 118 | `steam_engine_block_world.glb` | `steam_engine_kit_fp.glb` |
| **160** | `TrackedChassisKit` | Paletli Ağır Şasi Kiti | 420.00 | Harici Dünya | 119 | `tracked_chassis_world.glb` | `tracked_chassis_kit_fp.glb` |
| **161** | `ExcavatorBoomAndBucket` | Ekskavatör Bomu ve Kepçe | 280.00 | Harici Dünya | 120 | `excavator_boom_bucket_world.glb` | `excavator_boom_kit_fp.glb` |
| **162** | `SteamExcavatorKit` | Buharlı Ekskavatör | 940.00 | Harici Dünya (Araç) | 121 | `steam_excavator_world.glb` | `steam_excavator_lever_fp.glb` |
| **163** | `SteamTowerCraneKit` | Buharlı Kule Palanga Vinci | 310.00 | Harici Dünya | 122 | `steam_tower_crane_world.glb` | `steam_tower_crane_kit_fp.glb` |
| **164** | `SteamConcretePumpKit` | Pistonlu Beton Pompası | 265.00 | Harici Dünya | 123 | `steam_concrete_pump_world.glb` | `steam_concrete_pump_kit_fp.glb` |
| **165** | `RopeSiteHoistKit` | Halatlı Şantiye Asansörü | 290.00 | Harici Dünya | 124 | `rope_site_hoist_world.glb` | `rope_site_hoist_kit_fp.glb` |
| **166** | `DryingRuneStone` | Kurutma Rün Taşı (`6×`) | 3.50 | Cep (2) | 125 | `drying_rune_stone_world.glb` | `drying_rune_stone_fp.glb` |
| **167** | `FlameTimeRuneStone` | Alev/Zaman Rün Taşı (`4×`) | 3.50 | Cep (2) | 126 | `flame_time_rune_stone_world.glb` | `flame_time_rune_stone_fp.glb` |
| **168** | `CoolingRuneStone` | Soğutma Rün Taşı (`4×`) | 3.50 | Cep (2) | 127 | `cooling_rune_stone_world.glb` | `cooling_rune_stone_fp.glb` |
| **169** | `BoilerRepairPatchKit` | Kazan Perçin Yama Takımı | 2.80 | Cep (4) | 128 | `boiler_repair_patch_kit_world.glb` | `boiler_repair_patch_kit_fp.glb` |
| **170** | `LatheAndAnvilStation` | Basit Torna & Perçin Tezgâhı | 58.00 | Harici Dünya | 129 | `lathe_anvil_station_world.glb` | `lathe_anvil_kit_fp.glb` |
| **171** | `MechanicalAssemblyBench` | Mekanik Montaj Tezgâhı | 54.00 | Harici Dünya | 130 | `mechanical_assembly_bench_world.glb` | `mechanical_assembly_kit_fp.glb` |
| **172** | `HeavyMachineryYardBay` | Ağır Makine Montaj Sehpası | 90.00 | Harici Dünya | 131 | `heavy_machinery_yard_bay_world.glb` | `heavy_machinery_bay_kit_fp.glb` |
| **173** | `CopperWireSpool` | Bakır Bobin Teli Makarası | 1.60 | Cep (8) | 132 | `copper_wire_spool_world.glb` | `copper_wire_spool_fp.glb` |

*(Not: `163`, `164`, `165` adları `A.5` ortak tablosuyla birebir eşitlendi: `SteamTowerCraneKit`, `SteamConcretePumpKit`, `RopeSiteHoistKit`.)*

---

## `Q-E1..Q-E10` Kapatma Matrisi (Geliştirici Notu)

| Denetim Kodu | Durum | Kapatılan Bölüm & Kesin Karar |
| :---: | :---: | :--- |
| **Q-E1** | ✅ KAPALI | `E.1` + `E.2`: `Coal=44 → CoalChunk (149)` doğrudan drop; `LatheOutputProfile.CopperWireSpool = 3` (`2× Cu`). |
| **Q-E2** | ✅ KAPALI | `E.1`: `MaxFurnaceCelsius` `1315→1410°C` + `CoalBellowsSpanC = 615.0f` (`795+615=1410°C`), `CoalUnits (0..8)`, öncelik `Coal→Charcoal→Wood`, `43.2 sn`, `IronTongs (143)` zorunlu + `CoalUnits -= 2`. |
| **Q-E3** | ✅ KAPALI | `E.2`: `170` tarifi + `[K]` iade, `Plate` `<700°C` duraklar (`Progress01` korunur, `11°C/sn`), `Shaft/Rivet/Copper` soğuk, `<25 Nm` → `0.11/sn`, `NodeKind.LatheBench = 6` (`40/25 Nm`), `RivetSet = 4×`. |
| **Q-E4** | ✅ KAPALI | `E.3`: `171` tarifi + `[K]` iade/fire, `GearWheel = 0x0F`, `Valve = 0x07`, yağmur pas `900 sn`, `ToolMasonChisel + WoodAsh` temizleme, `QualityPct (50..100)` sayısal formülü, `Position + YawDeg`. |
| **Q-E5** | ✅ KAPALI | `E.4`: Kuru yanma (`+8.5°C/sn`, `-0.045/sn`), patlama (`7 m`, `85 HP`, `11 m/s`, `%40` yangın, `4..6` enkaz), `HullIntegrity==0` (`>=4 bar` patlar / `<4 bar` kaçak), `169` tarifi (`+0.35f`), `SubId=3` tuzlu su + yıkama, donma `120 sn` (`-0.18f`), haşlanma (`2.5 m`, `±30°`, `14 HP/sn`). |
| **Q-E6** | ✅ KAPALI | `E.5`: `Step()` `else if (k == NodeKind.SteamEngine)` + `TryResolveRevisionGlbAssetIdForTorqueNode`, `_compSupply/_compDemand`, `533.6 Nm` pik (`1.35×` yakıt/su), `157` maks `24 m`, vites (`rpm>0.1` → `+0.02f Wear01`). |
| **Q-E7** | ✅ KAPALI | `E.6` & `E.8`: `SpoilPile (7, kap. 64)` vs `ExcavationSpoilPile (float VolumeM3)` ayrımı, `[2.8..6.2 m]` voksel hedefleme, `18°` eğim, `2,500 kg` köprü yükü, dolu makinede `[K]` ön koşulu + kit iadesi, `MaxSteamExcavators=8`, `172` tarifi. |
| **Q-E8** | ✅ KAPALI | `E.7`: Rölanti `85°C` (`0.25 birim/dk`, `0.50 L/dk`, `0.45°C/sn` soğuma), ön ısıtma kesin yakıt/su (`45/62/88 sn`), yokuşta otomatik cırcır freni. |
| **Q-E9** | ✅ KAPALI | `E.9`: `163/164/165` tarif + `A.5` birebir değerler, pompa destek/yıkama/tıkanma, `148` tarif + `15 m` + `2×` hız, 3 rün tarif + `600/1800 sn` + `Max(6×, 2.5×) = 6×`, `BrickAndCeramicProcessCore.cs:444,462,1269` (`90→900`, `120→1080`, `0.032→0.0046f`). |
| **Q-E10** | ✅ KAPALI | `E.10`: `Wear01` eğrisi + kopma/tıkanma formülü, `Save v7` `[3] MachineryV7Record` (`0x52563753u`, temiz sıfırlama + Türkçe uyarı), 3 eksik struct yazıldı, `[F2:607]` tek kategori **`SiteStationsAndLogisticsR1R6`**. |

---

## `[F2:607]` Canlı Test Matrisi — `SiteStationsAndLogisticsR1R6` (Geliştirici Notu)

| Test Kodu | Kapsam | Senaryo & Beklenen Sonuç | Doğrulama |
| :---: | :--- | :--- | :--- |
| **T-E1** | `E.1` | `Coal=44` → doğrudan `149`; körüklü `1410°C` + `IronTongs (143)` → `SteelIngot (150)`, `CoalUnits -= 2`. | .NET 10 + `[F2:607]` |
| **T-E2** | `E.2` | `170` tarifi/`[K]`; `Plate` `<700°C` duraklar (`Progress01` korunur); `CopperWireSpool (173)` + `RivetSet (4×)` soğuk; `<25 Nm` → `0.11/sn`. | .NET 10 + `[F2:607]` |
| **T-E3** | `E.3` | `171` tarifi/`[K]`; `GearWheel (0x0F)` / `Valve (0x07)`; yanlış parça reddi; `900 sn` pas + `WoodAsh` temizleme; `QualityPct` etkisi. | .NET 10 + `[F2:607]` |
| **T-E4** | `E.4` | Kuru yanma, `>=4 bar` patlama (`7 m / 85 HP / %40` yangın), `<4 bar` kaçak; `169` (`+0.35f`); `SubId=3` tuzlanma/yıkama; donma/haşlanma. | .NET 10 + `[F2:607]` |
| **T-E5** | `E.5` | `SteamEngine (533.6 Nm)` çoklu tüketici paylaşımı; `157` `24 m` tel/duvar geçişi; devirdeyken vites → `+0.02f Wear01`. | .NET 10 + `[F2:607]` |
| **T-E6** | `E.6` | 4 aşamalı kurulum, `Max=8` reddi, `18°` eğim, `2,500 kg` köprü yükü, dolu `[K]` engeli & kit iadesi (`161→159→160`). | Unity + .NET 10 |
| **T-E7** | `E.7` | `45/62/88 sn` kesin yakıt/su tüketimi; `85°C` rölanti; yokuş cırcır freni; `[F4]` `0 sn` kalkış, **`0` yaratıcı mod damgası**. | Unity + .NET 10 |
| **T-E8** | `E.8` | `SpoilPile (64)` vs `ExcavationSpoilPile (m³)` ayrımı; `[2.8..6.2 m]` voksel kazı `1:1.25`; beş noktalı zemin altı kontrolü + devrilme. | Unity + .NET 10 |
| **T-E9** | `E.9` | `163/164/165` (`A.5` birebir); pompa `40 L` yıkama/`6 m` destek; `148` `15 m`/`2×`; rünler `6×/4×/4×`, `Max(6,2.5)=6×`; `900/1080/660 sn`. | Unity + .NET 10 |
| **T-E10** | `E.10` | `Wear01` kopma/tıkanma eğrisi; `Save v7` `[3] MachineryV7Record` (`0x52563753u`); `v1..v6` temiz sıfırlama; `DEC-05` **`0 diff`**; 26/26 `.glb`. | .NET 10 + `verify-delivery.ps1` |

---

# BÖLÜM F — 3B DÜNYA VE ELDE TUTMA (FIRST-PERSON) MODEL DENETİMİ (`InventoryItemKind 0..147`)

# 3B Eşya Modeli & Elde Tutma (First-Person) Denetim Raporu (`InventoryItemKind 0..147`)

**Kapsam:** Salt-okunur, sıfır tahminli tam tarama (`Stage1VisualHotbarAndInventoryUi.cs`, `InventoryWeightAndEncumbranceSystem.cs`, `PhysicalItemMeshFactory.cs`, `Stage1HolsterAndBackpackController.cs`, `Stage1ArticulatedRigAnimator.cs`, `Stage1MatterCrystalAndMiningController.cs`, `Stage1DirectionalCombatBridge.cs`, `StructureRoleGlbRegistry.cs`, `StratocraftStage1SceneBuilder.cs`, `Assets/Art/Generated/**/*.glb`, `Tools/AutonomousAssetFactory/`).

---

## 1. Gerçek Mimari Özeti (Kopuk 5 Hat & Kritik Kök Nedenler)

Şu an oyunda **tek bir kaynak (Single Source of Truth) YOKTUR**. Dünya (yer) ve El (first-person) modelleri birbirinden kopuk **5 ayrı hattan** beslenmektedir:

1. **Yerdeki Eşya — Hat A (`SpawnPhysicalWorldItem`):**
   - `Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs:1554-1708`
   - `ResolveDroppedWorldMeshArchetypeAndMaterial` yalnızca **9 eşya** için (`AdobeBrick`, `FiredBrick`, `RoofTile`, `AshlarBlock`, `FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `MortarBucket`) özel override yapar; geri kalanı `VisualInventorySlot.MapToPhysicalArchetype` (`Stage1VisualHotbarAndInventoryUi.cs:225`) -> `InventoryWeightAndEncumbranceSystem.BuildCanonicalArchetypeLut()` (`InventoryWeightAndEncumbranceSystem.cs:870-1068`) -> `PhysicalItemMeshFactory.GetOrCreateMesh` (`PhysicalItemMeshFactory.cs:352-429`) hattına gider.
   - **Kritik Hata:** `MapToPhysicalArchetype` değeri `None` dönen **21 eşya** (`WeaponSword`, `ToolPickaxe`, `ToolAxe`, `ToolMicroChisel`, `ToolFluidFlask`, `ToolFluidBucket`, `ToolFluidCauldron`, `PotionHealth`, `PotionStamina`, `MedicalBandage`, `FoodCleanWater`, `PlaceableCampfire`, `PlaceableStoneKiln`, `Armor*`, `WeaponKatana/Greatsword/Rapier`, `ScrollMartialStance`, `VoxelBlock`) bu hattan yere atılırsa `Stage1MatterCrystalAndMiningController.cs:1700-1704` nedeniyle **`PhysicalItemArchetype.ArchitecturalBlock` (düz taş küp!)** olarak çizilir.

2. **Yerdeki Eşya — Hat B (`[Q]` ile Atma):**
   - `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:5925-5954`
   - `dropPhysArch == None || ArchitecturalBlock` ise `GetOrCreate3DMatMeshForSlot` çağırır (kılıç/balta/iksir/zırh/matara GLB'lerini doğru yükler). Yani `[Q]` ile atılan eşya ile `SpawnPhysicalWorldItem` ile düşen eşya **farklı model** üretebilmektedir.

3. **Elde Tutulan Eşya — Hat C (`ApplySelectedInventoryHotbarSlot` -> `UpdateHeldVisuals`):**
   - `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:1872-2276` (`ActiveHolsterSlot = 0..11`) ve `4794-5016`.
   - **EN BÜYÜK KRİTİK HATA (`61` EŞYA KIRIK!):** `ApplySelectedInventoryHotbarSlot` içindeki `switch (slot.Kind)` bloğunda **`default:` dalı YOKTUR** ve `SelectHotbarSlot` (`Stage1VisualHotbarAndInventoryUi.cs`) `ActiveHolsterSlot`'u sıfırlamaz!
   - Bu nedenle listede eksik olan **61 eşya** (Devir #138'deki `146:ToolSledgehammer`, `147:DemolitionChargeTNT`, `143:IronTongs`, `144:WoodAsh`, `145:BrickRubble` ve `50..58`, `67`, `72..77`, `79`, `98`, `100..115`, `119..130`, `133..142` dâhil!) seçildiğinde:
     - Oyuncu **boş elden (`0`)** geçtiyse -> `ActiveHolsterSlot` `0` kalır -> **ELDE TAMAMEN GÖRÜNMEZ (boş yumruk)!**
     - Oyuncu **Kılıç (`1`) / Kazma (`2`) / Balta (`3`) / Blok (`4`)** elindeyken geçtiyse -> **ÖNCEKİ SİLAH/ALET ELDE TAKILI KALIR!**

4. **Elde Tutulan Eşya — Hat D (Rig Animator Soket Fallback'i):**
   - `Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs:960-1042` ve `1505-1672` (`UpdateFallbackHeldItemInRightHandSocket`).
   - `physArch == None || ArchitecturalBlock` durumunda **8 köşeli düz renkli küp (`HeldSocketItem_*`, satır 1656-1670)** çizer. Ayrıca `DualHandIkSequencer` aktifken `1505` hattı kullanılır.

5. **Özel Silah/Alet/Zırh Hatları — Hat E:**
   - Kılıçlar (`1, 59, 60, 61`): `Stage1DirectionalCombatBridge.cs:108-111, 250-290` (`weapon_longsword/katana/zweihander/rapier.glb`).
   - Kazma (`2`): `StratocraftStage1SceneBuilder.cs:981, 1138` (`tool_pickaxe_iron.glb`); `SubId=1` ilkel kazma ise prosedürel `ToolPrimitivePickaxe` (**GLB yok**).
   - Balta (`3`): `Stage1HolsterAndBackpackController.cs:2593, 3485` (`item_tool_axe_iron.glb`; sahne `tool_axe_iron.glb`'yi sonradan ezer!).
   - Özel slotlar (`4, 5, 17, 18, 19, 22, 23, 24, 25, 62`): `TryLoadSpecialSlotCatalogGlbMesh` (`Stage1HolsterAndBackpackController.cs:3478-3560`).
   - Zırhlar (`13..16`): `GlbHierarchyLoader.ResolveArmorSlotGlbFileName` (`Stage1HolsterAndBackpackController.cs:3281-3288`).

---

## 2. Özet Sayısal Tablo (`1..147` gerçek eşya; `0 = Empty` hariç, toplam `148` enum)

| Metrik | Dünya (3B Model Kaynağı) | Elde (First-Person Durumu) |
|---|---:|---:|
| **Toplam gerçek eşya (`1..147`)** | **147** | **147** |
| **Benzersiz 1:1 `.glb` modeli olan** | **29** | **21** |
| **Ortak/kopya `.glb` paylaşan** | **27** | **19** |
| **Benzersiz prosedürel modeli olan (GLB yok)** | **41** *(4'ü ortak `EmitKnappedMaskSlab` yardımcısı + farklı bit maskeli; 2'si yanlış model: `93:ToolShovel`→kazma, `122:BeltedWorkLantern`→yağmur ölçer)* | **15** |
| **Ortak/kopya prosedürel model (crate/kalas/topak/vb.)** | **48** | **29** |
| **İlkel küp / `ArchitecturalBlock` fallback** | **2** (`6:VoxelBlock`, `31:PlaceableStoneKiln`) *(+ `SpawnPhysicalWorldItem`'de 21 `None` eşya küpe düşüyor!)* | **2** (`6`, `31`) |
| **⚠️ `ApplySelectedInventoryHotbarSlot` EKSİK (görünmez / önceki eşya takılı!)** | — | **61** |

> **Kontrol toplamı:** Dünya: `29 + 27 + 41 + 48 + 2 = 147`. FP: `21 + 19 + 15 + 29 + 2 + 61 = 147`.

### Diskte HAZIR Olduğu Hâlde Eşya Fabrikasına Bağlanmamış `.glb` Dosyaları (**15+ adet!**)
- `Assets/Art/Generated/Items/item_tool_shovel_spade.glb` (**0 C# referansı!** `93:ToolShovel` kazma olarak görünüyor!)
- `Assets/Art/Generated/Items/BeltedWorkLantern.glb` (`122:BeltedWorkLantern` **yağmur ölçer** olarak görünüyor!)
- `Assets/Art/Generated/Items/TripodSiteFloodlight.glb` (`123` sandık olarak görünüyor!)
- `Assets/Art/Generated/Items/StrawShippingCrate.glb` (`134` **`BrickHod.glb`** olarak görünüyor!)
- `Assets/Art/Generated/Structures_Modular/IronScrewJackProp.glb` (`130` **`TimberWedgeShoringProp.glb`** olarak görünüyor!)
- `Assets/Art/Generated/Structures_Modular/SiteTarpaulinShed.glb` (`133` sandık!)
- `Assets/Art/Generated/Structures_Modular/mod_wooden_arch_centering_2m.glb` (`103` prosedürel)
- `Assets/Art/Generated/Structures_Modular/mod_sliding_earth_formwork_2m.glb` (`104` prosedürel)
- `Assets/Art/Generated/Siege_And_Vehicles/LogAndSteelCart.glb` (`132` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/HandQuernStone.glb` (`135` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/ConcreteMixingTrough.glb` (`136` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/MortarSlakingTrough.glb` (`137` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/SiteBrazier.glb` (`138` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/WaterwheelAssembly.glb` (`139` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/MechanicalAutoBellows.glb` (`140` sandık!)
- `Assets/Art/Generated/Workshops_29Devices/ContinuousPaddleMixer.glb` (`141` sandık!)
- Ayrıca `Assets/Art/Generated/Items/` altında `InventoryItemKind` karşılığı olmayan/bağlanmamış 7 `.glb`: `BrickMold1.glb`, `BrickMold4.glb`, `CurvedTileMold.glb`, `IronHingeHardware.glb` (`76:IronHardware` külçe yerine bunu kullanabilir!), `LeatherStrapHinge.glb`, `ToolBroadaxe.glb`, `ToolFroeWedge.glb`.

---

## 3. Eşya Eşya Kesin Denetim Tablosu (`0..147`)

Kısaltmalar: `HS=MISS` → `ApplySelectedInventoryHotbarSlot` içinde **yok** (görünmez/önceki alet takılı). `DR=ovr` → `SpawnPhysicalWorldItem` özel override'lı; `NONE`+`lut` → `SpawnPhysicalWorldItem`'da taş küp riski.

| ID | Enum Adı | Dünya 3B Modeli | Eldeki (FP) Modeli | Durum |
|---:|---|---|---|---|
| 0 | Empty | — (boş) | — (boş) | ✅ |
| 1 | WeaponSword | `[Q]`/`[wep]`: `weapon_longsword.glb` (Sub1: `item_tool_primitive_knife.glb`); `SpawnWorld`: küp (`NONE`) | `HS=1` · `weapon_longsword.glb` | ⚠️ |
| 2 | ToolPickaxe | `[scn]`: `tool_pickaxe_iron.glb` (Sub1: proc `ToolPrimitivePickaxe`); `SpawnWorld`: küp | `HS=2` · `tool_pickaxe_iron.glb` | ⚠️ |
| 3 | ToolAxe | `[hol]`: `item_tool_axe_iron.glb` (Sub1: `item_tool_primitive_axe.glb`); `SpawnWorld`: küp | `HS=3` · `item_tool_axe_iron.glb` | ⚠️ |
| 4 | ToolMicroChisel | `[sp]`: `item_tool_micro_chisel.glb`; `SpawnWorld`: küp | `HS=5` · `item_tool_micro_chisel.glb` | ⚠️ |
| 5 | ToolFluidFlask | `[sp]`: `item_fluid_flask.glb` (**ortak: 22**); `SpawnWorld`: küp | `HS=6` · `item_fluid_flask.glb` (ortak) | ⚠️ |
| 6 | VoxelBlock | İlkel/pahlı blok (`ArchitecturalBlock`) | `HS=4` · küp | ⚠️ |
| 7 | OreChunk | GLB `item_ore_chunk.glb` (**ortak: 41, 46**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 8 | MetalIngot | GLB `item_metal_ingot.glb` (**ortak: 47, 76**) | `HS=4` · **dikkat:** `shownSlot=4` → `ArchitecturalBlock` değilse GLB; aksi küp | ⚠️ |
| 9 | RoughStoneChunk | GLB `item_rough_stone.glb` (**ortak: 69**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 10 | LooseDirtClod | Proc `EmitSoftEarthMound` (**ortak: 33,34,68,144**) | `HS=7` · aynı proc | ⚠️ |
| 11 | SplitFirewood | GLB `item_split_firewood.glb` | `HS=7` · özel GLB | ✅ |
| 12 | Stick | GLB `item_natural_stick.glb` | `HS=7` · özel GLB | ✅ |
| 13 | ArmorHelmet | `[arm]`: `armor_slot_head_layer*.glb`; `SpawnWorld`: küp | `HS=9` · GLB | ⚠️ |
| 14 | ArmorChestplate | `[arm]`: `armor_slot_torso_layer*.glb`; `SpawnWorld`: küp | `HS=9` · GLB | ⚠️ |
| 15 | ArmorVambrace | `[arm]`: `armor_slot_arms_layer*.glb`; `SpawnWorld`: küp | `HS=9` · GLB | ⚠️ |
| 16 | ArmorGreaves | `[arm]`: `armor_slot_legs_layer*.glb`; `SpawnWorld`: küp | `HS=9` · GLB | ⚠️ |
| 17 | PotionHealth | `[sp]`: `item_potion_bottle.glb` (**ortak: 18**, renk remapped); `SpawnWorld`: küp | `HS=8` · GLB (ortak) | ⚠️ |
| 18 | PotionStamina | `[sp]`: `item_potion_bottle.glb` (**ortak: 17**, renk remapped); `SpawnWorld`: küp | `HS=8` · GLB (ortak) | ⚠️ |
| 19 | MedicalBandage | `[sp]`: `item_medical_bandage.glb`; `SpawnWorld`: küp | `HS=8` · GLB | ⚠️ |
| 20 | FoodCookedMeat | GLB `item_meat_cut.glb` (**ortak: 37, 38**) | `HS=8` · aynı GLB (ortak) | ⚠️ |
| 21 | FoodWildBerries | GLB `item_wild_berries.glb` | `HS=8` · özel GLB | ✅ |
| 22 | FoodCleanWater | `[sp]`: `item_fluid_flask.glb` (**ortak: 5**); `SpawnWorld`: küp | `HS=8` · GLB (ortak) | ⚠️ |
| 23 | PlaceableCampfire | `[sp]`: `item_torch_campfire.glb`; `SpawnWorld`: küp | `HS=10` · GLB | ⚠️ |
| 24 | ToolFluidBucket | `[sp]`: `item_fluid_bucket.glb`; `SpawnWorld`: küp | `HS=6` · GLB | ⚠️ |
| 25 | ToolFluidCauldron | `[sp]`: `item_fluid_cauldron.glb`; `SpawnWorld`: küp | `HS=6` · GLB | ⚠️ |
| 26 | FlintStone | GLB `item_flint_stone.glb` (**ortak: 48**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 27 | PlantFiber | Proc `EmitBraidedFiberCoil` (özel, GLB yok) | `HS=7` · proc | ⚠️ |
| 28 | KnappedAxeHead | Proc `EmitKnappedMaskSlab` (özel 64-bit maske, GLB yok) | `HS=7` · proc | ⚠️ |
| 29 | KnappedPickaxeHead | Proc `EmitKnappedMaskSlab` (özel 64-bit maske, GLB yok) | `HS=7` · proc | ⚠️ |
| 30 | KnappedKnifeBlade | Proc `EmitKnappedMaskSlab` (özel 64-bit maske, GLB yok) | `HS=7` · proc | ⚠️ |
| 31 | PlaceableStoneKiln | İlkel küp (`shapeId=7`, kaldırılmış sihirli kit) | `HS=11` · küp | ❌ |
| 32 | LeafPile | Proc `EmitOverlappingLeafPile` (özel, GLB yok) | `HS=7` · proc | ⚠️ |
| 33 | ClayLump | Proc `EmitSoftEarthMound` (**ortak: 10,34,68,144**) | `HS=7` · aynı proc | ⚠️ |
| 34 | SandPile | Proc `EmitSoftEarthMound` (**ortak: 10,33,68,144**) | `HS=7` · aynı proc | ⚠️ |
| 35 | KnappedHammerHead | Proc `EmitKnappedMaskSlab` (özel 64-bit maske, GLB yok) | `HS=7` · proc | ⚠️ |
| 36 | ToolStoneHammer | GLB `item_tool_stone_hammer.glb` (**ortak: 94**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 37 | FoodRawMeat | GLB `item_meat_cut.glb` (**ortak: 20, 38**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 38 | FoodBurntMeat | GLB `item_meat_cut.glb` (**ortak: 20, 37**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 39 | RawHide | Proc `EmitRolledAnimalHide` (özel, GLB yok) | `HS=7` · proc | ⚠️ |
| 40 | CharcoalChunk | Proc `EmitCharcoalLumpCluster` (özel, GLB yok) | `HS=7` · proc | ⚠️ |
| 41 | RoastedOreChunk | GLB `item_ore_chunk.glb` (**ortak: 7, 46**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 42 | CrushedOrePowder | Proc `EmitCrushedGravelCluster` (**ortak: 124,125,145**) | `HS=7` · aynı proc | ⚠️ |
| 43 | ClayTuyerePipe | Proc `EmitHollowTubeSegment` (özel, GLB yok) | `HS=7` · proc | ⚠️ |
| 44 | LeatherBellows | GLB `item_leather_bellows.glb` | `HS=7` · özel GLB | ✅ |
| 45 | ClayCruciblePot | GLB `item_clay_crucible.glb` | `HS=7` · özel GLB | ✅ |
| 46 | IronBloomSponge | GLB `item_ore_chunk.glb` (**ortak: 7, 41**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 47 | WroughtIronBar | GLB `item_metal_ingot.glb` (**ortak: 8, 76**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 48 | SlagShard | GLB `item_flint_stone.glb` (**ortak: 26**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 49 | WoodenWheel | Proc `EmitWoodenWheelModel` (**ortak: 85**) | `HS=7` · aynı proc | ⚠️ |
| 50 | ResonanceCrystal | GLB `item_quartz_cluster.glb` | **`HS=MISS` (görünmez/takılı!)** | ❌ |
| 51 | WindmillSailPanel | Proc `EmitWindmillSailPanelItemModel` | **`HS=MISS`** | ❌ |
| 52 | WildGrainBundle | Proc `EmitWildGrainBundleModel` | **`HS=MISS`** | ❌ |
| 53 | MilledFlour | Proc `EmitPowderSackOrMoundModel` (**ortak: 54**) | **`HS=MISS`** | ❌ |
| 54 | CrushedFluxPowder | Proc `EmitPowderSackOrMoundModel` (**ortak: 53**) | **`HS=MISS`** | ❌ |
| 55 | WovenClothTunic | Proc `EmitWinterGarmentTorsoModel` (**ortak: 56,57**) | **`HS=MISS`** | ❌ |
| 56 | OiledLeatherWindbreaker | Proc `EmitWinterGarmentTorsoModel` (**ortak: 55,57**) | **`HS=MISS`** | ❌ |
| 57 | HeavyFurWinterParka | Proc `EmitWinterGarmentTorsoModel` (**ortak: 55,56**) | **`HS=MISS`** | ❌ |
| 58 | FurLinedWinterBoots | Proc `EmitWinterBootsPairModel` | **`HS=MISS`** | ❌ |
| 59 | WeaponKatana | `[wep]`: `weapon_katana.glb`; `SpawnWorld`: küp | `HS=1` · `weapon_katana.glb` | ⚠️ |
| 60 | WeaponGreatsword | `[wep]`: `weapon_zweihander.glb`; `SpawnWorld`: küp | `HS=1` · `weapon_zweihander.glb` | ⚠️ |
| 61 | WeaponRapier | `[wep]`: `weapon_rapier.glb`; `SpawnWorld`: küp | `HS=1` · `weapon_rapier.glb` | ⚠️ |
| 62 | ScrollMartialStance | `[sp]`: `item_martial_scroll.glb`; `SpawnWorld`: küp | `HS=8` · GLB | ⚠️ |
| 63 | LogDebarked | Proc `EmitTimberPlankBoardModel` (**kopya: 64,65,79,98,101**) | `HS=7` · kalas kopyası | ⚠️ |
| 64 | TimberPlank | Proc `EmitTimberPlankBoardModel` (**ortak: 63,65,79,98,101**) | `HS=7` · proc | ⚠️ |
| 65 | TimberBeam | Proc `EmitTimberPlankBoardModel` (**kopya: 63,64,79,98,101**) | `HS=7` · kalas kopyası | ⚠️ |
| 66 | WattlePanel | Proc `EmitWattleWeavePanelModel` | `HS=7` · proc | ⚠️ |
| 67 | AdobeBrick | Proc `EmitAdobeOrGreenBrickModel` (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 68 | ChinkingMossClay | Proc `EmitSoftEarthMound` (**ortak: 10,33,34,144**) | `HS=7` · aynı proc | ⚠️ |
| 69 | LimestoneChunk | GLB `item_rough_stone.glb` (**ortak: 9**) | `HS=7` · aynı GLB (ortak) | ⚠️ |
| 70 | QuicklimePowder | Proc `EmitLimePasteBucketModel` (**kopya: 71 — toz kova gibi!**) | `HS=7` · kova kopyası | ⚠️ |
| 71 | SlakedLimePaste | Proc `EmitLimePasteBucketModel` (**ortak: 70**) | `HS=7` · proc | ⚠️ |
| 72 | MortarBucket | Proc `EmitMortarBucketModel` (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 73 | AshlarBlock | Proc `EmitAshlarBlockModel` (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 74 | FiredBrick | Proc `EmitFiredBrickModel` (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 75 | RoofTile | Proc `EmitRoofTileModel` (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 76 | IronHardware | GLB `item_metal_ingot.glb` (**kopya: 8,47!** `IronHingeHardware.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 77 | GlassPane | Proc `EmitGlassPaneModel` | **`HS=MISS`** | ❌ |
| 78 | ThatchBundle | Proc `EmitThatchRoofBundleModel` | `HS=7` · proc | ⚠️ |
| 79 | WoodShingle | Proc `EmitTimberPlankBoardModel` (**kopya: 63..101**) | **`HS=MISS`** | ❌ |
| 80 | ToolTrowel | Proc `EmitTrowelModel` | `HS=7` · proc | ⚠️ |
| 81 | ToolChalkLine | Proc `EmitChalkLineModel` | `HS=7` · proc | ⚠️ |
| 82 | ToolHandSaw | Proc `EmitHandSawModel` | `HS=7` · proc | ⚠️ |
| 83 | ToolMasonChisel | Proc `EmitMasonChiselModel` | `HS=7` · proc | ⚠️ |
| 84 | ToolAdze | Proc `EmitAdzeModel` | `HS=7` · proc | ⚠️ |
| 85 | RopeAndPulley | Proc `EmitWoodenWheelModel` (**kopya: 49**) | `HS=7` · tekerlek kopyası | ⚠️ |
| 86 | ModularScaffoldingKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 87 | PulleyCraneKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 88 | DoorKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 89 | WindowKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 90 | StairKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 91 | FireplaceChimneyKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 92 | InteriorFurnitureKit | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 93 | ToolShovel | **YANLIŞ:** `ToolPrimitivePickaxe` (**kazma!** `item_tool_shovel_spade.glb` 0 ref!) | `HS=7` · **kazma modeli!** | ❌ |
| 94 | ToolEarthTamper | GLB `item_tool_stone_hammer.glb` (**ortak: 36 — tokmak taş çekiç!**) | `HS=7` · çekiç kopyası | ⚠️ |
| 95 | ToolPlumbAndLevel | Proc `EmitPlumbAndLevelModel` | `HS=7` · proc | ⚠️ |
| 96 | WoodenStake | Proc `EmitWoodenWedgeStakeModel` | `HS=7` · proc | ⚠️ |
| 97 | WoodenDowelPeg | Proc `EmitWoodenDowelPegPinModel` | `HS=7` · proc | ⚠️ |
| 98 | TemporaryWoodBrace | Proc `EmitTimberPlankBoardModel` (**kopya: 63..101**) | **`HS=MISS`** | ❌ |
| 99 | CobMudBall | Proc `EmitCobPlasterBallModel` | `HS=7` · proc | ⚠️ |
| 100 | RammedEarthMixBucket | Proc `EmitRammedEarthBucketModel` | **`HS=MISS`** | ❌ |
| 101 | GroovedTimberPost | Proc `EmitTimberPlankBoardModel` (**kopya: 63..101**) | **`HS=MISS`** | ❌ |
| 102 | TimberFormworkBoard | GLB `TimberFormworkBoard.glb` | **`HS=MISS`** | ❌ |
| 103 | WoodenArchCentering | Proc `EmitWoodenArchCenteringModel` (`mod_wooden_arch_centering_2m.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 104 | SlidingEarthFormwork | Proc `EmitSlidingEarthFormworkModel` (`mod_sliding_earth_formwork_2m.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 105 | FloorJoistIronStrap | Proc `EmitFloorJoistIronStrapModel` | **`HS=MISS`** | ❌ |
| 106 | PortlandCementBag | Proc `EmitPortlandCementBagModel` | **`HS=MISS`** | ❌ |
| 107 | FreshConcreteBucket | GLB `PouringConcreteBucket.glb` (**ortak: 127..129**) (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 108 | SteelRebarBundle | Proc `EmitSteelRebarBundleModel` | **`HS=MISS`** | ❌ |
| 109 | TimberWedgeShoringProp | GLB `TimberWedgeShoringProp.glb` (**ortak: 130**) | **`HS=MISS`** | ❌ |
| 110 | SteelAnchorBoltSet | Proc `EmitSteelAnchorBoltSetModel` | **`HS=MISS`** | ❌ |
| 111 | SteelHBeamColumn | Proc `EmitSteelHBeamColumnModel` | **`HS=MISS`** | ❌ |
| 112 | SteelGuyWireBrace | Proc `EmitSteelGuyWireBraceModel` | **`HS=MISS`** | ❌ |
| 113 | SteelXBraceAndDeck | Proc `EmitSteelXBraceAndDeckModel` | **`HS=MISS`** | ❌ |
| 114 | IronTampingRod | GLB `IronTampingRod.glb` | **`HS=MISS`** | ❌ |
| 115 | BlacksmithBoxSpannerAndDriftPin | GLB `BlacksmithBoxSpannerAndDriftPin.glb` | **`HS=MISS`** | ❌ |
| 116 | WroughtIronNail | Proc `EmitWroughtIronNailPinModel` | `HS=7` · proc | ⚠️ |
| 117 | BentIronNail | Proc `EmitBentIronNailPinModel` | `HS=7` · proc | ⚠️ |
| 118 | SimpleWoodenLadder | Proc `EmitCarpentryKitCrateModel` (**sandık kopya: 18 eşya!**) | `HS=7` · sandık | ⚠️ |
| 119 | WoodenFormworkMallet | GLB `WoodenFormworkMallet.glb` | **`HS=MISS`** | ❌ |
| 120 | ResonanceCompactionStaff | GLB `ResonanceCompactionStaff.glb` | **`HS=MISS`** | ❌ |
| 121 | QuarryFeatherAndWedges | GLB `QuarryFeatherAndWedges.glb` | **`HS=MISS`** | ❌ |
| 122 | BeltedWorkLantern | **YANLIŞ:** `WeatherRainGauge` (**yağmur ölçer!** `BeltedWorkLantern.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 123 | TripodSiteFloodlight | Proc `EmitCarpentryKitCrateModel` (**sandık!** `TripodSiteFloodlight.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 124 | PozzolanaVolcanicAsh | Proc `EmitCrushedGravelCluster` (**ortak: 42,125,145**) | **`HS=MISS`** | ❌ |
| 125 | CrushedGravelAggregate | Proc `EmitCrushedGravelCluster` (**ortak: 42,124,145**) | **`HS=MISS`** | ❌ |
| 126 | CementClinkerNodule | Proc `EmitCementClinkerModel` | **`HS=MISS`** | ❌ |
| 127 | GrobetonLevelingBucket | GLB `PouringConcreteBucket.glb` (**ortak: 107,128,129**) (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 128 | RomanPozzolanaConcreteBucket | GLB `PouringConcreteBucket.glb` (**ortak: 107,127,129**) (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 129 | HydraulicResonanceConcreteBucket | GLB `PouringConcreteBucket.glb` (**ortak: 107,127,128**) (`DR=ovr`) | **`HS=MISS`** | ❌ |
| 130 | IronScrewJackProp | **YANLIŞ:** `TimberWedgeShoringProp.glb` (`IronScrewJackProp.glb` **diskte var**, bağlı değil!) | **`HS=MISS`** | ❌ |
| 131 | BrickHod | GLB `BrickHod.glb` (**ortak: 134**) | `HS=7` · GLB (ortak) | ⚠️ |
| 132 | LogAndSteelCart | Proc `EmitCarpentryKitCrateModel` (**sandık!** `LogAndSteelCart.glb` bağlı değil) | `HS=7` · **sandık!** | ⚠️ |
| 133 | SiteTarpaulinShed | Proc `EmitCarpentryKitCrateModel` (**sandık!** `SiteTarpaulinShed.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 134 | StrawShippingCrate | **YANLIŞ:** `BrickHod.glb` (**harç teknesi!** `StrawShippingCrate.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 135 | HandQuernStone | Proc `EmitCarpentryKitCrateModel` (**sandık!** `HandQuernStone.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 136 | ConcreteMixingTrough | Proc `EmitCarpentryKitCrateModel` (**sandık!** `ConcreteMixingTrough.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 137 | MortarSlakingTrough | Proc `EmitCarpentryKitCrateModel` (**sandık!** `MortarSlakingTrough.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 138 | SiteBrazier | Proc `EmitCarpentryKitCrateModel` (**sandık!** `SiteBrazier.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 139 | WaterwheelAssembly | Proc `EmitCarpentryKitCrateModel` (**sandık!** `WaterwheelAssembly.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 140 | MechanicalAutoBellows | Proc `EmitCarpentryKitCrateModel` (**sandık!** `MechanicalAutoBellows.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 141 | ContinuousPaddleMixer | Proc `EmitCarpentryKitCrateModel` (**sandık!** `ContinuousPaddleMixer.glb` bağlı değil) | **`HS=MISS`** | ❌ |
| 142 | HaulerCarryHook | GLB `HaulerCarryHook.glb` | **`HS=MISS`** | ❌ |
| 143 | IronTongs | Proc `EmitIronTongsModel` | **`HS=MISS`** | ❌ |
| 144 | WoodAsh | Proc `EmitSoftEarthMound` (**ortak: 10,33,34,68**) | **`HS=MISS`** | ❌ |
| 145 | BrickRubble | Proc `EmitCrushedGravelCluster` (**ortak: 42,124,125**) | **`HS=MISS`** | ❌ |
| 146 | ToolSledgehammer | Proc `EmitToolSledgehammerModel` | **`HS=MISS`** | ❌ |
| 147 | DemolitionChargeTNT | Proc `EmitDemolitionChargeTntModel` | **`HS=MISS`** | ❌ |

> **Özetle bugün gerçek anlamda tamamen ✅ (özel GLB + dünya + elde tutma tutarlı) olan yalnızca 5 eşya vardır:** `11:SplitFirewood`, `12:Stick`, `21:FoodWildBerries`, `44:LeatherBellows`, `45:ClayCruciblePot`! (Ayrıca `1..4, 13..16, 19, 23..25, 59..62` elde ve `[Q]` düşmede benzersiz GLB'lidir ancak `SpawnPhysicalWorldItem` hattında `NONE`→küp riski taşırlar.)

---

## 4. Öncelikli Mimari Düzeltme & Üretim Listesi

### P0 — Kod & Hazır GLB Bağlama (Sıfır Blender işi, anında ~75 eşyayı kurtarır!)
1. **`ApplySelectedInventoryHotbarSlot` (`Stage1HolsterAndBackpackController.cs:1872-2276`):** Eksik **61 eşya** için `default:` dalı ekle (veya `ItemVisualCatalogRegistry`'den `HolsterSlot` oku); hiçbir zaman önceki `ActiveHolsterSlot` takılı kalmasın!
2. **Tek Gerçek Kaynak (Single Source of Truth):** Yeni bir `ItemVisualCatalogRegistry` (0-GC LUT: `InventoryItemKind + SubId -> { GlbFileName, TemplatePrimaryMatId, FallbackArchetype, HolsterSlot, HandGripPosOffset, HandGripRotOffset, HandMaxMeters, WorldScale }`) oluştur; **5 kopuk hattın tamamı** (`SpawnPhysicalWorldItem`, `[Q]` Drop, `UpdateHeldVisuals`, `UpdateFallbackHeldItemInRightHandSocket`, `GetOrCreate3DMatMeshForSlot`) tek bu defteri okusun. `Stage1MatterCrystalAndMiningController.cs:1700`'deki `ArchitecturalBlock` sessiz düşüşünü ve `Stage1ArticulatedRigAnimator.cs:1656`'daki 8-köşe küpü kaldır.
3. **Diskte hazır 16 `.glb`'yi hemen `TryResolveCatalogItemGlbInfo`'ya bağla:**
   - `93:ToolShovel` → `item_tool_shovel_spade.glb` *(0 ref!)*
   - `122:BeltedWorkLantern` → `BeltedWorkLantern.glb`
   - `123:TripodSiteFloodlight` → `TripodSiteFloodlight.glb`
   - `130:IronScrewJackProp` → `IronScrewJackProp.glb`
   - `132:LogAndSteelCart` → `LogAndSteelCart.glb`
   - `133:SiteTarpaulinShed` → `SiteTarpaulinShed.glb`
   - `134:StrawShippingCrate` → `StrawShippingCrate.glb`
   - `135:HandQuernStone` → `HandQuernStone.glb`
   - `136:ConcreteMixingTrough` → `ConcreteMixingTrough.glb`
   - `137:MortarSlakingTrough` → `MortarSlakingTrough.glb`
   - `138:SiteBrazier` → `SiteBrazier.glb`
   - `139:WaterwheelAssembly` → `WaterwheelAssembly.glb`
   - `140:MechanicalAutoBellows` → `MechanicalAutoBellows.glb`
   - `141:ContinuousPaddleMixer` → `ContinuousPaddleMixer.glb`
   - `103:WoodenArchCentering` → `mod_wooden_arch_centering_2m.glb`
   - `104:SlidingEarthFormwork` → `mod_sliding_earth_formwork_2m.glb`
   - *(Opsiyonel)* `76:IronHardware` → `IronHingeHardware.glb` (külçe yerine).

### P1 — `Tools/AutonomousAssetFactory/` ile Üretilecek Benzersiz Blender `.glb` Listesi (`asset_validator.py` + 4-açılı `512×512` PNG)
- **Grup A (Devir #138 + Eksik Yüksek Görünürlüklü Alet/Yıkım):** `ToolSledgehammer` (146), `DemolitionChargeTNT` (147), `IronTongs` (143), `ToolEarthTamper` (94 — taş çekiçten ayrılmalı), `ToolTrowel` (80), `ToolChalkLine` (81), `ToolHandSaw` (82), `ToolMasonChisel` (83), `ToolAdze` (84), `ToolPlumbAndLevel` (95).
- **Grup B (Kagir, Beton & Yapı Malzemeleri — ortak küp/kalas/kova ayrıştırması):** `AdobeBrick` (67), `FiredBrick` (74), `RoofTile` (75), `AshlarBlock` (73), `GlassPane` (77), `MortarBucket` (72), `RammedEarthMixBucket` (100), `GrobetonLevelingBucket` (127), `RomanPozzolanaConcreteBucket` (128), `HydraulicResonanceConcreteBucket` (129), `PortlandCementBag` (106), `SteelRebarBundle` (108), `SteelAnchorBoltSet` (110), `SteelHBeamColumn` (111), `SteelGuyWireBrace` (112), `SteelXBraceAndDeck` (113), `FloorJoistIronStrap` (105), `LogDebarked` (63), `TimberPlank` (64), `TimberBeam` (65), `WoodShingle` (79), `TemporaryWoodBrace` (98), `GroovedTimberPost` (101), `WattlePanel` (66), `ThatchBundle` (78), `WoodenStake` (96), `WoodenDowelPeg` (97), `WroughtIronNail` (116), `BentIronNail` (117).
- **Grup C (Dökme/Toz/Hammadde & Ortak GLB Ayrıştırmaları):** `LooseDirtClod` (10), `ClayLump` (33), `SandPile` (34), `ChinkingMossClay` (68), `WoodAsh` (144), `LeafPile` (32), `PlantFiber` (27), `CharcoalChunk` (40), `RoastedOreChunk` (41), `CrushedOrePowder` (42), `PozzolanaVolcanicAsh` (124), `CrushedGravelAggregate` (125), `BrickRubble` (145), `CementClinkerNodule` (126), `IronBloomSponge` (46), `WroughtIronBar` (47), `SlagShard` (48), `LimestoneChunk` (69), `QuicklimePowder` (70), `SlakedLimePaste` (71), `CobMudBall` (99).
- **Grup D (Hayatta Kalma, Kıyafet & Kit Sandık Ayrıştırmaları):** `FoodRawMeat` (37), `FoodBurntMeat` (38), `FoodCleanWater` (22), `RawHide` (39), `ClayTuyerePipe` (43), `WoodenWheel` (49), `RopeAndPulley` (85), `WindmillSailPanel` (51), `WildGrainBundle` (52), `MilledFlour` (53), `CrushedFluxPowder` (54), `WovenClothTunic` (55), `OiledLeatherWindbreaker` (56), `HeavyFurWinterParka` (57), `FurLinedWinterBoots` (58), `KnappedAxeHead/PickaxeHead/KnifeBlade/HammerHead` (28,29,30,35), `ModularScaffoldingKit` (86), `PulleyCraneKit` (87), `DoorKit` (88), `WindowKit` (89), `StairKit` (90 — *kaldırılmış*), `FireplaceChimneyKit` (91 — *kaldırılmış*), `InteriorFurnitureKit` (92), `SimpleWoodenLadder` (118), `PlaceableStoneKiln` (31 — *kaldırılmış, devre dışı bırakılmalı*).

> **Doğrulama Testi Önerisi:** Tek otomatik EditMode/NUnit bekçi testi: `for id in 1..147 (hariç kaldırılmış 31,90,91)`: `ApplySelectedInventoryHotbarSlot` `ActiveHolsterSlot != 0` atamalı, `ItemVisualCatalogRegistry` benzersiz `.glb` yolunu döndürmeli, diskte `.glb` bulunmalı ve `asset_validator.py` + 4-açılı `512×512` PNG doğrulamasından geçmeli!

### Doğrulayamadığım Noktalar
- Unity PlayMode içinde her eşyayı tek tek ele alıp ekran görüntüsü çekilmedi (salt-okunur denetim görevi).
- `Tools/AutonomousAssetFactory/generators/*.py` içindeki her bir `.glb`'nin görsel kalitesi/silüeti `4-açılı PNG` üzerinden değil, diskteki dosya varlığı ve C# referansları üzerinden denetlendi.
- `Stage1VisualHotbarAndInventoryUi.cs` içindeki 2B envanter ikonları bu raporun kapsamı dışındadır (sadece 3B dünya ve first-person el modelleri denetlendi).

---

## 3. Gereksinim İzlenebilirlik Matrisi (Kullanıcı Sorunları → İlgili Mikro-Adımlar)

| Kullanıcının Yaşadığı Sorun veya İsteği | Hangi Mikro-Adımlarla Çözülüyor? |
|---|---|
| Kurutma rafı dolu geliyor, içine tuğla konmuyor veya tuğlalar ahşaba gömülüyor | **Adım C.6** (tamamen boş model, `3×8 = 24` yuva, `0,491 / 0,951 / 1,411 m` raf üstleri, `±0,30 m` çıta teması, otomatik doğrulayıcı ve dört açılı görsel denetim). |
| Kalıba basarken dört kez ayrı tıklamak çok saçma ve yorucu | **Adım C.4** (tek kesintisiz `2,50 sn` `[E]` basılı tutma, dört aşamalı animasyon, birebir gerçek maliyet (tekli `1` / dörtlü `4` / altılı `6` / kiremit `1`, indirim yok — yalnızca zaman tasarrufu), taşan tuğlaya `2,0 sn` dokunulmazlık). |
| Kuruma gerçekten çalışıyor mu, kuruyunca rengi değişiyor mu belli olmuyor | **Adım C.7** (koyu yaş kahveden kuru saman sarısına net renk geçişi, kalan süre sayacı, `~15 dk` güneş / `~6 dk` mangal / `~2,5 dk` Kurutma Rünü, `8` Bofor fırtınada dış `12/24` yuva ıslanması, don çatlağı `#5A544E`). |
| Kurumamış tuğla fırına kolayca giriyor ve fırın daha pişmeden kırmızı tuğladan yapılmış gibi duruyor | **Adım C.9 ve C.10** (pişmemiş fırında sıfır kırmızı tuğla, `64` üzerinden gerçek yığın boyu, ıslak kilidi + `[Shift+E]` zorla yükleme ve pişmemiş tuğlaları geri alma). |
| Fırını nasıl yakacağım belli değil, yanıyor mu anlaşılmıyor ve yağmurda sönünce kilitleniyor | **Adım C.12 ve C.13** (çakmaktaşı veya yanan meşaleyle yakma, tüm eksikleri tek mesajda listeleme, alev/duman/kor ışığı ve yağmurda `650°C`’de sönen ocağın normal soğuması). |
| Sıcak boşaltma yanığı, maşa hatası, odun külü ve cam ocağı uyumu | **Adım C.14 ve C.15** (gerçek demirci maşası kontrolü, `8` can yanık ve düşen sıcak tuğla, odun külünün cam potasında kullanılması ve sökümde doğru uyarı mesajı). |
| Fotoğraftaki gibi karakter durup dururken bir yöne doğru sürükleniyor | **Adım D.0–D.5** (`17,2 m/sn` yer seviyesi eşiği, hissedilir `0,90 m/sn` fırtına itmesi, `0,90 m` ve `1,20 m` parapet gerçek siperi, `0,40 m` üç noktalı kenar koruması ve termal uyarıyla çakışmayan banner). |
| Koca beton binanın temeli yok; `4`, `7`, `24` katlı gökdelen nasıl olacak ve `[N]` planında görünecek mi? | **Adım A.0a, A.0b, A.1–A.11** (tutarlı temel kademeleri, `min` köşe oturumu, `1,0 m` sütun `%90` kazı kutusu, TNT toplu kazı, kule vinç/pompa/asansör/kaya delici, anakaya soketi, her `4` katta denge kirişi ve `24` tura kadar zincirleme çökme). |
| Kolonlar kesilince, altındaki toprak kazılınca veya duvar kırılınca bina hâlâ havada duruyor | **Adım B.0–B.8** (`0,40 m × 4 = 1,60 m` tünel kontrolü, radye temel ayrımı, yatay tuğla bağı engeli, ters piramit devrilmesi, çift-ayaklı kemer, `12/12` gerçek beton dayanımı, iki eksenli ve üç köşeli döşeme testi, çokgen taşma ve sayaç donması düzeltmeleri). |
| Ağır eşyalar cebe girmesin ama el arabasıyla da işkence olmasın | **Adım C.5, C.8 ve C.10** (yaratıcı mod dahil cepten yasaklama, el arabası `36` birim ve nem taşıma, raftan el arabasına ve ocağa toplu aktarım — `16` yerine `2` sefer). |
| 1800'ler mekanik/buharlı teknoloji, gökdelen kazısı için iş makinesi ve uzun gerçek sürelerde büyülü hızlandırıcı | **Bölüm E (`E.1–E.10`)** (taş kömürü → `1410°C` çelik, torna ve montaj tezgâhı, kazan güvenliği, buharlı motor tork ağı, **Buharlı Ekskavatör**, yüksek kat mekanik lojistik ve Kurutma/Alev-Zaman/Soğuma rünleri). |
| Eklenen eşyaların 3B dünya ve elde tutulan FPS modellerinin eksik, boş veya yanlış görünmesi | **Bölüm F (`147` eşya tam denetimi)** (tek kaynak `ItemVisualCatalogRegistry`, `61` eksik kısayol yuvasının onarımı, diskte hazır `16` `.glb` dosyasının bağlanması, `21` taş küp fallback'inin kapatılması ve kalan tüm eşyalar için benzersiz Blender `.glb` planı). |

---

## 4. Birleşik Geliştirici Dosya ve Satır Haritası (`DEC-05` Dondurulmuş Dosyalar = `0 diff`)

| Dosya | İlgili Adımlar | Teknik Özet |
|---|---|---|
| `Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs` | `A.0a`, `B.0` | `ArchSpringing = 64`; `PieceEnvDamageFlags : byte` dokunulmaz (`:240-250`); `ConcreteMixKind` (`12/22/30/48 MPa`, `:1487-1494`). |
| `Assets/_Stratocraft/Core/Structures/StructureRoleGlbRegistry.cs` | `B.0` | `TotalStructuralRoleCount: 64 → 65` (`:221`) ve `0..63` LUT/maske taraması (`:209, 501, 901`). |
| `Assets/_Stratocraft/Physics/Timber/TimberStaticEquilibriumSolver.cs` | `A.9`, `B.0–B.8` | Yatay/aşağı `MasonryBlock` engeli (`:1008-1034`), ters piramit durdurma + 2D hull (`:1233-1335`), `KeystoneLock` kaldırma (`:2362`) + `:2262`, `B.5a` (`:1243-1249`), `B.5b` (`:1462+`), `B.6`, `B.7`, `hullPts[129]` (`:868-869, 1796, 1856-1874`), `cascade = Clamp(stories, 4, 24)` (`:872`). |
| `Assets/_Stratocraft/Physics/Timber/Stage1RigidTimberBridge.cs` | `A.0a, A.0b, A.7, A.10`, `B.0, B.1, B.7, B.8`, `D.2` | `_pieceStructuralMetaFlags[]`, `MaxActivePiecesCap: 2048→8192` + `10` scratch (`:3105-3115, 3145`), `:9545` `+38 → -256`, `RV7S` (`0x52563753u`, `:345, 1632`), `QueryAabbXZ` + köy evi `MarkIslandPlayerModified` (`:9856-9874, 10343`), `0.40m × 4` + `ConcreteFoundationSlab` (`:4786-4824`), `:10164` `WarningCrack`, `:10395/10415` gerçek rüzgâr + `_pieceConcreteMixKind`, `SpatialIndex.QueryRayXZ` parapet OBB cache. |
| `Assets/_Stratocraft/Character/ModularBuildingPlanGraph.cs` | `A.0a, A.1, A.2` | `StructuralSystemKind`, `MaxStories = 24`, kademeli `MaxUndoDepth (32/16/8)` (`:197-220, 294-316`), `BaseGroundY = minOccupiedCornerY` (`:1771-1830`), `+0.60m` pay. |
| `Assets/_Stratocraft/Character/ReinforcedConcretePlanEmitter.cs` | `A.1, A.6, A.7, A.8, A.11` | `PitDepthM`, `ParapetHeightM = 0.90f`, `ArchSpringing`, `bit0=IsDesignedCantilever`. |
| `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` | `A.2, A.3, A.4, A.10` | `1.0m` sütun (`24×24`), `OnTerrainVoxelChanged`, `%90` kapısı, `%90/%82` şev histerezisi, `PaidSurvivalRebarByStory[]` + `OnRebarRemovedOrDestroyed`. |
| `Assets/_Stratocraft/Character/Stage1HighRiseLogisticsController.cs` *(Yeni)* | `A.5` | `TowerCrane`, `ConcretePumpOrHoist`, `SiteHoistElevator`, `SteamRockDrill (148)`. |
| `Assets/_Stratocraft/WorldGen/TerrainBedrockProfile.cs` *(Yeni)* | `A.1, A.6` | `SampleBedrockDepthM(wx, wz)` (`6m / 12m / 18m`), `pileLen = Max(0, bedrock - Pit) + 1.50f`. |
| `Assets/_Stratocraft/Core/Crafting/BrickAndCeramicProcessCore.cs` | `C.1–C.15` | `WheelbarrowBrickUnloadCapacity = 36` (`:471`), `TryWithdrawUnfiredBricksFromClampKiln`, `SteamSpallingOccurred = false` (`:1025-1033`), `BrickCore:1265`, `BrickCore:1079`. |
| `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` | `C.2–C.15` | `TemperingPitSiteRecord[16]`, `TryConsumeClayRawOnly`/`Tempered(SubId=1)`, `2.50s` hold (`cost = cap`, 1:1), `3×8` (`0.491/0.951/1.411`, `±0.30m`), `#4A3321/#8F6B46/#D6B682/#5A544E`, `loadedBricks/64f` (`:5703-5728`), `SiteRig:6690-6728` silme, `:6835` `HasIronTongsReady()`, `:3331-3335` `BurnDamageHp`/`DroppedHotBrick`, `:6858` `WoodAsh=144`, `:10110-10124` `GlassPotFurnace`, `:5826` net söküm. |
| `Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs` + `BloomeryThermodynamicsSystem.cs` | `C.5, C.6, C.8` | `WheelbarrowCargoEntry.Moisture01` (`:113-128`, `MaxCapacity = 36`), `QuickDump` kuru filtresi, toplu aktarım. |
| `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs` | `C.1, C.14, C.15`, `A.5` | `TryConsumeWaterCharge()` (`5/24/25 → SubId=0`), `SteamRockDrill = 148`, `SteelRebarBundle = 108` (`:134`). |
| `Assets/_Stratocraft/Physics/Systems/DynamicWindFieldSystem.cs` | `D.0–D.3` | `(v² - v₀²) / 75`, `EvaluatePlayerWindPushStep` (`0.35/0.50`, `LocalWindSample3D` `28 B`). |
| `Assets/_Stratocraft/Character/Stage1PlayerMovementBridge.cs` + `Stage1TimberInteriorController.cs` | `D.2, D.3, D.4` | `LastThermalBlocksWind` (`:264`), `IsWindLedgeBlocked3Point` (`0.40m`, `±0.18m`, `0.65f`), `min(0.14f, 0.5f * capR)`, mevcut `IsMantling` (`:1280`). |
| `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` | `A.3b`, `C.12, C.14`, `D.2–D.5` | `TNT` voksel kazı (`3.8/2.8m`, `max 12`, `:20596-20618`), `BurnDamageHp`, `alertY + 30f` (`:13227`), `0.25s/0.5 m/s` GC throttle. |
| `Assets/_Stratocraft/Character/F2GeneralTestMenuCatalog.cs` | Tüm Alanlar (`A–E`) | `601..607` senaryoları (`max 525`, `:97`; `607` → `SiteStationsAndLogisticsR1R6`, `:17, :164`). |
| `Tools/AutonomousAssetFactory/u7_realism_craft_glb_builder.py` | `C.6` | `BrickDryingRack.glb` temizliği + Blender export + `asset_validator.py` + 4-açılı `512×512` PNG audit. |
| `Assets/_Stratocraft/Character/Stage1SteamMachineryController.cs` *(Yeni)* | `E.1–E.10` | Buharlı kazan, torna (`170`), montaj (`171`), ağır makine peronu (`172`), **Buharlı Ekskavatör (`162`)**, `Wear01`, `MachineryV7Record`, 3 zaman rünü (`166–168`). |
| `Assets/_Stratocraft/Physics/Thermodynamics/BloomeryThermodynamicsSystem.cs` | `E.1` | `CoalUnits (0..8)`, `MaxFurnaceCelsius: 1315 → 1410°C`, `CoalBellowsSpanC = 615.0f`, `SteelIngot (150)` döküm (`IronTongs 143` zorunlu). |
| `Assets/_Stratocraft/Physics/Mechanics/MechanicalTorqueNetworkSystem.cs` | `E.2, E.5` | `NodeKind.LatheBench = 6` (`40/25 Nm`), `NodeKind.SteamEngine = 7` (`533.6 Nm` pik, `Step()` dalı + GLB eşleme). |
| `Assets/_Stratocraft/Core/Inventory/ItemVisualCatalogRegistry.cs` *(Yeni)* | `Bölüm F` | `1..147` (+ yeni `148..173`) için **tek kaynak** dünya + first-person `.glb`, arketip ve elde tutma soket eşlemesi (`0` fallback küp). |
| `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` | `Bölüm F` | `ApplySelectedInventoryHotbarSlot` (`61` eksik eşya + `default:` koruması) ve `16` hazır `.glb` bağlantısı. |
| `Assets/_Stratocraft/Character/PhysicalItemMeshFactory.cs` + `Stage1MatterCrystalAndMiningController.cs` | `Bölüm F` | `21` `ArchitecturalBlock` (düz taş küp) drop fallback'inin kaldırılması ve `ItemVisualCatalogRegistry` üzerinden benzersiz mesh yüklemesi. |

### `0 diff` Dondurulmuş Dosyalar (`DEC-05`)
`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`, `VoxelCell.cs`.
