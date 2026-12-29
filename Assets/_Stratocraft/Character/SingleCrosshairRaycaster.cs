#nullable enable
using System;
using System.Runtime.CompilerServices;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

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
    /// DEC-01 saf C# 0-GC Ray-OBB slab kesisim matematigi (hem .NET 10 testleri hem Unity).
    /// </summary>
    public static class SingleCrosshairObbMath
    {
        public const float MinHitDistanceM = 0.02f;

        /// <summary>
        /// Yerel uzay Kay-Kajiya / Smits 3B Ray-OBB slab kesisimi (0-GC, saf matematik).
        /// </summary>
        public static bool TryIntersectRayObb(
            SysVec3 rayOrigin,
            SysVec3 rayDir,
            SysVec3 centerWorld,
            SysQuat rotationWorld,
            SysVec3 halfExtents,
            float maxDistanceM,
            out float tEnter,
            out SysVec3 normalWorld)
        {
            tEnter = 0f;
            normalWorld = SysVec3.UnitY;

            if (maxDistanceM <= MinHitDistanceM)
                return false;

            float dirLenSq = rayDir.LengthSquared();
            if (dirLenSq < 1e-8f)
                return false;
            if (MathF.Abs(dirLenSq - 1f) > 1e-4f)
                rayDir /= MathF.Sqrt(dirLenSq);

            SysQuat invRot = SysQuat.Inverse(SysQuat.Normalize(rotationWorld));
            SysVec3 o = SysVec3.Transform(rayOrigin - centerWorld, invRot);
            SysVec3 d = SysVec3.Transform(rayDir, invRot);

            float tMin = 0f;
            float tMax = maxDistanceM;
            int hitAxis = -1;
            float hitSign = 1f;

            if (!TestSlab(o.X, d.X, halfExtents.X, 0, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.Y, d.Y, halfExtents.Y, 1, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!TestSlab(o.Z, d.Z, halfExtents.Z, 2, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;

            if (tMax < MinHitDistanceM)
                return false;

            float hitT = tMin >= MinHitDistanceM ? tMin : tMax;
            if (hitT < MinHitDistanceM || hitT > maxDistanceM)
                return false;

            tEnter = hitT;
            SysVec3 localNormal = hitAxis == 0 ? new SysVec3(hitSign, 0f, 0f)
                                : hitAxis == 1 ? new SysVec3(0f, hitSign, 0f)
                                : hitAxis == 2 ? new SysVec3(0f, 0f, hitSign)
                                : -d;
            normalWorld = SysVec3.Normalize(SysVec3.Transform(localNormal, rotationWorld));
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool TestSlab(
            float originAxis,
            float dirAxis,
            float halfExtent,
            int axisIndex,
            ref float tMin,
            ref float tMax,
            ref int hitAxis,
            ref float hitSign)
        {
            if (MathF.Abs(dirAxis) < 1e-6f)
                return originAxis >= -halfExtent && originAxis <= halfExtent;

            float invD = 1f / dirAxis;
            float t1 = (-halfExtent - originAxis) * invD;
            float t2 = (halfExtent - originAxis) * invD;
            float sign = -1f;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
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

#if UNITY_5_3_OR_NEWER
    /// <summary>
    /// Her karede 0-GC olarak uretilen tekil merkezi '+' vurus sonucu.
    /// HUD ipucu ile [E]/[K]/[RMB] eylemleri yalnizca bu struct'i tuketir (DEC-01).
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

        public bool HasTarget =>
            Kind != CrosshairTargetKind.None &&
            Kind != CrosshairTargetKind.WorldTerrainOrSolid &&
            !IsOccluded;

        public bool HasAnySurface =>
            Kind != CrosshairTargetKind.None && !IsOccluded;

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
        private const float OcclusionToleranceM = 0.015f;

        // Sabit on-ayrilmis tampon -> Physics.RaycastNonAlloc 0-GC
        private readonly RaycastHit[] _physicsHitBuffer = new RaycastHit[PhysicsHitBufferCapacity];

        // Katman maskeleri: WorldOcclusion | Interactable; Player & FirstPersonCarryProxy dislanir!
        public int WorldOcclusionMask { get; set; } = ~0;
        public int InteractableMask { get; set; } = ~0;
        public int ExcludedSelfAndCarryMask { get; set; }

        public Ray CurrentRay { get; private set; }
        public float CurrentOcclusionDistanceM { get; private set; } = DefaultMaxReachM;
        public CrosshairHit CurrentHit { get; private set; } = CrosshairHit.Empty;
        public int LastComputedFrame { get; private set; } = -1;

        /// <summary>
        /// DEC-01: O anki karede fiziksel duvar/arazi tarafindan kilitlenen en yakin okluzyon mesafesi (0-GC, statik erisim).
        /// </summary>
        public static float LatestOcclusionDistanceM { get; private set; } = float.MaxValue;
        public static int LatestOcclusionFrame { get; private set; } = -1;

        /// <summary>
        /// Alt kontrolculerin kendi 3B OBB/AABB raycast mesafesini ayni karedeki duvar/arazi okluzyonuyla sinirlar (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ClampToCurrentOcclusion(float maxReachM, float toleranceM = 0.08f)
        {
            if (LatestOcclusionFrame == Time.frameCount && LatestOcclusionDistanceM < maxReachM)
                return Mathf.Min(maxReachM, LatestOcclusionDistanceM + toleranceM);
            return maxReachM;
        }

        /// <summary>
        /// Verilen kameranin kesin merkezi (Viewport 0.5, 0.5) isinini dondurur (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Ray CreateCentralCrosshairRay(UnityEngine.Camera playerCam)
        {
            return playerCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        }

        /// <summary>
        /// Her Update() basinda (HUD ve tus islemlerinden ONCE) tam bir kez cagrilir.
        /// 1) ViewportPointToRay(0.5, 0.5, 0) ile merkezi isini uretir.
        /// 2) Physics.RaycastNonAlloc (QueryTriggerInteraction.Ignore) ile duvar/arazi okluzyon mesafesini (tOcclusion) kilitler.
        /// 3) Tum veri-odakli kontrolculerin siki 3B OBB adaylarini [0..min(MaxReachM, tOcclusion)] araliginda yaristirir.
        /// </summary>
        public void BeginFrameRaycast(UnityEngine.Camera? playerCam, float maxReachM = DefaultMaxReachM)
        {
            LastComputedFrame = Time.frameCount;
            LatestOcclusionFrame = LastComputedFrame;
            LatestOcclusionDistanceM = maxReachM;
            CurrentHit = CrosshairHit.Empty;
            CurrentOcclusionDistanceM = maxReachM;

            if (playerCam == null)
                return;

            Ray ray = CreateCentralCrosshairRay(playerCam);
            CurrentRay = ray;

            int combinedMask = (WorldOcclusionMask | InteractableMask) & ~ExcludedSelfAndCarryMask;
            int hitCount = UnityEngine.Physics.RaycastNonAlloc(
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
                if (d >= SingleCrosshairObbMath.MinHitDistanceM && d < closestT)
                {
                    closestT = d;
                    closestIdx = i;
                }
            }

            if (closestIdx >= 0)
            {
                RaycastHit h = _physicsHitBuffer[closestIdx];
                CurrentOcclusionDistanceM = h.distance;
                LatestOcclusionDistanceM = h.distance;
                CurrentHit = new CrosshairHit(
                    CrosshairTargetKind.WorldTerrainOrSolid,
                    h.colliderEntityId.GetHashCode(),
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
            float currentLimit = CurrentHit.HasAnySurface
                ? Mathf.Min(CurrentHit.DistanceM, CurrentOcclusionDistanceM + OcclusionToleranceM)
                : CurrentOcclusionDistanceM + OcclusionToleranceM;
            float upperT = Mathf.Min(candidate.MaxReachM, currentLimit);
            if (upperT <= SingleCrosshairObbMath.MinHitDistanceM)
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
                if (tEnter <= CurrentOcclusionDistanceM + OcclusionToleranceM && tEnter < CurrentHit.DistanceM)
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
                    if (candidate.Kind == CrosshairTargetKind.InteriorFixtureOrDoor)
                    {
                        CurrentOcclusionDistanceM = Mathf.Min(CurrentOcclusionDistanceM, tEnter);
                        LatestOcclusionDistanceM = Mathf.Min(LatestOcclusionDistanceM, tEnter);
                    }
                }
            }
        }

        /// <summary>
        /// Bir Transform'un yerel AABB sinirini InverseTransformPoint/Direction + slab testiyle yaristirir (0-GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SubmitTransformLocalAabbCandidate(
            CrosshairTargetKind kind,
            int entityId,
            int secondaryIndex,
            Transform? targetTransform,
            Vector3 localCenter,
            Vector3 localHalfExtents,
            float maxReachM)
        {
            if (targetTransform == null)
                return;

            float currentLimit = CurrentHit.HasAnySurface
                ? Mathf.Min(CurrentHit.DistanceM, CurrentOcclusionDistanceM + OcclusionToleranceM)
                : CurrentOcclusionDistanceM + OcclusionToleranceM;
            float upperT = Mathf.Min(maxReachM, currentLimit);
            if (upperT <= SingleCrosshairObbMath.MinHitDistanceM)
                return;

            if (TryIntersectRayLocalAabb(
                CurrentRay,
                targetTransform,
                localCenter,
                localHalfExtents,
                upperT,
                out float tEnter,
                out Vector3 hitNormalWorld))
            {
                if (tEnter <= CurrentOcclusionDistanceM + OcclusionToleranceM && tEnter < CurrentHit.DistanceM)
                {
                    Vector3 hitPoint = CurrentRay.origin + CurrentRay.direction * tEnter;
                    CurrentHit = new CrosshairHit(
                        kind,
                        entityId,
                        secondaryIndex,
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
            if (distanceM < SingleCrosshairObbMath.MinHitDistanceM ||
                distanceM > maxReachM ||
                distanceM > CurrentOcclusionDistanceM + 0.02f)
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

            if (maxDistanceM <= SingleCrosshairObbMath.MinHitDistanceM)
                return false;

            Quaternion invRot = Quaternion.Inverse(rotationWorld);
            Vector3 o = invRot * (worldRay.origin - centerWorld);
            Vector3 d = invRot * worldRay.direction;

            float tMin = 0f;
            float tMax = maxDistanceM;
            int hitAxis = -1;
            float hitSign = 1f;

            if (!SingleCrosshairObbMath.TestSlab(o.x, d.x, halfExtents.x, 0, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!SingleCrosshairObbMath.TestSlab(o.y, d.y, halfExtents.y, 1, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!SingleCrosshairObbMath.TestSlab(o.z, d.z, halfExtents.z, 2, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;

            if (tMax < SingleCrosshairObbMath.MinHitDistanceM)
                return false;

            float hitT = tMin >= SingleCrosshairObbMath.MinHitDistanceM ? tMin : tMax;
            if (hitT < SingleCrosshairObbMath.MinHitDistanceM || hitT > maxDistanceM)
                return false;

            tEnter = hitT;
            Vector3 localNormal = hitAxis == 0 ? new Vector3(hitSign, 0f, 0f)
                                : hitAxis == 1 ? new Vector3(0f, hitSign, 0f)
                                : hitAxis == 2 ? new Vector3(0f, 0f, hitSign)
                                : -d;
            normalWorld = (rotationWorld * localNormal).normalized;
            return true;
        }

        /// <summary>
        /// Transform.InverseTransformPoint / InverseTransformDirection + yerel AABB slab kesisimi (0-GC).
        /// Non-uniform localScale iceren GameObject'lerde de gercek dunya mesafesini (tEnter metre) dondurur.
        /// </summary>
        public static bool TryIntersectRayLocalAabb(
            Ray worldRay,
            Transform targetTransform,
            Vector3 localCenter,
            Vector3 localHalfExtents,
            float maxDistanceM,
            out float tEnter,
            out Vector3 normalWorld)
        {
            tEnter = 0f;
            normalWorld = Vector3.up;

            if (targetTransform == null || maxDistanceM <= SingleCrosshairObbMath.MinHitDistanceM)
                return false;

            Vector3 scale = targetTransform.lossyScale;
            float sx = Mathf.Abs(scale.x) > 1e-5f ? scale.x : 1e-5f;
            float sy = Mathf.Abs(scale.y) > 1e-5f ? scale.y : 1e-5f;
            float sz = Mathf.Abs(scale.z) > 1e-5f ? scale.z : 1e-5f;

            Vector3 localOrigin = targetTransform.InverseTransformPoint(worldRay.origin) - localCenter;
            Vector3 localDirRot = targetTransform.InverseTransformDirection(worldRay.direction);
            Vector3 localDir = new Vector3(localDirRot.x / sx, localDirRot.y / sy, localDirRot.z / sz);

            float tMin = 0f;
            float tMax = maxDistanceM;
            int hitAxis = -1;
            float hitSign = 1f;

            if (!SingleCrosshairObbMath.TestSlab(localOrigin.x, localDir.x, localHalfExtents.x, 0, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!SingleCrosshairObbMath.TestSlab(localOrigin.y, localDir.y, localHalfExtents.y, 1, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;
            if (!SingleCrosshairObbMath.TestSlab(localOrigin.z, localDir.z, localHalfExtents.z, 2, ref tMin, ref tMax, ref hitAxis, ref hitSign)) return false;

            if (tMax < SingleCrosshairObbMath.MinHitDistanceM)
                return false;

            float hitT = tMin >= SingleCrosshairObbMath.MinHitDistanceM ? tMin : tMax;
            if (hitT < SingleCrosshairObbMath.MinHitDistanceM || hitT > maxDistanceM)
                return false;

            tEnter = hitT;
            Vector3 localNormal = hitAxis == 0 ? new Vector3(hitSign * Mathf.Sign(sx), 0f, 0f)
                                : hitAxis == 1 ? new Vector3(0f, hitSign * Mathf.Sign(sy), 0f)
                                : hitAxis == 2 ? new Vector3(0f, 0f, hitSign * Mathf.Sign(sz))
                                : -localDirRot;
            normalWorld = targetTransform.TransformDirection(localNormal).normalized;
            return true;
        }
    }
#endif
}
