# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması: Başkaları Nasıl Yapmış?

> **Doküman Seti Gezinme:** [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **[DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Araştırma Amacı ve Yöntem

[DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de gördüğümüz gibi, yalnızca sezgisel BFS ve 2B konveks zarf kurallarıyla bir binanın gerçekçi kısmi çökmesini, konsol eğilmesini ve çok katlı yük aktarımını sağlamak imkânsızdır. Öte yandan, klasik inşaat mühendisliği Sonlu Elemanlar (FEM) yazılımlarını her tuğla için doğrudan oyun içine koymak 60 FPS bütçesini aşar.

Bu dokümanda, oyun endüstrisinde ve yapı mühendisliğinde bu problemi başarıyla çözmüş **5 doğrulanmış referans alanı** karşılaştırmalı olarak incelenmiş ve Stratocraft için **3-Katmanlı Olay-Tabanlı Hibrit Statik Mimari** seçilmiştir.

---

## 2. Doğrulanmış 5 Referans Alanı

### 2.1 Red Faction: Guerrilla (Geo-Mod 2.0) — Oyun Dünyasında Stres Grafı ile Kısmi Yıkım

**Anlaşılır Özet:** Volition ekibi, ilk *Red Faction* oyunundaki hacim kesme (CSG) yaklaşımı yerine *Red Faction: Guerrilla*'da önceden parçalanmış (pre-broken) yapı bileşenlerini Havok katı cisim motorunun üzerinde çalışan özel bir **stres ve kırılma grafı** ile birleştirmiştir. Bir binanın köşesi patlatıldığında tüm bina tek seferde havaya uçmaz; yük yeniden dağılır, gerilme sınırını aşan bağlantılar sırayla kopar ve üst katlar kendi ağırlığıyla eğilip çöker.

**Teknik Dersler ve Doğrulanmış Kaynaklar:**
- Havok gibi klasik katı cisim (rigid-body) fizik motorları tek başına büyük çok-parçalı yapıların statik dengesini kararlı tutamaz; statik denge mutlaka ayrı bir yapısal graf çözücüsüyle yürütülmeli, katı cisim motoru yalnızca kopan parçalara (dinamik faz) devredilmelidir.
- **Kaynaklar:**
  - Geo-Mod 2.0 Genel Mimari: [Red Faction Wiki — Geo-Mod 2.0](https://www.redfactionwiki.com/wiki/Geo-Mod_2.0)
  - GDC Sunumu (Eric Arnold, Volition): [GDC Vault — Living in a Stressful World](https://www.gdcvault.com/play/1014658/Living-in-a-Stressful-World)
  - Havok ve Yıkım Geliştirme Hikâyesi: [Studio Attic Salt — Red Faction Guerrilla Destructibility](https://www.studioatticsalt.com/the-creators-of-the-havok-engine-discouraged-the-authors-of-red-faction-guerrilla-from-destructibility-calling-it-impossible/)
  - Topluluk & Açık Kaynak İncelemeleri: [r/gamedev — Red Faction Guerrilla Destruction Tech](https://www.reddit.com/r/gamedev/comments/7yqgc7/red_faction_guerilla_destruction_tech_does_anyone/), [GitHub — rfg-physics-sandbox](https://github.com/DevelopmentStatus/rfg-physics-sandbox)

### 2.2 3B Çerçeve Doğrudan Rijitlik Yöntemi (3D Frame Sparse DSM: $K u = f$) ve Seyrek PCG

**Anlaşılır Özet:** Bir binanın kolonları, kirişleri ve döşemeleri bir düğüm-çubuk ağı (3B çerçeve) olarak modellendiğinde, her düğümün 6 serbestlik derecesi (3 eksende öteleme $u_x, u_y, u_z$ ve 3 eksende dönme $\theta_x, \theta_y, \theta_z$) vardır. Tüm yapının ağırlık ve dış kuvvet dengesi tek bir lineer denklem sistemiyle ($K u = f$) ifade edilir. Bu sistem çözüldüğünde her kirişin ne kadar eğildiği, her kolona ne kadar eksenel basınç ve eğilme momenti bindiği kesin matematiksel olarak bulunur; kütle kaybolmaz ve konsol taşması kendiliğinden ortaya çıkar.

**Teknik Dersler ve Doğrulanmış Kaynaklar:**
- Her 3B çerçeve çubuğunun yerel rijitlik matrisi **$12 \times 12$** boyutundadır:
  - 1 eksenel terim ($E A / L$),
  - 1 burulma terimi ($G J / L$),
  - 2 eksende eğilme + kesme ($4 \times 4$ $E I_z / L^3$ ve $E I_y / L^3$ blokları).
- Global rijitlik matrisi $K$ **simetrik pozitif tanımlı (SPD)** ve yüksek oranda **seyrektir (sparse)**. Büyük seyrek SPD sistemlerde doğrudan Cholesky ayrıştırması dolgu (fill-in) ve $O(n^3)$ bellek maliyeti yaratırken, **Önkoşullu Eşlenik Gradyan (PCG — Preconditioned Conjugate Gradient)** yalnızca seyrek matris-vektör çarpımı ($K p$) ile çok az bellek tüketir ve `6x6` Blok-Jacobi önkoşullayıcı ile birkaç on iterasyonda yakınsar.
- P-Delta ikincil etkileri ve Euler kolon burkulması, doğrusal çözümden elde edilen eksenel kuvvet $N$ ve moment $M$ kullanılarak eleman bazlı ek kontrol olarak uygulanır.
- **Kaynaklar:**
  - 3B Çerçeve Rijitlik Formülasyonu: [CivilAxis — Structural Analysis 3D](https://civilaxis.com/theory/structural-analysis-3d)
  - Doğrudan Rijitlik Yöntemi: [Wikipedia — Direct Stiffness Method](https://en.wikipedia.org/wiki/Direct_stiffness_method)
  - Eşlenik Gradyan Yöntemi: [Wikipedia — Conjugate Gradient Method](https://en.wikipedia.org/wiki/Conjugate_gradient_method)

### 2.3 Makro-Eleman (Super-Element), AEM, Teardown ve Poly Bridge

**Anlaşılır Özet:** 2 katlı bir evde tek tek dizilmiş `1.600` tuğlanın her birini 6 serbestlik dereceli ayrı düğüm yaparsak `9.600` denklem çıkar; bu gereksizdir. İnşaat mühendisliğinde **Makro-Eleman (Super-Element)** yöntemi, aynı duvardaki bitişik tuğlaları tek bir makro-panele indirgeyerek denklem sayısını 20 kat azaltır. **Uygulamalı Eleman Yöntemi (AEM)** ise elemanları arayüz yaylarıyla birleştirir ve gerilme sınırı aşıldığında yayı koparıp parçayı otomatik olarak düşmeye bırakır. *Teardown* hızlı ızgara/bağlantı kopması, *Poly Bridge* ise 2B çubuk-mafsal gerilme renk kodlaması konusunda iyi UX örnekleridir.

**Teknik Dersler ve Doğrulanmış Kaynaklar:**
- **Süper-Eleman İndirgemesi:** `1.600` tuğlalı bir 2 katlı ev, taşıyıcı kolon/kiriş düğümleri + birleştirilmiş duvar/döşeme makro-panelleri ile **`~60–100` yapısal düğüme (`360–600` DOF)** indirgenebilir.
- **AEM Kırılma Mantığı:** Her birleşimdeki normal + kesme yayları gerilme oranını (`stressRatio`) hesaplar; `stressRatio > 1.0` olan bağlar koparılır ve çözücü sadece kırılma varsa bir sonraki iterasyonu çalıştırır (progresif çökme).
- **Kaynaklar:**
  - 3B Makro-Eleman Yığma Modeli (panel başına 4 DOF + arayüz yayları): [Structural Academy — 3DMacro](https://structuralacademy.com/article/en/3DMacro)
  - Uygulamalı Eleman Yöntemi (Tagel-Din, normal/kesme yayları + otomatik ayrılma): [Wikipedia — Applied Element Method](https://en.wikipedia.org/wiki/Applied_element_method)
  - Voxel Bağlantı Kopması & SIMD: [80.lv — Teardown Voxel Destruction Tech](https://80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech)
  - 2B Çubuk/Mafsal Gerilme UX: [Wikipedia — Poly Bridge](https://en.wikipedia.org/wiki/Poly_Bridge)

### 2.4 Eurocode 2 / 3 / 5 / 6 Gerçek Malzeme Tabloları ve Euler Burkulması

**Anlaşılır Özet:** Stratocraft'taki 5 yapı ekolünün uydurma sabitlerle değil, gerçek mühendislik oranlarıyla davranması için Avrupa Yapı Standartları (Eurocode 2 Beton, Eurocode 3 Çelik, Eurocode 5 Ahşap, Eurocode 6 Yığma) ve Euler burkulma denklemi temel alınmıştır.

| Malzeme / Ekol | Standart | Yoğunluk $\rho$ (`kg/m³`) | Elastisite Modülü $E$ (`GPa`) | Kayma Modülü $G$ (`GPa`) | Basınç Dayanımı (`MPa`) | Çekme / Eğilme Dayanımı (`MPa`) | Kaynak |
| :--- | :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Beton C20/25** | Eurocode 2 | `2500` (donatılı) | `29.96` | `12.48` ($\nu=0.2$) | $f_{ck} = 20$ | $f_{ctm} = 2.21$ (+donatı) | [EurocodeApplied EN 1992](https://eurocodeapplied.com/design/en1992/concrete-design-properties), [Concrete Centre](https://www.concrete.org.uk/fingertips/basic-properties/) |
| **Beton C25/30** | Eurocode 2 | `2500` (donatılı) | `31.48` | `13.12` ($\nu=0.2$) | $f_{ck} = 25$ | $f_{ctm} = 2.56$ (+donatı) | [EurocodeApplied EN 1992](https://eurocodeapplied.com/design/en1992/concrete-design-properties) |
| **Beton C30/37** | Eurocode 2 | `2500` (donatılı) | `32.84` | `13.68` ($\nu=0.2$) | $f_{ck} = 30$ | $f_{ctm} = 2.90$ (+donatı) | [EurocodeApplied EN 1992](https://eurocodeapplied.com/design/en1992/concrete-design-properties) |
| **Beton C40/50** | Eurocode 2 | `2500` (donatılı) | `35.22` | `14.68` ($\nu=0.2$) | $f_{ck} = 40$ | $f_{ctm} = 3.51$ (+donatı) | [EurocodeApplied EN 1992](https://eurocodeapplied.com/design/en1992/concrete-design-properties) |
| **Yapı Çeliği S235..S460** | Eurocode 3 | `7850` | `210.0` | `81.0` ($\nu=0.30$) | $f_y = 235..460$ | $f_y = 235..460$ | [EurocodeApplied EN 1993](https://eurocodeapplied.com/design/en1993/steel-design-properties) |
| **Yapı Ahşabı C24** | Eurocode 5 | `420` (ort.) | `11.0` ($E_{0,mean}$) | `0.69` ($G_{mean}$) | $f_{c,0,k} = 21.0$ | $f_{m,k} = 24.0$, $f_{t,0,k} = 14.5$, $f_{v,k} = 4.0$ | [CivilAxis Timber C24](https://civilaxis.com/timber-catalogue/reference/lumber/c24) |
| **Yığma Tuğla / Taş** | Eurocode 6 | `1800` / `2400` | $1000 \cdot f_k$ (`~8.9 GPa`) | `~0.4 E` | $f_k = K \cdot f_b^{0.7} f_m^{0.3}$ (ör. `8.94 MPa`) | $f_{vk} = f_{vk0} + 0.4 \sigma_d$ (çekme $\approx 0.1–0.2$ MPa) | [FineSoftware EC6](https://www.finesoftware.eu/help/finec/en/material-characteristics-05/), [Reuven Masonry Wall](https://reuven.tools/tools/masonry-wall/) |

- **Euler Kritik Burkulma Yükü:** İnce uzun kolonlarda eksenel basınç kırılmasından önce burkulma gerçekleşir:
  $$P_{cr} = \frac{\pi^2 E I}{(K \cdot L)^2}$$
  ([Wikipedia — Euler's Critical Load](https://en.wikipedia.org/wiki/Euler%27s_critical_load); burada $K$ mesnet efektif boy katsayısı: iki ucu ankastre `0.5`, bir ucu ankastre/mafsallı `0.7`, iki ucu mafsallı `1.0`, serbest konsol kolon `2.0`).

### 2.5 Unity Burst, `IJob`, `NativeArray` CSR ve Uyuyan Adalar (Sleeping Islands)

**Anlaşılır Özet:** Bilimsel hesaplamayı Unity içinde 0 çöp bellek (GC) ile milisaniye altında koşmanın kanıtlanmış yolu, tamamen yönetilmeyen (blittable/unmanaged) veri yapılarıyla Unity Burst derleyicisi üzerinde `IJob` çalıştırmaktır. Rijitlik matrisi sıkıştırılmış satır formatında (**CSR**) düz `NativeArray<float>`/`NativeArray<int>` dizilerinde tutulur. Hiç dokunulmayan binalar ise Box2D'nin **Uyuyan Adalar (Sleeping Islands)** prensibiyle uykuda kalır ve `0.00 ms` CPU harcar.

**Teknik Dersler ve Doğrulanmış Kaynaklar:**
- **Burst HPC Kuralları:** `NativeArray<T>` ve blittable `struct` kullanımı ile SIMD vektörleştirme ve `0 B/frame` GC Alloc sağlanır. ([Unity Burst 1.8 HPC Overview](https://docs.unity3d.com/Packages/com.unity.burst@1.8/manual/csharp-hpc-overview.html), [Burst C# Type Support](https://docs.unity3d.com/Packages/com.unity.burst@1.8/manual/csharp-type-support.html), [Unity 6 IJob](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/ijob), [Unity 6 NativeContainer](https://docs.unity.com/en-us/engine/6000.7/script-reference/unity/jobs/native-container)).
- **CSR (Compressed Sparse Row) Formatı:** Üç düz dizi — `V[NNZ]` (sıfır olmayan değerler), `COL_INDEX[NNZ]` (sütun indisleri) ve `ROW_INDEX[m + 1]` (satır başlangıç ofsetleri) — önbellek dostu $K p$ çarpımı verir ([Wikipedia — Sparse Matrix](https://en.wikipedia.org/wiki/Sparse_matrix)).
- **Uyuyan Adalar (Sleeping Islands):** Erin Catto'nun Box2D ada mimarisinde olduğu gibi, grafik bağlantılı her bina bağımsız bir adadır; yalnızca kirli (dirty) işaretlenen ada çözülür ([Box2D — Simulation Islands](https://box2d.org/posts/2023/10/simulation-islands/)).
- **Bütçe Notu:** Hedeflediğimiz `< 1.5 ms` olay anı çözüm süresi resmi bir Unity ölçümü değil, Stratocraft'ın `~60–100` düğümlü Süper-Eleman CSR+PCG Burst işi için belirlediği **mimari performans bütçesidir** ve `Faz S5` benchmark testleriyle doğrulanacaktır.

---

## 3. Alternatif Yaklaşımların Karşılaştırmalı Analizi

| Yaklaşım | Konsol & Kısmi Çökme Doğruluğu | 1.600 Tuğlalı Evde Çözüm Maliyeti | Boşta CPU | Bellek / GC | Stratocraft Uygunluğu |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **1. Mevcut Sezgisel BFS + 2B Hull** | Çok Düşük (HATA-3 uçan ön cephe, %45 kütle kaybı) | `~0.4 ms` | `0.00 ms` | Düşük | **Yetersiz** — sürekli yeni yama gerektirir. |
| **2. Her Tuğla İçin Saf 3B FEM** | Çok Yüksek | `> 40–150 ms` (9.600+ DOF) | `0.00 ms` | Yüksek | **Ağır** — 60 FPS olay bütçesini aşar. |
| **3. Saf Katı Cisim + Yay (AEM/PhysX)** | Orta (yay salınımı / patlama riski) | Her karede `> 8 ms` | Yüksek (`> 5 ms`) | Orta | **Uygun Değil** — boşta `0.00 ms` kuralını bozar. |
| **4. Yalnızca Voxel Bağlantı Kopması (Teardown)** | Düşük (gerçek eğilme/moment yok) | `< 0.5 ms` | `0.00 ms` | Düşük | **Eksik** — betonarme/çelik/ahşap ekol farkını veremez. |
| **5. Seçilen: 3-Katmanlı Olay-Tabanlı Hibrit Statik Mimari** | **Yüksek** (Gerçek 6-DOF $Ku=f$ + Eurocode + Progresif Kırılma) | **`< 1.5 ms` hedef** (`~80` düğüm Burst CSR PCG) | **`0.00 ms`** | **`0 B` GC** | **En Uygun** — gerçek mühendislik + oyun hızı. |

---

## 4. Seçilen Mimari: 3-Katmanlı Olay-Tabanlı Hibrit Statik Mimari

Stratocraft için seçilen mimari üç net katmandan oluşur:

1. **Katman 1 — Uyuyan Adalar, Voxel-Direct Zemin Ankrajı ve Yüzen Ada Süpürücü:**
   - Sakin binalar tamamen uykudadır (`0.00 ms/kare`).
   - Herhangi bir kazı, patlama, düzleme, parça ekleme/kırma veya kalıp sökümü olduğunda önce zemin ankrajları gerçek voxel dünyasından anında doğrulanır (`StripUnderminedGroundAnchors`) ve arazi tarafında kopan yüzen voxel parçaları süpürülür (`FloatingVoxelIslandSweeper`).
2. **Katman 2 — Süper-Eleman Birleştirici + 6-DOF CSR Sparse DSM Burst PCG Çözücü:**
   - Kirlenen yapı adasındaki yüzlerce/binlerce bitişik tuğla, kalas ve döşeme dilimi, taşıyıcı düğüm ve duvar/döşeme makro-panellerine birleştirilir (`1.600 parça -> ~60–100 düğüm`).
   - Unity Burst `IJob` içinde `12x12` 3B çerçeve eleman matrisleri `CSR` (`NativeArray<float>`) formatında toplanır; `6x6` Blok-Jacobi önkoşullayıcılı PCG ile $K u = f$ çözülür (`0 B` GC).
   - Her eleman ve arayüz bağında Eurocode 2/3/5/6 + Euler burkulma + $N$-$M$-$V$-$T$ kesit etkileşim oranı (`Demand / Capacity`) hesaplanır.
   - Oranı `0.85..1.00` aralığında olanlar görsel/işitsel çatlak uyarısı üretir; `> 1.00` olan en kritik kesit/bağlar kırılır ve döngü (en fazla `MaxProgressivePasses = 6`) yeni denge bulunana kadar tekrarlanır.
3. **Katman 3 — Dinamik Yıkılma, Domino Darbe ve Enkaz:**
   - Denge grafından kopan parçalar (ve altındaki desteği kaybeden şömine/baca gibi donatılar) `DynamicActive` katı cisim fazına geçer.
   - Düşen ağır kütleler altındaki döşeme veya duvarlara çarptığında anlık darbe kuvvetini ($F_{\text{imp}} \approx \Delta p / \Delta t$) Katman 2'ye dış kuvvet vektörü $f$ olarak geri besler ve gerçekçi domino yıkılmasını tetikler.
