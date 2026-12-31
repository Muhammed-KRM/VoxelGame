using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Contracts.Items;
using Stratocraft.Character.Data;
using Stratocraft.Character.Systems;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Math;
using Stratocraft.CreaturesAI.Pathfinding;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Data;
using Stratocraft.Physics.Jobs;
using Stratocraft.Physics.Systems;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class StructuralDominoCollapseTests
    {
        [Test]
        public void TwoPhaseCollapse_CantileverExceedingMaxSpan_DetachesAndFormsBoundedCluster()
        {
            const int sx = 12, sy = 8, sz = 4;
            uint[] grid = new uint[sx * sy * sz];
            uint dirtRaw = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.Dirt, VoxelBitUtility.FullDensity, 1, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);

            // Grounded pillar at x=1, y=0..3, z=1
            for (int y = 0; y <= 3; y++)
            {
                grid[GeodesicSupportDijkstraJob.Index3D(1, y, 1, sx, sy)] = dirtRaw;
            }

            // Horizontal dirt cantilever at y=3 from x=2..7 (span 6 > Dirt MaxCantileverSpanBlocks=2)
            for (int x = 2; x <= 7; x++)
            {
                grid[GeodesicSupportDijkstraJob.Index3D(x, 3, 1, sx, sy)] = dirtRaw;
            }

            var collapseSystem = new StructuralCollapseSystem();
            var clusters = new FallingStructureClusterComponent[GreedyBoxFractureJob.MaxCompoundBoxes];

            int clusterCount = collapseSystem.EvaluateAndFracture(
                grid,
                sx,
                sy,
                sz,
                supportFloorY: 0,
                worldOriginOffset: Vector3.Zero,
                anchorPivotWorld: new Vector3(1.5f, 3.5f, 1.5f),
                outClusters: clusters,
                out int collapsedVoxels);

            // x=2..3 are within Dirt span=2 of grounded column x=1; x=4..7 (4 blocks) exceed span 2 and collapse
            Assert.That(collapsedVoxels, Is.EqualTo(4));
            Assert.That(clusterCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(clusterCount, Is.LessThanOrEqualTo(GreedyBoxFractureJob.MaxCompoundBoxes));
            Assert.That(clusters[0].InertiaTensorDiag.Izz, Is.GreaterThan(0.1f));

            var t = clusters[0].OverturningTorqueNm;
            float torqueMag = new Vector3(t.X, t.Y, t.Z).Length();
            Assert.That(torqueMag, Is.GreaterThan(0.1f));
        }

        [Test]
        public void MasonryArchWithKeystone_SupportsWideSpanUntilKeystoneIsBroken()
        {
            const int sx = 14, sy = 10, sz = 4;
            uint[] grid = new uint[sx * sy * sz];
            uint stoneBrick = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.StoneBrick, VoxelBitUtility.FullDensity, ArchitecturalShapeCatalog.FullMasonryCube, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
            uint keystone = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.StoneBrick, VoxelBitUtility.FullDensity, ArchitecturalShapeCatalog.TrapezoidalKeystone, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);

            // Sol kolon x=1, y=0..3 ve Sag kolon x=12, y=0..3 (temiz aciklik = 10 blok > StoneBrick tekli konsol 5!)
            for (int y = 0; y <= 3; y++)
            {
                grid[GeodesicSupportDijkstraJob.Index3D(1, y, 1, sx, sy)] = stoneBrick;
                grid[GeodesicSupportDijkstraJob.Index3D(12, y, 1, sx, sy)] = stoneBrick;
            }

            // Sol kemer kolu: (2,4), (3,5), (4,5), (5,6), (6,6-Keystone)
            grid[GeodesicSupportDijkstraJob.Index3D(2, 4, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(3, 5, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(4, 5, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(5, 6, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(6, 6, 1, sx, sy)] = keystone;

            // Sag kemer kolu: (11,4), (10,5), (9,5), (8,6), (7,6-Keystone)
            grid[GeodesicSupportDijkstraJob.Index3D(11, 4, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(10, 5, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(9, 5, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(8, 6, 1, sx, sy)] = stoneBrick;
            grid[GeodesicSupportDijkstraJob.Index3D(7, 6, 1, sx, sy)] = keystone;

            var collapseSystem = new StructuralCollapseSystem();
            var clusters = new FallingStructureClusterComponent[GreedyBoxFractureJob.MaxCompoundBoxes];

            collapseSystem.EvaluateAndFracture(
                grid, sx, sy, sz, supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int intactCollapsed);
            Assert.That(intactCollapsed, Is.EqualTo(0), "Kilit Tasi (Keystone) karsilikli yatay itkiyi dengelediginde 10 blokluk tas kemer ayakta kalmalidir!");

            // Simdi Kilit Tasini (x=6, y=6 ve x=7, y=6) kir -> H_L + H_R = 0 dengesi bozulur!
            grid[GeodesicSupportDijkstraJob.Index3D(6, 6, 1, sx, sy)] = 0u;
            grid[GeodesicSupportDijkstraJob.Index3D(7, 6, 1, sx, sy)] = 0u;

            // Asiri uzanmis uclari kontrol icin 6 blokluk tek tarafli kol testi: x=7'yi de sildigimizde veya tek kol > 5 oldugunda
            // Sol kol x=2..5 (4 blok <= 5) ayakta kalir, o yuzden daha genis (Stone, MaxCantilever=4) kemerde test edelim:
            uint[] wideStoneGrid = new uint[16 * sy * sz];
            uint stone = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.Stone, VoxelBitUtility.FullDensity, ArchitecturalShapeCatalog.FullMasonryCube, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
            for (int y = 0; y <= 3; y++)
            {
                wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(1, y, 1, 16, sy)] = stone;
                wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(14, y, 1, 16, sy)] = stone;
            }
            // Sol kol x=2..7 (6 blok > Stone MaxCantilever=4), Sag kol x=13..8 (6 blok > 4)
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(2, 4, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(3, 5, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(4, 5, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(5, 6, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(6, 6, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(7, 7, 1, 16, sy)] = keystone;

            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(13, 4, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(12, 5, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(11, 5, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(10, 6, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(9, 6, 1, 16, sy)] = stone;
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(8, 7, 1, 16, sy)] = keystone;

            collapseSystem.EvaluateAndFracture(
                wideStoneGrid, 16, sy, sz, supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int wideIntactCollapsed);
            Assert.That(wideIntactCollapsed, Is.EqualTo(0), "12 blok aciklikli Stone kemer (2 x 6 > 4) kilit tasi varken ayakta kalmalidir!");

            // Kilit tasi kirildiginda (x=7, y=7) her iki 6 blokluk kol Stone konsol sinirini (4) astigindan 2 ayri parca (6-CCL) halinde yikilmalidir!
            wideStoneGrid[GeodesicSupportDijkstraJob.Index3D(7, 7, 1, 16, sy)] = 0u;
            int brokenClusters = collapseSystem.EvaluateAndFracture(
                wideStoneGrid, 16, sy, sz, supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int brokenCollapsed);

            Assert.That(brokenCollapsed, Is.GreaterThanOrEqualTo(3));
            Assert.That(brokenClusters, Is.GreaterThanOrEqualTo(2), "6-CCL sayesinde sol ve sag dusen kemer uclari ayri rigidbody kumeleri olmalidir!");
        }

        [Test]
        public void TributaryLoadAndTerzaghiDome_LoosensImmediateTunnelRoofAlongBothXAndZWithoutCollapsingMountain()
        {
            const int sx = 12, sy = 16, sz = 12;
            uint[] gridX = new uint[sx * sy * sz];
            uint[] gridZ = new uint[sx * sy * sz];
            uint stoneRaw = VoxelBitUtility.PackStandard(
                MaterialIdCatalog.Stone, VoxelBitUtility.FullDensity, 1, 0, BlokKokenDurumu.DogalKutle, 0);

            for (int z = 0; z < sz; z++)
            {
                for (int y = 0; y < 15; y++)
                {
                    for (int x = 0; x < sx; x++)
                    {
                        int idx = GeodesicSupportDijkstraJob.Index3D(x, y, z, sx, sy);
                        gridX[idx] = stoneRaw;
                        gridZ[idx] = stoneRaw;
                    }
                }
            }

            // X ekseni boyunca 8 blokluk tunel vs Z ekseni boyunca 90 derece dondurulmus 8 blokluk tunel
            for (int s = 2; s <= 9; s++)
            {
                gridX[GeodesicSupportDijkstraJob.Index3D(s, 1, 5, sx, sy)] = 0u;
                gridZ[GeodesicSupportDijkstraJob.Index3D(5, 1, s, sx, sy)] = 0u;
            }

            var collapseSystem = new StructuralCollapseSystem();
            var clusters = new FallingStructureClusterComponent[GreedyBoxFractureJob.MaxCompoundBoxes];

            collapseSystem.EvaluateAndFracture(
                gridX, sx, sy, sz, supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int collapsedX);
            collapseSystem.EvaluateAndFracture(
                gridZ, sx, sy, sz, supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int collapsedZ);

            Assert.That(collapsedX, Is.GreaterThan(0));
            Assert.That(collapsedX, Is.LessThan(32));
            Assert.That(collapsedZ, Is.EqualTo(collapsedX), "2B Terzaghi kubbesi X ve Z yonlerindeki tunellerde %100 izotropik calismalidir!");

            uint topSample = gridX[GeodesicSupportDijkstraJob.Index3D(5, 12, 5, sx, sy)];
            Assert.That(VoxelBitUtility.GetMaterialId(topSample), Is.EqualTo(MaterialIdCatalog.Stone));
        }

        [Test]
        public void GhostPreviewAndLooseRubbleRevoxelization_FollowCanonicalBibleRules()
        {
            StructuralPreviewColor safeColor = StructuralCollapseSystem.EvaluateGhostPlacementPreview(
                MaterialIdCatalog.StoneBrick,
                hasSolidBelow: true,
                belowCantileverSpan: 0,
                belowCurrentLoadKg: 4800f,
                belowMaterialId: MaterialIdCatalog.StoneBrick,
                minHorizontalNeighborCantileverSpan: 0,
                out _);
            Assert.That(safeColor, Is.EqualTo(StructuralPreviewColor.GreenSafe));

            StructuralPreviewColor redSandCantilever = StructuralCollapseSystem.EvaluateGhostPlacementPreview(
                MaterialIdCatalog.Sand,
                hasSolidBelow: false,
                belowCantileverSpan: GeodesicSupportDijkstraJob.UnreachableDistance,
                belowCurrentLoadKg: 0f,
                belowMaterialId: MaterialIdCatalog.Air,
                minHorizontalNeighborCantileverSpan: 0,
                out _);
            Assert.That(redSandCantilever, Is.EqualTo(StructuralPreviewColor.RedWillCollapse));

            uint[] chunk = new uint[StratocraftConstants.VoxelsPerChunk];
            uint bedrock = VoxelBitUtility.PackStandard(MaterialIdCatalog.Bedrock, 127, 1, 0, BlokKokenDurumu.DogalKutle, 0);
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    chunk[(0 << 8) | (z << 4) | x] = bedrock;
                }
            }

            int placed = StructuralCollapseSystem.RevoxelizeClusterToLooseRubble(
                chunk, 16, 256, 16, settleLocalX: 8, settleLocalY: 4, settleLocalZ: 8, sourceVoxelCount: 6);
            Assert.That(placed, Is.EqualTo(4));
            uint sampleRubble = chunk[(1 << 8) | (8 << 4) | 8];
            Assert.That(VoxelBitUtility.GetMaterialId(sampleRubble), Is.EqualTo(MaterialIdCatalog.LooseRubble));
            Assert.That(VoxelBitUtility.GetOriginState(sampleRubble), Is.EqualTo(BlokKokenDurumu.DogalKutle));
        }

        [Test]
        public void PrebakedFracturePatternLut_ImpactFractureAndShardMasks_Respect18KbBudgetAndPhysics()
        {
            Assert.That(PrebakedFracturePatternLut.TotalStaticLutBytes, Is.LessThanOrEqualTo(18432));

            float phiLow = PrebakedFracturePatternLut.ComputeImpactFractureRatio(
                clusterMassKg: 400f, dropHeightMeters: 0.4f, materialCriticalEnergyJoules: 45000f, comEccentricityMeters: 0f, maxHalfExtentMeters: 1f);
            float phiHigh = PrebakedFracturePatternLut.ComputeImpactFractureRatio(
                clusterMassKg: 6000f, dropHeightMeters: 9.5f, materialCriticalEnergyJoules: 12000f, comEccentricityMeters: 1.2f, maxHalfExtentMeters: 1f);

            Assert.That(phiLow, Is.LessThan(0.25f));
            Assert.That(phiHigh, Is.GreaterThanOrEqualTo(0.75f));

            ulong shardMask = PrebakedFracturePatternLut.GetMicroVoxelShardMask64(42);
            int pop = BitOps.PopCount(shardMask);
            Assert.That(pop, Is.InRange(8, 56));
        }

        [Test]
        public void AntiBurialInertialCombatAndOreWorldGen_MeetPhase1AndPhase2AuditSpecs()
        {
            Assert.That(Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(4, 10, 4, 4.5f, 10.0f, 4.5f, 1.8f), Is.False);
            Assert.That(Stage1PlayerMovementBridge.CanPlaceBlockOutsidePlayerCapsule(7, 10, 4, 4.5f, 10.0f, 4.5f, 1.8f), Is.True);

            float inertia = Stage1DirectionalCombatBridge.ComputeWeaponMomentOfInertia(1.65f, 0.88f, 0.45f, 0.14f);
            Assert.That(inertia, Is.InRange(0.40f, 0.50f));

#if UNITY_5_3_OR_NEWER
            var combat = new Stage1DirectionalCombatBridge();
            float camYaw = 0f, camPitch = 0f;

            // 1) Sag Tik (RMB) + Fare Asagi -> Kilic Guard acisi asagiya (-Y) iner (ic olu bolge engeli yok!)
            for (int f = 0; f < 12; f++)
            {
                combat.StepCombatAndCameraInput(
                    0f, -1.2f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref camYaw, ref camPitch, out _, out _, out _);
            }
            Assert.That(combat.CurrentGuardAnglesRad.y, Is.LessThan(-0.45f),
                "Sag tik (RMB) ile fare asagi cekildiginde kilic Guard konumu gercekten asagi inmelidir!");
            Assert.That(combat.IsPreChamberedReady, Is.True);

            // 2) Asagi indirilmis Guard konumundan Yukari (+Y) LMB kesik -> 0ms gecikme + On-Kurumlu (Pre-Chambered) Hiz Bonusu!
            combat.StepCombatAndCameraInput(
                0f, 1.8f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                ref camYaw, ref camPitch, out bool swingingFast, out _, out _,
                playerMissingArm: false, isPlayerAirborne: true, playerVerticalVelocity: 3.5f);
            Assert.That(combat.SlashPhase, Is.EqualTo(BallisticSlashPhase.ActiveFullArcSwing),
                "RMB ile onceden asagi indirilmis kilicla yukari kesik atildiginda 0ms gecikmeyle aninda ActiveFullArcSwing baslamalidir!");
            Assert.That(combat.WasLastSlashPreChambered, Is.True);
            Assert.That(combat.IsAerialJumpStrike, Is.True, "Havada (isPlayerAirborne=true) savurus Zipla-Vur (IsAerialJumpStrike) olmalidir!");
            Assert.That(swingingFast, Is.True);

            // 3) Kesim sirasinda ve bitisinde kamera acisi asla tek karede 26 derece ziplayamaz!
            float prevYaw = camYaw;
            float maxObservedRecoveryTimer = 0f;
            for (int f = 0; f < 30; f++)
            {
                combat.StepCombatAndCameraInput(
                    1.5f, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref camYaw, ref camPitch, out _, out _, out _);
                float singleFrameYawJump = System.Math.Abs(camYaw - prevYaw);
                Assert.That(singleFrameYawJump, Is.LessThan(4.0f),
                    "Kesim sirasinda veya bitisinde kamera tek karede ani sicrama yapmamalidir!");
                if (combat.PostSwingRecoveryTimer > maxObservedRecoveryTimer)
                {
                    maxObservedRecoveryTimer = combat.PostSwingRecoveryTimer;
                }
                prevYaw = camYaw;
            }
            Assert.That(maxObservedRecoveryTimer, Is.GreaterThan(0.05f),
                "Savurus tamamlandiktan sonra agirlik hissi icin Post-Swing Recovery bekleme suresi aktif olmalidir!");

            // 4) Sovalye (HighGuard_VomTag) ile Cift El Yikici (TwoHand_Juggernaut) stilleri net olarak farklidir!
            UnityEngine.Vector2 knightGuard = Stage1DirectionalCombatBridge.GetDefaultStanceGuardAngles(
                CombatMartialStance.HighGuard_VomTag);
            UnityEngine.Vector2 juggernautGuard = Stage1DirectionalCombatBridge.GetDefaultStanceGuardAngles(
                CombatMartialStance.TwoHand_Juggernaut);
            Assert.That(UnityEngine.Vector2.Distance(knightGuard, juggernautGuard), Is.GreaterThan(0.85f),
                "HighGuard_VomTag (Sag-On Dik Guard) ile TwoHand_Juggernaut (Sol-Ust Bas Ustu Zornhau) duruslari birbirinden tamamen farkli olmalidir!");

            combat.NotifySuccessfulParryOrClash(new UnityEngine.Vector2(0.3f, 0.4f), openRiposteWindow: true);
            Assert.That(combat.RiposteWindowTimer, Is.GreaterThan(1.0f),
                "Basarili blok veya kilic carpismasi sonrasi Usta Kontra (Riposte) penceresi acilmalidir!");

            // 5) Sag Tik (RMB) Blok Tasima Hizi ve Savurma Eylemsizligi Silah Agirligina Gore Degismelidir!
            var rapierCombat = new Stage1DirectionalCombatBridge();
            rapierCombat.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Rapier, CombatMartialStance.HighGuard_VomTag);
            UnityEngine.Vector2 rapierStartBlade = rapierCombat.CurrentBladeAnglesRad;
            float rYaw = 0f, rPitch = 0f;
            for (int f = 0; f < 5; f++)
            {
                rapierCombat.StepCombatAndCameraInput(
                    -1.4f, -1.4f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref rYaw, ref rPitch, out _, out _, out _);
            }
            float rapierGuardShift = UnityEngine.Vector2.Distance(rapierStartBlade, rapierCombat.CurrentBladeAnglesRad);

            var heavyCombat = new Stage1DirectionalCombatBridge();
            heavyCombat.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Greatsword, CombatMartialStance.HighGuard_VomTag);
            UnityEngine.Vector2 heavyStartBlade = heavyCombat.CurrentBladeAnglesRad;
            float hYaw = 0f, hPitch = 0f;
            for (int f = 0; f < 5; f++)
            {
                heavyCombat.StepCombatAndCameraInput(
                    -1.4f, -1.4f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref hYaw, ref hPitch, out _, out _, out _);
            }
            float heavyGuardShift = UnityEngine.Vector2.Distance(heavyStartBlade, heavyCombat.CurrentBladeAnglesRad);
            Assert.That(heavyGuardShift, Is.LessThan(rapierGuardShift * 0.45f),
                "Sag tik (RMB) blok yaparken 5.6kg Agir Kilic (Greatsword), 0.95kg Rapier'e gore cok daha yavas ve agir hareket etmelidir!");

            // 6) Kilicin agirligina gore oyuncuyu savurma (PendingBodyMomentumLocalVel & Kamera cekisi) orani:
            rapierCombat.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Rapier, CombatMartialStance.HighGuard_VomTag);
            heavyCombat.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Greatsword, CombatMartialStance.TwoHand_Juggernaut);
            float rapierPeakBodyPull = 0f, heavyPeakBodyPull = 0f;
            float rapierYawStart = 0f, rapierYawEnd = 0f, heavyYawStart = 0f, heavyYawEnd = 0f;
            for (int f = 0; f < 22; f++)
            {
                float mx = f == 0 ? 1.8f : 0f;
                rapierCombat.StepCombatAndCameraInput(
                    mx, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref rapierYawEnd, ref rPitch, out _, out _, out _);
                heavyCombat.StepCombatAndCameraInput(
                    mx, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref heavyYawEnd, ref hPitch, out _, out _, out _);
                rapierPeakBodyPull = System.Math.Max(rapierPeakBodyPull, rapierCombat.PendingBodyMomentumLocalVel.magnitude);
                heavyPeakBodyPull = System.Math.Max(heavyPeakBodyPull, heavyCombat.PendingBodyMomentumLocalVel.magnitude);
            }
            Assert.That(heavyPeakBodyPull, Is.GreaterThan(rapierPeakBodyPull * 2.5f),
                "5.6kg Agir Kilic savruldugunda oyuncunun govdesini 0.95kg Rapier'den en az 2.5 kat daha guclu savurmalidir!");
            Assert.That(System.Math.Abs(heavyYawEnd - heavyYawStart), Is.GreaterThan(System.Math.Abs(rapierYawEnd - rapierYawStart) * 2.0f),
                "5.6kg Agir Kilic savruldugunda oyuncunun omuz/bakis acisini hafif kilictan cok daha fazla cekmelidir!");

            // 7) Sag Tik (RMB) Blok Yonu: Kilic ucu ileri (+Z) degil, gelen saldiri duzlemine DIK/YAN (Crosswise Barrier) tutulmalidir!
            var dummyCamGo = new UnityEngine.GameObject("TestCombatCam");
            var dummyCam = dummyCamGo.AddComponent<UnityEngine.Camera>();
            var dummyPivotGo = new UnityEngine.GameObject("TestWeaponPivot");
            dummyPivotGo.transform.SetParent(dummyCamGo.transform, worldPositionStays: false);
            try
            {
                var parryOrientCombat = new Stage1DirectionalCombatBridge();
                parryOrientCombat.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Longsword, CombatMartialStance.HighGuard_VomTag);
                float pYaw = 0f, pPitch = 0f;
                for (int f = 0; f < 10; f++)
                {
                    parryOrientCombat.StepCombatAndCameraInput(
                        -0.8f, 0.2f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                        canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                        ref pYaw, ref pPitch, out _, out _, out _);
                    parryOrientCombat.ApplyInertialWeaponTransform(
                        dummyPivotGo.transform, dummyCam, UnityEngine.Vector3.zero, UnityEngine.Quaternion.identity, isFirstPersonMode: true);
                }
                float forwardDot = UnityEngine.Mathf.Abs(UnityEngine.Vector3.Dot(dummyPivotGo.transform.up, dummyCamGo.transform.forward));
                Assert.That(forwardDot, Is.LessThan(0.25f),
                    "RMB blok sirasinda kilic ucu ileriye (+Z) degil, saldiri yonune dik/capraz yan siper bariyeri olarak tutulmalidir!");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dummyPivotGo);
                UnityEngine.Object.DestroyImmediate(dummyCamGo);
            }

            // 8) Kutle & Momentum Blok Yarilmasi (GuardCrushedByMass) vs. Son Anda Saptirma (MasterDeflect):
            var lightDefender = new Stage1DirectionalCombatBridge();
            lightDefender.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Rapier, CombatMartialStance.HighGuard_VomTag);
            float ldYaw = 0f, ldPitch = 0f;
            // Sabit (statik) RMB blok: fare son anda saptirma yapmiyor (mx=0, my=0)
            for (int f = 0; f < 25; f++)
            {
                lightDefender.StepCombatAndCameraInput(
                    0f, 0f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref ldYaw, ref ldPitch, out _, out _, out _);
            }
            Assert.That(lightDefender.IsActiveDeflectWindow, Is.False);
            UnityEngine.Vector2 guardDir = lightDefender.CurrentBladeAnglesRad.normalized;
            ParryResolutionOutcome crushOutcome = lightDefender.EvaluateIncomingStrikeAgainstPlayerGuard(
                attackerWeaponMassKg: 5.40f, attackerSwingSpeedMps: 7.2f,
                incomingAttackDirUnit: guardDir, playerMissingArm: false,
                out float crushBleedDamage, out _);
            Assert.That(crushOutcome, Is.EqualTo(ParryResolutionOutcome.GuardCrushedByMass),
                "0.95kg Ince Kilic (Rapier) ile 5.40kg Agir Kilic darbesini sabit (statik) bloklamak imkansiz olmali ve blok yarilmalidir!");
            Assert.That(crushBleedDamage, Is.GreaterThan(5f),
                "Blok yarildiginda (GuardCrushedByMass) oyuncuya sizan darbe hasari uygulanmalidir!");

            // Simdi son anda RMB basiliyken ters/capraz yone hizli fare hareketi (Active Deflect Flick) yapalim:
            var lightDeflectDefender = new Stage1DirectionalCombatBridge();
            lightDeflectDefender.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Rapier, CombatMartialStance.HighGuard_VomTag);
            lightDeflectDefender.StepCombatAndCameraInput(
                -1.35f, 0.65f, holdingLmb: false, holdingRmb: true, releasedLmb: false,
                canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                ref ldYaw, ref ldPitch, out _, out _, out _);
            Assert.That(lightDeflectDefender.IsActiveDeflectWindow, Is.True,
                "RMB basiliyken son anda yapilan hizli yonlendirme (flick) Saptirma (Active Deflect) penceresini acmalidir!");
            ParryResolutionOutcome deflectOutcome = lightDeflectDefender.EvaluateIncomingStrikeAgainstPlayerGuard(
                attackerWeaponMassKg: 5.40f, attackerSwingSpeedMps: 7.2f,
                incomingAttackDirUnit: guardDir, playerMissingArm: false,
                out float deflectBleedDamage, out _);
            Assert.That(deflectOutcome, Is.EqualTo(ParryResolutionOutcome.MasterDeflect),
                "Son anda yapilan Saptirma (MasterDeflect) ile 0.95kg Rapier bile 5.40kg Agir Kilic darbesinin yonunu saptirabilmelidir!");
            Assert.That(deflectBleedDamage, Is.EqualTo(0f));
            Assert.That(lightDeflectDefender.RiposteWindowTimer, Is.GreaterThan(1.5f));

            // 9) Oyuncunun Kilici Bloklandiginda Fiziksel Tepkiler (CrushedEnemyBlock, GlancingDeflection, HardReboundBounce):
            var heavyAttacker = new Stage1DirectionalCombatBridge();
            heavyAttacker.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Greatsword, CombatMartialStance.TwoHand_Juggernaut);
            float haYaw = 0f, haPitch = 0f;
            for (int f = 0; f < 8; f++)
            {
                heavyAttacker.StepCombatAndCameraInput(
                    f == 0 ? 1.8f : 0.4f, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref haYaw, ref haPitch, out _, out _, out _);
            }
            PlayerBlockedReactionType heavyVsLightReaction = heavyAttacker.ResolvePlayerAttackAgainstEnemyBlock(
                defenderWeaponMassKg: 1.40f, defenderGuardDirUnit: new UnityEngine.Vector2(1f, 0f),
                defenderDidActiveDeflect: false, playerMissingArm: false, out _);
            Assert.That(heavyVsLightReaction, Is.EqualTo(PlayerBlockedReactionType.CrushedEnemyBlock),
                "5.60kg Agir Kilic hizla savruldugunda hafif dusman blogunu yarip gecmelidir (CrushedEnemyBlock)!");

            var lightAttacker = new Stage1DirectionalCombatBridge();
            lightAttacker.SetWeaponArchetypeAndStance(CombatWeaponArchetype.Rapier, CombatMartialStance.Fencing_Punta);
            for (int f = 0; f < 6; f++)
            {
                lightAttacker.StepCombatAndCameraInput(
                    f == 0 ? 1.2f : 0f, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref haYaw, ref haPitch, out _, out _, out _);
            }
            PlayerBlockedReactionType deflectReaction = lightAttacker.ResolvePlayerAttackAgainstEnemyBlock(
                defenderWeaponMassKg: 1.85f, defenderGuardDirUnit: new UnityEngine.Vector2(0f, 1f),
                defenderDidActiveDeflect: true, playerMissingArm: false, out _);
            Assert.That(deflectReaction, Is.EqualTo(PlayerBlockedReactionType.GlancingDeflection),
                "Dusman saptirma yaptiginda veya egik aciyla carpildiginda oyuncunun kilici yana kaymalidir (GlancingDeflection)!");
            Assert.That(lightAttacker.ReboundTimer, Is.GreaterThan(0.10f));

            for (int f = 0; f < 6; f++)
            {
                lightAttacker.StepCombatAndCameraInput(
                    f == 0 ? 1.2f : 0f, 0f, holdingLmb: true, holdingRmb: false, releasedLmb: false,
                    canEngageCombat: true, weaponMassScale: 1.0f, deltaTime: 0.016f,
                    ref haYaw, ref haPitch, out _, out _, out _);
            }
            PlayerBlockedReactionType bounceReaction = lightAttacker.ResolvePlayerAttackAgainstEnemyBlock(
                defenderWeaponMassKg: 2.80f, defenderGuardDirUnit: lightAttacker.CurrentSlashDirUnit,
                defenderDidActiveDeflect: false, playerMissingArm: false, out _);
            Assert.That(bounceReaction, Is.EqualTo(PlayerBlockedReactionType.HardReboundBounce),
                "Hafif kilic saglam bir bloga dik carptiginda geriye dogru sert sekmelidir (HardReboundBounce)!");
            Assert.That(lightAttacker.ReboundTimer, Is.GreaterThan(0.15f));
#endif

            var (voxels, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(-1, -1);
            int oreVoxels = 0;
            int bedrockCoreVoxels = 0;
            for (int i = 0; i < voxels.Length; i++)
            {
                byte matId = VoxelBitUtility.GetMaterialId(voxels[i]);
                if (MaterialIdCatalog.IsVacuumImmuneResonanceOreOrGem(matId))
                {
                    oreVoxels++;
                }
                else if (matId == MaterialIdCatalog.Bedrock)
                {
                    bedrockCoreVoxels++;
                }
            }
            Assert.That(oreVoxels, Is.GreaterThan(0), "Yeralti katmaninda (y=4..10) 14 cevher tablosundan damarlar uretilmelidir!");
            Assert.That(bedrockCoreVoxels, Is.GreaterThan(0), "Yuzen adanin derin cekirdek omurgasinda (y<=4) kirilmaz Bedrock bulunmalidir!");

            var (_, seFluids) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(0, -1);
            int unsettledBasinFluidCount = 0;
            for (int i = 0; i < seFluids.Length; i++)
            {
                if (seFluids[i] != 0 && !new FluidCell16(seFluids[i]).IsSettled)
                {
                    unsettledBasinFluidCount++;
                }
            }
            Assert.That(unsettledBasinFluidCount, Is.GreaterThan(0), "Guneydogu chunk (0,-1) icinde su ve lav cukur icinde aktif (isSettled=false) olarak dogmalidir!");

            var holster = new BodyHolsterStateMachine();
            Assert.That(holster.ActiveDrawnSlot, Is.EqualTo(HolsterSlotIndex.None));
            holster.RequestDrawSlot(HolsterSlotIndex.WaistLeft_Slot1);
            holster.StepHolster(1.0f);
            Assert.That(holster.ActiveDrawnSlot, Is.EqualTo(HolsterSlotIndex.WaistLeft_Slot1));
            float sheatheSec = holster.RequestSheatheToEmptyHands();
            Assert.That(sheatheSec, Is.GreaterThan(0f));
            holster.StepHolster(1.0f);
            Assert.That(holster.ActiveDrawnSlot, Is.EqualTo(HolsterSlotIndex.None));

            // Yuzen ada (lowestSolidY > 0, YMajorChunk) uzerinde 1 yuzey blogu kirildiginda adanin tamami YIKILMAMALIDIR!
            voxels[(96 << 8) | (8 << 4) | 8] = 0u;
            var collapseSys = new StructuralCollapseSystem();
            var islandClusters = new FallingStructureClusterComponent[GreedyBoxFractureJob.MaxCompoundBoxes];
            collapseSys.EvaluateAndFracture(
                voxels, 16, StratocraftFloatingIslandWorldGen.MaxEditableVoxelY, 16, supportFloorY: 0, Vector3.Zero, Vector3.Zero,
                islandClusters, out int islandCollapsed, VoxelGridMemoryLayout.YMajorChunk);
            Assert.That(islandCollapsed, Is.EqualTo(0), "Yuzen adada 1 blok kirildiginda adanin omurgasi cökmemelidir!");
        }

        [Test]
        public void Devir025_Continent100x_Depth10x_12Biomes_GroundedAStar_AndOxygenTorch3x_OperateCorrectly()
        {
            // 1) 100x Kita Yari Capi (150.000m = 300km x 300km) ve 10x Yeralti Derinligi (160m tavan, 96m yuzey, 4m manto)
            Assert.That(StratocraftFloatingIslandWorldGen.ContinentMaxRadiusMeters, Is.GreaterThanOrEqualTo(150000.0f));
            Assert.That(StratocraftFloatingIslandWorldGen.MaxEditableVoxelY, Is.GreaterThanOrEqualTo(160));
            Assert.That(StratocraftFloatingIslandWorldGen.DefaultSurfaceBaseY, Is.EqualTo(96));
            Assert.That(StratocraftFloatingIslandWorldGen.DeepMantleFloorY, Is.EqualTo(4));

            float centerSurfY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(0f, 0f);
            float crustThickness = centerSurfY - StratocraftFloatingIslandWorldGen.DeepMantleFloorY;
            Assert.That(crustThickness, Is.GreaterThanOrEqualTo(85.0f),
                "Kita dikey kabuk kalinligi en az 85m-100m (eski 8.5m kalinligin 10+ kati) olmalidir!");

            // 2) 12 Biyom Cesitliligi (Biyom 0..11)
            var discoveredBiomes = new HashSet<int>();
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(0f, 0f));            // 0: Zumrut Baslangic Vadisi
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(-96f, 96f));         // 1: Demir Agaci Ormani
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(96f, 96f));          // 2: Karstik Kirectasi Dudenleri
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(96f, -96f));         // 3: Zehirli Turba & Asit Batakligi
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(0f, 650f));          // 4: Kuzey Buzul Siradaglari
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(-96f, -96f));        // 5: Kristal Kanyon
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(-950f, -650f));      // 6: Kizil Kumtasi Kanyonu
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(1400f, -150f));      // 8: Volkanik Kaldera
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(-1200f, 700f));      // 10: Ucan Gokyuzu Adalari
            discoveredBiomes.Add(StratocraftFloatingIslandWorldGen.GetBiomeId(148500f, 0f));       // 11: Astral Hiclik Ucurumu
            Assert.That(discoveredBiomes.Count, Is.GreaterThanOrEqualTo(8));
            Assert.That(discoveredBiomes.Contains(10), Is.True, "Biyom 10 (Ucan Gokyuzu Adalari) algilanmalidir!");
            Assert.That(discoveredBiomes.Contains(11), Is.True, "148.5km yaricapta Biyom 11 (Astral Hiclik Siniri) algilanmalidir!");

            // 3) Kapali Magara Oksijen BFS Hazirligi ve Mesale 3x Oksijen Tuketimi (Anayasa Bolum 6.5: 1 + 2 * N_fire = 3x)
            var oxSys = new EnclosedOxygenFloodFillSystem();
            var vitalsNoTorch = CharacterVitalsComponent.CreateDefault();
            var vitalsWithTorch = CharacterVitalsComponent.CreateDefault();
            oxSys.StepOxygen(ref vitalsNoTorch, connectedAirVoxels: 2, isHoldingLitTorch: false, deltaTime: 1.0f);
            oxSys.StepOxygen(ref vitalsWithTorch, connectedAirVoxels: 2, isHoldingLitTorch: true, deltaTime: 1.0f);
            float drainNoTorch = 100f - vitalsNoTorch.LungOxygenPercent;
            float drainWithTorch = 100f - vitalsWithTorch.LungOxygenPercent;
            Assert.That(drainWithTorch, Is.EqualTo(drainNoTorch * 3.0f).Within(0.01f),
                "Yanan mesale kapali magarada oksijen tuketim hizini tam 3 katina (1 + 2*N_fire) cikarmalidir!");

            // 4) Grounded Voxel A*: Ucamayan (canFly=false) yaratik boslukta (havada) yuruyemez; ucan (canFly=true) ucabilir
            var navChunk = new VoxelChunkComponent(0, 0);
            var floorStone = new VoxelCell(VoxelBitUtility.PackStandard(MaterialIdCatalog.Stone, 127, 1, 0, BlokKokenDurumu.DogalKutle, 0));
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    navChunk.SetVoxel(x, 0, z, floorStone);
                }
            }
            var groundWaypoints = new List<PathNodeCoord>();
            DestructibleNavSpanAStar.FindPath(
                navChunk, new PathNodeCoord(1, 1, 1), new PathNodeCoord(6, 5, 6),
                moveSpeedMps: 4.5f, siegeDps: 50f, isSanctumBoss: false, outPath: groundWaypoints, canFly: false);
            Assert.That(groundWaypoints.Count, Is.GreaterThan(0));
            Assert.That(groundWaypoints[groundWaypoints.Count - 1].Y, Is.EqualTo(1),
                "Ucamayan kara yaratigi (canFly=false) y=5 bosluguna havada yuruyerek tirmanamaz, y=1 zemininde kalir!");

            var flyWaypoints = new List<PathNodeCoord>();
            bool flyerCanReachMidAir = DestructibleNavSpanAStar.FindPath(
                navChunk, new PathNodeCoord(1, 1, 1), new PathNodeCoord(6, 5, 6),
                moveSpeedMps: 8.5f, siegeDps: 50f, isSanctumBoss: false, outPath: flyWaypoints, canFly: true);
            Assert.That(flyerCanReachMidAir, Is.True);
            Assert.That(flyWaypoints[flyWaypoints.Count - 1].Y, Is.EqualTo(5),
                "Ucan yaratik (canFly=true) 3B boslukta y=5 noktasina dogrudan ucabilir!");
        }

        [Test]
        public void Devir037_PhysicsIntactImpact_DirectionalTorque_AndBranchingCaves_OperateCorrectly()
        {
            // 1) Alcaktan dusen saglam malzeme (dropHeight <= 2.55m, Phi < 0.45) MOLOZ OLMAZ; kendi maddesi/sekli olarak yere oturur!
            bool stayIntactLowDrop = StructuralCollapseSystem.ShouldMaterialStayIntactOnImpact(
                MaterialIdCatalog.StoneBrick,
                dropHeightMeters: 1.4f,
                impactFractureRatioPhi: 0.18f);
            Assert.That(stayIntactLowDrop, Is.True,
                "Alcaktan dusen saglam StoneBrick blogu moloza (ShapeId=63) donusmemeli, kendi maddesi olarak kalmalidir!");

            bool stayIntactHighDrop = StructuralCollapseSystem.ShouldMaterialStayIntactOnImpact(
                MaterialIdCatalog.StoneBrick,
                dropHeightMeters: 8.5f,
                impactFractureRatioPhi: 0.82f);
            Assert.That(stayIntactHighDrop, Is.False,
                "Yuksekten sert dusen (Phi >= 0.45, h > 2.55m) kutle kirilarak moloza donusmelidir!");

            uint[] chunk = new uint[StratocraftConstants.VoxelsPerChunk];
            uint bedrock = VoxelBitUtility.PackStandard(MaterialIdCatalog.Bedrock, 127, 1, 0, BlokKokenDurumu.DogalKutle, 0);
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    chunk[(0 << 8) | (z << 4) | x] = bedrock;
                }
            }

            int intactPlaced = StructuralCollapseSystem.SettleClusterAsIntactBlocks(
                chunk, 16, 256, 16,
                settleLocalX: 6, settleLocalY: 3, settleLocalZ: 6,
                sourceVoxelCount: 3,
                dominantMaterialId: MaterialIdCatalog.OakWood,
                dominantShapeId: ArchitecturalShapeCatalog.OctagonalColumn);
            Assert.That(intactPlaced, Is.EqualTo(3));
            uint sampleIntact = chunk[(1 << 8) | (6 << 4) | 6];
            Assert.That(VoxelBitUtility.GetMaterialId(sampleIntact), Is.EqualTo(MaterialIdCatalog.OakWood));
            Assert.That(VoxelBitUtility.GetShapeId(sampleIntact), Is.EqualTo(ArchitecturalShapeCatalog.OctagonalColumn));

            // 2) Yeni dallanan 3B solucan magara agi: eski (wx & 3) == 2 izgara duvarlari olmadan kesintisiz uzanir ve kendi kendine cokmez!
            var (caveChunk, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(0, 0);
            int crossGridOpenVoxels = 0;
            for (int y = 26; y <= 72; y++)
            {
                for (int z = 0; z < 16; z++)
                {
                    for (int x = 0; x < 16; x++)
                    {
                        if (((x & 3) == 2 || (z & 3) == 2) && VoxelBitUtility.GetMaterialId(caveChunk[(y << 8) | (z << 4) | x]) == MaterialIdCatalog.Air)
                        {
                            crossGridOpenVoxels++;
                        }
                    }
                }
            }
            Assert.That(crossGridOpenVoxels, Is.GreaterThan(20),
                "Magaralar 4m'de bir yapay izgara duvarlariyla bolunmemeli; (wx & 3) == 2 koordinatlarindan kesintisiz gecmelidir!");

            var collapseSys = new StructuralCollapseSystem();
            var clusters = new FallingStructureClusterComponent[GreedyBoxFractureJob.MaxCompoundBoxes];
            collapseSys.EvaluateAndFracture(
                caveChunk, 16, StratocraftFloatingIslandWorldGen.MaxEditableVoxelY, 16,
                supportFloorY: 0, Vector3.Zero, Vector3.Zero, clusters, out int naturalCaveCollapsed, VoxelGridMemoryLayout.YMajorChunk);
            Assert.That(naturalCaveCollapsed, Is.EqualTo(0),
                "Dogal dallanan magaralar kemer ve litostatik kusatma sayesinde kendi kendine asla cokmemelidir!");
        }

        [Test]
        public void Devir046_CavesHaveZeroFloatingPillars_RareSurfaceEntrances_AndWatertightSubChunk96Seam()
        {
            // 1) Magaralarda havada asili duran ince sutun/kaya parcasi (altinda ve ustunde bosluk olan kopuk parca) olusmamalidir!
            (int cx, int cz)[] sampleChunks = { (0, 0), (-1, 1), (-3, 2), (2, -2), (-2, -3), (3, 1) };
            int floatingSliverCount = 0;
            foreach (var (cx, cz) in sampleChunks)
            {
                var (vox, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(cx, cz);
                for (int lz = 0; lz < 16; lz++)
                {
                    for (int lx = 0; lx < 16; lx++)
                    {
                        int wx = cx * 16 + lx;
                        int wz = cz * 16 + lz;
                        int maxCaveY = (int)System.MathF.Floor(StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(wx, wz)) - 3;
                        int col = (lz << 4) | lx;
                        int y = 6;
                        while (y <= maxCaveY)
                        {
                            if (vox[(y << 8) | col] == 0u) { y++; continue; }
                            int s0 = y;
                            bool perm = false;
                            while (y <= maxCaveY && vox[(y << 8) | col] != 0u)
                            {
                                if (VoxelBitUtility.GetOriginState(vox[(y << 8) | col]) == BlokKokenDurumu.KaliciYapi) perm = true;
                                y++;
                            }
                            int s1 = y - 1;
                            if (!perm && vox[((s0 - 1) << 8) | col] == 0u && vox[((s1 + 1) << 8) | col] == 0u && (s1 - s0 + 1) <= 4)
                            {
                                floatingSliverCount++;
                            }
                        }
                    }
                }
            }
            Assert.That(floatingSliverCount, Is.EqualTo(0),
                "Magaralarda havada duran sutun veya ince kaya parcasi (altinda ve ustunde bosluk olan) asla olusmamalidir!");

            // 2) Yuzeye acilan dogal magara girisleri seyrek olmali, kuru yamacta cikmali ve yeraltina gercek bosluk acmalidir!
            int activeEntrances = 0;
            bool verifiedOpenMouthAndDeepRamp = false;
            for (int mz = -2; mz <= 1; mz++)
            {
                for (int mx = -2; mx <= 1; mx++)
                {
                    if (StratocraftFloatingIslandWorldGen.TryGetMacroRegionCaveEntrance(
                            mx, mz, out float mouthX, out float mouthZ, out float dirX, out float dirZ, out float mouthTopH))
                    {
                        activeEntrances++;
                        Assert.That(mouthTopH, Is.GreaterThanOrEqualTo(StratocraftFloatingIslandWorldGen.SeaLevelY + 3.0f),
                            "Dogal magara girisleri asla su altinda veya gol kiyisinda acilmamalidir!");

                        if (!verifiedOpenMouthAndDeepRamp)
                        {
                            int mWx = (int)System.MathF.Round(mouthX + dirX * 2.0f);
                            int mWz = (int)System.MathF.Round(mouthZ + dirZ * 2.0f);
                            int mCx = mWx >= 0 ? (mWx >> 4) : -(((-mWx) + 15) >> 4);
                            int mCz = mWz >= 0 ? (mWz >> 4) : -(((-mWz) + 15) >> 4);
                            var (mVox, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(mCx, mCz);
                            int mLx = mWx - mCx * 16;
                            int mLz = mWz - mCz * 16;
                            int mY = (int)System.MathF.Round(mouthTopH - 0.5f);
                            Assert.That(VoxelBitUtility.GetMaterialId(mVox[(mY << 8) | (mLz << 4) | mLx]), Is.EqualTo(MaterialIdCatalog.Air),
                                "Dogal magara girisinin yuzey agzi oyuncunun yuruyerek girebilecegi sekilde acik hava olmalidir!");
                            verifiedOpenMouthAndDeepRamp = true;
                        }
                    }
                }
            }
            Assert.That(activeEntrances, Is.InRange(2, 10),
                "Dogal yuzey magara girisleri ne sifir olmali ne de her yerde cikacak kadar sik olmalidir!");
            Assert.That(verifiedOpenMouthAndDeepRamp, Is.True);

            // 3) Y=95..96 alt-chunk sinirinda su emilimi hem subY=5 hem subY=6 maskesini isaretlemeli ve ucgen eksiltmemelidir!
            var worldMap = new Dictionary<(int cx, int cz), uint[]>();
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    var (v, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(dx, dz - 4);
                    worldMap[(dx, dz - 4)] = v;
                }
            }
            var soilSys = new SoilMoistureAndMudSystem();
            ushort[] testFluids = new ushort[StratocraftConstants.VoxelsPerChunk];
            // Y=96 (subY=6 alt siniri) uzerine su koyarak Y=95 (subY=5 ust siniri) topragin islanmasini tetikle:
            int testIdx96 = (96 << 8) | (8 << 4) | 8;
            worldMap[(0, -4)][(95 << 8) | (8 << 4) | 8] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 96, 0, 0, BlokKokenDurumu.DogalKutle, 0);
            worldMap[(0, -4)][testIdx96] = 0u;
            testFluids[testIdx96] = FluidCell16.Pack(FluidType.Water, 180, isSettled: false, pressureHead: 0).RawValue;

            soilSys.StepChunkSoilInfiltration(0, -4, worldMap[(0, -4)], testFluids, 160, out ushort dirtySubMask, out _);
            Assert.That((dirtySubMask & ((1 << 5) | (1 << 6))), Is.EqualTo((1 << 5) | (1 << 6)),
                "Y=95/96 alt-chunk sinirindaki toprak islanmasi hem subY=5 hem subY=6 dilimlerini guncellemelidir!");

            var fullTris = new List<FacetedVoxelTriangle>(4096);
            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                0, -4, 160, worldMap, fullTris, minY: 64, soilMoistureChunks: soilSys.SoilMoistureChunks);

            int slicedTriTotal = 0;
            var sliceScratch = new List<FacetedVoxelTriangle>(1024);
            for (int subY = 4; subY < 10; subY++)
            {
                sliceScratch.Clear();
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    0, -4, (subY + 1) * 16, worldMap, sliceScratch, minY: subY * 16, soilMoistureChunks: soilSys.SoilMoistureChunks);
                slicedTriTotal += sliceScratch.Count;
            }
            Assert.That(slicedTriTotal, Is.EqualTo(fullTris.Count),
                "Alt-chunk dilimli orme (subY=4..9) ile tam-gecis orme (64..160) tek bir ucgen bile kaybetmeden birebir eslesmelidir!");
        }

        [Test]
        public void Devir048_MudMoistureVertexTransfer_AntiElevatorCollision_AndStaminaRegenDelay_OperateCorrectly()
        {
            // 1) IP-1: Islanan Grass/Dirt hucrelerinin doygunlugu (1..120) Dual Contouring arazi ucgenlerinin Temperature kanalina tasinmalidir!
            var worldMap = new Dictionary<(int cx, int cz), uint[]>();
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    uint[] flatVox = new uint[StratocraftConstants.VoxelsPerChunk];
                    for (int lz = 0; lz < 16; lz++)
                    {
                        for (int lx = 0; lx < 16; lx++)
                        {
                            int col = (lz << 4) | lx;
                            for (int y = 70; y <= 79; y++)
                            {
                                flatVox[(y << 8) | col] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                            }
                            flatVox[(80 << 8) | col] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 96, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                        }
                    }
                    worldMap[(dx, dz)] = flatVox;
                }
            }

            var soilSys = new SoilMoistureAndMudSystem();
            ushort[] fluids = new ushort[StratocraftConstants.VoxelsPerChunk];
            for (int lz = 6; lz <= 9; lz++)
            {
                for (int lx = 6; lx <= 9; lx++)
                {
                    fluids[(81 << 8) | (lz << 4) | lx] = FluidCell16.Pack(FluidType.Water, 220, isSettled: false, pressureHead: 0).RawValue;
                }
            }
            for (int tick = 0; tick < 8; tick++)
            {
                soilSys.StepChunkSoilInfiltration(0, 0, worldMap[(0, 0)], fluids, 96, out _, out _);
            }

            var terrainTris = new List<FacetedVoxelTriangle>(1024);
            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                0, 0, 96, worldMap, terrainTris, minY: 64, soilMoistureChunks: soilSys.SoilMoistureChunks);

            byte maxMudTemp = 0;
            for (int i = 0; i < terrainTris.Count; i++)
            {
                if ((terrainTris[i].MaterialId == MaterialIdCatalog.Grass || terrainTris[i].MaterialId == MaterialIdCatalog.Dirt) &&
                    terrainTris[i].Temperature <= 120 && terrainTris[i].Temperature > maxMudTemp)
                {
                    maxMudTemp = terrainTris[i].Temperature;
                }
            }
            Assert.That(maxMudTemp, Is.GreaterThanOrEqualTo(40),
                "IP-1: Su emen Grass/Dirt arazi ucgenleri Temperature=0 kalmamali; camur doygunlugu (1..120) ucgenlere aktarilmalidir!");

            // 2) IP-4: Stamina harcamasi (Sprint / Slide) aninda dolmamali; StaminaRegenDelaySeconds suresi boyunca bekleyip ardindan yenilenmelidir!
            var controller = new PhysicalCharacterControllerSystem();
            var vitals = CharacterVitalsComponent.CreateDefault();
            var moveState = CharacterMovementState.CreateDefault();
            bool slideOk = PhysicalCharacterControllerSystem.TryInitiateSlide(ref moveState, ref vitals, (0f, 1f));
            Assert.That(slideOk, Is.True);
            float afterSlideStamina = vitals.Stamina;
            Assert.That(afterSlideStamina, Is.EqualTo(85.0f).Within(0.01f));
            Assert.That(vitals.StaminaRegenDelaySeconds, Is.GreaterThanOrEqualTo(0.85f));

            // Kayma bittikten sonra 0.40 sn dinlenmede gecikme sayaci henuz sifirlanmadigi icin stamina sabit kalmalidir:
            moveState.SlideRemainingSeconds = 0f;
            moveState.Stance = CharacterStance.Standing;
            controller.StepMovement(ref moveState, ref vitals, CharacterStance.Standing, (0f, 0f), availableVoxelHeadroomBlocks: 3, deltaTime: 0.40f);
            Assert.That(vitals.Stamina, Is.EqualTo(afterSlideStamina).Within(0.01f),
                "IP-4: Efor sonrasinda StaminaRegenDelaySeconds dolmadan stamina aninda dolmaya baslamamalidir!");

            // 1.20 sn daha dinlenildiginde gecikme biter ve stamina yukselir:
            controller.StepMovement(ref moveState, ref vitals, CharacterStance.Standing, (0f, 0f), availableVoxelHeadroomBlocks: 3, deltaTime: 1.20f);
            Assert.That(vitals.Stamina, Is.GreaterThan(afterSlideStamina + 4.0f),
                "IP-4: Dinlenme gecikmesi dolduktan sonra stamina normal hizda yenilenmelidir!");

