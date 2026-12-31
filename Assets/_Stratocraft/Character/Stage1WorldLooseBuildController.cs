#nullable enable
#if UNITY_5_3_OR_NEWER
using System; using Stratocraft.Contracts.Items;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Systems;
using Stratocraft.Voxel.Jobs;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;
using UnityEngine;
using UnityEngine.Rendering;
using SysVec3 = System.Numerics.Vector3;
using SysQuat = System.Numerics.Quaternion;

namespace Stratocraft.Character
{
    /// <summary>
    /// Dogal gevsek parcalar (dal, kav, tas, kil, koruk, tekerlek) ve kamp atesi / komur ocagi / izabe firini
    /// (Bloomery) fiziksel parca kumesi yonetimi. Tum moduler ve birlesik bina insasi tekil Stage1RigidTimberBridge
    /// otoritesine devredilmistir (sifir geriye donuk paralel yapi sistemi).
    /// </summary>
    public sealed class WorldLooseBuildSystem : ISolidStructureCollisionProvider
    {
        public WorldLooseBuildSystem()
        {
            SotfStructureCollisionRegistry.ActiveProvider = this;
        }

        public struct WorldLoosePartInstance
        {
            public int InstanceId;
            public InventoryItemKind ItemKind;
            public LooseBuildPartKind PartKind;
            public byte SubId;
            public PhysicalItemShapeDna ShapeDna;
            public Vector3 Position;
            public Quaternion Rotation;
            public uint BoundStationId;
            public GameObject? VisualGo;
            public MeshFilter? MeshFilter;
            public MeshRenderer? MeshRenderer;
        }

        private const int MaxLoosePartsInWorld = 512;
        private const float MaxPlaceReachMeters = 3.25f;

        private static readonly Dictionary<byte, Mesh> CachedTimberLogMeshes = new(8);
        private static readonly List<FacetedVoxelTriangle> SharedLogBuildTris = new(128);
        private static Material? _sharedModularMatteMaterial;
        private static bool _sharedModularMatteMaterialConfigured;
        private static Material? _sharedModularMatteLastFallback;
        private static Material? _sharedGhostHologramMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticCachesOnSubsystemRegistration()
        {
            CachedTimberLogMeshes.Clear();
            SharedLogBuildTris.Clear();
            _sharedModularMatteMaterial = null;
            _sharedModularMatteMaterialConfigured = false;
            _sharedModularMatteLastFallback = null;
            _sharedGhostHologramMaterial = null;
        }

        private static readonly Action<Stage1HolsterAndBackpackController, bool>? SetIsCarryingShoulderLogDelegate =
            CreatePropertySetter<Stage1HolsterAndBackpackController, bool>(nameof(Stage1HolsterAndBackpackController.IsCarryingShoulderLog));

        private static readonly Action<Stage1HolsterAndBackpackController, byte>? SetShoulderLogMaterialIdDelegate =
            CreatePropertySetter<Stage1HolsterAndBackpackController, byte>(nameof(Stage1HolsterAndBackpackController.ShoulderLogMaterialId));

