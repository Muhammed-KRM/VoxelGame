# DOK4 — Adım Adım Geliştirme Planı (Modüler PlayMode QA Pilotu)

> **İlgili Dokümanlar:**
> [DOK1 — Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) · [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) · [DOK3 — Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) · **DOK4 (Bu Dosya)**

---

## 1. Mimari ve Faz Bağımlılık Diyagramı

```mermaid
flowchart LR
    M1["Faz QA-1: QaInputHub (WASD, E/F/G/C/K, Look)"]
    M2["Faz QA-2: QaClickToMoveNavigator (2.5B A* MoveTo)"]
    M3["Faz QA-3: QaFrameSyncedCapture (2-Kare WaitForEndOfFrame)"]
    M4["Faz QA-4: QaScenarioRunner (6 Regresyon Testi)"]
    M5["Faz QA-5: QaExternalAiBridge (JSON: Gemini/Groq/Ollama)"]

    M1 --> M2
    M1 --> M4
    M2 --> M4
    M3 --> M4
    M2 --> M5
    M3 --> M5
    M4 --> M5
```

---

## 2. Eklenecek Dosyalar ve İzolasyon Yapısı

Tüm yeni dosyalar oyuncu build'ini ve `6` dondurulmuş akışkan dosyasını (`DEC-05`) **hiç etkilemeden** aşağıdaki temiz yapıda yer alır:

