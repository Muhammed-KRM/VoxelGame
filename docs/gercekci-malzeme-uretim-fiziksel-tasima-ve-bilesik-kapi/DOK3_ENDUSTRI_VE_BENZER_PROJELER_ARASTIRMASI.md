# DOK3 — Endüstri, Tarihsel Zanaat ve Benzer Projeler Araştırması

> **Doküman Seti Navigasyonu:**
> - [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **[DOK3 — Endüstri, Tarihsel Zanaat ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** *(Şu an okuduğunuz)*
> - [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Bilimsel Ağaç Türü Verileri (USDA Wood Handbook & Eurocode 5 / EN 338)

*Not:* USDA değerleri %12 nemde hatasız küçük numune (*clear wood*) ortalamalarını, EN 338 sınıfları ise budak/çatlak içeren gerçek yapısal kerestenin karakteristiğini (`5. yüzdelik`) temsil eder. Stratocraft oyun içi fizik sabitleri bu iki standardın **güvenli yapısal ortalamasıyla** (EN 338 ölçeğinde, dengeli oynanış için) normalize edilmiştir:

| Tür | EN 338 Sınıfı | Kuru Yoğunluk ($\rho_{12}$, kg/m³) | Yaş Yoğunluk (kg/m³) | EN Eğilme ($f_{m,k}$, MPa) | Elastisite ($E$, GPa) | Basınç ($f_{c,0}$, MPa) | Kesme ($f_v$, MPa) | EN 350 Çürüme Sınıfı | Stratocraft Çap (`cm`) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **Söğüt (*Willow*)** | C16–C24 | `420` | `680` | `18` | `7.5` | `17` | `3.2` | **5** (çok zayıf) | `14–32` |
| **Huş (*Birch*)** | D35–D40 | `660` | `940` | `36` | `12.0` | `30` | `4.5` | **5** (çok zayıf) | `12–28` |
| **Kavak (*Poplar*)** | C24 / D30 | `450` | `760` | `24` | `9.8` | `21` | `3.5` | **5** (çok zayıf) | `18–38` |
| **Ladin (*Spruce*)** | C16–C24 | `420` | `690` | `24` | `10.5` | `21` | `3.8` | **4** (zayıf) | `18–42` |
| **Sarıçam (*Pine*)** | C16–C30 | `510` | `800` | `28` | `11.0` | `24` | `4.0` | **3–4** (orta-zayıf) | `20–48` |
| **Sedir (*Cedar*)** | C14–C18 | `370` | `550` | `18` | `8.5` | `18` | `3.0` | **2** (dayanıklı!) | `24–62` |
| **Karaçam (*Larch*)** | C24–C35 | `590` | `860` | `34` | `13.0` | `29` | `4.5` | **3** (orta-iyi) | `22–54` |
| **Dişbudak (*Ash*)** | D40–D50 | `690` | `950` | `46` | `13.0` | `34` | `5.0` | **5** (zayıf) | `20–46` |
| **Kayın (*Beech*)** | D40–D60 | `730` | `1.020` | `48` | `14.5` | `36` | `5.2` | **5** (zayıf) | `24–58` |
| **Meşe (*Oak*)** | D30–D40 | `720` | `1.000` | `40` | `12.0` | `34` | `5.0` | **2** (dayanıklı!) | `22–76` |
| **Kestane (*Chestnut*)** | D30–D35 | `580` | `840` | `34` | `10.0` | `28` | `4.4` | **2** (dayanıklı!) | `24–64` |
| **Ceviz (*Walnut*)** | D30–D35 | `610` | `890` | `35` | `11.0` | `30` | `4.6` | **3** (orta) | `22–52` |
| **Demir Ağacı (*Ironwood*)** | *(Fantezi/D70)* | `950` | `1.200` | `65` | `16.0` | `52` | `7.5` | **1** (çok dayanıklı) | `34–85` |
| **Palmiye (*Palm*)** | *(Lifli)* | `480` | `780` | `16` | `6.5` | `15` | `2.8` | **4** (zayıf) | `16–30` |

> **Nem Etkisi (USDA Wood Handbook):** Lif doyma noktasının (`~%30` nem) altında ahşap kurudukça ağırlık düşer, eğilme ve elastisite dayanımı **`%15–20`** artar. Oyun içinde `EffectiveStrength = DryStrength * lerp(0.82, 1.0, 1 - Moisture01)`.

---

## 2. Kesit Mekaniği, Kerf Paketleme ve Menteşe Fiziği Matematiği

### 2.1 Dikdörtgen Kesit Atalet Momenti ve Yön Duyarlılığı
- Eğilme atalet momenti: $I = \frac{b \cdot h^3}{12}$, kesit modülü: $W = \frac{b \cdot h^2}{6}$.
- **`5×20 cm` kalasın iki yönü:**
  - Yatık (`b=20 cm, h=5 cm`): $W = 83.3\text{ cm}^3$
  - **Dik kiriş (`b=5 cm, h=20 cm`):** $W = 333.3\text{ cm}^3$ (**4×** daha yüksek kırılma direnci, **16×** daha düşük sarkma!)
- Silindirik kütük (`çap d`): $I = \frac{\pi d^4}{64}$, $W = \frac{\pi d^3}{32}$. Bu yüzden `18 cm` kütük ile `36 cm` kütük arasında eğilme dayanımı farkı **8 kat**, sarkma direnci farkı **16 kattır!**
- **Sütun Burkulması (Euler–Tetmajer basitleştirmesi):** $\lambda = \frac{L_{\text{eff}}}{r_{\min}}$, $r_{\min} = \sqrt{I_{\min} / A}$. İnce `3×10 cm` ve `4 m` uzun bir çıta dikme yapıldığında yüksek $\lambda$ nedeniyle kritik yük $P_{cr} = \frac{\pi^2 E I_{\min}}{L_{\text{eff}}^2}$ hızla çöker.

### 2.2 2B Daire-İçine-Dikdörtgen Paketleme (Kerf'li Kereste Hesabı)
- **Çap küçültme (kabuk payı):** $D_{\text{iç}} = 0.90 \cdot D_{\min}$ (konik/eğri kütükte en dar uç çapı!).
- **Tek kare/kiriş uygunluğu:** $\sqrt{w^2 + t^2} \le D_{\text{iç}}$.
- **Satır bazlı paketleme (0-GC döngü, `O(D_iç / t)`):**
  - En fazla `maxRows = floor((D_iç + kerf) / (t + kerf))` satır taranır; merkez simetrisi ve yarım satır kaydırmalı iki aday dizilim denenir, **daha çok tahta veren** seçilir.
  - Her satırda $y_{\text{outer}} = |y_c| + t/2$. $y_{\text{outer}} < R$ ise kullanılabilir kiriş genişliği $W = 2\sqrt{R^2 - y_{\text{outer}}^2}$ ve adet $n_r = \lfloor (W + \text{kerf}) / (w + \text{kerf}) \rfloor$.
  - `kerf`: İlkel Yarma **`12 mm`**, Çerçeve Testere **`5 mm`**, Mekanik Hızar **`3 mm`**.
- **Yan Kapak (`Flitch`) Kurtarma:** Üst/alt boş kalan segmanın derinliği `>= 10 cm` ve eni `>= 10 cm` ise yakacak odun yerine tekrar biçilebilir kapak parçası olarak çıkar.

### 2.3 Bileşik Kapı Kütle, Atalet ve Menteşe Tork Modeli
- Bileşik gövdedeki her $i$ parçası için (parça kütlesi $m_i$, yerel ağırlık merkezi $\vec{p}_i$):
  $$M = \sum m_i, \quad \vec{r}_{\text{cm}} = \frac{\sum m_i \vec{p}_i}{M}, \quad I_y = \sum \left( I_{y,i} + m_i \cdot (r_{x,i}^2 + r_{z,i}^2) \right)$$
  *(Burada $r_x, r_z$ menteşe eksenine dik uzaklıklardır.)*
- Taşıyıcı menteşe momenti: $\tau_{\text{kapı}} = M \cdot g \cdot L_{\text{cm}} \cdot k_{\text{dinamik}}$ (statik `1.0`, çarpma/rüzgâr `1.35..2.20`).
- **Açısal Salınım İntegratörü (sürtünmeli yarı-örtük Euler, 0-GC):**
  $$\alpha = \frac{\tau_{\text{itme}} - c_d \dot{\theta} - \tau_{\text{statik}}\operatorname{sgn}(\dot{\theta}) + \tau_{\text{rüzgâr}}}{I_y}$$
  Her alt adımda (`dt <= 0.02 s`) **OBB süpürme testi** çalışır; kapının değeceği bir nesne/oyuncu varsa açı o sınırda durur ve çarpma itkisi uygulanır.

---

## 3. Tarihsel Zanaat Bulguları

1. **Tuğla / Kiremit (*Clamp Kiln* & Kurutma):**
   - Geleneksel ahşap kalıplar altı/üstü açık çerçevelerdir; kilin yapışmaması için **kumla tozlanır veya ıslatılır**, kil bastırılır, düz telle/çıtayla sıyrılır ve kalıp hemen kaldırılarak ıslak **yeşil tuğla** (*green brick*) yerde bırakılır (kalıp fırına girmez!).
   - Yeşil tuğlalar aralıklı **hack** sıralarında rüzgâr/güneşte kurutulur. Yetersiz kurutma yüksek ısıda içerideki suyun buharlaşıp tuğlayı çatlatmasına (*steam spalling*) yol açar.
   - Kalıcı fırın dışında tarihte *clamp kiln* kullanılmıştır: kuru yeşil tuğlalar ateş kanallı kafes şeklinde dizilip içlerine yakıt serilir ve dışları ıslak çamurla sıvanıp `900–1000°C`'de yakılır.
2. **Kereste Biçme (*Riving / Hewing / Pit Sawing / Sawmill*):**
   - *Riving* + *Froe*: Lif boyunca yarılır → lif kesilmediği için su/çürümeye karşı çok dayanıklı pedavra (*shingle*).
   - *Hewing* + *Broadaxe* (tek yüzü düz geniş balta): Tebeşir ipi boyunca yuvarlak kütükten kare kiriş/sütun yontma.
   - *Pit Sawing*: Kütük yüksek sehpa/çukur üzerine konup üst/alt testereyle boyuna dilimlenir.
   - *Sash / Gang Sawmill*: Su çarkı veya yel değirmeni krank-biyel hareketiyle çoklu dikey testere bıçağı.
3. **Taş Ocağı (*Feathers & Wedges*) ve Orta Çağ Orman Camı (*Waldglas*):**
   - Demir **feather and wedges** sıralı deliklere çakılıp yanal basınçla temiz taş bloğu koparır.
   - Orta Çağ Avrupa camı (`Waldglas`), saf kumun aşırı yüksek erime noktasını (`~1700°C`) düşürmek için **odun külü (özellikle Kayın/Meşe külü) özütlenmiş Potas** (potasyum karbonat) gerektirir (`1350–1400°C` ergitme + kil pota + yavaş soğutma *annealing*!).

---

## 4. Benzer Oyunlar & Açık Kaynak Karşılaştırması

| Oyun / Açık Kaynak | İyi Çözdükleri (Stratocraft'a Alınan) | Neyi Almıyoruz / Neden Farklıyız? |
| :--- | :--- | :--- |
| **Vintage Story** | Kil şekillendirme, *pit/beehive kiln* pişirme, ağaç türlerine göre odun rengi, fiziksel el işçiliği döngüsü | Tüm kerestelerin envantere stack olarak girmesi yerine bizde **envantersiz fiziksel taşıma** |
| **TerraFirmaCraft** *(Açık Kaynak)* | Tür bazlı ahşap/yakıt/kül/kireç/tuğla çok adımlı zincirleri ve ağırlık/kütle ekonomisi | Voxel grid içine kilitli blok kapılar yerine bizde **serbest `CompositeDoorLeaf` + menteşe torku** |
| **Sons of the Forest** | Kütük/taş omuzda taşıma, ellerin kilitlenmesi, 1:1 fiziksel yerleştirme geri bildirimi | Sınırlı tek ağaç türü/çapı yerine bizde **13+1 tür, yaş sınıfı ve 1:1 çap sürekliliği** |
| **Green Hell** | Çamur/tuğla kurutma, yağmur/güneş etkisi ve ilkel *0-metal* barınak döngüsü | Aşırı yavaş tekil tıklama yerine bizde **Site-Link sürükleme + 4'lü/6'lı kalıp + `Quick-Dump`** |
| **Medieval Dynasty** | El arabası/depo lojistiği ve üretim tezgâhlarının görsel istasyon bütünlüğü | Menüden tek tıkla "Üret" çarkı yerine bizde **fiziksel tezgâhta diz-çak-menteşe tak** |
| **Valheim** | Yapısal yük rengi (`yeşil → sarı → kırmızı`) ile oyuncuya sezgisel mühendislik öğretisi | Gizli `snap-only` duvar sınırı yerine bizde **izin veren sarı uyarı + kırılma fiziği** |
| **Space Engineers / Besiege** | Bileşik parça grubunun (`Composite`) toplam kütle, `CoM` ve dönme ataletinin gerçek hesabı | Endüstriyel uzay bloku yerine ilkel/Orta Çağ **çivi/kavela/kaynak** bağlantıları |

---

## 5. Unity 6 & Stratocraft Uyarlama Stratejisi

1. **`+0.0 MB` Doku VRAM (14 Ağaç Türü):** `T_Stratocraft_MaterialLUT_256x16.png` (`MaterialIdCatalog.cs`'de **`145` boş ID** doğrulandı!) üzerinde her ağaç türüne 1 sütun atanır: kabuk + iç öz odunu + `ProcMode=2` 3B ahşap damarı. Yeni sprite veya albedo PNG **gerekmez**.
2. **`0 B/kare` Kararlı-Durum GC:**
   - Kurutma rafları ve fırınlar sabit boyutlu `struct` dizilerinde (`BrickDryingSlot[]`, `KilnBatchState`) saniyede 1–2 Hz taramayla işlenir (uzak/uyuyan raflar `0 ms`).
   - Bileşik kapılar yalnızca `|ω| > 0.001 rad/s` veya rüzgâr/çarpışma varken entegre edilir (`Sleeping` kapılar `0 ms`).
3. **`4+2` Dondurulmuş Akışkan Dosyasına `0 diff`:** Yağmur ve ıslaklık verisi mevcut `WeatherSystem` / `SiteTarpaulinShed` / `EvaluatePieceRainShelterPure` arayüzlerinden salt-okunur alınır.
4. **Sıfır Elle Modelleme (`Tools/AutonomousAssetFactory/`):** Tüm yeni araç, kalıp ve tezgâh modelleri Headless Blender 4.2 + `asset_validator.py` + 4 açılı `512×512` PNG ile otomatik üretilir (tam manifest `DOK4` Bölüm 7'de).
