# DOK 3 — Endüstri, Benzer Projeler ve Literatür Araştırması (Modlanabilir Çekirdek Mimari)

> **Belge Zinciri:**
> [DOK 1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) |
> [DOK 2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) |
> **[DOK 3: Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)** |
> [DOK 4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)
>
> **Bağlı Alt Paket:** [Alt Paket 1 — Evrensel Fizik ve Sabitleme (`DOK 1`)](../evrensel-fizik-ve-sabitleme/DOK1_HEDEF_VE_GEREKSINIMLER.md)

---

## 1. Araştırmanın Amacı ve Mimari Kısıt Çerçevesi

Stratocraft çekirdeğini **"E-Ticaret Ürün Kartı + Oyun İçi Stüdyo + Topolojik Çok-Bloklu + Korumalı (Sandboxed) Betik"** mimarisine dönüştürürken (`DOK 1`), herhangi bir endüstri örüntüsünü körü körüne kopyalamak yerine Stratocraft'ın sert donanım ve simülasyon sınırlarıyla çarpıştırmak zorundayız (`DOK 2` ve [`StratocraftConstants.cs`](../../Assets/_Stratocraft/Core/Constants/StratocraftConstants.cs)):

- **Kare ve Fizik Bütçesi:** Toplam kare bütçesi `15.0 ms` (`60+ FPS`), `240 Hz` yakın dövüş / CCD alt-adımı (`MeleeCcdSubstepSeconds = 1/240 s`), `0 B/frame` GC Alloc (oyun döngüsünde sıfır çöp toplayıcı tahsisi).
- **Bellek ve VRAM Bütçesi:** Toplam sistem RAM `< 2.500 MB`, UV-Free [`StratocraftUberShader.hlsl`](../../Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl) için toplam doku VRAM `< 16.0 MB` (`256×16` LUT + `4×4` MatCap atlası + `Color32` vertex sözleşmesi: `R=MaterialID`, `G=Temperature`, `B=Sharpness`, `A=CavityAO`).
- **Veri ve Ağ Determinizmi:** `16×256×16` voksel chunk düzeni, `16-Byte` hizalı [`StackableItemSlot`](../../Assets/_Stratocraft/Inventory/Data/StackableItemSlot.cs) ve [`PhysicalItemShapeDna`](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs), Unity Burst / `NativeArray<T>` uyumluluğu ve Listen-Server çok oyunculu senkronizasyonu.

Bu kısıtlar altında 7 olgun oyun/ekosistem mimarisi incelenmiş ve her birinden alınacak/elenecek parçalar aşağıda derinlemesine analiz edilmiştir.

---

## 2. Yedi Endüstri Referansının Derinlemesine Analizi

### 2.1. RimWorld (`ThingDef` + `CompProperties`): E-Ticaret Ürün Kartı Kompozisyonu

**Nasıl Çalışır?**
RimWorld'de oyundaki her fiziksel varlık (taş, kılıç, kapı, tezgâh, jeneratör, canlı) tek bir veri şeması olan **`ThingDef`** üzerinden tanımlanır. RimWorld ekibi *"Vanilla is the First Mod"* ilkesini uygular: oyunun kendi Core içeriği de modlarla birebir aynı `Defs/*.xml` boru hattından yüklenir.
- **Kalıtım Yerine Bileşen Listesi (`CompProperties`):** RimWorld, `Sword -> MeleeWeapon -> EquippableItem -> PhysicalItem -> Entity` gibi derin OOP sınıf hiyerarşileri kurmak yerine, düz bir `ThingDef` kartının içine `List<CompProperties>` takar (`CompEquippable`, `CompFuelable`, `CompPowerTrader`, `CompBreakdownable`, `CompQuality`, `CompGlower`).
- **Bağlama Aşaması (`ResolveReferences` / `PostLoad`):** Kartlar okunduktan sonra çapraz referanslar (`staff`, `recipe`, `projectileDef`) tek seferlik yükleme fazında bağlanır; çalışma zamanında string arama yapılmaz.

