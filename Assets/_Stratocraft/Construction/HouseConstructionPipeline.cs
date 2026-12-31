#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen;

namespace Stratocraft.Construction
{
    /// <summary>Temel cukuru kazisi icin hesaplanan deterministik dunya AABB + derinlik plani.</summary>
    public readonly struct FoundationPitPlan
    {
        public readonly bool IsRequired;
        public readonly Vector3 FootprintMinWorld;
        public readonly Vector3 FootprintMaxWorld;
        public readonly float BaseGroundY;
        public readonly float PitDepthM;
        public readonly float MarginM;
        public readonly int MinVoxelX;
        public readonly int MaxVoxelX;
        public readonly int MinVoxelZ;
        public readonly int MaxVoxelZ;
        public readonly int MinVoxelY;
        public readonly int MaxVoxelY;

        public FoundationPitPlan(
            bool isRequired,
            Vector3 footprintMinWorld,
            Vector3 footprintMaxWorld,
            float baseGroundY,
            float pitDepthM,
            float marginM)
        {
            IsRequired = isRequired;
            FootprintMinWorld = footprintMinWorld;
            FootprintMaxWorld = footprintMaxWorld;
            BaseGroundY = baseGroundY;
            PitDepthM = pitDepthM;
            MarginM = marginM;

            if (isRequired)
            {
                MinVoxelX = (int)MathF.Floor(footprintMinWorld.X - marginM);
                MaxVoxelX = (int)MathF.Ceiling(footprintMaxWorld.X + marginM);
                MinVoxelZ = (int)MathF.Floor(footprintMinWorld.Z - marginM);
                MaxVoxelZ = (int)MathF.Ceiling(footprintMaxWorld.Z + marginM);
                MinVoxelY = Math.Clamp((int)MathF.Floor(baseGroundY - pitDepthM), 1, 250);
                MaxVoxelY = Math.Clamp((int)MathF.Ceiling(baseGroundY - 0.05f), MinVoxelY, 250);
            }
            else
            {
                MinVoxelX = MaxVoxelX = MinVoxelZ = MaxVoxelZ = MinVoxelY = MaxVoxelY = 0;
            }
        }
    }

    /// <summary>Temel cukuru kazisi sonucu (0-GC readonly struct).</summary>
    public readonly struct FoundationExcavationResult
    {
        public readonly bool Excavated;
        public readonly int CarvedVoxelCount;
        public readonly int TouchedChunkCount;
        public readonly FoundationPitPlan Plan;

        public FoundationExcavationResult(
            bool excavated,
            int carvedVoxelCount,
            int touchedChunkCount,
            in FoundationPitPlan plan)
        {
            Excavated = excavated;
            CarvedVoxelCount = carvedVoxelCount;
            TouchedChunkCount = touchedChunkCount;
            Plan = plan;
        }
    }

    /// <summary>
    /// Tek bir PlanElementEmit elemaninin kanonik fiziksel/yapisal ozellikleri (0-GC readonly struct).
    /// [F2] aninda spawn, Stage1LiveConstructionDemoRunner adim-adim canli insa ve oyuncu FPS insasi
    /// birebir bu kaydi tuketir.
    /// </summary>
    public readonly struct ResolvedSchoolPieceSpec
    {
        public readonly StructuralPieceKind StructuralKind;
        public readonly RigidTimberPieceKind LegacyRigidKind;
        public readonly byte MaterialId;
        public readonly StructuralElementRole Role;
        public readonly MortarType Mortar;
        public readonly float CureRatio01;
        public readonly TemporarySupportFlags TempFlags;
        public readonly bool IsCylinder;
        public readonly bool IsDiscreteBeveledBrick;
        public readonly byte BoxGeometryShapeKind;
        public readonly Vector3 SafeHalfExtents;
        public readonly Vector3 WorldAabbHalfExtents;
        public readonly float LengthM;
        public readonly float DiameterM;
        public readonly bool IsGroundAnchored;
        public readonly TimberJoineryKind Joinery;

        public ResolvedSchoolPieceSpec(
            StructuralPieceKind structuralKind,
            RigidTimberPieceKind legacyRigidKind,
            byte materialId,
            StructuralElementRole role,
            MortarType mortar,
            float cureRatio01,
            TemporarySupportFlags tempFlags,
            bool isCylinder,
            bool isDiscreteBeveledBrick,
            byte boxGeometryShapeKind,
            Vector3 safeHalfExtents,
            Vector3 worldAabbHalfExtents,
            float lengthM,
            float diameterM,
            bool isGroundAnchored,
            TimberJoineryKind joinery)
        {
            StructuralKind = structuralKind;
            LegacyRigidKind = legacyRigidKind;
            MaterialId = materialId;
            Role = role;
            Mortar = mortar;
            CureRatio01 = cureRatio01;
            TempFlags = tempFlags;
            IsCylinder = isCylinder;
            IsDiscreteBeveledBrick = isDiscreteBeveledBrick;
            BoxGeometryShapeKind = boxGeometryShapeKind;
            SafeHalfExtents = safeHalfExtents;
            WorldAabbHalfExtents = worldAabbHalfExtents;
            LengthM = lengthM;
            DiameterM = diameterM;
            IsGroundAnchored = isGroundAnchored;
            Joinery = joinery;
        }
    }

