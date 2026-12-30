#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Text;
using NUnit.Framework;
using Stratocraft.Character;
using Stratocraft.Core.Persistence;
using Stratocraft.Core.Structures;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class Wave3AtomicSaveAndVoxelMetadataTests
    {
        private const uint TrailingSentinel = 0x53415636u; // 'SAV6'
        private string _tempDir = string.Empty;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "StratocraftAtomicTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
            }
            catch
            {
                // Gecici test klasoru temizligi hatasi testi bozmaz.
            }
        }

        [Test]
        public void Crc32_MatchesStandardIeee8023Vector()
        {
            byte[] vector = Encoding.ASCII.GetBytes("123456789");
            Assert.That(Crc32.Compute(vector), Is.EqualTo(0xCBF43926u));

            using var ms = new MemoryStream(vector);
            Assert.That(Crc32.ComputeStream(ms, vector.Length), Is.EqualTo(0xCBF43926u));
        }

        [Test]
        public void AtomicSave_WritesTmp_VerifiesCrc32_CreatesBak_AndReplacesAtomically()
        {
            string target = Path.Combine(_tempDir, "timber_state.bin");
            string tmp = AtomicSaveFileHelper.GetTempPath(target);
            string bak = AtomicSaveFileHelper.GetBackupPath(target);

            byte[] v1 = Encoding.UTF8.GetBytes("payload-version-one-1234567890");
            byte[] v2 = Encoding.UTF8.GetBytes("payload-version-two-abcdef-longer-data");

            AtomicSaveWriteStatus w1 = AtomicSaveFileHelper.WriteAllBytesAtomic(target, v1, out string err1, versionTag: 5u);
            Assert.That(w1, Is.EqualTo(AtomicSaveWriteStatus.Success), err1);
            Assert.That(File.Exists(target), Is.True);
            Assert.That(File.Exists(tmp), Is.False, ".tmp commit sonrasi kalmamali.");
            Assert.That(File.Exists(bak), Is.False, "Ilk yazimda onceki dosya olmadigi icin .bak olmamali.");

            AtomicSaveWriteStatus w2 = AtomicSaveFileHelper.WriteAllBytesAtomic(target, v2, out string err2, versionTag: 6u);
            Assert.That(w2, Is.EqualTo(AtomicSaveWriteStatus.Success), err2);
            Assert.That(File.Exists(tmp), Is.False);
            Assert.That(File.Exists(bak), Is.True, "Ikinci yazimda onceki saglam kayit .bak olarak saklanmali.");

            bool readMain = AtomicSaveFileHelper.TryReadVerified(target, out byte[] loadedMain, out uint verMain, out AtomicSaveReadStatus stMain);
            Assert.That(readMain, Is.True);
            Assert.That(stMain, Is.EqualTo(AtomicSaveReadStatus.Success));
            Assert.That(verMain, Is.EqualTo(6u));
            Assert.That(loadedMain, Is.EqualTo(v2));

            bool readBak = AtomicSaveFileHelper.TryReadVerified(bak, out byte[] loadedBak, out uint verBak, out AtomicSaveReadStatus stBak, allowBackupFallback: false);
            Assert.That(readBak, Is.True);
            Assert.That(stBak, Is.EqualTo(AtomicSaveReadStatus.Success));
            Assert.That(verBak, Is.EqualTo(5u));
            Assert.That(loadedBak, Is.EqualTo(v1));
        }

        [Test]
        public void AtomicSave_WriteStreamAtomic_AndEmptyPayload_RoundTripCleanly()
        {
            string streamPath = Path.Combine(_tempDir, "stream_save.bin");
            AtomicSaveWriteStatus ws = AtomicSaveFileHelper.WriteStreamAtomic(
                streamPath,
                bw =>
                {
                    bw.Write(0x53435442u);
                    bw.Write(6);
                    bw.Write(12345.5f);
                    bw.Write("ok");
                },
                out string err,
                versionTag: 6u);
            Assert.That(ws, Is.EqualTo(AtomicSaveWriteStatus.Success), err);
            Assert.That(AtomicSaveFileHelper.VerifyFileOnDisk(streamPath, out uint len, out uint ver, out AtomicSaveReadStatus vSt), Is.True);
            Assert.That(vSt, Is.EqualTo(AtomicSaveReadStatus.Success));
            Assert.That(ver, Is.EqualTo(6u));
            Assert.That(len, Is.GreaterThan(12u));

            Assert.That(AtomicSaveFileHelper.TryReadVerified(streamPath, out byte[] payload, out _, out _), Is.True);
            using var ms = new MemoryStream(payload);
            using var br = new BinaryReader(ms, Encoding.UTF8);
            Assert.That(br.ReadUInt32(), Is.EqualTo(0x53435442u));
            Assert.That(br.ReadInt32(), Is.EqualTo(6));
            Assert.That(br.ReadSingle(), Is.EqualTo(12345.5f));
            Assert.That(br.ReadString(), Is.EqualTo("ok"));

            string emptyPath = Path.Combine(_tempDir, "empty_save.bin");
            Assert.That(AtomicSaveFileHelper.WriteAllBytesAtomic(emptyPath, ReadOnlySpan<byte>.Empty, out _, versionTag: 1u), Is.EqualTo(AtomicSaveWriteStatus.Success));
            Assert.That(AtomicSaveFileHelper.TryReadVerified(emptyPath, out byte[] emptyLoaded, out _, out AtomicSaveReadStatus emptySt), Is.True);
            Assert.That(emptySt, Is.EqualTo(AtomicSaveReadStatus.Success));
            Assert.That(emptyLoaded.Length, Is.EqualTo(0));
        }

        [Test]
        public void AtomicSave_CorruptOrTruncatedPrimary_RecoversFromBackup_WithoutDeletingFiles()
        {
            string target = Path.Combine(_tempDir, "corrupt_recover.bin");
            string bak = AtomicSaveFileHelper.GetBackupPath(target);
            byte[] goodV1 = Encoding.UTF8.GetBytes("last-known-good-world-state-v1");
            byte[] goodV2 = Encoding.UTF8.GetBytes("newer-world-state-v2-to-be-corrupted");

            Assert.That(AtomicSaveFileHelper.WriteAllBytesAtomic(target, goodV1, out _, versionTag: 5u), Is.EqualTo(AtomicSaveWriteStatus.Success));
            Assert.That(AtomicSaveFileHelper.WriteAllBytesAtomic(target, goodV2, out _, versionTag: 6u), Is.EqualTo(AtomicSaveWriteStatus.Success));

            // 1) Tek bit bozulma -> .bak kurtarma + dosyalar silinmez
            byte[] corrupted = File.ReadAllBytes(target);
            corrupted[3] ^= 0x40;
            File.WriteAllBytes(target, corrupted);

            Assert.That(AtomicSaveFileHelper.TryReadVerified(target, out byte[] recovered1, out uint ver1, out AtomicSaveReadStatus st1), Is.True);
            Assert.That(st1, Is.EqualTo(AtomicSaveReadStatus.RecoveredFromBackup));
            Assert.That(ver1, Is.EqualTo(5u));
            Assert.That(recovered1, Is.EqualTo(goodV1));
            Assert.That(File.Exists(target), Is.True);
            Assert.That(File.Exists(bak), Is.True);

            // 2) Kesik dosya -> .bak kurtarma
            byte[] truncated = new byte[10];
            Array.Copy(corrupted, truncated, 10);
            File.WriteAllBytes(target, truncated);

            Assert.That(AtomicSaveFileHelper.TryReadVerified(target, out byte[] recovered2, out _, out AtomicSaveReadStatus st2), Is.True);
            Assert.That(st2, Is.EqualTo(AtomicSaveReadStatus.RecoveredFromBackup));
            Assert.That(recovered2, Is.EqualTo(goodV1));

            // 3) .bak devre disi birakilirsa Checksum/Truncated hata kodu donmeli ve dosya korunmali
            Assert.That(AtomicSaveFileHelper.TryReadVerified(target, out _, out _, out AtomicSaveReadStatus stNoBak, allowBackupFallback: false), Is.False);
            Assert.That(stNoBak, Is.EqualTo(AtomicSaveReadStatus.TruncatedEnvelope));
            Assert.That(File.Exists(target), Is.True);
        }

        [Test]
        public void AtomicSave_CorruptWithoutBackup_ReturnsFailure_AndKeepsFile()
        {
            string target = Path.Combine(_tempDir, "single_corrupt.bin");
            byte[] data = Encoding.UTF8.GetBytes("single-save-bytes");
            Assert.That(AtomicSaveFileHelper.WriteAllBytesAtomic(target, data, out _, versionTag: 6u, createBackup: false), Is.EqualTo(AtomicSaveWriteStatus.Success));

            byte[] raw = File.ReadAllBytes(target);
            raw[0] ^= 0xFF;
            File.WriteAllBytes(target, raw);

            Assert.That(AtomicSaveFileHelper.TryReadVerified(target, out byte[] loaded, out _, out AtomicSaveReadStatus status), Is.False);
            Assert.That(status, Is.EqualTo(AtomicSaveReadStatus.ChecksumMismatch));
            Assert.That(loaded.Length, Is.EqualTo(0));
            Assert.That(File.Exists(target), Is.True);
        }

        [Test]
        public void AtomicSave_LegacyUnwrappedRead_WorksExplicitly()
        {
            string target = Path.Combine(_tempDir, "legacy_raw.bin");
            byte[] rawLegacy = Encoding.UTF8.GetBytes("legacy-save-without-crc-trailer-12345");
            File.WriteAllBytes(target, rawLegacy);

            Assert.That(AtomicSaveFileHelper.TryReadVerified(target, out _, out _, out AtomicSaveReadStatus strictSt), Is.False);
            Assert.That(strictSt, Is.EqualTo(AtomicSaveReadStatus.InvalidTrailerMagic));

            bool ok = AtomicSaveFileHelper.TryReadVerifiedWithLegacyFallback(
                target,
                out byte[] loaded,
                out _,
                out AtomicSaveReadStatus st,
                out bool isLegacy,
                allowBackupFallback: false,
                allowLegacyUnwrapped: true);
            Assert.That(ok, Is.True);
            Assert.That(isLegacy, Is.True);
            Assert.That(st, Is.EqualTo(AtomicSaveReadStatus.Success));
            Assert.That(loaded, Is.EqualTo(rawLegacy));
        }

        [Test]
        public void SaveLoadV6_RoundTripsEnvDamagePlacedAtAndElapsedTime_AndReadsLegacyV5()
        {
            byte expectedEnvFlags = (byte)(PieceEnvDamageFlags.FrostCracked | PieceEnvDamageFlags.FireScorched | PieceEnvDamageFlags.PlacementXpGranted);
            const float expectedPlacedAt = 412.75f;
            const float expectedElapsed = 987.25f;

            var piece = BuildSamplePiece(pieceId: 50001u, expectedEnvFlags, expectedPlacedAt);
            var snapshot = new BridgeBinarySaveSnapshot
            {
                FormatVersion = Stage1RigidTimberBridge.BinaryFormatVersion,
                NextPieceId = 50010u,
                NextBondId = 90u,
                NextIslandId = 4,
                Pieces = new[] { piece },
                Bonds = Array.Empty<CornerBond4Interface>(),
                RevisionV4 = RevisionV4SavePayload.CreateDefault(),
                RevisionV5 = RevisionV5SavePayload.CreateDefault(),
                RevisionV6 = new RevisionV6SavePayload
                {
                    BridgeElapsedTimeSec = expectedElapsed,
                    Flags = 0x5Au
                }
            };

            // 1) V6 round-trip
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                    bw.Write(TrailingSentinel);
                }

                ms.Position = 0;
                using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
                bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot loaded, out BinarySaveReadStatus st);
                Assert.That(ok, Is.True);
                Assert.That(st, Is.EqualTo(BinarySaveReadStatus.Success));
                Assert.That(loaded.FormatVersion, Is.EqualTo(Stage1RigidTimberBridge.BinaryFormatVersion));
                Assert.That(loaded.Pieces![0].EnvDamageFlags, Is.EqualTo(expectedEnvFlags));
                Assert.That(loaded.Pieces[0].PlacedAtGameSec, Is.EqualTo(expectedPlacedAt).Within(1e-5f));
                Assert.That(loaded.RevisionV6.BridgeElapsedTimeSec, Is.EqualTo(expectedElapsed).Within(1e-5f));
                Assert.That(loaded.RevisionV6.Flags, Is.EqualTo(0x5Au));
                Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSentinel));
            }

            // 2) Clean Save v7 contract (A.0b): legacy v5 stream MUST be rejected with LegacyVersionResetRequired
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, Stage1RigidTimberBridge.LegacyV5BinaryFormatVersion);
                    bw.Write(TrailingSentinel);
                }

                ms.Position = 0;
                using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
                bool ok = Stage1RigidTimberBridge.TryReadBinarySnapshot(br, out BridgeBinarySaveSnapshot rejectedV5, out BinarySaveReadStatus stV5);
                Assert.That(ok, Is.False);
                Assert.That(stV5, Is.EqualTo(BinarySaveReadStatus.LegacyVersionResetRequired));
                Assert.That(rejectedV5.Pieces, Is.Null);
                string warn = Stage1RigidTimberBridge.FormatLegacyVersionWarning(5);
                Assert.That(warn, Does.Contain("v5"));
                Assert.That(warn, Does.Contain("sürüm 7"));
            }

            // 3) Bozuk V7 kuyruk imzasi (RV7S magic) ve bozuk govde CRC32 reddedilmeli
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    Stage1RigidTimberBridge.WriteBinarySnapshot(bw, in snapshot, Stage1RigidTimberBridge.BinaryFormatVersion);
                }
                byte[] validBytes = ms.ToArray();
                // 1 parcali bos Plan/Station RV7S bolumu: 12B zarf basligi + 13B govde (metaCount=4B + 1B + planCount=4B + stCount=4B)
                byte[] badMagic = (byte[])validBytes.Clone();
                badMagic[badMagic.Length - 25] ^= 0xFF;
                using (var msBad = new MemoryStream(badMagic))
                using (var brBad = new BinaryReader(msBad, Encoding.UTF8))
                {
                    bool okBad = Stage1RigidTimberBridge.TryReadBinarySnapshot(brBad, out _, out BinarySaveReadStatus stBad);
                    Assert.That(okBad, Is.False);
                    Assert.That(stBad, Is.EqualTo(BinarySaveReadStatus.InvalidRevisionTailMagic));
                }

                byte[] badCrc = (byte[])validBytes.Clone();
                badCrc[badCrc.Length - 1] ^= 0xFF;
                using (var msCrc = new MemoryStream(badCrc))
                using (var brCrc = new BinaryReader(msCrc, Encoding.UTF8))
                {
                    bool okCrc = Stage1RigidTimberBridge.TryReadBinarySnapshot(brCrc, out _, out BinarySaveReadStatus stCrc);
                    Assert.That(okCrc, Is.False);
                    Assert.That(stCrc, Is.EqualTo(BinarySaveReadStatus.ChecksumMismatch));
                }
            }
        }

        [Test]
        public void WatchdogSuspendAfterLoad_HoldsExactlyConfiguredFrames()
        {
            int frames = Stage1RigidTimberBridge.DefaultPostLoadWatchdogSuspendFrames;
            Assert.That(frames, Is.EqualTo(3));
            Assert.That(Stage1RigidTimberBridge.ShouldSuspendWatchdogForLoad(ref frames), Is.True);
            Assert.That(Stage1RigidTimberBridge.ShouldSuspendWatchdogForLoad(ref frames), Is.True);
            Assert.That(Stage1RigidTimberBridge.ShouldSuspendWatchdogForLoad(ref frames), Is.True);
            Assert.That(Stage1RigidTimberBridge.ShouldSuspendWatchdogForLoad(ref frames), Is.False);
            Assert.That(frames, Is.EqualTo(0));
            Assert.That(Stage1RigidTimberBridge.ShouldSuspendWatchdogForLoad(ref frames), Is.False);
        }

        [Test]
        public void CreativeCreatedVoxelMask_IsSparse_ZeroBytesInSurvival_AndRoundTrips()
        {
            var mask = new CreativeCreatedVoxelMask();
            Assert.That(mask.AllocatedChunkCount, Is.EqualTo(0));
            Assert.That(mask.EstimatedAllocatedBytes, Is.EqualTo(0L));

            // Negatif dunya koordinatlari dahil set/test/consume
            mask.SetCreativeCreated(-1, 64, -17, true);
            mask.SetCreativeCreated(0, 0, 0, true);
            mask.SetCreativeCreated(33, 255, 15, true);

            Assert.That(mask.AllocatedChunkCount, Is.EqualTo(3));
            Assert.That(mask.IsCreativeCreated(-1, 64, -17), Is.True);
            Assert.That(mask.IsCreativeCreated(-2, 64, -17), Is.False);
            Assert.That(mask.IsCreativeCreated(0, 0, 0), Is.True);
            Assert.That(mask.IsCreativeCreated(33, 255, 15), Is.True);
            Assert.That(mask.CountMarkedVoxelsInChunk(-1, -2), Is.EqualTo(1));

            // Binary round-trip
            byte[] serialized;
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
                {
                    mask.WriteTo(bw);
                    bw.Write(TrailingSentinel);
                }
                serialized = ms.ToArray();
            }

            var loaded = new CreativeCreatedVoxelMask();
            using (var ms = new MemoryStream(serialized))
            using (var br = new BinaryReader(ms, Encoding.UTF8))
            {
                Assert.That(loaded.TryReadFrom(br, out string err), Is.True, err);
                Assert.That(br.ReadUInt32(), Is.EqualTo(TrailingSentinel));
            }
            Assert.That(loaded.AllocatedChunkCount, Is.EqualTo(3));
            Assert.That(loaded.IsCreativeCreated(-1, 64, -17), Is.True);
            Assert.That(loaded.IsCreativeCreated(33, 255, 15), Is.True);

            // Consume bitleri temizlemeli ve bos chunk dizisini otomatik olarak dusurmeli
            Assert.That(loaded.ConsumeIfCreativeCreated(-1, 64, -17), Is.True);
            Assert.That(loaded.ConsumeIfCreativeCreated(-1, 64, -17), Is.False);
            Assert.That(loaded.AllocatedChunkCount, Is.EqualTo(2));

            Assert.That(loaded.ConsumeIfCreativeCreated(0, 0, 0), Is.True);
            loaded.SetCreativeCreated(33, 255, 15, false);
            Assert.That(loaded.AllocatedChunkCount, Is.EqualTo(0));
            Assert.That(loaded.EstimatedAllocatedBytes, Is.EqualTo(0L));

            // Bozuk / kesik akis reddedilmeli
            using var badMs = new MemoryStream(new byte[] { 1, 2, 3, 4 });
            using var badBr = new BinaryReader(badMs);
            Assert.That(loaded.TryReadFrom(badBr, out _), Is.False);
        }

        [Test]
        public void WetClayResidueAndMasonryRecentXpCellRing_RoundTripAndPreventExploit()
        {
            var wet = new WetClayResidueAccumulator();
            Assert.That(wet.AddMeltedWetBricks(1), Is.EqualTo(0));
            Assert.That(wet.Residue, Is.EqualTo(1));
            Assert.That(wet.AddMeltedWetBricks(1), Is.EqualTo(1));
            Assert.That(wet.Residue, Is.EqualTo(0));
            Assert.That(wet.AddMeltedWetBricks(3), Is.EqualTo(1));
            Assert.That(wet.Residue, Is.EqualTo(1));

            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true)) wet.WriteTo(bw);
                ms.Position = 0;
                using var br = new BinaryReader(ms, Encoding.UTF8);
                WetClayResidueAccumulator wet2 = WetClayResidueAccumulator.ReadFrom(br);
                Assert.That(wet2.Residue, Is.EqualTo(1));
                Assert.That(wet2.AddMeltedWetBricks(2), Is.EqualTo(1));
                Assert.That(wet2.Residue, Is.EqualTo(1));
            }

            var ring = new MasonryRecentXpCellRing();
            Assert.That(ring.TryAwardCellXp(10, 64, -5, 74, nowGameSec: 100f), Is.True);
            Assert.That(ring.TryAwardCellXp(10, 64, -5, 74, nowGameSec: 150f), Is.False, "120s cooldown icinde tekrar XP verilmemeli.");
            Assert.That(ring.TryAwardCellXp(10, 64, -5, 67, nowGameSec: 150f), Is.True, "Farkli matId ayri anahtar olmali.");
            Assert.That(ring.TryAwardCellXp(10, 64, -5, 74, nowGameSec: 221f), Is.True, "Cooldown dolunca tekrar XP verilmeli.");

            // Buyuk dunya koordinatlarinda XOR cakismasi olmamali
            ulong k1 = MasonryRecentXpCellRing.ComputeMixedCellKey(100000, 64, 200000, 74);
            ulong k2 = MasonryRecentXpCellRing.ComputeMixedCellKey(200000, 64, 100000, 74);
            Assert.That(k1, Is.Not.EqualTo(k2));

            // 64 kapasite sarim + binary round-trip
            byte[] ringBytes;
            using (var ms = new MemoryStream())
            {
                using (var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true)) ring.WriteTo(bw);
                ringBytes = ms.ToArray();
            }

            var ringLoaded = new MasonryRecentXpCellRing();
            using (var ms = new MemoryStream(ringBytes))
            using (var br = new BinaryReader(ms, Encoding.UTF8))
            {
                Assert.That(ringLoaded.TryReadFrom(br), Is.True);
            }
            Assert.That(ringLoaded.TryAwardCellXp(10, 64, -5, 74, nowGameSec: 250f), Is.False);
            Assert.That(ringLoaded.TryAwardCellXp(10, 64, -5, 74, nowGameSec: 342f), Is.True);
        }

        private static BridgePieceBinaryRecord BuildSamplePiece(uint pieceId, byte envFlags, float placedAtSec)
        {
            return new BridgePieceBinaryRecord
            {
                Piece = new RigidStructurePiece
                {
                    PieceId = pieceId,
                    IslandId = 1,
                    Kind = RigidTimberPieceKind.MasonryBlock,
                    Species = TimberWoodSpecies.Oak,
                    State = RigidTimberState.StaticAnchored,
                    Position = new Vector3(4.0f, 64.5f, -3.0f),
                    Rotation = Quaternion.Identity,
                    HalfExtents = new Vector3(0.25f, 0.12f, 0.125f),
                    MassKg = 3.20f,
                    InvMass = 0f,
                    Flags = 1
                },
                MaterialId = 74,
                CureRatio01 = 1.0f,
                FillRatio01 = 1.0f,
                LinkedSlurryPuddleIdx = -1,
                RealWidthM = 0.25f,
                RealThicknessM = 0.12f,
                Moisture01 = 0.10f,
                EnvDamageFlags = envFlags,
                PlacedAtGameSec = placedAtSec
            };
        }
    }
}
