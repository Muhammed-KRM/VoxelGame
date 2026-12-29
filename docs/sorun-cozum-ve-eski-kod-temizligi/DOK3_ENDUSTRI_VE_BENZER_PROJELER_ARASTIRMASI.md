# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)

[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **DOK3: Endüstri ve Literatür Araştırması** | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **Bağlı Denetim, Kod Analizi ve Mimari Karar Kaynakları:**
> - **Hedefler ve Kabul Kriterleri (`IP-1..IP-5`, `AK-01..AK-25`):** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **Doğrulanmış Mevcut Kod Kök Nedenleri (`File:Line`):** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **Mimari Karar Günlüğü (`DEC-01..DEC-05`):** [`DECISIONS.md`](../../DECISIONS.md)
> - **Birleşik Ön Denetim Raporu:** [`SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md`](../SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md)

---

## 0. Araştırma Metodolojisi ve Kaynak Doğrulama Sınıflandırması

Bu doküman, `DOK2`'de kök nedenleri kanıtlanan **5 kırık altsistemi** (`25` PlayTest sorunu) kalıcı ve yamalanmasız biçimde çözmek için oyun motoru mimarisi, açık kaynak referans uygulamalar, birinci-şahıs şantiye/hayatta kalma oyunları ve inşaat/malzeme mühendisliği literatüründe yapılan canlı tarama bulgularını sentezler.

Epistemik şeffaflık ilkesi gereği kullanılan tüm referanslar **doğrudan alan-doğrulanmış birincil kaynaklar** ile **ikincil standart/oyun mekaniği atıfları** olarak iki katmanda ayrıştırılmıştır:

| Kaynak Sınıfı | Doğrulanan Alan / Kurum | İncelenen Teknik Kapsam |
| :--- | :--- | :--- |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** *(Host-Verified Origins)* | `docs.unity.com` / `docs.unity3d.com` (`6000.0`) | `Physics.Raycast`, `Camera.ViewportPointToRay`, `QueryTriggerInteraction.Ignore`, `Mesh.MarkDynamic`, `TrailRenderer.Clear` |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** | `discussions.unity.com` (`t/.../913597`) | Tekil merkezi etkileşim raycast katmanlama (`LayerMask`) ve oklüzyon mimarisi |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** | `github.com` | `retroplasma` (Unity yerel-uzay Ray-OBB slab kesişimi), `kkkyloo/MeleeWeaponTrail` (klasik iz hataları), `xuwupeng2000/procedural-slash-vfx` (Unity `6000.6.7f1` / URP `17.6.0`), `gitEllE-if/water_terrain_simulation`, `vinzphenix/Bingham_fluid`, `0x7b1/cellular-automata-fluid-simulation` |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** | `wiki.vintagestory.at` | `Pit Kiln`, `Beehive Kiln`, yağmur sıfırlama kuralı, `10 L` kova/fıçı dünya etkileşimi ve `Off-hand (X)` tek-el ayrımı |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** | `civilizationrebuild.com` & `en.wikipedia.org` (`Brick_clamp`) | `%70` kil / `%30` kum karışımı, kumlanmış ahşap kalıp, gölge kurutma rafı (`%20-30 -> %5` nem), `Brick Clamp` çamur sıvama, `100-204°C` su buharı patlaması (`water-smoking`) ve `950-1050°C` pişirim |
| **Doğrudan Alan-Doğrulanmış Birincil Kaynaklar** | `medievaldynastywiki.com` | Ağırlık limitli soyut çanta envanteri (`kg` stack modeli — karşıt tasarım vakası) |
| **İkincil Literatür, Standart ve Yama Atıfları** *(Secondary Citations)* | *Green Hell* & *Sons of the Forest* (`Patch 05`) | Çantaya girmeyen fiziksel çamur tuğlası/kütük taşıma kilidi; `Log Storage` dünya rafları ve `Patch 05` atomik el/yerleştirme geçiş dersi |
| **İkincil Literatür, Standart ve Yama Atıfları** | `ASTM C143 / C31` & `ACI 347` (`Table 5.4`) | `3` kademe × `25` darbe `16 mm × 610 mm` yuvarlak uçlu demir şişleme çubuğu konsolidasyonu ve yük taşıyan/taşımayan kalıp söküm süreleri |

---

## 1. Tek Yetkili Merkezi Artı-İşareti (`+`) Raycast Mimarisi (Unity 6 — `DEC-01`)

**İlgili Sorunlar:** `#1, #2, #3, #4, #5, #6, #7, #18, #25` · **İş Paketi:** `IP-1`

### 1.1. Neden Koni (`dot >= 0.82..0.88`) ve Mesafe (`FindNearest*`) Modelleri Yoğun Şantiyede Çöker?

`DOK2 §2.1`'de kanıtlandığı üzere mevcut sistemde `9` ayrı koni ve mesafe tarayıcısı aynı karede yarışmaktadır. Geometrik olarak nokta çarpımı eşiği $\cos\theta = d_{\text{dot}}$ kullanıldığında, $D$ mesafesindeki yanal yakalama yarıçapı doğrusal olarak büyür:

$$r_{\text{hata}}(D) = D \cdot \tan(\arccos(d_{\text{dot}}))$$

`dot = 0.82` ($\theta \approx 34.9^\circ$) için $D = 3.0\text{ m}$ mesafede ışın merkezinden **$r_{\text{hata}} \approx 2.09\text{ m}$** uzaktaki bir kalıp, kapı veya istasyon tetiklenir! Şantiye gibi kalıp, kurutma rafı, tuğla yığını, kapı ve yerdeki malzemenin `20–40 cm` aralıklarla yan yana durduğu bir ortamda açısal koni veya `sqrMagnitude` taraması kaçınılmaz olarak yanlış hedef seçer ve duvar arkası sızıntısı (`occlusion bleed`) üretir.

### 1.2. Unity 6 Endüstri Standardı: Tekil Oklüzyon-Birleşik Merkezi Işın

Birincil Unity 6 dokümantasyonu (`docs.unity3d.com/6000.0/Documentation/ScriptReference/Physics.Raycast.html`) ve Unity etkileşim mimarisi tartışmalarında (`discussions.unity.com/t/interaction-system-using-raycasts/913597`) kabul gören kanonik birinci-şahıs hedefleme deseni **Tek Yetkili Merkezi Işın (`Single-Authority Central Raycast`)** modelidir:

1. **Tam Ekran Merkezi Işın Üretimi:**
   - Kare başına (`Update` başında, HUD ve tuş okumalarından önce) yalnızca bir kez `Ray ray = playerCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));` üretilir.
2. **Birleşik Katman Maskesi (`Combined LayerMask`) ve Öz-Çarpışma Dışlaması:**
   - `Physics.Raycast(ray, out RaycastHit physHit, maxReachM, WorldOcclusionMask | InteractableMask, QueryTriggerInteraction.Ignore)` tek çağrıda koşturulur.
   - `Player`, `HeldItem` / `FirstPersonCarryProxy` ve tetikleyici (`Trigger`) hacimleri maskeden kesin olarak dışlanır; böylece oyuncunun elinde taşıdığı tuğla veya kova kendi nişan ışınını asla körlemez.
   - Katı voksel arazi ve yapı duvarları `WorldOcclusionMask` içinde yer aldığından, bir duvarın arkasındaki nesnenin mesafesi $t_{\text{nesne}} > t_{\text{duvar}}$ olacağı için doğal olarak elenir (**sıfır duvar arkası etkileşim**).

### 1.3. Collider'sız Veri-Odaklı Varlıklar ve Küçük Yerdeki Eşyalar İçin İki Kanıtlanmış Desen

Stratocraft'ta `U4` istasyonları, iç mekân mobilyaları, paletler ve yerdeki eşyaların bir kısmı performans için saf C# struct dizilerinde tutulmaktadır. Endüstride küçük veya veri-odaklı nesneleri **sıfır koni sızıntısıyla** aynı merkezi ışın yarışına sokmak için iki deterministik yöntem kullanılır:

- **Desen A — Birincil Oklüzyon Mesafesiyle Sınırlı `InteractableProxy` Alt Çarpıştırıcısı:** Küçük dünya eşyasına yalnızca fiziksel zarfını saran ince bir `BoxCollider` (`Interactable` katmanında) verilir; ışın menzili katı dünya vuruşuyla (`tWorldOccluder`) üstten sınırlandırılır.
- **Desen B — Yerel Uzayda Analitik 3B OBB Slab Kesişimi (`retroplasma` Unity Ray-OBB Gist — `github.com/retroplasma/609a18fe1a71df2706751b7f43ff113f`):**
  Dünya uzayındaki merkezi ışın, hedef varlığın ters dönüşümüyle (`Transform.InverseTransformPoint` / `InverseTransformDirection` veya saf kuaterniyon eşleniği $q^{-1}$) varlığın yerel eksen hizalı uzayına taşınır ve Kay-Kajiya / Smits slab algoritmasıyla (`Bounds.IntersectRay(localRay, out float tEnter)`) test edilir:
  $$\mathbf{o}_{\text{local}} = R^T (\mathbf{o}_{\text{world}} - \mathbf{c}), \qquad \mathbf{d}_{\text{local}} = R^T \mathbf{d}_{\text{world}}$$
  Eğer $0 \le t_{\text{enter}} \le \min(\text{MaxReach}_k, t_{\text{physHit}})$ ise aday geçerlidir; tüm fiziksel ve veri-odaklı adaylar arasından **en küçük $t_{\text{enter}}$** değerine sahip tekil nesne `CurrentHit` seçilir.

```mermaid
flowchart LR
    V["ViewportPointToRay(0.5, 0.5, 0)"] --> P["1. Physics.Raycast (WorldOcclusion | Interactable, IgnoreTriggers, Exclude Player/HeldItem)"]
    P --> TMax["tBound = physHit ? physHit.distance : MaxReachM"]
    TMax --> OBB["2. Veri-Odaklı 3B OBB Slab Yarışı (localRay -> Bounds.IntersectRay, tEnter < tBound)"]
    OBB --> Win["Tekil Kazanan: SingleCrosshairRaycaster.CurrentHit (En Küçük Pozitif t)"]
    Win --> HUD["HUD Prompt = f(CurrentHit)"]
    Win --> Keys["[E] / [K] / [RMB] = Yalnızca CurrentHit"]
```

> **Stratocraft Çıkarımı (`IP-1`):** HUD metni ve `[E]`/`[K]`/`[RMB]` eylemleri aynı karede üretilmiş tek bir `SingleCrosshairRaycaster.CurrentHit` kaydını tükettiğinde `#18` (HUD-eylem uyuşmazlığı) ve `#1..#7` (bakmadan etkileşim) matematiksel olarak imkânsız hale gelir (`0 B/kare` GC).

---

## 2. URP 17 Dinamik Kılıç Savurma İzi (Weapon Slash Trail) Yaşam Döngüsü (`#19`)

**İlgili Sorun:** `#19` · **İş Paketi:** `IP-1`

### 2.1. Klasik Açık Kaynak İz Kodlarındaki 3 Yapısal Hata Modu (`kkkyloo/MeleeWeaponTrail`)

`github.com/kkkyloo/MeleeWeaponTrail` (klasik Unity prosedürel şerit izi bileşeni) ile `DOK2 §2.3`'te incelenen `Stage1CombatFeedbackAndArenaBridge.UpdateBladeSwingTrailMesh` (`L978-986`) karşılaştırıldığında birebir aynı **3 klasik yaşam döngüsü hatası** görülmektedir:

1. **Erken `return` ile Yaşlandırma/Temizleme Atlama (`Early-Out Leak`):**
   - `kkkyloo/MeleeWeaponTrail` içinde `if (!_use) return;` (veya Stratocraft `L978`: `if (!combatBridge.AreBladePointsValid) return;`) satırı, mevcut örneklerin yaşlandırılmasından ve `_trailMesh.Clear()` çağrısından **önce** çalıştığı anda, son karede üretilen üçgen şeridi sahnedeki `MeshFilter` içinde sonsuza dek donmuş halde kalır.
2. **`validPoints < 2` Durumunda Eski Mesh'i Tutma:**
   - Bıçak durduğunda (`Distance < 0.03f`) veya yaşlanan noktalar silinip geçerli örnek sayısı `< 2`'ye düştüğünde yeni üçgen dizisi hesaplanmadan çıkılırsa GPU son indeks tamponunu çizmeye devam eder.
3. **`OnDisable()` İçinde Ayrık (Detached) İz Nesnesini Yok Etme / Sahiplik Kopması:**
   - `kkkyloo/MeleeWeaponTrail` içinde `OnDisable()` çağrıldığında sahneye ayrılmış (`_trailObj`) nesnenin doğrudan `Destroy(_trailObj)` ile yok edilmesi sönümlemeyi kesip yeniden kuşanmada bileşeni bozarken; Stratocraft'ta mesh açık kalıp besleyici güncelleme durduğu için son savurma izi havada asılı kalır.

### 2.2. Unity 6 / URP 17 Temiz Mimari (`xuwupeng2000/procedural-slash-vfx` & `TrailRenderer.Clear`)

Unity `6000.6.7f1` / URP `17.6.0` hedefli `github.com/xuwupeng2000/procedural-slash-vfx` mimarisi ve Unity'nin yerleşik `TrailRenderer.Clear()` (`docs.unity.com`) kontratı, sıfır hayalet iz için **ayrık mesh sahipliği + 4 durumlu sonlu durum makinesi (FSM)** standardını uygular:

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Emitting : "Savurma Başladı & AreBladePointsValid"
    Emitting --> Emitting : "Yeni Uç/Kök Örneği Ekle + TTL Yaşlandır"
    Emitting --> Draining : "Savurma Faza Çıktı veya Hız < Eşik"
    Emitting --> Cleared : "!AreBladePointsValid / Silah Değişti / Teleport"
    Draining --> Draining : "Yeni Örnek Yok; Eski Örnekleri TTL ile Sönümle"
    Draining --> Cleared : "Geçerli Örnek < 2 veya !AreBladePointsValid"
    Cleared --> Idle : "_trailPointCount = 0 ve _trailMesh.Clear()"
```

- **Sıfır-GC Dinamik Tamponlar:** Başlangıçta bir kez `_trailMesh.MarkDynamic()` çağrılır; sabit boyutlu halka tampon (`struct BladeTrailSample { Vector3 basePt; Vector3 tipPt; float timestamp; }`) ve önceden ayrılmış `Vector3[]` / `Color32[]` / `int[]` dizileri kullanılır (`0 B/kare` GC).
- **Koşulsuz Temizlik Garantisi (`Invariant`):** Her karede `timestamp` üzerinden `age > maxLifetimeSec` (`~0.18–0.22 sn`) olan örnekler düşürülür. Eğer `!AreBladePointsValid`, silah kına girdi, ışınlanma/sıçrama (`stepDist > 1.8 m`) oldu veya kalan geçerli örnek sayısı `< 2` ise **hiçbir koşulda erken `return` yapılmaz; derhal `_trailPointCount = 0; _trailMesh.Clear();` çalıştırılır**.

---

## 3. Ağır Şantiye Malzemelerinde Fiziksel-Tek Taşıma UX Analizi (`DEC-02`)

**İlgili Sorunlar:** `#9, #10, #17, #20, #21, #22` · **İş Paketi:** `IP-2`

### 3.1. Dört Referans Oyunun Karşılaştırmalı Taşıma Mimarisi

| Oyun & Kaynak Türü | Ağır Malzeme Taşıma Kuralı | Envanter / Çanta İlişkisi | Etkileşim & Kadraj Dersi |
| :--- | :--- | :--- | :--- |
| **Green Hell** *(İkincil mekanik referansı)* | Elde `1` çamur tuğlası (`Mud Brick`) veya omuzda en fazla `3` kütük/uzun sırık fiziksel taşınır. | Çiğ çamur ve çamur tuğlası **asla** sırt çantası ızgarasına giremez; yük bırakılana (`[G]`) veya kalıba konana kadar silah/çanta kilitlidir. | Ağır yükü cebine atamamak, şantiye yerleşimini ve malzeme istiflerini oynanışın merkezine taşır. |
| **Sons of the Forest** *(İkincil mekanik & Patch 05 referansı)* | Omuzda fiziksel `2` kütük taşıma; dünyada fiziksel `Log Storage` / taş sepetleri; yapıya doğrudan otomatik ölçülü yerleştirme. | Kütükler çanta slotuna girmez; sandık yerine dünya üstü açık istif rafları kullanılır (`DOK2` Kaçak 4'teki `x192` beton sandığının tam karşıtı!). | **Patch 05 Kritik Ders:** Silah kuşanma, yük alma ve yerleştirme geçişleri **atomik** olmalıdır; yarım kalan geçişler animasyon/girdi kilitlenmesi (`stuck-lock`) yaratır. |
| **Vintage Story** *(Birincil: `wiki.vintagestory.at`)* | `10 L` ahşap kovalar dünyadaki fıçı/teknelerle doğrudan `RMB` ile sıvı çeker/döker; `Off-hand (X)` sol el ayrımı (maşa/fener + sağ el çekiç/kova). | Sıvı dolu kaplar soyut malzeme yığını (`x64` stack) gibi davranmaz; kap içi litre/doluluk durumu korunur. | Tek el kova ile iki el ağır yük ayrımı birinci-şahıs ergonomisinde net rol dağılımı sağlar. |
| **Medieval Dynasty** *(Birincil karşıt vaka: `medievaldynastywiki.com`)* | Kütük, taş ve kireç harcı oyuncunun cebinde toplam `kg` ağırlık limitine kadar sayısal stack (`x50`) olarak taşınır. | El arabası, palet ve şantiye lojistiği gereksizleşir; gerçekçi şantiye hissi kaybolur. | **Karşıt Vaka (Anti-Pattern):** Stratocraft `DEC-02` gereği bu soyut ağırlık-çanta modeli ağır yapı malzemeleri için kesin olarak reddedilmiştir. |

### 3.2. Stratocraft Birinci-Şahıs (1P) Kadraj Kuralları ve `[F4]` Yaratıcı Mod Disiplini

`DOK2 §2.2.C`'de tespit edilen `(0, -0.26, 0.56)` kamera önü dev tuğla bloğu ve çift kutu (`DualBuckets`) hatasını ortadan kaldırmak için birinci-şahıs şantiye oyunlarından çıkarılan **3 kesin ergonomik kural**:

1. **Merkezi `+` Nişan Koridoru Dokunulmazlığı:** Ekranın ortasındaki `%40 × %40` pencere (`Viewport X: 0.30..0.70`, `Y: 0.35..0.75`) taşınan hiçbir yük tarafından kapatılamaz; aksi halde oyuncu `SingleCrosshairRaycaster` ile harç derzini, kalıp ağzını veya raf yuvasını hedefleyemez.
2. **`1-El` Dolu Kova (`Sağ-Alt Sarkık Kadraj`) vs `2-El` İstif (`Ufuk-Altı / Omuz Üstü Kadraj`):**
   - **Dolu Beton/Harç Kovaları (`1-El`):** Sağ-alt kadrajda (`localPos ≈ (+0.28, -0.34, 0.58)`), sapından dikey sarkarak taşınır; kovanın üst açıklığında içindeki sıvı betonun/harcın yüzey diski görünür.
   - **Tuğla/Kerpiç/Taş İstifi (`2-El`):** Ekranın alt-orta ufkunun altında (`Viewport Y < 0.30`, `localPos.y <= -0.36`), tek bir birleşik gri küp olarak değil, aralarında gölge derzi seçilen gerçek oranlı (`~240 × 115 × 70 mm`) **ayrık 3B tuğlalar (`1..4` adet)** halinde taşınır. Uzun kütükler sağ omuz üstü-yan kadrajda `+` merkezini kesmeden durur.
3. **`[F4]` Yaratıcı Modda Doğrudan Fiziksel Ele Doğurma (`Direct-to-Hands`):** `[F4]` kataloğundan tuğla, taş, kütük veya dolu kova seçildiğinde `!IsCreativeMode` baypasıyla hotbar'a `x64` stack basılmaz; atomik geçişle doğrudan `CarryCore` fiziksel ellerine doğar (eller doluysa oyuncunun önündeki zemine gerçek 3B arketip mesh'iyle bırakılır).

---

## 4. Otantik Toprak & Seramik Üretim Döngüsü: Kil -> Kalıp -> Gölge Kurutma Rafı -> Sahra Fırını (`IP-3`)

**İlgili Sorunlar:** `#11, #12, #13, #22, #23` · **İş Paketi:** `IP-3`

### 4.1. Oyun Sektörü Referansı: *Vintage Story* Seramik ve Fırın Mekanikleri (`wiki.vintagestory.at`)

Alan-doğrulanmış `wiki.vintagestory.at` dokümantasyonunda tuğla ve seramik üretimi iki kademeli fiziksel dünya simülasyonuyla çalışır:
- **Pit Kiln (Çukur Fırın):** Tek seferde `12` adet ham kil tuğla/kiremit alır; üzerine kuru ot, çubuk ve yakıt katmanı fiziksel olarak dizilir. Pişirim süresi yakıtın kalorisine bağlıdır (odun kömürü/taş kömürü ile `~10 oyun saati`, yakacak odun/turba ile `~20 oyun saati`). **Kritik Hava Kuralı:** Üstü çatı/sundurma ile kapatılmamış açık çukur fırına yağmur yağarsa ateş söner ve pişirim ilerlemesi sıfırlanır!
- **Beehive Kiln (Kubbeli Tuğla Fırını):** Endüstriyel ölçekte tek partide `648` tuğla pişirir; saatte `~500°C` ısınır, sinterleşme için **`> 950°C` sıcaklıkta `9 saat` bekletme (`soaking`)** ister ve baca kapaklarının açıklığına göre tuğla pişirim rengi kontrol edilir.

### 4.2. Tarihsel ve Fiziksel Tuğla Üretim Mühendisliği (`civilizationrebuild.com` & `en.wikipedia.org/wiki/Brick_clamp`)

Birincil geleneksel tuğla üretim kaynakları (`civilizationrebuild.com`, `en.wikipedia.org/wiki/Brick_clamp`), `DOK1 IP-3` tasarımının her adımını doğrulayan kesin fiziksel parametreleri ortaya koymaktadır:

| Üretim Aşaması | Gerçek Tarihsel / Fiziksel Parametreler (Birincil Kaynaklar) | Stratocraft `U4` Karşılığı (`IP-3` Uygulaması) |
| :--- | :--- | :--- |
| **1. Hammadde & Kalıplama (`Sand-Molding`)** | **`%70` kil / `%30` kum** karışımı (`%4–6` doğrusal büzülme). Ahşap kalıp (`~225×110×75 mm`) yapışmayı önlemek için kuru **kumla tozlanır**, kil topağı köşelere basılır, tek geçişte mastarla **düz sıyrılır (`strike-flat`)** ve dikey kaldırılarak çıkarılır. | `BrickMold` 3B iç görselleri: `Boş -> İnce Sarı Kum Tabakası -> Taşkın Koyu Kil -> Sıyrılmış 4× Yaş Tuğla` (doğrudan `2-Ele` teslim; `[K]` kalıbı kırmaz, sağlam kalıp olarak geri verir). |
| **2. Gölgede Havalandırmalı Kurutma (`Green Brick Drying`)** | Kalıptan çıkan yaş tuğla **`%20–30` nem** içerir. Önce gölgede ve çatı altında, aralarında **`10–15 cm` hava boşluğu** olan raflarda kurutulur. Renk **koyu ıslak kahve/griden -> açık toprak/krem rengine (`~%5` nem)** açılır; birbirine vurulduğunda tok/çınlayan ses (`clink test`) verir. **Yağmur yaş tuğlayı eritip çamura çevirir.** | `BrickDryingRack` üzerinde 4 katlı gerçek 3B ayrık tuğla dizilimi; nem `%22 -> %5` indikçe koyu çamur kahvesinden (`RGB 88,60,42`) açık kuru kreme (`RGB 176,146,112`) sürekli renk geçişi; çatısız rafta yağmur erimesi. |
| **3. Sahra Fırını İstifi & Çamur Sıvama (`Brick Clamp`)** | Kuru tuğlalar (`~%5` nem) zeminde **`15×10 cm` kemerli ateş kanalları** bırakılarak çapraz bağla (`cross-bonded`) dizilir. Dış yüzey ısıyı hapsetmek için **`5–10 cm` ıslak çamur tabakasıyla sıvanır (`mud seal`)**, üstte **`3–4 cm` çekiş/buhar delikleri** bırakılır. | `ClampKiln` boş kurulur (`0/16`); `[E]` ile kuru tuğla (`<=%8` nem) 3B sıra olarak dizilir, kemerli ateş ağzına yakıt konur, dış kabuk çamurla sıvanır (3B sıva görünümü, ateş ağzı ve tepe bacası açık). |
| **4. Su Buharı Atımı (`100–204°C`) & Patlama Riski** | `100–204°C` (`water-smoking`) aralığında gözenek suyu buharlaşır (`1` hacim su -> `~1600` hacim buhar). Fırına **ıslak tuğla** yüklenip hızlı yakılırsa iç buhar basıncı tuğlayı içeriden patlatır (**`steam explosion / spalling`**). | Elde `>%8` nemli yaş tuğla ile fırına `[E]` basılınca ilk basışta **kırmızı buhar patlaması uyarısı**; ısrarla yüklenip ateşlenirse `>120°C`'de buhar patlaması sesi/dumanı ve ıslak tuğlalarda **`%75` kırık moloz firesi**. |
| **5. Sinterleşme (`950–1050°C`) & Soğuma** | `950–1050°C`'de kil mineralleri sinterleşerek kırmızı terakota dayanımı kazanır. Termal şok çatlağını önlemek için **`72–96 saat` soğuma** beklenir, ardından dıştan içe sökülür. | `950°C` kor/dumanlı pişirim; `>80°C` sıcak fırına çıplak elle müdahalede `8 HP` yanık hasarı; `<80°C` soğumada çatlayan çamur kabuktan `FiredBrick` (`2-Ele`) + `WoodAsh` hasadı. |

---

## 5. Viskoz Sıvı Beton Reolojisi ve Bingham Hücresel Slurry (`DEC-03`, `DEC-05`)

**İlgili Sorunlar:** `#14, #15, #16, #24` · **İş Paketleri:** `IP-4`, `IP-5`

### 5.1. Şantiye Beton Konsolidasyonu (`ASTM C143 / C31`) ve Kalıp Sökümü (`ACI 347 Table 5.4`)

Gerçek betonarme inşaatında taze beton ne katı bir küp gibi yerine konur (`DOK2 §2.5`'teki yeşil katı küp hayaleti hatası) ne de su gibi sonsuza dek düzleşir:
1. **Kademeli Döküm ve Şişleme (`ASTM C143 / ASTM C31`):** Kalıp içine dökülen yüksek viskoziteli beton, donatı etrafında hava cepleri (`segregasyon / peteklenme — honeycombing`) hapseder. Standart şantiye uygulamasında beton **3 eşit kademede (`lifts`)** dökülür; her kademe **`16 mm × 610 mm` (`5/8 in × 24 in`) yuvarlak mermi uçlu demir şişleme çubuğu (`tamping rod`)** ile **`25` kez** şişlenir ve kalıp dışına tokmakla **`10–15` hafif darbe** vurularak hava kabarcıkları yüzeye çıkarılır.
2. **Yük Taşıma Durumuna Göre Kalıp Söküm Süreleri (`ACI 347-04, Table 5.4`, `>10°C`):**
   - Yük taşımayan dikey yan kalıplar (kolon/perde yan yüzleri): **`12 saat`** (priz alıp kendi formunu tutunca).
   - Yük taşıyan döşeme altı dikme/kalıpları (`slab soffits`): **`3 – 10 gün`**.
   - Ana kiriş altı kalıpları (`beam soffits`): **`4 – 21 gün`**.
   - *Oynanış Uyarlaması:* Kürlenme (`cure01`) tamamlanmadan taşıyıcı kalıp `[K]` ile erken sökülürse taze beton formunu koruyamaz ve zemin birikintisi olarak çöker (`blowout/spill`); `IronTampingRod` ile şişlenmeyen betonda ise nihai yapısal dayanım çarpanı düşük kalır.

### 5.2. 2B Yükseklik Alanı Sanal-Boru + Bingham Plastik Akma Gerilmeli (`\tau_0`) Slurry Modeli

Açık kaynak arazi/akışkan simülasyonları incelendiğinde:
- `github.com/gitEllE-if/water_terrain_simulation` ve `github.com/0x7b1/cellular-automata-fluid-simulation`: 2B yükseklik alanı (`Heightfield`) üzerinde komşu hücreler arası hidrostatik yükseklik farkından ($\Delta E$) akı (`Virtual-Pipe flux`) hesaplar; ancak saf Newtonyen su ($\tau_0 = 0$) kullandıkları için sıvı $\Delta E \to 0$ olana dek kağıt inceliğinde yayılır.
- `github.com/vinzphenix/Bingham_fluid`: Taze beton, çamur ve harç gibi **Bingham Plastik (viskoplastik)** akışkanları modeller. Bingham akışkanı, kayma gerilmesi $|\tau|$ kritik bir **akma gerilmesi eşiğinin ($\tau_0$)** altında kaldığında katı gibi durur; yalnızca $|\tau| > \tau_0$ olduğunda plastik viskozite $\mu_p$ ile akar:

$$\tau = \tau_0 + \mu_p \dot{\gamma} \quad \Longrightarrow \quad \text{Yanal Akış Şartı: } \Delta E_{i \to n} = (B_i + H_i) - (B_n + H_n) > \Delta h_0(\tau_0, c)$$

Burada $B_i$ zemin yüksekliği, $H_i$ hücredeki taze beton kalınlığı, $c \in [0, 1]$ hidratasyon/kürlenme oranı ve $\Delta h_0(\tau_0, c) \propto \frac{\tau_0(c)}{\rho g} \Delta x$ Bingham durma eğimi eşiğidir. Komşu hücreye aktarılan hacimsel debi:

$$Q_{i \to n} = \max\!\Big(0,\; \alpha(c)\cdot \big[\Delta E_{i \to n} - \Delta h_0(\tau_0, c)\big]\Big), \qquad \lim_{c \to 1} \alpha(c) = 0, \quad \lim_{c \to 1} \Delta h_0 = \infty$$

```mermaid
flowchart TD
    Pour["1-El Dolu Beton Kovası -> [RMB] (Katı Küp Hayaleti YOK)"] --> Check{"SingleCrosshairRaycaster Hedefi?"}
    Check -->|"Kurulu Kalıp + Donatı (Formwork)"| FW["Yanal Sınır Kapalı (Q_duvar = 0): ViscousConcreteSlurrySystem Kalıp İçi Seviyeyi (H) Kademeli Yükseltir"]
    FW --> Rod["IronTampingRod Şişleme: Hava Kabarcığı Çıkışı + Sıkışma Skaları (%100 Dayanım)"]
    Rod --> Cure["Kürlenme (c: 0 -> 1): Parlak Koyu Gri Sıvı -> Mat Açık Gri Katı Betonarme (StaticAnchored)"]
    Check -->|"Kalıpsız Açık Arazi / Zemin"| Ground["Bingham Hücresel Yayılım: ΔE > Δh0(τ0) Boyunca Radyal Yayılır"]
    Ground --> Puddle["ΔE <= Δh0 Olduğunda Durur: Yuvarlak Kenarlı Kalın Beton Birikintisi (Ground Spill Puddle) -> Sertleşmiş Atık Plak"]
```

> [!IMPORTANT]
> **`DEC-05` (`6` Dondurulmuş Sıvı Dosyası = `0 diff`) Mimarisiyle Tam Uyum:**
> Bu 2B Bingham yükseklik alanı + kalıp hacmi modeli tamamen bağımsız `ViscousConcreteSlurrySystem` içinde (yalnızca şantiye döküm bölgesindeki seyrek hücrelerde, `0 B/kare` GC ile) çalışır. Çekirdek voksel su/lav simülasyonunu yürüten **6 dondurulmuş dosyaya (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) tek satır bile dokunulmaz (`0 diff`)**.

---

## 6. Stratocraft Uyarlama ve Karar Matrisi (`DOK4` Dalga 1–4 Eşlemesi)

Aşağıdaki karar matrisi, bu araştırmadaki her teknik bulguyu `DOK4_ADIM_ADIM_GELISTIRME_PLANI.md` içindeki **4 uygulama dalgasına (`Wave 1..4`)** doğrudan bağlar:

| Araştırma Bulgusu & Kaynak | Çözdüğü Sorunlar & `DEC` | Seçilen Stratocraft Mühendislik Kararı | `DOK4` Uygulama Dalgası |
| :--- | :---: | :--- | :---: |
| **Unity 6 `ViewportPointToRay(0.5, 0.5)` + Birleşik Oklüzyon Maskesi + Yerel 3B OBB Slab** (`docs.unity.com`, `discussions.unity.com`, `retroplasma`) | `#1..#7, #18, #25` (`DEC-01`) | `SingleCrosshairRaycaster` tekil hakemi kurulacak; `9` koni (`dot`) ve `FindNearest*` etkileşim yolu tamamen silinecek; HUD ve `[E]`/`[K]`/`[RMB]` tek `CurrentHit` okuyacak. | **Wave 1** (`IP-1`) |
| **URP 17 Ayrık Dinamik Mesh + 4 Durumlu (`Idle->Emitting->Draining->Cleared`) İz FSM** (`xuwupeng2000/procedural-slash-vfx`, `TrailRenderer.Clear`) | `#19` | `UpdateBladeSwingTrailMesh` içinde `!AreBladePointsValid` veya `validPoints < 2` olduğunda erken `return` kaldırılıp zorunlu `_trailMesh.Clear()` + `0.20 sn` TTL sönümlemesi eklenecek (`0-GC`). | **Wave 1** (`IP-1`) |
| **Fiziksel-Tek Ağır Yük Disiplini & Atomik El Geçişleri** (*Green Hell*, *Sons of the Forest Patch 05*, *Vintage Story*, *Medieval Dynasty* karşıt vakası) | `#9, #10, #17, #22` (`DEC-02`) | `!IsCreativeMode` hotbar baypası, `CanStackWith` ve `[F2]` kova/tuğla sandık stack'leri silinecek; `[F4]` Yaratıcı Modda seçim atomik olarak doğrudan fiziksel ellere (`CarryCore`) doğacak. | **Wave 2** (`IP-2`) |
| **1P Görüş Koridoru Korumalı `1-El` Sağ-Alt Kova vs `2-El` Ufuk-Altı İstif Kadrajı** (*Vintage Story*, *Sons of the Forest*) | `#20, #21` (`DEC-02`) | `(0, -0.26, 0.56)` ekran ortası tuğla bloğu ve `DualBuckets` çift kutusu kaldırılacak; kova sağ-altta tek elle, ayrık 3B tuğla istifi `Viewport Y < 0.30` kuşağında taşınacak; `AdobeBrick`/`GreenBrick` özel 3B mesh alacak (`0.46 m` taş küpü kalkacak). | **Wave 2** (`IP-2`) |
| **`%70/%30` Kil-Kum Kalıplama, Gölge Raf (`%22->%5` Nem) ve Çamur Sıvalı `Brick Clamp` Buhar Patlaması** (`wiki.vintagestory.at`, `civilizationrebuild.com`, `en.wikipedia.org`) | `#11, #12, #13, #23` | `BrickMold` 3B kum/kil katmanları ve `[K]` sağlam kalıp geri alma; `BrickDryingRack` ıslak->kuru 3B renk geçişi ve yağmurda erime; `ClampKiln` kuru tuğla dizme, çamur sıvama, `>%8` nemde `120°C` `%75` buhar patlaması ve `[B]` Tarif Kitabı kartları. | **Wave 3** (`IP-3`) |
| **`ASTM C143/C31` Şişleme, `ACI 347` Kalıp Sökümü ve Bingham (`\tau_0`) Hücresel Slurry** (`vinzphenix/Bingham_fluid`, `gitEllE-if`, `0x7b1`) | `#8, #14, #15, #16, #24` (`DEC-03, DEC-04, DEC-05`) | `TimberBuildPreviewKind.FreshConcreteBucket` yeşil katı küp hayaleti tamamen silinecek; `[RMB]` `ViscousConcreteSlurrySystem.InjectPour` ile kalıpta yükselen sıvı + `IronTampingRod` şişleme, açık zeminde $\Delta E \le \Delta h_0(\tau_0)$ yayvan birikinti üretecek (`6` dondurulmuş sıvı dosyasında `0 diff`); `[F2]` 5 ekol statik denge kilitlenecek. | **Wave 4** (`IP-4`, `IP-5`) |
