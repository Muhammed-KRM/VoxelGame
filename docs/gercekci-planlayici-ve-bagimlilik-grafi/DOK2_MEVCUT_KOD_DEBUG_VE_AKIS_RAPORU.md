[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | **DOK2: Mevcut Kod Debug ve Akış Raporu** | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

# DOK2: Mevcut Kod Debug ve Akış Raporu (Su Anki Sistem Nasil Calisiyor?)

> **Denetim Kapsami:** Bu rapor, 14.12.2026 tarihli canli Unity 6 (`6000.6.7f1 <DX12>`) oturumundan alinan **5 kullanici ekran goruntusu**, `Logs/Editor.log` (`25.593` satir) ve **15 kaynak/yapilandirma dosyasi** satir-satir incelenerek hazirlanmistir. Hicbir kaynak dosya degistirilmemistir; her dosya baglantisi, satir araligi, degisken adi ve log kaydi birebir dogrulanmistir.

---

## 1. 5 Kullanici Ekran Goruntusunun Adli Gorsel Denetimi

Kullanicinin gercek klavye/fare ile gerceklestirdigi oturumda yakalanan 5 ekran goruntusu, mevcut `[N]` Mimar Planlayici ve FPS insa rehberindeki gorsel/islevsel hatalari dogrudan belgelemektedir:

| # | Oturum Saati & Gorunum | Ekranda Gorunen Birebir HUD / Konsol Metni | Tespit Edilen Somut Gorsel & Davranissal Kusurlar |
|---|---|---|---|
| **EG-1** | `13:23` — Game View, Play Mode (FPS yerden bakis) | Konsol: `[PLANNER-CONTRACT][UI] ConfirmStartBuild clicked -> Drawing=False nodes=994`<br>Ust serit: `SIRADAKİ ADIM: Parlayan noktaya 6,4m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!`<br>Sag panel: `PLAN SAĞLAM (%88)` / `Yapı dengeli ve ayakta kalır. \| Şömine Hazır` / `İnşa: 0/994 \| Direk:96 Duvar:403 Kiriş:108 Döş:163 Çatı:224`<br>Katman dugmeleri: `Oto(A1)`, `1:Direk`, `2:Duvar`, `3:Döş`, `4:Çatı`, `Tümü` | 1. **`994` dugumun tamami ayni anda ciziliyor:** `Oto(A1)` aktif olmasina ragmen duvar, kiris, doseme ve catinin tamami `FaintGhost` (yari-saydam camgobegi kutu + tel kafes) olarak ekrana yigildigi icin oyuncunun onunde okunmaz bir mavi/yesil tel kafes ormani olusuyor.<br>2. **Anormal direk sayisi (`Direk:96`):** Normal 2 katli bir ev icin 10–18 direk gerekirken 96 adet direk yan yana dizilmis durumda (`6,4m` = `2 × 2,95m + 0,50m` gomulme). |
| **EG-2** | `13:23` — Game View, Yaratici Ucus (egik ustten bakis) | Konsol: `[PERF-30F #897] FPS=37,3 avg=28,83ms max=114,85ms \| GC=+0/+0/+0 heap=388,5MB \| chunks=399`<br>Ust serit: `SIRADAKİ ADIM: Parlayan noktaya 1,5m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!`<br>Sag panel: `İnşa: 0/994 \| Direk:96 Duvar:403 Kiriş:108 Döş:163 Çatı:224` | 1. **Disarida kopuk direk hologrami:** Sol taraftaki yesil cimen uzerinde ana yamuk yapi ayak izinden tamamen kopmus, tek basina dikilen uzun bir direk hologrami gorunuyor.<br>2. **Havadaki `1,5m` kalkan/cati dikmesine zemin kazisi onerisi:** Ust rehber `1,5m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!` uyarisi veriyor; oysa `1,5m` boyundaki dikme zemin diregi degil, `eaveY` ustundeki cati/kalkan dikmesidir ve altinda toprak bile yoktur (on planda sari parlayan kisa kutu). |
| **EG-3** | `13:26` — Game View, Yaratici Ucus (kose yan bakis) | Ust serit: `SIRADAKİ ADIM: Parlayan noktaya 3,1m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!`<br>Sag panel: `PLAN SAĞLAM (%88)` / `İnşa: 0/994 \| Direk:96 Duvar:403 Kiriş:108 Döş:163 Çatı:224` | 1. **Yamuk (trapez) duvar ayak izi:** Serbest plan ciziminde ortogonallik/kose kisiti olmadigi icin dis duvarlar egri acilarla daraliyor.<br>2. **Duvarla ortusmeyen kaba cati kutulari:** Cati yuzeyi gercek `0.24m` kalaslardan degil, yamuk duvar kenarlarindan disari tasan ve kademeli merdiven gibi duran genis camgobegi bloklardan olusuyor. |
| **EG-4** | `13:26` — Game View, Yaratici Ucus (yuksek kusbakişi) | Konsol: `[PERF-30F #908] FPS=31,1 avg=32,20ms max=159,21ms \| GC=+0/+0/+0 heap=385,2MB \| chunks=400`<br>Ust serit: `SIRADAKİ ADIM: Parlayan noktaya 3,1m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!` | 1. **OBB dikdortgen cati tasmasi:** Alttaki ayak izi altta genis, ustte dar bir yamuk (trapez) olmasina karsin; ustteki besik cati OBB (`minF..maxF`, `midR`) sinirina gore dikdortgen eksenli uretildigi icin daralan ust duvarlarin sagindan ve solundan iki kanat gibi bosluga tasiyor.<br>2. **Ic mekan gorunurlugu sifir:** 96 direk + 403 duvar + 108 kiris + 163 doseme + 224 cati blogu ust uste binerek tek parca camgobegi bir kafes olusturuyor. |
| **EG-5** | `13:27` — Unity Editor **Scene View** (Play + Pause aktif) | Ust arac cubugu: **Play (`>`) ve Pause (`\|\|`) dugmeleri ayni anda mavi/aktif!**<br>Konsol son satir: `[PLANNER-UI-RECTS] screen=1178x614 mode=QuickHouse closed=True freeBtn=(342,584) quickBtn=(474,584) fpsBtn=(608,584) clearBtn=(715,584) confirmBtn=(833,584) shape4=(412,546) shape5=(482,546) shape6=(552,546) shapeUz6=(622,546) shape8=(692,546) shapeL=(762,546) story1=(233,510) story2` | 1. **Error Pause ile oyunun donmasi:** `Ctrl+Surukle` orantili olcekleme sirasinda uretim kodunun `Debug.LogError` (`CtrlDragUniformScale aspect ratio drift diff=0,1775 (>0.03)`) cagirmasi, Unity Editor'un Error Pause ozelligini tetikleyerek Play Mode'u tam bu karede dondurmustur.<br>2. **Alt kenardaki koy evleriyle kontrast:** Scene View'un alt kenarinda gorunen koy/kasaba binalarindaki gercek `0.24m` kalasli, temiz derzli catilar ile planlayicinin bozuk cati bloklari arasindaki fark acikca gorulmektedir. |

---

## 2. `Logs/Editor.log` Adli Denetimi

`Logs/Editor.log` dosyasinin (`2.687.982` bayt, `25.593` satir) tam kronolojik taramasinda **5 kritik olay zinciri** birebir satir numaralariyla dogrulanmistir:

### 2.1. `CtrlDragUniformScale` `Debug.LogError`, Asimetrik Koordinatlar ve Unity Editor Pause / `RenderChainCommand` Izi

Oturumun son karesinde (`Editor.log` satirlari `25370–25580`) kullanici `[2] Hızlı Ev` -> `4-Gen` (`Rectangle4`) yerlestirip kose/duvar suruklerken su olay zinciri yasanmistir:

1. **Yerlestirme ani (`Editor.log:25370, 25386`):**
   ```text
   25370: [PLANNER-CONTRACT][REBUILD] preset=Rectangle4 freePoly=False stories=2 roof=Gable nodes=593 macroVols=78 visiblePosts=18 visibleWalls=56 visibleRoofs=3 willStand=True collapseCount=0 nodeGoCount=0 leakedMeshes=0 matCount=2 drawCalls=1 rebuildMs=11,40 analyzeMs=10,89
   25386: [PLANNER-HANDLE-RECTS] screen=1178x614 stampPt=(589,307) v0=(379,360) v1=(559,360) v2=(566,477) v3=(428,477) edge0=(469,360) edge1=(563,427) edge2=(497,477) edge3=(407,427)
   ```
   - Surukleme oncesi ekran ust kenar genisligi `v1.x - v0.x = 559 - 379 = 180 px`, alt kenar genisligi `v2.x - v3.x = 566 - 428 = 138 px` (perspektif orani `180 / 138 = 1.304`).

2. **Surukleme bitis karesinde `Debug.LogError` (`Editor.log:25479–25505`):**
   ```text
   25479: [PLANNER-CONTRACT][SCALE] CtrlDragUniformScale start=(9,64x8,70) end=(12,29x12,63) ratioX=1,274 ratioZ=1,452 diff=0,1775 pass=False
   ...
   25493: [PLANNER-CONTRACT][FAIL] CtrlDragUniformScale aspect ratio drift diff=0,1775 (>0.03)
   25499: UnityEngine.Debug:LogError (object)
   25500: Stratocraft.Character.Stage1TimberBlueprintPlannerController:StepParametricArchitectInput (...) (at Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:840)
   25501: Stratocraft.Character.Stage1TimberBlueprintPlannerController:Step (...) (at Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs:448)
   25502: Stratocraft.Character.Stage1InteractivePlayController:StepMovementAndOxygen (single) (at Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:4073)
   25503: Stratocraft.Character.Stage1InteractivePlayController:Update () (at Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs:2043)
   ```
   - Baslangic dunya AABB olcusu `9,64m × 8,70m`, bitis olcusu `12,29m × 12,63m`; `ratioX = 1,274` iken `ratioZ = 1,452` olmus ve `|ratioX - ratioZ| = 0,1775 > 0,03` sapmasi uzerine `Debug.LogError` firlatilmistir.

3. **Ayni karenin `Update -> LateUpdate -> OnGUI` kapanisi ve asimetrik `v0..v3` koordinatlari (`Editor.log:25507–25575`):**
   ```text
   25507: [PLANNER-CONTRACT][REBUILD] preset=Rectangle4 freePoly=False stories=2 roof=Gable nodes=873 macroVols=82 visiblePosts=22 visibleWalls=56 visibleRoofs=3 willStand=True collapseCount=0 nodeGoCount=0 leakedMeshes=0 matCount=2 drawCalls=6 rebuildMs=20,90 analyzeMs=20,22
   ...
   25523: [PLANNER-HANDLE-RECTS] screen=1178x614 stampPt=(589,307) v0=(332,314) v1=(625,316) v2=(584,477) v3=(409,477) edge0=(478,315) edge1=(601,411) edge2=(496,477) edge3=(377,410)
   ...
   25536: [PLANNER-UI-RECTS] screen=1178x614 mode=QuickHouse closed=True freeBtn=(342,584) quickBtn=(474,584) fpsBtn=(608,584) clearBtn=(715,584) confirmBtn=(833,584) shape4=(412,546) shape5=(482,546) shape6=(552,546) shapeUz6=(622,546) shape8=(692,546) shapeL=(762,546) story1=(233,510) story2=(263,510) ...
   ...
   25543: Stratocraft.Character.Stage1TimberBlueprintPlannerController:DrawParametricArchitectHud (...) (at Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:1500)
   ...
   25563: UnityEngine.UIElements.UIR.RenderChainCommand:ExecuteNonDrawMesh (UnityEngine.UIElements.UIR.DrawParams,System.Exception&)
   25564: UnityEngine.UIElements.UIR.UIRenderDevice:EvaluateChain (...)
   ```
   - **Asimetrik yamulma kaniti:** Surukleme sonrasi `v0=(332,314)` ve `v1=(625,316)` arasi `293 px` genislerken alt kenar `v2=(584,477)` ve `v3=(409,477)` arasi yalnizca `175 px` kalmistir (`293 / 175 = 1.674` — onceki `1.304` perspektif oranindan cok uzak; ust iki kose yamuk sekilde disari acilmistir!).
   - **`RenderChainCommand:ExecuteNonDrawMesh` ve Unity Editor Pause aciklamasi:** Logdaki `RenderChainCommand:ExecuteNonDrawMesh` satirlari (`25563–25564`) bir `Exception` degildir; Unity 6'da `GameView:OnGUI()`'nin UIElements `IMGUIContainer:DoIMGUIRepaint()` icinden cagirildigi normal cagri yiginidir. Unity'de **Console -> Error Pause** etkin oldugunda, `Update()` icinde `ParametricArchitect.cs:840`'ta cagirilan `Debug.LogError` o karenin kalan `Update` (`25507`), `LateUpdate` (`25523`) ve `OnGUI` (`25536`) adimlarini tamamladiktan sonra Editor'u **Pause** durumuna alir. Bu nedenle `25536`'daki `[PLANNER-UI-RECTS]` satiri **EG-5** konsol alt cubugundaki birebir son log olarak kalmis, `25576` sonrasinda tek bir oyun karesi dahi ilerlememistir (`Asset Pipeline Refresh` ve `Scanning for USB devices` disinda cikti yoktur).

### 2.2. Gercek Klavye `[N]` Ardarda 10+ Kez `Exit -> Enter` Cift-Tetikleme Kayitlari

`Editor.log` icinde kullanicinin `[N]` tusuna basarak planlayicidan cikmaya calistigi her seferde planlayicinin o karede kapanip **bir sonraki `Update()` karesinde aninda geri acildigi** birebir gorulmektedir:
- **Bos planda (`Nodes=0`) 3 kez arka arkaya:** `18784/18799` (`Exit`) -> `18812/18826` (`Enter`); `18892/18907` (`Exit`) -> `18920/18934` (`Enter`); `19017` (`Exit`) -> `19044` (`Enter`).
- **Dolu planda (`Nodes=862`) 7 kez arka arkaya:** `19532 -> 19559`, `19640 -> 19667`, `19748 -> 19775`, `19856 -> 19883`, `19964 -> 19991`, `20072 -> 20099`, `20180 -> 20207`.
- **Tekrar bos planda (`Nodes=0`):** `23792/23807` (`Exit`) -> `23820/23834` (`Enter`).
- Her `Exit` ile `Enter` arasinda **sifir `LateUpdate`/`OnGUI` plan logu** vardir; cagri yigini ikisinde de `Stage1InteractivePlayController:Update():2043 -> StepMovementAndOxygen:4041 -> ToggleIsometricPlannerMode` seklindedir.

### 2.3. Hem `[F5]` Butonu Hem Gercek Klavye `F5` Cift-Tetikleme Kayitlari

`Editor.log` icinde **iki farkli mekanizmayla** `F5`'in aninda geri dondugu kanitlanmistir:
1. **UI `[F5] FPS Bakış` butonuna gercek fare tiklamasi (`Editor.log:24347–24470` ve `24589–24670`):**
   - `24347`: `ToggleFpsPreview` -> `Fps=True` (`DrawParametricArchitectHud:1220`) + `24388`: `FpsPreviewButton clicked -> IsFpsPreview=True`
   - `24428`: Ayni `DrawParametricArchitectHud:1220` uzerinden **hic `Update` girmeden hemen pesinden** `ToggleFpsPreview` -> `Fps=False` + `24469`: `FpsPreviewButton clicked -> IsFpsPreview=False`!
   - Ayni olay `24589 -> 24670`'te birebir tekrarlanmistir.
2. **Gercek klavyeden `F5` tusu basimi (`Editor.log:24831–24897`):**
   - `24831`: `ToggleFpsPreview` -> `Fps=True` (`ArchitectSiteCameraController:StepInput:98 <- Stage1InteractivePlayController:StepMovementAndOxygen:4062`)
   - `24845`: Yalnizca **tek 1 kare** `OnGUI` (`[PLANNER-UI-RECTS]`) cizilir.
   - `24885`: Bir sonraki `Update()` karesinde ayni `ArchitectSiteCameraController:StepInput:98` uzerinden `ToggleFpsPreview` -> `Fps=False`!

### 2.4. `nodes=994` (`EG-1..EG-4`) Oturumu ve Makro (`26` Direk) -> FPS (`96` Direk) Ucurumu

`Editor.log` satirlari `20996–23236`, ekran goruntulerindeki `0/994` planinin tam kaynak profilini verir:
- `20996`: `[PLANNER-HANDLE-RECTS] ... v0=(834,283) v1=(743,445) v2=(462,461) v3=(481,274)` — 4 koseli yamuk `FreePolygon` (`n == 4`).
- `21009`: `[PLANNER-CONTRACT][UI] InteriorLayout layout=LHallAndBedrooms`
- `21049`: `[PLANNER-CONTRACT][REBUILD] preset=FreePolygon freePoly=True stories=2 roof=Gable nodes=994 macroVols=94 visiblePosts=26 visibleWalls=62 visibleRoofs=3 willStand=True collapseCount=0 ... rebuildMs=26,09 analyzeMs=25,40`
- `23236`: `[PLANNER-CONTRACT][UI] ConfirmStartBuild clicked -> Drawing=False nodes=994`
- **Kritik tutarsizlik:** Izometrik modda `EmitMacroPreviewVolumes` yalnizca `26` direk (`visiblePosts=26`) gosterirken, `İnşaya Başla` tiklanip FPS moduna gecildiginde `Emit()` uretimi olan **`96` direk** (`+70` gizli ek direk!) ve **`994` parca** aniden ekrana dokulmektedir.
- Not: `Editor.log:3541` ve `15947`'deki `Command 'asset find' failed` kayitlari Unity CLI/MCP editör komut kuyrugunun oyun disi loglaridir; `5662–6067` ve `8928`'deki `CantileverOverturn` uyarilari ise onceki serbest duvar denemelerindeki yapisal analiz uyarilaridir.

---

## 3. Akis A: Gercek Klavye `N`, `F5` ve `DualGuiButton` Cift-Tetikleme / Titreme Adli Izi

### 3.1. Temel Yapilandirma ve Degisken Durumu

- Unity girdi arka ucu [ProjectSettings.asset](../../ProjectSettings/ProjectSettings.asset#L690) satirinda **`activeInputHandler: 2` (`Both`)** olarak yapilandirilmistir. Yani gercek bir klavye/fare basiminda **hem** Legacy `UnityEngine.Input` **hem de** `Unity.InputSystem` (`Keyboard.current` / `Mouse.current`) ayni donanim olayini alir.
- Tum karakter/planlayici siniflari `using Input = Stratocraft.Character.StratocraftDualInput;` takma adini kullanir ([ArchitectSiteCameraController.cs](../../Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs#L4), [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L16)).
- [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L20-L60) su statik durum dizilerini tutar:
  - `_promotedUnityFrame` (`int`, baslangic `-1`)
  - `_pendingKeyDown[512]` / `_activeKeyDownFrame[512]`
  - `_pendingMouseDown[3]` / `_activeMouseDownFrame[3]`
  - `_lastGuiButtonConsumedFrame` (`int`, baslangic `-1`)

### 3.2. Kök Neden 1: Klavye `N` ve `F5` Cift-Tetiklemesi (`Kare F` -> `Kare F+1`)

```mermaid
sequenceDiagram
    participant HW as Gercek Klavye (N veya F5)
    participant Leg as Legacy UnityEngine.Input
    participant IS as Unity.InputSystem (onAfterUpdate)
    participant Dual as StratocraftDualInput
    participant Play as Stage1InteractivePlayController / ArchitectCam

    Note over Dual: Kare F baslar (Time.frameCount = F)
    HW->>Leg: WM_KEYDOWN (Kare F)
    Play->>Dual: Update() ilk erisim -> PromotePendingForFrame()
    Note over Dual: _promotedUnityFrame = F (satir 134)
    Play->>Dual: GetKeyDown(KeyCode.N / F5) (satir 246)
    Dual->>Leg: UnityEngine.Input.GetKeyDown(key) -> TRUE (satir 249)
    Note over Dual: _pendingKeyDown temizlenmez, legacy dedup kaydi yok!
    Dual-->>Play: TRUE dondurur -> Planner AC/KAPA veya F5 Toggle (Kare F)
    HW->>IS: InputSystem.onAfterUpdate (Fixed/BeforeRender/Dynamic)
    IS->>Dual: OnInputSystemAfterUpdate() (satir 76-90)
    Note over Dual: ctrl.wasPressedThisFrame == true -> _pendingKeyDown[idx] = true (satir 87)!
    Note over Dual: Kare F icinde _promotedUnityFrame == F oldugundan terfi CALISMAZ!

    Note over Dual: Kare F+1 baslar (Time.frameCount = F+1)
    Play->>Dual: Update() ilk erisim -> PromotePendingForFrame() (satir 129)
    Note over Dual: _promotedUnityFrame = F+1, _pendingKeyDown[idx] = false
    Note over Dual: _activeKeyDownFrame[idx] = F+1 (satir 139-142)!
    Play->>Dual: GetKeyDown(KeyCode.N / F5) (satir 246)
    Dual->>Leg: UnityEngine.Input.GetKeyDown(key) -> FALSE
    Note over Dual: _activeKeyDownFrame[idx] == F+1 -> TRUE (satir 251)!
    Dual-->>Play: TRUE A SECOND TIME -> Planner GERI KAPANIR / F5 GERI DONER!
```

**Adim Adim Kod Kaniti:**

1. **`OnInputSystemAfterUpdate()` filtre eksigi ([StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L76-L90)):**
   - `InputSystem.onAfterUpdate += OnInputSystemAfterUpdate;` (`#L73`) herhangi bir `InputUpdateType` filtresi olmadan **her** InputSystem guncellemesinde (`Dynamic`, `Fixed`, `BeforeRender`, `Editor`) calisir.
   - Satir `#L87`: `if (ctrl.wasPressedThisFrame) _pendingKeyDown[idx] = true;` — key daha once Legacy `UnityEngine.Input` tarafindan o karede zaten okunmus olsa bile `_pendingKeyDown[idx]` bayragini tekrar `true` yapar.
2. **`PromotePendingForFrame()` kare-basina tek-seferlik kilit ([StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L129-L149)):**
   - Kare `F`'de `Update()` basinda [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L2019) `HandleCameraModeAndPersistenceHotkeys()` ilk `Input.GetKeyDown` cagrisini yaptigi anda `PromotePendingForFrame()` calisir ve `_promotedUnityFrame = F` olarak kilitlenir (`#L133-L134`).
   - Ayni kare `F` icinde `_promotedUnityFrame == F` oldugu icin, o andan sonra `OnInputSystemAfterUpdate()` tarafindan `_pendingKeyDown[idx] = true` yazilirsa bu bayrak **Kare `F`'de tuketilmez ve Kare `F+1`'e sarkar!**
3. **`GetKeyDown()`'da Legacy-InputSystem cift-okuma korumasizligi ([StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L246-L254)):**
   - Satir `#L249`: `if (UnityEngine.Input.GetKeyDown(key)) return true;` — Legacy `true` dondugunde ne `_pendingKeyDown[idx]` temizlenir ne de "`key` bu karede Legacy ile zaten tetiklendi, sonraki 1 karedeki InputSystem yansimasini bastir" seklinde bir dedup damgasi tutulur.
   - Satir `#L251`: Kare `F+1`'de `PromotePendingForFrame()` sarkan `_pendingKeyDown[idx]`'i `_activeKeyDownFrame[idx] = F + 1` yapar (`#L142`). Ardindan `GetKeyDown()` satir `#L251` (`_activeKeyDownFrame[idx] == Time.frameCount`) **ikinci kez `true`** dondurur!

**Her Iki Tus Icin Birebir Cagri Zinciri:**

- **`KeyCode.N` zinciri:**
  1. [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L2043) `Update()` -> `StepMovementAndOxygen(dt)`
  2. [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4039-L4042): `if (!plannerInputBlocked && !_miningCtrl.IsCrystalActive && Input.GetKeyDown(KeyCode.N))` -> `_blueprintPlannerCtrl.ToggleIsometricPlannerMode(...)`
  3. [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L221-L256):
     - **Kare `F`:** `IsDrawingModeActive` tersine cevrilir (`ExitDrawingMode` `#L249` -> `architectCam.Exit()` `#L215` -> `Cursor.lockState = Locked`).
     - **Kare `F+1`:** `Input.GetKeyDown(KeyCode.N)` tekrar `true` -> `entering = true` (`#L227`) -> `IsDrawingModeActive = true` (`#L234`) -> `architectCam.Enter(...)` (`#L236`). (`Editor.log:18784–18838` ile %100 eslesir!)
  - *(Not: `Step(..., toggleHandledExternally: true)` [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4083) sayesinde ayni karede `Step()` icindeki [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L417) ikinci `KeyCode.N` kontrolu atlanmaktadir; sorun tamamen kareler arasi `StratocraftDualInput` cift-tetiklemesidir.)*

- **`KeyCode.F5` zinciri:**
  1. [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L2019) `HandleCameraModeAndPersistenceHotkeys()` -> [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L5783-L5788): `!_architectSiteCamera.IsActive` kosulu nedeniyle planlayici acikken 3. sahis gecisi atlanir (ancak bu ilk `GetKeyDown` cagrisi `PromotePendingForFrame()`'i coktan `F` karesine kilitlemistir!).
  2. [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4060-L4066): `_architectSiteCamera.StepInput(...)` cagirilir.
  3. [ArchitectSiteCameraController.cs](../../Assets/_Stratocraft/Character/ArchitectSiteCameraController.cs#L96-L100): `if (Input.GetKeyDown(KeyCode.F5)) { ToggleFpsPreview(); return; }`
     - **Kare `F`:** `ToggleFpsPreview()` (`#L65-L84`) -> `IsFpsPreviewMode = true`, `Cursor.lockState = Locked` (`Editor.log:24831`).
     - **Kare `F+1`:** `_activeKeyDownFrame[(int)KeyCode.F5] == F+1` nedeniyle `Input.GetKeyDown(KeyCode.F5)` tekrar `true` -> `ToggleFpsPreview()` -> `IsFpsPreviewMode = false`, `Cursor.lockState = None` (`Editor.log:24885`).

### 3.3. Kök Neden 2: `DualGuiButton` Gercek Fare Tiklamasinda Cift-Tetikleme (`MouseDown` + `MouseUp`)

`Editor.log:24347–24470` ve `24589–24670`'te kanitlandigi uzere, gercek fare ile `[F5] FPS Bakış` (veya `SelectPreset`, `ModeSwitch` — `Editor.log:24941, 24982, 25158, 25198`) butonuna tek kez tiklandiginda **iki kez** tetiklenmektedir:

1. **Kare `F_down` (Sol tik basildi):**
   - [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L1215) `StratocraftDualInput.DualGuiButton(fpsBtnRect, ...)` cagirir ([StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L317-L325)).
   - `GUI.Button(...)` (`#L319`) IMGUI standardi geregi `MouseDown` olayinda yalnizca `hotControl` alir ve **`false`** dondurur (`MouseUp` olana kadar `true` donmez).
   - Ayni karede `OnInputSystemAfterUpdate()` (`#L95`) `mouse.leftButton.wasPressedThisFrame` nedeniyle `_pendingMouseDown[0] = true` yazar.
2. **Kare `F_down + 1` (Kullanici parmagini henuz birakmadan 16–33ms sonra):**
   - `PromotePendingForFrame()` (`#L153-L156`) `_activeMouseDownFrame[0] = F_down + 1` atar.
   - `OnGUI` `Repaint` fazinda `CheckSimulatedGuiHit(rect)` ([StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L347-L362)) cagirilir -> `WasSimulatedMousePressedThisFrame(0)` (`#L304-L311`):
     - `UnityEngine.Input.GetMouseButtonDown(0)` artik `false` oldugu icin `#L307` gecilir!
     - **`_activeMouseDownFrame[0] == Time.frameCount` (`#L308`) `true` doner!**
   - `CheckSimulatedGuiHit` gercek donanim tiklamasini **sahte/simule tiklama sanarak** `#L361`'de **`true`** dondurur -> `ToggleFpsPreview()` 1. kez calisir (`Fps = True`, `Editor.log:24347`).
3. **Kare `F_up` (Kullanici sol tiki biraktiginda, ~50–150ms sonra):**
   - `GUI.Button(...)` (`#L319`) gercek `EventType.MouseUp` olayinda **`true`** dondurur (`_lastGuiButtonConsumedFrame` farkli karede oldugu icin engellemez!) -> `ToggleFpsPreview()` 2. kez calisir (`Fps = False`, `Editor.log:24428`)!

---

## 4. Akis B: Yamuk/Trapez Planlar, `96` Direk Patlamasi ve Olcekleme Hatasi

### 4.1. Serbest Aci / Ortogonallik Bozulmasi ve Yamuk (Trapez) Poligonlar

1. **Kose suruklemede `orthoSnap: false` sabitlenmesi:**
   - [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L737) (aktif surukleme) ve `#L792` (fare birakma):
     `changed = ActivePlanGraph.MoveVertex(_draggingVertexIndex, hitN, orthoSnap: false);`
   - [HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L699-L757) `MoveVertex` fonksiyonu `orthoSnap == false` geldiginde **hicbir 90°/45° aci kisiti veya dikdortgen komsu-kose senkronizasyonu** uygulamaz; yalnizca tekil `Vertices[vertexIdx].Position = newPosXZ;` (`#L745-L747`) atar ve dikdortgeni aninda yamuk bir dortgene (trapeze) donusturur.
   - `orthoSnap == true` verilse bile `#L717-L729` yalnizca `firstNeighbor`'a gore eksen kilitler, `secondNeighbor`'i hic dikkate almadigi icin ikinci komsu kenar yine egri/yamuk kalir.
2. **Duvar kenari suruklemede paralel/dik koruma eksikligi:**
   - [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L752): `DragWallEdgeNormal(_draggingEdgeIndex, normalDelta, preserveParallel: ctrlHeld)`.
   - `ctrlHeld == false` iken [HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L798-L820) kenarin iki ucunu (`iA`, `iB`) sadece `outwardNormal * normalDeltaM` kadar oteler; eger bitisik kenarlar 90° degilse (veya kose daha once kaydirildiysa) trapez deformasyonu buyur.
3. **Serbest Poligon yerlestirmede sifir aci/izgara kilitlenmesi:**
   - [HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L191-L261) `StartFreePolygon` ve `TryAppendFreeVertex` ham `hitN` koordinatini hicbir aci/grid yuvarlamasi olmadan ekler (`#L245`). `Editor.log:20996`'daki `v0=(834,283) v1=(743,445) v2=(462,461) v3=(481,274)` trapez ayak izi buradan dogmustur.

### 4.2. `96` Direk (`0/994`) Patlamasinin 6 Kaynagi ve Dedup Kusuru

[PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L281-L423) icindeki `Emit()`, `EmitUniqueVerticalPost` (`#L425-L469`) fonksiyonunu **6 ayri noktadan** cagirarak 2 katli bir evi `96` direge sisirmektedir:

| # | Cagri Noktasi | Konum | Uretilen Direkler & Patlama Mekanizmasi |
|---|---|---|---|
| **1** | `HousePlanGraph.RebuildColumns()` -> `Emit()` | [HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L1259-L1320), [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L298-L311) | Dis cevrede her kose + `DefaultMaxBaySpanM = 3.20m` aralikla tam boy (`6.40m`) direk + `spanX > 4.20m && spanZ > 4.20m` ise ic izgara sutunlari (`colsX * colsZ`). |
| **2** | `graph.RoofGablePosts` | [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L314-L329) | `StraightSkeletonRoofSolver` tarafindan OBB ekseninde konulan kalkan dikmeleri (`BaseY = eaveY, TopY = ridgeY`, `~1.5m`, `isGrounded: false`, **`Stage1_Posts`**!). |
| **3** | Ic oda bolme duvarlari | [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L387-L407), `#L505-L516` | Her `InteriorWall` icin **her katta ayri** `0..iBays` araliginda yeni dikmeler (`LHallAndBedrooms` secildiginde kat basi fazladan direkler!). |
| **4** | Kapi ve pencere sove direkleri (kat basi) | [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L531-L572) | Her kapi icin `2`, her pencere icin **`2 × windowCount × StoryCount`** adet sove diregi! |
| **5** | **`EmitSegmentedWallCourse` sira-bazli kayan ek direkleri (EN BUYUK PATLAMA!)** | [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L576-L655) | Duvar yuksekliginde `courses = 9` sira kutuk donulur (`#L576-L579`). Pencere boslugu yalnizca `0.85m <= relY <= 1.85m` siralarinda (`#L589`), kapi boslugu yalnizca `s == 0 && relY < 2.02m` siralarinda (`#L585`) acilir. Bu yuzden alt siralar (`c=0..2`), orta siralar (`c=3..5`), ust siralar (`c=6..8`) ve `2. Kat` (`s=1`) **farkli `[cursorT, segEndT]` parcalarina** bolunur! Her `len > 3.20m` parca `#L642-L654`'te `jointXZ = Lerp(a, b, s/segs)` noktasinda **farkli XZ koordinatlarina** yeni dikey direk ekler! |
| **6** | Cati mahya & uzun mertek ek dikmeleri | [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L1022-L1038), `#L1074-L1092` | `> 3.20m` mahya kirisi bolumleme noktalarinda ve `> 3.30m` her mertegin ara ek noktasinda `eaveY..pt.Y` arasina yeni dikey direk (`Kind = Post`) eklenir! |

**`EmitUniqueVerticalPost` Tekillestirme Kusuru ([PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L439-L448)):**
```csharp
if (Vector2.Distance(existing.XZ, posXZ) <= 0.30f &&
    existing.BaseY <= baseY + 0.20f &&
    existing.TopY >= topY - 0.20f)
    return;
```
1. 1. kattaki sove/ara diregi (`BaseY = gY - 0.50`, `TopY = gY + 2.95`), 2. kattaki ayni XZ diregini (`BaseY = gY + 2.95`, `TopY = gY + 5.90`) kapsamadigi icin ust uste **2 ayri direk** uretilir.
2. `EmitSegmentedWallCourse` farkli kutuk siralarinda `> 0.30m` kayik ek noktalari urettigi icin bu kontrolu tamamen asar ve ayni duvar boyunca sira-sira direk ordusu biriktirir.
3. `EmitMacroPreviewVolumes` (`#L54-L92`) yalnizca `graph.Columns` + `graph.RoofGablePosts`'u (`26` direk) cizerken, `Emit()` (`#L281-L423`) 6 kaynagin tamamini (`96` direk) FPS dugum listesine basar — bu yuzden `Editor.log:21049`'da `visiblePosts=26` iken `EG-1`'de `Direk:96` cikar!

### 4.3. `ScaleUniformFromCornerDrag` + `CtrlDragUniformScale` Hata Akisi

[Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L675-L845) icindeki surukleme durum makinesi su sekilde kirilmaktadir:

1. **Surukleme baslangici (`#L682-L683` veya `#L698-L699`):**
   - `MouseDown` aninda `_dragStartedWithCtrlScale = ctrlHeld;` ve `CaptureDragStartBounds()` (`#L945-L949`: `_dragStartBoundsSpanX`, `_dragStartBoundsSpanZ`) kaydedilir.
2. **Surukleme sirasinda (`#L728-L754`) karma mod gecisi (ROOT CAUSE):**
   - Kullanici suruklemeye `Ctrl` basmadan baslar (`_dragStartedWithCtrlScale == false`). Ilk karelerde `#L737` `MoveVertex(..., orthoSnap: false)` veya `#L752` `DragWallEdgeNormal(..., preserveParallel: false)` calisarak **AABB en/boy oranini bozar** (ornegin `9,64 × 8,70` plan yamulur).
   - Kullanici surukleme ortasinda `LeftControl` tusuna bastiginda (`ctrlHeld == true`), `#L732` (veya `#L751`) **`_dragStartedWithCtrlScale = true;`** atar — **fakat `_dragStartBoundsSpanX` ve `_dragStartBoundsSpanZ` guncellenmez!**
   - `ScaleUniformFromCornerDrag` ([HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L493-L512)) -> `ScaleUniformAroundCentroid` (`#L424-L491`) artik bozulmus olan poligonu olcekler.
3. **Fare birakma (`#L827-L842`) ve uretim kodunda `Debug.LogError`:**
   - `wasCtrlScale` artik `true` oldugu icin `#L831-L833`, baslangictaki bozulmamis AABB (`9,64 × 8,70`) ile son yamulmus AABB (`12,29 × 12,63`) oranlarini kiyaslar: `ratioX = 1,274`, `ratioZ = 1,452`, `diff = 0,1775 > 0,03`.
   - Satir `#L840` dogrudan **`Debug.LogError(...)`** cagirir. Bir PlayTest kontrat iddiasinin canli oyun surukleme dongusunun icinde `Debug.LogError` olarak yer almasi, Unity Editor'un Error Pause ile oyunu kilitlemesine (**EG-5**) yol acar.

---

## 5. Akis C: Bozuk Carpik Catilar ve Kalas Olmayan Bloklar (Karsilastirmali Analiz)

### 5.1. `[F2]` ve Koy/Kasaba Gercek Kalas Catisi vs Planlayici Cati/Doseme Ureticisi

| Ozellik / Parametre | `[F2]` Ev (`SpawnStagedTwoStoryHouse`)<br>[Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L3897-L3898), [#L4460-L4620](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L4460-L4620) | Koy & Kasaba (`UnifiedSettlementStructureSpawner`)<br>[UnifiedSettlementStructureSpawner.cs](../../Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs#L326-L373), [#L1491-L1620](../../Assets/_Stratocraft/WorldGen/UnifiedSettlementStructureSpawner.cs#L1491-L1620) | Mevcut Planlayici (`PostAndFillLogCabinEmitter` + `StraightSkeletonRoofSolver`)<br>[PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L808-L878), [#L1121-L1166](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L1121-L1166) |
|---|---|---|---|
| **Kalas Genisligi** | `canonicalPlankW = 0.24f` (`#L3897`) | `CanonicalPlankWidthM = 0.24f` (`#L326`) | **HATA:** Sabit `CanonicalPlankPitchM * 2f = 0.484m` adim (`#L808`, `#L1122`, `#L1340`)! `HalfExtents.X = rowStepSlope * 0.48f` (`~0.46–0.55m` dev kutu bloklar; `DiameterM = 0.24f` alani gercek kutu genisligiyle celisiyor!) |
| **Kalas Kalinligi** | `canonicalPlankThick = 0.045f` (`#L3898`) | `CanonicalPlankThicknessM = 0.045f` (`#L327`) | `CanonicalPlankThickM = 0.045f` (`#L34`), Makro onizlemede `0.12m` (`HalfExtents.Y = 0.06f`, `#L271`) |
| **Sira Derzi (Slope Row Pitch)** | `minSlopeRowGapM = 0.006f`, `slopeRowPitch = 0.246f` (`#L4460-L4461`); son sira `remainW` ile kirpilir (`#L4500-L4511`) | `roofRowSeamGapM = 0.006f`, `roofRowPitch = 0.246f` (`#L1492-L1493`); ust sira mahyaya tam oturur (`#L1510`) | Sabit `slopeLen / rows` bolmesi; gercek `0.24m` tahta genisligi korunmaz, dev bloklar cati egimine gore esner! |
| **Aciklik (Bay) Segmenti & Derzi** | Gercek mertek eksenleri (`bayStartXs/bayEndXs`, `#L4470-L4471`), `boardLen = segLen - 0.008f` (`8mm` derz, `#L4538`) | `ComputeClampedBayPlankInterval` (`#L348-L373`): `RoofBaySeamGapM = 0.008f`, `FloorBaySeamGapM = 0.006f`, dis sacak `0.12m` | Bay araligi gercek mertek pozisyonuna degil `rowWidth / rSegs` ortalama bolmesine bagli (`#L1135-L1145`); yamuk kenarda mertekleri iskalayabilir! |
| **Mahya Kapagi (`RidgeCapBoard`)** | Var (`0.32m` genislik, `capLen - 0.012f`, `#L4606-L4620`, cift demir civi) | Var (`RidgeCapWidthM = 0.32f`, `#L332`, `#L1586-L1620`, 0 V-bosluk) | **YOK!** Iki egim yuzeyi tepede acik V-bosluk birakir. |
| **Destek / Civi Bagi** | Her tahta 2 uctan `slopeRafters[bayIndex]` ve `[bayIndex+1]` uzerine `IronNailed` + gorunur civi (`#L4572-L4585`) | Her tahta `frontRafters`/`backRafters` uzerine `IronNailed` + `visibleNailPairs: 2` (`#L1559-L1581`) | Yalnizca soyut `PlanElementEmit` kutusu; `PostAndFill` ne gercek civi noktasi ne de mertek bagimliligi uretir. |

### 5.2. `StraightSkeletonRoofSolver` Geometrik Kirilmalari (`EG-2`, `EG-3`, `EG-4` Kök Nedeni)

1. **OBB Mahya ve Havada Kalkan Diregi ([StraightSkeletonRoofSolver.cs](../../Assets/_Stratocraft/Core/Construction/StraightSkeletonRoofSolver.cs#L71-L139)):**
   - Satir `#L72-L86`: Poligonun tum koseleri `PrimaryYawRad` (`fAxis`, `rAxis`) uzerine izdusurulerek bir **eksen-hizali cevreleyici dikdortgen (OBB)** `[minF..maxF] × [minR..maxR]` cikarilir.
   - Satir `#L98`: `if (graph.RoofStyle == RoofStylePreset.Gable && (n == 4 || graph.Preset == FootprintPreset.ElongatedHexagon6))` — yamuk 4-koseli bir `FreePolygon` (`EG-1..EG-4`) dahi `n == 4` oldugu icin `SolveGableRoof`'a girer!
   - Satir `#L124-L138`:
     ```csharp
     float midR = (minR + maxR) * 0.5f;
     Vector2 ridgeA2 = center + fAxis * ridgeMinF + rAxis * midR;
     Vector2 ridgeB2 = center + fAxis * ridgeMaxF + rAxis * midR;
     ...
     outGablePosts.Add(new PlanGablePostSpec { PositionXZ = ridgeA2, BaseY = eaveY, TopY = ridgeA3.Y });
     outGablePosts.Add(new PlanGablePostSpec { PositionXZ = ridgeB2, BaseY = eaveY, TopY = ridgeB3.Y });
     ```
     Yamuk bir trapezde `ridgeMinF` veya `ridgeMaxF` ucundaki gercek duvar daralmis ya da yana kaymis oldugundan, `ridgeA2` / `ridgeB2` noktasi **duvar cizgisinin tamamen disina, bosluga duser**! Bu da **EG-2**'deki havada/disarida duran kalkan dikmesini ve **EG-4**'teki trapez duvarlardan kanat gibi tasan catiyi dogrudan uretir!
2. **Duzlemsel Olmayan (Warped / Twisted) Cati Yuzeyine Duz Kutu Oturtma ([StraightSkeletonRoofSolver.cs](../../Assets/_Stratocraft/Core/Construction/StraightSkeletonRoofSolver.cs#L176-L193) + [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L1108-L1164)):**
   - Yamuk sacak kenari `(EaveA, EaveB)` mahya ekseni `fAxis`'e paralel degildir; bu yuzden `EaveA`, `EaveB`, `RidgeA`, `RidgeB` dort noktasi **ayni duzlemde degildir (hiperbolik paraboloid / bukulmus yuzey)**!
   - Buna ragmen `SolveGableRoof` `#L181` tek bir `SlopeNormal = Cross(eaveB - eaveA, rA - eaveA)` hesaplar ve `PostAndFillLogCabinEmitter` `#L1109` tum satirlara ayni duz `qFace = CreateLookRotation(eaveDir, face.SlopeNormal)` rotasyonunu verir -> sonucta duz kutular birbirine ve duvar tepesine merdiven gibi capraz biner (**EG-3**).
3. **Kirma (`Hip`) ve Ic Bukey (`LShape` / `FreePolygon`) Cokgenlerde Sozde Straight Skeleton ([StraightSkeletonRoofSolver.cs](../../Assets/_Stratocraft/Core/Construction/StraightSkeletonRoofSolver.cs#L278-L406)):**
   - Gercek olay-gudumlu (edge-collapse / split-event) bir Straight Skeleton degildir. Tum koseleri tek sabit `ridgeOffset = Min(minOffsetAllowed * 0.72f, ...)` (`#L306`) boyunca aciortaydan ice kaydirir (`#L310-L330`) ve `n <= 6` uzun sekillerde tek omurgaya coker (`#L344-L353`).
   - Ic bukey (reflex, `> 180°`) koselerde (`LShape` ic kosesi veya serbest cokgen) bu basit oteleme komsu yuzeylerin ust uste binmesine (self-intersection) ve vadi/sirt merteklerinin yanlis uretilmesine neden olur.

---

## 6. Akis D: Kati 4-Asamali Insa Rehberi vs Eksik Bagimlilik Grafi (DAG)

Mevcut FPS insa rehberi, yapiyi parca-bazli bagimliliklara gore degil **kuresel 4 kati asama (`PlanBuildStage 1..4`)** ve **kuresel tur onceligi** uzerinden yonetmektedir:

### 6.1. Kuresel Aşamaya Kilitli Gorunurluk & 994 Parcalik Gorsel Gurultu

1. **`ApplyLayeredNodeVisibility()` ([Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L431-L453)):**
   - Tum `_nodes` listesini tarar ve `IsBuilt == false` olan dugumler arasindaki **en kucuk `PlanBuildStage`** degerini `_currentActiveStage` olarak atar (`#L440-L451`).
   - **Sonuc:** `Stage1_Posts` icindeki `96` diregin **95 tanesi dikilse dahi**, kalan tek 1 direk yuzunden `_currentActiveStage` daima `1` (`Oto(A1)`) olarak kilitli kalir! Oyuncunun diktigi iki direk arasindaki duvar kutukleri veya kat kirisi **asla canlanmaz / parlamaz**.
2. **`EmitFpsNodesToHologram()` ([Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L3347-L3399)):**
   - `_layerDisplayMode == 0` (`Oto(A1)`) iken yalnizca `Stage == 1` direkleri canli (`isVivid = true`, `lineAlpha = 235`), **ancak kalan ~900 insa edilmemis dugumun tamami gizlenmek yerine `HologramBucket.FaintGhost` olarak sahneye basilir (`#L3362-L3381`)!**
   - [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L3775-L3789): `FaintGhost` hem `alpha = 0.10f` yari-saydam kati dolgu (`#L3775`, `DrawMeshInstanced`) hem de `alpha = 76` cizgi konturu (`#L3789`, `MeshTopology.Lines`) urettigi icin yuzlerce parca ust uste bindiginde (`EG-1..EG-4`) tamamen opaklasmis camgobegi bir kafes olusturur!
   - Cukur halkasi cizimi (`#L3383-L3387`): `EmitCircleRingLines` tum `IsGrounded && !IsBuilt` direkler icin kosulsuz cizilir; cukurun kazilip kazilmadigi hic kontrol edilmez.

### 6.2. `TryGetNextGuidedBuildStep()` Oncelik Celiskisi ve Havadaki `1,5m` Direge Kazi Onerisi

- [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1157-L1230):
  - Kuresel oncelik tablosu (`#L1183-L1192`): `Post=0 -> FloorBeam=1 -> RidgeOrTieBeam=2 -> WallLog=3 -> FloorDeck=4 -> RoofSlope=5`.
  - **Hata 1 (Asama celiskisi):** `PlanBuildStage` sirasi `Posts(1) -> Walls(2) -> Beams/Floor(3) -> Roof(4)` iken, `TryGetNextGuidedBuildStep` `FloorBeam(1)` ve `RidgeOrTieBeam(2)`'yi `WallLog(3)`'un onune koyar!
  - **Hata 2 (Havadaki `1,5m` direge zemin kazisi — EG-2):** Satir `#L1185` **tum** `BlueprintPieceKind.Post` dugumlerine (zemine gomulu olmayan `isGrounded == false` cati kalkan dikmeleri ve 2. kat sove dikmeleri dahil!) `prio = 0` verir. Oyuncu ucusla veya merdivenle yukari yaklastiginda `dSq` en yakin `Post` olarak `1.5m` cati dikmesini secer ve `#L1216`'da su yanlis metni basar:
    `✨ SIRADAKİ ADIM: Parlayan noktaya 1,5m Ana Direk dik ([Sol Tık] kaz -> [E] dik)!`
  - **Hata 3 (Tek dugumlu lineer rehber):** Yalnizca tek bir `bestIdx` dondurur; oyuncunun kendi sectigi duvar/oda kolunda ilerlemesini destekleyen coklu `Ready` siniri (frontier) yoktur.

### 6.3. `SyncBuiltNodesFromWorld()` ve `TimberBlueprintStructuralAnalyzer` Eksikleri

- **Veri yapisi eksigi:** `PlacedBlueprintNode` ([Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L50-L59)) ve `BlueprintNodeSpec` ([TimberBlueprintStructuralAnalyzer.cs](../../Assets/_Stratocraft/Physics/RigidTimber/TimberBlueprintStructuralAnalyzer.cs#L40-L53)) yalnizca tek bir `bool IsBuilt` alani icerir. `IsPitDug`, `BuildNodeState` (`Locked / PitNeeded / Ready / Built`), `PrerequisiteNodeIds`, `DependentNodeIds` ve `RemainingPrereqCount` (`InDegree`) alanlari **hic yoktur**.
- **`SyncBuiltNodesFromWorld()` ([Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L2676-L2751)):**
  - `Step()` (`#L434-L439`) icinden `0.35s` aralikla veya `ActivePieceCount` degistiginde cagirilir; her dugumu yalnizca `bridge.HasStaticPieceMatchingBlueprint(pos, kind, toleranceM: 0.72f)` (`#L2688-L2691`) ile tarar.
  - Voksel arazi (`_worldChunks`) uzerinde direk cukurunun kazilip kazilmadigini **hic denetlemez**.
  - Bir dugum `IsBuilt = true` oldugunda yalnizca `ReanalyzeAllPlacedNodes()` (`#L2739`) -> tum plani bastan `O(N)` analiz eder; olay-tabanli `O(deg)` bagimlilik yayilimi yoktur.
- **`TimberBlueprintStructuralAnalyzer.AnalyzePlan()` ([TimberBlueprintStructuralAnalyzer.cs](../../Assets/_Stratocraft/Physics/RigidTimber/TimberBlueprintStructuralAnalyzer.cs#L178-L665)):**
  - Iceride `O(N)` uzamsal hash + CSR komsuluk listesi (`_tlsAdjHead/_tlsAdjTo/_tlsAdjNext`, `#L301-L448`) ve Ground-Anchor BFS (`hopDist[]`, `#L450-L484`) **zaten kurmaktadir**, ancak bu baglanti grafini `[ThreadStatic]` gecici tamponlarda birakip imha eder; yukaridaki planlayiciya yonlu insa bagimlilik DAG'i (hangi direkler hangi duvar/kirisi, hangi mertekler hangi cati kalasini acar) dondurmez.

---

## 7. Akis E: Korunmasi Zorunlu Mevcut Oyuncu Insaat Yardimci Kancalari

DOK4 kapsaminda planlayici ve bagimlilik grafi yeniden tasarlanirken, oyuncunun fiziksel insaat deneyimini kolaylastiran asagidaki **3 mevcut kanca grubu kesinlikle bozulmamali ve yeni DAG ile entegre edilmelidir**:

### 7.1. Tam Plan Diregi Cukurunu Otomatik Kazma ve Direk Gomme / Kama Kancalari

| Yardimci Ozellik | Dosya & Satir Araligi | Mevcut Calisma Akisi ve Korunacak Kontrat |
|---|---|---|
| **Plan diregine miknatisli kurek kazisi** | [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9501-L9633) (`TryExcavateFoundationSoilWithShovel`) | Kurek (`InventoryItemKind.ToolShovel`) eldeyken ve `_miningCtrl.HasAimHit` (`distance <= 5.2f`, [Stage1MatterCrystalAndMiningController.cs](../../Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L132-L133)) gecerliyken `#L9514-L9520` satirlarinda `_blueprintPlannerCtrl.TryFindNearestUnbuiltPost(_miningCtrl.AimHit.point, 1.65f, out Vector3 bpPostBase, out _)` cagirilir. Eslesirse `probe` tam plan diregi merkezine kilitlenir (`snappedToPlanPostHole = true`), `2×2` voksel (`1.0m` genisliginde duz tabanli) cukur kazilir (`#L9525-L9593`), ilk tik `1.0m`, ikinci tik `2.0m` derinlik acar (`_rigidTimberBridge.OnTerrainVoxelChanged`, `#L9598`). |
| **En yakin dikilmemis kok diregi sorgusu** | [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1303-L1320) (`TryFindNearestUnbuiltPost`) | `Kind == Post && IsGrounded && !IsBuilt` olan en yakin direk tabanini dondurur (`#L494-L499`'da kurek HUD ipucu da bu metodu kullanir). **Not:** Yeni DAG'da kazilan cukur `IsPitDug = true` oldugunda bu kanca artik yalnizca cukuru kazilmamis/derinlestirilecek direklere odaklanabilmelidir. |
| **Acik cukurdaki diregi `[E]` / Tas-Toprak ile kilitleme** | [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L9390-L9499) (`TryBuryOrWedgeOpenPostInteractive`), `#L4189-L4197` | Cukura dikilen ancak henuz gomulmemis direge bakildiginda (`TryRaycastUnwedgedHolePost`, `#L9409`), `[E]` tusu envanterdeki tas/topragi otomatik kullanarak diregi kalici olarak `StaticAnchored` kilitler. |

### 7.2. Direk, Kutuk, Kiris, Mertek, Kalkan, Kapi/Pencere ve Kalas Otomatik Hizalama / Kilitleme Kancalari

| Yardimci Ozellik | Dosya & Satir Araligi | Mevcut Calisma Akisi ve Korunacak Kontrat |
|---|---|---|
| **Kapi & Pencere cercevesine otomatik kilit + duvar kutugunun bosluktan atlamasi** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2204-L2214), `#L2246-L2258` | `blueprintPlanner.TryFindOpeningCoveringBay(...)` ([Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L1322-L1369)) sayesinde menteşeli kapi/kepenk tam bosluk eksenine oturur; duvar kutugu koyulurken kapi/pencere bosluguna gelindiginde `targetPos.y = clrMaxY + availLogDiam * 0.55f` (`#L2254`) ile otomatik ust lentoya atlar. |
| **Plan diregine dikey kilit & otomatik yonelim** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2215-L2242), `#L2415-L2418` | `_logAutoOrientMode` acikken `blueprintPlanner.TryFindNearestUnbuiltPost(targetPos, 1.45f, out bpPostBase, out _)` eslesirse kutuk otomatik dikeye doner, plan merkezine kilitlenir ve sol tikta `rigidTimberBridge.TryTipInLogIntoHole(..., lockExactXZ: snappedToBlueprintPost)` ([Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L709-L760)) tam XZ noktasina diker. |
| **Akilli yatay/egimli kutuk, kiris, mertek & kalkan kilidi + artan parca iadesi** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2245-L2361), `#L2422-L2449`; [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L1544-L1585), `#L2058` | `EvaluateSmartHorizontalPlacement` ve `TryPlaceSmartHorizontalTimber`: `GroovedPostInfill` (oluklu duvar), `SideMortiseMainGirder` (yan zivanali kiris), `TopSaddleBeam` (tepe besigi), `InclinedRafter` (egimli mertek), `GableBevelLog` (30° acili kalkan kutugu), `SaddleNotchCrossStack` (90° eyer kertigi) modlarini otomatik tanir; kesimden artan `leftoverLen >= 0.85m` kutugu gercek parca olarak yere dusurur (`#L2442-L2448`). |
| **Parlayan 3B hedef cercevesi + yerdeki uygun kutugu isaretleme & oto-olcu** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2690-L2801) (`UpdateGuidedTargetAndLogGlow`) | `blueprintPlanner.TryGetNextGuidedBuildStep(...)` sonucunu nabizli 3B cerceveyle parlatir, `SavedCarpentryCutLengthM` kesim cetvelini hedef acikliga otomatik ayarlar (`#L2764-L2768`) ve `collapseBridge.TryFindBestFallenLogForTargetLength` ile yerdeki en uygun kutugu parlatir (`#L2771-L2796`). |
| **Dunya parcasi -> Plan dugumu eslestirme** | [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10503-L10595) (`HasStaticPieceMatchingBlueprint`) | Uzamsal indeks (`SpatialIndex.QueryAabbXZ`) ile direklerde XZ mesafe, kalas/cati kaplamasinda egim acisi + yerel OBB ortusmesi (`padXZ=0.24f, padY=0.28f`) denetler. |

### 7.3. Balta Zivana / Oluk Asistani ve Demir Kalas Civileme Kancalari

| Yardimci Ozellik | Dosya & Satir Araligi | Mevcut Calisma Akisi ve Korunacak Kontrat |
|---|---|---|
| **Akilli Otomatik Balta Asistani** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L2820-L2950) (`StepAxeCarpentryModesAndHologram`); [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L8293-L8378) (`TryInspectPostForAutoAxeMode`) | `_axeAutoAssistEnabled` acikken oyuncunun baktigi yere gore: yerdeki kutuk ucunda zivana dili (`SideMortiseAndNotch`), kesim cetvelinde kesim (`TreeAndLooseChop`), dikili direk tepesinde `TopBeamSaddle`, planli kiris kotunda (`guidedBeamTargetPos` +-0.65m) `SideMortiseAndNotch`, govdede `VerticalWallGroove` ve fazla direk ucunda `StructuralTrimAndCut` kiplerini otomatik secer. |
| **Cift direk karsilikli oluk/zivana/tepe besigi oyma & `[K]` geri alma** | [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7908), `#L8380-L8434` (`TryUndoAxeCarpentryKeyK`), `#L8437-L8589` (`TryExecuteAxeCarpentryAction`) | `pairBothPosts == true` (`[J]` ile degistirilebilir) iken tek sol tikta hem bakilan diregin hem de karsi diregin birbirine bakan yuzune (`st.PairedPostIdx`) ayni anda 3B dikey oluk, yan kiris zivanasi veya tepe kiris besigi acar ve mesh'i aninda gunceller (`RebuildPieceMeshVisual`). |
| **Evrensel Kalas Kilitleme & Hassas Demir Civileme** | [Stage1TimberPlacementPreviewController.cs](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs#L864-L910), `#L912-L1395` (`StepUniversalPlankCarpentryPreviewAndFastening`); [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L2455-L2510); [Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L851), `#L1368-L1620`, `#L1993` | `TryEvaluateAndPlacePlankCarpentry` -> `EvaluateAndExecuteUniversalPlankCarpentry`: kalasi alttaki kiris/mertek/komsu kalasa otomatik hizalar (`[Q]` tutus pivotu, basili sol tik + tekerlek ile uca kaydirma), `0.22s` basili tutunca kamera kilitli manuel civi secimine gecer (`IsLockingCameraForPlankNailMode`), `TryValidateAndProjectNailPointOnPlank` ile yalnizca altta gercek destek olan noktalara yesil civi onizler, `[F]` veya birakmada `FastenerCompatibilityMatrix` ile `WroughtIronNail` / `WoodenDowelPeg` tuketip `AttachFlushIronNailVisualOnPiece` ile gorunur demir civileri basar ve 2-el IK cekic dizisini (`DualHandIkSequencer`) tetikler. |

---

## 8. Kok Nedenler Ozeti ve DOK4'e Devir Matrisi

| Oncelik | Sorun Basligi | Dogrulanmis Kok Neden (Dosya & Satir) | Gozlemlenen Etki | DOK4 Cozum Gereksinimi |
|---|---|---|---|---|
| **P0** | Gercek `N`, `F5` ve `DualGuiButton` cift-tetikleme / titreme | [StratocraftDualInput.cs](../../Assets/_Stratocraft/Character/StratocraftDualInput.cs#L76-L163), `#L246-L254`, `#L304-L362`; `activeInputHandler: 2` ([ProjectSettings.asset](../../ProjectSettings/ProjectSettings.asset#L690)) | `N` ile cikilamiyor (`10+` kez `Exit->Enter`), `F5` klavye ve butonu 1 karede geri atiyor (`Editor.log:18784..24897`). | `InputUpdateType` filtrelemesi, donanim-vs-simulasyon tekil kenar tuketim (dedup) zamani/kare bariyeri ve `DualGuiButton` icinde gercek `MouseDown` bastirmasi. |
| **P0** | `CtrlDragUniformScale` `Debug.LogError` -> Unity Error Pause | [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L682-L842) | Surukleme ortasinda `Ctrl` basimi/birakimi `diff=0,1775` ile `Debug.LogError` firlatip oyunu donduruyor (**EG-5**, `Editor.log:25479-25505`). | Uretim kodundan `Debug.LogError` kontrat iddiasinin kaldirilmasi, surukleme modu degistiginde baslangic referansinin sifirlanmasi ve moduler/ortogonal yeniden boyutlandirma. |
| **P0** | Yamuk/trapez planlar & `96` direk patlamasi | [HousePlanGraph.cs](../../Assets/_Stratocraft/Core/Construction/HousePlanGraph.cs#L699-L757), `#L1259-L1320`; [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L439-L655), `#L1022-L1092` | `visiblePosts=26` iken FPS'te `Direk:96` / `994` dugum patlamasi (**EG-1..EG-4**); gercek hayatta insa edilemez yamuk duvarlar. | Gercek marangozluk kurallarina uygun 90°/45° birlesik moduler planlama, tekil tam-boy direk yerlesimi (sira-bazli kayan ek direklerinin ve gereksiz cati dikmelerinin kaldirilmasi). |
| **P0** | OBB tasan carpik catilar & `0.484m` dev bloklar | [StraightSkeletonRoofSolver.cs](../../Assets/_Stratocraft/Core/Construction/StraightSkeletonRoofSolver.cs#L71-L206), `#L278-L406`; [PostAndFillLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L808-L878), `#L1121-L1166` | Havada kalan `1.5m` kalkan dikmesi (**EG-2**), trapez duvarlardan tasan dikdortgen cati (**EG-3/EG-4**), `0.24m` yerine `0.484m` bloklar ve eksik `RidgeCapBoard`. | `[F2]` / `UnifiedSettlementStructureSpawner` ile birebir uyumlu `0.24m × 0.045m` gercek kalas, `6mm/8mm` derz, `RidgeCapBoard` ve moduler L/T vadi/sirt cati cozucusu. |
| **P1** | Kati 4-asama kilidi, `FaintGhost` yigilmasi & eksik DAG | [Stage1TimberBlueprintPlannerController.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.cs#L50-L59), `#L1157-L1230`, `#L2676-L2751`, `#L3347-L3399`; [ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L431-L453) | 994 parcanin ayni anda gorunmesi (**EG-1**), 1 direk konunca ustundeki duvar/kirisin acilmamasi, havadaki `1.5m` direge zemin kazisi onerisi (**EG-2**). | `IsPitDug` + Yonlu Bagimlilik Grafi (DAG, Kahn / Topological Frontier `O(deg)`): yalnizca `Ready` dugumlerin canli parlamasi, kalanlarin temiz gizlenmesi/soluklasmasi, mevcut Akis E kancalarinin korunmasi. |