    /// <summary>Aninda (staged) ve adim-adim (incremental) insa plan ciktisi (parite ve dogrulama icin).</summary>
    public readonly struct PlannedSchoolPiece
    {
        public readonly int EmitIndex;
        public readonly int StoryIndex;
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly ResolvedSchoolPieceSpec Spec;

        public PlannedSchoolPiece(
            int emitIndex,
            int storyIndex,
            Vector3 position,
            Quaternion rotation,
            in ResolvedSchoolPieceSpec spec)
        {
            EmitIndex = emitIndex;
            StoryIndex = storyIndex;
            Position = position;
            Rotation = rotation;
            Spec = spec;
        }
    }

    /// <summary>
    /// Faz 4 (DOK4 §7 — Bug #5b Kesin Cozumu): Tek ortak ev insa hatti.
    /// [F2] aninda spawn (SpawnStagedSchoolHouseFromEmits), adim-adim canli insa (Stage1LiveConstructionDemoRunner)
    /// ve oyuncu FPS insasi (TryPlaceArchitecturalSchoolPiece) ayni temel kazisi, asama filtresi,
    /// alttan-uste siralama, StructuralPieceKind cozumleme, zemin ankraji ve baglama kurallarini kullanir.
    /// </summary>
    public sealed class HouseConstructionPipeline : IFoundationExcavationService
    {
        public const float DefaultPitMarginM = 0.35f;
        public static readonly HouseConstructionPipeline Default = new HouseConstructionPipeline();

        /// <summary>
        /// Ekol ve kat sayisina gore kanonik temel cukuru derinligini (m) hesaplar.
        /// 1..3 katli betonarme yapilarda standart -1.60m (radye -1.60..-1.10m + 1.10m cevre perde),
        /// 4+ katli yuksek betonarme yapilarda TerrainBedrockProfile kademeli PitDepthM kullanilir.
        /// </summary>
        public static float ComputeFoundationPitDepthM(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int storyCount = 1,
            float minFootprintDimM = 8.0f,
            float bedrockDepthM = TerrainBedrockProfile.DefaultBedrockDepthM)
        {
            if (school != BuildingSchoolPlanKind.ReinforcedConcrete || isSteelFrameVariant)
            {
                return 0f;
            }

            float canonicalDepth = ReinforcedConcretePlanEmitter.FoundationPitDepthM;
            if (storyCount >= 4)
            {
                FoundationTierSpec tierSpec = TerrainBedrockProfile.ComputeFoundationTierSpec(
                    storyCount,
                    StructuralSystemKind.RcMomentFrame,
                    MathF.Max(4.0f, minFootprintDimM),
                    bedrockDepthM);
                return MathF.Max(canonicalDepth, tierSpec.PitDepthM);
            }

            return canonicalDepth;
        }

