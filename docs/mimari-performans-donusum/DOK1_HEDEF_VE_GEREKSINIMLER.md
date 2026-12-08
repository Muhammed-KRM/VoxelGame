# 📘 DOK1 — Hedef ve Gereksinimler Dokümanı (Biz Ne Yapmak İstiyoruz?)

> **Doküman Ailesi Navigasyonu:**
> **[DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)** | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Problem Tanımı ve İş Amacı

Stratocraft, son optimizasyon turlarıyla (`Devir #107`) dururken **`65.1–90.6 FPS`** ve `116.5 m` yürüyüşte ortalama **`53.3 FPS`** seviyesine çıkarılmış olsa da iki kritik senaryoda **mimari darboğaz** nedeniyle ağır kare düşüşleri ve donmalar yaşamaya devam etmektedir:

1. **Hızlı Uçuş (`50–100+ m/s`) Sırasında Yüklenmemiş Bölgelere Girme:** Oyuncu arka plan chunk üretim/meshing hattından daha hızlı hareket ettiğinde, sistem ana iş parçacığını (Main Thread) senkron `3×3` chunk üretimi, senkron yakın-chunk meshing ve senkron PhysX `MeshCollider` pişirmesiyle kilitleyerek saniyeler süren takılmalara yol açmaktadır.
2. **48×48 Chunk'lık Kuzey Metropol Şehrine (`768m × 768m`) Girme ve Şehirde Gezme:** Şehirde binalar, ahşap parçalar (`RigidStructurePiece`) ve iç mekan mobilyaları (`InteriorFixture`) hiçbir zaman boşaltılmamakta (unload/despawn yok) ve uzak binalar için görsel HLOD/Impostor katmanı kullanılmamaktadır. Sonuç olarak şehir içinde aktif parça sayısı **`51,512+`**, mobilya sayısı **`2,365+`**, ışık sayısı **`232+`** seviyesine fırlamakta; kare hızı **`5.1 FPS`** düzeyine çökmektedir.

**Temel Amaç:** Oyun içi konsept ve mekanik derinlikten **sıfır taviz** vererek, hem hızlı uçuşta hem de dev Metropol şehrinde **donmasız, sabit `60–100+ FPS`** akıcılık sağlayacak veri-odaklı (data-oriented) ve GPU-sürümlü (GPU-driven) mimariye ve yaşam döngüsüne geçmektir (gerektiğinde çalışma zamanı teknolojisi ve veri düzeni dahil köklü dönüşüm uygulanacaktır).

---

## 2. Vazgeçilmez Konsept ve Oynanış Gereksinimleri

Teknoloji ve mimari ne kadar değişirse değişsin şu oynanış sütunları **korunacaktır**:

- **Gerçekçi Modüler İnşa ve Fiziksel Yıkım:** Kütük, direk, kiriş, kalas, çatı kaplaması ve demir çivilerle parça parça yapı kurma; zemin gömülme analizi, gerilme/denge çözümü (`TimberStaticEquilibriumSolver`) ve destek kesildiğinde gerçekçi domino devrilmesi (`XpbdRigidTimberSolver`).
- **Deforme Olabilir 3B Voksel Arazi + Mikro-Voksel:** Kazılabilir, oyulabilir, alt-voksel (`MicroVoxelPool4096`) detayına inebilen sürekli arazi, mağaralar ve biyomlar.
- **Dondurulmuş Akışkan Çekirdeği (0 Diff Kuralı):** `Assets/_Stratocraft/Voxel/Fluids/` altındaki 4 akışkan dosyası (`FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs`) mevcut haliyle korunur (`0 diff`).
- **Dinamik Atmosfer, Hidroloji ve Ekosistem:** Yağmur, kar erimesi, buharlaşma, şömine duman/hava akışı, tarım, mob/yaratık yapay zekası ve envanter/üretim mekanikleri.
- **Dev Yerleşkeler ve Metropoller:** Starter South Village (`0, -10`), Batı Kasabası (`-16, 0`) ve 48×48 chunk'lık Kuzey Metropolü (`0, 36`) tam keşfedilebilir olmalıdır.

