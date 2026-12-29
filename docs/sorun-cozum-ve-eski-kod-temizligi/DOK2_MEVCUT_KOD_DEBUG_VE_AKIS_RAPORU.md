# DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)

[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | **DOK2: Mevcut Kod Debug ve Akış Raporu** | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **Denetim Kapsamı & Sıfır Tahmin İlkesi:**
> Bu rapor, `Assets/_Stratocraft/` altındaki gerçek `.cs` kaynak dosyalarının satır satır okunmasıyla doğrulanmış çağrı zincirlerini, veri akışlarını, değişken atamalarını ve çakışan eski çöp kod yollarını belgelemektedir.
> - **Karar Günlüğü:** [`DECISIONS.md`](../../DECISIONS.md) (`DEC-01..DEC-05`)
> - **Ön Denetim Belgesi:** [`SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md`](../SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md)
> - **İlgili Hedef / Kabul Kriterleri:** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) (`IP-1..IP-5`, `AK-01..AK-25`)

---

## 1. Yönetici Özeti — Sistemin Kök Hastalığı

Mevcut kod tabanında **5 kritik altsistem**, yeni eklenen fiziksel şantiye sistemleri ile **silinmeden bırakılmış eski kod yollarının** aynı girdi/kare (`Update`) içinde yarışması nedeniyle bozulmaktadır:

1. **Merkezi Artı-İşareti (`+`) Yerine 9 Farklı Koni & Mesafe Tarayıcısı (`DEC-01`, `#1..#7, #18, #25`):** `[E]` ve `[K]` tuşları tek bir 3B ışın (`SingleCrosshairRaycaster`) yerine her kontrolcünün kendi `dot >= 0.82..0.88` koni formülüne ve `FindNearest*` (`sqrMagnitude`) mesafe taramalarına düşmektedir. Üstelik `TryInteractWithRig` ve `TryInteractWithNearestStation` içinde kamera (`playerCam`) verilse bile bakışsız yakınlık dalları hâlâ çalışmaktadır.
2. **Fiziksel-Tek Taşıma Baypası & Çift Yollu `0.46 m` Beyaz Taş Küpü (`DEC-02`, `#9, #10, #17, #20, #21, #22`):** `!holsterCtrl.IsCreativeMode` baypası yüzünden `[F4]` Yaratıcı Modda tuğla ve beton kovaları `CarryCore` yerine hotbar'a akmaktadır. Yere bırakılan `AdobeBrick`, `InventoryWeightAndEncumbranceSystem.cs:951` satırında `PhysicalItemArchetype.ArchitecturalBlock` olarak eşlendiği ve `subId == 0` ile `PhysicalItemMeshFactory.cs:616` varsayılanına düştüğü için `0.46 m` beyaz/gri `Stone` küpüne dönüşmektedir. İki elde tutulan tuğla proxy'si ise kameraya `(0, -0.26, 0.56)` konumundan `scale = 1` ile bağlanarak ekranın ortasını kapatmaktadır.
3. **Kılıç/Katana Savurma İzinde Erken `return` Sızıntısı (`#19`):** `UpdateBladeSwingTrailMesh` (`Stage1CombatFeedbackAndArenaBridge.cs:978`) içinde `!combatBridge.AreBladePointsValid` olduğunda `_trailMesh.Clear()` (`L981`) çalışmadan fonksiyondan çıkıldığı için `Fencing_Punta` yeşil izleri (`Color32(110, 255, 195, 255)`, `L997`) havada donup kalmaktadır.
4. **U4 Tuğla Hattında Görselsiz Geçişler ve Kopuk Fırın Yükleme (`#11, #12, #13, #22, #23`):** `TryStepBrickMoldVisual` ve `TryLoadGreenBrickIntoDryingRackVisual` yalnızca veri katmanına pas veren 1 satırlık sarmalayıcılardır (sıfır 3B kum/kil/tuğla görseli). `BrickDryingRack` `[E]` kolu eldeki `CarryKind.GreenBrickStack` yükünü okumaz; `ClampKiln` `[E]` kolunda ise kuru tuğla yükleme, yakıt ekleme veya çamur sıvama dalı **hiç yazılmamıştır**.
5. **Eski Katı Beton Küpü Hayaleti + `InjectPour` Çağırmayan `[RMB]` Yutucu (`DEC-03`, `#15, #24`):** `Stage1TimberPlacementPreviewController.cs:1954-1957` ve `L3143-3147` elde `FreshConcreteBucket` varken `0.84 × 0.44 × 0.84 m` yeşil katı küp hayaleti çizer. Daha da kritiği, `Stage1InteractivePlayController.cs:6729` satırında ilk çalışan `TryHandleSurvivalConstructionToolOrMaterialClick` (`L15693-15703` ve `L15730-15739`) açık zemine dökümde `_concreteSlurrySystem.InjectPour(...)` **hiç çağırmayan** `HandleRigidTimberConcreteBlowoutOrSpill` (`L15755-15759`) fonksiyonunu çalıştırıp `return true` ile çıkınca, gerçek `InjectPour` çağrısının bulunduğu `TryPlaceFreeWorldConstructionMaterialRightClick` (`L6739` -> `L16565`) **tamamen bloke olur**!

---

## 2. Bozuk Altsistemlerin Adım Adım Çağrı Zinciri ve Veri Akışı Analizi

### 2.1. Altsistem 1 — `[E]` / `[K]` Etkileşim & Crosshair Hedefleme (`DEC-01`: Koni `dot` ve `FindNearest*` Tuzakları)

#### A. `[E]` Tuşu Gerçek Çağrı Sırası (`Stage1InteractivePlayController.cs:6451-6585`)

`Update()` içinde `keyEJustPressed == true` olduğunda sistem tek bir merkezi ışın atmaz; sırayla **11 ayrı kontrolcüyü** `consumedEarlyInteract` bayrağıyla yarıştırır:

```mermaid
flowchart TD
    EKey["[E] Tuşu Basıldı (Stage1InteractivePlayController.cs:6451)"] --> U4["1. TryHandleInteractU4SiteRig (L6453) -> TryFindBestAimedU4Entity (SiteRigCtrl:4967)"]
    U4 -->|"TUZAK: Koni dot >= 0.82/0.86 (OBB/Collider yok!)"| U4Hit["Kalıp/Raf/Fırın/Kızak (yanına bakınca da vurur)"]
    U4 -->|false| Rig["2. TryInteractWithRig (L6465) -> SiteRigCtrl:6764"]
    Rig -->|"TUZAK 1 (L6783): Kucak doluysa BAKIŞSIZ TryDepositFromHolsterCarryIntoNearestPallet (L5908 -> L5842)"| PileHit["3.8m içindeki en yakın palete bakmadan boşaltır!"]
    Rig -->|"TUZAK 2 (L6791): FindAimedRig (dot >= 0.84, L7203) veya cam==null ise FindNearestRig"| RigHit["Vinç / İskele"]
    Rig -->|"TUZAK 3 (L6795): TryInteractWithNearestStation (L7820)"| StHit["FindAimedStationIndex (dot >= 0.84, L7223) -> -1 dönerse L7834 TryBatchFeedNearestStationFuel -> FindNearestStationIndex (L5430, BAKIŞSIZ!) + Brazier sqrMagnitude (L5447)"]
    Rig -->|false| LooseM["3. TryPickupLooseAimedMasonryPiece (L6484 -> RigidTimberBridge:4580)"]
    LooseM -->|"Gerçek Raycast (TryRaycastAnyPiece), ancak ortak hakeme bağlı değil"| Int["4. TryInteract (L6506 -> InteriorCtrl:2617-2635)"]
    Int -->|"TUZAK 4 (L2617, L2624): FindNearestFixture (BAKIŞSIZ 2.25m/6.5m chinking)"| Chink["Bakmadan duvar chinking"]
    Int -->|"TUZAK 5 (L2635 -> L408): FindTargetedOrNearestFixture -> OBB Raycast (L416) başarısızsa Koni dot >= 0.88 (L440)!"| FixHit["Kapı/Mobilya koniyle tetiklenir"]
    Int -->|false| Drop["5. FindBestAimedDroppedWorldItemIndex (L6565 / L12160 -> MiningCtrl:1642)"]
    Drop -->|"TUZAK 6 (L1663-1672): along >= 0.10, dot >= 0.88, allowedRadius = 0.36/0.30m silindir"| DropHit["Eşya yanındaki boş toprağa bakınca eşya yakalanır"]
```

