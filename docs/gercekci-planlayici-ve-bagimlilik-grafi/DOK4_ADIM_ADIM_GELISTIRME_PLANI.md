[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **DOK4: Adım Adım Geliştirme Planı**

---

# DOK4 — Adım Adım Geliştirme Planı: Gerçekçi Modüler İzometrik Planlayıcı (`[N]`), Kanonik Marangozluk Çatısı ve Reaktif İnşa Bağımlılık Grafı (`BlueprintDependencyDag`)

> **Planlama Kapsamı ve Kaynak Eşleşmesi:** Bu teknik uygulama planı; [DOK1](./DOK1_HEDEF_VE_GEREKSINIMLER.md) içindeki `20` kabul kriterini (`AK-01..AK-20`) ve `10` uç senaryoyu (`S-01..S-10`), [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) adli denetimindeki `EG-1..EG-5` / `Editor.log` kök nedenleri ile korunması zorunlu `Akış E` inşa yardımcılarını ve [DOK3](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) içindeki `10` maddelik *"Kabul Et / Uyarla / Reddet"* mimari karar matrisini **6 sıralı ve atomik uygulama fazına (`Faz R1 -> Faz R6`)** dönüştürür.
>
> **Değişmez Mühendislik Kısıtları (`AK-19`, `AK-20`):** Kararlı durumda `0 B/kare` GC Alloc, `<= 6` hologram çizim çağrısı (`nodeGoCount = 0`, `leakedMeshes = 0`), `< 16.0 MB` kaplama VRAM, `< 2.500 MB` RAM, `>= 60 FPS`, Unity 6 + `.NET 10` `0 Error / 0 Warning` (`TreatWarningsAsErrors=true`, `#nullable enable`), `0` sabit mutlak yol ve `Assets/_Stratocraft/Voxel/Fluids/` altındaki `4` dondurulmuş akışkan dosyasında **`0 diff`**.

---

## 1. Mimari Özet, Katman Ayrımı ve Faz Bağımlılık Diyagramı

[DOK3 §3.1](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) mimari katman ayrımı (Karar `#8`) uyarınca sistem, Unity görselleştirmesinden tamamen bağımsız saf C# çekirdek katmanları ile ince bir Unity sunum/etkileşim katmanına ayrılır:

1. **Katman 0 — Çift Giriş Tekil Tüketim Köprüsü (`Stratocraft.Character` + saf C# `DualInputCoalescerState`):** Donanım (`Legacy`) ve otomasyon (`Unity.InputSystem`) kenarlarını `F / F+1` yankı bastırmasıyla tekilleştirir; `DualGuiButton` içinde gerçek fare ile simüle fareyi kesin izole eder.
2. **Katman 1 — Modüler Hücre-Kenar Plan Verisi (`Stratocraft.Core.Construction.ModularBuildingPlanGraph`):** `1.60 m` yarım-modül / `3.20 m` tam aks ızgarası, birleşik `L/T/U/H/O` oda topolojisi, opsiyonel gerçek `45°` dış köşe pahı, tek geçişli direk yerleştirme ve `32` adımlı `0-GC` geri alma tamponu.
3. **Katman 2 — Kanonik Marangozluk Çatı & Parça Üreticisi (`CanonicalCarpentrySpec`, `ModularRoofFramingSolver`, `PostAndFillLogCabinEmitter`):** `47-Case` (8-komşu) + 2-geçişli saçak mesafe alanı üzerinden %100 düzlemsel çatı, `45°` vadi/sırt mertekleri, **`0.24 m × 0.045 m`** mertek-kırpılmış tahtalar (`0.246 m` sıra adımı, `0.008 m` aks derzi, `maxOverlap = 0.000 m`) ve `RidgeCapBoard` — `[N]`, FPS, `[F2]` ve Köy/Kasaba için **tek kaynak**.
4. **Katman 3 — Reaktif İnşa Bağımlılık Grafı & Statik Doğrulayıcı (`BlueprintDependencyDag`, `TimberBlueprintStructuralAnalyzer`):** `0-GC` CSR depolamalı Kahn Topolojik Sınır grafı (`Locked | ReadyToDig | ReadyToBuild | Built`), gerçek voksel toprak çukuru derinlik denetimi (`IsSoilPitReady >= 0.45 m`) ve `O(deg)` reaktif yayılım.
5. **Katman 4 — İzometrik UX, `0-GC` Çok Katmanlı Hologram & `Akış E` Yardımcı Kancaları (`Stage1TimberBlueprintPlannerController`, `Stage1TimberPlacementPreviewController`, `Stage1InteractivePlayController`):** *V Rising* kat kesiti, *The Riftbreaker* 4-araç sürükle-bırak UX, alete göre nabızlı `<= 6` DrawCall hologram ve mevcut kürek/direk/balta/çivi yardımcılarının DAG `ReadyList` üzerine bağlanması.

### 1.1. Faz Bağımlılık Diyagramı (`Faz R1 -> Faz R6`)

```mermaid
flowchart TD
    R1["Faz R1: Giris Cift-Tetikleme ve Error Pause Duzeltmesi\n(StratocraftDualInput + ParametricArchitect:840)"] --> R2["Faz R2: Moduler Izgara ve Hucre-Kenar Plan Grafi\n(ModularBuildingPlanGraph + Tek Gecisli Direkler)"]
    R2 --> R3["Faz R3: Tek Kaynakli Marangozluk Catisi ve 0.24m Kalas Ureticisi\n(CanonicalCarpentrySpec + ModularRoofFramingSolver)"]
    R3 --> R4["Faz R4: Reaktif Insa Bagimlilik Grafi ve Akis E Kancalari\n(BlueprintDependencyDag CSR + IsSoilPitReady + Build-Assist)"]
    R4 --> R5["Faz R5: V Rising ve Riftbreaker Izometrik UX ve 0-GC Hologram\n(4-Arac Ust Bar + Kat Kesiti + 3 Agirlikli Instanced Cizim)"]
    R5 --> R6["Faz R6: Kontrat Loglari, T01..T20 Testleri, PlayTest ve Kalite Kapisi\n(StandaloneCoreTests + Gercek Giris PlayTest + 0 Diff Sivi)"]
```

### 1.2. Gereksinim ve Senaryo İzlenebilirlik Matrisi (`DOK1` -> `DOK4`)

| Faz | Kapatılan `DOK2` Kök Nedenleri | Karşılanan `DOK1` Kriterleri (`AK`) | Karşılanan Uç Senaryolar (`S`) | Doğrulama Testleri |
| :---: | :--- | :--- | :--- | :--- |
| **Faz R1** | `StratocraftDualInput` `F/F+1` `N`/`F5` sıçraması, `DualGuiButton` çift tıklama, `ParametricArchitect.cs:840` `Debug.LogError` (`EG-5`) | `AK-03`, `AK-04`, `AK-10`, `AK-13` | `S-10` (hata durdurma yasağı) | `T01..T03`, `PT_R1` |
| **Faz R2** | `MoveVertex(orthoSnap:false)` yamuk poligon (`EG-3/4`), `visiblePosts=26` vs `Direk:96` patlaması (`EG-1/2`) | `AK-01`, `AK-02`, `AK-06..AK-13` | `S-01..S-10` | `T04..T13`, `PT_R2..PT_R4` |
| **Faz R3** | `StraightSkeletonRoofSolver` OBB yamuk çatı + havada `1.5m` kalkan dikmesi (`EG-2/3/4`), `0.484m` dev bloklar + eksik `RidgeCapBoard` | `AK-01`, `AK-06`, `AK-07`, `AK-13` | `S-03`, `S-04`, `S-08` | `T14..T16`, `PT_R3..PT_R4` |
| **Faz R4** | Katı 4-aşama kilidi (`ApplyLayeredNodeVisibility`), havadaki direğe zemin kazısı (`EG-2`), eksik `IsPitDug`/DAG | `AK-14..AK-18` | `S-09` (`IsBuilt` kilit koruma) | `T17..T19`, `PT_R5..PT_R7` |
| **Faz R5** | `FaintGhost` `994`-düğüm görsel gürültüsü (`EG-1..4`), eski `8` araçlı / `5-Gen/6-Gen` UI | `AK-03..AK-12`, `AK-17`, `AK-19` | `S-01`, `S-05`, `S-06`, `S-10` | `T20`, `PT_R2..PT_R5` |
| **Faz R6** | Regresyon koruması, `0-GC`, VRAM/RAM/FPS, donmuş sıvı koruması | `AK-19`, `AK-20` (ve tüm `AK-01..20`) | Tümü (`S-01..S-10`) | `T01..T20`, `PT_R1..PT_R8`, `quality-gate.ps1` |

---

## 2. Faz R1 — Acil Giriş Çift-Tetikleme & Hata-Durdurma (`Error Pause`) Düzeltmesi

**Hedef:** Gerçek klavyede `N` ve `F5` tuşlarının `F` ve `F+1` karelerinde çift tetiklenmesini, `DualGuiButton` üzerinde gerçek fare tıklamasının iki kez sayılmasını ve `Ctrl+Sürükle` sırasında Unity Editor'ı donduran `Debug.LogError` çağrısını **diğer tüm fazlardan önce** kalıcı olarak ortadan kaldırmak (`AK-03`, `AK-04`, `AK-10`, `AK-13`).

### 2.1. `DOK2` Kök Neden Özeti (Hedeflenen Birebir Satırlar)

1. **`N` ve `F5` Ardışık Kare Çift Tetiklemesi (`Editor.log:18784..23845` ve `24831..24897`):**
   - [ProjectSettings.asset](../../ProjectSettings/ProjectSettings.asset#L690) `activeInputHandler: 2` (`Both`) olduğu için hem Legacy `UnityEngine.Input` hem `Unity.InputSystem` aynı fiziksel tuş basışını alır.
   - [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L72-L90): `InputSystem.onAfterUpdate` hiçbir `InputUpdateType` filtresi olmadan her alt-güncellemede (`Fixed`, `BeforeRender`, `Dynamic`) çalışıp `_pendingKeyDown[idx] = true` yazar.
   - [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L129-L149): Kare `F`'de [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L2019) `PromotePendingForFrame()` çağırıp `_promotedUnityFrame = F` olarak kilitledikten sonra gelen `OnInputSystemAfterUpdate` bayrağı Kare `F+1`'e sarkar.
   - [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L246-L254): `GetKeyDown` Legacy'den `true` döndüğünde (`#L249`) bekleyen kuyruğu temizlemediği ve Legacy yankı bastırma kaydı tutmadığı için Kare `F+1`'de `#L251` (`_activeKeyDownFrame[idx] == F+1`) ikinci kez `true` döner -> [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4039-L4042) (`N`) ve [ArchitectSiteCameraController.cs](../../Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs#L96-L100) (`F5`) anında geri kapanır.
2. **`DualGuiButton` Gerçek Fare Çift Tıklaması (`Editor.log:24347..24670`):**
   - [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L304-L362): Gerçek `MouseDown` karesinde (`F_down`) `GUI.Button` yalnızca `hotControl` alır (`false` döner), ancak `OnInputSystemAfterUpdate` (`#L95`) `_pendingMouseDown[0] = true` yazar. `F_down + 1` karesinin `Repaint` fazında Legacy `GetMouseButtonDown(0)` artık `false` olduğu için `WasSimulatedMousePressedThisFrame(0)` (`#L308`) gerçek fareyi **simüle fare sanıp `true`** döndürür (1. tetiklenme); `F_up` karesinde `GUI.Button` (`#L319`) `MouseUp` olayında tekrar `true` döndürür (2. tetiklenme).
3. **`CtrlDragUniformScale` `Debug.LogError` -> Unity Error Pause (`EG-5`, `Editor.log:25479..25564`):**
   - [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L682-L842): Sürüklemeye `Ctrl` olmadan başlanıp ilk karelerde `MoveVertex(..., orthoSnap: false)` (`#L737`) ile en/boy oranı bozulduktan sonra sürükleme ortasında `Ctrl` basıldığında `#L732`/`#L751` `_dragStartedWithCtrlScale = true` atar ama `_dragStartBoundsSpanX/_dragStartBoundsSpanZ` (`#L945-L949`) yenilenmez. Bırakma karesinde `#L840` canlı üretim kodunda **`Debug.LogError`** fırlatır (`diff=0,1775 > 0.03`) ve Unity Editor'ı Error Pause ile dondurur.

### 2.2. Somut C# Çözüm Tasarımı (`0-GC` & `.NET 10` Test Edilebilir Çekirdek)

Giriş tekilleştirme durum makinesini Unity'den bağımsız saf bir C# yapı (`Assets/_Stratocraft/Core/Construction/DualInputCoalescerState.cs`) olarak ayırıp `StratocraftDualInput.cs` içine bağlarız; böylece `F / F+1` kenar bastırması ve gerçek-vs-simüle fare ayrımı `Stratocraft.StandaloneCoreTests` içinde deterministik birim testlerle (`T01..T03`) doğrudan kanıtlanır:

```csharp
// Assets/_Stratocraft/Core/Construction/DualInputCoalescerState.cs (Saf C#, 0-GC, .NET 10 + Unity 6)
namespace Stratocraft.Core.Construction
{
    public enum DualInputSource : byte
    {
        None = 0,
        LegacyHardware = 1,
        InputSystemSimulated = 2
    }

    /// <summary>
    /// 0-GC delegate-siz Legacy girdi okuyucu sozlesmesi (Unity'de UnityLegacyInputSource struct'i,
    /// .NET 10 testlerinde MockLegacyInputSource struct'i ile SIFIR bellek tahsisiyle cagrilir).
    /// </summary>
    public interface ILegacyInputSource
    {
        bool GetKeyDown(int keyIdx);
        bool GetKey(int keyIdx);
        bool GetKeyUp(int keyIdx);
        bool GetMouseButtonDown(int button);
        bool GetMouseButton(int button);
        bool GetMouseButtonUp(int button);
    }

    public sealed class DualInputCoalescerState
    {
        public const int MaxKeySlots = 512;
        public const int MaxMouseButtons = 3;
        public const int LegacyEchoSuppressFrames = 2;

        private int _promotedFrame = -1;

        // Klavye durumlari
        private readonly bool[] _pendingSimKeyDown = new bool[MaxKeySlots];
        private readonly bool[] _pendingSimKeyUp = new bool[MaxKeySlots];
        private readonly int[] _activeSimKeyDownFrame = new int[MaxKeySlots];
        private readonly int[] _activeSimKeyUpFrame = new int[MaxKeySlots];
        private readonly int[] _lastLegacyKeyDownFrame = new int[MaxKeySlots];
        private readonly bool[] _legacyKeyHeldAtLastLegacyDown = new bool[MaxKeySlots];
        private readonly int[] _consumedKeyDownFrame = new int[MaxKeySlots];

        // Fare durumlari (OS Pointer vs Simulated Pointer kesin izolasyonu)
        private readonly bool[] _pendingSimMouseDown = new bool[MaxMouseButtons];
        private readonly bool[] _pendingSimMouseUp = new bool[MaxMouseButtons];
        private readonly int[] _activeSimMouseDownFrame = new int[MaxMouseButtons];
        private readonly int[] _activeSimMouseUpFrame = new int[MaxMouseButtons];
        private readonly int[] _lastLegacyMouseDownFrame = new int[MaxMouseButtons];
        private readonly bool[] _legacyMouseSessionActive = new bool[MaxMouseButtons];
        private readonly int[] _consumedMouseDownFrame = new int[MaxMouseButtons];
        private int _lastGuiButtonConsumedFrame = -1;

        public void RecordInputSystemKeyEdge(int keyIdx, bool pressed, bool released);
        public void RecordInputSystemMouseEdge(int button, bool pressed, bool released);

        /// <summary>
        /// Kare basinda tek kez cagrilir: Legacy donanim durumunu yakalar,
        /// Legacy ile zaten okunmus (veya halen basili) tus/fare yankilarini bastirir,
        /// yalnizca gercekten saf simule (InputSystem) olaylarini activeFrame'e terfi ettirir.
        /// </summary>
        public void BeginFrame<TLegacy>(
            int frameCount,
            ReadOnlySpan<int> trackedKeyIndices,
            in TLegacy legacy) where TLegacy : struct, ILegacyInputSource;

        public bool QueryKeyDown(int keyIdx, int frameCount, bool legacyDownNow, out DualInputSource source);
        public void ConsumeKeyDown(int keyIdx, int frameCount);

        public bool QueryMouseDown(int button, int frameCount, bool legacyDownNow, out DualInputSource source);
        public void ConsumeMouseDown(int button, int frameCount);

        /// <summary>
        /// Yalnizca saf InputSystem simulasyon tiklamasinda true doner:
        /// _legacyMouseSessionActive == true veya (frame - _lastLegacyMouseDownFrame <= 2) ise KESINLIKLE false!
        /// </summary>
        public bool CanTriggerSimulatedGuiHit(int frameCount, bool legacyMouseDownNow, bool legacyMouseHeldNow);
        public void MarkGuiButtonConsumed(int frameCount, bool wasSimulated);
    }
}
```

#### Kesin Çalışma Kuralları (`StratocraftDualInput.cs` Entegrasyonu)

1. **`InputUpdateType` Filtrelemesi (`OnInputSystemAfterUpdate`):**
   - `UnityEngine.InputSystem.LowLevel.InputState.currentUpdateType` değeri `Fixed`, `BeforeRender` veya `Editor` iken tuş/fare kenar kaydı **atılır** (yalnızca `InputUpdateType.Dynamic` ve `InputUpdateType.Manual` kabul edilir).
2. **Legacy Önceliği ve `F -> F+1..F+2` Yankı Bastırması:**
   - Kare `F`'de `legacy.GetKeyDown(idx)` `true` ise: `_lastLegacyKeyDownFrame[idx] = F`, `_legacyKeyHeldAtLastLegacyDown[idx] = true`, `_pendingSimKeyDown[idx] = false`, `_activeSimKeyDownFrame[idx] = -1`.
   - `BeginFrame(F+1)` içinde `_pendingSimKeyDown[idx]` terfi ettirilmeden önce şu kural uygulanır:
     ```csharp
     bool isLegacyEcho =
         (frameCount - _lastLegacyKeyDownFrame[idx] <= LegacyEchoSuppressFrames) ||
         legacy.GetKey(idx) ||
         _legacyKeyHeldAtLastLegacyDown[idx];
     if (!isLegacyEcho) _activeSimKeyDownFrame[idx] = frameCount;
     _pendingSimKeyDown[idx] = false;
     ```
   - `_legacyKeyHeldAtLastLegacyDown[idx]` ancak `legacy.GetKeyUp(idx)` veya `!legacy.GetKey(idx)` gözlemlendiğinde sıfırlanır.
   - `GetKeyDown(KeyCode)` içindeki son çare doğrudan `ctrl.wasPressedThisFrame` kontrolü ([StratocraftDualInput.cs#L252-L253](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L252-L253)) **kaldırılır** (çünkü `OnInputSystemAfterUpdate` + `BeginFrame` zaten tekil kenar kuyruğunu taşır; doğrudan okuma `F`'deki bastırmayı by-pass ederdi!).
3. **Tekil Tüketim Mandalı (`ConsumeKeyDown`):**
   - [Stage1InteractivePlayController.cs#L4041](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4041) `KeyCode.N` işlediği anda `StratocraftDualInput.ConsumeKeyDown(KeyCode.N)` çağırır.
   - [ArchitectSiteCameraController.cs#L98](../../Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs#L98) `KeyCode.F5` işlediği anda `StratocraftDualInput.ConsumeKeyDown(KeyCode.F5)` çağırır.
   - `Stage1TimberBlueprintPlannerController` `KeyCode.Escape` işlediği anda `StratocraftDualInput.ConsumeKeyDown(KeyCode.Escape)` çağırarak aynı karede Pause menüsünün açılmasını (`AK-12`) garanti altına alır.
4. **OS Fare vs Simüle Fare İzolasyonu (`DualGuiButton`):**
   - `legacy.GetMouseButtonDown(0)` yakalandığı anda `_legacyMouseSessionActive[0] = true` ve `_lastLegacyMouseDownFrame[0] = F` olur; `_pendingSimMouseDown[0]` ve `_activeSimMouseDownFrame[0]` sıfırlanır.
   - `_legacyMouseSessionActive[0]` bayrağı `legacy.GetMouseButtonUp(0)` görüldükten sonraki `2` kare boyunca da aktif kalır. Bu pencerede `CanTriggerSimulatedGuiHit(...)` **daima `false`** döndürür -> gerçek OS tıklaması yalnızca `GUI.Button`'ın `EventType.MouseUp` olayında tam `1` kez tetiklenir!
   - Otomatik PlayTest / MCP `Mouse.current` enjeksiyonu yaptığında Legacy fare durumlarının tamamı `false` olduğundan `_activeSimMouseDownFrame[0] == F` terfi eder, `CheckSimulatedGuiHit` `Repaint` fazında tam `1` kez tetiklenir ve `MarkGuiButtonConsumed(F, wasSimulated: true)` o karede hem `_lastGuiButtonConsumedFrame = F` hem `_consumedMouseDownFrame[0] = F` kilidi koyar.
5. **Üretim Kodundan `Debug.LogError` Kaldırılması (`ParametricArchitect.cs#L840`):**
   - [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L838-L841](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L838-L841) satırındaki `Debug.LogError(...)` **tamamen kaldırılır**.
   - `MouseDown` anında seçilen sürükleme modu kilitlenir; sürükleme ortasında `Ctrl` tuşu değişirse `_dragStartBoundsSpanX/_dragStartBoundsSpanZ` atomik yeniden yakalanır ve sınır aşımı (`3.20 m .. 32.0 m`) sessizce kelepçelenir (Faz R2'de yerini ızgara adımlı ölçeklemeye bırakır).

**Faz R1 Kabul Ölçütü:** `[INPUT-CONTRACT]` logu gerçek donanımda `10` ardışık `N` ve `10` ardışık `F5` (klavye + UI butonu) basışında `bounces=0`, `toggleCount=1` verir; sürükleme ortasında `Ctrl` bas/bırak yapıldığında `0` `Debug.LogError` ve `0` Editor Error Pause oluşur.

---

## 3. Faz R2 — Gerçek Hayat Modüler Izgara & Hücre-Kenar Plan Grafı (`ModularBuildingPlanGraph`)

**Hedef:** Keyfi yamuk çokgenleri (`MoveVertex(orthoSnap:false)` trapez deformasyonunu, `5-Gen / 6-Gen / Uz.6` çarpık şablonlarını) ve `visiblePosts=26` vs `Direk:96` patlamasını tamamen kaldırıp, gerçek *Pièce-sur-Pièce* marangozluk kurallarına uyan **`1.60 m` yarım-modül / `3.20 m` tam aks** modüler hücre-kenar grafına geçmek (`AK-01`, `AK-02`, `AK-06..AK-13`, `S-01..S-10`).

### 3.1. Temel Geometri ve Izgara Değişmezleri (`0-GC` Düz Diziler)

- **Izgara Ölçeği:** `HalfModuleM = 1.60f` (`1` hücre = `1.60 m × 1.60 m`), `FullBayM = 3.20f` (`2` hücre), `MaxUnsupportedSpanM = 3.60f`, `InteriorColumnTriggerSpanM = 4.20f`, `StoryHeightM = 2.95f` (`1..4` kat).
- **Sabit Kapasite Düz Tamponlar (`0 B` Kararlı-Durum GC):**
  - Maksimum şantiye ızgarası: `GridDim = 24` (`24 × 1.60 m = 38.4 m > 32.0 m` maks yapı boyu), `MaxStories = 4`.
  - Hücre dizisi: `byte[MaxStories * GridDim * GridDim]` = yalnızca **`2.304` bayt**! Undo/Redo yığını (`32` adım, `AK-12`) düz kopyalamayla yalnızca `~76 KB` sabit havuz kullanır (`0 B/işlem` GC).
- **Serbest Arazi Yönelimi + İç Gönye Kilidi (`DOK1 §1.3`):**
  - Tüm yapı `Vector2 OriginXZ` ve `float PrimaryYawRad` (`0°..360°`, `R` ile `15°`, `Shift+R` ile `5°`) yerel koordinat çerçevesinde tanımlıdır.
  - Yerel eksende her duvar %100 dik (`90°`) — yalnızca dış köşe pahında gerçek `45°` (`1.60 m × √2 ≈ 2.2627 m`) izin verilir.

### 3.2. Somut C# Veri Yapıları ve Metot İmzaları (`Stratocraft.Core.Construction`)

Yeni dosya: `Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs`

```csharp
#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public readonly struct CellCoord : IEquatable<CellCoord>
    {
        public readonly short X;
        public readonly short Z;
        public CellCoord(short x, short z) { X = x; Z = z; }
        public bool Equals(CellCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object? obj) => obj is CellCoord c && Equals(c);
        public override int GetHashCode() => (X << 16) ^ (ushort)Z;
    }

    [Flags]
    public enum GridCellFlags : byte
    {
        Empty = 0,
        OccupiedRoom = 1 << 0,
        SupportedPorch = 1 << 1,
        SupportedJetty = 1 << 2,
        BuiltLocked = 1 << 3,
        InvalidTerrain = 1 << 4
    }

    public enum CornerChamferMask : byte
    {
        None = 0,
        CutNorthEast = 1, // +X,+Z dis koseyi 45 derece pahla
        CutNorthWest = 2, // -X,+Z dis koseyi 45 derece pahla
        CutSouthEast = 3, // +X,-Z dis koseyi 45 derece pahla
        CutSouthWest = 4  // -X,-Z dis koseyi 45 derece pahla
    }

    public enum ModularEdgeKind : byte
    {
        None = 0,
        Exterior = 1,
        InteriorPartition = 2,
        OpenPortal = 3,
        ChamferExterior45 = 4,
        OpenFreestandingWall = 5
    }

    public enum WallOpeningKind : byte
    {
        Solid = 0,
        Door = 1,
        SingleWindow = 2,
        DoubleWindow = 3,
        WideArchPortal = 4
    }

    public enum StarterPresetKind : byte
    {
        HunterCabin1Story = 0,  // 6.4m x 4.8m (4x3 hucre, 1 kat, Besik)
        FamilyHouse2Story = 1,  // 6.4m x 6.4m (4x4 hucre, 2 kat, Besik)
        LManor2Story = 2,       // 9.6m x 6.4m L-plan (2 kat, Vadi-Mahya Besik)
        TWorkshop2Story = 3     // 9.6m x 6.4m T-plan (2 kat, Vadi-Mahya Besik/Kirma)
    }

    [Flags]
    public enum PostRoleFlags : byte
    {
        None = 0,
        ExteriorCorner = 1 << 0,
        BaySubdivision = 1 << 1,
        InteriorIntersection = 1 << 2,
        OpeningJamb = 1 << 3,
        PorchColumn = 1 << 4,
        InteriorGridSupport = 1 << 5,
        GableKingPost = 1 << 6
    }

    public struct ModularWallBay
    {
        public int BayId;
        public byte StoryIndex;
        public Vector2 LocalA;
        public Vector2 LocalB;
        public Vector2 WorldA;
        public Vector2 WorldB;
        public float SpanM;
        public ModularEdgeKind EdgeKind;
        public WallOpeningKind Opening;
        public bool HasBalconyOutside;
        public bool IsBuiltLocked;
        public bool IsGableEnd;
        public int PostIndexA;
        public int PostIndexB;
    }

    public struct ModularPostSpec
    {
        public int PostId;
        public Vector2 LocalXZ;
        public Vector2 WorldXZ;
        public float GroundY;
        public float BaseY;            // GroundY - PlannedEmbedDepthM (IsGrounded ise)
        public float TopY;
        public byte MinStory;
        public byte MaxStory;
        public float PlannedEmbedDepthM;
        public bool IsGrounded;
        public bool IsBuiltLocked;
        public PostRoleFlags Roles;
    }

    public struct ModularStairwellSpec
    {
        public CellCoord OriginCell;   // 1x2 hucre (1.60m x 3.20m)
        public byte FromStory;
        public byte Direction4;        // 0=+Z, 1=+X, 2=-Z, 3=-X
        public bool IsValid;
    }

    public struct TerrainProbeResult
    {
        public float GroundY;
        public bool IsWater;
        public bool IsSteepCliff;
        public bool IsBlockedObstacle;
        public bool IsValid => !IsWater && !IsSteepCliff && !IsBlockedObstacle;
    }

    public struct PlanValidationReport
    {
        public bool IsValidForConfirm;
        public int InvalidTerrainCellCount;
        public int UnsupportedUpperCellCount;
        public bool MissingStairwellHint;
        public byte PrimaryIssueCode;  // 0=OK, 1=Water, 2=Cliff, 3=Obstacle, 4=Overhang, 5=MinSize
    }

    public interface ITerrainProbeSource
    {
        TerrainProbeResult Sample(Vector2 worldXZ);
    }

    public sealed class ModularBuildingPlanGraph
    {
        public const float HalfModuleM = 1.60f;
        public const float FullBayM = 3.20f;
        public const float MaxBaySpanM = 3.60f;
        public const float MaxBuildingExtentM = 32.0f;
        public const int GridDim = 24;
        public const int MaxStories = 4;
        public const int MaxUndoDepth = 32;

        // Salt okunur cikti listeleri (onceden tahsisli, 0-GC yeniden kullanim)
        public readonly List<ModularPostSpec> Posts = new(32);
        public readonly List<ModularWallBay> WallBays = new(96);
        public readonly List<ModularStairwellSpec> Stairwells = new(4);
        public readonly List<CellCoord> OccupiedCells = new(256);

        public Vector2 OriginXZ { get; private set; }
        public float PrimaryYawRad { get; private set; }
        public float BaseGroundY { get; private set; }
        public int StoryCount { get; private set; } = 1;
        public RoofStylePreset RoofStyle { get; set; } = RoofStylePreset.Gable;
        public PlanValidationReport Validation { get; private set; }

        // Saf C# 0-GC arazi ornekleyici enjeksiyonu (struct kisiti sayesinde SIFIR delegate tahsisi!)
        public bool TryAddRoomRect<TTerrain>(int story, CellCoord cMin, CellCoord cMax, in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
        public bool TryAddWallLine<TTerrain>(int story, CellCoord cA, CellCoord cB, in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
        public bool TryToggleCornerChamfer45(int story, CellCoord cornerCell);
        public bool TryCycleWallOpening(int wallBayId);
        public bool TryPlaceOrRotateStairwell(int fromStory, CellCoord cell, byte direction4);
        public bool TryResizeWallByGridSteps<TTerrain>(int wallBayId, int deltaHalfModules, bool uniformScaleAll, in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
        public bool TryEraseCellOrEdge<TTerrain>(int story, CellCoord cell, int optionalWallBayId, in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
        public void StampStarterPreset<TTerrain>(StarterPresetKind preset, Vector2 originXZ, float yawRad, in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
        public bool TryUndo();
        public bool TryRedo();
        public void LockBuiltRegionsFromNodes(ReadOnlySpan<Vector3> builtWorldPositions);
        public void RebuildTopologyAndPostsSinglePass<TTerrain>(in TTerrain terrainSampler) where TTerrain : struct, ITerrainProbeSource;
    }
}
```

### 3.3. `96` Direk Patlamasını Bitiren Tek Geçişli Direk Yerleştirme Kuralı (`RebuildTopologyAndPostsSinglePass`)

[DOK2 §4.2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) adli raporunda tespit edilen `6` ayrı direk üreteci ve `EmitSegmentedWallCourse` içindeki sıra-bazlı kayan ek direkler ([PostAndFillLogCabinEmitter.cs#L576-L655](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L576-L655)) **tamamen kaldırılır**. Yerine şu tek deterministik akış gelir:

1. **Hücre Birleşimi (`Cell Union`) & Sınır Sınıflandırması (`S-02`, `S-03`, `S-07`):**
   - `story` katmanında `OccupiedRoom` bitleri okunur. Kenardan `BFS` taşma dolgusu (`_scratchFlood[576]`, `0-GC`) ile dış uzay ve kapalı iç avlu (`O-Plan`, `S-03`) ayırt edilir.
   - Bir tarafı dolu diğer tarafı boş (dış veya avlu) kenarlar -> **`Exterior`** (veya pahlı hücrede **`ChamferExterior45`**).
   - İki farklı oda kimliği / açıkça bölünmüş iç kenar -> **`InteriorPartition`** (eski bir dış duvar yeni odayla iç duvar olduğunda mevcut `Door` korunur, dış `Window` otomatik `Solid`/`Door` yapılır — `S-07`).
   - Aynı odanın iç hücre kenarları -> **`None`** (çift duvar imkânsız!).
2. **Üst Kat Desteği & Cumba/Sundurma Kuralı (`S-05`):**
   - `story > 0` için `(x, z)` hücresi `story - 1`'de dolu değilse, `story - 1` dolu alanına Manhattan mesafesi `== 1` (`1.60 m`) ise **`SupportedJetty`** olarak onaylanır; `> 1` ise alt kata otomatik **`PorchColumn`** (dış destek direkleri) eklenir veya geçersiz arazide kırmızı uyarı verir.
3. **Eğimli Arazi Ankrajı & Geçersiz Zemin Denetimi (`S-04`, `S-10`):**
   - `BaseGroundY`, geçerli köşe noktalarının maksimum sağlam zemin kotuna hizalanır; yamaçta alçakta kalan her direğin `BaseY = cornerGroundY - PlannedEmbedDepthM` (`>= 0.65 m`) olarak aşağı uzatılır (**sıfır havada direk!**).
   - Su, dik uçurum veya dev kaya hücreleri `InvalidTerrain` işaretlenir; `Validation.IsValidForConfirm = false` olur ve Türkçe neden kodu (`PrimaryIssueCode`) üst şeritte gösterilir (asla `Exception` / `Error Pause` yok).
4. **Tek Geçişli Direk Birleştirme (`MergePostAtLocalXZ`):**
   - Yalnızca `4` gerçek yapısal noktada direk kaydı açılır ([DOK3 §1.1.B](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)):
     1. Dış köşeler ve `45°` pah uçları (`ExteriorCorner`),
     2. İç duvar `T/L/X` kavşakları (`InteriorIntersection`),
     3. Duvar uzunluğu `> 3.60 m` olduğunda `3.20 m` tam aks noktaları (`BaySubdivision`) ve `> 4.20 m × 4.20 m` geniş salonlarda iç taşıyıcı aks (`InteriorGridSupport`),
     4. Mevcut ızgara direğine denk gelmeyen kapı/pencere kenar söveleri (`OpeningJamb`).
   - **Aynı `(LocalXZ)` konumundaki (`<= 0.25 m`) tüm kat direkleri TEK kesintisiz tam-boy direkte (`MinStory..MaxStory`) birleştirilir.**
   - Hem izometrik makro önizleme hem FPS düğüm üreticisi **birebir aynı `graph.Posts` listesini okur** -> `visiblePosts == fpsPosts` (`6.4 m × 6.4 m` 2 katlı ev: `96` yerine **`12–18` direk**!).
   - **`PostAndFillLogCabinEmitter.EmitSegmentedWallCourse` artık asla yeni direk üretmez!** Tüm duvar bölmeleri `ModularWallBay` (`SpanM <= 3.20 m`) üzerinden zaten iki gerçek direk (`PostIndexA`, `PostIndexB`) arasında tanımlıdır.
5. **Merdiven Kuyusu & Fiziksel Kilit Koruma (`S-08`, `S-09`):**
   - Oda küçültülür veya silinirken `Stairwells` yeni iç hücrelere sığmıyorsa en yakın geçerli `1×2` iç hücre çiftine kaydırılır; yer kalmazsa temizce kaldırılıp HUD bildirimi verilir (`S-08`).
   - Fiziksel olarak inşa edilmiş (`IsBuilt == true`) parçaların kapsadığı hücreler `BuiltLocked` işaretlenir ve silgi tarafından silinemez (`S-09`).

---

## 4. Faz R3 — Tek Kaynaklı Gerçek Marangozluk Çatı & `0.24 m × 0.045 m` Kalas Üreticisi

**Hedef:** Yamuk OBB `StraightSkeletonRoofSolver` ([DOK2 §5.2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)) ile `PostAndFillLogCabinEmitter` içindeki `CanonicalPlankPitchM * 2f` (`0.484 m`) dev kutu bloklarını ([DOK2 §5.1](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)) sökerek; **`[N]` Planı == FPS == `[F2]` == Köy/Kasaba** eşitliğini %100 sağlayan tek kaynaklı `ModularRoofFramingSolver` ve gerçek `0.24 m × 0.045 m` kalas üreticisini kurmak (`AK-01`, `AK-06`, `AK-07`, `AK-13`).

### 4.1. Ortak Kanonik Marangozluk Sabitleri ve Kalas Kırpma Matematiği (`CanonicalCarpentrySpec`)

Yeni dosya: `Assets/_Stratocraft/Core/Construction/CanonicalCarpentrySpec.cs`

[Stage1RigidTimberBridge.cs#L3897-L3898, #L4460-L4620](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L3897-L3898) ve [UnifiedSettlementStructureSpawner.cs#L326-L373, #L1491-L1620](../../Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs#L326-L373) ile birebir aynı değerler tek merkezde toplanır ve her üç sistem de buradan okur:

| Sabit / Fonksiyon | Kanonik Değer | Referans Kaynağı (`DOK1` & `DOK2`) |
| :--- | :---: | :--- |
| `PostDiameterM` | `0.34f` | `DOK1 §1.2`, `PostAndFillLogCabinEmitter.cs#L27` |
| `WallLogDiameterM` | `0.28f` | `DOK1 §1.2`, `PostAndFillLogCabinEmitter.cs#L30` |
| `BeamDiameterM` / `TieBeamDiameterM` | `0.30f` / `0.22f` | `DOK1 §1.2` |
| `RidgeBeamDiameterM` / `RafterDiameterM` | `0.28f` / `0.22f` | `DOK1 §1.2` |
| `PlankWidthM` / `PlankThicknessM` | **`0.24f` / `0.045f`** | `Stage1RigidTimberBridge.cs#L3897-L3898`, `UnifiedSettlementStructureSpawner.cs#L326-L327` |
| `FloorRowPitchM` / `RoofRowPitchM` | **`0.246f`** (`+6 mm` derz) | `Stage1RigidTimberBridge.cs#L4460-L4461`, `UnifiedSettlementStructureSpawner.cs#L1492-L1493` |
| `RoofBaySeamGapM` / `FloorBaySeamGapM` | **`0.008f`** / **`0.006f`** | `UnifiedSettlementStructureSpawner.cs#L348-L373` |
| `RidgeCapWidthM` / `RidgeCapSeamGapM` | **`0.32f`** / **`0.012f`** | `Stage1RigidTimberBridge.cs#L4606-L4620`, `UnifiedSettlementStructureSpawner.cs#L332` |
| `DefaultRoofPitchDeg` / `DefaultRafterBaySpanM` | **`32.0f`** / **`1.60f`** (`<= 1.80f`) | `DOK1 §1.2`, `DOK3 §1.1.D` |
| `ComputeClampedBayPlankInterval(...)` | Ortak saf C# metot | `UnifiedSettlementStructureSpawner.cs#L348-L373` -> çekirdeğe taşınır |

### 4.2. `ModularRoofFramingSolver` Algoritması (`47-Case` + 2-Geçişli Mesafe Alanı)

Yeni dosya: `Assets/_Stratocraft/Core/Construction/ModularRoofFramingSolver.cs` (`0-GC`, ön-tahsisli tamponlar)

```csharp
#nullable enable
namespace Stratocraft.Core.Construction
{
    public enum RoofRafterRole : byte { Common = 0, Hip = 1, Valley = 2, Jack = 3 }

    public struct RoofFacetSpec
    {
        public int FacetId;
        public Vector3 EaveOriginLocal;
        public Vector3 EaveDirLocal;        // Sacak boyunca birim vektor
        public Vector3 UpSlopeDirLocal;     // 32 derece yukari egim birim vektoru
        public Vector3 SlopeNormalLocal;    // Duzlemsel dis normal (%100 sabit!)
        public float EaveLengthM;
        public float SlopeRunM;
        public bool LeftClip45;             // Sol ucta 45 derece vadi/sirt kirpma
        public bool RightClip45;            // Sag ucta 45 derece vadi/sirt kirpma
        public int LinkedRidgeId;
        public int LinkedWallPlateBayId;
    }

    public struct RoofRafterSpec
    {
        public int RafterId;
        public int FacetId;
        public RoofRafterRole Role;
        public Vector3 BottomLocal;
        public Vector3 TopLocal;
        public float DiameterM;
        public int SupportPlateBayId;
        public int SupportRidgeOrDiagId;    // Common -> RidgeId, Jack -> Hip/Valley RafterId
    }

    public struct RoofPlankSpec
    {
        public int PlankId;
        public int FacetId;
        public int RowIndex;
        public Vector3 CenterLocal;
        public Quaternion RotationLocal;
        public float WidthM;                // 0.24m (son sirada remainW <= 0.24m)
        public float ThicknessM;            // 0.045m
        public float LengthM;               // ComputeClampedBayPlankInterval ciktisi
        public int LeftRafterId;            // DAG on-kosul #1
        public int RightRafterId;           // DAG on-kosul #2
        public bool IsTopRowAtRidge;
    }

    public struct RidgeCapSpec
    {
        public int CapId;
        public int RidgeId;
        public Vector3 CenterLocal;
        public Quaternion RotationLocal;
        public float LengthM;               // capSegLen - 0.012f
        public float WidthM;                // 0.32m
        public int LeftTopPlankId;          // DAG on-kosul #1
        public int RightTopPlankId;         // DAG on-kosul #2
    }

    public sealed class ModularRoofFramingSolver
    {
        public void Solve(
            ModularBuildingPlanGraph graph,
            ModularRoofFramingResult outResult);
    }
}
```

#### Adım Adım Çözüm Boru Hattı (Sıfır Bükülme, Sıfır Havada Direk, `0.000 m` Çakışma)

1. **8-Komşu Blob Bitmask (`47-Case`) ve İç/Dış Köşe Sınıflandırması:**
   - En üst katın `OccupiedRoom` matrisi taranır. Her dolu hücre için `8-bit` komşuluk maskesi `[KB, K, KD, D, GD, G, GB, B]` çıkarılır ([DOK3 §3.2](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)).
   - **Dış Köşe:** İki komşu ortogonal kenar boş (`K=0, B=0`) -> `Hip` çatıda `45°` sırt merteği (`HipRafter`), `Gable` çatıda saçak+kalkan birleşimi.
   - **İçbükey Köşe (L/T/U/H/O Birleşimi):** İki komşu ortogonal hücre dolu ama diyagonal boş (`K=1, D=1, KD=0`) -> bu köşeden içeriye tam **`45°`** açıyla yükselen **`ValleyRafter`** (vadi merteği) kesin olarak tanımlanır.
   - **İç Avlu (`O-Plan`, `S-03`):** İç avlu kenarları da geçerli dış saçak kabul edilerek dört kanat boyunca dört vadi + dört mahya halkası oluşturulur; avlunun ortası açık gökyüzü kalır.
   - **Gerçek `45°` Pahlı Köşe (`ChamferExterior45`, `AK-02`):** Pahlı köşe üzerinde düzlemsel `45°` üçgen kırma yüzü ve iki yanına oturan kırma mertekleri üretilir.
2. **2-Geçişli Saçak Mesafe Alanı $d(u, v)$ (`0-GC`, $O(W \cdot H)$):**
   - `Hip` ve `O-Plan`: Tüm dış kenar düğümlerinde $d = 0$, iç düğümlerde 2-geçişli ortogonal Chebyshev mesafesi -> $y_{\text{roof}}(u, v) = y_{\text{eave}} + d(u, v) \cdot \tan(32^\circ)$.
   - `Gable`: Ortogonal hücre birleşimi maksimal dikdörtgen kanatlara (*main wing + L/T/U side wings*) ayrıştırılır; her kanadın uzun ekseni saçak, kısa uçları dikey kalkan duvarıdır. Yan kanat dar ise mahyası ana çatı eğimine tam `45°` *T-Valley* ile saplanır.
   - `Shed`: Tek yönlü yüksek-alçak eğim (`18°` veya `32°` seçilebilir, sıfır mahya).
   - `FlatTerrace`: `0°` döşeme kalaslı teras + çevre korkuluk kütüğü.
3. **Sıfır Havada Kalkan Dikmesi Garantisi (`EG-2` Kök Düzeltmesi):**
   - Her `KingPost` (kalkan babası) **yalnızca gerçek bir `GableEnd` duvar üst başlığı (`WallPlate`) veya `TieBeam` ekseninin orta noktasına** oturtulur (`IsGrounded = false`). Asla OBB `minF/maxF` üzerinden duvar dışındaki boşluğa konmaz!
4. **Gerçek Mertekler & `0.24 m × 0.045 m` Çatı Tahtaları:**
   - Mertekler tam `1.60 m` ızgara aksında (`<= 1.80 m` sınır içi) üretilir; vadi ve sırt hatlarına çarpan kısa mertekler (`JackRafter`) tam kesişim noktasında kırpılır.
   - Her düzlemsel `RoofFacet` üzerinde `slopeRowPitch = 0.246 m` adımıyla aşağıdan mahyaya yürünür (`lastRowWidth = min(0.24f, remainSlope)` — [Stage1RigidTimberBridge.cs#L4500-L4511](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4500-L4511) ile birebir!).
   - Her satır, yalnızca mertek eksenleri ve `45°` vadi/sırt doğrularının kestiği aralıklarda **`CanonicalCarpentrySpec.ComputeClampedBayPlankInterval`** ile `8 mm` derzli (`0.008 m`) kırpılarak tekil `RoofPlankSpec` (`0.24 m × 0.045 m`) olarak yayılır -> **`maxOverlap = 0.000 m`** garantisi!
   - Mahya boyunca iki yamacın tepe sırasını kapatan **`RidgeCapSpec`** (`0.32 m`, `12 mm` derz) ve kalkan duvarlarında mertek altına tam kırpılan üçgen kütükler (`GableTriangleLogs`, `0` çatı taşması) üretilir.
5. **Döşeme Tahtaları & `13-Basamak` Merdiven Kuyusu:**
   - `PostAndFillLogCabinEmitter` içindeki `CanonicalPlankPitchM * 2f` (`0.484 m`) döşeme/çatı döngüleri ([PostAndFillLogCabinEmitter.cs#L808, #L1122, #L1340](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L808)) tamamen kaldırılır.
   - Döşeme kalasları `0.24 m × 0.045 m`, `FloorRowPitchM = 0.246 m`, `FloorBaySeamGapM = 0.006 m` ile üretilir; `Stairwells` alanındaki (`1.60 m × 3.20 m`) kalaslar otomatik oyulur, kuyu çevresine `Trimmer/Header` kirişleri ve `13-basamak` merdiven düğümü eklenir (`AK-09`).
   - `EmitMacroPreviewVolumes` de aynı gerçek `0.24 m` çatı kalaslarını + mertekleri `Graphics.DrawMeshInstanced` küp/silindir matrisleriyle basar -> izometrik önizlemede **tek bir kaba blok kalmaz**!

---

## 5. Faz R4 — Reaktif İnşa Bağımlılık Grafı (`BlueprintDependencyDag`) & `Akış E` Kancalarının Bağlanması

**Hedef:** Katı 4-aşama kilidini ([ParametricArchitect.cs#L431-L453](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L431-L453)) ve tutarsız doğrusal `TryGetNextGuidedBuildStep` ([Stage1TimberBlueprintPlannerController.cs#L1157-L1230](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1157-L1230)) sistemini tamamen söküp; **0-GC CSR Kahn Topolojik Sınır DAG** mimarisini kurmak ve [DOK2 §7](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) içindeki mevcut tüm `Akış E` inşa yardımcılarını eksiksiz bağlamak (`AK-14..AK-18`).

### 5.1. `0-GC` CSR Bağımlılık Grafı Veri Yapısı (`BlueprintDependencyDag`)

Yeni dosya: `Assets/_Stratocraft/Core/Construction/BlueprintDependencyDag.cs` (`Stratocraft.Core.Construction`, `.NET 10` + Unity 6 ortak)

```csharp
#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public enum DagNodeState : byte
    {
        Locked = 0,
        ReadyToDig = 1,
        ReadyToBuild = 2,
        Built = 3
    }

    public enum DagLayer : byte
    {
        L0_FoundationPit = 0,
        L1_Post = 1,
        L2a_WallLog = 2,
        L2b_FloorBeamOrPlate = 3,
        L3_FloorDeckOrStair = 4,
        L4a_RidgeAndRafter = 5,
        L4b_RoofPlank = 6,
        L4c_RidgeCap = 7
    }

    public enum DagRequiredTool : byte
    {
        Shovel = 0,
        TimberLog = 1,
        AxeCarpentry = 2,
        TimberPlank = 3
    }

    public struct BlueprintDagNode
    {
        public int NodeId;
        public int BlueprintNodeIndex;     // -1 ise sanal L0 FoundationPit dugumu
        public uint SpecId;
        public DagLayer Layer;
        public PlanElementKind ElementKind;
        public DagRequiredTool PrimaryTool;
        public DagNodeState State;
        public byte InitialInDegree;
        public byte RemainingInDegree;
        public int PrereqOffset;           // PrerequisiteIds[PrereqOffset .. +PrereqCount]
        public int PrereqCount;
        public int DepOffset;              // DependentIds[DepOffset .. +DepCount]
        public int DepCount;
        public int StoryIndex;
        public int WallBayId;
        public int CourseIndex;
        public Vector3 WorldPosition;
        public float TargetLengthM;
        public float PlannedEmbedDepthM;
        public bool NeedsPostGrooveOrMortise;
        public int UnlockedTick;
    }

    public sealed class BlueprintDependencyDag
    {
        private BlueprintDagNode[] _nodes = new BlueprintDagNode[512];
        private int[] _prerequisiteIds = new int[1024];
        private int[] _dependentIds = new int[1024];
        private int[] _readyList = new int[512];
        private int[] _readyIndexOf = new int[512]; // -1: listede yok

        public int NodeCount { get; private set; }
        public int ReadyCount { get; private set; }
        public int ReadyDigCount { get; private set; }
        public int ReadyBuildCount { get; private set; }
        public int BuiltCount { get; private set; }
        public int TickCounter { get; private set; }

        public ReadOnlySpan<BlueprintDagNode> Nodes => _nodes.AsSpan(0, NodeCount);
        public ReadOnlySpan<int> ReadyList => _readyList.AsSpan(0, ReadyCount);

        /// <summary>
        /// 2-gecisli O(N + E) CSR kurulumu (on-tahsisli tamponlarla 0-GC steady-state).
        /// Tum L0 FoundationPit dugumlerini T0'da ReadyToDig olarak ReadyList'e alir.
        /// </summary>
        public void BuildFromStructuredEmit(
            ReadOnlySpan<StructuredPlanEmit> emits,
            ReadOnlySpan<DagEdgePair> explicitEdges);

        /// <summary>
        /// O(deg(u)) Kahn yayilimi: u Built olur, yalnizca u'nun cocuklarinin RemainingInDegree'si azalir;
        /// 0'a dusenler aninda ReadyToBuild olarak ReadyList'e eklenir (0 B GC).
        /// </summary>
        public bool MarkBuilt(int nodeId);

        /// <summary>
        /// Simetrik geri alma (balta sokumu / fiziksel yikim / cukur dolumu): O(deg(u)).
        /// Built -> Ready, henuz insa edilmemis bagimli Ready cocuklar -> Locked!
        /// </summary>
        public bool MarkUnbuilt(int nodeId);

        /// <summary>
        /// Eldeki alete ve bakis konisine gore en uygun Ready dugumu O(|ReadyList|) / 0-GC secer.
        /// </summary>
        public int SelectBestReadyTarget(
            Vector3 aimOrigin,
            Vector3 aimDir,
            Vector3 hitPoint,
            DagRequiredTool heldTool,
            bool allowNonMatchingFallback,
            float maxDistanceM,
            out bool isToolMatch);
    }
}
```

### 5.2. Katman Katman Kesin Ön-Koşul Kenarları (`L0 -> L4c`)

`PostAndFillLogCabinEmitter` her `StructuredPlanEmit` öğesini yayımlarken kesin üst ebeveyn kimliklerini (`DagEdgePair(parentNodeId, childNodeId)`) doğrudan yazar (yaklaşık uzamsal mesafe tahmini yerine **%100 deterministik yapısal topoloji!**):

| Katman & Düğüm | Ön-Koşul Ebeveynleri (`PrerequisiteIds`) | `inDegree` | `Ready` Durumu & Özel Kural |
| :--- | :--- | :---: | :--- |
| **`L0: FoundationPit[p]`** | Yok (Zemin kökü) | `0` | `T0` anında tümü **`ReadyToDig`**. Gerçek voksel derinliği `IsSoilPitReady >= 0.45 m` olduğunda `Built` olur -> **yalnızca kendi `L1: Post[p]`** düğümünü açar (`AK-14`). |
| **`L1: Post[p]` (Zemin)** | `[FoundationPit[p]]` | `1` | Çukuru kazıldığı saniye **`ReadyToBuild`**. Tek parça tam boy ağaç dikildiyse tüm üst kat direk düğümlerini otomatik `Built` yapar (`DOK1 §3.2`). |
| **`L1: GableKingPost`** | `[Alttaki WallPlate / TieBeam]` | `1` | `IsGrounded = false`; **asla** `FoundationPit` bağlanmaz -> `EG-2` (`1.5 m` havada direğe kazı önerisi) kalıcı olarak imkânsız! |
| **`L2a: WallLog(bay, k=0)`** | `[bay.PostA, bay.PostB]` | `2` | İki uç direk dikilip kilitlendiği saniye (`other posts = 0` olsa bile!) **`ReadyToBuild`** (`AK-15`). |
| **`L2a: WallLog(bay, k>0)`** | `[WallLog(bay, k-1)]` *(lento ise `[JambA, JambB]`)* | `1..2` | Her duvar bölmesi bağımsız `k -> k+1` yükselir (`AK-16`). |
| **`L2b: FloorBeam` / `WallPlate`** | `[EndpointPostA, EndpointPostB]` *(varsa ara direk)* | `2..3` | `WallLog`'a **bağımlı değildir!** İki direk kiriş kotuna ulaştığı an **`ReadyToBuild`** (`AK-15`). |
| **`L3: FloorPlank` (`0.24 m`)** | `[LeftBeamId, RightBeamId]` | `2` | İki taşıyıcı kirişi hazır olan her oda/bölge bağımsız açılır (`AK-16`). |
| **`L3: Staircase13Step`** | `[LowerFloorOrGround, UpperHeaderBeam]` | `1..2` | Dış duvarlar bitmeden merdiven kurulup üst kata çıkılabilir (`DOK1 §3.2`). |
| **`L4a: RidgeBeam`** | `[GableKingPostA, GableKingPostB]` | `2` | Hazır kanadın mahyası bağımsız kurulabilir. |
| **`L4a: Rafter` (Common/Hip/Valley/Jack)** | `[EavePlateId, RidgeOrDiagRafterId]` | `2` | Alt yastık + üst mahya/vadi hazırsa tekil mertek açılır. |
| **`L4b: RoofPlank` (`0.24 m × 0.045 m`)** | `[LeftRafterId, RightRafterId]` | `2` | **Yalnızca 2 komşu mertek** dikildiğinde o açıklıktaki tüm `0.24 m` çatı tahtaları anında **`ReadyToBuild`** (`AK-16`)! |
| **`L4c: RidgeCapBoard`** | `[LeftTopRoofPlankId, RightTopRoofPlankId]` | `2` | İki yamacın tepe sırası çivilenince sırt kapağı açılır. |

### 5.3. Gerçek Voksel Temel Çukuru Kontrolü (`IsSoilPitReady`)

[Stage1InteractivePlayController.cs#L9525-L9557](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9525-L9557) içindeki `2×2` düz tabanlı kazı geometrisiyle birebir uyumlu bir saf yardımcı (`IsSoilPitReady`) yazılır:

```csharp
// Stage1TimberBlueprintPlannerController.cs icinde (0-GC)
public static bool IsSoilPitReady(
    Dictionary<(int, int), uint[]> worldChunks,
    Stage1RigidTimberBridge bridge,
    Vector3 pitWorldBase,
    float minDepthM = 0.45f)
{
    float rimY = Mathf.Max(
        pitWorldBase.y,
        bridge.SampleSurroundingRimSurfaceY(pitWorldBase.x, pitWorldBase.z, pitWorldBase.y + 1.8f));
    int baseWx = Mathf.RoundToInt(pitWorldBase.x - 0.5f);
    int baseWz = Mathf.RoundToInt(pitWorldBase.z - 0.5f);
    int scanTopWy = Mathf.Clamp(Mathf.FloorToInt(rimY) + 1, 2, 250);
    int scanMinWy = Mathf.Max(2, Mathf.FloorToInt(rimY) - 4);

    int qualifiedCells = 0;
    for (int ox = 0; ox <= 1; ox++)
    for (int oz = 0; oz <= 1; oz++)
    {
        int wx = baseWx + ox;
        int wz = baseWz + oz;
        int cx = wx >> 4, cz = wz >> 4;
        if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) continue;
        int col = ((wz - (cz << 4)) << 4) | (wx - (cx << 4));
        float cellFloorY = scanMinWy;
        for (int sy = scanTopWy; sy >= scanMinWy; sy--)
        {
            byte m = VoxelBitUtility.GetMaterialId(vox[(sy << 8) | col]);
            if (m != MaterialIdCatalog.Air &&
                m != MaterialIdCatalog.FiniteWaterSurface &&
                m != MaterialIdCatalog.FiniteLavaSurface)
            {
                cellFloorY = sy + 1.0f; // Katmanin ust yuzeyi
                break;
            }
        }
        if (rimY - cellFloorY >= minDepthM) qualifiedCells++;
    }
    // 2x2 cukurda en az 3 hucre >= 0.45m derinse direk oturma tabani hazirdir
    return qualifiedCells >= 3;
}
```

### 5.4. Mevcut `Akış E` Yardımcı İnşa Mekaniklerinin (`DOK2 §7`) Birebir DAG'a Bağlanması

Hiçbir mevcut dokunsal inşa yardımcısı silinmez; her biri sabit aşama / tek-hedef yerine **`BlueprintDependencyDag.ReadyList`** üzerinde çalışacak şekilde bağlanır (`AK-18`):

| `DOK2 §7` Mevcut Mekanik | Birebir Kaynak Dosya & Sembol | Faz R4 DAG Bağlantı Değişikliği |
| :--- | :--- | :--- |
| **1. Kürekle Otomatik Çukur Kazma** | [Stage1InteractivePlayController.cs#L9501-L9633](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9501-L9633) (`TryExcavateFoundationSoilWithShovel`), [Stage1MatterCrystalAndMiningController.cs#L132-L133](../../Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L132-L133) | `#L9515`'teki `TryFindNearestUnbuiltPost` çağrısı **`TryFindBestReadyDigPit(_miningCtrl.AimHit.point, aimDir, 1.65f, out pitDagId, out bpPostBase, out _)`** ile değiştirilir (yalnızca `ReadyToDig` çukurlarına kilitlenir; zaten kazılmış çukuru tekrar kazmaya çekmez!). `#L9598` (`OnTerrainVoxelChanged`) hemen ardından `_blueprintPlannerCtrl.OnTerrainPitExcavated(bpPostBase, _worldChunks, _rigidTimberBridge)` çağrılır -> `IsSoilPitReady` sağlanırsa `MarkBuilt(pitDagId)` anında **o direği** `ReadyToBuild` yapar! |
| **2. `[E]` Direk Kama & Ankraj Kilitleme** | [Stage1InteractivePlayController.cs#L9390-L9499](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9390-L9499) (`TryBuryOrWedgeOpenPostInteractive`), `#L4189-L4197` | Direk `StaticAnchored` kilitlendiği anda `_blueprintPlannerCtrl.NotifyWorldPieceBuilt(piecePos, BlueprintPieceKind.Post)` tetiklenir -> `O(deg)` DAG yayılımı `WallLog(course=0)` ve `FloorBeam` düğümlerini **aynı karede** yakar. |
| **3. Direk Dikey Kilidi & Otomatik Yönelim** | [Stage1TimberPlacementPreviewController.cs#L2215-L2242](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2215-L2242), `#L2415-L2418`; [Stage1RigidTimberBridge.cs#L709-L760](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L709-L760) (`TryTipInLogIntoHole`) | `_logAutoOrientMode` açıkken `TryFindBestReadyPost(targetPos, 1.45f, ...)` yalnızca **`ReadyToBuild` durumundaki `L1: Post`** düğümlerine (çukuru kazılmış direklere!) dikey kilitlenir; `lockExactXZ: snappedToBlueprintPost` %100 korunur. |
| **4. Yatay/Eğimli Kütük, Kiriş, Mertek & Kapı/Pencere Atlama + `offcut`** | [Stage1TimberPlacementPreviewController.cs#L2204-L2214](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2204-L2214), `#L2245-L2449`, `#L2690-L2801` (`UpdateGuidedTargetAndLogGlow`); [Stage1RigidTimberBridge.cs#L1544-L1585](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L1544-L1585) (`EvaluateSmartHorizontalPlacement`, `TryPlaceSmartHorizontalTimber`) | `UpdateGuidedTargetAndLogGlow` (`#L2690-L2801`) artık `TryGetNextGuidedBuildStep` yerine **`TrySelectBestReadyTarget(camPos, camFwd, aimHit, heldItem)`** çağırır! Oyuncu hangi hazır duvar/kiriş/merteğe bakıyorsa `SavedCarpentryCutLengthM` (`#L2764-L2768`) ve yerdeki kütük parlatması (`TryFindBestFallenLogForTargetLength`, `#L2771-L2796`) **o düğüme** otomatik ayarlanır; `TryFindOpeningCoveringBay`, `GroovedPostInfill`, `SideMortiseMainGirder`, `InclinedRafter`, `GableBevelLog` ve `>= 0.85 m` `offcut` düşürme (`#L2442-L2448`) sıfır kayıpla çalışır. |
| **5. Otomatik Balta 3B Oluk / Zıvana Asistanı & `[K]` Geri Alma** | [Stage1TimberPlacementPreviewController.cs#L2820-L2950](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2820-L2950) (`StepAxeCarpentryModesAndHologram`); [Stage1RigidTimberBridge.cs#L8293-L8589](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8293-L8589) (`TryInspectPostForAutoAxeMode`, `TryUndoAxeCarpentryKeyK`, `TryExecuteAxeCarpentryAction`) | Oyuncu baltayla dikili bir direğe baktığında `TryGetReadyCarpentryHintForPost(postWorldPos)` DAG'daki komşu **`ReadyToBuild` `WallLog` / `FloorBeam`** düğümlerini bildirir -> `TryInspectPostForAutoAxeMode` tam gerekli yükseklikte `VerticalWallGroove` / `SideMortiseAndNotch` / `TopBeamSaddle` rehberini yakar; `pairBothPosts` (`[J]`) ve `[K]` geri alma %100 korunur. |
| **6. Evrensel Kalas Kilidi & Hassas Demir Çivileme** | [Stage1TimberPlacementPreviewController.cs#L864-L1395](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L864-L1395) (`StepUniversalPlankCarpentryPreviewAndFastening`); [Stage1RigidTimberBridge.UniversalPhysics.cs#L851, #L1368-L1620, #L1993](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L851) | Elde `TimberPlank` varken bakılan en yakın **`ReadyToBuild` `FloorPlank` / `RoofPlank` (`0.24 m × 0.045 m`) / `RidgeCapBoard`** yuvasına öncelikli mıknatıslanır; `[Q]` pivot, `0.22 s` basılı tutma kamera kilitli manuel çivi seçimi (`IsLockingCameraForPlankNailMode`), `TryValidateAndProjectNailPointOnPlank`, `FastenerCompatibilityMatrix`, `AttachFlushIronNailVisualOnPiece` ve `DualHandIkSequencer` birebir korunur. |
| **7. Dünya Parçası Senkronu & Yıkım Geri Sarma** | [Stage1TimberBlueprintPlannerController.cs#L2676-L2751](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2676-L2751) (`SyncBuiltNodesFromWorld`), [Stage1RigidTimberBridge.cs#L10503-L10595](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10503-L10595) (`HasStaticPieceMatchingBlueprint`) | `0.35 s` uzlaştırma döngüsü hem `IsSoilPitReady` (`L0`) hem `HasStaticPieceMatchingBlueprint` (`L1..L4c`) denetler; yalnızca durumu değişen düğümlerde `MarkBuilt` / `MarkUnbuilt` çağırır (`O(deg)`, gereksiz tam `ReanalyzeAllPlacedNodes` kaldırılır!). |

---

## 6. Faz R5 — *V Rising* + *The Riftbreaker* İzometrik UX & `0-GC` Çok Katmanlı Hologram

**Hedef:** `[N]` Planlama modunu sezgisel, sürtünmesiz ve okunaklı bir 4-araçlı izometrik mimarlık arayüzüne dönüştürmek; FPS modundaki `994` düğümlük camgöbeği kafes karmaşasını (`EG-1..4`) kaldırıp **`0 B/kare GC` / `<= 6 DrawCalls`** ile `3` net görsel ağırlık + altın çukur halkası çizmek (`AK-03..AK-12`, `AK-17`, `AK-19`).

### 6.1. Sade 4-Araçlı Üst Araç Çubuğu ve *V Rising* / *The Riftbreaker* Akışı

Eski `BlueprintDrawTool` (`8` parçalı menü) ve yamuk şekil butonları (`shape5`, `shape6`, `shapeUz6`, `shape8`) kaldırılır; yerine `0-GC` önbellekli tek bir Türkçe üst şerit konur:

| Araç / Kontrol | Kısayol | Davranış ve *V Rising* / *Riftbreaker* Kuralları |
| :--- | :---: | :--- |
| **`[1] Oda Sürükle`** *(Varsayılan)* | `1` | Yatay çalışma düzlemine (`y = BaseGroundY + ActiveStory * 2.95m`) raycast + `1.60 m` kuantizasyon + `0.25 m` sarsıntı (*jiggle*) histerezisi. Sürüklerken zeminde canlı `6.4m × 4.8m` ölçü şeridi + gerçek direk/mertek/`0.24 m` çatı tahtası önizlemesi. Mevcut odaya bitişik sürüklemede otomatik `L/T/U/H/O` birleşimi (`AK-06`, `AK-07`, `S-01..S-03`). |
| **`[2] Duvar Çiz`** | `2` | `90°` gönye kilitli tıklayarak/sürükleyerek duvar hattı; dış köşede `Shift` ile opsiyonel gerçek `45°` köşe pahı (`TryToggleCornerChamfer45`). Kapalı oda oluşunca döşeme ve çatı otomatik tamamlanır (`AK-08`). |
| **`[3] Açıklık/Kapı`** | `3` | Dış duvarda `Dolu -> Kapı -> 1 Pencere -> 2 Pencere` (2. kat balkonsuzda kapısız — `S-06`); iç bölmede `Kapı -> Geniş Geçit -> Dolu`; çok katlıda iç zemine tıkla `1.60 m × 3.20 m` **`13-Basamak` merdiven** (`R` ile `90°` döndür, `AK-09`). |
| **`[4] Hazır Başlangıç`** | `4` | `Avcı Kulübesi (1-Kat)`, `Aile Evi (2-Kat)`, `L-Konak (2-Kat)`, `T-Atölye (2-Kat)` damgaları — damgalandıktan sonra `[1]..[3]` ile sınırsız özelleştirilir (`AK-11`). |
| **`Silgi`** | `Delete` / `Alt+Sol Tık` / Kısa `Sağ Tık` | Oda, iç bölme, açıklık veya merdiven siler; `BuiltLocked` parçaları korur (`S-09`), eski ortak duvarı dış duvara kapatır (`AK-10`). |
| **`Kat 1..4` + `Kesit: Oto / Tam`** | `PageUp` / `PageDown` | ***V Rising* Otomatik Kat Kesiti (`AK-05`):** `ActiveStory < StoryCount - 1` iken üst katların döşeme, duvar ve çatısı otomatik `%5` silüet / gizli kesit moduna geçer; alt kat iç planlaması %100 engelsizdir. |
| **`Çatı`** | Üst bar seçici | `Beşik (Gable)` / `Kırma (Hip)` / `Tek Eğim (Shed)` / `Teras (FlatTerrace)` — her değişimde `ModularRoofFramingSolver` anlık güncellenir. |
| **`Geri Al / İleri Al`** | `Ctrl+Z` / `Ctrl+Y` | `ModularBuildingPlanGraph` sabit `32` adımlık `0-GC` yığını (`AK-12`). |
| **`[F5] FPS Bakış`** | `F5` / Buton | Plan modundan çıkmadan oyuncuyu göz hizasına indirir; tekrar `F5` aynı kuşbakışı açısına döner (`AK-04`, Faz R1 ile `0` çift tetiklenme). |
| **`İnşaya Başla [N]`** | `N` / Buton | `Validation.IsValidForConfirm == true` ise `BlueprintDependencyDag` inşa edilip FPS'e geçilir; geçersiz zeminde pasif + net Türkçe neden (`S-10`). |

- **Kamera Sağ-Tık Ayrımı (`AK-05`):** `Sağ Tık Basılı` iken işaretçi hareketi `>= 6 px` olursa `ArchitectSiteCameraController` yörünge dönüşü (`Orbit`) başlar; `< 6 px && < 0.20 s` kısa sağ tık aktif çizimi iptal eder veya üzerine gelinen öğeyi siler.
- **`ESC` 3-Aşamalı Kademeli İptal (`AK-12`):** `1) Aktif sürüklemeyi iptal et -> 2) Seçili kenarı temizle -> 3) Planı kaybetmeden FPS'e dön` + `ConsumeKeyDown(KeyCode.Escape)` (aynı karede Pause menüsü açılmaz).

### 6.2. `0-GC` 3-Ağırlıklı Çok Katmanlı Hologram (`<= 6` DrawCall, `AK-17`, `AK-19`)

[Stage1TimberBlueprintPlannerController.cs#L3347-L3399, #L3768-L3794](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L3347-L3399) içindeki `FaintGhost` tüm-düğüm yığılması kaldırılır ve `HologramBucket` şu 4 net görsel katmana yeniden düzenlenir:

| Katman (`DagNodeState` + Alet) | Dolgu Opaklığı (`Fill Alpha`) | Kontur Opaklığı (`Line Alpha`) | Çizim Stratejisi (`0 B GC`) |
| :--- | :---: | :---: | :--- |
| **`Built` (İnşa Edildi)** | `0.00` (Atlanır) | `0.00` (Atlanır) | Hologram çizilmez; yalnızca gerçek 3B oyuklu ahşap ve demir çivi başları görünür. |
| **`Locked` (Gelecek Parçalar)** | **`0.08`** *(Çok soluk buz-mavisi)* | **`0.18`** *(Yalnızca makro dış silüet & ana eksen)* | `994` tel kafesin üst üste yığılmasını önlemek için `Locked` katmanda tekil `0.24 m` kalasların tamamına ağır kutu basmak yerine yalnızca **hafif dış silüet/makro kontur** (`alpha=0.08`) çizilir — evin formu korunur, görüş asla tıkanmaz! |
| **`ReadyToBuild` (Genel Hazır)** | **`0.28`** *(Camgöbeği / Zümrüt)* | **`0.85`** *(Keskin kontur)* | `BlueprintDependencyDag.ReadyList` gezilir; yalnızca `ReadyToBuild` olan `~5..40` somut parça canlı yarı-saydam dolgu + keskin hatla çizilir. |
| **`ReadyToBuild + ToolMatch` (Eldeki Aletle Eşleşen)** | **`0.42 ± 0.08`** *(Altın nabız)* | **`1.00`** *(Parlak altın)* | `heldTool == node.PrimaryTool` (veya Balta eldeyken `NeedsPostGrooveOrMortise`) ise `MaterialPropertyBlock` üzerinden `0-GC` sinüs nabzıyla vurgulanır; nişangâhtaki hedef düğümde `StringBuilder` (`0-GC`) Türkçe ölçü etiketi gösterilir. |
| **`ReadyToDig` (`L0` Temel Çukuru)** | Halka (Dolgusuz) | **`0.95..1.00`** *(Altın/Turuncu)* | Yalnızca `ReadyToDig` çukurları için zemin yüzeyinde çift altın halka (`r = 0.38 m` & `0.50 m`); elde `ToolShovel` varken parlak nabız yapar, çukur `>= 0.45 m` kazılınca kaybolur ve üstündeki `Post` parlar! |

**DrawCall ve Bellek Bütçesi Garantisi (`AK-19`):**
- Mevcut `2` paylaşımlı materyal (`_matTransparentFill` GPU-Instancing açık + `_matWireLine`) ve `2` birim mesh (`_unitBoxMesh`, `_unitOctCylMesh`) korunur -> `matCount == 2`, `nodeGoCount == 0`, `leakedMeshes == 0`.
- Her `Graphics.DrawMeshInstanced` çağrısı önceden tahsisli `Matrix4x4[1023]` + `Vector4[1023]` (`_BaseColor` instanced property array, `MaterialPropertyBlock.SetVectorArray`) kullanır:
  - `1` DrawCall: Tüm silindirler (`Post`, `WallLog`, `Beam`, `Rafter` — `Locked` + `Ready` + `ToolMatch` tek instanced batch'te renk dizisiyle!)
  - `1` DrawCall: Tüm prizmalar/kalaslar (`FloorPlank`, `RoofPlank`, `RidgeCap`, `Stair` — tek instanced batch'te renk dizisiyle!)
  - `1` DrawCall: Dinamik `MeshTopology.Lines` dış kontur + zemin çukur halkaları + 3B tutamaç çizgileri!
  - `1..2` DrawCall: İzometrik 3B köşe/kenar tutamaçları ve aktif sürükleme önizlemesi.
  - **Toplam: `3..5` DrawCall (`<= 6` hedefinin altında), `0 B/kare` GC Alloc!**

---

## 7. Faz R6 — Kontrat Logları, Birim Test Matrisi (`T01..T20`), Gerçek Giriş PlayTesti & Kalite Kapısı

**Hedef:** Tüm yeni bileşenlerin deterministik kontrat logları, `20` otomatik `.NET 10` NUnit birim testi (`T01..T20`), gerçek tuş/fare Unity PlayTesti (`PT_R1..PT_R8`) ve resmi Kalite Kapısı ile doğrulanması (`AK-01..AK-20`).

### 7.1. Kesin Kontrat Log Şemaları (Otomatik Denetim & Telemetri İçin)

Her kritik alt-sistem, tek satırlık makinece ayrıştırılabilir (`0` `Debug.LogError`!) kontrat logu üretir:

1. **Giriş Köprüsü Kontratı (`[INPUT-CONTRACT]`):**
   ```text
   [INPUT-CONTRACT][EDGE] key=N frame=1204 source=LegacyHardware consumed=True plannerOpen=True bounces=0
   [INPUT-CONTRACT][GUI] btn=FpsPreview frame=1240 source=GuiButton simSuppressed=True fpsPreview=True togglesInWindow=1
   ```
2. **Modüler Izgara Plan Kontratı (`[GRID-PLAN-CONTRACT]`):**
   ```text
   [GRID-PLAN-CONTRACT][REBUILD] preset=LManor2Story cells=24 stories=2 posts=16 macroPosts=16 wallBays=22 openings=6 stairwells=1 invalidCells=0 willStand=True collapseCount=0 rebuildMs=3.85 analyzeMs=3.10 gcBytes=0
   ```
3. **Kanonik Çatı & `0.24 m` Kalas Kontratı (`[ROOF-PLANK-CONTRACT]`):**
   ```text
   [ROOF-PLANK-CONTRACT][AUDIT] style=Gable pitchDeg=32.0 facets=4 ridges=2 valleys=1 rafters=22 planks=144 plankW=0.240 plankT=0.045 rowPitch=0.246 bayGap=0.008 ridgeCaps=12 maxOverlapM=0.0000 floatingGablePosts=0 gableClipCount=0
   ```
4. **Reaktif İnşa Bağımlılık Grafı Kontratı (`[DAG-CONTRACT]`):**
   ```text
   [DAG-CONTRACT][EVENT] op=PitDug|PieceBuilt|PieceUnbuilt nodeId=14 layer=L0_FoundationPit unlocked=1 readyDig=15 readyBuild=1 built=1 locked=312 evalMs=0.01 gcBytes=0
   ```

### 7.2. `T01..T20` Birim Test Matrisi (`Tests/StandaloneCoreTests/RealisticPlannerAndDagContractTests.cs`)

Tüm `20` test `NUnit 4` (`[TestFixture]`) ile `Stratocraft.StandaloneCoreTests` altında Unity gerektirmeden `.NET 10` (`TreatWarningsAsErrors=true`) ile koşar:

| Test | Test Metodu Adı | Kapsanan `DOK1` / `DOK2` | Kesin Doğrulama Koşulu (`Assert.That`) |
| :-: | :--- | :--- | :--- |
| **`T01`** | `DualInput_KeyboardN_LegacyAndInputSystem_F_FPlus1_ZeroDoubleToggle` | `AK-03`, `DOK2 §3.2` | Kare `F` Legacy `Down(N)` + `onAfterUpdate` + Kare `F+1` -> toplam `QueryKeyDown == true` sayısı **tam `1`**, `bounces == 0`. |
| **`T02`** | `DualInput_KeyboardF5_And_DualGuiButton_RealMouseDownUp_SingleTriggerOnly` | `AK-04`, `DOK2 §3.3` | `F5` klavye `F/F+1` = `1` geçiş; gerçek fare `MouseDown(F)` + `Repaint(F+1)` + `MouseUp(F+4)` -> `CanTriggerSimulatedGuiHit == false`, toplam buton tetiklemesi **tam `1`**. |
| **`T03`** | `DualInput_SimulatedInputSystemPress_TriggersOnce_AndConsumeBlocksPeers` | `AK-03`, `AK-04`, `AK-12` | Saf `InputSystem` simülasyon basışı (Legacy `false`) tam `1` kare `true` döner; `ConsumeKeyDown` sonrası aynı karede ikinci dinleyici `false` alır. |
| **`T04`** | `ModularGrid_TinyClickIgnored_And_MinRoomClampedTo320x320` | `S-01`, `AK-06` | `< 0.80 m` sürükleme `Cells == 0`; `1.60 m × 1.60 m` ilk oda `3.20 m × 3.20 m` (`2×2` hücre) olarak açılır. |
| **`T05`** | `ModularGrid_AdjacentRoomUnion_L_T_U_H_SharedWallInteriorDoor_StripsWindow` | `S-02`, `S-07`, `AK-07` | Pencereli dış duvara bitişik oda eklendiğinde çift duvar oluşmaz (`0` çakışan bay), ortak kenar `InteriorPartition` olur, dış pencere kaldırılır, eski kapı korunur. |
| **`T06`** | `ModularGrid_EnclosedCourtyard_OPlan_OuterAndInnerRings_OpenCenter` | `S-03`, `AK-02`, `AK-07` | 4 kanatla çevrelenen `O-Plan`da hem dış çevre hem iç avlu kenarları `Exterior`, merkez hücreler boş (`Occupied == false`) ve çatı avluyu kapatmaz. |
| **`T07`** | `ModularGrid_SlopedTerrain_ExtendsDownslopePostsToSolidEmbed_ZeroFloating` | `S-04`, `AK-02`, `AK-13` | `ΔY = 1.8 m` yamaçta `BaseGroundY = max(cornerY)`, alçak köşe direkleri `BaseY <= localGroundY - 0.65m` uzatılır (`0` havada direk). |
| **`T08`** | `ModularGrid_UpperStoryJetty_160mAllowed_Over160mAddsPorchColumns` | `S-05`, `AK-13` | 2. katta `1.60 m` çıkma `SupportedJetty` onaylı; `3.20 m` çıkma altına otomatik `PorchColumn` (veya geçersiz zeminde uyarı) üretir. |
| **`T09`** | `ModularGrid_UpperStoryExteriorOpening_SkipsDoorWithoutBalcony` | `S-06`, `AK-09` | 2. kat balkonsuz dış duvarda `TryCycleWallOpening` `Door` adımını atlar; balkonlu 2. katta `Door` açar. |
| **`T10`** | `ModularGrid_Valid45DegChamferCorner_ProducesPlanarHip_RejectsSkewed` | `AK-02` | Yalnızca uygun dış köşede `45°` pah (`2.2627 m` kenar) düzlemsel çatı verir; içbükey/dar köşede reddedilir (`0` yamuk açı). |
| **`T11`** | `ModularGrid_SinglePassPostEmitter_MacroEqualsFpsPosts_No96PostExplosion` | `AK-01`, `AK-06`, `DOK2 §4.2` | `6.4m × 6.4m` 2 katlı + `LManor2Story` planda `macroPostCount == fpsPostCount`, `Posts.Count` aralığı `[12..24]` (asla `96` değil!). |
| **`T12`** | `ModularGrid_Resize_UniformScale_EraseWing_StairwellRelocate_InvalidTerrain` | `S-08..S-10`, `AK-10`, `AK-11` | `Ctrl` ölçekleme `aspectDiff <= 0.03` & `0` hata; ek oda silinince ortak duvar tekrar `Exterior`; `BuiltLocked` hücre silinmez; merdiven sığmazsa kayar/temizlenir; su hücresi `IsValidForConfirm == false`. |
| **`T13`** | `ModularGrid_UndoRedo_32Steps_ExactRoundTrip_ZeroGc` | `AK-12`, `AK-19` | `32` ardışık işlem + `32` `TryUndo()` + `32` `TryRedo()` başlangıç/bitiş hücre ve açıklık matrisini birebir korur; kararlı durumda `GC.GetAllocatedBytesForCurrentThread() == 0`. |
| **`T14`** | `ModularRoofSolver_GableHipShedFlat_L_T_U_O_ZeroFloatingPosts_45DegValleys` | `AK-01`, `AK-07`, `DOK2 §5.2` | Tüm `4` çatı stili × (`Rect`, `L`, `T`, `U`, `O`): `floatingGablePosts == 0`, tüm yüzler %100 düzlemsel (`maxPlaneDeviation < 1e-4m`), L/T/U/O iç köşelerinde tam `45°` `ValleyRafter`. |
| **`T15`** | `ModularRoofSolver_Individual024x0045Planks_0246Pitch_0008Gap_RidgeCap_ZeroOverlap` | `AK-01`, `AK-06`, `AK-07` | Her çatı/döşeme tahtasında `WidthM <= 0.2401f`, `ThicknessM == 0.045f`, satır adımı `0.246f`, aks derzi `0.008f`, `RidgeCapBoards.Count > 0`, çiftler arası 3B OBB `maxOverlapM == 0.000m`, `gableClipCount == 0`. |
| **`T16`** | `ModularRoofSolver_MatchesCanonicalF2Constants_And_ZeroCollapseInAnalyzer` | `AK-01`, `AK-13` | `CanonicalCarpentrySpec` sabitleri `[F2]`/`Settlement` ile birebir eşit; tüm `4` başlangıç şablonu × `4` çatı × `1..4` kat (`64` kombinasyon) `TimberBlueprintStructuralAnalyzer` içinde `CollapseCount == 0` ve `WillStand == true`. |
| **`T17`** | `BuildDependencyDag_T0AllPitsReady_Dig2Of8Pits_UnlocksOnlyThose2Posts` | `AK-14` | `T0`: tüm `8` `L0: FoundationPit` `ReadyToDig`, tüm `Post/Wall/Beam/Roof` `Locked`. `2` çukur `MarkBuilt` edildiğinde `ReadyDigCount == 6`, `ReadyBuildCount == 2` (yalnızca o 2 direk!). |
| **`T18`** | `BuildDependencyDag_Build2AdjacentPosts_UnlocksWallLogCourse0AndFloorBeam` | `AK-15` | Diğer `6` çukur hiç kazılmamışken komşu `2` direk `MarkBuilt` edildiğinde aralarındaki **`WallLog(course=0)`** VE üst **`FloorBeam`** aynı anda `ReadyToBuild` olur; `course=1` hâlâ `Locked` kalır. |
| **`T19`** | `BuildDependencyDag_KToKPlus1Wall_FloorDeck_2RaftersUnlock024RoofPlanks_AndRollback` | `AK-16`, `AK-18` | `WallLog(k)` -> `WallLog(k+1)`; `2` kiriş -> döşeme tahtaları; **`2` komşu mertek** -> aralarındaki `0.24 m` çatı tahtaları açılır. Mertek `MarkUnbuilt` edildiğinde inşa edilmemiş üst çatı tahtaları anında `Locked` durumuna geri çekilir (`O(deg)`). |
| **`T20`** | `SteadyState_GridRebuild_RoofSolve_Analyzer_DagPropagation_ZeroGcBytes` | `AK-19`, `AK-20` | Isınma (`warmup`) sonrası `100` döngü `RebuildTopology + RoofSolve + StructuralAnalyze + DagMarkBuilt/Unbuilt + SelectBestReadyTarget`: `allocatedBytes == 0`. |

### 7.3. Gerçek Giriş Unity PlayTest Protokolü (`PT_R1 .. PT_R8`) & Kalite Kapısı

Birim testler `100% PASS` verdikten sonra Unity 6 Play Mode'da gerçek tuş/fare + otomasyon doğrulaması sırayla koşulur:

1. **`PT_R1` (Giriş Çift-Tetikleme & Error Pause):** Gerçek klavyeden `5×` `[N]` aç/kapa, `5×` `[F5]` klavye + `5×` UI `[F5]` butonu, sürükleme ortasında `Ctrl` bas/bırak -> `[INPUT-CONTRACT]` `bounces=0`, `0` Console Error, `0` Editor Pause.
2. **`PT_R2` (Modüler Oda & L-Birleşim):** `[1] Oda Sürükle` ile `6.4m × 4.8m` oda çiz, bitişiğine `4.8m × 4.8m` L-kanadı sürükle -> ortak duvar kapılı iç bölme, `0` çift duvar, `posts == macroPosts <= 20`, vadi mertekli + **`0.24 m` gerçek tahtalı** çatı (`maxOverlapM=0.0000`).
3. **`PT_R3` (İç Bölme, Açıklık, `13-Basamak` Merdiven & *V Rising* Kesit):** `Kat 2` aç, `[2] Duvar Çiz` ile iç oda böl, `[3] Açıklık` ile dış kapı/pencere + iç `13-basamak` merdiven koy, `PageDown` ile `1. Kat`'a in -> üst kat otomatik kesitlenir, alt kat engelsiz görünür.
4. **`PT_R4` (`[F5]` FPS Bakış, `Ctrl+Z`, `ESC` & `İnşaya Başla`):** `[F5]` ile planın içinde yürü (merdiven ve çatı tahtalarını yakından doğrula), `[F5]` ile kuşbakışına dön, `Ctrl+Z` / `Ctrl+Y` dene, `İnşaya Başla [N]` tıkla -> FPS'e temiz geçiş (`0` soluk `994`-düğüm çorbası!).
5. **`PT_R5` (`T0` -> 2 Çukur -> 2 Direk -> 1. Sıra Duvar & Kiriş):** FPS'te yalnızca tüm `ReadyToDig` altın çukur halkaları parlar. Kürekle yalnızca `2` komşu çukuru kaz (`>= 0.45 m`) -> diğer çukurlar parlamaya devam ederken **sadece o 2 direk** parlar! `2` direği dikip `[E]` ile kilitle -> **aralarındaki `1. sıra WallLog` ve üst `FloorBeam` anında parlar!**
6. **`PT_R6` (`Akış E` Balta Oluk + `offcut` + Kalas Çivileme):** Baltayla dikili direğe bak -> otomatik 3B dikey oluk rehberi; kütük koy -> sıfır-fire kesim + `offcut` düşüşü; `2` komşu mertek dik -> aralarındaki `0.24 m` çatı tahtaları açılır -> kalas eldeyken altın nabızla parlar ve gerçek demir çivilerle çakılır.
7. **`PT_R7` (Performans & Bellek Bütçesi):** `[PERF-30F]` loglarında `FPS >= 60`, `GC = +0/+0/+0`, `drawCalls <= 6`, `nodeGoCount = 0`, `leakedMeshes = 0`, VRAM `< 16.0 MB`, RAM `< 2.500 MB`.
8. **`PT_R8` (Donmuş Sıvı Koruması & Resmi Kalite Kapısı):**
   ```powershell
   dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj --configuration Release
   git diff -- Assets/_Stratocraft/Voxel/Fluids/
   powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>
   ```
   - `git diff -- Assets/_Stratocraft/Voxel/Fluids/` çıktısı **kesinlikle boş (`0 diff`)** olmalıdır (`AK-20`).

---

## 8. Değişecek / Eklenecek / Emekli Edilecek Dosyalar Tablosu & Risk / Geri Dönüş (Rollback) Planı

### 8.1. Eksiksiz Dosya Envanteri (Yalnızca Göreceli Yollar — `0` Mutlak Yol)

| Durum | Göreceli Dosya Yolu | Faz | Sorumluluk ve Değişiklik Özeti | Derleme Kapsamı |
| :---: | :--- | :-: | :--- | :---: |
| **`[NEW]`** | `Assets/_Stratocraft/Core/Construction/DualInputCoalescerState.cs` | **R1** | Saf C# `0-GC` Legacy/InputSystem kenar birleştirme, `F/F+1` yankı bastırma ve OS-vs-Simüle fare izolasyon durum makinesi. | `.NET 10` + Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/StratocraftDualInput.cs` | **R1** | `InputUpdateType` filtresi, `DualInputCoalescerState` delegasyonu, `ConsumeKeyDown/MouseDown`, `DualGuiButton` gerçek fare çift-tık koruması. | Unity 6 (`#if UNITY_5_3_OR_NEWER`) |
| **`[MOD]`** | `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs` | **R1, R4** | `N` tuşunda `ConsumeKeyDown`; `TryExcavateFoundationSoilWithShovel` (`#L9515, #L9598`) & `TryBuryOrWedgeOpenPostInteractive` (`#L9490`) DAG `ReadyToDig` + `OnTerrainPitExcavated` kancaları. | Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs` | **R1, R5** | `F5` tuşunda `ConsumeKeyDown`; sağ-tık `>= 6 px` sürükle / `< 6 px` iptal eşiği; `6.0 m..48.0 m` zoom sınırı. | Unity 6 |
| **`[NEW]`** | `Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs` | **R2** | `1.60 m / 3.20 m` modüler hücre-kenar plan grafı, `L/T/U/H/O` birleşimi, gerçek `45°` köşe pahı, tek geçişli direk üretici, `32` adımlı `0-GC` Undo/Redo, `S-01..S-10` kuralları. | `.NET 10` + Unity 6 |
| **`[NEW]`** | `Assets/_Stratocraft/Core/Construction/CanonicalCarpentrySpec.cs` | **R3** | Tek kaynaklı `0.24 m × 0.045 m` tahta, `0.246 m` satır adımı, `0.008 m`/`0.006 m` derz, `RidgeCapBoard` sabitleri ve ortak `ComputeClampedBayPlankInterval`. | `.NET 10` + Unity 6 |
| **`[NEW]`** | `Assets/_Stratocraft/Core/Construction/ModularRoofFramingSolver.cs` | **R3** | `47-Case` 8-komşu + 2-geçişli saçak mesafe alanı, düzlemsel `Gable/Hip/Shed/FlatTerrace`, `45°` vadi/sırt mertekleri, mertek-kırpılmış `0.24 m` çatı tahtaları ve `RidgeCapBoard`. | `.NET 10` + Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Core/Construction/IBuildingSchoolPlanEmitter.cs` | **R2, R3, R4** | `StructuredPlanEmit`, `DagEdgePair` ve `EmitModular(ModularBuildingPlanGraph, ...)` sözleşmesi eklenir. | `.NET 10` + Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs` | **R2, R3, R4** | `EmitSegmentedWallCourse` sıra-bazlı direk üretimi ve `CanonicalPlankPitchM * 2f` (`0.484 m`) bloklar sökülür; tek geçişli `graph.Posts` + `ModularRoofFramingSolver` + `0.24 m` döşeme/çatı tahtaları + açık DAG ebeveyn kenarları bağlanır. | `.NET 10` + Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs` | **R3, R4** | `[F2]` `SpawnStagedTwoStoryHouse` sabitleri `CanonicalCarpentrySpec` referansına bağlanır; parça ankraj/sökümünde planlayıcıya olay bildirimi eklenir. | Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs` | **R3** | `ComputeClampedBayPlankInterval` ve kalas/mahya sabitleri `CanonicalCarpentrySpec` üzerinden tek kaynak olarak çağrılır (sıfır görsel değişiklik, `%100` eşitlik). | `.NET 10` + Unity 6 |
| **`[NEW]`** | `Assets/_Stratocraft/Core/Construction/BlueprintDependencyDag.cs` | **R4** | `0-GC` CSR Kahn Topolojik Sınır grafı (`Locked/ReadyToDig/ReadyToBuild/Built`), `MarkBuilt`/`MarkUnbuilt` (`O(deg)`), alet-duyarlı `SelectBestReadyTarget`. | `.NET 10` + Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs` | **R4, R5** | `IsSoilPitReady`, `BlueprintDependencyDag` sahipliği, `TryFindBestReadyDigPit`, `TrySelectBestReadyTarget`, `TryGetReadyCarpentryHintForPost`, `3`-ağırlıklı `<= 6` DrawCall `0-GC` instanced hologram + altın çukur halkaları. | Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs` | **R1, R5** | `#L840` `Debug.LogError` silinir; 4-araçlı *V Rising* / *Riftbreaker* üst barı, *V Rising* otomatik kat kesiti, ızgara sürükleme ve `ESC` kademeli iptali uygulanır. | Unity 6 |
| **`[MOD]`** | `Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs` | **R4** | `UpdateGuidedTargetAndLogGlow`, `_logAutoOrientMode`, `StepAxeCarpentryModesAndHologram` ve `StepUniversalPlankCarpentryPreviewAndFastening` kancaları DAG `ReadyList` hedef seçicisine bağlanır (`Akış E` %100 korunur). | Unity 6 |
| **`[DEPRECATED]`** | `Assets/_Stratocraft/Core/Construction/StraightSkeletonRoofSolver.cs` | **R3** | Aktif planlayıcı boru hattından çıkarılır; eski harici testler göçürülene kadar `[Obsolete]` işaretlenir (Faz R6 sonunda temizlenebilir). | `.NET 10` + Unity 6 |
| **`[DEPRECATED]`** | `Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs` | **R2** | Yeni `[N]` planlayıcısında yerini `ModularBuildingPlanGraph` alır; eski kayıt/test geriye dönük uyumluluğu için yalnızca salt-okunur geçiş köprüsü bırakılır. | `.NET 10` + Unity 6 |
| **`[NEW]`** | `Tests/StandaloneCoreTests/RealisticPlannerAndDagContractTests.cs` | **R6** | `T01..T20` birim test matrisi (`DualInput`, `ModularGrid`, `ModularRoof`, `BlueprintDependencyDag`, `0-GC`). | `.NET 10` Test |
| **`[MOD]`** | `Tests/StandaloneCoreTests/ParametricPlannerContractTests.cs` | **R6** | Emekli edilen `Pentagon5/Hexagon6/ElongatedHexagon6` test vakaları `StarterPresetKind` + `45°` pah kontratlarıyla güncellenir. | `.NET 10` Test |
| **`[FROZEN]`** | `Assets/_Stratocraft/Voxel/Fluids/` (`FluidSurfaceSkirtMesher.cs`, `FluidCellularAutomataJob.cs`, `StratocraftFluidSurface.shader`, `FluidSimulationSystem.cs`) | **TÜMÜ** | **KESİNLİKLE DOKUNULMAZ (`git diff == 0`, `AK-20`)!** | Dondurulmuş |

### 8.2. Risk Analizi ve Geri Dönüş (Rollback) Planı

| # | Teknik Risk | Olasılık / Etki | Önleyici Mimari Tedbir | Geri Dönüş (Rollback) Stratejisi |
| :-: | :--- | :---: | :--- | :--- |
| **R-1** | **Eski MCP / Otomasyon Simüle Girişlerinin `DualInput` Bastırmasına Takılması** | Orta / Yüksek | `DualInputCoalescerState` yalnızca Legacy `GetKeyDown`/`GetKey`/`GetMouseButton` gerçekten `true` olduğunda bastırma uygular; `T03` simülasyon testi her derlemede doğrulanır. | `StratocraftDualInput.cs` ve `DualInputCoalescerState.cs` tek bir atomik **Faz R1 commit**'inde izole tutulur; tek `git revert` ile geri alınabilir. |
| **R-2** | **Surface Nets Voksellerinde Çukur Derinliği Toleransı (`IsSoilPitReady`)** | Orta / Orta | [Stage1InteractivePlayController.cs#L9525-L9593](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9525-L9593) zaten `2×2` voksel (`1.0 m` derinlik/tık) kazdığı için `minDepthM = 0.45f` ve `>= 3/4` hücre eşiği eğimli arazide bile ilk kürek darbesiyle güvenilir tetiklenir. | Eşik (`0.45f` / `3` hücre) tek sabit olarak `Stage1TimberBlueprintPlannerController` içinde tanımlıdır; sahada ayarlanabilir. |
| **R-3** | **İçbükey `L/T/U/O` Çatı Kesişimlerinde Vadi Tahtası Kırpma Çakışması** | Orta / Yüksek | Tüm kanatlar `1.60 m` ortogonal ızgara + eşit `32°` eğime kilitlendiğinden her vadi hattı analitik `x ± z = c` (`45°`) doğrusudur; `T14` ve `T15` 3B OBB çift-taramayla `maxOverlapM == 0.000m` şartını kilitler. | `ModularRoofFramingSolver` saf C# izole sınıftır; `[F2]` ve Köy/Kasaba yalnızca ortak sabitleri paylaştığından mevcut yerleşim çatıları hiçbir fazda kırılmaz. |
| **R-4** | **`ParametricPlannerContractTests.cs` Eski `5-Gen / 6-Gen` Testlerinin Kırılması** | Kesin / Düşük | `HousePlanGraph` ve `StraightSkeletonRoofSolver` Faz R2–R5 boyunca `[Obsolete]` olarak korunur; mevcut test paketi her ara fazda yeşil kalır; Faz R6'da testler yeni `StarterPresetKind` kontratına temizce geçirilir. | Faz R2–R5 arası `dotnet test` sürekli sıfır regresyonla çalışır. |
| **R-5** | **Hologramda `150+` Tekil `0.24 m` Çatı Tahtasının DrawCall veya GC Şişirmesi** | Düşük / Orta | Tüm kalaslar `Locked/Ready/ToolMatch` durumlarına göre tek `Graphics.DrawMeshInstanced` prizma batch'inde `MaterialPropertyBlock.SetVectorArray("_BaseColor")` ile çizilir (`<= 6` DrawCall); `T20` `0 B` GC kapısı zorunludur. | `Locked` durumundaki çatı tahtaları için makro düzlem konturu modu (`RenderLockedRoofAsOutlineOnly = true`) varsayılan açıktır; yalnızca `Ready` ve `ToolMatch` tahtaları tekil `0.24 m` hacimle çizilir. |
| **R-6** | **Atomik Faz İş Akışı & Donmuş Dosya İhlali** | Düşük / Kritik | Her faz (`R1..R6`) ayrı commit olarak ilerler; her faz sonunda `dotnet test` + `git diff -- Assets/_Stratocraft/Voxel/Fluids/` kapısı çalıştırılır. | Herhangi bir fazda beklenmeyen regresyon çıkarsa yalnızca o fazın atomik commit'i geri alınır; önceki fazların kazanımları (özellikle R1 giriş düzeltmesi) korunur. |
