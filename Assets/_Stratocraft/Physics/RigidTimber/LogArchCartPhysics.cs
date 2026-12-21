#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Structures;

namespace Stratocraft.Physics.RigidTimber
{
    /// <summary>
    /// Faz R4.2A: Kutuk &amp; Celik El Arabasi (LogAndSteelCart) uzerindeki yuva yuk turu.
    /// </summary>
    public enum CartCargoKind : byte
    {
        None = 0,
        RoundLog = 1,
        LongPlank = 2,
        TimberBeam = 3,
        GroovedTimberPost = 4,
        SteelHBeamColumn = 5,
        SteelXBraceAndDeck = 6
    }

    /// <summary>
    /// Kutuk &amp; Celik El Arabasi (LogAndSteelCart / Log Arch) uzerindeki bagli tam boy kutuklerin ve agir celik/ahsap kirislerin
    /// (en fazla 3 adet / ~450 kg agir kiris veya 3 kutuk) bileske kutle ve agirlik merkezi (CG) durumu (KM-2.1 / R4.2A).
    /// </summary>
    public struct LogArchCartState
    {
        public const int MaxLogSlots = 3;

        public uint CartId;
        public byte HasBoundLog;
        public byte BoundLogCount;
        public byte BoundHeavyBeamCount;
        public uint BoundLogPieceId;
        public TimberWoodSpecies BoundSpecies;
        public float BoundLogLengthM;
        public float BoundLogDiameterM;
        public float BoundLogMassKg;
        public float BoundHeavyBeamMassKg;
        public float BoundLogCgOffsetAlongAxleZ; // > 0: one (cekme koluna) yakin, < 0: arkaya yakin

        // 0-GC sabit 3 yuva depolama (Slot 0..2)
        public uint Slot0PieceId;
        public TimberWoodSpecies Slot0Species;
        public CartCargoKind Slot0CargoKind;
        public float Slot0LengthM;
        public float Slot0DiameterM;
        public float Slot0MassKg;
        public float Slot0CgOffsetZ;

        public uint Slot1PieceId;
        public TimberWoodSpecies Slot1Species;
        public CartCargoKind Slot1CargoKind;
        public float Slot1LengthM;
        public float Slot1DiameterM;
        public float Slot1MassKg;
        public float Slot1CgOffsetZ;

        public uint Slot2PieceId;
        public TimberWoodSpecies Slot2Species;
        public CartCargoKind Slot2CargoKind;
        public float Slot2LengthM;
        public float Slot2DiameterM;
        public float Slot2MassKg;
        public float Slot2CgOffsetZ;

        public float EmptyCartMassKg;
        public float TotalMassKg;
        public float CombinedCgLocalZ;
        public float TongueWeightKg;      // > 0: kola asagi yuk, < 0: kol yukari saha kalkma egilimi
        public float PullSpeedMultiplier; // 0.30 .. 1.00
        public float BrakeResponseFactor; // 0.40 .. 1.00 (agir yukte fren mesafesi/direnci artar)
        public float PitchTiltDeg;        // CG ofsetine gore gercekci sasi one/arkaya egimi
        public byte BrakeEngaged;
        public byte PartialSkiddingMode;  // >= 6m cok uzun kutuklerde ince uc yerde suruklenir (dogal fren!)

