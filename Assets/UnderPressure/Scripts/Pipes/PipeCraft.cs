using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>
    /// How a piece was made, purely for looks. Belt pieces are Factory (clean, off the assembly line); the workbench
    /// makes pieces in its recipe's tier: Bootleg (rigged together), Handmade (mostly normal, but you can tell), or
    /// Artisan (premium, made by a master of the craft). Add new looks at the end (saved as numbers in assets).
    /// </summary>
    public enum Craft { Factory, Bootleg, Handmade, Artisan }

    /// <summary>
    /// The craft looks, added on top of a piece's tubes (the tube's own surface shows the liquid filling, so it isn't
    /// tinted). Each tier has one signal that reads from the fixed camera: grey tape bands and rust for Bootleg, bright
    /// weld seams for Handmade, polished silver rings for Artisan, with finer detail on top for the closer cameras.
    /// </summary>
    public static class PipeCraft
    {
        static Material tape, rust, clamp, weld, paint, silver, copper;

        static void EnsureMats()
        {
            if (tape != null) return;
            tape = Mats.Lit(new Color(0.4f, 0.41f, 0.44f), 0.15f);
            rust = Mats.Lit(new Color(0.52f, 0.22f, 0.08f), 0.1f, 0.2f);
            clamp = Mats.Lit(new Color(0.7f, 0.72f, 0.75f), 0.7f, 0.9f);
            weld = Mats.Lit(new Color(0.35f, 0.38f, 0.45f), 0.8f, 0.9f);
            paint = Mats.Lit(new Color(0.95f, 0.62f, 0.12f), 0.35f);
            silver = Mats.Lit(new Color(0.9f, 0.92f, 0.95f), 0.95f, 1f, new Color(0.18f, 0.19f, 0.22f));
            copper = Mats.Lit(new Color(0.85f, 0.48f, 0.3f), 0.85f, 1f, new Color(0.2f, 0.08f, 0.03f));
        }

        /// <summary>Dress a piece's model for its craft tier. Decorations are kept per channel (a burst hides them).</summary>
        public static void Apply(PipeModel m, PipeType type, Craft craft, float S, int seed)
        {
            if (craft == Craft.Factory || m == null || type == PipeType.Drain) return;
            EnsureMats();
            var rng = new System.Random(seed);
            float r = PipeBuilder.TubeRadius(S);
            for (int ci = 0; ci < m.channels.Count; ci++)
            {
                var ch = m.channels[ci];
                var list = new List<GameObject>();
                m.decor[ci] = list;
                bool arm = ch.a == ch.b;
                switch (craft)
                {
                    case Craft.Bootleg: Bootleg(m.root, ch.points, r, S, rng, list, arm); break;
                    case Craft.Handmade: Handmade(m.root, ch.points, r, S, rng, list, arm); break;
                    case Craft.Artisan: Artisan(m.root, ch.points, r, S, list, arm); break;
                }
            }
            // flange rings: rusty (one or two, never matching), welded, or capped in silver
            int k = 0;
            foreach (var kv in m.openingParts)
            {
                if (kv.Value == null || kv.Value.Count == 0) continue;
                var flange = kv.Value[0].transform;
                Vector3 dv = DirUtil.ToVector3(kv.Key);
                Vector3 c = dv * S * 0.5f + Vector3.up * PipeBuilder.TubeHeight(S);
                if (craft == Craft.Bootleg && (k++ % 2 == 0 || rng.NextDouble() < 0.4))
                    Ring(m.root, c - dv * 0.035f * S, dv, r * 1.32f, 0.05f * S, rng.NextDouble() < 0.5 ? rust : copper, null);
                else if (craft == Craft.Handmade)
                    Ring(m.root, c - dv * 0.08f * S, dv, r * 1.1f, 0.025f * S, weld, null);
                else if (craft == Craft.Artisan)
                    Ring(m.root, c - dv * 0.035f * S, dv, r * 1.34f, 0.055f * S, silver, null);
            }
            // the artisan's maker's mark, stamped on the base plate's corner
            if (craft == Craft.Artisan && m.baseRoot != null)
            {
                var mark = Prims.Make(PrimitiveType.Cylinder, m.baseRoot, new Vector3(0.3f * S, 0.045f, -0.3f * S), new Vector3(0.12f * S, 0.006f, 0.12f * S), silver, null, "MakersMark");
                Prims.Make(PrimitiveType.Cube, mark.transform, new Vector3(0, 1.2f, 0), new Vector3(0.5f, 1f, 0.12f), copper, Quaternion.Euler(0, 45, 0), "Stamp");
            }
        }

        static void Point(Vector3[] pts, float t, out Vector3 p, out Vector3 tangent)
        {
            p = PipeBuilder.Eval(pts, t);
            tangent = PipeBuilder.Eval(pts, Mathf.Min(1f, t + 0.02f)) - PipeBuilder.Eval(pts, Mathf.Max(0f, t - 0.02f));
            if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
            tangent.Normalize();
        }

        /// <summary>A short band around the tube at p, along its direction.</summary>
        static GameObject Ring(Transform root, Vector3 p, Vector3 along, float radius, float width, Material mat, List<GameObject> list, float tiltDeg = 0f)
        {
            var dir = Quaternion.AngleAxis(tiltDeg, Vector3.Cross(along, Vector3.up).sqrMagnitude > 1e-6f ? Vector3.Cross(along, Vector3.up) : Vector3.right) * along;
            var go = Prims.Segment(root, p - dir * width * 0.5f, p + dir * width * 0.5f, radius, mat, 1f);
            go.name = "Craft";
            list?.Add(go);
            return go;
        }

        /// <summary>Rigged together: duct tape bands (crooked), rust patches, a hose clamp.</summary>
        static void Bootleg(Transform root, Vector3[] pts, float r, float S, System.Random rng, List<GameObject> list, bool arm)
        {
            int bands = arm ? 1 : 2 + rng.Next(2);
            for (int i = 0; i < bands; i++)
            {
                float t = arm ? 0.45f : 0.2f + (float)rng.NextDouble() * 0.6f;
                Point(pts, t, out var p, out var tan);
                Ring(root, p, tan, r * 1.1f, (0.07f + (float)rng.NextDouble() * 0.05f) * S, tape, list, (float)rng.NextDouble() * 24f - 12f);
            }
            int patches = arm ? 2 : 3 + rng.Next(2);
            for (int i = 0; i < patches; i++)
            {
                float t = 0.1f + (float)rng.NextDouble() * 0.8f;
                Point(pts, t, out var p, out var tan);
                var side = Vector3.Cross(Vector3.up, tan).normalized;
                float ang = (float)rng.NextDouble() * 140f - 70f; // somewhere on the top half
                var outward = Quaternion.AngleAxis(ang, tan) * Vector3.up;
                var patch = Prims.Make(PrimitiveType.Sphere, root, p + outward * r * 0.88f, new Vector3(r * 1.3f, r * 0.3f, r * 1.05f), rust,
                    Quaternion.LookRotation(tan, outward), "Craft");
                list.Add(patch);
            }
            if (!arm || rng.NextDouble() < 0.5)
            {
                Point(pts, 0.88f, out var p, out var tan);
                var c = Ring(root, p, tan, r * 1.14f, 0.025f * S, clamp, list);
                // the clamp's screw housing
                list.Add(Prims.Make(PrimitiveType.Cube, root, p + Vector3.up * r * 1.15f, new Vector3(0.05f * S, 0.035f * S, 0.035f * S), clamp, Quaternion.LookRotation(tan), "Craft"));
            }
        }

        /// <summary>Not off an assembly line: a weld bead along the top, and a hand-painted stripe, a bit crooked.</summary>
        static void Handmade(Transform root, Vector3[] pts, float r, float S, System.Random rng, List<GameObject> list, bool arm)
        {
            int beads = arm ? 2 : 5;
            for (int i = 0; i <= beads; i++)
            {
                float t = 0.08f + 0.84f * i / beads;
                Point(pts, t, out var p, out var tan);
                float wob = ((float)rng.NextDouble() - 0.5f) * 0.25f * r; // a human hand
                var side = Vector3.Cross(Vector3.up, tan).normalized;
                list.Add(Prims.Make(PrimitiveType.Sphere, root, p + Vector3.up * r * 0.97f + side * wob, new Vector3(r * 0.34f, r * 0.22f, r * 0.5f), weld,
                    Quaternion.LookRotation(tan), "Craft"));
            }
            if (!arm)
            {
                float t = 0.42f + (float)rng.NextDouble() * 0.16f; // a bit off centre
                Point(pts, t, out var p, out var tan);
                Ring(root, p, tan, r * 1.03f, 0.05f * S, paint, list, (float)rng.NextDouble() * 12f - 6f);
            }
        }

        /// <summary>A master's work: polished silver trim rings, and a fine copper inlay between them.</summary>
        static void Artisan(Transform root, Vector3[] pts, float r, float S, List<GameObject> list, bool arm)
        {
            float[] at = arm ? new[] { 0.5f } : new[] { 0.22f, 0.5f, 0.78f };
            foreach (float t in at)
            {
                Point(pts, t, out var p, out var tan);
                Ring(root, p, tan, r * 1.09f, 0.045f * S, silver, list);
                Ring(root, p + tan * 0.04f * S, tan, r * 1.05f, 0.012f * S, copper, list);
                Ring(root, p - tan * 0.04f * S, tan, r * 1.05f, 0.012f * S, copper, list);
            }
        }
    }
}
