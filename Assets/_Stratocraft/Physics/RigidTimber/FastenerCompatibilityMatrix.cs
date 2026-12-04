#nullable enable
using System;
using System.Runtime.CompilerServices;

namespace Stratocraft.Physics.RigidTimber
{
    public enum SubstrateMaterialClass : byte
    {
        Wood = 0,
        StoneOrBrick = 1,
        EarthOrClay = 2,
        ThatchOrWattle = 3,
        Metal = 4
    }

    public enum FastenerKind : byte
    {
        None = 0,
        WoodenPeg = 1,
        WroughtIronNail = 2,
        PlantFiberLashing = 3,
        WetMortar = 4,
        AxeGrooveNotch = 5,
        ChiselStoneDowel = 6
    }

    [Flags]
    public enum FastenerAvailabilityFlags : ushort
    {
        None = 0,
        WoodenPeg = 1 << 0,
        WroughtIronNail = 1 << 1,
        PlantFiberLashing = 1 << 2,
        WetMortar = 1 << 3,
        AxeGrooveNotch = 1 << 4,
        ChiselStoneDowel = 1 << 5,
        All = WoodenPeg | WroughtIronNail | PlantFiberLashing | WetMortar | AxeGrooveNotch | ChiselStoneDowel
    }

    [Flags]
    public enum HandToolAvailabilityFlags : ushort
    {
        None = 0,
        Hammer = 1,
        Trowel = 2,
        Axe = 4,
        Chisel = 8
    }

    public readonly struct FasteningEvalResult
    {
        public readonly bool IsAllowed;
        public readonly FastenerKind ChosenFastener;
        public readonly HandToolAvailabilityFlags RequiredTool;
        public readonly int RequiredStrikesPerContact;
        public readonly TimberJoineryKind ResultJoineryKind;
        public readonly bool NeedsVisibleHardware;
        public readonly float ExpectedShearLimitMultiplier;
        public readonly bool YieldsSalvageOnDismantle;
        public readonly string FeedbackReason;

        public FasteningEvalResult(
            bool isAllowed,
            FastenerKind chosenFastener,
            HandToolAvailabilityFlags requiredTool,
            int requiredStrikesPerContact,
            TimberJoineryKind resultJoineryKind,
            bool needsVisibleHardware,
            float expectedShearLimitMultiplier,
            bool yieldsSalvageOnDismantle,
            string feedbackReason)
        {
            IsAllowed = isAllowed;
            ChosenFastener = chosenFastener;
            RequiredTool = requiredTool;
            RequiredStrikesPerContact = requiredStrikesPerContact;
            ResultJoineryKind = resultJoineryKind;
            NeedsVisibleHardware = needsVisibleHardware;
            ExpectedShearLimitMultiplier = expectedShearLimitMultiplier;
            YieldsSalvageOnDismantle = yieldsSalvageOnDismantle;
            FeedbackReason = feedbackReason;
        }
    }

    public readonly struct DismantleSalvageResult
    {
        public readonly int SalvagedCount;
        public readonly bool Shattered;
        public readonly bool IsIntactNail;
        public readonly bool IsBentNail;

        public DismantleSalvageResult(int salvagedCount, bool shattered, bool isIntactNail, bool isBentNail)
        {
            SalvagedCount = salvagedCount;
            Shattered = shattered;
            IsIntactNail = isIntactNail;
            IsBentNail = isBentNail;
        }
    }

