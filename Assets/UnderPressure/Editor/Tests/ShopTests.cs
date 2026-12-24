using System.Collections.Generic;
using NUnit.Framework;

namespace UnderPressure.Tests
{
    /// <summary>The item table, prices and levels, and the workbench's recipes ("any" parts included).</summary>
    public class ShopTests
    {
        [SetUp] public void SetUp() => TestConfig.Use();
        [TearDown] public void TearDown() => TestConfig.Restore();

        // ---------------------------------------------------------------- the item table

        [Test]
        public void EveryItem_HasAUniqueIdAndAtLeastOneLevel()
        {
            var ids = new HashSet<string>();
            foreach (var d in Items.All)
            {
                Assert.That(string.IsNullOrEmpty(d.id), Is.False, d.name);
                Assert.That(ids.Add(d.id), Is.True, "duplicate id " + d.id);
                Assert.That(d.levels.Count, Is.GreaterThan(0), d.id + " has no levels");
            }
        }

        [Test]
        public void TheAsset_HasEveryDefaultItem()
        {
            var asset = UnityEngine.Resources.Load<ItemTable>(ItemTable.ResourcePath);
            Assert.That(asset, Is.Not.Null, "Resources/ItemTable.asset is missing");
            foreach (var d in ItemTable.Defaults().items)
                Assert.That(asset.items.Exists(x => x.id == d.id), Is.True, d.id + " isn't in the saved table (Under Pressure → Create Item Table)");
        }

        [Test]
        public void Backpack_TenLevels_OnePiecePerLevel_PricesTimesFive()
        {
            var d = Items.Get(Items.Backpack);
            Assert.That(d.MaxLevel, Is.EqualTo(10));
            for (int lvl = 1; lvl <= 10; lvl++)
            {
                Assert.That(Items.StatAt(Items.Backpack, ItemStats.Pieces, lvl), Is.EqualTo(lvl));
                if (lvl > 1) Assert.That(d.Row(lvl).price, Is.EqualTo(d.Row(lvl - 1).price * 5));
            }
        }

        [Test]
        public void NextPrice_FollowsTheLevelRows()
        {
            var d = Items.Get(Items.Backpack);
            Assert.That(Items.NextPrice(Items.Backpack), Is.EqualTo(d.Row(1).price));
            UnityEngine.PlayerPrefs.SetInt("up_own_" + Items.Backpack, 3);
            Assert.That(Items.NextPrice(Items.Backpack), Is.EqualTo(d.Row(4).price));
            Assert.That(Backpacks.Capacity, Is.EqualTo(3));
        }

        [Test]
        public void Consumables_AlwaysCostTheirOneRow()
        {
            var d = Items.Get(Items.FilterPiece);
            Assert.That(d.consumable, Is.True);
            Assert.That(Items.NextPrice(Items.FilterPiece), Is.EqualTo(d.Row(1).price));
        }

        [Test]
        public void Stats_AreZeroUntilBought()
        {
            Assert.That(Items.Luck, Is.EqualTo(0f));
            UnityEngine.PlayerPrefs.SetInt("up_own_" + Items.PirateFoot, 1);
            Assert.That(Items.Luck, Is.GreaterThan(0f));
        }

        [Test]
        public void BenchUpgrades_StayOutOfTheInventory()
        {
            UnityEngine.PlayerPrefs.SetInt("up_own_" + Items.BenchSpeed, 1);
            foreach (var d in Items.Owned(0)) Assert.That(d.workbench, Is.False, d.id);
        }

        [Test]
        public void Bench_UsesTheConfigBaseline_UntilUpgraded()
        {
            Assert.That(Bench.InputSlots, Is.EqualTo(Game.Config.workbenchInputSlots));
            UnityEngine.PlayerPrefs.SetInt("up_own_" + Items.BenchInput, 1);
            Assert.That(Bench.InputSlots, Is.EqualTo((int)Items.StatAt(Items.BenchInput, ItemStats.InputSlots, 1)));
        }