        private static Action<TTarget, TValue>? CreatePropertySetter<TTarget, TValue>(string propertyName)
        {
            var prop = typeof(TTarget).GetProperty(
                propertyName,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var setter = prop?.GetSetMethod(nonPublic: true);
            if (setter == null) return null;
            return (Action<TTarget, TValue>)Delegate.CreateDelegate(typeof(Action<TTarget, TValue>), setter);
        }

        private readonly List<WorldLoosePartInstance> _parts = new(128);
        private LoosePartPoint[] _pointCloudScratch = new LoosePartPoint[128];
        private LooseLogSupportState[] _partSupportStates = new LooseLogSupportState[128];
        private int _nextInstanceId = 1;
        private float _userPlacementYawDeg;
        private float _kneeSnapAnimTimer;

        private Transform? _containerRoot;
        private GameObject? _ghostPreviewGo;
        private MeshFilter? _ghostPreviewMf;
        private MeshRenderer? _ghostPreviewMr;
        private PhysicalItemArchetype _lastGhostArchetype;
        private byte _lastGhostSubId;
        private ulong _lastGhostSeedKey;
        private bool _lastGhostWasTimberLog;

        public IReadOnlyList<WorldLoosePartInstance> Parts => _parts;
        public bool ConsumedRightClickCancelThisFrame { get; private set; }
        public bool IsKneeSnapAnimActive => _kneeSnapAnimTimer > 0.001f;
        public bool HasValidGhostPlacement { get; private set; }
        public Vector3 CurrentGhostWorldPosition { get; private set; }
        public InventoryItemKind CurrentGhostItemKind { get; private set; }
        public LogPlacementOrientation CurrentLogOrientation { get; private set; } = LogPlacementOrientation.HorizontalWall;
        public bool SuppressSoilLoosePreview { get; set; }
        public Action? OnShoulderLogConsumed { get; set; }

        public bool CancelActiveBuildPlacement(
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            Stage1MatterCrystalAndMiningController? miningCtrl = null,
            bool emptyHotbarSelectionIfHammer = true,
            string? customFeedback = null)
        {
            _ = holsterCtrl;
            _ = emptyHotbarSelectionIfHammer;
            bool wasActive = HasValidGhostPlacement;
            HideGhostPreview();

            if (wasActive && miningCtrl != null && !string.IsNullOrEmpty(customFeedback))
            {
                miningCtrl.LastFeedbackText = customFeedback!;
            }
            return wasActive;
        }

        public LogPlacementOrientation CycleLogPlacementOrientation()
        {
            CurrentLogOrientation = CurrentLogOrientation switch
            {
                LogPlacementOrientation.HorizontalWall => LogPlacementOrientation.VerticalPalisade,
                LogPlacementOrientation.VerticalPalisade => LogPlacementOrientation.OverheadBeam,
                _ => LogPlacementOrientation.HorizontalWall
            };
            return CurrentLogOrientation;
        }

        public static LooseBuildPartKind MapItemToLoosePartKind(InventoryItemKind kind) => kind switch
        {
            InventoryItemKind.Stick => LooseBuildPartKind.Stick,
            InventoryItemKind.PlantFiber => LooseBuildPartKind.PlantFiber,
            InventoryItemKind.LeafPile => LooseBuildPartKind.LeafPile,
            InventoryItemKind.SplitFirewood => LooseBuildPartKind.SplitFirewood,
            InventoryItemKind.RoughStoneChunk => LooseBuildPartKind.RoughStoneChunk,
            InventoryItemKind.LooseDirtClod => LooseBuildPartKind.LooseDirtClod,
            InventoryItemKind.ClayLump => LooseBuildPartKind.ClayLump,
            InventoryItemKind.SandPile => LooseBuildPartKind.SandPile,
            InventoryItemKind.WoodenWheel => LooseBuildPartKind.WoodenWheel,
            InventoryItemKind.ClayTuyerePipe => LooseBuildPartKind.ClayTuyerePipe,
            InventoryItemKind.LeatherBellows => LooseBuildPartKind.LeatherBellows,
            InventoryItemKind.ClayCruciblePot => LooseBuildPartKind.ClayCruciblePot,
            InventoryItemKind.CharcoalChunk => LooseBuildPartKind.CharcoalChunk,
            InventoryItemKind.RoastedOreChunk => LooseBuildPartKind.RoastedOreChunk,
            InventoryItemKind.CrushedOrePowder => LooseBuildPartKind.CrushedOrePowder,
            InventoryItemKind.IronBloomSponge => LooseBuildPartKind.IronBloomSponge,
            InventoryItemKind.WindmillSailPanel => LooseBuildPartKind.WindmillSailPanel,
            _ => LooseBuildPartKind.None
        };

        public static bool IsLoosePlaceableNaturalItem(InventoryItemKind kind) =>
            MapItemToLoosePartKind(kind) != LooseBuildPartKind.None;

        private static bool IsSoilLoosePreviewItem(in VisualInventorySlot slot)
        {
            if (slot.Kind == InventoryItemKind.LooseDirtClod ||
                slot.Kind == InventoryItemKind.ClayLump ||
                slot.Kind == InventoryItemKind.SandPile)
            {
                return true;
            }
            PhysicalItemArchetype arch = slot.MapToPhysicalArchetype();
            return arch == PhysicalItemArchetype.DirtClod ||
                   arch == PhysicalItemArchetype.ClayLump ||
                   arch == PhysicalItemArchetype.SandMound;
        }

        public ReadOnlySpan<LoosePartPoint> SnapshotPointCloud()
        {
            int count = _parts.Count;
            if (_pointCloudScratch.Length < count)
            {
                _pointCloudScratch = new LoosePartPoint[Mathf.NextPowerOfTwo(count)];
            }

            for (int i = 0; i < count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                _pointCloudScratch[i] = new LoosePartPoint
                {
                    InstanceId = p.InstanceId,
                    Kind = p.PartKind,
                    Position = new SysVec3(p.Position.x, p.Position.y, p.Position.z),
                    Rotation = new SysQuat(p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w),
                    ShapeDna = p.ShapeDna,
                    BoundStationId = p.BoundStationId
                };
            }

            return _pointCloudScratch.AsSpan(0, count);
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
            bool rightClickConsumedExternally)
        {
            SotfStructureCollisionRegistry.ActiveProvider = this;
            ConsumedRightClickCancelThisFrame = false;

            if (_kneeSnapAnimTimer > 0f)
            {
                _kneeSnapAnimTimer = Mathf.Max(0f, _kneeSnapAnimTimer - dt);
            }

            StepLooseTimberLogGravity(dt, worldChunks);

            if (holsterCtrl.IsCarryingShoulderLog)
            {
                HideGhostPreview();
                return;
            }

            VisualInventorySlot activeSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
            bool canLoosePlace = !uiBlocked &&
                                 !miningCtrl.IsCrystalActive &&
                                 !activeSlot.IsEmpty &&
                                 IsLoosePlaceableNaturalItem(activeSlot.Kind);

            if (!canLoosePlace || cam == null || (SuppressSoilLoosePreview && IsSoilLoosePreviewItem(in activeSlot)))
            {
                HideGhostPreview();
                return;
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                float stepDeg = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 15f : 35f;
                _userPlacementYawDeg = Mathf.Repeat(_userPlacementYawDeg + stepDeg, 360f);
            }

            if (!TrySampleAimSurface(cam, playerTransform.position, miningCtrl, worldChunks, out Vector3 surfPt, out Vector3 surfNrm))
            {
                HideGhostPreview();
                return;
            }

            LooseBuildPartKind partKind = MapItemToLoosePartKind(activeSlot.Kind);
            PhysicalItemShapeDna slotDna = activeSlot.GetEffectiveShapeDna();
            ReadOnlySpan<LoosePartPoint> cloud = SnapshotPointCloud();

            WorldLoosePlacementMath.ComputePlacementPose(
                partKind,
                in slotDna,
                new SysVec3(surfPt.x, surfPt.y, surfPt.z),
                new SysVec3(surfNrm.x, surfNrm.y, surfNrm.z),
                _userPlacementYawDeg,
                cloud,
                out SysVec3 outPos,
                out SysQuat outRot,
                out PhysicalItemShapeDna outDna,
                out bool willSnapStick,
                out bool willStack);

            Vector3 finalPos = new Vector3(outPos.X, outPos.Y, outPos.Z);
            Quaternion finalRot = new Quaternion(outRot.X, outRot.Y, outRot.Z, outRot.W);

            HasValidGhostPlacement = true;
            CurrentGhostWorldPosition = finalPos;
            CurrentGhostItemKind = activeSlot.Kind;
            UpdateGhostVisual(in activeSlot, in outDna, finalPos, finalRot, sharedVoxelMat);

            if (!rightClickConsumedExternally && Input.GetMouseButtonDown(1))
            {
                PlacePartFromActiveSlot(
                    in activeSlot, partKind, in outDna, finalPos, finalRot,
                    willSnapStick, willStack, miningCtrl, holsterCtrl, combatBridge, sharedVoxelMat);
            }
        }

        public bool TryPlaceCarriedShoulderLogDirect(
            Vector3 surfacePoint,
            Vector3 surfaceNormal,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Material? sharedMat,
            out int spawnedInstanceId)
        {
            spawnedInstanceId = -1;
            if (!holsterCtrl.IsCarryingShoulderLog) return false;

            byte woodMat = holsterCtrl.ShoulderLogMaterialId != 0
                ? holsterCtrl.ShoulderLogMaterialId
                : MaterialIdCatalog.OakWood;
            PhysicalItemShapeDna logDna = PhysicalItemShapeDna.CreateFromWorldCoord(
                Mathf.RoundToInt(surfacePoint.x * 4f),
                Mathf.RoundToInt(surfacePoint.y * 4f),
                Mathf.RoundToInt(surfacePoint.z * 4f),
                (uint)_nextInstanceId).WithStage((byte)CurrentLogOrientation);

            ReadOnlySpan<LoosePartPoint> cloud = SnapshotPointCloud();
            MindStructureClusterValidator.ComputeTimberLogPlacementPose(
                CurrentLogOrientation,
                in logDna,
                new SysVec3(surfacePoint.x, surfacePoint.y, surfacePoint.z),
                new SysVec3(surfaceNormal.x, surfaceNormal.y, surfaceNormal.z),
                _userPlacementYawDeg,
                cloud,
                out SysVec3 outPos,
                out SysQuat outRot,
                out PhysicalItemShapeDna outDna,
                out bool stacked);

            Vector3 finalPos = new Vector3(outPos.X, outPos.Y, outPos.Z);
            Quaternion finalRot = new Quaternion(outRot.X, outRot.Y, outRot.Z, outRot.W);
            spawnedInstanceId = PlaceCarriedShoulderLog(
                woodMat, in outDna, finalPos, finalRot, stacked, miningCtrl, holsterCtrl, sharedMat);
            return spawnedInstanceId > 0;
        }

        private int PlaceCarriedShoulderLog(
            byte woodMat,
            in PhysicalItemShapeDna finalDna,
            Vector3 worldPos,
            Quaternion worldRot,
            bool stacked,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Material? sharedMat)
        {
            int id = SpawnBoundOrLoosePartDirect(
                InventoryItemKind.SplitFirewood,
                LooseBuildPartKind.FallenTreeLog,
                woodMat,
                in finalDna,
                worldPos,
                worldRot,
                0u,
                sharedMat);

            SetIsCarryingShoulderLogDelegate?.Invoke(holsterCtrl, false);
            OnShoulderLogConsumed?.Invoke();
            HideGhostPreview();

            string orientLabel = MindStructureClusterValidator.GetLogOrientationDisplayName(CurrentLogOrientation);
            miningCtrl.LastFeedbackText = stacked
                ? $"🪵 2m Ağaç Kütüğü ({orientLabel}) mevcut kütüklerin üzerine kenetlendi!"
                : $"🪵 2m Ağaç Kütüğü ({orientLabel}) zemine yerleştirildi! ([E] Tekrar Omuzla | [R] Yön)";
            return id;
        }

        private void PlacePartFromActiveSlot(
            in VisualInventorySlot activeSlot,
            LooseBuildPartKind partKind,
            in PhysicalItemShapeDna finalDna,
            Vector3 worldPos,
            Quaternion worldRot,
            bool snappedStick,
            bool stacked,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Material? sharedMat)
        {
            InventoryItemKind itemKind = activeSlot.Kind;
            byte subId = activeSlot.SubId;
            string itemLabel = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in activeSlot, combatBridge);

            if (!holsterCtrl.IsCreativeMode)
            {
                if (!holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1))
                {
                    return;
                }
                holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
            }

