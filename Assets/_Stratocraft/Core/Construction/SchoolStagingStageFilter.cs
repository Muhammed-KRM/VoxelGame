#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Core.Construction
{
    public readonly struct SchoolStageFilterStats
    {
        public readonly int TotalEmits;
        public readonly int AcceptedCount;
        public readonly int RejectedUpperStoryCount;
        public readonly int AcceptedUpperStoryCount;
        public readonly int AcceptedRebarCount;
        public readonly int AcceptedColumnCount;
        public readonly int AcceptedTempSupportCount;
        public readonly int AcceptedSlabCount;
        public readonly int AcceptedBeamCount;
        public readonly int AcceptedWallCount;
        public readonly int AcceptedBraceCount;

        public SchoolStageFilterStats(
            int totalEmits,
            int acceptedCount,
            int rejectedUpperStoryCount,
            int acceptedUpperStoryCount,
            int acceptedRebarCount,
            int acceptedColumnCount,
            int acceptedTempSupportCount,
            int acceptedSlabCount,
            int acceptedBeamCount,
            int acceptedWallCount,
            int acceptedBraceCount)
        {
            TotalEmits = totalEmits;
            AcceptedCount = acceptedCount;
            RejectedUpperStoryCount = rejectedUpperStoryCount;
            AcceptedUpperStoryCount = acceptedUpperStoryCount;
            AcceptedRebarCount = acceptedRebarCount;
            AcceptedColumnCount = acceptedColumnCount;
            AcceptedTempSupportCount = acceptedTempSupportCount;
            AcceptedSlabCount = acceptedSlabCount;
            AcceptedBeamCount = acceptedBeamCount;
            AcceptedWallCount = acceptedWallCount;
            AcceptedBraceCount = acceptedBraceCount;
        }
    }

    /// <summary>
    /// [F2] Coklu yapi ekolu icin saf 1..10 asama filtreleyicisi (0-GC, Unity bagimsiz).
    /// Her bina turunun gercekci insa sirasini korur:
    /// - Asama 3'te hicbir ekolde ust kat (StoryIndex &gt; 0) kolon, ayak veya tabliye/cati donatisi havada dogmaz.
    /// - Betonarme'de tugla dolgu duvarlar iskelet &amp; tabliye kalip sokumu sonrasi Asama 6'da konur.
    /// </summary>
    public static class SchoolStagingStageFilter
    {
        public static bool IsTemporarySupportElement(PlanElementKind kind)
            => kind == PlanElementKind.FormworkPanel
            || kind == PlanElementKind.ShoringProp
            || kind == PlanElementKind.ArchCenteringFrame;

        public static bool IsVerticalColumnElement(PlanElementKind kind)
            => kind == PlanElementKind.Post
            || kind == PlanElementKind.MasonryPier
            || kind == PlanElementKind.ConcreteColumn
            || kind == PlanElementKind.SteelHColumn;

        public static bool ShouldApplyPlasterAtStage(int stage) => stage >= 9;

        public static bool ShouldApplyPaintAtStage(int stage) => stage >= 10;

        /// <summary>
        /// Asama 4 Betonarme'de zemin kolon/radye kalip-donatisina ek olarak yalnizca zemin kat kirisleri
        /// uzerine oturan 1. kat yatay doseme kenar kalibi ve yatay tabliye donati hasirina izin verir;
        /// 2. kat dusey kolon kalip/donatisi ve cati terasi (Stage4_RaftersAndRoof) donatisini reddeder.
        /// </summary>
        private static bool IsSupportedFirstFloorDeckFormworkOrRebar(in PlanElementEmit el)
        {
            if (el.StoryIndex != 1 || el.Stage != PlanBuildStage.Stage3_BeamsAndFloor)
            {
                return false;
            }

            if (el.Kind == PlanElementKind.RebarCage)
            {
                Vector3 localUp = Vector3.Transform(Vector3.UnitY, el.Rotation);
                return MathF.Abs(localUp.Y) < 0.35f;
            }

            if (el.Kind == PlanElementKind.FormworkPanel)
            {
                return el.DiameterM <= 0.26f;
            }

            return false;
        }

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
                    3 => (el.Kind == PlanElementKind.MasonryPier && el.StoryIndex == 0)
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
                    // Betonarme (DOK1 §4.1-4.2):
                    // 3: Radye + Zemin kat (StoryIndex == 0, Stage1_Posts) kolon, kalip ve filiz donatisi (0 havada ust kat!)
                    // 4: Zemin kolon + zemin tavan kirisleri + zemin dikmeleri + destekli kalip/donati (0 cati/ust kat boslukta donati!)
                    // 5: Tamamlanmis kat & teras tabliyeleri + ust kat cerceve (kalip/dikme hala takili, tugla dolgu = 0)
                    // 6: Kalip & dikme sokumu + tugla dolgu duvarlar + lento + merdiven
                    return stage switch
                    {
                        3 => (el.Kind == PlanElementKind.ConcreteFoundationSlab && el.StoryIndex == 0)
                            || ((el.Kind == PlanElementKind.ConcreteColumn
                                 || el.Kind == PlanElementKind.FormworkPanel
                                 || el.Kind == PlanElementKind.RebarCage)
                                && el.StoryIndex == 0
                                && el.Stage == PlanBuildStage.Stage1_Posts),
                        4 => (el.Kind == PlanElementKind.ConcreteFoundationSlab && el.StoryIndex == 0)
                            || (el.Kind == PlanElementKind.ConcreteColumn && el.StoryIndex == 0)
                            || (el.Kind == PlanElementKind.FloorBeam
                                && el.StoryIndex == 0
                                && el.Stage != PlanBuildStage.Stage2_Walls)
                            || (el.Kind == PlanElementKind.RidgeOrTieBeam && el.StoryIndex == 0)
                            || (el.Kind == PlanElementKind.ShoringProp && el.StoryIndex == 0)
                            || ((el.Kind == PlanElementKind.FormworkPanel || el.Kind == PlanElementKind.RebarCage)
                                && ((el.StoryIndex == 0 && el.Stage <= PlanBuildStage.Stage2_Walls)
                                    || IsSupportedFirstFloorDeckFormworkOrRebar(in el))),
                        5 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                            || el.Kind == PlanElementKind.FormworkPanel
                            || el.Kind == PlanElementKind.RebarCage
                            || el.Kind == PlanElementKind.ConcreteColumn
                            || (el.Kind == PlanElementKind.FloorBeam && el.Stage != PlanBuildStage.Stage2_Walls)
                            || el.Kind == PlanElementKind.RidgeOrTieBeam
                            || el.Kind == PlanElementKind.ShoringProp
                            || el.Kind == PlanElementKind.ConcreteSlabDeck
                            || el.Kind == PlanElementKind.FloorPlank
                            || el.Kind == PlanElementKind.Rafter
                            || el.Kind == PlanElementKind.RoofSheathing,
                        _ => !IsTemporarySupportElement(el.Kind)
                    };
                }

                // Celik Iskelet (DOK1 §4.1-4.2):
                // 3: Ankraj pabucu + Zemin kat (StoryIndex == 0, Stage1_Posts) SteelHColumn / ankraj donatisi (0 havada ust kat!)
                // 4: StoryIndex <= 1 destekli SteelHColumn + celik kirisler + SteelXBrace + yalnizca zemin/1.kat donatisi
                // 5: Trapez celik tabliyeler + teras/cati
                // 6: Merdiven + cephe tugla/cam dolgu duvarlari
                return stage switch
                {
                    3 => (el.Kind == PlanElementKind.ConcreteFoundationSlab && el.StoryIndex == 0)
                        || ((el.Kind == PlanElementKind.SteelHColumn || el.Kind == PlanElementKind.RebarCage)
                            && el.StoryIndex == 0
                            && el.Stage == PlanBuildStage.Stage1_Posts),
                    4 => (el.Kind == PlanElementKind.ConcreteFoundationSlab && el.StoryIndex == 0)
                        || (el.Kind == PlanElementKind.SteelHColumn && el.StoryIndex <= 1)
                        || (el.Kind == PlanElementKind.FloorBeam
                            && el.StoryIndex <= 1
                            && el.Stage != PlanBuildStage.Stage2_Walls)
                        || (el.Kind == PlanElementKind.RidgeOrTieBeam && el.StoryIndex <= 1)
                        || (el.Kind == PlanElementKind.SteelXBrace && el.StoryIndex <= 1)
                        || (el.Kind == PlanElementKind.RebarCage
                            && (el.StoryIndex == 0 || el.Stage <= PlanBuildStage.Stage2_Walls || IsSupportedFirstFloorDeckFormworkOrRebar(in el))),
                    5 => el.Kind == PlanElementKind.ConcreteFoundationSlab
                        || el.Kind == PlanElementKind.SteelHColumn
                        || el.Kind == PlanElementKind.RebarCage
                        || (el.Kind == PlanElementKind.FloorBeam && el.Stage != PlanBuildStage.Stage2_Walls)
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
                3 => el.Kind == PlanElementKind.Post && el.StoryIndex == 0,
                4 => el.Kind == PlanElementKind.Post || el.Kind == PlanElementKind.WallLog,
                5 => el.Kind == PlanElementKind.Post
                    || el.Kind == PlanElementKind.WallLog
                    || el.Kind == PlanElementKind.FloorBeam
                    || el.Kind == PlanElementKind.RidgeOrTieBeam
                    || el.Kind == PlanElementKind.Rafter,
                _ => el.Kind != PlanElementKind.RoofSheathing
            };
        }

        public static SchoolStageFilterStats EvaluateFilterStats(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            List<PlanElementEmit>? elements,
            float buildingBaseY)
        {
            if (elements == null || elements.Count == 0)
            {
                return default;
            }

            int total = elements.Count;
            int accepted = 0;
            int rejectedUpper = 0;
            int acceptedUpper = 0;
            int rebar = 0;
            int cols = 0;
            int temp = 0;
            int slabs = 0;
            int beams = 0;
            int walls = 0;
            int braces = 0;

            for (int i = 0; i < total; i++)
            {
                PlanElementEmit el = elements[i];
                if (!ShouldSpawnElementAtStage(school, isSteelFrameVariant, stage, in el, buildingBaseY))
                {
                    if (el.StoryIndex > 0) rejectedUpper++;
                    continue;
                }

                accepted++;
                if (el.StoryIndex > 0) acceptedUpper++;
                if (el.Kind == PlanElementKind.RebarCage) rebar++;
                if (IsVerticalColumnElement(el.Kind)) cols++;
                if (IsTemporarySupportElement(el.Kind)) temp++;
                if (el.Kind == PlanElementKind.ConcreteFoundationSlab ||
                    el.Kind == PlanElementKind.ConcreteSlabDeck ||
                    el.Kind == PlanElementKind.FloorPlank) slabs++;
                if (el.Kind == PlanElementKind.FloorBeam || el.Kind == PlanElementKind.RidgeOrTieBeam) beams++;
                if (el.Kind == PlanElementKind.MasonryWallBlock || el.Kind == PlanElementKind.WallLog) walls++;
                if (el.Kind == PlanElementKind.SteelXBrace) braces++;
            }

            return new SchoolStageFilterStats(
                total, accepted, rejectedUpper, acceptedUpper,
                rebar, cols, temp, slabs, beams, walls, braces);
        }

        public static SchoolStageFilterStats EvaluateFilterStats(
            BuildingSchoolPlanKind school,
            bool isSteelFrameVariant,
            int stage,
            ReadOnlySpan<PlanElementEmit> elements,
            float buildingBaseY)
        {
            if (elements.Length == 0)
            {
                return default;
            }

            int total = elements.Length;
            int accepted = 0;
            int rejectedUpper = 0;
            int acceptedUpper = 0;
            int rebar = 0;
            int cols = 0;
            int temp = 0;
            int slabs = 0;
            int beams = 0;
            int walls = 0;
            int braces = 0;

            for (int i = 0; i < total; i++)
            {
                ref readonly PlanElementEmit el = ref elements[i];
                if (!ShouldSpawnElementAtStage(school, isSteelFrameVariant, stage, in el, buildingBaseY))
                {
                    if (el.StoryIndex > 0) rejectedUpper++;
                    continue;
                }

                accepted++;
                if (el.StoryIndex > 0) acceptedUpper++;
                if (el.Kind == PlanElementKind.RebarCage) rebar++;
                if (IsVerticalColumnElement(el.Kind)) cols++;
                if (IsTemporarySupportElement(el.Kind)) temp++;
                if (el.Kind == PlanElementKind.ConcreteFoundationSlab ||
                    el.Kind == PlanElementKind.ConcreteSlabDeck ||
                    el.Kind == PlanElementKind.FloorPlank) slabs++;
                if (el.Kind == PlanElementKind.FloorBeam || el.Kind == PlanElementKind.RidgeOrTieBeam) beams++;
                if (el.Kind == PlanElementKind.MasonryWallBlock || el.Kind == PlanElementKind.WallLog) walls++;
                if (el.Kind == PlanElementKind.SteelXBrace) braces++;
            }

            return new SchoolStageFilterStats(
                total, accepted, rejectedUpper, acceptedUpper,
                rebar, cols, temp, slabs, beams, walls, braces);
        }
    }
}