#if UNITY_5_3_OR_NEWER
            // 3) IP-2: Alçak magara tavanina ziplarken ve agac govdesine ileri/geri yururken tepeye isinlanma ("Asansor Bug'i") yasanmamalidir!
            var caveChunks = new Dictionary<(int cx, int cz), uint[]>();
            uint[] caveVox = new uint[StratocraftConstants.VoxelsPerChunk];
            uint stoneBlock = VoxelBitUtility.PackStandard(MaterialIdCatalog.Stone, 127, 1, 0, BlokKokenDurumu.DogalKutle, 0);
            uint woodBlock = VoxelBitUtility.PackStandard(MaterialIdCatalog.OakWood, 127, 1, 0, BlokKokenDurumu.DogalKutle, 0);
            for (int lz = 0; lz < 16; lz++)
            {
                for (int lx = 0; lx <= 15; lx++)
                {
                    int col = (lz << 4) | lx;
                    caveVox[(74 << 8) | col] = stoneBlock; // Zemin ust yuzeyi = 75.0
                    // Y=75 ve Y=76 koridor boslugu (2m yukseklik); Y=77..90 kalin magara tavani (Y=90 ustu yuzey):
                    if (lx >= 6)
                    {
                        for (int y = 77; y <= 90; y++)
                        {
                            caveVox[(y << 8) | col] = stoneBlock;
                        }
                    }
                }
            }
            // (x=4, z=8) konumuna Y=75..81 arasi 7m yuksekliginde 1x1 agac govdesi dik:
            for (int y = 75; y <= 81; y++)
            {
                caveVox[(y << 8) | (8 << 4) | 4] = woodBlock;
            }
            caveChunks[(0, 0)] = caveVox;

            // a) Tavan altinda ziplayan oyuncu (refY = 76.2) icin zemin yuksekligi ASLA tavanin ustu (91.0) olmamali, koridor tabani (75.0) kalmalidir!
            float corridorGroundY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(caveChunks, 7.5f, 8.5f, refY: 76.2f);
            Assert.That(corridorGroundY, Is.EqualTo(75.0f).Within(0.05f),
                "IP-2: Dolu magara tavaninin ic kesiti asla zemin sanilip oyuncuyu yukari cekmemelidir!");

            // b) Tavana kafa carpma kontrolu (TryResolveCeilingHeadBonk) oyuncuyu Y=77 tavaninin altinda sinirlamalidir:
            var risingPos = new UnityEngine.Vector3(7.5f, 75.35f, 8.5f);
            bool hitCeiling = Stage1PlayerMovementBridge.TryResolveCeilingHeadBonk(caveChunks, ref risingPos, 1.8f, 0.34f);
            Assert.That(hitCeiling, Is.True);
            Assert.That(risingPos.y + 1.8f, Is.LessThanOrEqualTo(77.0f),
                "IP-2: Ziplayan oyuncunun basi Y=77 tavaninin icine girmemeli, tavan altinda tutulmalidir!");

            // c) Agac govdesine (x=4..5, z=8..9) hem ileri (+Z) hem geri (-Z) yururken IsHorizontalStepBlocked simetrik olarak gecisi engellemelidir:
            bool blockedForwardIntoTree = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(4.5f, 75.0f, 7.60f),
                next: new UnityEngine.Vector3(4.5f, 75.0f, 7.75f));
            bool blockedBackwardIntoTree = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(4.5f, 75.0f, 9.40f),
                next: new UnityEngine.Vector3(4.5f, 75.0f, 9.25f));
            Assert.That(blockedForwardIntoTree, Is.True, "IP-2: Agaca ileri (W) yururken govde icine sizma engellenmelidir!");
            Assert.That(blockedBackwardIntoTree, Is.True, "IP-2: Agaca geri geri (S) yururken govde icine sizma ve tepeye isinlanma engellenmelidir!");

            // d) Agac dibinde duran oyuncunun zemini agac tepesi (82.0) degil, gercek toprak zemini (75.0) olmalidir:
            float nearTreeGroundY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(caveChunks, 4.5f, 7.68f, refY: 75.0f);
            Assert.That(nearTreeGroundY, Is.EqualTo(75.0f).Within(0.05f),
                "IP-2: Agac dibindeki bilinear zemin orneklemesi agac tepesini (82m) yakalamamalidir!");

            // e) Ufak dogal tumsek (+0.68m..+0.96m, kesirli refY ve 2-katmanli Dirt+Grass SurfaceNets yamaci dahil) ve diz hizasi 1.0m basamak rahatca tirmanilabilmeli, 2.0m duvar engellenmelidir:
            caveVox[(74 << 8) | (4 << 4) | 1] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 100, 0, 0, BlokKokenDurumu.DogalKutle, 0); // iso top = 74.36m
            caveVox[(74 << 8) | (4 << 4) | 2] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);  // alt katman tam dolu toprak
            caveVox[(75 << 8) | (4 << 4) | 2] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 76, 0, 0, BlokKokenDurumu.DogalKutle, 0);  // iso top = 75.158m (+0.80m yamac)
            caveVox[(74 << 8) | (6 << 4) | 1] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 76, 0, 0, BlokKokenDurumu.DogalKutle, 0);   // iso top = 74.158m
            caveVox[(74 << 8) | (6 << 4) | 2] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);  // alt katman tam dolu toprak
            caveVox[(75 << 8) | (6 << 4) | 2] = VoxelBitUtility.PackStandard(MaterialIdCatalog.Grass, 68, 0, 0, BlokKokenDurumu.DogalKutle, 0);  // iso top = 75.08m (+0.92m 2-katman yamac)
            caveVox[(75 << 8) | (2 << 4) | 2] = stoneBlock; // top = 76.0m (+1.0m diz hizasi basamak, y=76..77 acik hava)
            caveVox[(75 << 8) | (12 << 4) | 2] = stoneBlock;
            caveVox[(76 << 8) | (12 << 4) | 2] = stoneBlock; // top = 77.0m (2m yuksek duvar)

            bool blockedOnNaturalBump = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(1.62f, 74.36f, 4.5f),
                next: new UnityEngine.Vector3(1.78f, 74.36f, 4.5f));
            bool blockedOnTwoLayerSlope = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(1.62f, 74.16f, 6.5f),
                next: new UnityEngine.Vector3(1.78f, 74.16f, 6.5f));
            bool blockedOnKneeBlockStep = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(1.62f, 75.0f, 2.5f),
                next: new UnityEngine.Vector3(1.78f, 75.0f, 2.5f));
            bool blockedOnTwoMeterWall = Stage1PlayerMovementBridge.IsHorizontalStepBlocked(
                caveChunks,
                cur: new UnityEngine.Vector3(1.62f, 75.0f, 12.5f),
                next: new UnityEngine.Vector3(1.78f, 75.0f, 12.5f));

            Assert.That(blockedOnNaturalBump, Is.False, "Kesirli Y (74.36m) konumundan dogal +0.80m tumsege yururken karakter ASLA takilmamalidir!");
            Assert.That(blockedOnTwoLayerSlope, Is.False, "Alt voksel Dirt(127) + ust voksel Grass(68 -> 75.08m) olan 2-katmanli SurfaceNets yamacina (+0.92m) yururken karakter ASLA takilmamalidir!");
            Assert.That(blockedOnKneeBlockStep, Is.False, "Diz hizasi 1.0m basamaga (75.0m -> 76.0m) ustu acikken karakter rahatca adim atabilmelidir!");
            Assert.That(blockedOnTwoMeterWall, Is.True, "2.0m yuksekligindeki duvar gecisi engellenmelidir!");

            float bumpSampleY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(caveChunks, 2.5f, 4.5f, refY: 74.36f);
            float twoLayerSampleY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(caveChunks, 2.5f, 6.5f, refY: 74.16f);
            float stepSampleY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(caveChunks, 2.5f, 2.5f, refY: 75.0f);
            Assert.That(bumpSampleY, Is.EqualTo(75.158f).Within(0.06f), "Dogal tumsek zemin yuksekligi gercek SurfaceNets izo-yuzeyiyle eslesmelidir!");
            Assert.That(twoLayerSampleY, Is.EqualTo(75.08f).Within(0.06f), "2-katmanli Dirt+Grass yamac zemin yuksekligi kesirli refY'de kaybolmamalidir (-30 donmemeli)!");
            Assert.That(stepSampleY, Is.EqualTo(76.0f).Within(0.05f), "1.0m diz hizasi basamak zemin yuksekligi dogru orneklenmelidir!");
