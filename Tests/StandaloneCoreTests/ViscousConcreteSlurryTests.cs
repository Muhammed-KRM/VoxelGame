#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Systems;
using Stratocraft.Physics.Concrete;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R3.3 Deterministik .NET 10 Birim ve Sozlesme Testleri:
    /// - 4 viskoz beton karisimi (Grobeton, RomanPozzolana, StructuralC25, HydraulicResonanceC40) ayrik reoloji/kimya sabitleri ve uretim zinciri
    /// - Su-alti priz: RomanPozzolana kalipsiz su altinda Cure01 == 1.0f (%0 mukavemet kaybi), normal StructuralC25 yikanma (washout)
    /// - Soguk biyom (&lt;= -10 °C): HydraulicResonanceC40 cezasiz kur, korumasiz StructuralC25 -%40 don hasari, SiteBrazier (4.5 m) don onleme + 0.40x -&gt; 1.15x hizlandirma
    /// - Izole 0.20 m Bingham bulamac: kalip ici dokumde sifir sizinti (k_form = 0) ve duz yukselen sivi yuzey; ciplak zeminde Bingham egimiyle akip yerlesen yuvarlak Slump Puddle
    /// - Hidrostatik kalip patlamasi (Blowout): desteksiz h &gt; 1.20 m dokumde EvaluateHydrostaticBlowout == true + TriggerFormworkReleaseOrBlowout ile zemine yayilma ([R3-BLOWOUT] + [R3-SLURRY])
    /// - 3 sikistirma aleti (IronTampingRod, WoodenFormworkMallet, ResonanceCompactionStaff) AirVoid01 dusurme ve mukavemet artisi
    /// - Pot-Life (12-18 dk = 720-1080 sn): ContinuousPaddleMixer calisirken (ve [F4] Creative modda) duraklama, durdugunda sure sonunda kapta katilasma ([R3-POTLIFE])
    /// - Steady-state 0 B GC Alloc garantisi (StepSimulation aktif Bingham akisi, kur ilerlemesi ve yerlesmis durum)
    /// </summary>
    [TestFixture]
    public sealed class ViscousConcreteSlurryTests
    {
        private readonly List<string> _capturedLogs = new(64);

        [SetUp]
        public void SetUp()
        {
            _capturedLogs.Clear();
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            RevisionDiagnosticLogger.TestSink = msg => _capturedLogs.Add(msg);
        }

        [TearDown]
        public void TearDown()
        {
            RevisionDiagnosticLogger.TestSink = null;
            RevisionDiagnosticLogger.Enabled = true;
            RevisionDiagnosticLogger.Clear();
            _capturedLogs.Clear();
        }

        // =========================================================================
        // 1) 4 Beton Karisimi Ayrik Sabitleri (w/c, Yield Stress, Su-Alti, Don) & Tarifler
        // =========================================================================
        [Test]
        public void R3_01_AllFourConcreteMixes_HaveDistinctConstantsAndCompleteCraftingChain()
        {
            Assert.That((byte)ConcreteMixKind.None, Is.EqualTo(0));
            Assert.That((byte)ConcreteMixKind.Grobeton, Is.EqualTo(1));
            Assert.That((byte)ConcreteMixKind.RomanPozzolana, Is.EqualTo(2));
            Assert.That((byte)ConcreteMixKind.StructuralC25, Is.EqualTo(3));
            Assert.That((byte)ConcreteMixKind.HydraulicResonanceC40, Is.EqualTo(4));

            ConcreteMixKind[] mixes =
            {
                ConcreteMixKind.Grobeton,
                ConcreteMixKind.RomanPozzolana,
                ConcreteMixKind.StructuralC25,
                ConcreteMixKind.HydraulicResonanceC40
            };

            var wcSet = new HashSet<float>();
            var yieldSet = new HashSet<float>();
            var slopeSet = new HashSet<float>();
            var potLifeSet = new HashSet<float>();
            var strengthSet = new HashSet<float>();

            foreach (ConcreteMixKind mix in mixes)
            {
                ConcreteMixProfile p = ConcreteMixConstants.GetProfile(mix);
                Assert.That(p.MixKind, Is.EqualTo(mix));
                Assert.That(p.WaterCementRatio, Is.GreaterThan(0.30f).And.LessThan(0.80f));
                Assert.That(p.BinghamYieldStressPa, Is.GreaterThan(100f));
                Assert.That(p.PlasticViscosityPaSec, Is.GreaterThan(10f));
                Assert.That(p.YieldSlopeMPerM, Is.GreaterThan(0.05f).And.LessThan(0.50f));
                Assert.That(p.PotLifeSeconds, Is.InRange(ConcreteMixConstants.MinPotLifeSeconds, ConcreteMixConstants.MaxPotLifeSeconds));
                Assert.That(p.FullCureSeconds, Is.GreaterThan(60f));
                Assert.That(p.StrengthMultiplier, Is.GreaterThan(0.20f));
                Assert.That(p.DisplayName, Is.Not.Empty);
                Assert.That(p.VolumetricRatioLabel, Is.Not.Empty);

                Assert.That(wcSet.Add(p.WaterCementRatio), Is.True, $"Duplicate w/c ratio on {mix}");
                Assert.That(yieldSet.Add(p.BinghamYieldStressPa), Is.True, $"Duplicate Bingham yield stress on {mix}");
                Assert.That(slopeSet.Add(p.YieldSlopeMPerM), Is.True, $"Duplicate Bingham yield slope on {mix}");
                Assert.That(potLifeSet.Add(p.PotLifeSeconds), Is.True, $"Duplicate pot-life on {mix}");
                Assert.That(strengthSet.Add(p.StrengthMultiplier), Is.True, $"Duplicate strength multiplier on {mix}");
            }

            // Kesin w/c ve reoloji siralamasi
            Assert.That(ConcreteMixConstants.GetWaterCementRatio(ConcreteMixKind.Grobeton), Is.EqualTo(0.65f).Within(1e-4f));
            Assert.That(ConcreteMixConstants.GetWaterCementRatio(ConcreteMixKind.RomanPozzolana), Is.EqualTo(0.50f).Within(1e-4f));
            Assert.That(ConcreteMixConstants.GetWaterCementRatio(ConcreteMixKind.StructuralC25), Is.EqualTo(0.48f).Within(1e-4f));
            Assert.That(ConcreteMixConstants.GetWaterCementRatio(ConcreteMixKind.HydraulicResonanceC40), Is.EqualTo(0.40f).Within(1e-4f));

            Assert.That(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.Grobeton),
                Is.GreaterThan(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.RomanPozzolana)));
            Assert.That(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.RomanPozzolana),
                Is.GreaterThan(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.StructuralC25)));
            Assert.That(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.StructuralC25),
                Is.GreaterThan(ConcreteMixConstants.GetBinghamYieldStressPa(ConcreteMixKind.HydraulicResonanceC40)));

            // Su-alti priz ve <= -10 °C don direnci ayrimi
            Assert.That(ConcreteMixConstants.CuresUnderwater(ConcreteMixKind.Grobeton), Is.False);
            Assert.That(ConcreteMixConstants.CuresUnderwater(ConcreteMixKind.RomanPozzolana), Is.True);
            Assert.That(ConcreteMixConstants.CuresUnderwater(ConcreteMixKind.StructuralC25), Is.False);
            Assert.That(ConcreteMixConstants.CuresUnderwater(ConcreteMixKind.HydraulicResonanceC40), Is.False);

            Assert.That(ConcreteMixConstants.FreezeResistantBelowMinus10C(ConcreteMixKind.Grobeton), Is.False);
            Assert.That(ConcreteMixConstants.FreezeResistantBelowMinus10C(ConcreteMixKind.RomanPozzolana), Is.False);
            Assert.That(ConcreteMixConstants.FreezeResistantBelowMinus10C(ConcreteMixKind.StructuralC25), Is.False);
            Assert.That(ConcreteMixConstants.FreezeResistantBelowMinus10C(ConcreteMixKind.HydraulicResonanceC40), Is.True);

            Assert.That(ConcreteMixConstants.GetProfile(ConcreteMixKind.Grobeton).IsLevelingBedOnly, Is.True);
            Assert.That(ConcreteMixConstants.GetProfile(ConcreteMixKind.StructuralC25).IsLevelingBedOnly, Is.False);

            // Uretim zinciri (900 °C Kirec, 1450 °C Klinker -> El Degirmeni / Yel Degirmeni -> Portland, 4 kova ve 3 alet)
            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(
                PrimitiveCraftOutputId.QuicklimePowder, out ConcreteChemistryItemRecipe quicklimeRec), Is.True);
            Assert.That(quicklimeRec.RequiredTempCelsius, Is.EqualTo(900.0f).Within(1e-3f));
            Assert.That(quicklimeRec.InputCanonicalItem0, Is.EqualTo(CanonicalInventoryItemIds.LimestoneChunk));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(
                PrimitiveCraftOutputId.SlakedLimePaste, out ConcreteChemistryItemRecipe slakedRec), Is.True);
            Assert.That(slakedRec.Station, Is.EqualTo(CraftStationKind.MortarSlakingTrough));
            Assert.That(slakedRec.InputCanonicalItem0, Is.EqualTo(CanonicalInventoryItemIds.QuicklimePowder));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(
                PrimitiveCraftOutputId.CementClinkerNodule, out ConcreteChemistryItemRecipe clinkerRec), Is.True);
            Assert.That(clinkerRec.RequiredTempCelsius, Is.EqualTo(1450.0f).Within(1e-3f));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipeForStation(
                PrimitiveCraftOutputId.PortlandCementBag, CraftStationKind.HandQuernStone, out ConcreteChemistryItemRecipe quernCement), Is.True);
            Assert.That(quernCement.InputCanonicalItem0, Is.EqualTo(CanonicalInventoryItemIds.CementClinkerNodule));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipeForStation(
                PrimitiveCraftOutputId.PortlandCementBag, CraftStationKind.Windmill, out ConcreteChemistryItemRecipe windmillCement), Is.True);
            Assert.That(windmillCement.InputCanonicalItem0, Is.EqualTo(CanonicalInventoryItemIds.CementClinkerNodule));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(
                PrimitiveCraftOutputId.CrushedGravelAggregate, out ConcreteChemistryItemRecipe gravelRec), Is.True);
            Assert.That(gravelRec.OutputCanonicalItemId, Is.EqualTo(CanonicalInventoryItemIds.CrushedGravelAggregate));

            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteChemistryItemRecipe(
                PrimitiveCraftOutputId.PozzolanaVolcanicAsh, out ConcreteChemistryItemRecipe pozzolanaRec), Is.True);
            Assert.That(pozzolanaRec.OutputCanonicalItemId, Is.EqualTo(CanonicalInventoryItemIds.PozzolanaVolcanicAsh));

            foreach (ConcreteMixKind mix in mixes)
            {
                Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteMixRecipe(mix, out ConcreteChemistryItemRecipe mixRec), Is.True);
                Assert.That(mixRec.Station, Is.EqualTo(CraftStationKind.ConcreteMixingTrough));
                int bucketId = PrimitiveSurvivalCraftingCatalog.GetCanonicalBucketItemIdForMix(mix);
                Assert.That(bucketId, Is.GreaterThan(0));
                Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetConcreteMixKindForBucketItemId(bucketId, out ConcreteMixKind roundTrip), Is.True);
                Assert.That(roundTrip, Is.EqualTo(mix));
            }

            foreach (CompactionToolKind tool in new[]
            {
                CompactionToolKind.IronTampingRod,
                CompactionToolKind.WoodenFormworkMallet,
                CompactionToolKind.ResonanceCompactionStaff
            })
            {
                int toolItemId = PrimitiveSurvivalCraftingCatalog.GetCanonicalItemIdForCompactionTool(tool);
                Assert.That(toolItemId, Is.GreaterThan(0));
                Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetCompactionToolKindForItemId(toolItemId, out CompactionToolKind roundTripTool), Is.True);
                Assert.That(roundTripTool, Is.EqualTo(tool));
            }
        }

        // =========================================================================
        // 2) Su-Alti Priz: RomanPozzolana Cure01 == 1.0f (%0 Kayip) vs StructuralC25 Yikanma
        // =========================================================================
        [Test]
        public void R3_02_UnderwaterCuring_RomanPozzolanaCuresToFullStrength_WhileUncontainedStructuralC25WashesOut()
        {
            // (a) Saf kimya denetleyicisi: RomanPozzolana kalipsiz su altinda %100 priz alir
            _capturedLogs.Clear();
            bool romanOk = ConcreteMixChemistryEvaluator.EvaluateUnderwaterCuring(
                ConcreteMixKind.RomanPozzolana,
                isUnderwater: true,
                isContainedInFormwork: false,
                out bool romanWashedOut,
                out float romanFactor,
                emitLog: true);

            Assert.That(romanOk, Is.True);
            Assert.That(romanWashedOut, Is.False);
            Assert.That(romanFactor, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-CHEM]").And.Contains("UnderwaterHydraulicCure"));

            float romanFullSec = ConcreteMixConstants.GetFullCureSeconds(ConcreteMixKind.RomanPozzolana);
            ConcreteCureEvaluationResult romanDry = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.RomanPozzolana,
                currentCure01: 0f,
                currentAirVoid01: 0.015f,
                dt: romanFullSec + 5f,
                ambientTempC: 18f,
                nearBrazier: false,
                isUnderwater: false,
                isContainedInFormwork: false);

            ConcreteCureEvaluationResult romanSubmerged = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.RomanPozzolana,
                currentCure01: 0f,
                currentAirVoid01: 0.015f,
                dt: romanFullSec + 5f,
                ambientTempC: 18f,
                nearBrazier: false,
                isUnderwater: true,
                isContainedInFormwork: false);

            Assert.That(romanSubmerged.WashedOutUnderwater, Is.False);
            Assert.That(romanSubmerged.NextCure01, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(romanSubmerged.EffectiveStrengthMultiplier, Is.EqualTo(romanDry.EffectiveStrengthMultiplier).Within(1e-5f),
                "RomanPozzolana underwater curing must suffer zero strength loss.");

            // (b) Normal StructuralC25 acik su altinda yikanir (washout)
            _capturedLogs.Clear();
            bool c25Ok = ConcreteMixChemistryEvaluator.EvaluateUnderwaterCuring(
                ConcreteMixKind.StructuralC25,
                isUnderwater: true,
                isContainedInFormwork: false,
                out bool c25WashedOut,
                out float c25Factor,
                emitLog: true);

            Assert.That(c25Ok, Is.False);
            Assert.That(c25WashedOut, Is.True);
            Assert.That(c25Factor, Is.EqualTo(0.0f).Within(1e-5f));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-CHEM]").And.Contains("UnderwaterWashout"));

            ConcreteCureEvaluationResult c25Submerged = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.StructuralC25,
                currentCure01: 0.20f,
                currentAirVoid01: 0.05f,
                dt: 10f,
                ambientTempC: 18f,
                nearBrazier: false,
                isUnderwater: true,
                isContainedInFormwork: false);

            Assert.That(c25Submerged.WashedOutUnderwater, Is.True);
            Assert.That(c25Submerged.NextCure01, Is.EqualTo(0.0f).Within(1e-5f));
            Assert.That(c25Submerged.EffectiveStrengthMultiplier, Is.EqualTo(0.0f).Within(1e-5f));

            // (c) ViscousConcreteSlurrySystem entegrasyonu: su altinda RomanPozzolana Cure01 == 1.0f olur, StructuralC25 yikanir
            var slurry = new ViscousConcreteSlurrySystem();
            int romanPuddle = slurry.InjectPour(
                new Vector3(0f, 2f, 0f),
                ConcreteMixKind.RomanPozzolana,
                volumeLiters: 32.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (_, _) => 2f);
            slurry.SetPuddleSubmergedState(romanPuddle, isUnderwater: true);

            int c25Puddle = slurry.InjectPour(
                new Vector3(20f, 2f, 20f),
                ConcreteMixKind.StructuralC25,
                volumeLiters: 32.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (_, _) => 2f);
            slurry.SetPuddleSubmergedState(c25Puddle, isUnderwater: true);

            _capturedLogs.Clear();
            int totalSteps = (int)MathF.Ceiling(romanFullSec / 10f) + 2;
            for (int step = 0; step < totalSteps; step++)
            {
                slurry.StepSimulation(10f, ambientTempC: 16f, nearBrazier: false, out _);
            }

            ref readonly SlurryPuddleHeader romanHeader = ref slurry.GetPuddleHeader(romanPuddle);
            Assert.That(romanHeader.WetCellCount, Is.GreaterThan(0));
            Assert.That(romanHeader.TotalVolumeLiters, Is.EqualTo(32.0f).Within(0.25f));
            Assert.That(romanHeader.AverageCure01, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(romanHeader.IsFullyCured, Is.EqualTo((byte)1));

            ReadOnlySpan<SlurryColumnCell> romanCells = slurry.GetPuddleCellsSpan(romanPuddle);
            int verifiedRomanWet = 0;
            for (int i = 0; i < romanCells.Length; i++)
            {
                if (romanCells[i].HasFluid)
                {
                    verifiedRomanWet++;
                    Assert.That(romanCells[i].Cure01, Is.EqualTo(1.0f).Within(1e-4f));
                }
            }
            Assert.That(verifiedRomanWet, Is.EqualTo(romanHeader.WetCellCount));

            ref readonly SlurryPuddleHeader c25Header = ref slurry.GetPuddleHeader(c25Puddle);
            Assert.That(c25Header.WetCellCount, Is.EqualTo(0), "Uncontained underwater StructuralC25 puddle must wash out completely.");
            Assert.That(c25Header.TotalVolumeLiters, Is.EqualTo(0.0f).Within(1e-4f));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-CHEM]").And.Contains("SlurryUnderwaterWashout"));
        }

        // =========================================================================
        // 3) Soguk Biyom (<= -10 °C): C40 Donmaz, C25 -%40 Ceza, SiteBrazier 0.40x -> 1.15x
        // =========================================================================
        [Test]
        public void R3_03_ColdBiomeFrost_C40Immune_UnprotectedC25Loses40Percent_AndSiteBrazierPreventsFrostAndAcceleratesCure()
        {
            Assert.That(ConcreteMixChemistryEvaluator.IsNearSiteBrazier(Vector3.Zero, new Vector3(4.49f, 0f, 0f)), Is.True);
            Assert.That(ConcreteMixChemistryEvaluator.IsNearSiteBrazier(Vector3.Zero, new Vector3(4.55f, 0f, 0f)), Is.False);

            // (a) HydraulicResonanceC40: T0 = -10 °C (Alan 3 COMPLETE_SPEC).
            //     -5 °C'de don hasari olmadan priz alir; <= -10 °C'de kesin don kilidi (0.00x, don hasari yok).
            ConcreteMixChemistryEvaluator.EvaluateColdWeatherAndBrazier(
                ConcreteMixKind.HydraulicResonanceC40,
                ambientTempC: -18.0f,
                nearBrazier: false,
                out bool c40Frost,
                out float c40FrostMult,
                out float c40CureRate);

            Assert.That(c40Frost, Is.False);
            Assert.That(c40FrostMult, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(c40CureRate, Is.EqualTo(0.0f).Within(1e-5f), "C40 must freeze-lock at 0.00x when T <= -10C datum.");

            ConcreteCureEvaluationResult c40SubZeroCuring = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.HydraulicResonanceC40,
                currentCure01: 0f,
                currentAirVoid01: 0.010f,
                dt: 1000f,
                ambientTempC: -5.0f,
                nearBrazier: false);
            Assert.That(c40SubZeroCuring.HasFrostDamage, Is.False);
            Assert.That(c40SubZeroCuring.CureRateMultiplier, Is.EqualTo(0.50f).Within(1e-5f));
            Assert.That(c40SubZeroCuring.NextCure01, Is.EqualTo(1.0f).Within(1e-5f));

            ConcreteCureEvaluationResult c40ColdRes = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.HydraulicResonanceC40,
                currentCure01: 0.25f,
                currentAirVoid01: 0.010f,
                dt: 500f,
                ambientTempC: -15.0f,
                nearBrazier: false);
            Assert.That(c40ColdRes.HasFrostDamage, Is.False);
            Assert.That(c40ColdRes.FrostStrengthMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(c40ColdRes.NextCure01, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(c40ColdRes.EffectiveStrengthMultiplier,
                Is.EqualTo(ConcreteMixConstants.GetStrengthMultiplier(ConcreteMixKind.HydraulicResonanceC40)).Within(1e-5f));

            // (b) Korumasiz StructuralC25 <= -10 °C altinda %40 mukavemet kaybeder (0.60x) ve kesin don kilidine girer (0.00x)
            _capturedLogs.Clear();
            ConcreteMixChemistryEvaluator.EvaluateColdWeatherAndBrazier(
                ConcreteMixKind.StructuralC25,
                ambientTempC: -10.0f,
                nearBrazier: false,
                out bool c25Frost,
                out float c25FrostMult,
                out float c25ColdCureRate,
                emitLogOnFrost: true);

            Assert.That(c25Frost, Is.True);
            Assert.That(c25FrostMult, Is.EqualTo(0.60f).Within(1e-5f), "Unprotected StructuralC25 must suffer exact 40% frost penalty.");
            Assert.That(c25ColdCureRate, Is.EqualTo(0.0f).Within(1e-5f), "Alan 3 COMPLETE_SPEC: Normal mix T <= 0C must freeze-lock at 0.00x.");
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-CHEM]").And.Contains("ColdFrostPenalty"));

            ConcreteCureEvaluationResult c25ColdStep = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.StructuralC25,
                currentCure01: 0.10f,
                currentAirVoid01: 0.015f,
                dt: 60f,
                ambientTempC: -14.0f,
                nearBrazier: false,
                emitTransitionLogs: true);

            Assert.That(c25ColdStep.HasFrostDamage, Is.True);
            Assert.That(c25ColdStep.FrostStrengthMultiplier, Is.EqualTo(0.60f).Within(1e-5f));
            Assert.That(c25ColdStep.CureRateMultiplier, Is.EqualTo(0.0f).Within(1e-5f));
            Assert.That(c25ColdStep.EffectiveStrengthMultiplier, Is.EqualTo(0.60f).Within(1e-5f));
            Assert.That(c25ColdStep.NextCure01, Is.EqualTo(0.10f).Within(1e-5f));

            // (c) SiteBrazier (nearBrazier = true): T_local = max(ambient, +15°C) ile don kilidini kırar ve 1.15x priz alir
            ConcreteMixChemistryEvaluator.EvaluateColdWeatherAndBrazier(
                ConcreteMixKind.StructuralC25,
                ambientTempC: -20.0f,
                nearBrazier: true,
                out bool brazierFrost,
                out float brazierFrostMult,
                out float brazierCureRate);

            Assert.That(brazierFrost, Is.False);
            Assert.That(brazierFrostMult, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(brazierCureRate, Is.EqualTo(1.15f).Within(1e-5f));

            ConcreteCureEvaluationResult c25BrazierStep = ConcreteMixChemistryEvaluator.StepConcreteCuring(
                ConcreteMixKind.StructuralC25,
                currentCure01: 0.10f,
                currentAirVoid01: 0.015f,
                dt: 60f,
                ambientTempC: -14.0f,
                nearBrazier: true);

            Assert.That(c25BrazierStep.HasFrostDamage, Is.False);
            Assert.That(c25BrazierStep.FrostStrengthMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
            Assert.That(c25BrazierStep.CureRateMultiplier, Is.EqualTo(1.15f).Within(1e-5f));
            Assert.That(c25BrazierStep.EffectiveStrengthMultiplier, Is.EqualTo(1.0f).Within(1e-5f));

            float coldGain = c25ColdStep.NextCure01 - 0.10f;
            float brazierGain = c25BrazierStep.NextCure01 - 0.10f;
            Assert.That(coldGain, Is.EqualTo(0.0f).Within(1e-5f));
            Assert.That(brazierGain, Is.GreaterThan(0.0f),
                "SiteBrazier must break the 0.00x freeze lock by raising T_local to max(ambient, +15C).");

            // (d) Slurry cozucusunde -15 °C don hasari vs SiteBrazier korumasi
            var coldSlurry = new ViscousConcreteSlurrySystem();
            int frozenPuddle = coldSlurry.InjectPour(new Vector3(0f, 0f, 0f), ConcreteMixKind.StructuralC25, 16f, true, 0.30f, 0.30f, null);
            coldSlurry.StepSimulation(2.0f, ambientTempC: -15.0f, nearBrazier: false, out _);
            Assert.That(HasAnyFrostDamagedCell(coldSlurry, frozenPuddle), Is.True);

            var warmSlurry = new ViscousConcreteSlurrySystem();
            int brazierPuddle = warmSlurry.InjectPour(new Vector3(0f, 0f, 0f), ConcreteMixKind.StructuralC25, 16f, true, 0.30f, 0.30f, null);
            int c40Puddle = warmSlurry.InjectPour(new Vector3(20f, 0f, 20f), ConcreteMixKind.HydraulicResonanceC40, 16f, true, 0.30f, 0.30f, null);
            warmSlurry.StepSimulation(2.0f, ambientTempC: -15.0f, nearBrazier: true, out _);
            Assert.That(HasAnyFrostDamagedCell(warmSlurry, brazierPuddle), Is.False);
            warmSlurry.StepSimulation(2.0f, ambientTempC: -15.0f, nearBrazier: false, out _);
            Assert.That(HasAnyFrostDamagedCell(warmSlurry, c40Puddle), Is.False);
        }

        // =========================================================================
        // 4a) Izole 0.20 m Bingham Bulamac: Kalip Ici Dokum (k_form = 0, Duz Yukselen Yuzey)
        // =========================================================================
        [Test]
        public void R3_04_ConfinedFormworkPour_StaysStrictlyContainedWithZeroLeakageAndFlatRisingSurface()
        {
            Assert.That(ViscousConcreteSlurrySystem.CellSizeM, Is.EqualTo(0.20f).Within(1e-5f));
            Assert.That(ViscousConcreteSlurrySystem.MaxActivePuddles, Is.EqualTo(16));
            Assert.That(ViscousConcreteSlurrySystem.GridDim, Is.EqualTo(16));
            Assert.That(ViscousConcreteSlurrySystem.TotalPooledCells, Is.EqualTo(4096));

            var slurry = new ViscousConcreteSlurrySystem();
            Vector3 formCenter = new Vector3(10.0f, 5.0f, 10.0f);

            int puddleIdx = slurry.InjectPour(
                formCenter,
                ConcreteMixKind.StructuralC25,
                volumeLiters: 16.0f,
                isConfinedInFormwork: true,
                formHalfX: 0.35f,
                formHalfZ: 0.35f,
                terrainHeightSampler: (_, _) => 5.0f);

            Assert.That(puddleIdx, Is.GreaterThanOrEqualTo(0));
            float firstPourMaxSurface = slurry.GetPuddleHeader(puddleIdx).MaxSurfaceElevationM;

            // Ikinci ve ucuncu kova ayni kaliba dokuldugunde kalip icindeki sivi seviyesi duz bicimde yukselir
            int mergedIdx2 = slurry.InjectPour(formCenter, ConcreteMixKind.StructuralC25, 16.0f, true, 0.35f, 0.35f, (_, _) => 5.0f);
            int mergedIdx3 = slurry.InjectPour(formCenter, ConcreteMixKind.StructuralC25, 16.0f, true, 0.35f, 0.35f, (_, _) => 5.0f);
            Assert.That(mergedIdx2, Is.EqualTo(puddleIdx));
            Assert.That(mergedIdx3, Is.EqualTo(puddleIdx));

            for (int tick = 0; tick < 30; tick++)
            {
                slurry.StepSimulation(0.05f, ambientTempC: 20.0f, nearBrazier: false, out _);
            }

            ref readonly SlurryPuddleHeader header = ref slurry.GetPuddleHeader(puddleIdx);
            Assert.That(header.IsConfinedFormwork, Is.EqualTo((byte)1));
            Assert.That(header.IsFlowSettled, Is.EqualTo((byte)1));
            Assert.That(header.WetCellCount, Is.EqualTo(header.ConfinedCellCount));
            Assert.That(header.TotalVolumeLiters, Is.EqualTo(48.0f).Within(0.05f));
            Assert.That(header.MaxSurfaceElevationM, Is.GreaterThan(firstPourMaxSurface + 0.04f));
            Assert.That(header.MaxSurfaceElevationM - header.MinSurfaceElevationM, Is.LessThan(0.005f),
                "Confined formwork pour must settle to a flat rising surface.");

            // k_form = 0: Kalip disindaki HICBIR sutunda 1 damla bile beton sizintisi olamaz
            ReadOnlySpan<SlurryColumnCell> cells = slurry.GetPuddleCellsSpan(puddleIdx);
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].IsConfined == 0)
                {
                    Assert.That(cells[i].HasFluid, Is.False, $"Cell #{i} outside formwork leaked fluid depth={cells[i].FluidDepthM:F4}!");
                    Assert.That(cells[i].FluidDepthM, Is.EqualTo(0f));
                }
                else
                {
                    Assert.That(cells[i].HasFluid, Is.True);
                    Assert.That(cells[i].IsSettled, Is.EqualTo((byte)1));
                }
            }
        }

        // =========================================================================
        // 4b) Ciplak Zemin Kalipsiz Dokum: Bingham Egimli Yuvarlak Slump Puddle (Ne Su Gibi Sonsuz Ne De Kati Kup!)
        // =========================================================================
        [Test]
        public void R3_05_BareGroundUnconfinedPour_FlowsDownBinghamSlopeAndSettlesAsRoundedSlumpPuddle()
        {
            var slurry = new ViscousConcreteSlurrySystem();
            Vector3 pourPos = new Vector3(4.10f, 10.0f, 4.10f);

            _capturedLogs.Clear();
            int puddleIdx = slurry.InjectPour(
                pourPos,
                ConcreteMixKind.StructuralC25,
                volumeLiters: 48.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: (_, _) => 10.0f);

            Assert.That(puddleIdx, Is.GreaterThanOrEqualTo(0));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-SLURRY]").And.Contains("event=InjectPour"));

            ushort initialWetCells = slurry.GetPuddleHeader(puddleIdx).WetCellCount;
            Assert.That(initialWetCells, Is.EqualTo(5), "Initial spout splash starts concentrated at 5 center columns.");
            Assert.That(slurry.GetPuddleHeader(puddleIdx).IsFlowSettled, Is.EqualTo((byte)0));

            for (int tick = 0; tick < 160; tick++)
            {
                slurry.StepSimulation(0.05f, ambientTempC: 20.0f, nearBrazier: false, out _);
                if (slurry.GetPuddleHeader(puddleIdx).IsFlowSettled != 0)
                {
                    break;
                }
            }

            ref readonly SlurryPuddleHeader header = ref slurry.GetPuddleHeader(puddleIdx);
            Assert.That(header.IsFlowSettled, Is.EqualTo((byte)1), "Unconfined Bingham slurry must reach plastic yield equilibrium and settle.");
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-SLURRY]").And.Contains("event=SettleComplete"));
            Assert.That(header.TotalVolumeLiters, Is.EqualTo(48.0f).Within(0.25f), "Bingham flow must conserve mass/volume.");

            // 1) Su gibi sonsuz yayilma YOK: islak hucre sayisi genislemis (> 12) ancak sinirli (< 100 / 256) ve 16x16 dis siniri tamamen kuru!
            Assert.That(header.WetCellCount, Is.GreaterThan(12).And.LessThan(100));
            for (int g = 0; g < ViscousConcreteSlurrySystem.GridDim; g++)
            {
                Assert.That(slurry.GetCell(puddleIdx, g, 0).HasFluid, Is.False);
                Assert.That(slurry.GetCell(puddleIdx, g, ViscousConcreteSlurrySystem.GridDim - 1).HasFluid, Is.False);
                Assert.That(slurry.GetCell(puddleIdx, 0, g).HasFluid, Is.False);
                Assert.That(slurry.GetCell(puddleIdx, ViscousConcreteSlurrySystem.GridDim - 1, g).HasFluid, Is.False);
            }

            // 2) Tum islak sutunlarda IsSettled == 1
            ReadOnlySpan<SlurryColumnCell> cells = slurry.GetPuddleCellsSpan(puddleIdx);
            for (int i = 0; i < cells.Length; i++)
            {
                Assert.That(cells[i].IsSettled, Is.EqualTo((byte)1));
            }

            // 3) Kati dikdortgen kutu DEGIL -> Merkezden kenara dogru azalan kubbeli/konik Bingham Slump Puddle yukseklik profili!
            Assert.That(slurry.TrySampleFluidAtWorldXZ(pourPos.X, pourPos.Z, out _, out int centerGx, out int centerGz, out SlurryColumnCell centerCell), Is.True);
            float centerDepth = centerCell.FluidDepthM;
            float oneCellOutDepth = slurry.GetCell(puddleIdx, centerGx + 1, centerGz).FluidDepthM;
            float twoCellsOutDepth = slurry.GetCell(puddleIdx, centerGx + 2, centerGz).FluidDepthM;

            Assert.That(centerDepth, Is.GreaterThan(oneCellOutDepth + 0.005f),
                "Slump puddle peak must be higher than intermediate ring (NOT a flat-topped rectangular box!).");
            Assert.That(oneCellOutDepth, Is.GreaterThan(twoCellsOutDepth + 0.005f),
                "Slump puddle must taper smoothly toward its outer rim.");
            Assert.That(header.MaxSurfaceElevationM - header.MinSurfaceElevationM, Is.GreaterThan(0.02f),
                "Unconfined puddle must exhibit genuine conical/rounded Bingham surface relief.");

            // Izotropik yuvarlak ayak izi kontrolu: kosegen (diagonal) yayilim da aktif olmali
            Assert.That(slurry.GetCell(puddleIdx, centerGx + 1, centerGz + 1).HasFluid, Is.True);
            Assert.That(slurry.GetCell(puddleIdx, centerGx - 1, centerGz - 1).HasFluid, Is.True);

            // 4) Reoloji farki: Kati Grobeton (slope 0.24) akiskan HydraulicResonanceC40'tan (slope 0.095) daha dik ve dar tepe olusturur
            var compareSlurry = new ViscousConcreteSlurrySystem();
            int grobetonPuddle = compareSlurry.InjectPour(new Vector3(0f, 0f, 0f), ConcreteMixKind.Grobeton, 48.0f, false, 0f, 0f, null);
            int c40Puddle = compareSlurry.InjectPour(new Vector3(20f, 0f, 20f), ConcreteMixKind.HydraulicResonanceC40, 48.0f, false, 0f, 0f, null);
            for (int tick = 0; tick < 180; tick++)
            {
                compareSlurry.StepSimulation(0.05f, 20f, false, out _);
            }

            ref readonly SlurryPuddleHeader grobHeader = ref compareSlurry.GetPuddleHeader(grobetonPuddle);
            ref readonly SlurryPuddleHeader c40Header = ref compareSlurry.GetPuddleHeader(c40Puddle);
            Assert.That(grobHeader.IsFlowSettled, Is.EqualTo((byte)1));
            Assert.That(c40Header.IsFlowSettled, Is.EqualTo((byte)1));
            Assert.That(grobHeader.MaxFluidDepthM, Is.GreaterThan(c40Header.MaxFluidDepthM + 0.015f));
            Assert.That(grobHeader.WetCellCount, Is.LessThan(c40Header.WetCellCount));
        }

        // =========================================================================
        // 5) Hidrostatik Kalip Patlamasi (Blowout): Desteksiz h > 1.20 m -> Patlama & Yayilma
        // =========================================================================
        [Test]
        public void R3_06_HydrostaticBlowout_UnbracedPourAbove120cmTriggersBlowoutAndSpillsConfinedConcreteToSlumpPuddle()
        {
            _capturedLogs.Clear();
            Assert.That(ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(1.20f, hasShoringOrBracing: false), Is.False,
                "Exact 1.20 m boundary must NOT blow out.");
            Assert.That(ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(1.85f, hasShoringOrBracing: true), Is.False,
                "Braced formwork must resist > 1.20 m hydrostatic pressure.");
            Assert.That(ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(1.85f, hasShoringOrBracing: false, isCreativeMode: true), Is.False,
                "[F4] Creative mode must bypass hydrostatic blowout.");
            Assert.That(_capturedLogs.Count, Is.EqualTo(0));

            Assert.That(ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(1.35f, hasShoringOrBracing: false), Is.True);
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-BLOWOUT]").And.Contains("event=HydrostaticBlowout"));

            // Kalip icinde 2x2 sutunluk (0.40 m x 0.40 m = 0.16 m^2) dar kolona 224.0 L (0.224 m^3 -> h = 1.40 m > 1.20 m) dokum
            var slurry = new ViscousConcreteSlurrySystem();
            Vector3 columnPos = new Vector3(10.0f, 3.0f, 10.0f);
            int puddleIdx = slurry.InjectPour(
                columnPos,
                ConcreteMixKind.StructuralC25,
                volumeLiters: 224.0f,
                isConfinedInFormwork: true,
                formHalfX: 0.15f,
                formHalfZ: 0.15f,
                terrainHeightSampler: (_, _) => 3.0f);

            ref readonly SlurryPuddleHeader preBlowout = ref slurry.GetPuddleHeader(puddleIdx);
            ushort confinedCellCountBefore = preBlowout.ConfinedCellCount;
            float confinedDepthBefore = preBlowout.MaxFluidDepthM;
            Assert.That(confinedCellCountBefore, Is.EqualTo(4));
            Assert.That(confinedDepthBefore, Is.GreaterThan(ConcreteMixConstants.HydrostaticBlowoutHeightM),
                "Confined column wet lift must exceed 1.20 m blowout threshold.");

            _capturedLogs.Clear();
            bool shouldBlowOut = ConcreteMixChemistryEvaluator.EvaluateHydrostaticBlowout(
                confinedDepthBefore,
                hasShoringOrBracing: false);
            Assert.That(shouldBlowOut, Is.True);

            bool released = slurry.TriggerFormworkReleaseOrBlowout(puddleIdx, isBlowout: true);
            Assert.That(released, Is.True);

            // [R3-BLOWOUT] ve [R3-SLURRY] tanilama kayitlarinin TestSink uzerinden dogrulanmasi
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-BLOWOUT]").And.Contains("event=HydrostaticBlowout"));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-BLOWOUT]").And.Contains("event=FormworkBlowout"));
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-SLURRY]").And.Contains("event=Blowout"));

            ref readonly SlurryPuddleHeader rightAfterBlowout = ref slurry.GetPuddleHeader(puddleIdx);
            Assert.That(rightAfterBlowout.IsConfinedFormwork, Is.EqualTo((byte)0));
            Assert.That(rightAfterBlowout.ConfinedCellCount, Is.EqualTo(0));
            Assert.That(rightAfterBlowout.WasBlownOut, Is.EqualTo((byte)1));
            Assert.That(rightAfterBlowout.IsFlowSettled, Is.EqualTo((byte)0));

            // Simulasyon ilerlediginde patlayan kolondaki taze beton etrafa yayilarak alcalir ve Slump Puddle olarak yerlesir
            for (int tick = 0; tick < 220; tick++)
            {
                slurry.StepSimulation(0.05f, ambientTempC: 20.0f, nearBrazier: false, out _);
                if (slurry.GetPuddleHeader(puddleIdx).IsFlowSettled != 0)
                {
                    break;
                }
            }

            ref readonly SlurryPuddleHeader postSlump = ref slurry.GetPuddleHeader(puddleIdx);
            Assert.That(postSlump.IsFlowSettled, Is.EqualTo((byte)1));
            Assert.That(postSlump.WetCellCount, Is.GreaterThan(confinedCellCountBefore * 6),
                "Blown-out wet concrete must spread out far beyond the broken 2x2 column formwork.");
            Assert.That(postSlump.MaxFluidDepthM, Is.LessThan(confinedDepthBefore * 0.35f),
                "Blown-out column height must collapse into a low Bingham slump puddle.");
        }

        // =========================================================================
        // 6) 3 Sikistirma Aleti (IronTampingRod, WoodenFormworkMallet, ResonanceCompactionStaff)
        // =========================================================================
        [Test]
        public void R3_07_AllThreeCompactionTools_ReduceAirVoid01CleanlyAndBoostStrength()
        {
            CompactionToolKind[] tools =
            {
                CompactionToolKind.IronTampingRod,
                CompactionToolKind.WoodenFormworkMallet,
                CompactionToolKind.ResonanceCompactionStaff
            };

            float initialVoid = ConcreteMixConstants.DefaultInitialAirVoid01; // 0.14f
            float initialStrengthMult = ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(initialVoid);
            Assert.That(initialStrengthMult, Is.LessThan(0.75f));

            foreach (CompactionToolKind tool in tools)
            {
                float afterOne = ConcreteMixChemistryEvaluator.ApplyCompactionStep(initialVoid, tool);
                Assert.That(afterOne, Is.LessThan(initialVoid), $"{tool} must reduce AirVoid01 on first strike.");
                Assert.That(ConcreteMixChemistryEvaluator.GetCompactionThixotropicYieldFactor(tool), Is.LessThan(1.0f));

                float current = initialVoid;
                for (int i = 0; i < 10; i++)
                {
                    current = ConcreteMixChemistryEvaluator.ApplyCompactionStep(current, tool);
                }

                float compactedStrength = ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(current);
                Assert.That(compactedStrength, Is.GreaterThan(0.95f), $"{tool} repeated compaction must restore >95% strength.");

                // ViscousConcreteSlurrySystem uzerinde canli sikistirma darbesi
                var slurry = new ViscousConcreteSlurrySystem();
                Vector3 pos = new Vector3(6.0f, 1.0f, 6.0f);
                int puddleIdx = slurry.InjectPour(pos, ConcreteMixKind.StructuralC25, 32.0f, isConfinedInFormwork: true, 0.30f, 0.30f, null);
                float beforePuddleVoid = slurry.GetPuddleHeader(puddleIdx).AverageAirVoid01;
                Assert.That(beforePuddleVoid, Is.EqualTo(initialVoid).Within(1e-4f));

                _capturedLogs.Clear();
                bool applied = slurry.ApplyCompactionImpulse(pos, tool, out float newAvgVoid);
                Assert.That(applied, Is.True, $"ApplyCompactionImpulse must succeed for {tool}.");
                Assert.That(newAvgVoid, Is.LessThan(beforePuddleVoid));
                Assert.That(slurry.GetPuddleHeader(puddleIdx).AverageAirVoid01, Is.EqualTo(newAvgVoid).Within(1e-5f));
                Assert.That(_capturedLogs, Has.Some.Contains("[R3-SLURRY]").And.Contains("event=Compaction").And.Contains(tool.ToString()));
            }

            // ResonanceCompactionStaff <= %1.5 hava bosluguna ulasarak tam 1.00x mukavemet saglar
            float resVoid = ConcreteMixConstants.DefaultInitialAirVoid01;
            resVoid = ConcreteMixChemistryEvaluator.ApplyCompactionStep(resVoid, CompactionToolKind.ResonanceCompactionStaff);
            resVoid = ConcreteMixChemistryEvaluator.ApplyCompactionStep(resVoid, CompactionToolKind.ResonanceCompactionStaff);
            Assert.That(resVoid, Is.LessThanOrEqualTo(0.015f));
            Assert.That(ConcreteMixChemistryEvaluator.ComputeAirVoidStrengthMultiplier(resVoid), Is.EqualTo(1.0f).Within(1e-5f));

            // Erken yukleme sehimi (Early-Load Creep, Cure01 < 0.85) kontrolu
            _capturedLogs.Clear();
            Assert.That(ConcreteMixChemistryEvaluator.EvaluateEarlyLoadCreep(0.60f, hasAppliedUpperLoad: true), Is.True);
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-CHEM]").And.Contains("event=EarlyLoadCreep"));
            Assert.That(ConcreteMixChemistryEvaluator.EvaluateEarlyLoadCreep(0.85f, hasAppliedUpperLoad: true), Is.False);
            Assert.That(ConcreteMixChemistryEvaluator.ComputeEarlyLoadCreepSeverity01(0.85f), Is.EqualTo(0f));
        }

        // =========================================================================
        // 7) Pot-Life (12-18 dk): ContinuousPaddleMixer Duraklatmasi ve Suresi Dolunca Katilasma ([R3-POTLIFE])
        // =========================================================================
        [Test]
        public void R3_08_PotLife_PausesWhileContinuousPaddleMixerRuns_AndExpiresCleanlyOtherwiseWithR3PotLifeLog()
        {
            _capturedLogs.Clear();
            ConcretePotLifeState state = ConcreteMixChemistryEvaluator.StartPotLife(ConcreteMixKind.StructuralC25, emitLog: true);

            Assert.That(state.IsActive, Is.EqualTo((byte)1));
            Assert.That(state.IsExpiredSolidified, Is.EqualTo((byte)0));
            Assert.That(state.TotalPotLifeSeconds, Is.InRange(720f, 1080f));
            Assert.That(state.TotalPotLifeSeconds, Is.EqualTo(900f).Within(1e-4f));
            Assert.That(state.RemainingSeconds, Is.EqualTo(900f).Within(1e-4f));
            Assert.That(state.CanPour, Is.True);
            Assert.That(_capturedLogs, Has.Some.Contains("[R3-POTLIFE]").And.Contains("event=PotLifeStarted"));

            // ContinuousPaddleMixer calisirken (isContinuousMixerRunning = true) pot-life HIC azalmaz!
            _capturedLogs.Clear();
            for (int i = 0; i < 10; i++)
            {
                bool expiredWhileMixing = ConcreteMixChemistryEvaluator.StepPotLife(
                    ref state,
                    dt: 120f,
                    isContinuousMixerRunning: true,
                    isCreativeMode: false);
                Assert.That(expiredWhileMixing, Is.False);
            }
            Assert.That(state.RemainingSeconds, Is.EqualTo(900f).Within(1e-4f),
                "Pot-Life decay must pause completely while ContinuousPaddleMixer runs.");
            Assert.That(state.CanPour, Is.True);
            Assert.That(_capturedLogs.Count, Is.EqualTo(0));

            // [F4] Creative modda da pot-life duraklar
            Assert.That(ConcreteMixChemistryEvaluator.StepPotLife(
                ref state, dt: 500f, isContinuousMixerRunning: false, isCreativeMode: true), Is.False);
            Assert.That(state.RemainingSeconds, Is.EqualTo(900f).Within(1e-4f));

            // Karistirici durdugunda geri sayim ilerler ve 900 sn sonunda kap icinde katilasir ([R3-POTLIFE])
            Assert.That(ConcreteMixChemistryEvaluator.StepPotLife(
                ref state, dt: 500f, isContinuousMixerRunning: false, isCreativeMode: false), Is.False);
            Assert.That(state.RemainingSeconds, Is.EqualTo(400f).Within(1e-4f));
            Assert.That(state.NormalizedRemaining01, Is.EqualTo(400f / 900f).Within(1e-4f));
            Assert.That(state.CanPour, Is.True);

            bool expiredNow = ConcreteMixChemistryEvaluator.StepPotLife(
                ref state,
                dt: 405f,
                isContinuousMixerRunning: false,
                isCreativeMode: false,
                emitLogOnExpire: true);

            Assert.That(expiredNow, Is.True);
            Assert.That(state.RemainingSeconds, Is.EqualTo(0f));
            Assert.That(state.IsExpiredSolidified, Is.EqualTo((byte)1));
            Assert.That(state.CanPour, Is.False);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R3-POTLIFE]").And.Contain("event=PotLifeExpired").And.Contain("solidifiedInContainer=true"));

            // Katilastiktan sonraki adimlar tekrar log basmaz (0 spam)
            _capturedLogs.Clear();
            Assert.That(ConcreteMixChemistryEvaluator.StepPotLife(
                ref state, dt: 30f, isContinuousMixerRunning: false, isCreativeMode: false), Is.False);
            Assert.That(_capturedLogs.Count, Is.EqualTo(0));

            // Stateless float overload dogrulamasi
            float rem = 720f;
            rem = ConcreteMixChemistryEvaluator.StepPotLifeSeconds(
                ConcreteMixKind.HydraulicResonanceC40, rem, dt: 300f, isContinuousMixerRunning: true, out bool statExp1);
            Assert.That(statExp1, Is.False);
            Assert.That(rem, Is.EqualTo(720f).Within(1e-4f));

            rem = ConcreteMixChemistryEvaluator.StepPotLifeSeconds(
                ConcreteMixKind.HydraulicResonanceC40, rem, dt: 725f, isContinuousMixerRunning: false, out bool statExp2);
            Assert.That(statExp2, Is.True);
            Assert.That(rem, Is.EqualTo(0f));
        }

        // =========================================================================
        // 8) Steady-State 0 B GC Alloc Garantisi (StepSimulation Aktif Akis + Kur + Yerlesmis)
        // =========================================================================
        [Test]
        public void R3_09_StepSimulation_AllocatesZeroBytesSteadyState_DuringActiveFlowCuringAndSettledIdle()
        {
            var slurry = new ViscousConcreteSlurrySystem();

            // 1) Aktif Bingham akisi + kur ilerlemesi sirasinda 0 B GC
            int unconfinedIdx = slurry.InjectPour(
                new Vector3(0f, 0f, 0f),
                ConcreteMixKind.StructuralC25,
                volumeLiters: 160.0f,
                isConfinedInFormwork: false,
                formHalfX: 0f,
                formHalfZ: 0f,
                terrainHeightSampler: null);

            long activeFlowAlloc = MeasureActiveFlowStepSimulationAllocBytes(slurry);
            Assert.That(slurry.GetPuddleHeader(unconfinedIdx).IsFlowSettled, Is.EqualTo((byte)0),
                "Puddle must still be actively flowing so Bingham flow solver ran on every measured tick.");
            Assert.That(activeFlowAlloc, Is.EqualTo(0L),
                "ViscousConcreteSlurrySystem.StepSimulation steady-state active Bingham flow + curing must allocate 0 bytes.");

            // 2) Akis yerlestikten (SettleComplete) sonra kur devam ederken ve tam kur sonrasi 0 B GC
            for (int i = 0; i < 200; i++)
            {
                slurry.StepSimulation(0.05f, 20f, false, out _);
                if (slurry.GetPuddleHeader(unconfinedIdx).IsFlowSettled != 0)
                {
                    break;
                }
            }
            Assert.That(slurry.GetPuddleHeader(unconfinedIdx).IsFlowSettled, Is.EqualTo((byte)1));

            long settledCuringAndSamplingAlloc = MeasureSettledCuringAndSamplingAllocBytes(slurry);
            Assert.That(settledCuringAndSamplingAlloc, Is.EqualTo(0L),
                "ViscousConcreteSlurrySystem settled curing, idle stepping, and world sampling must allocate 0 bytes.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureActiveFlowStepSimulationAllocBytes(ViscousConcreteSlurrySystem slurry)
        {
            // JIT isinma adimi
            slurry.StepSimulation(0.002f, ambientTempC: 20.0f, nearBrazier: false, out _);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 25; i++)
            {
                slurry.StepSimulation(0.002f, ambientTempC: 20.0f, nearBrazier: (i & 1) == 1, out _);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSettledCuringAndSamplingAllocBytes(ViscousConcreteSlurrySystem slurry)
        {
            ConcretePotLifeState potState = ConcreteMixChemistryEvaluator.StartPotLife(ConcreteMixKind.Grobeton, emitLog: false);

            // JIT isinma
            slurry.StepSimulation(0.25f, ambientTempC: 20.0f, nearBrazier: false, out _);
            _ = slurry.TrySampleFluidAtWorldXZ(0.05f, 0.05f, out _, out _, out _, out _);
            _ = slurry.FindNearestActivePuddle(Vector3.Zero, 2.0f);
            _ = ConcreteMixChemistryEvaluator.StepPotLife(ref potState, 0.25f, isContinuousMixerRunning: false, emitLogOnExpire: false);
            _ = ConcreteMixChemistryEvaluator.ApplyCompactionStep(0.12f, CompactionToolKind.IronTampingRod);
            _ = GC.GetAllocatedBytesForCurrentThread();

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                slurry.StepSimulation(0.25f, ambientTempC: 20.0f, nearBrazier: false, out _);
                _ = slurry.TrySampleFluidAtWorldXZ(0.05f, 0.05f, out _, out _, out _, out _);
                _ = slurry.FindNearestActivePuddle(Vector3.Zero, 2.0f);
                _ = ConcreteMixChemistryEvaluator.StepPotLife(ref potState, 0.25f, isContinuousMixerRunning: (i & 1) == 0, emitLogOnExpire: false);
                _ = ConcreteMixChemistryEvaluator.ApplyCompactionStep(0.12f, CompactionToolKind.ResonanceCompactionStaff);
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        private static bool HasAnyFrostDamagedCell(ViscousConcreteSlurrySystem slurry, int puddleIdx)
        {
            ReadOnlySpan<SlurryColumnCell> cells = slurry.GetPuddleCellsSpan(puddleIdx);
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i].HasFluid && cells[i].HasFrostDamage != 0)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
