using UnityEngine;

namespace UnderPressure
{
    /// <summary>
    /// A shop item: its text, where its machine stands, and its level table (one row per level: label, price, stats).
    /// The data lives in the item table (Resources/ItemTable.asset); see ItemTable.
    /// </summary>
    [System.Serializable]
    public class ItemDef
    {
        [Tooltip("Saved with purchases (up_own_<id>) and used by the code: don't rename.")]
        public string id;
        public string name;
        [TextArea(2, 5)] public string description;
        [Tooltip("What it does, in plain words (shown under the description on its details page).")]
        [TextArea(1, 3)] public string effect;
        [Tooltip("Used with an item button (otherwise passive).")]
        public bool active;
        [Tooltip("Shown instead of a button for passive items, e.g. ALWAYS ON, ON DASH.")]
        public string passiveLabel;
        public bool hasCharges;
        [Tooltip("Resources/Icons/<icon>.png")]
        public string icon;

        [Header("Shop")]
        [Tooltip("Where its vending machine stands: 0 = the base, n = chamber n, -1 = only via 'every chamber from'.")]
        public int chamber;
        [Tooltip("Also sold in every chamber from this one on (0 = no).")]
        public int everyChamberFrom;
        [Tooltip("Bought one at a time by whoever presses the button (a piece goes straight into their hands).")]
        public bool consumable;
        [Tooltip("Another item the team must own first (the funnel needs the bottle).")]
        public string requires;
        [Tooltip("A workbench upgrade: applied to the bench rather than carried (not in anyone's inventory), and sold at the bench rather than from a vending machine.")]
        public bool workbench;
        [Tooltip("Once owned and maxed, its machine sells refills (everyone back to full charges) for this much. 0 = no refills.")]
        public long refillPrice;
        [Tooltip("Short name on the machine's lit sign.")]
        public string signText;
        public Color signColor = new Color(0.25f, 0.6f, 1f);

        [Header("Levels (one row per level; a one-off item has one)")]
        public System.Collections.Generic.List<ItemLevel> levels = new System.Collections.Generic.List<ItemLevel>();

        /// <summary>How many levels it has (1 = buy once).</summary>
        public int MaxLevel => Mathf.Max(1, levels != null ? levels.Count : 0);

        /// <summary>The row for a level (1-based), clamped to the table; null if there are no rows.</summary>
        public ItemLevel Row(int level)
        {
            if (levels == null || levels.Count == 0) return null;
            return levels[Mathf.Clamp(level, 1, levels.Count) - 1];
        }
    }

    /// <summary>
    /// Items and who has them, saved in PlayerPrefs. Shop items are bought once for the whole team (everyone gets one),
    /// then each player slot keeps its own charges and its own button bindings (3 item buttons).
    /// </summary>
    public static class Items
    {
        public const string WaterBottle = "bottle";
        public const string Backpack = "backpack";
        public const string CountAnt = "ant";
        public const string PirateFoot = "pegleg";
        public const string CrossingSign = "crossing";
        public const string Funnel = "funnel";
        public const string FilterPiece = "filter";
        public const string DrainPiece = "drain";
        public const string MergePiece = "merge";
        public const string OutletPiece = "outlet";
        public const string PexPiece = "pex";
        public const string BenchSpeed = "benchspeed";
        public const string BenchInput = "benchinput";
        public const string BenchOutput = "benchoutput";
        public const string BenchAuto = "benchauto";
        public const string FilterTuneUp = "filtertune";
        public const string OutletTuneUp = "outlettune";
        public const string MergeTuneUp = "mergetune";
        public const string SpiderSerum = "serum";
        public const string Spoon = "spoon";
        public const int Slots = 3;

        /// <summary>Every shop item, in catalogue order (from the item table).</summary>
        public static System.Collections.Generic.List<ItemDef> All => ItemTable.Current.items;

        // ------------------------------------------------------------------ team stats from passives

        /// <summary>Every dollar earned is multiplied by this (the Count Ant).</summary>
        public static float MoneyMultiplier => 1f + Stat(CountAnt, ItemStats.MoneyBonus);

        /// <summary>Extra luck: every lucky-break chance is multiplied by (1 + Luck). The pirate's foot.</summary>
        public static float Luck => Stat(PirateFoot, ItemStats.Luck);

        /// <summary>Roll a lucky break with base chance 'chance' (boosted by Luck). 'lucky' = it only happened thanks to luck.</summary>
        public static bool Roll(float chance, out bool lucky)
        {
            float r = Random.value;
            bool ok = r < chance * (1f + Luck);
            lucky = ok && r >= chance;
            return ok;
        }

