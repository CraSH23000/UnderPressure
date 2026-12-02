using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UnderPressure
{
    /// <summary>
    /// "Ama Zing!": a parts-ordering kiosk right next to the workbench, styled as a cheerful online store. Walk up and
    /// press Use and a panel of rows opens (the inventory panel): bench upgrades, special-pipe tune-ups and a few
    /// bargain-bin blueprints. Use on a row shows its details, Use again orders it, Jump backs out. Orders arrive as a
    /// cardboard box dropping onto the bench. Bench upgrades apply on delivery; tune-ups still have to be fitted at the
    /// bench (they take pieces too); blueprints teach the bench a recipe.
    /// </summary>
    public class AmaZingTerminal : MonoBehaviour
    {
        public static AmaZingTerminal Instance { get; private set; }
        public static readonly Color Brand = new Color(0.25f, 0.85f, 0.4f);   // its own look: green and cardboard
        static readonly Color Cardboard = new Color(0.7f, 0.52f, 0.32f);

        /// <summary>One row on the order screen.</summary>
        public class Offer
        {
            public string name, right, icon, body, note;
            public string section;   // the list's section heading this row goes under
            public long price;
            public bool available;
            public System.Action buy;
        }

        public static AmaZingTerminal Create(Transform parent, Vector3 pos)
        {
            var go = new GameObject("AmaZingTerminal");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var t = go.AddComponent<AmaZingTerminal>();
            t.Build();
            Instance = t;
            return t;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public Vector3 Front => transform.position + Vector3.right * 0.6f;
        public Vector3 PromptAnchor => transform.position + Vector3.up * 2.1f;

        void Build()
        {
            var t = transform;
            var body = Mats.Lit(new Color(0.92f, 0.93f, 0.9f), 0.5f, 0.2f);
            var brand = Mats.Lit(Brand, 0.5f, 0f, Brand * 0.6f);
            var screen = Mats.Lit(new Color(0.05f, 0.08f, 0.06f), 0.8f, 0f, new Color(0.05f, 0.25f, 0.1f));
            var box = Mats.Lit(Cardboard, 0.3f);
            // a slim kiosk on a base, its screen tilted toward the room (+x)
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0, 0.05f, 0), new Vector3(0.6f, 0.1f, 0.6f), Mats.Lit(new Color(0.2f, 0.21f, 0.23f), 0.5f), null, "Base");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(-0.05f, 0.75f, 0), new Vector3(0.35f, 1.3f, 0.5f), body, null, "Column");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.05f, 1.45f, 0), new Vector3(0.08f, 0.5f, 0.62f), body, Quaternion.Euler(0, 0, -20f), "Head");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.1f, 1.46f, 0), new Vector3(0.02f, 0.42f, 0.54f), screen, Quaternion.Euler(0, 0, -20f), "Screen");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(-0.05f, 1.86f, 0), new Vector3(0.38f, 0.16f, 0.6f), brand, null, "Sign");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.14f, 0.9f, 0), new Vector3(0.02f, 0.12f, 0.3f), new Material(brand), null, "Slot"); // where receipts come out
            // a few delivered boxes stacked beside it
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.05f, 0.2f, -0.55f), new Vector3(0.4f, 0.3f, 0.4f), box, Quaternion.Euler(0, 12, 0), "Box");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.05f, 0.47f, -0.55f), new Vector3(0.3f, 0.24f, 0.3f), box, Quaternion.Euler(0, -8, 0), "Box");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0.05f, 0.33f, -0.55f), new Vector3(0.42f, 0.03f, 0.1f), brand, Quaternion.Euler(0, 12, 0), "Tape");
            // the name, on both faces of the sign
            Word(t, "ama zing!", new Vector3(0.16f, 1.86f, 0), Quaternion.Euler(0, -90f, 0), 46, Color.white);
            Word(t, "PARTS · UPGRADES · DEALS", new Vector3(0.14f, 1.0f, 0), Quaternion.Euler(0, -90f, 0), 18, Brand);

            var col = gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.9f, -0.1f);
            col.size = new Vector3(0.6f, 1.8f, 0.9f);
        }

        static void Word(Transform parent, string text, Vector3 local, Quaternion rot, int size, Color c)
        {
            var go = new GameObject("Word", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = rot;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(320, 80);
            rt.localScale = Vector3.one * (0.58f / 320f);
            var txt = Popup.MakeText(go, text, size, c);
            txt.fontStyle = FontStyle.BoldAndItalic;
        }

        /// <summary>How deep the team is, for what's in stock: this chamber, or the deepest reached at the base.</summary>
        static int StockChamber => Game.Bootstrap != null && !Game.Bootstrap.InBase ? Game.Bootstrap.ChamberNumber : Progress.Furthest;

        /// <summary>Everything on the order screen right now.</summary>
        public List<Offer> Offers()
        {
            var l = new List<Offer>();
            // bench upgrades and special-pipe tune-ups: workbench items, their next level
            foreach (var d in Items.All)
            {
                if (d == null || !d.workbench) continue;
                int lvl = Items.Level(d.id), max = d.MaxLevel;
                // a tune-up is a blueprint (you still make it at the bench, with parts): it's listed with the blueprints
                bool tuneUp = d.levels != null && d.levels.Exists(lv => lv != null && lv.ingredients != null && lv.ingredients.Count > 0);
                var o = new Offer { icon = d.icon, name = d.name, section = tuneUp ? "BLUEPRINTS" : "UPGRADES" };
                if (lvl >= max)
                {
                    o.right = "<color=#9F9>OWNED</color>";
                    o.body = d.description + (max > 1 ? $"\n<color=#FD6>MAXED: LV {lvl} {Items.LevelLabel(d.id, lvl)}</color>" : "");
                    o.note = max > 1 ? "Maxed out" : "Already fitted";
                    l.Add(o);
                    continue;
                }
                var row = d.Row(lvl + 1);
                bool kit = row != null && row.ingredients != null && row.ingredients.Count > 0;
                if (max > 1) o.name = $"{d.name} LV {lvl + 1}";
                o.price = row != null ? row.price : 0;
                if (Kits.Pending(d.id))
                {
                    o.right = "<color=#FD6>AT THE BENCH</color>";
                    o.body = d.description + $"\n<color=#9EF>Delivered: fit it at the workbench with {Recipes.IngredientText(row.ingredients)}.</color>";
                    o.note = "Waiting at the bench";
                    l.Add(o);
                    continue;
                }
                o.available = true;
                o.right = "$" + Cash.Short(o.price);
                string label = row != null && !string.IsNullOrEmpty(row.label) && row.label != d.name ? $"LV {lvl + 1}: {row.label}. " : "";
                o.body = d.description + $"\n<color=#FD6>{label}{StatLine(row)}</color>";
                if (kit) o.body += $"\n<color=#9EF>Fitted at the workbench with {Recipes.IngredientText(row.ingredients)}.</color>";
                string id = d.id;
                o.buy = kit ? () => { Kits.Order(id); Workbench.Instance?.DeliverBox("TUNE-UP KIT: FIT IT HERE"); }
                            : () => { Items.BuyForTeam(id); Workbench.Instance?.DeliverBox($"{Items.Get(id)?.name} LV {Items.Level(id)}"); };
                l.Add(o);
            }
            // the bargain bin: the worst recipe for each standard piece
            foreach (var r in Recipes.AmaZingStock(StockChamber))
            {
                var rr = r;
                l.Add(new Offer
                {
                    // listed by what it makes (the full recipe is on its details page)
                    name = Recipes.PieceName(r.output, 1).ToUpperInvariant(), icon = null, price = r.blueprintPrice, available = true,
                    section = "BLUEPRINTS",
                    right = "$" + Cash.Short(r.blueprintPrice),
                    body = $"Blueprint: teaches the workbench to make a {Recipes.PieceName(r.output, 1)} from {Recipes.IngredientText(r.ingredients)} ({r.buildSeconds:0.#} s).\n<color=#9EF>Ama Zing! Basics: it works. Mostly. (It'll look it, too.)</color>",
                    buy = () => { Recipes.Learn(rr.id); Workbench.Instance?.DeliverBox("NEW RECIPE: " + rr.name); },
                });
            }
            return l;
        }

        static string StatLine(ItemLevel row)
        {
            if (row?.stats == null || row.stats.Count == 0) return "";
            var parts = new List<string>();
            foreach (var s in row.stats) if (s != null) parts.Add($"{s.key} {s.value:0.##}");
            return string.Join(", ", parts);
        }

        /// <summary>Try to order an offer with the team's money. True if it went through.</summary>
        public bool Order(Offer o, Vector3 popupAt)
        {
            if (o == null || !o.available || o.buy == null) return false;
            var boot = Game.Bootstrap;
            if (boot == null) return false;
            if (boot.Bank < o.price)
            {
                Popup.Spawn(popupAt, $"NEED ${o.price - boot.Bank:N0} MORE", Mats.Danger, 34, 1f);
                Sfx.Play(Sfx.I != null ? Sfx.I.nope : null, 0.7f, 0.9f);
                return false;
            }
            boot.Bank -= o.price;
            o.buy();
            Popup.Spawn(PromptAnchor, $"-${o.price:N0}", Mats.Danger, 40, 1f);
            Sfx.Play(Sfx.I != null ? Sfx.I.coin : null, 0.9f, 1.05f);
            Banner.Show("ORDERED! " + o.name, Brand, 70, 1.8f, 60f);
            return true;
        }
    }
}
