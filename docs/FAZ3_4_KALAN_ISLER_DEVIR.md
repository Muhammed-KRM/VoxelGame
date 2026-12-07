# Faz 3–4 Kalan İşler Devir Dokümanı (`feat/universal-physics-and-mod-core`) — TAMAMLANDI (100% COMPLETED)

> **Durum:** `TAMAMLANDI (100% COMPLETED)` — `Devir #100` (`2026-12-07T15:45:00+03:00`)
>
> **Final Kalite Kapısı Doğrulanmış Sonuçlar (%100 Yeşil):**
> - **`.NET 10` Bağımsız Test Paketi (`Release`, `TreatWarningsAsErrors=true`):** `454 / 454` başarılı (`0` başarısız, `0` atlanan, `0` uyarı; `Wave3And4PhysicsAndModStandardTests` 5 yeni regresyon testi dahil).
> - **`Unity 6 (6000.6.7f1)` `script_recompile` & Canlı PlayMode Senaryo A–E:** `0 Error`, `0 Warning`.
> - **4 Dondurulmuş Akışkan Dosyası:** `0 diff` (`FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs`).
> - **Canlı PlayMode Ölçümleri:**
>   - **Güney Başlangıç Köyü (`UnifiedSettlementStructureSpawner`, `Lod0PhysicalRadiusMeters = 192m`):** `villageSites = 21`, `villagePieces = 4711` spawn anında fiziksel üretildi; 1 köy kirişi kesildiğinde `111` köy parçası `DynamicActive` olarak çöktü (`V6PhysicalSettlements` sahne önbelleği).
>   - **`[F2]` Aşama 10 Ev:** `0` monolitik döşeme levhası, `0` dev çatı paneli, `129` kanonik `0.24×0.045×2.20m` döşeme kalası (`0` adet `Flags |= 2`), `91` tekil `RoofSheathing` çatı kalası, `9` tekil `0.55×0.18×0.85m` `ThatchBundle` tavan demeti, `4` korunan camlı pencere (`0` deri ezilmesi), `ModRegistry.Shared` `93` aktif ürün kartı.
>   - **`WorldItem` 2. Kat Çarpışması:** 2. kat kalası (`#4969`, `plankTopY = 97.204m`) üzerine bırakılan `FlintStone` `97.344m`'de temizce durdu; destek kalasları kırıldığında uyanıp `94.827m`'ye düştü (`dropped = True`).
>   - **2. Kat `floorJoist` Kiriş Kesimi:** Üstündeki `63` döşeme kalası `DynamicActive` olarak çöktü.
>   - **`OptionalPlankGridPreviewSession`:** Hayalet önizlemede `0` parça yerleştirildi (`PreviewZero = True`), onayda `3` gerçek kalas yerleştirildi (`Applied = 3`).

---

## 1. Bu Oturumda Tamamlananlar (Wave 1A, Wave 1B, Wave 2)

### Wave 1A — Ölü Kod & `VisualChestCasSystem` Temizliği
- **Silinen ölü dosyalar (+ `.meta`):**
  - `Assets/_Stratocraft/Voxel/Systems/ChunkStreamingSystem.cs`
  - `Assets/_Stratocraft/Voxel/Systems/VoxelInteractionSystem.cs`
  - `Assets/_Stratocraft/Voxel/Jobs/BinaryGreedyMeshingJob.cs`
  - `Assets/_Stratocraft/UI/HudAndCrosshairController.cs`
  - `Assets/_Stratocraft/Inventory/Systems/BackpackInstancedRenderer.cs`
  - `Assets/_Stratocraft/Inventory/Systems/VisualChestCasSystem.cs`
  - `Assets/_Stratocraft/Networking/LiteNetLibVoxelStreamer.cs`
  - `Assets/_Stratocraft/Core/Math/Morton3D.cs`
  - `Assets/Tests/EditMode/GreedyMeshingBenchmarkTests.cs`
