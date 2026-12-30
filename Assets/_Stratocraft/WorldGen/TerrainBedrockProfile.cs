#nullable enable
using System;
using System.Numerics;

namespace Stratocraft.WorldGen
{
    /// <summary>
    /// 5N1K Alan A (Adim A.1): Yuksek yapi tasiyici sistem turu.
    /// </summary>
    public enum StructuralSystemKind : byte
    {
        RcMomentFrame = 0,
        SteelBracedFrame = 1,
        CompositeCoreOutrigger = 2
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.6): Bolgesel anakaya derinlik biyom sinifi.
    /// </summary>
    public enum TerrainBedrockBiome : byte
    {
        DefaultPlain = 0,
        Mountainous = 1,
        AlluvialPlain = 2
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.1 &amp; A.6): Kat ve kademeye gore bosluksuz temel &amp; kazik spesifikasyonu.
    /// Tum kademelerde: PitDepthM = GrobetonM + RaftThicknessM + BasementStoryCount * StoryHeightM - SubasmanExposedM.
    /// </summary>
    public readonly struct FoundationTierSpec
    {
        public readonly byte Tier;
        public readonly StructuralSystemKind SystemKind;
        public readonly int StoryCount;
        public readonly int BasementStoryCount;
        public readonly int PodiumStories;
        public readonly float GrobetonThicknessM;
        public readonly float RaftThicknessM;
        public readonly float SubasmanTotalHeightM;
        public readonly float SubasmanExposedM;
        public readonly float PitDepthM;
        public readonly bool RequiresBoredPiles;
        public readonly bool RequiresRockSockets;
        public readonly float PileLengthM;
        public readonly float RockSocketDiameterM;
        public readonly float RockSocketEmbedM;
        public readonly float RockSocketCapacityKn;
        public readonly byte OutriggerInterval;
        public readonly float MinFootprintDimM;
        public readonly float EffectiveAboveGroundHeightM;
        public readonly float SlendernessRatio;
        public readonly bool IsSlendernessBlocked;

        public FoundationTierSpec(
            byte tier,
            StructuralSystemKind systemKind,
            int storyCount,
            int basementStoryCount,
            int podiumStories,
            float grobetonThicknessM,
            float raftThicknessM,
            float subasmanTotalHeightM,
            float subasmanExposedM,
            float pitDepthM,
            bool requiresBoredPiles,
            bool requiresRockSockets,
            float pileLengthM,
            float rockSocketDiameterM,
            float rockSocketEmbedM,
            float rockSocketCapacityKn,
            byte outriggerInterval,
            float minFootprintDimM,
            float effectiveAboveGroundHeightM,
            float slendernessRatio,
            bool isSlendernessBlocked)
        {
            Tier = tier;
            SystemKind = systemKind;
            StoryCount = storyCount;
            BasementStoryCount = basementStoryCount;
            PodiumStories = podiumStories;
            GrobetonThicknessM = grobetonThicknessM;
            RaftThicknessM = raftThicknessM;
            SubasmanTotalHeightM = subasmanTotalHeightM;
            SubasmanExposedM = subasmanExposedM;
            PitDepthM = pitDepthM;
            RequiresBoredPiles = requiresBoredPiles;
            RequiresRockSockets = requiresRockSockets;
            PileLengthM = pileLengthM;
            RockSocketDiameterM = rockSocketDiameterM;
            RockSocketEmbedM = rockSocketEmbedM;
            RockSocketCapacityKn = rockSocketCapacityKn;
            OutriggerInterval = outriggerInterval;
            MinFootprintDimM = minFootprintDimM;
            EffectiveAboveGroundHeightM = effectiveAboveGroundHeightM;
            SlendernessRatio = slendernessRatio;
            IsSlendernessBlocked = isSlendernessBlocked;
        }
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.3b): Dis hafriyat yigini kaydi.
    /// SiteMaterialPileKind.SpoilPile = 7 (64 kapasite)'den tamamen ayri, sinirsiz gercek hacimli (float VolumeM3) yigindir.
    /// Sihirli 1:10 sikistirma uygulanmaz; SpoilSwellFactor = 1.25f kullanilir.
    /// </summary>
    public struct ExcavationSpoilPile
    {
        public Vector3 Position;
        public float VolumeM3;
        public float DistanceFromRimM;
        public byte MaterialId;
        public bool IsRimOverloadRisk => DistanceFromRimM < TerrainBedrockProfile.SpoilMinRimClearanceM &&
                                         VolumeM3 >= TerrainBedrockProfile.SpoilRimRiskMinVolumeM3;
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.1, A.3b, A.6, A.7, A.9): Bolgesel anakaya derinlik profili,
    /// bosluksuz T1..T4 temel kademeleri, fore kazik / anakaya soketi ve ruzgar-denge kirisi hesaplari.
    /// 0-GC, Unity + .NET 10 ortak derlenebilir.
    /// </summary>
    public static class TerrainBedrockProfile
    {
        public const float DefaultBedrockDepthM = 12.0f;
        public const float MountainBedrockDepthM = 6.0f;
        public const float AlluvialBedrockDepthM = 18.0f;

