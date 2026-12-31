#if UNITY_5_3_OR_NEWER
#nullable enable
using System; using Stratocraft.Contracts.Items;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Diagnostics;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using UnityEngine;

namespace Stratocraft.Character
{
    /// <summary>
    /// KM-2.2 / DOK4 Bolum 5: Tam Boy Kutuk Tasiyan Kutuk El Arabasi (Log Arch) Kontrolcusu.
    /// - 2 donen buyuk ahsap tekerlek + dingil + A-kemer sasi + cekme kolu (0 yeni doku VRAM).
    /// - Sifir PhysX patlamasi: voksel zemin uzerinde clamped suspansiyon + Strapped Compound Mass CG dengesi.
    /// </summary>
    public sealed class Stage1LogArchCartController
    {
        public const string LogTagR75GlbBind = "[R7.5-GLB-BIND]";
        public const string CartGlbAssetId = "LogAndSteelCart";

        public sealed class LogArchCartRuntime
        {
            public const int MaxLogSlots = LogArchCartPhysics.MaxLogSlots;

            public LogArchCartState State;
            public GameObject? RootGo;
            public Transform? ChassisTr;
            public Transform? LeftWheelTr;
            public Transform? RightWheelTr;
            public bool UsesGlbChassisVisual;

            public readonly GameObject?[] BoundLogVisualGos = new GameObject?[MaxLogSlots];
            public readonly byte[] BoundWoodMats = new byte[MaxLogSlots];
            public readonly int[] BoundSegmentsArr = new int[MaxLogSlots];
            public readonly float[] BoundExactLengthsM = new float[MaxLogSlots];
            public readonly float[] BoundDiametersM = new float[MaxLogSlots];
            public readonly float[] BoundMassesKg = new float[MaxLogSlots];
            public readonly byte[] BoundTenonEndMasks = new byte[MaxLogSlots];
            public readonly bool[] BoundIsPlankSlots = new bool[MaxLogSlots];
            public readonly int[] BoundPlankCounts = new int[MaxLogSlots];
            public readonly CartCargoKind[] BoundCargoKinds = new CartCargoKind[MaxLogSlots];
            public readonly byte[] BoundInventoryItemKinds = new byte[MaxLogSlots];

            // Geriye donuk uyumluluk icin en ust yuva ozeti
            public GameObject? BoundLogVisualGo => State.BoundLogCount > 0 ? BoundLogVisualGos[State.BoundLogCount - 1] : null;
            public byte BoundWoodMat => State.BoundLogCount > 0 ? BoundWoodMats[State.BoundLogCount - 1] : (byte)0;
            public int BoundSegments => State.BoundLogCount > 0 ? BoundSegmentsArr[State.BoundLogCount - 1] : 0;
            public float BoundExactLengthM => State.BoundLogCount > 0 ? BoundExactLengthsM[State.BoundLogCount - 1] : 0f;
            public byte BoundTenonEndMask => State.BoundLogCount > 0 ? BoundTenonEndMasks[State.BoundLogCount - 1] : (byte)0;
            public bool BoundIsPlankBundle => State.BoundLogCount > 0 && BoundIsPlankSlots[State.BoundLogCount - 1];
            public int BoundPlankCount => State.BoundLogCount > 0 ? BoundPlankCounts[State.BoundLogCount - 1] : 0;
            public bool CanLoadMore => State.BoundLogCount < MaxLogSlots;

            public Vector3 Position;
            public float VerticalVelocity;
            public float YawDeg;
            public float WheelSpinDeg;
        }

        private enum CartHoldActionKind : byte
        {
            None = 0,
            GrabIdleCart = 1,
            LoadGroundLog = 2,
            LoadGroundPlank = 3,
            UnloadTopSlot = 4
        }

        private enum GroundAimTargetKind : byte
        {
            None = 0,
            CollapsePlank = 1,
            CollapseLog = 2,
            RigidPiece = 3
        }

        private struct GroundAimCandidate
        {
            public GroundAimTargetKind Kind;
            public int PeekIndex;
            public byte WoodMat;
            public int Segments;
            public float ExactLengthM;
            public float DiameterM;
            public uint PieceId;
            public byte TenonEndMask;
            public bool IsPlank;
            public Vector3 WorldPos;
        }

        private const float LoadHoldDurationSec = 0.45f;
        private const float UnloadHoldDurationSec = 0.45f;
        private const float GrabCartHoldDurationSec = 0.35f;
        private const float RePickupCooldownSec = 1.8f;

        private readonly List<LogArchCartRuntime> _carts = new(4);
        private readonly List<FacetedVoxelTriangle> _meshScratch = new(512);
        private static readonly RaycastHit[] s_aimRayHits = new RaycastHit[24];
        private uint _nextCartId = 1;
        private int _activePullingCartIndex = -1;

        private CartHoldActionKind _activeHoldAction;
        private float _holdElapsedSec;
        private float _holdDurationSec;
        private int _holdTargetCartIndex = -1;
        private string _activeHoldLabel = string.Empty;
        private bool _requireReleaseEAfterCommit;
        private Vector3 _lastUnloadedDropPosition;
        private float _rePickupCooldownUntilTime = -99f;

        public bool IsPullingCart => _activePullingCartIndex >= 0 && _activePullingCartIndex < _carts.Count;
        public int CartCount => _carts.Count;

        public bool TryPeekActiveCartHoldHud(out float progress01, out string label)
        {
            if (_activeHoldAction == CartHoldActionKind.None || _holdDurationSec <= 1e-4f)
            {
                progress01 = 0f;
                label = string.Empty;
                return false;
            }
            progress01 = Mathf.Clamp01(_holdElapsedSec / _holdDurationSec);
            label = _activeHoldLabel;
            return true;
        }

        private int FindTopRoundLogSlot(LogArchCartRuntime cart)
        {
            for (int s = cart.State.BoundLogCount - 1; s >= 0; s--)
            {
                if (!cart.BoundIsPlankSlots[s] && !LogArchCartPhysics.IsHeavyBeamCargo(cart.BoundCargoKinds[s])) return s;
            }
            return -1;
        }

        public static bool IsHeavyCartItemKind(
            InventoryItemKind kind,
            out CartCargoKind cargoKind,
            out byte materialId,
            out float defaultLengthM,
            out float defaultMassKg)
        {
            switch (kind)
            {
                case InventoryItemKind.SteelHBeamColumn:
                    cargoKind = CartCargoKind.SteelHBeamColumn;
                    materialId = MaterialIdCatalog.StructuralSteelHBeam;
                    defaultLengthM = LogArchCartPhysics.GetDefaultHeavyBeamLengthM(cargoKind);
                    defaultMassKg = LogArchCartPhysics.GetDefaultHeavyBeamMassKg(cargoKind);
                    return true;
                case InventoryItemKind.SteelXBraceAndDeck:
                    cargoKind = CartCargoKind.SteelXBraceAndDeck;
                    materialId = MaterialIdCatalog.CorrugatedSteelDeck;
                    defaultLengthM = LogArchCartPhysics.GetDefaultHeavyBeamLengthM(cargoKind);
                    defaultMassKg = LogArchCartPhysics.GetDefaultHeavyBeamMassKg(cargoKind);
                    return true;
                case InventoryItemKind.TimberBeam:
                    cargoKind = CartCargoKind.TimberBeam;
                    materialId = MaterialIdCatalog.TreatedTimberBeam;
                    defaultLengthM = LogArchCartPhysics.GetDefaultHeavyBeamLengthM(cargoKind);
                    defaultMassKg = LogArchCartPhysics.GetDefaultHeavyBeamMassKg(cargoKind);
                    return true;
                case InventoryItemKind.GroovedTimberPost:
                    cargoKind = CartCargoKind.GroovedTimberPost;
                    materialId = MaterialIdCatalog.OakWood;
                    defaultLengthM = LogArchCartPhysics.GetDefaultHeavyBeamLengthM(cargoKind);
                    defaultMassKg = LogArchCartPhysics.GetDefaultHeavyBeamMassKg(cargoKind);
                    return true;
                default:
                    cargoKind = CartCargoKind.None;
                    materialId = MaterialIdCatalog.OakWood;
                    defaultLengthM = 0f;
                    defaultMassKg = 0f;
                    return false;
            }
        }