**Neden Derin Kalıtım Ağacını Yener?**
- Derin sınıf ağaçlarında *"hem ateş yakan, hem kılıç gibi savrulan, hem yakıt tüketen, hem duvara çivilenebilen"* bir nesne çoklu kalıtım krizi yaratır.
- E-Ticaret Ürün Kartı modelinde ise her yetenek bir **özellik/etiket + opsiyonel bileşen bloğudur**: aynı `PhysicalProductCard` üzerinde `MassKg`, `BuoyancyRatio`, `CompoundCollider`, `StructuralRole`, `FuelBurnProfile`, `MeleeArcSpec` ve `EffectHooks` yan yana durur.

**Stratocraft İçin Risk & Uyarlama:**
- RimWorld çalışma zamanında `ThingWithComps.comps` içinde `List<ThingComp>` tutar ve her karede sanal (`virtual`) `CompTick()` çağırır; bu yaklaşım on binlerce fiziksel blok/parça barındıran Stratocraft'ta L1 önbellek ıskalamasına ve GC baskısına yol açar.
- **Çözüm:** RimWorld'ün **kart yazarlığı (Product Card) ve "Vanilla is the First Mod" ilkesini** alıp, çalışma zamanı temsilini Factorio tarzı düzleştirilmiş unmanaged `struct` dizilerine derleyeceğiz (`Bölüm 2.2`).

---

### 2.2. Factorio (`data.lua` Prototype Stage → Flattened Struct Arrays): İki Aşamalı Derleme ve `0 B/frame` Determinizm

**Nasıl Çalışır?**
Factorio, mod geliştirici ergonomisi ile ham C++ simülasyon hızını **kesin bir bariyerle** iki faza ayırır:
1. **Veri / Prototip Aşaması (`data.lua` → `data-updates.lua` → `data-final-fixes.lua`):** Modlar insan-okunur tablolarla yeni ürün, tarif, makine ve teknoloji kartları tanımlar; birbirlerinin kartlarına yama (`patch`) yapar. Bu aşama tamamlandığında `data.raw` **dondurulur (freeze)**.
2. **Runtime (Simülasyon) Aşaması:** Oyun motoru `data.raw` içindeki string kimlikleri (`"iron-plate"`) yoğun tamsayı ID'lere (`uint16` / `uint32` dizinler) indirger ve tüm veriyi sıkı paketlenmiş, ardışık C++ **düz dizi (flat array)** yapılarına derler. Simülasyon döngüsü asla JSON/Lua tablosuna veya `Dictionary<string, object>`'e dokunmaz.

**Neden Stratocraft İçin Hayatidir?**
- Stratocraft'ta `16×256×16` chunk fiziği, `240 Hz` XPBD çarpışma ve `VoxelMaterialSpec8` (`8 Byte × 256 = 2 KB` L1 LUT) zaten veri-odaklıdır.
- Mod kartları yüklenirken (`Boot` veya dünya açılışı) serbest JSON/şema doğrulamasından geçer; ancak fizik/render döngüsü başlamadan önce **`CompiledProductRecord` düz dizisine** (`NativeArray<CompiledProductRecord>`) ve **`CompoundColliderPrimitive` düz havuzuna** derlenir.
- **Deterministik Tik:** Factorio aynı `data.raw` + aynı seed + aynı girdi akışında her istemcide bit-birebir aynı sonucu üretir; mod yükleme sırasının deterministik sıralanması (`SortOrder + ModContentId` hash) multiplayer desync hatalarını önler.

---

### 2.3. Vintage Story (JSON Asset Şemaları + Dahili Model Creator + Çok-Bloklu Yapılar)

**Nasıl Çalışır?**
Vintage Story, voksel dünyasında hem doğal hem de zanaat objelerini tek tip **JSON Asset System** üzerinden modlanabilir kılar:
- **Domain Öneki (`game:...`, `mymod:...`):** Tüm blok, eşya, tarif, varlık ve şekil (`shape/*.json`) dosyaları alan adı önekiyle adreslenir.
- **Dahili Model Creator & Doku-Hafif Kübik Kompozisyon:** Vintage Story, geliştiricilerin ve modcuların hiyerarşik kutu primitifleri, pivot noktaları, basit dönüşümler ve anahtar-kare animasyonlarıyla doğrudan motor uyumlu 3B modeller üretmesini sağlayan özel bir model aracına sahiptir; karmaşık yüksek poligonlu mesh yerine voksel estetiğiyle uyumlu hafif geometri üretir.
- **Yapısal Çok-Bloklu (Multiblock) Doğrulama:** Ocaklar (`pit kiln`, `bloomery`, `cementation furnace`) ve yel değirmenleri önceden pişmiş tek bir dev prefab değil, dünyadaki **gerçek blokların dizilimini tarayan** kural setleriyle doğrulanır.