        /// <summary>
        /// Plan ciktisindaki tum ConcreteFoundationSlab parcalarinin dondurulmus dunya AABB sinirlarindan
        /// deterministik temel cukuru kazisi planini cikarir.
        /// </summary>
        public static bool TryComputeFoundationPitPlan(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            out FoundationPitPlan plan,
            int storyCount = 0,
            float marginM = DefaultPitMarginM)
        {
            plan = default;
            if (school != BuildingSchoolPlanKind.ReinforcedConcrete ||
                isSteelFrameVariant ||
                elements == null ||
                elements.Count == 0)
            {
                return false;
            }

            bool hasSlabBounds = false;
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;
            float lowestSlabBottomY = buildingBaseY;
            int inferredMaxStory = 0;

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (el.StoryIndex > inferredMaxStory) inferredMaxStory = el.StoryIndex;
                if (el.Kind != PlanElementKind.ConcreteFoundationSlab) continue;

                StructuralPieceSaveMigration.ComputeRotatedHalfExtents(el.Rotation, el.HalfExtents, out Vector3 wHe);
                float x0 = el.Position.X - wHe.X;
                float x1 = el.Position.X + wHe.X;
                float z0 = el.Position.Z - wHe.Z;
                float z1 = el.Position.Z + wHe.Z;
                float botY = el.Position.Y - wHe.Y;

                if (!hasSlabBounds)
                {
                    minX = x0; maxX = x1;
                    minZ = z0; maxZ = z1;
                    lowestSlabBottomY = botY;
                    hasSlabBounds = true;
                }
                else
                {
                    if (x0 < minX) minX = x0;
                    if (x1 > maxX) maxX = x1;
                    if (z0 < minZ) minZ = z0;
                    if (z1 > maxZ) maxZ = z1;
                    if (botY < lowestSlabBottomY) lowestSlabBottomY = botY;
                }
            }

            if (!hasSlabBounds) return false;

            int effectiveStories = storyCount > 0 ? storyCount : Math.Max(1, inferredMaxStory + 1);
            float minFootprintDim = MathF.Max(4.0f, MathF.Min(maxX - minX, maxZ - minZ));
            float tierPitDepth = ComputeFoundationPitDepthM(school, isSteelFrameVariant, effectiveStories, minFootprintDim);
            float emitPitDepth = MathF.Max(0f, buildingBaseY - lowestSlabBottomY);
            float finalPitDepth = MathF.Max(tierPitDepth, emitPitDepth);

            plan = new FoundationPitPlan(
                isRequired: true,
                footprintMinWorld: new Vector3(minX, buildingBaseY - finalPitDepth, minZ),
                footprintMaxWorld: new Vector3(maxX, buildingBaseY - 0.05f, maxZ),
                baseGroundY: buildingBaseY,
                pitDepthM: finalPitDepth,
                marginM: marginM);
            return true;
        }

        /// <summary>IFoundationExcavationService kanonik uygulamasi.</summary>
        public int ExcavateFoundationFootprint(
            IWorldVoxelReader voxelReader,
            Vector3 footprintMinWorld,
            Vector3 footprintMaxWorld,
            float baseGroundY,
            float pitDepthM = ReinforcedConcretePlanEmitter.FoundationPitDepthM,
            float marginM = DefaultPitMarginM)
        {
            if (voxelReader == null || pitDepthM <= 0.01f) return 0;

            Vector3 carveMin = new Vector3(
                footprintMinWorld.X - marginM,
                baseGroundY - pitDepthM,
                footprintMinWorld.Z - marginM);
            Vector3 carveMax = new Vector3(
                footprintMaxWorld.X + marginM,
                baseGroundY - 0.05f,
                footprintMaxWorld.Z + marginM);
            return voxelReader.CarveAxisAlignedBoxAir(carveMin, carveMax);
        }

        /// <summary>
        /// Ortak temel cukuru kazisi girisi (IWorldVoxelReader uzerinden — hem aninda spawn hem canli insa).
        /// </summary>
        public static FoundationExcavationResult ExcavateFoundationPit(
            IWorldVoxelReader? voxelReader,
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            int storyCount = 0,
            float marginM = DefaultPitMarginM)
        {
            if (voxelReader == null ||
                !TryComputeFoundationPitPlan(school, isSteelFrameVariant, elements, buildingBaseY, out FoundationPitPlan plan, storyCount, marginM))
            {
                return new FoundationExcavationResult(false, 0, 0, default);
            }

            int carved = Default.ExcavateFoundationFootprint(
                voxelReader,
                plan.FootprintMinWorld,
                plan.FootprintMaxWorld,
                plan.BaseGroundY,
                plan.PitDepthM,
                plan.MarginM);
            int touchedChunks = voxelReader is WorldChunksVoxelAdapter adapter ? adapter.TouchedChunkCount : (carved > 0 ? 1 : 0);
            return new FoundationExcavationResult(true, carved, touchedChunks, in plan);
        }