#### B. `[K]` Tuşu Sökme Çağrı Sırası (`Stage1InteractivePlayController.cs:6224-6274`)

```mermaid
flowchart TD
    KKey["[K] Tuşu Basıldı (Stage1InteractivePlayController.cs:6224)"] --> TimberK["1. TryRetrieveAimedTimberPiece (RigidTimberBridge:4527) — Gerçek Raycast"]
    TimberK -->|false| BpK["2. TryRemoveAimedBlueprint (L6224)"]
    BpK -->|false| CartK["3. TryDismantleNearestIdleCart (L6228 -> LogArchCartCtrl:408)"]
    CartK -->|"TUZAK A (L413): Sadece XZ mesafesi <= 3.5f (BAKIŞSIZ!)"| CartDel["Arkanı dönükken boş el arabasını söker!"]
    CartK -->|false| U4K["4. TryDismantleAimedU4SiteRigKeyK (L6232 -> SiteRigCtrl:4786)"]
    U4K -->|"TUZAK B (L4794): TryFindBestAimedU4Entity (dot >= 0.82/0.86 koni)"| U4Del["Koniyle U4 söker + hatalı iade"]
    U4K -->|false| RigK["5. TryDismantleNearestRigKeyK (L6236 -> SiteRigCtrl:6618)"]
    RigK -->|"TUZAK C (L6627): FindAimedRig (dot >= 0.84) / cam==null FindNearestRig"| StK["TryDismantleNearestStationKeyK (L6666)"]
    StK -->|"TUZAK D (L6675-6707): FindAimedStationIndex (dot >= 0.84) -> -1 ise SiteTarpaulinShed (3.8m) & SiteBrazier (3.4m) BAKIŞSIZ sqrMagnitude!"| ShedDel["Branda ve Mangalı arkan dönükken söker!"]
    RigK -->|false| FixK["6. TryDismantleNearestFixtureKeyK (L6240 -> InteriorCtrl:1045)"]
    FixK -->|"TUZAK E (L1055-1056): FindTargetedOrNearestFixture (dot >= 0.88 koni) / aim==null FindNearestFixture(3.0m)"| FixDel["Mobilya/kapı koniyle sökülür"]
    FixK -->|false| PileK["7. MiningCtrl.HasAimHit <= 4.0m -> TryFindNearestSitePile(pryPos, 1.35f) (L6247-6250)"]
    PileK -->|"TUZAK F: Vuruş noktası etrafında 1.35m küre taraması (palete doğrudan çarpma şartı yok)"| PileDel["Palet yanındaki zemine bakınca palet kırılır"]
```

#### C. Doğrulanmış Tüm Koni & `FindNearest*` Noktalarının Kesin Envanteri