#endif
        }

        [Test]
        public void Devir048b_SurfaceNetsIsoGroundAlignment_ZeroVerticalBounce_AndFastChunkStreaming()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // 1) Gorsel SurfaceNets Cimen Yuksekligi ile Fiziksel Ayak Tabani Eslesmesi (Boy Uzamasi / Havada Durma Regresyon Testi)
            uint[] vox = new uint[65536];
            for (int z = 0; z < 16; z++)
            {
                for (int x = 0; x < 16; x++)
                {
                    for (int y = 1; y <= 74; y++)
                    {
                        vox[(y << 8) | (z << 4) | x] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                    }
                    vox[(75 << 8) | (z << 4) | x] = VoxelBitUtility.PackStandard(
                        MaterialIdCatalog.Grass, 76, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                }
            }

            var worldChunks = new Dictionary<(int cx, int cz), uint[]> { [(0, 0)] = vox };
            var tris = new List<FacetedVoxelTriangle>(1024);
            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(0, 0, 96, worldChunks, tris, minY: 64);

            float sumMeshY = 0f;
            int countMeshVerts = 0;
            for (int i = 0; i < tris.Count; i++)
            {
                var t = tris[i];
                if (t.V0.X >= 5f && t.V0.X <= 11f && t.V0.Z >= 5f && t.V0.Z <= 11f && t.V0.Y > 74.5f)
                {
                    sumMeshY += (t.V0.Y + t.V1.Y + t.V2.Y) / 3f;
                    countMeshVerts++;
                }
            }
            Assert.That(countMeshVerts, Is.GreaterThan(8), "Test cimen yuzeyi ucgen uretmelidir.");
            float avgRenderedGrassY = sumMeshY / countMeshVerts;
            float physicsGroundY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(worldChunks, 8.5f, 8.5f, refY: 75.2f);
            Assert.That(UnityEngine.Mathf.Abs(physicsGroundY - avgRenderedGrassY), Is.LessThanOrEqualTo(0.08f),
                $"Fiziksel zemin ({physicsGroundY:F3}m) gorsel SurfaceNets cimen yuzeyinden ({avgRenderedGrassY:F3}m) en fazla 8 cm farkli olmalidir (havada durma yasaktir)!");

            // 2) 120 Ardisik Karede 0.000m Dikey Ziplatma / Titreme Garantisi (stickToSlope vs ResolveVoxelAndColliderDepenetration)
            var playerGo = new UnityEngine.GameObject("Devir048b_ZeroBouncePlayer");
            try
            {
                var fluidChunks = new Dictionary<(int cx, int cz), ushort[]> { [(0, 0)] = new ushort[65536] };
                var dirtyFluids = new HashSet<(int cx, int cz)>();
                var activeFluids = new HashSet<(int cx, int cz)>();
                var bridge = new Stage1PlayerMovementBridge();
                bridge.SetSafeSpawnPosition(new UnityEngine.Vector3(8.5f, 75.16f, 8.5f));
                playerGo.transform.position = new UnityEngine.Vector3(8.5f, 76.0f, 8.5f); // Eskiden takili kaldigi +1m yukseklikten birak!

                string feedback;
                for (int warmup = 0; warmup < 25; warmup++)
                {
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, UnityEngine.Vector2.zero,
                        false, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                }

                float settledY = playerGo.transform.position.y;
                Assert.That(settledY, Is.EqualTo(physicsGroundY).Within(0.03f),
                    "Karakter 76.0m'de havada asili kalmamali, tam SurfaceNets cimen yuksekligine (~75.16m) inmelidir!");

                float maxFrameToFrameBounce = 0f;
                float prevY = settledY;
                for (int frame = 0; frame < 120; frame++)
                {
                    UnityEngine.Vector2 move = frame >= 40 && frame < 75 ? new UnityEngine.Vector2(0f, 1f) : UnityEngine.Vector2.zero;
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, move,
                        frame >= 60 && frame < 75, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                    float curY = playerGo.transform.position.y;
                    float dy = UnityEngine.Mathf.Abs(curY - prevY);
                    if (dy > maxFrameToFrameBounce) maxFrameToFrameBounce = dy;
                    prevY = curY;
                }

                Assert.That(maxFrameToFrameBounce, Is.LessThan(0.002f),
                    $"Duz SurfaceNets cimeninde dururken/kosarken dikey ziplatma 0 olmalidir (olculen max ziplatma: {maxFrameToFrameBounce:F5}m)!");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerGo);
            }

            // 3) 25,600x Hizlandirilmis Chunk Uretimi + Dogal Magara Girislerinin Korunmasi Benchmarki
            uint[] benchVox = new uint[65536];
            ushort[] benchFluids = new ushort[65536];
            Stratocraft.WorldGen.Generators.StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunkInto(8, 0, benchVox, benchFluids); // JIT isinmasi

            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int cz = -2; cz <= 1; cz++)
            {
                Stratocraft.WorldGen.Generators.StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunkInto(9, cz, benchVox, benchFluids);
            }
            sw.Stop();
            Assert.That(sw.Elapsed.TotalMilliseconds, Is.LessThan(60.0),
                $"4 yeni dis halka chunk uretimi tek cekirdekte bile <60 ms surmelidir (olculen: {sw.Elapsed.TotalMilliseconds:F2} ms)!");
            Assert.That(
                Stratocraft.WorldGen.Generators.StratocraftFloatingIslandWorldGen.TryGetMacroRegionCaveEntrance(-1, 0, out _, out _, out _, out _, out _),
                Is.True,
                "Baslangic kitasindaki dogal magara girisi onbellek sonrasinda da %100 korunmalidir!");