        /// <summary>
        /// Ortak temel cukuru kazisi girisi (_worldChunks sozlugu + kirli chunk bildirimi ile).
        /// </summary>
        public static FoundationExcavationResult ExcavateFoundationPit(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            int storyCount = 0,
            float marginM = DefaultPitMarginM,
            Action<int, int>? onChunkTouched = null)
        {
            if (worldChunks == null)
            {
                return new FoundationExcavationResult(false, 0, 0, default);
            }

            var adapter = new WorldChunksVoxelAdapter(worldChunks, onChunkTouched);
            return ExcavateFoundationPit(adapter, school, isSteelFrameVariant, elements, buildingBaseY, storyCount, marginM);
        }

        /// <summary>
        /// Oyuncu FPS insasinda tek bir betonarme radye / temel parcasi yerlestirilirken kendi ayak izini kazar.
        /// </summary>
        public static FoundationExcavationResult ExcavateSingleFootprint(
            Dictionary<(int cx, int cz), uint[]>? worldChunks,
            Vector3 centerWorld,
            Quaternion rotation,
            Vector3 halfExtents,
            float buildingBaseY,
            float pitDepthM = ReinforcedConcretePlanEmitter.FoundationPitDepthM,
            float marginM = DefaultPitMarginM,
            Action<int, int>? onChunkTouched = null)
        {
            if (worldChunks == null || pitDepthM <= 0.01f)
            {
                return new FoundationExcavationResult(false, 0, 0, default);
            }

            StructuralPieceSaveMigration.ComputeRotatedHalfExtents(rotation, halfExtents, out Vector3 wHe);
            Vector3 minW = new Vector3(centerWorld.X - wHe.X, buildingBaseY - pitDepthM, centerWorld.Z - wHe.Z);
            Vector3 maxW = new Vector3(centerWorld.X + wHe.X, buildingBaseY - 0.05f, centerWorld.Z + wHe.Z);
            var plan = new FoundationPitPlan(true, minW, maxW, buildingBaseY, pitDepthM, marginM);
            var adapter = new WorldChunksVoxelAdapter(worldChunks, onChunkTouched);
            int carved = Default.ExcavateFoundationFootprint(adapter, minW, maxW, buildingBaseY, pitDepthM, marginM);
            return new FoundationExcavationResult(true, carved, adapter.TouchedChunkCount, in plan);
        }

