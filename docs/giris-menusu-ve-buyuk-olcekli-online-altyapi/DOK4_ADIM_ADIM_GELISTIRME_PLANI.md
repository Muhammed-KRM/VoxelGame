[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Benzer Projeler Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **DOK4: Adım Adım Geliştirme Planı**

---

# DOK4 — Adım Adım Geliştirme Planı: Giriş Menüsü (`feat/main-menu-ui-ux`) ve Büyük Ölçekli Online Ağ Altyapısı (`feat/scalable-online-netcode`)

> **Doküman Ailesi (4'lü Mühendislik Paketi — `giris-menusu-ve-buyuk-olcekli-online-altyapi`)**
> 1. **[DOK1 — Hedef ve Gereksinim Dokümanı](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** *(Biz Ne Yapmak İstiyoruz? — UX Spesifikasyonu, 6 Sekmeli `WorldRulesConfig`, 5 Sekmeli `UserSettingsConfig`, `UI-NET-AK-01..28`)*
> 2. **[DOK2 — Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** *(Şu Anki Sistem Nasıl Çalışıyor? — `DBG-BOOT-01..DBG-NET-03` Kök Neden Denetimi)*
> 3. **[DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** *(Başkaları Nasıl Yapmış? — Unity 6 `UI Toolkit` Kazananı & Saf C# `INetworkTransport` RUDP + `ZoneTile` Kazananı)*
> 4. **[DOK4 — Adım Adım Geliştirme Planı (Bu Doküman)](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** *(Nasıl Geliştireceğiz? — Dosya Ağacı, C# İmzaları, JSON Şemaları, İkili UDP Tel Protokolü ve 200–1.000 Oyuncu Test Matrisi)*

> **DURUM: TASARIM & UYGULAMA PLANI**
> Bu plan iki paralel/sıralı özellik dalı (**`feat/main-menu-ui-ux`** ve **`feat/scalable-online-netcode`**) üzerinde sıfır çakışmayla uygulanacak şekilde kurgulanmıştır. Uygulama boyunca **4 donmuş akışkan dosyası** (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`) **`0 diff`** kalacak; kararlı durum **`0 B/kare` GC Alloc**, **`< 16.0 MB` doku VRAM**, **`< 2.500 MB` RAM** ve **`0 Error / 0 Warning`** bütçeleri her dalgada kalite kapısıyla doğrulanacaktır.

---

## 1. Dal (Branch) Stratejisi, Assembly (`.asmdef`) Sınırları ve Bağımlılık Diyagramı

### 1.1 İki Özellik Dalı ve Birleştirme Sırası

```mermaid
flowchart LR
    subgraph B_UI["Dal 1: feat/main-menu-ui-ux (Dalga UI-1 .. UI-4)"]
        UI1["UI-1: Saf C# Şemalar & Slot Yöneticisi\n(WorldRulesConfig, UserSettingsConfig,\nActionKeybindRegistry, ModalInputAndCursorStack)"]
        UI2["UI-2: UI Toolkit Çekirdeği & Ana Menü\n(StratocraftUiTheme.uss, Canlı 3B Diorama,\nDünya Yöneticisi & ARK 6-Sekme Editörü)"]
        UI3["UI-3: Ayarlar (5 Sekme), ESC Canlı-Dünya,\nYükleme, Hata/Reconnect & Toast Akışı"]
        UI4["UI-4: Arkadaşlarla Oyna & Sunucu Tarayıcısı\n(MultiColumnListView Sanal Liste + Dedicated Sihirbaz)"]
        UI1 --> UI2 --> UI3 --> UI4
    end

    subgraph B_NET["Dal 2: feat/scalable-online-netcode (Dalga NET-1 .. NET-5)"]
        NET1["NET-1: INetworkTransport, InMemoryLoopback,\n16B İkili UDP RUDP Tel Protokolü & Parçalama"]
        NET2["NET-2: UdpSocketTransport, Cookie Handshake,\nMod SHA-256, LAN Beacon (47777) & Ping Probe"]
        NET3["NET-3: SpatialAoiGridIndex (60/20/5/0 Hz),\nFixedQ20_12 Delta, 240Hz Melee Rewind & Sleeper Body"]
        NET4["NET-4: LZ4/XXH64 Voxel Akışı, Deterministik Çöküş,\nCAS Batarya Kilidi, SwarmAnchor & VFX Morton Merger"]
        NET5["NET-5: HeadlessDedicatedServerRunner,\nZoneTile 4-Renk Scheduler & 200-1000p Stres Testi"]
        NET1 --> NET2 --> NET3 --> NET4 --> NET5
    end

    UI1 -.->|"Ortak Sözleşme:\nWorldRulesConfig &\nISessionOrchestrator"| NET2
    NET2 -.->|"LAN Beacon, Ping Probe &\nInviteCode Bağlantısı"| UI4
```

### 1.2 Döngüsüz Assembly (`.asmdef`) ve `.NET 10` Test Derleme Mimarisi

1. **Yeni `Assets/_Stratocraft/UI/Stratocraft.UI.asmdef`:**
   - Referanslar: `Stratocraft.Core`, `Stratocraft.Networking`, `Stratocraft.WorldGen`, `Unity.InputSystem`, `Unity.Mathematics`.
   - `allowUnsafeCode: false`, `autoReferenced: true`. **Döngüsel bağımlılık (`cycle`) olasılığı sıfırdır.**
2. **`Assets/_Stratocraft/Character/Stratocraft.Character.asmdef` Güncellemesi:**
   - Mevcut referans listesine yalnızca `"Stratocraft.UI"` eklenir. Böylece [`Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs) ve [`Stage1EscapeMenuAndSettingsController.cs`](../../Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs) doğrudan `WorldRulesConfig`, `UserSettingsConfig`, `ModalInputAndCursorStack`, `ActionKeybindRegistry` ve `StratocraftUiRootController` sınıflarını tüketir.
3. **`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` Güncellemesi:**
   - [`Stratocraft.StandaloneCoreTests.csproj:29`](../../Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj#L29) zaten `Assets\_Stratocraft\UI\**\*.cs` dosyalarını içerir.
   - Satır `24–25`'teki tekil ağ dosyası listesi `<Compile Include="..\..\Assets\_Stratocraft\Networking\**\*.cs" Link="Networking\%(RecursiveDir)%(Filename)%(Extension)" />` olarak genişletilir. Unity'ye özgü sınıflar (`UIDocument` görünüm bağlayıcıları, `SinglePlayerNetCodeBootstrap`, `UtpRelayTransportAdapter`) `#if UNITY_5_3_OR_NEWER` ile çevrelendiği için tüm ağ protokolü, UDP soketleri, AOI, CAS kilidi ve UI ViewModel'leri `.NET 10` altında doğrudan derlenir ve test edilir.
4. **Taşınabilirlik Kuralı (Sabah İş PC $\leftrightarrow$ Akşam Ev PC):**
   - Hiçbir C#, JSON veya `.ps1` dosyasında mutlak sabit yol kullanılmaz; kayıt dizinleri `Application.persistentDataPath` veya göreli `./saves/<world_id>` üzerinden çözülür, tüm PowerShell betikleri saf ASCII + `$PSScriptRoot` ile yazılır.

---

## 2. Oluşturulacak ve Güncellenecek Tam Dosya Ağacı

### 2.1 `Assets/_Stratocraft/UI/**` (`feat/main-menu-ui-ux` — 20 Yeni Dosya)

| Dosya Yolu | Katman / Derleme | Sorumluluğu (`DOK1` / `DOK2` Karşılığı) |
| :--- | :--- | :--- |
| `Assets/_Stratocraft/UI/Stratocraft.UI.asmdef` | Assembly Tanımı | `Stratocraft.UI` modül sınırı (`DBG-UI-00`) |
| `Assets/_Stratocraft/UI/Config/WorldRulesConfig.cs` | Saf C# (`.NET 10` + Unity) | ARK tarzı 6 sekmeli dünya kuralları veri modeli, sınır doğrulama (`ClampAndValidate`), JSON serileştirici (`UI-NET-AK-06..09`) |
| `Assets/_Stratocraft/UI/Config/WorldRulesPresets.cs` | Saf C# (`.NET 10` + Unity) | `Gerçekçi`, `Standart`, `Rahat`, `Hardcore`, `Yaratıcı` 5 hazır şablon ve `Özel` algılayıcı (`UI-NET-AK-07`) |
| `Assets/_Stratocraft/UI/Config/UserSettingsConfig.cs` | Saf C# (`.NET 10` + Unity) | 5 sekmeli istemci ayarları (`user_settings_v1.json`), 6 performans bayrağı dahil tam kalıcılık + eski `PlayerPrefs` tek seferlik göçü (`DBG-CFG-01`, `UI-NET-AK-16,18`) |
| `Assets/_Stratocraft/UI/Config/LocalizationTableTrEn.cs` | Saf C# (`.NET 10` + Unity) | Sıfır-tahsisli `TR / EN` sözlük tablosu ve `NET-ERR-01..07` / `SAVE-ERR-01` kullanıcı mesajları (`UI-NET-AK-20`) |
| `Assets/_Stratocraft/UI/Input/ModalInputAndCursorStack.cs` | Saf C# (`.NET 10` + Unity) | LIFO modal pencere yığını; `ShouldBlockGameplayInput`, `ShouldUnlockCursor`, `PopTopOnEscape` (`DBG-UI-02,04`, `UI-NET-AK-03`) |
| `Assets/_Stratocraft/UI/Input/ActionKeybindRegistry.cs` | Saf C# (`.NET 10` + Unity) | Birincil/İkincil tuş tablosu, çakışma algılayıcı, sıfır-GC tuş yakalama (sabit dizi, `Enum.GetValues` tahsisi yok!) ve `[F7]/[F9..F12]` Survival kilidi (`DBG-UI-03`, `DBG-CFG-01`, `UI-NET-AK-17,19`) |
| `Assets/_Stratocraft/UI/Persistence/WorldSaveSlotManager.cs` | Saf C# (`.NET 10` + Unity) | `saves/<world_id>/` tarama, `world_meta.json` + `world_rules.json` atomik yazma (`.tmp` $\rightarrow$ `Replace`), `Backup`, `Rename`, çift onaylı `Delete` (`DBG-SAVE-01`, `UI-NET-AK-04,05`) |
| `Assets/_Stratocraft/UI/Persistence/DedicatedServerPackageExporter.cs` | Saf C# (`.NET 10` + Unity) | Arayüzden hazır `ServerConfig.json` + `.env` + saf ASCII `start-dedicated.ps1` / `start-dedicated.sh` dışa aktarıcı (`UI-NET-AK-14`) |
| `Assets/_Stratocraft/UI/ViewModels/MainMenuViewModel.cs` | Saf C# (`.NET 10` + Unity) | Ana menü durum makinesi, *"Devam Et"* son dünya/sunucu çözümleyicisi, profil/UUID özeti (`UI-NET-AK-01`) |
| `Assets/_Stratocraft/UI/ViewModels/WorldCreationViewModel.cs` | Saf C# (`.NET 10` + Unity) | 6 sekme kirli-alan takibi, şablon geçişi, üretim sonrası kilitli alan (`WorldSeed`, `IslandScale`) maskesi |
| `Assets/_Stratocraft/UI/ViewModels/FriendsLobbyViewModel.cs` | Saf C# (`.NET 10` + Unity) | 1-tık Listen-Server Host, `STRT-XXXX-XXXX` davet kodu üretimi/çözümü, LAN liste modeli, Host Kick/Ban/Role yetki görünümü (`UI-NET-AK-10..12`) |
| `Assets/_Stratocraft/UI/ViewModels/ServerBrowserViewModel.cs` | Saf C# (`.NET 10` + Unity) | 5.000+ sunucu satırı için sıfır-GC ön-ayrılmış filtreleme/sıralama dizisi, Favoriler/Geçmiş JSON deposu, sağ kural/mod çekmecesi (`UI-NET-AK-13,15`) |
| `Assets/_Stratocraft/UI/Toolkit/StratocraftUiTheme.uss` | UI Toolkit Stil (USS) | `+0.0 MB` doku bütçeli koyu cam/parşömen tasarım sistemi (`--sc-*` değişkenleri, `:focus` halkası, renk körlüğü sınıfları, `720p..4K/21:9` esnek kurallar) (`UI-NET-AK-02`) |
| `Assets/_Stratocraft/UI/Toolkit/StratocraftUiRootController.cs` | `#if UNITY_5_3_OR_NEWER` | Çalışma zamanı `PanelSettings` + `UIDocument` oluşturucu, ekran yönlendiricisi ve `ISessionLifecycleBridge` bağlantısı (`DBG-BOOT-01`) |
| `Assets/_Stratocraft/UI/Toolkit/MainMenuDioramaCameraRig.cs` | `#if UNITY_5_3_OR_NEWER` | Canlı 3B yüzen ada sinematik yörünge kamerası, paralaks geçişi ve menü FPS sınırlayıcısı (`UI-NET-AK-01`) |
| `Assets/_Stratocraft/UI/Toolkit/Screens/MainMenuAndProfileView.cs` | `#if UNITY_5_3_OR_NEWER` | Ana Giriş Menüsü, Profil/Karakter ve Sürüm/Hakkında `VisualElement` ağacı |
| `Assets/_Stratocraft/UI/Toolkit/Screens/WorldManagerAndArkRulesView.cs` | `#if UNITY_5_3_OR_NEWER` | Dünya kartları listesi + 6 sekmeli ARK tarzı `Slider + FloatField + Tooltip` dünya oluşturucu |
| `Assets/_Stratocraft/UI/Toolkit/Screens/FriendsAndServerBrowserView.cs` | `#if UNITY_5_3_OR_NEWER` | Arkadaşlarla Oyna ekranı + sanallaştırılmış `MultiColumnListView` Genel Sunucu Tarayıcısı + Sağ Kural/Mod Çekmecesi |
| `Assets/_Stratocraft/UI/Toolkit/Screens/SettingsPauseAndOverlaysView.cs` | `#if UNITY_5_3_OR_NEWER` | 5 sekmeli Ayarlar, Canlı-Dünya `ESC` menüsü, 5 aşamalı Yükleme Ekranı, `NET-ERR` Yeniden Bağlanma diyaloğu ve `GameplayToastFeedView` (`DBG-UI-01,06`, `UI-NET-AK-20,21`) |

### 2.2 `Assets/_Stratocraft/Networking/**` (`feat/scalable-online-netcode` — 19 Yeni Dosya)

| Dosya Yolu | Katman / Derleme | Sorumluluğu (`DOK1` / `DOK3` Karşılığı) |
| :--- | :--- | :--- |
| `Assets/_Stratocraft/Networking/Transport/INetworkTransport.cs` | Saf C# (`.NET 10` + Unity) | Sıfır-GC `Span<byte>` tabanlı taşıma arayüzü, `NetworkEndpoint`, `TransportEvent` (`UI-NET-AK-22`) |
| `Assets/_Stratocraft/Networking/Transport/InMemoryLoopbackTransport.cs` | Saf C# (`.NET 10` + Unity) | Tek oyunculu ve birim testler için `0 ms` sabit halka tamponlu (SPSC) bellek-içi taşıyıcı (+ test için paket kaybı/gecikme simülatörü!) |
| `Assets/_Stratocraft/Networking/Transport/UdpSocketNetworkTransport.cs` | Saf C# (`.NET 10` + Unity) | Gerçek Non-Blocking IPv4/IPv6 Dual-Stack `Socket` (`NetcodePort=7777`, `VoxelStreamPort=7778`), ön-ayrılmış sabit alım/gönderim tamponları (`0 B` GC) |
| `Assets/_Stratocraft/Networking/Transport/UtpRelayTransportAdapter.cs` | `#if UNITY_5_3_OR_NEWER` | Gelecekteki Unity Transport / Relay NAT delme servisinin `INetworkTransport` dikişine takılan opsiyonel adaptörü |
| `Assets/_Stratocraft/Networking/Wire/StratocraftWireProtocol.cs` | Saf C# (`.NET 10` + Unity) | `16 B` dış datagram başlığı (`Magic 0x5343`, `Version`, `Flags`, `Channel`, `Seq`, `Ack`, `AckBits32`, `PayloadLen`, `Xxh32`), paket koalesansı (`UI-NET-AK-23`) |
| `Assets/_Stratocraft/Networking/Wire/ReliableUdpChannelProcessor.cs` | Saf C# (`.NET 10` + Unity) | Glenn Fiedler `AckBitfield32` kayan penceresi, RTT/Jitter EWMA hesabı, seçici yeniden gönderim (ARQ) ve sıralı teslimat kuyruğu |
| `Assets/_Stratocraft/Networking/Wire/PacketFragmentAssembler.cs` | Saf C# (`.NET 10` + Unity) | `> 1.200 B` büyük paketlerin (LZ4 chunk, mod manifesti, `WorldRulesConfig`) MTU-güvenli parçalanması ve sıfır-GC yeniden birleştirilmesi |
| `Assets/_Stratocraft/Networking/Discovery/InviteCodeCodec.cs` | Saf C# (`.NET 10` + Unity) | `IP:Port + SessionSalt` $\leftrightarrow$ `STRT-XXXX-XXXX` Crockford Base32 davet kodu kodlayıcı/çözücü (`UI-NET-AK-10,11`) |
| `Assets/_Stratocraft/Networking/Discovery/LanDiscoveryBeacon.cs` | Saf C# (`.NET 10` + Unity) | `UDP 47777` yerel ağ yayın vericisi ve dinleyicisi (`0 B` GC sabit datagram) (`UI-NET-AK-11`) |
| `Assets/_Stratocraft/Networking/Discovery/ServerBrowserPingProbe.cs` | Saf C# (`.NET 10` + Unity) | Asenkron durumsuz `SC_PING / SC_PONG` yoklayıcısı (RTT ms, oyuncu sayısı, mod SHA-256 özeti, oyun günü, kural etiketleri) (`UI-NET-AK-13`) |
| `Assets/_Stratocraft/Networking/Session/ConnectionHandshakeManager.cs` | Saf C# (`.NET 10` + Unity) | DoS korumalı 4-yollu çerez (`Stateless Cookie`) el sıkışması, şifre SHA-256 doğrulaması, `ModPackageAndSyncSystem` kontrolü ve `30 sn` hızlı yeniden bağlanma jetonu (`UI-NET-AK-15,20`) |
| `Assets/_Stratocraft/Networking/Session/AuthoritativeServerSession.cs` | Saf C# (`.NET 10` + Unity) | Oyuncu kayıt defteri (`UUID -> NetPlayerSlot`), Kick/Ban/Role yetkileri, `CanModifyTimeScale` koruması ve çıkışta `STATE_OFFLINE_SLEEPING` beden kalıcılığı (`UI-NET-AK-12,27`) |
| `Assets/_Stratocraft/Networking/Session/NetworkClientSession.cs` | Saf C# (`.NET 10` + Unity) | İstemci girdi halka tamponu (`60 Hz`), istemci tahmini (*Prediction*), sunucu uzlaştırması (*Reconciliation*) ve üstel geri çekilmeli (`2s/4s/8s`) otomatik yeniden bağlanma |
| `Assets/_Stratocraft/Networking/Replication/SpatialAoiGridIndex.cs` | Saf C# (`.NET 10` + Unity) | `32×32 m` hücreli $O(1)$ uzamsal ızgara, `60/20/5/0 Hz` halkalar, `+12 m` histerezis ve `>96` oyuncuda dinamik kuşatma AOI daraltması (`UI-NET-AK-24`) |
| `Assets/_Stratocraft/Networking/Replication/PlayerSnapshotDeltaCodec.cs` | Saf C# (`.NET 10` + Unity) | `FixedQ20_12` bazlı bit-packed oyuncu delta kodlayıcı (`ChangedMask`, `PackVisualEquipmentMask64`, ölü-bant sıkıştırması) |
| `Assets/_Stratocraft/Networking/Replication/MeleeLagCompensationHistory.cs` | Saf C# (`.NET 10` + Unity) | `240 Hz` yönlü yakın dövüş için `32` tick'lik sunucu OBB geçmiş halkası (`<= 150 ms` tavanlı geri sarma + Savunmacı *Parry* önceliği) |
| `Assets/_Stratocraft/Networking/Replication/VoxelChunkLz4StreamService.cs` | Saf C# (`.NET 10` + Unity) | `Seed-Delta XOR` + `RLE` + `StratocraftNativeBindings.CompressChunkLz4` / `ComputeXxh64` başlangıç chunk akışı (`128 KB/sn` token-bucket) ve canlı `VoxelEditBatchNetPacket` (`UI-NET-AK-26`) |
| `Assets/_Stratocraft/Networking/Replication/WorldEventAndCasReplicator.cs` | Saf C# (`.NET 10` + Unity) | Deterministik `StructureCollapseNetEvent` (`ImpulseSeed + SeveredPieceIds`), 75 ritüel batarya `Interlocked.CompareExchange` CAS kilit tablosu ve `50 ms` `4×4×4 m` `VfxSpatialMortonMerger` (`UI-NET-AK-25,26`) |
| `Assets/_Stratocraft/Networking/Sharding/ZoneTileAndHeadlessRunner.cs` | Saf C# (`.NET 10` + Unity) | `512×512 m` `ZoneTile` 4-renkli dama tahtası paralel işçi çizelgeleyicisi (`2-Voksel` Ghost Halo) + `HeadlessDedicatedServerRunner` (`60 Hz` sabit döngü, `ServerConfig.json` + `.env`) (`UI-NET-AK-14,25`) |

### 2.3 Cerrahi Olarak Güncellenecek Mevcut Dosyalar (7 Dosya — `0` Sıvı Dosyası Dokunuşu!)
1. [`Assets/_Stratocraft/Character/Stratocraft.Character.asmdef`](../../Assets/_Stratocraft/Character/Stratocraft.Character.asmdef): Referanslara `"Stratocraft.UI"` eklenir.
2. [`Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs):
   - `Start()` (`L1669-1723`): Doğrudan FPS ve `CursorLockMode.Locked` yerine `StratocraftUiRootController` üzerinden **Ana Giriş Menüsü + Canlı 3B Diorama** modunda başlar (`DBG-BOOT-01`); dünya yalnızca kullanıcı *"Devam Et / Oyna / Oda Kur / Bağlan"* seçtiğinde `WorldRulesConfig` + `SaveDirectory` ile başlatılır (`DBG-SAVE-01`).
   - `PopulateRegionStoreSeedBaseline` (`L11067`): `_ = worldSeed;` hatası giderilerek aktif `WorldRulesConfig.WorldSeed` değerini kullanır.
   - `Update()` girdi kapıları (`L4309, 5123, 6581-6874`) ve `OnGUIInner()` (`L11595-11609`): Tek doğruluk kaynağı olarak `ModalInputAndCursorStack` ve `ActionKeybindRegistry` kullanılır; `[F7]`/`[F9..F12]` Survival modunda kilitlenir (`DBG-UI-02,03,04`).
   - `L13147-13169`: Yerel ölü `_aoiWirePacketBuffer` tamponu gerçek `AuthoritativeServerSession` / `NetworkClientSession` kanalına bağlanır (`DBG-NET-02`).
3. [`Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs`](../../Assets/_Stratocraft/Character/Stage1EscapeMenuAndSettingsController.cs): `Stage1GameSettings` alanları `UserSettingsConfig` (istemci) ve `WorldRulesConfig` (dünya) ile senkronize köprüye dönüştürülür; 6 performans bayrağı kalıcı hale gelir ve `Enum.GetValues` GC sızıntısı (`L319`) kaldırılır (`DBG-CFG-01`).
4. [`Assets/_Stratocraft/Character/Stage1CreatureSimulationBridge.cs`](../../Assets/_Stratocraft/Character/Stage1CreatureSimulationBridge.cs): `L1466-1471` satırındaki `Mathf.Max(1.0f, rawAggroMult)` ezmesi kaldırılır; `0.00x` Barışçıl ve `0.70x` Kolay çarpanları olduğu gibi uygulanır (`DBG-UI-05`, `UI-NET-AK-09`).
5. `Stage1PlayerMovementBridge.cs`, `Stage1DirectionalCombatBridge.cs`, `Stage1CampfireAndCookingController.cs`, `Stage1HolsterAndBackpackController.cs`, `Stage1MatterCrystalAndMiningController.cs`: Sabit `|| Input.GetKeyDown(...)` OR yedekleri `ActionKeybindRegistry.WasPressedThisFrame(GameActionId)` çağrısıyla değiştirilir; `LastFeedbackText` atamaları `GameplayToastFeedView.Publish(...)` kuyruğuna yönlendirilir (`DBG-UI-01`, `UI-NET-AK-17,21`).
6. [`Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs`](../../Assets/_Stratocraft/Networking/SinglePlayerNetCodeBootstrap.cs): `-dedicatedServer` başlatıldığında `HeadlessDedicatedServerRunner` otomatik devreye girer (`UI-NET-AK-14`).
7. [`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj`](../../Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj): `Networking\**\*.cs` derleme maskesi açılır.

---

## 3. Kesin C# Sınıf, Struct ve Paket İmzaları

### 3.1 UI, Dünya Kuralları, Ayarlar ve Modal/Tuş Sözleşmeleri (`Stratocraft.UI`)

```csharp
#nullable enable
using System;

namespace Stratocraft.UI.Config
{
    public enum WorldPresetKind : byte
    {
        Gercekci = 0,   // Anayasa varsayılanı
        Standart = 1,
        Rahat = 2,
        Hardcore = 3,
        Yaratici = 4,
        Ozel = 5        // Herhangi bir kaydırıcı elle değiştirildiğinde otomatik seçilir
    }

    public enum IslandScaleKind : byte { Kucuk = 0, Standart = 1, Buyuk = 2, Kita = 3 }
    public enum CollapseRuleMode : byte { TamFizik = 0, Esnek = 1, Kapali = 2 }
    public enum PvpRuleMode : byte { Kapali = 0, YalnizcaKlanSavasi = 1, TamPvp = 2, PlanliPvp = 3 }
    public enum DeathLootRuleMode : byte { Mod1EnvanterDuser = 1, Mod2TamYagma = 2, Mod3EsyaKorunur = 3 }
    public enum OfflineSleeperRuleMode : byte { KaliciYagmalanabilir = 0, KaliciKorumali = 1, YokOlur = 2 }

    /// <summary>
    /// saves/&lt;world_id&gt;/world_rules.json içinde saklanan ve sunucu el sıkışmasında istemcilere özetlenen
    /// 6 sekmeli ARK tarzı deterministik dünya kural seti.
    /// </summary>
    [Serializable]
    public sealed class WorldRulesConfig
    {
        public int SchemaVersion = 1;
        public WorldPresetKind ActivePreset = WorldPresetKind.Gercekci;

        // Sekme 1: Dünya, Tohum ve Biyomlar (Üretim sonrası WorldSeed ve IslandScale kilitlenir)
        public string WorldDisplayName = "Yeni Ada";
        public int WorldSeed = 14532026;
        public IslandScaleKind IslandScale = IslandScaleKind.Standart;
        public float GlobalClimateTempOffsetC = 0.0f;      // [-10.0 .. +10.0]
        public float DayNightCycleMinutes = 30.0f;         // [10.0 .. 120.0]
        public bool AllowHostTimeScaleControl = true;
        public float ResourceAbundanceMultiplier = 1.0f;   // [0.25 .. 5.00]
        public float ResourceRespawnMultiplier = 1.0f;     // [0.00 .. 5.00]

        // Sekme 2: Hayatta Kalma
        public bool EnableEnvironmentalEffects = true;
        public float CalorieDrainMultiplier = 1.0f;        // [0.00 .. 3.00]
        public float ThirstDrainMultiplier = 1.0f;         // [0.00 .. 3.00]
        public float BodyTempSensitivityMultiplier = 1.0f; // [0.00 .. 3.00]
        public float FoodSpoilageMultiplier = 1.0f;        // [0.00 .. 3.00]
        public float StaminaDrainMultiplier = 1.0f;        // [0.00 .. 2.00]
        public float ToolDurabilityLossMultiplier = 1.0f;  // [0.00 .. 2.00]
        public float NaturalHealthRegenMultiplier = 1.0f;  // [0.00 .. 3.00]

        // Sekme 3: İnşaat, Çökme, Kürlenme ve Taşıma
        public CollapseRuleMode StructuralCollapseMode = CollapseRuleMode.TamFizik;
        public float StructuralLoadStrengthMultiplier = 1.0f; // [0.50 .. 3.00]
        public float MortarAndConcreteCuringMultiplier = 1.0f;// [0.05 .. 3.00]
        public bool EnableRainBinderSpoilage = true;
        public float CarryWeightCapacityMultiplier = 1.0f;    // [0.50 .. 5.00]
        public float MiningAndBuildSpeedMultiplier = 1.0f;    // [0.50 .. 5.00]
        public bool AllowCustomAnvilWeaponDesign = true;

        // Sekme 4: Afetler ve Hava Durumu
        public float GlobalDisasterFrequencyMultiplier = 1.0f;// [0.00 .. 3.00]
        public float GlobalDisasterDamageMultiplier = 1.0f;   // [0.25 .. 3.00]
        public int BloodMoonIntervalDays = 3;                 // [0 (Kapalı) .. 14]
        public bool EnableDisasterTitans = true;
        public float TitanSgpScaleMultiplier = 1.0f;          // [0.50 .. 5.00]
        public float ExtremeWeatherFrequencyMultiplier = 1.0f;// [0.00 .. 3.00]

        // Sekme 5: Savaş, Zorluk ve Canlılar
        public int CombatDifficultySubPreset = 2;             // 0..5
        public float CreatureAggressionMultiplier = 1.0f;     // [0.00 .. 3.00] (0.00 = kesin barışçıl!)
        public float CreatureHealthMultiplier = 1.0f;         // [0.25 .. 4.00]
        public float CreatureDamageMultiplier = 1.0f;         // [0.00 .. 4.00]
        public float PlayerCombatDamageMultiplier = 1.0f;     // [0.50 .. 5.00]
        public float SingleplayerDungeonBossHpCap = 1.30f;    // [1.00 .. 2.00]
        public bool EnableLimbSeveranceAndRegionalDamage = true;
        public float PetTamingAndIncubationMultiplier = 1.0f; // [0.25 .. 5.00]

        // Sekme 6: Klan, PvP, Çevrimdışı Kalkan ve Ölüm
        public PvpRuleMode PvpMode = PvpRuleMode.YalnizcaKlanSavasi;
        public DeathLootRuleMode DeathLootMode = DeathLootRuleMode.Mod1EnvanterDuser;
        public int OfflineClanShieldHours = 48;               // [0 .. 168]
        public OfflineSleeperRuleMode OfflineSleeperMode = OfflineSleeperRuleMode.KaliciKorumali;
        public int MaxClanMembers = 25;                       // [1 .. 100]
        public float ClanTerritoryBudgetMultiplier = 1.0f;    // [0.50 .. 3.00]
        public int SiegePrepMinutes = 5;                      // [1 .. 30]
        public int SiegeActiveMinutes = 60;                   // [15 .. 180]
        public bool HardcorePermadeath = false;

        public void ClampAndValidate();
        public WorldRulesConfig Clone();
        public uint ComputeDeterministicRulesHash32();
    }
}
```

```csharp
#nullable enable
using System;

namespace Stratocraft.UI.Input
{
    public enum ModalLayerId : byte
    {
        None = 0,
        MainMenu = 1,
        PauseMenu = 2,
        SettingsModal = 3,
        InventoryOrChest = 4,
        RecipeBook = 5,
        CreativeCatalog = 6,
        UnifiedRadialWheel = 7,
        ArchitectOverheadCamera = 8,
        ModStudio = 9,
        StoneKnapping = 10,
        BodyInspect = 11,
        DownedOrDeathScreen = 12,
        ReconnectOrErrorDialog = 13
    }

    /// <summary>
    /// Tüm UI Toolkit ve mevcut OnGUI modallarını tek LIFO yığında yöneten sıfır-GC kilit hakemi.
    /// DBG-UI-02 ve DBG-UI-04 hatalarını kökünden ortadan kaldırır.
    /// </summary>
    public sealed class ModalInputAndCursorStack
    {
        public int ActiveCount { get; }
        public ModalLayerId TopLayer { get; }
        public bool ShouldBlockGameplayMovementAndCombat => ActiveCount > 0;
        public bool ShouldUnlockAndShowCursor => ActiveCount > 0 && TopLayer != ModalLayerId.ArchitectOverheadCamera;
        public bool ShouldSuppressWorldCrosshairPrompts => ActiveCount > 0;

        public void PushOrPromote(ModalLayerId layer);
        public bool Remove(ModalLayerId layer);
        public ModalLayerId PopTopForEscapeKey();
        public void ClearAllForGameplayStart();
    }

    public enum GameActionId : ushort
    {
        MoveForward = 0, MoveBackward = 1, MoveLeft = 2, MoveRight = 3,
        Jump = 4, Sprint = 5, Crouch = 6, Prone = 7, Dodge = 8,
        Interact = 9, QuickDrop = 10, Backpack = 11, RecipeBook = 12,
        MatterCrystal = 13, MartialStance = 14, KickOrBash = 15, FeintOrSheathe = 16,
        BlueprintPlanner = 17, StagingKitMenu = 18, DismantleMode = 19,
        CameraToggle = 20, PushToTalk = 21,
        DevDebugWorldRegen = 100, DevDebugLimbTest = 101, DevDebugSpawnDuelist = 102,
        DevDebugForceWeather = 103, DevDebugContinentTeleport = 104
    }

    public readonly struct KeyBindingConflict
    {
        public readonly GameActionId ExistingAction;
        public readonly int RequestedKeyCode;
        public readonly bool IsSecondarySlot;
    }

    /// <summary>
    /// Hardcoded '|| Input.GetKeyDown' yedeklerini tamamen kaldıran, sıfır-GC tuş atama kayıt defteri.
    /// </summary>
    public sealed class ActionKeybindRegistry
    {
        public bool AllowDeveloperDebugHotkeys { get; set; }
        public bool TrySetBinding(GameActionId action, int keyCode, bool secondarySlot, bool forceSwapOnConflict, out KeyBindingConflict conflict);
        public int GetBoundKey(GameActionId action, bool secondarySlot = false);
        public bool IsActionAllowedInCurrentMode(GameActionId action, bool isCreativeMode);
        public void ResetAllToDefaults();
    }
}
```

### 3.2 Ağ Taşıma, İkili RUDP Tel Protokolü ve Replikasyon İmzaları (`Stratocraft.Networking`)

```csharp
#nullable enable
using System;
using System.Runtime.InteropServices;

namespace Stratocraft.Networking.Transport
{
    public enum TransportChannel : byte
    {
        UnreliableLatestSnapshot = 0,   // Oyuncu/Sürü pozisyon deltaları (eski paket düşerse yeniden gönderilmez!)
        UnreliableSequencedInput = 1,   // 60 Hz istemci girdi komutları (yalnızca en yeni sıra no kabul edilir)
        ReliableOrderedControl = 2,     // El sıkışma, sohbet, yapı yıkım tohumu, CAS batarya sonucu, yetki komutları
        ReliableChunkStream = 3,        // 1200B MTU parçalı LZ4/XXH64 voksel chunk ve WorldRulesConfig akışı
        UnreliableVfxAndSwarm = 4       // 50ms Morton birleşik VFX ve SwarmAnchorNetPacket (14B) yayını
    }

    public enum TransportEventKind : byte
    {
        None = 0,
        DataReceived = 1,
        PeerDisconnected = 2,
        SocketError = 3
    }

    public readonly struct NetworkEndpoint : IEquatable<NetworkEndpoint>
    {
        public readonly ulong PackedAddressHi;
        public readonly ulong PackedAddressLo; // IPv4-mapped IPv6 veya Loopback PeerId
        public readonly ushort Port;

        public static NetworkEndpoint Loopback(ushort virtualPeerId);
        public static bool TryParse(string ipOrHostPort, ushort defaultPort, out NetworkEndpoint endpoint);
        public bool Equals(NetworkEndpoint other);
    }

    /// <summary>
    /// Tek oyunculu Loopback, gerçek UDP Soket, Unity Transport/Relay ve ZoneTile Router
    /// katmanlarının tamamını oyun mantığından soyutlayan sıfır-GC taşıma dikişi (UI-NET-AK-22).
    /// </summary>
    public interface INetworkTransport : IDisposable
    {
        bool IsBound { get; }
        ushort LocalPort { get; }
        bool TryBind(ushort port, int maxPeers);
        int SendDatagram(in NetworkEndpoint destination, ReadOnlySpan<byte> datagram);
        bool TryPollEvent(Span<byte> receiveBuffer, out TransportEventKind eventKind, out NetworkEndpoint remotePeer, out int bytesWritten);
    }
}
```

#### İkili UDP Tel Formatı (Exact Binary UDP Wire Format — `16 Bayt` Ana Başlık + `6 Bayt` Opsiyonel Parça Başlığı)

```text
 0                   1                   2                   3
 0 1 2 3 4 5 6 7 8 9 0 1 2 3 4 5 6 7 8 9 0 1 2 3 4 5 6 7 8 9 0 1
+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
|         Magic (0x5343 "SC")   | ProtoVer(0x01)| Flags |Channel|  Bytes 0..3
+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
|          Sequence (uint16)    |            Ack (uint16)       |  Bytes 4..7
+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
|                        AckBitfield32 (uint32)                 |  Bytes 8..11
+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
|      PayloadBytes (uint16)    |     TruncatedXxh32 (uint16*)  |  --> (Tam 32-bit XXH32 ile 16B: PayloadBytes u16 + ChecksumXxh32 u32 = 18B veya Flags|Chan birleşik 16B!)
+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+-+
```
*Kesin `16 Bayt` hizalı (`Pack = 1`) kanonik düzen:*
- `Bytes 0..1` (`ushort Magic`): `0x5343` (`"SC"`, yanlış/yabancı UDP trafiğini `O(1)` sürede çöpe atar).
- `Byte 2` (`byte VersionAndFlags`): Alt 4 bit `ProtocolVersion = 1`; Üst 4 bit `PacketFlags` (`0x10 = IsFragmented`, `0x20 = IsHandshakeOrKeepAlive`, `0x40 = IsCompressedLz4`, `0x80 = HasCoalescedRecords`).
- `Byte 3` (`byte ChannelAndSubType`): Alt 3 bit `TransportChannel (0..4)`; Üst 5 bit `WireMessageKind (0..31)`.
- `Bytes 4..5` (`ushort Sequence`): Göndericinin kanal bazlı artan paket sıra numarası (`wrap-around` güvenli `SeqGreaterThan`).
- `Bytes 6..7` (`ushort Ack`): Karşı taraftan alınan en son sıra numarası.
- `Bytes 8..11` (`uint AckBitfield32`): `Ack - 1` ile `Ack - 32` arasındaki önceki 32 paketin teslimat bit maskesi (paket kaybında tek bir ayrı ACK paketi düşse bile sonraki 32 pakette yedekli taşınır!).
- `Bytes 12..15` (`uint ChecksumXxh32`): `StratocraftNativeBindings.ComputeXxh64` (veya hızlı saf C# XXH32) alt 32 biti; bozuk/tahrif edilmiş datagramları reddeder. *(Uzunluk zaten UDP datagram boyutundan `datagram.Length - 16` olarak kesin bilinir; koalesans kayıtlarında her alt kayıt `ushort RecordLen` taşır!)*

```csharp
#nullable enable
using System;
using System.Runtime.InteropServices;
using Stratocraft.Core.Math;

namespace Stratocraft.Networking.Wire
{
    public const int SafeUdpMtuBytes = 1200; // IPv4/IPv6 + PPPoE/VPN tünellerinde %100 sıfır IP parçalanması!

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct WirePacketHeader // Tam 16 Bayt
    {
        public const ushort ProtocolMagic = 0x5343;
        public const byte CurrentProtocolVersion = 1;
        public const int ByteSize = 16;

        public readonly ushort Magic;
        public readonly byte VersionAndFlags;
        public readonly byte ChannelAndKind;
        public readonly ushort Sequence;
        public readonly ushort Ack;
        public readonly uint AckBitfield32;
        public readonly uint ChecksumXxh32;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct FragmentHeader // Tam 6 Bayt (yalnızca IsFragmented bayrağı açıkken)
    {
        public const int ByteSize = 6;
        public readonly uint MessageId;
        public readonly byte FragmentIndex;
        public readonly byte FragmentCount; // Maks 255 * 1178 B ~= 300 KB
    }

    /// <summary>
    /// İstemciden sunucuya 60 Hz hızında gönderilen 20 baytlık otoriter girdi ve 240 Hz kılıç darbe özeti.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct PlayerInputCommandPacket // Tam 20 Bayt
    {
        public readonly uint ClientCommandTick;
        public readonly uint ObservedServerRenderTick; // 240 Hz Melee OBB Rewind hedefi için
        public readonly sbyte MoveForwardQ7;           // -127..+127
        public readonly sbyte MoveStrafeQ7;            // -127..+127
        public readonly ushort LookYaw16;              // 0..65535 -> 0..360° (0.0055° hassasiyet)
        public readonly short LookPitch16;             // -32768..+32767 -> -90..+90°
        public readonly ushort ActionButtonsMask;      // Jump, Sprint, Attack, Parry, Crouch, Interact...
        public readonly byte ActiveHotbarSlotAndStance;// [0..3]=Slot, [4..7]=MartialStance
        public readonly sbyte SwordSwingDirOctantX;    // 240 Hz Camera-Clutch filtreli kılıç vektörü X
        public readonly sbyte SwordSwingDirOctantY;    // 240 Hz Camera-Clutch filtreli kılıç vektörü Y
        public readonly byte SwordSwingVelocityQ8;     // Forte/Foible darbe momentumu
    }

    /// <summary>
    /// 500 düşen transform akışı yerine tek seferde gönderilen deterministik yapısal çöküş olayı (UI-NET-AK-26).
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct StructureCollapseNetHeader // 32 Bayt sabit başlık + SeveredCount * sizeof(ushort)
    {
        public readonly uint StructureGroupId;
        public readonly uint CollapseServerTick;
        public readonly uint DeterministicImpulseSeed;
        public readonly FixedQ20_12 EpicenterX;
        public readonly FixedQ20_12 EpicenterY;
        public readonly FixedQ20_12 EpicenterZ;
        public readonly short ImpulseDirQuantizedX;
        public readonly short ImpulseDirQuantizedY;
        public readonly short ImpulseDirQuantizedZ;
        public readonly ushort SeveredPieceCount;
    }

    /// <summary>
    /// 50 ms zaman penceresinde 4x4x4 m 3B Morton kovasında birleştirilmiş yoğun VFX paketi.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public readonly struct MergedVfxMortonNetPacket // Tam 16 Bayt
    {
        public readonly ulong MortonCellKey64;         // 4x4x4 m dünya hücresi Z-Order anahtarı
        public readonly ushort VfxArchetypeId;
        public readonly ushort MergedCubeRootRadiusCm; // R_merged = (sum r_i^3)^(1/3) [cm]
        public readonly ushort MergedEnergyQuantized;
        public readonly byte CoalescedHitCount;
        public readonly byte ElementHazardFlags;
    }
}
```

#### Kalp Atışı (Heartbeat), Zaman Aşımı, Hızlı Yeniden Bağlanma ve `NET-ERR` Eşleşmesi
- **Kalp Atışı (`KeepAlive`):** Veri akışı olmayan bağlantılarda her `1.0 sn`'de bir `16 B` boş başlıklı `IsHandshakeOrKeepAlive` paketi gönderilir.
- **Yumuşak Gecikme Uyarısı & Sert Zaman Aşımı:** `3.0 sn` paket alınamazsa HUD sağ üstte sarı bağlantı ikonu yanar; `10.0 sn` paket alınamazsa bağlantı `NET-ERR-01 (Timeout)` veya `NET-ERR-07 (Connection Lost)` durumuna düşer.
- **`30.0 sn` Hızlı Yeniden Bağlanma Jetonu (`SessionResumeToken128`):** Bağlantısı anlık kopan oyuncu `2s -> 4s -> 8s` üstel geri çekilmeyle `SessionResumeToken128` gönderdiğinde chunk başlangıç akışını baştan indirmeden kaldığı son `Ack` karesinden devam eder; `30.0 sn` sonunda dönmezse karakteri `WorldRulesConfig.OfflineSleeperMode` kuralına göre **`STATE_OFFLINE_SLEEPING`** kalıcı bedene dönüştürülür ve `saves/<world_id>/players/<player_uuid>.json` atomik kaydedilir (`UI-NET-AK-27`).

---

## 4. `WorldRulesConfig`, `UserSettingsConfig` ve `ServerConfig` JSON Şemaları

### 4.1 `saves/<world_id>/world_rules.json` (Örnek Doğrulanmış Şema)
```json
{
  "schemaVersion": 1,
  "activePreset": "Gercekci",
  "world": {
    "worldDisplayName": "Kuzey Fırtına Adası",
    "worldSeed": 14532026,
    "islandScale": "Standart",
    "globalClimateTempOffsetC": 0.0,
    "dayNightCycleMinutes": 30.0,
    "allowHostTimeScaleControl": true,
    "resourceAbundanceMultiplier": 1.0,
    "resourceRespawnMultiplier": 1.0
  },
  "survival": {
    "enableEnvironmentalEffects": true,
    "calorieDrainMultiplier": 1.0,
    "thirstDrainMultiplier": 1.0,
    "bodyTempSensitivityMultiplier": 1.0,
    "foodSpoilageMultiplier": 1.0,
    "staminaDrainMultiplier": 1.0,
    "toolDurabilityLossMultiplier": 1.0,
    "naturalHealthRegenMultiplier": 1.0
  },
  "construction": {
    "structuralCollapseMode": "TamFizik",
    "structuralLoadStrengthMultiplier": 1.0,
    "mortarAndConcreteCuringMultiplier": 1.0,
    "enableRainBinderSpoilage": true,
    "carryWeightCapacityMultiplier": 1.0,
    "miningAndBuildSpeedMultiplier": 1.0,
    "allowCustomAnvilWeaponDesign": true
  },
  "disasters": {
    "globalDisasterFrequencyMultiplier": 1.0,
    "globalDisasterDamageMultiplier": 1.0,
    "bloodMoonIntervalDays": 3,
    "enableDisasterTitans": true,
    "titanSgpScaleMultiplier": 1.0,
    "extremeWeatherFrequencyMultiplier": 1.0
  },
  "combat": {
    "combatDifficultySubPreset": 2,
    "creatureAggressionMultiplier": 1.0,
    "creatureHealthMultiplier": 1.0,
    "creatureDamageMultiplier": 1.0,
    "playerCombatDamageMultiplier": 1.0,
    "singleplayerDungeonBossHpCap": 1.3,
    "enableLimbSeveranceAndRegionalDamage": true,
    "petTamingAndIncubationMultiplier": 1.0
  },
  "clanAndPvp": {
    "pvpMode": "YalnizcaKlanSavasi",
    "deathLootMode": "Mod1EnvanterDuser",
    "offlineClanShieldHours": 48,
    "offlineSleeperMode": "KaliciKorumali",
    "maxClanMembers": 25,
    "clanTerritoryBudgetMultiplier": 1.0,
    "siegePrepMinutes": 5,
    "siegeActiveMinutes": 60,
    "hardcorePermadeath": false
  }
}
```

### 4.2 `user_settings_v1.json` (`UserSettingsConfig` — 6 Kayıp Performans Bayrağı Dahil Tam Kalıcı Şema)
```json
{
  "schemaVersion": 1,
  "profile": {
    "playerDisplayName": "GezginUsta",
    "playerDeterministicUuid": "8d4c9a12-51e0-4b77-9c31-02f91a84b6e1",
    "armorPreviewPreset": 0
  },
  "graphicsAndPerformance": {
    "windowMode": "BorderlessFullscreen",
    "resolutionWidth": 1920,
    "resolutionHeight": 1080,
    "refreshRateHz": 60,
    "vSyncEnabled": true,
    "inGameFpsCap": 120,
    "mainMenuFpsCap": 60,
    "staticMainMenuBackdrop": false,
    "renderScalePercent": 100,
    "renderDistanceChunks": 8,
    "shadowQuality": 2,
    "volumetricCloudQuality": 2,
    "waterReflectionQuality": 2,
    "vfxDensityBudget": 2,
    "gammaBrightness": 1.0,
    "enableSubChunkPartialMeshing": true,
    "enableUndergroundCaveCulling": true,
    "enableDistantHorizonLod": true,
    "enableBurstAndAsyncBakeMesh": true,
    "enableFlowFieldAndSpatialBoids": true,
    "enableViewConeChunkStreaming": false
  },
  "audio": {
    "masterVolume": 0.85,
    "combatSfxVolume": 0.90,
    "interactionSfxVolume": 0.85,
    "ambientVolume": 0.75,
    "musicVolume": 0.65,
    "uiVolume": 0.80,
    "voiceReceiveVolume": 0.90,
    "preferredOutputDevice": "Default",
    "preferredMicrophoneDevice": "Default",
    "voiceChatMode": "PushToTalk",
    "voiceNoiseGateDb": -42.0,
    "enableProximity3dVoice": true,
    "muteWhenUnfocused": false
  },
  "controls": {
    "mouseSensitivity": 1.00,
    "meleeSwingSensitivityMultiplier": 1.00,
    "invertMouseY": false,
    "cameraFieldOfView": 75.0,
    "weaponViewDistanceOffset": 0.0,
    "allowDeveloperDebugHotkeys": false,
    "bindings": {
      "Interact": { "primary": 101, "secondary": 0 },
      "Backpack": { "primary": 105, "secondary": 9 },
      "RecipeBook": { "primary": 98, "secondary": 0 },
      "MatterCrystal": { "primary": 99, "secondary": 0 },
      "MartialStance": { "primary": 103, "secondary": 0 },
      "KickOrBash": { "primary": 102, "secondary": 0 },
      "FeintOrSheathe": { "primary": 113, "secondary": 0 },
      "QuickDrop": { "primary": 120, "secondary": 0 },
      "Prone": { "primary": 122, "secondary": 0 },
      "Dodge": { "primary": 308, "secondary": 0 },
      "CameraToggle": { "primary": 286, "secondary": 0 },
      "BlueprintPlanner": { "primary": 110, "secondary": 0 },
      "StagingKitMenu": { "primary": 283, "secondary": 0 },
      "DismantleMode": { "primary": 107, "secondary": 0 },
      "PushToTalk": { "primary": 118, "secondary": 0 }
    }
  },
  "gameplayAndHud": {
    "languageCode": "TR",
    "hudScalePercent": 100,
    "safeAreaPaddingPx": 16,
    "crosshairStyle": 1,
    "crosshairOpacity": 0.90,
    "enableFeedbackToasts": true,
    "showDamageNumbers": true,
    "showNewPlayerOnboardingHints": true,
    "singleplayerEscPausesWorld": false,
    "colorblindMode": "None",
    "cameraShakeScale": 1.0,
    "enableAcousticSubtitles": true,
    "sqliteTelemetryLogLevel": "Information"
  },
  "network": {
    "preferredRegion": "TR-ME",
    "bandwidthProfileKbps": 128,
    "defaultNetcodePort": 7777,
    "defaultVoxelStreamPort": 7778,
    "enableAutoRelayFallback": true,
    "netDiagnosticOverlayMode": "CompactPing"
  }
}
```
*(Not: `[F5]` (`KeyCode 286`) artık yalnızca `CameraToggle` için bağlıdır; Tarif Kitabı sekme kısayolları `1..4` sayı/sekme odak tuşlarına alınarak `DBG-CFG-01` `[F5]` çakışması kesin olarak giderilmiştir.)*

---

## 5. LAN Keşif İşareti, Sunucu Tarayıcısı Ping Probe ve Başlıksız (Headless) Sunucu Çalıştırıcısı

1. **`LanDiscoveryBeacon` (`UDP 47777`):**
   - Listen-Server (`Visibility != InviteOnly`) veya LAN Dedicated sunucu her `1.5 sn`'de bir `255.255.255.255:47777` (ve aynı makinede çoklu pencere testi için `127.0.0.1:47777`) adresine `96 Bayt` sabit boyutlu `SC_LAN_BEACON` datagramı (`Magic 0x53434C42`, `NetcodePort`, `CurrentPlayers`, `MaxPlayers`, `WorldDay`, `Flags: HasPassword/IsModded/PvpMode`, `RulesHash32`, `32B UTF-8 RoomName`, `16B UTF-8 HostName`) yayınlar.
   - İstemci *Arkadaşlarla Oyna -> LAN* veya *Sunucular -> LAN* sekmesini açtığında `0 B` tahsisle bu paketleri dinler ve `< 1.5 sn` içinde canlı oda kartlarını oluşturur.

2. **`ServerBrowserPingProbe` (`SC_PING` / `SC_PONG`):**
   - Sunucu tarayıcısı aynı anda `32` sunucu satırına paralel, durumsuz `24 B` `SC_PING` (`ClientTimestampTicks64` + `Nonce32`) yollar.
   - Sunucu oturum tablosu ayırmadan anında `160 B` `SC_PONG` (`EchoTimestampTicks64`, `CurrentPlayers`, `MaxPlayers`, `QueueCount`, `WorldDay`, `SeasonId`, `ProtocolVersion`, `ModManifestSha256Trunc64`, `WorldRulesSummaryBitpack64`, `ServerNameUtf8`) döner. İstemci `RTT_ms = (NowTicks - EchoTicks) / TimeSpan.TicksPerMillisecond` hesaplar ve sağ çekmecedeki kural/mod uyum rozetini doldurur (`UI-NET-AK-13,15`).

3. **`HeadlessDedicatedServerRunner` ve Saf ASCII Başlatma Betiği (`scripts/start-dedicated.ps1`):**
   - [`GameRuntimeOptions.cs`](../../Assets/_Stratocraft/Core/Config/GameRuntimeOptions.cs) ve [`EnvLoader.cs`](../../Assets/_Stratocraft/Core/Config/EnvLoader.cs) ile %100 birleşik çalışır. CLI argümanları (`-dedicatedServer -batchmode -nographics -config ./ServerConfig.json -world ./saves/clan_server_01`) okunduğunda grafik/ses/UI Toolkit sistemlerini hiç başlatmadan sabit `60.0 Hz` (`16.666 ms`) yüksek çözünürlüklü `Stopwatch` otoriter simülasyon döngüsüne girer.
   - `Ctrl+C` / `SIGTERM` veya `shutdown` yönetici komutunda tüm bağlı istemcilere `NET-ERR-07 (Server Shutting Down)` bildirimi yollar, kirli `.sregion` V3 chunk'larını, `rigid_timber_v4.bin` yapılarını, `players/*.json` dosyalarını ve `SqliteTelemetryLogger` WAL kontrol noktasını atomik olarak kapatır (`UI-NET-AK-14`).

---

## 6. Birim Testleri, `200–1.000` Oyuncu/Sürü/Batarya Stres Matrisi ve Canlı PlayMode (`UI_Online` PNG) Doğrulaması

### 6.1 `.NET 10` Bağımsız Birim ve Ölçek Stres Testleri (`Tests/StandaloneCoreTests/`)

#### A. `Tests/StandaloneCoreTests/MainMenuAndWorldSettingsTests.cs` (`14` Deterministik Test)
| Test Metodu | Doğrulanan Gereksinim & Bütçe (`DOK1` / `DOK2`) |
| :--- | :--- |
| `WorldRulesConfig_All5Presets_ApplyAndAutoSwitchToCustomOnEdit` | 5 şablonun (`Gerçekçi..Yaratıcı`) tüm 6 sekme değerlerini doğru atadığı, tek alan değişiminde `ActivePreset == Ozel` olduğu ve JSON round-trip'in kayıpsız çalıştığı (`UI-NET-AK-06,07`). |
| `WorldRulesConfig_PeacefulZeroAggro_And_Easy070_NeverClampedToOne` | `CreatureAggressionMultiplier = 0.00f` ve `0.70f` değerlerinin simülasyon köprüsünde `1.0f`'e ezilmediği (`DBG-UI-05`, `UI-NET-AK-08,09`). |
| `WorldSaveSlotManager_Create_Backup_Rename_Delete_IsAtomic` | Geçici dizinde `saves/<world_id>/world_meta.json` + `world_rules.json` oluşturma, `_backups/` yedekleme, yeniden adlandırma ve silmenin yetim dosya bırakmadığı (`DBG-SAVE-01`, `UI-NET-AK-04,05`). |
| `UserSettingsConfig_PersistsAll6OptimizationFlags_And_MigratesLegacyPrefs` | Daha önce kaybolan 6 performans bayrağının (`SubChunkPartialMeshing`..`ViewConeChunkStreaming`) JSON kaydet/yükle sonrasında `%100` korunduğu (`DBG-CFG-01`, `UI-NET-AK-16`). |
| `ActionKeybindRegistry_RebindUnbindsOldDefault_DetectsConflicts_BlocksSurvivalDebugKeys` | Yeniden atanan tuşta eski varsayılanın **asla** tetiklenmediği, `[F5]` çakışmasının kalktığı ve `[F7]/[F9..F12]` tuşlarının Survival modunda `false` döndüğü (`DBG-UI-03`, `UI-NET-AK-17,19`). |
| `ModalInputAndCursorStack_LifoOrder_PreventsCursorRelockAndInputLeak` | Mod Studio / Taş Yontma üstüne ESC açılıp kapatıldığında imlecin yanlışlıkla kilitlenmediği ve `ShouldBlockGameplayMovementAndCombat == true` kaldığı (`DBG-UI-02,04`, `UI-NET-AK-03`). |
| `ServerBrowserViewModel_5000Servers_FilterAndSort_Under2ms_ZeroGc` | `5.000` sunucu kaydında metin/bölge/ping/mod filtreleme ve sıralamanın `< 2.0 ms` sürdüğü ve `GC.GetAllocatedBytesForCurrentThread()` farkının `0 B` olduğu (`UI-NET-AK-13,28`). |

#### B. `Tests/StandaloneCoreTests/ScalableOnlineNetcodeTests.cs` (`16` Protokol, Gerçek UDP & Büyük Ölçek Stres Testi)
| Test Metodu | Simülasyon Ölçeği & Kabul Eşiği (`DOK1` / `DOK3`) |
| :--- | :--- |
| `WireProtocol_AckBitfield32_And_ReliableChannel_RecoversUnder10PercentPacketLoss` | `%10` rastgele paket kaybı ve sıra karıştırma altında `ReliableOrderedControl` mesajlarının `%100` eksiksiz/sıralı ulaştığı, `UnreliableLatestSnapshot` kanalının baş-hattı (HoL) bloklamadığı (`UI-NET-AK-23`). |
| `PacketFragmentAssembler_64KB_Lz4Chunk_SplitsTo1200Mtu_ZeroGcReassembly` | `64 KB` yükün `<= 1.200 B` MTU parçalarına bölünüp `0 B` steady-state tahsisle birebir aynı `XXH64` özetinde birleştiği (`UI-NET-AK-23`). |
| `RealUdpSocketTransport_ListenServerHost_And_4Clients_HandshakeAndTimeScaleAuth` | Gerçek işletim sistemi `127.0.0.1` UDP soketleri üzerinden 1 Host + 4 İstemci el sıkışması, `STRT-XXXX-XXXX` davet kodu çözümü, şifre/`NET-ERR-03`, mod uyuşmazlığı/`NET-ERR-05` ve uzak istemcinin `TimeScale` değiştirme isteğinin sunucuda reddedilmesi (`UI-NET-AK-10..12,15,22`). |
| `LanDiscoveryBeacon_And_ServerBrowserPingProbe_LocalhostRoundTrip` | `UDP 47777` LAN yayını ve `SC_PING / SC_PONG` yoklamasının gerçek soket üzerinden `< 15 ms` içinde doğru kural/oyuncu/RTT verisi döndürdüğü (`UI-NET-AK-11,13`). |
| `VoxelChunkLz4Stream_StratocraftNative_And_DeterministicStructureCollapse_Sync` | `StratocraftNativeBindings.CompressChunkLz4` ile `16×16×16` alt-yığın akışı + `500` parçalı bir yapıda `StructureCollapseNetHeader` (`64 B`) olayının `500` transform akışına göre `>%99.9` bant genişliği tasarrufuyla aynı kırılan parça kümesini ürettiği (`UI-NET-AK-26`). |
| `RitualBatteryCasLockTable_64Threads_100kAttempts_ZeroDuplication` | `75` ritüel batarya üzerinde `64` paralel iş parçacığının aynı anda yaptığı `100.000` ateşleme/hasat denemesinde her bataryanın **tam olarak 1 kez** tüketildiği (`0` kopyalama / `0` yarış hatası) (`UI-NET-AK-25`). |
| `VfxSpatialMortonMerger_300ImpactsIn50ms_CoalescesWithCubeRootRadius` | `50 ms` içinde `4×4×4 m` hücrelere düşen `300` patlamanın Morton kovalarında birleştiği ve $R_{\text{merged}} = (\sum r_i^3)^{1/3}$ küpkök yarıçap korunumunun doğrulandığı. |
| `Stress_200PlayerClanSiege_500SwarmPets_DynamicAoi_BandwidthAndTickBudget` | **200 eşzamanlı simüle oyuncu + 500 evcil hayvan/sürü (`SwarmAnchorNetPacket` `14 B`) + `1 Hz` Atmosfer AOI** kuşatma senaryosunda: istemci başı gelen trafik **`< 65 KB/sn`** (`<= 128 KB/sn` bütçesi altında), sunucu ağ/AOI tick ortalaması **`< 4.0 ms`** (`<< 16.6 ms`) ve kararlı durum **`0 B/tick` GC** (`UI-NET-AK-24,25,28`). |
| `Stress_1000PlayerMultiZone_4ColorCheckerboard_And_OfflineSleeperPersistence` | **`1.000` simüle oyuncu (`16 × 512×512 m ZoneTile`)** üzerinde 4-renkli dama tahtası paralel tick çizelgeleyicisinin veri yarışı olmadan `<= 16.6 ms` bütçesinde koştuğu; kopan oyuncunun `30 sn` jeton penceresi sonrası `STATE_OFFLINE_SLEEPING` olarak kaydedilip yeniden bağlandığında envanter/konumuyla uyandığı (`UI-NET-AK-25,27`). |

### 6.2 Canlı Unity 6 PlayMode Görsel Denetim Listesi (`docs/gorseller/UI_Online_*.png`)

Canlı PlayMode test paketi (`Assets/Tests/PlayMode/MainMenuAndOnlinePlayModeTests.cs`) çalıştırılarak aşağıdaki **6 kanıt ekran görüntüsü** üretilir ve piksel/yerleşim denetiminden geçirilir:
1. **`UI_Online_01_MainMenu_1080p_And_720p.png`:** Canlı 3B yüzen ada arka planı, sol navigasyon sütunu (`Devam Et`, `Tek Oyunculu`, `Arkadaşlarla Oyna`, `Çok Oyunculu`, `Ayarlar`, `Profil`, `Çıkış`), serbest imleç ve hem `1920×1080` hem `1280×720` çözünürlükte sıfır taşma (`UI-NET-AK-01,02`).
2. **`UI_Online_02_WorldManager_And_Ark6Tabs.png`:** Dünya kayıt kartları (`Seed`, `Boyut`, `Yedekle`, `Arkadaşlara Aç`) + 6 sekmeli ARK tarzı kaydırıcı/sayısal giriş/önayar ekranı (`UI-NET-AK-04..07`).
3. **`UI_Online_03_FriendsListenServer_InviteAndLan.png`:** 1-tık Oda Kur ekranı, `STRT-XXXX-XXXX` kopyalanabilir davet kodu, LAN otomatik keşif kartı ve Host Oyuncu Yönetim çekmecesi (`UI-NET-AK-10..12`).
4. **`UI_Online_04_ServerBrowser_Virtualized_And_RuleDrawer.png`:** `1.000+` satırlık sanallaştırılmış `MultiColumnListView`, renkli `ms` ping rozetleri, filtre çubuğu ve sağdaki Sunucu Kuralları + Zero-Trust Mod SHA-256 çekmecesi (`UI-NET-AK-13,15`).
5. **`UI_Online_05_Settings5Tabs_Rebind_And_Ultrawide21x9.png`:** 5 sekmeli Ayarlar (6 performans bayrağı + ses aygıtları + canlı tuş yeniden atama çakışma modali) ve `2560×1080 (21:9)` güvenli alan doğrulaması (`UI-NET-AK-02,16..18`).
6. **`UI_Online_06_LiveUdpCoop_Toast_EscLiveWorld.png`:** Gerçek `127.0.0.1:7777` UDP üzerinden bağlı Host + İstemci, senkronize voksel kazısı + kereste yerleşimi, görünür `GameplayToastFeedView` (`LastFeedbackText` çözümü) ve dünya durmadan açık `ESC` menüsü (`UI-NET-AK-20,21,26`).

---

## 7. Tam İzlenebilirlik Matrisi (`DOK1` `UI-NET-AK-01..28` & `DOK2` `DBG-*` $\rightarrow$ `DOK4` Teslimatları)

| `DOK1` Kriteri | Kapatılan `DOK2` Borcu | Uygulama Dalı & Dalga | Hedef Kod Dosyası | Doğrulayan Test / Kanıt |
| :---: | :---: | :---: | :--- | :--- |
| `UI-NET-AK-01..03` | `DBG-BOOT-01`, `DBG-UI-00,02,04` | `feat/main-menu-ui-ux` (`UI-1, UI-2`) | `StratocraftUiRootController.cs`, `MainMenuAndProfileView.cs`, `ModalInputAndCursorStack.cs`, `StratocraftUiTheme.uss` | `MainMenuAndWorldSettingsTests` + `UI_Online_01`, `UI_Online_05` |
| `UI-NET-AK-04..09` | `DBG-SAVE-01`, `DBG-UI-05` | `feat/main-menu-ui-ux` (`UI-1, UI-2`) | `WorldSaveSlotManager.cs`, `WorldRulesConfig.cs`, `WorldRulesPresets.cs`, `Stage1CreatureSimulationBridge.cs` | `MainMenuAndWorldSettingsTests` + `UI_Online_02` |
| `UI-NET-AK-10..12` | `DBG-NET-01` | Her İki Dal (`NET-2` + `UI-4`) | `UdpSocketNetworkTransport.cs`, `InviteCodeCodec.cs`, `LanDiscoveryBeacon.cs`, `AuthoritativeServerSession.cs`, `FriendsAndServerBrowserView.cs` | `ScalableOnlineNetcodeTests` + `UI_Online_03` |
| `UI-NET-AK-13..15` | `DBG-NET-01` | Her İki Dal (`NET-2, NET-5` + `UI-4`) | `ServerBrowserPingProbe.cs`, `ConnectionHandshakeManager.cs`, `ZoneTileAndHeadlessRunner.cs`, `DedicatedServerPackageExporter.cs` | `ScalableOnlineNetcodeTests` + `UI_Online_04` |
| `UI-NET-AK-16..19` | `DBG-CFG-01`, `DBG-UI-03` | `feat/main-menu-ui-ux` (`UI-1, UI-3`) | `UserSettingsConfig.cs`, `ActionKeybindRegistry.cs`, `SettingsPauseAndOverlaysView.cs` | `MainMenuAndWorldSettingsTests` + `UI_Online_05` |
| `UI-NET-AK-20..21` | `DBG-UI-01,04,06` | `feat/main-menu-ui-ux` (`UI-3`) | `SettingsPauseAndOverlaysView.cs` (`GameplayToastFeedView`, `Loading`, `Reconnect`), `LocalizationTableTrEn.cs` | PlayMode + `UI_Online_06` |
| `UI-NET-AK-22..27` | `DBG-NET-01..03` | `feat/scalable-online-netcode` (`NET-1..NET-5`) | `INetworkTransport.cs`, `StratocraftWireProtocol.cs`, `SpatialAoiGridIndex.cs`, `VoxelChunkLz4StreamService.cs`, `WorldEventAndCasReplicator.cs` | `ScalableOnlineNetcodeTests` (200p & 1000p Stres) + `UI_Online_06` |
| `UI-NET-AK-28` | `DBG-UI-00`, `DBG-CFG-01`, `DBG-NET-03` | Tüm Dalgalar (Kalite Kapısı) | Tüm `Stratocraft.UI` & `Stratocraft.Networking` (`0 diff` 4 sıvı dosyası) | `scripts/quality-gate.ps1` (`0 B/kare` GC, `<16 MB` VRAM, `0 Warning`) |
