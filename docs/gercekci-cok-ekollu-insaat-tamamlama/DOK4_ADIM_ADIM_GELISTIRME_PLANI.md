# DOK4 — Adım Adım Geliştirme Planı

> **Üst Gezinme (4'lü Dokümantasyon Seti):**
> - [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - [DOK2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - [DOK3: Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **DOK4: Adım Adım Geliştirme Planı** *(Bu Doküman)*

---

## 1. Genel Strateji, Bütçeler ve Kırmızı Çizgiler

Bu plan; [DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md) (`İP-1 .. İP-8` ve `AK-01 .. AK-24`), [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) (mevcut kod kök nedenleri) ve [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) (`K1 .. K8` mimari/UX kararları) bulgularını sıfır dosya çakışmalı **3 Uygulama Dalgasına (Wave 1–3)** böler.

### 1.1 Değişmez Kırmızı Çizgiler ve Bütçeler
- **4 Dondurulmuş Sıvı Dosyasına SIFIR Dokunuş (`0 diff` garantisi):**
  - `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs`
  - `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`
  - `Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader`
  - `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`
- **VRAM Bütçesi:** Toplam kaplama VRAM `< 16.0 MB` (`+0.0 MB` yeni doku; tüm yeni boya/sıva/beton görünümleri mevcut `256×16` `_MaterialPaletteLUT` + `Color32` vertex color ile üretilir).
- **Performans & Bellek Bütçesi:** Steady-state `0 B/kare` GC Alloc, Unity 6 (`6000.6.7f1`) ve `.NET 10 Release` (`TreatWarningsAsErrors=true`) ortamında `0 Error / 0 Warning`.
- **Taşınabilirlik:** Kod, test ve `.ps1` betiklerinde sabit yerel sürücü/kullanıcı yolu (`D:\...`, `C:\Users\...`) kesinlikle kullanılmaz.

### 1.2 Dalga Bağımlılık Diyagramı

```mermaid
flowchart LR
    W1A["Wave 1A: emitters-eng<br/>Ekol Yayımcıları + LUT/Shader Boya"] --> W2["Wave 2: gameplay-wiring-eng<br/>PlayController + SiteRig + Wheelbarrow + UI"]
    W1B["Wave 1B: bridge-physics-eng<br/>SoA + Beton Döküm/Sıva/Boya + Save/Load v3"] --> W2
    W2 --> W3A["Wave 3A: test-verifier<br/>.NET 10 Release T01..T14"]
    W2 --> W3B["Wave 3B: playtester<br/>Unity PlayMode PT01..PT10 + Ekran Görüntüleri"]
```

---

## 2. Wave 1 — Çekirdek Yayımcılar, Fizik Köprüsü ve Shader/LUT (`İP-1 .. İP-5`, `İP-7`)

Wave 1 iki paralel mühendisten oluşur; **hiçbir dosya iki mühendise birden atanmaz.**

### 2.1 `emitters-eng` Dosya Sahipliği ve İş Listesi

**Sahip Olduğu Dosyalar (yalnızca bunlar):**
1. [ReinforcedConcretePlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/ReinforcedConcretePlanEmitter.cs)
2. [NotchedLogCabinEmitter.cs](../../Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs)
3. [MasonryPlanEmitter.cs](../../Assets/_Stratocraft/Core/Construction/MasonryPlanEmitter.cs)
4. [SchoolStagingStageFilter.cs](../../Assets/_Stratocraft/Core/Construction/SchoolStagingStageFilter.cs)
5. [MaterialIdCatalog.cs](../../Assets/_Stratocraft/Core/Constants/MaterialIdCatalog.cs)
6. [bake_material_lut.py](../../Tools/AutonomousAssetFactory/textures/bake_material_lut.py) ve [StratocraftUberShader.hlsl](../../Assets/_Stratocraft/Rendering/Shaders/StratocraftUberShader.hlsl) *(yalnızca `200..207` boya slotları ve `isEarthOrPlasterMat` dalı)*

**Yapılacak Teknik Değişiklikler:**
1. **1. Kat Taban Döşemesi / Radye Kapsamı (`İP-1`, `K3`):**
   - `ReinforcedConcretePlanEmitter.cs` (`L311`): `if (!steel && hasOccupiedRoom)` koşulunu Çelik İskelet (`steel == true`) için de beton/ankraj taban plağı (`ConcreteFoundationSlab`) veya zemin döşemesi yayacak şekilde aç.
   - `NotchedLogCabinEmitter.cs` (`L261`) & `MasonryPlanEmitter.cs` (`L375`): `story >= 1` kısıtını kaldırıp `story == 0` için zemin kiriş/döşeme veya taş/ahşap taban plağı üret (merdiven başlangıç kotunu ve kapsül tabanını düzgün oturt).
2. **Kapı Net Yüksekliği $\ge 2.28\text{ m}$ (`İP-2`, `K3`):**
   - `ReinforcedConcretePlanEmitter.cs` (`L720-726`, `L967`): `openTopRelY` hesaplamasını `bayBaseY` yerine **1. kat bitmiş döşeme üst kotuna (`storyBaseY + groundDeckTopOffset`)** referansla: `float doorTopWorldY = storyBaseY + groundDeckTopOffset + 2.30f;` (net geçiş $\ge 2.28\text{ m} > 1.80\text{ m}$ oyuncu kapsülü). Eğimli arazide `bayBaseY < storyBaseY` ise kapı altı dolgu sırası yalnızca döşeme kotuna kadar örülür.
   - `MasonryPlanEmitter.cs` (`L633`) ve `NotchedLogCabinEmitter.cs` (`L542`): `Story == 0` taban döşemesi `BaseGroundY` üzerine bindiğinde bile net geçişin daralmaması için kapı net üst kotunu `MathF.Max(bayBaseY, storyBaseY + groundDeckTopOffset) + 2.30f` olarak garantile.
3. **Z-Fighting Olmayan Lento & Adaptif Üst Sıra (`İP-2`, `K3`):**
   - `ReinforcedConcretePlanEmitter.cs` (`L984-1000`, `L1156-1213`) ve `MasonryPlanEmitter.cs` (`L696-710`): Lento mesnet uçları (`bearingExt = 0.24f`) yan duvar bloklarıyla üst üste binmeyecek şekilde, lento kotundaki yan duvar `EmitCourseSpan` / `EmitRunningBondInterval` segmentleri `openT0 - bearingT` ve `openT1 + bearingT` sınırlarında kırpılır.
   - `ReinforcedConcretePlanEmitter.cs` (`L975`), `MasonryPlanEmitter.cs` (`L647`) ve `NotchedLogCabinEmitter.cs` (`L530`, `L539`): Sabit `CourseHeightM` (`0.45f` / `0.33f`) veya `coursePitch` döngüsü tavan kirişi alt kotuna (`ceilingBeamBottomY = storyTopY - beamHalfH`) ulaşamadan durduğunda kalan `gap >= 0.06f` boşluk için **adaptif yüksekliğe sahip son kapama sırası** (`topCourseH = gap`) üret; `NotchedLogCabinEmitter` Z-ekseni `+coursePitch * 0.5f` kaymasından kaynaklanan 1.–2. kat birleşim boşluğunu yarım-kütük/kapama kirişiyle kapat.
4. **Tam Çevre Kalıp, Döşeme/Temel Donatısı ve Eğimli Kiremit Çatı (`İP-2`, `İP-3`, `K4`):**
   - `ReinforcedConcretePlanEmitter.cs` (`L421`): Tek yüz yerine **4 yüzlü kolon kalıbı** (`+X`, `-X`, `+Z`, `-Z` `FormworkPanel` + köşe bağlantısı) ve radye temel / döşeme tabliyesi çevre kenar kalıbı üret.
   - `ReinforcedConcretePlanEmitter.cs` (`L461`): `RebarCage` düğümlerini yalnızca kolonlara değil **`ConcreteFoundationSlab`** (alt/üst hasır ızgara) ve **`ConcreteSlabDeck`** (döşeme donatısı + kiriş etriyeleri) için de `DagRequiredTool.RebarBundle` olarak yay.
   - `ReinforcedConcretePlanEmitter.cs` (`L688-699`): `RoofStyle != FlatTerrace` seçildiğinde eğimli kiremit/sac çatı (`EmitModularRoofFraming`) üret; `FlatTerrace` seçildiğinde `0.90m` parapet ve teras merdiven/kapak boşluğu (`stairCutMask`) korunsun.
5. **8-Renkli Mimari Boya LUT & Shader (`İP-5`, `K6`):**
   - `MaterialIdCatalog.cs`: `200..207` aralığında 8 boya malzemesi sabitini ekle (`PlasterPaintWhite = 200` [Kireç Beyazı], `PlasterPaintTerracotta = 201` [Aşı Toprağı / Terracotta], `PlasterPaintOchre = 202` [Sarı Okra], `PlasterPaintSage = 203` [Adaçayı Yeşili], `PlasterPaintIndigo = 204` [Çivit Mavisi], `PlasterPaintCharcoal = 205` [Kömür Antrasit], `PlasterPaintCream = 206` [Krem / Kumtaşı], `PlasterPaintBurgundy = 207` [Bordo Kırmızı]) + `GetDisplayName` ve `GetBaseColorRgb24` girişlerini ekle.
   - `bake_material_lut.py`: Mevcut `256×16` LUT PNG'deki `200..207` sütunlarını pişir (`+0.0 MB` VRAM).
   - `StratocraftUberShader.hlsl`: `isEarthOrPlasterMat` koşuluna `(matId >= 200u && matId <= 207u)` ekle, böylece tüm boyalı duvarlar sıva mala dokusunu (`trowelPatch`) korur.
   - `SchoolStagingStageFilter.cs`: `[F2]` Aşama 9–10 sıvalı/boyalı görünüm bayrağı desteğini koru.

---

### 2.2 `bridge-physics-eng` Dosya Sahipliği ve İş Listesi

**Sahip Olduğu Dosyalar (yalnızca bunlar):**
1. [Stage1RigidTimberBridge.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)
2. [Stage1RigidTimberBridge.UniversalPhysics.cs](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.UniversalPhysics.cs)
3. [TimberStaticEquilibriumSolver.cs](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs)
4. [UnifiedStructureTypes.cs](../../Assets/_Stratocraft/Core/Structures/UnifiedStructureTypes.cs)

**Yapılacak Teknik Değişiklikler:**
1. **`maxBondsPerPiece` ve Çatı Kaplama Malzeme Düzeltmesi (`İP-1`, `İP-2`, `K2`):**
   - `Stage1RigidTimberBridge.UniversalPhysics.cs` (`L2480`): `const int maxBondsPerPiece = 12;` değerini **`64`** yap (13 basamaklı merdiven ve 2. kat kalaslarının bağsız kalıp düşmesini önler).
   - `Stage1RigidTimberBridge.UniversalPhysics.cs` (`L2713-2725`): `PlanElementKind.RoofSheathing` için `school == BuildingSchoolPlanKind.ReinforcedConcrete` iken eğimli çatı (`el.Stage == PlanBuildStage.Stage4_RaftersAndRoof` veya açı eğimli ise) kiremit (`MaterialIdCatalog.RoofClayTile`) / trapez sac (`CorrugatedSteelDeck`) atanmasını sağla; düz teras döşemesi ise betonarme/çelik kalsın.
2. **Yeni SoA Alanları (`0 B/kare` GC, `Stage1RigidTimberBridge.cs`):**
   - `L551` altına eklenecek SoA dizileri (`ResetPieceStructuralMetadataSlot`, `ClearAll`, `EnsurePieceCapacity` ile senkron):
     ```csharp
     private float[] _pieceFillRatio01 = CreateFilledFloatArray(128, 1f); // 0.25..1.0 sivi beton dolum orani
     private byte[] _piecePaintColorId = new byte[128];                   // 0=Boyasiz, 1..8=8 renk paleti
     ```
   - `SetPieceStructuralMetadata` (`L673`) ve `TryGetPieceStructuralMetadata` (`L691`) imzaları geriye uyumlu kalır; ek olarak `SetPieceFillAndPaint(int pieceIdx, float fillRatio01, byte paintColorId)` ve `TryGetPieceFillAndPaint(int pieceIdx, out float fillRatio01, out byte paintColorId)` sağlanır.
   - `EmitPieceCompleteLocalTriangles` (`L10828`) ve `EmitBox` / `RebuildPieceMeshVisual` içinde:
     - `_pieceFillRatio01[idx] < 0.999f` olan `WetPortlandConcrete` parçaları `he.y` yüksekliğini `Mathf.Clamp(_pieceFillRatio01[idx], 0.20f, 1.0f)` oranında ölçekleyerek kalıp içinde yükselen sıvı beton görseli çizer!
     - `EmitWallPlasterCoat` (`L7433`, `L10886`): Yalnızca `Log` silindirine değil **`MasonryBlock` ve `ConcreteElement` kutu/özel-mesh** duvar elemanlarına da `EmitWallPlasterCoatBox(...)` ile kaba sıva / ince kireç sıva kabuğu ve `_piecePaintColorId[idx] > 0` ise `MaterialIdCatalog.PlasterPaintWhite + (_piecePaintColorId[idx] - 1)` rengini uygular!
3. **Wave 2 (`gameplay-wiring-eng`) İle Ortak C# Genel Metot İmzaları (`Stage1RigidTimberBridge`):**
   `gameplay-wiring-eng` yalnızca aşağıdaki kesin imzalara çağrı yapacaktır:
   ```csharp
   // Raycast / nisan altindaki parca indeksi bulma (0 B GC - mevcut TryRaycastPieceObb tabanli)
   public bool TryRaycastAimedPiece(Ray ray, float maxDist, out int pieceIdx, out Vector3 hitPoint);

   // Sivi Beton Dokumu (0.25 -> 1.0) + Vibrasyon + Erken Kalip Sokum
   public bool TryPourConcreteOnPiece(
       int pieceIdx,
       float pourStep01,
       bool isCreative,
       out float newFillRatio01,
       out bool isFullPour,
       out string feedback);

   // Mevcut L7834 TryApplyConcreteVibratorToPiece(int pieceIdx) imzasina ek olarak geri bildirimli sarmalayici
   public bool TryApplyConcreteVibratorWithFeedback(int pieceIdx, out string feedback);

   // [K] Kalip / Teleskopik Dikme / Kemer Kalibi Sokumu (Erken sokumde gercek cokus, kurlu sokumde %100 iade)
   public bool TryStripTemporarySupportPiece(
       int pieceIdx,
       bool isCreative,
       bool forceEarlyStrip,
       out byte refundedMaterialId,
       out int refundCount,
       out bool triggeredEarlyCollapse,
       out string feedback);

   // Tasci keskisi ile cikinti / tasma duzeltme
   public bool TryApplyMasonChiselTrim(int pieceIdx, out string feedback);

   // Evrensel Duvar Siva (Log + MasonryBlock + ConcreteElement, tekil veya yuzey supurme - TryApplyInteriorWallPlasterAimed genisletmesi)
   public bool TryApplyUniversalWallPlaster(
       int anchorIdx,
       byte targetStage,
       bool batchWallFace,
       bool hasTrowel,
       int maxMaterialBudget,
       out int consumedMaterialCount,
       out int affectedCount,
       out string feedback);

   // 8-Renkli Duvar Boyama (tekil veya [Shift] yuzey supurme)
   public bool TryPaintWallSurface(
       int anchorIdx,
       byte paintColorId1To8,
       bool batchWallFace,
       int availablePaintCharges,
       out int consumedCharges,
       out int affectedCount,
       out string feedback);

   // Kutuk yosun/kil derz (ChinkingMossClay) veya Celik ruzgar gergisi / tork sikma
   public bool TryApplyChinkingOrSteelFastener(
       int pieceIdx,
       bool isChinking,
       bool isTorqueWrench,
       out string feedback);

   // [F2] Asama 9-10 Siva ve Boya Uygulamasi (Stage1TimberInteriorController.SpawnStagedSchoolFixtures icinden cagirilir)
   public void ApplyStagedPlasterAndPaintFinish(
       Vector3 center,
       float radiusM,
       byte targetPlasterStage,
       byte paintColorId1To8);
   ```
4. **Running-Bond Kesme Bonusu & Nurse-Saul Kuralları (`TimberStaticEquilibriumSolver.cs`):**
   - `MasonryStabilityOutcome` hesaplamasında şaşırtmalı örgü (running bond) temas çiftlerine Eurocode 6 uyumlu `+0.30` (1.30×) kesme dayanım çarpanı ekle; harçsız/şişmemiş tam blokta `CanStripArchOrFormworkSafely` (`L269`) kilit taşı & Nurse-Saul eşik kontrollerini doğrula.
5. **Binary Save/Load Format Sürüm 3 (`İP-7`, `K8`):**
   - `Stage1RigidTimberBridge.cs` (`L11850`): `public const int BinaryFormatVersion = 3;`
   - `WriteBinaryState` (`L12210`): Her aktif parça bloğunun sonuna (`_plankStripCount[i]` sonrası) sırasıyla yaz:
     `_pieceRole[i]` (`byte`), `_pieceMortarType[i]` (`byte`), `_pieceCureRatio01[i]` (`float`), `_pieceMaturityDegSec[i]` (`float`), `_pieceTempFlags[i]` (`byte`), `_pieceFillRatio01[i]` (`float`), `_piecePaintColorId[i]` (`byte`).
   - `ReadBinaryState` (`L12371`): `ResetPieceStructuralMetadataSlot(i)` çağrısından **sonra**, `if (formatVersion >= 3)` bloğu içinde bu 7 alanı geri oku ve `_pieceFillRatio01[i]` / `_piecePaintColorId[i]` dizilerine yaz; eski v1/v2 kayıtları için `fill = 1f`, `paint = 0` varsayılanını koru.

---

## 3. Wave 2 — Oynanış, Araçlar, İstasyonlar, Lojistik ve Hızlı-Yardım UX (`İP-1`, `İP-3 .. İP-7`)

Wave 2 yalnızca `gameplay-wiring-eng` tarafından yürütülür; Wave 1 tamamlanıp `.NET 10` derlemesi geçtikten sonra başlar.

### 3.1 `gameplay-wiring-eng` Dosya Sahipliği

**Sahip Olduğu Dosyalar (yalnızca bunlar):**
1. [Stage1InteractivePlayController.cs](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs)
2. [Stage1TimberSiteRigController.cs](../../Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs)
3. [Stage1WheelbarrowController.cs](../../Assets/_Stratocraft/Character/Stage1WheelbarrowController.cs)
4. `Assets/_Stratocraft/Character/CourseAssistPreviewSession.cs` *(Yeni — `0 B` GC, [OptionalPlankGridPreviewSession.cs](../../Assets/_Stratocraft/Character/OptionalPlankGridPreviewSession.cs) kalıbında; `DOK1`'deki `OptionalMasonryCoursePreview` ve döküm/sıva sıra yardımını gerçekleştirir)*
5. [Stage1TimberBlueprintPlannerController.ParametricArchitect.cs](../../Assets/_Stratocraft/Character/Stage1TimberBlueprintPlannerController.ParametricArchitect.cs)
6. [Stage1TimberInteriorController.cs](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs) *(Aşama 9–10 sıva/boya bitişi `SpawnStagedSchoolFixtures` bağlantısı)*
7. [Stage1SurvivalRecipeBookUi.cs](../../Assets/_Stratocraft/Character/Stage1SurvivalRecipeBookUi.cs) *(yalnızca istasyon kurulum geri bildirim/buton bağlama gerekirse)*

### 3.2 Yapılacak Teknik Değişiklikler

1. **Şantiye Pedi Sıvı Temizliği (`İP-1`, `K1`):**
   - `Stage1InteractivePlayController.cs` (`L14062-14124`): 4 dondurulmuş akışkan dosyasına **dokunmadan**, şantiye pedi düzleme döngüsünde `minWx..maxWx`, `minWz..maxWz` ve `padTopY+1..clearTop` aralığındaki tüm `(cx, cz)` chunk'ları için `_fluidChunks.TryGetValue((cx, cz), out ushort[]? fl)` varsa ilgili hücreleri `0` (hava/kuru) yap ve `(cx, cz)` ile komşu sınır chunk'ları `_dirtyFluidChunks.Add(...)` ile işaretle.
2. **İnşaat İstasyonları & Yel Değirmeni Klinker Öğütme (`İP-6`, `K7`):**
   - `Stage1InteractivePlayController.cs`: Başlangıçta `_recipeBookUi.OnBuildArchitecturalStationAction += HandleBuildArchitecturalStation;` aboneliğini kur (`MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench`, `GlassPotFurnace`).
   - Not: `BuildStationMesh` (`Stage1TimberSiteRigController.cs:2031`) ve `StepStationsAndPiles` (`Stage1InteractivePlayController.cs:5397`) hali hazırda mevcuttur; buna karşılık `TryBuildArchitecturalStation`, `TryInteractWithNearestStation` (`Stage1TimberSiteRigController.cs:2084`), `TryLoadWindmillClinker` ve `TryCollectWindmillCement` metotları oyuncu `[E]` / `[Shift+E]` / `[Sağ Tık]` akışına bağlanacaktır (`+0.0 MB` VRAM).
3. **Çift Kulvarlı Araç, `[K]` Söküm ve Malzeme Bağlantıları (`İP-3 .. İP-6`):**
   - `Stage1InteractivePlayController.cs`:
     - `FreshConcreteBucket` sağ tık $\rightarrow$ `_rigidTimberBridge.TryPourConcreteOnPiece(..., 0.25f, ...)` (dolum `0.25 -> 1.0`, tam dolunca DAG düğümünü `Built` işaretle).
     - `ToolConcreteVibrator` sağ/sol tık $\rightarrow$ `_rigidTimberBridge.TryApplyConcreteVibratorWithFeedback(...)`.
     - `ToolTrowel` / `ChinkingMossClay` / `CobMudBall` / `SlakedLimePaste` / `QuicklimePowder` $\rightarrow$ `TryApplyUniversalWallPlaster` (tekil kova/mala veya `[Shift+Tık]` duvar yüzeyi).
     - `[R]` tuşu boya modunda 8 mimari renk paleti seçimi (`1..8`), sağ tık $\rightarrow$ `TryPaintWallSurface` (`[Shift+Tık]` tam duvar yüzeyi boyama).
     - `ToolMasonChisel` $\rightarrow$ taş/tuğla düzeltme (`TryApplyMasonChiselTrim`); **`[K]` tuşu** $\rightarrow$ kalıp/dikme/kemer iskele sökümü (`TryStripTemporarySupportPiece` — erken sökümde uyarı + ikinci `[K]` basışta gerçek XPBD çöküşü, tam kürde `%100` kalıp iadesi).
     - `ToolTorqueWrench` + `SteelGuyWireBrace` $\rightarrow$ çelik cıvata sıkma & rüzgar gergisi (`TryApplyChinkingOrSteelFastener`), `SteelXBrace` sonrası `[Shift+E]`/`[K]` ile `%100` iade.
     - **Serbest Dünya İnşası:** Blueprint DAG dışında da `MortarBucket` + `FiredBrick` / `AshlarBlock` / `PlywoodSheathingPanel` / `SteelRebarBundle` ile serbest duvar/kolon örme (komşu parçaya snap + XPBD bağlama).
4. **Hızlı Sıra & Döküm Önizleme Yardımcısı (`CourseAssistPreviewSession.cs`, `İP-4`, `K5`):**
   - `OptionalPlankGridPreviewSession.cs` mimarisiyle birebir aynı (`0 B` GC sabit array buffer `_slots[MaxSlots]`):
     - Elde tuğla/taş, beton kovası, kalıp veya sıva varken `[Tab]` / `[V]` tuşuna basınca hedef duvar sırasındaki (veya duvar yüzündeki) hazır DAG düğümlerini / serbest sıra yuvalarını hayalet olarak önizler ve HUD'da net maliyeti (`N × Tuğla + M × Harç Kovası`) gösterir.
     - `[Enter]` onayında envanter + yakındaki `SiteMaterialPile` stoklarını kontrol eder, gerçek malzemeleri tüketir ve tekil parçaları fiziksel köprüye üretir (`[ESC]` iptal, manuel tık her zaman açık).
5. **Çoklu Yük Destekli Vinç & Genişletilmiş El Arabası (`İP-7`, `K7`):**
   - `Stage1TimberSiteRigController.cs`: `SiteRigInstance` içine `HoistPayloadKind` (`None`, `TimberLog`, `ConcreteBucketBatch`, `MasonryPallet`, `RebarBundle`, `SteelBeam`) ve `LoadedItemKind`/`LoadedItemSubId`/`LoadedItemCount`/`LoadedMaterialId` ekle. `PulleyCraneKit` (`14.0m`) artık yalnızca `HasLoadedLog` değil beton kovası, tuğla paleti ve donatı/çelik demeti kaldırıp üst kattaki şantiye yığınına veya doğrudan oyuncu eline teslim edebilir.
   - `Stage1WheelbarrowController.cs` (`L56-85`): `IsStorableInWheelbarrow` listesine `FreshConcreteBucket`, `MortarBucket`, `FiredBrick`, `AshlarBlock`, `RoofTile`, `PortlandCementBag`, `SteelRebarBundle`, `PlywoodSheathingPanel`, `TelescopicShoringProp`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `SteelAnchorBoltSet`, `ChinkingMossClay`, `TimberBeam`, `LogDebarked` ekle.
6. **Planlayıcı Çatı Seçeneği & Aşama 9–10 Bitişi (`Stage1TimberBlueprintPlannerController.ParametricArchitect.cs`, `Stage1TimberInteriorController.cs`, `İP-2`, `İP-5`):**
   - Betonarme/Çelik ekollerinde varsayılan `FlatTerrace` yanında tek tıkla `Gable` / `Hip` (kiremit/sac eğimli çatı) seçimini destekle ve kapı/zemin döşeme bilgisini plan özetine yansıt.
   - `Stage1TimberInteriorController.SpawnStagedSchoolFixtures` (`L1630-1673`): `stage >= 9` için tüm ekollerin duvarlarına `_rigidTimberBridge.ApplyStagedPlasterAndPaintFinish(...)` çağrısıyla gerçek sıva ve `stage >= 10`'da mineral boya uygula.

---

## 4. Wave 3 — Otomatik Sözleşme Testleri ve Canlı PlayMode Doğrulama (`İP-8`)

### 4.1 `test-verifier` — `.NET 10 Release` Sözleşme Test Matrisi (`T01 .. T14`)

**Sahip Olduğu Dosya:** `Tests/StandaloneCoreTests/MultiSchoolCompletionContractTests.cs` (`#nullable enable`, NUnit 4, `0 Warning / 0 Error` under `TreatWarningsAsErrors=true`, `0` hardcoded yol).

| Test ID | Kapsanan İP / AK | Doğrulanan Sözleşme |
| :--- | :--- | :--- |
| **`T01`** | `İP-1` | Şantiye pedi sıvı temizliği: ped hacmindeki su/lav hücreleri `0`'lanır; dondurulmuş 4 sıvı dosyasında `0 diff`. |
| **`T02`** | `İP-1` | `maxBondsPerPiece >= 64`: 13 basamaklı merdiven + 2. kat kalaslarının tamamı bağ alır, `CollapseCount == 0`. |
| **`T03`** | `İP-1` | SteelFrame, NotchedLogCabin ve StoneMasonry 1. kat taban döşemesi/plağı yayılır ve kapsül desteklenir. |
| **`T04`** | `İP-2` | Betonarme ve Çelik İskelet 1. kat kapı net geçiş yüksekliği `>= 2.28m` (eğimli zeminde bile `1.80m` kapsül geçer). |
| **`T05`** | `İP-2` | Betonarme ve Kâgir lento uçları yan duvar bloklarıyla çakışmaz (Z-fighting / `0` overlap) ve üst sıra tavan kirişi altına tam yaslanır (`0` gökyüzü yarığı). |
| **`T06`** | `İP-2` | NotchedLogCabin 1.–2. kat birleşim boşluğu kapalıdır; Betonarme'de `RoofClayTile` eğimli çatı ve `FlatTerrace` parapet + merdiven açıklığı çalışır. |
| **`T07`** | `İP-3` | Betonarme kolonlarda 4 yüzlü kalıp + temel/tabliye donatısı yayılır; sıvı döküm `0.25 -> 1.0` ilerler; vibratör `0.55` kilidini `1.0`'e açar. |
| **`T08`** | `İP-3` | ASTM C1074 Nurse-Saul kürlenme: erken dikme/kalıp sökümü çöküş/hasar üretir, `%75`/`%22.5` sonrası söküm `%100` kalıp iadesi verir. |
| **`T09`** | `İP-4` | Running-bond tuğla/taş örme şaşırtma bonusu (`1.30×`) + kemer kilit taşı olmadan kalıp söküm engeli (`CanStripArchOrFormworkSafely == false`). |
| **`T10`** | `İP-4` | `CourseAssistPreviewSession`: `[Tab]` önizleme $\rightarrow$ `[Enter]` onayı gerçek tuğla+harç tüketir, `0 B` GC Alloc, stok yetersizse reddeder. |
| **`T11`** | `İP-5` | Evrensel sıva (`Log`, `MasonryBlock`, `ConcreteElement`) + 8-renk boya (`200..207`) + `[Shift]` yüzey süpürme malzeme tüketimi ve `0 B` GC. |
| **`T12`** | `İP-6` | `MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench` ve Yel Değirmeni klinker $\rightarrow$ çimento üretimi; `ChinkingMossClay` / `ToolTorqueWrench` / `SteelGuyWireBrace`. |
| **`T13`** | `İP-7` | `PulleyCraneKit` çoklu yük (beton/tuğla/donatı) `14.0m` kaldırma ve `Stage1WheelbarrowController.IsStorableInWheelbarrow` tüm şantiye malzemeleri. |
| **`T14`** | `İP-7` | `WriteBinaryState` / `ReadBinaryState` (v3): `_pieceMortarType`, `_pieceCureRatio01`, `_pieceMaturityDegSec`, `_pieceTempFlags`, `_pieceFillRatio01`, `_piecePaintColorId` kayıpsız geri yüklenir + v2 geriye uyumluluğu. |

**Çalıştırma Komutu:**
```powershell
dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj --configuration Release
```

### 4.2 `playtester` — Gerçek Oyuncu Unity 6 PlayMode Denetim Protokolü (`PT01 .. PT10`)

Unity 6 (`6000.6.7f1`) editör PlayMode oturumunda **gerçek girdi simülasyonu** (sıfır `script_eval` hilesi, gerçek klavye/fare, gerçek envanter) ile aşağıdaki 10 senaryo doğrulanır ve `Assets/Screenshots/` altına ekran görüntüsü kaydedilir:

| Test ID | Senaryo | Başarı & Görsel Kriteri |
| :--- | :--- | :--- |
| **`PT01`** | Su kenarında şantiye pedi kurulumu + Dikmeli Kütük (`LogPostAndFill`) `[F2]` Aşama 10 | Şantiye pedi kuru (`0` su), 13 basamaklı merdiven ve tüm 2. kat kalasları yerinde (`CollapseCount=0`). |
| **`PT02`** | Yığma Çantı (`LogCabinNotched`) `[F2]` Aşama 10 + içten yürüyüş | 1. kat taban döşemesi tam, 1.–2. kat birleşiminde yarık yok, kapıdan akıcı geçiş. |
| **`PT03`** | Taş/Tuğla & Kemer (`StoneMasonry`) `[F2]` Aşama 10 + kemer altı geçiş | Kemer kilit taşı & voussoir blokları düzgün, lentolarda Z-fighting yok, tavan altında yarık yok. |
| **`PT04`** | Betonarme (`ReinforcedConcrete`, `FlatTerrace`) `[F2]` Aşama 10 + teras çıkışı | 4 yüzlü kalıp/temel/tabliye izi temiz, kapı net $\ge 2.28\text{ m}$ yürüyerek geçiş, teras merdiveni ile çatıya çıkış. |
| **`PT05`** | Betonarme Eğimli Kiremit Çatı + Çelik İskelet (`IsSteelFrameVariant=true`) `[F2]` Aşama 10 | Eğimli `RoofClayTile` çatı görünür; Çelik İskelet'te `SteelHColumn` + `SteelXBrace` + 1. kat zemin plağı tam. |
| **`PT06`** | Gerçek Survival Adım Adım Betonarme (Kalıp $\rightarrow$ Donatı $\rightarrow$ Döküm `0.25..1.0` $\rightarrow$ Vibratör $\rightarrow$ Kür $\rightarrow$ Söküm) | Dökülen beton kademeli yükselir, erken söküm uyarısı/çöküşü tetiklenir, kür sonrası söküm kalıp tahtasını iade eder. |
| **`PT07`** | Gerçek Survival Tuğla + Harç + `[Tab]`/`[Enter]` Sıra Örme + Keski & Kemer Sökümü | Manuel tekil tuğla çalışır; `[Tab]` hayalet sıra $\rightarrow$ `[Enter]` stoktan gerçek tuğla+harç düşerek sırayı örer. |
| **`PT08`** | Evrensel Sıva + `[R]` 8 Renk Seçimi + `[Shift+Tık]` Duvar Yüzeyi Boyama | Kaba $\rightarrow$ İnce sıva $\rightarrow$ 2 farklı renkte boyanmış duvar yüzeyi; HUD ve konsolda `0` hata. |
| **`PT09`** | `[B]` 3 İstasyon (`MasonryKiln`, `MasonsChiselTable`, `SteelRebarBench`) + Yel Değirmeni + `PulleyCraneKit` + El Arabası | İstasyonlardan kireç/tuğla/klinker/donatı üretilir, klinker değirmende çimento olur, vinç beton kovası/tuğla paleti kaldırır. |
| **`PT10`** | Save/Load Döngüsü + Performans/GC/VRAM Denetimi | Kayıt sonrası yüklemede yarım kalmış beton dolumu, kür yüzdesi, sıva aşaması ve boya rengi birebir korunur; steady-state `0 B/kare` GC, `< 16.0 MB` VRAM, `0` konsol hatası. |

---

## 5. Faz Kapanış ve Kalite Kapısı Kontrol Listesi

Wave 1–3 tamamlandığında zorunlu faz kapanış adımları:
1. `git diff --stat -- Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs` $\rightarrow$ **boş (`0 diff`)**.
2. `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>` $\rightarrow$ **tam PASS (`0 Error / 0 Warning`)**.
3. `docs/test-raporlari/` altında test raporu ve `DURUM_VE_DEVIR.md` güncellemesi.
