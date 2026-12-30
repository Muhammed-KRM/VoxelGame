#if UNITY_5_3_OR_NEWER
#nullable enable
using System;
using System.Collections.Generic;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Inventory;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.Jobs;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Physics.Systems;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.WorldGen.Generators;
using Input = Stratocraft.Character.StratocraftDualInput;
using UnityEngine;
using SysVec3 = System.Numerics.Vector3;

namespace Stratocraft.Character
{
    /// <summary>
    /// Paket 3 (P2 &amp; P3) — Gercek 264-Byte Q24.8 Madde Kristali Deposu (<see cref="CrystalMassStorage"/>),
    /// Kristal Kademesi Kapisi (<c>CrystalTier 1..4</c>) + Hasar Durumu (<c>AvgDamage4Bit</c>) Korunumu,
    /// Alet Kademesi (<c>ToolTier</c>) &amp; Alet Dayanikliligi (<c>CurrentToolDurability</c>),
    /// 24 Yonelimli 3B Rotasyon (<c>[R]</c> / <c>[Shift+R]</c>) ve <c>0.25m</c> Mikro-Keski Alt-Kup Hedefleme Kontrolcusu.
    /// </summary>
    public sealed class Stage1MatterCrystalAndMiningController
    {
        private static readonly float[] BrushRadiusSteps = { 0.5f, 1.15f, 1.85f, 2.65f, 3.50f };
        private static readonly string[] BrushAreaLabels = { "1x1x1 Tek Blok", "2x2x2 Orta Alan", "3x3x3 Genis Alan", "5x5x5 Dev Kazi", "7x7x7 Efsanevi Alan" };
        // Karar A3: [C] Madde Kristali YALNIZCA ham dogal maddeleri (IsCraftedItemBlockMaterial == false) sekillendirebilir;
        // StoneBrick (120), WoodPlank (121), BedBlock (168) ve 126..136 islenmis bloklar ASLA Kristal paletinde yer almaz!
        private static readonly byte[] BuildableMaterials =
        {
            MaterialIdCatalog.Stone, MaterialIdCatalog.Dirt, MaterialIdCatalog.Grass, MaterialIdCatalog.Sand,
            MaterialIdCatalog.Clay, MaterialIdCatalog.Gravel, MaterialIdCatalog.Limestone, MaterialIdCatalog.PackedIce,
            MaterialIdCatalog.Cobblestone, MaterialIdCatalog.Basalt, MaterialIdCatalog.Marble, MaterialIdCatalog.NaturalObsidian,
            MaterialIdCatalog.OakWood, MaterialIdCatalog.Ironwood, MaterialIdCatalog.LooseRubble
        };
        private static readonly byte[] ShapeWheelCycle = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 63 };
        private static readonly float[] RayMarchOffsets = { 0.15f, 0.38f, 0.62f, 0.88f, 1.15f };

        public readonly CrystalMassStorage CrystalStorage = new(maxTotalBlocksCapacity: 16384, crystalTier: 0);
        public readonly MatterCrystalVacuumSystem VacuumSystem = new();
        private readonly List<FacetedVoxelTriangle> _ghostTris = new(64);
        private readonly List<FacetedVoxelTriangle> _beamTris = new(48);
        private readonly List<DroppedWorldItem> _droppedWorldItems = new(192);
        private GameObject? _placementGhostGo, _miningTargetWireframeGo, _vacuumBeamGo;
        private MeshFilter? _placementGhostMf, _vacuumBeamMf;
        private MeshRenderer? _placementGhostMr;
        private Material? _lastSharedVoxelMat, _ghostHoloMat;
        private byte _selectedRotation24;
        private byte _customSelectedMaterialId;
        private byte _lastGhostMat, _lastGhostShape, _lastGhostColorCode, _lastGhostRot;
        private bool _lastGhostRingMode;
        private float _lastGhostRingRadius;
        private int _brushRadiusIdx, _materialIdx, _shapeIdx = 0;
        private int _lastArchitecturalShapeIdx = 1;
        private float _actionCooldown, _miningDamageAccumulator, _pendingMiningStaminaDrain;
        private int _lastToolSwingId;
        private int _lastActiveToolHolsterSlot = -1;
        private Vector3Int _lastMinedVoxelCoord = new(int.MinValue, int.MinValue, int.MinValue);
        private int _knappingStrikeProgress;
        private Vector3Int _lastKnappedRockCoord = new(int.MinValue, int.MinValue, int.MinValue);
        private readonly List<(int cx, int cz, int minLx, int maxLx, int minWy, int maxWy, int minLz, int maxLz)> _vacuumFluidRegionsScratch = new(8);
        private float _handScoopTimer;
        private Vector3Int _handScoopTargetCell = new(int.MinValue, int.MinValue, int.MinValue);
        private readonly uint[] _playerHandScoopAccQ24_8 = new uint[256];
        private int _worldDropSeedCounter;

        public const int RequiredQuartzToAwaken = 3;
        public StoneKnappingPattern CurrentKnappingPattern = StoneKnappingPattern.AxeHead;
        public int AwakeningQuartzFedCount { get; private set; }
        public int FedAwakeningQuartzCount => AwakeningQuartzFedCount;
        public float AwakeningPulseTimer { get; private set; }
        public float HandScoopProgress01 { get; private set; }

        public struct DroppedWorldItem
        {
            public GameObject? VisualGo;
            public Vector3 Position;
            public Vector3 Velocity;
            public InventoryItemKind ExplicitKind;
            public byte MaterialId;
            public byte ShapeId;
            public int Count;
            public float SpawnAge;
            public string? CustomLabel;
            public PhysicalItemShapeDna ShapeDna;
            public Quaternion BaseYawRotation;
            public float BottomClearanceY;
            public bool IsSettled;
        }

        public int CurrentCrystalTier = 0;
        public int CurrentToolTier = 1;
        public float CurrentToolDurability = 60f;
        public float MaxToolDurability = 60f;
        public float CurrentToolQualityMultiplier { get; set; } = 1.0f;
        public Material? SharedVoxelMaterial => _lastSharedVoxelMat;

        public float ToolDurability01 => Mathf.Clamp01(CurrentToolDurability / Mathf.Max(1f, MaxToolDurability));
        public int ActiveDroppedItemCount => _droppedWorldItems.Count;
        public bool SuppressLegacyKeyVInput { get; set; } = true;
        public bool IsCrystalActive { get; set; }
        public bool IsFlattenModeActive { get; private set; }
        public Action<int, int, int>? OnTerrainVoxelModified;
        public IWorldSupportSurfaceQuery? WorldSurfaceQuery { get; set; }
        public Stage1RigidTimberBridge? BoundRigidTimberBridge { get; set; }
        private float _settledSupportCheckAccum;
        private int _lastCheckedStructureGen = -1;
        private int _settledCheckCursor;
        private bool _flattenPlaneLocked;
        private int _flattenTargetVoxelY;
        public byte SelectedMaterialId => _customSelectedMaterialId != 0 ? _customSelectedMaterialId : BuildableMaterials[_materialIdx];
        public byte SelectedShapeId => ShapeWheelCycle[_shapeIdx];
        public byte LastArchitecturalShapeId => ShapeWheelCycle[Mathf.Clamp(_lastArchitecturalShapeIdx, 1, ShapeWheelCycle.Length - 1)];
        public byte SelectedRotation => _selectedRotation24;
        public float BrushRadiusMeters => BrushRadiusSteps[_brushRadiusIdx];
        public string BrushAreaLabel => BrushAreaLabels[_brushRadiusIdx];
        public int LooseRubbleShardCount { get; set; } = 0;
        public int HarvestedOreCount { get; private set; }
        public int HarvestedCopperCount { get; private set; }
        public int HarvestedIronCount { get; private set; }
        public int HarvestedGoldCount { get; private set; }
        public int HarvestedMithrilCount { get; private set; }
        public StructuralPreviewColor CurrentGhostPreviewColor { get; private set; } = StructuralPreviewColor.GreenSafe;
        private string _lastFeedbackText = "Hazir ([C] Kristal | [1-9/0] Alet & Kilif | [V] Dogal/Mimari | [R] 24-Yon | [Shift+B/I] Malzeme | [B] Tarif & Malzeme Kitabi)";
        public int LastFeedbackRevision { get; private set; }
        public string LastFeedbackText
        {
            get => _lastFeedbackText;
            set
            {
                string next = value ?? string.Empty;
                _lastFeedbackText = next;
                LastFeedbackRevision++;
            }
        }
        public bool HasAimHit { get; private set; }
        public RaycastHit AimHit { get; private set; }

        public float ConsumePendingMiningStaminaDrain()
        {
            float v = _pendingMiningStaminaDrain;
            _pendingMiningStaminaDrain = 0f;
            return v;
        }
        public Vector3Int AimVoxelCoord { get; private set; }
        public Vector3Int PlacementVoxelCoord { get; private set; }
        private bool _hasExactMeshSurfaceHit;
        private Vector3 _exactMeshSurfacePoint;
        private Vector3 _exactMeshSurfaceNormal = Vector3.up;
        public int AimSubVoxelX { get; private set; }
        public int AimSubVoxelY { get; private set; }
        public int AimSubVoxelZ { get; private set; }
        public byte AimMaterialId { get; private set; }
        public byte AimDensity { get; private set; }
        public byte AimDamageState { get; private set; }

        public Stage1MatterCrystalAndMiningController()
        {
            // Gercekci Hayatta Kalma: Madde Kristali baslangicta uyuyan durumdadir (Tier 0, 0 Blok Kapasite).
            // Oyuncu 3x Rezonans Kuvarsi kazip [C] tusuna basarak kristali Kademe 1'e (500 Blok) uyandirir.
            CrystalStorage.SetTierAndCanonicalCapacity(0);
        }

        public void AwakenOrUpgradeCrystalToTier(int newTier)
        {
            CurrentCrystalTier = Mathf.Clamp(newTier, 0, 5);
            CrystalStorage.SetTierAndCanonicalCapacity((byte)CurrentCrystalTier);
            if (CurrentCrystalTier >= 1)
            {
                VacuumSystem.UpgradeTierWithResonance(CurrentCrystalTier, CrystalStorage);
            }
            int maxBrushIdx = GetMaxBrushIndexForCrystalTier(CurrentCrystalTier);
            if (_brushRadiusIdx > maxBrushIdx)
            {
                _brushRadiusIdx = maxBrushIdx;
            }
        }

        public static int GetMaxBrushIndexForCrystalTier(int crystalTier) => Mathf.Clamp(crystalTier - 1, 0, BrushRadiusSteps.Length - 1);

        public static float GetTierScatterRadiusXZ(int crystalTier) =>
            MatterCrystalVacuumSystem.GetNaturalScatterRadiusXZForTier(crystalTier);

        public static ReadOnlySpan<byte> GetCrystalBuildableMaterials() => BuildableMaterials;

        public int GetMaterialCountInCrystal(byte matId)
        {
            if (matId == MaterialIdCatalog.LooseRubble)
            {
                return LooseRubbleShardCount + CrystalStorage.GetCount(MaterialIdCatalog.LooseRubble);
            }
            return CrystalStorage.GetCount(matId);
        }

        public void CycleCrystalMaterial(int delta, bool isCreativeMode = false)
        {
            _customSelectedMaterialId = 0;
            int step = delta >= 0 ? 1 : -1;
            int len = BuildableMaterials.Length;
            int firstNextIdx = (_materialIdx + step + len) % len;

            if (isCreativeMode)
            {
                // Yaratici modda tum malzemeler sinirsizdir; asla sarmalayip 0 (Ham Tas) uzerinde takili kalma!
                _materialIdx = firstNextIdx;
            }
            else
            {
                int foundWithStockIdx = -1;
                for (int attempt = 1; attempt <= len; attempt++)
                {
                    int candIdx = (_materialIdx + step * attempt + len * 16) % len;
                    if (GetMaterialCountInCrystal(BuildableMaterials[candIdx]) > 0)
                    {
                        foundWithStockIdx = candIdx;
                        break;
                    }
                }
                _materialIdx = foundWithStockIdx >= 0 ? foundWithStockIdx : firstNextIdx;
            }

            byte mat = SelectedMaterialId;
            string stockLabel = isCreativeMode ? "∞" : $"x{GetMaterialCountInCrystal(mat)}";
            LastFeedbackText = $"Kristal İnşa Malzemesi [Tekerlek/Shift+B]: {GetMaterialDisplayName(mat)} (Stok: {stockLabel}) -> [C + Sağ Tık] Dünyaya Koy";
        }

        public byte ToggleNaturalScatterAndArchitecturalShape()
        {
            if (IsFlattenModeActive)
            {
                // 3. Mod (Yer Duzleme) -> 1. Mod (Dogal Arazi Fircasi)
                IsFlattenModeActive = false;
                _flattenPlaneLocked = false;
                _shapeIdx = 0;
                float rXZ = GetTierScatterRadiusXZ(Mathf.Max(1, CurrentCrystalTier));
                LastFeedbackText =
                    $"🌿 DOĞAL ARAZİ SAÇILIM FIRÇASI [V]: {GetShapeDisplayName(0)} (R={rXZ:0.1}m) | [V] Mimariye Geç | [Shift+V] Mimari Şekiller";
            }
            else if (_shapeIdx != 0)
            {
                // 2. Mod (Mimari Blok) -> 3. Mod (Astroneer Yer Duzleme / Flatten)
                _lastArchitecturalShapeIdx = Mathf.Clamp(_shapeIdx, 1, ShapeWheelCycle.Length - 1);
                _shapeIdx = 0;
                IsFlattenModeActive = true;
                _flattenPlaneLocked = false;
                LastFeedbackText =
                    $"📐 ASTRONEER YER DÜZLEME MODU [V]: [Sol/Sağ Tık Basılı Tut] İlk dokunduğun yüksekliği kilitler, çıkıntıları traşlar ve çukurları doldurur! (R={BrushRadiusMeters:0.1}m | [Shift+T] Fırça | [V] Doğal Mod)";
            }
            else
            {
                // 1. Mod (Dogal Arazi) -> 2. Mod (Mimari Blok)
                IsFlattenModeActive = false;
                _flattenPlaneLocked = false;
                _shapeIdx = Mathf.Clamp(_lastArchitecturalShapeIdx, 1, ShapeWheelCycle.Length - 1);
                LastFeedbackText =
                    $"🧱 MİMARİ BLOK MODU [V]: {GetShapeDisplayName(SelectedShapeId)} | [V] Yer Düzleme Modu (Astroneer) | [Shift+V] Mimari Şekiller (1..14, 63) | [R] 90°";
            }
            if (WaveADeepDiagnosticProbe.Enabled)
            {
                RecordArchShapeProbeEvent("ToggleMode", 0, 0, 0, SelectedShapeId, SelectedShapeId == 0 ? (byte)0 : _selectedRotation24, SelectedMaterialId, SelectedShapeId, SelectedShapeId);
            }
            return SelectedShapeId;
        }

        public byte CycleArchitecturalShape(int delta = 1)
        {
            int archCount = ShapeWheelCycle.Length - 1;
            int step = delta >= 0 ? 1 : -1;
            int currentArchOffset = (_shapeIdx >= 1 ? _shapeIdx : Mathf.Clamp(_lastArchitecturalShapeIdx, 1, ShapeWheelCycle.Length - 1)) - 1;
            int nextArchOffset = (currentArchOffset + step + archCount) % archCount;
            _shapeIdx = 1 + nextArchOffset;
            _lastArchitecturalShapeIdx = _shapeIdx;
            LastFeedbackText =
                $"📐 MİMARİ ŞEKİL SEÇİLDİ [Shift+V]: {GetShapeDisplayName(SelectedShapeId)} (1..14, 63) | [V] Doğal (0) | [R] 90° | [Shift+R] 24-Yön";
            if (WaveADeepDiagnosticProbe.Enabled)
            {
                RecordArchShapeProbeEvent("CycleShape", 0, 0, 0, SelectedShapeId, _selectedRotation24, SelectedMaterialId, SelectedShapeId, SelectedShapeId);
            }
            return SelectedShapeId;
        }

        public void SetCrystalNaturalMode()
        {
            IsFlattenModeActive = false;
            _flattenPlaneLocked = false;
            _shapeIdx = 0;
            float rXZ = GetTierScatterRadiusXZ(Mathf.Max(1, CurrentCrystalTier));
            LastFeedbackText = $"🌿 DOĞAL ARAZİ SAÇILIM FIRÇASI (R={rXZ:0.1}m) | [V Basılı Tut] Çark";
        }

        public void SetCrystalFlattenMode()
        {
            if (_shapeIdx > 0) _lastArchitecturalShapeIdx = _shapeIdx;
            _shapeIdx = 0;
            IsFlattenModeActive = true;
            _flattenPlaneLocked = false;
            LastFeedbackText = $"📐 ASTRONEER YER DÜZLEME (R={BrushRadiusMeters:0.1}m) — [Sol/Sağ Tık Basılı Tut] | [V Basılı Tut] Çark";
        }

        public void SetCrystalArchitecturalShapeId(byte shapeId)
        {
            IsFlattenModeActive = false;
            _flattenPlaneLocked = false;
            for (int i = 1; i < ShapeWheelCycle.Length; i++)
            {
                if (ShapeWheelCycle[i] == shapeId)
                {
                    _shapeIdx = i;
                    _lastArchitecturalShapeIdx = i;
                    LastFeedbackText = $"🧱 MİMARİ ŞEKİL: {GetShapeDisplayName(shapeId)} | [R] 90° | [V Basılı Tut] Çark";
                    return;
                }
            }
        }

        public void SetCrystalBrushRadiusIndex(int idx, bool isCreativeMode = false)
        {
            int maxAllowed = isCreativeMode
                ? (BrushRadiusSteps.Length - 1)
                : GetMaxBrushIndexForCrystalTier(Mathf.Max(1, CurrentCrystalTier));
            _brushRadiusIdx = Mathf.Clamp(idx, 0, maxAllowed);
            LastFeedbackText = $"🎯 KRISTAL FIRÇA YARIÇAPI: {BrushAreaLabel} (R={BrushRadiusMeters:0.1}m | T{CurrentCrystalTier}) | [V Basılı Tut] Çark";
        }

        public bool SetCrystalMaterialById(byte matId, bool isCreativeMode = false)
        {
            for (int i = 0; i < BuildableMaterials.Length; i++)
            {
                if (BuildableMaterials[i] != matId) continue;
                int count = GetMaterialCountInCrystal(matId);
                if (!isCreativeMode && count <= 0)
                {
                    LastFeedbackText = $"⚠️ Kristalde {GetMaterialDisplayName(matId)} stoku yok! Önce Sol Tık ile vakumla.";
                    return false;
                }
                _customSelectedMaterialId = 0;
                _materialIdx = i;
                string stockTxt = isCreativeMode ? "∞" : count.ToString();
                LastFeedbackText = $"🪨 KRİSTAL MALZEMESİ: {GetMaterialDisplayName(matId)} (Stok: {stockTxt}) | [V Basılı Tut] Çark";
                return true;
            }
            return false;
        }

        public int CurrentBrushRadiusIndex => _brushRadiusIdx;
        public static int BrushRadiusStepCount => BrushRadiusSteps.Length;
        public static string GetBrushRadiusLabelAt(int idx) => BrushAreaLabels[Mathf.Clamp(idx, 0, BrushAreaLabels.Length - 1)];

        public bool TryUpgradeCrystalWithResonance(
            Stage1HolsterAndBackpackController? holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null)
        {
            if (CurrentCrystalTier <= 0)
            {
                LastFeedbackText =
                    "⚠️ UYUYAN MADDE KRİSTALİ (T0): Rezonans Kristali yedirmeden önce 3x Rezonans Kuvarsı ile [C] tuşuna basarak kristali Kademe T1'e uyandırın!";
                return false;
            }

            if (CurrentCrystalTier >= 5)
            {
                LastFeedbackText =
                    "✨ MADDE KRİSTALİ ZATEN MAKSİMUM KADEMEDE (T5 | Kapasite: 50.000 Blok | 7x7x7 Efsanevi Vakum & R=3.5m Doğal Fırça)!";
                return false;
            }

            int targetTier = CurrentCrystalTier + 1;
            if (holsterCtrl == null ||
                !holsterCtrl.InventoryUi.TryConsumeOneResonanceCrystalForTier(targetTier, this, out string consumedLabel))
            {
                LastFeedbackText =
                    $"⚠️ KRİSTAL EVRİMİ (T{CurrentCrystalTier} -> T{targetTier}): Envanterde T{targetTier} Rezonans Kristali yok! (Halka {targetTier}+ yaratık/bosslarından düşer | [B] Tarif & Malzeme Kitabı)";
                return false;
            }

            AwakenOrUpgradeCrystalToTier(targetTier);
            AwakeningPulseTimer = 1.10f;
            IsCrystalActive = true;

            if (holsterCtrl.InventoryUi.SelectedHotbarIndex >= 0 && holsterCtrl.InventoryUi.GetActiveHotbarSlot().IsEmpty)
            {
                holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
            }
            holsterCtrl.InventoryUi.SyncWithCrystalStorage(this);

            LastFeedbackText =
                $"✨ MADDE KRİSTALİ EVRİMLEŞTİ ({consumedLabel} -> Kademe T{CurrentCrystalTier} | Kapasite: {CrystalStorage.MaxTotalBlocksCapacity} Blok | Vakum: {VacuumSystem.CurrentVacuumRadius:0.1}m | Doğal Fırça: R={GetTierScatterRadiusXZ(CurrentCrystalTier):0.1}m)!";
            return true;
        }

        public void SelectMaterial(byte materialId)
        {
            if (materialId == MaterialIdCatalog.Air) return;
            if (IsCrystalActive && !MatterCrystalDecisionA3Policy.CanCrystalShapeOrPlaceMaterial(materialId, out string a3Reject))
            {
                LastFeedbackText = a3Reject;
                return;
            }

            int idx = Array.IndexOf(BuildableMaterials, materialId);
            if (idx >= 0)
            {
                _materialIdx = idx;
                _customSelectedMaterialId = 0;
            }
            else
            {
                _customSelectedMaterialId = materialId;
            }
        }

        public bool CanCrystalVacuumMaterial(byte mat, out byte requiredTier)
        {
            CrystalStorage.CrystalTier = (byte)Mathf.Clamp(CurrentCrystalTier, 0, 5);
            return MatterCrystalDecisionA3Policy.CanCrystalVacuumVoxel(
                mat, CurrentCrystalTier, ArchitecturalSchool.RawNaturalCrystal, out requiredTier, out _);
        }

        public bool CanCrystalVacuumStructuralNode(in StructuralNode64 node, out byte requiredTier, out string feedback)
        {
            CrystalStorage.CrystalTier = (byte)Mathf.Clamp(CurrentCrystalTier, 0, 5);
            return MatterCrystalDecisionA3Policy.CanCrystalVacuumNode(in node, CurrentCrystalTier, out requiredTier, out feedback);
        }

        public bool CanCrystalVacuumTimberPiece(in RigidStructurePiece piece, out string feedback)
        {
            return MatterCrystalDecisionA3Policy.CanCrystalVacuumPiece(in piece, out feedback);
        }

        public static byte GetRequiredToolTierForMaterial(byte mat)
        {
            if (mat == MaterialIdCatalog.AstralOre ||
                mat == MaterialIdCatalog.RedDiamondGem ||
                mat == MaterialIdCatalog.DiamondGem ||
                mat == MaterialIdCatalog.NaturalObsidian ||
                mat == MaterialIdCatalog.MithrilOre ||
                mat == MaterialIdCatalog.RubyGem ||
                mat == MaterialIdCatalog.SapphireGem ||
                mat == MaterialIdCatalog.EmeraldGem ||
                mat == MaterialIdCatalog.TitaniumOre ||
                (mat >= MaterialIdCatalog.OrichalcumOre && mat <= MaterialIdCatalog.VoidMetalOre))
            {
                return 3;
            }
            if (mat == MaterialIdCatalog.Basalt ||
                mat == MaterialIdCatalog.MagmaBlock ||
                mat == MaterialIdCatalog.GoldOre ||
                mat == MaterialIdCatalog.SilverOre ||
                mat == MaterialIdCatalog.AmethystGem)
            {
                return 2;
            }
            return 1;
        }

        public bool TryFeedQuartzToAwakenCrystal(
            Stage1HolsterAndBackpackController? holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null)
        {
            if (CurrentCrystalTier >= 1)
            {
                if (IsCrystalActive && CurrentCrystalTier < 5 && holsterCtrl != null &&
                    holsterCtrl.InventoryUi.CountResonanceCrystalForTier(CurrentCrystalTier + 1) > 0)
                {
                    return TryUpgradeCrystalWithResonance(holsterCtrl, combatBridge);
                }

                IsCrystalActive = !IsCrystalActive;
                LastFeedbackText = IsCrystalActive
                    ? $"💎 MADDE KRİSTALİ AKTİF (Kademe T{CurrentCrystalTier}): [Sol Tık] Vakumla | [Sağ Tık] İnşa Et | [V] Doğal/Mimari | [Shift+B] Malzeme | [B] Tarif & Malzeme Kitabı"
                    : "💎 Madde Kristali uyku moduna alındı ([C] ile tekrar açabilirsiniz).";
                return true;
            }

            if (holsterCtrl == null || !holsterCtrl.InventoryUi.TryConsumeOneHeldOrInventoryQuartz(this, out string consumedLabel))
            {
                return false;
            }

            AwakeningQuartzFedCount = Mathf.Clamp(AwakeningQuartzFedCount + 1, 1, 3);
            AwakeningPulseTimer = 0.90f;

            if (holsterCtrl.InventoryUi.SelectedHotbarIndex >= 0 && holsterCtrl.InventoryUi.GetActiveHotbarSlot().IsEmpty)
            {
                holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
            }

            if (AwakeningQuartzFedCount < 3)
            {
                LastFeedbackText =
                    $"💎 REZONANS KUVARSI YEDİRİLDİ ({AwakeningQuartzFedCount}/3 — {consumedLabel}): Bilekteki Madde Kristali parlıyor! Uyandırmak için {3 - AwakeningQuartzFedCount} Kuvars daha yedirin ([C] veya [Sağ Tık]).";
                return true;
            }

            AwakenOrUpgradeCrystalToTier(1);
            IsCrystalActive = true;
            holsterCtrl.InventoryUi.SyncWithCrystalStorage(this);
            LastFeedbackText =
                "✨ MADDE KRİSTALİ UYANDI (3/3 Kuvars -> Kademe T1 | Kapasite: 500 Blok)! [Sol Tık] Arazi Vakumla | [Sağ Tık] İnşa Et | [V] Doğal/Mimari | [Shift+B] Malzeme | [B] Tarif & Malzeme Kitabı";
            return true;
        }

