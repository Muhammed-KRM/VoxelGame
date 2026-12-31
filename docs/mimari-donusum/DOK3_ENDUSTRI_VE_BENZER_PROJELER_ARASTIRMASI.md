# DOK3 — Endüstri, Benzer Projeler ve Literatür Araştırması

> **Belge Seti (4'lü Mimari Dönüşüm Standardı):**
> - **DOK1:** [Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **DOK2:** [Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **DOK3 (Bu Belge):** [Endüstri, Benzer Projeler ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4:** [Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

> **Doğrulama Notu:** Bu dokümandaki tüm resmi kaynak bağlantıları ve teknik davranışlar doğrudan web araştırması ve canlı HTTP 200 tarayıcı doğrulaması ile teyit edilmiştir.

---

## 1. Veri-Odaklı Tek Doğruluk Kaynağı (SSOT) Mimarileri

[DOK2 §3](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) raporunda tespit edilen **`85` adet `switch (InventoryItemKind)`** (`78` sessiz `default:`), `3` paralel eşya tablosu (`InventoryItemKind`, `CanonicalInventoryItemIds`, `ItemVisualCatalogRegistry`) ve **Bug #2 (`QuicklimePowder`)** gibi tutarsızlıklar, büyük ölçekli sandbox/hayatta kalma oyunlarının hepsinin ilk yıllarda yaşadığı ve **veri-odaklı tek katalog (SSOT)** mimarisiyle kesin olarak çözdüğü klasik bir problemdir.

### 1.1 Factorio — 3 Aşamalı Yaşam Döngüsü ve Salt-Okunur `prototypes`

- **Resmi Kaynaklar (HTTP 200 Doğrulandı):**
  - Factorio Lua API Data Lifecycle: `https://lua-api.factorio.com/latest/auxiliary/data-lifecycle.html`
  - Factorio `LuaPrototypes`: `https://lua-api.factorio.com/latest/classes/LuaPrototypes.html`
  - Factorio Wiki `Data.raw`: `https://wiki.factorio.com/Data.raw`
- **Mimari Model:**
  1. **Settings Aşaması (`settings.lua`):** Başlangıç yapılandırma değerleri dondurulur.
  2. **Data / Prototype Aşaması (`data.lua` -> `data-updates.lua` -> `data-final-fixes.lua`):** Tüm oyun nesneleri (eşya, tarif, makine, sıvı, teknoloji) tek `data.raw[type][name]` tablosunda birleştirilir, doğrulanır ve motor tarafından **dondurulur**. Bu aşamanın sonunda paylaşılan Lua durumu tamamen yok edilir.
  3. **Control / Runtime Aşaması (`control.lua`):** Oyun döngüsünde `data` veya `data.raw` artık **yoktur**; çalışma zamanı yalnızca salt-okunur `prototypes` tablosunu okur, değişen simülasyon durumunu ise ayrı `storage` ve `script.on_event` katmanında tutar.
- **Stratocraft Uyarlaması:** `MasterItemRegistry` açılışta tüm `173` eşyayı tek `MasterItemDefinition[]` dizisinde toplar, eksik/çelişkili alanları doğrulayıp `Freeze()` ile kilitler. Runtime katmanları (UI, kucak görseli, ağırlık, carry politikası, zanaat) bu tabloyu yalnızca `O(1)` salt-okunur okur; paralel sabit kopyaları silinir.

### 1.2 RimWorld — `DefDatabase<T>`, `ThingDef`, `CompProperties` + `ThingComp` ve `ErrorCheckAllDefs`

- **Resmi Kaynaklar (HTTP 200 Doğrulandı):**
  - RimWorld Defs: `https://rimworldwiki.com/wiki/Modding_Tutorials/Defs`
  - Linking XML & C# (`[DefOf]`): `https://rimworldwiki.com/wiki/Modding_Tutorials/Linking_XML_and_C`
  - `ThingComp` Bileşimi: `https://rimworldwiki.com/wiki/Modding_Tutorials/ThingComp`
  - Startup Pipeline: `https://rimworldwiki.com/wiki/Modding_Tutorials/Application_Startup`
- **Mimari Model:**
  - `PlayDataLoader.LoadAllPlayData` çok aşamalı yükleme hattı çalıştırır: XML/veri yükleme -> `DefGenerator` (türetilmiş tanımlar) -> `DirectXmlCrossRefLoader` (çapraz referans çözümleme) -> `[DefOf]` statik C# bağlama -> **`ErrorCheckAllDefs`** (eksik referans, geçersiz değer veya yapılandırma hatasını daha oyun açılmadan yakalar).
  - Statik tanım (`ThingDef`) ile çalışma zamanı davranışı (`ThingComp`) ayrılır: `ThingDef` üzerinde `List<CompProperties>` tutulur ve her `CompProperties` kendi `compClass` sınıfıyla eşleşir; `ConfigErrors(ThingDef)` metodu her bileşenin kendi değişmezlerini (invariants) denetlemesini sağlar. Kayıt/yükleme `PostExposeData` (`Scribe_Values`) ile kapsüllenir.
- **Stratocraft Uyarlaması:** `Stage1TimberSiteRigController.cs` (`10.996` satır) içindeki devasa `if (kind == 3)` istasyon dallanmaları yerine her istasyon (ör. `ClampKilnFsm`, `BrickMoldFsm`, `BrickDryingRackFsm`) kendi `StationDefinition` + `IStationStateMachine` bileşenine ayrılır; `MasterItemRegistry.ValidateAll()` + `ArchitectureFitnessTests`, RimWorld'ün `ErrorCheckAllDefs` bekçisi gibi çalışır.

### 1.3 Vintage Story — `CollectibleObject`, `CollectibleBehavior` ve `Prompt == Action` Birliği

- **Resmi Kaynaklar (HTTP 200 Doğrulandı):**
  - Vintage Story Asset System: `https://wiki.vintagestory.at/Modding:Asset_System`
  - ItemTypes: `https://wiki.vintagestory.at/Modding:Asset_Type_-_ItemTypes`
  - Collectible Behaviors: `https://wiki.vintagestory.at/Modding:Collectible_Behaviors`
  - API `CollectibleObject`: `https://apidocs.vintagestory.at/api/Vintagestory.API.Common.CollectibleObject.html`
  - API `CollectibleBehavior`: `https://apidocs.vintagestory.at/api/Vintagestory.API.Common.CollectibleBehavior.html`
- **Mimari Model:**
  - Eşya ve bloklar `CollectibleObject : RegistryObject` ortak tabanından türer; JSON varlıkları (`assets/<domain>/itemtypes|blocktypes|patches|recipes`) üzerinde `Tags`/`TagSets` ve `CollectibleBehavior[]` (`GroundStorable`, `Tool`, `Burnable` vb.; bloklar için `BlockBehavior`) birleştirilir.
  - **Kritik Ders (`Prompt == Action`):** Vintage Story'de hem HUD etkileşim ipucu (`GetHeldInteractionHelp` -> `WorldInteraction[]`) hem de gerçek etkileşim çalıştırıcısı (`OnHeldInteractStart` / `Step` / `Stop`) **aynı davranış sınıfı içinde** yaşar. Böylece oyuncuya gösterilen etkileşim rozeti ile gerçekte çalışan kodun ayrışması yapısal olarak önlenir.

### 1.4 Karşılaştırmalı SSOT Matrisi

| Özellik / Boyut | Factorio | RimWorld | Vintage Story | Stratocraft Hedef Mimarisi |
| :--- | :--- | :--- | :--- | :--- |
| **Tek Kaynak Deposu** | `data.raw` -> dondurulmuş `prototypes` | `DefDatabase<T>` + `ThingDef` | `RegistryObject` / `CollectibleObject` | `MasterItemRegistry.Freeze()` (`MasterItemDefinition[]`) |
| **Açılış Doğrulaması** | Prototype aşaması şema doğrulaması | `ErrorCheckAllDefs` + `ConfigErrors` | Asset yükleme & tag şeması | `MasterItemRegistry.ValidateAll()` + `.NET 10` `ArchitectureFitnessTests` |
| **Davranış Bileşimi** | Prototype tipi + `script.on_event` | `CompProperties` -> `ThingComp` | `CollectibleBehavior[]` / `BlockBehavior[]` | `IStationStateMachine` + `IWorldInteractable` |
| **HUD == Aksiyon Garantisi** | Prototip bayraklarından türetilen UI | `Gizmo` / `FloatMenuOption` tek üretici | `GetHeldInteractionHelp` + `OnHeldInteractStart` | Tek `IWorldInteractable.Evaluate()` -> `InteractionDecisionSet` |
| **0-GC / C# Uyumu** | C++ motor + Lua sınırları | C# (GC tahsisli) | C# (GC tahsisli) | Saf C# `readonly struct` + sabit tamponlu `0 B/kare` tasarım |

---

## 2. Unity 6 Modüler Monolit ve Bounded Context (`.asmdef`)

- **Resmi Kaynaklar (HTTP 200 Doğrulandı):**
  - Unity 6.7 Assembly Definition Files: `https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/assembly-definition-files`
  - Assembly Definitions Intro: `https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/assembly-definitions-intro`
  - Assembly Definitions Referencing: `https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/assembly-definitions-referencing`
- **Endüstri Pratiği:**
  1. **Derleme Anında Döngü Engeli:** Unity `.asmdef` dosyaları döngüsel referansı daha editör derleme aşamasında kesin olarak reddeder; bu, mimari sınırları "sözlü kural" olmaktan çıkarıp derleyici yasasına dönüştürür.
  2. **`Contracts` / `Implementation` Ayrımı:** Modüller birbirinin iç uygulamasına değil, salt sözleşme katmanına (`Stratocraft.Contracts`) bağımlı olur. Yatay domain modülleri (`Interaction`, `Stations`, `Construction`) birbirine referans vermez; ters yönlü bildirimler C# event veya arayüz geri çağrılarıyla taşınır.
  3. **`noEngineReferences: true` ve `Auto Referenced: false`:** Saf domain/sözleşme assembly'lerinde `noEngineReferences: true` açılarak `UnityEngine` / `MonoBehaviour` / `PlayerPrefs` / `Input` sızıntısı derleyici tarafından imkânsız hale getirilir. `Auto Referenced: false` ile gereksiz assembly görünürlüğü engellenir; birim testleri için `internal` + `[assembly: InternalsVisibleTo("Stratocraft.Tests.EditMode")]` ve `Use GUIDs` (yeniden adlandırma dayanıklılığı) kullanılır.
  4. **Vertical Slice Klasörleme:** Yeni modüllerde teknik katman (ör. tüm `Manager`'lar bir yerde) yerine özellik/dilim klasörleme (`Slices/ClampKiln/`, `Slices/BrickMold/`, `Slices/FoundationExcavation/`) benimsenir; böylece tek bir mekanikle ilgili FSM, veri ve testler birbirine yakın kalır.

---

## 3. Affordance + Command (`Prompt == Action`) ve Tek Hakemli `InteractionRouter`

- **Endüstri Sorunu:** Oyunlarda HUD ipucu kodunun ayrı bir `OnGUI`/UI fonksiyonunda, gerçek aksiyon kodunun ise başka bir `Update`/`HandleInteract` fonksiyonunda yazılması, kaçınılmaz olarak "rozet başka şey söylüyor, tuş başka şey yapıyor" hatasına (Stratocraft **Bug #1**) yol açar.
- **Affordance + Command Deseni:**
  - Hedef nesne (`IWorldInteractable`) kendi durumunun tek otoritesidir.
  - `Evaluate(in InteractionContext ctx, ref InteractionDecisionSet decisions)` çağrısı, hedef nesnenin o anki durumu + oyuncunun elindeki yük (`PhysicalCarryState` / `SelectedItem`) + aktif tuş değiştiricileri üzerinden **hem HUD rozetini** (`Category`, `Glyph`, `KeyBadge`, `ShortLabel`, `PriorityRank`, `IsBlocked`) **hem de çalıştırılacak komut kimliğini** (`CommandId`, `RequiresHold`, `RequiredKey`) tek struct içinde üretir.
  - `InteractionRouter` tek sensör (`SingleCrosshairRaycaster`, `DEC-01`) + tek girdi hakemi (`E/Shift+E/K/G/X/Q/R`) olarak çalışır; oyuncunun bastığı tuşa karşılık gelen `InteractionDecision` kaydını doğrudan hedefin `Execute()` metoduna gönderir.
  - **Yapısal Kazanç:** `IsBlocked == true` olan bir karar `Execute()` tarafından da aynı nedenle reddedilir; HUD'da görünen her aktif rozet gerçekte birebir aynı komut yolunu tetikler.

---

## 4. AI-Dostu ve Regresyon-Dirençli Mimari Bekçiler

Büyük ve birden çok ajanın/geliştiricinin paralel çalıştığı kod tabanlarında mimari çürüme (architectural drift) yalnızca kod incelemesiyle önlenemez; **otomatik çalıştırılabilir mimari uygunluk testleri (Architecture Fitness Functions)** gerekir.

- **Resmi Kaynaklar (HTTP 200 Doğrulandı):**
  - NetArchTest: `https://github.com/BenMorris/NetArchTest` (`Policy.Define`, `ICustomRule`, fluent mimari kurallar)
  - ArchUnitNET: `https://github.com/TNG/ArchUnitNET` (Mono.Cecil IL/bytecode analizi, `TngTech.ArchUnitNET.NUnit`, `NotDependOnAny`, `NotCallAny`)
- **Stratocraft İçin 4 Katmanlı Bekçi Stratejisi:**
  1. **Sıfır Harici Bağımlılıklı Fitness Testleri (`.NET 10` + Unity EditMode):** `Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` zaten tüm `Assets/_Stratocraft/**/*.cs` dosyalarını `.NET 10` + `NUnit 4.2.2` altında derlediği için, `ArchitectureFitnessTests` içinde:
     - `.asmdef` JSON DAG doğrulaması (döngü = `0`, yasak referans = `0`, `Contracts` `noEngineReferences == true`),
     - Reflection tabanlı `Enum.GetValues<T>()` tamlık testleri (`InventoryItemKind`, `StructuralPieceKind`, `ArchitecturalStationType`),
     - Kaynak dosya tarama kuralları (`PlayerPrefs.` = `0`, yeni `Input.GetKeyDown(E/K/G/X/Q)` = `0`, `3.2f` mesafe fallback = `0`, `supportCount >= 1` bypass = `0`),
     ek bir NuGet paketi veya IL aracına bağımlı olmadan hem `dotnet test` hem Unity EditMode içinde milisaniyeler içinde koşar. (İhtiyaç halinde `ArchUnitNET` ileride standalone `.NET 10` projesine IL çağrı grafiği kontrolü için kolayca eklenebilir.)
  2. **Tek Yönlü Mandal (Ratchet):** Eski monolitik dosyaların satır sayıları ve `switch (InventoryItemKind)` / `PlayerPrefs` sayımları `Tools/DevGuards/ratchet-baseline.json` içinde tavan olarak kilitlenir. Her PR/commit tavanın altında kalmak zorundadır; refaktör ilerledikçe tavan yalnızca aşağı çekilir.
  3. **0-GC `ActionTrace` (Olay-Bazlı Gözlemlenebilirlik):** Sabit boyutlu (`1024` slot) bir ring buffer içinde her etkileşimin giriş-karar-sonuç struct'ı `0 B/kare` tahsisle tutulur ve arka planda `telemetry_logs.db` `action_traces` tablosuna yazılır. PlayMode QA hatalarında "tam olarak ne oldu?" sorusu tahmin yerine kesin iz kaydıyla yanıtlanır.

---

## 5. Voxel-Direct Structural Physics ve Koşulsuz Çökme

[DOK2 §8 Bug #6](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) raporunda görüldüğü üzere, bir voxel kazıldığında async chunk `MeshCollider` bake henüz bitmediği için `Physics.Raycast` eski (bayat) zemin yüzeyini döndürmektedir. Endüstride voxel + yıkım tabanlı oyunlar bu problemi 4 kanıtlanmış yöntemle çözer:

1. **Amanatides & Woo (1987) — 3D Voxel DDA (*A Fast Voxel Traversal Algorithm for Ray Tracing*):** Fizik motorunun gecikmeli `MeshCollider` üçgen ağını beklemek yerine ışın doğrudan ayrık 3B voxel dizisinde tamsayı ızgara adımlarıyla (`tMaxX/Y/Z`, `tDeltaX/Y/Z`) yürütülür. Voxel silindiği mikrosaniyede zemin sorgusu anında `air (0)` görür — sıfır gecikme, sıfır bayat collider!
2. **Valheim — Temel Düğümlerinden BFS ve Materyal Adım-Azalma:** Zemine temas eden gerçek temel düğümleri `anchor` kabul edilir; destek grafı yalnızca fiziksel temaslı düğümlerden yukarı doğru BFS ile yayılır.
3. **7 Days to Die — `Mass` vs `MaxLoad` Kapasite ve Alt Destek Kaybı:** Her bloğun taşıyabileceği yanal/düşey yük (`Floor(MaxLoad / Mass)`) sınırlıdır; alt destek boşaldığında üstteki ağır kütle gecikmeden çöker.
4. **Teardown — Temel Ankradan BFS/Flood-Fill + Yüzen Adaların Koşulsuz Koparılması:** Bağlantı bileşeni içinde zemine bağlı gerçek ankraj sayısı **`0`** ise (ulaşılamayan yüzen ada), hiçbir özel boyut/sayı bypass'ına bakılmaksızın tüm ada anında dinamik rijit gövdeye ayrılır; hareketsiz enkaz `sleeping physics` ile uykuya geçirilir ve toplu kontrolle bütçe korunur.

- **Stratocraft Uyarlaması:**
  - `IWorldVoxelReader` (doğrudan voxel dizisi + 3D DDA + çok noktalı taban ızgarası) `TryRaycastRenderedTerrainY`'nin yerini alır.
  - Yassı radye temel plakları dahil her `StaticAnchored` parça altındaki katı voxel oranını doğrudan okur; altı kazılan radye plak `Flags & 2` bayrağını derhal kaybeder.
  - `TimberStaticEquilibriumSolver` içinde `supportCount == 0` koşulu **koşulsuz çökme** tetikler (Teardown kuralı); `1.10 m` çevre temel perdesi açık `StructuralPieceKind.ConcreteStemWall` rolüyle tanınır.

---

## 6. Strangler Fig (Kodu Bozmadan Kademeli Geçiş) Deseni

`331.570` satırlık canlı ve çalışan bir Unity projesinde "her şeyi silip sıfırdan yazma" (*Big-Bang Rewrite*) yüksek kırılma riski taşır. Martin Fowler'ın **Strangler Fig** deseni ve Michael Feathers'ın **Seam (Dikiş)** yaklaşımı bu dönüşümün temel uygulama stratejisidir:

1. **Dilimi Seç:** Tüm oyunu değil, bağımsız bir bounded context'i seç (sırasıyla: `Contracts` -> `Items` -> `Interaction` -> `Stations` -> `Construction` -> `Presentation`).
2. **Dikiş (`Seam`) ve `Contracts` Arayüzünü Kur:** Monolitin çağırdığı noktaya ince bir arayüz/facade yerleştir.
3. **Yeni Dilimi Saf C# + `.asmdef` + Testle Kilitle:** Yeni modülü `.NET 10` ve Unity EditMode testleriyle `%100` doğrula.
4. **Trafiği Yeni Yola Yönlendir & Canlı Doğrula:** Monolitteki çağrı noktasını yeni modüle bağla, PlayMode + `[F2]` ile doğrula.
5. **Eski Yolu Kesinlikle Sil (`delete-old-path`):** Yeni yol doğrulandıktan sonra eski paralel kodu, eski `switch` dallarını ve eski bayrakları **aynı faz içinde tamamen sil** ve Ratchet tavanını aşağı çek. Böylece "zombi çift yol" asla birikmez.