- **Güncellenen dosyalar & testler:**
  - `HybridSurfaceNetsAndShapeMesher.cs` (`PaddedSurfaceNetsDualBurstJob` kaldırıldı), `OffScreenNavSpanStepJob.cs` (`OffScreenAgentState`/`ExecuteStep` kaldırıldı), `DungeonGeneratorSystem.cs` (`DungeonBlueprint`/`CalculateBossHpMultiplier`/`GenerateDungeon` kaldırıldı), `StratocraftConstants.cs` (`PristineChunkDecayGameDays` kaldırıldı; `IWorldPersistenceService.cs` ve `RegionFileStore.cs` varsayılan parametreleri `14u` yapıldı), `StratocraftStage1SceneBuilder.cs`, `Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj`.
  - Testler: `VoxelBitPackingAndPoolTests.cs`, `InventoryCasAndMatterCrystalTests.cs`, `WorldStreamingAndFloatingOriginPlayTests.cs`, `CharacterAndTacticalBackpackPlayTests.cs`, `StructurePersistenceAndCollapseTests.cs`.

### Wave 1B — R2.4 Seçenek A: Tekil Yapısal Hakem & Eski Sistemlerin Tasfiyesi
- **Tekil Yapısal Hakem:** `Stage1RigidTimberBridge` + `TimberStaticEquilibriumSolver` (`+ XpbdRigidTimberSolver + UniversalCollisionAndSupportSolver`).
- **Silinen paralel çözücü / şantiye / eski yerleşim sistemleri (+ `.meta`):**
  - `BuildingSiteLogisticsController.cs` (benzersiz istasyonlar taşınarak), `Stage1MindBuildingController.cs`, `ModularStructureCollisionSolver.cs`, `CityChunkLodBatchRenderer.cs`, `UnifiedStructureGraphSolver.cs`, `MortarAndInteriorEnvironmentSolver.cs`, `SettlementBuildingBlueprints.cs`, `UnifiedSettlementBuilder.cs` (`ResolveVillageCulturalStyle` ve profil yardımcıları `SettlementLayoutSystem.cs` içine taşındı).
  - `[Shift+L]` `SpawnThreeStoryLogCabinPilot` (`Stage1RigidTimberBridge.cs`) ve `FurnishPilotCabin` (`Stage1TimberInteriorController.cs`) kaldırıldı; `[F2]` tek kanonik test evi olarak bırakıldı.
- **Dalga C Kancaları Korundu:** `UnifiedStructureTypes.cs` (`StructuralNode64`, `ArchitecturalSchool`, `StructureMaterialCatalog`), `Stage1StructuralCollapseBridge.cs` ve `MatterCrystalDecisionA3Policy` (`Stage1MatterCrystalAndMiningController.cs`) silinmeden korundu.

