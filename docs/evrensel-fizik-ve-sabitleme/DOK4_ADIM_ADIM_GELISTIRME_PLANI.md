# DOK4 — Adım Adım Geliştirme Planı (Evrensel Fizik ve Sabitleme)

> **Doküman Ağı (Evrensel Fizik ve Sabitleme):**
> [DOK1: Hedef ve Gereksinimler](DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Benzer Projeler Araştırması](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **DOK4: Adım Adım Geliştirme Planı**
>
> **Çapraz Mimari Bağlantılar:**
> [Modüler Çekirdek Mimari — DOK1: Hedef ve Gereksinimler](../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md) | [Modüler Çekirdek Mimari — DOK4: Adım Adım Geliştirme Planı](../modlanabilir-cekirdek-mimari/DOK4_ADIM_ADIM_GELISTIRME_PLANI.md)

---

## Yönetici Özeti ve Mimari Sentez

Bu plan; [DOK1](DOK1_HEDEF_VE_GEREKSINIMLER.md)'de tanımlanan evrensel serbest yerleştirme + gerçekçi sabitleme gereksinimlerini, [DOK2](DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)'de tespit edilen küre-temaslı çarpışma, zorunlu otomatik snap, eksik bağlayıcı matrisi ve sahne-hedefsiz el animasyonu darboğazlarını çözerek, [DOK3](DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)'te matematiksel temelleri kurulan `0 B GC` algoritmalarıyla 6 ardışık fazda (`Faz F1`..`Faz F6`) uygulamaya döker.

### Modüler Çekirdek Mimari (Ürün Kartları) ile Entegrasyon

[Modüler Çekirdek Mimari — DOK1](../modlanabilir-cekirdek-mimari/DOK1_HEDEF_VE_GEREKSINIMLER.md) ve [Modüler Çekirdek Mimari — DOK4](../modlanabilir-cekirdek-mimari/DOK4_ADIM_ADIM_GELISTIRME_PLANI.md) ilkeleri gereği bu sistem dev monolitik bir `MonoBehaviour` içine gömülmez; her katman kendi Ürün Kartı (Product Card) sözleşmesiyle `Stratocraft.Physics` ve `Stratocraft.Character` sınırlarında izole edilir:

| Ürün Kartı / Modül Sözleşmesi | Sorumluluk Alanı | Çekirdek Arayüz / Sınıf | Hedeflenen Katman |
| :--- | :--- | :--- | :--- |
| **Kart-F1: Evrensel Geometri & Denge** | `OBB-OBB`, `OBB-Silindir`, `OBB-Voksel` SAT + 4 nokta manifold + CoM/eğim testi | `UniversalCollisionAndSupportSolver` | `Stratocraft.Physics.RigidTimber` (Saf C#) |
| **Kart-F2: Bağlayıcı & Alet Matrisi** | `WoodenPeg` / `WroughtIronNail` / `BentIronNail` / Harç uyumu ve söküm (`[K]`) | `FastenerCompatibilityMatrix` | `Stratocraft.Physics.RigidTimber` + `Stratocraft.Inventory` |
| **Kart-F3: XPBD & Uyanma Çekirdeği** | OBB/Silindir kayma/devrilme çözümü ve destek kaybında alt parça uyanışı | `XpbdRigidTimberSolver`, `ISupportLossWakeReceiver` | `Stratocraft.Physics.RigidTimber` (Saf C#) |
| **Kart-F4: Serbest Ön-İzleme & Kuyruk** | Varsayılan serbest yüzey + `[Ctrl]` hizalama + `LMB` bırak / `Basılı LMB + [F]` çak | `Stage1TimberPlacementPreviewController`, `Stage1RigidTimberBridge` | `Stratocraft.Character` |
| **Kart-F5: Dünya-Hedefli Çift El IK** | Sol el baskı tutuşu + sağ el kemer çekici/malası + 3 darbeli çivi indirme | `WorldTargetDualHandIkSequencer`, `Stage1ArticulatedRigAnimator` | `Stratocraft.Character` |
| **Kart-F6: Tüm Dünya Geçit Kapısı** | Mertek, çit duvar, kapı/mobilya, şantiye ve gevşek parçaların tek kapıdan geçmesi | `UniversalPlacementAndPhysicsGate` | `Stratocraft.Character` |

---

## Faz Bağımlılık ve Yürütme Diyagramı

```mermaid
flowchart TD
    F1["Faz F1: UniversalCollisionAndSupportSolver (OBB/Cyl/Voxel SAT + Manifold + CoM)"]
    F2["Faz F2: FastenerCompatibilityMatrix + Peg/Nail/BentNail + 3B Baglayicilar"]
    F3["Faz F3: XpbdRigidTimberSolver & TimberStaticEquilibriumSolver OBB/Ekim/Uyanis"]
    F4["Faz F4: Serbest Yerlestirme, Ctrl Snap, LMB Birak / F Sabitle & Creative Mod"]
    F5["Faz F5: WorldTargetDualHandIkSequencer (Sol Baskı + Sag 3 Darbe IK)"]
    F6["Faz F6: UniversalPlacementAndPhysicsGate Tum Dunya Entegrasyonu & T-F01..T-F24"]

    F1 --> F3
    F2 --> F3
    F1 --> F4
    F2 --> F4
    F3 --> F4
    F2 --> F5
    F4 --> F5
    F4 --> F6
    F5 --> F6
```

* **Paralel Geliştirme Penceresi:** `Faz F1` (saf matematik/geometri) ve `Faz F2` (bağlayıcı veri matrisi + `InventoryItemKind` / `PhysicalItemMeshFactory` / `ClothMatCraftingSystem`) birbirinden bağımsızdır ve paralel olarak geliştirilebilir. `Faz F3`, ikisinin ürettiği `ContactManifold4` ve `FastenerRuleSpec` tiplerini birleştirir.

---

## Faz F1 — Evrensel Geometri, Temas Manifoldu ve CoM/Eğim Çözücüsü

### Hedef ve DOK1/DOK3 Bağlantısı
`DOK3` Bölüm 1 ve 2'deki 15 eksenli OBB-OBB SAT, Eberly Segment-OBB, OBB-Voksel alt-ızgara taraması, Sutherland-Hodgman 4 noktalı manifold kırpma, Andrew's Monotone Chain 2B destek poligonu ve Coulomb eğim kayması kurallarını `UnityEngine` bağımlılığı olmadan `0 B GC` olarak tek bir saf C# çekirdeğinde toplamak.

### Oluşturulacak / Değiştirilecek Dosyalar
* **`[YENİ]`** `Assets/_Stratocraft/Physics/RigidTimber/UniversalCollisionAndSupportSolver.cs` *(Faz F1 ile eklenecek)*

### Veri Yapıları ve Metot İmzaları (`Stratocraft.Physics.RigidTimber`)

```csharp
namespace Stratocraft.Physics.RigidTimber
{
    public readonly struct OrientedBox3D
    {
        public readonly Vector3 Center;
        public readonly Quaternion Rotation;
        public readonly Vector3 HalfExtents;
        // 0-GC yardimci: u0, u1, u2 eksenlerini Quaternion'dan inline uretir
    }

    public readonly struct CylinderSegment3D
    {
        public readonly Vector3 Center;
        public readonly Vector3 AxisUnit;
        public readonly float HalfLength;
        public readonly float Radius;
    }

    public struct ContactManifold4
    {
        public Vector3 Normal; // Referanstan (destek) gelen parcaya dogru birim normal
        public float MaxPenetration;
        public byte Count;     // 0..4
        public Vector3 Point0, Point1, Point2, Point3;
        public float Pen0, Pen1, Pen2, Pen3;
        public uint SupportPieceId;
        public byte SupportMaterialId;
    }

    public struct SupportStabilityEval
    {
        public bool IsSupported;
        public bool WillSlideOnSlope;
        public bool WillTipOver;
        public bool HasRotationalPivotInstability;
        public float CoMSignedMarginM;      // >= 0: destek poligonu icinde; < 0: disari tasma
        public float SlopeAngleDeg;
        public float StaticFrictionMu;
        public Vector3 TipTorqueWorld;      // tau = r x (m * g)
        public Vector3 NearestSupportEdgePoint;
        public Vector3 SlideDirectionUnit;
    }

    public static class UniversalCollisionAndSupportSolver
    {
        public static bool TryComputeObbObbSat(
            in OrientedBox3D a,
            in OrientedBox3D b,
            out Vector3 mtvNormalAB,
            out float penetration,
            out byte featureKind); // 0=FaceA, 1=FaceB, 2=EdgeEdge

        public static bool TryComputeObbCylinderSat(
            in OrientedBox3D box,
            in CylinderSegment3D cyl,
            out Vector3 mtvNormalBoxToCyl,
            out float penetration,
            out Vector3 closestOnBox,
            out Vector3 closestOnCyl);

        public static bool TryComputeObbVoxelCollision(
            in OrientedBox3D box,
            IVoxelSoilSampler soilSampler,
            out ContactManifold4 manifold,
            out float maxPenetration);

        public static void BuildObbContactManifold(
            in OrientedBox3D refBox,
            in OrientedBox3D incBox,
            Vector3 normalRefToInc,
            out ContactManifold4 manifold);

        public static void EvaluateCoMSupportAndSlope(
            Vector3 comWorld,
            float massKg,
            in ContactManifold4 manifold,
            float staticFrictionMu,
            ReadOnlySpan<Vector3> fastenerWorldPositions,
            out SupportStabilityEval eval);

        public static bool TryFindOptionalCtrlSnap(
            in OrientedBox3D candidate,
            ReadOnlySpan<RigidStructurePiece> existingPieces,
            float maxSnapDistM,
            out int targetPieceIndex,
            out Vector3 snappedPos,
            out Quaternion snappedRot);
    }
}
```

### 0-GC Bellek ve Uygulama Kuralları
1. **Stackalloc Tamponlar:** Sutherland-Hodgman ping-pong poligon tamponları `Span<Vector3> bufA = stackalloc Vector3[16]; Span<Vector3> bufB = stackalloc Vector3[16];` ile ayrılır; Andrew's Monotone Chain için `Span<Vector2> pts = stackalloc Vector2[16]; Span<Vector2> hull = stackalloc Vector2[32];` kullanılır.
2. **Eksen Tercihi (Face Bias):** 15 eksenli SAT içinde kenar-kenar eksenlerine (`k = 6..14`) karşı yüz eksenlerine (`k = 0..5`) `0.995f` çarpımsal pay verilerek düz kalas istiflemede sıfır titreme sağlanır.
3. **Eğim & Tek-Pim Değerlendirmesi:** `fastenerWorldPositions.Length == 1` ise tek nokta etrafındaki moment $\boldsymbol{\tau} = (\mathbf{c}_{CoM} - \mathbf{p}_0) \times m\mathbf{g}$ hesaplanır; $\tau_\parallel > \tau_{clamp}$ ise `HasRotationalPivotInstability = true` işaretlenir.

---

## Faz F2 — Bağlayıcı Uyumluluk Matrisi, Yeni Eşyalar, 3B Çivi/Kavela & `[K]` Söküm

### Hedef ve DOK1/DOK3 Bağlantısı
`DOK3` Bölüm 3'teki Eurocode 5 gevrek (`WoodenPeg`) vs sünek (`WroughtIronNail` → `BentIronNail`) davranışını, taş kaması ve harç priz eğrisini oyunun eşya kataloğuna, zanaat bezine, örse ve görünür 3B dünyaya bağlamak.

### Değiştirilecek / Oluşturulacak Dosyalar
1. **`[YENİ]`** `Assets/_Stratocraft/Physics/RigidTimber/FastenerCompatibilityMatrix.cs` *(Faz F2 ile eklenecek)*
2. **[`Stage1VisualHotbarAndInventoryUi.cs`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs)** (`InventoryItemKind` enum uzantısı)
3. **[`PhysicalItemShapeDna.cs`](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs)** (`PhysicalItemArchetype` enum uzantısı)
4. **[`PhysicalItemMeshFactory.cs`](../../Assets/_Stratocraft/Inventory/Rendering/PhysicalItemMeshFactory.cs)** (3B kavela, dövme çivi, yamulmuş çivi, taş kaması prosedürel/GLB mesh'leri)
5. **[`ClothMatCraftingSystem.cs`](../../Assets/_Stratocraft/Inventory/Systems/ClothMatCraftingSystem.cs)** (0 demirli `WoodenPeg` tarifi)
6. **Örs/Demircilik Köprüsü** (`Stage1BloomeryAndForgingController.cs` içinde `WroughtIronBar` → `8× WroughtIronNail` dövme ve `BentIronNail` → `WroughtIronNail` düzeltme)

### Exact Enum & Struct Eklemeleri

* **`InventoryItemKind` ([`Stage1VisualHotbarAndInventoryUi.cs`](../../Assets/_Stratocraft/Character/Stage1VisualHotbarAndInventoryUi.cs) satır `138` sonrası):**
  Mevcut `115` (`ToolTorqueWrench`) sonrasına eklenir (`WoodenDowelPeg = 97` geriye dönük uyumluluk için korunur veya kavela alt sınıfı olarak `WoodenPeg` ile eşlenir):
  * `WoodenPeg = 116` (Bıçak/Keser ile `Stick`/`WoodenStake`'ten yontulan demirsiz ahşap çivi/kavela)
  * `WroughtIronNail = 117` (Örs üzerinde `WroughtIronBar`'dan dövülen sünek demir çivi)
  * `BentIronNail = 118` (`[K]` sökümünden veya taşa çakma hatasından çıkan yamulmuş demir çivi; örste/çekiçle düzeltilebilir)
  * `IronChiselWedge = 119` (Taş/kâgir yuvasına murçla çakılan demir/taş ankraj kaması)

* **`PhysicalItemArchetype` ([`PhysicalItemShapeDna.cs`](../../Assets/_Stratocraft/Inventory/Data/PhysicalItemShapeDna.cs) satır `74` sonrası):**
  * `WoodenPeg = 63`
  * `WroughtIronNail = 64`
  * `BentIronNail = 65`
  * `IronChiselWedge = 66`

* **`FastenerCompatibilityMatrix.cs` (`Stratocraft.Physics.RigidTimber`):**
  ```csharp
  public enum SubstrateMaterialKind : byte
  {
      Softwood = 0, Hardwood = 1, WattleThatch = 2,
      CutStone = 3, CobbleMasonry = 4, FiredBrick = 5, SoilGround = 6
  }

  public enum FastenerKind : byte
  {
      None = 0, WoodenPeg = 1, WroughtIronNail = 2,
      TimberTenonWedge = 3, LashingCord = 4,
      WetLimeMortar = 5, ChiselIronPin = 6
  }

  public readonly struct FastenerRuleSpec
  {
      public readonly bool IsAllowed;
      public readonly bool RequiresPreChisel;
      public readonly bool IsDuctile;
      public readonly byte StrikeCountRequired; // 3 darbe veya 1 mala sivama
      public readonly float ShearCapacityN;
      public readonly float PulloutCapacityN;
      public readonly float CureDurationSec;    // 0 = aninda, >0 = harc priz suresi
      public readonly FastenerKind FailureOrBendResult;
  }

  public static class FastenerCompatibilityMatrix
  {
      public static FastenerRuleSpec EvaluateCompatibility(
          SubstrateMaterialKind hostMaterial,
          SubstrateMaterialKind guestMaterial,
          FastenerKind fastener,
          byte toolClassMask); // bit0:Hammer, bit1:Adze/Knife, bit2:Trowel, bit3:MasonChisel

      public static byte ComputePrySalvageOutcome(
          FastenerKind fastener,
          bool isCreativeMode,
          out byte recoveredKind, // 0=Yok(Kirildi), 1=BentIronNail, 2=WroughtIronNail, 3=IronChiselWedge
          out int recoveredCount);
  }
  ```

### Görünür 3B Çivi / Kavela Havuzu ve `[K]` Söküm
* `Stage1RigidTimberBridge` içinde sabit boyutlu `FastenerVisualInstance[]` (örn. `512` kapasiteli 0-GC havuz) tutulur. Her bağlayıcı, `ContactManifold4.Point0..3` koordinatına yerleştirilir; ilk yerleştirildiğinde **`+0.030 m` (3 cm) başı dışarıda** durur ve her çekiç darbesiyle içeri gömülür.
* `[K]` tuşu ile bakılan bağlayıcı/parça sökülürken:
  - `WoodenPeg` → parçalanır (`0` eşya iadesi).
  - `WroughtIronNail` → `BentIronNail` olarak oyuncunun çantasına/yakınına düşer (`1` adet).
  - Harç/kâgir → sertleşmiş harç kırılır; bağlı yapı adası yeniden statik denge testine sokulur.

---

## Faz F3 — `XpbdRigidTimberSolver` ve `TimberStaticEquilibriumSolver` Evrensel Yükseltmesi

### Hedef ve DOK1/DOK3 Bağlantısı
Mevcut küre-küre `SolvePieceToPieceContacts` kısıtını gerçek OBB/Silindir temas manifolduyla değiştirerek üst üste dizilen kalasların, eğimli çatıdaki sabitlenmemiş parçaların ve desteği yıkılan iç mekan objelerinin gerçek fizikle kaymasını/devrilmesini sağlamak.

### Değiştirilecek Dosyalar
1. **[`RigidTimberTypes.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs)**
2. **[`XpbdRigidTimberSolver.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs)**
3. **[`TimberStaticEquilibriumSolver.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs)**
4. **[`IRigidTimberInterfaces.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/IRigidTimberInterfaces.cs)**

### Yapılacak Değişiklikler

1. **`RigidTimberState` ve `RigidStructurePiece` ([`RigidTimberTypes.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/RigidTimberTypes.cs)):**
   * Mevcut enum değerleri (`StaticAnchored = 0`, `DynamicActive = 1`, `StaticLooseEntity = 2`) kayıt/ABI uyumluluğu için korunur; `RestingUnfastened = 3` eklenir.
   * `RigidStructurePiece` yapısına şu kompakt blittable alanlar (veya paralel 16-byte `PieceFasteningExtension` yapısı) eklenir:
     - `public float FrictionMu;` (varsayılan `0.50f`)
     - `public float GravityScale;` (varsayılan `1.0f`, Creative sabit modda `0.0f`)
     - `public byte FastenerCount;` (`0` = sabitlenmemiş, `1` = tek pim dönme serbesti, `>=2` = tam kilitli)
     - `public Vector3 SinglePivotWorldPos;` (`FastenerCount == 1` iken dönme ekseni merkezi)
   * `CornerBond4Interface` içine `public float Cure01;` (`1.0f` ahşap/çivi için anında; harç için `0.0f -> 1.0f` zamanla artar) eklenir.

2. **`XpbdRigidTimberSolver.SolvePieceToPieceContacts` ([`XpbdRigidTimberSolver.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/XpbdRigidTimberSolver.cs) satır `268`):**
   * Mevcut küre mesafesi (`ri`, `rj`) tamamen kaldırılır.
   * Parça türlerine göre (`Log/Post/Beam/Rafter` = `CylinderSegment3D`, `Plank/RoofSheathing` = `OrientedBox3D`) `UniversalCollisionAndSupportSolver` çağrılır.
   * Çıkan `ContactManifold4` noktaları üzerinde XPBD normal itmesi + Coulomb teğet sürtünme darbesi ($\|\Delta \lambda_t\| \le \mu_s \Delta \lambda_n$) ve aşırı çıkıntıda devrilme torku uygulanır.
   * `RestingUnfastened` parçalar hız eşiği altındayken mikro-uykuda kalır; altlarındaki destek parçası hareket ettiğinde veya eğim $\tan\theta > \mu_s$ aşıldığında anında `DynamicActive`'e uyanır.
   * `FastenerCount == 1` parçalar `SinglePivotWorldPos` noktasında pozisyonel kilitli tutulur ancak temas normali etrafında $\tau_{ext}$ ile serbestçe döner (`XPBD` konum kısıtı tek noktaya uygulanır).

3. **Destek Kaybı Propagasyonu (`ISupportLossWakeReceiver`):**
   * [`IRigidTimberInterfaces.cs`](../../Assets/_Stratocraft/Physics/RigidTimber/IRigidTimberInterfaces.cs) içine `public interface ISupportLossWakeReceiver { void OnSupportStructureChanged(uint supportPieceId, Vector3 worldPos, float radiusM); }` eklenir.
   * [`TimberStaticEquilibriumSolver.EvaluateDirtyIslandWithSnow`](../../Assets/_Stratocraft/Physics/RigidTimber/TimberStaticEquilibriumSolver.cs) içinde bir kiriş/mertek/duvar parçası `DynamicActive`'e geçtiğinde, üzerindeki `InteriorFixture` (`HingedDoor`, `WallTorchSconce`, `StorageChest` vb.) ve `WorldLoosePartInstance` nesneleri bu arayüz üzerinden uyandırılır (havada asılı kalan kapı/meşale/sandık yere düşer).

---

## Faz F4 — Serbest Yüzey Yerleştirme, `[Ctrl]` Hizalama ve `LMB` vs `[F]` Sabitleme Akışı

### Hedef ve DOK1/DOK3 Bağlantısı
`DOK2` ve `DOK3` Bölüm 4.2'de belirlenen **"Varsayılan Serbest + İsteğe Bağlı `[Ctrl]` Snap"** paradigmasını uygulamak; otomatik komşu mıknatıslanmasını kaldırmak ve `Sol Tık` (bırakma) ile `Basılı Sol Tık + [F]` (sabitleme) ayrımını netleştirmek.

### Değiştirilecek Dosyalar
1. **[`Stage1TimberPlacementPreviewController.cs`](../../Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs)**
2. **[`Stage1RigidTimberBridge.cs`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)**
3. **[`Stage1InteractivePlayController.cs`](../../Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs)**

### Uygulama Adımları

1. **Zorunlu Otomatik Snap'in Kaldırılması (`Stage1RigidTimberBridge` & `Stage1TimberPlacementPreviewController`):**
   * `TryEvaluateAndPlacePlankCarpentry` (`Stage1RigidTimberBridge.cs` satır `2035`) ve `EvaluateSmartHorizontalPlacement` (satır `1164`) içinde katmanlı zorunlu mıknatıs kilitlemesi **yalnızca `bool ctrlSnapHeld` parametresi `true` olduğunda** çalışır.
   * `ctrlSnapHeld == false` (varsayılan serbest mod) iken:
     1. Kamera ışını `Voxel` + `RigidStructurePiece` + `InteriorFixture` + `WorldLoosePart` hedeflerine atılır.
     2. Çarpılan yüzey normaline ($\hat{\mathbf{n}}_{hit}$) göre parçanın taban yüzeyi teğet hizalanır.
     3. `[R]` tuşu `15°` (ve `[Alt]` basılıyken `5°`) yüzey normali etrafında serbest yaw döndürür; `[Shift+R]` eğim açısını (`-45°..+45°`) değiştirir.
     4. Hayalet pozisyonu her karede `UniversalCollisionAndSupportSolver` MTV çıkışından geçirilir; duvar/zemin içine gömülme sıfırlanır.

2. **Gerçek Zamanlı Hayalet Renk Geri Bildirimi:**
   * `SupportStabilityEval` sonucuna göre hayalet materyal rengi 3 durumda gösterilir (0 yeni doku):
     - **Yeşil:** Çarpışmasız, `CoMSignedMarginM >= 0` ve `!WillSlideOnSlope` (bırakılınca kendi ağırlığıyla dengede durur).
     - **Kehribar (Sarı):** Çarpışmasız ama `WillTipOver || WillSlideOnSlope` (bırakılınca kayar veya devrilir — sabitleme önerilir!).
     - **Kırmızı:** Katı hacimle çözülemeyen kesişim / menzil dışı.

3. **İki Aşamalı Yerleştirme & Sabitleme Girdisi:**
   * **`[Sol Tık]` (Kısa Tıklama):** Parçayı hayalet pozisyonunda **`RestingUnfastened` / `DynamicActive`** olarak dünyaya bırakır. Eğer kehribar durumdaysa (`tan θ > μ_s` veya CoM dışarıdaysa) oyuncu gözünün önünde kayıp düşer veya kenardan devrilir!
   * **`[Basılı Sol Tık + F]` veya Yerdeki/Duvardaki Parçaya Bakıp `[F]`:**
     - `ContactManifold4` üzerinden destek yüzeyiyle oluşan `1..4` temas noktasını çıkarır.
     - `FastenerCompatibilityMatrix` ile eldeki/kemerdeki uygun bağlayıcı (`WoodenPeg` / `WroughtIronNail` / `MortarBucket` / `ChiselIronPin`) ve alet (`ToolStoneHammer` / `ToolTrowel` / `ToolMasonChisel`) kontrol edilir.
     - Uygun ise `Faz F5` IK sırası tetiklenir ve her temas noktasına sırayla görünür bağlayıcı çakılır (`FastenerCount` `0 -> 1 -> 2+` artar).

4. **Creative Mode (`[F4]`) ve Fizik Dondurma (`FreezePhysics`):**
   * Creative Mode aktifken bağlayıcı/malzeme maliyeti sıfırlanır; oyuncu isterse tek tuşla anında `StaticAnchored` kilitleme veya fizik testi modları arasında geçiş yapabilir.
   * Geliştirici/mimari inceleme için `FreezePhysics` bayrağı (`[F8]` veya komut/panel anahtarı) `XpbdRigidTimberSolver.StepActiveDynamics` çağrısını geçici olarak duraklatır.

---

## Faz F5 — Dünya-Hedefli Çift El IK Çakma ve Sıvama Sekansörü

### Hedef ve DOK1/DOK3 Bağlantısı
`DOK3` Bölüm 4'te incelenen fiziksel el işçiliği hissini sağlamak için mevcut [`Stage1ArticulatedRigAnimator.ApplyTwoBoneArmChain`](../../Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs) (satır `1190`) 2-kemik IK çözücüsünü dünya koordinatındaki gerçek çivi/harç hedefine sürmek.

### Oluşturulacak / Değiştirilecek Dosyalar
1. **`[YENİ]`** `Assets/_Stratocraft/Character/WorldTargetDualHandIkSequencer.cs` *(Faz F5 ile eklenecek)*
2. **[`Stage1ArticulatedRigAnimator.cs`](../../Assets/_Stratocraft/Character/Stage1ArticulatedRigAnimator.cs)**

### Durum Makinesi ve Metot İmzaları (`Stratocraft.Character`)

```csharp
namespace Stratocraft.Character
{
    public enum FastenActionSequenceState : byte
    {
        Idle = 0,
        DrawingBeltTool = 1,
        ReachingLeftPressHold = 2,
        ApproachStrike = 3,
        DownswingImpact = 4,
        TrowelMortarSweep = 5,
        ReturningBeltTool = 6
    }

    public struct FastenIkTargetJob
    {
        public uint TargetPieceId;
        public Vector3 LeftHandPressWorldPos;
        public Vector3 LeftHandSurfaceNormal;
        public Vector3 NailHeadWorldPos;
        public Vector3 NailDriveAxisWorld; // Yuzeye dik iceri yon
        public byte FastenerKindByte;
        public byte RequiredStrikes;       // 3 darbe (civi/kavela) veya 1 (mala)
        public byte CompletedStrikes;
        public int VisualFastenerSlotIndex;
    }

    public sealed class WorldTargetDualHandIkSequencer
    {
        public FastenActionSequenceState State { get; }
        public bool IsActive => State != FastenActionSequenceState.Idle;

        public void EnqueueFastenJob(in FastenIkTargetJob job);
        public void CancelActiveSequence();

        public void StepSequenceAndApplyIk(
            float dt,
            Stage1ArticulatedRigAnimator rigAnimator,
            Transform? rightToolVisualRoot,
            Action<int, float>? onFastenerDepthUpdated, // slotIdx, 0..1 depth (3cm -> 0cm)
            Action<Vector3, byte>? onStrikeImpactFx);   // worldPos, material/fastener byte
    }
}
```

### İki El Eşgüdümü ve Görsel Gömülme Eğrisi
1. **Sol El (Parçayı Bastırma):** `ReachingLeftPressHold` fazından `ReturningBeltTool` bitene kadar sol el `LeftHandPressWorldPos` üzerine kilitlenir (`ApplyTwoBoneArmChain` ile avuç içi parçanın dış yüzeyine bastırır; parça titremez).
2. **Sağ El (Kemerden Çekim & 3 Darbe):**
   * `DrawingBeltTool` (`0.14 s`): Sağ el kalça kemer yuvasına uzanıp `ToolStoneHammer` / `ToolTrowel` / `ToolMasonChisel`'i çeker.
   * `ApproachStrike` + `DownswingImpact` (`3 × 0.22 s`): Sağ el çekiç başını `NailHeadWorldPos - NailDriveAxisWorld * 0.24f` gerisinden parabolik yayla tam `NailHeadWorldPos` üzerine indirir.
   * Her darbede (`CompletedStrikes = 1, 2, 3`) görünür 3B çivi çıkıntısı `+0.030 m → +0.020 m → +0.010 m → 0.000 m` derinliğine iner ve `onStrikeImpactFx` üzerinden ses + kıvılcım/ahşap tozu efekti tetiklenir.
   * `TrowelMortarSweep` (`0.45 s`): Harç işlerinde sağ el mala ucunu derz çizgisi boyunca `ContactManifold4.Point0 -> Point1` hattında kaydırarak ıslak harç şeridini ortaya çıkarır.

---

## Faz F6 — Tüm Dünya Entegrasyonu (`UniversalPlacementAndPhysicsGate`) ve Test Matrisi

### Hedef
Sadece kalasların değil; merteklerin, dal örgü duvarların, iç mekan donatılarının (`HingedDoor`, `WindowShutter`, `WallTorchSconce`, `WallToolAndWeaponRack`, mobilyalar), şantiye istasyonlarının ve gevşek parçaların tamamının tek evrensel kapıdan geçmesini sağlamak.

### Değiştirilecek / Oluşturulacak Dosyalar
1. **`[YENİ]`** `Assets/_Stratocraft/Character/UniversalPlacementAndPhysicsGate.cs` *(Faz F6 ile eklenecek)*
2. **[`Stage1RigidTimberBridge.cs`](../../Assets/_Stratocraft/Character/Stage1RigidTimberBridge.cs)** (`InclinedRafter`, `TryPlacePrimitiveWattleWall`)
3. **[`Stage1TimberInteriorController.cs`](../../Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs)** (`InteriorFixture` — `HingedDoor`, `WindowShutter`, `WallTorchSconce`, `WallToolAndWeaponRack`, mobilyalar)
4. **[`Stage1WorldLooseBuildController.cs`](../../Assets/_Stratocraft/Character/Stage1WorldLooseBuildController.cs)** (`WorldLooseBuildSystem` gevşek ve modüler parçaları)
5. **[`BuildingSiteLogisticsController.cs`](../../Assets/_Stratocraft/Character/BuildingSiteLogisticsController.cs)** (şantiye istasyonları, iskele ve vinçler)
6. **`[YENİ]`** `Tests/StandaloneCoreTests/UniversalPhysicsAndFasteningTests.cs` (`T-F01..T-F24` NUnit paketi — *Faz F6 ile eklenecek*)

### Evrensel Yönlendirme Matrisi (`UniversalPlacementAndPhysicsGate`)

| Mevcut Sistem / Öğe | Eski Yerleştirme Yolu | Yeni Evrensel Yol (`UniversalPlacementAndPhysicsGate`) | Sabitleme / Fizik Davranışı |
| :--- | :--- | :--- | :--- |
| **`InclinedRafter`** (`Stage1RigidTimberBridge`) | Destek çiftine zorunlu snap + anında `StaticAnchored` | Serbest eğim + `[Ctrl]` mahya/duvar hizası + `OBB-Cylinder` temas | Sabitlenmezse eğimde kayar/düşer; çivi/kavela ile `CornerBond4Interface` |
| **`PrimitiveWattleWall`** (`TryPlacePrimitiveWattleWall`) | İki dikme arasına otomatik germe | Direk arası/serbest zemin + `[Ctrl]` direk hizası | `LashingCord` / `WoodenPeg` ile direğe bağlanır |
| **`HingedDoor` & `WindowShutter`** (`Stage1TimberInteriorController`) | `TryPlaceInteriorFixture` ile serbest bırakma | `OBB-OBB` kasa/duvar açıklığı teması + menteşe çivileme | Menteşe tek çivide sarkar, $\ge 2$ çiviyle kilitlenir; destek duvar yıkılırsa düşer |
| **`WallTorchSconce` & `WallToolAndWeaponRack`** | Sabit pozisyon, duvar yıkılsa da havada kalma | Duvar yüzeyi `ContactManifold4` + `WoodenPeg`/`WroughtIronNail` | `ISupportLossWakeReceiver` ile duvar kırıldığında yere düşer |
| **Mobilyalar** (`SawhorseBench`, `WoodBed`, `StorageChest`, `TableAndBench`) | Yere yapıştırma | `OBB-Voxel` + `OBB-OBB` CoM desteği | Düz zeminde kendi ağırlığıyla durur (`IsSupported`), uçurum kenarında devrilir |
| **`WorldLooseBuildSystem` & `BuildingSiteLogisticsController`** | Ayrı raycast & snap yolları | Aynı `UniversalPlacementAndPhysicsGate` + `SupportStabilityEval` | %100 aynı `[Ctrl]` snap, hayalet renkleri ve çökme tepkisi |

### Doğrulama ve Test Matrisi (`T-F01` .. `T-F24`)

Testler hem headless `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` (saf C# `T-F01..T-F18`) hem de Unity 6 Canlı PlayMode (`T-F19..T-F24`) altında koşulur:

| Test ID | Kapsam / Senaryo | Beklenen Ölçülebilir Sonuç (Pass Kriteri) | Katman |
| :--- | :--- | :--- | :--- |
| **T-F01** | 15-Eksen OBB-OBB SAT (paralel + $45^\circ$ döndürülmüş kalaslar) | Kesişimde gerçek MTV yönü; ayrıkken `false`, `0 B GC` | NUnit |
| **T-F02** | OBB-OBB SAT Dejenerasyon Koruması (tam paralel kenarlar) | `NaN`/`Infinity` üretmez, `featureKind` yüz eksenini seçer | NUnit |
| **T-F03** | Eberly `OBB-Cylinder` (kalas × yuvarlak mertek $35^\circ$ açı) | Nüfuz derinliği hatası `< 1e-4 m`, eksen üstü temas | NUnit |
| **T-F04** | `OBB-Voxel` alt-ızgara taraması (merdiven & duvar köşesi) | `NearPhysicsColliderRadius = -1` iken duvar içi gömülme `0 m` | NUnit |
| **T-F05** | Sutherland-Hodgman 4-Nokta Manifold kırpma | Kesişen iki dik kalastan tam 4 köşe temas noktası üretir | NUnit |
| **T-F06** | Andrew's Monotone Chain CoM Desteği (dengeli kalas) | `CoMSignedMarginM > 0`, `WillTipOver == false` | NUnit |
| **T-F07** | CoM Taşması / Devrilme (%70 masa dışı çıkma) | `CoMSignedMarginM < 0`, `WillTipOver == true`, tork $\boldsymbol{\tau} \ne \mathbf{0}$ | NUnit |
| **T-F08** | Coulomb Eğim Kayması ($35^\circ$ kuru ahşap çatı $\mu_s=0.50$) | $\tan 35^\circ = 0.700 > 0.50$ → `WillSlideOnSlope == true`, kayma ivmesi $> 0$ | NUnit |
| **T-F09** | Düz/Hafif Eğim Durması ($20^\circ$ kuru taş $\mu_s=0.62$) | $\tan 20^\circ = 0.364 \le 0.62$ → `WillSlideOnSlope == false`, durağan kalır | NUnit |
| **T-F10** | Tek Çivi Pivot Kinematiği (`FastenerCount == 1`) | Eksantrik yükte parça `SinglePivotWorldPos` etrafında döner/sarkar | NUnit |
| **T-F11** | Çift Çivi Kuvvet Çifti Kilidi (`FastenerCount >= 2`, $d \ge 0.08\text{ m}$) | Dönme kilitlenir, yük `CornerBond4Interface`'e aktarılır | NUnit |
| **T-F12** | `WoodenPeg` Gevrek Kesme & `[K]` Sıfır Geri Kazanım | Aşırı yükte kırılır; sökümde `recoveredCount == 0` | NUnit |
| **T-F13** | `WroughtIronNail` Sünek Bükülme & `[K]` → `BentIronNail` | Söküm/aşırı yükte `BentIronNail` iadesi; örste düzeltilebilir | NUnit |
| **T-F14** | Taş Üstüne Çivi Yasağı vs Murç Kaması (`ToolMasonChisel`) | Taşa direkt çivi reddedilir; murç + kama veya harç kabul edilir | NUnit |
| **T-F15** | Harç Priz Eğrisi (`Cure01: 0.0 -> 1.0`) | Islak harçta (`0.0`) ağır blok kayar; kurumuş harçta (`1.0`) kilitlenir | NUnit |
| **T-F16** | `XPBD` OBB-OBB İstifleme Kararlılığı (5 kat üst üste kalas) | 120 adımda titreşimsiz sıfır çökme ve `0.60 s` sonunda tam uyku | NUnit |
| **T-F17** | `ISupportLossWakeReceiver` Propagasyonu | Alt duvar yıkılınca bağlı kapı/meşale `DynamicActive` olup düşer | NUnit |
| **T-F18** | `0 B GC` Stres Testi (10.000 SAT + Manifold + CoM iterasyonu) | `GC.GetAllocatedBytesForCurrentThread()` farkı `== 0 B` | NUnit |
| **T-F19** | Canlı PlayMode: Varsayılan Serbest vs `[Ctrl]` Snap Eşitliği | `[Ctrl]` yokken serbest açı, `[Ctrl]` basılıyken kenar/yüzey kilidi | PlayMode |
| **T-F20** | Canlı PlayMode: `LMB` Bırakma (Çatıdan Kalas Kayması) | $35^\circ$ merteğe `LMB` ile konan kalas kayıp yere düşer | PlayMode |
| **T-F21** | Canlı PlayMode: `Basılı LMB + [F]` ile Çivileme | 3 darbe sonunda `FastenerVisualInstance` `0.00 m` gömülür, kalas sabitlenir | PlayMode |
| **T-F22** | Canlı PlayMode: Dünya-Hedefli Çift El IK Doğrulaması | Sol el baskı noktasında, sağ el çekiç başı `NailHeadWorldPos` $\pm 2\text{ cm}$ içinde | PlayMode |
| **T-F23** | Canlı PlayMode: Creative Mode (`[F4]`) & `FreezePhysics` | Kaynak tüketimsiz inşa ve fizik dondurma/devam ettirme hatasız | PlayMode |
| **T-F24** | Kalite Kapısı (`quality-gate.ps1`) & VRAM/RAM Bütçesi | `0 Error / 0 Warning`, VRAM `< 16.0 MB`, RAM `< 2.500 MB`, `0 B/kare` GC | Pipeline |

---

## Faz Kapanış ve Kalite Kapısı Protokolü

Her fazın sonunda aşağıdaki doğrulama sırası zorunludur:
1. `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj` ile tüm mevcut testlerin + yeni `T-F*` testlerinin yeşil geçmesi.
2. Unity 6 `Editor.log` ve `telemetry_logs.db` üzerinde `0 Error / 0 Warning` ve `0 B/kare` GC Alloc teyidi.
3. Kök dizindeki devir ve faz raporu güncellemelerinin tamamlanmasının ardından `powershell -ExecutionPolicy Bypass -File scripts/quality-gate.ps1 -Phase <N>` çalıştırılması.
