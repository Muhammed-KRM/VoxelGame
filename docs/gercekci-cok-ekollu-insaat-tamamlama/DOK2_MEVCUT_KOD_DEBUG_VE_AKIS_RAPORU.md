# 🔍 DOK 2 — Mevcut Kod Debug ve Akış Raporu (`Şu Anki Sistem Satır Satır Nasıl Çalışıyor?`)

> **Doküman Navigasyonu:**
> [DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | **[DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** | [DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

Bu rapor; mevcut kaynak kodun satır satır incelenmesiyle tespit edilen gerçek çağrı zincirlerini, veri yapılarını, sayısal çakışmaları ve kopuk oyun içi bağlantıları **doğrudan dosya ve satır numaralarıyla** belgelemektedir.

---

## 1. Şantiye Alanı Sıvı Taşması, Bağ Limiti (`maxBondsPerPiece`) ve 1. Kat Zemin Tabliyesi Eksikleri (`İP-1`)

### 1.1 `[F2]` Şantiye Zemini Düzlemede `_fluidChunks` Körlüğü

```
[F2] ExecuteHouseStagingPreset() (Stage1InteractivePlayController.cs:14697)
  └─► PrepareConstructionSitePadAndKit() (:13842)
        ├─► _worldChunks taraması (:14062-14088) -> Yalnızca voxel channel-1 okur!
        ├─► _worldChunks pad düzleme (:14095-14123) -> vox[y] = Dirt/Grass/0u
        └─► HATA: _fluidChunks (:164) hiç okunmaz & temizlenmez!
                  Dondurulmuş FluidSimulationSystem bir sonraki tick'te suyu pad üstüne akıtır.
```

- [`Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L164) satırında 16-bit sonlu akışkan simülasyonu `_fluidChunks` (`Dictionary<(int cx, int cz), ushort[]>`) sözlüğünde saklanmaktadır.
- [`PrepareConstructionSitePadAndKit`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L14062-L14124) yalnızca `_worldChunks` içindeki `MaterialIdCatalog.FiniteWaterSurface` / `FiniteLavaSurface` / `FiniteAcidSurface` baytlarını aramakta (`:14078-14084`) ve pad alanı üstündeki (`padTopY + 1 .. clearTop`) `_worldChunks` hücrelerini sıfırlamaktadır (`:14113`).
- `_fluidChunks` içinde yer alan mevcut akışkan düzeyleri sıfırlanmadığı için, dondurulmuş 4 sıvı dosyasına dokunmaya gerek olmaksızın sadece controller içindeki pad hazırlama sırasında `_fluidChunks` temizlenmediğinden şantiye içi su altında kalmaktadır.

### 1.2 `SpawnStagedSchoolHouseFromEmits` İçindeki `maxBondsPerPiece = 12` Sınırı

- [`Stage1RigidTimberBridge.UniversalPhysics.cs`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L2479-L2537) içinde tüm çok-ekollü binalar tek adada bağlanırken şu sabit tanımlıdır:
  - `const float touchPadM = 0.25f;` (`:2479`)
  - `const int maxBondsPerPiece = 12;` (`:2480`)
- İki geçişli bağlama döngüsü (`pass == 0` dikey temas, `pass == 1` yatay temas) sırasında `bondCounts[k] >= maxBondsPerPiece` veya `bondCounts[j] >= maxBondsPerPiece` kontrolü (`:2489`, `:2504-2506`) uygulanmaktadır.
- **Kök Neden:** `ModularBuildingPlanGraph` tarafından üretilen 13 basamaklı merdiven limonlukları, sık döşeme kirişleri ve çok parçalı kalas/tabliye kümelerinde taşıyıcı bir kiriş veya limonluk `touchPadM = 0.25f` yarıçapı içinde **12'den fazla komşuyla** temas ettiğinde, 13. ve sonraki basamaklar veya 2. kat kalasları bağ kotası dolduğu için **bağsız (`0` load-bearing bond)** kalır ve `ReevaluateStaticEquilibrium` (`:2541`) anında dinamik çökme yaşar.

### 1.3 Çelik İskelet, Yığma Çantı ve Taş/Tuğla Ekollerinde `Story == 0` Zemin Eksikliği

| Ekol & Emitör | Mevcut 1. Kat (`Story == 0`) Davranışı | Kod Kanıtı |
| :--- | :--- | :--- |
| **Betonarme (`!steel`)** | Radye temel (`ConcreteFoundationSlab`, `0.24m`, üstü `BaseGroundY`) üretir. | [`ReinforcedConcretePlanEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L311-L376) (`if (!steel && hasOccupiedRoom)`) |
| **Çelik İskelet (`steel == true`)** | `if (!steel)` koşulu nedeniyle `Story == 0` zemin tabliyesi **HİÇ ÜRETİLMEZ**; döşeme yalnızca `story + 1 < StoryCount` (`Story >= 1`) için çağrılır. | [`ReinforcedConcretePlanEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L311), [`L677-L682`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L677-L682) |
| **Yığma Çantı (`LogCabinNotched`)** | `if (hasOccupiedRoom && story >= 1 && story < graph.StoryCount)` nedeniyle 1. katta `FloorPlank` döşeme **HİÇ ÜRETİLMEZ**; ev doğrudan çimen/toprak üstündedir. | [`NotchedLogCabinEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs#L261-L272) |
| **Taş / Tuğla (`StoneMasonry`)** | Aynı şekilde `story >= 1` şartı nedeniyle 1. kat taş/ahşap zemin döşemesi **HİÇ ÜRETİLMEZ**. | [`MasonryPlanEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs#L375-L380) |
| **Sütunlu Kütük (`PostAndFill`)** | `for (int deckStory = 1; deckStory < graph.StoryCount; deckStory++)` — referans olarak yalnızca katlar arası döşeme üretir (`[F2]` kendi harici ahşap zeminini ekler). | [`PostAndFillLogCabinEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs#L2067-L2081) |

---

## 2. Ekoller Arası Geometrik Hatalar ve Sayısal Kök Nedenler (`İP-2`)

### 2.1 `bayBaseY` Aşağı Çekilmesi & Kapı Geçiş Yüksekliği Sıkışması

- Üç ekol emitörünün tamamında `StoryIndex == 0` için duvar taban kotu şu şekilde hesaplanmaktadır:
  - [`ReinforcedConcretePlanEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L583-L590) ve [`L720-L727`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L720-L727)
  - [`NotchedLogCabinEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs#L291-L298)
  - [`MasonryPlanEmitter.cs`](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs#L399-L406)
- Bu bloklar `localGroundY = MathF.Max(Posts[PostIndexA].GroundY, Posts[PostIndexB].GroundY)` değerini `Clamp(localGroundY, BaseGroundY - 1.60f, BaseGroundY + 0.20f)` ile `bayBaseY` yapar.
- Ardından açıklık üst kotu `openTopRelY = 2.26f` (`ReinforcedConcretePlanEmitter.cs:967`, `MasonryPlanEmitter.cs:633`) **doğrudan `bayBaseY` üzerine** eklenir. Eğer arazi köşesinde `GroundY < BaseGroundY` (örneğin temel çukuru/eğim nedeniyle `-0.25m`) ise duvar üst lentosu `BaseGroundY + 2.01m`'ye düşer; 1. kat döşeme kalınlığı/eşik üstünde `1.80m` oyuncu kapsülü için net kapı boşluğu daralır (`HingedDoor` yüksekliği `2.16m`, [`Stage1TimberInteriorController.cs:1555`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L1555)).

### 2.2 Betonarme & Kâgir Lento Üstüne Tam Boy Duvar Bloğu Binmesi (Z-Fighting)

[`ReinforcedConcretePlanEmitter.cs:967-1012`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L967-L1012) satırlarındaki sayısal izleme:
1. `StoryHeightM = 3.10f` ([`CanonicalCarpentrySpec.cs:44`](../../Assets/_Stratocraft/Core/Construction/CanonicalCarpentrySpec.cs#L44)), `CourseHeightM = 0.45f` (`:28`), `WallThicknessM = 0.28f` (`:27`), `openTopRelY = 2.26f` (`:967`).
2. `courseIdx = 5` adımında `relY = 0.225 + 5 * 0.45 = 2.475f`:
   - `inHoleY` (`relY <= 2.26f` -> `2.475 <= 2.26` = **`false`**) olur (`:982`).
   - `:984` satırındaki `if (hasOpening && !emittedLintel && relY >= openTopRelY)` koşulu **`true`** olur ve `EmitReinforcedLintelBeam` (`:1156-1213`) çağrılır:
     - `lintelY = bayBaseY + 2.26f + 0.45f * 0.42f = bayBaseY + 2.449f`, `HalfExtents = (0.14f, lintelLen * 0.5f, 0.2025f)` (`Y` aralığı: `2.2465m .. 2.6515m`, kalınlık: `0.28m`).
   - Hemen ardından `:1004` satırındaki `if (!inHoleY)` bloğuna girilir ve aynı `courseIdx = 5` (`courseY = bayBaseY + 2.475f`, `HalfExtents = (0.14f, lenM * 0.5f, 0.225f)`, `Y` aralığı: `2.250m .. 2.700m`, kalınlık: `0.28m`) üzerinde **boydan boya `MasonryWallBlock` (`EmitCourseSpan`)** üretilir!
3. Sonuç: Betonarme lentonun ön ve arka yüzü (`±0.14m`) ile tuğla duvar bloğunun ön ve arka yüzü (`±0.14m`) birebir eş-düzlemli çakışır (**şiddetli Z-fighting**).
4. Benzer biçimde [`MasonryPlanEmitter.cs:669-749`](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs#L669-L749) içinde `CourseHeightM = 0.33f` ile `k = 7` (`relY = 2.475f >= 2.26f`) adımında hem `EmitFlatStoneLintel` (`:696`, `Y = 2.4085 ± 0.165m`) hem de `EmitRunningBondInterval` (`:738`, `Y = 2.475 ± 0.165m`) aynı duvar kalınlığında (`0.40m`) üst üste biner.

### 2.3 Kat Üstü Sabit Sıra Adımı Nedeniyle Açık Gökyüzü Boşluğu

- [`ReinforcedConcretePlanEmitter.cs:975-978`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L975-L978):
  - `beamHalfH = 0.14f` (`:886`), `storyTopY = storyBaseY + 3.10f` → kiriş alt yüzeyi **`2.960m`** kotundadır.
  - `maxCourseCenterY = 3.10f - 0.14f - 0.45f * 0.35f = 2.8025f`.
  - `courseIdx = 5` (`relY = 2.475f`) üst yüzeyi `2.475 + 0.225 = 2.700m`'de biter.
  - `courseIdx = 6` (`relY = 2.925f > 2.8025f`) döngüye giremez ve atlanır!
  - Sonuç: Duvar üstü (`2.700m`) ile tavan kirişi altı (`2.960m`) arasında tüm bina çevresinde **`0.260m` (26 cm) açık gökyüzü boşluğu** kalır.
- [`NotchedLogCabinEmitter.cs:530-540`](../../Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs#L530-L540):
  - `coursePitch = 0.345f`, `logRadius = 0.18f`, `beamRadius = 0.15f` (`storyTopY - 0.15f = 2.950m`).
  - `maxLogCenterY = 3.10f - 0.15f - 0.18f * 0.72f = 2.8204f`.
  - X ekseni (`staggerY = 0`): son kütük `relY = 0.1728 + 7 * 0.345 = 2.5878f` (üst `2.7678m` → kiriş altına **`0.182m` boşluk**); Z ekseni (`staggerY = 0.1725`): son kütük `relY = 2.7603f` (üst `2.9403m` → `0.010m`). X ve Z duvarları 1. ve 2. kat arasında asimetrik boşluk bırakır.
- [`MasonryPlanEmitter.cs:647-650`](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs#L647-L650):
  - `CourseHeightM = 0.33f`, `beamHalfH = 0.11f` (`kiriş altı = 2.990m`). `k = 8` üstü `2.970m` (`0.02m` boşluk), ancak `bayBaseY < storyBaseY` olduğunda veya kat yüksekliği değiştiğinde kalan boşluk tam `CourseHeightM`'e sığmayıp `0.30m`'ye kadar açılır.

### 2.4 Çatı Tipi Kilidi, `RoofSheathing` Malzeme Zorlaması ve Teras Çıkış Kapağı Eksikliği

- [`ModularBuildingPlanGraph.cs:641-659`](../../Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs#L641-L659): `TrySetBuildingSchool(ReinforcedConcrete)` otomatik olarak `RoofStyle = RoofStylePreset.FlatTerrace;` atamaktadır; [`Stage1TimberBlueprintPlannerController.ParametricArchitect.cs:2853-2859`](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs#L2853-L2859) içindeki `BuildStagedSchoolBlueprint` ise `[F2]` Betonarme/Çelik şablonlarında da `targetRoof = RoofStylePreset.FlatTerrace` seçmektedir.
- [`Stage1RigidTimberBridge.UniversalPhysics.cs:2713-2725`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs#L2713-L2725): `ResolveSchoolEmitPieceSpec` içindeki `PlanElementKind.RoofSheathing` dalı `school == BuildingSchoolPlanKind.ReinforcedConcrete` olduğunda her zaman `RigidTimberPieceKind.ConcreteElement` ve `MaterialIdCatalog.CuredReinforcedConcrete` / `Steel` atamaktadır; bu nedenle Betonarme ev eğimli `Gable`/`Hip` çatıya alınsa bile kiremit (`RoofClayTile`) yerine beton plakalı eğimli çatı üretir.
- [`ReinforcedConcretePlanEmitter.cs:2321-2391`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L2321-L2391): `EmitFlatTerraceConcreteOrSteelRoof` teras tabliyesini tüm `minGx..maxGx`, `minGz..maxGz` hücrelerine döşemekte, merdiven/çatı kapağı (`_stairCutMask`) kontrolü yapmamaktadır (`0.90m` parapet `:2394-2456` çevrelidir ancak teras kapağı çıkışı yoktur).

---

## 3. Kalıp, Donatı, Sıvı Beton, Vibratör & Nurse-Saul Kürlenme Kopuklukları (`İP-3`)

### 3.1 Tek Yüzeyli Kolon Kalıbı ve Tabliye/Temel Donatısı Eksikliği

- [`ReinforcedConcretePlanEmitter.cs:416-460`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L416-L460): Kolon çevresinde `4` taraflı kapalı kalıp kutusu yerine yalnızca `formPos = colXZ + rightW * (colHalfW + FormworkThicknessM * 0.45f)` konumunda **tek 1 adet `FormworkPanel`** üretilmektedir. Kat kirişleri (`:604-657`) ve döşeme plakaları (`:1635-1715`) için ise hiç `FormworkPanel` üretilmemektedir.
- [`ReinforcedConcretePlanEmitter.cs:461-497`](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs#L461-L497): `PlanElementKind.RebarCage` **yalnızca dikey kolonlarda** üretilir. Radye temel (`:311-376`) ve kat/teras döşemeleri (`:1635-1715`, `:2321-2391`) donatı hasırı (`RebarCage`) düğümü olmadan doğrudan `ConcretePourBucket` adımına geçer.

### 3.2 Sıvı Beton Dolum Aşaması Yok & `ToolConcreteVibrator` Çağrılmıyor

- [`Stage1InteractivePlayController.cs:13400-13586`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13400-L13586):
  - `TryPlaceHeldSchoolMaterialOnBlueprintDagRightClick` tek sağ tıkla doğrudan tam boyutlu `ConcreteElement` koyar (`cure01 = 0.05f` veya `0.15f`). `0.25 -> 1.0` sıvı beton dolum yüksekliği veya `[Tab]`/`[Enter]` toplu döküm önizlemesi yoktur.
  - `:13412` satırında `ToolConcreteVibrator` eldeyken tüketim atlanır (`active.Kind != InventoryItemKind.ToolConcreteVibrator`), ancak vibratör işlemi yapılmaz; sadece DAG düğümü inşa edilir!
- [`Stage1RigidTimberBridge.cs:7834-7865`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7834-L7865): `TryApplyConcreteVibratorToPiece(int pieceIdx)` metodu tam implemente edilmiştir (`IsVibratedConcrete` bayrağını açıp `8000.0f` C·sn olgunluk tavanını `%55`'ten `%100`'e çıkarır), ancak **kod tabanının hiçbir yerinde çağrılmamaktadır (`0` caller)**.
- [`TimberStaticEquilibriumSolver.cs:269-286` & `L334-337`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L269-L337): `CanStripArchOrFormworkSafely` ve `CanStripConcreteFormworkOrShoring` (`0.22f` yan kalıp, `0.75f` döşeme dikmesi) fonksiyonları yazılmıştır, fakat **oyun içi `[K]` söküm akışında `0` caller** ile atıl durmaktadır; erken kalıp/dikme sökümü XPBD çökmesini tetiklememektedir.

---

## 4. Kâgir Örme, Hızlı Yardım, Sıva ve Boya Kısıtları (`İP-4` & `İP-5`)

### 4.1 Yalnızca Plan-DAG Tek Tık Kâgir Yerleştirme & Eksik Kemer/Keski Bağlantısı

- [`Stage1InteractivePlayController.cs:13400-13451`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13400-L13451): `TryPlaceHeldSchoolMaterialOnBlueprintDagRightClick` yalnızca `_blueprintPlannerCtrl.TryGetCrosshairReadyDagNode` (`:13402`) eşleştiğinde çalışır. Oyuncu plan dışı serbest duvar örmek istediğinde veya `[Tab]`/`[V]` ile bir tuğla sırası (`running bond`) hayalet önizleyip `[Enter]` ile onaylamak istediğinde hiçbir mekanizma yoktur.
- `ToolMasonChisel`: [`Stage1TimberSiteRigController.cs:2237-2254`](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L2237-L2254) içinde yalnızca `MasonsChiselTable` tezgâhında kontrol edilir; dünya üstünde taş/kemer taşı şekillendirmeye veya serbest yontmaya bağlı değildir.

### 4.2 Sıva Sisteminin Yalnızca `Log` (Silindir) Parçalarına Kilitli Olması & Boya Yokluğu

- [`Stage1RigidTimberBridge.cs:7521-7710`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7521-L7710):
  - `TryApplyInteriorWallPlasterAimed` (`:7542`, `:7565`, `:7605`) ve `TryApplyInteriorWallPlasterNear` (`:7677`) içinde açıkça şu filtre vardır:
    `if (_pieces[idx].Kind != RigidTimberPieceKind.Log || _gablePieceRole[idx] != 0) continue;`
  - Dolayısıyla `RigidTimberPieceKind.MasonryBlock` (Taş/Tuğla/Betonarme dolgu duvar) ve `RigidTimberPieceKind.ConcreteElement` parçaları **hiçbir şekilde sıvanamaz**.
- [`Stage1RigidTimberBridge.cs:10828-10888`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L10828-L10888):
  - `EmitPieceCompleteLocalTriangles` içindeki `_pieceGeometryShapeKind[idx] == 2` (CustomMesh: Ashlar/Arch) ve `== 1` (Box: Brick/Concrete/Plank) dalları `_wallPlasterStage[idx]` değerini tamamen yoksayar.
  - `EmitWallPlasterCoat` (`:7433-7471`) **yalnızca** `else` (silindir kütük) dalında (`:10886`) çağrılmaktadır.
- **Boya Sistemi Eksikliği:** `Stage1RigidTimberBridge` SoA dizilerinde (`:546-561`) `_piecePaintColorId` yoktur. [`StratocraftUberShader.hlsl:654-767`](../../Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl#L654-L767) içinde `Color32.r` `MaterialId` LUT (`256×16`) için kullanılırken `Color32.b` `FacetShade` modülasyonu yapar; `_UsePaletteLUT == 0` veya ek LUT / tint satırı olmadan boya rengi taşınamaz.
- [`Stage1TimberInteriorController.cs:1630-1673`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs#L1630-L1673): `SpawnStagedSchoolFixtures` Aşama 9-10'da mobilya ve `MortarMixingTrough` yerleştirir, ancak çok-ekollü ev duvarlarına sıva (`WallPlasterStage`) ve boya uygulamaz.

---

## 5. Kopuk İstasyonlar, Aletler, Lojistik ve Save/Load Eksikleri (`İP-6` & `İP-7`)

### 5.1 `OnBuildArchitecturalStationAction` Abonesizliği (Kopuk 3+1 İstasyon)

- [`Stage1SurvivalRecipeBookUi.cs:157`](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs#L157) satırında `public Action<ArchitecturalStationType>? OnBuildArchitecturalStationAction;` tanımlıdır.
- Aynı dosyada [`L955-L974`](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs#L955-L974) (`MasonryKiln`), [`L996-L1015`](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs#L996-L1015) (`MasonsChiselTable`) ve [`L1017-L1036`](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs#L1017-L1036) (`SteelRebarBench`) düğmeleri `OnBuildArchitecturalStationAction != null` ise `"Kur"`, `null` ise `"Rehbere Git"` olarak çizilir.
- [`Stage1InteractivePlayController.cs:11653-L11763`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11653-L11763) içinde `OnBlueprintToolAction`, `OnSiteOrFixtureAction`, `OnValidateMindClusterAction`, `OnSelectSawhorseRecipeAction`, `OnOpenAdvanced9SchoolMenuAction` bağlanmıştır; ancak **`OnBuildArchitecturalStationAction` hiç bağlanmamıştır (`null`)**!
- Bu nedenle [`Stage1TimberSiteRigController.cs:946-1006`](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L946-L1006) içindeki `TryBuildArchitecturalStation` ile [`SiteStationAndPileRegistry`](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L82-L712) (ve Windmill klinker öğütme `L649-L675`) oyun içinde erişilemez durumdadır.

### 5.2 Bağlanmamış Aletler (`ChinkingMossClay`, `SteelGuyWireBrace`, `ToolTorqueWrench`)

| Envanter Öğesi | Mevcut Durum | Eksik Bağlantı |
| :--- | :--- | :--- |
| **`ChinkingMossClay`** | `[F2]` kitiyle hotbar'a verilir ([`Stage1InteractivePlayController.cs:13974`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13974)), tooltip'te `[Sol Tık]` yazar; ancak `PieceCarpentryProfile.ChinkedSeamMask` ([`RigidTimberTypes.cs:98`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs#L98)) hiçbir tıklama işleyicisinden tetiklenmez. | Sol/sağ tıkta kütük derzlerine uygulama & termal yalıtım artışı. |
| **`SteelGuyWireBrace`** | Katalogda ve `StructuralElementRole.SteelGuyWireBrace` enum'unda vardır; `Stage1InteractivePlayController` içinde yerleştirme veya `[K]`/`[Shift+E]` iade işleyicisi yoktur. | `SteelHColumn` üzerine geçici gergi kurulumu + `SteelXBrace` sonrası `%100` iade. |
| **`ToolTorqueWrench`** | [`Stage1InteractivePlayController.cs:13412`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L13412) yalnızca tüketimi atlar; bulonları `Snug-Tight` -> `Tam Tork` durumuna geçiren bir bridge metodu yoktur. | Çelik kolon/kiriş/X-çapraz üzerinde tork kilitleme + ses/geri bildirim. |

### 5.3 Vinç (`PulleyCraneKit`), El Arabası ve Binary Save/Load v2 Kayıpları

- **Vinç Sınırı ([`Stage1TimberSiteRigController.cs:760-763`, `L841-L905`, `L1347-L1460`](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs#L1347-L1460)):** `SiteRigInstance` yalnızca `HasLoadedLog`, `LoadedLogLengthM`, `LoadedLogDiamM`, `LoadedWoodMat` tutar. `TryInteractWithRig` yalnızca `logCartCtrl` / `collapseBridge` / `rigidTimberBridge` üzerinden kütük yükler; beton kovası, tuğla paleti, donatı demeti veya çelik H-kiriş kaldıramaz.
- **El Arabası Sınırı ([`Stage1WheelbarrowController.cs:56-85`](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs#L56-L85)):** `IsStorableInWheelbarrow` yalnızca ilkel hammaddeler ve `TimberPlank` içerir; `FreshConcreteBucket`, `MortarBucket`, `FiredBrick`, `AshlarBlock`, `RoofTile`, `PortlandCementBag`, `SteelRebarBundle`, `PlywoodSheathingPanel`, `TelescopicShoringProp`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SteelAnchorBoltSet` ve `ChinkingMossClay` kasaya konamaz.
- **Binary Save/Load Veri Kaybı ([`Stage1RigidTimberBridge.cs:11850`, `L12210-L12607`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L12210-L12607)):**
  - `BinaryFormatVersion = 2` (`:11850`).
  - `WriteBinaryState` (`:12302-12308`) yalnızca `_pieceMaterialIds`, `_gablePieceRole`, `_gableWattleState`, `_wallPlasterStage`, `_wallPlasterCure01`, `_interiorRoleFlags`, `_plankStripCount` yazar; **`_pieceRole`, `_pieceMortarType`, `_pieceCureRatio01`, `_pieceMaturityDegSec`, `_pieceTempFlags` alanlarını HİÇ YAZMAZ**.
  - `ReadBinaryState` (`:12510`) ise `ResetPieceStructuralMetadataSlot(i)` (`:660-667`) çağırarak tüm parçaların yapısal rolünü `0`, harcını `None (0)`, kür oranını `1.0f` ve geçici destek/vibrasyon bayraklarını `0` olarak **sıfırlar**! Yani ıslak beton, erken kalıp, harç türü ve Nurse-Saul olgunluğu save/load sonrasında tamamen kaybolmaktadır.