### Wave 2 — Modüler Çekirdek (`Stratocraft.Core.Modding`), İlke 4 & İlke 6
- **`Assets/_Stratocraft/Core/Modding/GlbColor32LutQuantizer.cs`:** Kopya `s_MaterialLutRgb` tablosu kaldırıldı; `QuantizeRgbToMaterialId` doğrudan `MaterialIdCatalog.GetBaseColorRgb24(matId)` kullanıyor (`0 B GC`).
- **`Assets/_Stratocraft/Core/Modding/ModRegistry.cs`:** `ModRegistry.Shared`, `TryGetProductByVanillaArchetype`, `CopyRecipesByStation`, `TryGetCanonicalId`/`TryGetDisplayNameKey` eklendi. `VanillaCoreCardsBootstrap` tüm 66 vanilya arketipi (`0..65`), tam `StudioBoneSocket` setleri (`RightHandGrip`, `LeftHandGrip`, `NailOrPinAnchor`, `HolsterWaist`/`HolsterBack`), `floor_plank`, `roof_sheathing`, 19 iç mekân mobilyası, 5 zanaat istasyonu, sıkılaştırılmış `FloorPlank`/`RoofSheathing` (`0.18m` / `15°`) plan kuralları ve çekirdek `cloth_mat`/`sawhorse`/`mortar_trough`/`bloomery`/`campfire` tarifleriyle genişletildi.
- **`ClothMatCraftingSystem.cs`, `PrimitiveSurvivalCraftingCatalog.cs`, `SurvivalRecipeBookCatalog.cs`:** `ModRegistry` istasyon/malzeme eşleştiricileri eklendi (`TryMatchModRegistryClothRecipe`, `ClothCenterConsumeEntry` 0-GC yuvaları); ölü `WorkshopIndoorPlacementRule` ve `EvaluateWorkshopIndoorPlacement` silindi.
- **`TimberPlankAndCabinSystems.cs`, `TimberCabinInteriorSystem.cs`, `DaVinciBlueprintSketchAtlas.cs`:** `EvaluatePlankMillingStep` çıktı kalas sayılarını `ModRegistry.Recipes` üzerinden okuyor; `TimberInteriorRecipe` üzerine `ProductContentId`/`RecipeContentId`, `RequiredFasteners` (çivi/kavela) ve `RequiresHammerOrAxe` + `TryGetFixtureProductRecord`/`TryGetFixtureModRecipe` eklendi; `KilnFurnace = 13` çizimi ve `PlankFloor`/`RoofSheathing`/`InteriorFurniture` eskizleri eklendi.
- **`Stage1VisualHotbarAndInventoryUi.cs` & `Stage1SurvivalRecipeBookUi.cs`:** `VisualChestCasSystem` parametre ve çağrıları temizlendi; `GetMaxStackCount` ve `MapToPhysicalArchetype` sabit switch ormanları `ModRegistry.TryGetProductByVanillaArchetype` + 0-GC LUT üzerine alındı; 15 sabit `ConsumeCenterKindCount` çağrısı `TryGetConsumeSlot` döngüsüne indirildi; `Stage1SurvivalRecipeBookUi` içine `ActiveModRegistry` ve gerçek sabitleyici gereksinimleri bağlandı.
- **`Stage1TimberBlueprintPlannerController.cs`:** `AutoHouseShell` ve `Oto Çatı` (`ConfirmPendingAutoRoof`) için İlke 6 canlı hayalet önizleme -> açık `[Enter]`/`Sol Tık` onay geçidi (`[R]`, `[H]`, `[J]`, `[ESC]`/`Sağ Tık` iptal) eklendi; `2×2m` `FloorDeck` ve tek parça `RoofSlope` blokları `0.24×0.045×2.20m` bireysel `FloorPlank`/`RoofSheathing` yuvalarına (`ModPlanSlotRoles`) dönüştürüldü.
- **Yeni 2 bağımsız dosya oluşturuldu:**
  - `Assets/_Stratocraft/Character/OptionalPlankGridPreviewSession.cs`
  - `Assets/_Stratocraft/Physics/RigidTimber/UniversalWorldSurfaceResolver.cs`

---

## 2. Tamamlanan Faz 3–4 Dalgaları (`Wave 3A`, `Wave 3B`, `Wave 4A`, `Wave 4B` & `Faz 4 Final Gate` — %100 TAMAMLANDI)

### Wave 3A — `WorldItem` Çarpışması & Arazi/Bina Yüzey Senkronu
1. **`Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`:**
   - `NearPhysicsColliderRadius` değerini `-1` yerine dinamik `>= 2` (`5×5` chunk = `80×80m`) yap; `VoxelChunk_{cx}_{cz}` nesnelerine `LayerMask.NameToLayer("VoxelTerrain")` katmanını ata ve `UpdateNearPlayerColliderRing` asenkron collider bake yolunu aç.
   - `Awake()` içinde `ModRegistry` tek örneğini başlat (`VanillaCoreCardsBootstrap.RegisterCoreCards` + `Compile()` + `ModRegistry.SetShared`) ve `UniversalWorldSurfaceResolver` örneğini `Stage1RigidTimberBridge` + `Stage1TimberInteriorController` + `worldChunks` kaynaklarına bağla.
   - Destek parçası kırıldığında (`_structureDirtyGeneration` artışı veya `0.15s` kontrol) yerleşik (`IsSettled`) düşmüş eşyaları uyandır (`IsSettled = false`).
2. **`Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` (`StepDroppedWorldItemsPhysics`):**
   - Dikey yüzey sorgusunu `IWorldSupportSurfaceQuery.TrySampleHighestSupportBelow(pos, searchCeilingY, itemRadiusM, out WorldSurfaceHit hit)` üzerinden çalıştır (1./2. kat kalasları, silindir kirişler, mobilya üstleri, arazi).
   - `[Q]` fırlatma / yatay hareket için `TryResolveHorizontalItemCollision(prevPos, ref nextPos, ref velocity, itemRadiusM)` bağla (duvar/mobilya içinden geçmeyi engelle, `0.22` sekme ile depenetrate et).