        public void HandleHotkeysAndAim(
            float dt, UnityEngine.Camera? cam, bool backpackOpen, int activeSlot,
            Dictionary<(int cx, int cz), uint[]> worldChunks, Material? sharedMat,
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks = null)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            if (AwakeningPulseTimer > 0f) AwakeningPulseTimer = Mathf.Max(0f, AwakeningPulseTimer - dt);
            bool isCreativeModeNow = holsterCtrl != null && holsterCtrl.IsCreativeMode;
            if (isCreativeModeNow && CurrentCrystalTier < 5)
            {
                AwakenOrUpgradeCrystalToTier(5);
            }
            CrystalStorage.CrystalTier = (byte)Mathf.Clamp(CurrentCrystalTier, 0, 5);
            if (CurrentCrystalTier >= 1)
            {
                VacuumSystem.CrystalTier = (byte)Mathf.Clamp(CurrentCrystalTier, 1, 5);
            }
            if (!isCreativeModeNow && CurrentCrystalTier <= 0 && IsCrystalActive)
            {
                IsCrystalActive = false;
            }
            if (_actionCooldown > 0f) _actionCooldown = Mathf.Max(0f, _actionCooldown - dt);
            if (!backpackOpen)
            {
                bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                bool altHeld = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

                if (!ctrlHeld && !altHeld && Stage1GameSettings.IsActionKeyDown(Stage1GameSettings.KeyMatterCrystal))
                {
                    bool shift = shiftHeld;
                    bool isCreative = isCreativeModeNow;
                    if (isCreative)
                    {
                        if (CurrentCrystalTier < 5) AwakenOrUpgradeCrystalToTier(5);
                        IsCrystalActive = !IsCrystalActive;
                        LastFeedbackText = IsCrystalActive
                            ? $"💎 [YARATICI KRİSTAL AKTİF — T5]: Her Şeyi Kırar ([Sol Tık]) | ∞ İnşa ([Sağ Tık]) | Seçili: {GetMaterialDisplayName(SelectedMaterialId)} | [Shift+B] Malzeme | [Alt] 17'li Palet | [V] Doğal/Mimari | [Shift+T] Fırça"
                            : "💎 Madde Kristali kapatıldı ([C] ile tekrar açabilirsiniz).";
                    }
                    else if (CurrentCrystalTier <= 0)
                    {
                        if (!TryFeedQuartzToAwakenCrystal(holsterCtrl))
                        {
                            IsCrystalActive = false;
                            int haveQuartz = holsterCtrl != null ? holsterCtrl.InventoryUi.CountResonanceQuartzInInventory() : 0;
                            LastFeedbackText =
                                $"⚠️ UYUYAN MADDE KRİSTALİ (T0 | Yüklü: {AwakeningQuartzFedCount}/3): Elinize Kuvars alıp [C] veya [Sağ Tık] ile 3 kez yedirin! (Çantada: {haveQuartz})";
                        }
                    }
                    else if (IsCrystalActive)
                    {
                        if (CurrentCrystalTier < 5 && holsterCtrl != null &&
                            holsterCtrl.InventoryUi.CountResonanceCrystalForTier(CurrentCrystalTier + 1) > 0)
                        {
                            TryUpgradeCrystalWithResonance(holsterCtrl);
                        }
                        else
                        {
                            bool holdingAnyResonanceCrystal = holsterCtrl != null &&
                                holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ResonanceCrystal;
                            if (holdingAnyResonanceCrystal || shift)
                            {
                                TryUpgradeCrystalWithResonance(holsterCtrl);
                            }
                            else
                            {
                                IsCrystalActive = false;
                                string upgradeHint = CurrentCrystalTier < 5
                                    ? $" (T{CurrentCrystalTier + 1} evrimi için çantada T{CurrentCrystalTier + 1} Rezonans Kristali yok)"
                                    : " (Maksimum Kademe T5)";
                                LastFeedbackText =
                                    $"💎 Madde Kristali uyku moduna alındı{upgradeHint}. [C] ile açılır | [B] Tarif & Malzeme Kitabı.";
                            }
                        }
                    }
                    else
                    {
                        bool holdingMatchingResonance = CurrentCrystalTier < 5 && holsterCtrl != null &&
                            Stage1VisualHotbarAndInventoryUi.IsResonanceCrystalForTierSlot(
                                holsterCtrl.InventoryUi.GetActiveHotbarSlot(), CurrentCrystalTier + 1);
                        if (holdingMatchingResonance)
                        {
                            TryUpgradeCrystalWithResonance(holsterCtrl);
                        }
                        else
                        {
                            IsCrystalActive = true;
                            if (GetMaterialCountInCrystal(SelectedMaterialId) <= 0)
                            {
                                for (int m = 0; m < BuildableMaterials.Length; m++)
                                {
                                    if (GetMaterialCountInCrystal(BuildableMaterials[m]) > 0)
                                    {
                                        SelectMaterial(BuildableMaterials[m]);
                                        break;
                                    }
                                }
                            }
                            int nextTier = CurrentCrystalTier + 1;
                            bool hasUpgradeReady = CurrentCrystalTier < 5 && holsterCtrl != null &&
                                holsterCtrl.InventoryUi.CountResonanceCrystalForTier(nextTier) > 0;
                            string upgradeNote = hasUpgradeReady
                                ? $" | ✨ Çantada T{nextTier} Rezonans Kristali hazır: Evrim için tekrar [C]'ye basın!"
                                : (CurrentCrystalTier < 5 ? $" | Evrim: T{nextTier} Rezonans Kristali" : " | Maksimum T5");
                            LastFeedbackText =
                                $"💎 MADDE KRİSTALİ AKTİF (T{CurrentCrystalTier} | {CrystalStorage.CurrentTotalBlocks}/{CrystalStorage.MaxTotalBlocksCapacity} Blok){upgradeNote} | [V Basılı Tut] Kristal Çarkı (Mod / 22 Şekil / Malzeme / Fırça) | [B] Kitap";
                        }
                    }
                }
                if (!SuppressLegacyKeyVInput && IsCrystalActive && !ctrlHeld && !altHeld && Input.GetKeyDown(KeyCode.V))
                {
                    if (shiftHeld)
                    {
                        CycleArchitecturalShape(1);
                    }
                    else
                    {
                        ToggleNaturalScatterAndArchitecturalShape();
                    }
                }
                if (IsCrystalActive && !ctrlHeld && !altHeld && Input.GetKeyDown(KeyCode.R))
                {
                    bool shift = shiftHeld;
                    _selectedRotation24 = shift
                        ? (byte)((_selectedRotation24 + 1) % 24)
                        : (byte)((_selectedRotation24 + 1) & 3);
                    LastFeedbackText = shift
                        ? $"3B Tam Oryantasyon [Shift+R]: {_selectedRotation24}/23 (24-Yonlu Mimari Donus)"
                        : $"Yatay Yaw Rotasyonu [R]: {_selectedRotation24}/3 (90° Yatay Donus)";
                    if (WaveADeepDiagnosticProbe.Enabled)
                    {
                        RecordArchShapeProbeEvent(shift ? "RotateSO3_24" : "RotateYaw90", 0, 0, 0, SelectedShapeId, _selectedRotation24, SelectedMaterialId, SelectedShapeId, SelectedShapeId);
                    }
                }
                if (IsCrystalActive && shiftHeld && !ctrlHeld && !altHeld && Input.GetKeyDown(KeyCode.B))
                {
                    CycleCrystalMaterial(1, isCreativeModeNow);
                }
                float scroll = Input.GetAxis("Mouse ScrollWheel");
                if (IsCrystalActive && altHeld && !ctrlHeld && Mathf.Abs(scroll) > 0.001f)
                {
                    int delta = scroll > 0f ? 1 : -1;
                    _shapeIdx = (_shapeIdx + delta + ShapeWheelCycle.Length) % ShapeWheelCycle.Length;
                    if (_shapeIdx > 0)
                    {
                        _lastArchitecturalShapeIdx = _shapeIdx;
                    }
                    LastFeedbackText = $"İnşa Şekli [Alt+Tekerlek]: {GetShapeDisplayName(SelectedShapeId)} ([V] Doğal/Mimari Geçiş | [Shift+V] Mimari Şekiller)";
                    if (WaveADeepDiagnosticProbe.Enabled)
                    {
                        RecordArchShapeProbeEvent("WheelCycleShape", 0, 0, 0, SelectedShapeId, SelectedShapeId == 0 ? (byte)0 : _selectedRotation24, SelectedMaterialId, SelectedShapeId, SelectedShapeId);
                    }
                }
                else if (IsCrystalActive &&
                         ((shiftHeld && !ctrlHeld && !altHeld && Input.GetKeyDown(KeyCode.T)) ||
                          (shiftHeld && !altHeld && Mathf.Abs(scroll) > 0.001f)))
                {
                    int maxAllowedIdx = isCreativeModeNow ? (BrushRadiusSteps.Length - 1) : GetMaxBrushIndexForCrystalTier(Mathf.Max(1, CurrentCrystalTier));
                    int allowedCount = maxAllowedIdx + 1;
                    int delta = (shiftHeld && Mathf.Abs(scroll) > 0.001f) ? (scroll > 0f ? 1 : -1) : 1;
                    _brushRadiusIdx = (_brushRadiusIdx + delta + allowedCount) % allowedCount;
                    LastFeedbackText = $"Kristal Vakum Alanı [Shift+T / Shift+Tekerlek]: {BrushAreaLabel} (Yarıçap: {BrushRadiusMeters:0.1}m | Kademe Sınırı: T{CurrentCrystalTier})";
                }
                else if (IsCrystalActive && !ctrlHeld && !altHeld && !shiftHeld && Mathf.Abs(scroll) > 0.001f)
                {
                    CycleCrystalMaterial(scroll > 0f ? -1 : 1, isCreativeModeNow);
                }
            }
            UpdateTargetAimProbe(cam, worldChunks);
            UpdatePlacementGhostVisual(!backpackOpen && HasAimHit && AimHit.distance <= 8.5f, activeSlot, worldChunks, sharedMat, holsterCtrl, fluidChunks);
        }

        public void ExecuteMiningOrBuilding(
            float dt, int activeHolsterSlot, bool backpackOpen, int maxEditableY, Vector3 playerPosition,
            float playerCapsuleHeight, Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirtyChunks, Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks = null,
            HashSet<(int cx, int cz)>? dirtyFluidChunks = null,
            Transform? wristCrystalTransform = null,
            Stage1DirectionalCombatBridge? combatBridge = null,
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            bool externalMouseConsumed = false)
        {
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            bool crystalAltPaletteHeld = IsCrystalActive && (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt));
            bool lmb = !backpackOpen && !externalMouseConsumed && !crystalAltPaletteHeld && Input.GetMouseButton(0);
            UpdateVacuumBeamVisual(IsCrystalActive && lmb && HasAimHit && AimHit.distance <= 9.5f, wristCrystalTransform, sharedMat);

            if (backpackOpen || externalMouseConsumed || crystalAltPaletteHeld) return;

            bool isHoldingMaterialBlock = !IsCrystalActive && activeHolsterSlot == 4;
            if (isHoldingMaterialBlock && holsterCtrl != null)
            {
                VisualInventorySlot activeUiSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                byte slotMat = ResolveSlotBuildableMaterialId(in activeUiSlot);
                if (slotMat != MaterialIdCatalog.Air)
                {
                    SelectMaterial(slotMat);
                }
            }

            if (activeHolsterSlot != _lastActiveToolHolsterSlot)
            {
                _lastActiveToolHolsterSlot = activeHolsterSlot;
                if (combatBridge != null)
                {
                    combatBridge.ConsumePendingToolVoxelHit(out _, out _);
                    _lastToolSwingId = combatBridge.CurrentSwingId;
                }
            }

            if (combatBridge != null && combatBridge.ConsumePendingBreakOnPullOut(out Vector3Int deferredBreakCoord, out int deferredBreakSlot))
            {
                CompleteDeferredVoxelBreakOnPullOut(
                    deferredBreakSlot, maxEditableY, worldChunks, dirtyChunks, collapseBridge,
                    sharedMat, fluidChunks, dirtyFluidChunks, deferredBreakCoord);
                return;
            }

            if (!IsCrystalActive && (activeHolsterSlot == 2 || activeHolsterSlot == 3) && combatBridge != null)
            {
                bool hasBladeVoxelHit = combatBridge.ConsumePendingToolVoxelHit(out Vector3Int bladeHitCoord, out float bladeImpactPower);
                bool isNewIntentionalSwing = combatBridge.CurrentSwingId > 0 && _lastToolSwingId != combatBridge.CurrentSwingId;
                bool isFullArcReady = isNewIntentionalSwing &&
                                      combatBridge.SlashPhase == BallisticSlashPhase.ActiveFullArcSwing &&
                                      combatBridge.SlashProgress01 >= 0.36f;

                if (isNewIntentionalSwing && (isFullArcReady || hasBladeVoxelHit))
                {
                    UnityEngine.Camera? activeCam = UnityEngine.Camera.main;
                    if (activeCam != null)
                    {
                        Vector3 camFwd = activeCam.transform.forward;
                        Vector3 camRight = activeCam.transform.right;
                        Vector2 slashDir = combatBridge.CurrentSlashDirUnit;
                        Vector3 strikeDirXZ = new Vector3(
                            camFwd.x + camRight.x * slashDir.x * 0.45f,
                            0f,
                            camFwd.z + camRight.z * slashDir.x * 0.45f);
                        if (strikeDirXZ.sqrMagnitude > 0.01f)
                        {
                            collapseBridge.PreferredStrikeDirectionXZ = strikeDirXZ.normalized;
                        }

                        // Yerde yatan devrilmis bir agac kutugune baltayla vurulduysa kutugu parcalara ayirip odun topla!
                        if (collapseBridge.TryChopFallenTreeLog(
                                activeCam.transform.position,
                                activeCam.transform.forward,
                                2.85f,
                                activeHolsterSlot == 3 ? 0.55f : 0.35f,
                                out string logChopFeedback))
                        {
                            _lastToolSwingId = combatBridge.CurrentSwingId;
                            var logRes = combatBridge.ResolveAndApplyToolStrikeImpact(
                                activeHolsterSlot,
                                collapseBridge.LastLogChopMaterialId,
                                targetBrokeOnHit: collapseBridge.LastLogChopSplitOrBucked,
                                hasRequiredToolTier: true,
                                collapseBridge.LastLogChopHitPoint,
                                new Vector3Int(int.MinValue, int.MinValue, int.MinValue));
                            LastFeedbackText = logRes.Outcome == ImpactResponseOutcome.Lodge
                                ? $"{logChopFeedback} -> [🪓 KÜTÜKTE SAPLANDI! Fareyi geri çekerek çıkarıp tekrar vurun!]"
                                : logChopFeedback;
                            return;
                        }
                    }
                }

                // FAZ C5: Yalnızca gerçek alet başı teması (hasBladeVoxelHit) veya alet erişim mesafesi (<= 2.55m) içindeki hedef vurulur!
                bool hasCloseSwingStrike = !hasBladeVoxelHit &&
                                           isFullArcReady &&
                                           HasAimHit && AimHit.distance <= 2.55f;

                if (isNewIntentionalSwing && (hasBladeVoxelHit || hasCloseSwingStrike))
                {
                    _lastToolSwingId = combatBridge.CurrentSwingId;
                    Vector3Int targetCoord = (HasAimHit && AimHit.distance <= 2.55f &&
                                              (!hasBladeVoxelHit || Vector3Int.Distance(bladeHitCoord, AimVoxelCoord) <= 1.8f))
                        ? AimVoxelCoord
                        : bladeHitCoord;
                    // FAZ C6: bladeImpactPower zaten 0.85..2.25 aralığındadır (/24f birim hatası düzeltildi!)
                    float impactMult = hasBladeVoxelHit
                        ? Mathf.Clamp(bladeImpactPower, 0.85f, 2.25f)
                        : Mathf.Clamp(combatBridge.AngularSpeedMagnitude / 8.5f, 0.90f, 1.85f);
                    byte contactFlag = hasBladeVoxelHit ? (byte)1 : (byte)2;

                    ExecutePhysicalToolStrike(
                        activeHolsterSlot, maxEditableY, worldChunks, dirtyChunks, collapseBridge, sharedMat,
                        fluidChunks, dirtyFluidChunks, targetCoord, impactMult, holsterCtrl, combatBridge, contactFlag);
                    return;
                }
            }

            if (!IsCrystalActive && holsterCtrl != null &&
                Stage1VisualHotbarAndInventoryUi.IsResonanceQuartzSlot(holsterCtrl.InventoryUi.GetActiveHotbarSlot()) &&
                Input.GetMouseButtonDown(1))
            {
                if (CurrentCrystalTier <= 0)
                {
                    _actionCooldown = 0.18f;
                    TryFeedQuartzToAwakenCrystal(holsterCtrl, combatBridge);
                    return;
                }
            }

            if (holsterCtrl != null &&
                holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.ResonanceCrystal &&
                Input.GetMouseButtonDown(1))
            {
                _actionCooldown = 0.18f;
                TryUpgradeCrystalWithResonance(holsterCtrl, combatBridge);
                return;
            }

            if (!HasAimHit || _actionCooldown > 0f || AimHit.distance > 9.5f) return;

            if (!IsCrystalActive && holsterCtrl != null &&
                holsterCtrl.InventoryUi.GetActiveHotbarSlot().Kind == InventoryItemKind.FlintStone &&
                AimHit.distance <= 3.8f)
            {
                if (Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(0))
                {
                    _actionCooldown = 0.22f;
                    LastFeedbackText =
                        "🪨 FİZİKSEL TAŞ YONTMA: Yerdeki bir Ham Taş Parçasına (veya [Q] ile yere bıraktığınız taşa) bakıp Çakmaktaşı ile [R] tuşuna basın!";
                    return;
                }
            }

            if (!IsCrystalActive && activeHolsterSlot == 5 && AimHit.distance <= 4.8f)
            {
                bool chiselLmb = Input.GetMouseButtonDown(0) || Input.GetMouseButton(0);
                bool chiselRmb = Input.GetMouseButtonDown(1);
                if (chiselLmb || chiselRmb)
                {
                    _actionCooldown = 0.14f;
                    ExecuteMicroChiselAction(
                        carveMode: chiselLmb, maxEditableY, playerPosition, playerCapsuleHeight,
                        worldChunks, dirtyChunks, collapseBridge, sharedMat, fluidChunks, dirtyFluidChunks);
                    return;
                }
            }

            if (!IsCrystalActive && activeHolsterSlot == 6 && AimHit.distance <= 8.5f)
            {
                bool flaskLmb = Input.GetMouseButtonDown(0);
                bool flaskRmb = Input.GetMouseButtonDown(1);
                if (flaskLmb || flaskRmb)
                {
                    _actionCooldown = flaskLmb ? 0.16f : 0.20f;
                    ExecuteFluidFlaskAction(
                        scoopMode: flaskLmb, maxEditableY, worldChunks, dirtyChunks,
                        fluidChunks, dirtyFluidChunks, holsterCtrl);
                    return;
                }
            }

            if (IsCrystalActive && IsFlattenModeActive)
            {
                bool flattenHeld = Input.GetMouseButton(0) || Input.GetMouseButton(1);
                if (!flattenHeld)
                {
                    _flattenPlaneLocked = false;
                    return;
                }
                if (HasAimHit && AimHit.distance <= 9.5f)
                {
                    if (!_flattenPlaneLocked)
                    {
                        _flattenTargetVoxelY = Mathf.Clamp(AimVoxelCoord.y, 2, maxEditableY - 2);
                        _flattenPlaneLocked = true;
                    }
                    bool isCreative = holsterCtrl != null && holsterCtrl.IsCreativeMode;
                    byte fillMat = SelectedMaterialId == MaterialIdCatalog.Air ? MaterialIdCatalog.Dirt : SelectedMaterialId;
                    float flattenRadius = Mathf.Max(1.65f, BrushRadiusMeters);
                    _actionCooldown = 0.08f;

                    var res = CrystalTerrainFlattenUtility.ApplyFlattenBrush(
                        AimVoxelCoord.x,
                        AimVoxelCoord.z,
                        _flattenTargetVoxelY,
                        flattenRadius,
                        maxEditableY,
                        fillMat,
                        isCreative,
                        worldChunks,
                        dirtyChunks,
                        onShavedDeposit: isCreative
                            ? (Action<byte>?)null
                            : mat => CrystalStorage.TryDepositMassQ24_8(mat, CrystalMassStorageData.OneBlockQ24_8, 0),
                        onFillWithdraw: isCreative
                            ? (Func<byte, bool>?)null
                            : mat => CrystalStorage.TryWithdrawMassQ24_8(mat, CrystalMassStorageData.OneBlockQ24_8, out _));

                    if (res.ShavedVoxels > 0 || res.FilledVoxels > 0)
                    {
                        OnTerrainVoxelModified?.Invoke(AimVoxelCoord.x, _flattenTargetVoxelY, AimVoxelCoord.z);
                        LastFeedbackText =
                            $"📐 YER DÜZLEME (Y={_flattenTargetVoxelY} | R={flattenRadius:0.1}m): -{res.ShavedVoxels} traşlandı, +{res.FilledVoxels} dolduruldu" +
                            (res.SkippedProtectedVoxels > 0 ? $" | 🛡️ {res.SkippedProtectedVoxels} oyuncu/cevher bloğu korundu" : string.Empty);
                    }
                }
                return;
            }

            bool placeClick = isHoldingMaterialBlock
                ? (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0) || Input.GetMouseButtonDown(1) || Input.GetMouseButton(1))
                : (IsCrystalActive && (Input.GetMouseButtonDown(1) || Input.GetMouseButton(1)));
            if (placeClick)
            {
                _actionCooldown = 0.14f;
                ExecuteCrystalOrRubblePlacement(
                    maxEditableY, playerPosition, playerCapsuleHeight, worldChunks, dirtyChunks,
                    collapseBridge, sharedMat, fluidChunks, dirtyFluidChunks, activeHolsterSlot, holsterCtrl);
                return;
            }
            if (!lmb) return;

            if (IsCrystalActive)
            {
                UnityEngine.Camera? activeCam = UnityEngine.Camera.main;
                if (activeCam != null)
                {
                    Vector3 fwdXZ = new Vector3(activeCam.transform.forward.x, 0f, activeCam.transform.forward.z);
                    if (fwdXZ.sqrMagnitude > 0.01f) collapseBridge.PreferredStrikeDirectionXZ = fwdXZ.normalized;
                }
                _actionCooldown = 0.09f / Mathf.Clamp(Stage1GameSettings.MiningSpeedMultiplier, 0.5f, 4.0f);
                ExecuteCrystalVacuumBrush(maxEditableY, worldChunks, dirtyChunks, collapseBridge, sharedMat, fluidChunks, dirtyFluidChunks, holsterCtrl);
            }
            else if (activeHolsterSlot == 0)
            {
                // Faz 2.1: Çıplak elle [Sol Tık] ASLA zemin/blok kazmaz ve enerji (EP) tüketmez!
                // Sol Tık yalnızca çalıları kırar veya canlılara yumruk atar; toprak/kum/kil ise [Çömel + E Basılı Tut] ile avuçlanır.
                return;
            }
            else if ((activeHolsterSlot == 2 || activeHolsterSlot == 3) && AimHit.distance <= 2.85f &&
                     (combatBridge == null || combatBridge.SlashPhase == BallisticSlashPhase.IdleInGuard))
            {
                LastFeedbackText = "FIZIKSEL VURUS: [Sol Tik] ile aleti savurun! Saplanirsa [Sag Tik / Fareyi Geri Cek] ile sokun.";
            }
        }

        private void ExecuteMicroChiselAction(
            bool carveMode, int maxY, Vector3 playerPos, float capsuleH,
            Dictionary<(int cx, int cz), uint[]> worldChunks, HashSet<(int cx, int cz)> dirty,
            Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks)
        {
            if (carveMode)
            {
                int wx = AimVoxelCoord.x, wy = Mathf.Clamp(AimVoxelCoord.y, 1, maxY - 2), wz = AimVoxelCoord.z;
                int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
                if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) return;
                int idx = (wy << 8) | (lz << 4) | lx;
                uint raw = voxels[idx];
                byte mat = VoxelBitUtility.GetMaterialId(raw);
                if (mat == MaterialIdCatalog.Air || mat == MaterialIdCatalog.Bedrock) return;

                byte depositMat = mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat;
                byte dmg4 = VoxelBitUtility.GetDamageState(raw);
                byte curShape = VoxelBitUtility.GetShapeId(raw);

                // Kutle Korunumu: Yontulan 0.25m alt-voksel (1/64 blok = 4 Q24.8 birim) Madde Kristaline aktarilir!
                CrystalStorage.TryDepositMassQ24_8(depositMat, CrystalMassStorageData.OneMicroSubVoxelQ24_8, dmg4);

                if (curShape != VoxelBitUtility.ChiseledMicroVoxelShapeId)
                {
                    byte poolIdx = (byte)(32 + ((wx * 19 + wy * 37 + wz * 11 + AimSubVoxelX * 3 + AimSubVoxelY * 5 + AimSubVoxelZ * 7) & 0x7F));
                    voxels[idx] = VoxelBitUtility.PackChiseled(
                        depositMat, poolIdx, VoxelBitUtility.GetOriginState(raw), dmg4);
                    LooseRubbleShardCount++;
                    MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy);
                    LastFeedbackText =
                        $"0.25m MIKRO-KESKI: {GetMaterialDisplayName(mat)} Alt-Kup ({AimSubVoxelX},{AimSubVoxelY},{AimSubVoxelZ}) Yontuldu! (+4 Q24.8 Kutle & +1 Moloz)";
                }
                else
                {
                    voxels[idx] = 0u;
                    MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy, checkTreeFell: false);
                    WakeChunkFluidsOnEdit(cx, cz, lx, wy, lz, maxY, fluidChunks, dirtyFluidChunks);
                    SpawnDroppedWorldItem(new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f), mat, VoxelBitUtility.ChiseledMicroVoxelShapeId, 1, sharedMat);
                    collapseBridge.EvaluateCollapseAroundSeed(worldChunks, dirty, new Vector3Int(wx, wy, wz), 0f, sharedMat, out _, out _);
                    LastFeedbackText = $"0.25m MIKRO-KESKI: {GetMaterialDisplayName(mat)} Mikro-Blok sokuldu ve yere dustu!";
                }
            }
            else
            {
                int wx = PlacementVoxelCoord.x, wy = Mathf.Clamp(PlacementVoxelCoord.y, 1, maxY - 2), wz = PlacementVoxelCoord.z;
                if (!Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(wx, wy, wz, playerPos, capsuleH))
                {
                    LastFeedbackText = "ANTI-GOMULME KORUMASI: Oyuncu kapsulu icine mikro-blok konulamaz!";
                    return;
                }
                int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
                if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) return;
                byte mat = SelectedMaterialId;
                byte restoredDmg = 0;
                if (!CrystalStorage.TryWithdrawMassQ24_8(mat, CrystalMassStorageData.OneMicroSubVoxelQ24_8, out restoredDmg))
                {
                    if (LooseRubbleShardCount <= 0)
                    {
                        LastFeedbackText = "Stokta 0.25m mikro-blok icin Q24.8 kutle veya Tas Moloz yok!";
                        return;
                    }
                    LooseRubbleShardCount--;
                }
                byte poolIdx = (byte)(64 + ((wx * 17 + wy * 31 + wz * 13 + AimSubVoxelX) & 0x7F));
                voxels[(wy << 8) | (lz << 4) | lx] = VoxelBitUtility.PackChiseled(
                    mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat,
                    poolIdx, BlokKokenDurumu.OyuncuItemBlogu, restoredDmg);
                MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy);
                LastFeedbackText = $"0.25m MIKRO-KESKI [RMB]: {GetMaterialDisplayName(mat)} Alt-Kup ({AimSubVoxelX},{AimSubVoxelY},{AimSubVoxelZ}) Konuldu (Hasar:{restoredDmg}/15)!";
            }
        }

        private void ExecuteFluidFlaskAction(
            bool scoopMode, int maxY,
            Dictionary<(int cx, int cz), uint[]> worldChunks, HashSet<(int cx, int cz)> dirty,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks,
            Stage1HolsterAndBackpackController? holsterCtrl)
        {
            if (fluidChunks == null) return;

            VisualInventorySlot activeSlot = holsterCtrl != null
                ? holsterCtrl.InventoryUi.GetActiveHotbarSlot()
                : new VisualInventorySlot { Kind = InventoryItemKind.ToolFluidFlask, SubId = 1, Count = 1, Durability01 = 1f };

            InventoryItemKind containerKind = Stage1VisualHotbarAndInventoryUi.IsFluidContainerKind(activeSlot.Kind)
                ? activeSlot.Kind
                : InventoryItemKind.ToolFluidFlask;
            int maxCapUnits = Stage1VisualHotbarAndInventoryUi.GetFluidContainerMaxUnits(containerKind);
            byte currentFluidSubId = activeSlot.SubId;
            int currentStoredUnits = Stage1VisualHotbarAndInventoryUi.GetSlotStoredFluidUnits(in activeSlot);
            string containerShortTitle = containerKind == InventoryItemKind.ToolFluidCauldron
                ? "TASINABILIR KAZAN"
                : (containerKind == InventoryItemKind.ToolFluidBucket ? "SIVI KOVASI" : "SIVI MATARASI");

            if (scoopMode)
            {
                int roomLeft = maxCapUnits - currentStoredUnits;
                if (currentFluidSubId != 0 && roomLeft <= 0)
                {
                    LastFeedbackText = $"{containerShortTitle} [LMB]: Kap zaten tamamen dolu ({maxCapUnits}/{maxCapUnits} birim)! [Sag Tik] ile dokun.";
                    return;
                }

                FluidType requiredType = currentFluidSubId == 2
                    ? FluidType.Lava
                    : (currentFluidSubId == 1 ? FluidType.Water : FluidType.None);

                int scoopedUnits = FluidPorosityUtility.ScoopFluidIntoContainer(
                    worldChunks,
                    fluidChunks,
                    dirtyFluidChunks,
                    AimVoxelCoord.x,
                    AimVoxelCoord.y,
                    AimVoxelCoord.z,
                    maxY,
                    requiredType,
                    Math.Max(1, roomLeft),
                    out FluidType scoopedType);

                if (scoopedUnits > 0 && scoopedType != FluidType.None)
                {
                    byte newSubId = scoopedType == FluidType.Lava ? (byte)2 : (byte)1;
                    int updatedUnits = Mathf.Clamp(currentStoredUnits + scoopedUnits, 1, maxCapUnits);
                    holsterCtrl?.InventoryUi.UpdateSelectedFluidContainerUnits(newSubId, updatedUnits);

                    int aimCx = FloorDiv16(AimVoxelCoord.x), aimCz = FloorDiv16(AimVoxelCoord.z);
                    WakeChunkFluidsOnEdit(
                        aimCx, aimCz,
                        AimVoxelCoord.x - aimCx * 16,
                        Mathf.Clamp(AimVoxelCoord.y, 1, maxY - 2),
                        AimVoxelCoord.z - aimCz * 16,
                        maxY, fluidChunks, dirtyFluidChunks);

                    Stage1InteractivePlayController.RecordFluidFlaskEventStatic(
                        scoopedType == FluidType.Lava ? "SCOOP_LAVA" : "SCOOP_WATER",
                        AimVoxelCoord.x, AimVoxelCoord.y, AimVoxelCoord.z, -scoopedUnits);

                    string fName = scoopedType == FluidType.Lava ? "Lav (Magma)" : "Su";
                    LastFeedbackText = $"{containerShortTitle} [LMB]: Havzadan +{scoopedUnits} birim {fName} dolduruldu! (Doluluk: {updatedUnits}/{maxCapUnits})";
                    return;
                }

                LastFeedbackText = $"{containerShortTitle} [LMB]: Hedef noktada doldurulacak Su veya Lav bulunamadi! Bir gol/havzaya yaklasip nisan alin.";
                return;
            }
            else
            {
                if (currentFluidSubId == 0 || currentStoredUnits <= 0)
                {
                    LastFeedbackText = $"{containerShortTitle} BOS! Tekrar dokmek icin bir su veya lav kaynagina gidip [Sol Tik] ile doldurun.";
                    return;
                }

                FluidType pourType = currentFluidSubId == 2 ? FluidType.Lava : FluidType.Water;
                Vector3 hitNorm = AimHit.normal.sqrMagnitude > 0.001f ? AimHit.normal.normalized : Vector3.up;
                bool useMeshSurf = _hasExactMeshSurfaceHit && Vector3.Distance(_exactMeshSurfacePoint, AimHit.point) <= 2.4f;
                Vector3 surfNorm = useMeshSurf ? _exactMeshSurfaceNormal : hitNorm;

                if (!FluidPorosityUtility.TryResolveFluidPourCell(
                        worldChunks,
                        fluidChunks,
                        maxY,
                        pourType,
                        AimVoxelCoord.x, AimVoxelCoord.y, AimVoxelCoord.z,
                        PlacementVoxelCoord.x, PlacementVoxelCoord.y, PlacementVoxelCoord.z,
                        surfNorm.x, surfNorm.y, surfNorm.z,
                        useMeshSurf,
                        _exactMeshSurfacePoint.x, _exactMeshSurfacePoint.y, _exactMeshSurfacePoint.z,
                        out int wx, out int wy, out int wz))
                {
                    LastFeedbackText = $"{containerShortTitle} [RMB]: Hedef nokta tamamen kapali, acik bir yuzeye nisan alin.";
                    return;
                }

                int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
                if (!fluidChunks.TryGetValue((cx, cz), out ushort[]? fluids) || fluids == null) return;
                int idx = (wy << 8) | (lz << 4) | lx;

                FluidCell16 existing = new FluidCell16(fluids[idx]);
                if (existing.Type != FluidType.None && existing.Type != pourType && worldChunks.TryGetValue((cx, cz), out uint[]? voxels))
                {
                    if (existing.Mass >= 128 && currentStoredUnits >= 128)
                    {
                        int consumedMass = existing.Mass;
                        fluids[idx] = 0;
                        voxels[idx] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.NaturalObsidian, VoxelBitUtility.FullDensity, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                        MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks);
                        WakeChunkFluidsOnEdit(cx, cz, lx, wy, lz, maxY, fluidChunks, dirtyFluidChunks);

                        int leftAfterReaction = Math.Max(0, currentStoredUnits - 255);
                        holsterCtrl?.InventoryUi.UpdateSelectedFluidContainerUnits(
                            leftAfterReaction > 0 ? currentFluidSubId : (byte)0, leftAfterReaction);

                        Stage1InteractivePlayController.RecordFluidFlaskEventStatic("POUR_OBSIDIAN_REACTION", wx, wy, wz, -consumedMass);
                        LastFeedbackText = "STOKIYOMETRIK REAKSIYON: Su + Lav (>=128) birlesti -> Dogal Obsidyen Blogu olustu!";
                        return;
                    }
                }

                int pouredUnits = FluidPorosityUtility.ApplyContainerFluidPour(
                    worldChunks, fluidChunks, dirtyFluidChunks, wx, wy, wz, maxY, pourType, requestedUnits: currentStoredUnits);
                if (pouredUnits <= 0)
                {
                    LastFeedbackText = $"{containerShortTitle} [RMB]: Hedef nokta agzina kadar dolu!";
                    return;
                }

                int remainingInContainer = Math.Max(0, currentStoredUnits - pouredUnits);
                byte nextSubId = remainingInContainer > 0 ? currentFluidSubId : (byte)0;
                holsterCtrl?.InventoryUi.UpdateSelectedFluidContainerUnits(nextSubId, remainingInContainer);

                int wakeSpread = containerKind == InventoryItemKind.ToolFluidCauldron ? 3 : 2;
                for (int dz = -wakeSpread; dz <= wakeSpread; dz++)
                {
                    for (int dx = -wakeSpread; dx <= wakeSpread; dx++)
                    {
                        int wkx = wx + dx, wkz = wz + dz;
                        int wkCx = FloorDiv16(wkx), wkCz = FloorDiv16(wkz);
                        WakeChunkFluidsOnEdit(wkCx, wkCz, wkx - wkCx * 16, wy, wkz - wkCz * 16, maxY, fluidChunks, dirtyFluidChunks);
                    }
                }

                Stage1InteractivePlayController.RecordFluidFlaskEventStatic(
                    pourType == FluidType.Lava ? "POUR_LAVA" : "POUR_WATER", wx, wy, wz, pouredUnits);

                string fName = pourType == FluidType.Lava ? "Lav (Magma)" : "Su";
                string emptyNotice = remainingInContainer <= 0
                    ? " (Kap BOSALDI! Gol/havzadan tekrar doldurun)"
                    : $" (Kalan: {remainingInContainer}/{maxCapUnits})";
                LastFeedbackText = $"{containerShortTitle} [RMB]: +{pouredUnits} birim {fName} dokuldu!{emptyNotice}";
            }
        }

        private void ExecutePhysicalToolStrike(
            int slot, int maxY, Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty, Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks,
            Vector3Int targetCoord, float impactMultiplier = 1.0f,
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            Stage1DirectionalCombatBridge? combatBridge = null,
            byte contactFlag = 1)
        {
            int wx = targetCoord.x, wy = Mathf.Clamp(targetCoord.y, 1, maxY - 2), wz = targetCoord.z;
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) return;
            int idx = (wy << 8) | (lz << 4) | lx;
            uint raw = voxels[idx];
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == MaterialIdCatalog.Air) return;
            Vector3 hitWorldPos = (HasAimHit && AimHit.distance <= 4.2f)
                ? AimHit.point
                : (combatBridge != null && combatBridge.PendingToolVoxelHitPoint.sqrMagnitude > 0.01f
                    ? combatBridge.PendingToolVoxelHitPoint
                    : new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f));
            if (mat == MaterialIdCatalog.Bedrock)
            {
                if (slot == 2 || slot == 3) combatBridge?.TriggerWallRicochetAndAbort(hitWorldPos, mat, 0.72f);
                LastFeedbackText = "KIRILMAZ ZEMIN (Bedrock): Ana kaya katmani hicbir fiziksel aletle kirilamaz!";
                return;
            }

            if (_lastMinedVoxelCoord != targetCoord)
            {
                _lastMinedVoxelCoord = targetCoord;
                _miningDamageAccumulator = 0f;
            }

            float hardness = GetMaterialHardness(mat);
            bool isWood = MaterialIdCatalog.IsNaturalTreeWoodMaterial(mat) ||
                          mat == MaterialIdCatalog.WoodPlank;
            bool isSoftEarth = mat == MaterialIdCatalog.Dirt || mat == MaterialIdCatalog.Grass ||
                               mat == MaterialIdCatalog.Sand || mat == MaterialIdCatalog.LooseRubble ||
                               mat == MaterialIdCatalog.GlowingMoss;

            float toolPower;
            if (slot == 0)
            {
                if (isWood)
                {
                    LastFeedbackText =
                        "⛔ ÇIPLAK ELLE AĞAÇ KIRILAMAZ! Yerden [E] ile Çakmaktaşı + Kuru Dal + Bitki Lifi toplayıp kayada yontarak [I] Çantada İlkel Balta üretin!";
                    return;
                }
                if (!isSoftEarth || hardness >= 2.0f)
                {
                    LastFeedbackText = $"BOS EL [0]: {GetMaterialDisplayName(mat)} (Sertlik:{hardness:0.1}) ciplak elle kirilamaz! İlkel Taş Kazma üretin.";
                    return;
                }
                toolPower = 9.5f;
            }
            else if (slot == 3)
            {
                if (!isWood && !isSoftEarth)
                {
                    combatBridge?.ResolveAndApplyToolStrikeImpact(
                        slot, mat, targetBrokeOnHit: false, hasRequiredToolTier: false, hitWorldPos, targetCoord);
                    LastFeedbackText = $"💥 BALTA TAŞTAN SEKTİ [3]: {GetMaterialDisplayName(mat)} baltayla kırılamaz, kıvılcımla sekti! [2] Demir Kazma kullanin.";
                    return;
                }
                if (CurrentToolDurability <= 0f)
                {
                    LastFeedbackText = "ERR_TOOL_BROKEN: Balta asinmis! Ors yaninda [E] ile onarin.";
                    return;
                }
                toolPower = isWood ? 36.0f : 18.0f;
            }
            else
            {
                if (CurrentToolDurability <= 0f)
                {
                    LastFeedbackText = "ERR_TOOL_BROKEN: Kazma asinmis (%0 Dayaniklilik)! Ors yaninda [E] ile onarin.";
                    return;
                }
                byte reqToolTier = GetRequiredToolTierForMaterial(mat);
                if (reqToolTier > CurrentToolTier)
                {
                    combatBridge?.ResolveAndApplyToolStrikeImpact(
                        slot, mat, targetBrokeOnHit: false, hasRequiredToolTier: false, hitWorldPos, targetCoord);
                    LastFeedbackText = $"ERR_TOOL_TIER_TOO_LOW: {GetMaterialDisplayName(mat)} icin Kademe T{reqToolTier} Kazma gerekli (Mevcut: T{CurrentToolTier} — Ors yaninda [E] ile yukseltin)!";
                    return;
                }
                toolPower = isWood ? 14.0f : 26.0f * (1f + (CurrentToolTier - 2) * 0.25f);
            }

            if (slot == 2 || slot == 3)
            {
                CurrentToolDurability = Mathf.Max(0f, CurrentToolDurability - 0.5f * Stage1GameSettings.ToolDurabilityLossMultiplier);
                holsterCtrl?.InventoryUi.UpdateSelectedToolDurability(ToolDurability01);
                _pendingMiningStaminaDrain += 4.0f;
            }
            else
            {
                _pendingMiningStaminaDrain += 3.5f;
            }

            // Fiziksel darbe toklugu / hit-stop: Darbe aninda micro-freeze vererek vurus agirligini hissettir
            combatBridge?.TriggerHitStop(0.055f);

            if (slot != 0)
            {
                toolPower *= Mathf.Clamp(CurrentToolQualityMultiplier, 0.35f, 1.35f);
            }

            float strikeGain = (slot == 0
                ? (toolPower / hardness) * 0.14f
                : (toolPower / hardness) * 0.34f * Mathf.Max(0.75f, impactMultiplier)) * Stage1GameSettings.MiningSpeedMultiplier;
            _miningDamageAccumulator += strikeGain;
            int dmgStep = Mathf.FloorToInt(_miningDamageAccumulator);
            if (dmgStep <= 0)
            {
                AimDamageState = VoxelBitUtility.GetDamageState(raw);
                if (slot == 2 || slot == 3)
                {
                    combatBridge?.ResolveAndApplyToolStrikeImpact(
                        slot, mat, targetBrokeOnHit: false, hasRequiredToolTier: true, hitWorldPos, targetCoord);
                }
                LastFeedbackText = $"{GetMaterialDisplayName(mat)} Darbe Aliyor... Hasar: {AimDamageState}/15 (Sertlik: {hardness:0.1} | Alet:%{ToolDurability01 * 100f:0}) [SAPLANDI -> Geri Cekin!]";
                return;
            }
            _miningDamageAccumulator -= dmgStep;

            byte prevDmg = VoxelBitUtility.GetDamageState(raw);
            int nextDmg = prevDmg + dmgStep;
            if (nextDmg < 15)
            {
                voxels[idx] = VoxelBitUtility.WithDamageState(raw, (byte)nextDmg);
                AimDamageState = (byte)nextDmg;
                if ((nextDmg >> 2) != (prevDmg >> 2))
                {
                    dirty.Add((cx, cz));
                    Stage1InteractivePlayController.NotifyWorldVoxelEdited(cx, cz, wy, lx, lz, includeNeighbors: false);
                }
                if (slot == 2 || slot == 3)
                {
                    combatBridge?.ResolveAndApplyToolStrikeImpact(
                        slot, mat, targetBrokeOnHit: false, hasRequiredToolTier: true, hitWorldPos, targetCoord,
                        deferBlockBreakUntilPullOut: false, damageBefore: prevDmg, damageAfter: (byte)nextDmg, contactFlag: contactFlag);
                }
                LastFeedbackText = $"🪓 SAPLANDI! {GetMaterialDisplayName(mat)} Catliyor... Hasar: {AimDamageState}/15 (+{dmgStep} | Alet:%{ToolDurability01 * 100f:0}) -> [Cekip Cikarmak Icin Fareyi Geri Cekin / Sag Tik!]";
                return;
            }

            // FAZ D3: Ertelenmiş Kırılma (Deferred Break on Pull-Out):
            // Eğer blok ilk vuruşta (prevDmg == 0) tek darbede kırılacak kadar hasar aldıysa bile,
            // alet önce bloğa saplanır (Hasar: 14/15) ve oyuncu aleti çekip çıkardığı anda blok parçalanır!
            if ((slot == 2 || slot == 3) && prevDmg == 0 && combatBridge != null)
            {
                voxels[idx] = VoxelBitUtility.WithDamageState(raw, 14);
                AimDamageState = 14;
                dirty.Add((cx, cz));
                Stage1InteractivePlayController.NotifyWorldVoxelEdited(cx, cz, wy, lx, lz, includeNeighbors: false);

                var deferredRes = combatBridge.ResolveAndApplyToolStrikeImpact(
                    slot, mat, targetBrokeOnHit: true, hasRequiredToolTier: true, hitWorldPos, targetCoord,
                    deferBlockBreakUntilPullOut: true, damageBefore: prevDmg, damageAfter: 14, contactFlag: contactFlag);
                if (deferredRes.Outcome == ImpactResponseOutcome.Lodge)
                {
                    LastFeedbackText = $"🪓 DERİN SAPLANDI! {GetMaterialDisplayName(mat)} (14/15) -> [Çekip Çıkardığınız Anda Parçalanacak! Sağ Tık / Geri Çek!]";
                    return;
                }
            }

            if (slot == 2 || slot == 3)
            {
                combatBridge?.ResolveAndApplyToolStrikeImpact(
                    slot, mat, targetBrokeOnHit: true, hasRequiredToolTier: true, hitWorldPos, targetCoord,
                    deferBlockBreakUntilPullOut: false, damageBefore: prevDmg, damageAfter: 15, contactFlag: contactFlag);
            }

            CompleteDeferredVoxelBreakOnPullOut(
                slot, maxY, worldChunks, dirty, collapseBridge, sharedMat, fluidChunks, dirtyFluidChunks, targetCoord);
        }

        public void CompleteDeferredVoxelBreakOnPullOut(
            int slot, int maxY, Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty, Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks,
            Vector3Int targetCoord)
        {
            int wx = targetCoord.x, wy = Mathf.Clamp(targetCoord.y, 1, maxY - 2), wz = targetCoord.z;
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) return;
            int idx = (wy << 8) | (lz << 4) | lx;
            uint raw = voxels[idx];
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == MaterialIdCatalog.Air || mat == MaterialIdCatalog.Bedrock) return;
            bool isWood = MaterialIdCatalog.IsNaturalTreeWoodMaterial(mat) ||
                          mat == MaterialIdCatalog.WoodPlank;

            byte brokenShape = VoxelBitUtility.GetShapeId(raw);
            voxels[idx] = 0u;
            if (brokenShape == 0)
            {
                CarveSmoothSdfCraterNeighbors(wx, wy, wz, maxY, worldChunks, dirty);
            }
            MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy, checkTreeFell: isWood);
            WakeChunkFluidsOnEdit(cx, cz, lx, wy, lz, maxY, fluidChunks, dirtyFluidChunks);

            Vector3 dropWorldPos = new Vector3(wx + 0.5f, wy + 0.55f, wz + 0.5f);
            string harvestNote;

            // Gercekci Döküntü / Madencilik Eşyaları (The Forest & Vintage Story tarzı)
            if (isWood)
            {
                SpawnDroppedWorldItem(dropWorldPos, mat, shape: 63, count: 2, sharedMat, "Yarma Odun");
                SpawnDroppedWorldItem(dropWorldPos + Vector3.up * 0.14f, MaterialIdCatalog.OakWood, shape: 63, count: 1, sharedMat, "Kuru Dal");
                harvestNote = "Yere 2x Yarma Odun + 1x Kuru Dal Dustu";
            }
            else if (mat == MaterialIdCatalog.Stone || mat == MaterialIdCatalog.Cobblestone ||
                     mat == MaterialIdCatalog.Basalt || mat == MaterialIdCatalog.LooseRubble)
            {
                SpawnDroppedWorldItem(dropWorldPos, mat, shape: 63, count: 1, sharedMat, "Kaba Tas Parçasi");
                harvestNote = "Yere 1x Kaba Tas Parçasi Dustu (Moloz haric dogrudan blok yapilamaz!)";
            }
            else if (mat == MaterialIdCatalog.Clay ||
                     ((mat == MaterialIdCatalog.Dirt || mat == MaterialIdCatalog.Grass || mat == MaterialIdCatalog.Sand) &&
                      IsCellNearWater(wx, wy, wz, fluidChunks)))
            {
                SpawnDroppedWorldItem(dropWorldPos, MaterialIdCatalog.Clay, shape: 63, count: 1, sharedMat);
                harvestNote = "Su kiyisindan 1x Kil Topagi Dustu!";
            }
            else if (mat == MaterialIdCatalog.Sand)
            {
                SpawnDroppedWorldItem(dropWorldPos, MaterialIdCatalog.Sand, shape: 63, count: 1, sharedMat);
                harvestNote = "Yere 1x Kum Yigini Dustu";
            }
            else if (mat == MaterialIdCatalog.Dirt || mat == MaterialIdCatalog.Grass)
            {
                SpawnDroppedWorldItem(dropWorldPos, MaterialIdCatalog.Dirt, shape: 63, count: 1, sharedMat, "Gevsek Toprak");
                harvestNote = "Yere 1x Gevsek Toprak Yigini Dustu";
            }
            else if (MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(mat))
            {
                SpawnDroppedWorldItem(dropWorldPos, mat, shape: 63, count: 1, sharedMat, GetMaterialDisplayName(mat));
                harvestNote = $"Yere 1x {GetMaterialDisplayName(mat)} Dustu";
            }
            else
            {
                SpawnDroppedWorldItem(dropWorldPos, mat, brokenShape, count: 1, sharedMat);
                harvestNote = $"Yere 3B {GetMaterialDisplayName(mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat)} Item Dustu";
            }

            collapseBridge.EvaluateCollapseAroundSeed(worldChunks, dirty, new Vector3Int(wx, wy, wz), 0f, sharedMat, out _, out string msg);
            LastFeedbackText = !string.IsNullOrEmpty(msg) ? $"{msg} | {harvestNote}" : $"{GetMaterialDisplayName(mat)} Kirildi! ({harvestNote})";
        }

        private static void CarveSmoothSdfCraterNeighbors(
            int wx, int wy, int wz, int maxY,
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty)
        {
            ReadOnlySpan<int> dx = stackalloc int[6] { 1, -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> dy = stackalloc int[6] { 0, 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> dz = stackalloc int[6] { 0, 0, 0, 0, 1, -1 };

            for (int d = 0; d < 6; d++)
            {
                int nx = wx + dx[d], ny = wy + dy[d], nz = wz + dz[d];
                if (ny <= 1 || ny >= maxY - 1) continue;

                int ncx = FloorDiv16(nx), ncz = FloorDiv16(nz);
                int nlx = nx - ncx * 16, nlz = nz - ncz * 16;
                if (!worldChunks.TryGetValue((ncx, ncz), out uint[]? nChunk)) continue;

                int nIdx = (ny << 8) | (nlz << 4) | nlx;
                uint nRaw = nChunk[nIdx];
                byte nMat = VoxelBitUtility.GetMaterialId(nRaw);
                if (nMat == MaterialIdCatalog.Air || nMat == MaterialIdCatalog.Bedrock) continue;
                if (VoxelBitUtility.GetShapeId(nRaw) != 0) continue;

                if (dy[d] == 1 && !VoxelBitUtility.IsPhysicallySolid(nRaw))
                {
                    nChunk[nIdx] = 0u;
                }
                else
                {
                    byte curDens = VoxelBitUtility.GetDensityOrLiquid(nRaw);
                    int reduce = dy[d] == -1 ? 26 : 36;
                    int nextDens = curDens - reduce;
                    nChunk[nIdx] = nextDens < 28 ? 0u : VoxelBitUtility.WithDensityOrLiquid(nRaw, (byte)nextDens);
                }

                MarkChunkAndNeighborsDirty(ncx, ncz, nlx, nlz, dirty, worldChunks, ny, checkTreeFell: false);
            }
        }

        private string HarvestBrokenVoxel(byte mat, byte shape, int count = 1, string? customLabel = null)
        {
            int safeCount = Mathf.Max(1, count);
            if (mat == MaterialIdCatalog.LooseRubble)
            {
                LooseRubbleShardCount += 2 * safeCount;
                return $"+{2 * safeCount} Tas Moloz Parca";
            }
            if (MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(mat))
            {
                HarvestedOreCount += safeCount;
                if (mat == MaterialIdCatalog.CopperOre) HarvestedCopperCount += safeCount;
                else if (mat == MaterialIdCatalog.IronOre) HarvestedIronCount += safeCount;
                else if (mat == MaterialIdCatalog.GoldOre) HarvestedGoldCount += safeCount;
                else if (mat == MaterialIdCatalog.MithrilOre) HarvestedMithrilCount += safeCount;
                CrystalStorage.TryDepositMassQ24_8(mat, (uint)safeCount * CrystalMassStorageData.OneBlockQ24_8);
                string label = !string.IsNullOrEmpty(customLabel) ? customLabel! : GetMaterialDisplayName(mat);
                return $"+{safeCount} {label} (Cevher/Ganimet Kesesi: {HarvestedOreCount})";
            }
            byte depositMat = mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat;
            CrystalStorage.TryDepositMassQ24_8(depositMat, (uint)safeCount * CrystalMassStorageData.OneBlockQ24_8);
            string displayLabel = !string.IsNullOrEmpty(customLabel) ? customLabel! : GetMaterialDisplayName(depositMat);
            return $"+{safeCount} {displayLabel} Envantere Alindi";
        }

        public void SpawnDroppedItem(Vector3 worldPos, byte materialId, int count = 1, string? customLabel = null)
        {
            SpawnDroppedWorldItem(worldPos, materialId, shape: 1, count: count, _lastSharedVoxelMat, customLabel);
        }

        public int ActiveDroppedWorldItemCount => _droppedWorldItems.Count;

        public bool TryGetDroppedWorldItemLabel(int index, out string label, out int count)
        {
            if (index < 0 || index >= _droppedWorldItems.Count)
            {
                label = string.Empty;
                count = 0;
                return false;
            }

            DroppedWorldItem item = _droppedWorldItems[index];
            label = !string.IsNullOrEmpty(item.CustomLabel) ? item.CustomLabel! : GetMaterialDisplayName(item.MaterialId);
            count = item.Count;
            return true;
        }

        public void ClearAllDroppedWorldItems()
        {
            for (int i = 0; i < _droppedWorldItems.Count; i++)
            {
                if (_droppedWorldItems[i].VisualGo != null)
                {
                    UnityEngine.Object.Destroy(_droppedWorldItems[i].VisualGo);
                }
            }
            _droppedWorldItems.Clear();
        }

        public void SpawnDroppedWorldItem(Vector3 worldPos, byte mat, byte shape, int count, Material? sharedMat, string? customLabel = null)
        {
            if (mat == MaterialIdCatalog.Air) return;
            ResolveDroppedItemKindAndSubId(InventoryItemKind.Empty, mat, customLabel, out InventoryItemKind resolvedKind, out byte resolvedSubId);
            PhysicalItemShapeDna dna = PhysicalItemShapeDna.CreateFromWorldCoord(
                Mathf.RoundToInt(worldPos.x * 4f),
                Mathf.RoundToInt(worldPos.y * 4f),
                Mathf.RoundToInt(worldPos.z * 4f),
                ++_worldDropSeedCounter);
            SpawnPhysicalWorldItem(worldPos, resolvedKind, resolvedSubId, count, dna, sharedMat, customLabel, isNaturalRestingSpawn: false);
        }

        public void SpawnPhysicalWorldItem(
            Vector3 worldPos,
            InventoryItemKind kind,
            byte subId,
            int count,
            PhysicalItemShapeDna dna,
            Material? sharedMat,
            string? customLabel = null,
            bool isNaturalRestingSpawn = false)
        {
            if (kind == InventoryItemKind.Empty) return;
            if (sharedMat != null) _lastSharedVoxelMat = sharedMat;
            // 5N1K: MaxWorldDroppedItems = 256 (once 1.2m icindeki ayni kuru esyalari birlestir, yoksa >12m en eski esyayi sil)
            const int MaxWorldDroppedItems = 256;
            if (_droppedWorldItems.Count >= MaxWorldDroppedItems)
            {
                bool isWetIncoming = kind == InventoryItemKind.AdobeBrick && ((dna.Flags & PhysicalItemShapeDna.FlagUnfiredClay) != 0 || subId == 1);
                if (!isWetIncoming)
                {
                    for (int m = _droppedWorldItems.Count - 1; m >= 0; m--)
                    {
                        var ex = _droppedWorldItems[m];
                        if (ex.ExplicitKind == kind && ex.MaterialId == subId &&
                            (ex.ShapeDna.Flags & PhysicalItemShapeDna.FlagUnfiredClay) == 0 &&
                            (ex.Position - worldPos).sqrMagnitude <= 1.44f &&
                            ex.Count < 16)
                        {
                            ex.Count += Mathf.Max(1, count);
                            _droppedWorldItems[m] = ex;
                            return;
                        }
                    }
                }
                int removeIdx = 0;
                for (int r = 0; r < _droppedWorldItems.Count; r++)
                {
                    if ((_droppedWorldItems[r].Position - worldPos).sqrMagnitude > 144f)
                    {
                        removeIdx = r;
                        break;
                    }
                }
                if (_droppedWorldItems[removeIdx].VisualGo != null) UnityEngine.Object.Destroy(_droppedWorldItems[removeIdx].VisualGo);
                _droppedWorldItems.RemoveAt(removeIdx);
            }

            if (dna.ShapeSeed == 0u)
            {
                dna = PhysicalItemShapeDna.CreateFromWorldCoord(
                    Mathf.RoundToInt(worldPos.x * 4f),
                    Mathf.RoundToInt(worldPos.y * 4f),
                    Mathf.RoundToInt(worldPos.z * 4f),
                    ++_worldDropSeedCounter);
            }

            var tempSlot = new VisualInventorySlot { Kind = kind, SubId = subId, Count = Mathf.Max(1, count), Durability01 = 1f, ShapeDna = dna };
            ResolveDroppedWorldMeshArchetypeAndMaterial(
                kind,
                subId,
                in dna,
                out PhysicalItemArchetype archetype,
                out byte resolvedMeshSubMat);
            Mesh? catalogMesh = PhysicalItemMeshFactory.TryGetOrCreateItemKindGlbMesh(
                (int)kind, subId, in dna, out Vector3 glbNaturalScale);
            Mesh itemMesh;
            Vector3 worldScale;
            if (catalogMesh != null)
            {
                itemMesh = catalogMesh;
                ref readonly ItemVisualCatalogEntry catEntry = ref ItemVisualCatalogRegistry.GetEntryRef((int)kind);
                worldScale = archetype != PhysicalItemArchetype.None && archetype != PhysicalItemArchetype.ArchitecturalBlock
                    ? PhysicalItemMeshFactory.GetWorldGroundScale(archetype, glbNaturalScale)
                    : glbNaturalScale * (catEntry.IsValid ? catEntry.WorldScaleMultiplier : 1.65f);
            }
            else
            {
                itemMesh = PhysicalItemMeshFactory.GetOrCreateMesh(archetype, resolvedMeshSubMat, in dna, out Vector3 naturalScale);
                worldScale = PhysicalItemMeshFactory.GetWorldGroundScale(archetype, naturalScale);
            }

            string displayLabel = !string.IsNullOrEmpty(customLabel)
                ? customLabel!
                : Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in tempSlot);
            GameObject go = new GameObject($"WorldItem_{kind}_{_worldDropSeedCounter}");
            go.AddComponent<MeshFilter>().sharedMesh = itemMesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            if (_lastSharedVoxelMat != null) mr.sharedMaterial = _lastSharedVoxelMat;

            float yawDeg = (dna.EffectiveSeed % 360u);
            Quaternion baseYaw = Quaternion.Euler(0f, yawDeg, 0f);
            go.transform.position = worldPos;
            go.transform.rotation = baseYaw;
            go.transform.localScale = worldScale;

            Bounds localB = itemMesh != null ? itemMesh.bounds : new Bounds(Vector3.zero, new Vector3(0.2f, 0.1f, 0.2f));
            float bottomClearance = Mathf.Max(0.055f, (localB.extents.y - localB.center.y) * worldScale.y + 0.025f);

            float angle = ((dna.EffectiveSeed & 0xFFu) / 255f) * Mathf.PI * 2f;
            bool isHeavyMasonryDrop =
                kind == InventoryItemKind.FiredBrick ||
                kind == InventoryItemKind.AdobeBrick ||
                kind == InventoryItemKind.RoofTile ||
                kind == InventoryItemKind.AshlarBlock ||
                kind == InventoryItemKind.FreshConcreteBucket ||
                kind == InventoryItemKind.GrobetonLevelingBucket ||
                kind == InventoryItemKind.RomanPozzolanaConcreteBucket ||
                kind == InventoryItemKind.HydraulicResonanceConcreteBucket ||
                kind == InventoryItemKind.MortarBucket;
            float popHoriz = isHeavyMasonryDrop ? 0.42f : 0.85f;
            float popUp = isHeavyMasonryDrop ? 0.85f : 1.95f;
            Vector3 popVel = isNaturalRestingSpawn
                ? new Vector3(0f, -0.25f, 0f)
                : new Vector3(Mathf.Cos(angle) * popHoriz, popUp, Mathf.Sin(angle) * popHoriz);

            _droppedWorldItems.Add(new DroppedWorldItem
            {
                VisualGo = go,
                Position = worldPos,
                Velocity = popVel,
                ExplicitKind = kind,
                MaterialId = subId != 0 ? subId : PhysicalItemMeshFactory.ResolvePrimaryMaterialId(archetype, resolvedMeshSubMat),
                ShapeId = 63,
                Count = Mathf.Max(1, count),
                SpawnAge = isNaturalRestingSpawn ? 1.0f : 0f,
                CustomLabel = displayLabel,
                ShapeDna = dna,
                BaseYawRotation = baseYaw,
                BottomClearanceY = bottomClearance,
                IsSettled = false
            });
        }

        private static void ResolveDroppedWorldMeshArchetypeAndMaterial(
            InventoryItemKind kind,
            byte subId,
            in PhysicalItemShapeDna dna,
            out PhysicalItemArchetype archetype,
            out byte resolvedMeshSubMat)
        {
            switch (kind)
            {
                case InventoryItemKind.AdobeBrick:
                {
                    bool isWetGreen =
                        subId == 1 ||
                        subId == MaterialIdCatalog.Clay ||
                        subId == MaterialIdCatalog.CobMudBrick ||
                        (dna.Flags & PhysicalItemShapeDna.FlagUnfiredClay) != 0 ||
                        dna.StageByte >= 128;
                    archetype = isWetGreen
                        ? PhysicalItemMeshFactory.GreenBrickItem
                        : PhysicalItemMeshFactory.AdobeBrickItem;
                    resolvedMeshSubMat = isWetGreen
                        ? MaterialIdCatalog.Clay
                        : (subId != 0 ? subId : MaterialIdCatalog.AdobeBrickBlock);
                    return;
                }
                case InventoryItemKind.FiredBrick:
                    archetype = PhysicalItemMeshFactory.FiredBrickItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.FiredClayBrick;
                    return;
                case InventoryItemKind.RoofTile:
                    archetype = PhysicalItemMeshFactory.RoofTileItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.RoofClayTile;
                    return;
                case InventoryItemKind.AshlarBlock:
                    archetype = PhysicalItemMeshFactory.AshlarBlockItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.CutAshlarStone;
                    return;
                case InventoryItemKind.FreshConcreteBucket:
                    archetype = PhysicalItemMeshFactory.FreshConcreteBucketItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.WetPortlandConcrete;
                    return;
                case InventoryItemKind.GrobetonLevelingBucket:
                    archetype = PhysicalItemMeshFactory.GrobetonLevelingBucketItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.CrushedLimeAggregate;
                    return;
                case InventoryItemKind.RomanPozzolanaConcreteBucket:
                    archetype = PhysicalItemMeshFactory.RomanPozzolanaConcreteBucketItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.LimeMortarStoneWall;
                    return;
                case InventoryItemKind.HydraulicResonanceConcreteBucket:
                    archetype = PhysicalItemMeshFactory.HydraulicResonanceConcreteBucketItem;
                    resolvedMeshSubMat = (subId != 0 && subId != 1) ? subId : MaterialIdCatalog.CuredReinforcedConcrete;
                    return;
                case InventoryItemKind.MortarBucket:
                    archetype = PhysicalItemMeshFactory.MortarBucketItem;
                    resolvedMeshSubMat = subId;
                    return;
                default:
                    archetype = VisualInventorySlot.MapToPhysicalArchetype(kind, subId);
                    if (archetype == PhysicalItemArchetype.None)
                    {
                        ref readonly ItemVisualCatalogEntry catEntry = ref ItemVisualCatalogRegistry.GetEntryRef((int)kind);
                        PhysicalItemArchetype safeFallback = catEntry.IsValid
                            ? (PhysicalItemArchetype)catEntry.FallbackArchetypeId
                            : PhysicalItemArchetype.None;
                        // BOLUM F: Yalnizca VoxelBlock (6) duz blok olabilir; diger 21 None esya artik ItemVisualCatalogRegistry
                        // uzerinden gercek .glb/prosedurel arketipe gider, asla sessizce duz tas kupe dusmez!
                        if (kind == InventoryItemKind.VoxelBlock)
                        {
                            archetype = PhysicalItemArchetype.ArchitecturalBlock;
                            resolvedMeshSubMat = subId != 0 ? subId : MaterialIdCatalog.CutAshlarStone;
                        }
                        else if (safeFallback != PhysicalItemArchetype.None && safeFallback != PhysicalItemArchetype.ArchitecturalBlock)
                        {
                            archetype = safeFallback;
                            resolvedMeshSubMat = subId != 0 ? subId : catEntry.DefaultTargetMatId;
                        }
                        else
                        {
                            archetype = PhysicalItemArchetype.None;
                            resolvedMeshSubMat = subId;
                        }
                    }
                    else
                    {
                        resolvedMeshSubMat = subId;
                    }
                    return;
            }
        }

        private static void ResolveDroppedWorldItemLocalBounds(GameObject go, out Vector3 localCenter, out Vector3 localHalfExtents)
        {
            Transform tr = go.transform;
            Bounds localBounds = go.TryGetComponent<MeshFilter>(out MeshFilter? mf) && mf != null && mf.sharedMesh != null
                ? mf.sharedMesh.bounds
                : new Bounds(Vector3.zero, new Vector3(0.24f, 0.16f, 0.24f));

            Vector3 s = tr.lossyScale;
            float absSx = Mathf.Max(0.01f, Mathf.Abs(s.x));
            float absSy = Mathf.Max(0.01f, Mathf.Abs(s.y));
            float absSz = Mathf.Max(0.01f, Mathf.Abs(s.z));

            localCenter = localBounds.center;
            localHalfExtents = new Vector3(
                Mathf.Max(localBounds.extents.x + 0.012f / absSx, 0.065f / absSx),
                Mathf.Max(localBounds.extents.y + 0.012f / absSy, 0.055f / absSy),
                Mathf.Max(localBounds.extents.z + 0.012f / absSz, 0.065f / absSz));
        }

        public void SubmitDroppedWorldItemObbCandidates(SingleCrosshairRaycaster raycaster, float maxReach = 2.95f)
        {
            if (raycaster == null || _droppedWorldItems.Count == 0) return;

            Ray ray = raycaster.CurrentRay;
            float broadSq = (maxReach + 1.0f) * (maxReach + 1.0f);

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                GameObject? go = _droppedWorldItems[i].VisualGo;
                if (go == null) continue;
                if ((go.transform.position - ray.origin).sqrMagnitude > broadSq) continue;

                ResolveDroppedWorldItemLocalBounds(go, out Vector3 localCenter, out Vector3 localHalf);
                raycaster.SubmitTransformLocalAabbCandidate(
                    CrosshairTargetKind.DroppedWorldItem,
                    i,
                    -1,
                    go.transform,
                    localCenter,
                    localHalf,
                    maxReach);
            }
        }

        public int FindBestAimedDroppedWorldItemIndex(UnityEngine.Camera? cam, Vector3 playerPos, float maxReach = 2.95f)
        {
            // DEC-01: Sifir silindir/koni tahmini! Yalnizca merkezi '+' isini ile yerel-uzay 3B OBB slab kesisimi.
            if (_droppedWorldItems.Count == 0 || cam == null) return -1;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float broadSq = (maxReach + 1.0f) * (maxReach + 1.0f);
            int bestIdx = -1;
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxReach);

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                GameObject? go = _droppedWorldItems[i].VisualGo;
                if (go == null) continue;

                Transform tr = go.transform;
                if ((tr.position - ray.origin).sqrMagnitude > broadSq) continue;

                ResolveDroppedWorldItemLocalBounds(go, out Vector3 localCenter, out Vector3 localHalf);
                if (SingleCrosshairRaycaster.TryIntersectRayLocalAabb(
                    ray,
                    tr,
                    localCenter,
                    localHalf,
                    bestDist,
                    out float tEnter,
                    out _))
                {
                    bestDist = tEnter;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        public static bool IsKnappableStoneItem(InventoryItemKind kind, byte subId)
        {
            if (kind == InventoryItemKind.RoughStoneChunk) return true;
            if (kind == InventoryItemKind.VoxelBlock &&
                (subId == 0 ||
                 subId == MaterialIdCatalog.Stone ||
                 subId == MaterialIdCatalog.Cobblestone ||
                 subId == MaterialIdCatalog.Basalt))
            {
                return true;
            }
            return false;
        }

        public static bool IsKnappableStoneVoxelMaterial(byte matId)
        {
            return matId == MaterialIdCatalog.Stone ||
                   matId == MaterialIdCatalog.Cobblestone ||
                   matId == MaterialIdCatalog.Basalt;
        }

        public int FindAimedGroundRoughStoneIndex(UnityEngine.Camera? cam, Vector3 playerPos, float maxReach = 3.35f)
        {
            return TryFindAimedGroundStone(cam, playerPos, maxReach, out int idx, out _) ? idx : -1;
        }

        public bool TryFindAimedGroundStone(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            float maxReach,
            out int bestIdx,
            out float bestScore)
        {
            bestIdx = -1;
            bestScore = float.MaxValue;
            // DEC-01: Sifir silindir/koni tahmini (perpDist <= 0.85f kaldirildi)! Yalnizca merkezi '+' isini ile yerel-uzay 3B OBB slab kesisimi + okluzyon.
            if (_droppedWorldItems.Count == 0 || cam == null) return false;

            Ray ray = SingleCrosshairRaycaster.CreateCentralCrosshairRay(cam);
            float bestDist = SingleCrosshairRaycaster.ClampToCurrentOcclusion(maxReach);
            float broadSq = (maxReach + 1.0f) * (maxReach + 1.0f);

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                DroppedWorldItem item = _droppedWorldItems[i];
                GameObject? go = item.VisualGo;
                if (go == null) continue;
                ResolveDroppedItemKindAndSubId(item.ExplicitKind, item.MaterialId, item.CustomLabel, out InventoryItemKind kind, out byte subId);
                if (!IsKnappableStoneItem(kind, subId)) continue;

                Transform tr = go.transform;
                if ((tr.position - ray.origin).sqrMagnitude > broadSq) continue;

                ResolveDroppedWorldItemLocalBounds(go, out Vector3 localCenter, out Vector3 localHalf);
                if (SingleCrosshairRaycaster.TryIntersectRayLocalAabb(
                    ray,
                    tr,
                    localCenter,
                    localHalf,
                    bestDist,
                    out float tEnter,
                    out _))
                {
                    bestDist = tEnter;
                    bestScore = tEnter;
                    bestIdx = i;
                }
            }

            return bestIdx >= 0;
        }

        public bool TryConsumeOrChipKnappedStoneVoxel(
            Vector3Int cell,
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            HashSet<(int cx, int cz)>? dirtyChunks)
        {
            if (worldChunks == null) return false;
            int wx = cell.x, wy = Mathf.Clamp(cell.y, 1, 254), wz = cell.z;
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) return false;

            int idx = (wy << 8) | (lz << 4) | lx;
            uint raw = voxels[idx];
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (!IsKnappableStoneVoxelMaterial(mat)) return false;

            BlokKokenDurumu origin = VoxelBitUtility.GetOriginState(raw);
            int curDens = VoxelBitUtility.GetDensityOrLiquid(raw);
            int nextDens = origin == BlokKokenDurumu.OyuncuItemBlogu ? (curDens - 128) : (curDens - 64);
            if (nextDens <= 32)
            {
                voxels[idx] = 0u;
            }
            else
            {
                voxels[idx] = VoxelBitUtility.PackStandard(
                    mat,
                    (byte)nextDens,
                    VoxelBitUtility.GetShapeId(raw),
                    VoxelBitUtility.GetRotationState(raw),
                    origin,
                    VoxelBitUtility.GetDamageState(raw));
            }
            if (dirtyChunks != null)
            {
                MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirtyChunks, worldChunks, wy);
            }
            return true;
        }

        public bool TryGetDroppedWorldItemInfo(
            int index,
            out Vector3 worldPos,
            out Quaternion worldRot,
            out byte matId,
            out PhysicalItemShapeDna dna,
            out GameObject? visualGo)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count)
            {
                worldPos = Vector3.zero;
                worldRot = Quaternion.identity;
                matId = MaterialIdCatalog.Stone;
                dna = default;
                visualGo = null;
                return false;
            }

            DroppedWorldItem item = _droppedWorldItems[index];
            if (item.VisualGo == null)
            {
                worldPos = Vector3.zero;
                worldRot = Quaternion.identity;
                matId = MaterialIdCatalog.Stone;
                dna = default;
                visualGo = null;
                return false;
            }

            worldPos = item.VisualGo.transform.position;
            worldRot = item.VisualGo.transform.rotation;
            matId = item.MaterialId != 0 ? item.MaterialId : MaterialIdCatalog.Stone;
            dna = item.ShapeDna;
            visualGo = item.VisualGo;
            return true;
        }

        public void SetDroppedWorldItemVisibility(int index, bool visible)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            DroppedWorldItem item = _droppedWorldItems[index];
            if (item.VisualGo != null)
            {
                MeshRenderer? mr = item.VisualGo.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = visible;
            }
        }

        public void SavePartialKnappingOnDroppedStone(int index, PhysicalItemShapeDna updatedDna)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            DroppedWorldItem item = _droppedWorldItems[index];
            item.ShapeDna = updatedDna;
            if (item.VisualGo != null)
            {
                MeshRenderer? mr = item.VisualGo.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = true;
                if ((updatedDna.Flags & PhysicalItemShapeDna.FlagCustomKnapMask) != 0 &&
                    updatedDna.KnapMask64 != 0UL &&
                    updatedDna.KnapMask64 != ulong.MaxValue)
                {
                    MeshFilter? mf = item.VisualGo.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        byte stoneMat = item.MaterialId != 0 ? item.MaterialId : MaterialIdCatalog.Stone;
                        mf.sharedMesh = PhysicalItemMeshFactory.BuildInteractiveKnappingSlabMesh(
                            updatedDna.KnapMask64, 0UL, stoneMat, -1, -1, 0f);
                        item.VisualGo.transform.localScale = Vector3.one;
                    }
                }
            }
            _droppedWorldItems[index] = item;
        }

        public void ConsumeOneDroppedWorldItemAt(int index)
        {
            if ((uint)index >= (uint)_droppedWorldItems.Count) return;
            DroppedWorldItem item = _droppedWorldItems[index];
            if (item.Count > 1 && item.VisualGo != null)
            {
                item.Count -= 1;
                item.ShapeDna = PhysicalItemShapeDna.CreateFromWorldCoord(
                    Mathf.RoundToInt(item.Position.x * 4f),
                    Mathf.RoundToInt(item.Position.y * 4f),
                    Mathf.RoundToInt(item.Position.z * 4f),
                    ++_worldDropSeedCounter);
                ResolveDroppedWorldMeshArchetypeAndMaterial(
                    item.ExplicitKind,
                    item.MaterialId,
                    in item.ShapeDna,
                    out PhysicalItemArchetype archetype,
                    out byte resolvedMeshSubMat);
                Mesh freshMesh = PhysicalItemMeshFactory.GetOrCreateMesh(
                    archetype, resolvedMeshSubMat, in item.ShapeDna, out Vector3 natScale);
                MeshFilter? mf = item.VisualGo.GetComponent<MeshFilter>();
                if (mf != null) mf.sharedMesh = freshMesh;
                MeshRenderer? mr = item.VisualGo.GetComponent<MeshRenderer>();
                if (mr != null) mr.enabled = true;
                item.VisualGo.transform.localScale = PhysicalItemMeshFactory.GetWorldGroundScale(archetype, natScale);
                _droppedWorldItems[index] = item;
                return;
            }

            if (item.VisualGo != null)
            {
                UnityEngine.Object.Destroy(item.VisualGo);
            }
            _droppedWorldItems.RemoveAt(index);
        }

        public bool TryPickupAimedDroppedWorldItemInstant(
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null)
        {
            int idx = FindBestAimedDroppedWorldItemIndex(cam, playerPos, 2.95f);
            if (idx < 0) return false;

            DroppedWorldItem item = _droppedWorldItems[idx];
            int prevEmptySelected = holsterCtrl.InventoryUi.SelectedHotbarIndex;
            if (!TryCollectDroppedWorldItem(in item, holsterCtrl, out string note, cam))
            {
                LastFeedbackText = !string.IsNullOrEmpty(note)
                    ? note
                    : "ÇANTA DOLU: Yerdeki eşyayı almak için önce [I] çantada veya [Q] ile yer açın!";
                return true;
            }

            if (item.VisualGo != null) UnityEngine.Object.Destroy(item.VisualGo);
            _droppedWorldItems.RemoveAt(idx);

            if (holsterCtrl.IsAnyPhysicalCarryActive)
            {
                holsterCtrl.InventoryUi.SelectHotbarSlot(-1);
                holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
            }
            // Eğer oyuncu boş elle (Slot 0) yerden bir eşya aldıysa ve eşya hotbar'a girdiyse, anında elinde de görünsün!
            else if (prevEmptySelected < 0)
            {
                ResolveDroppedItemKindAndSubId(item.ExplicitKind, item.MaterialId, item.CustomLabel, out InventoryItemKind pickedKind, out byte pickedSub);
                for (int h = 0; h < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; h++)
                {
                    if (holsterCtrl.InventoryUi.HotbarSlots[h].Kind == pickedKind &&
                        holsterCtrl.InventoryUi.HotbarSlots[h].SubId == pickedSub &&
                        holsterCtrl.InventoryUi.HotbarSlots[h].Count > 0)
                    {
                        holsterCtrl.InventoryUi.SelectHotbarSlot(h);
                        holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
                        break;
                    }
                }
            }
            else
            {
                holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
            }

            LastFeedbackText = $"✋ YERDEN ALINDI [E]: {note}";
            return true;
        }

        public void StepHandSoilScooping(
            float dt,
            UnityEngine.Camera? cam,
            Vector3 playerPos,
            bool isCrouching,
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks,
            HashSet<(int cx, int cz)> dirtyChunks,
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge = null,
            bool hasInteractableTarget = false)
        {
            bool holdE = Stage1GameSettings.IsActionKey(Stage1GameSettings.KeyInteract);
            bool lookingSteeplyDown = cam != null && cam.transform.forward.y <= -0.68f;
            bool eligibleStance = isCrouching && lookingSteeplyDown;

            if (!holdE ||
                !eligibleStance ||
                hasInteractableTarget ||
                IsCrystalActive ||
                holsterCtrl.IsBackpackOpen ||
                holsterCtrl.ActiveHolsterSlot != 0 ||
                !HasAimHit ||
                AimHit.distance > 2.55f ||
                FindBestAimedDroppedWorldItemIndex(cam, playerPos, 2.85f) >= 0)
            {
                _handScoopTimer = 0f;
                HandScoopProgress01 = 0f;
                return;
            }

            Vector3Int cell = AimVoxelCoord;
            int wx = cell.x, wy = Mathf.Clamp(cell.y, 1, 253), wz = cell.z;
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null)
            {
                _handScoopTimer = 0f;
                HandScoopProgress01 = 0f;
                return;
            }

            int idx = (wy << 8) | (lz << 4) | lx;
            uint raw = voxels[idx];
            byte mat = VoxelBitUtility.GetMaterialId(raw);
            if (mat == MaterialIdCatalog.Air && wy > 1)
            {
                wy -= 1;
                cell = new Vector3Int(wx, wy, wz);
                idx = (wy << 8) | (lz << 4) | lx;
                raw = voxels[idx];
                mat = VoxelBitUtility.GetMaterialId(raw);
            }

            bool isScoopableEarth = mat == MaterialIdCatalog.Dirt ||
                                    mat == MaterialIdCatalog.Grass ||
                                    mat == MaterialIdCatalog.Sand ||
                                    mat == MaterialIdCatalog.Clay;
            if (!isScoopableEarth)
            {
                _handScoopTimer = 0f;
                HandScoopProgress01 = 0f;
                return;
            }

            if (_handScoopTargetCell != cell)
            {
                _handScoopTargetCell = cell;
                _handScoopTimer = 0f;
            }

            _handScoopTimer += dt;
            const float ScoopDurationSec = 0.60f;
            HandScoopProgress01 = Mathf.Clamp01(_handScoopTimer / ScoopDurationSec);
            if (_handScoopTimer < ScoopDurationSec)
            {
                if (_handScoopTimer >= 0.12f)
                {
                    LastFeedbackText = $"🤲 AVUÇLA KAZILIYOR (%{Mathf.RoundToInt(HandScoopProgress01 * 100f)}): {GetMaterialDisplayName(mat)} avuçlanıyor...";
                }
                return;
            }

            _handScoopTimer = 0f;
            HandScoopProgress01 = 0f;

            bool nearWater = IsCellNearWater(wx, wy, wz, fluidChunks);
            InventoryItemKind scoopedKind = (mat == MaterialIdCatalog.Clay || nearWater)
                ? InventoryItemKind.ClayLump
                : (mat == MaterialIdCatalog.Sand ? InventoryItemKind.SandPile : InventoryItemKind.LooseDirtClod);

            byte curDens = VoxelBitUtility.GetDensityOrLiquid(raw);
            int reduced = (int)curDens - 38;
            int actualRemovedDensity;
            if (reduced <= 26)
            {
                actualRemovedDensity = curDens;
                voxels[idx] = 0u;
            }
            else
            {
                actualRemovedDensity = 38;
                byte nextMat = mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat;
                voxels[idx] = VoxelBitUtility.PackStandard(
                    nextMat,
                    (byte)reduced,
                    VoxelBitUtility.GetShapeId(raw),
                    VoxelBitUtility.GetRotationState(raw),
                    VoxelBitUtility.GetOriginState(raw),
                    VoxelBitUtility.GetDamageState(raw));
            }
            MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirtyChunks, worldChunks, wy);

            _pendingMiningStaminaDrain += 2.0f;

            byte accMatKey = scoopedKind == InventoryItemKind.ClayLump
                ? MaterialIdCatalog.Clay
                : (mat == MaterialIdCatalog.Grass ? MaterialIdCatalog.Dirt : mat);
            uint gainedQ24_8 = actualRemovedDensity > 0
                ? (uint)Mathf.RoundToInt(256.0f * Mathf.Clamp(actualRemovedDensity, 0, 127) / 127.0f)
                : 0u;
            _playerHandScoopAccQ24_8[accMatKey] += gainedQ24_8;
            if (_playerHandScoopAccQ24_8[accMatKey] < CrystalMassStorageData.OneBlockQ24_8)
            {
                int pct = Mathf.RoundToInt(100f * _playerHandScoopAccQ24_8[accMatKey] / CrystalMassStorageData.OneBlockQ24_8);
                LastFeedbackText = $"🤲 AVUÇLANDI: +{gainedQ24_8}/{CrystalMassStorageData.OneBlockQ24_8} {GetMaterialDisplayName(accMatKey)} (Birikim: %{pct}, -2 EP)";
                return;
            }
            _playerHandScoopAccQ24_8[accMatKey] -= CrystalMassStorageData.OneBlockQ24_8;

            PhysicalItemShapeDna scoopDna = PhysicalItemShapeDna.CreateFromWorldCoord(wx, wy, wz, ++_worldDropSeedCounter);
            if (holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(scoopedKind, 0, 1, this, scoopDna))
            {
                if (holsterCtrl.InventoryUi.SelectedHotbarIndex >= 0)
                {
                    holsterCtrl.ApplySelectedInventoryHotbarSlot(this, combatBridge);
                }
                string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(
                    new VisualInventorySlot { Kind = scoopedKind, SubId = 0, Count = 1, ShapeDna = scoopDna });
                LastFeedbackText = $"🤲 AVUÇLA KAZILDI: +1 {itemName} (Zeminde hafif çukur açıldı, -2 EP)!";
            }
            else
            {
                SpawnPhysicalWorldItem(new Vector3(wx + 0.5f, wy + 1.05f, wz + 0.5f), scoopedKind, 0, 1, scoopDna, _lastSharedVoxelMat);
                LastFeedbackText = "🤲 AVUÇLA KAZILDI: Çanta dolu olduğu için kazılan toprak yere bırakıldı!";
            }
        }

        private static bool IsCellNearWater(int wx, int wy, int wz, Dictionary<(int cx, int cz), ushort[]>? fluidChunks)
        {
            if (fluidChunks == null) return false;
            for (int dy = -2; dy <= 2; dy++)
            {
                int cy = wy + dy;
                if ((uint)cy >= 255u) continue;
                for (int dz = -4; dz <= 4; dz++)
                {
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int nx = wx + dx, nz = wz + dz;
                        int fcx = FloorDiv16(nx), fcz = FloorDiv16(nz);
                        if (!fluidChunks.TryGetValue((fcx, fcz), out ushort[]? fl) || fl == null) continue;
                        int flx = nx - fcx * 16, flz = nz - fcz * 16;
                        FluidCell16 fc = new FluidCell16(fl[(cy << 8) | (flz << 4) | flx]);
                        if (fc.Type == FluidType.Water && fc.Mass >= 16) return true;
                    }
                }
            }
            return false;
        }

        public void StepDroppedWorldItems(
            float dt, Vector3 playerPos, Dictionary<(int cx, int cz), uint[]> worldChunks,
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            IWorldSupportSurfaceQuery? surfaceQueryOverride = null)
        {
            if (_droppedWorldItems.Count == 0) return;
            IWorldSupportSurfaceQuery? activeQuery = surfaceQueryOverride ?? WorldSurfaceQuery;

            _settledSupportCheckAccum += dt;
            int curStructGen = activeQuery is UniversalWorldSurfaceResolver resolver
                ? resolver.StructureDirtyGeneration
                : -1;
            bool structureChanged = curStructGen >= 0 && curStructGen != _lastCheckedStructureGen;
            bool shouldRecheckSettled = structureChanged || _settledSupportCheckAccum >= 0.45f;
            int settledBudget = structureChanged ? int.MaxValue : 16;
            int settledCheckedThisFrame = 0;
            if (shouldRecheckSettled)
            {
                _settledSupportCheckAccum = 0f;
                _lastCheckedStructureGen = curStructGen;
            }

            Vector3 magnetTarget = playerPos + new Vector3(0f, 0.92f, 0f);
            bool vacuumActive = IsCrystalActive && CurrentCrystalTier >= 1 && Input.GetMouseButton(0);
            VacuumSystem.CrystalTier = (byte)Mathf.Clamp(CurrentCrystalTier, 1, 5);
            float vacuumRadius = VacuumSystem.CurrentVacuumRadius;
            float vacuumPullSpeed = VacuumSystem.CurrentPullSpeed;

            for (int i = _droppedWorldItems.Count - 1; i >= 0; i--)
            {
                DroppedWorldItem item = _droppedWorldItems[i];
                if (item.VisualGo == null)
                {
                    _droppedWorldItems.RemoveAt(i);
                    continue;
                }

                item.SpawnAge += dt;
                float distToPlayer = Vector3.Distance(item.Position, magnetTarget);

                // Yalnızca aktif Madde Kristali Vakum Işını ([C] + Sol Tık <= T1..T5 vakum yarıçapı) eşyaları uzaktan çeker;
                // normal [E] tuşu ise baktığın eşyayı 0.0s gecikmesiz anında alır!
                bool canCrystalAbsorbItem = item.ExplicitKind == InventoryItemKind.Empty ||
                                            item.ExplicitKind == InventoryItemKind.RoughStoneChunk ||
                                            item.ExplicitKind == InventoryItemKind.LooseDirtClod ||
                                            item.ExplicitKind == InventoryItemKind.SandPile ||
                                            item.ExplicitKind == InventoryItemKind.ClayLump ||
                                            item.ExplicitKind == InventoryItemKind.VoxelBlock;
                bool isCreativeVac = holsterCtrl != null && holsterCtrl.IsCreativeMode;
                if (item.SpawnAge >= 0.20f &&
                    vacuumActive &&
                    canCrystalAbsorbItem &&
                    (isCreativeVac || MatterCrystalDecisionA3Policy.CanCrystalAbsorbDroppedItem(item.MaterialId, out _)) &&
                    distToPlayer <= vacuumRadius)
                {
                    item.IsSettled = false;
                    Vector3 toPlayer = (magnetTarget - item.Position).normalized;
                    item.Velocity = Vector3.Lerp(item.Velocity, toPlayer * vacuumPullSpeed, Mathf.Clamp01(dt * 14f));
                    item.Position += item.Velocity * dt;
                    item.VisualGo.transform.position = item.Position;

                    if (distToPlayer <= 0.90f)
                    {
                        if (TryCollectDroppedWorldItem(in item, holsterCtrl, out string note))
                        {
                            LastFeedbackText = $"KRİSTAL VAKUMU: {note}";
                            UnityEngine.Object.Destroy(item.VisualGo);
                            _droppedWorldItems.RemoveAt(i);
                            continue;
                        }
                        item.Velocity *= 0.2f;
                    }
                    _droppedWorldItems[i] = item;
                    continue;
                }

                float clearance = item.BottomClearanceY > 0.01f ? item.BottomClearanceY : 0.06f;
                const float itemRadius = 0.09f;

                if (item.IsSettled && shouldRecheckSettled && activeQuery != null && settledCheckedThisFrame < settledBudget)
                {
                    if (!structureChanged)
                    {
                        int nItems = _droppedWorldItems.Count;
                        int sliceStart = _settledCheckCursor % nItems;
                        int rel = (i - sliceStart + nItems) % nItems;
                        if (rel >= settledBudget) goto SkipSettledCheck;
                    }
                    settledCheckedThisFrame++;
                    float bottomY = item.Position.y - clearance;
                    bool hasSup = activeQuery.TrySampleHighestSupportBelow(
                        new SysVec3(item.Position.x, bottomY + 0.04f, item.Position.z),
                        bottomY + 0.25f,
                        itemRadius,
                        out WorldSurfaceHit supHit) && supHit.HasHit;
                    if (!hasSup || supHit.SurfaceY < bottomY - 0.08f)
                    {
                        item.IsSettled = false;
                        item.Velocity = new Vector3(0f, -0.15f, 0f);
                    }
                }
                SkipSettledCheck:

                if (item.IsSettled)
                {
                    item.Velocity = Vector3.zero;
                }
                else
                {
                    item.Velocity.y -= 9.81f * dt;
                    Vector3 curPos = item.Position;
                    Vector3 nextPos = curPos + item.Velocity * dt;
                    Vector3 surfNormal = Vector3.up;
                    bool hitFloor = false;
                    bool nearSupportSurface = false;

                    if (activeQuery != null)
                    {
                        float wallProbeOffsetY = Mathf.Max(0.025f, itemRadius - clearance + 0.025f);
                        float probeY = curPos.y + wallProbeOffsetY;
                        SysVec3 sPrev = new SysVec3(curPos.x, probeY, curPos.z);
                        SysVec3 sNext = new SysVec3(nextPos.x, probeY, nextPos.z);
                        SysVec3 sVel = new SysVec3(item.Velocity.x, 0f, item.Velocity.z);
                        if (activeQuery.TryResolveHorizontalItemCollision(sPrev, ref sNext, ref sVel, itemRadius) &&
                            Mathf.Abs(sNext.Y - probeY) < 0.0045f)
                        {
                            nextPos.x = sNext.X;
                            nextPos.z = sNext.Z;
                            item.Velocity.x = sVel.X;
                            item.Velocity.z = sVel.Z;
                        }

                        float searchCeilY = Mathf.Max(curPos.y, nextPos.y) - clearance + 0.35f;
                        if (activeQuery.TrySampleHighestSupportBelow(
                                new SysVec3(nextPos.x, curPos.y, nextPos.z),
                                searchCeilY,
                                itemRadius,
                                out WorldSurfaceHit hit) && hit.HasHit)
                        {
                            float floorY = hit.SurfaceY + clearance;
                            if (nextPos.y <= floorY)
                            {
                                nextPos.y = floorY;
                                surfNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                                hitFloor = true;
                            }
                            else if (nextPos.y - floorY <= 0.06f)
                            {
                                nearSupportSurface = true;
                            }
                        }
                    }
                    else if (VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormal(
                            nextPos.x, nextPos.z, nextPos.y + 0.35f, 2.25f, worldChunks, out float exactSurfY, out Vector3 exactNormal))
                    {
                        float floorY = exactSurfY + clearance;
                        if (nextPos.y <= floorY)
                        {
                            nextPos.y = floorY;
                            surfNormal = exactNormal;
                            hitFloor = true;
                        }
                        else if (nextPos.y - floorY <= 0.06f)
                        {
                            nearSupportSurface = true;
                        }
                    }
                    else if (TryReadNonAirVoxel(nextPos + new Vector3(0f, -0.18f, 0f), worldChunks, out Vector3Int groundVc, out _))
                    {
                        float floorY = groundVc.y + 1.0f + clearance;
                        if (nextPos.y <= floorY)
                        {
                            nextPos.y = floorY;
                            hitFloor = true;
                        }
                        else if (nextPos.y - floorY <= 0.06f)
                        {
                            nearSupportSurface = true;
                        }
                    }

                    if (hitFloor || nearSupportSurface)
                    {
                        float horizDamp = Mathf.Exp(-16f * dt);
                        item.Velocity.x *= horizDamp;
                        item.Velocity.z *= horizDamp;
                        if (item.Velocity.x * item.Velocity.x + item.Velocity.z * item.Velocity.z < 0.0064f)
                        {
                            item.Velocity.x = 0f;
                            item.Velocity.z = 0f;
                        }
                    }

                    if (hitFloor)
                    {
                        if (Mathf.Abs(item.Velocity.y) > 1.65f)
                        {
                            item.Velocity.y = -item.Velocity.y * 0.22f;
                            item.Velocity.x *= 0.65f;
                            item.Velocity.z *= 0.65f;
                            if (item.Velocity.x * item.Velocity.x + item.Velocity.z * item.Velocity.z < 0.0064f)
                            {
                                item.Velocity.x = 0f;
                                item.Velocity.z = 0f;
                            }
                        }
                        else
                        {
                            item.Velocity = Vector3.zero;
                            item.IsSettled = true;
                        }

                        Quaternion baseYaw = item.BaseYawRotation.w == 0f && item.BaseYawRotation.x == 0f
                            ? Quaternion.identity
                            : item.BaseYawRotation;
                        if (surfNormal.y >= 0.35f)
                        {
                            item.VisualGo.transform.rotation = Quaternion.FromToRotation(Vector3.up, surfNormal) * baseYaw;
                        }
                    }

                    item.Position = nextPos;
                    item.VisualGo.transform.position = item.Position;
                }

                _droppedWorldItems[i] = item;
            }
            if (shouldRecheckSettled && !structureChanged && _droppedWorldItems.Count > 0)
            {
                _settledCheckCursor = (_settledCheckCursor + 16) % _droppedWorldItems.Count;
            }
        }

        private static void ResolveDroppedItemKindAndSubId(
            InventoryItemKind explicitKind,
            byte materialId,
            string? customLabel,
            out InventoryItemKind kind,
            out byte subId)
        {
            if (explicitKind != InventoryItemKind.Empty)
            {
                kind = explicitKind;
                if (kind == InventoryItemKind.ResonanceCrystal)
                {
                    subId = (byte)Mathf.Clamp(materialId, 2, 5);
                    return;
                }
                if (kind == InventoryItemKind.AdobeBrick)
                {
                    subId = (materialId == 1 ||
                             materialId == MaterialIdCatalog.Clay ||
                             materialId == MaterialIdCatalog.CobMudBrick)
                        ? (byte)1
                        : (byte)0;
                    return;
                }
                if (kind == InventoryItemKind.MortarBucket)
                {
                    subId = materialId == 1 ? (byte)1 : (byte)0;
                    return;
                }
                if (kind == InventoryItemKind.ToolFluidBucket)
                {
                    subId = (materialId != 0 && materialId != MaterialIdCatalog.OakWood) ? materialId : (byte)0;
                    return;
                }
                if (kind == InventoryItemKind.LimestoneChunk)
                {
                    subId = materialId != 0 ? materialId : MaterialIdCatalog.Limestone;
                    return;
                }
                subId = (kind == InventoryItemKind.RoughStoneChunk ||
                         kind == InventoryItemKind.SplitFirewood ||
                         kind == InventoryItemKind.OreChunk ||
                         kind == InventoryItemKind.VoxelBlock ||
                         kind == InventoryItemKind.MetalIngot ||
                         kind == InventoryItemKind.RoastedOreChunk ||
                         kind == InventoryItemKind.CrushedOrePowder)
                    ? materialId
                    : (byte)0;
                return;
            }

            subId = materialId;
            if (string.Equals(customLabel, "Kuru Dal", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.Stick;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Çakmaktaşı", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(customLabel, "Cakmaktasi", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.FlintStone;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Bitki Lifi", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.PlantFiber;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Yaprak Öbeği", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.LeafPile;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Çakmaktaşı Balta Başı", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.KnappedAxeHead;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Taş Kazma Başı", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.KnappedPickaxeHead;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Çakmaktaşı Bıçak Ağzı", StringComparison.OrdinalIgnoreCase))
            {
                kind = InventoryItemKind.KnappedKnifeBlade;
                subId = 0;
            }
            else if (string.Equals(customLabel, "Yarma Odun", StringComparison.OrdinalIgnoreCase) ||
                     MaterialIdCatalog.IsNaturalTreeWoodMaterial(materialId))
            {
                kind = InventoryItemKind.SplitFirewood;
                subId = materialId;
            }
            else if (materialId == MaterialIdCatalog.Sand)
            {
                kind = InventoryItemKind.SandPile;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.Clay)
            {
                kind = InventoryItemKind.ClayLump;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.Dirt || materialId == MaterialIdCatalog.Grass)
            {
                kind = InventoryItemKind.LooseDirtClod;
                subId = 0;
            }
            else if (MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(materialId))
            {
                kind = InventoryItemKind.OreChunk;
                subId = materialId;
            }
            else if (materialId == MaterialIdCatalog.AdobeBrickBlock)
            {
                kind = InventoryItemKind.AdobeBrick;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.FiredClayBrick)
            {
                kind = InventoryItemKind.FiredBrick;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.RoofClayTile)
            {
                kind = InventoryItemKind.RoofTile;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.CutAshlarStone)
            {
                kind = InventoryItemKind.AshlarBlock;
                subId = 0;
            }
            else if (materialId == MaterialIdCatalog.Limestone)
            {
                kind = InventoryItemKind.LimestoneChunk;
                subId = MaterialIdCatalog.Limestone;
            }
            else
            {
                kind = InventoryItemKind.RoughStoneChunk;
                subId = materialId != 0 ? materialId : MaterialIdCatalog.Stone;
            }
        }

        private bool TryCollectDroppedWorldItem(
            in DroppedWorldItem item,
            Stage1HolsterAndBackpackController? holsterCtrl,
            out string feedbackNote,
            UnityEngine.Camera? playerCamera = null)
        {
            feedbackNote = string.Empty;
            if (IsCrystalActive && CurrentCrystalTier >= 1 &&
                MatterCrystalDecisionA3Policy.CanCrystalAbsorbDroppedItem(item.MaterialId, out _) &&
                (item.ExplicitKind == InventoryItemKind.Empty ||
                 item.ExplicitKind == InventoryItemKind.RoughStoneChunk ||
                 item.ExplicitKind == InventoryItemKind.LooseDirtClod ||
                 item.ExplicitKind == InventoryItemKind.SandPile ||
                 item.ExplicitKind == InventoryItemKind.ClayLump ||
                 item.ExplicitKind == InventoryItemKind.VoxelBlock))
            {
                if (holsterCtrl != null && holsterCtrl.IsCreativeMode)
                {
                    string label = !string.IsNullOrEmpty(item.CustomLabel) ? item.CustomLabel! : GetMaterialDisplayName(item.MaterialId);
                    feedbackNote = $"+{Mathf.Max(1, item.Count)} {label} (Yaratıcı Mod — Kristal deposu değiştirilmedi)";
                    return true;
                }
                feedbackNote = HarvestBrokenVoxel(item.MaterialId, item.ShapeId, item.Count, item.CustomLabel);
                holsterCtrl?.InventoryUi.SyncWithCrystalStorage(this);
                return true;
            }

            if (holsterCtrl != null)
            {
                ResolveDroppedItemKindAndSubId(item.ExplicitKind, item.MaterialId, item.CustomLabel, out InventoryItemKind kind, out byte subId);
                bool isPhysicalCarryOnly =
                    Stage1VisualHotbarAndInventoryUi.IsPhysicalOnlyCarryItem(kind, subId) ||
                    kind == InventoryItemKind.FiredBrick ||
                    kind == InventoryItemKind.AdobeBrick ||
                    kind == InventoryItemKind.RoofTile ||
                    kind == InventoryItemKind.RoughStoneChunk ||
                    kind == InventoryItemKind.LimestoneChunk ||
                    kind == InventoryItemKind.AshlarBlock ||
                    kind == InventoryItemKind.TimberPlank ||
                    kind == InventoryItemKind.FreshConcreteBucket ||
                    kind == InventoryItemKind.GrobetonLevelingBucket ||
                    kind == InventoryItemKind.RomanPozzolanaConcreteBucket ||
                    kind == InventoryItemKind.HydraulicResonanceConcreteBucket ||
                    kind == InventoryItemKind.MortarBucket ||
                    kind == InventoryItemKind.SteelHBeamColumn ||
                    kind == InventoryItemKind.SteelXBraceAndDeck;

                // DEC-02: Survival VE [F4] Creative dahil agir/fiziksel esyalar ASLA hotbar/canta stack'ine girmez;
                // her zaman dogrudan CarryCore fiziksel ellerine yonlendirilir!
                if (isPhysicalCarryOnly)
                {
                    bool isCreative = holsterCtrl.IsCreativeMode;
                    int pickCount = Math.Clamp(item.Count, 1, ushort.MaxValue);
                    float unitKg = InventoryWeightAndEncumbranceSystem.GetUnitMassKg((int)kind, subId);
                    if (unitKg <= 0.1f) unitKg = 3.2f;

                    bool isBucket =
                        kind == InventoryItemKind.FreshConcreteBucket ||
                        kind == InventoryItemKind.GrobetonLevelingBucket ||
                        kind == InventoryItemKind.RomanPozzolanaConcreteBucket ||
                        kind == InventoryItemKind.HydraulicResonanceConcreteBucket ||
                        kind == InventoryItemKind.MortarBucket ||
                        kind == InventoryItemKind.RammedEarthMixBucket ||
                        (kind == InventoryItemKind.ToolFluidBucket && subId != 0);

                    bool isWetAdobe =
                        kind == InventoryItemKind.AdobeBrick &&
                        (subId == 1 ||
                         item.MaterialId == 1 ||
                         item.MaterialId == MaterialIdCatalog.Clay ||
                         item.MaterialId == MaterialIdCatalog.CobMudBrick ||
                         (item.ShapeDna.Flags & PhysicalItemShapeDna.FlagUnfiredClay) != 0 ||
                         item.ShapeDna.StageByte >= 128);
                    byte effectiveSubId = isWetAdobe ? (byte)1 : subId;

                    bool picked = false;
                    if (isBucket)
                    {
                        int bucketGoal = Math.Clamp(pickCount, 1, PhysicalCarryState.MaxDualBuckets);
                        int addedBuckets = 0;
                        for (int b = 0; b < bucketGoal; b++)
                        {
                            if (holsterCtrl.CarryCore.TryPickupPhysicalFullBucket((ushort)kind, effectiveSubId, unitKg, emitLog: true))
                                addedBuckets++;
                            else
                                break;
                        }
                        picked = addedBuckets > 0;
                    }
                    else if (kind == InventoryItemKind.LogDebarked ||
                             kind == InventoryItemKind.TimberBeam ||
                             kind == InventoryItemKind.GroovedTimberPost)
                    {
                        byte logMat = effectiveSubId != 0
                            ? effectiveSubId
                            : (item.MaterialId != 0 ? item.MaterialId : MaterialIdCatalog.OakWood);
                        picked = holsterCtrl.CarryCore.TryPickupPhysicalRoundLog(
                            woodSpeciesId: 9,
                            materialId: logMat,
                            diameterM: 0.34f,
                            lengthM: 2.40f,
                            massKg: Mathf.Max(18.0f, unitKg),
                            moisture01: 0.25f,
                            hasTwoPersonHaulerHook: false,
                            isCreativeMode: isCreative,
                            emitLog: true);
                    }
                    else if (kind == InventoryItemKind.TimberPlank ||
                             kind == InventoryItemKind.TimberFormworkBoard)
                    {
                        byte plankMat = effectiveSubId != 0
                            ? effectiveSubId
                            : (item.MaterialId != 0 ? item.MaterialId : MaterialIdCatalog.WoodPlank);
                        int boardsToAdd = Math.Clamp(pickCount, 1, Stage1HolsterAndBackpackController.MaxShoulderPlankCount);
                        int addedBoards = 0;
                        for (int p = 0; p < boardsToAdd; p++)
                        {
                            if (holsterCtrl.CarryCore.TryPickupPhysicalTimberBoard(
                                    woodSpeciesId: 9,
                                    materialId: plankMat,
                                    widthM: 0.20f,
                                    thicknessM: 0.04f,
                                    lengthM: 2.40f,
                                    unitMassKg: Mathf.Max(6.0f, unitKg),
                                    moisture01: 0.18f,
                                    millingTier: 2,
                                    isCreativeMode: isCreative,
                                    emitLog: true))
                            {
                                addedBoards++;
                            }
                            else
                            {
                                break;
                            }
                        }
                        picked = addedBoards > 0;
                    }
                    else
                    {
                        CarryKind carryKind = kind == InventoryItemKind.RoofTile
                            ? CarryKind.RoofTileStack
                            : (isWetAdobe
                                ? CarryKind.GreenBrickStack
                                : (kind == InventoryItemKind.DoorKit
                                    ? CarryKind.CompositeDoor
                                    : (kind == InventoryItemKind.AshlarBlock ||
                                       kind == InventoryItemKind.SteelHBeamColumn ||
                                       kind == InventoryItemKind.SteelXBraceAndDeck
                                        ? CarryKind.AshlarBlock
                                        : CarryKind.BrickStack)));

                        picked = holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                            carryKind,
                            (ushort)kind,
                            (ushort)pickCount,
                            unitKg,
                            effectiveSubId,
                            moisture01: isWetAdobe
                                ? (item.ShapeDna.StageByte > 0 ? item.ShapeDna.StageByte / 255f : 0.22f)
                                : 0f,
                            compositeOrEntityId: 0u,
                            hasTwoPersonHaulerHook: false,
                            isCreativeMode: isCreative,
                            emitLog: true);
                    }

                    // [F4] Creative modda eller baska fiziksel yukle doluysa elleri temizce degistir (ASLA hotbar/cantaya atma!).
                    if (!picked && isCreative)
                    {
                        picked = holsterCtrl.TrySpawnCreativePhysicalCarryToHands(
                            kind,
                            effectiveSubId,
                            pickCount,
                            playerBodyRoot: null,
                            playerCamera: playerCamera,
                            sharedVoxelMat: _lastSharedVoxelMat);

                        if (!picked &&
                            (kind == InventoryItemKind.RoughStoneChunk || kind == InventoryItemKind.LimestoneChunk))
                        {
                            holsterCtrl.CarryCore.ClearAllShoulderCargo();
                            picked = holsterCtrl.CarryCore.TryPickupPhysicalBulkOrObject(
                                CarryKind.BrickStack,
                                (ushort)kind,
                                (ushort)pickCount,
                                unitKg,
                                effectiveSubId,
                                moisture01: 0f,
                                compositeOrEntityId: 0u,
                                hasTwoPersonHaulerHook: false,
                                isCreativeMode: true,
                                emitLog: true);
                        }
                    }

                    if (picked)
                    {
                        holsterCtrl.HolsterMachine.RequestSheatheToEmptyHands();
                        holsterCtrl.InventoryUi.SelectHotbarSlot(-1);
                        holsterCtrl.RecalculateTotalCarriedMassKg(0f);
                        var dispSlot = new VisualInventorySlot { Kind = kind, SubId = effectiveSubId, Count = item.Count, ShapeDna = item.ShapeDna };
                        string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in dispSlot);
                        feedbackNote = $"✋ İKİ ELLE TAŞINIYOR: {item.Count}× {itemName} ([E] Palete Diz | [G] Yere Bırak)";
                        return true;
                    }

                    feedbackNote = "⛔ İki elin dolu veya taşıma sınırı aşıldı! Önce [G] ile elindekini yere bırak veya palete diz.";
                    return false;
                }

                if (holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(kind, subId, item.Count, this, item.ShapeDna))
                {
                    var dispSlot = new VisualInventorySlot { Kind = kind, SubId = subId, Count = item.Count, ShapeDna = item.ShapeDna };
                    string itemName = Stage1VisualHotbarAndInventoryUi.GetSlotDisplayName(in dispSlot);
                    feedbackNote = $"+{item.Count} {itemName}";
                    return true;
                }
                return false;
            }

            feedbackNote = HarvestBrokenVoxel(item.MaterialId, item.ShapeId, item.Count, item.CustomLabel);
            return true;
        }

        private void ExecuteCrystalVacuumBrush(
            int maxY, Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty, Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks,
            Stage1HolsterAndBackpackController? holsterCtrl = null)
        {
            if (BoundRigidTimberBridge != null && HasAimHit &&
                BoundRigidTimberBridge.IsPointBlockedBySolidTimber(AimHit.point, 0.20f, AimHit.point.y - 0.50f))
            {
                MatterCrystalDecisionA3Policy.CanCrystalVacuumPiece(
                    Stratocraft.Physics.RigidTimber.RigidTimberPieceKind.Log, 0u, out string a3TimberReject);
                LastFeedbackText = a3TimberReject;
                return;
            }

            Vector3Int targetVc = AimVoxelCoord;
            if (!TryReadNonAirVoxel(new Vector3(targetVc.x + 0.5f, targetVc.y + 0.5f, targetVc.z + 0.5f), worldChunks, out _, out _) &&
                targetVc.y > 1 &&
                TryReadNonAirVoxel(new Vector3(targetVc.x + 0.5f, targetVc.y - 0.5f, targetVc.z + 0.5f), worldChunks, out Vector3Int belowVc, out _))
            {
                targetVc = belowVc;
            }

            Vector3 center = new Vector3(targetVc.x + 0.5f, targetVc.y + 0.5f, targetVc.z + 0.5f);
            float r = BrushRadiusMeters;
            int minWx = Mathf.FloorToInt(center.x - r - 0.5f), maxWx = Mathf.CeilToInt(center.x + r + 0.5f);
            int minWy = Mathf.Max(1, Mathf.FloorToInt(center.y - r - 0.5f)), maxWy = Mathf.Min(maxY - 2, Mathf.CeilToInt(center.y + r + 0.5f));
            int minWz = Mathf.FloorToInt(center.z - r - 0.5f), maxWz = Mathf.CeilToInt(center.z + r + 0.5f);
            bool isCreative = holsterCtrl != null && holsterCtrl.IsCreativeMode;
            bool forceBreak = isCreative || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool hitImmuneOre = false, hitCraftedBlock = false, hitHigherTierBlock = false;
            byte neededTier = 0;
            byte lastVacuumedMat = MaterialIdCatalog.Air;
            bool hadZeroSelectedBefore = !isCreative && GetMaterialCountInCrystal(SelectedMaterialId) <= 0;
            uint vacuumedQ24_8 = 0u;
            _vacuumFluidRegionsScratch.Clear();

            for (int wy = minWy; wy <= maxWy; wy++)
            for (int wz = minWz; wz <= maxWz; wz++)
            for (int wx = minWx; wx <= maxWx; wx++)
            {
                float dist = Vector3.Distance(new Vector3(wx + 0.5f, wy + 0.5f, wz + 0.5f), center);
                if (dist > r) continue;
                int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
                if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) continue;
                int idx = (wy << 8) | (lz << 4) | lx;
                uint curRaw = voxels[idx];
                byte curMat = VoxelBitUtility.GetMaterialId(curRaw);
                if (curMat == MaterialIdCatalog.Air) continue;
                if (curMat == MaterialIdCatalog.Bedrock && (!isCreative || wy <= 1)) continue;

                // Oyuncu eliyle [V] voksel dolgu olarak konulan toprak/kil/kum/cakil
                // Yaratici Mod (F4) acikken bile [C] Madde Kristali ile vakumlanamaz!
                if (VoxelBitUtility.GetOriginState(curRaw) == BlokKokenDurumu.OyuncuItemBlogu)
                {
                    hitCraftedBlock = true;
                    continue;
                }

                if (!isCreative)
                {
                    if (MaterialIdCatalog.IsCraftedItemBlockMaterial(curMat))
                    {
                        hitCraftedBlock = true;
                        continue;
                    }
                    if (MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(curMat)) { hitImmuneOre = true; continue; }
                    if (!CanCrystalVacuumMaterial(curMat, out byte reqTier))
                    {
                        if (reqTier > CurrentCrystalTier) { hitHigherTierBlock = true; neededTier = reqTier; }
                        continue;
                    }
                }

                byte depositMat = curMat;
                lastVacuumedMat = depositMat;
                byte dmg4 = VoxelBitUtility.GetDamageState(curRaw);
                byte curShape = VoxelBitUtility.GetShapeId(curRaw);
                if (isCreative || curShape != 0 || forceBreak || r <= 1.25f || (wx == targetVc.x && wy == targetVc.y && wz == targetVc.z))
                {
                    voxels[idx] = 0u;
                    if (curShape == 0)
                    {
                        CarveSmoothSdfCraterNeighbors(wx, wy, wz, maxY, worldChunks, dirty);
                    }
                    if (!isCreative)
                    {
                        CrystalStorage.TryDepositMassQ24_8(depositMat, CrystalMassStorageData.OneBlockQ24_8, dmg4);
                    }
                    vacuumedQ24_8 += CrystalMassStorageData.OneBlockQ24_8;
                }
                else
                {
                    byte curDens = VoxelBitUtility.GetDensityOrLiquid(curRaw);
                    int delta = Mathf.Max(14, Mathf.RoundToInt((96f / GetMaterialHardness(curMat)) * (1f - dist / Mathf.Max(0.4f, r))));
                    byte nextDens = (curDens - delta) < 28 ? (byte)0 : (byte)(curDens - delta);
                    uint gained = CrystalMassStorage.MassQ24_8FromDensity7((byte)(curDens - nextDens));
                    if (!isCreative)
                    {
                        CrystalStorage.TryDepositMassQ24_8(depositMat, gained, dmg4);
                    }
                    vacuumedQ24_8 += gained;
                    voxels[idx] = nextDens == 0 ? 0u : VoxelBitUtility.WithDensityOrLiquid(curRaw, nextDens);
                }
                MarkChunkAndNeighborsDirty(
                    cx, cz, lx, lz, dirty, worldChunks, wy,
                    checkTreeFell: Stage1StructuralCollapseBridge.IsTreeTrunkMaterial(curMat));
                RecordTouchedVacuumFluidRegion(cx, cz, lx, wy, lz);
            }

            if (vacuumedQ24_8 > 0u)
            {
                OnTerrainVoxelModified?.Invoke(targetVc.x, targetVc.y, targetVc.z);
            }

            if (vacuumedQ24_8 > 0u)
            {
                FlushVacuumFluidWakes(maxY, fluidChunks, dirtyFluidChunks);
                if (hadZeroSelectedBefore && lastVacuumedMat != MaterialIdCatalog.Air)
                {
                    SelectMaterial(lastVacuumedMat);
                }
                collapseBridge.EvaluateCollapseAroundSeed(worldChunks, dirty, targetVc, extraCantileverLoadKg: 0f, sharedMat, out _, out string msg);
                LastFeedbackText = !string.IsNullOrEmpty(msg)
                    ? msg
                    : isCreative
                        ? $"💎 Yaratıcı Mod Vakum: {vacuumedQ24_8 / 256f:0.00} {GetMaterialDisplayName(lastVacuumedMat)} temizlendi (Kristal deposu değişmedi)"
                        : $"💎 Kristale Vakumlandı: +{vacuumedQ24_8 / 256f:0.00} {GetMaterialDisplayName(lastVacuumedMat)} ({BrushAreaLabel} | Kristal Deposu: {CrystalStorage.CurrentTotalBlocks} Blok)";
            }
            else if (hitHigherTierBlock)
                LastFeedbackText = $"ERR_CRYSTAL_TIER_TOO_LOW: Bu kaya icin Kristal Kademe T{neededTier} gerekli (Ors yaninda [E] ile yukseltebilirsiniz)!";
            else if (hitImmuneOre)
                LastFeedbackText = "ERR_ORE_RESONANCE_IMMUNE: Cevherler (30..46) [2] Demir Kazma ile kirilmalidir!";
            else if (hitCraftedBlock)
                LastFeedbackText = "⛔ MADDE KRİSTALİ BAĞIŞIKLIĞI (Karar A3): Tuğla, harçlı taş, kertikli kütük vb. işlenmiş bloklar ve Ekol 1..4 yapıları [C] Kristal ile vakumlanamaz! Gerçek kazma/balta veya kuşatma aracı kullanın.";
        }

        private void ExecuteFlintStoneKnappingStrike(
            Stage1HolsterAndBackpackController holsterCtrl,
            Stage1DirectionalCombatBridge? combatBridge,
            Material? sharedMat)
        {
            byte mat = AimMaterialId;
            bool isWood = MaterialIdCatalog.IsNaturalTreeWoodMaterial(mat) || mat == MaterialIdCatalog.WoodPlank;
            float hardness = GetMaterialHardness(mat);
            bool isHardAnvilRock = !isWood && mat != MaterialIdCatalog.Air && hardness >= 2.0f;
            if (!isHardAnvilRock)
            {
                LastFeedbackText =
                    $"⚠️ TAŞ YONTMA: Çakmaktaşını yontmak için sert bir kayaya (Ham Taş / Kayaç) bakıp [Sağ Tık] vurun! ([R]: {PrimitiveSurvivalCraftingCatalog.GetKnappingPatternDisplayName(CurrentKnappingPattern)})";
                return;
            }

            if (_lastKnappedRockCoord != AimVoxelCoord)
            {
                _lastKnappedRockCoord = AimVoxelCoord;
                _knappingStrikeProgress = 0;
            }

            _knappingStrikeProgress++;
            _pendingMiningStaminaDrain += 2.5f;
            combatBridge?.TriggerHitStop(0.035f);

            string patternName = PrimitiveSurvivalCraftingCatalog.GetKnappingPatternDisplayName(CurrentKnappingPattern);
            if (_knappingStrikeProgress < PrimitiveSurvivalCraftingCatalog.RequiredKnappingStrikes)
            {
                LastFeedbackText =
                    $"✨ ÇAKMAKTAŞI YONTULUYOR ({_knappingStrikeProgress}/{PrimitiveSurvivalCraftingCatalog.RequiredKnappingStrikes}): {patternName} şekilleniyor... (Tekrar [Sağ Tık] vurun | [R] Kalıp)";
                return;
            }

            _knappingStrikeProgress = 0;
            if (!holsterCtrl.InventoryUi.TryConsumeActiveHotbarSlot(1))
            {
                return;
            }

            InventoryItemKind headKind = CurrentKnappingPattern switch
            {
                StoneKnappingPattern.PickaxeHead => InventoryItemKind.KnappedPickaxeHead,
                StoneKnappingPattern.KnifeBlade => InventoryItemKind.KnappedKnifeBlade,
                _ => InventoryItemKind.KnappedAxeHead
            };

            if (!holsterCtrl.InventoryUi.TryAddHarvestedWorldItem(headKind, 0, 1, out _))
            {
                SpawnDroppedWorldItem(AimHit.point + Vector3.up * 0.25f, MaterialIdCatalog.Stone, 63, 1, sharedMat, patternName);
            }

            if (holsterCtrl.InventoryUi.GetActiveHotbarSlot().IsEmpty)
            {
                holsterCtrl.ApplySelectedInventoryHotbarSlot(this);
            }

            LastFeedbackText =
                $"🪨 TAŞ YONTMA TAMAMLANDI (3/3): +1 {patternName}! Şimdi [I] Kumaş Çantayı açıp sağdaki 3B Birleştirme Alanında Kuru Dal + Bitki Lifi ile bağlayın!";
        }

        private void ExecuteCrystalOrRubblePlacement(
            int maxY, Vector3 playerPos, float capsuleH, Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty, Stage1StructuralCollapseBridge collapseBridge, Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks,
            int activeHolsterSlot = 4, Stage1HolsterAndBackpackController? holsterCtrl = null)
        {
            if (IsCrystalActive && SelectedShapeId == 0)
            {
                ExecuteNaturalTerrainScatterPlacement(
                    maxY, playerPos, capsuleH, worldChunks, dirty, collapseBridge, sharedMat,
                    fluidChunks, dirtyFluidChunks, holsterCtrl);
                return;
            }

            int wx = PlacementVoxelCoord.x, wy = Mathf.Clamp(PlacementVoxelCoord.y, 1, maxY - 2), wz = PlacementVoxelCoord.z;
            if (!Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(wx, wy, wz, playerPos, capsuleH))
            {
                // İlk aday hücre oyuncu kapsülüne değiyorsa hemen bir üst veya hedef yönündeki komşu hücreyi dene
                if (wy + 1 < maxY - 2 &&
                    !TryReadNonAirVoxel(new Vector3(wx + 0.5f, wy + 1.5f, wz + 0.5f), worldChunks, out _, out _) &&
                    Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(wx, wy + 1, wz, playerPos, capsuleH))
                {
                    wy += 1;
                }
                else
                {
                    LastFeedbackText = "ANTI-GOMULME KORUMASI: Oyuncu kapsulu icine blok konulamaz!";
                    return;
                }
            }
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz), lx = wx - cx * 16, lz = wz - cz * 16;
            if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels)) return;

            bool placingFromHandSlot = !IsCrystalActive && activeHolsterSlot >= 4;
            InventoryItemKind placingItemKind = InventoryItemKind.Empty;
            if (placingFromHandSlot && holsterCtrl != null)
            {
                VisualInventorySlot activeUiSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                PhysicalItemArchetype slotPhysArch = activeUiSlot.MapToPhysicalArchetype();
                if (slotPhysArch != PhysicalItemArchetype.None &&
                    slotPhysArch != PhysicalItemArchetype.ArchitecturalBlock &&
                    activeUiSlot.Kind != InventoryItemKind.MetalIngot)
                {
                    LastFeedbackText = "DOĞAL EŞYA KÜP OLARAK KONULAMAZ: Doğal taş/dal/toprak küp blok yapılamaz! (Mimari küp inşa için [C] Madde Kristali kullanın).";
                    return;
                }
                placingItemKind = activeUiSlot.Kind;
                byte slotMat = ResolveSlotBuildableMaterialId(in activeUiSlot);
                if (slotMat != MaterialIdCatalog.Air)
                {
                    SelectMaterial(slotMat);
                }
                else
                {
                    LastFeedbackText = "ELINIZDEKI ESYA BLOK DEGILDIR: Yalnizca islenmis bloklar veya kulceler insa edilebilir!";
                    return;
                }
            }
            else if (IsCrystalActive && !(holsterCtrl != null && holsterCtrl.IsCreativeMode) && GetMaterialCountInCrystal(SelectedMaterialId) <= 0)
            {
                // Seçili malzemeden kalmadıysa kristalde stoğu olan ilk malzemeye otomatik geç
                for (int i = 0; i < BuildableMaterials.Length; i++)
                {
                    byte cand = BuildableMaterials[i];
                    if (GetMaterialCountInCrystal(cand) > 0)
                    {
                        SelectMaterial(cand);
                        break;
                    }
                }
            }

            byte mat = SelectedMaterialId;
            if (IsCrystalActive && !placingFromHandSlot &&
                !MatterCrystalDecisionA3Policy.CanCrystalShapeOrPlaceMaterial(mat, out string a3PlaceReject))
            {
                LastFeedbackText = a3PlaceReject;
                return;
            }
            byte preservedDmg = 0;
            byte placeShape = (placingFromHandSlot && SelectedShapeId == 0) ? (byte)1 : SelectedShapeId;

            InventoryItemKind consumedFromHandKind = InventoryItemKind.Empty;
            if (mat == MaterialIdCatalog.LooseRubble)
            {
                bool isCreativeRubble = holsterCtrl != null && holsterCtrl.IsCreativeMode;
                if (!isCreativeRubble &&
                    LooseRubbleShardCount <= 0 &&
                    !CrystalStorage.TryWithdrawNaturalBlock(mat, out preservedDmg) &&
                    !(placingFromHandSlot && TryConsumeOneFromActiveHotbarSlot(holsterCtrl, out consumedFromHandKind)))
                { LastFeedbackText = "Stokta Tas Moloz yok!"; return; }
                if (!isCreativeRubble && LooseRubbleShardCount > 0) { LooseRubbleShardCount--; preservedDmg = 6; }
                voxels[(wy << 8) | (lz << 4) | lx] = VoxelBitUtility.PackChiseled(
                    MaterialIdCatalog.LooseRubble, (byte)(64 + ((wx * 17 + wy * 31 + wz * 13) & 0x7F)), BlokKokenDurumu.OyuncuItemBlogu, preservedDmg);
            }
            else
            {
                bool isCreative = holsterCtrl != null && holsterCtrl.IsCreativeMode;
                byte placedDensity = VoxelBitUtility.FullDensity;
                uint requiredMassQ24_8 = placedDensity >= 127
                    ? CrystalMassStorageData.OneBlockQ24_8
                    : (uint)Mathf.RoundToInt(256.0f * Mathf.Clamp(placedDensity, 0, 127) / 127.0f);
                bool consumedFromStorage = isCreative || CrystalStorage.TryWithdrawMassQ24_8(mat, requiredMassQ24_8, out preservedDmg);
                if (!consumedFromStorage && !(placingFromHandSlot && TryConsumeOneFromActiveHotbarSlot(holsterCtrl, out consumedFromHandKind)))
                { LastFeedbackText = $"Depoda {GetMaterialDisplayName(mat)} kalmadı! (Tam blok için 1.00 blok / {requiredMassQ24_8} Q24.8 gerekir | [Tekerlek/Shift+B] ile başka malzeme seçin | [B] Tarif & Malzeme Kitabı)"; return; }

                if (consumedFromHandKind == InventoryItemKind.RoughStoneChunk || consumedFromHandKind == InventoryItemKind.LooseDirtClod)
                {
                    placeShape = 63;
                }

                bool isNatural = placeShape == 0;
                // Karar A3: [C] Kristal ile yerlestirilen tum ham dogal kutleler DogalKutle olarak kalir (diger oyuncular Kristal ile kolayca vakumlayabilir!)
                BlokKokenDurumu origin = placingFromHandSlot
                    ? BlokKokenDurumu.OyuncuItemBlogu
                    : BlokKokenDurumu.DogalKutle;
                if (placeShape == VoxelBitUtility.ChiseledMicroVoxelShapeId)
                {
                    bool isRawShard = consumedFromHandKind == InventoryItemKind.RoughStoneChunk ||
                                      consumedFromHandKind == InventoryItemKind.LooseDirtClod;
                    ushort microSlot = isRawShard
                        ? (ushort)(64 + ((wx * 17 + wy * 31 + wz * 13) & 0x7F))
                        : (ushort)(_selectedRotation24 & 0x1F);
                    voxels[(wy << 8) | (lz << 4) | lx] = VoxelBitUtility.PackChiseled(mat, microSlot, origin, preservedDmg);
                }
                else
                {
                    voxels[(wy << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                        mat, placedDensity, placeShape, placeShape == 0 ? (byte)0 : _selectedRotation24, origin, preservedDmg);
                }
                if (isNatural)
                {
                    ReinforceSmoothSdfPlacementNeighbors(wx, wy, wz, maxY, mat, worldChunks, dirty);
                }
            }

            if (holsterCtrl != null)
            {
                holsterCtrl.InventoryUi.SyncWithCrystalStorage(this);
                if (placingFromHandSlot && holsterCtrl.InventoryUi.GetActiveHotbarSlot().IsEmpty)
                {
                    holsterCtrl.ApplySelectedInventoryHotbarSlot(this);
                }
            }

            if (fluidChunks != null && fluidChunks.TryGetValue((cx, cz), out ushort[]? fluids) && fluids != null)
            {
                int sliceLen = 16 * maxY * 16;
                FluidPorosityUtility.DisplaceExcessFluidOnSolidEdit(voxels.AsSpan(0, sliceLen), fluids.AsSpan(0, sliceLen), 16, maxY, 16, lx, wy, lz);
                FluidSimulationSystem.WakeFluidNeighborhood(fluids.AsSpan(0, sliceLen), 16, maxY, 16, lx, wy, lz, radius: 2);
                dirtyFluidChunks?.Add((cx, cz));
            }
            MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy, checkTreeFell: false);
            collapseBridge.EvaluateCollapseAroundSeed(worldChunks, dirty, new Vector3Int(wx, wy, wz), 0f, sharedMat, out _, out string msg);
            if (WaveADeepDiagnosticProbe.Enabled)
            {
                RecordArchShapeProbeEvent("Place", wx, wy, wz, placeShape, placeShape == 0 ? (byte)0 : _selectedRotation24, mat, placeShape, placeShape);
            }
            LastFeedbackText = !string.IsNullOrEmpty(msg)
                ? msg
                : $"{GetMaterialDisplayName(mat)} ({GetShapeDisplayName(placeShape)} | Yon:{_selectedRotation24} | Hasar:{preservedDmg}/15) Konuldu! (Stres: {CurrentGhostPreviewColor})";
        }

        private void RecordArchShapeProbeEvent(
            string actionTag, int wx, int wy, int wz, byte shapeId, byte rotState, byte matId, byte ghostShapeId, byte placedShapeId)
        {
            if (!WaveADeepDiagnosticProbe.Enabled) return;
            string uiName = GetShapeDisplayName(shapeId);
            string catName = HybridSurfaceNetsAndShapeMesher.GetCanonicalCatalogShapeName(shapeId);
            bool labelOk = shapeId switch
            {
                0 or 1 or 63 => true,
                2 => uiName.IndexOf("Sutun", StringComparison.OrdinalIgnoreCase) >= 0,
                3 => uiName.IndexOf("Rampa", StringComparison.OrdinalIgnoreCase) >= 0,
                4 => uiName.IndexOf("Kemer", StringComparison.OrdinalIgnoreCase) >= 0,
                5 => uiName.IndexOf("Kilit", StringComparison.OrdinalIgnoreCase) >= 0,
                6 => uiName.IndexOf("Siper", StringComparison.OrdinalIgnoreCase) >= 0 || uiName.IndexOf("Mazgal", StringComparison.OrdinalIgnoreCase) >= 0,
                7 => uiName.IndexOf("Kristal", StringComparison.OrdinalIgnoreCase) >= 0,
                _ => uiName.IndexOf("Sekil #", StringComparison.OrdinalIgnoreCase) < 0
            };

            HybridSurfaceNetsAndShapeMesher.AuditArchitecturalShapeForProbe(
                matId, shapeId, rotState, extendFoundationSkirt: false, occludedFaceMask: 0,
                out int triCnt, out int invCnt, out int openEdges, out int degenCnt, out byte gapMask, out bool skirtLeak);

            WaveADeepDiagnosticProbe.RecordArchShape(new WaveAArchShapeRecord
            {
                FrameIndex = Time.frameCount,
                TimeSec = Time.time,
                ActionTag = actionTag,
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
                ShapeId = shapeId,
                RotState = rotState,
                MaterialId = matId,
                UiDisplayName = uiName,
                CatalogCanonicalName = catName,
                LabelMatchesCatalog = labelOk,
                OwnFullFaceMask = ArchitecturalShapeCatalog.GetFullFaceMask(shapeId, rotState),
                NeighborOccludedMask = 0,
                ExtendFoundationSkirt = false,
                EmittedTriCount = triCnt,
                InvertedNormalCount = invCnt,
                OpenBoundaryEdgeCount = openEdges,
                DegenerateTriCount = degenCnt,
                ClaimedFullFaceGapMask = gapMask,
                SkirtOutOfBoundsLeak = skirtLeak,
                GhostShapeId = ghostShapeId,
                PlacedShapeId = placedShapeId
            });
        }

        private void ExecuteNaturalTerrainScatterPlacement(
            int maxY,
            Vector3 playerPos,
            float capsuleH,
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty,
            Stage1StructuralCollapseBridge collapseBridge,
            Material? sharedMat,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks,
            HashSet<(int cx, int cz)>? dirtyFluidChunks,
            Stage1HolsterAndBackpackController? holsterCtrl)
        {
            bool isCreative = holsterCtrl != null && holsterCtrl.IsCreativeMode;
            if (!isCreative && CurrentCrystalTier <= 0)
            {
                LastFeedbackText = "⚠️ UYUYAN MADDE KRİSTALİ (T0): Önce 3x Rezonans Kuvarsı ile [C] tuşuna basarak kristali uyandırın!";
                return;
            }

            if (!isCreative && GetMaterialCountInCrystal(SelectedMaterialId) <= 0)
            {
                for (int i = 0; i < BuildableMaterials.Length; i++)
                {
                    byte cand = BuildableMaterials[i];
                    if (GetMaterialCountInCrystal(cand) > 0)
                    {
                        SelectMaterial(cand);
                        break;
                    }
                }
            }

            byte mat = SelectedMaterialId;
            if (!MatterCrystalDecisionA3Policy.CanCrystalShapeOrPlaceMaterial(mat, out string a3ScatterReject))
            {
                LastFeedbackText = a3ScatterReject;
                return;
            }
            if (!isCreative && CrystalStorage.GetMassQ24_8(mat) < 32u)
            {
                LastFeedbackText = $"Depoda doğal arazi saçılımı için yeterli {GetMaterialDisplayName(mat)} kütlesi yok! ([Sol Tık] ile vakumlayın)";
                return;
            }

            Vector3 center = HasAimHit
                ? AimHit.point + AimHit.normal * 0.18f
                : new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y + 0.35f, PlacementVoxelCoord.z + 0.5f);

            float rXZ = MatterCrystalVacuumSystem.GetNaturalScatterRadiusXZForTier(Mathf.Max(1, CurrentCrystalTier));
            float rY = MatterCrystalVacuumSystem.GetNaturalScatterRadiusYForTier(Mathf.Max(1, CurrentCrystalTier));

            int minWx = Mathf.FloorToInt(center.x - rXZ - 1f);
            int maxWx = Mathf.CeilToInt(center.x + rXZ + 1f);
            int minWy = Mathf.Max(1, Mathf.FloorToInt(center.y - rY - 1f));
            int maxWy = Mathf.Min(maxY - 2, Mathf.CeilToInt(center.y + rY + 1f));
            int minWz = Mathf.FloorToInt(center.z - rXZ - 1f);
            int maxWz = Mathf.CeilToInt(center.z + rXZ + 1f);

            uint spentMassQ24_8 = 0u;
            int modifiedCells = 0;
            bool blockedByPlayerCapsule = false;

            for (int wy = minWy; wy <= maxWy; wy++)
            for (int wz = minWz; wz <= maxWz; wz++)
            for (int wx = minWx; wx <= maxWx; wx++)
            {
                byte targetDens = MatterCrystalVacuumSystem.ComputeNaturalScatterTargetDensity(
                    wx, wy, wz, center.x, center.y, center.z, rXZ, rY);
                if (targetDens < StratocraftConstants.SdfIsoLevel) continue;

                if (!Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(wx, wy, wz, playerPos.x, playerPos.y, playerPos.z, capsuleH))
                {
                    blockedByPlayerCapsule = true;
                    continue;
                }

                int cx = FloorDiv16(wx), cz = FloorDiv16(wz);
                int lx = wx - cx * 16, lz = wz - cz * 16;
                if (!worldChunks.TryGetValue((cx, cz), out uint[]? voxels) || voxels == null) continue;

                int idx = (wy << 8) | (lz << 4) | lx;
                uint curRaw = voxels[idx];
                byte curMat = VoxelBitUtility.GetMaterialId(curRaw);
                if (curMat == MaterialIdCatalog.Bedrock) continue;

                byte curShape = VoxelBitUtility.GetShapeId(curRaw);
                if (curMat != MaterialIdCatalog.Air && curShape != 0) continue;

                byte curDens = curMat == MaterialIdCatalog.Air ? (byte)0 : VoxelBitUtility.GetDensityOrLiquid(curRaw);
                byte smoothedDens = MatterCrystalVacuumSystem.ComputeNaturalScatterSmoothedDensity(curDens, targetDens);
                if (curDens >= smoothedDens)
                {
                    // Eger mevcut acik yuzey kabugu farkli bir malzemeyse (orn. alttaki Ham Tas / Cimen),
                    // SurfaceNets 2x2x2 dual koselerinin eski tas rengini sizdirmamasi icin yuzey malzemesini secili mat ile kapla!
                    if (curMat != MaterialIdCatalog.Air &&
                        curMat != mat &&
                        targetDens >= 78 &&
                        IsCellExposedToNonSolidNeighbor(wx, wy, wz, maxY, worldChunks))
                    {
                        byte coatDmg = 0;
                        if (!isCreative && !CrystalStorage.TryWithdrawMassQ24_8(mat, 32u, out coatDmg))
                        {
                            goto ScatterDone;
                        }
                        voxels[idx] = VoxelBitUtility.PackStandard(
                            mat, curDens, 0, 0, BlokKokenDurumu.DogalKutle, coatDmg);
                        spentMassQ24_8 += 32u;
                        modifiedCells++;
                        MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy, checkTreeFell: false);
                    }
                    continue;
                }

                uint oldMass = CrystalMassStorage.MassQ24_8FromDensity7(curDens);
                uint newMass = CrystalMassStorage.MassQ24_8FromDensity7(smoothedDens);
                if (newMass <= oldMass) continue;
                uint neededQ24_8 = newMass - oldMass;

                byte preservedDmg = 0;
                if (!isCreative && !CrystalStorage.TryWithdrawMassQ24_8(mat, neededQ24_8, out preservedDmg))
                {
                    goto ScatterDone;
                }

                // KRITIK DUZELTME: Eski curMat (Ham Tas) degil, daima oyuncunun sectigi mat yazilir!
                voxels[idx] = VoxelBitUtility.PackStandard(
                    mat, smoothedDens, 0, 0, BlokKokenDurumu.DogalKutle, preservedDmg);

                spentMassQ24_8 += neededQ24_8;
                modifiedCells++;

                if (fluidChunks != null && fluidChunks.TryGetValue((cx, cz), out ushort[]? fluids) && fluids != null)
                {
                    int sliceLen = 16 * maxY * 16;
                    FluidPorosityUtility.DisplaceExcessFluidOnSolidEdit(voxels.AsSpan(0, sliceLen), fluids.AsSpan(0, sliceLen), 16, maxY, 16, lx, wy, lz);
                    FluidSimulationSystem.WakeFluidNeighborhood(fluids.AsSpan(0, sliceLen), 16, maxY, 16, lx, wy, lz, radius: 2);
                    dirtyFluidChunks?.Add((cx, cz));
                }
                MarkChunkAndNeighborsDirty(cx, cz, lx, lz, dirty, worldChunks, wy, checkTreeFell: false);
            }

        ScatterDone:
            if (modifiedCells > 0)
            {
                holsterCtrl?.InventoryUi.SyncWithCrystalStorage(this);
                Vector3Int scatterSeed = new Vector3Int(
                    Mathf.FloorToInt(center.x),
                    Mathf.Clamp(Mathf.FloorToInt(center.y), 1, maxY - 2),
                    Mathf.FloorToInt(center.z));
                collapseBridge.EvaluateCollapseAroundSeed(worldChunks, dirty, scatterSeed, 0f, sharedMat, out _, out _);
                LastFeedbackText =
                    $"🌿 DOĞAL ARAZİ SAÇILIM FIRÇASI (Kademe T{Mathf.Max(1, CurrentCrystalTier)} | R={rXZ:0.1}m): {GetMaterialDisplayName(mat)} (-{spentMassQ24_8 / 256f:0.00} Blok | {modifiedCells} Hücre Yumuşatıldı | Kalan: {CrystalStorage.CurrentTotalBlocks}) | [V] Mimariye Geç | [Shift+B] Malzeme | [B] Tarif & Malzeme Kitabı";
            }
            else if (blockedByPlayerCapsule)
            {
                LastFeedbackText = "ANTI-GÖMÜLME KORUMASI: Kendi durduğunuz kapsül alanına arazi dolgusu yapılamaz, biraz uzağa nişan alın!";
            }
        }

        private static byte ResolveSlotBuildableMaterialId(in VisualInventorySlot slot)
        {
            if (slot.IsEmpty) return MaterialIdCatalog.Air;
            if (slot.Kind == InventoryItemKind.VoxelBlock)
            {
                return slot.SubId;
            }
            if (slot.Kind == InventoryItemKind.MetalIngot)
            {
                return slot.SubId switch
                {
                    1 => MaterialIdCatalog.CopperOre,
                    2 => MaterialIdCatalog.IronOre,
                    3 => MaterialIdCatalog.MithrilOre,
                    _ => slot.SubId > 3 ? slot.SubId : MaterialIdCatalog.IronOre
                };
            }
            return MaterialIdCatalog.Air;
        }

        private static bool TryConsumeOneFromActiveHotbarSlot(Stage1HolsterAndBackpackController? holsterCtrl, out InventoryItemKind consumedKind)
        {
            consumedKind = InventoryItemKind.Empty;
            if (holsterCtrl == null) return false;
            if (holsterCtrl.IsCreativeMode)
            {
                var slot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                consumedKind = slot.Kind;
                return true;
            }
            return holsterCtrl.InventoryUi.TryConsumeSelectedBuildableVoxel(out _, out consumedKind);
        }

        private static void ReinforceSmoothSdfPlacementNeighbors(
            int wx, int wy, int wz, int maxY, byte mat,
            Dictionary<(int cx, int cz), uint[]> worldChunks,
            HashSet<(int cx, int cz)> dirty)
        {
            ReadOnlySpan<int> dx = stackalloc int[5] { 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> dy = stackalloc int[5] { -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> dz = stackalloc int[5] { 0, 0, 0, 1, -1 };

            for (int d = 0; d < 5; d++)
            {
                int nx = wx + dx[d], ny = wy + dy[d], nz = wz + dz[d];
                if (ny <= 1 || ny >= maxY - 1) continue;
                int ncx = FloorDiv16(nx), ncz = FloorDiv16(nz);
                int nlx = nx - ncx * 16, nlz = nz - ncz * 16;
                if (!worldChunks.TryGetValue((ncx, ncz), out uint[]? nChunk)) continue;

                int nIdx = (ny << 8) | (nlz << 4) | nlx;
                uint nRaw = nChunk[nIdx];
                byte nMat = VoxelBitUtility.GetMaterialId(nRaw);
                if (dy[d] == -1)
                {
                    if (nMat != MaterialIdCatalog.Air && VoxelBitUtility.GetShapeId(nRaw) == 0)
                    {
                        nChunk[nIdx] = VoxelBitUtility.WithDensityOrLiquid(nRaw, VoxelBitUtility.FullDensity);
                        MarkChunkAndNeighborsDirty(ncx, ncz, nlx, nlz, dirty, worldChunks, ny);
                    }
                }
                else if (nMat == MaterialIdCatalog.Air)
                {
                    nChunk[nIdx] = VoxelBitUtility.PackStandard(mat, 48, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                    MarkChunkAndNeighborsDirty(ncx, ncz, nlx, nlz, dirty, worldChunks, ny);
                }
                else if (VoxelBitUtility.GetShapeId(nRaw) == 0)
                {
                    byte curDens = VoxelBitUtility.GetDensityOrLiquid(nRaw);
                    if (curDens < 96)
                    {
                        nChunk[nIdx] = VoxelBitUtility.PackStandard(
                            mat,
                            (byte)Mathf.Min(127, curDens + 32),
                            0,
                            0,
                            BlokKokenDurumu.DogalKutle,
                            VoxelBitUtility.GetDamageState(nRaw));
                        MarkChunkAndNeighborsDirty(ncx, ncz, nlx, nlz, dirty, worldChunks, ny);
                    }
                }
            }
        }

        private static bool IsCellExposedToNonSolidNeighbor(
            int wx, int wy, int wz, int maxY, Dictionary<(int cx, int cz), uint[]> worldChunks)
        {
            ReadOnlySpan<int> dx = stackalloc int[6] { 0, 0, 1, -1, 0, 0 };
            ReadOnlySpan<int> dy = stackalloc int[6] { 1, -1, 0, 0, 0, 0 };
            ReadOnlySpan<int> dz = stackalloc int[6] { 0, 0, 0, 0, 1, -1 };
            for (int d = 0; d < 6; d++)
            {
                int ny = wy + dy[d];
                if (ny <= 0 || ny >= maxY) return true;
                int nx = wx + dx[d], nz = wz + dz[d];
                int ncx = FloorDiv16(nx), ncz = FloorDiv16(nz);
                if (!worldChunks.TryGetValue((ncx, ncz), out uint[]? nVox) || nVox == null) continue;
                uint nRaw = nVox[(ny << 8) | ((nz - ncz * 16) << 4) | (nx - ncx * 16)];
                if (!VoxelBitUtility.IsPhysicallySolid(nRaw)) return true;
            }
            return false;
        }

        private static void WakeChunkFluidsOnEdit(
            int cx, int cz, int lx, int wy, int lz, int maxY,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks, HashSet<(int cx, int cz)>? dirtyFluidChunks)
        {
            if (fluidChunks == null || !fluidChunks.TryGetValue((cx, cz), out ushort[]? fluids) || fluids == null) return;
            int vol = 16 * maxY * 16;
            FluidSimulationSystem.WakeFluidNeighborhood(fluids.AsSpan(0, vol), 16, maxY, 16, lx, wy, lz, radius: 2);
            dirtyFluidChunks?.Add((cx, cz));

            // Chunk sinirindan <= 2 blok mesafedeki kazilarda komsu chunk'in durgun (IsSettled=1) gol/deniz hucrelerini de
            // uyandir ki sinir komsusu su havaya karsi donmus dik duvar gibi asili kalmasin!
            if (lx <= 2 && fluidChunks.TryGetValue((cx - 1, cz), out ushort[]? wFl) && wFl != null)
            {
                FluidSimulationSystem.WakeFluidNeighborhood(wFl.AsSpan(0, vol), 16, maxY, 16, 15, wy, lz, radius: 2);
                dirtyFluidChunks?.Add((cx - 1, cz));
            }
            if (lx >= 13 && fluidChunks.TryGetValue((cx + 1, cz), out ushort[]? eFl) && eFl != null)
            {
                FluidSimulationSystem.WakeFluidNeighborhood(eFl.AsSpan(0, vol), 16, maxY, 16, 0, wy, lz, radius: 2);
                dirtyFluidChunks?.Add((cx + 1, cz));
            }
            if (lz <= 2 && fluidChunks.TryGetValue((cx, cz - 1), out ushort[]? sFl) && sFl != null)
            {
                FluidSimulationSystem.WakeFluidNeighborhood(sFl.AsSpan(0, vol), 16, maxY, 16, lx, wy, 15, radius: 2);
                dirtyFluidChunks?.Add((cx, cz - 1));
            }
            if (lz >= 13 && fluidChunks.TryGetValue((cx, cz + 1), out ushort[]? nFl) && nFl != null)
            {
                FluidSimulationSystem.WakeFluidNeighborhood(nFl.AsSpan(0, vol), 16, maxY, 16, lx, wy, 0, radius: 2);
                dirtyFluidChunks?.Add((cx, cz + 1));
            }

            Stage1InteractivePlayController.WakeFluidChunkAndNeighborsStatic(cx, cz);
        }

        private void UpdateVacuumBeamVisual(bool active, Transform? wristTr, Material? sharedMat)
        {
            if (!active || wristTr == null) { if (_vacuumBeamGo != null) _vacuumBeamGo.SetActive(false); return; }
            if (_vacuumBeamGo == null)
            {
                _vacuumBeamGo = new GameObject("MatterCrystal_HelicalVacuumStream");
                _vacuumBeamMf = _vacuumBeamGo.AddComponent<MeshFilter>();
                var mr = _vacuumBeamGo.AddComponent<MeshRenderer>();
                if (sharedMat != null) mr.sharedMaterial = sharedMat;
                _beamTris.Clear();
                HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), MaterialIdCatalog.AstralOre, 7, 0, 0, _beamTris);
                _vacuumBeamMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_beamTris, "Mesh_HelicalVacuumBeam", _vacuumBeamMf.sharedMesh);
            }
            _vacuumBeamGo.SetActive(true);
            Vector3 start = AimHit.point, end = wristTr.position;
            Vector3 delta = end - start;
            float dist = Mathf.Max(0.15f, delta.magnitude);
            _vacuumBeamGo.transform.position = (start + end) * 0.5f + Vector3.up * (Mathf.Sin(Time.time * 18f) * 0.04f);
            _vacuumBeamGo.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up) * Quaternion.Euler(90f, Time.time * 360f, 0f);
            _vacuumBeamGo.transform.localScale = new Vector3(0.08f, dist * 0.5f, 0.08f);
        }

        private readonly RaycastHit[] _aimRaycastBuffer = new RaycastHit[16];

        private void UpdateTargetAimProbe(UnityEngine.Camera? cam, Dictionary<(int cx, int cz), uint[]> chunks)
        {
            HasAimHit = false;
            _hasExactMeshSurfaceHit = false;
            if (cam == null || chunks == null || chunks.Count == 0) return;

            int maxY = StratocraftFloatingIslandWorldGen.MaxEditableVoxelY - 1;
            Vector3 camPos = cam.transform.position;
            Vector3 fwd = cam.transform.forward.sqrMagnitude > 0.0001f ? cam.transform.forward.normalized : Vector3.forward;

            int hitCount = UnityEngine.Physics.RaycastNonAlloc(
                camPos, fwd, _aimRaycastBuffer, 24f, UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            RaycastHit hit = default;
            float bestDist = float.MaxValue;
            bool foundVoxelMeshHit = false;
            RaycastHit fallbackAnyHit = default;
            float fallbackAnyDist = float.MaxValue;
            bool foundAnyHit = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _aimRaycastBuffer[i].collider;
                if (col == null) continue;
                string goName = col.gameObject.name;
                if (goName.StartsWith("Dropped", StringComparison.Ordinal) ||
                    goName.StartsWith("PlacementGhost", StringComparison.Ordinal) ||
                    goName.StartsWith("MatterCrystal_", StringComparison.Ordinal) ||
                    goName.StartsWith("WorldLoose", StringComparison.Ordinal) ||
                    goName.StartsWith("MindThought", StringComparison.Ordinal) ||
                    goName.StartsWith("Campfire_", StringComparison.Ordinal) ||
                    goName.StartsWith("PhysicalCampfire", StringComparison.Ordinal))
                {
                    continue;
                }

                bool isVoxelChunk = goName.StartsWith("VoxelChunk_", StringComparison.Ordinal) ||
                                    (col.transform.parent != null && col.transform.parent.name.StartsWith("VoxelChunk_", StringComparison.Ordinal));
                if (isVoxelChunk)
                {
                    if (_aimRaycastBuffer[i].distance < bestDist)
                    {
                        bestDist = _aimRaycastBuffer[i].distance;
                        hit = _aimRaycastBuffer[i];
                        foundVoxelMeshHit = true;
                    }
                }
                else if (!goName.Contains("Player", StringComparison.OrdinalIgnoreCase) && _aimRaycastBuffer[i].distance < fallbackAnyDist)
                {
                    fallbackAnyDist = _aimRaycastBuffer[i].distance;
                    fallbackAnyHit = _aimRaycastBuffer[i];
                    foundAnyHit = true;
                }
            }

            if (!foundVoxelMeshHit && foundAnyHit)
            {
                hit = fallbackAnyHit;
                foundVoxelMeshHit = true;
            }
            if (foundVoxelMeshHit)
            {
                _hasExactMeshSurfaceHit = true;
                _exactMeshSurfacePoint = hit.point;
                _exactMeshSurfaceNormal = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : Vector3.up;
            }

            // 1) ÖNCE doğrudan 3B Voksel DDA (Amanatides & Woo) ile gerçek voksel dizisini (_worldChunks) tara:
            // Bu sayede MeshCollider gecikmesi veya krater kenarı yüzey hataları blok koymayı/kırmayı ASLA engelleyemez!
            if (TryVoxelDdaRaycast(
                    camPos, fwd, 24f, maxY, chunks,
                    out Vector3Int ddaHitVc, out uint ddaRaw, out Vector3Int ddaPrevEmptyVc,
                    out Vector3 ddaHitWorldPos, out Vector3 ddaNormal, out float ddaDist))
            {
                Vector3 exactHitPoint = (foundVoxelMeshHit && Mathf.Abs(hit.distance - ddaDist) <= 0.95f)
                    ? hit.point
                    : ddaHitWorldPos;
                Vector3 exactNormal = (foundVoxelMeshHit && Mathf.Abs(hit.distance - ddaDist) <= 0.95f && hit.normal.sqrMagnitude > 0.001f)
                    ? hit.normal.normalized
                    : ddaNormal;

                RaycastHit resolvedHit = foundVoxelMeshHit ? hit : default;
                resolvedHit.point = exactHitPoint;
                resolvedHit.normal = exactNormal;
                resolvedHit.distance = ddaDist;
                AimHit = resolvedHit;
                HasAimHit = true;

                Vector3 subProbe = exactHitPoint - exactNormal * 0.03f;
                AimSubVoxelX = Mathf.Clamp(Mathf.FloorToInt((subProbe.x - Mathf.Floor(subProbe.x)) * 4f), 0, 3);
                AimSubVoxelY = Mathf.Clamp(Mathf.FloorToInt((subProbe.y - Mathf.Floor(subProbe.y)) * 4f), 0, 3);
                AimSubVoxelZ = Mathf.Clamp(Mathf.FloorToInt((subProbe.z - Mathf.Floor(subProbe.z)) * 4f), 0, 3);

                AimVoxelCoord = ddaHitVc;
                AimMaterialId = VoxelBitUtility.GetMaterialId(ddaRaw);
                AimDensity = VoxelBitUtility.GetDensityOrLiquid(ddaRaw);
                AimDamageState = VoxelBitUtility.GetDamageState(ddaRaw);
                PlacementVoxelCoord = ddaPrevEmptyVc;
                return;
            }

            if (foundVoxelMeshHit)
            {
                HasAimHit = true;
                AimHit = hit;
                Vector3 n = hit.normal.sqrMagnitude > 0.001f ? hit.normal.normalized : Vector3.up;

                Vector3 subProbe = hit.point - n * 0.03f;
                AimSubVoxelX = Mathf.Clamp(Mathf.FloorToInt((subProbe.x - Mathf.Floor(subProbe.x)) * 4f), 0, 3);
                AimSubVoxelY = Mathf.Clamp(Mathf.FloorToInt((subProbe.y - Mathf.Floor(subProbe.y)) * 4f), 0, 3);
                AimSubVoxelZ = Mathf.Clamp(Mathf.FloorToInt((subProbe.z - Mathf.Floor(subProbe.z)) * 4f), 0, 3);

                Vector3Int normalStep = Mathf.Abs(n.y) >= 0.45f
                    ? new Vector3Int(0, n.y >= 0f ? 1 : -1, 0)
                    : (Mathf.Abs(n.x) >= Mathf.Abs(n.z)
                        ? new Vector3Int(n.x >= 0f ? 1 : -1, 0, 0)
                        : new Vector3Int(0, 0, n.z >= 0f ? 1 : -1));

                for (int i = 0; i < RayMarchOffsets.Length; i++)
                {
                    Vector3 pInward = hit.point - n * RayMarchOffsets[i];
                    if (!TryReadNonAirVoxel(pInward, chunks, out Vector3Int vc, out uint raw))
                    {
                        Vector3 pForward = hit.point + fwd * RayMarchOffsets[i];
                        if (!TryReadNonAirVoxel(pForward, chunks, out vc, out raw))
                        {
                            if (i <= 2)
                            {
                                Vector3 pBelow = hit.point + fwd * (RayMarchOffsets[i] * 0.5f) + Vector3.down * (0.18f + i * 0.16f);
                                if (!TryReadNonAirVoxel(pBelow, chunks, out vc, out raw)) continue;
                            }
                            else
                            {
                                continue;
                            }
                        }
                    }

                    AimVoxelCoord = vc;
                    AimMaterialId = VoxelBitUtility.GetMaterialId(raw);
                    AimDensity = VoxelBitUtility.GetDensityOrLiquid(raw);
                    AimDamageState = VoxelBitUtility.GetDamageState(raw);
                    PlacementVoxelCoord = ResolveEmptyPlacementNeighbor(vc, normalStep, maxY, chunks);
                    return;
                }
            }

            if (foundVoxelMeshHit)
            {
                AimVoxelCoord = new Vector3Int(
                    Mathf.FloorToInt(hit.point.x),
                    Mathf.Clamp(Mathf.FloorToInt(hit.point.y - 0.35f), 1, maxY - 1),
                    Mathf.FloorToInt(hit.point.z));
                PlacementVoxelCoord = new Vector3Int(
                    AimVoxelCoord.x,
                    Mathf.Clamp(AimVoxelCoord.y + 1, 1, maxY - 1),
                    AimVoxelCoord.z);
            }
        }

        private static Vector3Int ResolveEmptyPlacementNeighbor(
            Vector3Int solidVc,
            Vector3Int normalStep,
            int maxY,
            Dictionary<(int cx, int cz), uint[]> chunks)
        {
            int safeMaxY = Mathf.Max(1, maxY - 1);
            Vector3Int step = normalStep.sqrMagnitude > 0 ? normalStep : Vector3Int.up;

            Vector3Int cand1 = new Vector3Int(
                solidVc.x + step.x,
                Mathf.Clamp(solidVc.y + step.y, 1, safeMaxY),
                solidVc.z + step.z);
            if (!TryReadNonAirVoxel(new Vector3(cand1.x + 0.5f, cand1.y + 0.5f, cand1.z + 0.5f), chunks, out _, out _))
                return cand1;

            Vector3Int cand2 = new Vector3Int(
                solidVc.x + step.x * 2,
                Mathf.Clamp(solidVc.y + step.y * 2, 1, safeMaxY),
                solidVc.z + step.z * 2);
            if (!TryReadNonAirVoxel(new Vector3(cand2.x + 0.5f, cand2.y + 0.5f, cand2.z + 0.5f), chunks, out _, out _))
                return cand2;

            Vector3Int candUp = new Vector3Int(
                solidVc.x,
                Mathf.Clamp(solidVc.y + 1, 1, safeMaxY),
                solidVc.z);
            if (!TryReadNonAirVoxel(new Vector3(candUp.x + 0.5f, candUp.y + 0.5f, candUp.z + 0.5f), chunks, out _, out _))
                return candUp;

            return new Vector3Int(
                solidVc.x,
                Mathf.Clamp(solidVc.y + 2, 1, safeMaxY),
                solidVc.z);
        }

        /// <summary>
        /// Amanatides &amp; Woo (1987) 3D Fast Voxel Traversal (DDA) algoritmasi ile dogrudan <paramref name="chunks"/> uzerinde
        /// isin yuruterek ilk kati vokseli (<paramref name="hitVc"/>) ve hemen oncesindeki bos yerlestirme hucresini (<paramref name="prevEmptyVc"/>) bulur.
        /// </summary>
        private static bool TryVoxelDdaRaycast(
            Vector3 origin,
            Vector3 direction,
            float maxDistance,
            int maxY,
            Dictionary<(int cx, int cz), uint[]> chunks,
            out Vector3Int hitVc,
            out uint hitRaw,
            out Vector3Int prevEmptyVc,
            out Vector3 hitWorldPos,
            out Vector3 hitNormal,
            out float hitDist)
        {
            hitVc = default;
            hitRaw = 0u;
            prevEmptyVc = default;
            hitWorldPos = origin;
            hitNormal = Vector3.up;
            hitDist = 0f;

            Vector3 dir = direction.sqrMagnitude > 0.00001f ? direction.normalized : Vector3.forward;
            Vector3 startPos = origin + dir * 0.08f;

            int x = Mathf.FloorToInt(startPos.x);
            int y = Mathf.FloorToInt(startPos.y);
            int z = Mathf.FloorToInt(startPos.z);

            int stepX = dir.x > 0f ? 1 : (dir.x < 0f ? -1 : 0);
            int stepY = dir.y > 0f ? 1 : (dir.y < 0f ? -1 : 0);
            int stepZ = dir.z > 0f ? 1 : (dir.z < 0f ? -1 : 0);

            float tDeltaX = Mathf.Abs(dir.x) > 1e-5f ? Mathf.Abs(1f / dir.x) : float.MaxValue;
            float tDeltaY = Mathf.Abs(dir.y) > 1e-5f ? Mathf.Abs(1f / dir.y) : float.MaxValue;
            float tDeltaZ = Mathf.Abs(dir.z) > 1e-5f ? Mathf.Abs(1f / dir.z) : float.MaxValue;

            float nextBoundX = stepX > 0 ? (x + 1f) : x;
            float nextBoundY = stepY > 0 ? (y + 1f) : y;
            float nextBoundZ = stepZ > 0 ? (z + 1f) : z;

            float tMaxX = Mathf.Abs(dir.x) > 1e-5f ? (nextBoundX - startPos.x) / dir.x : float.MaxValue;
            float tMaxY = Mathf.Abs(dir.y) > 1e-5f ? (nextBoundY - startPos.y) / dir.y : float.MaxValue;
            float tMaxZ = Mathf.Abs(dir.z) > 1e-5f ? (nextBoundZ - startPos.z) / dir.z : float.MaxValue;

            int safeMaxY = Mathf.Max(1, maxY - 1);
            Vector3Int lastEmpty = new Vector3Int(x, Mathf.Clamp(y, 1, safeMaxY), z);
            Vector3 currentNormal = Vector3.up;
            float traveled = 0f;
            int maxSteps = Mathf.CeilToInt(maxDistance * 3.0f) + 8;

            for (int step = 0; step < maxSteps; step++)
            {
                if (y >= 1 && y <= maxY)
                {
                    if (TryReadNonAirVoxel(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), chunks, out Vector3Int vc, out uint raw))
                    {
                        if (traveled >= 0.12f)
                        {
                            hitVc = vc;
                            hitRaw = raw;
                            hitNormal = currentNormal;
                            hitDist = traveled + 0.08f;
                            hitWorldPos = startPos + dir * traveled;
                            prevEmptyVc = !TryReadNonAirVoxel(new Vector3(lastEmpty.x + 0.5f, lastEmpty.y + 0.5f, lastEmpty.z + 0.5f), chunks, out _, out _)
                                ? lastEmpty
                                : ResolveEmptyPlacementNeighbor(vc, new Vector3Int(Mathf.RoundToInt(currentNormal.x), Mathf.RoundToInt(currentNormal.y), Mathf.RoundToInt(currentNormal.z)), maxY, chunks);
                            return true;
                        }
                    }
                    else
                    {
                        lastEmpty = new Vector3Int(x, Mathf.Clamp(y, 1, safeMaxY), z);
                    }
                }

                if (tMaxX < tMaxY)
                {
                    if (tMaxX < tMaxZ)
                    {
                        traveled = tMaxX;
                        tMaxX += tDeltaX;
                        x += stepX;
                        currentNormal = new Vector3(-stepX, 0f, 0f);
                    }
                    else
                    {
                        traveled = tMaxZ;
                        tMaxZ += tDeltaZ;
                        z += stepZ;
                        currentNormal = new Vector3(0f, 0f, -stepZ);
                    }
                }
                else
                {
                    if (tMaxY < tMaxZ)
                    {
                        traveled = tMaxY;
                        tMaxY += tDeltaY;
                        y += stepY;
                        currentNormal = new Vector3(0f, -stepY, 0f);
                    }
                    else
                    {
                        traveled = tMaxZ;
                        tMaxZ += tDeltaZ;
                        z += stepZ;
                        currentNormal = new Vector3(0f, 0f, -stepZ);
                    }
                }

                if (traveled > maxDistance) break;
            }

            return false;
        }

        private static bool TryReadNonAirVoxel(Vector3 p, Dictionary<(int cx, int cz), uint[]> chunks, out Vector3Int vc, out uint raw)
        {
            int maxY = StratocraftFloatingIslandWorldGen.MaxEditableVoxelY - 1;
            int wx = Mathf.FloorToInt(p.x), wy = Mathf.Clamp(Mathf.FloorToInt(p.y), 1, maxY), wz = Mathf.FloorToInt(p.z);
            vc = new Vector3Int(wx, wy, wz);
            raw = 0u;
            int cx = FloorDiv16(wx), cz = FloorDiv16(wz);
            if (!chunks.TryGetValue((cx, cz), out uint[]? c) || c == null || c.Length == 0) return false;
            int chunkMaxY = Mathf.Max(1, (c.Length >> 8) - 1);
            if (wy > chunkMaxY)
            {
                wy = chunkMaxY;
                vc = new Vector3Int(wx, wy, wz);
            }
            raw = c[(wy << 8) | ((wz - cz * 16) << 4) | (wx - cx * 16)];
            return VoxelBitUtility.IsPhysicallySolid(raw);
        }

        private void UpdatePlacementGhostVisual(
            bool canShow, int activeSlot, Dictionary<(int cx, int cz), uint[]> chunks, Material? sharedMat,
            Stage1HolsterAndBackpackController? holsterCtrl = null,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks = null)
        {
            bool isHoldingBuildableBlock = false;
            if (!IsCrystalActive && holsterCtrl != null)
            {
                VisualInventorySlot activeUiSlot = holsterCtrl.InventoryUi.GetActiveHotbarSlot();
                isHoldingBuildableBlock = activeUiSlot.Kind == InventoryItemKind.VoxelBlock ||
                                          activeUiSlot.Kind == InventoryItemKind.MetalIngot;
            }
            else if (!IsCrystalActive && holsterCtrl == null)
            {
                isHoldingBuildableBlock = activeSlot == 4;
            }

            bool isCrystalScatterMode = IsCrystalActive && SelectedShapeId == 0;
            bool showBuild = canShow && (isHoldingBuildableBlock || IsCrystalActive);
            bool showFluidPreview = canShow && !showBuild && !IsCrystalActive && activeSlot == 6;
            bool showMineFrame = canShow && !showBuild && (activeSlot == 2 || activeSlot == 3 || activeSlot == 5 || showFluidPreview || IsCrystalActive);
            if (!showBuild && !showMineFrame) { if (_placementGhostGo != null) _placementGhostGo.SetActive(false); return; }
            if (_placementGhostGo == null)
            {
                _placementGhostGo = new GameObject("PlacementGhostPreview_Holo");
                _miningTargetWireframeGo = _placementGhostGo;
                _placementGhostMf = _placementGhostGo.AddComponent<MeshFilter>();
                _placementGhostMr = _placementGhostGo.AddComponent<MeshRenderer>();
                _placementGhostMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _placementGhostMr.receiveShadows = false;
            }
            if (_ghostHoloMat == null)
            {
                Shader? sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
                _ghostHoloMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                if (_ghostHoloMat.HasProperty("_Surface")) _ghostHoloMat.SetFloat("_Surface", 1f);
                if (_ghostHoloMat.HasProperty("_Blend")) _ghostHoloMat.SetFloat("_Blend", 0f);
                if (_ghostHoloMat.HasProperty("_SrcBlend")) _ghostHoloMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                if (_ghostHoloMat.HasProperty("_DstBlend")) _ghostHoloMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (_ghostHoloMat.HasProperty("_ZWrite")) _ghostHoloMat.SetInt("_ZWrite", 0);
                _ghostHoloMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                _ghostHoloMat.renderQueue = 3240;
            }
            if (_placementGhostMr != null && _placementGhostMr.sharedMaterial != _ghostHoloMat)
            {
                _placementGhostMr.sharedMaterial = _ghostHoloMat;
            }
            _placementGhostGo.SetActive(true);

            bool hasBelow = TryReadNonAirVoxel(new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y - 0.5f, PlacementVoxelCoord.z + 0.5f), chunks, out _, out uint belowRaw);
            bool hasHoriz = TryReadNonAirVoxel(new Vector3(PlacementVoxelCoord.x + 1.5f, PlacementVoxelCoord.y + 0.5f, PlacementVoxelCoord.z + 0.5f), chunks, out _, out _) ||
                            TryReadNonAirVoxel(new Vector3(PlacementVoxelCoord.x - 0.5f, PlacementVoxelCoord.y + 0.5f, PlacementVoxelCoord.z + 0.5f), chunks, out _, out _) ||
                            TryReadNonAirVoxel(new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y + 0.5f, PlacementVoxelCoord.z + 1.5f), chunks, out _, out _) ||
                            TryReadNonAirVoxel(new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y + 0.5f, PlacementVoxelCoord.z - 0.5f), chunks, out _, out _);
            CurrentGhostPreviewColor = StructuralCollapseSystem.EvaluateGhostPlacementPreview(
                SelectedMaterialId, hasBelow, hasBelow ? (ushort)0 : GeodesicSupportDijkstraJob.UnreachableDistance,
                0f, hasBelow ? VoxelBitUtility.GetMaterialId(belowRaw) : MaterialIdCatalog.Air,
                hasHoriz ? (ushort)1 : GeodesicSupportDijkstraJob.UnreachableDistance, out _);

            Color holoTint = showBuild
                ? CurrentGhostPreviewColor switch
                {
                    StructuralPreviewColor.GreenSafe => IsFlattenModeActive ? new Color(0.28f, 0.88f, 0.96f, 0.30f) : new Color(0.28f, 0.94f, 0.48f, 0.28f),
                    StructuralPreviewColor.YellowCantilever => new Color(0.96f, 0.84f, 0.24f, 0.32f),
                    StructuralPreviewColor.OrangeCritical => new Color(0.98f, 0.52f, 0.16f, 0.34f),
                    _ => new Color(0.96f, 0.22f, 0.20f, 0.36f)
                }
                : (showFluidPreview
                    ? (holsterCtrl != null && holsterCtrl.InventoryUi.GetSelectedFlaskFluidType() == 2
                        ? new Color(0.98f, 0.42f, 0.14f, 0.32f)
                        : new Color(0.22f, 0.72f, 0.98f, 0.30f))
                    : new Color(0.94f, 0.80f, 0.30f, 0.24f));
            _ghostHoloMat.color = holoTint;
            if (_ghostHoloMat.HasProperty("_BaseColor")) _ghostHoloMat.SetColor("_BaseColor", holoTint);

            byte effectiveBuildShape = (isHoldingBuildableBlock && SelectedShapeId == 0) ? (byte)1 : SelectedShapeId;
            bool useFlatGroundRing = (showBuild && (isCrystalScatterMode || IsFlattenModeActive)) || (IsCrystalActive && !showBuild);
            float ringRad = (IsFlattenModeActive || (IsCrystalActive && !showBuild))
                ? Mathf.Max(0.45f, BrushRadiusMeters)
                : (isCrystalScatterMode ? Mathf.Max(0.45f, GetTierScatterRadiusXZ(Mathf.Max(1, CurrentCrystalTier))) : Mathf.Max(0.45f, BrushRadiusMeters));
            byte mat = MaterialIdCatalog.WoodPlank;
            byte shape = showBuild ? (effectiveBuildShape == 0 ? (byte)1 : effectiveBuildShape) : (byte)1;
            byte colorCode = (byte)CurrentGhostPreviewColor;

            if (_placementGhostMf != null &&
                (_lastGhostRingMode != useFlatGroundRing ||
                 (useFlatGroundRing && Mathf.Abs(_lastGhostRingRadius - ringRad) > 0.02f) ||
                 (!useFlatGroundRing && (_lastGhostMat != mat || _lastGhostShape != shape || _lastGhostColorCode != colorCode || _lastGhostRot != _selectedRotation24)) ||
                 _placementGhostMf.sharedMesh == null))
            {
                _lastGhostRingMode = useFlatGroundRing;
                _lastGhostRingRadius = ringRad;
                _lastGhostMat = mat;
                _lastGhostShape = shape;
                _lastGhostColorCode = colorCode;
                _lastGhostRot = _selectedRotation24;
                _ghostTris.Clear();
                if (useFlatGroundRing)
                {
                    CrystalGhostRingHelper.EmitFlatTargetRingTriangles(_ghostTris, ringRad, thicknessM: 0.075f, heightM: 0.04f, mat);
                }
                else
                {
                    HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(new System.Numerics.Vector3(-0.5f, -0.5f, -0.5f), mat, shape, _selectedRotation24, 0, _ghostTris);
                }
                _placementGhostMf.sharedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshZeroGc(_ghostTris, "Mesh_PlacementGhost", _placementGhostMf.sharedMesh);
            }
            if (showBuild)
            {
                if (useFlatGroundRing)
                {
                    Vector3 ringCenter = HasAimHit
                        ? AimHit.point + AimHit.normal * 0.03f
                        : new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y + 0.04f, PlacementVoxelCoord.z + 0.5f);
                    _placementGhostGo.transform.position = ringCenter;
                    _placementGhostGo.transform.localScale = Vector3.one;
                }
                else
                {
                    _placementGhostGo.transform.position = new Vector3(PlacementVoxelCoord.x + 0.5f, PlacementVoxelCoord.y + 0.5f, PlacementVoxelCoord.z + 0.5f);
                    _placementGhostGo.transform.localScale = new Vector3(1.005f, 1.005f, 1.005f);
                }
            }
            else if (showFluidPreview)
            {
                Vector3Int pourPreview = PlacementVoxelCoord;
                if (fluidChunks != null)
                {
                    FluidType pType = (holsterCtrl != null && holsterCtrl.InventoryUi.GetSelectedFlaskFluidType() == 2) ? FluidType.Lava : FluidType.Water;
                    bool useSurf = _hasExactMeshSurfaceHit && Vector3.Distance(_exactMeshSurfacePoint, AimHit.point) <= 2.4f;
                    Vector3 sNorm = useSurf ? _exactMeshSurfaceNormal : (AimHit.normal.sqrMagnitude > 0.001f ? AimHit.normal.normalized : Vector3.up);
                    if (FluidPorosityUtility.TryResolveFluidPourCell(
                            chunks, fluidChunks, StratocraftFloatingIslandWorldGen.MaxEditableVoxelY - 1, pType,
                            AimVoxelCoord.x, AimVoxelCoord.y, AimVoxelCoord.z,
                            PlacementVoxelCoord.x, PlacementVoxelCoord.y, PlacementVoxelCoord.z,
                            sNorm.x, sNorm.y, sNorm.z, useSurf,
                            _exactMeshSurfacePoint.x, _exactMeshSurfacePoint.y, _exactMeshSurfacePoint.z,
                            out int px, out int py, out int pz))
                    {
                        pourPreview = new Vector3Int(px, py, pz);
                    }
                }
                _placementGhostGo.transform.position = new Vector3(pourPreview.x + 0.5f, pourPreview.y + 0.28f, pourPreview.z + 0.5f);
                _placementGhostGo.transform.localScale = new Vector3(0.90f, 0.42f, 0.90f);
            }
            else if (activeSlot == 5 && !IsCrystalActive)
            {
                // 0.25m x 0.25m x 0.25m Mikro-Keski Alt-Kup (Sub-Voxel) Hedef Cercevesi!
                _miningTargetWireframeGo ??= _placementGhostGo;
                _miningTargetWireframeGo.transform.position = new Vector3(
                    AimVoxelCoord.x + (AimSubVoxelX + 0.5f) * 0.25f,
                    AimVoxelCoord.y + (AimSubVoxelY + 0.5f) * 0.25f,
                    AimVoxelCoord.z + (AimSubVoxelZ + 0.5f) * 0.25f);
                _miningTargetWireframeGo.transform.localScale = Vector3.one * 0.26f;
            }
            else if (IsCrystalActive && useFlatGroundRing)
            {
                Vector3 vacCenter = HasAimHit
                    ? AimHit.point + AimHit.normal * 0.03f
                    : new Vector3(AimVoxelCoord.x + 0.5f, AimVoxelCoord.y + 0.04f, AimVoxelCoord.z + 0.5f);
                _placementGhostGo.transform.position = vacCenter;
                _placementGhostGo.transform.localScale = Vector3.one;
            }
            else
            {
                bool useArea = IsCrystalActive;
                float boxScale = !useArea || _brushRadiusIdx == 0 ? 1.04f : (_brushRadiusIdx == 1 ? 2.04f : (_brushRadiusIdx == 2 ? 3.04f : 5.04f));
                Vector3 offset = (useArea && _brushRadiusIdx == 1) ? new Vector3(1.0f, 1.0f, 1.0f) : new Vector3(0.5f, 0.5f, 0.5f);
                _placementGhostGo.transform.position = new Vector3(AimVoxelCoord.x + offset.x, AimVoxelCoord.y + offset.y, AimVoxelCoord.z + offset.z);
                _placementGhostGo.transform.localScale = new Vector3(boxScale, boxScale * 0.25f, boxScale);
            }
        }

        public string FormatCrystalStockHudLine() => $"[Kristal:T{CurrentCrystalTier}({CrystalStorage.CurrentTotalBlocks}/{CrystalStorage.MaxTotalBlocksCapacity}) | Alet:T{CurrentToolTier}(%{ToolDurability01 * 100f:0})] Tas:{CrystalStorage.GetCount(MaterialIdCatalog.Stone)} | Toprak:{CrystalStorage.GetCount(MaterialIdCatalog.Dirt)} | Bazalt:{CrystalStorage.GetCount(MaterialIdCatalog.Basalt)} | Kiriktas:{CrystalStorage.GetCount(MaterialIdCatalog.Cobblestone)} | Odun:{CrystalStorage.GetCount(MaterialIdCatalog.OakWood)} | Moloz:{LooseRubbleShardCount}";
        public static string GetShapeDisplayName(byte s) => s switch
        {
            0 => "0: Dogal Hal (Dairesel Arazi Sacilimi)",
            ArchitecturalShapeCatalog.FullMasonryCube => "1: Tam Kup Blok",
            ArchitecturalShapeCatalog.OctagonalColumn => "2: Sekizgen Sutun",
            ArchitecturalShapeCatalog.Ramp45 => "3: 45° Rampa",
            ArchitecturalShapeCatalog.ArchVoussoir => "4: Kemer Tasi (Arch)",
            ArchitecturalShapeCatalog.TrapezoidalKeystone => "5: Kilit Tasi (Keystone)",
            ArchitecturalShapeCatalog.BattlementMerlon => "6: Siper Mazgal",
            ArchitecturalShapeCatalog.FacetedCrystalSpire => "7: Kristal Sivri",
            ArchitecturalShapeCatalog.HalfSlab => "8: Yarim Doseme (Slab)",
            ArchitecturalShapeCatalog.QuarterBeam => "9: Ceyrek Kiris (Beam)",
            ArchitecturalShapeCatalog.Ramp22Low => "10: 22.5° Alt Rampa",
            ArchitecturalShapeCatalog.Ramp22High => "11: 22.5° Ust Rampa",
            ArchitecturalShapeCatalog.InnerRoofCorner45 => "12: 45° Ic Cati Kosesi",
            ArchitecturalShapeCatalog.OuterRoofCorner45 => "13: 45° Dis Cati Kosesi",
            ArchitecturalShapeCatalog.StairStep => "14: Merdiven Basamagi",
            ArchitecturalShapeCatalog.ArrowSlitWall => "15: Ok Mazgali / Ince Duvar",
            ArchitecturalShapeCatalog.ButtressSupport => "16: Dis Payanda",
            ArchitecturalShapeCatalog.CorniceMolding => "17: Kornis / Sacak Silmesi",
            ArchitecturalShapeCatalog.GothicArchHalf => "18: Yarim Gotik Kemer",
            ArchitecturalShapeCatalog.GratingFrame => "19: Izgara / Pencere Kafesi",
            ArchitecturalShapeCatalog.TrophyPlinth => "20: Sutun Kaidesi",
            VoxelBitUtility.ChiseledMicroVoxelShapeId => "63: Mikro-Blok (4x4x4)",
            _ => $"Sekil #{s}"
        };
        public static float GetMaterialHardness(byte m) => m switch
        {
            MaterialIdCatalog.Dirt or MaterialIdCatalog.Grass or MaterialIdCatalog.Sand or MaterialIdCatalog.LooseRubble or MaterialIdCatalog.GlowingMoss => 0.8f,
            MaterialIdCatalog.OakWood or MaterialIdCatalog.WoodPlank or MaterialIdCatalog.CampfireBlock => 1.4f,
            MaterialIdCatalog.Ironwood => 2.1f,
            byte woodMat when MaterialIdCatalog.IsNaturalTreeWoodMaterial(woodMat) => 1.4f,
            MaterialIdCatalog.Stone or MaterialIdCatalog.Cobblestone or MaterialIdCatalog.StoneBrick or MaterialIdCatalog.Marble or MaterialIdCatalog.PrimitiveStoneKilnBlock or MaterialIdCatalog.Coal => 2.2f,
            MaterialIdCatalog.QuartzGem or MaterialIdCatalog.CopperOre or MaterialIdCatalog.TinOre => 2.6f,
            MaterialIdCatalog.IronOre or MaterialIdCatalog.GoldOre or MaterialIdCatalog.AmethystGem => 3.4f,
            MaterialIdCatalog.Basalt or MaterialIdCatalog.MagmaBlock => 3.8f,
            MaterialIdCatalog.NaturalObsidian or MaterialIdCatalog.MithrilOre or MaterialIdCatalog.RubyGem or MaterialIdCatalog.SapphireGem or MaterialIdCatalog.TitaniumOre => 6.2f,
            MaterialIdCatalog.AstralOre or MaterialIdCatalog.RedDiamondGem => 7.5f,
            _ => 3.5f
        };
        public static string GetMaterialDisplayName(byte m) => m switch
        {
            MaterialIdCatalog.Air => "Hava",
            MaterialIdCatalog.Bedrock => "Kirilmaz Ana Kaya (Bedrock)",
            MaterialIdCatalog.Stone => "Ham Tas",
            MaterialIdCatalog.Dirt => "Toprak",
            MaterialIdCatalog.Grass => "Cimenli Toprak",
            MaterialIdCatalog.Sand => "Kum",
            MaterialIdCatalog.Clay => "Dogal Kil",
            MaterialIdCatalog.Gravel => "Cakil",
            MaterialIdCatalog.PackedIce => "Paketlenmis Buz",
            MaterialIdCatalog.Stalagnate => "Magara Dikiti",
            MaterialIdCatalog.Floatstone => "Ucan Ada Tasi",
            MaterialIdCatalog.Basalt => "Bazalt",
            MaterialIdCatalog.NaturalObsidian => "Dogal Obsidyen",
            MaterialIdCatalog.Cobblestone => "Kiriktas",
            MaterialIdCatalog.StoneBrick => "Tas Tugla",
            MaterialIdCatalog.Marble => "Kadim Mermer",
            MaterialIdCatalog.OakWood => "Mese Odunu",
            MaterialIdCatalog.Ironwood => "Demiragac Odunu",
            byte woodMat when MaterialIdCatalog.IsNaturalTreeWoodMaterial(woodMat) => MaterialIdCatalog.GetDisplayName(woodMat),
            MaterialIdCatalog.WoodPlank => "Ahsap Kalas",
            MaterialIdCatalog.GlowingMoss => "Parlayan Yosun Yapragi",
            MaterialIdCatalog.LooseRubble => "Tas Moloz",
            MaterialIdCatalog.Coal => "Tas Komuru",
            MaterialIdCatalog.CopperOre => "Bakir Cevheri",
            MaterialIdCatalog.TinOre => "Kalay Cevheri",
            MaterialIdCatalog.IronOre => "Demir Cevheri",
            MaterialIdCatalog.GoldOre => "Altin Cevheri",
            MaterialIdCatalog.MithrilOre => "Mithril Cevheri",
            MaterialIdCatalog.AstralOre => "Astral Cevheri",
            MaterialIdCatalog.QuartzGem => "Rezonans Kuvarsi",
            MaterialIdCatalog.AmethystGem => "Ametist Kristali",
            MaterialIdCatalog.RubyGem => "Ates Yakutu",
            MaterialIdCatalog.SapphireGem => "Buzul Safiri",
            MaterialIdCatalog.RedDiamondGem => "Kizil Elmas",
            MaterialIdCatalog.StarCore => "Yildiz Cekirdegi",
            MaterialIdCatalog.CampfireBlock => "Kamp Atesi",
            MaterialIdCatalog.PrimitiveStoneKilnBlock => "Ilkel Tas Izabe Firini",
            MaterialIdCatalog.BedBlock => "Yatak (Dogma Noktasi [E])",
            MaterialIdCatalog.PhoenixFeatherGold => "Anka Altin-Kor Tuyu",
            MaterialIdCatalog.CreatureFurAsh => "Yaratik Postu",
            MaterialIdCatalog.BoneIvory => "Canli Kemigi/Disi",
            _ => $"Materyal #{m}"
        };
        private static int FloorDiv16(int v) => v >= 0 ? (v >> 4) : -(((-v) + 15) >> 4);
        private void RecordTouchedVacuumFluidRegion(int cx, int cz, int lx, int wy, int lz)
        {
            for (int i = 0; i < _vacuumFluidRegionsScratch.Count; i++)
            {
                var r = _vacuumFluidRegionsScratch[i];
                if (r.cx == cx && r.cz == cz)
                {
                    _vacuumFluidRegionsScratch[i] = (
                        cx, cz,
                        Math.Min(r.minLx, lx), Math.Max(r.maxLx, lx),
                        Math.Min(r.minWy, wy), Math.Max(r.maxWy, wy),
                        Math.Min(r.minLz, lz), Math.Max(r.maxLz, lz));
                    return;
                }
            }
            _vacuumFluidRegionsScratch.Add((cx, cz, lx, lx, wy, wy, lz, lz));
        }

        private void FlushVacuumFluidWakes(
            int maxY,
            Dictionary<(int cx, int cz), ushort[]>? fluidChunks,
            HashSet<(int cx, int cz)>? dirtyFluidChunks)
        {
            if (_vacuumFluidRegionsScratch.Count == 0 || fluidChunks == null) return;
            int vol = 16 * maxY * 16;
            for (int i = 0; i < _vacuumFluidRegionsScratch.Count; i++)
            {
                var r = _vacuumFluidRegionsScratch[i];
                if (!fluidChunks.TryGetValue((r.cx, r.cz), out ushort[]? fluids) || fluids == null) continue;
                int cLx = (r.minLx + r.maxLx) >> 1;
                int cWy = (r.minWy + r.maxWy) >> 1;
                int cLz = (r.minLz + r.maxLz) >> 1;
                int halfSpan = Math.Max(Math.Max(r.maxLx - r.minLx, r.maxLz - r.minLz), r.maxWy - r.minWy) >> 1;
                int wakeRadius = Math.Clamp(halfSpan + 2, 2, 6);

                FluidSimulationSystem.WakeFluidNeighborhood(fluids.AsSpan(0, vol), 16, maxY, 16, cLx, cWy, cLz, radius: wakeRadius);
                dirtyFluidChunks?.Add((r.cx, r.cz));

                if (r.minLx <= 2 && fluidChunks.TryGetValue((r.cx - 1, r.cz), out ushort[]? wFl) && wFl != null)
                {
                    FluidSimulationSystem.WakeFluidNeighborhood(wFl.AsSpan(0, vol), 16, maxY, 16, 15, cWy, cLz, radius: wakeRadius);
                    dirtyFluidChunks?.Add((r.cx - 1, r.cz));
                }
                if (r.maxLx >= 13 && fluidChunks.TryGetValue((r.cx + 1, r.cz), out ushort[]? eFl) && eFl != null)
                {
                    FluidSimulationSystem.WakeFluidNeighborhood(eFl.AsSpan(0, vol), 16, maxY, 16, 0, cWy, cLz, radius: wakeRadius);
                    dirtyFluidChunks?.Add((r.cx + 1, r.cz));
                }
                if (r.minLz <= 2 && fluidChunks.TryGetValue((r.cx, r.cz - 1), out ushort[]? sFl) && sFl != null)
                {
                    FluidSimulationSystem.WakeFluidNeighborhood(sFl.AsSpan(0, vol), 16, maxY, 16, cLx, cWy, 15, radius: wakeRadius);
                    dirtyFluidChunks?.Add((r.cx, r.cz - 1));
                }
                if (r.maxLz >= 13 && fluidChunks.TryGetValue((r.cx, r.cz + 1), out ushort[]? nFl) && nFl != null)
                {
                    FluidSimulationSystem.WakeFluidNeighborhood(nFl.AsSpan(0, vol), 16, maxY, 16, cLx, cWy, 0, radius: wakeRadius);
                    dirtyFluidChunks?.Add((r.cx, r.cz + 1));
                }

                Stage1InteractivePlayController.WakeFluidChunkAndNeighborsStatic(r.cx, r.cz);
            }
            _vacuumFluidRegionsScratch.Clear();
        }

        private static void MarkChunkAndNeighborsDirty(int cx, int cz, int lx, int lz, HashSet<(int cx, int cz)> dirty, Dictionary<(int cx, int cz), uint[]> chunks, int wy = -1, bool checkTreeFell = true)
        {
            dirty.Add((cx, cz));
            bool west = lx <= 1;
            bool east = lx >= 14;
            bool south = lz <= 1;
            bool north = lz >= 14;

            if (west && chunks.ContainsKey((cx - 1, cz))) dirty.Add((cx - 1, cz));
            if (east && chunks.ContainsKey((cx + 1, cz))) dirty.Add((cx + 1, cz));
            if (south && chunks.ContainsKey((cx, cz - 1))) dirty.Add((cx, cz - 1));
            if (north && chunks.ContainsKey((cx, cz + 1))) dirty.Add((cx, cz + 1));

            if (west && south && chunks.ContainsKey((cx - 1, cz - 1))) dirty.Add((cx - 1, cz - 1));
            if (east && south && chunks.ContainsKey((cx + 1, cz - 1))) dirty.Add((cx + 1, cz - 1));
            if (west && north && chunks.ContainsKey((cx - 1, cz + 1))) dirty.Add((cx - 1, cz + 1));
            if (east && north && chunks.ContainsKey((cx + 1, cz + 1))) dirty.Add((cx + 1, cz + 1));

            if (wy >= 0)
            {
                Stage1InteractivePlayController.NotifyWorldVoxelEdited(cx, cz, wy, lx, lz, includeNeighbors: true, checkTreeFell: checkTreeFell);
            }
        }
    }
}
#else
#nullable enable
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;