        public const float GrobetonThicknessM = 0.10f;
        public const float StoryHeightM = 2.95f;
        public const float SubasmanExposedT1M = 0.40f;
        public const float SubasmanTotalT1M = 1.10f;
        public const float MaxSlendernessRatio = 8.0f;
        public const int MaxSupportedStories = 24;
        public const int OutriggerFixedInterval = 4;

        public const float RockSocketDiameterM = 0.60f;
        public const float RockSocketMinEmbedM = 1.50f;
        public const float RockSocketCapacityKn = 2400.0f;
        public const float RockSocketCapacityN = RockSocketCapacityKn * 1000.0f;

        public const float TntVoxelExcavationRadiusSoilM = 3.80f;
        public const float TntVoxelExcavationRadiusRockM = 2.80f;
        public const int TntMaxMergedExcavationPiles = 12;
        public const float SpoilSwellFactor = 1.25f;
        public const float SpoilMinRimClearanceM = 2.00f;
        public const float SpoilRimRiskMinVolumeM3 = 6.00f;
        public const float SpoilRimSlopeRiskMultiplier = 1.25f;

        public const float BackfillShoringUnlockRatio = 0.50f;
        public const float PitExcavationGateRatio = 0.90f;
        public const float PitCornerToleranceM = 0.50f;
        public const float MaxAllowedTerrainSlopeDiffM = 4.00f;
        public const float RetainingWallSlopeThresholdM = StoryHeightM;

        public const float SlopeSloughOpenRisk01 = 0.90f;
        public const float SlopeSloughCloseRisk01 = 0.82f;
        public const float SlopeSloughCooldownSec = 12.0f;
        public const int SlopeSloughMaxConsecutive = 3;
        public const float SlopeSloughMinWallHeightM = 3.0f;
        public const float SlopeSloughSideSlotOffsetM = 0.90f;
        public const float SlopeSloughPlayerPushM = 1.20f;
        public const float SlopeSloughPlayerDamage = 6.0f;

        public const int HighRiseSafetyGuardrailMinStoryIndex = 4; // 5. kat ve uzeri
        public const float HighRiseSafetyGuardrailHeightM = 1.00f;
        public const float HighRiseSafetyGuardrailExposure01 = 0.25f;

        public const float AirDensityKgPerM3 = 1.225f;
        public const float WindDragCoeff = 1.25f;
        public const float WindPowerLawExponent = 0.30f;

        public static float SampleBedrockDepthM(TerrainBedrockBiome biome) => biome switch
        {
            TerrainBedrockBiome.Mountainous => MountainBedrockDepthM,
            TerrainBedrockBiome.AlluvialPlain => AlluvialBedrockDepthM,
            _ => DefaultBedrockDepthM
        };

        /// <summary>
        /// Deterministik dunya koordinati bazli anakaya derinlik orneklemesi.
        /// </summary>
        public static float SampleBedrockDepthM(float wx, float wz)
        {
            // Deterministik bolge hash'i: genis olcekli jeolojik havzalar (128m hucre)
            int rx = (int)MathF.Floor(wx / 128.0f);
            int rz = (int)MathF.Floor(wz / 128.0f);
            unchecked
            {
                uint h = (uint)(rx * 73856093) ^ (uint)(rz * 19349663) ^ 0xA511E9B3u;
                h ^= h >> 16;
                h *= 0x7FEB352Du;
                h ^= h >> 15;
                uint bucket = h % 3u;
                return bucket switch
                {
                    1u => MountainBedrockDepthM,
                    2u => AlluvialBedrockDepthM,
                    _ => DefaultBedrockDepthM
                };
            }
        }

