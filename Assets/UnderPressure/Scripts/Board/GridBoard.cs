using System.Collections.Generic;
using UnityEngine;

namespace UnderPressure
{
    /// <summary>The tile grid: occupancy, coordinates, and connectivity to the spout.</summary>
    public class GridBoard : MonoBehaviour
    {
        public int Cols { get; private set; }
        public int Rows { get; private set; }
        /// <summary>
        /// The bottom row's index. 0 normally; a board that grows downward (the room grows with the players) has
        /// rows below 0, so every existing cell keeps its index and its place when rows are added at the bottom.
        /// </summary>
        public int MinRow { get; private set; }
        public int MaxRow => MinRow + Rows - 1;
        public float S { get; private set; }
        /// <summary>World position of the centre of cell (0,0).</summary>
        public Vector3 Origin { get; private set; }
        public Spout Spout { get; private set; }

        PipePiece[,] cells;

        /// <summary>One end of a PEX tube: the fitting sits in 'cell', along its 'edge', and acts as an open end facing
        /// the neighbouring tile across that edge.</summary>
        public struct Port : System.IEquatable<Port>
        {
            public Vector2Int cell;
            public Dir edge;
            public Port(Vector2Int c, Dir e) { cell = c; edge = e; }
            /// <summary>The tile this end faces (where liquid comes from or goes to).</summary>
            public Vector2Int Facing => cell + DirUtil.Offset(edge);
            public bool Equals(Port o) => cell == o.cell && edge == o.edge;
            public override bool Equals(object o) => o is Port p && Equals(p);
            public override int GetHashCode() => cell.GetHashCode() * 4 + (int)edge;
            public override string ToString() => $"{cell}{edge}";
        }

        // PEX tubes aren't in the cells: they're registered by their two edge ports (a half-laid tube reserves its first one)
        readonly List<PipePiece> pex = new List<PipePiece>();
        readonly Dictionary<Port, PipePiece> ports = new Dictionary<Port, PipePiece>();

        public struct Delta
        {
            public List<PipePiece> newlyConnected;    // ordered by distance from the spout
            public List<PipePiece> newlyDisconnected;
        }

        public void Build(GameConfig cfg, Vector3 origin) =>
            Build(cfg, origin, cfg.columns, cfg.rows, 0,
                new Vector2Int(Mathf.Clamp(cfg.spoutCell.x, 0, cfg.columns - 1), Mathf.Clamp(cfg.spoutCell.y, 0, cfg.rows - 1)));

        /// <summary>A cols x rows board whose rows run from minRow up, with the spout in spoutCell.</summary>
        public void Build(GameConfig cfg, Vector3 origin, int cols, int rows, int minRow, Vector2Int spoutCell)
        {
            Cols = cols; Rows = rows; MinRow = minRow; S = cfg.tileSize; Origin = origin;
            cells = new PipePiece[Cols, Rows];

            BuildTiles();

            var sc = new Vector2Int(Mathf.Clamp(spoutCell.x, 0, Cols - 1), Mathf.Clamp(spoutCell.y, MinRow, MaxRow));
            Spout = Spout.Create(transform, sc, cfg.spoutDirection, CellCenter(sc), S);
        }

        Transform tilesRoot;

