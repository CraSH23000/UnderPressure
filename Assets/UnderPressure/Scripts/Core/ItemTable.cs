using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>One named number on an item level ("luck" 0.5, "pieces" 3).</summary>
    [Serializable]
    public class ItemStat
    {
        public string key;
        public float value;
    }

    /// <summary>
    /// One row of an item's level table: what that level is called, what it costs to reach it, and the item's stats
    /// once the team has it. A one-off item has one row; an upgradeable one (the backpack) has one per level. Stats are
    /// the values AT that level, not additions.
    /// </summary>
    [Serializable]
    public class ItemLevel
    {
        [Tooltip("Shown on the purchase banner and in the inventory details (the backpack's stage names). Blank = just the item's name.")]
        public string label;
        [Tooltip("What buying this level costs (for a consumable: the price of one).")]
        public long price;
        [Tooltip("Pieces this level also takes, brought to the workbench (special-pipe upgrades: money plus a couple of pipes). Empty = money only.")]
        public List<RecipeIngredient> ingredients = new List<RecipeIngredient>();
        public List<ItemStat> stats = new List<ItemStat>();

        public bool Has(string key) => stats != null && stats.Exists(s => s != null && s.key == key);

        public float Get(string key, float fallback = 0f)
        {
            if (stats != null)
                foreach (var s in stats)
                    if (s != null && s.key == key) return s.value;
            return fallback;
        }

        public void Set(string key, float value)
        {
            if (stats == null) stats = new List<ItemStat>();
            foreach (var s in stats)
                if (s != null && s.key == key) { s.value = value; return; }
            stats.Add(new ItemStat { key = key, value = value });
        }

        public ItemLevel Copy()
        {
            var l = new ItemLevel { label = label, price = price };
            if (stats != null) foreach (var s in stats) if (s != null) l.stats.Add(new ItemStat { key = s.key, value = s.value });
            if (ingredients != null) foreach (var i in ingredients) if (i != null) l.ingredients.Add(new RecipeIngredient { any = i.any, piece = i.piece, count = i.count });
            return l;
        }
    }

    /// <summary>The stat names the game reads (the keys in the item table's level rows).</summary>
    public static class ItemStats
    {
        public const string Pieces = "pieces";            // backpack: spare pieces carried
        public const string MoneyBonus = "money bonus";   // Count Ant: +this of everything earned (0.1 = +10%)
        public const string Luck = "luck";                // pirate's foot: lucky-break chances × (1 + this)
        public const string Charges = "charges";          // bottle, serum: uses per fill
        public const string BuffSeconds = "buff seconds"; // bottle: how long a sip lasts
        public const string Speed = "speed";              // bottle: walking speed × this during a sip
        public const string Dashes = "dashes";            // bottle: dashes in a row during a sip
        public const string CrossBoost = "cross boost";   // Crossing Sign: this much more often (0.25 = +25%)
        public const string BuildSpeed = "build speed";   // workbench: builds go this many times as fast
        public const string InputSlots = "input slots";   // workbench: pieces its input end holds
        public const string OutputSlots = "output slots"; // workbench: finished pieces its output end holds
        public const string Automation = "automation";    // workbench: 1 = semi-auto, 2 = auto, 3 = dynamic-auto
        public const string PayBonus = "pay bonus";       // filter tune-up: filtered streams pay this much more (0.25 = +25%)
        public const string RateBonus = "rate bonus";     // outlet tune-up: pays this much more, charges this much less
        public const string AutoMix = "auto mix";         // merge tune-up: 1 = a mix changes every stream out of the merge at once
    }

    /// <summary>
    /// Every shop item in one place: its text, where it's sold, and its level table (price and stats per level).
    /// Lives at Resources/ItemTable.asset (Under Pressure → Create Item Table). Items the asset doesn't have yet, and
    /// items with no level rows, come from the code defaults below, so new items show up without editing the asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Under Pressure/Item Table", fileName = "ItemTable")]
    public class ItemTable : ScriptableObject
    {
        public List<ItemDef> items = new List<ItemDef>();

        public const string ResourcePath = "ItemTable";

        static ItemTable loaded;

        /// <summary>The table in use: the asset (with any missing items filled in from the defaults), or the defaults.</summary>
        public static ItemTable Current
        {
            get
            {
                if (loaded != null) return loaded;
                var asset = Resources.Load<ItemTable>(ResourcePath);
                loaded = asset != null ? asset : Defaults();
                FillMissing(loaded);
                return loaded;
            }
        }

        /// <summary>Forget the loaded table (domain reload is off: Game.Clear calls this).</summary>
        public static void ClearCache() => loaded = null;

        /// <summary>Add any default item the table doesn't list, and default rows for any item without levels.
        /// (In memory only: save the asset from its Inspector to keep them.)</summary>
        public static void FillMissing(ItemTable t)
        {
            if (t.items == null) t.items = new List<ItemDef>();
            var defaults = Defaults();
            foreach (var d in defaults.items)
            {
                var have = t.items.Find(x => x != null && x.id == d.id);
                if (have == null) t.items.Add(d);
                else if (have.levels == null || have.levels.Count == 0) have.levels = d.levels;
            }
        }

        static ItemLevel Row(long price, string label = null, params (string key, float value)[] stats)
        {
            var l = new ItemLevel { price = price, label = label ?? "" };
            foreach (var (k, v) in stats) l.stats.Add(new ItemStat { key = k, value = v });
            return l;
        }

        /// <summary>A level that also takes pieces (null piece = any piece).</summary>
        static ItemLevel Upgrade(ItemLevel row, params (PipeType? piece, int count)[] parts)
        {
            foreach (var (p, c) in parts) row.ingredients.Add(new RecipeIngredient { any = p == null, piece = p ?? PipeType.Straight, count = c });
            return row;
        }

        /// <summary>The code defaults: the values the game shipped with (the GameConfig asset's, before the table).</summary>
        public static ItemTable Defaults()
        {
            var t = CreateInstance<ItemTable>();
            t.name = "ItemTable (defaults)";
            t.hideFlags = HideFlags.DontSave;

            // the backpack: 10 levels, each 5× the last, one more spare piece per level
            string[] stages =
            {
                "BACKPACK", "FANNY PACK ATTACHMENT", "HOVER RIG", "TALLER BEAM", "TWIN EMITTERS",
                "SAFETY TRIM", "STABILIZER FINS", "OVERCLOCKED BEAM", "EXPERIMENTAL FIELD", "HALO TOWER",
            };
            var pack = new List<ItemLevel>();
            double price = 500;
            for (int i = 0; i < stages.Length; i++, price *= 5) pack.Add(Row((long)price, stages[i], (ItemStats.Pieces, i + 1)));

            t.items = new List<ItemDef>
            {
                new ItemDef
                {
                    id = Items.Backpack, name = "BACKPACK", active = true, icon = "item_backpack",
                    description = "Carry spare pieces on your back. Only its button uses it: stow the piece in your hands, swap it for the top piece when the pack is full, or take the top one out with empty hands.",
                    chamber = 0, signText = "PACKS", signColor = new Color(0.95f, 0.55f, 0.15f),
                    levels = pack,
                },
                new ItemDef
                {
                    id = Items.CountAnt, name = "A COUNT ANT", active = false, passiveLabel = "ALWAYS ON", icon = "item_ant",
                    description = "A tiny accountant. Every dollar the team earns comes in a little higher.",
                    chamber = 0, signText = "ANT", signColor = new Color(0.6f, 0.4f, 0.95f),
                    levels = { Row(1500, null, (ItemStats.MoneyBonus, 0.1f)) },
                },
                new ItemDef
                {
                    id = Items.PirateFoot, name = "LUCKY PIRATE'S FOOT", active = false, passiveLabel = "ALWAYS ON", icon = "item_pegleg",
                    description = "It's just a peg leg. Raises the team's luck: every lucky break is a little more likely, and you'll see LUCKY! when it was the foot.",
                    chamber = 0, signText = "LUCK", signColor = new Color(0.3f, 0.85f, 0.35f),
                    levels = { Row(2000, null, (ItemStats.Luck, 0.5f)) },
                },
                new ItemDef
                {
                    id = Items.SpiderSerum, name = "SPIDER MONKEY SERUM", active = true, hasCharges = true, icon = "item_serum",
                    description = "Lab-grade monkey business. One dose lasts the whole chamber.",
                    effect = "Climb and vault over pipes just by walking into them, and move along the top at full walking speed.",
                    chamber = 0, signText = "SERUM", signColor = new Color(0.9f, 0.3f, 0.75f), refillPrice = 500,
                    levels = { Row(1800, null, (ItemStats.Charges, 4)) },
                },
                new ItemDef
                {
                    id = Items.Spoon, name = "SPOON", active = false, passiveLabel = "ON DASH", icon = "item_spoon",
                    description = "Pipes aren't real, they can't hurt you.",
                    effect = "Dash through pipes.",
                    chamber = 0, signText = "SPOON", signColor = new Color(0.75f, 0.8f, 0.88f),
                    levels = { Row(2500) },
                },
                new ItemDef
                {
                    id = Items.WaterBottle, name = "WATER BOTTLE", active = true, hasCharges = true, icon = "item_bottle",
                    description = "Walk faster and dash twice.",
                    chamber = 1, signText = "H2O", signColor = new Color(0.25f, 0.6f, 1f),
                    levels = { Row(400, null, (ItemStats.Charges, 10), (ItemStats.BuffSeconds, 45), (ItemStats.Speed, 1.2f), (ItemStats.Dashes, 2)) },
                },
                new ItemDef
                {
                    id = Items.Funnel, name = "FUNNEL", active = false, passiveLabel = "ON SPILL", icon = "item_funnel", requires = Items.WaterBottle,
                    description = "Fits your water bottle. Stand in the leak at the end of a chamber to catch it: water refills your bottle; anything else contaminates it, with side effects when you drink.",
                    chamber = 2, signText = "FUNNEL", signColor = new Color(0.95f, 0.75f, 0.2f),
                    levels = { Row(2500) },
                },
                new ItemDef
                {
                    id = Items.FilterPiece, name = "FILTER PIECE", active = false, consumable = true, icon = "item_filter",
                    description = "A T-shaped pipe that splits whatever goes in: purified water out one side, the concentrate out the other.",
                    chamber = -1, everyChamberFrom = 4, signText = "FILTER", signColor = new Color(0.3f, 0.85f, 0.95f),
                    levels = { Row(400) },
                },
                new ItemDef
                {
                    id = Items.OutletPiece, name = "OUTLET", active = false, consumable = true, icon = "item_outlet",
                    description = "A disposal portal. Liquid piped into it is gone, billed per pipe it would have filled: dumping grime costs money, anything that cleans pays. Plain water is free. The slime in the spout won't like it.",
                    chamber = -1, everyChamberFrom = 4, signText = "OUTLET", signColor = new Color(0.7f, 0.35f, 1f),
                    levels = { Row(600) },
                },
                new ItemDef
                {
                    id = Items.MergePiece, name = "MERGE PIECE", active = false, consumable = true, icon = "item_merge",
                    description = "Three inlets and one outlet (the arrow points out). Streams that meet in it mix into the liquid halfway between them. Unused inlets stay capped; pushing liquid in at the outlet spills.",
                    chamber = -1, everyChamberFrom = 4, signText = "MERGE", signColor = new Color(1f, 0.55f, 0.1f),
                    levels = { Row(300) },
                },
                new ItemDef
                {
                    id = Items.DrainPiece, name = "DRAIN", active = false, consumable = true, icon = "item_drain",
                    description = "A drain grate for the floor. Any pipe that ends next to it, on any side, pours into it: that stream is gone, no spill. No pay either.",
                    chamber = -1, everyChamberFrom = 4, signText = "DRAIN", signColor = new Color(0.55f, 0.6f, 0.68f),
                    levels = { Row(250) },
                },
                new ItemDef
                {
                    id = Items.PexPiece, name = "PEX TUBING", active = false, consumable = true, icon = "item_pex",
                    description = "A coil of clear, bendy tube. Clamp one end at a tile's edge, walk it out up to 3 tiles (it leashes you) and clamp the other: it runs over or under anything in between. Liquid crossing liquid is a loop.",
                    chamber = -1, everyChamberFrom = 7, signText = "PEX", signColor = new Color(0.35f, 0.6f, 1f),
                    levels = { Row(1200) },
                },
                // ---- workbench upgrades: applied to the bench, sold at the bench
                new ItemDef
                {
                    id = Items.BenchSpeed, name = "QUICK HANDS", active = false, passiveLabel = "WORKBENCH", icon = "item_bench_speed", workbench = true,
                    description = "Better tools for the workbench. Every build goes faster.",
                    chamber = -1, signText = "FAST", signColor = new Color(0.95f, 0.8f, 0.25f),
                    levels =
                    {
                        Row(800, "QUICK HANDS", (ItemStats.BuildSpeed, 1.25f)),
                        Row(2400, "POWER TOOLS", (ItemStats.BuildSpeed, 1.5f)),
                        Row(7200, "PNEUMATIC RIG", (ItemStats.BuildSpeed, 2f)),
                        Row(21600, "ROBOT ARM", (ItemStats.BuildSpeed, 3f)),
                    },
                },
                new ItemDef
                {
                    id = Items.BenchInput, name = "INPUT TRAY", active = false, passiveLabel = "WORKBENCH", icon = "item_bench_input", workbench = true,
                    description = "A longer tray on the bench's input end: it holds more pieces waiting to be used.",
                    chamber = -1, signText = "IN", signColor = new Color(0.3f, 0.75f, 0.95f),
                    levels =
                    {
                        Row(600, null, (ItemStats.InputSlots, 4)),
                        Row(1800, null, (ItemStats.InputSlots, 5)),
                        Row(5400, null, (ItemStats.InputSlots, 6)),
                        Row(16200, null, (ItemStats.InputSlots, 8)),
                    },
                },
                new ItemDef
                {
                    id = Items.BenchOutput, name = "OUTPUT RACK", active = false, passiveLabel = "WORKBENCH", icon = "item_bench_output", workbench = true,
                    description = "A rack on the bench's output end: more finished pieces can wait there.",
                    chamber = -1, signText = "OUT", signColor = new Color(0.35f, 0.9f, 0.45f),
                    levels =
                    {
                        Row(600, null, (ItemStats.OutputSlots, 2)),
                        Row(1800, null, (ItemStats.OutputSlots, 3)),
                        Row(5400, null, (ItemStats.OutputSlots, 4)),
                    },
                },
                new ItemDef
                {
                    id = Items.BenchAuto, name = "BENCH AUTOMATION", active = false, passiveLabel = "WORKBENCH", icon = "item_bench_auto", workbench = true,
                    description = "The bench learns to work on its own: start a build and walk away, then keep building the same piece, then build whatever it has the pieces for.",
                    chamber = -1, signText = "AUTO", signColor = new Color(0.85f, 0.4f, 0.95f),
                    levels =
                    {
                        Row(2500, "SEMI-AUTO", (ItemStats.Automation, 1)),
                        Row(10000, "AUTO", (ItemStats.Automation, 2)),
                        Row(40000, "DYNAMIC-AUTO", (ItemStats.Automation, 3)),
                    },
                },
                // ---- special-pipe tune-ups: ordered from Ama Zing!, fitted at the bench (money plus a couple of pipes)
                new ItemDef
                {
                    id = Items.FilterTuneUp, name = "FILTER TUNE-UP", active = false, passiveLabel = "FILTERS", icon = "item_filter", workbench = true,
                    description = "A better cartridge for every filter. Filtered streams pay more.",
                    chamber = -1, signText = "FILTER+", signColor = new Color(0.3f, 0.85f, 0.95f),
                    levels = { Upgrade(Row(500, "PLEATED CARTRIDGE", (ItemStats.PayBonus, 0.25f)), (null, 2)) },
                },
                new ItemDef
                {
                    id = Items.OutletTuneUp, name = "OUTLET TUNE-UP", active = false, passiveLabel = "OUTLETS", icon = "item_outlet", workbench = true,
                    description = "A bulk-rate contract with the disposal service: outlets pay more for clean liquid and charge less for grime.",
                    chamber = -1, signText = "OUTLET+", signColor = new Color(0.7f, 0.35f, 1f),
                    levels = { Upgrade(Row(800, "BULK RATE", (ItemStats.RateBonus, 0.25f)), (null, 2)) },
                },
                new ItemDef
                {
                    id = Items.MergeTuneUp, name = "MERGE TUNE-UP", active = false, passiveLabel = "MERGES", icon = "item_merge", workbench = true,
                    description = "AUTO-MIX: when a second liquid reaches a merge, everything that already came out of it changes to the mix at once, instead of the mix following on behind.",
                    chamber = -1, signText = "MERGE+", signColor = new Color(1f, 0.55f, 0.1f),
                    levels = { Upgrade(Row(400, "AUTO-MIX", (ItemStats.AutoMix, 1f)), (null, 2)) },
                },
                new ItemDef
                {
                    id = Items.CrossingSign, name = "CROSSING SIGN", active = false, passiveLabel = "ALWAYS ON", icon = "item_crossing",
                    description = "A crossing guard's sign. More crosses come down the belt, and each extra one arrives with the sign held over it.",
                    chamber = 3, signText = "STOP", signColor = new Color(0.95f, 0.2f, 0.2f),
                    levels = { Row(3000, null, (ItemStats.CrossBoost, 0.25f)) },
                },
            };
            return t;
        }
    }
}
