#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class FreeBuildAndRadialWheelTests
    {
        [Test]
        public void HotbarScroll_StepVisualIndex_CyclesAllTenSlotsIncludingEmptyHandZeroWithoutSkippingSlotOne()
        {
            // Bos El (-1) -> ileri (+1) -> Slot 1 (index 0)! Asla Slot 2 (index 1)'ye atlamaz!
            Assert.That(Stage1HotbarScrollHelper.StepHotbarVisualIndex(-1, +1, 9), Is.EqualTo(0));
            Assert.That(Stage1HotbarScrollHelper.StepHotbarVisualIndex(0, +1, 9), Is.EqualTo(1));
            Assert.That(Stage1HotbarScrollHelper.StepHotbarVisualIndex(8, +1, 9), Is.EqualTo(-1));

            // Geri sarim: Slot 1 (index 0) -> geri (-1) -> Bos El (-1)!
            Assert.That(Stage1HotbarScrollHelper.StepHotbarVisualIndex(0, -1, 9), Is.EqualTo(-1));
            Assert.That(Stage1HotbarScrollHelper.StepHotbarVisualIndex(-1, -1, 9), Is.EqualTo(8));
        }

        [Test]
        public void RadialWheelMath_ResolveSliceIndex_RespectsDeadzoneAndDeterministicPieAngles()
        {
            // Merkez olu bolge (deadzone=36px) -> -1 (iptal / secim yok)
            Assert.That(RadialWheelMath.ResolveSliceIndex(0f, 0f, 4, 36f), Is.EqualTo(-1));
            Assert.That(RadialWheelMath.ResolveSliceIndex(20f, -20f, 6, 36f), Is.EqualTo(-1));

            // 4 dilim: Saat 12 (0,-100)=0, Saat 3 (100,0)=1, Saat 6 (0,100)=2, Saat 9 (-100,0)=3
            Assert.That(RadialWheelMath.ResolveSliceIndex(0f, -100f, 4, 36f), Is.EqualTo(0));
            Assert.That(RadialWheelMath.ResolveSliceIndex(100f, 0f, 4, 36f), Is.EqualTo(1));
            Assert.That(RadialWheelMath.ResolveSliceIndex(0f, 100f, 4, 36f), Is.EqualTo(2));
            Assert.That(RadialWheelMath.ResolveSliceIndex(-100f, 0f, 4, 36f), Is.EqualTo(3));

            // 8 dilim sag-ust capraz (+70, -70) -> 1
            Assert.That(RadialWheelMath.ResolveSliceIndex(70f, -70f, 8, 36f), Is.EqualTo(1));
        }

        [Test]
        public void PieceCarpentryProfile_TopSaddleAxisMask_SupportsOppositeEndsAndClearUndo()
        {
            var carp = default(PieceCarpentryProfile);
            carp.SetTopSaddleForSector(0); // +X / -X ekseni (0 & 4)
            Assert.That(carp.HasTopSaddleNearSector(0), Is.True);
            Assert.That(carp.HasTopSaddleNearSector(4), Is.True); // Karsi uc da ayni eksen!
            Assert.That(carp.HasTopSaddleNearSector(2), Is.False); // 90 deg dik eksen kapali

            carp.ClearTopSaddleForSector(4);
            Assert.That(carp.HasTopSaddleNearSector(0), Is.False);
            Assert.That(carp.TopSaddleAxisMask, Is.EqualTo(0));
        }

        [Test]
        public void SoilFlushLevelUtility_BlocksBulgeAboveSurroundingRim_AndHandlesPitCenterAndWalls()
        {
            // 1) Duz zemin kontrolu: Cukur tabani y=93, cevre zemin y=96 -> doldurulabilir!
            int yFill = SoilFlushLevelUtility.ResolveFlushTargetY(94, 96, out bool flushAlready);
            Assert.That(flushAlready, Is.False);
            Assert.That(yFill, Is.EqualTo(94));

            // Tam cevre kotuna ulasinca ustune 97. katman koyup tumsek cikarmaz!
            int yBlocked = SoilFlushLevelUtility.ResolveFlushTargetY(97, 96, out bool blockedAlready);
            Assert.That(blockedAlready, Is.True);
            Assert.That(yBlocked, Is.EqualTo(96));

            // 2) 3x3 cukur ortasi: ic halka 95, 5x5 dis halka 96 -> dis halkadan 96'yi bulup tam esitler!
            ReadOnlySpan<int> pitCenter5x5 = stackalloc int[]
            {
                95, 95, 95, 95, 95, 95, 95, 95,
                96, 96, 96, 96, 96, 96, 96, 96
            };
            int rimPit = SoilFlushLevelUtility.ComputeSurroundingRimY(pitCenter5x5, candidateY: 96);
            Assert.That(rimPit, Is.EqualTo(96));
            SoilFlushLevelUtility.ResolveFlushTargetY(96, rimPit, out bool pitBlocked);
            Assert.That(pitBlocked, Is.False);

            // 3) Yaninda 5 blok yuksek duvar (101) varsa onu yok sayar, zemini 96'nin ustune tasiyip tumsek yapmaz!
            ReadOnlySpan<int> nearWall5x5 = stackalloc int[]
            {
                96, 96, 96, 101, 101, 101, 96, 96
            };
            int rimWall = SoilFlushLevelUtility.ComputeSurroundingRimY(nearWall5x5, candidateY: 97);
            Assert.That(rimWall, Is.EqualTo(96));
            SoilFlushLevelUtility.ResolveFlushTargetY(97, rimWall, out bool wallBlocked);
            Assert.That(wallBlocked, Is.True);
        }

        [Test]
        public void CrystalGhostRingHelper_AndExtendedShapes15To20_GenerateCleanGeometry()
        {
            var tris = new List<FacetedVoxelTriangle>(128);
            CrystalGhostRingHelper.EmitFlatTargetRingTriangles(tris, radiusM: 1.5f, thicknessM: 0.08f, heightM: 0.04f);
            Assert.That(tris.Count, Is.GreaterThanOrEqualTo(48));
            for (int i = 0; i < tris.Count; i++)
            {
                Assert.That(tris[i].V0.Y, Is.LessThanOrEqualTo(0.06f));
                Assert.That(tris[i].V1.Y, Is.LessThanOrEqualTo(0.06f));
                Assert.That(tris[i].V2.Y, Is.LessThanOrEqualTo(0.06f));
            }

            // Kilitli kalmis 15..20 mimari sekillerinin tamami gecerli ucgen uretmelidir
            byte[] unlockedShapes =
            {
                ArchitecturalShapeCatalog.ArrowSlitWall,
                ArchitecturalShapeCatalog.ButtressSupport,
                ArchitecturalShapeCatalog.CorniceMolding,
                ArchitecturalShapeCatalog.GothicArchHalf,
                ArchitecturalShapeCatalog.GratingFrame,
                ArchitecturalShapeCatalog.TrophyPlinth
            };
            for (int s = 0; s < unlockedShapes.Length; s++)
            {
                tris.Clear();
                HybridSurfaceNetsAndShapeMesher.EmitArchitecturalShape(Vector3.Zero, MaterialIdCatalog.Stone, unlockedShapes[s], 0, 0, tris);
                Assert.That(tris.Count, Is.GreaterThan(0), $"Shape {unlockedShapes[s]} did not emit geometry.");
            }
        }

        [Test]
        public void FloorDeckGridUtility_SubdividesRoomDeckIntoModularTilesForStairwellOpenings()
        {
            FloorDeckGridUtility.ComputeSubdivisionCounts(6.0f, 4.0f, 2.0f, out int tF, out int tR);
            Assert.That(tF, Is.EqualTo(3));
            Assert.That(tR, Is.EqualTo(2));

            FloorDeckGridUtility.ComputeSubdivisionCounts(2.0f, 2.0f, 2.0f, out int sF, out int sR);
            Assert.That(sF, Is.EqualTo(1));
            Assert.That(sR, Is.EqualTo(1));

            Assert.That(FloorDeckGridUtility.SnapCellIndex(-0.5f, 2.0f, 3), Is.EqualTo(0));
            Assert.That(FloorDeckGridUtility.SnapCellIndex(2.4f, 2.0f, 3), Is.EqualTo(1));
            Assert.That(FloorDeckGridUtility.SnapCellIndex(9.0f, 2.0f, 3), Is.EqualTo(2));
        }

        [Test]
        public void RadialWheelMath_EightSliceHouseStaging_CenterReturnsCancelAndAllEightSectorsResolve()
        {
            Assert.That(RadialWheelMath.ResolveSliceIndex(0f, 0f, 8, 36f), Is.EqualTo(-1));
            Assert.That(RadialWheelMath.ResolveSliceIndex(12f, 18f, 8, 36f), Is.EqualTo(-1));

            for (int i = 0; i < 8; i++)
            {
                float rad = -MathF.PI * 0.5f + i * (MathF.PI * 2f / 8f);
                float dx = MathF.Cos(rad) * 120f;
                float dy = MathF.Sin(rad) * 120f;
                Assert.That(RadialWheelMath.ResolveSliceIndex(dx, dy, 8, 36f), Is.EqualTo(i));
            }
        }

        [Test]
        public void ChimneyCombustion_OpenIntakeAndExhaust_MaintainsDraftAndBurnsCleanly()
        {
            var state = new ChimneyCombustionState { Oxygen01 = 0.65f, StackDraft01 = 0.1f, IndoorSmoke01 = 0.35f };
            for (int s = 0; s < 30; s++)
            {
                state = TimberCabinInteriorSystem.StepChimneyCombustion(
                    in state, isLit: true, hasAirIntake: true, hasClearFlueExhaust: true, chimneyHeightM: 7.05f, dt: 0.1f);
            }
            Assert.That(state.ExtinguishedByChoke, Is.EqualTo(0));
            Assert.That(state.StackDraft01, Is.GreaterThan(0.75f));
            Assert.That(state.Oxygen01, Is.GreaterThan(0.95f));
            Assert.That(state.IndoorSmoke01, Is.LessThan(0.05f));
        }

        [Test]
        public void ChimneyCombustion_BlockedExhaust_AccumulatesIndoorSmokeAndChokesOutFire()
        {
            var state = new ChimneyCombustionState { Oxygen01 = 1.0f, StackDraft01 = 0.85f, IndoorSmoke01 = 0.0f };
            bool extinguished = false;
            for (int s = 0; s < 60; s++)
            {
                state = TimberCabinInteriorSystem.StepChimneyCombustion(
                    in state, isLit: true, hasAirIntake: true, hasClearFlueExhaust: false, chimneyHeightM: 7.05f, dt: 0.1f);
                if (state.ExtinguishedByChoke != 0)
                {
                    extinguished = true;
                    break;
                }
            }
            Assert.That(extinguished, Is.True);
            Assert.That(state.IndoorSmoke01, Is.GreaterThan(0.55f));
            Assert.That(state.Oxygen01, Is.LessThanOrEqualTo(0.12f));
            Assert.That(state.StackDraft01, Is.EqualTo(0f));
        }

        [Test]
        public void ChimneyCombustion_BlockedAirIntake_StarvesOxygenAndExtinguishesFire()
        {
            var state = new ChimneyCombustionState { Oxygen01 = 1.0f, StackDraft01 = 0.85f, IndoorSmoke01 = 0.0f };
            bool extinguished = false;
            for (int s = 0; s < 50; s++)
            {
                state = TimberCabinInteriorSystem.StepChimneyCombustion(
                    in state, isLit: true, hasAirIntake: false, hasClearFlueExhaust: true, chimneyHeightM: 7.05f, dt: 0.1f);
                if (state.ExtinguishedByChoke != 0)
                {
                    extinguished = true;
                    break;
                }
            }
            Assert.That(extinguished, Is.True);
            Assert.That(state.HasAirIntake, Is.EqualTo(0));
            Assert.That(state.Oxygen01, Is.LessThanOrEqualTo(0.12f));
        }

        [Test]
        public void GableRoofSlopeNormals_PointUpwardAndOutward_ForAllHouseYaws()
        {
            float[] yawsDeg = { 0f, 45f, 90f, 180f, 270f };
            const float halfW = 2.40f;
            const float ridgeRise = 1.3856f;

            for (int y = 0; y < yawsDeg.Length; y++)
            {
                float rad = yawsDeg[y] * (MathF.PI / 180f);
                Vector3 fWorld = new Vector3(MathF.Cos(rad), 0f, MathF.Sin(rad));
                Vector3 rWorld = new Vector3(-MathF.Sin(rad), 0f, MathF.Cos(rad));

                Vector3 nLeft = TimberCabinInteriorSystem.ComputeGableRoofSlopeNormal(fWorld, rWorld, halfW, ridgeRise);
                Vector3 nRight = TimberCabinInteriorSystem.ComputeGableRoofSlopeNormal(fWorld, -rWorld, halfW, ridgeRise);

                Assert.That(nLeft.Y, Is.GreaterThan(0.75f), $"Left roof normal inverted at yaw={yawsDeg[y]}");
                Assert.That(nRight.Y, Is.GreaterThan(0.75f), $"Right roof normal inverted at yaw={yawsDeg[y]}");
                // Sol yamaç normalinin yatay bileşeni mahyadan dışa (-rWorld), sağ yamaç ise +rWorld yönüne bakmalı (V yerine A-çatı!)
                Assert.That(Vector3.Dot(nLeft, -rWorld), Is.GreaterThan(0.35f), $"Left roof tilted inward at yaw={yawsDeg[y]}");
                Assert.That(Vector3.Dot(nRight, rWorld), Is.GreaterThan(0.35f), $"Right roof tilted inward at yaw={yawsDeg[y]}");
            }
        }

        private sealed class LocalFlatSoilSampler : IVoxelSoilSampler
        {
            public bool TrySampleSolidMaterialAt(float worldX, float worldY, float worldZ, out byte materialId)
            {
                materialId = worldY <= 100f ? MaterialIdCatalog.Gravel : MaterialIdCatalog.Air;
                return worldY <= 100f;
            }

            public bool TrySampleGroundSurfaceY(float worldX, float worldZ, float referenceY, out float surfaceY, out byte materialId)
            {
                surfaceY = 100f;
                materialId = MaterialIdCatalog.Gravel;
                return true;
            }
        }

        [Test]
        public void CantileverBeam_WhenOneEndPostRemoved_WakesAndCollapsesInsteadOfFloating()
        {
            var soil = new LocalFlatSoilSampler();
            var solver = new TimberStaticEquilibriumSolver();

            var pieces = new RigidStructurePiece[3];
            pieces[0] = RigidStructurePiece.Create(9101, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 4.5f, 0.38f, new Vector3(-2.4f, 100.75f, 0f), Quaternion.Identity);
            pieces[1] = RigidStructurePiece.Create(9102, RigidTimberPieceKind.Post, TimberWoodSpecies.Oak, 4.5f, 0.38f, new Vector3( 2.4f, 100.75f, 0f), Quaternion.Identity);
            pieces[2] = RigidStructurePiece.Create(9103, RigidTimberPieceKind.Beam, TimberWoodSpecies.Oak, 4.8f, 0.32f, new Vector3( 0.0f, 102.6f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f));
            for (int i = 0; i < pieces.Length; i++) pieces[i].IslandId = 12;

            var profiles = new SoilEmbedProfile[3];
            profiles[0] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in pieces[0], soil, 0.95f, true);
            profiles[1] = SoilEmbedmentEvaluator.SampleAndBuildProfile(in pieces[1], soil, 0.95f, true);

            var bonds = new CornerBond4Interface[2];
            bonds[0] = ReducedAemBondEvaluator.CreateInterface(901, in pieces[0], in pieces[2], new Vector3(-2.4f, 102.6f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SideMortisePegged);
            bonds[1] = ReducedAemBondEvaluator.CreateInterface(902, in pieces[1], in pieces[2], new Vector3( 2.4f, 102.6f, 0f), Vector3.UnitY, 0.16f, 0.16f, TimberJoineryKind.SideMortisePegged);

            Assert.That(solver.EvaluateDirtyIsland(12, pieces, profiles, bonds, Vector3.Zero, currentTick: 1), Is.EqualTo(0));
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.StaticAnchored));

            // Sag diregin bagini kopar -> sol direge tek ucdan bagli kiris havada kalamaz, dinamik dususe gecer!
            bonds[1].IsActive = 0;
            int woken = solver.EvaluateDirtyIsland(12, pieces, profiles, bonds, Vector3.Zero, currentTick: 2);
            Assert.That(woken, Is.GreaterThanOrEqualTo(1));
            Assert.That(pieces[2].State, Is.EqualTo(RigidTimberState.DynamicActive));
        }

        [Test]
        public void BlueprintAnalyzer_BuiltPiecesAlwaysResolveToBuiltSolid_ZeroFalseCollapseWarning()
        {
            var nodes = new BlueprintNodeSpec[3];
            nodes[0] = new BlueprintNodeSpec { Id = 1, Kind = BlueprintPieceKind.Post, Position = new Vector3(-3.2f, 2f, 0f), LengthM = 6.8f, DiameterM = 0.54f, IsGrounded = true, PlannedEmbedDepthM = 1.5f, IsBuilt = true };
            nodes[1] = new BlueprintNodeSpec { Id = 2, Kind = BlueprintPieceKind.Post, Position = new Vector3( 3.2f, 2f, 0f), LengthM = 6.8f, DiameterM = 0.54f, IsGrounded = true, PlannedEmbedDepthM = 1.5f, IsBuilt = true };
            // 6.4m (>4.8m MaxSafeUnsupportedSpanM), ancak IsBuilt == true iken kirmizi plan cizgisi/coker uyarisi uretmemeli!
            nodes[2] = new BlueprintNodeSpec { Id = 3, Kind = BlueprintPieceKind.FloorBeam, Position = new Vector3(0f, 5.2f, 0f), LengthM = 6.4f, DiameterM = 0.36f, IsBuilt = true };

            var evals = new BlueprintNodeEvaluation[3];
            BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(nodes, evals);

            Assert.That(summary.BuiltPieces, Is.EqualTo(3));
            Assert.That(summary.CollapseCount, Is.EqualTo(0));
            Assert.That(summary.WillStand, Is.True);
            Assert.That(evals[2].Tier, Is.EqualTo(BlueprintStabilityTier.BuiltSolid));
            Assert.That(evals[2].WillCollapse, Is.False);
        }
    }
}
