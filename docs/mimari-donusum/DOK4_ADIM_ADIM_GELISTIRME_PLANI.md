# DOK4 — Adım Adım Geliştirme Planı (Faz 0 -> Faz 5 Teknik Uygulama ve Doğrulama Şartnamesi)

> **Belge Seti (4'lü Mimari Dönüşüm Standardı):**
> - **DOK1:** [Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **DOK2:** [Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3:** [Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4 (Bu Belge):** [Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Hedef `.asmdef` Bağımlılık DAG Diyagramı ve Konfigürasyonu

[DOK1 §3](./DOK1_HEDEF_VE_GEREKSINIMLER.md) gereksinimleri, [DOK2 §1](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) mevcut bağımlılık haritası ve [DOK3 §2](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) Unity 6 `.asmdef` kurallarına göre oluşturulan döngüsüz (DAG) hedef mimari aşağıdadır:

```mermaid
flowchart TD
    EDIT["Stratocraft.Editor (Editor Only - SceneBuilder & Asset Tools)"]
    PRES["Stratocraft.Presentation (Ince Kompozisyon Koku, View, HUD, Bridges)"]
    UI["Stratocraft.UI (Ana Menu, UnifiedSettingsStore JSON, CatalogSearchFilter, ModalInputAndCursorStack)"]
    INT["Stratocraft.Interaction (InteractionRouter, SingleCrosshairRaycaster, StratocraftDualInput)"]
    STA["Stratocraft.Stations (Acik Istasyon FSM, StationBlueprintService)"]
    CON["Stratocraft.Construction (HouseConstructionPipeline, Excavation, VoxelGroundQuery)"]
    INV["Stratocraft.Inventory (Mevcut 21 Dosya: Backpack, ClothMat, MatterCrystal, Recipes)"]
    ITM["Stratocraft.Items (MasterItemRegistry, PhysicalCarryState, DEC-02)"]
    AI["Stratocraft.CreaturesAI"]
    WG["Stratocraft.WorldGen"]
    NET["Stratocraft.Networking"]
    PHY["Stratocraft.Physics (DEC-05 Korumali Fluid + EquilibriumSolver)"]
    VOX["Stratocraft.Voxel (DEC-05 Korumali FluidSkirtMesher + VoxelGrid)"]
    REND["Stratocraft.Rendering (UberShader + Render Altyapisi)"]
    CORE["Stratocraft.Core (Logging, ActionTraceRingBuffer, Persistence, Math, Modding)"]
    CTR["Stratocraft.Contracts (noEngineReferences: true - Arayuzler, DTO, Enum)"]

    EDIT --> PRES
    EDIT --> CON
    EDIT --> STA
    EDIT --> ITM
    EDIT --> INV
    EDIT --> AI
    EDIT --> WG
    EDIT --> PHY
    EDIT --> VOX
    EDIT --> REND
    EDIT --> CORE
    EDIT --> CTR

    PRES --> UI
    PRES --> INT
    PRES --> STA
    PRES --> CON
    PRES --> INV
    PRES --> ITM
    PRES --> AI
    PRES --> WG
    PRES --> NET
    PRES --> PHY
    PRES --> VOX
    PRES --> REND
    PRES --> CORE
    PRES --> CTR

    INT --> ITM
    INT --> CORE
    INT --> CTR

    STA --> ITM
    STA --> PHY
    STA --> REND
    STA --> CORE
    STA --> CTR

    CON --> ITM
    CON --> PHY
    CON --> VOX
    CON --> REND
    CON --> CORE
    CON --> CTR

    INV --> ITM
    INV --> REND
    INV --> VOX
    INV --> CORE
    INV --> CTR

    ITM --> REND
    ITM --> VOX
    ITM --> CORE
    ITM --> CTR

    UI --> NET
    UI --> WG
    UI --> CORE
    UI --> CTR

    AI --> WG
    AI --> PHY
    AI --> VOX
    AI --> CORE
    AI --> CTR

    WG --> PHY
    WG --> VOX
    WG --> CORE
    WG --> CTR

    PHY --> VOX
    PHY --> CORE
    PHY --> CTR

    NET --> VOX
    NET --> CORE
    NET --> CTR

    VOX --> CORE
    VOX --> CTR

    REND --> CORE
    REND --> CTR

    CORE --> CTR
```

### 1.1 6 Yeni `.asmdef` + Güncellenen Mevcut `.asmdef` Dosya Tablosu

| `.asmdef` Dosya Yolu | `rootNamespace` | `noEngineReferences` | `allowUnsafeCode` | `autoReferenced` | İzin Verilen Referanslar (`Stratocraft.*` + Paketler) |
| :--- | :--- | :---: | :---: | :---: | :--- |
| `Assets/_Stratocraft/Contracts/Stratocraft.Contracts.asmdef` *(YENİ)* | `Stratocraft.Contracts` | **`true`** | `false` | `false` | *(YOK — sıfır `Stratocraft.*` ve sıfır `UnityEngine` referansı)* |
| `Assets/_Stratocraft/Items/Stratocraft.Items.asmdef` *(YENİ)* | `Stratocraft.Items` | `false` | `true` | `false` | `Contracts`, `Core`, `Rendering`, `Voxel` |
| `Assets/_Stratocraft/Interaction/Stratocraft.Interaction.asmdef` *(YENİ)* | `Stratocraft.Interaction` | `false` | `false` | `false` | `Contracts`, `Core`, `Items`, **`Unity.InputSystem`** *(Not: `UI`, `Stations`, `Construction` YASAK; modal kilit `IModalInputGate` ile)* |
| `Assets/_Stratocraft/Stations/Stratocraft.Stations.asmdef` *(YENİ)* | `Stratocraft.Stations` | `false` | `false` | `false` | `Contracts`, `Core`, `Items`, `Physics`, `Rendering` |
| `Assets/_Stratocraft/Construction/Stratocraft.Construction.asmdef` *(YENİ)* | `Stratocraft.Construction` | `false` | `true` | `false` | `Contracts`, `Core`, `Voxel`, `Physics`, `Items`, `Rendering`, `Unity.Burst`, `Unity.Collections`, `Unity.Mathematics` |
| `Assets/_Stratocraft/Presentation/Stratocraft.Presentation.asmdef` *(YENİ)* | `Stratocraft.Presentation` | `false` | `true` | `false` | `Contracts`, `Core`, `Voxel`, `Physics`, `WorldGen`, `Rendering`, `Networking`, `CreaturesAI`, `UI`, `Inventory`, `Items`, `Interaction`, `Stations`, `Construction`, `Unity.InputSystem` |
| `Assets/_Stratocraft/Inventory/Stratocraft.Inventory.asmdef` *(GÜNCEL)* | `Stratocraft.Inventory` | `false` | `true` | `true` | `Contracts`, `Core`, **`Items`**, `Rendering`, `Voxel` *(Mevcut `21` dosya / `18.699` satır korunur; `PhysicalCarryState.cs` `Items`'a taşınır, kalan `20` dosya `IMasterItemRegistry` + `InventoryItemKind` okur)* |
| `Assets/_Stratocraft/UI/Stratocraft.UI.asmdef` *(GÜNCEL)* | `Stratocraft.UI` | `false` | `false` | `true` | **`Contracts`**, `Core`, `Networking`, `WorldGen`, `Unity.InputSystem`, `Unity.Mathematics` *(`UnifiedSettingsStore`, `CatalogSearchFilter`, `ModalInputAndCursorStack : IModalInputGate` burada yaşar)* |
| `Assets/_Stratocraft/Editor/Stratocraft.Editor.asmdef` *(GÜNCEL)* | `Stratocraft.Editor` | `false` | `false` | `true` | `Contracts`, `Core`, `Rendering`, `Voxel`, `Physics`, `WorldGen`, `Inventory`, `Items`, `Stations`, `Construction`, `Presentation`, `CreaturesAI` *(Faz 5'te `Stratocraft.Character` kaldırılır)* |

> **`.NET 10` ve Test `.asmdef` Senkronizasyonu:** Her yeni klasör eklendiğinde `Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` içine ilgili `<Compile Include="..\..\Assets\_Stratocraft\<Modül>\**\*.cs" ... />` satırları ve `Assets/Tests/EditMode/Stratocraft.Tests.EditMode.asmdef` ile `Assets/Tests/PlayMode/Stratocraft.Tests.PlayMode.asmdef` referans listeleri (`Stratocraft.UI` dahil) aynı commit içinde eklenir.

---

## 2. Faz Sırası ve Bağımlılık Diyagramı

```mermaid
flowchart LR
    F0["Faz 0: Contracts, FitnessTests, Ratchet, ActionTrace"]
    F1["Faz 1: Items SSOT, PhysicalCarryState, Bug #2"]
    F2["Faz 2: InteractionRouter, UnifiedSettings, Bug #3"]
    F3["Faz 3: Stations FSM, StationBlueprint, SearchBar, Bug #1 & #4"]
    F4["Faz 4: Construction Pipeline, Voxel-Direct, Bug #5a & #5b & #6"]
    F5["Faz 5: Presentation Wiring, Character Tasfiye, F2 & Playtest"]

    F0 --> F1
    F1 --> F2
    F2 --> F3
    F1 --> F4
    F3 --> F5
    F4 --> F5
```

---

## 3. Faz 0 — `Stratocraft.Contracts`, `ArchitectureFitnessTests`, Ratchet ve `ActionTrace`

**Referanslar:** [DOK1 §3 Ayak 1 & Ayak 6](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §1 & §9](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md), [DOK3 §4 & §6](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md).

### 3.1 Oluşturulacak Dosyalar ve C# Sözleşme İmzaları

1. `Assets/_Stratocraft/Contracts/Stratocraft.Contracts.asmdef` (`noEngineReferences: true`)
2. `Assets/_Stratocraft/Contracts/Telemetry/ActionTraceContracts.cs`:

```csharp
#nullable enable
using System;

namespace Stratocraft.Contracts.Telemetry
{
    public enum ActionTraceOutcome : byte
    {
        None = 0,
        Executed = 1,
        Blocked = 2,
        NoTarget = 3,
        Cancelled = 4,
        RejectedByModal = 5,
        FailedValidation = 6
    }

    public readonly struct ActionTraceEvent
    {
        public readonly ulong SequenceId;
        public readonly int FrameIndex;
        public readonly long UtcTicks;
        public readonly byte InputActionCode;
        public readonly byte TargetKindCode;
        public readonly uint TargetEntityId;
        public readonly ushort HeldItemKindId;
        public readonly ushort HeldCount;
        public readonly byte CarryKindCode;
        public readonly byte EvaluatedBadgeCount;
        public readonly byte ChosenCommandCode;
        public readonly ActionTraceOutcome Outcome;
        public readonly byte StationStateBefore;
        public readonly byte StationStateAfter;
        public readonly ushort DetailReasonCode;

        public ActionTraceEvent(
            ulong sequenceId,
            int frameIndex,
            long utcTicks,
            byte inputActionCode,
            byte targetKindCode,
            uint targetEntityId,
            ushort heldItemKindId,
            ushort heldCount,
            byte carryKindCode,
            byte evaluatedBadgeCount,
            byte chosenCommandCode,
            ActionTraceOutcome outcome,
            byte stationStateBefore = 0,
            byte stationStateAfter = 0,
            ushort detailReasonCode = 0)
        {
            SequenceId = sequenceId;
            FrameIndex = frameIndex;
            UtcTicks = utcTicks;
            InputActionCode = inputActionCode;
            TargetKindCode = targetKindCode;
            TargetEntityId = targetEntityId;
            HeldItemKindId = heldItemKindId;
            HeldCount = heldCount;
            CarryKindCode = carryKindCode;
            EvaluatedBadgeCount = evaluatedBadgeCount;
            ChosenCommandCode = chosenCommandCode;
            Outcome = outcome;
            StationStateBefore = stationStateBefore;
            StationStateAfter = stationStateAfter;
            DetailReasonCode = detailReasonCode;
        }
    }

    public interface IActionTraceSink
    {
        void Record(in ActionTraceEvent evt);
        int CopyRecent(Span<ActionTraceEvent> destination);
    }
}
```

3. `Assets/_Stratocraft/Core/Logging/ActionTraceRingBuffer.cs` (`1024` sabit dizili `0-GC` tampon + `SqliteTelemetryLogger.cs` içinde `action_traces` SQLite WAL tablosu eklemesi).
4. `Assets/Tests/EditMode/Architecture/ArchitectureFitnessTests.cs`:
   - `AsmdefDag_MustBeAcyclic_AndRespectLayerBoundaries()`
   - `ContractsAsmdef_MustHaveNoEngineReferences()`
   - `FrozenFluidFiles_Dec05_MustRemainUntouched()`
   - `RatchetBaseline_MonolithLineCounts_MustNotIncrease()`
5. `Tools/DevGuards/ratchet-baseline.json` (DOK2'deki **tüm büyük monolitik dosyalar + partial ortakları** tavan olarak kilitlenir — kodun partial dosyaya kaydırılarak Ratchet delmesi imkânsız hale gelir!):
   - `Stage1InteractivePlayController.cs`: `24049`
   - `Stage1RigidTimberBridge.cs`: `19287`
   - `Stage1RigidTimberBridge.UniversalPhysics.cs`: `3684`
   - `Stage1TimberSiteRigController.cs`: `10996`
   - `Stage1VisualHotbarAndInventoryUi.cs`: `8490`
   - `ReinforcedConcretePlanEmitter.cs`: `8370`
   - `Stage1HolsterAndBackpackController.cs`: `6854`
   - `Stage1TimberBlueprintPlannerController.cs`: `6778`
   - `Stage1TimberBlueprintPlannerController.ParametricArchitect.cs`: `2890`
   - `Stage1TimberInteriorController.cs`: `6584`
   - `Stage1CreatureSimulationBridge.cs`: `5708`
   - `InventoryItemKindSwitchCount`: `85`, `PlayerPrefsCallCount`: `74`, `ExternalRaycastCount`: `28`, `InputGetKeyDownCount`: `135`
   - `Tools/DevGuards/verify-delivery.ps1` içine Ratchet & `.asmdef` kontrol adımı eklenir.

### 3.2 Faz 0 Silinecek Eski Kod (`delete-old-path`)
- Bu faz saf altyapı ve bekçi kilidi kurar; çalışan oyun yolu bozulmaz.

### 3.3 Faz 0 Doğrulama Protokolü
- `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release` (`0 Error / 0 Warning`, `ArchitectureFitnessTests` PASS).
- `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`, Ratchet + `DEC-05` PASS).

---

## 4. Faz 1 — `Stratocraft.Items` (`MasterItemRegistry` + Tekil `PhysicalCarryState`) & Bug #2 + Veri Kaybı Çözümleri

**Referanslar:** [DOK1 §3 Ayak 3 & §4 Bug #2](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §3, §4 & §8 Bug #2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md), [DOK3 §1](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md).

### 4.1 Oluşturulacak / Taşınacak Dosyalar ve C# İmzaları

1. `Assets/_Stratocraft/Contracts/Items/InventoryItemKind.cs` (`Stage1VisualHotbarAndInventoryUi.cs:20-202`'den taşınır; değerler `0..173` **birebir** korunur — kayıt uyumluluğu bozulmaz!).
2. `Assets/_Stratocraft/Contracts/Items/MasterItemDefinition.cs`:

```csharp
#nullable enable
using System;

namespace Stratocraft.Contracts.Items
{
    public enum ItemCarryPolicy : byte
    {
        None = 0,
        PocketStackable = 1,
        ToolBelt = 2,
        PhysicalHandsOnly = 3,      // DEC-02: [F4] Creative dahil cebe/hotbar yiginina giremez!
        ShoulderOrTwoHanded = 4,    // DEC-02: Kucak/omuz fiziksel tasima
        RemovedLegacyKit = 5
    }

    public enum ItemCatalogCategory : byte
    {
        ToolsAndWeapons = 0,
        RawResources = 1,
        TimberAndCarpentry = 2,
        MasonryAndClay = 3,
        ConcreteAndLime = 4,
        SteelAndForging = 5,
        StationsAndMachinery = 6,
        ArchitectureAndDoors = 7,
        ContainersAndLogistics = 8,
        FoodAndSurvival = 9
    }

    [Flags]
    public enum ItemSemanticFlags : ushort
    {
        None = 0,
        IsBucket = 1 << 0,
        IsSackOrBulkPowder = 1 << 1,
        IsFuel = 1 << 2,
        IsMortarOrMudSealant = 1 << 3,
        IsFireStarter = 1 << 4,
        IsMoistureSensitive = 1 << 5,
        IsBrickHodLoadable = 1 << 6,
        IsCreativeVisible = 1 << 7,
        IsMoldStation = 1 << 8,
        IsContainer = 1 << 9
    }

    public readonly struct MasterItemDefinition
    {
        public readonly InventoryItemKind Kind;
        public readonly string CanonicalKey;
        public readonly string DisplayNameTr;
        public readonly string DisplayNameEn;
        public readonly string ShortBadgeLabel;
        public readonly string UsageHintTr;
        public readonly string SearchTags;
        public readonly ItemCatalogCategory Category;
        public readonly ItemCarryPolicy CarryPolicy;
        public readonly ItemSemanticFlags Flags;
        public readonly byte DefaultCarryKindCode;
        public readonly byte PhysicalArchetypeId;
        public readonly byte PrimaryMaterialId;
        public readonly byte HoldMaterialId;        // 0 OLAMAZ (QuicklimePowder -> LimePlaster, asla FiredClayBrick degil!)
        public readonly byte IconArchetypeId;
        public readonly byte HolsterSlot;
        public readonly ushort MaxStackSize;
        public readonly float UnitMassKg;
        public readonly float HandMaxMeters;
        public readonly float WorldScaleMultiplier;
        public readonly string GlbSubfolder;
        public readonly string GlbFileName;
        public readonly string CraftToken;

        public bool IsValid => Kind != InventoryItemKind.Empty
                               && !string.IsNullOrEmpty(CanonicalKey)
                               && !string.IsNullOrEmpty(DisplayNameTr)
                               && HoldMaterialId != 0;
    }

    public interface IMasterItemRegistry
    {
        bool IsFrozen { get; }
        int Count { get; }
        ref readonly MasterItemDefinition Get(InventoryItemKind kind);
        bool TryGet(ushort rawItemKindId, out MasterItemDefinition definition);
        bool IsPhysicalOnlyCarry(InventoryItemKind kind);
    }
}
```

3. `Assets/_Stratocraft/Items/Stratocraft.Items.asmdef` + `Assets/_Stratocraft/Items/Registry/MasterItemRegistry.cs` (`Freeze()` + `ValidateAll()` — `1..173` tüm eşyaları doldurur ve doğrular).
4. `Assets/_Stratocraft/Items/Carry/PhysicalCarryState.cs` (`Assets/_Stratocraft/Inventory/Systems/PhysicalCarryState.cs` taşınır ve genişletilir):
   - `CarryKind.ShippingCrate = 16` eklenir (`StrawShippingCrate (134)` artık `CarryKind.MoldCrate` ile çakışmaz ve gerçek alt-girdi tutar).
   - `TryLoadIntoCarry(in PhysicalCarrySubEntry entry)` içinde `entry.ItemKindId == 0` **kesinlikle reddedilir** (kalıp silinmesi engellenir).
   - `BrickHod` (tekne) yüklemesinde `entry.ItemKindId` (`AdobeBrick` vs `FiredBrick`) ve `entry.Moisture01` aynen korunur.
5. **Bug #2 (`QuicklimePowder`, ID `70`) Kesin ve Tekil Tanımı:** `MasterItemRegistry` kaydında **`PhysicalArchetypeId = ArchLimePasteBucket`**, **`HoldMaterialId = MaterialIdCatalog.LimePlaster`**, **`Flags = ItemSemanticFlags.IsBucket | ItemSemanticFlags.IsCreativeVisible`**, **`DefaultCarryKindCode = (byte)CarryKind.DualBuckets`** (tek el kova slotu) olarak sabitlenir. Hem yerde hem elde tek kesin görsel **beyaz kireç kovası (`LimePasteBucket`)** olur; çuval/kova çelişkisi ve `FiredClayBrick` fallback'i tamamen biter.
6. **`Stratocraft.Inventory` (`21` Dosya) ve Testlerin Faz 1 Göçü (Derleme Kırılmaması İçin Zorunlu Sıra):**
   - `Assets/_Stratocraft/Inventory/Stratocraft.Inventory.asmdef` içine `Stratocraft.Contracts` ve `Stratocraft.Items` referansları eklenir; `Assets/_Stratocraft/Editor/Stratocraft.Editor.asmdef` içine `Stratocraft.Contracts` ve `Stratocraft.Items` eklenir.
   - `ItemVisualCatalogRegistry` ve `CanonicalInventoryItemIds` silinmeden **önce** bunlara bağımlı 6 `Stratocraft.Inventory` dosyası (`PhysicalItemMeshFactory.cs:245,260,308`, `InventoryWeightAndEncumbranceSystem.cs`, `FragileCargoDamageEvaluator.cs`, `MatterCrystalFilterPolicy.cs`, `PrimitiveSurvivalCraftingCatalog.cs`, `SurvivalRecipeBookCatalog.cs`) ile 2 test dosyası (`Tests/StandaloneCoreTests/ItemVisualCatalogParityTests.cs`, `Tests/StandaloneCoreTests/AlanESteamMachineryAndRunes5N1KTests.cs`) `IMasterItemRegistry` + `InventoryItemKind` sözleşmesine geçirilir.

### 4.2 Faz 1 Silinecek Eski Kod (`delete-old-path`)
- `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs:20-202` (`InventoryItemKind` eski tanımı) -> **SİLİNİR** (yerine `using Stratocraft.Contracts.Items;`).
- `Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs:140-315` (`CanonicalInventoryItemIds` shadow sabit tablosu) -> **SİLİNİR** (tüm 6 bağımlı `Inventory` dosyası güncellendikten hemen sonra).
- `Assets/_Stratocraft/Core/Inventory/ItemVisualCatalogRegistry.cs` paralel tablo verisi -> `MasterItemRegistry` içine birleştirilip, 6 `Inventory` dosyası + `ItemVisualCatalogParityTests.cs` + `AlanESteamMachineryAndRunes5N1KTests.cs` geçirildikten sonra eski kopya **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs`:
  - `CarriedShoulderKind`, `ShoulderPlankCount`, `ShoulderLogExactLengthM` (`L28-34, L66-71, L127-169, L1169`) -> **SİLİNİR** (tek kaynak `PhysicalCarryState`).
  - `BrickHodPayloadKind`, `BrickHodCount`, `BrickHodMaterialId`, `TryMapCanonicalItemIdToBrickHodPayload`, `MapBrickHodPayloadToCanonicalItemId` (`L40-46, L74-76, L208-235, L750-787, L1191`) -> **SİLİNİR**.
  - `ResolvePhysicalCarryVisualMaterial` (`L5763-5781`, özellikle `L5780: return MaterialIdCatalog.FiredClayBrick;`) -> **SİLİNİR** (doğrudan `MasterItemRegistry.Get(kind).HoldMaterialId`).
- `Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs:2735-2742` elle yazılmış `isBucket` kontrolü -> `MasterItemRegistry.Get(kind).Flags` okumasıyla değiştirilir, eski hardcode liste **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs:6040-6047` `itemKindId: 0` kalıp yükleme -> gerçek `InventoryItemKind.BrickMold1/4/6` / `CurvedTileMold` geçilir.
- `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:23577-23597` `StrawShippingCrate`'i `BrickMold1` yapan dal -> **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs` içindeki `GetSlotDisplayName`, `GetShortSlotBadgeLabel`, `GetSlotUsageHint`, `GetBannerSlotTitle`, `GetShortBannerUsageHint`, `MapSlotToCraftToken` dev `switch` blokları -> `MasterItemRegistry.Get(kind)` tek satır okumaya indirgenip eski `switch`'ler **SİLİNİR**.

### 4.3 Faz 1 Doğrulama Protokolü
- `ArchitectureFitnessTests` eklenen kurallar:
  - `InventoryItemKind_EveryEnumMember_MustHaveValidMasterItemDefinition()` (`1..173` %100 tamlık, `HoldMaterialId != 0`, `QuicklimePowder.HoldMaterialId != FiredClayBrick`).
  - `PhysicalCarry_MustRejectZeroItemKindId_AndPreserveAdobeVsFiredInBrickHod()`.
  - `Ratchet`: `InventoryItemKindSwitchCount` `85` -> `<= 25` düşüşü kilitlenir.
- `.NET 10` Release + Unity 6 `script_recompile` (`0 Error / 0 Warning`) + PlayMode Bug #2 ekran görüntüsü.

---

## 5. Faz 2 — `Stratocraft.Interaction` (`InteractionRouter` + `IWorldInteractable`) & `UnifiedSettingsStore` & Bug #3 Çözümü

**Referanslar:** [DOK1 §3 Ayak 1 & Ayak 2, §4 Bug #3](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §6, §7 & §8 Bug #3](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md), [DOK3 §3](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md).

### 5.1 Oluşturulacak / Taşınacak Dosyalar ve C# İmzaları

1. `Assets/_Stratocraft/Contracts/Interaction/WorldInteractionContracts.cs`:

```csharp
#nullable enable
using System;
using System.Numerics;
using Stratocraft.Contracts.Items;

namespace Stratocraft.Contracts.Interaction
{
    public enum InteractionKeyKind : byte
    {
        None = 0,
        PrimaryUseE = 1,        // [E]
        AlternateUseShiftE = 2, // [Shift+E]
        DismantleK = 3,         // [K]
        EmergencyDropG = 4,     // [G]
        SlowPlaceX = 5,         // [X]
        DropQ = 6,              // [Q]
        RotateOrCycleR = 7,     // [R]
        SecondaryRmb = 8        // [RMB]
    }

    public readonly struct InteractionContext
    {
        public readonly Vector3 CameraOrigin;
        public readonly Vector3 CameraForward;
        public readonly Vector3 HitPoint;
        public readonly Vector3 HitNormal;
        public readonly float HitDistanceM;
        public readonly InventoryItemKind ActiveHotbarItem;
        public readonly ushort ActiveHotbarCount;
        public readonly byte ActiveCarryKindCode;
        public readonly InventoryItemKind CarriedPrimaryItem;
        public readonly ushort CarriedTotalCount;
        public readonly float CarriedMoisture01;
        public readonly bool IsCreativeMode;
        public readonly bool IsShiftHeld;
        public readonly float HoldElapsedSec;
        public readonly int FrameIndex;
    }

    public readonly struct InteractionDecision
    {
        public readonly InteractionKeyKind Key;
        public readonly byte CommandCode;
        public readonly byte PromptCategoryCode;
        public readonly byte ActionGlyphCode;
        public readonly string KeyBadge;
        public readonly string ShortLabel;
        public readonly byte PriorityRank;      // 1=Blocked, 2=Primary, 3=Secondary, 4=Drop/Dismantle
        public readonly bool IsBlocked;
        public readonly bool RequiresHold;
        public readonly float HoldDurationSec;
        public readonly ushort ReasonCode;
    }

    /// <summary>0-GC sabit 8 yuvali Prompt == Action karar paketi.</summary>
    public struct InteractionDecisionSet
    {
        public const int MaxDecisions = 8;
        public string HeaderTitle;
        public int Count;
        public InteractionDecision D0, D1, D2, D3, D4, D5, D6, D7;

        public void Clear(string headerTitle)
        {
            HeaderTitle = headerTitle ?? string.Empty;
            Count = 0;
        }

        public bool TryAdd(in InteractionDecision decision)
        {
            switch (Count)
            {
                case 0: D0 = decision; Count = 1; return true;
                case 1: D1 = decision; Count = 2; return true;
                case 2: D2 = decision; Count = 3; return true;
                case 3: D3 = decision; Count = 4; return true;
                case 4: D4 = decision; Count = 5; return true;
                case 5: D5 = decision; Count = 6; return true;
                case 6: D6 = decision; Count = 7; return true;
                case 7: D7 = decision; Count = 8; return true;
                default: return false;
            }
        }

        public readonly InteractionDecision this[int index] => index switch
        {
            0 => D0, 1 => D1, 2 => D2, 3 => D3,
            4 => D4, 5 => D5, 6 => D6, 7 => D7,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        public readonly bool TryFindByKey(InteractionKeyKind key, out InteractionDecision best)
        {
            bool found = false;
            best = default;
            for (int i = 0; i < Count; i++)
            {
                InteractionDecision cand = this[i];
                if (cand.Key != key) continue;
                if (!found || cand.PriorityRank < best.PriorityRank)
                {
                    best = cand;
                    found = true;
                }
            }
            return found;
        }
    }

    public readonly struct InteractionExecutionResult
    {
        public readonly bool Consumed;
        public readonly bool Succeeded;
        public readonly byte StateBefore;
        public readonly byte StateAfter;
        public readonly ushort ReasonCode;
        public readonly string FeedbackMessage;
    }

    public interface IWorldInteractable
    {
        uint InteractableEntityId { get; }
        byte CrosshairTargetKindCode { get; }
        void Evaluate(in InteractionContext ctx, ref InteractionDecisionSet decisions);
        InteractionExecutionResult Execute(in InteractionContext ctx, in InteractionDecision decision);
    }
}
```

2. `Assets/_Stratocraft/Contracts/Input/InputContracts.cs`:

```csharp
#nullable enable

namespace Stratocraft.Contracts.Input
{
    /// <summary>
    /// Stratocraft.UI (ModalInputAndCursorStack) ile Stratocraft.Interaction (InteractionRouter)
    /// arasinda dongusuz modal girdi kilidi dikişi (noEngineReferences: true).
    /// </summary>
    public interface IModalInputGate
    {
        bool IsWorldInputBlocked { get; }
        bool IsTypingInSearchField { get; }
        string ActiveModalName { get; }
    }

    /// <summary>
    /// Gercek Unity.InputSystem + QaInputVirtualizer (Unity MCP/PlayMode QA) cift girdi soyutlamasi.
    /// </summary>
    public interface IPlayerInputSource
    {
        bool GetKeyDown(int keyCode);
        bool GetKey(int keyCode);
        bool GetKeyUp(int keyCode);
        bool GetMouseButtonDown(int button);
        bool GetMouseButton(int button);
    }
}
```

3. `Assets/_Stratocraft/Contracts/Settings/GameSettingsContracts.cs`:
   - `GameSettingsSnapshot` (`readonly struct`, tüm grafik/ses/kamera/FOV/hassasiyet/prompt/6 kategori maskesi) + `IGameSettingsStore` (`Current`, `Update(Action<...>)`, `event Action<GameSettingsSnapshot> Changed`).
4. `Assets/_Stratocraft/Interaction/Stratocraft.Interaction.asmdef` (`references: ["Stratocraft.Contracts", "Stratocraft.Core", "Stratocraft.Items", "Unity.InputSystem"]`):
   - `InteractionRouter.cs`: Tek merkez crosshair raycast (`SingleCrosshairRaycaster`), tek tuş okuyucu (`IPlayerInputSource` + `IModalInputGate`), `Evaluate -> WorldInteractionPromptBuilder -> Execute -> IActionTraceSink` hattı.
   - `SingleCrosshairRaycaster.cs`, `WorldInteractionPromptBuilder.cs` ve **`StratocraftDualInput.cs`** (`UnityEngine.InputSystem` + QA sanal girdi köprüsü) `Character`'dan `Interaction` içine taşınır.
5. `Assets/_Stratocraft/UI/Config/UnifiedSettingsStore.cs` + `SettingsLegacyMigrator.cs` (ilk açılışta tek seferlik `PlayerPrefs -> UserSettingsConfig.json` göçü; runtime `PlayerPrefs` yazımı = `0`) ve `ModalInputAndCursorStack.cs` üzerinde `IModalInputGate` implementasyonu (`Stage1ModalInputState.cs` `ModalInputAndCursorStack`'e birleştirilir).

### 5.2 Faz 2 Silinecek Eski Kod (`delete-old-path`)
- **Bug #3 Kesin Silme:** `Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs:4693-4708` (`3.2f` mesafe fallback döngüsü) -> **TAMAMEN SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs` içindeki `71` `PlayerPrefs.*` çağrısı (`L197-299` vb.) ve `Stage1GameSettings` çift deposu -> **SİLİNİR** (`IGameSettingsStore` üzerinden tek JSON deposu okunur).
- `Assets/_Stratocraft/UI/Toolkit/StratocraftMainMenuHost.cs` içindeki `3` `PlayerPrefs.*` senkron yaması -> **SİLİNİR**.
- `Stage1InteractivePlayController.cs` ve diğer controller'lardaki `consumedEarlyInteract` yarış bayrakları, `Stage1ModalInputState.cs` duplike modal durumu ve mükerrer `Input.GetKeyDown(KeyCode.E/K/G/X/Q)` çağrıları -> `InteractionRouter` + `IModalInputGate` üzerinden yönlendirilir ve eski dallar **SİLİNİR**.

### 5.3 Faz 2 Doğrulama Protokolü
- `ArchitectureFitnessTests` eklenen kurallar:
  - `PlayerPrefs_MustBeZeroOutsideLegacyMigrator()` (`74` -> `0` runtime çağrı).
  - `Dec01_NoProximityDistancePickupFallback_InHolsterOrRouter()`.
  - `InteractionAssembly_MustNotReference_UiStationsOrConstruction()`.
- `InteractionRouterDec01Tests`: `1.0 m` arkadaki eşyaya bakmadan `[E]` -> `NoTarget`, `ActionTrace` doğrulanır.
- PlayMode Bug #3 testi + ekran görüntüsü.

---

## 6. Faz 3 — `Stratocraft.Stations` (Açık İstasyon FSM + `StationBlueprintService`) + `CatalogSearchBar` & Bug #1 + Bug #4 Çözümü

**Referanslar:** [DOK1 §3 Ayak 4, §4 Bug #1 & #4](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §8 Bug #1 & #4](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md), [DOK3 §1.2 & §1.3](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md).

> **Kural #11 (5N1K) Ön Koşulu:** `StationBlueprintService` inşa şablonu yaşam döngüsü için kodlama öncesi `docs/mekanik-tasarim-5n1k/ISTASYON_SABLON_VE_ARAMA_5N1K.md` çift-ajanlı `VERDICT: COMPLETE_SPEC` onayı alınır.

### 6.1 Oluşturulacak Dosyalar ve C# İmzaları

1. `Assets/_Stratocraft/Contracts/Stations/StationContracts.cs` (`ArchitecturalStationType` `Stage1TimberSiteRigController.cs:105`'ten birebir byte değerleriyle taşınır + tip-güvenli `StationBlueprintKind` eklenir):

```csharp
#nullable enable
using System;
using Stratocraft.Contracts.Items;

namespace Stratocraft.Contracts.Stations
{
    /// <summary>Stage1TimberSiteRigController.cs:105'ten birebir byte degerleriyle (2..8) tasinan kanonik enum.</summary>
    public enum ArchitecturalStationType : byte
    {
        MasonryKiln = 2,
        MasonsChiselTable = 3,
        GlassPotFurnace = 4,
        SteelRebarBench = 5,
        HandQuernStone = 6,
        ConcreteMixingTrough = 7,
        MortarSlakingTrough = 8
    }

    /// <summary>[B] menusu hayalet onizleme + BOM insa sablonu hedefleri (ham ushort yerine tip-guvenli).</summary>
    public enum StationBlueprintKind : byte
    {
        None = 0,
        MasonryKiln = 2,
        MasonsChiselTable = 3,
        GlassPotFurnace = 4,
        SteelRebarBench = 5,
        HandQuernStone = 6,
        ConcreteMixingTrough = 7,
        MortarSlakingTrough = 8,
        CarpentryAssemblyBench = 20,
        BlacksmithWeldingBench = 21,
        BrickMold1 = 22,
        BrickMold4 = 23,
        BrickMold6 = 24,
        CurvedTileMold = 25,
        BrickDryingRack = 26,
        PalletSled = 27
    }

    public enum ClampKilnState : byte
    {
        Empty = 0,
        LoadingBricks = 1,
        AwaitingFuel = 2,
        AwaitingMudSeal = 3,
        ReadyToIgnite = 4,
        Firing = 5,
        Cooling = 6,
        ReadyToUnload = 7
    }

    public readonly struct StationBomRequirement
    {
        public readonly InventoryItemKind ItemKind;
        public readonly ushort RequiredCount;

        public StationBomRequirement(InventoryItemKind itemKind, ushort requiredCount)
        {
            ItemKind = itemKind;
            RequiredCount = requiredCount;
        }
    }

    public interface IStationStateMachine
    {
        byte CurrentStateCode { get; }
        void Tick(float deltaTimeSec);
    }

    public interface IStationBlueprintService
    {
        bool BeginPlacementPreview(StationBlueprintKind blueprintKind, bool isCreativeMode);
        bool TryCommitBlueprintAtCrosshair(out uint blueprintSiteId);
        bool TryDeliverMaterial(uint blueprintSiteId, InventoryItemKind item, ushort count, out bool completedStation);
        void CancelPreview();
    }
}
```

2. `Assets/_Stratocraft/Stations/Stratocraft.Stations.asmdef`:
   - `Slices/ClampKiln/ClampKilnFsm.cs` (`IStationStateMachine` + `IWorldInteractable`):
     - `Evaluate()` ve `Execute()` tek `Moisture01 <= 0.08f` kuralını paylaşır (**Bug #1 kesin çözüm**).
     - `Empty` durumunda 2 çelişkili `[E]` rozeti basılmaz; eldeki taşıma/hotbar nesnesine göre tek birincil rozet veya net engel rozeti üretilir.
     - `LoadingBricks`/`AwaitingFuel`/`AwaitingMudSeal`/`ReadyToIgnite` durumlarında eldeki nesneye göre doğru tekil rozet (`[E] Kuru Tuğla Yükle`, `[E] Odun/Kömür Ekle`, `[E] Çamur Sıva Kapat`, `[E] Ateşle`) gösterilir.
   - `Slices/BrickMold/BrickMoldFsm.cs`, `Slices/BrickDryingRack/BrickDryingRackFsm.cs`, `Slices/ArchitecturalStations/ArchitecturalStationFsm.cs`.
   - `Blueprints/StationBlueprintService.cs` + `StationBlueprintCatalog.cs` (`StationBlueprintKind` tüm üyeleri için BOM + hayalet önizleme + inşa şablonu — **Bug #4 bölüm 1 kesin çözüm**).
3. `Assets/_Stratocraft/UI/Search/CatalogSearchFilter.cs` + `CatalogSearchBarDrawer.cs` (**`Stratocraft.UI` içinde — Faz 3'te mevcut `Character` zaten `Stratocraft.UI`'ı referansladığı için derleme hatası = `0` ve `0 B/kare` GC garantili! — Bug #4 bölüm 2 kesin çözüm**):

```csharp
#nullable enable
using System;

namespace Stratocraft.UI.Search
{
    public readonly struct CatalogSearchEntry
    {
        public readonly int IndexId;
        public readonly string NormalizedHaystack; // Acilista 1 kez normalize edilir (TR aksansiz + EN + kategori + etiket)
        public readonly byte CategoryCode;
    }

    /// <summary>
    /// 0-GC evrensel [B] ve [Tab]/[F4+Tab] katalog arama motoru.
    /// OnGUI'de her karede cagrilsa bile _lastRawQuery + _lastCategoryFilter onbellegi
    /// ve sabit char[128] tamponu sayesinde 0 B/kare heap tahsisi uretir.
    /// </summary>
    public sealed class CatalogSearchFilter
    {
        public const int MaxQueryChars = 128;
        private readonly int[] _matchedIndices;
        private readonly char[] _normalizedQueryBuf = new char[MaxQueryChars];
        private int _normalizedQueryLen;
        private string? _lastRawQuery;
        private int _lastCategoryFilter = int.MinValue;
        private int _lastEntryCount = -1;

        public int MatchedCount { get; private set; }
        public string Query => _lastRawQuery ?? string.Empty;

        public CatalogSearchFilter(int maxCapacity = 512)
        {
            _matchedIndices = new int[maxCapacity];
        }

        /// <summary>Sifir heap tahsisli TR aksansiz ASCII normalizasyonu (c, g, i, o, s, u, lowercase).</summary>
        public static int NormalizeTurkishAsciiToBuffer(ReadOnlySpan<char> source, Span<char> destination)
        {
            int len = Math.Min(source.Length, destination.Length);
            for (int i = 0; i < len; i++)
            {
                char ch = source[i];
                destination[i] = ch switch
                {
                    'Ç' or 'ç' => 'c',
                    'Ğ' or 'ğ' => 'g',
                    'İ' or 'I' or 'ı' => 'i',
                    'Ö' or 'ö' => 'o',
                    'Ş' or 'ş' => 's',
                    'Ü' or 'ü' => 'u',
                    >= 'A' and <= 'Z' => (char)(ch + 32),
                    _ => ch
                };
            }
            return len;
        }

        public int Filter(ReadOnlySpan<CatalogSearchEntry> entries, string? rawQuery, int categoryFilter = -1)
        {
            string effective = rawQuery ?? string.Empty;
            if (string.Equals(_lastRawQuery, effective, StringComparison.Ordinal)
                && _lastCategoryFilter == categoryFilter
                && _lastEntryCount == entries.Length)
            {
                return MatchedCount; // Onbellek isabeti: 0 B GC, O(1) donus!
            }

            _lastRawQuery = effective;
            _lastCategoryFilter = categoryFilter;
            _lastEntryCount = entries.Length;
            _normalizedQueryLen = NormalizeTurkishAsciiToBuffer(effective.AsSpan(), _normalizedQueryBuf);
            ReadOnlySpan<char> needle = _normalizedQueryBuf.AsSpan(0, _normalizedQueryLen);

            MatchedCount = 0;
            for (int i = 0; i < entries.Length && MatchedCount < _matchedIndices.Length; i++)
            {
                ref readonly CatalogSearchEntry e = ref entries[i];
                if (categoryFilter >= 0 && e.CategoryCode != categoryFilter) continue;
                if (needle.Length == 0 || e.NormalizedHaystack.AsSpan().IndexOf(needle, StringComparison.Ordinal) >= 0)
                {
                    _matchedIndices[MatchedCount++] = e.IndexId;
                }
            }
            return MatchedCount;
        }

        public ReadOnlySpan<int> MatchedSpan => _matchedIndices.AsSpan(0, MatchedCount);
    }
}
```

### 6.2 Faz 3 Silinecek Eski Kod (`delete-old-path`)
- `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs:105-115` (`ArchitecturalStationType` eski enum tanımı) -> `Stratocraft.Contracts.Stations` içine taşınıp eski kopya **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs:6582-6705` (`TryPopulateAimedU4SiteRigBadges` içindeki `ClampKiln`/`BrickMold`/`BrickDryingRack` kopya mantığı) ve `L7173-7530` (`TryHandleInteractU4SiteRig` spagetti blokları) -> `Stratocraft.Stations` FSM sınıflarına taşınıp eski kopya kod **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:13927-13953` ve `L15662-15703` (`HandleBuildArchitecturalStation` anında sihirli direkt spawn yolu) -> `StationBlueprintService.BeginPlacementPreview(...)` çağrısına çevrilir ve direkt spawn yolu **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs:672-755` yalnızca `HubTabIndex == 3`'te çalışan yerel arama kutusu -> `Stratocraft.UI` altındaki tüm `HubTabIndex == 0..4` sekmelerini kapsayan ortak `CatalogSearchBarDrawer` + `CatalogSearchFilter`'a bağlanır, eski sadece-sekme-3 kodu **SİLİNİR**.

### 6.3 Faz 3 Doğrulama Protokolü
- `ClampKilnFsmTests`: 8 durum x tüm eşya/nem kombinasyonlarında `Evaluate()` vs `Execute()` %100 `Prompt == Action` testi (Bug #1).
- `StationBlueprintServiceTests` + `CatalogSearchFilterTests` (TR/EN aksansız arama + aynı sorguda `GC.GetAllocatedBytesForCurrentThread() == 0` `0-GC` önbellek doğrulaması — Bug #4).
- PlayMode: `[F2]` ClampKiln kuru/ıslak testi + `[B]` arama + `MasonryKiln` hayalet önizleme & BOM tamamlama + `[Tab]`/`[F4]+[Tab]` arama ekran görüntüleri.

---

## 7. Faz 4 — `Stratocraft.Construction` (`HouseConstructionPipeline` + `StructuralPieceKind` + Voxel-Direct Ground Truth) & Bug #5a, #5b, #6 Çözümü

**Referanslar:** [DOK1 §3 Ayak 5, §4 Bug #5a/#5b/#6](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §5 & §8 Bug #5a/#5b/#6](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md), [DOK3 §5](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md).

### 7.1 Oluşturulacak / Güncellenecek Dosyalar ve C# İmzaları

1. `Assets/_Stratocraft/Contracts/Construction/StructuralPieceContracts.cs`:

```csharp
#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Contracts.Construction
{
    /// <summary>
    /// PlanElementKind (21) -> BlueprintPieceKind (6) -> RigidTimberPieceKind (19) uclu kayipli cevirisini
    /// kalici olarak bitiren TEK kanonik yapi elemani turu.
    /// 0..18 byte degerleri eski RigidTimberPieceKind (Save/Load v6) ile BIREBIR geriye uyumludur!
    /// 19..27 degerleri Save/Load v7 acik rolleridir (boyut oranindan tahmin YOK).
    /// </summary>
    public enum StructuralPieceKind : byte
    {
        // --- Save/Load v6 birebir uyumlu (0..18 == eski RigidTimberPieceKind) ---
        TimberLog = 0,
        TimberPost = 1,
        TimberBeam = 2,
        TimberPlankDeck = 3,
        TimberRafter = 4,
        TimberBrace = 5,                // Eski RigidTimberPieceKind.Brace = 5 korunur!
        TimberTieBeam = 6,
        TimberRidgeBeam = 7,
        RoofSheathing = 8,
        MasonryWallBlock = 9,           // Eski MasonryBlock = 9
        ArchVoussoirStone = 10,
        ArchKeystone = 11,
        FormworkPanel = 12,
        ShoringProp = 13,
        RebarCage = 14,
        ConcreteElementLegacy = 15,     // v6 kayitlarindan okununca StructuralPieceSaveMigration ile 21..25'e ayrilir
        SteelHColumn = 16,              // Eski SteelHBeam = 16
        SteelDeck = 17,
        VerticalLadderHatch = 18,       // Eski LadderRungFrame = 18

        // --- Save/Load v7 acik betonarme / kagir / celik rolleri (19..27) ---
        MasonryPier = 19,
        ArchCenteringFrame = 20,
        ConcreteFoundationSlab = 21,    // Radye temel (-1.60..-1.10m) — daima voxel-direct taban kontrolu!
        ConcreteStemWall = 22,          // 1.10m cevre temel perdesi — acik kimlik!
        ConcreteColumn = 23,
        ConcreteBeam = 24,
        ConcreteSlabDeck = 25,          // Ust kat betonarme doseme — asla SteelDeck olmaz!
        SteelXBrace = 26,
        DoorOrWindowFrame = 27,
        None = 255
    }

    /// <summary>Save/Load v6 (byte 0..18) -> v7 (acik 21..25 betonarme rolleri) deterministik goc yardimcisi.</summary>
    public static class StructuralPieceSaveMigration
    {
        public static StructuralPieceKind UpgradeFromSaveV6(byte rawKindByte, Vector3 worldHalfExtents, bool isGrounded)
        {
            StructuralPieceKind kind = (StructuralPieceKind)rawKindByte;
            if (kind != StructuralPieceKind.ConcreteElementLegacy)
                return kind;

            float minHoriz = MathF.Min(worldHalfExtents.X, worldHalfExtents.Z);
            float maxHoriz = MathF.Max(worldHalfExtents.X, worldHalfExtents.Z);
            if (worldHalfExtents.Y <= minHoriz * 0.45f)
                return isGrounded ? StructuralPieceKind.ConcreteFoundationSlab : StructuralPieceKind.ConcreteSlabDeck;
            if (worldHalfExtents.Y >= maxHoriz * 1.40f)
                return StructuralPieceKind.ConcreteColumn;
            return isGrounded ? StructuralPieceKind.ConcreteStemWall : StructuralPieceKind.ConcreteBeam;
        }
    }

    /// <summary>Bayat MeshCollider raycast yerine dogrudan 3B voxel dizisi okuyan saf arayuz.</summary>
    public interface IWorldVoxelReader
    {
        bool TrySampleSolidMaterialAt(Vector3 worldPos, out byte materialId);
        bool TryTraceDownwardSolidVoxel(Vector3 startWorldPos, float maxDepthM, out float solidSurfaceY, out byte materialId);
        int CarveAxisAlignedBoxAir(Vector3 minWorld, Vector3 maxWorld);
    }

    public readonly struct GroundSupportProbeResult
    {
        public readonly int SampledPoints;
        public readonly int SupportedSolidPoints;
        public readonly float SupportRatio01;
        public readonly bool IsUndermined;

        public GroundSupportProbeResult(int sampledPoints, int supportedSolidPoints, float minSolidRatio)
        {
            SampledPoints = sampledPoints;
            SupportedSolidPoints = supportedSolidPoints;
            SupportRatio01 = sampledPoints > 0 ? (float)supportedSolidPoints / sampledPoints : 0f;
            IsUndermined = SupportRatio01 < minSolidRatio;
        }
    }

    public interface IFoundationExcavationService
    {
        int ExcavateFoundationFootprint(
            IWorldVoxelReader voxelReader,
            Vector3 footprintMinWorld,
            Vector3 footprintMaxWorld,
            float baseGroundY,
            float pitDepthM = 1.60f,
            float marginM = 0.35f);
    }
}
```

2. `Assets/_Stratocraft/Construction/Stratocraft.Construction.asmdef`:
   - `Pipeline/HouseConstructionPipeline.cs` + `Pipeline/FoundationExcavationService.cs`: Hem toplu (`SpawnStagedSchoolHouseFromEmits`) hem kademeli (`SpawnIncrementalSchoolEmitPiece`) inşa yolları **tek** `FoundationExcavationService.ExcavateFoundationFootprint(...)` çağırır (**Bug #5b kesin çözüm**).
   - `Ground/VoxelGroundSupportQuery.cs`:
     - Her `StaticAnchored` parça için (radye temel `ConcreteFoundationSlab` **dahil**!) taban düzleminde `3x3` (`9` noktalı) doğrudan `IWorldVoxelReader.TrySampleSolidMaterialAt` / `TryTraceDownwardSolidVoxel` (3D DDA) taraması yapar.
     - `SupportRatio01 < 0.25f` olduğunda parça anında `StaticAnchored` (`Flags & 2`) bayrağını kaybeder; bayat `MeshCollider` raycast'i (`TryRaycastRenderedTerrainY`) bu yoldan tamamen çıkarılır.
   - `Geometry/MasonryBrickMeshBuilder.cs`: `StructuralPieceKind.MasonryWallBlock` için kenarlarda `0.008 m` fiziksel harç derzi girintili (chamfer/recess) ayrık tuğla geometrisi üretir (**Bug #5a bölüm 1**).
3. `Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl:379-396` (**Bug #5a bölüm 2**):
   - `courseRate = 4.0` -> `4.444444` (`1.0 / 0.225` fiziksel `ReinforcedConcretePlanEmitter.CourseHeightM` uyumu).
   - `L393: float vertCoord = (p.x + p.z) * blockRateXZ + stagger;` kaldırılır; dünya normaline göre eksen-hizalı (triplanar) tuğla örgüsü hesaplanır (yatay yüzde 45° şerit = `0`).
4. `Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs:1280-1335` (**Bug #6 kesin algoritmik çözüm**):
   - `L1283-1284`: Boyut oranıyla tahmin (`pWHeGround.Y <= Min * 0.45f`) kaldırılır; açık `StructuralPieceKind.ConcreteFoundationSlab` ve `StructuralPieceKind.ConcreteStemWall` kimliği kullanılır (çevre perde, üst kolonları kırıldığında üst yapı için hayalet destek noktası üretmez).
   - `L1322`: **`ComputeConvexHull2D` çağrısından ÖNCE** ve `visitedCount >= 10 && (maxY - minY) >= 2.0f` devrilme eşiğinden **bağımsız** ayrı bir koşulsuz çökme dalı eklenir (`0` noktalı hull çağrısı ve `hullPts[0]` tanımsız bellek okuması imkânsız hale gelir!):

```csharp
// TimberStaticEquilibriumSolver.cs (L1322 oncesi) — Kosulsuz sifir-destek cokmesi (Teardown kurali):
if (supportCount == 0 && totalMass > 1.0)
{
    // Tekil alti kazilan radye plak (< 10 parca veya 0.50m yukseklik) ve
    // tum kolonlari kirilan ust katlar ComputeConvexHull2D'ye girmeden aninda dinamik cokmeye gecer!
    MarkComponentForUnconditionalCollapse(visitedIndices, visitedCount);
    continue;
}

// 2D Convex Hull COM-devrilme kontrolu yalnizca supportCount >= 1 garantisiyle calisir:
if (visitedCount >= 10 && (maxY - minY) >= 2.0f && supportCount >= 1 && totalMass > 1.0)
{
    int hullCount = ComputeConvexHull2D(supportPts, supportCount, hullPts);
    // ... COM-outside-hull devrilme hesabi ...
}
```

### 7.2 Faz 4 Silinecek Eski Kod (`delete-old-path`)
- `Assets/_Stratocraft/Core/Construction/IBuildingSchoolPlanEmitter.cs:7-29` (`PlanElementKind` eski 21'li enum) ve bunu üreten 5 emitter (`ReinforcedConcretePlanEmitter.cs`, `MasonryPlanEmitter.cs`, `NotchedLogCabinEmitter.cs`, `PostAndFillLogCabinEmitter.cs`, `ModularBuildingPlanGraph.cs`) -> doğrudan `StructuralPieceKind` üretir, `PlanElementKind` **SİLİNİR**.
- `Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs:31-52` (`RigidTimberPieceKind` eski 19'lu enum) ve tüm referans noktaları (`Assets/_Stratocraft/Physics/RigidTimber/*`, `Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs`, `Assets/_Stratocraft/Editor/StratocraftStage1SceneBuilder.cs`, `Stage1RigidTimberBridge*.cs`) -> doğrudan `StructuralPieceKind` (`0..18` birebir uyumlu + `19..27`) kullanır, eski `RigidTimberPieceKind` **SİLİNİR**.
- `Assets/_Stratocraft/Physics/RigidTimber/TimberBlueprintStructuralAnalyzer.cs:11-19` (`BlueprintPieceKind` 6'lı darboğaz enum'ı) ve `L809-839` (`MapToRigidKind` tahmin tablosu) -> **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:768-793` (`MapPlanElementKind`) -> **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:44-56` (`MapRigidKindToBlueprintKind` `_ => WallLog` kayıplı çeviri) -> **SİLİNİR**.
- `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs:5368-5392` (`HasStaticAnchoredConcreteSlabUnder` zırh kalkanı) ve `L5415-5419` / `L3378` bayat `TryRaycastRenderedTerrainY` bağımlılığı -> **SİLİNİR** (yerine `VoxelGroundSupportQuery`).
- `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs:2871-2918` kopya kazı kodu -> `FoundationExcavationService` tek çağrısına devredilir, kopya kod **SİLİNİR**.

### 7.3 Faz 4 Doğrulama Protokolü
- `ArchitectureFitnessTests` eklenen kurallar:
  - `StructuralPieceKind_EveryMember_HandledInAnalyzerAndDismantle_ZeroLossyTranslation()`.
  - `TimberStaticEquilibriumSolver_MustNotBypassZeroSupportCount()`.
  - `FrozenFluidFiles_Dec05_ZeroDiff()`.
- Birim Testleri (`.NET 10`):
  - `FoundationExcavationPipelineTests` (`Staged` == `Incremental` çukur hacmi, Bug #5b).
  - `MasonryBrickGeometryAndShaderTests` (derz girintisi + shader `(p.x + p.z)` yokluğu, Bug #5a).
  - `VoxelDirectStructuralCollapseTests` (radye altı kazı -> anında çökme; kolon kır -> `supportCount == 0` -> koşulsuz çökme, Bug #6).
- PlayMode: Betonarme yakın çekim (Bug #5a) + kademeli inşa çukur (Bug #5b) + temel kazı & kolon balyoz/TNT çökme (Bug #6) ekran görüntüleri.

---

## 8. Faz 5 — `Stratocraft.Presentation`, `Stratocraft.Character` Tasfiyesi, `[F2]` Senaryoları ve Final Playtest

**Referanslar:** [DOK1 §3 Ayak 1 & §5](./DOK1_HEDEF_VE_GEREKSINIMLER.md), [DOK2 §1 & §2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md).

### 8.1 Yapılacak İşler, 71 Dosyalık `Stratocraft.Character` Tasfiye Haritası ve Ratchet Tavanları

1. `Assets/_Stratocraft/Presentation/Stratocraft.Presentation.asmdef` oluşturulur; `Stage1InteractivePlayController.cs` ince kompozisyon köküne (`<= 1.500` satır) indirilir.
2. **`Assets/_Stratocraft/Character/` (`71` dosya) Tam Tasfiye & Hedef `.asmdef` Haritası** (tek bir sahipsiz dosya bırakılmadan):

| Mevcut `Character` Dosya Grubu (Toplam `71` Dosya) | Hedef `.asmdef` | Taşıma Fazı |
| :--- | :--- | :---: |
| `SingleCrosshairRaycaster`, `WorldInteractionPromptBuilder`, `StratocraftDualInput`, `Stage1CrosshairPromptArbiter` (`4` dosya) | `Stratocraft.Interaction` | Faz 2 |
| `Stage1ModalInputState` (`1` dosya — `ModalInputAndCursorStack`'e birleşir) | `Stratocraft.UI` *(silinir)* | Faz 2 |
| `Stage1TimberSiteRigController`, `Stage1CampfireAndCookingController`, `Stage1BloomeryAndForgingController`, `Stage1StoneKnappingController`, `Stage1SteamMachineryController`, `Stage1WindmillController` (`6` dosya — FSM dilimlerine ayrılır) | `Stratocraft.Stations` | Faz 3 |
| `Stage1RigidTimberBridge` (+ `.UniversalPhysics`), `Stage1TimberBlueprintPlannerController` (+ `.ParametricArchitect`), `Stage1TimberPlacementPreviewController`, `Stage1StructuralCollapseBridge`, `Stage1WorldLooseBuildController`, `CourseAssistPreviewSession`, `OptionalPlankGridPreviewSession`, `InstancedGhostCourseRenderer`, `ViscousConcreteSlurryVisualController`, `StructureRoleGlbRegistry`, `DaVinciBlueprintSketchAtlas`, `ToolSiteLinkDragSession`, `Stage1LiveConstructionDemoRunner` (`15` dosya) | `Stratocraft.Construction` | Faz 4 |
| `Stage1HolsterAndBackpackController` (fiziksel carry kısmı -> `Items`, 3B el/kucak görünümü -> `Presentation`), `Stage1MatterCrystalAndMiningController` (`2` dosya) | `Stratocraft.Items` + `Stratocraft.Presentation` | Faz 1 & 5 |
| `Stage1InteractivePlayController`, `Stage1VisualHotbarAndInventoryUi`, `Stage1SurvivalRecipeBookUi`, `Stage1RecipeBookPreviewRenderer`, `Stage1EscapeMenuAndSettingsController`, `Stage1GeneralTestMenuUi`, `F2GeneralTestMenuCatalog`, `Stage1HudNotificationStack`, `UnifiedRadialWheelController`, `StratocraftMainMenuAndNetBridge`, `Stage1TimberInteriorController`, `Stage1CreatureSimulationBridge`, `Stage1PlayerMovementBridge`, `Stage1ArticulatedRigAnimator`, `WorldTargetDualHandIkSequencer`, `ArchitectSiteCameraController`, `Camera/CameraClutchController`, `Stage1DirectionalCombatBridge`, `Stage1CombatFeedbackAndArenaBridge`, `MeleeBiomechanicsSolver`, `ImpactResponseResolver`, `SwingGestureAccumulator`, `SwingGestureTuning`, `ToolChopArcProfile`, `Diagnostics/SwingTrace*` (`2`), `Stage1WheelbarrowController`, `Stage1LogArchCartController`, `Stage1HighRiseLogisticsController`, `Stage1SkyDayNightController`, `Stage1AtmosphereCloudAndRainRenderer`, `Stage1CaveAcousticTelegraphController`, `Systems/*` (`5` dosya: `BedSpawnPointService`, `EnclosedOxygenFloodFillSystem`, `PhysicalCharacterControllerSystem`, `ThermalAndBiologySystem`, `ThermalClothingInsulationSystem`), `ModStudio/InGameModStudioController`, `QaInputVirtualizer`, `QaPilot/*` (`4` dosya) (`43` dosya) | `Stratocraft.Presentation` *(daha sonra gerekirse `Combat`/`Logistics` alt-modüllerine bölünebilir)* | Faz 5 |

3. **`Assets/_Stratocraft/Editor/Stratocraft.Editor.asmdef` ve Test `.asmdef` Güncellemesi:** `Stratocraft.Character` referansı tüm `.asmdef` ve `Stratocraft.StandaloneCoreTests.csproj` dosyalarından çıkarılıp `Stratocraft.Contracts`, `Stratocraft.Items`, `Stratocraft.Interaction`, `Stratocraft.Stations`, `Stratocraft.Construction`, `Stratocraft.Presentation` eklenir; boşalan `Assets/_Stratocraft/Character/Stratocraft.Character.asmdef` silinir (`delete-old-path`).
4. **`[F2]` Genel Test Menüsü Güncellemesi (Kural #7):** `F2GeneralTestMenuCatalog.cs` + `ExecuteGeneralTestScenario` içine 4 yeni Mimari Dönüşüm doğrulama senaryosu (Bug #1..#6) eklenir.
5. **Faz Bazlı & Final Ratchet Tavan Tablosu (`Tools/DevGuards/ratchet-baseline.json`):**

| İzlenen Metrik / Dosya | Faz 0 (Baseline) | Faz 1 | Faz 2 | Faz 3 | Faz 4 | Faz 5 (Final Kilit) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| `Stage1InteractivePlayController.cs` | `24.049` | `22.500` | `18.000` | `14.000` | `9.000` | **`<= 1.500`** |
| `Stage1RigidTimberBridge.cs` | `19.287` | `19.287` | `19.287` | `19.287` | `4.500` | **`<= 2.500`** |
| `Stage1RigidTimberBridge.UniversalPhysics.cs` | `3.684` | `3.684` | `3.684` | `3.684` | **`0`** *(silinir)* | **`0`** |
| `Stage1TimberSiteRigController.cs` | `10.996` | `10.500` | `10.000` | `3.500` | `2.500` | **`<= 1.500`** |
| `Stage1VisualHotbarAndInventoryUi.cs` | `8.490` | `4.500` | `4.200` | `3.500` | `3.000` | **`<= 2.500`** |
| `ReinforcedConcretePlanEmitter.cs` | `8.370` | `8.370` | `8.370` | `8.370` | `5.000` | **`<= 4.500`** |
| `Stage1HolsterAndBackpackController.cs` | `6.854` | `3.800` | `2.800` | `2.500` | `2.200` | **`<= 2.000`** |
| `Stage1TimberBlueprintPlannerController.cs` (+ `.ParametricArchitect.cs`) | `6.778` + `2.890` | `6.778` + `2.890` | `6.778` + `2.890` | `6.778` + `2.890` | `3.000` + `1.800` | **`<= 2.500` + `<= 1.500`** |
| `Stage1TimberInteriorController.cs` | `6.584` | `6.584` | `6.200` | `5.500` | `4.500` | **`<= 2.500`** |
| `Stage1CreatureSimulationBridge.cs` | `5.708` | `5.708` | `5.708` | `5.708` | `5.000` | **`<= 3.000`** |
| `InventoryItemKind` `switch` sayısı | `85` | `<= 25` | `<= 20` | `<= 15` | `<= 12` | **`<= 10`** |
| Runtime `PlayerPrefs.*` çağrısı | `74` | `74` | **`0`** | **`0`** | **`0`** | **`0`** |
| Harici `Physics.Raycast` (dunya etkilesim) | `28` | `28` | `<= 10` | `<= 8` | **`0`** | **`0`** |
| Yeni oluşturulan `.cs` dosya üst sınırı | `800` | `800` | `800` | `800` | `800` | **`<= 800`** |

### 8.2 Final Doğrulama Kapısı (Kural #4, #8, #12)
1. `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release` -> `%100 PASS`, `0 Warning`.
2. Unity 6 `script_recompile` -> `0 Error / 0 Warning`.
3. `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` -> `EXIT=0` (`DEC-05` `0 diff` + Ratchet PASS).
4. `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>` -> PASS.
5. **Bağımsız Taze Bağlamlı QA Denetmeni + Canlı PlayMode Playtest:** Tüm 7 bug (`Bug #1, #2, #3, #4, #5a, #5b, #6`) gerçek oyuncu tuş akışlarıyla (`[E]`, `[Shift+E]`, `[K]`, `[G]`, `[X]`, `[Q]`, `[B]`, `[Tab]`, `[F4]`, balyoz/kazma/TNT) doğrulanır, ekran görüntüleri incelenir ve `DURUM_VE_DEVIR.md` güncellenir.

---

## 9. `DEC-05` (6 Dondurulmuş Akışkan Dosyası = `0 diff`) Koruma Güvencesi

Aşağıdaki 6 dosya hiçbir fazda düzenlenmez, yeniden adlandırılmaz veya taşınmaz:
1. `Assets/_Stratocraft/Physics/Data/FluidCell16.cs`
2. `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`
3. `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`
4. `Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs`
5. `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs`
6. `Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader`

**Çift Katmanlı Kilitleme:**
- Katman 1: `Tools/DevGuards/verify-delivery.ps1` her teslimde `git diff --name-only` ve `git diff --cached --name-only` ile `0 diff` zorlar (`EXIT=1` ile reddeder).
- Katman 2: Faz 0'dan itibaren `ArchitectureFitnessTests.FrozenFluidFiles_Dec05_MustRemainUntouched()` `.NET 10` test koşumunda bu 6 dosyanın SHA-256 karmasını/git durumunu doğrular.

---

## 10. Riskler ve Azaltma Matrisi

| Risk | Etki | Olasılık | Azaltma ve Geri Alma (Mitigation) |
| :--- | :---: | :---: | :--- |
| **`InventoryItemKind` ve `RigidTimberPieceKind` taşınmasında Save/Load v6 binary kırılması** | Yüksek | Orta | `InventoryItemKind : byte` (`0..173`) ve `StructuralPieceKind : byte` (`0..18`, `TimberBrace = 5` dahil) sayısal değerleri eski Save/Load v6 ile **birebir** korunur; v6 `ConcreteElementLegacy (15)` okunurken `StructuralPieceSaveMigration.UpgradeFromSaveV6` ile deterministik olarak v7 (`21..25`) rollerine yükseltilir. |
| **Strangler Fig sırasında çift yol (eski + yeni) çakışması** | Yüksek | Orta | Her fazın `delete-old-path` listesi tamamlanmadan ve `scan-legacy-conflicts.ps1` sıfır sonuç vermeden faz kapatılmaz. |
| **`.asmdef` bölünmesinde `StandaloneCoreTests.csproj` derleme kopması** | Orta | Düşük | Her yeni `.asmdef` klasörü eklendiği commit'te `Stratocraft.StandaloneCoreTests.csproj` `<Compile Include>` listesine eklenir ve `dotnet test -c Release` anında koşulur. |
| **`supportCount == 0` koşulsuz çökmesinin sağlam yapılarda yanlış pozitif (false-positive) çökme üretmesi** | Yüksek | Orta | `VoxelGroundSupportQuery` `3x3` çok noktalı taban örneklemesi ve `0.25` eşiği kullanır; mevcut `StructuralDominoCollapseTests` + `UniversalPhysicsAndFasteningTests` (`795/795` test) regresyon kilidi olarak çalışır. |
| **Sıcak yollarda (InteractionRouter / ActionTrace / CatalogSearchBar) GC tahsisi sızıntısı** | Orta | Düşük | Tüm sıcak DTO'lar `readonly struct`, tüm tamponlar sabit dizili (`MaxDecisions=8`, `RingBuffer=1024`, `SearchBuffer=512`); PlayMode profiler kontrolünde `+0 B/kare` zorunludur. |
| **Kısmi `PlayerPrefs -> JSON` göçünde mevcut kullanıcı ayarlarının sıfırlanması** | Düşük | Düşük | `SettingsLegacyMigrator` yalnızca `UserSettingsConfig.json` yoksa tek seferlik okuma yapar ve atomik dosya yazımı (`AtomicSaveFileHelper`) ile kaydeder. |