        /// <summary>The tiles and the hazard-striped border for the current size.</summary>
        void BuildTiles()
        {
            if (tilesRoot != null) Destroy(tilesRoot.gameObject);
            var a = Mats.Lit(Theme.TileA, 0.5f);
            var b = Mats.Lit(Theme.TileB, 0.5f);
            var tiles = Prims.Empty("Tiles", transform, Vector3.zero).transform;
            tilesRoot = tiles;
            Vector3 min = Min;
            float w = Cols * S, d = Rows * S;
            // dark base so the gaps between tiles read as panel seams
            Prims.Make(PrimitiveType.Cube, tiles, min + new Vector3(w * 0.5f, -0.005f, d * 0.5f), new Vector3(w, 0.02f, d), Mats.Lit(Theme.BoardBase, 0.3f), null, "BoardBase");
            for (int x = 0; x < Cols; x++)
            for (int y = MinRow; y <= MaxRow; y++)
                Prims.Make(PrimitiveType.Cube, tiles, CellCenter(new Vector2Int(x, y)),
                    new Vector3(S * 0.95f, 0.04f, S * 0.95f), ((x + y) & 1) == 0 ? a : b, null, $"Tile_{x}_{y}");

            // hazard-striped border (no colliders)
            var black = Mats.Lit(Theme.Ink, 0.3f);
            var yellow = Mats.Lit(Theme.Hazard, 0.4f);
            const float seg = 0.4f, bw = 0.22f;
            // stripes stretch a touch so each run ends exactly at its corner (the top/bottom runs cover the corners)
            float runX = w + bw * 2f, runZ = d;
            int nx = Mathf.Max(1, Mathf.RoundToInt(runX / seg)), nz = Mathf.Max(1, Mathf.RoundToInt(runZ / seg));
            float sx = runX / nx, sz = runZ / nz;
            for (int i = 0; i < nx; i++)
            {
                var m = (i & 1) == 0 ? black : yellow;
                float x = -bw + (i + 0.5f) * sx;
                Prims.Make(PrimitiveType.Cube, tiles, min + new Vector3(x, 0.01f, -bw * 0.5f), new Vector3(sx, 0.03f, bw), m, null, "Border");
                Prims.Make(PrimitiveType.Cube, tiles, min + new Vector3(x, 0.01f, d + bw * 0.5f), new Vector3(sx, 0.03f, bw), m, null, "Border");
            }
            for (int i = 0; i < nz; i++)
            {
                var m = (i & 1) == 0 ? black : yellow;
                float z = (i + 0.5f) * sz;
                Prims.Make(PrimitiveType.Cube, tiles, min + new Vector3(-bw * 0.5f, 0.01f, z), new Vector3(bw, 0.03f, sz), m, null, "Border");
                Prims.Make(PrimitiveType.Cube, tiles, min + new Vector3(w + bw * 0.5f, 0.01f, z), new Vector3(bw, 0.03f, sz), m, null, "Border");
            }
        }

        /// <summary>
        /// The room grew: the board becomes cols x rows with its bottom row at minRow (more columns on the right, more
        /// rows below). Every placed piece, the spout and every cell index stay exactly where they are.
        /// </summary>
        public void Grow(int cols, int rows, int minRow)
        {
            if (cols < Cols || minRow > MinRow || minRow + rows - 1 < MaxRow) { Debug.LogWarning("[UnderPressure] GridBoard.Grow can't shrink the board."); return; }
            var grown = new PipePiece[cols, rows];
            for (int x = 0; x < Cols; x++)
            for (int y = 0; y < Rows; y++)
                grown[x, y + (MinRow - minRow)] = cells[x, y];
            cells = grown;
            Cols = cols; Rows = rows; MinRow = minRow;
            BuildTiles();
        }

        // ------------------------------------------------------------------ coordinates

        public Vector3 CellCenter(Vector2Int c) => Origin + new Vector3(c.x * S, 0f, c.y * S);

        public Vector2Int WorldToCell(Vector3 p) =>
            new Vector2Int(Mathf.RoundToInt((p.x - Origin.x) / S), Mathf.RoundToInt((p.z - Origin.z) / S));

        public bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= MinRow && c.x < Cols && c.y <= MaxRow;

        public Vector3 Min => Origin + new Vector3(-0.5f * S, 0, (MinRow - 0.5f) * S);
        public Vector3 Max => Origin + new Vector3((Cols - 0.5f) * S, 0, (MaxRow + 0.5f) * S);

        // ------------------------------------------------------------------ occupancy

        public PipePiece Get(Vector2Int c) => InBounds(c) ? cells[c.x, c.y - MinRow] : null;
        public bool IsSpout(Vector2Int c) => Spout != null && c == Spout.Cell;
        public bool IsFree(Vector2Int c) => InBounds(c) && !IsSpout(c) && cells[c.x, c.y - MinRow] == null;

        public void Place(PipePiece p, Vector2Int c)
        {
            cells[c.x, c.y - MinRow] = p;
            p.SetCell(c);
        }

        public PipePiece Remove(Vector2Int c)
        {
            var p = Get(c);
            if (p != null) cells[c.x, c.y - MinRow] = null;
            return p;
        }