| Dosya & Satır | Fonksiyon / Sembol | Mevcut Mekanizma (Doğrulanan Kod) | Neden `DEC-01`'i İhlal Ediyor? |
| :--- | :--- | :--- | :--- |
| [Stage1TimberSiteRigController.cs:4967-5010](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4967-L5010) | `TryFindBestAimedU4Entity` | `dot < (isLowGround ? 0.82f : 0.86f)` (`L4988-4989`); `score = camDist - dot * radiusBonus` | `dot = 0.82` yaklaşik **35° yarı-açılı koni** (~70° toplam çap)! `Collider`/OBB kesişimi yok; duvar/zemin arkası gizlenmiyor. |
| [Stage1TimberSiteRigController.cs:7203-7243](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L7203-L7243) | `FindAimedRig` & `FindAimedStationIndex` | `dot < 0.84f` (`L7215`, `L7236`); ~33° yarı-açılı koni | Artı işareti (`+`) dışındayken vinç/istasyon seçer; `playerCam == null` olduğunda `FindNearestRig`/`FindNearestStationIndex` geri düşer (`L6627, 6675, 6791, 7830`). |
| [Stage1TimberSiteRigController.cs:7799-7818](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L7799-L7818) | `FindNearestStationIndex` | Saf `(pos - stPos).sqrMagnitude <= bestSq` taraması | Doğrudan çağrıldığı canlı noktalar: `L5430` (`TryBatchFeedNearestStationFuel` — `L7834` üzerinden `[E]` ile tetiklenir!), `L5529` (`TryBatchChiselNearestMasonsTable`), `L6551` (`TryCycleNearestStationProfile`), `L6560` (`TryGetNearestStationHudHint`). |
| [Stage1TimberSiteRigController.cs:6679-6714](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6679-L6714) | `TryDismantleNearestStationKeyK` | `SiteTarpaulinShed` (`3.8m`) ve `SiteBrazier` (`3.4m`) saf `sqrMagnitude` taraması | `FindAimedStationIndex` `-1` döndüğünde bile bakış kontrolü olmadan branda/mangalı söker! |
| [Stage1TimberSiteRigController.cs:448-475](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L448-L475) & [L5842-5860](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5842-L5860) | `TryFindNearestSitePile` | Saf `SysVec3.DistanceSquared` mesafe taraması | Canlı çağrılar: `SiteRigCtrl:5256` (kızak), `L5908` (`TryDepositFromHolsterCarryIntoNearestPallet` -> `L6785` bakışsız!), `PlayCtrl:6250, 15246, 20285, 21566, 22109`, `InteriorCtrl:4231, 4237`. |
| [Stage1TimberInteriorController.cs:408-458](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L408-L458) | `FindTargetedOrNearestFixture` | 1. adım OBB raycast (`L416-430`), başarısızsa 2. adım **`dot >= 0.88f` koni** (`L433-455`) | `dot = 0.88` (~28° koni) nedeniyle kapı/mobilya kenarının dışına bakınca yine de tetiklenir. |
| [Stage1TimberInteriorController.cs:3643-3655](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L3643-L3655) | `FindNearestFixture` | Saf `(_fixtures[i].Position - pos).sqrMagnitude` | Canlı çağrılar: `L1056` (`TryDismantleNearestFixtureKeyK` fallback), `L2617` & `L2624` (chinking), **`L4941`** (HUD ipucu! `L4927` `dot >= 0.84f` konisi başarısız olunca `2.75m` içindeki en yakın mobilyanın HUD ipucunu ekrana basar -> **`#18` HUD çakışması!**). |
| [Stage1MatterCrystalAndMiningController.cs:1642-1684](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L1642-L1684) | `FindBestAimedDroppedWorldItemIndex` | `along >= 0.10f`, `dot >= 0.88f`, `allowedRadius = dist <= 1.45f ? 0.36f : 0.30f` | Gerçek `Physics.Raycast` / sıkı OBB yerine `60–72 cm` çapında sanal silindir kullanır; iki eşyanın arasındaki boş toprağa bakınca yandaki eşyayı çeker (`#3`). |
| [Stage1LogArchCartController.cs:408-424](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1LogArchCartController.cs#L408-L424) | `TryDismantleNearestIdleCart` | Saf `Vector2.Distance` XZ `<= 3.5f` (`L413`) | `Stage1InteractivePlayController.cs:6228` üzerinden `[K]` basıldığında oyuncunun arkasındaki boş el arabasını bakmadan söker (`#7`). |

---

### 2.2. Altsistem 2 — Yerden Eşya Alma, Üretim Çıktısı, `[F4]` Hotbar Kaçağı, `0.46 m` Beyaz Küp ve Kamera Kapanması (`DEC-02`)

#### A. `[F4]` Yaratıcı Mod & Envanter Hotbar Sızıntısı (`#10, #17, #22`)

Aşağıdaki akış, ağır/hacimli malzemelerin (`FiredBrick`, `AdobeBrick`, `RoofTile`, `AshlarBlock`, `TimberPlank`, `FreshConcreteBucket..HydraulicResonanceConcreteBucket`, `MortarBucket`, `SteelHBeamColumn`, `SteelXBraceAndDeck`) Survival'da yasaklı olmasına rağmen **`4` ayrı kaçak kapısından** hotbar/çantaya nasıl sızdığını gösterir:

```mermaid
flowchart TD
    subgraph Leak1["Kaçak 1: Yerden [E] ile Alma (MiningCtrl:2415-2481)"]
        P1["isPhysicalCarryOnly == true (L2415-2429)"] --> P2{"if (isPhysicalCarryOnly && !holsterCtrl.IsCreativeMode) (L2431)"}
        P2 -->|"Survival (IsCreativeMode == false)"| Carry["CarryCore.TryPickupPhysicalFullBucket / TryPickupPhysicalBulkOrObject (L2441-2459)"]
        P2 -->|"[F4] Creative (IsCreativeMode == true) -> BAYPAS!"| InvAdd["InventoryUi.TryAddHarvestedWorldItem (L2474)"]
    end

    subgraph Leak2["Kaçak 2: Envanter & Stack Kuralları (HotbarUi & WeightSystem)"]
        InvAdd --> W1["GetPocketMaxStack (WeightSystem:405): IsCreativeMode -> CreativeFallbackPocketStack = 64 (L417)!"]
        W1 --> H1["TryAddHarvestedWorldItem (HotbarUi:687, 721): !IsCreativeMode engeli atlanır -> HotbarSlots[Selected] doldurulur!"]
        AddI["AddItem (HotbarUi:2724, 2774, 2784)"] --> H2["CanStackWith (HotbarUi:251-328): AdobeBrick(L303), MortarBucket(L308), AshlarBlock(L309), FiredBrick(L310), RoofTile(L311), FreshConcreteBucket(L325), Grobeton..Hydraulic(L327) = TRUE!"]
    end

    subgraph Leak3["Kaçak 3: Üretim & İstasyon Çıktıları"]
        Cr1["BuildSlotForCraftOutput (HotbarUi:1804-1835)"] --> CrOut["FreshConcreteBucket x4 (L1805), FiredBrick x4 (L1821), AshlarBlock x4 (L1823), RoofTile x4 (L1825), MortarBucket x4 (L1831), AdobeBrick x4 (L1833)"]
        Mt1["MortarMixingTrough (InteriorCtrl:3196)"] --> MtOut["TryAddHarvestedWorldItem(FreshConcreteBucket, 0, 4)"]
        U4Out["BrickDryingRack / ClampKiln [E] Boşaltma (SiteRigCtrl:5177, 5224)"] --> U4Leak["!holsterCtrl.IsCreativeMode baypası -> DeliverItemOrExternalFallback -> Hotbar!"]
    end

    subgraph Leak4["Kaçak 4: [F2] Şantiye Destek Sandıkları (PlayCtrl:17878-17930)"]
        F2["PrepareConstructionSitePadAndKit"] --> Chest["SpawnStockedSiteSupplyChest: FreshConcreteBucket x192 (L17878), Grobeton x64 (L17879), FiredBrick x256 (L17885), MortarBucket x64 (L17886), SteelHBeam x128 (L17924)"]
    end
```

#### B. `AdobeBrick` Neden Yerde `0.46 m` Düz Beyaz/Gri `Stone` Küpü Oluyor? (`#20` — Çift Kök Neden!)

Kaynak dosya doğrulamasıyla bu hatanın **iki ayrı yolun aynı `0.46 m` gri taş küpünde birleşmesinden** kaynaklandığı kesin olarak tespit edilmiştir:

1. **Birincil Aktif Yol (`AdobeBrick` -> `ArchitecturalBlock` -> `Stone` `0.46 m` Küp):**
   - `Stage1TimberSiteRigController.cs:5165` ve `Stage1InteractivePlayController.cs:6501` yere düşen yaş/kerpiç tuğlayı **`subId: 0`** ile doğurur: `SpawnPhysicalWorldItem(..., InventoryItemKind.AdobeBrick, subId: 0, ...)`.
   - `Stage1MatterCrystalAndMiningController.cs:1577` içinde `tempSlot.MapToPhysicalArchetype()` çağrılır -> `Stage1VisualHotbarAndInventoryUi.cs:210, 245` `s_KindToArchetypeLut[67]` dizisini okur -> bu tablo `InventoryWeightAndEncumbranceSystem.cs:951` satırında doldurulmuştur:
     ```csharp
     lut[CanonicalInventoryItemIds.AdobeBrick] = PhysicalItemArchetype.ArchitecturalBlock;
     ```
     *(Dikkat: `FiredBrick` için `FiredBrickItem` (`L953`), `AshlarBlock` için `AshlarBlockItem` (`L952`), `RoofTile` için `RoofTileItem` (`L954`) varken `AdobeBrick` için özel tuğla arketipi yoktur; genel küp `ArchitecturalBlock` atanmıştır!)*
   - `Stage1MatterCrystalAndMiningController.cs:1580-1583` bu arketip `!= None` olduğu için `PhysicalItemMeshFactory.GetOrCreateMesh(ArchitecturalBlock, subId: 0, ...)` ve `GetWorldGroundScale(ArchitecturalBlock, ...)` çağırır:
     - `PhysicalItemMeshFactory.cs:616` (`ResolvePrimaryMaterialId`): `ArchitecturalBlock` için case yoktur; `_ => subMaterialId != 0 ? subMaterialId : MaterialIdCatalog.Stone` dalına düşer!
     - `PhysicalItemMeshFactory.cs:425` (`GetWorldGroundScale`): `PhysicalItemArchetype.ArchitecturalBlock => new Vector3(0.46f, 0.46f, 0.46f)` döndürür!
   - **Sonuç:** `AdobeBrick` yerde `0.46 × 0.46 × 0.46 m` düz beyaz/gri taş küpü olarak çizilir!
2. **İkincil Yedek Yol (`archetype == PhysicalItemArchetype.None`):**
   - `Stage1MatterCrystalAndMiningController.cs:1584-1596`: Arketipi `None` dönen herhangi bir eşya için `byte displayMat = subId != 0 ? subId : MaterialIdCatalog.Stone;`, `shapeId: 1` (tam küp) ve `worldScale = new Vector3(0.46f, 0.46f, 0.46f)` üretilir.

> [!IMPORTANT]
> **Geliştirici Uyarısı (`DOK4` için):** Sadece `SpawnPhysicalWorldItem` içindeki `else` bloğunu (`L1584`) düzeltmek `#20`'yi **ÇÖZMEZ!** `InventoryWeightAndEncumbranceSystem.cs:951` satırındaki `AdobeBrick -> ArchitecturalBlock` eşlemesi de özel `AdobeBrickItem` / `GreenBrickItem` tuğla prizması + `MaterialIdCatalog.AdobeBrickBlock` / `Clay` rengine bağlanmalıdır.

#### C. İki Elde Tutulan Tuğla Neden Kameranın Ortasını Kapatıyor & Kova Neden Tek El Değil? (`#21`)

`Stage1HolsterAndBackpackController.cs:4736-4755` ve `L4853-4895` (`EnsureShoulderTimberLogProxyInitialized`):

- **Kamera Önü Dev Konumlandırma (`L4736-4749`):**
  - `bool isTwoHandPhysical = CarryCore.PhysicalCarry.IsCarrying && !IsCarryingShoulderLog && !IsCarryingBrickHod;` (`L4736`)
  - `spinePivot == null` olup `Main Camera` altına bağlandığında (`L4737`), proxy **`localPosition = new Vector3(0.0f, -0.26f, 0.56f)`** (`L4740`) ve **`localScale = Vector3.one`** (`L4749`) ile kameradan yalnızca `56 cm` öne konur!
  - `L4885-4890`: Tuğla istifi `brickCount = Clamp(count, 1, 6)` için `for (b = 0..brickCount-1)` döngüsünde `y0 = -0.10f + b * 0.092f`, genişlik `0.36 m` (`-0.18..+0.18`), derinlik `0.22 m` (`-0.11..+0.11`) üst üste yığılır. `4` tuğlada üst kenar `y = -0.10 + 3*0.092 + 0.082 = +0.258 m` olur -> kamera merkezine göre `Y = -0.26 + 0.258 = -0.002 m` (tam merkezi `+` nişangâhının üstü!) ve `Z = 0.56 - 0.11 = 0.45 m` mesafede kameranın ön görüş koridorunu dev tek renkli kutu gibi kapatır!
  - Üstelik `ResolvePhysicalCarryVisualMaterial` (`L4911-4920`) `GreenBrickStack` (`AdobeBrick`) için `MaterialIdCatalog.AdobeBrickBlock` verirken, `FiredBrick` dışındaki tüm tuğlaları tek düz renkli `EmitBoxTris` prizmasıyla çizer.
- **Kova Tek El Değil, Çift Kutu (`L4864-4870`):**
  - `CarryCore.PhysicalCarry.Kind == CarryKind.DualBuckets` dalı `X = [-0.30..-0.02]` ve `X = [+0.02..+0.30]` koordinatlarında kameranın tam ortasında **iki büyük ahşap kutu** çizer; tek elde sağ-alt kadrajda sapından sarkan gerçek tek kova modeli yoktur!

---

### 2.3. Altsistem 3 — Kılıç / Katana Savurma İzi Yaşam Döngüsü (`#19`)

Çağrı zinciri: `Stage1CombatFeedbackAndArenaBridge.cs:246` -> `UpdateBladeSwingTrailMesh(combatBridge)` (`L976-1030`):

```mermaid
flowchart LR
    Tick["Her Kare (L246): UpdateBladeSwingTrailMesh(combatBridge)"] --> Guard1{"L978: _trailMesh == null || !combatBridge.AreBladePointsValid ?"}
    Guard1 -->|"EVET (Kılıç kına girdi / silah değişti / noktalar geçersiz)"| EarlyRet["ERKEN RETURN! _trailMesh.Clear() ÇAĞRILMAZ!"]
    EarlyRet --> Frozen["BUG #19: Eski yeşil Fencing_Punta (110,255,195) üçgenleri havada SONSUZA DEK DONAR!"]
    Guard1 -->|HAYIR| Guard2{"L979: SlashPhase != ActiveFullArcSwing && Thrust < 0.15m ?"}
    Guard2 -->|EVET| ClearOk["L981: _trailPointCount = 0; _trailMesh.Clear(); return;"]
    Guard2 -->|HAYIR| DistCheck{"L986: Distance(_trailTipHistory[0], tipPt) < 0.03f ?"}
    DistCheck -->|"EVET (Uç durdu ama faz henüz değişmedi)"| Stall["ERKEN RETURN! Zaman aşımı (TTL) temizliği yok!"]
    DistCheck -->|HAYIR| Build["L992-1028: Yeni şerit vertex + Fencing_Punta Color32(110,255,195,255) (L997) -> Mesh güncelle"]
```

**Doğrulanan Kesin Satırlar ([Stage1CombatFeedbackAndArenaBridge.cs:976-999](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1CombatFeedbackAndArenaBridge.cs#L976-L999)):**
- **`L978`:** `if (_trailMesh == null || !combatBridge.AreBladePointsValid) return;` — Hatanın 1 numaralı sebebi. Silah kına alındığında, hotbar slotu değiştiğinde veya `AreBladePointsValid` `false` olduğunda `_trailMesh` içindeki son savurma üçgenleri **asla silinmez**.
- **`L981`:** `if (_trailPointCount > 0) { _trailPointCount = 0; _trailMesh.Clear(); }` — Yalnızca `AreBladePointsValid == true` iken erişilebiliyor.
- **`L986`:** `if (_trailPointCount > 0 && Vector3.Distance(_trailTipHistory[0], tipPt) < 0.03f) return;` — Zaman tabanlı solma/temizleme (TTL) yok; bıçak ucu hareket etmeyi bıraktığında önceki şerit sönümlenmeden kalıyor.
- **`L997`:** `CombatMartialStance.Fencing_Punta => new Color32(110, 255, 195, 255)` — Ekran görüntüsünde (`media_1798526243104_260bf12d.jpg`) havada asılı kalan parlak yeşil çizgilerin kesin renk kaynağı.

---

### 2.4. Altsistem 4 — U4 Tuğla / Kurutma Rafı / Sahra Fırını Akışı (`#11, #12, #13, #22, #23`)

Tüm U4 görsel kurulumu, `[E]` etkileşimi ve `[K]` sökümü `Stage1TimberSiteRigController.cs` içindedir. Mevcut veri ve görsel akışındaki **6 kopuk halka** aşağıda gösterilmiştir:

```mermaid
flowchart TD
    M0["BrickMold Yerleşimi (TryPlaceBrickMoldVisual, L4570-4621)"] -->|"Sadece statik çerçeve/kutu mesh'i"| M1["[E] TryHandleInteractU4SiteRig (kind==1, L5117-5169)"]
    M1 -->|"KOPUKLUK 1 (L5127, L5136): !holsterCtrl.IsCreativeMode baypası -> [F4]'te kum/kil olmadan bedava adım!"| M2["TryStepBrickMoldVisual (L4624-4639)"]
    M2 -->|"KOPUKLUK 2 (L4637): Sadece StationsAndPiles.TryStepBrickMoldOperation çağırır -> _brickMoldVisuals[i] HİÇ GÜNCELLENMEZ (kum/kil görseli YOK!)"| M3["StruckFlat -> Demold (L5150-5169): 2 ele CarryKind.GreenBrickStack verir"]
    M3 -->|"Oyuncu 2 elde GreenBrickStack ile BrickDryingRack'e gider"| R1["[E] BrickDryingRack (kind==2, L5171-5202)"]
    R1 -->|"KOPUKLUK 3 (L5177): Kuru tuğla varsa !IsCreativeMode baypasıyla [F4]'te envantere döker!"| R2["KOPUKLUK 4 (L5188-5195): CarryCore.PhysicalCarry'deki GreenBrickStack HİÇ OKUNMAZ! Bunun yerine çantadan ClayLump tüketip dummy green slot üretir!"]
    R2 -->|"TryLoadGreenBrickIntoDryingRackVisual (L4703)"| R3["KOPUKLUK 5 (L4703-4704): 1 satırlık veri çağrısı -> _dryingRackVisuals[i] üzerine 3B tuğla / ıslak->kuru renk geçişi ÇİZİLMEZ!"]
    R3 -->|"Oyuncu kuru tuğlayla ClampKiln'e gider"| K1["[E] ClampKiln (kind==3, L5203-5239)"]
    K1 -->|"KOPUKLUK 6 (L5209-5238): Sadece Ateşle (!IsLit) ve Boşalt (IsFiringComplete) var! Kuru tuğla yükleme, yakıt besleme, çamur sıvama ve ıslak tuğla uyarısı HİÇ YOK!"| KEnd["Boş/kısmi fırına tuğla dizilemez; [F4]'te boşaltma yine hotbar'a kaçar (L5224)!"]
```

**U4 `[K]` Söküm Hataları ([Stage1TimberSiteRigController.cs:4786-4835](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4786-L4835)):**
- **`BrickMold` (`L4796-4807`):** `TryRemoveBrickMold(id, out _)` sonrası **`InventoryItemKind.TimberPlank` (`1` adet)** iade eder (`L4801`) — oyuncu kalıbın kendisini geri alamaz, kalıp tahtaya dönüşüp yok olur (`#12`)!
- **`BrickDryingRack` (`L4809-4821`):** `TryRemoveBrickDryingRack(id)` çağırır, içindeki tuğlaları veya rafın kendisini **hiç iade etmez** (`0` drop).
- **`ClampKiln` (`L4823-4834`):** Sıcaklık (`> 80°C`) kontrolü olmadan `TryRemoveClampKiln(id)` çağırır ve içindeki tuğla/yakıtı **hiç iade etmez** (`0` drop).

---

### 2.5. Altsistem 5 — Akışkan Sıvı Beton vs Eski Katı Küp Hayaleti ve `[RMB]` Yakalama Sırası (`DEC-03`, `#15, #24`)

Bu altsistemde **iki katmanlı çakışma** mevcuttur: (1) Görsel önizleme katmanı katı yeşil küp çizer; (2) `[RMB]` tıklama katmanı açık zemin dökümünde `InjectPour` çağırmadan tıklamayı yutar!

```mermaid
flowchart TD
    Hold["Oyuncu [5] TzBeton (FreshConcreteBucket) tutuyor (DEC-02 hotbar kaçağı!)"] --> Prev["Kare Başı Önizleme: Stage1InteractivePlayController.cs:5075 -> StepPreviewAndPlacement"]
    Prev --> AutoK["TimberPlacementPreviewCtrl:1954-1957: FreshConcreteBucket..Hydraulic -> TimberBuildPreviewKind.FreshConcreteBucket"]
    AutoK --> FreeP["L2189: IsFreeWorldSchoolPreviewKind == true -> StepFreeWorldSchoolPiecePreview (L3170)"]
    FreeP --> CubeGhost["BUG #24 (L3143-3147, L3240-3251, L3390-3395, L3598): halfExtents=(0.42, 0.22, 0.42) -> 0.84x0.44x0.84m YEŞİL KATI KÜP HAYALETİ + '✅ Taze Beton Dökümü | [Sağ Tık] Yerleştir'!"]

    Click["Oyuncu [RMB] Tıklar (PlayCtrl:6724-6740)"] --> DragCheck{"L5049: _siteLinkDragSession (DragBuildToolMode.ConcretePour, L19893) veya CourseAssist (L18183) aktif mi?"}
    DragCheck -->|EVET| DragSwallow["_siteLinkDragConsumedClickThisFrame / _timberPreviewConsumedClickThisFrame = true -> L6725 & L6737 bloke!"]
    DragCheck -->|HAYIR| Step1["1. L6729: TryHandleSurvivalConstructionToolOrMaterialClick(isRightClick: true) -> L15662 (hotbar) & L15706 (DualBuckets)"]
    Step1 --> FormHit{"L15669 / L15716: TryRaycastAimedPiece -> Kalıp/Beton parçası mı?"}
    FormHit -->|"EVET (Kalıp/Donatı)"| PourBridge["RigidTimberBridge.TryPourConcreteOnPiece (L11063): FormworkPanel ise InjectPour (L11106); ConcreteElement ise sadece _pieceFillRatio01 float'ı artar (L11160-11210) — Creative'de tek tıkta katılaşır!"]
    FormHit -->|"HAYIR (Açık Zemin, L15693 / L15730)"| BrokenSpill["BUG #15: TriggerPourStream + HandleRigidTimberConcreteBlowoutOrSpill (L15755)!"]
    BrokenSpill -->|"L15755-15759: SADECE 34 geçici parçacık + SyncFromSystem(PendingDirtyMask==0)! _concreteSlurrySystem.InjectPour() HİÇ ÇAĞRILMAZ! return true!"| Blocked["toolOrMasonryConsumedClick == TRUE!"]
    Blocked -->|"L6737: !toolOrMasonryConsumedClick == FALSE"| DeadPour["2. L6739: TryPlaceFreeWorldConstructionMaterialRightClick (L16552-16601) — GERÇEK _concreteSlurrySystem.InjectPour() (L16565) ULAŞILAMAZ / YUTULUR!"]
```

**Doğrulanan Kritik Kod Noktaları:**
1. **Eski Yeşil Katı Küp Hayaleti (`Stage1TimberPlacementPreviewController.cs`):**
   - Enum değerleri `L52-55`: `FreshConcreteBucket = 32`, `GrobetonLevelingBucket = 33`, `RomanPozzolanaConcreteBucket = 34`, `HydraulicResonanceConcreteBucket = 35`.
   - Hotbar'dan otomatik hayalet açma `L1954-1957`.
   - `IsFreeWorldSchoolPreviewKind` yönlendirmesi `L2189` -> `StepFreeWorldSchoolPiecePreview` (`L3170-3325`).
   - Katı küp ölçüleri `L3141-3147`: `GrobetonLevelingBucket` `(0.45, 0.09, 0.45)`, diğer 3 beton kovası `(0.42, 0.22, 0.42)` -> `EmitBox` + `EmitWireframeBox` (`L3390-3395`) yeşil yarı-saydam katı kutu.
   - Etiket `L3598-3601`: `"Taze Beton Dökümü"`, `"Grobeton Tesviye Tabakası"`, `"Roma Puzolan Betonu"`, `"Hidrolik Rezonans Betonu"`.
2. **Açık Zemin Dökümünü Yutan `InjectPour`-suz Dal (`Stage1InteractivePlayController.cs`):**
   - `L15693-15703` (hotbar kovası) ve `L15730-15740` (`DualBuckets` taşıma) açık zeminde `HandleRigidTimberConcreteBlowoutOrSpill` (`L15755-15759`) çağırır.
   - `L15755-15759` yalnızca `TriggerBlowoutSplash` (geçici parçacık) + `SyncFromSystem(..., PendingDirtyMask)` çalıştırır; `_concreteSlurrySystem.InjectPour(...)` **çağırmadığı için** `PendingDirtyMask == 0` kalır ve yerde kalıcı sıvı beton birikintisi oluşmaz.
   - Buna karşın `return true` döndürerek (`L15702`, `L15739`) `L6737` satırındaki `!toolOrMasonryConsumedClick` şartını `false` yapar ve gerçek `InjectPour` çağrısını içeren `TryPlaceFreeWorldConstructionMaterialRightClick` (`L16565-16573`) dalını **tamamen devre dışı bırakır**!
3. **Diğer Çakışan Eski Beton Kovası Hotbar Dalları (`Stage1InteractivePlayController.cs`):**
   - `CourseAssistKind.ConcreteBatchPour` (`L18183`, `L18280-18294`): Hotbar'daki `FreshConcreteBucket` üzerinden toplu katı dolum hayaleti açar.
   - `L19515`: `[V]` Radyal Çark, hotbar `FreshConcreteBucket` için `"Sıra / Toplu Döküm Önizleme"` sunar.
   - `DragBuildToolMode.ConcretePour` (`L19893-19896`): `StepToolSiteLinkAndHoldDragSession` (`L5049`) üzerinden hotbar'daki beton kovasını sürükle-bırak moduna sokar.
   - `Stage1RigidTimberBridge.cs:11160-11216`: `TryPourConcreteOnPiece` mevcut `ConcreteElement` üzerinde `isCreative == true` iken (`L11206-11213`) sıvı aşamasını tamamen atlayıp tek tıkta `CuredReinforcedConcrete` (`fill = 1.0`, `cure = 1.0`) yapar.

---

## 3. Eski / Çakışan Çöp Kod Yolları Tam Tablosu (`Sil vs Yeniden Yönlendir`)

| # | Dosya & Satır | Kesin Sembol / Kod Bloğu | Neyi Bozuyor? (`#Sorun` / `DEC`) | İşlem |
| :-: | :--- | :--- | :--- | :---: |
| 1 | [Stage1TimberPlacementPreviewController.cs:52-55, 1954-1957, 3141-3147, 3598-3601](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L1954-L1957) | `TimberBuildPreviewKind.FreshConcreteBucket` .. `HydraulicResonanceConcreteBucket` + `StepFreeWorldSchoolPiecePreview` katı küp hayaleti | `#15, #24` / `DEC-03`: Yeşil `0.84×0.44×0.84m` katı beton küpü hayaleti çizer. | **SİL** |
| 2 | [Stage1InteractivePlayController.cs:15693-15703, 15730-15740, 15755-15759](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15693-L15759) | `TryHandleSurvivalConstructionToolOrMaterialClick` açık zemin `HandleRigidTimberConcreteBlowoutOrSpill` çağrısı | `#15, #24` / `DEC-03`: `InjectPour` çağırmadan `return true` yapar; gerçek `ViscousConcreteSlurrySystem` birikintisini yutar. | **YENİDEN YÖNLENDİR** (`InjectPour` + tek kanonik akış) |
| 3 | [Stage1InteractivePlayController.cs:16552-16601, 18183, 19515, 19893-19896](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L16552-L16601) | Hotbar `FreshConcreteBucket` tabanlı `TryPlaceFreeWorldConstructionMaterialRightClick`, `ConcreteBatchPour`, `[V]` çark ve `DragBuildToolMode.ConcretePour` | `#10, #15, #24` / `DEC-02, DEC-03`: Kovanın hotbar'da taşınmasını varsayan eski çoklu beton yolları. | **SİL / YENİDEN YÖNLENDİR** |
| 4 | [Stage1MatterCrystalAndMiningController.cs:2431, 2474-2481](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L2431-L2481) | `if (isPhysicalCarryOnly && !holsterCtrl.IsCreativeMode)` baypası | `#10, #17, #22` / `DEC-02`: `[F4]` Yaratıcı Modda tuğla/kiremit/taş/kovayı hotbar'a akıtır. | **SİL** (`!IsCreativeMode` istisnasını kaldır) |
| 5 | [InventoryWeightAndEncumbranceSystem.cs:405-420](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs#L405-L420) & [Stage1VisualHotbarAndInventoryUi.cs:687-731, 2724-2800](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L687-L731) | `GetPocketMaxStack` `CreativeFallbackPocketStack = 64` + `TryAddHarvestedWorldItem` / `AddItem` `IsCreativeMode` kütle/tier baypasları | `#10, #17, #22` / `DEC-02`: Fiziksel-tek (`CarryTier.HandsAndArms` / `ExternalWorldOnly`) eşyaların `[F4]`'te hotbar/çanta stack'i olmasına izin verir. | **YENİDEN YÖNLENDİR** (fiziksel taşıma eline) |
| 6 | [Stage1VisualHotbarAndInventoryUi.cs:251-328, 1804-1835](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L1804-L1835) | `CanStackWith` + `BuildSlotForCraftOutput` (`FreshConcreteBucket/FiredBrick/AshlarBlock/RoofTile/MortarBucket/AdobeBrick x4`) | `#10, #22` / `DEC-02`: Üretim çıktısını 4'lü hotbar item slotu olarak üretir ve istifler. | **YENİDEN YÖNLENDİR** |
| 7 | [Stage1InteractivePlayController.cs:17878-17930](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L17878-L17930) & [Stage1TimberInteriorController.cs:3196](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L3196) | `[F2]` `SpawnStockedSiteSupplyChest` ve `MortarMixingTrough` içine `FreshConcreteBucket`/`FiredBrick`/`MortarBucket` basımı | `#10` / `DEC-02`: Sandık/envantere 64–256 adet kova/tuğla stack'i koyar. | **YENİDEN YÖNLENDİR** (fiziksel palet/tekne/kova) |
| 8 | [InventoryWeightAndEncumbranceSystem.cs:951](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs#L951) & [Stage1MatterCrystalAndMiningController.cs:1584-1595](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L1584-L1595) | `lut[AdobeBrick] = ArchitecturalBlock` (`Stone` `0.46m` küp) + `SpawnPhysicalWorldItem` `None` -> `Stone` `0.46m` küp fallback'i | `#20` / `DEC-02`: Yere bırakılan kerpiç/yaş tuğla beyaz/gri `0.46m` taş küpüne dönüşür. | **YENİDEN YÖNLENDİR** (gerçek tuğla mesh + renk) |
| 9 | [Stage1HolsterAndBackpackController.cs:4736-4755, 4864-4895](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L4736-L4755) | Kamera `(0, -0.26, 0.56)` dev merkezi tuğla bloğu & `DualBuckets` çift kutu proxy'si | `#21` / `DEC-02`: Eldeki tuğla ekran ortasını kapatır; kova tek el yerine iki kutu çizilir. | **YENİDEN YÖNLENDİR** (alt-orta `2-El` / sağ-alt `1-El`) |
| 10 | [Stage1TimberSiteRigController.cs:4967-5010](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4967-L5010) | `TryFindBestAimedU4Entity` (`dot >= 0.82f / 0.86f` konisi) | `#1, #18, #25` / `DEC-01`: U4 kalıp/raf/fırın/kızak bakmadan koniyle tetiklenir. | **SİL & DEĞİŞTİR** (`SingleCrosshairRaycaster`) |
| 11 | [Stage1TimberSiteRigController.cs:7203-7243, 7799-7845, 5430, 5529, 6551, 6560, 6679-6714](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L7203-L7243) | `FindAimedRig`/`FindAimedStationIndex` (`dot >= 0.84`), `FindNearestStationIndex`, `SiteTarpaulinShed`/`SiteBrazier` `sqrMagnitude` | `#4, #5, #7, #18, #25` / `DEC-01`: Mimari istasyonlar, vinçler, branda ve mangal bakmadan tetiklenir/sökülür. | **SİL & DEĞİŞTİR** (`SingleCrosshairRaycaster`) |
| 12 | [Stage1TimberSiteRigController.cs:448-475, 5842-5860, 5908, 6785](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5842-L5915) & [Stage1InteractivePlayController.cs:6250, 15246, 20285, 21566](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15240-L15250) | `TryFindNearestSitePile` & `TryDepositFromHolsterCarryIntoNearestPallet` | `#6, #25` / `DEC-01`: Palet/yığın etkileşimi saf mesafe taramasıyla bakmadan çalışır. | **SİL & DEĞİŞTİR** (`SingleCrosshairRaycaster`) |
| 13 | [Stage1TimberInteriorController.cs:433-455, 1056, 2617, 2624, 3643-3655, 4927-4941](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L433-L455) | `FindTargetedOrNearestFixture` `dot >= 0.88` konisi + canlı `FindNearestFixture` çağrıları | `#2, #7, #18, #25` / `DEC-01`: Kapı/mobilya koni ve yakınlık geri düşüşüyle tetiklenir; HUD çakışır. | **SİL & DEĞİŞTİR** (`SingleCrosshairRaycaster`) |
| 14 | [Stage1MatterCrystalAndMiningController.cs:1642-1684](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L1642-L1684) | `FindBestAimedDroppedWorldItemIndex` (`dot >= 0.88`, `allowedRadius = 0.36/0.30`) | `#3, #25` / `DEC-01`: Yerdeki eşya silindir yarıçapıyla çevreden yakalanır. | **SİL & DEĞİŞTİR** (3B OBB/Collider Raycast) |
| 15 | [Stage1LogArchCartController.cs:408-424](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1LogArchCartController.cs#L408-L424) | `TryDismantleNearestIdleCart` (saf XZ `<= 3.5f`) | `#7, #25` / `DEC-01`: Boş el arabası arkan dönükken `[K]` ile sökülür. | **SİL & DEĞİŞTİR** (`SingleCrosshairRaycaster`) |
| 16 | [Stage1CombatFeedbackAndArenaBridge.cs:978-986](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1CombatFeedbackAndArenaBridge.cs#L978-L986) | `!combatBridge.AreBladePointsValid` erken `return` + TTL eksikliği | `#19`: Katana yeşil `Fencing_Punta` savurma izleri havada donup kalır. | **DÜZELT** (önce `Clear()` + TTL) |
| 17 | [Stage1TimberSiteRigController.cs:4624-4639, 4703-4704, 4786-4835, 5127-5239](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4786-L4835) | Görselsiz `TryStepBrickMoldVisual`/`TryLoadGreenBrickIntoDryingRackVisual`, `ClayLump` dummy raf girişi, `[K]` `TimberPlank` iadesi, `!IsCreativeMode` baypasları | `#12, #13, #22, #23`: U4 tuğla hattı görselsiz, kopuk ve `[F4]`'te sahte çalışır. | **YENİDEN YÖNLENDİR / TAMAMLA** |

---

## 4. 25 Sorunun (`#1..#25`) Tam Kod Kanıtlı Durum Denetim Tablosu (`DOK1` Referanslı)

> **Not:** `DOK1`'deki `IP-1..IP-5` iş paketleri ve `AK-01..AK-25` kabul kriterleriyle birebir eşleştirilmiştir. Her satırdaki dosya ve satır numaraları doğrudan kaynak koddan doğrulanmıştır.

| Sorun # | `DOK1` Paketi & Kriter | Mevcut Kod Durumu | Doğrulanan Kesin Kod Kanıtı (`File:Line`) | Kök Neden Özeti |
| :-: | :---: | :---: | :--- | :--- |
| **#1** | `IP-1` · `AK-01` | ⚠️ **Yarım** | [Stage1TimberSiteRigController.cs:4967-5010](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4967-L5010) | `dist > 1.8f` baypası kalktı ama `TryFindBestAimedU4Entity` hâlâ `dot >= 0.82/0.86` konisi kullanıyor (3B OBB/Collider ışını yok). |
| **#2** | `IP-1` · `AK-02` | ⚠️ **Yarım** | [Stage1TimberInteriorController.cs:433-455](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L433-L455), [L1056](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L1056), [L2617](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L2617), [L4941](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L4941) | OBB ışını ıskalayınca `dot >= 0.88` konisine düşüyor; ayrıca `FindNearestFixture` 4 ayrı canlı noktada hâlâ çağrılıyor. |
| **#3** | `IP-1` · `AK-03` | ⚠️ **Yarım** | [Stage1MatterCrystalAndMiningController.cs:1642-1684](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L1642-L1684) | `along >= 0.10`, `dot >= 0.88`, `allowedRadius = 0.36/0.30m` sanal silindir kullanıyor; gerçek 3B Collider/OBB kesişimi yok. |
| **#4** | `IP-1` · `AK-04` | ❌ **Hâlâ Bozuk** | [Stage1TimberSiteRigController.cs:5430](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5430), [L5529](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5529), [L6551](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6551), [L6560](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6560), [L7834](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L7834) | `FindNearestStationIndex` doğrudan çağrılıyor; üstelik `TryInteractWithNearestStation` (`L7834`) bakılan istasyon `-1` dönünce bakışsız `TryBatchFeedNearestStationFuel` (`L5430`) çalıştırıyor. |
| **#5** | `IP-1` · `AK-05` | ⚠️ **Yarım** | [Stage1TimberSiteRigController.cs:7203-7221](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L7203-L7221), [L6791](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6791) | `FindAimedRig` `dot >= 0.84` koni tabanlı ve `playerCam == null` iken `FindNearestRig` geri düşüşü duruyor. |
| **#6** | `IP-1` · `AK-06` | ❌ **Hâlâ Bozuk** | [Stage1TimberSiteRigController.cs:448-475](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L448-L475), [L5842-5860](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5842-L5860), [L5908](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5908), [L6785](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6785); [Stage1InteractivePlayController.cs:15246](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15246) | `TryFindNearestSitePile` tamamen mesafe tabanlı; `TryInteractWithRig` (`L6785`) kucak doluyken bakışsız palete boşaltma yapıyor. |
| **#7** | `IP-1` · `AK-07` | ⚠️ **Yarım** | [Stage1LogArchCartController.cs:408-424](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1LogArchCartController.cs#L408-L424); [Stage1TimberSiteRigController.cs:6679-6714](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6679-L6714); [Stage1InteractivePlayController.cs:6228-6250](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6228-L6250) | `TryDismantleNearestIdleCart` (XZ `3.5m`), `SiteTarpaulinShed` (`3.8m`) ve `SiteBrazier` (`3.4m`) hâlâ bakışsız mesafeyle `[K]` sökümü yapıyor. |
| **#8** | `IP-5` · `AK-08` | ✅ **Çözüldü (Kilitlenecek)** | [Stage1RigidTimberBridge.cs:4527-4575](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4527-L4575) | `LastRetrievedPieceKind` ve `LastRetrievedMaterialId` gerçek malzeme kimliğini döndürüyor (`MasonryBlock`/`ConcreteElement`/`SteelHBeam`). Bağımsız QA regresyonuyla korunacak. |
| **#9** | `IP-2` · `AK-09` | ⚠️ **Yarım** | [Stage1RigidTimberBridge.cs:4580-4625](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4580-L4625); [Stage1InteractivePlayController.cs:6484-6504](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6484-L6504) | `TryPickupLooseAimedMasonryPiece` ayrı ışın atıyor (tekil merkezi hakeme bağlı değil) ve `CarryCore` doluysa `subId: 0` ile düşürerek `#20` beyaz küpünü tetikleyebiliyor (`L6501`). |
| **#10** | `IP-2` · `AK-10` | ❌ **Hâlâ Bozuk (Eski Kod)** | [Stage1MatterCrystalAndMiningController.cs:2431](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L2431); [Stage1VisualHotbarAndInventoryUi.cs:303-327, 1804-1835](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs#L1804-L1835); [Stage1InteractivePlayController.cs:17878-17930](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L17878-L17930) | `!IsCreativeMode` baypası, `CanStackWith`, `BuildSlotForCraftOutput` ve `[F2]` sandıkları tuğla/kiremit/taş/kovaları hotbar/çanta slotuna sokuyor. |
| **#11** | `IP-3` · `AK-11` | ❌ **Hâlâ Bozuk** | `[B]` Tarif Kitabı UI'ında U4 `BrickMold -> BrickDryingRack -> ClampKiln` üretim/kurulum kartları eksik | Oyuncu kalıp/raf/fırının nasıl üretilip yerleştirileceğini oyun içinden göremiyor. |
| **#12** | `IP-3` · `AK-12` | ⚠️ **Yarım** | [Stage1TimberSiteRigController.cs:4786-4835](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4786-L4835) | `TryDismantleAimedU4SiteRigKeyK` `BrickMold` için `1× TimberPlank` (`L4801`) veriyor; `BrickDryingRack` (`L4815`) ve `ClampKiln` (`L4828`) sıfır iade yapıyor. |
| **#13** | `IP-3` · `AK-13` | ❌ **Hâlâ Bozuk** | [Stage1TimberSiteRigController.cs:4624-4639](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4624-L4639), [L4703-4704](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L4703-L4704), [L5171-5239](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5171-L5239) | Kalıpta kum/kil görseli yok, rafta 3B tuğla ve ıslak->kuru renk geçişi yok, raf eldeki `GreenBrickStack`'i almıyor (`ClayLump` tüketiyor), fırına kuru tuğla yükleme kodu hiç yok. |
| **#14** | `IP-5` · `AK-14` | ✅ **Çözüldü (Geliştirilecek)** | Devir `#127` (`08ef049`): `betonActive=513, nonAnchored=0`; `IP-5`'te sıvı dolum + kürlenme görseli eklenecek | Patlamasız alttan-üste yapısal sıralama doğrulandı; `IP-4/IP-5` ile gerçek sıvı dolum aşaması bağlanacak. |
| **#15** | `IP-4` · `AK-15` | ❌ **Hâlâ Bozuk (Eski Kod)** | [Stage1InteractivePlayController.cs:6729-6739](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6729-L6739), [L15693-15759](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15693-L15759), [L16565](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L16565); [Stage1RigidTimberBridge.cs:11160-11216](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L11160-L11216) | Açık zemin dökümü `HandleRigidTimberConcreteBlowoutOrSpill` yüzünden `InjectPour` çağırmadan tıklamayı yutuyor; Creative'de kalıp içi döküm sıvıyı atlayıp anında katılaştırıyor. |
| **#16** | `IP-5` · `AK-16` | ⚠️ **Yarım** | `Stage1RigidTimberBridge.cs` (`ReevaluateStaticEquilibrium`, `touchPadM`) | Betonarme canlı inşa sağlam ancak 5 ekolün tamamında bitim sonrası statik denge bağımsız denetmenle doğrulanmadı. |
| **#17** | `IP-2` · `AK-17` | ❌ **Hâlâ Bozuk** | [Stage1MatterCrystalAndMiningController.cs:2431](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L2431); [Stage1TimberSiteRigController.cs:5127, 5136, 5177, 5188, 5224](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5127-L5224); [InventoryWeightAndEncumbranceSystem.cs:405-420](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs#L405-L420) | `[F4]` açıkken fiziksel taşıma, ağırlık, kalıp malzemesi ve beton kürlenmesi baypas ediliyor; Survival testi yanıltılıyor. |
| **#18** | `IP-1` · `AK-18` | ❌ **Hâlâ Bozuk** | [Stage1TimberInteriorController.cs:4927-4941](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L4927-L4941); [Stage1TimberSiteRigController.cs:5024, 6557](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L6557-L6565) | HUD prompt'ları kendi ayrı `FindNearestFixture`/`FindNearestStationIndex`/koni çağrılarıyla çalışıyor; ekranda yazan hedefle `[E]`/`[K]` hedefi uyuşmuyor. |
| **#19** | `IP-1` · `AK-19` | ❌ **Yeni (Doğrulandı)** | [Stage1CombatFeedbackAndArenaBridge.cs:246](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1CombatFeedbackAndArenaBridge.cs#L246), [L976-999](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1CombatFeedbackAndArenaBridge.cs#L976-L999) | `L978` `!combatBridge.AreBladePointsValid` erken `return`'ü `L981` `_trailMesh.Clear()` çağrısını atlıyor; `Fencing_Punta` yeşil izleri havada donuyor. |
| **#20** | `IP-2` · `AK-20` | ❌ **Yeni (Doğrulandı)** | [InventoryWeightAndEncumbranceSystem.cs:951](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs#L951); [PhysicalItemMeshFactory.cs:425, 616](file:///d:/oyun/Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs#L425-L426); [Stage1MatterCrystalAndMiningController.cs:1577-1595](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L1577-L1595) | `AdobeBrick -> ArchitecturalBlock` + `subId=0 -> Stone` (`0.46m`) VE `None` fallback'i (`Stone`, `0.46m`) yere bırakılan kerpici beyaz/gri taş küpü yapıyor. |
| **#21** | `IP-2` · `AK-21` | ❌ **Yeni (Doğrulandı)** | [Stage1HolsterAndBackpackController.cs:4736-4755](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L4736-L4755), [L4864-4895](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L4864-L4895) | Kamera `(0, -0.26, 0.56)` `scale=1` tuğla bloğu ekran ortasını kapatıyor; `DualBuckets` tek el kova yerine iki kutu çiziyor. |
| **#22** | `IP-2, IP-3` · `AK-22` | ❌ **Yeni (Doğrulandı)** | [Stage1TimberSiteRigController.cs:5127, 5136](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5127-L5136); [Stage1MatterCrystalAndMiningController.cs:2431](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L2431) | `[F4]` açıkken `BrickMold` kum/kil olmadan bedava tuğla veriyor ve yerden alınan tuğla/kova fiziksel taşıma yerine hotbar'a giriyor. |
| **#23** | `IP-3` · `AK-23` | ❌ **Yeni (Doğrulandı)** | [Stage1TimberSiteRigController.cs:2964-3002](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L2964-L3002), [L5203-5239](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L5203-L5239) | `ClampKiln` sadece önceden dolu doğan fırını yakıyor (`L5209`) ve boşaltıyor (`L5221`); boş/kısmi fırına kuru tuğla yükleme, yakıt ekleme, çamur sıvama ve ıslak tuğla uyarısı/patlaması yok. |
| **#24** | `IP-4` · `AK-24` | ❌ **Yeni (Doğrulandı)** | [Stage1TimberPlacementPreviewController.cs:52-55, 1954-1957, 2189, 3143-3147, 3598](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L3141-L3147); [Stage1InteractivePlayController.cs:6729, 15693-15759](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L15693-L15759) | Eski `"Taze Beton Dökümü"` yeşil katı küp hayaleti (`0.84×0.44×0.84m`) hâlâ aktif; `[RMB]` akışında eski yollar ve `InjectPour`-suz dal gerçek sıvı dökümü engelliyor. |
| **#25** | `IP-1` · `AK-25` | ❌ **Yeni (Doğrulandı)** | `Stage1InteractivePlayController.cs:6224-6274, 6451-6585` + 4 ayrı kontrolcüdeki bağımsız tarayıcılar | Tüm dünya etkileşimleri (`U4`, iç mekân, mimari istasyon, vinç, palet, yerdeki eşya, gevşek tuğla, el arabası) için tekil merkezi `SingleCrosshairRaycaster` yok. |

> **25 Sorunun Doğrulanmış Özeti:** **2 ✅ Çözüldü** (`#8`, `#14`) · **8 ⚠️ Yarım** (`#1, #2, #3, #5, #7, #9, #12, #16`) · **15 ❌ Bozuk / Yeni Doğrulandı** (`#4, #6, #10, #11, #13, #15, #17, #18, #19, #20, #21, #22, #23, #24, #25`).

---

## 5. Dondurulmuş Dosyalar ve Müdahale Kısıtları (`DEC-05`)

Bu raporda tespit edilen tüm hataların çözümü **`Assets/_Stratocraft/Character/`** ve **`Assets/_Stratocraft/Inventory/`** katmanlarındadır. `DEC-05` uyarınca dondurulmuş 6 çekirdek voksel sıvı dosyasına (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) **hiçbir bağımlılık veya değişiklik gerekmemektedir (`0 diff`)**; sıvı beton tamamen mevcut `ViscousConcreteSlurrySystem` üzerinden çalışacaktır.
