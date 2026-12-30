#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Stratocraft.Core.Logging;
using Stratocraft.Core.Modding;
using Stratocraft.Core.Structures;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Inventory.Systems;
using Stratocraft.Voxel.Jobs;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// Faz R1 (DOK1 §2.1 - §2.4) Sozlesme Testleri:
    /// - 1..118 + 119..142 tum esyalarin kanonik kutle, tasima katmani (CarryTier), cep istif tavani ve arketip dogrulamasi
    /// - Katman 2/3 esyalarin (!creative) modda Cep/Sirt Cantasindan reddi + [R1-CARRY] log yakalama + [F4] Creative bypass
    /// - 35.0 kg Sirt Cantasi sert kutle tavani asimi reddi ve [R1-CARRY] logu
    /// - 4 agirlik yuklenme bandi (<25, 25-45, 45-60, >60 / >85 kg) kesin hiz/ziplama/sprint/merdiven/stamina/metabolizma carpanlari + [F4] bypass
    /// - [C] Madde Kristali (MatterCrystalFilterPolicy) yalnizca 7 ham arazi/maden maddesi izni ve islenmis urunlerde [R1-CRYSTAL] reddi
    /// - Steady-state 0 B GC Alloc, RevisionDiagnosticLogger 256-kayit halka tampon ve Unity InventoryItemKind 1..142 paritesi
    /// </summary>
    [TestFixture]
    public sealed class InventoryWeightAndEncumbranceTests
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

        private static string FindRepoRoot()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Stratocraft.sln")) ||
                    Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Stratocraft")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            Assert.Fail("Repository root could not be resolved dynamically from AppContext.BaseDirectory.");
            return string.Empty;
        }

        // =========================================================================
        // 1) 1..118 + 119..142 Tum Esyalarin DOK1 §2.4 Kanonik Kutle & Katman Tablosu
        // =========================================================================
        [Test]
        public void R1_01_AllItems1To142_ResolveCleanly_WithExactMassTierAndPocketMaxMatchingDok1()
        {
            (int Id, string Name, float Kg, CarryTier Tier, ushort PocketMax, bool Removed)[] expectedSpecs =
            {
                // Kategori 1: Aletler ve Silahlar
                (1,   "WeaponSword",                      1.40f,  CarryTier.PocketClothMat,    1,   false),
                (2,   "ToolPickaxe",                      2.20f,  CarryTier.PocketClothMat,    1,   false),
                (3,   "ToolAxe",                          1.90f,  CarryTier.PocketClothMat,    1,   false),
                (4,   "ToolMicroChisel",                  0.40f,  CarryTier.PocketClothMat,    1,   false),
                (36,  "ToolStoneHammer",                  1.95f,  CarryTier.PocketClothMat,    1,   false),
                (59,  "WeaponKatana",                     1.30f,  CarryTier.PocketClothMat,    1,   false),
                (60,  "WeaponGreatsword",                 3.20f,  CarryTier.PocketClothMat,    1,   false),
                (61,  "WeaponRapier",                     1.10f,  CarryTier.PocketClothMat,    1,   false),
                (80,  "ToolTrowel",                       0.55f,  CarryTier.PocketClothMat,    1,   false),
                (81,  "ToolChalkLine",                    0.60f,  CarryTier.PocketClothMat,    1,   false),
                (82,  "ToolHandSaw",                      1.25f,  CarryTier.PocketClothMat,    1,   false),
                (83,  "ToolMasonChisel",                  0.90f,  CarryTier.PocketClothMat,    1,   false),
                (84,  "ToolAdze",                         1.55f,  CarryTier.PocketClothMat,    1,   false),
                (93,  "ToolShovel",                       2.00f,  CarryTier.PocketClothMat,    1,   false),
                (94,  "ToolEarthTamper",                  6.50f,  CarryTier.PocketClothMat,    1,   false),
                (95,  "ToolPlumbAndLevel",                0.80f,  CarryTier.PocketClothMat,    1,   false),
                (114, "IronTampingRod",                   4.20f,  CarryTier.PocketClothMat,    1,   false),
                (115, "BlacksmithBoxSpannerAndDriftPin",  3.20f,  CarryTier.PocketClothMat,    1,   false),
                (119, "WoodenFormworkMallet",             2.40f,  CarryTier.PocketClothMat,    1,   false),
                (120, "ResonanceCompactionStaff",         4.80f,  CarryTier.PocketClothMat,    1,   false),
                (121, "QuarryFeatherAndWedges",           2.80f,  CarryTier.PocketClothMat,    2,   false),
                (122, "BeltedWorkLantern",                1.10f,  CarryTier.PocketClothMat,    1,   false),
                (123, "TripodSiteFloodlight",             8.50f,  CarryTier.ExternalWorldOnly, 0,   false),

                // Kategori 2: Zirh, Gida, Iksir ve Hayatta Kalma
                (13,  "ArmorHelmet",                      2.50f,  CarryTier.PocketClothMat,    1,   false),
                (14,  "ArmorChestplate",                 11.00f,  CarryTier.PocketClothMat,    1,   false),
                (15,  "ArmorVambrace",                    2.20f,  CarryTier.PocketClothMat,    1,   false),
                (16,  "ArmorGreaves",                     4.50f,  CarryTier.PocketClothMat,    1,   false),
                (17,  "PotionHealth",                     0.25f,  CarryTier.PocketClothMat,    8,   false),
                (18,  "PotionStamina",                    0.25f,  CarryTier.PocketClothMat,    8,   false),
                (19,  "MedicalBandage",                   0.10f,  CarryTier.PocketClothMat,   12,   false),
                (20,  "FoodCookedMeat",                   0.55f,  CarryTier.PocketClothMat,   16,   false),
                (21,  "FoodWildBerries",                  0.18f,  CarryTier.PocketClothMat,   24,   false),
                (22,  "FoodCleanWater",                   0.80f,  CarryTier.PocketClothMat,    8,   false),
                (37,  "FoodRawMeat",                      0.65f,  CarryTier.PocketClothMat,   16,   false),
                (38,  "FoodBurntMeat",                    0.40f,  CarryTier.PocketClothMat,   16,   false),
                (39,  "RawHide",                          1.40f,  CarryTier.PocketClothMat,    8,   false),
                (44,  "LeatherBellows",                   3.40f,  CarryTier.PocketClothMat,    1,   false),
                (52,  "WildGrainBundle",                  0.75f,  CarryTier.PocketClothMat,   16,   false),
                (53,  "MilledFlour",                      1.00f,  CarryTier.PocketClothMat,   16,   false),
                (55,  "WovenClothTunic",                  1.30f,  CarryTier.PocketClothMat,    1,   false),
                (56,  "OiledLeatherWindbreaker",          2.10f,  CarryTier.PocketClothMat,    1,   false),
                (57,  "HeavyFurWinterParka",              3.10f,  CarryTier.PocketClothMat,    1,   false),
                (58,  "FurLinedWinterBoots",              1.40f,  CarryTier.PocketClothMat,    1,   false),
                (62,  "ScrollMartialStance",              0.15f,  CarryTier.PocketClothMat,    4,   false),

                // Kategori 3: Madencilik, Cevher, Toprak, Agrega ve Mineraller
                (6,   "VoxelBlock",                      24.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (7,   "OreChunk",                         2.50f,  CarryTier.PocketClothMat,    8,   false),
                (8,   "MetalIngot",                       2.90f,  CarryTier.PocketClothMat,    8,   false),
                (9,   "RoughStoneChunk",                  6.50f,  CarryTier.HandsAndArms,      0,   false),
                (10,  "LooseDirtClod",                    1.50f,  CarryTier.PocketClothMat,   12,   false),
                (26,  "FlintStone",                       0.45f,  CarryTier.PocketClothMat,   24,   false),
                (27,  "PlantFiber",                       0.15f,  CarryTier.PocketClothMat,   32,   false),
                (28,  "KnappedAxeHead",                   0.95f,  CarryTier.PocketClothMat,    8,   false),
                (29,  "KnappedPickaxeHead",               1.05f,  CarryTier.PocketClothMat,    8,   false),
                (30,  "KnappedKnifeBlade",                0.35f,  CarryTier.PocketClothMat,   16,   false),
                (32,  "LeafPile",                         0.25f,  CarryTier.PocketClothMat,   24,   false),
                (33,  "ClayLump",                         1.25f,  CarryTier.PocketClothMat,   12,   false),
                (34,  "SandPile",                         1.50f,  CarryTier.PocketClothMat,   12,   false),
                (35,  "KnappedHammerHead",                1.25f,  CarryTier.PocketClothMat,    8,   false),
                (40,  "CharcoalChunk",                    0.45f,  CarryTier.PocketClothMat,   24,   false),
                (41,  "RoastedOreChunk",                  1.85f,  CarryTier.PocketClothMat,    8,   false),
                (42,  "CrushedOrePowder",                 1.20f,  CarryTier.PocketClothMat,   16,   false),
                (46,  "IronBloomSponge",                  4.80f,  CarryTier.PocketClothMat,    4,   false),
                (47,  "WroughtIronBar",                   3.20f,  CarryTier.PocketClothMat,    6,   false),
                (48,  "SlagShard",                        0.55f,  CarryTier.PocketClothMat,   24,   false),
                (50,  "ResonanceCrystal",                 0.85f,  CarryTier.PocketClothMat,   16,   false),
                (54,  "CrushedFluxPowder",                1.00f,  CarryTier.PocketClothMat,   16,   false),
                (69,  "LimestoneChunk",                   6.50f,  CarryTier.HandsAndArms,      0,   false),
                (124, "PozzolanaVolcanicAsh",             1.20f,  CarryTier.PocketClothMat,   12,   false),
                (125, "CrushedGravelAggregate",           2.50f,  CarryTier.PocketClothMat,    8,   false),

                // Kategori 4: Ahsap, Kutuk, Kalas ve Dogal Cati
                (11,  "SplitFirewood",                    1.20f,  CarryTier.PocketClothMat,    8,   false),
                (12,  "Stick",                            0.35f,  CarryTier.PocketClothMat,   24,   false),
                (51,  "WindmillSailPanel",                6.20f,  CarryTier.ExternalWorldOnly, 0,   false),
                (63,  "LogDebarked",                     48.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (64,  "TimberPlank",                     11.50f,  CarryTier.HandsAndArms,      0,   false),
                (65,  "TimberBeam",                      50.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (66,  "WattlePanel",                     10.00f,  CarryTier.HandsAndArms,      0,   false),
                (68,  "ChinkingMossClay",                 3.50f,  CarryTier.PocketClothMat,    6,   false),
                (78,  "ThatchBundle",                     4.20f,  CarryTier.PocketClothMat,    4,   false),
                (79,  "WoodShingle",                      0.60f,  CarryTier.PocketClothMat,   16,   false),
                (96,  "WoodenStake",                      1.10f,  CarryTier.PocketClothMat,    8,   false),
                (98,  "TemporaryWoodBrace",              14.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (101, "GroovedTimberPost",               55.00f,  CarryTier.ExternalWorldOnly, 0,   false),

                // Kategori 5: Kagir, Seramik, Kirec, Cimento ve 4 Beton Karisimi
                (43,  "ClayTuyerePipe",                   2.60f,  CarryTier.PocketClothMat,    4,   false),
                (45,  "ClayCruciblePot",                  2.20f,  CarryTier.PocketClothMat,    4,   false),
                (67,  "AdobeBrick",                       3.80f,  CarryTier.HandsAndArms,      0,   false),
                (70,  "QuicklimePowder",                 25.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (71,  "SlakedLimePaste",                 14.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (72,  "MortarBucket",                    20.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (73,  "AshlarBlock",                     36.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (74,  "FiredBrick",                       3.20f,  CarryTier.HandsAndArms,      0,   false),
                (75,  "RoofTile",                         3.20f,  CarryTier.HandsAndArms,      0,   false),
                (77,  "GlassPane",                        6.00f,  CarryTier.HandsAndArms,      0,   false),
                (99,  "CobMudBall",                       4.00f,  CarryTier.PocketClothMat,    4,   false),
                (100, "RammedEarthMixBucket",            22.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (106, "PortlandCementBag",               25.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (107, "FreshConcreteBucket",             22.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (126, "CementClinkerNodule",              3.00f,  CarryTier.PocketClothMat,    6,   false),
                (127, "GrobetonLevelingBucket",          22.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (128, "RomanPozzolanaConcreteBucket",    21.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (129, "HydraulicResonanceConcreteBucket",23.00f,  CarryTier.ExternalWorldOnly, 0,   false),

                // Kategori 6: Donati, Celik Iskelet, Baglanti Elemanlari ve Kalip/Dikme
                (76,  "IronHardware",                     0.80f,  CarryTier.PocketClothMat,   12,   false),
                (97,  "WoodenDowelPeg",                   0.08f,  CarryTier.PocketClothMat,  128,   false),
                (102, "TimberFormworkBoard",             16.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (103, "WoodenArchCentering",             35.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (104, "SlidingEarthFormwork",            38.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (105, "FloorJoistIronStrap",              2.20f,  CarryTier.PocketClothMat,    6,   false),
                (108, "SteelRebarBundle",                38.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (109, "TimberWedgeShoringProp",          20.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (110, "SteelAnchorBoltSet",               3.50f,  CarryTier.PocketClothMat,    4,   false),
                (111, "SteelHBeamColumn",               140.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (112, "SteelGuyWireBrace",                8.00f,  CarryTier.PocketClothMat,    2,   false),
                (113, "SteelXBraceAndDeck",              55.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (116, "WroughtIronNail",                  0.04f,  CarryTier.PocketClothMat,  256,   false),
                (117, "BentIronNail",                     0.04f,  CarryTier.PocketClothMat,  256,   false),
                (130, "IronScrewJackProp",               26.00f,  CarryTier.ExternalWorldOnly, 0,   false),

                // Kategori 7: Kaplar, Tasiyicilar, Arabalar, Iskele ve Santiye Istasyonlari
                (5,   "ToolFluidFlask",                   0.30f,  CarryTier.PocketClothMat,    4,   false),
                (23,  "PlaceableCampfire",               15.00f,  CarryTier.HandsAndArms,      0,   false),
                (24,  "ToolFluidBucket",                  2.00f,  CarryTier.PocketClothMat,    2,   false),
                (25,  "ToolFluidCauldron",                8.00f,  CarryTier.HandsAndArms,      0,   false),
                (31,  "PlaceableStoneKiln",               0.00f,  CarryTier.ExternalWorldOnly, 0,   true),
                (49,  "WoodenWheel",                      7.50f,  CarryTier.HandsAndArms,      0,   false),
                (85,  "RopeAndPulley",                    4.50f,  CarryTier.PocketClothMat,    2,   false),
                (86,  "ModularScaffoldingKit",           65.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (87,  "PulleyCraneKit",                 140.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (88,  "DoorKit",                         22.00f,  CarryTier.HandsAndArms,      0,   false),
                (89,  "WindowKit",                       12.00f,  CarryTier.HandsAndArms,      0,   false),
                (90,  "StairKit",                         0.00f,  CarryTier.ExternalWorldOnly, 0,   true),
                (91,  "FireplaceChimneyKit",              0.00f,  CarryTier.ExternalWorldOnly, 0,   true),
                (92,  "InteriorFurnitureKit",            28.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (118, "SimpleWoodenLadder",              18.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (131, "BrickHod",                         3.50f,  CarryTier.ExternalWorldOnly, 0,   false),
                (132, "LogAndSteelCart",                 45.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (133, "SiteTarpaulinShed",               14.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (134, "StrawShippingCrate",               4.00f,  CarryTier.HandsAndArms,      0,   false),
                (135, "HandQuernStone",                  32.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (136, "ConcreteMixingTrough",            42.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (137, "MortarSlakingTrough",             38.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (138, "SiteBrazier",                     18.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (139, "WaterwheelAssembly",             120.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (140, "MechanicalAutoBellows",           24.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (141, "ContinuousPaddleMixer",           48.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (142, "HaulerCarryHook",                  2.60f,  CarryTier.PocketClothMat,    1,   false),
                (143, "IronTongs",                        1.85f,  CarryTier.PocketClothMat,    1,   false),
                (144, "WoodAsh",                          0.40f,  CarryTier.PocketClothMat,   24,   false),
                (145, "BrickRubble",                      1.80f,  CarryTier.PocketClothMat,   12,   false),
                (146, "ToolSledgehammer",                 6.50f,  CarryTier.PocketClothMat,    1,   false),
                (147, "DemolitionChargeTNT",              2.50f,  CarryTier.PocketClothMat,    4,   false),
                (148, "SteamRockDrill",                   8.20f,  CarryTier.PocketClothMat,    1,   false),
                (149, "CoalChunk",                        1.15f,  CarryTier.PocketClothMat,   16,   false),
                (150, "SteelIngot",                       3.40f,  CarryTier.PocketClothMat,    6,   false),
                (151, "ForgedIronPlate",                  8.50f,  CarryTier.HandsAndArms,      0,   false),
                (152, "MachinedShaftAxle",                6.20f,  CarryTier.HandsAndArms,      0,   false),
                (153, "RivetFastenerSet",                 1.20f,  CarryTier.PocketClothMat,   12,   false),
                (154, "GearWheel",                       11.00f,  CarryTier.HandsAndArms,      0,   false),
                (155, "SteamPiston",                     14.50f,  CarryTier.HandsAndArms,      0,   false),
                (156, "PressureSafetyValve",              3.80f,  CarryTier.PocketClothMat,    2,   false),
                (157, "MechanicalRelayCoil",              2.10f,  CarryTier.PocketClothMat,    4,   false),
                (158, "SteamBoiler",                    185.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (159, "SteamEngineBlock",               240.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (160, "TrackedChassisKit",              420.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (161, "ExcavatorBoomAndBucket",         280.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (162, "SteamExcavatorKit",              940.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (163, "SteamTowerCraneKit",             310.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (164, "SteamConcretePumpKit",           265.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (165, "RopeSiteHoistKit",               290.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (166, "DryingRuneStone",                  3.50f,  CarryTier.PocketClothMat,    2,   false),
                (167, "FlameTimeRuneStone",               3.50f,  CarryTier.PocketClothMat,    2,   false),
                (168, "CoolingRuneStone",                 3.50f,  CarryTier.PocketClothMat,    2,   false),
                (169, "BoilerRepairPatchKit",             2.80f,  CarryTier.PocketClothMat,    4,   false),
                (170, "LatheAndAnvilStation",            58.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (171, "MechanicalAssemblyBench",         54.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (172, "HeavyMachineryYardBay",           90.00f,  CarryTier.ExternalWorldOnly, 0,   false),
                (173, "CopperWireSpool",                  1.60f,  CarryTier.PocketClothMat,    8,   false)
            };

            Assert.That(expectedSpecs.Length, Is.EqualTo(173), "Must cover all 173 canonical IDs (1..147 + 148..173).");

            var seenIds = new HashSet<int>();
            foreach (var exp in expectedSpecs)
            {
                Assert.That(seenIds.Add(exp.Id), Is.True, $"Duplicate test spec ID={exp.Id}");
                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(exp.Id, out ItemCarrySpec spec), Is.True,
                    $"ID={exp.Id} ({exp.Name}) failed to resolve in InventoryWeightAndEncumbranceSystem.");
                Assert.That(spec.IsValid, Is.True);
                Assert.That(spec.ItemKindId, Is.EqualTo((ushort)exp.Id));
                Assert.That(spec.CanonicalName, Is.EqualTo(exp.Name));
                Assert.That(spec.UnitMassKg, Is.EqualTo(exp.Kg).Within(1e-4f), $"Mass mismatch for ID={exp.Id} ({exp.Name})");
                Assert.That(spec.CarryTier, Is.EqualTo(exp.Tier), $"CarryTier mismatch for ID={exp.Id} ({exp.Name})");
                Assert.That(spec.PocketMaxStack, Is.EqualTo(exp.PocketMax), $"PocketMaxStack mismatch for ID={exp.Id} ({exp.Name})");
                Assert.That(spec.IsRemovedOnSiteOnly, Is.EqualTo(exp.Removed), $"Removed flag mismatch for ID={exp.Id} ({exp.Name})");

                if (!exp.Removed)
                {
                    Assert.That(spec.UnitMassKg, Is.GreaterThan(0f), $"Active item ID={exp.Id} ({exp.Name}) must have positive mass.");
                }

                Assert.That(InventoryWeightAndEncumbranceSystem.GetUnitMassKg(exp.Id), Is.EqualTo(exp.Kg).Within(1e-4f));
                Assert.That(InventoryWeightAndEncumbranceSystem.ComputeSlotMassKg(exp.Id, 0, 3), Is.EqualTo(exp.Kg * 3f).Within(1e-3f));
                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(exp.Id, 0, isCreativeMode: false), Is.EqualTo(exp.PocketMax));
            }

            // Kesintisiz 1..147 tam aralik garantisi
            for (int id = InventoryWeightAndEncumbranceSystem.MinItemKindId; id <= InventoryWeightAndEncumbranceSystem.MaxItemKindId; id++)
            {
                Assert.That(seenIds.Contains(id), Is.True, $"ID={id} missing from canonical table.");
                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(id, out ItemCarrySpec spec), Is.True);
                Assert.That(Enum.IsDefined(typeof(CarryTier), spec.CarryTier), Is.True);
            }

            // Alt-durum (subId) bos vs dolu kap kontrolleri (ToolFluidFlask & ToolFluidBucket)
            Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(CanonicalInventoryItemIds.ToolFluidFlask, subId: 1, out ItemCarrySpec fullFlask), Is.True);
            Assert.That(fullFlask.UnitMassKg, Is.EqualTo(1.30f).Within(1e-4f));
            Assert.That(fullFlask.PocketMaxStack, Is.EqualTo((ushort)1));
            Assert.That(fullFlask.CarryTier, Is.EqualTo(CarryTier.PocketClothMat));

            Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(CanonicalInventoryItemIds.ToolFluidBucket, subId: 1, out ItemCarrySpec fullBucket), Is.True);
            Assert.That(fullBucket.UnitMassKg, Is.EqualTo(14.00f).Within(1e-4f));
            Assert.That(fullBucket.PocketMaxStack, Is.EqualTo((ushort)0));
            Assert.That(fullBucket.CarryTier, Is.EqualTo(CarryTier.HandsAndArms));
            Assert.That(fullBucket.AllowsPocketOrBackpack, Is.False);

            // Sinir disi kimlikler
            foreach (int badId in new[] { -5, 0, 174, 999 })
            {
                Assert.That(InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(badId, out _), Is.False);
                Assert.That(InventoryWeightAndEncumbranceSystem.GetUnitMassKg(badId), Is.EqualTo(0f));
                Assert.That(InventoryWeightAndEncumbranceSystem.ComputeSlotMassKg(badId, 0, 5), Is.EqualTo(0f));
                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(badId), Is.EqualTo(0));
                Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(badId), Is.EqualTo(PhysicalItemArchetype.None));
            }

            // Arketip LUT duzeltmeleri ve ModRegistry 0..95 arketip kartlari
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.LogDebarked), Is.EqualTo(PhysicalItemArchetype.StructuralLogBeamItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.TimberBeam), Is.EqualTo(PhysicalItemArchetype.StructuralLogBeamItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.GroovedTimberPost), Is.EqualTo(PhysicalItemArchetype.StructuralLogBeamItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.ModularScaffoldingKit), Is.EqualTo(PhysicalItemArchetype.HeavySiteRigKitItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.PulleyCraneKit), Is.EqualTo(PhysicalItemArchetype.HeavySiteRigKitItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.TimberFormworkBoard), Is.EqualTo(PhysicalItemArchetype.TimberFormworkBoardItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.TimberWedgeShoringProp), Is.EqualTo(PhysicalItemArchetype.TimberWedgeShoringPropItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.IronTampingRod), Is.EqualTo(PhysicalItemArchetype.IronTampingRodItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.BlacksmithBoxSpannerAndDriftPin), Is.EqualTo(PhysicalItemArchetype.BlacksmithBoxSpannerAndDriftPinItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.IronTongs), Is.EqualTo(PhysicalItemArchetype.IronTongsItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.WoodAsh), Is.EqualTo(PhysicalItemArchetype.WoodAshItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.BrickRubble), Is.EqualTo(PhysicalItemArchetype.BrickRubbleItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.ToolSledgehammer), Is.EqualTo(PhysicalItemArchetype.ToolSledgehammerItem));
            Assert.That(InventoryWeightAndEncumbranceSystem.ResolveDefaultArchetype(CanonicalInventoryItemIds.DemolitionChargeTNT), Is.EqualTo(PhysicalItemArchetype.DemolitionChargeTntItem));

            // Alan 6 IronTongs tarif + DemolitionToolCatalog (ToolSledgehammer / DemolitionChargeTNT) + ClothCenterCraftOutput.IronTampingRod
            Assert.That(PrimitiveSurvivalCraftingCatalog.TryGetArea6CanonicalRecipe(CanonicalInventoryItemIds.IronTongs, out ConcreteChemistryItemRecipe tongsRecipe), Is.True);
            Assert.That(tongsRecipe.Station, Is.EqualTo(CraftStationKind.AnvilForge));
            Assert.That(PrimitiveSurvivalCraftingCatalog.TryResolveCanonicalOutputItemId(PrimitiveCraftOutputId.WoodAsh, out int ashOutId), Is.True);
            Assert.That(ashOutId, Is.EqualTo(CanonicalInventoryItemIds.WoodAsh));
            Assert.That(PrimitiveSurvivalCraftingCatalog.TryResolveCanonicalOutputItemId(PrimitiveCraftOutputId.BrickRubble, out int rubbleOutId), Is.True);
            Assert.That(rubbleOutId, Is.EqualTo(CanonicalInventoryItemIds.BrickRubble));

            Assert.That(Enum.IsDefined(typeof(ClothCenterCraftOutput), (byte)59), Is.True);
            Assert.That(ClothCenterCraftOutput.IronTampingRod, Is.EqualTo((ClothCenterCraftOutput)59));
            Assert.That(Enum.GetNames(typeof(ClothCenterCraftOutput)), Does.Not.Contain("ToolConcreteVibrator"));

            Assert.That(DemolitionToolCatalog.TryGetSpecByName("ToolSledgehammer", out DemolitionToolSpec sledgeSpec), Is.True);
            Assert.That(sledgeSpec.RequiresTwoClickConfirmOnLoadBearing, Is.True);
            Assert.That(sledgeSpec.RubbleReturnFraction, Is.EqualTo(0.60f).Within(1e-4f));
            Assert.That(DemolitionToolCatalog.TryGetSpecByName("DemolitionChargeTNT", out DemolitionToolSpec tntSpec), Is.True);
            Assert.That(tntSpec.RubbleReturnFraction, Is.EqualTo(0.35f).Within(1e-4f));
            Assert.That(DemolitionToolCatalog.TntFuseSeconds, Is.EqualTo(3.0f).Within(1e-4f));
            Assert.That(DemolitionToolCatalog.TntCoreBlastRadiusM, Is.EqualTo(4.5f).Within(1e-4f));

            // Prosedurel 3B model uretimi (vibrator silindi; yeni arketipler gecerli ucgen uretir)
            var tris = new List<FacetedVoxelTriangle>();
            PhysicalItemShapeDna sampleDna = PhysicalItemShapeDna.CreateNatural(0x12345u, 100);
            foreach (PhysicalItemArchetype arch in new[]
            {
                PhysicalItemArchetype.IronTampingRodItem,
                PhysicalItemArchetype.ResonanceCompactionStaffItem,
                PhysicalItemArchetype.IronTongsItem,
                PhysicalItemArchetype.WoodAshItem,
                PhysicalItemArchetype.BrickRubbleItem,
                PhysicalItemArchetype.ToolSledgehammerItem,
                PhysicalItemArchetype.DemolitionChargeTntItem
            })
            {
                tris.Clear();
                PhysicalItemMeshFactory.EmitArchetypeTriangles(arch, PhysicalItemMeshFactory.ResolvePrimaryMaterialId(arch, 0), in sampleDna, tris);
                Assert.That(tris.Count, Is.GreaterThan(0), $"Archetype {arch} must emit valid triangles.");
            }

            var modRegistry = new ModRegistry();
            VanillaCoreCardsBootstrap.RegisterCoreCards(modRegistry);
            modRegistry.Compile();
            for (byte archId = 0; archId <= 95; archId++)
            {
                Assert.That(modRegistry.TryGetProductByVanillaArchetype(archId, out CompiledProductRecord rec), Is.True,
                    $"VanillaArchetypeId={archId} must be registered in ModRegistry.");
                Assert.That(rec.MassKg, Is.GreaterThan(0f), $"VanillaArchetypeId={archId} must have MassKg > 0.");
                Assert.That(rec.MaxStackSize, Is.GreaterThanOrEqualTo((ushort)1));
            }
        }

        // =========================================================================
        // 2) Tier 3 Esyalarin Cep/Sirt Cantasi Reddi ([R1-CARRY]) ve [F4] Creative Izni
        // =========================================================================
        [Test]
        public void R1_02_Tier3Items_RejectedFromPocketAndBackpackInSurvivalWithR1CarryLog_AndAllowedInCreative()
        {
            int[] mandatoryTier3Items =
            {
                CanonicalInventoryItemIds.AshlarBlock,
                CanonicalInventoryItemIds.SteelHBeamColumn,
                CanonicalInventoryItemIds.LogDebarked,
                CanonicalInventoryItemIds.PortlandCementBag,
                CanonicalInventoryItemIds.FreshConcreteBucket,
                CanonicalInventoryItemIds.ModularScaffoldingKit,
                CanonicalInventoryItemIds.PulleyCraneKit,
                CanonicalInventoryItemIds.SimpleWoodenLadder
            };

            foreach (int itemId in mandatoryTier3Items)
            {
                foreach (bool isHotbar in new[] { false, true })
                {
                    _capturedLogs.Clear();
                    bool survivalAllowed = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                        itemKindId: itemId,
                        subId: 0,
                        currentQty: 0,
                        addQty: 1,
                        currentBagMassKg: 0.0f,
                        isCreativeMode: false,
                        isHotbar: isHotbar,
                        out string survivalReason);

                    Assert.That(survivalAllowed, Is.False, $"Item #{itemId} must be blocked from {(isHotbar ? "Hotbar" : "Backpack")} in survival.");
                    Assert.That(survivalReason, Is.Not.Empty);
                    Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                    Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
                    Assert.That(_capturedLogs[0], Does.Contain("DECISION=REJECT"));
                    Assert.That(_capturedLogs[0], Does.Contain("reason=TierBlockedFromBag"));

                    _capturedLogs.Clear();
                    bool creativeAllowed = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                        itemKindId: itemId,
                        subId: 0,
                        currentQty: 0,
                        addQty: 1,
                        currentBagMassKg: 120.0f,
                        isCreativeMode: true,
                        isHotbar: isHotbar,
                        out string creativeReason);

                    Assert.That(creativeAllowed, Is.False, $"DEC-02: Physical-only item #{itemId} must remain rejected from bag/hotbar even in Creative mode.");
                    Assert.That(creativeReason, Is.Not.Empty);
                    Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                    Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
                    Assert.That(_capturedLogs[0], Does.Contain("creative=true"));
                }

                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(itemId, 0, isCreativeMode: false), Is.EqualTo(0));
                Assert.That(InventoryWeightAndEncumbranceSystem.GetPocketMaxStack(itemId, 0, isCreativeMode: true), Is.EqualTo(0));
            }

            // Sihirli kitler (31, 90, 91) survival'da RemovedMagicKitOnSiteOnly ile reddedilmeli
            foreach (int magicKitId in new[]
            {
                CanonicalInventoryItemIds.PlaceableStoneKiln,
                CanonicalInventoryItemIds.StairKit,
                CanonicalInventoryItemIds.FireplaceChimneyKit
            })
            {
                _capturedLogs.Clear();
                bool ok = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                    magicKitId, 0, 0, 1, 0f, isCreativeMode: false, isHotbar: false, out string reason);
                Assert.That(ok, Is.False);
                Assert.That(reason, Is.Not.Empty);
                Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
                Assert.That(_capturedLogs[0], Does.Contain("reason=RemovedMagicKitOnSiteOnly"));
            }

            // Dolu su kovasi (ToolFluidBucket subId != 0) sirt cantasina giremez, bos kova (subId == 0) 2 adede kadar girer
            _capturedLogs.Clear();
            Assert.That(InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ToolFluidBucket, subId: 0, currentQty: 0, addQty: 2, currentBagMassKg: 0f,
                isCreativeMode: false, isHotbar: false, out _), Is.True);
            Assert.That(_capturedLogs.Count, Is.EqualTo(0));

            Assert.That(InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ToolFluidBucket, subId: 1, currentQty: 0, addQty: 1, currentBagMassKg: 0f,
                isCreativeMode: false, isHotbar: false, out string fullBucketReason), Is.False);
            Assert.That(fullBucketReason, Is.Not.Empty);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
            Assert.That(_capturedLogs[0], Does.Contain("ToolFluidBucket_Full"));
        }

        // =========================================================================
        // 3) 35.0 kg Sirt Cantasi Kutle Tavani ve Tek Yuva Istif Siniri ([R1-CARRY])
        // =========================================================================
        [Test]
        public void R1_03_Backpack35KgMassCeiling_AndSlotStackCap_RejectOverflowCleanlyWithR1CarryLog()
        {
            Assert.That(InventoryWeightAndEncumbranceSystem.BackpackMaxMassKg, Is.EqualTo(35.0f).Within(1e-5f));

            // Tam 35.00 kg sinirinda (31.80 kg + 1x WroughtIronBar 3.20 kg = 35.00 kg) kabul edilmeli
            _capturedLogs.Clear();
            bool exactBoundaryOk = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.WroughtIronBar,
                subId: 0,
                currentQty: 0,
                addQty: 1,
                currentBagMassKg: 31.80f,
                isCreativeMode: false,
                isHotbar: false,
                out string boundaryReason);
            Assert.That(exactBoundaryOk, Is.True);
            Assert.That(boundaryReason, Is.Empty);
            Assert.That(_capturedLogs.Count, Is.EqualTo(0));

            // 35.00 kg ustune en kucuk tasma (34.00 kg + 1x WeaponSword 1.40 kg = 35.40 kg > 35.0 kg) reddedilmeli
            _capturedLogs.Clear();
            bool overflowAllowed = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.WeaponSword,
                subId: 0,
                currentQty: 0,
                addQty: 1,
                currentBagMassKg: 34.00f,
                isCreativeMode: false,
                isHotbar: false,
                out string overflowReason);
            Assert.That(overflowAllowed, Is.False);
            Assert.That(overflowReason, Does.Contain("35"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
            Assert.That(_capturedLogs[0], Does.Contain("DECISION=REJECT"));
            Assert.That(_capturedLogs[0], Does.Contain("reason=BackpackMassCapExceeded"));

            // [F4] Creative modda 35.0 kg tavani bypass edilmeli
            _capturedLogs.Clear();
            bool creativeOverflowOk = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.ArmorChestplate,
                subId: 0,
                currentQty: 0,
                addQty: 1,
                currentBagMassKg: 40.00f,
                isCreativeMode: true,
                isHotbar: false,
                out string creativeOverflowReason);
            Assert.That(creativeOverflowOk, Is.True);
            Assert.That(creativeOverflowReason, Is.Empty);
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("DECISION=ALLOW_CREATIVE_BYPASS"));

            // Tek yuva istif tavani asimi (IronBloomSponge PocketMaxStack = 4 -> 4 + 1 = 5 reddedilmeli)
            _capturedLogs.Clear();
            bool stackOverflowOk = InventoryWeightAndEncumbranceSystem.CanInsertIntoBagOrHotbar(
                CanonicalInventoryItemIds.IronBloomSponge,
                subId: 0,
                currentQty: 4,
                addQty: 1,
                currentBagMassKg: 19.20f,
                isCreativeMode: false,
                isHotbar: false,
                out string stackReason);
            Assert.That(stackOverflowOk, Is.False);
            Assert.That(stackReason, Does.Contain("4"));
            Assert.That(_capturedLogs.Count, Is.EqualTo(1));
            Assert.That(_capturedLogs[0], Does.Contain("[R1-CARRY]"));
            Assert.That(_capturedLogs[0], Does.Contain("reason=PocketStackOverflow"));
        }

        // =========================================================================
        // 4) 4 Kilogram Yuklenme Bandi (<25, 25-45, 45-60, >60 / >85 kg) + [F4] Bypass
        // =========================================================================
        [Test]
        public void R1_04_FourWeightBands_AndF4CreativeBypass_ReturnExactMultipliers()
        {
            // Bant 1: Serbest (< 25 kg)
            foreach (float mass in new[] { -5.0f, float.NaN, 0.0f, 18.4f, 24.99f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: false);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.FreeUnder25));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.True);
                Assert.That(s.LadderAllowed, Is.True);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.IsCreativeBypass, Is.False);
            }

            // Bant 2: Yavas [25, 45) kg
            foreach (float mass in new[] { 25.0f, 35.0f, 44.99f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: false);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.Slow25To45));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(0.85f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(0.80f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.True);
                Assert.That(s.LadderAllowed, Is.True);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(1.35f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(0.85f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(1.8f).Within(1e-5f));
                Assert.That(s.IsCreativeBypass, Is.False);
            }

            // Bant 3: Agir [45, 60] kg
            foreach (float mass in new[] { 45.0f, 52.5f, 60.0f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: false);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.Heavy45To60));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(0.62f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(0.50f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.False);
                Assert.That(s.LadderAllowed, Is.True);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(0.55f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(1.90f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(0.55f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(2.4f).Within(1e-5f));
                Assert.That(s.IsCreativeBypass, Is.False);
            }

            // Bant 4: Tuketici (60, 85] kg -> Speed = 0.35f
            foreach (float mass in new[] { 60.01f, 72.0f, 85.0f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: false);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.ExhaustingOver60));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(0.35f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(0.0f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.False);
                Assert.That(s.LadderAllowed, Is.False);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(0.0f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(2.60f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(0.25f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(3.0f).Within(1e-5f));
                Assert.That(s.IsCreativeBypass, Is.False);
            }

            // Bant 4 Agir Kilit (> 85 kg, or. 140 kg SteelHBeamColumn) -> Speed = 0.15f
            foreach (float mass in new[] { 85.01f, 140.0f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: false);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.ExhaustingOver60));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(0.15f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(0.0f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.False);
                Assert.That(s.LadderAllowed, Is.False);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(0.0f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(2.60f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(0.25f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(3.0f).Within(1e-5f));
            }

            // [F4] Yaratıcı Mod tum kutlelerde FreeUnder25'e bypass etmeli
            foreach (float mass in new[] { 0.0f, 32.0f, 55.0f, 75.0f, 250.0f })
            {
                EncumbranceSnapshot s = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(mass, isCreativeMode: true);
                Assert.That(s.Band, Is.EqualTo(EncumbranceBand.FreeUnder25));
                Assert.That(s.SpeedMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.JumpMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.SprintAllowed, Is.True);
                Assert.That(s.LadderAllowed, Is.True);
                Assert.That(s.LadderSpeedMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.StaminaDrainMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.StaminaRegenMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.MetabolismMultiplier, Is.EqualTo(1.0f).Within(1e-5f));
                Assert.That(s.TotalCarriedMassKg, Is.EqualTo(mass).Within(1e-4f));
                Assert.That(s.IsCreativeBypass, Is.True);
            }
        }

        // =========================================================================
        // 5) [C] Madde Kristali Kesin Sinir Anayasasi (7 Ham Madde Izni & [R1-CRYSTAL])
        // =========================================================================
        [Test]
        public void R1_05_MatterCrystalFilterPolicy_PermitsOnly7RawTerrainKinds_AndRejectsProcessedWithR1CrystalLog()
        {
            int[] expectedAllowed =
            {
                CanonicalInventoryItemIds.OreChunk,               // 7
                CanonicalInventoryItemIds.RoughStoneChunk,        // 9
                CanonicalInventoryItemIds.LooseDirtClod,          // 10
                CanonicalInventoryItemIds.ClayLump,               // 33
                CanonicalInventoryItemIds.SandPile,               // 34
                CanonicalInventoryItemIds.LimestoneChunk,         // 69
                CanonicalInventoryItemIds.CrushedGravelAggregate  // 125
            };

            ReadOnlySpan<int> policySpan = MatterCrystalFilterPolicy.AllowedRawItemKindIds;
            Assert.That(policySpan.Length, Is.EqualTo(7));
            var allowedSet = new HashSet<int>(expectedAllowed);
            for (int i = 0; i < policySpan.Length; i++)
            {
                Assert.That(allowedSet.Contains(policySpan[i]), Is.True);
            }

            foreach (int rawId in expectedAllowed)
            {
                _capturedLogs.Clear();
                Assert.That(MatterCrystalFilterPolicy.IsRawTerrainMatterOnlySilent(rawId), Is.True);
                bool ok = MatterCrystalFilterPolicy.IsRawTerrainMatterOnly(rawId, out string rejectReason);
                Assert.That(ok, Is.True, $"Raw terrain/ore ID={rawId} must be permitted by MatterCrystalFilterPolicy.");
                Assert.That(rejectReason, Is.Empty);
                Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                Assert.That(_capturedLogs[0], Does.Contain("[R1-CRYSTAL]"));
                Assert.That(_capturedLogs[0], Does.Contain("DECISION=ALLOW"));
            }

            int[] mandatoryRejectedProcessed =
            {
                CanonicalInventoryItemIds.FiredBrick,
                CanonicalInventoryItemIds.AshlarBlock,
                CanonicalInventoryItemIds.TimberPlank,
                CanonicalInventoryItemIds.SteelHBeamColumn,
                CanonicalInventoryItemIds.PortlandCementBag,
                CanonicalInventoryItemIds.FreshConcreteBucket
            };

            foreach (int procId in mandatoryRejectedProcessed)
            {
                _capturedLogs.Clear();
                Assert.That(MatterCrystalFilterPolicy.IsRawTerrainMatterOnlySilent(procId), Is.False);
                bool ok = MatterCrystalFilterPolicy.IsRawTerrainMatterOnly(procId, out string rejectReason);
                Assert.That(ok, Is.False, $"Processed/structural ID={procId} must be rejected by MatterCrystalFilterPolicy.");
                Assert.That(rejectReason, Is.Not.Empty);
                Assert.That(_capturedLogs.Count, Is.EqualTo(1));
                Assert.That(_capturedLogs[0], Does.Contain("[R1-CRYSTAL]"));
                Assert.That(_capturedLogs[0], Does.Contain("DECISION=REJECT"));
                Assert.That(_capturedLogs[0], Does.Contain("reason=ProcessedOrStructuralItemForbidden"));
            }

            // 0..173 araligindaki DOK1 izin listesi disindaki HICBIR esya kabul edilmemeli
            for (int id = 0; id <= 173; id++)
            {
                if (allowedSet.Contains(id)) continue;
                Assert.That(MatterCrystalFilterPolicy.IsRawTerrainMatterOnlySilent(id), Is.False, $"ID={id} must NOT pass silent crystal filter.");
                Assert.That(MatterCrystalFilterPolicy.IsRawTerrainMatterOnly(id, out string reason), Is.False, $"ID={id} must NOT pass crystal filter.");
                Assert.That(reason, Is.Not.Empty);
            }
        }

        // =========================================================================
        // 6) Steady-State 0 B GC Alloc, Halka Tampon (256) ve Unity Enum Paritesi
        // =========================================================================
        [Test]
        public void R1_06_ZeroGcSteadyState_DiagnosticRingBufferWraparound_AndUnityInventoryEnumParity()
        {
            long allocatedBytes = MeasureSteadyStateZeroGcBytes();
            Assert.That(allocatedBytes, Is.EqualTo(0L),
                "Steady-state encumbrance, carry spec, silent bag evaluation, and silent crystal filter must allocate 0 bytes.");

            // RevisionDiagnosticLogger 256-kayit halka tampon wraparound dogrulamasi
            RevisionDiagnosticLogger.TestSink = null;
            RevisionDiagnosticLogger.Clear();
            for (int i = 0; i < 300; i++)
            {
                RevisionDiagnosticLogger.LogEvent("[R1-TEST]", "RingWrap", "step");
            }
            Assert.That(RevisionDiagnosticLogger.BufferedCount, Is.EqualTo(RevisionDiagnosticLogger.RingBufferCapacity));
            Assert.That(RevisionDiagnosticLogger.TotalSequence, Is.EqualTo(300L));
            Assert.That(RevisionDiagnosticLogger.TryGetFromNewest(0, out RevisionLogEntry newest), Is.True);
            Assert.That(newest.Sequence, Is.EqualTo(300L));

            var tailArr = new RevisionLogEntry[8];
            Span<RevisionLogEntry> tail = tailArr.AsSpan();
            int copied = RevisionDiagnosticLogger.CopyRecentEntries(tail);
            Assert.That(copied, Is.EqualTo(8));
            Assert.That(tail[0].Sequence, Is.EqualTo(293L));
            Assert.That(tail[7].Sequence, Is.EqualTo(300L));

            // Unity Stage1VisualHotbarAndInventoryUi.cs enum paritesi (4 anakronizm kalkmis, 119..142 eklenmis olmali)
            string repoRoot = FindRepoRoot();
            string uiSrc = File.ReadAllText(Path.Combine(repoRoot, "Assets", "_Stratocraft", "Character", "Stage1VisualHotbarAndInventoryUi.cs"));

            Assert.That(uiSrc, Does.Not.Contain("PlywoodSheathingPanel = 102"));
            Assert.That(uiSrc, Does.Not.Contain("TelescopicShoringProp = 109"));
            Assert.That(uiSrc, Does.Not.Contain("ToolConcreteVibrator = 114"));
            Assert.That(uiSrc, Does.Not.Contain("ToolTorqueWrench = 115"));

            Assert.That(uiSrc, Does.Contain("TimberFormworkBoard = 102"));
            Assert.That(uiSrc, Does.Contain("TimberWedgeShoringProp = 109"));
            Assert.That(uiSrc, Does.Contain("IronTampingRod = 114"));
            Assert.That(uiSrc, Does.Contain("BlacksmithBoxSpannerAndDriftPin = 115"));
            Assert.That(uiSrc, Does.Contain("WoodenFormworkMallet = 119"));
            Assert.That(uiSrc, Does.Contain("CrushedGravelAggregate = 125"));
            Assert.That(uiSrc, Does.Contain("BrickHod = 131"));
            Assert.That(uiSrc, Does.Contain("ConcreteMixingTrough = 136"));
            Assert.That(uiSrc, Does.Contain("HaulerCarryHook = 142"));
            Assert.That(uiSrc, Does.Contain("ToolSledgehammer = 146"));
            Assert.That(uiSrc, Does.Contain("DemolitionChargeTNT = 147"));
            Assert.That(uiSrc, Does.Contain("SteamRockDrill = 148"));
            Assert.That(uiSrc, Does.Contain("CoalChunk = 149"));
            Assert.That(uiSrc, Does.Contain("SteelIngot = 150"));
            Assert.That(uiSrc, Does.Contain("SteamExcavatorKit = 162"));
            Assert.That(uiSrc, Does.Contain("CopperWireSpool = 173"));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyStateZeroGcBytes()
        {
            // Warmup JIT
            for (int w = 0; w < 16; w++)
            {
                _ = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(38.5f, isCreativeMode: false);
                _ = InventoryWeightAndEncumbranceSystem.TryGetCarrySpec(CanonicalInventoryItemIds.FiredBrick, 0, out _);
                _ = InventoryWeightAndEncumbranceSystem.ComputeSlotMassKg(CanonicalInventoryItemIds.OreChunk, 0, 6);
                _ = InventoryWeightAndEncumbranceSystem.EvaluateInsertIntoBagOrHotbar(
                    CanonicalInventoryItemIds.FiredBrick, 0, 1, 2, 12.0f, false, false, emitDiagnosticLog: false, out _);
                _ = MatterCrystalFilterPolicy.IsRawTerrainMatterOnlySilent(CanonicalInventoryItemIds.LooseDirtClod);
            }

            _ = GC.GetAllocatedBytesForCurrentThread();
            long before = GC.GetAllocatedBytesForCurrentThread();
            float sum = 0f;
            for (int iter = 0; iter < 500; iter++)
            {
                EncumbranceSnapshot snap = InventoryWeightAndEncumbranceSystem.ComputeEncumbrance(iter % 95, isCreativeMode: (iter & 7) == 0);
                sum += snap.SpeedMultiplier;
                if (InventoryWeightAndEncumbranceSystem.TryGetCarrySpec((iter % 147) + 1, 0, out ItemCarrySpec spec))
                {
                    sum += spec.UnitMassKg;
                }
                sum += InventoryWeightAndEncumbranceSystem.ComputeSlotMassKg(CanonicalInventoryItemIds.FiredBrick, 0, 2);
                if (InventoryWeightAndEncumbranceSystem.EvaluateInsertIntoBagOrHotbar(
                    CanonicalInventoryItemIds.FiredBrick, 0, 1, 1, 10.0f, false, false, emitDiagnosticLog: false, out _))
                {
                    sum += 1f;
                }
                if (MatterCrystalFilterPolicy.IsRawTerrainMatterOnlySilent((iter % 147) + 1))
                {
                    sum += 0.5f;
                }
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            if (sum < -1f) Assert.Fail();
            return after - before;
        }
    }
}
