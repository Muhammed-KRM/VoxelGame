# DOK1 — Gerçekçi Taşıma, Viskoz Sıvı Beton ve 5 Ekollü Hayatta Kalma İnşaat Revizyonu: Hedef ve Gereksinimler

> **Dokümantasyon Ağı (Üst Navigasyon):**
> - **DOK1 — Hedef ve Gereksinimler (Biz Ne Yapmak İstiyoruz?)** *(Bu doküman)*
> - [DOK2 — Mevcut Kod Debug ve Akış Raporu (Şu Anki Sistem Nasıl Çalışıyor?)](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Başkaları Nasıl Yapmış?)](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - [DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Vizyon ve Amaç

Devir `#117` itibarıyla Stratocraft beş yapı ekolünün (`LogPostAndFill`, `LogCabinNotched`, `StoneMasonry`, `ReinforcedConcrete`, `SteelFrame`) temel inşaat ve aşamalı `[F2]` planlama altyapısına kavuşmuştur. Ancak [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) kod denetiminin kanıtladığı üzere mevcut oynanışta dört temel gerçekçilik ve ergonomi sorunu bulunmaktadır:

1. **Sınırsız ve Ağırlıksız Cep Lojistiği (`0.0 kg` Hatası):** Oyuncu `Hotbar[9]` + `Backpack[24]` içinde tek seferde **25+ ton** kesme taş (`AshlarBlock`), çelik H-kolon (`SteelHBeamColumn`), çimento torbası (`PortlandCementBag`), vinç (`PulleyCraneKit`) ve sıvı beton kovası (`FreshConcreteBucket`) taşıyabilmekte ve hareket/stamina sistemine **`0.0 kg`** ceza almaktadır.
2. **Anında Katılaşan, Yerçekimine Aykırı Serbest İnşaat & Anakronizmler:** Çimen üzerine dökülen beton kovası sıvı olarak yayılmak yerine havada keskin kenarlı katı kutu yaratmakta, tuğlalar harçsız/desteksiz havada çapraz merdiven oluşturmakta, serbest yerleştirmede hayalet önizleme çalışmamakta ve elektrikli vibratör / OSB / teleskopik dikme / tork anahtarı gibi modern öğeler atmosferi bozmaktadır.
3. **`[F2]` Aşama 3 & HUD Uyumsuzlukları:** `[F2]` Aşama 3'te Betonarme ve Çelik yapılarda üst kat donatı/kolonları (`RebarCage`, `ConcreteColumn`) havada asılı doğmakta; Betonarme ve Çelik yapımında rehber HUD oyuncuya *"Duvar Kütüğü — Balta ile zıvana aç"* talimatı vermekte; `[F2]` Aşama 1 oyuncunun cebini tonlarca malzemeyle doldurmaktadır.
4. **Tekdüze İnşaat Etkileşimi & Tıklama Yorgunluğu:** Malzemeler fiziksel şantiye kaynağına (`MortarTrough`, `StoneBrickPallet`, `ConcreteMixingTrough`) bağlanmadığı, şantiye yarı-otomasyon ve zincirleme gerçekçilik kuralları eksik olduğu için oyuncular lojistik kurma hissinden kopmaktadır.

Bu revizyonun amacı; **Su ve Lav çekirdeğine (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`) `%0` riskle (`0 diff`)**, Stratocraft'ı tam anlamıyla dokunsal, ağır zanaat/mühendislik temelli, **3 katmanlı fiziksel taşıma**, **118+ tekil eşya kütle ekonomisi**, **gerçek kimyasal-viskoz sıvı beton (4 karışım)**, **12 çapraz-oyun QoL / orta çağ yarı-otomasyon sistemi**, **12 zincirleme gerçekçilik kuralı** ve **5 ekol × 10 tutarlı hayatta kalma & `[F2]` aşaması** sistemine yükseltmektir.

---

## 2. Üç Katmanlı Fiziksel Taşıma, Kilogram (kg) Yük Bantları, `[C]` Kristal Anayasası ve 118+ Eşya Ana Tablosu

### 2.1. 3 Katmanlı Taşıma Mimarisi (*The Forest* Kumaş Mat + Fiziksel Dünya Kargosu)

Tüm eşyalar ([DOK2 §1.2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#12-tüm-118-eşyanın-eksiksiz-kütle-ve-istif-denetim-tablosu-inventoryitemkind-1118)) fiziksel hacmine ve kütlesine göre kesin olarak **üç katmana** ayrılır:

| Katman | Tanım ve Kap | Kabul Edilen Eşya Sınıfı | Sert Kapasite / Kısıt |
| :--- | :--- | :--- | :--- |
| **Katman 1 — Cep / Kumaş Mat Çanta (`Tier 1: Pocket & ClothMat`)** | Bel kılıfı (`Hotbar[9]`), `[I]` Bez Çanta (`ClothMat` / `Backpack[24]`) | Küçük el aletleri (`ToolTrowel`, `ToolHandSaw`, `ToolChalkLine`, `ToolMasonChisel`, `ToolPlumbAndLevel`, `BlacksmithBoxSpannerAndDriftPin`), bağlantı elemanları (`WroughtIronNail`, `WoodenDowelPeg`, `IronHardware`, `SteelAnchorBoltSet`), küçük sarf/iksir/gıda, küçük taş/çakmak/kömür/kristal/cevherr parçaları, kırılgan olmayan küçük toz/macun paketleri | Tek yuva istifleri fiziksel hacme göre küçültülür (ör. cevher/külçe `<= 8`, ham taş/kireçtaşı `<= 4`, kireç/çimento çuvalı `0`). **Sırt Çantası sert kütle tavanı: `35.0 kg`**; üzerindeki eşya ekleme girişimi reddedilir. Büyük yapısal bloklar, kirişler, kütükler, dolu kovalar ve kitler **KESİNLİKLE REDDEDİLİR**. |
| **Katman 2 — Eller / Kollar (`Tier 2: Hands & Arms`)** | Oyuncunun aktif sağ/sol eli veya iki eliyle göğsünde/kollarında tuttuğu geçici yük | Dolu/boş sıvı/harç/beton kovaları (`FreshConcreteBucket`, `MortarBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `ToolFluidBucket`), `PortlandCementBag` / `QuicklimePowder` çuvalı, az sayıda `FiredBrick` / `AshlarBlock` / `TimberPlank` / `TimberFormworkBoard` / `GlassPane` / `DoorKit` / `WindowKit` | **Tek/Çift El Tavanı:** Max **`1–2` dolu kova** (`1` tek elde `22 kg`, `2` elde `44 kg` ve dik merdiven tırmanışı kilitli), **`1` çimento/kireç çuvalı (`25 kg`)**, **`6` pişmiş tuğla (`~19.2 kg`)**, **`1` kesme taş (`45 kg`)**, **`2` kalas / kalıp panosu (`23–36 kg`)**. |
| **Katman 3 — Yalnızca Harici Dünya Kargosu (`Tier 3: External-Only World Cargo`)** | Ceplere ve sırt çantasına **KESİNLİKLE** sığmayan büyük yapısal/şantiye kargosu (`Pocket/Backpack Max = 0`) | `LogDebarked`, `TimberBeam`, `GroovedTimberPost`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SteelRebarBundle`, `WoodenArchCentering`, `SlidingEarthFormwork`, `TimberWedgeShoringProp`, `IronScrewJackProp`, `ModularScaffoldingKit`, `PulleyCraneKit`, `TimberFormworkBoard`, `TemporaryWoodBrace`, `AshlarBlock`, `PortlandCementBag`, `QuicklimePowder`, `SlakedLimePaste`, `RammedEarthMixBucket`, `MortarBucket`, `FreshConcreteBucket`, `SimpleWoodenLadder`, şantiye istasyonları & büyük doğrama/kırılgan kasalar | **Taşıma Kanalları:** (1) **Omuzda Taşıma (`Shoulder`: `1` kütük/kiriş/merdiven)**, (2) **İki Elle Kucaklama (`Two-Hand Carry`: `1` ağır parça)**, (3) **Tuğla/Taş/Harç Omuz Teknesi (`BrickHod`: `12` tuğla, `3` kesme taş veya `2` kova harç)**, (4) **El Arabası (`Stage1WheelbarrowController`: max `180 kg`)**, (5) **Tomruk & Çelik Arabası (`LogAndSteelCart` / `LogArchCartPhysics`: max `3–4` kütük/kiriş/H-kolon `~450 kg`)**, (6) **Şantiye Malzeme Paleti (`SiteMaterialPile`)**, (7) **Çift Kovalı Makara Vinç (`PulleyCraneKit`, `14.0 m` kat çıkışı)**, (8) **2 Kişilik Taşıma Kancası (`HaulerCarryHook`)**. |

> **Temel Kural:** Katman 3'e ait bir eşya elden veya araçtan bırakıldığında **en yakın şantiye paletine istiflenir veya zemine fiziksel dünya nesnesi (`WorldItem` / `RigidStructurePiece`) olarak düşer**; asla otomatik olarak sırt çantasına ışınlanmaz.

### 2.2. Ağırlık Yüklenme Bantları (`kg Encumbrance Bands`), HUD ve `[F4]` Bypass

Mevcut [Stage1InteractivePlayController.cs](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#13-eksik-oyuncu-taşıma-ağırlığı--yük-cezası-encumbrance-denetimi) (`L4489-4496`) yalnızca zırh/silah ekipman sayısını ve omuz kütüğünü hesaplamaktaydı. Yeni sistem **giyilen zırh/kıyafet + eldeki yük + omuz/`BrickHod` + `Hotbar[9]` + `Backpack[24]`** toplam kütlesini (`TotalCarriedMassKg`) her karede `0 B GC` ile toplar ve **4 kesin yük bandı** uygular:

| Bant | Toplam Kütle (`TotalCarriedMassKg`) | Yürüme & Sprint Hızı | Zıplama & Dik Merdiven | Stamina / EP, Kalori & Su Tüketimi | HUD Göstergesi |
| :--- | :---: | :--- | :--- | :--- | :--- |
| **Bant 1 — Serbest (`Free`)** | **`< 25 kg`** | `%100` yürüme & `%100` sprint hızı | Tam zıplama, serbest dik merdiven tırmanışı | `%100` baz tüketim & normal yenilenme | **Beyaz / Yeşil** kompakt ağırlık barı (`18.4 / 60 kg`) |
| **Bant 2 — Yavaş (`Slow`)** | **`25 – 45 kg`** | `-%15` yürüyüş ve sprint hızı | `-%20` zıplama yüksekliği, tek-el serbestse normal merdiven | `+35%` sprint/taşıma stamina yakımı, `-%15` yenilenme, `1.8×` kalori/su | **Sarı** ağırlık barı + yük ikonu |
| **Bant 3 — Ağır (`Heavy`)** | **`45 – 60 kg`** | `-%38` yürüyüş hızı, **Sprint KİLİTLİ** | `-%50` zıplama, dik merdivende `-%45` tırmanma hızı (çift-el/omuz kütükle merdiven yasak) | `+90%` stamina yakımı, `-%45` yenilenme, `2.4×` kalori/su | **Turuncu** uyarı barı (`Ağır Yük — El arabası / palet kullan`) |
| **Bant 4 — Tüketici (`Exhausting`)** | **`> 60 kg`** | `-%65` çok yavaş yürüyüş (`> 85 kg` hareket neredeyse kilitlenir) | **Zıplama KİLİTLİ, Merdiven Tırmanışı KİLİTLİ** | Hareket ederken sürekli EP erimesi (`3.0×` kalori/su; HP erimesi yok, nefes nefese kalma) | **Kırmızı titreşen** HUD + `[G] Yükü Palete / Yere Bırak` uyarısı |

- **`[F4]` Yaratıcı Mod (`IsCreativeMode`) İstisnası:** `[F4]` açıkken (`IsCreativeMode == true`) tüm ağırlık bant cezaları (`Free/Slow/Heavy/Exhausting`), `35 kg` çanta tavanı, Katman 3 cep reddi, `Pot-Life` sertleşmesi, yağmur bozulması, kalıp patlaması ve ağır iş kalori/susuzluk tüketimi **tamamen bypass edilir** (`[Shift+F4]` mevcut fizik dondurma davranışını korur).

### 2.3. `[C]` Madde Kristali (`MatterCrystal`) Kesin Sınır Anayasası

- **İZİN VERİLEN (Sadece Ham Arazi Maddesi):** Doğal toprak (`LooseDirtClod`), kil (`ClayLump`), nehir kumu (`SandPile`), kırmataş/çakıl (`CrushedGravelAggregate`), ham taş/kireçtaşı parçaları (`RoughStoneChunk`, `LimestoneChunk`), ham maden cevheri (`OreChunk`). Kristal yalnızca ham kazı hacmini depolar ve ham arazi dolgu/hendek düzeltmesinde kullanılır.
- **KESİNLİKLE YASAK (İşlenmiş & Yapısal Ürünler):** Pişmiş tuğla (`FiredBrick`), kerpiç (`AdobeBrick`), kesme taş (`AshlarBlock`), kiremit (`RoofTile`), sönmemiş/sönmüş kireç, çimento torbası, yaş beton/harç kovası, kalas, kiriş, kütük, kalıp panosu, demir donatı, çelik H-kolon, cam panel, çivi, istasyon ve mobilya kitleri **`[C]` Kristaline ASLA girmez, kristalle üretilmez ve kristalle uzaktan yerleştirilmez.**

### 2.4. Tüm Eşyaların Eksiksiz Ana Kütle, Katman ve Taşıma Kapasitesi Tablosu (`InventoryItemKind 1..118` + Tüm Yeni Eşyalar)

> **Denetim Garantisi:** Bu ana tabloda `Stage1VisualHotbarAndInventoryUi.cs` içindeki **`InventoryItemKind` `1..118` arası her bir enum kimliği (118 adet) TEKİL satırda yer alır; hiçbir ID aralığı (ör. 13–16) birleştirilmemiştir.** Altına revizyonla eklenecek **`28` yeni eşya/istasyon** tekil satırlarda eklenmiştir.
> - **Sütun Anahtarı:** `Cep/Çanta` = Tier 1 (`Hotbar[9]`/`Backpack[24]` tek yuva max adet, `0` = Cep/Çanta YASAK); `El/Kucak/Omuz` = Tier 2–3 oyuncu gövde taşıma max adet; `Hod / El Arabası / Tomruk-Çelik Arabası / Şantiye Paleti` = Tier 3 lojistik araç/palet max kapasitesi (`Yok` = o araç türüne uygun değil).

#### Kategori 1: Aletler ve Silahlar (`Tools / Weapons` — `18` Mevcut + `7` Yeni)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 1 | `WeaponSword` | Dengelenir (kg dahil) | `1.40` | `1` | Kılıf / Tek El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `Yok` |
| 2 | `ToolPickaxe` | Dengelenir (kg dahil) | `2.20` | `1` | Kılıf / Çift El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `16` |
| 3 | `ToolAxe` | Dengelenir (kg dahil) | `1.90` | `1` | Kılıf / Tek El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `16` |
| 4 | `ToolMicroChisel` | Kart eklenir | `0.40` | `1` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `Yok` |
| 36 | `ToolStoneHammer` | Dengelenir | `1.95` | `1` | Tek El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `16` |
| 59 | `WeaponKatana` | Kart eklenir | `1.30` | `1` | Kılıf / Çift El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `Yok` |
| 60 | `WeaponGreatsword` | Kart eklenir | `3.20` | `1` (Çanta ağır) | Sırt Kılıfı / Çift El `1` | Hod `Yok` / El Arabası `4` / Araç `Yok` / Palet `Yok` |
| 61 | `WeaponRapier` | Kart eklenir | `1.10` | `1` | Kılıf / Tek El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `Yok` |
| 80 | `ToolTrowel` | Dengelenir (`Site-Link`) | `0.55` | `1` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `24` |
| 81 | `ToolChalkLine` | Kart eklenir (QoL) | `0.60` | `1` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `24` |
| 82 | `ToolHandSaw` | Dengelenir | `1.25` | `1` | Tek El `1` | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `20` |
| 83 | `ToolMasonChisel` | Kart eklenir | `0.90` | `1` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `24` |
| 84 | `ToolAdze` | Dengelenir | `1.55` | `1` | Tek El `1` | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `20` |
| 93 | `ToolShovel` | Dengelenir | `2.00` | `1` | Kılıf / Çift El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `16` |
| 94 | `ToolEarthTamper` | Kart `6.5 kg` güncellenir | `6.50` | `1` (hacimli) | Çift El / Omuz `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `12` |
| 95 | `ToolPlumbAndLevel` | Kart eklenir | `0.80` | `1` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `24` |
| 114 | `ToolConcreteVibrator` | **KALDIRILIR (Anakronizm)** | `0.00` | `0 (Kaldırıldı)` | `0` | Yerine `IronTampingRod`, `WoodenFormworkMallet`, `ResonanceCompactionStaff` |
| 115 | `ToolTorqueWrench` | **KALDIRILIR (Anakronizm)** | `0.00` | `0 (Kaldırıldı)` | `0` | Yerine `BlacksmithBoxSpannerAndDriftPin` |
| Yeni-01 | `IronTampingRod` | **Yeni (Sıkıştırma K1)** | `4.20` | `1` | Çift El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `16` |
| Yeni-02 | `WoodenFormworkMallet` | **Yeni (Sıkıştırma + Söküm)** | `2.40` | `1` | Tek/Çift El `1` | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `20` |
| Yeni-03 | `ResonanceCompactionStaff` | **Yeni (Arkan Sıkıştırma K2)** | `4.80` | `1` | Çift El / Omuz `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `12` |
| Yeni-04 | `BlacksmithBoxSpannerAndDriftPin` | **Yeni (Çelik Anahtar)** | `3.20` | `1` | Tek/Çift El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `16` |
| Yeni-05 | `QuarryFeatherAndWedges` | **Yeni (Ocak QoL Seti)** | `2.80` | `2` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `24` |
| Yeni-06 | `BeltedWorkLantern` | **Yeni (Eller Serbest Işık)** | `1.10` | `1` (Kemer Yuvası) | Kemer `1` (2 El Serbest) | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `16` |
| Yeni-07 | `TripodSiteFloodlight` | **Yeni (Şantiye Reflektörü)** | `8.50` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `4` / Araç `Yok` / Palet `8` |

#### Kategori 2: Zırh, Gıda, İksir ve Hayatta Kalma (`Survival / Armor / Food / Potions` — `21` Mevcut)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 13 | `ArmorHelmet` | Kart eklenir (kg dahil) | `2.50` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `Yok` |
| 14 | `ArmorChestplate` | Kart eklenir (`11.0 kg`) | `11.00` | `1` (Çanta sınırı) | Giyili / İki El `1` | Hod `Yok` / El Arabası `4` / Araç `Yok` / Palet `Yok` |
| 15 | `ArmorVambrace` | Kart eklenir (kg dahil) | `2.20` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `Yok` |
| 16 | `ArmorGreaves` | Kart eklenir (kg dahil) | `4.50` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `Yok` |
| 17 | `PotionHealth` | Kart eklenir | `0.25` | `8` | Tek El `1` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `Yok` |
| 18 | `PotionStamina` | Kart eklenir | `0.25` | `8` | Tek El `1` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `Yok` |
| 19 | `MedicalBandage` | Kart eklenir | `0.10` | `12` | Tek El `4` | Hod `Yok` / El Arabası `64` / Araç `Yok` / Palet `Yok` |
| 20 | `FoodCookedMeat` | İstif `64->16` | `0.55` | `16` | Tek El `2` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `Yok` |
| 21 | `FoodWildBerries` | İstif `64->24` | `0.18` | `24` | Avuç `6` | Hod `Yok` / El Arabası `64` / Araç `Yok` / Palet `Yok` |
| 22 | `FoodCleanWater` | Kart eklenir | `0.80` | `8` | Tek El `1` | Hod `Yok` / El Arabası `24` / Araç `Yok` / Palet `Yok` |
| 37 | `FoodRawMeat` | İstif `64->16` | `0.65` | `16` | Tek El `2` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `Yok` |
| 38 | `FoodBurntMeat` | İstif `64->16` | `0.40` | `16` | Tek El `2` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `Yok` |
| 39 | `RawHide` | İstif `64->8` | `1.40` | `8` | Kucak `4` | Hod `Yok` / El Arabası `24` / Araç `Yok` / Palet `32` |
| 44 | `LeatherBellows` | Korunur | `3.40` | `1` | İki El `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `8` |
| 52 | `WildGrainBundle` | İstif `64->16` | `0.75` | `16` | Kucak `6` | Hod `Yok` / El Arabası `36` / Araç `Yok` / Palet `48` |
| 53 | `MilledFlour` | İstif `64->16` | `1.00` | `16` | Kucak `4` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `48` |
| 55 | `WovenClothTunic` | Korunur | `1.30` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `Yok` |
| 56 | `OiledLeatherWindbreaker` | Korunur | `2.10` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `8` / Araç `Yok` / Palet `Yok` |
| 57 | `HeavyFurWinterParka` | Korunur | `3.10` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `Yok` |
| 58 | `FurLinedWinterBoots` | Korunur | `1.40` | `1` | Giyili / El `1` | Hod `Yok` / El Arabası `10` / Araç `Yok` / Palet `Yok` |
| 62 | `ScrollMartialStance` | Kart eklenir | `0.15` | `4` | Tek El `1` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `Yok` |

#### Kategori 3: Madencilik, Cevher, Toprak, Agrega ve Mineraller (`Mining / Ores / Minerals` — `23` Mevcut + `2` Yeni)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 6 | `VoxelBlock` | **İnşaat Kaldırılır (Ham Dolgu)** | `24.00` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `6` / Araç `Yok` / Palet `16` |
| 7 | `OreChunk` | İstif `64->8` (`[C]` izinli) | `2.50` | `8` | Kucak `4` | Hod `8` / El Arabası `40` / Araç `Yok` / Palet `64` |
| 8 | `MetalIngot` | İstif `64->8` | `2.90` | `8` | İki El `4` | Hod `8` / El Arabası `40` / Araç `Yok` / Palet `64` |
| 9 | `RoughStoneChunk` | Boyut/İstif `64->4` (`6.5 kg` kırılmış) | `6.50` | `4` (`[C]` izinli) | İki El `2` | Hod `6` / El Arabası `24` / Araç `Yok` / Palet `64` |
| 10 | `LooseDirtClod` | İstif `64->12` (`[C]` & `SpoilPile`) | `1.50` | `12` | Kürek/Kucak `6` | Hod `12` / El Arabası `48` / Araç `Yok` / Palet `128 (SpoilPile)` |
| 26 | `FlintStone` | İstif `64->24` | `0.45` | `24` | Avuç `6` | Hod `Yok` / El Arabası `64` / Araç `Yok` / Palet `64` |
| 27 | `PlantFiber` | İstif `64->32` | `0.15` | `32` | Kucak `16` | Hod `Yok` / El Arabası `64` / Araç `Yok` / Palet `64` |
| 28 | `KnappedAxeHead` | İstif `64->8` | `0.95` | `8` | Tek El `2` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `32` |
| 29 | `KnappedPickaxeHead` | İstif `64->8` | `1.05` | `8` | Tek El `2` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `32` |
| 30 | `KnappedKnifeBlade` | İstif `64->16` | `0.35` | `16` | Tek El `4` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `48` |
| 32 | `LeafPile` | İstif `64->24` | `0.25` | `24` | Kucak `12` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `64` |
| 33 | `ClayLump` | İstif `64->12` (`[C]` & `SpoilPile`) | `1.25` | `12` | Kucak `6` | Hod `12` / El Arabası `48` / Araç `Yok` / Palet `96 (SpoilPile)` |
| 34 | `SandPile` | İstif `64->12` (`[C]` izinli) | `1.50` | `12` | Kürek/Kucak `6` | Hod `12` / El Arabası `48` / Araç `Yok` / Palet `96` |
| 35 | `KnappedHammerHead` | İstif `64->8` | `1.25` | `8` | Tek El `2` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `32` |
| 40 | `CharcoalChunk` | İstif `64->24` | `0.45` | `24` | Kucak `12` | Hod `24` / El Arabası `64` / Araç `Yok` / Palet `128` |
| 41 | `RoastedOreChunk` | İstif `64->8` | `1.85` | `8` | Kucak `4` | Hod `8` / El Arabası `40` / Araç `Yok` / Palet `64` |
| 42 | `CrushedOrePowder` | İstif `64->16` | `1.20` | `16` | Kucak `6` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `64` |
| 46 | `IronBloomSponge` | İstif `64->4` | `4.80` | `4` | İki El `2` | Hod `4` / El Arabası `24` / Araç `Yok` / Palet `48` |
| 47 | `WroughtIronBar` | İstif `64->6` | `3.20` | `6` | İki El `3` | Hod `6` / El Arabası `32` / Araç `Yok` / Palet `64` |
| 48 | `SlagShard` | İstif `64->24` | `0.55` | `24` | Kucak `10` | Hod `16` / El Arabası `64` / Araç `Yok` / Palet `96` |
| 50 | `ResonanceCrystal` | İstif `64->16` | `0.85` | `16` | Tek El `4` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `48` |
| 54 | `CrushedFluxPowder` | İstif `64->16` | `1.00` | `16` | Kucak `6` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `64` |
| 69 | `LimestoneChunk` | İstif `64->4` (`6.5 kg` kırılmış) | `6.50` | `4` (`[C]` izinli) | İki El `2` | Hod `6` / El Arabası `24` / Araç `Yok` / Palet `64` |
| Yeni-08 | `CrushedGravelAggregate` | **Yeni (Kırmataş Agregası)** | `2.50` | `8` (`[C]` izinli) | Kucak `4` | Hod `12` / El Arabası `48` / Araç `Yok` / Palet `96` |
| Yeni-09 | `PozzolanaVolcanicAsh` | **Yeni (Tuğla Tozu/Puzolan)** | `1.20` | `12` | Kucak `6` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `64` |

#### Kategori 4: Ahşap, Kütük, Kalas ve Doğal Çatı (`Wood / Log / Planks` — `13` Mevcut)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 11 | `SplitFirewood` | İstif `64->8` | `1.20` | `8` | Kucak `6` | Hod `Yok` / El Arabası `36` / Araç `Yok` / Palet `64` |
| 12 | `Stick` | İstif `64->24` | `0.35` | `24` | Kucak `12` | Hod `Yok` / El Arabası `64` / Araç `Yok` / Palet `96` |
| 51 | `WindmillSailPanel` | Korunur (Katman 2/3) | `6.20` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `4` / Araç `6` / Palet `8` |
| 63 | `LogDebarked` | **Arketip Düzeltilir -> Katman 3** | `48.00` | `0 (Katman 3)` | Omuz `1` | Hod `Yok` / El Arabası `Yok` / Tomruk Arabası `3` / Palet `16` |
| 64 | `TimberPlank` | İstif `32->0` (Katman 2/3) | `11.50` | `0 (Katman 2/3)` | İki El `2` / Omuz `4` | Hod `Yok` / El Arabası `12` / Tomruk Arabası `16` / Palet `48` |
| 65 | `TimberBeam` | **Arketip Düzeltilir -> Katman 3** | `50.00` | `0 (Katman 3)` | Omuz `1` | Hod `Yok` / El Arabası `Yok` / Tomruk Arabası `3` / Palet `16` |
| 66 | `WattlePanel` | İstif `8->0` (Katman 2/3) | `10.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `6` / Araç `8` / Palet `16` |
| 68 | `ChinkingMossClay` | İstif `32->6` | `3.50` | `6` | İki El `4` | Hod `12` / El Arabası `24` / Araç `Yok` / Palet `48` |
| 78 | `ThatchBundle` | İstif `32->4` | `4.20` | `4` | Kucak `4` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `32` |
| 79 | `WoodShingle` | İstif `64->16` | `0.60` | `16` | Kucak `8` | Hod `16` / El Arabası `48` / Araç `Yok` / Palet `64` |
| 96 | `WoodenStake` | İstif `64->8` | `1.10` | `8` | Kucak `6` | Hod `Yok` / El Arabası `32` / Araç `Yok` / Palet `48` |
| 98 | `TemporaryWoodBrace` | İstif `32->0` (Katman 3) | `14.00` | `0 (Katman 3)` | İki El `1` / Omuz `2` | Hod `Yok` / El Arabası `6` / Tomruk Arabası `10` / Palet `16` |
| 101 | `GroovedTimberPost` | **Arketip Düzeltilir -> Katman 3** | `55.00` | `0 (Katman 3)` | Omuz `1` | Hod `Yok` / El Arabası `Yok` / Tomruk Arabası `3` / Palet `16` |

#### Kategori 5: Kâgir, Seramik, Kireç, Çimento ve 4 Beton Karışımı (`Masonry / Ceramics / Lime / Cement / Concrete` — `14` Mevcut + `4` Yeni)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 43 | `ClayTuyerePipe` | **Kırılgan + İstif `64->4`** | `2.60` | `4` | İki El `2` | Hod `Yok` / El Arabası `16 (Saman Kasalı)` / Araç `Yok` / Palet `24` |
| 45 | `ClayCruciblePot` | **Kırılgan + İstif `64->4`** | `2.20` | `4` | İki El `2` | Hod `Yok` / El Arabası `16 (Saman Kasalı)` / Araç `Yok` / Palet `24` |
| 67 | `AdobeBrick` | İstif `64->2` (Katman 2/3) | `5.00` | `2` | İki El `4` | Hod `8` / El Arabası `28` / Araç `Yok` / Palet `64` |
| 70 | `QuicklimePowder` | **Yağmura Duyarlı + `25 kg` Çuval** | `25.00` | `0 (Katman 2/3)` | İki El `1` | Hod `1` / El Arabası `6` / Araç `Yok` / Palet `24` |
| 71 | `SlakedLimePaste` | Katman 2/3 + `Pot-Life` | `14.00` | `0 (Katman 2/3)` | Tek/İki El `1–2` | Hod `2` / El Arabası `8` / Araç `Yok` / Palet `24 (Tekne)` |
| 72 | `MortarBucket` | **Dolu=`1`, `Pot-Life` + İade** | `20.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16 (Tekne)` |
| 73 | `AshlarBlock` | **Katman 2/3 (`36 kg`)** | `36.00` | `0 (Katman 2/3)` | İki El `1` | Hod `3` / El Arabası `12` / Araç `Yok` / Palet `48` |
| 74 | `FiredBrick` | **Cep `4` / Hod `12` / Palet `64`** | `3.20` | `4` | İki El `6` | Hod `12` / El Arabası `40` / Araç `Yok` / Palet `64` |
| 75 | `RoofTile` | **Kırılgan + Cep `4` / Saman Kasa** | `3.20` | `4` | İki El `6` | Hod `10` / El Arabası `36 (Saman Kasalı)` / Araç `Yok` / Palet `64` |
| 77 | `GlassPane` | **Kırılgan + Katman 2 (`6 kg`)** | `6.00` | `0 (Katman 2)` | İki El `1` | Hod `Yok` / El Arabası `8 (Saman Kasalı)` / Araç `Yok` / Palet `16` |
| 99 | `CobMudBall` | İstif `32->4` | `4.00` | `4` | İki El `4` | Hod `8` / El Arabası `24` / Araç `Yok` / Palet `48` |
| 100 | `RammedEarthMixBucket` | **Dolu=`1` + Kova İadesi** | `22.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16` |
| 106 | `PortlandCementBag` | **Yağmura Duyarlı + `25 kg` Çuval** | `25.00` | `0 (Katman 2/3)` | İki El `1` | Hod `1` / El Arabası `6` / Araç `Yok` / Palet `24` |
| 107 | `FreshConcreteBucket` | **Karışım 3 (C25/30), Dolu=`1`, `Pot-Life`** | `22.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16 (Tekne)` |
| Yeni-10 | `CementClinkerNodule` | **Yeni (`1450 °C` Klinker)** | `3.00` | `6` | İki El `4` | Hod `8` / El Arabası `36` / Araç `Yok` / Palet `64` |
| Yeni-11 | `GrobetonLevelingBucket` | **Yeni (Karışım 1: Grobeton)** | `22.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16 (Tekne)` |
| Yeni-12 | `RomanPozzolanaConcreteBucket` | **Yeni (Karışım 2: Roma/Horasan)** | `21.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16 (Tekne)` |
| Yeni-13 | `HydraulicResonanceConcreteBucket` | **Yeni (Karışım 4: Hidrolik/Rezonans)** | `23.00` | `0 (Katman 2)` | Tek El `1` / İki El `2` | Hod `2` / El Arabası `6` / Araç `Yok` / Palet `16 (Tekne)` |

#### Kategori 6: Donatı, Çelik İskelet, Bağlantı Elemanları ve Kalıp/Dikme (`Rebar / Steel / Fasteners / Formwork` — `14` Mevcut + `3` Yeni)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 76 | `IronHardware` | İstif `64->12` | `0.80` | `12` | Tek El `4` | Hod `Yok` / El Arabası `48` / Araç `Yok` / Palet `64` |
| 97 | `WoodenDowelPeg` | Korunur (`128`) | `0.08` | `128` | Avuç `32` | Hod `Yok` / El Arabası `256` / Araç `Yok` / Palet `256` |
| 102 | `PlywoodSheathingPanel` | **KALDIRILIR (OSB Anakronizmi)** | `0.00` | `0 (Kaldırıldı)` | `0` | Yerine `TimberFormworkBoard` |
| 103 | `WoodenArchCentering` | **Katman 3 (`35 kg`)** | `35.00` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `2` / Tomruk Arabası `4` / Palet `8` |
| 104 | `SlidingEarthFormwork` | **OSB Kaldırılır -> Katman 3** | `38.00` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `2` / Tomruk Arabası `4` / Palet `8` |
| 105 | `FloorJoistIronStrap` | İstif `32->6` | `2.20` | `6` | İki El `4` | Hod `Yok` / El Arabası `24` / Araç `Yok` / Palet `48` |
| 108 | `SteelRebarBundle` | **Katman 3 (`38 kg`)** | `38.00` | `0 (Katman 3)` | Omuz `1` | Hod `Yok` / El Arabası `4` / Çelik Arabası `6` / Palet `16` |
| 109 | `TelescopicShoringProp` | **KALDIRILIR (Anakronizm)** | `0.00` | `0 (Kaldırıldı)` | `0` | Yerine `TimberWedgeShoringProp` & `IronScrewJackProp` |
| 110 | `SteelAnchorBoltSet` | İstif `32->4` | `3.50` | `4` | Tek/İki El `2` | Hod `Yok` / El Arabası `16` / Araç `Yok` / Palet `32` |
| 111 | `SteelHBeamColumn` | **Katman 3 (`140 kg` — Ağır Çelik)** | `140.00` | `0 (Katman 3)` | 2-Kişi Kanca `1` (Tek Yavaş) | Hod `Yok` / El Arabası `Yok` / Çelik Arabası `3` / Palet `16` + Vinç |
| 112 | `SteelGuyWireBrace` | İstif `32->2` | `8.00` | `2` | İki El `2` | Hod `Yok` / El Arabası `12` / Çelik Arabası `16` / Palet `24` |
| 113 | `SteelXBraceAndDeck` | **Katman 3 (`55 kg`)** | `55.00` | `0 (Katman 3)` | İki El / Omuz `1` | Hod `Yok` / El Arabası `Yok` / Çelik Arabası `4` / Palet `16` + Vinç |
| 116 | `WroughtIronNail` | Korunur (`256`) | `0.04` | `256` | Avuç `64` | Hod `Yok` / El Arabası `512` / Araç `Yok` / Palet `512` |
| 117 | `BentIronNail` | Korunur (`256`) | `0.04` | `256` | Avuç `64` | Hod `Yok` / El Arabası `512` / Araç `Yok` / Palet `512` |
| Yeni-14 | `TimberFormworkBoard` | **Yeni (Meşe Kalıp Panosu)** | `16.00` | `0 (Katman 2/3)` | İki El `1–2` | Hod `Yok` / El Arabası `10` / Tomruk Arabası `16` / Palet `24` |
| Yeni-15 | `TimberWedgeShoringProp` | **Yeni (Kamalı Meşe Dikme)** | `20.00` | `0 (Katman 3)` | Omuz / İki El `1` | Hod `Yok` / El Arabası `6` / Tomruk Arabası `8` / Palet `16` |
| Yeni-16 | `IronScrewJackProp` | **Yeni (Demir Vidalı Dikme)** | `26.00` | `0 (Katman 3)` | Omuz / İki El `1` | Hod `Yok` / El Arabası `5` / Çelik Arabası `8` / Palet `16` |

#### Kategori 7: Kaplar, Taşıyıcılar, Arabalar, İskele ve Şantiye İstasyonları (`Containers / Carts / Scaffolding / Site Stations` — `15` Mevcut + `12` Yeni)

| ID | `InventoryItemKind` / Sembol | Karar | Birim (`kg`) | Cep / Çanta Max | El / Kucak / Omuz Max | `BrickHod` / El Arabası / Tomruk-Çelik Arabası / Palet Max |
|---:|---|---|---:|---:|---:|---|
| 5 | `ToolFluidFlask` | Korunur (`boş=4 / dolu=1`) | `0.30 / 1.30` | `4` (boş) / `1` (dolu) | Tek El `1` | Hod `Yok` / El Arabası `24` / Araç `Yok` / Palet `Yok` |
| 23 | `PlaceableCampfire` | İstif `4->1` (Taş+Odun Demeti) | `15.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `4` / Araç `Yok` / Yerinde Kurulum |
| 24 | `ToolFluidBucket` | **Kalıcı Kap (Boş=`2`, Dolu=`1`)** | `2.00 / 14.00` | `2` (boş) / `0` (dolu) | Tek El `1` / İki El `2` | Hod `2` / El Arabası `8` / Araç `Yok` / Palet `16` |
| 25 | `ToolFluidCauldron` | Kart eklenir | `8.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `4` / Araç `Yok` / Palet `8` |
| 31 | `PlaceableStoneKiln` | **SİHİRLİ KİT KALDIRILIR** | `0.00` | `0 (Yerinde Örme)` | `0` | Blueprint izi + yerinde `RoughStoneChunk`/`FiredBrick` + Harçla örülür |
| 49 | `WoodenWheel` | İstif `8->1` (Katman 2/3) | `7.50` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `6` / Tomruk Arabası `8` / Palet `12` |
| 85 | `RopeAndPulley` | İstif `8->2` | `4.50` | `2` | İki El `2` | Hod `Yok` / El Arabası `12` / Araç `Yok` / Palet `16` |
| 86 | `ModularScaffoldingKit` | **LUT Düzeltilir (`64->0`, Katman 3)** | `65.00` | `0 (Katman 3)` | 2-Kişi / İki El `1` | Hod `Yok` / El Arabası `2` / Tomruk Arabası `4` / Palet `8` |
| 87 | `PulleyCraneKit` | **LUT Düzeltilir (`64->0`, Katman 3)** | `140.00` | `0 (Katman 3)` | İki El Parçalı `1` | Hod `Yok` / El Arabası `Yok` / Ağır Araba `2` / Şantiyede Kurulum |
| 88 | `DoorKit` | Katman 2/3 (`22 kg`) | `22.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `4` / Araç `6` / Palet `8` |
| 89 | `WindowKit` | Katman 2/3 (`12 kg`) | `12.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `6` / Araç `8` / Palet `12` |
| 90 | `StairKit` | **SİHİRLİ KİT KALDIRILIR** | `0.00` | `0 (Yerinde Montaj)` | `0` | Yerinde Yanak Kirişi + Basamak Kalası / Beton Basamak Kalıbıyla kurulur |
| 91 | `FireplaceChimneyKit` | **SİHİRLİ KİT KALDIRILIR** | `0.00` | `0 (Yerinde Örme)` | `0` | Yerinde `AshlarBlock` + `FiredBrick` + `MortarBucket` ile örülür |
| 92 | `InteriorFurnitureKit` | Katman 2/3 (`1` Parça Paketi) | `28.00` | `0 (Katman 2/3)` | İki El `1` | Hod `Yok` / El Arabası `3` / Araç `4` / Palet `8` |
| 118 | `SimpleWoodenLadder` | **İstif `4->0` (Omuzda `1`)** | `18.00` | `0 (Katman 3)` | Omuz `1` | Hod `Yok` / El Arabası `Yok` / Tomruk Arabası `4` / Palet `8` |
| Yeni-17 | `BrickHod` | **Yeni (Omuz Tuğla/Harç Semeri)** | `3.50` (boş) | `0 (Katman 3 Aparatı)` | Omuz `1` (`12` tuğla / `3` taş / `2` kova harç) | Tekne olarak giyilir / El Arabası `4` / Palet `8` |
| Yeni-18 | `LogAndSteelCart` | **Yeni (Ağır Tomruk & Çelik Arabası)** | `45.00` (boş araç) | `0 (Dünya Aracı)` | Çekme Kolu | Max `3` H-kolon/Kütük/Kiriş veya `~450 kg` |
| Yeni-19 | `SiteTarpaulinShed` | **Yeni (Şantiye Branda Sundurma)** | `14.00` | `0 (Katman 3)` | İki El `1` | Hod `Yok` / El Arabası `3` / Araç `6` / Yerinde Kurulum |
| Yeni-20 | `StrawShippingCrate` | **Yeni (Kırılgan Saman Kasası)** | `4.00` (boş) | `0 (Katman 2/3)` | İki El `1` (`8` Cam / `16` Kiremit / `8` Seramik) | Hod `Yok` / El Arabası `4` / Araç `Yok` / Palet `12` |
| Yeni-21 | `HandQuernStone` | **Yeni (Taş El Değirmeni)** | `32.00` | `0 (Katman 3 İstasyon)` | İki El `1` | Hod `Yok` / El Arabası `1` / Araç `2` / Şantiyede Sabit |
| Yeni-22 | `ConcreteMixingTrough` | **Yeni (Beton Karıştırma Teknesi)** | `42.00` | `0 (Katman 3 İstasyon)` | İki El `1` (boş) | Hod `Yok` / El Arabası `1` / Araç `2` / Şantiyede Sabit (`12` kova hacim) |
| Yeni-23 | `MortarSlakingTrough` | **Yeni (Kireç Söndürme Teknesi)** | `38.00` | `0 (Katman 3 İstasyon)` | İki El `1` (boş) | Hod `Yok` / El Arabası `1` / Araç `2` / Şantiyede Sabit (`12` kova hacim) |
| Yeni-24 | `SiteBrazier` | **Yeni (Don-Kür Şantiye Mangalı)** | `18.00` | `0 (Katman 3 İstasyon)` | İki El `1` | Hod `Yok` / El Arabası `2` / Araç `Yok` / Şantiyede Sabit (`4.5 m` ısı) |
| Yeni-25 | `WaterwheelAssembly` | **Yeni (Akarsu Su Çarkı)** | `120.00` | `0 (Yerinde İstasyon)` | Parçalı Montaj | Tomruk Arabası ile bileşenler taşınır (`<= 8 m` şaft) |
| Yeni-26 | `MechanicalAutoBellows` | **Yeni (Otomatik Körük)** | `24.00` | `0 (Katman 3 İstasyon)` | İki El `1` | Hod `Yok` / El Arabası `2` / `MasonryKiln` şaftına bağlanır |
| Yeni-27 | `ContinuousPaddleMixer` | **Yeni (Mekanik Paletli Mikser)** | `48.00` | `0 (Katman 3 İstasyon)` | Parçalı Montaj | Tomruk/El Arabası ile taşınır (`ConcreteMixingTrough` üstüne takılır) |
| Yeni-28 | `HaulerCarryHook` | **Yeni (2 Kişilik Taşıma Kancası)** | `2.60` | `1` (Alet) | 2 Kişi / NPC Ortak Tutuş | Hod `Yok` / El Arabası `8` / `140 kg` H-kolon hız cezasını `%50` azaltır |

---

## 3. Beton Üretim Zinciri, 4 Karışım ve İzole Viskoz Sıvı Fiziği

### 3.1. Hammaddeden Karışıma Tam Kimyasal Zincir ([DOK3 §1.1](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#11-gerçekçi-hammadde--bağlayıcı--harçbeton-tedarik-zinciri))

1. **Kireçtaşı Kalsinasyonu (`900 °C`):** `LimestoneChunk (ID=69)` → `MasonryKiln` içinde `900 °C`'de pişirilir → `QuicklimePowder (CaO)`. (Yağmura açıkta kalırsa ekzotermik tepkimeyle bozulur.)
2. **Söndürme (`MortarSlakingTrough`):** `QuicklimePowder` + `Water` → `63.5 kJ/mol` ekzotermik buhar/ısı tepkimesi → `SlakedLimePaste (Ca(OH)2)`.
3. **Klinker Sinterleme & Öğütme (`1450 °C`):** `LimestoneChunk` + `ClayLump` + `SlagShard`/Demir → Körük (`LeatherBellows` veya `MechanicalAutoBellows`) destekli `MasonryKiln` (`1450 °C`) → `CementClinkerNodule` → **Erken aşama:** `HandQuernStone` (yüksek stamina, düşük verim) veya **Seri üretim:** `Windmill` / `WaterwheelAssembly` değirmeni (`TryLoadWindmillClinker`) → `PortlandCementBag (25 kg)`.
4. **Puzolan & Kırmataş Hazırlığı:** Pişmiş kırık tuğla/seramik tozu (`PozzolanaVolcanicAsh`) + Çekiçle/`MasonsChiselTable` veya mekanik kırıcıyla kırılmış köşeli **`CrushedGravelAggregate` (Kırmataş)** + `SandPile` (Nehir kumu).
5. **Karıştırma Teknesi (`ConcreteMixingTrough`):** Bağlayıcı + Kum + Kırmataş + Su (`w/c`) oranları karıştırılarak 4 farklı beton kovası/tekne yüküne doldurulur (`ContinuousPaddleMixer` ile sürekli karıştırma mümkündür).

### 3.2. Dört Farklı Beton Karışımı, Tarihsel Sıkıştırma + Arkan Yükseltme

| Karışım Türü (`ConcreteMixKind`) | Reçete (Hacimsel `B:K:A` + `w/c`) | Sıkıştırma Yöntemi | Oynanış ve Mekanik Farkı |
| :--- | :--- | :--- | :--- |
| **1. `Grobeton` (`GrobetonLevelingBucket`)** | `1` Çimento/Kireç : `3` Kum : `5` Kırmataş (`w/c 0.65`) | `WoodenFormworkMallet` veya `IronTampingRod` | **YALNIZCA** kazılı temel hendeği tabanına ince tesviye yatağı (`0.10–0.15 m`) olarak dökülür. Donatının toprakla temasını keser; kolon/kirişte kullanılırsa düşük dayanım uyarısı verir ve 2. kat yükünde çatlar/çöker. |
| **2. `Roma / Horasan Puzolanik Betonu` (`RomanPozzolanaConcreteBucket`)** | `1` Sıcak `QuicklimePowder` : `2` `PozzolanaVolcanicAsh` + Kaba Taş (`w/c 0.50`) | `IronTampingRod` + `WoodenFormworkMallet` | **Su altında %100 priz alır (`underwater curing`)!** Nehir kenarı, su çarkı ayağı, hendek suyunda yıkanmaz. *Hot-mix* kimyası sayesinde mikro çatlakları zamanla kendi onarır (*self-healing*). |
| **3. `Yapısal Betonarme Betonu` (`FreshConcreteBucket`, `C25/30`)** | `1` `PortlandCementBag` : `2` Kum : `3` `CrushedGravelAggregate` (`w/c 0.45–0.55`) | `IronTampingRod` + `WoodenFormworkMallet` (veya `ResonanceCompactionStaff`) | Tüm çok katlı kolon, kiriş, radye ve kat tabliyelerinin ana betonudur. **`SteelRebarBundle` donatısı zorunludur** (donatısız dökülürse eğilme dayanımı `%30`'a düşer); kalıp ve kür süresi tam uygulanır. |
| **4. `Hidrolik / Don-Dirençli / Rezonans Betonu` (`HydraulicResonanceConcreteBucket`, `C40+`)** | `1` Portland : `1.5` Kum : `2.5` Kırmataş + `Pozzolana` + Öğütülmüş `ResonanceCrystal` (`w/c 0.40`) | `ResonanceCompactionStaff` (en hızlı) veya yoğun şişleme | **Soğuk biyomlarda (`<= -10 °C`) DONMAZ** (normal yaş beton donup `%40` dayanım kaybeder); yüksek basınç/akıntıda yıkanmaz (*anti-washout*), **3–4+ katlı kulelerin** ve konsol/kemer yüklerinin gereksinimidir. |

**3 Sıkıştırma Aracı (`ToolConcreteVibrator` Yerine):**
1. **`IronTampingRod` (Demir Şişleme Çubuğu):** Kalıp içine dökülen her katmanı (`0.25–0.35 m` lift) dikey daldırarak (*rodding*) iri agrega kemerleşmesini kırar ve hapsolmuş hava boşluğunu (`AirVoidFraction`) azaltır.
2. **`WoodenFormworkMallet` (Ahşap Kalıp Tokmağı):** Kalıp dış tahtasına vurarak tiksotropik şokla betonun donatı köşelerine oturmasını sağlar; ayrıca kür tamamlandığında kalıp panellerini ve kamalarını **`%100` hasarsız sökme** aracı olarak işlev görür.
3. **`ResonanceCompactionStaff` (Arkan Rezonans Asası):** `ResonanceCrystal (ID=50)` uçlu arkanik yükseltme; yüksek yoğunluklu sıkıştırmayı `1.5–2.0 sn` içinde `AirVoidFraction <= %1.5` kalitesinde tamamlar.

### 3.3. İzole Yüksek Viskoziteli Sıvı Beton Fiziği (Su & Lav'a `%0` Dokunuş)

- **Dondurulmuş Çekirdek Koruması (`0 diff`):** `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs` ve `ChunkFluidActivityMask.cs` dosyaları **`0 diff`** ile korunur ([DOK2 §3.1](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#31-16-bit-fluidcell16-ve-neden-sulava-dokunulmamalı)).
- **Kalıp İçi Viskoz Akış:** `PouringConcreteBucket` / kova eğildiğinde `ParticleSystem` parabolik viskoz beton şeridi döker. Kalıp duvarları (`TimberFormworkBoard` / hendek duvarı) sızdırmaz sınır ($k_{\text{form}} = 0$) oluşturur; beton `0.20 m` seyrek alt-voksel `ViscousConcreteSlurrySystem` üzerinde en düşük köşeye ağır ağır akarak yükselir.
- **Kalıpsız Döküm & Erken Kalıp Sökümü (Çimen Üzerinde Katı Kutu Hatası Çözümü):**
  - Oyuncu **kalıp veya kazılı hendek olmadan** çimene/zemine beton dökmeye çalışırsa (ya da kalıbı kür tamamlanmadan erken sökerse, ya da destek eksikliğinden hidrostatik kalıp patlaması `Blowout` olursa) havada/yerde keskin dikdörtgen kutu **ASLA OLUŞMAZ!**
  - Taze beton kendi `ConcreteMixKind` Bingham akma gerilimine ($\tau_0$) uygun olarak arazi eğiminden aşağı akıp **yuvarlak kenarlı çökme konisi birikintisi (`Slump Puddle`)** olarak yayılır ve sertleştiğinde ince bir katman olarak kalır.

---

## 4. Tüm 5 Bina Ekolü × 10 Detaylı Hayatta Kalma Aşaması ve `[F2]` Stage 1..10 + Kit Sözleşmeleri

### 4.1. 5 Bina Ekolünün 10 Adımlı Hayatta Kalma İnşaat Çizelgesi

| Aşama | 1. Sütunlu Kütük Ev (`LogPostAndFill`) | 2. Çantı Kütük Ev (`LogCabinNotched`) | 3. Taş / Tuğla Kâgir (`StoneMasonry`) | 4. Betonarme (`ReinforcedConcrete`) | 5. Çelik İskelet (`SteelFrame`) |
| :---: | :--- | :--- | :--- | :--- | :--- |
| **1** | Şantiye temizliği + Çırpı İpi (`ToolChalkLine`) & Köşe Kazıkları (`WoodenStake`); kütük/kalas/araba/palet lojistiği | Şantiye temizliği + Köşe Kazıkları + Çırpı İpi; soyulmuş kütük yığınları & `LogAndSteelCart` | Şantiye temizliği + Köşe Kazıkları; kesme taş/tuğla paleti + `MortarSlakingTrough` + `BrickHod` | Şantiye temizliği + Köşe Kazıkları + `SiteTarpaulinShed`; kalıp, donatı, çimento paleti & `ConcreteMixingTrough` | Şantiye temizliği + Köşe Kazıkları; H-kolon/X-çapraz çelik rafı, `LogAndSteelCart`, `PulleyCraneKit` |
| **2** | Temel direk çukurları (`ToolShovel >= 0.45 m`) + hafriyat `SiteSpoilPile` | Çevre sürekli temel hendeği (`>= 0.45 m`) + çakıl/taş yatağı + `SiteSpoilPile` | Sürekli taş temel hendeği + `Grobeton` (`GrobetonLevelingBucket`) veya kırmataş yatağı | Tam radye temel hendeği + `Grobeton` tesviye yatağı + `SiteSpoilPile` | Noktasal pabuç çukurları (`ToolShovel`) + taban `Grobeton` yatağı |
| **3** | Zemin ana direkleri (`LogDebarked`, `StoryIndex == 0`) çukura oturt & geri dolgu/taşla sıkıştır | Zemin yastık kütükleri (**Yalnız `StoryIndex == 0` alt sıra!**) köşe kertikli | Zemin temel pabuçları (`MasonryPier && StoryIndex == 0`) + zemin ilk sıra taban taşı | Radye demir hasırı (`SteelRebarBundle`) + **Zemin Kat (`StoryIndex == 0`)** kolon ankraj filizleri & ilk kalıp | Pabuç betonu + `SteelAnchorBoltSet` + **Zemin Kat (`StoryIndex == 0`)** `SteelHBeamColumn` |
| **4** | Direk üstü zıvanalı oluk açma (`ToolAxe` + `WoodenDowelPeg`) + 1./2. kat duvar kütükleri | Kertikli/boğazlı geçmeli duvar kütükleri yükseltme (kapı/pencere boşluklu) | Harçlı (`MortarBucket`) şaşırtmalı taş/tuğla duvar + `WoodenArchCentering` kemer kalıbı & kilit taşı | **Katmanlı İnşa:** Zemin kolon kalıbı (`TimberFormworkBoard`) + `TimberWedgeShoringProp`/`IronScrewJackProp` dikme + `0.6–0.8m` lift döküm & `IronTampingRod`/`WoodenFormworkMallet` sıkıştırma; ardından zemin kiriş & 1. kat tabliye kalıbı/donatısı | Çelik kat kirişleri + `SteelXBrace` çaprazlar + `BlacksmithBoxSpannerAndDriftPin` ile bulon/perçin sıkma |
| **5** | Ara kat zemin kirişleri, direk tepesi U-beşikleri, mahya & eğimli çatı mertekleri | Ara kat kirişleri, beşik çatı mahya & eğimli mertek iskeleti | Kür sonrası `WoodenArchCentering` kemer kalıbı sökümü (`%100` iade) + ahşap hatıl & çatı mertekleri | Kür kontrolü (`Cure >= 0.85`) sonrası zemin kalıp sökümü + kat tabliyesi & düz teras betonu dökümü + sıkıştırma + kışsa `SiteBrazier` koruma | Trapez çelik döşeme sacı (`SteelXBraceAndDeck`) + ince donatı hasırı + üst tabliye & teras betonu dökümü |
| **6** | Ara kat döşeme kalası (`TimberPlank` + `WroughtIronNail`) + `WattlePanel` dolgu + yerinde yanak/basamak merdiven | 1./2. kat döşeme kalasları (`TimberPlank`) + yerinde kurulan 13 basamaklı iç merdiven | Kat döşeme kalasları + taş/ahşap merdiven + **lento kirişleri** | Tabliye dikme & kalıp sökümü (`[K]` / `WoodenFormworkMallet` ile `Hold-Drag`, `%100` pano iadesi) + **Tuğla dolgu duvar (`ToolTrowel` + `Site-Link`)** + beton merdiven | 2. kat H-kolon/kiriş + merdiven + **Tuğla / `GlassPane` cephe dolgu duvarları** |
| **7** | Saz / ahşap zona çatı (`ThatchBundle`/`WoodShingle`) + `DoorKit` / `WindowKit` doğrama montajı | Ahşap zona/saz çatı + menteşeli kapı & açılır pencere kepenkleri | Kil kiremit (`RoofTile`, `StrawShippingCrate`'ten) + kemerli kapı & kurşunlu cam pencere | Kiremit/saç çatı veya teras `VerticalLadderHatch` + doğramaya tam hizalı kapı/pencere | Oluklu çelik çatı / teras çıkış kapağı + kapı/pencere çerçeveleri |
| **8** | Yerinde taş şömine+baca örme (`AshlarBlock`+`Mortar`) + yatak, masa, sandık, bıçkı | Yerinde şömine+baca örme + iç mobilya & bıçkı tezgâhı | Yerinde taş şömine+baca + zanaat masası, yatak, sandık, aydınlatma | Yerinde şömine/ocak + iç çalışma tezgâhı, yatak, sandık, `TripodSiteFloodlight` | İç ocak/şömine, masa, sandık, yatak ve aydınlatma |
| **9** | Samanlı kil sıva, kireç badana, tavan yalıtımı, korkuluk & `ChinkingMossClay` | Kütük arası yosun-kil kalafatı (`ChinkingMossClay`) + dış harç teknesi | Evrensel kireç/Horasan sıvası (`ToolTrowel` + `MortarSlakingTrough`) | Tam yüzey kireç/çimento sıvası (`ToolTrowel` + `Shift+RMB` çoklu yüzey) | Cephe/iç duvar sıvası & çelik koruyucu astar kaplama |
| **10** | Mineral doğal boyama (`MaterialId 200..207`) + odun rafı, yağmur fıçısı, `MechanicalSawmill` | Mineral boya/yağ + tüm yaşam istasyonları, kiler & hızar | 8 Mineral boya rengi + `MasonsChiselTable`, su fıçısı, tam yaşam tesisi | 8 Mineral boya rengi + teras korkuluk & dış atölye istasyonları (`ConcreteMixingTrough`) | 8 Mineral boya rengi + tam yaşam ve endüstri tesisi |

### 4.2. `[F2]` Aşama 1..10 Tam Doğum (`Spawn`) + Şantiye Paleti / Araba Kit Sözleşmesi (`5 Ekol`)

Mevcut [Stage1InteractivePlayController.cs](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#41-çağrı-zinciri-f2---hayalet--shift---ekol-kurulumu) `PrepareConstructionSitePadAndKit` (`L14640-15151`) ve [SchoolStagingStageFilter.cs](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#42-5-ekol--aşama-110-mevcut-davranış-ve-hata-matrisi-schoolstagingstagefiltercs) aşağıdaki kanonik sözleşmeye yükseltilir:

1. **Evrensel Aşama 1 Kuralı (`0` Tonluk Cep Basımı):**
   - `Hotbar[0..8]` yuvalarına **yalnızca hafif el aletleri** (toplam `<= 15 kg`, anakronik `ToolConcreteVibrator`/`ToolTorqueWrench` olmadan) ve gerekiyorsa en fazla 1 küçük sarf yuvası (`WroughtIronNail`, `WoodenDowelPeg`, `ToolChalkLine`, `WoodenStake`) verilir.
   - Tüm yapısal malzemeler (`LogDebarked`, `TimberBeam`, `TimberPlank`, `AshlarBlock`, `FiredBrick`, `PortlandCementBag`, `TimberFormworkBoard`, `TimberWedgeShoringProp`, `IronScrewJackProp`, `SteelRebarBundle`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `FreshConcreteBucket`) **sırt çantasına BASILMAZ**; şantiye pedi etrafına fiziksel **Şantiye Paletleri (`SiteMaterialPile`), El Arabası (`Stage1WheelbarrowController`), Tomruk/Çelik Arabası (`LogAndSteelCart`), Harç/Beton Teknesi ve `SiteTarpaulinShed` / `StrawShippingCrate`** olarak doğar.

| Ekol | `[F2]` Aşama 1 Fiziksel Kit & Araç Sözleşmesi (Pad Etrafı) | `[F2]` Aşama 2 | `[F2]` Aşama 3 Kesin Spawn Filtresi (Sıfır Havada Parça) | `[F2]` Aşama 4–5 Spawn | `[F2]` Aşama 6–10 Spawn |
|---|---|---|---|---|---|
| **`LogPostAndFill`** | **Hotbar:** `Shovel, Axe, Adze, StoneHammer, HandSaw, ChalkLine, Trowel, Nail(64), Stake(8)`<br/>**Pad:** `LogAndSteelCart` + `2x` `SiteMaterialPile(LogStack)` (`16× 8.5m` + `24× 4.5m` kütük), `SiteMaterialPile(TimberStack)` (`44` kalas), El Arabası (`WattlePanel`, `ThatchBundle`, `DoorKit`, `WindowKit`), `SiteSpoilPile` | + 2 katlı plan hologramı + `Site BOM` | Yalnızca `el.Kind == PlanElementKind.Post && el.StoryIndex == 0` (gömülü direkler) | **4:** `Post` + `WallLog`; **5:** `FloorBeam`, `RidgeOrTieBeam`, `Rafter` | **6:** `FloorPlank` + yerinde merdiven; **7:** `RoofSheathing` + doğrama; **8:** yerinde şömine + mobilya; **9:** sıva+korkuluk; **10:** boya+hızar |
| **`LogCabinNotched`** | **Hotbar:** `Shovel, Axe, Adze, StoneHammer, HandSaw, ChalkLine, Nail(64), Peg(64), ChinkingMossClay(6)`<br/>**Pad:** `LogAndSteelCart` + `SiteMaterialPile(LogStack)` (`16× 6.8m` + `16× 4.5m` kütük), `TimberStack`, El Arabası, `MortarSlakingTrough` | + Çantı plan hologramı + `Site BOM` | `el.Kind == PlanElementKind.WallLog && el.StoryIndex == 0 && (el.Position.Y - baseY <= 0.65f)` | **4:** `WallLog \| Post`; **5:** `FloorBeam`, `RidgeOrTieBeam`, `Rafter` | **6:** `el.Kind != RoofSheathing`; **7–8:** çatı, doğrama, şömine+mobilya; **9:** kalafat+tekne; **10:** boya+istasyonlar |
| **`StoneMasonry`** | **Hotbar:** `Shovel, Pickaxe, Trowel, MasonChisel, ChalkLine, PlumbAndLevel, HandSaw, Nail(32), Stake(8)`<br/>**Pad:** `SiteMaterialPile(StoneBrickPallet)` (`48` `AshlarBlock` + `64` `FiredBrick`), `StrawShippingCrate` (`RoofTile`, `GlassPane`), `MortarSlakingTrough` + `BrickHod` + El Arabası (`WoodenArchCentering`, `TimberBeam`) | + 0.40 m Kâgir planı + `Site BOM` | `(el.Kind == PlanElementKind.MasonryPier && el.StoryIndex == 0) \|\| (el.Kind == PlanElementKind.MasonryWallBlock && el.StoryIndex == 0 && el.Position.Y - baseY <= 0.65f)` *(Üst kat ayakları filtrelenir!)* | **4:** `MasonryWallBlock`, `MasonryPier`, `ArchCenteringFrame`, `ArchVoussoirStone`, `ArchKeystone`; **5:** `ArchCenteringFrame` **sökülür**, `FloorBeam`, `RidgeOrTieBeam`, `Rafter`, `Post` eklenir | **6:** `!= ArchCenteringFrame && != RoofSheathing`; **7–8:** kiremit çatı, doğrama, şömine+mobilya; **9:** kireç sıva; **10:** mineral boya + `MasonsChiselTable` |
| **`ReinforcedConcrete`** | **Hotbar:** `Shovel, IronTampingRod, WoodenFormworkMallet, Trowel, ChalkLine, PlumbAndLevel, HandSaw, Nail(64), AnchorBolt(4)`<br/>**Pad:** `SiteTarpaulinShed` altında `PortlandCementBag(24)`, `SiteMaterialPile(SteelAndRebarRack)` (`16` `SteelRebarBundle`), `TimberStack` (`24` `TimberFormworkBoard` + `16` `TimberWedgeShoringProp`/`IronScrewJackProp`), `StoneBrickPallet` (`64` `FiredBrick`), `ConcreteMixingTrough` (`Grobeton`+`C25`), `MortarSlakingTrough`, `BrickHod`, El Arabası, `PulleyCraneKit` (`14 m`) | + Radye/Kolon/Tabliye planı + `Site BOM` | **`el.Kind == PlanElementKind.ConcreteFoundationSlab \|\| ((el.Kind == PlanElementKind.ConcreteColumn \|\| el.Kind == PlanElementKind.FormworkPanel \|\| el.Kind == PlanElementKind.RebarCage) && el.StoryIndex == 0 && el.Stage == PlanBuildStage.Stage1_Posts)`** *(Üst kat kolon ve tabliye `RebarCage` = **0**!)* | **4:** Zemin kolon + kat çerçeve `FloorBeam`/`RidgeOrTieBeam` + `ShoringProp` + (`StoryIndex == 0 \|\| Stage <= Stage2_FloorGirders` kalıp/donatı — havada 2. kat çatı donatısı yok!); **5:** Tamamlanmış `ConcreteSlabDeck`, teras & mertek | **6:** `!IsTemporarySupportElement(el.Kind)` -> kalıp/dikme sökülür + tuğla dolgu + beton merdiven; **7–8:** doğrama, `VerticalLadderHatch`, şömine+mobilya; **9:** sıva (`206`); **10:** boya + tam atölye |
| **`SteelFrame`** | **Hotbar:** `Shovel, BlacksmithBoxSpannerAndDriftPin, Trowel, IronTampingRod, ChalkLine, PlumbAndLevel, AnchorBolt(4), Nail(32), Stake(8)`<br/>**Pad:** `LogAndSteelCart` + `SiteMaterialPile(SteelAndRebarRack)` (`16` `SteelHBeamColumn`, `16` `SteelXBraceAndDeck`, `8` `SteelRebarBundle`), `PulleyCraneKit` (`14 m`), `StoneBrickPallet` (`64` `FiredBrick`), `ConcreteMixingTrough` + `MortarSlakingTrough`, `StrawShippingCrate` (`GlassPane`), El Arabası | + Çelik pabuç/H-kolon/X-çapraz planı + `Site BOM` | **`el.Kind == PlanElementKind.ConcreteFoundationSlab \|\| ((el.Kind == PlanElementKind.SteelHColumn \|\| el.Kind == PlanElementKind.RebarCage) && el.StoryIndex == 0 && el.Stage == PlanBuildStage.Stage1_Posts)`** *(2. kat ve çatı terası `RebarCage` = **0**!)* | **4:** `StoryIndex == 0..1` destekli `SteelHColumn`, `FloorBeam`, `RidgeOrTieBeam`, `SteelXBrace` & ilgili kat `RebarCage`; **5:** `ConcreteSlabDeck` (trapez tabliye), `FloorPlank`, teras & çatı | **6:** `!IsTemporarySupportElement` -> merdiven + cephe tuğla/cam dolgu; **7–8:** doğrama, mobilya; **9:** sıva/astar; **10:** boya (`200`) + tam tesis |

### 4.3. Serbest Hayalet Önizleme, Yerçekimi Koruması ve Ekol-Duyarlı HUD

1. **Zorunlu Serbest Dünya Hayalet Önizlemesi (`Green / Yellow / Red`):**
   - [Stage1TimberPlacementPreviewController.cs](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#hata-2-yerçekimine-aykırı-tuğla-merdiveni-desteksiz-kolonlar-ve-sıfır-serbest-hayalet-önizleme) (`L1904-1938`) genişletilir: `FiredBrick`, `AshlarBlock`, `AdobeBrick`, `MortarBucket`, `FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `TimberFormworkBoard`, `SteelRebarBundle`, `TimberWedgeShoringProp`, `IronScrewJackProp`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SiteTarpaulinShed`, `StrawShippingCrate` dahil tüm serbest yerleştirilebilir öğeler `Green / Yellow / Red` canlı 3B hayalet önizleme gösterir.
2. **Yerçekimine Aykırı Blok & Desteksiz Kolon Yasağı:**
   - [Stage1InteractivePlayController.cs:L14033-14043](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#hata-2-yerçekimine-aykırı-tuğla-merdiveni-desteksiz-kolonlar-ve-sıfır-serbest-hayalet-önizleme) üzerindeki sabit `+ tangent * (he.x * 0.5f)` çapraz tuğla merdiveni kodu kaldırılır.
   - `UniversalCollisionAndSupportSolver` üst temas yüzdesini (`SupportContactRatio >= 0.55`) ve harç bağını doğrular; desteksiz/havada taşan tuğla **Kırmızı Hayalet** olur veya bırakıldığında `XpbdRigidTimberSolver` altında anında düşer.
   - Kazılı çukur, ankraj bulonu (`SteelAnchorBoltSet`) veya kalıp/dikme desteği olmayan serbest `SteelHBeamColumn`, `RebarCage` veya `TimberFormworkBoard` çimende `StaticAnchored` dikilemez (**Kırmızı Hayalet** veya yan yatar).
3. **Ekol-Duyarlı Rehber HUD (`TryGetNextGuidedBuildStep`):**
   - [Stage1TimberBlueprintPlannerController.cs](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md#hata-4-betonarme-ve-çelik-İskelet-binalarda-yanlış-ahşap-kütük-ev-hud-talimatları) (`L2414-2499`) doğrudan `ModularPlanGraph.School` + `IsSteelFrameVariant` bazında ekole özgü rehber metni üretir (`ReinforcedConcrete`: Kalıp/Donatı/Şişleme-Tokmak/Tuğla Dolgu; `SteelFrame`: Ankraj Pabuç/H-Kolon/Demirci Anahtarıyla X-Çapraz/Trapez Sac; `StoneMasonry`: Taş/Harç/Kemer Kalıbı).

---

## 5. Dokunsal Alet–Şantiye Kaynağı Bağlama (`Hold-Drag-Release`) + 12 Tüm-Oyun QoL / Orta Çağ Yarı-Otomasyonu

### 5.1. Çekirdek Alet–Şantiye Kaynağı Bağlama & `Hold-Drag-Release` UX

1. **Lojistik Kurulumu:** Oyuncu el arabası, `BrickHod` veya `SiteMaterialPile` ile ilgili paleti ve harç/beton teknesini çalıştığı zemine/kata getirir (üst katlarda `Dual-Bucket PulleyCraneKit` veya dış iskele mini-paleti kullanır).
2. **Alet–Kaynak Bağlama (`Site-Link Tether <= 5.5 m`, Aynı Kat `|ΔY| <= 1.6 m`):**
   - Aktif alet (`ToolTrowel`, `ToolHandSaw`/Çekiç, `PouringConcreteBucket`, Sıva Malası) ile yakındaki `MortarSlakingTrough`/`ConcreteMixingTrough` + `StoneBrickPallet`/`TimberStack` üzerine `RMB` ile bağlanılır.
   - Oyuncu `5.5 m` dışına çıkar veya farklı kata geçerse (`|ΔY| > 1.6 m`, aktif vinç halatı veya iskele mini-paleti yoksa) bağ **otomatik kopar** ve HUD uyarır.
3. **Basılı Tut–Sürükle–Bırak (`Hold-Drag-Release`, `0 B GC`):**
   - Geçerli bir başlangıç noktasına nişan alınıp **`RMB Basılı Tutulur`** ve duvar/döşeme/kalıp ekseni boyunca **sürüklenir**.
   - `Graphics.RenderMeshInstanced` (`0 B GC`, ön-ayrılmış `Matrix4x4[128]`) ile `Green / Yellow / Red` canlı şaşırtmalı (*running-bond*) hayalet dizisi çizilir.
   - **`RMB` Bırakıldığında:** Yalnızca `Green/Yellow` yuvalar sıralı animasyon/sesle yerleştirilir, bağlı palet/tekneden gerçek stok düşülür ve **3B palet ile teknenin görsel doluluk mesh'i küçülür**.

| Aktif Alet | Bağlanan Şantiye Kaynağı (`<= 5.5 m`, Aynı Kat) | Basılı Tut–Sürükle–Bırak (`Hold-Drag-Release`) Davranışı |
| :--- | :--- | :--- |
| **`ToolTrowel` (Mala)** | `MortarSlakingTrough` + `StoneBrickPallet` | Şaşırtmalı (`running-bond`) `FiredBrick` veya `AshlarBlock` duvar sırası örme + harç derzi. |
| **Çekiç / `ToolHandSaw`** | `TimberStack` (Kalas / Kalıp / Kiremit) + Cep `WroughtIronNail` | `TimberPlank` döşeme, `RoofTile` çatı sırası veya `TimberFormworkBoard` kalıp panosu çakma. |
| **`PouringConcreteBucket` / Kova** | `ConcreteMixingTrough` (4 Karışım) | Kalıp içi/hendek boyunca sürekli viskoz Bingham beton dökümü (`ParticleSystem` şeridi + yükselen bulamaç). |
| **Sıva Malası / Fırça** | `MortarSlakingTrough` / Mineral Boya (`MaterialId 200..207`) | Duvar yüzeyini sıvalama veya 8 mineral renkle boyama (`Shift+RMB` çoklu yüzey süpürme). |

### 5.2. Tüm Oyunu Kapsayan 12 QoL & Orta Çağ Yarı-Otomasyon Sistemi ([DOK3 §4.3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md#43-çapraz-oyun-qol-ve-orta-çağ-yarı-otomasyon-sistemleri-12-sistem-hold-drag-release-ötesi))

`Hold-Drag-Release` + `ToolChalkLine` (Çırpı İpi açı mıknatıslanması) + `Modular Formwork Clamp` + `Contextual Tool Wheel ([Q]/Orta Tık)` temellerine ek olarak, sihirli ışınlama olmadan tüm oyunu kapsayan **12 fiziksel QoL ve yarı-otomasyon sistemi** eklenir:

1. **Ocak Toplu Taş Yarma (`QuarryFeatherAndWedges`) & Tezgâhta Toplu Yontma:** Ana kaya damarına tığ/kama çakıp tek balyoz darbesiyle `4–8` kaba taş ayırma; `MasonsChiselTable` üzerinde tek seansta seri (`4–8` adet) `AshlarBlock` veya `CrushedGravelAggregate` üretme.
2. **Bıçkı Sehpasında Toplu Kalas & Kama Biçme (`SawhorseRecipes`):** Tek hamlede `1` `LogDebarked`'dan `6` `TimberPlank` / `TimberFormworkBoard` veya `12` `WoodenStake` biçme (*batch milling*).
3. **Yel Değirmeni / Su Çarkı (`WaterwheelAssembly`) Mekanik Aktarımı (`<= 8.0 m` Şaft):** Rüzgâr veya akarsu torkuyla (a) `MechanicalAutoBellows` (`MasonryKiln` `1450 °C` sürdürme), (b) Mekanik Klinker/Taş Kırıcı (`PortlandCementBag` & `CrushedGravelAggregate`) ve (c) `ContinuousPaddleMixer` (pot-life sayacını karıştırıldığı sürece durduran sürekli beton teknesi) sürme. *(Su simülasyonuna `0 diff`, yalnızca salt-okunur debi okunur.)*
4. **El Arabası Hızlı Boşaltma (`Quick-Dump Auto-Sort` `[E]`/`[Shift+E]`) & Fırın Toplu Yükleme/Boşaltma:** Arabadaki karma tuğla/taş/çimento/kalası türlerine göre yakındaki `SiteMaterialPile` yığınlarına tek tuşla otomatik ayırma; fırına tam parti yükleme/boşaltma.
5. **Şantiye Paleti Malzeme Listesi (`Site BOM` `<= 12 m` HUD) & `< %20` Düşük Stok Pingingi:** Aktif `ModularPlanGraph` için kalan tuğla/harç/donatı/çimento sayacını `0-GC` tamponla gösterme ve stoğu `%20` altına inen paleti görsel olarak işaretleme.
6. **Parşömen Plan Kopyalama ve Damgalama (`Blueprint Copy/Stamp`):** Onaylanmış bir `ModularPlanGraph` tasarımını parşömen şablon olarak kaydedip başka bir arsada damgalama (otomatik inşa değil, yalnızca kazık/hayalet ve BOM oluşturma).
7. **Basılı Tut–Sürükle Kalıp Sökümü (`Hold-Drag Formwork Stripping`):** Kür tamamlandığında `WoodenFormworkMallet` veya `[K] Basılı Tut + Sürükle` ile bitişik kalıp sırasını seri sökme; `TimberFormworkBoard` ve kamaları **`%100`**, `WroughtIronNail` çivilerini **`%75–85`** geri kazanma.
8. **Çift Kovalı / Karşı Ağırlıklı Makara Vinç (`Dual-Bucket PulleyCraneKit`, `14.0 m`):** İkiz halat ucuyla bir kova/sepet yukarı çıkarken boş karşı ağırlığın aşağı inmesi (`2×` döngü hızı; tek seferde `2` kova veya `24` tuğla kat çıkışı).
9. **Don-Kür Koruması (`SiteBrazier`, `4.5 m` Isı Alanı):** Soğuk biyomlarda (`<= 0 °C` / `<= -10 °C`) şantiye mangalıyla taze betonun donmasını engelleme ve priz hızını `0.4×`'ten `1.15×`'e çıkarma.
10. **Eller Serbest Kemer Feneri (`BeltedWorkLantern`, `8 m`) & Üçayaklı Şantiye Reflektörü (`TripodSiteFloodlight`, `16 m`):** İki el kova/mala/kalasla doluyken kesintisiz gece çalışması.
11. **NPC İşçi / Co-op İki Kişilik Taşıma Kancası (`HaulerCarryHook`):** `LogDebarked` (`48 kg`), `TimberBeam` (`50 kg`) veya `SteelHBeamColumn` (`140 kg`) taşırken klan NPC'si veya takım arkadaşıyla yükü paylaşarak hız/stamina cezasını `%50` azaltma.
12. **Fırın / Ocak Toplu Yakıt Besleme & Hava Klapesi (*Damper*):** `MasonryKiln` / `GlassPotFurnace`'e tek hamlede `16–32` yakıt besleme ve hava klapesiyle yanma verimini yönetme.

---

## 6. 12 Zincirleme Gerçekçilik Kuralı (*Cascading Realism Rules*)

| Kural | Kural Adı | Kesin Davranış & Tetikleyici | Çözüm / Karşı Önlem |
| :-: | :--- | :--- | :--- |
| **1** | **Acil `[G]` Yük Bırakma & Silaha Geçiş** | Oyuncu omuzda kütük, elde kova veya `BrickHod` taşırken `[G]` tuşuna basınca ağır yük **anında ayak ucuna dünya nesnesi olarak bırakılır** ve aktif kılıca/kalkana geçilir. (Yük yokken `[G]` mevcut `KeyMartialStance` kılıç duruş çarkını açar.) | Çatışmada yük bırakıp savunma alma; kırılgan kargolar fırlatılmaz, kontrollü bırakılır. |
| **2** | **Yağmurda Açık Çimento & Sönmemiş Kireç Bozulması** | `IsWorldPointUnderActiveRain == true` iken açıkta duran `PortlandCementBag` topaklanarak (`-%85` dayanım) taşlaşır; `QuicklimePowder` ekzotermik sönme ısısı üretip heba olur. | Çatı altı, sandık veya **`SiteTarpaulinShed` (Branda Sundurma)** altında `%100` koruma. |
| **3** | **Kova & Tekne `Pot-Life` (`12–18 dk`) + Su Durulama** | `ConcreteMixingTrough` ve dolu kovalardaki yaş karışım `12–18` gerçek dakika içinde sertleşir (`ContinuousPaddleMixer` çalışırken sayaç durur). Donmuş kova döküm yapamaz. | Döküm sonrası **`ToolFluidBucket (Su)`** ile kovayı durulama; donmuş kova çekiç + `ToolMasonChisel` ile kırılarak geri kazanılır. |
| **4** | **Hidrostatik Kalıp Patlaması (*Blowout*)** | Yanal hidrostatik basınç ($P_{\text{lat}} = \rho g h$) `h > 1.20 m` aşımında yeterli dikme (`TimberWedgeShoringProp`/`IronScrewJackProp`) ve kuşak yoksa kalıp kelepçelerini patlatır; yaş beton `ViscousConcreteSlurrySystem` ile zemine boşalır. | Dikme/kuşak desteği (Yeşil hayalet) takmak + `0.60–0.80 m` katmanlar (*lift*) halinde döküp şişlemek. |
| **5** | **Kazıdan Doğan Şantiye Hafriyat Yığını (`SiteSpoilPile`)** | `ToolShovel` ile açılan temel çukuru/hendeği toprağı doğrudan yok etmek veya cebi taşırmak yerine şantiye kenarında fiziksel `SiteSpoilPile` yığını üretir. | Pabuç/kolon sonrası **geri dolgu (*backfill*)** veya `AdobeBrick`/`FiredBrick` kili için yerel kaynak olarak kullanım. |
| **6** | **Kırılgan Cam / Kiremit / Pota Saman Kasası (`StrawShippingCrate`)** | `GlassPane (77)`, `RoofTile (75)`, `ClayCruciblePot (45)` ve `ClayTuyerePipe (43)` korumasız taşınıp `> 2.5 m` düşüldüğünde veya sert darbede `%40–100` kırılır. | **`StrawShippingCrate`** içinde el arabası/vinçle taşındığında kırılma riski **`%0`**. |
| **7** | **2.–4. Kat İskele Mini-Paletleri (`Scaffolding Mini-Pallets`)** | `Site-Link Tether <= 5.5 m` yalnızca aynı katta (`|ΔY| <= 1.6 m`) çalışır; üst katta zemin paletinden havadan çekim yasaktır. | `ModularScaffoldingKit` her platformda **`16–24` tuğla + `2` kova harç** alan dış mini-palet yuvası sunar; vinç/`BrickHod` ile beslenir. |
| **8** | **`[F4]` Yaratıcı Mod (`IsCreativeMode`) Tam Bypass** | `[F4]` açıkken ağırlık bantları, `35 kg` çanta limiti, Katman 3 cep reddi, `pot-life`, yağmur bozulması, kalıp patlaması ve kalori/su maliyeti devreden çıkar. | Survival modunda tam gerçekçilik; Creative modda sınırsız mimari deneme hızı. |
| **9** | **Ağır İşçiliğin Yüksek Kalori & Hidrasyon Maliyeti** | Bant `2/3/4` yük taşıma, kazı, `IronTampingRod` şişleme, `HandQuernStone` çevirme ve bıçkı çekme `HungerKcal` ve `ThirstHydration` tüketimini **`1.8×–3.0×`** artırır; susuzluk `< %20` ise stamina yenilenmesi yarılanır. | Şantiye su fıçısı, yemek lojistiği ve el arabası / mekanik değirmen kullanımı teşvik edilir. |
| **10** | **Kalıcı Kap & Kova Yeniden Kullanılabilirliği** | Dökülen her `FreshConcreteBucket`, `MortarBucket`, `RammedEarthMixBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket` yok olmaz; boş/kirli `ToolFluidBucket` olarak döner. | Su ile durulanıp tekneden yeniden doldurulur (`0` kova kaybı). |
| **11** | **Erken Yükleme Sehimi (*Early-Load Creep*) & Soğuk Don Hasarı** | `Cure01 < 0.85` iken üst kat yüklemek veya dikmeyi erken çekmek sehim ve `XpbdRigidTimberSolver` kırılmasına yol açar; `<= -10 °C` altında korumasız C25/30 beton `%40` dayanım kaybeder. | Sarı/Kırmızı kür uyarısı + `SiteBrazier` veya `HydraulicResonanceConcreteBucket` kullanımı. |
| **12** | **Dik Merdivende Üç-Nokta Teması & Çift-El Yükü Yasağı** | İki elde kova, kucakta kesme taş veya omuzda kütük varken (veya Bant 4 `> 60 kg` yükte) dik `SimpleWoodenLadder` / `ArchitectLadderVolume` tırmanışı kilitlenir. | Üst kata çıkmak için sırt/omuz askılı **`BrickHod`**, **`Dual-Bucket PulleyCraneKit`** veya **korkuluklu kat merdiveni** kullanılır. |

---

## 7. Doğrulanabilir Kabul Kriterleri (`AK-01 .. AK-40`)

| Kod | Kabul Kriteri (Ölçülebilir & Test Edilebilir) |
| :---: | :--- |
| **AK-01** | `Hotbar[9]` ve `Backpack[24]` içindeki tüm öğelerin gerçek `MassKg` toplamı `TotalCarriedMassKg` hesabına dahil edilir (`0 kg` bug'ı kalmaz). |
| **AK-02** | `InventoryItemKind` **`1..118` arasındaki tüm 118 mevcut eşyanın tamamı** ve yeni eşyalar için `ModRegistry` + `CarryTier` + `MaxStackSize` tanımları eksiksiz işlenir; tekil hiçbir ID atlanmaz. |
| **AK-03** | Katman 3 öğeleri (`LogDebarked`, `TimberBeam`, `GroovedTimberPost`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SteelRebarBundle`, `WoodenArchCentering`, `SlidingEarthFormwork`, `TimberWedgeShoringProp`, `IronScrewJackProp`, `ModularScaffoldingKit`, `PulleyCraneKit`, `TimberFormworkBoard`, `AshlarBlock`, `PortlandCementBag`, `QuicklimePowder`, `SimpleWoodenLadder`) sırt çantasına ve kemer yuvasına **kesinlikle alınamaz** (`Pocket/Backpack Max = 0`). |
| **AK-04** | Dolu tüm harç/beton kovalarının istif sınırı **`1`** olarak kilitlenir; boşaldığında kalıcı `ToolFluidBucket` iade edilir (`AK` Kap Döngüsü). |
| **AK-05** | Sırt çantası sert kütle tavanı (`35.0 kg`) aşıldığında eşya ekleme reddedilir ve el arabası/palet uyarısı gösterilir. |
| **AK-06** | 4 ağırlık bandı (**`< 25 kg` Free / `25–45 kg` Slow / `45–60 kg` Heavy / `> 60 kg` Exhausting**) hareket hızını (`1.0 / 0.85 / 0.62 / 0.35`), zıplamayı, sprint'i (`> 45 kg` kilitli), merdiven erişimini ve stamina/kalori/su tüketimini deterministik uygular. |
| **AK-07** | `[F4]` `IsCreativeMode` açıkken tüm ağırlık bantları, `35 kg` çanta sınırı, Katman 3 cep reddi, `pot-life`, yağmur bozulması ve kalori/su cezaları bypass edilir. |
| **AK-08** | HUD üzerinde `TotalCarriedMassKg`, bant rengi (Beyaz/Sarı/Turuncu/Kırmızı) ve `[G]` acil bırakma / taşma uyarısı canlı görünür. |
| **AK-09** | `[C]` Madde Kristali yalnızca ham arazi/maden maddelerini (`LooseDirtClod`, `ClayLump`, `SandPile`, `CrushedGravelAggregate`, `RoughStoneChunk`, `LimestoneChunk`, `OreChunk`) kabul eder; işlenmiş yapısal ürünleri **reddeder**. |
| **AK-10** | `ToolConcreteVibrator`, `PlywoodSheathingPanel`, `TelescopicShoringProp` ve `ToolTorqueWrench` tamamen kaldırılır; yerlerine `IronTampingRod`, `WoodenFormworkMallet`, `ResonanceCompactionStaff`, `TimberFormworkBoard`, `TimberWedgeShoringProp`, `IronScrewJackProp` ve `BlacksmithBoxSpannerAndDriftPin` eklenir. |
| **AK-11** | `PlaceableStoneKiln`, `StairKit`, `FireplaceChimneyKit` sihirli tek-tık cep spawn'ı kaldırılır; yerinde çok adımlı örme/montaj akışı çalışır. |
| **AK-12** | `LimestoneChunk (900 °C) -> QuicklimePowder -> SlakedLimePaste / CementClinkerNodule (1450 °C) -> HandQuernStone / Windmill / Waterwheel -> PortlandCementBag` zinciri ve `CrushedGravelAggregate` + `PozzolanaVolcanicAsh` üretimi çalışır. |
| **AK-13** | 4 beton karışımı (`GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `FreshConcreteBucket [C25/30]`, `HydraulicResonanceConcreteBucket [C40+]`) ayrı `ConcreteMixKind`, reçete ve dayanım özellikleriyle ayrışır. |
| **AK-14** | `Roma/Horasan` betonu su altında `%100` priz alır; `Hidrolik/Rezonans` betonu `-10 °C` soğuk biyomda donmaz (normal beton `-10 °C` altında korumasızsa `%40` dayanım kaybeder). |
| **AK-15** | `FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs` ve `ChunkFluidActivityMask.cs` dosyalarında **`git diff` = `0 satır`** olur; Su/Lav/Obsidyen testleri `%100 PASS` kalır. |
| **AK-16** | Kalıp içine dökülen viskoz beton `0.20 m` alt-voksel `ViscousConcreteSlurrySystem` Bingham çözücüsünde akarak köşeleri doldurur ve `ParticleSystem` akış şeridi ile görselleşir. |
| **AK-17** | Kalıpsız/hendeksiz çimen üzerine dökümde, erken kalıp sökümünde veya `h > 1.20 m` dikmesiz hidrostatik kalıp patlamasında (`Blowout`) havada/yerde katı dikdörtgen kutu **ASLA** oluşmaz; Bingham slump konisi `Slump Puddle` olarak yayılır. |
| **AK-18** | `IronTampingRod`, `WoodenFormworkMallet` ve `ResonanceCompactionStaff` sıkıştırma uyguladıkça `AirVoidFraction` azalır ve final kür dayanımı artar. |
| **AK-19** | Serbest dünyadaki tüm yerleştirilebilir inşaat öğeleri (`FiredBrick`, `AshlarBlock`, 4 beton kovası, harç, kalıp, donatı, dikme, H-kolon, branda, saman kasası) **Yeşil/Sarı/Kırmızı** canlı 3B hayalet önizleme gösterir. |
| **AK-20** | Harçsız veya `SupportContactRatio < 0.55` alt desteksiz tuğla/kesme taş havada çapraz merdiven oluşturmaz (Kırmızı hayalet engeller veya `XpbdRigidTimberSolver` ile düşer). |
| **AK-21** | Temel çukuru/ankrajı/kalıbı olmayan serbest kolon (`SteelHBeamColumn`), donatı kafesi (`RebarCage`) veya kalıp panosu çimende `StaticAnchored` dikilemez. |
| **AK-22** | `[F2]` Aşama 1 tüm 5 ekolde cebi tonlarca malzemeyle doldurmaz; malzemeleri şantiye paletlerine, arabalara, tekneye ve sandıklara koyar. |
| **AK-23** | `[F2]` Aşama 3'te `ReinforcedConcrete`, `SteelFrame` ve `StoneMasonry` dahil hiçbir ekolde 2. kat veya çatı terası `RebarCage` / `ConcreteColumn` / `MasonryPier` havada asılı doğmaz (`StoryIndex == 0` zorunlu). |
| **AK-24** | `[F2]` Aşama `1..10` geçişleri tüm 5 ekolün 10 adımlı tablosuyla (`§4.1–§4.2`) `%100` örtüşür. |
| **AK-25** | Betonarme, Çelik ve Taş yapılarda rehber HUD asla *"Duvar Kütüğü / Balta ile zıvana aç"* yazmaz; ekole özgü kalıp/donatı/beton/ankraj/çapraz/tuğla talimatı gösterir. |
| **AK-26** | `ToolTrowel` ile `MortarSlakingTrough` + `StoneBrickPallet` sağ tıkla bağlanır; `> 5.5 m` uzaklaşıldığında veya vinç/iskele mini-paleti olmadan farklı kata (`|ΔY| > 1.6 m`) çıkıldığında bağ otomatik kopar. |
| **AK-27** | Bağlı haldeyken `RMB Hold-Drag-Release` `Graphics.RenderMeshInstanced` ile `0 B GC` şaşırtmalı hayalet sırası çizer; bırakıldığında stok düşüp 3B palet/tekne görseli küçülür. |
| **AK-28** | Çekiç+Kalas/Kiremit/Kalıp, Kova+Beton Teknesi ve Sıva Malası+Boya için aynı Şantiye-Bağlı Sürükle-Bırak deseni çalışır. |
| **AK-29** | `BrickHod` omuz teknesine `12` tuğla / `3` kesme taş / `2` kova harç yüklenebilir; `LogAndSteelCart` ile 3 H-kolon/kütük taşınır ve el arabası kütleye duyarlı eğim/hız tepkisi verir. |
| **AK-30** | **12 QoL Sistemi — Mekanik & Taş/Ahşap:** `QuarryFeatherAndWedges` ocak toplu yarma, `MasonsChiselTable` seri yontma, `SawhorseRecipes` toplu kalas/kama biçme, `Hold-Drag` kalıp sökümü (`%100` tahta, `%75–85` çivi iadesi) ve fırın toplu yakıt besleme çalışır. |
| **AK-31** | **12 QoL Sistemi — Güç, Lojistik & Aydınlatma:** Yel/Su Çarkı (`WaterwheelAssembly`) şaftıyla `MechanicalAutoBellows` + kırıcı + `ContinuousPaddleMixer`; el arabası `[E]` `Quick-Dump Auto-Sort`; `Site BOM` `< 12 m` HUD + `< %20` pinging; parşömen plan damgalama; çift kovalı `PulleyCraneKit`; `SiteBrazier`; `BeltedWorkLantern` / `TripodSiteFloodlight` ve 2 kişilik `HaulerCarryHook` çalışır. |
| **AK-32** | **Kural 1 (`[G]` Acil Yük Bırakma):** Yük taşırken `[G]` anında yükü ayak ucuna bırakıp kılıca geçer; yüksüzken `KeyMartialStance` çarkını açar. |
| **AK-33** | **Kural 2 & 3 (Yağmur & `Pot-Life`):** Yağmurda açık çimento/kireç bozulur (`SiteTarpaulinShed` altında `%100` korunur); kova/teknede `12–18 dk` `pot-life` işler ve su ile durulama / keskiyle kova kurtarma çalışır. |
| **AK-34** | **Kural 5, 6 & 7 (`SpoilPile`, Saman Kasası, İskele Paleti):** Kazılan toprak `SiteSpoilPile` oluşturur; korumasız cam/kiremit/seramik düşmede kırılır (`StrawShippingCrate` içinde `%0`); `ModularScaffoldingKit` mini-paleti üst katta `5.5 m` bağı sağlar. |
| **AK-35** | **Kural 9, 11 & 12 (Metabolizma, Erken Yük & Merdiven):** Ağır iş `1.8×–3.0×` kalori/su harcar; `Cure < 0.85` yüklemesi erken sehim uyarısı/kırılması verir; çift-el kova/omuz kütükle dik merdiven tırmanışı engellenir (`BrickHod`/vinç/basamak merdiveni yönlendirilir). |
| **AK-36** | **Headless Blender 4.2 `.glb` Üretimi:** Tüm yeni katı alet, taşıyıcı, branda, saman kasası, fener, mangal ve mekanik istasyon `.glb` varlıkları `asset_validator.py` (%100) + 4 açılı `512×512` PNG onayından geçer. |
| **AK-37** | **Save/Load v4 Geriye Uyumluluk:** `BinaryFormatVersion = 4` kayıtları hem `v3` kayıtlarını kayıpsız okur hem de 4 beton karışımı, `ViscousConcreteSlurrySystem` birikintileri, `SiteMaterialPile`/`SiteSpoilPile` ve `Pot-Life` durumunu saklar. |
| **AK-38** | **Performans & Bellek Bütçeleri:** Texture2D VRAM `< 16.0 MB` (`+0.0 MB` yeni doku), Oyun RAM `< 2.500 MB`, Steady-state GC Alloc `0 B/kare`, canlı FPS `>= 100`. |
| **AK-39** | **Derleme & Regresyon:** `.NET 10 Release` (`TreatWarningsAsErrors=true`) tüm mevcut + yeni sözleşme testleri `%100 PASS`, Unity 6 `recompile` `0 Error / 0 Warning`. |
| **AK-40** | **Canlı PlayMode Kalite Kapısı:** `PT-R1..PT-R12` canlı oyun doğrulamaları konsol `0` hata/uyarı ile geçer ve `scripts/quality-gate.ps1` onaylanır. |
