#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Contracts.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Save/Load v6 (RigidTimberPieceKind 0..18) -&gt; v7 (StructuralPieceKind 0..27 acik roller)
    /// kayipsiz gecis ve PlanElementKind / BlueprintPieceKind cift-yonlu deterministik donusum katmani (DOK4 §7.1).
    /// </summary>
    public static class StructuralPieceSaveMigration
    {
        /// <summary>
        /// Save/Load v6 (byte 0..18) kaydini kayipsiz olarak StructuralPieceKind (0..27) kimligine yukseltir.
        /// 0..14 ve 16..18 (TimberBrace = 5 dahil) birebir korunur; ConcreteElementLegacy (15) ise
        /// malzeme/rol ve gercek dunya yarim boyutlarindan acik 21..25 rollerine ayrilir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static StructuralPieceKind UpgradeFromSaveV6(
            byte rawKindByte,
            Vector3 worldHalfExtents,
            bool isGrounded,
            byte materialId = 0,
            byte structuralRoleByte = 0)
        {
            if (rawKindByte <= (byte)StructuralPieceKind.DoorOrWindowFrame &&
                rawKindByte != (byte)StructuralPieceKind.ConcreteElementLegacy)
            {
                if (rawKindByte == (byte)StructuralPieceKind.SteelHColumn &&
                    structuralRoleByte == (byte)StructuralElementRole.SteelXBrace)
                {
                    return StructuralPieceKind.SteelXBrace;
                }
                if (rawKindByte == (byte)StructuralPieceKind.FormworkPanel &&
                    structuralRoleByte == (byte)StructuralElementRole.WoodenArchCentering)
                {
                    return StructuralPieceKind.ArchCenteringFrame;
                }
                if (rawKindByte == (byte)StructuralPieceKind.MasonryWallBlock &&
                    structuralRoleByte is (byte)StructuralElementRole.ExteriorButtressPier or (byte)StructuralElementRole.MonolithicColumnShaft)
                {
                    return StructuralPieceKind.MasonryPier;
                }
                return (StructuralPieceKind)rawKindByte;
            }

            if (rawKindByte == (byte)StructuralPieceKind.ConcreteElementLegacy)
            {
                if (materialId == MaterialIdCatalog.SteelRebarMesh ||
                    structuralRoleByte is (byte)StructuralElementRole.RebarColumnCage or (byte)StructuralElementRole.RebarFoundationCage)
                {
                    return StructuralPieceKind.RebarCage;
                }
                return StructuralPieceKindCodec.UpgradeLegacyConcreteRole(worldHalfExtents, isGrounded);
            }

            return StructuralPieceKind.None;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static StructuralPieceKind ResolvePieceStructuralKind(
            in RigidStructurePiece piece,
            byte materialId = 0,
            byte structuralRoleByte = 0)
        {
            ComputePieceWorldHalfExtents(in piece, out Vector3 worldHe);
            bool isGrounded = (piece.Flags & RigidStructurePiece.FlagGroundedAnchor) != 0;
            return UpgradeFromSaveV6((byte)piece.Kind, worldHe, isGrounded, materialId, structuralRoleByte);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static RigidTimberPieceKind ToRigidTimberPieceKind(StructuralPieceKind kind)
            => (RigidTimberPieceKind)StructuralPieceKindCodec.ToLegacyRigidKindByte(kind);

        /// <summary>
        /// PlanElementEmit -&gt; StructuralPieceKind dogrudan kayipsiz ceviri (6'li BlueprintPieceKind darbogazini tamamen asar!).
        /// Ust kat ConcreteSlabDeck ASLA SteelDeck olmaz!
        /// </summary>
        public static StructuralPieceKind FromPlanElementEmit(
            in PlanElementEmit emit,
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant = false)
        {
            ComputeRotatedHalfExtents(emit.Rotation, emit.HalfExtents, out Vector3 worldHe);
            return emit.Kind switch
            {
                PlanElementKind.Post => school switch
                {
                    BuildingSchoolPlanKind.ReinforcedConcrete => isSteelFrameVariant
                        ? StructuralPieceKind.SteelHColumn
                        : StructuralPieceKind.ConcreteColumn,
                    BuildingSchoolPlanKind.StoneMasonry => StructuralPieceKind.MasonryPier,
                    _ => StructuralPieceKind.TimberPost
                },
                PlanElementKind.WallLog => school is BuildingSchoolPlanKind.StoneMasonry or BuildingSchoolPlanKind.ReinforcedConcrete
                    ? StructuralPieceKind.MasonryWallBlock
                    : StructuralPieceKind.TimberLog,
                PlanElementKind.FloorBeam => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? (isSteelFrameVariant ? StructuralPieceKind.SteelHColumn : StructuralPieceKind.ConcreteBeam)
                    : StructuralPieceKind.TimberBeam,
                PlanElementKind.RidgeOrTieBeam => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? (isSteelFrameVariant ? StructuralPieceKind.SteelHColumn : StructuralPieceKind.ConcreteBeam)
                    : (emit.DiameterM > 0f && emit.DiameterM <= 0.24f
                        ? StructuralPieceKind.TimberTieBeam
                        : StructuralPieceKind.TimberRidgeBeam),
                PlanElementKind.FloorPlank => school == BuildingSchoolPlanKind.ReinforcedConcrete
                    ? (isSteelFrameVariant ? StructuralPieceKind.SteelDeck : StructuralPieceKind.ConcreteSlabDeck)
                    : StructuralPieceKind.TimberPlankDeck,
                PlanElementKind.Rafter => StructuralPieceKind.TimberRafter,
                PlanElementKind.RoofSheathing => StructuralPieceKind.RoofSheathing,
                PlanElementKind.VerticalLadderHatch => StructuralPieceKind.VerticalLadderHatch,
                PlanElementKind.MasonryWallBlock => StructuralPieceKind.MasonryWallBlock,
                PlanElementKind.MasonryPier => StructuralPieceKind.MasonryPier,
                PlanElementKind.ArchCenteringFrame => StructuralPieceKind.ArchCenteringFrame,
                PlanElementKind.ArchVoussoirStone => StructuralPieceKind.ArchVoussoirStone,
                PlanElementKind.ArchKeystone => StructuralPieceKind.ArchKeystone,
                PlanElementKind.ConcreteFoundationSlab => StructuralPieceKindCodec.UpgradeLegacyConcreteRole(worldHe, isGrounded: true),
                PlanElementKind.FormworkPanel => StructuralPieceKind.FormworkPanel,
                PlanElementKind.RebarCage => StructuralPieceKind.RebarCage,
                PlanElementKind.ConcreteColumn => isSteelFrameVariant
                    ? StructuralPieceKind.SteelHColumn
                    : StructuralPieceKind.ConcreteColumn,
                PlanElementKind.ConcreteSlabDeck => isSteelFrameVariant
                    ? StructuralPieceKind.SteelDeck
                    : StructuralPieceKind.ConcreteSlabDeck,
                PlanElementKind.ShoringProp => StructuralPieceKind.ShoringProp,
                PlanElementKind.SteelHColumn => StructuralPieceKind.SteelHColumn,
                PlanElementKind.SteelXBrace => StructuralPieceKind.SteelXBrace,
                _ => StructuralPieceKind.TimberLog
            };
        }

        /// <summary>
        /// StructuralPieceKind (0..27) -&gt; BlueprintPieceKind eslemesi:
        /// Eski kayipli '_ =&gt; WallLog' ezmesini kaldirir; kolonlar Post, kirisler/caprazlar FloorBeam,
        /// radye/betonarme/celik dosemeler ve merdiven kapaklari FloorDeck, kemer taslari RidgeOrTieBeam olur.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static BlueprintPieceKind ToBlueprintPieceKind(StructuralPieceKind kind) => kind switch
        {
            StructuralPieceKind.TimberPost or
            StructuralPieceKind.MasonryPier or
            StructuralPieceKind.ShoringProp or
            StructuralPieceKind.ConcreteColumn or
            StructuralPieceKind.SteelHColumn => BlueprintPieceKind.Post,

            StructuralPieceKind.TimberBeam or
            StructuralPieceKind.TimberBrace or
            StructuralPieceKind.ConcreteBeam or
            StructuralPieceKind.SteelXBrace or
            StructuralPieceKind.ArchCenteringFrame or
            StructuralPieceKind.DoorOrWindowFrame => BlueprintPieceKind.FloorBeam,

            StructuralPieceKind.TimberPlankDeck or
            StructuralPieceKind.SteelDeck or
            StructuralPieceKind.VerticalLadderHatch or
            StructuralPieceKind.ConcreteFoundationSlab or
            StructuralPieceKind.ConcreteSlabDeck => BlueprintPieceKind.FloorDeck,

            StructuralPieceKind.TimberRafter or
            StructuralPieceKind.RoofSheathing => BlueprintPieceKind.RoofSlope,

            StructuralPieceKind.TimberTieBeam or
            StructuralPieceKind.TimberRidgeBeam or
            StructuralPieceKind.ArchVoussoirStone or
            StructuralPieceKind.ArchKeystone => BlueprintPieceKind.RidgeOrTieBeam,

            StructuralPieceKind.TimberLog or
            StructuralPieceKind.MasonryWallBlock or
            StructuralPieceKind.FormworkPanel or
            StructuralPieceKind.RebarCage or
            StructuralPieceKind.ConcreteStemWall or
            StructuralPieceKind.ConcreteElementLegacy => BlueprintPieceKind.WallLog,

            _ => BlueprintPieceKind.WallLog
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputePieceWorldHalfExtents(in RigidStructurePiece p, out Vector3 worldHe)
        {
            ComputeRotatedHalfExtents(p.Rotation, p.HalfExtents, out worldHe);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeRotatedHalfExtents(Quaternion rotation, Vector3 localHe, out Vector3 worldHe)
        {
            Quaternion q = rotation.LengthSquared() > 1e-8f ? Quaternion.Normalize(rotation) : Quaternion.Identity;
            Vector3 ax = Vector3.Transform(Vector3.UnitX, q);
            Vector3 ay = Vector3.Transform(Vector3.UnitY, q);
            Vector3 az = Vector3.Transform(Vector3.UnitZ, q);
            float hx = MathF.Max(0.01f, MathF.Abs(localHe.X));
            float hy = MathF.Max(0.01f, MathF.Abs(localHe.Y));
            float hz = MathF.Max(0.01f, MathF.Abs(localHe.Z));
            worldHe = new Vector3(
                MathF.Abs(ax.X) * hx + MathF.Abs(ay.X) * hy + MathF.Abs(az.X) * hz,
                MathF.Abs(ax.Y) * hx + MathF.Abs(ay.Y) * hy + MathF.Abs(az.Y) * hz,
                MathF.Abs(ax.Z) * hx + MathF.Abs(ay.Z) * hy + MathF.Abs(az.Z) * hz);
        }
    }
}
