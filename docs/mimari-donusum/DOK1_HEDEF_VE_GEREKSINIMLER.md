# DOK1 — Hedef ve Gereksinimler Dokümanı: Stratocraft 6 Ayaklı Modüler Mimari Dönüşümü

> **Belge Seti (4'lü Mimari Dönüşüm Standardı):**
> - **DOK1 (Bu Belge):** [Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **DOK2:** [Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3:** [Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4:** [Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Yönetici Özeti ve Dönüşüm Amacı

Stratocraft kod tabanı (`Assets/_Stratocraft` altında `306` C# dosyası / `331.570` satır) hızlı özellik geliştirme süreci sonunda kritik bir yapısal darboğaza ulaşmıştır. [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) içindeki doğrulanmış ölçümlere göre tek başına `Stratocraft.Character` assembly'si **`71` dosya ve `159.785` satır** ile tüm oyun kodunun **`%48,19`'unu** yutan bir **Tanrı Assembly (God Assembly)** haline gelmiş; `Stage1InteractivePlayController.cs` tek başına **`24.049` satıra**, `Stage1RigidTimberBridge` (`partial` ile) **`22.971` satıra** çıkmıştır.

Bu yapısal birikim yalnızca bakım maliyetini artırmakla kalmamakta, canlı sahnede doğrudan oyuncunun karşısına çıkan **7 yapısal hatayı** (`Bug #1..#6` + `#5a/#5b`) kronik olarak yeniden üretmektedir:
- HUD etkileşim rozetinin gerçek `[E]` aksiyonuyla çelişmesi (`ClampKiln` — **Bug #1**),
- `QuicklimePowder` (ID `70`) gibi eşyaların 4 farklı tabloda çelişip kucakta kırmızı pişmiş tuğlaya dönüşmesi (**Bug #2**),
- `DEC-01` kuralına rağmen `3.2 m` mesafe fallback'i ile oyuncunun arkasına bakmadan `[E]` ile eşya çekmesi (**Bug #3**),
- `[B]` menüsündeki 6 mimari istasyonun şablon/malzeme olmadan sihirli direkt spawn edilmesi ve `[B]`/`[Tab]`/`[F4]+[Tab]` ekranlarında arama kutusunun eksikliği (**Bug #4**),
- Ayrık betonarme duvar tuğlalarının derzsiz düz kutulara + `(p.x + p.z)` 45° diyagonal shader şeridine düşmesi (**Bug #5a**) ve kademeli inşa yolunda `-1.60 m` temel kazısının atlanması (**Bug #5b**),
- Bayat `MeshCollider` raycast'i, `HasStaticAnchoredConcreteSlabUnder` kalkanı, `1.10 m` çevre perdesinin `isGroundedSlab=false` sayılması ve `supportCount == 0` devrilme bypass'ı yüzünden altı kazılan veya kolonları kırılan betonarme binaların havada asılı kalması (**Bug #6**).

**Bu dönüşümün amacı**, çalışan oyunu bozmadan (*Strangler Fig* stratejisiyle) Stratocraft'ı **6 ayaklı Modüler Monolit** mimarisine taşımak; her 7 canlı hatayı yama yerine **yapısal olarak imkânsız hale getirmek** ve yeni eklenecek tüm mekanikleri otomatik mimari bekçilerle (`ArchitectureFitnessTests` + Ratchet) regresyona karşı kilitlemektir.

---

## 2. Temel Mimari İlkeler ve Değişmez Kısıtlar

### 2.1 `DECISIONS.md` (`DEC-01..DEC-05`) Zorunlu Uyumu

| Karar Kodu | Kural Özeti | Mimari Dönüşümdeki Zorunlu Yaptırım |
| :--- | :--- | :--- |
| **DEC-01** | Sıkı Tek Merkez Crosshair Raycast (yakınlık/koni tahmini YASAK) | Tüm dünya etkileşimleri (`[E]`, `[Shift+E]`, `[K]`, `[RMB]`) yalnızca `InteractionRouter` içindeki tek merkezi `SingleCrosshairRaycaster` 3B Collider/OBB isabetiyle çalışır. `Stage1HolsterAndBackpackController.cs:4693-4708` `3.2 m` mesafe fallback'i silinir. |
| **DEC-02** | Ağır/hacimli eşyalar yalnızca fiziksel taşınır (`[F4]` Creative dahil) | `MasterItemDefinition.CarryPolicy` tek doğruluk kaynağıdır (`PocketStackable`, `PhysicalHandsOnly`, `ShoulderOrTwoHanded`, `ToolBelt`). `[F4]` seçiminde bile `PhysicalHandsOnly` eşyalar hotbar yığınına değil doğrudan `PhysicalCarryState`'e geçer. |
| **DEC-03** | Viskoz sıvı beton dökümü (eski katı küp hayaleti YASAK) | Dolu beton kovaları yalnızca `ViscousConcreteSlurry` akışıyla kalıp/donatı içine dökülür veya açık zeminde sığ birikinti oluşturur; eski küp hayaleti geri döndürülemez. |
| **DEC-04** | Malzeme-doğru `[K]` söküm | `[K]` sökümü `StructuralPieceKind` ve `MasterItemDefinition` üzerinden gerçek malzemeyi iade eder; her parça kütüğe dönüşmez. |
| **DEC-05** | 6 dondurulmuş akışkan dosyasında **`0 diff`** | `Assets/_Stratocraft/Physics/Data/FluidCell16.cs`, `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`, `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`, `Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs`, `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs`, `Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader` dosyalarına **hiçbir fazda tek byte bile dokunulmaz**. |

### 2.2 Sabit Performans, Kalite ve Taşınabilirlik Bütçeleri

- **Kaplama VRAM Bütçesi:** `< 16.0 MB` (mevcut `4.14 MB` + `16 KB` 0-tofu ikon atlası korunur).
- **Oyun RAM Bütçesi:** `< 2.500 MB`.
- **Kare Başına GC Tahsisi:** `0 B/kare` (tüm sıcak yollar — `InteractionRouter`, `IWorldInteractable.Evaluate`, `WorldInteractionPromptBuilder`, `PhysicalCarryState`, `ActionTraceRingBuffer`, `VoxelGroundSupportQuery` — `readonly struct` / sabit tamponlu / `0-GC` tasarlanır).
- **Derleme Standardı:** Unity 6 ve `.NET 10` (`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj`, `TreatWarningsAsErrors=true`) **`0 Error / 0 Warning`**.
- **Taşınabilirlik:** Hiçbir kod, test, `.ps1` veya dokümanda sabit mutlak yol kullanılmaz; tüm PowerShell betikleri saf ASCII yazılır.
- **0-Tofu Garantisi:** Hiçbir UI/rozet metninde color emoji kullanılmaz; yalnızca `WorldInteractionPromptBuilder` prosedürel `256x16` piksel ikon atlası kullanılır.

---

## 3. 6 Ayaklı Hedef Mimari Gereksinimleri

### Ayak 1 — Modüler Monolit: 6 Yeni `.asmdef` ve Tek Ayar Deposu

Mevcut `Stratocraft.Character` Tanrı Assembly'si (`71` dosya / `159.785` satır, `9` runtime referansı) derleme anında zorlanan, döngüsüz (DAG) **6 Bounded Context `.asmdef`** modülüne ayrıştırılır:

| # | Hedef `.asmdef` | Konum | Sorumluluk (Bounded Context) | Katman & Bağımlılık Kuralı |
| :--- | :--- | :--- | :--- | :--- |
| **1** | `Stratocraft.Contracts` | `Assets/_Stratocraft/Contracts/` | Tüm paylaşımlı arayüzler (`IWorldInteractable`, `IStationStateMachine`, `IWorldVoxelReader`, `IActionTraceSink`, `IGameSettingsStore`, `IModalInputGate`, `IPlayerInputSource`), immutable DTO'lar (`MasterItemDefinition`, `InteractionContext`, `InteractionDecision`, `ActionTraceEvent`, `GameSettingsSnapshot`), kanonik enum'lar (`InventoryItemKind`, `StructuralPieceKind`, `ArchitecturalStationType`, `StationBlueprintKind`). | **`noEngineReferences: true`**. Hiçbir `Stratocraft.*` veya `UnityEngine` referansı alamaz. |
| **2** | `Stratocraft.Items` | `Assets/_Stratocraft/Items/` | Tek doğruluk kaynağı `MasterItemRegistry` (Factorio/RimWorld `Freeze()` modeli), tekil `PhysicalCarryState`, ağırlık/ergonomi, 3B görsel/ikon çözücü ve `DEC-02` bekçisi. Mevcut `Stratocraft.Inventory` (`21` dosya) `Contracts` + `Items` üzerinden çalışır. | Yalnızca `Contracts`, `Core`, `Rendering`, `Voxel`. `Interaction`, `Stations`, `Construction` yasak. |
| **3** | `Stratocraft.Interaction` | `Assets/_Stratocraft/Interaction/` | Tek crosshair raycaster (`SingleCrosshairRaycaster`), tek girdi ve etkileşim hakemi (`InteractionRouter` + `StratocraftDualInput`), `Prompt == Action` rozet köprüsü (`WorldInteractionPromptBuilder`). | Yalnızca `Contracts`, `Core`, `Items`, `Unity.InputSystem`. `UI`, `Stations` ve `Construction`'a doğrudan bağımlılık **YASAK** (modal kilit `IModalInputGate`, istasyon/yapı `IWorldInteractable` üzerinden). |
| **4** | `Stratocraft.Stations` | `Assets/_Stratocraft/Stations/` | Açık istasyon durum makineleri (`ClampKilnFsm`, `BrickMoldFsm`, `BrickDryingRackFsm`, `MasonryKilnFsm` vb.), `StationBlueprintService` (hayalet önizleme + malzeme ile inşa), istasyon `IWorldInteractable` adaptörleri. | Yalnızca `Contracts`, `Core`, `Items`, `Physics`, `Rendering`. `Interaction` ve `Construction` yasak. |
| **5** | `Stratocraft.Construction` | `Assets/_Stratocraft/Construction/` | `HouseConstructionPipeline`, birleşik `StructuralPieceKind` emitter/yerleştirme hattı, ortak `FoundationExcavationService`, `VoxelGroundSupportQuery` (Voxel-Direct Ground Truth), `RigidTimberBridge` parçalanmış servisleri. | Yalnızca `Contracts`, `Core`, `Voxel`, `Physics`, `Items`, `Rendering`. `Interaction` ve `Stations` yasak. |
| **6** | `Stratocraft.Presentation` | `Assets/_Stratocraft/Presentation/` | İnce Unity kompozisyon kökü (`Stage1InteractivePlayController <= 1.500` satır hedefi), kamera/animasyon/dövüş/iç-mekan/AI/QA köprüleri, HUD çiziciler. *(Ortak `UnifiedSettingsStore` ve `CatalogSearchFilter` mevcut `Stratocraft.UI` içinde yaşar.)* | Tüm domain assembly'lerini (`Inventory` dahil) yalnızca DI/wiring amaçlı bağlar; **domain iş kuralı, `switch(InventoryItemKind)` veya doğrudan `Physics.Raycast` barındıramaz**. |

**Tek Ayar Deposu Gereksinimi (`UnifiedSettingsStore` — `Stratocraft.UI`):**
- Mevcut `74` doğrudan `PlayerPrefs.*` çağrısı (`71` adet `Stage1EscapeMenuAndSettingsController.cs` + `3` adet `StratocraftMainMenuHost.cs`) ve `Stage1GameSettings` çift deposu kaldırılır.
- `Assets/_Stratocraft/UI/Config/UnifiedSettingsStore.cs` (`Stratocraft.UI`, `UserSettingsConfig` atomik JSON dosyası) **tek doğruluk kaynağı** olur; başlangıçta tek seferlik `PlayerPrefs -> JSON` göçü (`SettingsLegacyMigrator`, salt-okunur legacy okuma) yapılır ve runtime'da `PlayerPrefs` yazımı **`0`**'a indirilir.
- Tüm modüller ayarları yalnızca `Stratocraft.Contracts` içindeki `IGameSettingsStore` / immutable `GameSettingsSnapshot` + `Changed` olayı üzerinden okur.

---

### Ayak 2 — Tek Hakemli Etkileşim (`InteractionRouter` + `IWorldInteractable`, `Prompt == Action`)

**Gereksinimler:**
1. **Tek Sensör (`DEC-01`):** Her karede yalnızca `InteractionRouter` (1 kez) merkez kamera crosshair (`+`) ışını atar (`SingleCrosshairRaycaster`). Dünya etkileşimi için harici `Physics.Raycast*` / `SphereCast*` / `Vector3.Distance <= 3.2f` taraması **yasaktır**.
2. **Tek Girdi Hakemi:** `[E]`, `[Shift+E]`, `[K]`, `[G]`, `[X]`, `[Q]`, `[R]` ve hold (`[E 2.5s]` vb.) durumları yalnızca `InteractionRouter` tarafından okunur ve modal yığın (`ModalInputAndCursorStack`) aktifken dünya etkileşimi sıfır maliyetle kilitlenir. `consumedEarlyInteract` gibi 15 dosyaya yayılmış yarış bayrakları silinir.
3. **`Prompt == Action` Değişmezi:** Her etkileşilebilir nesne (istasyon, kalıp, kurutma rafı, fırın, kapı, yerdeki eşya, yapı parçası, el arabası) `IWorldInteractable` uygular:
   - `Evaluate(in InteractionContext ctx, ref InteractionDecisionSet decisions)` tek çağrıda o an **gerçekten yapılabilecek** (veya net engel sebebiyle reddedilen) eylemleri ve öncelik sıralı `InteractionPromptBadge` verisini üretir.
   - `WorldInteractionPromptBuilder` HUD rozetlerini **yalnızca** bu `InteractionDecisionSet`'ten çizer.
   - Oyuncu bir tuşa bastığında `InteractionRouter`, aynı karede (veya taze doğrulamayla) üretilmiş `InteractionDecision`'ı `Execute(in InteractionContext ctx, in InteractionDecision decision)` metoduna iletir.
   - **Sonuç:** HUD'un "ISLAK >%8 (Bloklu)" gösterirken `[E]`'nin kuru yükleme yapması (**Bug #1**) veya iki çelişkili `[E]` rozeti basması mimari olarak imkânsız hale gelir.
4. **0-GC Tasarım:** `InteractionDecisionSet` sabit `8` slotlu `struct` (mevcut `WorldInteractionPromptBuilder.MaxBadges = 8` ile birebir uyumlu) olarak yığında taşınır; `List<>`, LINQ veya closure tahsisi `0` B/kare'dir.

---

### Ayak 3 — Veri-Odaklı Tek Doğruluk Kaynağı (`MasterItemDefinition` + Tekil `PhysicalCarryState`)

**Gereksinimler:**
1. **`InventoryItemKind` Yukarı Taşıma:** `InventoryItemKind` (`Empty = 0` + `1..173` eşya) `Stage1VisualHotbarAndInventoryUi.cs` içinden çıkarılıp `Stratocraft.Contracts` altına taşınır. `CanonicalInventoryItemIds` shadow sabit tablosu silinir.
2. **Factorio / RimWorld Modeli (`MasterItemDefinition` + `MasterItemRegistry`):**
   - `173` eşyanın tamamı **tek** immutable `MasterItemDefinition` kaydına sahip olur: `Id`, `CanonicalKey`, `DisplayNameKeyTr`, `DisplayNameKeyEn`, `ShortBadgeLabel`, `UsageHintKey`, `Category`, `SearchTags`, `UnitMassKg`, `CarryPolicy` (`DEC-02`), `DefaultCarryKind`, `PhysicalArchetype`, `GlbSubfolder`, `GlbFileName`, `PrimaryMaterialId`, `HoldMaterialId`, `IconArchetype`, `MaxStackSize`, `IsBucket`, `IsFuel`, `IsMortarSealant`, `IsCreativeCatalogVisible`, `CraftToken`.
   - Oyun/test açılışında `MasterItemRegistry.Freeze()` çağrılır; eksik/geçersiz ID veya tanımlanmamış `HoldMaterialId` varsa `Freeze()` anında hata fırlatır (RimWorld `ErrorCheckAllDefs` eşdeğeri).
   - `Stage1VisualHotbarAndInventoryUi.cs` içindeki 33 `switch` + `GetSlotDisplayName`, `GetSlotUsageHint`, `GetBannerSlotTitle`, `BuildProceduralItemIcon` ve `Stage1HolsterAndBackpackController.ResolvePhysicalCarryVisualMaterial` tamamen `MasterItemRegistry.Get(kind)` tablo okumasına döner (`O(1)` dizi indeksi).
3. **Tekil Taşıma Durum Makinesi (`PhysicalCarryState`):**
   - 4 paralel taşıma deposu (`_physicalCarry`, `CarriedShoulderKind`, `BrickHodPayload`, `HotbarSlots` içindeki kaçak fiziksel yükler) **tek** `PhysicalCarryState` otoritesinde birleştirilir. `CarriedShoulderKind` ve `BrickHodPayload` alanları kaldırılır.
   - `BrickHod` (tekne/harç teknesi) her alt-girdide gerçek `InventoryItemKind` (`AdobeBrick = 67` vs `FiredBrick = 74`) ve `Moisture01` değerini kayıpsız taşır; çiğ kerpiç asla pişmiş tuğlaya dönüşmez.
   - `BrickMold` (`BrickMold1/4/6`, `CurvedTileMold`) taşındığında gerçek `InventoryItemKind` taşır (`ItemKindId == 0` yasağı); `[Q]`/`[X]`/`[G]` bırakmalarında **0 eşya silinmesi** garanti edilir.
   - `StrawShippingCrate (134)` ayrı bir `CarryKind.ShippingCrate` (gerçek envanter alt-girdileri taşıyan konteyner) olur; `CarryKind.MoldCrate` ile çakışıp yere `BrickMold1` kurması tamamen engellenir.
4. **Bug #2 (`QuicklimePowder`) Kesin Kuralı:**
   - `QuicklimePowder (70)` için **tek kesin fiziksel ve görsel form** sabitlenir: **hem yerde hem tek elde `LimePasteBucket` (beyaz kireç kovası; `PhysicalArchetype = LimePasteBucket`, `IsBucket = true`, `DefaultCarryKind = CarryKind.DualBuckets` [tek el kova slotu], `HoldMaterialId = MaterialIdCatalog.LimePlaster`, asla `FiredClayBrick` değil!)**. Yerdeki görsel ile eldeki/kucaktaki görsel ve ağırlık/alma davranışı tek `MasterItemDefinition` kaydından okunur (%100 tutarlı; çuval/kova çelişkisi tamamen biter).

---

### Ayak 4 — Açık İstasyon FSM + `StationBlueprintService` + `CatalogSearchBar`

**Gereksinimler:**
1. **Açık İstasyon Durum Makineleri (`IStationStateMachine`):**
   - `ClampKiln`, `BrickMold`, `BrickDryingRack`, `MasonryKiln`, `GlassPotFurnace`, `MasonsChiselTable`, `SteelRebarBench`, `ConcreteMixingTrough`, `MortarSlakingTrough` gibi tüm istasyonlar `Stratocraft.Stations` altında açık durum (`enum State`) + geçiş (`TryTransition`) + `IWorldInteractable.Evaluate/Execute` olarak modellenir.
   - `ClampKilnFsm` durumları: `Empty` -> `LoadingBricks` -> `AwaitingFuel` -> `AwaitingMudSeal` -> `ReadyToIgnite` -> `Firing` -> `Cooling` -> `ReadyToUnload`.
   - `ClampKilnFsm` kuru/ıslak ayrımını `CarryKind` ismine göre değil doğrudan `PhysicalCarrySubEntry.Moisture01 <= 0.08f` değerine göre verir; hem rozet hem `[E]` aksiyonu aynı `Evaluate()` çıktısını kullanır.
2. **`StationBlueprintService` (Sihirli Direkt Spawn'ın Kaldırılması — Bug #4):**
   - `[B]` menüsündeki 6 istasyon (`MasonryKiln`, `GlassPotFurnace`, `MasonsChiselTable`, `SteelRebarBench`, `ConcreteMixingTrough`, `MortarSlakingTrough`) ve `Stage1InteractivePlayController.cs:13930-13953` altındaki diğer direkt-spawn istasyonları (`CarpentryAssemblyBench`, `BlacksmithWeldingBench`, `BrickMold4`, `BrickDryingRack`, `PalletSled`) artık tek tıkla anında var olmaz.
   - **Survival Akışı:** `[B]` kartı seçilince `StationBlueprintService` 3B hayalet önizleme (`GhostPreview`, eğim/çakışma doğrulamalı, `[R]` döndürmeli) açar; `[LMB]` zemine **inşa şablonu (construction site)** kurar; oyuncu gerekli malzemeleri (`BOM`) şablona `[E]` ile teslim edip tamamladığında gerçek istasyon doğar.
   - **`[F4]` Creative İstisnası:** `[F4]` açıkken hayalet önizleme + `[LMB]` yerleşimi yine kullanılır (havaya/iç içe spawn önlenir), ancak BOM maliyeti anında tamamlanır.
3. **Evrensel `CatalogSearchBar` (`Stratocraft.UI` — Bug #4 UX Gereksinimi):**
   - `Stratocraft.UI` altında yaşayan, yeniden kullanılabilir, **`0-GC`** (`_lastRawQuery` önbellekli + sabit `char[128]` normalizasyon ve `int[512]` sonuç tamponlu) `CatalogSearchFilter` + `CatalogSearchBar` bileşeni hem **`[B]` İnşa/Zanaat Hub'ının TÜM sekmelerine** (`HubTabIndex == 0, 1, 2, 3, 4`) hem **`[Tab]` Envanter / `[F4]+[Tab]` Yaratıcı Kataloğuna** entegre edilir.
   - Türkçe karakter duyarsız (aksan normalizasyonu: `ç/c, ğ/g, ı/i, ö/o, ş/s, ü/u`), hem TR hem EN ad + kategori + etiket (`SearchTags`) üzerinden anında (`< 0.1 ms`, `0 B/kare` GC) filtreleme yapar; odaklandığında `IModalInputGate` (`ModalInputAndCursorStack`) üzerinden WASD/E/Q/B karakter tuşlarını kilitler (`ESC` ile temizler/çıkar).

---

### Ayak 5 — Birleşik İnşaat Hattı (`HouseConstructionPipeline` + `StructuralPieceKind` + Voxel-Direct Ground Truth)

**Gereksinimler:**
1. **Tek Kanonik Yapı Elemanı Enum'u (`StructuralPieceKind`):**
   - `PlanElementKind (21)` -> `BlueprintPieceKind (6)` -> `RigidTimberPieceKind (19)` üçlü kayıplı çeviri zinciri tamamen kaldırılır.
   - `Stratocraft.Contracts` içinde tanımlanan tekil `StructuralPieceKind` (tüm 9 ekolün taşıyıcı, dolgu, kalıp, donatı, kemer, çelik ve merdiven rollerini kapsayan kayıpsız enum) hem plan emitter'ları, hem yapısal analizci (`TimberBlueprintStructuralAnalyzer`), hem fizik köprüsü (`RigidTimberBridge`), hem `[K]` söküm (`DEC-04`) tarafından doğrudan kullanılır.
   - Üst kat `ConcreteSlabDeck`'in `SteelDeck`'e dönüşmesi, `ArchVoussoir`/`ArchKeystone`'un ahşap kirişe dönüşmesi ve `10/19` elemanın `_ => WallLog` dalında kimliğini kaybetmesi yapısal olarak yok edilir.
2. **Ortak Temel Kazısı (`FoundationExcavationService` — Bug #5b):**
   - Hem toplu/test kurulumu (`SpawnStagedSchoolHouseFromEmits`) hem gerçek oyuncunun kademeli inşası (`SpawnIncrementalSchoolEmitPiece`) tek bir `HouseConstructionPipeline` ve ortak `FoundationExcavationService` çağırır.
   - Betonarme (ve temel çukuru gerektiren diğer ekollerin) ilk temel elemanı veya plan şablonu aktive edildiğinde `-1.60 m` derinlik + `±0.35 m` çalışma payı her iki yolda da deterministik olarak kazılır.
3. **Ayrık Tuğla Geometrisi ve Eksen-Hizalı Shader (`Bug #5a`):**
   - `MasonryWallBlock` elemanları düz `safeHe * 2f` prizma olarak değil, kenarlarda fiziksel harç derzi girintili (`mortarRecessM = 0.008 m` veya ayrı derz şeritli chamfer'lı mesh) ayrık tuğla geometrisiyle üretilir.
   - `Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl:379-396` içindeki `courseRate = 4.0` (`0.25 m`) ve `(p.x + p.z)` diyagonal formülü düzeltilir: fiziksel kurs yüksekliği `0.225 m` (`1 / 0.225 = 4.4444`) ile senkronize edilir ve yatay/düşey yüzey normaline göre eksen-hizalı (triplanar: `abs(n.x) > 0.5 ? p.z : p.x`, üst/alt yüzde 2B tuğla örgüsü) hesaplama yapılarak 45° şerit artefaktı sıfırlanır.
4. **Voxel-Direct Ground Truth ve Koşulsuz Çökme (`Bug #6`):**
   - `OnTerrainVoxelChanged` ve tüm temel zemin sorguları, gecikmeli/bayat `MeshCollider` raycast'i (`TryRaycastRenderedTerrainY`) yerine `IWorldVoxelReader` üzerinden **doğrudan 3B voxel dizisi / 3D DDA** sorgular.
   - Yassı radye temel plakları (`ConcreteFoundationSlab`) dahil **tüm** `StaticAnchored` elemanlar altındaki katı voxel tabanını (çok noktalı ızgara örneklemesi: 4 köşe + merkez + kenar ortaları, `solidRatio < threshold`) doğrudan voxel dizisinden doğrular; altındaki toprak kazıldığında radye plak `StaticAnchored` (`Flags & 2`) bayrağını derhal kaybeder ve `HasStaticAnchoredConcreteSlabUnder` kalkanı çöküşü engelleyemez.
   - `1.10 m` çevre temel perdesi (`FoundationStemWall`) boyut oranına göre yanlışlıkla `isGroundedSlab=false` sayılmak yerine açık `StructuralPieceKind.ConcreteStemWall` kimliğiyle değerlendirilir; üzerindeki kolonlar kırıldığında üst yapı için hayalet destek noktası üretmez.
   - `TimberStaticEquilibriumSolver` içinde `supportCount == 0` koşulu **bypass edilmez** — aktif düşey desteği sıfıra düşen (`supportCount == 0`) herhangi bir üst kütle (kolonları kırılan katlar veya altı tamamen kazılan radye temel) **koşulsuz olarak dinamik çökmeye** geçer.

---

### Ayak 6 — Gözlemlenebilirlik ve Otomatik Mimari Bekçiler (`ActionTrace` + `ArchitectureFitnessTests` + Ratchet)

**Gereksinimler:**
1. **`ActionTrace` Gözlemlenebilirlik Hattı (`Stratocraft.Core` + `Stratocraft.Contracts`):**
   - `Stratocraft.Core` içinde (`Assets/_Stratocraft/Core/Logging/ActionTraceRingBuffer.cs`, `IActionTraceSink` sözleşmesiyle) sabit kapasiteli (`1024` kayıt) `0-GC` `ActionTraceRingBuffer` tutulur ve `SqliteTelemetryLogger` ile doğrudan bağlanır.
   - `InteractionRouter` (`Stratocraft.Interaction`) ve istasyon FSM'leri her oyuncu etkileşimini (`Key`, `CrosshairTargetId`, `TargetKind`, `CarriedItemId`, `CarryCount`, `EvaluatedBadgesMask`, `ChosenDecisionCode`, `ResultCode`, `StationStateBefore`, `StationStateAfter`, `FrameIndex`) `IActionTraceSink.Record(...)` üzerinden ring buffer'a `0 B` tahsisle kaydeder; arka planda asenkron olarak `telemetry_logs.db` `action_traces` tablosuna yazılır.
   - Hata veya PlayMode QA doğrulaması anında son `N` olay tek sorguyla dökülebilir; "oyuncu `[E]` bastı ama ne oldu?" körlüğü biter.
2. **`ArchitectureFitnessTests` (`.NET 10` + Unity EditMode):**
   - `Assets/Tests/EditMode/Architecture/ArchitectureFitnessTests.cs` (`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` tarafından otomatik derlenip `.NET 10` `dotnet test` ile saniyeler içinde çalışır) şu kuralları CI/build kapısı olarak zorlar:
     1. **`.asmdef` DAG & Katman Kuralları:** `Stratocraft.Contracts` sıfır engine/domain referansı; `Interaction` -> `Stations`/`Construction` yasak; `Stations` <-> `Construction` yasak; döngü = `0`.
     2. **Enum Tamlık Sözleşmeleri (`Enum.GetValues`):** `InventoryItemKind` (`1..173`) her üye `MasterItemRegistry`'de geçerli kayıt, boş olmayan TR/EN ad, geçerli `HoldMaterialId`, geçerli `CarryPolicy` zorunlu; `StructuralPieceKind` her üye tüm emitter/analyzer/dismantle tablolarında işlenmiş olmalı.
     3. **`PlayerPrefs = 0` Kilidi:** `SettingsLegacyMigrator` dışında `PlayerPrefs.` çağrısı `0`.
     4. **Merkezi Girdi & Raycast Kilidi:** `InteractionRouter` ve `SingleCrosshairRaycaster` dışında dünya etkileşimi amaçlı yeni `Input.GetKeyDown(KeyCode.E/K/G/X/Q)` veya `Physics.Raycast` eklenmesi yasak.
     5. **`DEC-01..DEC-05` Statik Bekçileri:** `3.2f` mesafe pickup, `ItemKindId == 0` carry yükleme, `supportCount >= 1` bypass ve 6 dondurulmuş akışkan dosyasında `diff != 0` anında test fail.
3. **Ratchet (Dosya Satır Tavanı ve Switch Tavanı Kilidi):**
   - `Tools/DevGuards/ratchet-baseline.json` + `Tools/DevGuards/verify-delivery.ps1` entegrasyonu:
     - Mevcut monolitik dosyaların satır sayıları ve `switch (InventoryItemKind)` / `PlayerPrefs` sayıları tavan (baseline) olarak kilitlenir; hiçbir commit bu tavanı **artıramaz**.
     - Her faz sonunda refaktörle düşen sayılar yeni, daha düşük tavan olarak güncellenir (tek yönlü mandal / Ratchet).
     - Yeni oluşturulan hiçbir `.cs` dosyası `800` satırı geçemez (istisna: salt veri katalog kayıt dosyaları).

---

## 4. 7 Canlı Bug Doğrulama ve Kabul Kriterleri Paketi

Her canlı bug için hem deterministik `.NET 10` / EditMode testi hem de Unity 6 PlayMode (`[F2]` Genel Test Menüsü senaryosu + ekran görüntüsü) kabul kriteri zorunludur:

| Bug ID | Mevcut Kök Sorun ([DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)) | Hedef Davranış | Otomatik `.NET 10` / EditMode Testi | Canlı Unity PlayMode + `[F2]` Doğrulaması |
| :--- | :--- | :--- | :--- | :--- |
| **Bug #1** | `ClampKiln` HUD rozeti `Moisture01` okumuyor (`ISLAK >%8` gösterip `[E]` kuru yüklüyor); 0 tuğlada 2 çelişkili `[E]` rozeti; yakıt/sıva/ateşleme ayrımı yok. | `ClampKilnFsm.Evaluate()` tek kaynak: kuru (`<= %8`) tuğlada `[E] Kuru Tuğla Yükle`, ıslak (`> %8`) tuğlada `[E] ISLAK >%8 (Bloklu)` + `[Shift+E] Zorla Islak`, 0 tuğlada eldeki yakıt/tuğla durumuna göre tek tutarlı rozet. | `ClampKilnFsmTests`: tüm 8 FSM durumu x kuru/ıslak/odun/kil/çakmaktaşı matrisinde `Prompt == Action` %100 eşitlik testi. | `[F2]` ClampKiln senaryosu: kuru tuğla eldeyken rozet yeşil/aktif + `[E]` yükleme + `ActionTrace` eşleşmesi (ekran görüntüsü). |
| **Bug #2** | `QuicklimePowder (70)` 25 kg `ExternalWorldOnly`, yerde kova, `isBucket` listesinde yok, kucakta `FiredClayBrick` (kırmızı tuğla) çiziliyor. | `MasterItemRegistry[QuicklimePowder]` tek kayıt: **hem yerde hem tek elde `LimePasteBucket` (beyaz kireç kovası, `IsBucket = true`, `HoldMaterialId = LimePlaster`, asla `FiredClayBrick` DEĞİL!)** — alma/bırakma ve görsel %100 tutarlı. | `MasterItemCompletenessTests`: `1..173` tüm eşyaların `HoldMaterialId != 0`, `QuicklimePowder.IsBucket == true`, `QuicklimePowder.HoldMaterialId == LimePlaster` assert'i. | `[F2]` Kireç zinciri testi: `QuicklimePowder` yerden al -> tek elde beyaz kireç kovası doğrula -> `[Q]`/`[G]` bırak -> aynı beyaz kireç kovası geri gelsin. |
| **Bug #3** | `Stage1HolsterAndBackpackController.cs:4693-4708` raycast ıskalayınca `3.2 m` mesafe taramasıyla oyuncunun arkasındaki `[Q]` eşyasını alıyor (`DEC-01` ihlali). | `3.2 m` fallback tamamen silinir. Crosshair (`+`) doğrudan yerdeki eşyaya isabet etmedikçe `[E]` hiçbir eşyayı almaz. | `InteractionRouterDec01Tests`: `1.0 m` arkadaki eşyaya bakmadan `[E]` -> `PickedUp == false`; crosshair üstündeyken `[E]` -> `PickedUp == true`. | PlayMode testi: eşyayı `[Q]` ile bırak, `180°` arkanı dön, `[E]` bas -> envantere girmez + `ActionTrace` `NoTarget`. |
| **Bug #4** | `[B]` 6 istasyon (`MasonryKiln` vb.) anında sihirli spawn oluyor; `[B]` sekmelerinde (`0,1,2,4`) ve `[Tab]`/`[F4]+[Tab]` ekranında arama kutusu yok. | 6+ istasyon `StationBlueprintService` ile hayalet önizleme -> şablon -> malzeme tamamlama akışına geçer. `[B]` tüm sekmelerde ve `[Tab]`/`[F4]+[Tab]`'da `CatalogSearchBar` çalışır. | `StationBlueprintServiceTests` + `CatalogSearchBarTests` (TR/EN aksansız arama: `"firin"` -> `MasonryKiln`, `"kirec"` -> `QuicklimePowder`). | `[B]` aç -> `"firin"` yaz -> `MasonryKiln` seç -> hayalet önizleme gör (direkt spawn YOK!) -> `[Tab]`/`[F4]+[Tab]` arama kutusu ekran görüntüsü. |
| **Bug #5a** | `ReinforcedConcretePlanEmitter` ayrık tuğla üretiyor ama `AddBoxPieceInternal` derzsiz düz kutu basıyor; shader `courseRate=4.0` + `(p.x+p.z)` 45° şerit çiziyor. | Fiziksel derz girintili/chamfer'lı tuğla geometrisi + shader `0.225 m` kurs uyumu ve eksen-hizalı (triplanar) harç deseni (`0` diyagonal şerit). | `MasonryBrickGeometryAndShaderTests`: tuğla mesh derz boşluğu (`> 0`) + shader `HLSL` kaynak analizi (`(p.x + p.z)` yok, `0.225` uyumu). | `[F2]` Betonarme ev yakın çekim ekran görüntüsü: her tuğla ayrık görünür, duvar ve üst yüzde 45° şerit yoktur. |
| **Bug #5b** | `SpawnStagedSchoolHouseFromEmits` `-1.60 m` kazar, ancak canlı kademeli yol `SpawnIncrementalSchoolEmitPiece` hiç kazmaz; temel toprağa gömülü doğar. | Her iki yol ortak `FoundationExcavationService` kullanır; kademeli inşa da temel kurulumunda `-1.60 m` (`±0.35 m`) çukurunu otomatik açar. | `FoundationExcavationPipelineTests`: hem `Staged` hem `Incremental` modda aynı voxel dizisinde özdeş `-1.60 m` çukur hacmi assert'i. | PlayMode kademeli temel yerleştirme ekran görüntüsü: radye temel + `1.10 m` perde duvar kazılmış temiz çukurda görünür. |
| **Bug #6** | `OnTerrainVoxelChanged` bayat `MeshCollider` raycast atar; radye plak voxel okumaz; `HasStaticAnchoredConcreteSlabUnder` kalkanı + `1.10 m` perde `isGroundedSlab=false` + `supportCount == 0` bypass. | `IWorldVoxelReader` doğrudan voxel/DDA okur; radye temel dahil her ankraj altı kazılınca `StaticAnchored` düşer; `ConcreteStemWall` açık rol; `supportCount == 0` koşulsuz dinamik çökme tetikler. | `VoxelDirectStructuralCollapseTests`: (a) radye altı kazı -> anında `StaticAnchored == false` & düşüş; (b) tüm kolonları kır -> `supportCount == 0` -> üst katlar koşulsuz çöker (`0` havada asılı parça). | `[F2]` Betonarme yıkım PlayMode testi: (1) temel altını kaz -> radye+bina çöker; (2) balyoz/TNT ile kolonları kır -> üst katlar devrilir/çöker (ekran görüntüsü). |

---

## 5. Kural #7 (`[F2]` Test Menüsü), Kural #11 (5N1K) ve Kural #12 (Playtest) Gereksinimleri

1. **`[F2]` Genel Test Menüsü Güncellemesi (Kural #7):** Faz 3, Faz 4 ve Faz 5 ile birlikte `F2GeneralTestMenuCatalog.cs` + `Stage1InteractivePlayController.ExecuteGeneralTestScenario` altına şu hızlı doğrulama senaryoları eklenir:
   - `Mimari Dönüşüm: ClampKiln Kuru/Islak Prompt==Action`
   - `Mimari Dönüşüm: QuicklimePowder + BrickHod + StrawCrate Veri Bütünlüğü`
   - `Mimari Dönüşüm: StationBlueprint Hayalet + BOM İnşa`
   - `Mimari Dönüşüm: Betonarme Kademeli Kazı + Voxel-Direct Çökme (Bug #5a/#5b/#6)`
2. **5N1K Tasarım Kapısı (Kural #11):** Yeni davranış değiştiren her istasyon FSM'i (özellikle `StationBlueprintService` inşa şablonu ve `StrawShippingCrate` gerçek konteyner davranışı) kodlamadan önce `docs/mekanik-tasarim-5n1k/` altında çift-ajanlı `VERDICT: COMPLETE_SPEC` onayı alır.
3. **Bağımsız Denetmen ve Canlı Playtest (Kural #8 & #12):** Her fazın sonunda kodu yazandan bağımsız taze bağlamlı denetmen ajan `verify-delivery.ps1` (`EXIT=0`), `dotnet test` (`.NET 10` Release), Unity 6 `0 Error / 0 Warning` ve canlı PlayMode ekran görüntüsü doğrulamasını uygular.
