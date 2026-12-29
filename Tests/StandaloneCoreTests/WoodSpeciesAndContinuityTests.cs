#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Core.Constants;
using Stratocraft.Physics.RigidTimber;
using Stratocraft.Voxel.Data;
using Stratocraft.WorldGen;
using Stratocraft.WorldGen.Generators;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz U1 (DOK1 IP-1, DOK2 KN-01..05, DOK3 §1, DOK4 §2 &amp; §8.4):
    /// T-U01 .. T-U06 kanonik 13+1 agac turu, 5 yas kademesi, 1:1 cap/tur surekliligi,
    /// kalin-ince-kalin istif ezilme/tasima, EN 350 curume ve 256x16 Material LUT birim testleri.
    /// </summary>
    [TestFixture]
    public sealed class WoodSpeciesAndContinuityTests
    {
        private static string ResolveRepoRootRelativeSafe()
        {
            string? probe = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(probe); depth++)
            {
                if (File.Exists(Path.Combine(probe, "Assets", "_Stratocraft", "Core", "Constants", "MaterialIdCatalog.cs")))
                {
                    return probe;
                }
                probe = Directory.GetParent(probe)?.FullName;
            }

            probe = AppContext.BaseDirectory;
            for (int depth = 0; depth < 10 && !string.IsNullOrEmpty(probe); depth++)
            {
                if (File.Exists(Path.Combine(probe, "Assets", "_Stratocraft", "Core", "Constants", "MaterialIdCatalog.cs")))
                {
                    return probe;
                }
                probe = Directory.GetParent(probe)?.FullName;
            }

            return Directory.GetCurrentDirectory();
        }

        [Test]
        public void T_U01_All14WoodSpecies_MaterialIds_BackCompat_And_EN338PhysicsTable()
        {
            Assert.That(WoodSpeciesPhysicsLut.CanonicalSpeciesCount, Is.EqualTo(14));

            // 1) Geriye uyumlu 3 mevcut ahsap ID'si + 11 dogrulanmis yeni bos ID tahsisi (160=BatteryCore korunur!)
            Assert.That(MaterialIdCatalog.OakWood, Is.EqualTo((byte)70));
            Assert.That(MaterialIdCatalog.Ironwood, Is.EqualTo((byte)71));
            Assert.That(MaterialIdCatalog.SpiritWood, Is.EqualTo((byte)72));
            Assert.That(MaterialIdCatalog.WillowWood, Is.EqualTo(MaterialIdCatalog.SpiritWood));

            Assert.That(MaterialIdCatalog.BirchWood, Is.EqualTo((byte)153));
            Assert.That(MaterialIdCatalog.PoplarWood, Is.EqualTo((byte)154));
            Assert.That(MaterialIdCatalog.SpruceWood, Is.EqualTo((byte)155));
            Assert.That(MaterialIdCatalog.PineWood, Is.EqualTo((byte)156));
            Assert.That(MaterialIdCatalog.CedarWood, Is.EqualTo((byte)157));
            Assert.That(MaterialIdCatalog.LarchWood, Is.EqualTo((byte)158));
            Assert.That(MaterialIdCatalog.AshWood, Is.EqualTo((byte)159));
            Assert.That(MaterialIdCatalog.BatteryCore, Is.EqualTo((byte)160), "BatteryCore (160) dokunulmadan korunmalidir!");
            Assert.That(MaterialIdCatalog.BeechWood, Is.EqualTo((byte)161));
            Assert.That(MaterialIdCatalog.ChestnutWood, Is.EqualTo((byte)162));
            Assert.That(MaterialIdCatalog.WalnutWood, Is.EqualTo((byte)163));
            Assert.That(MaterialIdCatalog.PalmWood, Is.EqualTo((byte)164));

            var seenMatIds = new HashSet<byte>();
            for (int i = 0; i < 14; i++)
            {
                var sp = (TimberWoodSpecies)i;
                byte matId = WoodSpeciesPhysicsLut.ToMaterialId(sp);
                Assert.That(seenMatIds.Add(matId), Is.True, $"Tur {sp} benzersiz bir MaterialID'ye eslenmeli!");
                Assert.That(WoodSpeciesPhysicsLut.TryFromMaterialId(matId, out TimberWoodSpecies roundTrip), Is.True);
                Assert.That(roundTrip, Is.EqualTo(sp), $"1:1 cift yonlu MaterialID <-> TimberWoodSpecies eslemesi kayipsiz olmali ({sp}).");

                Assert.That(MaterialIdCatalog.IsNaturalTreeWoodMaterial(matId), Is.True);
                Assert.That(MaterialIdCatalog.IsCraftedItemBlockMaterial(matId), Is.False,
                    $"Dogal agac govdesi odunu ({sp}, ID={matId}) IS_ITEM_BLOCK olmamalidir.");
                Assert.That(MaterialIdCatalog.GetRequiredCrystalTierForTerrain(matId), Is.EqualTo((byte)2));
                Assert.That(MaterialIdCatalog.GetDisplayName(matId), Is.Not.Empty.And.Not.EqualTo("Bilinmeyen Malzeme"));
                Assert.That(WoodSpeciesPhysicsLut.GetTurkishName(sp), Is.Not.Empty);

                // Yeni 11 ahsap renginin tamami sicak dogal ahsap tonunda (R > B, G > 40) olmalidir
                if (matId >= 153)
                {
                    MaterialIdCatalog.GetBaseColorRgb(matId, out byte r, out byte g, out byte b);
                    Assert.That(r, Is.GreaterThan(b), $"Wood ID {matId} ({sp}) sicak ahsap tonunda (R > B) olmali.");
                    Assert.That(g, Is.GreaterThan((byte)40));
                }

                // EN 338 / USDA fiziksel sabitler ve yas > kuru yogunluk kurali (U1-7)
                WoodSpeciesSpec spec = WoodSpeciesPhysicsLut.Get(sp);
                Assert.That(spec.DryDensityKgPerM3, Is.InRange(350f, 1000f));
                Assert.That(spec.GreenDensityKgPerM3, Is.GreaterThan(spec.DryDensityKgPerM3 * 1.25f),
                    $"U1-7: Yas {sp} yogunlugu kurudan en az %25-30 daha agir olmali.");
                Assert.That(spec.ElasticModulusPa, Is.InRange(6.0e9f, 17.0e9f));
                Assert.That(spec.BendingStrengthPa, Is.InRange(15.0e6f, 66.0e6f));
                Assert.That(spec.CompressionStrengthPa, Is.InRange(14.0e6f, 55.0e6f));
                Assert.That(spec.ShearStrengthPa, Is.InRange(2.5e6f, 8.0e6f));
                Assert.That(spec.DecayClassEn350, Is.InRange((byte)1, (byte)5));
                Assert.That(spec.BurnRate, Is.InRange(0.25f, 2.0f));
            }

            // U1-10: Sogut/Kavak/Cam, Mese ve Demir Agacindan cok daha hizli yanar
            Assert.That(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Willow).BurnRate,
                Is.GreaterThan(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Oak).BurnRate));
            Assert.That(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Pine).BurnRate,
                Is.GreaterThan(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Oak).BurnRate));
            Assert.That(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Oak).BurnRate,
                Is.GreaterThan(WoodSpeciesPhysicsLut.Get(TimberWoodSpecies.Ironwood).BurnRate));

            // Kural 2 & DOK3 §1: Nem mukavemet carpani tam lerp(0.82, 1.0, 1 - Moisture01) olmali
            Assert.That(WoodSpeciesPhysicsLut.EvaluateMoistureStrengthMultiplier(0.0f), Is.EqualTo(1.00f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateMoistureStrengthMultiplier(1.0f), Is.EqualTo(0.82f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateMoistureStrengthMultiplier(0.5f), Is.EqualTo(0.91f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.EvaluateMoistureStrengthMultiplier(0.25f), Is.EqualTo(0.955f).Within(1e-5f));
        }

        [Test]
        public void T_U02_FiveAgeTiers_SpeciesSpecificDiameterAndLengthBounds_AndTaperRule()
        {
            int[] tierCounts = new int[5];
            const int sampleGrid = 40;
            int totalSamples = 0;

            for (int x = -sampleGrid; x < sampleGrid; x++)
            {
                for (int z = -sampleGrid; z < sampleGrid; z++)
                {
                    TreeTrunkProfile prof = TimberLogHarvestCatalog.ResolveTreeTrunkProfile(
                        x * 17, z * 19, biomeId: (Math.Abs(x + z) % 14), worldSeed: 1453u);
                    tierCounts[(int)prof.AgeTier]++;
                    totalSamples++;

                    Assert.That(prof.BaseDiameterM, Is.InRange(0.12f - 1e-4f, 0.85f + 1e-4f));
                    Assert.That(prof.TrunkLengthM, Is.InRange(4.00f - 1e-4f, 22.00f + 1e-4f));

                    float expectedTop = MathF.Max(0.10f, 0.82f * prof.BaseDiameterM);
                    Assert.That(prof.TopDiameterM, Is.EqualTo(expectedTop).Within(1e-5f),
                        "Dip-tepe konik incelme D_top = max(0.10, 0.82 * D_dip) olmali!");
                }
            }

            // 5 yas kademesi dagilimi (%10 Fidan, %20 Genc, %35 Olgun, %25 Yasli, %10 Kadim)
            Assert.That(tierCounts[(int)TreeAgeTier.Fidan] / (float)totalSamples, Is.InRange(0.06f, 0.14f));
            Assert.That(tierCounts[(int)TreeAgeTier.Genc] / (float)totalSamples, Is.InRange(0.15f, 0.25f));
            Assert.That(tierCounts[(int)TreeAgeTier.Olgun] / (float)totalSamples, Is.InRange(0.29f, 0.41f));
            Assert.That(tierCounts[(int)TreeAgeTier.Yasli] / (float)totalSamples, Is.InRange(0.19f, 0.31f));
            Assert.That(tierCounts[(int)TreeAgeTier.Kadim] / (float)totalSamples, Is.InRange(0.06f, 0.14f));

            // Her 14 agac turu kendi biyolojik D_min..D_max ve L_min..L_max sinirlarini ASLA asmamali
            for (int spIdx = 0; spIdx < 14; spIdx++)
            {
                var sp = (TimberWoodSpecies)spIdx;
                WoodSpeciesGrowthBounds bounds = TimberLogHarvestCatalog.GetSpeciesGrowthBounds(sp);
                float minObservedD = float.MaxValue;
                float maxObservedD = float.MinValue;
                var distinctDiametersInOlgun = new HashSet<int>();

                for (int k = 0; k < 400; k++)
                {
                    TreeTrunkProfile p = TimberLogHarvestCatalog.ResolveTreeTrunkProfile(
                        k * 31 + spIdx, k * 47 - spIdx * 13, biomeId: 0, worldSeed: 1453u, explicitSpeciesOverride: sp);

                    Assert.That(p.Species, Is.EqualTo(sp));
                    Assert.That(p.WoodMaterialId, Is.EqualTo(WoodSpeciesPhysicsLut.ToMaterialId(sp)));
                    Assert.That(p.BaseDiameterM, Is.InRange(bounds.MinDiameterM - 1e-4f, bounds.MaxDiameterM + 1e-4f),
                        $"{sp} capi [{bounds.MinDiameterM}..{bounds.MaxDiameterM}] m disina cikamaz!");
                    Assert.That(p.TrunkLengthM, Is.InRange(bounds.MinLengthM - 1e-4f, bounds.MaxLengthM + 1e-4f),
                        $"{sp} boyu [{bounds.MinLengthM}..{bounds.MaxLengthM}] m disina cikamaz!");

                    if (p.BaseDiameterM < minObservedD) minObservedD = p.BaseDiameterM;
                    if (p.BaseDiameterM > maxObservedD) maxObservedD = p.BaseDiameterM;
                    if (p.AgeTier == TreeAgeTier.Olgun)
                    {
                        distinctDiametersInOlgun.Add((int)MathF.Round(p.BaseDiameterM * 1000f));
                    }
                }

                // U1-9: Ayni tur ve ayni yas kademesinde agaclar kopya gibi tek capta olmamali
                Assert.That(distinctDiametersInOlgun.Count, Is.GreaterThan(10),
                    $"U1-9: {sp} Olgun yas kademesinde tohum varyasyonu olmali.");
                Assert.That(maxObservedD, Is.GreaterThan(minObservedD + 0.05f));
            }

            // Ozel kanonik invariantlar (DOK1 §1.1): Hus kadim olsa bile <= 28 cm; Kadim Mese >= 65..76 cm; Kadim Demir Agaci <= 85 cm
            Assert.That(TimberLogHarvestCatalog.GetSpeciesGrowthBounds(TimberWoodSpecies.Birch).MaxDiameterM, Is.EqualTo(0.28f).Within(1e-5f));
            Assert.That(TimberLogHarvestCatalog.GetSpeciesGrowthBounds(TimberWoodSpecies.Oak).MaxDiameterM, Is.EqualTo(0.76f).Within(1e-5f));
            Assert.That(TimberLogHarvestCatalog.GetSpeciesGrowthBounds(TimberWoodSpecies.Ironwood).MaxDiameterM, Is.EqualTo(0.85f).Within(1e-5f));
        }

        [Test]
        public void T_U03_OneToOneDiameterAndSpeciesContinuity_StandingToFelledToSplitAndFirewoodTrim()
        {
            TimberLogHarvestCatalog.ClearTransitionRecords();
            var capturedLogs = new List<string>(8);
            TimberLogHarvestCatalog.TransitionLogSink = msg => capturedLogs.Add(msg);

            try
            {
                // 1) Ince 16 cm Hus Fidan: 0.36..0.62 sikistirmasi OLMADAN tam 0.16 m tasinmali!
                var thinBirchStanding = new TreeTrunkProfile(
                    species: TimberWoodSpecies.Birch,
                    ageTier: TreeAgeTier.Fidan,
                    ageNormalized01: 0.14f,
                    trunkLengthM: 4.40f,
                    baseDiameterM: 0.16f,
                    topDiameterM: TimberLogHarvestCatalog.ComputeTopDiameterM(0.16f),
                    woodMaterialId: MaterialIdCatalog.BirchWood,
                    massKg: WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(TimberWoodSpecies.Birch, 4.40f, 0.16f, 0.1312f, 1.0f),
                    canShoulderCarry: true);

                RigidStructurePiece felledBirch = TimberLogHarvestCatalog.CreateFelledLogFromStandingTree(
                    pieceId: 9101u,
                    in thinBirchStanding,
                    felledCenterPos: new Vector3(12f, 96.5f, 8f),
                    felledRotation: Quaternion.Identity,
                    out float birchDipD,
                    out float birchTopD);

                Assert.That(felledBirch.Species, Is.EqualTo(TimberWoodSpecies.Birch));
                Assert.That(felledBirch.DiameterM, Is.EqualTo(0.16f).Within(1e-5f), "16 cm Hus asla 36 cm'ye sisirilmemeli!");
                Assert.That(birchDipD, Is.EqualTo(0.16f).Within(1e-5f));
                Assert.That(birchTopD, Is.EqualTo(0.1312f).Within(1e-4f));
                Assert.That(TimberLogHarvestCatalog.CanCarryOnShoulder(felledBirch.Species, felledBirch.LengthM, felledBirch.MassKg, out float speedMult), Is.True);
                Assert.That(speedMult, Is.EqualTo(0.68f).Within(1e-4f));

                // 2) Kalin 68 cm Kadim Mese: 0.62 m tavanina kisilmadan tam 0.68 m devrilmeli ve ortadan bolununce alt > ust olmali!
                float oakDip = 0.68f;
                float oakTop = TimberLogHarvestCatalog.ComputeTopDiameterM(oakDip); // 0.5576 m
                var ancientOakStanding = new TreeTrunkProfile(
                    species: TimberWoodSpecies.Oak,
                    ageTier: TreeAgeTier.Kadim,
                    ageNormalized01: 0.94f,
                    trunkLengthM: 8.00f,
                    baseDiameterM: oakDip,
                    topDiameterM: oakTop,
                    woodMaterialId: MaterialIdCatalog.OakWood,
                    massKg: WoodSpeciesPhysicsLut.ComputeTaperedFrustumMassKg(TimberWoodSpecies.Oak, 8.00f, oakDip, oakTop, 1.0f),
                    canShoulderCarry: false);

                RigidStructurePiece felledOak = TimberLogHarvestCatalog.CreateFelledLogFromStandingTree(
                    pieceId: 9200u,
                    in ancientOakStanding,
                    felledCenterPos: new Vector3(20f, 97f, 20f),
                    felledRotation: Quaternion.Identity,
                    out _,
                    out _);

                Assert.That(felledOak.DiameterM, Is.EqualTo(0.68f).Within(1e-5f), "68 cm Kadim Mese 62 cm'ye indirilmemeli!");
                Assert.That(TimberLogHarvestCatalog.CanCarryOnShoulder(felledOak.Species, felledOak.LengthM, felledOak.MassKg, out _), Is.False,
                    "Agir yas Mese (~2400 kg) tek basina omuzda tasinamaz!");

                // Ortadan ikiye bol (cutOffsetFromCenterM = 0 -> 4.0m alt + 4.0m ust)
                bool splitMid = TimberLogHarvestCatalog.TrySplitTaperedLogAtOffset(
                    in felledOak,
                    parentBaseDiameterM: oakDip,
                    parentTopDiameterM: oakTop,
                    cutOffsetFromCenterM: 0.0f,
                    childAId: 9201u,
                    childBId: 9202u,
                    currentTick: 50,
                    out RigidStructurePiece lowerHalf,
                    out RigidStructurePiece upperHalf,
                    out bool hasTwoPieces,
                    out float lowBaseD,
                    out float lowTopD,
                    out float upBaseD,
                    out float upTopD,
                    out int midFirewood);

                Assert.That(splitMid, Is.True);
                Assert.That(hasTwoPieces, Is.True);
                Assert.That(midFirewood, Is.EqualTo(0));
                Assert.That(lowerHalf.Species, Is.EqualTo(TimberWoodSpecies.Oak));
                Assert.That(upperHalf.Species, Is.EqualTo(TimberWoodSpecies.Oak));
                Assert.That(lowerHalf.LengthM, Is.EqualTo(4.00f).Within(1e-4f));
                Assert.That(upperHalf.LengthM, Is.EqualTo(4.00f).Within(1e-4f));
                Assert.That(lowTopD, Is.EqualTo(upBaseD).Within(1e-5f), "Kesim yuzeyindeki cap iki yarimda 1:1 surekli olmali!");
                Assert.That(lowerHalf.DiameterM, Is.GreaterThan(upperHalf.DiameterM),
                    "DOK1 §1.2: Ortadan bolununce alt parca daha kalin, ust parca dogal taper kadar daha ince kalmali!");
                Assert.That(lowerHalf.MassKg + upperHalf.MassKg, Is.EqualTo(felledOak.MassKg).Within(0.5f));

                // 3) U1-4: Uctan 25 cm (< 0.60 m) iceriden kesildiginde yapisal kutuk cikmaz, SplitFirewood ayrilir!
                bool trimEnd = TimberLogHarvestCatalog.TrySplitTaperedLogAtOffset(
                    in lowerHalf,
                    parentBaseDiameterM: lowBaseD,
                    parentTopDiameterM: lowTopD,
                    cutOffsetFromCenterM: (lowerHalf.LengthM * 0.5f) - 0.25f,
                    childAId: 9203u,
                    childBId: 9204u,
                    currentTick: 51,
                    out RigidStructurePiece shortenedLog,
                    out _,
                    out bool hasSecondOnTrim,
                    out _,
                    out _,
                    out _,
                    out _,
                    out int firewoodUnits);

                Assert.That(trimEnd, Is.True);
                Assert.That(hasSecondOnTrim, Is.False, "U1-4: 25 cm (< 0.60 m) parca yapisal kutuk olamaz!");
                Assert.That(firewoodUnits, Is.GreaterThanOrEqualTo(1), "U1-4: 25 cm uc parca SplitFirewood olmali!");
                Assert.That(shortenedLog.LengthM, Is.EqualTo(3.75f).Within(1e-4f));

                // 4) [U1-WOOD] gecis log formati dogrulamasi (TreeFell, LogSplit, FirewoodTrim, LogPlace)
                TimberLogHarvestCatalog.RecordWoodTransition(
                    WoodTransitionOp.LogPlace,
                    shortenedLog.Species,
                    TreeAgeTier.Kadim,
                    shortenedLog.DiameterM,
                    shortenedLog.DiameterM,
                    shortenedLog.LengthM,
                    shortenedLog.MassKg);

                Assert.That(capturedLogs.Count, Is.EqualTo(5));
                Assert.That(capturedLogs[0], Does.StartWith("[U1-WOOD] op=TreeFell species=Birch"));
                Assert.That(capturedLogs[2], Does.StartWith("[U1-WOOD] op=LogSplit species=Oak"));
                Assert.That(capturedLogs[3], Does.StartWith("[U1-WOOD] op=FirewoodTrim species=Oak"));
                Assert.That(capturedLogs[4], Does.StartWith("[U1-WOOD] op=LogPlace species=Oak"));
            }
            finally
            {
                TimberLogHarvestCatalog.TransitionLogSink = null;
            }
        }

        [Test]
        public void T_U04_WorldGenStampsAll14WoodMaterials_AndLod0MatchesLod1TrunkDiameterAndSteadyStateZeroGc()
        {
            StratocraftFloatingIslandWorldGen.ActiveWorldSeed = 1453;
            SettlementLayoutSystem.ClearThreadCacheForTests();

            // 1) Tum 14 agac turunun biyom cozumlemesiyle dogal olarak uretildigini dogrula
            var discoveredSpecies = new HashSet<TimberWoodSpecies>();
            var discoveredMatIds = new HashSet<byte>();
            for (int biome = 0; biome < 14; biome++)
            {
                for (int s = 0; s < 120; s++)
                {
                    TreeTrunkProfile prof = TimberLogHarvestCatalog.ResolveTreeTrunkProfile(
                        s * 13 + biome * 7, s * 29 - biome * 11, biome, 1453u);
                    discoveredSpecies.Add(prof.Species);
                    discoveredMatIds.Add(prof.WoodMaterialId);
                }
            }
            Assert.That(discoveredSpecies.Count, Is.EqualTo(14), "14 agac turunun tamami dogal biyomlarda uretilmeli!");
            Assert.That(discoveredMatIds.Count, Is.EqualTo(14), "14 benzersiz ahsap MaterialID'nin tamami damgalanmali!");

            // 2) Canli voksel chunk (BuildVoxelTree) -> TryExtractStandingTreeTrunkProfileFromVoxels -> OrganicTreePlacementSpec
            //    BaseDiameterM / TopDiameterM ve WoodMaterialId 1:1 kayipsiz tasinmali!
            var (chunkVoxels, _) = StratocraftFloatingIslandWorldGen.PopulateVolumetricFloatingIslandChunk(0, 0);
            var worldChunks = new Dictionary<(int cx, int cz), uint[]> { [(0, 0)] = chunkVoxels };

            Span<OrganicTreePlacementSpec> analyticSpecs = stackalloc OrganicTreePlacementSpec[8];
            Span<OrganicTreePlacementSpec> voxelSpecs = stackalloc OrganicTreePlacementSpec[8];

            int nAnalytic = OrganicTreeCanopyVisualSystem.ResolveDeterministicChunkTreeSpecs(0, 0, analyticSpecs, worldChunks: null);
            int nVoxel = OrganicTreeCanopyVisualSystem.ResolveDeterministicChunkTreeSpecs(0, 0, voxelSpecs, worldChunks);

            Assert.That(nAnalytic, Is.GreaterThanOrEqualTo(2));
            Assert.That(nVoxel, Is.EqualTo(nAnalytic));

            for (int i = 0; i < nAnalytic; i++)
            {
                Assert.That(voxelSpecs[i].WoodMaterialId, Is.EqualTo(analyticSpecs[i].WoodMaterialId));
                Assert.That(voxelSpecs[i].WoodSpecies, Is.EqualTo(analyticSpecs[i].WoodSpecies));
                Assert.That(voxelSpecs[i].BaseDiameterM, Is.EqualTo(analyticSpecs[i].BaseDiameterM).Within(1e-5f),
                    "KN-02 cozumu: WorldGen BaseDiameterM degerini atmadan 1:1 korumali!");
                Assert.That(voxelSpecs[i].TopDiameterM, Is.EqualTo(analyticSpecs[i].TopDiameterM).Within(1e-5f));

                // Ayrica voksel hucresinin 7-bit yogunluk dilimine kodlanmis cap degerini dogrudan coz ve dogrula
                int lx = (int)MathF.Floor(voxelSpecs[i].WorldX);
                int lz = (int)MathF.Floor(voxelSpecs[i].WorldZ);
                int baseY = (int)MathF.Round(voxelSpecs[i].BaseY);
                uint baseRaw = chunkVoxels[(baseY << 8) | (lz << 4) | lx];
                Assert.That(VoxelBitUtility.IsPhysicallySolid(baseRaw), Is.True);
                byte baseDens7 = VoxelBitUtility.GetDensityOrLiquid(baseRaw);
                Assert.That(TimberLogHarvestCatalog.TryDecodeTrunkDiameterFromVoxelDensity7(baseDens7, out float decodedD), Is.True);
                Assert.That(decodedD, Is.EqualTo(voxelSpecs[i].BaseDiameterM).Within(0.013f));
            }

            // 3) U1-8: Uzak orman (LOD1 DistantHorizonTreeNode) ile yakin sahne agaci (LOD0 ActiveOrganicTreeNode)
            //    ayni koordinatta %100 esit BaseDiameterM, TopDiameterM, WoodSpecies ve WoodMaterialId tasimali!
            var treeSys = new OrganicTreeCanopyVisualSystem();
            Func<int, int, float> flatSampler = static (_, _) => 96.0f;
            treeSys.SyncDistantHorizonForestRing(new Vector3(8f, 96f, 8f), loadedChunkRadius: 3, outerHorizonChunks: 10, flatSampler);
            Assert.That(treeSys.DistantHorizonTreeCount, Is.GreaterThan(20));

            DistantHorizonTreeNode sampleLod1 = treeSys.DistantHorizonTreesSpan[0];
            treeSys.SpawnOrSyncChunkTrees(sampleLod1.ChunkX, sampleLod1.ChunkZ);

            bool matchedLod0 = false;
            ReadOnlySpan<ActiveOrganicTreeNode> activeSpan = treeSys.ActiveTreesSpan;
            for (int i = 0; i < activeSpan.Length; i++)
            {
                if (MathF.Abs(activeSpan[i].WorldX - sampleLod1.WorldX) < 0.01f &&
                    MathF.Abs(activeSpan[i].WorldZ - sampleLod1.WorldZ) < 0.01f)
                {
                    matchedLod0 = true;
                    Assert.That(activeSpan[i].BaseDiameterM, Is.EqualTo(sampleLod1.BaseDiameterM).Within(1e-5f),
                        "U1-8: LOD1 uzak agaca yaklasildiginda (LOD0) govde kalinligi degismemeli!");
                    Assert.That(activeSpan[i].TopDiameterM, Is.EqualTo(sampleLod1.TopDiameterM).Within(1e-5f));
                    Assert.That(activeSpan[i].WoodSpecies, Is.EqualTo(sampleLod1.WoodSpecies));
                    Assert.That(activeSpan[i].WoodMaterialId, Is.EqualTo(sampleLod1.WoodMaterialId));
                    break;
                }
            }
            Assert.That(matchedLod0, Is.True, "LOD1 ufuk halkasindaki chunk yuklendiginde eslesen LOD0 agaci bulunmali.");

            // 4) Kararli durum 0 B GC dogrulamasi
            _ = TimberLogHarvestCatalog.ResolveTreeTrunkProfile(32, 64, 0, 1453u);
            long gcDelta = MeasureTreeProfileLoopZeroGc();
            Assert.That(gcDelta, Is.EqualTo(0L), $"ResolveTreeTrunkProfile kararli durumda 0 B GC yapmali, olculen: {gcDelta} B");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureTreeProfileLoopZeroGc()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            float sum = 0f;
            for (int i = 0; i < 256; i++)
            {
                TreeTrunkProfile p = TimberLogHarvestCatalog.ResolveTreeTrunkProfile(i * 5, i * 7, i % 14, 1453u);
                sum += p.BaseDiameterM + p.MassKg;
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            return sum > 0f ? (after - before) : -1L;
        }

        [Test]
        public void T_U05_ThickThinThickWallStack_WillowCrushesUnderTwoStorySnowLoad_WhileOakAndLarchCarry_AndLintelBending()
        {
            // 1) DOK1 §1.3 #5: Teget oturma yuksekligi Y_ust = Y_alt + 0.48 * (D_alt + D_ust) ve > 8 cm derz hava sizintisi (+0.25)
            float yMid = WoodSpeciesPhysicsLut.ComputeStackedLogCenterY(lowerCenterY: 100.00f, lowerDiameterM: 0.55f, upperDiameterM: 0.18f);
            Assert.That(yMid, Is.EqualTo(100.00f + 0.48f * (0.55f + 0.18f)).Within(1e-5f));

            Assert.That(WoodSpeciesPhysicsLut.ComputeSeamAirLeakPenalty(0.55f, 0.18f, hasExtraChinking: false), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.ComputeSeamAirLeakPenalty(0.55f, 0.18f, hasExtraChinking: true), Is.EqualTo(0.00f).Within(1e-5f));
            Assert.That(WoodSpeciesPhysicsLut.ComputeSeamAirLeakPenalty(0.40f, 0.35f, hasExtraChinking: false), Is.EqualTo(0.00f).Within(1e-5f));

            // 2) U1-1: Alt 55 cm Mese + Orta 18 cm Sogut + Ust 55 cm Mese + 2. kat + karli cati (~5000 kg ust yuk, 3.0 m duvar):
            //    Sogut ezilme sinirini (> 1.00, ~%118) asip kirilmali; ayni kalin-ince-kalin dizilimde 18 cm Mese ve Karacam tasimali!
            StackedLogCourseEvaluation willowMiddleCrush = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Willow,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.55f,
                upperDiameterM: 0.55f,
                lowerCenterY: yMid,
                wallOrSpanLengthM: 3.0f,
                overheadTotalLoadKg: 5000.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: false,
                moisture01: 0.45f);

            Assert.That(willowMiddleCrush.SafetyState, Is.EqualTo(StackedLogSafetyState.CrushingOrBendingFailure),
                $"U1-1: 55cm Mese - 18cm Sogut - 55cm Mese + 2. kat + kar yuku altinda 18cm Sogut ezilmeli (stress={willowMiddleCrush.StressRatio:F2})!");
            Assert.That(willowMiddleCrush.StressRatio, Is.GreaterThan(1.05f));
            Assert.That(willowMiddleCrush.SeamAirLeakPenalty, Is.EqualTo(0.25f).Within(1e-5f));

            StackedLogCourseEvaluation oakMiddleSafe = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Oak,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.55f,
                upperDiameterM: 0.55f,
                lowerCenterY: yMid,
                wallOrSpanLengthM: 3.0f,
                overheadTotalLoadKg: 5000.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: false,
                moisture01: 0.20f);

            Assert.That(oakMiddleSafe.SafetyState, Is.EqualTo(StackedLogSafetyState.GreenSafe),
                $"DOK1 §1.3 #5: Oluklu sutunlu duvarda 18 cm sert Mese 1-2 kati rahatca tasimali (stress={oakMiddleSafe.StressRatio:F2})!");
            Assert.That(oakMiddleSafe.StressRatio, Is.LessThan(0.75f));

            StackedLogCourseEvaluation larchMiddleSafe = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Larch,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.55f,
                upperDiameterM: 0.55f,
                lowerCenterY: yMid,
                wallOrSpanLengthM: 3.0f,
                overheadTotalLoadKg: 5000.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: false,
                moisture01: 0.20f);

            Assert.That(larchMiddleSafe.SafetyState, Is.EqualTo(StackedLogSafetyState.GreenSafe));

            // 3) Direksiz canti/eyer kertikli duvarda D_ust / D_alt > 1.8x iken hafif yukte bile sari kertik zayiflama uyarisi
            StackedLogCourseEvaluation unpostedNotchWarn = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Oak,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.55f,
                upperDiameterM: 0.55f,
                lowerCenterY: yMid,
                wallOrSpanLengthM: 3.0f,
                overheadTotalLoadKg: 650.0f,
                isGroovedPostSupported: false);

            Assert.That(unpostedNotchWarn.HasNotchWeakeningWarning, Is.True);
            Assert.That(unpostedNotchWarn.SafetyState, Is.EqualTo(StackedLogSafetyState.YellowWarning));

            // 4) U1-2: Pencere/kapi ustu 2.6 m acik lento — 18 cm Sogut tek sira kalin 55 cm Mese (~1050 kg) altinda kirilir, 18 cm Mese tasir!
            StackedLogCourseEvaluation willowLintel = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Willow,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.18f,
                upperDiameterM: 0.55f,
                lowerCenterY: 102.0f,
                wallOrSpanLengthM: 2.6f,
                overheadTotalLoadKg: 1100.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: true,
                moisture01: 0.35f);

            StackedLogCourseEvaluation oakLintel = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Oak,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.18f,
                upperDiameterM: 0.55f,
                lowerCenterY: 102.0f,
                wallOrSpanLengthM: 2.6f,
                overheadTotalLoadKg: 1100.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: true,
                moisture01: 0.18f);

            Assert.That(willowLintel.SafetyState, Is.EqualTo(StackedLogSafetyState.CrushingOrBendingFailure),
                "U1-2: Acik lento olarak konulan 18 cm Sogut kalin ust kutuk altinda bel verip kirilmali!");
            Assert.That(oakLintel.StressRatio, Is.LessThan(1.0f),
                "U1-2: 18 cm sert Mese lento tek sira ust kutugu tasimali!");

            StackedLogCourseEvaluation oakLintelOverloaded = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Oak,
                middleDiameterM: 0.18f,
                lowerDiameterM: 0.18f,
                upperDiameterM: 0.55f,
                lowerCenterY: 102.0f,
                wallOrSpanLengthM: 2.6f,
                overheadTotalLoadKg: 2600.0f,
                isGroovedPostSupported: true,
                isUnsupportedLintelSpan: true,
                moisture01: 0.18f);
            Assert.That(oakLintelOverloaded.SafetyState, Is.EqualTo(StackedLogSafetyState.CrushingOrBendingFailure),
                "U1-2: 18 cm Mese lento agir cok-katli yukte kirilmali!");

            // 5) U1-3: Ince 16 cm direge 40 cm (2.5x) kalin duvar kutugu baglaninca direk zayiflama sari uyarisi
            StackedLogCourseEvaluation thinPostWarn = WoodSpeciesPhysicsLut.EvaluateStackedLogCourse(
                middleSpecies: TimberWoodSpecies.Pine,
                middleDiameterM: 0.40f,
                lowerDiameterM: 0.40f,
                upperDiameterM: 0.40f,
                lowerCenterY: 100.5f,
                wallOrSpanLengthM: 3.0f,
                overheadTotalLoadKg: 400.0f,
                isGroovedPostSupported: true,
                postDiameterM: 0.16f);

            Assert.That(thinPostWarn.HasPostGrooveWeakeningWarning, Is.True);
            Assert.That(thinPostWarn.SafetyState, Is.EqualTo(StackedLogSafetyState.YellowWarning));
        }

        [Test]
        public void T_U06_En350WoodDecayInWetSwamp_Class5LosesCapacityTo40Percent_WhileClass1And2Resist_AndLut256x16Verified()
        {
            // 1) Kuru ve korunakli ortamda (wetness01 <= 0.25) Sinif 5 bile curumez
            float dryWillowDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, currentDecay01: 0.0f, wetness01: 0.15f, deltaTimeSeconds: 3600f, isGroundOrWaterContact: false);
            Assert.That(dryWillowDecay, Is.EqualTo(0.0f));

            // 2) Alan 2 COMPLETE_SPEC #12 dengesi (1 oyun gunu = 3600 sn):
            //    Sinif 5 (Sogut/Kayin) yagmurda (havada) ~2.3-2.5 oyun gunu (~8333..8928 sn), zemin/su temasinda ~1.25-1.34 oyun gunu (~4505..4826 sn);
            //    Sedir/Mese/Kestane (Sinif 2), Karacam (Sinif 3) ve Demir Agaci (Sinif 1) dogal dayaniklidir!
            const float oneGameDayWetAir = 2.5f * 3600f;
            float willowWetAir = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0f, wetness01: 0.95f, deltaTimeSeconds: oneGameDayWetAir, isGroundOrWaterContact: false);
            Assert.That(willowWetAir, Is.EqualTo(1.0f).Within(1e-4f), "Class 5 wet air must fully decay in ~2.5 game days.");

            const float soilContactDuration = 1.35f * 3600f;
            float willowWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Willow, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);
            float beechWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Beech, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);
            float larchWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Larch, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);
            float cedarWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Cedar, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);
            float oakWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Oak, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);
            float ironwoodWetDecay = WoodSpeciesPhysicsLut.StepWoodDecay01(
                TimberWoodSpecies.Ironwood, 0f, wetness01: 0.95f, deltaTimeSeconds: soilContactDuration, isGroundOrWaterContact: true);

            Assert.That(willowWetDecay, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(beechWetDecay, Is.EqualTo(1.0f).Within(1e-4f));
            Assert.That(larchWetDecay, Is.LessThan(0.15f));
            Assert.That(cedarWetDecay, Is.LessThan(0.05f));
            Assert.That(oakWetDecay, Is.LessThan(0.05f));
            Assert.That(ironwoodWetDecay, Is.LessThan(0.005f));

            // Tam curumus (Decay01 = 1.0) ahsabin tasima kapasitesi %40'a duser (DOK1 U1-5)
            float intactCapN = WoodSpeciesPhysicsLut.ComputeAxialCompressionCapacityN(
                TimberWoodSpecies.Beech, diameterMeters: 0.28f, moisture01: 0.20f, decay01: 0.0f);
            float rottedCapN = WoodSpeciesPhysicsLut.ComputeAxialCompressionCapacityN(
                TimberWoodSpecies.Beech, diameterMeters: 0.28f, moisture01: 0.20f, decay01: 1.0f);
            Assert.That(rottedCapN / intactCapN, Is.EqualTo(0.40f).Within(1e-4f));

            // 3) 256x16 Material LUT PNG baslik boyutu (256x16) ve < 16.0 MB toplam kaplama VRAM butcesi denetimi
            string repoRoot = ResolveRepoRootRelativeSafe();
            string texDir = Path.Combine(repoRoot, "Assets", "Art", "Generated", "Textures");
            if (Directory.Exists(texDir))
            {
                long totalBytes = 0L;
                foreach (string file in Directory.GetFiles(texDir))
                {
                    if (!file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        totalBytes += new FileInfo(file).Length;
                    }
                }
                double totalMb = totalBytes / (1024.0 * 1024.0);
                Assert.That(totalMb, Is.LessThan(16.0), $"Kaplama VRAM butcesi < 16.0 MB olmali, olculen: {totalMb:F4} MB");

                string lutPath = Path.Combine(texDir, "T_Stratocraft_MaterialLUT_256x16.png");
                if (File.Exists(lutPath))
                {
                    byte[] png = File.ReadAllBytes(lutPath);
                    Assert.That(png.Length, Is.GreaterThan(32));
                    // PNG IHDR genislik (offset 16..19 big-endian) = 256, yukseklik (offset 20..23 big-endian) = 16
                    int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
                    int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
                    Assert.That(width, Is.EqualTo(256), "Material LUT genisligi tam 256 piksel olmali (+0.0 MB VRAM).");
                    Assert.That(height, Is.EqualTo(16), "Material LUT yuksekligi tam 16 piksel olmali (+0.0 MB VRAM).");
                }
            }
        }
    }
}
