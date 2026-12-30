#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Construction;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.Concrete;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.Tests.StandaloneCore
{
    /// <summary>
    /// 5N1K Adim A.0a, A.0b ve B.0 sozlesme dogrulama testleri:
    /// - ArchSpringing = 64 &amp; TotalStructuralRoleCount = 65
    /// - PieceStructuralMetaFlags izolasyonu (PieceEnvDamageFlags dokunulmadan)
    /// - MaxActivePiecesCap = 8192 + 256 guvenlik boslugu + iki fazli bolunme sozlesmesi
    /// - MaxStories = 24 + kademeli MaxUndoDepth (32 / 16 / 8) + BaseGroundY minOccupiedCornerY
    /// - Temiz Save v7 (0x52563753u, IEEE CRC32) round-trip + v1..v6 temiz red/sifirlama ve bozuk v7 reddi
    /// </summary>
    [TestFixture]
    public sealed class CoreV7AndMetaFlagsTests
    {
        private static BridgePieceBinaryRecord BuildSamplePiece(uint pieceId, byte envFlags, byte metaFlags)
        {
            return new BridgePieceBinaryRecord
            {
                Piece = new RigidStructurePiece
                {
                    PieceId = pieceId,
                    IslandId = 3,
                    State = RigidTimberState.StaticAnchored,
                    Kind = RigidTimberPieceKind.ConcreteElement,
                    Species = TimberWoodSpecies.Oak,
                    LengthM = 2.4f,
                    DiameterM = 0.3f,
                    MassKg = 420f,
                    InvMass = 0f,
                    Position = new Vector3(12.5f, 1.2f, -4.5f),
                    Rotation = Quaternion.Identity,
                    HalfExtents = new Vector3(1.2f, 0.25f, 0.25f)
                },
                Soil = new SoilEmbedProfile { PieceId = pieceId, EmbedDepthM = 0.6f, CompactionFactor = 1f },
                MaterialId = 1,
                PlankStripCount = 1,
                StructuralRole = (byte)StructuralElementRole.ArchSpringing,
                MortarType = (byte)MortarType.PortlandConcrete,
                CureRatio01 = 1f,
                FillRatio01 = 1f,
                ConcreteMix = ConcreteMixKind.StructuralC25,
                WoodSpeciesId = (byte)TimberWoodSpecies.Oak,
                RealWidthM = 2.4f,
                RealThicknessM = 0.5f,
                Moisture01 = 0.15f,
                EnvDamageFlags = envFlags,
                PlacedAtGameSec = 123.5f,
                StructuralMetaFlags = metaFlags
            };
        }

        [Test]
        public void B0_ArchSpringingRoleAndRegistryCount65_ResolveWithoutWrap()
        {
            Assert.That((byte)StructuralElementRole.ArchSpringing, Is.EqualTo(64));
            Assert.That(StructureRoleGlbRegistry.TotalStructuralRoleCount, Is.EqualTo(65));

            StructureGlbAssetId springingGlb = StructureRoleGlbRegistry.ResolveGlbAssetId(
                StructuralElementRole.ArchSpringing,
                ArchitecturalSchool.MonumentalArchDome);
            Assert.That(springingGlb, Is.EqualTo(StructureGlbAssetId.AshlarQuoinCorner));
            Assert.That((int)springingGlb, Is.InRange(0, StructureRoleGlbRegistry.TotalGlbAssetCount - 1));
        }

        [Test]
        public void A0a_PieceStructuralMetaFlags_AreIsolatedFromEnvDamageFlags()
        {
            // PieceEnvDamageFlags 0..6 bitlerine dokunulmamali.
            Assert.That((byte)PieceEnvDamageFlags.FrostCracked, Is.EqualTo(1 << 0));
            Assert.That((byte)PieceEnvDamageFlags.FireScorched, Is.EqualTo(1 << 1));
            Assert.That((byte)PieceEnvDamageFlags.PlacementXpGranted, Is.EqualTo(1 << 2));
            Assert.That((byte)PieceEnvDamageFlags.IsReclaimed, Is.EqualTo(1 << 3));
            Assert.That((byte)PieceEnvDamageFlags.IsCreativePlaced, Is.EqualTo(1 << 4));
            Assert.That((byte)PieceEnvDamageFlags.WasRainWashedBelow015, Is.EqualTo(1 << 5));
            Assert.That((byte)PieceEnvDamageFlags.LegacySaveMigrated, Is.EqualTo(1 << 6));

            // Yeni meta bayrak bit yerlesimi: bit0..bit2, bit3 bos (Reserved3), bits4..6 FoundationTier, bit7 bos.
            byte meta = (byte)(PieceStructuralMetaFlags.IsDesignedCantilever |
                               PieceStructuralMetaFlags.IsMacroWallPanel |
                               PieceStructuralMetaFlags.OneWayUnbaked);
            meta = PieceStructuralMetaFlagsUtil.SetFoundationTier(meta, 4);

            Assert.That(PieceStructuralMetaFlagsUtil.HasFlag(meta, PieceStructuralMetaFlags.IsDesignedCantilever), Is.True);
            Assert.That(PieceStructuralMetaFlagsUtil.HasFlag(meta, PieceStructuralMetaFlags.IsMacroWallPanel), Is.True);
            Assert.That(PieceStructuralMetaFlagsUtil.HasFlag(meta, PieceStructuralMetaFlags.OneWayUnbaked), Is.True);
            Assert.That(PieceStructuralMetaFlagsUtil.HasFlag(meta, PieceStructuralMetaFlags.Reserved3), Is.False);
            Assert.That(PieceStructuralMetaFlagsUtil.GetFoundationTier(meta), Is.EqualTo(4));

            // Tier ust siniri 4'e kenetlenmeli ve alt bitleri bozmamali.
            byte clamped = PieceStructuralMetaFlagsUtil.SetFoundationTier(meta, 9);
            Assert.That(PieceStructuralMetaFlagsUtil.GetFoundationTier(clamped), Is.EqualTo(4));
            Assert.That(PieceStructuralMetaFlagsUtil.HasFlag(clamped, PieceStructuralMetaFlags.IsDesignedCantilever), Is.True);
        }

        [Test]
        public void A0a_MaxActivePiecesCap8192_AndTwoPhaseSplitSafetyGate()
        {
            Assert.That(Stage1RigidTimberBridge.MaxActivePiecesCap, Is.EqualTo(8192));
            Assert.That(Stage1RigidTimberBridge.ReserveHeadroomPieces, Is.EqualTo(256));
            Assert.That(Stage1RigidTimberBridge.MaxSplitSafeActivePieces, Is.EqualTo(7936));
            Assert.That(Stage1RigidTimberBridge.MinFreePieceSlotsPoolCapacity, Is.GreaterThanOrEqualTo(512));
            Assert.That(Stage1RigidTimberBridge.TwoPhaseWallSplitRadiusM, Is.EqualTo(4.5f).Within(1e-5f));
            Assert.That(Stage1RigidTimberBridge.TwoPhaseWallSplitMaxMergedRubblePiles, Is.EqualTo(12));
            Assert.That(Stage1RigidTimberBridge.TwoPhaseWallSplitMinSubpieces, Is.EqualTo(4));
            Assert.That(Stage1RigidTimberBridge.TwoPhaseWallSplitMaxSubpieces, Is.EqualTo(8));

            Assert.That(Stage1RigidTimberBridge.CanSplitMacroWallPanelSafely(7935, out string okWarn), Is.True);
            Assert.That(okWarn, Is.Empty);

            Assert.That(Stage1RigidTimberBridge.CanSplitMacroWallPanelSafely(7936, out string fullWarn), Is.False);
            Assert.That(fullWarn, Does.Contain("8192"));
            Assert.That(fullWarn, Does.Contain("moloz"));

            // 3 kademeli bag aktarim secimi: (1) dot>=0.5, (2) <=1.5m en yakin, (3) -1.
            Span<Vector3> childPos = stackalloc Vector3[2];
            Span<Vector3> childNorm = stackalloc Vector3[2];
            childPos[0] = new Vector3(0.4f, 0f, 0f);
            childNorm[0] = Vector3.UnitZ; // dot == 0
            childPos[1] = new Vector3(0.9f, 0f, 0f);
            childNorm[1] = Vector3.UnitX; // dot == 1
            Assert.That(Stage1RigidTimberBridge.SelectBondTransferChildIndex(childPos, childNorm, Vector3.Zero, Vector3.UnitX), Is.EqualTo(1));

            childNorm[1] = -Vector3.UnitX; // aligned yok -> <=1.5m en yakin (0)
            Assert.That(Stage1RigidTimberBridge.SelectBondTransferChildIndex(childPos, childNorm, Vector3.Zero, Vector3.UnitX), Is.EqualTo(0));

            childPos[0] = new Vector3(2.0f, 0f, 0f);
            childPos[1] = new Vector3(3.0f, 0f, 0f);
            Assert.That(Stage1RigidTimberBridge.SelectBondTransferChildIndex(childPos, childNorm, Vector3.Zero, Vector3.UnitX), Is.EqualTo(-1));
        }

        [Test]
        public void A0a_ModularBuildingPlanGraph_MaxStories24_TieredUndo_AndMinBaseGroundY()
        {
            Assert.That(ModularBuildingPlanGraph.MaxStories, Is.EqualTo(24));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(1), Is.EqualTo(32));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(4), Is.EqualTo(32));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(5), Is.EqualTo(16));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(8), Is.EqualTo(16));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(9), Is.EqualTo(8));
            Assert.That(ModularBuildingPlanGraph.GetMaxUndoDepthForStories(24), Is.EqualTo(8));

            var graph = new ModularBuildingPlanGraph();
            var slope = new LinearSlopeProbe(minY: 10.0f, slopeX: 0.25f);
            graph.SetOriginAndYaw(Vector2.Zero, 0f);
            bool added = graph.TryAddRoomRect(0, new CellCoord(0, 0), new CellCoord(3, 3), in slope);
            Assert.That(added, Is.True);
            Assert.That(graph.BaseGroundY, Is.EqualTo(10.0f).Within(0.05f));
            Assert.That(graph.Validation.MarkHighSideRetainingWall, Is.False);
            Assert.That(graph.Validation.SlopeDiffM, Is.EqualTo(1.6f).Within(0.05f));

            // 2.95m < slopeDiff <= 4.0m -> istinat/teras bayragi acilir.
            var midSlope = new LinearSlopeProbe(minY: 10.0f, slopeX: 0.50f);
            graph.RebuildTopologyAndPostsSinglePass(in midSlope);
            Assert.That(graph.Validation.MarkHighSideRetainingWall, Is.True);
            Assert.That(graph.Validation.SlopeDiffM, Is.EqualTo(3.2f).Within(0.05f));
            Assert.That(graph.Validation.IsValidForConfirm, Is.True);

            // slopeDiff > 4.0m -> SteepCliff engeli.
            var cliffSlope = new LinearSlopeProbe(minY: 10.0f, slopeX: 0.80f);
            graph.RebuildTopologyAndPostsSinglePass(in cliffSlope);
            Assert.That(graph.Validation.IsValidForConfirm, Is.False);
            Assert.That(graph.Validation.PrimaryIssueCode, Is.EqualTo(2));
        }

        [Test]
        public void A0b_SaveV7_RoundTripAndStrictLegacyRejectionWithTurkishWarning()
        {
            Assert.That(Stage1RigidTimberBridge.BinaryFormatVersion, Is.EqualTo(7));
            Assert.That(Stage1RigidTimberBridge.RevisionV7TailMagic, Is.EqualTo(0x52563753u));

            byte envFlags = (byte)(PieceEnvDamageFlags.FrostCracked | PieceEnvDamageFlags.PlacementXpGranted);
            byte metaFlags = PieceStructuralMetaFlagsUtil.SetFoundationTier(
                (byte)(PieceStructuralMetaFlags.IsDesignedCantilever | PieceStructuralMetaFlags.IsMacroWallPanel),
                3);

            var snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 70010u,
                NextBondId = 55u,
                NextIslandId = 9,
                Pieces = new[] { BuildSamplePiece(70001u, envFlags, metaFlags) },
                Bonds = Array.Empty<CornerBond4Interface>(),
                RevisionV4 = RevisionV4SavePayload.CreateDefault(),
                RevisionV5 = RevisionV5SavePayload.CreateDefault(),
                RevisionV6 = new RevisionV6SavePayload { BridgeElapsedTimeSec = 42.25f, Flags = 0x11u },
                RevisionV7 = new RevisionV7SavePayload
                {
                    StructuralMetaFlags = new[] { metaFlags },
                    Plans = new[]
                    {
                        new PlanV7Record
                        {
                            PlanId = 101u,
                            StructuralSystemKind = 2,
                            FoundationTier = 4,
                            BasementStoryCount = 4,
                            OutriggerInterval = 4,
                            PitMismatchPolicy = 0,
                            BaseGroundY = 12.0f,
                            PitDepthM = 12.45f,
                            RequiredM3 = 8640f,
                            ExcavatedM3 = 4320f,
                            BoredPilesDone = 10,
                            BoredPilesReq = 16,
                            RockSocketsDone = 4,
                            RockSocketsReq = 8,
                            PaidSurvivalRebarByStory = new[] { 12, 10, 8 },
                            SpoilPiles = new[]
                            {
                                new SpoilPileRecord { X = 25f, Y = 12f, Z = 10f, VolumeM3 = 5400f, MaterialId = 10 }
                            }
                        }
                    },
                    HighRiseStations = new[]
                    {
                        new HighRiseStationV7Record
                        {
                            StationId = 201u,
                            Kind = 0,
                            Flags = 1,
                            X = -15f,
                            Y = 12f,
                            Z = 5f,
                            Yaw = 90f,
                            HeightM = 48f,
                            LinkedIslandId = 9u,
                            TieInStories = new[] { 4, 8, 12 }
                        }
                    }
                }
            };

            const uint Sentinel = 0xC0DEF00Du;
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                    bw.Write(Sentinel);
                }

                ms.Position = 0;
                using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
                bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus st);
                Assert.That(ok, Is.True);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.Success));
                Assert.That(loaded.FormatVersion, Is.EqualTo(7));
                Assert.That(loaded.Pieces![0].StructuralRole, Is.EqualTo((byte)StructuralElementRole.ArchSpringing));
                Assert.That(loaded.Pieces[0].EnvDamageFlags, Is.EqualTo(envFlags));
                Assert.That(loaded.Pieces[0].StructuralMetaFlags, Is.EqualTo(metaFlags));
                Assert.That(loaded.RevisionV7.StructuralMetaFlags![0], Is.EqualTo(metaFlags));
                Assert.That(loaded.RevisionV7.Plans!.Length, Is.EqualTo(1));
                Assert.That(loaded.RevisionV7.Plans[0].PitDepthM, Is.EqualTo(12.45f).Within(1e-4f));
                Assert.That(loaded.RevisionV7.Plans[0].PaidSurvivalRebarByStory, Is.EqualTo(new[] { 12, 10, 8 }));
                Assert.That(loaded.RevisionV7.Plans[0].SpoilPiles![0].VolumeM3, Is.EqualTo(5400f).Within(1e-3f));
                Assert.That(loaded.RevisionV7.HighRiseStations![0].TieInStories, Is.EqualTo(new[] { 4, 8, 12 }));
                Assert.That(br.ReadUInt32(), Is.EqualTo(Sentinel));
            }

            // Eski v1..v6 kayitlarin tamami migrasyonsuz reddedilmeli ve Turkce uyari uretilmeli.
            for (int legacyVer = 1; legacyVer <= 6; legacyVer++)
            {
                using var msOld = new MemoryStream();
                using (var bw = new BinaryWriter(msOld, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, legacyVer);
                }
                msOld.Position = 0;
                using var brOld = new BinaryReader(msOld, Encoding.UTF8);
                bool okOld = Stage1RigidTimberBridge.TryReadBinarySnapshot(brOld, out _, out BinarySaveReadStatus stOld);
                Assert.That(okOld, Is.False, $"v{legacyVer} reddedilmeliydi");
                Assert.That(stOld, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));

                string warn = Stage1RigidTimberBridge.FormatLegacyVersionWarning(legacyVer);
                Assert.That(warn, Does.Contain($"v{legacyVer}"));
                Assert.That(warn, Does.Contain("temiz sürüm 7"));
            }

            // Bozuk CRC32 kuyruk reddedilmeli.
            using (var msBad = new MemoryStream())
            {
                using (var bw = new BinaryWriter(msBad, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                }
                byte[] bytes = msBad.ToArray();
                bytes[^1] ^= 0x55;
                using var msCorrupt = new MemoryStream(bytes);
                using var brCorrupt = new BinaryReader(msCorrupt, Encoding.UTF8);
                bool okBad = Stage1RigidTimberBridge.TryReadBinarySnapshot(brCorrupt, out _, out BinarySaveReadStatus stBad);
                Assert.That(okBad, Is.False);
                Assert.That(stBad, Is.EqualTo(BinarySaveReadStatus.ChecksumMismatch));
            }
        }

        private readonly struct LinearSlopeProbe : ITerrainProbeSource
        {
            private readonly float _minY;
            private readonly float _slopeX;

            public LinearSlopeProbe(float minY, float slopeX)
            {
                _minY = minY;
                _slopeX = slopeX;
            }

            public TerrainProbeResult Sample(Vector2 worldXZ) => new TerrainProbeResult
            {
                GroundY = _minY + MathF.Max(0f, worldXZ.X) * _slopeX,
                IsWater = false,
                IsSteepCliff = false,
                IsBlockedObstacle = false
            };
        }
    }
}
