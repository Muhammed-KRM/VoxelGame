# 📚 DOK3 — Endüstri, Benzer Oyunlar ve Algoritmik Mimari Araştırması

> **Üst Navigasyon (4'lü Doküman Seti):**
> [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **[DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Benzer Oyunlar Parametrik Planlama ve İnşayı Nasıl Çözdü?

| Oyun / Sistem | Güçlü Olduğu Alan | Nasıl Çalışıyor? | Stratocraft İçin Çıkarım |
| :--- | :--- | :--- | :--- |
| ***Tiny Glade*** | Köşe/Duvar çekip uzatma & anlık çatı uyumu | Oyuncu duvarı veya köşeyi doğrudan tutup çeker (*Direct Push/Pull Manipulation*). Altındaki geometri ve üstündeki kırma/beşik çatı aynı karede yeniden örülür. | Plan yere konduktan sonra bile köşe (`Vertex`) veya duvar kenarı (`Edge`) seçip sürükleyerek uzatma/daraltma + çatıyı anlık güncelleme (`Faz P2`). |
| ***Manor Lords*** | Çokgen arsa/bina çizimi & iç bölme | Oyuncu dikdörtgene mecbur kalmaz; çokgen sınır çizer, sistem iç yapıyı ve ekleri ön cephe ve alan kuralına göre otomatik böler. | `4/6/8`-gen ve **uzatılmış altıgen** ayak izlerinin tek bir çokgen grafı olarak modellenmesi ve iç odaların cepheye göre bölünmesi. |
| ***The Sims 4*** | Oda çizimi, duvar çekme & kat artırma | Oda yerleştirilir, kenar oklarından tutulup çekilir; iç oda bölmeleri, merdiven ve otomatik çatı yeni sınırlara akıllı uyum sağlar. | Çizim sonrası duvar kenarlarından tutup uzatma + `1–4` kat artırma/azaltma düğmeleri + hazır iç oda şablonları. |
| ***Sons of the Forest*** | Fiziksel hayalet plan üstüne kütük/kalas koyma | Sahnede yüzlerce çizgi yerine **katmanlı inşaat hayaleti** çıkar; oyuncu kütüğü getirip parlayan noktaya baktığında akıllı yapışır, bölüm bitince hayalet silinir. | Aynı anda `225` yeşil çizgi basmak yerine **4 Aşamalı Katman Görünümü** + aktif aşama yuvasına kilitlenme + biten bölüm hayaletinin anında kaybolması. |
| ***Valheim / Enshrouded*** | Yapısal destek & mertek/kalas açıklığı | Büyük açıklıklarda yük taşıyıcı ek sütun veya gergi gerekir; yoksa parça sarı/kırmızı stres uyarısı verir. | Küçük evde sütunsuz temiz hacim, büyük/geniş planda (`span > 3.6–4.0 m`) otomatik taşıyıcı iç dikme ve ek kiriş ağı üretimi. |

---

## 2. Çokgen Çatı Üretimi: 2D *Straight Skeleton* (Düz İskelet) + Hibrit Beşik/Kırma Çözümü

4-gen, uzatılmış 6-gen, 8-gen veya L-tipi herhangi bir dışbükey/içbükey çokgenin üzerine **sıfır boşluklu, su sızdırmaz** mertek + mahya + çatı yüzeyi çıkarmanın endüstri standardı yöntemi **2D Straight Skeleton (Düz İskelet)** algoritmasıdır (CGAL, Unity `Straight-Skeleton-Generator`, Tiny Glade & şehir motorları):

1. **İçe Öteleme (*Inward Offset*):** Çokgenin her dış duvar kenarı sabit hızda içeri doğru paralel olarak ötelenir.
2. **Olaylar (*Edge & Split Events*):**
   - İki komşu açıortayın kesiştiği noktada **mertek/mahya sırtı (*ridge/hip edge*)** oluşur.
   - Bir kenar sıfıra indiği anda (*Edge Event*) ya da içbükey köşe karşı kenarı böldüğünde (*Split Event*) iç L/T kesişim dereleri (*valley*) ortaya çıkar.
3. **3B Çatı Yüzeyine Çıkarma:** Skeleton düğümünün yükseklik değeri $h = d_{\text{offset}} \cdot \tan(\theta_{\text{eğim}})$ formülüyle yükselir.
4. **Çatı Tipi Varyantları:**
   - **Kırma Çatı (`Hip`):** Tüm çokgen kenarları eğimli yüzey üretir (`Straight Skeleton` doğrudan kırma çatı verir — 6-gen ve 8-gen evlerde doğal kubbeli/çadır çatı gibi kusursuz kapanır!).
   - **Beşik Çatı (`Gable`):** En uzun iki paralel kenar eğimli yüzey üretirken iki kısa uç duvar **Kalkan Duvarı (`Gable Wall`)** olarak üçgen kütükle/dikmeyle yukarı yükselir. (**Uzatılmış Altıgen** evde ön ve arka çokgen burunlar kırma veya kısmi kalkan, orta paralel duvarlar ise temiz beşik çatı oluşturur!)
   - **Tek Eğim (`Shed`) / Düz Teras:** Tek yönlü eğimli kiriş düzlemi veya yatay parapetli çatı döşemesi.

---

## 3. Çokgen İç Oda Bölme: BSP vs. *Squarified Treemap* + Poligon Kırpma

Çokgen ev planı içine isteğe bağlı otomatik oda (`Salon`, `Yatak Odası`, `Atölye`, `Depo/Kiler`, `Koridor + Merdiven`) üretmek için literatürdeki iki yöntemin hibriti kullanılır:

1. **Adım 1 — Koridor & Merdiven Şeridi Ayırma (Eğer `Merkez Koridor` seçiliyse):** Çokgenin ana giriş kapısı ekseni boyunca `1.6 m – 2.0 m` genişliğinde ana aks açılır; çokgen bu aksın sol ve sağ yarısı olarak iki alt çokgene bölünür.
2. **Adım 2 — Alt Bölgeleri *Squarified / Bounded BSP* ile Bölme:** Her alt bölge hedef oda alanlarına ve en/boy oranına (`minW >= 2.8m`, `en/boy <= 2.2`, ince kullanışsız koridor oda yok!) göre bölünür ve dış çokgen kenarına **Sutherland–Hodgman poligon kırpması** uygulanır.
3. **Adım 3 — Bitişik Duvarlara Otomatik Kapı & Pencere Yerleştirme:** Komşu iki oda arasındaki ortak iç duvara `DoorOpening`, dış cepheye bakan her odaya en az 1 `WindowOpening` atanır; çok katlı ise her katta güvenli `StairwellOpening` eşleştirilir.

---

## 4. Stratocraft İçin Seçilen Tekil Mimari: Veri-Odaklı Graf + *Ekol Adaptörü*

Mevcut kodda planlayıcı doğrudan dikdörtgen koordinatlarıyla `BlueprintNodeSpec` bastığı için her şey birbirine yapışıktı. Yeni mimari bunu **3 temiz katmana** ayırır:

```mermaid
flowchart LR
    G["1. HousePlanGraph (Saf C# .NET 10)\n- Cokgen Kose & Kenarlar\n- Kose/Kenar Surukleme\n- Kat Sayisi (1-4) & Oda Duzeni\n- StraightSkeleton Cati Cozucu"] --> E["2. IBuildingSchoolPlanEmitter\n- 1. PostAndFillLogCabinEmitter\n- (Sonra: LogCabinNotched, Stone, Concrete)"]
    E --> P["3. LayeredPlanOverlay + Bridge\n- Asama 1..4 Aktif Katman Gorunumu\n- Akilli Yuva Yapisma (Snap)\n- Alan Kapsama (>=85%) & Otomatik Silme"]
```

**Bu mimarinin kazancı:**
- `HousePlanGraph` + `StraightSkeletonRoofSolver` + `InteriorRoomPartitioner` + `LayeredPlanOverlay` **tek bir ortak motor** olarak bir kez yazılır (saf C#, `0 B` GC, `.NET 10` test edilebilir).
- Önce **`PostAndFillLogCabinEmitter` (Sütunlu Kütük Ev)** ile baştan sona mükemmelleştirilir.
- Ardından Yığma Kütük (`LogCabinNotched`), Taş (`StoneMasonry`) ve Betonarme (`ReinforcedConcrete`) için tüm planlayıcıyı/UX'i/çatıyı/oda bölmeyi sıfırdan yazmak yerine **yalnızca ilgili ekolün parça üreticisi (`IBuildingSchoolPlanEmitter`)** yazılır!