        /// <summary>The LUCKY! notification over something that only happened thanks to luck.</summary>
        public static void ShowLucky(Vector3 world)
        {
            Popup.Spawn(world, "LUCKY!", new Color(0.35f, 1f, 0.4f), 40, 1.2f);
            Fx.Burst(world, new Color(0.35f, 1f, 0.4f), new Color(1f, 0.9f, 0.3f), 14, 2.5f, 0.1f, 0.6f, -0.3f);
            Sfx.Play(Sfx.I != null ? Sfx.I.coin : null, 0.6f, 1.6f);
        }

        /// <summary>The item whose vending machine stands in this chamber (0 = the base), if any.</summary>
        public static ItemDef ForChamber(int chamber)
        {
            foreach (var d in All) if (d.chamber == chamber) return d;
            return null;
        }

        /// <summary>Every machine a chamber gets: its own item, then anything sold in every chamber from here on (the filter).</summary>
        public static System.Collections.Generic.List<ItemDef> StockFor(int chamber)
        {
            var l = new System.Collections.Generic.List<ItemDef>();
            var own = ForChamber(chamber);
            if (own != null) l.Add(own);
            foreach (var d in All)
                if (d.everyChamberFrom > 0 && chamber >= d.everyChamberFrom && !l.Contains(d)) l.Add(d);
            return l;
        }

        public static ItemDef Get(string id)
        {
            foreach (var d in All) if (d != null && d.id == id) return d;
            return null;
        }

        static GameConfig Cfg => Game.Config;

        /// <summary>A stat of an item at the team's current level (0 if the team doesn't have it).</summary>
        public static float Stat(string id, string key, float fallback = 0f)
        {
            int lvl = Level(id);
            if (lvl <= 0) return fallback;
            var row = Get(id)?.Row(lvl);
            return row != null ? row.Get(key, fallback) : fallback;
        }

        /// <summary>A stat of an item at a given level (1-based), owned or not (for showing what you'd get).</summary>
        public static float StatAt(string id, string key, int level, float fallback = 0f)
        {
            var row = Get(id)?.Row(level);
            return row != null ? row.Get(key, fallback) : fallback;
        }

        /// <summary>A level's name (the backpack's stage names), or the item's name if the row has none.</summary>
        public static string LevelLabel(string id, int level)
        {
            var d = Get(id);
            if (d == null) return "";
            var row = d.Row(level);
            return row != null && !string.IsNullOrEmpty(row.label) ? row.label : d.name;
        }

        // ------------------------------------------------------------------ ownership (team) and charges (per player)

        /// <summary>How many the team has bought: 0 = none, 1 = owned, more = upgraded (backpack).</summary>
        public static int Level(string id)
        {
            int lvl = PlayerPrefs.GetInt("up_own_" + id, 0);
            if (Cfg != null && Cfg.testOwnAllItems)
            {
                var d = Get(id);
                if (d != null && !d.consumable) lvl = Mathf.Max(1, lvl); // testing: own everything
            }
            return lvl;
        }

        public static bool TeamOwns(string id) => Level(id) >= 1;

        public static int MaxLevel(string id)
        {
            var d = Get(id);
            return d != null ? d.MaxLevel : 1;
        }

        public static bool Maxed(string id) => Level(id) >= MaxLevel(id);

        /// <summary>What the next one costs: the price on the next level's row (a consumable: its one row).</summary>
        public static long NextPrice(string id)
        {
            var d = Get(id);
            if (d == null) return 0;
            if (d.consumable) return d.Row(1)?.price ?? 0;   // each one costs the same
            var row = d.Row(Level(id) + 1);                  // the next level's row (the last one once maxed)
            return row != null ? row.price : 0;
        }

        public static bool Has(int slot, string id) { var d = Get(id); return d != null && !d.consumable && TeamOwns(id); }

        public static int Charges(int slot, string id) => PlayerPrefs.GetInt($"up_charges{slot}_{id}", 0);
        public static void SetCharges(int slot, string id, int n) { PlayerPrefs.SetInt($"up_charges{slot}_{id}", Mathf.Max(0, n)); PlayerPrefs.Save(); }

        /// <summary>What's in this slot's bottle: "" = clean water, else the name of the liquid the funnel caught.</summary>
        public static string BottleMix(int slot) => PlayerPrefs.GetString($"up_bottlemix{slot}", "");
        public static void SetBottleMix(int slot, string mix) { PlayerPrefs.SetString($"up_bottlemix{slot}", mix ?? ""); PlayerPrefs.Save(); }