3. **`Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs` (`StepDroppedWorldItems`):**
   - `IWorldSupportSurfaceQuery` ile düşmüş eşyaları bina katlarında ve mobilya üstlerinde durdur; `RigidStructurePiece` için `MatterCrystalDecisionA3Policy` bağışıklığını doğrula.
4. **`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` & `ModProductPhysicsSimulator.cs`:**
   - `BuildBoxVisual` ve `BuildCylinderVisual` görsellerine senkron `BoxCollider` / `CapsuleCollider` ekle; `TrySplitPieceAtWorldPoint` ve `DynamicActive` hareketinde transform senkronunu koru.
   - `ModProductPhysicsSimulator` içine `IWorldSupportSurfaceQuery` köprüsünü bağla.

### Wave 3B — Gerçek Kiriş Taşıyıcılığı, Zemin Çökmesi & Sıralı IK Çivileme
1. **`Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs`:**
   - `StructuralBondLoadRole` (`LoadBearingVerticalOrSeat = 0`, `LateralStitchOnly = 1`) ekle; `RigidTimberState.PendingFastening` (sol el tutuşlu geçici çivileme durumu) ekle.
2. **`Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs`:**
   - Bağ rolü ayrımı: `LateralStitchOnly` yan dikiş bağları tek başına dikey yük taşıyıcı (destek) sayılmasın; yalnızca `LoadBearingVerticalOrSeat` alt destek sağlar.
   - `Plank` ve `RoofSheathing` parçalarında `Flags |= 2` (yer ankrajı) kesinlikle yasaklansın.
   - `Step 3.5` sütun/destek kontrolünü `|axisW.Y| > 0.85f` + `>= 0.35m` açıklıkta konsol/destek testi ile sıkılaştır.
   - `ReevaluateStaticEquilibrium` sonunda `StaticAnchored` kalan her `Plank`/`RoofSheathing` için altındaki `LoadBearingVerticalOrSeat` hedeflerinin hala `StaticAnchored` ve `_pieceRemoved == 0` olduğunu doğrula; bağı kopan kalası anında `DynamicActive` yap.
3. **`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` & `Stage1RigidTimberBridge.UniversalPhysics.cs`:**
   - `TrySplitPieceAtWorldPoint` içinde kesilen parça için derhal `BreakAllBondsForPiece` + `ReevaluateStaticEquilibrium(worldChunks)` çağır (ve `Kip 0` `TreeAndLooseChop` balta darbesini yapısal kiriş/direk hasarıyla tutarlılaştır).
   - `EvaluateAndExecuteUniversalPlankCarpentry`: `[F]` sıralı çakımda parçayı `PendingFastening` olarak tut, `DualHandIkSequencer` her çivi darbesinde (`~0.18s/çivi`) ilgili çivi pini + bond corner bitini kilitlesin; erken iptalde eksik çivili parça `ReevaluateStaticEquilibrium` ile düşsün.
   - `WriteBinaryState` / `ReadBinaryState` v2 formatına `StructuralBondLoadRole` ekle.
   - `HasStaticPieceMatchingBlueprint`: `slabTol = 0.90f` kaldır; `FloorPlank` / `RoofSheathing` yuvalarını `0.18m` pozisyon ve `15°` açı toleransıyla tek tek doğrula.
   - `OptionalPlankGridPreviewSession` oturumunu oyuncu elinde `TimberPlank`/`ThatchBundle` varken `[Tab]`/`[V]` ile tetiklenecek şekilde bağla (yalnız onayda gerçek kalas+çivi tüketimi; manuel serbest yerleştirme her zaman varsayılan).
