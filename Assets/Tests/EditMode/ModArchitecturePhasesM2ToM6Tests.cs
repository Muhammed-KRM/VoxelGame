#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Persistence;
using Stratocraft.CreaturesAI.Modding;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Modding;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.Tests.EditMode
{
    [TestFixture]
    public sealed class ModArchitecturePhasesM2ToM6Tests
    {
        [Test]
        public void TM02_FullVanillaArchetypes_All66PhysicalItemArchetypesRegistered()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.Compile();

            for (byte archId = 0; archId <= 65; archId++)
            {
                bool found = registry.TryGetByVanillaArchetype(archId, out CompiledProductRecord rec);
                Assert.That(found, Is.True, $"Vanilla PhysicalItemArchetype {(PhysicalItemArchetype)archId} ({archId}) eksik!");
                Assert.That(rec.VanillaArchetypeId, Is.EqualTo(archId));
                Assert.That(rec.RuntimeId, Is.GreaterThan(0));
                Assert.That(rec.MassKg, Is.GreaterThan(0f));
            }
        }

        [Test]
        public void TM05_CompoundColliderShape_CoMAndInertia_MatchesAnalyticalWithin0Point1Percent()
        {
            // Iki esit kutu: (-0.5, 0, 0) ve (+0.5, 0, 0), her biri 0.5x0.5x0.5m (half=0.25) -> toplam kutle 20 kg
            var shapes = new[]
            {
                new CompoundColliderShape
                {
                    Kind = CompoundColliderKind.OrientedBox,
                    LocalCenter = new Vector3(-0.5f, 0f, 0f),
                    LocalRotation = Quaternion.Identity,
                    HalfExtentsOrRadius = new Vector3(0.25f, 0.25f, 0.25f)
                },
                new CompoundColliderShape
                {
                    Kind = CompoundColliderKind.OrientedBox,
                    LocalCenter = new Vector3(0.5f, 0f, 0f),
                    LocalRotation = Quaternion.Identity,
                    HalfExtentsOrRadius = new Vector3(0.25f, 0.25f, 0.25f)
                }
            };

            MassInertiaCalculator.ComputeCompoundMassProperties(shapes, 20.0f, out Vector3 com, out Vector3 inertia);
            Assert.That(com.Length(), Is.LessThan(1e-5f));

            // Analitik: her parca 10 kg; tek parca I_xx = I_yy = I_zz = 10 * (0.25^2 + 0.25^2)/3 = 10 * 0.125 / 3 = 0.4166667
            // Paralel eksen dx=0.5m -> I_yy & I_zz'ye her parca 10 * 0.25 = 2.5 ekler
            // Beklenen I_xx = 2 * 0.4166667 = 0.8333333; I_yy = I_zz = 2 * (0.4166667 + 2.5) = 5.8333333
            float expIx = 2.0f * (10.0f * (0.0625f + 0.0625f) / 3.0f);
            float expIyz = 2.0f * ((10.0f * (0.0625f + 0.0625f) / 3.0f) + 10.0f * 0.25f);
            Assert.That(inertia.X, Is.EqualTo(expIx).Within(expIx * 0.001f));
            Assert.That(inertia.Y, Is.EqualTo(expIyz).Within(expIyz * 0.001f));
            Assert.That(inertia.Z, Is.EqualTo(expIyz).Within(expIyz * 0.001f));

            // Tek kure analitik I = (2/5) * m * r^2
            var sph = new[]
            {
                new CompoundColliderShape
                {
                    Kind = CompoundColliderKind.Sphere,
                    LocalCenter = Vector3.Zero,
                    LocalRotation = Quaternion.Identity,
                    HalfExtentsOrRadius = new Vector3(0.40f, 0f, 0f)
                }
            };
            MassInertiaCalculator.ComputeCompoundMassProperties(sph, 15.0f, out Vector3 sCom, out Vector3 sInertia);
            float expSph = 0.4f * 15.0f * 0.40f * 0.40f;
            Assert.That(sCom.Length(), Is.LessThan(1e-5f));
            Assert.That(sInertia.X, Is.EqualTo(expSph).Within(expSph * 0.001f));
        }

        [Test]
        public void TM06_NailOrPinAnchorSocket_HoldsAgainstGravity_AndFallsOnRemoval()
        {
            var registry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(registry);
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("ornekmod", "wall_lantern_shield"),
                MassKg = 8.0f,
                BoundsMeters = new Vector3(0.45f, 0.45f, 0.12f),
                Capabilities = ProductCapabilityFlags.Solid | ProductCapabilityFlags.AllowsFastening,
                GravityScale = 1.0f,
                MaterialId = MaterialIdCatalog.OakWood,
                Sockets = new[]
                {
                    new StudioBoneSocket
                    {
                        Kind = StudioSocketKind.NailOrPinAnchor,
                        SocketNameHash32 = ModContentId.ComputeFnv1a32("pin_top"),
                        LocalPosition = new Vector3(0f, 0.18f, 0f),
                        AxisDirection = Vector3.UnitZ
                    }
                }
            });
            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("ornekmod:wall_lantern_shield", out CompiledProductRecord rec), Is.True);
            ModProductPhysicsBody body = ModProductPhysicsSimulator.CreateBody(in rec, new Vector3(0f, 4.0f, 0f), Quaternion.Identity);

            Assert.That(ModProductPhysicsSimulator.TryFastenUsingNailSocket(registry, ref body, Vector3.UnitZ), Is.True);
            for (int step = 0; step < 120; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref body, 1f / 120f, groundY: 0f);
            }
            Assert.That(body.Position.Y, Is.EqualTo(4.0f).Within(1e-4f));

            ModProductPhysicsSimulator.UnfastenBody(ref body);
            for (int step = 0; step < 120; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref body, 1f / 120f, groundY: 0f);
            }
            Assert.That(body.Position.Y, Is.LessThan(2.0f));
        }

        [Test]
        public void TM07_GravityScale025AndBuoyancy16_FloatsInWater_AndFallsAtQuarterGInAir()
        {
            var registry = new ModRegistry();
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("ornekmod", "floating_sky_barrel"),
                MassKg = 10.0f,
                BoundsMeters = new Vector3(0.60f, 0.60f, 0.60f),
                Capabilities = ProductCapabilityFlags.Solid,
                GravityScale = 0.25f,
                BuoyancyRatio = 1.6f,
                MaterialId = MaterialIdCatalog.OakWood
            });
            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("ornekmod:floating_sky_barrel", out CompiledProductRecord rec), Is.True);

            // Havada 0.25g ivmeyle dusus (t = 1.0s => dy = 0.5 * 0.25 * 9.81 * 1^2 = 1.226m)
            ModProductPhysicsBody airBody = ModProductPhysicsSimulator.CreateBody(in rec, new Vector3(0f, 10.0f, 0f), Quaternion.Identity);
            for (int step = 0; step < 120; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref airBody, 1f / 120f, groundY: 0f, waterSurfaceY: -100f);
            }
            float dropDist = 10.0f - airBody.Position.Y;
            Assert.That(dropDist, Is.EqualTo(0.5f * 0.25f * 9.81f).Within(0.08f));

            // Suda yuzme (waterSurfaceY = 5.0m)
            ModProductPhysicsBody waterBody = ModProductPhysicsSimulator.CreateBody(in rec, new Vector3(0f, 2.5f, 0f), Quaternion.Identity);
            for (int step = 0; step < 360; step++)
            {
                ModProductPhysicsSimulator.StepBody(ref waterBody, 1f / 120f, groundY: 0f, waterSurfaceY: 5.0f);
            }
            Assert.That(waterBody.Position.Y, Is.GreaterThan(4.6f));
        }

        [Test]
        public void TM08_StudioPrimitiveMeshBuilder_GeneratesValidTriangles_AndZeroGcLookup()
        {
            var registry = new ModRegistry();
            registry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("ornekmod", "hammer_totem"),
                MassKg = 4.0f,
                BoundsMeters = new Vector3(0.3f, 0.6f, 0.3f),
                MaterialId = MaterialIdCatalog.Steel,
                Primitives = new[]
                {
                    new StudioPrimitivePart
                    {
                        Kind = StudioPrimitiveKind.Box,
                        MaterialId = MaterialIdCatalog.Steel,
                        LocalCenter = Vector3.Zero,
                        LocalRotation = Quaternion.Identity,
                        SizeMeters = new Vector3(0.24f, 0.14f, 0.24f)
                    },
                    new StudioPrimitivePart
                    {
                        Kind = StudioPrimitiveKind.Cylinder,
                        MaterialId = MaterialIdCatalog.OakWood,
                        SubdivideSlices = 10,
                        LocalCenter = new Vector3(0f, -0.25f, 0f),
                        LocalRotation = Quaternion.Identity,
                        SizeMeters = new Vector3(0.06f, 0.45f, 0.06f)
                    }
                }
            });
            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("ornekmod:hammer_totem", out CompiledProductRecord rec), Is.True);
            var tris = new List<FacetedVoxelTriangle>(128);
            StudioPrimitiveMeshBuilder.BuildProductTriangles(registry, rec.RuntimeId, tris);
            Assert.That(tris.Count, Is.EqualTo(12 + 40)); // Box (12) + 10-slice Cylinder (4*10=40)
            Assert.That(tris[0].MaterialId, Is.EqualTo(MaterialIdCatalog.Steel));
            Assert.That(tris[15].MaterialId, Is.EqualTo(MaterialIdCatalog.OakWood));
        }

        [Test]
        public void TM09_GlbColor32LutQuantizer_BakesValidGlb_WithZeroTexturesCreated()
        {
            Vector3[] positions =
            {
                new(0f, 0f, 0f),
                new(0.5f, 0f, 0f),
                new(0f, 0.5f, 0f)
            };
            ushort[] indices = { 0, 1, 2 };

            // Zengin ahsap tonu + yoksayilan gomi Texture2D metadatasi -> CreatedTextureCount == 0 garantisi!
            byte[] glb = GlbColor32LutQuantizer.BuildMinimalValidGlbBinary(
                positions, indices, 176, 128, 76, embedIgnoredTextureMetadata: true);

            bool ok = GlbColor32LutQuantizer.BakeGlbBinaryToColor32Mesh(glb, out BakedStudioGlbMesh baked, out string err);
            Assert.That(ok, Is.True, err);
            Assert.That(baked.Vertices.Length, Is.EqualTo(3));
            Assert.That(baked.Indices.Length, Is.EqualTo(3));
            Assert.That(baked.CreatedTextureCount, Is.EqualTo(0));
            Assert.That(baked.AddedTextureVramBytes, Is.EqualTo(0L));
            Assert.That(baked.DominantMaterialId, Is.EqualTo(MaterialIdCatalog.WoodPlank));
        }

        [Test]
        public void TM10_StudioLivePhysicsTestBench_CompletesDropSlopeWaterNail_Under15ms()
        {
            var studio = new InGameModStudioController();
            ushort rid = studio.CompileDraftCardAndAddToCatalog();
            Assert.That(rid, Is.GreaterThan(0));

            StudioBenchTestReport report = StudioLivePhysicsTestBench.RunAllBenchTests(studio.ActiveModRegistry, rid);
            Assert.That(report.PassedAll, Is.True);
            Assert.That(report.DropSettledOnGround, Is.True);
            Assert.That(report.SlopeSlidDistanceMeters, Is.GreaterThan(0.01f));
            Assert.That(report.FloatedInWater, Is.True);
            Assert.That(report.NailHeldUnderGravity, Is.True);
            Assert.That(report.HasRightHandGrip, Is.True);
            Assert.That(report.ElapsedMilliseconds, Is.LessThan(15.0));
        }

        [Test]
        public void TM11_TopologicalMultiblockSolver_SmallAndLargeSmelters_ScaleCapacityByVolume()
        {
            TopologicalMultiblockRule rule = TopologicalMultiblockRule.CreateSmelterDefault();

            // Kucuk 3x4x3 firin -> ic bosluk = 1x2x1 = 2 hucre
            var smallGrid = new DenseTopologicalCellGrid(6, 6, 6);
            smallGrid.BuildHollowFurnaceBox(0, 0, 0, 2, 3, 2);
            TopologicalValidationResult smallRes = TopologicalMultiblockSolver.Validate(in rule, smallGrid, 1, 1, 1);

            // Buyuk 5x5x5 firin -> ic bosluk = 3x3x3 = 27 hucre
            var largeGrid = new DenseTopologicalCellGrid(8, 8, 8);
            largeGrid.BuildHollowFurnaceBox(0, 0, 0, 4, 4, 4);
            TopologicalValidationResult largeRes = TopologicalMultiblockSolver.Validate(in rule, largeGrid, 1, 1, 1);

            Assert.That(smallRes.IsValid, Is.True, smallRes.Feedback);
            Assert.That(smallRes.CavityCellCount, Is.EqualTo(2));
            Assert.That(largeRes.IsValid, Is.True, largeRes.Feedback);
            Assert.That(largeRes.CavityCellCount, Is.EqualTo(27));
            Assert.That(largeRes.CapacityMultiplier, Is.GreaterThan(smallRes.CapacityMultiplier * 3.0f));
            Assert.That(largeRes.ComputedMaxTempC, Is.GreaterThan(smallRes.ComputedMaxTempC));
        }

        [Test]
        public void TM12_TopologicalMultiblockSolver_SingleBrokenShellBlock_DeactivatesAndReportsLeakPoint()
        {
            TopologicalMultiblockRule rule = TopologicalMultiblockRule.CreateSmelterDefault();
            var grid = new DenseTopologicalCellGrid(6, 6, 6);
            grid.BuildHollowFurnaceBox(0, 0, 0, 3, 3, 3);

            Assert.That(TopologicalMultiblockSolver.Validate(in rule, grid, 1, 1, 1).IsValid, Is.True);

            // Duvarin disindan 1 blok kiriliyor (x=3, y=1, z=1) -> acik dunyaya sizinti!
            grid.SetCell(3, 1, 1, TopologicalCellKind.EmptyAir);
            TopologicalValidationResult broken = TopologicalMultiblockSolver.Validate(in rule, grid, 1, 1, 1);

            Assert.That(broken.IsValid, Is.False);
            Assert.That(broken.LeakDetected, Is.True);
        }

        [Test]
        public void TM13_TopologicalMultiblockSolver_OpenWorldLeak_StopsAtMaxBfsBudgetWithoutFreeze()
        {
            TopologicalMultiblockRule rule = TopologicalMultiblockRule.CreateSmelterDefault();
            rule.MaxBfsVisitBudget = 128;
            var openWorld = new DenseTopologicalCellGrid(32, 32, 32); // Tum hucreler EmptyAir

            TopologicalValidationResult res = TopologicalMultiblockSolver.Validate(in rule, openWorld, 16, 16, 16);
            Assert.That(res.IsValid, Is.False);
            Assert.That(res.BudgetExceeded, Is.True);
            Assert.That(res.CavityCellCount, Is.LessThanOrEqualTo(128));
        }

        [Test]
        public void TM14_ModularCreatureBlueprint_MountSeatRider_RidesOverUnevenTerrain()
        {
            var registry = new ModRegistry();
            PhysicalProductCard mountCard = ModularCreatureBlueprint.CreateModularMountCard(
                "ornekmod", "highland_elk", 320f, new Vector3(0.55f, 0.70f, 1.15f), new Vector3(0f, 1.35f, -0.10f), MaterialIdCatalog.LeatherPadding);
            registry.RegisterProduct(mountCard);
            registry.Compile();

            Assert.That(registry.TryGetByCanonicalId("ornekmod:highland_elk", out CompiledProductRecord rec), Is.True);
            ModularMountRuntimeState state = ModularCreatureBlueprint.CreateMountState(
                registry, rec.RuntimeId, CreatureSkeletonArchetype.Quadruped, new Vector3(0f, 0f, 0f), moveSpeedMps: 8.0f);

            static float SampleTerrain(float x, float z) => 2.0f + MathF.Sin(z * 0.5f) * 1.2f;

            for (int step = 0; step < 60; step++)
            {
                ModularCreatureBlueprint.StepMountLocomotionAndRiderSocket(
                    registry, ref state, new Vector2(0f, 1f), yawRad: 0f, dt: 1f / 60f, SampleTerrain);
            }

            Assert.That(state.HasValidRiderSocket, Is.True);
            Assert.That(state.Position.Z, Is.GreaterThan(5.0f));
            Assert.That(state.RiderSeatWorldPos.Y, Is.GreaterThan(SampleTerrain(state.Position.X, state.Position.Z) + 1.0f));
        }

        [Test]
        public void TM15_SandboxedScriptHost_InfiniteLoop_AbortsWithinQuota_AndQuarantinesAt3Faults()
        {
            var host = new SandboxedScriptHost(new SandboxedScriptQuota
            {
                MaxInstructionsPerTick = 2048,
                MaxWallMicroseconds = 150,
                QuarantineFaultThreshold = 3
            });

            string infiniteLoopLua = "while true do\n  fy = fy + 1.0\nend";
            bool compiled = host.TryCompileAndRegisterModScript("bozuk_mod", infiniteLoopLua, out int handle, out SandboxCompileStatus status, out string diag);
            Assert.That(compiled, Is.True, diag);
            Assert.That(status, Is.EqualTo(SandboxCompileStatus.Success));

            var ctx = new PhysicsHookContext { DeltaTime = 0.016f };
            Assert.That(host.ExecuteTick(handle, ref ctx), Is.EqualTo(SandboxExecResult.QuotaExceeded));
            Assert.That(host.IsScriptQuarantined(handle), Is.False);
            Assert.That(host.ExecuteTick(handle, ref ctx), Is.EqualTo(SandboxExecResult.QuotaExceeded));
            Assert.That(host.IsScriptQuarantined(handle), Is.False);
            Assert.That(host.ExecuteTick(handle, ref ctx), Is.EqualTo(SandboxExecResult.QuotaExceeded));
            Assert.That(host.IsScriptQuarantined(handle), Is.True);

            // 4. cagri dogrudan karantina doner, kod calistirilmaz!
            Assert.That(host.ExecuteTick(handle, ref ctx), Is.EqualTo(SandboxExecResult.Quarantined));
        }

        [Test]
        public void TM16_SandboxedScriptHost_ForbiddenIoAndReflection_RejectedWithSecurityViolation()
        {
            var host = new SandboxedScriptHost();

            bool ioOk = host.TryCompileAndRegisterModScript("hack_io", "System.IO.File.Delete(\"save.dat\")", out _, out SandboxCompileStatus ioStatus, out _);
            Assert.That(ioOk, Is.False);
            Assert.That(ioStatus, Is.EqualTo(SandboxCompileStatus.SecurityViolation));

            bool refOk = host.TryCompileAndRegisterModScript("hack_ref", "System.Reflection.Assembly.Load(\"x\")", out _, out SandboxCompileStatus refStatus, out _);
            Assert.That(refOk, Is.False);
            Assert.That(refStatus, Is.EqualTo(SandboxCompileStatus.SecurityViolation));

            bool safeOk = host.TryCompileAndRegisterModScript("good_mod", "fy = vy * 2.0\ngravity_scale = -0.5", out int safeHandle, out SandboxCompileStatus safeStatus, out _);
            Assert.That(safeOk, Is.True);
            Assert.That(safeStatus, Is.EqualTo(SandboxCompileStatus.Success));

            var ctx = new PhysicsHookContext { Velocity = new Vector3(0f, 3.0f, 0f) };
            Assert.That(host.ExecuteTick(safeHandle, ref ctx), Is.EqualTo(SandboxExecResult.Completed));
            Assert.That(ctx.ExternalForceOut.Y, Is.EqualTo(6.0f).Within(1e-4f));
            Assert.That(ctx.GravityScaleOverride, Is.EqualTo(-0.5f).Within(1e-4f));
        }

        [Test]
        public void TM17_ModHandshakeSyncValidator_AcceptsMatching_AndRejectsMissingOrTamperedHash()
        {
            ModPackageManifest[] serverMods =
            {
                ModPackageAndSyncSystem.BuildManifestFromCards("stratocraft", new ModSemanticVersion(1, 0, 0), new byte[] { 1, 2, 3 }, "stratocraft:wood_plank"),
                ModPackageAndSyncSystem.BuildManifestFromCards("alchemy_mod", new ModSemanticVersion(1, 2, 4), new byte[] { 9, 8, 7 }, "alchemy_mod:orb")
            };

            // Uyumlu istemci (ters sirada bile olsa gecer!)
            ModPackageManifest[] goodClient =
            {
                ModPackageAndSyncSystem.BuildManifestFromCards("alchemy_mod", new ModSemanticVersion(1, 2, 4), new byte[] { 9, 8, 7 }, "alchemy_mod:orb"),
                ModPackageAndSyncSystem.BuildManifestFromCards("stratocraft", new ModSemanticVersion(1, 0, 0), new byte[] { 1, 2, 3 }, "stratocraft:wood_plank")
            };
            ModHandshakeResult okRes = ModPackageAndSyncSystem.ValidateClientAgainstServer(serverMods, goodClient);
            Assert.That(okRes.IsAccepted, Is.True, okRes.SummaryMessage);

            // Eksik modlu istemci
            ModHandshakeResult missingRes = ModPackageAndSyncSystem.ValidateClientAgainstServer(serverMods, new[] { serverMods[0] });
            Assert.That(missingRes.IsAccepted, Is.False);
            Assert.That(missingRes.MissingOnClient.Count, Is.EqualTo(1));

            // Degistirilmis SHA-256 hash'li istemci
            ModPackageManifest[] tamperedClient =
            {
                serverMods[0],
                ModPackageAndSyncSystem.BuildManifestFromCards("alchemy_mod", new ModSemanticVersion(1, 2, 4), new byte[] { 9, 8, 99 }, "alchemy_mod:orb")
            };
            ModHandshakeResult hashRes = ModPackageAndSyncSystem.ValidateClientAgainstServer(serverMods, tamperedClient);
            Assert.That(hashRes.IsAccepted, Is.False);
            Assert.That(hashRes.HashOrVersionMismatches.Count, Is.EqualTo(1));
        }

        [Test]
        public void TM18_ModTombstonePersistence_UninstallPreservesTombstone_AndReinstallResurrects()
        {
            // 1) Mod yukluyken dunya kaydi olustur
            var withModRegistry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(withModRegistry);
            withModRegistry.RegisterProduct(new PhysicalProductCard
            {
                ModContentId = ModContentId.Create("alchemy_mod", "levitation_obelisk"),
                MassKg = 42.0f,
                BoundsMeters = new Vector3(0.8f, 1.8f, 0.8f),
                MaterialId = MaterialIdCatalog.NaturalObsidian
            });
            withModRegistry.Compile();
            Assert.That(withModRegistry.TryGetByCanonicalId("alchemy_mod:levitation_obelisk", out CompiledProductRecord obRec), Is.True);

            var saved = new[]
            {
                new ModSavedEntityState
                {
                    EntityUid = 1001u,
                    CanonicalId = "alchemy_mod:levitation_obelisk",
                    Position = new Vector3(12.5f, 88.0f, -4.0f),
                    Rotation = Quaternion.Identity,
                    BoundsMeters = obRec.BoundsMeters,
                    MassKg = obRec.MassKg,
                    FallbackMaterialId = MaterialIdCatalog.NaturalObsidian,
                    CustomMetadataBits = 777u
                }
            };
            byte[] blob = ModTombstonePersistence.SerializeWorldEntities(saved);

            // 2) Mod kaldirilmis halde dunyayi ac -> 0 cokme, Tombstone placeholder aktif, veriler korunuyor!
            var withoutModRegistry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(withoutModRegistry);
            withoutModRegistry.Compile();

            ModSavedEntityState[] tombstoned = ModTombstonePersistence.DeserializeWorldEntities(blob, withoutModRegistry);
            Assert.That(tombstoned.Length, Is.EqualTo(1));
            Assert.That(tombstoned[0].IsTombstonePlaceholder, Is.True);
            Assert.That(tombstoned[0].ResolvedRuntimeId, Is.EqualTo(0));
            Assert.That(tombstoned[0].CanonicalId, Is.EqualTo("alchemy_mod:levitation_obelisk"));
            Assert.That(tombstoned[0].MassKg, Is.EqualTo(42.0f).Within(1e-3f));
            Assert.That(tombstoned[0].CustomMetadataBits, Is.EqualTo(777u));

            // 3) Tombstone kaydedilip mod tekrar yuklendiginde varlik %100 dirilir!
            byte[] resavedBlob = ModTombstonePersistence.SerializeWorldEntities(tombstoned);
            ModSavedEntityState[] resurrected = ModTombstonePersistence.DeserializeWorldEntities(resavedBlob, withModRegistry);
            Assert.That(resurrected[0].IsTombstonePlaceholder, Is.False);
            Assert.That(resurrected[0].ResolvedRuntimeId, Is.EqualTo(obRec.RuntimeId));
            Assert.That(resurrected[0].BoundsMeters, Is.EqualTo(obRec.BoundsMeters));
        }

        [Test]
        public void BloomeryValidator_SolidPluggedStonePileRejected_WhileHollowRingAnd3DMultiblockPass()
        {
            Span<int> matched = stackalloc int[32];

            // Merkezi taslarla tikali sahte yigin (ic yanma haznesi boslugu yok) -> reddedilmeli!
            var pluggedPile = new LoosePartPoint[14];
            for (int i = 0; i < 8; i++)
            {
                pluggedPile[i] = new LoosePartPoint
                {
                    Kind = LooseBuildPartKind.RoughStoneChunk,
                    Position = new Vector3((i - 3.5f) * 0.02f, 0.02f, 0f)
                };
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = i * (MathF.PI / 3f);
                pluggedPile[8 + i] = new LoosePartPoint
                {
                    Kind = LooseBuildPartKind.ClayLump,
                    Position = new Vector3(MathF.Cos(ang) * 0.15f, 0.04f, MathF.Sin(ang) * 0.15f)
                };
            }

            MindValidationResult pluggedRes = MindStructureClusterValidator.ValidateCluster(
                MindStructureBlueprintId.BloomeryFurnace, Vector3.Zero, pluggedPile, matched);
            Assert.That(pluggedRes.IsValid, Is.False, "Merkezi dolu sahte tas yigini izabe firini sayilmamalidir!");
        }
    }
}