        /// <summary>
        /// A.1 &amp; A.6: 1..24 kat icin tek tutarli temel derinligi, bodrum sayisi, anakaya siniri ve narinlik hesabi.
        /// PitDepthM = Grobeton + Raft + BasementStoryCount * 2.95 - SubasmanExposed (T1'de 0.10 + 0.50 + 0.70 = 1.30m).
        /// </summary>
        public static FoundationTierSpec ComputeFoundationTierSpec(
            int storyCount,
            StructuralSystemKind requestedSystem = StructuralSystemKind.RcMomentFrame,
            float minFootprintDimM = 6.40f,
            float bedrockDepthM = DefaultBedrockDepthM)
        {
            int s = Math.Clamp(storyCount, 1, MaxSupportedStories);
            float safeBedrock = MathF.Max(1.30f, bedrockDepthM);
            byte tier;
            int basements;
            float raftM;
            float subasmanTotalM;
            float subasmanExpM;
            bool reqPiles = false;
            bool reqSockets = false;
            byte outriggerInt = 0;
            StructuralSystemKind effSystem = s >= 9 ? StructuralSystemKind.CompositeCoreOutrigger : requestedSystem;

            if (s <= 2)
            {
                tier = 1;
                basements = 0;
                raftM = 0.50f;
                subasmanTotalM = SubasmanTotalT1M;
                subasmanExpM = SubasmanExposedT1M;
            }
            else if (s <= 4)
            {
                tier = 2;
                basements = 1;
                raftM = 0.70f;
                subasmanExpM = 0.40f;
                subasmanTotalM = StoryHeightM;
            }
            else if (s <= 8)
            {
                tier = 3;
                basements = s <= 6 ? 1 : 2;
                raftM = 0.75f;
                subasmanExpM = 0.35f;
                subasmanTotalM = StoryHeightM;
                reqPiles = true;
            }
            else
            {
                tier = 4;
                basements = s <= 14 ? 2 : (s <= 19 ? 3 : 4);
                raftM = 0.80f;
                subasmanExpM = 0.25f;
                subasmanTotalM = StoryHeightM;
                reqSockets = true;
                outriggerInt = OutriggerFixedInterval;
            }

            // Bosluksuz PitDepthM formulu:
            // T1 (B=0): Grobeton (0.10) + Raft (0.50) + (SubasmanTotal 1.10 - SubasmanExp 0.40) = 1.30m
            // T2..T4 (B>=1): Grobeton (0.10) + Raft + B * 2.95 - SubasmanExp
            float pitDepthM = basements == 0
                ? GrobetonThicknessM + raftM + (subasmanTotalM - subasmanExpM)
                : GrobetonThicknessM + raftM + basements * StoryHeightM - subasmanExpM;

            int podiumStories = 0;
            if (pitDepthM > safeBedrock && basements > 0)
            {
                int fittingBasements = basements;
                while (fittingBasements > 0)
                {
                    float candPit = GrobetonThicknessM + raftM + fittingBasements * StoryHeightM - subasmanExpM;
                    if (candPit <= safeBedrock) break;
                    fittingBasements--;
                }
                podiumStories = basements - fittingBasements;
                basements = fittingBasements;
                pitDepthM = MathF.Min(pitDepthM, safeBedrock);
            }

            float pileLenM = 0f;
            if (reqPiles)
            {
                pileLenM = Math.Clamp(4.0f + (s - 5) * 1.0f, 4.0f, 8.0f);
            }
            else if (reqSockets)
            {
                pileLenM = MathF.Max(0f, safeBedrock - pitDepthM) + RockSocketMinEmbedM;
            }

            float effAboveM = (s + podiumStories) * StoryHeightM;
            float slenderness = effAboveM / MathF.Max(0.1f, minFootprintDimM);
            bool blocked = slenderness > MaxSlendernessRatio;

            return new FoundationTierSpec(
                tier: tier,
                systemKind: effSystem,
                storyCount: s,
                basementStoryCount: basements,
                podiumStories: podiumStories,
                grobetonThicknessM: GrobetonThicknessM,
                raftThicknessM: raftM,
                subasmanTotalHeightM: subasmanTotalM,
                subasmanExposedM: subasmanExpM,
                pitDepthM: pitDepthM,
                requiresBoredPiles: reqPiles,
                requiresRockSockets: reqSockets,
                pileLengthM: pileLenM,
                rockSocketDiameterM: reqSockets ? RockSocketDiameterM : 0f,
                rockSocketEmbedM: reqSockets ? RockSocketMinEmbedM : 0f,
                rockSocketCapacityKn: reqSockets ? RockSocketCapacityKn : 0f,
                outriggerInterval: outriggerInt,
                minFootprintDimM: minFootprintDimM,
                effectiveAboveGroundHeightM: effAboveM,
                slendernessRatio: slenderness,
                isSlendernessBlocked: blocked);
        }

