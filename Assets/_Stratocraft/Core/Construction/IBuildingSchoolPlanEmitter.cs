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
        RoofSheathing = 6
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

    /// <summary>
    /// Ortak cokgen plan grafini (HousePlanGraph) ilgili yapi ekolunun fiziksel parcalarina ceviren arayuz.
    /// Ilk tam gerceklestirim: PostAndFillLogCabinEmitter (Sutunlu Kutuk Ev).
    /// Sonraki adimlarda Yigma Kutuk, Tas ve Beton ekolleri bu arayuzle hizla baglanacaktir.
    /// </summary>
    public interface IBuildingSchoolPlanEmitter
    {
        BuildingSchoolPlanKind School { get; }

        void Emit(
            HousePlanGraph graph,
            List<PlanElementEmit> outElements,
            List<PlanCoverageZoneSpec> outCoverageZones,
            List<PlanOpeningEmit> outOpenings);
    }
}
