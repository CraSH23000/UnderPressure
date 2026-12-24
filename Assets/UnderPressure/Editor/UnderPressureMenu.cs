using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UnderPressure.EditorTools
{
    public static class UnderPressureMenu
    {
        const string SceneDir = "Assets/UnderPressure/Scenes";
        const string ScenePath = SceneDir + "/UnderPressure.unity";

        [MenuItem("Under Pressure/Create Playable Scene")]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Directory.CreateDirectory(SceneDir);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("UnderPressure (Bootstrap)");
            go.AddComponent<GameBootstrap>();
            var cam = new GameObject("Main Camera") { tag = "MainCamera" };
            cam.AddComponent<Camera>();
            cam.AddComponent<AudioListener>();
            EditorSceneManager.SaveScene(scene, ScenePath);

            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            // drop entries for scenes that no longer exist (e.g. the old PipeDream path after the rename)
            list.RemoveAll(s => string.IsNullOrEmpty(s.path) || !File.Exists(s.path));
            if (!list.Exists(s => s.path == ScenePath))
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[UnderPressure] Scene created at " + ScenePath + ". Press Play!");
        }

        [MenuItem("Under Pressure/Create Config Asset")]
        public static void CreateConfig()
        {
            Directory.CreateDirectory("Assets/UnderPressure");
            var cfg = ScriptableObject.CreateInstance<GameConfig>();
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/UnderPressure/GameConfig.asset");
            AssetDatabase.CreateAsset(cfg, path);
            AssetDatabase.SaveAssets();
            Selection.activeObject = cfg;
            var boot = Object.FindAnyObjectByType<GameBootstrap>();
            if (boot != null && boot.config == null)
            {
                Undo.RecordObject(boot, "Assign Under Pressure config");
                boot.config = cfg;
                EditorUtility.SetDirty(boot);
            }
            Debug.Log("[UnderPressure] Config created at " + path + " — tweak values in the Inspector.");
        }

        const string ItemTablePath = "Assets/UnderPressure/Resources/ItemTable.asset";

        /// <summary>Save the item table (every item's text, shop placement and levels) as an asset, from the code
        /// defaults. If it already exists, just add any items it's missing.</summary>
        [MenuItem("Under Pressure/Create Item Table")]
        public static void CreateItemTable()
        {
            var table = AssetDatabase.LoadAssetAtPath<ItemTable>(ItemTablePath);
            if (table == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ItemTablePath));
                var defaults = ItemTable.Defaults();
                table = ScriptableObject.CreateInstance<ItemTable>();
                table.items = defaults.items;
                AssetDatabase.CreateAsset(table, ItemTablePath);
                Debug.Log("[UnderPressure] Item table created at " + ItemTablePath + ".");
            }
            else
            {
                int before = table.items != null ? table.items.Count : 0;
                Undo.RecordObject(table, "Add missing items");
                ItemTable.FillMissing(table);
                Debug.Log($"[UnderPressure] Item table already exists: added {table.items.Count - before} missing item(s).");
            }
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            ItemTable.ClearCache();
            Selection.activeObject = table;
        }

        const string RecipeBookPath = "Assets/UnderPressure/Resources/RecipeBook.asset";

        /// <summary>Save the workbench's recipe book as an asset, from the code defaults (or add any recipes it's missing).</summary>
        [MenuItem("Under Pressure/Create Recipe Book")]
        public static void CreateRecipeBook()
        {
            var book = AssetDatabase.LoadAssetAtPath<RecipeBook>(RecipeBookPath);
            if (book == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RecipeBookPath));
                book = ScriptableObject.CreateInstance<RecipeBook>();
                book.recipes = RecipeBook.Defaults().recipes;
                AssetDatabase.CreateAsset(book, RecipeBookPath);
                Debug.Log("[UnderPressure] Recipe book created at " + RecipeBookPath + ".");
            }
            else
            {
                int before = book.recipes != null ? book.recipes.Count : 0;
                Undo.RecordObject(book, "Add missing recipes");
                RecipeBook.FillMissing(book);
                Debug.Log($"[UnderPressure] Recipe book already exists: added {book.recipes.Count - before} missing recipe(s).");
            }
            EditorUtility.SetDirty(book);
            AssetDatabase.SaveAssets();
            RecipeBook.ClearCache();
        }

        /// <summary>Play mode: lay out every craft tier's look (columns: Factory, Bootleg, Handmade, Artisan) for the
        /// straight, corner and cross, on the board, to check how they read from the game camera.</summary>
        [MenuItem("Under Pressure/Debug/Craft Showcase")]
        public static void CraftShowcase()
        {
            if (!Application.isPlaying || Game.Board == null || Game.Config == null) { Debug.Log("[UnderPressure] Craft Showcase: enter Play mode first."); return; }
            float S = Game.Config.tileSize;
            Vector3 origin = Game.Board.CellCenter(new Vector2Int(1, Game.Board.MinRow + 1));
            var types = new[] { PipeType.Straight, PipeType.Corner, PipeType.Cross };
            for (int c = 0; c < 4; c++)
            for (int t = 0; t < types.Length; t++)
            {
                Vector3 at = origin + new Vector3(c * S, 0.2f, t * S);
                var p = PipePiece.Create(types[t], 0, at);
                p.SetCraft((Craft)c);
                p.SetState(PieceState.Held);
                p.Spring.SetBase(1f);
                p.HoldTarget = at;
            }
            Debug.Log("[UnderPressure] Craft Showcase: columns Factory, Bootleg, Handmade, Artisan.");
        }

        /// <summary>Play mode: lay example PEX tubes, a leash in P1's hands and a coil (run again to rebuild them).</summary>
        [MenuItem("Under Pressure/Debug/PEX Showcase")]
        public static void PexShowcaseMenu()
        {
            if (!Application.isPlaying || Game.Board == null || Game.Config == null) { Debug.Log("[UnderPressure] PEX Showcase: enter Play mode first."); return; }
            PexShowcase.Run();
        }

        [MenuItem("Under Pressure/Reset Unlocks and Stats")]
        public static void ResetUnlocks()
        {
            if (!EditorUtility.DisplayDialog("Reset unlocks", "Wipe all saved stats and secret cosmetic unlocks for every player slot? (Looks are kept, minus anything that becomes locked.)", "Reset", "Cancel")) return;
            Progress.ResetAll();
            Debug.Log("[UnderPressure] Stats and unlocks reset.");
        }

        [MenuItem("Under Pressure/Log Unlock Progress")]
        public static void LogProgress()
        {
            for (int i = 0; i < JoinManager.MaxPlayers; i++) Debug.Log($"[UnderPressure] P{i + 1}\n" + Progress.Describe(i));
        }
    }
}