        public static float ComputePileLengthM(in FoundationTierSpec tier, float bedrockDepthM)
        {
            if (tier.RequiresBoredPiles)
            {
                return Math.Clamp(4.0f + (tier.StoryCount - 5) * 1.0f, 4.0f, 8.0f);
            }
            if (tier.RequiresRockSockets)
            {
                return MathF.Max(0f, bedrockDepthM - tier.PitDepthM) + RockSocketMinEmbedM;
            }
            return 0f;
        }

        public static float ComputeCoreAnchorMomentNm(int rockSocketCount, float halfBaseWidthAlongWindM)
        {
            if (rockSocketCount <= 0 || halfBaseWidthAlongWindM <= 0f) return 0f;
            return rockSocketCount * RockSocketCapacityN * halfBaseWidthAlongWindM;
        }

        public static int ComputePlannedOutriggerCount(int storyCount)
        {
            if (storyCount < 9) return 0;
            return Math.Max(0, (storyCount - 1) / OutriggerFixedInterval);
        }

        public static bool IsOutriggerStory(int storyCount, int storyNumberOneBased)
            => storyCount >= 9 && storyNumberOneBased > 0 && storyNumberOneBased < storyCount && (storyNumberOneBased % OutriggerFixedInterval) == 0;

        public static float ComputeSwellVolumeM3(float inSituVolumeM3)
            => MathF.Max(0f, inSituVolumeM3) * SpoilSwellFactor;

        public static int ComputeDynamicCollapseCascadeLimit(int islandMaxStories)
            => Math.Clamp(islandMaxStories, 4, MaxSupportedStories);

        public static float ComputeBeaufortWind10mMps(int beaufort) => beaufort switch
        {
            <= 5 => 8.0f,
            6 => 12.0f,
            7 => 15.0f,
            8 => 17.2f,
            9 => 21.0f,
            10 => 25.0f,
            11 => 29.0f,
            _ => 33.0f
        };

        /// <summary>
        /// A.9: z^0.30 ruzgar profili, denge kirisi orani ve anakaya soketi ankraj momenti ile devrilme kontrolu.
        /// </summary>
        public static void EvaluateHighRiseWindOverturn(
            int storyCount,
            float groundWind10mMps,
            float buildingWidthPerpToWindM,
            float halfBaseWidthAlongWindM,
            float totalAnchoredMassKg,
            int rockSocketCount,
            int plannedOutriggers,
            int intactOutriggers,
            out float windMomentTotalNm,
            out float effectiveWindMomentNm,
            out float resistMomentNm,
            out bool outriggerWarning,
            out bool mustOverturn)
        {
            float mWindTotal = 0f;
            float w = MathF.Max(0.5f, buildingWidthPerpToWindM);
            for (int s = 0; s < storyCount; s++)
            {
                float zM = (s + 0.5f) * StoryHeightM;
                float vZ = groundWind10mMps * MathF.Pow(MathF.Max(10.0f, zM) / 10.0f, WindPowerLawExponent);
                float facadeArea = w * StoryHeightM;
                float fWindN = 0.5f * AirDensityKgPerM3 * WindDragCoeff * facadeArea * vZ * vZ;
                mWindTotal += fWindN * zM;
            }

            float r = plannedOutriggers > 0 ? Math.Clamp((float)intactOutriggers / plannedOutriggers, 0f, 1f) : 1.0f;
            float outriggerBonusNm = plannedOutriggers > 0 ? mWindTotal * 0.28f * r : 0f;
            float coreAnchorNm = ComputeCoreAnchorMomentNm(rockSocketCount, halfBaseWidthAlongWindM);
            resistMomentNm = totalAnchoredMassKg * 9.81f * MathF.Max(0.1f, halfBaseWidthAlongWindM) + coreAnchorNm + outriggerBonusNm;
            windMomentTotalNm = mWindTotal;

            if (r >= 0.50f)
            {
                effectiveWindMomentNm = mWindTotal * (1.0f + (1.0f - r) * 0.60f);
                outriggerWarning = false;
                mustOverturn = effectiveWindMomentNm > resistMomentNm;
            }
            else if (r >= 0.35f)
            {
                effectiveWindMomentNm = mWindTotal * 1.45f;
                outriggerWarning = true;
                mustOverturn = effectiveWindMomentNm > resistMomentNm;
            }
            else
            {
                effectiveWindMomentNm = float.PositiveInfinity;
                outriggerWarning = true;
                mustOverturn = true;
            }
        }

