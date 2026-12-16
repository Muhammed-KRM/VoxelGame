# 🌍 DOK 3 — Endüstri, Benzer Projeler ve Mühendislik Literatürü Araştırması (`Başkaları Nasıl Yapmış?`)

> **Doküman Navigasyonu:**
> [DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **[DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** | [DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Oyun Endüstrisi ve Açık Kaynak Sistemlerle Karşılaştırmalı Analiz

Çok ekollü inşaat, harç/beton kürlenmesi, yapısal bütünlük ve hava tahmin oyun mekanikleri alanında öne çıkan 5 referans yapım (*Vintage Story*, *Eco*, *Green Hell*, *7 Days to Die*, *V Rising / Riftbreaker*) ile Stratocraft mimarisi karşılaştırılmıştır:

| Özellik Ekseni | *Vintage Story* | *Eco* | *Green Hell* | *7 Days to Die* | *Stratocraft* Hedefi |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Kireç, Harç & Çimento Zinciri** | Kireçtaşı -> Öğütme -> Sönmemiş Kireç -> Su ile Söndürme -> Harç. | Kademeli teknolojik taş/çimento/betonarme kilitleri + oda puanı. | Doğrudan çamur + kül/lif karma teknesi -> kerpiç duvar. | Taş -> Harç -> Islak Beton -> Kürlenmiş Beton/Çelik yükseltmesi. | **Kireç/Tuğla/Çimento Fırını + Değirmen + Harç Teknesi** fiziksel zinciri (gerçek hayatta nasıl yapılıyorsa). |
| **Beton Kürlenme & Kalıp/Dikme** | Yok (blok bazlı). | Anında blok yerleştirme. | Kuruyan çamur duvar (zamanla sertleşir). | Islak beton blok zamanlayıcıyla sertleşir; kalıp/dikme yoktur. | **Zorunlu kalıp + teleskopik dikme + vibratör + Nurse-Saul `M(t)` priz**; erken dikme sökümünde XPBD çökmesi! |
| **Yapısal Bütünlük (`SI`) & Çökme** | Toprak kayması & mağara göçmesi; kolon/kiriş desteği teşviki. | Endüstriyel bina/oda hacim kuralı. | Kırmızı hayalet uyarısı; temelsiz üst kata izin vermeme. | Her blokta `Mass` ve `Max Load`; yatay konsol sınırı aşınca düşer (küp bazlı). | **Tek-parça rijit XPBD + Mohr-Coulomb Reduced-AEM + Euler burkulma + Heyman kemer itkisi**. |
| **Yığma Kütük & Çok Katlı Merdiven** | Yontma kütük & blok merdiven. | Hazır blok merdiven. | Sabit şablon merdiven modülü. | Küp merdiven blokları. | **`1×2` 13-basamaklı ahşap merdiven + sığmayan dar oda/kuleler için `1×1` dik merdiven kapağı** (asla merdivensiz kat yok). |
| **Basınç & Cephe Odaklı Hava** | Bölgesel iklim/mevsim haritası. | Kirlilik/iklim simülasyonu. | Yağmur sezonu & kurak sezon çevrimi. | Biyom bazlı sabit hava durumu. | **Gezici sinoptik siklon/antisiklon cepheleri + 6 ölçüm aletiyle 6–12 oyun saati öncesi öngörü**. |

---

## 2. Gerçek Dünya Mühendislik ve Fizik Modelleri (`Stratocraft` Mekanik Karşılıkları)

### 2.1 Sütunsuz Yığma Kütük / Çantı Ev (`LogCabinNotched` — Wood Science & Civil Engineering)
- **Anizotropik Radyal Büzülme & Oturma (`Settlement`):** Ahşap lif boyunca (`%0.1`) neredeyse hiç kısalmazken çap doğrultusunda (`%4–8`) çekme ve yerçekimi altında oturma yapar. Bu yüzden duvar yüksekliği boyunca tüm yatay kütükler zamanla aşağı doğru çöker.
- **Kurtboğazı (`SaddleNotch`) ve Kırlangıç (`DovetailNotch`) Kilit Geometri:**
  - Yuvarlak kütükte alt yüzeye oyulan içbükey **`SaddleNotch`** eyeri, üstteki yük ve büzülme arttıkça alttaki kütüğü daha sıkı kavrar ve yana dönmeyi/yuvarlanmayı (`LocksLateralRoll`) imkânsız kılar; köşe başlarında **`30 cm` (`crown overhang`)** çıkıntı makaslama kopmasını önler.
  - Boğaz kertiksiz düz yuvarlak kütükler yalnızca sürtünmeye (`FrictionOnly`, `μ ≈ 0.40`) dayandığı için 2. sıradan itibaren yan yükte yuvarlanıp düşer (`DOK 1` & `DOK 4`).
- **Kayar Pencere/Kapı Doğrama Kasası (`Floating Buck Frame`):**
  - Yatay yığma duvar otururken sabit dikey kapı/pencere çerçevesi doğrudan yan kütüklere çivilenirse üst sıralar çerçeveye asılı kalıp aralık açar veya kasayı ezer.
  - Çözüm: Yan dikmelerde kütük uçlarının düşeyde kayabilmesini sağlayan **`T-Buck` / zıvana yarıklı söve (`BuckFrame`)** ve üst lento üzerinde ezilebilir oturma/kalafat payı (`Chinking`) kullanılır.

### 2.2 Taş & Tuğla Yığma Kemer Fiziği (`StoneMasonry` & `BrickMasonry` — Jacques Heyman 1966)
- **Heyman Limit Analizi & Üç İlke:**
  1. Kârgir taş/tuğlanın **çekme dayanımı ihmal edilecek kadar küçüktür** (`1.2–1.85 MPa` vs basınç `38–74 MPa` -> düz kesme taş lento **`2.2–2.5m`** ötesinde eğilme-çekmeden kırılır).
  2. Basınç dayanımı son derece yüksektir.
  3. Birbirine geçen taş/tuğlalar şaşırtmalı örgü (`RunningBond` / `EnglishBond`) ve harç sürtünmesiyle kaymaz.
- **İtki Çizgisi (`Thrust Line`), Kalıp (`Centering`) & Kilit Taşı (`ArchKeystone`):**
  - Kemer kendi yayını tamamlamadan taşlar ağırlık altında merkeze düşer; bu yüzden önce ahşap **`WoodenArchCentering`** kalıbı kurulur, iki üzengi (`springing`) tarafından yukarıya doğru **`ArchVoussoir`** taşları dizilir ve en üstte **`ArchKeystone`** kama taşı oturtulur.
  - Kilit taşı yerleşip kemer yükü kalıptan taşa geçmeden kalıp sökülürse kemer çöker.
  - Kemer açıklığı boyunca yatay itki doğar:
    $$H_{\text{thrust}} = \gamma_{\text{form}} \frac{W_{\text{tot}} L}{8 f}$$
    (burada $L$ açıklık, $f$ kemer yüksekliği, $\gamma_{\text{form}}$ kemer form katsayısı: Sivri kemer `0.82`, Yuvarlak Roma kemeri `1.00`, Basık kemer `1.15`). Bu yatay kuvvet duvar kalınlığı, dış payanda (`ExteriorButtressPier`) veya demir gergi (`IronTieRod`) ile karşılanmazsa kemer ayakları dışa açılır ve duvar yıkılır.
- **Kireç Harcı Karbonatlaşması vs Horasan Hidrolik Prizi:**
  - Geleneksel `LimeMortar` havadaki $\text{CO}_2$ ile yavaş karbonatlaşarak ($\text{Ca(OH)}_2 + \text{CO}_2 \to \text{CaCO}_3 + \text{H}_2\text{O}$) sertleşir; `CureRatio01 < 0.45` iken yağmura maruz kalırsa eriyip akar ve `-3°C` donda çatlar. Kırık tuğla/puzolan katkılı **`HorasanMortar`** ise su altında ve yağmurda yıkanmadan hidrolik priz yapar.

### 2.3 Betonarme Kürlenmesi & Çelik İskelet (`ReinforcedConcrete` — ASTM C1074 Nurse-Saul)
- **Nurse-Saul Olgunluk Fonksiyonu (`Temperature-Time Factor`):**
  - Çimento hidratasyonu kimyasal olarak sıcaklığa bağlıdır:
    $$M(t) = \sum \max\bigl(0,\, T_a - T_0\bigr)\,\Delta t$$
  - Burada $T_a$ anlık beton/ortam sıcaklığı (`°C`), $T_0 = 0^\circ\text{C}$ hidratasyonun durduğu datum (eşik) sıcaklıktır. Ortam $0^\circ\text{C}$ veya altına düştüğünde $\Delta M = 0$ olur ve taze beton don hasarı görür.
  - Hiperbolik dayanım gelişim eğrisi ($S(M) = S_{\max} \frac{M}{A + B \cdot M}$), Stratocraft'taki mevcut [`MortarConstants.StepCureRatio`](file:///d:/oyun/Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs#L436-L445) formülüne sıcaklık faktörü + vibrasyon kalite katsayısı (`VibrationQuality01`, vibratörsüz `0.55x`, vibratörlü `1.00x`) eklenerek birebir uygulanır:
    - **Yan kalıp sökümü:** `M(t) >= 0.225` (~`20°C` ortamda `90 sn`)
    - **Döşeme altı `TelescopicShoringProp` dikme sökümü:** `M(t) >= 0.75` (~`20°C` ortamda `300 sn`)
    - **Tam tasarım dayanımı (`48 MPa`):** `M(t) = 1.00` (~`20°C` ortamda `600 sn`; `[F4]` Yaratıcı Modda `0 sn`).

### 2.4 Sinoptik Meteoroloji (`Bjerknes Norveç Siklon Modeli & Rossby Dalgaları`)
- **Düz Ovada Hava Olaylarının Kaynağı:** Yerel yüzey ısınması tek başına düz bir adada fırtına üretmeye yetmez; gerçek dünyada fırtınalar 500–5.000 km ölçeğinde batıdan doğuya ilerleyen **Rossby üst seviye dalgalarının** yönlendirdiği **Bjerknes alçak basınç merkezleri (`L`) ve sıcak/soğuk cepheler** tarafından getirilir.
- **Basınç Merkezi Yaklaşırken Yaşanan Fiziksel Dizilim:**
  1. **Cephe Öncesi (`-12..-3 oyun saati`):** Barometre düzenli düşmeye başlar (`dP/3sa <= -1.6 hPa` -> Zambretti `R..Z`), Coriolis+Ekman sürtünmesi nedeniyle rüzgâr Güney/Güneydoğu (Lodos) yönüne dönüp hızlanır, uzak nem adveksiyonu başlar (`LCL` alçalır, yüksek bulut artar).
  2. **Soğuk/Sıcak Cephe Geçişi:** Alçak basınç merkezindeki yatay rüzgâr yakınsaması (`-∇·v > 0 -> wConvergence`) güçlü dikey hava yükselmesi ve Kessler yağışı tetikler; CAPE `> 1000 J/kg` aşıldığında gök gürültülü sağanak ve şimşek doğar; kış/yüksek rakım soğuk cephesinde hız `>= 14 m/s` olursa Stull `Tw` ile gerçek tipi (`Blizzard`) oluşur.
  3. **Cephe Arkası (`+3..+12 oyun saati`):** Alçak merkez doğuya geçerken basınç yükselir (`dP/3sa >= +1.6 hPa`), rüzgâr Kuzeybatı/Kuzeye (Karayel/Poyraz) kıvrılır, arkadan gelen yüksek basınç sırtı (`H`) gökyüzünü temizler.

---

## 3. Stratocraft Mimari Tasarım Kararları & Ödünleşim (`Trade-Off`) Matrisi

| Tasarım Kararı | Alternatif | Stratocraft Seçimi ve Mühendislik Nedeni |
| :--- | :--- | :--- |
| **Çoklu Merdiven Yedekleme** | Yalnızca `1×2` merdiven denemek (sığmazsa boş geçmek) | Bağlantılı bileşen BFS'si + 1. tercih `1×2` dönüşlü merdiven, sığmazsa **zorunlu `1×1` `VerticalLadderHatch` dik merdiven** (`Stage1TimberSiteRigController` `IsHoldingOnLadder` fiziğini yeniden kullanarak `0` ek kod karmaşası). |
| **Sinoptik Cephe Entegrasyonu** | `[Shift+F11]` benzeri RNG zamanlayıcı koymak | Mevcut `RegionalAtmosphereSimulationSystem`'in 2B fiziksel gridi korunur; üzerine **deterministik `SynopticPressureWaveField`** (Rossby + gezici `L/H` merkezleri + Coriolis + batı sınırı nem akısı) eklenir. Böylece her yağış, rüzgâr ve fırtına hâlâ fiziksel ADVEKSİYON ve KESSLER denklemlerinden doğar (`0` RNG). |
| **Yeni Ekollerin Fizik Temsili** | Her ekole ayrı fizik motoru yazmak | **Tek Fiziksel Hakem (`Stage1RigidTimberBridge` + `XpbdRigidTimberSolver` + `TimberStaticEquilibriumSolver`)** içine 0-GC SoA malzeme/rol/harç/kürlenme/geçici destek katmanları eklenir ve `ShapeKind == 2` (`_pieceCustomLocalTris`) ile özel kemer/kalıp/H-profil geometrileri mevcut `16×16m` statik chunk fırınına bağlanır. |
| **Oyun İçi Kürlenme Süreleri** | Gerçek zamanlı 7–28 gün bekletmek | Oynanış ölçekli Nurse-Saul / karbonatlaşma (`90s / 180s / 300s / 600s` — Creative `[F4]`'te `0s`). Hem sinoptik fırtına gelmeden iş yetiştirme gerilimi verir hem de oyuncuyu saatlerce bekletmez. |
| **Kaplama VRAM Stratejisi** | Taş/tuğla/beton/demir için yeni `.png` doku atlasa eklemek | **`+0.0 MB` VRAM:** Tüm yeni bloklar `MaterialIdCatalog 126..152` ve prosedürel `Color32` `PhysicalItemMeshFactory` / `SharedVoxelMaterial` LUT üzerinden çizilir (`3.133 MB / 16.0 MB` sınırı değişmez). |
