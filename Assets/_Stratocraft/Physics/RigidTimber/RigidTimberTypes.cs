#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>Tek-parca yapi elemaninin yasam dongusu (DOK4 Bolum 2 + Faz F1 + Wave 3B PendingFastening).</summary>
    public enum RigidTimberState : byte
    {
        StaticAnchored = 0,
        DynamicActive = 1,
        StaticLooseEntity = 2,
        RestingUnfastened = 3,
        PendingFastening = 4
    }

    /// <summary>
    /// Yapisal bagin yuk tasima rolu (Wave 3B / SPEC 3.2):
    /// - LoadBearingVerticalOrSeat: Direk-&gt;Kiris, Kiris-&gt;Doseme Kalasi, Mertek-&gt;Cati Kaplamasi (alt destek &amp; Ground-Anchor BFS aktarir).
    /// - LateralStitchOnly: Kalas&lt;-&gt;Kalas veya yan yuzey dikis civisi (dikey yuk tasimaz, Ground-Anchor BFS AKTARMAZ!).
    /// </summary>
    public enum StructuralBondLoadRole : byte
    {
        LoadBearingVerticalOrSeat = 0,
        LateralStitchOnly = 1
    }

    /// <summary>Tek-parca yapi elemaninin yapisal rolu.</summary>
    public enum RigidTimberPieceKind : byte
    {
        Log = 0,
        Post = 1,
        Beam = 2,
        Plank = 3,
        Rafter = 4,
        Brace = 5,
        TieBeam = 6,
        RidgeBeam = 7,
        RoofSheathing = 8,
        MasonryBlock = 9,
        ArchVoussoir = 10,
        ArchKeystone = 11,
        FormworkPanel = 12,
        ShoringProp = 13,
        RebarCage = 14,
        ConcreteElement = 15,
        SteelHBeam = 16,
        SteelDeck = 17,
        LadderRungFrame = 18
    }

    /// <summary>
    /// Kanonik 13+1 Agac Turu Katalogu (Faz U1 / DOK1 §1.1 &amp; DOK3 §1):
    /// EN 338 / USDA yogunluk (kuru/yas), elastisite E, egilme f_m, basinc f_c0, kesme f_v, EN 350 curume sinifi ve yanma hizi icin.
    /// </summary>
    public enum TimberWoodSpecies : byte
    {
        Willow = 0,
        Birch = 1,
        Poplar = 2,
        Spruce = 3,
        Pine = 4,
        Cedar = 5,
        Larch = 6,
        Ash = 7,
        Beech = 8,
        Oak = 9,
        Chestnut = 10,
        Walnut = 11,
        Ironwood = 12,
        Palm = 13
    }

    /// <summary>Kalin-ince-kalin yatay kutuk istifi ve lento guvenlik sinifi (Faz U1 / DOK1 §1.3 &amp; §1.5).</summary>
    public enum StackedLogSafetyState : byte
    {
        GreenSafe = 0,
        YellowWarning = 1,
        CrushingOrBendingFailure = 2
    }

    /// <summary>Kalin-ince-kalin kutuk oturtma, derz hava sizintisi, kertik zayiflamasi ve ezilme/egilme degerlendirmesi (0 B GC).</summary>
    public readonly struct StackedLogCourseEvaluation
    {
        public readonly float UpperCenterY;
        public readonly float DiameterRatioUpperToMiddle;
        public readonly float SeamAirLeakPenalty;
        public readonly float StressRatio;
        public readonly StackedLogSafetyState SafetyState;
        public readonly bool HasNotchWeakeningWarning;
        public readonly bool HasPostGrooveWeakeningWarning;

        public StackedLogCourseEvaluation(
            float upperCenterY,
            float diameterRatioUpperToMiddle,
            float seamAirLeakPenalty,
            float stressRatio,
            StackedLogSafetyState safetyState,
            bool hasNotchWeakeningWarning,
            bool hasPostGrooveWeakeningWarning)
        {
            UpperCenterY = upperCenterY;
            DiameterRatioUpperToMiddle = diameterRatioUpperToMiddle;
            SeamAirLeakPenalty = seamAirLeakPenalty;
            StressRatio = stressRatio;
            SafetyState = safetyState;
            HasNotchWeakeningWarning = hasNotchWeakeningWarning;
            HasPostGrooveWeakeningWarning = hasPostGrooveWeakeningWarning;
        }
    }

    /// <summary>Iki tek-parca eleman arasindaki birlesim / kertik / baglanti turu (DOK4 Bolum 4 + Faz F2 + Faz 3.2).</summary>
    public enum TimberJoineryKind : byte
    {
        FrictionOnly = 0,
        SaddleNotch = 1,
        Dovetail = 2,
        Pegged = 3,
        JoistPocket = 4,
        GroovedChannel = 5,
        SideMortisePegged = 6,
        IronNailed = 7,
        RopeLashed = 8,
        MortarBonded = 9,
        DryStoneInterlock = 10,
        KeystoneLock = 11,
        ConcreteMonolithicPour = 12,
        SteelTorqueBolt = 13
    }

    /// <summary>
    /// Tek-parca kutuk/direk uzerinde baltayla acilan gercek 3B marangozluk oyuklari (0 B GC blittable):
    /// - GrooveSectorMask: 8 sekizgen yuzey diliminde (0..7) dikey Pièce-sur-Pièce olugu,
    /// - EndSaddleNotchMask: Yatay kutuk uclarinda (bit0: -Y ucu, bit1: +Y ucu) 3B Eyer Kertigi,
    /// - SideMortise0..3: Kesintisiz ana direkte kat kirisi yan zivana/omuz yuvalari,
    /// - TenonEndMask: Yatay dolgu kutugu uclarinda oluk icine giren inceltilmis zivana dilleri,
    /// - ChinkedSeamMask: Kutuk derzlerinde gorunur kil/lif harc seridi.
    /// </summary>
    public struct PieceCarpentryProfile
    {
        public byte GrooveSectorMask;
        public byte PendingSector;
        public byte PendingHits;
        public byte PendingActionKind; // 1=Groove, 2=SideMortise, 3=EndSaddleNeg, 4=EndSaddlePos
        public byte EndSaddleNotchMask;
        public byte TenonEndMask;      // bit0: -Y tenon, bit1: +Y tenon
        public byte ChinkedSeamMask;
        public byte TopSaddleAxisMask; // bit0: 0/180 deg, bit1: 45/225 deg, bit2: 90/270 deg, bit3: 135/315 deg (tepe kiris besigi)
        public byte SideMortiseCount;
        public float MortiseLocalY0, MortiseLocalY1, MortiseLocalY2, MortiseLocalY3, MortiseLocalY4, MortiseLocalY5, MortiseLocalY6, MortiseLocalY7;
        public byte MortiseSector0, MortiseSector1, MortiseSector2, MortiseSector3, MortiseSector4, MortiseSector5, MortiseSector6, MortiseSector7;

        public readonly bool HasGrooveNearSector(int targetSector)
        {
            int s = ((targetSector % 8) + 8) % 8;
            int prev = (s + 7) & 7;
            int next = (s + 1) & 7;
            return (GrooveSectorMask & ((1 << s) | (1 << prev) | (1 << next))) != 0;
        }

        public readonly bool HasTopSaddleNearSector(int targetSector)
        {
            if (TopSaddleAxisMask == 0) return false;
            int s = ((targetSector % 8) + 8) % 8;
            int axis = s & 3;
            int prevAxis = (axis + 3) & 3;
            int nextAxis = (axis + 1) & 3;
            return (TopSaddleAxisMask & ((1 << axis) | (1 << prevAxis) | (1 << nextAxis))) != 0;
        }

        public void SetTopSaddleForSector(int targetSector)
        {
            int axis = (((targetSector % 8) + 8) % 8) & 3;
            TopSaddleAxisMask |= (byte)(1 << axis);
        }

        public void ClearTopSaddleForSector(int targetSector)
        {
            int axis = (((targetSector % 8) + 8) % 8) & 3;
            TopSaddleAxisMask &= unchecked((byte)~(1 << axis));
        }

        public readonly bool TryFindMortiseNear(int targetSector, float localY, float heightTol, out float snappedLocalY)
        {
            int s = ((targetSector % 8) + 8) % 8;
            for (int i = 0; i < SideMortiseCount; i++)
            {
                byte ms = GetMortiseSector(i);
                float my = GetMortiseLocalY(i);
                int diff = Math.Abs(ms - s);
                if (diff > 4) diff = 8 - diff;
                if (diff <= 1 && MathF.Abs(my - localY) <= heightTol)
                {
                    snappedLocalY = my;
                    return true;
                }
            }
            snappedLocalY = localY;
            return false;
        }

        public readonly byte GetMortiseSector(int index) => index switch
        {
            0 => MortiseSector0,
            1 => MortiseSector1,
            2 => MortiseSector2,
            3 => MortiseSector3,
            4 => MortiseSector4,
            5 => MortiseSector5,
            6 => MortiseSector6,
            _ => MortiseSector7
        };

        public readonly float GetMortiseLocalY(int index) => index switch
        {
            0 => MortiseLocalY0,
            1 => MortiseLocalY1,
            2 => MortiseLocalY2,
            3 => MortiseLocalY3,
            4 => MortiseLocalY4,
            5 => MortiseLocalY5,
            6 => MortiseLocalY6,
            _ => MortiseLocalY7
        };

        public void AddOrUpdateMortise(byte sector, float localY)
        {
            for (int i = 0; i < SideMortiseCount; i++)
            {
                if (GetMortiseSector(i) == sector && MathF.Abs(GetMortiseLocalY(i) - localY) <= 0.40f)
                {
                    SetMortise(i, sector, localY);
                    return;
                }
            }
            int slot = SideMortiseCount < 8 ? SideMortiseCount++ : 7;
            SetMortise(slot, sector, localY);
        }

        public void ShiftAllMortisesLocalY(float addY)
        {
            MortiseLocalY0 += addY;
            MortiseLocalY1 += addY;
            MortiseLocalY2 += addY;
            MortiseLocalY3 += addY;
            MortiseLocalY4 += addY;
            MortiseLocalY5 += addY;
            MortiseLocalY6 += addY;
            MortiseLocalY7 += addY;
        }

        private void SetMortise(int index, byte sector, float localY)
        {
            switch (index)
            {
                case 0: MortiseSector0 = sector; MortiseLocalY0 = localY; break;
                case 1: MortiseSector1 = sector; MortiseLocalY1 = localY; break;
                case 2: MortiseSector2 = sector; MortiseLocalY2 = localY; break;
                case 3: MortiseSector3 = sector; MortiseLocalY3 = localY; break;
                case 4: MortiseSector4 = sector; MortiseLocalY4 = localY; break;
                case 5: MortiseSector5 = sector; MortiseLocalY5 = localY; break;
                case 6: MortiseSector6 = sector; MortiseLocalY6 = localY; break;
                default: MortiseSector7 = sector; MortiseLocalY7 = localY; break;
            }
        }
    }

    /// <summary>Gomulu sutun 4 durumlu geoteknik karar makinesi (DOK4 Bolum 3).</summary>
    public enum SoilEmbedDecision : byte
    {
        ElasticBalanced = 0,
        PlasticTilting = 1,
        GeotechnicalOverturn = 2,
        WoodShaftFracture = 3
    }

    /// <summary>0-GC fizik trace logu icin standart karar / olay kodlari.</summary>
    public enum RigidTimberTraceEventKind : byte
    {
        PieceSpawned = 0,
        PieceSplit = 1,
        SoilEvaluated = 2,
        StaticSolved = 3,
        BondPartialCrack = 4,
        BondFullBreak = 5,
        IslandWakeDynamic = 6,
        PieceSleptLoose = 7,
        CartLoadBound = 8,
        GuardAnomaly = 9
    }

    /// <summary>Agac turune ozgu EN 338 / USDA / EN 350 fiziksel malzeme sabitleri (blittable, 0 B GC).</summary>
    public readonly struct WoodSpeciesSpec
    {
        public readonly float GreenDensityKgPerM3;
        public readonly float DryDensityKgPerM3;
        public readonly float ElasticModulusPa;
        public readonly float BendingStrengthPa;
        public readonly float ShearStrengthPa;
        public readonly float CompressionStrengthPa;
        public readonly byte DecayClassEn350;
        public readonly float BurnRate;
        public readonly float PerpToGrainCompressionStrengthPa;

        public WoodSpeciesSpec(
            float greenDensityKgPerM3,
            float dryDensityKgPerM3,
            float elasticModulusPa,
            float bendingStrengthPa,
            float shearStrengthPa,
            float compressionStrengthPa,
            byte decayClassEn350 = 4,
            float burnRate = 1.0f,
            float perpToGrainCompressionStrengthPa = 0f)
        {
            GreenDensityKgPerM3 = greenDensityKgPerM3;
            DryDensityKgPerM3 = dryDensityKgPerM3;
            ElasticModulusPa = elasticModulusPa;
            BendingStrengthPa = bendingStrengthPa;
            ShearStrengthPa = shearStrengthPa;
            CompressionStrengthPa = compressionStrengthPa;
            DecayClassEn350 = Math.Clamp(decayClassEn350, (byte)1, (byte)5);
            BurnRate = MathF.Max(0.05f, burnRate);
            PerpToGrainCompressionStrengthPa = perpToGrainCompressionStrengthPa > 0f
                ? perpToGrainCompressionStrengthPa
                : compressionStrengthPa * 0.14f;
        }
    }

    /// <summary>14 kanonik agac turu EN 338/USDA/EN 350 fizik sabitleri, nem/curume carpanlari ve kesit formulleri (0 B GC).</summary>
    public static class WoodSpeciesPhysicsLut
    {
        public const int CanonicalSpeciesCount = 14;
        public const float GravityMps2 = 9.81f;
        public const float MinCanonicalLogDiameterM = 0.12f;
        public const float MaxCanonicalLogDiameterM = 0.85f;
        public const float WetStrengthFloorMultiplier = 0.82f;
        public const float FullDecayStrengthFloorMultiplier = 0.40f;

        /// <summary>Alan 2 (COMPLETE_SPEC): Baz yanma/komurlesme hizi (1/sn). Willow ≈ 81 sn, Chestnut ≈ 138 sn, Oak ≈ 163 sn, Ironwood ≈ 309 sn.</summary>
        public const float BaseCharRatePerSec = 0.0085f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Acik havada yagmursuz kuruma hizi (Moisture01/sn).</summary>
        public const float MoistureDryRatePerSec = 0.002f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Yagmur altinda acik kerestenin minimum nem esigi.</summary>
        public const float ExposedRainMinMoisture01 = 0.55f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Curume sari uyari esigi (0.75).</summary>
        public const float DecayWarningThreshold01 = 0.75f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Curume kirilma esigi (0.90).</summary>
        public const float DecayFailureThreshold01 = 0.90f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Don altinda islak (Moisture01 &gt; 0.50) ahsabin kirilganlik carpani.</summary>
        public const float WetFreezeFragilityMultiplier = 0.90f;
        /// <summary>Alan 2 (COMPLETE_SPEC): Yangin sonme oksijen alt siniri.</summary>
        public const float FireExtinctionOxygenFloor = 0.12f;

        // DOK3 §1: USDA Wood Handbook & Eurocode 5 / EN 338 + EN 350 Curume Sinifi (1..5) + Yanma Hizi + Liflere Dik Basinc f_c,90
        private static readonly WoodSpeciesSpec[] Specs =
        {
            // 0 = Willow (Sogut): C16-C24, EN 350 Sinif 5 (cok zayif), hizli yanar, dusuk f_c,90
            new WoodSpeciesSpec(680f,  420f,  7.5e9f, 18e6f, 3.2e6f, 17e6f, decayClassEn350: 5, burnRate: 1.45f, perpToGrainCompressionStrengthPa: 1.85e6f),
            // 1 = Birch (Hus): D35-D40, EN 350 Sinif 5 (cok zayif)
            new WoodSpeciesSpec(940f,  660f, 12.0e9f, 36e6f, 4.5e6f, 30e6f, decayClassEn350: 5, burnRate: 1.15f, perpToGrainCompressionStrengthPa: 5.40e6f),
            // 2 = Poplar (Kavak): C24/D30, EN 350 Sinif 5 (cok zayif)
            new WoodSpeciesSpec(760f,  450f,  9.8e9f, 24e6f, 3.5e6f, 21e6f, decayClassEn350: 5, burnRate: 1.40f, perpToGrainCompressionStrengthPa: 2.30e6f),
            // 3 = Spruce (Ladin): C16-C24, EN 350 Sinif 4 (zayif)
            new WoodSpeciesSpec(690f,  420f, 10.5e9f, 24e6f, 3.8e6f, 21e6f, decayClassEn350: 4, burnRate: 1.28f, perpToGrainCompressionStrengthPa: 2.40e6f),
            // 4 = Pine (Saricam): C16-C30, EN 350 Sinif 4 (orta-zayif), recineli hizli tutusur
            new WoodSpeciesSpec(800f,  510f, 11.0e9f, 28e6f, 4.0e6f, 24e6f, decayClassEn350: 4, burnRate: 1.32f, perpToGrainCompressionStrengthPa: 2.80e6f),
            // 5 = Cedar (Sedir): C14-C18, EN 350 Sinif 2 (dayanikli!)
            new WoodSpeciesSpec(550f,  370f,  8.5e9f, 18e6f, 3.0e6f, 18e6f, decayClassEn350: 2, burnRate: 1.10f, perpToGrainCompressionStrengthPa: 2.20e6f),
            // 6 = Larch (Karacam): C24-C35, EN 350 Sinif 3 (orta-iyi), sıkı lifli
            new WoodSpeciesSpec(860f,  590f, 13.0e9f, 34e6f, 4.5e6f, 29e6f, decayClassEn350: 3, burnRate: 0.92f, perpToGrainCompressionStrengthPa: 4.80e6f),
            // 7 = Ash (Disbudak): D40-D50, EN 350 Sinif 5 (zayif), sok emici sert yaprakli
            new WoodSpeciesSpec(950f,  690f, 13.0e9f, 46e6f, 5.0e6f, 34e6f, decayClassEn350: 5, burnRate: 0.88f, perpToGrainCompressionStrengthPa: 7.40e6f),
            // 8 = Beech (Kayin): D40-D60, EN 350 Sinif 5 (zayif), yuksek yogunluk
            new WoodSpeciesSpec(1020f, 730f, 14.5e9f, 48e6f, 5.2e6f, 36e6f, decayClassEn350: 5, burnRate: 0.82f, perpToGrainCompressionStrengthPa: 8.20e6f),
            // 9 = Oak (Mese): D30-D40, EN 350 Sinif 2 (dayanikli!), oz isinlariyla yuksek f_c,90
            new WoodSpeciesSpec(1000f, 720f, 12.0e9f, 40e6f, 5.0e6f, 34e6f, decayClassEn350: 2, burnRate: 0.72f, perpToGrainCompressionStrengthPa: 7.80e6f),
            // 10 = Chestnut (Kestane): D30-D35, EN 350 Sinif 2 (dayanikli!)
            new WoodSpeciesSpec(840f,  580f, 10.0e9f, 34e6f, 4.4e6f, 28e6f, decayClassEn350: 2, burnRate: 0.85f, perpToGrainCompressionStrengthPa: 5.80e6f),
            // 11 = Walnut (Ceviz): D30-D35, EN 350 Sinif 3 (orta)
            new WoodSpeciesSpec(890f,  610f, 11.0e9f, 35e6f, 4.6e6f, 30e6f, decayClassEn350: 3, burnRate: 0.80f, perpToGrainCompressionStrengthPa: 6.40e6f),
            // 12 = Ironwood (Demir Agaci): D70, EN 350 Sinif 1 (cok dayanikli), cok yavas yanar
            new WoodSpeciesSpec(1200f, 950f, 16.0e9f, 65e6f, 7.5e6f, 52e6f, decayClassEn350: 1, burnRate: 0.38f, perpToGrainCompressionStrengthPa: 12.50e6f),
            // 13 = Palm (Kiyi Palmiyesi): Lifli govde, EN 350 Sinif 4 (zayif)
            new WoodSpeciesSpec(780f,  480f,  6.5e9f, 16e6f, 2.8e6f, 15e6f, decayClassEn350: 4, burnRate: 1.22f, perpToGrainCompressionStrengthPa: 1.75e6f)
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static WoodSpeciesSpec Get(TimberWoodSpecies species)
        {
            int idx = (int)species;
            if ((uint)idx >= (uint)Specs.Length)
            {
                idx = (int)TimberWoodSpecies.Pine;
            }
            return Specs[idx];
        }

        /// <summary>Kanonik TimberWoodSpecies -&gt; MaterialIdCatalog eslemesi (geri uyumlu SpiritWood/OakWood/Ironwood + 11 yeni ID).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte ToMaterialId(TimberWoodSpecies species) => species switch
        {
            TimberWoodSpecies.Willow => MaterialIdCatalog.SpiritWood,
            TimberWoodSpecies.Birch => MaterialIdCatalog.BirchWood,
            TimberWoodSpecies.Poplar => MaterialIdCatalog.PoplarWood,
            TimberWoodSpecies.Spruce => MaterialIdCatalog.SpruceWood,
            TimberWoodSpecies.Pine => MaterialIdCatalog.PineWood,
            TimberWoodSpecies.Cedar => MaterialIdCatalog.CedarWood,
            TimberWoodSpecies.Larch => MaterialIdCatalog.LarchWood,
            TimberWoodSpecies.Ash => MaterialIdCatalog.AshWood,
            TimberWoodSpecies.Beech => MaterialIdCatalog.BeechWood,
            TimberWoodSpecies.Oak => MaterialIdCatalog.OakWood,
            TimberWoodSpecies.Chestnut => MaterialIdCatalog.ChestnutWood,
            TimberWoodSpecies.Walnut => MaterialIdCatalog.WalnutWood,
            TimberWoodSpecies.Ironwood => MaterialIdCatalog.Ironwood,
            TimberWoodSpecies.Palm => MaterialIdCatalog.PalmWood,
            _ => MaterialIdCatalog.OakWood
        };

        /// <summary>Kanonik MaterialIdCatalog -&gt; TimberWoodSpecies ters eslemesi (1:1 kayipsiz).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryFromMaterialId(byte materialId, out TimberWoodSpecies species)
        {
            switch (materialId)
            {
                case MaterialIdCatalog.SpiritWood:
                    species = TimberWoodSpecies.Willow;
                    return true;
                case MaterialIdCatalog.BirchWood:
                    species = TimberWoodSpecies.Birch;
                    return true;
                case MaterialIdCatalog.PoplarWood:
                    species = TimberWoodSpecies.Poplar;
                    return true;
                case MaterialIdCatalog.SpruceWood:
                    species = TimberWoodSpecies.Spruce;
                    return true;
                case MaterialIdCatalog.PineWood:
                    species = TimberWoodSpecies.Pine;
                    return true;
                case MaterialIdCatalog.CedarWood:
                    species = TimberWoodSpecies.Cedar;
                    return true;
                case MaterialIdCatalog.LarchWood:
                    species = TimberWoodSpecies.Larch;
                    return true;
                case MaterialIdCatalog.AshWood:
                    species = TimberWoodSpecies.Ash;
                    return true;
                case MaterialIdCatalog.BeechWood:
                    species = TimberWoodSpecies.Beech;
                    return true;
                case MaterialIdCatalog.OakWood:
                    species = TimberWoodSpecies.Oak;
                    return true;
                case MaterialIdCatalog.ChestnutWood:
                    species = TimberWoodSpecies.Chestnut;
                    return true;
                case MaterialIdCatalog.WalnutWood:
                    species = TimberWoodSpecies.Walnut;
                    return true;
                case MaterialIdCatalog.Ironwood:
                    species = TimberWoodSpecies.Ironwood;
                    return true;
                case MaterialIdCatalog.PalmWood:
                    species = TimberWoodSpecies.Palm;
                    return true;
                default:
                    species = TimberWoodSpecies.Oak;
                    return false;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberWoodSpecies FromMaterialIdOrDefault(byte materialId, TimberWoodSpecies fallback = TimberWoodSpecies.Oak)
        {
            return TryFromMaterialId(materialId, out TimberWoodSpecies resolved) ? resolved : fallback;
        }

        /// <summary>0-GC string literal olarak agac turunun Turkce adini doner.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetTurkishName(TimberWoodSpecies species) => species switch
        {
            TimberWoodSpecies.Willow => "Söğüt",
            TimberWoodSpecies.Birch => "Huş",
            TimberWoodSpecies.Poplar => "Kavak",
            TimberWoodSpecies.Spruce => "Ladin",
            TimberWoodSpecies.Pine => "Sarıçam",
            TimberWoodSpecies.Cedar => "Sedir",
            TimberWoodSpecies.Larch => "Karaçam",
            TimberWoodSpecies.Ash => "Dişbudak",
            TimberWoodSpecies.Beech => "Kayın",
            TimberWoodSpecies.Oak => "Meşe",
            TimberWoodSpecies.Chestnut => "Kestane",
            TimberWoodSpecies.Walnut => "Ceviz",
            TimberWoodSpecies.Ironwood => "Demir Ağacı",
            TimberWoodSpecies.Palm => "Kıyı Palmiyesi",
            _ => "Meşe"
        };

        /// <summary>
        /// USDA Wood Handbook nem-mukavemet carpani: lerp(0.82, 1.0, 1 - Moisture01).
        /// Moisture01 = 1.0 (taze yas) -&gt; 0.82; Moisture01 = 0.0 (tam kuru) -&gt; 1.00.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateMoistureStrengthMultiplier(float moisture01)
        {
            float dryFraction = 1.0f - Math.Clamp(moisture01, 0.0f, 1.0f);
            return WetStrengthFloorMultiplier + (1.0f - WetStrengthFloorMultiplier) * dryFraction;
        }

        /// <summary>
        /// EN 350 curume mukavemet carpani (DOK1 U1-5): Decay01 = 0 -&gt; 1.00; Decay01 = 1 -&gt; 0.40 (%40 kalan kapasite).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateDecayStrengthMultiplier(float decay01)
        {
            float clamped = Math.Clamp(decay01, 0.0f, 1.0f);
            return 1.0f - (1.0f - FullDecayStrengthFloorMultiplier) * clamped;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateEffectiveStrengthMultiplier(float moisture01, float decay01 = 0.0f)
        {
            return EvaluateMoistureStrengthMultiplier(moisture01) * EvaluateDecayStrengthMultiplier(decay01);
        }

        /// <summary>
        /// Alan 2: EN 350 curumeye tabi tum ahsap yapi elemani turleri (RoofSheathing ve LadderRungFrame dahil, 0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDecayableWoodPieceKind(RigidTimberPieceKind kind) => kind is
            RigidTimberPieceKind.Log or
            RigidTimberPieceKind.Post or
            RigidTimberPieceKind.Beam or
            RigidTimberPieceKind.Plank or
            RigidTimberPieceKind.Rafter or
            RigidTimberPieceKind.Brace or
            RigidTimberPieceKind.TieBeam or
            RigidTimberPieceKind.RidgeBeam or
            RigidTimberPieceKind.RoofSheathing or
            RigidTimberPieceKind.LadderRungFrame;

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #9): Dis yuzey siva/chinking katmanina gore yangin koruma carpani (0 B GC).
        /// Ciplak = 1.00x, Chinked (Stage 1-2) = 0.65x, Plastered (Stage 3-4) = 0.25x.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateFireShieldMultiplier(byte wallPlasterStage)
        {
            if (wallPlasterStage >= 3) return 0.25f;
            if (wallPlasterStage >= 1) return 0.65f;
            return 1.00f;
        }

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #9): Komurlesme derinligine (CharDepth01: 0..1) bagli kalici dayanim carpani (1.0 -&gt; 0.50).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateCharStrengthMultiplier(float charDepth01)
        {
            return 1.0f - (0.50f * Math.Clamp(charDepth01, 0.0f, 1.0f));
        }

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #9): CharDepth01 += 0.0085f * species.BurnRate * shieldMult * dt (0 B GC).
        /// Yagmur/su veya O2 &lt; 0.12 durumunda yangin ilerlemez (soner).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepWoodCharDepth01(
            TimberWoodSpecies species,
            float currentCharDepth01,
            byte wallPlasterStage,
            float dtSeconds,
            bool isOnFire,
            float oxygen01 = 0.21f,
            bool isRainingOrWet = false)
        {
            float cur = Math.Clamp(currentCharDepth01, 0.0f, 1.0f);
            if (!isOnFire || dtSeconds <= 0.0f || cur >= 1.0f || isRainingOrWet || oxygen01 < FireExtinctionOxygenFloor)
            {
                return cur;
            }

            float burnRate = Get(species).BurnRate;
            float shieldMult = EvaluateFireShieldMultiplier(wallPlasterStage);
            return Math.Clamp(cur + (BaseCharRatePerSec * burnRate * shieldMult * dtSeconds), 0.0f, 1.0f);
        }

        /// <summary>
        /// Alan 2 (COMPLETE_SPEC #12-#13): Yagmurda Moisture01 = max(cur, 0.55), kuru havada 0.002/sn kuruma (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepWoodMoisture01(float currentMoisture01, bool isRainingExposed, float dtSeconds)
        {
            float cur = Math.Clamp(currentMoisture01, 0.0f, 1.0f);
            if (isRainingExposed)
            {
                return MathF.Max(cur, ExposedRainMinMoisture01);
            }
            if (dtSeconds <= 0.0f)
            {
                return cur;
            }
            return Math.Clamp(cur - (MoistureDryRatePerSec * dtSeconds), 0.0f, 1.0f);
        }

        /// <summary>
        /// EN 350 Sinif 1..5 dogal dayaniklilik sinifina gore yagmur/bataklik/su temasinda curume (Decay01: 0..1) ilerlemesi (0 B GC).
        /// Alan 2 COMPLETE_SPEC #12 dengesi (1 oyun gunu = 3600 sn):
        /// Sinif 5 tam islak havada ~2.3-2.5 oyun gunu, zemin/su temasinda (1.85x) ~1.25-1.34 oyun gunu.
        /// Kuru/korunakli ortamlarda (wetness01 &lt;= 0.25) curume ilerlemez.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepWoodDecay01(
            TimberWoodSpecies species,
            float currentDecay01,
            float wetness01,
            float deltaTimeSeconds,
            bool isGroundOrWaterContact = false)
        {
            return StepWoodDecay01(
                species,
                currentDecay01,
                wetness01,
                deltaTimeSeconds,
                isGroundOrWaterContact,
                ambientTempCelsius: 20.0f);
        }

        /// <summary>
        /// Alan 2 COMPLETE_SPEC #12 &amp; #14: Don kilidi (T &lt;= 0 C -&gt; 0.0x) destekli EN 350 curume ilerleticisi (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float StepWoodDecay01(
            TimberWoodSpecies species,
            float currentDecay01,
            float wetness01,
            float deltaTimeSeconds,
            bool isGroundOrWaterContact,
            float ambientTempCelsius)
        {
            float cur = Math.Clamp(currentDecay01, 0.0f, 1.0f);
            if (deltaTimeSeconds <= 0.0f || cur >= 1.0f || ambientTempCelsius <= 0.0f)
            {
                return cur;
            }

            float clampedWet = Math.Clamp(wetness01, 0.0f, 1.0f);
            if (clampedWet <= 0.25f)
            {
                return cur;
            }

            byte decayClass = Get(species).DecayClassEn350;
            float classRatePerSec = decayClass switch
            {
                1 => 0.0000005f, // Ironwood: neredeyse bagisik (>500 oyun gunu)
                2 => 0.0000050f, // Cedar, Oak, Chestnut: dogal cok dayanikli (~55 oyun gunu)
                3 => 0.0000150f, // Larch, Walnut: orta-iyi dayanikli (~18 oyun gunu)
                4 => 0.0000540f, // Spruce, Pine, Palm: zayif (~5.1 oyun gunu)
                _ => 0.0001200f  // Sinif 5 (Willow, Birch, Poplar, Ash, Beech): ~2.3-2.5 oyun gunu (havada) / ~1.25 oyun gunu (zemin/su)
            };

            float excessWetFactor = (clampedWet - 0.25f) / 0.75f;
            float contactMult = isGroundOrWaterContact ? (decayClass >= 4 ? 1.85f : 1.25f) : 1.0f;
            return Math.Clamp(cur + classRatePerSec * excessWetFactor * contactMult * deltaTimeSeconds, 0.0f, 1.0f);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float EvaluateDensityKgPerM3(TimberWoodSpecies species, float moisture01)
        {
            WoodSpeciesSpec spec = Get(species);
            float m = Math.Clamp(moisture01, 0.0f, 1.0f);
            return spec.DryDensityKgPerM3 + (spec.GreenDensityKgPerM3 - spec.DryDensityKgPerM3) * m;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeCylinderMassKg(TimberWoodSpecies species, float lengthMeters, float diameterMeters, bool isDry = false)
        {
            float l = MathF.Max(0.10f, lengthMeters);
            float r = MathF.Max(0.03f, diameterMeters * 0.5f);
            float volume = MathF.PI * r * r * l;
            WoodSpeciesSpec spec = Get(species);
            float density = isDry ? spec.DryDensityKgPerM3 : spec.GreenDensityKgPerM3;
            return volume * density;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeCylinderMassKg(TimberWoodSpecies species, float lengthMeters, float diameterMeters, float moisture01)
        {
            float l = MathF.Max(0.10f, lengthMeters);
            float r = MathF.Max(0.03f, diameterMeters * 0.5f);
            float volume = MathF.PI * r * r * l;
            return volume * EvaluateDensityKgPerM3(species, moisture01);
        }

        /// <summary>Konik incelmeli (dip D_dip, tepe D_top) kesik koni tomruk kutlesi: V = (pi * L / 12) * (D_dip^2 + D_dip*D_top + D_top^2).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeTaperedFrustumMassKg(
            TimberWoodSpecies species,
            float lengthMeters,
            float baseDiameterMeters,
            float topDiameterMeters,
            float moisture01 = 1.0f)
        {
            float l = MathF.Max(0.10f, lengthMeters);
            float d0 = MathF.Max(0.06f, baseDiameterMeters);
            float d1 = MathF.Max(0.06f, topDiameterMeters);
            float volume = (MathF.PI * l / 12.0f) * (d0 * d0 + d0 * d1 + d1 * d1);
            return volume * EvaluateDensityKgPerM3(species, moisture01);
        }

        /// <summary>Dairesel kesit atalet momenti I = pi * b^4 / 64 (m^4).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeSecondMomentOfArea(float diameterMeters)
        {
            float b = MathF.Max(0.06f, diameterMeters);
            float b2 = b * b;
            return (MathF.PI * b2 * b2) / 64.0f;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeEffectiveBendingStrengthPa(TimberWoodSpecies species, float moisture01, float decay01 = 0.0f)
        {
            return Get(species).BendingStrengthPa * EvaluateEffectiveStrengthMultiplier(moisture01, decay01);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeEffectiveCompressionStrengthPa(TimberWoodSpecies species, float moisture01, float decay01 = 0.0f)
        {
            return Get(species).CompressionStrengthPa * EvaluateEffectiveStrengthMultiplier(moisture01, decay01);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeEffectiveElasticModulusPa(TimberWoodSpecies species, float moisture01, float decay01 = 0.0f)
        {
            return Get(species).ElasticModulusPa * EvaluateEffectiveStrengthMultiplier(moisture01, decay01);
        }

        /// <summary>Ahsap govde kirilma momenti M_y = f_b * pi * b^3 / 32 (N*m).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeYieldMomentNm(TimberWoodSpecies species, float diameterMeters)
        {
            float b = MathF.Max(0.06f, diameterMeters);
            WoodSpeciesSpec spec = Get(species);
            return spec.BendingStrengthPa * (MathF.PI * b * b * b) / 32.0f;
        }

        /// <summary>Nem ve EN 350 curume etkili ahsap govde kirilma momenti M_y (N*m).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeYieldMomentNm(TimberWoodSpecies species, float diameterMeters, float moisture01, float decay01 = 0.0f)
        {
            return ComputeYieldMomentNm(species, diameterMeters) * EvaluateEffectiveStrengthMultiplier(moisture01, decay01);
        }

        /// <summary>Eksenel sutun ezilme kapasitesi F_c0 = f_c0,eff * (pi * d^2 / 4) (N).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeAxialCompressionCapacityN(TimberWoodSpecies species, float diameterMeters, float moisture01 = 0.0f, float decay01 = 0.0f)
        {
            float d = MathF.Max(0.06f, diameterMeters);
            float area = (MathF.PI * 0.25f) * d * d;
            return ComputeEffectiveCompressionStrengthPa(species, moisture01, decay01) * area;
        }

        /// <summary>DOK1 §1.3 #5: Farkli capta ust uste oturan iki kutugun teget merkez yuksekligi: Y_ust = Y_alt + 0.48 * (D_alt + D_ust).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeStackedLogCenterY(float lowerCenterY, float lowerDiameterM, float upperDiameterM)
        {
            float dLow = Math.Clamp(lowerDiameterM, MinCanonicalLogDiameterM, MaxCanonicalLogDiameterM);
            float dUp = Math.Clamp(upperDiameterM, MinCanonicalLogDiameterM, MaxCanonicalLogDiameterM);
            return lowerCenterY + 0.48f * (dLow + dUp);
        }

        /// <summary>DOK1 §1.3 #5: Ardisik iki kutuk arasinda |D_alt - D_ust| &gt; 8 cm ise ekstra chinking yoksa +0.25 hava sizinti katsayisi.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeSeamAirLeakPenalty(float lowerDiameterM, float upperDiameterM, bool hasExtraChinking = false)
        {
            if (hasExtraChinking)
            {
                return 0.0f;
            }
            return MathF.Abs(lowerDiameterM - upperDiameterM) > 0.08f ? 0.25f : 0.0f;
        }

        /// <summary>
        /// Kalin-ince-kalin yatay kutuk dizilimi, lento acikligi ve ince direk olugu icin Eurocode 5 liflere dik ezilme + egilme cozucusu (0 B GC).
        /// (DOK1 §1.3 #5 ve §1.5 U1-1, U1-2, U1-3).
        /// </summary>
        public static StackedLogCourseEvaluation EvaluateStackedLogCourse(
            TimberWoodSpecies middleSpecies,
            float middleDiameterM,
            float lowerDiameterM,
            float upperDiameterM,
            float lowerCenterY,
            float wallOrSpanLengthM,
            float overheadTotalLoadKg,
            bool isGroovedPostSupported,
            bool isUnsupportedLintelSpan = false,
            float postDiameterM = 0.36f,
            float moisture01 = 0.20f,
            float decay01 = 0.0f,
            bool hasExtraChinking = false)
        {
            float dMid = Math.Clamp(middleDiameterM, MinCanonicalLogDiameterM, MaxCanonicalLogDiameterM);
            float dLow = Math.Clamp(lowerDiameterM, MinCanonicalLogDiameterM, MaxCanonicalLogDiameterM);
            float dUp = Math.Clamp(upperDiameterM, MinCanonicalLogDiameterM, MaxCanonicalLogDiameterM);
            float spanL = MathF.Max(0.50f, wallOrSpanLengthM);

            float upperY = ComputeStackedLogCenterY(lowerCenterY, dMid, dUp);
            float diamRatio = dUp / dMid;
            float airLeak = MathF.Max(
                ComputeSeamAirLeakPenalty(dLow, dMid, hasExtraChinking),
                ComputeSeamAirLeakPenalty(dMid, dUp, hasExtraChinking));

            bool notchWarn = !isGroovedPostSupported && diamRatio > 1.80f;
            bool postGrooveWarn = isGroovedPostSupported && dMid > MathF.Max(0.10f, postDiameterM) * 1.80f;

            WoodSpeciesSpec spec = Get(middleSpecies);
            float effMult = EvaluateEffectiveStrengthMultiplier(moisture01, decay01);
            float overheadForceN = MathF.Max(0.0f, overheadTotalLoadKg) * GravityMps2;
            float selfMassKg = ComputeCylinderMassKg(middleSpecies, spanL, dMid, moisture01);
            float selfForceN = selfMassKg * GravityMps2;

            // Direksiz yigma (canti/eyer kertikli) duvarda kendisinden >1.8x kalin kutuk tasimak bogaz kesitini zayiflatir
            float notchNeckFactor = 1.0f;
            if (!isGroovedPostSupported && diamRatio > 1.40f)
            {
                notchNeckFactor = Math.Clamp(1.0f - 0.24f * (diamRatio - 1.40f), 0.28f, 1.0f);
            }

            // 1) Liflere dik teget ezilme (Eurocode 5 EN 1995-1-1 f_c,90 + cap uyumsuzlugu gerilme yigilmasi)
            float contactStripWidthM = 0.12f * MathF.Min(dMid, dUp) * notchNeckFactor;
            float bearingAreaM2 = MathF.Max(0.005f, contactStripWidthM * spanL);
            float mismatchConcentration = MathF.Max(1.0f, MathF.Pow(diamRatio, 0.85f));
            if (!isGroovedPostSupported && diamRatio > 2.50f)
            {
                mismatchConcentration *= 1.35f;
            }
            float fc90EffPa = spec.PerpToGrainCompressionStrengthPa * effMult;
            float maxBearingForceN = MathF.Max(100.0f, (fc90EffPa * bearingAreaM2) / mismatchConcentration);
            float crushRatio = (overheadForceN + selfForceN * 0.5f) / maxBearingForceN;

            // 2) Kapi/pencere ustu acik lento egilmesi ve bel verme (I = pi*d^4/64, M_y = f_m * pi * d_eff^3 / 32)
            float bendRatio = 0.0f;
            if (isUnsupportedLintelSpan)
            {
                float effBendingDiam = dMid * (isGroovedPostSupported ? 0.80f : MathF.Min(0.76f, notchNeckFactor));
                float yieldMomentNm = ComputeYieldMomentNm(middleSpecies, effBendingDiam, moisture01, decay01);
                float appliedMomentNm = (overheadForceN * spanL) / 4.5f + (selfForceN * spanL) / 8.0f;
                float momentRatio = appliedMomentNm / MathF.Max(50.0f, yieldMomentNm);

                // Euler-Bernoulli I = pi * d^4 / 64 aciklik ortasi sehim (bel verme) orani
                float secondMomentI = ComputeSecondMomentOfArea(effBendingDiam);
                float effElasticPa = ComputeEffectiveElasticModulusPa(middleSpecies, moisture01, decay01);
                float flexuralRigidityEI = MathF.Max(100.0f, effElasticPa * secondMomentI);
                float midspanSagM = ((overheadForceN * spanL * spanL * spanL) / (48.0f * flexuralRigidityEI)) +
                                    ((5.0f * selfForceN * spanL * spanL * spanL) / (384.0f * flexuralRigidityEI));
                float maxAllowableSagM = MathF.Max(0.012f, spanL / 140.0f);
                float sagFailureRatio = midspanSagM / maxAllowableSagM;

                bendRatio = MathF.Max(momentRatio, sagFailureRatio);
            }

            float totalStressRatio = MathF.Max(crushRatio, bendRatio);
            StackedLogSafetyState state;
            if (totalStressRatio > 1.00f)
            {
                state = StackedLogSafetyState.CrushingOrBendingFailure;
            }
            else if (totalStressRatio >= 0.75f || notchWarn || postGrooveWarn)
            {
                state = StackedLogSafetyState.YellowWarning;
            }
            else
            {
                state = StackedLogSafetyState.GreenSafe;
            }

            return new StackedLogCourseEvaluation(
                upperCenterY: upperY,
                diameterRatioUpperToMiddle: diamRatio,
                seamAirLeakPenalty: airLeak,
                stressRatio: totalStressRatio,
                safetyState: state,
                hasNotchWeakeningWarning: notchWarn,
                hasPostGrooveWeakeningWarning: postGrooveWarn);
        }

        /// <summary>Silindir ekseni yerel Y ekseni kabul edilerek diyagonal ters atalet tensoru (1/Ix, 1/Iy, 1/Iz).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector3 ComputeLocalInvInertiaCylinderY(float massKg, float lengthMeters, float diameterMeters)
        {
            float m = MathF.Max(1.0f, massKg);
            float l = MathF.Max(0.10f, lengthMeters);
            float r = MathF.Max(0.03f, diameterMeters * 0.5f);
            float iy = 0.5f * m * r * r;
            float ixz = (1.0f / 12.0f) * m * (3.0f * r * r + l * l);
            return new Vector3(
                1.0f / MathF.Max(1e-4f, ixz),
                1.0f / MathF.Max(1e-4f, iy),
                1.0f / MathF.Max(1e-4f, ixz));
        }
    }

    /// <summary>
    /// Tek-parca rijit/elastik yapi elemani (DOK1 TP-01..TP-06, DOK4 Bolum 1).
    /// Asla baska kutukle kaynasmaz; kirildiginda SplitParentId ile ayri kalici parcalar uretir.
    /// </summary>
    public struct RigidStructurePiece
    {
        public uint PieceId;
        public uint SplitParentId;
        public int IslandId;
        public RigidTimberState State;
        public RigidTimberPieceKind Kind;
        public TimberWoodSpecies Species;
        public TimberJoineryKind NotchFlags;
        public const byte FlagIsDry = 1 << 0;
        public const byte FlagGroundedAnchor = 1 << 1;
        public const byte FlagSplitFragment = 1 << 2;
        public const byte FlagFracturedDebris = 1 << 4;

        public byte Flags; // bit0: IsDry, bit1: IsGroundedAnchor, bit2: IsSplitFragment, bit4: FlagFracturedDebris

        public float LengthM;
        public float DiameterM;
        public float MassKg;
        public float InvMass;

        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 LinearVelocity;
        public Vector3 AngularVelocity;
        public Vector3 InvInertiaLocal;
        public Vector3 HalfExtents;

        public float PlasticTiltRad;
        public float VisualSagMeters;
        public float Damage01;
        public float SleepTimerSec;
        public float GravityDeltaFromOne; // 0f == 1.0f standart yercekimi
        public float CustomFrictionMu;    // <= 0f ise varsayilan 0.42f kullanilir

        public readonly float EffectiveGravityScale => 1.0f + GravityDeltaFromOne;
        public readonly float EffectiveFrictionMu => CustomFrictionMu > 0.001f ? CustomFrictionMu : 0.42f;

        public static RigidStructurePiece Create(
            uint pieceId,
            RigidTimberPieceKind kind,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            Vector3 position,
            Quaternion rotation,
            RigidTimberState initialState = RigidTimberState.StaticAnchored,
            TimberJoineryKind notchFlags = TimberJoineryKind.FrictionOnly,
            uint splitParentId = 0,
            bool isDry = false)
        {
            float clampedL = MathF.Max(0.25f, lengthM);
            float clampedD = MathF.Max(0.08f, diameterM);
            float mass = WoodSpeciesPhysicsLut.ComputeCylinderMassKg(species, clampedL, clampedD, isDry);
            return new RigidStructurePiece
            {
                PieceId = pieceId,
                SplitParentId = splitParentId,
                IslandId = 0,
                State = initialState,
                Kind = kind,
                Species = species,
                NotchFlags = notchFlags,
                Flags = (byte)((isDry ? 1 : 0) | (splitParentId != 0 ? 4 : 0)),
                LengthM = clampedL,
                DiameterM = clampedD,
                MassKg = mass,
                InvMass = (initialState == RigidTimberState.StaticAnchored || initialState == RigidTimberState.PendingFastening)
                    ? 0.0f
                    : (1.0f / MathF.Max(1.0f, mass)),
                Position = position,
                Rotation = Quaternion.Normalize(rotation),
                LinearVelocity = Vector3.Zero,
                AngularVelocity = Vector3.Zero,
                InvInertiaLocal = WoodSpeciesPhysicsLut.ComputeLocalInvInertiaCylinderY(mass, clampedL, clampedD),
                HalfExtents = new Vector3(clampedD * 0.5f, clampedL * 0.5f, clampedD * 0.5f),
                PlasticTiltRad = 0f,
                VisualSagMeters = 0f,
                Damage01 = 0f,
                SleepTimerSec = 0f
            };
        }
    }

    /// <summary>Gomulu dikey sutunun 4-yonlu zemin derinligi ve Broms/Winkler O(1) direnc profili (DOK4 Bolum 3).</summary>
    public struct SoilEmbedProfile
    {
        public uint PieceId;
        public float EmbedDepthM;
        public float DirDepthPosX;
        public float DirDepthNegX;
        public float DirDepthPosZ;
        public float DirDepthNegZ;

        public byte DirSoilMatPosX;
        public byte DirSoilMatNegX;
        public byte DirSoilMatPosZ;
        public byte DirSoilMatNegZ;

        public float CompactionFactor; // 0.35 (gevsek) .. 1.0 (tokmakla sikistirilmis)
        public byte HasStoneCollar;    // 1 ise IBC 1807.3.2.2 yuzey kisiti aktif
        public SoilEmbedDecision LastDecision;

        public float PivotDepthZr;
        public float ResistMomentPosX;
        public float ResistMomentNegX;
        public float ResistMomentPosZ;
        public float ResistMomentNegZ;

        public float RotStiffnessPosX;
        public float RotStiffnessNegX;
        public float RotStiffnessPosZ;
        public float RotStiffnessNegZ;

        public float AsymmetricPushX;
        public float AsymmetricPushZ;
        public float LastDriveMomentNm;
        public float LastEffectiveResistMomentNm;
        public float LastWoodYieldMomentNm;
        public float LastTiltAngleRad;
        public float OverturnDirX;
        public float OverturnDirZ;
    }

    /// <summary>
    /// Reduced-AEM 4-koseli kirilabilir temas/kertik arayuzu (DOK4 Bolum 4).
    /// Tek merkez joint yerine 4 kose noktasi ile dogal egilme momenti ve kismi catlama->devrilme uretir.
    /// </summary>
    public struct CornerBond4Interface
    {
        public uint BondId;
        public uint PieceA;
        public uint PieceB;
        public TimberJoineryKind Joinery;
        public StructuralBondLoadRole LoadRole;
        public byte CornerBrokenMask; // 4 bit: bit 0..3 kopan koseler
        public byte IsActive;

        public float ContactAreaM2;
        public float ComplianceMPerN;
        public float LastStressRatio01;

        public Vector3 LocalA0;
        public Vector3 LocalA1;
        public Vector3 LocalA2;
        public Vector3 LocalA3;

        public Vector3 LocalB0;
        public Vector3 LocalB1;
        public Vector3 LocalB2;
        public Vector3 LocalB3;

        public float LambdaN0;
        public float LambdaN1;
        public float LambdaN2;
        public float LambdaN3;

        public float LambdaT0;
        public float LambdaT1;
        public float LambdaT2;
        public float LambdaT3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int IntactCornerCount()
        {
            int intact = 0;
            for (int i = 0; i < 4; i++)
            {
                if ((CornerBrokenMask & (1 << i)) == 0)
                {
                    intact++;
                }
            }
            return intact;
        }
    }

    /// <summary>0-GC sabit boyutlu fizik debug/telemetri olay kaydi (DOK4 Bolum 6).</summary>
    public struct RigidPhysicsTraceEvent
    {
        public long Tick;
        public uint PieceId;
        public int IslandId;
        public RigidTimberTraceEventKind EventKind;
        public RigidTimberState State;
        public SoilEmbedDecision SoilDecision;
        public byte BrokenMask;

        public float EmbedDepthM;
        public float DriveMomentNm;
        public float ResistMomentNm;
        public float WoodYieldMomentNm;
        public float TiltDeg;
        public float StressRatio01;
        public float DirX;
        public float DirY;
        public float DirZ;
    }

    /// <summary>
    /// Kat dosemelerini tek dev blok yerine ~2.0m moduler karelere bolmek ve merdiven boslugu birakmak icin saf izgaralama yardimcisi.
    /// </summary>
    public static class FloorDeckGridUtility
    {
        public static void ComputeSubdivisionCounts(
            float spanAlongM,
            float spanAcrossM,
            float targetTileSizeM,
            out int tilesAlong,
            out int tilesAcross)
        {
            float tileM = targetTileSizeM > 0.5f ? targetTileSizeM : 2.0f;
            tilesAlong = Math.Max(1, (int)MathF.Round(MathF.Abs(spanAlongM) / tileM));
            tilesAcross = Math.Max(1, (int)MathF.Round(MathF.Abs(spanAcrossM) / tileM));
        }

        public static int SnapCellIndex(float offsetFromStartM, float cellSizeM, int cellCount)
        {
            if (cellCount <= 1 || cellSizeM <= 1e-4f) return 0;
            int idx = (int)MathF.Floor(offsetFromStartM / cellSizeM);
            if (idx < 0) return 0;
            if (idx >= cellCount) return cellCount - 1;
            return idx;
        }
    }
}
