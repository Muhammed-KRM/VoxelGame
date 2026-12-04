# DOK1 — Hedef ve Gereksinim Dokümanı: Modlanabilir Çekirdek Mimari ("Resmi İçerik == İlk Mod")

> **Üst Navigasyon (4'lü Geliştirme Dokümanı Seti):**
> - **DOK1 (Aktif):** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md) — Vizyon, Değişmez Çekirdek Kuralları (`INV-01..06`), `11` Evrensel Ürün Kartı Şeması (`Crafting` & `[B]/[N]` Plan dahil) ve `[F8]` Stüdyo
> - **DOK2:** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) — Mevcut Dağınık Enum/Switch Envanteri, Bloomery Topoloji Açığı, `[B]/[N]` Plan Kısıtları ve Fizik/Kayıt Bypass Analizi
> - **DOK3:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) — Endüstri Araştırması (Vintage Story, Minecraft DataPack, Factorio, Luanti/Minetest, Garry's Mod)
> - **DOK4:** [`DOK4_ADIM_ADIM_GELISTIRME_PLANI.md`](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) — Faz M1..M7 Uygulama Planı, Veri Yapıları ve Doğrulama Matrisi
> - **Kardeş Çekirdek Dokümanı:** [`Evrensel Fizik DOK1`](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md) — Evrensel Rijit Fizik, `3D SAT` Çakışma Engeli ve Çoklu Sabitleme Sözleşmesi

---

## 1. Vizyon ve Temel Mimari İlke: "Resmi İçerik == İlk Mod" (`Vanilla is the First Mod`)

Stratocraft'ın mevcut kod tabanında yeni bir eşya, blok, bağlantı elemanı, çok bloklu istasyon, canlı veya dünya olayı eklemek; envanterden mesh fabrikasına, el animasyonundan binary kayıt dosyasına kadar birbirine sıkı bağlı ~8 farklı C# dosyasındaki `enum` ve `switch` dallarına elle dokunmayı gerektirmektedir. Bu yapı hem resmi geliştirmeyi yavaşlatmakta hem de modlanabilirliği imkânsız hale getirmektedir.

Bu mimari dönüşümün temel ilkesi şudur:

> **Resmi (`vanilla`) içerik, oyun motorunun içine gömülü ayrıcalıklı bir "özel kod" değil; `stratocraft:` ad alanı altında `PhysicalProductCard` ("E-Ticaret Ürün Kartı") sözleşmesiyle kayıt olan İLK RESMİ MODDUR.**

Bu ilke şu 3 kesin sonucu doğurur:
1. **Tek Zorunlu Kayıt Kapısı (`Single Registration Gate`):** Oyundaki her eşya, yapı taşı, çivi/harç, çok bloklu fırın/portal, yaratık/binek, alan/durum efekti, tarif, maden, bitki, IK pozu ve afet **yalnızca ve zorunlu olarak** ilgili `PhysicalProductCard` sözleşmesini doldurarak `ContentRegistry` sistemine kayıt olur. Hiçbir resmi eşya veya mod eşyası çarpışma (`3D SAT`), kütle/kütle merkezi (`CoM`), malzeme kaplama (`Color32` LUT) veya ağ/kayıt serileştirme katmanını atlayamaz.
2. **Sıfır Fizik Muafiyeti (Modcular İçin Güvenli Özgürlük):** Mod geliştirici isterse yerçekimini tersine çeviren bir taş (`GravityScale = -1.0`), ister havada asılı duran büyülü küre (`GravityScale = 0.0`), ister yağmurda şişip ağırlaşan sünger/toprak (`Porosity01 = 0.85`), ister özel `OnPhysicsTick` / `OnImpact` Lua/betik kancası tanımlayabilir. Ancak `IsSolid = true` olan hiçbir katı cisim başka bir katı cismin veya duvarın içinden geçemez (`INV-01`).
3. **Veri Odaklı Otomatik Türetim:** Bir ürün kartı sisteme yüklendiği anda envanter ikonu/3B modeli, elde tutuş soketi, bele/sırta asılma konumu, fiziksel `Compound OBB / Capsule` çarpıştırıcısı, yapısal bağ dayanımı, zanaat tarifi ve `[F6]`/`[F9]` kalıcılık kimliği **sıfır ek C# koduyla** otomatik bağlanır.

---

## 2. Değiştirilemez Çekirdek İnvariantlar (`INV-01 .. INV-06`)

Mod geliştiriciler veya resmi içerik paketleri ürün kartlarındaki fiziksel parametreleri (kütle, sürtünme, esneklik, yerçekimi çarpanı, yanıcılık vb.) özgürce değiştirebilir; ancak aşağıdaki **6 Çekirdek İnvariant** motor tarafından zorlanır ve **hiçbir kart veya betik tarafından ezilemez (`Non-Overridable`)**:

| Kod | İnvariant Adı | Zorlanan Teknik Kural | İhlal Durumunda Motor Tepkisi |
| :--- | :--- | :--- | :--- |
| **`INV-01`** | **`IsSolid` 3D SAT Sıfır İç-İçe Geçme Garantisi** | `IsSolid = true` olan her dinamik veya ankrajlı varlık; yerleşim, sürükleme, düşme ve birleştirme sırasında diğer tüm katı bloklar, kereste/yapı parçaları ve mobilyalarla tam `3D SAT` (`Separating Axis Theorem`) ve bileşik OBB/Silindir/Kapsül testi geçirir. | İç-içe geçme tespit edilirse yerleşim engellenir (kırmızı hayalet önizleme) veya `XPBD` temas çözücüsü Penetration Depth'i sıfırlar. "Havada/duvar içinde hayalet obje" kesinlikle üretilmez. |
| **`INV-02`** | **`0 B/kare` Kararlı Durum GC & Deterministik Betik Kotası** | Kararlı durum (`steady-state`) oyun döngüsünde sıfır yönetilen bellek tahsisi (`0 B/frame GC Alloc`). Mod betikleri (`Lua` / sandboxed bytecode) parça başına deterministik **talimat kotası (`<= 2,000 instruction/tick`)** ve **sabit bellek havuzu (`<= 256 KB/mod`)** içinde çalışır. | Kotayı aşan mod betiği anında askıya alınır (`ScriptQuotaExceeded`), telemetry'ye loglanır ve kare hızını (`Frame Time`) donduramaz. |
| **`INV-03`** | **`< 16.0 MB` Toplam Doku VRAM & UV-Free `COLOR_0` Zorunluluğu** | Dışarıdan içe aktarılan `.glb` modları dahil tüm 3B modellerde ham 2K/4K PBR diffuse/normal haritaları yasaktır. Tüm geometri `UV-Free` vertex rengi (`COLOR_0` `Color32` -> `StratocraftUberShader` Material LUT indisi) olarak bake edilir; toplam doku VRAM bütçesi `< 16.0 MB` sınırında kalır. | `[F8]` Stüdyo veya mod yükleyici içe aktarılan `.glb` içindeki dokuları otomatik olarak vertex-renk/LUT formatına örnekler (`QuantizeToMaterialLut`) veya bütçe aşılırsa modu reddeder. |
| **`INV-04`** | **`namespace:id` -> Deterministik `uint32` Handle & Tombstone Kayıt Güvenliği** | Her kart `namespace:id` (ör. `stratocraft:oak_plank`, `alchemy_mod:floating_orb`) kimliği taşır. Dünya açılışında ve `[F6]`/`[F9]` ikili kayıtlarında (`RegionFileStore` + sidecar) **Kayıt Manifest Tablosu (`SaveManifest`)** yazılır; çalışma zamanında sabit `uint32 RuntimeHandle` atanır. Eski ham `byte` enum indeksi asla doğrudan kalıcı yazılmaz. | Bir mod kaldırıldığında veya yükleme sırası değiştiğinde dünya kaydı bozulmaz: Eksik kalan `namespace:id` kayıtları deterministik **`Tombstone / Fallback Placeholder`** (`0x00FF00FF` güvenli katı kütle veya hayalet mühür) ile korunur; mod geri yüklenince eski kimliğiyle aynen geri döner. |
| **`INV-05`** | **Listen-Server Co-op Manifest El Sıkışması (`Handshake`)** | Çok oyunculu oturum açıldığında Host tüm istemcilere yüklü modların `namespace:id + SemVer + ContentHash (XXH64)` manifest listesini yollar. | İstemcide eksik veya farklı sürüm/hash tespit edilirse bağlanma öncesi net eksik mod raporu verilir ve senkronizasyon dışı (`desync`) bağlantı reddedilir. |
| **`INV-06`** | **Host / Sunucu Yetkili Fizik Doğrulaması (`Server-Authoritative`)** | İstemciler yalnızca niyet (`PlacementIntent`, `SwingIntent`, `FastenIntent`) gönderir. Tüm `3D SAT` geçerliliği, `XPBD` düşme/devrilme, yapısal bağ kopması ve hasar hesabı Host/Sunucu otoritesinde yürütülür. | İstemci taraflı hile veya hayalet yerleşim paketleri Host doğrulamasından geçemez ve geri sarılır (`Reconcile`). |

---

## 3. Mod Geliştiricinin Değiştirebileceği Fizik & Simülasyon Anahtarları

`PhysicalProductCard` içindeki aşağıdaki fizik ve termal/kimyasal alanlar mod geliştirici tarafından serbestçe ayarlanabilir. Bu sayede motor kodu değiştirilmeden antigravite taşları, süngerimsi topraklar veya patlayıcı kristaller üretilebilir:

| Parametre Grubu | Alan Adı | Tip & Aralık | Varsayılan | Örnek Mod Senaryosu |
| :--- | :--- | :--- | :--- | :--- |
| **Kütleçekimi** | `GravityScale` | `float` (`-4.0 .. +4.0`) | `+1.0` | `-1.0`: Yukarı doğru düşen **Antigravite Taşı** (`sky_stone`); `0.0`: Bırakıldığı yerde süzülen **Işık Küresi**. |
| **Denge & Devrilme** | `ObeysCenterOfMassTipping` | `bool` | `true` | `true` ise kütle merkezi (`CenterOfMassLocal`) destek poligonu dışına çıktığında devrilir; `false` sadece büyülü dikilitaşlarda kullanılır. |
| **Eğim Kayması** | `ObeysSlopeSliding` | `bool` | `true` | Eğik çatıya/yamaç kayasına konulduğunda sürtünme açısı aşılırsa (`tan(θ) > StaticFrictionMu`) aşağı kayar. |
| **Temas Fiziği** | `StaticFrictionMu` / `DynamicFrictionMu` / `Restitution` | `float` (`0.0 .. 2.5`, `0.0 .. 0.98`) | `0.62 / 0.50 / 0.08` | Buz bloğu (`μ_s = 0.04`), kauçuk top (`Restitution = 0.85`), ağır taş (`μ_s = 0.85`). |
| **Gözenek & Nem** | `Porosity01` & `WaterAbsorptionRate` | `float` (`0.0 .. 1.0`) | `0.0 / 0.0` | Sünger veya kuru toprak blokları suya temas ettiğinde veya yağmur altında su emer, anlık kütlesi (`MassKg * (1 + WaterMassRatio)`) artar ve renk koyulaşır; güneşte/ocakta kurur. |
| **Termal & Yanma** | `Flammability`, `IgnitionTempC`, `MeltingPointC`, `ThermalConductivity` | `float` | Malzemeye göre | Saz (`Flammability=0.95`, `240°C`), Demir (`MeltingPointC=1538°C`), buz (`MeltingPointC=0°C` -> suya dönüşür). |
| **Betik Kancaları** | `OnPhysicsTick`, `OnImpact`, `OnInteract` | `ScriptHookRef?` | `null` | Darbe anında elektrik arkı saçan fırtına taşı (`OnImpact`), dokunulduğunda pusula gibi kuzeye dönen taş (`OnPhysicsTick`, `INV-02` kotası dahilinde). |

---

## 4. `11` Evrensel Ürün Kartı Şeması (`Kart 01 .. Kart 11`)

Her varlık bir **`CardHeader`** ortak başlığıyla başlar:
- `Id`: `"namespace:unique_id"` (ASCII küçük harf + alt çizgi, ör. `"stratocraft:pine_plank_220"`)
- `CardKind`: `ProductCardKind` (`0..10`)
- `Version`: `SemVer` (`Major.Minor.Patch`)
- `DisplayNameKey` & `DescriptionKey`: Çok dilli yerelleştirme anahtarı
- `Tags`: Arama ve tarif eşleştirme etiketleri (ör. `["wood", "plank", "flammable", "fastenable_nail"]`)
- `CoreFlags`: `IsSolid`, `IsPlaceableInWorld`, `IsPickupable`, `IsBurnable`

### Kart 01 — `ItemAndBlockCard` (Eşya, Alet, Silah ve Yapı Bloğu)
Oyuncunun elinde tuttuğu, yere bıraktığı, çantaya koyduğu veya dünyaya yerleştirdiği her fiziksel nesnenin tekil tanımıdır.

| Alan Grubu | Zorunlu Alanlar & Tipi | Fizik / Oyun İçi Anlamı |
| :--- | :--- | :--- |
| **Geometri & Görsel** | `GeometrySource` (`ProceduralPrimitives` \| `GlbRef`), `NaturalBoundsMeters` (`Vector3`), `MaterialLutPrimary` (`string`), `Color32Tint` (`uint`), `ShapeDnaSupportsKnap` (`bool`) | Yerde, elde, `[I]` kumaş çantada ve dünyada aynı geometri + `COLOR_0` kaplama; ek `0` VRAM. |
| **Bileşik Çarpıştırıcı** | `Colliders[]` (`BoxObb` \| `Cylinder` \| `Capsule` \| `Sphere` yerel offset/rotasyon/boyut dizisi) | `INV-01` `3D SAT` ve `XPBD` için gerçek çok-parçalı çarpışma gövdesi (ör. kazma için sap + kafa iki OBB). |
| **Kütle & Denge** | `MassKg` (`> 0`), `CenterOfMassLocal`, `MomentOfInertiaScale`, `GravityScale`, `ObeysCenterOfMassTipping`, `ObeysSlopeSliding`, `StaticFrictionMu`, `DynamicFrictionMu`, `Restitution` | Ağırlık merkezi dışarı taşarsa devrilme, eğimde kayma, antigravite veya zıplama davranışı. |
| **Soketler (Sockets)** | `RightHandGripOffset/Rot`, `LeftHandGripOffset/Rot`, `HolsterSlot` (`WaistLeft` \| `WaistRight` \| `Back` \| `Shoulder` \| `None`), `AttachPorts[]` (ek parça yuvaları) | Tek tip el tutuşu, bele/sırta asma ve parça birleştirme noktaları (ör. kazma başı -> sap soketi). |
| **Dövüş & Savurma** | `IsSwingable` (`bool`), `ForteZone01`, `FoibleZone01`, `TipPointLocal`, `GuardPointLocal`, `Sharpness`, `BluntForce`, `StaminaCostPerSwing` | 240 Hz yönlü dövüş (`Forte/Foible`) ve kesme/kırma darbeleri; sıradan bir kalas bile `IsSwingable = true` ile küt darbe silahı olabilir. |
| **Gözenek, Termal & Voksel** | `Porosity01`, `WaterAbsorptionRate`, `Flammability`, `MeltingPointC`, `ConvertsToVoxelMaterialId` (`string?`), `PlacementMode` (`RigidEntity` \| `VoxelGrid` \| `Both`) | Yağmurda ıslanma/ağırlaşma, ocakta ergime ve dünyaya katı blok veya serbest rijit parça olarak yerleşim. |
| **Plan & Yapı Merkezi (`[B]`/`[N]`)** | `IsBuildableInBlueprint` (`bool`), `BlueprintTargetTab` (`None` \| `PlanTab1` \| `SiteTab2` \| `InteriorTab3`), `BlueprintDrawMode` (`Point` \| `LineChain` \| `RectArea`), `FulfillsPlanSlotRoles[]` (`string[]`, ör. `"wall_segment"`, `"roof_sheathing"`, `"pillar"`) | Eşya yapı elemanıysa otomatik olarak `[B]` menüsüne ve `[N]` sanal çizim araçlarına eklenir; hangi plan yuvasına konulup sabitlendiğinde o planı tamamlayacağını belirler. |

### Kart 02 — `FastenerAndJoineryCard` (Bağlantı Elemanı & Marangozluk Birleşimi)
İki fiziksel parçayı (`PieceA`, `PieceB`) birbirine bağlayan her türlü çivi, tahta kavela, ip/lif sargısı, harç, balta zıvana/oluk oyuğu veya cıvatanın kartıdır.

| Alan Grubu | Zorunlu Alanlar | İşlev & Fizik Etkisi |
| :--- | :--- | :--- |
| **Kimlik & Tür** | `JoineryKind` (`PinDowel`, `Nail`, `RopeLashing`, `MortarBond`, `NotchGroove`, `BoltClamp`), `ConsumedItemId` (`string?`) | Hangi bağ tipinin oluştuğu ve envanterden hangi eşyanın tüketildiği (ör. `stratocraft:wooden_dowel_peg` veya `0` = yalnızca balta oyuğu). |
| **Uyumlu Yüzeyler** | `CompatibleTagPairs[]` (`TagA` <-> `TagB`, ör. `"wood" <-> "wood"`, `"stone" <-> "stone"`) | Tahta çivinin taşa çakılmasını engeller; harç taş/tuğla çiftinde çalışır. |
| **Gerekli Alet & Aşama** | `RequiredToolTag` (`"hammer"`, `"axe"`, `"trowel"`, `"hand"`), `RequiredWorkStrikes` (`int`), `VisualJointMeshId` (`string`) | Bağlantıyı tamamlamak için gereken el aleti, vuruş/düğüm sayısı ve eklem yerinde beliren gerçek 3B çivi/ip/harç modeli. |
| **Mekanik Dayanım** | `MaxShearForceN`, `MaxTensileForceN`, `MaxTorsionTorqueNm`, `BendingStiffness01`, `PlasticYieldRatio01` | `XPBD` / `ReducedAEM` çözücüsünün kopma, esneme ve kalıcı yamulma (`PlasticTilt`) sınırları. |
| **Söküm & Kurtarma** | `IsRemovable` (`bool`), `RemovalToolTag`, `SalvageOutputItems[]`, `LeavesDamageScar` | Keser/levye ile söküldüğünde malzemenin geri kazanılıp kazanılmayacağı ve ahşapta delik/hasar izi kalıp kalmayacağı. |

### Kart 03 — `TopologicalStructureCard` (Ölçek Bağımsız Topolojik Çok Bloklu Yapı)
Sabit koordinat veya XY projeksiyonu yerine **3B topolojik graf + kapalı kabuk + boş iç hacim (`Cavity`) + port kuralları** ile çalışan her ölçekteki fırın, ocak, portal, yel değirmeni, sarnıç veya ev odası tanımıdır (Minecraft Nether Portal / Vintage Story Çelik Fırını modeli).

| Alan Grubu | Zorunlu Alanlar | Teknik Kural |
| :--- | :--- | :--- |
| **Kabuk & Malzeme** | `ShellAllowedTags[]`, `MinShellThicknessM`, `MinThermalInsulation01`, `AllowArbitraryScale` (`bool`) | Duvarı oluşturan parçaların etiket ve minimum termal/mekanik kalınlık şartı. |
| **İç Boşluk (`Cavity`)** | `RequireEnclosedCavity` (`bool`), `MinCavityVolumeM3`, `MaxCavityVolumeM3`, `MaxAllowedLeakRatio01`, `MinHeightSpanM` | **3D Flood-Fill / Kapalı Hacim Çözücüsü:** Düz çimen üstüne serpilmiş taşlar bu testi ASLA geçemez! Gerçek bir `Y` yüksekliği ve duvarlarla çevrili bir iç oda/hazne olmak zorundadır. |
| **Zorunlu & Opsiyonel Portlar** | `Ports[]` (`PortRole`: `ExhaustChimney` / `AirIntakeTuyere` / `FuelHatch` / `PowerShaft`, `RequiredFace`: `Top` \| `BottomSide` \| `Front`, `MinCrossSectionM2`) | Örneğin Bloomery veya Şömine için altta hava giriş portu (`Tuyere`), üstte baca çıkış portu (`ExhaustChimney`). |
| **Hacimsel Ölçekleme** | `CapacityPerM3`, `MaxTemperatureFormula`, `FuelBurnRateFormula`, `EfficiencyBonusBySeal01` | Küçük bir fırın `1` cevher eritirken, kurallara uygun örülen `3x` büyük bir fırın otomatik olarak daha fazla kapasite ve daha yüksek tepe sıcaklığı kazanır. |

### Kart 04 — `CreatureAndMountCard` (Canlı, Binek & NPC Kartı)
Hem 21 resmi canlının + 13 boss'un hem de modcuların ekleyeceği yeni yaratık, binek ve köylü/NPC tiplerinin tamamını kapsar.

| Alan Grubu | Zorunlu Alanlar | Simülasyon Karşılığı |
| :--- | :--- | :--- |
| **İskelet & Hareket** | `SkeletonArchetype` (`Biped` \| `Quadruped` \| `Hexapod` \| `Winged` \| `Aquatic` \| `Burrower`), `BodyScaleM`, `MassKg`, `LimbDefinitions[]` | Seçilen arketipe göre motor otomatik olarak prosedürel yürüyüş, dört nala koşu, kanat çırpma, yüzme veya tünel kazma IK'sını üretir; her uzuv kopabilir/yaralanabilir. |
| **Biyoloji & Çevre** | `DietType` (`Herbivore` \| `Carnivore` \| `Omnivore` \| `Mineral` \| `None`), `WaterNeedPerDay`, `SpawnBiomes[]`, `MinRingLevel`, `ComfortTempMinC..MaxC`, `ExtremeTempDamagePerSec` | Açlık/susuzluk döngüsü, biyom/halka spawn kuralları ve aşırı sıcak/soğukta üşüme veya yanma hasarı. |
| **Savaş & Zırh Bölgeleri** | `BaseMaxHp`, `HitZones[]` (`Head`, `Torso`, `Limbs`, `WeakPoint`, `ArmorCoverage01`, `DamageMult`), `DamageResistances` (`Slash/Pierce/Blunt/Fire/Frost`), `AttackMoves[]` (`Windup/Active/Recovery/Direction/Reach`) | 240 Hz yönlü dövüşte kafa/zayıf nokta kritik çarpanı, zırhlı bölge sekmesi ve yönlü savunma/saldırı repertuvarı. |
| **Yapay Zekâ & Sosyal** | `Temperament` (`Passive` \| `Neutral` \| `Aggressive`), `SocialBehavior` (`Solo` \| `Pack`), `TerritoryRadiusM`, `AggroRangeM`, `FleeHpRatio01`, `Capabilities` (`AnatomyCapabilityFlags`) | Sürü uyarısı, bölge koruma, direk yıkma (`VoxelSiegeBreaker`) veya kaçma eşiği. |
| **Evcilleştirme, Binek & NPC** | `IsTameable`, `TamingFavoriteTags[]`, `IsMountable`, `SaddleSocketLocal`, `CargoCapacityKg`, `NpcRole` (`None` \| `Trader` \| `Smith` \| `Guard`), `TradeTableId` | Eyer takıp sürme, eyer çantasıyla yük taşıma veya köy/kamp NPC ticareti/mesleği. |

### Kart 05 — `EffectAndFieldCard` (Görsel/Fiziksel Efekt & Dünya Alanı)
`StratocraftUberShader` yüzey maskeleri, parçacık/ses olayları, durum etkileri (`Buff/Debuff`) ve dünyadaki 3B fiziksel alanlar (zehir bulutu, yerçekimi anomalisi, fırtına girdabı, ısı kalkanı) için tek karttır.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **Yüzey Overlay (`UberShader`)** | `SurfaceMaskChannel` (`Wet` \| `Frost` \| `Ember` \| `Poison` \| `Blood` \| `Moss`), `MaskIntensity01`, `TintColor32` | Doku VRAM harcamadan mevcut shader kanalını sürer. |
| **Parçacık & Prosedürel Ses** | `ProceduralParticleProfile` (boyut, hız, yerçekimi, ömür, renk), `ProceduralSfxSynthParams` (frekans, gürültü, zarf) | Sabit `.wav`/sprite bağımlılığı olmadan prosedürel VFX/SFX veya isteğe bağlı asset referansı. |
| **Durum Değiştiriciler** | `DurationSec`, `HpDeltaPerSec`, `StaminaRegenMult`, `MoveSpeedMult`, `TempDeltaC`, `CureTags[]` | Yanma, donma, zehirlenme, kanama veya bandajla iyileşme. |
| **3B Alan Etkisi** | `IsWorldField` (`bool`), `FieldShape` (`Sphere` \| `Cylinder` \| `Box`), `RadiusM`, `GravityOverride`, `WindForceVec`, `AmbientTempOverrideC` | Yerçekimini sıfırlayan küre, sıcak şömine ısı alanı veya itici rüzgâr koridoru. |

### Kart 06 — `ProcessAndRecipeCard` (Üretim / Crafting Yolu & İşlem Tarifi)
Yeni eklenen her eşyanın, aletin, çivinin, mobilyanın veya yapı parçasının oyunda **nasıl üretileceğini (Crafting Path)** veri odaklı tanımlar; sıfır C# koduyla hem `[I]` çantaya/tezgâha bağlanır hem de **`[B]` Tarif Kitabında (Sekme 4)** 3B önizlemesi ve ikonlarıyla görünür.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **İstasyon & Üretim Yolu** | `StationTag` (`"cloth_mat"`, `"sawhorse"`, `"anvil"`, `"kiln"`, `"drying_rack"`, `"mortar_trough"`, `"world_knapping"`, `"custom_station"`), `ProcessMode` (`InstantBind` \| `ToolStrikes` \| `ThermalCurve` \| `TimeDry`) | Aynı kart hem `[I]` bez üstü ilkel bağlamayı, hem Bıçkı/Örs/Fırın işlemlerini hem de modcuların açtığı yeni tezgâhları besler. |
| **Girdi & Alet / Katalizör** | `Inputs[]` (`ItemOrTag`, `Count`, `MinQualityPct`), `RequiredToolTag`, `StrikeCount`, `TempCurveMinC..OptimalC`, `DurationSec` | Eksik malzeme varsa otomatik düşünce ipucu (`ThoughtHint`) ve eksik girdi vurgusu üretir. |
| **Çıktı, Yan Ürün & Miras** | `Outputs[]` (`ItemId`, `Count`), `Byproducts[]` (ör. talaş/cüruf), `InheritShapeDnaFromInputIdx`, `QualityBonusFormula` | Taş başlığın `KnapMask64` ve `QualityPct` değerini üretilen alete aktarır; aynı eşya için birden fazla alternatif üretim yolu (ör. İlkel Tier 0 vs Demir Tier 1) eklenebilir. |
| **`[B]` Tarif Kitabı & İpucu** | `RecipeBookCategory`, `SortOrder`, `UnlockConditionTag` (`null` = baştan açık) | Yeni tarif eklendiği anda `Stage1SurvivalRecipeBookUi` kitap sayfalarına otomatik yerleşir. |

### Kart 07 — `WorldMaterialAndOreCard` (Voksel Malzeme, Sıvı & Cevher Damarı)
`MaterialIdCatalog` sabitlerini ortadan kaldırır; her voksel/sıvı materyalinin ve yeraltı cevherinin tüm fiziksel ve jeolojik özelliklerini içerir.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **Voksel & Görsel** | `BaseColorRgb24`, `ShaderPatternId` (`NaturalStone`, `WoodGrainZ`, `Brick`, `OreVein`, `Liquid`), `MiningHardness`, `RequiredMiningTier` | `StratocraftUberShader` LUT satırı otomatik üretilir; kazma kademesi belirlenir. |
| **Akışkan & Geçirgenlik** | `IsFluid`, `FluidViscosity`, `DensityKgM3`, `SoilPermeability01`, `WaterRetention01`, `MeltProductMaterialId` | Sonlu akışkan simülasyonu ve kazık/temel gömülme direnci (`SoilEmbedProfile`). |
| **Cevher Dağılımı** | `OreVeinBiomes[]`, `MinDepthMeters`, `MaxDepthMeters`, `VeinFrequency`, `ClusterRadiusVoxels`, `DropItemId` | Prosedürel dünya üreteci yeni mod cevherlerini belirtilen derinlik/biyomlarda otomatik üretir. |

### Kart 08 — `FloraAndCropCard` (Bitki, Ağaç & Tarım Mahsulü)
Büyüme evreleri, Liebig NPK/su/güneş ışığı ihtiyacı, mevsimsel tepki ve kesim/hasat ürünlerini tanımlar.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **Büyüme & Çevre** | `GrowthStages[]` (evre süresi, ölçek/mesh), `LiebigNeed` (`Nitrogen01`, `Phosphorus01`, `Potassium01`, `Water01`, `Sunlight01`), `OptimalTempMinC..MaxC` | Kuraklıkta veya yanlış toprakta büyüme durur/solar. |
| **Mevsim & Ürün** | `FrostKillTempC`, `DormantInWinter` (`bool`), `HarvestDrops[]`, `FellTrunkItemId` (`string?`), `RegrowsAfterHarvest` | Ağaç kesildiğinde gerçek devrilen kütük ve meyve/tohum düşüşü sağlar. |

### Kart 09 — `PoseAndIkChoreographyCard` (El & Vücut IK Koreografisi)
Yeni bir alet, müzik aleti, yay veya marangozluk hamlesi eklendiğinde sağ/sol el hedef eğrilerini kod yazmadan tanımlar.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **El & Hedef İzleri** | `ActionTag`, `RightHandKeyframes[]` (`t01`, `LocalPos`, `LocalEuler`), `LeftHandKeyframes[]`, `WorldTargetLockMode` (`AimPoint` \| `WorkpieceSocket` \| `Free`) | `Stage1ArticulatedRigAnimator` keyframe spline'larını `0 B GC` ile enterpole eder. |
| **Zamanlama & Olaylar** | `TotalDurationSec`, `HitEventT01`, `SoundEventT01`, `BlendInSec`, `BlendOutSec` | Tam vuruş anında (`HitEventT01`) fizik darbesi ve ses tetiklenir. |

### Kart 10 — `WeatherAndDisasterCard` (Hava Olayı & Küresel Afet)
Fırtına, tipi, asit yağmuru, sismik deprem veya meteor yağmuru gibi dünya çapındaki atmosferik/afet kurallarını tanımlar.

| Alan Grubu | Zorunlu Alanlar | Çalışma Mekanizması |
| :--- | :--- | :--- |
| **Atmosfer & Koşullar** | `TriggerProbabilityPerDay`, `SeasonMask`, `DurationMinMaxSec`, `WindSpeedRangeMps`, `PrecipitationKind` (`None/Rain/Snow/Acid`), `TempOffsetC` | Hava simülasyonu ve çatı/yalıtım koruma sistemini sürer. |
| **Fiziksel Etki** | `SeismicImpulseMps2`, `CorrosionDpsOnExposedTags[]`, `MeteorSpawnRate`, `SkyTintColor32`, `AppliedWorldEffectCardId` | Açıkta kalan yapılara korozyon, sismik sallantı veya donma uygular. |

### Kart 11 — `ArchitecturalBlueprintAndPlanCard` (`[B]` / `[N]` Sanal Plan Aracı, Hazır Plan Şablonu & Plan-Eşya Etkileşimi)
Oyuncuların ve mod yapımcılarının hem **yeni sanal çizim araçları** hem de `🏡 Oto Ev Planı` gibi **tek çekişte ölçeklenebilir veya hazır yapılı plan şablonları** (ör. *Gözetleme Kulesi, Taş Köprü, Demirci Atölyesi, Ahır Planı*) eklemesini ve **hangi plan yuvasına hangi fiziksel eşya koyulup sabitlendiğinde planın "Yapılmış (`IsFulfilled`)" sayılacağını** veriyle tanımlamasını sağlar.

| Alan Grubu | Zorunlu Alanlar | İşlev & `[B]` / `[N]` Etkileşimi |
| :--- | :--- | :--- |
| **`[B]` & `[V]` Menü Kimliği** | `BlueprintToolMode` (`SinglePiece` \| `LineChain` \| `RectArea` \| `ParametricShell` \| `CapturedStamp`), `MenuTab` (`PlanTab1` \| `SiteTab2` \| `InteriorTab3`), `RadialIconKey` | Yeni plan otomatik olarak **`[B]` Yapı Merkezine** ve `[N]` modundaki **`[V]` radyal çarkına** yerleşir. |
| **Parametrik / Yakalanmış Şablon** | `ParametricRules` (`MinSize..MaxSize`, `StoryHeightM`, `AutoOpenings[]`, `RoofPitchDeg`) **veya** `StampSlots[]` (`LocalPos`, `LocalRot`, `SlotSizeM`, `SlotRole`, `OrderStage`) | `ParametricShell` `En × Boy × Kat` sürüklemeyle canlı üretilir (`Oto Ev Planı` gibi); `StampSlots` ise oyuncunun oyunda çizip/inşa edip kaydettiği herhangi bir yapıyı şablon yapar. |
| **Plan <-> Eşya Tamamlama Kuralı** | `FulfillmentRules[]` (`SlotRole`, `AcceptedItemIds[]`, `AcceptedMaterialTags[]`, `PositionToleranceM`, `AngleToleranceDeg`, `RequiresFastenedBond`) | Bir plan yuvasının hangi eşyayla yapılacağını tanımlar (ör. `"wall_segment"` yuvası hem eski `OakLog` hem yeni mod `"stone_brick_wall"` veya `"reinforced_plank"` ile tamamlanabilir — hatta çivisiz/harçsız konursa `RequiresFastenedBond=true` yüzünden yapılmış sayılmaz). |
| **Statik Plan Analiz Rolü** | `StructuralRole` (`GroundRootColumn` \| `HorizontalGirder` \| `WallInfill` \| `FloorDeck` \| `RoofRafter` \| `RoofSheathing` \| `TieOrRidge`), `EstimatedLoadKg` | Yeni eklenen planlar da `[N]` modundaki **Mavi/Yeşil/Sarı/Kırmızı (Çöker)** anlık statik dayanıklılık simülasyonuna otomatik girer. |

---

## 5. Oyun İçi Mod & İçerik Stüdyosu Arayüzü (`[F8]`)

Oyuncular ve mod geliştiriciler dış araçlara mahkûm kalmadan, doğrudan oyun içinde **`[F8]`** tuşuyla **Mod & İçerik Stüdyosu**nu açabilmelidir:

1. **Çok Sekmeli Kart Sihirbazı (`Card Wizard`):**
   - `Kart 01..11` arası tür seçimi, otomatik `namespace:id` doğrulama, fiziksel kütle/sürtünme/yerçekimi kaydırıcıları ve etiket editörü.
   - **Üretim Yolu (`Crafting`) Sekmesi:** Eşyayı `[I]` bez üzerinde `3×3` / yığın kurgusuyla veya `Sawhorse / Anvil / Kiln / CustomStation` istasyonlarından biriyle bağlayıp girdi malzemelerini, vuruş/pişirme süresini ve `[B]` Tarif Kitabı sayfasını görsel olarak tanımlama (`Kart 06`).
   - **Plan & Şablon Tasarımcısı (`[B]`/`[N]` Sekmesi):** Eşya bir yapı elemanıysa `[B]` sekmesini, `[N]` sanal çizim modunu (`Nokta / Çizgi / Alan`) ve hangi `SlotRole` yuvalarını tamamlayacağını seçme; ayrıca dünyadaki mevcut `[N]` planını veya kurulu evi/kuleyi seçip **`"Seçili Yapıyı Mod Plan Şablonu Olarak Kaydet"`** butonuyla `ArchitecturalBlueprintAndPlanCard` (`Kart 11`) üretme.
2. **Oyun İçi 3B İlkel Parça & Soket Editörü (Blockbench / Spore Tarzı):**
   - Harici 3B program bilmeyen kullanıcılar için `Cube`, `Cylinder`, `Wedge`, `Sphere` ilkellerini birleştirip ölçekleme, döndürme.
   - Her ilkel parçaya `Color32` + `StratocraftUberShader` materyal fırçası ile boyama (0 doku VRAM).
   - **Bileşik Çarpıştırıcı (`Compound OBB/Cylinder`)** otomatik veya elle hizalama; **El Tutuş (`Grip`)**, **Bel/Sırt Kılıfı (`Holster`)** ve **Birleştirme Soketi (`AttachPort`)** gizmo noktalarını görsel olarak yerleştirme.
3. **Sürükle-Bırak `.glb` Çalışma Zamanı İçe Aktarıcı & Doğrulayıcı:**
   - Dışarıda Blender/Blockbench'te hazırlanmış `.glb` dosyasını stüdyo penceresine sürükleyip bırakma.
   - Motor modeli otomatik olarak `COLOR_0` + `StratocraftUberShader` uyumlu hale kuantize eder (`INV-03`), üçgen/köşe sayısı ile VRAM bütçesini denetler ve onay raporunu gösterir.
4. **Canlı 3B Fizik Test Havuzu (`Live 3D Physics Test Pool`):**
   - Tek tıkla mod paketini derlemeden önce izole test sahnesinde/havuzunda **5 zorunlu canlı test** çalıştırılır:
     1. **`Yere Bırak & CoM Test Et`:** `XPBD` + `3D SAT` ile düşüş, yuvarlanma, kütle merkezine göre devrilme kontrolü.
     2. **`35° Çatıya Koy`:** Eğimli düzlemde statik/dinamik sürtünme (`μ_s / μ_d`) ve kayma testi.
     3. **`Suya At`:** Yoğunluk (`Mass/Volume`) yüzme/batma ve `Porosity01` su emip ağırlaşma testi.
     4. **`Çekiçle Çak`:** `FastenerAndJoineryCard` ile başka bir kalasa/taşa çivilenme ve kopma testi.
     5. **`Elde Önizle`:** Sağ/sol el IK tutuşu, savurma `Forte/Foible` izi ve bel kılıfı yerleşimi kontrolü.
5. **Tek Tıkla Mod Paketi Dışa Aktarma:**
   - Hazırlanan kartları, 3B tanımları ve opsiyonel Lua betiklerini taşınabilir bir mod klasörüne (`Mods/<mod_id>/manifest.json` + kart JSON/binary + `.glb`) paketler.

---

## 6. Kabul Kriterleri (`AK-M01 .. AK-M18`)

| ID | Kriter | Doğrulama Koşulu & Hedef Metrik |
| :--- | :--- | :--- |
| **`AK-M01`** | **Sıfır C# Düzenlemesiyle Yeni Eşya** | Yalnızca yeni bir `ItemAndBlockCard` JSON/veri dosyası eklenerek oyuna yeni bir eşya eklendiğinde envanter ikonu, elde 3B model, yere bırakma, `[I]` çanta yığını ve dünyada `3D SAT` çarpışması ek C# kodu yazılmadan çalışmalıdır. |
| **`AK-M02`** | **Vanilla İçerik Kartı Paritesi** | Resmi içerik (`stratocraft:*`) ile harici mod (`example_mod:*`) aynı `ContentRegistry` ve `PhysicalProductCard` boru hattından geçmelidir; ayrıcalıklı hardcoded "vanilla" dalı kalmamalıdır. |
| **`AK-M03`** | **`IsSolid` 3D SAT İhlal Sıfırı (`INV-01`)** | `IsSolid = true` tanımlı hiçbir resmi veya mod nesnesi başka bir katı nesne, duvar veya zemin vokseli içine gömülemez (`MaxPenetration <= 0.002m`). |
| **`AK-M04`** | **Antigravite & Yüzen Kütle Özgürlüğü** | `GravityScale = -1.0` tanımlı bir mod taşı bırakıldığında yukarı doğru hızlanır ve tavana `3D SAT` ile yaslanır; `GravityScale = 0.0` tanımlı küre bırakıldığı noktada süzülür. |
| **`AK-M05`** | **Gözeneklilik & Su Emme Kütle Artışı** | `Porosity01 = 0.80` tanımlı bir blok/sünger suya atıldığında su kütlesini emer, toplam `MassKg` artar, görseli ıslanma maskesi (`Wet`) ile koyulaşır ve kuruduğunda eski kütlesine döner. |
| **`AK-M06`** | **Kararlı Durum `0 B/frame` & Betik Kotası (`INV-02`)** | 100 aktif modlu parça ve çalışan `OnPhysicsTick` kancası sahnedeyken kararlı durumda GC Alloc `0 B/frame`; sonsuz döngüye sokulan hatalı bir mod betiği `<= 1 ms` içinde kesilip oyun FPS'ini düşürmemelidir. |
| **`AK-M07`** | **`.glb` Sürükle-Bırak & VRAM `< 16 MB` (`INV-03`)** | `[F8]` Stüdyo üzerinden dokulu bir `.glb` sürüklendiğinde motor bunu `COLOR_0` + `StratocraftUberShader` formatına dönüştürmeli ve toplam doku VRAM `< 16.0 MB` altında kalmalıdır. |
| **`AK-M08`** | **`namespace:id` Tombstone & Geri Yükleme (`INV-04`)** | Modlu bir dünya `[F6]` ile kaydedilip mod devre dışı bırakıldıktan sonra `[F9]` ile yüklendiğinde dünya çökmemeli, eksik mod objeleri güvenli `Tombstone` olarak kalmalı ve mod tekrar açılıp yüklendiğinde eksiksiz geri gelmelidir. |
| **`AK-M09`** | **Co-op Manifest El Sıkışması (`INV-05`)** | Host ve İstemci arasında mod versiyon/hash uyuşmazlığı olduğunda oturuma katılmadan önce eksik/uyumsuz mod listesi net şekilde gösterilmelidir. |
| **`AK-M10`** | **Host Yetkili Fizik (`INV-06`)** | İstemcinin gönderdiği geçersiz/iç-içe geçen yerleşim paketi Host `3D SAT` kontrolünde reddedilip istemci durumu düzeltilmelidir. |
| **`AK-M11`** | **3B Topolojik Çok Bloklu Doğrulama (`Kart 03`)** | Çimen üstüne düz serpilmiş taş+kil kümesi `Bloomery` olarak **ASLA** mühürlenmemeli; yalnızca kapalı duvarlı, gerçek iç boşluklu (`Cavity`), hava/baca portlu 3B yapı doğrulanmalıdır. |
| **`AK-M12`** | **Hacimsel Çok Bloklu Ölçekleme** | `2x` iç hacimle örülen bir çok bloklu fırın/ocak, `TopologicalStructureCard` formülüne göre otomatik olarak daha yüksek kapasite/verimlilik kazanmalıdır. |
| **`AK-M13`** | **Bağlantı Elemanı & Alet Uyumluluğu (`Kart 02`)** | Tahta çivi taşa çakılamaz; harç ıslak karılmadan tuğla yapışmaz; bağlantı kesme yükü (`MaxShearForceN`) aşıldığında eklem gerçek `XPBD` kırılmasıyla ayrılır. |
| **`AK-M14`** | **Modlu Yaratık & Binek (`Kart 04`)** | Yalnızca `CreatureAndMountCard` verisiyle tanımlanan `Quadruped` + `IsMountable = true` bir canlı prosedürel yürüyüş IK'sı, hitzone hasarı, sürü/mizaç AI'sı ve eyer soketi ile sürülebilir olmalıdır. |
| **`AK-M15`** | **Alan & Durum Efekti (`Kart 05`)** | `EffectAndFieldCard` ile tanımlanan bir "Düşük Yerçekimi + Soğuk Aura" küresine giren oyuncu ve fiziksel parçalar anında düşük yerçekimi ve donma yüzey maskesi almalıdır. |
| **`AK-M16`** | **Veri Odaklı Tarif & DNA Mirası (`Kart 06`)** | `ProcessAndRecipeCard` ile eklenen yeni bir tezgâh veya bez birleştirme tarifi, girdi parçasının `KnapMask64` ve `QualityPct` değerini çıktıya aktarmalıdır. |
| **`AK-M17`** | **`[F8]` Stüdyo 3B Editör & Canlı Test Havuzu** | Kullanıcı `[F8]` ile sıfırdan primitif birleştirip boyadığı yeni bir eşyayı `Yere Bırak`, `35° Çatı`, `Suya At`, `Çekiçle Çak` ve `Elde Önizle` butonlarıyla anında test edebilmelidir. |
| **`AK-M18`** | **Sıfır Regresyon & Mevcut Kalite Kapısı** | Tüm mevcut `stratocraft:*` içerikleri yeni kart boru hattına geçirildiğinde `0 Error / 0 Warning` derleme ve tüm faz testleri `%100 PASS` olmalıdır. |
| **`AK-M19`** | **Veri Odaklı Crafting & `[B]` Kitabı Otomatik Senkronu (`Kart 06`)** | `[F8]` Stüdyoda yeni bir eşya için `[I]` Bez veya Bıçkı/Örs tarifi eklendiğinde, ek C# yazılmadan hem zanaat istasyonunda üretilebilmeli hem de `[B]` Tarif Kitabı sayfasında girdileri ve 3B modeliyle listelenmelidir. |
| **`AK-M20`** | **`[B]`/`[N]` Sanal Plan, Şablon & Eşya Tamamlama (`Kart 11`)** | Yapı kartıyla eklenen yeni bir mod duvar/kalas parçası `[B]` ve `[N]` sanal plan modunda çizilebilmeli; oyuncunun kaydettiği veya tanımladığı yeni bir plan şablonu (`Gözetleme Kulesi` vb.) `[B]` menüsünde seçilip yere serilebilmeli ve tanımlı eşyalar fiziksel olarak sabitlendiğinde ilgili plan düğümü anında yeşil `"Yapıldı"` (`IsFulfilled`) durumuna geçmelidir. |