        public static int MaxCharges(string id)
        {
            // at the team's level, or level 1 if nobody's bought it yet
            int lvl = Mathf.Max(1, Level(id));
            return Mathf.Max(1, Mathf.RoundToInt(StatAt(id, ItemStats.Charges, lvl, 1f)));
        }

        /// <summary>Would a refill do anything? (Someone in the room is short of full charges.)</summary>
        public static bool NeedsRefill(string id)
        {
            foreach (var pl in Game.Players)
                if (pl != null && Charges(pl.Index, id) < MaxCharges(id)) return true;
            return false;
        }

        /// <summary>A refill from the machine: every player slot back to full charges.</summary>
        public static void RefillForTeam(string id)
        {
            for (int s = 0; s < JoinManager.MaxPlayers; s++) SetCharges(s, id, MaxCharges(id));
        }

        /// <summary>The team bought it: every player slot gets a full one, bound to their first free item button.</summary>
        public static void BuyForTeam(string id)
        {
            int lvl = Level(id) + 1;
            PlayerPrefs.SetInt("up_own_" + id, lvl);
            var def = Get(id);
            if (lvl > 1 || def == null || !def.active) { PlayerPrefs.Save(); return; } // upgrades and passives: nothing to hand out
            for (int s = 0; s < JoinManager.MaxPlayers; s++)
            {
                SetCharges(s, id, MaxCharges(id));
                var b = Bindings(s);
                if (System.Array.IndexOf(b, id) < 0)
                    for (int i = 0; i < Slots; i++)
                        if (string.IsNullOrEmpty(b[i])) { b[i] = id; SaveBindings(s, b); break; }
            }
            PlayerPrefs.Save();
        }

        /// <summary>Any active item this slot has but hasn't got on a button yet goes on the first free one
        /// (items bought before they had a button, or a button freed up later).</summary>
        public static void EnsureBound(int slot)
        {
            var b = Bindings(slot);
            bool changed = false;
            foreach (var d in All)
            {
                if (!d.active || !Has(slot, d.id) || System.Array.IndexOf(b, d.id) >= 0) continue;
                for (int i = 0; i < Slots; i++)
                    if (string.IsNullOrEmpty(b[i])) { b[i] = d.id; changed = true; break; }
            }
            if (changed) { SaveBindings(slot, b); PlayerPrefs.Save(); }
        }

        /// <summary>Items this player has, in catalogue order.</summary>
        public static System.Collections.Generic.List<ItemDef> Owned(int slot)
        {
            var l = new System.Collections.Generic.List<ItemDef>();
            foreach (var d in All) if (!d.workbench && Has(slot, d.id)) l.Add(d); // (bench upgrades live on the bench)
            return l;
        }

        // ------------------------------------------------------------------ button bindings (per player)

        public static string[] Bindings(int slot)
        {
            var raw = PlayerPrefs.GetString("up_bind" + slot, "");
            var parts = raw.Split(',');
            var b = new string[Slots];
            for (int i = 0; i < Slots; i++) b[i] = i < parts.Length ? parts[i] : "";
            return b;
        }

        static void SaveBindings(int slot, string[] b)
        {
            PlayerPrefs.SetString("up_bind" + slot, string.Join(",", b));
        }

        /// <summary>Put an item on a button. If it was on another button, the two swap.</summary>
        public static void Bind(int slot, string id, int button)
        {
            var b = Bindings(slot);
            int was = System.Array.IndexOf(b, id);
            if (was == button) return;
            if (was >= 0) b[was] = b[button];
            b[button] = id;
            SaveBindings(slot, b);
            PlayerPrefs.Save();
        }

        public static int ButtonOf(int slot, string id) => System.Array.IndexOf(Bindings(slot), id);

        /// <summary>Testing: forget everything bought.</summary>
        public static void ResetAll()
        {
            foreach (var d in All)
            {
                PlayerPrefs.DeleteKey("up_own_" + d.id);
                for (int s = 0; s < JoinManager.MaxPlayers; s++) PlayerPrefs.DeleteKey($"up_charges{s}_{d.id}");
                for (int s = 0; s < JoinManager.MaxPlayers; s++) PlayerPrefs.DeleteKey($"up_bottlemix{s}");
            }
            for (int s = 0; s < JoinManager.MaxPlayers; s++) PlayerPrefs.DeleteKey("up_bind" + s);
            PlayerPrefs.Save();
        }
    }
}
