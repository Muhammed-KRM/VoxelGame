#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    public enum InteriorFixtureKind : byte
    {
        HingedDoor = 0,
        WindowShutter = 1,
        StoneFireplaceWithChimney = 2,
        SawhorseBench = 3,
        WoodBed = 4,
        StorageChest = 5,
        TableAndBench = 6,
        WallTorchSconce = 7
    }

    /// <summary>
    /// Asama 2: Gercek Yasanabilir Ev Ici Kontrolcusu (0 yeni doku VRAM):
    /// - [E] ile 90° acilip kapanan, [Shift+E] ile icerden surgulenen menteseli ahsap kapi & pencere kepengi
    /// - Yanmaz tas altlik + tas somine + catidan 0.6m tasan baca (isinma + duman/O2)
    /// - Chinking (kil/yosun) derz yalitimi -> EnclosedRoom sicak oda aktiflesmesi
    /// - Bicki / Marangoz Sehpasi (Sawhorse): kutukten balta/keserle kalas, kapi, kepenk, yatak, sandik, masa uretimi
    /// </summary>
    public sealed class Stage1TimberInteriorController
    {
        public sealed class InteriorFixture
        {
            public uint Id;
            public InteriorFixtureKind Kind;
            public Vector3 Position;
            public float BaseYawDeg;
            public float DoorWidthM = 1.90f;
            public float ChimneyTopLocalY = 4.20f;
            public float RoofExitLocalY = -1f;
            public bool IsOpenOrLit;
            public bool IsBoltedLocked;
            public bool HasChimney;
            public GameObject? RootGo;
            public Transform? PivotTr;
            public GameObject? FlameGo;
            public Light? PointLight;
            public int SelectedRecipeIdx;
            public byte SourceSubId;
            public ChimneyCombustionState Combustion = new ChimneyCombustionState
            {
                Oxygen01 = 1.0f,
                StackDraft01 = 0f,
                IndoorSmoke01 = 0f,
                HasAirIntake = 1,
                HasClearExhaust = 1,
                ExtinguishedByChoke = 0
            };
            public float SmokeEmitAccum;
        }

        private struct SmokePuffSlot
        {
            public bool Active;
            public bool IsDarkIndoorSmoke;
            public float Age;
            public float MaxLife;
            public Vector3 Position;
            public Vector3 Velocity;
            public float BaseScale;
            public GameObject? Go;
            public MeshFilter? Mf;
            public MeshRenderer? Mr;
        }

        private const int MaxSmokePuffs = 28;
        private readonly List<InteriorFixture> _fixtures = new(32);
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);
        private readonly List<FacetedVoxelTriangle> _auxMeshScratch = new(64);
        private readonly SmokePuffSlot[] _smokePool = new SmokePuffSlot[MaxSmokePuffs];
        private Mesh? _cachedLightSmokeMesh;
        private Mesh? _cachedDarkSmokeMesh;
        private Mesh? _cachedFlameMesh;
        private int _smokeCursor;
        private uint _nextId = 1;
        private CabinInteriorThermalState _lastThermalState;
        private int _chinkedWallsCount;

        public int FixtureCount => _fixtures.Count;
        public CabinInteriorThermalState LastThermalState => _lastThermalState;
        public int ActiveSmokePuffCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < _smokePool.Length; i++) if (_smokePool[i].Active) c++;
                return c;
            }
        }

        public bool TryGetFirstFireplace(out InteriorFixture? fireplace)
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    fireplace = _fixtures[i];
                    return true;
                }
            }
            fireplace = null;
            return false;
        }

        public bool HasNearbySawhorse(Vector3 playerPos, float maxDist = 4.2f)
        {
            return FindNearestSawhorse(playerPos, maxDist) >= 0;
        }

        public int GetSawhorseSelectedRecipeNear(Vector3 playerPos, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            return idx >= 0 ? _fixtures[idx].SelectedRecipeIdx : 0;
        }

        public bool SetSawhorseRecipeNear(Vector3 playerPos, int recipeIdx, out string feedback, float maxDist = 4.2f)
        {
            int idx = FindNearestSawhorse(playerPos, maxDist);
            if (idx < 0)
            {
                feedback = "🪚 Yakında kurulmuş bir Bıçkı Sehpası yok! ([I] Bez Örtü: 2 Yarma Odun + 2 Dal + 2 Lif ile kur)";
                return false;
            }
            int safe = ((recipeIdx % TimberCabinInteriorSystem.SawhorseRecipes.Length) + TimberCabinInteriorSystem.SawhorseRecipes.Length) % TimberCabinInteriorSystem.SawhorseRecipes.Length;
            _fixtures[idx].SelectedRecipeIdx = safe;
            var rec = TimberCabinInteriorSystem.SawhorseRecipes[safe];
            feedback = $"🪚 Bıçkı Sehpası Tarifi: {rec.DisplayName} (Gerekli: {rec.RequiredOakLogs} Odun, {rec.RequiredPlanks} Kalas, {rec.RequiredSticks} Dal, {rec.RequiredFiber} Lif) — [E] Üret!";
            return true;
        }

        private int FindNearestSawhorse(Vector3 playerPos, float maxDist)
        {
            int bestIdx = -1;
            float bestDistSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].Kind != InteriorFixtureKind.SawhorseBench) continue;
                float dSq = (_fixtures[i].Position - playerPos).sqrMagnitude;
                if (dSq < bestDistSq) { bestDistSq = dSq; bestIdx = i; }
            }
            return bestIdx;
        }

        /// <summary>
        /// Tum ic mekan esyalari (kapi, pencere, somine/baca kolonu, bicki sehpasi, yatak, sandik, masa/bank) icin katı 3B oyuncu carpismasi cozer (0 B GC).
        /// Acilmis kapi/pencere kanadi gecidi serbest birakir; alcak mobilyalarin ustune cikilabilir.
        /// </summary>
        public void ResolvePlayerDoorCollision(ref Vector3 playerPos, float playerRadius, float playerHeight)
        {
            static void PushOutSolidBox(
                ref Vector3 wPos, Vector3 boxOrigin, Quaternion rot, Quaternion invRot,
                Vector3 localCenter, Vector3 halfExt, float pRadius, float pHeight, bool allowStepTop)
            {
                float minY = boxOrigin.y + localCenter.y - halfExt.y;
                float maxY = boxOrigin.y + localCenter.y + halfExt.y;
                if (wPos.y + pHeight <= minY + 0.05f || wPos.y >= maxY) return;

                Vector3 local = invRot * (wPos - boxOrigin);
                float dx = local.x - localCenter.x;
                float dz = local.z - localCenter.z;
                float limX = halfExt.x + pRadius;
                float limZ = halfExt.z + pRadius;
                if (Mathf.Abs(dx) >= limX || Mathf.Abs(dz) >= limZ) return;

                if (allowStepTop && wPos.y >= maxY - 0.36f)
                {
                    wPos.y = maxY;
                    return;
                }

                float penX = limX - Mathf.Abs(dx);
                float penZ = limZ - Mathf.Abs(dz);
                if (penX < penZ)
                    local.x = localCenter.x + (dx >= 0f ? limX : -limX);
                else
                    local.z = localCenter.z + (dz >= 0f ? limZ : -limZ);

                Vector3 pushed = boxOrigin + rot * local;
                wPos.x = pushed.x;
                wPos.z = pushed.z;
            }

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                Quaternion rot = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                Quaternion invRot = Quaternion.Inverse(rot);

                if (fx.Kind == InteriorFixtureKind.HingedDoor || fx.Kind == InteriorFixtureKind.WindowShutter)
                {
                    if (fx.IsOpenOrLit) continue;
                    float panelW = fx.DoorWidthM > 0.5f ? fx.DoorWidthM : 1.90f;
                    float panelH = fx.Kind == InteriorFixtureKind.WindowShutter ? 1.00f : 2.15f;
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(panelW * 0.5f, panelH * 0.5f, 0f),
                        new Vector3(panelW * 0.5f, panelH * 0.5f, 0.08f),
                        playerRadius, playerHeight, allowStepTop: false);
                }
                else if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    // Alt tas ocak govdesi
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(0f, 0.94f, -0.06f),
                        new Vector3(0.92f, 0.96f, 0.62f),
                        playerRadius, playerHeight, allowStepTop: false);
                    // 1. ve 2. kattan gecen tum dikey taş baca borusu
                    if (fx.HasChimney)
                    {
                        float shaftH = Mathf.Max(2.0f, fx.ChimneyTopLocalY - 1.40f);
                        PushOutSolidBox(
                            ref playerPos, fx.Position, rot, invRot,
                            new Vector3(0f, 1.40f + shaftH * 0.5f, 0f),
                            new Vector3(0.44f, shaftH * 0.5f, 0.44f),
                            playerRadius, playerHeight, allowStepTop: false);
                    }
                }
                else if (fx.Kind == InteriorFixtureKind.SawhorseBench ||
                         fx.Kind == InteriorFixtureKind.WoodBed ||
                         fx.Kind == InteriorFixtureKind.StorageChest ||
                         fx.Kind == InteriorFixtureKind.TableAndBench)
                {
                    GetFixtureFootprint(fx.Kind, out Vector3 ext, out float heightM);
                    PushOutSolidBox(
                        ref playerPos, fx.Position, rot, invRot,
                        new Vector3(0f, heightM * 0.5f, 0f),
                        new Vector3(ext.x, heightM * 0.5f, ext.z),
                        playerRadius, playerHeight, allowStepTop: true);
                }
            }
        }

        /// <summary>
        /// Verilen yatay doseme plakasinin ustunde kurulu bir mobilya/somine olup olmadigini denetler (tasima kilidi icin).
        /// </summary>
        public bool HasFixtureRestingOnBox(Vector3 slabCenter, Vector3 slabHalfExtents, Quaternion slabRot)
        {
            Quaternion inv = Quaternion.Inverse(slabRot);
            float topY = slabCenter.y + slabHalfExtents.y;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind == InteriorFixtureKind.WallTorchSconce ||
                    fx.Kind == InteriorFixtureKind.HingedDoor ||
                    fx.Kind == InteriorFixtureKind.WindowShutter)
                {
                    continue;
                }
                if (Mathf.Abs(fx.Position.y - topY) > 0.35f) continue;
                Vector3 local = inv * (fx.Position - slabCenter);
                if (Mathf.Abs(local.x) <= slabHalfExtents.x + 0.25f &&
                    Mathf.Abs(local.z) <= slabHalfExtents.z + 0.25f)
                {
                    return true;
                }
            }
            return false;
        }

        public void DisposeAll()
        {
            for (int i = 0; i < _fixtures.Count; i++)
            {
                if (_fixtures[i].RootGo != null) UnityEngine.Object.Destroy(_fixtures[i].RootGo);
            }
            _fixtures.Clear();
            DisposeSmokePool();
            _chinkedWallsCount = 0;
        }

        private void DisposeSmokePool()
        {
            for (int i = 0; i < _smokePool.Length; i++)
            {
                if (_smokePool[i].Go != null) UnityEngine.Object.Destroy(_smokePool[i].Go);
                _smokePool[i] = default;
            }
            _smokeCursor = 0;
        }

        public bool TryDismantleNearestFixtureKeyK(
            Vector3 playerPos,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string feedback)
        {
            feedback = string.Empty;
            int idx = FindNearestFixture(playerPos, 3.0f);
            if (idx < 0) return false;

            InteriorFixture fx = _fixtures[idx];
            if (!isCreativeMode)
            {
                if (fx.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.FireplaceChimneyKit, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WallTorchSconce)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.Stick, 0, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.HingedDoor)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.DoorKit, fx.SourceSubId, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WindowShutter)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WindowKit, fx.SourceSubId, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.SawhorseBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 1, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.WoodBed)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId != 0 ? fx.SourceSubId : (byte)5, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.StorageChest)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 3, 1, miningCtrl);
                else if (fx.Kind == InteriorFixtureKind.TableAndBench)
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 4, 1, miningCtrl);
                else
                    holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, fx.SourceSubId, 1, miningCtrl);
            }

            if (fx.RootGo != null) UnityEngine.Object.Destroy(fx.RootGo);
            _fixtures.RemoveAt(idx);
            RecomputeThermalState(rigidTimberBridge, playerPos);
            feedback = $"♻️ {fx.Kind} [K] ile güvenle söküldü ve malzemesi çantaya iade edildi!";
            return true;
        }

        /// <summary>
        /// 3 Katli pilot ev kuruldugunda icini yasanabilir kilan temel donanimlari (calisan kapi, tas somine+baca, yatak, bicki sehpasi) monte eder.
        /// </summary>
        public void FurnishPilotCabin(Vector3 cabinOrigin, float groundY, float yawDeg, Material? sharedMat)
        {
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 ToW(Vector3 local) => new Vector3(cabinOrigin.x, groundY, cabinOrigin.z) + (rotY * local);

            // 1) On giris menteseli ahsap kapi (2.0m aciklik, [E] ac/kapa, [Shift+E] surgu!)
            SpawnFixtureInternal(InteriorFixtureKind.HingedDoor, ToW(new Vector3(-0.95f, 0.35f, -3.20f)), yawDeg, sharedMat, hasChimney: false);
            // 2) Yan pencere ahsap kepengi
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.80f, 1.35f, -0.85f)), yawDeg + 90f, sharedMat, hasChimney: false);
            // 3) Tas somine + catidan 0.6m tasan baca (sol arka kose)
            SpawnFixtureInternal(InteriorFixtureKind.StoneFireplaceWithChimney, ToW(new Vector3(-2.65f, 0.42f, 2.25f)), yawDeg, sharedMat, hasChimney: true);
            // 4) Ahsap yatak (1. kat sol taraf - [E] SpawnPoint)
            SpawnFixtureInternal(InteriorFixtureKind.WoodBed, ToW(new Vector3(-2.30f, 0.42f, -0.85f)), yawDeg, sharedMat, hasChimney: false);
            // 5) Bicki / Marangoz Sehpasi (1. kat orta-sag - kalas/mobilya uretimi)
            SpawnFixtureInternal(InteriorFixtureKind.SawhorseBench, ToW(new Vector3(0.25f, 0.42f, 1.45f)), yawDeg, sharedMat, hasChimney: false);
            // 6) Duvar mesale askisi
            SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(-3.42f, 2.15f, 0.25f)), yawDeg, sharedMat, hasChimney: false);

            RecomputeThermalState();
        }

        public void ClearFixturesInRadius(Vector3 centerXZ, float radiusM)
        {
            float rSq = radiusM * radiusM;
            bool removedFireplace = false;
            for (int i = _fixtures.Count - 1; i >= 0; i--)
            {
                float dx = _fixtures[i].Position.x - centerXZ.x;
                float dz = _fixtures[i].Position.z - centerXZ.z;
                if (dx * dx + dz * dz > rSq) continue;
                if (_fixtures[i].Kind == InteriorFixtureKind.StoneFireplaceWithChimney) removedFireplace = true;
                if (_fixtures[i].RootGo != null) UnityEngine.Object.Destroy(_fixtures[i].RootGo);
                _fixtures.RemoveAt(i);
            }
            if (removedFireplace) DisposeSmokePool();
            RecomputeThermalState();
        }

        /// <summary>
        /// Her mobilyanin lokal taban yari-olculerini ve toplam yuksekligini dondurur (duvar/mobilya/baca cakisma engelleme icin).
        /// </summary>
        public static void GetFixtureFootprint(InteriorFixtureKind kind, out Vector3 halfExtents, out float heightM)
        {
            switch (kind)
            {
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    halfExtents = new Vector3(0.92f, 0.95f, 0.62f);
                    heightM = 1.90f;
                    break;
                case InteriorFixtureKind.SawhorseBench:
                    halfExtents = new Vector3(1.05f, 0.47f, 0.28f);
                    heightM = 0.94f;
                    break;
                case InteriorFixtureKind.WoodBed:
                    halfExtents = new Vector3(0.55f, 0.31f, 1.05f);
                    heightM = 0.62f;
                    break;
                case InteriorFixtureKind.StorageChest:
                    halfExtents = new Vector3(0.52f, 0.31f, 0.32f);
                    heightM = 0.62f;
                    break;
                case InteriorFixtureKind.TableAndBench:
                    halfExtents = new Vector3(0.88f, 0.43f, 0.86f);
                    heightM = 0.86f;
                    break;
                case InteriorFixtureKind.HingedDoor:
                    halfExtents = new Vector3(0.95f, 1.05f, 0.12f);
                    heightM = 2.10f;
                    break;
                case InteriorFixtureKind.WindowShutter:
                    halfExtents = new Vector3(0.85f, 0.52f, 0.10f);
                    heightM = 1.05f;
                    break;
                default:
                    halfExtents = new Vector3(0.15f, 0.30f, 0.15f);
                    heightM = 0.60f;
                    break;
            }
        }

        private static bool Do2DObbsOverlap(
            Vector3 posA, Vector3 extA, float yawA,
            Vector3 posB, Vector3 extB, float yawB)
        {
            Quaternion qA = Quaternion.Euler(0f, yawA, 0f);
            Quaternion qB = Quaternion.Euler(0f, yawB, 0f);
            Vector2 rightA = new Vector2((qA * Vector3.right).x, (qA * Vector3.right).z);
            Vector2 fwdA = new Vector2((qA * Vector3.forward).x, (qA * Vector3.forward).z);
            Vector2 rightB = new Vector2((qB * Vector3.right).x, (qB * Vector3.right).z);
            Vector2 fwdB = new Vector2((qB * Vector3.forward).x, (qB * Vector3.forward).z);
            Vector2 d = new Vector2(posB.x - posA.x, posB.z - posA.z);

            bool SeparateOnAxis(Vector2 axis)
            {
                float rA = Mathf.Abs(Vector2.Dot(rightA, axis)) * extA.x + Mathf.Abs(Vector2.Dot(fwdA, axis)) * extA.z;
                float rB = Mathf.Abs(Vector2.Dot(rightB, axis)) * extB.x + Mathf.Abs(Vector2.Dot(fwdB, axis)) * extB.z;
                return Mathf.Abs(Vector2.Dot(d, axis)) >= (rA + rB - 0.04f);
            }

            return !SeparateOnAxis(rightA) && !SeparateOnAxis(fwdA) && !SeparateOnAxis(rightB) && !SeparateOnAxis(fwdB);
        }

        /// <summary>
        /// Yerlestirilecek mobilyanin baska bir mobilya, ust kata cikan baca borusu veya ahsap duvar/direk icine girmesini engeller.
        /// </summary>
        public bool TryValidateFixtureClearance(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float yawDeg,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out string blockReason)
        {
            blockReason = string.Empty;
            if (kind == InteriorFixtureKind.HingedDoor ||
                kind == InteriorFixtureKind.WindowShutter ||
                kind == InteriorFixtureKind.WallTorchSconce)
            {
                return true;
            }

            GetFixtureFootprint(kind, out Vector3 myExt, out float myHeight);
            float myMinY = worldPos.y;
            float myMaxY = worldPos.y + myHeight;
            Vector3 myCenter = new Vector3(worldPos.x, worldPos.y + myHeight * 0.5f, worldPos.z);

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture other = _fixtures[i];
                GetFixtureFootprint(other.Kind, out Vector3 oExt, out float oHeight);
                float oMinY = other.Position.y;
                float oMaxY = other.Position.y + oHeight;
                if (myMinY < oMaxY - 0.05f && myMaxY > oMinY + 0.05f &&
                    Do2DObbsOverlap(worldPos, myExt, yawDeg, other.Position, oExt, other.BaseYawDeg))
                {
                    blockReason = $"⚠️ Mobilya başka bir eşyayla ({other.Kind}) çakışıyor — daha boş bir yer seçin!";
                    return false;
                }

                // 1. kattaki sominenin yukari uzanan BACA KOLONU ust kat esyalariyla da cakisamaz!
                if (other.Kind == InteriorFixtureKind.StoneFireplaceWithChimney && other.HasChimney)
                {
                    float shaftTopY = other.Position.y + other.ChimneyTopLocalY + 0.30f;
                    if (myMinY < shaftTopY && myMaxY > other.Position.y + 1.40f)
                    {
                        Vector3 shaftExt = new Vector3(0.46f, 1.0f, 0.46f);
                        if (Do2DObbsOverlap(worldPos, myExt, yawDeg, other.Position, shaftExt, other.BaseYawDeg))
                        {
                            blockReason = "⚠️ Bu nokta alttaki şöminenin taş baca borusu hattına denk geliyor — baca kolonundan uzaklaştırın!";
                            return false;
                        }
                    }
                }
            }

            if (rigidTimberBridge != null &&
                rigidTimberBridge.DoesObbIntersectStructuralTimber(myCenter, new Vector3(myExt.x, myHeight * 0.45f, myExt.z), yawDeg, ignoreFlatDecksAndRoof: true, out string hitPart))
            {
                blockReason = $"⚠️ Eşya evin {hitPart} duvarına/direğine çarpıyor — duvardan biraz içe kaydırın!";
                return false;
            }

            return true;
        }

        /// <summary>
        /// [F2] 8 Asamali Ev Carki (Asama 7: Kapi+Kepenk | Asama 8: 1. &amp; 2. Kat Tam Mobilya) icin parcalari 0 cakismayla kurar.
        /// </summary>
        public void SpawnStagedHouseFixtures(
            int stage,
            Vector3 cabinOrigin,
            float groundY,
            float yawDeg,
            Material? sharedMat,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            if (stage < 7) return;
            Quaternion rotY = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 ToW(Vector3 local) => new Vector3(cabinOrigin.x, groundY, cabinOrigin.z) + (rotY * local);

            // Asama 7: Calisan on menteseli kapi + 1. ve 2. kat 4x acilir-kapanir camli ahsap pencere!
            SpawnFixtureInternal(InteriorFixtureKind.HingedDoor, ToW(new Vector3(-0.95f, 0.24f, -2.40f)), yawDeg, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 2.10f);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.20f, 0.86f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3( 3.20f, 0.86f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3(-3.20f, 3.46f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f);
            SpawnFixtureInternal(InteriorFixtureKind.WindowShutter, ToW(new Vector3( 3.20f, 3.46f, -2.14f)), yawDeg - 90f, sharedMat, hasChimney: false, doorWidthM: 1.90f, doorHeightM: 0.86f);

            if (stage >= 8)
            {
                // 1. Kat Yasam & Zanaat (tum mobilyalar ic duvardan >= 0.30m ve mertek aralarindan temiz!)
                const float firstFloorY = 0.23f;
                Vector3 fireplaceWorld = ToW(new Vector3(-1.95f, firstFloorY, 1.48f));
                InteriorFixture fp = SpawnFixtureInternal(
                    InteriorFixtureKind.StoneFireplaceWithChimney,
                    fireplaceWorld,
                    yawDeg,
                    sharedMat,
                    hasChimney: true,
                    chimneyTopLocalY: 7.05f,
                    roofExitLocalY: 5.88f);
                fp.IsOpenOrLit = true;
                if (fp.PointLight != null) fp.PointLight.enabled = true;
                if (fp.FlameGo != null) fp.FlameGo.SetActive(true);

                // Gercek 2. kat dosemesi & cati zona panelinde 0.92x0.92m fiziksel baca gecit deligi ac!
                rigidTimberBridge?.CutChimneyOpeningInDecksAndRoof(
                    fireplaceWorld,
                    holeHalfExtentM: 0.46f,
                    minWorldY: groundY + 1.50f,
                    maxWorldY: groundY + 7.60f,
                    sharedVoxelMat: sharedMat);

                SpawnFixtureInternal(InteriorFixtureKind.SawhorseBench, ToW(new Vector3(-1.82f, firstFloorY, -1.25f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.TableAndBench, ToW(new Vector3(0.05f, firstFloorY, 0.45f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.StorageChest, ToW(new Vector3(-2.35f, firstFloorY, -0.15f)), yawDeg + 90f, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(-2.82f, 1.90f, 0.0f)), yawDeg, sharedMat, hasChimney: false);

                // 2. Kat Yatak Odasi (baca kolonundan ve duvarlardan tamamen temiz konumlar!)
                const float secondFloorY = 2.91f;
                SpawnFixtureInternal(InteriorFixtureKind.WoodBed, ToW(new Vector3(-2.22f, secondFloorY, -0.95f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.StorageChest, ToW(new Vector3(-0.30f, secondFloorY, -1.68f)), yawDeg, sharedMat, hasChimney: false);
                SpawnFixtureInternal(InteriorFixtureKind.WallTorchSconce, ToW(new Vector3(0.0f, 4.45f, 2.04f)), yawDeg + 90f, sharedMat, hasChimney: false);
            }

            RecomputeThermalState(rigidTimberBridge);
        }

        /// <summary>
        /// Survival'da oyuncu tarafindan Bicki Sehpasi, Tas Somine, Yatak, Sandik, Masa veya Kapi yerlestirir.
        /// </summary>
        public bool TryPlaceInteriorFixture(
            InteriorFixtureKind kind,
            Vector3 worldPos,
            float yawDeg,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Material? sharedMat,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            float doorWidth = kind == InteriorFixtureKind.WindowShutter ? 1.70f : 1.90f;
            float doorHeight = kind == InteriorFixtureKind.WindowShutter ? 1.05f : 2.20f;
            float chimneyTopLocalY = 4.20f;
            float roofExitLocalY = -1f;
            if (rigidTimberBridge != null)
            {
                if (kind == InteriorFixtureKind.HingedDoor)
                {
                    if (rigidTimberBridge.TryMeasureDoorwayClearSpanAndHeight(worldPos, out float measuredSpan, out float measuredH, out Vector3 hingePos, out float alignedYaw))
                    {
                        doorWidth = measuredSpan;
                        doorHeight = measuredH;
                        worldPos = hingePos;
                        yawDeg = alignedYaw;
                    }
                    else
                    {
                        feedback = "⚠️ Burada açık bir kapı boşluğu yok (önce iki kapı direği arasını en az 1.85m yüksekliğe kadar açık bırakın)!";
                        return false;
                    }
                }
                else if (kind == InteriorFixtureKind.WindowShutter)
                {
                    if (rigidTimberBridge.TryMeasureWindowClearSpanAndHeight(worldPos, out float winSpan, out float winH, out Vector3 winHingePos, out float winYaw))
                    {
                        doorWidth = winSpan;
                        doorHeight = winH;
                        worldPos = winHingePos;
                        yawDeg = winYaw;
                    }
                }
                else if (kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    float roofTopWorldY = rigidTimberBridge.SampleHighestRoofTopYNear(worldPos.x, worldPos.z, worldPos.y);
                    chimneyTopLocalY = Mathf.Clamp((roofTopWorldY - worldPos.y) + 0.85f, 3.80f, 15.50f);
                    if (roofTopWorldY > worldPos.y + 2.20f)
                    {
                        roofExitLocalY = roofTopWorldY - worldPos.y - 0.10f;
                    }
                }
            }

            if (!TryValidateFixtureClearance(kind, worldPos, yawDeg, rigidTimberBridge, out string clearanceFail))
            {
                feedback = clearanceFail;
                return false;
            }

            byte placedSubId = 0;
            if (!isCreativeMode && !TryConsumeFixtureMaterials(kind, holster, out string miss, out placedSubId))
            {
                feedback = miss;
                return false;
            }

            InteriorFixture spawned = SpawnFixtureInternal(
                kind,
                worldPos,
                yawDeg,
                sharedMat,
                hasChimney: kind == InteriorFixtureKind.StoneFireplaceWithChimney,
                doorWidthM: doorWidth,
                chimneyTopLocalY: chimneyTopLocalY,
                doorHeightM: doorHeight,
                roofExitLocalY: roofExitLocalY);
            spawned.SourceSubId = placedSubId;

            if (kind == InteriorFixtureKind.StoneFireplaceWithChimney && rigidTimberBridge != null)
            {
                rigidTimberBridge.CutChimneyOpeningInDecksAndRoof(
                    worldPos,
                    holeHalfExtentM: 0.46f,
                    minWorldY: worldPos.y + 1.50f,
                    maxWorldY: worldPos.y + chimneyTopLocalY + 0.35f,
                    sharedVoxelMat: sharedMat);
            }

            RecomputeThermalState(rigidTimberBridge, worldPos);
            feedback = kind == InteriorFixtureKind.HingedDoor
                ? $"🚪 {(placedSubId == 3 ? "İlkel Örgü Kapı" : "Menteşeli Ahşap Kapı")} ({doorWidth:F2}×{doorHeight:F2}m açıklığa sıfıra sıfır) monte edildi! [E] 90° Aç/Kapa | [Shift+E] İç Sürgü."
                : $"🏠 {kind} yerleştirildi! Yaklaşıp [E] ile kullanabilirsiniz.";
            return true;
        }

        /// <summary>
        /// [E] / [Shift+E] ile kapi ac-kapa/surgule, kepenk ac-kapa, somine yak/sondur, yatakta SpawnPoint kaydet,
        /// Bicki Sehpasinda [Shift+E]/[E] ile kalas & kiriş uret veya elde kil/lif varken 3B Chinking derz yalitimi uygula!
        /// </summary>
        public bool TryInteract(
            Vector3 playerPos,
            bool shiftHeld,
            bool isCreativeMode,
            Stage1HolsterAndBackpackController holster,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out string feedback,
            Stage1RigidTimberBridge? rigidTimberBridge = null)
        {
            feedback = string.Empty;

            // 1) Elde Kil veya Lif varken GERCEK 3B Chinking (derz yalitimi seridi) uygulama — yalnizca yakinda sivanmamis duvar kutugu varsa (veya 2.2m dibimizde etkilesimli somine/kapi yoksa) devreye girer!
            VisualInventorySlot held = holster.InventoryUi.GetActiveHotbarSlot();
            int nearInteractiveFixture = FindNearestFixture(playerPos, 2.25f);
            if (!shiftHeld && !held.IsEmpty &&
                (held.Kind == InventoryItemKind.ClayLump || held.Kind == InventoryItemKind.PlantFiber))
            {
                int newlyChinked = rigidTimberBridge != null
                    ? rigidTimberBridge.ApplyVisualChinkingNear(playerPos, 5.5f, out int totalNear, out int chinkedNear)
                    : 0;
                if (newlyChinked > 0 || (nearInteractiveFixture < 0 && _fixtures.Count > 0 && FindNearestFixture(playerPos, 6.5f) >= 0 && _chinkedWallsCount < 20))
                {
                    if (!isCreativeMode) holster.InventoryUi.TryConsumeActiveHotbarSlot(1);
                    _chinkedWallsCount = Mathf.Min(20, _chinkedWallsCount + Mathf.Max(4, newlyChinked));
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = $"🧱 3B Kütük Derz Yalıtımı (Chinking) sıvandı! Sızdırmazlık: %{_lastThermalState.SealFactor01 * 100f:0} | İç Isı Farkı: +{_lastThermalState.IndoorTempDeltaC:F1}°C" +
                               (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA AKTİF!)" : "");
                    return true;
                }
            }

            int idx = FindNearestFixture(playerPos, 3.0f);
            if (idx < 0) return false;
            InteriorFixture fx = _fixtures[idx];

            switch (fx.Kind)
            {
                case InteriorFixtureKind.HingedDoor:
                case InteriorFixtureKind.WindowShutter:
                    if (shiftHeld)
                    {
                        fx.IsBoltedLocked = !fx.IsBoltedLocked;
                        feedback = fx.IsBoltedLocked ? "🔒 İç sürgü kilitlendi! (Sökmek için [K])" : "🔓 İç sürgü açıldı. (Sökmek için [K])";
                        return true;
                    }
                    if (fx.IsBoltedLocked)
                    {
                        feedback = "🔒 Kapı/kepenk sürgülü! Açmak için önce [Shift+E] ile sürgüyü çekin (Sök: [K]).";
                        return true;
                    }
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PivotTr != null)
                    {
                        fx.PivotTr.localRotation = Quaternion.Euler(0f, fx.IsOpenOrLit ? -90f : 0f, 0f);
                    }
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🚪 {(fx.Kind == InteriorFixtureKind.HingedDoor ? "Kapı" : "Kepenk")} içe doğru açıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K])."
                        : $"🚪 {(fx.Kind == InteriorFixtureKind.HingedDoor ? "Kapı" : "Kepenk")} kapatıldı (Oda yalıtımı: %{_lastThermalState.SealFactor01 * 100f:0} | Sök: [K]).";
                    return true;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.IsOpenOrLit && fx.Combustion.Oxygen01 <= 0.20f) fx.Combustion.Oxygen01 = 1.0f;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    if (fx.FlameGo != null) fx.FlameGo.SetActive(fx.IsOpenOrLit);
                    RecomputeThermalState(rigidTimberBridge, playerPos);
                    feedback = fx.IsOpenOrLit
                        ? $"🔥 Taş şömine yakıldı! Gerçek baca çekişi başlatıldı (İç Isı: +{_lastThermalState.IndoorTempDeltaC:F1}°C | Yalıtım: %{_lastThermalState.SealFactor01 * 100f:0})" +
                          (_lastThermalState.IsEnclosedWarmRoom ? " (✅ SICAK KAPALI ODA!)" : "")
                        : "💨 Taş şömine söndürüldü. (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.WoodBed:
                    feedback = "🛏️ Yatak dinlenme & Yeniden Doğma Noktası (SpawnPoint) bu eve kaydedildi! (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.SawhorseBench:
                    if (shiftHeld)
                    {
                        fx.SelectedRecipeIdx = (fx.SelectedRecipeIdx + 1) % TimberCabinInteriorSystem.SawhorseRecipes.Length;
                        var nextRec = TimberCabinInteriorSystem.SawhorseRecipes[fx.SelectedRecipeIdx];
                        feedback = $"🪚 Bıçkı Sehpası Tarifi [Shift+E]: {nextRec.DisplayName} (Gerekli: {nextRec.RequiredOakLogs} Odun, {nextRec.RequiredPlanks} Kalas, {nextRec.RequiredSticks} Dal, {nextRec.RequiredFiber} Lif) | Üret: [E] | Sök: [K]";
                        return true;
                    }
                    var rec = TimberCabinInteriorSystem.SawhorseRecipes[fx.SelectedRecipeIdx];
                    if (!isCreativeMode)
                    {
                        var ui = holster.InventoryUi;
                        int haveWood = ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true)
                                     + ui.CountItemInInventory(InventoryItemKind.LogDebarked, 0, ignoreSubId: true)
                                     + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood);
                        int havePlanks = ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true)
                                       + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank);
                        int haveSticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true);
                        int haveFiber = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);

                        if (haveWood < rec.RequiredOakLogs || havePlanks < rec.RequiredPlanks ||
                            haveSticks < rec.RequiredSticks || haveFiber < rec.RequiredFiber)
                        {
                            feedback = $"🪚 {rec.DisplayName} için eksik malzeme! Gerekli: " +
                                       $"{rec.RequiredOakLogs} Odun ({haveWood}), {rec.RequiredPlanks} Kalas ({havePlanks}), " +
                                       $"{rec.RequiredSticks} Dal ({haveSticks}), {rec.RequiredFiber} Lif ({haveFiber}) | Tarif: [Shift+E]";
                            return true;
                        }

                        ConsumeSawhorseWood(ui, rec.RequiredOakLogs, miningCtrl);
                        ConsumeSawhorsePlanks(ui, rec.RequiredPlanks, miningCtrl);
                        if (rec.RequiredSticks > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, rec.RequiredSticks, miningCtrl, ignoreSubId: true);
                        if (rec.RequiredFiber > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, rec.RequiredFiber, miningCtrl, ignoreSubId: true);
                    }
                    switch (rec.Kind)
                    {
                        case TimberInteriorCraftKind.WoodPlanks4:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.TimberPlank, 0, 4, miningCtrl);
                            feedback = "🪚 Bıçkı Sehpasında biçildi: +4x Ahşap Kalas! (Döşeme / Çatı / Kit üretimi | Sök: [K])";
                            break;
                        case TimberInteriorCraftKind.HingedWoodDoor:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.DoorKit, 0, 1, miningCtrl);
                            feedback = "🚪 Bıçkı Sehpasında üretildi: +1x Menteşeli Ev Kapısı Kiti! (Kapı açıklığına [B]/[T] veya elden tak)";
                            break;
                        case TimberInteriorCraftKind.WindowShutter:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.WindowKit, 0, 1, miningCtrl);
                            feedback = "🪟 Bıçkı Sehpasında üretildi: +1x Ahşap Kepenkli Pencere Kiti!";
                            break;
                        case TimberInteriorCraftKind.StairFlightKit:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.StairKit, 0, 1, miningCtrl);
                            feedback = "🪜 Bıçkı Sehpasında üretildi: +1x Kat Merdiveni Kiti (13 Basamak)!";
                            break;
                        case TimberInteriorCraftKind.BedFrame:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 5, 1, miningCtrl);
                            feedback = "🛏️ Bıçkı Sehpasında üretildi: +1x Ahşap Yatak Kiti (SpawnPoint)!";
                            break;
                        case TimberInteriorCraftKind.StorageChest:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 3, 1, miningCtrl);
                            feedback = "📦 Bıçkı Sehpasında üretildi: +1x Ahşap Eşya Sandığı Kiti!";
                            break;
                        case TimberInteriorCraftKind.TableAndBench:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 4, 1, miningCtrl);
                            feedback = "🪑 Bıçkı Sehpasında üretildi: +1x Masa & Bank Kiti!";
                            break;
                        case TimberInteriorCraftKind.WoodenPulleyWheel:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.RopeAndPulley, 0, 1, miningCtrl);
                            feedback = "⚙️ Bıçkı Sehpasında üretildi: +1x Halat & Ahşap Makara Çarkı!";
                            break;
                        default:
                            holster.InventoryUi.TryAddHarvestedWorldItem(InventoryItemKind.InteriorFurnitureKit, 0, 1, miningCtrl);
                            feedback = $"🪚 Bıçkı Sehpasında üretildi: +1x {rec.DisplayName} Kiti!";
                            break;
                    }
                    return true;

                case InteriorFixtureKind.StorageChest:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit
                        ? "📦 Ahşap Eşya Sandığı açıldı! ([I] ile çantanızı düzenleyebilir, [K] ile sandığı sökebilirsiniz)"
                        : "📦 Ahşap Eşya Sandığı kapatıldı. (Sökmek için [K])";
                    return true;

                case InteriorFixtureKind.WallTorchSconce:
                    fx.IsOpenOrLit = !fx.IsOpenOrLit;
                    if (fx.PointLight != null) fx.PointLight.enabled = fx.IsOpenOrLit;
                    feedback = fx.IsOpenOrLit ? "🔥 Duvar meşalesi yakıldı!" : "💨 Duvar meşalesi söndürüldü.";
                    return true;

                default:
                    return false;
            }
        }

        public CabinInteriorThermalState EvaluatePlayerThermalShelter(Vector3 playerPos, Stage1RigidTimberBridge? rigidTimberBridge, out bool blocksWind)
        {
            RecomputeThermalState(rigidTimberBridge, playerPos);
            blocksWind = _lastThermalState.HasRoofOverhead != 0 && _lastThermalState.SealFactor01 >= 0.45f;
            return _lastThermalState;
        }

        private void RecomputeThermalState(Stage1RigidTimberBridge? rigidTimberBridge = null, Vector3 refPos = default)
        {
            int openings = 0, closed = 0;
            bool litFire = false, hasChimney = false;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                var f = _fixtures[i];
                if (f.Kind == InteriorFixtureKind.HingedDoor || f.Kind == InteriorFixtureKind.WindowShutter)
                {
                    openings++;
                    if (!f.IsOpenOrLit) closed++;
                }
                else if (f.Kind == InteriorFixtureKind.StoneFireplaceWithChimney)
                {
                    if (f.IsOpenOrLit) litFire = true;
                    if (f.HasChimney) hasChimney = true;
                }
            }

            int totalLogs = 20;
            int chinkedLogs = _chinkedWallsCount;
            bool hasRoof = true;

            if (rigidTimberBridge != null && rigidTimberBridge.ActivePieceCount > 0)
            {
                Vector3 samplePos = refPos.sqrMagnitude > 0.01f ? refPos : (_fixtures.Count > 0 ? _fixtures[0].Position + Vector3.up * 1.0f : Vector3.zero);
                rigidTimberBridge.EvaluateRealCabinEnclosure(samplePos, out int realWalls, out int realChinked, out bool realRoof, out int enclosedDirs);
                if (realWalls > 0)
                {
                    totalLogs = Mathf.Max(12, realWalls);
                    chinkedLogs = enclosedDirs >= 4 ? Mathf.Max(realChinked, _chinkedWallsCount) : realChinked;
                    hasRoof = realRoof && enclosedDirs >= 4;
                }
            }

            _lastThermalState = new CabinInteriorThermalState
            {
                TotalWallLogs = totalLogs,
                ChinkedWallLogs = Mathf.Min(totalLogs, chinkedLogs),
                TotalOpenings = openings,
                ClosedDoorsOrShutters = closed,
                HasRoofOverhead = hasRoof ? (byte)1 : (byte)0,
                HasLitFireplace = litFire ? (byte)1 : (byte)0,
                HasRoofChimneyFlue = hasChimney ? (byte)1 : (byte)0
            };
            TimberCabinInteriorSystem.EvaluateCabinThermalAndSmoke(ref _lastThermalState);
        }

        private int FindNearestFixture(Vector3 pos, float maxDist)
        {
            int best = -1;
            float bestSq = maxDist * maxDist;
            for (int i = 0; i < _fixtures.Count; i++)
            {
                float dSq = (_fixtures[i].Position - pos).sqrMagnitude;
                if (dSq < bestSq)
                {
                    bestSq = dSq;
                    best = i;
                }
            }
            return best;
        }

        private InteriorFixture SpawnFixtureInternal(
            InteriorFixtureKind kind,
            Vector3 pos,
            float yawDeg,
            Material? sharedMat,
            bool hasChimney,
            float doorWidthM = 1.90f,
            float chimneyTopLocalY = 12.20f,
            float doorHeightM = 2.20f,
            float roofExitLocalY = -1f)
        {
            uint id = _nextId++;
            float clampedDoorW = Mathf.Clamp(doorWidthM, 0.85f, 3.00f);
            float clampedDoorH = kind == InteriorFixtureKind.WindowShutter
                ? Mathf.Clamp(doorHeightM, 0.65f, 1.85f)
                : Mathf.Clamp(doorHeightM, 1.80f, 2.65f);
            float clampedChimneyTop = Mathf.Clamp(chimneyTopLocalY, 3.80f, 16.5f);
            var fx = new InteriorFixture
            {
                Id = id,
                Kind = kind,
                Position = pos,
                BaseYawDeg = yawDeg,
                DoorWidthM = clampedDoorW,
                ChimneyTopLocalY = clampedChimneyTop,
                RoofExitLocalY = roofExitLocalY,
                HasChimney = hasChimney
            };

            GameObject root = new GameObject($"Interior_{kind}_{id}");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            fx.RootGo = root;

            GameObject visualTarget = root;
            if (kind == InteriorFixtureKind.HingedDoor || kind == InteriorFixtureKind.WindowShutter)
            {
                GameObject pivot = new GameObject("HingePivot");
                pivot.transform.SetParent(root.transform, false);
                fx.PivotTr = pivot.transform;
                visualTarget = pivot;
            }

            _meshScratch.Clear();
            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                    EmitBox(_meshScratch, new Vector3(0f, 0f, -0.07f), new Vector3(clampedDoorW, clampedDoorH, 0.07f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(0.08f, 0.30f, -0.09f), new Vector3(clampedDoorW - 0.08f, 0.45f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.08f, clampedDoorH - 0.45f, -0.09f), new Vector3(clampedDoorW - 0.08f, clampedDoorH - 0.30f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
                    break;
                case InteriorFixtureKind.WindowShutter:
                    // Sabit dis pencere kasasi (bosluk birakmaz) + acilir camli ahsap kanat ([E] Ac/Kapa)
                    _auxMeshScratch.Clear();
                    EmitBox(_auxMeshScratch, new Vector3(-0.04f, -0.05f, -0.12f), new Vector3(clampedDoorW + 0.04f, 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_auxMeshScratch, new Vector3(-0.04f, clampedDoorH - 0.04f, -0.12f), new Vector3(clampedDoorW + 0.04f, clampedDoorH + 0.05f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_auxMeshScratch, new Vector3(-0.04f, 0.04f, -0.12f), new Vector3(0.05f, clampedDoorH - 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_auxMeshScratch, new Vector3(clampedDoorW - 0.05f, 0.04f, -0.12f), new Vector3(clampedDoorW + 0.04f, clampedDoorH - 0.04f, 0.12f), MaterialIdCatalog.TreatedTimberBeam);
                    Mesh winFrameMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, $"Mesh_Int_WinFrame_{id}");
                    root.AddComponent<MeshFilter>().sharedMesh = winFrameMesh;
                    MeshRenderer wfmr = root.AddComponent<MeshRenderer>();
                    if (sharedMat != null) wfmr.sharedMaterial = sharedMat;

                    // Acilir kanat (ahsap cerceve + orta kayitlar + kursun cam LeadedGlassPane)
                    EmitBox(_meshScratch, new Vector3(0.05f, 0.04f, -0.05f), new Vector3(clampedDoorW - 0.05f, 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(0.05f, clampedDoorH - 0.11f, -0.05f), new Vector3(clampedDoorW - 0.05f, clampedDoorH - 0.04f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(0.05f, 0.11f, -0.05f), new Vector3(0.12f, clampedDoorH - 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(clampedDoorW - 0.12f, 0.11f, -0.05f), new Vector3(clampedDoorW - 0.05f, clampedDoorH - 0.11f, 0.05f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(clampedDoorW * 0.5f - 0.03f, 0.11f, -0.04f), new Vector3(clampedDoorW * 0.5f + 0.03f, clampedDoorH - 0.11f, 0.04f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.12f, clampedDoorH * 0.5f - 0.025f, -0.04f), new Vector3(clampedDoorW - 0.12f, clampedDoorH * 0.5f + 0.025f, 0.04f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(0.12f, 0.11f, -0.015f), new Vector3(clampedDoorW - 0.12f, clampedDoorH - 0.11f, 0.015f), MaterialIdCatalog.LeadedGlassPane);
                    break;
                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    // Yanmaz tas altlik + gercek oyuk ocak agzi (-Z odaya bakar) + oyuk davlumbaz bogazi + GERCEK ICI OYUK 4 duvarli tas baca + 4 acik tepe cikisi!
                    EmitBox(_meshScratch, new Vector3(-0.92f, -0.04f, -0.68f), new Vector3(0.92f, 0.14f, 0.56f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3(-0.82f, 0.14f, -0.52f), new Vector3(-0.46f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick); // Sol yan duvar
                    EmitBox(_meshScratch, new Vector3( 0.46f, 0.14f, -0.52f), new Vector3( 0.82f, 1.42f, 0.50f), MaterialIdCatalog.StoneBrick); // Sag yan duvar
                    EmitBox(_meshScratch, new Vector3(-0.46f, 0.14f,  0.18f), new Vector3( 0.46f, 1.42f, 0.50f), MaterialIdCatalog.Basalt);     // Koyu isli arka ocak duvari
                    EmitBox(_meshScratch, new Vector3(-0.34f, 0.15f, -0.28f), new Vector3( 0.34f, 0.30f, 0.12f), MaterialIdCatalog.OakWood);    // Ocak ici yakit kutukleri

                    // Oyuk Duman Davlumbazi (ortada -0.28..+0.28 gercek acik bogaz!)
                    EmitBox(_meshScratch, new Vector3(-0.84f, 1.42f, -0.56f), new Vector3(-0.28f, 1.88f, 0.52f), MaterialIdCatalog.StoneBrick);
                    EmitBox(_meshScratch, new Vector3( 0.28f, 1.42f, -0.56f), new Vector3( 0.84f, 1.88f, 0.52f), MaterialIdCatalog.StoneBrick);
                    EmitBox(_meshScratch, new Vector3(-0.28f, 1.42f, -0.56f), new Vector3( 0.28f, 1.88f, -0.28f), MaterialIdCatalog.StoneBrick);
                    EmitBox(_meshScratch, new Vector3(-0.28f, 1.42f,  0.28f), new Vector3( 0.28f, 1.88f,  0.52f), MaterialIdCatalog.Basalt);

                    // 4 Ayri Duvarli GERCEK ICI OYUK Tas Baca Borusu (0.56 x 0.56m ic hava kanali!)
                    EmitBox(_meshScratch, new Vector3(-0.42f, 1.88f, -0.42f), new Vector3(-0.28f, clampedChimneyTop, 0.42f), MaterialIdCatalog.StoneBrick); // Sol duvar
                    EmitBox(_meshScratch, new Vector3( 0.28f, 1.88f, -0.42f), new Vector3( 0.42f, clampedChimneyTop, 0.42f), MaterialIdCatalog.StoneBrick); // Sag duvar
                    EmitBox(_meshScratch, new Vector3(-0.28f, 1.88f, -0.42f), new Vector3( 0.28f, clampedChimneyTop, -0.28f), MaterialIdCatalog.StoneBrick); // On duvar
                    EmitBox(_meshScratch, new Vector3(-0.28f, 1.88f,  0.28f), new Vector3( 0.28f, clampedChimneyTop,  0.42f), MaterialIdCatalog.StoneBrick); // Arka duvar

                    // Cati kesitinden cikis sizdirmazlik etegi (Flashing Collar)
                    if (roofExitLocalY > 2.20f && roofExitLocalY < clampedChimneyTop - 0.25f)
                    {
                        float fMinY = roofExitLocalY - 0.14f;
                        float fMaxY = roofExitLocalY + 0.14f;
                        EmitBox(_meshScratch, new Vector3(-0.54f, fMinY, -0.54f), new Vector3(-0.42f, fMaxY, 0.54f), MaterialIdCatalog.Basalt);
                        EmitBox(_meshScratch, new Vector3( 0.42f, fMinY, -0.54f), new Vector3( 0.54f, fMaxY, 0.54f), MaterialIdCatalog.Basalt);
                        EmitBox(_meshScratch, new Vector3(-0.42f, fMinY, -0.54f), new Vector3( 0.42f, fMaxY, -0.42f), MaterialIdCatalog.Basalt);
                        EmitBox(_meshScratch, new Vector3(-0.42f, fMinY,  0.42f), new Vector3( 0.42f, fMaxY,  0.54f), MaterialIdCatalog.Basalt);
                    }

                    // 4 Kose Ayak + Yukseltilmis Yagmur Sapkasi (4 yanda 0.34m ACIK duman cikis penceresi!)
                    float capBaseY = clampedChimneyTop;
                    float capTopY = clampedChimneyTop + 0.34f;
                    EmitBox(_meshScratch, new Vector3(-0.42f, capBaseY, -0.42f), new Vector3(-0.28f, capTopY, -0.28f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3( 0.28f, capBaseY, -0.42f), new Vector3( 0.42f, capTopY, -0.28f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3(-0.42f, capBaseY,  0.28f), new Vector3(-0.28f, capTopY,  0.42f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3( 0.28f, capBaseY,  0.28f), new Vector3( 0.42f, capTopY,  0.42f), MaterialIdCatalog.CutAshlarStone);
                    EmitBox(_meshScratch, new Vector3(-0.54f, capTopY, -0.54f), new Vector3( 0.54f, capTopY + 0.14f, 0.54f), MaterialIdCatalog.CutAshlarStone);

                    // Dinamik 3B Alev orgusu (0 doku)
                    EnsureSmokeAndFlameMeshes();
                    GameObject flameGo = new GameObject("FireplaceFlame");
                    flameGo.transform.SetParent(root.transform, false);
                    flameGo.transform.localPosition = new Vector3(0f, 0.32f, -0.06f);
                    flameGo.AddComponent<MeshFilter>().sharedMesh = _cachedFlameMesh;
                    MeshRenderer fmr = flameGo.AddComponent<MeshRenderer>();
                    if (sharedMat != null) fmr.sharedMaterial = sharedMat;
                    flameGo.SetActive(false);
                    fx.FlameGo = flameGo;

                    GameObject fireLightGo = new GameObject("FireplaceLight");
                    fireLightGo.transform.SetParent(root.transform, false);
                    fireLightGo.transform.localPosition = new Vector3(0f, 0.65f, -0.55f);
                    Light fl = fireLightGo.AddComponent<Light>();
                    fl.type = LightType.Point;
                    fl.color = new Color(1.0f, 0.62f, 0.25f);
                    fl.intensity = 3.5f;
                    fl.range = 11.5f;
                    fl.enabled = false;
                    fx.PointLight = fl;
                    break;
                case InteriorFixtureKind.SawhorseBench:
                    EmitBox(_meshScratch, new Vector3(-1.05f, 0.78f, -0.26f), new Vector3(1.05f, 0.94f, 0.26f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0f, -0.24f), new Vector3(-0.72f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.72f, 0f, -0.24f), new Vector3( 0.88f, 0.80f, 0.24f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WoodBed:
                    EmitBox(_meshScratch, new Vector3(-0.55f, 0f, -1.05f), new Vector3(0.55f, 0.42f, 1.05f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.48f, 0.42f, -0.96f), new Vector3(0.48f, 0.62f, 0.96f), MaterialIdCatalog.TacticalCloth);
                    break;
                case InteriorFixtureKind.StorageChest:
                    EmitBox(_meshScratch, new Vector3(-0.52f, 0f, -0.32f), new Vector3(0.52f, 0.62f, 0.32f), MaterialIdCatalog.WoodPlank);
                    break;
                case InteriorFixtureKind.TableAndBench:
                    EmitBox(_meshScratch, new Vector3(-0.88f, 0.74f, -0.46f), new Vector3(0.88f, 0.85f, 0.46f), MaterialIdCatalog.WoodPlank);
                    EmitBox(_meshScratch, new Vector3(-0.76f, 0f, -0.38f), new Vector3(-0.62f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.62f, 0f, -0.38f), new Vector3( 0.76f, 0.74f, 0.38f), MaterialIdCatalog.OakWood);
                    // On ve Arka Oturma Banklari
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f, -0.86f), new Vector3(0.80f, 0.48f, -0.56f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f, -0.82f), new Vector3(-0.56f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f, -0.82f), new Vector3( 0.68f, 0.40f, -0.60f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3(-0.80f, 0.40f,  0.56f), new Vector3(0.80f, 0.48f,  0.86f), MaterialIdCatalog.TreatedTimberBeam);
                    EmitBox(_meshScratch, new Vector3(-0.68f, 0f,  0.60f), new Vector3(-0.56f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    EmitBox(_meshScratch, new Vector3( 0.56f, 0f,  0.60f), new Vector3( 0.68f, 0.40f,  0.82f), MaterialIdCatalog.OakWood);
                    break;
                case InteriorFixtureKind.WallTorchSconce:
                    EmitBox(_meshScratch, new Vector3(-0.06f, -0.25f, -0.06f), new Vector3(0.06f, 0.30f, 0.06f), MaterialIdCatalog.OakWood);
                    GameObject tLightGo = new GameObject("TorchLight");
                    tLightGo.transform.SetParent(root.transform, false);
                    tLightGo.transform.localPosition = new Vector3(0f, 0.38f, 0f);
                    Light tl = tLightGo.AddComponent<Light>();
                    tl.type = LightType.Point;
                    tl.color = new Color(1.0f, 0.72f, 0.35f);
                    tl.intensity = 2.0f;
                    tl.range = 7.5f;
                    tl.enabled = true;
                    fx.PointLight = tl;
                    fx.IsOpenOrLit = true;
                    break;
            }

            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_Int_{kind}_{id}");
            visualTarget.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = visualTarget.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;

            _fixtures.Add(fx);
            return fx;
        }

        private static void ConsumeSawhorseWood(Stage1VisualHotbarAndInventoryUi ui, int count, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int rem = count;
            if (rem <= 0) return;
            int c1 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true));
            if (c1 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, c1, miningCtrl, ignoreSubId: true)) rem -= c1;
            int c2 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.LogDebarked, 0, ignoreSubId: true));
            if (c2 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.LogDebarked, 0, c2, miningCtrl, ignoreSubId: true)) rem -= c2;
            int c3 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood));
            if (c3 > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.OakWood, c3, miningCtrl);
        }

        private static void ConsumeSawhorsePlanks(Stage1VisualHotbarAndInventoryUi ui, int count, Stage1MatterCrystalAndMiningController miningCtrl)
        {
            int rem = count;
            if (rem <= 0) return;
            int c1 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.TimberPlank, 0, ignoreSubId: true));
            if (c1 > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.TimberPlank, 0, c1, miningCtrl, ignoreSubId: true)) rem -= c1;
            int c2 = Mathf.Min(rem, ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank));
            if (c2 > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.WoodPlank, c2, miningCtrl);
        }

        private static bool TryConsumeSpecificKit(Stage1VisualHotbarAndInventoryUi ui, InventoryItemKind kind, byte preferredSubId, out byte consumedSubId)
        {
            consumedSubId = preferredSubId;
            VisualInventorySlot active = ui.GetActiveHotbarSlot();
            if (!active.IsEmpty && active.Kind == kind && (preferredSubId == 255 || active.SubId == preferredSubId))
            {
                if (ui.TryConsumeActiveHotbarSlot(1))
                {
                    consumedSubId = active.SubId;
                    return true;
                }
            }
            if (preferredSubId != 255 && ui.TryConsumeItemFromInventory(kind, preferredSubId, 1, ignoreSubId: false))
            {
                consumedSubId = preferredSubId;
                return true;
            }
            if (preferredSubId == 255 && ui.TryConsumeItemFromInventory(kind, 0, 1, ignoreSubId: true))
            {
                consumedSubId = 0;
                return true;
            }
            return false;
        }

        private static bool TryConsumeFixtureMaterials(InteriorFixtureKind kind, Stage1HolsterAndBackpackController holster, out string missing, out byte placedSubId)
        {
            missing = string.Empty;
            placedSubId = 0;
            var ui = holster.InventoryUi;

            switch (kind)
            {
                case InteriorFixtureKind.HingedDoor:
                    // Gercek uretilmis kapi kiti zorunlu (held DoorKit dahil SubId 0..3!)
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.DoorKit, 255, out placedSubId))
                        return true;
                    missing = "🚪 Kapı kurmak için önce Bıçkı Sehpasında (veya İlkel Bez Örtüde) Kapı Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.WindowShutter:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.WindowKit, 255, out placedSubId))
                        return true;
                    missing = "🪟 Pencere kepengi için önce Bıçkı Sehpasında (veya Bez Örtüde) Pencere Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.SawhorseBench:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 1, out placedSubId))
                        return true;
                    missing = "🪚 Bıçkı Sehpası için önce [I] Bez Örtüde Sehpa Kiti üret (2 Yarma Odun + 2 Dal + 2 Bitki Lifi)!";
                    return false;

                case InteriorFixtureKind.WoodBed:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 2, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 5, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "🛏️ Yatak için Bıçkı Sehpasında Yatak Kiti veya [I] Bez Örtüde İlkel Yaprak Döşek (6 Yaprak + 2 Dal + 2 Lif) üret!";
                    return false;

                case InteriorFixtureKind.StorageChest:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 3, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "📦 Eşya Sandığı için önce Bıçkı Sehpasında Sandık Kiti (6 Kalas + 2 Lif) üretmelisin!";
                    return false;

                case InteriorFixtureKind.TableAndBench:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 4, out placedSubId) ||
                        TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    missing = "🪑 Masa & Bank için önce Bıçkı Sehpasında Masa Kiti üretmelisin!";
                    return false;

                case InteriorFixtureKind.StoneFireplaceWithChimney:
                    if (ui.TryConsumeItemFromInventory(InventoryItemKind.FireplaceChimneyKit, 0, 1, ignoreSubId: true))
                        return true;
                    int stones = ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true)
                               + ui.CountItemInInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone);
                    int binders = ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true)
                                + ui.CountItemInInventory(InventoryItemKind.LooseDirtClod, 0, ignoreSubId: true);
                    if (stones >= 8 && binders >= 4)
                    {
                        int stoneRem = 8;
                        int takeRough = Mathf.Min(stoneRem, ui.CountItemInInventory(InventoryItemKind.RoughStoneChunk, 0, ignoreSubId: true));
                        if (takeRough > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.RoughStoneChunk, 0, takeRough, ignoreSubId: true)) stoneRem -= takeRough;
                        if (stoneRem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.VoxelBlock, MaterialIdCatalog.Stone, stoneRem);

                        int bindRem = 4;
                        int takeClay = Mathf.Min(bindRem, ui.CountItemInInventory(InventoryItemKind.ClayLump, 0, ignoreSubId: true));
                        if (takeClay > 0 && ui.TryConsumeItemFromInventory(InventoryItemKind.ClayLump, 0, takeClay, ignoreSubId: true)) bindRem -= takeClay;
                        if (bindRem > 0) ui.TryConsumeItemFromInventory(InventoryItemKind.LooseDirtClod, 0, bindRem, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🔥 Taş Şömine & Baca için 1x Şömine Kiti VEYA (8x Kaba Taş [{stones}/8] + 4x Kil/Toprak [{binders}/4]) gerekir!";
                    return false;

                case InteriorFixtureKind.WallTorchSconce:
                default:
                    if (TryConsumeSpecificKit(ui, InventoryItemKind.InteriorFurnitureKit, 0, out placedSubId))
                        return true;
                    int sticks = ui.CountItemInInventory(InventoryItemKind.Stick, 0, ignoreSubId: true)
                               + ui.CountItemInInventory(InventoryItemKind.SplitFirewood, 0, ignoreSubId: true);
                    int fibers = ui.CountItemInInventory(InventoryItemKind.PlantFiber, 0, ignoreSubId: true);
                    if (sticks >= 1 && fibers >= 1)
                    {
                        if (!ui.TryConsumeItemFromInventory(InventoryItemKind.Stick, 0, 1, ignoreSubId: true))
                            ui.TryConsumeItemFromInventory(InventoryItemKind.SplitFirewood, 0, 1, ignoreSubId: true);
                        ui.TryConsumeItemFromInventory(InventoryItemKind.PlantFiber, 0, 1, ignoreSubId: true);
                        return true;
                    }
                    missing = $"🕯️ Duvar Meşalesi için en az 1x Dal ({sticks}/1) + 1x Bitki Lifi ({fibers}/1) gerekir!";
                    return false;
            }
        }

        /// <summary>
        /// Her karede tum sominelerin hava girisini &amp; baca ust cikisini denetler, cekis/O2/bogulma simule eder
        /// ve acik bacadan (veya tikanmissa odanin icine) 0-GC havuzlu 3B duman parcaciklari yayar.
        /// </summary>
        public void StepFireplaceSmokeAndAirflow(
            float dt,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Vector3 windVelocity,
            Material? sharedMat,
            out string? hazardAlert)
        {
            hazardAlert = null;
            float safeDt = Mathf.Clamp(dt, 0f, 0.25f);

            for (int i = 0; i < _fixtures.Count; i++)
            {
                InteriorFixture fx = _fixtures[i];
                if (fx.Kind != InteriorFixtureKind.StoneFireplaceWithChimney) continue;

                Quaternion rotY = Quaternion.Euler(0f, fx.BaseYawDeg, 0f);
                // 1) Ocak onunden hava girisi kontrolu (tikanirsa O2 duser)
                Vector3 intakeProbe = fx.Position + rotY * new Vector3(0f, 0.55f, -0.82f);
                bool hasAirIntake = !IsPointBlockedByWorldOrTimber(intakeProbe, 0.20f, fx.Position.y + 0.15f, rigidTimberBridge, worldChunks);

                // 2) Baca ust borusu + 4 yatay acik cikis penceresi kontrolu (tikanirsa duman geri teper & soner)
                Vector3 flueMouth = fx.Position + new Vector3(0f, fx.ChimneyTopLocalY + 0.16f, 0f);
                bool boreBlocked = IsPointBlockedByWorldOrTimber(flueMouth, 0.16f, fx.Position.y + fx.ChimneyTopLocalY - 0.10f, rigidTimberBridge, worldChunks);
                int openVents = 0;
                if (!boreBlocked)
                {
                    if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3( 0.64f, 0.02f, 0f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                    if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(-0.64f, 0.02f, 0f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                    if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(0f, 0.02f,  0.64f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                    if (!IsPointBlockedByWorldOrTimber(flueMouth + new Vector3(0f, 0.02f, -0.64f), 0.18f, fx.Position.y + fx.ChimneyTopLocalY - 0.05f, rigidTimberBridge, worldChunks)) openVents++;
                }
                bool hasClearExhaust = fx.HasChimney && !boreBlocked && openVents >= 2;

                fx.Combustion = TimberCabinInteriorSystem.StepChimneyCombustion(
                    in fx.Combustion,
                    fx.IsOpenOrLit,
                    hasAirIntake,
                    hasClearExhaust,
                    fx.ChimneyTopLocalY,
                    safeDt);

                if (fx.Combustion.ExtinguishedByChoke != 0 && fx.IsOpenOrLit)
                {
                    fx.IsOpenOrLit = false;
                    if (fx.PointLight != null) fx.PointLight.enabled = false;
                    if (fx.FlameGo != null) fx.FlameGo.SetActive(false);
                    RecomputeThermalState(rigidTimberBridge, fx.Position);
                    hazardAlert = !hasClearExhaust
                        ? "💨 Baca çıkışı tıkalı — duman odaya doldu ve şömine oksijensizlikten söndü!"
                        : "💨 Şömine hava girişi kapatıldığı için ateş boğularak söndü!";
                }

                if (fx.IsOpenOrLit)
                {
                    float flicker = 0.88f + 0.16f * Mathf.Sin(Time.time * 11.5f + fx.Id);
                    float oxyScale = Mathf.Clamp(fx.Combustion.Oxygen01, 0.20f, 1.0f);
                    if (fx.PointLight != null)
                    {
                        fx.PointLight.enabled = true;
                        fx.PointLight.intensity = 3.6f * oxyScale * flicker;
                    }
                    if (fx.FlameGo != null)
                    {
                        fx.FlameGo.SetActive(true);
                        fx.FlameGo.transform.localScale = new Vector3(
                            0.85f + 0.25f * oxyScale,
                            (0.55f + 0.65f * oxyScale) * flicker,
                            0.85f + 0.25f * oxyScale);
                    }

                    fx.SmokeEmitAccum += safeDt;
                    if (fx.SmokeEmitAccum >= 0.22f)
                    {
                        fx.SmokeEmitAccum = 0f;
                        if (hasClearExhaust)
                        {
                            // Gercek acik baca tepesinden ruzgarla suzulup yukselen beyaz/gri duman!
                            Vector3 exitPos = fx.Position + new Vector3(
                                Mathf.Sin(Time.time * 2.7f + fx.Id) * 0.14f,
                                fx.ChimneyTopLocalY + 0.10f,
                                Mathf.Cos(Time.time * 3.1f + fx.Id) * 0.14f);
                            Vector3 vel = new Vector3(
                                windVelocity.x * 0.45f + Mathf.Sin(Time.time * 1.9f) * 0.15f,
                                1.35f + fx.Combustion.StackDraft01 * 0.85f,
                                windVelocity.z * 0.45f + Mathf.Cos(Time.time * 2.3f) * 0.15f);
                            SpawnOrRecycleSmokePuff(exitPos, vel, isDarkIndoor: false, baseScale: 0.28f, maxLife: 2.8f, sharedMat);
                        }
                        else
                        {
                            // Tikanma -> koyu duman ocak agzindan geriye odanin icine yayilir!
                            Vector3 spillPos = fx.Position + rotY * new Vector3(Mathf.Sin(Time.time * 4.0f) * 0.22f, 1.18f, -0.66f);
                            Vector3 vel = rotY * new Vector3(0f, 0.65f, -0.45f);
                            SpawnOrRecycleSmokePuff(spillPos, vel, isDarkIndoor: true, baseScale: 0.34f, maxLife: 2.2f, sharedMat);
                        }
                    }
                }
                else
                {
                    if (fx.FlameGo != null && fx.FlameGo.activeSelf) fx.FlameGo.SetActive(false);
                    if (fx.PointLight != null && fx.PointLight.enabled) fx.PointLight.enabled = false;
                }
            }

            // Aktif duman parcaciklarini adimla (0 GC)
            for (int s = 0; s < _smokePool.Length; s++)
            {
                ref SmokePuffSlot slot = ref _smokePool[s];
                if (!slot.Active || slot.Go == null) continue;
                slot.Age += safeDt;
                if (slot.Age >= slot.MaxLife)
                {
                    slot.Active = false;
                    slot.Go.SetActive(false);
                    continue;
                }
                float t = slot.Age / slot.MaxLife;
                slot.Position += slot.Velocity * safeDt;
                slot.Velocity *= Mathf.Max(0f, 1f - 0.18f * safeDt);
                float grow = slot.BaseScale * (0.65f + t * 2.15f) * (t > 0.72f ? (1f - t) / 0.28f : 1f);
                slot.Go.transform.position = slot.Position;
                slot.Go.transform.Rotate(14f * safeDt, 22f * safeDt, 9f * safeDt, Space.Self);
                slot.Go.transform.localScale = Vector3.one * Mathf.Max(0.05f, grow);
            }
        }

        private static bool IsPointBlockedByWorldOrTimber(
            Vector3 worldPoint,
            float radiusM,
            float minPieceBottomY,
            Stage1RigidTimberBridge? bridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (bridge != null && bridge.IsPointBlockedBySolidTimber(worldPoint, radiusM, minPieceBottomY))
                return true;
            if (worldChunks == null) return false;

            int wx = Mathf.FloorToInt(worldPoint.x);
            int wy = Mathf.FloorToInt(worldPoint.y);
            int wz = Mathf.FloorToInt(worldPoint.z);
            if ((uint)wy >= 256u) return false;
            int cx = wx >> 4;
            int cz = wz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? vox) || vox == null) return false;
            byte matId = VoxelBitUtility.GetMaterialId(vox[(wy << 8) | ((wz & 15) << 4) | (wx & 15)]);
            return matId != MaterialIdCatalog.Air &&
                   matId != MaterialIdCatalog.FiniteWaterSurface &&
                   matId != MaterialIdCatalog.FiniteLavaSurface;
        }

        private void EnsureSmokeAndFlameMeshes()
        {
            if (_cachedLightSmokeMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), MaterialIdCatalog.LimeWashPlaster);
                _cachedLightSmokeMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_ChimneySmokeLight");
            }
            if (_cachedDarkSmokeMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, 0.5f, 0.5f), MaterialIdCatalog.Basalt);
                _cachedDarkSmokeMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_ChimneySmokeDark");
            }
            if (_cachedFlameMesh == null)
            {
                _auxMeshScratch.Clear();
                EmitBox(_auxMeshScratch, new Vector3(-0.22f, 0.0f, -0.14f), new Vector3(0.22f, 0.42f, 0.14f), MaterialIdCatalog.CampfireBlock);
                EmitBox(_auxMeshScratch, new Vector3(-0.12f, 0.36f, -0.09f), new Vector3(0.12f, 0.64f, 0.09f), MaterialIdCatalog.CampfireBlock);
                _cachedFlameMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_auxMeshScratch, "Mesh_FireplaceFlame");
            }
        }

        private void SpawnOrRecycleSmokePuff(
            Vector3 startPos,
            Vector3 velocity,
            bool isDarkIndoor,
            float baseScale,
            float maxLife,
            Material? sharedMat)
        {
            EnsureSmokeAndFlameMeshes();
            int idx = _smokeCursor;
            _smokeCursor = (_smokeCursor + 1) % _smokePool.Length;

            ref SmokePuffSlot slot = ref _smokePool[idx];
            if (slot.Go == null)
            {
                GameObject go = new GameObject($"ChimneySmokePuff_{idx}");
                slot.Go = go;
                slot.Mf = go.AddComponent<MeshFilter>();
                slot.Mr = go.AddComponent<MeshRenderer>();
                if (sharedMat != null) slot.Mr.sharedMaterial = sharedMat;
            }
            slot.Active = true;
            slot.IsDarkIndoorSmoke = isDarkIndoor;
            slot.Age = 0f;
            slot.MaxLife = maxLife;
            slot.Position = startPos;
            slot.Velocity = velocity;
            slot.BaseScale = baseScale;
            if (slot.Mf != null) slot.Mf.sharedMesh = isDarkIndoor ? _cachedDarkSmokeMesh : _cachedLightSmokeMesh;
            if (slot.Mr != null && sharedMat != null && slot.Mr.sharedMaterial == null) slot.Mr.sharedMaterial = sharedMat;
            slot.Go.transform.position = startPos;
            slot.Go.transform.localScale = Vector3.one * (baseScale * 0.65f);
            slot.Go.SetActive(true);
        }

        private static void EmitBox(List<FacetedVoxelTriangle> dst, Vector3 min, Vector3 max, byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(List<FacetedVoxelTriangle> dst, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, byte matId)
        {
            var va = new SysVec3(a.x, a.y, a.z);
            var vb = new SysVec3(b.x, b.y, b.z);
            var vc = new SysVec3(c.x, c.y, c.z);
            var vd = new SysVec3(d.x, d.y, d.z);
            var vn = new SysVec3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, FacetShade = 215, AmbientOcclusion = 255 });
        }
    }
}
#endif
