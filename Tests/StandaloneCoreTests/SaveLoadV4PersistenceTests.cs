#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R7 (AK-37 / DOK4): BinaryFormatVersion = 4 Save/Load kalicilik, v3 geriye uyumlu okuma,
    /// yan-dosya (sidecar) akis hizalama, bozuk/kesik baslik &amp; govde korumasi ve 0-GC steady-state sozlesme testleri.
    /// </summary>
    [TestFixture]
    public sealed class SaveLoadV4PersistenceTests
    {
        private const uint TrailingSidecarSentinel = 0x494E5452u; // 'INTR' (Stage1TimberInteriorController stream cursor guard)

        [Test]
        public void R7_01_BinaryFormatConstants_AreUpgradedToVersion4()
        {
            Assert.That(Stage1RigidTimberBridge.BinaryFormatMagic, Is.EqualTo(0x52544232u));
            Assert.That(Stage1RigidTimberBridge.LegacyV2BinaryFormatVersion, Is.EqualTo(2));
            Assert.That(Stage1RigidTimberBridge.LegacyV3BinaryFormatVersion, Is.EqualTo(3));
            Assert.That(Stage1RigidTimberBridge.LegacyV4BinaryFormatVersion, Is.EqualTo(4));
            Assert.That(Stage1RigidTimberBridge.LegacyV5BinaryFormatVersion, Is.EqualTo(5));
            Assert.That(Stage1RigidTimberBridge.LegacyV6BinaryFormatVersion, Is.EqualTo(6));
            Assert.That(Stage1RigidTimberBridge.MinSupportedBinaryFormatVersion, Is.EqualTo(7));
            Assert.That(Stage1RigidTimberBridge.BinaryFormatVersion, Is.EqualTo(7));
            Assert.That(Stage1RigidTimberBridge.RevisionV4TailMagic, Is.EqualTo(0x52563453u));
            Assert.That(Stage1RigidTimberBridge.RevisionV5TailMagic, Is.EqualTo(0x52563553u));
            Assert.That(Stage1RigidTimberBridge.RevisionV6TailMagic, Is.EqualTo(0x52563653u));
            Assert.That(Stage1RigidTimberBridge.RevisionV7TailMagic, Is.EqualTo(0x52563753u));
        }

        [Test]
        public void R7_02_V4_EmptyRevisionPayload_RoundTripsCleanly_AndPreservesTrailingStreamAlignment()
        {
            BridgePieceBinaryRecord oakLog = BuildSampleTimberPiece(pieceId: 10001u);
            CornerBond4Interface bond = BuildSampleBond(bondId: 501u, pieceA: 10001u, pieceB: 10002u);

            var input = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 10050u,
                NextBondId = 510u,
                NextIslandId = 7,
                Pieces = new[] { oakLog },
                Bonds = new[] { bond },
                RevisionV4 = RevisionV4SavePayload.CreateDefault()
            };

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in input, Stage1RigidTimberBridge.BinaryFormatVersion);
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus status);

            Assert.That(ok, Is.True);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.Success));
            Assert.That(loaded.FormatVersion, Is.EqualTo(Stage1RigidTimberBridge.BinaryFormatVersion));
            Assert.That(loaded.NextPieceId, Is.EqualTo(10050u));
            Assert.That(loaded.NextBondId, Is.EqualTo(510u));
            Assert.That(loaded.NextIslandId, Is.EqualTo(7));
            Assert.That(loaded.Pieces, Is.Not.Null);
            Assert.That(loaded.Pieces!.Length, Is.EqualTo(1));
            Assert.That(loaded.Pieces[0].ConcreteMix, Is.EqualTo(ConcreteMixKind.None));
            Assert.That(loaded.Pieces[0].AirVoid01, Is.EqualTo(0f));
            Assert.That(loaded.Pieces[0].LinkedSlurryPuddleIdx, Is.EqualTo((short)-1));

            Assert.That(loaded.Bonds, Is.Not.Null);
            Assert.That(loaded.Bonds!.Length, Is.EqualTo(1));
            Assert.That(loaded.Bonds[0].BondId, Is.EqualTo(501u));
            Assert.That(loaded.Bonds[0].LoadRole, Is.EqualTo(StructuralBondLoadRole.LateralStitchOnly));

            Assert.That(loaded.RevisionV4.HasAnySectionData, Is.False);
            Assert.That(loaded.RevisionV4.WeatherAmbientTempC, Is.EqualTo(20.0f).Within(1e-5f));
            Assert.That(loaded.RevisionV4.SlurryPuddles, Is.Null);
            Assert.That(loaded.RevisionV4.PotLifeEntries, Is.Null);
            Assert.That(loaded.RevisionV4.SitePiles, Is.Null);
            Assert.That(loaded.RevisionV4.TarpaulinSheds, Is.Null);
            Assert.That(loaded.RevisionV4.SiteBraziers, Is.Null);
            Assert.That(loaded.RevisionV4.CargoCarriers, Is.Null);

            // Stream cursor must sit on the exact trailing sidecar sentinel byte
            Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSidecarSentinel));
        }

        [Test]
        public void R7_03_V4_FullPopulatedRoundTrip_AllFourConcreteMixes_SlurryPuddles_PotLife_SitePiles_Bom_Shed_Brazier_Carriers_AndCustomMesh()
        {
            // 1) Simulate a live ViscousConcreteSlurrySystem with both a confined formwork pour & an unconfined slump puddle
            var liveSlurry = new ViscousConcreteSlurrySystem { EmitTransitionLogs = false };
            int puddleConfined = liveSlurry.InjectPour(
                new Vector3(14.0f, 64.0f, -8.0f),
                ConcreteMixKind.HydraulicResonanceC40,
                volumeLiters: 48.0f,
                isConfinedInFormwork: true,
                formHalfX: 0.40f,
                formHalfZ: 0.40f,
                terrainHeightSampler: (_, _) => 64.0f);
            liveSlurry.ApplyCompactionImpulse(new Vector3(14.0f, 64.2f, -8.0f), CompactionToolKind.ResonanceCompactionStaff, out _);
            liveSlurry.StepSimulation(0.5f, ambientTempC: -14.0f, nearBrazier: true, out _);

            int puddleSlump = liveSlurry.InjectPour(
                new Vector3(22.4f, 63.5f, 5.2f),
                ConcreteMixKind.RomanPozzolana,
                volumeLiters: 32.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (x, z) => 63.5f + 0.02f * (x - 22.4f) - 0.01f * (z - 5.2f));
            liveSlurry.SetPuddleSubmergedState(puddleSlump, isUnderwater: true);
            liveSlurry.StepSimulation(0.6f, ambientTempC: 12.0f, nearBrazier: false, out _);

            Assert.That(puddleConfined, Is.GreaterThanOrEqualTo(0));
            Assert.That(puddleSlump, Is.GreaterThanOrEqualTo(0));

            RevisionV4SlurryPuddleSnapshot[]? capturedPuddles = RevisionV4SavePayload.CaptureSlurryPuddles(liveSlurry);
            Assert.That(capturedPuddles, Is.Not.Null);
            Assert.That(capturedPuddles!.Length, Is.EqualTo(2));

            // 2) Build pieces covering all 4 ConcreteMixKinds + AirVoid01 compaction states + custom arch voussoir triangles
            BridgePieceBinaryRecord pGrobeton = BuildSampleConcretePiece(
                20001u, ConcreteMixKind.Grobeton, airVoid01: 0.085f, cure01: 0.92f, fill01: 1.0f, puddleIdx: -1);
            BridgePieceBinaryRecord pRoman = BuildSampleConcretePiece(
                20002u, ConcreteMixKind.RomanPozzolana, airVoid01: 0.022f, cure01: 0.65f, fill01: 0.75f, puddleIdx: (short)puddleSlump);
            BridgePieceBinaryRecord pC25 = BuildSampleConcretePiece(
                20003u, ConcreteMixKind.StructuralC25, airVoid01: 0.025f, cure01: 0.48f, fill01: 0.60f, puddleIdx: -1);
            BridgePieceBinaryRecord pResonance = BuildSampleConcretePiece(
                20004u, ConcreteMixKind.HydraulicResonanceC40, airVoid01: 0.010f, cure01: 0.33f, fill01: 0.80f, puddleIdx: (short)puddleConfined);
            pResonance.GablePieceRole = 1;
            pResonance.CustomLocalTris = new[]
            {
                new FacetedVoxelTriangle
                {
                    V0 = new Vector3(-0.25f, 0f, -0.25f),
                    V1 = new Vector3(0.25f, 0f, -0.25f),
                    V2 = new Vector3(0f, 0.50f, 0.25f),
                    Normal = Vector3.Normalize(new Vector3(0f, 0.4472136f, 0.8944272f)),
                    MaterialId = MaterialIdCatalog.WetPortlandConcrete,
                    Temperature = 12,
                    FacetShade = 198,
                    AmbientOcclusion = 240
                }
            };

            // 3) Populate full RevisionV4SavePayload across all site revision systems
            var bomTracker = new SiteBomTrackerBuffer();
            var reqBom = new SiteBomCounts
            {
                Bricks = 480,
                Ashlar = 64,
                Logs = 32,
                Planks = 96,
                MortarBuckets = 40,
                ConcreteBuckets = 24,
                CementBags = 18,
                Formwork = 28,
                Rebar = 20,
                SteelHColumns = 8,
                SteelXBraces = 12
            };
            var availBom = new SiteBomCounts
            {
                Bricks = 48, // 10% < 20% -> low stock bit 0
                Ashlar = 64,
                Logs = 28,
                Planks = 90,
                MortarBuckets = 4, // 10% < 20% -> low stock bit 4
                ConcreteBuckets = 16,
                CementBags = 2, // 11.1% < 20% -> low stock bit 6
                Formwork = 24,
                Rebar = 18,
                SteelHColumns = 8,
                SteelXBraces = 10
            };
            bomTracker.RecomputeBom(in reqBom, in availBom);

            var payload = new RevisionV4SavePayload
            {
                NearSiteBrazierHint = true,
                WeatherAmbientTempC = -12.5f,
                WeatherUnderRain = true,
                HasActiveSiteBomPlan = bomTracker.HasActivePlan,
                SiteBomLowStockMask = bomTracker.LowStockMask,
                SiteBomRequired = reqBom,
                SiteBomAvailable = availBom,
                SlurryPuddles = capturedPuddles,
                PotLifeEntries = new[]
                {
                    new RevisionV4PotLifeEntry
                    {
                        SlotOrStationId = 3,
                        IsStationTrough = 0,
                        IsContinuousMixerPowered = 0,
                        PotLife = new ConcretePotLifeState
                        {
                            MixKind = ConcreteMixKind.StructuralC25,
                            IsActive = 1,
                            IsExpiredSolidified = 0,
                            Reserved0 = 0,
                            TotalPotLifeSeconds = 900f,
                            RemainingSeconds = 612.25f
                        }
                    },
                    new RevisionV4PotLifeEntry
                    {
                        SlotOrStationId = 402,
                        IsStationTrough = 1,
                        IsContinuousMixerPowered = 1,
                        PotLife = new ConcretePotLifeState
                        {
                            MixKind = ConcreteMixKind.HydraulicResonanceC40,
                            IsActive = 1,
                            IsExpiredSolidified = 0,
                            Reserved0 = 0,
                            TotalPotLifeSeconds = 720f,
                            RemainingSeconds = 720f
                        }
                    }
                },
                SitePiles = new[]
                {
                    new SiteMaterialPileRecord
                    {
                        Id = 71u,
                        Kind = SiteMaterialPileKind.StoneBrickPallet,
                        MaterialId = MaterialIdCatalog.FiredClayBrick,
                        IsActive = true,
                        Position = new Vector3(10.5f, 64.0f, -4.25f),
                        CurrentCount = 48,
                        MaxCapacity = 64
                    },
                    new SiteMaterialPileRecord
                    {
                        Id = 72u,
                        Kind = SiteMaterialPileKind.SpoilPile,
                        MaterialId = MaterialIdCatalog.Dirt,
                        IsActive = true,
                        Position = new Vector3(16.0f, 64.0f, -2.0f),
                        CurrentCount = 37,
                        MaxCapacity = 64
                    }
                },
                TarpaulinSheds = new[]
                {
                    new SiteTarpaulinShedRecord
                    {
                        Id = 801u,
                        IsActive = true,
                        Position = new Vector3(12.0f, 64.0f, -6.5f),
                        YawDegrees = 90.0f,
                        ShelterRadiusM = 2.60f,
                        CanopyHeightM = 2.30f
                    }
                },
                SiteBraziers = new[]
                {
                    new SiteBrazierRecord
                    {
                        Id = 901u,
                        IsActive = true,
                        IsLit = true,
                        FuelCount = 5,
                        Position = new Vector3(14.5f, 64.0f, -7.5f),
                        HeatRadiusM = 4.50f,
                        BurnRemainingSec = 742.5f
                    }
                },
                CargoCarriers = new[]
                {
                    new RevisionV4CargoCarrierSnapshot
                    {
                        CarrierId = 1001u,
                        CarrierKind = RevisionV4CargoCarrierKind.Wheelbarrow,
                        Position = new Vector3(11.2f, 64.0f, -3.1f),
                        YawDegrees = 45.0f,
                        TareMassKg = 18.0f,
                        CargoMassKg = 54.0f,
                        PrimaryItemId = 44,
                        PrimaryCount = 18,
                        SecondaryItemId = 0,
                        SecondaryCount = 0
                    },
                    new RevisionV4CargoCarrierSnapshot
                    {
                        CarrierId = 1002u,
                        CarrierKind = RevisionV4CargoCarrierKind.LogAndSteelCart,
                        Position = new Vector3(18.0f, 64.0f, -9.0f),
                        YawDegrees = 180.0f,
                        TareMassKg = 42.0f,
                        CargoMassKg = 195.0f,
                        PrimaryItemId = 108,
                        PrimaryCount = 3,
                        SecondaryItemId = 109,
                        SecondaryCount = 2
                    }
                }
            };

            var inputSnapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 20010u,
                NextBondId = 900u,
                NextIslandId = 14,
                Pieces = new[] { pGrobeton, pRoman, pC25, pResonance },
                Bonds = new[] { BuildSampleBond(888u, 20001u, 20003u) },
                RevisionV4 = payload
            };

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in inputSnapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus status);

            Assert.That(ok, Is.True);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.Success));
            Assert.That(loaded.FormatVersion, Is.EqualTo(Stage1RigidTimberBridge.BinaryFormatVersion));
            Assert.That(loaded.NextPieceId, Is.EqualTo(20010u));
            Assert.That(loaded.NextBondId, Is.EqualTo(900u));
            Assert.That(loaded.NextIslandId, Is.EqualTo(14));
            Assert.That(loaded.Pieces!.Length, Is.EqualTo(4));

            // Per-piece v4 concrete mix + airVoid01 + linked slurry puddle assertions
            Assert.That(loaded.Pieces[0].ConcreteMix, Is.EqualTo(ConcreteMixKind.Grobeton));
            Assert.That(loaded.Pieces[0].AirVoid01, Is.EqualTo(0.085f).Within(1e-6f));
            Assert.That(loaded.Pieces[0].LinkedSlurryPuddleIdx, Is.EqualTo((short)-1));

            Assert.That(loaded.Pieces[1].ConcreteMix, Is.EqualTo(ConcreteMixKind.RomanPozzolana));
            Assert.That(loaded.Pieces[1].AirVoid01, Is.EqualTo(0.022f).Within(1e-6f));
            Assert.That(loaded.Pieces[1].FillRatio01, Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(loaded.Pieces[1].LinkedSlurryPuddleIdx, Is.EqualTo((short)puddleSlump));

            Assert.That(loaded.Pieces[2].ConcreteMix, Is.EqualTo(ConcreteMixKind.StructuralC25));
            Assert.That(loaded.Pieces[2].AirVoid01, Is.EqualTo(0.025f).Within(1e-6f));
            Assert.That(loaded.Pieces[2].CureRatio01, Is.EqualTo(0.48f).Within(1e-6f));

            Assert.That(loaded.Pieces[3].ConcreteMix, Is.EqualTo(ConcreteMixKind.HydraulicResonanceC40));
            Assert.That(loaded.Pieces[3].AirVoid01, Is.EqualTo(0.010f).Within(1e-6f));
            Assert.That(loaded.Pieces[3].LinkedSlurryPuddleIdx, Is.EqualTo((short)puddleConfined));
            Assert.That(loaded.Pieces[3].CustomLocalTris, Is.Not.Null);
            Assert.That(loaded.Pieces[3].CustomLocalTris!.Length, Is.EqualTo(1));
            Assert.That(loaded.Pieces[3].CustomLocalTris![0].MaterialId, Is.EqualTo(MaterialIdCatalog.WetPortlandConcrete));
            Assert.That(loaded.Pieces[3].CustomLocalTris![0].V2.Y, Is.EqualTo(0.50f).Within(1e-6f));

            // RevisionV4SavePayload assertions
            ref readonly RevisionV4SavePayload rv = ref loaded.RevisionV4;
            Assert.That(rv.NearSiteBrazierHint, Is.True);
            Assert.That(rv.WeatherUnderRain, Is.True);
            Assert.That(rv.WeatherAmbientTempC, Is.EqualTo(-12.5f).Within(1e-5f));
            Assert.That(rv.HasActiveSiteBomPlan, Is.True);
            Assert.That(rv.SiteBomLowStockMask, Is.EqualTo(bomTracker.LowStockMask));
            Assert.That(rv.SiteBomRequired.Bricks, Is.EqualTo(480));
            Assert.That(rv.SiteBomAvailable.Bricks, Is.EqualTo(48));
            Assert.That(rv.SiteBomRequired.SteelXBraces, Is.EqualTo(12));
            Assert.That(rv.SiteBomAvailable.CementBags, Is.EqualTo(2));

            // Slurry puddles & 256 cells exact match
            Assert.That(rv.SlurryPuddles, Is.Not.Null);
            Assert.That(rv.SlurryPuddles!.Length, Is.EqualTo(2));
            for (int p = 0; p < 2; p++)
            {
                Assert.That(rv.SlurryPuddles[p].Header.PuddleIndex, Is.EqualTo(capturedPuddles[p].Header.PuddleIndex));
                Assert.That(rv.SlurryPuddles[p].Header.DominantMixKind, Is.EqualTo(capturedPuddles[p].Header.DominantMixKind));
                Assert.That(rv.SlurryPuddles[p].Header.IsConfinedFormwork, Is.EqualTo(capturedPuddles[p].Header.IsConfinedFormwork));
                Assert.That(rv.SlurryPuddles[p].Header.IsSubmergedUnderwater, Is.EqualTo(capturedPuddles[p].Header.IsSubmergedUnderwater));
                Assert.That(rv.SlurryPuddles[p].Header.WetCellCount, Is.EqualTo(capturedPuddles[p].Header.WetCellCount));
                Assert.That(rv.SlurryPuddles[p].Header.TotalVolumeLiters, Is.EqualTo(capturedPuddles[p].Header.TotalVolumeLiters).Within(1e-4f));
                Assert.That(rv.SlurryPuddles[p].Header.AverageAirVoid01, Is.EqualTo(capturedPuddles[p].Header.AverageAirVoid01).Within(1e-6f));
                Assert.That(rv.SlurryPuddles[p].Header.AverageCure01, Is.EqualTo(capturedPuddles[p].Header.AverageCure01).Within(1e-6f));
                Assert.That(rv.SlurryPuddles[p].Cells, Is.Not.Null);
                Assert.That(rv.SlurryPuddles[p].Cells!.Length, Is.EqualTo(ViscousConcreteSlurrySystem.CellsPerPuddle));
                for (int c = 0; c < ViscousConcreteSlurrySystem.CellsPerPuddle; c++)
                {
                    SlurryColumnCell expC = capturedPuddles[p].Cells![c];
                    SlurryColumnCell actC = rv.SlurryPuddles[p].Cells![c];
                    Assert.That(actC.BaseElevationM, Is.EqualTo(expC.BaseElevationM).Within(1e-5f));
                    Assert.That(actC.FluidDepthM, Is.EqualTo(expC.FluidDepthM).Within(1e-6f));
                    Assert.That(actC.AirVoid01, Is.EqualTo(expC.AirVoid01).Within(1e-6f));
                    Assert.That(actC.Cure01, Is.EqualTo(expC.Cure01).Within(1e-6f));
                    Assert.That(actC.MixKind, Is.EqualTo(expC.MixKind));
                    Assert.That(actC.IsConfined, Is.EqualTo(expC.IsConfined));
                }
            }

            // Pot-life entries
            Assert.That(rv.PotLifeEntries!.Length, Is.EqualTo(2));
            Assert.That(rv.PotLifeEntries[0].SlotOrStationId, Is.EqualTo(3));
            Assert.That(rv.PotLifeEntries[0].PotLife.MixKind, Is.EqualTo(ConcreteMixKind.StructuralC25));
            Assert.That(rv.PotLifeEntries[0].PotLife.RemainingSeconds, Is.EqualTo(612.25f).Within(1e-4f));
            Assert.That(rv.PotLifeEntries[1].IsStationTrough, Is.EqualTo((byte)1));
            Assert.That(rv.PotLifeEntries[1].IsContinuousMixerPowered, Is.EqualTo((byte)1));
            Assert.That(rv.PotLifeEntries[1].PotLife.MixKind, Is.EqualTo(ConcreteMixKind.HydraulicResonanceC40));

            // SiteMaterialPile + SpoilPile
            Assert.That(rv.SitePiles!.Length, Is.EqualTo(2));
            Assert.That(rv.SitePiles[0].Kind, Is.EqualTo(SiteMaterialPileKind.StoneBrickPallet));
            Assert.That(rv.SitePiles[0].CurrentCount, Is.EqualTo(48));
            Assert.That(rv.SitePiles[1].Kind, Is.EqualTo(SiteMaterialPileKind.SpoilPile));
            Assert.That(rv.SitePiles[1].CurrentCount, Is.EqualTo(37));

            // Tarpaulin shed & SiteBrazier
            Assert.That(rv.TarpaulinSheds!.Length, Is.EqualTo(1));
            Assert.That(rv.TarpaulinSheds[0].Id, Is.EqualTo(801u));
            Assert.That(rv.TarpaulinSheds[0].ShelterRadiusM, Is.EqualTo(2.60f).Within(1e-5f));
            Assert.That(rv.SiteBraziers!.Length, Is.EqualTo(1));
            Assert.That(rv.SiteBraziers[0].IsActivelyHeating, Is.True);
            Assert.That(rv.SiteBraziers[0].BurnRemainingSec, Is.EqualTo(742.5f).Within(1e-4f));

            // Wheelbarrow & LogAndSteelCart mass snapshots
            Assert.That(rv.CargoCarriers!.Length, Is.EqualTo(2));
            Assert.That(rv.CargoCarriers[0].CarrierKind, Is.EqualTo(RevisionV4CargoCarrierKind.Wheelbarrow));
            Assert.That(rv.CargoCarriers[0].CargoMassKg, Is.EqualTo(54.0f).Within(1e-5f));
            Assert.That(rv.CargoCarriers[1].CarrierKind, Is.EqualTo(RevisionV4CargoCarrierKind.LogAndSteelCart));
            Assert.That(rv.CargoCarriers[1].CargoMassKg, Is.EqualTo(195.0f).Within(1e-5f));
            Assert.That(rv.CargoCarriers[1].PrimaryCount, Is.EqualTo(3));
            Assert.That(rv.CargoCarriers[1].SecondaryCount, Is.EqualTo(2));

            Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSidecarSentinel));
        }

        [Test]
        public void R7_04_LegacyV3Blob_ReadsIntoV4Reader_WithGracefulDefaults_ZeroCrash_AndExactSidecarStreamBoundary()
        {
            // Piece 0: Legacy v3 timber post (MortarType.None)
            BridgePieceBinaryRecord v3Timber = BuildSampleTimberPiece(pieceId: 30001u);
            v3Timber.PaintColorId = 4;

            // Piece 1: Legacy v3 fresh unvibrated PortlandConcrete column (has no v4 mix/airVoid bytes on wire!)
            BridgePieceBinaryRecord v3FreshConcrete = BuildSampleConcretePiece(
                pieceId: 30002u,
                mix: ConcreteMixKind.None, // ignored by v3 writer
                airVoid01: 0f,
                cure01: 0.35f,
                fill01: 0.55f,
                puddleIdx: -1);
            v3FreshConcrete.TempFlags = (byte)TemporarySupportFlags.RequiresShoringBeforeLoad;

            // Piece 2: Legacy v3 cured & vibrated PortlandConcrete beam
            BridgePieceBinaryRecord v3CuredConcrete = BuildSampleConcretePiece(
                pieceId: 30003u,
                mix: ConcreteMixKind.None,
                airVoid01: 0f,
                cure01: 1.0f,
                fill01: 1.0f,
                puddleIdx: -1);
            v3CuredConcrete.TempFlags = (byte)(TemporarySupportFlags.IsVibratedConcrete | TemporarySupportFlags.IsCompactedOrCured);

            var legacyV3Snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.LegacyV3BinaryFormatVersion,
                NextPieceId = 30099u,
                NextBondId = 77u,
                NextIslandId = 3,
                Pieces = new[] { v3Timber, v3FreshConcrete, v3CuredConcrete },
                Bonds = new[] { BuildSampleBond(55u, 30001u, 30002u) }
            };

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                // Write strictly in legacy v3 format (NO per-piece v4 bytes and NO RV4S tail!)
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in legacyV3Snapshot, formatVersion: 3);
                // Immediately write the trailing Stage1TimberInteriorController sentinel!
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot rejected, out BinarySaveReadStatus status);

            // Clean Save v7 contract (A.0b): legacy v3 blobs are strictly rejected (NO v1..v6 migration).
            Assert.That(ok, Is.False);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));
            Assert.That(rejected.Pieces, Is.Null);
            string warn = Stage1RigidTimberBridge.FormatLegacyVersionWarning(3);
            Assert.That(warn, Does.Contain("v3"));
            Assert.That(warn, Does.Contain("sürüm 7"));

            // Same timber + concrete pieces round-trip cleanly under BinaryFormatVersion = 7 with exact sidecar boundary.
            var v7Snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 30099u,
                NextBondId = 77u,
                NextIslandId = 3,
                Pieces = new[]
                {
                    v3Timber,
                    BuildSampleConcretePiece(30002u, ConcreteMixKind.StructuralC25, ConcreteMixConstants.DefaultInitialAirVoid01, 0.35f, 0.55f, -1),
                    BuildSampleConcretePiece(30003u, ConcreteMixKind.StructuralC25, 0f, 1.0f, 1.0f, -1)
                },
                Bonds = new[] { BuildSampleBond(55u, 30001u, 30002u) },
                RevisionV4 = RevisionV4SavePayload.CreateDefault(),
                RevisionV5 = RevisionV5SavePayload.CreateDefault(),
                RevisionV6 = default,
                RevisionV7 = RevisionV7SavePayload.CreateDefault()
            };
            using var msV7 = new MemoryStream();
            using (var bwV7 = new BinaryWriter(msV7, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bwV7, in v7Snapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                bwV7.Write(TrailingSidecarSentinel);
            }
            msV7.Position = 0;
            using var brV7 = new BinaryReader(msV7, System.Text.Encoding.UTF8, leaveOpen: true);
            bool okV7 = Stage1RigidTimberBridge.TryReadBinarySnapshot(brV7, out BridgeBinarySaveSnapshot loadedV7, out BinarySaveReadStatus statusV7);
            Assert.That(okV7, Is.True);
            Assert.That(statusV7, Is.EqualTo(BinarySaveReadStatus.Success));
            Assert.That(loadedV7.FormatVersion, Is.EqualTo(Stage1RigidTimberBridge.BinaryFormatVersion));
            Assert.That(loadedV7.Pieces!.Length, Is.EqualTo(3));
            Assert.That(loadedV7.Pieces[0].PaintColorId, Is.EqualTo((byte)4));
            Assert.That(loadedV7.Pieces[1].ConcreteMix, Is.EqualTo(ConcreteMixKind.StructuralC25));
            Assert.That(loadedV7.Pieces[1].AirVoid01, Is.EqualTo(ConcreteMixConstants.DefaultInitialAirVoid01).Within(1e-6f));
            Assert.That(loadedV7.Pieces[2].AirVoid01, Is.EqualTo(0f));
            Assert.That(brV7.ReadUInt32(), Is.EqualTo(TrailingSidecarSentinel));
        }

        [Test]
        public void R7_05_CorruptedAndTruncatedHeadersAndPayloads_AreGuardedCleanly_ZeroExceptions()
        {
            // 1) Null reader guard
            Assert.That(
                Stage1RigidTimberBridge.TryReadBinarySnapshot(null, out _, out BinarySaveReadStatus nullStatus),
                Is.False);
            Assert.That(nullStatus, Is.EqualTo(BinarySaveReadStatus.NullReader));

            // 2) Truncated headers (0 B, 3 B, 8 B, 23 B < 24 B header)
            foreach (int len in new[] { 0, 3, 8, 16, 23 })
            {
                byte[] shortBuf = new byte[len];
                if (len >= 4)
                {
                    BitConverter.GetBytes(Stage1RigidTimberBridge.BinaryFormatMagic).CopyTo(shortBuf, 0);
                }
                using var shortMs = new MemoryStream(shortBuf, writable: false);
                using var shortBr = new BinaryReader(shortMs);
                bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(shortBr, out _, out BinarySaveReadStatus st);
                Assert.That(ok, Is.False, $"Truncated header length={len} must fail safely.");
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.TruncatedHeader));
            }

            // 3) Invalid magic word
            using (var badMagicMs = new MemoryStream())
            {
                using (var bw = new BinaryWriter(badMagicMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(0xDEADBEEFu);
                    bw.Write(4);
                    bw.Write(10000u);
                    bw.Write(1u);
                    bw.Write(1);
                    bw.Write(0);
                }
                badMagicMs.Position = 0;
                using var br = new BinaryReader(badMagicMs);
                Assert.That(Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out _, out BinarySaveReadStatus st), Is.False);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.InvalidMagic));
            }

            // 4) Unsupported version (0, -2, BinaryFormatVersion+1, 99)
            foreach (int badVer in new[] { 0, -2, Stage1RigidTimberBridge.BinaryFormatVersion + 1, 99 })
            {
                using var badVerMs = new MemoryStream();
                using (var bw = new BinaryWriter(badVerMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(Stage1RigidTimberBridge.BinaryFormatMagic);
                    bw.Write(badVer);
                    bw.Write(10000u);
                    bw.Write(1u);
                    bw.Write(1);
                    bw.Write(0);
                }
                badVerMs.Position = 0;
                using var br = new BinaryReader(badVerMs);
                Assert.That(Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out _, out BinarySaveReadStatus st), Is.False);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.UnsupportedVersion));
            }

            // 5) Bogus negative or oversized pieceCount
            foreach (int badCount in new[] { -1, Stage1RigidTimberBridge.MaxSerializedPiecesCap + 1 })
            {
                using var badCntMs = new MemoryStream();
                using (var bw = new BinaryWriter(badCntMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    bw.Write(Stage1RigidTimberBridge.BinaryFormatMagic);
                    bw.Write(Stage1RigidTimberBridge.BinaryFormatVersion);
                    bw.Write(10000u);
                    bw.Write(1u);
                    bw.Write(1);
                    bw.Write(badCount);
                }
                badCntMs.Position = 0;
                using var br = new BinaryReader(badCntMs);
                Assert.That(Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out _, out BinarySaveReadStatus st), Is.False);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.InvalidSectionCount));
            }

            // 6) Legacy v4 header is strictly rejected with LegacyVersionResetRequired (NO v1..v6 migration)
            using (var legacyV4Ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(legacyV4Ms, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteStreamHeader(bw, 4, 10000u, 1u, 1, activePieces: 0);
                    bw.Write(0); // 0 bonds
                    bw.Write(0x21444142u); // 'BAD!'
                    for (int pad = 0; pad < 40; pad++) bw.Write((byte)0);
                }
                legacyV4Ms.Position = 0;
                using var br = new BinaryReader(legacyV4Ms);
                Assert.That(Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out _, out BinarySaveReadStatus st), Is.False);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));
            }

            // 6b) Corrupted v7 tail magic ('BAD!')
            using (var badTailMs = new MemoryStream())
            {
                using (var bw = new BinaryWriter(badTailMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteStreamHeader(bw, Stage1RigidTimberBridge.BinaryFormatVersion, 10000u, 1u, 1, activePieces: 0);
                    bw.Write(0); // 0 bonds
                    bw.Write(0x21444142u); // 'BAD!' instead of 'RV4S'
                    for (int pad = 0; pad < 40; pad++) bw.Write((byte)0);
                }
                badTailMs.Position = 0;
                using var br = new BinaryReader(badTailMs);
                Assert.That(Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out _, out BinarySaveReadStatus st), Is.False);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.InvalidRevisionTailMagic));
            }

            // 7) Byte-by-byte mid-stream truncation sweep on a valid populated v7 blob (both seekable & non-seekable streams!)
            var validSnap = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 10010u,
                NextBondId = 5u,
                NextIslandId = 2,
                Pieces = new[] { BuildSampleConcretePiece(10001u, ConcreteMixKind.RomanPozzolana, 0.04f, 0.50f, 0.80f, -1) },
                Bonds = new[] { BuildSampleBond(1u, 10001u, 10002u) },
                RevisionV4 = new RevisionV4SavePayload
                {
                    WeatherAmbientTempC = 15.0f,
                    HasActiveSiteBomPlan = true,
                    SiteBomRequired = new SiteBomCounts { Bricks = 120 },
                    SiteBomAvailable = new SiteBomCounts { Bricks = 40 },
                    SitePiles = new[]
                    {
                        new SiteMaterialPileRecord
                        {
                            Id = 1u,
                            Kind = SiteMaterialPileKind.StoneBrickPallet,
                            MaterialId = MaterialIdCatalog.FiredClayBrick,
                            IsActive = true,
                            Position = new Vector3(1f, 64f, 2f),
                            CurrentCount = 40,
                            MaxCapacity = 64
                        }
                    }
                },
                RevisionV5 = RevisionV5SavePayload.CreateDefault(),
                RevisionV6 = default,
                RevisionV7 = RevisionV7SavePayload.CreateDefault()
            };

            byte[] fullBytes;
            using (var fullMs = new MemoryStream())
            {
                using (var bw = new BinaryWriter(fullMs, System.Text.Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in validSnap, Stage1RigidTimberBridge.BinaryFormatVersion);
                }
                fullBytes = fullMs.ToArray();
            }

            int[] cutOffsets = { 24, 48, 180, 310, 340, 480, fullBytes.Length - 20, fullBytes.Length - 1 };
            foreach (int cut in cutOffsets)
            {
                byte[] slice = new byte[cut];
                Array.Copy(fullBytes, slice, cut);

                // Seekable stream
                using (var seekMs = new MemoryStream(slice, writable: false))
                using (var seekBr = new BinaryReader(seekMs))
                {
                    bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(seekBr, out _, out BinarySaveReadStatus st);
                    Assert.That(ok, Is.False, $"Seekable truncated cut={cut}/{fullBytes.Length} must fail.");
                    Assert.That(st, Is.EqualTo(BinarySaveReadStatus.TruncatedPayload));
                }

                // Non-seekable stream wrapper (tests EndOfStreamException guard!)
                using (var nonSeek = new NonSeekableReadStream(slice))
                using (var nonSeekBr = new BinaryReader(nonSeek))
                {
                    bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(nonSeekBr, out _, out BinarySaveReadStatus st);
                    Assert.That(ok, Is.False, $"Non-seekable truncated cut={cut}/{fullBytes.Length} must fail.");
                    Assert.That(
                        st == BinarySaveReadStatus.TruncatedHeader || st == BinarySaveReadStatus.TruncatedPayload,
                        Is.True);
                }
            }
        }

        [Test]
        public void R7_06_SteadyStateIdlePayloadInspection_AllocatesZeroBytes()
        {
            long allocated = MeasureSteadyPayloadIdleAllocBytes(out int acc);
            Assert.That(acc, Is.EqualTo(1024));
            Assert.That(allocated, Is.EqualTo(0L), "Steady-state RevisionV4SavePayload value-type operations must allocate 0 B.");
        }

        [Test]
        public void R7_07_LegacyV2Blob_ReadsIntoV4Reader_WithV3AndV4GracefulDefaults_AndTrailingSentinelIntact()
        {
            BridgePieceBinaryRecord v2Timber = BuildSampleTimberPiece(pieceId: 40001u);
            var legacyV2Snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.LegacyV2BinaryFormatVersion,
                NextPieceId = 40010u,
                NextBondId = 12u,
                NextIslandId = 2,
                Pieces = new[] { v2Timber },
                Bonds = new[] { BuildSampleBond(9u, 40001u, 40002u) }
            };

            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in legacyV2Snapshot, formatVersion: 2);
                bw.Write(TrailingSidecarSentinel);
            }

            ms.Position = 0;
            using var br = new BinaryReader(ms, System.Text.Encoding.UTF8, leaveOpen: true);
            bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot rejected, out BinarySaveReadStatus status);

            // Clean Save v7 contract (A.0b): legacy v2 blobs are strictly rejected (NO v1..v6 migration).
            Assert.That(ok, Is.False);
            Assert.That(status, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));
            Assert.That(rejected.Pieces, Is.Null);
            string warn = Stage1RigidTimberBridge.FormatLegacyVersionWarning(2);
            Assert.That(warn, Does.Contain("v2"));
            Assert.That(warn, Does.Contain("sürüm 7"));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyPayloadIdleAllocBytes(out int accumulated)
        {
            for (int w = 0; w < 64; w++)
            {
                RevisionV4SavePayload wp = RevisionV4SavePayload.CreateDefault();
                _ = wp.HasAnySectionData;
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            int acc = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1024; i++)
            {
                RevisionV4SavePayload p = RevisionV4SavePayload.CreateDefault();
                if (!p.HasAnySectionData && p.WeatherAmbientTempC > 0f)
                {
                    acc++;
                }
            }
            long delta = GC.GetAllocatedBytesForCurrentThread() - before;
            accumulated = acc;
            return delta;
        }

        private static BridgePieceBinaryRecord BuildSampleTimberPiece(uint pieceId)
        {
            var cp = new PieceCarpentryProfile
            {
                GrooveSectorMask = 0x05,
                EndSaddleNotchMask = 0x03,
                ChinkedSeamMask = 0x0F
            };
            cp.AddOrUpdateMortise(1, -0.45f);
            cp.AddOrUpdateMortise(5, 0.45f);

            return new BridgePieceBinaryRecord
            {
                Piece = new RigidStructurePiece
                {
                    PieceId = pieceId,
                    SplitParentId = 0u,
                    IslandId = 1,
                    State = RigidTimberState.StaticAnchored,
                    Kind = RigidTimberPieceKind.Post,
                    Species = TimberWoodSpecies.Oak,
                    NotchFlags = TimberJoineryKind.SideMortisePegged,
                    Flags = 1,
                    LengthM = 3.0f,
                    DiameterM = 0.40f,
                    MassKg = 240f,
                    InvMass = 0f,
                    Position = new Vector3(4.0f, 65.5f, -2.0f),
                    Rotation = Quaternion.Identity,
                    LinearVelocity = Vector3.Zero,
                    AngularVelocity = Vector3.Zero,
                    InvInertiaLocal = Vector3.Zero,
                    HalfExtents = new Vector3(0.20f, 1.50f, 0.20f),
                    PlasticTiltRad = 0.002f,
                    VisualSagMeters = 0.001f,
                    Damage01 = 0.05f,
                    SleepTimerSec = 1.2f
                },
                Soil = new SoilEmbedProfile
                {
                    PieceId = pieceId,
                    EmbedDepthM = 0.75f,
                    CompactionFactor = 0.92f,
                    HasStoneCollar = 1,
                    LastDecision = SoilEmbedDecision.ElasticBalanced
                },
                Carpentry = cp,
                MaterialId = MaterialIdCatalog.OakWood,
                PlankStripCount = 1,
                StructuralRole = (byte)StructuralElementRole.TimberPost,
                MortarType = (byte)MortarType.None,
                CureRatio01 = 1.0f,
                MaturityDegSec = 0f,
                TempFlags = 0,
                FillRatio01 = 1.0f,
                PaintColorId = 0,
                ConcreteMix = ConcreteMixKind.None,
                AirVoid01 = 0f,
                LinkedSlurryPuddleIdx = -1
            };
        }

        private static BridgePieceBinaryRecord BuildSampleConcretePiece(
            uint pieceId,
            ConcreteMixKind mix,
            float airVoid01,
            float cure01,
            float fill01,
            short puddleIdx)
        {
            BridgePieceBinaryRecord rec = BuildSampleTimberPiece(pieceId);
            rec.Piece.Kind = RigidTimberPieceKind.ConcreteElement;
            rec.MaterialId = cure01 >= 0.99f
                ? MaterialIdCatalog.CuredReinforcedConcrete
                : MaterialIdCatalog.WetPortlandConcrete;
            rec.StructuralRole = (byte)StructuralElementRole.MonolithicColumnShaft;
            rec.MortarType = (byte)MortarType.PortlandConcrete;
            rec.CureRatio01 = cure01;
            rec.MaturityDegSec = cure01 * 4800f;
            rec.FillRatio01 = fill01;
            rec.PaintColorId = 2;
            rec.ConcreteMix = mix;
            rec.AirVoid01 = airVoid01;
            rec.LinkedSlurryPuddleIdx = puddleIdx;
            return rec;
        }

        private static CornerBond4Interface BuildSampleBond(uint bondId, uint pieceA, uint pieceB) =>
            new CornerBond4Interface
            {
                BondId = bondId,
                PieceA = pieceA,
                PieceB = pieceB,
                Joinery = TimberJoineryKind.SideMortisePegged,
                LoadRole = StructuralBondLoadRole.LateralStitchOnly,
                CornerBrokenMask = 0,
                IsActive = 1,
                ContactAreaM2 = 0.16f,
                ComplianceMPerN = 1e-7f,
                LastStressRatio01 = 0.28f,
                LocalA0 = new Vector3(-0.1f, 0f, -0.1f),
                LocalA1 = new Vector3(0.1f, 0f, -0.1f),
                LocalA2 = new Vector3(0.1f, 0f, 0.1f),
                LocalA3 = new Vector3(-0.1f, 0f, 0.1f),
                LocalB0 = new Vector3(-0.1f, 0f, -0.1f),
                LocalB1 = new Vector3(0.1f, 0f, -0.1f),
                LocalB2 = new Vector3(0.1f, 0f, 0.1f),
                LocalB3 = new Vector3(-0.1f, 0f, 0.1f),
                LambdaN0 = 120f,
                LambdaN1 = 118f,
                LambdaN2 = 122f,
                LambdaN3 = 119f,
                LambdaT0 = 14f,
                LambdaT1 = -12f,
                LambdaT2 = 15f,
                LambdaT3 = -11f
            };

        private sealed class NonSeekableReadStream : Stream
        {
            private readonly byte[] _data;
            private int _pos;

            public NonSeekableReadStream(byte[] data) => _data = data;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override void Flush() { }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int rem = _data.Length - _pos;
                if (rem <= 0) return 0;
                int toCopy = Math.Min(count, rem);
                Array.Copy(_data, _pos, buffer, offset, toCopy);
                _pos += toCopy;
                return toCopy;
            }

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