        public IEnumerable<PipePiece> AllPlaced()
        {
            for (int x = 0; x < Cols; x++)
            for (int y = 0; y < Rows; y++)
                if (cells[x, y] != null) yield return cells[x, y];
        }

        /// <summary>Every installed piece: the tiles' pieces and the laid PEX tubes.</summary>
        public IEnumerable<PipePiece> AllPieces()
        {
            foreach (var p in AllPlaced()) yield return p;
            foreach (var p in pex) if (p != null) yield return p;
        }

        // ------------------------------------------------------------------ PEX ports

        public IReadOnlyList<PipePiece> Pex => pex;

        /// <summary>The PEX tube with an end (laid or half-laid) at this port, or null.</summary>
        public PipePiece PexAt(Port port) => ports.TryGetValue(port, out var p) && p != null ? p : null;
        public PipePiece PexAt(Vector2Int c, Dir e) => PexAt(new Port(c, e));

        /// <summary>Every PEX end (laid or half-laid) in this cell.</summary>
        public IEnumerable<(Port port, PipePiece tube)> PortsIn(Vector2Int c)
        {
            foreach (var d in DirUtil.All)
            {
                var t = PexAt(c, d);
                if (t != null) yield return (new Port(c, d), t);
            }
        }

        /// <summary>
        /// Can a PEX fitting go here? The tile must be on the board (not the spout), the edge free (no other fitting,
        /// and the tile's pipe doesn't open onto it), and the tile it faces on the board (or the spout).
        /// </summary>
        public bool PortFree(Port port)
        {
            if (!InBounds(port.cell) || IsSpout(port.cell) || ports.ContainsKey(port)) return false;
            var here = Get(port.cell);
            if (here != null && here.HasOpening(port.edge)) return false;
            var f = port.Facing;
            return InBounds(f) || IsSpout(f);
        }

        /// <summary>Would this piece, placed in cell c, open onto a PEX fitting's edge there? (Not allowed.)</summary>
        public bool OpensOntoFitting(PipePiece piece, Vector2Int c)
        {
            foreach (var o in piece.WorldOpenings()) if (ports.ContainsKey(new Port(c, o))) return true;
            return false;
        }

        /// <summary>A half-laid tube's first fitting holds its port (nothing else can go there).</summary>
        public void Reserve(Port port, PipePiece p) => ports[port] = p;
        public void Unreserve(Port port, PipePiece p) { if (PexAt(port) == p) ports.Remove(port); }

        public void PlacePex(PipePiece p, Port a, Port b)
        {
            if (!pex.Contains(p)) pex.Add(p);
            ports[a] = p;
            ports[b] = p;
            p.SetCell(a.cell);
        }

        /// <summary>Take a PEX tube off the board (laid or half-laid): its ports are free again.</summary>
        public void RemovePex(PipePiece p)
        {
            pex.Remove(p);
            var gone = new List<Port>();
            foreach (var kv in ports) if (kv.Value == p) gone.Add(kv.Key);
            foreach (var k in gone) ports.Remove(k);
        }

        /// <summary>
        /// What takes liquid coming into cell n from side 'from' (the edge it crosses): a laid PEX tube's fitting on that
        /// edge, or the cell's pipe by its opening there. 'atA' = it goes in at the channel's a end (always, for an arm
        /// into a hub); 'accepts' = it can come in that way (a merge's outlet is one-way). False if nothing's there.
        /// </summary>
        public bool Entry(Vector2Int n, Dir from, out PipePiece p, out int ch, out bool atA, out bool accepts)
        {
            p = null; ch = -1; atA = false; accepts = false;
            if (!InBounds(n) || IsSpout(n)) return false;
            var tube = PexAt(n, from);
            if (tube != null && tube.State == PieceState.Placed && tube.PexEnds(out var a, out _))
            {
                p = tube; ch = 0; atA = a.cell == n && a.edge == from; accepts = true;
                return true;
            }
            var q = Get(n);
            if (q == null || q.State != PieceState.Placed) return false;
            int c = q.ChannelWithOpening(from);
            if (c < 0) return false;
            p = q; ch = c;
            atA = q.IsArmChannel(c) || q.WorldA(c) == from;
            accepts = q.Accepts(from);
            return true;
        }