namespace Stratocraft.Character
{
    public sealed class Stage1MatterCrystalAndMiningController
    {
        public static byte GetRequiredToolTierForMaterial(byte mat)
        {
            if (mat == MaterialIdCatalog.AstralOre ||
                mat == MaterialIdCatalog.RedDiamondGem ||
                mat == MaterialIdCatalog.DiamondGem ||
                mat == MaterialIdCatalog.NaturalObsidian ||
                mat == MaterialIdCatalog.MithrilOre ||
                mat == MaterialIdCatalog.RubyGem ||
                mat == MaterialIdCatalog.SapphireGem ||
                mat == MaterialIdCatalog.EmeraldGem ||
                mat == MaterialIdCatalog.TitaniumOre ||
                (mat >= MaterialIdCatalog.OrichalcumOre && mat <= MaterialIdCatalog.VoidMetalOre))
            {
                return 3;
            }
            if (mat == MaterialIdCatalog.Basalt ||
                mat == MaterialIdCatalog.MagmaBlock ||
                mat == MaterialIdCatalog.GoldOre ||
                mat == MaterialIdCatalog.SilverOre ||
                mat == MaterialIdCatalog.AmethystGem)
            {
                return 2;
            }
            return 1;
        }
    }
}
#endif

#nullable enable
namespace Stratocraft.Character
{
    /// <summary>
    /// Karar A3 — [C] Madde Kristali Bagisikligi kanonik politika sinifi (Unity &amp; .NET 10 ortak).
    /// - [C] Kristal YALNIZCA ham dogal maddeleri (!IsCraftedItemBlockMaterial) vakumlayabilir ve yerlestirebilir.
    /// - Islenmis mimari bloklar (120..199, 126..136 dahil) ve Ekol 1..4 CrystalImmune yapilar ASLA uretilemez ve vakumla kirilamaz.
    /// - RawNaturalCrystal (Ekol 0) dogal kristal barinak bloklari her oyuncu tarafindan Kristal ile kolayca vakumlanabilir.
    /// </summary>
    public static class MatterCrystalDecisionA3Policy
    {
        public static bool CanCrystalShapeOrPlaceMaterial(byte materialId, out string turkishRejectionMessage)
        {
            if (Stratocraft.Core.Constants.MaterialIdCatalog.IsCraftedItemBlockMaterial(materialId))
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage =
                    $"⛔ KARAR A3 KISITI: [C] Madde Kristali işlenmiş mimari blok ({name}) üretemez! Tuğla, harçlı taş veya kertikli kütük yalnızca gerçek alet ve zanaat tezgâhlarıyla yapılır.";
                return false;
            }

