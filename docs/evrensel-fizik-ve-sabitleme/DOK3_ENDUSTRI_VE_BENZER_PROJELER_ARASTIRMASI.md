# DOK3 — Endüstri, Benzer Projeler ve Matematiksel Literatür Araştırması (Evrensel Fizik ve Sabitleme)

> **Doküman Ağı (Evrensel Fizik ve Sabitleme):**
> [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **DOK3: Endüstri ve Benzer Projeler Araştırması** | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)
>
> **Çapraz Mimari Bağlantılar:**
> [Modüler Çekirdek Mimari — DOK1: Hedef ve Gereksinimler](../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md) | [Modüler Çekirdek Mimari — DOK4: Adım Adım Geliştirme Planı](../modlanabilir-cekirdek-mimari/DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## Yönetici Özeti

Stratocraft'ın mevcut tek-parça ahşap ve modüler yapı fiziği ([`XpbdRigidTimberSolver.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs), [`TimberStaticEquilibriumSolver.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs), [`Stage1RigidTimberBridge.cs`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)) halihazırda olay-tabanlı statik denge (uyuyan yapıda `0.00 ms/kare`), 4-köşeli Reduced-AEM kırılma arayüzü ([`CornerBond4Interface`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs)) ve `IVoxelSoilSampler` üzerinden zemin teması sağlamaktadır. Ancak gerçek anlamda **evrensel serbest yerleştirme + fiziksel sabitleme** hedefine ulaşmak için 4 kritik mühendislik boşluğunun kapatılması gerekmektedir:

1. **Parça-parça çarpışma temsili:** Mevcut `SolvePieceToPieceContacts` küre (sphere) yaklaşımı kullanmaktadır; ince kalaslar (`0.24×0.045×2.20m`) ile eğimli mertekler (`RigidTimberPieceKind.Rafter`) arasında tam hacimli temas ve 1..4 noktalı yüzey manifold'u üretememektedir.
2. **Ağırlık merkezi (CoM) devrilme ve eğim kayması:** Mevcut sistem yerleştirme anında parçayı doğrudan `StaticAnchored` yapmakta; desteksiz çıkma (overhang) torkunu veya eğimli çatı düzlemindeki Coulomb kaymasını simüle etmemektedir.
3. **Gerçek bağlayıcı (fastener) mekaniği:** Ahşap kavela (`WoodenPeg`), dövme demir çivi (`WroughtIronNail`), harç (`Mortar`) ve taş kaması arasında malzeme/alet uyumluluk yasaları, tek çivide dönme serbestliği (pivot) ve sökmeye (`[K]`) bağlı sünek/gevrek hasar ayrımı bulunmamaktadır.
4. **Dünya-hedefli çift el IK:** Çivi çakma veya harç sıvama eylemi, sahnedeki gerçek temas noktasına sol el baskısı + sağ el kemerden alet çekme + 3 darbeli iniş animasyonuyla bağlanmamıştır.

Bu araştırma dokümanı; söz konusu 4 alanın matematiksel modellerini (`0 B GC`, saf `C#` `System.Numerics`), Eurocode 5 standartlarını ve 4 referans oyunun mimari çözümlerini karşılaştırmalı olarak inceler.

---

## 1. Tam 3B Çarpışma ve Temas Manifoldları (`0 B GC`)

### 1.1 15 Eksenli OBB-OBB Ayıran Eksen Teoremi (Gottschalk / Ericson SAT)

İki yönlendirilmiş kutunun ($A$ ve $B$) kesişip kesişmediğini kesin olarak belirlemek için **Gottschalk, Lin & Manocha (1996, *OBBTree*)** ve **Christer Ericson (*Real-Time Collision Detection*, Bölüm 4.4.1)** tarafından formüle edilen 15 eksenli Ayıran Eksen Teoremi (Separating Axis Theorem — SAT) kullanılır.

Her OBB, merkez $\mathbf{c} \in \mathbb{R}^3$, birim ortonormal yerel eksenler $\mathbf{u}_0, \mathbf{u}_1, \mathbf{u}_2$ (rotasyon kuaterniyonundan elde edilir) ve yarı boyutlar $\mathbf{e} = (e_0, e_1, e_2)$ ile tanımlanır. $A$'dan $B$'ye göreceli dönüş matrisi $R_{ij} = \mathbf{a}_i \cdot \mathbf{b}_j$ ve merkez farkı $\mathbf{t} = \mathbf{c}_B - \mathbf{c}_A$ ($A$'nın yerel uzayında $t_i = \mathbf{t} \cdot \mathbf{a}_i$) tanımlanır.

**Sayısal Dejenerasyon Koruması:** İki kenar paralel olduğunda ($\mathbf{a}_i \times \mathbf{b}_j \approx \mathbf{0}$), çapraz çarpım sıfır vektörüne yaklaşır ve yanlış pozitif/NaN üretir. Ericson'ın standart çözümü gereği mutlak matris terimine $\varepsilon = 10^{-6}$ eklenir:

$$
|R|_{ij} = |\mathbf{a}_i \cdot \mathbf{b}_j| + \varepsilon
$$

Test edilecek 15 aday eksen $\mathbf{L}$ ve izdüşüm yarıçapları:

| Eksen Grubu | Sayı | Eksen Vektörü $\mathbf{L}$ | $r_A$ (A İzdüşümü) | $r_B$ (B İzdüşümü) | Merkez Mesafesi $\|\mathbf{t} \cdot \mathbf{L}\|$ |
| :--- | :---: | :--- | :--- | :--- | :--- |
| $A$ Yüz Normalleri | 3 | $\mathbf{a}_i \quad (i \in \{0,1,2\})$ | $e_{A,i}$ | $\sum_{j=0}^{2} e_{B,j} |R|_{ij}$ | $|t_i|$ |
| $B$ Yüz Normalleri | 3 | $\mathbf{b}_j \quad (j \in \{0,1,2\})$ | $\sum_{i=0}^{2} e_{A,i} |R|_{ij}$ | $e_{B,j}$ | $\left|\sum_{i=0}^{2} t_i R_{ij}\right|$ |
| Kenar × Kenar | 9 | $\mathbf{a}_i \times \mathbf{b}_j$ | $e_{A,p}|R|_{qj} + e_{A,q}|R|_{pj}$ | $e_{B,u}|R|_{iv} + e_{B,v}|R|_{iu}$ | $|t_q R_{pj} - t_p R_{qj}|$ |

*(Burada $(i,p,q)$ ve $(j,u,v)$ $\{0,1,2\}$'nin devirli permütasyonlarıdır.)*

**Minimum Öteleme Vektörü (MTV) ve Çıkarma:**
Herhangi bir eksende $\text{overlap} = (r_A + r_B) - |\mathbf{t} \cdot \mathbf{L}| \le 0$ ise kutular ayrıktır (erken çıkış, ortalama ~4-6 eksende sonlanır). Tüm 15 eksende $\text{overlap} > 0$ ise kutular çarpışmaktadır. Normalleştirilmiş gerçek nüfuz derinliği:

$$
d_k = \frac{(r_A + r_B) - |\mathbf{t} \cdot \mathbf{L}_k|}{\|\mathbf{L}_k\|}
$$

* **Kenar-kenar eksen tercihi (Axis Bias):** Yüz normalleri (ilk 6 eksen) düzlemsel istifleme kararlılığı için küçük bir tercihe (`bias = 0.995` veya `1e-4f` tolerans) sahip olmalıdır; aksi halde sayısal gürültü nedeniyle iki düz kalas arasında dikey yüz yerine kenar-kenar ekseni seçilip titreme (jitter) oluşur.
* **Sıfır Heap Tahsisi:** Tüm matris elemanları $3\times 3$ skaler değişkenler veya `stackalloc` üzerinde hesaplanır (`0 B GC`).

### 1.2 OBB – Kapsül / Sonlu Silindir Mesafe Çözümü (Eberly Segment-OBB)

Stratocraft'ta tomruklar (`RigidTimberPieceKind.Log`), dikmeler (`Post`), kirişler (`Beam`) ve mertekler (`Rafter`) silindirik/kapsül hacme sahipken; kalaslar (`Plank`), çatı kaplamaları (`RoofSheathing`) ve kapılar (`InteriorFixtureKind.HingedDoor`) OBB hacmine sahiptir. İki eksenli tomruk-kalas veya tomruk-tomruk teması için **David Eberly (*3D Game Engine Design* / *Geometric Tools — DistanceBetweenLineAndBox*)** algoritması uygulanır:

1. **Doğru Parçası Dönüşümü:** Yarı uzunluğu $L_h = \max(0.05, \text{LengthM}/2 - r_{cyl})$ olan silindir merkez ekseni $S(t) = \mathbf{p}_0 + t\,\mathbf{d}$ ($t \in [-L_h, L_h]$), OBB'nin yerel eksenlerine dönüştürülür:
   $$\mathbf{p}_{loc} = R_B^T (\mathbf{p}_0 - \mathbf{c}_B), \qquad \mathbf{d}_{loc} = R_B^T \mathbf{d}$$
2. **Yerel Kutu-Segment En Yakın Nokta Çifti:**
   - Yön bileşenlerinin işaretini pozitife katlayarak ($\text{reflect}$: $d_k < 0$ ise $p_k \leftarrow -p_k, d_k \leftarrow -d_k$) simetri uzayını 1. oktanta indirgenir.
   - Segment OBB dışındaysa yüz/kenar/köşe Voronoi bölgeleri analitik olarak çözülür (`Face` -> `CaseNoZeros`, `Case0`, `Case00`); segment kutu içine giriyorsa giriş/çıkış parametresi $t \in [t_{min}, t_{max}]$ Kaynak-Kutu kesişimiyle (Kay & Kajiya slab testi) bulunur.
3. **Yarıçap Şişirmesi (Minkowski Sum):** En yakın mesafe $\delta = \|\mathbf{q}_{seg} - \mathbf{q}_{box}\|$ bulunduğunda:
   - $\delta < r_{cyl}$ ise nüfuz derinliği $p = r_{cyl} - \delta$ ve itme normali $\hat{\mathbf{n}} = (\mathbf{q}_{seg} - \mathbf{q}_{box}) / \delta$ elde edilir.
   - $\delta = 0$ (eksen OBB içinde) ise en sığ OBB yüz çıkış ekseni MTV normali seçilir.
4. **Silindir-Silindir:** İki tomruk/mertek arası temas, Ericson Bölüm 5.1.9 *Closest Points of Two Line Segments* ile eksenler arası en yakın $\mathbf{p}_A, \mathbf{p}_B$ noktaları bulunup $r_A + r_B$ yarıçap toplamıyla karşılaştırılarak çözülür. Uç kapak düzlüğü gerekiyorsa segment $L_h = \text{LengthM}/2$ kullanılıp düz kapak teması için uç düzlem sıkıştırması uygulanır.

### 1.3 OBB – Voksel ve Alt-Voksel (`MicroVoxelPool4096`) Tarama

Stratocraft dünyası `1.0 m` ana vokseller ve seçili hücrelerde `16×16×16` (`0.25 m` — `MicroVoxelPool4096`) alt-voksel mikro bloklarından oluşur ([`WorldChunkVoxelSoilSampler`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)). Bir OBB yerleştirilirken veya kayarken PhysX `MeshCollider`'a muhtaç olmadan (`NearPhysicsColliderRadius = -1` olsa dahi) tam temas sağlamak için:

1. **Muhafazakâr Dünya AABB Hesabı:** OBB'nin dünya uzayındaki yarı-kapsamları tek satırda bulunur:
   $$h_{world,i} = \sum_{j=0}^{2} |R_{ij}|\, e_j$$
2. **Tamsayı Hücre Döngüsü:** $[\lfloor c_x - h_x \rfloor, \lfloor c_x + h_x \rfloor] \times [\lfloor c_y - h_y \rfloor, \lfloor c_y + h_y \rfloor] \times [\lfloor c_z - h_z \rfloor, \lfloor c_z + h_z \rfloor]$ aralığındaki her voksel hücresi doğrudan `IVoxelSoilSampler.TrySampleSolidMaterialAt` ile sorgulanır.
   - Tipik bir kalas (`0.24×0.045×2.20m`) için taranan hücre sayısı en fazla $3 \times 2 \times 3 = 18$ hücredir (`< 1.2 µs`).
3. **Hücre İçi OBB-AABB SAT:** Dolu her voksel hücresi (merkez $(i_x + 0.5, i_y + 0.5, i_z + 0.5)$, yarı boyut $(0.5, 0.5, 0.5)$ — veya mikro-voksel aktifse `0.125`) ile aday OBB arasında Bölüm 1.1'deki SAT testi koşturulur. Bu sayede eğimli veya dik yerleştirilen kalas duvar kenarına gömülmez ve her temas eden voksel yüzünden gerçek temas noktası üretilir.

### 1.4 Sutherland-Hodgman Yüz-Yüz Kırpma ve 1..4 Noktalı Temas Manifoldu

Tek bir SAT noktası, düz bir kalasın bir kiriş ya da başka bir kalas üstünde nasıl dengede durduğunu **asla** açıklayamaz; çünkü tek nokta tork direnci (devrilme poligonu) üretemez. Bu nedenle **Dirk Gregorius (GDC 2015, *Robust Contact Creation for Physics Simulations*)** tarafından endüstri standardı haline getirilen **Sutherland-Hodgman Yüz Kırpma + 4-Nokta Manifold İndirgeme** hattı kullanılır:

1. **Referans Yüz (Reference Face) Seçimi:** SAT'tan gelen normal $\hat{\mathbf{n}}$ ile en paralel olan yüz, referans kutusu ($A$) üzerinde seçilir: $\arg\max_{i} |\mathbf{a}_i \cdot \hat{\mathbf{n}}|$.
2. **Gelen Yüz (Incident Face) Seçimi:** Karşı kutu ($B$) üzerinde $\hat{\mathbf{n}}$ ile en zıt (anti-paralel) yüz seçilir: $\arg\min_{j} |\mathbf{b}_j \cdot \hat{\mathbf{n}}|$ (veya $\mathbf{b}_j \cdot \hat{\mathbf{n}}$ en küçük olan yüz). Gelen yüzün 4 köşesi sabit `stackalloc Vector3[16]` tamponuna yazılır.
3. **4 Yan Düzleme Göre Kırpma (Sutherland-Hodgman):** Referans yüzün 4 kenarının içe bakan yan düzlemlerine karşı poligon kırpılır. Her düzlem geçişinde nokta sayısı en fazla 8'e çıkabilir (tamamı sabit `stackalloc` tamponunda ping-pong yapılır, `0 B GC`).
4. **Derinlik Filtreleme:** Kırpılmış köşelerden yalnızca referans düzleminin üzerinde veya içindeki noktalar ($(\mathbf{v} - \mathbf{p}_{ref}) \cdot \hat{\mathbf{n}} \le \varepsilon_{slop}$, $\varepsilon_{slop} = 0.015\text{ m}$) tutulur.
5. **4 Noktalı Manifold İndirgeme (`ContactManifold4`):**
   - Nokta sayısı $\le 4$ ise doğrudan `ContactManifold4` içine alınır.
   - Nokta sayısı $> 4$ ise Gregorius yöntemi uygulanır:
     1. İlk nokta: En derin nüfuza sahip tepe noktası $\mathbf{p}_0$.
     2. İkinci nokta: $\mathbf{p}_0$'a en uzak nokta $\mathbf{p}_1$.
     3. Üçüncü nokta: $(\mathbf{p}_0, \mathbf{p}_1, \mathbf{p}_2)$ üçgeninin işaretli alanını maksimize eden $\mathbf{p}_2$.
     4. Dördüncü nokta: Dörtgen alanını maksimize eden $\mathbf{p}_3$.

Bu `1..4` temas noktası Stratocraft'ta **ikili görev** görür:
* **Fiziksel görev:** XPBD temas kısıtları ve CoM destek poligonu hesabını besler.
* **Zanaat/Sabitleme görevi:** Çivinin veya ahşap kavelanın **gerçekte hangi koordinatlara çakılacağını** belirler (`worldNailPos` ve [`CornerBond4Interface`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs) `LocalA0..3 / LocalB0..3` köşe noktaları).

---

## 2. Ağırlık Merkezi (CoM) Devrilme ve Eğim Üzerinde Coulomb Kayması

### 2.1 Andrew's Monotone Chain ile 2B Destek Poligonu

Bir parçanın tüm aktif destek temas noktaları ($\mathbf{q}_1, \dots, \mathbf{q}_m$, örneğin alttaki kalas, kiriş veya voksel yüzeyinden gelen $m \le 16$ nokta), yerçekimi yönüne dik yatay destek düzlemine ($XZ$ veya yerel temas düzlemi) izdüşürülür: $\mathbf{u}_k = (q_{k,x}, q_{k,z})$.

**Andrew's Monotone Chain (1979)** algoritması, bu noktaların dışbükey zarfını (Convex Support Hull $\mathcal{H}$) $O(m \log m)$ zamanda hesaplar (`stackalloc` üzerinde insertion sort + alt/üst zarf taraması ile $m \le 16$ için `< 0.4 µs`, `0 B GC`):

1. Noktaları önce $x$, eşitlikte $z$ koordinatına göre yerinde (in-place) sırala.
2. Saat yönünün tersine (CCW) yönelim testi $\text{cross}(\mathbf{o}, \mathbf{a}, \mathbf{b}) = (a_x - o_x)(b_z - o_z) - (a_z - o_z)(b_x - o_x) \le 0$ iken son noktayı çıkararak Alt Zarf (Lower Hull) ve Üst Zarfı (Upper Hull) kur.
3. Eş-doğrusal/tek nokta/çift nokta durumları (1 nokta = nokta destek, 2 nokta = çizgi destek segmenti) ayrık dejenerasyon dalları olarak korunur.

### 2.2 İşaretli Kenar Mesafesi ($d_{min}$) ve Devrilme Torku ($\boldsymbol{\tau} = \mathbf{r} \times m\mathbf{g}$)

Parçanın dünya ağırlık merkezi $\mathbf{c}_{CoM}$ aynı destek düzlemine izdüşürülür ($\mathbf{c}_{2D}$). Zarfın her CCW kenarı $\mathbf{e}_k = \mathbf{h}_{k+1} - \mathbf{h}_k$ için içe bakan birim normal $\hat{\mathbf{n}}_{in,k} = (-e_{k,z}, e_{k,x}) / \|\mathbf{e}_k\|$ ile kenara olan işaretli mesafe hesaplanır:

$$
d_k = (\mathbf{c}_{2D} - \mathbf{h}_k) \cdot \hat{\mathbf{n}}_{in,k}, \qquad d_{min} = \min_{k} d_k
$$

* **Durum A ($d_{min} \ge 0$):** CoM destek poligonu içindedir. Çıkmadan önce ne kadar güvenlik payı olduğu doğrudan $d_{min}$ (metre) değeridir.
* **Durum B ($d_{min} < 0$ veya $\mathcal{H}$ yalnızca 1-2 nokta ise):** Parça ağırlık merkezi desteğin dışına taşmıştır (overhang). En yakın devrilme kenarı/ekseni üzerindeki nokta $\mathbf{p}_{edge}$ bulunduğunda moment kolu $\mathbf{r} = \mathbf{c}_{CoM} - \mathbf{p}_{edge}$ ve gerçek devrilme torku:

$$
\boldsymbol{\tau}_{tip} = \mathbf{r} \times (m\,\mathbf{g}), \qquad \mathbf{g} = (0, -9.81, 0)
$$

Bu tork, sabitlenmemiş parçanın XPBD adımında `AngularVelocity += (InvInertiaWorld * tipTorque) * h` şeklinde anında **gerçekçi devrilme** başlatmasını sağlar (örneğin masanın kenarına %70 dışarıda bırakılan bir kalas yavaşça eğilip yere düşer).

### 2.3 Coulomb Sürtünme Konisi ve Eğim Kayması ($\tan\theta > \mu_s$)

Bir parça eğimli bir yüzey üzerinde durduğunda (örneğin $35^\circ$ eğimli çatı merteği üstüne sabitlenmeden konan bir kalas), destek yüzeyi normali $\hat{\mathbf{n}}$ ile dikey eksen $\hat{\mathbf{y}}$ arasındaki eğim açısı $\theta = \arccos(\text{clamp}(\hat{\mathbf{n}} \cdot \hat{\mathbf{y}}, -1, 1))$ ölçülür.

Yerçekiminin yüzeye dik bileşeni $N = m g \cos\theta$ ve eğim aşağı teğet bileşeni $F_\parallel = m g \sin\theta$'dır. Coulomb statik sürtünme yasasına göre kayma eşiği:

$$
F_\parallel > \mu_s N \iff \tan\theta > \mu_s
$$

| Temas Yüzey Çifti | Statik Sürtünme ($\mu_s$) | Kritik Kayma Açısı ($\theta_c = \arctan\mu_s$) | Dinamik Sürtünme ($\mu_k$) | Fiziksel Sonuç (Sabitlenmemişse) |
| :--- | :---: | :---: | :---: | :--- |
| Kuru Ahşap – Kuru Ahşap | `0.50` | $26.6^\circ$ | `0.38` | $35^\circ\text{–}45^\circ$ çatıda **kayar ve düşer** |
| Pürüzlü Ahşap – Kaba Taş | `0.62` | $31.8^\circ$ | `0.48` | $30^\circ$ altı taşta durur, üstünde kayar |
| Islak / Yosunlu Ahşap | `0.24` | $13.5^\circ$ | `0.16` | Yağmurda hafif eğimde bile kayar |
| Metal – Ahşap | `0.32` | $17.7^\circ$ | `0.22` | Düşük sürtünme, çivisiz durmaz |
| Çakıl / Toprak Zemini | `0.58` | $30.1^\circ$ | `0.45` | Doğal yamaç dengesi |
| Islak Harç Yatağı (Taze) | `0.18` | $10.2^\circ$ | `0.12` | Kuruyana kadar destek/kama ister |

$\tan\theta > \mu_s$ gerçekleştiğinde parça asla havada yapışık kalamaz; `XpbdRigidTimberSolver` parçayı `DynamicActive` / `RestingUnfastened` durumuna geçirerek eğim doğrultusu $\hat{\mathbf{t}}_{slope} = \text{normalize}(\mathbf{g} - (\mathbf{g}\cdot\hat{\mathbf{n}})\hat{\mathbf{n}})$ boyunca Coulomb dinamik sürtünme ivmesiyle aşağı kaydırır:

$$
\mathbf{a}_{slide} = g (\sin\theta - \mu_k \cos\theta)\,\hat{\mathbf{t}}_{slope}
$$

---

## 3. Ahşap ve Kâgir Bağlayıcı Mekaniği (Eurocode 5 / Johansen Akma Modeli)

### 3.1 Johansen Akma Teorisi: `WoodenPeg` vs `WroughtIronNail`

Avrupa Yapı Standardı **Eurocode 5 (EN 1995-1-1 §8.2 — Johansen Yield Theory)** ahşap birleşimlerdeki tekil bir pim/çivinin taşıma kapasitesini iki ana mekanizmanın etkileşimiyle modeller: **ahşabın ezilme dayanımı ($f_{h,k}$)** ve **bağlayıcının plastik akma momenti ($M_{y,Rk}$)**.

* **Ahşap Kavela (`WoodenPeg` — Dal/Kazıktan bıçak/keserle yontulur, 0 demir):**
  - Sert ahşap kavelada ($d \approx 14\text{–}18\text{ mm}$) plastik eğilme rezervi düşüktür; malzeme **gevrek (brittle)** davranış gösterir.
  - Başlıca kırılma modu Johansen **Mod (a) / (b)** (ahşap ezilmesi veya kavelanın lifler arası kesilme/kırılması):
    $$F_{v,Rk,\text{peg}} = \min\!\left(f_{h,1,k}\, t_1\, d,\; f_{h,2,k}\, t_2\, d,\; \tau_{wood,shear} \frac{\pi d^2}{4}\right)$$
  - **Oyun mekaniği karşılığı:** Demirsiz erken çağda hayat kurtarır ancak yük kapasitesi sınırlıdır (~`950 N` kesme). Aşırı yükte eğilmez, **aniden çatlayarak kopar**. `[K]` ile sökülmeye çalışıldığında levye/keser baskısı kavelayı kırar (**sıfır geri kazanım / zero-salvage**).

* **Dövme Demir Çivi (`WroughtIronNail` — Örs üzerinde dövülür):**
  - Sünek demir gövde ($d \approx 5\text{–}7\text{ mm}$, $f_{u,k} \approx 380\text{ MPa}$) yüksek plastik eğilme momenti $M_{y,Rk} = 0.3 f_{u,k} d^{2.6}$ ve çekme/halat etkisi (rope effect $F_{ax,Rk}/4$) üretir.
  - Johansen **Mod (e) / (f)** (çivi içinde 1 veya 2 plastik mafsal oluşumu):
    $$F_{v,Rk,\text{nail}} = \sqrt{\frac{2\beta}{1+\beta}}\sqrt{2 M_{y,Rk}\, f_{h,1,k}\, d} + \frac{F_{ax,Rk}}{4}$$
  - **Oyun mekaniği karşılığı:** Kesme kapasitesi yüksektir (~`2400 N`) ve çekilmeye karşı yüksek eksenel direnç sunar. Aşırı yük bindiğinde veya `[K]` ile söküldüğünde kırılmak yerine **plastik olarak bükülür** ve envantere **`BentIronNail` (Yamulmuş Demir Çivi)** olarak düşer. Oyuncu `BentIronNail`'i örs/çekiçle tekrar düzeltip `WroughtIronNail`'e dönüştürebilir.

| Bağlayıcı Türü | Kesme Kapasitesi ($F_v$) | Çekme Kapasitesi ($F_{ax}$) | Kırılma Karakteri | `[K]` Söküm Sonucu | Başlıca Üretim Yolu |
| :--- | :---: | :---: | :--- | :--- | :--- |
| `WoodenPeg` | ~`950 N` | ~`280 N` | Gevrek (ani kopma) | Parçalanır (`0` iade) | `Stick` / `WoodenStake` + Bıçak/Keser |
| `WroughtIronNail` | ~`2400 N` | ~`1650 N` | Sünek (plastik bükülme) | `BentIronNail` iade | `WroughtIronBar` → Örs dövme (`8×`) |
| `TimberTenonWedge` | ~`3100 N` | ~`1900 N` | Sıkıştırma kilidi | Sağlam kama iadesi | Balta/Keser zıvana + kama |
| `LashingCord` | ~`650 N` | ~`520 N` | Lif kopması | Kısmi lif kaybı | `PlantFiber` sarma (ince dal/örgü) |
| `WetLimeMortar` → Cured | `120 N` → `4200 N` | `0 N` → `1850 N` | Zamanla sertleşme (sigmoid) | Kırılarak dökülür | `MortarBucket` + `ToolTrowel` |
| `ChiselIronPin` | ~`3600 N` | ~`2800 N` | Kaya ankraj kilidi | `BentIronNail` / kama | `ToolMasonChisel` + Demir çivi/kama |

### 3.2 Tek Çivi Dönme Mafsalı (Pivot) vs Çift Çivi Çift-Kuvvet Kilidi

Mekanik olarak tek bir çivi/kavela yalnızca konumsal ötelemeyi ($\mathbf{p}_{pin} = \text{sabit}$) kilitler; temas normali $\hat{\mathbf{n}}$ etrafındaki dönme serbestlik derecesini (1-DOF hinge/pivot) tam olarak kilitleyemez!

* **1 Bağlayıcı (`FastenerCount == 1`):**
  Parça ağırlık merkezi çivi noktasından $r_{arm} = \|\mathbf{c}_{CoM} - \mathbf{p}_{pin}\|$ uzaktaysa yerçekimi torku $\tau_{ext} = \|(\mathbf{c}_{CoM} - \mathbf{p}_{pin}) \times m\mathbf{g}\|$ oluşur. Çivi başı ile ahşap arasındaki sıkıştırma sürtünme torku $\tau_{clamp} = \mu_s F_{ax} r_{head} + M_{torsion}$ bu torku yenemezse ($\tau_{ext} > \tau_{clamp}$), parça **tek çivi etrafında dönerek sarkmaya başlar** (örneğin duvara tek çiviyle tutturulmuş uzun kalas sarkar!).
* **$\ge 2$ Bağlayıcı (`FastenerCount >= 2`, $d_{sep} \ge 0.08\text{ m}$):**
  İki çivi arasındaki mesafe $d_{sep} = \|\mathbf{p}_1 - \mathbf{p}_2\|$ bir kuvvet çifti (force couple) kolu yaratır:
  $$F_{couple} = \frac{\tau_{ext}}{d_{sep}}$$
  $d_{sep} \ge 0.08\text{ m}$ olduğunda dönme serbestliği kilitlenir ve yük güvenli biçimde [`CornerBond4Interface`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs) köşelerine aktarılır.

### 3.3 Kâgirde Taş Kaması ve Islak → Kurumuş Harç Kohezyon Eğrisi

* **Taş/Kaya Yüzeyine Çakma Yasağı:** `WroughtIronNail` doğrudan sert taşa/granite çakılmaya çalışılırsa çivi bükülür (`BentIronNail`) ve iş başarısız olur (`FastenerCompatibilityMatrix` tarafından reddedilir). Bunun yerine önce `ToolMasonChisel` ile yuva açılıp `ChiselIronPin` / `WoodenPeg` kama ankrajı yapılır ya da `ToolTrowel` ile harç sürülür.
* **Harç Priz (Kürlenme) Eğrisi:** Islak harç (`Cure01 = 0`) sürüldüğünde kohezyon neredeyse sıfırdır (`120 N`, yalnızca yapışma emmesi). Zamanla nem buharlaşması ve karbonatlaşma/hidratasyon ile kohezyon ve çekme dayanımı sigmoid/eksponansiyel eğri boyunca artar:
  $$\text{Cure}(t) = 1 - e^{-t / \tau_{cure}}, \qquad c_{eff} = c_{wet} + (c_{cured} - c_{wet})\,\text{Cure}(t)^2$$
  Kuruma tamamlanana kadar (`Cure01 < 0.45`) yüksek devrilme torklu duvar/kemer blokları harç içinde kayar veya çöker; geçici payanda (`TemporaryWoodBrace`) ya da alt destekle tutulmalıdır.

---

## 4. Endüstri ve Benzer Oyunların Kıyaslamalı Analizi

### 4.1 Referans Projeler

1. **Medieval Engineers (Keen Software House):**
   - *Çözümü:* Her yapı bloğu bileşik OBB (compound OBB) çarpıştırıcısına sahiptir; statik yapı bütünlüğü (Structural Integrity) bir kütle-yay / çerçeve grafiği olarak yalnızca blok eklendiğinde/kırıldığında yeniden değerlendirilir. Kopan alt küme dinamik rijit cisme dönüşür.
   - *Stratocraft Çıkarımı:* Stratocraft'ın `TimberStaticEquilibriumSolver` olay-tabanlı modeliyle birebir örtüşür; ancak *Medieval Engineers* ızgara bloklarına bağlıyken Stratocraft serbest yüzey teması + gerçek parça-parça OBB/silindir manifoldunu kullanır.
2. **Valheim (Iron Gate):**
   - *Çözümü:* Varsayılan davranış agresif mıknatıs kenetlenmesidir (snap-point dominance); oyuncu `[Shift]` tuşuna basılı tutarak serbest yerleştirmeye geçer. Ancak parçalar temas ettiği yüzeyle fiziksel kayma/devrilme yaşamaz, doğrudan havada donar; destek yalnızca zemine olan renk kodlu graf mesafesidir.
   - *Stratocraft Çıkarımı (Tersine Çevrilmiş Felsefe):* Stratocraft'ta **varsayılan mod Serbest Fiziksel Yerleştirme**, `[Ctrl]` ise **isteğe bağlı kenar/köşe hizalama kilididir**. Ayrıca sabitlenmemiş parça havada asılı kalmaz, yerçekimiyle kayar veya devrilir.
3. **Sons of the Forest (Endnight Games):**
   - *Çözümü:* Bağlamsal ışın-yüzey tahminiyle tomruk ve kalasları mevcut yapıya yaslar/döşer; her tomruk ve yarım kalas bağımsız nesne olarak sökülebilir ve destek yıkıldığında dinamik fizik parçalarına dönüşür.
   - *Stratocraft Çıkarımı:* Kesilen gerçek uzunluk/kalınlıkta kalas ve tomrukların ızgara kafesine sıkışmadan yüzey teğetiyle konabilmesi; fark olarak Stratocraft'ta gerçek OBB-OBB SAT, CoM poligon testi ve görsel çivi/kavela gereksinimi vardır.
4. **Kingdom Come: Deliverance / Green Hell / Besiege:**
   - *KCD / Green Hell:* Fiziksel aksiyonlar sırasında dünyadaki gerçek temas hedefine kilitlenen çift-el etkileşimi (sol el sabitleme, sağ el alet hareketi) oyuncuya "gerçekten inşa ediyorum" hissi verir.
   - *Besiege:* Bağlayıcıların (brace, hinge, pin) sonlu tork/kesme limitleri vardır; tek nokta bağlantısı eksen etrafında döner, iki ayrı nokta bağlantısı çerçeveyi kilitler.
   - *Stratocraft Çıkarımı:* `WorldTargetDualHandIkSequencer` ile sol el parçayı tutarken sağ el kemerden çekici çekip `ContactManifold4` üzerindeki gerçek çivi başına 3 darbe indirir; `FastenerCompatibilityMatrix` + `CornerBond4Interface` ise *Besiege* benzeri tek-pim pivot / çift-pim kilit dinamiğini `0 B GC` ile uygular.

### 4.2 Endüstri Karşılaştırma Matrisi

| Özellik / Mimari Boyut | *Medieval Engineers* | *Valheim* | *Sons of the Forest* | *Besiege / Green Hell* | **Stratocraft Hedef Mimarisi** |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Yerleştirme Varsayılanı** | Izgara (Grid) | Otomatik Snap (`Shift` serbest) | Bağlamsal yarı-serbest | Bağlamsal / düğüm | **%100 Serbest Yüzey (`[Ctrl]` isteğe bağlı hiza)** |
| **Çarpışma Şekli** | Bileşik OBB (PhysX/Havok) | Basit Box (PhysX) | Yaklaşık kapsül/kutu | Bileşik Primitif | **Saf C# `0-GC` OBB-OBB, OBB-Silindir, OBB-Voksel SAT** |
| **Temas & CoM Kontrolü** | Yok (ızgara kilitli) | Yok (havada snap) | Kısmi destek grafı | Rijit ağırlık dağılımı | **Sutherland-Hodgman `1..4` Manifold + Andrew Hull CoM** |
| **Eğim Kayması** | Yok | Yok | Yok | Kısmi sürtünme | **Coulomb Konisi ($\tan\theta > \mu_s$) → `XPBD` Kayma** |
| **Bağlayıcı Fiziği** | Kaynaklı blok | Yok (büyülü snap) | Tek tip çivi/yok | Pim/kiriş serbestliği | **Eurocode 5 (`WoodenPeg` gevrek vs `WroughtIronNail` sünek) + Harç kür** |
| **1 vs 2 Çivi Kinematiği** | N/A | N/A | N/A | Tek pim döner | **1 çivi = 1-DOF pivot sarkma; $\ge 2$ çivi = Çift-kuvvet kilidi** |
| **Oyuncu El Animasyonu** | Genel el sallama | Çekiç parıltısı | Tek tip yerleştirme | Sabit kamera | **Dünya-Hedefli Çift El IK (Sol Baskı + Sağ 3 Çekiç Darbesi)** |
| **Kararlı Durum CPU / GC** | Orta (PhysX gövdeler) | Çok düşük | Orta | Yüksek (aktif sim) | **`0.00 ms` uyuyan ada + `0 B/kare` GC** |

---

## 5. Stratocraft Mimari Çıkarımları (DOK4 İçin Tasarım Sözleşmeleri)

1. **Saf C# `Stratocraft.Physics.RigidTimber` Çekirdeği:** Tüm SAT, Eberly silindir mesafesi, Sutherland-Hodgman kırpma, Andrew's Monotone Chain ve `FastenerCompatibilityMatrix` sınıfları `UnityEngine` bağımlılığı olmadan `System.Numerics` ile yazılacaktır. Böylece hem Unity 6 canlı çalışma zamanında hem de `Tests/StandaloneCoreTests` NUnit paketinde sıfır farkla test edilecektir.
2. **Sıfır GC Tahsisi:** Tüm temas çözücüler `stackalloc`, `Span<T>`, `in`/`out` struct geçişi ve `[ThreadStatic]` sabit tamponlar kullanacaktır; `Update` / `StepActiveDynamics` içinde asla `new List<>()` veya `new Vector3[]` oluşturulmayacaktır.
3. **Çift Katmanlı Güvenlik (PhysX'siz Kesinlik):** `NearPhysicsColliderRadius = -1` olsa bile `UniversalCollisionAndSupportSolver` doğrudan `IVoxelSoilSampler` ve aktif parça havuzu üzerinden çalıştığı için hiçbir kalas, kapı, mobilya veya kütük zeminden aşağı düşmeyecektir.
4. **Modüler Ürün Kartı Uyumu:** Her yeni yetenek (`UniversalCollisionAndSupportSolver`, `FastenerCompatibilityMatrix`, `WorldTargetDualHandIkSequencer`), [Modüler Çekirdek Mimari — DOK4](../modlanabilir-cekirdek-mimari/DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) doğrultusunda tek sorumluluklu arayüzler arkasında izole edilerek `Stage1InteractivePlayController` şişkinliğini azaltacaktır.
