using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace UnderPressure
{
    /// <summary>
    /// The workbench, against the middle of the left wall. Like PlateUp's sink line, except you pick what to make:
    /// the end nearest the camera is the **input** (drop pieces on it with Use), the middle is where you **choose**
    /// a recipe (rotate) and **build** (hold Use: someone has to stand there and work, unless the bench is automated),
    /// and the end nearest the back wall is the **output**, where finished pieces wait to be picked up. Tune-ups
    /// ordered from Ama Zing! show up in the recipe list as jobs to fit ("FIT FILTER TUNE-UP").
    /// </summary>
    public class Workbench : MonoBehaviour
    {
        public static Workbench Instance { get; private set; }

        public const float Length = 2.3f, Depth = 0.8f, Height = 0.82f;
        /// <summary>The input and output each get a whole tile beside the bench (a rug with a tote on it).</summary>
        public static float Rug => Game.Config != null ? Game.Config.tileSize : 1.6f;
        /// <summary>From the bench's middle to the far edge of either rug, along the wall.</summary>
        public static float HalfSpan => Length * 0.5f + Rug;
        static float RugZ => Length * 0.5f + Rug * 0.5f;     // the middle of each rug, from the bench's middle
        const float ToteX = -Depth * 0.5f + 0.32f;            // totes sit against the wall
        public enum Zone { None, Input, Middle, Output }

        /// <summary>Something the bench can do: make a piece from a recipe, or fit an ordered tune-up.</summary>
        public class Job
        {
            public string key, name;
            public Recipe recipe;          // making a piece
            public string kitId;           // or fitting a tune-up (an item id)
            public List<RecipeIngredient> parts;
            public float seconds;
        }

        readonly List<PipePiece> input = new List<PipePiece>(), output = new List<PipePiece>();
        string selectedKey;
        float progress, workedT, fxT;
        bool running;           // automated: building on its own
        string status;

        Text title, lines;
        Image bar, barBg;
        RectTransform display;
        Transform vise;

        // ------------------------------------------------------------------ building it

        public static Workbench Create(Transform parent, Vector3 pos)
        {
            var go = new GameObject("Workbench");
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var b = go.AddComponent<Workbench>();
            b.Build();
            Instance = b;
            return b;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var p in input) if (p != null) Destroy(p.gameObject);
            foreach (var p in output) if (p != null) Destroy(p.gameObject);
        }

        void Build()
        {
            var t = transform;
            var wood = Mats.Lit(Color.Lerp(new Color(0.62f, 0.45f, 0.28f), Theme.Stain, Theme.Grime * 0.3f), 0.35f);
            var steel = Mats.Lit(new Color(0.55f, 0.58f, 0.63f), 0.6f, 0.8f);
            var dark = Mats.Lit(new Color(0.16f, 0.17f, 0.19f), 0.5f, 0.5f);
            var inCol = new Color(0.3f, 0.7f, 0.95f);
            var outCol = new Color(0.35f, 0.9f, 0.45f);

            // the top and its frame (long along z, against the wall on -x)
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0, Height - 0.04f, 0), new Vector3(Depth, 0.08f, Length), wood, null, "Top");
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                Prims.Make(PrimitiveType.Cube, t, new Vector3(sx * (Depth * 0.5f - 0.06f), (Height - 0.08f) * 0.5f, sz * (Length * 0.5f - 0.08f)), new Vector3(0.07f, Height - 0.08f, 0.07f), steel, null, "Leg");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(0, 0.18f, 0), new Vector3(Depth - 0.1f, 0.04f, Length - 0.2f), dark, null, "Shelf");
            // a pegboard on the wall behind it with a few tools
            Prims.Make(PrimitiveType.Cube, t, new Vector3(-Depth * 0.5f + 0.02f, Height + 0.55f, 0), new Vector3(0.04f, 1.0f, Length), Mats.Lit(new Color(0.72f, 0.6f, 0.42f), 0.3f), null, "Pegboard");
            for (int i = 0; i < 5; i++)
                Prims.Make(PrimitiveType.Cube, t, new Vector3(-Depth * 0.5f + 0.06f, Height + 0.4f + (i % 2) * 0.3f, -Length * 0.35f + i * Length * 0.17f), new Vector3(0.03f, 0.28f, 0.05f), steel, Quaternion.Euler(i * 20f - 30f, 0, 0), "Tool");

            // the input (camera side, -z) and output (back-wall side, +z): a rug a whole tile wide, with a tote on it
            Tote(t, -RugZ, inCol, "IN");
            Tote(t, RugZ, outCol, "OUT");
            Label(t, "BUILD", new Vector3(Depth * 0.5f + 0.01f, Height - 0.04f, 0), new Color(1f, 0.85f, 0.3f));
            vise = Prims.Empty("Vise", t, new Vector3(0.05f, Height, 0)).transform;
            Prims.Make(PrimitiveType.Cube, vise, new Vector3(0, 0.06f, -0.1f), new Vector3(0.22f, 0.12f, 0.06f), steel, null, "JawA");
            Prims.Make(PrimitiveType.Cube, vise, new Vector3(0, 0.06f, 0.1f), new Vector3(0.22f, 0.12f, 0.06f), steel, null, "JawB");
            Prims.Make(PrimitiveType.Cylinder, vise, new Vector3(0, 0.06f, 0.22f), new Vector3(0.03f, 0.1f, 0.03f), dark, Quaternion.Euler(90, 0, 0), "Screw");

            // solid, so critters walk around it
            var col = gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3(0, Height * 0.5f, 0);
            col.size = new Vector3(Depth, Height, Length);

            BuildDisplay();
        }

        /// <summary>A rug filling a tile beside the bench, with an open plastic tote against the wall that the pieces go in.</summary>
        static void Tote(Transform t, float z, Color c, string word)
        {
            float rug = Rug;
            var rugMat = Mats.Lit(Color.Lerp(c, new Color(0.25f, 0.25f, 0.28f), 0.55f), 0.1f);
            var stripe = Mats.Lit(c, 0.3f, 0f, c * 0.4f);
            var bin = Mats.Lit(Color.Lerp(c, Color.white, 0.15f), 0.45f);
            float rx = -Depth * 0.5f + rug * 0.5f; // the rug runs from the wall out into the strip
            Prims.Make(PrimitiveType.Cube, t, new Vector3(rx, 0.006f, z), new Vector3(rug - 0.08f, 0.012f, rug - 0.12f), rugMat, null, "Rug_" + word);
            Prims.Make(PrimitiveType.Cube, t, new Vector3(rx, 0.014f, z - (rug * 0.5f - 0.16f)), new Vector3(rug - 0.2f, 0.006f, 0.06f), stripe, null, "RugStripe");
            Prims.Make(PrimitiveType.Cube, t, new Vector3(rx, 0.014f, z + (rug * 0.5f - 0.16f)), new Vector3(rug - 0.2f, 0.006f, 0.06f), stripe, null, "RugStripe");
            // the tote: a bottom and four walls, open on top
            const float w = 0.55f, d = 0.75f, h = 0.32f, wall = 0.03f;
            var tote = Prims.Empty("Tote_" + word, t, new Vector3(ToteX, 0.012f, z)).transform;
            Prims.Make(PrimitiveType.Cube, tote, new Vector3(0, 0.015f, 0), new Vector3(w, 0.03f, d), bin, null, "Bottom");
            Prims.Make(PrimitiveType.Cube, tote, new Vector3(-w * 0.5f, h * 0.5f, 0), new Vector3(wall, h, d), bin, null, "Wall");
            Prims.Make(PrimitiveType.Cube, tote, new Vector3(w * 0.5f, h * 0.5f, 0), new Vector3(wall, h, d), bin, null, "Wall");
            Prims.Make(PrimitiveType.Cube, tote, new Vector3(0, h * 0.5f, -d * 0.5f), new Vector3(w, h, wall), bin, null, "Wall");
            Prims.Make(PrimitiveType.Cube, tote, new Vector3(0, h * 0.5f, d * 0.5f), new Vector3(w, h, wall), bin, null, "Wall");
            Label(tote, word, new Vector3(w * 0.5f + 0.02f, h * 0.55f, 0), c);
            var col = tote.gameObject.AddComponent<BoxCollider>(); // you walk round the tote, onto the rug
            col.center = new Vector3(0, h * 0.5f, 0);
            col.size = new Vector3(w, h, d);
        }

        static void Label(Transform parent, string text, Vector3 local, Color c)
        {
            var go = new GameObject("Label_" + text, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, -90f, 0f); // facing the room (+x)
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(300, 80);
            rt.localScale = Vector3.one * (0.6f / 300f);
            Popup.MakeText(go, text, 60, c);
        }

        /// <summary>The holo readout over the middle: the chosen recipe, what it needs, progress.</summary>
        void BuildDisplay()
        {
            var go = new GameObject("BenchDisplay", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 3f;
            display = (RectTransform)go.transform;
            display.sizeDelta = new Vector2(520, 230);
            display.localScale = Vector3.one * (1.7f / 520f);
            var bg = new GameObject("BG", typeof(RectTransform)).AddComponent<Image>();
            Fill(bg.rectTransform, display, 0, 0, 1, 1);
            bg.color = new Color(0.05f, 0.06f, 0.04f, 0.6f);
            bg.raycastTarget = false;
            title = Popup.MakeText(Child(display, 0.02f, 0.62f, 0.98f, 0.98f), "", 44, new Color(1f, 0.85f, 0.3f));
            lines = Popup.MakeText(Child(display, 0.03f, 0.2f, 0.97f, 0.64f), "", 28, Color.white);
            lines.supportRichText = true;
            barBg = new GameObject("BarBG", typeof(RectTransform)).AddComponent<Image>();
            Fill(barBg.rectTransform, display, 0.06f, 0.06f, 0.94f, 0.16f);
            barBg.color = new Color(1f, 1f, 1f, 0.15f);
            bar = new GameObject("Bar", typeof(RectTransform)).AddComponent<Image>();
            Fill(bar.rectTransform, barBg.rectTransform, 0, 0, 0, 1);
            bar.color = new Color(1f, 0.85f, 0.3f);
        }

        static GameObject Child(RectTransform parent, float x0, float y0, float x1, float y1)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            Fill((RectTransform)go.transform, parent, x0, y0, x1, y1);
            return go;
        }

        static void Fill(RectTransform r, Transform parent, float x0, float y0, float x1, float y1)
        {
            r.SetParent(parent, false);
            r.anchorMin = new Vector2(x0, y0); r.anchorMax = new Vector2(x1, y1);
            r.offsetMin = r.offsetMax = Vector2.zero;
        }

        // ------------------------------------------------------------------ where things are

        /// <summary>The bottom of each tote (pieces pile up from here).</summary>
        public Vector3 InputPoint => transform.TransformPoint(new Vector3(ToteX, 0.05f, -RugZ));
        public Vector3 OutputPoint => transform.TransformPoint(new Vector3(ToteX, 0.05f, RugZ));
        public Vector3 MiddlePoint => transform.TransformPoint(new Vector3(0.05f, Height, 0f));
        public Vector3 PromptAnchor(Zone z) => z == Zone.Input ? InputPoint + Vector3.up * 1.1f : z == Zone.Output ? OutputPoint + Vector3.up * 1.1f : MiddlePoint + Vector3.up * 0.7f;

        /// <summary>Which part of the bench a hand at this point is reaching for (None = not the bench).</summary>
        public Zone ZoneAt(Vector3 hand)
        {
            Vector3 l = transform.InverseTransformPoint(hand);
            // the bench, or a hand over either rug (reaching for its tote)
            if (l.x < -Depth * 0.5f || l.x > Depth * 0.5f + 0.75f || Mathf.Abs(l.z) > HalfSpan) return Zone.None;
            if (l.z < -Length * 0.5f) return Zone.Input;
            if (l.z > Length * 0.5f) return Zone.Output;
            return Zone.Middle;
        }

        // ------------------------------------------------------------------ pieces on it

        public bool Running => running;
        public float Progress => progress;
        public int InputCount => input.Count;
        public int OutputCount => output.Count;
        public bool InputFull => input.Count >= Bench.InputSlots;
        public bool OutputFull => output.Count >= Bench.OutputSlots;

        public void AddInput(PipePiece p)
        {
            if (p == null) return;
            p.SetState(PieceState.Held);
            p.Spring.SetBase(0.3f); // small enough to sit in the tote
            p.Spring.Squash(-0.3f);
            input.Add(p);
            Sfx.Play(Sfx.I != null ? Sfx.I.clunk : null, 0.5f, 1.3f);
        }

        /// <summary>The top piece off the input pile, back into someone's hands.</summary>
        public PipePiece TakeInput() => Pop(input);

        /// <summary>The oldest finished piece off the output.</summary>
        public PipePiece TakeOutput()
        {
            if (output.Count == 0) return null;
            var p = output[0];
            output.RemoveAt(0);
            return p;
        }

        static PipePiece Pop(List<PipePiece> l)
        {
            if (l.Count == 0) return null;
            var p = l[l.Count - 1];
            l.RemoveAt(l.Count - 1);
            return p;
        }

        Dictionary<PipeType, int> InputCounts()
        {
            var d = new Dictionary<PipeType, int>();
            foreach (var p in input) if (p != null) { d.TryGetValue(p.Type, out int n); d[p.Type] = n + 1; }
            return d;
        }

        // ------------------------------------------------------------------ jobs

        /// <summary>Everything the bench can do right now, in order: known recipes, then tune-ups waiting to be fitted.</summary>
        public List<Job> Jobs()
        {
            var l = new List<Job>();
            foreach (var r in Recipes.KnownRecipes())
                l.Add(new Job { key = "r:" + r.id, name = r.name, recipe = r, parts = r.ingredients, seconds = Bench.SecondsFor(r) });
            foreach (var d in Items.All)
            {
                if (d == null || !d.workbench || !Kits.Pending(d.id)) continue;
                var row = d.Row(Items.Level(d.id) + 1);
                l.Add(new Job { key = "k:" + d.id, name = $"FIT {d.name}" + (row != null && !string.IsNullOrEmpty(row.label) ? $": {row.label}" : ""), kitId = d.id,
                    parts = row != null ? row.ingredients : new List<RecipeIngredient>(), seconds = 5f / Bench.BuildSpeed });
            }
            return l;
        }

        public Job Current
        {
            get
            {
                var jobs = Jobs();
                if (jobs.Count == 0) return null;
                var j = jobs.Find(x => x.key == selectedKey);
                if (j == null) { j = jobs[0]; selectedKey = j.key; }
                return j;
            }
        }

        /// <summary>Step the chosen recipe (rotate at the middle of the bench).</summary>
        public void Cycle(int d)
        {
            var jobs = Jobs();
            if (jobs.Count == 0) return;
            int i = Mathf.Max(0, jobs.FindIndex(x => x.key == selectedKey));
            i = ((i + d) % jobs.Count + jobs.Count) % jobs.Count;
            if (jobs[i].key != selectedKey) { progress = 0f; running = false; }
            selectedKey = jobs[i].key;
            Sfx.Play(Sfx.I != null ? Sfx.I.tick : null, 0.5f, d > 0 ? 1.3f : 1.1f);
        }

        /// <summary>Can the chosen job run right now? 'why' says what's missing.</summary>
        bool Ready(Job j, out Dictionary<PipeType, int> use, out string why)
        {
            use = null; why = null;
            if (j == null) { why = "NOTHING TO MAKE"; return false; }
            use = Recipes.Use(j.parts, InputCounts());
            if (use == null) { why = "NEEDS " + Recipes.IngredientText(j.parts).ToUpperInvariant(); return false; }
            if (j.recipe != null && OutputFull) { why = "OUTPUT FULL"; return false; }
            return true;
        }

        /// <summary>Someone working the bench (holding Use at the middle) this frame. False if it can't go.</summary>
        public bool Work(float dt)
        {
            var j = Current;
            if (!Ready(j, out var use, out status)) return false;
            workedT = 0.15f;
            progress += dt / Mathf.Max(0.1f, j.seconds);
            fxT -= dt;
            if (fxT <= 0f)
            {
                fxT = 0.35f;
                Sfx.Play(Sfx.I != null ? Sfx.I.clank : null, 0.35f, Random.Range(1.1f, 1.5f), 0.05f);
                Fx.Sparks(MiddlePoint + Vector3.up * 0.15f, 3, 2.5f);
                vise.localScale = new Vector3(1f, 1f, 0.85f);
            }
            if (progress >= 1f) Complete(j, use);
            return true;
        }

        /// <summary>A tap at the middle with an automated bench: start it building on its own (or stop it).</summary>
        public void ToggleRunning()
        {
            running = !running;
            Sfx.Play(Sfx.I != null ? Sfx.I.clank : null, 0.6f, running ? 1.4f : 0.9f);
            Popup.Spawn(PromptAnchor(Zone.Middle), running ? "STARTED" : "STOPPED", Color.white, 30, 0.8f);
        }

        void Complete(Job j, Dictionary<PipeType, int> use)
        {
            progress = 0f;
            // the pieces it used go into the work (top of the pile first)
            foreach (var kv in use)
                for (int n = 0; n < kv.Value; n++)
                {
                    int i = input.FindLastIndex(p => p != null && p.Type == kv.Key);
                    if (i < 0) continue;
                    var p = input[i];
                    input.RemoveAt(i);
                    Fx.Puff(p.transform.position, Color.white, 0.25f);
                    Destroy(p.gameObject);
                }
            Vector3 at = MiddlePoint + Vector3.up * 0.3f;
            if (j.recipe != null)
            {
                var made = PipePiece.Create(j.recipe.output, 0, at);
                made.SetCraft(j.recipe.craft);
                made.SetState(PieceState.Held);
                made.Spring.SetBase(0.3f);
                made.Spring.Squash(0.5f);
                output.Add(made);
                Popup.Spawn(at + Vector3.up * 0.6f, "+ " + Recipes.PieceName(j.recipe.output, 1).ToUpperInvariant(), new Color(0.35f, 0.9f, 0.45f), 34, 1f);
            }
            else if (j.kitId != null)
            {
                Kits.Clear(j.kitId);
                Items.BuyForTeam(j.kitId);
                var d = Items.Get(j.kitId);
                int lvl = Items.Level(j.kitId);
                Banner.Show($"FITTED: {d?.name} LV {lvl}", new Color(1f, 0.85f, 0.3f), 80, 2f, 60f);
                Fx.Confetti(at, 30, 5f);
            }
            Sfx.Play(Sfx.I != null ? Sfx.I.coin : null, 0.7f, 1.2f);
            Fx.Burst(at, new Color(1f, 0.85f, 0.3f), Color.white, 14, 2.5f, 0.1f, 0.5f, -0.3f);

            // automation: auto keeps making the same thing; dynamic-auto moves on to whatever it can make
            int auto = Bench.Automation;
            if (auto <= 1 || j.kitId != null) { running = false; return; }
            if (auto >= 3 && !Ready(Current, out _, out _))
            {
                foreach (var other in Jobs())
                    if (other.recipe != null && Ready(other, out _, out _)) { selectedKey = other.key; break; }
            }
        }

        // ------------------------------------------------------------------ every frame

        void Update()
        {
            float dt = Time.deltaTime;
            if (running && Bench.Automation >= 1) Work(dt);
            else if (running) running = false;
            workedT -= dt;
            vise.localScale = Vector3.Lerp(vise.localScale, Vector3.one, 1f - Mathf.Exp(-10f * dt));

            // the piles: pieces stack up on the input tray and the output rack
            float h = 0.09f;
            for (int i = 0; i < input.Count; i++)
                if (input[i] != null) input[i].HoldTarget = InputPoint + Vector3.up * (0.06f + i * h);
            for (int i = 0; i < output.Count; i++)
                if (output[i] != null) output[i].HoldTarget = OutputPoint + Vector3.up * (0.06f + i * h);

            UpdateDisplay();
        }

        void UpdateDisplay()
        {
            var cam = Game.Cam != null ? Game.Cam.Cam : Camera.main;
            display.position = MiddlePoint + Vector3.up * 1.35f;
            if (cam != null) display.rotation = cam.transform.rotation;
            var j = Current;
            bool ready = Ready(j, out _, out string why);
            title.text = j == null ? "WORKBENCH" : Jobs().Count > 1 ? $"◄  {j.name}  ►" : j.name; // (rotate at the bench to choose)
            string auto = Bench.Automation switch { 1 => "SEMI-AUTO", 2 => "AUTO", 3 => "DYNAMIC-AUTO", _ => "" };
            string s = j != null ? $"{Recipes.IngredientText(j.parts)}{(j.recipe != null ? " → " + Recipes.PieceName(j.recipe.output, 1) : "")}  ·  {j.seconds:0.#} s" : "";
            s += $"\n<color=#9EF>IN {input.Count}/{Bench.InputSlots}</color>   <color=#9F9>OUT {output.Count}/{Bench.OutputSlots}</color>";
            if (!ready && why != null) s += $"   <color=#F66>{why}</color>";
            else if (running) s += $"   <color=#FD6>{auto} RUNNING</color>";
            else if (auto.Length > 0) s += $"   <color=#FD6>{auto}</color>";
            lines.text = s;
            var r = bar.rectTransform;
            r.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
            bar.color = workedT > 0f || running ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.85f, 0.3f, 0.5f);
        }

        /// <summary>An order from Ama Zing! arriving: a cardboard box drops onto the bench and pops open.</summary>
        public void DeliverBox(string label)
        {
            var box = Prims.Make(PrimitiveType.Cube, null, MiddlePoint + Vector3.up * 3f, new Vector3(0.45f, 0.32f, 0.45f),
                Mats.Lit(new Color(0.7f, 0.52f, 0.32f), 0.3f), Quaternion.Euler(0, Random.Range(0f, 90f), 0), "AmaZingBox");
            if (Game.LevelRoot != null) box.transform.SetParent(Game.LevelRoot, true);
            Prims.Make(PrimitiveType.Cube, box.transform, new Vector3(0, 0.51f, 0), new Vector3(1.02f, 0.03f, 0.22f), Mats.Lit(new Color(0.25f, 0.85f, 0.4f), 0.4f), null, "Tape");
            StartCoroutine(Drop(box.transform, label));
        }

        System.Collections.IEnumerator Drop(Transform box, string label)
        {
            Vector3 from = box.position, to = MiddlePoint + Vector3.up * 0.18f;
            float t = 0f;
            while (t < 0.45f && box != null)
            {
                t += Time.deltaTime;
                box.position = Vector3.Lerp(from, to, Juice.InCubic(t / 0.45f));
                yield return null;
            }
            if (box == null) yield break;
            Sfx.Play(Sfx.I != null ? Sfx.I.thunk : null, 0.8f, 1.1f);
            Fx.Dust(box.position, 0.4f, 8);
            Juice.Shake(0.1f);
            yield return new WaitForSeconds(0.5f);
            if (box == null) yield break;
            Fx.Confetti(box.position + Vector3.up * 0.3f, 24, 4f);
            Popup.Spawn(box.position + Vector3.up * 0.7f, label, new Color(0.3f, 0.95f, 0.45f), 32, 1.4f);
            Sfx.Play(Sfx.I != null ? Sfx.I.pop : null, 0.7f, 1.1f);
            Destroy(box.gameObject);
        }
    }

    /// <summary>Tune-ups ordered from Ama Zing! that are waiting at the bench to be fitted (saved).</summary>
    public static class Kits
    {
        static string Key(string id) => "up_kit_" + id;
        public static bool Pending(string id) => PlayerPrefs.GetInt(Key(id), 0) == 1;
        public static void Order(string id) { PlayerPrefs.SetInt(Key(id), 1); PlayerPrefs.Save(); }
        public static void Clear(string id) { PlayerPrefs.DeleteKey(Key(id)); PlayerPrefs.Save(); }
        public static void ResetAll() { foreach (var d in Items.All) if (d != null) PlayerPrefs.DeleteKey(Key(d.id)); PlayerPrefs.Save(); }
    }
}
