#nullable enable
using System;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// DOK1 §1.1: 5 deterministik agac yas kademesi:
    /// Fidan (%10, t=0.05..0.20), Genc (%20, t=0.22..0.40), Olgun (%35, t=0.42..0.68),
    /// Yasli (%25, t=0.70..0.88), Kadim (%10, t=0.90..1.00).
    /// </summary>
    public enum TreeAgeTier : byte
    {
        Fidan = 0,
        Genc = 1,
        Olgun = 2,
        Yasli = 3,
        Kadim = 4
    }

    /// <summary>[U1-WOOD] diagnostik gecis operasyonu kodu.</summary>
    public enum WoodTransitionOp : byte
    {
        TreeFell = 0,
        LogSplit = 1,
        LogPlace = 2,
        FirewoodTrim = 3,
        WoodDecay = 4
    }

    /// <summary>[U1-WOOD] 0-GC halka tampon gecis kaydi.</summary>
    public readonly struct WoodTransitionRecord
    {
        public readonly WoodTransitionOp Op;
        public readonly TimberWoodSpecies Species;
        public readonly TreeAgeTier AgeTier;
        public readonly float BaseDiameterM;
        public readonly float TopDiameterM;
        public readonly float LengthM;
        public readonly float MassKg;

        public WoodTransitionRecord(
            WoodTransitionOp op,
            TimberWoodSpecies species,
            TreeAgeTier ageTier,
            float baseDiameterM,
            float topDiameterM,
            float lengthM,
            float massKg)
        {
            Op = op;
            Species = species;
            AgeTier = ageTier;
            BaseDiameterM = baseDiameterM;
            TopDiameterM = topDiameterM;
            LengthM = lengthM;
            MassKg = massKg;
        }
    }

    /// <summary>Her agac turunun biyolojik min/maks govde capi (D) ve dogal boyu (L) sinirlari (DOK1 §1.1).</summary>
    public readonly struct WoodSpeciesGrowthBounds
    {
        public readonly float MinDiameterM;
        public readonly float MaxDiameterM;
        public readonly float MinLengthM;
        public readonly float MaxLengthM;

        public WoodSpeciesGrowthBounds(float minDiameterM, float maxDiameterM, float minLengthM, float maxLengthM)
        {
            MinDiameterM = minDiameterM;
            MaxDiameterM = maxDiameterM;
            MinLengthM = minLengthM;
            MaxLengthM = maxLengthM;
        }
    }

    /// <summary>
    /// Ormandaki bir agacin govde uzunlugu, dip/tepe capi, yasi, turu, materyal ID'si ve tasima sinifi profili (Faz U1 / DOK1 §1.1-1.2).
    /// </summary>
    public readonly struct TreeTrunkProfile
    {
        public readonly TimberWoodSpecies Species;
        public readonly TreeAgeTier AgeTier;
        public readonly float AgeNormalized01;
        public readonly float TrunkLengthM;
        public readonly float BaseDiameterM;
        public readonly float TopDiameterM;
        public readonly byte WoodMaterialId;
        public readonly float MassKg;
        public readonly bool CanShoulderCarry;

        public float MeanDiameterM
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => 0.5f * (BaseDiameterM + TopDiameterM);
        }

        public TreeTrunkProfile(
            TimberWoodSpecies species,
            float trunkLengthM,
            float baseDiameterM,
            float massKg,
            bool canShoulderCarry)
        {
            Species = species;
            AgeTier = TreeAgeTier.Olgun;
            AgeNormalized01 = 0.55f;
            TrunkLengthM = trunkLengthM;
            BaseDiameterM = baseDiameterM;
            TopDiameterM = TimberLogHarvestCatalog.ComputeTopDiameterM(baseDiameterM);
            WoodMaterialId = WoodSpeciesPhysicsLut.ToMaterialId(species);
            MassKg = massKg;
            CanShoulderCarry = canShoulderCarry;
        }

        public TreeTrunkProfile(
            TimberWoodSpecies species,
            TreeAgeTier ageTier,
            float ageNormalized01,
            float trunkLengthM,
            float baseDiameterM,
            float topDiameterM,
            byte woodMaterialId,
            float massKg,
            bool canShoulderCarry)
        {
            Species = species;
            AgeTier = ageTier;
            AgeNormalized01 = ageNormalized01;
            TrunkLengthM = trunkLengthM;
            BaseDiameterM = baseDiameterM;
            TopDiameterM = topDiameterM;
            WoodMaterialId = woodMaterialId;
            MassKg = massKg;
            CanShoulderCarry = canShoulderCarry;
        }
    }

    /// <summary>
    /// Faz U1: 13+1 agac turu, 5 yas sinifi (Fidan/Genc/Olgun/Yasli/Kadim), tur bazli D (12..85 cm) &amp; L (4..22 m),
    /// dip-tepe konik incelme (D_top = max(0.10, 0.82 * D_dip)), 1:1 cap/tur surekliligi ve [U1-WOOD] diagnostik kaydi (0 B GC).
    /// </summary>
    public static class TimberLogHarvestCatalog
    {
        public const float GlobalMinTreeDiameterM = 0.12f;
        public const float GlobalMaxTreeDiameterM = 0.85f;
        public const float GlobalMinTreeLengthM = 4.00f;
        public const float GlobalMaxTreeLengthM = 22.00f;

        /// <summary>Dip-tepe dogal incelme katsayisi: D_top = max(0.10, 0.82 * D_dip).</summary>
        public const float TrunkTaperTopFactor = 0.82f;
        public const float MinTrunkTopDiameterM = 0.10f;

        /// <summary>Tek kisinin normal hizda omuzda tasiyabilecegi standart maksimum kutuk boyu (metre).</summary>
        public const float MaxShoulderCarryLengthM = 2.50f;

        /// <summary>DOK1 §1.3 #4: Hafif turler (Ladin/Kavak/Sogut/Hus/Palmiye) ozel denge cezasiyla &lt;= 4.50 m omuzda tasinabilir.</summary>
        public const float MaxLightSpeciesShoulderCarryLengthM = 4.50f;

        /// <summary>Tek kisinin omuzda tasiyabilecegi maksimum kutuk kutlesi (kg).</summary>
        public const float MaxShoulderCarryMassKg = 125.0f;

        /// <summary>Bolme sonrasi yapisal kutuk olabilecek en kisa boy (metre); alti SplitFirewood olur (DOK1 U1-4).</summary>
        public const float MinSplitSegmentLengthM = 0.60f;

        /// <summary>5N1K Alan 2: Tek kanonik testere/balta kerf kaybi sabiti (5 mm).</summary>
        public const float SplitKerfM = 0.005f;

        /// <summary>5N1K Alan 2: Yakacak odun uc budama icin minimum dilim uzunlugu (25 cm).</summary>
        public const float MinFirewoodTrimLengthM = 0.25f;

        private const byte MinEncodedTreeVoxelDensity7 = 65;
        private const byte MaxEncodedTreeVoxelDensity7 = 126;

        // DOK1 §1.1 Kanonik 14 Tur Buyume Tablosu (Willow=0 .. Palm=13)
        private static readonly WoodSpeciesGrowthBounds[] SpeciesBounds =
        {
            new WoodSpeciesGrowthBounds(0.14f, 0.32f,  4.0f,  9.0f), // 0  Willow (Sogut)
            new WoodSpeciesGrowthBounds(0.12f, 0.28f,  5.0f, 14.0f), // 1  Birch (Hus)
            new WoodSpeciesGrowthBounds(0.18f, 0.38f,  8.0f, 16.0f), // 2  Poplar (Kavak)
            new WoodSpeciesGrowthBounds(0.18f, 0.42f,  8.0f, 20.0f), // 3  Spruce (Ladin)
            new WoodSpeciesGrowthBounds(0.20f, 0.48f,  7.0f, 18.0f), // 4  Pine (Saricam)
            new WoodSpeciesGrowthBounds(0.24f, 0.62f,  8.0f, 18.0f), // 5  Cedar (Sedir)
            new WoodSpeciesGrowthBounds(0.22f, 0.54f,  9.0f, 20.0f), // 6  Larch (Karacam)
            new WoodSpeciesGrowthBounds(0.20f, 0.46f,  7.0f, 15.0f), // 7  Ash (Disbudak)
            new WoodSpeciesGrowthBounds(0.24f, 0.58f,  8.0f, 16.0f), // 8  Beech (Kayin)
            new WoodSpeciesGrowthBounds(0.22f, 0.76f,  6.0f, 18.0f), // 9  Oak (Mese)
            new WoodSpeciesGrowthBounds(0.24f, 0.64f,  7.0f, 15.0f), // 10 Chestnut (Kestane)
            new WoodSpeciesGrowthBounds(0.22f, 0.52f,  6.0f, 13.0f), // 11 Walnut (Ceviz)
            new WoodSpeciesGrowthBounds(0.34f, 0.85f, 10.0f, 22.0f), // 12 Ironwood (Demir Agaci)
            new WoodSpeciesGrowthBounds(0.16f, 0.30f,  6.0f, 13.0f)  // 13 Palm (Kiyi Palmiyesi)
        };

        private const int TransitionRingCapacity = 64;
        private static readonly WoodTransitionRecord[] TransitionRing = new WoodTransitionRecord[TransitionRingCapacity];
        private static int _transitionWriteIdx;
        private static int _transitionCount;

        /// <summary>Opsiyonel [U1-WOOD] metin dinleyicisi (bosken 0 B GC halka kaydi calisir).</summary>
        public static Action<string>? TransitionLogSink { get; set; }

        public static int RecordedTransitionCount => _transitionCount;

        public static void ClearTransitionRecords()
        {
            _transitionWriteIdx = 0;
            _transitionCount = 0;
        }

        public static WoodTransitionRecord GetLatestTransitionRecord()
        {
            if (_transitionCount <= 0)
            {
                return default;
            }
            int idx = (_transitionWriteIdx - 1 + TransitionRingCapacity) % TransitionRingCapacity;
            return TransitionRing[idx];
        }

        public static void RecordWoodTransition(
            WoodTransitionOp op,
            TimberWoodSpecies species,
            TreeAgeTier ageTier,
            float baseDiameterM,
            float topDiameterM,
            float lengthM,
            float massKg)
        {
            var rec = new WoodTransitionRecord(op, species, ageTier, baseDiameterM, topDiameterM, lengthM, massKg);
            TransitionRing[_transitionWriteIdx] = rec;
            _transitionWriteIdx = (_transitionWriteIdx + 1) % TransitionRingCapacity;
            if (_transitionCount < TransitionRingCapacity)
            {
                _transitionCount++;
            }

            Action<string>? sink = TransitionLogSink;
            if (sink != null)
            {
                sink(FormatTransitionLog(in rec));
            }
        }

        public static string FormatTransitionLog(in WoodTransitionRecord rec)
        {
            string opName = rec.Op switch
            {
                WoodTransitionOp.TreeFell => "TreeFell",
                WoodTransitionOp.LogSplit => "LogSplit",
                WoodTransitionOp.LogPlace => "LogPlace",
                WoodTransitionOp.FirewoodTrim => "FirewoodTrim",
                WoodTransitionOp.WoodDecay => "WoodDecay",
                _ => "LogOp"
            };
            return FormattableString.Invariant(
                $"[U1-WOOD] op={opName} species={rec.Species} age={rec.AgeTier} dDip={rec.BaseDiameterM:F3} dTop={rec.TopDiameterM:F3} len={rec.LengthM:F2} massKg={rec.MassKg:F1}");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static WoodSpeciesGrowthBounds GetSpeciesGrowthBounds(TimberWoodSpecies species)
        {
            int idx = (int)species;
            if ((uint)idx >= (uint)SpeciesBounds.Length)
            {
                idx = (int)TimberWoodSpecies.Pine;
            }
            return SpeciesBounds[idx];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static string GetAgeTierTurkishName(TreeAgeTier tier) => tier switch
        {
            TreeAgeTier.Fidan => "Fidan",
            TreeAgeTier.Genc => "Genç",
            TreeAgeTier.Olgun => "Olgun",
            TreeAgeTier.Yasli => "Yaşlı",
            TreeAgeTier.Kadim => "Kadim",
            _ => "Olgun"
        };

        /// <summary>Kanonik dip-tepe incelme formulu: D_top = max(0.10, 0.82 * D_dip).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeTopDiameterM(float baseDiameterM)
        {
            return MathF.Max(MinTrunkTopDiameterM, TrunkTaperTopFactor * baseDiameterM);
        }

        /// <summary>
        /// ShapeID == 2 (OctagonalColumn) dogal agac vokseli icine govde capini (0.12..0.85 m)
        /// IsoDensity (64) ustundeki [65..126] 7-bit yogunluk dilimine (~1.19 cm cozunurlukle) kodlar (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte EncodeTrunkDiameterToVoxelDensity7(float diameterMeters)
        {
            float norm = Math.Clamp(
                (diameterMeters - GlobalMinTreeDiameterM) / (GlobalMaxTreeDiameterM - GlobalMinTreeDiameterM),
                0.0f,
                1.0f);
            int span = MaxEncodedTreeVoxelDensity7 - MinEncodedTreeVoxelDensity7;
            return (byte)(MinEncodedTreeVoxelDensity7 + (int)MathF.Round(norm * span));
        }

        /// <summary>ShapeID == 2 dogal agac vokselinin 7-bit yogunluk alanindan kodlanmis govde capini cozer.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool TryDecodeTrunkDiameterFromVoxelDensity7(byte density7, out float diameterMeters)
        {
            if (density7 >= MinEncodedTreeVoxelDensity7 && density7 <= MaxEncodedTreeVoxelDensity7)
            {
                float norm = (density7 - MinEncodedTreeVoxelDensity7) / (float)(MaxEncodedTreeVoxelDensity7 - MinEncodedTreeVoxelDensity7);
                diameterMeters = GlobalMinTreeDiameterM + norm * (GlobalMaxTreeDiameterM - GlobalMinTreeDiameterM);
                return true;
            }
            diameterMeters = 0.42f;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanCarryOnShoulder(float lengthM, float massKg)
        {
            return lengthM <= MaxShoulderCarryLengthM + 0.05f && massKg <= MaxShoulderCarryMassKg;
        }

        /// <summary>
        /// DOK1 §1.3 #4: Standart &lt;= 2.50 m &amp; &lt;= 125 kg omuz tasimasi + hafif turlerde (Sogut/Hus/Kavak/Ladin/Sedir/Palmiye)
        /// &lt;= 4.50 m &amp; &lt;= 125 kg ozel omuz denge hiz cezasiyla tasima kontrolu (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool CanCarryOnShoulder(
            TimberWoodSpecies species,
            float lengthM,
            float massKg,
            out float balanceSpeedMultiplier)
        {
            if (massKg > MaxShoulderCarryMassKg)
            {
                balanceSpeedMultiplier = 0.0f;
                return false;
            }

            if (lengthM <= MaxShoulderCarryLengthM + 0.05f)
            {
                balanceSpeedMultiplier = 1.0f;
                return true;
            }

            bool isLightPoleSpecies = species is TimberWoodSpecies.Willow
                or TimberWoodSpecies.Birch
                or TimberWoodSpecies.Poplar
                or TimberWoodSpecies.Spruce
                or TimberWoodSpecies.Cedar
                or TimberWoodSpecies.Palm;
            if (isLightPoleSpecies && lengthM <= MaxLightSpeciesShoulderCarryLengthM + 0.05f)
            {
                balanceSpeedMultiplier = 0.68f;
                return true;
            }

            balanceSpeedMultiplier = 0.0f;
            return false;
        }

        /// <summary>
        /// DOK1 §1.1: Deterministik karma degerinden 5 yas sinifini (%10 Fidan, %20 Genc, %35 Olgun, %25 Yasli, %10 Kadim)
        /// ve sinif ici normalize yas parametresini t (0.05..1.00) cozer.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ResolveAgeTierAndNormalizedT(uint hash, out TreeAgeTier ageTier)
        {
            uint roll = hash % 100u;
            float sub01 = ((hash >> 8) & 0xFFu) / 255.0f;

            if (roll < 10u)
            {
                ageTier = TreeAgeTier.Fidan;
                return 0.05f + sub01 * (0.20f - 0.05f);
            }
            if (roll < 30u)
            {
                ageTier = TreeAgeTier.Genc;
                return 0.22f + sub01 * (0.40f - 0.22f);
            }
            if (roll < 65u)
            {
                ageTier = TreeAgeTier.Olgun;
                return 0.42f + sub01 * (0.68f - 0.42f);
            }
            if (roll < 90u)
            {
                ageTier = TreeAgeTier.Yasli;
                return 0.70f + sub01 * (0.88f - 0.70f);
            }

            ageTier = TreeAgeTier.Kadim;
            return 0.90f + sub01 * (1.00f - 0.90f);
        }

        /// <summary>
        /// DOK1 §1.1 &amp; U1-9: D = D_min + (D_max - D_min) * t^1.15 ve L = L_min + (L_max - L_min) * t^0.90
        /// + ±%6 tohum bazli bagimsiz varyasyon (turun biyolojik [D_min..D_max] ve [L_min..L_max] zarfi icinde).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void EvaluateTreeDimensionsForSpeciesAndAge(
            TimberWoodSpecies species,
            float ageNormalized01,
            uint jitterHash,
            out float baseDiameterM,
            out float topDiameterM,
            out float trunkLengthM)
        {
            WoodSpeciesGrowthBounds b = GetSpeciesGrowthBounds(species);
            float t = Math.Clamp(ageNormalized01, 0.05f, 1.00f);

            float rawD = b.MinDiameterM + (b.MaxDiameterM - b.MinDiameterM) * MathF.Pow(t, 1.15f);
            float rawL = b.MinLengthM + (b.MaxLengthM - b.MinLengthM) * MathF.Pow(t, 0.90f);

            // U1-9: Ayni tur ve yasta iki agac kopya gibi durmamasi icin ±%6 bagimsiz cap/boy jitter
            float jitterD = 0.94f + (((jitterHash >> 16) & 0xFFu) / 255.0f) * 0.12f;
            float jitterL = 0.94f + (((jitterHash >> 24) & 0xFFu) / 255.0f) * 0.12f;

            baseDiameterM = Math.Clamp(rawD * jitterD, b.MinDiameterM, b.MaxDiameterM);
            trunkLengthM = Math.Clamp(rawL * jitterL, b.MinLengthM, b.MaxLengthM);
            topDiameterM = ComputeTopDiameterM(baseDiameterM);
        }

        /// <summary>
        /// Biyom ve deterministik koordinat hash'ine gore 14 agac turu ve 5 yas kademesinden tam TreeTrunkProfile uretir (0 B GC).
        /// </summary>
        public static TreeTrunkProfile ResolveTreeTrunkProfile(int worldX, int worldZ, int biomeId, uint worldSeed)
        {
            return ResolveTreeTrunkProfile(worldX, worldZ, biomeId, worldSeed, explicitSpeciesOverride: null);
        }

        /// <summary>
        /// Opsiyonel acik tur zorlamasiyla (orn. cekirdek test chunklarindaki Ironwood anit agaclari veya [F4] yaratici secim)
        /// deterministik agac govde profili uretir (0 B GC).
        /// </summary>
        public static TreeTrunkProfile ResolveTreeTrunkProfile(
            int worldX,
            int worldZ,
            int biomeId,
            uint worldSeed,
            TimberWoodSpecies? explicitSpeciesOverride)
        {
            uint h = HashTreeCoord(worldX, worldZ, worldSeed);
            uint speciesHash = HashTreeCoord(worldX ^ 0x5A39C1, worldZ ^ 0x2F71B3, worldSeed ^ 0x9E3779B9u);

            TimberWoodSpecies species = explicitSpeciesOverride ?? ResolveSpeciesForBiome(biomeId, speciesHash);
            float ageT = ResolveAgeTierAndNormalizedT(h, out TreeAgeTier ageTier);

            EvaluateTreeDimensionsForSpeciesAndAge(
                species,
                ageT,
                h,
                out float baseDiameterM,
                out float topDiameterM,
                out float lengthM);

            byte woodMat = WoodSpeciesPhysicsLut.ToMaterialId(species);
            float massKg = WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(
                species, lengthM, baseDiameterM, topDiameterM, moisture01: 1.0f);
            bool canShoulder = CanCarryOnShoulder(species, lengthM, massKg, out _);

            return new TreeTrunkProfile(
                species: species,
                ageTier: ageTier,
                ageNormalized01: ageT,
                trunkLengthM: lengthM,
                baseDiameterM: baseDiameterM,
                topDiameterM: topDiameterM,
                woodMaterialId: woodMat,
                massKg: massKg,
                canShoulderCarry: canShoulder);
        }

        /// <summary>
        /// Dikili bir TreeTrunkProfile kesilip yere devrildiginde 1:1 tur ve cap surekliligini koruyarak
        /// RigidStructurePiece olusturur ve [U1-WOOD] op=TreeFell gecisini kaydeder (0 B GC).
        /// </summary>
        public static RigidStructurePiece CreateFelledLogFromStandingTree(
            uint pieceId,
            in TreeTrunkProfile standingProfile,
            Vector3 felledCenterPos,
            Quaternion felledRotation,
            out float outBaseDiameterM,
            out float outTopDiameterM)
        {
            outBaseDiameterM = standingProfile.BaseDiameterM;
            outTopDiameterM = standingProfile.TopDiameterM;

            var piece = RigidStructurePiece.Create(
                pieceId: pieceId,
                kind: RigidTimberPieceKind.Log,
                species: standingProfile.Species,
                lengthM: standingProfile.TrunkLengthM,
                diameterM: standingProfile.BaseDiameterM,
                position: felledCenterPos,
                rotation: felledRotation,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.FrictionOnly,
                splitParentId: 0u,
                isDry: false);
            piece.MassKg = standingProfile.MassKg;
            piece.InvMass = 1.0f / MathF.Max(1.0f, piece.MassKg);

            RecordWoodTransition(
                WoodTransitionOp.TreeFell,
                standingProfile.Species,
                standingProfile.AgeTier,
                standingProfile.BaseDiameterM,
                standingProfile.TopDiameterM,
                standingProfile.TrunkLengthM,
                standingProfile.MassKg);

            return piece;
        }

        /// <summary>
        /// DOK1 §1.2 &amp; U1-4: Konik incelmeli (baseDiameterM -&gt; topDiameterM) bir kutugu baltayla vurulan yerel ofsetten boler (0 B GC):
        /// - Eger iki parca da &gt;= 0.60 m ise: alt parca daha kalin (dip-kesim ortalamasi), ust parca daha ince (kesim-tepe ortalamasi) 2 kalici kutuk uretir.
        /// - Eger uctan &lt; 0.60 m (orn. 25 cm) iceriden vurulduysa (U1-4): kisa uc yapisal kutuk olamaz; dogrudan yakacak odun (outFirewoodUnits &gt; 0)
        ///   olarak ayrilir ve ana parca kisaltilmis tek kutuk (outHasSecondStructuralPiece == false) olarak childA'da doner!
        /// </summary>
        public static bool TrySplitTaperedLogAtOffset(
            in RigidStructurePiece parent,
            float parentBaseDiameterM,
            float parentTopDiameterM,
            float cutOffsetFromCenterM,
            uint childAId,
            uint childBId,
            long currentTick,
            out RigidStructurePiece childA,
            out RigidStructurePiece childB,
            out bool outHasSecondStructuralPiece,
            out float childABaseDiamM,
            out float childATopDiamM,
            out float childBBaseDiamM,
            out float childBTopDiamM,
            out int outFirewoodUnits,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            childA = default;
            childB = default;
            outHasSecondStructuralPiece = false;
            childABaseDiamM = 0f;
            childATopDiamM = 0f;
            childBBaseDiamM = 0f;
            childBTopDiamM = 0f;
            outFirewoodUnits = 0;

            float totalLen = parent.LengthM;
            if (totalLen < MinSplitSegmentLengthM + 0.10f)
            {
                return false;
            }

            float dDip = Math.Clamp(
                parentBaseDiameterM > 0.01f ? parentBaseDiameterM : parent.DiameterM,
                MinTrunkTopDiameterM,
                GlobalMaxTreeDiameterM);
            float dTop = Math.Clamp(
                parentTopDiameterM > 0.01f ? parentTopDiameterM : ComputeTopDiameterM(dDip),
                MinTrunkTopDiameterM,
                dDip);

            float halfL = totalLen * 0.5f;
            float distFromBase = cutOffsetFromCenterM + halfL;
            if (distFromBase <= 0.04f || distFromBase >= totalLen - 0.04f)
            {
                return false;
            }

            Vector3 axisWorld = Vector3.Transform(Vector3.UnitY, parent.Rotation);
            axisWorld = axisWorld.LengthSquared() < 1e-6f ? Vector3.UnitY : Vector3.Normalize(axisWorld);
            bool isDry = (parent.Flags & 1) != 0;
            float moisture01 = isDry ? 0.0f : 1.0f;

            float cutFrac01 = Math.Clamp(distFromBase / totalLen, 0.0f, 1.0f);
            float diamAtCut = dDip + (dTop - dDip) * cutFrac01;
            float lenDip = distFromBase;
            float lenTop = totalLen - distFromBase;

            // U1-4: Uctan < 0.60 m iceriden kesildiginde kisa parca dogrudan SplitFirewood olur, ana kutuk kisalir!
            if (lenDip < MinSplitSegmentLengthM || lenTop < MinSplitSegmentLengthM)
            {
                bool trimmedDipEnd = lenDip < MinSplitSegmentLengthM;
                float trimmedShortLen = trimmedDipEnd ? lenDip : lenTop;
                float remainingLen = trimmedDipEnd ? lenTop : lenDip;
                if (remainingLen < MinSplitSegmentLengthM || trimmedShortLen < MinFirewoodTrimLengthM - 1e-4f)
                {
                    return false;
                }

                childABaseDiamM = trimmedDipEnd ? diamAtCut : dDip;
                childATopDiamM = trimmedDipEnd ? dTop : diamAtCut;
                float meanRemDiam = 0.5f * (childABaseDiamM + childATopDiamM);
                float remCenterOffset = trimmedDipEnd
                    ? (-halfL + lenDip + remainingLen * 0.5f)
                    : (-halfL + remainingLen * 0.5f);

                childA = RigidStructurePiece.Create(
                    pieceId: childAId,
                    kind: parent.Kind,
                    species: parent.Species,
                    lengthM: remainingLen,
                    diameterM: meanRemDiam,
                    position: parent.Position + axisWorld * remCenterOffset,
                    rotation: parent.Rotation,
                    initialState: RigidTimberState.DynamicActive,
                    notchFlags: TimberJoineryKind.FrictionOnly,
                    splitParentId: parent.PieceId,
                    isDry: isDry);
                childA.MassKg = WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(
                    parent.Species, remainingLen, childABaseDiamM, childATopDiamM, moisture01);
                childA.InvMass = 1.0f / MathF.Max(1.0f, childA.MassKg);

                float effectiveTrimLen = MathF.Max(0f, trimmedShortLen - SplitKerfM);
                float trimmedMeanDiam = trimmedDipEnd ? 0.5f * (dDip + diamAtCut) : 0.5f * (diamAtCut + dTop);
                float trimmedVol = (MathF.PI * 0.25f) * trimmedMeanDiam * trimmedMeanDiam * effectiveTrimLen;
                outFirewoodUnits = (int)MathF.Floor(trimmedVol / 0.006f);

                RecordWoodTransition(
                    WoodTransitionOp.FirewoodTrim,
                    parent.Species,
                    TreeAgeTier.Olgun,
                    childABaseDiamM,
                    childATopDiamM,
                    remainingLen,
                    childA.MassKg);
                return true;
            }

            // Her iki parca da >= 0.60 m: alt parca daha kalin, ust parca daha ince iki gercek kutuk!
            outHasSecondStructuralPiece = true;
            childABaseDiamM = dDip;
            childATopDiamM = diamAtCut;
            childBBaseDiamM = diamAtCut;
            childBTopDiamM = dTop;

            float meanDiamA = 0.5f * (childABaseDiamM + childATopDiamM);
            float meanDiamB = 0.5f * (childBBaseDiamM + childBTopDiamM);
            float centerOffsetA = -halfL + lenDip * 0.5f;
            float centerOffsetB = -halfL + lenDip + lenTop * 0.5f;

            childA = RigidStructurePiece.Create(
                pieceId: childAId,
                kind: parent.Kind,
                species: parent.Species,
                lengthM: lenDip,
                diameterM: meanDiamA,
                position: parent.Position + axisWorld * centerOffsetA,
                rotation: parent.Rotation,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.FrictionOnly,
                splitParentId: parent.PieceId,
                isDry: isDry);
            childA.MassKg = WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(
                parent.Species, lenDip, childABaseDiamM, childATopDiamM, moisture01);
            childA.InvMass = 1.0f / MathF.Max(1.0f, childA.MassKg);

            childB = RigidStructurePiece.Create(
                pieceId: childBId,
                kind: parent.Kind,
                species: parent.Species,
                lengthM: lenTop,
                diameterM: meanDiamB,
                position: parent.Position + axisWorld * centerOffsetB,
                rotation: parent.Rotation,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.FrictionOnly,
                splitParentId: parent.PieceId,
                isDry: isDry);
            childB.MassKg = WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(
                parent.Species, lenTop, childBBaseDiamM, childBTopDiamM, moisture01);
            childB.InvMass = 1.0f / MathF.Max(1.0f, childB.MassKg);

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = parent.PieceId,
                    IslandId = parent.IslandId,
                    EventKind = RigidTimberTraceEventKind.PieceSplit,
                    State = RigidTimberState.DynamicActive,
                    SoilDecision = SoilEmbedDecision.ElasticBalanced,
                    BrokenMask = 0,
                    EmbedDepthM = 0f,
                    DriveMomentNm = lenDip,
                    ResistMomentNm = lenTop,
                    WoodYieldMomentNm = WoodSpeciesPhysicsLut.ComputeYieldMomentNm(parent.Species, meanDiamA),
                    TiltDeg = 0f,
                    StressRatio01 = 1f,
                    DirX = axisWorld.X,
                    DirY = axisWorld.Y,
                    DirZ = axisWorld.Z
                };
                traceSink.Record(in ev, "TimberLogHarvestCatalog.TrySplitTaperedLogAtOffset");
            }

            RecordWoodTransition(
                WoodTransitionOp.LogSplit,
                parent.Species,
                TreeAgeTier.Olgun,
                childABaseDiamM,
                childBTopDiamM,
                totalLen,
                childA.MassKg + childB.MassKg);

            return true;
        }

        /// <summary>
        /// Tam boy tek-parca silindirik bir kutugu oyuncunun baltayla vurdugu yerel ofsetten (cutOffsetFromCenterM)
        /// kalici olarak 2 ayri RigidStructurePiece parcasina boler (DOK1 TP-02: asla geri birlesmez!).
        /// </summary>
        public static bool TrySplitLogAtOffset(
            in RigidStructurePiece parent,
            float cutOffsetFromCenterM,
            uint childAId,
            uint childBId,
            long currentTick,
            out RigidStructurePiece childA,
            out RigidStructurePiece childB,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            childA = default;
            childB = default;

            if (parent.LengthM < MinSplitSegmentLengthM * 2.0f)
            {
                return false;
            }

            float halfL = parent.LengthM * 0.5f;
            float clampedCut = Math.Clamp(
                cutOffsetFromCenterM,
                -halfL + MinSplitSegmentLengthM,
                halfL - MinSplitSegmentLengthM);

            float lenA = clampedCut - (-halfL);
            float lenB = halfL - clampedCut;
            if (lenA < MinSplitSegmentLengthM || lenB < MinSplitSegmentLengthM)
            {
                return false;
            }

            // Silindir ekseni yerel Y eksenidir; her iki yeni parcanin merkez ofsetlerini dunya uzayina tasi.
            Vector3 axisWorld = Vector3.Transform(Vector3.UnitY, parent.Rotation);
            if (axisWorld.LengthSquared() < 1e-6f)
            {
                axisWorld = Vector3.UnitY;
            }
            else
            {
                axisWorld = Vector3.Normalize(axisWorld);
            }

            float centerOffsetA = -halfL + lenA * 0.5f;
            float centerOffsetB = clampedCut + lenB * 0.5f;
            bool isDry = (parent.Flags & 1) != 0;

            childA = RigidStructurePiece.Create(
                pieceId: childAId,
                kind: parent.Kind,
                species: parent.Species,
                lengthM: lenA,
                diameterM: parent.DiameterM,
                position: parent.Position + axisWorld * centerOffsetA,
                rotation: parent.Rotation,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.FrictionOnly,
                splitParentId: parent.PieceId,
                isDry: isDry);

            childB = RigidStructurePiece.Create(
                pieceId: childBId,
                kind: parent.Kind,
                species: parent.Species,
                lengthM: lenB,
                diameterM: parent.DiameterM,
                position: parent.Position + axisWorld * centerOffsetB,
                rotation: parent.Rotation,
                initialState: RigidTimberState.DynamicActive,
                notchFlags: TimberJoineryKind.FrictionOnly,
                splitParentId: parent.PieceId,
                isDry: isDry);

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = parent.PieceId,
                    IslandId = parent.IslandId,
                    EventKind = RigidTimberTraceEventKind.PieceSplit,
                    State = RigidTimberState.DynamicActive,
                    SoilDecision = SoilEmbedDecision.ElasticBalanced,
                    BrokenMask = 0,
                    EmbedDepthM = 0f,
                    DriveMomentNm = lenA,
                    ResistMomentNm = lenB,
                    WoodYieldMomentNm = WoodSpeciesPhysicsLut.ComputeYieldMomentNm(parent.Species, parent.DiameterM),
                    TiltDeg = 0f,
                    StressRatio01 = 1f,
                    DirX = axisWorld.X,
                    DirY = axisWorld.Y,
                    DirZ = axisWorld.Z
                };
                traceSink.Record(in ev, "TimberLogHarvestCatalog.TrySplitLogAtOffset");
            }

            RecordWoodTransition(
                WoodTransitionOp.LogSplit,
                parent.Species,
                TreeAgeTier.Olgun,
                parent.DiameterM,
                parent.DiameterM,
                parent.LengthM,
                childA.MassKg + childB.MassKg);

            return true;
        }

        /// <summary>
        /// DOK1 §1.1: 14 kanonik agac turunun 14 dunya biyomuna (0..13) dogal dagilimi (0 B GC).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static TimberWoodSpecies ResolveSpeciesForBiome(int biomeId, uint hash)
        {
            uint r = hash % 100u;
            switch (biomeId)
            {
                case 0: // Zumrut Gunesi Baslangic Vadisi (Iliman Orman / Vadi / Dere Kenari)
                    if (r < 24u) return TimberWoodSpecies.Oak;
                    if (r < 38u) return TimberWoodSpecies.Pine;
                    if (r < 50u) return TimberWoodSpecies.Birch;
                    if (r < 62u) return TimberWoodSpecies.Beech;
                    if (r < 72u) return TimberWoodSpecies.Ash;
                    if (r < 82u) return TimberWoodSpecies.Chestnut;
                    if (r < 91u) return TimberWoodSpecies.Walnut;
                    return TimberWoodSpecies.Poplar;

                case 1: // Demir Agaci ve Sisli Orman (Kadim / Iliman Orman)
                    if (r < 35u) return TimberWoodSpecies.Ironwood;
                    if (r < 55u) return TimberWoodSpecies.Oak;
                    if (r < 70u) return TimberWoodSpecies.Beech;
                    if (r < 85u) return TimberWoodSpecies.Spruce;
                    return TimberWoodSpecies.Ash;

                case 2: // Karstik Kirectasi Dudenleri (Kiyi / Tepelik)
                    if (r < 36u) return TimberWoodSpecies.Birch;
                    if (r < 70u) return TimberWoodSpecies.Cedar;
                    return TimberWoodSpecies.Chestnut;

                case 3: // Turba Batakligi (Bataklik / Nehir)
                    return r < 74u ? TimberWoodSpecies.Willow : TimberWoodSpecies.Poplar;

                case 4: // Buzul Zirveleri ve Kuzey Siradaglari (Tayga / Yuksek Dag)
                    if (r < 40u) return TimberWoodSpecies.Spruce;
                    if (r < 75u) return TimberWoodSpecies.Larch;
                    if (r < 90u) return TimberWoodSpecies.Pine;
                    return TimberWoodSpecies.Birch;

                case 5: // Kristal Kanyon ve Kuvars Vadisi (Kuzey Orman / Tayga)
                    if (r < 36u) return TimberWoodSpecies.Pine;
                    if (r < 66u) return TimberWoodSpecies.Spruce;
                    if (r < 85u) return TimberWoodSpecies.Larch;
                    return TimberWoodSpecies.Birch;

                case 6: // Kizil Kor / Kumul Kanyonu
                    return r < 70u ? TimberWoodSpecies.Palm : TimberWoodSpecies.Cedar;

                case 7:
                case 8:
                case 9: // Bazalt / Volkanik Kaldera / Kullu
                    return r < 72u ? TimberWoodSpecies.Ironwood : TimberWoodSpecies.Larch;

                case 10: // Gokyuzu Adalari Takimadasi
                    if (r < 45u) return TimberWoodSpecies.Cedar;
                    if (r < 80u) return TimberWoodSpecies.Ironwood;
                    return TimberWoodSpecies.Birch;

                case 11: // Astral Kiyi / Soguk Ucurum
                    return r < 55u ? TimberWoodSpecies.Larch : TimberWoodSpecies.Spruce;

                case 12: // Altin ve Alacakaranlik Yaylasi (Yayla / Tepelik Orman)
                    if (r < 24u) return TimberWoodSpecies.Cedar;
                    if (r < 44u) return TimberWoodSpecies.Chestnut;
                    if (r < 64u) return TimberWoodSpecies.Larch;
                    if (r < 79u) return TimberWoodSpecies.Walnut;
                    if (r < 90u) return TimberWoodSpecies.Oak;
                    return TimberWoodSpecies.Poplar;

                case 13: // Safir Lagun ve Prusya Kiyilari (Sahil / Kumul / Kiyi Dere Agzi)
                    if (r < 50u) return TimberWoodSpecies.Palm;
                    if (r < 75u) return TimberWoodSpecies.Cedar;
                    if (r < 90u) return TimberWoodSpecies.Willow;
                    return TimberWoodSpecies.Poplar;

                default:
                    return r < 40u ? TimberWoodSpecies.Oak : TimberWoodSpecies.Pine;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint HashTreeCoord(int x, int z, uint seed)
        {
            unchecked
            {
                uint h = seed ^ (uint)(x * 374761393) ^ (uint)(z * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return h ^ (h >> 16);
            }
        }
    }
}
