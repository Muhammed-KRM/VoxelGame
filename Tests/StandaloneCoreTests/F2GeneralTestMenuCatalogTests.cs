#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using Stratocraft.Character;

namespace Stratocraft.StandaloneCoreTests
{
    [TestFixture]
    public sealed class F2GeneralTestMenuCatalogTests
    {
        [Test]
        public void CategoriesAndScenarios_AreCompleteUniqueAndNonEmpty()
        {
            ReadOnlySpan<F2TestCategoryInfo> cats = F2GeneralTestMenuCatalog.Categories;
            Assert.That(cats.Length, Is.EqualTo(6));

            var catIds = new HashSet<F2TestCategoryId>();
            for (int i = 0; i < cats.Length; i++)
            {
                Assert.That(catIds.Add(cats[i].Id), Is.True, $"Duplicate category ID: {cats[i].Id}");
                Assert.That(cats[i].Label, Is.Not.Null.And.Not.Empty);
                Assert.That(cats[i].Subtitle, Is.Not.Null.And.Not.Empty);
                Assert.That(F2GeneralTestMenuCatalog.CountScenariosInCategory(cats[i].Id), Is.GreaterThan(0),
                    $"Category {cats[i].Id} must expose at least one test entry.");
            }

            ReadOnlySpan<F2TestScenarioEntry> all = F2GeneralTestMenuCatalog.AllScenarios;
            Assert.That(all.Length, Is.GreaterThanOrEqualTo(63));

            var seenIds = new HashSet<F2TestScenarioId>();
            for (int i = 0; i < all.Length; i++)
            {
                ref readonly F2TestScenarioEntry e = ref all[i];
                Assert.That(seenIds.Add(e.Id), Is.True, $"Duplicate scenario ID: {e.Id}");
                Assert.That(catIds.Contains(e.Category), Is.True);
                Assert.That(e.Badge, Is.Not.Null.And.Not.Empty);
                Assert.That(e.Title, Is.Not.Null.And.Not.Empty);
                Assert.That(e.Subtitle, Is.Not.Null.And.Not.Empty);
                Assert.That(e.HowToTestHint, Is.Not.Null.And.Not.Empty);
                Assert.That(F2GeneralTestMenuCatalog.TryGetScenario(e.Id, out F2TestScenarioEntry found), Is.True);
                Assert.That(found.Title, Is.EqualTo(e.Title));
            }
        }

        [Test]
        public void CopyScenariosForCategory_AndSearch_FilterProperly()
        {
            F2TestScenarioEntry[] buf = new F2TestScenarioEntry[F2GeneralTestMenuCatalog.MaxSearchResults];

            int u4Count = F2GeneralTestMenuCatalog.CopyScenariosForCategory(F2TestCategoryId.BrickAndKilnU4, buf);
            Assert.That(u4Count, Is.EqualTo(13));
            for (int i = 0; i < u4Count; i++)
            {
                Assert.That(buf[i].Category, Is.EqualTo(F2TestCategoryId.BrickAndKilnU4));
            }

            int palletMatches = F2GeneralTestMenuCatalog.CopySearchMatches("PalletSled", buf);
            Assert.That(palletMatches, Is.GreaterThanOrEqualTo(1));

            int doorMatches = F2GeneralTestMenuCatalog.CopySearchMatches("Meşe Kapı", buf);
            Assert.That(doorMatches, Is.GreaterThanOrEqualTo(1));

            Assert.That(F2GeneralTestMenuCatalog.CopySearchMatches("   ", buf), Is.EqualTo(0));
            Assert.That(F2GeneralTestMenuCatalog.CopySearchMatches("nonexistent_xyz_999", buf), Is.EqualTo(0));
        }

        [Test]
        public void ModalInputPolicy_GeneralTestMenuBlocksGameplayAndUnlocksCursor()
        {
            const ActiveModalFlags f = ActiveModalFlags.GeneralTestMenu;
            Assert.That(Stage1ModalInputPolicy.NeedsUnlockedCursor(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.AcceptsOnGuiMouseEvents(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksPlayerMovement(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksWorldHudOverlay(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksConsumablesAndHotkeys(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.BlocksGlobalHudHotkeys(f), Is.True);
            Assert.That(Stage1ModalInputPolicy.ShouldRelockCursorOnLeftClick(f), Is.False);
        }
    }
}
