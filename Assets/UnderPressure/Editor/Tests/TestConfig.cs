using UnityEditor;
using UnityEngine;

namespace UnderPressure.Tests
{
    /// <summary>
    /// Sets up what the game's static code reads, for EditMode tests: a copy of the real GameConfig asset (so the liquid
    /// list and prices are the real ones) with the testing toggles off, and saved purchases out of the way. Restore()
    /// puts everything back.
    /// </summary>
    public static class TestConfig
    {
        const string ConfigPath = "Assets/UnderPressure/GameConfig.asset";
        static GameConfig was;
        static readonly System.Collections.Generic.Dictionary<string, int> savedLevels = new System.Collections.Generic.Dictionary<string, int>();

        public static GameConfig Use()
        {
            was = Game.Config;
            var asset = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            Assert(asset != null, "GameConfig asset not found at " + ConfigPath);
            var cfg = Object.Instantiate(asset);
            cfg.testOwnAllItems = false;
            Game.Config = cfg;
            ItemTable.ClearCache();
            RecipeBook.ClearCache();
            // a clean slate: nothing bought (remembered so Restore can put it back)
            savedLevels.Clear();
            foreach (var d in Items.All)
            {
                string key = "up_own_" + d.id;
                if (PlayerPrefs.HasKey(key)) { savedLevels[key] = PlayerPrefs.GetInt(key); PlayerPrefs.DeleteKey(key); }
            }
            return cfg;
        }

        public static void Restore()
        {
            foreach (var d in Items.All) PlayerPrefs.DeleteKey("up_own_" + d.id);
            foreach (var kv in savedLevels) PlayerPrefs.SetInt(kv.Key, kv.Value);
            savedLevels.Clear();
            if (Game.Config != null && Game.Config != was) Object.DestroyImmediate(Game.Config);
            Game.Config = was;
            ItemTable.ClearCache();
            RecipeBook.ClearCache();
        }

        static void Assert(bool ok, string msg) { if (!ok) throw new System.Exception(msg); }
    }
}
