#nullable enable

namespace Stratocraft.Core.Construction
{
    /// <summary>
    /// [F2] Coklu yapi ekolu icin saf 1..10 asama filtreleyicisi (0-GC, Unity bagimsiz).
    /// Her bina turunun gercekci insa sirasini korur (orn. Betonarme'de tugla dolgu En Son Asama 6'da konur).
    /// </summary>
    public static class SchoolStagingStageFilter
    {
        public static bool IsTemporarySupportElement(PlanElementKind kind)
            => kind == PlanElementKind.FormworkPanel
            || kind == PlanElementKind.ShoringProp
            || kind == PlanElementKind.ArchCenteringFrame;

        public static bool ShouldApplyPlasterAtStage(int stage) => stage >= 9;

        public static bool ShouldApplyPaintAtStage(int stage) => stage >= 10;

        public static bool ShouldSpawnElementAtStage(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            in PlanElementEmit el,
            float buildingBaseY)
        {
            if (stage < 3) return false;

            if (stage >= 7)
            {
                return !IsTemporarySupportElement(el.Kind);
            }

            if (school == BuildingSchoolPlanKind.LogCabinNotched)
            {
                return stage switch
                {
                    3 => el.Kind == PlanElementKind.WallLog
                        && el.StoryIndex == 0
                        && (el.Position.Y - buildingBaseY) <= 0.65f,
                    4 => el.Kind == PlanElementKind.WallLog
                        || el.Kind == PlanElementKind.Post,
                    5 => el.Kind == PlanElementKind.WallLog
                        || el.Kind == PlanElementKind.Post
                        || el.Kind == PlanElementKind.FloorBeam
                        || el.Kind == PlanElementKind.RidgeOrTieBeam
                        || el.Kind == PlanElementKind.Rafter,
                    _ => el.Kind != PlanElementKind.RoofSheathing
                };
            }

            if (school == BuildingSchoolPlanKind.StoneMasonry)
            {
                return stage switch
                {
                    3 => el.Kind == PlanElementKind.MasonryPier
                        || (el.Kind == PlanElementKind.MasonryWallBlock
                            && el.StoryIndex == 0
                            && (el.Position.Y - buildingBaseY) <= 0.65f),
                    4 => el.Kind == PlanElementKind.MasonryWallBlock
                        || el.Kind == PlanElementKind.MasonryPier
                        || el.Kind == PlanElementKind.ArchCenteringFrame
                        || el.Kind == PlanElementKind.ArchVoussoirStone
                        || el.Kind == PlanElementKind.ArchKeystone,
                    5 => el.Kind == PlanElementKind.MasonryWallBlock
                        || el.Kind == PlanElementKind.MasonryPier
                        || el.Kind == PlanElementKind.ArchVoussoirStone
                        || el.Kind == PlanElementKind.ArchKeystone
                        || el.Kind == PlanElementKind.FloorBeam
                        || el.Kind == PlanElementKind.RidgeOrTieBeam
                        || el.Kind == PlanElementKind.Rafter
                        || el.Kind == PlanElementKind.Post,
                    _ => el.Kind != PlanElementKind.ArchCenteringFrame
                        && el.Kind != PlanElementKind.RoofSheathing
                };
            }

            if (school == BuildingSchoolPlanKind.ReinforcedConcrete)
            {
                if (!isSteelFrameVariant)
                {
                    // Betonarme (DOK3): Radye+Kolon+Kalip (3) -> Kiris+Dikme+Doseme Kalip/Donati (4) -> Tabliye+Teras (5) -> Kalip Sok & Tugla Or + Merdiven (6)
                    return stage switch
                    {
                        3 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                            || el.Kind == PlanElementKind.ConcreteColumn
                            || ((el.Kind == PlanElementKind.FormworkPanel || el.Kind == PlanElementKind.RebarCage)
                                && el.Stage == PlanBuildStage.Stage1_Posts),
                        4 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                            || el.Kind == PlanElementKind.ConcreteColumn
                            || el.Kind == PlanElementKind.FloorBeam
                            || el.Kind == PlanElementKind.RidgeOrTieBeam
                            || el.Kind == PlanElementKind.ShoringProp
                            || ((el.Kind == PlanElementKind.FormworkPanel || el.Kind == PlanElementKind.RebarCage)
                                && el.Stage <= PlanBuildStage.Stage3_BeamsAndFloor),
                        5 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                            || el.Kind == PlanElementKind.FormworkPanel
                            || el.Kind == PlanElementKind.RebarCage
                            || el.Kind == PlanElementKind.ConcreteColumn
                            || el.Kind == PlanElementKind.FloorBeam
                            || el.Kind == PlanElementKind.RidgeOrTieBeam
                            || el.Kind == PlanElementKind.ShoringProp
                            || el.Kind == PlanElementKind.ConcreteSlabDeck
                            || el.Kind == PlanElementKind.FloorPlank
                            || el.Kind == PlanElementKind.Rafter
                            || el.Kind == PlanElementKind.RoofSheathing,
                        _ => !IsTemporarySupportElement(el.Kind)
                    };
                }

                // Celik Iskelet: Ankraj+H-Kolon (3) -> Kiris+X-Capraz (4) -> Trapez Tabliye+Teras (5) -> Merdiven+Cephe Dolgu (6)
                return stage switch
                {
                    3 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                        || el.Kind == PlanElementKind.SteelHColumn
                        || el.Kind == PlanElementKind.RebarCage,
                    4 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                        || el.Kind == PlanElementKind.SteelHColumn
                        || el.Kind == PlanElementKind.RebarCage
                        || el.Kind == PlanElementKind.FloorBeam
                        || el.Kind == PlanElementKind.RidgeOrTieBeam
                        || el.Kind == PlanElementKind.SteelXBrace,
                    5 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                        || el.Kind == PlanElementKind.SteelHColumn
                        || el.Kind == PlanElementKind.RebarCage
                        || el.Kind == PlanElementKind.FloorBeam
                        || el.Kind == PlanElementKind.RidgeOrTieBeam
                        || el.Kind == PlanElementKind.SteelXBrace
                        || el.Kind == PlanElementKind.ConcreteSlabDeck
                        || el.Kind == PlanElementKind.FloorPlank
                        || el.Kind == PlanElementKind.Rafter
                        || el.Kind == PlanElementKind.RoofSheathing,
                    _ => !IsTemporarySupportElement(el.Kind)
                };
            }

            // Fallback: LogPostAndFill
            return stage switch
            {
                3 => el.Kind == PlanElementKind.Post,
                4 => el.Kind == PlanElementKind.Post || el.Kind == PlanElementKind.WallLog,
                5 => el.Kind == PlanElementKind.Post
                    || el.Kind == PlanElementKind.WallLog
                    || el.Kind == PlanElementKind.FloorBeam
                    || el.Kind == PlanElementKind.RidgeOrTieBeam
                    || el.Kind == PlanElementKind.Rafter,
                _ => el.Kind != PlanElementKind.RoofSheathing
            };
        }
    }
}
