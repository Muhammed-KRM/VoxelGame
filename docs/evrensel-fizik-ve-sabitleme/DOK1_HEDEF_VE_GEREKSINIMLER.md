# DOK1 — Hedef ve Gereksinimler: Evrensel 3B Fiziksel Yerleştirme, Çarpışma, Sabitleme ve İki Elli İK Sistemi

> **📚 Belge Seti Navigasyonu (`docs/evrensel-fizik-ve-sabitleme/`):**
> - **DOK1 (Aktif):** [DOK1_HEDEF_VE_GEREKSINIMLER.md](DOK1_HEDEF_VE_GEREKSINIMLER.md) — *Hedef, Kilitlenen Kararlar (`Karar A1..A4`), Fiziksel Bağlayıcı Matrisi & Kabul Kriterleri (`AK-F01..AK-F22`)*
> - **DOK2:** [DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — *Mevcut Kod Debug ve Akış Raporu (Satır Numaralı Denetim & Kök Nedenler)*
> - **DOK3:** [DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — *Endüstri, Benzer Projeler ve Literatür Araştırması*
> - **DOK4:** [DOK4_ADIM_ADIM_GELISTIRME_PLANI.md](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — *Adım Adım Teknik Geliştirme ve Doğrulama Planı*
> - **Kardeş Mimari Seti:** [../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md](../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md) — *Modlanabilir Çekirdek Mimari & Katman Sözleşmeleri*

---

## 1. Problem Özeti ve Mimari Vizyon

Stratocraft'ın mevcut yapı ve yerleştirme sistemlerinde dört temel fiziksel-gerçekçilik açığı tespit edilmiştir (satır numaralı kod kanıtları için bkz. [DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):

1. **İç İçe Geçme ve Kısmi Çarpışma Açıkları:** Kalaslar birbirini yalnızca `Quaternion.Angle <= 18°` iken kontrol etmekte; dik/çapraz kalaslara, kütüklere, dikey direklere, kirişlere, merteklere, voksellere, mobilyalara ve şantiye iskelelerine/vinçlerine karşı tam `0°..360°` 3B Ayrık Eksen Teoremi (`SAT`) uygulanmamaktadır. Mobilyalarda ise `HingedDoor`, `WindowShutter` ve `WallTorchSconce` için erken `return true;` atlaması ve `ignoreFlatDecksAndRoof: true` bayrağı vardır.
2. **Zorla Hizalama (Forced Snap) & Özgür Açılı İnşa Eksikliği:** `TrySnapOntoInclinedRafterRoofPlane`, `TrySnapOntoHorizontalBeamDeck` ve `TrySnapOntoDirectPlank` oyuncunun seçtiği serbest yatay açıyı yok sayıp en yakın `seedIdx` ızgarasına ve `90°` adımlara kilitlemektedir. Oyuncu mevcut bir kalasın üstüne çapraz veya ince açılı ikinci bir tahtayı özgürce koyamamaktadır.
3. **Görünmez Bedava Bağ (`Free Pegged`) & Sıfır Kayma/Devrilme:** Tekil kalas, eğimli mertek ve örgü duvarlar yerleştirildiği anda `AddBondInternal(..., TimberJoineryKind.Pegged, ...)` ile çivi/kavela/halat/alet/animasyon olmadan havaya ve desteklere görünmez bağla kaynaklanmaktadır. Desteksiz konsol taşması, `CoM` devrilme torku ve eğik yüzeyde sürtünme kayması (`tan(theta) > mu_s`) tek `Sol Tık` bıraktığında çalışmamaktadır.
4. **Dünya-Hedefli İki Elli Sabitleme İK Eksikliği:** Çekiç veya mala ile yapılan aksiyonlar kamera uzayında salınım yapmaktadır; gerçek destek temas noktasına `+3 cm` dışarıda doğan 3B çiviye/kavelaya omuzdan kalkıp tam `nailHeadWorldPos` hedefine vuran iki elli `ApplyTwoBoneArmChain` sekansı bulunmamaktadır.

Bu belge seti, tek bir **`Evrensel Fiziksel Yerleştirme, Çarpışma ve Sabitleme Çekirdeği`** ile tüm yapısal parçaları (`RigidStructurePiece`), iç mekân eşyalarını (`InteriorFixture`), gevşek dünya parçalarını (`LoosePartPoint`), vokselleri ve şantiye lojistiğini tek ve tavizsiz bir fizik anayasası altında birleştirir.

---

## 2. Kilitlenen Kullanıcı Kararları (`Karar A1..A4`)

Aşağıdaki dört karar paketi kesinleşmiş olup hiçbir alt sistemde istisna veya kestirme atlama (`bypass`) eklenmeyecektir:

| Karar ID | Başlık | Kilitlenen Kural |
| :--- | :--- | :--- |
| **`Karar A1`** | **Özgür Bırakma + Yalnızca `[Ctrl]` ile Snap + `<= 2 mm` SAT** | Varsayılan yerleştirmede parça yüzey normaline düz oturur ve oyuncunun `[R]` (`15°` / `Shift+R` ince `5°` veya eğim) ile verdiği serbest açıyı korur; başka kalasın üstüne çapraz/açılı binebilir. Yalnızca **`[Ctrl]` basılıyken** yan kenar-kenara, uç-uca, paralel ve mertek hizalaması (`snap`) devreye girer. Her yerleştirme `0°..360°` tam 3B SAT geçidinden (`<= 2 mm` temas toleransı) geçer. |
| **`Karar A2`** | **3 Şartlı Sabitleme (`Hold LMB + [F]`) & Bağlayıcı Matrisi** | Tek `Sol Tık` **asla** görünmez bağ oluşturmaz; parça `RestingUnfastened` / `DynamicActive` olarak ağırlığıyla bırakılır. Sabitleme yalnızca **`Sol Tık Basılı Tut + [F]`** ile ve şu 3 şart aynı anda sağlandığında yapılır: (1) Gerçek temas yüzeyi (`1..N` destek noktası), (2) İki malzeme için uyumlu bağlayıcı, (3) El/kemer yuvasında gerekli alet. Taşa çivi çakılamaz (`ToolTrowel` + Harç veya taş keskisi + delik + dübel gerekir). Her temas noktası başına `1` bağlayıcı tüketilir ve görünür 3B çivi/ip/harç oluşur. |
| **`Karar A3`** | **Yaratıcı Mod (`[F4]`) & Ayrı `FreezePhysics` Şalteri** | Yaratıcı modda (`[F4]`) dahi tek `Sol Tık` gerçek ağırlık, `CoM` devrilmesi ve eğim kayması fiziğine uyar (`RestingUnfastened` / `DynamicActive`). `Sol Tık Basılı Tut + [F]` çanta envanter kontrolü yapmadan tüm temas noktalarına tam çekiç/mala animasyonuyla sabitleme uygular. Sahne testleri için ayrıca bağımsız bir `FreezePhysics` (Fizik Dondur) şalteri bulunur. |
| **`Karar A4`** | **Dünya-Hedefli Gerçek İki Elli İK Sabitleme Sekansı** | `Hold LMB + [F]` sırasında sol el parçayı yerinde sabit tutarken her destek temas noktası `k` üzerinde `+3 cm` dışarıda 3B çivi/kavela doğar; sağ el kemerden aleti (`ToolStoneHammer`, `ToolTrowel` vb.) çeker ve `3` vuruşta omuzdan kalkıp **tam `nailHeadWorldPos` noktasına** iner (her vuruşta `1 cm` batar, kıymık/ses çıkarır), tüm noktalar bitince aleti kemere koyup normal tutuşa döner. |

---

## 3. Teknik Gereksinimler ve Sistem Kuralları

### 3.1. Gereksinim 1 — Sıfır İç İçe Geçme (`Universal3DSatGate`)

Tüm yerleştirme akışları (kalas, saz, kütük, direk, kiriş, mertek, dal örgü, iç mekân mobilyası, şömine/baca, taş/odun/saman gevşek parçaları, iskele ve vinç) fiziksel pozlama öncesinde ve sonrasında ortak bir **`Universal3DSatGate`** denetiminden geçmelidir:

- **Tam `0°..360°` 3B SAT Kapsamı:**
  - `OBB-OBB`: İki yönlendirilmiş kutunun `15` ayrık ekseni (`3` eksen $A$, `3` eksen $B$, `9` çapraz çarpım $A_i \times B_j$, paralel eksenlerde dejenere çapraz koruma $\epsilon = 10^{-5}$).
  - `OBB-Cylinder` / `OBB-Capsule`: Dikey/yatay/eğik silindirik kütük, direk, kiriş ve mertekler için segment-OBB en yakın nokta mesafesi ile gerçek yarıçap $r = \text{DiameterM} \cdot 0.5$ çarpışması (yalnızca küre yaklaşımı değil!).
  - `OBB-Voxel`: `worldChunks` katı voksel ızgarasına karşı alt/üst/yan yüzey örneklemesi.
- **Sıfır İstisna İlkesi:**
  - Mevcut kodda bulunan `Quaternion.Angle > 18f` atlaması kaldırılır; `89°`, `45°` veya `15°` açıyla kesişen kalaslar birbiriyle tam çarpışır (üstüne konuyorsa üst yüzeye temas ederek oturur, aynı hacmi delemez).
  - Mobilya yerleştirmede `HingedDoor`, `WindowShutter` ve `WallTorchSconce` için erken `return true;` muafiyeti kaldırılır; kapı ve kepenk yalnızca açıklığın net geometrisini (`clearSpan`, `clearHeight`) ölçerek çerçeveye `<= 2 mm` oturur, yan direklere veya kütük duvarlara saplanamaz.
  - `ignoreFlatDecksAndRoof: true` istisnası kaldırılır; mobilyalar ve şömine bacaları kat döşemelerini veya eğik çatı kalaslarını delip geçemez (baca çıkışı için önce/anında geçit deliği yoksa veya taşıyıcı kirişe denk geliyorsa kırmızı hayaletle engellenir).
  - Şantiye iskeleleri (`ModularScaffoldingModule`) ve palanga/vinçler (`PulleyCraneRecord`) yerleştirilirken mevcut yapı elemanları, vokseller ve diğer istasyonlarla OBB çarpışma testine girer.
- **Temas Toleransı ve Çözünürlük:**
  - İki katı hacim arasındaki maksimum kabul edilebilir içe sızma (penetrasyon) **`<= 2 mm` (`0.002 m`)** ile sınırlandırılır.
  - Yüzeye doğru nişan alındığında hayalet pozisyon yüzey normali $\hat{n}$ boyunca **`+0.001 m .. +0.002 m` temas boşluğu** bırakacak şekilde yüzey dışına itilir. İtme sonrasında hâlâ başka bir katı ile `> 2 mm` hacimsel kesişim kalıyorsa hayalet **kırmızı** renkte gösterilir ve yerleştirme engellenir.
  - **Sıfır GC Tahsisi:** Tüm SAT aday sorguları uzamsal ızgara / mesafe filtresi ve yığın/ön-ayrılmış tamponlar (`stackalloc` / `ArrayPool` değil, sınıf içi yeniden kullanılabilir sabit tamponlar) ile `0 B/kare` tahsisle çalışır.

### 3.2. Gereksinim 2 — Varsayılan Özgür Açılı Koyma + Yalnızca `[Ctrl]` ile Hizalama (`Snap`)

| Kontrol / Girdi | Varsayılan Mod (`[Ctrl]` Bırakılı) | Hizalama Modu (`[Ctrl]` Basılı) |
| :--- | :--- | :--- |
| **Yüzey Oturumu** | Işın-yüzey (`Voxel`, `Plank`, `Rafter`, `Beam`, `Log`, `Post`, `Fixture`) temas noktasına yüzey normali $\hat{n}$ doğrultusunda düz oturur (`<= 2 mm` temas). | Aynı yüzey normalini korur + en yakın referans kenar/eksen düzlemine kenetlenir. |
| **Yatay Açı (`[R]`)** | `[R]` ile serbest yatay dönüş (`15°` adım; `[Shift+R]` ile `5°` ince açı veya eğim modu). Mevcut kalasın üstüne `30°`, `45°`, `90°` çapraz/açılı ikinci katman tahta **özgürce** yerleştirilebilir! | En yakın komşu kalas/mertek/kiriş/duvar yönelimine paralel (`0°`) veya dik (`90°`) hizalanır; `seedIdx` ızgara adımı (`boardSize.x + 0.002m`) devreye girer. |
| **Pozisyon Kaydırma** | Nişangâh ışınının gerçek dünya temas noktası (`rayHitPt`) kesintisiz takip edilir; hiçbir ızgara kuantalaması zorlanmaz. | Kenar-kenara (`side-by-side`), uç-uca (`end-to-end`), mertek açıklığına paralel veya kiriş üstü sıra hizalaması (`snap`) aktifleşir. |
| **Eğim (`[Shift+R]` / Yüzey)** | Serbest yüzey/zeminde `[Shift+R]` ile kalas eğimi ayarlanabilir; eğik mertek veya rampa üstüne konduğunda yüzey normaline tam düz oturur. | Mertek/kiriş eksen düzlemine açısal hatasız (`0.00°`) paralel kilitlenir. |

### 3.3. Gereksinim 3 — Tek `Sol Tık` = Sabitsiz Fiziksel Bırakma (`RestingUnfastened` / `DynamicActive`)

Görünmez bedava bağ (`Pegged` oto-kaynak) tamamen kaldırılır. Oyuncu elindeki/omzundaki parçayı tek **`Sol Tık`** ile bıraktığında (veya `Sol Tık Basılı Tut` yapıp `[F]`'ye basmadan bıraktığında):

1. **Bağ Durumu:** Parça için hiçbir çivi/kavela/halat/harç bağı oluşturulmaz; yalnızca temas ettiği yüzeylerle `TimberJoineryKind.FrictionOnly` (`FrictionOnlySpec`: $\sigma_t = 0\text{ Pa}$, $c = 0\text{ Pa}$, $\mu = 0.40$) temas kaydı tutulur.
2. **Gerçek Denge & Eğim Kontrolü:** Bırakıldığı anda (ve altındaki destek kırıldığında/kaydığında) fizik çekirdeği şu üç testi uygular:
   - **Destek Çokgeni & Kütle Merkezi (`CoM`):** Parçanın temas noktalarının yatay ($XZ$) düzlemindeki dışbükey zarfı (destek poligonu / destek çizgisi) hesaplanır. `CoM` bu çokgenin dışındaysa (örneğin bir kirişin/masanın kenarından ağırlık merkezi taşacak şekilde yarım bırakılmışsa) parça `DynamicActive` durumuna geçerek **gerçek devrilme torku** ($\vec{\tau} = (\vec{p}_{\text{CoM}} - \vec{p}_{\text{pivot}}) \times \vec{F}_g$) ile döner ve düşer.
   - **Eğim Kayması ($\tan\theta > \mu_s$):** Parçanın oturduğu temas düzleminin eğim açısı $\theta$ için $\tan\theta > \mu_{\text{eff}}$ koşulu sağlanıyorsa (örneğin `30°..35°` eğik çatı merteğinin üzerine çivisiz bırakılan kalas: $\tan 30^\circ \approx 0.577 > \mu = 0.40$), parça statik kalmaz; `DynamicActive` uyanarak eğim aşağı kayıp yere düşer!
   - **Kararlı Statik Duruş (`RestingUnfastened`):** Zemin/yüzey düz ($\tan\theta \le \mu_{\text{eff}}$) ve `CoM` destek çokgeni içindeyse parça kendi ağırlığıyla `RestingUnfastened` durumunda durur. Altındaki destek parçası sökülürse, kırılırsa veya başka bir dinamik cisim ona çarparsa `DynamicActive` olarak uyanır.
3. **Eşya & İstasyon Fiziği:** Yalnızca kalas/kütük değil; masa, sandık, yatak, tezgâh gibi `InteriorFixture` nesneleri de üzerinde durdukları döşeme/zemin kırıldığında veya desteksiz kaldığında düşecek şekilde destek takibine bağlanır.
4. **Yaratıcı Mod (`[F4]`) Dahil:** Yaratıcı modda tek `Sol Tık` yine `RestingUnfastened` / `DynamicActive` olarak bırakılır (kayma ve devrilme çalışır); yalnızca sahne dondurma testi gerekiyorsa ayrı **`FreezePhysics`** şalteri açılır.

### 3.4. Gereksinim 4 — `Sol Tık Basılı Tut + [F]` = 3 Şartlı Fiziksel Sabitleme & Temas Başına Maliyet

Oyuncu parçayı yerleştirme konumuna getirip **`Sol Tık`'a basılı tutarken** (parçayı yerinde tutma fazı) **`[F]`** tuşuna bastığında (veya basılı tutma penceresinde `[F]` tetiklendiğinde) sabitleme doğrulayıcısı çalışır.

#### 3.4.1. Üç Zorunlu Şart
1. **Şart 1 — Gerçek Destek Temas Yüzeyi (`1..N` Temas Noktası):** Parçanın temas ettiği katı yüzey/destek elemanlarıyla en az `1` gerçek temas noktası ($d_{\text{gap}} \le 2\text{ mm}$) bulunmalıdır. Havada sabitleme (`air-nailing`) kesinlikle reddedilir.
2. **Şart 2 — Malzeme Çiftine Uyumlu Bağlayıcı (`Material × Substrate × Fastener`):** Parçanın malzemesi ile temas ettiği her destek yüzeyinin malzemesi için geçerli fiziksel bağlayıcı envanterde bulunmalıdır (Yaratıcı Mod `[F4]` hariç).
3. **Şart 3 — El veya Kemer Yuvalarında Gerekli Alet:** Seçili bağlayıcı türü bir alet gerektiriyorsa, oyuncunun elinde veya kemer (`hotbar / holster`) yuvalarından birinde ilgili alet bulunmalıdır.

#### 3.4.2. Tam Bağlayıcı, Alet ve Söküm Matrisi (`Karar A2`)

| Bağlayıcı Türü (`FastenerKind`) | Üretim / Kaynak | Gerekli Alet (El/Kemer) | Uyumlu Malzeme Çiftleri (`Parça -> Destek`) | Mekanik Dayanım & Kısıtlar | `[K]` / Söküm Sonucu |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Tahta Çivi / Kavela (`WoodenPeg`)** | **0 Demir!** Dal veya yonga/kamadan bıçak/balta ile yontulur. | `ToolStoneHammer` (Taş Çekiç / Tokmak) veya Demir Çekiç | `Ahşap -> Ahşap` (kalas, direk, kiriş, mertek, kütük) | Metal çiviye göre daha düşük kesme ve çekme dayanımı ($\sigma_t, c$); ağır kar yükünde veya yüksek torkta ilk kırılan bağdır. | **Kırılarak yok olur (`0` iade).** |
| **Dövme Demir Çivi (`WroughtIronNail`)** | Tier 1 demircilik (`Bloomery` / örs üretimi) | `ToolStoneHammer` / Demir Çekiç | `Ahşap -> Ahşap` (kalas, mertek, kiriş, direk, mobilya montajı) | Yüksek kesme/çekme/burulma direnci; çatı ve çok katlı yüklerde güvenilir bağ. | **Sağlam (`WroughtIronNail`) veya eğilmiş (`BentIronNail` — örste düzeltilebilir) olarak geri düşer.** |
| **Bitki Lifi / Halat (`PlantFiber` / `Rope`)** | Doğa toplama / lif örme | **Aletsiz (İki El)** | `Saz/Dal -> Ahşap/Dal/Sırık` (saz demeti, dal örgü, iskele bağlama, sırık) | İnce çekme bağı; ateşe/yanmaya ve kesici bıçak/balta hasarına karşı dayanıksızdır. | Çoğunlukla lif artığı veya kesilerek çözülür (düğüm çözülürse kısmi iade). |
| **Geometrik Ahşap Kertik (`GroovedChannel` / `SaddleNotch` / `Dovetail`)** | Önceden balta ile açılmış geometrik oluk/eyer/kuşağzı | Önceden Balta ile Oyulmuş (yerleştirirken ekstra çivi istemez; zıvana/kavela eklenebilir) | `Kütük -> Direk Oluk / Eyer Kertik / Zıvana` | Tam geometrik kilit (basınç/yanal sürtünme kilidi). | Kütük/parça bütün geri alınır; yuva geometrisi korunur. |
| **Taş Keskisi Deliği + Tahta Dübel/Kama** | Taşta keskiyle açılan yuva + ahşap kama/dübel | Keski (`ToolMicroChisel`) + Çekiç | `Ahşap -> Taş / Kaya` (ankraj) | Doğrudan taşa çivi çakılamadığı için delik + genleşen kama ile mekanik sıkıştırma sağlar. | Dübel çıkarılır/kırılır, delik taşta kalır. |
| **Samanlı Kil / Kireç Harcı (`CobMud` / `LimeMortar`)** | Harç teknesi / kil topağı | **`ToolTrowel` (Mala)** | `Taş/Tuğla -> Taş/Tuğla` ve `Ahşap/Örgü -> Taş` | **Yaş/taze halde düşük dayanım** (`CureRatio01` kuruma eğrisi); kuruduğunda tam taş/kâgir dayanımına ulaşır. | Harç kuruduysa sökümde kırılır (moloz/toz), blok geri alınabilir. |

> [!IMPORTANT]
> **Taşa Çivi İmkânsız Kuralı:** `Ahşap -> Taş` veya `Taş -> Taş` bağlantı arayüzüne çivi (`WoodenPeg` / `WroughtIronNail`) çakılmaya çalışıldığında sistem **kesin olarak reddeder**; kıvılcım / çivi eğilmesi geri bildirimi ve net HUD uyarısı (`"Taşa doğrudan çivi çakılamaz! Mala + Harç veya Keski + Tahta Dübel kullanın."`) verir.

#### 3.4.3. Temas Başına Maliyet & Tek Nokta Burulma Fiziği
- **Temas Noktası Sayımı:** Parça yerleştirildiği anda altındaki/yanındaki destek objeleriyle olan gerçek temas yamaları (`ContactPatch`) tekilleştirilerek sayılır (`N >= 1`). Örneğin iki merteğe basan bir çatı kalasında `N = 2` gerçek temas noktası vardır.
- **Tüketim Kuralı:** Sabitleme sırasında **her gerçek destek temas noktası başına `1` adet** bağlayıcı tüketilir (`2` mertek teması = `2` çivi veya `2` kavela).
- **Görünür 3B Bağlayıcı:** Her temas noktasının tam yüzeyinde 3B çivi başı, kavela pimi, ip/lif sargısı veya harç derz dolgusu görsel olarak oluşturulur (Shader LUT / `SharedVoxelMaterial` üzerinden `0` yeni VRAM dokusu ile).
- **Kısmi Envanter & Tek Nokta Moment (`Torsion`):** Oyuncunun cebinde yalnızca `1` çivi varsa sistem **ilk temas noktasını** sabitler, ikinci nokta sabitsiz kalır. Tek bir temas noktasından çivili kalan uzun bir kalas (veya tek çivili direk/kalas), `CoM` çivi noktasından uzaksa **çivi ekseni etrafında gerçek dönme momentine (`torsion` / sarkaç dönmesi)** açık kalır ve ağırlığıyla döner/sarkar!

### 3.5. Gereksinim 5 — Gerçek Dünya-Hedefli İki Elli İK Animasyonu (`Hold LMB + [F]`)

Sabitleme anında kamera uzayındaki sabit bir salınım yerine, oyuncunun el ve kolları doğrudan dünya koordinatlarındaki gerçek parça ve çivi hedeflerine kilitlenir:

1. **Tutma Fazı (`Hold LMB`):** Sol el (`_leftArmShoulderPivot -> _leftElbowPivot -> _leftWristPivot`) `ApplyTwoBoneArmChain` ile bırakılmak üzere konumlanan parçanın dünya tutuş noktasına uzanır ve parçayı yerinde bastırır.
2. **Çivi/Kavela Doğumu:** Sabitlenecek ilk gerçek temas noktası `k` üzerinde, yüzey normali boyunca **`+3 cm` (`0.030 m`) dışarı çıkıntılı** 3B çivi/kavela nesnesi belirir (`nailTipWorldPos` temas yüzeyinde, `nailHeadWorldPos = nailTipWorldPos + n * 0.03f`).
3. **Alet Çekme:** Sağ el kemer (`holster`) yuvasından gerekli aleti (`ToolStoneHammer` veya `ToolTrowel`) çeker.
4. **3 Vuruşlu Çakma Döngüsü (Çivi/Kavela):**
   - Sağ el omuz hizasına kalkar (`windup`), ardından **`nailHeadWorldPos` dünya noktasına** tam İK hedeflemesiyle iner (`strike`).
   - Toplam `3` vuruş yapılır; her vuruşta çivi yüzey normali boyunca **`1 cm` (`0.010 m`) içeri batar** (`+3 cm -> +2 cm -> +1 cm -> 0 cm` gömülü baş), her vuruşta kıymık/metal darbe parçacığı ve vuruş sesi üretilir.
   - Taş-harç bağlantısında sağ el `ToolTrowel` (Mala) ile temas derzi boyunca harç sürme/sıvama yayı çizer.
   - Bitki lifi/halat bağlantısında iki el temas noktası çevresinde düğüm/sargı hareketi yapar.
5. **Çoklu Temas Geçişi & Bitiş:** Nokta `k` tamamlanınca bir sonraki gerçek temas noktası `k+1`'e geçilir. Tüm temas noktaları (veya envanterdeki bağlayıcı sayısı) tamamlandığında sağ el aleti kemer yuvasına geri koyar ve normal el/kalas tutuşuna döner.

### 3.6. Gereksinim 6 — Yaratıcı Mod (`[F4]`) ve Fizik Dondurma Şalteri (`Karar A3`)

- **Yaratıcı Mod (`[F4]`):**
  - Malzeme/bağlayıcı envanter adedi ve alet sahipliği şartı atlanır (`∞` stok, aletsiz sabitleme izni).
  - **Ancak fiziksel davranış korunur:** Tek `Sol Tık` yine bağsız (`RestingUnfastened` / `DynamicActive`) bırakır; `CoM` dışarıdaysa devrilir, eğim $\tan\theta > \mu_s$ ise kayar.
  - `Sol Tık Basılı Tut + [F]` tüm gerçek temas noktalarına çanta kontrolü yapmadan tam iki elli çekiç/mala İK animasyonuyla (`3` vuruş/nokta) sabitleme yapar.
- **Bağımsız `FreezePhysics` Şalteri:**
  - Mimarî/görsel test veya özel sahne düzenleme için Yaratıcı Moddan bağımsız bir `FreezePhysics` anahtarı (ayrı tuş / geliştirici şalteri) bulunur. Açıkken parçalar dondurulmuş statik konumda kalır; kapatıldığında birikmiş bekleyen parçalar yeniden statik/dinamik denge çözücüsünden geçirilir.

---

## 4. Kabul Kriterleri Matrisi (`AK-F01..AK-F22`)

| ID | Kategori | Kabul Kriteri (Doğrulanabilir Ölçüt) |
| :--- | :--- | :--- |
| **`AK-F01`** | 3B SAT | Kalas, direk, kütük, kiriş ve mertek yerleştirmede herhangi iki katı eleman arasındaki maksimum içe geçme (penetrasyon) her açıdan (`0°..360°`) **`<= 2 mm` (`0.002 m`)** olmalıdır. |
| **`AK-F02`** | 3B SAT | Çapraz (`45°`, `90°`, `15°`) kesişen iki kalas birbirinin içinden geçmez; yüzey normaline itildiğinde üst yüzeye `<= 2 mm` temasla oturur veya hacimsel çakışma varsa kırmızı hayaletle reddedilir. |
| **`AK-F03`** | 3B SAT | Kalas ve kütükler yalnızca diğer kalaslarla değil; dünya vokselleri (`worldChunks`), mobilyalar (`InteriorFixture`), gevşek taş/odun (`LoosePartPoint`), iskele (`ModularScaffoldingModule`) ve vinçlerle (`PulleyCraneRecord`) tam SAT testine girer. |
| **`AK-F04`** | Mobilya SAT | `HingedDoor`, `WindowShutter` ve `WallTorchSconce` erken `return true;` muafiyeti kaldırılır; kapı/kepenk yalnızca ölçülen açıklığa `<= 2 mm` toleransla sığıyorsa izin verilir, duvar/kütük/döşeme delmesi engellenir. |
| **`AK-F05`** | Mobilya SAT | `DoesObbIntersectStructuralTimber` içindeki `ignoreFlatDecksAndRoof: true` kaldırılır; mobilya ve bacalar kat döşemesini veya eğik çatıyı delip geçemez. |
| **`AK-F06`** | Özgür Açı | Varsayılan (`[Ctrl]` basılı değil) kalas/parça yerleştirmede hiçbir zorla ızgara/kenar atlaması (`seedIdx` snap) çalışmaz; parça nişangâh yüzey normaline düz oturur ve oyuncunun `[R]` (`15°` / `5°`) + `[Shift+R]` eğimini birebir korur. |
| **`AK-F07`** | Özgür Açı | Varsayılan modda bir kalasın üst yüzeyine çapraz (`30°..90°`) ikinci bir kalas serbest açıyla yerleştirilebilir. |
| **`AK-F08`** | `[Ctrl]` Snap | Yalnızca `[Ctrl]` tuşu basılı tutulduğunda kenar-kenara, uç-uca, paralel/dik ve mertek açıklığına `0.00°` hizalama (`snap`) aktifleşir; `[Ctrl]` bırakıldığı karede serbest moda geri döner. |
| **`AK-F09`** | Bedava Bağ Yok | Tek `Sol Tık` ile bırakılan hiçbir kalas, mertek, örgü duvar veya gevşek parça `Pegged` veya başka bir dayanımlı bağla otomatik bağlanmaz (`BondCount == 0` veya yalnızca `FrictionOnly`). |
| **`AK-F10`** | CoM Devrilme | Tek `Sol Tık` ile düz bir kiriş/masa kenarından kütle merkezi (`CoM`) destek çokgeni dışına taşacak şekilde bırakılan kalas/parça `DynamicActive` uyanır ve devrilme torkuyla aşağı düşer. |
| **`AK-F11`** | Eğim Kayması | Tek `Sol Tık` ile `30°..35°` eğimli bir çatı merteği üzerine bırakılan sabitsiz kalas ($\tan\theta > \mu = 0.40$) sabit kalmaz, `DynamicActive` olup eğim boyunca kayar ve yere düşer. |
| **`AK-F12`** | Sürtünme Duruş | Düz ve dengeli zemine (`tan(theta) <= 0.40`, `CoM` destek içi) tek `Sol Tık` ile bırakılan kalas `RestingUnfastened` olarak durur; altındaki destek kırıldığında veya başka bir dinamik cisim çarptığında anında uyanır. |
| **`AK-F13`** | Destek & Eşya | Altındaki döşeme kalası/kirişi kırılan veya sökülen `InteriorFixture` (masa, sandık, yatak, tezgâh vb.) havada asılı kalmaz, yerçekimiyle düşer. |
| **`AK-F14`** | 3 Şartlı Bağ | `Sol Tık Basılı Tut + [F]` yalnızca (1) gerçek temas (`>= 1`), (2) uyumlu bağlayıcı stoğu, (3) el/kemerde gerekli alet varsa çalışır; eksiklikte nedenini net Türkçe uyarıyla bildirir. |
| **`AK-F15`** | Tahta vs Demir | `WoodenPeg` (0 demir) `Ahşap -> Ahşap` bağlantıda `WroughtIronNail`'den düşük kesme/çekme kapasitesine sahiptir ve `[K]` sökümünde `0` iade ile kırılır; `WroughtIronNail` sökümde sağlam veya `BentIronNail` olarak geri düşer. |
| **`AK-F16`** | Taşa Çivi Yasağı | `Ahşap -> Taş` veya `Taş -> Taş` temas noktasına çivi (`WoodenPeg` / `WroughtIronNail`) ile `Hold LMB + [F]` reddedilir; kıvılcım/red geri bildirimi verir ve harç+mala veya keski+dübel ister. |
| **`AK-F17`** | Taş & Harç | `Taş/Tuğla -> Taş/Tuğla` sabitlemesi yalnızca `Harç + ToolTrowel (Mala)` ile yapılır; taze harç düşük dayanımlı başlayıp `CureRatio01` kuruma ilerledikçe tam kâgir dayanımına erişir. |
| **`AK-F18`** | Temas Maliyeti | İki mertek üzerine basan bir kalas `Hold LMB + [F]` ile sabitlendiğinde tam `2` adet çivi/kavela tüketir ve her iki mertek kesişim noktasında görünür 3B çivi başı oluşturur. |
| **`AK-F19`** | Tek Çivi Burulması | İki desteği olan bir kalas yalnızca `1` çivi ile tek noktadan sabitlenirse (`1` çivi stoğu), serbest ucu yerçekimi altında sabitlenen çivi ekseni etrafında dönme momentiyle (`torsion`) sarkar/döner. |
| **`AK-F20`** | Dünya-Hedefli İK | `Hold LMB + [F]` sırasında sol el parçayı tutar, temas noktasında `+3 cm` dışarıda 3B çivi doğar, sağ el kemerden çekici çekip `3` vuruşta tam `nailHeadWorldPos` noktasına iner (her vuruş `-1 cm`), bitince çekici kemere koyar. |
| **`AK-F21`** | Yaratıcı & Dondur | `[F4]` Yaratıcı Modda tek `Sol Tık` yine kayma/devrilme fiziğine uyar; `Hold LMB + [F]` çanta kontrolü olmadan tam çekiç/mala animasyonuyla sabitler; bağımsız `FreezePhysics` şalteri sahneyi dondurup çözebilir. |
| **`AK-F22`** | Bütçe & Kalite | Tüm yeni SAT, temas poligonu ve İK hesaplamaları kararlı durumda `0 B/kare` GC Alloc, `< 16.0 MB` kaplama VRAM bütçesi ve `0 Error / 0 Warning` derleme şartını korur. |