            SpawnBoundOrLoosePartDirect(itemKind, partKind, subId, in finalDna, worldPos, worldRot, 0u, sharedMat);

            if (snappedStick)
            {
                _kneeSnapAnimTimer = 0.25f;
                miningCtrl.LastFeedbackText =
                    "🪵 Kuru Dal dizde kırıldı ve kavın üzerine konik çadır (teepee) açısıyla yaslandı!";
            }
            else if (stacked)
            {
                miningCtrl.LastFeedbackText =
                    $"🪨 {itemLabel} mevcut parçaların üzerine istiflendi! ([E] Geri Al | [R] Döndür)";
            }
            else
            {
                miningCtrl.LastFeedbackText =
                    $"🌿 {itemLabel} zemine yerleştirildi! ([E] Geri Al | [R] Döndür)";
            }
        }

        public int SpawnBoundOrLoosePartDirect(
            InventoryItemKind itemKind,
            LooseBuildPartKind partKind,
            byte subId,
            in PhysicalItemShapeDna dna,
            Vector3 worldPos,
            Quaternion worldRot,
            uint boundStationId,
            Material? sharedMat)
        {
            EnsureContainerRoot();
            if (_parts.Count >= MaxLoosePartsInWorld)
            {
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (_parts[i].BoundStationId == 0u)
                    {
                        if (_parts[i].VisualGo != null) UnityEngine.Object.Destroy(_parts[i].VisualGo);
                        _parts.RemoveAt(i);
                        break;
                    }
                }
            }

            PhysicalItemShapeDna effectiveDna = dna.ShapeSeed == 0u
                ? PhysicalItemShapeDna.CreateFromWorldCoord(
                    Mathf.RoundToInt(worldPos.x * 4f),
                    Mathf.RoundToInt(worldPos.y * 4f),
                    Mathf.RoundToInt(worldPos.z * 4f),
                    (uint)_nextInstanceId)
                : dna;

