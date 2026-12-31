# DOK4 — Adım Adım Geliştirme Planı: `Faz S0 -> Faz S5` Teknik Uygulama ve Doğrulama

> **Doküman Seti Gezinme:** [DOK1: Hedef & Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug & Akış](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri & Literatür Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **[DOK4: Adım Adım Geliştirme Planı](DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)**

---

## 1. Plan Özeti, Mimari Kısıtlar ve Bağımlılık Diyagramı

Bu geliştirme planı, [DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)'deki **"Oyunda Hiçbir Şey Uçamaz"** anayasasını, [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de satır satır tespit edilen 4 kök nedeni ve [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)'te seçilen **3-Katmanlı Olay-Tabanlı Hibrit Statik Mimari**yi 6 ardışık fazda (`Faz S0 -> Faz S5`) hayata geçirir.

### 1.1 Değişmez Mühendislik Kısıtları
- **`DEC-05` Kilidi (`0 diff`):** 6 dondurulmuş akışkan dosyasına (`FluidCell16.cs`, `FluidSimulationSystem.cs`, `FluidCellularAutomataJob.cs`, `ChunkFluidActivityMask.cs`, `FluidSurfaceSkirtMesher.cs`, `StratocraftFluidSurface.shader`) hiçbir fazda **dokunulmayacaktır**.
- **Ratchet & Dosya Boyutu Uyumu (`Tools/DevGuards/ratchet-baseline.json`):**
  - `Stage1RigidTimberBridge.cs` (`19,235 / 19,240` — yalnızca `5` satır boşluk!) içine yeni algoritma **yazılmayacaktır**; yalnızca `ReevaluateStaticEquilibrium` içinde tek satırlık `IRigidTimberIslandSolver` çağrısı + başlangıçta `StripUnderminedGroundAnchors` çağrısı eklenecektir (net `<= +3` satır veya eski yardımcı çıkarılarak `<= 0` net satır).
  - Tüm yeni `.cs` dosyaları `<= 800` satır (`NewFileMaxLines`), `#nullable enable`, `0-GC` Burst/blittable kurallarına uyacaktır.
- **Taşınabilirlik:** Sıfır sabit mutlak yol, tüm `.ps1` betikleri saf ASCII.

### 1.2 Faz Bağımlılık Diyagramı

```mermaid
flowchart TD
    S0["Faz S0: Zemin Ankraj Anlik Senkron + Temel Otomatik Geri Dolgusu (Backfill)"]
    S1["Faz S1: Baca Yapisal Ankraj + Cati Deligi + 32 Derece Donma Duzeltmesi"]
    S2["Faz S2: Yuzen Voxel Ada Supurucusu (Duzleme, Kazi, TNT, KaliciYapi Siniri)"]
    S3["Faz S3: Super-Element Birlestirici + 6-DOF CSR Sparse DSM Burst PCG Cozucu"]
    S4["Faz S4: Eurocode Kesit Kirilma + Kademeli Konsol / Domino / Darbe Zinciri"]
    S5["Faz S5: F2 Canli Test Senaryolari + T-S01..T-S15 + PlayMode ve Quality Gate"]

    S0 --> S1
    S0 --> S2
    S0 --> S3
    S1 --> S4
    S2 --> S5
    S3 --> S4
    S4 --> S5
```

---

## 2. Faz S0 — Temel Otomatik Toprak Geri Dolgusu (Backfill) ve Anlık Zemin Ankrajı

**İnsan Diliyle Ne Yapıyoruz?**
Ev temeli için açılan çukurun çevresindeki `0.35 m` açık hendek ve subasman altındaki boşluk, temel perdesi ile subasman tamamlandığında otomatik olarak doğal zemin toprağıyla geri doldurulacak. Ayrıca bir yapı kurulduğu veya değiştiği anda altındaki toprağın gerçekten dolu olup olmadığı `0.25 sn` beklemeden anında kontrol edilecek.

**Teknik Uygulama:**
- **Yeni Dosya:** `Assets/_Stratocraft/Construction/FoundationBackfillService.cs` (`<= 450` satır, `#nullable enable`)
- **Mevcut Dosya Kancaları (Minimal):**
  - `Assets/_Stratocraft/Construction/HouseConstructionPipeline.cs` — `FoundationPitPlan` içine `BackfillSoilMaterialId` (kazı sırasında zeminden örneklenen doğal toprak/çim malzemesi) ve `BackfillFoundationPit(...)` çağrısı.
  - `Stage1RigidTimberBridge.UniversalPhysics.cs` (`SpawnStagedSchoolHouseFromEmits`) & `Stage1InteractivePlayController.cs` (`OnFinalizeStage` ve FPS `ExcavateSingleFootprint` sonrası temel perde tamamlanma kancası).
  - `Stage1RigidTimberBridge.ReevaluateStaticEquilibrium` başına `VoxelDirectGroundSupportEvaluator.StripUnderminedGroundAnchors(...)` eklenmesi (spawn anında altı boş `Flags & 2` parçaları `0.25 s` Watchdog beklemeden yakalar).

```csharp
#nullable enable
namespace Stratocraft.Construction
{
    public readonly struct FoundationBackfillRequest
    {
        public readonly FoundationPitPlan PitPlan;
        public readonly byte SurfaceSoilMaterialId;
        public readonly byte SubSoilMaterialId;
        public readonly bool FillUnderSubfloorVoid;
        public readonly bool IncludeOuterTrenchMargin;
    }

    public readonly struct FoundationBackfillResult
    {
        public readonly int VoxelsFilled;
        public readonly int DirtyChunkCount;
        public readonly bool SubfloorFullyBacked;
    }

    public static class FoundationBackfillService
    {
        public static FoundationBackfillResult ExecuteBackfill(
            in FoundationBackfillRequest request,
            IWorldVoxelReadWriter voxelWorld,
            System.ReadOnlySpan<Unity.Mathematics.float3> occupiedConcreteMinMaxAabbs);
    }
}
```

- **Kural:** Geri dolgu yalnızca `vox == 0u` (hava) olan ve `occupiedConcreteMinMaxAabbs` (radye, temel perdesi, bodrum içi, kapı eşiği) ile kesişmeyen hendek/subasman altı hücrelere `CrystalTerrainFlattenUtility.PackCrystalImmuneBackfillSoilVoxel` ile yazılır; etkilenen chunk'lar tek toplu geçişte yeniden meshlenir.

---

## 3. Faz S1 — Baca Ankrajı, Çatı Geçişi ve `32°` Donma Düzeltmesi

**İnsan Diliyle Ne Yapıyoruz?**
Şömine ve bacası artık betonarme çatıdan hayalet gibi geçen, `6 cm` boşluk görünce `32°` yana yatıp donan bir mobilya olmayacak. Çatı ve ara kat döşemelerinde bacanın geçeceği temiz bir boşluk bırakılacak; şömine ve baca şaftı zemin döşemesine, yan duvara ve çatı yakasına gerçek ankraj bağlarıyla tutunacak. Altı veya yan taşıyıcısı yıkılmadan asla devrilmeyecek; yıkılırsa duvar/çatı çarpışmasıyla gerçekçi düşecek.

**Teknik Uygulama:**
- **Yeni Dosya:** `Assets/_Stratocraft/Construction/ChimneyStructuralAnchorAdapter.cs` (`<= 450` satır, `#nullable enable`)
- **Mevcut Dosya Düzenlemeleri:**
  - `ReinforcedConcretePlanEmitter.cs` & `MasonryPlanEmitter.cs`: Şömine konumu `local = (-2.15, 0, +2.15)` etrafında ara kat ve çatı döşeme üretiminde `0.90 m x 0.90 m` baca boşluğu (`ChimneyShaftClearanceAabb`) açılması ve çevresine 4 kenarlık yaka kirişi/ankraj noktası tanımlanması.
  - `Stage1TimberInteriorController.cs`:
    - `StoneFireplaceWithChimney` için tam yükseklik çarpışma kutusu (`FallbackSize.y = 7.20f`) ve `ChimneyStructuralAnchorAdapter` ile `RigidStructurePiece` taban + ara kat + çatı yanal bilezik bağlaması (`CornerBond4Interface` / ankraj referansı).
    - `StepSingleFixtureSupportAndGravity` (`satir 2340, 2384-2416`): `Faz S0` backfill ile subasman altı desteklenirken, ek güvenlik olarak küçük oturma farklarında (`<= 0.12 m`) dikey oturma (`snap`) uygulanır; `ToppleTiltDeg` yalnızca alt destek veya tüm yanal ankrajlar gerçekten koptuğunda artar ve `landed == true` anında fiziksel zemin/duvar temasıyla düzeltilir (asla `32°` havada/çatıda kilitlenmez).

---

## 4. Faz S2 — Yüzen Voxel Ada Süpürücüsü (Düzleme, Kazı, TNT ve `KaliciYapi` Düzeltmesi)

**İnsan Diliyle Ne Yapıyoruz?**
Şantiye düzleme, temel kazısı veya TNT patlaması sonrasında arka planda gökyüzünde asılı kalan tekil toprak, kaya ve ağaç/yaprak küpleri tamamen bitecek. Her kazıdan sonra çevrede anakarayla bağlantısı kopan parçalar taranacak; küçük parçalar temizlenecek/enkaza dönüşecek, büyük kopuk kütleler ise aşağı düşecek.

**Teknik Uygulama:**
- **Yeni Dosya:** `Assets/_Stratocraft/Physics/Voxel/FloatingVoxelIslandSweeper.cs` (`<= 500` satır, `#nullable enable`)
- **Algoritma (Burst-Uyumlu 6-Komşulu BFS Bağlantılı Bileşen Taraması):**
  1. Kazı/patlama sınırlayıcı kutusunun `+3` voxel genişletilmiş sınırındaki (halo) tüm dolu vokseller tohumlanır.
  2. Her bağlı bileşen, kazı bölgesi dışındaki gerçek anakaya / alt zemin tabakasına (`Y <= minGroundAnchorY` veya sınır dışı kesintisiz zemin) ulaşıp ulaşmadığı için taranır.
  3. Anakaraya ulaşamayan bileşenlerde:
     - `VoxelCount <= 16` (veya tekil ağaç yaprağı/dal artığı): Doğrudan `0u` ile temizlenir + isteğe bağlı hafif toz/enkaz efekti.
     - `VoxelCount > 16`: `Stage1StructuralCollapseBridge.EvaluateCollapseAroundSeed` üzerinden `FallingStructureCluster` olarak aşağı düşürülür.
- **Bağlanacak 3 Kazı Noktası ([DOK2 Bölüm 5](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)):**
  1. `Stage1InteractivePlayController.PrepareConstructionSitePadAndKit` (`satir 18281-18371`): Düzleme bitiminde hem ağaç gövde-yaprak temizliği (`checkTreeFell: true`) hem `FloatingVoxelIslandSweeper.SweepRegion(...)`.
  2. `VoxelDirectGroundSupportEvaluator.CarveAxisAlignedBoxAir` (`satir 204-236`): Kazı bitiminde `SweepRegion(...)`.
  3. `Stage1InteractivePlayController.cs` TNT arazi kazısı (`satir 20998-21063`): Patlama krateri etrafında `SweepRegion(...)`.
- **`Stage1StructuralCollapseBridge.cs` (`satir 401-560`) Düzeltmesi:** `LocalTerzaghiRadiusSqXZ` dışındaki veya `MaxTerzaghiDomeThicknessBlocks` üstündeki voksellere körü körüne `BlokKokenDurumu.KaliciYapi` (gökyüzü anakayası) basılması kaldırılır; yalnızca gerçek 4-yanal hapisli (`N_lat == 4`) veya doğrudan alt-zemine bağlı doğal kaya tabakası sabit sayılır.

---

## 5. Faz S3 — Süper-Eleman Birleştirici + 6-DOF CSR Sparse DSM Burst PCG Çözücü

**İnsan Diliyle Ne Yapıyoruz?**
Eski "iki eksenden biri tutuyorsa konsol yok say, ağırlığın %45'ini sil" sezgisel çözücüsünün yerine gerçek bir 3B mühendislik statik çözücüsü kuruyoruz. 1.600 tuğlalı bir evi anında `~80` ana yapısal düğüme birleştirip, her kolonun, kirişin ve döşemenin gerçek eğilme, kesme, burulma ve basınç kuvvetlerini 0 çöp bellekle `< 1.5 ms` bütçesi içinde hesaplıyoruz.

### 5.1 Yeni Modüler Dosya Yapısı (`Assets/_Stratocraft/Physics/RigidTimber/SparseDsm/`)

| Dosya Adı | Sorumluluk | Hedef Satır |
| :--- | :--- | :---: |
| `StructuralMaterialCatalog.cs` | Eurocode 2/3/5/6 malzeme sabitleri ($E, G, \rho, f_c, f_t, f_v, K_{\text{euler}}$) — 5 ekol + harç/kür katsayıları | `<= 320` |
| `SuperElementCoarsener.cs` | `_pieces` + `_bonds` -> `~60–100` yapısal düğüm & makro-eleman (`1600 tuğla -> ~80 düğüm`), `0-GC` havuzlu | `<= 650` |
| `CsrSparseMatrixNative.cs` | `NativeArray<float> Values`, `NativeArray<int> ColIndices`, `NativeArray<int> RowPointers` + `12x12` 3B çerçeve montajı | `<= 550` |
| `BurstSparseDsmPcgJob.cs` | `[BurstCompile] IJob`: `6x6` Blok-Jacobi önkoşullayıcılı PCG ile $K u = f$ çözümü (`0 B` GC) | `<= 500` |
| `FrameSectionFailureEvaluator.cs` | $u$ vektöründen yerel uç kuvvetleri $(N, V_y, V_z, T, M_y, M_z)$, Eurocode $N$-$M$-$V$-$T$ etkileşimi ve Euler burkulma kontrolü | `<= 600` |
| `HybridSparseDsmIslandSolver.cs` | `IRigidTimberIslandSolver` uygulaması: Katman 1 + 2 + 3 koordinasyonu ve progresif kırılma döngüsü | `<= 550` |

### 5.2 Çekirdek Veri Yapıları ve Burst `IJob` İmzaları (`0-GC`, `#nullable enable`)

```csharp
#nullable enable
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Stratocraft.Physics.RigidTimber.SparseDsm
{
    public enum StructuralSchoolKind : byte
    {
        TimberC24 = 0,
        MasonryBrick = 1,
        AshlarStone = 2,
        ReinforcedConcrete = 3,
        SteelFrame = 4
    }

    public struct SuperNode
    {
        public int NodeIndex;
        public float3 WorldPosition;
        public float LumpedMassKg;
        public byte IsFixedSupport; // 1 = gercek voxel zemine ankrajli (6-DOF veya 3-DOF kilitli)
        public byte DofMask;        // bit 0..5: ux,uy,uz,rx,ry,rz serbestlik maskesi
    }

    public struct SuperMember
    {
        public int MemberIndex;
        public int NodeA;
        public int NodeB;
        public int FirstPieceIndex;     // Coarsener harita ofseti (geri esleme icin)
        public int PieceCount;          // Bu makro-elemandaki alt parca sayisi
        public StructuralSchoolKind School;
        public float LengthM;
        public float AreaM2;
        public float IyM4;
        public float IzM4;
        public float JtM4;
        public float YoungsModulusPa;   // E
        public float ShearModulusPa;    // G
        public float CompStrengthPa;    // fc
        public float TensStrengthPa;    // ft (betonarmede donati esdegeri dahil)
        public float ShearStrengthPa;   // fv
        public float EffectiveLengthK;  // Euler burkulma katsayisi K
        public float CureRatio01;       // Taze beton / harc kur orani
        public byte IsActive;           // 0 = kirilmis / mafsallasmis
    }

    public struct CsrMatrixNative
    {
        public int DofCount;                // 6 * NodeCount
        public NativeArray<float> Values;   // V[NNZ]
        public NativeArray<int> ColIndices; // COL_INDEX[NNZ]
        public NativeArray<int> RowPointers;// ROW_INDEX[DofCount + 1]
    }

    public struct MemberStressResult
    {
        public int MemberIndex;
        public float AxialForceN;
        public float MaxShearN;
        public float MaxMomentNm;
        public float TorsionNm;
        public float DemandCapacityRatio;   // > 1.0 => kirilma, 0.85..1.0 => catlak uyarisi
        public byte FailureMode;            // 0=None, 1=FlexureCantilever, 2=Shear, 3=Compression, 4=EulerBuckling, 5=TensionBond
    }

    [BurstCompile(FloatPrecision.Standard, FloatMode.Fast)]
    public struct BurstSparseDsmPcgJob : IJob
    {
        [ReadOnly] public CsrMatrixNative StiffnessK;
        [ReadOnly] public NativeArray<float> LoadVectorF;
        [ReadOnly] public NativeArray<float> BlockJacobiInvDiag6x6; // NodeCount * 36
        [ReadOnly] public NativeArray<byte> FixedDofMask;
        public int MaxIterations;           // Varsayilan: 96
        public float ToleranceRel;          // Varsayilan: 1e-4f

        public NativeArray<float> DisplacementU;
        public NativeArray<float> ScratchR;
        public NativeArray<float> ScratchZ;
        public NativeArray<float> ScratchP;
        public NativeArray<float> ScratchAp;
        public NativeReference<int> OutIterations;
        public NativeReference<byte> OutConverged;

        public void Execute() { /* 6-DOF Blok-Jacobi PCG: r = f - Ku, z = M^-1 r, p = z ... */ }
    }
}
```

### 5.3 Süper-Eleman Birleştirme Kuralları (`1.600 parça -> ~80 düğüm`)
1. **Düğüm Çıkarma:** Tüm kolon-kiriş birleşimleri, temel ankraj noktaları, döşeme köşeleri ve duvar kesişimleri `0.35 m` uzamsal kova (spatial hash) ile tekil `SuperNode` olarak toplanır.
2. **Duvar Makro-Paneli:** Aynı düzlemdeki ve aynı harç/malzeme tipindeki bitişik `MasonryBlock` tuğlaları tek bir eşdeğer yatay/düşey yığma paneli (`SuperMember` + kesme diyagonali) olarak birleştirilir. Tekil `2.5 kg` başıboş bir tuğla asla betonarme kolon rijitliği kazanmaz (`Area` ve `I` gerçek kesitinden gelir).
3. **Döşeme İki-Yönlü Izgarası:** Monolitik `ConcreteSlabDeck` (örneğin `5.20 m x 6.80 m`) tek bir 1B çizgi değil, `2x2` veya `3x3` karşılıklı kiriş/plak ızgarası olarak düğümlere bağlanır; böylece ön cephe (`z = -3.20 m`) boşaldığında `3.40 m` konsol momenti doğrudan orta kolon hattına (`z = 0.00 m`) yüklenir!

---

## 6. Faz S4 — Kırılma, Konsol, Domino ve Darbe Zinciri

**İnsan Diliyle Ne Yapıyoruz?**
Çözücü bir kirişin veya döşemenin dayanımını aştığını bulduğunda, tüm binayı rastgele patlatmak yerine gerçek hayattaki sırayı izler: aşırı zorlanan elemanlar önce çatlar ve ses çıkarır, kırılan kesit koparak düşer, kalan yapı yeni yükle yeniden çözülür ve düşen ağır kütleler altındaki katlara çarptığında ikincil kırılma (domino) yaratır.

### 6.1 Progresif Çökme Akışı

```mermaid
flowchart TD
    E0["Olay: Parca Kirildi / Kazildi / Darbe Geldi"] --> E1["Katman 1: StripUnderminedGroundAnchors (Anlik Voxel Kontrolu)"]
    E1 --> E2["SuperElementCoarsener: Kirli Adayi ~80 Dugume Indirge"]
    E2 --> E3["Katman 2: BurstSparseDsmPcgJob (K u = f Cozumu)"]
    E3 --> E4["FrameSectionFailureEvaluator: Eurocode N-M-V-T + Euler Burkulma"]
    E4 --> E5{"DemandCapacityRatio > 1.0 var mi?"}
    E5 -- "Evet (Pass < 6)" --> E6["En Kritik Kesit/Baglari Kopar (IsActive = 0) + Catlak Uyarisi"]
    E6 --> E2
    E5 -- "Hayir (Denge Bulundu)" --> E7["Baglantisiz Alt Parcalari DynamicActive Yap"]
    E7 --> E8["Katman 3: Dusen Kutle Alt Katla Carparsa Darbe Kuvvetini f Vektorune Ekle"]
    E8 --> E9["Ada Durulunca Uykuya Al (0.00 ms/kare)"]
```

- **HATA-3 (Uçan Ön Cephe) Bu Akışta Nasıl Çözülür?**
  1. Zemin ön kolonlar ve duvarlar (`z = -3.20 m`) kırıldığında `SuperElementCoarsener`, 1. kat `ConcreteSlabDeck` ve ön kirişlerini `z = 0.00 m` orta kolon hattından `3.40 m` öne uzanan gerçek bir konsol olarak kurar; 2. kat kolonları ve çatı ağırlığı bu konsol ucuna tam kütleyle (`%0` kütle kaybı!) yüklenir.
  2. `BurstSparseDsmPcgJob` çözümünde `z = 0.00 m` mesnetindeki negatif eğilme momenti $M_z$ ve kesme kuvveti $V_y$, betonarme `C30/37` kesit kapasitesinin **`3.5–5.0` katına (`DemandCapacityRatio >> 1.0`)** çıkar.
  3. Pass 1'de 1. kat döşeme/kiriş ön konsolu kırılır; Pass 2'de onun üstündeki 2. kat ön kolonları, duvarları ve çatı ön kirişi zemin bağlantısını kaybederek `DynamicActive` olur ve aşağı çöker.
  4. Arka çekirdek (`z = 0.00 m .. +3.20 m`) kendi $P$-$M$-$V$ ve Euler burkulma kapasitesi dahilindeyse yarı-yıkık harabe halinde ayakta kalır; aşırı zorlandıysa o da domino ile yıkılır.
- **Yığma & Ahşap & Çelik Farkı:** Aynı çözücü, malzeme kataloğundan (`StructuralMaterialCatalog`) çekilen Eurocode katsayıları sayesinde yığma tuğlada çekme sınırında anında dökülme, ahşapta yüksek esneme + gıcırtı uyarısı, çelikte uzun konsol + ince kolonda Euler burkulması üretir.

---

## 7. Faz S5 — `[F2]` Canlı Test Senaryoları, Test Matrisi (`T-S01..T-S15`) ve Kalite Kapısı

### 7.1 `[F2]` Genel Test Menüsüne Eklenecek Senaryolar (Kural #7)

`Assets/_Stratocraft/Character/F2GeneralTestMenuCatalog.cs` + `Stage1InteractivePlayController.ExecuteGeneralTestScenario` altına `"Yapısal Statik & Yıkılma"` kategorisinde 5 tek-tık canlı test senaryosu eklenir:
1. **`S1_RcFrontFacadeCollapseTest`**: 2 katlı betonarme evi kurar (backfill + dik baca dahil) ve zemin ön kolon+duvarları temizleyerek üst 2 katın ön cephesinin gerçekçi çöküşünü canlı gösterir.
2. **`S2_FoundationBackfillVerifyTest`**: Temel kazısı -> perde/subasman -> otomatik geri dolgu akışını adım adım gösterir.
3. **`S3_ChimneyAnchorAndDemolishTest`**: Dik ve çatı yakalı bacayı gösterir; ardından alt döşeme + yan duvar yıkılınca bacanın gerçekçi düşüşünü tetikler.
4. **`S4_FloatingVoxelTntAndPadSweepTest`**: Şantiye düzleme + TNT patlatma sonrası `0` yüzen voxel kaldığını doğrular.
5. **`S5_FiveSchoolCantileverCompareTest`**: 5 yapı ekolünden (Ahşap, Yığma, Taş, Betonarme, Çelik) yan yana `2.5 m` konsol test standı kurar ve malzeme farkını canlı gösterir.

### 7.2 Otomatik Birim/Entegrasyon (`T-S01..T-S15`) ve Canlı PlayMode Doğrulama Matrisi

| Test ID | Kapsam | Doğrulama Yöntemi | Başarı Kriteri |
| :--- | :--- | :--- | :--- |
| **`T-S01`** | CSR Matris & `12x12` 3B Çerçeve Montajı | .NET 10 / NUnit | Simetrik ($K = K^T$), pozitif tanımlı, tek konsol kirişte analitik $\delta = P L^3 / (3 E I)$ ile `< %1` hata. |
| **`T-S02`** | `BurstSparseDsmPcgJob` Yakınsama & `0-GC` | Unity EditMode / NUnit | `<= 96` iterasyonda `ToleranceRel <= 1e-4`, `GC.GetTotalAllocatedBytes == 0`. |
| **`T-S03`** | Kütle Korunumu ($\sum R_y = \sum m g$) | .NET 10 / NUnit | Tek destek ve çok destekli çerçevede toplam mesnet reaksiyonu = toplam ağırlık (`< %0.1` sapma, eski `%45` kayıp = `0`). |
| **`T-S04`** | `SuperElementCoarsener` İndirgeme Oranı | .NET 10 / NUnit | `1.600` tuğlalı 2 katlı ev -> `<= 120` düğüm; çözüm süresi `< 1.5 ms` hedefi. |
| **`T-S05`** | HATA-3: 2 Katlı RC Ön Cephe Kısmi Çökme | NUnit + Canlı PlayMode PNG | Zemin ön kolon+duvar yıkılınca üst 2 kat ön cephesi `100%` çöker (`0` havada kalan ön parça); arka çekirdek kapasitesine göre karar verir. |
| **`T-S06`** | Tek `2.5 kg` Tuğla Betonarme Kiriş Tutamaz | .NET 10 / NUnit | Zemin katta tek tuğla kalsa bile üst betonarme kiriş+kat çöker. |
| **`T-S07`** | Euler Burkulması (İnce Uzun Çelik/Ahşap Kolon) | .NET 10 / NUnit | $N > P_{cr} = \pi^2 E I / (K L)^2$ olduğunda eksenel ezilmeden önce burkulma kırılması tetiklenir. |
| **`T-S08`** | Eurocode 2/3/5/6 Ekol Ayrımı | .NET 10 / NUnit | Aynı `2.0 m` konsolda Yığma yıkılır, Ahşap yıkılır/sarkar, Betonarme sınırda zorlanır, Çelik sağlam kalır. |
| **`T-S09`** | Domino Darbe Zinciri | .NET 10 + PlayMode | Üstten düşen ağır betonarme blok altındaki zayıf ahşap döşemeyi ikincil kırılmayla çökertir. |
| **`T-S10`** | HATA-2: Temel Backfill (3 İnşa Modu) | NUnit + Canlı PlayMode PNG | `[F2]` Anında, `[F2]` Canlı Adım-Adım ve Oyuncu FPS modlarında bitmiş ev etrafında `0` açık hendek, subasman altı `%100` dolu, bodrum/kapı içi `0` taşma. |
| **`T-S11`** | HATA-1: Baca Dik Doğuş & Ankraj | NUnit + Canlı PlayMode PNG | Spawn anında ve `5 sn` sonra baca açısı `0.0°` (`32°` donma yok), çatı geçişinde baca boşluğu temiz. |
| **`T-S12`** | Baca Destek Yıkımı | PlayMode PNG | Şömine alt döşeme + yan duvar yıkılınca baca kopup düşer ve çatıda asılı kalmaz. |
| **`T-S13`** | HATA-4: Yüzen Voxel Süpürücü (Düzleme/Kazı/TNT) | NUnit + Canlı PlayMode PNG | Şantiye düzleme, temel kazısı ve TNT sonrası havada kalan `0` toprak/kaya/yaprak vokseli; derin mağara tavanı (`N_lat == 4`) çökmez. |
| **`T-S14`** | Uyuyan Ada `0.00 ms` & Save/Load `v7` | EditMode / NUnit | Sakin yapıda `Tick` çözücü çağrısı `0`; Save/Load sonrası statik denge ve backfill birebir korunur. |
| **`T-S15`** | Mimari Hijyen, Ratchet ve `DEC-05` Kilidi | `verify-delivery.ps1` + `quality-gate.ps1` | `0 Error / 0 Warning`, `Stage1RigidTimberBridge.cs <= 19,240`, yeni dosyalar `<= 800`, 6 akışkan dosyasında `0 diff`. |

### 7.3 Faz Kapanış Kapısı
Her faz sonunda `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`) ve `Faz S5` bitiminde canlı Unity 6 PlayMode ekran görüntülü doğrulama + `scripts/quality-gate.ps1` çalıştırılarak teslim edilecektir.