#endif
        }

        [Test]
        public void Devir049_JumpOnSurfaceNetsGrassReachesFullHeight_AndGKeyDoesNotConjureSwordWhenEmpty()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            // 1) Duz SurfaceNets cimen zemini (y=96 Grass density 72 -> gercek yuzey ~96.13m) uzerinde Space basildiginda
            //    yanlislikla 0.45m Mantle'a girmemeli; tam dikey hizla (~6.45 m/s) > +1.85m yukseklige ziplamalidir!
            uint[] voxels = new uint[16 * 256 * 16];
            for (int lz = 0; lz < 16; lz++)
            {
                for (int lx = 0; lx < 16; lx++)
                {
                    for (int y = 1; y <= 95; y++)
                    {
                        voxels[(y << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.Dirt, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                    }
                    voxels[(96 << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                        MaterialIdCatalog.Grass, 72, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                }
            }

            var worldChunks = new Dictionary<(int cx, int cz), uint[]> { [(0, 0)] = voxels };
            var fluidChunks = new Dictionary<(int cx, int cz), ushort[]> { [(0, 0)] = new ushort[65536] };
            var dirtyFluids = new HashSet<(int cx, int cz)>();
            var activeFluids = new HashSet<(int cx, int cz)>();

            var playerGo = new UnityEngine.GameObject("Devir049_JumpAndSwordPlayer");
            try
            {
                var bridge = new Stage1PlayerMovementBridge();
                float grassY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(worldChunks, 8.5f, 6.5f, refY: 96.2f);
                bridge.SetSafeSpawnPosition(new UnityEngine.Vector3(8.5f, grassY, 6.5f));
                playerGo.transform.position = new UnityEngine.Vector3(8.5f, grassY + 0.05f, 6.5f);

                string feedback;
                for (int w = 0; w < 10; w++)
                {
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, UnityEngine.Vector2.zero,
                        false, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                }

                float startY = playerGo.transform.position.y;

                // Oldugu yerde (moveInput = 0,0) Space basildiginda tam ziplama!
                bridge.StepCharacterPhysics(
                    playerGo.transform, worldChunks, UnityEngine.Vector2.zero,
                    false, false, false, true, false, 0f, 1f / 60f, out feedback,
                    fluidChunks, null, dirtyFluids, activeFluids);

                Assert.That(bridge.IsMantling, Is.False,
                    "Duz SurfaceNets cimeninde oldugu yerde Space basildiginda asla Mantle devreye girmemelidir!");
                Assert.That(bridge.VerticalVelocity, Is.GreaterThan(6.0f),
                    "Normal ziplama tam dikey baslangic hizini (~6.45 m/s) almalidir!");

                float peakStandingJumpY = playerGo.transform.position.y;
                for (int f = 0; f < 50; f++)
                {
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, UnityEngine.Vector2.zero,
                        false, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                    if (playerGo.transform.position.y > peakStandingJumpY)
                    {
                        peakStandingJumpY = playerGo.transform.position.y;
                    }
                }

                Assert.That(peakStandingJumpY - startY, Is.GreaterThan(1.85f),
                    $"Karakter duz cimende zipladiginda en az +1.85m yukselmelidir (olculen: +{peakStandingJumpY - startY:F3}m)!");

                // Tekrar yere inmesini bekle, sonra ileri kosarken (moveInput = 0,1) Space basildiginda da tam ziplama!
                for (int f = 0; f < 45; f++)
                {
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, new UnityEngine.Vector2(0f, 1f),
                        true, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                }

                bridge.StepCharacterPhysics(
                    playerGo.transform, worldChunks, new UnityEngine.Vector2(0f, 1f),
                    true, false, false, true, false, 0f, 1f / 60f, out feedback,
                    fluidChunks, null, dirtyFluids, activeFluids);

                Assert.That(bridge.IsMantling, Is.False,
                    "Onunde gercek duvar yokken kosarak Space basildiginda da Mantle tetiklenmemelidir!");
                Assert.That(bridge.VerticalVelocity, Is.GreaterThan(6.0f),
                    "Kosarak ziplama da tam dikey baslangic hizini (~6.45 m/s) almalidir!");

                // 2) Gercek 2 blokluk (~1.87m) duvara dogru ileri basili Space yapildiginda Mantle calismaya devam etmelidir!
                for (int f = 0; f < 90; f++)
                {
                    bridge.StepCharacterPhysics(
                        playerGo.transform, worldChunks, UnityEngine.Vector2.zero,
                        false, false, false, false, false, 0f, 1f / 60f, out feedback,
                        fluidChunks, null, dirtyFluids, activeFluids);
                }
                playerGo.transform.position = new UnityEngine.Vector3(8.5f, grassY, 8.25f);
                playerGo.transform.rotation = UnityEngine.Quaternion.identity; // +Z ileri
                for (int lx = 7; lx <= 10; lx++)
                {
                    voxels[(97 << 8) | (9 << 4) | lx] = VoxelBitUtility.PackStandard(
                        MaterialIdCatalog.StoneBrick, 127, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                }
                bridge.StepCharacterPhysics(
                    playerGo.transform, worldChunks, new UnityEngine.Vector2(0f, 1f),
                    false, false, false, true, false, 0f, 1f / 60f, out feedback,
                    fluidChunks, null, dirtyFluids, activeFluids);

                Assert.That(bridge.IsMantling, Is.True,
                    "1.87m yuksekligindeki gercek cikintiya ileri yuruyerek Space basildiginda 2.2m Mantle tirmanisi calismalidir!");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerGo);
            }

            // 3) [G] tusu / TryDrawOwnedSwordFromHotbar: Envanter bosken ASLA yoktan kilic uretmemelidir!
            var holsterCtrl = new Stage1HolsterAndBackpackController();
            var miningCtrl = new Stage1MatterCrystalAndMiningController();
            Assert.That(holsterCtrl.InventoryUi.HasItemInHotbar(InventoryItemKind.WeaponSword), Is.False);

            bool drewWhenEmpty = holsterCtrl.TryDrawOwnedSwordFromHotbar(miningCtrl);
            Assert.That(drewWhenEmpty, Is.False,
                "Envanter bosken TryDrawOwnedSwordFromHotbar false donmeli, yoktan kilic cekmemelidir!");
            Assert.That(holsterCtrl.ActiveHolsterSlot, Is.EqualTo(0),
                "Envanter bosken el bos (ActiveHolsterSlot == 0) kalmalidir!");
            for (int s = 0; s < Stage1VisualHotbarAndInventoryUi.HotbarSlotCount; s++)
            {
                Assert.That(holsterCtrl.InventoryUi.HotbarSlots[s].IsEmpty, Is.True,
                    $"Envanter bosken G tusu HotbarSlots[{s}] yuvasina sahte kilic yazmamalidir!");
            }

            // Gercekten kemere (ornegin yuva 4'e) kilic konuldugunda ise TryDrawOwnedSwordFromHotbar onu secmeli ve cekmelidir!
            holsterCtrl.InventoryUi.HotbarSlots[3] = new VisualInventorySlot
            {
                Kind = InventoryItemKind.WeaponSword,
                SubId = 0,
                Count = 1,
                Durability01 = 1.0f
            };
            bool drewWhenOwned = holsterCtrl.TryDrawOwnedSwordFromHotbar(miningCtrl);
            Assert.That(drewWhenOwned, Is.True);
            Assert.That(holsterCtrl.ActiveHolsterSlot, Is.EqualTo(1));
            Assert.That(holsterCtrl.InventoryUi.SelectedHotbarIndex, Is.EqualTo(3));
#endif
        }

        [Test]
        public void Devir050_SteepSurfaceNetsSlope_SamplerPlayerAndDroppedItemMatchVisualTriangle()
        {
            // lx < 8 icin y = 94 ( ~94.5m yuzey ), lx >= 8 icin y = 96 ( ~96.5m yuzey, > 1.15m dik SurfaceNets yamaci )
            uint[] voxels = new uint[16 * 256 * 16];
            for (int lz = 0; lz < 16; lz++)
            {
                for (int lx = 0; lx < 16; lx++)
                {
                    int colTop = lx < 8 ? 94 : 96;
                    for (int y = 0; y <= colTop; y++)
                    {
                        byte density = y == colTop ? (byte)(lx == 7 ? 92 : 112) : VoxelBitUtility.FullDensity;
                        voxels[(y << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.Dirt, density, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                    }
                }
            }

            var worldChunks = new Dictionary<(int cx, int cz), uint[]> { [(0, 0)] = voxels };
            var gpuTriangles = new List<FacetedVoxelTriangle>(4096);
            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(0, 0, 112, worldChunks, gpuTriangles, minY: 80);
            Assert.That(gpuTriangles.Count, Is.GreaterThan(64));

            // 1) Yamac gecis bandindaki (x = 6.6 .. 9.4, z = 7.2 .. 8.8) kesirli noktalarda
            // VoxelSurfaceNetsGroundSampler, GPU uzerinde cizilen FacetedVoxelTriangle yuksekligiyle < 0.01m hatayla eslesmelidir!
            int matchedSamples = 0;
            for (int iz = 0; iz < 4; iz++)
            {
                float wz = 7.23f + iz * 0.47f;
                for (int ix = 0; ix < 8; ix++)
                {
                    float wx = 6.65f + ix * 0.37f;
                    float expectedTriY = RaycastTopTriangleAtXz(gpuTriangles, wx, wz);
                    Assert.That(expectedTriY, Is.GreaterThan(93.0f), $"GPU mesh uzerinde ({wx:F2},{wz:F2}) noktasinda ucgen bulunamadi!");

                    bool ok = VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormalNumerics(
                        wx, wz, referenceFootY: 94.6f, maxSearchUpAboveRef: 3.0f, worldChunks,
                        out float sampledY, out Vector3 sampledNormal);

                    Assert.That(ok, Is.True);
                    Assert.That(System.MathF.Abs(sampledY - expectedTriY), Is.LessThan(0.015f),
                        $"({wx:F2},{wz:F2}) noktasinda analitik SurfaceNets ornekleyici ({sampledY:F4}) GPU ucgeninden ({expectedTriY:F4}) sapti!");
                    Assert.That(sampledNormal.Y, Is.GreaterThan(0.15f));
                    matchedSamples++;
                }
            }
            Assert.That(matchedSamples, Is.EqualTo(32));

            // 2) Magara tavani / agac dali "asansor hatasi" kilidi: Bas ustune (y = 99..100) tavan konuldugunda yukari isinlanmamali!
            for (int lz = 6; lz <= 10; lz++)
            {
                for (int lx = 5; lx <= 10; lx++)
                {
                    voxels[(99 << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                        MaterialIdCatalog.Stone, VoxelBitUtility.FullDensity, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                    voxels[(100 << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                        MaterialIdCatalog.Stone, VoxelBitUtility.FullDensity, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                }
            }

            bool okUnderRoof = VoxelSurfaceNetsGroundSampler.TrySampleSurfaceHeightAndNormalNumerics(
                7.85f, 8.15f, referenceFootY: 94.8f, maxSearchUpAboveRef: 8.0f, worldChunks,
                out float floorUnderRoofY, out _);
            Assert.That(okUnderRoof, Is.True);
            Assert.That(floorUnderRoofY, Is.LessThan(97.2f),
                "Magara tavani altindayken zemin ornekleyici y=100 tavanina ziplatmamalidir!");

#if UNITY_5_3_OR_NEWER
            // Tavan bloklarini kaldirip dik yamacta oyuncu ve [Q] firlatilan esya davranisini dogrula:
            for (int lz = 6; lz <= 10; lz++)
            {
                for (int lx = 5; lx <= 10; lx++)
                {
                    voxels[(99 << 8) | (lz << 4) | lx] = 0u;
                    voxels[(100 << 8) | (lz << 4) | lx] = 0u;
                }
            }

            float slopeMidTriY = RaycastTopTriangleAtXz(gpuTriangles, 7.85f, 8.15f);
            float playerSampledY = Stage1PlayerMovementBridge.SampleBilinearVoxelGroundHeight(
                worldChunks, 7.85f, 8.15f, 94.8f);
            Assert.That(playerSampledY, Is.GreaterThanOrEqualTo(slopeMidTriY - 0.03f),
                $"Dik SurfaceNets yamacinda oyuncu zemin yuksekligi ({playerSampledY:F3}) gorsel ucgenin ({slopeMidTriY:F3}) altina gomulmemelidir!");

            // [Q] ile alcak taraftan (x=7.45, y~95.4, +X bakisli) yuksek yamaca (x>8.2, y~96.5) firlatilan esya
            // eski kodda playerPos.y + 0.14 seviyesinde yerin ~1.1m altina gomuluyordu; artik yuzeyin ustune oturmalidir!
            var tempPlayerGo = new UnityEngine.GameObject("TempDevir050DropThrower");
            try
            {
                tempPlayerGo.transform.position = new UnityEngine.Vector3(7.45f, 95.35f, 8.0f);
                tempPlayerGo.transform.rotation = UnityEngine.Quaternion.Euler(0f, 90f, 0f); // +X yonune bak

                var holsterCtrl = new Stage1HolsterAndBackpackController();
                var miningCtrl = new Stage1MatterCrystalAndMiningController();
                var dropSlot = new VisualInventorySlot
                {
                    Kind = InventoryItemKind.WeaponSword,
                    SubId = 0,
                    Count = 1,
                    Durability01 = 1.0f
                };
                holsterCtrl.DropSlotIntoWorldDirect(
                    in dropSlot, tempPlayerGo.transform, null, null, miningCtrl, worldChunks);

                for (int f = 0; f < 90; f++)
                {
                    holsterCtrl.StepDroppedItemsForWorld(1f / 60f, worldChunks);
                }

                bool gotDropPose = holsterCtrl.TryGetLastDroppedItemPose(
                    out UnityEngine.Vector3 dropPos, out _, out bool isSettled);
                Assert.That(gotDropPose, Is.True);
                Assert.That(isSettled, Is.True);
                float uphillTriY = RaycastTopTriangleAtXz(gpuTriangles, dropPos.x, dropPos.z);
                Assert.That(dropPos.x, Is.GreaterThan(8.1f), "Firlatilan esya yuksek yamac tarafina (lx >= 8) ulasmalidir!");
                Assert.That(dropPos.y, Is.GreaterThanOrEqualTo(uphillTriY + 0.01f),
                    $"[Q] ile yokus yukari atilan esya ({dropPos.y:F3}) yuksek yamac ucgeninin ({uphillTriY:F3}) icine gomulmemelidir!");
            }
            finally
            {
                var spawnedDropGo = UnityEngine.GameObject.Find("DroppedWorldItem_WeaponSword_0");
                if (spawnedDropGo != null) UnityEngine.Object.DestroyImmediate(spawnedDropGo);
                UnityEngine.Object.DestroyImmediate(tempPlayerGo);
            }
#endif
        }

        [Test]
        public void Devir050_ConsolidatedDistantChunk_MaskNarrowingAndSubChunk4Dirty_NeverWipesSurfaceTriangles()
        {
#if UNITY_5_3_OR_NEWER
            // Y = 52..76 arasinda yeralti magara boslugu (subChunk 3..4) + Y = 90..97 arasinda tepelik yuzey (subChunk 5..6)
            // + Y = 95..96 alt-chunk sinirinda mimari blok iceren 3x3 komsulu test dunyasi olustur:
            var worldChunks = new Dictionary<(int cx, int cz), uint[]>();
            for (int cz = -1; cz <= 1; cz++)
            {
                for (int cx = -1; cx <= 1; cx++)
                {
                    uint[] vox = new uint[16 * 256 * 16];
                    for (int lz = 0; lz < 16; lz++)
                    {
                        for (int lx = 0; lx < 16; lx++)
                        {
                            int surfaceTop = 91 + ((lx + lz) % 6); // 91..96 (subChunk 5 ve 6 sinirini keser!)
                            for (int y = 0; y <= surfaceTop; y++)
                            {
                                // Y = 56..74 arasinda magara boslugu (subChunk 3 ve subChunk 4 icinde ucgen uretir)
                                if (lx >= 4 && lx <= 11 && lz >= 4 && lz <= 11 && y >= 56 && y <= 74)
                                {
                                    continue;
                                }
                                byte mat = y >= surfaceTop - 1 ? MaterialIdCatalog.Dirt : MaterialIdCatalog.Stone;
                                vox[(y << 8) | (lz << 4) | lx] = VoxelBitUtility.PackStandard(
                                    mat, VoxelBitUtility.FullDensity, 0, 0, BlokKokenDurumu.DogalKutle, 0);
                            }
                        }
                    }

                    if (cx == 0 && cz == 0)
                    {
                        // Alt-chunk 5 -> 6 sinirinda (y = 95 ve y = 96) mimari sekil blogu:
                        vox[(95 << 8) | (3 << 4) | 3] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.StoneBrick, VoxelBitUtility.FullDensity, 1, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
                        vox[(96 << 8) | (3 << 4) | 3] = VoxelBitUtility.PackStandard(
                            MaterialIdCatalog.StoneBrick, VoxelBitUtility.FullDensity, 1, 0, BlokKokenDurumu.OyuncuItemBlogu, 0);
                    }

                    worldChunks[(cx, cz)] = vox;
                }
            }

            // Referans: 10 alt-chunk dilimini tek tek uret
            var referenceBuckets = new List<FacetedVoxelTriangle>[Stage1InteractivePlayController.SubChunkCountY];
            var consolidatedBuckets = new List<FacetedVoxelTriangle>[Stage1InteractivePlayController.SubChunkCountY];
            for (int s = 0; s < Stage1InteractivePlayController.SubChunkCountY; s++)
            {
                referenceBuckets[s] = new List<FacetedVoxelTriangle>(512);
                consolidatedBuckets[s] = new List<FacetedVoxelTriangle>(512);
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    0, 0, (s + 1) * 16, worldChunks, referenceBuckets[s], minY: s * 16);
            }

            // Konsolide tek gecis (0x03FF -> minY = 0..160) uret ve alt-chunk sepetlerine dagit:
            var consolidatedAll = new List<FacetedVoxelTriangle>(4096);
            HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                0, 0, 160, worldChunks, consolidatedAll, minY: 0);
            Stage1InteractivePlayController.DistributeConsolidatedTrianglesIntoSubChunks(consolidatedAll, consolidatedBuckets);

            for (int s = 0; s < Stage1InteractivePlayController.SubChunkCountY; s++)
            {
                Assert.That(consolidatedBuckets[s].Count, Is.EqualTo(referenceBuckets[s].Count),
                    $"Sub-chunk {s} (Y={s * 16}..{(s + 1) * 16}) ucgen sayisi kismi gecisle birebir ayni olmalidir (sifir kayip / sifir ciftleme)!");
            }

            int expectedSurfaceTris = consolidatedBuckets[5].Count + consolidatedBuckets[6].Count;
            Assert.That(expectedSurfaceTris, Is.GreaterThan(200), "Test chunk'i Y=80..112 araliginda yuzey ucgenleri icermelidir!");

            // SENARYO 1 (Fotograflardaki ana hata): Oyuncu Y >= 86m yukseklige ciktiginda visibleMask 0x03FF -> 0x03F0 daralir.
            // Eski kodda tum ucgenler SubChunkTriangles[0]'a yigildigi icin 0x03F0 maskesi 0 ucgen uretip yeryuzunu yok ediyordu!
            UnityEngine.Mesh narrowedMesh = HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                consolidatedBuckets,
                Stage1InteractivePlayController.SurfaceAndUpperCaveSubChunksMask,
                "TestNarrowedChunk_0_0",
                null,
                out int narrowedTriCount,
                out _);
            try
            {
                int expectedVisibleTris = 0;
                for (int s = 4; s < Stage1InteractivePlayController.SubChunkCountY; s++)
                {
                    expectedVisibleTris += consolidatedBuckets[s].Count;
                }
                Assert.That(narrowedTriCount, Is.EqualTo(expectedVisibleTris),
                    "0x03FF -> 0x03F0 maske daralmasinda yuzey ucgenlerinin tamami korunmalidir!");
                Assert.That((int)narrowedMesh.GetIndexCount(0), Is.EqualTo(expectedVisibleTris * 3));

                // SENARYO 2: Yalnizca subChunk 4 (Y=64..80 magara tavani / nem degisimi) kismi olarak yeniden oruldugunde
                // subChunk 5..9 yuzey ucgenleri ASLA silinmemelidir!
                consolidatedBuckets[4].Clear();
                HybridSurfaceNetsAndShapeMesher.GenerateSeamlessHybridChunkMesh(
                    0, 0, 80, worldChunks, consolidatedBuckets[4], minY: 64);

                HybridSurfaceNetsAndShapeMesher.BuildUnityMeshFromSubChunksZeroGc(
                    consolidatedBuckets,
                    Stage1InteractivePlayController.SurfaceAndUpperCaveSubChunksMask,
                    "TestNarrowedChunk_0_0",
                    narrowedMesh,
                    out int afterSub4PartialTriCount,
                    out _);

                Assert.That(afterSub4PartialTriCount, Is.EqualTo(expectedVisibleTris),
                    "Sub-chunk 4 kismi guncellemesi sonrasi Y=80..160 yuzey ucgenleri eksiksiz kalmalidir!");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(narrowedMesh);
            }
#endif
        }

        private static float RaycastTopTriangleAtXz(List<FacetedVoxelTriangle> tris, float wx, float wz)
        {
            float bestY = float.MinValue;
            for (int i = 0; i < tris.Count; i++)
            {
                FacetedVoxelTriangle t = tris[i];
                if (t.Normal.Y <= 0.06f) continue;

                float ax = t.V0.X, az = t.V0.Z;
                float bx = t.V1.X, bz = t.V1.Z;
                float cx = t.V2.X, cz = t.V2.Z;
                float denom = (bz - cz) * (ax - cx) + (cx - bx) * (az - cz);
                if (System.MathF.Abs(denom) < 1e-6f) continue;

                float w0 = ((bz - cz) * (wx - cx) + (cx - bx) * (wz - cz)) / denom;
                float w1 = ((cz - az) * (wx - cx) + (ax - cx) * (wz - cz)) / denom;
                float w2 = 1.0f - w0 - w1;
                if (w0 >= -0.0005f && w1 >= -0.0005f && w2 >= -0.0005f)
                {
                    float hitY = w0 * t.V0.Y + w1 * t.V1.Y + w2 * t.V2.Y;
                    if (hitY > bestY) bestY = hitY;
                }
            }
            return bestY;
        }
    }
}
