# DOK4 — Adım Adım Geliştirme Planı (Nasıl Geliştireceğiz?)

[DOK1: Hedef ve Gereksinimler](./DOK1_HEDEF_VE_GEREKSINIMLER.md) | [DOK2: Mevcut Kod Debug ve Akış Raporu](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md) | [DOK3: Endüstri ve Literatür Araştırması](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md) | **DOK4: Adım Adım Geliştirme Planı**

> **Bağlı Dokümanlar ve Mimari Sözleşme:**
> - **Hedefler, İş Paketleri & Kabul Kriterleri (`IP-1..IP-5`, `AK-01..AK-25`):** [`DOK1_HEDEF_VE_GEREKSINIMLER.md`](./DOK1_HEDEF_VE_GEREKSINIMLER.md)
> - **Doğrulanmış Mevcut Kod Kök Nedenleri (`File:Line`):** [`DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md`](./DOK2_MEVCUT_KOD_DEBUG_VE_AKIS_RAPORU.md)
> - **Endüstri Referansları & Matematiksel Modeller:** [`DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md`](./DOK3_ENDUSTRI_VE_BENZER_PROJELER_ARASTIRMASI.md)
> - **Mimari Karar Günlüğü (`DEC-01..DEC-05`):** [`DECISIONS.md`](../../DECISIONS.md)
> - **Ön Denetim Raporu:** [`SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md`](../SORUNLAR_VE_ESKI_KOD_DENETIMI_2026_12_29.md)

---

## 1. Dalga Bağımlılık Diyagramı (`Dalga 1 -> Dalga 4`) ve Kesin Sıralama Kuralları

Bu plan, `DOK1`'deki `25` sorunu (`#1..#25`) ve `DOK2`'de kanıtlanan `17` eski/çakışan çöp kod yolunu **4 ardışık, atomik uygulama dalgasında (`Dalga 1 -> Dalga 4`)** çözer. Her dalga bir önceki dalganın kanonik altyapısı üzerine kuruludur; sıralama atlanamaz.

```mermaid
flowchart LR
    subgraph W1["Dalga 1 — DEC-01 (IP-1): Tekil '+' Raycast & 0-Ghost Slash Trail"]
        W1A["1.1 Eski 9 koni/FindNearest yolunu tara & sil"]
        W1B["1.2 SingleCrosshairRaycaster.cs (0-GC) + HUD/Input bağla"]
        W1C["1.3 URP 17 4-durumlu BladeTrail FSM (#19)"]
        W1A --> W1B --> W1C
    end

    subgraph W2["Dalga 2 — DEC-02 (IP-2): Fiziksel-Tek Taşıma & 3B Görseller"]
        W2A["2.1 Tüm !IsCreativeMode & hotbar/stack kaçaklarını sil"]
        W2B["2.2 AdobeBrick/GreenBrick gerçek 3B mesh (#20)"]
        W2C["2.3 1-El sağ-alt kova & 2-El ufuk-altı istif + [F4] Ele Doğurma (#21,#22)"]
        W2A --> W2B --> W2C
    end

    subgraph W3["Dalga 3 — IP-3: Otantik U4 Tuğla Hattı & [B]/[F2] Rehberi"]
        W3A["3.1 BrickMold 3B kum/kil + [K] sağlam kalıp iadesi (#12)"]
        W3B["3.2 BrickDryingRack 4-kat 3B tuğla + ıslak->kuru renk & yağmur (#13)"]
        W3C["3.3 ClampKiln [E] yükleme, çamur sıvama & 120°C buhar patlaması (#23)"]
        W3D["3.4 [B] Tarif Kitabı U4 kartları + [F2] menü senkronu (#11)"]
        W3A --> W3B --> W3C --> W3D
    end

    subgraph W4["Dalga 4 — DEC-03/04/05 (IP-4, IP-5): Akışkan Sıvı Beton & 5-Ekol Denge"]
        W4A["4.1 Eski yeşil katı küp hayaletini & hotbar beton yollarını SİL (#24)"]
        W4B["4.2 HandleRigidTimberConcreteBlowoutOrSpill -> InjectPour tek akış (#15)"]
        W4C["4.3 Kalıp dolumu + IronTampingRod şişleme + ACI 347 kürlenme + Zemin Birikintisi"]
        W4D["4.4 [F2] Betonarme canlı inşa sıvı akışı + [K] sadakati + 5-Ekol statik denge (#8,#14,#16)"]
        W4A --> W4B --> W4C --> W4D
    end

    G1{"Dalga 1 QA Kapısı (AK-01..07,18,19,25)"}
    G2{"Dalga 2 QA Kapısı (AK-09,10,17,20,21,22)"}
    G3{"Dalga 3 QA Kapısı (AK-11,12,13,22,23)"}
    G4{"Dalga 4 + Final QA Kapısı (AK-08,14,15,16,24 + verify-delivery.ps1)"}

    W1 --> G1 --> W2 --> G2 --> W3 --> G3 --> W4 --> G4
```

### 1.1. Zorunlu Sıralama ve Eski Çöp Kod Temizliği Yasaları

1. **Önce Sil, Sonra Ekle (`Delete-Old-Path First`):** Her dalgaya başlamadan önce `Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "<sembol>"` çalıştırılır. Eski çakışan kod dalı (`FindNearest*`, `dot >= 0.82..0.88`, `!IsCreativeMode`, `TimberBuildPreviewKind.FreshConcreteBucket`) yorum satırına alınarak veya bayrak arkasına saklanarak **bırakılamaz**; yeni kanonik kod yazılmadan önce veya aynı atomik düzenlemede silinir.
2. **Dalgalar Arası Bağımlılık Gerekçesi:**
   - **Dalga 2, Dalga 1'e bağımlıdır:** Yerdeki gevşek tuğla ve fiziksel eşyaların `[E]` ile alınması (`#9`) ve `[K]` sökümü (`#8`) tekil `SingleCrosshairRaycaster.CurrentHit` sonucunu kullanır.
   - **Dalga 3, Dalga 1 + Dalga 2'ye bağımlıdır:** `BrickMold -> BrickDryingRack -> ClampKiln` zinciri `CarryCore`'daki `2-El GreenBrickStack / BrickStack` yükünü okur ve `+` ışınıyla kalıp/raf/fırın seçer.
   - **Dalga 4, Dalga 1 + Dalga 2'ye bağımlıdır:** Sıvı beton `[RMB]` dökümü hotbar slotundan değil, Dalga 2'deki `1-El` fiziksel beton kovasından ve Dalga 1'deki `SingleCrosshairRaycaster.CurrentHit` hedefinden beslenir.
3. **Bağımsız Denetmen Kapısı:** Her dalga bitiminde kodu yazan ajan "bitti" diyemez; taze bağlamlı bağımsız bir `stratocraft-adversarial-qa` denetmen alt-ajanı o dalganın `T01..T25` testlerini koşup onaylamadan bir sonraki dalgaya geçilmez.

---

## 2. Dalga Bazlı Detaylı Mühendislik Şartnameleri

---

### 2.1. Dalga 1 — Tek Yetkili Merkezi Artı-İşareti (`+`) Raycast Hakemi & Sıfır Hayalet Kılıç İzi (`DEC-01`)

**Kapsam:** `IP-1` · **Sorunlar:** `#1, #2, #3, #4, #5, #6, #7, #18, #19, #25` · **Kabul Kriterleri:** `AK-01..AK-07, AK-18, AK-19, AK-25`

#### A. Yeni Dosya: `Assets/_Stratocraft/Character/SingleCrosshairRaycaster.cs`

`DOK3 §1.2–§1.3` (Unity 6 `ViewportPointToRay(0.5, 0.5, 0)`, birleşik oklüzyon maskesi, `QueryTriggerInteraction.Ignore`, yerel-uzay `Ray-OBB` Kay-Kajiya slab kesişimi) referansıyla sıfır-GC çalışan tek yetkili merkezi ışın hakemi oluşturulur.

> [!IMPORTANT]
> **`verify-delivery.ps1` Kuralı:** `Stage1` içinde `UnityEngine.Camera.main` yasaklıdır! `SingleCrosshairRaycaster`, aktif oyuncu kamerasını `Stage1InteractivePlayController` tarafından açıkça geçirilen `Camera playerCam` parametresiyle alır.