| Dosya | Katman | Görev |
| :--- | :--- | :--- |
| `Assets/_Stratocraft/Character/QaInputVirtualizer.cs` | Faz QA-1 (`#if UNITY_EDITOR` guard'lı) | Merkezi giriş sanal katmanı (`MoveAxis`, `LookYaw/Pitch`, tüm aksiyon tuşları). |
| `Assets/_Stratocraft/Core/Qa/QaClickToMoveGridPathfinder.cs` | Faz QA-2 (Saf C#, `.NET 10` test edilebilir!) | 0-GC 2.5B `0.50 m` ızgara A* + yol düzleştirme (*string-pulling*) + basamak/kapı kuralı. |
| `Assets/_Stratocraft/Editor/QaPilot/QaClickToMoveNavigator.cs` | Faz QA-2 (Editor-only) | `WorldSurfaceResolver` bağlayıcısı, `MoveTo(target)`, yönlendirme, zıplama ve `stuck recovery`. |
| `Assets/_Stratocraft/Editor/QaPilot/QaFrameSyncedCapture.cs` | Faz QA-3 (Editor-only) | `WaitForEndOfFrame` + en az 2 yeni kare bariyeri + güvenli PNG + telemetri paketi. |
| `Assets/_Stratocraft/Editor/QaPilot/QaScenarioRunner.cs` | Faz QA-4 (Editor-only) | İlk 6 canlı oyuncu senaryosu + `[UnityTest]` PlayMode bağlayıcısı. |
| `Assets/_Stratocraft/Editor/QaPilot/QaExternalAiBridge.cs` | Faz QA-5 (Opsiyonel, Editor-only) | Tak-çıkar JSON gözlem/aksiyon köprüsü (Antigravity, Gemini Flash-Lite, Groq, Cerebras, Ollama). |
| `Tests/StandaloneCoreTests/QaPathfinderCoreTests.cs` | Faz QA-2 (`.NET 10`) | Düz zemin, kapalı kapı, 2. kat merdiven, sıkışma kurtarma ve 0-GC birim testleri. |

**Dokunulacak mevcut tek dosya (minimal kanca):**
- `Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`: Yalnızca `#if UNITY_EDITOR` altında `StepMovementAndOxygen` (`:4918`), fare/kamera (`:6974`) ve tuş okuma noktalarında `QaInputVirtualizer.IsActive` ise sanal girdiyi okumak (pasifken **tek bir `bool` kontrolü, `0 B` GC**).

---

## 3. Faz Faz Uygulama ve Teknik İmzalar

### Faz QA-1 — `QaInputVirtualizer` (Modüler Giriş & Kamera Katmanı)
```csharp
public enum QaActionKey : byte
{
    W, A, S, D, Space, LeftShift, LeftControl,
    E, F, G, C, K, R, N, B, Tab, Escape,
    F2, F4, MouseLeft, MouseRight,
    Slot0, Slot1, Slot2, Slot3, Slot4, Slot5, Slot6, Slot7, Slot8, Slot9
}

public static class QaInputVirtualizer
{
    public static bool IsActive { get; set; }
    public static float MoveHorizontal { get; set; } // -1..+1
    public static float MoveVertical { get; set; }   // -1..+1
    public static bool HasLookOverride { get; set; }
    public static float TargetCameraYaw { get; set; }
    public static float TargetCameraPitch { get; set; }

    public static void TapKey(QaActionKey key);
    public static void SetKeyHeld(QaActionKey key, bool held);
    public static void LookAtWorldPoint(UnityEngine.Vector3 eyePos, UnityEngine.Vector3 targetPos);
    public static void ReleaseAll();
}
```
- **Genişletilebilirlik:** Gelecekte yeni tuş (`X`, `Q`, vb.) eklendiğinde yalnızca `QaActionKey` enum'ına 1 satır eklenir.
- **`_cameraYaw/_cameraPitch` ezilme sorununa çözüm:** `HasLookOverride == true` olduğunda `Stage1InteractivePlayController` doğrudan `TargetCameraYaw`/`TargetCameraPitch` değerlerini uygular; böylece bir sonraki `Update()` kamerayı geri çeviremez.

### Faz QA-2 — PoE / LoL Tarzı `QaClickToMoveNavigator` (2.5B 0-GC A*)
```csharp
public enum QaMoveResult : byte
{
    Moving = 0,
    Arrived = 1,
    BlockedByWallOrClosedDoor = 2,
    Unreachable = 3,
    Stuck = 4,
    TimedOut = 5
}
```
- **Hücre boyutu:** `0.50 m` (`40 × 40` yerel pencere, `<= 3.200` düğüm, önceden tahsisli diziler → **`0 B` GC**).
- **2.5B Kat Desteği:** Aynı `(gx, gz)` sütununda farklı kat yükseklikleri (ör. zemin `y = 99.5` ve 2. kat `y = 102.3`) ayrı düğümler olarak saklanır; merdiven/rampa hücreleri katlar arası köprü kurar.
- **Hareket Çevirisi (Hilesiz!):** Sonraki *waypoint* noktasına göre:
  - Kamera yaw açısını yumuşak çevir (`LookAtWorldPoint`),
  - Karakter ileri/yan eksenine projekte ederek gerçek `MoveHorizontal`/`MoveVertical` (`WASD`) değerlerini üret,
  - `0.55 m < Δy <= 1.25 m` ise gerçek `TapKey(QaActionKey.Space)` bas,
  - `> 1.0 s` boyunca `< 0.15 m` ilerleme varsa **Sıkışma Kurtarma:** 0.4 s yan adım + `Space` + A* yeniden hesapla (maksimum 3 deneme → sonra `QaMoveResult.Stuck`).

### Faz QA-3 — `QaFrameSyncedCapture` (Garantili Taze Kare Yakalama)
- Başlangıçta `EditorApplication.isPlaying` ve `editor_set_auto_tick` (`interval_ms=16`) doğrulanır.
- Coroutine akışı:
  1. Aksiyonu uygula,
  2. `int startFrame = Time.frameCount;`,
  3. `while (Time.frameCount < startFrame + minWaitFrames) yield return null;` (varsayılan `minWaitFrames = 3`),
  4. `yield return new WaitForEndOfFrame();`,
  5. `ScreenCapture.CaptureScreenshotAsTexture()` → PNG (`EncodeToPNG()`) → **`Screenshots/QaPilot/<test>_<stamp>.png`** (ASLA `Assets/Screenshots/` değil!).
- Her PNG ile aynı isimde kısa JSON telemetrisi üretilir (`frameCount`, `playerPos`, `yaw`, `pitch`, `activePrompt`, `doorAngleDeg`, `settledBrickCount`, `consoleErrors`).

### Faz QA-4 — `QaScenarioRunner` (İlk 6 Gerçek Oyuncu Regresyon Senaryosu)
1. **Kapıdan Yürü & Aç:** Betonarme kapının 3 m dışından `MoveTo(doorFront)` → `LookAt(door)` → `TapKey(E)` → 1.5 s bekle → `angleDeg > 60°` doğrula → `MoveTo(doorInside)` ile içinden yürü → **taze PNG çek**.
2. **2. Kat Tabliye & Tuğla Kayma:** Merdivenle 2. kata `MoveTo(floor2Center)` → `FiredBrick` bırak → 2 s bekle → `slide < 0.45 m`, `IsSettled == true` doğrula → yere bakıp **taze PNG çek**.
3. **El Arabası + Kapı Ayrımı:** El arabasını kapının yakınına koy → kapıya `LookAt(door)` → `HasAimedWheelbarrow == false` ve kapalı kapı arkasından HUD sızmadığını doğrula.
4. **Kürlenmiş Duvar `[E]` Kilidi:** Duvara `MoveTo` + `LookAt(wall)` → `TapKey(E)` → duvar parçası eksilmediğini ve kilit mesajının göründüğünü doğrula.
5. **U4 Tuğla Hattı:** `U4_FullBrickAndTileProductionLine` → kalıp/raf/boş ocak önüne yürüyüp `LookAt` + `[E]` + **taze PNG çek**.
6. **Betonarme `0→10`:** Canlı demo → `sawCuring == true`, `fwFinal == 0`, `dyn == 0`, `BBOX <= 9.5 × 9.5 m` + **taze ön/yan/iç PNG çek**.

### Faz QA-5 — `QaExternalAiBridge` (Opsiyonel Tak-Çıkar Hızlı Yapay Zeka Köprüsü)
Standart JSON protokolü (oyun kodu hiçbir modele bağımlı değildir):
- **Gözlem (Oyun → AI):**
  ```json
  { "frame": 12450, "pos": [-8.7, 99.5, 2.0], "yaw": -36.0, "pitch": 4.2, "moveState": "Arrived", "prompt": "BILEŞIK KAPI (0°)", "nearby": [{"kind":"HingedDoor","dist":1.8,"open":false}], "screenshotPath": "Screenshots/QaPilot/step_04.png" }
  ```
- **Aksiyon (AI → Oyun):**
  ```json
  { "cmd": "MoveTo", "target": [-7.2, 99.5, -1.5], "captureAfter": true }
  ```
  Desteklenen komutlar: `MoveTo`, `LookAt`, `TapKey`, `HoldKey`, `ReleaseAll`, `SelectSlot`, `Capture`, `RunScenario`.

---

## 4. Test ve Doğrulama Matrisi (`T01..T10`)

| Test | Katman | Beklenen Sonuç |
| :--- | :--- | :--- |
| `T01` | `.NET 10` | `QaClickToMoveGridPathfinder` açık alanda en kısa düz yolu bulur (`0 B` GC). |
| `T02` | `.NET 10` | Kapalı kapı / duvar önünde `BlockedByWallOrClosedDoor` döner (duvardan geçmez). |
| `T03` | `.NET 10` | 2.5B merdiven hücreleriyle zemin → 2. kat yolu bulunur. |
| `T04` | `.NET 10` | Yol düzleştirme (*string-pulling*) zikzakları temizler. |
| `T05` | PlayMode | `QaInputVirtualizer` pasifken oyuncu kontrolü değişmez. |
| `T06` | PlayMode | `MoveTo(doorFront)` ışınlanmadan `<= 0.45 m` hassasiyetle varır. |
| `T07` | PlayMode | `LookAtWorldPoint` bir sonraki `Update()` sonrasında açı kaybetmez. |
| `T08` | PlayMode | `QaFrameSyncedCapture` `frameAfter >= frameBefore + 3` garantisiyle taze PNG üretir (`Assets/Screenshots` yok!). |
| `T09` | PlayMode | 6 regresyon senaryosunun tamamı (`Senaryo 1..6`) `PASS` verir. |
| `T10` | Hijyen | Unity `0 Error / 0 Warning`, `verify-delivery.ps1` `EXIT=0`, `6` dondurulmuş akışkan dosyası `0 diff`. |