        public int TryFindAimedCartIndex(UnityEngine.Camera? playerCam, float maxDistM)
        {
            if (IsPullingCart) return _activePullingCartIndex;
            // DEC-01: Saf XZ yakinlik aramasi kaldirildi! Yalnizca merkezi '+' OBB raycast + okluzyon kilidi.
            if (playerCam == null || _carts.Count == 0) return -1;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(playerCam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxDistM, 0.02f);
            int bestIdx = -1;

            for (int i = 0; i < _carts.Count; i++)
            {
                LogArchCartRuntime cart = _carts[i];
                ResolveIdleCartObb(cart, out Vector3 center, out Quaternion rot, out Vector3 halfExtents);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, center, rot, halfExtents, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private int FindTargetCartIndex(Vector3 playerPos, float maxDistM, UnityEngine.Camera? playerCam = null)
        {
            if (IsPullingCart) return _activePullingCartIndex;
            return TryFindAimedCartIndex(playerCam, maxDistM);
        }

        public bool TryPeekNearestCartSummary(
            Vector3 playerPos,
            float maxDistM,
            out int cartIdx,
            out int usedSlots,
            out int maxSlots,
            out float payloadMassKg,
            UnityEngine.Camera? playerCam = null)
        {
            cartIdx = FindTargetCartIndex(playerPos, maxDistM, playerCam);
            maxSlots = LogArchCartPhysics.MaxLogSlots;
            if (cartIdx < 0)
            {
                usedSlots = 0;
                payloadMassKg = 0f;
                return false;
            }
            LogArchCartRuntime cart = _carts[cartIdx];
            usedSlots = cart.State.BoundLogCount;
            payloadMassKg = cart.State.BoundLogMassKg;
            return true;
        }

        /// <summary>
        /// Faz R4.2A: Eldeki agir celik H-kolon, X-capraz/trapez sac, ahsap kiris veya oluklu diregi
        /// LogAndSteelCart uzerine yukler (3 yuva / ~450 kg agir kiris kapasitesi).
        /// </summary>
        public bool TryLoadHeavyBeamFromInventory(
            Vector3 playerPos,
            InventoryItemKind itemKind,
            Material? sharedVoxelMat,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            if (!IsHeavyCartItemKind(itemKind, out CartCargoKind cargoKind, out byte matId, out float beamLenM, out float beamMassKg))
            {
                return false;
            }

            int cartIdx = FindTargetCartIndex(playerPos, 4.4f, playerCam);
            if (cartIdx < 0)
            {
                feedback = "⚠️ Nişangâhınız (+) bir Kütük & Çelik Arabasına (LogAndSteelCart) bakmıyor!";
                return false;
            }

            LogArchCartRuntime cart = _carts[cartIdx];
            int slotIdx = cart.State.BoundLogCount;
            uint pieceId = (cart.State.CartId << 8) | (uint)(slotIdx + 1) | ((uint)itemKind << 16);
            if (!LogArchCartPhysics.TryBindHeavyBeam(
                    ref cart.State,
                    cargoKind,
                    pieceId,
                    beamLenM,
                    beamMassKg,
                    cgOffsetFromAxleM: 0.12f,
                    currentTick: System.Diagnostics.Stopwatch.GetTimestamp(),
                    out feedback,
                    RigidTimberPhysicsTraceRecorder.Shared))
            {
                return false;
            }

            cart.BoundWoodMats[slotIdx] = matId;
            cart.BoundSegmentsArr[slotIdx] = Mathf.Clamp(Mathf.RoundToInt(beamLenM), 1, 8);
            cart.BoundExactLengthsM[slotIdx] = beamLenM;
            cart.BoundDiametersM[slotIdx] = cargoKind == CartCargoKind.SteelHBeamColumn ? 0.34f : 0.30f;
            cart.BoundMassesKg[slotIdx] = beamMassKg;
            cart.BoundTenonEndMasks[slotIdx] = 0;
            cart.BoundIsPlankSlots[slotIdx] = false;
            cart.BoundPlankCounts[slotIdx] = 0;
            cart.BoundCargoKinds[slotIdx] = cargoKind;
            cart.BoundInventoryItemKinds[slotIdx] = (byte)itemKind;

            RefreshBoundLogVisuals(cart, _lastSharedVoxelMat);
            return true;
        }

        /// <summary>
        /// Faz R4.2A: LogAndSteelCart uzerindeki en ust agir kiris yuvasini geri alir (0 esya kaybi).
        /// </summary>
        public bool TryUnloadHeavyBeamToInventory(
            Vector3 playerPos,
            Material? sharedVoxelMat,
            out InventoryItemKind unloadedItemKind,
            out string feedback,
            UnityEngine.Camera? playerCam = null)
        {
            unloadedItemKind = InventoryItemKind.Empty;
            feedback = string.Empty;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;

            int cartIdx = FindTargetCartIndex(playerPos, 4.4f, playerCam);
            if (cartIdx < 0) return false;

            LogArchCartRuntime cart = _carts[cartIdx];
            int heavySlot = -1;
            for (int s = cart.State.BoundLogCount - 1; s >= 0; s--)
            {
                if (LogArchCartPhysics.IsHeavyBeamCargo(cart.BoundCargoKinds[s]))
                {
                    heavySlot = s;
                    break;
                }
            }
            if (heavySlot < 0) return false;

            CartCargoKind kind = cart.BoundCargoKinds[heavySlot];
            unloadedItemKind = cart.BoundInventoryItemKinds[heavySlot] != 0
                ? (InventoryItemKind)cart.BoundInventoryItemKinds[heavySlot]
                : kind switch
                {
                    CartCargoKind.SteelHBeamColumn => InventoryItemKind.SteelHBeamColumn,
                    CartCargoKind.SteelXBraceAndDeck => InventoryItemKind.SteelXBraceAndDeck,
                    CartCargoKind.GroovedTimberPost => InventoryItemKind.GroovedTimberPost,
                    _ => InventoryItemKind.TimberBeam
                };

            RemoveSlotAndShift(cart, heavySlot, _lastSharedVoxelMat);
            feedback = $"🏗️ {LogArchCartPhysics.GetCargoTurkishLabel(kind)} arabadan indirildi (Kalan: {cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots} | Yük: {cart.State.BoundLogMassKg:0} kg).";
            return true;
        }

        /// <summary>
        /// Faz R4.2A: [G] acil yuk birakma icin cekilen arabayi aninda takozlayip serbest birakir.
        /// </summary>
        public bool TryForceReleaseForEmergencyDrop(out string summary)
        {
            if (!IsPullingCart)
            {
                summary = string.Empty;
                return false;
            }
            LogArchCartRuntime cart = _carts[_activePullingCartIndex];
            cart.State.BrakeEngaged = 1;
            _activePullingCartIndex = -1;
            ResetHoldState();
            summary = $"LogAndSteelCart(slots={cart.State.BoundLogCount},massKg={cart.State.BoundLogMassKg:0})";
            return true;
        }

        public bool TryPeekBoundLog(out float lengthM, out float diameterM, out byte woodMat)
        {
            lengthM = 0f;
            diameterM = 0.42f;
            woodMat = MaterialIdCatalog.OakWood;
            if (!IsPullingCart) return false;
            LogArchCartRuntime cart = _carts[_activePullingCartIndex];
            int slot = FindTopRoundLogSlot(cart);
            if (slot < 0) return false;

            cart.State.GetSlot(slot, out _, out _, out float slotLen, out float slotDiam, out _, out _);
            float rawLen = cart.BoundExactLengthsM[slot] > 0.2f ? cart.BoundExactLengthsM[slot] : slotLen;
            float rawDiam = cart.BoundDiametersM[slot] > 0.1f ? cart.BoundDiametersM[slot] : slotDiam;
            lengthM = Mathf.Clamp(rawLen, 0.85f, 18.0f);
            diameterM = rawDiam > 0.1f ? Mathf.Clamp(rawDiam, 0.34f, 0.56f) : 0.42f;
            woodMat = cart.BoundWoodMats[slot] != 0 ? cart.BoundWoodMats[slot] : MaterialIdCatalog.OakWood;
            return true;
        }

        public byte PeekBoundLogTenonEndMask()
        {
            if (!IsPullingCart) return 0;
            LogArchCartRuntime cart = _carts[_activePullingCartIndex];
            int slot = FindTopRoundLogSlot(cart);
            return slot >= 0 ? cart.BoundTenonEndMasks[slot] : (byte)0;
        }

        public bool TryConsumeBoundLogForPlacement(out float lengthM, out float diameterM, out byte woodMat)
        {
            if (!TryPeekBoundLog(out lengthM, out diameterM, out woodMat)) return false;
            LogArchCartRuntime cart = _carts[_activePullingCartIndex];
            int slot = FindTopRoundLogSlot(cart);
            if (slot < 0) return false;
            RemoveSlotAndShift(cart, slot, _lastSharedVoxelMat);
            return true;
        }

        private Material? _lastSharedVoxelMat;

        public float ActiveSpeedMultiplier
        {
            get
            {
                if (!IsPullingCart) return 1.0f;
                return _carts[_activePullingCartIndex].State.PullSpeedMultiplier;
            }
        }

        public string ActiveHudStatus
        {
            get
            {
                if (!IsPullingCart) return string.Empty;
                LogArchCartRuntime cart = _carts[_activePullingCartIndex];
                ref readonly LogArchCartState st = ref cart.State;
                if (st.BoundLogCount > 0)
                {
                    string cargoTag = st.BoundHeavyBeamCount > 0
                        ? $"🏗️ KÜTÜK & ÇELİK ARABASI ({st.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots} | Ağır Kiriş:{st.BoundHeavyBeamCount})"
                        : $"🪵 KÜTÜK & ÇELİK ARABASI ({st.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots})";
                    return $"{cargoTag} | Yük: {st.BoundLogMassKg:0} kg | Hız: x{st.PullSpeedMultiplier:0.00} | Dil: {st.TongueWeightKg:0.0} kg | [E Basılı Tut] Yükle/İndir | [Space] Fren | [Q]/[G] Bırak";
                }
                return $"🛞 KÜTÜK & ÇELİK ARABASI (0/{LogArchCartPhysics.MaxLogSlots} BOŞ) | Kütük/H-Kiriş/Direk yükle ([E]) | [Q]/[G] Bırak";
            }
        }

        private static void ResolveIdleCartObb(LogArchCartRuntime cart, out Vector3 centerWorld, out Quaternion rotWorld, out Vector3 halfExtents)
        {
            rotWorld = Quaternion.Euler(0f, cart.YawDeg, 0f);
            centerWorld = cart.Position + rotWorld * new Vector3(0f, 0.56f, 0f);
            halfExtents = new Vector3(0.79f, 0.52f, 1.10f);
        }

        public void SubmitIdleCartObbCandidates(SingleCrosshairRaycaster raycaster, float maxReachM = 3.8f)
        {
            if (raycaster == null) return;
            for (int i = 0; i < _carts.Count; i++)
            {
                if (i == _activePullingCartIndex) continue;
                LogArchCartRuntime cart = _carts[i];
                if (cart.State.BoundLogCount != 0 || cart.State.HasBoundLog != 0) continue;
                ResolveIdleCartObb(cart, out Vector3 center, out Quaternion rot, out Vector3 halfExtents);
                raycaster.SubmitObbCandidate(new CrosshairObbCandidate(
                    CrosshairTargetKind.IdleLogArchCart,
                    (int)cart.State.CartId,
                    i,
                    center,
                    rot,
                    halfExtents,
                    maxReachM));
            }
        }

        public bool TryDismantleIdleCartById(int cartId, out string feedback)
        {
            feedback = string.Empty;
            for (int i = 0; i < _carts.Count; i++)
            {
                if (i == _activePullingCartIndex) continue;
                LogArchCartRuntime cart = _carts[i];
                if ((int)cart.State.CartId != cartId) continue;
                if (cart.State.BoundLogCount != 0 || cart.State.HasBoundLog != 0) return false;

                if (cart.RootGo != null) UnityEngine.Object.Destroy(cart.RootGo);
                _carts.RemoveAt(i);
                if (_activePullingCartIndex > i) _activePullingCartIndex--;
                feedback = "♻️ Boş Kütük El Arabası sökülüp kaldırıldı!";
                return true;
            }
            return false;
        }

        public bool TryDismantleNearestIdleCart(Vector3 playerPos, out string feedback, UnityEngine.Camera? playerCam = null)
        {
            feedback = string.Empty;
            // DEC-01: Saf XZ yakinlik ile bakmadan sokme KESIN YASAK! Merkezi '+' raycast sart.
            if (playerCam == null || _carts.Count == 0) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(playerCam);
            int bestIdx = -1;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(3.8f, 0.02f);

            for (int i = 0; i < _carts.Count; i++)
            {
                if (i == _activePullingCartIndex) continue;
                LogArchCartRuntime cart = _carts[i];
                if (cart.State.BoundLogCount != 0 || cart.State.HasBoundLog != 0) continue;

                ResolveIdleCartObb(cart, out Vector3 center, out Quaternion rot, out Vector3 halfExtents);
                if (SingleCrosshairRaycaster.TryIntersectRayObb(ray, center, rot, halfExtents, bestDist, out float tEnter, out _))
                {
                    bestDist = tEnter;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0) return false;

            if (_carts[bestIdx].RootGo != null) UnityEngine.Object.Destroy(_carts[bestIdx].RootGo);
            _carts.RemoveAt(bestIdx);
            if (_activePullingCartIndex > bestIdx) _activePullingCartIndex--;
            feedback = "♻️ Boş Kütük El Arabası sökülüp kaldırıldı!";
            return true;
        }

        public void DisposeAll()
        {
            for (int i = 0; i < _carts.Count; i++)
            {
                if (_carts[i].RootGo != null)
                {
                    UnityEngine.Object.Destroy(_carts[i].RootGo);
                }
            }
            _carts.Clear();
            _activePullingCartIndex = -1;
            ResetHoldState();
        }

        /// <summary>
        /// Yeni bir Kutuk El Arabasi (Log Arch) kurar (ilk surum: tekerlek + dingil + A-kemer sasi + cekme kolu).
        /// </summary>
        public LogArchCartRuntime SpawnLogArchCart(
            Vector3 spawnPos,
            float yawDeg,
            Material? sharedVoxelMat,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out string feedback)
        {
            _lastSharedVoxelMat = sharedVoxelMat;
            if (worldChunks != null)
            {
                spawnPos.y = SampleTerrainY(worldChunks, spawnPos.x, spawnPos.z, spawnPos.y);
            }
            uint id = _nextCartId++;
            var rt = new LogArchCartRuntime
            {
                State = LogArchCartState.CreateEmpty(id),
                Position = spawnPos,
                YawDeg = yawDeg
            };

            Material? effMat = sharedVoxelMat ?? _lastSharedVoxelMat;
            GameObject root = new GameObject($"LogArchCart_{id}");
            root.transform.position = spawnPos;
            root.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            GameObject chassis = new GameObject("ChassisArch");
            chassis.transform.SetParent(root.transform, false);
            bool usedGlb = BuildLogArchChassisVisual(chassis, effMat, out int totalTris);
            BoxCollider chassisCol = chassis.AddComponent<BoxCollider>();
            chassisCol.center = new Vector3(0f, 0.56f, 0f);
            chassisCol.size = new Vector3(1.58f, 1.04f, 2.20f);

            rt.RootGo = root;
            rt.ChassisTr = chassis.transform;
            rt.UsesGlbChassisVisual = usedGlb;
            if (!usedGlb)
            {
                GameObject leftWheel = CreateWheelVisual("Wheel_L", new Vector3(-0.78f, 0.48f, 0f), root.transform, effMat, out int lwTris);
                GameObject rightWheel = CreateWheelVisual("Wheel_R", new Vector3(0.78f, 0.48f, 0f), root.transform, effMat, out int rwTris);
                rt.LeftWheelTr = leftWheel.transform;
                rt.RightWheelTr = rightWheel.transform;
                totalTris += lwTris + rwTris;
            }
            else
            {
                TryBindGlbWheelTransforms(chassis.transform, out Transform? lw, out Transform? rw);
                if (lw == null || rw == null)
                {
                    GameObject leftWheel = CreateWheelVisual("Wheel_L", new Vector3(-0.78f, 0.48f, 0f), root.transform, effMat, out int lwTris);
                    GameObject rightWheel = CreateWheelVisual("Wheel_R", new Vector3(0.78f, 0.48f, 0f), root.transform, effMat, out int rwTris);
                    lw ??= leftWheel.transform;
                    rw ??= rightWheel.transform;
                    totalTris += lwTris + rwTris;
                }
                rt.LeftWheelTr = lw;
                rt.RightWheelTr = rw;
            }

            RevisionDiagnosticLogger.LogEvent(
                LogTagR75GlbBind,
                nameof(SpawnLogArchCart),
                $"assetId={CartGlbAssetId} cartId={id} usedGlb={usedGlb} tris={totalTris}");

            _carts.Add(rt);
            feedback = "🛞 Kütük & Çelik Arabası (LogAndSteelCart) kuruldu! Kola nişan alıp [E] basılı tutarak tutabilir, 3 adede kadar kütük/kalas/ağır kiriş taşıyabilirsiniz.";
            return rt;
        }

        private void ResetHoldState()
        {
            _activeHoldAction = CartHoldActionKind.None;
            _holdElapsedSec = 0f;
            _holdDurationSec = 0f;
            _holdTargetCartIndex = -1;
            _activeHoldLabel = string.Empty;
        }

        /// <summary>
        /// Basili tutma ([E]) etkilesimi: anlik dokunusla esya/araba kapmaz, 0.35s-0.45s basili tutunca islem tamamlanir.
        /// - Yerdeki kalas/kutuk icin nisangahin dogrudan hedefe bakmasi zorunludur.
        /// - Arabanin uzerinde yuk varken baska bir hedefe bakilmiyorsa en ustteki yuva (LIFO) yere indirilir.
        /// </summary>
        public bool StepHoldInteract(
            bool holdE,
            bool keyEJustPressed,
            float dt,
            Vector3 playerPos,
            Vector3 aimOrigin,
            Vector3 aimDir,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Material? sharedVoxelMat,
            out string feedback)
        {
            feedback = string.Empty;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;

            if (!holdE)
            {
                _requireReleaseEAfterCommit = false;
                ResetHoldState();
                return false;
            }

            if (_requireReleaseEAfterCommit)
            {
                return false;
            }

            Vector3 dirNorm = aimDir.sqrMagnitude > 1e-4f ? aimDir.normalized : Vector3.forward;
            CartHoldActionKind desiredAction = CartHoldActionKind.None;
            float desiredDuration = 0f;
            int desiredCartIdx = -1;
            string desiredLabel = string.Empty;
            GroundAimCandidate groundCandidate = default;

            if (IsPullingCart)
            {
                LogArchCartRuntime cart = _carts[_activePullingCartIndex];
                desiredCartIdx = _activePullingCartIndex;
                if (cart.CanLoadMore &&
                    TryPeekAimedGroundTarget(cart.Position, aimOrigin, dirNorm, collapseBridge, rigidTimberBridge, out groundCandidate))
                {
                    desiredAction = groundCandidate.IsPlank ? CartHoldActionKind.LoadGroundPlank : CartHoldActionKind.LoadGroundLog;
                    desiredDuration = LoadHoldDurationSec;
                    desiredLabel = groundCandidate.IsPlank
                        ? $"Kalas Yükleniyor ({cart.State.BoundLogCount + 1}/{LogArchCartPhysics.MaxLogSlots})"
                        : $"Kütük Yükleniyor ({cart.State.BoundLogCount + 1}/{LogArchCartPhysics.MaxLogSlots})";
                }
                else if (cart.State.BoundLogCount > 0)
                {
                    desiredAction = CartHoldActionKind.UnloadTopSlot;
                    desiredDuration = UnloadHoldDurationSec;
                    desiredLabel = $"Yük İndiriliyor ({cart.State.BoundLogCount} -> {cart.State.BoundLogCount - 1})";
                }
            }
            else
            {
                int idleCartIdx = FindBestIdleCartForPlayer(playerPos, aimOrigin, dirNorm, out bool aimingAtCargo);
                if (idleCartIdx >= 0)
                {
                    LogArchCartRuntime idleCart = _carts[idleCartIdx];
                    desiredCartIdx = idleCartIdx;
                    if (aimingAtCargo && idleCart.State.BoundLogCount > 0)
                    {
                        desiredAction = CartHoldActionKind.UnloadTopSlot;
                        desiredDuration = UnloadHoldDurationSec;
                        desiredLabel = $"Arabadan İndiriliyor ({idleCart.State.BoundLogCount} -> {idleCart.State.BoundLogCount - 1})";
                    }
                    else
                    {
                        desiredAction = CartHoldActionKind.GrabIdleCart;
                        desiredDuration = GrabCartHoldDurationSec;
                        desiredLabel = "Kütük Arabası Tutuluyor";
                    }
                }
            }

            if (desiredAction == CartHoldActionKind.None)
            {
                ResetHoldState();
                return false;
            }

            if (keyEJustPressed || _activeHoldAction != desiredAction || _holdTargetCartIndex != desiredCartIdx)
            {
                _activeHoldAction = desiredAction;
                _holdElapsedSec = 0f;
                _holdDurationSec = desiredDuration;
                _holdTargetCartIndex = desiredCartIdx;
            }
            _activeHoldLabel = desiredLabel;
            _holdElapsedSec += Mathf.Max(0f, dt);

            if (_holdElapsedSec < _holdDurationSec)
            {
                return true;
            }

            bool committed = ExecuteHoldAction(
                desiredAction,
                desiredCartIdx,
                in groundCandidate,
                collapseBridge,
                rigidTimberBridge,
                sharedVoxelMat,
                out feedback);

            _requireReleaseEAfterCommit = true;
            ResetHoldState();
            return committed;
        }

        private bool ExecuteHoldAction(
            CartHoldActionKind action,
            int cartIndex,
            in GroundAimCandidate groundCandidate,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Material? sharedVoxelMat,
            out string feedback)
        {
            feedback = string.Empty;
            if ((uint)cartIndex >= (uint)_carts.Count) return false;
            LogArchCartRuntime cart = _carts[cartIndex];

            switch (action)
            {
                case CartHoldActionKind.GrabIdleCart:
                    _activePullingCartIndex = cartIndex;
                    feedback = $"🛞 Kütük El Arabası tutuldu ({cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots})! Hedefe nişan alıp [E Basılı Tut] ile yükle/indir, [Space] fren, [Q] bırak.";
                    return true;

                case CartHoldActionKind.UnloadTopSlot:
                    return TryUnloadTopSlotToGround(cart, collapseBridge, rigidTimberBridge, sharedVoxelMat, out feedback);

                case CartHoldActionKind.LoadGroundPlank:
                case CartHoldActionKind.LoadGroundLog:
                    return TryCommitGroundTargetToCart(cart, in groundCandidate, collapseBridge, rigidTimberBridge, sharedVoxelMat, out feedback);

                default:
                    return false;
            }
        }

        /// <summary>
        /// Geriye donuk uyumluluk icin anlik cagri (yeni akis StepHoldInteract uzerindendir).
        /// Sikı nisan ve kalas/3-slot kurallarini yine uygular.
        /// </summary>
        public bool TryInteract(
            Vector3 playerPos,
            Vector3 playerForwardXZ,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Material? sharedVoxelMat,
            out string feedback,
            Vector3? aimOrigin = null)
        {
            feedback = string.Empty;
            if (sharedVoxelMat != null) _lastSharedVoxelMat = sharedVoxelMat;
            Vector3 resolvedAimOrigin = aimOrigin ?? (playerPos + Vector3.up * 1.55f);
            Vector3 aimDir = playerForwardXZ.sqrMagnitude > 1e-4f ? playerForwardXZ.normalized : Vector3.forward;

            if (IsPullingCart)
            {
                LogArchCartRuntime cart = _carts[_activePullingCartIndex];
                if (cart.CanLoadMore &&
                    TryPeekAimedGroundTarget(cart.Position, resolvedAimOrigin, aimDir, collapseBridge, rigidTimberBridge, out GroundAimCandidate candidate))
                {
                    return TryCommitGroundTargetToCart(cart, in candidate, collapseBridge, rigidTimberBridge, sharedVoxelMat, out feedback);
                }

                if (cart.State.BoundLogCount > 0)
                {
                    return TryUnloadTopSlotToGround(cart, collapseBridge, rigidTimberBridge, sharedVoxelMat, out feedback);
                }

                return false;
            }

            int bestIdx = FindBestIdleCartForPlayer(playerPos, resolvedAimOrigin, aimDir, out bool aimingAtCargo);
            if (bestIdx >= 0)
            {
                if (aimingAtCargo && _carts[bestIdx].State.BoundLogCount > 0)
                {
                    return TryUnloadTopSlotToGround(_carts[bestIdx], collapseBridge, rigidTimberBridge, sharedVoxelMat, out feedback);
                }
                _activePullingCartIndex = bestIdx;
                feedback = "🛞 Kütük El Arabasını tuttun! Hedefe nişan alıp [E Basılı Tut] ile yükle/indir, [Space] fren, [Q] bırak.";
                return true;
            }

            return false;
        }

        private int FindBestIdleCartForPlayer(
            Vector3 playerPos,
            Vector3 aimOrigin,
            Vector3 aimDirNorm,
            out bool aimingAtCargo)
        {
            aimingAtCargo = false;
            int bestIdx = -1;
            // DEC-01: Sifir koni (dot >= 0.85f) veya silindir tahmini! Yalnizca merkezi isin-OBB slab kesisimi + okluzyon.
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(4.2f);
            Ray aimRay = new Ray(aimOrigin, aimDirNorm);
            Vector3 playerRef = playerPos + Vector3.up * 1.0f;

            for (int i = 0; i < _carts.Count; i++)
            {
                if (i == _activePullingCartIndex) continue;
                LogArchCartRuntime cart = _carts[i];
                Quaternion rot = Quaternion.Euler(0f, cart.YawDeg, 0f);
                Vector3 fwd = rot * Vector3.forward;

                Vector3 chassisPt = cart.Position + Vector3.up * 0.85f;
                Vector3 handlePt = cart.Position + fwd * 1.85f + Vector3.up * 1.15f;

                float dPlayerChassis = Vector3.Distance(playerRef, chassisPt);
                float dPlayerHandle = Vector3.Distance(playerRef, handlePt);
                if (Mathf.Min(dPlayerChassis, dPlayerHandle) > 3.8f) continue;

                bool hitChassis = SingleCrosshairRaycaster.TryIntersectRayObb(
                    aimRay, chassisPt, rot, new Vector3(0.75f, 0.72f, 1.05f), bestDist, out float chassisT, out _);
                bool hitHandle = SingleCrosshairRaycaster.TryIntersectRayObb(
                    aimRay, handlePt, rot, new Vector3(0.45f, 0.25f, 0.85f), bestDist, out float handleT, out _);

                bool hitCargo = false;
                float cargoT = float.MaxValue;
                if (cart.State.BoundLogCount > 0)
                {
                    float cargoLen = Mathf.Max(0.8f, cart.BoundExactLengthM * 0.5f);
                    Vector3 cargoPt = cart.Position + fwd * ComputeBoundLogLocalZOffset(Mathf.Max(1, Mathf.RoundToInt(cart.BoundExactLengthM))) + Vector3.up * 0.78f;
                    hitCargo = SingleCrosshairRaycaster.TryIntersectRayObb(
                        aimRay, cargoPt, rot, new Vector3(0.55f, 0.45f, cargoLen), bestDist, out cargoT, out _) &&
                        Vector3.Distance(playerRef, cargoPt) <= 3.8f;
                }

                if (!hitChassis && !hitHandle && !hitCargo) continue;

                float minT = Mathf.Min(hitChassis ? chassisT : float.MaxValue,
                             Mathf.Min(hitHandle ? handleT : float.MaxValue,
                                       hitCargo ? cargoT : float.MaxValue));
                if (minT < bestDist)
                {
                    bestDist = minT;
                    bestIdx = i;
                    aimingAtCargo = hitCargo && (!hitHandle || cargoT <= handleT);
                }
            }

            return bestIdx;
        }

        private bool TryPeekAimedGroundTarget(
            Vector3 cartPosition,
            Vector3 aimOrigin,
            Vector3 aimDirNorm,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            out GroundAimCandidate candidate)
        {
            candidate = default;
            float maxSearchRadius = 5.4f;

            // 1) Mutlak raycast ile oyuncunun nisangahinda tam olarak ne oldugunu tespit et (duvar/zemin arkasi veya kor 5m vakum yok!)
            int rayCount = UnityEngine.Physics.RaycastNonAlloc(aimOrigin, aimDirNorm, s_aimRayHits, 5.2f, ~0, QueryTriggerInteraction.Ignore);
            Collider? bestTimberCol = null;
            float bestTimberDist = float.MaxValue;
            float nearestBlockerDist = float.MaxValue;

            for (int i = 0; i < rayCount; i++)
            {
                Collider col = s_aimRayHits[i].collider;
                if (col == null) continue;
                float d = s_aimRayHits[i].distance;
                string goName = col.gameObject.name;
                if (IsGroundTimberColliderName(goName))
                {
                    if (d < bestTimberDist)
                    {
                        bestTimberDist = d;
                        bestTimberCol = col;
                    }
                }
                else if (d < nearestBlockerDist)
                {
                    nearestBlockerDist = d;
                }
            }

            // 2) Ince uzun tahtalar icin dar nisangah yaricapli (0.12m) SphereCast destegi (sadece en yakin engeli asmayan hedefler)
            if (bestTimberCol == null || bestTimberDist > nearestBlockerDist)
            {
                bestTimberCol = null;
                bestTimberDist = float.MaxValue;
                int sphereCount = UnityEngine.Physics.SphereCastNonAlloc(aimOrigin, 0.12f, aimDirNorm, s_aimRayHits, 5.2f, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < sphereCount; i++)
                {
                    Collider col = s_aimRayHits[i].collider;
                    if (col == null) continue;
                    string goName = col.gameObject.name;
                    if (!IsGroundTimberColliderName(goName)) continue;
                    float d = s_aimRayHits[i].distance;
                    if (d <= nearestBlockerDist + 0.25f && d < bestTimberDist)
                    {
                        bestTimberDist = d;
                        bestTimberCol = col;
                    }
                }
            }

            if (bestTimberCol == null || bestTimberDist > nearestBlockerDist + 0.25f)
            {
                return false;
            }

            Vector3 hitObjPos = bestTimberCol.transform.position;
            if ((hitObjPos - cartPosition).sqrMagnitude > maxSearchRadius * maxSearchRadius)
            {
                return false;
            }

            if (Time.time < _rePickupCooldownUntilTime &&
                Vector3.Distance(hitObjPos, _lastUnloadedDropPosition) <= 1.35f)
            {
                return false;
            }

            string hitName = bestTimberCol.gameObject.name;
            if (hitName.StartsWith("FallenLongPlank_", StringComparison.Ordinal))
            {
                if (collapseBridge.TryPeekFallenPlankForCart(hitObjPos, 0.60f, out int pIdx, out byte pMat, out float pLen, out uint pId))
                {
                    candidate = new GroundAimCandidate
                    {
                        Kind = GroundAimTargetKind.CollapsePlank,
                        PeekIndex = pIdx,
                        WoodMat = pMat != 0 ? pMat : MaterialIdCatalog.WoodPlank,
                        Segments = Mathf.Clamp(Mathf.RoundToInt(pLen), 1, 8),
                        ExactLengthM = Mathf.Clamp(pLen, 0.5f, 12.0f),
                        DiameterM = 0.24f,
                        PieceId = pId,
                        IsPlank = true,
                        WorldPos = hitObjPos
                    };
                    return true;
                }
                return false;
            }

            if (hitName.StartsWith("FallenTreeLog_", StringComparison.Ordinal))
            {
                if (collapseBridge.TryPeekFallenTreeLogForCartExact(
                        hitObjPos, 0.75f, out int cIdx, out byte cMat, out int cSegs, out float cLen, out float cDiam, out uint cId,
                        aimOrigin, aimDirNorm))
                {
                    candidate = new GroundAimCandidate
                    {
                        Kind = GroundAimTargetKind.CollapseLog,
                        PeekIndex = cIdx,
                        WoodMat = cMat != 0 ? cMat : MaterialIdCatalog.OakWood,
                        Segments = Mathf.Max(1, cSegs),
                        ExactLengthM = cLen >= 0.2f ? cLen : Mathf.Max(1.0f, cSegs),
                        DiameterM = Mathf.Clamp(cDiam, 0.34f, 0.54f),
                        PieceId = cId,
                        TenonEndMask = collapseBridge.GetFallenTreeLogTenonMask(cIdx),
                        IsPlank = false,
                        WorldPos = hitObjPos
                    };
                    return true;
                }
                return false;
            }

            if (hitName.StartsWith("RigidTimber_", StringComparison.Ordinal) && rigidTimberBridge != null)
            {
                bool isRigidPlank = hitName.StartsWith("RigidTimber_Plank_", StringComparison.Ordinal);
                if (rigidTimberBridge.TryPeekFallenPieceForCartExact(
                        hitObjPos, 0.75f, out int rIdx, out byte rMat, out int rSegs, out float rLen, out float rDiam, out uint rId,
                        aimOrigin, aimDirNorm))
                {
                    candidate = new GroundAimCandidate
                    {
                        Kind = GroundAimTargetKind.RigidPiece,
                        PeekIndex = rIdx,
                        WoodMat = rMat != 0 ? rMat : (isRigidPlank ? MaterialIdCatalog.WoodPlank : MaterialIdCatalog.OakWood),
                        Segments = Mathf.Max(1, rSegs),
                        ExactLengthM = rLen >= 0.2f ? rLen : Mathf.Max(1.0f, rSegs),
                        DiameterM = isRigidPlank ? 0.24f : Mathf.Clamp(rDiam, 0.34f, 0.54f),
                        PieceId = rId,
                        TenonEndMask = rigidTimberBridge.GetPieceTenonEndMask(rIdx),
                        IsPlank = isRigidPlank,
                        WorldPos = hitObjPos
                    };
                    return true;
                }
            }

            return false;
        }

        private static bool IsGroundTimberColliderName(string goName)
        {
            return goName.StartsWith("FallenLongPlank_", StringComparison.Ordinal) ||
                   goName.StartsWith("FallenTreeLog_", StringComparison.Ordinal) ||
                   goName.StartsWith("RigidTimber_", StringComparison.Ordinal);
        }

        private bool TryCommitGroundTargetToCart(
            LogArchCartRuntime cart,
            in GroundAimCandidate target,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Material? sharedVoxelMat,
            out string feedback)
        {
            feedback = string.Empty;
            if (!cart.CanLoadMore)
            {
                feedback = $"Kütük arabası dolu ({LogArchCartPhysics.MaxLogSlots}/{LogArchCartPhysics.MaxLogSlots})!";
                return false;
            }

            TimberWoodSpecies sp = target.IsPlank
                ? TimberWoodSpecies.Pine
                : WoodSpeciesPhysicsLut.FromMaterialIdOrDefault(target.WoodMat);

            RigidTimberPieceKind pieceKind = target.IsPlank ? RigidTimberPieceKind.Plank : RigidTimberPieceKind.Log;
            RigidStructurePiece piece = RigidStructurePiece.Create(
                pieceId: target.PieceId,
                kind: pieceKind,
                species: sp,
                lengthM: target.ExactLengthM,
                diameterM: target.DiameterM,
                position: System.Numerics.Vector3.Zero,
                rotation: System.Numerics.Quaternion.Identity,
                initialState: RigidTimberState.DynamicActive);

            int slotIdx = cart.State.BoundLogCount;
            if (!LogArchCartPhysics.TryBindFullLog(
                    ref cart.State,
                    in piece,
                    logCgOffsetFromAxleM: 0.14f,
                    currentTick: System.Diagnostics.Stopwatch.GetTimestamp(),
                    out feedback,
                    RigidTimberPhysicsTraceRecorder.Shared))
            {
                return true;
            }

            if (target.Kind == GroundAimTargetKind.CollapsePlank || target.Kind == GroundAimTargetKind.CollapseLog)
            {
                collapseBridge.CommitDetachFallenTreeLogForCart(target.PeekIndex);
            }
            else if (target.Kind == GroundAimTargetKind.RigidPiece && rigidTimberBridge != null)
            {
                rigidTimberBridge.CommitDetachFallenPieceForCart(target.PeekIndex);
            }

            cart.BoundWoodMats[slotIdx] = target.WoodMat;
            cart.BoundSegmentsArr[slotIdx] = Mathf.Max(1, target.Segments);
            cart.BoundExactLengthsM[slotIdx] = target.ExactLengthM;
            cart.BoundDiametersM[slotIdx] = target.DiameterM;
            cart.BoundMassesKg[slotIdx] = piece.MassKg;
            cart.BoundTenonEndMasks[slotIdx] = target.TenonEndMask;
            cart.BoundIsPlankSlots[slotIdx] = target.IsPlank;
            cart.BoundPlankCounts[slotIdx] = target.IsPlank ? 1 : 0;
            cart.BoundCargoKinds[slotIdx] = target.IsPlank ? CartCargoKind.LongPlank : CartCargoKind.RoundLog;
            cart.BoundInventoryItemKinds[slotIdx] = 0;

            RefreshBoundLogVisuals(cart, sharedVoxelMat);
            RigidTimberPhysicsTraceRecorder.Shared.FlushToJsonl(
                System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "Logs"));

            if (target.IsPlank)
            {
                feedback = $"🪵 Kalas ({target.ExactLengthM:F2}m) arabaya yüklendi ({cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots})! İndirmek için [E] basılı tutun.";
            }
            return true;
        }

        private static void TryBindGlbWheelTransforms(Transform root, out Transform? leftWheel, out Transform? rightWheel)
        {
            leftWheel = null;
            rightWheel = null;
            int childCount = root.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform c = root.GetChild(i);
                string n = c.name;
                if (n.IndexOf("wheel", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (leftWheel == null && (n.IndexOf("_l", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("left", StringComparison.OrdinalIgnoreCase) >= 0 || c.localPosition.x < 0f))
                    {
                        leftWheel = c;
                    }
                    else if (rightWheel == null)
                    {
                        rightWheel = c;
                    }
                }
            }
        }

        public int DisposeWithinRadius(Vector3 center, float radiusM)
        {
            float rSq = radiusM * radiusM;
            int removed = 0;
            for (int i = _carts.Count - 1; i >= 0; i--)
            {
                LogArchCartRuntime c = _carts[i];
                Vector3 d = c.Position - center;
                d.y = 0f;
                if (d.sqrMagnitude > rSq) continue;
                if (_activePullingCartIndex == i) _activePullingCartIndex = -1;
                else if (_activePullingCartIndex > i) _activePullingCartIndex--;
                if (c.RootGo != null) UnityEngine.Object.Destroy(c.RootGo);
                _carts.RemoveAt(i);
                removed++;
            }
            return removed;
        }

        public int CaptureCargoSnapshots(List<RevisionV4CargoCarrierSnapshot> dst)
        {
            int added = 0;
            for (int i = 0; i < _carts.Count; i++)
            {
                LogArchCartRuntime c = _carts[i];
                int primId = 0, primCnt = 0, secId = 0, secCnt = 0;
                for (int s = 0; s < c.State.BoundLogCount; s++)
                {
                    int itemId = c.BoundInventoryItemKinds[s] != 0
                        ? c.BoundInventoryItemKinds[s]
                        : (int)InventoryItemKind.LogDebarked;
                    if (primId == 0 || primId == itemId) { primId = itemId; primCnt++; }
                    else if (secId == 0 || secId == itemId) { secId = itemId; secCnt++; }
                }
                dst.Add(new RevisionV4CargoCarrierSnapshot
                {
                    CarrierId = c.State.CartId,
                    CarrierKind = RevisionV4CargoCarrierKind.LogAndSteelCart,
                    Position = new System.Numerics.Vector3(c.Position.x, c.Position.y, c.Position.z),
                    YawDegrees = c.YawDeg,
                    TareMassKg = c.State.EmptyCartMassKg,
                    CargoMassKg = Mathf.Max(0f, c.State.TotalMassKg - c.State.EmptyCartMassKg),
                    PrimaryItemId = primId,
                    PrimaryCount = primCnt,
                    SecondaryItemId = secId,
                    SecondaryCount = secCnt
                });
                added++;
            }
            return added;
        }

        private bool TryUnloadTopSlotToGround(
            LogArchCartRuntime cart,
            Stage1StructuralCollapseBridge collapseBridge,
            Stage1RigidTimberBridge? rigidTimberBridge,
            Material? sharedVoxelMat,
            out string feedback)
        {
            feedback = string.Empty;
            if (cart.State.BoundLogCount == 0) return false;

            int topIdx = cart.State.BoundLogCount - 1;
            byte woodMat = cart.BoundWoodMats[topIdx] != 0 ? cart.BoundWoodMats[topIdx] : MaterialIdCatalog.OakWood;
            float exactLen = cart.BoundExactLengthsM[topIdx] > 0.2f ? cart.BoundExactLengthsM[topIdx] : Mathf.Max(1, cart.BoundSegmentsArr[topIdx]);
            float diamM = cart.BoundDiametersM[topIdx] > 0.1f ? cart.BoundDiametersM[topIdx] : 0.42f;
            byte tenonMask = cart.BoundTenonEndMasks[topIdx];
            bool isPlank = cart.BoundIsPlankSlots[topIdx];
            int plankCount = Mathf.Max(1, cart.BoundPlankCounts[topIdx]);
            CartCargoKind cargoKind = cart.BoundCargoKinds[topIdx];

            if (!LogArchCartPhysics.TryUnbindTopCargo(ref cart.State, out _, out _, out _, out _, out _, out _))
            {
                return false;
            }

            Vector3 fwd = new Vector3(Mathf.Sin(cart.YawDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(cart.YawDeg * Mathf.Deg2Rad));
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            float logZOff = ComputeBoundLogLocalZOffset(Mathf.Max(1, Mathf.RoundToInt(exactLen)));
            float sideSpread = (topIdx - 1) * 0.22f;
            Vector3 dropCenter = cart.Position + fwd * logZOff + right * sideSpread;
            dropCenter.y = cart.Position.y + 0.36f;

            _lastUnloadedDropPosition = dropCenter;
            _rePickupCooldownUntilTime = Time.time + RePickupCooldownSec;

            if (LogArchCartPhysics.IsSteelCargoKind(cargoKind) && rigidTimberBridge != null)
            {
                LogArchCartPhysics.ResolveUnloadRigidSpec(cargoKind, out RigidTimberPieceKind rigidKind, out StructuralElementRole role, out byte defaultSteelMat);
                byte steelMat = woodMat != 0 && woodMat != MaterialIdCatalog.OakWood ? woodMat : defaultSteelMat;
                Quaternion beamRot = Quaternion.FromToRotation(Vector3.up, fwd);
                Vector3 halfExt = cargoKind == CartCargoKind.SteelXBraceAndDeck
                    ? new Vector3(0.45f, Mathf.Max(0.50f, exactLen * 0.5f), 0.06f)
                    : new Vector3(0.14f, Mathf.Max(0.50f, exactLen * 0.5f), 0.14f);
                rigidTimberBridge.TrySpawnDynamicFallingSchoolPiece(
                    dropCenter + Vector3.up * 0.12f,
                    beamRot,
                    halfExt,
                    rigidKind,
                    steelMat,
                    role,
                    isCylinder: false,
                    Vector3.zero,
                    Vector3.zero,
                    worldChunks: null,
                    sharedVoxelMat,
                    reason: "LogAndSteelCartUnloadSteel",
                    out _);
                feedback = $"🏗️ {LogArchCartPhysics.GetCargoTurkishLabel(cargoKind)} ({exactLen:F2}m) çelik parça olarak indirildi (Kalan: {cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots}).";
            }
            else if (LogArchCartPhysics.IsHeavyBeamCargo(cargoKind))
            {
                collapseBridge.SpawnExactLengthFallenLog(dropCenter, fwd, woodMat, exactLen, diamM, sharedVoxelMat, tenonMask);
                feedback = $"🏗️ {LogArchCartPhysics.GetCargoTurkishLabel(cargoKind)} ({exactLen:F2}m) indirildi (Kalan: {cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots}).";
            }
            else if (isPlank)
            {
                for (int pi = 0; pi < plankCount; pi++)
                {
                    collapseBridge.SpawnExactLengthFallenPlank(
                        dropCenter + Vector3.up * (pi * 0.08f), fwd, woodMat, exactLen, sharedVoxelMat);
                }
                feedback = $"🪵 Kalas ({exactLen:F2}m) indirildi (Kalan: {cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots}).";
            }
            else
            {
                collapseBridge.SpawnExactLengthFallenLog(dropCenter, fwd, woodMat, exactLen, diamM, sharedVoxelMat, tenonMask);
                feedback = $"🪵 Kütük ({exactLen:F2}m) indirildi (Kalan: {cart.State.BoundLogCount}/{LogArchCartPhysics.MaxLogSlots}).";
            }

            ClearSlotMetadata(cart, topIdx);
            RefreshBoundLogVisuals(cart, sharedVoxelMat);
            return true;
        }

        private void RemoveSlotAndShift(LogArchCartRuntime cart, int removeIdx, Material? sharedVoxelMat)
        {
            int count = cart.State.BoundLogCount;
            if ((uint)removeIdx >= (uint)count) return;

            for (int s = removeIdx; s < count - 1; s++)
            {
                cart.State.GetSlot(s + 1, out uint pid, out TimberWoodSpecies sp, out float len, out float diam, out float mass, out float cgZ);
                cart.State.SetSlot(s, pid, sp, len, diam, mass, cgZ);
                cart.State.SetSlotCargoKind(s, cart.State.GetSlotCargoKind(s + 1));
                cart.BoundWoodMats[s] = cart.BoundWoodMats[s + 1];
                cart.BoundSegmentsArr[s] = cart.BoundSegmentsArr[s + 1];
                cart.BoundExactLengthsM[s] = cart.BoundExactLengthsM[s + 1];
                cart.BoundDiametersM[s] = cart.BoundDiametersM[s + 1];
                cart.BoundMassesKg[s] = cart.BoundMassesKg[s + 1];
                cart.BoundTenonEndMasks[s] = cart.BoundTenonEndMasks[s + 1];
                cart.BoundIsPlankSlots[s] = cart.BoundIsPlankSlots[s + 1];
                cart.BoundPlankCounts[s] = cart.BoundPlankCounts[s + 1];
                cart.BoundCargoKinds[s] = cart.BoundCargoKinds[s + 1];
                cart.BoundInventoryItemKinds[s] = cart.BoundInventoryItemKinds[s + 1];
            }

            int last = count - 1;
            cart.State.ClearSlot(last);
            cart.State.BoundLogCount = (byte)last;
            cart.State.SyncAggregateFromSlots();
            LogArchCartPhysics.RecomputeCompoundMassAndBalance(ref cart.State, 0f);
            ClearSlotMetadata(cart, last);
            RefreshBoundLogVisuals(cart, sharedVoxelMat);
        }

        private static void ClearSlotMetadata(LogArchCartRuntime cart, int slotIdx)
        {
            if (cart.BoundLogVisualGos[slotIdx] != null)
            {
                UnityEngine.Object.Destroy(cart.BoundLogVisualGos[slotIdx]);
                cart.BoundLogVisualGos[slotIdx] = null;
            }
            cart.BoundWoodMats[slotIdx] = 0;
            cart.BoundSegmentsArr[slotIdx] = 0;
            cart.BoundExactLengthsM[slotIdx] = 0f;
            cart.BoundDiametersM[slotIdx] = 0f;
            cart.BoundMassesKg[slotIdx] = 0f;
            cart.BoundTenonEndMasks[slotIdx] = 0;
            cart.BoundIsPlankSlots[slotIdx] = false;
            cart.BoundPlankCounts[slotIdx] = 0;
            cart.BoundCargoKinds[slotIdx] = CartCargoKind.None;
            cart.BoundInventoryItemKinds[slotIdx] = 0;
        }

        public bool TryReleaseCart(out string feedback)
        {
            feedback = string.Empty;
            if (!IsPullingCart) return false;
            _activePullingCartIndex = -1;
            feedback = "🛞 Kütük El Arabası bırakıldı (takozlandı).";
            return true;
        }

        private static readonly RaycastHit[] s_terrainRayHits = new RaycastHit[16];
        private static int s_voxelTerrainLayer = -2;

        internal static bool TryRaycastRenderedTerrainY(float wx, float wz, float refY, out float hitY)
        {
            hitY = refY;
            if (s_voxelTerrainLayer == -2)
            {
                s_voxelTerrainLayer = LayerMask.NameToLayer("VoxelTerrain");
            }

            // Sifir C# string/GC: VoxelChunk_ arazi mesh'leri VoxelTerrain katmanindaki MeshCollider'lardir;
            // AnalyticalSafetyFloor_Temp BoxCollider oldugundan, BakedTimber/RigidTimber ise Default katmaninda oldugundan otomatik elenir.
            int layerMask = s_voxelTerrainLayer >= 0 ? (1 << s_voxelTerrainLayer) : ~0;
            Vector3 origin = new Vector3(wx, refY + 4.5f, wz);
            int count = UnityEngine.Physics.RaycastNonAlloc(origin, Vector3.down, s_terrainRayHits, 16.0f, layerMask, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider col = s_terrainRayHits[i].collider;
                if (col == null || col is not MeshCollider) continue;
                if (s_voxelTerrainLayer >= 0 && col.gameObject.layer != s_voxelTerrainLayer) continue;
                float py = s_terrainRayHits[i].point.y;
                if (py <= refY + 3.2f && py > bestY)
                {
                    bestY = py;
                    found = true;
                }
            }
            if (found) hitY = bestY;
            return found;
        }

        public void TickIdleCartsGravity(float dt, Dictionary<(int cx, int cz), uint[]> worldChunks)
        {
            if (_carts.Count == 0 || dt <= 1e-5f) return;
            for (int i = 0; i < _carts.Count; i++)
            {
                if (i == _activePullingCartIndex) continue;
                LogArchCartRuntime cart = _carts[i];
                float radY = cart.YawDeg * Mathf.Deg2Rad;
                Vector3 rightVec = new Vector3(Mathf.Cos(radY), 0f, -Mathf.Sin(radY));
                float refY = cart.Position.y + 1.5f;
                float yC = SampleTerrainY(worldChunks, cart.Position.x, cart.Position.z, refY);
                float yL = SampleTerrainY(worldChunks, cart.Position.x - rightVec.x * 0.72f, cart.Position.z - rightVec.z * 0.72f, refY);
                float yR = SampleTerrainY(worldChunks, cart.Position.x + rightVec.x * 0.72f, cart.Position.z + rightVec.z * 0.72f, refY);
                float groundY = Mathf.Max(yC, (yL + yR) * 0.5f);
                float rollDeg = Mathf.Clamp(Mathf.Atan2(yL - yR, 1.44f) * Mathf.Rad2Deg, -18f, 18f);

                if (cart.Position.y > groundY + 0.03f)
                {
                    cart.VerticalVelocity = Mathf.Max(-28f, cart.VerticalVelocity - 9.81f * dt);
                    cart.Position.y += cart.VerticalVelocity * dt;
                    if (cart.Position.y <= groundY)
                    {
                        cart.Position.y = groundY;
                        cart.VerticalVelocity = 0f;
                    }
                }
                else
                {
                    cart.Position.y = groundY;
                    cart.VerticalVelocity = 0f;
                }
                if (cart.RootGo != null)
                {
                    cart.RootGo.transform.position = cart.Position;
                    cart.RootGo.transform.rotation = Quaternion.Euler(0f, cart.YawDeg, rollDeg);
                }
            }
        }

        public void TickPulling(
            Vector3 playerPos,
            Vector3 playerForwardXZ,
            bool brakeHeld,
            float dt,
            Dictionary<(int cx, int cz), uint[]> worldChunks)
        {
            if (!IsPullingCart || dt <= 1e-5f) return;

            LogArchCartRuntime cart = _carts[_activePullingCartIndex];
            cart.State.BrakeEngaged = brakeHeld ? (byte)1 : (byte)0;

            Vector3 fwd = new Vector3(playerForwardXZ.x, 0f, playerForwardXZ.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();

            // GERCEK ROMORK / CEKME KOLU KINEMATIGI:
            // Cekme kolunun ucu (+2.10m) oyuncunun ellerine kilitli kalir; dingil kol uzunlugu (2.10m) arkasindan
            // dogal donus acisiyla kesintisiz takip eder (asla kopmaz, geride kalmaz!).
            const float handleLen = 2.05f;
            Vector3 handleTarget = playerPos - fwd * 0.25f;
            Vector3 axleToHandle = new Vector3(handleTarget.x - cart.Position.x, 0f, handleTarget.z - cart.Position.z);
            float curLen = axleToHandle.magnitude;
            Vector3 pullDir = curLen > 0.05f ? (axleToHandle / curLen) : fwd;

            Vector3 desiredAxleXZ = new Vector3(handleTarget.x - pullDir.x * handleLen, cart.Position.y, handleTarget.z - pullDir.z * handleLen);
            Vector3 delta = new Vector3(desiredAxleXZ.x - cart.Position.x, 0f, desiredAxleXZ.z - cart.Position.z);
            float stepMag = delta.magnitude;

            Vector3 nextPos = cart.Position;
            float nextYaw = Mathf.Atan2(pullDir.x, pullDir.z) * Mathf.Rad2Deg;

            if (stepMag > 0.005f)
            {
                float speedScale = Mathf.Clamp(cart.State.PullSpeedMultiplier, 0.12f, 1.0f);
                float brakeLimit = Mathf.Lerp(1.65f, 0.70f, Mathf.Clamp01(cart.State.BrakeResponseFactor));
                float maxMove = brakeHeld
                    ? (brakeLimit * dt)
                    : Mathf.Min(Mathf.Max(stepMag, 12f * speedScale * dt), 12f * speedScale * dt);
                Vector3 move = stepMag > maxMove ? (delta / stepMag) * maxMove : delta;
                Vector3 candPos = new Vector3(cart.Position.x + move.x, cart.Position.y, cart.Position.z + move.z);

                // Yalnizca gercek agac govdesi / dikey yapi engeli kontrolu (cimen yokuslar ASLA takilmaz!)
                int longestBoundSegs = cart.State.BoundLogCount > 0 ? Mathf.Max(1, Mathf.RoundToInt(cart.State.BoundLogLengthM)) : 0;
                if (!IsCartBlockedByObstacle(worldChunks, candPos, nextYaw, longestBoundSegs))
                {
                    nextPos = candPos;
                    cart.WheelSpinDeg = (cart.WheelSpinDeg + (move.magnitude / 0.48f) * Mathf.Rad2Deg) % 360f;
                }
                else
                {
                    Vector3 slideX = new Vector3(candPos.x, cart.Position.y, cart.Position.z);
                    Vector3 slideZ = new Vector3(cart.Position.x, cart.Position.y, candPos.z);
                    if (!IsCartBlockedByObstacle(worldChunks, slideX, nextYaw, longestBoundSegs))
                        nextPos = slideX;
                    else if (!IsCartBlockedByObstacle(worldChunks, slideZ, nextYaw, longestBoundSegs))
                        nextPos = slideZ;
                }
            }

            // 3 Noktali Tekerlek + Merkez Zemin Yuksekligi (gercek Surface Nets MeshCollider uzerinden — asla gomulmez/havada kalmaz!)
            float prevY = cart.Position.y;
            float radY = nextYaw * Mathf.Deg2Rad;
            Vector3 rightVec = new Vector3(Mathf.Cos(radY), 0f, -Mathf.Sin(radY));
            float refY = Mathf.Max(prevY, playerPos.y) + 1.5f;
            float yC = SampleTerrainY(worldChunks, nextPos.x, nextPos.z, refY);
            float yL = SampleTerrainY(worldChunks, nextPos.x - rightVec.x * 0.72f, nextPos.z - rightVec.z * 0.72f, refY);
            float yR = SampleTerrainY(worldChunks, nextPos.x + rightVec.x * 0.72f, nextPos.z + rightVec.z * 0.72f, refY);
            float groundY = Mathf.Max(yC, (yL + yR) * 0.5f);
            float rollDeg = Mathf.Clamp(Mathf.Atan2(yL - yR, 1.44f) * Mathf.Rad2Deg, -18f, 18f);
            nextPos.y = Mathf.Lerp(prevY, groundY, Mathf.Clamp01(22f * dt));

            float slopeSin = stepMag > 0.02f ? Mathf.Clamp((nextPos.y - prevY) / Mathf.Max(0.05f, stepMag), -0.6f, 0.6f) : 0f;
            LogArchCartPhysics.RecomputeCompoundMassAndBalance(ref cart.State, slopeSin);
            // Cekme kolunu oyuncunun bel/el yuksekligine gore hafifce eg (elde tutuyormus gibi gorunur!)
            float handTargetY = playerPos.y + 0.92f;
            float handleTipRestY = nextPos.y + 1.18f;
            float visualHandlePitch = Mathf.Clamp((handleTipRestY - handTargetY) * 14f, -18f, 18f);
            cart.Position = nextPos;
            cart.YawDeg = nextYaw;

            if (cart.RootGo != null)
            {
                cart.RootGo.transform.position = cart.Position;
                cart.RootGo.transform.rotation = Quaternion.Euler(0f, cart.YawDeg, rollDeg);
            }
            if (cart.ChassisTr != null)
            {
                float chassisPitch = cart.UsesGlbChassisVisual
                    ? Mathf.Clamp((cart.State.PitchTiltDeg + visualHandlePitch) * 0.25f, -5f, 5f)
                    : (cart.State.PitchTiltDeg + visualHandlePitch);
                cart.ChassisTr.localRotation = Quaternion.Euler(chassisPitch, 0f, 0f);
            }
            if (cart.LeftWheelTr != null)
            {
                cart.LeftWheelTr.localRotation = Quaternion.Euler(cart.WheelSpinDeg, 0f, 0f);
            }
            if (cart.RightWheelTr != null)
            {
                cart.RightWheelTr.localRotation = Quaternion.Euler(cart.WheelSpinDeg, 0f, 0f);
            }
        }

        internal static bool IsTreeOrVerticalObstacleVoxel(uint raw)
        {
            if (!Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(raw)) return false;
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            byte shape = VoxelBitUtility.GetShapeId(raw);
            if (shape == ArchitecturalShapeCatalog.OctagonalColumn ||
                MaterialIdCatalog.IsNaturalTreeWoodMaterial(mat))
            {
                return true;
            }
            return shape != 0;
        }

        private static bool IsCartBlockedByObstacle(
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            Vector3 cartPos,
            float yawDeg,
            int boundLogSegments)
        {
            float rad = yawDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
            Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
            int checkY1 = Mathf.FloorToInt(cartPos.y + 1.15f);
            int checkY2 = Mathf.FloorToInt(cartPos.y + 1.85f);

            // Sasi sol/sag tekerlek ve merkez noktalarini kontrol et
            for (int side = -1; side <= 1; side++)
            {
                Vector3 p = cartPos + right * (side * 0.85f);
                if (IsSolidObstacleAt(worldChunks, p.x, checkY1, p.z) ||
                    IsSolidObstacleAt(worldChunks, p.x, checkY2, p.z))
                {
                    return true;
                }
            }

            // Bagli uzun kutugun on ve arka govdesini kontrol et (agaclara carpip takilsin!)
            if (boundLogSegments > 0)
            {
                float zOff = ComputeBoundLogLocalZOffset(boundLogSegments);
                float halfL = boundLogSegments * 0.5f;
                int samples = Mathf.Clamp(boundLogSegments, 2, 10);
                for (int i = 0; i <= samples; i++)
                {
                    float localZ = (zOff - halfL) + (boundLogSegments * (i / (float)samples));
                    Vector3 lp = cartPos + fwd * localZ;
                    if (IsSolidObstacleAt(worldChunks, lp.x, checkY1, lp.z) ||
                        IsSolidObstacleAt(worldChunks, lp.x, checkY2, lp.z))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsSolidObstacleAt(Dictionary<(int cx, int cz), uint[]> worldChunks, float wx, int wy, float wz)
        {
            int ix = Mathf.FloorToInt(wx);
            int iz = Mathf.FloorToInt(wz);
            int cx = ix >> 4;
            int cz = iz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;
            int maxY = voxels.Length >> 8;
            if (wy < 1 || wy >= maxY) return false;
            int lx = ix - (cx << 4);
            int lz = iz - (cz << 4);
            uint raw = voxels[(wy << 8) | (lz << 4) | lx];
            // Yalnizca agac govdeleri ve dikey yapilar arabayi durdurur; dogal cimen/toprak yokuslari ASLA durdurmaz!
            return Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(raw) && IsTreeOrVerticalObstacleVoxel(raw);
        }

        internal static float SampleTerrainY(Dictionary<(int cx, int cz), uint[]> worldChunks, float wx, float wz, float refY)
        {
            // 1) Oncelikle gercek render edilen Surface Nets VoxelChunk_ MeshCollider yuzeyini milimetrik oku!
            if (TryRaycastRenderedTerrainY(wx, wz, refY, out float meshGroundY))
            {
                return meshGroundY;
            }

            if (worldChunks == null || worldChunks.Count == 0)
            {
                return Stratocraft.WorldGen.Generators.StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
            }

            int ix = Mathf.FloorToInt(wx);
            int iz = Mathf.FloorToInt(wz);
            int cx = ix >> 4;
            int cz = iz >> 4;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null)
            {
                return Stratocraft.WorldGen.Generators.StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
            }

            int lx = ix - (cx << 4);
            int lz = iz - (cz << 4);
            int col = (lz << 4) | lx;
            int maxY = voxels.Length >> 8;
            int startY = Mathf.Clamp(Mathf.RoundToInt(refY) + 12, 2, maxY - 3);
            for (int y = startY; y >= 1; y--)
            {
                uint raw = voxels[(y << 8) | col];
                if (!Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(raw)) continue;
                // Agac govdesi / dikey engel asla zemin sayilmaz!
                if (IsTreeOrVerticalObstacleVoxel(raw)) continue;

                uint above = (y + 1 < maxY) ? voxels[((y + 1) << 8) | col] : 0u;
                // Ust voksel kati zemin ise (yokus/tepe ici) aramaya devam et; arabayi topragin icine gomme!
                if (Stage1PlayerMovementBridge.IsHardCollisionVoxelPure(above) && !IsTreeOrVerticalObstacleVoxel(above))
                {
                    continue;
                }
                return Stage1PlayerMovementBridge.GetVoxelWalkableTopYPure(raw, above, y);
            }
            return refY;
        }

        private static float ComputeBoundLogLocalZOffset(int segments)
        {
            // Kutugun on ucu asla cekme kolu ucunun (+1.35m) onune gecmez -> oyuncunun icinden gecme %0!
            float halfL = segments * 0.5f;
            return Mathf.Min(0.0f, 1.30f - halfL);
        }

        private bool BuildLogArchChassisVisual(GameObject chassisGo, Material? sharedMat, out int emittedTris)
        {
            Mesh? glbMesh = StructureRoleGlbRegistry.LoadConstructionRevisionGlbMeshCached(CartGlbAssetId);
            if (glbMesh != null &&
                glbMesh.vertexCount > 0 &&
                !glbMesh.name.StartsWith("ArchFallback_", StringComparison.Ordinal))
            {
                chassisGo.AddComponent<MeshFilter>().sharedMesh = glbMesh;
                MeshRenderer glbMr = chassisGo.AddComponent<MeshRenderer>();
                if (sharedMat != null) glbMr.sharedMaterial = sharedMat;
                emittedTris = glbMesh.subMeshCount > 0 ? (int)(glbMesh.GetIndexCount(0) / 3u) : (glbMesh.vertexCount / 3);
                return true;
            }

            _meshScratch.Clear();
            // Genis A-kemer dingil yedek mesh (1:1 kalin tam boy kutuk rahat sigsin: +/-0.95m, kemer yuksekligi 1.55m)
            AddColoredBox(_meshScratch, new Vector3(-0.96f, 0.48f, -0.07f), new Vector3(-0.62f, 0.58f, 0.07f), MaterialIdCatalog.IronTieBeamBlock);
            AddColoredBox(_meshScratch, new Vector3(0.62f, 0.48f, -0.07f), new Vector3(0.96f, 0.58f, 0.07f), MaterialIdCatalog.IronTieBeamBlock);
            AddColoredBox(_meshScratch, new Vector3(-0.72f, 0.52f, -0.08f), new Vector3(-0.56f, 1.54f, 0.08f), MaterialIdCatalog.TreatedTimberBeam);
            AddColoredBox(_meshScratch, new Vector3(0.56f, 0.52f, -0.08f), new Vector3(0.72f, 1.54f, 0.08f), MaterialIdCatalog.TreatedTimberBeam);
            AddColoredBox(_meshScratch, new Vector3(-0.74f, 1.40f, -0.09f), new Vector3(0.74f, 1.56f, 0.09f), MaterialIdCatalog.TreatedTimberBeam);
            // Cekme kolu (+Z oyuncuya dogru 2.15m)
            AddColoredBox(_meshScratch, new Vector3(-0.06f, 1.12f, 0.00f), new Vector3(0.06f, 1.24f, 2.10f), MaterialIdCatalog.WoodPlank);
            AddColoredBox(_meshScratch, new Vector3(-0.38f, 1.13f, 2.02f), new Vector3(0.38f, 1.23f, 2.14f), MaterialIdCatalog.TreatedTimberBeam);

            emittedTris = _meshScratch.Count;
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, "Mesh_LogArchChassis");
            chassisGo.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = chassisGo.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;
            return false;
        }

        private GameObject CreateWheelVisual(string name, Vector3 localPos, Transform parent, Material? sharedMat, out int wheelTris)
        {
            GameObject wheel = new GameObject(name);
            wheel.transform.SetParent(parent, false);
            float xSign = localPos.x < 0f ? -1f : 1f;
            wheel.transform.localPosition = new Vector3(xSign * 0.94f, 0.52f, 0f);

            _meshScratch.Clear();
            // 12 dilimli gercek dairesel ahsap tekerlek janti (r = 0.50m) + 6 parmaklik + demir gobek
            const int rimSegs = 12;
            const float rOuter = 0.50f;
            const float rInner = 0.40f;
            const float halfW = 0.065f;
            for (int i = 0; i < rimSegs; i++)
            {
                float a0 = (2f * Mathf.PI * i) / rimSegs;
                float a1 = (2f * Mathf.PI * (i + 1)) / rimSegs;
                float c0 = Mathf.Cos(a0), s0 = Mathf.Sin(a0);
                float c1 = Mathf.Cos(a1), s1 = Mathf.Sin(a1);

                Vector3 o0L = new Vector3(-halfW, s0 * rOuter, c0 * rOuter);
                Vector3 o1L = new Vector3(-halfW, s1 * rOuter, c1 * rOuter);
                Vector3 o0R = new Vector3(halfW, s0 * rOuter, c0 * rOuter);
                Vector3 o1R = new Vector3(halfW, s1 * rOuter, c1 * rOuter);
                Vector3 i0L = new Vector3(-halfW, s0 * rInner, c0 * rInner);
                Vector3 i1L = new Vector3(-halfW, s1 * rInner, c1 * rInner);
                Vector3 i0R = new Vector3(halfW, s0 * rInner, c0 * rInner);
                Vector3 i1R = new Vector3(halfW, s1 * rInner, c1 * rInner);

                Vector3 nOut = new Vector3(0f, (s0 + s1) * 0.5f, (c0 + c1) * 0.5f).normalized;
                EmitQuad(_meshScratch, o0L, o1L, o1R, o0R, nOut, MaterialIdCatalog.IronTieBeamBlock);
                EmitQuad(_meshScratch, i0R, i1R, i1L, i0L, -nOut, MaterialIdCatalog.WoodPlank);
                EmitQuad(_meshScratch, i0L, o0L, o1L, i1L, Vector3.left, MaterialIdCatalog.WoodPlank);
                EmitQuad(_meshScratch, o0R, i0R, i1R, o1R, Vector3.right, MaterialIdCatalog.WoodPlank);
            }
            // Parmakliklar + demir gobek
            AddColoredBox(_meshScratch, new Vector3(-0.04f, -0.40f, -0.045f), new Vector3(0.04f, 0.40f, 0.045f), MaterialIdCatalog.TreatedTimberBeam);
            AddColoredBox(_meshScratch, new Vector3(-0.04f, -0.045f, -0.40f), new Vector3(0.04f, 0.045f, 0.40f), MaterialIdCatalog.TreatedTimberBeam);
            AddColoredBox(_meshScratch, new Vector3(-0.09f, -0.11f, -0.11f), new Vector3(0.09f, 0.11f, 0.11f), MaterialIdCatalog.IronTieBeamBlock);

            wheelTris = _meshScratch.Count;
            Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_{name}");
            wheel.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = wheel.AddComponent<MeshRenderer>();
            if (sharedMat != null) mr.sharedMaterial = sharedMat;
            return wheel;
        }

        private void RefreshBoundLogVisuals(LogArchCartRuntime cart, Material? sharedMat)
        {
            for (int i = 0; i < LogArchCartRuntime.MaxLogSlots; i++)
            {
                if (cart.BoundLogVisualGos[i] != null)
                {
                    UnityEngine.Object.Destroy(cart.BoundLogVisualGos[i]);
                    cart.BoundLogVisualGos[i] = null;
                }
            }

            int count = Mathf.Clamp(cart.State.BoundLogCount, 0, LogArchCartRuntime.MaxLogSlots);
            if (count == 0) return;

            float r0 = Mathf.Clamp((cart.BoundDiametersM[0] > 0.1f ? cart.BoundDiametersM[0] : 0.42f) * 0.5f, 0.12f, 0.28f);
            float r1 = count > 1
                ? Mathf.Clamp((cart.BoundDiametersM[1] > 0.1f ? cart.BoundDiametersM[1] : 0.42f) * 0.5f, 0.12f, 0.28f)
                : r0;
            float rAvg = (r0 + r1) * 0.5f;

            for (int s = 0; s < count; s++)
            {
                int segments = Mathf.Max(1, cart.BoundSegmentsArr[s]);
                float exactLen = cart.BoundExactLengthsM[s] > 0.2f ? cart.BoundExactLengthsM[s] : segments;
                bool isPlank = cart.BoundIsPlankSlots[s];
                CartCargoKind cargoKind = cart.BoundCargoKinds[s];
                byte woodMat = cart.BoundWoodMats[s] != 0
                    ? cart.BoundWoodMats[s]
                    : (isPlank ? MaterialIdCatalog.WoodPlank : MaterialIdCatalog.OakWood);

                _meshScratch.Clear();
                if (cargoKind == CartCargoKind.SteelHBeamColumn)
                {
                    // I / H-profil celik kolon/kiris (ust + alt flans + orta govde)
                    float halfY = segments * 0.5f;
                    byte steelMat = woodMat != 0 ? woodMat : MaterialIdCatalog.StructuralSteelHBeam;
                    AddColoredBox(_meshScratch, new Vector3(-0.15f, -halfY, -0.15f), new Vector3(0.15f, halfY, -0.10f), steelMat);
                    AddColoredBox(_meshScratch, new Vector3(-0.15f, -halfY,  0.10f), new Vector3(0.15f, halfY,  0.15f), steelMat);
                    AddColoredBox(_meshScratch, new Vector3(-0.035f, -halfY, -0.10f), new Vector3(0.035f, halfY, 0.10f), steelMat);
                }
                else if (cargoKind == CartCargoKind.SteelXBraceAndDeck)
                {
                    float halfY = segments * 0.5f;
                    byte deckMat = woodMat != 0 ? woodMat : MaterialIdCatalog.CorrugatedSteelDeck;
                    AddColoredBox(_meshScratch, new Vector3(-0.24f, -halfY, -0.05f), new Vector3(0.24f, halfY, 0.05f), deckMat);
                    AddColoredBox(_meshScratch, new Vector3(-0.26f, -halfY, -0.08f), new Vector3(-0.19f, halfY, 0.08f), MaterialIdCatalog.Steel);
                    AddColoredBox(_meshScratch, new Vector3( 0.19f, -halfY, -0.08f), new Vector3( 0.26f, halfY, 0.08f), MaterialIdCatalog.Steel);
                }
                else if (cargoKind == CartCargoKind.TimberBeam || cargoKind == CartCargoKind.GroovedTimberPost)
                {
                    float halfY = segments * 0.5f;
                    byte beamMat = woodMat != 0 ? woodMat : MaterialIdCatalog.TreatedTimberBeam;
                    AddColoredBox(_meshScratch, new Vector3(-0.14f, -halfY, -0.14f), new Vector3(0.14f, halfY, 0.14f), beamMat);
                }
                else if (isPlank)
                {
                    float halfY = segments * 0.5f;
                    AddColoredBox(_meshScratch, new Vector3(-0.22f, -halfY, -0.06f), new Vector3(0.22f, halfY, 0.06f), MaterialIdCatalog.WoodPlank);
                }
                else
                {
                    for (int seg = 0; seg < segments; seg++)
                    {
                        float offsetY = seg - (segments - 1) * 0.5f;
                        HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                            new System.Numerics.Vector3(-0.5f, offsetY - 0.5f, -0.5f),
                            woodMat,
                            ArchitecturalShapeCatalog.OctagonalColumn,
                            0,
                            1,
                            _meshScratch,
                            extendFoundationSkirt: false);
                    }
                }

                string visName = LogArchCartPhysics.IsHeavyBeamCargo(cargoKind)
                    ? $"BoundBeam_{cargoKind}_{s}_{segments}m"
                    : (isPlank ? $"BoundPlank_{s}_{segments}m" : $"BoundFullLog_{s}_{segments}m");
                GameObject logVis = new GameObject(visName);
                if (cart.ChassisTr != null) logVis.transform.SetParent(cart.ChassisTr, false);

                float xOff = 0f;
                float yOff = 0.72f;
                if (count >= 2)
                {
                    if (s == 0)
                    {
                        xOff = -r0 * 0.95f;
                        yOff = 0.68f;
                    }
                    else if (s == 1)
                    {
                        xOff = r1 * 0.95f;
                        yOff = 0.68f;
                    }
                    else
                    {
                        xOff = 0f;
                        yOff = 0.68f + 1.73f * rAvg;
                    }
                }

                float zOffset = ComputeBoundLogLocalZOffset(segments);
                logVis.transform.localPosition = new Vector3(xOff, yOff, zOffset);
                logVis.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                logVis.transform.localScale = isPlank
                    ? new Vector3(0.85f, exactLen / segments, 0.85f)
                    : new Vector3(1f, exactLen / segments, 1f);

                Mesh m = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_meshScratch, $"Mesh_BoundSlot_{s}_{segments}m");
                logVis.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = logVis.AddComponent<MeshRenderer>();
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                cart.BoundLogVisualGos[s] = logVis;
            }
        }

        private static void AddColoredBox(
            List<FacetedVoxelTriangle> dst,
            Vector3 min,
            Vector3 max,
            byte matId)
        {
            EmitQuad(dst, new Vector3(min.x, min.y, min.z), new Vector3(min.x, max.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, min.y, min.z), Vector3.back, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, min.y, max.z), Vector3.forward, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, max.y, max.z), new Vector3(min.x, max.y, min.z), new Vector3(min.x, min.y, min.z), Vector3.left, matId);
            EmitQuad(dst, new Vector3(max.x, min.y, min.z), new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, min.y, max.z), Vector3.right, matId);
            EmitQuad(dst, new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z), new Vector3(max.x, max.y, max.z), new Vector3(max.x, max.y, min.z), Vector3.up, matId);
            EmitQuad(dst, new Vector3(min.x, min.y, max.z), new Vector3(min.x, min.y, min.z), new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z), Vector3.down, matId);
        }

        private static void EmitQuad(
            List<FacetedVoxelTriangle> dst,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 n, byte matId)
        {
            var va = new System.Numerics.Vector3(a.x, a.y, a.z);
            var vb = new System.Numerics.Vector3(b.x, b.y, b.z);
            var vc = new System.Numerics.Vector3(c.x, c.y, c.z);
            var vd = new System.Numerics.Vector3(d.x, d.y, d.z);
            var vn = new System.Numerics.Vector3(n.x, n.y, n.z);
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vb, V2 = vc, Normal = vn, MaterialId = matId, Temperature = 0, FacetShade = 210, AmbientOcclusion = 255 });
            dst.Add(new FacetedVoxelTriangle { V0 = va, V1 = vc, V2 = vd, Normal = vn, MaterialId = matId, Temperature = 0, FacetShade = 210, AmbientOcclusion = 255 });
        }
    }
}
#endif
