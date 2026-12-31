#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Stratocraft.Contracts.Items;
using Stratocraft.Core.Constants;
using Stratocraft.Inventory.Data;
using Stratocraft.Inventory.Rendering;
using Stratocraft.Items;

namespace Stratocraft.StandaloneCoreTests
{
    /// <summary>
    /// BOLUM F — ItemVisualCatalogRegistry tek kaynak parite, 61 eksik hotbar yuvasi,
    /// 17 hazir .glb baglantisi ve 21 ArchitecturalBlock dusus korumasi testleri.
    /// </summary>
    [TestFixture]
    public sealed class ItemVisualCatalogParityTests
    {
        private static readonly HashSet<int> RemovedKitIds = new() { 31, 90, 91 };

        private static string ResolveRepoRoot()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8; i++)
            {
                if (Directory.Exists(Path.Combine(dir, "Assets", "Art", "Generated")))
                {
                    return dir;
                }
                DirectoryInfo? parent = Directory.GetParent(dir);
                if (parent == null) break;
                dir = parent.FullName;
            }
            Assert.Fail("Repo koku (Assets/Art/Generated) bulunamadi.");
            return string.Empty;
        }

        [Test]
        public void AllItems_1To147_HaveValidCatalogMetadata_AndNonZeroHolsterSlot()
        {
            for (int id = MasterItemRegistry.MinItemKindId; id <= MasterItemRegistry.MaxItemKindId; id++)
            {
                bool found = MasterItemRegistry.TryGet(id, out MasterItemDefinition entry);
                Assert.That(found, Is.True, $"ItemKindId={id} katalogda eksik.");
                Assert.That(entry.CanonicalKey, Is.Not.Null.And.Not.Empty, $"ItemKindId={id} CanonicalKey bos.");
                Assert.That(entry.HolsterSlot, Is.GreaterThan((byte)0), $"ItemKindId={id} ({entry.CanonicalKey}) HolsterSlot 0 olamaz.");
                Assert.That(entry.HandMaxMeters, Is.GreaterThan(0f), $"ItemKindId={id} HandMaxMeters pozitif olmali.");
                Assert.That(entry.WorldScaleMultiplier, Is.GreaterThan(0f), $"ItemKindId={id} WorldScaleMultiplier pozitif olmali.");

                if (RemovedKitIds.Contains(id))
                {
                    Assert.That(entry.VisualPolicy, Is.EqualTo(ItemVisualPolicy.RemovedKit),
                        $"Kaldirilmis kit #{id} RemovedKit politikasina sahip olmali.");
                }
                else
                {
                    Assert.That(entry.VisualPolicy, Is.Not.EqualTo(ItemVisualPolicy.RemovedKit),
                        $"Aktif esya #{id} ({entry.CanonicalKey}) RemovedKit olarak isaretlenemez.");
                }
            }
        }

        [Test]
        public void NonBlockItems_NeverUseArchitecturalBlockFallback()
        {
            for (int id = MasterItemRegistry.MinItemKindId; id <= MasterItemRegistry.MaxItemKindId; id++)
            {
                ref readonly MasterItemDefinition entry = ref MasterItemRegistry.GetByRawId((ushort)id);
                if (id == (int)InventoryItemKind.VoxelBlock)
                {
                    Assert.That(entry.VisualPolicy, Is.EqualTo(ItemVisualPolicy.VoxelBlockCube));
                    Assert.That(entry.FallbackArchetypeId, Is.EqualTo((byte)0));
                    continue;
                }

                Assert.That(entry.FallbackArchetypeId == 0, Is.False,
                    $"Esya #{id} ({entry.CanonicalKey}) ArchitecturalBlock (duz tas kup) fallback'i kullanamaz!");
                Assert.That(entry.VisualPolicy, Is.Not.EqualTo(ItemVisualPolicy.VoxelBlockCube));
            }
        }

        [Test]
        public void AllCatalogGlbEntries_ExistOnDisk_ViaRelativePaths()
        {
            string repoRoot = ResolveRepoRoot();
            int glbCount = 0;

            for (int id = MasterItemRegistry.MinItemKindId; id <= MasterItemRegistry.MaxItemKindId; id++)
            {
                ref readonly MasterItemDefinition entry = ref MasterItemRegistry.GetByRawId((ushort)id);
                if (!entry.HasGlb) continue;

                glbCount++;
                string relPath = MasterItemRegistry.ResolveRelativeGlbPath(in entry);
                Assert.That(relPath, Does.Not.Contain(":\\"), "Mutlak yol yasak.");
                string fullPath = Path.Combine(repoRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                Assert.That(File.Exists(fullPath), Is.True,
                    $"Esya #{id} ({entry.CanonicalKey}) icin GLB diskte bulunamadi: {relPath}");
            }

            Assert.That(glbCount, Is.GreaterThanOrEqualTo(50),
                $"En az 50 GLB bagli esya bekleniyordu, bulunan: {glbCount}.");
        }

        [Test]
        public void NewlyConnected17ReadyGlbs_ResolveToExactUniqueAssetsOnDisk()
        {
            string repoRoot = ResolveRepoRoot();
            (int Id, string ExpectedFile)[] expected =
            {
                (76,  "IronHingeHardware.glb"),
                (93,  "item_tool_shovel_spade.glb"),
                (103, "mod_wooden_arch_centering_2m.glb"),
                (104, "mod_sliding_earth_formwork_2m.glb"),
                (122, "BeltedWorkLantern.glb"),
                (123, "TripodSiteFloodlight.glb"),
                (130, "IronScrewJackProp.glb"),
                (132, "LogAndSteelCart.glb"),
                (133, "SiteTarpaulinShed.glb"),
                (134, "StrawShippingCrate.glb"),
                (135, "HandQuernStone.glb"),
                (136, "ConcreteMixingTrough.glb"),
                (137, "MortarSlakingTrough.glb"),
                (138, "SiteBrazier.glb"),
                (139, "WaterwheelAssembly.glb"),
                (140, "MechanicalAutoBellows.glb"),
                (141, "ContinuousPaddleMixer.glb")
            };

            foreach (var (id, expectedFile) in expected)
            {
                bool ok = MasterItemRegistry.TryResolveItemGlb(
                    id, 0, out string glbFile, out string subfolder, out byte tplMat, out _, out _);
                Assert.That(ok, Is.True, $"Hazir GLB esya #{id} cozumlenemedi.");
                Assert.That(glbFile, Is.EqualTo(expectedFile), $"Esya #{id} yanlis GLB'ye bagli.");
                Assert.That(tplMat, Is.EqualTo(0),
                    $"Ozel cok-malzemeli GLB (#{id}) Color32 verisini bozmamak icin templatePrimaryMatId=0 olmali.");

                string diskPath = Path.Combine(
                    repoRoot, "Assets", "Art", "Generated", subfolder, glbFile);
                Assert.That(File.Exists(diskPath), Is.True, $"GLB diskte yok: {subfolder}/{glbFile}");

                bool viaFactory = PhysicalItemMeshFactory.TryResolveItemKindGlbInfo(
                    id, 0, out string factoryFile, out _, out _, out _);
                Assert.That(viaFactory, Is.True);
                Assert.That(factoryFile, Is.EqualTo(expectedFile));
            }

            Assert.That(PhysicalItemMeshFactory.TryResolveCatalogItemGlbInfo(
                PhysicalItemArchetype.WoodenArchCenteringItem, out string archGlb, out _), Is.True);
            Assert.That(archGlb, Is.EqualTo("mod_wooden_arch_centering_2m.glb"));

            Assert.That(PhysicalItemMeshFactory.TryResolveCatalogItemGlbInfo(
                PhysicalItemArchetype.SlidingEarthFormworkItem, out string slideGlb, out _), Is.True);
            Assert.That(slideGlb, Is.EqualTo("mod_sliding_earth_formwork_2m.glb"));
        }

        [Test]
        public void FormerlyNone20DropItems_ResolveToRealDiskGlbs()
        {
            string repoRoot = ResolveRepoRoot();
            int[] formerlyNoneIds = { 1, 2, 3, 4, 5, 13, 14, 15, 16, 17, 18, 19, 22, 23, 24, 25, 59, 60, 61, 62 };

            foreach (int id in formerlyNoneIds)
            {
                bool ok = MasterItemRegistry.TryResolveItemGlb(
                    id, 0, out string glbFile, out string subfolder, out _, out _, out _);
                Assert.That(ok, Is.True, $"Eski None esya #{id} gercek GLB'ye bagli olmali.");
                string fullPath = Path.Combine(repoRoot, "Assets", "Art", "Generated", subfolder, glbFile);
                Assert.That(File.Exists(fullPath), Is.True, $"GLB diskte yok: {subfolder}/{glbFile}");
            }
        }

        [Test]
        public void SubIdVariants_ResolveCorrectGlbs_AndTemperatures()
        {
            string repoRoot = ResolveRepoRoot();

            Assert.That(MasterItemRegistry.TryResolveItemGlb(1, 1, out string knife, out _, out _, out _, out _), Is.True);
            Assert.That(knife, Is.EqualTo("item_tool_primitive_knife.glb"));

            Assert.That(MasterItemRegistry.TryResolveItemGlb(3, 1, out string primAxe, out _, out _, out _, out _), Is.True);
            Assert.That(primAxe, Is.EqualTo("item_tool_primitive_axe.glb"));

            // Ilkel tas kazma prosedurel KnapMask64 kullanir
            Assert.That(MasterItemRegistry.TryResolveItemGlb(2, 1, out _, out _, out _, out _, out _), Is.False);

            // Lav matarasi sicaklik tasir
            Assert.That(MasterItemRegistry.TryResolveItemGlb(5, 2, out string lavaFlask, out _, out _, out byte lavaMat, out byte lavaTemp), Is.True);
            Assert.That(lavaFlask, Is.EqualTo("item_fluid_flask.glb"));
            Assert.That(lavaMat, Is.EqualTo(MaterialIdCatalog.MagmaBlock));
            Assert.That(lavaTemp, Is.GreaterThanOrEqualTo(200));

            // Tum 4 zirh bolgesi x 3 katman diskte mevcut
            byte[] tiers = { 1, 2, 4 };
            for (int id = 13; id <= 16; id++)
            {
                foreach (byte tier in tiers)
                {
                    Assert.That(MasterItemRegistry.TryResolveItemGlb(id, tier, out string armGlb, out string sub, out _, out _, out _), Is.True);
                    string p = Path.Combine(repoRoot, "Assets", "Art", "Generated", sub, armGlb);
                    Assert.That(File.Exists(p), Is.True, $"Zirh GLB diskte yok: {sub}/{armGlb}");
                }
            }

            // 4 Dovus stili parsomeni farkli muhur malzemesi kullanir
            var scrollMats = new HashSet<byte>();
            for (byte s = 0; s < 4; s++)
            {
                Assert.That(MasterItemRegistry.TryResolveItemGlb(62, s, out string scr, out _, out _, out byte mat, out _), Is.True);
                Assert.That(scr, Is.EqualTo("item_martial_scroll.glb"));
                scrollMats.Add(mat);
            }
            Assert.That(scrollMats.Count, Is.EqualTo(4));
        }

        [Test]
        public void HolsterController_HandlesAllMissing61Items_AndHasDefaultBranch()
        {
            string repoRoot = ResolveRepoRoot();
            string holsterPath = Path.Combine(
                repoRoot, "Assets", "_Stratocraft", "Character", "Stage1HolsterAndBackpackController.cs");
            string src = File.ReadAllText(holsterPath);

            int start = src.IndexOf("public void ApplySelectedInventoryHotbarSlot(", StringComparison.Ordinal);
            int end = src.IndexOf("public void NotifyPlayerDamaged(", start, StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThan(0));
            Assert.That(end, Is.GreaterThan(start));

            string methodBody = src.Substring(start, end - start);
            Assert.That(methodBody, Does.Contain("default:"),
                "ApplySelectedInventoryHotbarSlot icinde guvenli default: dali bulunmali.");
            Assert.That(methodBody, Does.Contain("ItemVisualCatalogRegistry.ResolveHolsterSlot"),
                "ApplySelectedInventoryHotbarSlot default: dali ItemVisualCatalogRegistry kullanmali.");

            int removedIdx = methodBody.IndexOf("case InventoryItemKind.PlaceableStoneKiln:", StringComparison.Ordinal);
            Assert.That(removedIdx, Is.GreaterThanOrEqualTo(0));
            string removedBlock = methodBody.Substring(removedIdx, Math.Min(500, methodBody.Length - removedIdx));
            Assert.That(removedBlock, Does.Contain("case InventoryItemKind.StairKit:"));
            Assert.That(removedBlock, Does.Contain("case InventoryItemKind.FireplaceChimneyKit:"));
            Assert.That(removedBlock, Does.Contain("HolsterSlotRemovedKit"));
            Assert.That(methodBody.IndexOf("case InventoryItemKind.StairKit:", StringComparison.Ordinal),
                Is.GreaterThanOrEqualTo(removedIdx),
                "StairKit (90) kaldirilmis kit dalinda olmali (ActiveHolsterSlot=7 degil).");
            Assert.That(methodBody.IndexOf("case InventoryItemKind.FireplaceChimneyKit:", StringComparison.Ordinal),
                Is.GreaterThanOrEqualTo(removedIdx),
                "FireplaceChimneyKit (91) kaldirilmis kit dalinda olmali (ActiveHolsterSlot=7 degil).");

            int[] formerlyMissing61 =
            {
                50, 51, 52, 53, 54, 55, 56, 57, 58, 67, 72, 73, 74, 75, 76, 77, 79, 98,
                100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115,
                119, 120, 121, 122, 123, 124, 125, 126, 127, 128, 129, 130,
                133, 134, 135, 136, 137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147
            };
            Assert.That(formerlyMissing61.Length, Is.EqualTo(61));
            foreach (int id in formerlyMissing61)
            {
                ref readonly MasterItemDefinition entry = ref MasterItemRegistry.GetByRawId((ushort)id);
                Assert.That(methodBody, Does.Contain($"case InventoryItemKind.{entry.CanonicalKey}:"),
                    $"ApplySelectedInventoryHotbarSlot icinde eksik case: #{id} {entry.CanonicalKey}");
            }
        }
    }
}
