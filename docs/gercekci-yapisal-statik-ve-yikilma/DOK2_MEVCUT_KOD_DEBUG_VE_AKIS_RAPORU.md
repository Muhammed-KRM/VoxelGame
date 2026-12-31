# DOK2 — Mevcut Kod Debug ve Akış Raporu: Sistem Şu An Nasıl Çalışıyor ve Neden Hata Veriyor?

> **Doküman Seti Gezinme:** [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | **[DOK2: Mevcut Kod Debug & Akış](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)** | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | [DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## 1. Anlaşılır Özet: Mevcut Sistem Neden "Mekanik Yama" Gibi Hissettiriyor?

Mevcut statik denge sistemi, bir binayı tek bir fiziksel çerçeve olarak çözmek yerine, yıllar içinde üst üste eklenmiş **5 ayrı kural listesi (sezgisel geçiş)** şeklinde çalışmaktadır. Gerçek bir kuvvet ve moment dengesi ($\sum \vec{F} = 0$, $\sum \vec{M} = 0$) hesaplanmadığı için, sistem bir senaryoyu yamarken başka bir senaryoda açık vermektedir:

1. **Döşeme ve kirişler sadece "iki eksenden birinde destek var mı?" diye bakıyor:** Ön cephe tamamen yıkılsa bile arka taraftaki kolonlar X ekseninde geniş bir aralık kapladığı için sistem 1. kat döşemesini "sağlam" ilan ediyor; bu da üstteki 2 katın ön cephesini havada asılı bırakıyor.
2. **Ağırlık aşağı aktarılırken kütle kayboluyor ve yatay kirişler yük taşımıyor:** Altında tek destek kalan bir parçanın ağırlığının `%45`'i hesapta yok oluyor; yatay kirişler birbirine moment veya kesme kuvveti aktarmıyor.
3. **Temel çukuru kazılıyor ama hiç geri doldurulmuyor:** Bina temeli için etrafa `+0.35 m` çalışma paylı `-1.60 m` çukur açılıyor; inşaat bitince bu hendeği kapatan hiçbir kod olmadığı için hem evin etrafında hendek kalıyor hem de subasman altı boş kaldığı için şömine düşüyor.
4. **Şömine bacası binanın parçası değil, sonradan konulan bir mobilya:** Zeminle veya çatıyla hiçbir yapısal bağı yok; altındaki subasman `6 cm` aşağıda kalınca devrilme tetikleniyor ve `32°` yana yatıp çatıya saplanmış halde donup kalıyor.
5. **Kazı ve patlama yolları çökme sistemini çağırmıyor:** Şantiye düzleme, temel kazısı ve TNT patlaması arazi bloklarını doğrudan sıfırlıyor ama "üstte havada kalan parça oldu mu?" diye kontrol etmiyor.

Aşağıdaki bölümlerde her bir sorunun sıfır-tahminli, doğrudan kaynak kod satır numaralarına dayalı teknik akış analizi yer almaktadır.

---

## 2. `TimberStaticEquilibriumSolver.cs` Mevcut Akış ve HATA-3 (Uçan Ön Cephe) Kök Nedenleri

### 2.1 Mevcut 5 Sıralı Sezgisel Geçişin Akışı

Kaynak: `Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs:854-2320`

Mevcut çözücüde 3B Çerçeve Rijitlik Matrisi ($K u = f$, 6-DOF eksenel + kesme + burulma + eğilme) **yoktur**. `Stage1RigidTimberBridge.ReevaluateStaticEquilibrium` (`Stage1RigidTimberBridge.cs:11066-11220`) tarafından çağrıldığında sırasıyla şu 5 adımı işletir:

1. **Adım 1–2 — Ground-Anchor BFS (`satir 1174-1275`):**
   - `(p.Flags & 2) != 0` (`FlagGroundedAnchor`) veya `SoilEmbedProfile.EmbedDepthM > 0.08f` olan parçalardan başlayarak `CornerBond4Interface` (`IsActive != 0`, `IntactCornerCount() > 0`, `LoadRole == LoadBearingVerticalOrSeat`) üzerinden graf erişilebilirliği (`visited[i] = 1`) işaretler.
   - Yalnızca `MasonryBlock -> MasonryBlock` geçişinde `0.24 m` (`MasonryMaxOverhangCapM`, `satir 137, 1266`) taşma sınırı ve `curIsDeckLeaf` (`Plank`/`RoofSheathing`/`SteelDeck`/yatay `ConcreteSlab`) için kendinden alttaki (`Position.Y < cur.Position.Y - 0.08f`, `satir 1231`) elemanı yukarıdan asılı tutmama kuralı vardır.
   - **Kritik Eksik:** Betonarme/çelik kiriş, döşeme ve üst kat kolonlarında BFS aşamasında **hiçbir konsol veya eğilme momenti sınırı yoktur**.
2. **Adım 3b — Ada Bazlı Tekil 2B Konveks Zarf (`ComputeConvexHull2D`, `satir 1347-1618`, `2471-2533`):**
   - Tüm yapıyı tek bir rijit blok varsayar. Temel altlıkları (`IsFoundationSlabOrStemBase`, `satir 1402, 4065-4082`) kendi başlarına zarf üretmez; üstlerindeki canlı düşey taşıyıcılar (`Position.Y > baseTopY + 0.05f`, `satir 1424`) `supportPts` dizisine eklenir.
   - Üst yapı kütle merkezi `superCom` (`XZ`), `hullPts` dışına `hullOverturnTol34 = 0.35 m` (2 destek: `0.45 m`, 1 destek: `0.75 m`, `satir 1503-1505`) taşmadıkça devrilme tetiklenmez.
3. **Adım 3.5 — Yerel Geometri Kontrolü (`B.5a`, `satir 1623-1760`):**
   - Yatay `ConcreteElement` kirişlerde `CollectSortedLowerSupportProjections` (`satir 3774-3867`) ile alt destek izdüşümü arar (`ConcreteCantileverLimitStandardM = 1.40 m`, `Designed = 1.80 m`, `ConcreteBeamSpanLimitStandardM = 4.20 m`, `Thick = 6.40 m`, `satir 140-143`).
4. **Adım 4 — Yukarıdan Aşağıya Skaler Kütle Birikimi (`satir 1773-1825`):**
   - Parçaları `Y` yüksekliğine göre azalan sırada dizer (`SortIndicesByPositionYDescending`, `satir 1796`) ve `accumLoadKg[lower] += accumLoadKg[upper] * factor` uygular.
   - **Kütle Korunumu Hatası (`satir 1803`):** `double factor = dc <= 1 ? 0.55 : (1.0 / dc);` — Altında tek destek (`dc == 1`) kalan elemanın kütlesinin **`%45`'i hesapta yok olur**! İki veya daha fazla destek (`dc >= 2`) varken ise mesnet uzaklığına/eksantrikliğe bakmadan eşit (`1 / dc`) böler; kaldıraç/moment reaksiyonu ($\sum M = 0$) yoktur.
   - **Yatay Yük Aktarımı Kesiği (`TryResolveDownwardLoadPair`, `satir 3167-3195`):** `MathF.Abs(dy) <= 0.12f` olan eş-kotlu yatay kiriş-kiriş düğümlerinde `return false` döner; konsol ucundaki yük yatay hatıl üzerinden arka kolona moment veya düşey reaksiyon olarak **aktarılmaz**.
5. **Adım 4b — Eleman Bazlı İzole Kapasite Testleri (`satir 1862-2185`):**
   - Ahşap kiriş `wL^2/8` (`satir 1877`), ahşap gömülü direk `SoilEmbedmentEvaluator` (`satir 1905`), yatay beton kiriş `B.5b` (`satir 1932-2035`), yatay beton plak `B.6` (`satir 2038-2113`), kalan `ConcreteColumn`/`SteelHColumn`/`MasonryBlock` ise `EvaluateMasonryPieceStability` (`satir 2154`, `454-538`) ile tek başına test edilir.

### 2.2 HATA-3'ün (Zemin Ön Cephe Yıkılınca Üst 2 Katın Havada Asılı Kalması) 4 Kesin Kök Nedeni

`FamilyHouse2Story` (`Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs:1563-1590`) `6.40 m x 6.40 m` (`4x4` hücre) boyutundadır. `ChooseBalancedRcBayStepCells(4, 4) -> 2` (`ReinforcedConcretePlanEmitter.cs:4482`) nedeniyle **`3x3` kolon ızgarası (`z = -3.20 m` ön, `z = 0.00 m` orta, `z = +3.20 m` arka)** ve `5.20 m x 6.80 m` birleştirilmiş monolitik `ConcreteSlabDeck` (`MaxMergedSlabShortAxisCells = 5`, `ReinforcedConcretePlanEmitter.cs:56, 7463-7590`) üretir. Zemin ön cephe (`z = -3.20 m`) yıkıldığında üst 2 katın uçmasının 4 zincirleme kök nedeni şudur:

1. **Kök Neden #1 — `B.6` 1B Eksen İzdüşümü `OR` Kısa-Devresi (`TimberStaticEquilibriumSolver.cs:2065-2101` & `3959-4021`):**
   - `CollectSlabSupportsBiaxial` (`satir 3959-4021`), `5.20 m x 6.80 m` 1. kat `ConcreteSlabDeck` altındaki destekleri `Z` koordinatını unutarak 1B `slabProjX` dizisine ve `X` koordinatını unutarak 1B `slabProjZ` dizisine izdüşürür.
   - Ön cephe (`z = -3.20 m`) tamamen yok edilse bile, arkada (`z = 0.00 m` ve `z = +3.20 m`) `x = -3.20 m, 0.00 m, +1.60 m/+3.20 m` kolonları durduğu için 1B `slabProjX` ekseni `[-3.40 m .. +1.80 m]` aralığını dolu sanır -> `leftCantX = 0`, `rightCantX = 0`, `maxGapX = 3.20 m <= 4.20 m` -> **`oneWayXOk = true` (`satir 2081`)**!
   - Ardından **`satir 2099`: `else if (!(oneWayXOk || oneWayZOk))`** koşulu `oneWayXOk == true` olduğu için **atlanır**; böylece `Z` eksenindeki **`maxCantZ = 3.40 m > 1.40 m` (`cantLim`) konsol taşması ve `mEdCantZ` eğilme momenti hiç kontrol edilmez!**
   - Üstelik **`satir 2085`: `ComputeConvexHull2D(slabSupPts, supPtsCount, slabHull) == 3`** yalnızca zarf tam **3 köşeli** ise çalışır; arkada 4 destek noktası (`z = 0` ve `z = +3.20` dikdörtgeni -> `hullCount == 4 != 3`) kaldığı anda `lCornerDiagFail` koruması da devre dışı kalır.
2. **Kök Neden #2 — 1. Kat Plağı Sağ Kalınca BFS + Üst Kat Kolonlarının Çatıyı Taşıma Zinciri (`satir 1216-1275` & `3808-3815`):**
   - 1. kat `ConcreteSlabDeck` (`y = 3.17 m`) Kök Neden #1 yüzünden `StaticAnchored` (`visited = 1`) kalıp `z = -3.40 m`'ye kadar uzandığı için, BFS onun üstüne oturan **2. kat ön `ConcreteColumn`'larını (`z = -3.20 m`, `y = 3.25..5.76 m`)** ve **2. kat ön tuğla duvarlarını (`MasonryBlock`)** `visited = 1` yapar.
   - 2. kat ön kolonları `visited = 1` kalınca, çatı katındaki (`y = 5.90 m`) ön `ConcreteBeam` ve teras `ConcreteSlabDeck` için `CollectSortedLowerSupportProjections` (`satir 3808-3815`) bu havada duran 2. kat kolonlarını **geçerli düşey kolon mesneti (`isVerticalSupport = true`)** sayar. Üstelik `CollectSlabSupportsBiaxial` (`satir 3988-3996`) alt destek adaylarında `HasDirectLowerSupportAtPass` bile çağırmaz.
3. **Kök Neden #3 — Tek `2.5 kg` Tuğlanın Sonsuz Rijit Kolon Sayılması ve Arka Kolonda `0` Eğilme Etkileşimi (`satir 454-478, 2115-2185, 3808-3812, 3903`):**
   - `CollectSortedLowerSupportProjections` (`satir 3811`) ve `HasDirectLowerSupportAtPass` (`satir 3903`) içinde `otherP.Kind == RigidTimberPieceKind.MasonryBlock` koşulsuz düşey kolon mesneti kabul edilir; zemin katta tek bir tuğla bile kalsa üstteki betonarme kirişi sonsuz rijit tutar.
   - Düşey `ConcreteColumn` (`0.40 m x 0.40 m = 0.16 m²`, `30 MPa`) `EvaluateMasonryPieceStability` (`satir 468-475`) içinde **yalnızca saf eksenel basınç (`0.16 * 30e6 = 4,800,000 N ≈ 489 ton`)** ile test edilir; ön cephenin konsol devrilme momentinin orta/arka kolonlarda oluşturduğu **$P$-$M$ (eksenel + eğilme) kesit kırılması, kesme ($V$) ve Euler burkulması hiç hesaplanmaz**.
4. **Kök Neden #4 — Global 2B Konveks Zarfın Kısmi Konsol Kopuşunu Görememesi (`satir 1397-1618`):**
   - Zemin ön cephe (`z < 0`) kırıldığında eksilen kütle yüzünden kalan binanın `superCom.Z` ağırlık merkezi **arkaya (`z > +0.25 m`) kayar** ve orta+arka kolonların `[0.00 m, +3.20 m]` konveks zarfı içinde kalır (`hullOverturnTol34 = 0.35 m` payıyla). Tek-ada konveks zarfı, `z = 0.00 m` kesitindeki iç plastik mafsal / konsol kopuşunu matematiksel olarak temsil edemez.

```mermaid
flowchart TD
    A["Zemin on kolonlar ve duvarlar kirilir (z = -3.20m)"] --> B["1. Kat Slab B.6 kontrolu: CollectSlabSupportsBiaxial"]
    B --> C["slabProjX arka kolonlardan dolu gorunur -> oneWayXOk = true"]
    C --> D["satir 2099: !(oneWayXOk || oneWayZOk) ATLANIR"]
    D --> E["3.40m Z konsolu kontrol edilmez -> 1. Kat Slab StaticAnchored kalir"]
    E --> F["BFS 2. kat on kolonlari visited = 1 yapar"]
    F --> G["Cati kiris/plagi havadaki 2. kat kolonlarini gecerli mesnet sayar"]
    G --> H["SONUC: Ust 2 katin on cephesi havada asili kalir"]
```

---

## 3. HATA-2: Temel Kazısı ve Eksik Toprak Geri Dolgusu (Backfill)

### 3.1 Hendek Neden Açık Kalıyor?

- **Kazı Planı:** `FoundationPitPlan` (`Assets/_Stratocraft/Construction/HouseConstructionPipeline.cs:49-54`), betonarme bina taban izinin dışına **`DefaultPitMarginM = 0.35f` (`satir 167`)** çalışma payı ekleyerek `[FootprintMin - 0.35 m .. FootprintMax + 0.35 m]` ve `Y in [Floor(BaseGroundY - 1.60f) .. Ceiling(BaseGroundY - 0.05f)]` aralığını `CarveAxisAlignedBoxAir` (`VoxelDirectGroundSupportEvaluator.cs:204-236`) ile tamamen `0u` (hava) yapar.
- **Temel Elemanları:** `ReinforcedConcretePlanEmitter.EmitMonolithicRaftFoundationSlabs` (`ReinforcedConcretePlanEmitter.cs:6929-7410`) radye plağı (`-1.60 m .. -1.10 m`), `0.35 m` kalınlıkta çevre temel perdesini (`ConcreteStemWall`, `-1.10 m .. -0.16 m`, `satir 7301-7348`) ve `-0.16 m .. 0.00 m` subasman plağını (`subFloor`, `satir 7378-7405`) üretir.
- **Eksik Adım:** Perde dışındaki `0.35 m` genişliğindeki çevre hendeğini (ve perde içindeki `-1.10 m .. -0.16 m` subasman altı boşluğunu) toprakla geri dolduran **hiçbir otomatik veya aşamalı `Backfill` metodu yazılmamıştır**. Kod tabanındaki tek geri dolgu kodu oyuncunun eline toprak alıp kürekle tek tek voxel koyduğu manuel `TryResolveHeldSoilBackfillMaterial` -> `CrystalTerrainFlattenUtility.PackCrystalImmuneBackfillSoilVoxel` (`Stage1InteractivePlayController.cs:12085-12315`) ve ahşap direk çukuru dolgusudur (`Stage1RigidTimberBridge.cs:4927`).

### 3.2 3 İnşa Modundaki Mevcut Davranış

| İnşa Modu | Mevcut Çağrı Yolu | Sonuç |
| :--- | :--- | :--- |
| **`[F2]` Anında Spawn** | `Stage1RigidTimberBridge.UniversalPhysics.cs:2889-2892` & `Stage1InteractivePlayController.cs:19479-19484` (`SpawnStagedSchoolHouseFromEmits` -> `HouseConstructionPipeline.ExcavateFoundationPit`) | Çukur açılır, chunk mesh yenilenir; Aşama 3..10'un hiçbirinde backfill yoktur -> Aşama 10 bitmiş evde `-1.60 m` açık hendek kalır. |
| **`[F2]` Canlı Adım-Adım İnşa** | `Stage1LiveConstructionDemoRunner.cs:102` & `Stage1InteractivePlayController.cs:19597-19604, 19756-19808` (`StartDemo` Aşama 1 `OnExcavateFoundationPit` -> `OnFinalizeStage` Aşama 3..10) | Kalıp sökümü, sıva ve mobilya tamamlanır ama `0` voxel geri dolgu yapılır. |
| **Oyuncu FPS İnşası** | `Stage1InteractivePlayController.cs:17520` & `HouseConstructionPipeline.cs:339-360` (`ExcavateSingleFootprint`) | `+0.35 m` marjla çukur açılır; perde/radye bitince hendeği kapatan hiçbir DAG adımı veya backfill kancası yoktur. |

---

## 4. HATA-1: Baca (Chimney) Üretimi ve Dokunulmadan `32°` Yana Yatma Zinciri

### 4.1 Baca Nasıl Üretiliyor?

- `ReinforcedConcretePlanEmitter.cs` ve `MasonryPlanEmitter.cs` içinde yapısal (`RigidStructurePiece`) baca veya çatı baca deliği üretimi **sıfırdır (`0` eşleşme)** (yalnızca eski ahşap kulübe `Stage1RigidTimberBridge.cs:8917, 9087`'de `inChimneyZ` kalas boşluğu vardır).
- Bunun yerine Aşama `>= 8` olduğunda `Stage1TimberInteriorController.SpawnStagedSchoolFixtures` (`Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs:1954-1961`) içinde **`InteriorFixtureKind.StoneFireplaceWithChimney`** tek parça monolitik bir `GameObject` (`InteriorFixture`) olarak `local = (-2.15f, 0f, +2.15f)`, `ChimneyTopLocalY = 7.05f`, `RoofExitLocalY = 5.95f`, `MassKg = 360f` (`satir 303`) ile doğurulur.
- **Yapısal Kopukluklar:**
  - `RigidStructurePiece` değildir -> `Flags & 2` zemin ankrajı **yok**, yan duvarlara / 2. kat tabliyesine / `5.90 m` teras çatısına **hiçbir `CornerBond4Interface` yanal bilezik/ankraj bağı yok**. Baca şaftı `1.88 m .. 7.39 m` boyunca deliksiz betonarme kat ve çatı plaklarının içinden hayalet gibi geçer (`EmitFireplaceMeshTris`, `satir 5267-5310`).
  - `s_FixtureDescriptors[2]` (`satir 179`) `IsWallMounted = false` ve `FallbackSize = (1.84, 1.90, 1.24)` tanımlar; `7.53 m` boyundaki taş bacanın fizik kutusu `1.90 m` varsayılır.

### 4.2 Daha Binaya Dokunulmadan Neden `32°` Yana Yatmış Donuyor?

1. `SpawnStagedSchoolFixtures` (`satir 1954`), `SnapFloor((-2.15, 0, 2.15), 0.24f)` (`satir 1828-1841`) ile şömineyi `subFloor` üstüne (`BaseGroundY + 0.005f`) koyar.
2. Ancak HATA-2 nedeniyle `-1.60 m` temel çukuru geri doldurulmadığı için `subFloor` (`botY = BaseGroundY - 0.16f`) altında `1.44 m` boş hava vardır (`> PitFloorMaxGapM = 0.96f`, `VoxelDirectGroundSupportEvaluator.cs:245`) ve `HasVoxelBackedAnchoredConcreteSlabUnder` (`satir 322`: `y > topY + 0.42f` -> `-0.16 > -1.10 + 0.42`) radye plağı reddeder.
3. `0.25 sn` sonra 4 Hz `GroundWatchdog` (`Stage1RigidTimberBridge.cs:10795`) `subFloor`'un `Flags &= ~2` ankrajını söker.
4. `StepSingleFixtureSupportAndGravity` (`Stage1TimberInteriorController.cs:2275-2422`) her yapı değişikliğinde `supportY` değerini yeniden ölçer ve **`satir 2340`: `if (fx.Position.y > supportY + 0.06f)`** (`> 6 cm` fark) gördüğü anda şömineye **`fx.IsDetachedFalling = true`, `fx.ToppleAxis = ...`, `fx.ToppleAngularVelDeg = 65f` derece/sn** yanal devrilme hızı verir!
5. Şömine düşerken **`satir 2384-2385`: `float maxTilt = 32f; fx.ToppleTiltDeg = Mathf.Min(maxTilt, fx.ToppleTiltDeg + fx.ToppleAngularVelDeg * dt);`** ile **tam `32.0°` yana yatar**. Tabana değdiğinde (`landed == true`, `satir 2409-2416`) `ToppleTiltDeg` **asla `0°`'a sıfırlanmaz** ve çatı/duvar OBB çarpışması da olmadığı için `32°` eğik şekilde çatıya saplanmış halde donup kalır.

---

## 5. HATA-4: Arka Planda Havada Asılı Kalan Tekil Voxel / Toprak / Ağaç Parçaları

1. **Doğrudan `vox[idx] = 0u` Yazıp Çökme ve Ağaç Devrilmesini Atlayan 3 Kazı Yolu:**
   - **`[F2]` Şantiye Düzleme (`Stage1InteractivePlayController.cs:18281-18371`, `PrepareConstructionSitePadAndKit`):** `33x33` ped (`padCenter +- 16 m`) ve dışındaki `slopeMargin = 6` teras halkasında `vox[...] = 0u` doğrudan `_worldChunks` dizisine yazılır; `NotifyWorldVoxelEdited(..., checkTreeFell: true)` ve `_structuralCollapseBridge.EvaluateCollapseAroundSeed(...)` **hiç çağrılmaz**. Ped sınırındaki ağaçların gövdesi silinirken dışarı taşan yaprak/dal vokselleri ve yamaç üstü kaya/toprak çıkıntıları havada asılı kalır.
   - **Temel Çukuru Kazısı (`VoxelDirectGroundSupportEvaluator.cs:204-236`, `CarveAxisAlignedBoxAir`):** `vox[idx] = 0u` yazar, `0` komşu göçük / yüzen voxel kontrolü yapar.
   - **Kontrollü TNT Arazi Kazısı (`Stage1InteractivePlayController.cs:20998-21063`):** `3.80 m` toprak / `2.80 m` kaya küresini `vox[(wy << 8) | colOff] = 0u` ile boşaltır ama `_structuralCollapseBridge.EvaluateCollapseAroundSeed` **hiç çağırmaz**; krater kenarında bağlantısı kopan toprak/kaya kabukları havada kalır.
2. **`Stage1StructuralCollapseBridge.cs` Yapay `KaliciYapi` (Gökyüzü Anakayası) Kilidi (`satir 31, 33, 401-560, 745-980`):**
   - `PrepareLocalSolveScratch` (`satir 430-455`) ve `PrepareHaloSolveScratch` içinde kazı merkezinden yatay `8.0 m` (`LocalTerzaghiRadiusSqXZ = 64.0f`, `satir 31`) dışındaki ve `pivotY + 14` (`satir 411`) veya `MaxTerzaghiDomeThicknessBlocks = 6` (`satir 33, 535-558`) üstündeki tüm `DogalKutle` vokselleri zorla **`BlokKokenDurumu.KaliciYapi`** olarak damgalanır; altları tamamen boşalsa bile düşmezler.
   - Ayrıca `StructuralCollapseSystem` (`FallingStructureClusterComponent` 64-yuvalı ring buffer) ile `Stage1RigidTimberBridge` birbirinden ayrıdır; bağlantısı kopan küçük (`<= 16` voxel) yüzen toprak/kaya adalarını süpüren bir `Connected-Component Floating Voxel Sweep` yoktur.

---

## 6. Yeni Çözücü İçin Mevcut Veri Yapıları, Ratchet Sınırları ve `DEC-05` Teyidi

### 6.1 Blittable / Unmanaged Çekirdek Diziler (Burst & `NativeArray` Uyumluluğu)

Kaynak: `Stage1RigidTimberBridge.cs:3400-3640` & `RigidTimberTypes.cs:912-1095`

Mevcut çekirdek diziler **0 managed referans** içerdiği için doğrudan Burst `NativeArray<T>` kopyasına/köprüsüne hazırdır:
- `_pieces` (`RigidStructurePiece[]`, `RigidTimberTypes.cs:912-997`, aktif `0.._pieceCount-1`, tavan `MaxSchoolTotalLivePieces = 24576`, silinme maskesi `_pieceRemoved[i]`): `PieceId`, `IslandId`, `State` (`RigidTimberState`), `Kind` (`RigidTimberPieceKind` `0..18`), `NotchFlags`, `Flags` (`FlagGroundedAnchor = 1 << 1`), `LengthM`, `DiameterM`, `MassKg`, `InvMass`, `Position`, `Rotation`, `HalfExtents`, `VisualSagMeters`, `Damage01`.
- `_bonds` (`CornerBond4Interface[]`, `RigidTimberTypes.cs:1040-1091`, aktif `0.._bondCount-1`): `BondId`, `PieceA`, `PieceB`, `Joinery`, `LoadRole`, `CornerBrokenMask` (4-bit), `IsActive`, `ContactAreaM2`, `ComplianceMPerN`, `LastStressRatio01`, `LocalA0..3`, `LocalB0..3`.
- `_soilProfiles` (`SoilEmbedProfile[]`, `RigidTimberTypes.cs:1000-1035`).
- Paralel SoA Metadata Dizileri (`Stage1RigidTimberBridge.cs:3529-3595`): `_pieceMaterialIds`, `_pieceRole`, `_pieceMortarType`, `_pieceCureRatio01`, `_pieceTempFlags`, `_pieceConcreteMixKind`, `_pieceStructuralMetaFlags`, `_pieceWarningFlags`, `_pieceWarningCrackTimerSec`, `_pieceSettlementFlags`.
- Zemin Okuyucu & Telemetri: `_voxelReader` (`ChunkMapWorldVoxelReader : IWorldVoxelReader`, `Stage1RigidTimberBridge.cs:3401`), `VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors` (`satir 402`), `CollapseTraceReason.RecordCollapseEvent` (`satir 16-55`).
- Save/Load `v7` (`Stage1RigidTimberBridge.cs:335-355, 595-715` & `StructuralPieceSaveMigration.cs:22-190`): `BinaryFormatVersion = 7` zaten canlıdır; `StructuralPieceKind` (`0..27`) `0..18` aralığında `RigidTimberPieceKind` ile birebir uyumludur.

### 6.2 Tek Giriş Noktası, Kritik Ratchet Uyarısı ve `DEC-05` Garantisi

- **Tek Çözücü Giriş Noktası:** `Stage1RigidTimberBridge.ReevaluateStaticEquilibrium` (`satir 11066-11220`) -> `IRigidTimberIslandSolver` (`TimberStaticEquilibriumSolver.cs:78`). Uyuyan adalar `Stage1RigidTimberBridge.Tick` (`satir 10878: if (!_hasDynamicPieces) return;`) sayesinde zaten `0.00 ms/kare` çalışır.
- **Kritik Ratchet Sınırı (`Tools/DevGuards/ratchet-baseline.json`):** `Stage1RigidTimberBridge.cs` şu an **`19,235` satır** olup tavan **`19,240` satırdır** (yalnızca **5 satır** boşluk!). Yeni eklenecek her dosyanın satır tavanı **`NewFileMaxLines = 800`**'dür. Bu nedenle tüm yeni çözücü, birleştirici, backfill ve süpürücü modülleri `Assets/_Stratocraft/Physics/RigidTimber/` ve `Assets/_Stratocraft/Construction/` altında `<= 800` satırlık temiz yeni dosyalarda yazılacak; `Stage1RigidTimberBridge.cs` içine yalnızca `IRigidTimberIslandSolver` üzerinden ince bir çağrı bağlanacaktır.
- **`DEC-05` Doğrulaması:** 6 dondurulmuş akışkan dosyasında (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) yapısal statik veya inşaat sistemine `0` bağımlılık vardır ve `0 diff` tam garanti altındadır.
