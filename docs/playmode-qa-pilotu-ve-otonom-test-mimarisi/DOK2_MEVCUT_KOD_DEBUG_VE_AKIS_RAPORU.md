# DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)

> **İlgili Dokümanlar:**
> [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) · **DOK2 (Bu Dosya)** · [DOK3 — Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) · [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Projede Zaten Kurulu Olan Ücretsiz Unity 6 Paketleri

[Packages/manifest.json](file:///d:/oyun/Packages/manifest.json#L1-L30) incelemesine göre ek bir paket kurmaya gerek yoktur; gerekli altyapı zaten hazırdır:

| Paket | Sürüm | QA Pilotunda Kullanım |
| :--- | :--- | :--- |
| `com.unity.test-framework` | `1.8.0` | PlayMode coroutine test koşucusu (`[UnityTest]`, `WaitForEndOfFrame`) |
| `com.unity.test-framework.performance` | `6.6.0` | Senaryo sırasında FPS / GC / ms bütçe ölçümü |
| `com.unity.inputsystem` | `1.20.1` | Yeni giriş sistemi olayları ve MCP `runtime_simulate_*` desteği |
| `com.unity.modules.ai` | `1.0.0` | Gerekirse referans; **ana yürüyüş kendi `WorldSurfaceResolver` 2.5B A* motorumuzu kullanır** |
| `com.unity.modules.screencapture` | `1.0.0` | `ScreenCapture.CaptureScreenshotAsTexture` / taze kare yakalama |
| `com.unity.modules.jsonserialize` | `1.0.0` | `QaExternalAiBridge` 0-ek-paket JSON serileştirme |
| `com.unity.pipeline` | `0.9.1-exp.1` | Unity MCP (`script_eval`, `capture_game_view`, `editor_set_auto_tick`) |

---

## 2. Mevcut Giriş, Kamera ve Hareket Akışı (Satır Numaralı)

```text
Update()
  ├── RefreshSingleCrosshairRaycastFrame()   // Merkezi '+' raycast + oklüzyon kilidi
  ├── StepMovementAndOxygen(dt)              // Stage1InteractivePlayController.cs:4913
  │     ├── Input.GetAxisRaw("Horizontal")   // :4918  <-- LEGACY Input!
  │     ├── Input.GetAxisRaw("Vertical")     // :4918  <-- LEGACY Input!
  │     ├── Input.GetKey(LeftShift)          // :4919
  │     ├── Input.GetKey(LeftControl)        // :4922
  │     ├── Input.GetKeyDown(Space)          // :4927
  │     └── StratocraftDualInput.ConsumeKeyDown(KeyCode.N)  // :4949
  ├── StepCombatCreaturesAndRig(dt)
  │     ├── rawMouseX = Input.GetAxis("Mouse X")            // :6974  <-- LEGACY Input!
  │     ├── rawMouseY = Input.GetAxis("Mouse Y") * ySign    // :6975  <-- LEGACY Input!
  │     └── _combatBridge.StepCombatAndCameraInput(...,
  │            Input.GetMouseButton(0), Input.GetMouseButton(1), ...,
  │            ref _cameraYaw, ref _cameraPitch, ...)       // :6995-7003
  └── [E] Etkileşim Zinciri                  // :6530-6605
        ├── TryPickupLooseAimedMasonryPiece  // :6535  (kilitliyse pendingMasonryLockMsg saklanır)
        ├── _timberInteriorCtrl.TryInteract  // :6557  (kapı, mobilya, tezgah)
        ├── _rigidTimberBridge.TrySalvageAimedDebris
        └── _wheelbarrowCtrl.TryHandleInteractKeyE          // :6595
```

- **Kamera açısı kaynakları:** [Stage1InteractivePlayController.cs:1269](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1269) (`private float _cameraYaw, _cameraPitch, _pitchBeforeBackpack, _oxygenSampleTimer;`).
- **Yürüyüş tuş kontrolü:** [Stage1InteractivePlayController.cs:4918](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4918) ve [Stage1InteractivePlayController.cs:7038](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L7038) (`Input.GetKey(KeyCode.W/A/S/D)`).
- **Kamera / Fare okuma:** [Stage1InteractivePlayController.cs:6974-7003](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6974-L7003).
- **Yüzey ve çarpışma sorgusu (halihazırda var!):** `_worldSurfaceResolver` (`IWorldSupportSurfaceQuery`), `_rigidTimberBridge`, `_timberInteriorCtrl.TryResolveHorizontalFixtureCollision` — bunların tamamı 0-GC çalışır.

---

## 3. Devir `#128` ve `#129`'da Yaşanan 3 Kök Sorun

1. **Legacy `Input` vs yeni `Input System` ayrımı:**
   - Unity MCP'deki `runtime_simulate_key` yeni `Input System` olaylarını tetikler; ancak `StepMovementAndOxygen` (`:4918`) ve fare bakışı (`:6974`) **Legacy `UnityEngine.Input`** (`GetAxisRaw`, `GetKey`, `GetAxis("Mouse X")`) okur.
   - Bu yüzden dışarıdan simüle edilen tuşlar gerçek karakter hareketine ve kamera dönüşüne güvenilir şekilde ulaşmaz.
2. **Dışarıdan `transform.position` / `cam.transform.LookAt` ezilmesi:**
   - `script_eval` ile `PlayerCamera.transform.LookAt(...)` çağrılsa bile bir sonraki `Update()` içinde `_combatBridge.StepCombatAndCameraInput` kendi `_cameraYaw` / `_cameraPitch` değerlerini geri yazar (Devir `#128` `steps/19380/media_0.png` görüntüsünde kameranın yan cepheye dönmesinin nedeni budur).
3. **Kare senkronizasyonu eksikliği (bayat framebuffer):**
   - `script_eval` sonrası hemen `capture_game_view` çağrıldığında Unity odak dışı olduğu için yeni kare henüz çizilmemiş olur; bu yüzden Devir `#129` `steps/19519/media_0.png` görüntüsü 2. kat yerine bir önceki kapı karesini (`12:27`) döndürdü.

---

## 4. Mevcut Kodun Doğrudan Avantajları

- **Hazır voksel + yapısal yüzey sorgusu:** `_worldSurfaceResolver` hem voksel araziyi hem `RigidStructurePiece` beton/ahşap döşemeleri ve merdivenleri tek arayüzden örnekler.
- **Hazır tekil `+` raycast:** `SingleCrosshairRaycaster` zaten merkezi ışını ve duvar/kapı oklüzyonunu (`LatestOcclusionDistanceM`) her kare tutuyor.
- **Hazır `[F2]` ve ana menü kancaları:** `StratocraftMainMenuAndNetBridge.StartSingleplayerForTest()` ve `Stage1LiveConstructionDemoRunner.StartDemo(school)` senaryo kurulumunu otomatik başlatmak için zaten mevcuttur.
- **Eksik tek parça:** Bu mevcut parçaları gerçek girdiyle (`WASD`/`Look`/`E`/`K`/`Space`), `MoveTo(target)` 2.5B A* navigasyonla ve 2-kare `WaitForEndOfFrame` çekim bariyeriyle birleştiren izole **Editor QA katmanı**.