            Mesh mesh;
            Vector3 scale;
            if (partKind == LooseBuildPartKind.FallenTreeLog)
            {
                mesh = GetOrCreateTimberLogMeshCached(subId != 0 ? subId : MaterialIdCatalog.OakWood);
                scale = new Vector3(
                    SotfStructuralBuildMechanics.TimberLogVisualScaleXZ,
                    1.00f,
                    SotfStructuralBuildMechanics.TimberLogVisualScaleXZ);
            }
            else
            {
                var tempSlot = new VisualInventorySlot
                {
                    Kind = itemKind,
                    SubId = subId,
                    Count = 1,
                    Durability01 = 1f,
                    ShapeDna = effectiveDna
                };
                PhysicalItemArchetype arch = tempSlot.MapToPhysicalArchetype();
                mesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, subId, in effectiveDna, out Vector3 natScale);
                scale = GetLooseBuildVisualScale(partKind, arch, natScale);
            }

            int id = _nextInstanceId++;
            GameObject go = new GameObject($"WorldLoosePart_{partKind}_{id}");
            if (_containerRoot != null) go.transform.SetParent(_containerRoot, false);
            go.transform.position = worldPos;
            go.transform.rotation = worldRot;
            go.transform.localScale = scale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (partKind == LooseBuildPartKind.FallenTreeLog)
            {
                Material? timberMat = ResolveModularVertexColorMaterial(sharedMat);
                if (timberMat != null) mr.sharedMaterial = timberMat;
                else if (sharedMat != null) mr.sharedMaterial = sharedMat;

                BoxCollider logCol = go.AddComponent<BoxCollider>();
                logCol.center = Vector3.zero;
                logCol.size = new Vector3(0.76f, 2.00f, 0.76f);
            }
            else if (sharedMat != null)
            {
                mr.sharedMaterial = sharedMat;
            }

            _parts.Add(new WorldLoosePartInstance
            {
                InstanceId = id,
                ItemKind = itemKind,
                PartKind = partKind,
                SubId = subId,
                ShapeDna = effectiveDna,
                Position = worldPos,
                Rotation = worldRot,
                BoundStationId = boundStationId,
                VisualGo = go,
                MeshFilter = mf,
                MeshRenderer = mr
            });

            return id;
        }

        private static Mesh GetOrCreateTimberLogMeshCached(byte woodMat)
        {
            byte actualMat = woodMat != 0 ? woodMat : MaterialIdCatalog.OakWood;
            if (CachedTimberLogMeshes.TryGetValue(actualMat, out Mesh? cached) && cached != null)
            {
                return cached;
            }

            SharedLogBuildTris.Clear();
            HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                new SysVec3(-0.5f, -1.0f, -0.5f), actualMat, shapeId: 2, rotationState: 0, damageState: 0, SharedLogBuildTris);
            HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(
                new SysVec3(-0.5f, 0.0f, -0.5f), actualMat, shapeId: 2, rotationState: 0, damageState: 0, SharedLogBuildTris);
            Mesh built = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(
                SharedLogBuildTris, $"Mesh_WorldLooseTimberLog2m_{actualMat}");

            Color32[] lutColors = built.colors32;
            if (lutColors != null && lutColors.Length > 0)
            {
                Color32[] directRgb = new Color32[lutColors.Length];
                for (int i = 0; i < lutColors.Length; i++)
                {
                    Color32 src = lutColors[i];
                    SotfStructuralBuildMechanics.ResolveTimberLogDirectRgb(actualMat, src.b, out byte rr, out byte gg, out byte bb);
                    directRgb[i] = new Color32(rr, gg, bb, src.a);
                }
                built.colors32 = directRgb;
            }

            CachedTimberLogMeshes[actualMat] = built;
            return built;
        }

        private static Vector3 GetLooseBuildVisualScale(LooseBuildPartKind partKind, PhysicalItemArchetype arch, Vector3 naturalScale)
        {
            if (partKind == LooseBuildPartKind.FallenTreeLog)
            {
                return new Vector3(
                    SotfStructuralBuildMechanics.TimberLogVisualScaleXZ,
                    1.00f,
                    SotfStructuralBuildMechanics.TimberLogVisualScaleXZ);
            }
            Vector3 groundScale = PhysicalItemMeshFactory.GetWorldGroundScale(arch, naturalScale);
            return partKind switch
            {
                LooseBuildPartKind.LeafPile => groundScale * 1.15f,
                LooseBuildPartKind.PlantFiber => groundScale * 1.05f,
                LooseBuildPartKind.Stick => groundScale * 0.95f,
                LooseBuildPartKind.RoughStoneChunk => groundScale * 0.88f,
                LooseBuildPartKind.ClayLump => groundScale * 0.90f,
                LooseBuildPartKind.LooseDirtClod => groundScale * 0.92f,
                _ => groundScale
            };
        }

        public int FindBestAimedUnboundPartIndex(UnityEngine.Camera? cam, Vector3 playerPos, float maxReach = 2.95f)
        {
            if (_parts.Count == 0) return -1;
            Vector3 rayOrigin = cam != null ? cam.transform.position : playerPos + new Vector3(0f, 1.52f, 0f);
            Vector3 rayDir = cam != null ? cam.transform.forward : Vector3.forward;
            if (rayDir.sqrMagnitude < 0.001f) rayDir = Vector3.forward;
            rayDir.Normalize();

            int bestIdx = -1;
            float bestScore = float.MaxValue;

            for (int i = _parts.Count - 1; i >= 0; i--)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.BoundStationId != 0u || p.VisualGo == null) continue;

                float distPlayer = Vector3.Distance(playerPos + new Vector3(0f, 0.85f, 0f), p.Position);
                float distCam = Vector3.Distance(rayOrigin, p.Position);
                if (distPlayer > maxReach && distCam > maxReach + 0.45f) continue;

                Vector3 toItem = p.Position - rayOrigin;
                float along = Vector3.Dot(toItem, rayDir);
                if (along < -0.15f || along > maxReach + 0.55f) continue;

                Vector3 closest = rayOrigin + rayDir * Mathf.Max(0f, along);
                float perp = Vector3.Distance(closest, p.Position);
                float maxPerp = p.PartKind == LooseBuildPartKind.FallenTreeLog ? 0.85f : 0.48f;
                if (perp > maxPerp) continue;

                float score = perp * 2.5f + along * 0.30f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        public bool TryPickupAimedUnboundPart(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null,
            Dictionary<(int cx, int cz), uint[]>? worldChunks = null)
        {
            int idx = FindBestAimedUnboundPartIndex(cam, playerPos, 2.95f);
            if (idx < 0) return false;

            WorldLoosePartInstance part = _parts[idx];
            if (part.PartKind == LooseBuildPartKind.FallenTreeLog)
            {
                if (holsterCtrl.IsCarryingShoulderLog)
                {
                    miningCtrl.LastFeedbackText =
                        "OMUZDA ZATEN AĞIR KÜTÜK VAR: Önce omuzdaki kütüğü yerleştirin veya [G] ile bırakın!";
                    return true;
                }

                byte logMat = part.SubId != 0 ? part.SubId : MaterialIdCatalog.OakWood;
                SetIsCarryingShoulderLogDelegate?.Invoke(holsterCtrl, true);
                SetShoulderLogMaterialIdDelegate?.Invoke(holsterCtrl, logMat);
                if (part.VisualGo != null)
                {
                    UnityEngine.Object.Destroy(part.VisualGo);
                }
                RemoveLoosePartAndRecomputeSupport(idx, worldChunks, out int detachedUpperLogs);
                holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
                miningCtrl.LastFeedbackText = detachedUpperLogs > 0
                    ? $"🪵 Kütük tekrar omuzlandı! Alttan desteği çekilen {detachedUpperLogs} üst kütük yerçekimiyle düştü!"
                    : "🪵 Yerleştirilen 2m Ağaç Kütüğü tekrar omuzlandı!";
                return true;
            }

            if (!holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(
                    part.ItemKind, part.SubId, 1, miningCtrl, part.ShapeDna))
            {
                miningCtrl.LastFeedbackText = "ÇANTA DOLU: Yerdeki parçayı geri almak için önce çantada yer açın!";
                return true;
            }

            var tempSlot = new VisualInventorySlot { Kind = part.ItemKind, SubId = part.SubId, Count = 1, ShapeDna = part.ShapeDna };
            string label = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in tempSlot, combatBridge);

            if (part.VisualGo != null)
            {
                UnityEngine.Object.Destroy(part.VisualGo);
            }
            _parts.RemoveAt(idx);

            holsterCtrl.ApplySelectedInventoryHotbarSlot(miningCtrl, combatBridge);
            miningCtrl.LastFeedbackText = $"🤲 Yerden Geri Alındı: +1 {label}";
            return true;
        }

        public void BindPartsToStation(ReadOnlySpan<int> partIndices, uint stationId)
        {
            if (stationId == 0u) return;
            for (int i = 0; i < partIndices.Length; i++)
            {
                int idx = partIndices[i];
                if ((uint)idx >= (uint)_parts.Count) continue;
                WorldLoosePartInstance inst = _parts[idx];
                inst.BoundStationId = stationId;
                _parts[idx] = inst;
            }
        }

        public void ConsumeAndDestroyLooseParts(ReadOnlySpan<int> partIndices)
        {
            if (partIndices.Length == 0 || _parts.Count == 0) return;
            Span<int> sorted = partIndices.Length <= 32 ? stackalloc int[partIndices.Length] : new int[partIndices.Length];
            int count = 0;
            for (int i = 0; i < partIndices.Length; i++)
            {
                int idx = partIndices[i];
                if ((uint)idx >= (uint)_parts.Count) continue;
                bool dup = false;
                for (int k = 0; k < count; k++)
                {
                    if (sorted[k] == idx) { dup = true; break; }
                }
                if (!dup) sorted[count++] = idx;
            }
            for (int i = 0; i < count - 1; i++)
            for (int j = i + 1; j < count; j++)
            {
                if (sorted[j] > sorted[i])
                {
                    int tmp = sorted[i];
                    sorted[i] = sorted[j];
                    sorted[j] = tmp;
                }
            }
            for (int i = 0; i < count; i++)
            {
                int idx = sorted[i];
                WorldLoosePartInstance inst = _parts[idx];
                if (inst.VisualGo != null) UnityEngine.Object.Destroy(inst.VisualGo);
                _parts.RemoveAt(idx);
            }
        }

        public int CountBoundWoodParts(uint stationId)
        {
            int count = 0;
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.BoundStationId == stationId &&
                    (p.PartKind == LooseBuildPartKind.Stick ||
                     p.PartKind == LooseBuildPartKind.SplitFirewood ||
                     p.PartKind == LooseBuildPartKind.FallenTreeLog))
                {
                    count++;
                }
            }
            return count;
        }

        public void UpdateStationWoodThermalGlow(uint stationId, byte thermalTempByte)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.BoundStationId != stationId) continue;
                if (p.PartKind != LooseBuildPartKind.Stick &&
                    p.PartKind != LooseBuildPartKind.SplitFirewood &&
                    p.PartKind != LooseBuildPartKind.LeafPile &&
                    p.PartKind != LooseBuildPartKind.PlantFiber)
                {
                    continue;
                }

                if (p.ShapeDna.ThermalTempByte == thermalTempByte) continue;
                p.ShapeDna = p.ShapeDna.WithTemperature(thermalTempByte);
                if (p.MeshFilter != null)
                {
                    var tempSlot = new VisualInventorySlot { Kind = p.ItemKind, SubId = p.SubId, Count = 1, ShapeDna = p.ShapeDna };
                    PhysicalItemArchetype arch = tempSlot.MapToPhysicalArchetype();
                    p.MeshFilter.sharedMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, p.SubId, in p.ShapeDna, out _);
                }
                _parts[i] = p;
            }
        }

        public void RemoveAndDestroyStationParts(uint stationId)
        {
            if (stationId == 0u) return;
            for (int i = _parts.Count - 1; i >= 0; i--)
            {
                if (_parts[i].BoundStationId == stationId)
                {
                    if (_parts[i].VisualGo != null)
                    {
                        UnityEngine.Object.Destroy(_parts[i].VisualGo);
                    }
                    _parts.RemoveAt(i);
                }
            }
        }

        public void UpdateStationAllThermalGlow(uint stationId, byte thermalTempByte)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.BoundStationId != stationId) continue;
                if (p.ShapeDna.ThermalTempByte == thermalTempByte) continue;

                p.ShapeDna = p.ShapeDna.WithTemperature(thermalTempByte);
                if (p.MeshFilter != null)
                {
                    var tempSlot = new VisualInventorySlot { Kind = p.ItemKind, SubId = p.SubId, Count = 1, ShapeDna = p.ShapeDna };
                    PhysicalItemArchetype arch = tempSlot.MapToPhysicalArchetype();
                    p.MeshFilter.sharedMesh = PhysicalItemMeshFactory.GetOrCreateMesh(arch, p.SubId, in p.ShapeDna, out _);
                }
                _parts[i] = p;
            }
        }

        public void ClearAllLooseParts()
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                if (_parts[i].VisualGo != null)
                {
                    UnityEngine.Object.Destroy(_parts[i].VisualGo);
                }
            }
            _parts.Clear();
            Array.Clear(_partSupportStates, 0, _partSupportStates.Length);
            HideGhostPreview();
        }

        private void RemoveLoosePartAndRecomputeSupport(
            int index,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out int detachedCount)
        {
            detachedCount = 0;
            if ((uint)index >= (uint)_parts.Count) return;

            _parts.RemoveAt(index);
            if (index < _partSupportStates.Length - 1)
            {
                Array.Copy(_partSupportStates, index + 1, _partSupportStates, index, _parts.Count - index);
            }
            if (_parts.Count < _partSupportStates.Length)
            {
                _partSupportStates[_parts.Count] = default;
            }

            RecomputeLooseTimberLogSupport(worldChunks, out detachedCount);
        }

        private void EnsurePartSupportCapacity(int count)
        {
            if (_partSupportStates.Length < count)
            {
                Array.Resize(ref _partSupportStates, Mathf.NextPowerOfTwo(count));
            }
        }

        public void RecomputeLooseTimberLogSupport(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out int detachedCount)
        {
            int count = _parts.Count;
            detachedCount = 0;
            if (count == 0) return;

            EnsurePartSupportCapacity(count);
            ReadOnlySpan<LoosePartPoint> cloud = SnapshotPointCloud();
            SotfStructuralBuildMechanics.RecomputeLooseLogSupportAndTriggerFalls(
                cloud,
                _partSupportStates.AsSpan(0, count),
                (qx, qz) => SampleLocalTerrainFloorY(qx, qz, _parts[0].Position.y, worldChunks),
                out detachedCount);
        }

        private void StepLooseTimberLogGravity(float dt, Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            int count = _parts.Count;
            if (count == 0 || dt <= 0f) return;

            EnsurePartSupportCapacity(count);
            bool anyFalling = false;
            for (int i = 0; i < count; i++)
            {
                if (_partSupportStates[i].IsFalling)
                {
                    anyFalling = true;
                    break;
                }
            }
            if (!anyFalling) return;

            _ = SnapshotPointCloud();
            Span<LoosePartPoint> mutableCloud = _pointCloudScratch.AsSpan(0, count);
            SotfStructuralBuildMechanics.StepLooseLogsUnderGravity(
                mutableCloud,
                _partSupportStates.AsSpan(0, count),
                dt,
                (qx, qz) => SampleLocalTerrainFloorY(qx, qz, _parts[0].Position.y, worldChunks));

            for (int i = 0; i < count; i++)
            {
                WorldLoosePartInstance inst = _parts[i];
                if (inst.PartKind != LooseBuildPartKind.FallenTreeLog) continue;
                Vector3 nextPos = new Vector3(mutableCloud[i].Position.X, mutableCloud[i].Position.Y, mutableCloud[i].Position.Z);
                if ((nextPos - inst.Position).sqrMagnitude > 1e-6f)
                {
                    inst.Position = nextPos;
                    if (inst.VisualGo != null)
                    {
                        inst.VisualGo.transform.position = nextPos;
                    }
                    _parts[i] = inst;
                }
            }
        }

        public void NotifyTerrainExcavated(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            float referenceY,
            out int ungroundedCount,
            out int collapsedCount)
        {
            _ = referenceY;
            ungroundedCount = 0;
            RecomputeLooseTimberLogSupport(worldChunks, out collapsedCount);
        }

        private bool TrySampleAimSurface(
            UnityEngine.Camera cam,
            Vector3 playerPos,
            Stage1MatterCrystalAndMiningController miningCtrl,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            out Vector3 surfacePoint,
            out Vector3 surfaceNormal,
            float maxReach = MaxPlaceReachMeters)
        {
            surfacePoint = Vector3.zero;
            surfaceNormal = Vector3.up;

            Vector3 camOrigin = cam.transform.position;
            Vector3 camDir = cam.transform.forward.sqrMagnitude > 0.001f ? cam.transform.forward.normalized : Vector3.forward;

            if (miningCtrl.HasAimHit && miningCtrl.AimHit.distance <= maxReach)
            {
                surfacePoint = miningCtrl.AimHit.point;
                surfaceNormal = miningCtrl.AimHit.normal.sqrMagnitude > 0.001f ? miningCtrl.AimHit.normal.normalized : Vector3.up;
                return true;
            }

            if (camDir.y < -0.08f && worldChunks != null)
            {
                float tGuess = Mathf.Clamp((camOrigin.y - playerPos.y) / Mathf.Max(0.12f, -camDir.y), 0.6f, maxReach);
                Vector3 probe = camOrigin + camDir * tGuess;
                if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                        probe.x, probe.z, playerPos.y, 1.85f, worldChunks, out float groundY, out Vector3 groundN))
                {
                    Vector3 candidate = new Vector3(probe.x, groundY, probe.z);
                    if (Vector3.Distance(playerPos + Vector3.up * 0.9f, candidate) <= maxReach)
                    {
                        surfacePoint = candidate;
                        surfaceNormal = groundN.sqrMagnitude > 0.001f ? groundN.normalized : Vector3.up;
                        return true;
                    }
                }
            }

            return false;
        }

        private void EnsureContainerRoot()
        {
            if (_containerRoot == null)
            {
                GameObject existing = GameObject.Find("06_Faz23_WorldLooseBuildRoot");
                if (existing == null)
                {
                    existing = new GameObject("06_Faz23_WorldLooseBuildRoot");
                }
                _containerRoot = existing.transform;
            }
        }

        public static Material? ResolveModularVertexColorMaterial(Material? fallbackSharedMat)
        {
            if (_sharedModularMatteMaterial == null)
            {
                if (fallbackSharedMat != null)
                {
                    _sharedModularMatteMaterial = new Material(fallbackSharedMat)
                    {
                        name = "M_Stratocraft_ModularTimberStone_Matte"
                    };
                }
                else
                {
                    Shader? sh = Shader.Find("Stratocraft/VertexColorUberLit");
                    if (sh == null) return fallbackSharedMat;
                    _sharedModularMatteMaterial = new Material(sh)
                    {
                        name = "M_Stratocraft_ModularTimberStone_Matte"
                    };
                }
                _sharedModularMatteMaterial.enableInstancing = true;
                _sharedModularMatteMaterialConfigured = false;
                _sharedModularMatteLastFallback = null;
            }

            if (_sharedModularMatteMaterialConfigured && ReferenceEquals(_sharedModularMatteLastFallback, fallbackSharedMat))
            {
                return _sharedModularMatteMaterial;
            }

            _sharedModularMatteMaterial.enableInstancing = true;
            if (fallbackSharedMat != null)
            {
                if (fallbackSharedMat.HasProperty("_MicroDetailArray"))
                {
                    Texture? microArr = fallbackSharedMat.GetTexture("_MicroDetailArray");
                    if (microArr != null) _sharedModularMatteMaterial.SetTexture("_MicroDetailArray", microArr);
                }
                if (fallbackSharedMat.HasProperty("_MatCapAtlas16x"))
                {
                    Texture? mcTex = fallbackSharedMat.GetTexture("_MatCapAtlas16x");
                    if (mcTex != null) _sharedModularMatteMaterial.SetTexture("_MatCapAtlas16x", mcTex);
                }
            }

            _sharedModularMatteMaterial.SetFloat("_UsePaletteLUT", 0.0f);
            _sharedModularMatteMaterial.SetFloat("_MatCapBlendWeight", 0.05f);
            _sharedModularMatteMaterial.SetFloat("_RimLightStrength", 0.05f);
            _sharedModularMatteMaterial.SetFloat("_MicroDetailStrength", 0.40f);
            _sharedModularMatteMaterial.SetFloat("_SmoothFacetBlend", 0.30f);
            _sharedModularMatteMaterial.SetFloat("_AmbientStrength", 0.62f);
            _sharedModularMatteLastFallback = fallbackSharedMat;
            _sharedModularMatteMaterialConfigured = true;
            return _sharedModularMatteMaterial;
        }

        public bool HasGroundedTimberSupportAtVoxel(int wx, int wy, int wz)
        {
            if (_parts.Count == 0) return false;

            float vx = wx + 0.5f;
            float vy = wy + 0.5f;
            float vz = wz + 0.5f;
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.PartKind != LooseBuildPartKind.FallenTreeLog) continue;
                float dx = p.Position.x - vx;
                float dz = p.Position.z - vz;
                if ((dx * dx + dz * dz) <= 1.55f * 1.55f &&
                    vy >= p.Position.y - 1.15f &&
                    vy <= p.Position.y + 2.35f)
                {
                    return true;
                }
            }

            return false;
        }

        public bool TryRasterizeGroundedTimberSupportInWindow(
            int originX,
            int originY,
            int originZ,
            int sizeX,
            int sizeY,
            int sizeZ,
            byte[] outMask,
            bool isZMajorLocal)
        {
            return TryRasterizeGroundedTimberSupportInWindow(
                originX, originY, originZ, sizeX, sizeY, sizeZ, outMask.AsSpan(), isZMajorLocal);
        }

        public bool TryRasterizeGroundedTimberSupportInWindow(
            int originX,
            int originY,
            int originZ,
            int sizeX,
            int sizeY,
            int sizeZ,
            Span<byte> outMask,
            bool isZMajorLocal)
        {
            if (_parts.Count == 0 || sizeX <= 0 || sizeY <= 0 || sizeZ <= 0)
            {
                return false;
            }

            int requiredLen = sizeX * sizeY * sizeZ;
            if (outMask.Length < requiredLen) return false;

            bool anyWritten = false;
            const float reach = 1.55f;
            const float reachSq = reach * reach;
            float winMinX = originX;
            float winMaxX = originX + sizeX;
            float winMinY = originY;
            float winMaxY = originY + sizeY;
            float winMinZ = originZ;
            float winMaxZ = originZ + sizeZ;

            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.PartKind != LooseBuildPartKind.FallenTreeLog) continue;

                float px = p.Position.x;
                float py = p.Position.y;
                float pz = p.Position.z;
                if (px + reach < winMinX || px - reach > winMaxX ||
                    pz + reach < winMinZ || pz - reach > winMaxZ ||
                    py + 2.35f < winMinY || py - 1.15f > winMaxY)
                {
                    continue;
                }

                int minLx = Math.Max(0, Mathf.FloorToInt(px - reach - 0.5f) - originX);
                int maxLx = Math.Min(sizeX - 1, Mathf.CeilToInt(px + reach - 0.5f) - originX);
                int minLy = Math.Max(0, Mathf.FloorToInt(py - 1.15f - 0.5f) - originY);
                int maxLy = Math.Min(sizeY - 1, Mathf.CeilToInt(py + 2.35f - 0.5f) - originY);
                int minLz = Math.Max(0, Mathf.FloorToInt(pz - reach - 0.5f) - originZ);
                int maxLz = Math.Min(sizeZ - 1, Mathf.CeilToInt(pz + reach - 0.5f) - originZ);

                for (int lz = minLz; lz <= maxLz; lz++)
                {
                    float dz = (originZ + lz + 0.5f) - pz;
                    float dzSq = dz * dz;
                    if (dzSq > reachSq) continue;

                    for (int lx = minLx; lx <= maxLx; lx++)
                    {
                        float dx = (originX + lx + 0.5f) - px;
                        if ((dx * dx + dzSq) > reachSq) continue;

                        for (int ly = minLy; ly <= maxLy; ly++)
                        {
                            float vy = originY + ly + 0.5f;
                            if (vy < py - 1.15f || vy > py + 2.35f) continue;

                            if (!anyWritten)
                            {
                                outMask.Slice(0, requiredLen).Clear();
                                anyWritten = true;
                            }

                            int idx = isZMajorLocal
                                ? (lx + sizeX * (ly + sizeY * lz))
                                : (((ly * sizeZ) + lz) * sizeX + lx);
                            outMask[idx] = 1;
                        }
                    }
                }
            }

            return anyWritten;
        }

        private float SampleLocalTerrainFloorY(
            float wx,
            float wz,
            float fallbackY,
            Dictionary<(int cx, int cz), uint[]>? worldChunks)
        {
            if (worldChunks != null &&
                VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                    wx, wz, fallbackY + 1.5f, 4.5f, worldChunks, out float gY, out _))
            {
                return gY;
            }
            return StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz);
        }

        public static Material? ResolveSemiTransparentGhostMaterial(Color32 tint, int previewStateMode = 0)
        {
            if (_sharedGhostHologramMaterial == null)
            {
                Shader? sh = Shader.Find("Stratocraft/GhostPreviewHologram");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh == null) return null;

                _sharedGhostHologramMaterial = new Material(sh)
                {
                    name = "M_Stratocraft_GhostPreviewHologram_Runtime",
                    hideFlags = HideFlags.HideAndDontSave
                };
                _sharedGhostHologramMaterial.renderQueue = (int)RenderQueue.Transparent + 20;
            }

            Color c = new Color(tint.r / 255f, tint.g / 255f, tint.b / 255f, Mathf.Clamp(tint.a / 255f, 0.34f, 0.44f));
            if (_sharedGhostHologramMaterial.HasProperty("_GhostTint"))
            {
                _sharedGhostHologramMaterial.SetColor("_GhostTint", c);
            }
            if (_sharedGhostHologramMaterial.HasProperty("_PreviewStateMode"))
            {
                _sharedGhostHologramMaterial.SetFloat("_PreviewStateMode", Mathf.Clamp(previewStateMode, 0, 3));
            }
            if (_sharedGhostHologramMaterial.HasProperty("_NaturalPreserveWeight"))
            {
                _sharedGhostHologramMaterial.SetFloat("_NaturalPreserveWeight", 0.42f);
            }
            if (_sharedGhostHologramMaterial.HasProperty("_BaseColor"))
            {
                _sharedGhostHologramMaterial.SetColor("_BaseColor", c);
            }
            if (_sharedGhostHologramMaterial.HasProperty("_Color"))
            {
                _sharedGhostHologramMaterial.SetColor("_Color", c);
            }
            return _sharedGhostHologramMaterial;
        }

        private void UpdateGhostVisual(
            in VisualInventorySlot slot,
            in PhysicalItemShapeDna previewDna,
            Vector3 worldPos,
            Quaternion worldRot,
            Material? sharedMat)
        {
            EnsureContainerRoot();
            if (_ghostPreviewGo == null)
            {
                _ghostPreviewGo = new GameObject("WorldLooseGhostPreview_3D");
                if (_containerRoot != null) _ghostPreviewGo.transform.SetParent(_containerRoot, false);
                _ghostPreviewMf = _ghostPreviewGo.AddComponent<MeshFilter>();
                _ghostPreviewMr = _ghostPreviewGo.AddComponent<MeshRenderer>();
                if (_ghostPreviewMr != null)
                {
                    _ghostPreviewMr.shadowCastingMode = ShadowCastingMode.Off;
                    _ghostPreviewMr.receiveShadows = false;
                }
            }

            Material? ghostMat = ResolveSemiTransparentGhostMaterial(new Color32(28, 198, 98, 148), previewStateMode: 0);
            if (ghostMat == null) ghostMat = sharedMat;
            if (_ghostPreviewMr != null && ghostMat != null && _ghostPreviewMr.sharedMaterial != ghostMat)
            {
                _ghostPreviewMr.sharedMaterial = ghostMat;
            }

            PhysicalItemArchetype arch = slot.MapToPhysicalArchetype();
            LooseBuildPartKind partKind = MapItemToLoosePartKind(slot.Kind);
            ulong seedKey = ((ulong)previewDna.EffectiveSeed << 8) | previewDna.Flags;

            if (_ghostPreviewMf != null &&
                (_ghostPreviewMf.sharedMesh == null ||
                 _lastGhostWasTimberLog ||
                 _lastGhostArchetype != arch ||
                 _lastGhostSubId != slot.SubId ||
                 _lastGhostSeedKey != seedKey))
            {
                _lastGhostWasTimberLog = false;
                _lastGhostArchetype = arch;
                _lastGhostSubId = slot.SubId;
                _lastGhostSeedKey = seedKey;
                Mesh m = PhysicalItemMeshFactory.GetOrCreateMesh(arch, slot.SubId, in previewDna, out Vector3 natScale);
                _ghostPreviewMf.sharedMesh = m;
                _ghostPreviewGo.transform.localScale = GetLooseBuildVisualScale(partKind, arch, natScale) * 1.02f;
            }

            float pulse = 0.008f * Mathf.Sin(Time.time * 5.5f);
            _ghostPreviewGo.transform.position = worldPos + new Vector3(0f, 0.012f + pulse, 0f);
            _ghostPreviewGo.transform.rotation = worldRot;
            if (!_ghostPreviewGo.activeSelf) _ghostPreviewGo.SetActive(true);
        }

        public void HideGhostPreview()
        {
            HasValidGhostPlacement = false;
            CurrentGhostItemKind = InventoryItemKind.Empty;
            if (_ghostPreviewGo != null && _ghostPreviewGo.activeSelf)
            {
                _ghostPreviewGo.SetActive(false);
            }
        }

        public bool IsCapsuleStepBlockedByStructures(
            SysVec3 curFeet,
            SysVec3 nextFeet,
            float capsuleHeight,
            float capsuleRadius,
            float maxStepUpMeters)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.PartKind != LooseBuildPartKind.FallenTreeLog) continue;
                var lp = new LoosePartPoint
                {
                    InstanceId = p.InstanceId,
                    Kind = p.PartKind,
                    Position = new SysVec3(p.Position.x, p.Position.y, p.Position.z),
                    Rotation = new SysQuat(p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w),
                    ShapeDna = p.ShapeDna
                };
                SolidStructureObb logObb = SotfStructuralBuildMechanics.CreateTimberLogObb(in lp);
                if (SotfStructuralBuildMechanics.OverlapsVerticalCapsuleHorizontally(
                        in logObb, nextFeet, capsuleHeight, capsuleRadius, maxStepUpMeters, out System.Numerics.Vector2 nextPush))
                {
                    SotfStructuralBuildMechanics.OverlapsVerticalCapsuleHorizontally(
                        in logObb, curFeet, capsuleHeight, capsuleRadius, maxStepUpMeters, out System.Numerics.Vector2 curPush);
                    if (nextPush.LengthSquared() >= curPush.LengthSquared() - 1e-5f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public bool ResolveHorizontalDepenetrationFromStructures(
            ref float posX,
            float posY,
            ref float posZ,
            float capsuleHeight,
            float capsuleRadius,
            float maxStepUpMeters)
        {
            bool moved = false;
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.PartKind != LooseBuildPartKind.FallenTreeLog) continue;
                var lp = new LoosePartPoint
                {
                    InstanceId = p.InstanceId,
                    Kind = p.PartKind,
                    Position = new SysVec3(p.Position.x, p.Position.y, p.Position.z),
                    Rotation = new SysQuat(p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w),
                    ShapeDna = p.ShapeDna
                };
                SolidStructureObb logObb = SotfStructuralBuildMechanics.CreateTimberLogObb(in lp);
                if (SotfStructuralBuildMechanics.OverlapsVerticalCapsuleHorizontally(
                        in logObb, new SysVec3(posX, posY, posZ), capsuleHeight, capsuleRadius, maxStepUpMeters,
                        out System.Numerics.Vector2 push))
                {
                    posX += push.X;
                    posZ += push.Y;
                    moved = true;
                }
            }
            return moved;
        }

        public float SampleWalkableStructureTopY(
            float posX,
            float posY,
            float posZ,
            float footRadius,
            float maxStepUpMeters)
        {
            _ = footRadius;
            float bestY = -1000f;
            for (int i = 0; i < _parts.Count; i++)
            {
                WorldLoosePartInstance p = _parts[i];
                if (p.PartKind != LooseBuildPartKind.FallenTreeLog) continue;
                var lp = new LoosePartPoint
                {
                    InstanceId = p.InstanceId,
                    Kind = p.PartKind,
                    Position = new SysVec3(p.Position.x, p.Position.y, p.Position.z),
                    Rotation = new SysQuat(p.Rotation.x, p.Rotation.y, p.Rotation.z, p.Rotation.w),
                    ShapeDna = p.ShapeDna
                };
                SolidStructureObb logObb = SotfStructuralBuildMechanics.CreateTimberLogObb(in lp);
                float y = SotfStructuralBuildMechanics.SampleObbWalkableTopYAtXZ(
                    in logObb, posX, posZ, posY, maxStepUpMeters);
                if (y > bestY) bestY = y;
            }
            return bestY;
        }
    }
}
#endif