```csharp
#nullable enable
using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// DEC-01: Merkezi '+' nisangahinin dunyada vurabilecegi kanonik hedef kategorileri.
    /// </summary>
    public enum CrosshairTargetKind : byte
    {
        None = 0,
        WorldTerrainOrSolid = 1,
        RigidTimberOrMasonryPiece = 2,
        LooseMasonryPiece = 3,
        U4BrickMold = 4,
        U4BrickDryingRack = 5,
        U4ClampKiln = 6,
        U4PalletSled = 7,
        SiteStation = 8,
        SiteRigOrCrane = 9,
        SiteTarpaulinOrBrazier = 10,
        SitePileOrPallet = 11,
        InteriorFixtureOrDoor = 12,
        DroppedWorldItem = 13,
        IdleLogArchCart = 14,
        ConstructionBlueprint = 15
    }

    /// <summary>
    /// Her karede 0-GC olarak uretilen tekil merkezi '+' vurus sonucu.
    /// HUD ipucu ile [E]/[K]/[RMB] eylemleri yalnizca bu struct'i tuketir (#18).
    /// </summary>
    public readonly struct CrosshairHit
    {
        public readonly CrosshairTargetKind Kind;
        public readonly int EntityId;          // Primary ID veya dizi indeksi
        public readonly int SecondaryIndex;    // Alt parca / yuva / parca indeksi (-1 ise yok)
        public readonly float DistanceM;
        public readonly Vector3 HitPoint;
        public readonly Vector3 HitNormal;
        public readonly bool IsOccluded;

        public bool HasTarget => Kind != CrosshairTargetKind.None && Kind != CrosshairTargetKind.WorldTerrainOrSolid && !IsOccluded;
        public bool HasAnySurface => Kind != CrosshairTargetKind.None && !IsOccluded;

        public CrosshairHit(
            CrosshairTargetKind kind,
            int entityId,
            int secondaryIndex,
            float distanceM,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isOccluded = false)
        {
            Kind = kind;
            EntityId = entityId;
            SecondaryIndex = secondaryIndex;
            DistanceM = distanceM;
            HitPoint = hitPoint;
            HitNormal = hitNormal;
            IsOccluded = isOccluded;
        }

        public static readonly CrosshairHit Empty = new CrosshairHit(
            CrosshairTargetKind.None, -1, -1, float.PositiveInfinity, Vector3.zero, Vector3.up, false);
    }

    /// <summary>
    /// Collider'siz veri-odakli varliklar (U4, istasyonlar, paletler, mobilya, yerdeki esyalar)
    /// icin siki 3B OBB aday kaydi (stack/struct, 0-GC).
    /// </summary>
    public readonly struct CrosshairObbCandidate
    {
        public readonly CrosshairTargetKind Kind;
        public readonly int EntityId;
        public readonly int SecondaryIndex;
        public readonly Vector3 CenterWorld;
        public readonly Quaternion RotationWorld;
        public readonly Vector3 HalfExtents;
        public readonly float MaxReachM;

        public CrosshairObbCandidate(
            CrosshairTargetKind kind,
            int entityId,
            int secondaryIndex,
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 halfExtents,
            float maxReachM)
        {
            Kind = kind;
            EntityId = entityId;
            SecondaryIndex = secondaryIndex;
            CenterWorld = centerWorld;
            RotationWorld = rotationWorld;
            HalfExtents = halfExtents;
            MaxReachM = maxReachM;
        }
    }

    /// <summary>
    /// DEC-01 Tek Yetkili Merkezi '+' Raycast Hakemi (0 B/kare steady-state GC).
    /// </summary>
    public sealed class SingleCrosshairRaycaster
    {
        public const float DefaultMaxReachM = 4.25f;
        private const int PhysicsHitBufferCapacity = 32;

        // Sabit on-ayrilmis tampon -> Physics.RaycastNonAlloc 0-GC
        private readonly RaycastHit[] _physicsHitBuffer = new RaycastHit[PhysicsHitBufferCapacity];

        // Katman maskeleri: WorldOcclusion | Interactable; Player & FirstPersonCarryProxy dislanir!
        public int WorldOcclusionMask { get; set; }
        public int InteractableMask { get; set; }
        public int ExcludedSelfAndCarryMask { get; set; }

        public Ray CurrentRay { get; private set; }
        public float CurrentOcclusionDistanceM { get; private set; } = DefaultMaxReachM;
        public CrosshairHit CurrentHit { get; private set; } = CrosshairHit.Empty;
        public int LastComputedFrame { get; private set; } = -1;

        /// <summary>
        /// Her Update() basinda (HUD ve tus islemlerinden ONCE) tam bir kez cagrilir.
        /// 1) ViewportPointToRay(0.5, 0.5, 0) ile merkezi isini uretir.
        /// 2) Physics.RaycastNonAlloc (QueryTriggerInteraction.Ignore) ile duvar/arazi okluzyon mesafesini (tOcclusion) kilitler.
        /// 3) Tum veri-odakli kontrolculerin siki 3B OBB adaylarini [0..min(MaxReachM, tOcclusion)] araliginda yaristirir.
        /// </summary>
        public void BeginFrameRaycast(Camera playerCam, float maxReachM = DefaultMaxReachM)
        {
            LastComputedFrame = Time.frameCount;
            CurrentHit = CrosshairHit.Empty;
            CurrentOcclusionDistanceM = maxReachM;

            if (playerCam == null)
                return;

            Ray ray = playerCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            CurrentRay = ray;

            int combinedMask = (WorldOcclusionMask | InteractableMask) & ~ExcludedSelfAndCarryMask;
            int hitCount = Physics.RaycastNonAlloc(
                ray,
                _physicsHitBuffer,
                maxReachM,
                combinedMask,
                QueryTriggerInteraction.Ignore);

            float closestT = maxReachM;
            int closestIdx = -1;
            for (int i = 0; i < hitCount; i++)
            {
                float d = _physicsHitBuffer[i].distance;
                if (d >= 0.02f && d < closestT)
                {
                    closestT = d;
                    closestIdx = i;
                }
            }

            if (closestIdx >= 0)
            {
                RaycastHit h = _physicsHitBuffer[closestIdx];
                CurrentOcclusionDistanceM = h.distance;
                CurrentHit = new CrosshairHit(
                    CrosshairTargetKind.WorldTerrainOrSolid,
                    h.colliderInstanceID,
                    -1,
                    h.distance,
                    h.point,
                    h.normal,
                    false);
            }
        }

        /// <summary>
        /// Bir kontrolcunun kendi veri-odakli 3B OBB adayini mevcut kazanana karsi yaristirir.
        /// Duvar/arazi arkasindaki (tEnter > CurrentOcclusionDistanceM + 0.015f) hicbir aday kazanamaz.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SubmitObbCandidate(in CrosshairObbCandidate candidate)
        {
            float upperT = Mathf.Min(candidate.MaxReachM, CurrentHit.HasAnySurface ? CurrentHit.DistanceM : CurrentOcclusionDistanceM);
            if (upperT <= 0.02f)
                return;

            if (TryIntersectRayObb(
                CurrentRay,
                candidate.CenterWorld,
                candidate.RotationWorld,
                candidate.HalfExtents,
                upperT,
                out float tEnter,
                out Vector3 hitNormalWorld))
            {
                if (tEnter < CurrentHit.DistanceM)
                {
                    Vector3 hitPoint = CurrentRay.origin + CurrentRay.direction * tEnter;
                    CurrentHit = new CrosshairHit(
                        candidate.Kind,
                        candidate.EntityId,
                        candidate.SecondaryIndex,
                        tEnter,
                        hitPoint,
                        hitNormalWorld,
                        false);
                }
            }
        }

        /// <summary>
        /// RigidTimberBridge gibi kendi kesin 3B raycast sonucu olan yapilar icin dogrudan vurus yaristirma.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SubmitExactRayHit(
            CrosshairTargetKind kind,
            int entityId,
            int secondaryIndex,
            float distanceM,
            Vector3 hitPoint,
            Vector3 hitNormal,
            float maxReachM)
        {
            if (distanceM < 0.02f || distanceM > maxReachM || distanceM > CurrentOcclusionDistanceM + 0.02f)
                return;

            if (distanceM < CurrentHit.DistanceM)
            {
                CurrentHit = new CrosshairHit(kind, entityId, secondaryIndex, distanceM, hitPoint, hitNormal, false);
            }
        }

        /// <summary>
        /// Yerel uzay Kay-Kajiya / Smits 3B Ray-OBB slab kesisimi (0-GC, saf matematik).
        /// </summary>
        public static bool TryIntersectRayObb(
            Ray worldRay,
            Vector3 centerWorld,
            Quaternion rotationWorld,
            Vector3 halfExtents,
            float maxDistanceM,
            out float tEnter,
            out Vector3 normalWorld)
        {
            tEnter = 0f;
            normalWorld = Vector3.up;

            Quaternion invRot = Quaternion.Inverse(rotationWorld);
            Vector3 o = invRot * (worldRay.origin - centerWorld);
            Vector3 d = invRot * worldRay.direction;

            float tMin = 0f;
            float tMax = maxDistanceM;
            int hitAxis = -1;
            float hitSign = 1f;

            // X, Y, Z slab testleri
            if (!TestSlab(o.x, d.x, halfExtents.x, 0, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.y, d.y, halfExtents.y, 1, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.z, d.z, halfExtents.z, 2, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;

            if (tMin < 0.02f || tMin > maxDistanceM)
                return false;

            tEnter = tMin;
            Vector3 localNormal = hitAxis == 0 ? new Vector3(hitSign, 0f, 0f)
                                : hitAxis == 1 ? new Vector3(0f, hitSign, 0f)
                                : new Vector3(0f, 0f, hitSign);
            normalWorld = rotationWorld * localNormal;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TestSlab(
            float originAxis, float dirAxis, float halfExtent, int axisIndex,
            ref float tMin, ref float tMax, ref int hitAxis, ref float hitSign)
        {
            if (Mathf.Abs(dirAxis) < 1e-6f)
                return originAxis >= -halfExtent && originAxis <= halfExtent;

            float invD = 1f / dirAxis;
            float t1 = (-halfExtent - originAxis) * invD;
            float t2 = (halfExtent - originAxis) * invD;
            float sign = -1f;
            if (t1 > t2)
            {
                float tmp = t1; t1 = t2; t2 = tmp;
                sign = 1f;
            }
            if (t1 > tMin)
            {
                tMin = t1;
                hitAxis = axisIndex;
                hitSign = sign;
            }
            if (t2 < tMax)
                tMax = t2;
            return tMin <= tMax;
        }
    }
}
```