        /// <summary>Where liquid travelling through this channel leaves it: the cell it leaves from and the way out.</summary>
        public (Vector2Int cell, Dir dir) ExitOf(PipePiece p, int ch, bool fromA)
        {
            if (p.Type == PipeType.Pex && p.PexEnds(out var a, out var b))
                return fromA ? (b.cell, b.edge) : (a.cell, a.edge);
            return (p.Cell, fromA ? p.WorldB(ch) : p.WorldA(ch));
        }

        /// <summary>The places liquid can leave this piece into a neighbour, each as (cell, way out).</summary>
        IEnumerable<(Vector2Int cell, Dir dir)> Outlets(PipePiece p)
        {
            if (p.Type == PipeType.Pex)
            {
                if (p.PexEnds(out var a, out var b)) { yield return (a.cell, a.edge); yield return (b.cell, b.edge); } // both ways
                yield break;
            }
            foreach (var o in p.WorldOpenings()) if (p.Feeds(o)) yield return (p.Cell, o);
        }

        /// <summary>Is this pipe's opening 'o' joined to something (a neighbouring pipe, a laid PEX fitting, the spout)?</summary>
        public bool JoinedAt(PipePiece p, Dir o)
        {
            var n = p.Cell + DirUtil.Offset(o);
            if (IsSpout(n)) return Spout.Out == DirUtil.Opposite(o) && p.Accepts(o);
            var tube = PexAt(n, DirUtil.Opposite(o));
            if (tube != null && tube.State == PieceState.Placed) return p.Type != PipeType.Drain && (p.Feeds(o) || p.Accepts(o));
            return PipePiece.Joins(p, o, Get(n)); // (nothing clamps onto a drain)
        }

        // ------------------------------------------------------------------ connectivity

        /// <summary>Which placed pieces are structurally connected to the spout (latched), and which just changed.</summary>
        public Delta Recompute(bool animate, float baseDelay = 0f)
        {
            var depth = new Dictionary<PipePiece, int>();
            var queue = new Queue<(Vector2Int cell, Dir from, int d)>();
            queue.Enqueue((Spout.Cell + DirUtil.Offset(Spout.Out), DirUtil.Opposite(Spout.Out), 0));
            while (queue.Count > 0)
            {
                var (cell, from, d) = queue.Dequeue();
                if (!Entry(cell, from, out var p, out _, out _, out bool accepts) || depth.ContainsKey(p) || !accepts) continue; // (a merge's outlet doesn't take liquid in)
                depth[p] = d;
                foreach (var (oc, o) in Outlets(p)) queue.Enqueue((oc + DirUtil.Offset(o), DirUtil.Opposite(o), d + 1));
            }

            var delta = new Delta { newlyConnected = new List<PipePiece>(), newlyDisconnected = new List<PipePiece>() };
            foreach (var p in AllPieces())
            {
                bool now = depth.ContainsKey(p);
                if (now && !p.Connected) delta.newlyConnected.Add(p);
                if (!now && p.Connected) delta.newlyDisconnected.Add(p);
            }
            delta.newlyConnected.Sort((x, y) => depth[x].CompareTo(depth[y]));

            foreach (var p in AllPieces())
            {
                var joined = new HashSet<Dir>();
                foreach (var o in p.WorldOpenings())
                    if (JoinedAt(p, o)) joined.Add(o);
                int rank = delta.newlyConnected.IndexOf(p);
                float delay = baseDelay + (rank > 0 ? rank * 0.08f : 0f);
                p.ApplyConnection(depth.ContainsKey(p), joined, delay, animate);
            }

            Entry(Spout.Cell + DirUtil.Offset(Spout.Out), DirUtil.Opposite(Spout.Out), out var first, out _, out _, out _);
            Spout.SetClamp(first != null && depth.ContainsKey(first), animate);
            return delta;
        }

        public Rect CellRect(Vector2Int c)
        {
            var center = CellCenter(c);
            return new Rect(center.x - S * 0.5f, center.z - S * 0.5f, S, S);
        }
    }
}
