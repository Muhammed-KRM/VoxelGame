#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.Contracts.Construction
{
    /// <summary>
    /// PlanElementKind (21) -&gt; BlueprintPieceKind (6) -&gt; RigidTimberPieceKind (19) uclu kayipli cevirisini
    /// kalici olarak bitiren TEK kanonik yapi elemani turu (DOK4 §7.1).
    /// 0..18 byte degerleri eski RigidTimberPieceKind (Save/Load v6) ile BIREBIR geriye uyumludur!
    /// 19..27 degerleri Save/Load v7 acik rolleridir (boyut oranindan kor tahmin YOK).
    /// </summary>
    public enum StructuralPieceKind : byte
    {
        // --- Save/Load v6 birebir uyumlu (0..18 == eski RigidTimberPieceKind) ---
        TimberLog = 0,
        TimberPost = 1,
        TimberBeam = 2,
        TimberPlankDeck = 3,
        TimberRafter = 4,
        TimberBrace = 5,                // Eski RigidTimberPieceKind.Brace = 5 korunur!
        TimberTieBeam = 6,
        TimberRidgeBeam = 7,
        RoofSheathing = 8,
        MasonryWallBlock = 9,           // Eski MasonryBlock = 9
        ArchVoussoirStone = 10,         // Eski ArchVoussoir = 10
        ArchKeystone = 11,
        FormworkPanel = 12,
        ShoringProp = 13,
        RebarCage = 14,
        ConcreteElementLegacy = 15,     // v6 kayitlarindan okununca StructuralPieceSaveMigration ile 21..25'e ayrilir
        SteelHColumn = 16,              // Eski SteelHBeam = 16
        SteelDeck = 17,
        VerticalLadderHatch = 18,       // Eski LadderRungFrame = 18

        // --- Save/Load v7 acik betonarme / kagir / celik rolleri (19..27) ---
        MasonryPier = 19,
        ArchCenteringFrame = 20,
        ConcreteFoundationSlab = 21,    // Radye temel (-1.60..-1.10m) — daima voxel-direct taban kontrolu!
        ConcreteStemWall = 22,          // 1.10m cevre temel perdesi — acik kimlik!
        ConcreteColumn = 23,
        ConcreteBeam = 24,
        ConcreteSlabDeck = 25,          // Ust kat betonarme doseme — asla SteelDeck olmaz!
        SteelXBrace = 26,
        DoorOrWindowFrame = 27,
        None = 255
    }

    /// <summary>
    /// Bayat PhysX MeshCollider raycast yerine dogrudan 3B voksel dizisi (_worldChunks) okuyan saf sozlesme (noEngineReferences: true).
    /// </summary>
    public interface IWorldVoxelReader
    {
        bool TrySampleSolidMaterialAt(Vector3 worldPos, out byte materialId);
        bool TryTraceDownwardSolidVoxel(Vector3 startWorldPos, float maxDepthM, out float solidSurfaceY, out byte materialId);
        int CarveAxisAlignedBoxAir(Vector3 minWorld, Vector3 maxWorld);
    }

    /// <summary>
    /// Voxel-direct taban destek taramasi sonucu (0-GC readonly struct).
    /// </summary>
    public readonly struct GroundSupportProbeResult
    {
        public readonly int SampledPoints;
        public readonly int SupportedSolidPoints;
        public readonly float SupportRatio01;
        public readonly bool IsUndermined;

        public GroundSupportProbeResult(int sampledPoints, int supportedSolidPoints, float minSolidRatio = 0.25f)
        {
            SampledPoints = sampledPoints;
            SupportedSolidPoints = supportedSolidPoints;
            SupportRatio01 = sampledPoints > 0 ? (float)supportedSolidPoints / sampledPoints : 0f;
            IsUndermined = sampledPoints <= 0 || SupportRatio01 < minSolidRatio;
        }
    }

    /// <summary>
    /// Hem aninda (staged) hem adim-adim (incremental) insa hatlarinin paylastigi tek temel kazisi sozlesmesi.
    /// </summary>
    public interface IFoundationExcavationService
    {
        int ExcavateFoundationFootprint(
            IWorldVoxelReader voxelReader,
            Vector3 footprintMinWorld,
            Vector3 footprintMaxWorld,
            float baseGroundY,
            float pitDepthM = 1.60f,
            float marginM = 0.35f);
    }

    /// <summary>
    /// Motor-bagimsiz (noEngineReferences: true) StructuralPieceKind siniflandirma ve geriye uyumlu byte donusum yardimcisi.
    /// </summary>
    public static class StructuralPieceKindCodec
    {
        public static byte ToLegacyRigidKindByte(StructuralPieceKind kind) => kind switch
        {
            <= StructuralPieceKind.VerticalLadderHatch => (byte)kind,
            StructuralPieceKind.MasonryPier => (byte)StructuralPieceKind.MasonryWallBlock,
            StructuralPieceKind.ArchCenteringFrame => (byte)StructuralPieceKind.FormworkPanel,
            StructuralPieceKind.ConcreteFoundationSlab => (byte)StructuralPieceKind.ConcreteElementLegacy,
            StructuralPieceKind.ConcreteStemWall => (byte)StructuralPieceKind.ConcreteElementLegacy,
            StructuralPieceKind.ConcreteColumn => (byte)StructuralPieceKind.ConcreteElementLegacy,
            StructuralPieceKind.ConcreteBeam => (byte)StructuralPieceKind.ConcreteElementLegacy,
            StructuralPieceKind.ConcreteSlabDeck => (byte)StructuralPieceKind.ConcreteElementLegacy,
            StructuralPieceKind.SteelXBrace => (byte)StructuralPieceKind.SteelHColumn,
            StructuralPieceKind.DoorOrWindowFrame => (byte)StructuralPieceKind.TimberBeam,
            _ => (byte)StructuralPieceKind.TimberLog
        };

        public static bool IsConcreteKind(StructuralPieceKind kind) => kind is
            StructuralPieceKind.ConcreteElementLegacy or
            StructuralPieceKind.ConcreteFoundationSlab or
            StructuralPieceKind.ConcreteStemWall or
            StructuralPieceKind.ConcreteColumn or
            StructuralPieceKind.ConcreteBeam or
            StructuralPieceKind.ConcreteSlabDeck;

        public static StructuralPieceKind UpgradeLegacyConcreteRole(Vector3 worldHalfExtents, bool isGrounded)
        {
            float minHoriz = MathF.Min(worldHalfExtents.X, worldHalfExtents.Z);
            float maxHoriz = MathF.Max(worldHalfExtents.X, worldHalfExtents.Z);
            if (worldHalfExtents.Y <= minHoriz * 0.45f)
            {
                return isGrounded
                    ? StructuralPieceKind.ConcreteFoundationSlab
                    : StructuralPieceKind.ConcreteSlabDeck;
            }
            if (worldHalfExtents.Y >= maxHoriz * 1.40f)
            {
                return StructuralPieceKind.ConcreteColumn;
            }
            return isGrounded
                ? StructuralPieceKind.ConcreteStemWall
                : StructuralPieceKind.ConcreteBeam;
        }
    }
}