#### B. Eski Çöp Yolların Kesin Silme / Değiştirme Haritası (`DOK2 §2.1` Satır Haritası)

| Dosya | Kesin Satır Aralığı & Sembol | Silinecek Eski Çöp Davranış | Yeni Kanonik Davranış |
| :--- | :--- | :--- | :--- |
| [Stage1TimberSiteRigController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs) | `L4967-5010` (`TryFindBestAimedU4Entity`) | `dot >= 0.82f / 0.86f` konisi | **SİL.** `SubmitU4ObbCandidates(SingleCrosshairRaycaster)` yaz: her `BrickMold`, `BrickDryingRack`, `ClampKiln`, `PalletSled` için gerçek 3B bounding box `halfExtents` + `Rotation` ile `SubmitObbCandidate` çağır. |
| [Stage1TimberSiteRigController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs) | `L7203-7243` (`FindAimedRig`, `FindAimedStationIndex`), `L7799-7845` (`FindNearestStationIndex`, `TryInteractWithNearestStation`), `L5430, 5529, 6551, 6560` | `dot >= 0.84` konileri, `playerCam == null` fallback'leri, `L7834` bakışsız `TryBatchFeedNearestStationFuel`, `L6560` bakışsız HUD | **SİL.** `SubmitSiteRigAndStationObbCandidates(SingleCrosshairRaycaster)` yaz; `[E]` ve HUD sadece `CurrentHit.Kind == SiteStation / SiteRigOrCrane / SiteTarpaulinOrBrazier` olduğunda `CurrentHit.EntityId` ile çalışır. |
| [Stage1TimberSiteRigController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs) | `L6679-6714` (`TryDismantleNearestStationKeyK`), `L448-475`, `L5842-5915`, `L6785` (`TryFindNearestSitePile`, `TryDepositFromHolsterCarryIntoNearestPallet`) | `SiteTarpaulinShed` (`3.8m`) & `SiteBrazier` (`3.4m`) saf `sqrMagnitude`; kucak doluyken bakışsız `3.8m` palete boşaltma | **SİL.** `SubmitSitePileObbCandidates(SingleCrosshairRaycaster)` ekle; branda/mangal `[K]` ve palet `[E]`/`[RMB]`/`[K]` yalnızca `CurrentHit` eşleştiğinde çalışır. |
| [Stage1TimberInteriorController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberInteriorController.cs) | `L408-458` (`FindTargetedOrNearestFixture`), `L1056`, `L2617`, `L2624`, `L3643-3655` (`FindNearestFixture`), `L4927-4941` | OBB ıskalayınca `dot >= 0.88` koni fallback'i; `L1056` `[K]` fallback'i; `L2617/2624` bakışsız chinking; `L4941` bakışsız HUD | **SİL.** `SubmitInteriorFixtureObbCandidates(SingleCrosshairRaycaster)` ekle; `FindNearestFixture` tüm oyuncu etkileşimi ve HUD çağrılarından kaldırılır. |
| [Stage1MatterCrystalAndMiningController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1MatterCrystalAndMiningController.cs) | `L1642-1684` (`FindBestAimedDroppedWorldItemIndex`) | `along >= 0.10`, `dot >= 0.88`, `allowedRadius = 0.36/0.30m` sanal silindir | **SİL.** `SubmitDroppedWorldItemObbCandidates(SingleCrosshairRaycaster)` ekle; her yerdeki eşya için kendi gerçek mesh `halfExtents` (`min 0.08m`, `max` gerçek ölçek) ile sıkı OBB slab testi yap. |
| [Stage1LogArchCartController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1LogArchCartController.cs) | `L408-424` (`TryDismantleNearestIdleCart`) | Saf `Vector2.Distance` XZ `<= 3.5f` bakışsız `[K]` sökme | **SİL.** `SubmitIdleCartObbCandidates(SingleCrosshairRaycaster)` ekle; `[K]` yalnızca `CurrentHit.Kind == IdleLogArchCart` iken `TryDismantleIdleCartById(CurrentHit.EntityId)` çağırır. |
| [Stage1InteractivePlayController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs) | `L6224-6274` (`[K]`), `L6451-6585` (`[E]`), `L15246, 20285, 21566`, HUD prompt üretici | 11 ayrı yarıştırılan `consumedEarlyInteract` çağrısı + ayrı HUD prompt sorguları | `Update()` başında **tek kez** `_crosshairRaycaster.BeginFrameRaycast(_playerCamera)` + tüm 6 kontrolcünün `Submit*Candidates` çağrısı koşar. HUD prompt, `[E]` ve `[K]` tek bir `switch (_crosshairRaycaster.CurrentHit.Kind)` üzerinden çalışır. |

#### C. URP 17 4-Durumlu Kılıç/Katana Savurma İzi Düzeltmesi (`#19`)

