#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Construction;
using Stratocraft.Physics.RigidTimber;

namespace Stratocraft.WorldGen.Generators
{
    /// <summary>
    /// Yerlesim binasi icinde uretilecek etkilesimli mobilya / istasyon tanimi (0-GC).
    /// Stage1TimberInteriorController (Stratocraft.Character) tarafindan gercek etkilesimli nesneye donusturulur.
    /// </summary>
    public readonly struct SettlementFixtureSpawnSpec
    {
        public readonly ulong SiteKey;
        public readonly int IslandId;
        public readonly TimberInteriorCraftKind Kind;
        public readonly Vector3 WorldPosition;
        public readonly float YawDegrees;
        public readonly int SupportingPieceIndex;

        public SettlementFixtureSpawnSpec(
            ulong siteKey,
            int islandId,
            TimberInteriorCraftKind kind,
            Vector3 worldPosition,
            float yawDegrees,
            int supportingPieceIndex)
        {
            SiteKey = siteKey;
            IslandId = islandId;
            Kind = kind;
            WorldPosition = worldPosition;
            YawDegrees = yawDegrees;
            SupportingPieceIndex = supportingPieceIndex;
        }
    }

    /// <summary>
    /// Uzak LOD1/LOD2 yerlesim binalari icin agir RigidStructurePiece uretmeden tutulan hafif ufuk siluet kaydi.
    /// </summary>
    public readonly struct SettlementHorizonLodEntry
    {
        public readonly ulong SiteKey;
        public readonly UnifiedSettlementArchetype Archetype;
        public readonly SettlementTier Tier;
        public readonly Vector3 WorldCenter;
        public readonly Vector3 HalfExtents;
        public readonly float YawDegrees;
        public readonly byte StoryCount;
        public readonly byte LodBand; // 1 = LOD1 (96..256m), 2 = LOD2 (256..512m)

        public SettlementHorizonLodEntry(
            ulong siteKey,
            UnifiedSettlementArchetype archetype,
            SettlementTier tier,
            Vector3 worldCenter,
            Vector3 halfExtents,
            float yawDegrees,
            byte storyCount,
            byte lodBand)
        {
            SiteKey = siteKey;
            Archetype = archetype;
            Tier = tier;
            WorldCenter = worldCenter;
            HalfExtents = halfExtents;
            YawDegrees = yawDegrees;
            StoryCount = storyCount;
            LodBand = lodBand;
        }
    }

    /// <summary>
    /// Stratocraft.WorldGen -> Stratocraft.Character (Stage1RigidTimberBridge + Stage1TimberInteriorController)
    /// arasindaki tek-yonlu, dongusel asmdef bagimliligi olmayan fiziksel yapi uretim arayuzu.
    /// </summary>
    public interface ISettlementPhysicalSink
    {
        int AllocateStructureIslandId();

        int SpawnAnchoredCylinderPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            float postEmbedDepthM = 0f,
            bool hasStoneCollar = false);

        int SpawnAnchoredBoxPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            Vector3 fullSize,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            int visibleNailPairs = 0);

        void SpawnStructuralBond(
            int pieceIdxA,
            int pieceIdxB,
            TimberJoineryKind joinery,
            float contactDiameterM,
            Vector3 worldContactPos,
            bool isLoadBearingVerticalOrSeat = true);

        void SpawnInteriorFixture(in SettlementFixtureSpawnSpec fixture);

        void RebuildIslandEquilibrium();
    }

    /// <summary>
    /// Faz M2: Menzil disina cikan veya chunk'i bosaltilan yerlesim binalarini bellekten/sahneden
    /// temizlemek icin ISettlementPhysicalSink tarafindan opsiyonel olarak uygulanabilen arayuz.
    /// </summary>
    public interface ISettlementUnloadSink
    {
        /// <summary>
        /// Verilen settlement ada ID'sine ait degistirilmemis statik parcalari, baglari ve mobilyalari kaldirir.
        /// Bina oyuncu tarafindan degistirilmisse -1 doner (bina korunur).
        /// </summary>
        int UnloadSettlementIsland(ulong siteKey, int islandId);

        /// <summary>
        /// Belirli bir chunk'taki degistirilmemis yerlesim parcalarini/mobilyalarini bosaltir.
        /// </summary>
        int UnloadSettlementChunk(int cx, int cz);
    }

    /// <summary>
    /// Saf C# / test ve sunucu dogrulamasi icin bellek-ici fiziksel yapi tamponu (Stage1RigidTimberBridge ile birebir veri yapisi).
    /// </summary>
    public sealed class SettlementPhysicalBufferSink : ISettlementPhysicalSink
    {
        public readonly List<RigidStructurePiece> Pieces = new List<RigidStructurePiece>(256);
        public readonly List<SoilEmbedProfile> SoilProfiles = new List<SoilEmbedProfile>(64);
        public readonly List<CornerBond4Interface> Bonds = new List<CornerBond4Interface>(512);
        public readonly List<bool> BondLoadBearingFlags = new List<bool>(512);
        public readonly List<int> BoxNailPairCounts = new List<int>(256);
        public readonly List<SettlementFixtureSpawnSpec> Fixtures = new List<SettlementFixtureSpawnSpec>(64);

        private int _nextIslandId = 100;
        private uint _nextPieceId = 1000u;
        private uint _nextBondId = 5000u;

        public int AllocateStructureIslandId() => _nextIslandId++;

        public int SpawnAnchoredCylinderPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            float postEmbedDepthM = 0f,
            bool hasStoneCollar = false)
        {
            uint pid = _nextPieceId++;
            RigidStructurePiece p = RigidStructurePiece.Create(
                pid,
                kind,
                species,
                lengthM,
                diameterM,
                worldPos,
                worldRot,
                RigidTimberState.StaticAnchored,
                TimberJoineryKind.SideMortisePegged,
                splitParentId: 0u,
                isDry: true);
            p.IslandId = islandId;
            if (kind == RigidTimberPieceKind.Post && postEmbedDepthM > 0.05f)
            {
                SoilProfiles.Add(new SoilEmbedProfile
                {
                    PieceId = pid,
                    EmbedDepthM = postEmbedDepthM,
                    DirDepthPosX = postEmbedDepthM,
                    DirDepthNegX = postEmbedDepthM,
                    DirDepthPosZ = postEmbedDepthM,
                    DirDepthNegZ = postEmbedDepthM,
                    DirSoilMatPosX = MaterialIdCatalog.Cobblestone,
                    DirSoilMatNegX = MaterialIdCatalog.Cobblestone,
                    DirSoilMatPosZ = MaterialIdCatalog.Cobblestone,
                    DirSoilMatNegZ = MaterialIdCatalog.Cobblestone,
                    CompactionFactor = 0.92f,
                    HasStoneCollar = hasStoneCollar ? (byte)1 : (byte)0,
                    LastDecision = SoilEmbedDecision.ElasticBalanced,
                    ResistMomentPosX = 45000f,
                    ResistMomentNegX = 45000f,
                    ResistMomentPosZ = 45000f,
                    ResistMomentNegZ = 45000f
                });
            }

            int idx = Pieces.Count;
            Pieces.Add(p);
            BoxNailPairCounts.Add(0);
            return idx;
        }

        public int SpawnAnchoredBoxPiece(
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            Vector3 fullSize,
            Vector3 worldPos,
            Quaternion worldRot,
            int islandId,
            byte materialId,
            int visibleNailPairs = 0)
        {
            uint pid = _nextPieceId++;
            float longest = MathF.Max(fullSize.X, MathF.Max(fullSize.Y, fullSize.Z));
            float cross = MathF.Max(0.045f, MathF.Min(fullSize.X, fullSize.Z));
            RigidStructurePiece p = RigidStructurePiece.Create(
                pid,
                kind,
                species,
                longest,
                cross,
                worldPos,
                worldRot,
                RigidTimberState.StaticAnchored,
                TimberJoineryKind.IronNailed,
                splitParentId: 0u,
                isDry: true);
            p.IslandId = islandId;
            p.HalfExtents = fullSize * 0.5f;
            // Kalas ve cati tahtalarinda Flags |= 2 (sahte yer ankraji) KESINLIKLE yasaktir!
            p.Flags = (byte)(p.Flags & ~2);

            int idx = Pieces.Count;
            Pieces.Add(p);
            BoxNailPairCounts.Add(visibleNailPairs);
            return idx;
        }

        public void SpawnStructuralBond(
            int pieceIdxA,
            int pieceIdxB,
            TimberJoineryKind joinery,
            float contactDiameterM,
            Vector3 worldContactPos,
            bool isLoadBearingVerticalOrSeat = true)
        {
            if ((uint)pieceIdxA >= (uint)Pieces.Count || (uint)pieceIdxB >= (uint)Pieces.Count || pieceIdxA == pieceIdxB)
            {
                return;
            }

            RigidStructurePiece a = Pieces[pieceIdxA];
            RigidStructurePiece b = Pieces[pieceIdxB];
            Quaternion invA = Quaternion.Conjugate(a.Rotation);
            Quaternion invB = Quaternion.Conjugate(b.Rotation);
            Vector3 localA = Vector3.Transform(worldContactPos - a.Position, invA);
            Vector3 localB = Vector3.Transform(worldContactPos - b.Position, invB);
            float half = MathF.Max(0.04f, contactDiameterM * 0.35f);

            var bond = new CornerBond4Interface
            {
                BondId = _nextBondId++,
                PieceA = a.PieceId,
                PieceB = b.PieceId,
                Joinery = joinery,
                LoadRole = isLoadBearingVerticalOrSeat
                    ? StructuralBondLoadRole.LoadBearingVerticalOrSeat
                    : StructuralBondLoadRole.LateralStitchOnly,
                CornerBrokenMask = 0,
                IsActive = 1,
                ContactAreaM2 = MathF.Max(0.01f, contactDiameterM * contactDiameterM),
                ComplianceMPerN = 1e-6f,
                LocalA0 = localA + new Vector3(-half, 0f, -half),
                LocalA1 = localA + new Vector3(half, 0f, -half),
                LocalA2 = localA + new Vector3(half, 0f, half),
                LocalA3 = localA + new Vector3(-half, 0f, half),
                LocalB0 = localB + new Vector3(-half, 0f, -half),
                LocalB1 = localB + new Vector3(half, 0f, -half),
                LocalB2 = localB + new Vector3(half, 0f, half),
                LocalB3 = localB + new Vector3(-half, 0f, half)
            };

            Bonds.Add(bond);
            BondLoadBearingFlags.Add(isLoadBearingVerticalOrSeat);
        }

        public void SpawnInteriorFixture(in SettlementFixtureSpawnSpec fixture)
        {
            Fixtures.Add(fixture);
        }

        public void RebuildIslandEquilibrium()
        {
            // Saf tampon modu: cagiran test/sistem TimberStaticEquilibriumSolver.ReevaluateStaticEquilibrium ile dogrular.
        }
    }

    /// <summary>
    /// Wave 4B (Ilke 3 &amp; 5): Statik voksel ev kupleri yerine Koy, Kasaba ve Sehir yerlesim binalarini
    /// oyuncunun insa ettigiyle birebir ayni RigidStructurePiece (gomulu direkler, &lt;= 1.85m zemin kirisleri
    /// ve cati mertekleri, 0.24x0.045x2.20m tekil TimberPlank / RoofSheathing kalaslari, gercek 3B civiler,
    /// LoadBearingVerticalOrSeat baglari) + etkilesimli ic mekan mobilyalari olarak uretir.
    /// </summary>
    public sealed class UnifiedSettlementStructureSpawner
    {
        public const float Lod0PhysicalRadiusMeters = 192.0f;
        public const float Lod1HorizonRadiusMeters = 320.0f;
        public const float Lod2HorizonRadiusMeters = 576.0f;

        // Faz M2: 3-Katmanli Bina HLOD ve Unload/Despawn sinirlari
        public const float Tier1PhysicalShellRadiusMeters = 56.0f;
        public const float Tier1InteriorFixtureRadiusMeters = 34.0f;
        public const float Tier2HorizonMinRadiusMeters = 56.0f;
        public const float Tier2HorizonMaxRadiusMeters = 280.0f;
        public const float DefaultUnloadRadiusMeters = 112.0f;
        public const float HlodGroundSeatOffsetM = -0.25f;
        public const int MaxActiveLivePiecesBudget = 10500;

        public const float CanonicalPlankWidthM = CanonicalCarpentrySpec.PlankWidthM;
        public const float CanonicalPlankThicknessM = CanonicalCarpentrySpec.PlankThicknessM;
        public const float CanonicalPlankLengthM = CanonicalCarpentrySpec.CanonicalPlankLengthM;
        public const float RoofEaveOverhangXM = CanonicalCarpentrySpec.RoofEaveOverhangM;
        public const float RoofBaySeamGapM = CanonicalCarpentrySpec.RoofBaySeamGapM;
        public const float FloorBaySeamGapM = CanonicalCarpentrySpec.FloorBaySeamGapM;
        public const float RidgeCapWidthM = CanonicalCarpentrySpec.RidgeCapWidthM;
        public const float MaxStructuralJoistSpacingM = 1.85f;
        public const float StoryHeightMeters = 3.10f;
        public const float PostEmbedDepthMeters = 0.85f;

        /// <summary>
        /// Opsiyonel kontrat log dinleyicisi (pure .NET testleri ve Unity disi dogrulama icin; Unity'de Debug.Log/LogWarning de cagirilir).
        /// </summary>
        public static Action<string, bool>? ContractLogSink;

        /// <summary>
        /// Tek bir aciklik (bay) icin komsu kalaslarla 0mm es-duzlemli cakismayan
        /// kirpilmis kalas merkezi, uzunlugu ve [minX, maxX] araligini hesaplar.
        /// Ortak cekirdek CanonicalCarpentrySpec.ComputeClampedBayPlankInterval uzerinden calisir.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ComputeClampedBayPlankInterval(
            float bayLeftX,
            float bayRightX,
            bool isFirstBay,
            bool isLastBay,
            float outerOverhangM,
            float seamGapM,
            out float centerX,
            out float lengthM,
            out float minX,
            out float maxX)
        {
            CanonicalCarpentrySpec.ComputeClampedBayPlankInterval(
                bayLeftX,
                bayRightX,
                isFirstBay,
                isLastBay,
                outerOverhangM,
                seamGapM,
                out centerX,
                out lengthM,
                out minX,
                out maxX);
        }

        private static void EmitRoofContractLog(string message, bool isFail)
        {
            ContractLogSink?.Invoke(message, isFail);
#if UNITY_5_3_OR_NEWER
            if (isFail)
                UnityEngine.Debug.LogWarning(message);
            else
                UnityEngine.Debug.Log(message);
#endif
        }

        private struct SpawnedSiteRecord
        {
            public ulong SiteKey;
            public int ChunkX;
            public int ChunkZ;
            public float WorldCenterX;
            public float WorldCenterZ;
            public int IslandId;
            public int PieceCount;
            public bool FixturesSpawned;
            public bool IsPalaceSite;
            public ulong PalaceDedupeKey;
            public int PrimaryFloorPieceIdx;
            public int FrontPost0Idx;
            public int FrontPost2Idx;
            public int FrontPostLastIdx;
            public int BackPost2Idx;
        }

        private struct PendingLod0Candidate
        {
            public UnifiedSettlementSiteSpec Site;
            public ulong SiteKey;
            public float DistSq;
        }

        private sealed class PendingLod0CandidateComparer : IComparer<PendingLod0Candidate>
        {
            public int Compare(PendingLod0Candidate a, PendingLod0Candidate b)
            {
                int cmp = a.DistSq.CompareTo(b.DistSq);
                return cmp != 0 ? cmp : a.SiteKey.CompareTo(b.SiteKey);
            }
        }

        private static readonly PendingLod0CandidateComparer s_pendingCandidateComparer = new PendingLod0CandidateComparer();

        private readonly HashSet<ulong> _spawnedSiteKeys = new HashSet<ulong>();
        private readonly Dictionary<ulong, SpawnedSiteRecord> _spawnedSiteRecords = new Dictionary<ulong, SpawnedSiteRecord>();
        private readonly HashSet<ulong> _playerModifiedSiteKeys = new HashSet<ulong>();
        private readonly List<ulong> _unloadKeysScratch = new List<ulong>(64);
        private readonly HashSet<ulong> _emittedPalaceKeysScratch = new HashSet<ulong>(16);
        private PendingLod0Candidate[] _pendingLod0Scratch = new PendingLod0Candidate[128];
        private int _estimatedActivePieceCount;
        private int _lastLod2ScanCx = int.MinValue;
        private int _lastLod2ScanCz = int.MinValue;

        public int SpawnedSiteCount => _spawnedSiteKeys.Count;
        public int EstimatedActivePieceCount => _estimatedActivePieceCount;
        public int PlayerModifiedSiteCount => _playerModifiedSiteKeys.Count;
        public bool HasPendingBuildingSpawns { get; private set; }

        public void ClearSpawnedSites()
        {
            _spawnedSiteKeys.Clear();
            _spawnedSiteRecords.Clear();
            _playerModifiedSiteKeys.Clear();
            _unloadKeysScratch.Clear();
            _emittedPalaceKeysScratch.Clear();
            _estimatedActivePieceCount = 0;
            _lastLod2ScanCx = int.MinValue;
            _lastLod2ScanCz = int.MinValue;
            HasPendingBuildingSpawns = false;
        }

        public bool IsSiteSpawned(ulong siteKey) => _spawnedSiteKeys.Contains(siteKey);

        public void MarkSitePlayerModified(ulong siteKey) => _playerModifiedSiteKeys.Add(siteKey);

        public bool IsSitePlayerModified(ulong siteKey) => _playerModifiedSiteKeys.Contains(siteKey);

        public bool TryGetSpawnedSiteIslandId(ulong siteKey, out int islandId)
        {
            if (_spawnedSiteRecords.TryGetValue(siteKey, out SpawnedSiteRecord rec))
            {
                islandId = rec.IslandId;
                return true;
            }
            islandId = 0;
            return false;
        }

        /// <summary>
        /// Faz M2: Odak noktasindan unloadRadius (varsayilan 112m) otedeki degistirilmemis yerlesim binalarini
        /// bosaltir; oyuncu tarafindan degistirilmis binalarin durumunu korur.
        /// </summary>
        public int UnloadSettlementsBeyondRadius(
            Vector3 focusWorldPos,
            float unloadRadius = DefaultUnloadRadiusMeters,
            ISettlementUnloadSink? unloadSink = null,
            List<int>? outUnloadedIslandIds = null)
        {
            if (_spawnedSiteRecords.Count == 0)
            {
                return 0;
            }

            float radiusSq = MathF.Max(16.0f, unloadRadius);
            radiusSq *= radiusSq;
            _unloadKeysScratch.Clear();

            foreach (KeyValuePair<ulong, SpawnedSiteRecord> kv in _spawnedSiteRecords)
            {
                SpawnedSiteRecord rec = kv.Value;
                if (_playerModifiedSiteKeys.Contains(rec.SiteKey))
                {
                    continue;
                }
                float dx = rec.WorldCenterX - focusWorldPos.X;
                float dz = rec.WorldCenterZ - focusWorldPos.Z;
                if (dx * dx + dz * dz > radiusSq)
                {
                    _unloadKeysScratch.Add(rec.SiteKey);
                }
            }

            return ExecuteSiteUnloadList(_unloadKeysScratch, unloadSink, outUnloadedIslandIds);
        }

        /// <summary>
        /// Faz M2: Belirli bir chunk (cx, cz) icindeki degistirilmemis yerlesim binalarini bosaltir
        /// ve _spawnedSiteKeys kayitlarini temizleyerek tekrar ziyaret edildiginde temiz yeniden dogum saglar.
        /// </summary>
        public int UnloadSettlementChunk(
            int cx,
            int cz,
            ISettlementUnloadSink? unloadSink = null,
            List<int>? outUnloadedIslandIds = null)
        {
            if (_spawnedSiteRecords.Count == 0)
            {
                return 0;
            }

            _unloadKeysScratch.Clear();
            foreach (KeyValuePair<ulong, SpawnedSiteRecord> kv in _spawnedSiteRecords)
            {
                SpawnedSiteRecord rec = kv.Value;
                if (rec.ChunkX == cx && rec.ChunkZ == cz && !_playerModifiedSiteKeys.Contains(rec.SiteKey))
                {
                    _unloadKeysScratch.Add(rec.SiteKey);
                }
            }

            int unloaded = ExecuteSiteUnloadList(_unloadKeysScratch, unloadSink, outUnloadedIslandIds);
            unloadSink?.UnloadSettlementChunk(cx, cz);
            return unloaded;
        }

        private int ExecuteSiteUnloadList(
            List<ulong> siteKeys,
            ISettlementUnloadSink? unloadSink,
            List<int>? outUnloadedIslandIds)
        {
            int unloaded = 0;
            for (int i = 0; i < siteKeys.Count; i++)
            {
                ulong key = siteKeys[i];
                if (!_spawnedSiteRecords.TryGetValue(key, out SpawnedSiteRecord rec))
                {
                    continue;
                }

                if (unloadSink != null)
                {
                    int sinkResult = unloadSink.UnloadSettlementIsland(rec.SiteKey, rec.IslandId);
                    if (sinkResult < 0)
                    {
                        // Sink oyuncu degisikligi tespit etti -> binayi koru
                        _playerModifiedSiteKeys.Add(rec.SiteKey);
                        continue;
                    }
                }

                _spawnedSiteKeys.Remove(key);
                _spawnedSiteRecords.Remove(key);
                _estimatedActivePieceCount = Math.Max(0, _estimatedActivePieceCount - rec.PieceCount);
                outUnloadedIslandIds?.Add(rec.IslandId);
                unloaded++;
            }

            if (unloaded > 0)
            {
                _lastLod2ScanCx = int.MinValue;
                _lastLod2ScanCz = int.MinValue;
            }
            return unloaded;
        }

        /// <summary>
        /// Faz M2: Tier 2 (56m - 280m) uzak bina HLOD proxy listesini sifir fiziksel parca ureterek doldurur.
        /// Fiziksel bina boyut paritesi, acik pavilyon olcegi, -0.25m temel oturmasi ve 3x2 Metropol Saray tekillestirmesi uygulanir.
        /// </summary>
        public int PopulateHorizonLodEntries(
            Vector3 focusPos,
            List<SettlementHorizonLodEntry> outEntries,
            float minRadiusMeters = Tier2HorizonMinRadiusMeters,
            float maxRadiusMeters = Tier2HorizonMaxRadiusMeters)
        {
            if (outEntries == null)
            {
                return 0;
            }

            outEntries.Clear();
            _emittedPalaceKeysScratch.Clear();
            SeedSpawnedPalaceDedupeKeys(focusPos, DefaultUnloadRadiusMeters * DefaultUnloadRadiusMeters);

            int focusCx = (int)MathF.Floor(focusPos.X / 16.0f);
            int focusCz = (int)MathF.Floor(focusPos.Z / 16.0f);
            float clampedMax = MathF.Max(minRadiusMeters + 16.0f, maxRadiusMeters);
            int chunkRadius = System.Math.Clamp((int)MathF.Ceiling(clampedMax / 16.0f), 1, 20);
            float minSq = minRadiusMeters * minRadiusMeters;
            float maxSq = clampedMax * clampedMax;
            float lod1Sq = Lod1HorizonRadiusMeters * Lod1HorizonRadiusMeters;
            float unloadRadiusSq = DefaultUnloadRadiusMeters * DefaultUnloadRadiusMeters;
            Span<UnifiedSettlementSiteSpec> sites = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];

            for (int cz = focusCz - chunkRadius; cz <= focusCz + chunkRadius; cz++)
            {
                for (int cx = focusCx - chunkRadius; cx <= focusCx + chunkRadius; cx++)
                {
                    int siteCount = SettlementLayoutSystem.PopulateUnifiedChunkSites(cx, cz, sites);
                    for (int i = 0; i < siteCount; i++)
                    {
                        ref readonly UnifiedSettlementSiteSpec site = ref sites[i];
                        if (IsNonBuildingWallArchetype(site.Archetype)) continue;

                        float dx = site.WorldCenterX - focusPos.X;
                        float dz = site.WorldCenterZ - focusPos.Z;
                        float distSq = dx * dx + dz * dz;
                        if (distSq > maxSq) continue;

                        ulong siteKey = ComputeSiteKey(in site);
                        if (_spawnedSiteKeys.Contains(siteKey) && (distSq <= minSq || distSq <= unloadRadiusSq)) continue;

                        byte lodBand = distSq <= lod1Sq ? (byte)1 : (byte)2;
                        if (TryCreateHorizonLodEntry(in site, siteKey, lodBand, _emittedPalaceKeysScratch, out SettlementHorizonLodEntry entry))
                        {
                            outEntries.Add(entry);
                        }
                    }
                }
            }

            return outEntries.Count;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsMultiChunkPalaceSite(in UnifiedSettlementSiteSpec site)
            => site.HasPalaceSlice ||
               site.Archetype is UnifiedSettlementArchetype.GrandCityPalace
                   or UnifiedSettlementArchetype.GrandCityPalaceSlice
                   or UnifiedSettlementArchetype.CityPalace;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ulong ComputePalaceDedupeKey(in UnifiedSettlementSiteSpec site)
        {
            long qx = (long)MathF.Round(site.WorldCenterX * 2.0f) + (1L << 30);
            long qz = (long)MathF.Round(site.WorldCenterZ * 2.0f) + (1L << 30);
            return ((ulong)(uint)qx << 32) | (ulong)(uint)qz;
        }

        private void SeedSpawnedPalaceDedupeKeys(Vector3 focusPos, float activePhysicalRadiusSq)
        {
            if (_spawnedSiteRecords.Count == 0)
            {
                return;
            }

            foreach (KeyValuePair<ulong, SpawnedSiteRecord> kv in _spawnedSiteRecords)
            {
                SpawnedSiteRecord rec = kv.Value;
                if (!rec.IsPalaceSite) continue;
                float dx = rec.WorldCenterX - focusPos.X;
                float dz = rec.WorldCenterZ - focusPos.Z;
                if (dx * dx + dz * dz <= activePhysicalRadiusSq)
                {
                    _emittedPalaceKeysScratch.Add(rec.PalaceDedupeKey);
                }
            }
        }

        private static bool TryCreateHorizonLodEntry(
            in UnifiedSettlementSiteSpec site,
            ulong siteKey,
            byte lodBand,
            HashSet<ulong> palaceDedupeSet,
            out SettlementHorizonLodEntry entry)
        {
            if (IsMultiChunkPalaceSite(in site))
            {
                ulong palaceKey = ComputePalaceDedupeKey(in site);
                if (!palaceDedupeSet.Add(palaceKey))
                {
                    entry = default;
                    return false;
                }
            }

            bool isOpenPavilion = IsOpenPavilionArchetype(site.Archetype);
            byte stories;
            float hx;
            float hz;
            float totalH;

            if (isOpenPavilion)
            {
                stories = 1;
                float spanX = System.Math.Clamp(site.FootprintHalfExtentX * 2.0f, 3.2f, 3.6f);
                float spanZ = System.Math.Clamp(site.FootprintHalfExtentZ * 2.0f, 2.6f, 3.2f);
                hx = spanX * 0.5f;
                hz = spanZ * 0.5f;
                totalH = 2.45f + 0.95f;
            }
            else
            {
                stories = ResolveStoryCount(in site);
                float spanX = System.Math.Clamp(MathF.Max(6.4f, site.FootprintHalfExtentX * 2.0f), 6.4f, 7.2f);
                float spanZ = System.Math.Clamp(MathF.Max(5.2f, site.FootprintHalfExtentZ * 2.0f), 5.2f, 5.8f);
                hx = spanX * 0.5f;
                hz = spanZ * 0.5f;
                totalH = stories * StoryHeightMeters + 1.8f;
            }

            float seatedBaseY = site.WorldBaseY + HlodGroundSeatOffsetM;
            entry = new SettlementHorizonLodEntry(
                siteKey,
                site.Archetype,
                site.Tier,
                new Vector3(site.WorldCenterX, seatedBaseY + totalH * 0.5f, site.WorldCenterZ),
                new Vector3(hx, totalH * 0.5f, hz),
                site.YawDegrees,
                stories,
                lodBand);
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong ComputeSiteKey(in UnifiedSettlementSiteSpec site)
        {
            uint ux = unchecked((uint)(site.ChunkX + 32768));
            uint uz = unchecked((uint)(site.ChunkZ + 32768));
            return ((ulong)ux << 40) | ((ulong)uz << 16) | ((ulong)(site.DeterministicSeed & 0xFFFFu));
        }

        /// <summary>
        /// Odak noktasina (oyuncu/kamera) gore gorunur yerlesim binalarini senkronize eder (idempotent):
        /// - dist &lt;= lod0RadiusMeters: Zemin chunk'i hazir olan en yakin binalardan baslayarak gercek fiziksel RigidStructurePiece + mobilya uretir.
        /// - Fiziksel olarak henuz dogmamis (zaman dilimi, parca butcesi veya yuklenmemis chunk nedeniyle bekleyen) her &lt;= lod0 binasi ile
        ///   lod0..lod2 araligindaki binalar icin kesintisiz HLOD siluet kaydi uretir (0 yanip sonme / 0 kaybolma).
        /// </summary>
        public int SyncVisibleSettlements(
            ISettlementPhysicalSink sink,
            Vector3 focusPos,
            List<SettlementHorizonLodEntry>? outDistantHorizonEntries = null,
            float lod0RadiusMeters = Lod0PhysicalRadiusMeters,
            float lod2RadiusMeters = Lod2HorizonRadiusMeters,
            bool timeSliceSpawns = false,
            Func<(int cx, int cz), bool>? isTerrainChunkLoaded = null)
        {
            if (sink == null)
            {
                return 0;
            }

            int focusCx = (int)MathF.Floor(focusPos.X / 16.0f);
            int focusCz = (int)MathF.Floor(focusPos.Z / 16.0f);
            float effectiveLod0 = timeSliceSpawns ? MathF.Min(lod0RadiusMeters, Tier1PhysicalShellRadiusMeters) : lod0RadiusMeters;
            float effectiveLod2 = timeSliceSpawns ? MathF.Min(lod2RadiusMeters, Tier2HorizonMaxRadiusMeters) : lod2RadiusMeters;
            float lod0Sq = effectiveLod0 * effectiveLod0;
            float fixtureSq = Tier1InteriorFixtureRadiusMeters * Tier1InteriorFixtureRadiusMeters;
            float lod1Sq = Lod1HorizonRadiusMeters * Lod1HorizonRadiusMeters;
            float lod2Sq = effectiveLod2 * effectiveLod2;
            float unloadRadiusSq = DefaultUnloadRadiusMeters * DefaultUnloadRadiusMeters;

            int newlyUnloaded = 0;
            if (timeSliceSpawns && sink is ISettlementUnloadSink autoUnloadSink && _spawnedSiteRecords.Count > 0)
            {
                float dynamicUnloadRadius = _estimatedActivePieceCount >= MaxActiveLivePiecesBudget
                    ? Tier1PhysicalShellRadiusMeters + 16.0f
                    : DefaultUnloadRadiusMeters;
                newlyUnloaded = UnloadSettlementsBeyondRadius(focusPos, dynamicUnloadRadius, autoUnloadSink);
            }

            // =========================================================================
            // ASAMA 1: <= lod0 adaylarini topla, en yakindan en uzaga (distSq artan)
            // sirala ve yalnizca zemin chunk'i hazir olanlari fiziksel olarak dogur.
            // =========================================================================
            int lod0ChunkRadius = System.Math.Clamp((int)MathF.Ceiling(effectiveLod0 / 16.0f), 1, 36);
            int pendingCount = 0;
            bool hasMorePending = false;
            Span<UnifiedSettlementSiteSpec> sites = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];

            for (int cz = focusCz - lod0ChunkRadius; cz <= focusCz + lod0ChunkRadius; cz++)
            {
                for (int cx = focusCx - lod0ChunkRadius; cx <= focusCx + lod0ChunkRadius; cx++)
                {
                    int siteCount = SettlementLayoutSystem.PopulateUnifiedChunkSites(cx, cz, sites);
                    for (int i = 0; i < siteCount; i++)
                    {
                        ref readonly UnifiedSettlementSiteSpec site = ref sites[i];
                        if (IsNonBuildingWallArchetype(site.Archetype))
                        {
                            continue;
                        }

                        float dx = site.WorldCenterX - focusPos.X;
                        float dz = site.WorldCenterZ - focusPos.Z;
                        float distSq = dx * dx + dz * dz;
                        if (distSq > lod0Sq)
                        {
                            continue;
                        }

                        ulong siteKey = ComputeSiteKey(in site);
                        if (_spawnedSiteKeys.Contains(siteKey))
                        {
                            // Fiziksel kabuk once dogduysa, oyuncu <= 34m icine girince ic mobilyalari lazily dogur
                            if (distSq <= fixtureSq &&
                                _spawnedSiteRecords.TryGetValue(siteKey, out SpawnedSiteRecord existingRec) &&
                                !existingRec.FixturesSpawned)
                            {
                                SpawnBuildingInteriorFixtures(in site, in existingRec, sink);
                                existingRec.FixturesSpawned = true;
                                _spawnedSiteRecords[siteKey] = existingRec;
                            }
                            continue;
                        }

                        // Zemin chunk'i henuz yuklenmediyse fiziksel dogumu ertele (Asama 2 HLOD proxy'sini korur!)
                        if (isTerrainChunkLoaded != null && !isTerrainChunkLoaded((site.ChunkX, site.ChunkZ)))
                        {
                            hasMorePending = true;
                            continue;
                        }

                        if (pendingCount >= _pendingLod0Scratch.Length)
                        {
                            Array.Resize(ref _pendingLod0Scratch, _pendingLod0Scratch.Length * 2);
                        }
                        _pendingLod0Scratch[pendingCount++] = new PendingLod0Candidate
                        {
                            Site = site,
                            SiteKey = siteKey,
                            DistSq = distSq
                        };
                    }
                }
            }

            if (pendingCount > 1)
            {
                Array.Sort(_pendingLod0Scratch, 0, pendingCount, s_pendingCandidateComparer);
            }

            int newlySpawned = 0;
            for (int k = 0; k < pendingCount; k++)
            {
                ref readonly PendingLod0Candidate cand = ref _pendingLod0Scratch[k];
                if (timeSliceSpawns && _estimatedActivePieceCount >= MaxActiveLivePiecesBudget)
                {
                    break;
                }
                if (timeSliceSpawns && newlySpawned >= 1)
                {
                    hasMorePending = true;
                    break;
                }

                if (_spawnedSiteKeys.Add(cand.SiteKey))
                {
                    bool spawnFixturesNow = !timeSliceSpawns || cand.DistSq <= fixtureSq;
                    int spawnedPieces = SpawnPhysicalBuilding(in cand.Site, cand.SiteKey, sink, spawnFixturesNow, out SpawnedSiteRecord rec);
                    rec.PieceCount = spawnedPieces;
                    _spawnedSiteRecords[cand.SiteKey] = rec;
                    _estimatedActivePieceCount += spawnedPieces;
                    newlySpawned++;
                }
            }

            // =========================================================================
            // ASAMA 2: >= 1 chunk hareketi, yeni dogum veya bosaltma durumunda HLOD
            // listesini yenile; henuz fiziksel dogmamis tum <= lod0 binalarini da dahil et!
            // =========================================================================
            bool refreshLod2 = outDistantHorizonEntries != null &&
                               (!timeSliceSpawns ||
                                _lastLod2ScanCx == int.MinValue ||
                                Math.Abs(focusCx - _lastLod2ScanCx) >= 1 ||
                                Math.Abs(focusCz - _lastLod2ScanCz) >= 1 ||
                                newlySpawned > 0 ||
                                newlyUnloaded > 0);
            if (refreshLod2)
            {
                outDistantHorizonEntries!.Clear();
                _lastLod2ScanCx = focusCx;
                _lastLod2ScanCz = focusCz;
                _emittedPalaceKeysScratch.Clear();
                SeedSpawnedPalaceDedupeKeys(focusPos, timeSliceSpawns ? unloadRadiusSq : float.PositiveInfinity);

                float scanRadius = MathF.Max(effectiveLod0, effectiveLod2);
                int lod2ChunkRadius = System.Math.Clamp((int)MathF.Ceiling(scanRadius / 16.0f), 1, 36);

                for (int cz = focusCz - lod2ChunkRadius; cz <= focusCz + lod2ChunkRadius; cz++)
                {
                    for (int cx = focusCx - lod2ChunkRadius; cx <= focusCx + lod2ChunkRadius; cx++)
                    {
                        int siteCount = SettlementLayoutSystem.PopulateUnifiedChunkSites(cx, cz, sites);
                        for (int i = 0; i < siteCount; i++)
                        {
                            ref readonly UnifiedSettlementSiteSpec site = ref sites[i];
                            if (IsNonBuildingWallArchetype(site.Archetype))
                            {
                                continue;
                            }

                            float dx = site.WorldCenterX - focusPos.X;
                            float dz = site.WorldCenterZ - focusPos.Z;
                            float distSq = dx * dx + dz * dz;
                            if (distSq > lod2Sq)
                            {
                                continue;
                            }

                            ulong siteKey = ComputeSiteKey(in site);
                            if (_spawnedSiteKeys.Contains(siteKey))
                            {
                                // Fiziksel olarak sahnede canli olan bina uzerine HLOD kutusu bindirme
                                if (!timeSliceSpawns || distSq <= unloadRadiusSq)
                                {
                                    continue;
                                }
                            }

                            byte lodBand = distSq <= lod1Sq ? (byte)1 : (byte)2;
                            if (TryCreateHorizonLodEntry(in site, siteKey, lodBand, _emittedPalaceKeysScratch, out SettlementHorizonLodEntry entry))
                            {
                                outDistantHorizonEntries.Add(entry);
                            }
                        }
                    }
                }
            }

            HasPendingBuildingSpawns = hasMorePending;
            if (newlySpawned > 0 && !timeSliceSpawns)
            {
                sink.RebuildIslandEquilibrium();
            }

            return newlySpawned;
        }

        /// <summary>
        /// Tek bir UnifiedSettlementSiteSpec parselini dogrudan gercek fiziksel RigidStructurePiece + mobilya olarak insa eder.
        /// </summary>
        public int SpawnSingleSitePhysical(in UnifiedSettlementSiteSpec site, ISettlementPhysicalSink sink)
        {
            if (sink == null || IsNonBuildingWallArchetype(site.Archetype))
            {
                return 0;
            }

            ulong siteKey = ComputeSiteKey(in site);
            if (!_spawnedSiteKeys.Add(siteKey))
            {
                return 0;
            }

            int count = SpawnPhysicalBuilding(in site, siteKey, sink, spawnFixtures: true, out SpawnedSiteRecord rec);
            rec.PieceCount = count;
            _spawnedSiteRecords[siteKey] = rec;
            _estimatedActivePieceCount += count;
            sink.RebuildIslandEquilibrium();
            return count;
        }

        private static bool IsNonBuildingWallArchetype(UnifiedSettlementArchetype archetype)
            => archetype is UnifiedSettlementArchetype.CityWallSegment
                or UnifiedSettlementArchetype.CityCurtainWallSegment;

        private static bool IsOpenPavilionArchetype(UnifiedSettlementArchetype archetype)
            => archetype is UnifiedSettlementArchetype.VillageWell
                or UnifiedSettlementArchetype.MarketStall
                or UnifiedSettlementArchetype.CityFountain;

        private static byte ResolveStoryCount(in UnifiedSettlementSiteSpec site)
        {
            if (site.StoryCount > 1)
            {
                return (byte)System.Math.Clamp((int)site.StoryCount, 1, 3);
            }
            int baseStories = System.Math.Clamp(SettlementLayoutSystem.GetSiteStoryCount(in site), 1, 3);
            if (baseStories <= 1 && site.Archetype is UnifiedSettlementArchetype.VillageHouse
                or UnifiedSettlementArchetype.VillageHouseLogForest
                or UnifiedSettlementArchetype.VillageHouseStoneHighland
                or UnifiedSettlementArchetype.VillageHouseMixedTimber
                or UnifiedSettlementArchetype.VillageHouseAdobeEarth)
            {
                // Koy evlerinin yaklasik %40'i ahsap merdivenli 2 katli, %60'i 1 katli olur
                return (byte)((site.DeterministicSeed % 5u) < 2u ? 2 : 1);
            }
            return (byte)baseStories;
        }

        private static TimberWoodSpecies ResolveSpecies(in UnifiedSettlementSiteSpec site)
        {
            return (site.BiomeId & 3) switch
            {
                1 => TimberWoodSpecies.Pine,
                2 => TimberWoodSpecies.Spruce,
                3 => TimberWoodSpecies.Cedar,
                _ => TimberWoodSpecies.Oak
            };
        }

        private static int SpawnPhysicalBuilding(
            in UnifiedSettlementSiteSpec site,
            ulong siteKey,
            ISettlementPhysicalSink sink,
            bool spawnFixtures,
            out SpawnedSiteRecord record)
        {
            int islandId = sink.AllocateStructureIslandId();
            TimberWoodSpecies species = ResolveSpecies(in site);
            bool isOpenPavilion = IsOpenPavilionArchetype(site.Archetype);
            bool isWellOrFountain = site.Archetype is UnifiedSettlementArchetype.VillageWell
                or UnifiedSettlementArchetype.CityFountain;

            byte stories = isOpenPavilion ? (byte)1 : ResolveStoryCount(in site);
            float storyH = isOpenPavilion ? 2.45f : StoryHeightMeters;

            // Kapali evlerde >= 3 odali geleneksel yerlesim plani icin 6.4..7.2m x 5.2..5.8m parsel
            float spanX = isOpenPavilion
                ? System.Math.Clamp(site.FootprintHalfExtentX * 2.0f, 3.2f, 3.6f)
                : System.Math.Clamp(MathF.Max(6.4f, site.FootprintHalfExtentX * 2.0f), 6.4f, 7.2f);
            float spanZ = isOpenPavilion
                ? System.Math.Clamp(site.FootprintHalfExtentZ * 2.0f, 2.6f, 3.2f)
                : System.Math.Clamp(MathF.Max(5.2f, site.FootprintHalfExtentZ * 2.0f), 5.2f, 5.8f);
            float halfX = spanX * 0.5f;
            float halfZ = spanZ * 0.5f;

            float yawRad = site.YawDegrees * (MathF.PI / 180.0f);
            Quaternion buildingRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRad);
            Vector3 origin = new Vector3(site.WorldCenterX, site.WorldBaseY, site.WorldCenterZ);

            Vector3 ToWorld(float lx, float ly, float lz)
                => origin + Vector3.Transform(new Vector3(lx, ly, lz), buildingRot);

            Quaternion LocalRot(Quaternion localQ)
                => Quaternion.Normalize(buildingRot * localQ);

            Quaternion rotAlongX = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f));
            Quaternion rotAlongZ = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f));

            // 1) Tasiyici aks duzeni (<= 1.65m): Kapali evlerde X=0'a direk KOYMA -> kapi & pencere ortasi %100 acik kalsin!
            int joistCount = isOpenPavilion ? 3 : 6;
            int bayCountX = joistCount - 1;
            Span<float> postXs = stackalloc float[joistCount];
            if (isOpenPavilion)
            {
                float step = spanX / bayCountX;
                for (int ix = 0; ix < joistCount; ix++) postXs[ix] = -halfX + ix * step;
            }
            else
            {
                const float doorBayHalfX = 0.80f; // 1.60m aks -> >= 1.24m net kapi/pencere acikligi (3+ katta bile), ortada direk SIFIR!
                float midLeftX = 0.5f * (-halfX - doorBayHalfX);
                float midRightX = 0.5f * (+halfX + doorBayHalfX);
                postXs[0] = -halfX;
                postXs[1] = midLeftX;
                postXs[2] = -doorBayHalfX;
                postXs[3] = +doorBayHalfX;
                postXs[4] = midRightX;
                postXs[5] = +halfX;
            }

            float postDiam = stories >= 3 ? 0.36f : (stories == 2 ? 0.28f : 0.22f);
            float postEmbed = stories >= 3 ? 1.45f : (stories == 2 ? 1.15f : PostEmbedDepthMeters);
            float totalWallH = stories * storyH;
            float postLength = totalWallH + postEmbed;
            float postCenterY = (totalWallH - postEmbed) * 0.5f;

            Span<int> frontPosts = stackalloc int[joistCount];
            Span<int> backPosts = stackalloc int[joistCount];
            int pieceCount = 0;

            // 2) Gomulu tasiyici direkler (SoilEmbedProfile ile koke bagli; kalaslarda Flags |= 2 ASLA yok!)
            for (int ix = 0; ix < joistCount; ix++)
            {
                float lx = postXs[ix];
                frontPosts[ix] = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Post, species, postLength, postDiam,
                    ToWorld(lx, postCenterY, -halfZ), buildingRot,
                    islandId, MaterialIdCatalog.OakWood,
                    postEmbedDepthM: postEmbed, hasStoneCollar: true);
                backPosts[ix] = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Post, species, postLength, postDiam,
                    ToWorld(lx, postCenterY, +halfZ), buildingRot,
                    islandId, MaterialIdCatalog.OakWood,
                    postEmbedDepthM: postEmbed, hasStoneCollar: true);
                pieceCount += 2;
            }

            // 3) Kat esik hatillari + Zemin kirisleri (X=0 merkez kirisli 5 aks <= 1.85m) + 0.24x0.045x2.20m tekil TimberPlank dosemeleri
            // (Kapilar ve pencereler postXs[2..3]=+-0.72m arasinda ortadan direksiz acik kalirken, X=0 zemin kirisi esik hatilina oturur!)
            int floorJoistCount = isOpenPavilion ? 3 : 5;
            int floorBayCount = floorJoistCount - 1;
            Span<float> floorJoistXs = stackalloc float[floorJoistCount];
            if (isOpenPavilion)
            {
                for (int ix = 0; ix < floorJoistCount; ix++) floorJoistXs[ix] = postXs[ix];
            }
            else
            {
                float halfInner = halfX * 0.5f; // ~1.60m .. 1.80m <= 1.85m
                floorJoistXs[0] = -halfX;
                floorJoistXs[1] = -halfInner;
                floorJoistXs[2] = 0f;
                floorJoistXs[3] = +halfInner;
                floorJoistXs[4] = +halfX;
            }

            int primaryFloorPlankIdx = -1;
            int roofContractViolations = 0;
            int checkedFloorRows = 0;
            int checkedRoofRows = 0;
            float minObservedBayGapM = float.MaxValue;
            float maxObservedOverlapM = 0f;
            bool gableClearanceOk = true;
            Span<int> groundJoists = stackalloc int[floorJoistCount];
            Span<int> upperFloorJoists = stackalloc int[floorJoistCount];
            Span<int> storyJoists = stackalloc int[floorJoistCount];

            if (!isWellOrFountain)
            {
                for (int story = 0; story < stories; story++)
                {
                    float joistY = story * storyH + 0.22f;
                    for (int ix = 0; ix < floorJoistCount; ix++)
                    {
                        float lx = floorJoistXs[ix];
                        int joistIdx = sink.SpawnAnchoredCylinderPiece(
                            RigidTimberPieceKind.Beam, species, spanZ + 0.16f, 0.18f,
                            ToWorld(lx, joistY, 0f), rotAlongZ,
                            islandId, MaterialIdCatalog.TreatedTimberBeam);
                        storyJoists[ix] = joistIdx;
                        if (story == 0) groundJoists[ix] = joistIdx;
                        else if (story == 1) upperFloorJoists[ix] = joistIdx;
                        pieceCount++;

                        if (ix == 0)
                        {
                            sink.SpawnStructuralBond(frontPosts[0], joistIdx, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(lx, joistY, -halfZ), isLoadBearingVerticalOrSeat: true);
                            sink.SpawnStructuralBond(backPosts[0], joistIdx, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(lx, joistY, +halfZ), isLoadBearingVerticalOrSeat: true);
                        }
                        else if (ix == floorJoistCount - 1)
                        {
                            sink.SpawnStructuralBond(frontPosts[joistCount - 1], joistIdx, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(lx, joistY, -halfZ), isLoadBearingVerticalOrSeat: true);
                            sink.SpawnStructuralBond(backPosts[joistCount - 1], joistIdx, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(lx, joistY, +halfZ), isLoadBearingVerticalOrSeat: true);
                        }
                    }

                    // On ve arka esik hatil kirisleri (ara zemin kirislerinin oturdugu tasiyici bag)
                    int fFloorSill = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Beam, species, spanX + 0.20f, 0.18f,
                        ToWorld(0f, joistY, -halfZ), rotAlongX,
                        islandId, MaterialIdCatalog.TreatedTimberBeam);
                    int bFloorSill = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Beam, species, spanX + 0.20f, 0.18f,
                        ToWorld(0f, joistY, +halfZ), rotAlongX,
                        islandId, MaterialIdCatalog.TreatedTimberBeam);
                    pieceCount += 2;
                    for (int pxIdx = 0; pxIdx < joistCount; pxIdx++)
                    {
                        float pxCoord = postXs[pxIdx];
                        sink.SpawnStructuralBond(frontPosts[pxIdx], fFloorSill, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(pxCoord, joistY, -halfZ), isLoadBearingVerticalOrSeat: true);
                        sink.SpawnStructuralBond(backPosts[pxIdx], bFloorSill, TimberJoineryKind.SideMortisePegged, 0.18f, ToWorld(pxCoord, joistY, +halfZ), isLoadBearingVerticalOrSeat: true);
                    }
                    for (int ix = 1; ix < floorJoistCount - 1; ix++)
                    {
                        float lx = floorJoistXs[ix];
                        sink.SpawnStructuralBond(fFloorSill, storyJoists[ix], TimberJoineryKind.Pegged, 0.18f, ToWorld(lx, joistY, -halfZ), isLoadBearingVerticalOrSeat: true);
                        sink.SpawnStructuralBond(bFloorSill, storyJoists[ix], TimberJoineryKind.Pegged, 0.18f, ToWorld(lx, joistY, +halfZ), isLoadBearingVerticalOrSeat: true);
                    }

                    // Acikliga tam oturan (0mm overlap, 6mm derz) tekil zemin kalaslari (2. katta merdiven deligi acik birakilir)
                    float plankY = joistY + 0.09f + CanonicalPlankThicknessM * 0.5f;
                    int plankRowsZ = System.Math.Max(1, (int)MathF.Floor(spanZ / (CanonicalPlankWidthM + 0.004f)));
                    float zStart = -halfZ + CanonicalPlankWidthM * 0.5f;

                    for (int rz = 0; rz < plankRowsZ; rz++)
                    {
                        float pz = zStart + rz * (CanonicalPlankWidthM + 0.004f);
                        if (pz > halfZ - CanonicalPlankWidthM * 0.35f) break;

                        bool hasPrevFloorBay = false;
                        int prevFloorBay = -1;
                        float prevFloorMaxX = 0f;
                        checkedFloorRows++;

                        for (int bay = 0; bay < floorBayCount; bay++)
                        {
                            // 2. kat en sag bolmede merdiven cikis boslugu birak
                            if (story == 1 && !isOpenPavilion && bay == floorBayCount - 1 && pz >= -halfZ + 0.45f && pz <= 0.55f)
                            {
                                continue;
                            }

                            float jLeftX = floorJoistXs[bay];
                            float jRightX = floorJoistXs[bay + 1];
                            ComputeClampedBayPlankInterval(
                                jLeftX,
                                jRightX,
                                isFirstBay: bay == 0,
                                isLastBay: bay == floorBayCount - 1,
                                outerOverhangM: 0f,
                                seamGapM: FloorBaySeamGapM,
                                out float px,
                                out float floorSegLen,
                                out float curMinX,
                                out float curMaxX);

                            if (hasPrevFloorBay)
                            {
                                float gapM = curMinX - prevFloorMaxX;
                                if (gapM < minObservedBayGapM) minObservedBayGapM = gapM;
                                float overlapM = prevFloorMaxX - curMinX;
                                if (overlapM > maxObservedOverlapM) maxObservedOverlapM = overlapM;
                                if (overlapM > 0.002f)
                                {
                                    roofContractViolations++;
                                    if (roofContractViolations == 1)
                                    {
                                        EmitRoofContractLog(
                                            $"[ROOF-CONTRACT][FAIL] site={siteKey} kind=Floor row={story}:{rz} bay={prevFloorBay}->{bay} expectedGap>=0.004m actualOverlap={overlapM:F3}m (plankLen={floorSegLen:F2}m baySpan={(jRightX - jLeftX):F2}m)",
                                            isFail: true);
                                    }
                                }
                            }
                            hasPrevFloorBay = true;
                            prevFloorBay = bay;
                            prevFloorMaxX = curMaxX;

                            int plankIdx = sink.SpawnAnchoredBoxPiece(
                                RigidTimberPieceKind.Plank,
                                species,
                                new Vector3(floorSegLen, CanonicalPlankThicknessM, CanonicalPlankWidthM),
                                ToWorld(px, plankY, pz),
                                buildingRot,
                                islandId,
                                MaterialIdCatalog.WoodPlank,
                                visibleNailPairs: 2);
                            pieceCount++;

                            if (story == 0 && primaryFloorPlankIdx < 0)
                            {
                                primaryFloorPlankIdx = plankIdx;
                            }

                            float bLeftX = System.Math.Clamp(jLeftX, curMinX + 0.04f, curMaxX - 0.04f);
                            float bRightX = System.Math.Clamp(jRightX, curMinX + 0.04f, curMaxX - 0.04f);
                            sink.SpawnStructuralBond(
                                storyJoists[bay], plankIdx, TimberJoineryKind.IronNailed,
                                0.12f, ToWorld(bLeftX, joistY + 0.09f, pz), isLoadBearingVerticalOrSeat: true);
                            sink.SpawnStructuralBond(
                                storyJoists[bay + 1], plankIdx, TimberJoineryKind.IronNailed,
                                0.12f, ToWorld(bRightX, joistY + 0.09f, pz), isLoadBearingVerticalOrSeat: true);
                        }
                    }
                }
            }

            // 4) Ust duvar yatay hatil kirisleri (on ve arka cephe) + gergi kirisleri
            float plateY = totalWallH;
            int frontPlate = sink.SpawnAnchoredCylinderPiece(
                RigidTimberPieceKind.Beam, species, spanX + 0.24f, 0.18f,
                ToWorld(0f, plateY, -halfZ), rotAlongX,
                islandId, MaterialIdCatalog.TreatedTimberBeam);
            int backPlate = sink.SpawnAnchoredCylinderPiece(
                RigidTimberPieceKind.Beam, species, spanX + 0.24f, 0.18f,
                ToWorld(0f, plateY, +halfZ), rotAlongX,
                islandId, MaterialIdCatalog.TreatedTimberBeam);
            pieceCount += 2;

            for (int ix = 0; ix < joistCount; ix++)
            {
                float lx = postXs[ix];
                sink.SpawnStructuralBond(frontPosts[ix], frontPlate, TimberJoineryKind.SaddleNotch, 0.18f, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPosts[ix], backPlate, TimberJoineryKind.SaddleNotch, 0.18f, ToWorld(lx, plateY, +halfZ), true);

                int tieBeam = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.TieBeam, species, spanZ + 0.12f, 0.16f,
                    ToWorld(lx, plateY, 0f), rotAlongZ,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                pieceCount++;
                sink.SpawnStructuralBond(frontPlate, tieBeam, TimberJoineryKind.Dovetail, 0.16f, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPlate, tieBeam, TimberJoineryKind.Dovetail, 0.16f, ToWorld(lx, plateY, +halfZ), true);
            }

            // Kapali yapilarda 4 dis cephe + >= 3 odali ic bolme duvarlari + 2. kat merdiveni
            const float wallLogDiam = 0.22f;
            const float wallCoursePitch = 0.21f;
            const float partZ = 0.35f;
            const float partRoomRightX = 0.72f;
            const float upperPartX = -0.72f;

            if (!isOpenPavilion)
            {
                int SpawnWallSegmentX(
                    float x0, float x1, float wy, float wz,
                    int supportLeft, int supportRight,
                    float bondLeftX, float bondRightX,
                    int underLogIdx,
                    float diam,
                    out int createdIdx)
                {
                    float segLen = x1 - x0;
                    if (segLen < 0.28f)
                    {
                        createdIdx = -1;
                        return 0;
                    }
                    float cx = 0.5f * (x0 + x1);
                    int logIdx = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Log, species, segLen, diam,
                        ToWorld(cx, wy, wz), rotAlongX,
                        islandId, MaterialIdCatalog.ChinkedLogBlock);
                    sink.SpawnStructuralBond(supportLeft, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(bondLeftX, wy, wz), isLoadBearingVerticalOrSeat: true);
                    if (supportRight >= 0 && supportRight != supportLeft)
                    {
                        sink.SpawnStructuralBond(supportRight, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(bondRightX, wy, wz), isLoadBearingVerticalOrSeat: true);
                    }
                    if (underLogIdx >= 0)
                    {
                        sink.SpawnStructuralBond(underLogIdx, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(cx, wy - wallCoursePitch * 0.5f, wz), isLoadBearingVerticalOrSeat: true);
                    }
                    createdIdx = logIdx;
                    return 1;
                }

                int SpawnWallSegmentZ(
                    float z0, float z1, float wx, float wy,
                    int supportFront, int supportBack,
                    float bondFrontZ, float bondBackZ,
                    int underLogIdx,
                    float diam,
                    out int createdIdx)
                {
                    float segLen = z1 - z0;
                    if (segLen < 0.28f)
                    {
                        createdIdx = -1;
                        return 0;
                    }
                    float cz = 0.5f * (z0 + z1);
                    int logIdx = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Log, species, segLen, diam,
                        ToWorld(wx, wy, cz), rotAlongZ,
                        islandId, MaterialIdCatalog.ChinkedLogBlock);
                    sink.SpawnStructuralBond(supportFront, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(wx, wy, bondFrontZ), isLoadBearingVerticalOrSeat: true);
                    if (supportBack >= 0 && supportBack != supportFront)
                    {
                        sink.SpawnStructuralBond(supportBack, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(wx, wy, bondBackZ), isLoadBearingVerticalOrSeat: true);
                    }
                    if (underLogIdx >= 0)
                    {
                        sink.SpawnStructuralBond(underLogIdx, logIdx, TimberJoineryKind.GroovedChannel, diam, ToWorld(wx, wy - wallCoursePitch * 0.5f, cz), isLoadBearingVerticalOrSeat: true);
                    }
                    createdIdx = logIdx;
                    return 1;
                }

                for (int story = 0; story < stories; story++)
                {
                    float storyBaseY = story * storyH;
                    float minY = storyBaseY + (story == 0 ? 0.36f : 0.18f);
                    float maxY = storyBaseY + storyH - 0.06f;
                    int prevFrontFull = -1, prevFrontL = -1, prevFrontR = -1;
                    int prevBackFull = -1, prevBackL = -1, prevBackR = -1;
                    int prevSideLF = -1, prevSideLB = -1, prevSideLFull = -1;
                    int prevSideRF = -1, prevSideRB = -1, prevSideRFull = -1;

                    // Ic bolme gecmisleri
                    int prevPartL = -1, prevPartC = -1, prevPartR = -1, prevPartFull = -1;
                    int prevBackRoomSplit = -1;
                    int prevUpperF = -1, prevUpperB = -1, prevUpperFull = -1;
                    int[] curFloorJoists = story == 0 ? groundJoists.ToArray() : upperFloorJoists.ToArray();

                    for (float wy = minY; wy <= maxY + 0.001f; wy += wallCoursePitch)
                    {
                        float localY = wy - storyBaseY;
                        bool isDoorOpen = (story == 0 && localY < 2.65f);
                        bool isInteriorDoorOpen = (localY < 2.65f);
                        bool isWindowBand = (localY >= 1.15f && localY <= 1.88f);

                        // A) On cephe (-halfZ): zemin katta merkez kapi [posts[2]..posts[3]], ust katta merkez pencere
                        if (isDoorOpen)
                        {
                            const float doorHalfW = 0.65f;
                            pieceCount += SpawnWallSegmentX(-halfX, -doorHalfW, wy, -halfZ, frontPosts[0], frontPosts[2], -halfX, postXs[2], prevFrontL >= 0 ? prevFrontL : prevFrontFull, wallLogDiam, out prevFrontL);
                            pieceCount += SpawnWallSegmentX(+doorHalfW, +halfX, wy, -halfZ, frontPosts[5], frontPosts[3], +halfX, postXs[3], prevFrontR >= 0 ? prevFrontR : prevFrontFull, wallLogDiam, out prevFrontR);
                            prevFrontFull = -1;
                        }
                        else if (story >= 1 && isWindowBand)
                        {
                            const float winHalfW = 0.56f;
                            pieceCount += SpawnWallSegmentX(-halfX, -winHalfW, wy, -halfZ, frontPosts[0], frontPosts[2], -halfX, postXs[2], prevFrontL >= 0 ? prevFrontL : prevFrontFull, wallLogDiam, out prevFrontL);
                            pieceCount += SpawnWallSegmentX(+winHalfW, +halfX, wy, -halfZ, frontPosts[5], frontPosts[3], +halfX, postXs[3], prevFrontR >= 0 ? prevFrontR : prevFrontFull, wallLogDiam, out prevFrontR);
                            prevFrontFull = -1;
                        }
                        else
                        {
                            int underF = prevFrontFull >= 0 ? prevFrontFull : (prevFrontL >= 0 ? prevFrontL : prevFrontR);
                            pieceCount += SpawnWallSegmentX(-halfX, +halfX, wy, -halfZ, frontPosts[0], frontPosts[5], -halfX, +halfX, underF, wallLogDiam, out prevFrontFull);
                            prevFrontL = prevFrontFull;
                            prevFrontR = prevFrontFull;
                        }

                        // B) Arka cephe (+halfZ): posts[2]..posts[3] arasinda temiz merkez pencere acikligi
                        if (isWindowBand)
                        {
                            const float winHalfW = 0.56f;
                            pieceCount += SpawnWallSegmentX(-halfX, -winHalfW, wy, +halfZ, backPosts[0], backPosts[2], -halfX, postXs[2], prevBackL >= 0 ? prevBackL : prevBackFull, wallLogDiam, out prevBackL);
                            pieceCount += SpawnWallSegmentX(+winHalfW, +halfX, wy, +halfZ, backPosts[5], backPosts[3], +halfX, postXs[3], prevBackR >= 0 ? prevBackR : prevBackFull, wallLogDiam, out prevBackR);
                            prevBackFull = -1;
                        }
                        else
                        {
                            int underB = prevBackFull >= 0 ? prevBackFull : (prevBackL >= 0 ? prevBackL : prevBackR);
                            pieceCount += SpawnWallSegmentX(-halfX, +halfX, wy, +halfZ, backPosts[0], backPosts[5], -halfX, +halfX, underB, wallLogDiam, out prevBackFull);
                            prevBackL = prevBackFull;
                            prevBackR = prevBackFull;
                        }

                        // C) Sol (-halfX) ve Sag (+halfX) yan cepheler: Z=0 merkezli pencere acikligi
                        if (isWindowBand)
                        {
                            const float sideWinHalfZ = 0.56f;
                            pieceCount += SpawnWallSegmentZ(-halfZ, -sideWinHalfZ, -halfX, wy, frontPosts[0], -1, -halfZ, -sideWinHalfZ, prevSideLF >= 0 ? prevSideLF : prevSideLFull, wallLogDiam, out prevSideLF);
                            pieceCount += SpawnWallSegmentZ(+sideWinHalfZ, +halfZ, -halfX, wy, backPosts[0], -1, +halfZ, +sideWinHalfZ, prevSideLB >= 0 ? prevSideLB : prevSideLFull, wallLogDiam, out prevSideLB);
                            pieceCount += SpawnWallSegmentZ(-halfZ, -sideWinHalfZ, +halfX, wy, frontPosts[5], -1, -halfZ, -sideWinHalfZ, prevSideRF >= 0 ? prevSideRF : prevSideRFull, wallLogDiam, out prevSideRF);
                            pieceCount += SpawnWallSegmentZ(+sideWinHalfZ, +halfZ, +halfX, wy, backPosts[5], -1, +halfZ, +sideWinHalfZ, prevSideRB >= 0 ? prevSideRB : prevSideRFull, wallLogDiam, out prevSideRB);
                            prevSideLFull = -1;
                            prevSideRFull = -1;
                        }
                        else
                        {
                            int underSL = prevSideLFull >= 0 ? prevSideLFull : (prevSideLF >= 0 ? prevSideLF : prevSideLB);
                            int underSR = prevSideRFull >= 0 ? prevSideRFull : (prevSideRF >= 0 ? prevSideRF : prevSideRB);
                            pieceCount += SpawnWallSegmentZ(-halfZ, +halfZ, -halfX, wy, frontPosts[0], backPosts[0], -halfZ, +halfZ, underSL, wallLogDiam, out prevSideLFull);
                            pieceCount += SpawnWallSegmentZ(-halfZ, +halfZ, +halfX, wy, frontPosts[5], backPosts[5], -halfZ, +halfZ, underSR, wallLogDiam, out prevSideRFull);
                            prevSideLF = prevSideLFull;
                            prevSideLB = prevSideLFull;
                            prevSideRF = prevSideRFull;
                            prevSideRB = prevSideRFull;
                        }

                        // D) Ic bolme duvarlari (Zemin kat: 3 oda [On Mutfak/Salon, Arka-Sol Yatak Odasi, Arka-Sag Tuvalet/Kiler]; 2. kat: 2 oda)
                        const float intLogDiam = 0.17f;
                        if (story == 0)
                        {
                            if (isInteriorDoorOpen)
                            {
                                // Kapi 1: X in [-2.06..-0.80] (1.26m), Kapi 2: X in [+1.14..+2.40] (1.26m)
                                pieceCount += SpawnWallSegmentX(-halfX, -2.06f, wy, partZ, curFloorJoists[0], prevSideLF >= 0 ? prevSideLF : (prevSideLFull >= 0 ? prevSideLFull : curFloorJoists[0]), floorJoistXs[0], -halfX, prevPartL >= 0 ? prevPartL : prevPartFull, intLogDiam, out prevPartL);
                                pieceCount += SpawnWallSegmentX(-0.80f, +1.14f, wy, partZ, curFloorJoists[2], backPosts[3], 0f, partRoomRightX, prevPartC >= 0 ? prevPartC : prevPartFull, intLogDiam, out prevPartC);
                                pieceCount += SpawnWallSegmentX(+2.40f, +halfX, wy, partZ, curFloorJoists[4], prevSideRF >= 0 ? prevSideRF : (prevSideRFull >= 0 ? prevSideRFull : curFloorJoists[4]), floorJoistXs[4], +halfX, prevPartR >= 0 ? prevPartR : prevPartFull, intLogDiam, out prevPartR);
                                prevPartFull = -1;
                            }
                            else
                            {
                                int underP = prevPartFull >= 0 ? prevPartFull : (prevPartC >= 0 ? prevPartC : prevPartL);
                                pieceCount += SpawnWallSegmentX(-halfX, +halfX, wy, partZ, curFloorJoists[0], curFloorJoists[4], floorJoistXs[0], floorJoistXs[4], underP, intLogDiam, out prevPartFull);
                                prevPartL = prevPartFull;
                                prevPartC = prevPartFull;
                                prevPartR = prevPartFull;
                            }

                            // Yatak Odasi ile Tuvalet/Kiler arasi boyuna duvar (X = +0.72f, Z in [partZ .. +halfZ])
                            int partIntersect = prevPartC >= 0 ? prevPartC : prevPartFull;
                            pieceCount += SpawnWallSegmentZ(partZ, +halfZ, partRoomRightX, wy, backPosts[3], partIntersect >= 0 ? partIntersect : curFloorJoists[2], +halfZ, partZ, prevBackRoomSplit, intLogDiam, out prevBackRoomSplit);
                        }
                        else if (story == 1)
                        {
                            // 2. kat ic bolme duvari (X = -0.72f, ortada 1.26m ic kapi)
                            if (isInteriorDoorOpen)
                            {
                                pieceCount += SpawnWallSegmentZ(-halfZ, -0.63f, upperPartX, wy, frontPosts[2], curFloorJoists[1], -halfZ, -0.63f, prevUpperF >= 0 ? prevUpperF : prevUpperFull, intLogDiam, out prevUpperF);
                                pieceCount += SpawnWallSegmentZ(+0.63f, +halfZ, upperPartX, wy, backPosts[2], curFloorJoists[1], +halfZ, +0.63f, prevUpperB >= 0 ? prevUpperB : prevUpperFull, intLogDiam, out prevUpperB);
                                prevUpperFull = -1;
                            }
                            else
                            {
                                int underU = prevUpperFull >= 0 ? prevUpperFull : (prevUpperF >= 0 ? prevUpperF : prevUpperB);
                                pieceCount += SpawnWallSegmentZ(-halfZ, +halfZ, upperPartX, wy, frontPosts[2], backPosts[2], -halfZ, +halfZ, underU, intLogDiam, out prevUpperFull);
                                prevUpperF = prevUpperFull;
                                prevUpperB = prevUpperFull;
                            }
                        }
                    }
                }

                // E) 2+ katli evlerde gercek ahsap ic merdiven (sag on bolme: gorunur basamakli)
                if (stories >= 2)
                {
                    float stairMidX = 0.5f * (floorJoistXs[3] + floorJoistXs[4]);
                    float stairLeftX = stairMidX - 0.42f;
                    float stairRightX = stairMidX + 0.42f;
                    Vector3 stairBot = new Vector3(stairMidX, 0.34f, -halfZ + 0.65f);
                    Vector3 stairTop = new Vector3(stairMidX, storyH + 0.24f, 0.28f);
                    Vector3 stairVec = stairTop - stairBot;
                    float stairLen = stairVec.Length();
                    float stairPitch = MathF.Atan2(stairVec.Y, stairVec.Z);
                    Quaternion stairRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -stairPitch));
                    Vector3 stairMid = (stairBot + stairTop) * 0.5f;

                    int lStringer = sink.SpawnAnchoredBoxPiece(
                        RigidTimberPieceKind.Beam, species,
                        new Vector3(0.08f, 0.18f, stairLen),
                        ToWorld(stairLeftX, stairMid.Y - 0.05f, stairMid.Z),
                        stairRot, islandId, MaterialIdCatalog.OakWood);
                    int rStringer = sink.SpawnAnchoredBoxPiece(
                        RigidTimberPieceKind.Beam, species,
                        new Vector3(0.08f, 0.18f, stairLen),
                        ToWorld(stairRightX, stairMid.Y - 0.05f, stairMid.Z),
                        stairRot, islandId, MaterialIdCatalog.OakWood);
                    pieceCount += 2;

                    sink.SpawnStructuralBond(groundJoists[3], lStringer, TimberJoineryKind.Pegged, 0.16f, ToWorld(stairLeftX, 0.28f, stairBot.Z), true);
                    sink.SpawnStructuralBond(upperFloorJoists[3], lStringer, TimberJoineryKind.Pegged, 0.16f, ToWorld(stairLeftX, storyH + 0.22f, stairTop.Z), true);
                    sink.SpawnStructuralBond(groundJoists[4], rStringer, TimberJoineryKind.Pegged, 0.16f, ToWorld(stairRightX, 0.28f, stairBot.Z), true);
                    sink.SpawnStructuralBond(upperFloorJoists[4], rStringer, TimberJoineryKind.Pegged, 0.16f, ToWorld(stairRightX, storyH + 0.22f, stairTop.Z), true);

                    const int treadCount = 10;
                    for (int st = 0; st < treadCount; st++)
                    {
                        float t = (st + 0.7f) / treadCount;
                        float ty = stairBot.Y + (stairTop.Y - stairBot.Y) * t;
                        float tz = stairBot.Z + (stairTop.Z - stairBot.Z) * t;
                        int tread = sink.SpawnAnchoredBoxPiece(
                            RigidTimberPieceKind.Beam, species,
                            new Vector3(0.96f, 0.05f, 0.22f),
                            ToWorld(stairMidX, ty, tz),
                            buildingRot, islandId, MaterialIdCatalog.WoodPlank);
                        pieceCount++;
                        sink.SpawnStructuralBond(lStringer, tread, TimberJoineryKind.IronNailed, 0.12f, ToWorld(stairLeftX, ty - 0.02f, tz), true);
                        sink.SpawnStructuralBond(rStringer, tread, TimberJoineryKind.IronNailed, 0.12f, ToWorld(stairRightX, ty - 0.02f, tz), true);
                    }
                }
            }

            // 5) Cati mertekleri (<= 1.65m aralik) + Mahya kirisi (RidgeBeam) + Kalkan duvarlari + Acikliga tam oturan RoofSheathing & RidgeCapBoard
            const float roofPitchRad = CanonicalCarpentrySpec.DefaultRoofPitchDeg * (MathF.PI / 180.0f);
            float cosPitch = MathF.Cos(roofPitchRad);
            float sinPitch = MathF.Sin(roofPitchRad);
            float tanPitch = MathF.Tan(roofPitchRad);
            const float eaveOverhangZ = 0.30f;
            const float rafterDiam = 0.14f;
            const float ridgeBeamDiam = 0.16f;
            float horizRunZ = halfZ + eaveOverhangZ;
            float roofRise = horizRunZ * tanPitch;
            float ridgeY = plateY + roofRise;
            float slopeSpanLen = horizRunZ / cosPitch;
            float ridgeBeamLen = spanX + RoofEaveOverhangXM * 2.0f; // +-(halfX + 0.12m) — 0cm tasma

            int ridgeBeam = sink.SpawnAnchoredCylinderPiece(
                RigidTimberPieceKind.RidgeBeam, species, ridgeBeamLen, ridgeBeamDiam,
                ToWorld(0f, ridgeY, 0f), rotAlongX,
                islandId, MaterialIdCatalog.TreatedTimberBeam);
            pieceCount++;

            // Kapali evlerde uc mertekleri kalkan kutuklerinden (wallLogDiam=0.22m @ +-halfX) 1cm iceri ofsetle -> 0 kesisim!
            float endRafterInsetX = !isOpenPavilion
                ? (wallLogDiam * 0.5f + rafterDiam * 0.5f + 0.01f)
                : 0f;
            Span<float> rafterXs = stackalloc float[joistCount];
            for (int ix = 0; ix < joistCount; ix++)
            {
                float rxCoord = postXs[ix];
                if (!isOpenPavilion)
                {
                    if (ix == 0) rxCoord = -halfX + endRafterInsetX;
                    else if (ix == joistCount - 1) rxCoord = +halfX - endRafterInsetX;
                }
                rafterXs[ix] = rxCoord;
            }

            Span<int> frontRafters = stackalloc int[joistCount];
            Span<int> backRafters = stackalloc int[joistCount];
            Quaternion frontRafterRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f - roofPitchRad));
            Quaternion backRafterRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(MathF.PI * 0.5f - roofPitchRad)));

            for (int ix = 0; ix < joistCount; ix++)
            {
                float lx = rafterXs[ix];
                float midZ = horizRunZ * 0.5f;
                float midY = plateY + roofRise * 0.5f;

                int fRaf = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Rafter, species, slopeSpanLen, rafterDiam,
                    ToWorld(lx, midY, -midZ), frontRafterRot,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                int bRaf = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Rafter, species, slopeSpanLen, rafterDiam,
                    ToWorld(lx, midY, +midZ), backRafterRot,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                frontRafters[ix] = fRaf;
                backRafters[ix] = bRaf;
                pieceCount += 2;

                sink.SpawnStructuralBond(frontPlate, fRaf, TimberJoineryKind.IronNailed, rafterDiam, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPlate, bRaf, TimberJoineryKind.IronNailed, rafterDiam, ToWorld(lx, plateY, +halfZ), true);
                sink.SpawnStructuralBond(fRaf, ridgeBeam, TimberJoineryKind.IronNailed, rafterDiam, ToWorld(lx, ridgeY, 0f), true);
                sink.SpawnStructuralBond(bRaf, ridgeBeam, TimberJoineryKind.IronNailed, rafterDiam, ToWorld(lx, ridgeY, 0f), true);
            }

            // Analitik cati kaplama alt duzlemi: sheathingBottomY(|z|) = ridgeY + (rafterDiam*0.5)/cos(32) - |z|*tan(32)
            float sheathingBottomAtRidgeY = ridgeY + (rafterDiam * 0.5f) / cosPitch;

            // Kapali yapilarda sol (-halfX) ve sag (+halfX) ucgen kalkan duvarlari
            // Her kalkan kutugu ust yuzu y_top <= sheathingBottomY(z_end) - 0.015f ve mahya altina <= ridgeY - ridgeBeamDiam*0.5 - 0.015f kirpilir
            if (!isOpenPavilion)
            {
                float logRadius = wallLogDiam * 0.5f;
                float maxGableCenterY = ridgeY - ridgeBeamDiam * 0.5f - 0.015f - logRadius;
                for (float gy = plateY + 0.18f; gy <= maxGableCenterY; gy += wallCoursePitch)
                {
                    float yTop = gy + logRadius;
                    float maxHalfLenZ = (sheathingBottomAtRidgeY - 0.015f - yTop) / tanPitch;
                    float gableLenZ = MathF.Min(spanZ - 0.08f, maxHalfLenZ * 2.0f);
                    if (gableLenZ < 0.45f) break;

                    float zEnd = gableLenZ * 0.5f;
                    float allowedTopY = sheathingBottomAtRidgeY - zEnd * tanPitch - 0.015f;
                    if (yTop > allowedTopY + 1e-3f)
                    {
                        gableClearanceOk = false;
                        roofContractViolations++;
                        if (roofContractViolations == 1)
                        {
                            EmitRoofContractLog(
                                $"[ROOF-CONTRACT][FAIL] site={siteKey} kind=GableLog row=0 bay=0->0 expectedYTop<={allowedTopY:F3}m actualYTop={yTop:F3}m",
                                isFail: true);
                        }
                    }

                    float halfGableZ = gableLenZ * 0.45f;
                    int leftGable = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Log, species, gableLenZ, wallLogDiam,
                        ToWorld(-halfX, gy, 0f), rotAlongZ,
                        islandId, MaterialIdCatalog.ChinkedLogBlock);
                    sink.SpawnStructuralBond(frontRafters[0], leftGable, TimberJoineryKind.GroovedChannel, wallLogDiam, ToWorld(-halfX, gy, -halfGableZ), isLoadBearingVerticalOrSeat: true);
                    sink.SpawnStructuralBond(backRafters[0], leftGable, TimberJoineryKind.GroovedChannel, wallLogDiam, ToWorld(-halfX, gy, +halfGableZ), isLoadBearingVerticalOrSeat: true);

                    int rightGable = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Log, species, gableLenZ, wallLogDiam,
                        ToWorld(+halfX, gy, 0f), rotAlongZ,
                        islandId, MaterialIdCatalog.ChinkedLogBlock);
                    sink.SpawnStructuralBond(frontRafters[joistCount - 1], rightGable, TimberJoineryKind.GroovedChannel, wallLogDiam, ToWorld(+halfX, gy, -halfGableZ), isLoadBearingVerticalOrSeat: true);
                    sink.SpawnStructuralBond(backRafters[joistCount - 1], rightGable, TimberJoineryKind.GroovedChannel, wallLogDiam, ToWorld(+halfX, gy, +halfGableZ), isLoadBearingVerticalOrSeat: true);
                    pieceCount += 2;
                }
            }

            // Analitik 32.0 deg egimle mertege sifir oturan, her bay'e kirpilmis (8mm derz, 0mm overlap) RoofSheathing tahtalari
            const float roofRowPitch = CanonicalCarpentrySpec.RoofRowPitchM;
            int roofRows = System.Math.Max(2, (int)MathF.Round(slopeSpanLen / roofRowPitch));
            float sheathingLift = rafterDiam * 0.5f + CanonicalPlankThicknessM * 0.5f;
            Quaternion frontRoofPlankRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -roofPitchRad));
            Quaternion backRoofPlankRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, +roofPitchRad));

            for (int side = -1; side <= 1; side += 2)
            {
                Quaternion slopeRot = side < 0 ? frontRoofPlankRot : backRoofPlankRot;
                float upSlopeY = sinPitch;
                float upSlopeZ = -side * cosPitch;
                float normY = cosPitch;
                float normZ = side * sinPitch;

                for (int r = 0; r < roofRows; r++)
                {
                    // Ust sira mahya duzlemine tam oturur, alt siralar 6mm temiz derzle sacaga dogru iner (0 egim kaymasi!)
                    float dAlongSlope = slopeSpanLen - CanonicalPlankWidthM * 0.5f - (roofRows - 1 - r) * roofRowPitch;
                    float sy = plateY + upSlopeY * dAlongSlope + normY * sheathingLift;
                    float sz = side * horizRunZ + upSlopeZ * dAlongSlope + normZ * sheathingLift;

                    bool hasPrevRoofBay = false;
                    int prevRoofBay = -1;
                    float prevRoofMaxX = 0f;
                    checkedRoofRows++;

                    for (int bay = 0; bay < bayCountX; bay++)
                    {
                        float rLeftX = postXs[bay];
                        float rRightX = postXs[bay + 1];
                        ComputeClampedBayPlankInterval(
                            rLeftX,
                            rRightX,
                            isFirstBay: bay == 0,
                            isLastBay: bay == bayCountX - 1,
                            outerOverhangM: RoofEaveOverhangXM,
                            seamGapM: RoofBaySeamGapM,
                            out float rx,
                            out float roofSegLen,
                            out float curMinX,
                            out float curMaxX);

                        if (hasPrevRoofBay)
                        {
                            float gapM = curMinX - prevRoofMaxX;
                            if (gapM < minObservedBayGapM) minObservedBayGapM = gapM;
                            float overlapM = prevRoofMaxX - curMinX;
                            if (overlapM > maxObservedOverlapM) maxObservedOverlapM = overlapM;
                            if (overlapM > 0.002f)
                            {
                                roofContractViolations++;
                                if (roofContractViolations == 1)
                                {
                                    EmitRoofContractLog(
                                        $"[ROOF-CONTRACT][FAIL] site={siteKey} kind=Roof row={side}:{r} bay={prevRoofBay}->{bay} expectedGap>=0.004m actualOverlap={overlapM:F3}m (plankLen={roofSegLen:F2}m baySpan={(rRightX - rLeftX):F2}m)",
                                        isFail: true);
                                }
                            }
                        }
                        hasPrevRoofBay = true;
                        prevRoofBay = bay;
                        prevRoofMaxX = curMaxX;

                        byte roofBoardMat = ((r * 3 + bay) & 3) == 0
                            ? MaterialIdCatalog.OakWood
                            : MaterialIdCatalog.WoodPlank;
                        int roofPlankIdx = sink.SpawnAnchoredBoxPiece(
                            RigidTimberPieceKind.RoofSheathing,
                            species,
                            new Vector3(roofSegLen, CanonicalPlankThicknessM, CanonicalPlankWidthM),
                            ToWorld(rx, sy, sz),
                            slopeRot,
                            islandId,
                            roofBoardMat,
                            visibleNailPairs: 2);
                        pieceCount++;

                        int rafLeft = side < 0 ? frontRafters[bay] : backRafters[bay];
                        int rafRight = side < 0 ? frontRafters[bay + 1] : backRafters[bay + 1];
                        float seatY = sy - normY * (CanonicalPlankThicknessM * 0.5f);
                        float seatZ = sz - normZ * (CanonicalPlankThicknessM * 0.5f);
                        float bLeftX = System.Math.Clamp(rafterXs[bay], curMinX + 0.04f, curMaxX - 0.04f);
                        float bRightX = System.Math.Clamp(rafterXs[bay + 1], curMinX + 0.04f, curMaxX - 0.04f);
                        sink.SpawnStructuralBond(
                            rafLeft, roofPlankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(bLeftX, seatY, seatZ), isLoadBearingVerticalOrSeat: true);
                        sink.SpawnStructuralBond(
                            rafRight, roofPlankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(bRightX, seatY, seatZ), isLoadBearingVerticalOrSeat: true);
                    }
                }
            }

            // Mahya ustunu +-(halfX + 0.12m) boyunca kapatan yatay RidgeCapBoard (0 V-bosluk, 0 overlap)
            float ridgeCapY = ridgeY + cosPitch * (rafterDiam * 0.5f + CanonicalPlankThicknessM) + CanonicalPlankThicknessM * 0.5f + 0.004f;
            {
                bool hasPrevCapBay = false;
                int prevCapBay = -1;
                float prevCapMaxX = 0f;
                for (int bay = 0; bay < bayCountX; bay++)
                {
                    float rLeftX = postXs[bay];
                    float rRightX = postXs[bay + 1];
                    ComputeClampedBayPlankInterval(
                        rLeftX,
                        rRightX,
                        isFirstBay: bay == 0,
                        isLastBay: bay == bayCountX - 1,
                        outerOverhangM: RoofEaveOverhangXM,
                        seamGapM: RoofBaySeamGapM,
                        out float capX,
                        out float capLen,
                        out float capMinX,
                        out float capMaxX);

                    if (hasPrevCapBay)
                    {
                        float gapM = capMinX - prevCapMaxX;
                        if (gapM < minObservedBayGapM) minObservedBayGapM = gapM;
                        float overlapM = prevCapMaxX - capMinX;
                        if (overlapM > maxObservedOverlapM) maxObservedOverlapM = overlapM;
                        if (overlapM > 0.002f)
                        {
                            roofContractViolations++;
                            if (roofContractViolations == 1)
                            {
                                EmitRoofContractLog(
                                    $"[ROOF-CONTRACT][FAIL] site={siteKey} kind=RidgeCap row=0 bay={prevCapBay}->{bay} expectedGap>=0.004m actualOverlap={overlapM:F3}m (plankLen={capLen:F2}m baySpan={(rRightX - rLeftX):F2}m)",
                                    isFail: true);
                            }
                        }
                    }
                    hasPrevCapBay = true;
                    prevCapBay = bay;
                    prevCapMaxX = capMaxX;

                    int capIdx = sink.SpawnAnchoredBoxPiece(
                        RigidTimberPieceKind.RoofSheathing,
                        species,
                        new Vector3(capLen, CanonicalPlankThicknessM, RidgeCapWidthM),
                        ToWorld(capX, ridgeCapY, 0f),
                        buildingRot,
                        islandId,
                        MaterialIdCatalog.OakWood,
                        visibleNailPairs: 2);
                    pieceCount++;

                    float bLeftX = System.Math.Clamp(rafterXs[bay], capMinX + 0.04f, capMaxX - 0.04f);
                    float bRightX = System.Math.Clamp(rafterXs[bay + 1], capMinX + 0.04f, capMaxX - 0.04f);
                    sink.SpawnStructuralBond(
                        ridgeBeam, capIdx, TimberJoineryKind.IronNailed,
                        0.14f, ToWorld(bLeftX, ridgeCapY - CanonicalPlankThicknessM * 0.5f, 0f), isLoadBearingVerticalOrSeat: true);
                    sink.SpawnStructuralBond(
                        ridgeBeam, capIdx, TimberJoineryKind.IronNailed,
                        0.14f, ToWorld(bRightX, ridgeCapY - CanonicalPlankThicknessM * 0.5f, 0f), isLoadBearingVerticalOrSeat: true);
                }
            }

            if (roofContractViolations == 0)
            {
                float reportedMinGap = minObservedBayGapM == float.MaxValue ? 0f : minObservedBayGapM;
                EmitRoofContractLog(
                    $"[ROOF-CONTRACT][PASS] site={siteKey} archetype={site.Archetype} floorRows={checkedFloorRows} roofRows={checkedRoofRows} minBayGap={reportedMinGap:F3}m maxOverlap={maxObservedOverlapM:F3}m gableClear={(gableClearanceOk ? "OK" : "FAIL")} ridgeLen={ridgeBeamLen:F2}m",
                    isFail: false);
            }

            int floorRef = primaryFloorPlankIdx >= 0 ? primaryFloorPlankIdx : frontPosts[0];
            bool isPalaceSite = IsMultiChunkPalaceSite(in site);
            record = new SpawnedSiteRecord
            {
                SiteKey = siteKey,
                ChunkX = site.ChunkX,
                ChunkZ = site.ChunkZ,
                WorldCenterX = site.WorldCenterX,
                WorldCenterZ = site.WorldCenterZ,
                IslandId = islandId,
                FixturesSpawned = spawnFixtures || isWellOrFountain,
                IsPalaceSite = isPalaceSite,
                PalaceDedupeKey = isPalaceSite ? ComputePalaceDedupeKey(in site) : 0UL,
                PrimaryFloorPieceIdx = floorRef,
                FrontPost0Idx = frontPosts[0],
                FrontPost2Idx = joistCount > 2 ? frontPosts[2] : frontPosts[0],
                FrontPostLastIdx = frontPosts[joistCount - 1],
                BackPost2Idx = joistCount > 2 ? backPosts[2] : backPosts[0]
            };

            // 6) Kapi, Camli Pencere ve Cok Odali Ic Mekan Mobilyalari (yalin kuyu/cesmelerde konulmaz; Faz M2 <= 48m)
            if (spawnFixtures && !isWellOrFountain)
            {
                SpawnBuildingInteriorFixtures(in site, in record, sink);
            }

            return pieceCount;
        }

        private static void SpawnBuildingInteriorFixtures(
            in UnifiedSettlementSiteSpec site,
            in SpawnedSiteRecord rec,
            ISettlementPhysicalSink sink)
        {
            bool isOpenPavilion = IsOpenPavilionArchetype(site.Archetype);
            bool isWellOrFountain = site.Archetype is UnifiedSettlementArchetype.VillageWell
                or UnifiedSettlementArchetype.CityFountain;
            if (isWellOrFountain)
            {
                return;
            }

            byte stories = isOpenPavilion ? (byte)1 : ResolveStoryCount(in site);
            float storyH = isOpenPavilion ? 2.45f : StoryHeightMeters;
            float spanX = isOpenPavilion
                ? System.Math.Clamp(site.FootprintHalfExtentX * 2.0f, 3.2f, 3.6f)
                : System.Math.Clamp(MathF.Max(6.4f, site.FootprintHalfExtentX * 2.0f), 6.4f, 7.2f);
            float spanZ = isOpenPavilion
                ? System.Math.Clamp(site.FootprintHalfExtentZ * 2.0f, 2.6f, 3.2f)
                : System.Math.Clamp(MathF.Max(5.2f, site.FootprintHalfExtentZ * 2.0f), 5.2f, 5.8f);
            float halfX = spanX * 0.5f;
            float halfZ = spanZ * 0.5f;
            const float partZ = 0.35f;
            const float upperPartX = -0.72f;

            float yawRad = site.YawDegrees * (MathF.PI / 180.0f);
            Quaternion buildingRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawRad);
            Vector3 origin = new Vector3(site.WorldCenterX, site.WorldBaseY, site.WorldCenterZ);
            Vector3 ToWorld(float lx, float ly, float lz)
                => origin + Vector3.Transform(new Vector3(lx, ly, lz), buildingRot);

            ulong siteKey = rec.SiteKey;
            int islandId = rec.IslandId;
            float floorTopY = 0.22f + 0.09f + CanonicalPlankThicknessM;
            int floorRef = rec.PrimaryFloorPieceIdx;

            if (!isOpenPavilion)
            {
                // On dis giris kapisi + 2 ic oda kapisi (tam açıklik merkezinde, pivot iceride duzeltilir)
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.HingedWoodDoor,
                    ToWorld(0f, floorTopY, -halfZ), site.YawDegrees, rec.FrontPost2Idx));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.HingedWoodDoor,
                    ToWorld(-1.43f, floorTopY, partZ), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.HingedWoodDoor,
                    ToWorld(+1.77f, floorTopY, partZ), site.YawDegrees, floorRef));

                // Kursun camli pencereler (her aciklik merkezinde)
                for (int st = 0; st < stories; st++)
                {
                    float winY = st * storyH + 1.13f;
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.WindowShutter,
                        ToWorld(0f, winY, +halfZ), site.YawDegrees + 180f, rec.BackPost2Idx));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.WindowShutter,
                        ToWorld(-halfX, winY, 0f), site.YawDegrees - 90f, rec.FrontPost0Idx));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.WindowShutter,
                        ToWorld(+halfX, winY, 0f), site.YawDegrees + 90f, rec.FrontPostLastIdx));
                    if (st >= 1)
                    {
                        sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                            siteKey, islandId, TimberInteriorCraftKind.WindowShutter,
                            ToWorld(0f, winY, -halfZ), site.YawDegrees, rec.FrontPost2Idx));
                    }
                }

                // Oda 1 — On Salon & Mutfak (Z < partZ)
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.HearthPotAndDryingPole,
                    ToWorld(-halfX + 0.95f, floorTopY, -halfZ + 0.95f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.FirewoodDryingRack,
                    ToWorld(-halfX + 0.65f, floorTopY, -0.35f), site.YawDegrees + 90f, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.TableAndBench,
                    ToWorld(-0.95f, floorTopY, -0.75f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.WovenRugAndHideMat,
                    ToWorld(+0.10f, floorTopY, -0.85f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.WallTorchSconce,
                    ToWorld(-halfX + 0.25f, floorTopY + 1.55f, -1.25f), site.YawDegrees + 90f, rec.FrontPost0Idx));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.WeaponRack,
                    ToWorld(+0.15f, floorTopY + 1.30f, partZ - 0.16f), site.YawDegrees + 180f, floorRef));

                // Oda 2 — Arka Sol Yatak Odasi (X < partRoomRightX, Z > partZ)
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.BedFrame,
                    ToWorld(-halfX + 1.15f, floorTopY, +halfZ - 0.90f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.WovenRugAndHideMat,
                    ToWorld(-1.40f, floorTopY, +1.35f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.StorageChest,
                    ToWorld(+0.10f, floorTopY, +halfZ - 0.65f), site.YawDegrees + 180f, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.OilTallowLamp,
                    ToWorld(-0.35f, floorTopY, +halfZ - 0.65f), site.YawDegrees, floorRef));

                // Oda 3 — Arka Sag Tuvalet/Lavabo & Kiler (X > partRoomRightX, Z > partZ)
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.RootCellarTrapdoor,
                    ToWorld(+halfX - 0.85f, floorTopY, +halfZ - 0.80f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.RainWaterBarrel,
                    ToWorld(+halfX - 0.60f, floorTopY, +1.05f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.MortarMixingTrough,
                    ToWorld(+1.25f, floorTopY, +halfZ - 0.72f), site.YawDegrees, floorRef));
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.PantryShelfAndJars,
                    ToWorld(+1.05f, floorTopY, +1.10f), site.YawDegrees + 90f, floorRef));

                // 2+ katli evlerde ust kat kapisi + 2 ust oda mobilyalari
                if (stories >= 2)
                {
                    float floor2TopY = storyH + 0.22f + 0.09f + CanonicalPlankThicknessM;
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.HingedWoodDoor,
                        ToWorld(upperPartX, floor2TopY, 0f), site.YawDegrees + 90f, rec.FrontPost2Idx));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.BedFrame,
                        ToWorld(-halfX + 1.15f, floor2TopY, +halfZ - 0.90f), site.YawDegrees, floorRef));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.StorageChest,
                        ToWorld(-halfX + 0.95f, floor2TopY, -halfZ + 0.85f), site.YawDegrees, floorRef));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.TableAndBench,
                        ToWorld(+0.65f, floor2TopY, +halfZ - 1.05f), site.YawDegrees, floorRef));
                    sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                        siteKey, islandId, TimberInteriorCraftKind.WallTorchSconce,
                        ToWorld(-halfX + 0.25f, floor2TopY + 1.55f, 0f), site.YawDegrees + 90f, rec.FrontPost0Idx));
                }
            }
            else
            {
                // MarketStall icin basit sandik tezgahi
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.StorageChest,
                    ToWorld(0f, floorTopY, 0.25f), site.YawDegrees, floorRef));
            }
        }
    }
}