**Stratocraft İle Kritik Farkı ve Sentezi:**
- Vintage Story hâlâ UV kaplamalı `PNG` blok dokularına dayanır; Stratocraft ise `< 16.0 MB` VRAM bütçesi için **tamamen UV-Free `Color32` + `StratocraftUberShader`** kullanır (`R=MaterialID`, `G=Temperature`, `B=Sharpness`, `A=CavityAO`).
- Bu nedenle Stratocraft'ın `[F8]` Oyun İçi Stüdyosu, Vintage Story Model Creator'ın basit kutu/primitif ergonomisini alıp çıktı olarak UV haritası değil, **doğrudan `Color32` köşe boyalı üçgen + `MaterialID` LUT eşleşmesi** üretmelidir. Dışarıdan gelen `.glb` modellerinde ise vertex renkleri veya en yakın materyal paleti otomatik olarak `256×16` LUT'taki en yakın `MaterialID`'ye kuantize edilmelidir (**Color32 LUT Baker**).

---

### 2.4. Minecraft DataPacks / Blockbench & Portal / Beacon Topolojisi

**Nasıl Çalışır?**
- **Kanonik Kimlik (`namespace:path`):** Minecraft `1.13+` sonrası sayısal ID çakışmalarını tamamen bitirmek için her şeyi `minecraft:stone` veya `modid:obsidian_arch` biçiminde adresler. Dünya kayıtlarında (`Palette`) yalnızca kullanılan isimler yerel indekslerle eşlenir; böylece iki farklı mod aynı ham sayısal ID'yi (`1042`) kapmak için kavga etmez.
- **Blockbench Ergonomisi:** Düşük poligonlu/voksel oyunlarda endüstri standardı haline gelen Blockbench arayüzü, `Box/Cylinder/Cone` gibi primitifleri gizmo ile sürükleyip boyutlandırma, **kemik hiyerarşisi (bone tree)** kurma ve **pivot/soket** belirleme konusunda öğrenme eşiği en düşük modeldir.
- **Portal ve Beacon Topolojisi (Sabit Prefab Yerine Kurallı Geometri):**
  - *Nether Portalı:* Sabit `4×5` bir prefab değildir; dikdörtgen çerçeveyi (`min 4×5`, `max 23×23`), köşelerin opsiyonelliğini ve iç boşluğun tamamen hava olmasını doğrulayan **2B düzlem BFS/Flood-Fill + sınır taraması** kullanır. Boyut ve yön (`X` veya `Z` ekseni) oyuncunun inşa ettiği fiziksel çerçeveden otomatik türetilir.
  - *Beacon Piramidi:* `1..4` katmanlı dolu piramit tabanını aşağı doğru katman katman (`3×3`, `5×5`, `7×7`, `9×9`) doğrular ve hacme/katman sayısına göre **etki yarıçapı ile güç kademesini ölçekler**.

**Stratocraft'a Uyarlama (Alt Paket 2 Köprüsü):**
- Stratocraft'ta fırın, izabe ocağı, geçit/portal veya ritüel sunağı gibi yapılar tek blokluk sihirli kutular olmak yerine **serbest ölçekli 3B topoloji kuralları** (`TopologicalMultiblockRule`) ile tanımlanmalıdır:
  - `FloorPredicate` (taban materyal/rol kuralı),
  - `ShellClosureRule` (yan duvar + tavan kapalı hacim kontrolü; örn. bacaya `<= N` açıklık izni),
  - `CavityBounds` (iç boşluk min/max hacim ve boyut aralığı),
  - `RequiredPorts` (körük girişi, akışkan oluğu, ocak ağzı gibi zorunlu yönlü portlar),
  - `VolumeScalingCurve` (iç hacim $V$ ve duvar kalınlığına göre kapasite, ısı tutma, güç veya etki alanı çarpanı).

---

### 2.5. Spore / Besiege / Brick Rigs / Space Engineers: Oyun İçi Primitif İnşa & Canlı Fizik Test Tezgâhı

