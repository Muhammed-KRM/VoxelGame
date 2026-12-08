# 🔍 DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Neden Takılıyor?)

> **Doküman Ailesi Navigasyonu:**
> [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | **[DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** | [DOK3: Endüstri & Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Yönetici Özeti: İki Ana Felaket Senaryosunun Kökü

Mevcut Unity 6 kod tabanımızın (`Assets/_Stratocraft/`) satır-bazlı teknik denetimi, hızlı uçuşta ve Metropol şehrinde yaşanan donmaların **iki ayrı ama birbiriyle çarpışan mimari kusurdan** kaynaklandığını kanıtlamıştır:

1. **Hızlı Uçuşta Ana Thread Kilitlenmesi:** Arka plan chunk üretim kuyruğu **tek kanallı (single-slot)** ve çok yavaştır (karede ≤ 4 chunk entegrasyonu). Oyuncu `50–100 m/s` hızla uçtuğunda bu kuyruğu aşar; sistem çaresiz kalıp `EnsurePlayerImmediateSupportChunksLoaded` ile `3×3` çevreyi **ana thread'de senkron üretir**, hemen ardından `chebDist <= 2` için **ana thread'i bloklayan `Parallel.For` meshing** çalıştırır, vertex paketlemeyi **ana thread'de** yapar ve `Physics.BakeMesh(...).Complete()` ile PhysX BVH pişirmesini **aynı karede senkron kilitler**.
2. **Metropol Şehrinde Sınırsız Birikim + Sıfır Unload + Sıfır HLOD:** 48×48 chunk'lık Kuzey Metropolü (`768m × 768m`) içine girildiğinde, her bina tüm fiziksel kalas/çivi/bağ/mobilya (`LOD0`) detayıyla doğurulur. Uzak binalar için **hiçbir LOD1/LOD2/Impostor yoktur** (`_horizonLodBuffer` ölü koddur) ve oyuncunun arkasında kalan binalar, `RigidStructurePiece`ler, `BakedTimberChunkVisual` mesh'leri ve `InteriorFixture` GameObject'leri **oyun bitene kadar ASLA silinmez / boşaltılmaz**.

---

## 2. Akış ve Darboğaz Diyagramı

```mermaid
flowchart TD
    A["Hizli Ucus (50-100+ m/s)"] --> B["Tek-Slot Arka Plan Kuyrugu Tikanir (<=4 chunk/kare)"]
    B --> C["EnsurePlayerImmediateSupportChunksLoaded (3x3 Senkron Ana Thread Uretimi)"]
    C --> D["chebDist <= 2 Icin Bloklayici Parallel.For Meshing + Ana Thread Vertex Paketleme"]
    D --> E["ScheduleAsyncColliderBake().Complete() (Ayni Kare Senkron PhysX Pişirme)"]
    E --> F["Saniyeler Suren Kare Donmasi"]

    G["48x48 Metropol Sehrine Giris (768m x 768m)"] --> H["Sifir HLOD / Impostor -> Tum Binalar 250-500+ Fiziksel LOD0 Parca ile Dogar"]
    H --> I["UnloadChunk Yalnizca Voxel/Agac/Canli Siler; Binalari & Mobilyalari ASLA Silmez"]
    I --> J["51,512+ RigidStructurePiece & 2,365+ Benzersiz Mesh'li Fixture & 232+ Isik Birikir"]
    J --> K["Senkron BakedTimber MeshCollider + O(N) Donguler -> 5.1 FPS Cokusu"]
```

---

## 3. Alt Sistem Bazlı Teknik Debug Analizi

### 3.1. Chunk Streaming & Çarpıştırıcı Hattı (`Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`)

| Mekanizma | Satırlar | Gerçek Kod Davranışı ve Darboğaz | Maliyet / Karmaşıklık |
| :--- | :--- | :--- | :--- |
| **Akış Bütçeleri & Havuz Uyumsuzluğu** | `L133`, `L147–155`, `L256` | `ActiveChunkRadius = 8` (`17×17 = 289` aktif chunk); fakat `MaxPooledChunkSlots = 128`. Hızlı uçuşta `128` havuz taşınca eski `PooledChunkSlot`'lar `Destroy` edilir, yenileri `new GameObject` ile sıfırdan yaratılır. | Hızlı uçuşta sürekli GameObject / Mesh yıkım-yapım GC & Editor yükü. |
| **Senkron `3×3` Acil Durum Tuzağı** | `L2192–2212`, `L2219`, `L2693–2721` | `EnsurePlayerImmediateSupportChunksLoaded(pCx, pCz)` her kare streaming öncesi çalışır. Oyuncunun `3×3` alanında eksik her chunk için `CreateAndRegisterDynamicContinentChunk` -> `PopulateChunkVoxelsFluidsAndMicroPools` **ana thread'de senkron** çalışır (maks 9 chunk birden). | Uçuş hızı kuyruğu aştığı anda ana thread doğrudan chunk üretim süresince donar. |
| **Tek-Slot Arka Plan Üretim Kuyruğu** | `L2305–2368`, `L2499–2532` | Aynı anda yalnızca **1 adet** `_pendingStreamSpawnTask` (`Task.Run` -> `Parallel.For`) çalışabilir. Görev sürerken VEYA `_bgStreamIntegrateCursor < _bgStreamBatchCount` (karede ≤ 4 chunk / 1.5 ms) boşaltılırken `StepDynamicContinentChunkStreaming` **erken döner (`return`)** ve yeni iş başlatamaz. | Etkin verim ~2–3 chunk/kare; `50–100 m/s` uçuş (ufukta 54–108 chunk/sn) saniyesinde kuyruğu ezer. |
| **Sahte-Asenkron `Physics.BakeMesh`** | `L6638–6705`, `L6653`, `L6685` | `UpdateNearPlayerColliderRing`, merkez (`6653`) ve ≤ 2 komşu (`6685`) için `HybridSurfaceNetsAndShapeMesher.ScheduleAsyncColliderBake(mf.sharedMesh).Complete()` çağırır. **Aynı satırda `.Complete()` çağırmak işi %100 senkron yapar!** | Chunk geçişinde kare başına 3 adede kadar tam PhysX BVH ağacı ana thread'de pişirilir. |
| **Kirli Chunk Meshing & Senkron Sıvı Kopyası** | `L7401–7496`, `L7674–7788` | `StartBackgroundDistantMeshBatch` arka plan görevi açmadan önce batch + 8 komşunun `ushort[65536]` (128 KB) sıvı dizisini **ana thread'de `Buffer.BlockCopy`** ile kopyalar (`3.2–5.1 MB`). Ayrıca `RebuildAllDirtyChunks`, `chebDist <= 2` chunkları arka plana vermez, **ana thread'i bloklayan `Parallel.For`** (`L7751`), ana thread vertex paketleme ve senkron collider pişirme (`L7788`) yapar. | Hızlı uçuş her kare `chebDist <= 1` kirli chunk üretir -> sürekli ana thread blokajı. |
| **Eksik `UnloadChunk`** | `L2026–2190` | `UnloadChunk`, voxel, sıvı, nem/kar, yaratık (`2053`) ve ağaçları (`2054`) temizler; **fakat `UnifiedSettlementStructureSpawner`, `Stage1RigidTimberBridge` veya `Stage1TimberInteriorController`'a HİÇBİR bildirim göndermez.** | Chunk'lar silinir, ama üzerlerindeki binalar ve mobilyalar sonsuza kadar yaşar. |

---

### 3.2. Kuzey Metropolü ve Eksik LOD Mimarisi (`UnifiedSettlementStructureSpawner.cs` & `SettlementLayoutSystem.cs`)

- **Metropol Ölçeği (`SettlementLayoutSystem.cs:L590, 602–604`):** `StarterNorthCityCenterChunkX = 0`, `StarterNorthCityCenterChunkZ = 36`, `StarterNorthCityRadiusChunks = 24` -> **48×48 chunk (`2,304` chunk = `768m × 768m`)**, chunk başına `MaxSitesPerChunk = 4` adede kadar bina parseli.
- **Neden 50,000+ Parça ve 2,300+ Mobilya Doğuyor? (`UnifiedSettlementStructureSpawner.cs:L294–550`):**
  - `SpawnPhysicalBuilding` (`L499`) her binayı eksiksiz **fiziksel LOD0** olarak kurar: gömülü direkler (`PostEmbedDepthMeters = 0.85f`), döşeme/duvar/çatı için tek tek `0.24 × 0.045 × 2.20m` kalaslar (`L300–302`), aşıklar, mertekler, `CornerBond4Interface` yapısal bağları ve bina başına `15–30+` iç mekan mobilyası. Tek bir bina ~`250–500+` parça ve ~`500–1,000+` bağ demektir.
  - `timeSliceSpawns = true` olsa bile, oyuncu şehir içinde hareket ettikçe `80 m` yarıçapındaki her yeni şerit binaları doğurur ve eski binalar silinmediği için `100–200+` bina aynı anda bellekte birikir (**`51,512` parça, `2,365` mobilya** — canlı test `#99` kaydı).
- **Despawn ve LOD1/LOD2 Yokluğu:**
  - `_spawnedSiteKeys` (`L307`) yalnızca ekleme yapılan (`append-only`) bir `HashSet<ulong>` kümesidir; mesafeye göre bina kaldırma mekanizması yoktur.
  - `SettlementHorizonLodEntry` (`L44`) ve `_horizonLodBuffer` (`Stage1InteractivePlayController.cs:L395`) **ölü koddur** (`outDistantHorizonEntries: null` geçilir). Uzak binalar için hiçbir tek-mesh Impostor/HLOD çizilmez.

---

### 3.3. Timber Köprüsü ve Statik Chunk Fırınlama (`Stage1RigidTimberBridge.cs` & `.UniversalPhysics.cs`)

- **23 Adet Paralel Yönetilen (Managed) SoA Dizisi (`L219–242`):** Kapasite `128`'den başlayıp `50,000` parçaya büyürken defalarca `Array.Resize` ile Large Object Heap (LOH) tahsisatı yapar.
- **Ana Thread Chunk Fırınlama ve Senkron Collider (`L9121–9291`):**
  - `RebuildSingleBakedTimberChunk`, chunk içindeki her parça (ve çiviler dahil) için `EmitPieceCompleteLocalTriangles` (`L9185`) çalıştırır, üçgenleri C# ile dönüştürür ve `chebDist <= 1` içindeyse `bucket.Collider.sharedMesh = sharedMesh` (`L9282–9283`) ile **on binlerce üçgenlik `MeshCollider`'ı ana thread'de senkron pişirir**.
  - `_bakeChunkSpatialScratch` (`L260`, `L9169`) sabit `2048` elemanlıdır! Çok katlı yoğun Metropol chunklarında aday sayısı `2048`'i geçtiğinde uzamsal indeks devre dışı kalır ve kod tüm **`50,000+` parça üzerinde `O(N)` tam taramaya** düşer.
  - `RebuildIslandEquilibrium` (`.UniversalPhysics.cs:L2014`) ve `ApplyConfirmedPlankGridSlots` (`L2114`), `FlushDirtyStaticTimberChunks()` metodunu `maxChunksBudget = int.MaxValue` ile çağırarak tüm kirli chunk'ları tek karede fırınlar.
- **Mesafe Bazlı Renderer/Collider Kapatma Yok (`L5320–5339`):** `Tick` içinde `_bakedChunks` taranırken yalnızca `shadowCastingMode` değiştirilir; uzaktaki baked timber chunk'ların `MeshRenderer.enabled` ve `MeshCollider.enabled` özellikleri **asla kapatılmaz**.
- **Dinamik Parça Varken `O(N)` Taramalar (`L5501`, `L5550`):** `1` adet bile loose parça dinamikse, `Tick` her kare `_pieceCount` (`51,512`) üzerinde iki kez tam döngü çalıştırır.

---

### 3.4. İç Mekan Mobilyaları (`Stage1TimberInteriorController.cs`)

- **Her Mobilyaya Benzersiz `Mesh` Tahsisi (`L2881`):** `Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(...)` satırı, var olan **her tekil mobilya için sıfırdan yeni bir `UnityEngine.Mesh`** üretir (`2,365` mobilya = `2,365` ayrı GPU vertex/index buffer + `2,365–4,500+` `GameObject`). Tür bazlı (`InteriorFixtureKind`) mesh paylaşımı veya GPU instancing yoktur.
- **Sıfır Havuzlama / Sıfır Silme:** `_fixtures` sürekli büyür. `StepFireplaceSmokeAndAirflow` 4 Hz'de tüm `2,365` mobilya üzerinde `O(F)` döngü dönüp `RootGo.SetActive(...)` ve `PointLight.enabled` aç-kapa dalgaları tetikler (`26–42 m` içinde onlarca gerçek zamanlı URP `PointLight` aynı anda aktif kalır).

---

### 3.5. Voksel Meshing ve Ağaçlar (`HybridSurfaceNetsAndShapeMesher.cs` & `OrganicTreeCanopyVisualSystem.cs`)

- **Sıfır `[BurstCompile]` (`HybridSurfaceNetsAndShapeMesher.cs:L98, 665, 1789–1936, 2057`):** Ne `GenerateSeamlessHybridChunkMesh` ne de adına rağmen `BakeMeshColliderBurstJob` (`L2057`) üzerinde `[BurstCompile]` niteliği vardır. Tüm meshing yönetilen C# `List<FacetedVoxelTriangle>` ve `Dictionary` üzerinde çalışır; `Mesh.AllocateWritableMeshData` paketlemesi ise **ana thread'de** yapılır.
- **Ağaç Başına `14 GameObject` (`OrganicTreeCanopyVisualSystem.cs:L2563–2620`):** Her ağaç `1` Canopy + `1` RootButtress + `12` ayrı dal `GameObject` ve `MeshRenderer`'ı kullanır (`100` ağaç = `1,400` CPU `Transform`/`MeshRenderer`). `Graphics.RenderMeshIndirect` (GPU instancing) hiç kullanılmamaktadır.
