#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Construction;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Physics.RigidTimber.SparseDsm;
using Stratocraft.Physics.Voxel;
using Stratocraft.Voxel.Data;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class SparseDsmAndBackfillTests
    {
        [Test]
        public void T_S01_FoundationBackfill_FillsOpenTrench_WithoutOverwritingConcreteAabb()
        {
            var chunks = new Dictionary<(int cx, int cz), uint[]>();
            chunks[(0, 0)] = new uint[16 * 16 * 128];

            var plan = new FoundationPitPlan(
                isRequired: true,
                footprintMinWorld: new Vector3(4f, 62.4f, 4f),
                footprintMaxWorld: new Vector3(8f, 63.95f, 8f),
                baseGroundY: 64.0f,
                pitDepthM: 1.60f,
                marginM: 1.0f);

            // Beton radye koruma kutusu (icini toprak doldurmamali!)
            WorldAabbBounds[] conc = { new WorldAabbBounds(new Vector3(4f, 62.4f, 4f), new Vector3(8f, 63.2f, 8f)) };
            FoundationBackfillResult res = FoundationBackfillService.ExecuteBackfill(
                new FoundationBackfillRequest(in plan, MaterialIdCatalog.Grass, MaterialIdCatalog.Dirt),
                chunks,
                conc);

            Assert.That(res.VoxelsFilled, Is.GreaterThan(0), "Acik temel hendegi geri doldurulmalidir.");
            uint[] v = chunks[(0, 0)];
            // Dis hendek (x=3, y=63, z=5) dolu olmali
            Assert.That(v[(63 << 8) | (5 << 4) | 3], Is.Not.EqualTo(0u), "Dis hendek toprakla doldurulmalidir.");
            // Beton radye ici (x=5, y=62, z=5) BOS kalmali
            Assert.That(v[(62 << 8) | (5 << 4) | 5], Is.EqualTo(0u), "Beton radye icine toprak doldurulmamalidir!");
        }

        [Test]
        public void T_S02_ChimneyAnchor_SmallGapSnaps_AndDetachedDoesNotFreezeAt32Deg()
        {
            ChimneyAnchorState snap = ChimneyStructuralAnchorAdapter.EvaluateAnchorStability(
                hasSlabUnderBase: true, verticalGapToSlabM: 0.08f, hasIntactWallTie: false, hasIntactRoofCollar: false);
            Assert.That(snap.ShouldSnapDownToSlab, Is.True);
            Assert.That(snap.ShouldTopple, Is.False);

            ChimneyAnchorState free = ChimneyStructuralAnchorAdapter.EvaluateAnchorStability(
                hasSlabUnderBase: false, verticalGapToSlabM: 0.50f, hasIntactWallTie: false, hasIntactRoofCollar: false);
            Assert.That(free.ShouldTopple, Is.True);

            float tilt = 32f;
            for (int i = 0; i < 10; i++) tilt = ChimneyStructuralAnchorAdapter.StepToppleAngleDeg(tilt, 0.1f, landedOnFloor: true);
            Assert.That(tilt, Is.GreaterThanOrEqualTo(85f), "Devrilen baca 32 derecede donmamali, tam devrilmelidir!");
        }

        [Test]
        public void T_S03_FloatingVoxelIslandSweeper_ClearsSmallFloatingClusters_AndKeepsGrounded()
        {
            var chunks = new Dictionary<(int cx, int cz), uint[]>();
            uint[] v = new uint[16 * 16 * 128];
            uint dirt = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
            // Yerde duran anakara sutunu (y=60..64)
            for (int y = 60; y <= 64; y++) v[(y << 8) | (5 << 4) | 5] = dirt;
            // Havada asili 2 voksel toprak (y=68)
            v[(68 << 8) | (8 << 4) | 8] = dirt;
            v[(68 << 8) | (8 << 4) | 9] = dirt;
            chunks[(0, 0)] = v;

            FloatingVoxelSweepResult res = FloatingVoxelIslandSweeper.SweepRegion(chunks, 4, 63, 4, 10, 70, 10);
            Assert.That(res.ClearedSmallVoxelCount, Is.EqualTo(2));
            Assert.That(v[(68 << 8) | (8 << 4) | 8], Is.EqualTo(0u));
            Assert.That(v[(64 << 8) | (5 << 4) | 5], Is.EqualTo(dirt), "Anakaraya bagli zemin silinmemelidir!");
        }

        [Test]
        public void T_S04_SparseDsm_CantileverBeam_FailsInFlexureUnderHeavyTipLoad()
        {
            var mat = StructuralMaterialCatalog.Get(StructuralSchoolKind.ReinforcedConcrete, 1.0f);
            SuperNode[] nodes =
            {
                new SuperNode { NodeIndex = 0, WorldPosition = new Vector3(0f, 3f, 0f), LumpedMassKg = 0f, IsFixedSupport = 1 },
                new SuperNode { NodeIndex = 1, WorldPosition = new Vector3(4.0f, 3f, 0f), LumpedMassKg = 28000f, IsFixedSupport = 0 }
            };
            float w = 0.25f, h = 0.30f;
            SuperMember[] members =
            {
                new SuperMember
                {
                    MemberIndex = 0, NodeA = 0, NodeB = 1, IsActive = 1,
                    School = mat.School, LengthM = 4.0f, AreaM2 = w * h,
                    IyM4 = (h * w * w * w) / 12f, IzM4 = (w * h * h * h) / 12f, JtM4 = 0.0005f,
                    SectionWidthM = w, SectionHeightM = h,
                    YoungsModulusPa = mat.YoungsModulusPa, ShearModulusPa = mat.ShearModulusPa,
                    CompStrengthPa = mat.CompStrengthPa, TensStrengthPa = mat.TensStrengthPa,
                    ShearStrengthPa = mat.ShearStrengthPa, EffectiveLengthK = mat.EffectiveLengthK, CureRatio01 = 1f
                }
            };

            var solver = new SparseDsmSolverCore();
            MemberStressResult[] res = new MemberStressResult[1];
            bool ok = solver.SolveAndEvaluate(nodes, members, res, out int failed);

            Assert.That(ok, Is.True);
            Assert.That(failed, Is.EqualTo(1), "Agir uclu 4 m konsol egilme momentinden kirilmalidir!");
            Assert.That(res[0].DemandCapacityRatio, Is.GreaterThan(1.0f));
            Assert.That(res[0].FailureMode, Is.EqualTo(MemberFailureMode.FlexureCantilever));
        }

        [Test]
        public void T_S05_SparseDsm_SlenderColumn_TriggersEulerBuckling()
        {
            var mat = StructuralMaterialCatalog.Get(StructuralSchoolKind.TimberC24, 1.0f);
            float pCr = StructuralMaterialCatalog.ComputeEulerCriticalLoadN(mat.YoungsModulusPa, (0.08f * 0.08f * 0.08f * 0.08f) / 12f, 5.0f, 1.0f);
            Assert.That(pCr, Is.LessThan(20000f), "Ince 5 m ahsap direk dusuk Euler kritik yukune sahip olmalidir.");
        }
    }
}