        /// <summary>
        /// Hem aninda spawn hem adim-adim canli insa icin TEK asama filtre kurali (R2.2B derinlik korumasi dahil).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldSpawnEmitAtStage(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            in PlanElementEmit el,
            float buildingBaseY)
        {
            if (stage < 3) return false;
            bool allowed = SchoolStagingStageFilter.ShouldSpawnElementAtStage(school, isSteelFrameVariant, stage, in el, buildingBaseY);
            if (allowed && stage == 3 && el.StoryIndex > 0 &&
                (el.Kind == PlanElementKind.RebarCage ||
                 el.Kind == PlanElementKind.ConcreteColumn ||
                 el.Kind == PlanElementKind.SteelHColumn ||
                 el.Kind == PlanElementKind.FormworkPanel ||
                 el.Kind == PlanElementKind.MasonryPier))
            {
                return false;
            }
            return allowed;
        }

        /// <summary>
        /// Canli insa icin kesin alttan-uste &amp; yapisal oncelikli siralama:
        /// Kat -> Temel -> Donati/Kalip -> Kolon/Direk -> Kiris/Tabliye -> Duvar/Tugla -> Cati -> Y.
        /// </summary>
        public static void SortEmitsBottomUp(List<PlanElementEmit> emits)
        {
            if (emits == null || emits.Count <= 1) return;
            emits.Sort(CompareEmitsBottomUp);
        }

        public static int CompareEmitsBottomUp(PlanElementEmit a, PlanElementEmit b)
        {
            int storyCmp = a.StoryIndex.CompareTo(b.StoryIndex);
            if (storyCmp != 0) return storyCmp;

            int roleCmp = GetBuildOrderRank(a.Kind).CompareTo(GetBuildOrderRank(b.Kind));
            if (roleCmp != 0) return roleCmp;

            return a.Position.Y.CompareTo(b.Position.Y);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int GetBuildOrderRank(PlanElementKind k) => k switch
        {
            PlanElementKind.ConcreteFoundationSlab => 0,
            PlanElementKind.RebarCage or PlanElementKind.FormworkPanel => 1,
            PlanElementKind.ConcreteColumn or PlanElementKind.SteelHColumn or PlanElementKind.Post or PlanElementKind.MasonryPier => 2,
            PlanElementKind.FloorBeam or PlanElementKind.RidgeOrTieBeam or PlanElementKind.ConcreteSlabDeck or PlanElementKind.FloorPlank or PlanElementKind.SteelXBrace => 3,
            PlanElementKind.WallLog or PlanElementKind.MasonryWallBlock => 4,
            _ => 5
        };

        /// <summary>
        /// Kanonik zemin ankraji (Flags &amp; 2) kurali — hem aninda spawn hem adim-adim canli insada birebir ayni.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldPieceBeGroundAnchored(
            BuildingSchoolPlanKind school,
            in PlanElementEmit el,
            float buildingBaseY,
            Vector3 worldHalfExtents)
        {
            float bottomY = el.Position.Y - worldHalfExtents.Y;
            bool isAtGroundBase = el.StoryIndex == 0 && bottomY <= buildingBaseY + 0.25f;
            return el.Kind switch
            {
                PlanElementKind.Post => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.ConcreteColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.SteelHColumn => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.ConcreteFoundationSlab => isAtGroundBase || (el.StoryIndex == 0 && el.IsGrounded),
                PlanElementKind.MasonryPier => el.StoryIndex == 0 && (el.IsGrounded || isAtGroundBase),
                PlanElementKind.MasonryWallBlock => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.StoneMasonry,
                PlanElementKind.WallLog => isAtGroundBase && el.IsGrounded && school == BuildingSchoolPlanKind.LogCabinNotched,
                _ => false
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberJoineryKind ResolveDefaultJoinery(BuildingSchoolPlanKind school, bool isSteelFrameVariant)
            => school switch
            {
                BuildingSchoolPlanKind.ReinforcedConcrete when isSteelFrameVariant => TimberJoineryKind.SteelTorqueBolt,
                BuildingSchoolPlanKind.ReinforcedConcrete => TimberJoineryKind.ConcreteMonolithicPour,
                BuildingSchoolPlanKind.StoneMasonry => TimberJoineryKind.MortarBonded,
                BuildingSchoolPlanKind.LogCabinNotched => TimberJoineryKind.SaddleNotch,
                _ => TimberJoineryKind.IronNailed
            };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberJoineryKind ResolvePieceJoinery(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            RigidTimberPieceKind kind)
            => kind switch
            {
                RigidTimberPieceKind.SteelHBeam or RigidTimberPieceKind.SteelDeck or RigidTimberPieceKind.ShoringProp => TimberJoineryKind.SteelTorqueBolt,
                RigidTimberPieceKind.ConcreteElement => TimberJoineryKind.ConcreteMonolithicPour,
                RigidTimberPieceKind.MasonryBlock or RigidTimberPieceKind.ArchVoussoir or RigidTimberPieceKind.ArchKeystone => TimberJoineryKind.MortarBonded,
                _ => ResolveDefaultJoinery(school, isSteelFrameVariant)
            };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberJoineryKind ResolvePieceJoinery(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            StructuralPieceKind kind)
            => ResolvePieceJoinery(school, isSteelFrameVariant, StructuralPieceSaveMigration.ToRigidTimberPieceKind(kind));

        /// <summary>
        /// Ayrik pahli kagir/tugla geometrisi kullanilip kullanilmayacagini belirler (Bug #5a — MasonryBrickMeshBuilder).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool ShouldUseBeveledBrickGeometry(StructuralPieceKind kind, byte materialId)
            => MasonryBrickMeshBuilder.ShouldEmitDiscreteBeveledBrick(kind, structuralMetaFlags: 0)
               && (materialId == MaterialIdCatalog.FiredClayBrick || materialId == MaterialIdCatalog.CutAshlarStone);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ResolveBoxGeometryShapeKind(StructuralPieceKind kind, bool isCylinder)
            => isCylinder ? (byte)0 : MasonryBrickMeshBuilder.ResolveBoxGeometryShapeKind(kind);

        /// <summary>
        /// PlanElementEmit -&gt; tam ResolvedSchoolPieceSpec cozumleyici (StructuralPieceKind kayipsiz + LegacyRigidKind uyumlu).
        /// </summary>
        public static ResolvedSchoolPieceSpec ResolvePieceSpec(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            in PlanElementEmit el,
            float buildingBaseY)
        {
            StructuralPieceKind sKind = StructuralPieceSaveMigration.FromPlanElementEmit(in el, school, isSteelFrameVariant);
            ResolveLegacyMaterialAndRole(
                school, isSteelFrameVariant, in el,
                out RigidTimberPieceKind rKind, out byte matId, out StructuralElementRole role,
                out MortarType mortar, out float cure01, out TemporarySupportFlags tempFlags, out bool isCyl);

            Vector3 safeHe = new Vector3(
                MathF.Max(0.025f, el.HalfExtents.X),
                MathF.Max(0.025f, el.HalfExtents.Y),
                MathF.Max(0.025f, el.HalfExtents.Z));
            if (el.HalfExtents.LengthSquared() < 1e-6f)
            {
                float rad = MathF.Max(0.06f, el.DiameterM * 0.5f);
                safeHe = new Vector3(rad, MathF.Max(0.10f, el.LengthM * 0.5f), rad);
            }

            float lenM = MathF.Max(0.10f, el.LengthM > 0.05f ? el.LengthM : MathF.Max(safeHe.X, MathF.Max(safeHe.Y, safeHe.Z)) * 2f);
            float diamM = MathF.Max(0.08f, el.DiameterM > 0.04f ? el.DiameterM : MathF.Min(safeHe.X, safeHe.Z) * 2f);
            if (isCyl)
            {
                safeHe = new Vector3(diamM * 0.5f, lenM * 0.5f, diamM * 0.5f);
            }

            StructuralPieceSaveMigration.ComputeRotatedHalfExtents(el.Rotation, safeHe, out Vector3 worldHe);
            bool grounded = ShouldPieceBeGroundAnchored(school, in el, buildingBaseY, worldHe);
            TimberJoineryKind joinery = ResolvePieceJoinery(school, isSteelFrameVariant, rKind);
            bool beveledBrick = ShouldUseBeveledBrickGeometry(sKind, matId);
            byte boxShapeKind = ResolveBoxGeometryShapeKind(sKind, isCyl);

            return new ResolvedSchoolPieceSpec(
                sKind, rKind, matId, role, mortar, cure01, tempFlags,
                isCyl, beveledBrick, boxShapeKind, safeHe, worldHe, lenM, diamM, grounded, joinery);
        }

        /// <summary>
        /// Aninda (staged) insa hatti icin belirli asamadaki tum yerlestirilecek parcalari deterministik olarak planlar.
        /// </summary>
        public static int BuildStagedPlacementPlan(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            List<PlannedSchoolPiece> outPlacements)
        {
            outPlacements.Clear();
            if (stage < 3 || elements == null || elements.Count == 0) return 0;

            for (int i = 0; i < elements.Count; i++)
            {
                PlanElementEmit el = elements[i];
                if (!ShouldSpawnEmitAtStage(school, isSteelFrameVariant, stage, in el, buildingBaseY)) continue;
                ResolvedSchoolPieceSpec spec = ResolvePieceSpec(school, isSteelFrameVariant, in el, buildingBaseY);
                outPlacements.Add(new PlannedSchoolPiece(i, el.StoryIndex, el.Position, el.Rotation, in spec));
            }
            return outPlacements.Count;
        }

        /// <summary>
        /// Adim-adim (incremental) canli insa hatti icin 3..maxStage boyunca parca gruplarini sirali olarak planlar.
        /// </summary>
        public static int BuildIncrementalPlacementPlan(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int maxStage,
            IReadOnlyList<PlanElementEmit>? elements,
            float buildingBaseY,
            List<PlannedSchoolPiece> outPlacements)
        {
            outPlacements.Clear();
            if (maxStage < 3 || elements == null || elements.Count == 0) return 0;

            var sorted = new List<PlanElementEmit>(elements.Count);
            for (int i = 0; i < elements.Count; i++) sorted.Add(elements[i]);
            SortEmitsBottomUp(sorted);

            bool[] spawned = new bool[sorted.Count];
            for (int st = 3; st <= maxStage; st++)
            {
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (spawned[i]) continue;
                    PlanElementEmit el = sorted[i];
                    if (!ShouldSpawnEmitAtStage(school, isSteelFrameVariant, st, in el, buildingBaseY)) continue;
                    spawned[i] = true;
                    ResolvedSchoolPieceSpec spec = ResolvePieceSpec(school, isSteelFrameVariant, in el, buildingBaseY);
                    outPlacements.Add(new PlannedSchoolPiece(i, el.StoryIndex, el.Position, el.Rotation, in spec));
                }

                // Betonarme Asama 6+: Kurlenme sonrasi gecici ahsap kalip ve teleskopik dikmeler sokulur
                // (Stage1LiveConstructionDemoRunner.OnStripFormworkForStage ile birebir ayni yasam dongusu).
                if (school == BuildingSchoolPlanKind.ReinforcedConcrete && !isSteelFrameVariant && st >= 6)
                {
                    for (int k = outPlacements.Count - 1; k >= 0; k--)
                    {
                        StructuralPieceKind sk = outPlacements[k].Spec.StructuralKind;
                        if (sk == StructuralPieceKind.FormworkPanel || sk == StructuralPieceKind.ShoringProp)
                        {
                            outPlacements.RemoveAt(k);
                        }
                    }
                }
            }
            return outPlacements.Count;
        }

        private static void ResolveLegacyMaterialAndRole(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            in PlanElementEmit el,
            out RigidTimberPieceKind rKind,
            out byte matId,
            out StructuralElementRole role,
            out MortarType mortar,
            out float cure01,
            out TemporarySupportFlags tempFlags,
            out bool isCyl)
        {
            cure01 = 1f;
            tempFlags = TemporarySupportFlags.None;
            mortar = MortarType.None;
            isCyl = false;

            switch (el.Kind)
            {
                case PlanElementKind.MasonryWallBlock:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = school == BuildingSchoolPlanKind.ReinforcedConcrete
                        ? MaterialIdCatalog.FiredClayBrick
                        : MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    return;
                case PlanElementKind.MasonryPier:
                    rKind = RigidTimberPieceKind.MasonryBlock;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.AshlarMasonryWall;
                    mortar = MortarType.Lime;
                    return;
                case PlanElementKind.ArchCenteringFrame:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.WoodenArchCentering;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    return;
                case PlanElementKind.ArchVoussoirStone:
                    rKind = RigidTimberPieceKind.ArchVoussoir;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchVoussoir;
                    mortar = MortarType.Lime;
                    return;
                case PlanElementKind.ArchKeystone:
                    rKind = RigidTimberPieceKind.ArchKeystone;
                    matId = MaterialIdCatalog.CutAshlarStone;
                    role = StructuralElementRole.ArchKeystone;
                    mortar = MortarType.Lime;
                    return;
                case PlanElementKind.ConcreteFoundationSlab:
                case PlanElementKind.ConcreteSlabDeck:
                case PlanElementKind.ConcreteColumn:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = MaterialIdCatalog.CuredReinforcedConcrete;
                    role = StructuralElementRole.TimberRingBeam;
                    mortar = MortarType.PortlandConcrete;
                    tempFlags = TemporarySupportFlags.IsVibratedConcrete;
                    return;
                case PlanElementKind.FormworkPanel:
                    rKind = RigidTimberPieceKind.FormworkPanel;
                    matId = MaterialIdCatalog.FormworkTimberBoard;
                    role = StructuralElementRole.ConcreteColumnFormwork;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    return;
                case PlanElementKind.RebarCage:
                    rKind = RigidTimberPieceKind.ConcreteElement;
                    matId = MaterialIdCatalog.SteelRebarMesh;
                    role = StructuralElementRole.RebarColumnCage;
                    isCyl = true;
                    return;
                case PlanElementKind.ShoringProp:
                    rKind = RigidTimberPieceKind.ShoringProp;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.TelescopicShoringProp;
                    tempFlags = TemporarySupportFlags.TemporarySupport;
                    isCyl = true;
                    return;
                case PlanElementKind.SteelHColumn:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelHBeamColumn;
                    return;
                case PlanElementKind.SteelXBrace:
                    rKind = RigidTimberPieceKind.SteelHBeam;
                    matId = MaterialIdCatalog.Steel;
                    role = StructuralElementRole.SteelXBrace;
                    isCyl = true;
                    return;
                case PlanElementKind.Post:
                    rKind = RigidTimberPieceKind.Post;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.TimberPost;
                    isCyl = true;
                    return;
                case PlanElementKind.WallLog:
                    rKind = RigidTimberPieceKind.Log;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.NotchedWallLog;
                    isCyl = true;
                    return;
                case PlanElementKind.FloorBeam:
                case PlanElementKind.RidgeOrTieBeam:
                    if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
                    {
                        rKind = isSteelFrameVariant ? RigidTimberPieceKind.SteelHBeam : RigidTimberPieceKind.ConcreteElement;
                        matId = isSteelFrameVariant ? MaterialIdCatalog.Steel : MaterialIdCatalog.CuredReinforcedConcrete;
                        role = isSteelFrameVariant ? StructuralElementRole.SteelHBeamColumn : StructuralElementRole.TimberRingBeam;
                        mortar = isSteelFrameVariant ? MortarType.None : MortarType.PortlandConcrete;
                        tempFlags = isSteelFrameVariant ? TemporarySupportFlags.None : TemporarySupportFlags.IsVibratedConcrete;
                    }
                    else
                    {
                        rKind = el.Kind == PlanElementKind.RidgeOrTieBeam ? RigidTimberPieceKind.RidgeBeam : RigidTimberPieceKind.Beam;
                        matId = MaterialIdCatalog.OakWood;
                        role = StructuralElementRole.TimberRingBeam;
                        isCyl = true;
                    }
                    return;
                case PlanElementKind.Rafter:
                    rKind = RigidTimberPieceKind.Rafter;
                    matId = MaterialIdCatalog.OakWood;
                    role = StructuralElementRole.InclinedRoofRafter;
                    isCyl = true;
                    return;
                case PlanElementKind.RoofSheathing:
                    if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
                    {
                        Vector3 roofUp = Vector3.Transform(Vector3.UnitY, el.Rotation);
                        bool isSlopedRoof = el.Stage == PlanBuildStage.Stage4_RaftersAndRoof || MathF.Abs(roofUp.Y) < 0.985f;
                        if (isSlopedRoof)
                        {
                            rKind = isSteelFrameVariant ? RigidTimberPieceKind.SteelDeck : RigidTimberPieceKind.RoofSheathing;
                            matId = isSteelFrameVariant ? MaterialIdCatalog.CorrugatedSteelDeck : MaterialIdCatalog.RoofClayTile;
                            role = isSteelFrameVariant ? StructuralElementRole.CorrugatedMetalDeck : StructuralElementRole.RoofCoveringCourse;
                        }
                        else
                        {
                            rKind = RigidTimberPieceKind.ConcreteElement;
                            matId = isSteelFrameVariant ? MaterialIdCatalog.Steel : MaterialIdCatalog.CuredReinforcedConcrete;
                            role = StructuralElementRole.RoofCoveringCourse;
                            mortar = MortarType.PortlandConcrete;
                        }
                    }
                    else
                    {
                        rKind = RigidTimberPieceKind.RoofSheathing;
                        matId = school == BuildingSchoolPlanKind.StoneMasonry
                            ? MaterialIdCatalog.RoofClayTile
                            : MaterialIdCatalog.TimberShingleRoof;
                        role = StructuralElementRole.RoofCoveringCourse;
                    }
                    return;
                case PlanElementKind.FloorPlank:
                case PlanElementKind.VerticalLadderHatch:
                default:
                    rKind = RigidTimberPieceKind.Plank;
                    matId = MaterialIdCatalog.WoodPlank;
                    role = StructuralElementRole.TimberRingBeam;
                    return;
            }
        }
    }
}
