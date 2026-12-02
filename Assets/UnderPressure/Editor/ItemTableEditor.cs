using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnderPressure.EditorTools
{
    /// <summary>
    /// The item table's Inspector: one foldout per item (its text and shop settings), and its levels drawn as a grid,
    /// LV | label | price | one column per stat, so prices and stats read like a table. Rows and stat columns can be
    /// added and removed, and a price curve filled in from the first price.
    /// </summary>
    [CustomEditor(typeof(ItemTable))]
    public class ItemTableEditor : Editor
    {
        static readonly Dictionary<string, bool> open = new Dictionary<string, bool>();
        static readonly Dictionary<string, string> newStat = new Dictionary<string, string>();
        static readonly Dictionary<string, float> growth = new Dictionary<string, float>();
        static readonly Dictionary<string, bool> showParts = new Dictionary<string, bool>();
        string filter = "";

        const float LvW = 30f, LabelW = 170f, PriceW = 110f, PartsW = 130f, StatW = 82f, DelW = 22f;

        public override void OnInspectorGUI()
        {
            var table = (ItemTable)target;
            serializedObject.Update();
            var itemsProp = serializedObject.FindProperty("items");

            EditorGUILayout.HelpBox("Every shop item: its text, where it's sold, and its levels. A one-off item has one row; an " +
                "upgradeable one has a row per level (the price to reach it, and its stats at that level). Stats the game " +
                "reads: " + string.Join(", ", new[] { ItemStats.Pieces, ItemStats.MoneyBonus, ItemStats.Luck, ItemStats.Charges,
                ItemStats.BuffSeconds, ItemStats.Speed, ItemStats.Dashes, ItemStats.CrossBoost }) + ".", MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                filter = EditorGUILayout.TextField("Find", filter);
                if (GUILayout.Button("Add missing items", GUILayout.Width(130)))
                {
                    Undo.RecordObject(table, "Add missing items");
                    ItemTable.FillMissing(table);
                    EditorUtility.SetDirty(table);
                    serializedObject.Update();
                }
            }
            EditorGUILayout.Space(4);

            for (int i = 0; i < itemsProp.arraySize; i++)
            {
                var item = table.items[i];
                if (item == null) continue;
                if (!string.IsNullOrEmpty(filter) && (item.name ?? "").IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0
                    && (item.id ?? "").IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                DrawItem(table, itemsProp.GetArrayElementAtIndex(i), item);
            }
            serializedObject.ApplyModifiedProperties();
        }

        void DrawItem(ItemTable table, SerializedProperty prop, ItemDef item)
        {
            string key = item.id ?? item.name ?? "?";
            open.TryGetValue(key, out bool isOpen);
            int n = item.levels != null ? item.levels.Count : 0;
            string price = n == 0 ? "no levels" : n == 1 ? Money(item.levels[0].price) : $"{Money(item.levels[0].price)} → {Money(item.levels[n - 1].price)}";
            string tag = item.consumable ? "  ·  each" : n > 1 ? $"  ·  {n} levels" : "";
            string where = item.chamber == 0 ? "base" : item.chamber > 0 ? $"chamber {item.chamber}" : "";
            if (item.everyChamberFrom > 0) where += (where.Length > 0 ? ", " : "") + $"chamber {item.everyChamberFrom}+";

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var rect = EditorGUILayout.GetControlRect();
                var sw = new Rect(rect.x, rect.y + 3, 10, rect.height - 6);
                EditorGUI.DrawRect(sw, item.signColor);
                rect.xMin += 14;
                isOpen = EditorGUI.Foldout(rect, isOpen, $"{item.name}   ({item.id})   {price}{tag}   [{where}]", true, EditorStyles.foldoutHeader);
                open[key] = isOpen;
                if (!isOpen) return;

                // the item's own fields (everything but the levels, which get the grid)
                var it = prop.Copy();
                var end = prop.GetEndProperty();
                bool enter = true;
                EditorGUI.indentLevel++;
                while (it.NextVisible(enter) && !SerializedProperty.EqualContents(it, end))
                {
                    enter = false;
                    if (it.name == "levels") continue;
                    EditorGUILayout.PropertyField(it, true);
                }
                EditorGUI.indentLevel--;
                serializedObject.ApplyModifiedProperties();

                EditorGUILayout.Space(4);
                DrawLevels(table, item, key, prop.FindPropertyRelative("levels"));
            }
        }

        void DrawLevels(ItemTable table, ItemDef item, string key, SerializedProperty levelsProp)
        {
            if (item.levels == null) item.levels = new List<ItemLevel>();
            var levels = item.levels;
            // the stat columns: every key any row uses, in first-seen order
            var cols = new List<string>();
            foreach (var l in levels)
                if (l?.stats != null)
                    foreach (var s in l.stats)
                        if (s != null && !string.IsNullOrEmpty(s.key) && !cols.Contains(s.key)) cols.Add(s.key);

            EditorGUILayout.LabelField(item.consumable ? "Price (each)" : "Levels", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("LV", EditorStyles.miniBoldLabel, GUILayout.Width(LvW));
                GUILayout.Label("label", EditorStyles.miniBoldLabel, GUILayout.Width(LabelW));
                GUILayout.Label("price", EditorStyles.miniBoldLabel, GUILayout.Width(PriceW));
                GUILayout.Label("+ pieces", EditorStyles.miniBoldLabel, GUILayout.Width(PartsW));
                string drop = null;
                foreach (var c in cols)
                {
                    using (new EditorGUILayout.HorizontalScope(GUILayout.Width(StatW)))
                    {
                        GUILayout.Label(c, EditorStyles.miniBoldLabel, GUILayout.Width(StatW - 16));
                        if (GUILayout.Button("×", EditorStyles.miniButton, GUILayout.Width(16))) drop = c;
                    }
                }
                if (drop != null && EditorUtility.DisplayDialog("Remove stat", $"Remove '{drop}' from every level of {item.name}?", "Remove", "Cancel"))
                {
                    Undo.RecordObject(table, "Remove stat");
                    foreach (var l in levels) l?.stats?.RemoveAll(s => s != null && s.key == drop);
                    EditorUtility.SetDirty(table);
                    GUIUtility.ExitGUI();
                }
            }

            int remove = -1;
            for (int r = 0; r < levels.Count; r++)
            {
                var row = levels[r];
                if (row == null) { levels[r] = row = new ItemLevel(); }
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label((r + 1).ToString(), GUILayout.Width(LvW));
                    EditorGUI.BeginChangeCheck();
                    string label = EditorGUILayout.TextField(row.label, GUILayout.Width(LabelW));
                    long price = EditorGUILayout.LongField(row.price, GUILayout.Width(PriceW));
                    string parts = Recipes.IngredientText(row.ingredients);
                    GUILayout.Label(string.IsNullOrEmpty(parts) ? "—" : parts, EditorStyles.miniLabel, GUILayout.Width(PartsW));
                    var values = new float[cols.Count];
                    var had = new bool[cols.Count];
                    for (int c = 0; c < cols.Count; c++)
                    {
                        had[c] = row.Has(cols[c]);
                        values[c] = EditorGUILayout.FloatField(row.Get(cols[c]), GUILayout.Width(StatW));
                    }
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(table, "Edit item level");
                        row.label = label;
                        row.price = price;
                        for (int c = 0; c < cols.Count; c++)
                            if (had[c] || values[c] != 0f) row.Set(cols[c], values[c]);
                        EditorUtility.SetDirty(table);
                    }
                    GUILayout.Label(Money(row.price), EditorStyles.miniLabel, GUILayout.Width(70));
                    if (!item.consumable && GUILayout.Button("−", EditorStyles.miniButton, GUILayout.Width(DelW))) remove = r;
                }
            }
            if (remove >= 0)
            {
                Undo.RecordObject(table, "Remove level");
                levels.RemoveAt(remove);
                EditorUtility.SetDirty(table);
                GUIUtility.ExitGUI();
            }

            // the pieces each level takes (bench-fitted upgrades), edited as lists
            showParts.TryGetValue(key, out bool sp);
            sp = EditorGUILayout.Foldout(sp, "Edit pieces per level", true);
            showParts[key] = sp;
            if (sp && levelsProp != null)
            {
                serializedObject.Update();
                EditorGUI.indentLevel++;
                for (int r = 0; r < levelsProp.arraySize; r++)
                    EditorGUILayout.PropertyField(levelsProp.GetArrayElementAtIndex(r).FindPropertyRelative("ingredients"), new GUIContent($"LV {r + 1} pieces"), true);
                EditorGUI.indentLevel--;
                serializedObject.ApplyModifiedProperties();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (!item.consumable || levels.Count == 0)
                {
                    if (GUILayout.Button("+ Level", GUILayout.Width(70)))
                    {
                        Undo.RecordObject(table, "Add level");
                        var last = levels.Count > 0 ? levels[levels.Count - 1] : null;
                        levels.Add(last != null ? last.Copy() : new ItemLevel());
                        EditorUtility.SetDirty(table);
                    }
                }
                newStat.TryGetValue(key, out string ns);
                ns = EditorGUILayout.TextField(ns ?? "", GUILayout.Width(110));
                newStat[key] = ns;
                using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(ns) || cols.Contains(ns.Trim())))
                {
                    if (GUILayout.Button("+ Stat", GUILayout.Width(60)))
                    {
                        Undo.RecordObject(table, "Add stat");
                        foreach (var l in levels) l?.Set(ns.Trim(), 0f);
                        newStat[key] = "";
                        EditorUtility.SetDirty(table);
                    }
                }
                if (!item.consumable && levels.Count > 1)
                {
                    GUILayout.FlexibleSpace();
                    if (!growth.TryGetValue(key, out float g)) g = 2f;
                    GUILayout.Label("price ×", GUILayout.Width(48));
                    g = EditorGUILayout.FloatField(g, GUILayout.Width(40));
                    growth[key] = g;
                    if (GUILayout.Button("Fill prices", GUILayout.Width(80)))
                    {
                        Undo.RecordObject(table, "Fill prices");
                        double p = levels[0].price;
                        for (int r = 1; r < levels.Count; r++) { p *= g; levels[r].price = (long)System.Math.Min(p, long.MaxValue / 2); }
                        EditorUtility.SetDirty(table);
                    }
                }
            }
        }

        static string Money(long v) => "$" + Cash.Short(v);
    }
}
