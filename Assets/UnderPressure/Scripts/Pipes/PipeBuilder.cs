using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>One liquid path through a piece, between two (local) openings.</summary>
    public class PipeChannel
    {
        public Dir a, b;
        public Vector3[] points;      // local path from opening a to opening b
        public Renderer[][] segments; // per path segment, the renderers that change color as it fills
        public float fill;            // 0..1
        public bool fromA = true;     // which end the liquid entered from
        public bool Full => fill >= 0.999f;
    }

    /// <summary>The procedural placeholder geometry for one pipe piece.</summary>
    public class PipeModel
    {
        public Transform root;
        public PipeType type;
        public float topHeight;
        public Renderer plate;
        public Transform baseRoot;                     // plate + bolts: only shown once the piece is installed
        public readonly List<Renderer> flanges = new List<Renderer>();
        public readonly List<PipeChannel> channels = new List<PipeChannel>();
        public readonly List<Transform> staples = new List<Transform>();
        public readonly Dictionary<Dir, Transform> clamps = new Dictionary<Dir, Transform>();
        /// <summary>Each opening's flange and dark mouth disc (local direction), e.g. to blow a cross's bridge away.</summary>
        public readonly Dictionary<Dir, List<GameObject>> openingParts = new Dictionary<Dir, List<GameObject>>();
        /// <summary>Craft-tier decorations on each channel (PipeCraft), hidden with it when it bursts.</summary>
        public readonly Dictionary<int, List<GameObject>> decor = new Dictionary<int, List<GameObject>>();
        /// <summary>A merge piece's inlet caps (local direction): shut until a pipe is joined on that side.</summary>
        public readonly Dictionary<Dir, Transform> caps = new Dictionary<Dir, Transform>();
    }

    public static class PipeBuilder
    {
        public const int Segments = 8;

        public static float TubeRadius(float S) => 0.13f * S;
        public static float TubeHeight(float S) => 0.2f * S;
        public static float BridgeBump(float S) => 0.22f * S;
        /// <summary>How far the lower channel of a cross dips under the bridge (into a trench in the plate).</summary>
        public static float CrossDip(float S) => 0.065f * S;

        public static float TopHeight(PipeType t, float S) =>
            t == PipeType.Drain ? 0.08f :
            t == PipeType.Outlet ? OutletCenterY(S) + OutletRadius(S) + 0.05f * S :
            TubeHeight(S) + TubeRadius(S) + (t == PipeType.Cross ? BridgeBump(S) : t == PipeType.Filter ? 0.16f * S : t == PipeType.Merge ? 0.06f * S : 0f);

        /// <summary>The outlet's portal: its ring's radius and the height of its middle.</summary>
        public static float OutletRadius(float S) => 0.27f * S;
        public static float OutletCenterY(float S) => 0.36f * S;

        /// <summary>A merge piece's outlet, in local space (the other three sides are inlets).</summary>
        public const Dir MergeOutlet = Dir.S;

        /// <summary>Half the width of a drain's grate (the hole in the middle of its tile).</summary>
        public static float DrainHalf(float S) => 0.27f * S;

        /// <summary>The filter's canister in the middle of the T (the arms stop at its wall).</summary>
        public static float CanisterRadius(float S) => 0.17f * S;

        // an 'arm' channel runs from opening a into the middle of the piece (the filter's T)
        struct ChannelDef { public Dir a, b; public float bump; public bool arm; }

        static List<ChannelDef> Defs(PipeType t, float S)
        {
            var list = new List<ChannelDef>();
            switch (t)
            {
                case PipeType.Straight: list.Add(new ChannelDef { a = Dir.N, b = Dir.S }); break;
                case PipeType.Corner: list.Add(new ChannelDef { a = Dir.N, b = Dir.E }); break;
                case PipeType.Cross:
                    list.Add(new ChannelDef { a = Dir.N, b = Dir.S, bump = -CrossDip(S) });   // dips under...
                    list.Add(new ChannelDef { a = Dir.E, b = Dir.W, bump = BridgeBump(S) }); // ...so the bridge can arch gently over
                    break;
                case PipeType.Filter:
                    // a T: three arms into a canister. Liquid fills the arm it came in by, then splits out the other two
                    foreach (var d in new[] { Dir.N, Dir.E, Dir.W }) list.Add(new ChannelDef { a = d, b = d, arm = true });
                    break;
                case PipeType.Merge:
                    // three inlets and an outlet, all arms into a hub: whatever comes in leaves by the outlet (S)
                    foreach (var d in new[] { Dir.N, Dir.E, Dir.W, Dir.S }) list.Add(new ChannelDef { a = d, b = d, arm = true });
                    break;
                case PipeType.Outlet:
                    // one inlet (N) running into the portal
                    list.Add(new ChannelDef { a = Dir.N, b = Dir.N, arm = true });
                    break;
                case PipeType.Drain:
                    // a grate on the floor: liquid pours off a neighbour's open end, from any side, and down the hole
                    foreach (var d in new[] { Dir.N, Dir.E, Dir.S, Dir.W }) list.Add(new ChannelDef { a = d, b = d, arm = true });
                    break;
            }
            return list;
        }

        /// <summary>Local-space centreline from the middle of edge a to the middle of edge b.</summary>
        public static Vector3[] Path(Dir a, Dir b, float S, float h, float bump, int n)
        {
            var pts = new Vector3[n + 1];
            Vector3 pa = DirUtil.ToVector3(a) * S * 0.5f;
            Vector3 pb = DirUtil.ToVector3(b) * S * 0.5f;
            bool straight = DirUtil.Opposite(a) == b;
            Vector3 corner = pa + pb;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                Vector3 p = straight ? Vector3.Lerp(pa, pb, t) : corner + Vector3.Slerp(pa - corner, pb - corner, t);
                p.y = h + bump * Profile(t);
                pts[i] = p;
            }
            return pts;
        }

        /// <summary>0 at the ends, 1 in the middle. Flat for the first/last 12% so the tube leaves each flange dead level.</summary>
        public static float Profile(float t)
        {
            const float e = 0.12f;
            float u = Mathf.Clamp01((t - e) / (1f - 2f * e));
            float s = Mathf.Sin(Mathf.PI * u);
            return s * s * (3f - 2f * s);
        }

        /// <summary>Direction of travel along a channel path at point i (ends point straight in/out of the edges).</summary>
        static Vector3 Tangent(Vector3[] pts, int i, Dir a, Dir b)
        {
            if (i == 0) return -DirUtil.ToVector3(a);
            if (i == pts.Length - 1) return DirUtil.ToVector3(b);
            return (pts[i + 1] - pts[i - 1]).normalized;
        }

        static readonly Dictionary<string, Mesh> tubeCache = new Dictionary<string, Mesh>();

        /// <summary>
        /// One open tube section between two rings, each perpendicular to the path there. Neighbouring sections
        /// share their rings exactly, so bends are seamless (no joint spheres bulging out).
        /// </summary>
        static Mesh TubeMesh(string key, Vector3 a, Vector3 b, Vector3 ta, Vector3 tb, float r)
        {
            if (tubeCache.TryGetValue(key, out var cached) && cached != null) return cached;
            const int sides = 18;
            var verts = new Vector3[(sides + 1) * 2];
            var norms = new Vector3[verts.Length];
            var tris = new int[sides * 6];
            for (int ring = 0; ring < 2; ring++)
            {
                Vector3 c = ring == 0 ? a : b, t = ring == 0 ? ta : tb;
                Vector3 side = Vector3.Cross(Vector3.up, t);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                side.Normalize();
                Vector3 up = Vector3.Cross(t, side).normalized;
                for (int k = 0; k <= sides; k++)
                {
                    float ang = k / (float)sides * Mathf.PI * 2f;
                    Vector3 n = side * Mathf.Cos(ang) + up * Mathf.Sin(ang);
                    verts[ring * (sides + 1) + k] = c + n * r;
                    norms[ring * (sides + 1) + k] = n;
                }
            }
            for (int k = 0; k < sides; k++)
            {
                int i0 = k, i1 = k + 1, j0 = sides + 1 + k, j1 = sides + 2 + k;
                int o = k * 6;
                // clockwise seen from outside (Unity's front face)
                tris[o] = i0; tris[o + 1] = i1; tris[o + 2] = j0;
                tris[o + 3] = i1; tris[o + 4] = j1; tris[o + 5] = j0;
            }
            var m = new Mesh { name = "Tube" };
            m.vertices = verts;
            m.normals = norms;
            m.triangles = tris;
            m.RecalculateBounds();
            tubeCache[key] = m;
            return m;
        }

        public static Vector3 Eval(Vector3[] pts, float t)
        {
            t = Mathf.Clamp01(t) * (pts.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(t), pts.Length - 2);
            return Vector3.Lerp(pts[i], pts[i + 1], t - i);
        }

        public static PipeModel Build(PipeType type, Transform parent, float S, Material overrideMat = null)
        {
            var m = new PipeModel { type = type, topHeight = TopHeight(type, S) };
            m.root = Prims.Empty("Model", parent, Vector3.zero).transform;
            if (type == PipeType.Pex) return PexModel(m, S, overrideMat);
            float r = TubeRadius(S), h = TubeHeight(S);

            var body = overrideMat != null ? overrideMat : Mats.FillMat(0);
            var flange = overrideMat != null ? overrideMat : Mats.Lit(Mats.PipeFlange, 0.55f, 0.4f);
            var clamp = overrideMat != null ? overrideMat : Mats.Lit(Mats.Clamp, 0.85f, 0.9f, Mats.Clamp * 0.15f);
            var staple = overrideMat != null ? overrideMat : Mats.Lit(Mats.Staple, 0.45f, 0.7f);
            var plate = overrideMat != null ? overrideMat : Mats.Lit(Mats.Plate, 0.3f);

            // Base plate + corner bolts (a cross gets a trench down the middle for the dipping channel)
            m.baseRoot = Prims.Empty("Base", m.root, Vector3.zero).transform;
            if (type == PipeType.Cross)
            {
                float trench = r * 1.3f, half = 0.45f * S;
                float w = half - trench;
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    var half1 = Prims.Make(PrimitiveType.Cube, m.baseRoot, new Vector3(sx * (trench + w * 0.5f), 0.02f, 0), new Vector3(w, 0.04f, 0.9f * S), plate, null, "Plate");
                    if (m.plate == null) m.plate = half1.GetComponent<Renderer>();
                    else half1.GetComponent<Renderer>().sharedMaterial = plate;
                }
                Prims.Make(PrimitiveType.Cube, m.baseRoot, new Vector3(0, 0.004f, 0), new Vector3(trench * 2f, 0.008f, 0.9f * S),
                    overrideMat != null ? overrideMat : Mats.Lit(Theme.Ink, 0.3f), null, "Trench");
            }
            else
                m.plate = Prims.Make(PrimitiveType.Cube, m.baseRoot, new Vector3(0, 0.02f, 0), new Vector3(0.9f * S, 0.04f, 0.9f * S), plate, null, "Plate")
                    .GetComponent<Renderer>();
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                Prims.Make(PrimitiveType.Cylinder, m.baseRoot, new Vector3(sx * 0.38f * S, 0.05f, sz * 0.38f * S),
                    new Vector3(0.09f, 0.015f, 0.09f), staple, null, "Bolt");

            bool drain = type == PipeType.Drain;
            if (drain) DrainGrate(m, S, overrideMat);
            var openings = new HashSet<Dir>();
            int ci = 0;
            foreach (var def in Defs(type, S))
            {
                var ch = new PipeChannel { a = def.a, b = def.b };
                ch.points = drain ? PourPath(def.a, S, h, Segments) : def.arm ? ArmPath(def.a, S, h, Segments) : Path(def.a, def.b, S, h, def.bump, Segments);
                ch.segments = new Renderer[Segments][];
                for (int i = 0; i < Segments; i++)
                {
                    // the tube starts/ends a little inside each flange, so its open end never shows
                    Vector3 ta = drain ? (ch.points[i + 1] - ch.points[i]).normalized : def.arm ? -DirUtil.ToVector3(def.a) : Tangent(ch.points, i, def.a, def.b);
                    Vector3 tb = drain ? (i + 2 < ch.points.Length ? ch.points[i + 2] - ch.points[i] : ch.points[i + 1] - ch.points[i]).normalized
                        : def.arm ? -DirUtil.ToVector3(def.a) : Tangent(ch.points, i + 1, def.a, def.b);
                    Vector3 a = ch.points[i], b = ch.points[i + 1];
                    if (i == 0) a += ta * 0.03f * S;
                    if (i == Segments - 1 && !def.arm) b -= tb * 0.03f * S;
                    var go = new GameObject("Tube");
                    go.transform.SetParent(m.root, false);
                    // a drain's "tube" is the falling stream itself: thinner, and only shown once liquid pours (SetChannelFill)
                    go.AddComponent<MeshFilter>().sharedMesh = TubeMesh($"{type}|{ci}|{i}|{S:0.###}", a, b, ta, tb, drain ? r * 0.55f : r);
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = body;
                    if (drain) mr.enabled = false;
                    ch.segments[i] = new Renderer[] { mr };
                }
                ci++;
                m.channels.Add(ch);
                openings.Add(def.a);
                openings.Add(def.b);
            }

            // Flanges (always) and gold clamps (only when latched to the network) at every opening. (A drain has none:
            // the liquid just pours in over its edge.)
            if (drain) return m;
            foreach (var d in openings)
            {
                Vector3 dv = DirUtil.ToVector3(d);
                Vector3 edge = dv * S * 0.5f + Vector3.up * h;
                var flangeGo = Prims.Segment(m.root, edge - dv * 0.07f * S, edge, r * 1.25f, flange, 1f);
                m.flanges.Add(flangeGo.GetComponent<Renderer>());
                // the pipe's opening: a dark disc just proud of the flange face (it tucks inside a neighbour's flange)
                var mouth = Prims.Segment(m.root, edge - dv * 0.004f, edge + dv * 0.012f, r * 0.82f, overrideMat != null ? overrideMat : Mats.Lit(Theme.Ink, 0.4f), 1f);
                m.openingParts[d] = new List<GameObject> { flangeGo.gameObject, mouth.gameObject };

                var clampRoot = Prims.Empty("Clamp_" + d, m.root, edge - dv * 0.085f * S).transform;
                clampRoot.localRotation = Quaternion.LookRotation(dv);
                Prims.Make(PrimitiveType.Cylinder, clampRoot, Vector3.zero, new Vector3(r * 2.9f, 0.06f * S, r * 2.9f), clamp,
                    Quaternion.Euler(90, 0, 0), "Ring");
                Prims.Make(PrimitiveType.Cube, clampRoot, new Vector3(0, r * 1.5f, 0), new Vector3(0.12f, 0.1f, 0.1f), clamp, null, "Latch");
                clampRoot.gameObject.SetActive(false);
                m.clamps[d] = clampRoot;
            }

            if (type == PipeType.Filter) FilterCanister(m.root, S, h, r, flange, clamp, overrideMat);
            if (type == PipeType.Merge) MergeHub(m, S, h, r, flange, overrideMat);
            if (type == PipeType.Outlet) OutletPortal(m, S, h, r, flange, overrideMat);

            // Ground brackets ("staples") that tie an unconnected piece to its tile.
            var ch0 = m.channels[0];
            float[] stapleTs = type == PipeType.Corner || type == PipeType.Filter || type == PipeType.Merge || type == PipeType.Outlet ? new[] { 0.5f } : type == PipeType.Cross ? new[] { 0.18f, 0.82f } : new[] { 0.3f, 0.7f };
            foreach (float t in stapleTs)
            {
                Vector3 p = Eval(ch0.points, t);
                Vector3 tangent = Eval(ch0.points, t + 0.02f) - Eval(ch0.points, t - 0.02f);
                tangent.y = 0;
                m.staples.Add(MakeStaple(m.root, p, tangent.normalized, r, h, staple));
            }
            return m;
        }

        /// <summary>
        /// PEX tubing as a piece: a coil (carried, on the belt, on a shelf). It has no channels until it's laid (see
        /// PexPiece). With an override material (the placement ghost) it's one fitting on the north edge instead, which
        /// the piece's rotation turns to the edge it'll clamp on.
        /// </summary>
        static PipeModel PexModel(PipeModel m, float S, Material overrideMat)
        {
            m.topHeight = 0.32f * S;
            m.baseRoot = Prims.Empty("Base", m.root, Vector3.zero).transform; // nothing to deploy: a fitting brings its own plate
            if (overrideMat != null)
            {
                var f = PexTube.FittingParts(m.root, S, overrideMat, false);
                f.localPosition = new Vector3(0f, TubeHeight(S), S * 0.5f);
                f.localRotation = Quaternion.LookRotation(Vector3.back);
                return m;
            }
            var coil = PexTube.CoilModel(m.root, S);
            coil.transform.localPosition = Vector3.up * 0.12f * S;
            m.flanges.AddRange(coil.Brass);
            return m;
        }

        /// <summary>
        /// The outlet: a small portal standing on a steel foot, facing its inlet, ringed in steel with hazard studs.
        /// The swirl is a glowing violet disc (it spins, see OutletDisplay).
        /// </summary>
        static void OutletPortal(PipeModel m, float S, float h, float r, Material flange, Material overrideMat)
        {
            float R = OutletRadius(S), cy = OutletCenterY(S);
            var steel = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.55f, 0.57f, 0.63f), 0.7f, 0.85f);
            var glow = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.55f, 0.3f, 1f), 0.6f, 0f, new Color(0.45f, 0.15f, 1f) * 2.2f);
            var core = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.12f, 0.05f, 0.25f), 0.8f, 0f, new Color(0.2f, 0.05f, 0.5f));
            Prims.Make(PrimitiveType.Cube, m.root, new Vector3(0, 0.07f, -0.06f * S), new Vector3(0.5f * S, 0.07f, 0.22f * S), steel, null, "Foot");
            Prims.Make(PrimitiveType.Cube, m.root, new Vector3(0, cy * 0.5f, -0.1f * S), new Vector3(0.08f * S, cy, 0.08f * S), steel, null, "Post");
            // the swirl (facing north, toward the inlet), and its dark core behind
            var swirl = Prims.Empty("Swirl", m.root, new Vector3(0, cy, -0.02f * S)).transform;
            Prims.Make(PrimitiveType.Cylinder, swirl, Vector3.zero, new Vector3(R * 1.9f, 0.01f, R * 1.9f), glow, Quaternion.Euler(90, 0, 0), "Disc");
            for (int i = 0; i < 3; i++) // swirl arms: thin bars that spin with it
                Prims.Make(PrimitiveType.Cube, swirl, new Vector3(0, 0, 0.012f), new Vector3(R * 1.6f, 0.025f * S, 0.006f), core, Quaternion.Euler(0, 0, i * 60f), "Arm");
            Prims.Make(PrimitiveType.Cylinder, m.root, new Vector3(0, cy, -0.04f * S), new Vector3(R * 1.95f, 0.01f, R * 1.95f), core, Quaternion.Euler(90, 0, 0), "Core");
            // the steel ring, in segments
            const int segs = 16;
            for (int i = 0; i < segs; i++)
            {
                float a0 = i * Mathf.PI * 2f / segs, a1 = (i + 1) * Mathf.PI * 2f / segs;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * R, cy + Mathf.Sin(a0) * R, -0.02f * S);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * R, cy + Mathf.Sin(a1) * R, -0.02f * S);
                Prims.Segment(m.root, p0, p1, 0.035f * S, steel, 1.15f);
            }
        }

        /// <summary>
        /// The merge piece's hub: a squat junction box with a hazard-orange arrow on top pointing at the outlet, an
        /// orange band on the outlet arm, and a steel cap on each inlet's mouth (shown until a pipe is joined there).
        /// </summary>
        static void MergeHub(PipeModel m, float S, float h, float r, Material flange, Material overrideMat)
        {
            float hr = CanisterRadius(S) * 1.05f, top = h + r + 0.06f * S;
            var body = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.7f, 0.73f, 0.78f), 0.75f, 0.85f);
            var orange = overrideMat != null ? overrideMat : Mats.Lit(new Color(1f, 0.55f, 0.1f), 0.5f, 0f, new Color(0.9f, 0.4f, 0.05f) * 0.8f);
            var capMat = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.42f, 0.45f, 0.5f), 0.6f, 0.9f);
            float mid = (top + 0.05f) * 0.5f;
            Prims.Make(PrimitiveType.Cylinder, m.root, new Vector3(0, mid, 0), new Vector3(hr * 2f, (top - 0.05f) * 0.5f, hr * 2f), body, null, "Hub");
            Prims.Make(PrimitiveType.Cylinder, m.root, new Vector3(0, top, 0), new Vector3(hr * 2.1f, 0.012f * S, hr * 2.1f), flange, null, "HubCap");
            // the arrow, flat on top, pointing at the outlet
            Vector3 o = DirUtil.ToVector3(MergeOutlet);
            var look = Quaternion.LookRotation(o);
            Prims.Make(PrimitiveType.Cube, m.root, o * -hr * 0.25f + Vector3.up * (top + 0.02f), new Vector3(0.05f * S, 0.015f, hr * 1.0f), orange, look, "ArrowShaft");
            Prims.Make(PrimitiveType.Cube, m.root, o * hr * 0.45f + Vector3.up * (top + 0.02f), new Vector3(0.1f * S, 0.015f, 0.1f * S), orange, look * Quaternion.Euler(0, 45, 0), "ArrowHead");
            // the outlet arm gets an orange band, so it reads as the way out from any angle
            Vector3 band = o * S * 0.3f + Vector3.up * h;
            Prims.Segment(m.root, band - o * 0.03f * S, band + o * 0.03f * S, r * 1.12f, orange, 1f);
            // inlet caps: a steel disc over each inlet's mouth
            foreach (var d in new[] { Dir.N, Dir.E, Dir.W })
            {
                Vector3 dv = DirUtil.ToVector3(d), edge = dv * S * 0.5f + Vector3.up * h;
                var cap = Prims.Empty("Cap_" + d, m.root, edge).transform;
                cap.localRotation = Quaternion.LookRotation(dv);
                Prims.Make(PrimitiveType.Cylinder, cap, new Vector3(0, 0, 0.008f), new Vector3(r * 2.3f, 0.012f * S, r * 2.3f), capMat, Quaternion.Euler(90, 0, 0), "Disc");
                Prims.Make(PrimitiveType.Cube, cap, new Vector3(0, 0, 0.022f), new Vector3(r * 1.4f, r * 0.35f, 0.012f * S), capMat, null, "Grip");
                m.caps[d] = cap;
            }
        }

        /// <summary>A drain's pour: off the neighbour's open end at tube height, arcing down into the grate.</summary>
        static Vector3[] PourPath(Dir a, float S, float h, int n)
        {
            var pts = new Vector3[n + 1];
            Vector3 dv = DirUtil.ToVector3(a);
            Vector3 pa = dv * S * 0.5f, pc = dv * DrainHalf(S) * 0.35f;
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                var p = Vector3.Lerp(pa, pc, Mathf.Sqrt(t)); // shoots out, then falls
                p.y = Mathf.Lerp(h, -0.05f, t * t);
                pts[i] = p;
            }
            return pts;
        }

        /// <summary>
        /// The drain: a dark hole with a steel rim and grate bars, sitting on the floor (it shows in your hands too, so
        /// it isn't part of the base plate). The rim counts as its flanges, so it lights up when highlighted.
        /// </summary>
        static void DrainGrate(PipeModel m, float S, Material overrideMat)
        {
            float g = DrainHalf(S), rim = 0.05f * S, y = 0.045f;
            var steel = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.55f, 0.58f, 0.63f), 0.7f, 0.85f);
            var hole = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.03f, 0.03f, 0.04f), 0.6f);
            Prims.Make(PrimitiveType.Cube, m.root, new Vector3(0, y, 0), new Vector3(g * 2f, 0.012f, g * 2f), hole, null, "DrainHole");
            for (int s = -1; s <= 1; s += 2)
            {
                m.flanges.Add(Prims.Make(PrimitiveType.Cube, m.root, new Vector3(s * (g + rim * 0.5f), y + 0.01f, 0), new Vector3(rim, 0.035f, g * 2f + rim * 2f), steel, null, "Rim").GetComponent<Renderer>());
                m.flanges.Add(Prims.Make(PrimitiveType.Cube, m.root, new Vector3(0, y + 0.01f, s * (g + rim * 0.5f)), new Vector3(g * 2f, 0.035f, rim), steel, null, "Rim").GetComponent<Renderer>());
            }
            const int bars = 5;
            for (int i = 0; i < bars; i++)
            {
                float x = -g + (i + 1) * (g * 2f / (bars + 1));
                Prims.Make(PrimitiveType.Cube, m.root, new Vector3(x, y + 0.012f, 0), new Vector3(0.025f * S, 0.02f, g * 2f), steel, null, "GrateBar");
            }
            Prims.Make(PrimitiveType.Cube, m.root, new Vector3(0, y + 0.014f, 0), new Vector3(g * 2f, 0.016f, 0.025f * S), steel, null, "GrateCross");
        }

        /// <summary>A straight run from the middle of edge 'a' in to the canister wall.</summary>
        static Vector3[] ArmPath(Dir a, float S, float h, int n)
        {
            var pts = new Vector3[n + 1];
            Vector3 pa = DirUtil.ToVector3(a) * S * 0.5f;
            Vector3 pc = DirUtil.ToVector3(a) * CanisterRadius(S) * 0.6f;
            for (int i = 0; i <= n; i++)
            {
                var p = Vector3.Lerp(pa, pc, i / (float)n);
                p.y = h;
                pts[i] = p;
            }
            return pts;
        }

        /// <summary>The filter's canister: a glass cylinder with a striped cartridge inside, metal caps and a handle.</summary>
        static void FilterCanister(Transform root, float S, float h, float r, Material flange, Material clamp, Material overrideMat)
        {
            float cr = CanisterRadius(S), top = h + r + 0.16f * S, bottom = 0.05f;
            var cap = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.75f, 0.78f, 0.82f), 0.85f, 0.9f);
            var glass = overrideMat != null ? overrideMat : Mats.Transparent(new Color(0.8f, 0.92f, 1f, 0.3f));
            var cartridge = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.95f, 0.95f, 0.92f), 0.3f);
            var pleat = overrideMat != null ? overrideMat : Mats.Lit(new Color(0.3f, 0.6f, 0.95f), 0.4f);
            float mid = (top + bottom) * 0.5f, len = top - bottom;
            Prims.Make(PrimitiveType.Cylinder, root, new Vector3(0, mid, 0), new Vector3(cr * 2f, len * 0.5f, cr * 2f), glass, null, "CanisterGlass");
            Prims.Make(PrimitiveType.Cylinder, root, new Vector3(0, mid, 0), new Vector3(cr * 1.2f, len * 0.42f, cr * 1.2f), cartridge, null, "Cartridge");
            for (int i = 0; i < 4; i++) // pleat bands
                Prims.Make(PrimitiveType.Cylinder, root, new Vector3(0, bottom + len * (0.2f + i * 0.2f), 0), new Vector3(cr * 1.25f, 0.012f * S, cr * 1.25f), pleat, null, "Pleat");
            Prims.Make(PrimitiveType.Cylinder, root, new Vector3(0, top, 0), new Vector3(cr * 2.2f, 0.035f * S, cr * 2.2f), cap, null, "CapTop");
            Prims.Make(PrimitiveType.Cylinder, root, new Vector3(0, bottom + 0.02f, 0), new Vector3(cr * 2.2f, 0.03f * S, cr * 2.2f), cap, null, "CapBottom");
            Prims.Make(PrimitiveType.Cube, root, new Vector3(0, top + 0.05f * S, 0), new Vector3(cr * 1.4f, 0.05f * S, 0.05f * S), clamp, null, "Handle");
        }

        static Transform MakeStaple(Transform parent, Vector3 p, Vector3 tangent, float r, float h, Material mat)
        {
            var root = Prims.Empty("Staple", parent, new Vector3(p.x, 0f, p.z)).transform;
            root.localRotation = Quaternion.LookRotation(tangent);
            float height = h + r + 0.035f;
            float off = r + 0.04f;
            for (int s = -1; s <= 1; s += 2)
            {
                Prims.Make(PrimitiveType.Cube, root, new Vector3(s * off, height * 0.5f, 0), new Vector3(0.05f, height, 0.08f), mat);
                // feet sit ON the base plate (top at 0.04), not flush with it, so they don't z-fight
                Prims.Make(PrimitiveType.Cube, root, new Vector3(s * (off + 0.04f), 0.055f, 0), new Vector3(0.14f, 0.03f, 0.16f), mat);
            }
            Prims.Make(PrimitiveType.Cube, root, new Vector3(0, height, 0), new Vector3(off * 2f + 0.05f, 0.05f, 0.08f), mat);
            root.gameObject.SetActive(false);
            return root;
        }
    }
}
