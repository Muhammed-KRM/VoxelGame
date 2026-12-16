# 📌 DOK 1 — Hedef ve Gereksinim Dokümanı (`Paket 3: Çok Katlı Merdiven Garantisi, Gezici Sinoptik Atmosfer & Çok Ekollü Fiziksel İnşaat`)

> **Doküman Navigasyonu:**
> **[DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** | [DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Büyük Resim, Vizyon ve Temel Tasarım İlkesi

Bu doküman kümesi; önceki oturumda tespit edilen **3 kritik oynanış ve mimari boşluğu** tek bir birleşik mühendislik planında çözer:

1. **Çok Katlı Planlayıcıda Eksiksiz Merdiven Garantisi + `1×1` Dik Tırmanma Merdiveni + Katalog HUD Katmanı:** Hiçbir çok katlı bina, kanat veya dar kule merdivensiz kalmayacak; standart `1×2` 13-basamaklı ahşap merdivenin sığmadığı dar (`1×1`, `2×1`, bölünmüş/pahlı) odalara otomatik olarak **`1×1` dik tırmanma merdiveni + tavan kapağı boşluğu (`VerticalLadderHatch`)** yerleştirilecek.
2. **Dünya Çapında Gezici Sinoptik Basınç Cepheleri & 6 Hava Aletinin Gerçek Hayatta Kalma İşlevi:** `RegionalAtmosphereSimulationSystem` içindeki yerel fiziğin düz ovada donuk kalmasına yol açan eksik sinoptik basınç dalgası ve 8 gerçek kod hatası düzeltilerek Barometre, Termometre, Higrometre, Anemometre, Yağmur Ölçer ve Paratoner; **yaklaşan fırtınayı, yelken yırtılmasını, donma saatini ve ıslak harç/beton yıkamasını önceden haber veren gerçek hayatta kalma araçlarına** dönüştürülecek.
3. **Kütük Evdeki Tek-Parça Fizik & DAG Disiplininin Tüm Yeni Yapı Ekollerine Yayılması (`Paket 3A / 3B / 3C`):**
   - `LogPostAndFill` (Sütunlu Kütük Ev) ekolünde kanıtlanan **tek fiziksel hakem (`Stage1RigidTimberBridge` + `XpbdRigidTimberSolver` + `TimberStaticEquilibriumSolver`) + `ModularBuildingPlanGraph` + `Build Dependency DAG` + `%100` el emeğiyle de sıfırdan yapılabilirlik** disiplini, şimdi sırasıyla:
     - **Paket 3A (`LogCabinNotched`):** Sütunsuz Yığma Kütük / Çantı Ev
     - **Paket 3B (`StoneMasonry` & `BrickMasonry`):** Taş & Tuğla Yığma Ev + Harç Kürlenme + Kemer Kalıbı
     - **Paket 3C (`ReinforcedConcrete` & `SteelFrame`):** Betonarme (Kalıp + Dikme + Demir + Vibratör + Nurse-Saul Kürlenme) & Çelik İskelet Ev
   ekollerine birebir aynı gerçekçilikle uygulanacaktır.

> [!IMPORTANT]
> **Tek Sistem ve El İle Yapılabilirlik Yasası (`TSA-01..05`):** Oyundaki her bina (`[N]` Planlayıcı, FPS Elle İnşa, `[F2]` Şablon Ev ve Dünya Köyleri) **birebir aynı fiziksel parçaları, aynı bağlantı/harç/kürlenme kurallarını ve aynı XPBD çökme mekaniğini** kullanır. Otomatik "kutudan bina çıkan" sahte blok veya tek-küplü voxel taklidi kesinlikle yasaktır.

---

## 2. İş Paketleri ve Detaylı Davranış Kuralları (`İP-1 .. İP-5`)

### `İP-1` — Çok Katlı Merdiven Garantisi, `1×1` Dik Tırmanma Merdiveni & Modal HUD Düzeni

1. **Bağımsız Oda Grubu / Kanat Bazlı Merdiven Garantisi (Connected-Component BFS):**
   - Mevcut plandaki *"tüm katta toplam en fazla `1` merdiven"* sınırı kaldırılır.
   - Her kat geçişinde (`s = 0 .. StoryCount - 2`), `s+1` katında `OccupiedRoom` olan hücreler üzerinden **kapı/açık geçişli bağlantılı bileşen analizi (BFS)** yapılır; ayrıca ayrık katlar arasında ortak taban kesişimi bulunan her **bağımsız kule/kanat** ayrı bileşen sayılır.
   - Bu her bir bağımsız bileşen için **en az 1 dikey erişim (merdiven veya dik merdiven)** üretilmesi **zorunludur**.
2. **2 Kademeli Otomatik Merdiven Seçimi:**
   - **1. Öncelik (`ModularStairKind.Staircase13Step` — `1×2` Yatay Ahşap Merdiven):** Önceden olduğu gibi alt katın merdiven boşluğuna (`c0`/`c1`) binmeyen, tercihen ters dönüşlü (`switchback`) ve kapı önünden kaçınan `1×2` hücrelik `13` basamaklı limonlu merdiven aranır.
   - **2. Öncelik / Zorunlu Yedek (`ModularStairKind.VerticalLadderHatch` — `1×1` Dik Tırmanma Merdiveni + Kapağı):** Eğer oda `1×1`, `2×1`, iç bölme duvarıyla parçalanmış `2×2` veya köşesi `45°` pahlı olduğu için hiçbir `1×2` çift sığmıyorsa **asla merdivensiz bırakılmaz**; her iki katta da `OccupiedRoom` olan bir `1×1` hücre seçilir (alt kattaki boşlukla çakışmayacak şekilde), üst kat döşeme kalaslarında `1.60 × 1.60m` (veya merkez `1.00 × 1.00m` kuyu + yan yürüyüş bandı) boşluk açılır ve düşey **`VerticalLadderHatch` dik tırmanma merdiveni** yerleştirilir.
3. **Dik Merdiven İnşa, Fizik & Görünürlük Kuralları:**
   - Oyuncu ister `[N]` Planlayıcıda `[3] Açıklık/Kapı` aracıyla bir hücrede `1×2` merdiven ile `1×1` dik merdiven arasında geçiş yapabilmeli, ister FPS'de elindeki `SimpleWoodenLadder` (`118`) veya doğrudan DAG aşamasında (`TimberLog`/`TimberPlank`/merdiven) aynı tırmanma hacmini üretebilmelidir.
   - Tırmanma fiziği mevcut `Stage1TimberSiteRigController` `IsHoldingOnLadder` sistemini yeniden kullanır (`[W]` yukarı, `[S]` aşağı, tuş bırakınca havada düşmeden asılı kalma, `[Space]` atlayarak ayrılma, en üstte döşemeye adım atma).
4. **Modal Menü HUD Çakışmasının Kalıcı Giderimi:**
   - `[F4/Tab]` Yaratıcı Katalog (`IsCreativeCatalogOpen`), `[B]`/`[T]` Rehber Kitabı (`_recipeBookUi.IsOpen`) veya `[I]` Kumaş Çanta (`IsBackpackOpen`) açıkken arkadaki **`HAZIR HEDEF` bandı, `PLAN AYAKTA (%)` kutusu, crosshair DAG hedef etiketi ve kılıç duruş banner'ı gizlenir** ve fare tıklaması çalmaz.

---

### `İP-2` — Gezici Sinoptik Atmosfer Cepheleri & 6 Hava Aletinin Gerçek Hayatta Kalma İşlevi

1. **Belirlenimci Gezici Sinoptik Basınç & Cephe Üreteci (`0` Sahte Zar):**
   - `RegionalAtmosphereSimulationSystem`, artık sadece yerel ısınmadan doğan düzensiz günlük `thermalLow`'a bağlı kalmayacak; güneş yılı, ENSO anomalisi ve dünya tohumundan deterministik olarak beslenen **gezici sinoptik siklon (Alçak Basınç `L`, `-22..-34 hPa`) ve antisiklon (Yüksek Basınç `H`, `+14..+22 hPa`) merkezleri + soğuk/sıcak cephe dalgaları** simüle edecektir.
   - Cepheler 2–4 oyun günü periyodunda haritanın batı/kuzeybatı sınırından içeri sokulur; **Coriolis + Ekman sapma terimi** sayesinde cephe yaklaşırken rüzgâr yönü gerçekçi biçimde döner (`G/GD Lodos -> GB -> KB/K Karayel/Poyraz`), basınç düşerken yükselme (`wConvergence` + cephe eğimi) ve rüzgârüstü nem taşınımı tetiklenir.
   - Yüksek basınç sırtında gökyüzü açılır (`qc -> 0`), kuru ayaz / sıcak yaz yaşanır; yaklaşan derin siklonda bulutlanma, LCL alçalması, uzun süreli sağanak (`Rain`/`Thunderstorm`), soğuk cephede veya yüksek rakımda Stull `Tw` fazıyla **kar / tipi (`Blizzard`, `>= 14 m/s`)** doğal olarak gelişir.
2. **Gerçek Saat/Süre Kalibrasyonu & 8 Hatanın Onarımı:**
   - **Barometre 3 Saatlik Halka Tamponu:** Stratocraft'ta `1 oyun günü = 3600 sn` (`1 oyun saati = 150 sn`). Dolayısıyla 3 oyun saatlik barometre tarihçesi `450 sn` (`4 × 112.5 sn`) olarak düzeltilir; böylece yaklaşan cephe gerçek zamanda **6–10 dakika içinde `dP/3sa <= -1.6 hPa` (FitzRoy fırtına uyarısı + Zambretti `R–Z`)** vermeye başlar.
   - **Yağmur Ölçer & Hidroloji Gün Sabiti:** `86400s` yerine `3600s` oyun günü kullanılır; yağış kesildikten belirli kuraklık süresi (`DryGapTimerGameSec`) sonra mevcut sağanak sayacı yeni fırtına için sıfırlanır.
   - **İlkbahar Gündönümü Faz Düzeltmesi:** `day 0` ("İlkbahar Gün 1/91") gerçek ilkbahar ekinoksu (`declDeg ≈ 0°`, gündüz ~18–20°C) ile hizalanır (artık Gün 1'de `-23°` derin kış yaşanmaz).
   - **Diurnal Termal Alçak Paradoksunun Kaldırılması:** Deniz seviyesi basınç anomalisi sinoptik cephe + gerçek konverjans/gizli ısı üzerine kurulur; güneşli öğleden sonraları yanlış "basınç düşüyor / fırtına geliyor" alarmı vermez.
   - **Doğru Meteorolojik Rüzgâr Pusulası:** Rüzgâr yönü *"gittiği yön"* yerine **meteorolojik geldiği yön** (`Atan2(-WindVelX, -WindVelZ)`) olarak raporlanır ve Zambretti rüzgâr düzeltmesiyle tutarlı olur.
   - **Yamaca Bağlı Sahte Rüzgâr Sağanağı Düzeltmesi:** `DynamicWindFieldSystem` içindeki `gradHpaPerKm` artık ham `StationPressureHpa` (dağ rakımı) yerine **deniz seviyesine indirgenmiş basınç gradyanından** hesaplanır; sakin güneşli günde tepe yamacı `12 m/s` sahte rüzgâr üretmez.
   - **Tüm Biyomlarda Birleşik Atmosfer Sıcaklık Bağlantısı:** Orman, Buzul, Kanyon vb. biyomlarda atmosfer/cephe sıcaklık düşüşü devreden çıkarılmaz ve ılıman biyomda gece soğuması iki kere (`-6.8°C` + `-6.5°C`) düşülmez.
   - **Başlatma & Çevresel Doğruluk:** `RefreshAllTerrainFromSampler(reinitializeAtmosphere: true)` ile ilk kare gerçek arazi dengesinde başlar; `SeasonAndWeatherSystem.BindRegionalAtmosphere` bağlanır; Anemometre 3B rüzgârı (`EvaluateLocal3DWind`) ölçer (ev içi = `0 m/s`, kule tepesi = yüksek rüzgâr); Barometre yerleştirildiği yükseklikten tutarlı okuma verir; 3B procedural yıldırım şimşek yayı eklenir ve kapalı iç mekânda yağmur çizimi engellenir.
3. **6 Hava Aletinin Oynanış Döngüsündeki Karşılığı:**
   - **Barometre:** Fırtına veya tipi gelmeden **~10–15 gerçek dakika (6–12 oyun saati) önce** düşmeye başlar -> oyuncu Zambretti `U..Z` / FitzRoy alarmını görünce **Yel Değirmeni frenini (`[Shift+E]`) kilitler**, **ıslak kireç harcı veya taze beton dökümünü durdurur / çatıyı kapatır**, yakacak ve yün giysi hazırlar.
   - **Higrometre (`Td`, `LCL`, Sis Riski) & Termometre (`T`, Günlük Min/Maks):** Beton/harç donma eşiği (`< 0°C` / `< -3°C`) ve hipotermi/donmuş kıyafet riski (`T_wc <= -4°C`) öncesi erken uyarı sağlar.
   - **Rüzgâr Gülü + Anemometre (Beaufort `0–12`):** Değirmenin elektrik/öğütme verimi (`v³`) ve yelken yırtılma riski (`> 8.5 rad/s`) + fırtına sürüklenme eşiği (`>= 12 m/s`) takibi sağlar.
   - **Yağmur Ölçer (`mm`) & Paratoner (`24m` koni):** Fıçı dolumu/çamurlaşma ölçümü ile metal zırh/yüksek yapıların yıldırımdan korunmasını (`CAPE > 1000 J/kg`) fiziksel olarak yönetir.

---

### `İP-3` — Paket 3A: Sütunsuz Yığma Kütük / Çantı Ev (`LogCabinNotched`)

1. **Planlayıcıda Ekol Seçici & Şablonlar (`[N]`):**
   - Üst planlayıcı çubuğuna **Yapı Ekolü Seçici** eklenir (`ModularBuildingPlanGraph.School`):
     1. `Sütunlu Kütük (Aktif)` (`LogPostAndFill`)
     2. `Yığma Çantı (Sütunsuz)` (`LogCabinNotched`)
     3. `Taş & Tuğla Yığma` (`StoneMasonry` / `BrickMasonry`)
     4. `Betonarme & Çelik` (`ReinforcedConcrete`)
2. **Gerçek Çantı / Yığma Kütük Fizik & İnşa Akışı:**
   - **Sütun Yok, Temel Eşik Var:** Köşelerde toprağa gömülü 3.3m dik direk bulunmaz. Bunun yerine plan ilk aşamada köşe ve duvar hatları altına **taş pabuç / temel yatağı (`SillFooting`) + düz tıraşlı alt eşik kütüğü (`SillLog`)** ister.
   - **Köşe Kurtboğazı / Kırlangıç Geçmesi (`SaddleNotch` / `DovetailNotch`):** Her duvar kütüğü köşeyi ortalama **`0.30m` aşan bindirmeli mahya/baş çıkıntısıyla (`log crown`)** örülür; alt duvarla `90°` kesişen köşe yuvasına baltayla `SaddleNotch` veya `DovetailNotch` açılır.
   - **Gerçekçi Yuvarlanma Kuralı:** Köşesine kertik/boğaz açılmamış ham yuvarlak kütükler üst üste `2.` sıradan itibaren sürtünme yetmezse yana doğru **yuvarlanır (`FrictionOnly` lateral stability fail)**; gerçek `SaddleNotch` (`LocksLateralRoll`) ve ara kat/duvar kavelaları (`WoodenDowelPeg`) ile kilitlenir.
   - **Kapı & Pencere Sürgülü Söve (`BuckFrame`):** Sütunsuz yığma duvarda kesilen kapı/pencere açıklıklarının yanlarına kütük uçlarının çökme/oturma sırasında duvara kasılmasını önleyen kanonik **`BuckFrame`** yan dikmeleri takılır; `>= 2.20m × 1.24m` geçiş korunur.
   - **Çatı & Isı Yalıtımı:** Çok katlı yapılarda iç destek/ara duvar hatılı üstüne kalkan duvar kütükleri kademeli kısalıp (`gable tapering`) mahya + mertek + çakılı tahta çatıyı taşır; kütük aralarına `MossWedgeChinked` / `Chinking` ve `ClayStrawPlaster` uygulanmadıkça oda yağmurdan korunsa bile ısıyı tutmaz (`IsEnclosedInterior = false`).

---

### `İP-4` — Paket 3B: Taş & Tuğla Yığma Ev (`StoneMasonry` & `BrickMasonry`)

1. **Tam Malzeme & İstasyon Üretim Zinciri:**
   - **Taşçı Tezgâhı (`MasonsChiselTable`):** `RoughStone` / `LimestoneChunk` / `Marble` keski + çekiç darbesiyle **`AshlarBlock` (Kesme Taş), `Quoin` (Köşe Bağ Taşı), `ArchVoussoir` (Kemer Taşı) ve `ArchKeystone` (Kilit Taşı)** üretir.
   - **Kireç, Tuğla & Çimento Fırını (`MasonryKiln`):**
     - `~900°C` (`35 sn`): Kireçtaşı -> **`QuicklimePowder` (Sönmemiş Kireç)**
     - `~950°C` (`30 sn`): Şekilli kil kalıpları -> **`FiredClayBrick` (Pişmiş Tuğla)** ve **`RoofClayTile` (Kiremit)**
   - **Harç Teknesi (`MortarMixingTrough`):** Sönmemiş Kireç + Su (`+6 sn` buharlı söndürme) -> `SlakedLimePaste`; `2× Sönmüş Kireç + 1× Kum + Su` -> **`MortarBucket` (`LimeMortar`)**; `+ Kırık Tuğla Tozu` -> **`HorasanMortar`** (su geçirmez hidrolik harç!).
2. **Gerçekçi Yığma İnşa & Fizik Kuralları:**
   - **Temel Hendeği & Pabuç:** Yığma duvarlar ağır (`1950–2720 kg/m³`) olduğundan `>= 0.60m` derinliğinde kazılmış temel hendeği (`FoundationTrench`) + moloz/harç pabucu zorunludur.
   - **Şaşırtmalı Örgü (`RunningBond` / `EnglishBond`) & Köşe Kilidi:** Bir önceki sıranın derzine binen tuğla/taş örmesi `+35%` kesme dayanımı verir; `ToolTrowel` (Mala) + `MortarBucket` ile 2 vuruşta `MortarBonded` bağlantı kurulur; `ToolPlumbAndLevel` (Şakül/Su Terazisi) hizalama kontrolü sunar.
   - **Canlı Harç Priz & Hava Etkileşimi (`MortarConstants`):**
     - Islak harç (`CureRatio01 < 0.45`) yalnızca `%28` dayanım verir: aynı anda `>= 3` sıra ıslak harçlı taş/tuğla üst üste yığılırsa alttaki ıslak harç ezilip kayar ve duvar çöker!
     - Sağanak yağmur üstü örtülmemiş ıslak `LimeMortar` ve `ClayMortar` derzlerini yıkar (`HorasanMortar` yağmura dayanıklıdır); `-3°C` altındaki donda ıslak harç donar/çatlar.
   - **Heyman Kemer Teoremi, Ahşap Kemer Kalıbı (`WoodenArchCentering`) & Kilit Taşı:**
     - Düz kesme taş lento **`2.2–2.5m`** açık açıklığın üstünde çekme gerilmesinden kırılır (`MaxUnreinforcedFlatMasonrySpanMeters = 2.50f`).
     - Geniş açıklık/kapı/kemerde önce geçici **`WoodenArchCentering`** ahşap kalıbı konur, üstüne iki yandan **`ArchVoussoir`** taşları dizilir ve en tepeye **`ArchKeystone`** çakılır.
     - Kilit taşı oturmadan veya harç kurumadan kalıp sökülürse (`CanStripArchOrFormworkSafely == false`) kemer anında XPBD ile çöker! Kemer yatay itkisi (`H_thrust`) yan duvar kalınlığı, payanda (`ExteriorButtressPier`) veya demir gergi (`IronTieRod`) tarafından dengelenir.
   - **Çok Katlı Taş/Tuğla Kat Döşemesi & Hatıl:** Duvar üstüne ahşap/demir hatıl (`RingBeam` / `Hatıl`) ve `FloorJoistIronStrap` ankrajı olmadan taş duvara açılan çok katlı ahşap kirişler yükü aktaramaz; çatı `RoofClayTile` (kiremit) veya kütük çatı ile kapatılır.

---

### `İP-5` — Paket 3C: Betonarme & Çelik İskelet Ev (`ReinforcedConcrete` & `SteelFrame`)

1. **Üretim Zinciri:**
   - **Çimento:** `MasonryKiln` (`1450°C` + körük) -> `CementClinkerNodule` -> **Betz Yel Değirmeni (`Windmill`)** öğütmesi -> **`PortlandCementBag`** -> `MortarMixingTrough` (`1× Çimento + 2× Kum + 3× Çakıl + Su`) -> **`FreshConcreteBucket`**.
   - **Çelik & Donatı Tezgâhı (`SteelRebarBench`):** Çelik külçelerden **`SteelRebarBundle` (Nervürlü Demir Donatı)**, **`TelescopicShoringProp` (Teleskopik Dikme)**, **`SteelAnchorBoltSet`**, **`SteelHBeamColumn`**, **`SteelXBraceAndDeck`** ve **`ToolTorqueWrench`** üretilir.
2. **Gerçekçi Betonarme İnşa Sırası (Önce İskelet, En Son Bölme Duvar):**
   - **Grobeton & Filiz Demir:** Kazılmış çukur tabanına grobeton + `SteelRebarBundle` L-filizleri konur.
   - **Kalıp + Dikme Ormanı:** Kolon/kiriş yanlarına `FormworkTimberBoard`, döşeme altlarına zorunlu **`TelescopicShoringProp` dikmeleri** yerleştirilir.
   - **Demir Bağlama + Beton Dökme + Vibratör (`ToolConcreteVibrator`):** `FreshConcreteBucket` döküldükten sonra `ToolConcreteVibrator` uygulanır (vibratörsüz betonda segregasyon/boşluk kalır ve nihai dayanım `%45` düşer).
   - **Nurse-Saul Olgunluk Kürlenmesi (`M(t)`):** `0°C` altında hidratasyon durur (don hasarı!); normal ısıda (`~20°C`):
     - Yan kalıp sökümü: **`90 sn`** (`CureRatio >= 0.225`)
     - Döşeme altı dikme sökümü: **`300 sn`** (`CureRatio >= 0.75`) — **erken sökümde döşeme kendi ağırlığıyla XPBD çöküşüne girer!**
     - Tam tasarım dayanımı (`48 MPa` basınç / `18 MPa` çekme): **`600 sn`** (`[F4]` Yaratıcı Modda `0 sn`).
   - Geçici kalıp ve dikmeler söküldüğünde (`[K]` / `[Shift+E]`) `%100` iade edilir.
3. **Gerçekçi Çelik İskelet (`SteelFrame`) Akışı:**
   - Temel pabucu + `SteelAnchorBoltSet` ankrajı -> `SteelHBeamColumn` dikmeleri + geçici **`SteelGuyWireBrace`** halat gergileri -> **`SteelXBraceAndDeck`** çaprazları + **`ToolTorqueWrench`** ile torklu cıvata sıkma -> gergi halatları sökümü -> **`CorrugatedSteelDeck`** kompozit döşeme (dikmesiz `10–14m` geniş açıklık!).
4. **Katalog, 3B Mesh & Düzeltme Entegrasyonu:**
   - Devir #114'te geçici gizlenen `93..115` eşyaları ve `VoxelBlock 126..152` bloğu, her paket tamamlandıkça aşamalı olarak aktifleştirilir ve `PhysicalItemMeshFactory.cs` içine her bir alet/malzeme için UV-siz prosedürel `Color32` 3B modeller (`+0.0 MB` VRAM) eklenir.
   - Ayrıca tespit edilen `TryApplyInteriorWallPlasterAimed` (`Stage1RigidTimberBridge.cs:7485`) `_wetPlasterCount++` unutulması hatası hemen giderilir.

---

## 3. Kabul Kriterleri Matrisi (`AK-01 .. AK-24`)

| Kod | İş Paketi | Doğrulanabilir Başarı Kriteri |
| :--- | :--- | :--- |
| **`AK-01`** | `İP-1` | `2`, `3` ve `4` katlı ana bina + bitişik/ayrık her kanat veya kulede kat başına en az `1` geçerli dikey çıkış (`Staircase13Step` veya `VerticalLadderHatch`) otomatik oluşur (`0` merdivensiz üst kat). |
| **`AK-02`** | `İP-1` | `1×1`, `2×1` veya iç duvarla `1×2` sığmayan odalarda otomatik `1×1` `VerticalLadderHatch` dik merdiveni + `1×1` döşeme boşluğu üretilir; `[W]/[S]`/bırakmada asılı kalma (`IsHoldingOnLadder`) çalışır. |
| **`AK-03`** | `İP-1` | `[F4/Tab]`, `[B]`, `[T]`, `[I]` pencereleri açıkken `PLAN AYAKTA`, `HAZIR HEDEF` ve DAG crosshair kutusu asla pencerenin üstüne çizilmez ve tıklama yutmaz. |
| **`AK-04`** | `İP-2` | Düz başlangıç vadisinde bile gezici sinoptik alçak/yüksek basınç cepheleri 2–4 oyun günü içinde barometre basıncını `~985–1028 hPa` aralığında gerçekçi değiştirir ve rüzgâr yönünü cepheye göre çevirir (`0` RNG). |
| **`AK-05`** | `İP-2` | Barometre 3h tampondan (`450 sn`) gerçek `dP/3sa <= -1.6 hPa` düştüğünde Zambretti `R–Z` ve FitzRoy uyarısı fırtına başlamadan en az 1–3 oyun saati önce uyarı verir; güneşli günde sahte düşüş olmaz. |
| **`AK-06`** | `İP-2` | Pusula yönü meteorolojik geldiği yönü gösterir; yamaçta sahte `12 m/s` sağanak olmaz; tüm biyomlar atmosfer sıcaklığını alır; gece soğuması çift sayılmaz; yağmur iç mekâna yağmaz. |
| **`AK-07`** | `İP-3` | `[N]` Planlayıcıda `LogCabinNotched` seçildiğinde sıfır köşe direği üretilir; taş pabuç + eşik kütüğü + `0.30m` taşan `SaddleNotch`/`DovetailNotch` kütükler + `BuckFrame` kapı kasası oluşur. |
| **`AK-08`** | `İP-3` | Boğaz kertiksiz yuvarlak kütük üst üste 2. sırada yuvarlanıp düşer; kertikli köşe yük altında kenetlenip ayakta kalır. |
| **`AK-09`** | `İP-4` | `StoneMasonry`/`BrickMasonry` `>= 0.60m` temel + şaşırtmalı örgü + `WetMortar` gerektirir; ıslak harçta (`< 0.45`) 3+ sıra yüklemede kayma/çökme, açık yağmurda `LimeMortar` yıkaması (`Horasan` dayanıklı), `-3°C` altında don çatlağı oluşur. |
| **`AK-10`** | `İP-4` | `> 2.50m` açıklıkta düz taş lento kırılır; `WoodenArchCentering` + `ArchVoussoir` + `ArchKeystone` olmadan kurulan veya kalıbı erken sökülen kemer çöker, kilit taşı + priz sonrası kalıp `%100` iade edilir. |
| **`AK-11`** | `İP-5` | `ReinforcedConcrete` kalıp + `TelescopicShoringProp` + `SteelRebarBundle` + `FreshConcreteBucket` + `ToolConcreteVibrator` + Nurse-Saul `M(t)` kürlenmesiyle çalışır; `300s` (`%75`) dolmadan döşeme dikmesi sökülünce döşeme çöker; `< 0°C`'de priz durur. |
| **`AK-12`** | `İP-5` | `SteelFrame` ankraj + H-profil + gergi halatı + X-çapraz + tork anahtarı ile kurulur; halat erken sökülürse devrilir, torklanınca dikmesiz geniş açıklıklı metal döşeme taşır. |
| **`AK-13`** | Ortak | Tüm ekollerde `MaterialId 126..152` `[C]` Madde Kristaline `%100` bağışıktır (`IsCrystalVacuumImmune`); toplam Texture VRAM `< 16.0 MB`, kalıcı GC `0 B/kare`, 4 sıvı dosyası `0 diff`, `.NET 10` ve Unity `0 Error / 0 Warning`. |

---

## 4. Değişmez Performans, Bütçe ve Anayasa Kısıtları

- **Kaplama VRAM Bütçesi:** `< 16.0 MB` (`+0.0 MB` yeni bitmap/texture; tüm yeni eşya ve ekol geometrileri `COLOR_0` + `StratocraftUberShader` LUT üzerinden çizilir).
- **Kare Hızı & Bellek:** Kararlı durumda `>= 60 FPS`, `0 B/kare` GC Alloc, `< 2.5 GB` oyun RAM'i.
- **Sıfır Elle Modelleme:** Tüm yüksek seviye varlıklar/doğrulamalar `Tools/AutonomousAssetFactory/` veya prosedürel 0-GC C# (`PhysicalItemMeshFactory` + `ShapeKind=2` baked chunk üçgenleri) ile üretilir.
- **4 Dondurulmuş Sıvı Dosyası (`0 diff`):** `FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs` kesinlikle değiştirilmez.
- **Çift PC Taşınabilirlik:** Hiçbir kod, test veya betikte sabit sürücü/kullanıcı yolu (`D:\oyun`, `C:\Users`) bulunmaz.
