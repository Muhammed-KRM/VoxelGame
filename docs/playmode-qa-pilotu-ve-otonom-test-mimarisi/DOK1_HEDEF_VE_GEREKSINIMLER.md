# DOK1 — Hedef ve Gereksinimler: Modüler PlayMode QA Pilotu ve Otonom Test Mimarisi

> **İlgili Dokümanlar:**
> **DOK1 (Bu Dosya)** · [DOK2 — Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) · [DOK3 — Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) · [DOK4 — Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Amaç (Biz Ne Yapmak İstiyoruz?)

Stratocraft'ta yapılan her mekanik değişikliği ve hata düzeltmesini; dışarıdan kamerayı/pozisyonu ışınlayarak (`transform.position` atayarak) veya eski tampon ekran görüntülerine bakarak değil, **gerçek bir oyuncunun yaptığı gibi yürüyerek, kamerayı çevirerek, kapıları `[E]` ile açıp içinden geçerek, tuğla bırakıp sürtünmesini görerek ve taze çizilmiş ekran görüntüleriyle doğrulayarak** otomatik ve hızlı test edebilmek.

Temel hedef:
- **Ücretsiz ve harici bağımlılıksız:** Zaten projede kurulu olan Unity 6 paketleriyle %100 yerel çalışmak.
- **Modüler (tak-çıkar):** Giriş enjeksiyonu, PoE/LoL tarzı hedefe yürüme, kare-senkronize görüntü yakalama, senaryo motoru ve hızlı dış yapay zeka köprüsünü birbirinden bağımsız 5 modül olarak tasarlamak.
- **Yapay zekayı yormayan üst-seviye kontrol:** *"3 saniye `W`, 2 saniye `D` bas"* gibi kaymaya ve FPS düşüşüne açık zamanlı komutlar yerine **`MoveTo(Vector3 target)`** ("kapının önüne git", "2. kata çık") ve **`LookAt(Vector3 target)`** gibi kararlı komutlar sunmak.

---

## 2. Modüler Mimari (5 Bağımsız Katman)

| Modül | Sorumluluk | Neden Ayrı? |
| :--- | :--- | :--- |
| **Modül 1 — Giriş Enjeksiyon Katmanı (`QaInputVirtualizer` / `IQaInputSource`)** | `W/A/S/D`, `E/F/G/C/K/R/N/B/F2/F4`, `Space/Shift/Ctrl`, `LMB/RMB`, `0..9` slot ve yumuşak `LookAt` / `LookAngles(yaw, pitch)` kamera sinyallerini üretir. | İleride oyuna yeni tuş veya mekanik eklendiğinde yalnızca tek bir aksiyon enum/haritası güncellenir; test senaryoları ve AI köprüsü değişmez. |
| **Modül 2 — PoE / LoL Tarzı Hedefe Yürüme (`QaClickToMoveNavigator`)** | Verilen 3B hedefe (`MoveTo(target)`) ışınlanmadan, gerçek `WASD` + `Space` + `Look` girdilerini sürerek gider. | Zamanlı `W/D` basma FPS düşüşü, rüzgar, taşıma ağırlığı veya küçük engellerde sapar; A* yol bulmalı navigasyon ise kaymayı ve engelleri otomatik düzeltir. |
| **Modül 3 — Kare-Senkronize Görüntü & Telemetri (`QaFrameSyncedCapture`)** | Yeni pozisyon/aksiyon sonrası Unity'nin en az **2 taze kare çizmesini (`WaitForEndOfFrame`)** bekleyip güncel PNG görüntüsü + HUD + pozisyon + fizik özetini döndürür. | `capture_game_view` çağrısının önceki kareyi (bayat framebuffer) döndürmesi bug'ını kalıcı olarak bitirir. |
| **Modül 4 — Senaryo & Regresyon Motoru (`QaScenarioRunner`)** | Tekrarlanabilir, kendi kendini doğrulayan gerçek oyuncu test akışlarını çalıştırır (`PASS`/`FAIL` + sayısal metrik + taze PNG kanıt). | Her düzeltmeden sonra tek komutla aynı 6 kritik akış baştan koşulabilir. |
| **Modül 5 — Hızlı Yapay Zeka Köprüsü (`QaExternalAiBridge`, Opsiyonel)** | JSON durum özeti + taze PNG üretir; tek satırlık JSON aksiyon (`MoveTo`, `LookAt`, `PressKey`, `HoldKey`, `Capture`) kabul eder. | Hem mevcut Antigravity/Gemini ajanına hem de ücretsiz/ucuz hızlı modellere (Gemini Flash-Lite, Groq, Cerebras, yerel Ollama) sonradan tak-çıkar bağlanabilir. |

---

## 3. Neden "3 sn W, 2 sn D" Yerine PoE / LoL Tarzı `MoveTo(target)`?

| Kriter | Zamanlı Tuş (`3 sn W, 2 sn D`) | Hedefe Yürüme (`MoveTo(x, y, z)`) |
| :--- | :--- | :--- |
| FPS dalgalanması (14 → 60 FPS) | Mesafe şaşar, hedef kaçırılır | Konum-tabanlı geri besleme → hedefe tam varır |
| Taşıma ağırlığı / eğim / rüzgar | Hız düştüğü için duvara veya boşluğa sapar | Kalan mesafeye göre yürümeye devam eder |
| Küçük basamak / eşik / açık kapı | Sıkışır, tüm test zinciri bozulur | `0.5 m` 2.5B ızgarada A* + `Space` atlama + kurtarma (`stuck recovery`) |
| Yapay zeka token / karar maliyeti | Her yarım saniyede yön düzeltme gerekir | Tek komut: *"Kapının önüne git"* → oyun motoru halleder |
| Gerçekçilik / Hile | Işınlanma yok ama kırılgan | **Işınlanma YOK:** Gerçek `WASD` + çarpışma + ağırlık fiziğinden geçer |

**Önemli kural:** `QaClickToMoveNavigator` **asla** `transform.position` değiştirerek ışınlama yapmaz. Sadece hedef yönü ve hızı hesaplayıp **Modül 1** üzerinden gerçek `WASD` / `Space` / `Look` girdilerini üretir. Bir kapı kapalıysa veya duvar yolu kesiyorsa bunu hileyle geçmez; **"Yol tıkalı / kapı kapalı"** olarak raporlar.

---

## 4. Kapsam İçi Tuş ve Aksiyon Seti

- **Hareket & Duruş:** `W`, `A`, `S`, `D`, `Space` (Zıpla), `LeftShift` (Koş), `LeftControl` (Çömel), `C` (Kristal / Yüzey hizalama — `Stage1GameSettings`)
- **Etkileşim & İnşa:** `E` (Al/Aç/Etkileş), `Shift+E` (Alternatif/Boşalt), `K` (Sök), `F` (Tekme / Hızlı aksiyon), `G` (Bırak / Savunma), `R` (Döndür/Mod), `N` (3B Ev Planı), `B` (Tarif Kitabı), `LMB`, `RMB`
- **Alet & Test:** `0..9` hotbar yuvaları, `Tab`, `Esc`, `F2` (Test Menüsü), `F4` (Yaratıcı Mod), kamera `LookAt(worldPos)` / `LookAngles(yaw, pitch)`

---

## 5. Zorunlu Kısıtlar ve Güvenlik Sınırları

1. **Oyuncu build'ine sıfır sızıntı:** Tüm QA sınıfları `#if UNITY_EDITOR` veya ayrı Editor-only `Stratocraft.EditorQa.asmdef` içinde yaşar.
2. **Kapalıyken sıfır performans maliyeti:** Pilot pasifken kararlı-durum `0 B/frame` GC Alloc ve `< 0.01 ms/kare` kontrol maliyeti.
3. **Dondurulmuş dosyalar dokunulmaz:** `DEC-05` kapsamındaki 6 sıvı dosyasında **`0 diff`**.
4. **Görsel hijyen:** Ekran görüntüleri asla `Assets/Screenshots/` altına yazılmaz (bellek içi base64 veya `Screenshots/QaPilot/` / `<ArtifactDir>`).
5. **Taşınabilirlik:** Hiçbir kod veya betikte `D:\oyun` veya kullanıcıya özel sabit mutlak yol kullanılmaz.
6. **Bağımsız denetim uyumu:** `Tools/DevGuards/verify-delivery.ps1` `EXIT=0` ve `DEC-01..DEC-05` kuralları birebir korunur.

---

## 6. Kabul Kriterleri (`AK-01..AK-12`)

- **AK-01:** Pilot aktifken `Stage1InteractivePlayController` gerçek `WASD` girişini, `_cameraYaw/_cameraPitch` açılarını ve `E/F/G/C/K/Space/LMB/RMB` tuşlarını **Legacy `Input` ve yeni `Input System` ayrımına takılmadan** işler.
- **AK-02:** Pilot pasifken (`IsActive == false`) normal oyuncu klavye/fare kontrolü %100 aynı çalışır.
- **AK-03:** `MoveTo(target)` hiçbir ışınlama yapmadan gerçek çarpışma, ağırlık ve basamak kurallarından geçerek hedefe `<= 0.45 m` hassasiyetle ulaşır.
- **AK-04:** Kapalı kapı veya duvar yolu kestiğinde `MoveTo` hile yapmaz; `Blocked` durumu ve engel türünü döndürür.
- **AK-05:** 2. kata veya yüksek platforma merdiven/döşeme üzerinden yol bulabilir (2.5B yükseklik geçişi).
- **AK-06:** Sıkışma algılama (`> 1.0 s` boyunca `< 0.15 m` ilerleme) otomatik kurtarma (küçük yan adım + zıplama + yeniden yol bulma) dener; 3 başarısız denemede temiz `Stuck` raporu verir.
- **AK-07:** `CaptureFreshFrame()` en az 2 render edilmiş yeni kare (`Time.frameCount` artışı + `WaitForEndOfFrame`) beklemeden PNG döndürmez.
- **AK-08:** Ekran görüntüleri `Assets/Screenshots/` dışına yazılır veya doğrudan bellek içi döner.
- **AK-09:** Yeni bir tuş veya komut eklemek tek bir `QaActionKind` enum/kaydı ile yapılır; navigasyon ve senaryo çekirdeği değişmez.
- **AK-10:** İlk 6 regresyon senaryosu (`Kapıdan Yürü`, `2. Kat Tuğla Kayma`, `El Arabası + Kapı`, `Kürlenmiş Duvar [E] Kilidi`, `U4 Ocak Hattı`, `Betonarme 0→10`) tek çağrıyla çalışıp `PASS`/`FAIL` + PNG kanıt üretir.
- **AK-11:** Opsiyonel JSON köprüsü (`QaExternalAiBridge`) sabit model bağımlılığı olmadan Gemini/Groq/Cerebras/Ollama ile konuşabilir.
- **AK-12:** Unity 6 `0 Error / 0 Warning` ve `.NET 10` yol bulma birim testleri `%100 PASS` verir.
