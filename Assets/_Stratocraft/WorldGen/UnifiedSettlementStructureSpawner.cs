#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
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

        public const float CanonicalPlankWidthM = 0.24f;
        public const float CanonicalPlankThicknessM = 0.045f;
        public const float CanonicalPlankLengthM = 2.20f;
        public const float MaxStructuralJoistSpacingM = 1.85f;
        public const float StoryHeightMeters = 2.85f;
        public const float PostEmbedDepthMeters = 0.85f;

        private readonly HashSet<ulong> _spawnedSiteKeys = new HashSet<ulong>();

        public int SpawnedSiteCount => _spawnedSiteKeys.Count;

        public void ClearSpawnedSites() => _spawnedSiteKeys.Clear();

        public bool IsSiteSpawned(ulong siteKey) => _spawnedSiteKeys.Contains(siteKey);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong ComputeSiteKey(in UnifiedSettlementSiteSpec site)
        {
            uint ux = unchecked((uint)(site.ChunkX + 32768));
            uint uz = unchecked((uint)(site.ChunkZ + 32768));
            return ((ulong)ux << 40) | ((ulong)uz << 16) | ((ulong)(site.DeterministicSeed & 0xFFFFu));
        }

        /// <summary>
        /// Odak noktasina (oyuncu/kamera) gore gorunur yerlesim binalarini senkronize eder (idempotent):
        /// - dist &lt;= lod0RadiusMeters (varsayilan 96m): Gercek fiziksel RigidStructurePiece + etkilesimli mobilyalar uretir.
        /// - lod0RadiusMeters &lt; dist &lt;= lod2RadiusMeters: Agir parca uretmeden hafif LOD1/LOD2 siluet kaydi yazar.
        /// </summary>
        public int SyncVisibleSettlements(
            ISettlementPhysicalSink sink,
            Vector3 focusPos,
            List<SettlementHorizonLodEntry>? outDistantHorizonEntries = null,
            float lod0RadiusMeters = Lod0PhysicalRadiusMeters,
            float lod2RadiusMeters = Lod2HorizonRadiusMeters)
        {
            if (sink == null)
            {
                return 0;
            }

            outDistantHorizonEntries?.Clear();

            float scanRadius = outDistantHorizonEntries != null
                ? MathF.Max(lod0RadiusMeters, lod2RadiusMeters)
                : lod0RadiusMeters;
            int chunkRadius = System.Math.Clamp((int)MathF.Ceiling(scanRadius / 16.0f), 1, 36);
            int focusCx = (int)MathF.Floor(focusPos.X / 16.0f);
            int focusCz = (int)MathF.Floor(focusPos.Z / 16.0f);
            float lod0Sq = lod0RadiusMeters * lod0RadiusMeters;
            float lod1Sq = Lod1HorizonRadiusMeters * Lod1HorizonRadiusMeters;
            float lod2Sq = lod2RadiusMeters * lod2RadiusMeters;

            int newlySpawned = 0;
            Span<UnifiedSettlementSiteSpec> sites = stackalloc UnifiedSettlementSiteSpec[SettlementLayoutSystem.MaxSitesPerChunk];

            for (int cz = focusCz - chunkRadius; cz <= focusCz + chunkRadius; cz++)
            {
                for (int cx = focusCx - chunkRadius; cx <= focusCx + chunkRadius; cx++)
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
                        ulong siteKey = ComputeSiteKey(in site);

                        if (distSq <= lod0Sq)
                        {
                            if (_spawnedSiteKeys.Add(siteKey))
                            {
                                SpawnPhysicalBuilding(in site, siteKey, sink);
                                newlySpawned++;
                            }
                        }
                        else if (outDistantHorizonEntries != null && distSq <= lod2Sq)
                        {
                            byte stories = ResolveStoryCount(in site);
                            byte lodBand = distSq <= lod1Sq ? (byte)1 : (byte)2;
                            float hx = MathF.Max(2.8f, site.FootprintHalfExtentX);
                            float hz = MathF.Max(2.2f, site.FootprintHalfExtentZ);
                            float totalH = stories * StoryHeightMeters + 1.8f;
                            outDistantHorizonEntries.Add(new SettlementHorizonLodEntry(
                                siteKey,
                                site.Archetype,
                                site.Tier,
                                new Vector3(site.WorldCenterX, site.WorldBaseY + totalH * 0.5f, site.WorldCenterZ),
                                new Vector3(hx, totalH * 0.5f, hz),
                                site.YawDegrees,
                                stories,
                                lodBand));
                        }
                    }
                }
            }

            if (newlySpawned > 0)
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

            int count = SpawnPhysicalBuilding(in site, siteKey, sink);
            sink.RebuildIslandEquilibrium();
            return count;
        }

        private static bool IsNonBuildingWallArchetype(UnifiedSettlementArchetype archetype)
            => archetype is UnifiedSettlementArchetype.CityWallSegment
                or UnifiedSettlementArchetype.CityCurtainWallSegment;

        private static byte ResolveStoryCount(in UnifiedSettlementSiteSpec site)
        {
            if (site.StoryCount > 0)
            {
                return (byte)System.Math.Clamp((int)site.StoryCount, 1, 3);
            }
            return (byte)System.Math.Clamp(SettlementLayoutSystem.GetSiteStoryCount(in site), 1, 3);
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
            ISettlementPhysicalSink sink)
        {
            int islandId = sink.AllocateStructureIslandId();
            TimberWoodSpecies species = ResolveSpecies(in site);
            byte stories = ResolveStoryCount(in site);

            // Insan olcekli kompakt fiziksel parsel (genislik ~6.4m -> 5 kiris @ 1.60m <= 1.85m, derinlik ~4.4m -> 2x2.20m kalas)
            float spanX = System.Math.Clamp(site.FootprintHalfExtentX * 2.0f, 4.4f, 6.4f);
            float spanZ = System.Math.Clamp(site.FootprintHalfExtentZ * 2.0f, 3.8f, 4.4f);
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

            // 1) Kiriş & Direk araligi KESINLIKLE <= 1.85m (ornek: 6.4m / 4 = 1.60m -> 5 kiris!)
            int bayCountX = System.Math.Max(2, (int)MathF.Ceiling(spanX / MaxStructuralJoistSpacingM));
            float bayStepX = spanX / bayCountX;
            int joistCount = bayCountX + 1;

            float totalWallH = stories * StoryHeightMeters;
            float postLength = totalWallH + PostEmbedDepthMeters;
            float postCenterY = (totalWallH - PostEmbedDepthMeters) * 0.5f;

            Span<int> frontPosts = stackalloc int[joistCount];
            Span<int> backPosts = stackalloc int[joistCount];
            int pieceCount = 0;

            // 2) Gomulu tasiyici direkler (SoilEmbedProfile ile koke bagli; kalaslarda Flags |= 2 ASLA yok!)
            for (int ix = 0; ix < joistCount; ix++)
            {
                float lx = -halfX + ix * bayStepX;
                frontPosts[ix] = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Post, species, postLength, 0.22f,
                    ToWorld(lx, postCenterY, -halfZ), buildingRot,
                    islandId, MaterialIdCatalog.OakWood,
                    postEmbedDepthM: PostEmbedDepthMeters, hasStoneCollar: true);
                backPosts[ix] = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Post, species, postLength, 0.22f,
                    ToWorld(lx, postCenterY, +halfZ), buildingRot,
                    islandId, MaterialIdCatalog.OakWood,
                    postEmbedDepthM: PostEmbedDepthMeters, hasStoneCollar: true);
                pieceCount += 2;
            }

            // 3) Kat zemin kirisleri (<= 1.85m aralik) + 0.24x0.045x2.20m tekil TimberPlank dosemeleri + 3B civiler
            int primaryFloorPlankIdx = -1;
            Span<int> storyJoists = stackalloc int[joistCount];

            for (int story = 0; story < stories; story++)
            {
                float joistY = story * StoryHeightMeters + 0.22f;
                for (int ix = 0; ix < joistCount; ix++)
                {
                    float lx = -halfX + ix * bayStepX;
                    int joistIdx = sink.SpawnAnchoredCylinderPiece(
                        RigidTimberPieceKind.Beam, species, spanZ + 0.16f, 0.18f,
                        ToWorld(lx, joistY, 0f), rotAlongZ,
                        islandId, MaterialIdCatalog.TreatedTimberBeam);
                    storyJoists[ix] = joistIdx;
                    pieceCount++;

                    // Kiriş -> gomulu on/arka direk (LoadBearingVerticalOrSeat)
                    sink.SpawnStructuralBond(
                        frontPosts[ix], joistIdx, TimberJoineryKind.SideMortisePegged,
                        0.18f, ToWorld(lx, joistY, -halfZ), isLoadBearingVerticalOrSeat: true);
                    sink.SpawnStructuralBond(
                        backPosts[ix], joistIdx, TimberJoineryKind.SideMortisePegged,
                        0.18f, ToWorld(lx, joistY, +halfZ), isLoadBearingVerticalOrSeat: true);
                }

                // 0.24 x 0.045 x 2.20 m tekil zemin kalaslari (her aciklikta iki kirise simetrik oturur, 0 Flags |= 2!)
                float plankY = joistY + 0.09f + CanonicalPlankThicknessM * 0.5f;
                int plankRowsZ = System.Math.Max(1, (int)MathF.Floor(spanZ / (CanonicalPlankWidthM + 0.004f)));
                float zStart = -halfZ + CanonicalPlankWidthM * 0.5f;

                for (int rz = 0; rz < plankRowsZ; rz++)
                {
                    float pz = zStart + rz * (CanonicalPlankWidthM + 0.004f);
                    if (pz > halfZ - CanonicalPlankWidthM * 0.35f) break;

                    for (int bay = 0; bay < bayCountX; bay++)
                    {
                        float jLeftX = -halfX + bay * bayStepX;
                        float jRightX = jLeftX + bayStepX;
                        float px = (jLeftX + jRightX) * 0.5f;
                        int plankIdx = sink.SpawnAnchoredBoxPiece(
                            RigidTimberPieceKind.Plank,
                            species,
                            new Vector3(CanonicalPlankLengthM, CanonicalPlankThicknessM, CanonicalPlankWidthM),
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

                        // Kalas yalnizca altindaki sol & sag zemin kirislerine LoadBearingVerticalOrSeat ile baglanir!
                        sink.SpawnStructuralBond(
                            storyJoists[bay], plankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(jLeftX, joistY + 0.09f, pz), isLoadBearingVerticalOrSeat: true);
                        sink.SpawnStructuralBond(
                            storyJoists[bay + 1], plankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(jRightX, joistY + 0.09f, pz), isLoadBearingVerticalOrSeat: true);
                    }
                }
            }

            // 4) Ust duvar yatay hatil kirisleri (on ve arka cephe) + kapi bosluklu cevre kutukleri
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
                float lx = -halfX + ix * bayStepX;
                sink.SpawnStructuralBond(frontPosts[ix], frontPlate, TimberJoineryKind.SaddleNotch, 0.18f, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPosts[ix], backPlate, TimberJoineryKind.SaddleNotch, 0.18f, ToWorld(lx, plateY, +halfZ), true);

                // Cati dis itme kuvvetini (Outward Thrust) karsilayan gercek gergi kirisi (TieBeam)
                int tieBeam = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.TieBeam, species, spanZ + 0.12f, 0.16f,
                    ToWorld(lx, plateY, 0f), rotAlongZ,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                pieceCount++;
                sink.SpawnStructuralBond(frontPlate, tieBeam, TimberJoineryKind.Dovetail, 0.16f, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPlate, tieBeam, TimberJoineryKind.Dovetail, 0.16f, ToWorld(lx, plateY, +halfZ), true);
            }

            // Yan duvar yatay kutukleri (sol/sag cephede 4 sira)
            for (int row = 0; row < 4; row++)
            {
                float wy = 0.55f + row * 0.55f;
                if (wy >= plateY - 0.25f) break;
                int leftLog = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Log, species, spanZ, 0.18f,
                    ToWorld(-halfX, wy, 0f), rotAlongZ,
                    islandId, MaterialIdCatalog.OakWood);
                int rightLog = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Log, species, spanZ, 0.18f,
                    ToWorld(+halfX, wy, 0f), rotAlongZ,
                    islandId, MaterialIdCatalog.OakWood);
                pieceCount += 2;
                sink.SpawnStructuralBond(frontPosts[0], leftLog, TimberJoineryKind.GroovedChannel, 0.16f, ToWorld(-halfX, wy, -halfZ), true);
                sink.SpawnStructuralBond(backPosts[0], leftLog, TimberJoineryKind.GroovedChannel, 0.16f, ToWorld(-halfX, wy, +halfZ), true);
                sink.SpawnStructuralBond(frontPosts[joistCount - 1], rightLog, TimberJoineryKind.GroovedChannel, 0.16f, ToWorld(+halfX, wy, -halfZ), true);
                sink.SpawnStructuralBond(backPosts[joistCount - 1], rightLog, TimberJoineryKind.GroovedChannel, 0.16f, ToWorld(+halfX, wy, +halfZ), true);
            }

            // 5) Cati mertekleri (<= 1.85m aralik) + Mahya kirisi (RidgeBeam) + 0.24x0.045x2.20m RoofSheathing tahtalari
            const float roofPitchRad = 32.0f * (MathF.PI / 180.0f);
            float roofRise = (halfZ + 0.30f) * MathF.Tan(roofPitchRad);
            float ridgeY = plateY + roofRise;
            float rafterLen = MathF.Sqrt((halfZ + 0.35f) * (halfZ + 0.35f) + roofRise * roofRise);

            int ridgeBeam = sink.SpawnAnchoredCylinderPiece(
                RigidTimberPieceKind.RidgeBeam, species, spanX + 0.40f, 0.16f,
                ToWorld(0f, ridgeY, 0f), rotAlongX,
                islandId, MaterialIdCatalog.TreatedTimberBeam);
            pieceCount++;

            Span<int> frontRafters = stackalloc int[joistCount];
            Span<int> backRafters = stackalloc int[joistCount];
            Quaternion frontRafterRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f - roofPitchRad));
            Quaternion backRafterRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(MathF.PI * 0.5f - roofPitchRad)));

            for (int ix = 0; ix < joistCount; ix++)
            {
                float lx = -halfX + ix * bayStepX;
                float midZ = (halfZ + 0.15f) * 0.5f;
                float midY = plateY + roofRise * 0.5f;

                int fRaf = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Rafter, species, rafterLen, 0.14f,
                    ToWorld(lx, midY, -midZ), frontRafterRot,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                int bRaf = sink.SpawnAnchoredCylinderPiece(
                    RigidTimberPieceKind.Rafter, species, rafterLen, 0.14f,
                    ToWorld(lx, midY, +midZ), backRafterRot,
                    islandId, MaterialIdCatalog.TreatedTimberBeam);
                frontRafters[ix] = fRaf;
                backRafters[ix] = bRaf;
                pieceCount += 2;

                sink.SpawnStructuralBond(frontPlate, fRaf, TimberJoineryKind.IronNailed, 0.14f, ToWorld(lx, plateY, -halfZ), true);
                sink.SpawnStructuralBond(backPlate, bRaf, TimberJoineryKind.IronNailed, 0.14f, ToWorld(lx, plateY, +halfZ), true);
                sink.SpawnStructuralBond(fRaf, ridgeBeam, TimberJoineryKind.IronNailed, 0.14f, ToWorld(lx, ridgeY, 0f), true);
                sink.SpawnStructuralBond(bRaf, ridgeBeam, TimberJoineryKind.IronNailed, 0.14f, ToWorld(lx, ridgeY, 0f), true);
            }

            // 0.24 x 0.045 x 2.20 m tekil RoofSheathing cati kaplama tahtalari (on & arka egim, iki mertege simetrik)
            int roofRows = System.Math.Max(2, (int)MathF.Floor(rafterLen / (CanonicalPlankWidthM + 0.004f)));
            Quaternion frontRoofPlankRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, -roofPitchRad));
            Quaternion backRoofPlankRot = LocalRot(Quaternion.CreateFromAxisAngle(Vector3.UnitX, +roofPitchRad));

            for (int side = -1; side <= 1; side += 2)
            {
                Quaternion slopeRot = side < 0 ? frontRoofPlankRot : backRoofPlankRot;
                for (int r = 0; r < roofRows; r++)
                {
                    float t = (r + 0.5f) / roofRows;
                    float sz = side * ((halfZ + 0.25f) * (1.0f - t));
                    float sy = plateY + roofRise * t + 0.09f;

                    for (int bay = 0; bay < bayCountX; bay++)
                    {
                        float rLeftX = -halfX + bay * bayStepX;
                        float rRightX = rLeftX + bayStepX;
                        float rx = (rLeftX + rRightX) * 0.5f;
                        int roofPlankIdx = sink.SpawnAnchoredBoxPiece(
                            RigidTimberPieceKind.RoofSheathing,
                            species,
                            new Vector3(CanonicalPlankLengthM, CanonicalPlankThicknessM, CanonicalPlankWidthM),
                            ToWorld(rx, sy, sz),
                            slopeRot,
                            islandId,
                            MaterialIdCatalog.RoofClayTile,
                            visibleNailPairs: 2);
                        pieceCount++;

                        int rafLeft = side < 0 ? frontRafters[bay] : backRafters[bay];
                        int rafRight = side < 0 ? frontRafters[bay + 1] : backRafters[bay + 1];
                        sink.SpawnStructuralBond(
                            rafLeft, roofPlankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(rLeftX, sy - 0.03f, sz), isLoadBearingVerticalOrSeat: true);
                        sink.SpawnStructuralBond(
                            rafRight, roofPlankIdx, TimberJoineryKind.IronNailed,
                            0.12f, ToWorld(rRightX, sy - 0.03f, sz), isLoadBearingVerticalOrSeat: true);
                    }
                }
            }

            // 6) Etkilesimli ic mekan mobilyalari & zanaat istasyonlari (Stage1TimberInteriorController)
            float floorTopY = 0.22f + 0.09f + CanonicalPlankThicknessM;
            int floorRef = primaryFloorPlankIdx >= 0 ? primaryFloorPlankIdx : frontPosts[0];

            // On cephe menteseli ahsap kapi (HingedDoor)
            sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                siteKey, islandId, TimberInteriorCraftKind.HingedWoodDoor,
                ToWorld(0f, floorTopY, -halfZ), site.YawDegrees, frontPosts[0]));

            // Ic mekan mobilyalari: Yatak, Sandik, Masa/Bank, Duvar Mesalesi
            sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                siteKey, islandId, TimberInteriorCraftKind.BedFrame,
                ToWorld(-halfX + 1.05f, floorTopY, halfZ - 0.95f), site.YawDegrees, floorRef));

            sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                siteKey, islandId, TimberInteriorCraftKind.StorageChest,
                ToWorld(halfX - 0.95f, floorTopY, halfZ - 0.85f), site.YawDegrees + 180f, floorRef));

            sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                siteKey, islandId, TimberInteriorCraftKind.TableAndBench,
                ToWorld(0.15f, floorTopY, 0.25f), site.YawDegrees, floorRef));

            sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                siteKey, islandId, TimberInteriorCraftKind.WallTorchSconce,
                ToWorld(-halfX + 0.25f, floorTopY + 1.55f, 0f), site.YawDegrees + 90f, frontPosts[0]));

            if (site.Archetype is UnifiedSettlementArchetype.CarpenterWorkshop
                or UnifiedSettlementArchetype.BlacksmithForge
                or UnifiedSettlementArchetype.VillageHouse
                or UnifiedSettlementArchetype.VillageHouseLogForest)
            {
                sink.SpawnInteriorFixture(new SettlementFixtureSpawnSpec(
                    siteKey, islandId, TimberInteriorCraftKind.MortarMixingTrough,
                    ToWorld(halfX - 1.05f, floorTopY, -halfZ + 0.95f), site.YawDegrees, floorRef));
            }

            return pieceCount;
        }
    }
}