        /// <summary>
        /// A.7: Perde / subasman altinda her 0.50m aralikta ardisik bosluk >= 1.60m veya toplam bosluk >= %60 kontrolu.
        /// </summary>
        public static bool IsStemWallSegmentUndermined(ReadOnlySpan<bool> hasSupportAt050mStep)
        {
            if (hasSupportAt050mStep.Length == 0) return true;
            int totalVoid = 0;
            int consecVoid = 0;
            int maxConsecVoid = 0;
            for (int i = 0; i < hasSupportAt050mStep.Length; i++)
            {
                if (!hasSupportAt050mStep[i])
                {
                    totalVoid++;
                    consecVoid++;
                    if (consecVoid > maxConsecVoid) maxConsecVoid = consecVoid;
                }
                else
                {
                    consecVoid = 0;
                }
            }
            float consecVoidM = maxConsecVoid * 0.50f;
            float voidRatio = (float)totalVoid / hasSupportAt050mStep.Length;
            return consecVoidM >= 1.60f - 1e-4f || voidRatio >= 0.60f - 1e-4f;
        }
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.2, A.3, A.4, A.7): 1.0m voksel sutun haritasi (24x24 = 576 hucre),
    /// olay bazli guncelleme, %90 kazi kapisi + 0.50m kose toleransi, %90/%82 sev kaymasi histerezisi
    /// ve >= %50 geri dolgu iksa sokum kilidi.
    /// </summary>
    public sealed class FoundationPitColumnTracker
    {
        public readonly int OriginWx;
        public readonly int OriginWz;
        public readonly int WidthCols;
        public readonly int DepthCols;
        public readonly float BaseGroundY;
        public readonly float TargetPitDepthM;

        private readonly float[] _initialTopY;
        private readonly float[] _currentTopY;
        private readonly float[] _colExcavatedM;
        private readonly bool[] _inFootprint;
        private readonly bool[] _isExteriorCorner;

        private float _requiredM3;
        private float _excavatedM3;
        private float _maxColDepthM;

        // Sev kaymasi histerezisi (A.4)
        private bool _sloughActive;
        private int _consecSloughs;
        private float _nextSloughAllowedSec;

        public float RequiredM3 => _requiredM3;
        public float ExcavatedM3 => _excavatedM3;
        public float MaxColumnDepthM => _maxColDepthM;
        public float ExcavationRatio01 => _requiredM3 <= 0.01f ? 1.0f : Math.Clamp(_excavatedM3 / _requiredM3, 0f, 1.5f);
        public bool IsSloughActive => _sloughActive;
        public int ConsecutiveSloughCount => _consecSloughs;
        public float BackfillRatio01 { get; set; }
        public int ColumnCount => WidthCols * DepthCols;

        public FoundationPitColumnTracker(
            int originWx,
            int originWz,
            int widthCols,
            int depthCols,
            float baseGroundY,
            float targetPitDepthM)
        {
            OriginWx = originWx;
            OriginWz = originWz;
            WidthCols = Math.Max(1, widthCols);
            DepthCols = Math.Max(1, depthCols);
            BaseGroundY = baseGroundY;
            TargetPitDepthM = MathF.Max(0.10f, targetPitDepthM);

            int n = WidthCols * DepthCols;
            _initialTopY = new float[n];
            _currentTopY = new float[n];
            _colExcavatedM = new float[n];
            _inFootprint = new bool[n];
            _isExteriorCorner = new bool[n];

            for (int i = 0; i < n; i++)
            {
                _initialTopY[i] = baseGroundY;
                _currentTopY[i] = baseGroundY;
                _inFootprint[i] = true;
            }
            MarkPerimeterCornersDefault();
            RecomputeTotals();
        }

