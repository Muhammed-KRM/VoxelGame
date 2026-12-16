# 🛠️ DOK 4 — Somut Kod Örnekli Adım Adım Geliştirme Planı, Sub-Ajan Swarm Topolojisi ve Doğrulama Matrisi

> **Doküman Navigasyonu:**
> [DOK 1 — Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK 2 — Mevcut Kod Debug & Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK 3 — Endüstri & Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **[DOK 4 — Adım Adım Geliştirme Planı](./DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)**

---

## 1. Faz Sırası, Bağımlılık Diyagramı ve Sub-Ajan Swarm Topolojisi

```mermaid
flowchart TD
    F30["Faz 3.0: Merdiven BFS + 1x1 Dik Merdiven + HUD + Ekol Secici"]
    F31["Faz 3.1: Gezici Sinoptik Atmosfer + 8 Bug + 6 Alet"]
    F32["Faz 3.2 (Paket 3A): Sutunsuz Yigma Canti (NotchedLogCabinEmitter)"]
    F33["Faz 3.3 (Paket 3B): Tas & Tugla (MasonryPlanEmitter) + Harc & Kemer"]
    F34["Faz 3.4 (Paket 3C): Betonarme & Celik (ReinforcedConcretePlanEmitter)"]
    QGF["Nihai Kalite Kapisi, PT_30..PT_34 & Devir Kapanisi"]

    F30 --> F32
    F31 --> F33
    F32 --> F33
    F33 --> F34
    F30 --> QGF
    F31 --> QGF
    F34 --> QGF
```

### Çakışmasız Dosya Kilidi & Sub-Ajan Atamaları

| Faz | Sub-Ajan | Sahiplendiği Dosyalar (Dosya Kilidi) | Model Profili |
| :--- | :--- | :--- | :--- |
| **`Faz 3.0`** | **Ajan 3.0-A** | `ModularBuildingPlanGraph.cs`, `IBuildingSchoolPlanEmitter.cs`, `PostAndFillLogCabinEmitter.cs` | Yüksek Akıl Yürütme |
| **`Faz 3.0`** | **Ajan 3.0-B** | `Stage1TimberSiteRigController.cs`, `Stage1RigidTimberBridge.cs` (`:7485` sıva + merdiven hacmi), `Stage1InteractivePlayController.cs` (`OnGUIInner`), `Stage1TimberBlueprintPlannerController*.cs` | Dengeli / Hızlı |
| **`Faz 3.1`** | **Ajan 3.1-A** | `RegionalAtmosphereSimulationSystem.cs`, `DynamicWindFieldSystem.cs`, `WeatherForecastInstrumentsSystem.cs`, `WorldLooseBuildSystem.cs`, `WorldHydrologyLedger.cs` | Yüksek Akıl Yürütme |
| **`Faz 3.1`** | **Ajan 3.1-B** | `Stage1InteractivePlayController.cs` (atmosfer/biyom/enstrüman/şimşek), `StratocraftProceduralClouds.shader`, `Stage1AtmosphereCloudAndRainRenderer.cs` | Dengeli / Hızlı |
| **`Faz 3.2`** | **Ajan 3.2-A** | `RigidTimberTypes.cs`, `ReducedAemBondEvaluator.cs`, `NotchedLogCabinEmitter.cs` (yeni), `Stage1TimberBlueprintPlannerController*.cs` | Yüksek Akıl Yürütme |
| **`Faz 3.3`** | **Ajan 3.3-A** | `TimberStaticEquilibriumSolver.cs`, `TimberBlueprintStructuralAnalyzer.cs`, `MasonryPlanEmitter.cs` (yeni), `Stage1RigidTimberBridge*.cs` | Yüksek Akıl Yürütme |
| **`Faz 3.3`** | **Ajan 3.3-B** | `ClothMatCraftingSystem.cs`, `PhysicalItemMeshFactory.cs`, `Stage1TimberInteriorController.cs`, `Stage1VisualHotbarAndInventoryUi.cs`, `SurvivalRecipeBookCatalog.cs` | Hızlı / Dengeli |
| **`Faz 3.4`** | **Ajan 3.4-A** | `ReinforcedConcretePlanEmitter.cs` (yeni), `TimberStaticEquilibriumSolver.cs`, `Stage1RigidTimberBridge*.cs` | Yüksek Akıl Yürütme |
| **`Faz 3.4`** | **Ajan 3.4-B** | `Stage1TimberSiteRigController.cs`, `PhysicalItemMeshFactory.cs`, `Stage1VisualHotbarAndInventoryUi.cs`, `SurvivalRecipeBookCatalog.cs` | Hızlı / Dengeli |
| **Tüm Fazlar** | **Ajan QA-PlayTester** | `Tests/StandaloneCoreTests/*.cs` + Unity MCP gerçek girdi PlayTesti (`PT_30..PT_34`) | Hızlı (`flash`) PlayTest + Yüksek QA İnceleme |

---

## 2. `Faz 3.0` — Merdiven Garantisi, `1×1` Dik Merdiven (`VerticalLadderHatch`), HUD & Sıva Onarımı

### Adım 2.1 — [`ModularBuildingPlanGraph.cs`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/ModularBuildingPlanGraph.cs): Veri Yapısı & Bileşen BFS'si

#### Öncesi (`:128-134, :243-244`) -> Sonrası
Kat başına tek merdiven sınırını kaldırıp `1×1` dik merdiven türünü ekliyoruz:

```csharp
// YENI ENUM
public enum ModularStairKind : byte
{
    Staircase13Step = 0,      // 1x2 hucre: 13 basamakli ahsap merdiven
    VerticalLadderHatch = 1   // 1x1 hucre: dar/kucuk odalar icin dik tirmanma merdiveni + tavan kapagi
}

// GUNCEL STRUCT (ModularBuildingPlanGraph.cs:128)
public struct ModularStairwellSpec
{
    public CellCoord OriginCell;      // 1x2 ise baslangic hucresi (c0), 1x1 ise tek delik hucresi
    public byte FromStory;
    public byte Direction4;           // 0=+Z, 1=+X, 2=-Z, 3=-X (dik merdivende sirt duvari yonu)
    public ModularStairKind StairKind;
    public byte ComponentIndex;
    public bool IsValid;
}

// SABIT HAVUZ BUYUTME (:243) — Her katta en fazla 4 bagimsiz kanat x 4 kat = 16 yuva
public const int MaxStairwellSlots = 16;
private readonly ModularStairwellSpec[] _stairwellSlots = new ModularStairwellSpec[MaxStairwellSlots];
private readonly byte[] _scratchCompIds = new byte[CellsPerStory]; // 576 B -> 0 B/kare GC!
private readonly short[] _scratchBfsQueue = new short[CellsPerStory];
public BuildingSchoolPlanKind School { get; private set; } = BuildingSchoolPlanKind.LogPostAndFill;
```

#### Bağlantılı Bileşen BFS + 2 Kademeli Otomatik Merdiven Algoritması (`AutoEnsureStairwellsForAllStoriesInternal`)

```csharp
private int LabelStoryComponentsZeroGc(int story)
{
    Array.Clear(_scratchCompIds, 0, CellsPerStory);
    byte compCount = 0;
    int off = story * CellsPerStory;

    for (int gz = 0; gz < GridDim; gz++)
    {
        for (int gx = 0; gx < GridDim; gx++)
        {
            int idx = gz * GridDim + gx;
            if (_scratchCompIds[idx] != 0 || (_cells[off + idx] & GridCellFlags.OccupiedRoom) == 0)
                continue;
            if (compCount >= 16) break;

            compCount++;
            int qHead = 0, qTail = 0;
            _scratchCompIds[idx] = compCount;
            _scratchBfsQueue[qTail++] = (short)idx;

            while (qHead < qTail)
            {
                int cur = _scratchBfsQueue[qHead++];
                int cx = cur % GridDim;
                int cz = cur / GridDim;

                // 4 komsuyu kontrol et: kapi veya acik gecis varsa ayni bilesene ekle,
                // tam dolu Solid ara duvar varsa gecme (kapali odaya ayri merdiven konur!).
                for (int d = 0; d < 4; d++)
                {
                    int nx = cx + (d == 1 ? 1 : d == 3 ? -1 : 0);
                    int nz = cz + (d == 0 ? 1 : d == 2 ? -1 : 0);
                    if ((uint)nx >= GridDim || (uint)nz >= GridDim) continue;
                    int nIdx = nz * GridDim + nx;
                    if (_scratchCompIds[nIdx] != 0 || (_cells[off + nIdx] & GridCellFlags.OccupiedRoom) == 0)
                        continue;
                    if (!CanPassBetweenAdjacentCells(story, cx, cz, nx, nz))
                        continue;

                    _scratchCompIds[nIdx] = compCount;
                    _scratchBfsQueue[qTail++] = (short)nIdx;
                }
            }
        }
    }
    return compCount;
}

// Her kat s = 0 .. StoryCount - 2 icin:
int compCount = LabelStoryComponentsZeroGc(s + 1); // Ust katta cikilacak her bagimsiz oda grubu
for (byte cid = 1; cid <= compCount; cid++)
{
    // 1) Bu bilesende zaten gecerli merdiven veya dik merdiven varsa dokunma
    if (HasValidStairForComponent(s, cid)) continue;

    // 2) Oncelik 1: 1x2 donuslu 13-basamakli ahsap merdiven
    if (TryFindBestSwitchbackStairwellForComponent(s, cid, out CellCoord bestC0, out byte bestDir))
    {
        AddOrUpdateComponentStairSlot(s, cid, bestC0, bestDir, ModularStairKind.Staircase13Step);
        added++;
        continue;
    }

    // 3) Oncelik 2 (ZORUNLU YEDEK): 1x1 Dik Tirmanma Merdiveni + Tavan Kapagi Boslugu
    if (TryFindBestVerticalLadderCellForComponent(s, cid, out CellCoord ladderCell, out byte wallDir))
    {
        AddOrUpdateComponentStairSlot(s, cid, ladderCell, wallDir, ModularStairKind.VerticalLadderHatch);
        added++;
    }
}
```

> [!IMPORTANT]
> **`ValidateAndRelocateStairwells()` (`:2710`) Düzeltmesi:** Artık `byStory[MaxStories]` kullanıp kat başına `1` yuvaya sıkıştırmayacak; `_stairwellSlots` dizisinin tamamı (`MaxStairwellSlots = 16`) üzerinde dönerek önce bileşendeki geçerli yuvaları koruyacak, sığmayanları yeniden konumlandıracak ve gerekirse anında `VerticalLadderHatch` yedeğine düşecektir.

### Adım 2.2 — [`PostAndFillLogCabinEmitter.cs`](file:///d:/oyun/Assets/_Stratocraft/Core/Construction/PostAndFillLogCabinEmitter.cs): `1×1` Boşluk Kesimi & Dik Merdiven Yayımı

**Öncesi (`:2514-2545`) -> Sonrası:**

```csharp
for (int i = 0; i < graph.Stairwells.Count; i++)
{
    ModularStairwellSpec st = graph.Stairwells[i];
    if (!st.IsValid || st.FromStory != supportStory) continue;

    CellCoord c0 = st.OriginCell;
    int gx0 = c0.X - graph.GridOriginX;
    int gz0 = c0.Z - graph.GridOriginZ;
    if ((uint)gx0 < GridDim && (uint)gz0 < GridDim) _stairCutMask[gz0 * GridDim + gx0] = 1;

    // YALNIZCA 1x2 Staircase13Step ise c1 hucresini ve ortadaki kirisi kes!
    // 1x1 VerticalLadderHatch tek hucreyi keser, komsu hucreye ve kirise dokunmaz!
    if (st.StairKind == ModularStairKind.Staircase13Step)
    {
        CellCoord c1 = ModularBuildingPlanGraph.StepCellDir4(c0, st.Direction4);
        int gx1 = c1.X - graph.GridOriginX;
        int gz1 = c1.Z - graph.GridOriginZ;
        if ((uint)gx1 < GridDim && (uint)gz1 < GridDim) _stairCutMask[gz1 * GridDim + gx1] = 1;
        // ... mevcut _horizBeamBlockedByStair / _vertBeamBlockedByStair ...
    }
}
```

Dik merdiven parçalarının üretimi (`EmitModularVerticalLadderHatch`):
- `c0Mid = CellToLocalCenterXZ(st.OriginCell)` etrafında, `st.Direction4` duvar kenarına `0.42m` yaslı `0.58m` eninde 2 dikey yan çıta (`FloorBeam` / `DagRequiredTool.TimberLog`, boy `storyH + 0.35m`) + `0.28m` aralıklı `11` basamak (`FloorPlank` / `DagRequiredTool.TimberPlank`, `PlanElementKind.VerticalLadderHatch`) üretir.

### Adım 2.3 — [`Stage1TimberSiteRigController.cs`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs): Mimari Dik Merdiven Tırmanma Hacmi

Mevcut `SimpleWoodenLadder` tırmanma fiziğini (`:1330-1458`) birebir paylaşan `16` yuvalı `0-GC` yapı içi merdiven kaydı:

```csharp
public struct ArchitectLadderVolume
{
    public Vector3 BaseWorldPos; // Alt kat taban merkezi
    public float YawDeg;         // Sirt duvari yonu
    public float HeightM;        // storyH (~3.10m) + 0.30m ust cikis
    public bool IsActive;
}

private readonly ArchitectLadderVolume[] _archLadders = new ArchitectLadderVolume[16];
public int ActiveArchLadderCount { get; private set; }

// ResolvePlayerScaffoldCollision (:1327) icinde:
for (int i = 0; i < _archLadders.Length; i++)
{
    if (!_archLadders[i].IsActive) continue;
    ref readonly ArchitectLadderVolume lv = ref _archLadders[i];
    Vector3 local = Quaternion.Inverse(Quaternion.Euler(0f, lv.YawDeg, 0f)) * (pPos - lv.BaseWorldPos);
    if (local.y >= -0.20f && local.y <= lv.HeightM + 0.15f &&
        Mathf.Abs(local.x) <= 0.46f + playerRadius &&
        Mathf.Abs(local.z) <= 0.56f + playerRadius)
    {
        onAnyLadder = true;
        onSimpleLadder = true;
        maxLadderCeilingY = Mathf.Max(maxLadderCeilingY, lv.BaseWorldPos.y + lv.HeightM);
        minLadderFloorY = Mathf.Min(minLadderFloorY, lv.BaseWorldPos.y);
        simpleLadderCeilingY = lv.BaseWorldPos.y + lv.HeightM;
        simpleLadderForward = Quaternion.Euler(0f, lv.YawDeg, 0f) * Vector3.forward;
    }
}
```
> `Stage1InteractivePlayController.cs:4445` ve `:4481` şartları `(_timberSiteRigCtrl.RigCount > 0 || _timberSiteRigCtrl.ActiveArchLadderCount > 0) && !isCreativeFlying` olarak genişletilir.

### Adım 2.4 — [`Stage1InteractivePlayController.cs:11183-11207`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs#L11183-L11207) & [`Stage1RigidTimberBridge.cs:7485`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs#L7485)

```csharp
// Stage1InteractivePlayController.cs (:11183-11207) — Yaratıcı Katalog / Kitap / Canta ustune cizme!
if (!string.IsNullOrEmpty(_lastTimberPreviewHudHint) &&
    !_isPlayerDeathScreenOpen &&
    !_escapeMenuCtrl.IsMenuOpen &&
    !hudInteractionBlocked) // !isArchitectPlannerHud yerine !hudInteractionBlocked
{
    float bw = Mathf.Min(Screen.width - 40f, 920f);
    GUI.Box(new Rect((Screen.width - bw) * 0.5f, 118f, bw, 30f), _lastTimberPreviewHudHint);
}
if (!_isPlayerDeathScreenOpen &&
    !_escapeMenuCtrl.IsMenuOpen &&
    _showAllHud &&
    (isArchitectPlannerHud || !hudInteractionBlocked))
{
    _blueprintPlannerCtrl.DrawBlueprintStabilityHud(_architectSiteCamera, PlayerCamera);
}
// (:11202) Kilic durus banner'ina da !hudInteractionBlocked eklenir!

// Stage1RigidTimberBridge.cs (:7485-7488) — Hedefli islak siva kurume sayaci bug onarimi:
if (cur < (byte)WallPlasterStage.ClayStrawPlasterWet)
{
    _wallPlasterStage[idx] = (byte)WallPlasterStage.ClayStrawPlasterWet;
    _wallPlasterCure01[idx] = 0f;
    _wetPlasterCount++; // EKSIK OLAN SAYAC ARTIRIMI!
    RebuildPieceMeshVisual(idx);
    affectedCount++;
}
```

### Adım 2.5 — `Faz 3.0` Somut NUnit Test Örneği (`Tests/StandaloneCoreTests/MultiStoryLadderAndSchoolCoreTests.cs`)

```csharp
[Test]
public void MultiStoryPlanner_DetachedWingsAnd1x1Tower_NeverMissVerticalAccess()
{
    var graph = new ModularBuildingPlanGraph();
    var flat = new FlatTerrainProbeSource(10f);

    // Kanat A: 3x3, 4 katli ana bina -> 1x2 Staircase13Step alir
    Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(0, 0), new CellCoord(2, 2), in flat), Is.True);
    // Kanat B: Ayrik 1x1 kule (4 katli, 1x2 merdiven sigmaz!) -> ZORUNLU 1x1 VerticalLadderHatch alir!
    Assert.That(graph.TryAddRoomRectFullHeightToStory(3, new CellCoord(6, 0), new CellCoord(6, 0), in flat), Is.True);

    int added = graph.AutoEnsureStairwellsForAllStories();
    // Toplam en az 6 dikey erisim: Kanat A icin 3 (0->1, 1->2, 2->3), Kanat B (1x1) icin 3 dik merdiven!
    Assert.That(graph.Stairwells.Count, Is.GreaterThanOrEqualTo(6));

    int ladderCountAtTowerB = 0;
    for (int i = 0; i < graph.Stairwells.Count; i++)
    {
        ModularStairwellSpec st = graph.Stairwells[i];
        if (st.OriginCell.X == 6 && st.OriginCell.Z == 0 && st.StairKind == ModularStairKind.VerticalLadderHatch)
            ladderCountAtTowerB++;
    }
    Assert.That(ladderCountAtTowerB, Is.EqualTo(3), "1x1 ayrik kulenin 3 kat gecisinde de dik merdiven zorunlu.");
}
```

---

## 3. `Faz 3.1` — Gezici Sinoptik Atmosfer Cepheleri & 8 Somut Bug Düzeltmesi

### Adım 3.1 — [`RegionalAtmosphereSimulationSystem.cs`](file:///d:/oyun/Assets/_Stratocraft/Physics/Systems/RegionalAtmosphereSimulationSystem.cs): Deterministik `SynopticPressureWaveField` + Coriolis

```csharp
// RegionalAtmosphereSimulationSystem icine eklenecek 0-GC deterministik sinoptik alan:
public static void EvaluateSynopticFieldAt(
    float worldX,
    float worldZ,
    double simTimeSeconds,
    int worldSeed,
    float ensoTe,
    out float synopticDeltaHpa,
    out float gradPdxHpaPerM,
    out float gradPdzHpaPerM,
    out float frontConvergenceUpdraftMps,
    out float boundaryMoistureBoostRh)
{
    // 1 oyun gunu = 3600s; siklon/antisiklon 2.8 - 3.6 oyun gunluk dalgayla (+X, +0.2Z) ilerler
    float uPhase = 7.2f; // m/s (1 oyun saatinde ~1.08 km -> 2048m domain'i ~2 saatte/cephede gecer)
    float domainW = 4800.0f;
    float seedOff = (worldSeed & 0x3FF) * 3.17f;

    synopticDeltaHpa = 0f;
    gradPdxHpaPerM = 0f;
    gradPdzHpaPerM = 0f;
    frontConvergenceUpdraftMps = 0f;

    // 4 gezici merkez: k=0,2 Alçak Basinc (Siklon, L), k=1,3 Yuksek Basinc (Antisiklon, H)
    for (int k = 0; k < 4; k++)
    {
        bool isLow = (k & 1) == 0;
        float ensoScale = isLow
            ? Math.Clamp(1.0f - (0.14f * ensoTe), 0.72f, 1.38f)  // La Nina derin firtina
            : Math.Clamp(1.0f + (0.14f * ensoTe), 0.72f, 1.38f); // El Nino yuksek basinc sirti
        float ampHpa = (isLow ? -26.0f : +18.0f) * ensoScale;
        float radiusM = isLow ? 680.0f : 820.0f;

        float centerX = ((float)(simTimeSeconds * uPhase) + k * 1200.0f + seedOff * (k + 1)) % domainW - (domainW * 0.5f);
        float centerZ = MathF.Sin((float)(simTimeSeconds * 0.00018) + k * 1.57f + seedOff) * 780.0f;

        float dx = WrapPeriodic(worldX - centerX, domainW);
        float dz = worldZ - centerZ;
        float inv2R2 = 1.0f / (2.0f * radiusM * radiusM);
        float gauss = MathF.Exp(-((dx * dx) + (dz * dz)) * inv2R2);
        float contrib = ampHpa * gauss;

        synopticDeltaHpa += contrib;
        gradPdxHpaPerM += contrib * (-2.0f * dx * inv2R2);
        gradPdzHpaPerM += contrib * (-2.0f * dz * inv2R2);

        // Alçak merkez yakininda cephe yukselme hizi (wSynoptic -> bulut & yagis tetikler)
        if (isLow && gauss > 0.22f)
        {
            frontConvergenceUpdraftMps += (gauss - 0.22f) * 1.45f;
        }
    }

    // Düşük basincta nemli hava akisi (%55..%92 RH), yuksek basincta kuru acik hava (%32..%50 RH)
    boundaryMoistureBoostRh = Math.Clamp(0.62f - (synopticDeltaHpa * 0.012f), 0.30f, 0.94f);
}
```

**`StepSingleSubstep` Entegrasyonu (`:710-762`)**:
1. `:710`: `thermalLow = -0.08f * (cell.SurfaceTempCelsius - baseSeaTempC);` (gündüz yalancı fırtına alarmı yok!).
2. `:714`: `_seaLevelPressureAnomHpa[i] = Math.Clamp(synopticDeltaHpa + thermalLow + latentCloudLow + vaporLow + ensoPressure, -42.0f, 34.0f);`
3. `:745-746`: **Coriolis + Ekman sapması** (`coriolis = 0.28f`, kuzey yarımküre alçak merkeze saat yönü tersi dönüş):
   ```csharp
   float targetU = prevWindX - (240.0f * dPdx) - (165.0f * dPdz) + (32.0f * dTsdx);
   float targetV = prevWindZ - (240.0f * dPdz) + (165.0f * dPdx) + (32.0f * dTsdz);
   ```
4. `:756`: Sınır hücrelerinde (`cx <= 1`) gelen rüzgârla `boundaryMoistureBoostRh * ComputeTetensSaturationVaporHpa(nextAirTempC)` buhar + alçak merkez yakınsaması (`frontConvergenceUpdraftMps`) eklenir -> **düz başlangıç vadisinde bile ~10–15 gerçek dakikada bir basınç düşer, barometre Zambretti `R..Z` / FitzRoy alarmı verir, ardından gerçek rüzgâr dönüşü ve yağmur/fırtına/kar yaşanır!**

### Adım 3.2 — Doğrulanan 8 Runtime Hatasının Öncesi / Sonrası Kod Değişiklikleri

1. **Barometre 3 Saatlik Halka (`WorldLooseBuildSystem.cs:586`):**
   ```csharp
   // ONCESI: const double historyShiftIntervalGameSec = 2700.0; // HATALI: 3 oyun GUNU (10.800 sn)!
   // SONRASI: 1 oyun gunu = 3600s -> 1 oyun saati = 150s -> 3 oyun saati = 450s (4 slot * 112.5s)
   const double historyShiftIntervalGameSec = StratocraftConstants.SecondsPerInGameDay * (3.0 / 24.0) * 0.25; // 112.5s
   ```
2. **Yağmur Ölçer & Hidroloji Gün Sabiti (`WeatherForecastInstrumentsSystem.cs:487`, `WorldHydrologyLedger.cs:144`):**
   ```csharp
   // WeatherForecastInstrumentsSystem.cs:487: 86400.0f -> StratocraftConstants.SecondsPerInGameDay (3600.0f)
   // Ayrica WorldLooseBuildSystem.cs: PlacedWeatherInstrumentRecord.DryGapTimerGameSec:
   if (precip <= 0.01f) { rec.DryGapTimerGameSec += dt; if (rec.DryGapTimerGameSec >= 450f) rec.CurrentStormAccumulatedMm = 0f; }
   else { rec.DryGapTimerGameSec = 0f; }
   ```
3. **İlkbahar Gün 1 Ekinoks Fazı (`RegionalAtmosphereSimulationSystem.cs:1216`):**
   ```csharp
   // ONCESI: float orbitalRad = ((float)dayInYear - 80.0f) * (2.0f * MathF.PI / 365.0f); // Gun 0 = -23.0° Kis!
   // SONRASI: Day 0..90 Ilkbahar -> Gun 0 Ekinoks (0°), Gun 91 Yaz (+23.44°), Gun 273 Kis (-23.44°)
   float orbitalRad = (float)dayInYear * (2.0f * MathF.PI / 365.0f);
   ```
4. **Rüzgâr Pusulası Geldiği Yön (`WeatherForecastInstrumentsSystem.cs:457` & `Stage1InteractivePlayController.cs:12786`):**
   ```csharp
   // ONCESI: float angleDeg = MathF.Atan2(vx, vz) * Rad2Deg;   // GITTIGI yon (Bati ruzgarina Dogu diyordu!)
   // SONRASI: float angleDeg = MathF.Atan2(-vx, -vz) * Rad2Deg; // Meteorolojik GELDIGI yon (+X ruzgari -> 270° Bati!)
   ```
5. **Yamaca Bağlı Sahte Sağanak Düzeltmesi (`DynamicWindFieldSystem.cs:198-204`):**
   ```csharp
   // StationPressureHpa yerine deniz seviyesine indirgenmis basinc kullan:
   float pWest = WeatherForecastInstrumentsSystem.ComputeSeaLevelReducedPressureHpa(
       cW.StationPressureHpa, atmosphere.GetCellTerrainHeight(cx - 1, cz), cW.AirTempCelsius);
   // Ayni sekilde pEast, pSouth, pNorth -> dag yamacinda 0 sahte gradyan!
   ```
6. **Biyom Sıcaklık Birleşimi & Çift Gece Düşümü İptali (`Stage1InteractivePlayController.cs:6803-6815`):**
   ```csharp
   // Tum biyomlarda atmosfer dinamigi + biyom baz sicakligi birlesir:
   float synopticDelta = _currentPlayerAtmosphereCell.AirTempCelsius - 17.5f;
   float combinedBaseTemp = biomeBaseTemp + synopticDelta * 0.55f;
   // Gece sogumasi zaten _currentPlayerAtmosphereCell.AirTempCelsius icinde oldugu icin isNightTime: false gecilir!
   ```
7. **Başlatma & Anemometre (`Stage1InteractivePlayController.cs:1551, :6799, :12775`):**
   - `:1551` `RefreshAllTerrainFromSampler(reinitializeAtmosphere: true, totalWorldSeconds: _totalSimulatedGameSeconds);`
   - `:1552` `_seasonWeatherSystem.BindRegionalAtmosphere(_regionalAtmosphereSystem);`
   - `:12775` Anemometre `DynamicWindFieldSystem.EvaluateLocal3DWind(...)` okur (kapalı evde `0 m/s`, kule tepesinde yüksek rüzgâr).
8. **3B Şimşek Çizgisi & İç Mekân Yağmur Maskesi (`StratocraftProceduralClouds.shader`):**
   - Şimşek düştüğünde `LineRenderer` kırık zigzag yayı (`0.18s`) ve `Shader.SetGlobalFloat("_PlayerUnderRoof01", ...)` ile kapalı oda altında yağmur perde alfa kırpımı uygulanır.

---

## 4. `Faz 3.2` — Paket 3A: Sütunsuz Yığma Kütük / Çantı Ev (`LogCabinNotched`)

### Adım 4.1 — Tek Fiziksel Hakeme Ortak Çok-Ekollü Veri Katmanı (`0 B GC`)

[`RigidTimberTypes.cs`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs) & [`Stage1RigidTimberBridge.cs`](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs):

```csharp
public enum RigidTimberPieceKind : byte
{
    Log = 0, Post = 1, Beam = 2, Plank = 3, Rafter = 4, Brace = 5, TieBeam = 6, RidgeBeam = 7, RoofSheathing = 8,
    // YENI 9..18 (Faz 3.0 - 3.4):
    MasonryBlock = 9, ArchVoussoir = 10, ArchKeystone = 11, FormworkPanel = 12, ShoringProp = 13,
    RebarCage = 14, ConcreteElement = 15, SteelHBeam = 16, SteelDeck = 17, LadderRungFrame = 18
}

public enum TimberJoineryKind : byte
{
    FrictionOnly = 0, SaddleNotch = 1, Dovetail = 2, Pegged = 3, JoistPocket = 4, GroovedChannel = 5,
    SideMortisePegged = 6, IronNailed = 7, RopeLashed = 8, MortarBonded = 9,
    // YENI 10..13:
    DryStoneInterlock = 10, KeystoneLock = 11, ConcreteMonolithicPour = 12, SteelTorqueBolt = 13
}

[Flags]
public enum TemporarySupportFlags : byte
{
    None = 0,
    IsTemporarySupport = 1 << 0, // WoodenArchCentering / TelescopicShoringProp / SteelGuyWireBrace / Formwork
    IsCompactedOrTamped = 1 << 1,
    IsVibratedConcrete = 1 << 2,
    IsFormworkStripped = 1 << 3
}
```

**`Stage1RigidTimberBridge` SoA Dizileri (tahsis yalnızca parça kapasitesi büyürken):**
- `private byte[] _pieceMaterialId;` (`MaterialIdCatalog` `126..152` veya ağaç)
- `private byte[] _pieceRole;` (`StructuralElementRole` `0..63`)
- `private byte[] _pieceMortarType;` (`MortarType` `0..6`)
- `private float[] _pieceCureRatio01;` (`[0f..1f]`)
- `private float[] _pieceMaturityDegSec;` (`Nurse-Saul M(t)` için)
- `private byte[] _pieceTempFlags;` (`TemporarySupportFlags`)

**[`ReducedAemBondEvaluator.cs`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/ReducedAemBondEvaluator.cs) İçinde Islak Harç Dayanım Ölçeklemesi:**
```csharp
float cureScale = kind == TimberJoineryKind.MortarBonded
    ? MortarConstants.EvaluateStrengthScale(cureRatio01) // 0.28f + 0.72f * MathF.Pow(cure01, 0.75f)
    : 1.0f;
float maxTensileN = spec.TensileStrengthPa * area * cureScale;
float baseShearN = spec.ShearCohesionPa * area * cureScale;
```

### Adım 4.2 — `NotchedLogCabinEmitter` Somut Uygulaması

- **Dosya:** `Assets/_Stratocraft/Core/Construction/NotchedLogCabinEmitter.cs : IBuildingSchoolPlanEmitter`
- **Gerçek Çantı Geometrisi:**
  1. **Sütun Yok (`L1_Post = 0`):** Köşe ve duvar altlarına yatay taş/ahşap pabuç (`SillLog` -> `L0_FoundationPit` taş temel yatağına bağlanır).
  2. **`0.30m` Köşe Çıkıntısı (`LogCrownOverhangM = 0.30f`) & Yarım-Çap Basamak (`Stagger`):** Gerçek kurtboğazı çantıda X eksenindeki duvar kütükleri Z eksenindeki duvar kütüklerinden `coursePitch * 0.5f` (`~0.172m`) yarım sıra yüksekte durur ki dik açıdaki kütükler birbirinin üstündeki eyer boğazına tam otursun:
     ```csharp
     bool isAxisX = MathF.Abs(bay.WorldB.X - bay.WorldA.X) >= MathF.Abs(bay.WorldB.Y - bay.WorldA.Y);
     float staggerY = isAxisX ? 0f : (coursePitch * 0.5f);
     float notchedSpanLen = baySpanM + 2.0f * LogCrownOverhangM; // Iki ucta 30'ar cm tasak!
     ```
  3. **Baltayla Boğaz Şartı:** Her kütük düğümünde `NeedsPostGrooveOrMortise = true` (`EndSaddleNotchMask`). Kertiksiz ham yuvarlak kütük konduğunda `TimberStaticEquilibriumSolver` 2. sıradan itibaren yalnızca `FrictionOnly` bağla yana yuvarlanıp düşmesini zorlar.
  4. **Kapı & Pencere `BuckFrame` Kasası:** Açıklık kenarlarına dikme köşe sütunu yerine üstten oturma paylı kayar `BuckFrame` (`>= 2.20m × 1.24m`) konur.

### Adım 4.3 — Oyuncu Gözünden Çantı Ev İnşa Adımları
1. `[N]` -> Üstten **Ekol: `2: Yığma Çantı`** seç -> oda sürükle -> `[N]` kapat.
2. `[1] Kürek` ile yalnızca temel izini düzle -> köşesiz yatay `SillLog` (eşik kütük) koy -> `[F]`/`[E]` sabitle.
3. Duvar kütüğünü `[2] Balta` (Mod `2: Yanal Kertik / Boğaz`) ile iki ucundan oy (`EndSaddleNotchMask = 3`) ve mihenk üstüne yerleştir (`0.30m` köşe çıkıntısı oturur; oymadan koyarsan 2. sırada yuvarlanır!).
4. Kapı boşluğuna `BuckFrame` kasayı ve menteşeli kapıyı tak; kalkan & çatıyı ört; yosun/kil ile `Chinking` yaparak evi sızdırmaz/sıcak hale getir.

---

## 5. `Faz 3.3` — Paket 3B: Taş & Tuğla Yığma (`MasonryPlanEmitter`) + Harç Kürlenme + Heyman Kemer

### Adım 5.1 — Mevcut Çözücüye Yığma + Heyman Kemer + Islak Harç Bağlantısı

Halihazırda [`TimberStaticEquilibriumSolver.cs:76-301`](file:///d:/oyun/Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs#L76-L180) içinde hazır duran `EvaluateMasonrySpanAndArchRule` ve `CanStripArchOrFormworkSafely` doğrudan aktif ada çözücüsü `EvaluateDirtyIslandWithSnow` (`:895-960`) içine bağlanır:

```csharp
// EvaluateDirtyIslandWithSnow (:925 sonrasi — ahsap olmayan parcalar icin)
byte matId = pieceMaterials[idx];
StructuralElementRole role = (StructuralElementRole)pieceRoles[idx];
MortarType mortar = (MortarType)pieceMortars[idx];
float cure01 = pieceCureRatios[idx];

StructureMaterialMechanicsProfile matProf = StructureMaterialCatalog.GetProfile(matId);
// 1) Basinc ezilmesi: sigma_c = accumulatedLoadN / areaM2
float areaM2 = MathF.Max(0.02f, p.HalfExtents.X * p.HalfExtents.Z * 4f);
float compStressPa = (accumulatedLoadN[localIdx] / areaM2);
float maxCompPa = matProf.CompressiveStrengthMPa * 1e6f * MortarConstants.EvaluateStrengthScale(cure01);
if (compStressPa > maxCompPa) MarkOverstressedCollapse(localIdx, CollapseReason.CompressionCrush);

// 2) Yigma Aciklik, Islak Harc Yigilma & Kemer Kalibi / Kilit Tasi Kontrolu
MasonrySpanRuleOutcome masonryRule = EvaluateMasonrySpanAndArchRule(
    role, matId, mortar, cure01, isGrounded, clearSpanM,
    hasLintelOrArchSupport, hasCenteringOrFormwork, hasKeystoneLocked, stackedUncuredCourses, isCompacted);
if (masonryRule != MasonrySpanRuleOutcome.Valid)
{
    MarkOverstressedCollapse(localIdx, MapMasonryOutcome(masonryRule));
}

// 3) Heyman Kemer Yatay Itki Kontrolu: H = gamma * W_tot * L / (8 * f)
if (role == StructuralElementRole.ArchVoussoir || role == StructuralElementRole.ArchKeystone)
{
    float thrustN = 1.00f * archTotalLoadN * archSpanM / MathF.Max(0.25f, 8.0f * archRiseM);
    if (thrustN > availableAbutmentOrTieCapacityN)
        MarkOverstressedCollapse(localIdx, CollapseReason.ArchLateralThrust);
}
```

**Canlı Harç & Beton Kürlenme Adımı (`Stage1RigidTimberBridge.StepStructuralMortarAndConcreteCuring`):**
- Her kare bütçeli havuz üzerinden `_pieceMortarType[idx] != MortarType.None && _pieceCureRatio01[idx] < 1.0f` olan parçaları günceller:
  - Yaratıcı Modda (`isCreative == true`): `cure = 1.0f`.
  - Survival'da: mevcut `TimberStaticEquilibriumSolver.StepMortarCuringDetailed(mortar, cur, dt, underRain, ambientTempC)` çağrılır -> açık yağmurda `LimeMortar`/`ClayMortar` yıkanır (`HorasanMortar` yağmura bağışıktır!), `-3°C` altında don çatlağı oluşur!

### Adım 5.2 — `MasonryPlanEmitter` & `ShapeKind == 2` Özel Kemer/Taş Geometrisi
- **`MasonryPlanEmitter.cs` (`School => BuildingSchoolPlanKind.StoneMasonry`):**
  - `L0_FoundationPit`: `>= 0.60m` derin temel hendeği + moloz/harç pabucu.
  - `L2a_WallLog` (Yığma sıra katmanı): `RunningBond` / `EnglishBond` şaşırtmalı `AshlarBlock` veya `FiredClayBrick` sıraları + köşelerde `Quoin` kilit taşları (`PrimaryTool = TrowelOrMortar`).
  - `> 2.20m` açıklıklar için otomatik **`WoodenArchCentering`** (geçici kalıp), iki yandan yükselen **`ArchVoussoir`** ve tepe **`ArchKeystone`**.
  - Kat arası ahşap/demir **`Hatıl (RingBeam)`** + `FloorJoistIronStrap`, üzeri kiremit (`RoofClayTile`) veya ahşap kalkan çatı.
- **`RebuildSingleBakedTimberChunk` (`ShapeKind == 2`, `:10456`):** Kemer taşları (`trapezoid voussoir`), kilit taşı kama prizması ve kemer ahşap kalıp yayını `_pieceCustomLocalTris[idx]` üzerinden doğrudan `16×16m` statik chunk mesh'ine pişirir (`+0.0 MB` VRAM).

### Adım 5.3 — Oyuncu Gözünden Taş & Tuğla Ev İnşa Adımları
1. `MasonryKiln` (Kireç & Tuğla Fırını): Kireçtaşı yak (`900°C`, `35s`) -> `QuicklimePowder`; kil kalıbı pişir (`950°C`, `30s`) -> `FiredClayBrick` & `RoofClayTile`.
2. `MortarMixingTrough`: `[Shift+E]` sönmemiş kireci suyla söndür (`SlakedLimePaste`), `[E]` ile `+Kum + Su` -> `MortarBucket` (veya `+Kırık Tuğla` -> su geçirmez `HorasanMortar`).
3. `MasonsChiselTable`: Taşı yont -> `AshlarBlock`, `ArchVoussoir`, `ArchKeystone`.
4. Şantiyede: Temel hendeği kaz -> şaşırtmalı taş/tuğlayı `MortarBucket` + `ToolTrowel` (Mala) ile ör -> aynı anda 2 sıradan fazla ıslak örme -> kapı/pencere kemerine önce `WoodenArchCentering` koy -> taşları diz -> **`ArchKeystone` çak** -> harç priz alınca (`>= 0.45`) kalıbı `[K]` ile `%100` geri sök!

---

## 6. `Faz 3.4` — Paket 3C: Betonarme & Çelik İskelet (`ReinforcedConcretePlanEmitter`)

### Adım 6.1 — Nurse-Saul (`ASTM C1074`) Olgunluk & Vibrasyon Kürlenmesi

```csharp
public static void StepNurseSaulConcreteMaturity(
    ref float maturityDegSec,
    ref float cureRatio01,
    ref byte tempFlags,
    float ambientTempCelsius,
    float gameDeltaSeconds,
    bool isCreative)
{
    if (isCreative)
    {
        cureRatio01 = 1.0f;
        return;
    }
    if (gameDeltaSeconds <= 0f || cureRatio01 >= 1.0f) return;

    // ASTM C1074 Datum Sicakligi T0 = 0°C -> Sifirin altinda hidratasyon DURUR!
    float deltaT = MathF.Max(0.0f, ambientTempCelsius - 0.0f);
    if (deltaT <= 0.01f)
    {
        // Cok taze beton (<0.25) donarsa kalici don hasari alir (nihai dayanimi %65'e iner)
        return;
    }

    // Referans tasarim: 20°C'de 600 oyun saniyesi => M_full = 20 * 600 = 12.000 °C·sn
    // 90s (%22.5 = 2.700 °C·sn) -> yan kalip sokulebilir
    // 300s (%75.0 = 9.000 °C·sn) -> doseme alti TelescopicShoringProp dikmeleri sokulebilir!
    const float FullMaturityDegSec = 12000.0f;
    maturityDegSec = MathF.Min(FullMaturityDegSec, maturityDegSec + (deltaT * gameDeltaSeconds));
    float rawProgress = maturityDegSec / FullMaturityDegSec;

    // Vibrator uygulanmadiysa ic bosluk (segregasyon) nedeniyle tavan dayanim %55'te kalir!
    bool isVibrated = (tempFlags & (byte)TemporarySupportFlags.IsVibratedConcrete) != 0;
    float qualityCap = isVibrated ? 1.00f : 0.55f;
    cureRatio01 = Math.Clamp(rawProgress * qualityCap, 0f, qualityCap);
}
```

### Adım 6.2 — `ReinforcedConcretePlanEmitter` & Çelik İskelet (`SteelFrame`)
- **`ReinforcedConcretePlanEmitter.cs` (`School => BuildingSchoolPlanKind.ReinforcedConcrete`):**
  1. `L0_FoundationPit`: Çukur + grobeton + L-filiz `SteelRebarBundle`.
  2. `L1_Post` & `L2b_FloorBeamOrPlate`: Kolon/kiriş yanlarına `FormworkTimberBoard` + **`SteelRebarBundle`** + **`FreshConcreteBucket`** + **`ToolConcreteVibrator`**.
  3. `L3_FloorDeckOrStair`: Döşeme altına zorunlu `TelescopicShoringProp` dikme ızgarası + döşeme donatısı + taze beton + vibratör (`300s` dolmadan dikme sökülürse `CanStripArchOrFormworkSafely == false` -> döşeme çöker!).
  4. **Çelik İskelet Varyantı:** `SteelAnchorBoltSet` -> `SteelHBeamColumn` + geçici `SteelGuyWireBrace` -> `SteelXBraceAndDeck` + `ToolTorqueWrench` (`SteelTorqueBolt`) -> dikmesiz `10–14m` `CorrugatedSteelDeck`.
- **NUnit Sözleşme Testi (`Tests/StandaloneCoreTests/ConcreteAndSteelContractTests.cs`):**
  - `T_RC1`: `20°C`'de `90s`'de yan kalıp güvenli sökülür ama döşeme dikmesi sökülünce (`cure < 0.75`) döşeme çöker; `300s` sonrası güvenli sökülür.
  - `T_RC2`: `-2°C` soğuk cephede `M(t)` sıfır ilerler (donma kilidi).
  - `T_RC3`: `ToolConcreteVibrator` uygulanmamış kiriş tavan dayanımı `%55`'te kalır (`1.8x` yükte kırılır).

---

## 7. Kalite Kapısı ve Gerçek Girdi Unity PlayTest Matrisi (`PT_30..PT_34`)

Her faz kapanışında sırayla:
1. `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj --configuration Release` (`%100 PASS, 0 Uyarı`)
2. Unity `6000.6.7f1` `script_recompile` (`0 Error / 0 Warning`)
3. `Assets/_Stratocraft/Voxel/Fluids/` **`0 diff`** + sabit yol (`D:\oyun`, `C:\Users`) **`0` eşleşme** + `VRAM < 16.0 MB` (`+0.0 MB`) + kalıcı `GC = 0 B/kare`
4. Gerçek girdi PlayTesti (`0` `script_eval`, `down`+`up` çiftleri):
   - **`PT_30`**: `1×1` çok katlı kulede otomatik `VerticalLadderHatch` + ayrık kanatta `Staircase13Step` + Katalog açıkken `0` HUD taşması
   - **`PT_31`**: Gezici sinoptik alçak basınç cephesi (`Barometre FitzRoy`) -> rüzgâr dönüşü ve yağmur/fırtına oluşumu
   - **`PT_32`**: `LogCabinNotched` (0 köşe direği, `0.30m` çantı çıkıntısı, `BuckFrame` kapı)
   - **`PT_33`**: `StoneMasonry` (`MasonsChiselTable` / `MasonryKiln` + `MortarBucket` + `WoodenArchCentering` + `ArchKeystone`)
   - **`PT_34`**: `ReinforcedConcrete` (`FormworkTimberBoard` + `TelescopicShoringProp` + `SteelRebarBundle` + `FreshConcreteBucket` + `ToolConcreteVibrator` + Nurse-Saul priz)