**Nasıl Çalışır?**
- **Spore (Creature/Vehicle Creator):** Karmaşık Blender/Maya bilgisi gerektirmeden temel gövde düğümleri, uzuvlar ve eklem soketleri (`snapping sockets`) ile oyuncunun doğrudan oyun içinde canlı/araç tasarlamasını sağlar; parçalar eklendikçe ağırlık merkezi ve iskelet animasyon kemikleri otomatik uyarlanır.
- **Besiege & Brick Rigs:** `Cube`, `Cylinder`, `Wedge`, `Sphere`, `Wheel`, `Hinge` gibi az sayıda **temel geometrik primitif** ve bağlantı soketi üzerinden sınırsız araç/makine üretilir. Her parçanın birleşiminden bileşik çarpıştırıcı (**Compound Collider**) ve toplam kütle/eylemsizlik tensörü ($I_{xx}, I_{yy}, I_{zz}$) otomatik hesaplanır.
- **Space Engineers (`Grid` + `Physical Shapes`):** Her blok hem görsel parça hem de fiziksel kütle + yapısal bağlantı noktası taşır; ayrıca oyun içi bir **canlı test ortamı (Sandbox / Creative Test)** parçaların yerçekimi, itki ve çarpışma altında devrilip devrilmediğini anında gösterir.

**Stratocraft'a Uyarlama:**
- `[F8]` Oyun İçi Stüdyosu yalnızca "görsel heykeltraşlık" aracı olmamalıdır. Kullanıcı veya modcu primitifleri (`Box`, `Cylinder`, `Wedge`, `Capsule`, `Sphere`) ya da `.glb` parçasını eklediğinde stüdyo eşzamanlı olarak:
  1. Alt Paket 1'in `CompoundColliderShape` primitiflerini (`OBB`, `Capsule`, `Sphere`) otomatik türetir (istenirse ince ayar gizmosu ile düzenlenir).
  2. Parçaların hacim ve `MaterialID` yoğunluğundan (`VoxelMaterialSpec8.DensityHectoKg`) **otomatik kütle (kg) ve kütle merkezi (CoM)** hesaplar.
  3. Stüdyo penceresi içindeki **Canlı Fizik Test Sahnesi (Test Bench)** ile nesneyi tek tuşla `9.81 m/s²` yerçekimine bırakıp yuvarlanmasını, duvara çivilenmesini, ip/menteşe soketinden sallanmasını ve `240 Hz` darbeye tepkisini kaydeder.

---

### 2.6. Garry's Mod / S&box / Luanti (Minetest): Ağ Senkronizasyonu, Çakışma Çözümü ve Tombstone Güvenliği

