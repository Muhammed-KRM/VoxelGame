# DOK2 — Mevcut Kod Debug ve Akış Raporu: UI, Ayarlar, Kayıt ve Online Altyapı Gerçeklik Denetimi

> **Doküman Ailesi (4'lü Mühendislik Paketi — `giris-menusu-ve-buyuk-olcekli-online-altyapi`)**
> 1. **[DOK1 — Hedef ve Gereksinim Dokümanı](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** *(Biz Ne Yapmak İstiyoruz?)*
> 2. **[DOK2 — Mevcut Kod Debug ve Akış Raporu (Bu Doküman)](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** *(Şu Anki Sistem Nasıl Çalışıyor?)*
> 3. **[DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** *(Başkaları Nasıl Yapmış?)*
> 4. **[DOK4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** *(Nasıl Geliştireceğiz?)*

---

## 1. Yönetici Özeti ve Mevcut Mimari Haritası

Bu rapor, `d:\oyun` deposundaki mevcut kod tabanının **salt-okunur satır bazlı teknik denetimine** dayanmaktadır (Devir `#120` tabanı). Özet bulgular dört kritik gerçeği ortaya koymaktadır:

1. **Sıfır Ana Menü / Tek Sahne Monolit Açılışı:** [EditorBuildSettings.asset](file:///d:/oyun/ProjectSettings/EditorBuildSettings.asset#L7-L10) içinde yalnızca **1 sahne** (`Assets/Scenes/StratocraftStage1Showcase.unity`) kayıtlıdır. Oyun açıldığı anda [Stage1InteractivePlayController.Start()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1669-L1723) çalışır, tek sabit kayıt yolunu açar ve imleci kilitleyerek (`CursorLockMode.Locked`, [L1722](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1722)) oyuncuyu sıfır menü ve sıfır dünya ayarıyla doğrudan FPS sahnesine bırakır.
2. **Boş `UI/` Klasörü ve `%100` IMGUI (`OnGUI`) Yığını:** `Assets/_Stratocraft/UI/` klasörü **tamamen boştur (`0` dosya**, yalnızca `UI.meta` mevcuttur). [Packages/manifest.json](file:///d:/oyun/Packages/manifest.json#L16-L27) içinde `com.unity.ugui: 2.6.0` ([L16](file:///d:/oyun/Packages/manifest.json#L16)), `com.unity.modules.imgui: 1.0.0` ([L22](file:///d:/oyun/Packages/manifest.json#L22)) ve `com.unity.modules.uielements: 1.0.0` ([L27](file:///d:/oyun/Packages/manifest.json#L27)) kurulu olmasına rağmen kod tabanında **`0` adet `UIDocument`, `VisualElement`, `PanelSettings`, `Canvas` veya `UnityEngine.UI` kullanımı** vardır. Tüm arayüz `16+` dosyaya yayılmış `OnGUI()` çağrılarından ibarettir.
3. **Sıfır Soket I/O ve Kısmi/Taslak `Networking/` Klasörü:** [Packages/manifest.json](file:///d:/oyun/Packages/manifest.json#L10-L11) içinde `com.unity.netcode: 6.6.0` ve `com.unity.entities: 6.6.0` kurulu olmasına rağmen `Assets/_Stratocraft/Networking/` altında yalnızca **3 `.cs` dosyası** bulunur; **`0` soket I/O, `0` Transport, `0` GhostComponent, `0` RPC ve `0` uzak oyuncu replikasyonu** mevcuttur.
4. **Karışık ve Eksik Kalıcılık (Settings + Save Slots):** İstemci tercihleri ile dünya zorluk kuralları [Stage1GameSettings](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L17-L263) statik sınıfında ve tek bir global `PlayerPrefs` deposunda iç içe geçmiş durumdadır; 6 performans ayarı hiç kaydedilmemekte, kayıt dizini tek bir sabit klasöre (`StratocraftStage1Save`) sabitlenmekte ve [GameRuntimeOptions](file:///d:/oyun/Assets/_Stratocraft/Core/Config/GameRuntimeOptions.cs#L19-L65) / [EnvLoader](file:///d:/oyun/Assets/_Stratocraft/Core/Config/EnvLoader.cs#L59-L88) runtime UI/oyun döngüsüne bağlanmamaktadır.

---

## 2. Mevcut Açılış ve Çalışma Zamanı Akış Diyagramı

Aşağıdaki diyagram, oyunun şu anda başlangıçtan ilk oynanış karesine ve ağ/UI döngüsüne kadar izlediği gerçek çağrı zincirini göstermektedir:

```mermaid
flowchart TD
    A["Unity Başlatma\nEditorBuildSettings: tek sahne\nStratocraftStage1Showcase.unity"] --> B["SinglePlayerNetCodeBootstrap.Initialize\n(L35-L46)"]
    B -->|"Normal SP: false"| C["CreateLocalWorld()\nNetCode Server/Client BASTIRILDI (L44)"]
    B -->|"UNITY_SERVER / Batch / Test"| D["base.Initialize()\nBoş NetCode Worlds (0 sistem!)"]
    C --> E["Stage1InteractivePlayController.Start()\n(L1669-L1723)"]
    E --> F["Stage1GameSettings.EnsureLoaded()\nGlobal PlayerPrefs (6 bayrak EKSIK!)\n(ESC:L93-L135)"]
    F --> G["InitializePersistenceAndTelemetry()\nSabit yol: StratocraftStage1Save\nsession_streaming_v3 SILINIR (L11075-L11110)"]
    G --> H["EnsureChunksInitialized() & Start Loops\nActiveNetworkTopology = Singleplayer sabit\nCursor.lockState = Locked (L1722)"]
    H --> I["Update() Girdi Merdiveni\n(L6581-L6874)\nESC / Tab / F1-F12 / Rebind OR bug"]
    H --> J["OnGUI() Tek Giriş Noktası\n(L11580-L11609)\n16+ dosyada IMGUI dağıtımı"]
    H --> K["Atmosfer AOI Loopback\n(L13147-L13168)\nEncodeDeltaPacket -> yerel tampon\n0 soket gönderimi!"]
```

### Adım Adım Çağrı ve Veri Akışı Özeti
1. **ECS Bootstrap Bastırması:** [SinglePlayerNetCodeBootstrap.Initialize](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L35-L46) `ClientServerBootstrap` sınıfını geçersiz kılar. [ShouldUseNetCodeClientServerWorlds()](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L60-L146) normal oyunda `false` döner ve yalnızca yerel ECS dünyası (`CreateLocalWorld`, [L44](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L44)) yaratılır. `EnableMultiplayerNetCodeWorlds` özelliği ([L27](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L27)) proje içinde hiçbir çalışma zamanı akışı tarafından `true` yapılmaz.
2. **Doğrudan Sahneye Giriş:** [Stage1InteractivePlayController.Start()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1669-L1723) sırasıyla `GlbVoxelKitTemplateBank.PrewarmOnMainThread()`, `EnsureModRegistryAndSurfaceResolverWired()`, `Stage1GameSettings.EnsureLoaded()` ([L1675](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1675)), `InitializePersistenceAndTelemetry()` ([L1680](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1680)), `EnsureChunksInitialized()` ([L1682](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1682)) çağırır ve [L1722](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L1722)'de imleci kilitleyerek doğrudan FPS kontrolünü verir.
3. **Ayarlar & Zorluk Başlatma:** [Stage1GameSettings](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L36-L37) `ActiveNetworkTopology = NetworkTopologyMode.Singleplayer` ve `IsLocalServerOrHostAuthority = true` değerlerini sabit kodlar.
4. **Tek Girişli `OnGUI()` Çizimi:** [Stage1InteractivePlayController.OnGUI()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11580-L11591) her karede [OnGUIInner()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11593-L11610) üzerinden `16+` kontrolcüdeki `GUI.Box / Label / Button / DrawTexture` metotlarını çağırır.

---

## 3. Mevcut UI Yığını (`100% IMGUI`) ve Etkileşim Hataları Denetimi

### 3.1. `Assets/_Stratocraft/UI/` Boşluğu ve `OnGUI` Dağılımı
`Assets/_Stratocraft/UI/` dizininde hiçbir C# betiği, `.uxml`, `.uss` veya prefab bulunmamaktadır. Mevcut tüm arayüzler `Stage1InteractivePlayController.OnGUI()` ([L11580](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11580)) altından çağrılan IMGUI kodlarından oluşmaktadır:

| Dosya | Yaklaşık `GUI.*` Çağrısı | Rolü |
| :--- | :---: | :--- |
| `Stage1VisualHotbarAndInventoryUi.cs` | `98` | Hotbar, 3B çanta, yaratıcı katalog, hayati değer çubukları, toast |
| `Stage1InteractivePlayController.cs` | `55` | Ana `OnGUI` girişi, ölüm ekranı, takvim, kılıç/hava/etkileşim bannerları |
| `Stage1SurvivalRecipeBookUi.cs` | `46` | Tarif kitabı sekmeleri ve üretim listesi |
| `Stage1EscapeMenuAndSettingsController.cs` | `38` | ESC menüsü ve 4 sekmeli canlı ayarlar ekranı |
| `InGameModStudioController.cs` | `35` | Oyun içi mod stüdyosu paneli |
| `Stage1TimberBlueprintPlannerController*.cs` | `23` | Şantiye planlama ve BOM sağ üst HUD kutusu |
| `Stage1TimberPlacementPreviewController.cs` | `13` | Ahşap/duvar yerleştirme önizleme ipuçları |
| `Stage1StoneKnappingController.cs` | `11` | Taş yontma mini-oyunu ve başlık toplama düğmesi |
| Diğer 8 kontrolcü *(Kamp ateşi, Ocak, El arabası, Arena vb.)* | `~35+` | Bağlamsal etkileşim bannerları ve savaş HUD'ları |

### 3.2. Kritik UI, Girdi ve Modal Hataları (`P0`)

| Kod | Sorun | Dosya ve Satır | Kök Neden |
| :--- | :--- | :--- | :--- |
| **DBG-UI-01** | **`LastFeedbackText` %100 Sessiz (Hiç Çizilmiyor)** | [Stage1MatterCrystalAndMiningController.cs:132](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs#L132) | Yüzlerce etkileşim (`[E]` kapı/şömine/yatak/tezgah, eksik tarif malzemesi, `[F1]/[F3]/[F4]/[F6]/[K]` bildirimleri, ESC geçişleri) `LastFeedbackText` alanına yazar; ancak hiçbir `OnGUI()` metodu bu alanı okuyup ekrana çizmez. |
| **DBG-UI-02** | **Mod Studio & Taş Yontma Tıklama/İmleç Tuzakları** | [Stage1InteractivePlayController.cs:11595-11609](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11595-L11609), [L6760-6767](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6760-L6767), [L11933](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11933), `Stage1StoneKnappingController.cs:1076` | `anyInteractiveModalOpen` (`L11595`) `_stoneKnappingCtrl.IsBusy` ve `IsDownedBleedOut` durumlarını içermez; `L11606` `Repaint` dışı tıklama olaylarını yutar (`[R] PES ET` ve taş yontma butonu çalışmaz). `L6760` sol-tık imleç kilitlemesi `_modStudioCtrl.IsOpen`, `_stoneKnappingCtrl.IsBusy` ve `_isPlayerDeathScreenOpen` kontrollerini unuttuğu için Mod Studio içinde tıklayınca imleç anında gizlenip kilitlenir. |
| **DBG-UI-03** | **Korumasız Dünya Yıkan Debug Tuşları** | [Stage1InteractivePlayController.cs:6825-6874](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6825-L6874) | Survival modunda `[F4]`/geliştirici koruması olmadan `[F7]` (`L6874`) sıfır onayla dünya tohumunu silip yeniden üretir, `[F9]` (`L6872`) oyuncunun kendi uzvunu koparır, `[F10]` (`L6850`) düellocu NPC çağırır, `[F11]` (`L6864`) tipi/volkanik ısı zorlar, `[F12]` (`L6867`) kıtalararası ışınlar, `[F8]` (`L6845`) kılıç yoksa Mod Studio açar. |
| **DBG-UI-04** | **Modal Girdi ve Hareket Sızıntıları (`ESC/Tab/WASD`)** | [Stage1InteractivePlayController.cs:6581-6631](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6581-L6631), [L6659-6768](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L6659-L6768), [L4309-4319](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L4309-L4319), [L5123](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L5123); [ESC:L370,383](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L370-L384) | `ESC` merdiveni `_unifiedRadialWheel.IsOpen` ve `_architectSiteCamera.IsOverheadActive` durumlarını atlar; ESC kapanınca altında açık başka modal olsa bile imleci körü körüne kilitler. `[F1]/[F3]/[F4]/[Tab]/[F5]` tuşları `if (_escapeMenuCtrl.IsMenuOpen \|\| _recipeBookUi.IsOpen) return;` (`L6768`) korumasından **önce** çalışır. `menuOpen` (`L4309`) `_isBodyInspectMode` ve `IsCreativeCatalogOpen` durumlarını unuttuğu için katalog/vücut inceleme açıkken `WASD`/Sprint/Prone sızar. |
| **DBG-UI-05** | **Zorluk ve Barışçıl Ayarının Sessizce Ezilmesi** | `Stage1CreatureSimulationBridge.cs:1466-1471`; [ESC:L197](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L197), [L836](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L836) | `DifficultyPreset != 0` olduğunda `effectiveAggroMult = Mathf.Max(1.0f, rawAggroMult)` sıkıştırması çalışır. Hem **Kolay** (`0.70f`) hem de kullanıcının elle `0.00x (BARIŞÇIL)` yaptığı **Özel** (`DifficultyPreset = 5`) ayar sessizce `1.0f`'e geri zorlanır. |

### 3.3. HUD Çakışmaları, Sabit Çözünürlük ve Eksik Ses Altyapısı (`P1` / `P2`)
- **Nişangah Banner Yığılması (`Screen.height * 0.56f`):** Dört ayrı kontrolcü karşılıklı dışlama (mutual exclusion) olmadan aynı `y` koordinatına çizer: `Stage1InteractivePlayController.cs:15776` (hava, `w=720`), `Stage1CampfireAndCookingController.cs:1674` (`w=640`), `Stage1BloomeryAndForgingController.cs:3182` (`w=580`), `Stage1WheelbarrowController.cs:803,813` — üstelik `1280×720` çözünürlükte `_cachedInteractionPromptString` (`L11781`) ve `_wsHudVisible` (`L11854`) ile üst üste biner.
- **Eksik `hudInteractionBlocked` Koruması:** `Stage1InteractivePlayController.cs:11967-11972` `_modStudioCtrl.IsOpen`, `_isBodyInspectMode` ve `_unifiedRadialWheel.IsOpen` durumlarını dışarıda bırakır; dünya ipuçları, takvim rozeti (`L12008`) ve halat/kereste ipuçları (`L11982-11997`) Mod Studio ve Radyal Tekerlek üstüne çizilir.
- **Kılıç Bannerı / Vital Çakışması:** `Stage1InteractivePlayController.cs:12034` (`840×44`, `Screen.height - 174f`) oksijen/duruş çubukları aktifken `DrawVitalsHudBars` (`Stage1VisualHotbarAndInventoryUi.cs:2821,4940-4958`) ve `CarryRejectToast` (`L2828`, `screenH * 0.64f`) ile çakışır.
- **Sabit `1920px` Arena HUD Varsayımı:** `Stage1CombatFeedbackAndArenaBridge.cs:1098,1112` çözünürlükten veya F3'ün açık olup olmamasından bağımsız `if (boxX < 1090f && boxY < 184f)` kontrolü yapar.
- **Kısıtlı Ses Altyapısı ve Ölü `AmbientVolume`:** Yalnızca 5 dosyada prosedürel `AudioClip` çalınır (kılıç, kamp ateşi, ocak/örs, mağara uyarısı, gök gürültüsü `L15851`). Ayak sesi, zıplama, su, madencilik, inşaat/çekiç, kapı, canlı sesi ve rüzgar/yağmur döngüsü yoktur; `AmbientVolume` yalnızca gök gürültüsünü ölçekler (`L15888`), kamp ateşi (`L1625,1648`) ve ocak (`L3061-3154`) `CombatSfxVolume` değerini yok sayar.

### 3.4. Kırık Tuş Yeniden Atama ve Tuş Çakışmaları
- **Eski Varsayılan Tuşlar Hiç Kaldırılmıyor:** Yeniden atanan `Stage1GameSettings.Key*` alanları pek çok kontrolcüde sabit varsayılan tuşla `||` (OR) bağlanmıştır (`Stage1InteractivePlayController.cs:5648,6753,6787`; `Stage1PlayerMovementBridge.cs:4315`; `Stage1DirectionalCombatBridge.cs:2445,2447`; `Stage1CampfireAndCookingController.cs:928`; `Stage1CreatureSimulationBridge.cs:2014`; `Stage1HolsterAndBackpackController.cs:1031,3547`; `Stage1MatterCrystalAndMiningController.cs:529`). Kullanıcı tuşu değiştirse bile eski tuş çalışmaya devam eder.
- **`[F5]` Çift Bağlama Çakışması:** `[F5]` hem Tarif Kitabı 4. sekmesi (`Stage1SurvivalRecipeBookUi.cs:362`) hem Kamera Geçişi (`Stage1InteractivePlayController.cs:6753`) için aynı anda bağlıdır.
- **Rebind Döngüsünde Kare Başı GC Tahsisi:** [Stage1EscapeMenuAndSettingsController.cs:319](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L319) tuş beklenirken her karede `foreach (KeyCode kc in Enum.GetValues(typeof(KeyCode)))` çağırarak yönetilen dizi tahsis eder (0 B/kare kuralına aykırı).
- **Eksik Kontroller Rehberi:** [Stage1EscapeMenuAndSettingsController.cs:1003-1029](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L1003-L1029) `[N]` planlayıcı, `[F2]` şantiye kiti, `[F8]` Mod Studio ve `[K]` söküm tuşlarını listelemez; `[Tab]` (`L6685-6707`) elde kalas/tuğla/beton varken sessizce çanta yerine ızgara/sıra yardımcısına dönüşür.

---

## 4. `Stage1GameSettings`, Kalıcılık ve Kayıt Yuvası Eksikleri

### 4.1. Kaydedilmeyen 6 Performans Ayarı
[Stage1GameSettings](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L72-L78) sınıfında tanımlanan şu 6 performans bayrağı, ne [EnsureLoaded()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L93-L135) içinde okunmakta ne de [SaveToPrefs()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L143-L179) içinde kaydedilmektedir:
1. `EnableSubChunkPartialMeshing` ([L73](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L73))
2. `EnableUndergroundCaveCulling` ([L74](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L74))
3. `EnableDistantHorizonLod` ([L75](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L75))
4. `EnableBurstAndAsyncBakeMesh` ([L76](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L76))
5. `EnableFlowFieldAndSpatialBoids` ([L77](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L77))
6. `EnableViewConeChunkStreaming` ([L78](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L78))

### 4.2. İstemci Ayarı ile Dünya Kuralının Birbirine Karışması
[Stage1GameSettings](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L24-L71) hem yerel istemci ayarlarını (`MouseSensitivity`, `CameraFieldOfView`, `MasterVolume`, `Key*`) hem de dünya/sunucu kurallarını (`DifficultyPreset`, `Creature*Multiplier`, `EnableEnvironmentalEffects`, `TimeScaleMultiplier`, `MiningSpeedMultiplier`, `StaminaDrainMultiplier`) tek global `PlayerPrefs` anahtar setinde saklar. Bu nedenle:
- Farklı kayıtlı dünyaların farklı zorluk/hayatta kalma kurallarına sahip olması imkansızdır.
- Çok oyunculu bir sunucudan gelen kural seti yerel tek oyunculu `PlayerPrefs` ayarlarını ezer.
- [Stage1EscapeMenuAndSettingsController.cs:843-845](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L843-L845) notunda açıkça görüldüğü üzere oyuncu açlık/susuzluk tüketimi bu aşamada pasif tutulmuştur ve dünya oluşturma kuralına bağlı değildir.

### 4.3. Tek Sabit Kayıt Dizini ve Kopuk `GameRuntimeOptions`
- [InitializePersistenceAndTelemetry()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11096-L11110) kayıt kökünü tek bir sabit yola (`Path.Combine(Application.persistentDataPath, "StratocraftStage1Save")`, [L11099](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11099)) bağlar. Çoklu dünya yuvası (`saves/<world_id>/`), `world_meta.json`, `world_rules.json` veya yedekleme/silme akışı yoktur.
- [CreateFreshSessionStreamingStore()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11073-L11094) her oturum açılışında `session_streaming_v3` dizinini siler ([L11078-L11081](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11078-L11081)); kalıcı dünya yükleme yalnızca manuel `[Shift+F9]` / ESC butonuna bağlıdır.
- [PopulateRegionStoreSeedBaseline()](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11067-L11071) kendisine geçirilen `worldSeed` parametresini `_ = worldSeed;` ([L11069](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11069)) diyerek çöpe atar ve statik `StratocraftFloatingIslandWorldGen.ActiveWorldSeed` alanını okur.
- [GameRuntimeOptions](file:///d:/oyun/Assets/_Stratocraft/Core/Config/GameRuntimeOptions.cs#L19-L65) (`WorldSeed`, `SaveDirectory`, `ServerMode`, `NetcodePort=7777`, `VoxelStreamPort=7778`, `MaxPlayers=64`, `AdminApiKey`, `ContractSigningSecret`, `AllowCustomItemDesign`, `SingleplayerDungeonHpCap`) ve [EnvLoader.LoadOptions()](file:///d:/oyun/Assets/_Stratocraft/Core/Config/EnvLoader.cs#L59-L88) tanımlı olmasına rağmen oyun içi sahne/UI tarafından hiç yüklenmez ve hiçbir soket dinleyicisine bağlanmaz.

---

## 5. `Assets/_Stratocraft/Networking/` ve Online Altyapı Gerçeklik Denetimi

### 5.1. Paketler vs. Gerçek Assembly İçeriği
- [Packages/manifest.json:10-11](file:///d:/oyun/Packages/manifest.json#L10-L11): `com.unity.netcode: 6.6.0` ve `com.unity.entities: 6.6.0` kurulu.
- [Stratocraft.Networking.asmdef:1-21](file:///d:/oyun/Assets/_Stratocraft/Networking/Stratocraft.Networking.asmdef#L1-L21): `Stratocraft.Core`, `Stratocraft.Voxel`, `Unity.Collections`, `Unity.Entities`, `Unity.Mathematics`, `Unity.NetCode` referanslarını içerir; **`Unity.Networking.Transport` referansı yoktur** ve klasörde yalnızca **3 dosya** bulunur:

| Dosya | Satır | Gerçek İşlevi | Çalışma Zamanı Durumu |
| :--- | :---: | :--- | :--- |
| [SinglePlayerNetCodeBootstrap.cs](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L21-L147) | `149` | `ClientServerBootstrap` override: normal SP'de NetCode `ServerWorld`/`ClientWorld` oluşturmayı **bastırır** (`CreateLocalWorld`, [L44](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L44)). Yalnızca `UNITY_SERVER`, `isBatchMode`, `-runTests/-multiplayer/-dedicatedServer`, `EnableMultiplayerNetCodeWorlds` veya NUnit/TestRunner'da aktif olur ([L60-L145](file:///d:/oyun/Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs#L60-L145)). | `EnableMultiplayerNetCodeWorlds` runtime'da hiç `true` yapılmaz; `-dedicatedServer` yalnızca **boş** NetCode dünyaları açar. |
| [SpatialAoiAndSwarmNetSystem.cs](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L15-L150) | `151` | Saf veri yapısı ve statik yardımcılar: `SwarmAnchorNetPacket` (`14 B`, [L15-L48](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L15-L48)), `ShouldReplicateAtTick` (60/20/5/0 Hz @ 25/64/160 m, [L52-L80](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L52-L80)), `PackVisualEquipmentMask64` ([L87-L105](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L87-L105)), `ShouldReplicateAtmosphereAoiAtTick` (1 Hz, [L114-L117](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L114-L117)), `CanModifyTimeScale` ([L125-L149](file:///d:/oyun/Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L125-L149)). | `SwarmAnchorNetPacket` ve `PackVisualEquipmentMask64` **`0` çalışma zamanı çağırıcısına** sahiptir! (`ShouldReplicateAtTick` yalnızca `CreatureAiAndOffScreenDesTests.cs:243-244` testinde çağrılır.) |
| [AtmosphereAoiSyncPacket.cs](file:///d:/oyun/Assets/_Stratocraft/Networking/AtmosphereAoiSyncPacket.cs#L14-L418) | `419` | `NetworkTopologyMode` enum ([L14-L21](file:///d:/oyun/Assets/_Stratocraft/Networking/AtmosphereAoiSyncPacket.cs#L14-L21)) + `9×9` (`81` hücre) sıfır-GC `AtmosphereAoiSyncPacket` delta kodlayıcı/çözücü (`<= 456 B/pkt`, [L157-L418](file:///d:/oyun/Assets/_Stratocraft/Networking/AtmosphereAoiSyncPacket.cs#L157-L418)). | Yalnızca yerel tampona kodlanır; hiçbir ağ soketine yazılmaz. |

### 5.2. Hayalet (Eksik) Dosyalar ve Ölü Runtime Çağrıları
- **Eski Raporlarda Geçen Ancak Diskte Bulunmayan Dosyalar:** `docs/PERFORMANS_RAPORU_2_CANLI_AI_SURU_VE_ONLINE_ANALIZI.md:18,72` içinde bahsedilen `Assets/_Stratocraft/Runtime/Netcode/`, `AuthoritativeCombatTickSystem.cs`, `GhostDistanceImportanceConfig.cs` ve `GhostSnapshotDeltaCompressor.cs` dosyaları `Assets/` altında **mevcut değildir** (yalnızca `Assets/_Stratocraft/Core/Math/FixedPointQ20_12.cs` mevcuttur).
- **Mevcut Runtime Çağırıcılarının Gerçek Durumu (`0` Soket I/O):**
  - [Stage1EscapeMenuAndSettingsController.cs:36-43,854-856](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs#L854-L856): Yalnızca `CanModifyTimeScale` ile UI kilidini kontrol eder; topoloji `Singleplayer` sabitlidir.
  - [Stage1InteractivePlayController.cs:13147-13169](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13147-L13169): `ShouldReplicateAtmosphereAoiAtTick` true olduğunda `AtmosphereAoiSyncPacket.EncodeDeltaPacket` çıktısını `_aoiWirePacketBuffer` dizisine yazar ([L13149](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13149)), ancak bu tamponu hiçbir ağ katmanına göndermez. Hemen altındaki `if (ActiveNetworkTopology == NetworkTopologyMode.RemoteClient ...)` ([L13159-L13168](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13159-L13168)) kolu yerel döngüde ölü koddur.

---

## 6. Dört Online Modun Önündeki Somut Mimari Engeller (Gap Matrisi)

| Mod | Mevcut Çalışan Temel | Önündeki Somut Eksikler (Blokerler) |
| :--- | :--- | :--- |
| **(A) Ayarlı Tek Oyunculu** | Yerel voksel, inşaat, fizik, atmosfer ve `.sregion` V3 + `rigid_timber_v4` kayıt motoru çalışıyor. | 1) Ana Giriş Menüsü ve sahne geçişi yok.<br>2) Çoklu kayıt yuvası (`saves/<world_id>/`), `world_meta.json`, `world_rules.json` yok.<br>3) ARK tarzı 6 sekmeli dünya oluşturma / ölüm-ganimet (1/2/3) / kalkan kuralları yok.<br>4) `GameRuntimeOptions` ve `WorldRulesConfig` oyun döngüsüne bağlı değil.<br>5) `Stage1GameSettings` 6 bayrağı kaydetmiyor, rebind kırık, aggro `1.0x`'e eziliyor. |
| **(B) Arkadaşlarla Listen-Server (`2–16p`)** | `SpatialAoiAndSwarmNetSystem` ve `AtmosphereAoiSyncPacket` ikili yardımcıları mevcut. | 1) `INetworkTransport` / gerçek UDP soket, el sıkışma, şifre, LAN broadcast, davet kodu ve NAT/Relay katmanı yok.<br>2) Oyuncu kayıt defteri (Player Registry) ve uzak oyuncu avatar/ekipman (`PackVisualEquipmentMask64`) replikasyonu yok; `Stage1InteractivePlayController` (`19.976` satır) tek-oyunculu `MonoBehaviour` monoliti (`_holsterCtrl`, `_movementBridge`, `_combatBridge`, `_miningCtrl`, `_creatureBridge`, `_voxelController`, `_rigidTimberBridge`).<br>3) İstemci tahmini (prediction), snapshot interpolasyonu ve 240 Hz melee gecikme telafisi yok.<br>4) Voxel chunk delta, rijit yapı/çökme ve sıvı replikasyonu yok.<br>5) Kalıcı `STATE_OFFLINE_SLEEPING` uyuyan beden ve UUID bazlı oyuncu kaydı yok. |
| **(C) Genel / Dedicated Sunucu (`64–200p`)** | `EnvLoader` + `GameRuntimeOptions` `.env` okuyucusu ve `-dedicatedServer` bootstrap bayrağı var. | **(B)'deki tüm eksikler ARTI:**<br>1) Başlıksız (headless) otoriter sunucu simülasyon döngüsü ve `ServerConfig.json` başlatıcısı yok (`SinglePlayerNetCodeBootstrap.cs:62,81` yalnızca boş NetCode dünyası açar).<br>2) `VoxelStreamPort=7778` üzerinden LZ4/RLE chunk akışı yok.<br>3) Sunucu otoriter anti-hile/CAS doğrulaması, `AdminApiKey` yönetimi, Sunucu Tarayıcısı (ping probe + liste) ve Zero-Trust mod SHA-256 doğrulama akışı yok. |
| **(D) Yüzlerce / Binlerce Oyunculu Klan Savaşları & Afetler (`200–1.000+p`)** | `FixedPointQ20_12` ve `SwarmAnchorNetPacket` (`14 B`) çekirdek yapı taşları mevcut. | **(B)+(C)'deki tüm eksikler ARTI:**<br>1) `com.unity.netcode 6.6.0` kurulu olmasına rağmen **`0` adet** `GhostComponent` / `GhostDistancePartitioningSystem` / `GhostDistanceImportance` ECS tanımı var (`PERFORMANS_RAPORU_4:267-273`).<br>2) Canlı köprüsü darboğazları (`PERFORMANS_RAPORU_2:11-15,52-70`): canlı başına `12–16` çocuk `GameObject`, $O(N^2)$ boids, main-thread `16.384` hücreli A* kopyası (Burst 3D Flow-Field + Spatial Hash + GPU Instancing/VAT gerekiyor).<br>3) `512×512 m` `ZoneTile` uzamsal parçalama (sharding) ve 4-renk dama tahtası tick yöneticisi yok.<br>4) Faz 3+ klan çiti, savaş totemi, kuşatma mürettebatı, 75 ritüel bataryası CAS kilidi ve 12 küresel afet sunucu sistemleri henüz inşa edilmedi. |

---

## 7. Teknik Borç Özet Tablosu ve `DOK3` / `DOK4` Girdileri

Aşağıdaki özet matris, bu dokümanda tespit edilen her teknik borcun [DOK1](./DOK1_HEDEF_VE_GEREKSINIMLER.md) kabul kriterleriyle ve [DOK3](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) / [DOK4](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) çözüm planlarıyla birebir izlenebilirliğini sağlar:

| Borç ID | Şiddet | Konum (`Dosya:Satır`) | Kısa Özet | İlgili `DOK1` Kriteri |
| :---: | :---: | :--- | :--- | :---: |
| `DBG-BOOT-01` | **P0** | `EditorBuildSettings.asset:7-10`, `Stage1InteractivePlayController.cs:1669-1723` | Ana menü yok; tek sahne doğrudan kilitli imleçli FPS'e giriyor | `UI-NET-AK-01`, `AK-20` |
| `DBG-UI-00` | **P0** | `Assets/_Stratocraft/UI/` (boş), `Stage1InteractivePlayController.cs:11580` | `0` modern UI dosyası; `%100` IMGUI `16+` dosyaya dağılmış | `UI-NET-AK-01..03`, `AK-28` |
| `DBG-UI-01` | **P0** | `Stage1MatterCrystalAndMiningController.cs:132` | `LastFeedbackText` ekranda hiç çizilmiyor | `UI-NET-AK-21` |
| `DBG-UI-02` | **P0** | `Stage1InteractivePlayController.cs:6760-6767,11595-11609` | Mod Studio / Knapping / Downed tıklama ve imleç kilitleme tuzağı | `UI-NET-AK-03` |
| `DBG-UI-03` | **P0** | `Stage1InteractivePlayController.cs:6825-6874` | `[F7]` dünya silme ve `[F9..F12]` Survival'da korumasız | `UI-NET-AK-19` |
| `DBG-UI-04` | **P0** | `Stage1InteractivePlayController.cs:4309,5123,6581-6768`, `ESC:370,383` | Modal girdi (`ESC/Tab/F4/F5`) ve `WASD` hareket sızıntıları | `UI-NET-AK-03`, `AK-20` |
| `DBG-UI-05` | **P0** | `Stage1CreatureSimulationBridge.cs:1466-1471`, `ESC:197,836` | Kolay (`0.70x`) ve Özel Barışçıl (`0.00x`) aggro `1.0x`'e eziliyor | `UI-NET-AK-09` |
| `DBG-UI-06` | **P1** | `Stage1InteractivePlayController.cs:11967,12034,15776`, `Arena:1098,1112` | `0.56f` banner yığılması, kılıç/vital ve sabit `1920px` çakışması | `UI-NET-AK-02`, `AK-21` |
| `DBG-CFG-01` | **P1** | `Stage1EscapeMenuAndSettingsController.cs:73-78,93-179,319` | 6 performans bayrağı kaydedilmiyor; `OR` kırık rebind + GC tahsisi | `UI-NET-AK-16`, `AK-17`, `AK-28` |
| `DBG-SAVE-01` | **P0** | `Stage1InteractivePlayController.cs:11067-11110`, `GameRuntimeOptions.cs:19-65` | Tek sabit kayıt yolu, `worldSeed` yutuluyor, `WorldRulesConfig` yok | `UI-NET-AK-04..08` |
| `DBG-NET-01` | **P0** | `Assets/_Stratocraft/Networking/*` (3 dosya), `manifest.json:10` | `0` soket I/O, `0` Transport, `0` Ghost/RPC, `SinglePlayerNetCodeBootstrap` bastırması | `UI-NET-AK-10..15`, `AK-22..24` |
| `DBG-NET-02` | **P0** | `Stage1InteractivePlayController.cs:13147-13168`, `SpatialAoiAndSwarmNetSystem.cs` | Atmosfer AOI yerel ölü tampon; `SwarmAnchorNetPacket`/`EquipmentMask64` 0 çağırıcı | `UI-NET-AK-24..27` |
| `DBG-NET-03` | **P1** | `PERFORMANS_RAPORU_2:11-15,52-70`, `PERFORMANS_RAPORU_4:267-273` | Canlı köprüsü `12–16` GO / $O(N^2)$ boids / `0` ZoneTile sharding (MMO bloker) | `UI-NET-AK-25`, `AK-28` |

> **Sonraki Adım:** Bu denetimin ortaya koyduğu UI yığını kararı (`UI Toolkit` vs `uGUI` vs `IMGUI`), büyük ölçekli ağ motoru kıyaslaması ve bant/CPU matematiği için **[DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)**; somut dosya/sınıf/paket tasarımları ve uygulama dalgaları için **[DOK4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** dokümanına geçiniz.
