# DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)

> **Doküman Seti Navigasyonu:**
> - [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **[DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** *(Şu an okuduğunuz)*
> - [DOK3 — Endüstri, Tarihsel Zanaat ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

Bu rapor **sıfır tahminle**, doğrudan mevcut kaynak dosyaların satırları okunarak çıkarılmıştır. Tüm dosya yolları repo köküne görecelidir.

---

## 1. Tespit Edilen Kök Nedenler Özeti (`KN-01 .. KN-18`)

| ID | Paket | Kök Neden Özeti | Ana Dosya / Satır | Önem |
| :--- | :---: | :--- | :--- | :---: |
| **KN-01** | İP-1 | Ağaç türleri 3 kopuk listede (`7` görsel / `5` fizik / `3` voksel materyal ID) | `OrganicTreeCanopyVisualSystem.cs:41-50`, `RigidTimberTypes.cs:54-61`, `StratocraftFloatingIslandWorldGen.cs:4093-4095` | **P0** |
| **KN-02** | İP-1 | `ResolveTreeTrunkProfile` çapı hesaplıyor ama `WorldGen` çöpe atıp her ağacı `1×1 m` voksel dikiyor | `TimberLogHarvestCatalog.cs:53-96`, `StratocraftFloatingIslandWorldGen.cs:4090,4147-4148` | **P0** |
| **KN-03** | İP-1 | `BuildFallenLogVisualTris` `diameterM` parametresi almıyor; her devrilen kütük sabit `1.00 m` çiziliyor, `BoxCollider = 1.15 m` | `Stage1StructuralCollapseBridge.cs:3878,3892,3905,3934-3947` | **P0** |
| **KN-04** | İP-1 | Önizleme ve duvar yerleştirmede çap zorla `Clamp(0.36..0.62)` yapılıyor (yerde kalın → duvarda incecik / ince → şişik!) | `Stage1TimberPlacementPreviewController.cs:1812,1851`, `Stage1RigidTimberBridge.cs:3284,4420,4807` | **P0** |
| **KN-05** | İP-1 | Birçok ahşap yerleştirme çağrısı sabit `TimberWoodSpecies.Oak` yazıyor (tür dayanımı eziliyor) | `Stage1RigidTimberBridge.cs:5432,5493` | **P1** |
| **KN-06** | İP-2 | `EvaluatePlankMillingStep` çap ve boy parametresi almıyor; sabit `2 / 4 / 6` kalas üretiyor | `TimberPlankAndCabinSystems.cs:48-106` | **P0** |
| **KN-07** | İP-2 | `SawhorseBench` ikili sistem üretiyor (`FallenLongPlank` vs envanter `TimberPlank`) ve `SplitFirewood -> 4× TimberPlank` izin veriyor | `Stage1TimberInteriorController.cs:2650-2678,2710-2760` | **P0** |
| **KN-08** | İP-2 | `FallenLongPlank` sabit `32×9 cm` kesit (`-0.16..+0.16`, `-0.045..+0.045`) ile çiziliyor | `Stage1StructuralCollapseBridge.cs:3867-3872` | **P1** |
| **KN-09** | İP-2 | Uzun kalas çakarken artan `0.55..1.35 m` fire parça cebe `TimberPlank` item'ı olarak ekleniyor | `Stage1TimberPlacementPreviewController.cs:2412` | **P1** |
| **KN-10** | İP-3 | Tuğla/kiremit kalıbı, yeşil tuğla ve kurutma rafı yok; `MasonryKiln` `2× Kil + 1× Kum` ile doğrudan pişmiş tuğla ve kiremit üretiyor | `Stage1TimberSiteRigController.cs:228-235,6043-6052,6191-6206` | **P0** |
| **KN-11** | İP-3 | `CutAshlarStone` tek vuruş, `LeadedGlassPane` potas/kül olmadan `2× Kum`, `SteelRebar/XBrace` 2 külçeden dev eleman üretiyor | `Stage1TimberSiteRigController.cs:6165-6177,6211-6229` | **P1** |
| **KN-12** | İP-4 | Boş/yarı-dolu `StoneBrickPallet` içine oyuncunun elden veya `BrickHod`'dan `[E]` ile doldurma yolu yok (`BulkDepositIntoPile` sadece 4 dahili yerde) | `Stage1InteractivePlayController.cs:11004,16874,20150-20210`, `Stage1WheelbarrowController.cs:456-520`, `Stage1TimberSiteRigController.cs:3098` | **P0** |
| **KN-13** | İP-4 | `[P]` tuşu palet dahil **`223 kg`** (`64 × 3.20 + 18 kg` boş palet) dolu paleti anında ışınlıyor (`transform.position = newWorldPos`), ağırlık/kısıt yok | `Stage1InteractivePlayController.cs:6931-6935`, `Stage1TimberSiteRigController.cs:3865-3887` | **P0** |
| **KN-14** | İP-4 | `[F2]` Taş Duvar yan yana gri `CutAshlarStone` ve kırmızı `FiredClayBrick` palet koyuyor; `MortarBucket` tek tıkı tuğla yoksa sessizce gri taşa düşüyor; `ToolTrowel` tek tık=sıva/boya, sürükle=2B örme | `Stage1InteractivePlayController.cs:15451-15485,15615-15623,16992-16993,17018-17021`, `Stage1TimberSiteRigController.cs:2220-2231` | **P1** |
| **KN-15** | İP-5 | `FiredBrick`, `AdobeBrick`, `RoofTile`, `RoughStoneChunk`, `LimestoneChunk` hâlâ `CarryTier.PocketClothMat` (çantaya/hotbara giriyor!) | `InventoryWeightAndEncumbranceSystem.cs:718,735,768-785` | **P0** |
| **KN-16** | İP-5 | Merkezi iki-el kilidi yok; yalnızca `IsCarryingShoulderLog` kısmen hotbar kilitliyor (`DoorKit`, `TimberPlank`, `GlassPane`, kovalar için fiziksel kucak kilidi eksik) | `Stage1HolsterAndBackpackController.cs:1078-1104,3638-3654`, `Stage1InteractivePlayController.cs:4940,6280,20293` | **P0** |
| **KN-17** | İP-6 | `SawhorseBench` ve `[B]` 5. sekmesi (`HandleCraftRevisionLogisticsItem`) sihirli tek-tık `DoorKit`/`WindowKit`/`WaterwheelAssembly`/`ConcreteMixingTrough` basıyor | `Stage1TimberInteriorController.cs:189-212`, `Stage1InteractivePlayController.cs:14461-14509`, `Stage1SurvivalRecipeBookUi.cs:168` | **P0** |
| **KN-18** | İP-7 | `HingedDoor` sabit 3 dikdörtgen kutu (`EmitBox`), açılma/kapanma 1 karede `0° ↔ -90°` ışınlanma; menteşe torku/kırılma ve OBB süpürme çarpışması yok | `Stage1TimberInteriorController.cs:2508-2517,3781-3785` | **P0** |

---

## 2. Ayrıntılı Veri Akışı Analizleri

### 2.1 Ağaç → Kütük → Duvar Çap Kayıp Zinciri (`KN-01..KN-05`)
```
TimberLogHarvestCatalog.ResolveTreeTrunkProfile()
  → TrunkLengthM (2.5..18.0 m), BaseDiameterM (0.20..0.62 m), Species (5 tür)
  │
  ▼  StratocraftFloatingIslandWorldGen.cs:4090-4148
  → BaseDiameterM ATILIR!
  → Species sadece {OakWood, Ironwood, SpiritWood} (3 ID) olarak damgalanır!
  → Tüm ağaçlar 1×1 m voksel OctagonalColumn olarak yazılır.
  │
  ▼  Stage1StructuralCollapseBridge.cs:3878,3892,3905,3934
  → BuildFallenLogVisualTris(dst, safeSegs, woodMat, tenonEndMask)  [diameterM YOK!]
  → Görsel çap = 1.00 m sabit, BoxCollider = 1.15 m sabit!
  → Arka planda sayısal DiameterMeters = Clamp(diameterM, 0.24f, 0.56f) (varsayılan 0.42f).
  │
  ▼  Stage1TimberPlacementPreviewController.cs:1812,1851
  → diamM = Clamp(holsterCtrl.ShoulderLogDiameterM, 0.36f, 0.56f)
  │
  ▼  Stage1RigidTimberBridge.cs:3284,4420,4807
  → realDiam = Clamp(diameterM, 0.36f/0.38f, 0.62f)
  → SONUÇ: Yerde 1.00 m görünen kütük duvara konduğunda 0.42 m'ye incelir!
```
**Ek Bulgu (`MaterialIdCatalog.cs` Kapasitesi):** Şu an toplam `111` sabit tanımlı, **`145` adet boş ID yuvası** mevcut (`21..29`, `61..69`, `79..119`, `153..159`, `161..164`, `169..179`, `181..194`, `208..254`). Yeni `13+1` ağaç türünün her biri için benzersiz materyal ID ve `T_Stratocraft_MaterialLUT_256x16.png` renk/pürüzlülük/procMode sütunu **`+0.0 MB` ek VRAM** ile doğrudan açılabilir.

### 2.2 `SawhorseBench` & Tahta Üretim Akışı (`KN-06..KN-09`)
- `Stage1TimberInteriorController.cs:2620-2678`: Oyuncu omzunda kütük getirirse `EvaluatePlankMillingStep(mountedTier, step, 0f, ...)` çağrılır; bu fonksiyon `TimberPlankAndCabinSystems.cs:48-106` içinde **hiçbir çap/boy parametresi almadan** sadece `ModRegistry` çıktısına (yoksa sabit `2 / 4 / 6`) döner.
- İlk `1..3` tahta `collapseBridge.SpawnExactLengthFallenPlank(...)` ile sabit `(-0.16..+0.16, -0.045..+0.045)` (`32×9 cm`) olarak omza/yere çıkar; artan kısım ise `ui.TryAddHarvestedWorldItem(InventoryItemKind.TimberPlank, ...)` ile çantaya girer!
- `Stage1TimberInteriorController.cs:2710-2760`: Sehpa boşken envanterdeki `1× SplitFirewood` veya `LogDebarked` tüketilerek doğrudan çantaya `2` veya `4` adet `TimberPlank` verilir.
- `Stage1TimberPlacementPreviewController.cs:2412`: Uzun kalas çakma sonrası `0.55..1.35 m` fire parça doğrudan cebe `TimberPlank` olarak döner.

### 2.3 İstasyonlar, `MasonryKiln` ve Palet Akışı (`KN-10..KN-14`)
- `Stage1TimberSiteRigController.cs:228-235`: `MasonryKilnProfiles` içinde `QuicklimePowder`, `FiredClayBrick`, `RoofClayTile`, `EnglishBondBrickMasonry`, `CementClinkerNodule` tek fırın profil listesinde yer alır.
- `Stage1TimberSiteRigController.cs:6043-6052`: `FiredClayBrick`, `RoofClayTile`, `EnglishBondBrickMasonry` aynı `case` bloğunda `2× ClayLump + 1× SandPile` tüketir; kalıp, yeşil tuğla ve kurutma kontrolü yoktur.
- `Stage1TimberSiteRigController.cs:2220-2231`: `ResolveJointFreePalletBlockMaterial`, `FiredClayBrick (128)` için `PlasterPaintTerracotta (201)` döndürür (`T_Stratocraft_MaterialLUT_256x16.png` içinde `row0=(188,92,62,204)` — yani doku LUT'u aslında kırmızıdır!). Kullanıcının yaşadığı gri↔kırmızı karışmasının gerçek kaynakları:
  1. `Stage1InteractivePlayController.cs:16992-16993` (`[F2]` Taş Duvar) yan yana gri `CutAshlarStone` (`126`) ve kırmızı `FiredClayBrick` (`128`) palet koyar.
  2. `Stage1InteractivePlayController.cs:15615-15623` (`MortarBucket` tek sağ tık): `FiredBrick` yoksa sessizce gri `AshlarBlock` seçer.
  3. `Stage1InteractivePlayController.cs:15451-15485` (`ToolTrowel` tek sağ tık): Kireç badana/sıva veya `[R]` ile seçilmiş `PlasterPaint` rengini uygular.
- `Stage1TimberSiteRigController.cs:490`: `BulkDepositIntoPile` fonksiyonu mevcuttur ama yalnızca 4 yerden (`SpoilPile`, `[F2]` `SpawnStockedPile`, `Wheelbarrow Quick-Dump`, istasyon taşma) çağrılır; oyuncunun elden/BrickHod'dan normal yer paletine `[E]` ile doldurma yolu **yoktur**.
- `Stage1InteractivePlayController.cs:6931-6935` + `Stage1TimberSiteRigController.cs:3865-3887`: `[P]` tuşu paleti `transform.position = newWorldPos` ile anında ışınlar; kütle veya taşıma kontrolü yoktur.

### 2.4 `InventoryWeightAndEncumbranceSystem` Çanta Sızıntıları (`KN-15..KN-16`)
- `InventoryWeightAndEncumbranceSystem.cs:580-810`: Altyapı (`CarryTier`, `EncumbranceBand`, `BackpackMaxMassKg = 35 kg`) sağlamdır, **ancak** sınıf atamalarında ciddi sızıntılar vardır:
  - `RoughStoneChunk (9)`: `PocketClothMat, pocket=4`
  - `LimestoneChunk (69)`: `PocketClothMat, pocket=4`
  - `AdobeBrick (67)`: `PocketClothMat, pocket=2`
  - `FiredBrick (74)`: `PocketClothMat, pocket=4`
  - `RoofTile (75)`: `PocketClothMat, pocket=4`
- `TimberPlank (64)` `HandsAndArms, pocket=0` olarak işaretlenmiş olsa da `SawhorseBench` ve `PreviewController:2412` çıkışlarında `TryAddHarvestedWorldItem` çağrılarıyla çelişmektedir.
- `Stage1HolsterAndBackpackController.cs:1078-1104`: Yalnızca `IsCarryingShoulderLog` hotbar geçişini engeller; `BrickHod`, kucaktaki tuğla/taş, dolu kova ve kapı/mobilya için tek merkezli `PhysicalCarryState` el kilidi yoktur.

### 2.5 Mevcut Kapı Sistemi ve Yeniden Kullanılabilir Çatı Altyapısı (`KN-17..KN-18`)
- `Stage1TimberInteriorController.cs:3781-3785`:
  ```csharp
  EmitBox(_meshScratch, new Vector3(0f, 0f, -0.07f), new Vector3(clampedDoorW, clampedDoorH, 0.07f), MaterialIdCatalog.WoodPlank);
  EmitBox(_meshScratch, new Vector3(0.08f, 0.30f, -0.09f), new Vector3(clampedDoorW - 0.08f, 0.45f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
  EmitBox(_meshScratch, new Vector3(0.08f, clampedDoorH - 0.45f, -0.09f), new Vector3(clampedDoorW - 0.08f, clampedDoorH - 0.30f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
  ```
- `Stage1TimberInteriorController.cs:2508-2511`:
  ```csharp
  fx.IsOpenOrLit = !fx.IsOpenOrLit;
  if (fx.PivotTr != null)
      fx.PivotTr.localRotation = Quaternion.Euler(0f, fx.IsOpenOrLit ? -90f : 0f, 0f);
  ```
- **Yeniden Kullanılabilir Güçlü Mevcut Altyapı:** `Stage1RigidTimberBridge.cs` (`BinaryFormatVersion = 4`, `AddBondInternalWithRole`, `Universal3DSatGate`, `StructuralElementRole`, `Stage1TimberInteriorController.cs:330-420` `TryRaycastFixtureObb`, `Save/Load v4` mimarisi ve `SitePileMeshBuilder.BuildDynamicFillMesh`). Yeni bileşik kapı, kesitli tahta ve `BinaryFormatVersion = 5` bu altyapının üzerine sıfır çifte sistemle inşa edilecektir.
