#nullable enable
using System;
using System.IO;
using System.Numerics;
using System.Text;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;

namespace Stratocraft.Inventory.Systems
{
    /// <summary>
    /// [T] Zihin Insa Menusundeki fiziksel yapi fikirleri (Paket 2 — Faz 2.3, Faz 2.4, Paket 4B &amp; Kutuk Yapilari).
    /// Bu menuden secim yapmak dunyaya hazir prefab KOYMAZ; oyuncunun yere elleriyle dizdigi
    /// gercek 3B parca kumesini dogrulayip islevsel istasyon veya yapi olarak muhurler.
    /// </summary>
    public enum MindStructureBlueprintId : byte
    {
        Campfire = 0,          // Kamp Atesi
        CharcoalPit = 1,       // Odun Komuru Ocagi
        BloomeryFurnace = 2,   // Ilkel Izabe Firini (Bloomery)
        WoodenWheelbarrow = 3, // Ahsap El Arabasi
        Windmill = 4,          // Fiziksel Yel Degirmeni (Paket 4B Faz 4B.5)
        LogWall = 5,           // Kütük Duvar
        LogPalisade = 6,       // Kütük Çit
        LogBeam = 7,           // Kütük Kiriş
        LogCabin = 8           // Kütük Kulübe
    }

    /// <summary>
    /// Kesilmis 2m agac kutugunun (FallenTreeLog) [R] tusuyla degistirilen 3B yerlestirme yonelimi.
    /// </summary>
    public enum LogPlacementOrientation : byte
    {
        HorizontalWall = 0,   // Yatay Duvar Kütüğü (Horizontal Wall Log)
        VerticalPalisade = 1, // Dikey Çit Kazığı (Vertical Palisade Stake)
        OverheadBeam = 2      // Üst Çatı Kirişi (Overhead Roof Beam)
    }

    /// <summary>
    /// Saf C# kume dogrulayicisinin Unity bagimsiz calismasini saglayan dogal parca sinifi.
    /// </summary>
    public enum LooseBuildPartKind : byte
    {
        None = 0,
        LeafPile = 1,
        PlantFiber = 2,
        Stick = 3,
        SplitFirewood = 4,
        RoughStoneChunk = 5,
        LooseDirtClod = 6,
        ClayLump = 7,
        SandPile = 8,
        WoodenWheel = 9,
        ClayTuyerePipe = 10,
        LeatherBellows = 11,
        ClayCruciblePot = 12,
        CharcoalChunk = 13,
        RoastedOreChunk = 14,
        CrushedOrePowder = 15,
        IronBloomSponge = 16,
        WindmillSailPanel = 17,
        FallenTreeLog = 18
    }

    /// <summary>
    /// Dunyaya serbest yerlestirilmis tek bir fiziksel parcanin matematiksel nokta bulutu temsili.
    /// </summary>
    public struct LoosePartPoint
    {
        public int InstanceId;
        public LooseBuildPartKind Kind;
        public Vector3 Position;
        public Quaternion Rotation;
        public PhysicalItemShapeDna ShapeDna;
        public uint BoundStationId;
    }

    /// <summary>
    /// Esnek nokta bulutu (Point-Cloud Cluster) dogrulama ciktisi.
    /// </summary>
    public struct MindValidationResult
    {
        public bool IsValid;
        public MindStructureBlueprintId Blueprint;
        public Vector3 ClusterCenter;
        public float ClusterBaseY;
        public float BonusEfficiency01;
        public int MatchedPartCount;
        public bool HasStoneRing;
        public int CavityCellCount;
        public float SmeltingCapacityMultiplier;
        public float MaxTempC;
        public bool LeakDetected;
        public Vector3 LeakPointWorld;
        public string FeedbackMessage;
    }

    /// <summary>
    /// Faz 2.3 (Asama 3.3): Milimetrik slot dayatmayan, yalnizca fiziksel mantik kurallarini
    /// (~1.85m yaricap icinde altta kav var mi, ustunde dallar var mi, baca yukselmis mi vb.)
    /// sifir GC tahsisiyle denetleyen Zihin Kume Dogrulayicisi.
    /// </summary>
    public static class MindStructureClusterValidator
    {
        public const float DefaultScanRadiusMeters = 1.85f;
        public const int BlueprintCount = 9;

        public static LogPlacementOrientation CycleLogOrientation(LogPlacementOrientation current) =>
            (LogPlacementOrientation)(((int)current + 1) % 3);

        public static string GetLogOrientationDisplayName(LogPlacementOrientation orientation) => orientation switch
        {
            LogPlacementOrientation.HorizontalWall => "Yatay Duvar Kütüğü (Horizontal Wall Log)",
            LogPlacementOrientation.VerticalPalisade => "Dikey Çit Kazığı (Vertical Palisade Stake)",
            LogPlacementOrientation.OverheadBeam => "Üst Çatı Kirişi (Overhead Roof Beam)",
            _ => "Yatay Duvar Kütüğü (Horizontal Wall Log)"
        };

        /// <summary>
        /// Omuzda tasinan 2m kesilmis agac kutugunun (FallenTreeLog) hedef zemin noktasi, bakis acisi,
        /// secili [R] yonelimi (HorizontalWall, VerticalPalisade, OverheadBeam) ve etraftaki mevcut
        /// kutuklere gore konumunu, 3B donusunu ve ShapeDna bilgisini hesaplar (0 B GC).
        /// </summary>
        public static void ComputeTimberLogPlacementPose(
            LogPlacementOrientation orientation,
            in PhysicalItemShapeDna inputDna,
            Vector3 surfacePoint,
            Vector3 surfaceNormal,
            float userYawDegrees,
            ReadOnlySpan<LoosePartPoint> existingParts,
            out Vector3 finalPosition,
            out Quaternion finalRotation,
            out PhysicalItemShapeDna finalDna,
            out bool stackedOnExistingLog)
        {
            stackedOnExistingLog = false;
            finalDna = inputDna.WithStage((byte)orientation);

            Vector3 n = surfaceNormal.LengthSquared() > 0.0001f
                ? Vector3.Normalize(surfaceNormal)
                : Vector3.UnitY;

            float yawRad = userYawDegrees * (MathF.PI / 180f);
            Vector3 horizFwd = new Vector3(MathF.Sin(yawRad), 0f, MathF.Cos(yawRad));

            if (orientation == LogPlacementOrientation.VerticalPalisade)
            {
                // 2m kutuk dikey kazik olarak dikilir (merkez Y = zemin + 0.98m)
                Vector3 resolvedXZ = new Vector3(surfacePoint.X, 0f, surfacePoint.Z);
                for (int i = 0; i < existingParts.Length; i++)
                {
                    ref readonly LoosePartPoint p = ref existingParts[i];
                    if (p.Kind != LooseBuildPartKind.FallenTreeLog) continue;
                    float dx = resolvedXZ.X - p.Position.X;
                    float dz = resolvedXZ.Z - p.Position.Z;
                    float dist = MathF.Sqrt(dx * dx + dz * dz);
                    if (dist > 0.001f && dist < 0.36f && MathF.Abs(surfacePoint.Y + 0.98f - p.Position.Y) < 0.90f)
                    {
                        float push = 0.36f - dist;
                        resolvedXZ.X += (dx / dist) * push;
                        resolvedXZ.Z += (dz / dist) * push;
                    }
                }

                finalPosition = new Vector3(resolvedXZ.X, surfacePoint.Y + 0.98f, resolvedXZ.Z);
                finalRotation = WorldLoosePlacementMath.LookRotationSafe(horizFwd, Vector3.UnitY);
                return;
            }

            if (orientation == LogPlacementOrientation.OverheadBeam)
            {
                // Ust tavan/cati kirisi: etraftaki dikme veya duvar kutuklerinin ustune (min +1.88m) oturur
                float beamY = surfacePoint.Y + 1.92f;
                for (int i = 0; i < existingParts.Length; i++)
                {
                    ref readonly LoosePartPoint p = ref existingParts[i];
                    if (p.Kind != LooseBuildPartKind.FallenTreeLog && p.Kind != LooseBuildPartKind.RoughStoneChunk) continue;
                    float dx = surfacePoint.X - p.Position.X;
                    float dz = surfacePoint.Z - p.Position.Z;
                    if ((dx * dx + dz * dz) <= 1.45f * 1.45f)
                    {
                        bool isVerticalSupport = p.ShapeDna.StageByte == (byte)LogPlacementOrientation.VerticalPalisade;
                        float topSupportY = p.Position.Y + (isVerticalSupport ? 1.02f : 0.38f);
                        if (topSupportY >= surfacePoint.Y + 1.10f && topSupportY <= surfacePoint.Y + 3.20f && topSupportY > beamY - 0.35f)
                        {
                            beamY = MathF.Max(beamY, topSupportY);
                            stackedOnExistingLog = true;
                        }
                    }
                }

                finalPosition = new Vector3(surfacePoint.X, beamY, surfacePoint.Z);
                // Yerel +Y ekseni 2m kutuk boyu oldugu icin +Y eksenini horizFwd yonune yatir:
                finalRotation = WorldLoosePlacementMath.LookRotationSafe(Vector3.UnitY, horizFwd);
                return;
            }

            // HorizontalWall (Yatay Duvar Kutugu): zemine veya mevcut yatay kutugun uzerine (+0.38m) istiflenir
            float wallY = surfacePoint.Y + 0.20f;
            for (int i = 0; i < existingParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref existingParts[i];
                if (p.Kind != LooseBuildPartKind.FallenTreeLog) continue;
                float dx = surfacePoint.X - p.Position.X;
                float dz = surfacePoint.Z - p.Position.Z;
                if ((dx * dx + dz * dz) <= 0.62f * 0.62f)
                {
                    float candidateY = p.Position.Y + 0.38f;
                    if (candidateY > wallY && candidateY <= surfacePoint.Y + 2.40f)
                    {
                        wallY = candidateY;
                        stackedOnExistingLog = true;
                    }
                }
            }

            finalPosition = new Vector3(surfacePoint.X, wallY, surfacePoint.Z);
            Vector3 tangentFwd = horizFwd - n * Vector3.Dot(horizFwd, n);
            if (tangentFwd.LengthSquared() < 0.0001f)
            {
                tangentFwd = Vector3.Cross(n, Vector3.UnitX);
            }
            tangentFwd = Vector3.Normalize(tangentFwd);
            finalRotation = WorldLoosePlacementMath.LookRotationSafe(-n, tangentFwd);
        }