Hedef dosya: [Stage1CombatFeedbackAndArenaBridge.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1CombatFeedbackAndArenaBridge.cs#L976-L1030) (`DOK2 §2.3`, `DOK3 §2.2`).

1. **Veri Yapıları (`0 B/kare` GC):**
   - `private enum BladeTrailState : byte { Idle = 0, Emitting = 1, Draining = 2, Cleared = 3 }`
   - `private struct BladeTrailSample { public Vector3 BasePt; public Vector3 TipPt; public float Timestamp; public Color32 Color; }`
   - Sabit kapasiteli halka/dizi tamponu (`MaxSamples = 24`), `Start()` / mesh oluşturmada bir kez `_trailMesh.MarkDynamic()`.
   - Sabit eşikler: `MaxSampleLifetimeSec = 0.20f`, `MaxTeleportStepM = 1.80f`.
2. **Kesin Temizlik Kuralı (`L978` Hata Kökünü Yok Etme):**
   - `private void ForceClearBladeTrail()` yardımcı metodu eklenir: `_trailPointCount = 0; _trailState = BladeTrailState.Idle; if (_trailMesh != null) _trailMesh.Clear();`.
   - `UpdateBladeSwingTrailMesh(combatBridge)` içinde **`L978` değiştirilir**:
     ```csharp
     if (_trailMesh == null) return;
     if (combatBridge == null || !combatBridge.AreBladePointsValid)
     {
         ForceClearBladeTrail(); // BUG #19 FIX: Asla temizlemeden erken return etme!
         return;
     }
     ```
   - Her karede önce süresi dolan örnekler (`now - sample.Timestamp > MaxSampleLifetimeSec`) düşürülür.
   - `SlashPhase == ActiveFullArcSwing || Thrust >= 0.15f` ise `Emitting` durumunda yeni örnek eklenir (ancak `Vector3.Distance(prevTip, tipPt) > MaxTeleportStepM` ise ışınlanma sıçramasını çizmemek için `ForceClearBladeTrail()` çağrılır).
   - Savurma bittiğinde (`Draining`), yeni örnek eklenmez; yalnızca mevcut örnekler `0.20 sn` içinde sönümlenir ve geçerli örnek sayısı `< 2` olduğunda **`ForceClearBladeTrail()`** ile `_trailMesh.Clear()` garanti edilir.
   - `OnDisable()` ve `OnDestroy()` içinde de `ForceClearBladeTrail()` zorunlu çağrılır.

---

### 2.2. Dalga 2 — Evrensel Fiziksel-Tek Taşıma (`[F4]` Dahil), `1-El` vs `2-El` Kadrajı ve Gerçek 3B Mesh'ler (`DEC-02`)

**Kapsam:** `IP-2` · **Sorunlar:** `#9, #10, #17, #20, #21, #22` · **Kabul Kriterleri:** `AK-09, AK-10, AK-17, AK-20, AK-21, AK-22`

#### A. Tüm `!IsCreativeMode` ve Hotbar/Stack Kaçaklarının Tamamen Silinmesi (`#10, #17, #22`)

1. **Tek Merkezi Kural Fonksiyonu (`InventoryWeightAndEncumbranceSystem.cs`):**
   - `public static bool IsStrictlyPhysicalCarryOnly(InventoryItemKind kind)` tanımlanır: `FiredBrick`, `AdobeBrick`, `GreenBrick` (veya yaş alt-türü), `RoofTile`, `AshlarBlock`, `TimberPlank`, `TimberLog`, `Door`, `SteelHBeamColumn`, `SteelXBraceAndDeck`, `FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `MortarBucket` için **daima `true`** döner (`IsCreativeMode` parametresi **almaz!**).
   - `GetPocketMaxStack` ([InventoryWeightAndEncumbranceSystem.cs:405-420](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/InventoryWeightAndEncumbranceSystem.cs#L405-L420)): `IsStrictlyPhysicalCarryOnly(kind)` true ise `isCreativeMode` ne olursa olsun **`return 0;`** döndürür (`CreativeFallbackPocketStack = 64` yalnızca cep/çanta eşyaları için geçerlidir).
2. **4 Kaçak Kapısının Kapatılması (`DOK2 §2.2.A`):**
   - **Kaçak 1 (`Stage1MatterCrystalAndMiningController.cs:2431`):** `if (isPhysicalCarryOnly && !holsterCtrl.IsCreativeMode)` -> **`if (isPhysicalCarryOnly)`** yapılır. `[F4]`'te yerden `[E]` ile alınan tuğla/kova da doğrudan `CarryCore`'a girer.
   - **Kaçak 2 (`Stage1VisualHotbarAndInventoryUi.cs:251-328, 687-731, 1804-1835, 2724-2800`):**
     - `CanStackWith`: `IsStrictlyPhysicalCarryOnly` türleri için `false`.
     - `TryAddHarvestedWorldItem` ve `AddItem`: `IsStrictlyPhysicalCarryOnly` gelirse hotbar/çantaya yazmayı reddeder ve doğrudan `DeliverPhysicalItemToHandsOrGround(...)` akışına yönlendirir.
     - `BuildSlotForCraftOutput` (`L1804-1835`): Tuğla/kiremit/taş/dolu kova tarif çıktıları hotbar slotuna `x4` yazılmaz; istasyon tablasına/oyuncunun ellerine fiziksel olarak teslim edilir.
   - **Kaçak 3 (`Stage1TimberInteriorController.cs:3196` & `Stage1TimberSiteRigController.cs:5177, 5224`):** `MortarMixingTrough` boş kovayı doldurunca oyuncunun sağ eline `1-El` fiziksel dolu kova (`CarryKind.SingleBucket`) verir (veya tekne kenarına 3B dolu kova doğurur). U4 raf/fırın boşaltmadaki `!holsterCtrl.IsCreativeMode` dalları silinir.
   - **Kaçak 4 (`Stage1InteractivePlayController.cs:17878-17930` — `[F2]` Şantiye Kitleri):** `SpawnStockedSiteSupplyChest` içindeki `FreshConcreteBucket x192`, `Grobeton x64`, `FiredBrick x256`, `MortarBucket x64`, `SteelHBeam x128` sandık basımları **silinir**; bunun yerine şantiye pedi kenarına **fiziksel tuğla paleti, dolu beton harç teknesi + boş/dolu şantiye kovaları ve çelik/kereste istif paletleri** doğurulur.
3. **`[F4]` Yaratıcı Mod Doğrudan Ele Doğurma (`Direct-to-Hands`) ve HUD Rozeti (`#17, #22`):**
   - `[F4]` katalog seçimi `IsStrictlyPhysicalCarryOnly(kind)` ise atomik `TrySpawnCreativePhysicalItemToHands(kind, subId)` çağırır:
     - Oyuncunun elleri boşsa -> kova için `1-El` (`CarryKind.SingleBucket`), tuğla/kerpiç/kiremit için `2-El` (`4` adet istif), taş/kütük/çelik için `2-El` (`1` adet) doğrudan `CarryCore`'a doğar.
     - Oyuncunun elleri doluysa -> mevcut yük ezilmez; oyuncunun `1.2 m` önündeki sağlam araziye gerçek 3B fiziksel dünya eşyası/istifi olarak doğar ve HUD'da `"Eller dolu — nesne onunuzdeki zemine birakildi ([G] ile elinizi bosaltin)"` bilgi şeridi gösterilir.
   - `[F4]` açıkken ekranın üst-orta bandında yüksek kontrastlı **`[YARATICI MOD — F4]`** rozeti sürekli yanar; kapatılınca kaybolur.

#### B. `#20` Çift Kök Nedeninin Çözümü ve Gerçek 3B Zemin Eşyası Ölçü/Renk Şartnamesi

`DOK2 §2.2.B`'de keşfedilen çift kök nedenin ikisi birden düzeltilir:
1. **`InventoryWeightAndEncumbranceSystem.cs:951` & `PhysicalItemArchetype` Enumu:**
   - `PhysicalItemArchetype` içine `AdobeBrickItem` ve `GreenBrickItem` (veya `BrickItem` + nem/pişirim alt-türü) eklenir; `L951` satırındaki `lut[CanonicalInventoryItemIds.AdobeBrick] = PhysicalItemArchetype.ArchitecturalBlock;` eşlemesi **`PhysicalItemArchetype.AdobeBrickItem`** olarak değiştirilir (`L952..954` `AshlarBlockItem`/`FiredBrickItem`/`RoofTileItem` ile tutarlı hale getirilir).
2. **`PhysicalItemMeshFactory.cs:425, 616` & `Stage1MatterCrystalAndMiningController.cs:1577-1595`:**
   - Tüm şantiye malzemeleri için gerçek oranlı UV-Free `Color32` prosedürel 3B mesh ve zemin ölçekleri tanımlanır (`+0.0 MB` VRAM):

| Malzeme / Eşya | Arketip | Gerçek 3B Geometri & Ölçü (`m`) | UV-Free `Color32` Yüzey Rengi |
| :--- | :--- | :--- | :--- |
| **Yaş Tuğla (`GreenBrick`)** | `GreenBrickItem` | Standart tuğla prizması `0.225 × 0.075 × 0.110 m` (pahlı kenar + ıslak üst parıltı) | Koyu ıslak çamur kahvesi `RGB(88, 60, 42)` |
| **Kuru Kerpiç / Ham Tuğla (`AdobeBrick`)** | `AdobeBrickItem` | Standart tuğla/kerpiç prizması `0.225 × 0.075 × 0.110 m` (saman/toprak tonlamalı vertex rengi) | Açık kuru toprak / krem-ten `RGB(176, 146, 112)` |
| **Pişmiş Tuğla (`FiredBrick`)** | `FiredBrickItem` | Standart tuğla prizması `0.225 × 0.075 × 0.110 m` (fırınlanmış kenar gölgeli) | Sıcak terakota kırmızısı `RGB(178, 72, 46)` |
| **Çatı Kiremidi (`RoofTile`)** | `RoofTileItem` | Kavisli oluklu kiremit profili `0.340 × 0.065 × 0.210 m` | Terakota kiremit `RGB(186, 82, 52)` |
| **Kesme Taş (`AshlarBlock`)** | `AshlarBlockItem` | Yontulmuş taş blok `0.360 × 0.200 × 0.220 m` | Doğal kireçtaşı/granit `RGB(148, 146, 138)` |
| **Dolu Beton / Harç Kovası** | `FilledBucketItem` | Silindirik/konik şantiye kovası (`Ø0.28 m × 0.30 m`) + kemerli tel sap + iç yüzey sıvı diski | Kova gövde demir/meşe + iç disk: taze beton `RGB(108, 112, 116)`, grobeton `RGB(132, 130, 122)`, harç `RGB(198, 190, 174)` |

- `Stage1MatterCrystalAndMiningController.cs:1584-1595`: `None` fallback'i `0.46 m Stone` küpüne düşmek yerine bilinen tüm yapı malzemelerini arketip eşlemesine zorlar (`Debug.Assert` ile eksik arketip yakalanır).
- **`#9` Gevşek Tuğla Geri Alma:** `Stage1InteractivePlayController.cs:6484-6504` artık kendi ayrı ışınını atmaz; `SingleCrosshairRaycaster.CurrentHit.Kind == CrosshairTargetKind.LooseMasonryPiece` olduğunda `TryPickupLooseMasonryPieceById` çağırır, doğrudan `2-El` `CarryCore`'a alır ve `[G]` ile yere bırakıldığında doğru `subId`/`MaterialId` ile gerçek 3B tuğla doğurur.

#### C. `1-El` Sağ-Alt Kova vs `2-El` Ufuk-Altı İstif Kadrajı (`#21`)

Hedef dosyalar: [PhysicalCarryState.cs](file:///d:/oyun/Assets/_Stratocraft/Inventory/Systems/PhysicalCarryState.cs#L13-L32) ve [Stage1HolsterAndBackpackController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1HolsterAndBackpackController.cs#L4736-L4920).

1. **`CarryKind.SingleBucket = 16` (`PhysicalCarryState.cs`):**
   - Tek dolu veya boş beton/harç kovası için `CarryKind.SingleBucket` eklenir (sağ el meşgul, sol el serbest; merdiven tırmanışı kilitlenmez, iki elli silahlar kilitlidir). `DualBuckets` yalnızca oyuncu bilinçli olarak ikinci kovayı aldığında kullanılır; varsayılan kova alımı/dolumu **`SingleBucket` (`1-El`)** olarak çalışır.
2. **Kamera Merkezi `%40×%40` Koruma Kuralı (`Stage1HolsterAndBackpackController.cs:4736-4920`):**
   - Eski `localPosition = new Vector3(0.0f, -0.26f, 0.56f)` (`L4740`) ve çift kutulu `DualBuckets` (`L4864-4870`) **silinir**.
   - **1-El Dolu Kova (`SingleBucket`):** `localPosition = new Vector3(+0.30f, -0.34f, 0.58f)`, `localRotation = Quaternion.Euler(4f, -12f, 0f)`, silindirik kova + sap + üst sıvı diski (`Viewport X ≈ 0.72..0.93, Y ≈ 0.05..0.33`).
   - **2-El Tuğla/Kerpiç/Kiremit İstifi (`BrickStack` / `GreenBrickStack` / `RoofTileStack`):** `localPosition = new Vector3(0.0f, -0.39f, 0.60f)`, en fazla `4` adet **ayrı ayrı** `0.225 × 0.075 × 0.110 m` tuğla (`2×2` alt-üst dizilim, aralarında `8 mm` koyu gölge boşluğu -> toplam yükseklik `0.158 m`, üst kenar kamera merkezinin `-0.23 m` altında, **`Viewport Y < 0.28`**). Merkezi `+` nişan penceresi (`Viewport X: 0.30..0.70, Y: 0.35..0.75`) `%100` engelsiz kalır.
   - **2-El Kütük/Kalas/Taş:** Kütük sağ omuz-yan ofsetinde (`X = +0.34, Y = -0.24`), taş blok alt-orta (`Y = -0.40, Z = 0.62`) konumlanır.

---

### 2.3. Dalga 3 — Otantik U4 Tuğla / Kurutma Rafı / Sahra Fırını Hattı & `[B]`/`[F2]` Rehberi

**Kapsam:** `IP-3` · **Sorunlar:** `#11, #12, #13, #22, #23` · **Kabul Kriterleri:** `AK-11, AK-12, AK-13, AK-22, AK-23`

#### A. Saf C# Çekirdek Uzantıları (`Assets/_Stratocraft/Physics/Materials/BrickAndCeramicProcessCore.cs`)

`BrickAndCeramicProcessCore.cs` mevcut `ClampKilnRecord` yapısını koruyarak artımlı şantiye yüklemesi ve yağmur erimesi için `0-GC` statik metotlar ekler (böylece `.NET 10` `StandaloneCoreTests` altında Unity olmadan doğrulanabilir):

```csharp
// BrickAndCeramicProcessCore.cs — Mevcut sabitleri TEKRARLAMADAN sıkılaştırma & yeni 0-GC metotlar:
// - Mevcut KilnSafeMoistureThreshold01 (L424): 0.10f -> 0.08f (<= %8 güvenli, hedef %5; yeni sabit eklenmez!)
// - Mevcut ClampKilnRecord.WetBricksAbove10Pct (L263): WetBricksAboveSafeThreshold olarak yeniden adlandırılır (veya KilnSafeMoistureThreshold01 ile tek eşikten beslenir)
// - Mevcut HotKilnBurnTempThresholdC = 80.0f (L447) ve BareHandBurnDamageHp = 8.0f (L449) doğrudan yeniden kullanılır!
public const float WetBrickSteamSpallTempC = 120.0f;           // 100-204°C water-smoking eşiği
public const float WetBrickSpallLossFraction = 0.75f;          // Islak tuğlaların >= %75'i moloz firesi

public static ClampKilnRecord CreateEmptyClampKiln(bool isPermanentMasonryKiln = false);

public static bool TryLoadBricksIntoClampKiln(
    ref ClampKilnRecord kiln,
    int brickCount,
    float batchMoisture01,
    bool isTileBatch,
    bool confirmWetLoadOverride,
    out bool requiresWetSteamWarning);

public static bool TryAddFuelToClampKiln(ref ClampKilnRecord kiln, int fuelUnits);
public static bool TryMudSealClampKiln(ref ClampKilnRecord kiln);
public static bool TryDismantleClampKiln(in ClampKilnRecord kiln, out float burnDamageHp);
```

- `TryLoadBricksIntoClampKiln`: `batchMoisture01 > KilnSafeMoistureThreshold01` (`> 0.08f`, mevcut `L424` sabiti) ve `confirmWetLoadOverride == false` ise `requiresWetSteamWarning = true` ve `return false` döner (1. `[E]` basışı kırmızı uyarı verir, yüklemez). Oyuncu `5 sn` içinde ikinci kez `[E]` basarsa `confirmWetLoadOverride = true` ile ıslak tuğlaları yükler ve `kiln.WetBricksAboveSafeThreshold += brickCount; kiln.HasWetBrickSteamWarning = true;` işaretler.
- `StepKilnFiringAndCooldown`: Sıcaklık `WetBrickSteamSpallTempC` (`120°C`) eşiğini geçtiğinde `kiln.WetBricksAboveSafeThreshold > 0` ise tek seferlik `SteamSpallingOccurred` olayı tetiklenir; ıslak tuğlaların `Math.Max(1, (int)MathF.Ceiling(wetCount * WetBrickSpallLossFraction))` adedi `BrickRubbleCount`'a eklenerek parçalanır.

#### B. Görsel ve Etkileşim Bağlaması (`Assets/_Stratocraft/Character/Stage1TimberSiteRigController.cs`)

| İstasyon | Mevcut Hata (`DOK2 §2.4`) | Dalga 3 Kesin Uygulaması |
| :--- | :--- | :--- |
| **`BrickMold`** | `L5127, 5136` `!IsCreativeMode` baypası; `L4637` sıfır 3B iç güncelleme; `L4801` `[K]` `TimberPlank` veriyor. | 1) `!IsCreativeMode` baypası silinir (`#22`).<br>2) `RebuildBrickMoldVisualMesh(moldIdx, in moldState)` yazılır: `Placed` = boş 4 gözlü ahşap çerçeve; `Sanded` = göz tabanlarında ince sarı kum tabakası (`RGB 212, 188, 134`); `ClayFilled` = taşkın koyu ıslak kil tepeleri (`RGB 88, 60, 42`); `StruckFlat` = çerçeveyle hemzemin sıyrılmış 4 yaş tuğla yüzeyi.<br>3) Demold aşamasında `4× GreenBrick` (`moisture = 0.22f`) doğrudan `CarryCore`'a (`2-El`) teslim edilir (`0` ışınlanma).<br>4) `[K]` (`L4796-4807`): `TimberPlank` silinir; kalıbın kendisi (`InventoryItemKind.BrickMold4` / ilgili `MoldKind`) sağlam olarak geri verilir; içinde basılı kil varsa ham kil de düşer (`#12`). |
| **`BrickDryingRack`** | `L5188-5195` eldeki `GreenBrickStack`'i okumayıp çantadan `ClayLump` tüketiyor; `L4703` 3B raf tuğlası çizmiyor; `L4815` `[K]` sıfır iade. | 1) `[E]` önce oyuncunun `CarryCore` durumuna bakar: elde `GreenBrickStack` varsa eldeki gerçek tuğlaları (gerçek `Moisture01` değeriyle) rafa dizer; eller boşsa raftaki kuru (`<= %8` nem) tuğlaları `2-El` `BrickStack`/`AdobeBrick` olarak alır.<br>2) `RebuildDryingRackBricksMesh(rackIdx)` 4 raf katında `16..32` ayrı `0.225×0.075×0.110 m` 3B tuğla üretir; her tuğlanın UV-Free `Color32` rengi `tDry = InverseLerp(0.22f, 0.05f, slot.Moisture01)` ile `Color32.Lerp(RGB(88,60,42), RGB(176,146,112), tDry)` hesaplanır (yalnızca `|deltaMoisture| >= 0.015f` veya sayı değişince mesh yenilenir -> `0-GC`).<br>3) Çatısız rafta yağmur yağarsa yaş tuğlalar (`Moisture01 > 0.10f`) eriyerek kile (`ClayLump`) dönüşür ve HUD/log uyarısı verir.<br>4) `[K]` boş rafı sağlam `BrickDryingRack` olarak geri verir; içinde tuğla varsa önce tuğlaların alınmasını ister (`"Raf dolu — once [E] ile tuglalari alin"`). |
| **`ClampKiln`** | `L5203-5239` sadece yakma ve boşaltma var; kuru tuğla yükleme, yakıt, çamur sıvama, ıslak uyarı/patlama ve sıcaklık `[K]` koruması yok. | 1) Yeni kurulan `ClampKiln` boş (`0/16`) başlar; açık kemerli ateş ağzı, ızgara ve baca görünür.<br>2) `[E]` durum makinesi: (a) Elde tuğla (`BrickStack`/`GreenBrickStack`) varsa `TryLoadBricksIntoClampKiln` çalışır (ıslaksa 1. `[E]` kırmızı HUD uyarısı, 2. `[E]` onaylı ıslak yükleme); (b) Elde yakacak odun/kömür varsa `TryAddFuelToClampKiln`; (c) Yeterli tuğla + yakıt varsa ve `!MudSealed` ise kil/çamur harcıyla `TryMudSealClampKiln` (dış kabuk 3B çamur sıva dokusuna geçer, kemer ağzı ve baca açık kalır); (d) `MudSealed` ise `TryIgniteKiln` (`950°C` kor/alev + duman; ıslak tuğla `>120°C`'de patlama sesi + buhar + `%75` moloz); (e) Soğuyunca (`<80°C`) dıştan içe `FiredBrick` (`2-El`) + `WoodAsh` boşaltılır.<br>3) `>80°C` sıcak fırında `[E]`/`[K]` denemesi `8 HP` yanık hasarı + `"Firin cok sicak (>80°C)!"` uyarısı verir; soğuk boş fırın `[K]` ile sökülür. |

#### C. `[B]` Tarif Kitabı U4 Rehber Kartları & `[F2]` Genel Test Menüsü Senkronu (Kural 7)

1. **`[B]` Tarif Kitabı (`Assets/_Stratocraft/Inventory/Systems/SurvivalRecipeBookCatalog.cs` + `Stage1SurvivalRecipeBookUi.cs`):**
   - `SurvivalRecipeBookTab.SmithingCookingAndCrystal` (veya `MaterialsAndResources`) altına **"Toprak, Tuğla ve Seramik Hattı (U4)"** başlığıyla `4` yeni `SurvivalRecipeBookEntry` eklenir:
     - `u4_brick_mold`: `4'lü Ahşap Tuğla Kalıbı (BrickMold)` — malzemeler, kurulum, `Kum -> Kil -> Sıyır -> 2-Ele 4x Yaş Tuğla` + `[K]` sağlam geri alma.
     - `u4_drying_rack`: `Kurutma Rafı (BrickDryingRack)` — gölge/çatı gereksinimi, `%22 Koyu Kahve -> %5 Açık Krem` renk göstergesi ve yağmurda erime uyarısı.
     - `u4_clamp_kiln`: `Sahra Tuğla Fırını (ClampKiln)` — `Boş Kurulum -> Kuru Tuğla Dizimi (<=%8) -> Yakıt -> Çamur Sıva -> 950°C Pişirim -> Soğuma (<80°C) -> Pişmiş Tuğla + Kül` ve ıslak tuğla buhar patlaması uyarısı.
     - `u4_concrete_pour`: `Sıvı Beton Dökümü (Bingham Slurry)` — `1-El` dolu kova + `[RMB]` kalıp dolumu + `IronTampingRod` şişleme + açık zemin birikintisi.
2. **`[F2]` Genel Test Menüsü (`Assets/_Stratocraft/Character/F2GeneralTestMenuCatalog.cs` + `Stage1InteractivePlayController.ExecuteGeneralTestScenario`):**
   - Kural 7 gereği 3 yeni hızlı canlı test senaryosu eklenir:
     - `Tool_SingleCrosshairPrecisionCourse = 513` (Kalıp, raf, fırın, palet, kapı ve `3` yerdeki eşyayı `0.6 m` aralıklarla yan yana dizip `AK-01..07, 18` doğrulama parkuru).
     - `U4_EmptyKilnFullCycleAndWetSpalling = 207` (Biri boş kurulumdan tam kuru döngü, diğeri `%22` ıslak tuğla buhar patlaması doğrulaması için ikiz U4 parkuru).
     - `R6_LiquidConcreteFormworkAndGroundSpill = 409` (Kurulu kolon/döşeme kalıbı + donatı + `IronTampingRod` + dolu `1-El` beton kovaları + açık zemin döküm alanı).

---

### 2.4. Dalga 4 — Eski Katı Küp Hayaletinin Silinmesi, Akışkan Sıvı Beton ve 5-Ekol Statik Denge (`DEC-03, DEC-04, DEC-05`)

**Kapsam:** `IP-4`, `IP-5` · **Sorunlar:** `#8, #14, #15, #16, #24` · **Kabul Kriterleri:** `AK-08, AK-14, AK-15, AK-16, AK-24`

#### A. Eski Yeşil Katı Küp Hayaletinin ve Çakışan Hotbar Beton Yollarının Kesin Silinmesi (`#24`)

1. **[Stage1TimberPlacementPreviewController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1TimberPlacementPreviewController.cs):**
   - `L52-55`: `TimberBuildPreviewKind.FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket` enum değerleri **SİLİNİR**.
   - `L1954-1957`: Hotbar beton kovasından otomatik katı küp hayaleti açan `switch` kolları **SİLİNİR**.
   - `L2189, L3141-3147, L3390-3395, L3598-3601`: `StepFreeWorldSchoolPiecePreview` içindeki `(0.42, 0.22, 0.42)` / `(0.45, 0.09, 0.45)` yeşil katı küp geometrisi ve `"Taze Beton Dökümü"` yerleştirme etiketi **SİLİNİR**.
   - **Yerine Ne Gelir?** Oyuncu `1-El` dolu beton kovası (`CarryKind.SingleBucket` / `DualBuckets`) tutarken yalnızca hafif bir **sıvı döküm hedef göstergesi** çizilir: `+` kurulu kalıba değiyorsa kalıp içi dolum seviyesi çerçevesi; açık zemine değiyorsa zeminde ince dairesel döküm nişan halkası (asla katı küp yok!).
2. **[Stage1InteractivePlayController.cs](file:///d:/oyun/Assets/_Stratocraft/Character/Stage1InteractivePlayController.cs):**
   - `L18183, L18280-18294` (`CourseAssistKind.ConcreteBatchPour`), `L19515` (`[V]` radyal çark hotbar beton dalı), `L19893-19896` (`DragBuildToolMode.ConcretePour`) ve `L16552-16601` (hotbar bazlı `TryPlaceFreeWorldConstructionMaterialRightClick` beton dalı) **SİLİNİR**.

#### B. `HandleRigidTimberConcreteBlowoutOrSpill` `[RMB]` Yutucu Hatasının Düzeltilmesi ve Tek Kanonik Sıvı Akışı (`#15`)

`DOK2 §2.5`'te keşfedilen kritik hata (`L15693-15759` satırlarının `_concreteSlurrySystem.InjectPour(...)` çağırmadan `return true` ile tıklamayı yutması) tamamen temizlenip **tek bir kanonik `TryHandlePhysicalBucketConcretePourRightClick`** fonksiyonunda birleştirilir:

```csharp
// Stage1InteractivePlayController.cs — Tek Kanonik [RMB] Sıvı Beton Döküm Akışı (DEC-03)
private bool TryHandlePhysicalBucketConcretePourRightClick()
{
    if (!_holsterController.TryGetActiveFilledConcreteBucket(out ConcreteMixKind mixKind, out float bucketLiters))
        return false;

    CrosshairHit hit = _crosshairRaycaster.CurrentHit;
    if (!hit.HasAnySurface || hit.DistanceM > 3.25f)
        return false;

    const float pourStepLiters = 12.0f; // 1 tam kova = ~12-24 L
    float pourLiters = Mathf.Min(bucketLiters, pourStepLiters);

    // 1) Kurulu Kalıp / Donatı İçine Döküm (isConfinedInFormwork = true)
    if (hit.Kind == CrosshairTargetKind.RigidTimberOrMasonryPiece &&
        _rigidTimberBridge.TryResolveConfinedFormworkBounds(hit.EntityId, out Vector3 formCenter, out float formHalfX, out float formHalfZ))
    {
        int puddleIdx = _concreteSlurrySystem.InjectPour(
            ToSysVec3(formCenter),
            mixKind,
            pourLiters,
            isConfinedInFormwork: true,
            formHalfX: formHalfX,
            formHalfZ: formHalfZ,
            terrainHeightSampler: SampleWorldTerrainY);

        if (puddleIdx >= 0)
        {
            _concreteSlurryVisualCtrl.SyncFromSystem(_concreteSlurrySystem, 1 << puddleIdx, SharedVoxelMaterial);
            _concreteSlurryVisualCtrl.TriggerPourStream(GetRightHandBucketSpoutWorldPos(), hit.HitPoint, mixKind, 0.58f, SharedVoxelMaterial);
            _rigidTimberBridge.SyncFormworkFillFromSlurry(hit.EntityId, _concreteSlurrySystem, puddleIdx);
            _holsterController.ConsumeConcreteFromCarriedBucket(pourLiters); // Boşalınca elde EmptyBucket kalır!
            return true;
        }
    }

    // 2) Kalıpsız Açık Zemin / Araziye Döküm (isConfinedInFormwork = false -> Bingham Ground Spill Puddle!)
    if (hit.Kind == CrosshairTargetKind.WorldTerrainOrSolid && hit.HitNormal.y >= 0.45f)
    {
        int puddleIdx = _concreteSlurrySystem.InjectPour(
            ToSysVec3(hit.HitPoint),
            mixKind,
            pourLiters,
            isConfinedInFormwork: false,
            formHalfX: 0f,
            formHalfZ: 0f,
            terrainHeightSampler: SampleWorldTerrainY);

        if (puddleIdx >= 0)
        {
            _concreteSlurryVisualCtrl.SyncFromSystem(_concreteSlurrySystem, 1 << puddleIdx, SharedVoxelMaterial);
            _concreteSlurryVisualCtrl.TriggerPourStream(GetRightHandBucketSpoutWorldPos(), hit.HitPoint, mixKind, 0.58f, SharedVoxelMaterial);
            _holsterController.ConsumeConcreteFromCarriedBucket(pourLiters);
            return true;
        }
    }

    return false;
}
```

- **Şişleme (`IronTampingRod` — `ASTM C143/C31`):** Oyuncu elinde `IronTampingRod` tutarken kalıp içindeki taze betona (`CurrentHit`) `[LMB]`/`[RMB]` vurduğunda `_concreteSlurrySystem.ApplyCompactionImpulse(ToSysVec3(hit.HitPoint), CompactionToolKind.IronTampingRod, out float newAvgAirVoid01)` çağrılır; hava boşluğu (`AirVoid01`) azalır, görsel kabarcık efekti çıkar ve nihai dayanım çarpanı `%100`'e yükselir.
- **Kürlenme & Erken Kalıp Sökümü (`ACI 347`):**
  - `Stage1RigidTimberBridge.cs:11206-11213` içindeki `isCreative == true` anında katılaştırma baypası **SİLİNİR**; hem Survival hem `[F4]`'te taze beton gerçek kürlenme (`Cure01: 0 -> 1`, `StratocraftUberShader` `TEXCOORD6.x = MortarWetness01` parlak koyu gri -> mat açık gri) sürecini takip eder (`[F2]` Zaman Ölçeği `10x/60x` ile hızlandırılabilir).
  - Kürlenme tamamlanmadan (`AverageCure01 < 0.75f`) kalıp tahtası `[K]` ile erken sökülürse `_concreteSlurrySystem.TriggerFormworkReleaseOrBlowout(puddleIdx, isBlowout: true)` tetiklenerek taze beton yanlardan yayvan birikinti olarak taşar (`DOK3 §5.1`).
  - Açık zeminde sertleşmiş atık beton birikintisi (`IsFullyCured == 1 && IsConfinedFormwork == 0`) `[K]` veya kazmayla kırıldığında `ConcreteRubble` (beton molozu) vererek sahadan temizlenir.

#### C. Betonarme `[F2]` Canlı İnşa (`0 -> 10`), `[K]` Sadakati ve 5-Ekol Statik Denge (`#8, #14, #16`)

1. **Betonarme `[F2]` Canlı İnşa Görselleştirmesi (`#14`):** `Stage1InteractivePlayController` içindeki `_liveBuildEmits` alttan-üste yapısal sıralaması (`Temel -> Donatı/Kalıp -> Kolon -> Kiriş/Döşeme -> Duvar -> Çatı`) ve `StaticAnchored` kilidi korunur; ek olarak her `ConcreteElement` kolon/döşeme emit adımında `ViscousConcreteSlurryVisualController.TriggerPourStream` + yükselen sıvı dolum animasyonu + kürlenme renk geçişi oynatılır (`nonAnchored == 0`).
2. **`[K]` Gerçek Malzeme Sadakati Regresyon Kilidi (`#8`, `DEC-04`):** `Stage1RigidTimberBridge.cs:4527-4575` (`TryRetrieveAimedTimberPiece`) artık `SingleCrosshairRaycaster.CurrentHit` üzerinden çağrılır; `MasonryBlock` (`FiredBrick`/`AdobeBrick`/`AshlarBlock`), `ConcreteElement` (`ConcreteRubble`), `SteelHBeam/Deck` (çelik profil) ve ahşap (kereste) iadeleri `0` kütük kaçırmasıyla doğrulanır.
3. **5-Ekol `ReevaluateStaticEquilibrium` Kilidi (`#16`):** Ahşap Kütük, Kâgir Tuğla, Kesme Taş, Betonarme ve Çelik İskelet yapılarının tamamında inşa bitiminde `ReevaluateStaticEquilibrium` koşturulup `detachedCount == 0 && nonAnchored == 0` olduğu otomatik PlayMode testiyle kilitlenir.

---

## 3. Performans, Bellek, Dondurulmuş Dosyalar ve `verify-delivery.ps1` Kontrol Listesi

Her dalga sonunda ve final teslimatından önce aşağıdaki **9 sabit mühendislik kapısı** eksiksiz doğrulanır:

| # | Kapı / Bütçe | Kesin Hedef | Doğrulama Yöntemi |
| :-: | :--- | :--- | :--- |
| **1** | **Steady-State GC Alloc** | **`0 B / kare`** | `SingleCrosshairRaycaster` (`Physics.RaycastNonAlloc` ön-ayrılmış `32`'lik dizi, `struct` sonuç), `BladeTrailSample[]` sabit dizi + `MarkDynamic()`, HUD prompt metni yalnızca `(Kind, EntityId, StateHash)` değiştiğinde güncellenir (`Profiler` doğrulaması). |
| **2** | **Kaplama VRAM Bütçesi** | **`< 16.0 MB`** | Tüm yeni 3B tuğla, kum/kil katmanı, çamur sıvalı fırın ve sıvı beton/birikinti yüzeyleri UV-Free `Color32` vertex color + mevcut `StratocraftUberShader` (`TEXCOORD6.x = MortarWetness01`) ile üretilir (`+0.0 MB` yeni doku). |
| **3** | **Oyun RAM Bütçesi** | **`< 2.500 MB`** | `ViscousConcreteSlurrySystem` sabit `16 × 256 = 4096` hücre havuzu (`~82 KB`); yeni çalışma zamanı tahsisi yok. |
| **4** | **6 Dondurulmuş Sıvı Dosyası (`DEC-05`)** | **`0 diff`** | `Assets/_Stratocraft/Physics/Data/FluidCell16.cs`, `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`, `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`, `Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs`, `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs`, `Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader` dosyalarında sıfır değişiklik. |
| **5** | **Derleme Kapısı** | **`0 Error / 0 Warning`** | Unity 6 (`6000.6.7f1`) batch derleme + `dotnet test Tests/StandaloneCoreTests/Stratocraft.StandaloneCoreTests.csproj -c Release -p:TreatWarningsAsErrors=true`. |
| **6** | **Eski Kod Çakışma Taraması** | **`0` aktif eski yol** | `Tools/DevGuards/scan-legacy-conflicts.ps1` sorguları: `FindNearestFixture`, `FindNearestStationIndex`, `TryFindNearestSitePile`, `TryDismantleNearestIdleCart`, `FreshConcreteBucket`, `CreativeFallbackPocketStack`. |
| **7** | **`verify-delivery.ps1` Kapısı** | **`EXIT = 0`** | `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1`: `6` dondurulmuş sıvı dosyası `0 diff` *(Dalga 1 başlangıcında `verify-delivery.ps1:17-18` içindeki 2 yolun da diskteki gerçek `Physics/Data/ChunkFluidActivityMask.cs` ve `Voxel/Jobs/FluidSurfaceSkirtMesher.cs` ile eşlenmesi gerekir)*, `Assets/Screenshots` yok, hardcoded yol yok, `Camera.main` yok, `[Ignore]`/`Assert.Pass`/`Assert.IsTrue(true)`/`// nolint` yok. |
| **8** | **Ekran Görüntüsü Hijyeni** | **`Assets/` dışı kayıt** | Tüm QA ekran görüntüleri yalnızca `Temp/PlaytestScreenshots/` (veya artifact klasörü) altına kaydedilir; `Assets/Screenshots` asla oluşturulmaz. |
| **9** | **İki PC Taşınabilirliği & ASCII `.ps1`** | **`0` sabit yol** | Hiçbir `.cs` veya `.ps1` dosyasında sabit sürücü/kullanıcı yolu bulunmaz; tüm `.ps1` betikleri saf ASCII ile yazılır. |

---

## 4. Tam Doğrulama Matrisi (`T01..T25` -> `AK-01..AK-25`) ve Bağımsız Denetmen Kapısı

Her test maddesi `DOK1 §6`'daki `AK-01..AK-25` kabul kriterleriyle ve `#1..#25` sorun listesiyle birebir eşlenir.

| Test ID | `AK` & Sorun | Dalga | Katman (`.NET 10` / Unity 6 PlayMode) | Gerçek Girdi & Otomatik/Canlı Doğrulama Adımı | Ekran Görüntüsü Kanıtı (`Temp/PlaytestScreenshots/`) |
| :---: | :---: | :---: | :--- | :--- | :--- |
| **`T01`** | `AK-01` (`#1`) | `D1` | Unity PlayMode + `.NET` OBB testi | `BrickMold`, `BrickDryingRack`, `ClampKiln`'e `0.8m` mesafede `+`'yı kenardan `5 cm` dışarı kaydır -> `[E]`/`[K]` = `0`, HUD boş; `+` üstündeyken `[E]` çalışır. | `T01_u4_miss_vs_hit.png` |
| **`T02`** | `AK-02` (`#2`) | `D1` | Unity PlayMode | Kapı/mobilyanın `0.7m` önünde `20°` yana ve arkaya bakarak `[E]`/`[K]` -> kapı açısı `0°` değişir; `+` kanattayken açılır. | `T02_door_strict_ray.png` |
| **`T03`** | `AK-03` (`#3`) | `D1` | Unity PlayMode | `0.35m` aralıklı `3` yerdeki eşyanın ortasındaki boş toprağa bakarak `[E]` -> `0` alım; her eşyaya tek tek `+` tutup `[E]` -> `%100` doğru eşya. | `T03_dropped_items_gap.png` |
| **`T04`** | `AK-04` (`#4`) | `D1` | Unity PlayMode | `ConcreteMixingTrough` ve `SteelRebarBench`'e sırtı dönükken HUD = kapalı, `[E]` = `0`; `+` istasyondayken açılır. | `T04_station_away_vs_aim.png` |
| **`T05`** | `AK-05` (`#5`) | `D1` | Unity PlayMode | Vinç/iskele/merdiven dibinde boşluğa bakarak `[E]` -> `0`; gövdeye `+` değince etkileşim başlar. | — |
| **`T06`** | `AK-06` (`#6`) | `D1` | Unity PlayMode | Palet (`SitePile`) yanında yana bakarken `[E]`/`[RMB]`/`[K]` -> `0`; `+` palet OBB'sindeyken alır/istifler. | `T06_pallet_ray_only.png` |
| **`T07`** | `AK-07` (`#7`) | `D1` | Unity PlayMode | Arkada yapı elemanı, el arabası (`Cart`), branda, mangal, mobilya varken gökyüzüne bakıp `[K]` -> `dismantledCount == 0`. | — |
| **`T08`** | `AK-08` (`#8`) | `D4` | Unity PlayMode | Pişmiş tuğla, kesme taş, kürlenmiş beton, çelik kiriş, ahşap kirişe `+` ile `[K]` -> her biri kendi gerçek malzemesini iade eder (`0` sahte kütük). | `T08_dismantle_fidelity.png` |
| **`T09`** | `AK-09` (`#9`) | `D2` | Unity PlayMode | Survival ve `[F4]` modunda yerdeki tekil gevşek tuğlaya `+` ile `[E]` -> doğrudan `2-El` fiziksel taşıma, hotbar artışı `0`. | `T09_loose_brick_pickup.png` |
| **`T10`** | `AK-10` (`#10`) | `D2` | `.NET 10` (`StandaloneCoreTests`) + PlayMode | `GetPocketMaxStack` / `CanStackWith` / `[F2]` kiti / kalıp-raf-fırın-tekne çıktısı sonrası hotbar+çantada ağır malzeme sayısı `== 0`. | `T10_zero_hotbar_heavy.png` |
| **`T11`** | `AK-11` (`#11`) | `D3` | `.NET 10` (`SurvivalRecipeBookCatalogTests`) + PlayMode | `[B]` açılıp U4 sekmesi okunur: `BrickMold`, `BrickDryingRack`, `ClampKiln`, `ConcretePour` Türkçe rehber kartları + istasyon HUD adımları tam. | `T11_recipe_book_u4.png` |
| **`T12`** | `AK-12` (`#12`) | `D3` | Unity PlayMode | Boş `BrickMold` ve boş `BrickDryingRack`'a `+` ile `[K]` -> `TimberPlank`'a kırılmaz, sağlam kalıp/raf geri döner ve yeni noktaya tekrar kurulur. | `T12_mold_redeploy.png` |
| **`T13`** | `AK-13` (`#13`) | `D3` | `.NET 10` (`BrickAndCeramicProcessTests`) + PlayMode | Kalıpta kum->kil->sıyırma 3B katmanları -> `2-Ele` `4x` yaş tuğla -> rafa dizim -> `%22` koyu kahveden `%5` açık kreme 3B renk geçişi + yağmurda erime. | `T13_mold_and_rack_colors.png` |
| **`T14`** | `AK-14` (`#14`) | `D4` | Unity PlayMode | `[F2]` Betonarme canlı inşa (`0 -> 10`) çalıştırılır: alttan-üste sıra + kolon/döşeme sıvı akışı + kürlenme, `nonAnchored == 0`, uçan parça `== 0`. | `T14_betonarme_live_build.png` |
| **`T15`** | `AK-15` (`#15`) | `D4` | `.NET 10` (`ViscousConcreteSlurryTests`) + PlayMode | `1-El` dolu kova `[RMB]` ile kalıba yükselen sıvı döker -> `IronTampingRod` şişler -> kürlenince katılaşır; açık toprağa `[RMB]` Bingham birikintisi yayar; boş kova elde kalır. | `T15_slurry_formwork_and_puddle.png` |
| **`T16`** | `AK-16` (`#16`) | `D4` | Unity PlayMode | 5 yapı ekolünün (`Ahşap`, `Tuğla`, `Taş`, `Betonarme`, `Çelik`) tamamında inşa bitimi `ReevaluateStaticEquilibrium` -> `detached == 0`. | `T16_five_schools_equilibrium.png` |
| **`T17`** | `AK-17` (`#17`) | `D2` | Unity PlayMode | `[F4]` aç/kapa: `[YARATICI MOD — F4]` HUD rozeti net görünür/kapanır; fiziksel taşıma ve istasyon kuralları değişmez. | `T17_creative_hud_badge.png` |
| **`T18`** | `AK-18` (`#18`) | `D1` | Unity PlayMode | Kalabalık (`0.6m` aralıklı) şantiye parkurunda `360°` tarama: her karede `<= 1` HUD prompt ve `[E]`/`[K]` hedefi HUD metniyle `%100` özdeş. | `T18_hud_action_sync.png` |
| **`T19`** | `AK-19` (`#19`) | `D1` | Unity PlayMode | Katana `10` kez savrulup durdurulur ve kına sokulur: `<= 0.25 sn` sonra `_trailMesh.vertexCount == 0 && triangles.Length == 0`. | `T19_katana_zero_ghost_trail.png` |
| **`T20`** | `AK-20` (`#20`) | `D2` | `.NET 10` (`PhysicalItemArchetypeTests`) + PlayMode | `GreenBrick`, `AdobeBrick`, `FiredBrick`, `RoofTile`, `AshlarBlock`, `FreshConcreteBucket` `[G]` ile yere bırakılır: gerçek 3B mesh & renk (`0` adet `0.46m Stone` küp). | `T20_ground_3d_meshes.png` |
| **`T21`** | `AK-21` (`#21`) | `D2` | Unity PlayMode | `2-El` `4x` tuğla ve `1-El` dolu kova taşırken 1P ekran görüntüsü + viewport bounds testi: merkezi `%40×%40` `+` penceresinde `0` örtüşme. | `T21_1p_carry_framing.png` |
| **`T22`** | `AK-22` (`#22`) | `D2`, `D3` | Unity PlayMode | `[F4]` açıkken katalogdan `FiredBrick`/`FreshConcreteBucket` seç -> doğrudan ele doğar (`0` hotbar); boş `BrickMold` `[E]` -> `"1x Kum gerekli"` (bedava tuğla yok). | `T22_creative_direct_to_hands.png` |
| **`T23`** | `AK-23` (`#23`) | `D3` | `.NET 10` (`BrickAndCeramicProcessTests`) + PlayMode | Boş `ClampKiln`: (a) `%5` kuru tuğla `[E]` -> yakıt -> çamur sıva -> `950°C` -> `>80°C` `8 HP` yanık -> `<80°C` `FiredBrick + WoodAsh`; (b) `%22` ıslak tuğla -> kırmızı uyarı -> ısrarla ateşlenince `>120°C` `>= %75` moloz patlaması. | `T23_clamp_kiln_seal_and_spall.png` |
| **`T24`** | `AK-24` (`#24`) | `D4` | `scan-legacy-conflicts.ps1` + PlayMode | `TimberBuildPreviewKind.FreshConcreteBucket` kodda `0` eşleşme; canlı sahnede kova eldeyken yeşil katı küp hayaleti `== 0`, `[RMB]` doğrudan `InjectPour`'a gider. | `T24_no_concrete_cube_ghost.png` |
| **`T25`** | `AK-25` (`#25`) | `D1` | `scan-legacy-conflicts.ps1` + PlayMode | Tüm oyuncu etkileşim ve HUD yollarında `FindNearest*` / koni `dot >= 0.8` seçici sayısı `== 0`; tüm hedefler `SingleCrosshairRaycaster.CurrentHit` üzerinden geçer. | — |

### 4.1. Her Dalga İçin Zorunlu Bağımsız Denetmen Alt-Ajan (`stratocraft-adversarial-qa`) Protokolü

1. **Taze Bağlam & Rol Ayrımı:** Dalga kodunu yazan ajan asla kendi dalgasını `PASS` işaretleyemez. Her dalga (`D1`, `D2`, `D3`, `D4`) sonunda kodu yazmamış taze bağlamlı bir **Bağımsız Denetmen Alt-Ajan** çağrılır.
2. **Denetmenin Zorunlu Kontrol Listesi:**
   - `git diff` üzerinde eski çöp yolun gerçekten silindiğini (yorum satırına alınmadığını) ve `DEC-01..DEC-05`'in ihlal edilmediğini kanıtla.
   - `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/scan-legacy-conflicts.ps1 -Query "<dalga sembolu>"` çıktısını raporla.
   - İlgili `.NET 10` (`StandaloneCoreTests`) birim testlerini ve Unity 6 PlayMode gerçek-girdi (`[E]`, `[RMB]`, `[K]`, `[G]`, `[F4]`, `[B]`, `[F2]`) senaryolarını çalıştır.
   - İlgili `Temp/PlaytestScreenshots/T*.png` ekran görüntülerini `read_file` ile görsel olarak incele (ekran ortası `+` açıklığı, `0.46 m` gri küp olmaması, yeşil kılıç izi olmaması, yeşil beton küpü olmaması, ıslak->kuru tuğla renk geçişi).
   - `powershell -NoProfile -ExecutionPolicy Bypass -File Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`) çalıştır.
   - Raporunda zorunlu olarak **"Doğrulayamadığım Noktalar"** bölümünü açıkça yaz; tek bir `FAIL` varsa dalga reddedilip geliştirici ajana geri gönderilir.
3. **Final Kapanış & Devir:** Dalga 4 Bağımsız Denetmen onayından sonra `DURUM_VE_DEVIR.md` güncellenir, `scripts/quality-gate.ps1` ve `Tools/DevGuards/verify-delivery.ps1` (`EXIT=0`) ile paket teslim edilir.
