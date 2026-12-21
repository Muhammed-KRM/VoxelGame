[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | **DOK3: Endüstri ve Benzer Projeler Araştırması** | [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

# DOK3 — Endüstri, Açık Kaynak ve Literatür Araştırması: Unity 6 UI Yığını ve Büyük Ölçekli Online Ağ Mimarisi

> **Doküman Ailesi (4'lü Mühendislik Paketi — `giris-menusu-ve-buyuk-olcekli-online-altyapi`)**
> 1. **[DOK1 — Hedef ve Gereksinim Dokümanı](./DOK1_HEDEF_VE_GEREKSINIMLER.md)** *(Biz Ne Yapmak İstiyoruz? — `UI-NET-AK-01..28`, `NET-ERR-01..07`)*
> 2. **[DOK2 — Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** *(Şu Anki Sistem Nasıl Çalışıyor? — `DBG-BOOT-01..DBG-NET-03`)*
> 3. **[DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Bu Doküman)](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** *(Başkaları Nasıl Yapmış?)*
> 4. **[DOK4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)** *(Nasıl Geliştireceğiz? — `feat/main-menu-ui-ux` & `feat/scalable-online-netcode`)*

> **Amaç ve Kapsam:** Bu doküman; Stratocraft'ın doğrudan FPS sahnesine düşen mevcut tek-oyunculu prototip akışından ([DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)), modern bir hayatta kalma / inşa / klan savaşı oyununun ihtiyaç duyduğu **tam kapsamlı Giriş Menüsü, ARK tarzı Sekmeli Dünya Kuralları, Arkadaşlarla Co-op (Listen-Server), Sunucu Tarayıcısı (Server Browser), Tam Ayarlar Yığını** ve **Anayasa ölçeğinde (16p Co-op $\rightarrow$ 64–200p Klan Kuşatması $\rightarrow$ 1.000+p Bölgesel Çoklu-Shard Dünya) sıfır-GC çevrimiçi ağ altyapısına** geçişi için endüstri standartlarını, açık kaynak kütüphaneleri, GDC/akademik ağ literatürünü ve mevcut Unity 6 (`6000.6.7f1`) paket ekosistemini karşılaştırmalı olarak inceler. İnceleme sonunda hem **UI katmanı** hem de **Ağ/Simülasyon katmanı** için **tek ve somut birer mimari kazanan** seçilerek doğrudan [DOK4](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) uygulama planına girdi sağlanır.

---

## 1. Unity 6 (`6000.6.7f1`) İçin UI Yığını Kararı: `UI Toolkit` vs `uGUI` vs `IMGUI`

### 1.1 Mevcut Depo Gerçekliği ve Kısıtlar

[`Packages/manifest.json`](../../Packages/manifest.json#L16-L28) incelendiğinde projede üç farklı Unity arayüz teknolojisinin de halihazırda kurulu olduğu görülür:
- **`UI Toolkit` (`com.unity.modules.uielements: 1.0.0`)** — [`manifest.json:27`](../../Packages/manifest.json#L27)
- **`uGUI` (`com.unity.ugui: 2.6.0`)** — [`manifest.json:16`](../../Packages/manifest.json#L16)
- **`IMGUI` (`com.unity.modules.imgui: 1.0.0`)** — [`manifest.json:22`](../../Packages/manifest.json#L22)
- **`Accessibility` (`com.unity.modules.accessibility: 1.0.0`)** ve **`Input System` (`com.unity.inputsystem: 1.20.1`)** — [`manifest.json:9,17`](../../Packages/manifest.json#L9)

Buna karşın [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) denetiminde kanıtlandığı üzere `Assets/_Stratocraft/UI/` dizini tamamen boştur (`0` dosya) ve mevcut `16+` kontrolcünün tamamı [`Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11580) içindeki tekil `OnGUI()` giriş noktasından **%100 IMGUI** ile çizilmektedir. Seçilecek yeni UI yığını şu **sert proje bütçelerine** uymak zorundadır:
1. **Steady-State GC Alloc = `0 B/kare`** (menü açıkken veya oyun içi HUD akarken çöp toplayıcı tetiklenemez).
2. **Toplam `Texture2D` VRAM Bütçesi `< 16.0 MB`** (arayüz için 8–32 MB'lık geleneksel PNG sprite atlasları **kullanılamaz**; vektörel/prosedürel kenarlık ve tekil SDF font zorunludur).
3. **`1280×720` (720p), `1280×800` (16:10 Steam Deck), `1920×1080`, `2560×1440`, `3840×2160` (4K) ve `21:9` / `32:9` Ultrawide** çözünürlüklerde sıfır taşma ve sıfır üst üste binme.
4. **`.NET 10` (`Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj`) Uyumluluğu:** [`Stratocraft.StandaloneCoreTests.csproj:29`](../../Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj#L29) satırı halihazırda `Assets\_Stratocraft\UI\**\*.cs` dosyalarını `.NET 10` test derlemesine dahil etmektedir. Dolayısıyla tüm görünüm modelleri (ViewModel), doğrulayıcılar ve JSON şemaları saf C# olmalı; yalnızca görsel bağlayıcılar `#if UNITY_5_3_OR_NEWER` altında çalışmalıdır.

---

### 1.2 Referans Oyunların Menü, Dünya Kuralları ve Sunucu Tarayıcısı Analizi

| Referans Oyun | Ana Menü & Atmosfer Sunumu | Dünya Kuralları / Kayıt Yönetimi | Arkadaşlarla Co-op (Listen-Server) | Genel Sunucu Tarayıcısı (Server Browser) | Stratocraft İçin Çıkarılan Tasarım Dersi |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **ARK: Survival Evolved / Ascended** | Canlı 3B biyom arka planı + sol dikey ana aksiyon sütunu | **Sol/Üst Sekmeli Gelişmiş Kural Editörü:** *General, Rules, World, Advanced* sekmelerinde her çarpan için hem **Slider** hem **doğrudan sayısal metin kutusu (`FloatField`)** + hazır zorluk şablonları | *Host Non-Dedicated Session*: Tek tıkla yerel dünyayı arkadaşlara açma, şifre ve `Tether/AOI` ayarı | Sanallaştırılmış binlerce satırlık tablo; harita, ping, doluluk, PvP/PvE, mod filtresi, *Favorites / My Survivors* | **80+ dünya çarpanını tek ekrana yığmak yerine 6 sekmeli (`Dünya, Hayatta Kalma, İnşaat, Felaketler, Savaş, Klan/PvP`) Slider + Sayısal Kutu + 5 Şablon (`Preset`) yapısıyla sunmak.** |
| **Valheim & V Rising** | Sisli, ışıklandırılmış canlı 3B dioramada karakter önizlemesi | Karakter ve Dünya kayıtlarının **ayrıştırılması** veya dünya kartlarında *Seed, Gün, Mod, Boyut, Yedekle (Backup)* rozetleri | **"Start Server / Community Server"** onay kutusu + **6–8 haneli Davet Kodu (`Join Code`)** ve şifre ile port açmadan bağlanma | Sekmeli (*Friends, Community, Favorites, History, Direct IP*) temiz liste ve anlık UDP ping rozeti | **Tek oyunculu bir dünyayı sıfır veri dönüşümüyle tek bir `"Arkadaşlara Aç (Host)"` anahtarıyla Listen-Server olarak başlatabilmek.** |
| **Minecraft & Hytale** | Temiz hiyerarşik kartlar, anında okunabilir birincil CTA butonları | Dünya oluşturma ekranında *Oyun Modu, Zorluk, Seed, Dünya Tipi* hızlı kartları + *"Gelişmiş Kurallar"* çekmecesi | **"Open to LAN"** (`UDP Broadcast` ile yerel ağda sıfır ayar keşfi) + davet akışı | Hızlı durum yoklaması (`Server List Ping` — MOTD, oyuncu sayısı, sürüm uyumu, `ms` gecikme) + doğrudan IP:Port | **Yerel ağ (`LAN Beacon`) keşfini otomatik çalıştırmak ve sunucu satırında sürüm/mod SHA-256 uyuşmazlığını bağlanmadan önce göstermek.** |
| **The Forest / Sons of the Forest & Astroneer** | Diegetic/temiz tipografi, minimum alt menü derinliği (`<= 2` tıkla oyuna giriş) | Görsel kayıt yuvaları (tarih, hayatta kalınan gün, zorluk etiketi, bozuk kayıt karantina uyarısı) | Lobi bekleme odası veya sıcak katılım (*Hot-Join*): Host dünyadayken arkadaşların akıcı dahil olması | Düşük gecikme ve arkadaş odaklı filtreleme | **Yeni oyuncuyu 80 slider ile korkutmamak: Varsayılan olarak 5 net Şablon Kartı (`Gerçekçi, Standart, Rahat, Hardcore, Yaratıcı`) gösterip detayları sekmelerde açmak.** |
| **Rust** | Sol sabit navigasyon rayı, canlı sunucu istatistikleri, haber/sürüm kartı | Sunucu tarafı deterministik `WorldSeed` + `WorldSize` | Doğrudan `connect ip:port` konsol/arayüz kısayolu | **5.000+ sunuculu** ultra hızlı sanallaştırılmış liste; *Official, Community, Modded, Favorites, History* sekmeleri, arama ve etiket (`Wipe`, `Clan`, `PvP`) çipleri | **Binlerce sunucu satırında `0` kare düşüşü için kesinlikle DOM/Satır Sanallaştırması (`Virtualized MultiColumnListView`) kullanmak.** |

---

### 1.3 Üç Unity 6 UI Yığınının 8 Kriterli Teknik Karşılaştırması

| Kriter | `UI Toolkit` (`com.unity.modules.uielements` — Unity 6) | `uGUI` (`com.unity.ugui: 2.6.0` + TextMeshPro) | `IMGUI` (`OnGUI` — Mevcut Prototip) |
| :--- | :--- | :--- | :--- |
| **1. Çizim & CPU Mimarisi** | **Retained-Mode Görsel Ağaç (C++ Yoga Flexbox + Dynamic Atlas):** Yalnızca kirlenen (`dirty`) düğüm yeniden hesaplanır; tüm menü paneli `1–3 Draw Call` içinde birleştirilir. | **GameObject + `RectTransform` + `Canvas`:** Her etiket, ikon ve slider ayrı bir `GameObject`/`Component`tir. Tek eleman değişiminde alt-Canvas geometrisi yeniden örülür (*Canvas Rebuild Spike*). | **Immediate-Mode:** Her karede `Layout` + `Repaint` (+ her fare/klavye olayında ekstra geçiş) olmak üzere tüm C# UI kodu baştan sona `2–5 kez/kare` çalışır. |
| **2. Steady-State GC (`0 B/kare`)** | **Mükemmel (`0 B/kare`):** Ağaç bir kez kurulur; kirli kontrolü (`dirty-check`) yapılmış ViewModel alanları yalnızca değer değiştiğinde güncellenir. *(Not: Sıcak HUD döngüsünde `display: none` yerine `visibility: Hidden` / `opacity: 0` kullanılarak Yoga relayout sıfırlanır.)* | **Orta/Riskli:** `UnityEvent` kutulamaları, `LayoutGroup` yeniden hesaplamaları ve dinamik liste `Instantiate/Destroy` çağrıları dikkat edilmezse kolayca GC üretir. | **Kötü:** `GUI.Button`, `GUIContent`, `GUIStyle` ve anlık string birleştirmeleri sürekli yönetilen yığın (managed heap) baskısı yaratır. |
| **3. Liste Sanallaştırması (5.000 Sunucu & 80+ Kural)** | **Yerleşik (`ListView` & `MultiColumnListView`):** 5.000 sunucu satırı bağlandığında bellekte yalnızca ekranda görünen `~18–22` satırlık `VisualElement` oluşturulur ve kaydırma sırasında sıfır tahsisle geri dönüştürülür (`Recycle`). | **Yok:** `ScrollRect` altına 5.000 sunucu eklendiğinde `~40.000 GameObject` oluşur ve oyun saniyelerce donar; özel nesne havuzu (*custom virtual scroll*) yazmak gerekir. | **Manuel:** `GUI.BeginScrollView` içinde görünür indeks kırpma elle yazılmak zorundadır; karmaşık çok sütunlu sıralama/filtreleme kırılganlaşır. |
| **4. Duyarlı Yerleşim (`1280×720` $\rightarrow$ `4K` / `21:9`)** | **Web Standardı Flexbox (USS):** `flex-grow`, `flex-shrink`, `min/max-width`, `%` boşluklar ve `PanelSettings` (`ScaleWithScreenSize 1920×1080` + kullanıcı `UI Ölçeği 0.75x..1.50x`) ile sabit piksel çakışmalarını kökünden bitirir. | **Anchor/Pivot + `CanvasScaler`:** İç içe `Horizontal/VerticalLayoutGroup` + `ContentSizeFitter` zincirleri karmaşık sekmeli formlarda çerçeve gecikmeli sıçramalara ve ağır CPU maliyetine yol açar. | **Manuel Matematik (`new Rect(x, y, w, h)`):** [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de belgelenen `Screen.height * 0.56f` ve `1920px` sabit ofset çakışmalarının doğrudan kök nedenidir. |
| **5. VRAM Bütçesi (`< 16.0 MB` `Texture2D` Sınırı)** | **`+0.0 MB` Sprite Atlas:** USS ile yuvarlatılmış köşeler (`border-radius`), kenarlıklar (`border-width/color`), yarı saydam paneller ve vektörel SVG/VectorImage ikonlar **hiç `Texture2D` harcamadan** GPU geometrisiyle çizilir; tek bir SDF font (`~0.5 MB`) yeterlidir. | **Yüksek Doku İhtiyacı:** Yuvarlatılmış kutular, çerçeveler, sekme arka planları ve buton durumları için `9-slice` PNG sprite atlasları gerekir (`4–16 MB` VRAM riski). | **`Texture2D` Tek-Piksel Boyama:** Mevcut kod onlarca `1×1` `Texture2D` üretir; modern tipografi ve kenar yumuşatma (AA) sunamaz. |
| **6. Kod-Öncelikli & Merge-Conflict Güvenliği** | **Tam C# + USS/UXML:** Binary `.prefab` veya `.unity` sahne yaması gerektirmez! Görsel ağaç modüler C# builder veya düz metin `.uxml`/`.uss` dosyalarıyla %100 Git diff-dostu olarak üretilir. | **Binary/YAML Prefab Bağımlılığı:** Karmaşık 6 sekmeli menü prefab'ları çoklu dal (`branch`) birleştirmelerinde ağır YAML çakışmaları üretir. | **Sadece C#:** Git dostudur ancak stil/yerleşim mantığı binlerce satırlık spagetti `OnGUI` metotlarına gömülür. |
| **7. Erişilebilirlik & Klavye/Gamepad Odağı** | **Yerleşik Focus Ring & Unity 6 `AccessibilityNode`:** `tabIndex`, yön tuşları/gamepad navigasyonu, `:focus` / `:hover` USS sözde sınıfları, yüksek kontrast tema değişkenleri (`--sc-*`) ve ekran okuyucu ağacı doğal olarak desteklenir. | `Selectable` komşuluk grafının dinamik sekmelerde elle bağlanması gerekir. | Klavye/gamepad odak halkası ve ekran okuyucu desteği yoktur. |
| **8. Mevcut `OnGUI` Menülerle Birlikte Yaşama (Göç Kolaylığı)** | **Sorunsuz Katmanlama:** `UIDocument` (`PanelSettings.sortingOrder`) yeni Ana Menü, Dünya Kuralları, Lobi, Sunucu Tarayıcısı, Ayarlar ve `ESC` Duraklatma ekranlarını anında devralırken; oyun içi niş `OnGUI` araçları (`Mod Studio`, `Stone Knapping`) merkezi `ModalInputAndCursorStack` arkasında kademeli taşınabilir. | Ek `EventSystem` + `Canvas` + `GraphicRaycaster` bileşenlerinin mevcut `OnGUI` tıklama kapılarıyla senkronize edilmesi ek köprü gerektirir. | Mevcut borcu büyütür; ölçeklenebilir ürün arayüzü hedefini karşılamaz. |

---

### 1.4 Kesin UI Kazananı: **Unity 6 `UI Toolkit` (`UIDocument` + USS Tema Değişkenleri + Saf C# MVVM)**

> **KARAR (TEK KAZANAN):** Stratocraft'ın tüm giriş menüsü, dünya/kayıt yöneticisi, ARK tarzı sekmeli dünya kuralı oluşturucusu, arkadaşlarla Co-op kurma/katılma ekranı, genel sunucu tarayıcısı, 5 sekmeli ayarlar menüsü, `ESC` duraklatma katmanı, yükleme ve yeniden bağlanma diyalogları için **kesin kazanan `UI Toolkit` (`com.unity.modules.uielements`) + Saf C# MVVM mimarisidir**.

**Seçim Gerekçeleri ve Uygulama Kuralları:**
1. **Sıfır Sprite-Atlas VRAM (`+0.0 MB` Doku):** Tüm kartlar, sekmeler, buton durumları (`:hover`, `:active`, `:focus`, `:disabled`), ilerleme çubukları ve ping rozetleri saf USS (`border-radius`, `border-color`, `background-color`) ve prosedürel `Painter2D` vektör çizimiyle üretilir; Anayasa'nın `< 16.0 MB` kaplama bütçesi %100 korunur.
2. **Sanallaştırılmış 5.000 Sunucu & 80+ Kural Formu:** `MultiColumnListView` (`fixedItemHeight = 36`) ile binlerce genel sunucu satırı ve sekmeli kural satırları `0 B` kaydırma tahsisiyle (`0 GC`) çalışır.
3. **`.NET 10` Doğrudan Test Edilebilirlik:** Tüm veri modelleri (`WorldRulesConfig`, `UserSettingsConfig`, `WorldSaveSlotManifest`), doğrulama kuralları, tuş çakışma matrisi (`ActionKeybindRegistry`), modal imleç yığını (`ModalInputAndCursorStack`) ve sunucu filtreleme mantığı (`ServerBrowserViewModel`) `UnityEngine` referansı olmadan saf C# olarak yazılır ve `dotnet test` altında milisaniyeler içinde doğrulanır.
4. **Strangler-Fig Göç Stratejisi ve `ModalInputAndCursorStack`:** [DOK2](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de tespit edilen imleç kilitleme, arka planda `WASD` yürüme ve tıklama yutma hatalarını kökünden çözmek için tüm `UI Toolkit` ekranları ve mevcut oyun içi `OnGUI` pencereleri tek bir LIFO `ModalInputAndCursorStack` yöneticisine bağlanır. Yığında en az bir modal açıkken FPS kamera/hareket/saldırı girdileri kesin olarak susturulur ve `CursorLockMode.None` korunur.

---

## 2. Büyük Ölçekli Online Altyapı ve Ağ Kütüphaneleri Araştırması

### 2.1 Aday Teknolojilerin Derinlemesine Analizi

Stratocraft'ın ağ katmanı dört farklı çalışma topolojisini **tek bir otoriter simülasyon çekirdeğiyle** desteklemelidir: **(1)** Tek Oyunculu (Singleplayer), **(2)** Arkadaşlarla Co-op Listen-Server (`2–16` oyuncu), **(3)** Ayrılmış Genel/Klan Sunucusu (`64–200` oyuncu) ve **(4)** Bölgesel Çoklu-Shard Kıtalar (`1.000+` oyuncu). Aday çözümlerin teknik analizi aşağıdadır:

| Teknoloji / Mimari | Mimari Paradigma | Hot-Path GC & Performans | `.NET 10` Saf C# Test & Headless Uyumu | Stratocraft Mevcut Kod Tabanı (`SoA + Saf C#`) İle Uyum | Kritik Avantaj / Elenme Nedeni |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **1. `Unity Netcode for Entities (NFE)`** (`com.unity.netcode: 6.6.0` — kurulu) | Saf DOTS ECS (`IComponentData`, `[GhostComponent]`, `UTP`) | **Mutlak `0 B` GC**, Burst paralel bit-packed delta snapshot, yerleşik `GhostDistanceImportance` | **Zayıf:** Unity ECS çalışma zamanı dışında (`dotnet test` `.NET 10`) çalışmaz. | **Düşük (Mevcut Faz 1–R7.5 için):** Mevcut `80.000+` satırlık inşaat (`Stage1RigidTimberBridge` SoA), sıvı beton, voksel ve dövüş kodu saf C# / hibrit yapıdadır; ECS `Entity` değildir. | **Tek başına ana katman seçilirse** tüm çalışan oyunun ECS Ghost'larına baştan yazılmasını zorlar (Anayasa `Bölüm 17 #3 & #11`'e aykırı). Yalnızca ileride `500+` saf ECS sürü köprüsü için opsiyonel alt adaptör olarak tutulmalıdır. |
| **2. `Unity Netcode for GameObjects (NGO 2.x)` + `Distributed Authority`** | `MonoBehaviour` / `NetworkObject` Prefab + UTP/UGS | Orta (Prefab/Component başına yönetim yükü) | **Yok:** `UnityEngine.GameObject` bağımlı. | **Çok Düşük:** `50.000` yapı parçası veya `1.000` sürü üyesine `NetworkObject` takmak belleği ve CPU'yu çökertir. | *Distributed Authority* istemciye otorite devrettiği için **Sıfır-Güven (Zero-Trust)** ritüel batarya CAS kilidi ve Kan İmzalı Kontrat kurallarını ihlal eder. **ELENDİ.** |
| **3. `Unity Transport (UTP 2.x)` + `Unity Relay` + `Unity Lobby`** | Düşük seviye yerel C++/Burst UDP sürücüsü & NAT delme rölesi | `0 B` GC (`NativeArray` / `DataStreamWriter`) | Unity bağımlı (yalnızca `#if UNITY_5_3_OR_NEWER` adaptörü olarak bağlanabilir). | **Yüksek (Taşıma Adaptörü Olarak):** Oyun mantığına karışmaz; sadece ham datagram taşır. | Port açamayan ev kullanıcılarının **6 haneli Davet Kodu (`Invite Code`)** ile arkadaşlarına bağlanması için `INetworkTransport` arkasında **opsiyonel `UtpRelayTransportAdapter`** olarak mükemmeldir. |
| **4. `Fish-Networking (v4)`** | `MonoBehaviour` / `NetworkObject` + Kod Üretimi (`Tugboat`/LiteNetLib) | Yaklaşık `0 B` hot-path GC, güçlü istemci tahmini | **Yok:** Üçüncü parti Unity paketi + `GameObject` yaşam döngüsü. | **Düşük:** Prosedürel SoA yapı parçaları ve voksel chunk akışı `NetworkObject` modeline uymaz. | Harici Asset bağımlılığı ve `.NET 10` bağımsız test kuralını bozması nedeniyle **ELENDİ.** |
| **5. `Mirror`** | Klasik `NetworkIdentity` / `NetworkBehaviour` (`kcp2k` / `Telepathy`) | Tek iş parçacıklı miras, `200+` oyuncu ve yoğun AOI'de yüksek CPU/GC yükü | **Yok:** `UnityEngine` bağımlı. | **Düşük:** Büyük ölçekli SoA/Voksel simülasyonuna uygun değil. | Ölçek ve mimari uyumsuzluk nedeniyle **ELENDİ.** |
| **6. `PurrNet`** | Modüler bileşen sahipliği + `LiteNetLib` tabanlı modern C# Unity ağı | Düşük/Sıfıra yakın GC, temiz RPC API'si | Harici Unity paketi; `MonoBehaviour` merkezli. | **Düşük-Orta:** Harici paket riski ve SoA/Voksel özel protokol ihtiyacını karşılamaması. | Harici bağımlılık yasağı ve özel bit-packed SoA ihtiyacı nedeniyle **ELENDİ.** |
| **7. `LiteNetLib` / Saf C# Sıfır-GC RUDP (`System.Net.Sockets`)** | Saf C# Non-Blocking UDP Soket + Özel Güvenilir/Güvenilmez Kanal Katmanı | **Tam `0 B/kare` GC** (`Span<byte>`, sabit halka tamponlar, `Socket.ReceiveFrom/SendTo` veya `SocketAsyncEventArgs`) | **%100 Tam Uyum:** Hem `.NET 10` (`StandaloneCoreTests` + bağımsız Linux/Windows Headless sunucu) hem Unity 6 (`Mono` & `IL2CPP`) üzerinde **sıfır harici DLL** ile birebir aynı kod çalışır! | **%100 Kusursuz Uyum:** Mevcut `AtmosphereAoiSyncPacket`, `SwarmAnchorNetPacket`, `FixedQ20_12` ve `StratocraftNative` (`CompressChunkLz4` / `ComputeXxh64`) ile doğrudan `Span<byte>` üzerinden konuşur. | **BİRİNCİL TAŞIMA VE PROTOKOL ÇEKİRDEĞİ KAZANANI.** Glenn Fiedler `Seq/Ack/AckBits32` başlığıyla birleştiğinde hem sıfır bağımlılık riski hem tam deterministik test sağlar. |
| **8. `ENet` (`ENet-CSharp`)** | Hafif C RUDP kütüphanesi + P/Invoke sarmalayıcı | Çok düşük CPU/bant genişliği yükü | Her hedef platform (Win/Linux/macOS/Konsol) için ayrı C binary derleme ve IL2CPP P/Invoke yönetimi gerektirir. | Orta | Saf C# RUDP aynı `16 B` başlığı sıfır ek native binary yüküyle sağladığı için gereksiz P/Invoke karmaşıklığı yaratır. **ELENDİ.** |
| **9. `KCP` (`kcp2k`)** | Agresif yeniden gönderimli (ARQ) düşük gecikmeli akış protokolü | Saf C# portu mevcut; ancak kayıp anında **%30–%40 ekstra bant genişliği** yakar | Saf C# olarak uyumlu. | **Kısmi:** KCP tüm veriyi güvenilir akış gibi kurtarmaya çalışır; sürekli oyuncu pozisyonu (`Snapshot`) için eski paketi yeniden göndermek zararlıdır (*Latest-State Wins* gerekir). | Yalnızca güvenilir kontrol kanalında agresif ARQ fikri referans alınır; ana taşıyıcı olarak bant genişliği israfı nedeniyle **ELENDİ.** |
| **10. `QUIC / MsQuic` (`System.Net.Quic`)** | IETF HTTP/3 UDP protokolü, yerleşik TLS 1.3 ve çoklu bağımsız akış | Ağır bağlantı el sıkışması, bağlantı başına yüksek bellek izi | **Kritik Risk:** Unity 6 IL2CPP gömülü çalışma zamanında `System.Net.Quic` / `libmsquic` yerel bağımlılığı taşınabilirlik kırılması yaratır. | Düşük | IL2CPP uyumsuzluğu ve küçük `20 B` girdi paketlerinde yüksek kriptografik çerçeveleme yükü nedeniyle **ELENDİ.** |

---

### 2.2 Endüstride `1.000+` Oyuncu Ölçeği: Server Meshing ve Dinamik Uzamsal Sharding İncelemesi

Tek bir fiziksel CPU çekirdeğinin veya tek bir sunucu prosesinin `1.000+` eşzamanlı oyuncuyu, yıkılabilir vokselleri, binlerce evcil hayvanı/sürüyü ve yapısal çöküş fiziğini aynı anda simüle etmesi fiziksel olarak imkânsızdır. Sektördeki öncü projeler bu duvarı **altı temel mimari desenle** aşmıştır:

1. **Minecraft Folia & Minestom (Bölgesel Çoklu-Çekirdek / *Regionized Multithreading*):**
   - *Sorun:* Geleneksel sunucular tüm dünyayı tek bir ana thread'de (`Main Thread`) tick'ler; haritanın kuzeyindeki dev bir patlama güneydeki oyuncunun TPS'ini çökertir.
   - *Çözüm:* Folia dünyayı birbirinden kopuk **Aktif Bölge Adalarına (*Active Region Islands*)** böler; her bölge kendi yerel varlık ve chunk kuyruğunu bağımsız bir CPU iş parçacığında paralel çalıştırır.
   - *Stratocraft Karşılığı:* Anayasa `Bölüm 2.6` ve `Bölüm 17 #11`'de tanımlanan **`512×512 m` (`32×32` chunk) `ZoneTile` + 4-Renkli Dama Tahtası (*4-Color Checkerboard*) Kilitsiz Paralel Tick** mimarisi tam olarak bu modeli uygular. Aynı rengi paylaşan (ör. `((ZoneX & 1) | ((ZoneZ & 1) << 1)) == color`) hiçbir `512×512 m` bölge ne yatayda ne çaprazda birbirine komşu olmadığı için, sınırlarındaki **`2-Voksel` (`32 m` varlık) Ghost Halo** tamponunu veri yarışı (*data race*) veya mutex kilidi olmadan paralel okuyabilir!

2. **Star Citizen (Ayrıştırılmış Replikasyon Katmanı / *Replication Layer & Server Meshing*):**
   - *Çözüm:* Simülasyon düğümleri (*Dynamic Game Servers*) istemcilerle doğrudan durum tablosu tutmaz; tüm varlık grafı ayrıştırılmış bir **Replikasyon / Ağ Geçidi Katmanında (*Replication Gateway*)** yaşar. Bir oyuncu A bölgesinden B bölgesine yürüdüğünde istemci bağlantısı kopmaz; Replikasyon Katmanı oyuncunun otorite sahipliğini (`Authority Handoff`) milisaniyeler içinde DGS-A'dan DGS-B'ye devreder.
   - *Stratocraft Karşılığı:* Oyun mantığı doğrudan ham UDP soketine değil `INetworkSession` / `ZoneTileRouterTransport` soyutlamasına yazdığı için, tek makinedeki `ZoneTile` iş parçacıkları `1.000+` oyuncu ölçeğinde çoklu makine (`ZoneWorker Process`) arkasındaki bir **Gateway/Router**'a sıfır oynanış kodu değişikliğiyle ayrılabilir.

3. **Pax Dei (Bulut-Yerel Uzamsal Vadiler ve Kalıcı İnşaat Sınırları):**
   - *Çözüm:* Kıta haritası binlerce oyuncuyu barındırırken her coğrafi vadi/bölge (`~150–200` oyuncu tavanı) ayrı bir sunucu düğümünde koşar; sınır bölgelerindeki oyuncu binaları uzamsal veritabanı (`RegionFileStore` karşılığı) üzerinden komşu bölgelere salt-okunur hayalet geometri olarak yansıtılır.

4. **Rust (`NetworkVisibilityGrid` + Agresif Uyku + Bit-Packed Snapshot):**
   - *Çözüm:* Tek bir sunucu prosesinde `300–1.000` oyuncuya ulaşmak için dünyayı ızgara AOI hücrelerine böler; oyuncu bulunmayan hücrelerdeki tüm AI/fizik varlıklarını `%0 CPU` uyku moduna alır ve istemci başına giden ağ trafiğini mesafe kademeli gönderim sıklığıyla sıkı bir bütçede tutar.

5. **SpacetimeDB (*BitCraft Online*) & Coherence:**
   - *Çözüm:* SpacetimeDB oyun durumunu bellek-içi ilişkisel tablolarda tutup atomik `Reducer` işlemleri ve uzamsal SQL abonelikleriyle istemcilere delta akıtır; Coherence ise bulut tabanlı şema-kod üretimi ve ilgi alanı yönlendiricisi sunar.
   - *Değerlendirme:* SpacetimeDB'nin "atomik işlem (CAS) ve temiz şema aboneliği" disiplini ritüel batarya ve klan kontratları için harika bir modeldir; ancak `240 Hz` yönlü kılıç çarpışması ve `60 Hz` XPBD yapı fiziği dış bir veritabanı motoruna devredilemeyecek kadar düşük gecikmeli bellek-içi SoA dizileri gerektirir.

---

## 3. Stratocraft Ölçeği İçin Bant Genişliği, CPU ve Bellek (`0-GC`) Matematiği

### 3.1 Eş-Merkezli Uzamsal AOI (`60 / 20 / 5 / 0 Hz`) ve Histerezis Matematiği

Mevcut [`SpatialAoiAndSwarmNetSystem.cs`](../../Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L52-L80) içindeki eş-merkezli frekans halkaları temel alınarak, sınır çizgisinde ileri-geri yürüyen varlıkların sürekli `Spawn/Despawn` paketi üretmesini önleyen **`+12 m` Histerezis Tamponu** ve yoğun kale kuşatmalarında devreye giren **Dinamik Kuşatma Daraltması (*Dynamic Siege AOI Contraction*)** aşağıdaki gibi tanımlanır:

| AOI Halkası | Yarıçap (Normal $\rightarrow$ Kuşatma `>96` Oyuncu) | Gönderim Hızı (`60 Hz` Sunucu Tick'inde) | İstemci Yumuşatma & Fizik Rolü | Ham `60 Hz`'e Göre Bant Genişliği Tasarrufu |
| :--- | :--- | :--- | :--- | :--- |
| **Tier 0 — Yakın Dövüş** | `0 – 25 m` (`0 – 20 m`) | **`60 Hz`** (Her Tick) | `240 Hz` Forte/Foible kılıç çarpışması, savuşturma (Parry), OBB geçmiş geri-sarma (*Rewind*) ve kısa Hermite interpolasyon | `%0` (Tam Hassasiyet) |
| **Tier 1 — Orta Çatışma** | `25 – 64 m` (`20 – 48 m`) | **`20 Hz`** (`3` Tick'te `1`, faz kaydırmalı: `(tick + id*7) % 3 == 0`) | Hız vektörlü Snapshot Interpolasyonu + `PackVisualEquipmentMask64` (`8 B`) görsel zırh/silah durumu | **`%66.7` Tasarruf** |
| **Tier 2 — Uzak Görünür** | `64 – 160 m` (`48 – 96 m`), Çıkış Histerezisi: `172 m` (`108 m`) | **`5 Hz`** (`12` Tick'te `1`, faz kaydırmalı: `(tick + id*7) % 12 == 0`) | Doğrusal pozisyon interpolasyonu + GPU Instanced / LOD çizim | **`%91.7` Tasarruf** |
| **Tier 3 — Ufuk / Uyku** | `> 172 m` (`> 108 m`) | **`0 Hz`** (AOI Dışı) | İstemciye **sıfır paket** gider (`OffScreenEntityRecord` `64 B` sunucu DES veya `STATE_OFFLINE_SLEEPING`). *(İstisna: `10.000 m` Felaket Titanları global `1 Hz` `24 B` spline parametresiyle yayınlanır.)* | **`%100` Tasarruf** |
| **Atmosfer AOI (`9×9` Hücre)** | Oyuncu merkezli `9×9` (`81` hücre) sinoptik pencere | **`1 Hz`** (`(tick + playerId*13) % 60 == 0`) | [`AtmosphereAoiSyncPacket.cs`](../../Assets/_Stratocraft/Networking/AtmosphereAoiSyncPacket.cs#L157-L167): Ölü-bant filtreli en anlamlı `<= 32` değişen hücre (`8 + 32×14 = 456 B/sn` tavan; sakin havada `8 B/sn`!) | **`< 0.45 KB/sn` Garanti** |

---

### 3.2 Delta-Snapshot Bit-Packing, `FixedQ20_12` Sabit Noktalı Dönüşümler ve `240 Hz` Yakın Dövüş Lag Compensation

1. **`FixedQ20_12` ile `18.000 m` Kıtada Sıfır Kayan Nokta Sapması:**
   - `FP32` (`float`) sayılar `16.384 m` ötesinde alt-milimetre hassasiyetini kaybeder ve farklı CPU mimarilerinde deterministik sapma yaratır.
   - [`FixedPointQ20_12.cs`](../../Assets/_Stratocraft/Core/Math/FixedPointQ20_12.cs#L12-L57) içinde tanımlı 32-bit işaretli **`FixedQ20_12`** (`20` tam bit + `12` kesir biti = `1 / 4096 ≈ 0.244 mm` sabit çözünürlük, `±524.288 m` menzil) otoriter sunucu simülasyonunda kanonik dünya koordinatı olarak kullanılır.
   - **Ağ Üzerinde AOI-Göreli Bit-Packing (`PlayerDeltaSnapshot`):** Her karede `3 × 4 = 12 B` tam koordinat göndermek yerine, oyuncunun son onaylı (`ACK`'li) baz durumuna (*Baseline Snapshot*) göre farkı **1-baytlık `ChangedMask` bit alanı** ile kodlanır:
     - `EntityNetId` (`ushort`, `2 B`) + `ChangedMask` (`byte`, `1 B`):
       - `Bit 0 (PosDeltaSmall)`: $\Delta X, \Delta Y, \Delta Z \in [-64, +63]\text{ cm}$ (`0.5 cm` adımlı `3 × 1 B` veya `3 × 12 bit = 5 B`) — koşan bir oyuncunun `60 Hz` kareler arası yer değiştirmesi `~11 cm` olduğundan `%99` durumda `5 B` yeterlidir! (Büyük sıçrama/ışınlanmada `Bit 1 (PosFullQ20_12)` = `12 B`).
       - `Bit 2 (LookAngles)`: `Yaw` (`10 bit` = `0.35°`) + `Pitch` (`6 bit` = `2.8°`) = **`2 B`**.
       - `Bit 3 (MotionAndCombatState)`: Hareket modu (`4 bit`) + Saldırı/Savuşturma yönü (`4 bit`) + Saldırı fazı (`8 bit`) = **`2 B`**.
       - `Bit 4 (VitalsQuantized)`: HP% (`1 B`) + Stamina/Posture% (`1 B`) = **`2 B`** (yalnızca değiştiğinde!).
       - `Bit 5 (EquipmentMask64)`: [`PackVisualEquipmentMask64`](../../Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L87-L105) (`ulong`, **`8 B`** — 15 parçalı zırh + silah + duruş + kopuk uzuv; **yalnızca ekipman veya uzuv durumu değiştiğinde** gönderilir, normal hareket karesinde `0 B`!).
     - **Sonuç:** Hareket halindeki bir uzak/yakın oyuncunun ortalama delta kaydı **`10–12 Bayt`**, sabit duran bir oyuncunun delta kaydı ise **`0 Bayt`**tır!

2. **`240 Hz` Yönlü Yakın Dövüş (Forte/Foible) Gecikme Telafisi (*Server-Side OBB Rewind*):**
   - İstemci her `60 Hz` girdi paketinde (`PlayerInputCommandPacket`, `20 B`) o `16.67 ms` dilimine ait **4 adet `240 Hz` (`4.16 ms`) alt-adım kılıç açısal hız/yörünge özetini** ve gördüğü uzak simülasyon zaman damgasını (`ClientRenderTick`) sunucuya yollar.
   - Sunucu her canlı/oyuncu için son `32` tick'lik (`~533 ms`, sabit dizi: `32 × 48 B = 1.5 KB/oyuncu`, `0 GC`) kapsül + kılıç/kalkan OBB geçmiş halkası (`MeleeLagCompensationHistory`) tutar.
   - Saldırı doğrulamasında sunucu hedef OBB'leri saldırganın tek-yön gecikmesi kadar geri sarar; ancak adil savuşturma (*Parry Fairness*) için geri sarmayı **maksimum `150 ms`** ile sınırlar (`Math.Clamp(rewindMs, 0, 150)`). Hedef oyuncu sunucu zamanında geçerli bir yönlü *Parry* penceresi açmışsa yüksek pingli saldırganın "geçmişten vurması" engellenir (*Defender Parry Priority*).

---

### 3.3 Yıkılabilir Voksel Chunk Akışı (`LZ4 + RLE`), CAS Ritüel Batarya Kilidi, Rijit Yapı Çöküşü, Sürü ve VFX Matematiği

#### A. Voksel Chunk Akışı (`Seed-Delta XOR` + `RLE` + Yerel `StratocraftNative` `LZ4/XXH64`)
- [`StratocraftNativeBindings.cs`](../../Assets/_Stratocraft/Core/NativeBridge/StratocraftNativeBindings.cs#L53-L73) içinde C++20 SIMD hızlandırmalı `CompressChunkLz4`, `DecompressChunkLz4` ve `ComputeXxh64` fonksiyonları **halihazırda derlenmiş ve kullanıma hazırdır** (`0` harici NuGet paketi!).
- **Katılım Anı İlk Yükleme (Initial Join Streaming):**
  1. İstemci zaten `WorldSeed`'i el sıkışmasında (`ServerWelcome`) alır. İnsan eli değmemiş (*Pristine*) chunk'lar için sunucu `65.536` vokseli ağdan **GÖNDERMEZ**; sadece `ChunkPristineBitmask` (`64` chunk için `8 Bayt`!) yollar ve istemci yerel SIMD üreticisiyle chunk'ı kendisi üretir (**`%100` ağ tasarrufu**).
  2. Değiştirilmiş `16×16×16` (`4.096` voksel = `16 KB` ham) alt-yığınlar (`Sub-Chunk`) önce `Seed-Delta XOR` + `Y-Katmanlı RLE` ile seyreltilir, ardından `CompressChunkLz4` ile ortalama **`180 – 620 Bayt`** boyuta sıkıştırılır (`XXH64` bütünlük mührüyle) ve `1.200 B` MTU dilimleri halinde hız-sınırlı (*Token-Bucket* `<= 128 KB/sn/istemci`) gönderilir.
- **Canlı Kazı / Madde Kristali Vakumu:** Tekil veya fırça kazılarında tüm alt-yığın gönderilmez; `VoxelEditBatchNetPacket` (`ChunkX:2B, ChunkZ:2B, SubChunkY:1B, EditCount:1B` + `N × [LocalVoxelIndex16:2B + VoxelValue32:4B]`) ile `10` voksellik bir kazı yalnızca **`66 Bayt`** tutar.

#### B. `75` Fiziksel Ritüel Batarya — İki Aşamalı `CAS` (`Interlocked.CompareExchange`) Anti-Dupe Kilidi
- Çok oyunculu hayatta kalma oyunlarındaki en yıkıcı açık, iki oyuncunun aynı mikrosaniyede aynı ritüel bataryayı ateşlemesi veya sökmesiyle oluşan **eşya/enerji kopyalama (*Duplication Exploit*)** hatasıdır.
- Sunucu tarafındaki `RitualBatteryCasLockTable`, her çok-bloklu batarya kök vokseli (`RootVoxelKey64`) için `int LockState` (`0 = Free`, `>0 = ActiveTransactionId`, `-1 = Destroyed`) tutar:
  1. **Faz 1 (Atomik Rezervasyon):** `Interlocked.CompareExchange(ref slot.LockState, txId, 0) == 0` başarılı olan **tek** iş parçacığı (`ZoneTile` worker veya paket işleyicisi) bataryanın `FNV-1a` (`< 500 ns`) topolojik bütünlüğünü ve şarjını doğrular. Yarışı kaybeden ikinci oyuncunun paketi anında `BatteryBusyOrConsumed` koduyla reddedilir.
  2. **Faz 2 (Commit veya Rollback):** Vokseller tüketilip etki üretildiğinde durum `-1` (`Consumed`) veya yeni şarj değeriyle `Volatile.Write(ref slot.LockState, 0)` olarak kapatılır. **Kopyalama olasılığı matematiksel olarak `0`'dır.**

#### C. Rijit Yapısal Çöküş Replikasyonu: Deterministik Tohum + Kırılan Parça Kimlikleri (`%99.95` Tasarruf!)
- **Naif Yaklaşımın Çöküşü:** `500` parçalık bir taş/ahşap kulenin yıkılışında `500` düşen parçanın pozisyon ve kuaterniyonunu `30 Hz`'de `200` oyuncuya yayınlamak:
  $$500 \text{ parça} \times 28\text{ B} \times 30\text{ Hz} = 420\text{ KB/sn (istemci başına)} \implies 200 \text{ oyuncuda } \mathbf{84\text{ MB/sn (672 Mbps)}}$$
  Bu trafik tek bir kule yıkımında sunucu ağ kartını anında doyurur.
- **Stratocraft Deterministik Olay Replikasyonu (`StructureCollapseNetEvent`):**
  - Hem sunucu hem istemciler aynı `Stage1RigidTimberBridge` SoA parça dizisine (`PieceId`) ve aynı `XpbdRigidTimberSolver` fizik çözücüsüne sahiptir.
  - Sunucu yapısal denge kırıldığında **yalnızca tek bir güvenilir olay paketi** yayınlar:
    `StructureId (4B) + ServerTick (4B) + ImpulseSeed (4B) + EpicenterQ20_12 (12B) + ImpulseDirHalf3 (6B) + SeveredCount (2B) + SeveredPieceIds (K × 2B)`.
  - Örneğin `16` destek parçasının kırılmasıyla tetiklenen `500` parçalık bir bina yıkımı ağda yalnızca **`32 + 32 = 64 Bayt` (TEK SEFERLİK!)** yer kaplar (`%99.95` tasarruf!). İstemciler görsel moloz düşüşünü aynı `ImpulseSeed` ile yerel XPBD çözücüsünde `60 FPS` akıcılıkla oynatır; `3.0 sn` sonra sunucu yerleşen (uyuyan) kalıcı enkaz parçaları için tek bir düşük frekanslı `SettledAnchorBatch` (`~200 B`) göndererek %100 konum mutabakatı sağlar.

#### D. Sınırsız Evcil Hayvan / Sürü (`SwarmAnchorNetPacket` `14 B`) ve `VFX Spatial Merger` (`50 ms` × `4×4×4 m` Morton Kovaları)
- **Sürü ve Evcil Hayvan Ordusu:** [`SpatialAoiAndSwarmNetSystem.cs:15-48`](../../Assets/_Stratocraft/Networking/SpatialAoiAndSwarmNetSystem.cs#L15-L48) içindeki **`14 Bayt`** `SwarmAnchorNetPacket` (`3×2B` `0.125 m` çapa + `2B` `SwarmSeed` + `2B` `AliveMemberBitmask16` + `1B` `ArchetypeId` + `1B` `ActiveCount` + `4B` `TargetEntityId`), `16` canlılık bir grubu tek pakette temsil eder. `512` yaratıklık bir Kanlı Ay ordusu `32` çapa grubundan oluşur; `5 Hz` uzak/orta güncellemede toplam maliyet केवल **`32 × 14 B × 5 Hz = 2.240 B/sn` (`2.2 KB/sn`)** olur! Yalnızca oyuncunun `< 25 m` kılıç menziline giren en yakın `<= 16` canlı bireysel `12 B` yakın dövüş durumuna yükseltilir.
- **VFX Spatial Merger (`50 ms` Penceresi × `4×4×4 m` 3B Morton Kovaları):**
  - Klan kuşatmasında aynı duvar kesitine `50 ms` (`3` sunucu tick'i) içinde `200` büyü/batarya/mancınık darbesi düştüğünde `200` ayrı VFX paketi göndermek hem ağı hem istemci GPU partikül dolum hızını (*fill-rate*) çökertir.
  - Sunucu `VfxSpatialMortonMerger`, dünyayı `4×4×4 m` hücrelere böler (`cell = floor(pos * 0.25f)`), 3B koordinatı 64-bit **Morton Kodu (`Z-Order Curve`)** anahtarına çevirir ve `50 ms` boyunca aynı kovaya düşen aynı arketipli patlamaları tek bir `MergedVfxMortonNetPacket` (`16 B`) içinde birleştirir. Enerji/hacim korunumu için birleşik yarıçap küpkök ($L_3$ normu) ile ölçeklenir:
    $$R_{\text{birleşik}} = \min\left(R_{\max},\; \left(\sum_{i=1}^{k} r_i^3\right)^{1/3}\right), \qquad I_{\text{birleşik}} = \min\left(I_{\max},\; \sum_{i=1}^{k} I_i\right)$$
    Böylece `200` darbelik yaylım ateşi `~8–12` birleşik kovaya (`< 192 Bayt`) iner; hem ağ patlaması hem GPU overdraw **`15×–25×`** azalır.

---

### 3.4 Üç Hedef Ölçek İçin Somut Bant Genişliği, CPU ve GC Bütçe Tablosu

*(Hesaplamalarda UDP/IPv4 `28 B` + Stratocraft RUDP `16 B` = `44 B` datagram başlığı altında birden fazla varlık kaydının **`1.200 B` MTU koalesans tamponunda (*Packet Coalescing*)** birleştirildiği baz alınmıştır.)*

| Metrik / Alt Sistem | Ölçek A: `16 Oyuncu` Listen-Server (Arkadaşlarla Co-op Host) | Ölçek B: `64–200 Oyuncu` Klan Savaşı Tek Shard (Dedicated Server) | Ölçek C: `1.000+ Oyuncu` Çoklu-Shard Kıtalar (`16 × ZoneTile` İşçi / Düğüm) |
| :--- | :--- | :--- | :--- |
| **Tipik AOI İçi Görünür Oyuncu Dağılımı** | Tier0 (`60Hz`): `3p`, Tier1 (`20Hz`): `6p`, Tier2 (`5Hz`): `6p` | *Yoğun Kuşatma (Dinamik AOI `96m`):* Tier0: `12p`, Tier1: `36p`, Tier2: `80p` (`>96m`: `72p` @ `0Hz`) | Bölge başına `~60–140p` aktif; oyuncu başına görünür dağılım Ölçek B tavanıyla sınırlı |
| **1. Oyuncu Delta-Snapshot Akışı (İstemciye Gelen)** | `(3×60 + 6×20 + 6×5) × 11 B` = **`3.63 KB/sn`** | `(12×60 + 36×20 + 80×5) × 11 B` = **`20.24 KB/sn`** | **`12.0 – 22.0 KB/sn`** (AOI tavanı sayesinde toplam dünya nüfusundan **bağımsız** $O(1)$!) |
| **2. Sürü & Evcil Hayvan (`SwarmAnchor` `14B` + Yakın `16` LOD0)** | `12` grup @ `5Hz` (`0.84 KB/sn`) + `8` yakın mob @ `30Hz` (`2.88 KB/sn`) = **`3.72 KB/sn`** | `32` grup @ `5Hz` (`2.24 KB/sn`) + `16` yakın mob @ `30Hz` (`5.76 KB/sn`) = **`8.00 KB/sn`** | **`4.0 – 8.5 KB/sn`** |
| **3. Atmosfer (`1Hz`) + VFX Merger + Yapı/Voksel Canlı Delta** | Atmosfer `0.45 KB` + VFX/Kazı/Yapı ort. `2.5 KB` = **`2.95 KB/sn`** | Atmosfer `0.45 KB` + Kuşatma VFX Merger (`1.8 KB`) + Yıkım/Voksel delta (`6.5 KB`) = **`8.75 KB/sn`** | **`5.0 – 10.0 KB/sn`** |
| **4. UDP/RUDP Çerçeveleme Yükü (`44 B` × `~45 pkt/sn`)** | **`~1.98 KB/sn`** | **`~2.40 KB/sn`** (`60 Hz` koalesanslı datagram) | **`~2.40 KB/sn`** |
| **İSTEMCİ BAŞINA TOPLAM İNDİRME (Ingress)** | **`~12.3 KB/sn` (`~98 Kbps`)** *(İlk chunk akışı anında geçici `+64 KB/sn`)* | **`~39.4 KB/sn` (`~315 Kbps`)** *(Ağır kuşatma zirvesinde `< 65 KB/sn`)* | **`~25 – 45 KB/sn` (`< 400 Kbps`)** |
| **İSTEMCİ BAŞINA TOPLAM YÜKLEME (Egress `60Hz` Girdi)** | `60 Hz × (44 B + 20 B)` = **`3.84 KB/sn` (`~31 Kbps`)** | **`3.84 – 4.50 KB/sn` (`~36 Kbps`)** | **`3.84 – 4.50 KB/sn` (`~36 Kbps`)** |
| **SUNUCU / HOST TOPLAM ÇIKIŞ BANT GENİŞLİĞİ** | `15 uzak istemci × 12.3 KB/sn` = **`~185 KB/sn` (`~1.48 Mbps` Ev Upload Dostu!)** | `200 istemci × 39.4 KB/sn` = **`~7.88 MB/sn` (`~63 Mbps` — Standart `1 Gbps` VPS'in `%6.3`'ü!)** | `1.000 istemci × 35 KB/sn` = **`~35 MB/sn` (`~280 Mbps` tüm küme / Gateway toplamı)** |
| **Sunucu Ağ + AOI Serileştirme CPU Süresi (`60 Hz` = `16.67 ms` bütçe)** | **`< 0.25 ms / tick`** (Tek çekirdekte önemsiz) | **`~1.8 – 2.9 ms / tick`** (`SpatialAoiGridIndex` + sıfır-kopya `Span<byte>` delta kodlayıcı) | **İşçi düğüm / çekirdek başına `< 2.2 ms / tick`** (4-renkli `ZoneTile` paralelliği) |
| **Steady-State Yönetilen Bellek Tahsisi (GC Alloc)** | **`0 B / tick`** | **`0 B / tick`** | **`0 B / tick`** |

---

## 4. Kesin Ağ Mimarisi Kazananı: Katmanlı, Sıfır-Bağımlılık Riskli, Saf C# Otoriter Ağ Motoru

> **KARAR (TEK MİMARİ KAZANANI):** Stratocraft, üçüncü parti `MonoBehaviour` ağ kütüphanelerine veya tüm oyunun zorunlu ECS yeniden yazımına kilitlenmek yerine; **`INetworkTransport` soyutlama dikişi (*seam*) üzerine kurulu, %100 `.NET 10` ve Unity 6 IL2CPP uyumlu, Sıfır-GC Saf C# Otoriter İstemci-Sunucu Protokolü (`Stratocraft.Networking`)** kullanacaktır.

```mermaid
flowchart TD
    subgraph Gameplay["Oynanış ve Fizik Katmanı (Tek Kod Yolu - Değişmez)"]
        SIM["Otoriter Simülasyon Çekirdeği<br/>(WorldRulesConfig, Voxel, Stage1RigidTimberBridge SoA,<br/>240Hz Melee Rewind, CAS Battery, Swarm Flow-Field)"]
    end

    subgraph NetCore["Stratocraft.Networking (Saf C# / 0 B GC / .NET 10 Test Edilebilir)"]
        SESSION["AuthoritativeServerSession & NetworkClientSession<br/>(Handshake, Mod SHA-256, Reconnect Token, Sleeper Body)"]
        AOI["SpatialAoiGridIndex (60/20/5/0 Hz + Dinamik Kuşatma Daraltması)<br/>Bit-Packed Delta + LZ4 Chunk Stream + Collapse Seed + VFX Merger"]
        RUDP["StratocraftWireProtocol (16B Header: Magic, Channel, Seq, Ack, AckBits32)<br/>1200B MTU Parçalama & Yeniden Birleştirme"]
        IFACE{{"INetworkTransport (Sıfır-GC Span Tabanlı Taşıma Dikişi)"}}
    end

    subgraph Transports["Tak-Çıkar Taşıma Adaptörleri (Sıfır Oynanış Kodu Değişikliği)"]
        T1["1. InMemoryLoopbackTransport<br/>(Singleplayer: 0 ms, 0 Soket, SPSC Halka Tampon)"]
        T2["2. UdpSocketNetworkTransport<br/>(Listen-Server 16p & Dedicated 64-200p:<br/>Non-Blocking UDP 7777 + LAN Beacon 47777 + Ping Probe)"]
        T3["3. UtpRelayTransportAdapter (#if UNITY)<br/>(Port Açmadan 6-Haneli Davet Kodu ile NAT Delme / Relay)"]
        T4["4. ZoneTileRouterTransport (Faz MMO 1000+p)<br/>(512x512m 4-Renkli Dama Tahtası + 2-Voksel Ghost Halo Gateway)"]
    end

    SIM <--> SESSION
    SESSION <--> AOI
    AOI <--> RUDP
    RUDP <--> IFACE
    IFACE --> T1
    IFACE --> T2
    IFACE --> T3
    IFACE --> T4
```

### Neden Bu Mimari Tüm Alternatifleri Ezer?
1. **Tek Oyunculu = Çok Oyunculu (Sıfır Çatallanma):** Tek oyunculu modda dahi oyun `InMemoryLoopbackTransport` üzerinden `AuthoritativeServerSession`'a bağlanır. Böylece tek oyunculuda çalışan her dünya kuralı (`WorldRulesConfig`), zaman ölçeği yetkisi (`CanModifyTimeScale`), voksel kazısı ve yapı çöküşü çok oyunculuda **ilk günden %100 aynı kod yolundan** geçer.
2. **Sıfır Harici Paket Riski & Tam `.NET 10` Hızı:** `UdpSocketNetworkTransport`, `ReliableUdpChannelProcessor`, `SpatialAoiGridIndex`, `RitualBatteryCasLockTable` ve `VfxSpatialMortonMerger` sınıflarının tamamı Unity editörü açılmadan `dotnet test Tests/StandaloneCoreTests` altında **200 ila 1.000 simüle oyuncuyla** birkaç saniyede deterministik stres testine sokulabilir.
3. **Mevcut Yerel C++20 Gücünün Doğrudan Kullanımı:** Harici sıkıştırma/kripto paketi aramak yerine depoda zaten çalışan [`StratocraftNativeBindings`](../../Assets/_Stratocraft/Core/NativeBridge/StratocraftNativeBindings.cs#L53-L121) (`CompressChunkLz4`, `DecompressChunkLz4`, `ComputeXxh64`, `VerifyContractEd25519`) doğrudan ağ katmanına bağlanır.
4. **Geleceğe Tam Açık (`UTP/Relay` ve `1.000+p ZoneTile Meshing`):** Ev kullanıcısı arkadaş davetinde NAT arkasındaysa `INetworkTransport` altına `UtpRelayTransportAdapter` takılır; resmi klan sunucusu `1.000+` oyuncuya büyüdüğünde `ZoneTileRouterTransport` devreye girer — **üstteki hiçbir oynanış veya paket serileştirme kodu yeniden yazılmaz**.

Bu araştırma kararlarının somut dal (`branch`), dosya, C# sınıf/struct imzası, JSON şeması, ikili UDP tel formatı ve stres testi uygulama adımları [DOK4: Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) dokümanında eksiksiz tanımlanmıştır.