**Nasıl Çalışır?**
- **Luanti (Minetest) & Garry's Mod Workshop Modeli:** Sunucu, kurulu tüm mod paketlerinin (`ModId`, `Version`, `ContentHash`) bir **manifest** listesini bağlanan istemciye gönderir. İstemci eksik mod kartlarını/varlıklarını sunucudan doğrulanmış hash ile alır veya uyumsuzluk varsa net bir hata koduyla reddedilir.
- **GMod Physics Constraints (`Weld`, `Rope`, `Axis`, `Nail`):** Hiçbir nesne "havada büyülü sabit" değildir; dünyaya veya başka bir cisme bağlanma eylemi evrensel bir fizik kısıtıdır. Bu, Stratocraft'taki **Alt Paket 1 (Evrensel Fizik ve Sabitleme)** ile birebir örtüşür.
- **S&box (C# Hot-Reload + Whitelist Sandbox):** Yeni nesil modlama ortamı olarak S&box, mod kodlarını tamamen kısıtlı bir API yüzeyinde (`whitelist`) çalıştırır ve mod paketlerini **izole ad alanlarında** tutar.

**Stratocraft'ta Kritik Eksiklerin Kapanışı:**
- Bir oyuncu veya sunucu sahibi bir modu sonradan kaldırdığında dünya kayıt dosyası (`RegionFileStore` / chunk veya sahne nesnesi kaydı) bozulmamalıdır.
- **Tombstone (Mezar Taşı) Deseni:** Mevcut olmayan `ModContentId` ile karşılaşıldığında kayıt silinmez veya çökmez; ilgili varlık `ModTombstoneRecord` (`OriginalNamespace:Path`, son bilinen kütle/kutu boyutu ve `Placeholder` görünümü) olarak korunur. Mod geri yüklendiğinde varlık tüm verisiyle otomatik dirilir.

---

### 2.7. MoonSharp / Roslyn Sandboxing: Korumalı Betik ve Sıfır Tahsisli Fizik Kancaları

**Nasıl Çalışır?**
Modlar yalnızca statik veri (kütle, renk, tarifi) değil, özel davranışlar (`yerçekimini yarıya düşür`, `ateş topu fırlat`, `suya değince patla`, `kılıç savrulurken kıvılcım çıkar`) yazmak isteyecektir. Endüstride iki ana yol vardır:

| Kriter | MoonSharp (Saf C# Lua Yorumlayıcı) | Roslyn / Kısıtlı C# Eklenti Derleyici | Hibrit Stratocraft Yaklaşımı |
| :--- | :--- | :--- | :--- |
| **Güvenlik (Sandbox)** | Çok yüksek — C# CLR'ye varsayılan erişim yoktur, yalnızca beyaz liste (`UserData.RegisterType`) açılır | Orta-Yüksek — IL/AST analizörü (`DiagnosticAnalyzer`) ile `System.IO`, `Reflection`, `unsafe`, `Thread` yasaklanmalıdır | **Çift Katman:** Basit ifade/etki betikleri için **MoonSharp/Bytecode VM** + yerli performans gereken paketler için **AST-doğrulanmış C# Hook** |
| **Sonsuz Döngü Koruması** | Dahili **`AutoYield` / Instruction Counter** (örn. `maxInstructions = 2000` dolduğunda `ScriptRuntimeException` ile keser) | Otomatik değil — derleme sırasında döngülere `CancellationToken` / sayaç enjeksiyonu gerekir | **Zorunlu Kota (`SandboxedScriptQuota`):** Mod kancası başına mikrosaniye + komut sayacı sınırı (`3` ihlalde mod devre dışı / karantina) |
| **GC Alloc (Çöp Üretimi)** | Dikkat edilmezse `DynValue` / `Closure` / `Table` her çağrıda GC Alloc üretir | `struct` parametrelerle **`0 B/frame`** mümkündür | **Sadece Olay Anında + Sabit Struct Tamponu:** `240 Hz` veya `60 Hz` her karede Lua çağrılmaz! Fizik kancaları önceden derlenmiş **`PhysicsOverrideFlags` + parametrik formül** veya `FixedContext` üzerinden çalışır |

**Altın Kural (Fizik & Performans Birleşimi):**
`GravityScale = 0.25f` veya `DragCoeff = 1.8f` gibi sürekli çalışan fizik özellikleri **asla** her karede betik motoruna (`Lua.Call("OnPhysicsTick")`) sorulmaz! Bunun yerine:
- Kart yüklenirken veya bir efekt (`Alt Paket 4`) tetiklendiğinde, **bir kerelik** `CompiledProductRecord` / `EntityPhysicsOverrideState` (unmanaged `struct`) alanı güncellenir.
- Burst/XPBD çözücüsü her karede yalnızca bu `float GravityScale` ve `float BuoyancyMultiplier` alanlarını okur (`0 B/frame`, `0` betik çağrısı).
- Betik motoru yalnızca **seyrek olaylarda** (`OnUse`, `OnHit`, `OnCraftComplete`, `OnMultiblockActivate`, `OnIntervalTick(0.25s)`) önceden tahsis edilmiş (`pre-allocated`) `ScriptInvocationContext` tamponu üzerinden çağrılır ve `SandboxedScriptQuota` ile korunur.

---

## 3. Endüstri Sentez Matrisi: Stratocraft Kısıtlarına Doğrudan Eşleme

Aşağıdaki tablo, incelenen 7 endüstri referansının Stratocraft'ın gerçek donanım ve mimari kurallarına (`0-GC`, Burst, `< 16 MB` VRAM, `240 Hz`, UV-Free `StratocraftUberShader`, Listen-Server) nasıl dönüştürüldüğünü özetler:

| Endüstri İlkesi / Kaynak | Alınan Tasarım Özü | Elenen / Reddedilen Kısım | Stratocraft Karşılığı (`DOK 4` Mimarisi) |
| :--- | :--- | :--- | :--- |
| **RimWorld** (`ThingDef` + `CompProperties`) | "Vanilla is the First Mod" + derin kalıtım yerine bileşen/özellik kartı kompozisyonu | Runtime `List<ThingComp>` + her kare `virtual CompTick()` | `PhysicalProductCard` (yazarlık şeması) → oyun içi tüm eşya, blok, yapı, canlı ve efektlerin tek veri sözleşmesi |
| **Factorio** (`data.lua` → Flat C++ Structs) | Yükleme fazı (`Card Stage`) ile çalışma zamanı (`Runtime Stage`) arasına sert derleme bariyeri | `string` ID aramaları ve dinamik `Dictionary` erişimi | `ModCardCompiler` → unmanaged, blittable `CompiledProductRecord[]` + `FNV-1a/XXH32 uint RuntimeId` (`0 B/frame`) |
| **Vintage Story** (Domain Assets + Model Creator + Multiblock) | Alan adı öneki, basit kutu/primitif tabanlı dahili editör ve çok-bloklu dünya doğrulaması | UV kaplamalı piksel `PNG` dokular | `[F8]` Oyun İçi Stüdyo + **Color32 LUT Baker** (UV-Free, `256×16` LUT ile `< 16 MB` VRAM garantisi) |
| **Minecraft** (`namespace:id` + Blockbench + Portal/Beacon) | `namespace:path` kalıcı kimliği, gizmo/iskelet ergonomi, kural tabanlı portal/piramit topolojisi | Sabit `1×1×1` blok zorunluluğu ve Java GC nesneleri | `ModContentId` + `TopologicalMultiblockRule` (`FloorPredicate`, `ShellClosureRule`, `CavityBounds`, `VolumeScalingCurve`) |
| **Spore / Besiege / Brick Rigs** (Primitif + Soket + Test Tezgâhı) | `Box/Cylinder/Wedge/Capsule/Sphere` birleştirme, soket snap, otomatik CoM ve stüdyo içi test | Sadece araç/yaratıkla sınırlı editör | `StudioPrimitivePart` + `StudioBoneSocket` + otomatik `CompoundColliderShape` + Stüdyo içi **Canlı Fizik Test Sahnesi** |
| **GMod / S&box / Luanti** (Manifest Sync + Weld + Tombstone) | Sunucu→İstemci mod manifest doğrulaması, fiziksel çivi/kaynak kısıtı, hash güvenliği | Düzensiz global ID çakışmaları | `ModPackageManifest` (SHA-256), Alt Paket 1 fiziksel sabitleme (`Weld/Nail/Anchor`) ve kaldırılan modlar için `ModTombstoneRecord` |
| **MoonSharp / Roslyn Sandbox** (Kota + Whitelist + Sıfır Tahsis) | `AutoYield` komut kotası, beyaz listeli API yüzeyi, güvenli eklenti yürütme | Her karede `Lua.Call()` ile sürekli fizik hesabı | `SandboxedScriptQuota` + olay-bazlı `IPhysicsOverrideHook` + sürekli parametrelerin `CompiledProductRecord` / `EntityPhysicsOverrideState` struct'ına yazılması |

---

## 4. Çıkarım: Tekil Mimari Omurga

Endüstri araştırması tek bir kritik gerçeği kanıtlamaktadır: **Modlanabilirlik sonradan eklenen bir eklenti (plugin) yaması değildir; çekirdek veri boru hattının kendisidir.**
1. Factorio + RimWorld bileşimi bize **"Önce kartı tanımla (Vanilla dahil), sonra düzleştirilmiş unmanaged dizilere derle"** kuralını verir.
2. Vintage Story + Blockbench + Besiege bileşimi, Stratocraft'ın `[F8]` Stüdyosunda **UV-Free Color32 görsel + Compound Collider + Kütle/Eylemsizlik + Soket** dördülünü tek adımda üretmesini sağlar.
3. Minecraft Portal/Beacon topolojisi, sabit prefab yerine **serbest ölçekli fiziksel mekanlar** (fırın, izabe, portal, sunak) yaratmamızı sağlar.
4. Luanti/S&box + MoonSharp/Roslyn sandbox disiplini ise hem **çok oyunculu güvenliğini** hem de **`0 B/frame` / `15.0 ms` kare bütçesini** korur.

Bu sentezin Stratocraft C# kod tabanındaki somut sınıf/struct imzaları, faz bağımlılıkları ve test matrisi [`DOK 4 — Adım Adım Geliştirme Planı`](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) belgesinde tanımlanmıştır.
