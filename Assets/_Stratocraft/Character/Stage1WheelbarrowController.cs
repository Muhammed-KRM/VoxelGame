#nullable enable
#if UNITY_5_3_OR_NEWER
using System; using Stratocraft.Contracts.Items;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Materials;
using Stratocraft.Physics.Systems;
using Stratocraft.Voxel.Jobs;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    /// <summary>
    /// Faz 2.4: Zihin Insa Menusuyle muhurlenen fiziksel Ahsap El Arabasi denetleyicisi.
    /// 36 yuvali fiziksel kasa (<see cref="WheelbarrowCargoBuffer"/>), on tekerlek donusu,
    /// arazi egimine uyum ve DEC-01 merkezi '+' isin-AABB etkilesimi saglar.
    /// </summary>
    public sealed class Stage1WheelbarrowController
    {
        private sealed class WheelbarrowRuntimeEntry
        {
            public uint StationId;
            public GameObject RootGo = null!;
            public Transform? FrontWheelPivot;
            public Material? SharedVoxelMat;
            public float WheelRollAngleDeg;
            public float CachedCargoMassKg;
            public readonly WheelbarrowCargoBuffer Cargo = new();
            public readonly MeshFilter[] CargoSlotMfs = new MeshFilter[WheelbarrowCargoBuffer.MaxCapacity];
            public readonly MeshRenderer[] CargoSlotMrs = new MeshRenderer[WheelbarrowCargoBuffer.MaxCapacity];
        }

        private const float MaxInteractReachMeters = 3.15f;
        private const float PushForwardOffsetMeters = 1.35f;
        private const float WheelRadiusMeters = 0.24f;
        private const float WheelAxleLocalZ = 0.58f;
        private const float RearLegLocalZ = -0.36f;
        private const byte DefaultAo = 0xE2;

        // DEC-01: Render edilen gercek mesh sinirlarina siki iki yerel AABB (sifir sisirilmis pay).
        // Tutacaklar: x [-0.30, +0.30], y [0.14, 0.48], z [-0.80, -0.44] (kollar + demiragac kavrama kiliflari).
        // Kasa/Sase/On Tekerlek: x [-0.315, +0.315], y [0.00, 0.48], z [-0.44, +0.82].
        private static readonly Vector3 HandlesLocalCenter = new Vector3(0f, 0.31f, -0.62f);
        private static readonly Vector3 HandlesLocalHalfExtents = new Vector3(0.30f, 0.17f, 0.18f);
        private static readonly Vector3 TubLocalCenter = new Vector3(0f, 0.24f, 0.19f);
        private static readonly Vector3 TubLocalHalfExtents = new Vector3(0.315f, 0.24f, 0.63f);

        public const float CartTareMassKg = 18.0f;
        public const float QuickDumpAutoSortRadiusM = 3.5f;
        public const string LogTagCargo = "[R5-CARGO]";

        private readonly List<WheelbarrowRuntimeEntry> _wheelbarrows = new(4);
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(256);
        private readonly WheelbarrowCargoEntry[] _quickDumpRemainScratch = new WheelbarrowCargoEntry[WheelbarrowCargoBuffer.MaxCapacity];

        private Transform? _wheelbarrowRoot;
        private Mesh? _sharedWheelbarrowBodyMesh;
        private int _activePushedIndex = -1;
        private float _pendingPushStaminaDrain;

        private GUIStyle? _promptBoxStyle;
        private GUIStyle? _promptTextStyle;
        private int _cachedPromptMode = -1;
        private int _cachedPromptCount = -1;
        private int _cachedPromptMassTenths = -1;
        private string _cachedPromptLine1 = string.Empty;

        public bool IsPushingWheelbarrow => _activePushedIndex >= 0;
        public int ActivePushedIndex => _activePushedIndex;
        public float CurrentPushMoveInputScale { get; private set; } = 1.0f;
        public float TotalCargoMassKg { get; private set; }
        public float CurrentPushStaminaDrainPerSec { get; private set; }

        public float ConsumePendingPushStaminaDrain()
        {
            float drain = _pendingPushStaminaDrain;
            _pendingPushStaminaDrain = 0f;
            return drain;
        }

        public float GetWheelbarrowTotalMassKg(int index)
        {
            if ((uint)index >= (uint)_wheelbarrows.Count) return 0f;
            return CartTareMassKg + _wheelbarrows[index].CachedCargoMassKg;
        }

        public static bool IsStorableInWheelbarrow(InventoryItemKind kind) => kind switch
        {
            InventoryItemKind.LooseDirtClod => true,
            InventoryItemKind.SandPile => true,
            InventoryItemKind.ClayLump => true,
            InventoryItemKind.RoughStoneChunk => true,
            InventoryItemKind.OreChunk => true,
            InventoryItemKind.RoastedOreChunk => true,
            InventoryItemKind.CrushedOrePowder => true,
            InventoryItemKind.SplitFirewood => true,
            InventoryItemKind.Stick => true,
            InventoryItemKind.CharcoalChunk => true,
            InventoryItemKind.LeafPile => true,
            InventoryItemKind.PlantFiber => true,
            InventoryItemKind.ClayTuyerePipe => true,
            InventoryItemKind.ClayCruciblePot => true,
            InventoryItemKind.IronBloomSponge => true,
            InventoryItemKind.WroughtIronBar => true,
            InventoryItemKind.MetalIngot => true,
            InventoryItemKind.SlagShard => true,
            InventoryItemKind.RawHide => true,
            InventoryItemKind.FlintStone => true,
            InventoryItemKind.TimberPlank => true,
            InventoryItemKind.LimestoneChunk => true,
            InventoryItemKind.CobMudBall => true,
            InventoryItemKind.QuicklimePowder => true,
            InventoryItemKind.SlakedLimePaste => true,
            InventoryItemKind.WoodenStake => true,
            InventoryItemKind.FreshConcreteBucket => true,
            InventoryItemKind.MortarBucket => true,
            InventoryItemKind.FiredBrick => true,
            InventoryItemKind.AshlarBlock => true,
            InventoryItemKind.AdobeBrick => true,
            InventoryItemKind.RoofTile => true,
            InventoryItemKind.WoodShingle => true,
            InventoryItemKind.PortlandCementBag => true,
            InventoryItemKind.SteelRebarBundle => true,
            InventoryItemKind.TimberFormworkBoard => true,
            InventoryItemKind.WoodenArchCentering => true,
            InventoryItemKind.SlidingEarthFormwork => true,
            InventoryItemKind.TimberWedgeShoringProp => true,
            InventoryItemKind.SteelHBeamColumn => true,
            InventoryItemKind.SteelGuyWireBrace => true,
            InventoryItemKind.SteelXBraceAndDeck => true,
            InventoryItemKind.SteelAnchorBoltSet => true,
            InventoryItemKind.ChinkingMossClay => true,
            InventoryItemKind.RammedEarthMixBucket => true,
            InventoryItemKind.TimberBeam => true,
            InventoryItemKind.LogDebarked => true,
            InventoryItemKind.GlassPane => true,
            InventoryItemKind.StrawShippingCrate => true,
            InventoryItemKind.PozzolanaVolcanicAsh => true,
            InventoryItemKind.CrushedGravelAggregate => true,
            InventoryItemKind.CementClinkerNodule => true,
            InventoryItemKind.GrobetonLevelingBucket => true,
            InventoryItemKind.RomanPozzolanaConcreteBucket => true,
            InventoryItemKind.HydraulicResonanceConcreteBucket => true,
            _ => false
        };

        /// <summary>
        /// [B] Tarif kitabi 3B onizlemesi icin el arabasinin gercek oyun ici govde + tekerlek modelini
        /// (yerel matrisleriyle) disari verir. Sahneye nesne eklemez, simulasyona kayit yapmaz.
        /// </summary>
        public void AppendRecipePreviewParts(List<(Mesh mesh, Matrix4x4 local)> outParts)
        {
            EnsureRootAndSharedMesh();
            if (_sharedWheelbarrowBodyMesh != null)
            {
                outParts.Add((_sharedWheelbarrowBodyMesh, Matrix4x4.identity));
            }

            PhysicalItemShapeDna wheelDna = PhysicalItemShapeDna.CreateNatural(0x57484C31u);
            Mesh wheelMesh = PhysicalItemMeshFactory.GetOrCreateMesh(PhysicalItemArchetype.WoodenWheel, 0, in wheelDna, out _);
            const float wheelModelScale = WheelRadiusMeters / 0.204f;
            outParts.Add((wheelMesh, Matrix4x4.TRS(
                new Vector3(0f, WheelRadiusMeters, WheelAxleLocalZ),
                Quaternion.identity,
                new Vector3(wheelModelScale, wheelModelScale, wheelModelScale))));
        }

        public void RegisterWheelbarrowStation(
            uint stationId,
            in MindValidationResult res,
            WorldLooseBuildSystem looseBuildSystem,
            Material? sharedVoxelMat)
        {
            looseBuildSystem.RemoveAndDestroyStationParts(stationId);
            EnsureRootAndSharedMesh();

            Vector3 spawnPos = new Vector3(res.ClusterCenter.X, res.ClusterBaseY, res.ClusterCenter.Z);
            GameObject rootGo = new GameObject($"PhysicalWheelbarrow_{stationId}");
            if (_wheelbarrowRoot != null)
            {
                rootGo.transform.SetParent(_wheelbarrowRoot, false);
            }
            rootGo.transform.position = spawnPos;
            rootGo.transform.rotation = Quaternion.identity;

            // Govde (egimli ahsap tekne, yan korkuluklar, arka tutacaklar, destek ayaklari)
            GameObject bodyGo = new GameObject("Wheelbarrow_WoodenBody");
            bodyGo.transform.SetParent(rootGo.transform, false);
            MeshFilter bodyMf = bodyGo.AddComponent<MeshFilter>();
            bodyMf.sharedMesh = _sharedWheelbarrowBodyMesh;
            MeshRenderer bodyMr = bodyGo.AddComponent<MeshRenderer>();
            if (sharedVoxelMat != null)
            {
                bodyMr.sharedMaterial = sharedVoxelMat;
            }
            BoxCollider bodyCol = bodyGo.AddComponent<BoxCollider>();
            bodyCol.center = TubLocalCenter;
            bodyCol.size = TubLocalHalfExtents * 2f;

            // On Tekerlek Pivoti (X ekseninde puruzsuz doner)
            GameObject wheelPivotGo = new GameObject("FrontWheelPivot");
            wheelPivotGo.transform.SetParent(rootGo.transform, false);
            wheelPivotGo.transform.localPosition = new Vector3(0f, WheelRadiusMeters, WheelAxleLocalZ);
            wheelPivotGo.transform.localRotation = Quaternion.identity;

            PhysicalItemShapeDna wheelDna = PhysicalItemShapeDna.CreateNatural(0x57484C31u ^ stationId);
            Mesh wheelMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                PhysicalItemArchetype.WoodenWheel, 0, in wheelDna, out _);

            GameObject wheelVisGo = new GameObject("WoodenWheelVisual");
            wheelVisGo.transform.SetParent(wheelPivotGo.transform, false);
            wheelVisGo.transform.localPosition = Vector3.zero;
            wheelVisGo.transform.localRotation = Quaternion.identity;
            const float wheelModelScale = WheelRadiusMeters / 0.204f;
            wheelVisGo.transform.localScale = new Vector3(wheelModelScale, wheelModelScale, wheelModelScale);

            MeshFilter wheelMf = wheelVisGo.AddComponent<MeshFilter>();
            wheelMf.sharedMesh = wheelMesh;
            MeshRenderer wheelMr = wheelVisGo.AddComponent<MeshRenderer>();
            if (sharedVoxelMat != null)
            {
                wheelMr.sharedMaterial = sharedVoxelMat;
            }

            var entry = new WheelbarrowRuntimeEntry
            {
                StationId = stationId,
                RootGo = rootGo,
                FrontWheelPivot = wheelPivotGo.transform,
                SharedVoxelMat = sharedVoxelMat
            };

            // 36 adet onceden ayrilmis pasif kasa yuvasi (CargoSlot_0..35)
            for (int i = 0; i < WheelbarrowCargoBuffer.MaxCapacity; i++)
            {
                WheelbarrowCargoBuffer.ComputeBedSlotLocalPose(i, out SysVec3 localPos, out float yawDeg);

                GameObject slotGo = new GameObject($"CargoSlot_{i}");
                slotGo.transform.SetParent(rootGo.transform, false);
                slotGo.transform.localPosition = new Vector3(localPos.X, localPos.Y, localPos.Z);
                slotGo.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

                MeshFilter slotMf = slotGo.AddComponent<MeshFilter>();
                MeshRenderer slotMr = slotGo.AddComponent<MeshRenderer>();
                if (sharedVoxelMat != null)
                {
                    slotMr.sharedMaterial = sharedVoxelMat;
                }
                slotMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                slotGo.SetActive(false);
                entry.CargoSlotMfs[i] = slotMf;
                entry.CargoSlotMrs[i] = slotMr;
            }

            _wheelbarrows.Add(entry);
        }

        public bool HasAimedWheelbarrow(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            out int index,
            out bool aimingHandles)
        {
            index = -1;
            aimingHandles = false;
            // DEC-01: Sifir duzlem/koni/silindir (0.82m) tahmini!
            // Yalnizca merkezi '+' isini ile iki siki yerel AABB (Tutacaklar + Kasa/Sase) kesisimi ve duvar/kapi okluzyon kilidi.
            if (_wheelbarrows.Count == 0 || cam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(MaxInteractReachMeters, 0.02f);
            float broadSq = (MaxInteractReachMeters + 1.2f) * (MaxInteractReachMeters + 1.2f);

            for (int i = 0; i < _wheelbarrows.Count; i++)
            {
                WheelbarrowRuntimeEntry e = _wheelbarrows[i];
                if (e.RootGo == null) continue;

                Transform tr = e.RootGo.transform;
                if ((tr.position - ray.origin).sqrMagnitude > broadSq) continue;

                bool hitHandles = SingleCrosshairRaycaster.TryIntersectRayLocalAabb(
                    ray,
                    tr,
                    HandlesLocalCenter,
                    HandlesLocalHalfExtents,
                    bestDist,
                    out float handlesT,
                    out _);

                bool hitTub = SingleCrosshairRaycaster.TryIntersectRayLocalAabb(
                    ray,
                    tr,
                    TubLocalCenter,
                    TubLocalHalfExtents,
                    bestDist,
                    out float tubT,
                    out _);

                if (!hitHandles && !hitTub) continue;

                bool handlesWins = hitHandles && (!hitTub || handlesT <= tubT);
                float hitDist = handlesWins ? handlesT : tubT;
                if (index < 0 || hitDist < bestDist)
                {
                    bestDist = hitDist;
                    index = i;
                    aimingHandles = handlesWins;
                }
            }

            return index >= 0;
        }

        public bool TryHandleInteractKeyE(
            UnityEngine.Camera? cam,
            Transform playerTransform,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Stage1TimberSiteRigController? siteRigCtrl = null,
            bool shiftHeld = false)
        {
            if (_activePushedIndex >= 0)
            {
                if (shiftHeld && siteRigCtrl != null)
                {
                    if (TryQuickDumpAutoSortToNearbyPiles(siteRigCtrl, playerTransform.position, cam, miningCtrl, out int dumped) &&
                        dumped > 0)
                    {
                        return true;
                    }
                    miningCtrl.LastFeedbackText =
                        "⚠️ [Shift+E] Boşaltma başarısız: 3.5 m içinde uygun ve boş şantiye paleti/teknesi bulunamadı (El arabası bırakılmadı).";
                    return true;
                }

                ReleaseActivePush(miningCtrl);
                return true;
            }

            if (!HasAimedWheelbarrow(cam, playerTransform.position, out int idx, out bool aimingHandles))
            {
                return false;
            }

            if (shiftHeld && siteRigCtrl != null)
            {
                if (TryQuickDumpAutoSortToNearbyPiles(siteRigCtrl, playerTransform.position, cam, miningCtrl, out int dumped) &&
                    dumped > 0)
                {
                    return true;
                }
                miningCtrl.LastFeedbackText =
                    "⚠️ [Shift+E] Boşaltma başarısız: 3.5 m içinde uygun ve boş şantiye paleti/teknesi bulunamadı (El arabası bırakılmadı).";
                return true;
            }

            WheelbarrowRuntimeEntry entry = _wheelbarrows[idx];
            bool hasActivePhysicalCarry =
                holsterCtrl.PhysicalCarry.IsCarrying ||
                holsterCtrl.CarryCore.IsCarryingShoulderLog ||
                holsterCtrl.CarryCore.IsCarryingBrickHod;

            // Alan 6 P0 (DEC-02 x El Arabasi): Elde fiziksel yuk varken kasaya [E] ile dogrudan yukleme yapilir;
            // tutacaklara [E] ile kavramak reddedilir (Alan 6 P1 el kilidi).
            if (hasActivePhysicalCarry)
            {
                if (!aimingHandles)
                {
                    TryLoadFromPhysicalCarry(
                        entry,
                        holsterCtrl,
                        miningCtrl,
                        combatBridge,
                        entry.SharedVoxelMat,
                        loadAll: true);
                    return true;
                }

                miningCtrl.LastFeedbackText =
                    "⚠️ Önce [G] ile elinizdeki yükü bırakın (veya kasaya bakıp [E]/[Sağ Tık] ile yükleyin).";
                return true;
            }

            if (!aimingHandles && !entry.Cargo.IsEmpty)
            {
                if (!entry.Cargo.TryPop(out WheelbarrowCargoEntry popped))
                {
                    return false;
                }

                entry.CargoSlotMfs[entry.Cargo.Count].gameObject.SetActive(false);
                RecomputeCargoMassKg(entry);

                InventoryItemKind poppedKind = (InventoryItemKind)popped.ItemKindByte;
                byte poppedSubId = popped.IsSolidifiedExpired != 0 ? (byte)1 : popped.SubId;
                bool added = holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                    poppedKind, poppedSubId, 1, miningCtrl, popped.ShapeDna);

                if (!added)
                {
                    Vector3 dropPos = entry.RootGo != null
                        ? entry.RootGo.transform.position + new Vector3(0f, 0.55f, 0f)
                        : playerTransform.position + new Vector3(0f, 0.55f, 0f);
                    miningCtrl.SpawnPhysicalWorldItem(
                        dropPos, poppedKind, poppedSubId, 1, popped.ShapeDna, entry.SharedVoxelMat);
                }

                holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);

                var tempSlot = new VisualInventorySlot
                {
                    Kind = poppedKind,
                    SubId = poppedSubId,
                    Count = 1,
                    ShapeDna = popped.ShapeDna
                };
                string itemLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in tempSlot, combatBridge);

                miningCtrl.LastFeedbackText = added
                    ? $"🛞 El Arabasından alındı: +1 {itemLabel} (Kasa: {entry.Cargo.Count}/{WheelbarrowCargoBuffer.MaxCapacity})"
                    : $"⚠️ Çanta dolu! {itemLabel} El Arabasından çıkarılıp yere bırakıldı (Kasa: {entry.Cargo.Count}/{WheelbarrowCargoBuffer.MaxCapacity}).";
                return true;
            }

            _activePushedIndex = idx;
            RecomputeCargoMassKg(entry);
            TotalCargoMassKg = CartTareMassKg + entry.CachedCargoMassKg;
            CurrentPushMoveInputScale = ComputePushInputScaleAndStamina(
                TotalCargoMassKg, 0f, holsterCtrl.IsCreativeMode, out float stamRate);
            CurrentPushStaminaDrainPerSec = stamRate;
            holsterCtrl.HolsterMachine.RequestSheatheToEmptyHands();
            miningCtrl.LastFeedbackText =
                $"🛞 El Arabası tutacaklarından kavrandı ({TotalCargoMassKg:F0} kg)! ([WASD] Sür | [Shift+E] Yığınlara Boşalt | [E / ESC] Park Et | Yüklü: {entry.Cargo.Count}/{WheelbarrowCargoBuffer.MaxCapacity})";
            return true;
        }

        /// <summary>
        /// Faz R5.2: El arabasindaki tugla/tas/harc/kereste/cimento/hafriyat yuklerini 3.5 m yaricaptaki
        /// eslesen aktif <see cref="SiteMaterialPileRecord"/> yiginlarina otomatik tasnif ederek bosaltir (0-GC).
        /// </summary>
        public bool TryQuickDumpAutoSortToNearbyPiles(
            Stage1TimberSiteRigController? siteRigCtrl,
            Vector3 playerPos,
            UnityEngine.Camera? cam,
            Stage1MatterCrystalAndMiningController miningCtrl,
            out int transferredCount,
            float maxRadiusM = QuickDumpAutoSortRadiusM)
        {
            transferredCount = 0;
            if (siteRigCtrl == null || _wheelbarrows.Count == 0) return false;

            int idx = _activePushedIndex;
            if (idx < 0)
            {
                if (!HasAimedWheelbarrow(cam, playerPos, out idx, out _))
                {
                    return false;
                }
            }
            if ((uint)idx >= (uint)_wheelbarrows.Count) return false;

            WheelbarrowRuntimeEntry entry = _wheelbarrows[idx];
            if (entry.RootGo == null || entry.Cargo.IsEmpty) return false;

            Vector3 wbPos = entry.RootGo.transform.position;
            SysVec3 wbSys = new SysVec3(wbPos.x, wbPos.y, wbPos.z);
            float safeRadius = Mathf.Max(0.5f, maxRadiusM);
            float rSq = safeRadius * safeRadius;

            int originalCount = entry.Cargo.Count;
            int remainCount = 0;
            int skippedSolidifiedCount = 0;
            int skippedWetBrickCount = 0;
            ReadOnlySpan<SiteMaterialPileRecord> piles = siteRigCtrl.StationsAndPiles.SitePilesSpan;

            for (int i = 0; i < originalCount; i++)
            {
                WheelbarrowCargoEntry item = entry.Cargo.GetAt(i);
                InventoryItemKind kind = (InventoryItemKind)item.ItemKindByte;
                bool deposited = false;

                // Alan 6 / P1: Donmus (IsSolidifiedExpired != 0) beton kovalari asla taze beton/malzeme yiginina bosaltilmaz!
                if (item.IsSolidifiedExpired != 0)
                {
                    skippedSolidifiedCount++;
                }
                // Alan C.5 (Q-C6): Hizli bosaltma kuru filtresi — nemi > %8 olan islak tugla/kerpic/kiremit kuru palete dokulmez!
                else if ((kind == InventoryItemKind.AdobeBrick ||
                          kind == InventoryItemKind.FiredBrick ||
                          kind == InventoryItemKind.RoofTile) &&
                         item.Moisture01 > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01)
                {
                    skippedWetBrickCount++;
                }
                else if (TryMapItemKindToSitePileKind(kind, out SiteMaterialPileKind targetPileKind))
                {
                    byte incomingMat = ResolveWheelbarrowItemPileMaterialId(kind);
                    uint bestPileId = 0u;
                    float bestDistSq = float.MaxValue;
                    for (int p = 0; p < piles.Length; p++)
                    {
                        ref readonly SiteMaterialPileRecord pile = ref piles[p];
                        if (!pile.IsActive || pile.Kind != targetPileKind || pile.CurrentCount >= pile.MaxCapacity)
                        {
                            continue;
                        }
                        // Alan 6 P1: Bos palet (CurrentCount == 0) veya birebir MaterialId eslesmesi zorunlu!
                        bool isEmptyPallet = pile.CurrentCount == 0;
                        bool exactMaterialMatch = incomingMat != MaterialIdCatalog.Air && pile.MaterialId == incomingMat;
                        if (!isEmptyPallet && !exactMaterialMatch)
                        {
                            continue;
                        }
                        float dSq = SysVec3.DistanceSquared(wbSys, pile.Position);
                        if (dSq <= rSq && dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPileId = pile.Id;
                        }
                    }

                    if (bestPileId != 0u && siteRigCtrl.StationsAndPiles.BulkDepositIntoPile(bestPileId, 1, incomingMat) > 0)
                    {
                        transferredCount++;
                        deposited = true;
                        piles = siteRigCtrl.StationsAndPiles.SitePilesSpan;
                    }
                }

                if (!deposited && remainCount < _quickDumpRemainScratch.Length)
                {
                    _quickDumpRemainScratch[remainCount++] = item;
                }
            }

            if (transferredCount <= 0)
            {
                if (skippedSolidifiedCount > 0)
                {
                    miningCtrl.LastFeedbackText =
                        $"⚠️ [Shift+E] {skippedSolidifiedCount} donmuş beton kovası taze yığına boşaltılamaz! [E] ile tek tek alıp Taşçı Keskisiyle kurtarın.";
                }
                else if (skippedWetBrickCount > 0)
                {
                    miningCtrl.LastFeedbackText =
                        $"⚠️ [Shift+E] Islak tuğlalar kuru palete karışmaz! ({skippedWetBrickCount} ıslak >%8 nem arabada kaldı)";
                }
                return false;
            }

            entry.Cargo.Clear();
            for (int i = 0; i < WheelbarrowCargoBuffer.MaxCapacity; i++)
            {
                if (entry.CargoSlotMfs[i] != null)
                {
                    entry.CargoSlotMfs[i].gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < remainCount; i++)
            {
                WheelbarrowCargoEntry rem = _quickDumpRemainScratch[i];
                if (!entry.Cargo.TryPush(rem.ItemKindByte, rem.SubId, in rem.ShapeDna))
                {
                    break;
                }
                int slotIdx = entry.Cargo.Count - 1;
                if (rem.Moisture01 > 0f)
                {
                    entry.Cargo.TrySetMoisture(slotIdx, rem.Moisture01);
                }
                // P1 fix: Kalan beton kovalarinin kismi Pot-Life sayacini ve donma bayragini koru!
                if (rem.ConcreteMixKind != 0 || rem.IsSolidifiedExpired != 0 || rem.PotLifeRemainingSec > 0f)
                {
                    entry.Cargo.TrySetConcretePotLife(
                        slotIdx,
                        rem.ConcreteMixKind,
                        rem.PotLifeRemainingSec,
                        rem.IsSolidifiedExpired);
                }
                PhysicalItemArchetype arch = VisualInventorySlot.MapToPhysicalArchetype((InventoryItemKind)rem.ItemKindByte, rem.SubId);
                if (arch == PhysicalItemArchetype.None) arch = PhysicalItemArchetype.RoughStone;
                Mesh slotMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, rem.SubId, in rem.ShapeDna, out Vector3 natScale);
                Vector3 groundScale = PhysicalItemMeshFactory.GetWorldGroundScale(arch, natScale);
                MeshFilter mf = entry.CargoSlotMfs[slotIdx];
                mf.sharedMesh = slotMesh;
                mf.transform.localScale = groundScale * 0.52f;
                if (entry.SharedVoxelMat != null)
                {
                    entry.CargoSlotMrs[slotIdx].sharedMaterial = entry.SharedVoxelMat;
                }
                mf.gameObject.SetActive(true);
            }

            RecomputeCargoMassKg(entry);
            if (_activePushedIndex == idx)
            {
                TotalCargoMassKg = CartTareMassKg + entry.CachedCargoMassKg;
            }

            siteRigCtrl.RefreshAllDirtySitePileVisuals(entry.SharedVoxelMat);

            float totalMassNow = CartTareMassKg + entry.CachedCargoMassKg;
            RevisionDiagnosticLogger.LogEvent(
                LogTagCargo,
                nameof(TryQuickDumpAutoSortToNearbyPiles),
                $"stationId={entry.StationId} dumped={transferredCount} skippedSolidified={skippedSolidifiedCount} remaining={entry.Cargo.Count} totalMassKg={totalMassNow:F1} radiusM={safeRadius:F1}");

            string solidifiedSuffix = skippedSolidifiedCount > 0
                ? $" | ⚠️ {skippedSolidifiedCount} donmuş beton kovası atlandı"
                : string.Empty;
            string wetSuffix = skippedWetBrickCount > 0
                ? $" | 💧 {skippedWetBrickCount} ıslak tuğla (>%8) arabada kaldı"
                : string.Empty;
            miningCtrl.LastFeedbackText = entry.Cargo.IsEmpty
                ? $"🛞 [Shift+E] Hızlı Tasnif: {transferredCount} parça yakındaki şantiye yığınlarına aktarıldı (Kasa boş)."
                : $"🛞 [Shift+E] Hızlı Tasnif: {transferredCount} parça yığınlara aktarıldı (Kasada kalan: {entry.Cargo.Count}, {totalMassNow:F0} kg{solidifiedSuffix}{wetSuffix}).";
            return true;
        }

        /// <summary>
        /// Alan C.8 (Q-C10): Karisik el arabasindan Sahra Tugla Ocagina kuru ([E]) veya zorla islak ([Shift+E]) aktarim.
        /// Anlik aktarım — 5s LockedByPlayerId kilidi YOK!
        /// </summary>
        public bool TryTransferBricksFromWheelbarrowToClampKiln(
            int wheelbarrowIndex,
            uint kilnId,
            bool shiftHeld,
            Stage1TimberSiteRigController siteRigCtrl,
            out int transferredCount,
            out int wetRemainingCount,
            out string feedback)
        {
            transferredCount = 0;
            wetRemainingCount = 0;
            feedback = string.Empty;
            if ((uint)wheelbarrowIndex >= (uint)_wheelbarrows.Count || siteRigCtrl == null)
                return false;

            WheelbarrowRuntimeEntry entry = _wheelbarrows[wheelbarrowIndex];
            if (entry.Cargo.IsEmpty) return false;

            int originalCount = entry.Cargo.Count;
            int remainCount = 0;
            int wetLoaded = 0;

            for (int i = 0; i < originalCount; i++)
            {
                WheelbarrowCargoEntry item = entry.Cargo.GetAt(i);
                InventoryItemKind kind = (InventoryItemKind)item.ItemKindByte;
                bool isKilnBrick = kind == InventoryItemKind.AdobeBrick || kind == InventoryItemKind.FiredBrick || kind == InventoryItemKind.RoofTile;
                bool isWet = item.Moisture01 > BrickAndCeramicProcessCore.KilnSafeMoistureThreshold01;

                if (isKilnBrick && (!isWet || shiftHeld))
                {
                    bool isTile = kind == InventoryItemKind.RoofTile;
                    if (siteRigCtrl.StationsAndPiles.TryLoadCarriedBrickIntoClampKiln(
                            kilnId,
                            brickCount: 1,
                            batchMoisture01: item.Moisture01 > 0f ? item.Moisture01 : BrickAndCeramicProcessCore.DryTargetMoistureBrickTile01,
                            isTileBatch: isTile,
                            confirmWetLoadOverride: shiftHeld,
                            out int loaded,
                            out _,
                            out _))
                    {
                        transferredCount += loaded;
                        if (isWet) wetLoaded += loaded;
                        continue;
                    }
                }

                if (isKilnBrick && isWet) wetRemainingCount++;
                if (remainCount < _quickDumpRemainScratch.Length)
                {
                    _quickDumpRemainScratch[remainCount++] = item;
                }
            }

            if (transferredCount <= 0)
            {
                feedback = wetRemainingCount > 0
                    ? "🔒 Yalnızca ıslak tuğla var (>%8) — kurut veya [Shift+E] zorla yükle!"
                    : "⚠️ Ocağa aktarılabilecek uygun tuğla/kiremit yok!";
                return false;
            }

            entry.Cargo.Clear();
            for (int i = 0; i < WheelbarrowCargoBuffer.MaxCapacity; i++)
            {
                if (entry.CargoSlotMfs[i] != null) entry.CargoSlotMfs[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < remainCount; i++)
            {
                WheelbarrowCargoEntry rem = _quickDumpRemainScratch[i];
                if (!entry.Cargo.TryPush(rem.ItemKindByte, rem.SubId, in rem.ShapeDna)) break;
                int slotIdx = entry.Cargo.Count - 1;
                if (rem.Moisture01 > 0f) entry.Cargo.TrySetMoisture(slotIdx, rem.Moisture01);
                if (rem.ConcreteMixKind != 0 || rem.IsSolidifiedExpired != 0 || rem.PotLifeRemainingSec > 0f)
                    entry.Cargo.TrySetConcretePotLife(slotIdx, rem.ConcreteMixKind, rem.PotLifeRemainingSec, rem.IsSolidifiedExpired);
                if (entry.CargoSlotMfs[slotIdx] != null) entry.CargoSlotMfs[slotIdx].gameObject.SetActive(true);
            }
            RecomputeCargoMassKg(entry);

            feedback = wetLoaded > 0
                ? $"⚠️ ZORLA YÜKLENDİ: {wetLoaded}× ıslak tuğla (>%8)! (Toplam aktarılan: {transferredCount})"
                : $"🛞 +{transferredCount}× kuru tuğla yüklendi (arabada {wetRemainingCount} ıslak kaldı)";
            return true;
        }

        private static bool TryResolveConcreteBucketMix(InventoryItemKind kind, out ConcreteMixKind mix)
        {
            switch (kind)
            {
                case InventoryItemKind.FreshConcreteBucket:
                    mix = ConcreteMixKind.StructuralC25;
                    return true;
                case InventoryItemKind.GrobetonLevelingBucket:
                    mix = ConcreteMixKind.Grobeton;
                    return true;
                case InventoryItemKind.RomanPozzolanaConcreteBucket:
                    mix = ConcreteMixKind.RomanPozzolana;
                    return true;
                case InventoryItemKind.HydraulicResonanceConcreteBucket:
                    mix = ConcreteMixKind.HydraulicResonanceC40;
                    return true;
                default:
                    mix = ConcreteMixKind.None;
                    return false;
            }
        }

        public static bool TryMapItemKindToSitePileKind(InventoryItemKind kind, out SiteMaterialPileKind pileKind)
        {
            switch (kind)
            {
                case InventoryItemKind.FiredBrick:
                case InventoryItemKind.AshlarBlock:
                case InventoryItemKind.AdobeBrick:
                case InventoryItemKind.RoughStoneChunk:
                case InventoryItemKind.LimestoneChunk:
                case InventoryItemKind.RoofTile:
                    pileKind = SiteMaterialPileKind.StoneBrickPallet;
                    return true;
                case InventoryItemKind.MortarBucket:
                case InventoryItemKind.SlakedLimePaste:
                case InventoryItemKind.CobMudBall:
                case InventoryItemKind.RammedEarthMixBucket:
                    pileKind = SiteMaterialPileKind.MortarTrough;
                    return true;
                case InventoryItemKind.TimberPlank:
                case InventoryItemKind.TimberBeam:
                case InventoryItemKind.TimberFormworkBoard:
                case InventoryItemKind.WoodenArchCentering:
                case InventoryItemKind.SlidingEarthFormwork:
                case InventoryItemKind.TimberWedgeShoringProp:
                case InventoryItemKind.WoodenStake:
                case InventoryItemKind.WoodShingle:
                case InventoryItemKind.SplitFirewood:
                case InventoryItemKind.Stick:
                    pileKind = SiteMaterialPileKind.TimberStack;
                    return true;
                case InventoryItemKind.LogDebarked:
                    pileKind = SiteMaterialPileKind.LogStack;
                    return true;
                case InventoryItemKind.SteelRebarBundle:
                case InventoryItemKind.SteelHBeamColumn:
                case InventoryItemKind.SteelGuyWireBrace:
                case InventoryItemKind.SteelXBraceAndDeck:
                case InventoryItemKind.SteelAnchorBoltSet:
                case InventoryItemKind.WroughtIronBar:
                case InventoryItemKind.MetalIngot:
                    pileKind = SiteMaterialPileKind.SteelAndRebarRack;
                    return true;
                case InventoryItemKind.PortlandCementBag:
                case InventoryItemKind.QuicklimePowder:
                case InventoryItemKind.PozzolanaVolcanicAsh:
                case InventoryItemKind.CementClinkerNodule:
                    pileKind = SiteMaterialPileKind.CementAndLimeStack;
                    return true;
                case InventoryItemKind.FreshConcreteBucket:
                case InventoryItemKind.GrobetonLevelingBucket:
                case InventoryItemKind.RomanPozzolanaConcreteBucket:
                case InventoryItemKind.HydraulicResonanceConcreteBucket:
                    pileKind = SiteMaterialPileKind.ConcreteMixingTrough;
                    return true;
                case InventoryItemKind.LooseDirtClod:
                case InventoryItemKind.SandPile:
                case InventoryItemKind.ClayLump:
                case InventoryItemKind.CrushedGravelAggregate:
                case InventoryItemKind.SlagShard:
                    pileKind = SiteMaterialPileKind.SpoilPile;
                    return true;
                default:
                    pileKind = default;
                    return false;
            }
        }

        /// <summary>
        /// Alan 6 P1: El arabasi Quick-Dump sirasinda malzeme karismasini onlemek icin her esyayi
        /// birebir MaterialIdCatalog kimligiyle eslestirir.
        /// </summary>
        public static byte ResolveWheelbarrowItemPileMaterialId(InventoryItemKind kind)
        {
            byte mapped = SiteStationAndPileRegistry.MapCarryItemToSitePileMaterialId((ushort)kind);
            if (mapped != MaterialIdCatalog.Air)
            {
                return mapped;
            }

            return kind switch
            {
                InventoryItemKind.LooseDirtClod => MaterialIdCatalog.Dirt,
                InventoryItemKind.SandPile => MaterialIdCatalog.Sand,
                InventoryItemKind.ClayLump => MaterialIdCatalog.Clay,
                InventoryItemKind.CrushedGravelAggregate => MaterialIdCatalog.Gravel,
                InventoryItemKind.FreshConcreteBucket or
                InventoryItemKind.GrobetonLevelingBucket or
                InventoryItemKind.RomanPozzolanaConcreteBucket or
                InventoryItemKind.HydraulicResonanceConcreteBucket => MaterialIdCatalog.WetPortlandConcrete,
                InventoryItemKind.MortarBucket or
                InventoryItemKind.SlakedLimePaste => MaterialIdCatalog.LimeWashPlaster,
                InventoryItemKind.CobMudBall => MaterialIdCatalog.CobMudBrick,
                InventoryItemKind.RammedEarthMixBucket => MaterialIdCatalog.RammedEarthCompacted,
                InventoryItemKind.SteelRebarBundle => MaterialIdCatalog.SteelRebarMesh,
                InventoryItemKind.SteelHBeamColumn => MaterialIdCatalog.StructuralSteelHBeam,
                InventoryItemKind.SteelXBraceAndDeck => MaterialIdCatalog.CorrugatedSteelDeck,
                InventoryItemKind.SteelGuyWireBrace or
                InventoryItemKind.SteelAnchorBoltSet or
                InventoryItemKind.WroughtIronBar or
                InventoryItemKind.MetalIngot => MaterialIdCatalog.Steel,
                InventoryItemKind.WoodShingle => MaterialIdCatalog.TimberShingleRoof,
                InventoryItemKind.TimberWedgeShoringProp or
                InventoryItemKind.WoodenArchCentering or
                InventoryItemKind.SlidingEarthFormwork => MaterialIdCatalog.FormworkTimberBoard,
                InventoryItemKind.QuicklimePowder => MaterialIdCatalog.CrushedLimeAggregate,
                _ => MaterialIdCatalog.Air
            };
        }

        /// <summary>
        /// Kismi Pot-Life suresi veya donmus durumu (subId=1 / IsSolidifiedExpired=1) olan bir beton kovasini
        /// suresini sifirlamadan dogrudan hedef el arabasi kasasina yerlestirir.
        /// </summary>
        public bool TryLoadConcreteBucketWithPotLife(
            int wheelbarrowIndex,
            InventoryItemKind itemKind,
            byte subId,
            in PhysicalItemShapeDna dna,
            float remainingPotLifeSec,
            byte isSolidifiedExpired,
            Material? sharedVoxelMat)
        {
            if ((uint)wheelbarrowIndex >= (uint)_wheelbarrows.Count) return false;
            if (!TryResolveConcreteBucketMix(itemKind, out ConcreteMixKind carryMix)) return false;

            WheelbarrowRuntimeEntry entry = _wheelbarrows[wheelbarrowIndex];
            if (entry.Cargo.IsFull) return false;

            bool solidified = isSolidifiedExpired != 0 || subId == 1 || remainingPotLifeSec <= 0f;
            byte effectiveSubId = solidified ? (byte)1 : subId;
            float clampedRemaining = solidified
                ? 0f
                : Mathf.Clamp(remainingPotLifeSec, 0f, ConcreteMixConstants.GetPotLifeSeconds(carryMix));

            int slotIdx = entry.Cargo.Count;
            if (!entry.Cargo.TryPush((byte)itemKind, effectiveSubId, in dna))
            {
                return false;
            }
            entry.Cargo.TrySetConcretePotLife(slotIdx, (byte)carryMix, clampedRemaining, solidified ? (byte)1 : (byte)0);

            PhysicalItemArchetype arch = VisualInventorySlot.MapToPhysicalArchetype(itemKind, effectiveSubId);
            if (arch == PhysicalItemArchetype.None) arch = PhysicalItemArchetype.RoughStone;
            Mesh slotMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, effectiveSubId, in dna, out Vector3 natScale);
            Vector3 groundScale = PhysicalItemMeshFactory.GetWorldGroundScale(arch, natScale);

            MeshFilter mf = entry.CargoSlotMfs[slotIdx];
            mf.sharedMesh = slotMesh;
            mf.transform.localScale = groundScale * 0.52f;
            Material? mat = sharedVoxelMat ?? entry.SharedVoxelMat;
            if (mat != null)
            {
                entry.CargoSlotMrs[slotIdx].sharedMaterial = mat;
            }
            mf.gameObject.SetActive(true);

            RecomputeCargoMassKg(entry);
            if (_activePushedIndex == wheelbarrowIndex)
            {
                TotalCargoMassKg = CartTareMassKg + entry.CachedCargoMassKg;
            }
            return true;
        }

        private bool TryLoadFromPhysicalCarry(
            WheelbarrowRuntimeEntry entry,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Material? sharedVoxelMat,
            bool loadAll,
            float? overrideRemainingPotLifeSec = null)
        {
            if (entry.Cargo.IsFull)
            {
                miningCtrl.LastFeedbackText =
                    $"🛞 El Arabası kasası tamamen dolu ({WheelbarrowCargoBuffer.MaxCapacity}/{WheelbarrowCargoBuffer.MaxCapacity})! Üstten almak için [E] tuşuna basın.";
                return false;
            }

            if (!holsterCtrl.PhysicalCarry.IsCarrying ||
                !holsterCtrl.PhysicalCarry.TryGetSubEntry(0, out PhysicalCarrySubEntry subEntry) ||
                subEntry.ItemKindId == 0 ||
                subEntry.Count == 0)
            {
                miningCtrl.LastFeedbackText =
                    "⚠️ Önce [G] ile elinizdeki yükü bırakın.";
                return false;
            }

            if (subEntry.ItemKindId > byte.MaxValue)
            {
                miningCtrl.LastFeedbackText =
                    "⚠️ Elinizdeki fiziksel yük el arabası kasasına sığmıyor — önce [G] ile yere bırakın.";
                return false;
            }

            InventoryItemKind itemKind = (InventoryItemKind)subEntry.ItemKindId;
            if (!IsStorableInWheelbarrow(itemKind))
            {
                miningCtrl.LastFeedbackText =
                    "⚠️ Elinizdeki yük el arabasına yüklenemez — önce [G] ile yere bırakın.";
                return false;
            }

            byte subId = subEntry.SubId <= byte.MaxValue ? (byte)subEntry.SubId : (byte)0;
            int freeSpace = WheelbarrowCargoBuffer.MaxCapacity - entry.Cargo.Count;
            int desiredCount = loadAll ? subEntry.Count : 1;
            int toLoad = Mathf.Min(Mathf.Min(desiredCount, subEntry.Count), freeSpace);
            if (toLoad <= 0)
            {
                return false;
            }

            PhysicalItemShapeDna baseDna = PhysicalItemShapeDna.CreateNatural(0x43415259u ^ subEntry.ItemKindId);
            PhysicalItemArchetype arch = VisualInventorySlot.MapToPhysicalArchetype(itemKind, subId);
            if (arch == PhysicalItemArchetype.None)
            {
                arch = PhysicalItemArchetype.RoughStone;
            }

            int pushedCount = 0;
            for (int n = 0; n < toLoad; n++)
            {
                int slotIdx = entry.Cargo.Count;
                PhysicalItemShapeDna itemDna = baseDna.DeriveStackInstance(n);
                if (!entry.Cargo.TryPush((byte)itemKind, subId, in itemDna))
                {
                    break;
                }
                if (subEntry.Moisture01 > 0f)
                {
                    entry.Cargo.TrySetMoisture(slotIdx, subEntry.Moisture01);
                }
                if (TryResolveConcreteBucketMix(itemKind, out ConcreteMixKind carryMix))
                {
                    float fullPotLife = ConcreteMixConstants.GetPotLifeSeconds(carryMix);
                    float effRemaining = overrideRemainingPotLifeSec.HasValue
                        ? Mathf.Clamp(overrideRemainingPotLifeSec.Value, 0f, fullPotLife)
                        : fullPotLife;
                    bool isSolidified = subId == 1 || effRemaining <= 0f;
                    entry.Cargo.TrySetConcretePotLife(
                        slotIdx,
                        (byte)carryMix,
                        isSolidified ? 0f : effRemaining,
                        isSolidified ? (byte)1 : (byte)0);
                }

                Mesh slotMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, subId, in itemDna, out Vector3 natScale);
                Vector3 groundScale = PhysicalItemMeshFactory.GetWorldGroundScale(arch, natScale);

                MeshFilter mf = entry.CargoSlotMfs[slotIdx];
                mf.sharedMesh = slotMesh;
                mf.transform.localScale = groundScale * 0.52f;
                if (sharedVoxelMat != null)
                {
                    entry.CargoSlotMrs[slotIdx].sharedMaterial = sharedVoxelMat;
                }
                mf.gameObject.SetActive(true);
                pushedCount++;
            }

            if (pushedCount <= 0)
            {
                return false;
            }

            int withdrawn = holsterCtrl.PhysicalCarryRef.TryDepositMatchingUnits(
                subEntry.ItemKindId, pushedCount, out _, emitLog: true);

            // Eger fiziksel tasima gercekte daha az birim dusurduyse fazlalari geri al (0 duplikasyon).
            while (pushedCount > withdrawn && entry.Cargo.TryPop(out _))
            {
                entry.CargoSlotMfs[entry.Cargo.Count].gameObject.SetActive(false);
                pushedCount--;
            }

            if (pushedCount <= 0)
            {
                return false;
            }

            if (!holsterCtrl.PhysicalCarry.IsCarrying)
            {
                holsterCtrl.CarryCore.ClearAllShoulderCargo();
            }
            else if (holsterCtrl.PhysicalCarry.Kind == CarryKind.BrickHod)
            {
                holsterCtrl.CarryCore.BrickHodCount = holsterCtrl.PhysicalCarry.TotalUnitCount;
                if (holsterCtrl.CarryCore.BrickHodCount <= 0)
                {
                    holsterCtrl.CarryCore.ClearBrickHod();
                }
            }
            else if (holsterCtrl.CarryCore.CarriedShoulderKind == ShoulderTimberKind.LongPlankStack)
            {
                holsterCtrl.CarryCore.ShoulderPlankCount = Mathf.Min(
                    holsterCtrl.PhysicalCarry.TotalUnitCount,
                    ShoulderAndBrickHodCarryCore.MaxShoulderPlankCount);
            }

            RecomputeCargoMassKg(entry);
            float totalKg = CartTareMassKg + entry.CachedCargoMassKg;
            var labelSlot = new VisualInventorySlot
            {
                Kind = itemKind,
                SubId = subId,
                Count = pushedCount,
                ShapeDna = baseDna
            };
            string itemLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in labelSlot, combatBridge);
            miningCtrl.LastFeedbackText =
                $"🛞 Eldeki fiziksel yükten +{pushedCount}x {itemLabel} kasaya aktarıldı (Yüklü: {entry.Cargo.Count}/{WheelbarrowCargoBuffer.MaxCapacity} | {totalKg:F0} kg)";
            return true;
        }

        public void Step(
            float dt,
            UnityEngine.Camera? cam,
            Transform playerTransform,
            bool uiBlocked,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Material? sharedVoxelMat,
            out bool consumedMouseClick)
        {
            consumedMouseClick = false;

            if (dt > 0f && _wheelbarrows.Count > 0)
            {
                for (int i = 0; i < _wheelbarrows.Count; i++)
                {
                    _wheelbarrows[i].Cargo.StepConcretePotLife(dt);
                }
            }

            if (_activePushedIndex >= 0)
            {
                if (_activePushedIndex >= _wheelbarrows.Count || _wheelbarrows[_activePushedIndex].RootGo == null)
                {
                    _activePushedIndex = -1;
                    CurrentPushMoveInputScale = 1.0f;
                    TotalCargoMassKg = 0f;
                    CurrentPushStaminaDrainPerSec = 0f;
                    return;
                }

                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    ReleaseActivePush(miningCtrl);
                    return;
                }

                StepPushedWheelbarrow(dt, playerTransform, worldChunks, _wheelbarrows[_activePushedIndex], holsterCtrl.IsCreativeMode);
                return;
            }

            if (uiBlocked || miningCtrl.IsCrystalActive || !Input.GetMouseButtonDown(1))
            {
                return;
            }

            bool hasPhysicalCarry =
                (holsterCtrl.PhysicalCarry.IsCarrying && holsterCtrl.PhysicalCarry.SubEntryCount > 0) ||
                holsterCtrl.CarryCore.IsCarryingShoulderLog ||
                holsterCtrl.CarryCore.IsCarryingBrickHod;
            VisualInventorySlot activeSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool hasStorableHotbar = !activeSlot.IsEmpty && IsStorableInWheelbarrow(activeSlot.Kind);
            if (!hasPhysicalCarry && !hasStorableHotbar)
            {
                return;
            }

            if (!HasAimedWheelbarrow(cam, playerTransform.position, out int aimedIdx, out _))
            {
                return;
            }

            WheelbarrowRuntimeEntry entry = _wheelbarrows[aimedIdx];
            consumedMouseClick = true;

            if (hasPhysicalCarry)
            {
                bool shiftHeldCarry = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                TryLoadFromPhysicalCarry(entry, holsterCtrl, miningCtrl, combatBridge, sharedVoxelMat, shiftHeldCarry);
                return;
            }

            if (entry.Cargo.IsFull)
            {
                miningCtrl.LastFeedbackText =
                    $"🛞 El Arabası kasası tamamen dolu ({WheelbarrowCargoBuffer.MaxCapacity}/{WheelbarrowCargoBuffer.MaxCapacity})! Üstten almak için [E] tuşuna basın.";
                return;
            }

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            int desiredCount = shiftHeld ? 5 : 1;
            int availableCount = holsterCtrl.IsCreativeMode
                ? desiredCount
                : Mathf.Min(desiredCount, activeSlot.Count);
            int freeSpace = WheelbarrowCargoBuffer.MaxCapacity - entry.Cargo.Count;
            int toLoad = Mathf.Min(availableCount, freeSpace);
            if (toLoad <= 0) return;

            InventoryItemKind itemKind = activeSlot.Kind;
            byte subId = activeSlot.SubId;
            PhysicalItemShapeDna baseDna = activeSlot.GetEffectiveShapeDna();
            string itemLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in activeSlot, combatBridge);

            if (!holsterCtrl.IsCreativeMode)
            {
                if (!holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(toLoad))
                {
                    return;
                }
                holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
            }

            PhysicalItemArchetype arch = VisualInventorySlot.MapToPhysicalArchetype(itemKind, subId);
            if (arch == PhysicalItemArchetype.None)
            {
                arch = PhysicalItemArchetype.RoughStone;
            }

            int pushedCount = 0;
            for (int n = 0; n < toLoad; n++)
            {
                int slotIdx = entry.Cargo.Count;
                PhysicalItemShapeDna itemDna = baseDna.DeriveStackInstance(n);
                if (!entry.Cargo.TryPush((byte)itemKind, subId, in itemDna))
                {
                    break;
                }
                if (TryResolveConcreteBucketMix(itemKind, out ConcreteMixKind carryMix))
                {
                    float fullPotLife = ConcreteMixConstants.GetPotLifeSeconds(carryMix);
                    bool isSolidified = subId == 1;
                    entry.Cargo.TrySetConcretePotLife(
                        slotIdx,
                        (byte)carryMix,
                        isSolidified ? 0f : fullPotLife,
                        isSolidified ? (byte)1 : (byte)0);
                }

                Mesh slotMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, subId, in itemDna, out Vector3 natScale);
                Vector3 groundScale = PhysicalItemMeshFactory.GetWorldGroundScale(arch, natScale);

                MeshFilter mf = entry.CargoSlotMfs[slotIdx];
                mf.sharedMesh = slotMesh;
                mf.transform.localScale = groundScale * 0.52f;
                if (sharedVoxelMat != null)
                {
                    entry.CargoSlotMrs[slotIdx].sharedMaterial = sharedVoxelMat;
                }
                mf.gameObject.SetActive(true);
                pushedCount++;
            }

            if (pushedCount > 0)
            {
                RecomputeCargoMassKg(entry);
                float totalKg = CartTareMassKg + entry.CachedCargoMassKg;
                miningCtrl.LastFeedbackText =
                    $"🛞 Kasaya +{pushedCount}x {itemLabel} yerleştirildi (Yüklü: {entry.Cargo.Count}/{WheelbarrowCargoBuffer.MaxCapacity} | {totalKg:F0} kg)";
            }
        }

        public void DrawCrosshairPromptGui(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            bool showHud,
            bool uiBlocked)
        {
            if (!showHud || uiBlocked) return;

            if (_activePushedIndex >= 0 && _activePushedIndex < _wheelbarrows.Count)
            {
                WheelbarrowRuntimeEntry pushed = _wheelbarrows[_activePushedIndex];
                if (pushed.RootGo != null)
                {
                    EnsureGuiStyles();
                    float totalKg = CartTareMassKg + pushed.CachedCargoMassKg;
                    string line1 = GetCachedPromptLine1(0, pushed.Cargo.Count, totalKg);
                    string line2 = pushed.Cargo.IsEmpty
                        ? "[WASD] Sür  |  [E / ESC] Park Et"
                        : "[WASD] Sür  |  [Shift+E] Yığınlara Boşalt  |  [E / ESC] Park Et";
                    DrawPromptBanner(line1, line2, Screen.height * 0.76f);
                }
                return;
            }

            if (!HasAimedWheelbarrow(cam, playerPos, out int idx, out bool aimingHandles))
            {
                return;
            }

            WheelbarrowRuntimeEntry entry = _wheelbarrows[idx];
            EnsureGuiStyles();
            float entryKg = CartTareMassKg + entry.CachedCargoMassKg;

            if (aimingHandles)
            {
                string line2 = entry.Cargo.IsEmpty
                    ? "[E] Kavra & Sür  |  [Sağ Tık] Malzeme Yükle (+5 Shift)"
                    : "[E] Kavra & Sür  |  [Shift+E] Yığınlara Boşalt  |  [Sağ Tık] Yükle";
                DrawPromptBanner(
                    GetCachedPromptLine1(1, entry.Cargo.Count, entryKg),
                    line2,
                    Screen.height * 0.56f);
            }
            else
            {
                string line2 = entry.Cargo.IsEmpty
                    ? "[Sağ Tık] Malzeme Koy (+5 Shift)  |  [E] Kavra & Sür"
                    : "[Sağ Tık] Malzeme Koy  |  [E] Üstten Al  |  [Shift+E] Yığınlara Boşalt";
                DrawPromptBanner(
                    GetCachedPromptLine1(2, entry.Cargo.Count, entryKg),
                    line2,
                    Screen.height * 0.56f);
            }
        }

        public Stage1CrosshairPromptArbiter? CrosshairArbiter { get; set; }

        public int ClearWithinRadius(Vector3 center, float radiusM)
        {
            float rSq = radiusM * radiusM;
            int removed = 0;
            for (int i = _wheelbarrows.Count - 1; i >= 0; i--)
            {
                WheelbarrowRuntimeEntry e = _wheelbarrows[i];
                if (e.RootGo == null) continue;
                Vector3 d = e.RootGo.transform.position - center;
                d.y = 0f;
                if (d.sqrMagnitude > rSq) continue;
                if (_activePushedIndex == i) _activePushedIndex = -1;
                else if (_activePushedIndex > i) _activePushedIndex--;
                UnityEngine.Object.Destroy(e.RootGo);
                _wheelbarrows.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        public int CaptureCargoSnapshots(System.Collections.Generic.List<RevisionV4CargoCarrierSnapshot> dst)
        {
            int added = 0;
            for (int i = 0; i < _wheelbarrows.Count; i++)
            {
                WheelbarrowRuntimeEntry e = _wheelbarrows[i];
                if (e.RootGo == null) continue;
                Vector3 pos = e.RootGo.transform.position;
                int primaryId = 0, primaryCount = 0;
                int secondaryId = 0, secondaryCount = 0;
                for (int c = 0; c < e.Cargo.Count; c++)
                {
                    WheelbarrowCargoEntry ce = e.Cargo.GetAt(c);
                    if (ce.ItemKindByte == 0) continue;
                    if (primaryId == 0 || primaryId == ce.ItemKindByte)
                    {
                        primaryId = ce.ItemKindByte;
                        primaryCount++;
                    }
                    else if (secondaryId == 0 || secondaryId == ce.ItemKindByte)
                    {
                        secondaryId = ce.ItemKindByte;
                        secondaryCount++;
                    }
                }
                dst.Add(new RevisionV4CargoCarrierSnapshot
                {
                    CarrierId = e.StationId,
                    CarrierKind = RevisionV4CargoCarrierKind.Wheelbarrow,
                    Position = new SysVec3(pos.x, pos.y, pos.z),
                    YawDegrees = e.RootGo.transform.eulerAngles.y,
                    TareMassKg = CartTareMassKg,
                    CargoMassKg = e.CachedCargoMassKg,
                    PrimaryItemId = primaryId,
                    PrimaryCount = primaryCount,
                    SecondaryItemId = secondaryId,
                    SecondaryCount = secondaryCount
                });
                added++;
            }
            return added;
        }

        private string GetCachedPromptLine1(int mode, int count, float totalKg)
        {
            int massTenths = Mathf.RoundToInt(totalKg * 10f);
            if (_cachedPromptMode == mode && _cachedPromptCount == count && _cachedPromptMassTenths == massTenths)
            {
                return _cachedPromptLine1;
            }
            _cachedPromptMode = mode;
            _cachedPromptCount = count;
            _cachedPromptMassTenths = massTenths;
            _cachedPromptLine1 = mode switch
            {
                0 => $"🛞 El Arabası Sürülüyor ({count}/{WheelbarrowCargoBuffer.MaxCapacity} | {totalKg:F0} kg)",
                1 => $"🛞 Ahşap El Arabası — Tutacaklar ({count}/{WheelbarrowCargoBuffer.MaxCapacity} | {totalKg:F0} kg)",
                _ => $"🛞 Ahşap El Arabası Kasası ({count}/{WheelbarrowCargoBuffer.MaxCapacity} | {totalKg:F0} kg)"
            };
            return _cachedPromptLine1;
        }

        public void ClearAll()
        {
            for (int i = 0; i < _wheelbarrows.Count; i++)
            {
                if (_wheelbarrows[i].RootGo != null)
                {
                    DestroyUnityObject(_wheelbarrows[i].RootGo);
                }
            }
            _wheelbarrows.Clear();
            _activePushedIndex = -1;
            CurrentPushMoveInputScale = 1.0f;
            TotalCargoMassKg = 0f;
            CurrentPushStaminaDrainPerSec = 0f;
            _pendingPushStaminaDrain = 0f;
        }

        private void ReleaseActivePush(Stage1MatterCrystalAndMiningController miningCtrl)
        {
            _activePushedIndex = -1;
            CurrentPushMoveInputScale = 1.0f;
            TotalCargoMassKg = 0f;
            CurrentPushStaminaDrainPerSec = 0f;
            miningCtrl.LastFeedbackText =
                "🛞 El Arabası park edildi. Kasaya [Sağ Tık] ile yük koyabilir, [E] ile üstten alabilir veya [Shift+E] ile yığınlara boşaltabilirsiniz.";
        }

        private static void RecomputeCargoMassKg(WheelbarrowRuntimeEntry entry)
        {
            float sum = 0f;
            int cnt = entry.Cargo.Count;
            for (int i = 0; i < cnt; i++)
            {
                WheelbarrowCargoEntry ce = entry.Cargo.GetAt(i);
                sum += InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(ce.ItemKindByte, ce.SubId, out ItemCarrySpec spec) && spec.IsValid
                    ? spec.UnitMassKg
                    : 1.0f;
            }
            entry.CachedCargoMassKg = sum;
        }

        private void StepPushedWheelbarrow(
            float dt,
            Transform playerTransform,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            WheelbarrowRuntimeEntry entry,
            bool isCreativeMode)
        {
            Transform rootTr = entry.RootGo.transform;
            Vector3 prevPos = rootTr.position;

            Vector3 fwd = playerTransform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();

            Vector3 targetXZ = playerTransform.position + fwd * PushForwardOffsetMeters;

            float centerY = playerTransform.position.y;
            float frontY = centerY;
            float rearY = centerY;
            Vector3 centerNormal = Vector3.up;

            if (worldChunks != null)
            {
                bool okCenter = VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                    targetXZ.x, targetXZ.z, playerTransform.position.y, 2.0f, worldChunks,
                    out float cY, out Vector3 cN);
                bool okFront = VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                    targetXZ.x + fwd.x * WheelAxleLocalZ,
                    targetXZ.z + fwd.z * WheelAxleLocalZ,
                    playerTransform.position.y, 2.0f, worldChunks,
                    out float fY, out _);
                bool okRear = VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                    targetXZ.x + fwd.x * RearLegLocalZ,
                    targetXZ.z + fwd.z * RearLegLocalZ,
                    playerTransform.position.y, 2.0f, worldChunks,
                    out float rY, out _);

                if (okCenter)
                {
                    centerY = cY;
                    if (cN.sqrMagnitude > 0.001f) centerNormal = cN.normalized;
                }
                frontY = okFront ? fY : centerY;
                rearY = okRear ? rY : centerY;
                if (!okCenter && (okFront || okRear))
                {
                    centerY = (frontY + rearY) * 0.5f;
                }
            }

            float span = WheelAxleLocalZ - RearLegLocalZ;
            float pitchDeg = -Mathf.Clamp(Mathf.Atan2(frontY - rearY, span) * Mathf.Rad2Deg, -32f, 32f);

            Quaternion yawRot = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 slopedFwd = (Quaternion.AngleAxis(pitchDeg, yawRot * Vector3.right) * fwd).normalized;
            Vector3 blendedUp = Vector3.Slerp(Vector3.up, centerNormal, 0.45f);
            Vector3 orthoUp = Vector3.ProjectOnPlane(blendedUp, slopedFwd);
            if (orthoUp.sqrMagnitude < 0.001f) orthoUp = Vector3.up;
            Quaternion targetRot = Quaternion.LookRotation(slopedFwd, orthoUp.normalized);

            float lerpT = 1f - Mathf.Exp(-14f * Mathf.Max(0.001f, dt));
            Vector3 nextPos = Vector3.Lerp(prevPos, new Vector3(targetXZ.x, centerY, targetXZ.z), lerpT);
            rootTr.position = nextPos;
            rootTr.rotation = Quaternion.Slerp(rootTr.rotation, targetRot, lerpT);

            Vector3 deltaHoriz = nextPos - prevPos;
            deltaHoriz.y = 0f;
            float distMoved = deltaHoriz.magnitude;
            if (distMoved > 0.0001f && entry.FrontWheelPivot != null)
            {
                float dirSign = Vector3.Dot(deltaHoriz, fwd) >= 0f ? 1f : -1f;
                float spinDeg = (distMoved / WheelRadiusMeters) * Mathf.Rad2Deg * dirSign;
                entry.WheelRollAngleDeg = Mathf.Repeat(entry.WheelRollAngleDeg + spinDeg, 360f);
                entry.FrontWheelPivot.localRotation = Quaternion.Euler(entry.WheelRollAngleDeg, 0f, 0f);
            }

            TotalCargoMassKg = CartTareMassKg + entry.CachedCargoMassKg;
            CurrentPushMoveInputScale = ComputePushInputScaleAndStamina(
                TotalCargoMassKg, frontY - rearY, isCreativeMode, out float pushStamPerSec);
            CurrentPushStaminaDrainPerSec = pushStamPerSec;
            if (!isCreativeMode && distMoved > 0.002f && pushStamPerSec > 0f && dt > 0f)
            {
                _pendingPushStaminaDrain += pushStamPerSec * dt;
            }
        }

        private static float ComputePushInputScaleAndStamina(
            float totalMassKg,
            float frontMinusRearY,
            bool isCreativeMode,
            out float staminaDrainPerSec)
        {
            if (isCreativeMode)
            {
                staminaDrainPerSec = 0f;
                return 1.0f;
            }

            float handleEffectiveKg = Mathf.Max(0f, totalMassKg) * 0.45f;
            EncumbranceSnapshot bandSnap = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(handleEffectiveKg, isCreativeMode: false);
            float bandScale = bandSnap.Band switch
            {
                EncumbranceBand.FreeUnder25 => 1.00f,
                EncumbranceBand.Slow25To45 => 0.94f,
                EncumbranceBand.Heavy45To60 => 0.87f,
                _ => 0.80f
            };
            float uphill01 = Mathf.Clamp01(frontMinusRearY / 0.45f);
            float uphillPenalty = uphill01 * (0.04f + (1.0f - bandScale) * 0.40f);
            float baseStam = bandSnap.Band switch
            {
                EncumbranceBand.FreeUnder25 => 0.7f,
                EncumbranceBand.Slow25To45 => 1.5f,
                EncumbranceBand.Heavy45To60 => 2.5f,
                _ => 3.6f
            };
            staminaDrainPerSec = baseStam * (1.0f + uphill01 * 0.5f);
            return Mathf.Clamp(bandScale - uphillPenalty, 0.72f, 1.0f);
        }

        private void EnsureRootAndSharedMesh()
        {
            if (_wheelbarrowRoot == null)
            {
                GameObject existing = GameObject.Find("08_Faz24_WheelbarrowRoot");
                if (existing == null)
                {
                    existing = new GameObject("08_Faz24_WheelbarrowRoot");
                }
                _wheelbarrowRoot = existing.transform;
            }

            if (_sharedWheelbarrowBodyMesh != null) return;

            _meshScratch.Clear();

            // 1) Tekne taban tahtalari (3 paralel WoodPlank kalas, y = 0.115m -> ust yuzey y = 0.130m)
            EmitBeamSegment(
                new SysVec3(-0.155f, 0.115f, -0.36f),
                new SysVec3(-0.155f, 0.115f, 0.36f),
                0.070f, 0.015f, MaterialIdCatalog.WoodPlank, _meshScratch);
            EmitBeamSegment(
                new SysVec3(0f, 0.115f, -0.36f),
                new SysVec3(0f, 0.115f, 0.36f),
                0.070f, 0.015f, MaterialIdCatalog.WoodPlank, _meshScratch);
            EmitBeamSegment(
                new SysVec3(0.155f, 0.115f, -0.36f),
                new SysVec3(0.155f, 0.115f, 0.36f),
                0.070f, 0.015f, MaterialIdCatalog.WoodPlank, _meshScratch);

            // 2) Egimli yan tekne duvarlari & ust korkuluk citleri (Sol & Sag)
            EmitFlaredSideWall(-1f, _meshScratch);
            EmitFlaredSideWall(1f, _meshScratch);

            // 3) Egimli on gogus tahtasi ve arka dusuk tekne kapagi
            EmitBeamSegment(
                new SysVec3(0f, 0.125f, 0.36f),
                new SysVec3(0f, 0.355f, 0.46f),
                0.265f, 0.015f, MaterialIdCatalog.WoodPlank, _meshScratch);
            EmitBeamSegment(
                new SysVec3(-0.27f, 0.360f, 0.465f),
                new SysVec3(0.27f, 0.360f, 0.465f),
                0.020f, 0.020f, MaterialIdCatalog.OakWood, _meshScratch);

            EmitBeamSegment(
                new SysVec3(0f, 0.125f, -0.36f),
                new SysVec3(0f, 0.285f, -0.41f),
                0.245f, 0.015f, MaterialIdCatalog.WoodPlank, _meshScratch);
            EmitBeamSegment(
                new SysVec3(-0.25f, 0.290f, -0.415f),
                new SysVec3(0.25f, 0.290f, -0.415f),
                0.018f, 0.018f, MaterialIdCatalog.OakWood, _meshScratch);

            // 4) Iki uzun sase kolu + arka tutacaklar (Sol & Sag)
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side;
                // On aks catal kolu
                EmitBeamSegment(
                    new SysVec3(sx * 0.095f, WheelRadiusMeters, WheelAxleLocalZ + 0.02f),
                    new SysVec3(sx * 0.195f, 0.155f, 0.28f),
                    0.022f, 0.024f, MaterialIdCatalog.OakWood, _meshScratch);
                // Tekne alti ana tasiyici kiris
                EmitBeamSegment(
                    new SysVec3(sx * 0.195f, 0.155f, 0.28f),
                    new SysVec3(sx * 0.215f, 0.165f, -0.36f),
                    0.024f, 0.026f, MaterialIdCatalog.OakWood, _meshScratch);
                // Arka yukari acili tutma kolu (z < -0.18f arka yari icinde)
                EmitBeamSegment(
                    new SysVec3(sx * 0.215f, 0.165f, -0.36f),
                    new SysVec3(sx * 0.270f, 0.440f, -0.76f),
                    0.022f, 0.022f, MaterialIdCatalog.OakWood, _meshScratch);
                // Tutacak ucu sert demiragac kavrama kılıfı
                EmitBeamSegment(
                    new SysVec3(sx * 0.254f, 0.360f, -0.64f),
                    new SysVec3(sx * 0.273f, 0.448f, -0.77f),
                    0.025f, 0.025f, MaterialIdCatalog.Ironwood, _meshScratch);
            }

            // 5) On aks mili & demiragac aks yataklari + burun destek kirisi
            EmitBeamSegment(
                new SysVec3(-0.115f, WheelRadiusMeters, WheelAxleLocalZ),
                new SysVec3(0.115f, WheelRadiusMeters, WheelAxleLocalZ),
                0.016f, 0.016f, MaterialIdCatalog.Ironwood, _meshScratch);
            EmitOrientedBox(
                new SysVec3(-0.095f, WheelRadiusMeters, WheelAxleLocalZ),
                new SysVec3(0.024f, 0.036f, 0.038f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                MaterialIdCatalog.Ironwood, _meshScratch);
            EmitOrientedBox(
                new SysVec3(0.095f, WheelRadiusMeters, WheelAxleLocalZ),
                new SysVec3(0.024f, 0.036f, 0.038f),
                SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                MaterialIdCatalog.Ironwood, _meshScratch);
            EmitBeamSegment(
                new SysVec3(-0.15f, 0.18f, 0.42f),
                new SysVec3(0.15f, 0.18f, 0.42f),
                0.018f, 0.018f, MaterialIdCatalog.OakWood, _meshScratch);

            // 6) Iki arka destek ayagi + capraz destek + demiragac pabuclar
            for (int side = -1; side <= 1; side += 2)
            {
                float sx = side;
                EmitBeamSegment(
                    new SysVec3(sx * 0.215f, 0.165f, -0.34f),
                    new SysVec3(sx * 0.235f, 0.012f, RearLegLocalZ),
                    0.022f, 0.022f, MaterialIdCatalog.OakWood, _meshScratch);
                EmitOrientedBox(
                    new SysVec3(sx * 0.235f, 0.014f, RearLegLocalZ),
                    new SysVec3(0.028f, 0.014f, 0.038f),
                    SysVec3.UnitX, SysVec3.UnitY, SysVec3.UnitZ,
                    MaterialIdCatalog.Ironwood, _meshScratch);
            }
            EmitBeamSegment(
                new SysVec3(-0.225f, 0.085f, -0.35f),
                new SysVec3(0.225f, 0.085f, -0.35f),
                0.016f, 0.016f, MaterialIdCatalog.OakWood, _meshScratch);

            _sharedWheelbarrowBodyMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                _meshScratch, "Mesh_Faz24_WoodenWheelbarrowBody");
        }

        private static void EmitFlaredSideWall(float sideSign, List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 botMid = new SysVec3(sideSign * 0.232f, 0.130f, 0.02f);
            SysVec3 topMid = new SysVec3(sideSign * 0.292f, 0.340f, 0.02f);
            SysVec3 upEdge = SysVec3.Normalize(topMid - botMid);
            SysVec3 axisZ = SysVec3.UnitZ;
            SysVec3 axisX = SysVec3.Normalize(SysVec3.Cross(upEdge, axisZ));

            SysVec3 center = (botMid + topMid) * 0.5f;
            float halfHeight = (topMid - botMid).Length() * 0.5f;
            EmitOrientedBox(
                center,
                new SysVec3(0.015f, halfHeight, 0.40f),
                axisX, upEdge, axisZ,
                MaterialIdCatalog.WoodPlank, outTris);

            // Ust kenar mese korkuluk citi
            EmitBeamSegment(
                new SysVec3(sideSign * 0.292f, 0.352f, -0.41f),
                new SysVec3(sideSign * 0.292f, 0.352f, 0.46f),
                0.020f, 0.018f, MaterialIdCatalog.OakWood, outTris);
        }

        private static void EmitBeamSegment(
            SysVec3 p0,
            SysVec3 p1,
            float halfWidth,
            float halfHeight,
            byte matId,
            List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 delta = p1 - p0;
            float len = delta.Length();
            if (len < 0.0005f) return;

            SysVec3 axisZ = delta / len;
            SysVec3 refUp = MathF.Abs(axisZ.Y) > 0.92f ? SysVec3.UnitX : SysVec3.UnitY;
            SysVec3 axisX = SysVec3.Normalize(SysVec3.Cross(refUp, axisZ));
            SysVec3 axisY = SysVec3.Normalize(SysVec3.Cross(axisZ, axisX));

            EmitOrientedBox(
                (p0 + p1) * 0.5f,
                new SysVec3(halfWidth, halfHeight, len * 0.5f),
                axisX, axisY, axisZ,
                matId, outTris);
        }

        private static void EmitOrientedBox(
            SysVec3 center,
            SysVec3 halfExtents,
            SysVec3 axisX,
            SysVec3 axisY,
            SysVec3 axisZ,
            byte matId,
            List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 ex = axisX * halfExtents.X;
            SysVec3 ey = axisY * halfExtents.Y;
            SysVec3 ez = axisZ * halfExtents.Z;

            SysVec3 b0 = center - ex - ey - ez;
            SysVec3 b1 = center + ex - ey - ez;
            SysVec3 b2 = center + ex - ey + ez;
            SysVec3 b3 = center - ex - ey + ez;
            SysVec3 t0 = center - ex + ey - ez;
            SysVec3 t1 = center + ex + ey - ez;
            SysVec3 t2 = center + ex + ey + ez;
            SysVec3 t3 = center - ex + ey + ez;

            AddQuad(t0, t3, t2, t1, matId, 225, outTris);
            AddQuad(b0, b1, b2, b3, matId, 135, outTris);
            AddQuad(b0, t0, t1, b1, matId, 188, outTris);
            AddQuad(b1, t1, t2, b2, matId, 180, outTris);
            AddQuad(b2, t2, t3, b3, matId, 175, outTris);
            AddQuad(b3, t3, t0, b0, matId, 185, outTris);
        }

        private static void AddQuad(
            SysVec3 v0,
            SysVec3 v1,
            SysVec3 v2,
            SysVec3 v3,
            byte matId,
            byte shade,
            List<FacetedVoxelTriangle> outTris)
        {
            AddTri(v0, v1, v2, matId, shade, outTris);
            AddTri(v0, v2, v3, matId, (byte)Math.Max(100, shade - 10), outTris);
        }

        private static void AddTri(
            SysVec3 v0,
            SysVec3 v1,
            SysVec3 v2,
            byte matId,
            byte shade,
            List<FacetedVoxelTriangle> outTris)
        {
            SysVec3 cross = SysVec3.Cross(v1 - v0, v2 - v0);
            float lenSq = cross.LengthSquared();
            if (lenSq < 1e-12f) return;

            outTris.Add(new FacetedVoxelTriangle
            {
                V0 = v0,
                V1 = v1,
                V2 = v2,
                Normal = cross / MathF.Sqrt(lenSq),
                MaterialId = matId,
                Temperature = 0,
                FacetShade = shade,
                AmbientOcclusion = DefaultAo
            });
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(obj);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(obj);
            }
        }

        private void EnsureGuiStyles()
        {
            if (_promptBoxStyle != null) return;
            _promptBoxStyle = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 6, 6)
            };
            _promptTextStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(1.0f, 0.95f, 0.82f) }
            };
        }

        private void DrawPromptBanner(string line1, string line2, float y)
        {
            if (CrosshairArbiter != null)
            {
                string combined = string.IsNullOrEmpty(line2) ? line1 : $"{line1}\n{line2}";
                CrosshairArbiter.Submit(
                    Stage1CrosshairPromptArbiter.PriorityWheelbarrowOrCart,
                    combined,
                    520f,
                    string.IsNullOrEmpty(line2) ? 34f : 52f);
                return;
            }
            const float w = 520f;
            float h = string.IsNullOrEmpty(line2) ? 34f : 52f;
            float x = (Screen.width - w) * 0.5f;
            y = Stage1CrosshairPromptArbiter.ComputeSafeCrosshairBoxY(Screen.height, h, 180f);

            Color prev = GUI.color;
            GUI.color = new Color(0.08f, 0.07f, 0.06f, 0.82f);
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _promptBoxStyle!);
            GUI.color = prev;

            if (string.IsNullOrEmpty(line2))
            {
                GUI.Label(new Rect(x + 8f, y + 6f, w - 16f, 22f), line1, _promptTextStyle!);
            }
            else
            {
                GUI.Label(new Rect(x + 8f, y + 5f, w - 16f, 20f), line1, _promptTextStyle!);
                Color subPrev = _promptTextStyle!.normal.textColor;
                _promptTextStyle.normal.textColor = new Color(0.84f, 0.92f, 0.98f);
                GUI.Label(new Rect(x + 8f, y + 26f, w - 16f, 20f), line2, _promptTextStyle);
                _promptTextStyle.normal.textColor = subPrev;
            }
        }
    }
}
#endif