            if (!Stratocraft.Core.Structures.StructureMaterialCatalog.CanExtractOrShapeWithMatterCrystal(materialId))
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage =
                    $"⛔ KARAR A3 KISITI: [C] Madde Kristali {name} maddesini şekillendiremez; yalnızca ham doğal maddeler (Taş, Toprak, Kireçtaşı, Kil vb.) kullanılabilir!";
                return false;
            }

            turkishRejectionMessage = string.Empty;
            return true;
        }

        public static bool CanCrystalVacuumVoxel(
            byte materialId,
            int crystalTier,
            Stratocraft.Core.Structures.ArchitecturalSchool school,
            out byte requiredTier,
            out string turkishRejectionMessage)
        {
            requiredTier = Stratocraft.Core.Constants.MaterialIdCatalog.GetRequiredCrystalTierForTerrain(materialId);

            if (school != Stratocraft.Core.Structures.ArchitecturalSchool.RawNaturalCrystal)
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage =
                    $"⛔ MADDE KRİSTALİ BAĞIŞIKLIĞI (Karar A3): Ekol 1..4 yapı elemanı ({name}) [C] Kristal vakumuna %100 bağışıktır! Gerçek kazma, balta veya kuşatma aracı kullanın.";
                return false;
            }

            if (Stratocraft.Core.Constants.MaterialIdCatalog.IsCraftedItemBlockMaterial(materialId))
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage =
                    $"⛔ MADDE KRİSTALİ BAĞIŞIKLIĞI (Karar A3): {name} işlenmiş mimari bloktur; [C] Kristal ile vakumlanamaz veya kırılamaz! Gerçek kazma/balta kullanın.";
                return false;
            }

            if (Stratocraft.Core.Constants.MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(materialId))
            {
                turkishRejectionMessage = "ERR_ORE_RESONANCE_IMMUNE: Cevher ve mücevher damarları [C] Kristal ile vakumlanamaz; kazma kullanın!";
                return false;
            }

            if (requiredTier == 0)
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage = $"⛔ {name} [C] Madde Kristali ile vakumlanamaz!";
                return false;
            }

            if (crystalTier < requiredTier)
            {
                turkishRejectionMessage = $"ERR_CRYSTAL_TIER_TOO_LOW: Bu doğal madde için Kristal Kademe T{requiredTier} gereklidir!";
                return false;
            }

            turkishRejectionMessage = string.Empty;
            return true;
        }

        public static bool CanCrystalVacuumNode(
            in Stratocraft.Core.Structures.StructuralNode64 node,
            int crystalTier,
            out byte requiredTier,
            out string turkishRejectionMessage)
        {
            requiredTier = Stratocraft.Core.Constants.MaterialIdCatalog.GetRequiredCrystalTierForTerrain(node.MaterialId);

            if (node.IsCrystalImmune ||
                Stratocraft.Core.Structures.StructureMaterialCatalog.IsCrystalImmune(node.School, node.MaterialId))
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(node.MaterialId);
                turkishRejectionMessage =
                    $"⛔ MADDE KRİSTALİ BAĞIŞIKLIĞI (Karar A3): {node.School} ekolündeki işlenmiş yapı elemanı ({name}) [C] Kristal ile kırılamaz! Gerçek alet veya kuşatma silahı gerekir.";
                return false;
            }

            return CanCrystalVacuumVoxel(node.MaterialId, crystalTier, node.School, out requiredTier, out turkishRejectionMessage);
        }

        public static bool CanCrystalVacuumPiece(
            in Stratocraft.Physics.RigidTimber.RigidStructurePiece piece,
            out string turkishRejectionMessage)
        {
            return CanCrystalVacuumPiece(piece.Kind, piece.PieceId, out turkishRejectionMessage);
        }

        public static bool CanCrystalVacuumPiece(
            Stratocraft.Physics.RigidTimber.RigidTimberPieceKind pieceKind,
            uint pieceId,
            out string turkishRejectionMessage)
        {
            turkishRejectionMessage =
                $"⛔ MADDE KRİSTALİ BAĞIŞIKLIĞI (Karar A3): İşlenmiş/yapısal ahşap eleman ({pieceKind} #{pieceId}) [C] Kristal vakumuna %100 bağışıktır! Gerçek balta, testere veya kuşatma aracı kullanın.";
            return false;
        }

        public static bool CanCrystalAbsorbDroppedItem(byte materialId, out string turkishRejectionMessage)
        {
            if (Stratocraft.Core.Constants.MaterialIdCatalog.IsCraftedItemBlockMaterial(materialId))
            {
                string name = Stratocraft.Core.Constants.MaterialIdCatalog.GetDisplayName(materialId);
                turkishRejectionMessage =
                    $"⛔ KARAR A3: İşlenmiş blok ({name}) [C] Madde Kristali ile vakumlanamaz!";
                return false;
            }

            if (Stratocraft.Core.Constants.MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(materialId))
            {
                turkishRejectionMessage = "ERR_ORE_RESONANCE_IMMUNE: Cevher ve mücevherler Kristal ile vakumlanamaz!";
                return false;
            }

            turkishRejectionMessage = string.Empty;
            return true;
        }
    }

    /// <summary>
    /// [C] Madde Kristali dogal/duzleme/vakum modlari icin gorus kapatmayan ince seffaf hedef halkasi ureticisi (0-VRAM).
    /// </summary>
    public static class CrystalGhostRingHelper
    {
        public static void EmitFlatTargetRingTriangles(
            System.Collections.Generic.List<Stratocraft.Voxel.Jobs.FacetedVoxelTriangle> dst,
            float radiusM,
            float thicknessM = 0.075f,
            float heightM = 0.04f,
            byte matId = Stratocraft.Core.Constants.MaterialIdCatalog.WoodPlank)
        {
            float rOuter = System.MathF.Max(0.25f, radiusM);
            float rInner = System.MathF.Max(0.08f, rOuter - thicknessM);
            float y0 = 0.005f;
            float y1 = System.MathF.Max(0.01f, y0 + heightM);
            const int segs = 24;
            System.Numerics.Vector3 nUp = System.Numerics.Vector3.UnitY;

            void AddTri(System.Numerics.Vector3 a, System.Numerics.Vector3 b, System.Numerics.Vector3 c, System.Numerics.Vector3 n)
            {
                dst.Add(new Stratocraft.Voxel.Jobs.FacetedVoxelTriangle
                {
                    V0 = a,
                    V1 = b,
                    V2 = c,
                    Normal = n,
                    MaterialId = matId,
                    FacetShade = 225,
                    AmbientOcclusion = 255
                });
            }

            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * System.MathF.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * System.MathF.PI * 2f;
                float c0 = System.MathF.Cos(a0), s0 = System.MathF.Sin(a0);
                float c1 = System.MathF.Cos(a1), s1 = System.MathF.Sin(a1);

                var i0T = new System.Numerics.Vector3(c0 * rInner, y1, s0 * rInner);
                var i1T = new System.Numerics.Vector3(c1 * rInner, y1, s1 * rInner);
                var o0T = new System.Numerics.Vector3(c0 * rOuter, y1, s0 * rOuter);
                var o1T = new System.Numerics.Vector3(c1 * rOuter, y1, s1 * rOuter);
                var o0B = new System.Numerics.Vector3(c0 * rOuter, y0, s0 * rOuter);
                var o1B = new System.Numerics.Vector3(c1 * rOuter, y0, s1 * rOuter);

                AddTri(i0T, o0T, o1T, nUp);
                AddTri(i0T, o1T, i1T, nUp);

                var nOut = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(c0 + c1, 0f, s0 + s1));
                AddTri(o0B, o0T, o1T, nOut);
                AddTri(o0B, o1T, o1B, nOut);
            }

            const float dotR = 0.07f;
            var d0 = new System.Numerics.Vector3(-dotR, y1, -dotR);
            var d1 = new System.Numerics.Vector3(-dotR, y1, dotR);
            var d2 = new System.Numerics.Vector3(dotR, y1, dotR);
            var d3 = new System.Numerics.Vector3(dotR, y1, -dotR);
            AddTri(d0, d1, d2, nUp);
            AddTri(d0, d2, d3, nUp);
        }
    }
}