        public static string GetDisplayName(MindStructureBlueprintId blueprint) => blueprint switch
        {
            MindStructureBlueprintId.Campfire => "Kamp Ateşi",
            MindStructureBlueprintId.CharcoalPit => "Odun Kömürü Ocağı",
            MindStructureBlueprintId.BloomeryFurnace => "İlkel İzabe Fırını (Bloomery)",
            MindStructureBlueprintId.WoodenWheelbarrow => "Ahşap El Arabası",
            MindStructureBlueprintId.Windmill => "Fiziksel Yel Değirmeni",
            MindStructureBlueprintId.LogWall => "Kütük Duvar",
            MindStructureBlueprintId.LogPalisade => "Kütük Çit",
            MindStructureBlueprintId.LogBeam => "Kütük Kiriş",
            MindStructureBlueprintId.LogCabin => "Kütük Kulübe",
            _ => "Fiziksel Yapı"
        };

        public static string GetShortDescription(MindStructureBlueprintId blueprint) => blueprint switch
        {
            MindStructureBlueprintId.Campfire =>
                "En alta kuru yaprak veya bitki lifi (kav), üzerine çadır gibi en az 3 dal diz; çevresine taş dizersen rüzgârdan korunur.",
            MindStructureBlueprintId.CharcoalPit =>
                "Yere en az 4 odun/dal ve üzerini kapatacak en az 4 toprak veya kil topağı diz; mühürlenince kubbeli kömür ocağına dönüşür.",
            MindStructureBlueprintId.BloomeryFurnace =>
                "Yere en az 8 taş ve 6 kil topağı diz; mühürlenince taş tabanlı silindirik kil izabe fırınına dönüşür (hava borusu ve körük takılır).",
            MindStructureBlueprintId.WoodenWheelbarrow =>
                "Öne 1 ahşap tekerlek koy, arkasına en az 2 yarılmış odun + 2 dal (toplam 6 ahşap) ve 2 bitki lifi diz.",
            MindStructureBlueprintId.Windmill =>
                "Tabana en az 4 taş kaide, üzerine en az 4 ahşap direk/odun ve üst göbeğe 4 Yelken Kanat (WindmillSailPanel) diz; tahıl ve cevher öğütür.",
            MindStructureBlueprintId.LogWall =>
                "Kesilmiş 2m ağaç kütüklerini (FallenTreeLog) [R: Yatay Duvar] modunda üst üste/yan yana en az 3 adet diz; kütük siper duvarı olarak kenetlenir.",
            MindStructureBlueprintId.LogPalisade =>
                "Kesilmiş 2m ağaç kütüklerini [R: Dikey Çit Kazığı] modunda yan yana en az 3 adet dik; savunma kazıklı kütük çit olarak mühürlenir.",
            MindStructureBlueprintId.LogBeam =>
                "En az 2 adet 2m ağaç kütüğünü [R: Üst Çatı Kirişi] ve taşıyıcı dikme olarak yerleştir; tavan taşıyıcı kütük kiriş olarak mühürlenir.",
            MindStructureBlueprintId.LogCabin =>
                "Çevreye en az 6 adet 2m ağaç kütüğü (duvar + çatı kirişi) diz; fırtına ve soğuktan koruyan Kütük Kulübe barınağı olarak mühürlenir.",
            _ => string.Empty
        };

        public static MindValidationResult ValidateCluster(
            MindStructureBlueprintId blueprint,
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius = DefaultScanRadiusMeters)
        {
            return blueprint switch
            {
                MindStructureBlueprintId.Campfire => ValidateCampfire(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.CharcoalPit => ValidateCharcoalPit(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.BloomeryFurnace => ValidateBloomeryFurnace(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.WoodenWheelbarrow => ValidateWheelbarrow(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.Windmill => ValidateWindmill(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.LogWall => ValidateLogWall(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.LogPalisade => ValidateLogPalisade(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.LogBeam => ValidateLogBeam(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                MindStructureBlueprintId.LogCabin => ValidateLogCabin(aimOrigin, allParts, matchedIndicesOut, scanRadius),
                _ => new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = blueprint,
                    FeedbackMessage = "Bilinmeyen yapı şablonu."
                }
            };
        }

        private static MindValidationResult ValidateCampfire(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float radSq = scanRadius * scanRadius;
            float minY = float.MaxValue;
            int unboundInRadius = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;
                if (Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                unboundInRadius++;
                if (p.Position.Y < minY) minY = p.Position.Y;
            }

            if (unboundInRadius == 0)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Campfire,
                    FeedbackMessage = "Önünde henüz dizilmiş doğal malzeme yok! Önce yere [Sağ Tık] ile kav (yaprak/lif) ve üzerine en az 3 dal diz."
                };
            }

            // 1) En altta (>= 1) Kav (LeafPile veya PlantFiber) kontrolu
            Vector3 tinderSum = Vector3.Zero;
            int bottomTinderCount = 0;
            int anyTinderCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u) continue;
                if (Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                if (p.Kind == LooseBuildPartKind.LeafPile || p.Kind == LooseBuildPartKind.PlantFiber)
                {
                    anyTinderCount++;
                    if (p.Position.Y <= minY + 0.35f)
                    {
                        tinderSum += p.Position;
                        bottomTinderCount++;
                    }
                }
            }

            if (bottomTinderCount < 1)
            {
                string msg = anyTinderCount > 0
                    ? "Kav (kuru yaprak veya bitki lifi) dalların üstünde kalmış! Önce en alta zemine kav koymalısın."
                    : "Kamp ateşi için önce en alta kuru yaprak demeti veya bitki lifi (kav) koymalısın!";
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Campfire,
                    FeedbackMessage = msg
                };
            }

            Vector3 tinderCenter = tinderSum / bottomTinderCount;

            // 2) Kavin uzerinde / cevresinde (XZ <= 0.85m) en az 3 Dal veya Yarilmis Odun kontrolu
            int woodCount = 0;
            int stoneRingCount = 0;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u) continue;
                if (Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                float dx = p.Position.X - tinderCenter.X;
                float dz = p.Position.Z - tinderCenter.Z;
                float horizDist = MathF.Sqrt(dx * dx + dz * dz);
                float relY = p.Position.Y - minY;

                bool includePart = false;
                if ((p.Kind == LooseBuildPartKind.LeafPile || p.Kind == LooseBuildPartKind.PlantFiber) && horizDist <= 0.65f)
                {
                    includePart = true;
                }
                else if ((p.Kind == LooseBuildPartKind.Stick || p.Kind == LooseBuildPartKind.SplitFirewood) &&
                         horizDist <= 0.85f && relY >= -0.15f && relY <= 1.15f)
                {
                    woodCount++;
                    includePart = true;
                }
                else if (p.Kind == LooseBuildPartKind.RoughStoneChunk && horizDist <= 1.15f && relY <= 0.65f)
                {
                    if (horizDist >= 0.14f)
                    {
                        stoneRingCount++;
                    }
                    includePart = true;
                }

                if (includePart && writeCount < matchedIndicesOut.Length)
                {
                    matchedIndicesOut[writeCount++] = i;
                }
            }

            if (woodCount < 3)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Campfire,
                    ClusterCenter = tinderCenter,
                    ClusterBaseY = minY,
                    FeedbackMessage = $"Kuru yaprağın üzerine çadır gibi en az 3 Kuru Dal (veya Yarılmış Odun) dizmelisin! (Şu an: {woodCount}/3)"
                };
            }

            bool hasStoneRing = stoneRingCount >= 4;
            float bonus = hasStoneRing ? 0.15f : 0f;
            string okNote = hasStoneRing
                ? $"🔥 Taş Çemberli Kamp Ateşi kümesi hazır! (+%15 Rüzgâr & Yakıt Koruması) — Çakmaktaşı ile kıvılcım çakarak tutuştur!"
                : "🔥 Kamp Ateşi kümesi hazır! (Sönük — Çakmaktaşı ile 3 kez kıvılcım çakarak tutuştur!)";

            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.Campfire,
                ClusterCenter = new Vector3(tinderCenter.X, minY, tinderCenter.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = bonus,
                MatchedPartCount = writeCount,
                HasStoneRing = hasStoneRing,
                FeedbackMessage = okNote
            };
        }