        private void MarkPerimeterCornersDefault()
        {
            SetExteriorCorner(0, 0, true);
            SetExteriorCorner(WidthCols - 1, 0, true);
            SetExteriorCorner(0, DepthCols - 1, true);
            SetExteriorCorner(WidthCols - 1, DepthCols - 1, true);
        }

        public void SetCellInFootprint(int lx, int lz, bool active)
        {
            if ((uint)lx >= (uint)WidthCols || (uint)lz >= (uint)DepthCols) return;
            _inFootprint[lz * WidthCols + lx] = active;
        }

        public void SetExteriorCorner(int lx, int lz, bool isCorner)
        {
            if ((uint)lx >= (uint)WidthCols || (uint)lz >= (uint)DepthCols) return;
            _isExteriorCorner[lz * WidthCols + lx] = isCorner;
        }

        public void InitializeColumnY(int lx, int lz, float topTerrainY)
        {
            if ((uint)lx >= (uint)WidthCols || (uint)lz >= (uint)DepthCols) return;
            int idx = lz * WidthCols + lx;
            _initialTopY[idx] = topTerrainY;
            _currentTopY[idx] = topTerrainY;
        }

        public void RecomputeTotals()
        {
            float req = 0f;
            float exc = 0f;
            float maxD = 0f;
            float targetFloorY = BaseGroundY - TargetPitDepthM;
            int n = _currentTopY.Length;
            for (int i = 0; i < n; i++)
            {
                if (!_inFootprint[i]) { _colExcavatedM[i] = 0f; continue; }
                float colReq = MathF.Max(0f, _initialTopY[i] - targetFloorY);
                float colExc = MathF.Max(0f, _initialTopY[i] - _currentTopY[i]);
                _colExcavatedM[i] = colExc;
                req += colReq;
                exc += MathF.Min(colExc, colReq);
                if (colExc > maxD) maxD = colExc;
            }
            _requiredM3 = req;
            _excavatedM3 = exc;
            _maxColDepthM = maxD;
        }

        /// <summary>
        /// Olay bazli tek sutun guncellemesi (tum harita taranmaz!).
        /// </summary>
        public bool OnTerrainVoxelChanged(int wx, int wz, float newTopTerrainY)
        {
            int lx = wx - OriginWx;
            int lz = wz - OriginWz;
            if ((uint)lx >= (uint)WidthCols || (uint)lz >= (uint)DepthCols) return false;
            int idx = lz * WidthCols + lx;
            if (!_inFootprint[idx]) return false;

            float targetFloorY = BaseGroundY - TargetPitDepthM;
            float oldReq = MathF.Max(0f, _initialTopY[idx] - targetFloorY);
            float oldExc = MathF.Min(_colExcavatedM[idx], oldReq);
            _currentTopY[idx] = newTopTerrainY;
            float newRawExc = MathF.Max(0f, _initialTopY[idx] - newTopTerrainY);
            _colExcavatedM[idx] = newRawExc;
            float newExc = MathF.Min(newRawExc, oldReq);

            _excavatedM3 = MathF.Max(0f, _excavatedM3 + (newExc - oldExc));
            if (newRawExc > _maxColDepthM) _maxColDepthM = newRawExc;
            return true;
        }

        public bool IsFoundationPitGateSatisfied(out bool hasOverDigWarning, out float overDigM)
        {
            bool ratioOk = _requiredM3 <= 0.01f || (_excavatedM3 / _requiredM3) >= TerrainBedrockProfile.PitExcavationGateRatio;
            bool cornersOk = true;
            float minDepthNeeded = TargetPitDepthM - TerrainBedrockProfile.PitCornerToleranceM;
            for (int i = 0; i < _isExteriorCorner.Length; i++)
            {
                if (_isExteriorCorner[i] && _inFootprint[i] && _colExcavatedM[i] < minDepthNeeded)
                {
                    cornersOk = false;
                    break;
                }
            }
            overDigM = MathF.Max(0f, _maxColDepthM - (TargetPitDepthM + TerrainBedrockProfile.PitCornerToleranceM));
            hasOverDigWarning = overDigM > 0f;
            return ratioOk && cornersOk;
        }

