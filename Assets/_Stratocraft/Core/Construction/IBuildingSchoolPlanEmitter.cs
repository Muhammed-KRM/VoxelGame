#nullable enable
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public enum PlanElementKind : byte
    {
        Post = 0,
        WallLog = 1,
        FloorBeam = 2,
        RidgeOrTieBeam = 3,
        FloorPlank = 4,
        Rafter = 5,
        RoofSheathing = 6,
        VerticalLadderHatch = 7,
        MasonryWallBlock = 8,
        MasonryPier = 9,
        ArchCenteringFrame = 10,
        ArchVoussoirStone = 11,
        ArchKeystone = 12,
        ConcreteFoundationSlab = 13,
        FormworkPanel = 14,
        RebarCage = 15,
        ConcreteColumn = 16,
        ConcreteSlabDeck = 17,
        ShoringProp = 18,
        SteelHColumn = 19,
        SteelXBrace = 20
    }

    public struct PlanElementEmit
    {
        public PlanElementKind Kind;
        public PlanBuildStage Stage;
        public int StoryIndex;
        public int WallBayId;
        public Vector3 Position;
        public Quaternion Rotation;
        public float LengthM;
        public float DiameterM;
        public Vector3 HalfExtents;
        public bool IsGrounded;
        public bool IsBuiltLocked;
    }

    public struct PlanCoverageZoneSpec
    {
        public PlanBuildStage Stage;
        public PlanElementKind ElementKind;
        public Vector3 Center;
        public Quaternion Rotation;
        public Vector3 HalfExtents;
    }

    public struct PlanOpeningEmit
    {
        public int WallBayId;
        public int StoryIndex;
        public Vector3 BaseCenter;
        public Quaternion Rotation;
        public float SpanM;
        public bool IsWindow;
    }

    public struct PlannerMacroVolume
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 HalfExtents;
        public PlanElementKind Kind;
        public PlanBuildStage Stage;
        public int StoryIndex;
        public bool IsCylinder;
    }

    /// <summary>
    /// Ortak plan grafini (HousePlanGraph veya ModularBuildingPlanGraph) ilgili yapi ekolunun
    /// fiziksel parcalarina, izometrik makro hacimlerine ve insa bagimlilik DAG dugumlerine ceviren arayuz.
    /// Ilk tam gerceklestirim: PostAndFillLogCabinEmitter (Sutunlu Kutuk Ev).
    /// </summary>
    public interface IBuildingSchoolPlanEmitter
    {
        BuildingSchoolPlanKind School { get; }

        void Emit(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings);

        void EmitModular(
            ModularBuildingPlanGraph graph,
            ModularRoofFramingSolver roofSolver,
            ModularRoofFramingResult roofResult,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings,
            List<PlannerMacroVolume> outMacroVolumes,
            List<StructuredPlanEmit> outDagEmits,
            List<DagEdgePair> outDagEdges);
    }
}