---

## 3. Teknik ve Nicel Kabul Kriterleri (`AK-1 .. AK-8`)

| Kriter | Hedef / Ölçüt | Doğrulama Yöntemi |
| :--- | :--- | :--- |
| **`AK-1` — Sabit & Normal Yürüyüş FPS** | Dururken ve normal yürürken **`>= 60–100+ FPS`** (`<= 16.6 ms`, ideal `<= 10 ms`), kararlı durumda **`GC = 0 B/kare`**. | Canlı PlayMode `Logs/perf_profile.log` (`300+` kare). |
| **`AK-2` — Hızlı Uçuş (`50–100 m/s`)** | Yüklenmemiş araziye hızlı uçuşta ana thread **asla senkron chunk/mesh/PhysX beklemesi yapmaz**; maksimum tekil kare süresi **`<= 33.3 ms`** (`>= 60 FPS` ortalama). Altında en az kaba LOD ufuk yüzeyi her an hazır bulunur. | PlayMode `100 m/s` kesintisiz uçuş testi + `max frame ms` ölçümü. |
| **`AK-3` — 48×48 Metropol İçi & Çıkışı** | Metropol içinden baştan sona geçerken **`>= 60 FPS`**, aktif fiziksel parça sayısı **`<= 8,000`**, aktif mobilya GameObject sayısı **`<= 150`** ile sınırlı kalır; şehirden uzaklaşınca eski binalar/mobilyalar **%100 bellekten boşaltılır (unload)**. | Metropol travers testi (`Z = -6 -> +650`) + parça/mobilya/bellek sayacı kontrolü. |
| **`AK-4` — Gerçek Asenkron `Physics.BakeMesh`** | Çalışma zamanında hiçbir `MeshCollider` pişirmesi aynı karede `.Complete()` ile ana thread'i bloklamaz; JobHandle çoklu karede tamamlandığında atanır. | `Stage1InteractivePlayController` & `Stage1RigidTimberBridge` kod denetimi + `perf_profile.log`. |
| **`AK-5` — Burst + Off-Main-Thread Meshing** | Voksel yüzey çıkarımı (`HybridSurfaceNetsAndShapeMesher`) `[BurstCompile]` `IJob` üzerinden `Mesh.AllocateWritableMeshData` tamponlarına worker thread'de yazar. | Burst Inspector / kod denetimi + `RebuildDirtyChunks` < `1.5 ms`. |
| **`AK-6` — GPU-Driven Instancing** | Ağaçlar (14 GO/ağaç yerine) ve tekrar eden statik mobilyalar/çalılar `Graphics.RenderMeshIndirect` (veya `BatchRendererGroup`) ile çizilir; şehirde `drawCalls <= 500`. | `diagnostics_get_performance` (`drawCalls`, `setPassCalls`). |
| **`AK-7` — Çekirdek & Sıvı Koruması** | `.NET 10` çekirdek test paketi **`459 / 459` PASS** (`0` hata, `0` uyarı); 4 dondurulmuş sıvı dosyası **`0 diff`**. | `dotnet test -c Release` + `git diff -- Assets/_Stratocraft/Voxel/Fluids/`. |
| **`AK-8` — Bellek & VRAM Bütçesi** | Kaplama VRAM **`< 16.0 MB`**, Oyun RAM **`< 2.500 MB`**, Unity derleme **`0 Error / 0 Warning`**. | Unity Profiler / `diagnostics_get_performance` + `script_recompile`. |

---

## 4. Kapsam Dışı (Bu Fazda Değişmeyecekler)

- 4 dondurulmuş akışkan dosyası (`FluidSimulationSystem` vb.) değiştirilmeyecektir.
- Oynanış kuralları (240 Hz dövüş, 15 parça zırh, anayasa katalogları) bozulmayacak; yalnızca çalışma zamanı yaşam döngüsü, veri yerleşimi, paralellik ve GPU çizim katmanı dönüştürülecektir.