        public static LogArchCartState CreateEmpty(uint cartId, float emptyMassKg = 45.0f)
        {
            return new LogArchCartState
            {
                CartId = cartId,
                HasBoundLog = 0,
                BoundLogCount = 0,
                BoundHeavyBeamCount = 0,
                BoundHeavyBeamMassKg = 0f,
                EmptyCartMassKg = MathF.Max(20f, emptyMassKg),
                TotalMassKg = MathF.Max(20f, emptyMassKg),
                CombinedCgLocalZ = 0.15f,
                TongueWeightKg = 6.0f,
                PullSpeedMultiplier = 1.0f,
                BrakeResponseFactor = 1.0f,
                PitchTiltDeg = 0f,
                BrakeEngaged = 0,
                PartialSkiddingMode = 0
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly CartCargoKind GetSlotCargoKind(int index) => index switch
        {
            0 => Slot0CargoKind,
            1 => Slot1CargoKind,
            2 => Slot2CargoKind,
            _ => CartCargoKind.None
        };

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetSlotCargoKind(int index, CartCargoKind kind)
        {
            switch (index)
            {
                case 0: Slot0CargoKind = kind; break;
                case 1: Slot1CargoKind = kind; break;
                case 2: Slot2CargoKind = kind; break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void GetSlot(
            int index,
            out uint pieceId,
            out TimberWoodSpecies species,
            out float lengthM,
            out float diameterM,
            out float massKg,
            out float cgOffsetZ)
        {
            switch (index)
            {
                case 0:
                    pieceId = Slot0PieceId;
                    species = Slot0Species;
                    lengthM = Slot0LengthM;
                    diameterM = Slot0DiameterM;
                    massKg = Slot0MassKg;
                    cgOffsetZ = Slot0CgOffsetZ;
                    return;
                case 1:
                    pieceId = Slot1PieceId;
                    species = Slot1Species;
                    lengthM = Slot1LengthM;
                    diameterM = Slot1DiameterM;
                    massKg = Slot1MassKg;
                    cgOffsetZ = Slot1CgOffsetZ;
                    return;
                case 2:
                    pieceId = Slot2PieceId;
                    species = Slot2Species;
                    lengthM = Slot2LengthM;
                    diameterM = Slot2DiameterM;
                    massKg = Slot2MassKg;
                    cgOffsetZ = Slot2CgOffsetZ;
                    return;
                default:
                    pieceId = 0;
                    species = default;
                    lengthM = 0f;
                    diameterM = 0f;
                    massKg = 0f;
                    cgOffsetZ = 0f;
                    return;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void SetSlot(
            int index,
            uint pieceId,
            TimberWoodSpecies species,
            float lengthM,
            float diameterM,
            float massKg,
            float cgOffsetZ)
        {
            switch (index)
            {
                case 0:
                    Slot0PieceId = pieceId;
                    Slot0Species = species;
                    Slot0LengthM = lengthM;
                    Slot0DiameterM = diameterM;
                    Slot0MassKg = massKg;
                    Slot0CgOffsetZ = cgOffsetZ;
                    break;
                case 1:
                    Slot1PieceId = pieceId;
                    Slot1Species = species;
                    Slot1LengthM = lengthM;
                    Slot1DiameterM = diameterM;
                    Slot1MassKg = massKg;
                    Slot1CgOffsetZ = cgOffsetZ;
                    break;
                case 2:
                    Slot2PieceId = pieceId;
                    Slot2Species = species;
                    Slot2LengthM = lengthM;
                    Slot2DiameterM = diameterM;
                    Slot2MassKg = massKg;
                    Slot2CgOffsetZ = cgOffsetZ;
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ClearSlot(int index)
        {
            SetSlot(index, 0u, default, 0f, 0f, 0f, 0f);
            SetSlotCargoKind(index, CartCargoKind.None);
        }

        public void SyncAggregateFromSlots()
        {
            if (BoundLogCount == 0)
            {
                HasBoundLog = 0;
                BoundHeavyBeamCount = 0;
                BoundHeavyBeamMassKg = 0f;
                BoundLogPieceId = 0;
                BoundSpecies = default;
                BoundLogLengthM = 0f;
                BoundLogDiameterM = 0f;
                BoundLogMassKg = 0f;
                BoundLogCgOffsetAlongAxleZ = 0f;
                PartialSkiddingMode = 0;
                return;
            }

            if (BoundLogCount > MaxLogSlots) BoundLogCount = MaxLogSlots;

            float totalMass = 0f;
            float heavyMass = 0f;
            byte heavyCount = 0;
            float maxLen = 0f;
            float weightedCgSum = 0f;
            uint topId = 0;
            TimberWoodSpecies topSp = default;
            float topDiam = 0f;

            for (int i = 0; i < BoundLogCount; i++)
            {
                GetSlot(i, out uint pid, out TimberWoodSpecies sp, out float len, out float diam, out float mass, out float cgZ);
                CartCargoKind ck = GetSlotCargoKind(i);
                float safeMass = MathF.Max(0f, mass);
                totalMass += safeMass;
                if (LogArchCartPhysics.IsHeavyBeamCargo(ck))
                {
                    heavyCount++;
                    heavyMass += safeMass;
                }
                if (len > maxLen) maxLen = len;
                weightedCgSum += safeMass * cgZ;
                topId = pid;
                topSp = sp;
                topDiam = diam;
            }

            HasBoundLog = 1;
            BoundHeavyBeamCount = heavyCount;
            BoundHeavyBeamMassKg = heavyMass;
            BoundLogPieceId = topId;
            BoundSpecies = topSp;
            BoundLogLengthM = maxLen;
            BoundLogDiameterM = topDiam;
            BoundLogMassKg = totalMass;
            BoundLogCgOffsetAlongAxleZ = totalMass > 1e-4f ? (weightedCgSum / totalMass) : 0f;
            PartialSkiddingMode = maxLen >= LogArchCartPhysics.PartialSkidLengthThresholdM ? (byte)1 : (byte)0;
        }
    }

    /// <summary>
    /// KM-2.1 / DOK3 Bolum 5.3: Sifir-Patlama Log Arch / Kutuk El Arabasi Cekirdek Fizigi (0 B GC).
    /// - Strapped Compound Mass: En fazla 3 tam boy kutuk tek bileske kutle + gercek CG hesabi (0 ic carpisma).
    /// - Clamped Raycast Suspansiyon: Negatif cekme veya fırlatma itkisi uretmez.
    /// </summary>
    public static class LogArchCartPhysics
    {
        public const int MaxLogSlots = LogArchCartState.MaxLogSlots;
        public const int MaxHeavyBeamSlots = 3;
        public const float MaxHeavyBeamPayloadKg = 480.0f; // 3x SteelHBeamColumn (~420-450 kg)
        public const float MaxPayloadMassKg = 4800.0f;
        public const float HandleLeverLengthM = 2.10f;
        public const float PartialSkidLengthThresholdM = 6.0f;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsHeavyBeamCargo(CartCargoKind kind) =>
            kind == CartCargoKind.TimberBeam ||
            kind == CartCargoKind.GroovedTimberPost ||
            kind == CartCargoKind.SteelHBeamColumn ||
            kind == CartCargoKind.SteelXBraceAndDeck;

        public static float GetDefaultHeavyBeamMassKg(CartCargoKind kind) => kind switch
        {
            CartCargoKind.SteelHBeamColumn => 140.0f,
            CartCargoKind.SteelXBraceAndDeck => 55.0f,
            CartCargoKind.GroovedTimberPost => 55.0f,
            CartCargoKind.TimberBeam => 50.0f,
            CartCargoKind.LongPlank => 18.0f,
            _ => 80.0f
        };

        public static float GetDefaultHeavyBeamLengthM(CartCargoKind kind) => kind switch
        {
            CartCargoKind.SteelHBeamColumn => 4.0f,
            CartCargoKind.SteelXBraceAndDeck => 3.6f,
            CartCargoKind.GroovedTimberPost => 3.2f,
            CartCargoKind.TimberBeam => 3.5f,
            CartCargoKind.LongPlank => 3.0f,
            _ => 3.2f
        };

        public static string GetCargoTurkishLabel(CartCargoKind kind) => kind switch
        {
            CartCargoKind.SteelHBeamColumn => "Çelik H-Kiriş / Kolon",
            CartCargoKind.SteelXBraceAndDeck => "Çelik X-Çapraz & Trapez Sac",
            CartCargoKind.GroovedTimberPost => "Oluklu Ahşap Direk",
            CartCargoKind.TimberBeam => "Yapısal Ahşap Kiriş",
            CartCargoKind.LongPlank => "Uzun Kalas",
            CartCargoKind.RoundLog => "Tam Boy Kütük",
            _ => "Yük"
        };

        /// <summary>
        /// Faz R4.2A: Agir celik H-kolon, X-capraz/trapez sac, yapisal ahsap kiris veya oluklu diregi
        /// LogAndSteelCart uzerine (en fazla 3 yuva / ~450 kg agir kiris limiti) baglar ve cekme hizi/fren dengesini gunceller.
        /// </summary>
        public static bool TryBindHeavyBeam(
            ref LogArchCartState cart,
            CartCargoKind cargoKind,
            uint pieceId,
            float lengthM,
            float massKg,
            float cgOffsetFromAxleM,
            long currentTick,
            out string feedback,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            if (!IsHeavyBeamCargo(cargoKind))
            {
                feedback = "⚠️ Bu araba yuvasına yalnızca ağır çelik/ahşap kiriş veya kütük yüklenebilir.";
                return false;
            }
            if (cart.BoundLogCount >= MaxLogSlots || cart.BoundHeavyBeamCount >= MaxHeavyBeamSlots)
            {
                feedback = $"Kütük & Çelik Arabası dolu ({cart.BoundLogCount}/{MaxLogSlots}) — önce [E Basılı Tut] ile indirin.";
                return false;
            }

            float safeMass = massKg > 0.1f ? massKg : GetDefaultHeavyBeamMassKg(cargoKind);
            float safeLen = lengthM > 0.2f ? Math.Clamp(lengthM, 1.0f, 12.0f) : GetDefaultHeavyBeamLengthM(cargoKind);
            float projectedHeavyMass = MathF.Max(0f, cart.BoundHeavyBeamMassKg) + safeMass;
            if (projectedHeavyMass > MaxHeavyBeamPayloadKg)
            {
                feedback = $"⚠️ Ağır kiriş yükü ({projectedHeavyMass:0} kg) LogAndSteelCart ağır kiriş sınırını ({MaxHeavyBeamPayloadKg:0} kg) aşıyor!";
                return false;
            }

            float existingMass = cart.BoundLogCount > 0 ? MathF.Max(0f, cart.BoundLogMassKg) : 0f;
            if (existingMass + safeMass > MaxPayloadMassKg)
            {
                feedback = $"⚠️ Toplam yük ({existingMass + safeMass:0} kg) araba kapasitesini ({MaxPayloadMassKg:0} kg) aşıyor!";
                return false;
            }

            float clampedOffset = Math.Clamp(cgOffsetFromAxleM, -0.45f, 0.45f);
            float diam = cargoKind == CartCargoKind.SteelHBeamColumn ? 0.34f : 0.30f;
            int slotIdx = cart.BoundLogCount;
            cart.SetSlot(slotIdx, pieceId, TimberWoodSpecies.Ironwood, safeLen, diam, safeMass, clampedOffset);
            cart.SetSlotCargoKind(slotIdx, cargoKind);
            cart.BoundLogCount = (byte)(slotIdx + 1);
            cart.SyncAggregateFromSlots();
            RecomputeCompoundMassAndBalance(ref cart, terrainSlopeSin: 0f);

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = pieceId,
                    IslandId = (int)cart.CartId,
                    EventKind = RigidTimberTraceEventKind.CartLoadBound,
                    State = RigidTimberState.DynamicActive,
                    SoilDecision = SoilEmbedDecision.ElasticBalanced,
                    EmbedDepthM = safeLen,
                    DriveMomentNm = cart.TongueWeightKg * WoodSpeciesPhysicsLut.GravityMps2 * HandleLeverLengthM,
                    ResistMomentNm = MaxHeavyBeamPayloadKg,
                    WoodYieldMomentNm = cart.TotalMassKg,
                    TiltDeg = cart.PitchTiltDeg,
                    StressRatio01 = Math.Clamp(cart.BoundHeavyBeamMassKg / MaxHeavyBeamPayloadKg, 0f, 1f),
                    DirX = cart.CombinedCgLocalZ,
                    DirY = cart.PullSpeedMultiplier,
                    DirZ = cart.BoundHeavyBeamCount
                };
                traceSink.Record(in ev, "LogArchCartPhysics.TryBindHeavyBeam");
            }

            feedback = $"🏗️ {GetCargoTurkishLabel(cargoKind)} ({safeLen:0.0}m, {safeMass:0} kg) Kütük & Çelik Arabasına yüklendi ({cart.BoundLogCount}/{MaxLogSlots} | Toplam: {cart.BoundLogMassKg:0} kg | Çekme Hızı: x{cart.PullSpeedMultiplier:0.00})";
            return true;
        }

        /// <summary>
        /// Tam boy bir kutugu (2m..20m) kesmeden Log Arch kemerine baglar (en fazla 3 adet), bileske kutle + CG + dil agirligini hesaplar.
        /// </summary>
        public static bool TryBindFullLog(
            ref LogArchCartState cart,
            in RigidStructurePiece logPiece,
            float logCgOffsetFromAxleM,
            long currentTick,
            out string feedback,
            IRigidPhysicsTraceSink? traceSink = null)
        {
            if (cart.BoundLogCount >= MaxLogSlots)
            {
                feedback = $"Kütük arabası dolu ({MaxLogSlots}/{MaxLogSlots}) — önce [E] basılı tutarak indirin.";
                return false;
            }

            float existingMass = cart.BoundLogCount > 0 ? MathF.Max(0f, cart.BoundLogMassKg) : 0f;
            float projectedMass = existingMass + MathF.Max(0f, logPiece.MassKg);
            if (projectedMass > MaxPayloadMassKg)
            {
                feedback = $"Bu yük ({projectedMass:0} kg) Kütük Arabasının taşıma kapasitesini ({MaxPayloadMassKg:0} kg) aşıyor!";
                return false;
            }

            // Uzun kutuklerde (6m+) agir dip ucu aks altinda askida tutulur, ince arka uc yerde suruklenir.
            float clampedOffset = Math.Clamp(logCgOffsetFromAxleM, -0.45f, 0.45f);
            int slotIdx = cart.BoundLogCount;
            cart.SetSlot(slotIdx, logPiece.PieceId, logPiece.Species, logPiece.LengthM, logPiece.DiameterM, logPiece.MassKg, clampedOffset);
            cart.SetSlotCargoKind(slotIdx, logPiece.Kind == RigidTimberPieceKind.Plank ? CartCargoKind.LongPlank : CartCargoKind.RoundLog);
            cart.BoundLogCount = (byte)(slotIdx + 1);
            cart.SyncAggregateFromSlots();

            RecomputeCompoundMassAndBalance(ref cart, terrainSlopeSin: 0f);

            if (traceSink != null && traceSink.IsEnabled)
            {
                var ev = new RigidPhysicsTraceEvent
                {
                    Tick = currentTick,
                    PieceId = logPiece.PieceId,
                    IslandId = (int)cart.CartId,
                    EventKind = RigidTimberTraceEventKind.CartLoadBound,
                    State = RigidTimberState.DynamicActive,
                    SoilDecision = SoilEmbedDecision.ElasticBalanced,
                    EmbedDepthM = logPiece.LengthM,
                    DriveMomentNm = cart.TongueWeightKg * WoodSpeciesPhysicsLut.GravityMps2 * HandleLeverLengthM,
                    ResistMomentNm = MaxPayloadMassKg,
                    WoodYieldMomentNm = cart.TotalMassKg,
                    TiltDeg = cart.PitchTiltDeg,
                    StressRatio01 = Math.Clamp(cart.BoundLogMassKg / MaxPayloadMassKg, 0f, 1f),
                    DirX = cart.CombinedCgLocalZ,
                    DirY = cart.PullSpeedMultiplier,
                    DirZ = cart.PartialSkiddingMode
                };
                traceSink.Record(in ev, "LogArchCartPhysics.TryBindFullLog");
            }

            string modeLabel = cart.PartialSkiddingMode != 0 ? "Kısmi Sürükleme (6m+)" : "Tam Askı";
            feedback = $"🪵 Kütük Arabasına Bağlandı ({cart.BoundLogCount}/{MaxLogSlots} | {modeLabel}): {logPiece.LengthM:0.0}m | Toplam: {cart.BoundLogMassKg:0} kg | Dil: {cart.TongueWeightKg:0.0} kg";
            return true;
        }

        /// <summary>
        /// LIFO (son eklenen ust yuva) mantigiyla tek bir kutugu veya agir kirisi indirir ve yuk turunu dondurur.
        /// </summary>
        public static bool TryUnbindTopCargo(
            ref LogArchCartState cart,
            out CartCargoKind cargoKind,
            out uint pieceId,
            out TimberWoodSpecies species,
            out float lengthM,
            out float diameterM,
            out float massKg)
        {
            cargoKind = CartCargoKind.None;
            if (cart.BoundLogCount == 0)
            {
                if (cart.HasBoundLog != 0)
                {
                    cargoKind = CartCargoKind.RoundLog;
                    pieceId = cart.BoundLogPieceId;
                    species = cart.BoundSpecies;
                    lengthM = cart.BoundLogLengthM;
                    diameterM = cart.BoundLogDiameterM;
                    massKg = cart.BoundLogMassKg;
                    ClearBoundLog(ref cart);
                    return true;
                }
                pieceId = 0;
                species = default;
                lengthM = 0f;
                diameterM = 0f;
                massKg = 0f;
                return false;
            }

            int topIdx = cart.BoundLogCount - 1;
            cargoKind = cart.GetSlotCargoKind(topIdx);
            if (cargoKind == CartCargoKind.None) cargoKind = CartCargoKind.RoundLog;
            cart.GetSlot(topIdx, out pieceId, out species, out lengthM, out diameterM, out massKg, out _);
            cart.ClearSlot(topIdx);
            cart.BoundLogCount = (byte)topIdx;
            cart.SyncAggregateFromSlots();
            RecomputeCompoundMassAndBalance(ref cart, terrainSlopeSin: 0f);
            return true;
        }

        /// <summary>
        /// LIFO (son eklenen ust yuva) mantigiyla tek bir kutugu indirir ve bileske dengeyi yeniden hesaplar.
        /// </summary>
        public static bool TryUnbindTopLog(
            ref LogArchCartState cart,
            out uint pieceId,
            out TimberWoodSpecies species,
            out float lengthM,
            out float diameterM,
            out float massKg)
        {
            return TryUnbindTopCargo(ref cart, out _, out pieceId, out species, out lengthM, out diameterM, out massKg);
        }

        public static void ClearBoundLog(ref LogArchCartState cart)
        {
            cart.ClearSlot(0);
            cart.ClearSlot(1);
            cart.ClearSlot(2);
            cart.BoundLogCount = 0;
            cart.SyncAggregateFromSlots();
            RecomputeCompoundMassAndBalance(ref cart, terrainSlopeSin: 0f);
        }

        public static void UnbindLog(ref LogArchCartState cart) => ClearBoundLog(ref cart);

        /// <summary>
        /// Arabanin toplam kutlesini, bileske agirlik merkezini (CG), cekme kolu dil agirligini ve egime bagli hiz carpanini gunceller.
        /// </summary>
        public static void RecomputeCompoundMassAndBalance(ref LogArchCartState cart, float terrainSlopeSin)
        {
            float emptyM = MathF.Max(20f, cart.EmptyCartMassKg);
            float logM = 0f;
            float axleCarriedLogM = 0f;
            float weightedLogMomentZ = 0f;

            if (cart.BoundLogCount > 0)
            {
                int count = Math.Min((int)cart.BoundLogCount, MaxLogSlots);
                for (int i = 0; i < count; i++)
                {
                    cart.GetSlot(i, out _, out _, out float len, out _, out float mass, out float cgZ);
                    float safeM = MathF.Max(0f, mass);
                    logM += safeM;
                    float carried = len >= PartialSkidLengthThresholdM ? (safeM * 0.65f) : safeM;
                    axleCarriedLogM += carried;
                    weightedLogMomentZ += carried * cgZ;
                }
            }
            else if (cart.HasBoundLog != 0)
            {
                logM = MathF.Max(0f, cart.BoundLogMassKg);
                axleCarriedLogM = cart.PartialSkiddingMode != 0 ? (logM * 0.65f) : logM;
                weightedLogMomentZ = axleCarriedLogM * cart.BoundLogCgOffsetAlongAxleZ;
            }

            float totalM = emptyM + axleCarriedLogM;
            cart.TotalMassKg = totalM;

            float emptyCgZ = 0.15f;
            float combinedCgZ = (emptyM * emptyCgZ + weightedLogMomentZ) / MathF.Max(1f, totalM);
            cart.CombinedCgLocalZ = combinedCgZ;

            // Dil agirligi (kg): dingil momentinden cekme kolu ucuna dusen dusey yuk
            float tongueKg = (totalM * combinedCgZ) / HandleLeverLengthM;
            cart.TongueWeightKg = Math.Clamp(tongueKg, -35f, 95f);

            // CG ofsetine gore gorsel sasi egimi (derece)
            cart.PitchTiltDeg = Math.Clamp(combinedCgZ * 18.0f, -12f, 12f);

            // Hiz carpani: 0..450 kg agir celik/ahsap kiris ve 450..4800 kg dev kutuklerde kademeli kutleye duyarli yavaslama + fren direnci
            float heavyBandRatio = Math.Clamp(logM / 450.0f, 0f, 1.0f);
            float megaBandRatio = logM > 450.0f ? Math.Clamp((logM - 450.0f) / (MaxPayloadMassKg - 450.0f), 0f, 1.0f) : 0f;
            float massPenalty = heavyBandRatio * 0.36f + megaBandRatio * 0.24f;
            float massFactor = 1.0f - Math.Clamp(massPenalty, 0f, 0.60f);
            float uphillPenalty = terrainSlopeSin > 0.02f ? Math.Clamp(terrainSlopeSin * 0.85f, 0f, 0.38f) : 0f;
            float skidPenalty = cart.PartialSkiddingMode != 0 ? 0.08f : 0f;
            float baseSpeed = Math.Clamp(massFactor - uphillPenalty - skidPenalty, 0.30f, 1.0f);

            // Agir yukte fren tepkisi daha yavas durur (atalet etkisi); fren basiliysa 0.12..0.22 arasi sikistirma
            float brakeResponse = Math.Clamp(1.0f - heavyBandRatio * 0.42f - megaBandRatio * 0.18f, 0.40f, 1.0f);
            cart.BrakeResponseFactor = brakeResponse;
            float brakeScale = 0.12f + (1.0f - brakeResponse) * 0.10f;
            cart.PullSpeedMultiplier = cart.BrakeEngaged != 0 ? (baseSpeed * brakeScale) : baseSpeed;
        }

        /// <summary>
        /// Clamped Raycast Suspansiyon yay-sonumleyici kuvveti (DOK3 Bolum 5.3).
        /// Negatif cekme kuvveti (0 alti) ve penetrasyon firlatmasi (maxForce clamp) asla uretmez.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float ComputeClampedSuspensionForce(
            float restLengthM,
            float currentHitDistanceM,
            float verticalPointVelocityMps,
            float springStiffnessNPerM,
            float damperNsPerM,
            float maxForceN)
        {
            float compression = Math.Clamp(restLengthM - currentHitDistanceM, 0f, restLengthM);
            if (compression <= 0f)
            {
                return 0f;
            }

            float rawForce = compression * springStiffnessNPerM - verticalPointVelocityMps * damperNsPerM;
            return Math.Clamp(rawForce, 0f, MathF.Max(100f, maxForceN));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsSteelCargoKind(CartCargoKind kind)
            => kind == CartCargoKind.SteelHBeamColumn || kind == CartCargoKind.SteelXBraceAndDeck;

        public static void ResolveUnloadRigidSpec(
            CartCargoKind kind,
            out RigidTimberPieceKind pieceKind,
            out StructuralElementRole role,
            out byte defaultMaterialId)
        {
            switch (kind)
            {
                case CartCargoKind.SteelHBeamColumn:
                    pieceKind = RigidTimberPieceKind.SteelHBeam;
                    role = StructuralElementRole.SteelHBeamColumn;
                    defaultMaterialId = MaterialIdCatalog.StructuralSteelHBeam;
                    return;
                case CartCargoKind.SteelXBraceAndDeck:
                    pieceKind = RigidTimberPieceKind.SteelDeck;
                    role = StructuralElementRole.SteelXBrace;
                    defaultMaterialId = MaterialIdCatalog.CorrugatedSteelDeck;
                    return;
                case CartCargoKind.TimberBeam:
                    pieceKind = RigidTimberPieceKind.Beam;
                    role = StructuralElementRole.TimberMainGirder;
                    defaultMaterialId = MaterialIdCatalog.OakWood;
                    return;
                case CartCargoKind.GroovedTimberPost:
                    pieceKind = RigidTimberPieceKind.Post;
                    role = StructuralElementRole.TimberPost;
                    defaultMaterialId = MaterialIdCatalog.OakWood;
                    return;
                case CartCargoKind.LongPlank:
                    pieceKind = RigidTimberPieceKind.Plank;
                    role = StructuralElementRole.FloorJoistDeck;
                    defaultMaterialId = MaterialIdCatalog.WoodPlank;
                    return;
                default:
                    pieceKind = RigidTimberPieceKind.Log;
                    role = StructuralElementRole.NotchedWallLog;
                    defaultMaterialId = MaterialIdCatalog.OakWood;
                    return;
            }
        }
    }
}
