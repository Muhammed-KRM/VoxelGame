# DOK4 — Sistem Geneli QA Düzeltme ve Derinleştirme: Adım Adım Geliştirme Planı

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - [DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)** *(Bu doküman)*

---

## 1. Dal Stratejisi, Dalga Sırası ve Dokunulmaz Dosya Kilidi

Tüm uygulama **`feat/qa-deepening-fixes`** dalı üzerinde, üç ardışık dalgada (**Dalga Q1 -> Dalga Q2 -> Dalga Q3**) ve her dalga sonunda `.NET 10` (`dotnet test`) + Unity derleme/PlayMode doğrulamasıyla gerçekleştirilecektir.

### 1.1. Mutlak Dokunulmaz Dosyalar (`0 diff` Kilidi)
Aşağıdaki 4 sıvı çekirdeği dosyası bu dalda **KESİNLİKLE DEĞİŞTİRİLMEZ**:
1. `Assets/_Stratocraft/Physics/Data/FluidCell16.cs`
2. `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`
3. `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`
4. `Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs`

> Su değirmeni (`WaterwheelAssembly`) su akış/derinlik bilgisini bu dosyalara **tek satır eklemeden**, sahnedeki mevcut salt-okunur sıvı/nehir okuma arayüzünden veya mevcut `Stage1InteractivePlayController` su derinliği örnekleyicisinden okuyacaktır.

### 1.2. Dalga Bağımlılık Akışı

```mermaid
flowchart LR
    Q1["Dalga Q1 (P0 Kritik Kurtarma)\n- HudNotificationStack & LastFeedbackText\n- Merkezi ModalInputState & F7..F12 Kilidi\n- Tier-2/3 Sifir Silinme Teslimati\n- Save v5 SettlementFlags + Hava->Fizik\n- ToolTrowel & Hold-Drag Stok/Kova\n- DifficultyPreset Aggro + R1/R6 Tarifleri"]
    Q2["Dalga Q2 (P1 Tutarlilik & Ergonomi)\n- Rebind OR Temizligi + Tab/G/R/F5 Ayrimi\n- CrosshairPromptSlot + Banner/Arena/[N] HUD\n- DAG Formwork/SteelFrame/4 Kova/FillRatio\n- [F2] 14m Lokalizasyon & PileKind/RC Kit\n- Hotbar 35kg + LogCart Celik + Wheelbarrow\n- Save v5 Cargo/PotLife/Stations/Torque + 6 Pref"]
    Q3["Dalga Q3 (P2 Derinlestirme & Ses)\n- Yagmur Baglayici SubId=1 Bozulma\n- Parca-Bazli Cati/Branda isSheltered\n- Tork Agi: Waterwheel/PaddleMixer/3B Saft\n- ConcreteTrough Recete + SiteBrazier [E]\n- StorageChest 16-Slot UI + StrawCrate\n- Ic Mekan + Hava Uyarisi + Ses Havuzu"]
    V["Dogrulama Kapisi\n- 4 Sivi Dosyasi 0 diff\n- dotnet test %100 PASS\n- Unity 0 Error / 0 Warning\n- PlayMode QA-AK-01..28"]

    Q1 --> Q2 --> Q3 --> V
```

---

## 2. Dalga Q1 — `P0` Kritik Kurtarma, Veri Güvenliği ve Temel Oynanabilirlik

