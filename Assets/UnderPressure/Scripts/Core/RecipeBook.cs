using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>So many of one kind of piece, as part of a recipe (or of a bench upgrade). 'any' = any piece at all,
    /// used for parts (standard pieces are used up before special ones).</summary>
    [Serializable]
    public class RecipeIngredient
    {
        [Tooltip("Any piece will do, special ones included (standard pieces are used first). 'piece' is ignored.")]
        public bool any;
        public PipeType piece = PipeType.Straight;
        [Min(1)] public int count = 1;
    }

    /// <summary>Where a blueprint can be bought.</summary>
    public enum BlueprintShop { AmaZing, RandomShop }

    /// <summary>
    /// One way to make a pipe at the workbench: these pieces in, one piece out. The book is many-to-many: two recipes
    /// can take the same pieces and make different things (you pick which at the bench), and a piece can have several
    /// recipes. Each recipe is a blueprint: known from the start, or found in the shop (from a minimum chamber on).
    /// </summary>
    [Serializable]
    public class Recipe
    {
        [Tooltip("Saved when its blueprint is found (up_bp_<id>): don't rename.")]
        public string id;
        [Tooltip("Shown on the bench's selector and on the blueprint.")]
        public string name;
        public PipeType output = PipeType.Cross;
        public List<RecipeIngredient> ingredients = new List<RecipeIngredient>();
        [Tooltip("Seconds of work at the bench to make one, before any speed upgrades.")]
        public float buildSeconds = 4f;
        [Tooltip("How the pieces it makes look (cosmetic only): Bootleg = rigged together, Handmade = you can tell, Artisan = premium.")]
        public Craft craft = Craft.Handmade;

        [Header("Blueprint")]
        [Tooltip("Known from the start (the bench can make it without finding the blueprint).")]
        public bool known;
        [Tooltip("The shop only offers this blueprint from this chamber on.")]
        public int foundFromChamber = 1;
        [Tooltip("What the blueprint costs in the shop.")]
        public long blueprintPrice = 1000;
        [Tooltip("Ama Zing! (next to the workbench) sells only the worst recipe for each piece; the good ones are random-shop finds.")]
        public BlueprintShop soldAt = BlueprintShop.RandomShop;

        public string IngredientText() => Recipes.IngredientText(ingredients);
    }

    /// <summary>
    /// The workbench's recipe book (Resources/RecipeBook.asset, Under Pressure → Create Recipe Book), like a mod's
    /// crafting recipes: add a recipe to add a way to make something. Recipes the asset doesn't have yet come from the
    /// code defaults below.
    /// </summary>
    [CreateAssetMenu(menuName = "Under Pressure/Recipe Book", fileName = "RecipeBook")]
    public class RecipeBook : ScriptableObject
    {
        public List<Recipe> recipes = new List<Recipe>();

        public const string ResourcePath = "RecipeBook";
        static RecipeBook loaded;

        public static RecipeBook Current
        {
            get
            {
                if (loaded != null) return loaded;
                var asset = Resources.Load<RecipeBook>(ResourcePath);
                loaded = asset != null ? asset : Defaults();
                FillMissing(loaded);
                return loaded;
            }
        }

        public static void ClearCache() => loaded = null;

        /// <summary>Add any default recipe the book doesn't have (in memory; save from the Inspector to keep them).</summary>
        public static void FillMissing(RecipeBook b)
        {
            if (b.recipes == null) b.recipes = new List<Recipe>();
            foreach (var r in Defaults().recipes)
                if (!b.recipes.Exists(x => x != null && x.id == r.id)) b.recipes.Add(r);
        }

        static Recipe Make(string id, string name, PipeType output, float seconds, bool known, int fromChamber, long price, BlueprintShop shop, params (PipeType? piece, int count)[] parts)
        {
            // the worse the recipe, the worse it looks: Ama Zing! Basics are bootleg, the starter handmade, random-shop finds artisan
            var craft = shop == BlueprintShop.AmaZing ? Craft.Bootleg : known ? Craft.Handmade : Craft.Artisan;
            var r = new Recipe { id = id, name = name, output = output, buildSeconds = seconds, known = known, foundFromChamber = fromChamber, blueprintPrice = price, soldAt = shop, craft = craft };
            foreach (var (p, c) in parts) r.ingredients.Add(new RecipeIngredient { any = p == null, piece = p ?? PipeType.Straight, count = c });
            return r;
        }

        const PipeType S = PipeType.Straight, C = PipeType.Corner, X = PipeType.Cross;
        static readonly PipeType? Any = null;

        /// <summary>The recipes the game ships with. (The corner cross and double-loop cross recipes wait for their pieces.)</summary>
        public static RecipeBook Defaults()
        {
            var b = CreateInstance<RecipeBook>();
            b.name = "RecipeBook (defaults)";
            b.hideFlags = HideFlags.DontSave;
            b.recipes = new List<Recipe>
            {
                // the bench's starting recipe
                Make("cross_2s1c", "CROSS", X, 6f, true, 0, 0, BlueprintShop.RandomShop, (S, 2), (C, 1)),
                // Ama Zing! Basics: the worst way to make each standard piece (4 pieces in, mostly for parts)
                Make("basic_straight", "STRAIGHT (AMA ZING! BASICS)", S, 6f, false, 1, 400, BlueprintShop.AmaZing, (C, 2), (Any, 2)),
                Make("basic_corner", "CORNER (AMA ZING! BASICS)", C, 6f, false, 1, 400, BlueprintShop.AmaZing, (S, 2), (Any, 2)),
                Make("basic_cross", "CROSS (AMA ZING! BASICS)", X, 8f, false, 1, 600, BlueprintShop.AmaZing, (C, 1), (Any, 3)),
                // the bootleg way to PEX: four of anything, so it needs the bench's INPUT TRAY first (it starts with 3 slots)
                Make("basic_pex", "PEX (AMA ZING! BASICS)", PipeType.Pex, 10f, false, 7, 1500, BlueprintShop.AmaZing, (Any, 4)),
                // better ways to the same cross: random-shop finds
                Make("cross_2s", "CROSS (2 STRAIGHTS)", X, 4f, false, 2, 1500, BlueprintShop.RandomShop, (S, 2)),
                Make("cross_1s1c", "CROSS (CORNER BRIDGE)", X, 4f, false, 3, 2000, BlueprintShop.RandomShop, (S, 1), (C, 1)),
            };
            return b;
        }
    }

    /// <summary>Which blueprints the team has found (saved), and what the bench can make from what's on it.</summary>
    public static class Recipes
    {
        static string Key(string id) => "up_bp_" + id;

        public static List<Recipe> All => RecipeBook.Current.recipes;

        public static Recipe Get(string id) => All.Find(r => r != null && r.id == id);

        /// <summary>Can the team make this at the bench? (Known from the start, or its blueprint was found.)</summary>
        public static bool Known(Recipe r) => r != null && (r.known || PlayerPrefs.GetInt(Key(r.id), 0) == 1 || (Game.Config != null && Game.Config.testOwnAllItems));

        /// <summary>The team found (bought) this blueprint.</summary>
        public static void Learn(string id) { PlayerPrefs.SetInt(Key(id), 1); PlayerPrefs.Save(); }

        /// <summary>Every recipe the team can make, in book order.</summary>
        public static List<Recipe> KnownRecipes() => All.FindAll(Known);

        /// <summary>Every known way to make this piece.</summary>
        public static List<Recipe> WaysToMake(PipeType output) => All.FindAll(r => Known(r) && r.output == output);

        /// <summary>Blueprints the random shop may offer in this chamber (not found yet, and deep enough).</summary>
        public static List<Recipe> FindableIn(int chamber) => All.FindAll(r => r != null && r.soldAt == BlueprintShop.RandomShop && !Known(r) && chamber >= r.foundFromChamber);

        /// <summary>Straight, corner or cross: what 'any' ingredients use up before touching a special piece.</summary>
        public static bool IsStandard(PipeType t) => t == PipeType.Straight || t == PipeType.Corner || t == PipeType.Cross;

        /// <summary>
        /// Which pieces (counts by kind) a list of ingredients would use from 'have', or null if it can't be made.
        /// Named pieces are taken first; 'any' then takes whatever is left: standard pieces first (the commonest first),
        /// then special ones, so it never eats a piece a named ingredient needed, and a filter only goes for parts
        /// when nothing plainer is there.
        /// </summary>
        public static Dictionary<PipeType, int> Use(List<RecipeIngredient> ingredients, IDictionary<PipeType, int> have)
        {
            if (ingredients == null) return null;
            var left = new Dictionary<PipeType, int>();
            foreach (var kv in have) left[kv.Key] = kv.Value;
            var used = new Dictionary<PipeType, int>();
            int anyCount = 0;
            foreach (var i in ingredients)
            {
                if (i == null) continue;
                int n = Mathf.Max(1, i.count);
                if (i.any) { anyCount += n; continue; }
                left.TryGetValue(i.piece, out int got);
                if (got < n) return null;
                left[i.piece] = got - n;
                used.TryGetValue(i.piece, out int u);
                used[i.piece] = u + n;
            }
            while (anyCount > 0)
            {
                PipeType best = PipeType.Straight; int most = 0;
                foreach (var kv in left) if (IsStandard(kv.Key) && kv.Value > most) { best = kv.Key; most = kv.Value; }
                if (most <= 0) foreach (var kv in left) if (kv.Value > most) { best = kv.Key; most = kv.Value; }
                if (most <= 0) return null;
                left[best] = most - 1;
                used.TryGetValue(best, out int u);
                used[best] = u + 1;
                anyCount--;
            }
            return used;
        }

        /// <summary>Do these pieces (counts by kind) cover the recipe?</summary>
        public static bool HasIngredients(Recipe r, IDictionary<PipeType, int> have) => r != null && Use(r.ingredients, have) != null;

        /// <summary>Known recipes these pieces can make right now (several may share the same ingredients).</summary>
        public static List<Recipe> Makeable(IDictionary<PipeType, int> have) => KnownRecipes().FindAll(r => HasIngredients(r, have));

        /// <summary>Blueprints Ama Zing! offers in this chamber (not found yet, deep enough).</summary>
        public static List<Recipe> AmaZingStock(int chamber) => All.FindAll(r => r != null && r.soldAt == BlueprintShop.AmaZing && !Known(r) && chamber >= r.foundFromChamber);

        /// <summary>"2 straights + 1 corner + 2 any".</summary>
        public static string IngredientText(List<RecipeIngredient> ingredients)
        {
            var parts = new List<string>();
            if (ingredients != null)
                foreach (var i in ingredients)
                    if (i != null) parts.Add(i.any ? $"{Mathf.Max(1, i.count)} any" : $"{Mathf.Max(1, i.count)} {PieceName(i.piece, Mathf.Max(1, i.count))}");
            return string.Join(" + ", parts);
        }

        /// <summary>Testing: forget every found blueprint.</summary>
        public static void ResetAll()
        {
            foreach (var r in All) if (r != null) PlayerPrefs.DeleteKey(Key(r.id));
            PlayerPrefs.Save();
        }

        public static string PieceName(PipeType t, int count)
        {
            string n = t switch
            {
                PipeType.Straight => "straight", PipeType.Corner => "corner", PipeType.Cross => "cross",
                PipeType.Filter => "filter", PipeType.Drain => "drain", PipeType.Merge => "merge", PipeType.Outlet => "outlet",
                PipeType.Pex => "PEX tube",
                _ => t.ToString().ToLowerInvariant(),
            };
            return count == 1 ? n : n + "s";
        }
    }

    /// <summary>The workbench's numbers right now: its upgrades' stats, or GameConfig's baseline before any are bought.</summary>
    public static class Bench
    {
        public static float BuildSpeed => Items.TeamOwns(Items.BenchSpeed) ? Mathf.Max(0.1f, Items.Stat(Items.BenchSpeed, ItemStats.BuildSpeed, 1f)) : 1f;
        public static int InputSlots => Items.TeamOwns(Items.BenchInput) ? Mathf.RoundToInt(Items.Stat(Items.BenchInput, ItemStats.InputSlots))
            : Game.Config != null ? Mathf.Max(1, Game.Config.workbenchInputSlots) : 3;
        public static int OutputSlots => Items.TeamOwns(Items.BenchOutput) ? Mathf.RoundToInt(Items.Stat(Items.BenchOutput, ItemStats.OutputSlots))
            : Game.Config != null ? Mathf.Max(1, Game.Config.workbenchOutputSlots) : 1;
        /// <summary>0 = manual, 1 = semi-auto, 2 = auto, 3 = dynamic-auto.</summary>
        public static int Automation => Mathf.RoundToInt(Items.Stat(Items.BenchAuto, ItemStats.Automation));
        /// <summary>Seconds a recipe takes at the bench's current speed.</summary>
        public static float SecondsFor(Recipe r) => r == null ? 0f : Mathf.Max(0.1f, r.buildSeconds) / BuildSpeed;
    }
}
