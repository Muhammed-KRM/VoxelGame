# DOK2 — Mevcut Kod Debug ve Akış Raporu (Ölçüm ve `dosya:satır` Kanıtları)

> **Belge Seti (4'lü Mimari Dönüşüm Standardı):**
> - **DOK1:** [Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **DOK2 (Bu Belge):** [Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3:** [Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4:** [Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **Doğrulama Notu:** Bu dokümandaki tüm dosya sayıları, satır sayıları, referans sayımları ve `dosya:satır` konumları mevcut depo üzerinde doğrudan okunarak ölçülmüştür (tahmin = `0`).

---

## 1. Mevcut `.asmdef` Bağımlılık Ağı ve Tanrı Assembly Analizi

Depo genelinde toplam **`13` `.asmdef`** dosyası (`11` adet `Assets/_Stratocraft` + `2` adet `Assets/Tests`), **`306` oyun C# dosyası / `331.570` satır** ve **`96` test dosyası** (`24` adet `Assets/Tests` [`18.078` satır] + `72` adet `Tests/StandaloneCoreTests`) bulunmaktadır.

### 1.1 Tüm `.asmdef` Envanteri

| # | Assembly Adı (`.asmdef`) | Dosya | Satır | Toplam Payı | `Stratocraft.*` Referansları |
| :--- | :--- | :---: | :---: | :---: | :--- |
| **1** | `Assets/_Stratocraft/Character/Stratocraft.Character.asmdef` | **71** | **159.785** | **%48,19** | `Core`, `Voxel`, `Physics`, `WorldGen`, `Rendering`, `Inventory`, `CreaturesAI`, `Networking`, `UI` (**9/9 runtime!**) |
| **2** | `Assets/_Stratocraft/Core/Stratocraft.Core.asmdef` | 52 | 47.988 | %14,47 | *(Yok — yalnızca `Unity.Burst/Collections/Entities/Mathematics`)* |
| **3** | `Assets/_Stratocraft/Physics/Stratocraft.Physics.asmdef` | 61 | 44.065 | %13,29 | `Core`, `Voxel` |
| **4** | `Assets/_Stratocraft/Inventory/Stratocraft.Inventory.asmdef` | 21 | 18.699 | %5,64 | `Core`, `Rendering`, `Voxel` |
| **5** | `Assets/_Stratocraft/WorldGen/Stratocraft.WorldGen.asmdef` | 12 | 16.604 | %5,01 | `Core`, `Voxel`, `Physics` |
| **6** | `Assets/_Stratocraft/Voxel/Stratocraft.Voxel.asmdef` | 21 | 15.437 | %4,66 | `Core` |
| **7** | `Assets/_Stratocraft/Networking/Stratocraft.Networking.asmdef` | 27 | 11.186 | %3,37 | `Core`, `Voxel` (+ `Unity.NetCode`) |
| **8** | `Assets/_Stratocraft/UI/Stratocraft.UI.asmdef` | 21 | 9.880 | %2,98 | `Core`, `Networking`, `WorldGen` (+ `Unity.InputSystem`) |
| **9** | `Assets/_Stratocraft/CreaturesAI/Stratocraft.CreaturesAI.asmdef` | 14 | 4.448 | %1,34 | `Core`, `Voxel`, `Physics`, `WorldGen` |
| **10** | `Assets/_Stratocraft/Editor/Stratocraft.Editor.asmdef` | 4 | 2.361 | %0,71 | `Core`, `Rendering`, `Voxel`, `Physics`, `WorldGen`, `Character`, `Inventory`, `CreaturesAI` |
| **11** | `Assets/_Stratocraft/Rendering/Stratocraft.Rendering.asmdef` | 2 | 1.117 | %0,34 | `Core` (+ URP) |
| **T1** | `Assets/Tests/EditMode/Stratocraft.Tests.EditMode.asmdef` | 22 | 17.680 | — | Tüm runtime assembly'ler (`UI` hariç) + NUnit |
| **T2** | `Assets/Tests/PlayMode/Stratocraft.Tests.PlayMode.asmdef` | 2 | 398 | — | Tüm runtime assembly'ler (`UI` hariç) + NUnit |

### 1.2 Mevcut Bağımlılık Ağı (Tanrı Assembly Darboğazı)

```mermaid
flowchart TD
    CHAR["Stratocraft.Character (71 dosya, 159.785 satir - %48,19)"]
    UI["Stratocraft.UI (21 dosya, 9.880 satir)"]
    NET["Stratocraft.Networking (27 dosya, 11.186 satir)"]
    AI["Stratocraft.CreaturesAI (14 dosya, 4.448 satir)"]
    INV["Stratocraft.Inventory (21 dosya, 18.699 satir)"]
    WG["Stratocraft.WorldGen (12 dosya, 16.604 satir)"]
    PHY["Stratocraft.Physics (61 dosya, 44.065 satir)"]
    VOX["Stratocraft.Voxel (21 dosya, 15.437 satir)"]
    REND["Stratocraft.Rendering (2 dosya, 1.117 satir)"]
    CORE["Stratocraft.Core (52 dosya, 47.988 satir)"]

    CHAR --> UI
    CHAR --> NET
    CHAR --> AI
    CHAR --> INV
    CHAR --> WG
    CHAR --> PHY
    CHAR --> VOX
    CHAR --> REND
    CHAR --> CORE

    UI --> NET
    UI --> WG
    UI --> CORE
    AI --> WG
    AI --> PHY
    AI --> VOX
    AI --> CORE
    WG --> PHY
    WG --> VOX
    WG --> CORE
    INV --> REND
    INV --> VOX
    INV --> CORE
    PHY --> VOX
    PHY --> CORE
    NET --> VOX
    NET --> CORE
    VOX --> CORE
    REND --> CORE
```

**Kök Mimari Sorun:** `InventoryItemKind` enum'ı bile `Stratocraft.Character` içindeki bir UI dosyasında (`Stage1VisualHotbarAndInventoryUi.cs:20-202`) tanımlı olduğu için `Core`, `Inventory`, `Physics` ve `UI` katmanları bu enum'a referans verememekte; bunun yerine `ushort`/`int` sabit kopyaları (`CanonicalInventoryItemIds`, `ItemVisualCatalogRegistry`) elle senkron tutulmaya çalışılmaktadır.

---

## 2. En Büyük 10 `.cs` Dosyası (+ Partial Birleşimleri)

| Sıra | Dosya Yolu | Satır | Partial / Birleşik Sınıf Boyutu | Başlıca Sorumluluk Yığılması |
| :---: | :--- | :---: | :---: | :--- |
| **1** | `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` | **24.049** | 24.049 | Girdi, kamera, kazı, inşa, istasyon, `[F2]` test, `[B]`/`[Tab]`/`[F4]` köprü, HUD, telemetri — her şey |
| **2** | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` | **19.287** | **22.971** (`+ .UniversalPhysics.cs` `3.684`) | Yapı spawn, temel kazısı, zemin raycast, çökme, kırılma, moloz, enkaz, shader/mesh |
| **3** | `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs` | **10.996** | 10.996 | `ClampKiln`, `BrickMold`, `BrickDryingRack`, `PalletSled`, vinç, tüm şantiye istasyonları + HUD rozetleri |
| **4** | `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs` | **8.490** | 8.490 | `InventoryItemKind` tanımı + 33 `switch` + IMGUI hotbar/çanta/`[F4]+[Tab]` + prosedürel ikon çizici |
| **5** | `Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs` | **8.370** | 8.370 | Betonarme temel/perde/kolon/kiriş/döşeme/ayrık tuğla plan üreticisi |
| **6** | `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs` | **6.854** | 6.854 | 4 paralel taşıma deposu, `[Q]`/`[X]`/`[G]` bırakma, `[E]` `3.2 m` pickup fallback, kucak 3B görselleri |
| **7** | `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` | **6.778** | **9.668** (`+ .ParametricArchitect.cs` `2.890`) | Ev planlayıcı, parametrik mimar, `PlanElementKind -> BlueprintPieceKind` kayıplı çeviri |
| **8** | `Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs` | **6.584** | 6.584 | İç mekan mobilya, kapı/pencere, aydınlatma, etkileşim |
| **9** | `Assets/_Stratocraft/Character/Stage1CreatureSimulationBridge.cs` | **5.708** | 5.708 | Yaratık simülasyon köprüsü ve görsel senkronizasyon |
| **10** | `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs` | **5.475** | 5.475 | **`DEC-05` DONDURULMUŞ AKISKAN DOSYASI (`0 diff` zorunlu)** |

---

## 3. `InventoryItemKind` Dağılımı, `switch`/`default:` Tuzağı ve Katalog Kopukluğu

- **Enum Tanımı:** `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs:20-202` (`public enum InventoryItemKind : byte`) — **`174` üye** (`Empty = 0` + `1..173` kesintisiz **`173` eşya**, `WeaponSword = 1` .. `CopperWireSpool = 173`).
- **Gölge (Shadow) Kopyalar:** Alt katmanlar `Stratocraft.Character`'a erişemediği için:
  - `Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs:140-315` (`CanonicalInventoryItemIds`) elle `1..173` sabitleri tanımlar.
  - `Assets/_Stratocraft/Core/Inventory/ItemVisualCatalogRegistry.cs:102-749` ikinci bir `1..173` tablosu tutar.
- **`switch` / Sessiz `default:` Yayılımı:**
  - `InventoryItemKind` toplam **`25` dosyada** referanslanır.
  - `InventoryItemKind.` içeren **`85` adet `switch` bloğu** (`15` dosyada) vardır; bunların **`78` tanesi (`%91,8`)** sessiz yutucu `default:` / `_ =>` dalı içerir:
    - `Stage1VisualHotbarAndInventoryUi.cs`: `33` switch / `31` default
    - `Stage1InteractivePlayController.cs`: `16` switch / `15` default
    - `Stage1HolsterAndBackpackController.cs`: `6` switch / `6` default
    - `Stage1TimberPlacementPreviewController.cs`: `6` switch / `5` default
    - `Stage1TimberSiteRigController.cs`: `4` switch / `3` default
    - `Stage1CampfireAndCookingController.cs`: `4` switch / `4` default
    - `Stage1WheelbarrowController.cs`: `4` switch / `4` default
- **`ItemVisualCatalogRegistry` Kopukluğu:** "Tek gerçek kaynak" olarak yazılmasına rağmen dışarıda yalnızca **`3` dosyada** kullanılır (`Stage1HolsterAndBackpackController.cs` [9 ref], `Stage1MatterCrystalAndMiningController.cs` [3 ref], `PhysicalItemMeshFactory.cs` [3 ref]). `Stage1VisualHotbarAndInventoryUi.cs` içinde **`0` kez** çağrılır.
- **UI Switch Kapsam Eksikleri (`Stage1VisualHotbarAndInventoryUi.cs`):**
  - `GetShortSlotBadgeLabel` (`L4057-4264`): `173/173` + `_ =>`
  - `GetSlotDisplayName` (`L4872-5174`): `173/173` + `_ =>`
  - `BuildProceduralItemIcon` (`L5795-5981`): `174/174`, ancak `L5926-5978` arasındaki `32` istasyon/makine eşyası ortak `DrawSlidingFormworkIcon` veya tek renk `DrawMachineryAccentIcon` paylaşır.
  - `GetSlotUsageHint` (`L5177-5321`): **`126/173`** (`47` eşya eksik — generic fallback'e düşer).
  - `GetBannerSlotTitle` (`L4781-4836`): **`41/173`** (`132` eşya eksik).
  - `GetShortBannerUsageHint` (`L4838-4867`): **`35/173`** (`138` eşya eksik).
  - `MapSlotToCraftToken` (`L2021-2081`): **`36/173`**.
  - `[F4]+[Tab]` `CreativeArchitectureAndInteriors` (`L8002-8205`): elle bakılan statik tuple dizisi.

---

## 4. 4 Paralel "Elimde Ne Var?" Sistemi ve Veri Kaybı Zincirleri

"Oyuncunun elinde şu an ne var?" sorusu **`9` dosyada `287` erişim** ile 4 ayrı paralel durum deposundan okunmaya çalışılır:

1. **`_physicalCarry` (`PhysicalCarryState`):** `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:79-81` (`Assets/_Stratocraft/Inventory/Systems/PhysicalCarryState.cs`)
2. **`CarriedShoulderKind` (`ShoulderTimberKind` + `ShoulderPlankCount` + `ShoulderLogExactLengthM`):** `Stage1HolsterAndBackpackController.cs:28-34, 66-71, 127-169, 1169`
3. **`BrickHodPayload` (`BrickHodPayloadKind` + `BrickHodCount` + `BrickHodMaterialId`):** `Stage1HolsterAndBackpackController.cs:40-46, 74-76, 1191`
4. **`HotbarSlots` + `SelectedHotbarIndex` + `ActiveHolsterSlot`:** `Stage1VisualHotbarAndInventoryUi.cs:385` + `Stage1HolsterAndBackpackController.cs:1970, 2320-2560`

Bu 4 depo `IsCarryingRoundLog`, `IsCarryingBrickHod`, `IsAnyPhysicalCarryActive`, `CanSwitchHotbar` (`Stage1HolsterAndBackpackController.cs:83-99`) gibi yamalı `||` / `&&` özellikleriyle tutarlı tutulmaya çalışılır ve iki ciddi **kalıcı veri kaybı** üretir:

### 4.1 Veri Kaybı #1 — `BrickHod` İçinde `AdobeBrick -> FiredBrick` Dönüşümü
1. `TryMapCanonicalItemIdToBrickHodPayload` (`Stage1HolsterAndBackpackController.cs:219-235`): Hem `FiredBrick (74)` hem `AdobeBrick (67)` için aynı `BrickHodPayloadKind.Bricks` (`L223-225`) döner.
2. `MapBrickHodPayloadToCanonicalItemId` (`L208-214`): `BrickHodPayloadKind.Bricks => CanonicalInventoryItemIds.FiredBrick (74)` döner.
3. `TryLoadBrickHod` (`L750-759`): `_physicalCarry` içine `itemId = FiredBrick (74), subId = 0` yazar; `L239` görünen adını `"Pişmiş Tuğla"` yapar; `L5546` daima `MaterialIdCatalog.FiredClayBrick` çizer.
4. `TryWithdrawFromBrickHod` (`L766-787`) veya `[G]` acil bırakmada çiğ kerpiç (`AdobeBrick`) **kalıcı olarak pişmiş tuğlaya (`FiredBrick`) dönüşmüş olur**.

### 4.2 Veri Kaybı #2 — `BrickMold` / `CarryKind.MoldCrate` / `StrawShippingCrate` Çakışması ve Eşya Silinmesi
1. **Kalıp Silinmesi:** `BrickMold` `[K]` ile alındığında (`Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs:6040-6047`) `CarryKind.MoldCrate` içine **`itemKindId: 0`**, `subId: (ushort)mk` yazılır. Oyuncu `[Q]` (`Stage1HolsterAndBackpackController.cs:1906-1911`) veya `[X]` (`L4595`) bastığında `DropCentralizedPhysicalCarryToWorld` (`L1798-1809`) önce `EmergencyDropPhysicalCarry` (`L1806`) ile eli sıfırlar; ardından `SpawnPhysicalCarryDropBatchInternal` (`L1836`: `if (item.Entry.ItemKindId == 0 || item.Entry.Count == 0) continue;`) `ItemKindId == 0` olduğu için hiçbir şey spawn etmez ve **ahşap kalıp dünyadan kalıcı olarak silinir**.
2. **`StrawShippingCrate (134)` -> Yanlış `BrickMold1` Dönüşümü:** `PhysicalCarryState.cs:1065` `StrawShippingCrate (134) => CarryKind.MoldCrate` eşler (`InventoryWeightAndEncumbranceSystem.cs:1108` yerde `BrickHodCarrierItem` çizer; kucakta `Stage1HolsterAndBackpackController.cs:5640-5648` tuğla kalıbı çerçevesi çizer). Kucakta `StrawShippingCrate` varken `[G]` basılırsa `Stage1InteractivePlayController.cs:23577-23597` `CarryKind.MoldCrate` yakalayıp `ItemKindId == 134`'ü yok sayarak yere **`BrickMold1` istasyonu** kurar (`TryPlaceBrickMoldVisual` başarısız olursa `L23584` eli çoktan boşalttığı için kasa yine silinir). Ayrıca `StrawShippingCrate` (`Stage1InteractivePlayController.cs:17041-17045, 23696-23710`) gerçek eşya tutan bir konteyner değil, envanterde varlığı sorgulanan boş bir bayraktır.

---

## 5. `PlanElementKind (21) -> BlueprintPieceKind (6) -> RigidTimberPieceKind (19)` Üçlü Kayıplı Çeviri Zinciri

| Aşama | Enum & Konum | Üye Sayısı | Bilgi Kaybı / Hata Kanıtı (`dosya:satır`) |
| :--- | :--- | :---: | :--- |
| **1. Plan Üretimi** | `PlanElementKind` (`Assets/_Stratocraft/Core/Construction/IBuildingSchoolPlanEmitter.cs:7-29`) | **21** (`Post=0..SteelXBrace=20`) | Tüm 9 ekolün gerçek yapı elemanı kimliği burada tamdır. |
| **2. Darboğaz (21 -> 6)** | `BlueprintPieceKind` (`Assets/_Stratocraft/Physics/RigidTimber/TimberBlueprintStructuralAnalyzer.cs:11-19`) | **6** (`Post, WallLog, FloorBeam, FloorDeck, RoofSlope, RidgeOrTieBeam`) | `Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:768-793` (`MapPlanElementKind`, ayrıca `Stage1TimberBlueprintPlannerController.cs:2451` ve `.ParametricArchitect.cs:582`): 5 farklı düşey eleman (`Post, MasonryPier, ConcreteColumn, SteelHColumn, ShoringProp`) -> `Post`; `WallLog, MasonryWallBlock, FormworkPanel, RebarCage, default` -> `WallLog`; `FloorPlank, VerticalLadderHatch, ConcreteFoundationSlab, ConcreteSlabDeck` -> `FloorDeck`; `RidgeOrTieBeam, ArchVoussoirStone, ArchKeystone` -> `RidgeOrTieBeam`. |
| **3. Yanlış Tahmin (6 -> 19)** | `RigidTimberPieceKind` (`Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs:31-52`) | **19** (`Log=0..LadderRungFrame=18`) | `TimberBlueprintStructuralAnalyzer.cs:246, 809-839` (`MapToRigidKind`): Betonarmede `Post` her zaman `ConcreteElement` olur (`SteelHBeam` ve geçici `ShoringProp` silinir); `WallLog` -> `MasonryBlock` (`FormworkPanel` ve `RebarCage` tuğla duvar sanılır); **`L829-831` yüzünden üst katlardaki (`!nd.IsGrounded`) tüm `ConcreteSlabDeck` döşeme plakları `RigidTimberPieceKind.SteelDeck` olarak analiz edilir!** Kâgirde `ArchVoussoirStone`/`ArchKeystone` `L835-837`'de ahşap `TieBeam/RidgeBeam` olur. |
| **4. Ters Çeviri (19 -> 6)** | `MapRigidKindToBlueprintKind` (`Stage1RigidTimberBridge.cs:44-56`) | **19 -> 6** | `WorldPieceAnchored` (`L61`) ve `WorldPieceDemolished` (`L72`) tarafından çağrılır; **`19` üyenin `10` tanesi** (`ConcreteElement, MasonryBlock, SteelHBeam, SteelDeck, FormworkPanel, ShoringProp, RebarCage, ArchVoussoir, ArchKeystone, LadderRungFrame`) hiç listelenmez ve tamamı `_ => BlueprintPieceKind.WallLog` dalına düşer. |

---

## 6. Çift Ayar Deposu (`Stage1GameSettings` / `PlayerPrefs` vs `UserSettingsConfig` / JSON)

- **Doğrudan `PlayerPrefs.*` Çağrısı:** Toplam **`74` adet** (`2` dosyada):
  - **`71` çağrı:** `Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs` (`EnsureLoaded` `L197-247`, `SaveToPrefs` `L256-299` vb.) -> `Stage1GameSettings` statik sınıfı (**`14` dosyada `405` erişim**).
  - **`3` çağrı:** `Assets/_Stratocraft/UI/Toolkit/StratocraftMainMenuHost.cs` (`SC_PromptMode` / `SC_PromptCatMask` senkron yaması).
- **Paralel JSON Deposu:** `Assets/_Stratocraft/UI/Config/UserSettingsConfig.cs` (**`8` dosyada `33` erişim**, UI Toolkit ana menü/ayar ekranları).
- **Kısmi Senkron Yaması:** İki depo yalnızca `GameplayAndHudSettings.OnPromptSettingsLiveChanged = SyncFromPromptConfig` (`Stage1EscapeMenuAndSettingsController.cs:195`) ve `StratocraftMainMenuAndNetBridge.cs` üzerinden kısmi olarak köprülenmiştir; ses, FOV, fare hassasiyeti, tuş atamaları ve performans bayrakları çift kaynaklıdır.

---

## 7. Dağınık Girdi (`Input.GetKeyDown`) ve Harici Raycast Haritası

- **Girdi Dağılımı:**
  - `Input.GetKeyDown`: **`18` dosyada `135` çağrı** (`Stage1InteractivePlayController.cs`: `49`, `Stage1HolsterAndBackpackController.cs`: `22`, `Stage1TimberPlacementPreviewController.cs`: `12`, `Stage1TimberBlueprintPlannerController.cs`: `11`, `Stage1SurvivalRecipeBookUi.cs`: `10`, `Stage1StoneKnappingController.cs`: `7`, `Stage1EscapeMenuAndSettingsController.cs`: `5`, `Stage1MatterCrystalAndMiningController.cs`: `4`, diğer 10 dosya: `15`).
  - `Input.GetKey`: **`20` dosyada `85` çağrı**; `Input.GetKeyUp`: **`4`**; `Input.GetMouseButton*`: **`113`**.
  - **`E / Q / K / G / X` Çakışması:** **`15` farklı dosyada `78` kontrol noktası** (`Stage1EscapeMenuAndSettingsController.cs`: `30`, `Stage1HolsterAndBackpackController.cs`: `10`, `Stage1InteractivePlayController.cs`: `8`, `StratocraftDualInput.cs`: `8`, `StratocraftMainMenuAndNetBridge.cs`: `5`, `Stage1TimberBlueprintPlannerController.cs`: `3`, `Stage1TimberPlacementPreviewController.cs`: `3` vb.) — her karede birden fazla controller aynı tuşu `consumedEarlyInteract` gibi kırılgan yerel bayraklarla yarıştırır.
- **Raycast Dağılımı:** `SingleCrosshairRaycaster.cs` (`3` çağrı) dışında **`13` dosyada `28` doğrudan `Physics.Raycast* / SphereCast* / Overlap* / Check*` çağrısı** (`Stage1HolsterAndBackpackController.cs`: `4`, `Stage1ArticulatedRigAnimator.cs`: `4`, `Stage1TimberSiteRigController.cs`: `3`, `Stage1LogArchCartController.cs`: `3`, `Stage1InteractivePlayController.cs`: `2` vb.).

---

## 8. 7 Canlı Bug'ın Tam Debug ve Çağrı Akışı Kanıtları

### Bug #1 — `ClampKiln` HUD Rozeti != Gerçek `[E]` Aksiyonu (`Prompt != Action`)

```mermaid
sequenceDiagram
    participant HUD as "Stage1InteractivePlayController (L13278)"
    participant Badges as "TryPopulateAimedU4SiteRigBadges (L6582-6705)"
    participant Input as "Stage1InteractivePlayController (L6613)"
    participant Act as "TryHandleInteractU4SiteRig (L7173-7530)"

    HUD->>Badges: "ClampKiln (kind == 3, L6651-6704)"
    Note over Badges: "L6673/L6689: Yalnizca CarryKind.GreenBrickStack bakar, Moisture01 OKUMAZ!"
    Badges-->>HUD: "Rozet: [E] ISLAK >%8 (isBlocked: true) + [Shift+E] Zorla Islak"
    Input->>Act: "Oyuncu [E] basar (L7322-7530)"
    Note over Act: "L7407-7452: entry.Moisture01 okur (<= 0.08f) -> KURU kabul eder!"
    Act-->>Input: "Tuglayi kurutulmus olarak firina yukler (HUD ile %100 celiski)"
```

- **Kanıtlanan 3 Ayrışma (`Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs`):**
  1. **Kuru Tuğlaya Yanlış Islak Kilidi:** Kurutma rafından kuru (`<= %8` nem) alınan tuğlalar `L7288`'de `CarryKind.GreenBrickStack` olarak ele verilir. `TryPopulateAimedU4SiteRigBadges` (`L6673`, `L6689`) `Moisture01` kontrolü yapmadan sadece `CarryKind.GreenBrickStack` gördüğü için `%100` kuru tuğlada bile `[E] ISLAK >%8 (isBlocked: true)` + `[Shift+E] Zorla Islak` gösterir; oysa `TryHandleInteractU4SiteRig` (`L7407-7452`) `entry.Moisture01` değerini okuyup normal kuru yükleme yapar.
  2. **Çelişkili Çift `[E]` Rozeti:** `TotalLoadedBricks <= 0` ve el boşken `L6680-6681` aynı anda hem `[E] Tuğla/Yakıt` hem `[E] Tuğla Yok (isBlocked: true)` üretir; eldeki aktif hotbar öğesine (`SplitFirewood`, `ClayLump`, `FlintStone`) hiç bakmaz.
  3. **Kör `[E] Yükle/Yak` Etiketi:** `TotalLoadedBricks > 0 && !k.MudSealed` durumunda `L6702` sabit `[E] Yükle/Yak` basar; oysa gerçek aksiyon eldeki hotbar öğesine göre tamamen farklı 3 dal çalıştırır (`L7463` odun/kömür -> yakıt ekle, `L7481` kil/kerpiç -> çamur sıva kapat, `L7509` aksi halde ateşleme eksiği hatası).

### Bug #2 — `QuicklimePowder` (ID `70`): Ağırlık, Kova, `isBucket` Eksiği ve Kucakta Kırmızı Pişmiş Tuğla

| Akış Adımı | Dosya:Satır | Atanan Değer / Davranış | Çelişki |
| :--- | :--- | :--- | :--- |
| **1. Ağırlık & Tier** | `Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs:883` | `Reg(70, "QuicklimePowder", 25.00f, CarryTier.ExternalWorldOnly, ...)` | 25 kg `ExternalWorldOnly` (toz ürün cebe giremez). |
| **2. Yerdeki Görsel** | `InventoryWeightAndEncumbranceSystem.cs:1049` & `ItemVisualCatalogRegistry.cs:625` | `PhysicalItemArchetype.LimePasteBucket` / `ArchLimePasteBucket` | Yerde ahşap kireç kovası çizilir. |
| **3. CarryKind Eşleme** | `Assets/_Stratocraft/Inventory/Systems/PhysicalCarryState.cs:1061` | `QuicklimePowder => CarryKind.CementSack` | Yerde kova iken carry türü çuval eşlenir. |
| **4. Yerden Alma (`[E]`)** | `Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs:2735-2742, 2755, 2818-2830` | `isBucket` listesinde `QuicklimePowder` (ve `SlakedLimePaste`) **YOKTUR**. | `isBucket` dalını (`L2755`) atlayıp `L2818-2830` generic `CarryKind.BrickStack` / `TryPickupPhysicalBulkOrObject` dalına düşer. |
| **5. Kucakta 3B Görsel** | `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:5710-5718, 5763-5781` | `ResolvePhysicalCarryVisualMaterial` içinde `QuicklimePowder (70)` dalı yoktur -> **`L5780: return MaterialIdCatalog.FiredClayBrick;`** | Oyuncunun kucak görseli **kırmızı pişmiş tuğla bloğuna** dönüşür! |

### Bug #3 — Bakmadan `[E]` ile Arkadaki Eşyayı Alma (`DEC-01` İhlali)

- **Dosya:Satır:** `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:4688-4708`.
- **Akış:** `[E] ÖNCELİK 1` içinde önce `TryPickupAimedDroppedWorldItemInstant` (`L4688`) çağrılır. Crosshair eşyaya bakmadığı için `false` dönünce kod **`L4693-4708`** fallback döngüsüne düşer: `_droppedWorldItems` listesini **sıfır raycast ve sıfır bakış açısı (`Dot`) kontrolüyle** yalnızca `Vector3.Distance(playerTransform.position, ...)` <= `bestDist = 3.2f` koşuluyla tarar ve oyuncunun tam arkasındaki `[Q]` eşyasını bile envantere çeker.

### Bug #4 — `[B]` 6 İstasyonun Sihirli Direkt Spawn Yolu + `[B]`/`[Tab]` Arama Kutusu Eksikliği

- **Direkt Spawn Zinciri:**
  - `Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs` içindeki 6 istasyon kartı `OnBuildArchitecturalStationAction` çağırır: `MasonryKiln` (`L1025`), `GlassPotFurnace` (`L1046`), `MasonsChiselTable` (`L1087`), `SteelRebarBench` (`L1108`), `ConcreteMixingTrough` (`L1234`), `MortarSlakingTrough` (`L1239`).
  - `Stage1InteractivePlayController.cs:13927` bu aksiyonu `HandleBuildArchitecturalStation` (`L15662-15703`) metoduna bağlar; burada hayalet önizleme veya malzeme inşa şablonu açılmadan `placePos` hesaplanıp doğrudan `_timberSiteRigCtrl.TryBuildArchitecturalStation(...)` (`L15693`) ile anında spawn edilir.
  - Benzer şekilde `Stage1InteractivePlayController.cs:13930-13953` `CarpentryAssemblyBench`, `BlacksmithWeldingBench`, `BrickMold4`, `BrickDryingRack` ve `PalletSled` için de aynı direkt spawn lambdalarını bağlar.
- **Arama Kutusu Eksikliği:**
  - `Stage1SurvivalRecipeBookUi.cs:717` (`GUI.TextField` `_searchQuery`) yalnızca `HubTabIndex == 3` (`else` dalı, Rehber Kitabı sekmesi `L690-755`) içinde çizilir; inşa/istasyon sekmelerinde (`HubTabIndex == 0, 1, 2, 4`, `L672-689`) **arama kutusu yoktur**.
  - `Stage1VisualHotbarAndInventoryUi.cs` (`8.490` satır) genelinde **`0` adet `TextField`** vardır; `[Tab]` ve `[F4]+[Tab]` kataloğunda `173+` eşya arasında arama/filtreleme yapılamaz.

### Bug #5a — Ayrık Betonarme Tuğlalarının Düz Kutu Görünmesi + Shader `(p.x + p.z)` 45° Şerit Artefaktı

- **Emitter Katmanı (Doğru):** `Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs:33-34, 1654-1700, 1724-1760` (`CourseHeightM = 0.225f`, `MaxBrickBlockLengthM = 0.45f`, `FillRunningBondCuts`) her tuğlayı ayrık `PlanElementKind.MasonryWallBlock` olarak üretir.
- **Mesh/Geometri Katmanı (Kayıplı):** `Stage1RigidTimberBridge.UniversalPhysics.cs:3019, 3278` bu elemanları `AddBoxPieceInternal` (`Stage1RigidTimberBridge.cs:11399-11446`, `_pieceGeometryShapeKind[idx] = 1` `L11422`) ile derz girintisi/pahı olmayan tam `safeHe * 2f` düz prizmalar halinde ekler; komşu kutular sıfır boşlukla birleşerek tek düz blok görünümü verir.
- **Shader Katmanı (Uyumsuz + Diyagonal Hata):** `Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl:379-396`:
  - `courseRate = 4.0` (`0.25 m` kurs yüksekliği) — fiziksel `0.225 m` kurs ile çakışır.
  - **`L393: float vertCoord = (p.x + p.z) * blockRateXZ + stagger;`** — `(p.x + p.z)` toplamı yatay üst/alt yüzeylerde ve açılı duvarlarda **45° diyagonal şerit artefaktı** üretir.

### Bug #5b — `SpawnStagedSchoolHouseFromEmits` vs `SpawnIncrementalSchoolEmitPiece` Temel Kazısı Farkı

- **Toplu / Test Yolu (`Kazı VAR`):** `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs:2847-2920` (`SpawnStagedSchoolHouseFromEmits`, özellikle `L2871-2918`) `ConcreteFoundationSlab` sınırlarını (`±0.35 m`) çıkarır ve `buildingBaseY - FoundationPitDepthM` (`-1.60 m`) derinliğe kadar `vox[...] = 0u` ile otomatik temel çukuru açar.
- **Canlı Oyuncu Kademeli İnşa Yolu (`Kazı YOK`):** `Stage1RigidTimberBridge.UniversalPhysics.cs:3216-3357` (`SpawnIncrementalSchoolEmitPiece`, çağrı: `Stage1InteractivePlayController.cs:19673`) içinde **sıfır voxel kazı kodu** vardır; canlı oyunda kurulan `-1.60..-1.10 m` radye temel ve `1.10 m` perde duvar kazılmamış toprağın içine gömülü doğar.

### Bug #6 — Betonarme Temel ve Kolon Yıkımında Havada Asılı Kalma (4 Zincirleme Hata)

```mermaid
flowchart TD
    VCHG["OnTerrainVoxelChanged (RigidTimberBridge.cs:10567-10644)"]
    UNDER["IsGroundedNonPostPieceUndermined (L5404-5479)"]
    RAY["TryRaycastRenderedTerrainY (LogArchCartController.cs:1299-1325)"]
    STALE["Bayat MeshCollider: Async bake bitmedigi icin eski zemin doner"]
    RADYE["Radye Plak (he.y <= minHoriz*0.45f): Voxel dizisini HIC okumaz, Flags&2 kalir"]
    SHIELD["HasStaticAnchoredConcreteSlabUnder (L5368-5392): true doner -> kolon/perde sabit kalir"]
    STEM["TimberStaticEquilibriumSolver.cs:1283-1284: 1.10m perde isGroundedSlab=false -> L1312 kendi merkezini destek ekler"]
    BYPASS["TimberStaticEquilibriumSolver.cs:1322: supportCount >= 1 sarti -> supportCount == 0 iken devrilme ATLANIR"]
    FLOAT["SONUC: Alt kazilsa veya kolonlar kirilsa bile bina havada asili kalir"]

    VCHG --> UNDER
    UNDER --> RAY
    RAY --> STALE
    STALE --> RADYE
    RADYE --> SHIELD
    SHIELD --> FLOAT
    STEM --> FLOAT
    BYPASS --> FLOAT
```

1. **Bayat `MeshCollider` Raycast'i:** `OnTerrainVoxelChanged` (`Stage1RigidTimberBridge.cs:10567-10644`) aynı karede `IsGroundedNonPostPieceUndermined` (`L5404-5479`) -> `_soilSampler.SampleSurfaceHeightY` (`L5415-5419`) -> `Stage1LogArchCartController.TryRaycastRenderedTerrainY` (`Stage1RigidTimberBridge.cs:3378` -> `Stage1LogArchCartController.cs:1299-1325`) çağırır. `TryRaycastRenderedTerrainY` `VoxelTerrain` `MeshCollider`'ına `Physics.RaycastNonAlloc` (`L1311, L1317`) atar; async chunk mesh bake bitmediği için silinmiş voxel hâlâ dolu görünür.
2. **Radye Plağın Voxel Okumaması & `HasStaticAnchoredConcreteSlabUnder` Kalkanı:** `IsGroundedNonPostPieceUndermined` (`L5439-5475`) doğrudan `_soilSampler.TrySampleSolidMaterialAt` çağrısını yalnızca dikey kolonlar (`worldHe.y >= Max(x,z)*1.4f`, `L5441`) ve `IsStemWallOrCoreOrGroundedMasonry` (`he.y > minHoriz * 0.45f`, `L5396-5402, L5452`) için yapar. Yassı radye plak (`he.y <= minHoriz * 0.45f`) voxel dizisini hiç okumayıp `StaticAnchored` (`Flags & 2`) kalır; ardından `HasStaticAnchoredConcreteSlabUnder` (`L5368-5392`, çağrılar `L5443, L5463`) `true` döndüğü için kolon ve perdeler de sonsuza dek sabit kalır.
3. **`1.10 m` Çevre Perde `isGroundedSlab = false` Hatası:** `Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs:1283-1284` `bool isGroundedSlab = p.Kind == RigidTimberPieceKind.ConcreteElement && pWHeGround.Y <= MathF.Min(pWHeGround.X, pWHeGround.Z) * 0.45f;` hesaplar. `1.10 m` yüksekliğindeki (`pWHeGround.Y = 0.55 m`, kalınlık `0.28 m -> Min = 0.14 m`) çevre perdesinde `0.55 <= 0.063` **`false`** çıkar; üst kolonlar kırıldığında `L1312` (`else`) kolu kendi merkezini doğrudan `supportPts` konveks zarfına ekler.
4. **`supportCount == 0` Devrilme Bypass'ı:** Üst kolonlar kırılıp radye plak üstünde canlı düşey bağ kalmadığında `supportCount == 0` olur. Hemen ardından **`TimberStaticEquilibriumSolver.cs:1322`** satırı `if (visitedCount >= 10 && (maxY - minY) >= 2.0f && supportCount >= 1 && totalMass > 1.0)` koşulunda `supportCount >= 1` aradığı için **sıfır destekli kütlede tüm devrilme/çökme bloğunu atlar** ve bina havada asılı kalır.

---

## 9. Kör Telemetri (`telemetry_logs.db`), `verify-delivery.ps1` ve Test Sözleşme Eksikleri

- **Kör Telemetri (`telemetry_logs.db`):** `Assets/_Stratocraft/Core/Logging/SqliteTelemetryLogger.cs:20-185` (`IGameLogService`: `NetworkAction`, `FunctionError`, `SimulationPipeline`) oyun döngüsünde `Stage1InteractivePlayController.cs:1310, 2938-3041, 12332` içinde yalnızca `256` karede bir `Update` süresi ölçer; kod tabanının geri kalanında sadece `RegionFileStore.cs:236`, `MatterCrystalVacuumSystem.cs:207,221,233` ve `RigidTimberPhysicsTraceRecorder.cs:53` bağlıdır. **Hiçbir `[E]/[Shift+E]/[K]/[G]/[X]/[Q]` etkileşimi, HUD rozet kararı, fiziksel taşıma değişimi veya istasyon FSM geçişi loglanmaz.**
- **`Tools/DevGuards/verify-delivery.ps1` (`L1-91`) Sınırları:** Yalnızca 6 dondurulmuş akışkan dosyasında `0 diff` (`DEC-05`), `Assets/Screenshots` yokluğu ve `git diff` içinde `6` metin regex'i (sabit mutlak yerel/kullanıcı yolu, `[Ignore`, `Assert.IsTrue(true)`, `Assert.Pass`, `// nolint`, `Camera.main`) kontrol eder. **`.asmdef` katman/bağımlılık kontrolü = `0`, dosya satır tavanı (Ratchet) = `0`, enum/katalog tamlık kontrolü = `0`.**
- **`Enum.GetValues` Sözleşme Testi Eksikliği:** Toplam **`96` test dosyasının** (`Assets/Tests/` altındaki `24` dosyada **`0` adet**; `Tests/StandaloneCoreTests/` altındaki `72` dosyada yalnızca **`1` adet**: `Tests/StandaloneCoreTests/FreeBuildAndRadialWheelTests.cs:371` `Enum.GetValues<GableClosureMethod>()`) hiçbirinde `InventoryItemKind`, `PlanElementKind`, `BlueprintPieceKind`, `RigidTimberPieceKind` veya `ArchitecturalStationType` üzerinde `Enum.GetValues` tamlık/sözleşme testi yoktur.