4. **5 Yeni `.NET 10` Regresyon Testi (`Tests/StandaloneCoreTests/` veya `Assets/Tests/EditMode/`):**
   - `BeamCut_BreaksLoadBearingBonds_AndCollapsesOverheadFloorPlanks`
   - `PlankFloor_DoesNotUseFlagsBit2AsGroundAnchor`
   - `WorldItem_StopsOnBuildingUpperFloorAndTerrain_NeverPassesThrough`
   - `OptionalPlankPreview_RequiresUserConfirm_AndPreservesManualPlacement`
   - `VanillaCoreCards_DrivesInventoryAndBloomeryTopology`

### Wave 4A — `[F2]` Test Evi Yenilemesi & 19 Mobilya Kartı
1. **`Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` (`SpawnStagedTwoStoryHouse`):**
   - Aşama 1–2: Tüm metinler *"10 Aşamalı Ev Çarkı"*; şantiyede kanonik `0.24×0.045×2.20m` kalas istifleri, çivi, kavela, harç ve araçlar.
   - Aşama 3: Gerçek `Cobblestone`/çakıl dolgulu kazılmış çukur + `SoilEmbedmentEvaluator` profili; tamamlanmış direklerde `Flags |= 2` çakışmasını temizle.
   - Aşama 5: 2. kat `floorJoists` aralığını `<= 1.85m` (`5` kiriş, `1.60m` merkez aralığı: `{-3.20, -1.60, 0.00, +1.60, +3.20}`) ve çatı merteklerini `<= 1.85m` (5 çift mertek + `RidgeBeam` + `TieBeam`) yap.
   - Aşama 6: 1. ve 2. kat döşemelerini `0.24×0.045×2.20m` tekil `TimberPlank` dizileriyle kur (`0` adet `Flags |= 2`, `LoadBearingVerticalOrSeat` + görünür 3B çivi pinleri, doğal merdiven boşluğu); merdivende çift yan taşıyıcı kiriş (`Stringer`) + `0.24m` basamak kullan.
   - Aşama 7: Ön/arka çatı kaplamasını `0.24×0.045×2.20m` tekil `RoofSheathing` tahtalarıyla (`~0.242m` eğim adımı, baca boşluğu doğal kalas durdurmayla) kur; `CutChimneyOpeningInDecksAndRoof` ve monolitik `Bargeboard` levhalarını sil.
   - Aşama 8–10: İç bölme duvarını dikme + yatay `0.24×0.045×2.20m` kalas/dolgu ile kur; tavan yalıtımını tekil `ThatchBundle` (`0.55×0.18×0.85m`) demetleriyle yap; Aşama 9 kopya korkuluğunu sil; `[F2]` varsayılan akışında hayalet önizleme -> `[Enter]` onay geçidi ekle (test API'si `ExecuteHouseStagingPreset` korunsun).
2. **`Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs`:**
   - 19 mobilya/istasyonun tamamını `ModRegistry` `PhysicalProductCard` + `ModProductPhysicsSimulator` ile bağla; destek duvar/zemin kırılınca yerçekimiyle düşme/devrilme uygula.
   - Aşama 8 camlı pencerelerin Aşama 9'da `HasOiledHidePane` ile ezilmesini düzelt.
   - Kalas biçme adımlarını `TimberPlankAndCabinSystems.EvaluatePlankMillingStep` ile tekilleştir ve `TimberCabinInteriorSystem.SawhorseRecipes` çivi/kavela + çekiç/balta gereksinimlerini uygula.

### Wave 4B — Fiziksel `WorldGen` Yerleşimleri & Bloomery 3B Topoloji
1. **`Assets/_Stratocraft/Inventory/Systems/MindStructureClusterValidator.cs`:**
   - `ValidateBloomeryFurnace` (ve kömür/kireç ocağı) doğrulamasını `TopologicalMultiblockSolver` ile bağla (kapalı 3B iç hacim, sızıntı koordinatı, baca/üfleç portu, hacme göre kapasite ölçekleme).
2. **Yeni `Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs`:**
   - Yakın `LOD0` (`<= 48m`) yerleşim binalarını oyuncunun inşa ettiğiyle birebir aynı `RigidStructurePiece` (direk, kiriş, `0.24×0.045×2.20m` kalas döşeme/çatı, çivi) + etkileşimli `Stage1TimberInteriorController` mobilyalarıyla üret; uzak `LOD1/LOD2` için hafif siluet koru.
3. **Eski Voksel Bina Kalıntılarının Temizliği:**
   - `VoxelSettlementArchitectureStamp.cs` içindeki sur/sokak feneri/tarla çiti & ekin yardımcılarını `SettlementLayoutSystem.cs` içine taşı; ardından `VoxelSettlementArchitectureStamp.cs` ve `VoxelMicroFurnitureTemplates.cs` (+ `.meta`) dosyalarını sil.
   - `Stage1InteractivePlayController.cs:8134` (`TryToggleDoorMicroVoxel` kaldırılıp tekil `HingedDoor` kullanımına geç) ve `StratocraftFloatingIslandWorldGen.cs:3403` (`StampChunkBuildings` çağrısını `UnifiedSettlementStructureSpawner` ile değiştir).
   - `VoxelSettlementArchitectureTests.cs` testini yeni fiziksel yerleşim mimarisine göre güncelle.

### Faz 4 — Final Doğrulama & Kalite Kapısı
1. **4 Dondurulmuş Akışkan Dosyası (`0 diff` zorunlu):**
   `git diff -- Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`
2. **`.NET 10` Bağımsız Test Paketi (`0 Failed, 0 Warning`):**
   `$env:DOTNET_TieredCompilation="0"; dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release --nologo`
3. **Unity Derleme (`0 Error / 0 Warning`):** Unity `script_recompile` doğrulaması.
4. **Canlı Unity PlayMode Senaryoları (A–E):**
   - (A) `WorldItem` bina 1./2. kat kalaslarında, mobilya üstünde ve arazide durur, duvar/zeminden geçmez.
   - (B) Alt taşıyıcı `floorJoist` kırılınca üstündeki `0.24×0.045×2.20m` zemin kalasları gerçekten çöker.
   - (C) `[F2]` Aşama 10 tam uyumluluk (`0` adet `Flags |= 2` kalas, `<= 1.85m` kiriş aralığı, 19 mobilya kartı, cam korunumu).
   - (D) `OptionalPlankGridPreviewSession` hayalet önizleme -> `[Enter]` onay ve tam manuel serbest yerleştirme.
   - (E) Unity Console `0 Error` + `DURUM_VE_DEVIR.md` ve `docs/test-raporlari/` güncellemesi.

---

## 3. Kalıcı Standartlar ve Kırmızı Çizgiler

- **Vanilla == İlk Mod (İlke 4):** Yeni sabit `switch-case` eşya/yığın/tarif/soket tablosu yazılmaz; tüm veri `Stratocraft.Core.Modding` (`PhysicalProductCard`, `RecipeDefinitionCard`, `StudioBoneSocket`, `ModRegistry`) üzerinden akar.
- **Tekil Fiziksel Hakem (İlke 3):** Tüm yapılar `Stage1RigidTimberBridge` + `TimberStaticEquilibriumSolver` üzerinde tek doğruluk kaynağı olarak çalışır; paralel graf/çözücü açılmaz.
- **Gerçekçi Süreç & Opsiyonel Önizleme/Onay (İlke 6):** Hiçbir gerçekçi adım atlanmaz; kolaylıklar yalnızca canlı hayalet önizleme + açık kullanıcı onayıyla çalışır ve manuel serbest inşa özgürlüğü asla kaldırılmaz.
- **Performans & Bellek Bütçeleri:** Çalışma zamanı sıcak yollarında `0 B/kare` GC Alloc, toplam doku VRAM `< 16.0 MB`, Oyun RAM `< 2.500 MB`.
- **Çift Hedef Uyumluluğu:** `.NET Standard 2.1` (Unity) ve `.NET 10` (`TreatWarningsAsErrors=true`) birlikte derlenir; `System.Math.Clamp/Max/Min` ve `#if UNITY_5_3_OR_NEWER` korumaları zorunludur.
- **4 Dondurulmuş Akışkan Dosyası:** `FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs` kesinlikle değiştirilmez (`0 diff`).
- **Taşınabilirlik:** Hiçbir kod, test, doküman veya `.ps1` dosyasına sabit mutlak disk yolu yazılmaz; yalnızca göreceli yollar ve `$PSScriptRoot` kullanılır.
