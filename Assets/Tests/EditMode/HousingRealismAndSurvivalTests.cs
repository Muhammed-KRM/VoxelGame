#nullable enable
using System;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character.Systems;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class HousingRealismAndSurvivalTests
    {
        [Test]
        public void BedSpawnPointService_InteriorWoodBed_RespawnsWhenIntactAndClearsWhenDestroyed()
        {
            var svc = new BedSpawnPointService();
            var bedWorldPos = new Vector3(14.5f, 32.0f, -6.5f);
            var originRespawn = new Vector3(0f, 45f, 0f);

            svc.SetInteriorWoodBedSpawnPoint(42u, bedWorldPos);
            Assert.That(svc.HasBedSpawn, Is.True);
            Assert.That(svc.InteriorBedFixtureId, Is.EqualTo(42u));

            Vector3 respawnIntact = svc.ResolveRespawnPosition(
                (_, _, _) => 0u,
                originRespawn,
                out bool usedBedIntact,
                out string intactMsg,
                id => id == 42u);

            Assert.That(usedBedIntact, Is.True, intactMsg);
            Assert.That(respawnIntact.X, Is.EqualTo(bedWorldPos.X).Within(1e-4f));
            Assert.That(respawnIntact.Y, Is.EqualTo(bedWorldPos.Y + 0.65f).Within(1e-4f));
            Assert.That(respawnIntact.Z, Is.EqualTo(bedWorldPos.Z).Within(1e-4f));

            Vector3 respawnDestroyed = svc.ResolveRespawnPosition(
                (_, _, _) => 0u,
                originRespawn,
                out bool usedBedDestroyed,
                out _,
                _ => false);

            Assert.That(usedBedDestroyed, Is.False);
            Assert.That(svc.HasBedSpawn, Is.False);
            Assert.That(svc.InteriorBedFixtureId, Is.EqualTo(0u));
            Assert.That(respawnDestroyed, Is.EqualTo(originRespawn));
        }

        [Test]
        public void ClothMatCraftingSystem_FrameHandSaw_CraftsWithoutBreakingIronPickaxe()
        {
            Span<ClothCenterInputItem> sawItems = stackalloc ClothCenterInputItem[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.WroughtIronBar, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.TimberPlankBoard, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 1 }
            };

            ClothCenterCraftEvaluation sawEval = ClothMatCraftingSystem.EvaluateCenterPile(sawItems);
            Assert.That(sawEval.IsReadyToBind, Is.True, sawEval.HintOrActionMessage);
            Assert.That(sawEval.Output, Is.EqualTo(ClothCenterCraftOutput.FrameHandSaw));
            Assert.That(sawEval.ConsumeWroughtIronBar, Is.EqualTo(1));
            Assert.That(sawEval.ConsumeWoodPlank, Is.EqualTo(1));
            Assert.That(sawEval.ConsumePlantFiber, Is.EqualTo(1));

            Span<ClothCenterInputItem> pickItems = stackalloc ClothCenterInputItem[]
            {
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.WroughtIronBar, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.NaturalStick, Count = 1 },
                new ClothCenterInputItem { Archetype = PhysicalItemArchetype.PlantFiber, Count = 1 }
            };

            ClothCenterCraftEvaluation pickEval = ClothMatCraftingSystem.EvaluateCenterPile(pickItems);
            Assert.That(pickEval.IsReadyToBind, Is.True, pickEval.HintOrActionMessage);
            Assert.That(pickEval.Output, Is.EqualTo(ClothCenterCraftOutput.IronPickaxe));
        }

        [Test]
        public void WorldGen_NaturalLimestone_ExistsInFloatingIslandStrata()
        {
            int prevSeed = StratocraftFloatingIslandWorldGen.ActiveWorldSeed;
            try
            {
                StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
                int limestoneHits = 0;

                for (int x = -1200; x <= 1200; x += 24)
                {
                    for (int z = -1200; z <= 1200; z += 24)
                    {
                        float topY = StratocraftFloatingIslandWorldGen.SampleIslandTopSurfaceY(x, z);
                        if (topY < 10f) continue;
                        var (_, _, _, matId) = StratocraftFloatingIslandWorldGen.SampleBiomeColor(x, topY, z);
                        if (matId == MaterialIdCatalog.Limestone)
                        {
                            limestoneHits++;
                        }
                    }
                }

                Assert.That(limestoneHits, Is.GreaterThan(0),
                    "StratocraftFloatingIslandWorldGen yuzey tabakasinda dogal Kirectasi (Limestone) bulunmalidir.");
            }
            finally
            {
                StratocraftFloatingIslandWorldGen.ActiveWorldSeed = prevSeed;
            }
        }

        [Test]
        public void TimberStaticEquilibriumSolver_SmallHutStandsUnbraced_WideHeavyRoofNeedsTieBeamOrSupportedRidge()
        {
            var solver = new TimberStaticEquilibriumSolver();

            // 1) Kucuk kulube (3.0m aciklik, kar yuku yok) gergi kirisi olmadan ayakta kalir.
            (RigidStructurePiece[] smallPieces, SoilEmbedProfile[] smallSoils, CornerBond4Interface[] smallBonds) =
                BuildCabinRoofTestRig(halfSpanX: 1.5f, halfSpanZ: 1.5f, includeTieBeam: false, supportRidgeFromPost: false);
            int smallWoken = solver.EvaluateDirtyIslandWithSnow(
                1, smallPieces, smallSoils, smallBonds, Vector3.Zero, 100L, roofSnowLoadKgPerSqM: 0f);
            Assert.That(smallWoken, Is.EqualTo(0), "Kucuk kulube (<= 3.65m) gergi kirisi olmadan ayakta kalmalidir.");

            // 2) Genis ve karli cati (6.0m aciklik, 55 kg/m^2 kar) yuzer mahya ile yetersiz -> kenar direkleri itkiyle devirir.
            (RigidStructurePiece[] wideFloatingPieces, SoilEmbedProfile[] wideFloatingSoils, CornerBond4Interface[] wideFloatingBonds) =
                BuildCabinRoofTestRig(halfSpanX: 3.0f, halfSpanZ: 3.0f, includeTieBeam: false, supportRidgeFromPost: false);
            int wideFloatingWoken = solver.EvaluateDirtyIslandWithSnow(
                1, wideFloatingPieces, wideFloatingSoils, wideFloatingBonds, Vector3.Zero, 101L, roofSnowLoadKgPerSqM: 55f);
            Assert.That(wideFloatingWoken, Is.GreaterThan(0),
                "Genis ve agir kar yuklu cati, gergi kirisi veya alttan destekli mahya olmadan direkleri devirmelidir.");

            // 3) Ayni genis ve karli cati, gercek TieBeam gergi kirisiyle tam stabilize olur.
            (RigidStructurePiece[] wideBracedPieces, SoilEmbedProfile[] wideBracedSoils, CornerBond4Interface[] wideBracedBonds) =
                BuildCabinRoofTestRig(halfSpanX: 3.0f, halfSpanZ: 3.0f, includeTieBeam: true, supportRidgeFromPost: false);
            int wideBracedWoken = solver.EvaluateDirtyIslandWithSnow(
                1, wideBracedPieces, wideBracedSoils, wideBracedBonds, Vector3.Zero, 102L, roofSnowLoadKgPerSqM: 55f);
            Assert.That(wideBracedWoken, Is.EqualTo(0),
                "Gercek TieBeam gergi kirisi cati disa itkisini karsilayip genis catıyı ayakta tutmalidir.");
        }

        [Test]
        public void TimberBlueprintStructuralAnalyzer_MapsThinHorizontalRoofBeamToTieBeam()
        {
            var nodes = new BlueprintNodeSpec[11];
            uint id = 1;
            const float hx = 1.95f;
            const float hz = 1.95f;

            // 4 kose gomulu direk
            Vector2[] corners =
            {
                new Vector2(-hx, -hz),
                new Vector2( hx, -hz),
                new Vector2( hx,  hz),
                new Vector2(-hx,  hz)
            };
            for (int c = 0; c < 4; c++)
            {
                nodes[c] = new BlueprintNodeSpec
                {
                    Id = id++,
                    Kind = BlueprintPieceKind.Post,
                    Position = new Vector3(corners[c].X, 1.30f, corners[c].Y),
                    Rotation = Quaternion.Identity,
                    LengthM = 3.25f,
                    DiameterM = 0.28f,
                    HalfExtents = new Vector3(0.14f, 1.625f, 0.14f),
                    Species = TimberWoodSpecies.Pine,
                    IsGrounded = true,
                    PlannedEmbedDepthM = 0.65f
                };
            }

            // 4 ust sacak duvar kutugu
            Quaternion rotAlongZ = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f);
            Quaternion rotAlongX = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);
            nodes[4] = MakeLog(id++, new Vector3(-hx, 2.60f, 0f), rotAlongZ, hz * 2f);
            nodes[5] = MakeLog(id++, new Vector3( hx, 2.60f, 0f), rotAlongZ, hz * 2f);
            nodes[6] = MakeLog(id++, new Vector3(0f, 2.60f, -hz), rotAlongX, hx * 2f);
            nodes[7] = MakeLog(id++, new Vector3(0f, 2.60f,  hz), rotAlongX, hx * 2f);

            // 2 cati egim kanadi
            nodes[8] = new BlueprintNodeSpec
            {
                Id = id++,
                Kind = BlueprintPieceKind.RoofSlope,
                Position = new Vector3(-hx * 0.5f, 3.05f, 0f),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.45f),
                LengthM = 2.2f,
                DiameterM = 0.18f,
                HalfExtents = new Vector3(1.15f, 0.09f, hz),
                Species = TimberWoodSpecies.Pine
            };
            nodes[9] = new BlueprintNodeSpec
            {
                Id = id++,
                Kind = BlueprintPieceKind.RoofSlope,
                Position = new Vector3(hx * 0.5f, 3.05f, 0f),
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.45f),
                LengthM = 2.2f,
                DiameterM = 0.18f,
                HalfExtents = new Vector3(1.15f, 0.09f, hz),
                Species = TimberWoodSpecies.Pine
            };

            // Cap <= 0.24m yatay RidgeOrTieBeam -> TieBeam gergi kirisi olarak eslenmeli
            nodes[10] = new BlueprintNodeSpec
            {
                Id = id++,
                Kind = BlueprintPieceKind.RidgeOrTieBeam,
                Position = new Vector3(0f, 2.60f, 0f),
                Rotation = rotAlongX,
                LengthM = hx * 2f,
                DiameterM = 0.20f,
                HalfExtents = new Vector3(0.10f, hx, 0.10f),
                Species = TimberWoodSpecies.Oak
            };

            Span<BlueprintNodeEvaluation> evals = stackalloc BlueprintNodeEvaluation[nodes.Length];
            BlueprintPlanSummary summary = TimberBlueprintStructuralAnalyzer.AnalyzePlan(nodes, evals);

            Assert.That(summary.WillStand, Is.True, $"Failure: {summary.PrimaryFailure}");
            Assert.That(summary.CollapseCount, Is.EqualTo(0));
            Assert.That(evals[10].WillCollapse, Is.False);
        }

        private static BlueprintNodeSpec MakeLog(uint id, Vector3 pos, Quaternion rot, float len) => new BlueprintNodeSpec
        {
            Id = id,
            Kind = BlueprintPieceKind.WallLog,
            Position = pos,
            Rotation = rot,
            LengthM = len,
            DiameterM = 0.25f,
            HalfExtents = new Vector3(0.125f, len * 0.5f, 0.125f),
            Species = TimberWoodSpecies.Pine
        };

        private static (RigidStructurePiece[] pieces, SoilEmbedProfile[] soils, CornerBond4Interface[] bonds)
            BuildCabinRoofTestRig(float halfSpanX, float halfSpanZ, bool includeTieBeam, bool supportRidgeFromPost)
        {
            int count = includeTieBeam ? 8 : 7;
            var pieces = new RigidStructurePiece[count];
            var soils = new SoilEmbedProfile[4];
            var bonds = new CornerBond4Interface[12];
            int bi = 0;

            Vector2[] cXZ =
            {
                new Vector2(-halfSpanX, -halfSpanZ),
                new Vector2( halfSpanX, -halfSpanZ),
                new Vector2( halfSpanX,  halfSpanZ),
                new Vector2(-halfSpanX,  halfSpanZ)
            };

            for (int i = 0; i < 4; i++)
            {
                uint pid = (uint)(i + 1);
                var p = RigidStructurePiece.Create(
                    pid,
                    RigidTimberPieceKind.Post,
                    TimberWoodSpecies.Pine,
                    lengthM: 3.4f,
                    diameterM: 0.26f,
                    position: new Vector3(cXZ[i].X, 1.5f, cXZ[i].Y),
                    rotation: Quaternion.Identity);
                p.IslandId = 1;
                p.Flags |= 2;
                pieces[i] = p;

                float yieldNm = WoodSpeciesPhysicsLut.ComputeYieldMomentNm(TimberWoodSpecies.Pine, 0.26f);
                soils[i] = new SoilEmbedProfile
                {
                    PieceId = pid,
                    EmbedDepthM = 0.70f,
                    ResistMomentPosX = 3500f,
                    ResistMomentNegX = 3500f,
                    ResistMomentPosZ = 3500f,
                    ResistMomentNegZ = 3500f,
                    RotStiffnessPosX = 85000f,
                    RotStiffnessNegX = 85000f,
                    RotStiffnessPosZ = 85000f,
                    RotStiffnessNegZ = 85000f,
                    LastWoodYieldMomentNm = yieldNm,
                    LastDecision = SoilEmbedDecision.ElasticBalanced
                };
            }

            // Sol & sag cati kaplama panelleri (centroid'leri -halfSpanX / +halfSpanX civarinda -> spanXZ = 2*halfSpanX)
            var leftRoof = RigidStructurePiece.Create(
                5u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine,
                lengthM: halfSpanZ * 2f, diameterM: 0.25f,
                position: new Vector3(-halfSpanX, 3.25f, 0f),
                rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.45f));
            leftRoof.IslandId = 1;
            leftRoof.HalfExtents = new Vector3(halfSpanX * 0.55f, 0.08f, halfSpanZ);
            pieces[4] = leftRoof;

            var rightRoof = RigidStructurePiece.Create(
                6u, RigidTimberPieceKind.RoofSheathing, TimberWoodSpecies.Pine,
                lengthM: halfSpanZ * 2f, diameterM: 0.25f,
                position: new Vector3(halfSpanX, 3.25f, 0f),
                rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.45f));
            rightRoof.IslandId = 1;
            rightRoof.HalfExtents = new Vector3(halfSpanX * 0.55f, 0.08f, halfSpanZ);
            pieces[5] = rightRoof;

            // Yuzer Mahya Kirisi (yalnizca catilara bagli; supportRidgeFromPost false iken itkiyi sifirlamaz)
            var ridge = RigidStructurePiece.Create(
                7u, RigidTimberPieceKind.RidgeBeam, TimberWoodSpecies.Pine,
                lengthM: halfSpanZ * 2f, diameterM: 0.26f,
                position: new Vector3(0f, 3.90f, 0f),
                rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f));
            ridge.IslandId = 1;
            pieces[6] = ridge;

            // Direk -> cati baglari + cati -> mahya baglari
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(1u, pieces[0], pieces[4], new Vector3(-halfSpanX, 3.1f, -halfSpanZ), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(2u, pieces[3], pieces[4], new Vector3(-halfSpanX, 3.1f,  halfSpanZ), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(3u, pieces[1], pieces[5], new Vector3( halfSpanX, 3.1f, -halfSpanZ), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(4u, pieces[2], pieces[5], new Vector3( halfSpanX, 3.1f,  halfSpanZ), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(5u, pieces[4], pieces[6], new Vector3(0f, 3.85f, 0f), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(6u, pieces[5], pieces[6], new Vector3(0f, 3.85f, 0f), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);

            if (supportRidgeFromPost)
            {
                bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(7u, pieces[0], pieces[6], new Vector3(0f, 3.0f, 0f), Vector3.UnitY, 0.2f, 0.2f, TimberJoineryKind.Pegged);
            }

            if (includeTieBeam)
            {
                var tie = RigidStructurePiece.Create(
                    8u, RigidTimberPieceKind.TieBeam, TimberWoodSpecies.Oak,
                    lengthM: halfSpanX * 2f, diameterM: 0.24f,
                    position: new Vector3(0f, 2.95f, 0f),
                    rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f));
                tie.IslandId = 1;
                pieces[7] = tie;
                bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(8u, pieces[0], pieces[7], new Vector3(-halfSpanX, 2.95f, 0f), Vector3.UnitX, 0.2f, 0.2f, TimberJoineryKind.SideMortisePegged);
                bonds[bi++] = ReducedAemBondEvaluator.CreateInterface(9u, pieces[1], pieces[7], new Vector3( halfSpanX, 2.95f, 0f), Vector3.UnitX, 0.2f, 0.2f, TimberJoineryKind.SideMortisePegged);
            }

            Array.Resize(ref bonds, bi);
            return (pieces, soils, bonds);
        }
    }
}
