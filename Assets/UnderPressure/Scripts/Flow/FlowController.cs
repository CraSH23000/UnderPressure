using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>
    /// Moves the liquid from the spout through connected pipes, one channel at a time.
    /// Fires events; GameManager turns them into money and fanfare.
    /// </summary>
    public class FlowController : MonoBehaviour
    {
        public event Action<PipePiece> PieceFilled;
        /// <summary>
        /// Liquid crossed a cross piece for the second time. The int is how many already-finished loops are
        /// nested inside this one (opened after it opened, closed before it closed).
        /// </summary>
        public event Action<PipePiece, int> LoopCompleted;
        public event Action<Vector3, Vector3> Spilled;
        /// <summary>More streams that leaked in the same moment as the one in Spilled (position, direction, what leaked).
        /// Raised right after Spilled, once per extra leak.</summary>
        public event Action<Vector3, Vector3, LiquidGrade> AlsoSpilled;
        /// <summary>The last stream poured into a drain: nothing is flowing any more, so the round is over without a spill
        /// (position of that drain).</summary>
        public event Action<Vector3> AllDrained;
        /// <summary>One stream poured into a drain and is gone (position of the drain, what it was).</summary>
        public event Action<Vector3, LiquidGrade> StreamDrained;
        /// <summary>An outlet's balance crossed a whole dollar: add this much to the round's money (negative = it charged).</summary>
        public event Action<PipePiece, long> OutletMoney;
        /// <summary>Every stream ends in an outlet: the spout's slime is furious (and about to climb into the pipes).</summary>
        public event Action SlimeMad;
        /// <summary>The slime has left its bulb and is crawling through the pipes.</summary>
        public event Action SlimeLeft;
        /// <summary>The slime made it back to its bulb (after bursting an outlet's connection).</summary>
        public event Action SlimeHome;
        /// <summary>0 = calm, 1 = furious in its bulb, 2 = crawling through the pipes to an outlet.</summary>
        public int SlimeMood { get; private set; }
        /// <summary>The round ended with the slime bursting an outlet's connection (read in Spilled).</summary>
        public bool LastBurstSlime { get; private set; }

        enum Phase { Idle, Spout, Piece, Done }

        /// <summary>One stream's leading edge. Filters split a stream into two fronts; any front that can't go on
        /// leaks and ends the round.</summary>
        class Front
        {
            public bool spout;              // still coming out of the spout
            public float t;
            public PipePiece piece;
            public int channel;
            public bool fromA, loopPending;
            public bool filterIn;           // filling a filter's input arm (splits when it reaches the canister)
            public bool drainIn;            // pouring into a drain (the stream ends when it gets there)
            public bool mergeIn;            // filling a merge piece's inlet (carries on out of its outlet, or mixes into what's there)
            public bool outletIn;           // filling an outlet's inlet arm (parks there once it reaches the portal)
            public bool parked;             // pouring into an outlet for good: billed per pipe, never moves again
            public readonly HashSet<PipePiece> merges = new HashSet<PipePiece>(); // merge pieces this stream came out of
            public Front partner;           // another stream filling this same channel from the other end: they'll meet and burst it
            public Dir exitDir;
            public Vector2Int cell;
            public LiquidGrade grade;
            public float dist;              // flow distance from the spout to where this stream entered its current channel
            public Transform blob;
            public Springy spring;
            public ParticleSystem trail;
            public bool spilled;            // leaked this frame; the round ends once every stream has had its step
            public List<Crossing> crossings; // where this channel crosses another (PEX over or under a pipe), in flow order
            public int nextCrossing;
        }

        /// <summary>A point where this channel crosses another one (a PEX tube over or under a pipe, or another PEX):
        /// 't' along this channel in the direction the liquid is going, 'otherT' along the other from its a end.</summary>
        public struct Crossing
        {
            public float t, otherT;
            public PipePiece other;
            public int otherCh;
            public string key;
        }

        /// <summary>The step at which liquid first passed each crossing (a loop opens there, and closes when liquid
        /// crosses that liquid).</summary>
        readonly Dictionary<string, int> crossingOpen = new Dictionary<string, int>();

        /// <summary>Leaks found while stepping the streams this frame (every stream gets its step, so streams that reach
        /// their open ends at the same moment all spill).</summary>
        readonly List<(Vector3 pos, Vector3 dir, LiquidGrade grade)> pendingSpills = new List<(Vector3, Vector3, LiquidGrade)>();

        Phase phase = Phase.Idle;
        readonly List<Front> fronts = new List<Front>();

        GridBoard board;
        GameConfig cfg;
        Transform warning;
        Material warnMat, frontMat;

        public bool Running => phase == Phase.Spout || phase == Phase.Piece;
        public bool Finished => phase == Phase.Done;

        /// <summary>Connected, still-empty pipes ahead of the most urgent stream before it would leak (capped), counted in
        /// normal pipes' worth of time (a slower filter channel counts for more than one).</summary>
        public float PiecesAhead { get; private set; } = 99;

        /// <summary>Seconds a channel of this piece takes to fill at 1× flow (filters are slower).</summary>
        float SecondsFor(PipePiece p) => Mathf.Max(0.01f, p == null ? cfg.secondsPerPiece
            : p.Type == PipeType.Pex ? cfg.pexSecondsPerTile * (p.PexPart != null ? p.PexPart.DistanceTiles : 1f)
            : p.Type == PipeType.Filter ? cfg.filterSecondsPerPiece : p.Type == PipeType.Drain ? cfg.drainSecondsPerPiece
            : p.Type == PipeType.Merge ? cfg.mergeSecondsPerPiece : p.Type == PipeType.Outlet ? cfg.outletSecondsPerPiece : cfg.secondsPerPiece);

        /// <summary>Is liquid already coming out of this merge piece's outlet (besides 'except')? Then anything else
        /// that reaches it mixes in rather than carrying on.</summary>
        bool MergeFlowing(PipePiece p, Front except)
        {
            int oc = p.MergeOutletChannel;
            return oc >= 0 && (p.Model.channels[oc].fill > 0f || fronts.Exists(o => o != except && o.piece == p && o.channel == oc));
        }

        /// <summary>A front that can't leak from where it is: pouring into a drain, or into a merge that's already flowing.</summary>
        bool Safe(Front f) => f.drainIn || f.outletIn || f.parked || (f.mergeIn && MergeFlowing(f.piece, f));

        // what each outlet has billed so far this round (dollars, with cents), and how much of it went to the money
        readonly Dictionary<PipePiece, float> outletBalance = new Dictionary<PipePiece, float>();
        readonly Dictionary<PipePiece, long> outletPaid = new Dictionary<PipePiece, long>();
        float slimeT;
        SlimeCrawler crawler;

        /// <summary>
        /// Where a mix starts: a boundary travelling down the pipes from a merge piece at flow speed. Behind it is the
        /// new liquid, ahead of it the old (it recolors each pipe as it passes). It follows the liquid's way through the
        /// pipes: filters purify / concentrate it like any stream, further merges mix it again, drains swallow it, and it
        /// changes a stream only when it catches up (a stream pouring into an outlet, or one that's stopped).
        /// </summary>
        class MixWave
        {
            public PipePiece piece;
            public int ch;
            public bool fromA;      // which end of the channel it entered by
            public bool armIn;      // running up an arm into a hub (filter, merge, outlet, drain)
            public float t;
            public LiquidGrade grade, old;
        }
        readonly List<MixWave> waves = new List<MixWave>();
        /// <summary>What's currently coming out of each merge piece.</summary>
        readonly Dictionary<PipePiece, LiquidGrade> mergeOut = new Dictionary<PipePiece, LiquidGrade>();

        /// <summary>The merge tune-up (AUTO-MIX): a mix changes every stream that came out of the merge straight away.</summary>
        static bool AutoMix => Items.Stat(Items.MergeTuneUp, ItemStats.AutoMix) > 0f;
        /// <summary>A channel of this piece in normal pipes' worth of time.</summary>
        float Weight(PipePiece p) => SecondsFor(p) / Mathf.Max(0.01f, cfg.secondsPerPiece);
        /// <summary>Seconds until the most urgent stream spills at the current flow speed (999 = well clear).</summary>
        public float SecondsToSpill { get; private set; } = 999f;
        /// <summary>The grade of the stream that just filled a pipe (read in PieceFilled).</summary>
        public LiquidGrade LastGrade { get; private set; }
        /// <summary>What leaked out at the end (the funnel catches this).</summary>
        public LiquidGrade SpillGrade { get; private set; }
        /// <summary>How many streams are flowing right now.</summary>
        public int Streams => fronts.Count;

        /// <summary>World position of the first stream's leading edge (the spout creature watches it), or null.</summary>
        public Vector3? FrontPosition
        {
            get
            {
                foreach (var f in fronts) if (f.blob != null) return f.blob.position;
                return null;
            }
        }
        /// <summary>The round ended with two streams meeting head-on and bursting a pipe (read in Spilled).</summary>
        public bool LastSpillBurst { get; private set; }
        /// <summary>For a burst: the pipe's direction at the tear (the two torn ends spray both ways along it);
        /// zero for a shattered filter (it sprays straight up).</summary>
        public Vector3 BurstAxis { get; private set; }
        /// <summary>The burst was a filter fed two liquids (its canister shattered), not a pipe.</summary>
        public bool LastBurstFilter { get; private set; }

        // loop bookkeeping: every channel the liquid enters is one "step"
        int step;
        readonly Dictionary<PipePiece, int> firstPass = new Dictionary<PipePiece, int>();
        readonly List<(int open, int close)> closedLoops = new List<(int, int)>();

        int speedIndex = -1;
        public float SpeedMultiplier
        {
            get
            {
                var steps = cfg.flowSpeedSteps;
                if (steps == null || steps.Length == 0) return 1f;
                if (speedIndex < 0) speedIndex = Mathf.Clamp(cfg.flowSpeedDefault, 0, steps.Length - 1);
                return steps[Mathf.Clamp(speedIndex, 0, steps.Length - 1)];
            }
        }

        public int SpeedIndex { get { _ = SpeedMultiplier; return speedIndex; } }
        public int SpeedCount => cfg.flowSpeedSteps != null ? cfg.flowSpeedSteps.Length : 1;

        /// <summary>Turn the dispenser valve. Returns false if already at the limit.</summary>
        public bool AdjustSpeed(int delta)
        {
            var steps = cfg.flowSpeedSteps;
            if (steps == null || steps.Length == 0 || phase == Phase.Done) return false;
            _ = SpeedMultiplier; // initialise index
            int next = Mathf.Clamp(speedIndex + delta, 0, steps.Length - 1);
            if (next == speedIndex) return false;
            speedIndex = next;
            return true;
        }

        public void Init(GameConfig config, GridBoard b)
        {
            cfg = config; board = b;
            frontMat = Mats.LiquidMat(Mats.LiquidId, Mats.Liquid, Mats.LiquidGlow, 1f, 0.9f);
            warnMat = new Material(Mats.Lit(Mats.Danger, 0.5f, 0f, Mats.Danger));
            warning = Prims.Make(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.5f, warnMat, null, "SpillWarning").transform;
            warning.gameObject.SetActive(false);
        }

        Front NewFront(LiquidGrade grade, Vector3 at)
        {
            float S = cfg.tileSize;
            bool tinted = !(grade.Plain && grade.water == Progress.LiquidIsWater);
            var mat = tinted ? Mats.LiquidMat(grade.liquidId, grade.Color, grade.Glow, 1f, 0.9f) : frontMat;
            var f = new Front { grade = grade };
            f.blob = Prims.Make(PrimitiveType.Sphere, transform, at, Vector3.one, mat, null, "LiquidFront").transform;
            f.spring = f.blob.gameObject.AddComponent<Springy>();
            f.spring.stiffness = 200f;
            f.spring.damping = 6f;
            f.spring.SetBase(PipeBuilder.TubeRadius(S) * 2.5f, true);
            f.trail = Fx.Trail(tinted ? grade.Color : Mats.Liquid, new Color(0.6f, 1f, 0.7f), 18f, 0.14f);
            f.trail.transform.SetParent(transform, true);
            f.trail.transform.position = at;
            fronts.Add(f);
            return f;
        }

        void RemoveFront(Front f)
        {
            fronts.Remove(f);
            if (f.blob != null) Destroy(f.blob.gameObject);
            if (f.trail != null)
            {
                f.trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                Destroy(f.trail.gameObject, 1f);
            }
        }

        public void Begin()
        {
            phase = Phase.Spout;
            LastSpillBurst = false;
            LastBurstSlime = false;
            SlimeMood = 0;
            slimeT = 0f;
            crawler = null;
            outletBalance.Clear();
            outletPaid.Clear();
            waves.Clear();
            mergeOut.Clear();
            pendingSpills.Clear();
            LastBurstFilter = false;
            crossingOpen.Clear();
            var f = NewFront(LiquidGrade.Source, board.Spout.PointAt(0f));
            f.spout = true;
            f.t = 0f;
        }

        void Update()
        {
            // look far enough ahead to cover the panic window and the music's riser window at this flow speed
            float perPipe = cfg.secondsPerPiece / Mathf.Max(0.01f, SpeedMultiplier);
            float window = Mathf.Max(cfg.panicSeconds, cfg.musicRiserSeconds);
            int max = Mathf.Clamp(Mathf.CeilToInt(window / Mathf.Max(0.01f, perPipe)) + 2, 3, 60);
            PiecesAhead = Running ? CountAheadAll(max) : 99;
            SecondsToSpill = Running && PiecesAhead < max ? (PiecesAhead + CurrentPipeLeft()) * perPipe : 999f;
            if (!Running) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Front urgent = null;
            float urgentT = -1f;
            foreach (var f in fronts.ToArray())
            {
                if (phase == Phase.Done) return;
                if (f.spilled) continue;
                StepFront(f, dt);
                if (phase == Phase.Done) return;
                if (f.spilled) continue;
                // the warning shows over whichever stream is closest to leaking
                if (!f.spout && f.piece != null && !f.filterIn && !Safe(f) && f.partner == null && !NextValid(f.cell, f.exitDir) && f.t > urgentT) { urgent = f; urgentT = f.t; }
                else if (f.spout && !NextValid(board.Spout.Cell, board.Spout.Out) && f.t > urgentT) { urgent = f; urgentT = f.t; }
            }
            if (pendingSpills.Count > 0) { FinishSpills(); return; }
            StepWaves(dt);
            if (phase == Phase.Done) return;
            if (SlimeMood == 1 && (slimeT -= dt) <= 0f) BeginCrawl();
            if (urgent != null) UpdateWarning(urgent.spout ? board.Spout.Cell : urgent.cell, urgent.spout ? board.Spout.Out : urgent.exitDir, urgent.t);
            else if (warning.gameObject.activeSelf) warning.gameObject.SetActive(false);
        }

        void StepFront(Front f, float dt)
        {
            if (f.spout)
            {
                f.t += dt * SpeedMultiplier / cfg.spoutFillSeconds;
                board.Spout.SetFill(f.t);
                MoveFront(f, board.Spout.PointAt(Mathf.Min(f.t, 1f)), dt);
                if (f.t >= 1f) { f.spout = false; Advance(f, board.Spout.Cell, board.Spout.Out); }
                return;
            }

            if (f.piece == null) { Spill(f, f.cell, f.exitDir); return; } // defensive: piece destroyed under us
            if (f.parked) { Bill(f, dt); return; }

            f.t += dt * SpeedMultiplier / SecondsFor(f.piece);

            if (f.partner != null)
            {
                // two streams closing in on each other inside one channel
                var o = f.partner;
                var fa = f.fromA ? f : o;
                var fb = f.fromA ? o : f;
                if (f.t + o.t >= 1f)
                {
                    float over = f.t + o.t - 1f;
                    BurstPipe(fa, fb, Mathf.Clamp01(fa.t - over * 0.5f));
                    return;
                }
                f.piece.SetChannelFillTwoWay(f.channel, fa.t, fb.t, fa.grade, fb.grade);
                MoveFront(f, f.piece.ChannelPoint(f.channel, f.t, f.fromA), dt);
                return;
            }
            f.piece.SetChannelFill(f.channel, Mathf.Min(f.t, 1f), f.fromA, f.grade);
            MoveFront(f, f.piece.ChannelPoint(f.channel, Mathf.Min(f.t, 1f), f.fromA), dt);

            PassCrossings(f);

            if (f.loopPending && f.t >= 0.5f)
            {
                f.loopPending = false;
                int open = firstPass.TryGetValue(f.piece, out int fp) ? fp : step;
                int nested = 0;
                foreach (var l in closedLoops) if (l.open > open) nested++;
                closedLoops.Add((open, step));
                LoopCompleted?.Invoke(f.piece, nested);
            }

            if (f.t < 1f) return;
            var done = f.piece;
            if (f.drainIn) { Drain(f); return; }
            if (f.mergeIn) { ReachMerge(f); return; }
            if (f.outletIn) { Park(f); return; }
            if (f.filterIn)
            {
                // reached the canister: split into the purified stream (clockwise arm) and the concentrate
                SplitAtFilter(f);
                return;
            }
            LastGrade = f.grade;
            if (done.Type != PipeType.Filter && done.Type != PipeType.Merge) PieceFilled?.Invoke(done); // filters and merges pay when an inlet fills
            Advance(f, f.cell, f.exitDir);
        }

        /// <summary>A stream finished pouring into a drain: it's gone. When nothing's left flowing, the round is over.</summary>
        void Drain(Front f)
        {
            var p = f.piece;
            Vector3 at = p.transform.position + Vector3.up * 0.1f;
            LastGrade = f.grade;
            RemoveFront(f);
            StreamDrained?.Invoke(at, f.grade);
            Settle(at);
        }

        /// <summary>A stream went somewhere it ends (a drain, an outlet, mixed into another): if nothing's left
        /// flowing the round ends quietly, and if what's left all pours into outlets, the slime gets mad.</summary>
        void Settle(Vector3 at)
        {
            if (phase == Phase.Done) return;
            if (fronts.Count == 0) { EndQuiet(at); return; }
            if (SlimeMood == 0 && fronts.TrueForAll(o => o.parked))
            {
                SlimeMood = 1;
                slimeT = Mathf.Max(0f, cfg.slimeAngerSeconds);
                SlimeMad?.Invoke();
            }
        }

        /// <summary>A stream reached an outlet's portal: it pours in from now on, billed per pipe it would have filled.</summary>
        void Park(Front f)
        {
            var p = f.piece;
            f.outletIn = false;
            f.parked = true;
            f.t = 1f;
            if (f.blob != null) f.blob.gameObject.SetActive(false);
            if (f.trail != null) f.trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (!outletBalance.ContainsKey(p)) { outletBalance[p] = 0f; outletPaid[p] = 0; }
            Vector3 at = p.transform.position + Vector3.up * PipeBuilder.OutletCenterY(cfg.tileSize);
            float rate = f.grade.OutletRate;
            Popup.Spawn(at + Vector3.up * 0.9f, rate > 0f ? "SOLD!" : rate < 0f ? "DISPOSED" : "TAKEN", rate > 0f ? Mats.Money : rate < 0f ? Mats.Danger : Color.white, 32, 1f);
            Fx.Burst(at, f.grade.Color, new Color(0.7f, 0.4f, 1f), 16, 2.5f, 0.1f, 0.5f, -0.2f);
            Sfx.Play(Sfx.I != null ? Sfx.I.bloop : null, 0.7f, 0.6f);
            p.Display?.Show(0f, rate, f.grade);
            Settle(at);
        }

        /// <summary>A parked stream keeps pouring into its outlet: bill it per pipe's worth of flow (flow speed counts).</summary>
        void Bill(Front f, float dt)
        {
            var p = f.piece;
            float rate = f.grade.OutletRate;
            float pipes = dt * SpeedMultiplier / Mathf.Max(0.01f, cfg.secondsPerPiece);
            float delta = rate * pipes * (rate > 0f ? Items.MoneyMultiplier : 1f); // the Count Ant helps on what it pays
            outletBalance.TryGetValue(p, out float bal);
            bal += delta;
            outletBalance[p] = bal;
            long whole = (long)bal;
            outletPaid.TryGetValue(p, out long paid);
            if (whole != paid)
            {
                outletPaid[p] = whole;
                OutletMoney?.Invoke(p, whole - paid);
            }
            p.Display?.Show(bal, rate, f.grade);
        }

        // ------------------------------------------------------------------ the angry slime

        /// <summary>The tantrum's over: the slime climbs out of its bulb and crawls through the pipes to the nearest outlet.</summary>
        void BeginCrawl()
        {
            var route = SlimeRoute(out var target, out int targetCh);
            if (route == null) { SlimeMood = 0; EndQuiet(board.Spout.CenterTop); return; } // (nowhere to go: call it a day)
            SlimeMood = 2;
            float speed = Mathf.Max(0.05f, cfg.slimeCrawlPipesPerSecond) * cfg.tileSize;
            crawler = SlimeCrawler.Create(route.points, route.pieces, speed, () => SlimeBurst(target, targetCh));
            SlimeLeft?.Invoke();
        }

        /// <summary>The slime reached the outlet: it rips the connection apart (a pipe burst), then swims home.</summary>
        void SlimeBurst(PipePiece p, int ch)
        {
            if (phase == Phase.Done || p == null) return;
            var f = fronts.Find(o => o.piece == p);
            var g = f != null ? f.grade : LiquidGrade.Source;
            p.BurstChannel(ch, 0.45f, g, g);
            Vector3 pos = p.ChannelPoint(ch, 0.45f, true);
            Vector3 axis = DirUtil.ToVector3(p.WorldA(ch));
            LastBurstSlime = true;
            p.Display?.Clear();
            EndInBurst(pos, axis, g, g, false);
            var c = crawler;
            if (c != null) c.GoHome(() => SlimeHome?.Invoke());
        }

        /// <summary>A route for the slime: the points it crawls through and the piece each one is in.</summary>
        class Route { public List<Vector3> points = new List<Vector3>(); public List<PipePiece> pieces = new List<PipePiece>(); }

        /// <summary>
        /// The shortest way through the wet pipes from the spout to an outlet that's taking liquid. Each step is one
        /// channel, travelled one way: mode 0 = a to b, 1 = b to a, 2 = into an arm's hub, 3 = out of a hub's arm.
        /// </summary>
        Route SlimeRoute(out PipePiece target, out int targetCh)
        {
            target = null; targetCh = -1;
            var start = Enter(board.Spout.Cell + DirUtil.Offset(board.Spout.Out), DirUtil.Opposite(board.Spout.Out));
            if (start == null) return null;
            var prev = new Dictionary<(PipePiece, int, int), (PipePiece, int, int)?> { [start.Value] = null };
            var q = new Queue<(PipePiece p, int ch, int mode)>();
            q.Enqueue(start.Value);
            (PipePiece, int, int)? goal = null;
            while (q.Count > 0 && goal == null)
            {
                var s = q.Dequeue();
                var next = new List<(PipePiece, int, int)>();
                if (s.mode == 2)
                {
                    if (s.p.Type == PipeType.Outlet) { goal = s; break; }
                    for (int c = 0; c < s.p.Model.channels.Count; c++)
                        if (c != s.ch && s.p.Model.channels[c].fill > 0f) next.Add((s.p, c, 3));
                }
                else
                {
                    var (ec, exit) = board.ExitOf(s.p, s.ch, s.mode == 0); // (mode 3: out of an arm, by its edge, its 'a')
                    var e = Enter(ec + DirUtil.Offset(exit), DirUtil.Opposite(exit));
                    if (e != null) next.Add(e.Value);
                }
                foreach (var n in next)
                    if (!prev.ContainsKey(n)) { prev[n] = s; q.Enqueue(n); }
            }
            if (goal == null) return null;
            var chain = new List<(PipePiece p, int ch, int mode)>();
            for (var k = goal; k != null; k = prev[k.Value]) chain.Add(k.Value);
            chain.Reverse();
            var route = new Route();
            const int steps = 8;
            for (int i = 0; i <= steps; i++) { route.points.Add(board.Spout.PointAt(i / (float)steps)); route.pieces.Add(null); }
            foreach (var (p, ch, mode) in chain)
                for (int i = 1; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    route.points.Add(p.ChannelPoint(ch, t, mode == 0 || mode == 2));
                    route.pieces.Add(p);
                }
            target = goal.Value.Item1;
            targetCh = goal.Value.Item2;
            return route;
        }

        /// <summary>The slime's step into a neighbour by its opening 'from': only through channels with liquid in them
        /// (not down drains).</summary>
        (PipePiece, int, int)? Enter(Vector2Int n, Dir from)
        {
            if (!board.Entry(n, from, out var p, out int ch, out bool atA, out _) || p.Type == PipeType.Drain) return null;
            if (p.Model.channels[ch].fill <= 0f) return null;
            if (p.IsArmChannel(ch)) return (p, ch, 2);
            return (p, ch, atA ? 0 : 1);
        }

        /// <summary>Nothing is flowing any more and nothing spilled (everything went down drains or mixed away).</summary>
        void EndQuiet(Vector3 at)
        {
            phase = Phase.Done;
            pendingSpills.Clear();
            warning.gameObject.SetActive(false);
            AllDrained?.Invoke(at);
        }

        /// <summary>
        /// A stream reached a merge piece's hub. If nothing is coming out of the outlet yet, it carries on out of it.
        /// Otherwise it mixes in: it's gone, and every stream that came out of this merge becomes the mix
        /// (LiquidGrade.Mix: the liquid halfway between the two).
        /// </summary>
        void ReachMerge(Front f)
        {
            var p = f.piece;
            LastGrade = f.grade;
            PieceFilled?.Invoke(p); // each inlet pays as it fills
            Vector3 hub = p.CanisterPoint + Vector3.up * 0.3f;
            int oc = p.MergeOutletChannel;
            if (oc >= 0 && !MergeFlowing(p, f))
            {
                f.dist += p.ChannelLength(f.channel);
                f.mergeIn = false;
                f.channel = oc;
                f.fromA = false; // arms run edge -> hub, so outflow is from the hub end
                f.exitDir = p.WorldA(oc);
                f.t = 0f;
                f.merges.Add(p);
                mergeOut[p] = f.grade;
                SetPath(f);
                f.spring.Squash(0.4f);
                return;
            }
            var incoming = f.grade;
            RemoveFront(f);
            MixIntoMerge(p, incoming);
            Settle(hub);
        }

        /// <summary>
        /// A different liquid reached a merge that's already flowing: from here on it puts out the mix of what it was
        /// putting out and the newcomer. A mix boundary starts down the outlet; with AUTO-MIX, every stream that came out
        /// of this merge changes straight away too.
        /// </summary>
        void MixIntoMerge(PipePiece p, LiquidGrade incoming)
        {
            Vector3 hub = p.CanisterPoint + Vector3.up * 0.3f;
            int oc = p.MergeOutletChannel;
            var cur = mergeOut.TryGetValue(p, out var c) ? c : incoming;
            var mixed = LiquidGrade.Mix(cur, incoming);
            mergeOut[p] = mixed;
            if (AutoMix)
                foreach (var g in fronts)
                {
                    if (!g.merges.Contains(p)) continue;
                    var m = LiquidGrade.Mix(g.grade, incoming);
                    if (!m.SameLiquid(g.grade)) SetGrade(g, m); else g.grade = m;
                    g.spring.Squash(0.5f);
                }
            if (oc >= 0 && !mixed.SameLiquid(cur))
                waves.Add(new MixWave { piece = p, ch = oc, fromA = false, t = 0f, grade = mixed, old = cur });
            if (!mixed.SameLiquid(cur))
            {
                Popup.Spawn(hub + Vector3.up * 0.5f, "MIXED! " + mixed.Name, mixed.TextColor, 36, 1.1f);
                Fx.Burst(hub, incoming.Color, mixed.Color, 14, 2.5f, 0.1f, 0.5f, -0.3f);
            }
            else Popup.Spawn(hub + Vector3.up * 0.5f, "MERGED", incoming.TextColor, 32, 0.9f);
            Sfx.Play(Sfx.I != null ? Sfx.I.bloop : null, 0.7f, 0.9f);
        }

        static bool IsArm(PipePiece p, int ch) => p.IsArmChannel(ch);

        /// <summary>Move every mix boundary along, recoloring the pipes behind it.</summary>
        void StepWaves(float dt)
        {
            foreach (var w in waves.ToArray())
            {
                if (w.piece == null || w.ch < 0 || w.ch >= w.piece.Model.channels.Count) { waves.Remove(w); continue; }
                // caught up with a stream in this channel (it's stopped or pouring into something): it becomes the mix
                var fr = fronts.Find(o => !o.spout && !o.parked && o.partner == null && o.piece == w.piece && o.channel == w.ch && o.t <= w.t);
                if (fr != null)
                {
                    if (!fr.grade.SameLiquid(w.grade)) { SetGrade(fr, w.grade); fr.spring.Squash(0.4f); }
                    waves.Remove(w);
                    continue;
                }
                // never pass a stream that's ahead in the same channel
                var ahead = fronts.Find(o => !o.spout && !o.parked && o.piece == w.piece && o.channel == w.ch);
                float cap = ahead != null ? ahead.t : 1f;
                w.t = Mathf.Min(cap, w.t + dt * SpeedMultiplier / SecondsFor(w.piece));
                var chan = w.piece.Model.channels[w.ch];
                if (chan.Full)
                {
                    if (w.fromA) w.piece.SetChannelFillTwoWay(w.ch, w.t, 1f - w.t, w.grade, w.old);
                    else w.piece.SetChannelFillTwoWay(w.ch, 1f - w.t, w.t, w.old, w.grade);
                }
                if (w.t >= 1f && ahead == null) NextWave(w);
            }
        }

        /// <summary>A mix boundary reached the end of its channel: on into the next one (or into a hub).</summary>
        void NextWave(MixWave w)
        {
            var p = w.piece;
            if (p.Model.channels[w.ch].Full) p.SetChannelFill(w.ch, 1f, w.fromA, w.grade);
            if (w.armIn)
            {
                waves.Remove(w);
                Vector3 hub = p.CanisterPoint + Vector3.up * 0.3f;
                switch (p.Type)
                {
                    case PipeType.Filter:
                        {
                            // split like the stream did: the first arm clockwise from the input purifies
                            Dir inDir = p.WorldA(w.ch);
                            int n = 0;
                            foreach (var d in new[] { DirUtil.Rotate(inDir, 1), DirUtil.Opposite(inDir), DirUtil.Rotate(inDir, 3) })
                            {
                                int oc = p.ChannelWithOpening(d);
                                if (oc < 0 || oc == w.ch) continue;
                                bool pure = n++ == 0;
                                if (p.Model.channels[oc].fill <= 0f) continue;
                                waves.Add(new MixWave { piece = p, ch = oc, fromA = false, grade = pure ? w.grade.Purified : w.grade.Concentrated, old = pure ? w.old.Purified : w.old.Concentrated });
                            }
                            break;
                        }
                    case PipeType.Merge:
                        MixIntoMerge(p, w.grade);
                        break;
                    case PipeType.Outlet:
                        {
                            var parked = fronts.Find(o => o.parked && o.piece == p);
                            if (parked != null && !parked.grade.SameLiquid(w.grade))
                            {
                                parked.grade = w.grade; // billed as the new liquid from now on
                                Popup.Spawn(hub + Vector3.up * 0.6f, "NOW: " + w.grade.Name, w.grade.TextColor, 30, 1f);
                            }
                            break;
                        }
                    // a drain just swallows it
                }
                return;
            }
            var (ec, exit) = board.ExitOf(p, w.ch, w.fromA);
            if (!board.Entry(ec + DirUtil.Offset(exit), DirUtil.Opposite(exit), out var np, out int ch2, out bool atA, out _) || np.Model.channels[ch2].fill <= 0f) { waves.Remove(w); return; }
            w.piece = np;
            w.ch = ch2;
            w.t = 0f;
            w.armIn = IsArm(np, ch2);
            w.fromA = w.armIn || atA;
        }

        /// <summary>A stream changes liquid (a merge mixed something into it): its front blob takes the new color.</summary>
        void SetGrade(Front f, LiquidGrade grade)
        {
            f.grade = grade;
            var r = f.blob != null ? f.blob.GetComponent<Renderer>() : null;
            bool tinted = !(grade.Plain && grade.water == Progress.LiquidIsWater);
            if (r != null) r.sharedMaterial = tinted ? Mats.LiquidMat(grade.liquidId, grade.Color, grade.Glow, 1f, 0.9f) : frontMat;
        }

        void SplitAtFilter(Front f)
        {
            var p = f.piece;
            LastGrade = f.grade;
            PieceFilled?.Invoke(p);
            Dir inDir = p.WorldA(f.channel);
            Dir cw = DirUtil.Rotate(inDir, 1), ccw = DirUtil.Rotate(inDir, 3), opp = DirUtil.Opposite(inDir);
            // the two other arms, in clockwise order from the input: the first gets the purified stream
            var outs = new List<int>();
            foreach (var d in new[] { cw, opp, ccw })
            {
                int ch = p.ChannelWithOpening(d);
                if (ch >= 0 && ch != f.channel && !outs.Contains(ch)) outs.Add(ch);
            }
            var at = p.ChannelPoint(f.channel, 1f, true);
            var src = f.grade; // f becomes the purified stream below, so grade both outlets from what came in
            float outDist = f.dist + p.ChannelLength(f.channel); // both outlets carry on from the canister
            // another stream already came in by an outlet arm: the filter's fed two liquids and the canister shatters
            foreach (int ch in outs)
            {
                var other = fronts.Find(o => o != f && o.piece == p && o.channel == ch);
                if (other != null || p.Model.channels[ch].fill > 0f) { BurstFilter(p, src, other != null ? other.grade : src); return; }
            }
            for (int i = 0; i < outs.Count; i++)
            {
                int ch = outs[i];
                var grade = i == 0 ? src.Purified : src.Concentrated;
                var nf = i == 0 ? f : NewFront(grade, at);
                if (nf != f) nf.merges.UnionWith(f.merges); // both halves came out of the same merges
                nf.grade = grade;
                nf.piece = p; nf.cell = p.Cell; nf.channel = ch;
                nf.fromA = false;               // arms run edge -> canister, so outflow is from the canister end
                nf.exitDir = p.WorldA(ch);
                nf.filterIn = false;
                nf.loopPending = false;
                nf.t = 0f;
                nf.dist = outDist;
                SetPath(nf);
                if (i == 0 && !grade.Same(src))
                {
                    // the purified stream changes color: swap the blob's material
                    var r = nf.blob.GetComponent<Renderer>();
                    if (r != null) r.sharedMaterial = Mats.LiquidMat(grade.liquidId, grade.Color, grade.Glow, 1f, 0.9f);
                }
                nf.spring.Squash(0.5f);
            }
            // a label over each outlet says what comes out of it and what it pays
            for (int i = 0; i < outs.Count; i++)
                OutletLabel.Create(p, p.WorldA(outs[i]), i == 0 ? src.Purified : src.Concentrated);
            Popup.Spawn(at + Vector3.up * 0.8f, "SPLIT!", Color.white, 44, 0.9f);
            Fx.Burst(at + Vector3.up * 0.2f, src.Purified.Color, src.Concentrated.Color, 14, 2.5f, 0.1f, 0.5f, -0.3f);
            Sfx.Play(Sfx.I != null ? Sfx.I.bloop : null, 0.7f, 0.75f);
            phase = Phase.Piece;
        }

        void MoveFront(Front f, Vector3 p, float dt)
        {
            f.blob.position = p;
            // wobble like a blob of goo
            if (UnityEngine.Random.value < dt * 6f) f.spring.Squash(UnityEngine.Random.Range(-0.15f, 0.15f));
            if (f.trail != null) f.trail.transform.position = p;
        }

        void Advance(Front f, Vector2Int from, Dir dir)
        {
            var n = from + DirUtil.Offset(dir);
            bool found = board.Entry(n, DirUtil.Opposite(dir), out var p, out int ch, out bool atA, out bool accepts);
            if (!found) ch = -1;
            if (found && accepts)
            {
                // another stream is coming the other way through this channel: go in and meet it
                var other = fronts.Find(o => o != f && !o.spout && o.partner == null && o.piece == p && o.channel == ch);
                // a second liquid into a filter that's already got one (in this arm, or done with it): the canister shatters
                if (p.Type == PipeType.Filter && (other != null || p.Model.channels[ch].fill > 0f))
                {
                    BurstFilter(p, f.grade, other != null ? other.grade : f.grade);
                    return;
                }
                if (other != null) { Converge(f, other, p, ch, atA); return; }
            }
            // (pushing into a merge piece's outlet spills: it's one-way)
            if (!found || !accepts || p.Model.channels[ch].fill > 0f)
            {
                Spill(f, from, dir);
                return;
            }

            f.loopPending = false;
            bool loops = p.Type != PipeType.Filter && p.Type != PipeType.Merge && p.Type != PipeType.Pex && !p.IsSink; // only real crossings make loops (PEX: see Crossings)
            if (loops)
                for (int i = 0; i < p.Model.channels.Count; i++)
                    if (i != ch && p.Model.channels[i].Full) f.loopPending = true;

            step++;
            if (!f.loopPending && p.Model.channels.Count > 1 && loops) firstPass[p] = step; // a loop opens here
            if (f.piece != null) f.dist += f.piece.ChannelLength(f.channel);
            f.piece = p;
            f.channel = ch;
            f.cell = n;
            f.filterIn = p.Type == PipeType.Filter;
            f.drainIn = p.Type == PipeType.Drain;
            f.mergeIn = p.Type == PipeType.Merge;
            f.outletIn = p.Type == PipeType.Outlet;
            f.fromA = f.filterIn || f.drainIn || f.mergeIn || f.outletIn || atA;
            if (f.mergeIn) f.exitDir = p.MergeOutletWorld;
            else (f.cell, f.exitDir) = board.ExitOf(p, ch, f.fromA); // (a PEX tube leaves from its other end's tile)
            f.crossings = Crossings(p, ch, f.fromA);
            f.nextCrossing = 0;
            SetPath(f);
            p.FlowLocked = true;
            phase = Phase.Piece;
            f.t = 0f;
            f.spring.Squash(0.4f);
        }

        // ------------------------------------------------------------------ crossings (PEX over and under pipes)

        /// <summary>
        /// Where this channel crosses another, seen from above: a PEX tube against every pipe channel and every other
        /// PEX tube, a pipe channel against every PEX tube. In flow order ('fromA' = the liquid goes a to b).
        /// </summary>
        List<Crossing> Crossings(PipePiece p, int ch, bool fromA)
        {
            if (board.Pex.Count == 0) return null;
            if (p.Type == PipeType.Drain) return null;
            var mine = p.ChannelWorld(ch);
            List<Crossing> list = null;
            void Against(PipePiece q)
            {
                if (q == null || q == p || q.Type == PipeType.Drain || q.State != PieceState.Placed) return;
                for (int qc = 0; qc < q.Model.channels.Count; qc++)
                    foreach (var (s, u) in PexGeometry.Intersections(mine, q.ChannelWorld(qc)))
                    {
                        list ??= new List<Crossing>();
                        list.Add(new Crossing { t = fromA ? s : 1f - s, otherT = u, other = q, otherCh = qc, key = CrossKey(p, ch, s, q, qc, u) });
                    }
            }
            foreach (var t in board.Pex) Against(t);
            if (p.Type == PipeType.Pex) foreach (var q in board.AllPlaced()) Against(q);
            list?.Sort((x, y) => x.t.CompareTo(y.t));
            return list;
        }

        static string CrossKey(PipePiece p, int pc, float pt, PipePiece q, int qc, float qt)
        {
            string a = $"{p.GetEntityId()}:{pc}:{Mathf.RoundToInt(pt * 50f)}", b = $"{q.GetEntityId()}:{qc}:{Mathf.RoundToInt(qt * 50f)}";
            return string.CompareOrdinal(a, b) < 0 ? a + "|" + b : b + "|" + a;
        }

        /// <summary>Is there liquid at 't' (from its a end) along this channel?</summary>
        static bool WetAt(PipeChannel c, float t)
        {
            if (c.fill <= 0f) return false;
            if (c.Full) return true;
            return c.fromA ? t <= c.fill : t >= 1f - c.fill;
        }

        /// <summary>
        /// The front reached crossings on its way: liquid crossing liquid is a loop (paid like a cross's, and nested by
        /// when each one opened); crossing a dry pipe opens one, for whichever stream crosses it later.
        /// </summary>
        void PassCrossings(Front f)
        {
            if (f.crossings == null) return;
            while (f.nextCrossing < f.crossings.Count && f.crossings[f.nextCrossing].t <= f.t)
            {
                var c = f.crossings[f.nextCrossing++];
                if (c.other == null || c.otherCh >= c.other.Model.channels.Count) continue;
                if (WetAt(c.other.Model.channels[c.otherCh], c.otherT))
                {
                    int open = crossingOpen.TryGetValue(c.key, out int o) ? o : step;
                    int nested = 0;
                    foreach (var l in closedLoops) if (l.open > open) nested++;
                    closedLoops.Add((open, step));
                    // the pipe underneath takes the cheer (a PEX tube's own position is its first fitting's tile)
                    LoopCompleted?.Invoke(c.other.Type == PipeType.Pex && f.piece.Type != PipeType.Pex ? f.piece : c.other, nested);
                }
                else if (!crossingOpen.ContainsKey(c.key)) crossingOpen[c.key] = step;
            }
        }

        /// <summary>Patterned liquids: tell the channel how far along the flow it is, so the bands travel with it.</summary>
        static void SetPath(Front f)
        {
            if (f.piece != null && Mats.IsPatterned(f.grade.liquidId)) f.piece.SetChannelPath(f.channel, f.dist, f.fromA);
        }

        /// <summary>A stream entering a channel another stream is already filling from the other end.</summary>
        void Converge(Front f, Front other, PipePiece p, int ch, bool atA)
        {
            step++;
            if (f.piece != null) f.dist += f.piece.ChannelLength(f.channel);
            f.piece = p;
            f.channel = ch;
            f.filterIn = false;
            f.drainIn = false;
            f.mergeIn = false;
            f.outletIn = false;
            f.loopPending = false;
            f.fromA = atA; // a filter arm's 'a' end is its edge
            (f.cell, f.exitDir) = board.ExitOf(p, ch, f.fromA);
            f.crossings = null;
            f.partner = other;
            other.partner = f;
            p.FlowLocked = true;
            phase = Phase.Piece;
            f.t = 0f;
            f.spring.Squash(0.4f);
        }

        /// <summary>Two streams met head-on: the pipe bursts where they meet and the round is over.</summary>
        void BurstPipe(Front fa, Front fb, float atFromA)
        {
            var p = fa.piece;
            int ch = fa.channel;
            p.SetChannelFillTwoWay(ch, atFromA, 1f - atFromA, fa.grade, fb.grade);
            p.BurstChannel(ch, atFromA, fa.grade, fb.grade);
            Vector3 pos = p.ChannelPoint(ch, atFromA, true);
            Vector3 axis = p.ChannelPoint(ch, Mathf.Min(1f, atFromA + 0.05f), true) - p.ChannelPoint(ch, Mathf.Max(0f, atFromA - 0.05f), true);
            axis.y = 0f;
            EndInBurst(pos, axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.forward, fa.grade, fb.grade, false);
        }

        /// <summary>A filter fed two liquids: its glass canister shatters and the cap pops off.</summary>
        void BurstFilter(PipePiece p, LiquidGrade a, LiquidGrade b)
        {
            p.ShatterCanister();
            EndInBurst(p.CanisterPoint, Vector3.zero, a, b, true);
        }

        void EndInBurst(Vector3 pos, Vector3 axis, LiquidGrade a, LiquidGrade b, bool filter)
        {
            BurstAxis = axis;
            LastSpillBurst = true;
            LastBurstFilter = filter;
            // placeholder until merged grades have their own effects: the worse of the two
            SpillGrade = !a.water || b.water ? a : b;
            phase = Phase.Done;
            pendingSpills.Clear(); // the burst ends it (a leak in the same frame goes with it)
            warning.gameObject.SetActive(false);
            foreach (var o in fronts.ToArray()) RemoveFront(o);
            Spilled?.Invoke(pos, Vector3.Cross(Vector3.up, axis));
        }

        /// <summary>How much of the pipe it's in the leading stream still has to fill (in pipes; the spout counts at
        /// its own fill time). The smallest across streams, so the estimate errs on the urgent side.</summary>
        float CurrentPipeLeft()
        {
            float best = 1f;
            foreach (var f in fronts)
            {
                if (Safe(f)) continue; // on its way down a drain or into a flowing merge: it'll never leak
                float left = Mathf.Clamp01(1f - f.t);
                if (f.spout) left *= cfg.spoutFillSeconds / Mathf.Max(0.01f, cfg.secondsPerPiece);
                else left *= Weight(f.piece);
                best = Mathf.Min(best, left);
            }
            return best;
        }

        /// <summary>One look-ahead path in CountAheadAll: its head is the channel it last claimed.</summary>
        class Walker
        {
            public PipePiece piece;
            public int ch = -1;
            public Vector2Int cell;
            public Dir dir;
            public float count; // in normal pipes' worth of time
            public bool splitNext, done, branched;
        }

        /// <summary>
        /// Connected, still-empty pipes ahead of the most urgent stream before it leaks (capped at max). Every stream
        /// walks ahead in lockstep, one channel per step (they all flow at the same speed), branching at filters, and
        /// claims each channel it reaches. Running into a claimed channel means two streams meet there, which is a
        /// burst, so two streams heading for each other only get half the shared run each.
        /// </summary>
        float CountAheadAll(int max)
        {
            if (fronts.Count == 0) return 99;
            var claims = new Dictionary<(PipePiece, int), Walker>();
            var walkers = new List<Walker>();
            foreach (var f in fronts)
            {
                if (f.partner != null) return 0; // already closing in on another stream
                if (f.spout) { walkers.Add(new Walker { cell = board.Spout.Cell, dir = board.Spout.Out }); continue; }
                if (f.piece == null) return 0;
                if (Safe(f)) continue; // pouring into a drain or a flowing merge: never leaks
                if (f.mergeIn)
                {
                    // it'll come out of the merge's outlet: look ahead from there
                    int oc = f.piece.MergeOutletChannel;
                    var mw = new Walker { piece = f.piece, ch = oc, cell = f.cell, dir = f.piece.MergeOutletWorld, count = Weight(f.piece) };
                    claims[(f.piece, oc)] = mw;
                    walkers.Add(mw);
                    continue;
                }
                var w = new Walker { piece = f.piece, ch = f.channel, cell = f.cell, dir = f.exitDir, splitNext = f.filterIn };
                claims[(f.piece, f.channel)] = w;
                walkers.Add(w);
            }

            for (int guard = 0; guard < 64; guard++)
            {
                bool any = false;
                int live = walkers.Count;
                for (int i = 0; i < live; i++)
                {
                    var w = walkers[i];
                    if (w.done) continue;
                    if (w.count >= max) { w.done = true; continue; } // far enough ahead: no need to look further
                    any = true;
                    if (w.splitNext) SplitWalker(w, walkers, claims);
                    else StepWalker(w, claims);
                }
                if (!any) break;
            }

            float best = max;
            foreach (var w in walkers) if (!w.branched) best = Mathf.Min(best, w.count);
            return best;
        }

        /// <summary>Stops a walker at a claimed channel; if that channel is the other walker's head, they've met and it stops too.</summary>
        static void Collide(Walker w, Walker owner, PipePiece p, int ch)
        {
            w.done = true;
            if (owner != null && !owner.done && owner.piece == p && owner.ch == ch) owner.done = true;
        }

        void StepWalker(Walker w, Dictionary<(PipePiece, int), Walker> claims)
        {
            var n = w.cell + DirUtil.Offset(w.dir);
            if (!board.Entry(n, DirUtil.Opposite(w.dir), out var p, out int ch, out bool atA, out bool accepts)
                || p.Model.channels[ch].fill > 0f || !accepts) { w.done = true; return; } // it would leak here
            if (claims.TryGetValue((p, ch), out var owner)) { Collide(w, owner, p, ch); return; }
            claims[(p, ch)] = w;
            if (p.IsSink) { w.done = true; w.count = float.MaxValue; return; } // it ends in a drain or an outlet: this stream never leaks
            if (p.Type == PipeType.Merge)
            {
                // into a merge: if something already comes out of it (or will first), this stream just mixes in
                int oc = p.MergeOutletChannel;
                if (oc < 0 || claims.ContainsKey((p, oc)) || p.Model.channels[oc].fill > 0f) { w.done = true; w.count = float.MaxValue; return; }
                claims[(p, oc)] = w;
                w.piece = p; w.ch = oc; w.cell = n;
                w.count += Weight(p) * 2f; // the inlet, then the outlet
                w.dir = p.MergeOutletWorld;
                return;
            }
            w.piece = p;
            w.ch = ch;
            w.cell = n;
            w.count += Weight(p);
            if (p.Type == PipeType.Filter) { w.splitNext = true; return; }
            (w.cell, w.dir) = board.ExitOf(p, ch, atA);
        }

        /// <summary>A walker at a filter's canister carries on down both outlets (each outlet arm counts its own fill time).</summary>
        void SplitWalker(Walker w, List<Walker> walkers, Dictionary<(PipePiece, int), Walker> claims)
        {
            var p = w.piece;
            w.splitNext = false;
            for (int i = 0; i < p.Model.channels.Count; i++)
            {
                if (i == w.ch) continue;
                if (p.Model.channels[i].fill > 0f) { w.done = true; return; } // already wet: it would overflow right there
                if (claims.TryGetValue((p, i), out var owner)) { Collide(w, owner, p, i); return; }
                var nw = new Walker { piece = p, ch = i, cell = p.Cell, dir = p.WorldA(i), count = w.count + Weight(p) };
                claims[(p, i)] = nw;
                walkers.Add(nw);
            }
            w.done = true;
            w.branched = true; // its outlets carry on in its place
        }

        bool NextValid(Vector2Int from, Dir dir)
        {
            var n = from + DirUtil.Offset(dir);
            return board.Entry(n, DirUtil.Opposite(dir), out var p, out int ch, out _, out bool accepts) && accepts && p.Model.channels[ch].fill <= 0f;
        }

        /// <summary>Red pulsing blob at the exit when the liquid is about to spill — tension!</summary>
        void UpdateWarning(Vector2Int from, Dir dir, float progress)
        {
            bool show = progress > 0.35f && !NextValid(from, dir);
            if (warning.gameObject.activeSelf != show) warning.gameObject.SetActive(show);
            if (!show) return;
            warning.position = EdgePoint(from, dir) + Vector3.up * 0.55f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.Lerp(8f, 26f, progress));
            warning.localScale = Vector3.one * (0.22f + 0.12f * pulse);
            warnMat.SetColor("_EmissionColor", Mats.Danger * (0.5f + 2f * pulse));
        }

        Vector3 EdgePoint(Vector2Int from, Dir dir) =>
            board.CellCenter(from) + DirUtil.ToVector3(dir) * cfg.tileSize * 0.5f + Vector3.up * PipeBuilder.TubeHeight(cfg.tileSize);

        /// <summary>One stream can't go on: it leaks. The round ends once every stream has had its step this frame, so
        /// streams that reach open ends at the same moment (a filter's two outlets, the same distance out) all spill.</summary>
        void Spill(Front f, Vector2Int from, Dir dir)
        {
            if (f.spilled) return;
            f.spilled = true;
            pendingSpills.Add((EdgePoint(from, dir), DirUtil.ToVector3(dir), f.grade));
        }

        void FinishSpills()
        {
            phase = Phase.Done;
            var spills = pendingSpills.ToArray();
            pendingSpills.Clear();
            SpillGrade = spills[0].grade;
            warning.gameObject.SetActive(false);
            foreach (var o in fronts.ToArray()) RemoveFront(o);
            Spilled?.Invoke(spills[0].pos, spills[0].dir);
            for (int i = 1; i < spills.Length; i++) AlsoSpilled?.Invoke(spills[i].pos, spills[i].dir, spills[i].grade);
        }
    }
}