        // ---------------------------------------------------------------- recipes

        static Dictionary<PipeType, int> Have(int straights, int corners, int crosses = 0, int filters = 0) =>
            new Dictionary<PipeType, int> { [PipeType.Straight] = straights, [PipeType.Corner] = corners, [PipeType.Cross] = crosses, [PipeType.Filter] = filters };

        static List<RecipeIngredient> Parts(params (PipeType? piece, int count)[] parts)
        {
            var l = new List<RecipeIngredient>();
            foreach (var (p, c) in parts) l.Add(new RecipeIngredient { any = p == null, piece = p ?? PipeType.Straight, count = c });
            return l;
        }

        [Test]
        public void Use_TakesNamedPiecesFirst_ThenAnyFromWhatsLeft()
        {
            // 1 corner + 3 any, from 3 straights and 2 corners: the corner first, then the commonest (straights)
            var used = Recipes.Use(Parts((PipeType.Corner, 1), (null, 3)), Have(3, 2));
            Assert.That(used, Is.Not.Null);
            Assert.That(used[PipeType.Corner], Is.EqualTo(1));
            Assert.That(used[PipeType.Straight], Is.EqualTo(3));
        }

        [Test]
        public void Use_AnyNeverEatsANamedPiece()
        {
            // 2 corners + 2 any, from 2 corners and 1 straight: not enough (any can't take the corners the recipe names)
            Assert.That(Recipes.Use(Parts((PipeType.Corner, 2), (null, 2)), Have(1, 2)), Is.Null);
        }

        [Test]
        public void Use_AnyTakesSpecialPieces_OnlyAfterStandardOnes()
        {
            // 2 any, from 1 straight and 5 filters: the straight first, then one filter
            var used = Recipes.Use(Parts((null, 2)), Have(1, 0, 0, 5));
            Assert.That(used, Is.Not.Null, "any piece counts as 'any'");
            Assert.That(used[PipeType.Straight], Is.EqualTo(1));
            Assert.That(used[PipeType.Filter], Is.EqualTo(1));
            // 2 any, from 2 straights and 5 filters: no filter touched
            used = Recipes.Use(Parts((null, 2)), Have(2, 0, 0, 5));
            Assert.That(used.ContainsKey(PipeType.Filter), Is.False, "standard pieces go first");
        }

        [Test]
        public void Use_NotEnough_IsNull() => Assert.That(Recipes.Use(Parts((PipeType.Straight, 2), (PipeType.Corner, 1)), Have(2, 0)), Is.Null);

        [Test]
        public void TheStartingCross_IsKnown_AndNeedsTwoStraightsAndACorner()
        {
            var r = Recipes.Get("cross_2s1c");
            Assert.That(r, Is.Not.Null);
            Assert.That(Recipes.Known(r), Is.True);
            Assert.That(Recipes.HasIngredients(r, Have(2, 1)), Is.True);
            Assert.That(Recipes.HasIngredients(r, Have(1, 1)), Is.False);
        }

        [Test]
        public void Recipes_HaveUniqueIds_AndIngredients()
        {
            var ids = new HashSet<string>();
            foreach (var r in Recipes.All)
            {
                Assert.That(ids.Add(r.id), Is.True, "duplicate recipe id " + r.id);
                Assert.That(r.ingredients.Count, Is.GreaterThan(0), r.id);
            }
        }

        [Test]
        public void AmaZing_SellsOnlyBootlegRecipes_RandomShopNeverDoes()
        {
            foreach (var r in Recipes.All)
            {
                if (r.soldAt == BlueprintShop.AmaZing) Assert.That(r.craft, Is.EqualTo(Craft.Bootleg), r.id);
                if (r.soldAt == BlueprintShop.RandomShop && !r.known) Assert.That(r.craft, Is.Not.EqualTo(Craft.Bootleg), r.id);
            }
        }
    }
}