        /// <summary>
        /// A.4: %90 acilis / %82 kapanis histerezisi, 12s cooldown ve en fazla 3 ardisik dokuntu.
        /// </summary>
        public bool EvaluateSlopeSloughStep(
            float risk01,
            bool hasShoring270,
            bool isSolidRock,
            float currentTimeSec,
            out bool spawnedDirtClod,
            out float sideSlotOffsetM,
            out float clodVolumeM3)
        {
            spawnedDirtClod = false;
            sideSlotOffsetM = 0f;
            clodVolumeM3 = 0f;
            if (isSolidRock)
            {
                _sloughActive = false;
                _consecSloughs = 0;
                return false;
            }

            if (!_sloughActive && risk01 >= TerrainBedrockProfile.SlopeSloughOpenRisk01)
            {
                _sloughActive = true;
            }
            else if (_sloughActive && risk01 <= TerrainBedrockProfile.SlopeSloughCloseRisk01)
            {
                _sloughActive = false;
                _consecSloughs = 0;
            }

            if (_sloughActive && !hasShoring270 &&
                currentTimeSec >= _nextSloughAllowedSec &&
                _consecSloughs < TerrainBedrockProfile.SlopeSloughMaxConsecutive)
            {
                spawnedDirtClod = true;
                sideSlotOffsetM = TerrainBedrockProfile.SlopeSloughSideSlotOffsetM;
                clodVolumeM3 = 0.50f;
                _consecSloughs++;
                _nextSloughAllowedSec = currentTimeSec + TerrainBedrockProfile.SlopeSloughCooldownSec;
                return true;
            }
            return _sloughActive;
        }

        /// <summary>
        /// A.7: Geri dolgu >= %50 oldugunda iksa panelleri %100 iadeyle sokulebilir (dongusel kilit kirildi).
        /// Herhangi bir LooseDirtClod (10) veya arazi topragi kabul edilir.
        /// </summary>
        public bool CanRemoveShoringPanel(out float refundRatio)
        {
            if (BackfillRatio01 >= TerrainBedrockProfile.BackfillShoringUnlockRatio)
            {
                refundRatio = 1.00f;
                return true;
            }
            refundRatio = 0f;
            return false;
        }
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.10): Hayatta kalma modunda gercekten odenen donati sayaci.
    /// Cift iade acigini engeller; yaratici mod damgasi TUTULMAZ!
    /// </summary>
    public sealed class PaidSurvivalRebarLedger
    {
        public readonly int[] PaidSurvivalRebarByStory;

        public PaidSurvivalRebarLedger(int maxStories = TerrainBedrockProfile.MaxSupportedStories)
        {
            PaidSurvivalRebarByStory = new int[Math.Max(1, maxStories)];
        }

        public void OnSurvivalRebarPlaced(int story, bool isCreativeMode)
        {
            if (isCreativeMode) return;
            if ((uint)story < (uint)PaidSurvivalRebarByStory.Length)
            {
                PaidSurvivalRebarByStory[story]++;
            }
        }

        public void OnRebarRemovedOrDestroyed(int story)
        {
            if ((uint)story < (uint)PaidSurvivalRebarByStory.Length && PaidSurvivalRebarByStory[story] > 0)
            {
                PaidSurvivalRebarByStory[story]--;
            }
        }

        /// <summary>
        /// Plan kucultulurken (orn. 12 -> 2) yalnizca odenmis ve hala planda olan donatilarin %70'ini (asagi yuvarlayarak) iade eder.
        /// </summary>
        public int ConsumeShrinkRefund(int newStoryCount, int oldStoryCount)
        {
            int from = Math.Max(0, newStoryCount);
            int to = Math.Min(oldStoryCount, PaidSurvivalRebarByStory.Length);
            int totalRefund = 0;
            for (int s = from; s < to; s++)
            {
                int paid = PaidSurvivalRebarByStory[s];
                if (paid > 0)
                {
                    totalRefund += (int)MathF.Floor(paid * 0.70f);
                    PaidSurvivalRebarByStory[s] = 0;
                }
            }
            return totalRefund;
        }
    }
}