        private static int CountPopBits4(int mask)
        {
            int c = 0;
            for (int b = 0; b < 4; b++)
            {
                if ((mask & (1 << b)) != 0) c++;
            }
            return c;
        }

        private static MindValidationResult ValidateCharcoalPit(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float radSq = scanRadius * scanRadius;
            float minY = float.MaxValue;
            int woodCount = 0;
            int coverCount = 0;
            Vector3 centerSum = Vector3.Zero;
            Vector3 woodCenterSum = Vector3.Zero;
            Vector3 coverCenterSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.LeafPile || p.Kind == LooseBuildPartKind.PlantFiber)
                {
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.SplitFirewood || p.Kind == LooseBuildPartKind.Stick)
                {
                    woodCount++;
                    woodCenterSum += p.Position;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.LooseDirtClod || p.Kind == LooseBuildPartKind.ClayLump)
                {
                    coverCount++;
                    coverCenterSum += p.Position;
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (woodCount < 4)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.CharcoalPit,
                    FeedbackMessage = $"Odun Kömürü Kümbeti kuralları: ❌ Odun çekirdeği ({woodCount}/4) | Merkezde en az 4 Yarılmış Odun / Dal yığ."
                };
            }
            if (coverCount < 4)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.CharcoalPit,
                    FeedbackMessage = $"Odun Kömürü Kümbeti kuralları: ✅ Odun ({woodCount}/4) | ❌ Toprak/Kil mühür ({coverCount}/4)."
                };
            }

            Vector3 woodCenter = woodCenterSum / woodCount;
            Vector3 coverCenter = coverCenterSum / coverCount;
            float dxCenter = coverCenter.X - woodCenter.X;
            float dzCenter = coverCenter.Z - woodCenter.Z;
            float horizCenterOffset = MathF.Sqrt(dxCenter * dxCenter + dzCenter * dzCenter);

            int upperCoverCount = 0;
            float maxHorizDist = 0f;
            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;
                bool isCover = p.Kind == LooseBuildPartKind.LooseDirtClod || p.Kind == LooseBuildPartKind.ClayLump;
                bool isWood = p.Kind == LooseBuildPartKind.SplitFirewood || p.Kind == LooseBuildPartKind.Stick;
                if (!isCover && !isWood) continue;

                float dx = p.Position.X - woodCenter.X;
                float dz = p.Position.Z - woodCenter.Z;
                float d = MathF.Sqrt(dx * dx + dz * dz);
                if (d > maxHorizDist) maxHorizDist = d;
                if (isCover && p.Position.Y >= woodCenter.Y + 0.015f) upperCoverCount++;
            }

            if (horizCenterOffset > 0.55f || upperCoverCount < 2 || maxHorizDist > 1.65f)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.CharcoalPit,
                    FeedbackMessage =
                        $"Kümbet kuralları eksik: {(upperCoverCount >= 2 ? "✅" : "❌")} Üst Örtü ({upperCoverCount}/2 parça odun üstünde) | " +
                        $"{(horizCenterOffset <= 0.55f ? "✅" : "❌")} Merkez Hiza (sapma {horizCenterOffset:F2}m <= 0.55m) | " +
                        $"{(maxHorizDist <= 1.65f ? "✅" : "❌")} Kompakt Çap ({maxHorizDist:F2}m <= 1.65m) — Toprağı odunun yanına değil tam üstüne/etrafına ört!"
                };
            }

            // 3B topolojik kapali hacim dogrulamasi (TopologicalMultiblockSolver — komur kumbeti kabugu)
            TopologicalValidationResult pitTopo = EvaluateCharcoalPitTopology(
                aimOrigin,
                radSq,
                woodCenter,
                minY,
                allParts,
                out Vector3 pitLeakWorld);
            if (!pitTopo.IsValid)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.CharcoalPit,
                    LeakDetected = pitTopo.LeakDetected,
                    LeakPointWorld = pitLeakWorld,
                    CavityCellCount = pitTopo.CavityCellCount,
                    FeedbackMessage = $"Odun Kömürü Kümbeti topoloji hatası: {pitTopo.Feedback}"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.CharcoalPit,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = System.Math.Clamp((pitTopo.CapacityMultiplier - 1.0f) * 0.5f, 0f, 1f),
                MatchedPartCount = writeCount,
                CavityCellCount = pitTopo.CavityCellCount,
                SmeltingCapacityMultiplier = pitTopo.CapacityMultiplier,
                MaxTempC = pitTopo.ComputedMaxTempC,
                FeedbackMessage = $"🪵 Odun Kömürü Kümbeti mühürlendi (İç Hacim: {pitTopo.CavityCellCount} hücre, Kapasite: {pitTopo.CapacityMultiplier:F2}x, Üst Örtü: {upperCoverCount} parça)! Çakmaktaşı ile alttan tutuştur."
            };
        }

        /// <summary>
        /// Dogrudan 3B topoloji izgarasi uzerinde Izabe Firini / Kirec Ocagi kapali ic hacim dogrulamasi.
        /// Dolu tas yiginlarini reddeder, sizinti koordinatini bildirir ve ic hacme gore eritme kapasitesini olcekler.
        /// </summary>
        public static TopologicalValidationResult ValidateBloomeryTopologyGrid(
            ITopologicalCellGrid grid,
            int seedX,
            int seedY,
            int seedZ,
            bool requireTuyerePort = true,
            bool requireExhaustPort = true,
            int minHeightSpanCells = 2)
        {
            TopologicalMultiblockRule rule = TopologicalMultiblockRule.CreateSmelterDefault();
            rule.RequireTuyereSidePort = requireTuyerePort;
            rule.RequireExhaustTopPort = requireExhaustPort;
            rule.MinHeightSpanCells = System.Math.Max(1, minHeightSpanCells);
            return TopologicalMultiblockSolver.Validate(in rule, grid, seedX, seedY, seedZ);
        }

        private static TopologicalValidationResult EvaluateCharcoalPitTopology(
            Vector3 aimOrigin,
            float radSq,
            Vector3 woodCenter,
            float minY,
            ReadOnlySpan<LoosePartPoint> allParts,
            out Vector3 leakWorld)
        {
            const int gridXZ = 15;
            const int gridY = 10;
            const int halfXZ = gridXZ / 2;
            const float cellSize = 0.25f;

            var grid = new DenseTopologicalCellGrid(gridXZ, gridY, gridXZ);
            for (int z = 0; z < gridXZ; z++)
            {
                for (int x = 0; x < gridXZ; x++)
                {
                    grid.SetCell(x, 0, z, TopologicalCellKind.ValidShell);
                }
            }

            float originX = woodCenter.X - halfXZ * cellSize;
            float originY = minY - cellSize;
            float originZ = woodCenter.Z - halfXZ * cellSize;

            int coverShellCells = 0;
            int maxCoverGy = 2;
            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;
                if (p.Kind != LooseBuildPartKind.LooseDirtClod && p.Kind != LooseBuildPartKind.ClayLump) continue;

                int gx = halfXZ + (int)MathF.Round((p.Position.X - woodCenter.X) / cellSize);
                int gz = halfXZ + (int)MathF.Round((p.Position.Z - woodCenter.Z) / cellSize);
                int gy = System.Math.Clamp(1 + (int)MathF.Floor((p.Position.Y - minY) / cellSize), 1, gridY - 2);
                if (gy + 1 > maxCoverGy) maxCoverGy = System.Math.Min(gridY - 2, gy + 1);

                // Toprak/kil kumbet kabugu: odun cekirdeginin cevresini ve ust kubbesini orter
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int tx = gx + dx;
                        int tz = gz + dz;
                        if (tx == halfXZ && tz == halfXZ)
                        {
                            // Cekirdek ustu kubbe kapagi
                            grid.SetCell(tx, maxCoverGy, tz, TopologicalCellKind.ValidShell);
                            coverShellCells++;
                            continue;
                        }
                        if (Math.Abs(tx - halfXZ) <= 1 && Math.Abs(tz - halfXZ) <= 1)
                        {
                            for (int cy = 1; cy <= maxCoverGy; cy++)
                            {
                                grid.SetCell(tx, cy, tz, TopologicalCellKind.ValidShell);
                            }
                            coverShellCells++;
                        }
                    }
                }
            }

            if (coverShellCells > 0)
            {
                grid.SetCell(halfXZ, maxCoverGy, halfXZ, TopologicalCellKind.PortExhaustChimney);
            }

            TopologicalMultiblockRule rule = TopologicalMultiblockRule.CreateSmelterDefault();
            rule.RuleId = ModContentId.Create(ModContentId.DefaultNamespace, "rule_topological_charcoal_kiln");
            rule.MinCavityCells = 1;
            rule.MinHeightSpanCells = 1;
            rule.RequireExhaustTopPort = true;
            rule.RequireTuyereSidePort = false;
            rule.BaseMaxTempC = 480f;
            rule.TempPerHeightCellC = 35f;

            TopologicalValidationResult topo = TopologicalMultiblockSolver.Validate(in rule, grid, halfXZ, 1, halfXZ);
            leakWorld = topo.LeakDetected
                ? new Vector3(
                    originX + topo.LeakPointCell.X * cellSize,
                    originY + topo.LeakPointCell.Y * cellSize,
                    originZ + topo.LeakPointCell.Z * cellSize)
                : Vector3.Zero;
            return topo;
        }

        private static MindValidationResult ValidateBloomeryFurnace(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float radSq = scanRadius * scanRadius;
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            int stoneCount = 0;
            int clayCount = 0;
            int tuyereCount = 0;
            Vector3 centerSum = Vector3.Zero;
            Vector3 stoneCenterSum = Vector3.Zero;
            Vector3 clayCenterSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.RoughStoneChunk)
                {
                    stoneCount++;
                    stoneCenterSum += p.Position;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.ClayLump)
                {
                    clayCount++;
                    clayCenterSum += p.Position;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.ClayTuyerePipe ||
                         p.Kind == LooseBuildPartKind.LeatherBellows ||
                         p.Kind == LooseBuildPartKind.ClayCruciblePot ||
                         p.Kind == LooseBuildPartKind.SandPile ||
                         p.Kind == LooseBuildPartKind.PlantFiber)
                {
                    if (p.Kind == LooseBuildPartKind.ClayTuyerePipe) tuyereCount++;
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    if (p.Position.Y > maxY) maxY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (stoneCount < 8)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.BloomeryFurnace,
                    FeedbackMessage = $"İlkel İzabe Fırını (Bloomery): ❌ Kaba Taş halka ({stoneCount}/8) — Merkez etrafında taş duvar ör."
                };
            }
            if (clayCount < 6)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.BloomeryFurnace,
                    FeedbackMessage = $"İlkel İzabe Fırını (Bloomery): ✅ Taş ({stoneCount}/8) | ❌ Kil Sıva ({clayCount}/6) — Isı yalıtımı için taşların üstüne/içine kil koy."
                };
            }

            Vector3 stoneCenter = stoneCenterSum / stoneCount;
            Vector3 clayCenter = clayCenterSum / clayCount;
            float dxClay = clayCenter.X - stoneCenter.X;
            float dzClay = clayCenter.Z - stoneCenter.Z;
            float clayStoneOffset = MathF.Sqrt(dxClay * dxClay + dzClay * dzClay);

            int stoneSectorMask = 0;
            float sumStoneRad = 0f;
            float maxStoneRadius = 0f;
            int innerPlugStones = 0;
            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;
                if (p.Kind != LooseBuildPartKind.RoughStoneChunk) continue;

                float dx = p.Position.X - stoneCenter.X;
                float dz = p.Position.Z - stoneCenter.Z;
                float r = MathF.Sqrt(dx * dx + dz * dz);
                sumStoneRad += r;
                if (r > maxStoneRadius) maxStoneRadius = r;
                if (r < 0.14f) innerPlugStones++;
                int sec = (dx >= 0f ? 1 : 0) | (dz >= 0f ? 2 : 0);
                stoneSectorMask |= 1 << sec;
            }
            float meanStoneRadius = sumStoneRad / stoneCount;
            int stoneQuadrants = CountPopBits4(stoneSectorMask);

            if (stoneQuadrants < 3 ||
                meanStoneRadius < 0.15f ||
                maxStoneRadius > 1.65f ||
                clayStoneOffset > 0.45f ||
                innerPlugStones > 1)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.BloomeryFurnace,
                    FeedbackMessage =
                        $"İzabe Fırını geometri kuralları eksik: {(stoneQuadrants >= 3 ? "✅" : "❌")} Çevre Halka ({stoneQuadrants}/3 yön) | " +
                        $"{(meanStoneRadius >= 0.15f && maxStoneRadius <= 1.65f ? "✅" : "❌")} Ocak Yarıçapı ({meanStoneRadius:F2}m, maks {maxStoneRadius:F2}m) | " +
                        $"{(innerPlugStones <= 1 ? "✅" : "❌")} İç Baca Boşluğu | " +
                        $"{(clayStoneOffset <= 0.45f ? "✅" : "❌")} Kil Hizası ({clayStoneOffset:F2}m <= 0.45m) — Taşları içi boş halka yap, kili taşların içine/üstüne sıva!"
                };
            }

            // 3B Topolojik Sinirli BFS (TopologicalMultiblockSolver):
            // Gercek kapali ic yanma haznesi boslugunu, sizinti koordinatini, baca/uflec portlarini ve hacme bagli eritme kapasitesini dogrular.
            const int gridXZ = 15;
            const int gridY = 12;
            const int halfXZ = gridXZ / 2;
            const float cellSize = 0.25f;

            var grid = new DenseTopologicalCellGrid(gridXZ, gridY, gridXZ);
            for (int z = 0; z < gridXZ; z++)
            {
                for (int x = 0; x < gridXZ; x++)
                {
                    grid.SetCell(x, 0, z, TopologicalCellKind.ValidShell);
                }
            }

            int wallHeightCells = System.Math.Clamp(1 + (int)MathF.Ceiling(MathF.Max(0.25f, maxY - minY) / cellSize), 2, gridY - 3);
            float originX = stoneCenter.X - halfXZ * cellSize;
            float originY = minY - cellSize;
            float originZ = stoneCenter.Z - halfXZ * cellSize;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                float dx = p.Position.X - stoneCenter.X;
                float dz = p.Position.Z - stoneCenter.Z;
                float r = MathF.Sqrt(dx * dx + dz * dz);
                int gx = halfXZ + (int)MathF.Round(dx / cellSize);
                int gz = halfXZ + (int)MathF.Round(dz / cellSize);

                if (p.Kind == LooseBuildPartKind.RoughStoneChunk || p.Kind == LooseBuildPartKind.ClayLump)
                {
                    // Merkezi tikanmis dolu tas yigini tohum hucresini (halfXZ, 1, halfXZ) kapatir -> TopologicalMultiblockSolver reddeder!
                    if (r < 0.14f)
                    {
                        grid.SetCell(halfXZ, 1, halfXZ, TopologicalCellKind.ValidShell);
                        continue;
                    }

                    for (int cy = 1; cy <= wallHeightCells; cy++)
                    {
                        grid.SetCell(gx, cy, gz, TopologicalCellKind.ValidShell);
                    }
                }
                else if (p.Kind == LooseBuildPartKind.ClayTuyerePipe)
                {
                    grid.SetCell(gx, 1, gz, TopologicalCellKind.PortAirIntakeTuyere);
                }
            }

            // Ust baca cemberini ve baca cikis portunu yerlestir (yalnizca kapali halka ustunu ort)
            int roofY = wallHeightCells + 1;
            int roofRadCells = System.Math.Clamp((int)MathF.Ceiling(maxStoneRadius / cellSize), 1, halfXZ - 1);
            for (int dz = -roofRadCells; dz <= roofRadCells; dz++)
            {
                for (int dx = -roofRadCells; dx <= roofRadCells; dx++)
                {
                    if ((dx * dx + dz * dz) <= (roofRadCells * roofRadCells + 1))
                    {
                        grid.SetCell(halfXZ + dx, roofY, halfXZ + dz, TopologicalCellKind.ValidShell);
                    }
                }
            }
            grid.SetCell(halfXZ, roofY, halfXZ, TopologicalCellKind.PortExhaustChimney);

            TopologicalValidationResult topo = ValidateBloomeryTopologyGrid(
                grid,
                halfXZ,
                1,
                halfXZ,
                requireTuyerePort: tuyereCount > 0,
                requireExhaustPort: true,
                minHeightSpanCells: 2);

            if (!topo.IsValid)
            {
                Vector3 leakWorld = topo.LeakDetected
                    ? new Vector3(
                        originX + topo.LeakPointCell.X * cellSize,
                        originY + topo.LeakPointCell.Y * cellSize,
                        originZ + topo.LeakPointCell.Z * cellSize)
                    : Vector3.Zero;

                string leakDetail = topo.LeakDetected
                    ? $" Sızıntı koordinatı: ({leakWorld.X:F2}, {leakWorld.Y:F2}, {leakWorld.Z:F2})."
                    : string.Empty;
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.BloomeryFurnace,
                    CavityCellCount = topo.CavityCellCount,
                    LeakDetected = topo.LeakDetected,
                    LeakPointWorld = leakWorld,
                    FeedbackMessage = $"İlkel İzabe Fırını 3B topoloji doğrulaması başarısız: {topo.Feedback}{leakDetail}"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            float tuyereBonus = tuyereCount > 0 ? 0.15f : 0f;
            float volumeEfficiency = System.Math.Clamp((topo.CapacityMultiplier - 1.0f) * 0.35f + tuyereBonus, 0f, 1.0f);
            string tuyereNote = tuyereCount > 0
                ? "Kil Hava Borusu (Tuyere) bağlı!"
                : "Şimdi yan alt deliğe [Sağ Tık] ile Kil Hava Borusu ve Deri Körük takabilirsin.";
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.BloomeryFurnace,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = volumeEfficiency,
                MatchedPartCount = writeCount,
                HasStoneRing = stoneQuadrants >= 3,
                CavityCellCount = topo.CavityCellCount,
                SmeltingCapacityMultiplier = topo.CapacityMultiplier,
                MaxTempC = topo.ComputedMaxTempC,
                FeedbackMessage = $"🏺 İlkel İzabe Fırını ({stoneQuadrants}/4 kapalı taş duvar, İç Hacim: {topo.CavityCellCount} hücre, Kapasite: {topo.CapacityMultiplier:F2}x, Maks: {topo.ComputedMaxTempC:F0}°C) doğrulandı! {tuyereNote}"
            };
        }

        private static MindValidationResult ValidateWheelbarrow(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float radSq = scanRadius * scanRadius;
            float minY = float.MaxValue;
            int wheelCount = 0;
            int plankCount = 0;
            int stickCount = 0;
            int fiberCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || Vector3.DistanceSquared(p.Position, aimOrigin) > radSq) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.WoodenWheel) { wheelCount++; relevant = true; }
                else if (p.Kind == LooseBuildPartKind.SplitFirewood) { plankCount++; relevant = true; }
                else if (p.Kind == LooseBuildPartKind.Stick) { stickCount++; relevant = true; }
                else if (p.Kind == LooseBuildPartKind.PlantFiber) { fiberCount++; relevant = true; }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (wheelCount < 1)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                    FeedbackMessage = "Ahşap El Arabası için en öne 1 adet Ahşap Tekerlek yerleştirmelisin!"
                };
            }
            if (plankCount < 2)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                    FeedbackMessage = $"El arabası teknesi için en az 2 Yarılmış Odun dizmelisin! (Şu an: {plankCount}/2)"
                };
            }
            if (stickCount < 2)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                    FeedbackMessage = $"El arabasının iki tutma kolu için en az 2 Kuru Dal uzatmalısın! (Şu an: {stickCount}/2)"
                };
            }
            if (plankCount + stickCount < 6)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                    FeedbackMessage = $"El arabası gövdesi için toplam en az 6 ahşap (Yarılmış Odun + Dal) dizmelisin! (Şu an: {plankCount + stickCount}/6)"
                };
            }
            if (fiberCount < 2)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                    FeedbackMessage = $"Gövdeyi ve aksı bağlamak için kümede en az 2 Bitki Lifi bulunmalı! (Şu an: {fiberCount}/2)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.WoodenWheelbarrow,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                MatchedPartCount = writeCount,
                FeedbackMessage = "🛞 Ahşap El Arabası çatıldı ve bağlandı! Ağır kütük ve cevher taşımaya hazır."
            };
        }

        private static MindValidationResult ValidateWindmill(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float horizRad = MathF.Max(scanRadius, 2.65f);
            float horizRadSq = horizRad * horizRad;
            float minY = float.MaxValue;
            int candidateCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;

                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx) + (dz * dz) > horizRadSq) continue;
                if (MathF.Abs(p.Position.Y - aimOrigin.Y) > 4.60f) continue;

                candidateCount++;
                if (p.Position.Y < minY) minY = p.Position.Y;
            }

            if (candidateCount == 0)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Windmill,
                    FeedbackMessage = "Önünde yel değirmeni için dizilmiş parça yok! Tabana 4 Taş, üzerine 4 Ahşap Direk/Odun ve 4 Yelken Kanat diz."
                };
            }

            int stoneBaseCount = 0;
            int woodShaftCount = 0;
            int sailPanelCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;

                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx) + (dz * dz) > horizRadSq) continue;
                if (MathF.Abs(p.Position.Y - aimOrigin.Y) > 4.60f) continue;

                float relY = p.Position.Y - minY;
                bool relevant = false;

                if (p.Kind == LooseBuildPartKind.RoughStoneChunk && relY <= 1.50f)
                {
                    stoneBaseCount++;
                    relevant = true;
                }
                else if ((p.Kind == LooseBuildPartKind.SplitFirewood ||
                          p.Kind == LooseBuildPartKind.Stick ||
                          p.Kind == LooseBuildPartKind.WoodenWheel) &&
                         relY <= 3.80f)
                {
                    woodShaftCount++;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.WindmillSailPanel && relY <= 4.20f)
                {
                    sailPanelCount++;
                    relevant = true;
                }

                if (relevant)
                {
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length)
                    {
                        matchedIndicesOut[writeCount++] = i;
                    }
                }
            }

            if (stoneBaseCount < 4)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Windmill,
                    FeedbackMessage = $"Yel Değirmeni kâgir kaidesi ve değirmen taşı yatağı için tabana en az 4 Taş Parçası dizmelisin! (Şu an: {stoneBaseCount}/4)"
                };
            }

            if (woodShaftCount < 4)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Windmill,
                    FeedbackMessage = $"Yel Değirmeni dikey kulesi ve ana mili için en az 4 Ahşap (Yarılmış Odun / Dal / Tekerlek) dizmelisin! (Şu an: {woodShaftCount}/4)"
                };
            }

            if (sailPanelCount < 4)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.Windmill,
                    FeedbackMessage = $"Yel Değirmeni 4 kanatlı Betz rotoru için en az 4 adet Yel Değirmeni Yelken Kanadı (WindmillSailPanel) yerleştirmelisin! (Şu an: {sailPanelCount}/4)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.Windmill,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = 1.0f,
                MatchedPartCount = writeCount,
                HasStoneRing = true,
                FeedbackMessage = "🌬️ Fiziksel Yel Değirmeni kuruldu! ([Sağ Tık] Tahıl/Cevher Yükle | [E] Un/Toz Topla | [Shift+E] Fırtına Freni)"
            };
        }

        private static MindValidationResult ValidateLogWall(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float horizRad = MathF.Max(scanRadius, 2.85f);
            float horizRadSq = horizRad * horizRad;
            float minY = float.MaxValue;
            int logCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;
                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx + dz * dz) > horizRadSq || MathF.Abs(p.Position.Y - aimOrigin.Y) > 3.20f) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.FallenTreeLog)
                {
                    logCount++;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.PlantFiber || p.Kind == LooseBuildPartKind.Stick || p.Kind == LooseBuildPartKind.RoughStoneChunk)
                {
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (logCount < 3)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.LogWall,
                    FeedbackMessage = $"Kütük Duvar (LogWall) örmek için en az 3 adet 2m Ağaç Kütüğü (FallenTreeLog) yerleştirmelisin! (Şu an: {logCount}/3)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.LogWall,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = Math.Clamp(0.25f + (logCount - 3) * 0.05f, 0.25f, 0.60f),
                MatchedPartCount = writeCount,
                FeedbackMessage = "🧱 Kütük Duvar (LogWall) kenetlendi ve mühürlendi! (+Siper & Rüzgâr Kalkanı)"
            };
        }

        private static MindValidationResult ValidateLogPalisade(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float horizRad = MathF.Max(scanRadius, 2.85f);
            float horizRadSq = horizRad * horizRad;
            float minY = float.MaxValue;
            int logCount = 0;
            int verticalStakeCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;
                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx + dz * dz) > horizRadSq || MathF.Abs(p.Position.Y - aimOrigin.Y) > 3.20f) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.FallenTreeLog)
                {
                    logCount++;
                    if (p.ShapeDna.StageByte == (byte)LogPlacementOrientation.VerticalPalisade)
                    {
                        verticalStakeCount++;
                    }
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.PlantFiber || p.Kind == LooseBuildPartKind.Stick)
                {
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (logCount < 3)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.LogPalisade,
                    FeedbackMessage = $"Kütük Çit (LogPalisade) için [R: Dikey Çit Kazığı] modunda yan yana en az 3 adet 2m Ağaç Kütüğü dikmelisin! (Şu an: {logCount}/3)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            float bonus = verticalStakeCount >= 3 ? 0.35f : 0.20f;
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.LogPalisade,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = bonus,
                MatchedPartCount = writeCount,
                FeedbackMessage = "🛡️ Kütük Çit (LogPalisade) kazıkları birbirine bağlandı ve mühürlendi!"
            };
        }

        private static MindValidationResult ValidateLogBeam(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float horizRad = MathF.Max(scanRadius, 2.85f);
            float horizRadSq = horizRad * horizRad;
            float minY = float.MaxValue;
            int logCount = 0;
            int overheadBeamCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;
                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx + dz * dz) > horizRadSq || MathF.Abs(p.Position.Y - aimOrigin.Y) > 3.60f) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.FallenTreeLog)
                {
                    logCount++;
                    if (p.ShapeDna.StageByte == (byte)LogPlacementOrientation.OverheadBeam)
                    {
                        overheadBeamCount++;
                    }
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.PlantFiber || p.Kind == LooseBuildPartKind.Stick || p.Kind == LooseBuildPartKind.RoughStoneChunk)
                {
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (logCount < 2)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.LogBeam,
                    FeedbackMessage = $"Kütük Kiriş (LogBeam) için en az 2 adet 2m Ağaç Kütüğü ([R: Üst Çatı Kirişi] + taşıyıcı) yerleştirmelisin! (Şu an: {logCount}/2)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            float bonus = overheadBeamCount >= 1 ? 0.30f : 0.15f;
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.LogBeam,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = bonus,
                MatchedPartCount = writeCount,
                FeedbackMessage = "🏗️ Kütük Kiriş (LogBeam) taşıyıcı tavan bağlantısı doğrulandı ve mühürlendi!"
            };
        }

        private static MindValidationResult ValidateLogCabin(
            Vector3 aimOrigin,
            ReadOnlySpan<LoosePartPoint> allParts,
            Span<int> matchedIndicesOut,
            float scanRadius)
        {
            float horizRad = MathF.Max(scanRadius, 3.65f);
            float horizRadSq = horizRad * horizRad;
            float minY = float.MaxValue;
            int logCount = 0;
            int stoneCount = 0;
            Vector3 centerSum = Vector3.Zero;
            int writeCount = 0;

            for (int i = 0; i < allParts.Length; i++)
            {
                ref readonly LoosePartPoint p = ref allParts[i];
                if (p.BoundStationId != 0u || p.Kind == LooseBuildPartKind.None) continue;
                float dx = p.Position.X - aimOrigin.X;
                float dz = p.Position.Z - aimOrigin.Z;
                if ((dx * dx + dz * dz) > horizRadSq || MathF.Abs(p.Position.Y - aimOrigin.Y) > 4.20f) continue;

                bool relevant = false;
                if (p.Kind == LooseBuildPartKind.FallenTreeLog)
                {
                    logCount++;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.RoughStoneChunk)
                {
                    stoneCount++;
                    relevant = true;
                }
                else if (p.Kind == LooseBuildPartKind.SplitFirewood ||
                         p.Kind == LooseBuildPartKind.Stick ||
                         p.Kind == LooseBuildPartKind.PlantFiber ||
                         p.Kind == LooseBuildPartKind.ClayLump)
                {
                    relevant = true;
                }

                if (relevant)
                {
                    if (p.Position.Y < minY) minY = p.Position.Y;
                    centerSum += p.Position;
                    if (writeCount < matchedIndicesOut.Length) matchedIndicesOut[writeCount++] = i;
                }
            }

            if (logCount < 6)
            {
                return new MindValidationResult
                {
                    IsValid = false,
                    Blueprint = MindStructureBlueprintId.LogCabin,
                    FeedbackMessage = $"Kütük Kulübe (LogCabin) inşası için en az 6 adet 2m Ağaç Kütüğü (FallenTreeLog) dizmelisin! (Şu an: {logCount}/6)"
                };
            }

            Vector3 center = centerSum / Math.Max(1, writeCount);
            return new MindValidationResult
            {
                IsValid = true,
                Blueprint = MindStructureBlueprintId.LogCabin,
                ClusterCenter = new Vector3(center.X, minY, center.Z),
                ClusterBaseY = minY,
                BonusEfficiency01 = 1.0f,
                MatchedPartCount = writeCount,
                HasStoneRing = stoneCount >= 4,
                FeedbackMessage = "🏠 Kütük Kulübe (LogCabin) çatıldı ve mühürlendi! (+Tam Fırtına & Soğuk Barınağı)"
            };
        }
    }

    /// <summary>
    /// Valheim &amp; Sons of the Forest 13 parcali gercek 3B moduler yapi kiti (Assets/Art/Generated/Structures_Modular/*.glb).
    /// </summary>
    public enum ModularBuildPieceKind : byte
    {
        LogBeam2m = 0,
        LogPillar3m = 1,
        PlankWall2x2m = 2,
        PlankDoorway2x2m = 3,
        PlankWindow2x2m = 4,
        PlankFloor2x2m = 5,
        StoneFoundation2x2m = 6,
        StoneArchPillar3m = 7,
        RoofRafter26Deg2x2m = 8,
        RoofRafter45Deg2x2m = 9,
        RoofRidge2m = 10,
        DiagonalBrace2m = 11,
        GableWall45Deg2m = 12
    }

    /// <summary>
    /// Valheim renk kodlu yapisal stabilite kusagi:
    /// Blue = 1.0 (Zemin / Tas Temel), Green &gt;= 0.75, Yellow &gt;= 0.45, Orange &gt;= 0.20, Red &lt; 0.20 (&lt; 0.12 cokme siniri).
    /// </summary>
    public enum ValheimStabilityBand : byte
    {
        Red = 0,
        Orange = 1,
        Yellow = 2,
        Green = 3,
        Blue = 4
    }

    /// <summary>
    /// Sahnedeki veya prosedurel yerleskedeki tekil 3B moduler yapi dugumu (0-GC deger turu).
    /// </summary>
    public struct ModularPlacedPieceNode
    {
        public int InstanceId;
        public ModularBuildPieceKind Kind;
        public BuildStructuralMaterialKind MaterialKind;
        public BuildSectionThickness ThicknessKind;
        public bool ExplicitMaterialAssigned;
        public byte CompletedCourses;
        public byte RequiredCourses;
        public Vector3 Position;
        public Quaternion Rotation;
        public float GroundFloorY;
        public float Health;
        public float MaxHealth;
        public float Stability01;
        public ValheimStabilityBand StabilityBand;
        public float AccumulatedAxialLoadKn;
        public float CompressionCapacityKn;
        public bool IsGrounded;
        public bool IsFalling;
        public bool IsBroken;
        public Vector3 LinearVelocity;
        public Vector3 AngularVelocityRadPerSec;
        public float FallenElapsedSec;
        public int ChunkOwnerKey;
    }

    /// <summary>
    /// Moduler .glb dosyasinin baslik, COLOR_0 niteligi ve sifir-kaplama (0 texture) denetim raporu.
    /// </summary>
    public readonly struct ModularGlbAuditReport
    {
        public readonly bool ExistsOnDisk;
        public readonly bool HasValidGlbHeader;
        public readonly bool HasPositionAttribute;
        public readonly bool HasNormalAttribute;
        public readonly bool HasColor0Attribute;
        public readonly int EmbeddedTextureCount;
        public readonly int EmbeddedImageCount;
        public readonly long FileSizeBytes;
        public readonly string ResolvedPath;

        public ModularGlbAuditReport(
            bool existsOnDisk,
            bool hasValidGlbHeader,
            bool hasPositionAttribute,
            bool hasNormalAttribute,
            bool hasColor0Attribute,
            int embeddedTextureCount,
            int embeddedImageCount,
            long fileSizeBytes,
            string resolvedPath)
        {
            ExistsOnDisk = existsOnDisk;
            HasValidGlbHeader = hasValidGlbHeader;
            HasPositionAttribute = hasPositionAttribute;
            HasNormalAttribute = hasNormalAttribute;
            HasColor0Attribute = hasColor0Attribute;
            EmbeddedTextureCount = embeddedTextureCount;
            EmbeddedImageCount = embeddedImageCount;
            FileSizeBytes = fileSizeBytes;
            ResolvedPath = resolvedPath;
        }
    }

    /// <summary>
    /// Saf C# (0-GC, Unity-bagimsiz) Valheim Miknatisli Kenetlenme + Renk Kodlu Cizge Stabilitesi +
    /// Sons of the Forest 3B Yercekimi &amp; Acisal Tork Yikim Cozucusu.
    /// </summary>
    public static class ValheimSotfModularGraphSolver
    {
        public const int ModularPieceCount = 13;
        public const float CollapseStabilityThreshold = 0.12f;
        public const float OrangeStabilityThreshold = 0.20f;
        public const float YellowStabilityThreshold = 0.45f;
        public const float GreenStabilityThreshold = 0.75f;
        public const float BlueGroundedThreshold = 0.995f;
        public const float SnapCaptureRadiusMeters = 1.45f;
        public const float JointOverlapToleranceMeters = 0.26f;
        public const float GravityAccelMps2 = 9.81f;

        public static string ResolveModularGlbFileName(ModularBuildPieceKind kind) => GetPieceGlbFileName(kind);

        public static string GetPieceGlbFileName(ModularBuildPieceKind kind) => kind switch
        {
            ModularBuildPieceKind.LogBeam2m => "mod_log_beam_2m.glb",
            ModularBuildPieceKind.LogPillar3m => "mod_log_pillar_3m.glb",
            ModularBuildPieceKind.PlankWall2x2m => "mod_plank_wall_2x2m.glb",
            ModularBuildPieceKind.PlankDoorway2x2m => "mod_plank_doorway_2x2m.glb",
            ModularBuildPieceKind.PlankWindow2x2m => "mod_plank_window_2x2m.glb",
            ModularBuildPieceKind.PlankFloor2x2m => "mod_plank_floor_2x2m.glb",
            ModularBuildPieceKind.StoneFoundation2x2m => "mod_stone_foundation_2x2m.glb",
            ModularBuildPieceKind.StoneArchPillar3m => "mod_stone_arch_pillar_3m.glb",
            ModularBuildPieceKind.RoofRafter26Deg2x2m => "mod_roof_rafter_26deg_2x2m.glb",
            ModularBuildPieceKind.RoofRafter45Deg2x2m => "mod_roof_rafter_45deg_2x2m.glb",
            ModularBuildPieceKind.RoofRidge2m => "mod_roof_ridge_2m.glb",
            ModularBuildPieceKind.DiagonalBrace2m => "mod_diagonal_brace_2m.glb",
            ModularBuildPieceKind.GableWall45Deg2m => "mod_gable_wall_45deg_2m.glb",
            _ => "mod_log_beam_2m.glb"
        };

        public static string GetPieceTurkishDisplayName(ModularBuildPieceKind kind) => kind switch
        {
            ModularBuildPieceKind.LogBeam2m => "Soyulmuş Kütük Kiriş (2m)",
            ModularBuildPieceKind.LogPillar3m => "Soyulmuş Kütük Dikme (3m)",
            ModularBuildPieceKind.PlankWall2x2m => "Geçmeli Nordik Kütük Duvar (2x2m)",
            ModularBuildPieceKind.PlankDoorway2x2m => "Kemerli Kapılı Nordik Duvar (2x2m)",
            ModularBuildPieceKind.PlankWindow2x2m => "Ahşap Kepenkli Pencereli Duvar (2x2m)",
            ModularBuildPieceKind.PlankFloor2x2m => "Kirişli Ahşap Döşeme (2x2m)",
            ModularBuildPieceKind.StoneFoundation2x2m => "Etekli Harçlı Taş Subasman (2x2m)",
            ModularBuildPieceKind.StoneArchPillar3m => "Düz Abaküslü Taş Kemer Sütunu (3m)",
            ModularBuildPieceKind.RoofRafter26Deg2x2m => "26° Kademeli Zona Çatı (2x2m)",
            ModularBuildPieceKind.RoofRafter45Deg2x2m => "45° Dik Zona Kaplı Çatı (2x2m)",
            ModularBuildPieceKind.RoofRidge2m => "İskandinav Çatı Mahyası (2m)",
            ModularBuildPieceKind.DiagonalBrace2m => "45° Çapraz Göğüsleme Payandası (2m)",
            ModularBuildPieceKind.GableWall45Deg2m => "45° Üçgen Çatı Alınlık Duvarı (2m)",
            _ => "Modüler Yapı Parçası"
        };

        public static float GetPieceDefaultMaxHealth(ModularBuildPieceKind kind) => kind switch
        {
            ModularBuildPieceKind.StoneFoundation2x2m => 240.0f,
            ModularBuildPieceKind.StoneArchPillar3m => 190.0f,
            ModularBuildPieceKind.LogPillar3m => 135.0f,
            ModularBuildPieceKind.LogBeam2m => 120.0f,
            ModularBuildPieceKind.PlankWall2x2m => 95.0f,
            ModularBuildPieceKind.PlankDoorway2x2m => 90.0f,
            ModularBuildPieceKind.PlankWindow2x2m => 85.0f,
            ModularBuildPieceKind.PlankFloor2x2m => 90.0f,
            ModularBuildPieceKind.RoofRafter26Deg2x2m => 85.0f,
            ModularBuildPieceKind.RoofRafter45Deg2x2m => 85.0f,
            ModularBuildPieceKind.RoofRidge2m => 70.0f,
            ModularBuildPieceKind.DiagonalBrace2m => 80.0f,
            ModularBuildPieceKind.GableWall45Deg2m => 90.0f,
            _ => 90.0f
        };

        public static ModularBuildPieceKind CyclePieceKind(ModularBuildPieceKind current, int delta = 1)
        {
            int next = ((int)current + delta) % ModularPieceCount;
            if (next < 0) next += ModularPieceCount;
            return (ModularBuildPieceKind)next;
        }

        public static ValheimStabilityBand ClassifyStabilityBand(float stability01)
        {
            if (stability01 >= BlueGroundedThreshold) return ValheimStabilityBand.Blue;
            if (stability01 >= GreenStabilityThreshold) return ValheimStabilityBand.Green;
            if (stability01 >= YellowStabilityThreshold) return ValheimStabilityBand.Yellow;
            if (stability01 >= OrangeStabilityThreshold) return ValheimStabilityBand.Orange;
            return ValheimStabilityBand.Red;
        }

        public static bool CanPieceStand(float stability01) => stability01 >= CollapseStabilityThreshold;

        public static void GetStabilityBandRgba(ValheimStabilityBand band, out byte r, out byte g, out byte b, out byte a)
        {
            a = 245;
            switch (band)
            {
                case ValheimStabilityBand.Blue:
                    r = 62; g = 172; b = 255;
                    break;
                case ValheimStabilityBand.Green:
                    r = 68; g = 232; b = 98;
                    break;
                case ValheimStabilityBand.Yellow:
                    r = 248; g = 218; b = 58;
                    break;
                case ValheimStabilityBand.Orange:
                    r = 250; g = 136; b = 42;
                    break;
                default:
                    r = 246; g = 54; b = 54;
                    break;
            }
        }

        public static string GetStabilityBandTurkishName(ValheimStabilityBand band) => band switch
        {
            ValheimStabilityBand.Blue => "MAVİ (Tam Temel Desteği)",
            ValheimStabilityBand.Green => "YEŞİL (Sağlam Taşıyıcı)",
            ValheimStabilityBand.Yellow => "SARI (Orta Yük)",
            ValheimStabilityBand.Orange => "TURUNCU (Kritik Konsol)",
            _ => "KIRMIZI (Yetersiz Destek — Çöker!)"
        };

        public static void GetPieceLocalBounds(ModularBuildPieceKind kind, out Vector3 localMin, out Vector3 localMax)
        {
            switch (kind)
            {
                case ModularBuildPieceKind.LogBeam2m:
                    localMin = new Vector3(-1.04f, 0.00f, -0.13f);
                    localMax = new Vector3(1.04f, 0.26f, 0.13f);
                    break;
                case ModularBuildPieceKind.LogPillar3m:
                    localMin = new Vector3(-0.14f, 0.00f, -0.14f);
                    localMax = new Vector3(0.14f, 3.00f, 0.14f);
                    break;
                case ModularBuildPieceKind.PlankWall2x2m:
                case ModularBuildPieceKind.PlankDoorway2x2m:
                case ModularBuildPieceKind.PlankWindow2x2m:
                    localMin = new Vector3(-1.00f, 0.00f, -0.06f);
                    localMax = new Vector3(1.00f, 2.00f, 0.06f);
                    break;
                case ModularBuildPieceKind.PlankFloor2x2m:
                    localMin = new Vector3(-1.00f, 0.00f, -1.00f);
                    localMax = new Vector3(1.00f, 0.10f, 1.00f);
                    break;
                case ModularBuildPieceKind.StoneFoundation2x2m:
                    localMin = new Vector3(-1.00f, -0.65f, -1.00f);
                    localMax = new Vector3(1.00f, 0.32f, 1.00f);
                    break;
                case ModularBuildPieceKind.StoneArchPillar3m:
                    localMin = new Vector3(-0.26f, 0.00f, -0.22f);
                    localMax = new Vector3(0.26f, 3.00f, 0.22f);
                    break;
                case ModularBuildPieceKind.RoofRafter26Deg2x2m:
                    localMin = new Vector3(-1.00f, 0.00f, -1.05f);
                    localMax = new Vector3(1.00f, 1.14f, 1.02f);
                    break;
                case ModularBuildPieceKind.RoofRafter45Deg2x2m:
                    localMin = new Vector3(-1.00f, 0.00f, -1.05f);
                    localMax = new Vector3(1.00f, 2.14f, 1.02f);
                    break;
                case ModularBuildPieceKind.RoofRidge2m:
                    localMin = new Vector3(-1.02f, -0.02f, -0.34f);
                    localMax = new Vector3(1.02f, 0.28f, 0.34f);
                    break;
                case ModularBuildPieceKind.DiagonalBrace2m:
                    localMin = new Vector3(-0.76f, 0.00f, -0.09f);
                    localMax = new Vector3(0.76f, 1.44f, 0.09f);
                    break;
                case ModularBuildPieceKind.GableWall45Deg2m:
                    localMin = new Vector3(-1.00f, 0.00f, -0.07f);
                    localMax = new Vector3(1.00f, 2.05f, 0.07f);
                    break;
                default:
                    localMin = new Vector3(-0.5f, 0.0f, -0.5f);
                    localMax = new Vector3(0.5f, 1.0f, 0.5f);
                    break;
            }
        }

        public static void ComputeWorldAabb(
            ModularBuildPieceKind kind,
            Vector3 worldPos,
            Quaternion worldRot,
            out Vector3 worldMin,
            out Vector3 worldMax)
        {
            GetPieceLocalBounds(kind, out Vector3 lMin, out Vector3 lMax);
            Vector3 minV = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 maxV = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int mask = 0; mask < 8; mask++)
            {
                Vector3 corner = new Vector3(
                    (mask & 1) == 0 ? lMin.X : lMax.X,
                    (mask & 2) == 0 ? lMin.Y : lMax.Y,
                    (mask & 4) == 0 ? lMin.Z : lMax.Z);
                Vector3 w = worldPos + Vector3.Transform(corner, worldRot);
                minV = Vector3.Min(minV, w);
                maxV = Vector3.Max(maxV, w);
            }

            worldMin = minV;
            worldMax = maxV;
        }

        public static bool DoAabbsTouch(
            Vector3 minA, Vector3 maxA,
            Vector3 minB, Vector3 maxB,
            float tolerance = JointOverlapToleranceMeters)
        {
            return (minA.X - tolerance <= maxB.X && maxA.X + tolerance >= minB.X) &&
                   (minA.Y - tolerance <= maxB.Y && maxA.Y + tolerance >= minB.Y) &&
                   (minA.Z - tolerance <= maxB.Z && maxA.Z + tolerance >= minB.Z);
        }

        public static float DistancePointToAabb(Vector3 point, Vector3 boxMin, Vector3 boxMax)
        {
            float cx = Math.Clamp(point.X, boxMin.X, boxMax.X);
            float cy = Math.Clamp(point.Y, boxMin.Y, boxMax.Y);
            float cz = Math.Clamp(point.Z, boxMin.Z, boxMax.Z);
            float dx = point.X - cx;
            float dy = point.Y - cy;
            float dz = point.Z - cz;
            return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>
        /// Goreli yolla (Application.dataPath + CWD + ust dizin yuruyusu, 0 sabit kodlu mutlak yol) .glb yolunu cozer.
        /// </summary>
        public static string ResolveModularGlbDiskPath(ModularBuildPieceKind kind, string? unityDataPath = null)
        {
            string fileName = GetPieceGlbFileName(kind);
            if (!string.IsNullOrEmpty(unityDataPath))
            {
                string viaData = Path.Combine(unityDataPath, "Art", "Generated", "Structures_Modular", fileName);
                if (File.Exists(viaData)) return viaData;
            }

            string relFromCwd = Path.Combine("Assets", "Art", "Generated", "Structures_Modular", fileName);
            if (File.Exists(relFromCwd)) return Path.GetFullPath(relFromCwd);

            string? probeDir = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 7 && !string.IsNullOrEmpty(probeDir); depth++)
            {
                string candidate = Path.Combine(probeDir, "Assets", "Art", "Generated", "Structures_Modular", fileName);
                if (File.Exists(candidate)) return candidate;
                probeDir = Directory.GetParent(probeDir)?.FullName;
            }

            probeDir = AppContext.BaseDirectory;
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(probeDir); depth++)
            {
                string candidate = Path.Combine(probeDir, "Assets", "Art", "Generated", "Structures_Modular", fileName);
                if (File.Exists(candidate)) return candidate;
                probeDir = Directory.GetParent(probeDir)?.FullName;
            }

            return !string.IsNullOrEmpty(unityDataPath)
                ? Path.Combine(unityDataPath, "Art", "Generated", "Structures_Modular", fileName)
                : relFromCwd;
        }

        /// <summary>
        /// .glb ikili basligini ve JSON semasini okuyarak COLOR_0 varligini ve 0 gomulu kaplama kuralini dogrular.
        /// </summary>
        public static ModularGlbAuditReport AuditModularGlbFile(ModularBuildPieceKind kind, string? unityDataPath = null)
        {
            string path = ResolveModularGlbDiskPath(kind, unityDataPath);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return new ModularGlbAuditReport(false, false, false, false, false, -1, -1, 0L, path);
            }

            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length < 28 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67u)
            {
                return new ModularGlbAuditReport(true, false, false, false, false, -1, -1, bytes.Length, path);
            }

            uint version = BitConverter.ToUInt32(bytes, 4);
            if (version != 2u)
            {
                return new ModularGlbAuditReport(true, false, false, false, false, -1, -1, bytes.Length, path);
            }

            int offset = 12;
            string? jsonText = null;
            bool hasBinChunk = false;
            while (offset + 8 <= bytes.Length)
            {
                int chunkLen = BitConverter.ToInt32(bytes, offset);
                uint chunkType = BitConverter.ToUInt32(bytes, offset + 4);
                int dataStart = offset + 8;
                if (chunkLen < 0 || dataStart + chunkLen > bytes.Length) break;

                if (chunkType == 0x4E4F534Au) // JSON
                {
                    jsonText = Encoding.UTF8.GetString(bytes, dataStart, chunkLen);
                }
                else if (chunkType == 0x004E4942u && chunkLen > 0) // BIN\0
                {
                    hasBinChunk = true;
                }
                offset = dataStart + chunkLen;
            }

            if (string.IsNullOrEmpty(jsonText) || !hasBinChunk)
            {
                return new ModularGlbAuditReport(true, false, false, false, false, -1, -1, bytes.Length, path);
            }

            bool hasPos = jsonText.Contains("\"POSITION\"", StringComparison.Ordinal);
            bool hasNrm = jsonText.Contains("\"NORMAL\"", StringComparison.Ordinal);
            bool hasCol0 = jsonText.Contains("\"COLOR_0\"", StringComparison.Ordinal);
            int texCount = CountJsonArrayObjects(jsonText, "\"textures\"");
            int imgCount = CountJsonArrayObjects(jsonText, "\"images\"");

            return new ModularGlbAuditReport(
                existsOnDisk: true,
                hasValidGlbHeader: true,
                hasPositionAttribute: hasPos,
                hasNormalAttribute: hasNrm,
                hasColor0Attribute: hasCol0,
                embeddedTextureCount: texCount,
                embeddedImageCount: imgCount,
                fileSizeBytes: bytes.Length,
                resolvedPath: path);
        }

        private static int CountJsonArrayObjects(string json, string keyToken)
        {
            int idx = json.IndexOf(keyToken, StringComparison.Ordinal);
            if (idx < 0) return 0;
            int openBracket = json.IndexOf('[', idx + keyToken.Length);
            if (openBracket < 0) return 0;

            int depth = 0;
            int objectCount = 0;
            for (int i = openBracket; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '[') depth++;
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0) break;
                }
                else if (c == '{' && depth == 1)
                {
                    objectCount++;
                }
            }
            return objectCount;
        }

        /// <summary>
        /// Nisan noktasinin yakininda henuz tum kutuk/tas katmanlari dizilmemis (CompletedCourses &lt; RequiredCourses)
        /// bir moduler yapi elemani varsa indeksini doner (-1 = yok).
        /// </summary>
        public static int FindAimedUnfinishedCourseNodeIndex(
            ReadOnlySpan<ModularPlacedPieceNode> nodes,
            Vector3 aimPoint,
            float maxCaptureDist = 1.45f)
        {
            int bestIdx = -1;
            float bestDist = maxCaptureDist;
            for (int i = 0; i < nodes.Length; i++)
            {
                ref readonly ModularPlacedPieceNode n = ref nodes[i];
                if (n.IsBroken || n.IsFalling) continue;
                if (SotfStructuralBuildMechanics.IsPieceFullyConstructed(in n)) continue;

                ComputeWorldAabb(n.Kind, n.Position, n.Rotation, out Vector3 bMin, out Vector3 bMax);
                float d = DistancePointToAabb(aimPoint, bMin, bMax);
                if (d <= bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        public static BuildStructuralMaterialKind ResolveEffectiveNodeMaterial(in ModularPlacedPieceNode node)
        {
            if (!node.ExplicitMaterialAssigned &&
                node.MaterialKind == BuildStructuralMaterialKind.PineTimber &&
                (node.Kind == ModularBuildPieceKind.StoneFoundation2x2m || node.Kind == ModularBuildPieceKind.StoneArchPillar3m))
            {
                return BuildStructuralMaterialKind.RubbleStone;
            }
            return node.MaterialKind;
        }

        public static float ComputePieceMaxHealth(
            ModularBuildPieceKind kind,
            BuildStructuralMaterialKind matKind,
            BuildSectionThickness thickness)
        {
            float baseHp = GetPieceDefaultMaxHealth(kind);
            StructuralMaterialProfile prof = SotfStructuralBuildMechanics.GetMaterialProfile(matKind);
            float matRatio = (kind == ModularBuildPieceKind.StoneFoundation2x2m || kind == ModularBuildPieceKind.StoneArchPillar3m)
                ? (prof.BaseMaxHealth / 240.0f)
                : (prof.BaseMaxHealth / 110.0f);
            float thickMult = thickness switch
            {
                BuildSectionThickness.Slender => 0.68f,
                BuildSectionThickness.HeavyBearing => 1.65f,
                _ => 1.00f
            };
            return MathF.Max(30.0f, baseHp * MathF.Max(0.55f, matRatio) * thickMult);
        }


        public static Quaternion CreateYawQuaternion(float yawDegrees)
        {
            float rad = yawDegrees * (MathF.PI / 180.0f);
            return Quaternion.CreateFromAxisAngle(Vector3.UnitY, rad);
        }

        public static float ExtractYawDegrees(Quaternion q)
        {
            Vector3 fwd = Vector3.Transform(Vector3.UnitZ, q);
            if (fwd.X * fwd.X + fwd.Z * fwd.Z < 1e-5f) return 0.0f;
            float deg = MathF.Atan2(fwd.X, fwd.Z) * (180.0f / MathF.PI);
            if (deg < 0.0f) deg += 360.0f;
            return deg;
        }
    }
}