    /// <summary>
    /// Faz F2: Malzeme-Alet-Baglanti Elemani Uyum Matrisi ve Sokum Geri Kazanim Kurallari (0 B GC).
    /// </summary>
    public static class FastenerCompatibilityMatrix
    {
        public static FasteningEvalResult EvaluateFastening(
            SubstrateMaterialClass pieceMat,
            SubstrateMaterialClass substrateMat,
            FastenerAvailabilityFlags availFasteners,
            HandToolAvailabilityFlags availTools,
            bool hasPreCutJoinery,
            bool isCreativeMode)
        {
            // 1) Tas / Kaya / Tugla alt yuzeye asla dogrudan civi veya ahsap kavela cakilamaz!
            if (substrateMat == SubstrateMaterialClass.StoneOrBrick)
            {
                if (pieceMat == SubstrateMaterialClass.StoneOrBrick)
                {
                    return TryEvaluateMortarOrDowelForStone(
                        availFasteners,
                        availTools,
                        isCreativeMode,
                        preferMortarOnly: true);
                }

                // Ahsap/Hasir/Metal -> Tas yuzey
                if (!isCreativeMode)
                {
                    bool hasMortar = (availFasteners & FastenerAvailabilityFlags.WetMortar) != 0;
                    bool hasDowel = (availFasteners & FastenerAvailabilityFlags.ChiselStoneDowel) != 0;
                    bool hasOnlyDirectPin = !hasMortar && !hasDowel &&
                        ((availFasteners & (FastenerAvailabilityFlags.WroughtIronNail | FastenerAvailabilityFlags.WoodenPeg)) != 0);

                    if (hasOnlyDirectPin)
                    {
                        return Reject("⛔ Taş/kaya yüzeye doğrudan çivi çakılamaz! Taş keskisi + dübel veya sıva harcı + mala gerekir.");
                    }

                    if (hasDowel)
                    {
                        if ((availTools & HandToolAvailabilityFlags.Chisel) == 0 ||
                            (availTools & HandToolAvailabilityFlags.Hammer) == 0)
                        {
                            return Reject("⛔ Taş dübeli için taş keskisi ve çekiç birlikte gerekir.");
                        }
                        return Allow(FastenerKind.ChiselStoneDowel, HandToolAvailabilityFlags.Chisel | HandToolAvailabilityFlags.Hammer,
                            3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.75f, yieldsSalvage: false,
                            "✅ Taş keskisi + dübel ile taş yüzeye sabitlenebilir.");
                    }

                    if (hasMortar)
                    {
                        if ((availTools & HandToolAvailabilityFlags.Trowel) == 0)
                        {
                            return Reject("⛔ Islak harç uygulamak için mala gerekir.");
                        }
                        return Allow(FastenerKind.WetMortar, HandToolAvailabilityFlags.Trowel,
                            2, TimberJoineryKind.MortarBonded, needsVisibleHardware: true, shearMult: 0.85f, yieldsSalvage: false,
                            "✅ Harç + mala ile taş yüzeye bağlanabilir.");
                    }

                    return Reject("⛔ Taş/kaya yüzeye doğrudan çivi çakılamaz! Taş keskisi + dübel veya sıva harcı + mala gerekir.");
                }
                else
                {
                    // Creative modda bile imkansiz kombinasyon (or. yalnizca civi/kavela verilip baska bir sey yoksa?):
                    // Creative envanter eksigini atlar ama gecerli olan en iyi tas baglantisini (dubel veya harc) secer.
                    if (availFasteners == FastenerAvailabilityFlags.WroughtIronNail ||
                        availFasteners == FastenerAvailabilityFlags.WoodenPeg)
                    {
                        return Reject("⛔ Taş/kaya yüzeye doğrudan çivi çakılamaz! Taş keskisi + dübel veya sıva harcı + mala gerekir.");
                    }
                    return Allow(FastenerKind.ChiselStoneDowel, HandToolAvailabilityFlags.Chisel | HandToolAvailabilityFlags.Hammer,
                        3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.75f, yieldsSalvage: false,
                        "✅ Creative: Taş dübeli ile taş yüzeye sabitlenir.");
                }
            }

            // Tas parcasi -> Ahsap / Toprak uzerine konuyorsa harc gerekir
            if (pieceMat == SubstrateMaterialClass.StoneOrBrick)
            {
                return TryEvaluateMortarOrDowelForStone(
                    availFasteners,
                    availTools,
                    isCreativeMode,
                    preferMortarOnly: true);
            }

            // 2) Saz / Hasir / Cit (ThatchOrWattle) -> Ahsap veya Cit
            if (pieceMat == SubstrateMaterialClass.ThatchOrWattle || substrateMat == SubstrateMaterialClass.ThatchOrWattle)
            {
                if (isCreativeMode)
                {
                    return Allow(FastenerKind.PlantFiberLashing, HandToolAvailabilityFlags.None,
                        2, TimberJoineryKind.RopeLashed, needsVisibleHardware: true, shearMult: 0.55f, yieldsSalvage: false,
                        "✅ Creative: Bitki lifi bağlama ile sabitlenir.");
                }

                if ((availFasteners & FastenerAvailabilityFlags.PlantFiberLashing) != 0)
                {
                    return Allow(FastenerKind.PlantFiberLashing, HandToolAvailabilityFlags.None,
                        2, TimberJoineryKind.RopeLashed, needsVisibleHardware: true, shearMult: 0.55f, yieldsSalvage: false,
                        "✅ Bitki lifi/halat elle bağlanabilir (2 vuruş/düğüm).");
                }

                if ((availFasteners & FastenerAvailabilityFlags.WoodenPeg) != 0)
                {
                    if ((availTools & HandToolAvailabilityFlags.Hammer) == 0)
                    {
                        return Reject("🔨 Çekiç olmadan çivi/kavela çakılamaz!");
                    }
                    return Allow(FastenerKind.WoodenPeg, HandToolAvailabilityFlags.Hammer,
                        3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.45f, yieldsSalvage: false,
                        "✅ Ahşap kavela + çekiç ile sabitlenir.");
                }

                return Reject("⛔ Saz/çıt bağlantısı için bitki lifi veya ahşap kavela gerekir.");
            }

            // 3) Toprak / Kil (EarthOrClay)
            if (pieceMat == SubstrateMaterialClass.EarthOrClay || substrateMat == SubstrateMaterialClass.EarthOrClay)
            {
                if (isCreativeMode)
                {
                    return Allow(FastenerKind.WetMortar, HandToolAvailabilityFlags.Trowel,
                        2, TimberJoineryKind.MortarBonded, needsVisibleHardware: true, shearMult: 0.85f, yieldsSalvage: false,
                        "✅ Creative: Kil/harc bağı ile sabitlenir.");
                }

                if ((availFasteners & FastenerAvailabilityFlags.WetMortar) != 0)
                {
                    if ((availTools & HandToolAvailabilityFlags.Trowel) == 0)
                    {
                        return Reject("⛔ Harç/sıva uygulamak için mala gerekir.");
                    }
                    return Allow(FastenerKind.WetMortar, HandToolAvailabilityFlags.Trowel,
                        2, TimberJoineryKind.MortarBonded, needsVisibleHardware: true, shearMult: 0.85f, yieldsSalvage: false,
                        "✅ Harç + mala ile toprak/kil yüzeye bağlanır.");
                }

                if ((availFasteners & FastenerAvailabilityFlags.WoodenPeg) != 0)
                {
                    if ((availTools & HandToolAvailabilityFlags.Hammer) == 0)
                    {
                        return Reject("🔨 Çekiç olmadan çivi/kavela çakılamaz!");
                    }
                    return Allow(FastenerKind.WoodenPeg, HandToolAvailabilityFlags.Hammer,
                        3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.45f, yieldsSalvage: false,
                        "✅ Ahşap kazık/kavela + çekiç ile sabitlenir.");
                }

                return Reject("⛔ Toprak/kil bağlantısı için ıslak harç (+ mala) veya ahşap kavela (+ çekiç) gerekir.");
            }

            // 4) Ahsap <-> Ahsap veya Metal <-> Ahsap/Metal
            if (isCreativeMode)
            {
                return Allow(FastenerKind.WroughtIronNail, HandToolAvailabilityFlags.Hammer,
                    3, TimberJoineryKind.IronNailed, needsVisibleHardware: true, shearMult: 1.0f, yieldsSalvage: true,
                    "✅ Creative: Dövme demir çivi ile sabitlenir.");
            }

            bool hasIronNail = (availFasteners & FastenerAvailabilityFlags.WroughtIronNail) != 0;
            bool hasWoodenPeg = (availFasteners & FastenerAvailabilityFlags.WoodenPeg) != 0;
            bool hasLashing = (availFasteners & FastenerAvailabilityFlags.PlantFiberLashing) != 0;
            bool hasAxeGroove = (availFasteners & FastenerAvailabilityFlags.AxeGrooveNotch) != 0;
            bool hasHammer = (availTools & HandToolAvailabilityFlags.Hammer) != 0;
            bool hasAxe = (availTools & HandToolAvailabilityFlags.Axe) != 0;

            if (hasIronNail && hasHammer)
            {
                return Allow(FastenerKind.WroughtIronNail, HandToolAvailabilityFlags.Hammer,
                    3, TimberJoineryKind.IronNailed, needsVisibleHardware: true, shearMult: 1.0f, yieldsSalvage: true,
                    "✅ Dövme demir çivi + çekiç ile güçlü bağlantı (3 vuruş).");
            }

            if (hasWoodenPeg && hasHammer)
            {
                return Allow(FastenerKind.WoodenPeg, HandToolAvailabilityFlags.Hammer,
                    3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.45f, yieldsSalvage: false,
                    "✅ Ahşap kavela + çekiç ile ilkel bağlantı (3 vuruş, düşük kesme dayanımı).");
            }

            if ((hasIronNail || hasWoodenPeg) && !hasHammer && !hasPreCutJoinery && !hasLashing)
            {
                return Reject("🔨 Çekiç olmadan çivi/kavela çakılamaz!");
            }

            if (hasPreCutJoinery && pieceMat == SubstrateMaterialClass.Wood && substrateMat == SubstrateMaterialClass.Wood)
            {
                return Allow(FastenerKind.AxeGrooveNotch, HandToolAvailabilityFlags.None,
                    1, TimberJoineryKind.SaddleNotch, needsVisibleHardware: false, shearMult: 0.70f, yieldsSalvage: false,
                    "✅ Hazır balta kertiği/oluk birbirine kenetlenir.");
            }

            if (hasLashing && pieceMat != SubstrateMaterialClass.Metal)
            {
                return Allow(FastenerKind.PlantFiberLashing, HandToolAvailabilityFlags.None,
                    2, TimberJoineryKind.RopeLashed, needsVisibleHardware: true, shearMult: 0.55f, yieldsSalvage: false,
                    "✅ Bitki lifi/halat ile bağlanabilir.");
            }

            if (hasAxeGroove && hasAxe && pieceMat == SubstrateMaterialClass.Wood && substrateMat == SubstrateMaterialClass.Wood)
            {
                return Allow(FastenerKind.AxeGrooveNotch, HandToolAvailabilityFlags.Axe,
                    2, TimberJoineryKind.SaddleNotch, needsVisibleHardware: false, shearMult: 0.70f, yieldsSalvage: false,
                    "✅ Balta ile kertik açarak birleştirilebilir.");
            }

            if ((hasIronNail || hasWoodenPeg) && !hasHammer)
            {
                return Reject("🔨 Çekiç olmadan çivi/kavela çakılamaz!");
            }

            return Reject("⛔ Uygun bağlantı elemanı (çivi, kavela, halat) veya el aleti bulunamadı.");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsFastenerCompatibleWithSubstrates(
            FastenerKind fastener,
            SubstrateMaterialClass pieceMat,
            SubstrateMaterialClass substrateMat)
        {
            if (fastener == FastenerKind.None) return false;
            if (substrateMat == SubstrateMaterialClass.StoneOrBrick)
            {
                if (fastener == FastenerKind.WroughtIronNail || fastener == FastenerKind.WoodenPeg)
                    return false;
                if (pieceMat == SubstrateMaterialClass.StoneOrBrick)
                    return fastener == FastenerKind.WetMortar || fastener == FastenerKind.ChiselStoneDowel;
                return fastener == FastenerKind.WetMortar || fastener == FastenerKind.ChiselStoneDowel;
            }
            if (pieceMat == SubstrateMaterialClass.StoneOrBrick)
            {
                return fastener == FastenerKind.WetMortar || fastener == FastenerKind.ChiselStoneDowel;
            }
            if (fastener == FastenerKind.AxeGrooveNotch)
            {
                return pieceMat == SubstrateMaterialClass.Wood && substrateMat == SubstrateMaterialClass.Wood;
            }
            return true;
        }

        public static int EvaluateDismantleSalvage(TimberJoineryKind joinery, uint seed)
        {
            return EvaluateDismantleSalvage(joinery, seed, out _);
        }

        /// <summary>
        /// [K] sokumunde baglanti elemaninin geri kazanimini hesaplar:
        /// - Pegged (WoodenPeg) -> 0 (parcalanir, Shattered = true)
        /// - IronNailed -> 1 (%70 saglam civi, %30 egilmis civi)
        /// </summary>
        public static int EvaluateDismantleSalvage(TimberJoineryKind joinery, uint seed, out DismantleSalvageResult details)
        {
            if (joinery == TimberJoineryKind.Pegged)
            {
                details = new DismantleSalvageResult(salvagedCount: 0, shattered: true, isIntactNail: false, isBentNail: false);
                return 0;
            }

            if (joinery == TimberJoineryKind.IronNailed)
            {
                uint h = seed * 747796405u + 2891336453u;
                h = ((h >> (int)((h >> 28) + 4u)) ^ h) * 277803737u;
                h ^= h >> 22;
                bool intact = (h % 100u) < 70u;
                details = new DismantleSalvageResult(salvagedCount: 1, shattered: false, isIntactNail: intact, isBentNail: !intact);
                return 1;
            }

            details = new DismantleSalvageResult(salvagedCount: 0, shattered: false, isIntactNail: false, isBentNail: false);
            return 0;
        }

        private static FasteningEvalResult TryEvaluateMortarOrDowelForStone(
            FastenerAvailabilityFlags availFasteners,
            HandToolAvailabilityFlags availTools,
            bool isCreativeMode,
            bool preferMortarOnly)
        {
            if (isCreativeMode)
            {
                if (availFasteners == FastenerAvailabilityFlags.WroughtIronNail ||
                    availFasteners == FastenerAvailabilityFlags.WoodenPeg)
                {
                    return Reject("⛔ Taş/kaya yüzeye doğrudan çivi çakılamaz! Taş keskisi + dübel veya sıva harcı + mala gerekir.");
                }
                return Allow(FastenerKind.WetMortar, HandToolAvailabilityFlags.Trowel,
                    2, TimberJoineryKind.MortarBonded, needsVisibleHardware: true, shearMult: 0.85f, yieldsSalvage: false,
                    "✅ Creative: Harç + mala ile taş örgü bağlanır.");
            }

            bool hasMortar = (availFasteners & FastenerAvailabilityFlags.WetMortar) != 0;
            bool hasTrowel = (availTools & HandToolAvailabilityFlags.Trowel) != 0;
            bool hasOnlyNailOrPeg = !hasMortar &&
                ((availFasteners & (FastenerAvailabilityFlags.WroughtIronNail | FastenerAvailabilityFlags.WoodenPeg)) != 0);

            if (hasOnlyNailOrPeg)
            {
                return Reject("⛔ Taş/kaya yüzeye doğrudan çivi çakılamaz! Taş keskisi + dübel veya sıva harcı + mala gerekir.");
            }

            if (!hasMortar)
            {
                if (!preferMortarOnly && (availFasteners & FastenerAvailabilityFlags.ChiselStoneDowel) != 0)
                {
                    if ((availTools & (HandToolAvailabilityFlags.Chisel | HandToolAvailabilityFlags.Hammer)) ==
                        (HandToolAvailabilityFlags.Chisel | HandToolAvailabilityFlags.Hammer))
                    {
                        return Allow(FastenerKind.ChiselStoneDowel, HandToolAvailabilityFlags.Chisel | HandToolAvailabilityFlags.Hammer,
                            3, TimberJoineryKind.Pegged, needsVisibleHardware: true, shearMult: 0.75f, yieldsSalvage: false,
                            "✅ Taş keskisi + dübel ile bağlanır.");
                    }
                    return Reject("⛔ Taş dübeli için taş keskisi ve çekiç gerekir.");
                }
                return Reject("⛔ Taş/tuğla örgü için ıslak harç + mala gerekir.");
            }

            if (!hasTrowel)
            {
                return Reject("⛔ Islak harç uygulamak için mala gerekir.");
            }

            return Allow(FastenerKind.WetMortar, HandToolAvailabilityFlags.Trowel,
                2, TimberJoineryKind.MortarBonded, needsVisibleHardware: true, shearMult: 0.85f, yieldsSalvage: false,
                "✅ Islak harç + mala ile taş/tuğla örgü bağlanır (2 uygulama).");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static FasteningEvalResult Allow(
            FastenerKind fastener,
            HandToolAvailabilityFlags tool,
            int strikes,
            TimberJoineryKind joinery,
            bool needsVisibleHardware,
            float shearMult,
            bool yieldsSalvage,
            string reason)
        {
            return new FasteningEvalResult(
                isAllowed: true,
                chosenFastener: fastener,
                requiredTool: tool,
                requiredStrikesPerContact: strikes,
                resultJoineryKind: joinery,
                needsVisibleHardware: needsVisibleHardware,
                expectedShearLimitMultiplier: shearMult,
                yieldsSalvageOnDismantle: yieldsSalvage,
                feedbackReason: reason);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static FasteningEvalResult Reject(string reason)
        {
            return new FasteningEvalResult(
                isAllowed: false,
                chosenFastener: FastenerKind.None,
                requiredTool: HandToolAvailabilityFlags.None,
                requiredStrikesPerContact: 0,
                resultJoineryKind: TimberJoineryKind.FrictionOnly,
                needsVisibleHardware: false,
                expectedShearLimitMultiplier: 0f,
                yieldsSalvageOnDismantle: false,
                feedbackReason: reason);
        }
    }
}
