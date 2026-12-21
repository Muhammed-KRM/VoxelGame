# DOK1 — Sistem Geneli QA Denetimi, UX İyileştirme ve Sığ Özellik Derinleştirme: Hedef ve Gereksinimler

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - **DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)** *(Bu doküman)*
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - [DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Yönetici Özeti ve Çift Şapkalı Denetim Vizyonu

Devir `#120` (`9cd3c50`) itibarıyla Stratocraft; 5 mimari ekol, 2B tuğla örme ve Site-Link Hold-Drag, viskoz sıvı beton, 3 katmanlı taşıma, 23 Blender `.glb` istasyon/araç varlığı, Save/Load v4 ve 7 adet R7.5 hata düzeltmesine (`BUG-1A..BUG-6`) ulaşmıştır. Ancak üç bağımsız salt-okunur QA taramasının ([DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)) ortaya çıkardığı üzere oyunda hem **ilk kez giren bir oyuncuyu anında tıkayan ergonomi/HUD/tuş tuzakları**, hem **veri kaybı ve fizik kopukluğu yaratan kritik (`P0`/`P1`) hatalar**, hem de **kâğıt üzerinde var olup oynanışta çalışmayan ("sahte-tamamlanmış / tiyatro") özellikler** bulunmaktadır.

Bu çalışma paketinin hedefi (`feat/qa-deepening-fixes` dalı); Stratocraft'ı **üç eşzamanlı şapka** altında üretim kalitesine yükseltmektir:

1. **Şapka A — Hiç Bilmeyen Yeni Oyuncu UX ("Clueless New Player"):** Oyuncu hiçbir kaynak kodu veya geliştirici kısayolu bilmeden oyuna girdiğinde; her başarısız veya başarılı etkileşimde görünür geri bildirim almalı, imleç/modal tuzaklarına düşmemeli, yanlışlıkla tek tuşla dünyayı silmemeli veya uzvunu koparmamalı, tuttuğu aletin/malzemenin hangi fare tuşuyla ne yaptığını çelişkisiz görmelidir.
2. **Şapka B — Hata, Veri Kaybı ve Özellik Çakışması Eliminasyonu (`P0` + `P1`):** Hayatta Kalma modunda Katman 2/3 eşyalarının sessizce silinmesi, Save/Load v4'te köy dokunulmazlığı (`_pieceSettlementFlags`) ve kargo taşıyıcılarının/kovaların kaybolması, canlı hava durumunun harç/beton fiziğine hiç iletilmemesi, Hold-Drag stok/kova bozulmaları, `[N]` DAG ve `[F2]` şantiye kiti tutarsızlıkları, tuş yeniden atama (rebind) ve zorluk/agresiflik ayarlarının bozulması sıfırlanmalıdır.
3. **Şapka C — Sığ ve Sahte-Tamamlanmış Özelliklerin Gerçek Oynanışa Derinleştirilmesi (`P2` + Derinleştirme):** Yağmurda bağlayıcı bozulması, mekanik tork ağı (`WaterwheelAssembly`, `ContinuousPaddleMixer`, `MechanicalAutoBellows`, `StoneCrusher`), çatı/branda parça-bazlı kürleme koruması, `ConcreteMixingTrough` gerçek reçete oranları, `StorageChest` gerçek sandık envanteri, `StrawShippingCrate` gerçek kırılgan kargo koruma kasası, iç mekân mobilya/kapı/kurutma/kiler döngüsü, hava istasyonu entegrasyonu ve prosedürel ses/ortam sesleri gerçek mekanik derinliğe kavuşturulmalıdır.

### 1.1. Değiştirilemez Anayasal Kısıtlar (Frozen Invariants)

Bu dalda yapılacak tüm düzeltme ve derinleştirmeler aşağıdaki sert sınırları **%100 korumak** zorundadır:

| Kısıt Alanı | Sert Kural | Doğrulama Ölçütü |
| :--- | :--- | :--- |
| **Dondurulmuş Sıvı Çekirdeği (4 Dosya)** | `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs` dosyalarına **tek satır dokunulmaz**. | `git diff -- Assets/_Stratocraft/Physics/Data/FluidCell16.cs Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs` = **boş (`0 diff`)** |
| **Kararlı Durum GC Bütçesi** | `Update`, `FixedUpdate`, `LateUpdate`, `OnGUI` ve tork/hava/kürleme döngülerinde kararlı durumda yönetilen bellek tahsisi yapılmaz. | **`0 B / kare`** (önceden ayrılmış buffer, `StringBuilder`/önbellekli `GUIContent`, `RaycastNonAlloc`, `AudioSource` havuzu) |
| **Bellek ve VRAM Bütçesi** | Yeni doku eklenmez; yalnızca prosedürel ses/mevcut GLB/UV-free `Color32` boru hattı kullanılır. | Kaplama VRAM **`< 16.0 MB`**, Oyun RAM **`< 2.500 MB`** |
| **Derleme Temizliği** | Tüm Unity + `.NET 10` test derlemeleri uyarısız geçer. | **`0 Error / 0 Warning`** |
| **Taşınabilirlik (İki PC Kuralı)** | Sabit mutlak yol (`D:\oyun` vb.) yok; `.ps1` betikleri saf ASCII. | Göreceli yol / `$PSScriptRoot` |

---

## 2. Şapka A Gereksinimleri — Hiç Bilmeyen Yeni Oyuncu Deneyimi (UX & Keşfedilebilirlik)

### 2.1. Sıfır Sessiz Etkileşim (Evrensel Geri Bildirim & Toast Yöneticisi)
- **`LastFeedbackText` Görünürlüğü:** `Stage1MatterCrystalAndMiningController.LastFeedbackText` üzerine yazılan her bildirim (kapı sürgülü, malzeme eksik, istasyon tamamlandı, şalter/kısayol değişti, hava ölçümü vb.) artık asla kaybolmayacaktır. Ekranın çakışmayan, öncelik kuyruklu bir **Toast / Bildirim Kanalında** (`HudNotificationStack`, `<= 3` eşzamanlı satır, yüksek öncelikli hata > uyarı > bilgi, otomatik solma) görünecektir.
- **Sıfır Sessiz Reddetme:** Bir eşya cebe sığmadığında, `[Shift+E]` ile el arabasından boşaltılacak uygun palet bulunamadığında veya DAG düğümü tutulan aleti reddettiğinde oyuncu **neden reddedildiğini ve tam olarak ne yapması gerektiğini** (ör. *"Çimento çuvalı cebe sığmaz -> yakındaki palete bırakıldı / el arabasına yükle"*) görecektir.

### 2.2. Tekdüze ve Çelişkisiz Araç / Tuş Sözleşmesi
- **Site-Link ve `ToolTrowel` Netliği:**
  - Site-Link bağlıyken tüm modlarda **Hold-Drag başlatma tetikleyicisi tek standartta** birleştirilir (`Sağ Tık Basılı Tut + Sürükle`, kısa tık `<= 0.18 s` ise tekil etkileşim / sıva-badana; `MasonryTrowel` için sol tık yalnızca kırma/vurma veya açıkça ayrılmış mod olarak tutulur — HUD metni ile fiziksel davranış %100 eşleşir).
  - Sıvanabilir bir duvara bakılırken kısa `Sağ Tık` (`RMB Tap`) tekil sıva/badana uygular; `Sağ Tık Basılı Tut + Sürükle` (`RMB Hold > 0.18 s`) Site-Link toplu serme/sıva oturumunu başlatır. Böylece bağlı mala sıva/badanayı bloklamaz.
- **`[Tab]` Hijack'inin Kaldırılması:** `[Tab]` her koşulda **yalnızca Sırt Çantası / Yaratıcı Katalog** açar-kapatır. Taş/tuğla/kalas/beton kurs-yardımı (Course-Assist / PlankGrid hayalet önizleme) ayrı bir bağlamsal kısayola (ör. `[V]` veya `[Alt+Sağ Tık]` / Radyal Çark seçeneği) taşınır ve tüm 4 beton kovası türünü (`FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`) tanır.
- **`[G]`, `[R]` ve `[F5]` Çakışmalarının Çözümü:**
  - `[G]` (Acil Yük Bırakma) yalnızca fiziksel yük taşınırken tetiklenir ve HUD'da açıkça `[G] Yükü Bırak` yazar; kılıç duruş çarkı yalnızca elinde kılıç varken ve yük taşımıyorken (veya ayrı atanabilir tuşla) açılır. `[Shift+G]` eldeki yığını bırakır, `[G]` ile çakışmaz.
  - `[R]` aşırı yüklemesi öncelik katmanlarıyla ayrıştırılır: (1) Aktif hayalet/CourseAssist önizlemesi varsa `90°` döndür, (2) Fırça/Badana modundaysa `8` renk döngüsü, (3) İstasyon yerleşim önizlemesindeyse profil döngüsü; her aktif bağlam ekran altında tek satırlık ipucu gösterir.
  - `[F5]` Tarif Kitabı sekme-4 çakışması kaldırılır: Tarif Kitabı açıkken sekmeler `[1..5]` veya tıklama ile değişir, `[F5]` yalnızca kamera görünümü (veya kullanıcının atadığı tuş) için çalışır.
- **Gerçek Tuş Yeniden Atama (Hardcoded Fallback Sıfırlama):** Oyuncu ESC > Kontroller üzerinden bir tuşu değiştirdiğinde eski sabit varsayılan tuş **kesinlikle tetiklenmez** (`KeyCode` karşılaştırmasında `|| Input.GetKeyDown(KeyCode.OldDefault)` kalıbı tüm dosyalardan silinir).

### 2.3. Modal Girdi Yığını, İmleç Güvenliği ve Geliştirici Kısayol Kilidi
- **Merkezi `ModalInputStack`:** Mod Studio (`_modStudioCtrl`), Taş Yontma (`_stoneKnappingCtrl`), Yaralı/Kanama Ekranı (`IsDownedBleedOut`), Ölüm Ekranı (`_isPlayerDeathScreenOpen`), Vücut İnceleme (`_isBodyInspectMode`), Yaratıcı Katalog (`IsCreativeCatalogOpen`), Radyal Çark (`_unifiedRadialWheel`), Üstten Mimar Kamerası (`_architectSiteCamera`), Tarif Kitabı (`_recipeBookUi`), Sandık Ekranı (`IsChestWindowOpen`) ve ESC Menüsü (`_escapeMenuCtrl`) tek bir ortak durum sorgusu (`HasBlockingModalOpen`, `NeedsUnlockedCursor`, `AcceptsOnGuiMouseEvents`) üzerinden yönetilir.
- **İmleç Tuzağı Kaldırılması:** Mod Studio, Taş Yontma veya Ölüm/Yaralı ekranında sol tık yapıldığında imleç asla yeniden kilitlenmez; `OnGUIInner` `GUI.Button` olaylarını asla yutmaz. ESC kapatıldığında altta başka açık bir modal varsa imleç serbest kalır.
- **Hareket ve Tüketim Sızıntısı Kapatılması:** Herhangi bir modal açıkken `WASD`/Sprint/Prone, `[F1]`/`[F3]`/`[F4]`/`[Tab]`/`[F5]` ve tüketilebilir/zırh kullanımı (`StepConsumablesAndArmor`) engellenir.
- **Tehlikeli Geliştirici Kısayollarına Kilit (`[F7]..[F12]`):** Hayatta Kalma modunda (`!IsCreativeMode`) ham geliştirici kısayolları (`[F7]` dünya sıfırlama, `[F9]` uzuv kesme, `[F10]` düello NPC, `[F11]` hava zorlama, `[F12]` kıta ışınlama) **tamamen engellenir**. Yalnızca Yaratıcı Mod (`[F4]`) + `[Ctrl+Shift]` değiştiricisiyle veya açık onay diyaloğuyla çalışır. `[F8]` Mod Studio her zaman güvenli kısayol olarak rehberde belgelenir.
- **İlk Açılış Karşılama & Rehber Doğruluğu:** Ana menü ayrı dalda (`feat/main-menu-ui-ux`) geliştirilirken, doğrudan sahneye giren test/oyun açılışında oyuncuya kısa, kapatılabilir bir **İlk Adım Görev Şeridi** (Onboarding Hint: *"1. Çakmaktaşı/Dal topla `[E]` • 2. `[B]`/`[I]` ile alet yont • 3. `[N]` ile yapı planla • `[ESC]` Kontroller"*) sunulur; `SurvivalRecipeBookCatalog` içindeki kaldırılmış anakronik isimler (`PlywoodSheathingPanel`, `TelescopicShoringProp`, `ToolConcreteVibrator`, `ToolTorqueWrench`, `MortarMixingTrough`) ve eksik ESC kontrol listesi %100 güncellenir.

### 2.4. Çakışmayan ve Çözünürlük-Bağımsız HUD Yerleşimi
- **Tekil Crosshair Bağlam Yuvası:** `Screen.height * 0.56f` noktasında üst üste binen 4 ayrı sistem (Hava Enstrümanı, Kamp Ateşi, Bloomery, El Arabası) + `_cachedInteractionPromptString` + `_wsHudVisible`, tek bir **öncelikli bağlam bağlayıcısı (`CrosshairPromptSlot`)** ile yönetilir; aynı karede yalnızca en yüksek öncelikli tek kutu çizilir ve `1280×720` çözünürlükte dahi vitals/hotbar ile örtüşmez.
- **Kılıç Bannerı & Arena HUD:** Kılıç bannerı (`Screen.height - 174f`) dinamik olarak aktif Vitals/Oksijen/Duruş çubuğu yüksekliğinin üstüne yerleştirilir. Arena HUD sabit `1090f` piksel varsayımı yerine gerçek `F3` panel genişliğine ve aktif olup olmamasına göre konumlanır.
- **`[N]` Planlayıcı Üst Çubuk Taşması:** `row1W = 1046f` sabit genişliği viewport genişliğine (`Mathf.Min(Screen.width - 24f, 1046f)`) ölçeklenir veya iki kompakt satıra sarılır; `1280×720` ve `< 1050px` pencerelerde kırpılma olmaz.
- **Tam `hudInteractionBlocked` Koruması:** Mod Studio, Vücut İnceleme veya Radyal Çark açıkken dünya etkileşim etiketleri, takvim rozeti ve kütük/ipuçları asla üstlerine çizilmez.

---

## 3. Şapka B Gereksinimleri — Kritik Hata, Veri Kaybı ve Özellik Çakışması Eliminasyonu

### 3.1. Katman 2/3 Sıfır Veri Kaybı & Ağırlık Bütünlüğü
- **Sessiz Eşya Silinmesine Son (`TryDeliverHarvestOrStationOutput`):** İstasyon çıktısı toplama (`TryCollectStationOutput`), yel değirmeni çimentosu, `[K]` söküm iadesi, `GinPoleHoist` ve `LogAndSteelCart` boşaltma yolları artık `ReadyOutputCount = 0` yapmadan **önce** teslimat hedefine bakar:
  1. Katman 1 eşyası ve çanta/hotbar kapasitesi uygunsa envantere ekler.
  2. Katman 2/3 eşyası ise sırasıyla: (a) oyuncunun aktif ellerine/omzuna (`TryEquipOrCarryTier23`), (b) `4.0 m` içindeki uyumlu `SiteMaterialPile` / `Wheelbarrow` / `LogAndSteelCart` içine, (c) hiçbiri müsait değilse oyuncunun `1.2 m` önüne fiziksel dünya nesnesi (`WorldPickup` / `RigidStructurePiece` / geçici mini-yığın) olarak **yere bırakır**.
  3. Teslimat tamamen başarısızsa istasyonun `ReadyOutputCount` değeri **sıfırlanmaz** ve oyuncuya açık bildirim verilir.
- **Hotbar `35 kg` / Kemer Kapasite Koruması:** `HotbarSlots[0..8]` artık `InventoryWeightAndEncumbranceSystem` kütle sınırını bypass edemez; toplam cep+kemer kütlesi Hayatta Kalma modunda üst tavanı aşan yeni eklemeleri reddedip yere/palete yönlendirir (böylece ani `> 85 kg` kilitlenmesi önlenir).
- **12 Faz R1/R6 Eşyasının (`ID 131..142`) Erişilebilirliği:** `BrickHod`, `SiteTarpaulinShed`, `SiteBrazier`, `StrawShippingCrate`, `WaterwheelAssembly`, `MechanicalAutoBellows`, `ContinuousPaddleMixer`, `LogAndSteelCart`, `HaulerCarryHook` vb. tüm R1/R6 eşyaları hem Hayatta Kalma üretim kataloglarına (`ClothMatCraftingSystem` / `PrimitiveSurvivalCraftingCatalog`) hem de `[F4]+[Tab]` Yaratıcı Kataloğa eksiksiz eklenir.
- **`SiteTarpaulinShed` ve `StrawShippingCrate` Gerçek Yerleştirme:** Hayalet önizlemenin *"[Sağ Tık] Yerleştir"* vaadi gerçek yerleştirme koduna bağlanır; her iki nesne de doğru `.glb` görseli, `BoxCollider` ve `[K]` söküm desteğiyle sahneye yerleşir.

### 3.2. İnşaat Fiziği, Hold-Drag, DAG ve `[F2]` Bütünlüğü
- **Canlı Hava -> Yapısal Kürleme & Sıvı Beton Köprüsü:** `Stage1InteractivePlayController` her simülasyon adımında `_ambientTempCelsius` ve yağmur durumunu `_rigidTimberBridge.WeatherAmbientTempC` ve `_rigidTimberBridge.WeatherUnderRain` alanlarına yazar. Böylece yağmurda taze harç erimesi (`TimberStaticEquilibriumSolver`), `<= -10°C` don hasarı ve `SiteBrazier` ısıtma koruması (`ConcreteMixChemistryEvaluator`) canlı dünya havasından gerçekten tetiklenir.
- **`PlasterOrPaint` ve `ConcretePour` Hold-Drag Düzeltmesi:**
  - `PlasterOrPaint` gerçek mevcut yük sayısını (`CobMudBall` / `SlakedLimePaste` / `QuicklimePowder` hangisi tutulu/bağlıysa) hesaplar, yalnızca kullanılan gerçek `consumedCharges` kadar doğru eşyadan düşer.
  - `ConcretePour` Hold-Drag tüm 4 beton kovası türünü (`Fresh`, `Grobeton`, `RomanPozzolana`, `HydraulicResonance`) tanır, kalıp içi sınırlamayı (`isConfinedInFormwork`) gerçek kalıp komşuluğundan hesaplar, `TriggerPourStream` döküm VFX'ini tetikler ve boşalan her kova için `ReturnReusableDirtyFluidBucketToInventory` çağırır (kova kaybı = `0`).
- **2B Tuğla Sürükleme Eğimli Zemin & Harç Kovası Düzeltmesi:** `EvaluateHoldDragSlotSupport` (`0.72 m`) ile `CommitActiveHoldDragAndApplyToWorld` (`0.35 m`) zemin ankraj eşiği tek bir ortak sabitte (`HoldDragGroundAnchorToleranceM = 0.55f` veya `Evaluate` ile birebir eşit) birleştirilir; `GreenValid` gösterilen hiçbir tuğla doğduğu anda yerçekiminden yıkılmaz. `MortarBucket` tüketiminde kirli boş `ToolFluidBucket` iade edilir.
- **`[N]` DAG Uyum Düzeltmeleri:**
  - `TimberFormworkBoard` -> `DagRequiredTool.FormworkAndProps` olarak eşlenir.
  - `SteelFrame` ekolündeki `MasonryWallBlock` cephe düğümleri tuğla+harç veya cam panel kabul edecek şekilde (`DagRequiredTool.MasonryTrowelAndBrick` veya çoklu kabul kuralı) düzeltilir; yanlışlıkla `SteelHBeamColumn` tüketmez.
  - Tüm 4 özel beton kovası `ResolveHeldDagTool` içinde beton döküm aracı olarak tanınır.
  - `HasStaticPieceMatchingBlueprint` `ConcreteElement` parçaları için `_pieceFillRatio01 >= 0.99f` koşulunu arar (`25%` dolulukta sahte `%100` tamamlanma engellenir).
  - `SyncBuiltNodesFromWorld` duvar Y kaydırması malzeme yüksekliğine (`0.16 m` tuğla, `0.30 m` kesme taş, `0.28 m` kütük) göre dinamik hesaplanır.
  - Plan otomatik temizliği yalnızca tüm kalıcı düğümler tamamlandığında **ve** sökülmemiş geçici kalıp/dikme kalmadığında (veya ayrı bir *"Kalıpları Sök -> Planı Kapat"* adımıyla) tetiklenir.
- **`[F2]` Şantiye Kiti Lokalizasyonu ve Doğruluğu:**
  - `[F2]` sahne kurulumu dünya genelindeki tüm istasyon/araçları (`DisposeAll`/`ClearAll`) körü körüne silmek yerine yalnızca şantiye yarıçapı (`14 m`) içindeki nesneleri temizler ve `_concreteSlurrySystem` birikintilerini de bu yarıçapta temizler.
  - `ReinforcedConcrete` ve `SteelFrame` donatı/çelik yığınları `SiteMaterialPileKind.SteelAndRebarRack` olarak doğar (`TimberStack` değil).
  - `ReinforcedConcrete` Stage 1 kiti `ToolStoneHammer` ve `ConcreteMixingTrough` içerir.

### 3.3. Save/Load v4 Bütünlüğü (Sıfır Kayıp Şema Yükseltmesi)
- **`_pieceSettlementFlags` Serileştirmesi:** `WritePieceBinaryRecord` / `TryReadPieceBinaryRecord` parça köy bayraklarını (`_pieceSettlementFlags`) geriye dönük uyumlu biçimde (`formatVersion >= 5` veya uzunluk-önekli ek blok ile v4 okuma uyumluluğu korunarak) kaydeder ve geri yükler; yükleme sonrası köy dokunulmazlığı (`bit0=1, bit1=0`) %100 korunur.
- **Sıvı Beton Görsel Senkronu:** `TryReadBinaryState` önce mevcut `ConcreteSlurrySystemRef` birikintilerini temizler, kaydedilenleri yükler (0 olsa bile) ve ardından `ViscousConcreteSlurryVisualController.SyncFromSystem()` çağırır.
- **Lojistik & Envanter `PotLife` Tam Kayıt/Yükleme:** `CaptureLiveRevisionV4Payload` ve `TryReadBinaryState`; `CargoCarriers` (`Wheelbarrow`, `LogAndSteelCart`, `BrickHod`, `ScaffoldMiniPallet`), envanterdeki dolu kovaların `PotLife` süreleri (`IsStationTrough == 0`), `ArchitecturalStationRecord` istasyonları ve `MechanicalTorqueNetwork` düğüm/şaft bağlantılarının tamamını eksiksiz kaydeder ve geri yükler.

### 3.4. Zorluk, Ayar Kalıcılığı ve Araç/İstasyon Fizik Düzeltmeleri
- **Zorluk / Agresiflik Düzeltmesi:** `Stage1CreatureSimulationBridge` içindeki `Mathf.Max(1.0f, rawAggroMult)` yanlış kelepçesi kaldırılır; `Kolay (0.70x)` ve `Barışçıl (0.00x)` ayarları yaratık davranışında gerçekten çalışır.
- **6 Eksik Performans Ayarının Kalıcılığı:** `EnableSubChunkPartialMeshing`, `EnableUndergroundCaveCulling`, `EnableDistantHorizonLod`, `EnableBurstAndAsyncBakeMesh`, `EnableFlowFieldAndSpatialBoids`, `EnableViewConeChunkStreaming` alanları `EnsureLoaded()` ve `SaveToPrefs()` içine eklenir.
- **`LogAndSteelCart` & `Wheelbarrow` & `SiteBrazier` Düzeltmeleri:**
  - `LogAndSteelCart` `SteelHBeamColumn`/`SteelXBraceAndDeck` boşaltırken asla `SpawnExactLengthFallenLog` (odun kütüğü) üretmez; gerçek çelik kiriş/profil parçası doğurur. `.glb` modelinde tekerlek transformları bağlanarak yürürken döner ve şasi `BoxCollider` kazanır.
  - `Wheelbarrow` fiziksel çarpıştırıcı (`Collider`) kazanır ve `[Shift+E]` `Quick-Dump` `dumped == 0` olduğunda sessizce arabayı bırakmaz, açık sebep bildirir.
  - `SiteBrazier` yakma (`TryIgniteSiteBrazier`) ve yakıt besleme (`TryBatchFeedNearestStationFuel`) `[E]` etkileşimine bağlanır.
  - `[C]` Madde Kristali filtresi tüm işlenmiş yapı/lojistik öğelerinde (`BrickHod`, `StrawShippingCrate`, `SlakedLimePaste`, `QuicklimePowder` vb.) merkezi `MatterCrystalFilterPolicy` kullanır.

---

## 4. Şapka C Gereksinimleri — Sığ / Sahte-Tamamlanmış Özelliklerin Derinleştirilmesi

| # | Sığ Özellik | Mevcut "Tiyatro" Durumu | Derinleştirilmiş Gerçek Oynanış Gereksinimi |
| :-: | :--- | :--- | :--- |
| **D1** | **Yağmurda Bağlayıcı Bozulması** | Yalnızca toast/log yazar, eşyayı/yığını değiştirmez, yağmur durunca sıfırlar. | Açıkta kalan `CementAndLimeStack` yığınları, el arabası kargosu ve açık çuvallar yağmur altında kümülatif nem biriktirir; `SiteTarpaulinShed` veya çatı altında değilse `SubId=1` (topaklanmış/bozuk) durumuna düşer ve üretilen harç/beton mukavemeti `%15`e iner (`QuicklimePowder` söner/atık olur). |
| **D2** | **Parça-Bazlı Çatı/Branda Koruması** | `isSheltered = !underRain` global tek boolean. | Her taze harç/beton parçası için yukarı yönlü hafif raycast + `SiteTarpaulinShed` yarıçap kontrolü (`RaycastNonAlloc`, seyreltilmiş sıklıkla `0 B GC`) yapılır; çatı/branda altındaki iş yağmurda korunur, açıktaki yıkanır. |
| **D3** | **Mekanik Tork Ağı & `ContinuousPaddleMixer` / `Waterwheel`** | `RegisterTorqueNode`/`TryLinkTorqueShaft` 0 çağırıcı, nehir debisi hep `0`, 3B şaft/HUD yok. | `WaterwheelAssembly`, `ContinuousPaddleMixer`, `MechanicalAutoBellows`, `StoneCrusher` sahneye yerleştirilebilir; su değirmeni voksel su akışını/derinliğini okuyarak gerçek tork üretir; şaft bağlantısı 3B dönen mil oluşturur; `ContinuousPaddleMixer` `ConcreteMixingTrough` üstüne takılıp karıştırma ve `Pot-Life` duraklatmayı otomatikleştirir; istasyon yanında `GetTorqueNetworkSummary()` HUD'da görünür. |
| **D4** | **`ConcreteMixingTrough` Gerçek Reçeteleri** | 4 beton türü de yalnızca soyut `LoadedRawCount` tüketir. | Her karışım (`C20`, `Grobeton`, `RomanPozzolana`, `HydraulicResonance`) kendi bağlayıcı + agrega + su/katkı oranını envanterden veya yakındaki `SiteMaterialPile` yığınlarından doğrulayıp tüketir. |
| **D5** | **`StorageChest` Gerçek Sandık Sistemi** | `[E]` sadece boolean çevirir, UI hiç açılmaz. | `[E]` ile sandık kapağı 3B açılır ve gerçek sandık envanter penceresi (`IsChestWindowOpen = true`, ör. `16` yuva, kütle/katman kurallarına uygun) açılır; oyuncu <-> sandık tek tıkla eşya aktarır, Save/Load ile kalıcıdır. |
| **D6** | **Kırılgan Kargo & `StrawShippingCrate`** | Çantada bulunması (imkânsız) %100 koruma verir; araba/düşüş darbesi çalışmaz. | `StrawShippingCrate` kırılgan öğeleri (`GlassPane`, `RoofTile`, seramik) içine paketlenebilen/el arabasına konabilen gerçek taşıma kasası olur; darbe/düşme testi el arabası eğim düşüşü ve `[Q]`/`[G]` bırakmalarında da çalışır. |
| **D7** | **İç Mekân Derinleştirme** | `TableAndBench` tepkisiz, açık kapı OBB'si tamamen siliniyor, `FirewoodDryingRack` sadece +0.15 tıklama, `RootCellarTrapdoor` sahte 0.3x metni. | `TableAndBench` oturma/dinlenme bonusu verir; açık `HingedDoor`/`WindowShutter` OBB'si silinmez, menteşe etrafında döndürülerek kanat çarpışması korunur; ham enum isimleri Türkçe'ye çevrilir; `FirewoodDryingRack` gerçek ıslak odun yükleyip zamanla kurutur; `RootCellarTrapdoor` gerçek depolama/bozulma yavaşlatma çarpanına bağlanır. |
| **D8** | **Prosedürel Ses & Ses Seviyesi Bağlantısı** | Sadece 5 dosyada ses var, `AmbientVolume` neredeyse ölü, ayak/inşaat/doğa sesi yok. | `0 B GC` havuzlu prosedürel ses motoru: zemin tipine göre ayak/zıplama sesi, balta/kazma/çekiç darbe sesi, tuğla/harç/beton döküm sesi, kapı gıcırtısı, sürekli rüzgar/yağmur/ateş ortam döngüsü. `AmbientVolume` ve `CombatSfxVolume` tüm kaynaklara eksiksiz uygulanır. |
| **D9** | **Hava Enstrümanları -> Hayatta Kalma Döngüsü** | Okumalar sadece izole kutuda/görünmez metinde. | Barometre basınç düşüşü / termometre don uyarısı yaklaşan fırtına ve don için HUD uyarı rozeti ("Don yaklaşıyor -> Mangalı yak / Taze harcı ört") üretir ve şantiye koruma döngüsüne bağlanır. |

---

## 5. Ölçülebilir Kabul Kriterleri (`QA-AK-01` .. `QA-AK-28`)

| ID | Kategori | Ölçülebilir Kabul Kriteri (Geçti / Kaldı) |
| :--- | :--- | :--- |
| **`QA-AK-01`** | UX / Geri Bildirim | `LastFeedbackText` atandığında <= 1 kare içinde HUD bildirim kanalında görünür; aynı anda en fazla 3 satır öncelik sırasıyla çizilir ve 3.5–5.0 sn sonra solup kaybolur (`0 B/kare` kararlı GC). |
| **`QA-AK-02`** | UX / Modal | Mod Studio, Taş Yontma (`IsBusy`), Yaralı (`IsDownedBleedOut`) ve Ölüm ekranlarında imleç açık kalır; sol tık imleci kilitlemez; `GUI.Button` tıklamaları %100 çalışır; ESC altta modal varsa imleci kilitlemez. |
| **`QA-AK-03`** | UX / Girdi İzolasyonu | Herhangi bir modal açıkken `WASD`/Sprint/Prone, `[F1]/[F3]/[F4]/[Tab]/[F5]` ve tüketilebilir/zırh kullanımı tetiklenmez; dünya HUD etiketleri modalın üstüne çizilmez. |
| **`QA-AK-04`** | UX / Güvenlik | Hayatta Kalma modunda (`!IsCreativeMode`) `[F7]`, `[F9]`, `[F10]`, `[F11]`, `[F12]` ham basışları hiçbir yıkıcı işlem yapmaz; yalnızca Yaratıcı Mod + yetkili değiştirici/onayla çalışır. |
| **`QA-AK-05`** | UX / Araç Sözleşmesi | Site-Link bağlı `ToolTrowel` ile kısa `RMB` duvara sıva/badana uygular; basılı tutma + sürükleme (`> 0.18 s`) toplu 2B örme/sıva başlatır; HUD metni ile fiziksel tuş %100 tutarlıdır. |
| **`QA-AK-06`** | UX / Tuş Çakışmasızlığı | `[Tab]` tutulan eşyadan bağımsız olarak her zaman Çanta/Katalog açar; Course-Assist ayrı tuşa taşınır ve 4 beton kovasını da destekler; `[G]` yük varken bırakır, kılıç varken duruş çarkı açar; `[F5]` Tarif Kitabı ile çakışmaz. |
| **`QA-AK-07`** | UX / Rebinding | Yeniden atanmış herhangi bir tuşta eski varsayılan tuş artık çalışmaz (`0` hardcoded fallback); yeni atama HUD ipuçlarına dinamik yansır. |
| **`QA-AK-08`** | UX / HUD Yerleşimi | `1280×720`, `1600×900` ve `1920×1080` çözünürlüklerde crosshair bağlam kutusu tekildir (çakışma = 0); kılıç bannerı vitals/hotbar ile örtüşmez; `[N]` üst çubuğu viewport dışına taşmaz; Arena HUD F3 durumuna göre dinamik yerleşir. |
| **`QA-AK-09`** | Lojistik / Sıfır Silinme | Hayatta Kalma modunda Katman 2/3 çıktı toplayan tüm yollar (istasyon, yel değirmeni, `[K]` söküm, vinç, tomruk/çelik arabası) eşyayı asla silmez: el/palet/araba/zemin düşüşüne aktarır veya istasyonda saklar (`0` kayıp). |
| **`QA-AK-10`** | Lojistik / Kütle Sınırı | Hayatta Kalma modunda `Hotbar[0..8]` `BackpackMaxMassKg` kütle denetimine tabidir; kemer üzerinden 200 kg taşıma istismarı tamamen engellenir. |
| **`QA-AK-11`** | Lojistik / R1-R6 Erişim | `ID 131..142` arasındaki 12 eşyanın tamamı Hayatta Kalma tarif kitaplarında üretilebilir ve `[F4]+[Tab]` Yaratıcı Katalog'da seçilebilir; `SiteTarpaulinShed` ve `StrawShippingCrate` sağ tıkla gerçekten yerleşir. |
| **`QA-AK-12`** | Lojistik / Araç Fizik | `LogAndSteelCart` çelik H-kolon boşaltırken gerçek çelik parça üretir (odun kütüğü değil), `.glb` tekerlekleri döner ve şasi çarpıştırıcısı vardır; `Wheelbarrow` çarpıştırıcılıdır ve başarısız `[Shift+E]` sessizce arabayı bırakmaz. |
| **`QA-AK-13`** | İnşaat / Hava Fiziği | Canlı yağmur ve soğuk hava (`<= -10°C`) her kare `_rigidTimberBridge.WeatherUnderRain` / `WeatherAmbientTempC` alanlarına aktarılır; açıkta kalan taze harç yağmurda mukavemet kaybeder, `SiteBrazier` yakını donu önler. |
| **`QA-AK-14`** | İnşaat / Parça Koruması | Aynı yağmur altında `SiteTarpaulinShed` veya çatı altındaki taze duvar parçası `isSheltered = true` (kuru/korumalı), 3 m yanındaki açık duvar `isSheltered = false` (ıslanan) olarak ayrışır. |
| **`QA-AK-15`** | İnşaat / Hold-Drag | `PlasterOrPaint` sürüklemesi tutulan gerçek harç/sıva türüne göre tam `consumedCharges` düşer; `ConcretePour` 4 karışımı da tanır, kalıp sınırını algılar, döküm VFX'i oynatır ve boş kirli kovayı iade eder. |
| **`QA-AK-16`** | İnşaat / Eğimli Zemin | 2B tuğla sürüklemesinde `GreenValid` onaylı her tuğla eğimli zeminde ankraj eşiği uyumundan dolayı doğduğu anda çökmez; harç kovası tüketiminde kirli boş kova iade edilir. |
| **`QA-AK-17`** | İnşaat / DAG Uyum | `TimberFormworkBoard` kalıp DAG düğümlerine kilitlenir; `SteelFrame` cephe düğümleri tuğla/cam kabul eder (çelik kolon tüketmez); 4 beton kovası da DAG'da altın vurgu ve döküm yapar. |
| **`QA-AK-18`** | İnşaat / DAG Tamamlanma | `%25` doldurulmuş beton eleman DAG'da tamamlandı sayılmaz (`FillRatio01 >= 0.99f` gerekir); `MasonryWallBlock` Y toleransı malzeme yüksekliğine uyumludur; sökülmemiş kalıp/dikme varken plan erken silinmez. |
| **`QA-AK-19`** | İnşaat / `[F2]` Kitleri | `[F2]` yalnızca `14 m` şantiye yarıçapını temizler (uzaktaki üs/araçlar korunur) ve eski beton birikintilerini siler; RC/Steel yığınları `SteelAndRebarRack` olarak doğar; RC Stage 1 `ToolStoneHammer` + `ConcreteMixingTrough` içerir. |
| **`QA-AK-20`** | Kalıcılık / Save v4+ | Save/Load sonrası `_pieceSettlementFlags` korunur (köy dokunulmazlığı bozulmaz), `SlurryPuddles` hem temizlenir hem görsel senkronlanır, `CargoCarriers`, envanter `PotLife`, istasyonlar ve tork ağı eksiksiz geri döner; eski v4 kayıtları geriye dönük güvenle okunur. |
| **`QA-AK-21`** | Ayarlar / Zorluk | `DifficultyPreset = Easy (0.70x)` ve `Barışçıl (0.00x)` değerleri yaratık saldırganlığında gerçekten uygulanır; 6 performans ayarı `PlayerPrefs` üzerinden kaydedilip yüklenir. |
| **`QA-AK-22`** | Derinleştirme / Yağmur | Yağmur altında korumasız `CementAndLimeStack` yığınları ve açık el arabası çimentosu gerçek nem/bozulma biriktirir; bozulan bağlayıcı (`SubId=1`) `%15` mukavemetli zayıf harç/beton üretir; branda altında `%0` bozulur. |
| **`QA-AK-23`** | Derinleştirme / Tork Ağı | `WaterwheelAssembly` akan suda `> 0 Nm` tork üretir, şaft bağlantısı 3B dönen mil çizer, `ContinuousPaddleMixer` `ConcreteMixingTrough` üzerinde dönerek karışım yapar ve `Pot-Life` duraklatır; tork özeti HUD'da görünür. |
| **`QA-AK-24`** | Derinleştirme / Beton & Mangal | `ConcreteMixingTrough` 4 karışım için gerçek çimento/agrega/su/katkı oranlarını doğrular ve tüketir; `SiteBrazier` `[E]` ile yakılır/yakıt beslenir ve çevre don korumasını aktif tutar. |
| **`QA-AK-25`** | Derinleştirme / Sandık & Kasa | `StorageChest` `[E]` ile 3B açılır ve gerçek 16 yuvalı aktarım UI'ı sunar; `StrawShippingCrate` kırılgan cam/kiremitleri paketler ve araba/düşüş darbelerinde koruma/kırılma matematiği gerçek çalışır. |
| **`QA-AK-26`** | Derinleştirme / İç Mekân & Hava | Açık kapı/kepenk kanat OBB'si dönerek çarpışmayı korur; `TableAndBench` oturma/dinlenme sağlar; `FirewoodDryingRack` gerçek odun kurutur; `RootCellarTrapdoor` gerçek depolama/bozulma yavaşlatır; hava enstrümanları fırtına/don uyarısı üretir; rehberde anakronizm ve ham enum adı = `0`. |
| **`QA-AK-27`** | Derinleştirme / Ses | Ayak/zıplama, kazı/çekiç, tuğla/beton dökümü, kapı ve rüzgar/yağmur/ateş ortam sesleri `0 B/kare` havuzlu çalar; `AmbientVolume` ve `CombatSfxVolume` tüm ses kaynaklarına etki eder. |
| **`QA-AK-28`** | Kalite & Anayasa | 4 dondurulmuş sıvı dosyasında `0 diff`, tüm `.NET 10` birim/sözleşme testleri (`dotnet test`) `%100 PASS`, Unity derleme `0 Error / 0 Warning`, kararlı durum `0 B/kare` GC ve PlayMode doğrulama ekran görüntüleri yeşil. |
