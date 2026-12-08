# 🌍 DOK3 — Endüstri, Benzer Projeler ve Teknoloji Karşılaştırma Araştırması (Başkaları Nasıl Yapmış?)

> **Doküman Ailesi Navigasyonu:**
> [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **[DOK3: Endüstri & Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Oyun ve Açık Kaynak Motor İncelemeleri (12 Proje — Birebir Karşılaştırmalı)

### 1.1. Minecraft (Java & Bedrock) + Sodium + Distant Horizons + C2ME
- **Teknoloji & Render:** Java Edition LWJGL/OpenGL, Bedrock Edition C++ **RenderDragon** (DX12/Vulkan/Metal) ve sıkıştırılmış **LevelDB** (`SubChunk` anahtarlı) kullanır. **Sodium**, chunk'ları `8×4×8` (`256` section) **`RenderRegion`** gruplarında toplar, `BufferArena` ile tek büyük GPU tamponuna yazar, draw meta verisini JVM heap dışındaki 48-byte **`SectionRenderDataUnsafe`** struct'larında tutar ve **`MultiDrawBatch` / `VKIndirectDrawBatch`** ile tek komutla çizer.
- **Hızlı Uçuş & Akış:** **C2ME**, `FlowSched` DAG zamanlayıcısı ve **Density Function Compiler (DFC)** (gürültü ağaçlarını JIT-uyumlu lineer bytecode'a derler) ile dünya üretimini paralel yürütür; `NoTickSystem` uzak chunk'ları entity ticklemeden servis eder. **Sodium**, graph occlusion (`OcclusionCuller`) + anlık immutable **`LevelSlice`** kopyalarıyla worker thread'de mesh üretir ve **`UploadDurationEstimator` / `StagingBuffer`** ile GPU yüklemelerini kare bütçesine göre böler. **Distant Horizons**, `MovableGridRingList` üzerinde **`3×3` kök `LodQuadTree`** tutar, Varint + LZ4/Zstd ile SQLite veritabanına yazar ve **`PriorityTaskPicker`** (*en kısa toplam çalışma süresi adalet zamanlayıcısı*) ile hızlı uçuşta dünya üretiminin IO veya meshing'i aç bırakmasını (starvation) önler.
- **Stratocraft ile Farkımız Ne?** Bizde GPU `BufferArena` / Indirect Draw yok (her chunk ayrı `MeshFilter`/`MeshRenderer`), arka plan kuyruğumuz tek-slot ve geri basınç (backpressure) yok, `3×3` senkron ana-thread tuzağına düşüyoruz ve Metropol için `LodQuadTree` / `DelayedDataSourceSaveCache` gibi hiçbir uzak LOD katmanımız çalışmıyor.
- **Kaynaklar:** `minecraft.wiki/w/Chunk`, `minecraft.wiki/w/Bedrock_Edition_level_format`, `minecraft.wiki/w/RenderDragon`, `github.com/CaffeineMC/sodium`, `deepwiki.com/CaffeineMC/sodium/3.1-chunk-rendering-pipeline`, `deepwiki.com/CaffeineMC/sodium/3.4-gpu-memory-management`, `github.com/RelativityMC/C2ME-fabric`, `deepwiki.com/RelativityMC/C2ME-fabric/6.4-density-function-compiler-(dfc)`, `deepwiki.com/rinpoche-peregrine/distant-horizons-core/4.1-lodquadtree-and-render-section-management`, `deepwiki.com/rinpoche-peregrine/distant-horizons-core/9.1-thread-pool-architecture-(prioritytaskpicker-and-threadpoolutil)`.

### 1.2. Valheim (Unity) + ValheimPerformanceOptimizations (VPO 2.0)
- **Teknoloji & Dünya Akışı:** Unity motoru. Dünya `64m × 64m` **`ZoneSystem`** hücrelerine bölünür; oyuncu etrafında `9×9` üretilir, `5×5` aktif tutulur. Her kare yükleme `1 zone / 0.1 sn` (hız sınırlı) yapılır ve bölgeden çıktıktan `10 sn` sonra `ZNetScene.RemoveObjects` ile **`Object.Destroy`** edilerek sahneden boşaltılır; hafif **`ZDO` (Zone Data Object)** verisi ise bellekte kalır.
- **Yapısal Fizik (`WearNTear`):** Her kare rigid-body çözmez; yalnızca parça eklendiğinde/yıkıldığında `UpdateSupport()` ile malzeme katsayılarına göre destek değeri yayar (`0.150.3` yamasıyla her 1m arazi kazısı ayrı ZDO yerine **`TerrainComp`** içinde birleştirilmiştir).
- **Bilinen Sınırlar & VPO Çözümü:** Vanilla Valheim'da `15,000+` `GameObject` kurulu şehirlerde Unity'nin her kare tüm `Renderer`'ları CPU'da toplaması (ve shadow light başına `6×` küp harita çizmesi) FPS'i çökertir. **VPO 2.0 modu** binaları, ağaçları ve taşları **GPU-Driven Indirect Renderer** ile çizerek, Burst arazi üretimi ve threaded collision baking ekleyerek bu sınırı aşmıştır.
- **Stratocraft ile Farkımız Ne?** Valheim da Unity kullanıyor ama `64m ZoneSystem` ile binaları `ZNetScene`'den **gerçekten boşaltıyor (unload/destroy)** ve veriyi hafif `ZDO`'da saklıyor. Biz `UnloadChunk`'ta sadece vokseli silip `51,512` `RigidStructurePiece` ve `2,365` mobilyayı sahnede bırakıyoruz.
- **Kaynaklar:** `gamever.io/knowledge-base/how-valheim-loads-the-world-zones-zdos-and-why-big-bases-cost-performance`, `github.com/ontrigger/ValheimPerformanceOptimizations`, `github.com/SAT155/ValheimModdingNotesForClaude/blob/main/docs/game/network-objects.md`, `reddit.com/r/valheim/comments/mu0ifi/patch_notes_01503/`.

### 1.3. Astroneer (UE4 + Özel C++ Vokseller)
- **Teknoloji & Akış:** İlk prototipte Unity limitlerine takılıp tam C++ kaynak erişimi için UE4'e geçmiştir. **Terrain 2.0** yeniden yazımı ile tüm gezegen parametrelerini başlangıçta actor hiyerarşisi olarak tutmak yerine, komşudan bağımsız **durumsuz (stateless) katmanlı gürültü** fonksiyonlarına geçmiştir. Vokseller (`SDF`) yalnızca değişen chunk'ta Marching Cubes + çarpışma mesh'i yeniden üretir.
- **Nesne Akışı & Materyal:** Early Access'te `10,000+` nesnenin hiç silinmemesi yüzünden performans çökünce, **Patch 125** ile tüm yaprak, eşya, üs modülü ve araçlar için **mesafe bazlı streaming/unloading** eklendi. Tüm materyaller **tek Master Material + UV Atlas** içinde birleştirildi.
- **Stratocraft ile Farkımız Ne?** Astroneer'in Patch 125 öncesi `10,000+` nesneyi hiç silmeme hatası, şu an bizim Kuzey Metropolü'nde yaşadığımız `51,512` parça birikiminin birebir aynısıdır! Astroneer bunu **mesafe bazlı entity/yapı unloading** ile çözdü.
- **Kaynaklar:** `unrealengine.com/en-US/spotlights/how-system-era-softworks-leveraged-ue4-to-create-astroneer-s-wonderful-universe`, `gamedeveloper.com/design/what-i-astroneer-i-s-devs-learned-while-leaving-early-access`, `blog.astroneer.space/p/going-faster/`.

### 1.4. No Man's Sky (Hello Games Özel C++ Motoru)
- **Teknoloji & Hızlı Uçuş:** Özel C++ motor. **6-byte sıkıştırılmamış RAM voksel** (2B yoğunluk, 2B iki materyal, 2B karışım) ve **6 seviyeli Voxel Region Octree** kullanır; her kaba seviye bölge boyutunu 2× büyütüp düşey çözünürlüğü düşürerek uzay gemisi hızında (`100+ m/s`) bile altından teren üretir. Ağır işler overlapping çok-iş-parçacıklı aşamalarda (2D -> 3D gürültü -> Dual Contouring -> **fizik/navmesh pişirme** -> GPU compute shader bitki dağılımı) akar. McKendrick, **gerçek zamanlı fizik/navmesh pişirmenin voksel poligonizasyonundan daha pahalı** olduğunu vurgular.
- **Uzak Yerleşke & Pop-in:** Binalar voksel üretilmeden önce görünmek zorunda olduğu için küre üzerinde **offset grid** ile analitik bina konumları hesaplanır; LOD 2 aşamasında **impostor** yerleşir ve shader **dither fade (`0..1`)** ile yumuşak geçer.
- **Stratocraft ile Farkımız Ne?** NMS fizik pişirmenin en pahalı adım olduğunu bilip asenkron tutuyor ve uzak binaları analitik Impostor olarak gösteriyor. Biz ise `ScheduleAsyncColliderBake().Complete()` ile PhysX pişirmesini ana thread'de senkron kilitleyip uzak binalar için hiçbir Impostor çizmiyoruz.
- **Kaynaklar:** `gdcvault.com/play/1024265/Continuous-World-Generation-in-No`, `github.com/depuschm/procedural-generation-guidelines/blob/main/examples/no-mans-sky/README.md`.

### 1.5. Vintage Story (C# / OpenTK)
- **Teknoloji & Bellek:** Saf C# + OpenTK (OpenGL). `32³` chunk-yerel blok paleti, paylaşımlı şekil mesh'leri ve GPU VRAM havuzları (**`MeshDataPoolManager`** + bounding-sphere/far-LOD destekli **`ModelDataPoolLocation`**) kullanır. CPU'daki geçici tessellation tamponu VRAM'e yüklenince **CPU RAM'den serbest bırakılır**.
- **Mikro-Voksel & Akış:** `16³` kesilebilir bloklar (`BEMicroBlock`) 32-bit paketli **`VoxelCuboids`** ve **3D greedy cuboid merging** (`TryGrowX/Y/Z`) ile minimum kutulara indirgenir. Sunucu chunk ikametini (residency) disk I/O'dan ayırır.
- **Stratocraft ile Farkımız Ne?** Vintage Story de C# kullanıyor ama her blok/mobilya için ayrı `Mesh` ve `GameObject` yaratmak yerine geometrileri şekil başına paylaşıyor ve CPU tessellation sonrası tamponları boşaltıyor. Bizde `2,365` mobilyanın her biri kendi `UnityEngine.Mesh` örneğine sahip.
- **Kaynaklar:** `ogyrecdev.github.io/posts/vintage-story-engine-notes/`, `deepwiki.com/anegostudios/vssurvivalmod/5.1-microblock-and-chiseling-system`, `wiki.vintagestory.at/Modding:Render_Stages`.

### 1.6. Enshrouded (Keen Games Özel C++ "Holistic" Motoru)
- **Teknoloji & Render:** Özel C++ Vulkan-only motor. RTTI olmadan `12,646` statik tip ve **load-in-place (`keen::X`)** ikili `.kfc` varlık formatı kullanır. Vokseller **`0.5 m`** çözünürlüklü **`u16`** (8-bit materyal + 8-bit yoğunluk) olarak **seyrek 7-seviyeli tile piramitleri** (sparse pyramids) + RLE sıkıştırma ile saklanır ve **Naive Surface Nets** (`127.5` eşiği) ile meshlenir. Işıklandırma **Stochastic SDF Ray-Marched GI**, sis/bulut ise froxel + voxel-accelerated raymarching ile tamamen dinamiktir. Fizik için basitleştirilmiş çarpışma mesh'leri + uzamsal hashing + swept-volume kontrolleri çalışır.
- **Stratocraft ile Farkımız Ne?** Stratocraft'ın kendi Surface Nets + malzeme LUT konsepti Enshrouded ile aynı ruha sahiptir; fark şu ki Enshrouded boş hacimleri 7-seviyeli seyrek piramitle atlayıp tüm mesh/GPU işini C++/Vulkan havuzlarında ve basitleştirilmiş çarpışma mesh'lerinde tutar.
- **Kaynaklar:** `nickroho.com/blog/voxel-systems-at-scale-lessons-from-building-enshrouded`, `nickroho.com/projects/voxel-engine-keen-games`, `github.com/Mosberg/universal-modder-plus/blob/main/knowledge/games/enshrouded/enshrouded-reading-the-keen-holistic-engine-statically.md`, `graphicsprogrammingconference.com/archive/2024/`, `graphicsprogrammingconference.com/2025/`.

### 1.7. Veloren (Açık Kaynak Rust / WGPU)
- **Teknoloji & Akış:** Rust, `WGPU`, `Specs ECS`, `rayon` ve `tokio` + **Reversed-Z** derinlik tamponu. Dünya başında `rayon` ile makro **`WorldSim`** (`SimChunk`: yükseklik, nehir akışı, iklim) üretilir. Şehirler `Plot -> TileGrid -> Painter` ve `.vox` ile kurulur; ancak uzaktaki tüm şehir/arazi için `WorldSim` verisinden **`lod_terrain`**, yapılar için sadeleştirilmiş **`.obj` LOD modelleri** (`house.obj`, `giant_tree.obj`) ve NPC'ler için `figure_lod_render_distance` çalışır. Çimler/küçük objeler instanced sprite shader ile çizilir.
- **Stratocraft ile Farkımız Ne?** Veloren şehir ve ağaçları uzak mesafede hafif `.obj` LOD ve instanced sprite olarak gösterir; biz tüm şehri uzaktan beri full fiziksel `RigidStructurePiece` + `14 GO/ağaç` olarak tutuyoruz.
- **Kaynaklar:** `deepwiki.com/veloren/veloren/4.1-world-generation-pipeline`, `deepwiki.com/veloren/veloren/4.3-civilizations-and-sites`, `deepwiki.com/veloren/veloren/5.2-scene-management`, `deepwiki.com/veloren/veloren/5.3-terrain-rendering`.

### 1.8. Luanti / Minetest (Açık Kaynak C++ / Irrlicht)
- **Teknoloji & Akış:** C++ / OpenGL (`16³` `MapBlock`). Eksik blokları sınırlı kuyruklu (`m_qlimit_total`, `m_qlimit_generate`) **`EmergeThread`** havuzu üretir, istemcide **`MeshUpdateQueue`** önceliklendirip arka plan **`MeshGeneratorThread`** ile meshler. Çizimde **BFS + Raytraced Occlusion Culling** ve **`MeshGrid`** (komşu blokları tek mesh/materyal grubunda birleştirme) kullanır.
- **Stratocraft ile Farkımız Ne?** Bizde tek `Task.Run` slotu ve senkron `3×3` fallback varken, Luanti çoklu `EmergeThread` + deduplicated `MeshUpdateQueue` ile ana thread'i hiç kilitlemez.
- **Kaynaklar:** `deepwiki.com/luanti-org/luanti/4.3-map-generation`, `deepwiki.com/luanti-org/luanti/7.3-client-map-rendering`, `deepwiki.com/luanti-org/luanti/7.4-mesh-generation`.

### 1.9. Rust (Unity — Facepunch)
- **Teknoloji & Render:** Unity içinde **Graphics Jobs**, **`RendererBatch` / `MeshBatch`**, **`MeshLOD`**, **Texture Atlasing**, **`Max Tree Meshes`** sınırı ve **özel donanımsal Tree Impostor renderer** kullanır (`Outpost: 4.4M -> 2.2M tris, 1347 -> 829 SetPass`).
- **Hızlı Helikopter Uçuşu & Üs Akışı:** Büyük anıtlar iç üçgenleri `MeshTrimmer` ile budanmış **HLOD** proxy mesh olarak yüklenir; Prefab havuzları **yükleme ekranında** doldurulup GC temizlenir (üs akış tahsisatı **`417 KB → 15 KB`**). Yapısal stabilite (`StabilityEntity`) fizik sorgusu yerine **statik soket-bağ grafiği** + statik uzamsal grid üzerinden hesaplanır. Uzak entityler için **Network LOD** (`%75` trafik azaltma) ve oda bazlı occlusion caching çalışır.
- **Stratocraft ile Farkımız Ne?** Rust **aynı Unity motoru** içinde `Tree Impostor` + anıt `HLOD` + yükleme-ekranı prefab havuzu + `MeshBatch` ile helikopter hızında donmasız uçuş başarır. Biz aynı Unity içinde ağaç başına `14 GameObject`, sıfır HLOD ve sıfır mobilya prefab/mesh paylaşımıyla çalışıyoruz.
- **Kaynaklar:** `rust.facepunch.com/news/the-performance-update`, `sanguinerust.com/blog/rust-performance-network-lod-commits`, `sanguinerust.com/blog/rust-fps-building-batching-map-open-commits`, `commits.facepunch.com/r/rust_reboot/main/occlusion_culling_toggle_fix/batch_culling_fixes`.

### 1.10. 7 Days to Die (Unity)
- **Teknoloji & Şehirler:** Unity üzerinde hibrit voksel + yumuşak arazi. Her büyük POI için önceden fırınlanmış **`.mesh` Impostor** dosyası bulunur; oyuncu binayı modifiye ederse **`DynamicMesh`** arka planda impostoru günceller. Yoğun şehir içi zombiler (**Sleeper Volumes**) oyuncu yaklaşana kadar sahnede yaratılmaz. Yapısal çöküş yalnızca blok eklenince/kırılınca yerel bağlı bloklarda yeniden hesaplanır; buna rağmen dev çok katlı POI'lerin ana kolonunu kırmak yüzlerce düşen blok yüzünden anlık takılma yaratabildiği için **`RWG Tiles`** yoğun POI'leri haritada birbirinden uzaklaştırır.
- **Stratocraft ile Farkımız Ne?** 7DTD bile şehirlerde **POI `.mesh` Impostor** kullanırken biz doğrudan 48×48 metropolü hiç impostorsuz ve hiç uyku/despawn olmadan tam fiziksel kalaslarla doğuruyoruz.
- **Kaynaklar:** `7daystodie.com/a20-official-release-notes/`, `7d2dmodding.wiki.gg/wiki/Prefab_Editor_Basics`, `7d2dmodding.wiki.gg/wiki/Structural_Integrity`, `7d2dmodding.wiki.gg/wiki/Sleeper_Volumes_%26_Triggers`.

### 1.11. Teardown (Özel C++ Voksel Raymarching)
- **Teknoloji & Yıkım:** Sıfır üçgen — GPU'da doğrudan hiyerarşik voksel gridinde **raymarching**; dolayısıyla yıkımda sıfır mesh/UV yeniden üretim maliyeti. Sağlam binalar **sıfır fizik yükü** harcar; sadece patlama/kesme anında **Flood-Fill / Disjoint-Set** ile kopan adalar ayrılır, ortogonal dar-faz çarpışma SIMD + çoklu CPU çekirdeğinde çözülür ve **küçük enkaz parçacıkları agresif şekilde etkileşimsiz görsel partiküllere dönüştürülüp budanır**.
- **Stratocraft ile Farkımız Ne?** Bizim olay-tabanlı ada denge yaklaşımımız (`TimberStaticEquilibriumSolver`) Teardown/Red Faction felsefesiyle uyumludur; ancak bizdeki `Stage1RigidTimberBridge` küçük döküntüleri budamak yerine binlerce parçayı kalıcı tutmakta ve tek dinamik parçada bile `51k` dizi taraması yapmaktadır.
- **Kaynaklar:** `80.lv/articles/teardown-developer-breaks-down-multiplayer-and-voxel-destruction-tech`, `devops-geek.net/nerd-space/dissecting-the-teardown-engine-a-technical-autopsy-of-voxel-destruction-pipelines/`, `blog.voxagon.se/`.

### 1.12. Red Faction: Guerrilla (Geo-Mod 2.0 + Havok)
- **Teknoloji & Yıkım:** Havok fizik motoru üzerine özel **stres & parçalanma çözücüsü**. Havok mühendisleri binlerce rigid body ile stres simülasyonunun imkansız olacağını söylese de, Volition sağlam binaları statik tutup yalnızca hasar/stres eşiğini aşan ön-kırılmış kümeleri Havok'a devrederek çözdü (gölge/aydınlatma bütçesini korumak için tek dinamik güneş ışığı ile sınırlandı).
- **Stratocraft ile Farkımız Ne?** Sağlam yapıyı statik tutma fikrini biz `BakedTimberChunk` ile başardık, ancak şehirdeki `232` nokta ışığı ve baked chunkların her mesafede sahnede tutulması CPU/Render bütçemizi şişirdi.
- **Kaynaklar:** `studioatticsalt.com/the-creators-of-the-havok-engine-discouraged-the-authors-of-red-faction-guerrilla-from-destructibility-calling-it-impossible/`, `redfactionwiki.com/wiki/Geo-Mod_2.0`, `gdcvault.com/play/1012330/Multiplayer-Level-Design-in-Red`.

---

## 2. Büyük Farklılık Tablosu: Stratocraft vs. Endüstri

| Alt Sistem | Stratocraft (Şu An) | Endüstri Standardı (Minecraft/Sodium, Valheim, Rust, 7DTD, NMS, Enshrouded) |
| :--- | :--- | :--- |
| **Chunk Üretim & Uçuş** | Tek-slot `Task.Run` (`<=4/kare`) + **senkron `3×3` fallback** | Çok-worker öncelik halkası + asla ana thread'i bloklamayan akış + kaba LOD ufuk |
| **Voksel Meshing** | Saf yönetilen C# `List` + `chebDist<=2` senkron `Parallel.For` + ana-thread `Mesh` paketleme | Burst/C++/Rust worker job'ları doğrudan `MeshDataArray` / GPU tamponuna yazar |
| **PhysX `MeshCollider`** | `ScheduleAsyncColliderBake().Complete()` (**aynı karede senkron!**) | Gerçek çok-kare asenkron `Physics.BakeMesh` + şehir kalaslarında basitleştirilmiş box/chunk collider |
| **Şehir / Bina Ömrü** | **Sadece eklenir, ASLA silinmez/boşaltılmaz**; sıfır HLOD/Impostor | `ZoneSystem` / Streaming cell ile `Unload`/`Despawn`; `>80m` mesafede tek-mesh HLOD/Impostor |
| **İç Mekan & Mobilya** | `2,365+` kalıcı `GameObject`, **her mobilyaya benzersiz `Mesh`**, canlı ışıklar | Paylaşımlı `Mesh` + GPU Instancing / chunk-birleştirme + agresif prefab havuzu |
| **Ağaçlar / Bitki Örtüsü** | **Ağaç başına `14 GameObject` + `14 MeshRenderer`** | `Graphics.RenderMeshIndirect` (1-4 draw call) + uzak billboard impostorlar |

---

## 3. Teknoloji Yığını Karşılaştırması (2025/2026 Durumu) ve En Uygun Seçim

| Kriter | **Seçenek A: Unity 6 Data-Oriented & GPU-Driven Dönüşüm (ÖNERİLEN)** | **Seçenek B: Unreal Engine 5 (World Partition + Nanite + Chaos + VP2)** | **Seçenek C: Özel C++ / Rust (`Bevy 0.16` / Vulkan)** |
| :--- | :--- | :--- | :--- |
| **Kullanılan Çekirdek Teknolojiler** | `[BurstCompile]` Jobs + `NativeArray` + `Mesh.AllocateWritableMeshData` + Gerçek Asenkron `Physics.BakeMesh` + `Graphics.RenderMeshIndirect` / URP GPU Resident Drawer + 3-Katmanlı Şehir Unload/HLOD. | World Partition Streaming + Nanite + Chaos Geometry Collections + Voxel Plugin 2 (`2.0p8`, UE 5.6/5.7). | `C++/Vulkan` (Enshrouded tarzı) veya `Rust + Bevy 0.16` (`Multi-Draw Indirect Count`, Bindless, Experimental Meshlets). |
| **Hızlı Uçuş & Şehir Tavanı** | **Çok Yüksek (60–120+ FPS):** GameObject/Mesh/Bake/Sync tuzakları temizlendiğinde hem `100+ m/s` uçuş hem Metropol akıcı olur (**Rust**, **Valheim+VPO**, **7DTD** Unity'de kanıtıdır). | **Yüksek (60–120 FPS):** Nanite + WP HLOD fotoğraf-gerçekçi şehirlerde harikadır; ancak Voxel Plugin 2 *"aktif geliştirme / buglı olabilir"* uyarılıdır ve **küp vokselleri desteklemez**, tüm dünya uçuşta anlık üretilir. | **En Yüksek Teorik Tavan:** Sıfır genel motor vergisi (Enshrouded gibi), ancak `Bevy 0.16` tam GPU-driven MDIC/Bindless **yalnızca Vulkan'da** çalışır (DX12/WebGPU eksik), meshletler statiktir. |
| **Stratocraft Mekaniği Uyumu** | **%100 Uyumlu:** Mevcut `459/459` testli saf C# fizik, yıkım, sıvı, atmosfer, tarım, boss ve köy sistemlerimiz **olduğu gibi korunur**, yalnızca Unity kabuğu modernize edilir. | **Kısmi / Yeniden Yazım:** Chaos *önceden kırılmış (pre-fractured)* mesh kümeleri içindir; bizim parça-parça kalas/çivi/gömülme mekaniğimizi C++'ta sıfırdan yazmak gerekir. | **Sıfırdan Yazım:** Editör, UI, ses, animasyon, gölge, GI ve tüm `459` testlik oyun mantığı C++/Rust'a taşınmalıdır. |
| **Geçiş Maliyeti & Risk** | **Düşük–Orta (Haftalar):** Motor değiştirmeden doğrudan köklü dar boğazlar sökülür. Lisans/telif yok (`%0`). | **Çok Yüksek (6–12+ Ay):** Tam C# -> C++ geçişi, DX12 SM6 + SSD zorunluluğu, `%5` Epic telifi (`>$1M`), VP2 kararlılık riski. | **Aşırı Yüksek (1.5–3+ Yıl):** Motor altyapısı geliştirme maliyeti oyunu yıllarca erteler. |

### 3.1. Hibrit Native Plugin (`C/C++/Vulkan .dll`) Değerlendirmesi

Unity içinde kalarak yalnızca en ağır hesapları harici bir `C/C++/Vulkan .dll` içine taşımak teknik olarak Unity'nin **Native Plugin / Low-Level Native Rendering Plugin** arayüzüyle mümkündür (`PhysX`, `Havok`, `FMOD`, `SQLite` ve `DLSS/FSR` bu şekilde çalışır). Ancak projemiz özelinde şu ayrım kritiktir:

1. **CPU Ağır İşleri (`[BurstCompile]` vs. El Yapımı `C++ .dll`):** Unity Burst, `NativeArray` kullanan C# kodunu arka planda `Clang/LLVM` ile `AVX2/SSE` SIMD makine koduna derler (`%95–%105` C++ hızı). Kendi yazdığımız voksel/meshing/fizik mantığını ayrı `C++ .dll`'e taşımak ekstra hız kazandırmadığı gibi P/Invoke, bellek kopyalama ve iki ayrı derleme hattı karmaşası yaratır.
2. **GPU Çizimi (Harici `Vulkan .dll` vs. `HLSL Compute Shader + RenderMeshIndirect`):** Windows'ta Unity şu an `<DX12>` ile çalışmaktadır ve URP Forward+/gölge haritaları/SSAO hattının içine harici Vulkan `.dll` bağlamak son derece kırılgandır. Buna karşın Unity 6 içi **HLSL Compute Shader + `GraphicsBuffer` + `Graphics.RenderMeshIndirect`** doğrudan DX12/Vulkan GPU donanımında çalışarak aynı GPU-Driven hızı URP uyumuyla sıfır riskle verir.
3. **Nokta Atışı Native C/C++ `.dll` Takviyesinin Mantıklı Olduğu Alanlar:** Sıfırdan yazmak yerine kendini kanıtlamış hazır C/C++ kütüphanelerini eklemek yüksek fayda sağlar:
   - **`meshoptimizer.dll` (C++):** Metropol binaları için otomatik üçgen budayan **HLOD / Impostor** üretimi.
   - **`LZ4 / Zstd` + `SQLite` (C):** Distant Horizons benzeri sıkıştırılmış bölge/LOD disk önbelleği.
   - **İsteğe bağlı `FastNoise2` (C++ AVX2):** Çok yoğun prosedürel gürültü üretimi için.

### Nihaî Teknoloji Kararı

**Sorun Unity motorunun kendisi değil, Unity içinde GameObject/yönetilen-C# ağır çalışma şeklimizdir.**
1. **Rust**, **Valheim (+VPO)** ve **7 Days to Die** Unity kullanarak açık dünyalarda binlerce yapıyı ve hızlı uçuşu yönetebilmiştir.
2. **Unreal Engine 5**, *Voxel Plugin 2* tarafındaki beta/kararlılık kısıtları, küp voksel desteği olmaması ve mevcut tüm C# sistemlerimizi (ve parça-parça yapısal yıkımımızı) çöpe atma maliyeti nedeniyle **gereksiz ve risklidir**.
3. **Özel C++/Rust motoru**, sıfırdan 1.5–3 yıllık bir motor ekibi yatırımı gerektirir.

**EN UYGUN ÇÖZÜM → Seçenek A:** **Unity 6 içinde kalıp çalışma zamanı (Runtime) katmanını tamamen Data-Oriented & GPU-Driven mimariye geçirmek**:
- **Dış dünya & hızlı uçuş:** `Valheim ZoneSystem` + `Minecraft/Distant Horizons/Sodium` yaklaşımı (çok-worker öncelikli asenkron kuyruk + `[BurstCompile]` `MeshDataArray` + gerçek çok-kare asenkron `Physics.BakeMesh` + senkron `3×3` fallback'in kaldırılması).
- **48×48 Metropol & Köyler:** `Valheim ZDO` + `7DTD/Rust HLOD` yaklaşımı (şehre/binalara **3 katmanlı yaşam döngüsü + tam `Unload/Despawn`**, uzak binalar için tek-mesh **HLOD/Impostor**).
- **Ağaçlar & Mobilyalar:** `Rust / Valheim VPO` yaklaşımı (**`Graphics.RenderMeshIndirect`** GPU instancing + paylaşımlı mobilya `Mesh` önbelleği).
- **Yıkım & Enkaz:** `Teardown / Red Faction` yaklaşımı (aktif dinamik parça listesi + küçük enkazları görsel partiküle budama).
