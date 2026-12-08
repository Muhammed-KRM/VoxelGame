# 🛠️ DOK4 — Adım Adım Geliştirme ve Mimari Dönüşüm Planı (Nasıl Geliştireceğiz?)

> **Doküman Ailesi Navigasyonu:**
> [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **[DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)**

---

## 1. Dönüşüm Yol Haritası ve Bağımlılık Diyagramı

[DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md) hedeflerini sağlamak, [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de kanıtlanan tüm senkron/sınırsız darboğazları sökmek ve [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)'te seçilen **Seçenek A (Unity 6 Burst/Jobs + `AllocateWritableMeshData` + Asenkron `Physics.BakeMesh` + `RenderMeshIndirect` + 3-Katmanlı Şehir HLOD/Unload)** mimarisini kurmak için **6 aşamalı (Faz M1–M6)** plan uygulanacaktır:

```mermaid
flowchart LR
    M1["Faz M1 (P0): Hizli Ucus Async Streaming & Gercek Async BakeMesh"] --> M3["Faz M3 (P1): Burst Meshing & MeshDataArray + Sivi Kopya Kaldirma"]
    M2["Faz M2 (P0): Metropol Unload / Despawn & 3-Katmanli Bina HLOD"] --> M4["Faz M4 (P1): GPU RenderMeshIndirect (Agaclar & Mobilyalar)"]
    M3 --> M5["Faz M5 (P2): Aktif Dinamik Liste & Teardown Enkaz Budama"]
    M4 --> M5
    M5 --> M6["Faz M6 (P2): 100 m/s Ucus & 48x48 Metropol Kalite Kapisi"]
```

---

## 2. Faz Faz Teknik Uygulama Planı

### Faz M1 (P0) — Hızlı Uçuş Donma Sonu: Asenkron Akış & Asenkron PhysX Pişirme

- **Hedef Kriter:** `AK-2`, `AK-4` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Kök Neden ([DOK2 §3.1](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):** Tek-slot `_pendingStreamSpawnTask`, `EnsurePlayerImmediateSupportChunksLoaded` senkron `3×3` tuzağı, `chebDist <= 2` senkron `Parallel.For` ve `.Complete()` ile bloke edilen `Physics.BakeMesh`.
- **Değişecek Dosyalar:**
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`
  - `Assets/_Stratocraft/Voxel/Jobs/HybridSurfaceNetsAndShapeMesher.cs`
- **Teknik Adımlar:**
  1. **Çok-Slotlu / Hız-Öngörülü (Velocity-Predictive) Üretim Kuyruğu:** Tekil `_pendingStreamSpawnTask` yerine eşzamanlı 2–4 arka plan chunk üretim/meshing slotu veya sürekli öncelikli kuyruk (`ConcurrentQueue` / ring buffer + **Distant Horizons `PriorityTaskPicker`** mantığı) kurulur. Kamera/oyuncu hız vektörü `(vx, vz)` ileri projekte edilerek (`pos + vel * 1.5s`) gidilen yöndeki chunk'lar erken üretilir.
  2. **Senkron `3×3` Fallback'in Kaldırılması:** `EnsurePlayerImmediateSupportChunksLoaded` içinde ana thread'de chunk üretimi kaldırılır; bunun yerine chunk henüz arka plandan gelmemişse oyuncunun düşmemesi için hafif analitik `SampleIslandTopSurfaceY` güvenlik tabanı/geçici kutu collider tutulur ve arka plan görevi bitince asıl chunk devralır (**No Man's Sky / Astroneer** modeli).
  3. **Gerçek Çok-Kare Asenkron `Physics.BakeMesh`:** `BakeMeshColliderBurstJob` üzerine `[BurstCompile]` eklenir. `UpdateNearPlayerColliderRing` ve `RebuildAllDirtyChunks` içindeki `.Complete()` çağrıları kaldırılır; bunun yerine `Dictionary<(int cx, int cz), PendingColliderBake>` tablosunda `JobHandle` saklanır ve yalnızca `handle.IsCompleted == true` olduğunda sonraki karede `handle.Complete(); mc.sharedMesh = bakedMesh;` atanır.
  4. **Havuz & `chebDist <= 2` Sınırı:** `MaxPooledChunkSlots` `128`'den `>= 360` değerine çıkarılır (sıfır `Destroy`/`Instantiate` çalkantısı). Uçuş hızı `> 20 m/s` iken `chebDist <= 2` yeni chunk'lar da arka plan kuyruğuna yönlendirilir.

---

### Faz M2 (P0) — 48×48 Metropol Yaşam Döngüsü: Şehir Unload/Despawn & 3-Katmanlı HLOD

- **Hedef Kriter:** `AK-3` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Kök Neden ([DOK2 §3.2–3.4](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):** Binaların, kalasların ve mobilyaların **hiç silinmemesi** (`51,512` parça, `2,365` mobilya) ve uzak binaların Impostor yerine full LOD0 fiziksel parçalarla doğurulması.
- **Değişecek Dosyalar:**
  - `Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs`
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` (`& .UniversalPhysics.cs`)
  - `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs`
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`
- **Teknik Adımlar:**
  1. **3-Katmanlı Bina Temsili (**Valheim `ZDO` + 7DTD `Impostor` + Rust `HLOD`**):**
     - **Katman 2 — Uzak HLOD / Impostor (`96m – 280m`):** Ölü olan `_horizonLodBuffer` (`SettlementHorizonLodEntry`) aktif edilir! Her bina için tek bir hafif kutu/çatı-kalkan proxy veya (opsiyonel C++ **`meshoptimizer.dll`** ile otomatik sadeleştirilmiş) düşük-üçgen HLOD mesh (**`0` `RigidStructurePiece`, `0` `CornerBond4Interface`, `0` `InteriorFixture`, `0` `Light`**) GPU instancing ile çizilir. Uzak bölge/LOD kalıcılığı gerektiğinde **`LZ4/Zstd + SQLite`** sıkıştırmalı önbellek katmanı entegre edilebilir.
     - **Katman 1 — Yaklaşma / Fiziksel Kabuk (`<= 80m`):** Bina kalasları fiziksel `RigidStructurePiece` + `BakedTimberChunkVisual` olarak yüklenir; ancak yalnızca oyuncunun **`<= 48m`** yakınındaki binalarda tam mobilya/ışık/kapı (`InteriorFixture`) doğurulur (**7DTD Sleeper Volumes** mantığı) ve yalnızca `chebDist <= 1` içinde `MeshCollider` pişirilir.
  2. **Tam Bölge / Chunk Despawn & Unload (`Valheim ZoneSystem` Modeli):**
     - `UnloadChunk(cx, cz)` veya `SyncVisibleSettlements(..., unloadRadius: 112m)` çalıştığında, menzil dışına çıkan binalara ait tüm statik `RigidStructurePiece`ler (oyuncu tarafından değiştirilmemişse direkt silinir, oyuncu değiştirdiyse hafif `ChunkDeltaLog` / `ZDO` kaydına yazılır), ilgili `CornerBond4Interface` bağları, `_bakedChunks` mesh/collider'ları, `_spawnedSiteKeys` kayıtları ve ilgili `InteriorFixture` GameObject/Light nesneleri **bellekten ve sahneden tamamen boşaltılır / havuza iade edilir**.
  3. **Aktif Bütçe Tavanı:** Şehir merkezinde gezerken bile sahnedeki aktif `RigidStructurePiece` sayısı **`<= 8,000–12,000`**, aktif `InteriorFixture` GameObject sayısı **`<= 120–150`** ve aktif `PointLight` sayısı **`<= 8–12`** ile sabitlenir.

---

### Faz M3 (P1) — Burst & `Mesh.AllocateWritableMeshData` ile Sıfır Ana-Thread Meshing Yükü

- **Hedef Kriter:** `AK-5` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Kök Neden ([DOK2 §3.5](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):** Saf yönetilen C# `List<FacetedVoxelTriangle>`, ana thread vertex/index kopyalama ve `3.2–5.1 MB` `Buffer.BlockCopy` sıvı kopyalama maliyeti.
- **Değişecek Dosyalar:**
  - `Assets/_Stratocraft/Voxel/Jobs/HybridSurfaceNetsAndShapeMesher.cs`
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`
- **Teknik Adımlar:**
  1. **Kalıcı `NativeArray` Chunk Havuzu & Salt-Okunur Görünüm:** Chunk voxel verisi `NativeArray<uint>` (Persistent/Slab havuzlu) veya Burst job'a doğrudan geçirilen pinned/native tamponlarla tutulur; `StartBackgroundDistantMeshBatch` içindeki `3.2–5.1 MB` senkron `ushort[65536]` `Buffer.BlockCopy` kopyalaması kaldırılır (yalnızca gerçekten su/lav içeren — `TotalWetCellCount > 0` — chunk'lar kopyalanır, kuru chunk'lar `null` geçilir).
  2. **`[BurstCompile]` `IJob` + `Mesh.MeshDataArray`:** Meshing işçisi yönetilen `List<FacetedVoxelTriangle>` üretmek yerine doğrudan `Mesh.AllocateWritableMeshData(batchCount)` üzerinden alınmış `Mesh.MeshData` içindeki `NativeArray<UberMeshVertex>` ve `NativeArray<uint>` tamponlarını worker thread'de Burst SIMD hızıyla doldurur. Ana thread sadece `Mesh.ApplyAndDisposeWritableMeshData(...)` GPU yüklemesini yapar (**~10× daha hızlı chunk upload**).

---

### Faz M4 (P1) — GPU-Driven Instancing (`Graphics.RenderMeshIndirect`): Ağaçlar, Çalılar ve Mobilyalar

- **Hedef Kriter:** `AK-6` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Kök Neden ([DOK2 §3.4 & §3.6](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):** Ağaç başına `14 GameObject` (`100` ağaç = `1,400` GameObject) ve her `InteriorFixture` için ayrı `UnityEngine.Mesh` tahsisi (`2,365` ayrı GPU buffer).
- **Değişecek Dosyalar:**
  - `Assets/_Stratocraft/WorldGen/OrganicTreeCanopyVisualSystem.cs`
  - `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs`
  - `Assets/_Stratocraft/Rendering/` (Instanced materyal/shader desteği)
- **Teknik Adımlar:**
  1. **Ağaçlar İçin `HLSL Compute Culling + Graphics.RenderMeshIndirect` (**Rust Tree Impostor + Valheim VPO**):** `14` ayrı `GameObject` slotu kaldırılır; kamera frustum/mesafe elemesi HLSL Compute Shader ile GPU'da yapılarak ağaç gövdesi, dalları ve yaprak taçları `GraphicsBuffer` + **`Graphics.RenderMeshIndirect`** üzerinden tür başına `1–2` draw call'da çizilir (`> 60m` ağaçlar için 2-üçgenli GPU billboard impostor, yalnızca kırılan tekil dallar geçici `GameObject`).
  2. **Mobilya Mesh Paylaşımı & Chunk Fırınlama (`Vintage Story` Modeli):** `Stage1TimberInteriorController` içinde `Dictionary<InteriorFixtureKind, Mesh>` önbelleği kurularak her mobilya türü için **ömür boyu yalnızca 1 `Mesh`** oluşturulur (mevcut `2,365` eşsiz mesh yerine `~25` paylaşımlı mesh!). Yatak, masa, sandalye, raf, halı gibi statik/hareketsiz mobilyalar GPU instancing ile çizilir; yalnızca açılır kapı/pencere kepengi ve yakındaki şömine ışıkları hafif havuzlanmış `GameObject` olarak tutulur.

---

### Faz M5 (P2) — Timber Köprüsü `O(ActiveDyn)` Ölçekleme & Enkaz Budama

- **Hedef Kriter:** `AK-1`, `AK-3` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Kök Neden ([DOK2 §3.3](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):** Dinamik parça varken tüm `_pieceCount` dizisini tarayan `Tick` döngüleri ve `_bakeChunkSpatialScratch[2048]` taşma hatası.
- **Değişecek Dosyalar:**
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` (`& .UniversalPhysics.cs`)
  - `Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs`
- **Teknik Adımlar:**
  1. **Yoğun Aktif Liste (`_activeDynamicPieceIndices`):** `_hasDynamicPieces == true` olduğunda `Stage1RigidTimberBridge.Tick` ve `XpbdRigidTimberSolver` tüm `_pieces[0.._pieceCount]` dizisini taramak yerine yalnızca `_activeDynamicPieceIndices` (`1..50` eleman) listesi üzerinde `O(activeDyn)` döner.
  2. **Dinamik Scratch Büyümesi & Bütçeli Fırınlama:** `_bakeChunkSpatialScratch` taşma durumunda büyütülür (`Array.Resize`), asla `O(N)` tam taramaya düşmez. `RebuildIslandEquilibrium` içindeki `FlushDirtyStaticTimberChunks()` çağrısına da çalışma zamanında `maxChunksBudget: 1` uygulanır.
  3. **Teardown Tipi Enkaz Budama:** Yıkım sırasında çok sayıda küçük kıymık/parça oluşursa aktif dinamik tavan (`<= 96` aktif rigid piece) aşıldığında en eski küçük döküntüler görsel partiküle / uyuyan static parçaya çevrilerek fizik çözücü korunur.

---

### Faz M6 (P2) — Otomatik Uçuş & Metropol Stres Doğrulaması ve Kalite Kapısı

- **Hedef Kriter:** `AK-1` .. `AK-8` ([DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)).
- **Doğrulama Adımları:**
  1. **Unity PlayMode Testleri:**
     - **Sabit Test:** Başlangıç vadisinde settled `>= 60–100+ FPS`, `drawCalls <= 500`, `GC = 0 B/kare`, `0 Error`.
     - **Hızlı Uçuş Stres Testi (`100 m/s`):** `10` saniyede `1,000 m` uçuş (`60+` chunk sınırı geçişi) -> `0` ana-thread donması, `max frame <= 33.3 ms`.
     - **48×48 Metropol Travers Testi:** Starter South Village'dan Kuzey Metropolü merkezine (`Z = -6 -> +650`) kesintisiz geçiş ve geri dönüş -> `>= 60 FPS`, şehir içinde aktif `RigidStructurePiece <= 8,000–12,000`, şehirden çıkınca parçaların ve mobilyaların başlangıç seviyesine indiğini (unload) kanıtlama.
  2. **Çekirdek & Koruma Kontrolleri:**
     - `$env:DOTNET_TieredCompilation="0"; dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release --nologo --verbosity minimal` -> **`459 / 459` PASS**.
     - `git diff -- Assets/_Stratocraft/Voxel/Fluids/` -> **`0 diff`**.
     - `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase ...` + `DURUM_VE_DEVIR.md` güncellemesi.
