# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması

> **Üst Gezinme (4'lü Dokümantasyon Seti):**
> - [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3: Endüstri, Benzer Projeler ve Literatür Araştırması** *(Bu Doküman)*
> - [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Araştırma Amacı ve Kapsamı

Stratocraft, tek-parça rijit yapı fiziği ([Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)), 5 yapı ekolü (Dikmeli Kütük, Yığma Çantı, Taş/Tuğla & Kemer, Betonarme, Çelik İskelet) ve sıfır-doku (`< 16.0 MB` VRAM, `0 B/kare` GC) kısıtlarıyla çalışan gerçekçi bir inşa simülasyonudur.

Bu doküman iki temel soruya endüstriyel, akademik ve açık kaynak kanıtlarla yanıt verir:
1. **Oyun ve Simülatör UX Sorunu:** Sıvı beton dökümü, donatı/kalıp, vibrasyon, kürlenme bekleme süresi, tuğla-tuğla harç örme, sıva/boya ve çok katlı şantiye lojistiği **oyuncuyu tekrarlı tıklama yorgunluğuna ("click strain") ve pasif bekleme sıkıcılığına sokmadan** nasıl oynanabilir kılınır?
2. **Mühendislik ve Fizik Doğruluğu:** Açık kaynak yapı motorları (Project Chrono, vox3D, Open-Structures, Luanti) ve yapı standartları (Eurocode 2, Eurocode 6, ACI 318, ASTM C1074) kalıp söküm eşiklerini, lento mesnet boyunu, şaşırtmalı örgü (running bond) kesme dayanımını ve kapı net yüksekliğini nasıl formüle eder?

---

## 2. Oyunlar ve İnşaat Simülatörleri Karşılaştırmalı Analizi

İncelenen 6 referans yapım: **Builder Simulator**, **House Builder**, **Vintage Story**, **Sons of the Forest**, **Valheim** ve **Eco**.

### 2.1 Sıvı Beton Dökümü, Donatı, Vibrasyon ve Oynanabilir Kürlenme Süreleri

| Yapım | Kalıp & Donatı Akışı | Beton Döküm & Vibrasyon | Kürlenme Süresi & Oyuncu Sıkıcılığı Çözümü |
| :--- | :--- | :--- | :--- |
| **Builder Simulator** | Hendek kazımı $\rightarrow$ ahşap/euroform kalıp paneli $\rightarrow$ çelik donatı hasırı (rebar grid) yerleştirme zorunlu; eksik donatıda müfettiş/yapı başarısız olur. | Mikser/pompa ile döküm sırasında kalıp içi dolum seviyesi (`0.0 -> 1.0`) anlık yükselir; ardından **daldırma vibratör (poker vibrator)** ile hava kabarcıkları söndürülür (ses tonu + baloncuk geri bildirimi) ve mastar (screed) ile yüzey düzlenir. | Gerçek 28 günlük priz bekletilmez; 1–3 dakikalık hızlandırılmış kür + **"Uyku / Zamanı İleri Sar / Başka İşe Geç"** döngüsü uygulanır. |
| **House Builder** | Tek taraflı panel yerine tam çevre kalıp + demir kafes ön-montajı; eksik parça kırmızı hayaletle vurgulanır. | El arabası veya kova ile kademeli döküm: her döküm hamlesi kalıp hacmini adım adım yükseltir (`%25 -> %50 -> %75 -> %100`), taşma dışarıda malzeme israfına yol açar. | Kürlenme sırasında oyuncu yan cephe tuğlası, iskele kurulumu veya harç hazırlığıyla meşgul edilir; **kür bitmeden kalıp sökülürse blok çatlar**. |
| **Eco** | Endüstriyel kalıp ve donatı doğrudan malzeme maliyeti (cement + rebar + crushed rock) olarak işlenir. | Döküm anlıktır ancak yüksek dayanım için klinker öğütme ve kil/kireç fırınlama lojistiği gerekir. | Bekleme süresi yerine **üretim zinciri paralelliği** (yel değirmeni / fırın arka planda çalışırken şantiyede kurulum) kullanılır. |

**Stratocraft İçin Çıkarım:**
- **Hacimsel Dolum (`0.25 -> 1.00`):** Tek tıkla katı gri blok doğurmak yerine, ilk kova dökümünde `WetPortlandConcrete` `0.25` yükseklikte (`_pieceFillRatio01 = 0.25f`) belirir; sonraki kova/pompa hamleleriyle `0.50 -> 0.75 -> 1.00` seviyesine yükselir.
- **Mekanik Vibrasyon Kilidi:** `ToolConcreteVibrator` dökülen taze betona uygulandığında kabarcık/ses geri bildirimiyle `IsVibratedConcrete` bayrağını açar (`0.55` tavan kilidini `1.00`'e çıkarır).
- **Sıkıcı Olmayan Kürlenme (Dual-Activity Loop):** ASTM C1074 Nurse-Saul eğrisi (`20 °C`'de yan kalıp `90 sn`, döşeme dikmesi `300 sn`) aktif kalırken oyuncu şantiyede kalıp çakma, tuğla fırınlama, donatı bükme veya harç karmayla meşgul olur; **erken kalıp/dikme sökümü gerçek XPBD çöküşü tetikler**, tam kür sonrası söküm ise `%100` kalıp tahtası/dikme iadesi verir.

### 2.2 Tuğla-Tuğla + Harç Örme vs. Sıra (Course) Hızlı-Yardım UX'i

| Yapım | Manuel Örme Mekaniği | Tekrarlı Tıklama ("Click Strain") Önlemi |
| :--- | :--- | :--- |
| **House Builder** | Harç malayla tek tek sürülür, tuğlalar şaşırtmalı yerleştirilir. | Büyük duvarlarda otomatik harç şeridi + çoklu tuğla tutma / hızlı yerleştirme yardımcısı bulunur. |
| **Vintage Story** | Kireçtaşı öğütme $\rightarrow$ sönmemiş kireç pişirme $\rightarrow$ varilde söndürme $\rightarrow$ harç kovası ile tuğla/ashlar blok üretimi; fiziksel blok yerleştirme veya keski (chisel) ile ince işçilik. | Blok bazlı modüler örme + **tek seferde 4–8 blokluk toplu hazırlık**; harç bileşeni envanterden otomatik tüketilir. |
| **Sons of the Forest** | Her kütük ve taş **gerçekten el ile** taşınır ve duvar üzerine tek tek oturtulur (`E` / `Sol Tık` fiziksel ekleme). | Plan ("Blueprint") veya kılavuz hayalet üzerinde basılı tutarak ya da sırada tek tek yerine oturtma; kesilen kütük tam net boya otomatik budanır. |
| **Valheim** | Yapı parçaları tek tıkla yerleştirilir; renk kodlu stabilite (mavi $\rightarrow$ yeşil $\rightarrow$ sarı $\rightarrow$ turuncu $\rightarrow$ kırmızı) anında görülür. | Hızlı sıra inşası için yüksek snap toleransı ve tekrarlı yerleştirmede malzeme stoktan otomatik çekim. |

**Stratocraft İçin Çıkarım — Çift Kulvarlı (Dual-Track) Örme:**
- **Kulvar A (Saf Manuel El İşçiliği):** Elinde `MortarBucket` / `ToolTrowel` ile duvar üstüne yatak harcı sürme (`MortarBed`), ardından tek tek `FiredBrick` veya `CutAshlarStone` bloklarını şaşırtmalı (running bond) oturtma; yanlış/çıkıntılı taşı `ToolMasonChisel` ile yontma. Hem **blueprint DAG** üzerinde hem de **serbest dünyada** çalışmalıdır.
- **Kulvar B (`[Tab]`/`[V]` Hayalet Sıra Önizleme + `[Enter]` Onay — `OptionalPlankGridPreviewSession` Modeli):** Oyuncu aynı duvarda 120 kez tıklamak zorunda kalmamalıdır. Duvar üstüne bakarken `[Tab]` veya `[V]` ile mevcut sıradaki tuğla/taş dizisi hayalet olarak önizlenir (`N × Tuğla + M × Harç + Kesim Boyu`); oyuncu `[Enter]` ile onayladığında **gerçek envanterden/şantiye yığınından birebir N tuğla + harç tüketilerek** sıra tekil bloklar halinde örülür. Fiziksel kurallar (harç kür süresi, erken yük binerse ezilme, şaşırtmalı bağ bonusu) sıfır tavizle korunur.

### 2.3 Sıva ve Çok Renkli Boya UX'i

| Yapım | Sıva / Kaplama Aşamaları | Çok Renkli Boyama ve Kapsama Geri Bildirimi |
| :--- | :--- | :--- |
| **Builder Simulator** | Kaba sıva (rough plaster) $\rightarrow$ kuruma/zımpara $\rightarrow$ ince sıva $\rightarrow$ astar/boya; rulo boyamada duvardaki boyanmamış alanlar net kontrastla gösterilir. | Boya kovası + rulo ile sürüşte **kaplama yüzdesi (`%0..%100`)** ve akıllı **duvar yüzeyi toplu boyama (paint-all / sweep)** desteği; tek tek piksel boyama hamallığı önlenir. |
| **Vintage Story** | Sönmüş kireç bazlı sıva blokları dış mekanı su/hava etkisinden yalıtır; ham duvar ile sıvalı duvar arasında belirgin doku ve aydınlık farkı vardır. | Renkli mineral pigmentli sıva çeşitleri; kalıcı ve vakum/hava dirençli yüzey. |

**Stratocraft İçin Çıkarım:**
- Mevcut `Stage1RigidTimberBridge.cs` sıva kodu yalnızca `RigidTimberPieceKind.Log` (silindir kütük) üzerinde çalışmaktadır (`TryApplyInteriorWallPlasterAimed`, `L7542`). Bu mimari `MasonryBlock` ve `ConcreteElement` kutu/özel-mesh parçalarına genişletilmelidir.
- **Evrensel Sıva + 8-Renk Boya:**
  1. `Kaba Sıva` (`ClayStrawPlasterWet` $\rightarrow$ `Cured`) ve `İnce Kireç Sıva` (`LimeWashedPlaster`) tüm duvar elemanlarında (`Log`, `MasonryBlock`, `ConcreteElement`) fiziksel kalınlık + harç katmanı olarak işlenir.
  2. İnce sıva kuruduktan sonra `[R]` ile **8 renkli mimari palet (`MaterialId 200..207`)** (`1: Kireç Beyazı (200 / PlasterPaintWhite)`, `2: Aşı Toprağı / Terracotta (201 / PlasterPaintTerracotta)`, `3: Sarı Okra (202 / PlasterPaintOchre)`, `4: Adaçayı Yeşili (203 / PlasterPaintSage)`, `5: Çivit Mavisi (204 / PlasterPaintIndigo)`, `6: Kömür Antrasit (205 / PlasterPaintCharcoal)`, `7: Krem / Kumtaşı (206 / PlasterPaintCream)`, `8: Bordo Kırmızı (207 / PlasterPaintBurgundy)`) seçilir; normal tık tek bloğu boyarken, **`[Shift + Tık]` duvar yüzeyi süpürme (Batch Wall-Face Sweep)** o düzlemdeki tüm sıvalı komşu blokları eldeki boya kovasından orantılı malzeme tüketerek boyar.
  3. **+0.0 MB VRAM Çözümü:** `StratocraftUberShader.hlsl` zaten `Color32.r = MaterialID (0..255)` üzerinden `256×16` boyutlu sabit `_MaterialPaletteLUT` (~16 KB) okumaktadır ([bake_material_lut.py](../../Tools/AutonomousAssetFactory/textures/bake_material_lut.py)). LUT'taki boş `200..207` yuvalarına 8 boya rengi atanarak yeni doku oluşturulmadan `0 B` ek VRAM ile render alınır.

### 2.4 Çok Katlı Şantiye Lojistiği: İskele, Vinç (`PulleyCraneKit`) ve El Arabası

| Yapım | Çok Katlı Erişim & Kaldırma | Toplu Malzeme Taşıma |
| :--- | :--- | :--- |
| **Sons of the Forest** | İskele platformları + zipline ile üst katlara kütük/taş nakli. | El arabası / kızak benzeri fiziksel taşıyıcı ile tek seferde 10+ taş veya kütük çekme. |
| **House Builder / Builder Simulator** | Taşınabilir merdiven + 2–3 katlı modüler iskele; yüksekte çalışma için düşme riski. | El arabasıyla kum/harç/tuğla taşıma, üst katlara makaralı vinç sepetiyle harç kovası ve tuğla paleti çekme. |

**Stratocraft İçin Çıkarım:**
- Mevcut `Stage1TimberSiteRigController.cs` içinde `PulleyCraneKit` (`14.0m` kaldırma yüksekliği, 6 makaralı palanga) **yalnızca `HasLoadedLog`** (tek kütük) taşıyabilmektedir. Gerçek çok ekollü inşaatta `PulleyCraneKit`:
  - Betonarme için **Islak Beton Kovası Sepeti (`FreshConcreteBucket` / `MortarBucket`)**,
  - Taş/Tuğla için **Tuğla/Kesme Taş Paleti (`FiredBrick` / `AshlarBlock`)**,
  - Çelik/Donatı için **Donatı & Çelik Profil Demeti (`SteelRebarBundle` / `SteelHBeamColumn`)** kaldırabilmeli ve üst kattaki şantiye yığınına (`SiteMaterialPile`) boşaltabilmelidir.
- `Stage1WheelbarrowController.IsStorableInWheelbarrow` listesi mevcut durumda kütük/kum/kireçtaşı taşırken `FiredBrick`, `AshlarBlock`, `MortarBucket`, `FreshConcreteBucket`, `PortlandCementBag`, `SteelRebarBundle`, `RoofTile` gibi ana ekol malzemelerini reddetmektedir; el arabası tüm şantiye malzemelerini taşıyacak şekilde genişletilmelidir.

---

## 3. Açık Kaynak Motorlar ve Yapı Mühendisliği Standartları

### 3.1 Açık Kaynak Fizik ve Yapı Motorları İncelemesi

1. **Project Chrono (`ChSystemNSC` — Non-Smooth Contact Dynamics / NSCD):**
   - Kâgir kemerler, tonozlar ve kuru/harçlı taş duvarlar için blokları rijit elemanlar olarak ele alır; temas yüzeylerinde tek taraflı (unilateral) normal temas ve Coulomb sürtünme yasası uygular. Yapay sönümleme gerektirmez, kemer itki hattının (line of thrust — Heyman kuralı) blok kalınlığı içinde kalıp kalmadığını doğrudan çözer.
   - *Stratocraft Eşlemesi:* `TimberStaticEquilibriumSolver.EvaluateHeymanArchThrustRule` ve XPBD `CornerBond4Interface` 4-köşe temas arayüzüyle birebir örtüşür; ancak blok-blok bağ sayısının `maxBondsPerPiece = 12` gibi suni bir tavanla kesilmemesi gerekir (`>= 64` olmalı, aksi halde 13 basamaklı merdiven ve kalaslar temas bağı alamayıp düşer).

2. **vox3D (Box3D Tabanlı Gerçek Zamanlı Yapısal Stres ve Kırılma Motoru):**
   - Geleneksel oyun motorlarının sabit kaza/yıkım sahneleri yerine, voksel/blok kafesi üzerinde her karede **kesit gerilmesi (section stress)** ve yük yolu analizi çalıştırır; aşırı gerilen kesitte doğal çatlak ve kırılma başlatır.
   - *Stratocraft Eşlemesi:* `Stage1RigidTimberBridge` üzerindeki `StructuralElementRole`, `StressRatio01`, `StratocraftUberShader.hlsl` içindeki `ApplyProceduralStructuralStressCracks` (`stressCrack01`) ve 1.5 saniyelik `Warning1500ms` çatırdama uyarısı bu yaklaşımla uyumludur.

3. **Open-Structures FEM (Sonlu Elemanlar Çerçeve Analizi):**
   - Çerçeve kolon-kiriş sistemlerinde açıklık/kesit oranını, burkulma boyunu ve diyagonal çapraz (`SteelXBrace`) etkisini matris rijitlik yöntemiyle değerlendirir. Çapraz gergisi eksik uzun çelik açıklıklarda yanal ötelenme (sway) kapasite aşımı üretir.
   - *Stratocraft Eşlemesi:* Çelik iskelet (`IsSteelFrameVariant == true`) modunda `8.0m` açıklıkta `SteelHColumn` + `SteelXBrace` zorunluluğu ve betonarme modunda `6.4m` çerçeve kirişi + döşeme altı teleskopik dikme (`ShoringProp`) ihtiyacı bu ilkeyle doğrulanır.

4. **Luanti (Eski Minetest — Açık Kaynak Voxel Motoru):**
   - Voksel veri dizisi ile akışkan/katı blok ayrımını net tutar; inşaat modları doğrudan chunk veri dizilerini okuyup temizlerken çekirdek akışkan simülasyon shader/job boru hattına dokunmaz.
   - *Stratocraft Eşlemesi:* Şantiye tesviyesi (`Pad` düzleme) sırasında dondurulmuş 4 akışkan dosyasına (`FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs`) **dokunmadan**, `Stage1InteractivePlayController` içindeki `_fluidChunks` sözlüğünden şantiye alanı içindeki sıvı hücrelerini sıfırlama ve `_dirtyFluidChunks` işaretleme yaklaşımı sıfır yan etki sağlar.

### 3.2 Yapı Mühendisliği Standartları (Eurocode 2, Eurocode 6, ACI 318, ASTM C1074)

1. **Eurocode 2 (EN 1992-1-1 / EN 13670) & ACI 318 — Kalıp ve Dikme Söküm Güvenlik Eşikleri:**
   - **Düşey Yan Kalıplar (Kolon / Perde Yan Yüzleri):** Kendi ağırlığını ve rüzgarı taşıyacak erken yüzey prizine ulaşıldığında sökülebilir — standart uygulama **tasarım dayanımının ~%20–%25'i** (Stratocraft'ta `ConcreteSideFormStripCureThreshold = 0.225f`, 20 °C'de ~90 sn).
   - **Yatay Alt Kalıp & Döşeme Dikmeleri (Soffit / Shoring Props):** Kendi ölü ağırlığı ve üst kat inşaat yükü altında sehim/göçme olmaması için **minimum %70–%75 dayanım** şarttır (Stratocraft'ta `ConcreteSlabShoringCureThreshold = 0.75f`, 20 °C'de ~300 sn).
   - **ASTM C1074 Nurse-Saul Olgunluk Fonksiyonu:** $M(t) = \sum (T_a - T_0)\,\Delta t$ ($T_0 = 0\,^\circ\text{C}$). Soğukta ($T \le 0\,^\circ\text{C}$) hidratasyon don kilidine girer; vibrasyon yapılmamış betonda hapsolan hava boşlukları (`%4–8` boşluk $\rightarrow$ ~%45 dayanım kaybı) nedeniyle tavan kapasite `0.55f` ile sınırlanır.

2. **Eurocode 6 (EN 1996-1-1) — Kâgir Örgü, Lento Mesneti ve Kapı Net Açıklığı:**
   - **Şaşırtmalı Örgü (Running Bond) Kesme Bonusu:** Düşey derzlerin en az `0.4 × blok yüksekliği` (pratikte yarım blok) şaşırtılması, yükün bitişik bloklara çapraz dağılmasını (arch/truss action) sağlar; şaşırtmasız (stack bond) duvara kıyasla kesme ve eğilme çekme dayanımında **%25–%35 arası yapısal bonus** sağlar.
   - **Lento Mesnet Boyu (Lintel Bearing) ve Çakışmasız Yerleşim:** Eurocode 6 / pratik kâgir kurallarına göre açıklık lentosu her iki duvar yanağına en az `150–240 mm` oturmalıdır; **ancak** lento gövdesi yan duvar bloklarıyla aynı koordinatta Z-fighting (eş düzlemli üst üste binme) yapmamalıdır! Yan duvar blokları lento taşıyıcı ucu (`bearingExt`) kadar kısalmalı veya lento kendi katmanında temiz yuva (`pocket`) içine oturmalıdır.
   - **Kapı Net Geçiş Yüksekliği (Ergonomi + Kapsül Çarpışması):** Oyuncu kapsülü `1.80m` boyundadır. Yer döşemesi/radye üst kotundan itibaren lento alt yüzüne kadar net boşluk $\ge 2.28\text{ m}$ olmalıdır. Eğimli arazide `bayBaseY` aşağı çekilse bile kapı açıklığı **kat döşeme üst kotunu (`storyBaseY`)** baz almalıdır; aksi halde döşeme üstünde kapı açıklığı `1.80m` altına düşüp oyuncuyu bloke eder.
   - **Üst Sıra Tamamlayıcı (Top-of-Wall Adaptive Course):** Kat yüksekliği sabit taş/blok yüksekliğinin (`0.33m` veya `0.45m`) tam katı olmadığında, tavan kirişi altında açık gökyüzü boşluğu kalmaması için son duvar sırası **adaptif yükseklikle (`topCourseH = remainingGap`)** kiriş/döşeme altına sıfır boşlukla tam oturmalıdır.

---

## 4. Somut Mimari ve UX Kararları Eşleme Tablosu

Aşağıdaki tablo, endüstri araştırması ve standartlardan çıkan her bulguyu Stratocraft'taki somut veri yapılarına ve kullanıcı deneyimine birebir bağlar:

| # | Araştırma Bulgusu / Standart | Stratocraft Hedef Modülü | Somut Mimari / UX Kararı |
| :--- | :--- | :--- | :--- |
| **K1** | Luanti şantiye sıvı izolasyonu | [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs) (`_fluidChunks`) | 4 dondurulmuş sıvı dosyasına **0 satır dokunmadan**, şantiye tesviyesi sırasında `_fluidChunks` içindeki su/lav/asit hücrelerini temizle ve `_dirtyFluidChunks` ile yenile. |
| **K2** | Project Chrono çoklu temas arayüzü | [Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs) (`maxBondsPerPiece`) | `maxBondsPerPiece` tavanını `12` $\rightarrow$ `64` yap; 13 basamaklı merdiven ve geniş döşeme kalaslarının tüm taşıyıcı bağları almasını garanti et. |
| **K3** | Eurocode 6 kapı netliği ($\ge 2.28\text{ m}$), lento Z-fighting önleme & adaptif son sıra | [ReinforcedConcretePlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs), [MasonryPlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs), [NotchedLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs) | Kapı alt/üst kotunu `storyBaseY`'ye kilitle (`>= 2.28m` net); lento uçlarını yan duvar segmentlerinden kes (`no-overlap`); üst sırayı tavan kirişi altına tam yaslayacak adaptif son sıra/kütük üret; SteelFrame, NotchedLogCabin ve StoneMasonry'ye 1. kat taban döşemesi ekle. |
| **K4** | Builder Simulator / House Builder kalıp + donatı + hacimsel beton döküm + vibrasyon | `Stage1RigidTimberBridge` (`_pieceFillRatio01[]`), `ReinforcedConcretePlanEmitter`, `PlayController` | Kolonlarda 4 yüzlü kalıp + temel/tabliye kenar kalıbı + temel/tabliye donatı hasırı; dökümde `0.25 -> 1.0` görsel/fiziksel yükselme; `ToolConcreteVibrator` sol/sağ tık bağlantısı; EN 13670/ACI 318 erken söküm çöküşü + kürlü sökümde `%100` iade. |
| **K5** | Vintage Story / House Builder tuğla-harç + `[Tab]`/`[Enter]` hızlı sıra yardımı | `OptionalPlankGridPreviewSession` modeli $\rightarrow$ `CourseAssistPreviewSession`, `MasonryPlanEmitter` | Hem DAG hem serbest dünyada harç yatağı + tekil tuğla (running bond şaşırtma bonusu); ek olarak `[Tab]`/`[V]` ile tüm duvar sırası hayalet önizleme $\rightarrow$ `[Enter]` ile gerçek tuğla+harç tüketerek toplu örme. |
| **K6** | Builder Simulator / Vintage Story sıva + 8-renk boya & `+0.0 MB` VRAM | `Stage1RigidTimberBridge` (`_piecePaintColorId[]`), [MaterialIdCatalog.cs](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs), [StratocraftUberShader.hlsl](../../Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl) | `EmitWallPlasterCoat` kütük dışında `MasonryBlock` ve `ConcreteElement` kutu parçalarını da kapsasın; `_MaterialPaletteLUT` (`256×16`) boş `200..207` yuvalarına 8 boya rengi tanımla (`+0.0 MB` VRAM); `[R]` renk seçimi + `[Shift+Tık]` tam duvar yüzeyi süpürme; `[F2]` Aşama 9–10 sıvalı/boyalı bitiş. |
| **K7** | Eco paralel üretim & House Builder şantiye lojistiği | [Stage1SurvivalRecipeBookUi.cs](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs), [Stage1TimberSiteRigController.cs](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs), [Stage1WheelbarrowController.cs](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs) | `OnBuildArchitecturalStationAction` aboneliğini bağla (`MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench`, `Windmill` klinker öğütme); `ChinkingMossClay`, `SteelGuyWireBrace`, `ToolTorqueWrench` araçlarını bağla; `PulleyCraneKit` çoklu yük sepeti (beton/tuğla/donatı/çelik) + el arabası tam şantiye kargosu. |
| **K8** | Kalıcı yapı durumu (Save/Load bütünlüğü) | `Stage1RigidTimberBridge.WriteBinaryState` / `ReadBinaryState` | Binary format sürümünü geriye uyumlu artır; `_pieceMortarType`, `_pieceCureRatio01`, `_pieceMaturityDegSec`, `_pieceTempFlags`, `_pieceFillRatio01`, `_piecePaintColorId` alanlarını kaydet ve yükle. |
