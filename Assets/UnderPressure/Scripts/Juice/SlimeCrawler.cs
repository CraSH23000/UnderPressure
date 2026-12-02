using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>
    /// The spout's slime on the move inside the pipes: a bulge of goo a bit fatter than the tube, with two glowing
    /// eyes looking where it's going, squeezing along a route of points. Pipes it passes wobble and squelch. At the
    /// end of the route it calls back (the outlet bursts), and GoHome sends it back the same way to its bulb.
    /// </summary>
    public class SlimeCrawler : MonoBehaviour
    {
        List<Vector3> points;
        List<PipePiece> pieces;
        float speed, dist, total, t;
        float[] cum;
        Action arrive;
        Transform body, eyes;
        PipePiece lastPiece;
        bool done;

        public static SlimeCrawler Create(List<Vector3> points, List<PipePiece> pieces, float speed, Action onArrive)
        {
            var go = new GameObject("SlimeCrawler");
            if (Game.LevelRoot != null) go.transform.SetParent(Game.LevelRoot, false);
            var c = go.AddComponent<SlimeCrawler>();
            c.speed = speed;
            c.Build();
            c.SetRoute(points, pieces, onArrive);
            return c;
        }

        void Build()
        {
            float S = Game.Config != null ? Game.Config.tileSize : 1.6f;
            float r = PipeBuilder.TubeRadius(S);
            var mat = Mats.LiquidMat(Mats.LiquidId, Mats.Liquid, Mats.LiquidGlow, 0.5f, 0.85f, 0f, true);
            body = Prims.Make(PrimitiveType.Sphere, transform, Vector3.zero, new Vector3(r * 3.1f, r * 2.8f, r * 3.8f), mat, null, "Bulge").transform;
            eyes = Prims.Empty("Eyes", transform, Vector3.zero).transform;
            var glow = Mats.Lit(new Color(1f, 0.95f, 0.6f), 0.5f, 0f, new Color(1f, 0.85f, 0.3f) * 3.5f);
            for (int s = -1; s <= 1; s += 2)
                Prims.Make(PrimitiveType.Sphere, eyes, new Vector3(s * r * 0.55f, r * 0.75f, r * 1.2f), Vector3.one * r * 0.55f, glow, null, "Eye");
        }

        void SetRoute(List<Vector3> pts, List<PipePiece> pcs, Action onArrive)
        {
            points = pts;
            pieces = pcs;
            arrive = onArrive;
            cum = new float[points.Count];
            for (int i = 1; i < points.Count; i++) cum[i] = cum[i - 1] + Vector3.Distance(points[i - 1], points[i]);
            total = cum[cum.Length - 1];
            dist = 0f;
            done = false;
            lastPiece = null;
            transform.position = points[0];
        }

        /// <summary>Back the way it came, to the bulb.</summary>
        public void GoHome(Action onHome)
        {
            var p = new List<Vector3>(points);
            var pc = new List<PipePiece>(pieces);
            p.Reverse();
            pc.Reverse();
            SetRoute(p, pc, () => { onHome?.Invoke(); Destroy(gameObject); });
        }

        void Update()
        {
            if (done || points == null || points.Count < 2) return;
            float dt = Time.deltaTime;
            t += dt;
            dist = Mathf.Min(total, dist + speed * dt);
            int i = Array.BinarySearch(cum, dist);
            if (i < 0) i = ~i;
            i = Mathf.Clamp(i, 1, points.Count - 1);
            float seg = cum[i] - cum[i - 1];
            float u = seg > 1e-5f ? (dist - cum[i - 1]) / seg : 1f;
            Vector3 pos = Vector3.Lerp(points[i - 1], points[i], u);
            Vector3 dir = points[i] - points[i - 1];
            transform.position = pos;
            if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized), 1f - Mathf.Exp(-12f * dt));
            // squeeze along: it bulges and narrows as it pushes through
            float pulse = Mathf.Sin(t * 9f);
            body.localScale = Vector3.Scale(new Vector3(1f + pulse * 0.08f, 1f + pulse * 0.08f, 1f - pulse * 0.12f), BaseScale);
            eyes.localScale = Vector3.one * (Mathf.Repeat(t, 3.2f) < 0.12f ? 0.2f : 1f); // a blink now and then

            var pc = pieces[i];
            if (pc != null && pc != lastPiece)
            {
                lastPiece = pc;
                pc.Spring.Squash(0.25f);
                Sfx.Play(Sfx.I != null ? Sfx.I.bloop : null, 0.45f, UnityEngine.Random.Range(0.45f, 0.6f));
            }
            if (dist >= total)
            {
                done = true;
                var a = arrive;
                arrive = null;
                a?.Invoke();
            }
        }

        Vector3 baseScale;
        Vector3 BaseScale
        {
            get
            {
                if (baseScale == Vector3.zero) baseScale = body.localScale;
                return baseScale;
            }
        }
    }
}
