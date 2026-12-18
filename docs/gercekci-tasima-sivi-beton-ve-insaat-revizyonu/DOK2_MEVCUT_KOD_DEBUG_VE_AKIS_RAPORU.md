# DOK2 — Mevcut Kod Debug, 118 Eşya Envanter/Kütle Denetimi ve Akış Raporu

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - [DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)** *(Bu doküman)*
> - [DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - [DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## Yönetici Özeti

Bu rapor, Devir `#117` itibarıyla Stratocraft'ın **envanter/istif/taşıma ağırlığı**, **serbest/planlı çok ekollü inşaat akışı**, **`[F2]` aşama filtrelemesi**, **HUD yönlendirmesi** ve **16-bit sıvı/beton simülasyonu** kodlarının satır-satır teknik analizini sunar. Denetim sonucunda dört kritik yapısal açık tespit edilmiştir:

1. **Sıfır Envanter Kütle Cezası & Tonlarca Cep Yükü:** [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4489-L4496) yalnızca aktif el silahını, sabit `4.2f` kılıf ağırlığını, `BackpackSystem.StoredEquipment.Count * 2.5f` ekipman sayısını ve `ShoulderLogMassKg`'ı toplar. `InventoryUi.HotbarSlots` (9 yuva) ve `InventoryUi.BackpackSlots` (24 yuva) içindeki **118 `InventoryItemKind` yığınının oyuncunun hareket/stamina kütle yüküne katkısı `0.0 kg`'dır**. Tek bir yuvada `64x AshlarBlock` (~3.2 ton) veya `32x SteelHBeamColumn` (~6.4 ton) taşınabilmektedir.
2. **4 Yeni Ekran Görüntüsü Hatasının Doğrudan Kod Kök Nedenleri:**
   - Çimen üzerinde havada/yerde katı beton kutusu: [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14068-L14094) (`FreshConcreteBucket` kalıpsız ve sıvı akışsız `0.84×0.44×0.84 m` katı kutu yaratır).
   - Yerçekimine aykırı çapraz tuğla merdiveni / ayakta duran serbest kolonlar & **sıfır serbest hayalet önizleme**: [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14033-L14149) (`StaticAnchored` kilidi + `L14042` sabit merdiven ofseti) ve [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L1906-L1937) (yalnızca ahşap/mobilya kitleri önizlenir).
   - `[F2]` Aşama 3'te havada asılı duran betonarme/çelik tabliye donatıları ve üst kat elemanları: [SchoolStagingStageFilter.cs](../../Assets/_Stratocraft/Core/Construction/SchoolStagingStageFilter.cs#L83-L135) (`StoryIndex == 0` ve `Stage` filtresi eksikleri).
   - Betonarme ve Çelik yapılarda yanlış ahşap kütük ev HUD talimatları: [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2414-L2499) (`DagLayer` switch'i yalnızca `LogCabinNotched` kontrolü yapar).
3. **Anakronizmler:** İlkel/Ortaçağ + Arkanik Kristal evreninde `ToolConcreteVibrator` (elektrikli/mekanik vibratör), `PlywoodSheathingPanel` (`Plywood/OSB`), `TelescopicShoringProp` (modern teleskopik dikme), `ToolTorqueWrench` (modern tork anahtarı) ve `SlidingEarthFormwork`'un OSB bağımlılığı atmosferik bütünlüğü bozmaktadır.
4. **Sıvı Motoru Kısıtı:** [FluidCell16.cs](../../Assets/_Stratocraft/Physics/Data/FluidCell16.cs#L12-L33) içindeki 2-bit `FluidType` (`0=None, 1=Water, 2=Lava, 3=Acid`) tamamen doludur ve `1.0 m` voksel ızgarası C++20 dünya üreticisiyle bit-özdeştir. Su/Lav kodlarına dokunmak hem Regresyon riski taşır hem de `0.20–0.30 m` betonarme kalıp çözünürlüğüne uymaz; ancak mevcut [Stage1TimberSiteRigController.cs](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L21-L195) (`SiteMaterialPile`, `PulleyCraneKit`) ve [Stage1WheelbarrowController.cs](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs#L21-L106) lojistik altyapısı doğrudan kullanılabilir durumdadır.

---

## 1. Tam 118 Eşya Envanter, İstif ve Gerçekçilik Denetimi (`InventoryItemKind 1..118`)

### 1.1. Envanter Yuvaları, İstif Çözümleme Pipeline'ı ve Kapasite Mimari Analizi

Mevcut kodda eşya depolama ve istif sınırları **birbirinden kopuk üç ayrı katmanda** tanımlanmıştır:

1. **Runtime UI & Slot Dizileri ([Stage1VisualHotbarAndInventoryUi.cs](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L397-L412)):**
   - `HotbarSlotCount = 9` (alt kemer/kılıf yuvaları),
   - `BackpackSlotCount = 24` (`[I]` fiziksel kumaş çanta yuvaları),
   - `ChestSlotCount = 16` (sandık yuvaları),
   - `ArmorSlotCount = 4`, `AssemblyInputSlotCount = 3`, `CenterCraftSlotCount = 6` (`ClothMat`).
   - Çanta çekirdeği [TacticalClothBackpackSystem.cs](../../Assets/_Stratocraft/Inventory/Systems/TacticalClothBackpackSystem.cs#L18-L21) tarafında `MaxGridSlots = 36` ile ayrı bir buffer tutar; ancak aktif oyun akışı ağırlıklı olarak `InventoryUi.HotbarSlots[9]` ve `InventoryUi.BackpackSlots[24]` dizilerini kullanır.
2. **İstif Üst Sınırı Çözümleyicisi ([Stage1VisualHotbarAndInventoryUi.cs](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L593-L627) — `GetMaxStackCount`):**
   - Önce `L595-617` arasındaki sabit `if` zincirine bakar (`AshlarBlock/FiredBrick/RoofTile/AdobeBrick -> 64`, `FreshConcreteBucket/MortarBucket/RammedEarthMixBucket -> 16`, `PortlandCementBag/QuicklimePowder/SlakedLimePaste/CobMudBall/ChinkingMossClay -> 32`, `PlywoodSheathingPanel/SlidingEarthFormwork/SteelRebarBundle/TelescopicShoringProp/SteelAnchorBoltSet/SteelHBeamColumn/SteelGuyWireBrace/SteelXBraceAndDeck/GroovedTimberPost/TemporaryWoodBrace/GlassPane/FloorJoistIronStrap -> 32`, `WoodenArchCentering -> 8`, `PlaceableStoneKiln -> 2`).
   - Eşleşme yoksa `L619-625` üzerinden `VisualInventorySlot.MapToPhysicalArchetype` (`L286-312`, `s_KindToArchetypeLut` `L172-271`) ile `ModRegistry.Shared.TryGetProductByVanillaArchetype(...)` çağrısı yapar (`ModRegistry.cs:1588-1600`, `ResolveVanillaMaxStackSize`).
3. **Kayıt Dışı Özel Arketipler ([PhysicalItemMeshFactory.cs](../../Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs#L48-L72) vs [ModRegistry.cs](../../Assets/_Stratocraft/Core/Modding/ModRegistry.cs#L1607-L1670)):**
   - `PhysicalItemArchetype` enum'u ([PhysicalItemShapeDna.cs](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs#L10-L79)) `0..65` arası değerleri içerir ve `ModRegistry.s_RemainingArchetypeSpecs` yalnızca `0..65` aralığını kaydeder (`CarpentryKitCrate = 62`, `WoodenDowelPegPin = 63`, `WroughtIronNailPin = 64`, `BentIronNailPin = 65`).
   - Buna karşın `PhysicalItemMeshFactory.cs:48-72`, `66..88` arası **19 yeni inşaat eşyasını** (`AshlarBlockItem = 66` ... `CementClinkerItem = 88`) yalnızca görsel sabit olarak tanımlar; bu ID'ler `ModRegistry` içinde kayıtlı değildir. Dolayısıyla bu eşyaların `ModRegistry` üzerinde `MassKg` veya `CompiledProductRecord` kartı **yoktur**!
   - Ayrıca `PrepareConstructionSitePadAndKit` ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14701-L14802)) ve `SpawnStockedSiteSupplyChest` (`L15077-L15147`) `EnsureInvCount` ile envantere birden fazla yuvaya bölerek `128x AshlarBlock`, `128x FiredBrick`, `96x FreshConcreteBucket`, `64x SteelHBeamColumn`, `64x SteelRebarBundle`, `128x TimberPlank` basmaktadır.

### 1.2. Tüm 118 Eşyanın Eksiksiz Kütle ve İstif Denetim Tablosu (`InventoryItemKind 1..118` + Planlanan Yeni Eşyalar)

> **Not:**
> - Bu tabloda `InventoryItemKind` ([Stage1VisualHotbarAndInventoryUi.cs](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L20-L145)) içindeki **1..118 arası her bir enum girdisi tekil satırda** denetlenmiştir; hiçbir ID birleştirilmemiştir.
> - `Mevcut MaxStack`: `GetMaxStackCount` (`L593-627`) ve `ResolveVanillaMaxStackSize` ([ModRegistry.cs](../../Assets/_Stratocraft/Core/Modding/ModRegistry.cs#L1588-L1600)) üzerinden okunan fiilî çalışma zamanı tavanıdır.
> - `Mevcut InventoryKg`: [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4489-L4496) içindeki `equippedMass` hesabına Hotbar/Çanta yuvasının yaptığı gerçek katkıdır (**tüm Hotbar[9] ve Backpack[24] yığınları için `0.0 kg`**; yalnızca elde çekili `ActiveHolsterSlot 1..4`, sabit `4.2f * 0.55f` kılıf tabanı, `StoredEquipment.Count * 2.5f * 0.65f` ve `ShoulderLogMassKg` toplanır).
> - `ModRegistry Mass`: [ModRegistry.cs](../../Assets/_Stratocraft/Core/Modding/ModRegistry.cs#L655-L1705) kart kütlesini; `Tahmini Gerçek kg` fiziksel boyut/yoğunluk bazlı mühendislik hedefini; `1 Yuva Max Yük` ise `MaxStack × Tahmini Gerçek kg` değerini gösterir.

#### A. Silahlar, Zırhlar, Araçlar ve Genel Hayatta Kalma Eşyaları (`1..62`)

| ID | `InventoryItemKind` | Arketip / Kart (`LUT` / `ModRegistry`) | Mevcut `MaxStack` | Mevcut `InventoryKg` (Çanta/Hotbar) | `ModRegistry` `MassKg` | Tahmini Gerçek (kg/adet) | 1 Yuva Max Yük | Fiziksel Gerçekçilik Yargısı |
|---:|---|---|---:|---:|---:|---:|---:|---|
| 1 | `WeaponSword` | `None` / `ToolPrimitiveKnife` (`36`, `SubId=1`) | `1` | `0.0 kg` (yalnızca `ActiveHolsterSlot=1` çekiliyken `1.85 kg`) | `0.48` (T1) / Yok | `1.40` | `1.4 kg` | Makul tekil silah; çantadayken `0 kg` olması düzeltilmeli |
| 2 | `ToolPickaxe` | `None` / `ToolPrimitivePickaxe` (`35`, `SubId=1`) | `1` | `0.0 kg` (kılıfta `2.40 kg`) | `1.85` (T1) / Yok | `2.20` | `2.2 kg` | Makul tekil alet; demir/taş `MassKg` netleştirilmeli |
| 3 | `ToolAxe` | `None` / `ToolPrimitiveAxe` (`34`, `SubId=1`) | `1` | `0.0 kg` (kılıfta `2.10 kg`) | `1.65` (T1) / Yok | `1.90` | `1.9 kg` | Makul tekil alet |
| 4 | `ToolMicroChisel` | `None` (`LUT[4]=None`) | `1` | `0.0 kg` | Yok | `0.40` | `0.4 kg` | Kütle kartı eksik; tekil makul |
| 5 | `ToolFluidFlask` | `None` (`L596: subId==0 ? 4 : 1`) | `4` (boş) / `1` (dolu) | `0.0 kg` | Yok | `0.30` / `1.30` | `1.2–1.3 kg` | Makul (boş=4, dolu=1 doğru kural) |
| 6 | `VoxelBlock` | `ArchitecturalBlock` (`0`) / `SplitFirewood` (`2`) / `Quartz` (`7`) | `64` (`ResolveVanilla=64`) | `0.0 kg` | `18.0` / `1.2` / `0.85` | `50.0–2500.0` (1m³) | **`3.200–160.000 kg`** | **KRİTİK GERÇEKDIŞI:** 1m³ tam voksel blok cep yığınında 64 adet! |
| 7 | `OreChunk` | `OreBearingRock` (`8`) / `QuartzCrystalCluster` (`7`) | `64` | `0.0 kg` | `2.40` / `0.85` | `2.50` | **`160.0 kg`** | **YÜKSEK:** Tek yuva 160 kg kaya; kütle cezasına dahil edilmeli (`8–12` makul) |
| 8 | `MetalIngot` | `MetalIngotBar` (`31`) | `64` | `0.0 kg` | `2.90` | `2.90` | **`185.6 kg`** | **YÜKSEK:** 64 külçe ~186 kg (`8–12` makul) |
| 9 | `RoughStoneChunk` | `RoughStone` (`5`) | `64` | `0.0 kg` | `18.0` | `18.00` | **`1.152 kg` (1.15 t)** | **KRİTİK GERÇEKDIŞI:** Kartta `18 kg/adet`, yığında 64 adet = 1.15 ton! (`2–3` kucak/sırt veya el arabası) |
| 10 | `LooseDirtClod` | `DirtClod` (`9`) | `64` | `0.0 kg` | `1.10` | `1.50` | `96.0 kg` | Yüksek; hafriyat toprağı yığın yerine şantiye moloz yığını (`SpoilPile`)/el arabasıyla taşınmalı |
| 11 | `SplitFirewood` | `SplitFirewood` (`2`) | `64` | `0.0 kg` | `1.20` | `1.20` | `76.8 kg` | Yüksek (`12–16` kucak sınırı olmalı) |
| 12 | `Stick` | `NaturalStick` (`1`) | `64` | `0.0 kg` | `0.35` | `0.35` | `22.4 kg` | Orta (kütle cezasıyla `24–32` makul) |
| 13 | `ArmorHelmet` | `None` (`LUT[13]=None`) | `1` | `0.0 kg` (`StoredEquipment` dışıysa) | Yok | `2.50` | `2.5 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 14 | `ArmorChestplate` | `None` (`LUT[14]=None`) | `1` | `0.0 kg` | Yok | `11.00` | `11.0 kg` | Tekil makul; zırh kütlesi gerçekçi olarak ağır (`8–12 kg`) olmalı |
| 15 | `ArmorVambrace` | `None` (`LUT[15]=None`) | `1` | `0.0 kg` | Yok | `2.20` | `2.2 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 16 | `ArmorGreaves` | `None` (`LUT[16]=None`) | `1` | `0.0 kg` | Yok | `4.50` | `4.5 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 17 | `PotionHealth` | `None` (`L598: 8`) | `8` | `0.0 kg` | Yok | `0.25` | `2.0 kg` | Makul (küçük iksir şişeleri) |
| 18 | `PotionStamina` | `None` (`L598: 8`) | `8` | `0.0 kg` | Yok | `0.25` | `2.0 kg` | Makul |
| 19 | `MedicalBandage` | `None` (`L600: 12`) | `12` | `0.0 kg` | Yok | `0.10` | `1.2 kg` | Makul |
| 20 | `FoodCookedMeat` | `CookedMeatCut` (`17`) | `64` | `0.0 kg` | `0.55` | `0.55` | `35.2 kg` | Biraz yüksek (`8–16` porsiyon makul) |
| 21 | `FoodWildBerries` | `WildBerryCluster` (`19`) / `MilledFlour` (`46`) | `64` | `0.0 kg` | `0.18` | `0.18` | `11.5 kg` | Makul (`24–32` ideal) |
| 22 | `FoodCleanWater` | `None` (`L598: 8`) | `8` | `0.0 kg` | Yok | `0.80` | `6.4 kg` | Makul |
| 23 | `PlaceableCampfire` | `None` (`L601: 4`) | `4` | `0.0 kg` | `45.0` (`station_campfire`) | `15.00–45.00` | **`60–180 kg`** | **GERÇEKDIŞI:** 4 adet taş kamp ocağı cepte (`1` veya sahada örülmeli) |
| 24 | `ToolFluidBucket` | `None` (`L597: subId==0 ? 2 : 1`) | `2` (boş) / `1` (dolu) | `0.0 kg` | Yok | `2.00` / `14.00` | `14.0 kg` | Kova kuralı doğru (`dolu=1`), ancak **Beton/Harç kovalarının `16` istiflenmesiyle çelişiyor!** |
| 25 | `ToolFluidCauldron` | `None` (`LUT[25]=None`) | `1` | `0.0 kg` | Yok | `8.00` | `8.0 kg` | Tekil makul; envanterde ağırlık eklenmeli |
| 26 | `FlintStone` | `FlintStone` (`6`) | `64` | `0.0 kg` | `0.45` | `0.45` | `28.8 kg` | Kabul edilebilir (`24–32` makul) |
| 27 | `PlantFiber` | `PlantFiber` (`4`) | `64` | `0.0 kg` | `0.15` | `0.15` | `9.6 kg` | Makul |
| 28 | `KnappedAxeHead` | `KnappedAxeHead` (`12`) | `64` | `0.0 kg` | `0.95` | `0.95` | **`60.8 kg`** | Yüksek (`8–12` makul) |
| 29 | `KnappedPickaxeHead` | `KnappedPickaxeHead` (`13`) | `64` | `0.0 kg` | `1.05` | `1.05` | **`67.2 kg`** | Yüksek (`8–12` makul) |
| 30 | `KnappedKnifeBlade` | `KnappedKnifeBlade` (`14`) | `64` | `0.0 kg` | `0.35` | `0.35` | `22.4 kg` | Orta (`16` makul) |
| 31 | `PlaceableStoneKiln` | `None` (`L603: 2`) | `2` | `0.0 kg` | `320.0` (`station_lime_brick_kiln`) | `150.00–320.00` | **`300–640 kg`** | **KRİTİK GERÇEKDIŞI:** 2 adet 320 kg taş fırın cepte! Yerinde taş/tuğla ile inşa edilmeli |
| 32 | `LeafPile` | `LeafPile` (`3`) | `64` | `0.0 kg` | `0.25` | `0.25` | `16.0 kg` | Hacimli ama hafif; kütle uyumlu |
| 33 | `ClayLump` | `ClayLump` (`11`) | `64` | `0.0 kg` | `1.25` | `1.25` | **`80.0 kg`** | Yüksek (`16` makul; toplu taşıma el arabasıyla) |
| 34 | `SandPile` | `SandMound` (`10`) | `64` | `0.0 kg` | `1.35` | `1.50` | **`96.0 kg`** | Yüksek (`16` makul; el arabasıyla toplu) |
| 35 | `KnappedHammerHead` | `KnappedHammerHead` (`15`) | `64` | `0.0 kg` | `1.25` | `1.25` | **`80.0 kg`** | Yüksek (`8–12` makul) |
| 36 | `ToolStoneHammer` | `ToolPrimitiveHammer` (`37`) | `1` | `0.0 kg` | `1.95` | `1.95` | `1.95 kg` | Makul tekil alet |
| 37 | `FoodRawMeat` | `RawMeatCut` (`16`) | `64` | `0.0 kg` | `0.65` | `0.65` | `41.6 kg` | Yüksek (`8–16` makul) |
| 38 | `FoodBurntMeat` | `BurntCharredMeat` (`18`) | `64` | `0.0 kg` | `0.40` | `0.40` | `25.6 kg` | Orta (`16` makul) |
| 39 | `RawHide` | `RawHideRoll` (`20`) | `64` | `0.0 kg` | `1.40` | `1.40` | **`89.6 kg`** | Yüksek (`8–12` rulo makul) |
| 40 | `CharcoalChunk` | `CharcoalChunk` (`21`) | `64` | `0.0 kg` | `0.45` | `0.45` | `28.8 kg` | Kabul edilebilir (`32` makul) |
| 41 | `RoastedOreChunk` | `RoastedCrackedOre` (`22`) | `64` | `0.0 kg` | `1.85` | `1.85` | **`118.4 kg`** | **YÜKSEK:** 64 kavrulmuş cevher = 118 kg (`12` makul) |
| 42 | `CrushedOrePowder` | `CrushedOreGravel` (`23`) / `Flux` (`48`) | `64` | `0.0 kg` | `1.60` / `1.00` | `1.20` | **`76.8 kg`** | Yüksek (`16` makul) |
| 43 | `ClayTuyerePipe` | `ClayTuyerePipe` (`24`) | `64` | `0.0 kg` | `2.60` | `2.60` | **`166.4 kg`** | **GERÇEKDIŞI + KIRILGAN:** 64 pişmiş seramik tüyer borusu = 166 kg (`2–4` / hasır sandık) |
| 44 | `LeatherBellows` | `LeatherBellows` (`26`) | `1` | `0.0 kg` | `3.40` | `3.40` | `3.4 kg` | Makul tekil eşya |
| 45 | `ClayCruciblePot` | `ClayCruciblePot` (`25`) | `64` | `0.0 kg` | `2.20` | `2.20` | **`140.8 kg`** | **GERÇEKDIŞI + KIRILGAN:** 64 seramik pota cepte (`2–4` / hasır sandık) |
| 46 | `IronBloomSponge` | `IronBloomSponge` (`27`) | `64` | `0.0 kg` | `4.80` | `4.80` | **`307.2 kg`** | **GERÇEKDIŞI:** 64 demir süngeri = 307 kg (`4` makul) |
| 47 | `WroughtIronBar` | `WroughtIronBar` (`28`) | `64` | `0.0 kg` | `3.20` | `3.20` | **`204.8 kg`** | **GERÇEKDIŞI:** 64 dövme demir çubuk = 205 kg (`6–8` makul) |
| 48 | `SlagShard` | `SlagGlassShard` (`29`) | `64` | `0.0 kg` | `0.55` | `0.55` | `35.2 kg` | Orta (`24–32` makul) |
| 49 | `WoodenWheel` | `WoodenWheel` (`30`) | `8` (`ModRegistry=8`) | `0.0 kg` | `7.50` | `7.50` | **`60.0 kg`** | Ağır/hacimli (`0.76m` tekerlek × 8 cepte; `1–2` makul) |
| 50 | `ResonanceCrystal` | `QuartzCrystalCluster` (`7`) | `64` | `0.0 kg` | `0.85` | `0.85` | `54.4 kg` | Orta (`16` makul) |
| 51 | `WindmillSailPanel` | `WindmillSailPanel` (`44`) | `1` (`ModRegistry=1`) | `0.0 kg` | `6.20` | `6.20` | `6.2 kg` | Makul (`2.10 m` yelken kanadı = 1) |
| 52 | `WildGrainBundle` | `WildGrainBundle` (`45`) | `64` | `0.0 kg` | `0.75` | `0.75` | `48.0 kg` | Hacimli (`16–24` makul) |
| 53 | `MilledFlour` | `MilledFlour` (`46`) | `64` | `0.0 kg` | `1.00` | `1.00` | `64.0 kg` | Orta (`16–24` makul) |
| 54 | `CrushedFluxPowder` | `CrushedFluxPowder` (`48`) | `64` | `0.0 kg` | `1.00` | `1.00` | `64.0 kg` | Orta (`16–24` makul) |
| 55 | `WovenClothTunic` | `WovenClothTunic` (`49`) | `1` | `0.0 kg` | `1.30` | `1.30` | `1.3 kg` | Makul tekil giysi |
| 56 | `OiledLeatherWindbreaker` | `OiledLeatherWindbreaker` (`50`) | `1` | `0.0 kg` | `2.10` | `2.10` | `2.1 kg` | Makul tekil giysi |
| 57 | `HeavyFurWinterParka` | `HeavyFurWinterParka` (`51`) | `1` | `0.0 kg` | `3.10` | `3.10` | `3.1 kg` | Makul tekil giysi |
| 58 | `FurLinedWinterBoots` | `FurLinedWinterBoots` (`52`) | `1` | `0.0 kg` | `1.40` | `1.40` | `1.4 kg` | Makul tekil giysi |
| 59 | `WeaponKatana` | `None` (`LUT[59]=None`) | `1` | `0.0 kg` (kılıfta `1.85 kg`) | Yok | `1.30` | `1.3 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 60 | `WeaponGreatsword` | `None` (`LUT[60]=None`) | `1` | `0.0 kg` (kılıfta `2.4+ kg`) | Yok | `3.20` | `3.2 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 61 | `WeaponRapier` | `None` (`LUT[61]=None`) | `1` | `0.0 kg` | Yok | `1.10` | `1.1 kg` | Tekil makul; envanter ağırlık kartı eksik |
| 62 | `ScrollMartialStance` | `None` (`L601: 4`) | `4` | `0.0 kg` | Yok | `0.15` | `0.6 kg` | Makul |

#### B. İnşaat Hammaddeleri, Bağlayıcılar, Aletler, Kalıplar, Çelik & Betonarme Eşyaları (`63..118`)

| ID | `InventoryItemKind` | Arketip / Kart (`ModRegistry` / `MeshFactory`) | Mevcut `MaxStack` | Mevcut `InventoryKg` (Çanta/Hotbar) | `ModRegistry` `MassKg` | Tahmini Gerçek (kg/adet) | 1 Yuva Max Yük | Fiziksel Gerçekçilik Yargısı |
|---:|---|---|---:|---:|---:|---:|---:|---|
| 63 | `LogDebarked` | `SplitFirewood` (`2`) *(yanlış arketip!)* | **`64`** | `0.0 kg` *(yalnız omuzda `12..68 kg`)* | `1.20` *(odun parça kütlesi)* | **`48.00`** (`2.2m` kütük) | **`3.072 kg` (3.07 t)** | **KRİTİK GERÇEKDIŞI:** Tam boy soyulmuş kütük `SplitFirewood`'a eşlenmiş, cepte 64 adet! Cepte `0` (omuzda `1`, kütük arabasında `3`) olmalı |
| 64 | `TimberPlank` | `TimberPlankBoard` (`59`) | **`32`** | `0.0 kg` *(yalnız omuzda taşınırsa)* | `11.50` | `11.50` (`2.2m` kalas) | **`368.0 kg`** | **GERÇEKDIŞI:** 32 adet 2.2m kalas cepte (`368 kg`); cepte max `2–3` veya omuz/araba/palet |
| 65 | `TimberBeam` | `SplitFirewood` (`2`) *(yanlış arketip!)* | **`64`** | `0.0 kg` | `1.20` *(yanlış)* | **`50.00`** (`2.8m` kiriş) | **`3.200 kg` (3.20 t)** | **KRİTİK GERÇEKDIŞI:** Yapısal ahşap kiriş `64` istifleniyor! Cepte `0` (omuz `1` / araba `3`) olmalı |
| 66 | `WattlePanel` | `WattleWeavePanel` (`60`) | **`8`** | `0.0 kg` | `9.80` | `10.00` (`1.4×1.8m`) | **`80.0 kg`** | **GERÇEKDIŞI:** 8 adet `1.4×1.8 m` duvar paneli cepte (`1–2` elde/araba) |
| 67 | `AdobeBrick` | `ArchitecturalBlock` (`0`) | **`64`** (`L604`) | `0.0 kg` | `18.00` | `7.00` | **`448.0 kg`** | **GERÇEKDIŞI:** 64 kerpiç tuğla tek cepte ~448 kg (`6–8` veya hod/el arabası) |
| 68 | `ChinkingMossClay` | `ClayLump` (`11`) | **`32`** (`L607`) | `0.0 kg` | `1.25` | `3.50` | **`112.0 kg`** | Yüksek (`6–8` makul) |
| 69 | `LimestoneChunk` | `RoughStone` (`5`) | **`64`** | `0.0 kg` | `18.00` | `18.00` | **`1.152 kg` (1.15 t)** | **KRİTİK GERÇEKDIŞI:** 64 kireçtaşı = 1.15 ton (`2` kucak / el arabası) |
| 70 | `QuicklimePowder` | `LimePasteBucket` (`58`) | **`32`** (`L606`, `ModRegistry=8` ezilmiş) | `0.0 kg` | `6.50` | `10.00` | **`320.0 kg`** | **GERÇEKDIŞI + YAĞMUR RİSKİ:** 32 torba/kova sönmemiş kireç cepte; yağmurda söner/ısınır! |
| 71 | `SlakedLimePaste` | `LimePasteBucket` (`58`) | **`32`** (`L606`, `ModRegistry=8` ezilmiş) | `0.0 kg` | `6.50` | `12.00` | **`384.0 kg`** | **GERÇEKDIŞI:** 32 kova sönmüş kireç macunu cepte (`1–2` kova elde/el arabası) |
| 72 | `MortarBucket` | `MortarBucketItem` (`72` — kayıt dışı) | **`16`** (`L605`) | `0.0 kg` | Yok | `20.00` | **`320.0 kg`** | **GERÇEKDIŞI + POT-LİFE YOK:** 16 dolu harç kovası cepte! (`ToolFluidBucket` dolu=1 iken!) |
| 73 | `AshlarBlock` | `AshlarBlockItem` (`66` — kayıt dışı) | **`64`** (`L604`) | `0.0 kg` | Yok | **`45.00`** (`0.50×0.25×0.25m` kesme taş) | **`2.880 kg` (2.88 t)** | **KRİTİK GERÇEKDIŞI:** 1 yuva = 2.88 ton kesme taş! (`PrepareConstructionSitePadAndKit` 128 adet basıyor!) |
| 74 | `FiredBrick` | `FiredBrickItem` (`67` — kayıt dışı) | **`64`** (`L604`) | `0.0 kg` | Yok | `3.20` | **`204.8 kg`** | **GERÇEKDIŞI:** 64 pişmiş tuğla tek cepte ~205 kg (`6–8` elde / `12` BrickHod / `36` el arabası) |
| 75 | `RoofTile` | `RoofTileItem` (`68` — kayıt dışı) | **`64`** (`L604`) | `0.0 kg` | Yok | `3.20` | **`204.8 kg`** | **GERÇEKDIŞI + KIRILGAN:** 64 kil kiremit cepte ~205 kg (`6–8` / hasır sandık) |
| 76 | `IronHardware` | `WroughtIronBar` (`28`) | **`64`** | `0.0 kg` | `3.20` | `1.20` | `76.8 kg` | Yüksek (`12–16` menteşe/kenet seti makul) |
| 77 | `GlassPane` | `ArchitecturalBlock` (`0`) | **`32`** (`L613`) | `0.0 kg` | `18.00` *(yanlış)* | `6.00` (kurşunlu cam) | **`192.0 kg`** | **GERÇEKDIŞI + KIRILGAN:** 32 cam pencere levhası cepte; darbe/düşme kırılması yok! |
| 78 | `ThatchBundle` | `ThatchRoofBundle` (`61`) | **`32`** | `0.0 kg` | `4.20` | `4.20` | **`134.4 kg`** | Yüksek (hacimli çatı demeti; `4–6` kucak) |
| 79 | `WoodShingle` | `SplitFirewood` (`2`) | **`64`** | `0.0 kg` | `1.20` | `0.60` | `38.4 kg` | Orta (`16` deste makul) |
| 80 | `ToolTrowel` | `ToolTrowel` (`55`) | `1` | `0.0 kg` | `0.55` | `0.55` | `0.55 kg` | Makul tekil alet |
| 81 | `ToolChalkLine` | `ToolChalkLineItem` (`70` — kayıt dışı) | `1` | `0.0 kg` | Yok | `0.60` | `0.6 kg` | Kütle kartı eksik; tekil makul |
| 82 | `ToolHandSaw` | `ToolHandSaw` (`53`) | `1` | `0.0 kg` | `1.25` | `1.25` | `1.25 kg` | Makul tekil alet |
| 83 | `ToolMasonChisel` | `ToolMasonChiselItem` (`69` — kayıt dışı) | `1` | `0.0 kg` | Yok | `0.90` | `0.9 kg` | Kütle kartı eksik; tekil makul |
| 84 | `ToolAdze` | `ToolAdze` (`54`) | `1` | `0.0 kg` | `1.55` | `1.55` | `1.55 kg` | Makul tekil alet |
| 85 | `RopeAndPulley` | `WoodenWheel` (`30`) | `8` | `0.0 kg` | `7.50` | `6.00` | `48.0 kg` | Yüksek (`1–2` makul) |
| 86 | `ModularScaffoldingKit` | `ArchitecturalBlock` (`0`) | **`64`** (`ResolveVanilla=64`!) | `0.0 kg` | `18.00` | **`65.00`** (`2×2×2m` iskele) | **`4.160 kg` (4.16 t)** | **KRİTİK GERÇEKDIŞI:** `LUT[86]=ArchitecturalBlock` yüzünden `MaxStack=64`! (`1` veya sahada kurulum) |
| 87 | `PulleyCraneKit` | `ArchitecturalBlock` (`0`) | **`64`** (`ResolveVanilla=64`!) | `0.0 kg` | `18.00` | **`140.00`** (14m vinç kiti) | **`8.960 kg` (8.96 t)** | **KRİTİK GERÇEKDIŞI:** Tek yuvada 64 adet 14m vinç = 8.96 ton! |
| 88 | `DoorKit` | `CarpentryKitCrate` (`62`) | `1` | `0.0 kg` | `12.0` (`26.0` fixture) | `26.00` | `26.0 kg` | `MaxStack=1` ama cepte ağırlık `0 kg`! (Elde/omuzda taşınmalı) |
| 89 | `WindowKit` | `CarpentryKitCrate` (`62`) | `1` | `0.0 kg` | `12.0` (`9.5` fixture) | `12.00` | `12.0 kg` | `MaxStack=1` ama cepte ağırlık `0 kg` |
| 90 | `StairKit` | `CarpentryKitCrate` (`62`) | `1` | `0.0 kg` | `12.0` (`95.0` fixture) | **`95.00`** | `95.0 kg` | **GERÇEKDIŞI:** 95 kg hazır merdiven kiti cepte! Yerinde kiriş/basamakla kurulmalı |
| 91 | `FireplaceChimneyKit` | `CarpentryKitCrate` (`62`) | `1` | `0.0 kg` | `12.00` | **`180.00`** (taş şömine+baca) | `180.0 kg` | **GERÇEKDIŞI:** 180 kg taş şömine cepte! Yerinde taş+harçla örülmeli |
| 92 | `InteriorFurnitureKit` | `CarpentryKitCrate` (`62`) | `1` | `0.0 kg` | `12.0` (`1.8–115`) | `34.00–115.00` | `34–115 kg` | **GERÇEKDIŞI:** 115 kg mekanik hızar dahil cepte `0 kg`! |
| 93 | `ToolShovel` | `ToolPrimitivePickaxe` (`35`) | `1` | `0.0 kg` | `1.85` | `2.00` | `2.0 kg` | Makul tekil alet |
| 94 | `ToolEarthTamper` | `ToolPrimitiveHammer` (`37`) | `1` | `0.0 kg` | `1.95` | `6.50` | `6.5 kg` | Makul tekil alet (kart `MassKg` 6.5'e güncellenmeli) |
| 95 | `ToolPlumbAndLevel` | `ToolPlumbAndLevelItem` (`71` — kayıt dışı) | `1` | `0.0 kg` | Yok | `0.80` | `0.8 kg` | Kütle kartı eksik; tekil makul |
| 96 | `WoodenStake` | `WoodenWedgeStake` (`56`) | **`64`** | `0.0 kg` | `1.10` | `1.10` | `70.4 kg` | Yüksek (`12–16` makul) |
| 97 | `WoodenDowelPeg` | `WoodenDowelPegPin` (`63`) | `128` | `0.0 kg` | `0.08` | `0.08` | `10.2 kg` | Makul (küçük ahşap kavela) |
| 98 | `TemporaryWoodBrace` | `SplitFirewood` (`2`) | **`32`** (`L612`) | `0.0 kg` | `1.20` | **`14.00`** (45° payanda) | **`448.0 kg`** | **GERÇEKDIŞI:** 32 payanda = 448 kg (`2` elde / el arabası) |
| 99 | `CobMudBall` | `CobPlasterBall` (`57`) | **`32`** (`L607`, `ModRegistry=64` ezilmiş) | `0.0 kg` | `14.00` | `6.00` | **`192.0 kg`** | **GERÇEKDIŞI:** 32 çamur/cob topu cepte (`4–6` veya kova/tekne) |
| 100 | `RammedEarthMixBucket` | `RammedEarthMixBucketItem` (`73` — kayıt dışı) | **`16`** (`L605`) | `0.0 kg` | Yok | `22.00` | **`352.0 kg`** | **GERÇEKDIŞI:** 16 kova sıkıştırılmış toprak cepte (`1` elde / el arabası `6`) |
| 101 | `GroovedTimberPost` | `SplitFirewood` (`2`) | **`32`** (`L612`) | `0.0 kg` | `1.20` | **`55.00`** (2.8–3.4m oluklu direk) | **`1.760 kg` (1.76 t)** | **KRİTİK GERÇEKDIŞI:** 32 oluklu dikey kütük direği cepte (~1.76 ton)! |
| 102 | `PlywoodSheathingPanel` | `PlywoodSheathingPanelItem` (`86` — kayıt dışı) | **`32`** (`L608`) | `0.0 kg` | Yok | `18.00` (`1.2×2.4m`) | **`576.0 kg`** | **KRİTİK GERÇEKDIŞI + ANAKRONİZM:** 32 OSB/kontrplak levha cepte! (`TimberFormworkBoard` ile değişmeli) |
| 103 | `WoodenArchCentering` | `WoodenArchCenteringItem` (`74` — kayıt dışı) | **`8`** (`L614`) | `0.0 kg` | Yok | `35.00` (kemer iskelesi) | **`280.0 kg`** | **GERÇEKDIŞI:** 8 adet tam boy ahşap kemer kalıbı cepte (`1` elde / araba) |
| 104 | `SlidingEarthFormwork` | `SlidingEarthFormworkItem` (`87` — kayıt dışı) | **`32`** (`L608`) | `0.0 kg` | Yok | `40.00` (kayar kalıp) | **`1.280 kg` (1.28 t)** | **KRİTİK GERÇEKDIŞI:** 32 adet kayar kalıp paneli = 1.28 ton (`1` elde / el arabası) |
| 105 | `FloorJoistIronStrap` | `FloorJoistIronStrapItem` (`75` — kayıt dışı) | **`32`** (`L613`) | `0.0 kg` | Yok | `2.50` | `80.0 kg` | Yüksek (`8` makul) |
| 106 | `PortlandCementBag` | `PortlandCementBagItem` (`76` — kayıt dışı) | **`32`** (`L606`) | `0.0 kg` | Yok | **`40.00`** (40–50 kg çimento çuvalı) | **`1.280 kg` (1.28 t)** | **KRİTİK GERÇEKDIŞI + YAĞMUR RİSKİ:** 32 torba çimento cepte (~1.28 ton)! (`1` omuz / `4` el arabası) |
| 107 | `FreshConcreteBucket` | `FreshConcreteBucketItem` (`77` — kayıt dışı) | **`16`** (`L605`) | `0.0 kg` | Yok | **`22.00`** (10L taze beton + kova) | **`352.0 kg`** | **KRİTİK GERÇEKDIŞI:** 16 kova sıvı beton cepte (`1–2` elde, pot-life ve yıkama eksik!) |
| 108 | `SteelRebarBundle` | `SteelRebarBundleItem` (`78` — kayıt dışı) | **`32`** (`L609`) | `0.0 kg` | Yok | **`45.00`** (donatı demeti/kafes) | **`1.440 kg` (1.44 t)** | **KRİTİK GERÇEKDIŞI:** 32 demir donatı paketi = 1.44 ton (`1` omuz / `4` araba) |
| 109 | `TelescopicShoringProp` | `TelescopicShoringPropItem` (`79` — kayıt dışı) | **`32`** (`L609`) | `0.0 kg` | Yok | `22.00` (teleskopik dikme) | **`704.0 kg`** | **KRİTİK GERÇEKDIŞI + ANAKRONİZM:** 32 adet modern teleskopik dikme cepte! (`TimberWedgeShoringProp` / `IronScrewJackProp`) |
| 110 | `SteelAnchorBoltSet` | `SteelAnchorBoltSetItem` (`80` — kayıt dışı) | **`32`** (`L610`) | `0.0 kg` | Yok | `4.50` | **`144.0 kg`** | Yüksek (`4–6` makul) |
| 111 | `SteelHBeamColumn` | `SteelHBeamColumnItem` (`81` — kayıt dışı) | **`32`** (`L610`) | `0.0 kg` | Yok | **`200.00`** (3m H-profil çelik kolon) | **`6.400 kg` (6.40 t)** | **KRİTİK GERÇEKDIŞI:** Tek bir yuvada **6.4 TON** yapısal H-profil çelik kolon! Cepte `0` (vinç / ağır araba) |
| 112 | `SteelGuyWireBrace` | `SteelGuyWireBraceItem` (`82` — kayıt dışı) | **`32`** (`L611`) | `0.0 kg` | Yok | `8.00` | **`256.0 kg`** | **GERÇEKDIŞI:** 32 çelik halat gergi seti (`2` makul) |
| 113 | `SteelXBraceAndDeck` | `SteelXBraceAndDeckItem` (`83` — kayıt dışı) | **`32`** (`L611`) | `0.0 kg` | Yok | **`65.00`** (X-çapraz + trapez sac) | **`2.080 kg` (2.08 t)** | **KRİTİK GERÇEKDIŞI:** 32 adet trapez sac/X-çapraz = 2.08 ton! Cepte `0` (araba/vinç/palet) |
| 114 | `ToolConcreteVibrator` | `ToolConcreteVibratorItem` (`84` — kayıt dışı) | `1` | `0.0 kg` | Yok | `7.50` | `7.5 kg` | **ANAKRONİZM** (bkz. §1.4 — yerine `IronTampingRod` + `WoodenFormworkMallet` + `ResonanceCompactionStaff`) |
| 115 | `ToolTorqueWrench` | `ToolTorqueWrenchItem` (`85` — kayıt dışı) | `1` | `0.0 kg` | Yok | `3.50` | `3.5 kg` | **ANAKRONİZM** (bkz. §1.4 — yerine `BlacksmithBoxSpannerAndDriftPin`) |
| 116 | `WroughtIronNail` | `WroughtIronNailPin` (`64`) | `256` | `0.0 kg` | `0.04` | `0.04` | `10.2 kg` | Makul (`128–256` küçük dövme çivi) |
| 117 | `BentIronNail` | `BentIronNailPin` (`65`) | `256` | `0.0 kg` | `0.04` | `0.04` | `10.2 kg` | Makul (`128–256` eğilmiş çivi) |
| 118 | `SimpleWoodenLadder` | `CarpentryKitCrate` (`62`) | `4` (`L602`) | `0.0 kg` | `12.0` (`18.0` gerçek) | `18.00` (`3.40 m` merdiven) | **`72.0 kg`** | **GERÇEKDIŞI:** 4 adet 3.40m merdiven cepte (`1` elde/omuzda veya araba) |

> **Özet Aşırılık Hesabı:** Yalnızca 24 sırt çantası yuvasının yarıya yakını bile yukarıdaki maksimum yığınlarla doldurulduğunda oyuncu cebinde **25+ ton** inşaat malzemesi taşımaktadır (`1×64 AshlarBlock [2.88t] + 1×32 SteelHBeamColumn [6.4t] + 1×64 PulleyCraneKit [8.96t] + 1×64 ModularScaffoldingKit [4.16t] + 1×32 GroovedTimberPost [1.76t] + 1×32 SteelRebarBundle [1.44t] + 1×32 PortlandCementBag [1.28t] + 1×16 FreshConcreteBucket [0.35t]`).

#### C. Planlanan Yeni Eşyalar (Revizyon Kapsamında Eklenecek Kalemler — Mevcut Kodda `Yok`)

| Kod Durumu | Önerilen Sembol Adı | Rol / Kategori | Mevcut Kodda Durumu | Hedef Birim Kütle (kg) | Gerçekçi Taşıma / Mekanik Gerekçesi |
|---|---|---|---|---:|---|
| Planlanan | `IronTampingRod` | Sıkıştırma Aleti (Kademe 1) | Yok (`ToolConcreteVibrator` yerine) | `4.2` | Kalıp içi el şişlemesi (taze harç/beton hava boşluğu atma) |
| Planlanan | `WoodenFormworkMallet` | Sıkıştırma Aleti (Kademe 1b) | Yok | `2.4` | Dış kalıp tahtasına tokmak vurarak kenar sıkıştırma |
| Planlanan | `ResonanceCompactionStaff` | Arkanik Sıkıştırma Asası (Kademe 2) | Yok | `4.8` | `ResonanceCrystal` harmonik titreşimle tam sıkıştırma (`1.00` olgunluk kilidi) |
| Planlanan | `TimberFormworkBoard` | Zıvanalı Meşe Kalıp Panosu | Yok (`PlywoodSheathingPanel` yerine) | `18.0` | OSB/kontrplak anakronizmini giderir; gergi saplamalı yeniden kullanılabilir kalıp |
| Planlanan | `TimberWedgeShoringProp` | Çift Kamalı Meşe Dikme | Yok (`TelescopicShoringProp` Kademe 1) | `24.0` | Ahşap döşeme/kiriş dikmesi + kama ayarı |
| Planlanan | `IronScrewJackProp` | Dövme Demir Vidalı Dikme | Yok (`TelescopicShoringProp` Kademe 2) | `28.0` | Yüksek kat ve ağır tabliye için demir vidalı kriko dikmesi |
| Planlanan | `BlacksmithBoxSpannerAndDriftPin` | Demirci Somun Anahtarı & Zımba | Yok (`ToolTorqueWrench` yerine) | `3.2` | Çelik H-kolon bulon/sıcak perçin ve X-çapraz sıkma |
| Planlanan | `GrobetonLevelingBucket` | Karışım 1 — Grobeton Kovası | Yok | `22.0` | Temel hendeği tesviye/taban betonu (`10–12 dk` hızlı priz, düşük donatısız mukavemet) |
| Planlanan | `RomanPozzolanaConcreteBucket` | Karışım 2 — Roma/Horasan Betonu | Yok | `21.0` | Sönmüş kireç + puzolan kül/tuğla kırığı + agrega (`Opus Caementicium`, su-altı dayanıklı) |
| Planlanan | `HydraulicResonanceConcreteBucket` | Karışım 4 — Hidrolik/Arkanik Beton | Yok | `23.0` | Klinker çimento + puzolan + kristal tozu (`-10 °C` don ve deniz/nehir priz direnci) |
| Planlanan | `CrushedGravelAggregate` | Kırma Taş Agregası (Çakıl) | Yok | `16.0` | Beton karışımının hacimce `%60–70` iskelet agregası |
| Planlanan | `PozzolanaVolcanicAsh` | Puzolan / Öğütülmüş Tuğla Kırığı | Yok | `8.0` | Roma/Horasan & hidrolik betonun puzolanik katkısı |
| Planlanan | `BrickHod` | Omuz Tuğla/Harç Semeri (Hod) | Yok | `3.5` (boş) | Tek elde taşıma yerine omuzda `12` tuğla / `8` kesme taş / `2` harç kütlesi taşıma aparatı |
| Planlanan | `LogAndSteelCart` | Ağır Kütük & Çelik İskelet Arabası | Yok (`LogArchCart` genişletmesi) | `45.0` (dünya aracı) | `SteelHBeamColumn`, `TimberBeam`, `SteelXBraceAndDeck` saha nakliyesi |
| Planlanan | `SiteTarpaulinShed` | Şantiye Brandası / Kuru Sundurma | Yok | `14.0` | Yağmur altında `PortlandCementBag` ve `QuicklimePowder` yığınlarını korur |
| Planlanan | `StrawShippingCrate` | Hasır/Samanlı Kırılgan Taşıma Sandığı | Yok | `4.0` | `GlassPane`, `RoofTile`, `ClayCruciblePot` eşyalarını darbe kırılmasından korur |
| Planlanan | `BeltedWorkLantern` | Kemere Takılı Yağ Feneri | Yok | `1.1` | Gece/mağara şantiyesinde iki eli serbest bırakarak çalışma |
| Planlanan | `TripodSiteFloodlight` | Üçayaklı Şantiye Projektörü | Yok | `8.5` | Geniş şantiye alanı aydınlatması |
| Planlanan | `QuarryFeatherAndWedges` | Taş Ocağı Kama & Takoz Seti | Yok | `2.8` | Kaya bloğunu toplu 4–6 kesme taş dilimine ayırma QoL aracı |

### 1.3. Eksik Oyuncu Taşıma Ağırlığı / Yük Cezası (Encumbrance) Denetimi

Mevcut kodda gerçek zamanlı fiziksel taşıma kütlesi denetimi **yalnızca kütük el arabası** için vardır; oyuncunun kendisi için envanter yükü hesabı **yoktur**:

1. **Oyuncu Kütle Hesabı ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4489-L4496)):**
   ```csharp
   float activeHandheldMass = _holsterCtrl.ActiveHolsterSlot == 0
       ? 0f
       : _holsterCtrl.HolsterMachine.GetHolsteredWeapon((HolsterSlotIndex)_holsterCtrl.ActiveHolsterSlot).MassKg;
   float holsteredMass = 4.2f;
   float backpackMass = _holsterCtrl.BackpackSystem.StoredEquipment.Count * 2.5f;
   float wetMult = 1.0f + _movementBridge.Vitals.Wetness01 * 0.10f;
   float equippedMass = (activeHandheldMass + holsteredMass * 0.55f + backpackMass * 0.65f + _holsterCtrl.ShoulderLogMassKg) * wetMult;
   ```
   - `holsteredMass` sabit `4.2f` değerindedir.
   - `backpackMass` **yalnızca** `BackpackSystem.StoredEquipment.Count * 2.5f` (yani benzersiz zırh/silah ekipman sayısı) ile çarpılır; `InventoryUi.HotbarSlots[0..8]` ve `InventoryUi.BackpackSlots[0..23]` dizilerindeki taş, tuğla, çimento, çelik, beton kovası ve istifli hammaddeler bu hesaba **HİÇ DAHİL EDİLMEZ** (`0.0 kg`).
   - `ShoulderLogMassKg` ([Stage1HolsterAndBackpackController.cs](../../Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L224-L227)) yalnızca omuzdaki kütük/kalas için `12..68 kg` hesaplar.
2. **Hareket Sistemi Tepkisi ([PhysicalCharacterControllerSystem.cs](../../Assets/_Stratocraft/Character/Systems/PhysicalCharacterControllerSystem.cs#L318-L323) & [Stage1PlayerMovementBridge.cs](../../Assets/_Stratocraft/Character/Stage1PlayerMovementBridge.cs#L2018-L2023)):**
   - `PhysicalCharacterControllerSystem.cs:319-323`: `movement.EquippedMassKg > 80.0f` olmadıkça hiçbir hız cezası uygulanmaz (`80..160 kg` arasında `0..%65` yavaşlama).
   - `Stage1PlayerMovementBridge.cs:2018-2023`: `totalMassKg = 75.0f + EquippedMassKg > 115.0f` olduğunda yalnızca suda batma uyarısı verir.
   - **Sonuç:** `BackpackSlots` içinde `64x AshlarBlock` + `32x SteelHBeamColumn` taşıyan bir oyuncunun `EquippedMassKg` değeri ~`2.31 kg` (`4.2 * 0.55`) kalır ve oyuncu **tam sprint hızıyla (`Sprinting`) zıplayıp tırmanabilmektedir**.
3. **Mevcut Fiziksel Taşıma Araçları (Tek Doğru Çalışan Referanslar):**
   - [LogArchCartPhysics.cs](../../Assets/_Stratocraft/Physics/RigidTimber/LogArchCartPhysics.cs#L11-L72): `LogArchCartState` gerçekçi olarak 3 kütük yuvasının (`Slot0..2MassKg`) toplam kütlesini (`TotalMassKg`), ağırlık merkezini (`CombinedCgLocalZ`), çekme kolu yükünü (`TongueWeightKg`), aks eğimini (`PitchTiltDeg`) ve hız çarpanını (`PullSpeedMultiplier: 0.30..1.00`) hesaplar.
   - [Stage1WheelbarrowController.cs](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs#L56-L106) & [BloomeryThermodynamicsSystem.cs](../../Assets/_Stratocraft/Inventory/Systems/BloomeryThermodynamicsSystem.cs#L123-L138): `WheelbarrowCargoBuffer` `MaxCapacity = 36` yuva taşır; ancak el arabasının kendisi şu an yuva bazlıdır ve toplam yük ağırlığına bağlı `CurrentPushMoveInputScale` düşüşü item kütlesine bağlı değildir.

### 1.4. Tema ve Çağ Anakronizmleri (İlkel / Ortaçağ + Arkanik Kristal Uyumsuzluğu)

Aşağıdaki 4+1 öğe, taş/demir/su değirmeni + `ResonanceCrystal` evreniyle doğrudan çatışan 20. yüzyıl sanayi/modern inşaat terim ve aletleridir:

| Anakronik Eşya / Bağımlılık | Kod Konumu | Neden Çatışıyor? | Önerilen Tema-Uyumlu Karşılık |
|---|---|---|---|
| `ToolConcreteVibrator` (`ID=114`) | [Stage1VisualHotbarAndInventoryUi.cs:140](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L140), [PrimitiveSurvivalCraftingCatalog.cs:1260](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L1260), [Stage1RigidTimberBridge.cs:8129](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8129) | Elektrikli/pnömatik iç beton vibratörü 1920'ler sonrası modern teknolojidir; `SteelRebarBench`'te çubuktan üretiliyor. | **1) `IronTampingRod` (Demir Şişleme Çubuğu)** + **`WoodenFormworkMallet` (Kalıp Tokmağı)**; **2) Arkanik Yükseltme:** `ResonanceCompactionStaff` (`ResonanceCrystal` beslemeli rezonans çubuğu). |
| `PlywoodSheathingPanel` (`ID=102`) / `PlywoodOsbPanel` / `CraftIngredientToken.PlywoodOsb` | [Stage1VisualHotbarAndInventoryUi.cs:128](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L128), [PrimitiveSurvivalCraftingCatalog.cs:188, 924](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L924) | Kontrplak ve **OSB** (Oriented Strand Board) endüstriyel tutkal/pres ürünüdür. | `TimberFormworkBoard` / **Zıvanalı Kalıp Tahtası & Çapraz Kuşaklı Ahşap Pano** (`TimberPlank` + `IronHardware`/`WoodenDowelPeg`). |
| `TelescopicShoringProp` (`ID=109`) | [Stage1VisualHotbarAndInventoryUi.cs:135](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L135), [PrimitiveSurvivalCraftingCatalog.cs:650, 1190](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L1190) | Modern dişli/pimli teleskopik çelik dikme (`Akro` dikmesi). | **Kademe 1:** `TimberWedgeShoringProp` (Çift kamalı ağır meşe dikme + yastık başlık); **Kademe 2:** `IronScrewJackProp` (Dövme demir vida krikolu ağır dikme). |
| `ToolTorqueWrench` (`ID=115`) | [Stage1VisualHotbarAndInventoryUi.cs:141](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L141), [PrimitiveSurvivalCraftingCatalog.cs:1274](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L1274) | Modern tıklamalı tork anahtarı ("Snug-Tight -> Tam Tork Bulon"). | `BlacksmithBoxSpannerAndDriftPin` (**Demirci Dövme Somun Anahtarı & Sıkma Manivelası** + sıcak perçin / kama-bulon). |
| `SlidingEarthFormwork` OSB girdisi | [PrimitiveSurvivalCraftingCatalog.cs:643, 952](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L643) | Tarifi `2x PlywoodOsb` gerektiriyor. | Kalın meşe kalıp tahtaları (`TimberPlank`/`TimberBeam`) + dövme demir gergi saplaması. |

---

## 2. Dört Ekran Görüntüsü Hatasının ve Saçma Kısayolların Satır-Satır Kök Neden Analizi

### Hata 1: Çimen Üzerinde Katı, Havada/Yüzeyde Duran Beton Kutuları

- **Gözlenen Hata:** Oyuncu eline `FreshConcreteBucket` alıp çimen veya zemin üzerine sağ tıkladığında sıvı beton akmak yerine anında havada/yerde keskin kenarlı, dikdörtgen katı bir beton kutusu oluşturuyor.
- **Kök Neden ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14068-L14094)):**
  1. Sağ tıkta önce `L13876-13889` (`TryPourConcreteOnPiece`) bir mevcut beton/kalıp parçasına nişan alınıp alınmadığına bakar; eğer doğrudan toprağa/çimene bakılıyorsa `TryPlaceFreeWorldConstructionMaterialRightClick()` (`L13961`) içine düşer.
  2. `L14068-14094` bloğu **hiçbir kalıp (`FormworkPanel`), temel hendeği veya çevre kuşatma kontrolü yapmadan** doğrudan:
     - `L14074`: `Vector3 he = new Vector3(0.42f, 0.22f, 0.42f);` (`0.84 × 0.44 × 0.84 m` katı prizma),
     - `L14075`: `Vector3 placePos = basePt + surfNrm * he.y;`,
     - `L14082`: `isGrounded: true` ile `_rigidTimberBridge.TryPlaceArchitecturalSchoolPiece(...)` çağrısı yapar.
  3. [Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L2288) içindeki `AddBoxPieceInternal(...)` -> `RigidStructurePiece.Create` ([RigidTimberTypes.cs](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L390)) bu parçayı varsayılan **`RigidTimberState.StaticAnchored`** olarak yaratır.
  4. `L14086` yalnızca `_rigidTimberBridge.SetPieceFillAndPaint(concIdx, 0.25f, 0)` yazar; [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L11920-L11930) ise bunu sıvı yayılımı olarak değil, kutunun alt yarısının `0.25` oranında ölçeklenmiş **katı bir mini-kutu** olarak çizer (`yMax = -he.y + (he.y * 2f) * fillRatio`).

### Hata 2: Yerçekimine Aykırı Tuğla Merdiveni, Desteksiz Kolonlar ve Sıfır Serbest Hayalet Önizleme

- **Gözlenen Hata:**
  1. Serbest dünyada (`[F2]` planı olmadan) eldeki tuğla (`FiredBrick`) veya kesme taş (`AshlarBlock`) ile mevcut bir tuğlanın üstüne sağ tıklandıkça tuğlalar hiçbir harç bağlantısı veya alt destek olmadan **havaya doğru basamak basamak çapraz merdiven** oluşturup asılı kalıyor.
  2. `SteelHBeamColumn`, `TelescopicShoringProp`, `SteelRebarBundle` veya `PlywoodSheathingPanel` çimen üzerine sağ tıkla tek tıkta temelsiz/çukursuz dik şekilde yere yapışıyor.
  3. Bu malzemeler eldeyken dünyada nerede, hangi açıyla ve geçerli/geçersiz durumda yerleşeceğini gösteren **hiçbir hayalet (ghost) önizleme yok**.
- **Kök Nedenler:**
  1. **Çapraz Tuğla Basamağı ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14033-L14043)):**
     ```csharp
     if (hitPiece && surfNrm.y > 0.7f && ...)
     {
         ...
         Vector3 tangent = rot * Vector3.right;
         placePos = hPos + Vector3.up * (he.y * 2f) + tangent * (he.x * 0.5f);
     }
     ```
     Üst yüzeye her tıkta tuğlayı tam olarak `he.x * 0.5f` yana ve `he.y * 2f` yukarı kaydırır; ardından `L14051` harç olmasa bile (`cure01 = 0.0f`), `TryPlaceArchitecturalSchoolPiece` ([Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L2288-L2333)) parçayı `StaticAnchored` doğurur ve `reach = max(he) + 0.42f` (`L2260`) mesafesindeki eski tuğlaya `AddBondInternalWithRole` ile bağlayarak yük kontrolü zayıflasa bile havada asılı bırakır.
  2. **Desteksiz Çimen Üstü Dikme/Kolon ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14096-L14149)):**
     - `isFormwork`, `isRebar`, `isShoring`, `SteelHBeamColumn` için hiçbir temel çukuru (`IsSoilPitReady`), ankraj bulonu (`SteelAnchorBoltSet`) veya kalıp/taban teması doğrulaması yoktur; `fPos = basePt + surfNrm * fHe.y` ile eğimli/düz çimene dik konur.
  3. **Sıfır Serbest Hayalet Önizleme ([Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L1904-L1938)):**
     - `heldAutoKind` switch'i yalnızca `TimberPlank`, `StairKit`, `ThatchBundle`, `WattlePanel`, `ModularScaffoldingKit`, `SimpleWoodenLadder`, `PulleyCraneKit`, `DoorKit`, `WindowKit`, `FireplaceChimneyKit`, `InteriorFurnitureKit` türlerini tanır; tüm `FiredBrick`, `AshlarBlock`, `MortarBucket`, `FreshConcreteBucket`, `PlywoodSheathingPanel`, `SteelRebarBundle`, `TelescopicShoringProp`, `SteelHBeamColumn` öğeleri `_ => TimberBuildPreviewKind.None` (`L1936`) dalına düşer.

### Hata 3: `[F2]` Aşama 3'te Havada Asılı Duran Betonarme/Çelik Tabliye ve Üst Kat Elemanları

- **Gözlenen Hata:** `[F2]` önizleme/kurulum menüsünde Betonarme veya Çelik İskelet için **Aşama 3** seçildiğinde, zemin kat radye temeli ve kolonlarının yanında **2. kat ve çatı terası tabliyelerine ait demir donatılar (`RebarCage`) veya üst kat elemanları havada asılı** şekilde belirir.
- **Kök Neden ([SchoolStagingStageFilter.cs](../../Assets/_Stratocraft/Core/Construction/SchoolStagingStageFilter.cs#L83-L135) & [ReinforcedConcretePlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L416-L710, L2025-L2120, L2955-L3050)):**
  1. **Çelik İskelet Aşama 3 (`SchoolStagingStageFilter.cs:114-116`):**
     ```csharp
     3 => el.Kind == PlanElementKind.ConcreteFoundationSlab
         || el.Kind == PlanElementKind.SteelHColumn
         || el.Kind == PlanElementKind.RebarCage,
     ```
     Burada **`RebarCage` için ne `el.Stage == PlanBuildStage.Stage1_Posts` ne de `el.StoryIndex == 0` filtresi vardır!** Oysa [ReinforcedConcretePlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L2029-L2067) ve [L2959-L2997](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L2959-L2997), 2. kat tabliyesi (`Stage3_BeamsAndFloor`) ve teras tabliyesi (`Stage4_RaftersAndRoof`) için de `RebarCage` üretir. Sonuçta Aşama 3'te tüm üst kat demir ağları gökyüzünde havada yüzer.
  2. **Betonarme Aşama 3 & 4 (`SchoolStagingStageFilter.cs:85-95`):**
     - Aşama 3 (`L85-88`): `el.Kind == PlanElementKind.ConcreteColumn` `StoryIndex == 0` veya `el.Stage == PlanBuildStage.Stage1_Posts` kısıtı taşımaz; üst kat kolonları (`post.MinStory > 0` ise `ReinforcedConcretePlanEmitter.cs:684`) doğrudan havada doğabilir.
     - Aşama 4 (`L89-95`): `FloorBeam`, `RidgeOrTieBeam`, `ShoringProp` ve `(FormworkPanel || RebarCage) && el.Stage <= Stage3_BeamsAndFloor` tüm katların kirişlerini ve 2. kat döşeme kalıp/donatılarını aynı anda doğurur; üst kat tabliyesi henüz yokken üst kirişler/tabliye kenar kalıpları/hasırları asılı kalır (`StoryIndex == 0` / kat kademesi ayrımı yoktur).
     - Karşılaştırma: `LogCabinNotched` (`L39`) ve `StoneMasonry` (`L58`) Aşama 3 için açıkça `el.StoryIndex == 0` kontrolü yaparken `ReinforcedConcrete` / `SteelFrame` kolları bunu unutmuştur.

### Hata 4: Betonarme ve Çelik İskelet Binalarda Yanlış Ahşap Kütük Ev HUD Talimatları

- **Gözlenen Hata:** Oyuncu Betonarme veya Çelik İskelet bir blueprint üzerinde çalışırken sol/üst rehber HUD metni *"Duvar Kütüğü — dikili iki direk arasına sür!"*, *"[2] Balta ile zıvana açıp oturt!"* veya *"Döşeme Kalası — kalas alıp kirişlere çivile!"* gibi tamamen ahşap kütük ev talimatları göstermektedir.
- **Kök Neden ([Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2414-L2499)):**
  1. DAG aktifken `TryGetNextGuidedBuildStep` (`L2414-2439`) `chosenDag.Layer` üzerinden sabit bir `switch` çalıştırır ve **yalnızca** `L2421`'de `ModularPlanGraph.School == BuildingSchoolPlanKind.LogCabinNotched` olup olmadığını kontrol eder.
  2. `DagLayer.L2a_WallLog` (Betonarme/Çelik'te tuğla dolgu duvarı ve lento!), `DagLayer.L2b_FloorBeamOrPlate` (Betonarme kiriş/kalıp veya Çelik kiriş/X-çapraz!), `DagLayer.L3_FloorDeckOrStair` (Betonarme tabliye / Trapez çelik sac!), `DagLayer.L4a_RidgeAndRafter` / `L4b_RoofPlank` dalları ekolden bağımsız olarak sabit ahşap metinleri döner:
     - `L2423`: `"HAZIR HEDEF: Duvar Kütüğü ({stepLengthM:F2}m) — dikili iki direk arasına sür!"`
     - `L2425`: `"HAZIR HEDEF: Kat Kirişi / Üst Yastık ({stepLengthM:F2}m) — [2] Balta ile zıvana açıp oturt!"`
     - `L2431`: `"HAZIR HEDEF: Döşeme Kalası (...) — kalas alıp kirişlere çivile!"`
     - `L2433-2437`: `"Mahya / Mertek"`, `"Çatı Tahtası"`, `"Mahya Kapağı"`.
  3. DAG yoksa düşülen legacy `switch` (`L2484-2499`) de aynı şekilde yalnızca ahşap direk/kiriş/kütük/kalas mesajları döndürür.

---

## 3. Mevcut Sıvı Motoru, Beton Kimyası ve Şantiye Lojistiği Denetimi

### 3.1. 16-Bit `FluidCell16` ve Neden Su/Lav'a Dokunulmamalı?

- **Bit Düzeni ([FluidCell16.cs](../../Assets/_Stratocraft/Physics/Data/FluidCell16.cs#L12-L103)):**
  - `Bit [0..7]` (8-bit): `Mass` / `Level` (`0..255`)
  - `Bit [8..9]` (2-bit): `FluidType` — `0 = None`, `1 = Water`, `2 = Lava`, `3 = Acid` (**4 olası değerin tamamı doludur, 5. bir `LiquidConcrete` değeri için tek bir boş bit dahi yoktur!**)
  - `Bit [10]` (1-bit): `IsSettled` (`%0 CPU` uyku bayrağı)
  - `Bit [11..15]` (5-bit): `PressureHead` (`0..31 m` hidrostatik basınç sütunu)
- **C++20 ve Chunk Çözünürlüğü Kısıtı ([FluidCell16.cs:9-10](../../Assets/_Stratocraft/Physics/Data/FluidCell16.cs#L9-L10)):**
  - `FluidCell16` doğrudan C++20 `simd_world_noise.cpp` dünya üreteci ve `FluidSurfaceSkirtMesher` ile `%100 bit-özdeştir` ve `1.0 m × 1.0 m × 1.0 m` kaba voksel çözünürlüğünde çalışır.
  - [FluidSimulationSystem.cs](../../Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs#L16-L179) sabit `16.0 Hz` (`1/16 s`), `2500 us` kare bütçesi ve `192-bit ChunkFluidActivityMask` ile çalışır; [FluidCellularAutomataJob.cs](../../Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs#L24-L120) ise `LavaBinghamYieldThreshold = 16` ve `StoichiometricFluidThreshold = 128` (`TryReactWaterAndLava` -> `NaturalObsidian` veya buhar) kurallarına sahiptir.
- **Neden `FluidCell16`'yı Değiştirmek Yanlış / Tehlikelidir?**
  1. `FluidType` 2-bit'tir; `LiquidConcrete` eklemek `PressureHead` (5-bit -> 4-bit) veya `Mass` bitlerini kesmeyi gerektirir, bu da C++20 dünya kayıt/okuma ikili uyumluluğunu (`bit-identical`) ve mevcut sifon/U-borusu (`<= 10m`) fiziğini bozar.
  2. Su, Lav ve Asit şu an `4` dondurulmuş dosya ile (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`) `0 diff` / `554/554 PASS` korumasındadır.
  3. **Çözünürlük uyumsuzluğu:** `1.0 m` voksel hücresi, `0.25–0.35 m` kalınlığındaki betonarme kolon, kiriş, kalıp ve `0.15 m` döşeme tabliyesinin içini modelleyemez; sıvı beton kendi izole **alt-voksel (`0.20 m` / kalıp içi yükseklik alanı + kalıpsız zemin yayılımı)** çözücüsüyle simüle edilmelidir.

### 3.2. Mevcut Beton Dökümü ve Bağlayıcı Kimyası Eksikleri

- **Sahte Dolum Ölçeklemesi ([Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8041-L8127, L11920-L11955)):**
  - `TryPourConcreteOnPiece` (`L8041`) sadece hedef `ConcreteElement` üzerindeki `_pieceFillRatio01[targetIdx]` skalerini `+0.25f` artırır (`0.25 -> 0.50 -> 0.75 -> 1.00`).
  - Görsel taraf (`L11920-L11930`) yalnızca `yMax = -he.y + (he.y * 2f) * fillRatio` ile katı kutuyu aşağıdan yukarı doğrusal ölçekler. Gerçek sıvı akışı, köşelere yayılma, kalıp kaçak kontrolü, erken kalıp sökümünde taze betonun yere yayılması (slump/puddle) ve vibratör/şişleme hava boşluğu giderimi geometrisi **yoktur**.
- **Tek Tip Beton Kimyası ([UnifiedStructureTypes.cs](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs#L225-L350) & [PrimitiveSurvivalCraftingCatalog.cs](../../Assets/_Stratocraft/Inventory/Systems/PrimitiveSurvivalCraftingCatalog.cs#L1092-L1160)):**
  - `MortarType` enum'unda sadece tek bir beton türü vardır: `MortarType.PortlandConcrete = 6` (`ConcreteSideFormStripSeconds = 90f`, `ConcreteSlabShoringStripSeconds = 300f`, `ConcreteSlabShoringFullCureSeconds = 600f`).
  - `HorasanMortarMix` (`MortarType.Horasan = 3`) yalnızca kâgir duvar harcı olarak tanımlıdır; dökülebilir **Roma/Horasan Puzolanik Betonu** (`Opus Caementicium`), **Grobeton (Temel Tesviye Betonu)**, **Yapısal Betonarme Betonu (C25/35)** ve **Hidrolik / Don-Dirençli / Arkanik Katkılı Beton** arasında karışım, agrega oranı (`kum/çakıl/su`), su-altı priz alma veya soğuk biyom donma direnci ayrımı **yoktur**.

### 3.3. Mevcut Şantiye Lojistiği Çapaları (Yeniden Kullanıma Hazır Altyapı)

Aşağıdaki mevcut sınıflar yeni gerçekçi taşıma ve şantiye-bağlı sürükle-inşa sisteminin doğrudan omurgası olabilir:
- [Stage1TimberSiteRigController.cs](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L21-L265, L780-L795, L1054-L1263): `SiteStationAndPileRegistry` (`MaxSitePiles = 64`), `SiteMaterialPileKind` (`LogStack = 16`, `StoneBrickPallet = 64`, `TimberStack = 48`, `MortarTrough = 32`), `StandardPileSupplyRadiusMeters = 8.0m`, `PulleyCraneKit` aktifken `CraneBoostedPileSupplyRadiusMeters = 14.0m` (`PulleyCraneLiftHeightM = 14.0m`).
- [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13645-L13695): `CountInventoryOrNearbySitePile` ve `TryConsumeInventoryOrNearbySitePile` halihazırda çanta + `8m / 14m` şantiye yığınından 0-GC tüketim yapabilmektedir.
- [Stage1WheelbarrowController.cs](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs#L56-L106): El arabası (`WheelbarrowCargoBuffer.MaxCapacity = 36`) inşaat taş/tuğla/kova/harç/donatı malzemelerinin neredeyse tamamını kabul edecek şekilde genişletilmiş durumdadır (`IsStorableInWheelbarrow`).
- **Mevcut Boşluk:** `SiteMaterialPile` yalnızca 4 kategoriye sahiptir (beton harç kovası, demir donatı, çelik H-kolon, çimento torbası, kalıp tahtası için özel şantiye istifi/paleti eksiktir), `CountInventoryOrNearbySitePile` ise oyuncunun önce tonlarca malzemeyi cebine alabilmesini engellememektedir.

---

## 4. `[F2]` Ev Aşamaları (1..10) 5 Ekol Bazlı Mevcut Kod Denetimi

> **Spawner Tespiti:** Kod tabanında ayrı bir `ConstructionDemoSpawner.cs` dosyası **yoktur**; tüm `[F2]` 10 aşama çarkı, hayalet önizlemesi ve sahne kurulum akışı doğrudan `Stage1InteractivePlayController.cs`, `SchoolStagingStageFilter.cs`, `Stage1RigidTimberBridge(.UniversalPhysics).cs` ve `Stage1TimberInteriorController.cs` içinde çalışır.

### 4.1. Çağrı Zinciri (`[F2]` -> Hayalet / `[Shift]` -> Ekol Kurulumu)

1. **Çark Açılışı ([Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15989-L16016)):** `KeyCode.F2` -> `OpenHouseStagingRadialWheelF2()` 5 ekolü (`F2BuildingPresetSchool` `L608-615`: `LogPostAndFill`, `LogCabinNotched`, `StoneMasonry`, `ReinforcedConcrete`, `SteelFrame`) açar; `PopulateRadialSubWheel` (`L16181-16196`) her ekol için 1..10 alt dilimi üretir (`GetF2StageSliceMeta` `L15709-15815`).
2. **Hayalet veya Anında Kurulum (`L16476-L16500` & `L4259-L4304`):**
   - `Shift` basılı değilse `BeginF2StageGhostPreview(school, stage)` (`L15821-15852`) blueprint hologramını çizer; `[Enter]`/`[Sol Tık]` ile `ExecuteHouseStagingPreset` (`L15857-15965`) tetiklenir.
   - `LogPostAndFill` için klasik `BuildStagedTwoStoryBlueprint` + `SpawnStagedTwoStoryHouse` ([Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4538-L4660)) + `SpawnStagedHouseFixtures` ([Stage1TimberInteriorController.cs](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L1452)) çağrılır.
   - Diğer 4 ekol için `MapF2PresetSchool` (`L15673-15698`) -> `BuildStagedSchoolBlueprint` ([Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L2828)) -> `SpawnStagedSchoolHouseFromEmits` ([Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L2345-L2500)) -> `SpawnStagedSchoolFixtures` (`Stage1TimberInteriorController.cs:1581`) çalışır.
3. **Şantiye Kiti ve Envanter Basımı (`PrepareConstructionSitePadAndKit` `L14640-L15151`):**
   - Her `[F2]` seçimi önce oyuncunun `HotbarSlots[0..8]` yuvalarını `SetHotbarMax` ile doldurur ve `EnsureInvCount` (`L14689-14802`) ile çantaya doğrudan **tonlarca** stok basar (`128x AshlarBlock` = 5.76t, `96x FreshConcreteBucket` = 2.11t, `64x SteelRebarBundle` = 2.88t, `64x SteelHBeamColumn` = 12.8t).
   - Ayrıca dünya üzerinde `SpawnStockedSiteSupplyChest` (`L15077-15147`) sandıkları ve yalnızca ahşap ekollerde `SpawnLogArchCart` (`L15013`) + düşmüş kütük/kalas yığınları yaratılır; **diğer 3 ekolde (Taş/Tuğla, Betonarme, Çelik) `SiteMaterialPile` şantiye paleti veya ağır yük arabası spawn edilmez** (yalnız `SpawnSiteMortarTrough` konulur, Çelik'te o da yoktur).

### 4.2. 5 Ekol × Aşama 1..10 Mevcut Davranış ve Hata Matrisi ([SchoolStagingStageFilter.cs](../../Assets/_Stratocraft/Core/Construction/SchoolStagingStageFilter.cs#L11-L149))

| Ekol | Aşama 1–2 (Ham Şantiye / Plan) | Aşama 3 (Temel & Düşey Taşıyıcı) | Aşama 4–5 (Duvar / Kiriş / Tabliye / Çatı İskeleti) | Aşama 6–8 (Döşeme / Dolgu / Kapı / Mobilya) | Aşama 9–10 (Sıva / Boya / İstasyonlar) | Tespit Edilen Kritik Hatalar |
|---|---|---|---|---|---|---|
| `LogPostAndFill` | `L4573-4656`: Kalas yığını + el arabası + `BuildStagedTwoStoryBlueprint` | `SpawnStagedTwoStoryHouse(3)`: Köşe, kapı söve ve mahya direkleri | `4`: Oluk + 1./2. kat duvar kütükleri; `5`: Kiriş + U-beşik + mertek | `6`: Döşeme + 13 basamak merdiven; `7`: Çatı/kapı; `8`: Mobilya | `9`: Kil/kireç sıva + korkuluk + harç teknesi; `10`: Hızar & yaşam istasyonları | Aşama 1'de çantaya `128x TimberPlank`, `48x LogDebarked` basılıyor; `ToolTrowel` harici HUD talimatları varsayılan ekol |
| `LogCabinNotched` | `L15040-15088`: 16×6.8m + 16×4.5m kütük, el arabası, sandık | `L38-40`: `WallLog && StoryIndex == 0 && (Y - baseY <= 0.65f)` (yalnız taban kütük sıraları) | `4`: Tüm `WallLog`/`Post`; `5`: `FloorBeam`, `RidgeOrTieBeam`, `Rafter` | `6`: `el.Kind != RoofSheathing` (döşeme + merdiven); `7..8`: Tüm yapı + mobilya | `9`: Sıva (`L16: stage >= 9`); `10`: Boya (`L18: stage >= 10`) + istasyonlar | Aşama 3 doğru çalışıyor (`StoryIndex == 0` var), fakat `LogDebarked` çantada `48x` basılıyor |
| `StoneMasonry` | `L15091-15108`: Harç teknesi + `512x Ashlar` / `256x Brick` sandığı | `L56-59`: `MasonryPier` + (`MasonryWallBlock && StoryIndex == 0 && Y-baseY <= 0.65f`) | `4`: `ArchCenteringFrame`, kemer taşları + duvar; `5`: Kemer iskelesi **sökülür** (`L65-72`), hatıl + mertek eklenir | `6`: `!= ArchCenteringFrame && != RoofSheathing`; `7..8`: Kiremit çatı + kapı/mobilya | `9..10`: Kireç sıva + boya + hızar/istasyonlar | Aşama 3'te `MasonryPier` tüm katlardan (`StoryIndex` filtresi yok!) gelebilir; kemer iskelesi söküm simülasyonu görsel/anlık, kür/kilit taşı fizik kontrolü yapılmaz |
| `ReinforcedConcrete` | `L15111-15129`: Harç teknesi + `192x FreshConcreteBucket`, `128x Rebar`, `128x Plywood` sandık | **`L85-88` HATALI:** `ConcreteFoundationSlab \|\| ConcreteColumn \|\| ((FormworkPanel \|\| RebarCage) && Stage == Stage1_Posts)` | **`L89-95` HATALI:** `FloorBeam`, `RidgeOrTieBeam`, `ShoringProp` ve `(FormworkPanel \|\| RebarCage) && Stage <= Stage3_BeamsAndFloor`; `5`: Tüm tabliyeler + çatı | `6`: `!IsTemporarySupportElement(el.Kind)` -> kalıp/dikme kalkar + **tuğla duvar & merdiven**; `7..8`: Doğrama/mobilya | `9..10`: Sıva (`PlasterPaintCream 206`) + istasyonlar | **3 CİDDİ HATA:** (1) Aşama 3'te `StoryIndex == 0` yok -> üst kat `ConcreteColumn` + `RebarCage` ([ReinforcedConcretePlanEmitter.cs:641-684](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L641-L684)) havada asılı doğuyor! (2) Aşama 4'te 2. kat + çatı kiriş/tabliye donatıları (`L2029-2067`, `L2959-2997`) aynı anda havada oluşuyor! (3) Çanta anakronik `ToolConcreteVibrator` + `PlywoodSheathingPanel` + `TelescopicShoringProp` ile doluyor |
| `SteelFrame` | `L15132-15148`: `128x SteelHBeamColumn` sandığı (harç teknesi yok) | **`L114-116` KRİTİK HATA:** `ConcreteFoundationSlab \|\| SteelHColumn \|\| RebarCage` (`Stage`/`StoryIndex` FİLTRESİ YOK!) | **`L117-122` HATALI:** `FloorBeam`, `RidgeOrTieBeam`, `SteelXBrace` + tüm kat `RebarCage`; `5`: `ConcreteSlabDeck`, `FloorPlank`, çatı | `6`: `!IsTemporarySupportElement` -> cephe dolgu + merdiven; `7..8`: Kapı/pencere/mobilya | `9..10`: Sıva + boya (`200`) + istasyonlar | **KRİTİK HATA:** Aşama 3'te `RebarCage` filtresiz olduğu için hem 2. kat döşeme donatısı (`L2029-2067`) hem çatı terası donatısı (`L2959-2997`) **gökyüzünde havada asılı** doğuyor! Ayrıca `HUD` talimatları ([Stage1TimberBlueprintPlannerController.cs:2414-2499](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2414-L2499)) hâlâ *"Duvar Kütüğü — iki direk arasına sür"* diyor |

---

## 5. Sistemler Arası Gerçekçilik Açıkları (Cross-System Realism Gaps)

Denetim sırasında envanter, taşıma, inşaat ve hayatta kalma sistemlerinin kesişim noktalarında aşağıdaki **9 sistemler arası açık** doğrulanmıştır:

1. **`[G]` Acil Yük Bırakma Eksikliği ([Stage1InteractivePlayController.cs:6339-6355](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6339-L6355), [Stage1HolsterAndBackpackController.cs:2846-2929](../../Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L2846-L2929)):**
   - [Stage1EscapeMenuAndSettingsController.cs:85-88](../../Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L85-L88) üzerinde `KeyMartialStance = KeyCode.G`, `KeyQuickDrop = KeyCode.X` olarak tanımlıdır.
   - Yalın `[G]` yalnızca `OpenSwordStanceRadialWheel` açar (`L6339-6350`); `[Q]` tekil/yığın slot atar, `[Shift+G]`/`[X]` yalnızca aktif hotbar yuvasını veya omuzdaki kütüğü düşürür (`L2850-2922`). **Savaş/pusu anında tüm ağır taşıma yükünü (kucak/el arabası/ağır sırt yükü) tek tuşla `[G]` acil yere boşaltma mekaniği yoktur.**
2. **Yağmurun Açık Çimento ve Sönmemiş Kireci Bozmaması ([Stage1RigidTimberBridge.cs:7883-7969](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7883-L7969), [TimberStaticEquilibriumSolver.cs:437-520](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L437-L520)):**
   - Yağmur yalnızca dünyaya yerleştirilmiş yaş `Clay`, `CobMud`, `Lime`, `RammedEarthCompact` harçlarını yıkar (`rainWashedDegraded`) ve açık su fıçılarını doldurur ([Stage1InteractivePlayController.cs:12022-12042](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L12022-L12042)).
   - Envanterde, el arabasında veya açık `SiteMaterialPile` yığınlarında duran **`PortlandCementBag` (ID=106)** (yağmurda topaklanıp taşlaşma) ve **`QuicklimePowder` (ID=70)** (yağmurda ekzotermik sönme / ısı & yanık riski) için hiçbir yağmur bozulması veya koruyucu `SiteTarpaulinShed` (branda sundurma) yoktur.
3. **Beton / Harç Kovasında Priz Ömrü (`Pot-Life`) ve Yıkama Eksikliği ([Stage1RigidTimberBridge.cs:8041-8127](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8041-L8127), [Stage1InteractivePlayController.cs:13876-13889](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13876-L13889)):**
   - `FreshConcreteBucket` (107), `MortarBucket` (72) ve `SlakedLimePaste` (71) envanterde sonsuz süre donmadan bekler (`pot-life = ∞`).
   - Döküm anında `TryConsumeInventoryOrNearbySitePile(FreshConcreteBucket, 0, 1)` (`L13881`) kovayı tamamen yok eder; geri boş/kirli `ToolFluidBucket` iade etmez ve kovayı temiz suyla yıkamayınca sertleşen beton kalıntısı mekaniği yoktur.
4. **Kalıpta Hidrostatik Patlama Basıncı (`Formwork Blowout`) Yokluğu ([Stage1RigidTimberBridge.cs:8041-8127](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8041-L8127), [UnifiedStructureTypes.cs:274-294](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs#L274-L294)):**
   - `TryPourConcreteOnPiece` (`L8041`) yalnızca `_pieceFillRatio01` skalerini artırır. Hızlı art arda dökülen yüksek sütun betonun oluşturacağı hidrostatik yanal basınç ($P = \rho g h$), karşılıklı gergi/payanda (`TemporaryWoodBrace`/`SteelGuyWireBrace`) kontrolü ve yetersiz destekli kalıbın patlayıp (`Blowout`) taze betonu yere saçması simüle edilmemektedir.
5. **Hafriyat Toprağının Şantiye Moloz Yığınına Dönüşmemesi ([Stage1InteractivePlayController.cs:10142-10284](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L10142-L10284)):**
   - `TryExcavateFoundationSoilWithShovel` (`L10212-10255`) `2×2` voksel hücresini siler (`vox[vIdx] = 0u`) ve doğrudan oyuncunun cebine `2× LooseDirtClod` / `ClayLump` ekler. Fiziksel şantiye kenarı **hafriyat toprak/kil yığını (`ExcavationSpoilPile`)** oluşmadığı için temel geri dolgusu, cob ve tuğla üretimi için gerçekçi yerel yığın döngüsü eksiktir.
6. **Kırılgan Eşyalarda Darbe/Düşme Kırılması Yokluğu ([Stage1VisualHotbarAndInventoryUi.cs:65, 67, 97, 99, 604-613](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L65-L99), [ModRegistry.cs:1632-1633](../../Assets/_Stratocraft/Core/Modding/ModRegistry.cs#L1632-L1633)):**
   - `GlassPane` (77), `RoofTile` (75), `ClayCruciblePot` (45) ve `ClayTuyerePipe` (43) `32..64` adet üst üste istiflenebilir ve yüksekten düşme, yuvarlanma veya savaş darbesi altında kırılma / hasır sandık (`StrawShippingCrate`) gereksinimi taşımaz.
7. **İskelede (`ModularScaffoldingKit`) Üst Kat Malzeme Erişimi Eksikliği ([Stage1TimberSiteRigController.cs:1197-1281, 2082-2108, 2176-2185](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L1197-L1281)):**
   - `WoodScaffolding` `2×2×2m` yürünebilir platform ve 3 korkuluk sağlar; ancak üzerinde **dış cephe mini malzeme paleti / kova askısı** yoktur. Yerden `8.0m` (`14.0m` vinçli) düz küresel `SiteMaterialPile` menzili 3.–4. kat yükseklikte ya yapay biçimde havadan çeker ya da oyuncuyu her tuğla için aşağı inip çıkmaya zorlar.
8. **`[F4]` Yaratıcı Mod vs Hayatta Kalma Ağırlık Ayrımı ([Stage1InteractivePlayController.cs:4489-4496, 6221-6234](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4489-L4496), [Stage1HolsterAndBackpackController.cs:283-307](../../Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L283-L307), [PhysicalCharacterControllerSystem.cs:319-323](../../Assets/_Stratocraft/Character/Systems/PhysicalCharacterControllerSystem.cs#L319-L323)):**
   - Mevcut kodda `IsCreativeMode == true` vitalleri ve uçuşu açar ([Stage1PlayerMovementBridge.cs:1302-1351](../../Assets/_Stratocraft/Character/Stage1PlayerMovementBridge.cs#L1302-L1351)), ancak **Hayatta Kalma modunda da envanter kütle cezası zaten `0 kg` olduğundan `[F4]` ile Hayatta Kalma arasında taşıma farkı yoktur.** Yeni kütle bantları eklendiğinde `[F4]`'ün yük/istif limitini açıkça bypass etmesi şarttır.
9. **Ağır İnşaat / Taşıma İşlerinin Açlık ve Susuzluk Harcamaması ([ThermalAndBiologySystem.cs:255-290](../../Assets/_Stratocraft/Character/Systems/ThermalAndBiologySystem.cs#L255-L290), [Stage1InteractivePlayController.cs:6950-6952](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6950-L6952)):**
   - `StepSurvivalMetabolismAndBleedOut` (`L255-275`) baz tüketimi sabit `1.15 kcal/s` ve `0.072 %/s` olarak hesaplar; `activeEffort` çarpanı (`1.45×`) ise **yalnızca** `CurrentSpeed > 4.2f || IsActiveAttackSwing` (`L6950`) ile tetiklenir. Kürek kazma, balta/keski savurma, ağır yük taşıma, el arabası itme ve tokmakla beton sıkıştırma `hunger/thirst` tüketimini hiç artırmaz.

---

## Sonraki Adım (DOK3 ve DOK4 Bağlantısı)

- [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md): Yukarıdaki bulgular ışığında **4 beton karışımı kimyası**, **tarihsel + arkanik sıkıştırma araçları**, **Su/Lav'ı %100 koruyan özel `0.20 m` Bingham viskoz beton çözücüsü**, **tüm-oyun QoL / ortaçağ yarı-otomasyonu** ve **12 zincirleme gerçekçilik kuralı** literatürünü araştırır.
- [DOK4](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md): Bu rapordaki tüm dosya ve satır adreslerini baz alarak faz faz uygulama planını çıkarır.
