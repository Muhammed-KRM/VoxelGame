# DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)

> **Doküman Seti Navigasyonu:**
> - [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Tarihsel Zanaat ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **[DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** *(Şu an okuduğunuz)*

---

## 1. Faz Sırası ve Bağımlılık Diyagramı

```mermaid
flowchart LR
    U1["Faz U1: 13+1 Agac, Yas/Cap ve 1:1 Sureklilik"]
    U2["Faz U2: Envantersiz Tasima, El Kilidi ve Palet [E]"]
    U3["Faz U3: Kesitli Kereste ve Bicki/Hizar Paketleme"]
    U4["Faz U4: Tugla/Kiremit Kalip, Kurutma ve Firin"]
    U5["Faz U5: Fiziksel Montaj Tezgahlari ve Sablon"]
    U6["Faz U6: Bilesik Kapi, Mentese Torku ve Salinim"]
    U7["Faz U7: Blender .glb, Save v5, RUDP ve Testler"]

    U1 --> U3
    U2 --> U3
    U2 --> U4
    U3 --> U5
    U4 --> U5
    U5 --> U6
    U1 --> U6
    U3 --> U7
    U4 --> U7
    U6 --> U7
```

**Değişmez Kısıtlar:** `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader` = **`0 diff`**. VRAM `< 16.0 MB` (`+0.0 MB`), GC `0 B/kare`, `.NET 10 Release` ve Unity 6 `0 Error / 0 Warning`.

---

## 2. Faz U1 — Kanonik `13+1` Ağaç Türü, Yaş/Çap Profili ve 1:1 Süreklilik (`İP-1`, `KN-01..05`)

- **Değişecek / Eklenecek Dosyalar:**
  - `Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs` — `145` boş ID içinden **11 yeni ahşap materyal ID** tahsisi (mevcut `3` ID korunur → toplam **`14` ağaç materyal ID**):
    - Korunan mevcut 3 ID: `SpiritWood` → **`Willow` (Söğüt / Bataklık)** eşlemesi (eski kayıtlar için geri uyumlu!), `OakWood` → **`Oak` (Meşe)**, `Ironwood` → **`Ironwood` (Demir Ağacı)**.
    - Yeni 11 ID (`153..159, 161..164`): `153=Birch`, `154=Poplar`, `155=Spruce`, `156=Pine`, `157=Cedar`, `158=Larch`, `159=Ash`, `161=Beech`, `162=Chestnut`, `163=Walnut`, `164=Palm` *(tamamı `DOK2`'de doğrulanan boş ID yuvalarıdır)*.
  - `Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs` — `TimberWoodSpecies` enum `5 -> 14` değer (`Willow=0..Palm=13`), `WoodSpeciesPhysicsLut` EN 338/USDA sabitleri + EN 350 `DecayClass` + `BurnRate`.
  - `Assets/_Stratocraft/Physics/RigidTimber/TimberLogHarvestCatalog.cs` — 5 yaş sınıfı (`Fidan/Genç/Olgun/Yaşlı/Kadim`), tür bazlı `Min/Max` çap (`12..85 cm`) ve boy (`4..22 m`), dip-tepe incelme (`D_tepe = max(0.10, 0.82 * D_dip)`).
  - `Assets/_Stratocraft/WorldGen/StratocraftFloatingIslandWorldGen.cs` & `OrganicTreeCanopyVisualSystem.cs` — `BaseDiameterM` artık çöpe atılmaz; `LOD0` dikili gövde + `LOD1` uzak orman aynı deterministik profili ve 14 ağaç materyal ID'sini kullanır.
  - `Assets/_Stratocraft/Character/Stage1StructuralCollapseBridge.cs` — `BuildFallenLogVisualTris(dst, safeSegs, woodMat, tenonEndMask, diameterM)` (`1.00 m` sabit çap kalkar; gerçek `diameterM` ve konik taper çizilir, `BoxCollider` eşleşir).
  - `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs` & `Stage1RigidTimberBridge.cs` — Tüm `Clamp(0.36..0.62)` sıkıştırmaları `Clamp(0.12..0.85)` yapılır; sabit `TimberWoodSpecies.Oak` yazan çağrılar gerçek `woodMat` → `TimberWoodSpecies` eşlemesinden beslenir; farklı çaplı kütüklerde (`kalın–ince–kalın`) sarı kertik/denge uyarısı ve `|D_alt - D_üst| > 0.08 m` ısı sızıntısı katsayısı eklenir.
  - `Assets/Art/Generated/Textures/T_Stratocraft_MaterialLUT_256x16.png` *(betikle güncellenir — aynı `256×16` boyut, `+0.0 MB` VRAM)*.
- **Diagnostik Log:** `[U1-WOOD] op=TreeFell|LogSplit|LogPlace species=... age=... dDip=... dTop=... len=... massKg=...`

---

## 3. Faz U2 — Envantersiz Taşıma, Merkezi El Kilidi ve Palet `[E]` / Mala Ayrımı (`İP-4`, `İP-5`, `KN-12..16`)

- **Değişecek / Eklenecek Dosyalar:**
  - `Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs` — `FiredBrick (74)`, `AdobeBrick (67)`, `RoofTile (75)`, `RoughStoneChunk (9)`, `LimestoneChunk (69)` → `CarryTier.HandsAndArms` / `PhysicalBulk` (`PocketMaxStack = 0`). Boş `ToolFluidBucket` (`subId=0`) `PocketClothMat`, dolu kova (`subId!=0`) `HandsAndArms` (`handsMax=2`).
  - **Yeni (Saf C#, 0-GC):** `Assets/_Stratocraft/Inventory/Systems/PhysicalCarryState.cs` — Merkezi iki-el kilidi struct/state machine: `CarryKind` (`None`, `RoundLog`, `TimberBoardStack`, `BrickStack`, `AshlarBlock`, `RoofTileStack`, `DualBuckets`, `CementSack`, `GlassPane`, `BrickHod`, `EmptyPallet`, `CompositeDoor`, `FurnitureObj`, `MoldCrate`), `IsTwoHandsLocked`, `CanOpenMenus()`, `CanUseTools()`, `CanClimbLadder()`, `TotalMassKg`.
  - `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` — Eski `IsCarryingShoulderLog` kilidi `PhysicalCarryState`'e bağlanır; `[B]`, `[N]`, `1..9`, scroll, saldırı, tırmanma ve çift etkileşim tek kapıdan engellenir (`[G]` anında yere bırakır).
  - `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` — `TryDepositFromCarryIntoSitePile` (elden/`BrickHod`'dan `[E]` ile 64'lük çapraz küp istif doldurma + `[F4]` tek tıkla 64/64); `TryRelocateSiteMaterialPile` yalnızca **boş palet** veya **`[F4]`** için izin verir (dolu palette `223 kg` uyarısı).
  - `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` — `[F2]` palet etiketleri (`Tuğla` / `Kesme Taş` / `Kiremit`), `ToolTrowel` tek-tık (Sıva/Boya) ↔ sürükle (2B Örme — sessiz gri↔kırmızı düşüşü kapalı) ↔ kucaktan `[RMB]` tekil bırakma ayrımı.
- **Diagnostik Log:** `[U2-CARRY] op=Pickup|Drop|Block|PalletDeposit|PalletReject kind=... count=... massKg=... locked=...`

---

## 4. Faz U3 — Kesit & Boy Seçimli Kereste / Kalas Üretimi (`İP-2`, `KN-06..09`)

- **Değişecek / Eklenecek Dosyalar:**
  - **Yeni (Saf C#, 0-GC):** `Assets/_Stratocraft/Physics/RigidTimber/TimberCrossSectionPlanner.cs`
    ```csharp
    public readonly struct TimberBoardSpec {
        public TimberWoodSpecies Species;
        public float WidthM;      // 0.02 .. 0.60 m
        public float ThicknessM;  // 0.015 .. 0.60 m
        public float LengthM;     // 0.50 .. sourceLogLenM
        public float Moisture01;
        public byte MillingTier;  // 0=Rive, 1=Hew, 2=FrameSaw, 3=Sawmill
    }
    public static int PackBoardsInLogCircle(
        float minDiameterM, float logLengthM, float boardW, float boardT,
        float cutLenM, float kerfM, Span<Vector2> outBoardCenters,
        out int offcutFirewoodCount, out int reusableFlitchCount);
    ```
  - `Assets/_Stratocraft/Physics/RigidTimber/TimberPlankAndCabinSystems.cs` — Sabit `2 / 4 / 6` mantığı kaldırılır; `EvaluatePlankMillingStep` gerçek `TimberBoardSpec` ve `kerf` (`12/5/3 mm`) paketlemesini çağırır; `I = b·h³/12` ve narinlik burkulması $\lambda$ hesabı eklenir.
  - `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs` — `SplitFirewood -> TimberPlank` yolu silinir; `SawhorseBench` üstündeki kütüğün uç kesitinde canlı 2B yeşil/kırmızı paketleme çizimi, 6 şablon + serbest `w/t/L` seçimi ve `SawCutProgress01` kalıcılığı eklenir; çıktı `TimberStack` paletine veya çıkış rafına düşer (`>=0.50 m` fire fiziksel tahta, `<0.50 m` `SplitFirewood`).
  - `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs` (`L2412` çebe fire kaçışı kaldırılır) & `Stage1StructuralCollapseBridge.cs` (`FallenLongPlank` sabit `32×9 cm` yerine gerçek `WidthM × ThicknessM × LengthM` çizer).
- **Diagnostik Log:** `[U3-MILL] tier=... dMin=... len=... sec=WxT kerf=... count=... flitch=... firewood=...`

---

## 5. Faz U4 — Tuğla/Kiremit Kalıp, Kurutma, Pişirme & Kesme Taş/Cam/Çelik (`İP-3`, `KN-10..11`)

- **Yeni / Değişecek Dosyalar:**
  - **Yeni (Saf C#, 0-GC):** `Assets/_Stratocraft/Physics/Materials/BrickAndCeramicProcessCore.cs`
    - `BrickMoldState` (`None`, `Placed`, `Sanded`, `ClayFilled`, `StruckFlat`, `Demolded`), `DryingBrickSlot` (`Species/ClayKind`, `Moisture01` `0.22 -> 0.05`, `TempC`, `IsSheltered`, `IsCracked`, `IsMelted`), `ClampKilnRecord` (`DryBricks`, `Fuel`, `MudSealed`, `TempC`, `Progress01`, `CoolDownTempC`).
    - Kurallar: Kumsuz çıkarma `%50` yapışma; yağmurda örtüsüz `%35+` erime; `T < 0°C` donma çatlağı; fırında `Moisture01 > 0.10` buhar patlaması (`%40–80` `BrickRubble`); `> 80°C` çıplak elle alma yanık hasarı; `Clamp Kiln` çamur sıvasız `max 720°C`.
  - `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` — `MasonryKilnProfiles` ayrılır; `MasonryKiln` yalnızca **kurumuş yeşil tuğla/kiremit** kabul eder; `BrickDryingRack`, `CurvedTileMold`, `BrickMold1/4/6`, `ClampKiln` eklenir; `MasonsChiselTable` **4 yüz yontma** + `QuarryFeatherAndWedges` kaba blok; `GlassPotFurnace` **odun külü Potas (`WoodAsh`)** zorunluluğu + döküm tablası; `SteelRebarBench` ısıtılmış (`> 900°C`) demir + dövme/kaynak döngüsü.
- **Diagnostik Log:** `[U4-BRICK] stage=Mold|Dry|RainMelt|FreezeCrack|KilnFire|SteamPop|Cooldown moisture=... tempC=... loss=...`

---

## 6. Faz U5 — Fiziksel Montaj Tezgâhları ve Sihirli Kitlerin Kaldırılması (`İP-6`, `KN-17`)

- **Değişecek / Eklenecek Dosyalar:**
  - **Yeni (Saf C#, 0-GC):** `Assets/_Stratocraft/Physics/RigidTimber/CompositeAssemblyBenchCore.cs` — Sabit boyutlu `AssemblyPartSlot` dizisi (`WoodBoard`, `SteelPlate`, `GlassPane`, `FastenerNail/Peg/Rivet/Weld`, `HingePin`); `TryAddPart`, `TryFastenHold` (`~0.35 sn/bağ` basılı tut-çak), `TryRemovePartWithPry` (`[K]` + `BentIronNail`), `FinalizeIntoCompositeObject` (toplam kütle, `CoM`, $I_y$ hesabı).
  - `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs` — `s_SawhorseCraftOutputs` sihirli `DoorKit`/`WindowKit`/`InteriorFurnitureKit` üretimi kaldırılır; `CarpentryAssemblyBench` (`2.2×1.1 m` + `3.2 m` uzatma kızağı) ve `BlacksmithWeldingBench` eklenir.
  - `Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs` & `Stage1InteractivePlayController.cs` — `[B]` 5. sekmesindeki tek-tık `HandleCraftRevisionLogisticsItem` dev istasyon üretimleri kaldırılıp **Yerinde Fiziksel Şablon Montajı** yönlendirmesine çevrilir (`[B]` yalnızca rehber/plan kitabı olur).
- **Diagnostik Log:** `[U5-BENCH] benchId=... op=AddPart|Fasten|Remove|Finalize parts=... massKg=...`

---

## 7. Faz U6 — Özgür Bileşik Kapı, Menteşe Torku ve Salınım Fiziği (`İP-7`, `KN-18`)

- **Değişecek / Eklenecek Dosyalar:**
  - **Yeni (Saf C#, 0-GC):** `Assets/_Stratocraft/Physics/RigidTimber/HingedCompositeDoorSystem.cs`
    - `CompositeDoorRecord` (parça listesi referansı, `MassKg`, `ComOffsetM`, `InertiaY`, `CurrentAngleRad`, `AngularVelRadSec`, `HingeCount`, `SupportPieceIdx`, `SupportMaxTorqueNm`, `IsBolted`, `SagAngleRad`).
    - `EvaluateHingeMountSafety(...)` → `GreenSafe (<0.70)`, `YellowWarning (>=0.70)`, `OverloadBreak (>1.00)`.
    - `StepDoorAngularDynamics(dt, pushTorqueNm, windSpeedMps, out blockedBySweep)`: Yarı-örtük sürtünmeli integratör + OBB süpürme çarpışma kontrolü + rüzgâr itkisi + Z-kuşaksız sarkma (`SagAngleRad`).
  - `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs` — Sabit 3-kutu `HingedDoor` ve `localRotation = -90°` ışınlanması kaldırılır; `[E]` açma/kapama `pushTorqueNm` uygular; `HingeMount` herhangi bir bileşik gövdeyi kapıya/kapağa/kepenke çevirir.
  - `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` — Taşıyıcı çıta kırıldığında (`τ > τ_max`) veya direk kesildiğinde `BondBreak` ile bileşik kapı tek parça devrilir; cam alt-parça varsa darbe kırılması alır.
- **Diagnostik Log:** `[U6-DOOR] doorId=... tau=... tauMax=... state=Green|Yellow|Break angleDeg=... sweepHit=...`

---

## 8. Faz U7 — Blender 4.2 `.glb` Manifesti, `Save/Load v5`, RUDP ve Test Matrisi

### 8.1 Blender 4.2 Sıfır-Elle-Modelleme Manifesti (`Tools/AutonomousAssetFactory/`, `+0.0 MB` VRAM)
`BrickMold1`, `BrickMold4`, `CurvedTileMold`, `BrickDryingRack`, `CarpentryAssemblyBench`, `BlacksmithWeldingBench`, `ToolBroadaxe`, `ToolFroeWedge`, `IronHingeHardware`, `LeatherStrapHinge`, `PalletSled` (her biri `asset_validator.py` + 4 açılı `512×512` PNG görsel denetiminden geçer).

### 8.2 `Save/Load` `BinaryFormatVersion = 4 -> 5` (Geriye Uyumlu)
- `v2/v3/v4` kayıtları bozulmadan açılır (eksik alanlar güvenli varsayılan alır).
- `v5` ek blokları: parça `WoodSpeciesId` (`0..13`), gerçek `DiameterM` / `WidthM × ThicknessM`, `Moisture01`, `Decay01`, `SawCutProgress01`; `BrickDryingSlot` dizisi & `ClampKilnRecord` listesi; `CompositeAssemblyBench` yarım montaj slotları; `CompositeDoorRecord` (alt parça/menteşe/sarkma/açı); oyuncu `PhysicalCarryState` aktif yükü.

### 8.3 Çok Oyunculu (RUDP) Replikasyon Kancaları
- **Tezgâh CAS Kilidi:** Aynı çivi/perçin slotuna 2 oyuncunun çifte çakmasını önler (`AuthoritativeServerSession`).
- **Palet Stok & Kurutma/Fırın Deltası:** Düşük frekanslı (`<= 2 Hz`, yalnızca değiştiğinde) paket.
- **Kapı Açı & Tork Kırılma Olayı:** Hareket eden kapılar `20 Hz`, uyuyan kapılar `0 B/s`; kırılma/devrilme mevcut `64 B` `StructureCollapseNetEvent` hattından yayınlanır.

### 8.4 Doğrulama ve Test Matrisi
- **`.NET 10 Release` (`TreatWarningsAsErrors=true`, `0 Error / 0 Warning`):**
  - `T-U01..T-U06`: 14 ağaç türü yaş/çap sınırları, 1:1 çap sürekliliği, kalın–ince–kalın Söğüt kırılma / Meşe taşıma, EN 350 çürüme.
  - `T-U07..T-U12`: Kerf `12/5/3 mm` paketleme (`Ø20×3m Huş`, `Ø36×4m Çam`, `Ø64×6m Meşe`), `L_kesim <= L_kütük`, köşegen sınırı, `SplitFirewood` reddi, `I = bh³/12` yön testi.
  - `T-U13..T-U18`: Tuğla kalıp kumlama/çıkarma, yağmur erime `%35`, don çatlama, buhar patlaması `%10+`, fırın yanığı, potaslı cam.
  - `T-U19..T-U24`: Palet `[E]` 64'lük doldurma, boş palet malzeme sıfırlama, dolu `[P]` reddi, kırılan paletten 0 silinme, Mala/Harç geri düşüş yasağı.
  - `T-U25..T-U30`: `PocketMaxStack = 0` sıfır sızıntı, `PhysicalCarryState` tam kilit + `[G]` bırakma, boş/dolu kova geçişi, `Save/Load v5` round-trip.
  - `T-U31..T-U35`: Fiziksel tezgâh yarım montaj kaydı, karışık malzeme, söküm (`BentIronNail`), çoklu oyuncu CAS kilidi.
  - `T-U36..T-U42`: Bileşik kapı `M/CoM/I_y`, sarı uyarı + ince çıta kırılma, 10 menteşe çıta kurtarmaz testi, OBB süpürme engeli, rüzgâr/sürgü, kesilen direk devrilme.
- **Unity 6 Canlı PlayMode Süreç Ekran Görüntüleri (`Screenshots/RevVerification/U_Realism/`):**
  - `PT-U01..U03`: Farklı yaş/tür ağaçlar, düşen kütük gerçek çapı, kalın–ince–kalın duvar.
  - `PT-U04..U06`: Bıçkı sehpası canlı 2B kesim şeması, `Ø20` red vs `Ø36` kesim, çıkış palet istifi.
  - `PT-U07..U09`: Tuğla kalıbı kumlama/basma/çıkarma, kurutma rafı/yağmur, *Clamp Kiln* pişirme.
  - `PT-U10..U11`: Palete `[E]` dizme, kucakta/omuzda kilitli taşıma + `[G]` bırakma.
  - `PT-U12..U14`: Marangoz tezgâhında bileşik kapı montajı, ince çıtaya sarı uyarı + kırılıp devrilme, yumuşak açılma + OBB çarpışma.
