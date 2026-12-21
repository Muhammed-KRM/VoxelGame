# DOK3 — Endüstri, Benzer Projeler ve Unity 6 Literatür Araştırması

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - [DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)** *(Bu doküman)*
> - [DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Araştırma Ekseni ve Karşılaştırılan Referanslar

[DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) tarafından teşhis edilen 5 temel mimari hastalığı (modal/tuş çakışması, HUD yığılması, Katman 2/3 sessiz silinme, hava/tork/kürleme kopukluğu ve Save/Load v4 şema kaybı) kalıcı biçimde çözmek için 6 referans oyun (**Valheim**, **Vintage Story**, **Minecraft**, **Sons of the Forest**, **Grounded**, **Rust**) ile **Unity 6 (`6000.6`) resmi dokümantasyonu** (Input System, Physics `RaycastNonAlloc`, UI performansı, `ObjectPool<T>` ses havuzu) 5 eksende analiz edilmiştir.

---

## 2. Eksen (a): Bağlamsal Araç Girdisi ve Çakışmayan HUD Geri Bildirimi

### 2.1. Endüstri Referansları (*Rust*, *Minecraft*, *Valheim*)
- ***Rust* (Building Plan + Hammer Ayrımı & Tap vs Hold):**
  - *Rust*, inşa araçlarında `LMB` = birincil yerleştirme/onarma, `RMB Tap` = tekil hızlı eylem, `RMB Hold` (`> 0.18 s`) = radyal seçim veya toplu işlem prensibini katı biçimde ayırır. Oyuncu aynı tuşun hem anlık tıklama hem basılı tutma davranışını karıştırmaz; çünkü basılı tutma eşiği dolmadan bırakılan tıklama tekil eylemi (ör. sıva/badana), eşik geçildikten sonraki sürükleme ise toplu modu (ör. Hold-Drag örme) çalıştırır.
  - HUD geri bildirimleri ekranın kenarında sabit kapasiteli (`3–5` satır) **öncelik kuyruklu bildirim yığını (Notification Priority Queue)** kullanır: `High` (Kaynak yetersiz / Yapısal engel) > `Medium` (Uyarı / Kilitli) > `Low` (Bilgi / Toplama). Böylece kritik hata mesajı, sıradan bilgilendirme tarafından asla ezilmez.
- ***Minecraft* (Action Bar & Crosshair Tekil Bağlam):**
  - Kısa durum mesajları (ör. *"Yatak çok uzak"*, *"Kapı kilitli"*) sıcak çubuğun hemen üstünde tek bir **Action Bar** kanalından geçer; tüm sistemler aynı kanala yazar, yeni mesaj eskisini temizce iter.
- ***Valheim* (Crosshair Altı Tekil Etkileşim Kutusu):**
  - Oyuncunun baktığı tek nesne (fırın, sandık, kapı, araba) crosshair altında **yalnızca tek etkileşim etiketi** üretir (`[E] Kullan / [Shift+E] Toplu Ekle`). Birden fazla alt sistem asla aynı `y` koordinatına bağımsız çizim yapmaz.

### 2.2. Stratocraft Çıkarımı
1. **`ToolTrowel` Tap/Hold Ayrımı:** Site-Link bağlıyken `RMB` basılı tutma (`> 0.18 s` veya `> 12 px` imleç hareketi) Hold-Drag oturumunu başlatır; kısa `RMB` tıkı (`<= 0.18 s`) doğrudan tekil sıva/badana uygular. HUD metni her modda tutarlı olarak `[Sağ Tık Basılı Tut + Sürükle]` (ve kısa tıkta `[Sağ Tık] Sıva/Badana`) gösterir.
2. **`HudNotificationStack` (0 B/kare):** `LastFeedbackText` atamaları tek bir sabit boyutlu halka/öncelik dizisine (`struct HudToastEntry[6]`, `0 B` alloc) akar; ekranda aynı anda en fazla 3 satır çizilir.
3. **`CrosshairPromptSlot` Tekil Arabulucusu:** Hava enstrümanı, kamp ateşi, bloomery, el arabası, kapı/iç mekân ve genel etkileşim tek bir kare-bazlı öncelik arabulucusuna (`SubmitCrosshairPrompt(priority, title, body)`) başvurur; `OnGUI` sonunda yalnızca kazanan tek kutu çizilir.

---

## 3. Eksen (b): Çok Katmanlı Ağır Taşıma ve Sessiz Silinme Yerine Fiziksel Zemin Düşüşü

### 3.1. Endüstri Referansları (*Sons of the Forest*, *Grounded*, *Valheim*)
- ***Sons of the Forest* (Fiziksel Kütük / Taş Taşıma & Dünya Bırakma):**
  - Ağır öğeler (kütük, taş) asla envanter ızgarasına girmez; doğrudan kollara/omuza alınır. Kollar doluyken yeni bir ağır öğe üretilir veya sökülürse oyun öğeyi **asla silmez** — doğrudan yere fiziksel nesne (veya en yakın depolama rafına/kızak üzerine) düşürür.
- ***Grounded* (Stem/Grass Plank Pallet & Armful Carry):**
  - Oyuncu kollarında sınırlı sayıda ağır parça (ör. 5–8 kalas) taşır; envanter dolduğunda veya söküm yapıldığında parçalar fiziksel olarak zemine düşer ve yakındaki paletler bunları otomatik veya tek tuşla (`[E]`/`[Shift+E]`) toplar.
- ***Valheim* (Ağırlık Limiti & Fiziksel Çanta/Araba Aktarımı):**
  - Kapasite aşımında craft/toplama işlemi ya üretimi güvenli biçimde reddeder (malzeme/çıktı tüketilmez!) ya da fazla çıktıyı oyuncunun ayağının dibine fiziksel dünya nesnesi olarak bırakır.

### 3.2. Karşılaştırma Tablosu ve Stratocraft Çıkarımı

| Durum | Mevcut Stratocraft Hatası ([DOK2 §2.2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#22-hayatta-kalma-modunda-katman-23-eşyalarının-sessizce-silinmesi)) | *Sons of the Forest* / *Grounded* Standardı | Stratocraft Hedef Çözümü (`TryDeliverHarvestOrStationOutput`) |
| :--- | :--- | :--- | :--- |
| İstasyon Katman 2/3 Çıktısı | `ReadyOutputCount = 0` önce sıfırlanır, envanter reddeder -> **EŞYA YOK OLUR**. | Önce eller/araba, sonra zemin; teslim edilemiyorsa istasyonda kalır. | 4 kademeli güvenli teslimat: `1) Cep (sadece T1)` -> `2) El/Omuz/Hod` -> `3) 4m Palet/El Arabası` -> `4) Zemin Dünya Nesnesi`. Hepsi başarısızsa `ReadyOutputCount` **dokunulmaz**. |
| `[K]` Yapı Sökümü | Kiriş/kalas/çelik envantere itilir -> red -> **SİLİNİR**. | Sökülen malzeme doğrudan fiziksel parça olarak zemine düşer. | Katman 2/3 söküm iadeleri doğrudan yakın palete veya oyuncunun önüne fiziksel parça/yığın olarak bırakılır. |
| Hotbar Kütle Denetimi | `if (!isHotbar)` kütle tavanını bypass eder -> `200 kg` kilitlenme. | Tüm üzerinizdeki yük tek toplam ağırlık tavanına dahildir. | `Hotbar[0..8]` + `Backpack[24]` toplam kütle denetimi birleştirilir (`BackpackMaxMassKg` / kemer sınırı). |

---

## 4. Eksen (c): Hava/Yağmur Bozulması, Çatı Korumalı Kürleme ve Mekanik Tork Ağları

### 4.1. Endüstri Referansları (*Valheim*, *Vintage Story*)
- ***Valheim* (Parça-Bazlı `Sheltered` Kontrolü & Yağmur Hasarı):**
  - *Valheim*, yağmur hasarı ile yapısal stabiliteyi kesin biçimde ayırır ve her parça / oyuncu için **yukarı yönlü dikey raycast** ile üstünde çatı bulunup bulunmadığını (`Sheltered`) hesaplar. Çatı altındaki ahşap yağmurda `%0` hasar alırken, çatı sınırının 10 cm dışındaki parça ıslanır.
- ***Vintage Story* (Mekanik Tork Ağı — Yel Değirmeni, Su Çarkı, Şaft, Yük/Tork Dengesi):**
  - *Vintage Story*'de her mekanik ağ bir **üretici** (Yel Değirmeni rüzgâr hızı & irtifa; Su Çarkı akan su debisi), **iletici** (ahşap şaft, dişli, kavrama) ve **tüketici** (değirmen taşı, şahmerdan, kırıcı, karıştırıcı) düğümlerinden oluşur.
  - Her tüketici ağa sabit bir **tork yükü (Nm)** bindirir. Toplam talep üretimi aşarsa ağ yavaşlar veya durur (*stall*); kavrama/bağlantı ile tüketici devreye alınıp çıkarılır ve dönen şaftlar/çarklar görsel olarak mevcut açısal hızla (`omegaRadPerSec`) döner.
  - Gıda ve bağlayıcı bozulması kümülatif çevresel maruziyete (yağmur, sıcaklık, mahzen/kiler çarpanı `0.3×`) bağlı gerçek kalıcı durum değişimi yaratır; sadece uyarı mesajı basıp sıfırlanmaz.

### 4.2. Unity 6 Fizik Performansı (`RaycastNonAlloc` & `0 B/kare` GC)
- Unity 6 resmi performans rehberine göre periyodik çatı/yağmur koruma kontrollerinde `Physics.RaycastAll` yerine önceden ayrılmış `private readonly RaycastHit[] _shelterHitBuf = new RaycastHit[4];` ile `Physics.RaycastNonAlloc` kullanılmalıdır.
- Her karede tüm 500 parçaya raycast atmak yerine **zaman-dilimli (time-sliced) yuvarlak kuyruk** (ör. saniyede `<= 16` parça veya yalnızca ıslak/kürlenmemiş `CureRatio01 < 1.0f` parçalarda `0.5 s` periyotla + `SiteTarpaulinShed` O(1) AABB/yarıçap kontrolü) kullanılarak `0 B/kare` GC ve `< 0.05 ms` CPU maliyeti garanti edilir.

### 4.3. Stratocraft Çıkarımı
1. **Gerçek İklim Köprüsü:** `_ambientTempCelsius` ve `activeRainNowForBinders` her adımda `_rigidTimberBridge.WeatherAmbientTempC` / `WeatherUnderRain` alanlarına aktarılır.
2. **Parça-Bazlı `IsPieceShelteredFromRain`:** Önce ucuz O(N_shed) `SiteTarpaulinShed` örtü kutusu kontrolü, ardından yalnızca kürlenmemiş parçalarda zaman-dilimli dikey `RaycastNonAlloc` (üstte çatı/döşeme parçası var mı?) yapılır.
3. **Gerçek Yağmur Bağlayıcı Bozulması:** `SiteMaterialPileRecord` (`CementAndLimeStack`), el arabası kargosu ve açık çuvallar yağmur altında branda/çatı dışındaysa kalıcı `MoistureSpoilage01` biriktirir; eşik aşıldığında `SubId = 1` (topaklanmış/bozuk) olur ve harç/beton mukavemeti `%15`e düşer.
4. **Canlı Tork Ağı:** `WaterwheelAssembly` yerleştirildiğinde yakındaki voksel su hücresinin derinlik/akış hızını (dondurulmuş sıvı dosyalarını **değiştirmeden**, yalnızca salt-okunur okuma API'siyle) örnekler; `TryLinkTorqueShaft` iki istasyon arasında dönen 3B ahşap/demir mil oluşturur; `ContinuousPaddleMixer` `ConcreteMixingTrough` üzerine bağlanıp tork varken otomatik karıştırır ve `Pot-Life`'ı duraklatır.

---

## 5. Eksen (d): Modal Girdi Yığını ve Sabit Varsayımsız Tuş Yeniden Atama (Unity 6 Resmi)

### 5.1. Unity 6 Resmi Input System & Modal Stack Deseni
Unity 6 resmi **Input System (`1.11+`) Runtime Rebinding** ve **Modal UI Stack** belgelerine göre:
1. **Tek Kaynaklı Eylem / Tuş Çözümleyici (No Hardcoded Fallback):** Bir eyleme özel tuş (`overridePath` / `Stage1GameSettings.Key*`) atandığında sistem **yalnızca** aktif bağlamayı okur; asla `KeyRebound || KeyCode.OldDefault` şeklinde mantıksal VEYA (`||`) birleştirmesi yapmaz. Aksi hâlde kullanıcı `E`'yi `F`'ye atadığında `E` tuşu başka bir eyleme atansa bile eski eylemi tetiklemeye devam eder (çift tetikleme hatası).
2. **Action Map / Modal Yığın İzolasyonu:** Herhangi bir etkileşimli pencere (Mod Studio, Taş Yontma, Yaratıcı Katalog, Sandık, ESC, Yaralı/Ölüm Ekranı, Radyal Çark, Vücut İnceleme) açıldığında `Gameplay` girdi haritası (hareket, savaş, sarf, kamera, sıcak kısayollar) tek bir üst kapıda askıya alınır (`ModalInputGuard`).
3. **İmleç Referans Sayımı / Tekil Politika:** İmlecin kilitlenip kilitlenmeyeceğine her pencere kendi kafasına göre karar vermez; tek bir `ResolveDesiredCursorLockState()` fonksiyonu tüm aktif modal bayraklarını tarar. Altta tek bir modal bile açıksa ESC kapandığında veya pencere içine sol tıklandığında imleç **serbest (`CursorLockMode.None`)** kalır.
4. **`OnGUI` Olay Geçişi:** `NeedsUnlockedCursor` doğruysa `OnGUIInner` fare/klavye olaylarını (`MouseDown`, `MouseUp`, `KeyDown`) asla erken `return` ile yutmaz; böylece `GUI.Button` tıklamaları (Taş Yontma, Yaralı `[R] PES ET`, Mod Studio) eksiksiz işlenir.

---

## 6. Eksen (e): Güvenli İkili Save/Load Şema Sürümleme ve Geriye Dönük Uyumluluk

### 6.1. Endüstri Standardı (Chunked Binary + Bitmask Flags + Chained Migration + Atomic Write)
Oyun motorları ve yüksek yoğunluklu sandbox sistemlerinde (`Minecraft` NBT/Anvil, `Factorio` binary chunks, `Vintage Story` ProtoBuf/chunked state) ikili kayıt dosyalarının veri kaybı ve sürüm kırılması yaşamaması için 4 altın kural uygulanır:

1. **Uzunluk-Önekli Bloklar (Length-Prefixed Chunks) & Sürüm Numarası:** Yeni alanlar (`_pieceSettlementFlags`, `CargoCarriers`, `PotLifeEntries`, `ArchitecturalStations`, `TorqueNetwork`) mevcut `v4` ikili düzenini kırmadan **`formatVersion = 5`** (veya `v4` sonrasına uzunluk-önekli uzantı bloğu) olarak eklenir. Eski `v4` kayıtları okunurken yeni alanlar güvenli varsayılanlarla yüklenir (`v4 -> v5` geriye dönük tam uyumluluk).
2. **Durum Bayrakları (Bitmask Flags) Eksiksiz Serileştirme:** `_pieceSettlementFlags` gibi yapısal koruma bitmask'ları (`bit0 = IsSettlement`, `bit1 = PlayerModified`) asla geçici önbellek gibi sıfırlanmaz; parça ikili kaydının birinci sınıf `byte` alanı olarak yazılır/okunur.
3. **Yükleme Sonrası Tam Görsel ve Sistem Senkronu (Post-Load Reconciliation):** İkili veri okunduktan hemen sonra tüm alt sistemler (1) eski sahne kalıntılarını temizler (`ConcreteSlurrySystem.ClearAll()` -> yükle -> `ViscousConcreteSlurryVisualController.SyncFromSystem()`), (2) yüklenen araç/istasyon/tork düğümlerinin 3B görsellerini ve çarpıştırıcılarını yeniden inşa eder.
4. **Atomik Yazım (`*.tmp` -> Flush -> Replace):** Kayıt işlemi sırasında elektrik kesintisi veya çökme olasılığına karşı önce geçici dosyaya yazılır, doğrulandıktan sonra asıl kayıtla atomik olarak değiştirilir.

### 6.2. Unity 6 `ObjectPool<T>` Ses Havuzu Standardı
Unity 6 resmi performans rehberine göre çalışma zamanında `new GameObject` + `AddComponent<AudioSource>` çağırmak yerine sabit boyutlu (ör. `16` adet 3B SFX kaynağı + `3` adet sürekli ortam döngüsü: rüzgar, yağmur, ateş) önceden tahsis edilmiş havuz kullanılır. Her karede `0 B` yönetilen tahsis yapılır ve tüm kaynaklar `Stage1GameSettings.AmbientVolume` / `CombatSfxVolume` çarpanlarını doğrudan uygular.

---

## 7. Mimari Karar Özeti (DOK4'e Girdi)

| Sorun Alanı | Seçilen Mimari Çözüm | GC / Performans Etkisi |
| :--- | :--- | :--- |
| Geri Bildirim & Crosshair | `HudNotificationStack` (6 slot sabit struct) + `CrosshairPromptSlot` tekil arabulucusu | `0 B/kare` (önbellekli `GUIContent`) |
| Modal & Rebind | Merkezi `Stage1ModalInputState` + `IsBoundKeyDown` (sıfır `\|\|` fallback) + `[F7..F12]` kilit kapısı | `0 B/kare`, O(1) bayrak değerlendirme |
| Katman 2/3 Teslimat | 4 kademeli `TryDeliverTieredOutput` (Cep -> El/Hod -> Palet/Araba -> Zemin, aksi hâlde istasyonda tut) | Sıfır eşya silinmesi |
| İklim & Çatı Koruması | Canlı `WeatherAmbientTempC`/`WeatherUnderRain` senkronu + zaman-dilimli `RaycastNonAlloc` + branda AABB | `< 0.05 ms/kare`, `0 B/kare` |
| Tork & İstasyonlar | Salt-okunur sıvı akışı okuma (`FluidSimulationSystem`'e `0 diff`) + 3B şaft + `ContinuousPaddleMixer` bağlantısı | `0 B/kare` sabit dizi güncellemesi |
| Save/Load v4 -> v5 | Parça kaydında `SettlementFlags` + v5 uzantı blokları (`CargoCarriers`, `PotLife`, `Stations`, `Torque`) + görsel senkron | `%100` v4 geriye dönük uyumlu |
| Prosedürel Ses | 16 kanallı `Stage1ProceduralAudioPool` + 3 ortam döngüsü + `AmbientVolume`/`CombatSfxVolume` bağlama | `0 B/kare` kararlı durum |
