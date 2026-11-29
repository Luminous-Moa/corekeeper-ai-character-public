using System;
using System.Collections.Generic;
using System.Text;

// 할당줄이기 alloc1 (work/2026-11/2026-11-23-모드성능-설계/impl-5.md): the same results with less garbage per decision preparation.
//   AL1-AL3: AITunnelMerge.Expansion on a pooled scratch (A2) — pops, asks, folds, parents and distances the same as a fresh
//            expansion's, also right after other expansions used (and grew) the pooled parts; a released one cannot be read;
//            the pool is bounded; the steady bytes of a pooled expansion are a small part of a fresh one's.
// The other parts (A4…) are added below with their commits.
public static partial class AllocTests
{
    public static void Run()
    {
        Expansions();
        Areas();
        Reach();
        Json();
    }

    // a random cost grid: -1 wall (no way), else 1..9; some tiles "open the edge"
    sealed class Grid
    {
        public readonly int W, H; public readonly int[,] Cost; public readonly bool[,] Edge;
        public Grid(Random r, int w, int h, double walls)
        {
            W = w; H = h; Cost = new int[w, h]; Edge = new bool[w, h];
            for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) { Cost[x, y] = r.NextDouble() < walls ? -1 : 1 + r.Next(9); Edge[x, y] = r.NextDouble() < 0.03; }
        }
        public int Ask(int x, int y, out AITunnelMerge.AskFact f)
        {
            f = default;
            int c = Cost[x, y];
            if (c == 9) f.Unknown = true;
            if (c < 0) { f.ToolShort = true; f.Example = x * 31 + y; f.RedOk = (x + y) % 2 == 0; f.Red = (x * 7 + y) % 50; }
            return c;
        }
    }

    // everything an expansion answers, after running it to the end, as text
    static string Run(AITunnelMerge.Expansion e, Grid g, (int x, int y) start)
    {
        while (!e.Done) e.Step();
        var sb = new StringBuilder();
        sb.Append($"exp {e.Expanded} pops {e.Pops} asks {e.Asks} capped {e.Capped};");
        for (int i = 0; i < e.Asks; i++) { var t = e.AskTile(i); var f = e.AskFactAt(i); sb.Append($"{t.x},{t.y}:{f.Unknown}{f.ToolShort}{f.Red}{f.Example} "); }
        for (int x = 0; x < g.W; x++)
            for (int y = 0; y < g.H; y++)
            {
                if (!e.Settled((x, y), out int pop, out int ord)) continue;
                e.TryDistance(x, y, out long d);
                var p = (x, y) == start ? (0, 0) : e.Parent((x, y));
                var fold = e.FoldAt(e.PrefixLength(pop));
                sb.Append($"|{x},{y} p{pop} o{ord} d{d} <{p.Item1},{p.Item2} f{fold.Unknown}/{fold.ToolShort}/{fold.Red}/{fold.Example}/{fold.Closed}");
            }
        return sb.ToString();
    }

    static AITunnelMerge.Expansion Make(Grid g, (int x, int y) s, bool closed, int guard, bool pooled) =>
        new AITunnelMerge.Expansion(s, (0, 0), (g.W - 1, g.H - 1), g.Ask, closed ? (Func<int, int, bool>)((x, y) => g.Edge[x, y]) : null, guard, pooled);

    static void Expansions()
    {
        var sc = typeof(AITunnelMerge.Expansion.Scratch);
        AITunnelMerge.Expansion.Scratch.ClearPool();
        // AL1: 300 random graphs; for each a fresh (unpooled) expansion against a pooled one taken right after two other pooled
        // expansions (other sizes, other graphs, one closed) were released into the pool — every answer the same
        var r = new Random(20261124);
        int same = 0, total = 0, reusedBefore = (int)AITunnelMerge.Expansion.Scratch.Reused;
        for (int k = 0; k < 300; k++)
        {
            var g = new Grid(r, 8 + r.Next(60), 8 + r.Next(60), 0.1 + 0.3 * r.NextDouble());
            var s = (r.Next(g.W), r.Next(g.H)); if (g.Cost[s.Item1, s.Item2] < 0) g.Cost[s.Item1, s.Item2] = 1;
            bool closed = r.Next(3) == 0; int guard = r.Next(4) == 0 ? 50 + r.Next(400) : AITunnelSearch.GuardMax;
            string fresh = Run(Make(g, s, closed, guard, false), g, s);
            for (int o = 0; o < 2; o++)
            {
                var og = new Grid(r, 10 + r.Next(80), 10 + r.Next(80), 0.2);
                var oe = Make(og, (og.W / 2, og.H / 2), o == 0, AITunnelSearch.GuardMax, true);
                Run(oe, og, (og.W / 2, og.H / 2));
                oe.Release();
            }
            var pe = Make(g, s, closed, guard, true);
            string pooled = Run(pe, g, s);
            pe.Release();
            total++; if (pooled == fresh) same++;
            else if (total - same <= 2) Program.Check(false, $"AL1 graph {k}: pooled differs at {First(fresh, pooled)}");
        }
        long reused = AITunnelMerge.Expansion.Scratch.Reused - reusedBefore;
        Program.Check(same == total && reused >= total, $"AL1. a pooled expansion (its parts used and grown by other expansions just before) = a fresh one: pops, asks and their facts, settle order, distances, parents, folds ({same}/{total} graphs, parts reused {reused} times)");

        // AL2: a released expansion cannot be read (its records are gone), its counts stay; a second release does nothing
        {
            var g = new Grid(new Random(5), 30, 30, 0.2); g.Cost[15, 15] = 1;
            var e = Make(g, (15, 15), false, AITunnelSearch.GuardMax, true);
            Run(e, g, (15, 15));
            int asks = e.Asks, exp = e.Expanded;
            e.Release(); e.Release();
            bool threw = false; try { e.Settled((15, 15), out _, out _); } catch (Exception) { threw = true; }
            bool threw2 = false; try { e.AskTile(0); } catch (Exception) { threw2 = true; }
            Program.Check(threw && threw2 && e.Released && e.Done && e.Asks == asks && e.Expanded == exp,
                $"AL2. a released expansion throws on a read (Settled, AskTile) and keeps its counts (asks {asks}, expanded {exp}); a second release does nothing");
        }

        // AL3: the pool is bounded (PoolMax idle parts; a part grown past KeepMaxRecs is not kept), and a pooled expansion's
        // steady bytes are a small part of a fresh one's (old code: every expansion grows its parts again)
        {
            AITunnelMerge.Expansion.Scratch.ClearPool();
            var list = new List<AITunnelMerge.Expansion>();
            var g = new Grid(new Random(6), 50, 50, 0.15); g.Cost[25, 25] = 1;
            for (int i = 0; i < 12; i++) { var e = Make(g, (25, 25), false, AITunnelSearch.GuardMax, true); Run(e, g, (25, 25)); list.Add(e); }
            foreach (var e in list) e.Release();
            int pooledN = AITunnelMerge.Expansion.Scratch.Pooled;
            var big = new Grid(new Random(7), 260, 260, 0.05); big.Cost[130, 130] = 1;   // 67600 cells > KeepMaxRecs (32768)
            var be = Make(big, (130, 130), false, AITunnelSearch.GuardMax, true); while (!be.Done) be.Step();
            int before = AITunnelMerge.Expansion.Scratch.Pooled; be.Release();
            bool bigDropped = AITunnelMerge.Expansion.Scratch.Pooled == before;
            long Bytes(bool pooled)
            {
                long best = long.MaxValue;
                for (int i = 0; i < 5; i++)
                {
                    long b0 = GC.GetAllocatedBytesForCurrentThread();
                    var e = Make(g, (25, 25), false, AITunnelSearch.GuardMax, pooled); while (!e.Done) e.Step(); e.Release();
                    best = Math.Min(best, GC.GetAllocatedBytesForCurrentThread() - b0);
                }
                return best;
            }
            long fresh = Bytes(false), pooledB = Bytes(true);
            Program.Check(pooledN == AITunnelMerge.Expansion.Scratch.PoolMax && bigDropped && pooledB * 10 < fresh,
                $"AL3. 12 released expansions leave {pooledN} idle parts (PoolMax {AITunnelMerge.Expansion.Scratch.PoolMax}); one grown past {AITunnelMerge.Expansion.Scratch.KeepMaxRecs} records is not kept ({bigDropped}); 2500 cells: fresh {fresh} B, pooled steady {pooledB} B");
        }
    }


    // ---------------------------------------------------------------- A4: the area analysis on the thread's arrays
    static string Dump(AIAreaRules.Map m)
    {
        var sb = new StringBuilder();
        sb.Append($"cells {m.Cells} ox {m.Ox} oy {m.Oy} w {m.W};");
        void Grid<T>(string n, T[] g) { sb.Append(n).Append(g == null ? "-" : g.Length.ToString()).Append(':'); if (g != null) foreach (var v in g) sb.Append(v).Append(','); sb.Append(';'); }
        Grid("area", m.AreaGrid); Grid("conn", m.ConnectorGrid); Grid("core", m.CoreGrid); Grid("clear", m.ClearGrid);
        foreach (var a in m.Areas)
        {
            sb.Append($"A{a.Index} n{a.Count} c{a.Centre.X},{a.Centre.Y} j{a.Junction} owner{ReferenceEquals(a.Owner, m)}[");
            foreach (var e in a.Exits) { sb.Append($"{e.Kind} {e.Gate.X},{e.Gate.Y} go{e.GateOut} s{e.Sector} to{e.ToArea} u{e.Unexplored} d{e.DeadEnd} l{e.Loop} k{e.Connector} m"); foreach (var c in e.Mouth) sb.Append(c.X).Append(',').Append(c.Y).Append(' '); foreach (var o in e.MouthOut) sb.Append(o); sb.Append('|'); }
            foreach (var kv in a.ExitIndex) sb.Append(kv.Key).Append('=').Append(kv.Value.Count).Append(' ');
            sb.Append(']');
        }
        foreach (var c in m.Connectors)
        {
            sb.Append($"C{c.Index}[");
            foreach (var x in c.Cells) sb.Append(x.X).Append(',').Append(x.Y).Append(' ');
            sb.Append('/'); foreach (var x in c.Areas) sb.Append(x).Append(' ');
            sb.Append('/'); foreach (var o in c.Openings) sb.Append($"{o.Inside.X},{o.Inside.Y}>{o.Outside.X},{o.Outside.Y}@{o.Area} ");
            sb.Append('/'); foreach (var x in c.Edge) sb.Append(x.X).Append(',').Append(x.Y).Append(' ');
            sb.Append(']');
        }
        return sb.ToString();
    }

    // a random cave: rooms, corridors, pillars (islands), unknown patches; centre walkable
    static Func<AITravelRules.Cell, bool?> Cave(Random r, int cx, int cy)
    {
        var walk = new HashSet<(int, int)>(); var unknown = new HashSet<(int, int)>();
        int rooms = 2 + r.Next(9);
        var centres = new List<(int, int)> { (cx, cy) };
        for (int i = 0; i < rooms; i++) centres.Add((cx - 45 + r.Next(91), cy - 45 + r.Next(91)));
        foreach (var (x0, y0) in centres) { int w = 2 + r.Next(9), h = 2 + r.Next(9); for (int x = x0 - w; x <= x0 + w; x++) for (int y = y0 - h; y <= y0 + h; y++) walk.Add((x, y)); }
        for (int i = 1; i < centres.Count; i++) { var (ax, ay) = centres[i - 1]; var (bx, by) = centres[i]; int wid = 1 + r.Next(3); for (int x = Math.Min(ax, bx); x <= Math.Max(ax, bx); x++) for (int d = 0; d < wid; d++) walk.Add((x, ay + d)); for (int y = Math.Min(ay, by); y <= Math.Max(ay, by); y++) for (int d = 0; d < wid; d++) walk.Add((bx + d, y)); }
        for (int i = 0; i < 20; i++) { var (x0, y0) = centres[r.Next(centres.Count)]; walk.Remove((x0 + r.Next(5) - 2, y0 + r.Next(5) - 2)); }   // pillars
        for (int i = 0; i < 4; i++) { int x0 = cx - 48 + r.Next(97), y0 = cy - 48 + r.Next(97), s = 3 + r.Next(15); for (int x = x0; x < x0 + s; x++) for (int y = y0; y < y0 + s; y++) unknown.Add((x, y)); }
        walk.Add((cx, cy)); unknown.Remove((cx, cy));
        return c => unknown.Contains((c.X, c.Y)) ? (bool?)null : walk.Contains((c.X, c.Y));
    }

    static void Areas()
    {
        // AL4: 200 random caves analysed one after another on this thread (its arrays reused, left dirty by the cave before)
        // = each analysed alone on a new thread (new arrays: the old code's first use), with and without the room model and
        // through the observed map (the game's path); old code: the same by construction, so this fails only if reuse leaks
        var r = new Random(1124); int same = 0, total = 0;
        for (int k = 0; k < 200; k++)
        {
            int cx = r.Next(-500, 500), cy = r.Next(-500, 500);
            var cave = Cave(r, cx, cy); bool room = k % 3 != 0; var centre = new AITravelRules.Cell(cx, cy);
            var grid = new ObservedGrid();
            for (int x = cx - 60; x <= cx + 60; x++) for (int y = cy - 60; y <= cy + 60; y++) { var v = cave(new AITravelRules.Cell(x, y)); if (v.HasValue) grid.Set(new AITravelRules.Cell(x, y), v.Value); }
            string here1 = Dump(AIAreaRules.Analyze(centre, cave, AIAreaRules.WindowRadius, room));
            string here2 = Dump(AIAreaRules.Analyze(centre, grid, AIAreaRules.WindowRadius, room));
            string alone1 = null, alone2 = null;
            var t = new System.Threading.Thread(() => { alone1 = Dump(AIAreaRules.Analyze(centre, cave, AIAreaRules.WindowRadius, room)); });
            t.Start(); t.Join();
            var t2 = new System.Threading.Thread(() => { alone2 = Dump(AIAreaRules.Analyze(centre, grid, AIAreaRules.WindowRadius, room)); });
            t2.Start(); t2.Join();
            total++; if (here1 == alone1 && here2 == alone2 && here1 == here2) same++;
            else if (total - same <= 2) Program.Check(false, $"AL4 cave {k}: {First(alone1, here1)} / {First(alone2, here2)}");
        }
        Program.Check(same == total, $"AL4. the area analysis on this thread's reused arrays (each cave after another) = alone on new arrays: grids, areas, exits, connectors ({same}/{total} caves, function and observed map, room model on/off)");
        // AL5: the second analysis of a window allocates at least 0.3 MB less than a first one on a new thread (old code: the same)
        var cv = Cave(new Random(9), 0, 0); var c0 = new AITravelRules.Cell(0, 0);
        long firstB = 0;
        var th = new System.Threading.Thread(() => { long b0 = GC.GetAllocatedBytesForCurrentThread(); AIAreaRules.Analyze(c0, cv); firstB = GC.GetAllocatedBytesForCurrentThread() - b0; });
        th.Start(); th.Join();
        AIAreaRules.Analyze(c0, cv);
        long b1 = GC.GetAllocatedBytesForCurrentThread(); AIAreaRules.Analyze(c0, cv); long again = GC.GetAllocatedBytesForCurrentThread() - b1;
        Program.Check(firstB - again >= 300_000, $"AL5. an analysis on the thread's arrays allocates {again} B against {firstB} B for a first one (9 int + 3 bool + 1 sbyte per-cell arrays of 97x97 not made again)");
    }


    // ---------------------------------------------------------------- A5: the reach searches' FIFO
    static void Reach()
    {
        var bfs = typeof(AIBaseGuard).GetMethod("Bfs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        var spread = typeof(AIBaseGuard).GetMethod("Spread", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Func<GuardCell, bool>[] oks = { c => c == GuardCell.Open, c => c == GuardCell.Open || c == GuardCell.OwnDoor, c => c == GuardCell.Open || c == GuardCell.Unknown, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low };
        var r = new Random(611); int same = 0, total = 0;
        for (int k = 0; k < 400; k++)
        {
            int n = 5 + r.Next(50); var g = GuardGrid.Make(r.Next(-50, 50), r.Next(-50, 50), n, GuardCell.Open);
            double pw = r.NextDouble() * 0.5;
            for (int i = 0; i < g.cell.Length; i++) { double v = r.NextDouble(); g.cell[i] = v < pw ? GuardCell.Closed : v < pw + 0.1 ? GuardCell.Unknown : v < pw + 0.15 ? GuardCell.OwnDoor : v < pw + 0.2 ? GuardCell.Low : GuardCell.Open; }
            var from = r.Next(10) == 0 ? (g.loX - 3, g.loY) : (g.loX + r.Next(n), g.loY + r.Next(n));
            var ok = oks[r.Next(oks.Length)];
            Func<int, bool> nb = r.Next(3) == 0 ? (Func<int, bool>)(i => i % 7 == 0) : null;
            var via1 = new int[n * n]; var via2 = new int[n * n];
            var a1 = OldGuard57738.BfsOld(g, from, ok, via1, out bool b1);
            var args = new object[] { g, from, ok, via2, false };
            var a2 = (int[])bfs.Invoke(null, args); bool b2 = (bool)args[4];
            var s1 = OldGuard57738.SpreadOld(g, from, ok, nb);
            var s2 = (bool[])spread.Invoke(null, new object[] { g, from, ok, nb });
            total++;
            if (b1 == b2 && System.Linq.Enumerable.SequenceEqual(a1, a2) && System.Linq.Enumerable.SequenceEqual(via1, via2) && System.Linq.Enumerable.SequenceEqual(s1, s2)) same++;
        }
        Program.Check(same == total, $"AL6. the reach map's Bfs (distances, first door, border) and Spread (with the border rows and noBorder) on the thread's FIFO = the 57738b56 ones (Queue, an array per border row) copied as they were ({same}/{total} grids)");
        // AL7: bytes of one Spread of 49x49 after the first: the result only (old: a Queue grown to the region and 49 border arrays)
        var gg = GuardGrid.Make(0, 0, 49, GuardCell.Open); Func<GuardCell, bool> okk = c => c == GuardCell.Open;
        spread.Invoke(null, new object[] { gg, (24, 24), okk, null });
        long t0 = GC.GetAllocatedBytesForCurrentThread(); spread.Invoke(null, new object[] { gg, (24, 24), okk, null }); long nw = GC.GetAllocatedBytesForCurrentThread() - t0;
        t0 = GC.GetAllocatedBytesForCurrentThread(); OldGuard57738.SpreadOld(gg, (24, 24), okk); long od = GC.GetAllocatedBytesForCurrentThread() - t0;
        Program.Check(nw < 2401 + 400 && od > 3 * nw, $"AL7. one Spread of 49x49: {nw} B now (the result and the call), {od} B in the 57738b56 copy");
    }

    // ---------------------------------------------------------------- A6: the decision body's string escape
    static void Json()
    {
        Program.Check(SrcCut.JsonCut.Missing == null, "AL8a. the srccut of AIBrain.Q (and its builder field) found its members: " + (SrcCut.JsonCut.Missing ?? "yes"));
        if (SrcCut.JsonCut.Missing != null) return;
        var r = new Random(77); int same = 0, total = 0;
        string pool = "가나다 abc\"\\\n\r\t{}[],:é" + (char)1 + (char)0x1f + (char)0x7f + (char)0x2028 + (char)0xD83D + (char)0xDE00;
        for (int k = 0; k < 3000; k++)
        {
            var sb0 = new StringBuilder(); int len = r.Next(k % 50 == 0 ? 5000 : k % 997 == 0 ? 70000 : 80);   // now and then past QKeepChars
            for (int i = 0; i < len; i++) sb0.Append(r.Next(4) == 0 ? (char)r.Next(0, 0x30) : pool[r.Next(pool.Length)]);
            string x = sb0.ToString();
            total++; if (SrcCut.JsonCut.Q(x) == OldQ57738.Q(x)) same++;   // one after another: the thread's builder held the text before
        }
        bool newThrows = false, oldThrows = false;
        try { SrcCut.JsonCut.Q(null); } catch (NullReferenceException) { newThrows = true; }
        try { OldQ57738.Q(null); } catch (NullReferenceException) { oldThrows = true; }
        bool afterNull = SrcCut.JsonCut.Q("a\"b") == OldQ57738.Q("a\"b");
        Program.Check(same == total && newThrows && oldThrows && afterNull, $"AL8b. Q on the thread's builder = the 57738b56 Q ({same}/{total} texts in a row: quotes, backslashes, control characters, Korean, surrogates, 70000 characters; null throws as before and the next text is right)");
        string loop = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Loop.cs")).Replace("\r\n", "\n");
        int a = loop.IndexOf("private static IEnumerable<int> BuildJsonSteps(");
        string body = a < 0 ? "" : loop.Substring(a, loop.IndexOf("\n    }\n", a) - a);
        Program.Check(body.Contains("var sb = new StringBuilder(size);") && System.Text.RegularExpressions.Regex.Matches(body, @"Append\(Q\(").Count == 5,
            "AL8c. BuildJsonSteps makes its builder at the body's size once; its five texts go through Q as before");
        var big = new string('가', 20000); SrcCut.JsonCut.Q(big);
        long t0 = GC.GetAllocatedBytesForCurrentThread(); SrcCut.JsonCut.Q(big); long nw = GC.GetAllocatedBytesForCurrentThread() - t0;
        t0 = GC.GetAllocatedBytesForCurrentThread(); OldQ57738.Q(big); long od = GC.GetAllocatedBytesForCurrentThread() - t0;
        Program.Check(nw < 2 * 20002 + 100 && od > 2 * nw, $"AL8d. Q of a 20000-character text: {nw} B now (the text only), {od} B with the old Q (its own builder grown from 16, and the text)");
    }

    static string First(string a, string b)
    {
        int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        return $"char {i}: '{Cut(a, i)}' vs '{Cut(b, i)}'";
    }
    static string Cut(string s, int i) => i >= s.Length ? "<end>" : s.Substring(i, Math.Min(60, s.Length - i));
}
