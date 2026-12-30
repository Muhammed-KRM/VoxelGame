#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Stratocraft.Character
{
    /// <summary>
    /// 5N1K Alan A (Adim A.5): 1800'ler buharli/mekanik yuksek kat santiye istasyonlari.
    /// Modern elektronik/bilgisayar yoktur; tum istasyonlar klan 3 yonlu IsSiegeable kuralina tabidir.
    /// </summary>
    public enum HighRiseStationKind : byte
    {
        TowerCrane = 0,
        ConcretePumpOrHoist = 1,
        SiteHoistElevator = 2
    }

    public struct HighRiseStationRecord
    {
        public uint StationId;
        public HighRiseStationKind Kind;
        public Vector3 Position;
        public float YawRad;
        public float HeightM;
        public float BoomRadiusM;
        public bool IsSiegeable;
        public bool IsAnchored;
        public bool RailIntact;
        public uint LinkedIslandId;
    }

    /// <summary>
    /// 5N1K Alan A (Adim A.5 &amp; A.8b): Kule Vinc (4x4m, 28m bom, 80m, 4.5 m/s, 1500 kg, >=18m kot farki),
    /// Pistonlu Beton Pompasi (3.2x2.4x2.8m, 75m, 120 L/dk), Halatli Santiye Asansoru (2x1.8x2.4m, 80m, 4.0 m/s,
    /// 2 oyuncu + 400 kg, serbest dusus terminal 42 m/s %8 hava direnci) ve Buharli Kaya Delici (148) yonetimi.
    /// </summary>
    public sealed class Stage1HighRiseLogisticsController
    {
        public const int SteamRockDrillItemKindId = 148;
        public const int FallbackPickaxeItemKindId = 2;
        public const int FallbackResonanceStaffItemKindId = 120;
        public const float FallbackDrillSpeedMultiplier = 0.35f;

        // TowerCrane (buharli kule palanga vinci)
        public const float TowerCraneFootprintM = 4.0f;
        public const float TowerCraneBoomRadiusM = 28.0f;
        public const float TowerCraneMaxHeightM = 80.0f;
        public const float TowerCraneLiftSpeedMps = 4.5f;
        public const float TowerCraneMaxLoadKg = 1500.0f;
        public const float TowerCraneMinBoomVerticalClearanceM = 18.0f;

        // ConcretePumpOrHoist (pistonlu mekanik beton pompasi / alternatif kova asansoru)
        public const float ConcretePumpWidthM = 3.2f;
        public const float ConcretePumpDepthM = 2.4f;
        public const float ConcretePumpHeightM = 2.8f;
        public const float ConcretePumpMaxReachM = 75.0f;
        public const float ConcretePumpFlowRateLpm = 120.0f;
        public const float BucketHoistSpeedMps = 3.5f;

        // SiteHoistElevator (halatli santiye asansoru)
        public const float SiteHoistWidthM = 2.0f;
        public const float SiteHoistDepthM = 1.8f;
        public const float SiteHoistHeightM = 2.4f;
        public const float SiteHoistMaxHeightM = 80.0f;
        public const float SiteHoistSpeedMps = 4.0f;
        public const int SiteHoistMaxPlayers = 2;
        public const float SiteHoistMaxCargoKg = 400.0f;

        public const float GravityMps2 = 9.81f;
        public const float SiteHoistTerminalSpeedMps = 42.0f;
        public const float SiteHoistAirDrag01 = 0.08f;

        public const int HighRiseLogisticsRequiredMinStoryIndex = 4; // 5. kat ve uzeri

        private readonly List<HighRiseStationRecord> _stations = new(8);
        private uint _nextStationId = 1u;

        public IReadOnlyList<HighRiseStationRecord> Stations => _stations;

        public static bool CanPlaceTowerCraneAt(
            ReadOnlySpan<HighRiseStationRecord> existing,
            Vector3 newPos,
            float newBoomY,
            float newBoomRadiusM = TowerCraneBoomRadiusM)
        {
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].Kind != HighRiseStationKind.TowerCrane) continue;
                float dx = newPos.X - existing[i].Position.X;
                float dz = newPos.Z - existing[i].Position.Z;
                float distXZ = MathF.Sqrt(dx * dx + dz * dz);
                float existingBoomY = existing[i].Position.Y + existing[i].HeightM;
                if (distXZ < newBoomRadiusM + existing[i].BoomRadiusM &&
                    MathF.Abs(newBoomY - existingBoomY) < TowerCraneMinBoomVerticalClearanceM)
                {
                    return false;
                }
            }
            return true;
        }

        public bool TryPlaceStation(
            HighRiseStationKind kind,
            Vector3 position,
            float heightM,
            uint linkedIslandId,
            bool isSiegeable,
            out uint stationId,
            out string feedback)
        {
            stationId = 0u;
            float maxH = kind switch
            {
                HighRiseStationKind.TowerCrane => TowerCraneMaxHeightM,
                HighRiseStationKind.ConcretePumpOrHoist => ConcretePumpMaxReachM,
                _ => SiteHoistMaxHeightM
            };
            float clampedH = Math.Clamp(heightM, 2.0f, maxH);

            if (kind == HighRiseStationKind.TowerCrane)
            {
                float newBoomY = position.Y + clampedH;
                for (int i = 0; i < _stations.Count; i++)
                {
                    HighRiseStationRecord ex = _stations[i];
                    if (ex.Kind != HighRiseStationKind.TowerCrane) continue;
                    float dx = position.X - ex.Position.X;
                    float dz = position.Z - ex.Position.Z;
                    float distXZ = MathF.Sqrt(dx * dx + dz * dz);
                    float exBoomY = ex.Position.Y + ex.HeightM;
                    if (distXZ < TowerCraneBoomRadiusM + ex.BoomRadiusM &&
                        MathF.Abs(newBoomY - exBoomY) < TowerCraneMinBoomVerticalClearanceM)
                    {
                        feedback = "Kilit: Vinç Bom Çakışması! Yüksekliği en az 18 m kademelendir veya uzaklaştır.";
                        return false;
                    }
                }
            }

            stationId = _nextStationId++;
            _stations.Add(new HighRiseStationRecord
            {
                StationId = stationId,
                Kind = kind,
                Position = position,
                YawRad = 0f,
                HeightM = clampedH,
                BoomRadiusM = kind == HighRiseStationKind.TowerCrane ? TowerCraneBoomRadiusM : 0f,
                IsSiegeable = isSiegeable,
                IsAnchored = true,
                RailIntact = true,
                LinkedIslandId = linkedIslandId
            });

            feedback = kind switch
            {
                HighRiseStationKind.TowerCrane => $"Kule Vinç Aktif ({clampedH:0}/{TowerCraneMaxHeightM:0} m)",
                HighRiseStationKind.ConcretePumpOrHoist => "Beton Pompası Aktif (120 L/dk)",
                _ => $"Şantiye Asansörü Aktif ({clampedH:0}/{SiteHoistMaxHeightM:0} m)"
            };
            return true;
        }

        public bool CanPourConcreteAtStory(int storyIndex, bool isCreativeMode, Vector3 worldPos)
        {
            if (isCreativeMode || storyIndex < HighRiseLogisticsRequiredMinStoryIndex) return true;
            for (int i = 0; i < _stations.Count; i++)
            {
                HighRiseStationRecord s = _stations[i];
                if (!s.IsAnchored) continue;
                if (s.Kind == HighRiseStationKind.TowerCrane)
                {
                    float dx = worldPos.X - s.Position.X;
                    float dz = worldPos.Z - s.Position.Z;
                    if (dx * dx + dz * dz <= s.BoomRadiusM * s.BoomRadiusM && s.HeightM >= storyIndex * 2.95f)
                        return true;
                }
                else if (s.Kind == HighRiseStationKind.ConcretePumpOrHoist)
                {
                    float dx = worldPos.X - s.Position.X;
                    float dz = worldPos.Z - s.Position.Z;
                    if (dx * dx + dz * dz <= 10.0f * 10.0f && s.HeightM >= storyIndex * 2.95f)
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A.5: Asansor rayi koptugunda serbest dusus carpma hizi (%8 hava surtunmesi, 42 m/s terminal tavan).
        /// </summary>
        public static void ComputeSiteHoistFreeFall(
            float dropHeightM,
            out float impactSpeedMps,
            out float equivalentFallHeightM)
        {
            float h = MathF.Max(0f, dropHeightM);
            float vRaw = MathF.Sqrt(2.0f * GravityMps2 * h * (1.0f - SiteHoistAirDrag01));
            impactSpeedMps = MathF.Min(SiteHoistTerminalSpeedMps, vRaw);
            equivalentFallHeightM = 0.5f * impactSpeedMps * impactSpeedMps / GravityMps2;
        }

        /// <summary>
        /// A.5: Buharli kaya delici (148) yoksa kazma (2) + rezonans sikistirma asasi (120) ile 0.35x hiz.
        /// </summary>
        public static float ResolveRockDrillSpeedMultiplier(bool hasSteamRockDrill, bool hasPickaxe, bool hasResonanceStaff)
        {
            if (hasSteamRockDrill) return 1.0f;
            if (hasPickaxe && hasResonanceStaff) return FallbackDrillSpeedMultiplier;
            return 0f;
        }

        /// <summary>
        /// A.8b: 5. kat ve uzeri acik doseme kenari gecici emniyet korkulugu degerlendirmesi.
        /// </summary>
        public static bool EvaluateHighRiseEdgeSafety(
            int storyIndex,
            bool hasPerimeterWall,
            bool hasParapet,
            bool hasTempGuardrail,
            out float upwindExposure01,
            out string softHint)
        {
            if (storyIndex < HighRiseLogisticsRequiredMinStoryIndex || hasPerimeterWall || hasParapet)
            {
                upwindExposure01 = hasPerimeterWall || hasParapet ? 0.10f : 1.0f;
                softHint = string.Empty;
                return true;
            }
            if (hasTempGuardrail)
            {
                upwindExposure01 = 0.25f;
                softHint = "Emniyet Korkuluğu Aktif (Düşme Koruması)";
                return true;
            }
            upwindExposure01 = 1.0f;
            softHint = $"Kenar Koruması Yok ({storyIndex * 2.95f:0} m)! Geçici korkuluk kur veya [Ctrl] çömel!";
            return false;
        }

        public void Clear()
        {
            _stations.Clear();
            _nextStationId = 1u;
        }
    }
}