### Adım Q1.1 — `HudNotificationStack` ve `LastFeedbackText` Bağlantısı (`QA-AK-01`)
- **Yeni Dosya:** `Assets/_Stratocraft/Character/Stage1HudNotificationStack.cs` (saf C# / IMGUI uyumlu, `0 B/kare` sabit 6 yuvalı yapı).
- **Yapı ve İmzalar:**
  ```csharp
  public enum HudToastSeverity : byte { Info = 0, Success = 1, Warning = 2, Error = 3 }

  public struct HudToastEntry
  {
      public bool Active;
      public HudToastSeverity Severity;
      public string Message;
      public float RemainingSec;
      public float TotalSec;
      public int SequenceId;
  }

  public sealed class Stage1HudNotificationStack
  {
      public const int Capacity = 6;
      public const int MaxVisibleLines = 3;
      public void Push(string message, HudToastSeverity severity = HudToastSeverity.Info, float durationSec = 4.0f);
      public void Tick(float dt);
      public int CopyTopVisibleNonAlloc(HudToastEntry[] dst); // 0 B GC
  }
  ```
- **Değişecek Dosyalar:**
  - `Stage1MatterCrystalAndMiningController.cs:132`: `LastFeedbackText` özelliği bir `setter` veya değişiklik izleyici (`LastFeedbackRevision`) kazanır.
  - `Stage1InteractivePlayController.cs`: Her kare `LastFeedbackText` değiştiğinde `_hudToastStack.Push(...)` çağrılır (şiddet otomatik tespit: `"❌"`/`"⛔"` -> `Error`, `"⚠"` -> `Warning`, `"✅"` -> `Success`, diğer -> `Info`) ve `OnGUIInner` içinde ekranın üst-orta/sağ-alt çakışmayan şeridinde önbellekli `GUIContent[3]` ile çizilir.

### Adım Q1.2 — Merkezi `Stage1ModalInputState`, İmleç Politikası ve `[F7]..[F12]` Kilidi (`QA-AK-02`, `QA-AK-03`, `QA-AK-04`)
- **Yeni Dosya:** `Assets/_Stratocraft/Character/Stage1ModalInputState.cs` (`.NET 10` ile doğrudan test edilebilir saf C# karar verici).
- **Yapı ve İmzalar:**
  ```csharp
  [Flags]
  public enum ActiveModalFlags : uint
  {
      None              = 0,
      EscapeMenu        = 1u << 0,
      RecipeBook        = 1u << 1,
      BackpackOrCatalog = 1u << 2,
      ModStudio         = 1u << 3,
      StoneKnapping     = 1u << 4,
      BodyInspect       = 1u << 5,
      RadialWheel       = 1u << 6,
      OverheadArchitect = 1u << 7,
      DownedBleedOut    = 1u << 8,
      DeathScreen       = 1u << 9,
      ChestWindow       = 1u << 10,
      BlueprintPlanner  = 1u << 11,
  }

  public static class Stage1ModalInputPolicy
  {
      public static bool NeedsUnlockedCursor(ActiveModalFlags flags);
      public static bool AcceptsOnGuiMouseEvents(ActiveModalFlags flags);
      public static bool BlocksPlayerMovement(ActiveModalFlags flags);
      public static bool BlocksWorldHudOverlay(ActiveModalFlags flags);
      public static bool BlocksConsumablesAndHotkeys(ActiveModalFlags flags);
      public static bool ShouldRelockCursorOnLeftClick(ActiveModalFlags flags);
      public static bool AllowsDestructiveDebugHotkey(bool isCreativeMode, bool ctrlHeld, bool shiftHeld);
  }
  ```
- **Değişecek Dosyalar:**
  - `Stage1InteractivePlayController.cs`:
    - `L4309` (`menuOpen`): `Stage1ModalInputPolicy.BlocksPlayerMovement(flags)` kullanır (`_isBodyInspectMode` + `IsCreativeCatalogOpen` dahil).
    - `L5123` (`StepConsumablesAndArmor`): `BlocksConsumablesAndHotkeys(flags)` ile korunur.
    - `L6581-6631` (`ESC` merdiveni): `_unifiedRadialWheel.IsOpen`, `_architectSiteCamera.IsOverheadActive`, `IsChestWindowOpen`, `_modStudioCtrl.IsOpen` sırasıyla kapatılır; altta başka modal kalıyorsa ESC menüsü açılmaz ve imleç kilitlenmez.
    - `L6659-6768`: `[F1]/[F3]/[F4]/[Tab]/[F5]` kontrolleri modal engelinin **altına** alınır; sol tık imleç kilidi `ShouldRelockCursorOnLeftClick(flags)` ile korunur.
    - `L6825-6874`: `[F7]`/`[F9]`/`[F10]`/`[F11]`/`[F12]` yalnızca `AllowsDestructiveDebugHotkey(IsCreativeMode, ctrl, shift)` `true` ise çalışır; Survival'da basılırsa yalnızca tek satırlık güvenli bildirim basar.
    - `L11595-11609` (`OnGUIInner`): `anyInteractiveModalOpen = Stage1ModalInputPolicy.AcceptsOnGuiMouseEvents(flags)` (Taş Yontma `IsBusy` + `IsDownedBleedOut` + `DeathScreen` + `ChestWindow` dahil).
    - `L11967-11972` (`hudInteractionBlocked`): `Stage1ModalInputPolicy.BlocksWorldHudOverlay(flags)` kullanır.
    - İlk açılışta (`Start()`) kapatılabilir tek satırlık **Başlangıç Görev Şeridi** eklenir (`[H]` veya ilk 3 adım tamamlanınca gizlenir).
  - `Stage1EscapeMenuAndSettingsController.cs:370,383`: Kapatırken doğrudan `Cursor.lockState = Locked` yapmak yerine callback / `Stage1ModalInputPolicy.NeedsUnlockedCursor` üzerinden karar verir.

### Adım Q1.3 — Katman 2/3 Sıfır Silinme Teslimat Boru Hattı ve R1/R6 Erişimi (`QA-AK-09`, `QA-AK-11`)
- **Değişecek Dosyalar:**
  - `Stage1TimberSiteRigController.cs:969-987` (`TryCollectStationOutput`): İki aşamalı **Peek -> Deliver -> Commit** deseni eklenir:
    ```csharp
    public bool TryPeekStationOutput(uint stationId, out PrimitiveCraftOutputId outputId, out int readyCount);
    public bool TryCommitStationOutputCollected(uint stationId, int consumedCount);
    ```
  - `Stage1InteractivePlayController.cs`: Merkezi `TryDeliverSurvivalItemOrExternalFallback(InventoryItemKind kind, int count, Vector3 originPos, out int deliveredCount, out string feedback)` yazılır:
    1. `IsCreativeMode` veya `AllowsPocketOrBackpack == true` -> `TryAddHarvestedWorldItem`.
    2. Katman 2/3 -> (a) aktif el/omuz/`BrickHod` yuvası uygunsa yükle, (b) `4.0 m` içinde uyumlu `SiteMaterialPile` / `Wheelbarrow` / `LogAndSteelCart` varsa aktar, (c) aksi hâlde oyuncunun `1.2 m` önüne fiziksel dünya yığını / `RigidStructurePiece` / `WorldItem` olarak bırak.
    3. İstasyon (`L5186-5205`), yel değirmeni çimentosu (`L5669`), `[K]` söküm (`Stage1TimberSiteRigController.cs:4077-4095, 4144-4152, 4817-4831`), `GinPoleHoist` (`L4339`) ve `LogAndSteelCart` (`L19381`) bu merkezi teslimat metodunu çağırır; yalnızca `deliveredCount` kadar kaynak eksiltilir.
  - `ClothMatCraftingSystem.cs`, `PrimitiveSurvivalCraftingCatalog.cs`, `Stage1VisualHotbarAndInventoryUi.cs:7092-7372`: `ID 131..142` (12 R1/R6 öğesi: `BrickHod`, `SiteTarpaulinShed`, `SiteBrazier`, `StrawShippingCrate`, `WaterwheelAssembly`, `MechanicalAutoBellows`, `ContinuousPaddleMixer`, `LogAndSteelCart`, `HaulerCarryHook` vb.) eksiksiz tariflere ve Yaratıcı Katalog sekmesine eklenir.
  - `Stage1InteractivePlayController.cs:15003-15026` (`TryPlaceFreeWorldConstructionMaterialRightClick`): `SiteTarpaulinShed` ve `StrawShippingCrate` dalları eklenir; gerçek `.glb` + `BoxCollider` + `[K]` sökülebilir kayıt ile yerleşir.

### Adım Q1.4 — Save/Load v4 -> v5 `_pieceSettlementFlags` + Canlı Hava -> Fizik Köprüsü (`QA-AK-13`, `QA-AK-20`)
- **Değişecek Dosyalar:**
  - `Stage1RigidTimberBridge.cs`:
    - `CurrentBinaryFormatVersion = 5` (eski `v4` dosyalarını `%100` geriye dönük okumaya devam eder!).
    - `BridgePieceBinaryRecord` içine `public byte SettlementFlags;` eklenir.
    - `WritePieceBinaryRecord` (`L554-580`): `if (formatVersion >= 5) bw.Write(rec.SettlementFlags);` yazar.
    - `TryReadPieceBinaryRecord` (`L615-780`): `minPieceBytes` `v5` için `+1` bayt güncellenir; `v5` okurken `rec.SettlementFlags = br.ReadByte();`, eski `v4` okurken `rec.SettlementFlags = 0` döner.
    - `TryReadBinaryState` (`L16029`): `_pieceSettlementFlags[i] = rec.SettlementFlags;` (sıfırlama silinir!).
  - `Stage1InteractivePlayController.cs:7553,7651-7655`: Her simülasyon adımında:
    ```csharp
    _rigidTimberBridge.WeatherAmbientTempC = _ambientTempCelsius;
    _rigidTimberBridge.WeatherUnderRain = activeRainNowForBinders;
    ```

### Adım Q1.5 — `ToolTrowel` Tap/Hold Ayrımı, Hold-Drag Stok/Kova Düzeltmesi ve `DifficultyPreset` (`QA-AK-05`, `QA-AK-15`, `QA-AK-21`)
- **Değişecek Dosyalar:**
  - `ToolSiteLinkDragSession.cs:1270,1277` ve `Stage1InteractivePlayController.cs:18002-18038,18438`:
    - Tüm Site-Link modlarında Hold-Drag `RMB` basılı tutma eşiği (`HoldDragThresholdSec = 0.18f` veya `12 px` hareket) ile başlar.
    - `MasonryTrowel` bağlıyken `RMB` kısa tıkı (`<= 0.18 s`) Hold-Drag başlatmadan doğrudan tekil sıva/badana yoluna (`L14402-14459`) düşer; `LMB` kırma/vurma eylemini çalmaz. HUD metni tek standarda çekilir.
  - `Stage1InteractivePlayController.cs:18821,18962-18992,19145-19155`:
    - `PlasterOrPaint`: Gerçek tutulan/bağlı malzeme (`CobMudBall` / `SlakedLimePaste` / `QuicklimePowder`) ve gerçek stok sayısı geçirilir; yalnızca dönen `consumedCharges` kadar doğru malzemeden düşülür.
    - `ConcretePour`: `IsConcreteBucketKind(kind)` yardımcı fonksiyonuyla 4 beton kovası da tanınır; kalıp içi sınırlama `IsPointConfinedByFormwork(pos)` ile hesaplanır; `TriggerPourStream(...)` çağrılır; boşalan her beton/harç kovası için `ReturnReusableDirtyFluidBucketToInventory(...)` çağrılır.
  - `Stage1CreatureSimulationBridge.cs:1466-1471`: `Mathf.Max(1.0f, rawAggroMult)` kelepçesi kaldırılır; `effectiveAggroMult = Mathf.Max(0.0f, rawAggroMult)` olarak `Kolay (0.70x)` ve `Barışçıl (0.00x)` değerleri korunur.

---

## 3. Dalga Q2 — `P1` Ergonomi, Tuş/Rebind, HUD, DAG, `[F2]`, Araçlar ve Tam Save v5

### Adım Q2.1 — Tuş Çakışmalarının Giderilmesi ve Sıfır-Fallback Rebinding (`QA-AK-06`, `QA-AK-07`)
- **Değişecek Dosyalar:**
  - `Stage1EscapeMenuAndSettingsController.cs`: Merkezi `Stage1GameSettings.IsActionKeyDown(KeyCode boundKey)` / `IsActionKey(KeyCode boundKey)` yardımcıları kullanılır; eski sabit varsayılanlarla `||` (OR) birleştirmesi **9 dosyanın tamamından** kaldırılır:
    `Stage1InteractivePlayController.cs:5648,6753,6787`, `Stage1PlayerMovementBridge.cs:4315`, `Stage1DirectionalCombatBridge.cs:2445,2447`, `Stage1CampfireAndCookingController.cs:928`, `Stage1CreatureSimulationBridge.cs:2014`, `Stage1HolsterAndBackpackController.cs:1031,3547`, `Stage1MatterCrystalAndMiningController.cs:529`.
  - `Stage1InteractivePlayController.cs:6683-6733,16728-16730`: `[Tab]` daima yalnızca Çanta/Katalog açar. Course-Assist / PlankGrid önizleme `[V]` (atanabilir `KeyCourseAssistToggle`) tuşuna taşınır ve 4 beton kovasını da kabul eder.
  - `Stage1InteractivePlayController.cs:6787-6807,19571` & `Stage1HolsterAndBackpackController.cs:3599-3602`: `[G]` yalnızca fiziksel ağır yük/araba aktifken acil bırakma yapar; yük yokken ve kılıç eldeyken duruş çarkı açar; `[Shift+G]` yalnız yığın bırakır ve çakışmaz.
  - `Stage1InteractivePlayController.cs:4443,5621-5642,16523,16836`: `[R]` öncelik zinciri (Önizleme döndür > Badana rengi > İstasyon profili > F2 çatı) tek `StepContextualRotateKeyR()` altında toplanır ve aktif eylem HUD'da yazar.
  - `Stage1SurvivalRecipeBookUi.cs:362`: Sekme geçişleri `[1..5]` + fare tıklaması yapılır; `[F5]` tamamen kameraya bırakılır.
  - `Stage1EscapeMenuAndSettingsController.cs:73-78,93-179,1003-1029`: 6 eksik performans ayarı `EnsureLoaded()` / `SaveToPrefs()` içine eklenir (`QA-AK-21`); Kontrol Rehberi `[N]`, `[F2]`, `[F8]`, `[K]`, `[V]` ile tam güncellenir.

### Adım Q2.2 — `CrosshairPromptSlot` ve Çözünürlük-Bağımsız HUD (`QA-AK-08`)
- **Yeni Dosya:** `Assets/_Stratocraft/Character/Stage1CrosshairPromptArbiter.cs` (`0 B/kare`, öncelik tabanlı tekil slot).
- **Değişecek Dosyalar:**
  - `Stage1InteractivePlayController.cs:11781,11854,12034,15776`, `Stage1CampfireAndCookingController.cs:1674`, `Stage1BloomeryAndForgingController.cs:3182`, `Stage1WheelbarrowController.cs:803,813`: Dört bağımsız `Screen.height * 0.56f` çizimi `CrosshairPromptArbiter` üzerinden tekil çizime bağlanır; kılıç bannerı `Screen.height - activeVitalsStackHeight - 54f` olarak dinamik yerleşir.
  - `Stage1CombatFeedbackAndArenaBridge.cs:1098,1112`: Sabit `1090f` yerine gerçek F3 panel açık/kapalı durumu ve `Screen.width` ölçeği kullanılır.
  - `Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:1925`: `row1W = Mathf.Min(Screen.width - 24f, 1046f)` ile dar ekranlarda taşma sıfırlanır.

### Adım Q2.3 — `[N]` DAG, 2B Eğimli Zemin ve `[F2]` Lokalizasyon (`QA-AK-16`, `QA-AK-17`, `QA-AK-18`, `QA-AK-19`)
- **Değişecek Dosyalar:**
  - `Stage1TimberBlueprintPlannerController.cs:1425-1455,2616,4747-4759,4887-4891` & `ReinforcedConcretePlanEmitter.cs:401,645,1402,2034,2968,3352`:
    - `TimberFormworkBoard` -> `DagRequiredTool.FormworkAndProps`.
    - `SteelFrame` `MasonryWallBlock` cephe düğümleri -> `DagRequiredTool.MasonryTrowelAndBrick` (veya cam panel kabulü).
    - 4 beton kovası -> `DagRequiredTool.ConcreteBucket`.
    - `HasStaticPieceMatchingBlueprint` (`Stage1RigidTimberBridge.cs:15400`): `ConcreteElement` için `_pieceFillRatio01 >= 0.99f` şartı eklenir.
    - `SyncBuiltNodesFromWorld`: `MasonryWallBlock` Y toleransı malzeme yüksekliğine (`0.16 m` / `0.30 m`) göre hesaplanır; `allPermanentBuilt` temizliği yalnızca sökülmemiş `FormworkPanel`/`ShoringProp` sayısı `0` iken tetiklenir (aksi hâlde *"Yapı tamam — Kalıpları [K] ile sök"* bilgisi gösterir).
  - `Stage1InteractivePlayController.cs:18709,18917`: Ortak `const float HoldDragGroundAnchorToleranceM = 0.55f;` kullanılır (`EvaluateHoldDragSlotSupport` ve `CommitActiveHoldDragAndApplyToWorld` birebir eşit!).
  - `Stage1InteractivePlayController.cs:16205-16212,16370-16389,16429-16431`:
    - `[F2]` yalnızca `14 m` yarıçap içi istasyon/araç/slurry temizler (`DisposeWithinRadius(center, 14f)`, `ClearWithinRadius(center, 14f)`).
    - RC & Steel donatı/çelik yığınları `SiteMaterialPileKind.SteelAndRebarRack` doğar.
    - RC Stage 1 kitine `ToolStoneHammer` + `ConcreteMixingTrough` eklenir.

### Adım Q2.4 — Hotbar `35 kg`, `LogAndSteelCart`, `Wheelbarrow`, `SiteTarpaulinShed` ve Tam Save v5 (`QA-AK-10`, `QA-AK-12`, `QA-AK-20`)
- **Değişecek Dosyalar:**
  - `InventoryWeightAndEncumbranceSystem.cs:642` & `Stage1VisualHotbarAndInventoryUi.cs:724-808,2656-2704`: Hotbar eklemeleri de `BackpackMaxMassKg` (toplam cep+kemer kütlesi) kontrolüne tabi tutulur.
  - `Stage1LogArchCartController.cs:474-482,1043-1047,1293-1300`: Çelik kiriş boşaltımı `SpawnExactLengthSteelBeam` / doğru `RigidStructurePiece` çağırır (asla odun kütüğü değil!); `.glb` alt düğümlerinden tekerlek transformları (veya dönen prosedürel aks) bağlanır ve şasiye `BoxCollider` eklenir.
  - `Stage1WheelbarrowController.cs:182-248,369-374,572-637`: Şasi `BoxCollider` eklenir; `[Shift+E]` `dumped == 0` ise arabayı bırakmaz, açık `HudToastSeverity.Warning` verir.
  - `Stage1TimberSiteRigController.cs:2815-2845`: `SiteTarpaulinShed`'e `BoxCollider` + `[K]` söküm desteği eklenir.
  - `Stage1InteractivePlayController.cs:120-144,5853-5863`: `[C]` kristal ön kontrolü tamamen merkezi `MatterCrystalFilterPolicy.CanAbsorb(kind)` kullanır.
  - `Stage1RigidTimberBridge.cs:1227,1657,15777-15904,16153-16465`:
    - `TryReadBinaryState`: Önce `ConcreteSlurrySystemRef.ClearAll()`, sonra yükle, ardından `ViscousConcreteSlurryVisualController.SyncFromSystem()`.
    - `v5` ek blokları: `CargoCarriers` (`Wheelbarrow`, `LogAndSteelCart`, `BrickHod`, `ScaffoldMiniPallet`), envanter `PotLifeEntries` (`IsStationTrough == 0` dahil), `ArchitecturalStationRecord` dizisi ve `TorqueNetwork` düğüm/şaftları eksiksiz serileştirilir ve geri yüklenir.

---

## 4. Dalga Q3 — `P2` Sığ Özelliklerin Gerçek Oynanışa Derinleştirilmesi ve Prosedürel Ses

### Adım Q3.1 — Gerçek Yağmur Bağlayıcı Bozulması & Parça-Bazlı Çatı/Branda Koruması (`QA-AK-14`, `QA-AK-22`)
- **Değişecek Dosyalar:**
  - `Stage1RigidTimberBridge.cs:9964`: Global `isSheltered = !underRain` yerine zaman-dilimli `EvaluatePieceRainShelterNonAlloc(int pieceIdx)` eklenir:
    1. `SiteTarpaulinShed` örtü yarıçapı/kutu kontrolü (O(N_shed), `0 B GC`).
    2. Üstte çatı/döşeme parçası kontrolü (`Physics.RaycastNonAlloc` sabit `RaycastHit[4]` tamponu, yalnızca `CureRatio01 < 1.0f` parçalarda `0.5 s` aralıkla).
  - `Stage1InteractivePlayController.cs:19757-19869` & `Stage1TimberSiteRigController.cs`:
    - Yağmur altında branda/çatı dışındaki `CementAndLimeStack` yığınları ve el arabası bağlayıcı kargosu kümülatif `MoistureSpoilage01` biriktirir (`FragileCargoDamageEvaluator` dönüşü artık kullanılıyor!).
    - Eşik (`>= 1.0f`) aşıldığında yığın/öğe `SubId = 1` (Topaklanmış/Bozuk) durumuna düşer; bu bağlayıcıyla karılan harç/beton `%15` mukavemet üretir (`QuicklimePowder` sönerek atığa döner). Yağmur durunca sayaç sıfırlanmaz, yalnızca kuru/mangal yanında yavaşça buharlaşır (bozulmamışsa).

### Adım Q3.2 — Canlı Mekanik Tork Ağı, `ContinuousPaddleMixer`, `ConcreteMixingTrough` & `SiteBrazier` (`QA-AK-23`, `QA-AK-24`)
- **Değişecek Dosyalar:**
  - `Stage1TimberSiteRigController.cs:579-596,792-825,932-935,1019,1425,1594,2670,2754,2965,5107-5130`:
    - `WaterwheelAssembly`, `ContinuousPaddleMixer`, `MechanicalAutoBellows`, `StoneCrusher` yerleştirme + otomatik `RegisterTorqueNode(...)` bağlantısı eklenir (`Windmill` ve `StoneCrusher` görsel/GLB bağlantısı tamamlanır).
    - Yakın iki tork düğümü arasında `[E]` / şaft aracıyla `TryLinkTorqueShaft(...)` çağrılır ve 3B dönen mil görseli oluşturulur (`omegaRadPerSec` ile döner).
    - `ContinuousPaddleMixer` bir `ConcreteMixingTrough` üzerine yerleştirildiğinde/bağlandığında tork > eşik iken karıştırıcı paleti döner, harç/beton partisini otomatik karıştırır ve teknenin `Pot-Life` sertleşmesini duraklatır.
    - `ConcreteMixingTrough` 4 karışım için gerçek reçete girdilerini (çimento/kireç/puzzolan/agrega/su) envanterden veya `4 m` içindeki `SiteMaterialPile` yığınlarından doğrular ve tüketir.
    - `SiteBrazier` `[E]` ile yakılır (`TryIgniteSiteBrazier`) ve odun/kömür ile beslenir (`TryBatchFeedNearestStationFuel`); yakındaki tork istasyonlarına bakıldığında `GetTorqueNetworkSummary()` crosshair bağlamında gösterilir.
  - `Stage1InteractivePlayController.cs:5948`: `StepTorqueNetwork(dt, windSpeed, sampledRiverFlowSpeedMps, sampledRiverWaterDepthM)` ile nehir akış/derinliği (dondurulmuş sıvı dosyalarına `0 diff` ile, mevcut salt-okunur okuma üzerinden) geçirilir.

### Adım Q3.3 — Gerçek `StorageChest` UI, `StrawShippingCrate`, İç Mekânlar & Hava Uyarıları (`QA-AK-25`, `QA-AK-26`)
- **Değişecek Dosyalar:**
  - `Stage1TimberInteriorController.cs:1039-1044,1876,2248,2474-3327`:
    - `StorageChest`: Her sandık sabit `16` yuvalı `ChestSlot[16]` envanteri taşır (Save v5'e dahildir); `[E]` 3B kapağı açar ve `IsChestWindowOpen = true` yaparak çift yönlü aktarım penceresi açar (`Stage1VisualHotbarAndInventoryUi.cs:374`).
    - `TableAndBench`: `[E]` ile oturma/hızlı stamina+konfor yenilenmesi eklenir.
    - `HingedDoor` / `WindowShutter`: Açıldığında OBB silinmez, menteşe ekseninde `90°` döndürülerek açık kanadın çarpışması korunur; hata mesajlarındaki ham enum isimleri Türkçe adlara çevrilir.
    - `FirewoodDryingRack`: Islak odun (`[E]` ile yerleştir/al) tutar ve zamanla + hava kuruluğuna göre gerçekten kurutur.
    - `RootCellarTrapdoor`: Depolanan gıda/tohumlar için `0.3×` bozulma çarpanlı gerçek soğuk saklama yuvalarına bağlanır.
  - `Stage1InteractivePlayController.cs:19632-19750`: `StrawShippingCrate` kırılgan öğeleri (`GlassPane`, `RoofTile`) paketleyen/taşıyan gerçek kasa olur (`PocketMaxStack = 0`, el/araba ile taşınır, içindeki kırılganlara %85–100 darbe koruması sağlar); `Wheelbarrow` eğim düşüşü ve `[Q]`/`[G]` bırakmalarında `EvaluateFragileCargoInventoryImpact` çağrılır.
  - `Stage1InteractivePlayController.cs:14049,15718`: Barometre hızlı basınç düşüşü veya termometre `<= -5°C` okuduğunda fırtına/don hazırlık uyarısı `HudNotificationStack` üzerine gönderilir.
  - `SurvivalRecipeBookCatalog.cs:277,463,550`: Kaldırılmış anakronik isimler (`PlywoodSheathingPanel`, `TelescopicShoringProp`, `ToolConcreteVibrator`, `ToolTorqueWrench`, `MortarMixingTrough`) güncel kanonik isimlerle değiştirilir.

### Adım Q3.4 — `0 B/kare` Prosedürel Ses Havuzu ve Ses Seviyesi Bağlantısı (`QA-AK-27`)
- **Yeni Dosya:** `Assets/_Stratocraft/Character/Stage1ProceduralAudioPool.cs`
- **Mimari:**
  - Başlangıçta 1 kere üretilen prosedürel `AudioClip` kütüphanesi: ayak sesi (çimen/taş/ahşap/su), zıplama/iniş, kazma/balta/çekiç darbesi, tuğla/harç yerleştirme, beton dökümü, kapı gıcırtısı, 3 sürekli ortam döngüsü (rüzgar, yağmur, kamp/mangal ateşi).
  - Sabit `AudioSource[16]` 3B SFX havuzu (`PlayOneShotAt(clip, pos, volume * CombatSfxVolume, pitch)`) + 3 ortam `AudioSource` (`volume * AmbientVolume`) -> **`0 B/kare` GC**.
  - `Stage1CampfireAndCookingController.cs:1625,1648` ve `Stage1BloomeryAndForgingController.cs:3061-3154` içindeki sesler `CombatSfxVolume` / `AmbientVolume` çarpanına bağlanır.

---

## 5. `.NET 10` ve Unity PlayMode Doğrulama Matrisi (`QA-AK-01..QA-AK-28`)

### 5.1. Yeni `.NET 10` Birim & Sözleşme Test Dosyaları (`Tests/StandaloneCoreTests/`)
1. **`QaDeepeningInputHudAndSettingsTests.cs`** (`QA-AK-01..08, 21`):
   - `Stage1HudNotificationStack` öncelik sıralaması, `MaxVisibleLines = 3`, zaman aşımı ve `CopyTopVisibleNonAlloc` `0 B` alloc doğrulaması.
   - `Stage1ModalInputPolicy` tam doğruluk tablosu (Mod Studio, Knapping, BleedOut, Death, BodyInspect, Catalog, RadialWheel, Chest, ESC, `[F7..F12]` Survival blokajı).
   - Sıfır-fallback rebinding testi (eski tuş kesinlikle `false` döner).
   - `CrosshairPromptArbiter` tekil öncelik seçimi.
   - `DifficultyPreset` (`0.70x` Easy, `0.00x` Barışçıl) ve 6 performans ayarının kalıcılık kontratı.
2. **`QaDeepeningConstructionDagAndSaveV5Tests.cs`** (`QA-AK-13..20`):
   - Canlı `WeatherUnderRain`/`WeatherAmbientTempC` -> taze harç erimesi ve `SiteBrazier` don koruması; parça-bazlı `isSheltered = true/false` ayrımı.
   - `PlasterOrPaint` ve `ConcretePour` (4 karışım, kalıp içi sınırlama, kirli kova iadesi) Hold-Drag stok kontratı.
   - `HoldDragGroundAnchorToleranceM` eşitliği (`GreenValid` -> `isGrounded == true`).
   - `TimberFormworkBoard`, `SteelFrame` cephe, 4 beton kovası ve `%25` vs `%100` `FillRatio01` DAG kuralları.
   - `[F2]` `14 m` lokalizasyon, `SteelAndRebarRack` ve RC Stage 1 kit içeriği.
   - Save/Load v5: `_pieceSettlementFlags` round-trip, eski v4 geriye dönük okuma, `SlurryPuddles` 0-temizleme, `CargoCarriers`, envanter `PotLife`, `Stations` ve `TorqueNetwork` round-trip.
3. **`QaDeepeningLogisticsTorqueAndInteriorTests.cs`** (`QA-AK-09..12, 22..27`):
   - Katman 2/3 4-kademeli teslimat (sıfır eşya silinmesi, istasyon `ReadyOutputCount` güvenliği) & Hotbar `35 kg` kütle sınırı.
   - `ID 131..142` 12 R1/R6 eşyası tarif/katalog varlığı, `LogAndSteelCart` çelik→çelik boşaltma, `[C]` kristal tam filtre, anakronik isim `0` taraması.
   - Yağmur bağlayıcı `SubId = 1` (%15 mukavemet) ve branda koruması (`%0` bozulma).
   - `WaterwheelAssembly` nehir debisi -> `> 0 Nm` tork -> `ContinuousPaddleMixer` otomatik karıştırma + `Pot-Life` duraklatma.
   - `ConcreteMixingTrough` 4 karışım gerçek reçete kontrolü, `StorageChest` 16 yuva aktarım & kalıcılık, `StrawShippingCrate` kırılgan darbe koruması, açık kapı dönen OBB, `FirewoodDryingRack` & `RootCellarTrapdoor`.

### 5.2. Unity Editör & Canlı PlayMode Doğrulama Planı (`QA-AK-28`)

| Test Adımı | Komut / Sahne Kontrolü | Geçiş Kriteri |
| :--- | :--- | :--- |
| **1. Dondurulmuş Sıvı Kilidi** | `git diff -- Assets/_Stratocraft/Physics/Data/FluidCell16.cs Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs` | Tamamen boş (**`0 diff`**) |
| **2. `.NET 10` Tam Paket** | `dotnet test Tests/StandaloneCoreTests/StandaloneCoreTests.csproj` | `%100 PASS`, `0 Warning`, `0 Error` |
| **3. Unity Batch Derleme** | Unity `6000.6.7f1` `-batchmode` script derleme | `0 Error / 0 Warning` |
| **4. PlayMode Görsel & Akış Doğrulama** | `1280×720` ve `1920×1080` ekran görüntüleri (`QaFix_01..06`): (1) `LastFeedbackText` toast + tekil crosshair, (2) Mod Studio / Knapping tıklama + imleç serbestliği, (3) 2B tuğla + sıva/badana + 4 beton kovası DAG, (4) Save/Load v5 köy + slurry + araba + sandık geri yükleme, (5) Yağmur altında branda vs açık duvar + `SiteBrazier`, (6) `Waterwheel` -> 3B şaft -> `ContinuousPaddleMixer` + tork HUD | Tüm `QA-AK-01..QA-AK-28` maddeleri yeşil, kararlı durum **`0 B/kare` GC**, VRAM `< 16.0 MB`, RAM `< 2.500 MB` |
| **5. Kalite Kapısı** | `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1` | 7/7 adım yeşil |
