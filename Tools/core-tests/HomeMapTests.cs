using System;
using System.Collections.Generic;
using System.Linq;

// 모드성능 S3 (work/2026-11/2026-11-23-모드성능-설계/design.md 2-B C, 4-2, Q4 (a)): Core/AIHomeMap.cs — the home distance map
// against the forward search the retreat way used (AITunnelSearch.FindJob, the walk-only plan's search: one pass, no edge
// policy) on random synthetic cost grids (-1 no way, 1 open, 2 a door tile):
//   HM1 the whole map: every start's way cost = the forward search's path cost, the same reachability, the way valid and
//       ending at home; how often the first 30 tiles are the very same tiles (ties may pick another way of the same cost)
//   HM2 built in steps of 1 / 32 / 4096 = the same distances
//   HM3 while building: a Ready answer is already exact; NotReady before; the work before a start is ready
//   HM4 repairs (tiles closed, opened, made a door, the source closed / opened): after each, the distances = a fresh build of
//       the changed costs, at every tile; Ready answers during a repair exact too
//   HM5 the source moved (Begin again) / dropped (Clear: a world change) / the tile cap; a closed source; start = source;
//       a start on a closed tile (answered from its neighbours, as the forward search starts anywhere); a 0 cost refused
//   HM6 cost changes while the map is still building: the finished map = a fresh build
public static class HomeMapTests
{
    sealed class Grid
    {
        public int W, H, Ox, Oy; public int[,] C;
        public int Cost(int x, int y) { x -= Ox; y -= Oy; return x < 0 || y < 0 || x >= W || y >= H ? -1 : C[x, y]; }
        public IEnumerable<(int x, int y)> Tiles() { for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) yield return (x + Ox, y + Oy); }
    }
    static Grid Make(Random r, int w, int h, double pWall, double pDoor)
    {
        var g = new Grid { W = w, H = h, Ox = r.Next(-200, 200), Oy = r.Next(-200, 200), C = new int[w, h] };
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) { double p = r.NextDouble(); g.C[x, y] = p < pWall ? -1 : p < pWall + pDoor ? 2 : 1; }
        return g;
    }
    static (int x, int y) Pick(Random r, Grid g) => (g.Ox + r.Next(g.W), g.Oy + r.Next(g.H));
    // the forward search of the retreat way: its path (start excluded) and cost, null when none
    static List<(int x, int y)> Forward(Grid g, (int x, int y) s, (int x, int y) t, out int cost)
    {
        var p = AITunnelSearch.Find(s, t, (int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), g.Cost);
        cost = p == null ? -1 : p.Sum(q => g.Cost(q.x, q.y));
        return p;
    }
    static AIHomeMap Build(Grid g, (int x, int y) src, int step = int.MaxValue)
    {
        var m = new AIHomeMap(g.Cost); m.Begin(src);
        while (!m.Step(step)) { }
        return m;
    }
    // a way from start: adjacent steps, open tiles, ends at home when reached, its cost = total
    static bool Valid(Grid g, (int x, int y) s, List<(int x, int y)> way, int total, bool reached, (int x, int y) src)
    {
        var prev = s; int sum = 0;
        foreach (var t in way)
        {
            if (Math.Abs(t.x - prev.x) + Math.Abs(t.y - prev.y) != 1) return false;
            int c = g.Cost(t.x, t.y); if (c < 0) return false;
            sum += c; prev = t;
        }
        return reached && prev.Equals(src) && sum == total;
    }

    public static void Run()
    {
        // ---------------------------------------------------------------- HM1 whole map = the forward search
        {
            var r = new Random(20261124);
            int maps = 0, asks = 0, costDiff = 0, reachDiff = 0, invalid = 0, reachable = 0, same30 = 0, sameAll = 0, maxStart = 0;
            for (int k = 0; k < 160; k++)
            {
                var g = Make(r, r.Next(4, 60), r.Next(4, 60), r.NextDouble() * 0.45, r.NextDouble() * 0.15);
                var src = Pick(r, g);
                var m = Build(g, src); maps++;
                foreach (var s in Enumerable.Range(0, 25).Select(_ => Pick(r, g)))
                {
                    asks++;
                    var way = new List<(int x, int y)>();
                    var a = m.Leg(s, int.MaxValue, way, out int total, out bool reached);
                    var fp = Forward(g, s, src, out int fc);
                    bool fOk = fp != null && (fp.Count > 0 || s.Equals(src));
                    bool mOk = a == AIHomeMap.Answer.Ready;
                    if (fOk != mOk || !mOk && a != AIHomeMap.Answer.Unreachable) { reachDiff++; continue; }
                    if (!mOk) continue;
                    reachable++;
                    if (s.Equals(src)) { if (total != 0 || way.Count != 0) costDiff++; continue; }
                    if (total != fc) costDiff++;
                    if (!Valid(g, s, way, total, reached, src)) invalid++;
                    var leg = new List<(int x, int y)>(); m.Leg(s, 30, leg, out _, out _);
                    if (leg.SequenceEqual(fp.Take(30))) same30++;
                    if (way.SequenceEqual(fp)) sameAll++;
                    maxStart = Math.Max(maxStart, way.Count);
                }
            }
            Program.Check(costDiff == 0 && reachDiff == 0 && invalid == 0 && reachable > 1000,
                $"HM1. home map = the forward walk search on {maps} random grids, {asks} starts ({reachable} with a way home, longest {maxStart} tiles): way cost equal, reachability equal, every way valid and at home (cost {costDiff}, reach {reachDiff}, invalid {invalid}); the very same tiles: first 30 {same30}/{reachable}, whole {sameAll}/{reachable} (the rest: another way of the same cost)");
        }
        // ---------------------------------------------------------------- HM2 in steps = whole
        {
            var r = new Random(7);
            int bad = 0, maps = 0;
            for (int k = 0; k < 40; k++)
            {
                var g = Make(r, r.Next(5, 50), r.Next(5, 50), 0.3, 0.1);
                var src = Pick(r, g);
                var whole = Build(g, src); var s1 = Build(g, src, 1); var s32 = Build(g, src, 32); maps++;
                foreach (var t in g.Tiles()) if (whole.DistAt(t.x, t.y) != s1.DistAt(t.x, t.y) || whole.DistAt(t.x, t.y) != s32.DistAt(t.x, t.y) || whole.NextDir(t.x, t.y) != s32.NextDir(t.x, t.y)) bad++;
            }
            Program.Check(bad == 0, $"HM2. built in steps of 1 / 32 = whole: the same distances and next directions at every tile of {maps} grids ({bad} differ)");
        }
        // ---------------------------------------------------------------- HM3 while building
        {
            var r = new Random(11);
            int readyEarly = 0, wrong = 0, notReady = 0, everReady = 0, unreachableEarly = 0;
            long popsAtReady = 0, popsForward = 0;
            for (int k = 0; k < 60; k++)
            {
                var g = Make(r, r.Next(10, 60), r.Next(10, 60), 0.3, 0.1);
                var src = Pick(r, g);
                var starts = Enumerable.Range(0, 6).Select(_ => Pick(r, g)).ToList();
                var m = new AIHomeMap(g.Cost); m.Begin(src);
                var seen = new HashSet<int>();
                bool done = false;
                while (!done)
                {
                    done = m.Step(7);
                    for (int i = 0; i < starts.Count; i++)
                    {
                        var a = m.Leg(starts[i], int.MaxValue, null, out int total, out _);
                        if (a == AIHomeMap.Answer.NotReady) { notReady++; continue; }
                        if (a == AIHomeMap.Answer.Unreachable && !done) unreachableEarly++;
                        if (a != AIHomeMap.Answer.Ready || !seen.Add(i)) continue;
                        everReady++;
                        if (!done) { readyEarly++; popsAtReady += m.Pops; }
                        var fp = Forward(g, starts[i], src, out int fc);
                        if (fp == null || total != fc) wrong++;
                        else if (!done) popsForward += fp.Count;
                    }
                }
            }
            Program.Check(wrong == 0 && readyEarly > 50 && unreachableEarly == 0 && notReady > 0,
                $"HM3. while building: {everReady} starts became ready, {readyEarly} before the map was complete, every answer exact ({wrong} wrong); NotReady {notReady} times before; never 'unreachable' early ({unreachableEarly})");
        }
        // ---------------------------------------------------------------- HM4 repairs = a fresh build
        {
            var r = new Random(20261123);
            int changes = 0, bad = 0, badReady = 0, readyDuring = 0, dearer = 0, cheaper = 0, srcChanges = 0;
            for (int k = 0; k < 60; k++)
            {
                var g = Make(r, r.Next(6, 45), r.Next(6, 45), r.NextDouble() * 0.4, 0.1);
                var src = Pick(r, g);
                var m = Build(g, src);
                for (int c = 0; c < 30; c++)
                {
                    // a few tiles change at once (a 0.5 s observation), sometimes the source
                    int n = 1 + r.Next(3);
                    for (int j = 0; j < n; j++)
                    {
                        var t = r.Next(12) == 0 ? src : Pick(r, g);
                        int old = g.Cost(t.x, t.y), v = r.Next(3) == 0 ? -1 : r.Next(4) == 0 ? 2 : 1;
                        g.C[t.x - g.Ox, t.y - g.Oy] = v;
                        if (m.TileChanged(t.x, t.y)) { changes++; if (t.Equals(src)) srcChanges++; if (v < 0 || old >= 0 && v > old) dearer++; else cheaper++; }
                    }
                    // during the repair: a Ready answer is exact
                    bool done = false;
                    while (!done)
                    {
                        done = m.Step(5);
                        var s = Pick(r, g);
                        if (m.Leg(s, int.MaxValue, null, out int total, out _) == AIHomeMap.Answer.Ready)
                        {
                            readyDuring++;
                            Forward(g, s, src, out int fc);
                            if (!s.Equals(src) && total != fc) badReady++;
                        }
                    }
                    var fresh = Build(g, src);
                    foreach (var t in g.Tiles()) if (fresh.DistAt(t.x, t.y) != m.DistAt(t.x, t.y)) { bad++; break; }
                    if (m.Tiles != fresh.Tiles) bad++;
                }
            }
            Program.Check(bad == 0 && badReady == 0 && dearer > 100 && cheaper > 100 && srcChanges > 5,
                $"HM4. repairs: {changes} cost changes ({dearer} closed or dearer, {cheaper} opened or cheaper, {srcChanges} at the source), after each the distances and tile count = a fresh build ({bad} differ); {readyDuring} answers given during repairs exact ({badReady} wrong)");
        }
        // ---------------------------------------------------------------- HM7 (모드성능 검수 2 H1·L5) a big repair in units: bounded work a frame
        {
            // the reviewer's scenes: 300×300 open land, the tile beside the source closed (its subtree ~half the map); a 21×21 base
            // whose 3-tile gap gets a wall in its middle (~the whole outside)
            string line = ""; bool ok = true;
            foreach (int scene in new[] { 0, 1 })
            {
                var g = new Grid { W = 300, H = 300, Ox = 0, Oy = 0, C = new int[300, 300] };
                for (int x = 0; x < 300; x++) for (int y = 0; y < 300; y++) g.C[x, y] = 1;
                (int x, int y) src = (150, 150), shut = (151, 150);
                if (scene == 1)
                {
                    for (int x = 140; x <= 160; x++) for (int y = 140; y <= 160; y++) if (Math.Max(Math.Abs(x - 150), Math.Abs(y - 150)) == 10) g.C[x, y] = -1;
                    for (int y = 149; y <= 151; y++) g.C[160, y] = 1;   // the gap
                    shut = (160, 150);
                }
                var m = Build(g, src);
                (int x, int y) far = (290, 150), near = (149, 150);
                int stepUnits = 64, frames = 0, maxUnits = 0; double maxMs = 0, changeMs = 0, totalMs = 0; long alloc = 0, emptied = 0; bool farWaited = false, nearExact = true;
                for (int round = 0; round < 2; round++)
                {
                    // round 0: the first repair (the subtree list grows once); round 1: the same repair again (open, then shut)
                    if (round == 1) { g.C[shut.x, shut.y] = 1; m.TileChanged(shut.x, shut.y); while (!m.Step(4096)) { } }
                    long a0 = GC.GetAllocatedBytesForCurrentThread();
                    long w0 = m.RepairWork + m.Pops, r0 = m.Reset;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    g.C[shut.x, shut.y] = -1;
                    bool told = m.TileChanged(shut.x, shut.y);
                    changeMs = Math.Max(changeMs, sw.Elapsed.TotalMilliseconds);
                    ok &= told && m.RepairWork + m.Pops == w0 && m.Reset - r0 <= 1 && m.Repairing;
                    // while it is repaired: a tile whose way ran through the shut tile is not ready; one nearer home stays exact
                    if (m.Leg(far, 31, null, out _, out _) == AIHomeMap.Answer.NotReady) farWaited = true;
                    var nr = m.Leg(near, 31, null, out int nt, out _);
                    Forward(g, near, src, out int nf);
                    if (nr != AIHomeMap.Answer.Ready || nt != nf) nearExact = false;
                    bool done = false;
                    while (!done)
                    {
                        long u0 = m.RepairWork + m.Pops;
                        var fs = System.Diagnostics.Stopwatch.StartNew();
                        done = m.Step(stepUnits);
                        double ms = fs.Elapsed.TotalMilliseconds; if (round == 0) { totalMs += ms; if (ms > maxMs) maxMs = ms; }
                        int units = (int)(m.RepairWork + m.Pops - u0); if (units > maxUnits) maxUnits = units;
                        if (round == 0) frames++;
                    }
                    if (round == 1) alloc = GC.GetAllocatedBytesForCurrentThread() - a0; else emptied = m.Reset - r0;
                }
                var fresh = Build(g, src);
                int bad = 0; foreach (var t in g.Tiles()) if (fresh.DistAt(t.x, t.y) != m.DistAt(t.x, t.y)) bad++;
                ok &= bad == 0 && m.Tiles == fresh.Tiles && maxUnits <= stepUnits && emptied > 10000 && farWaited && nearExact && alloc < 256 * 1024;
                line += $"{(scene == 0 ? "open land, beside the source" : "21×21 base, the gap's middle")}: TileChanged {changeMs:F3} ms (no repair work), emptied {emptied} tiles in {frames} steps of ≤ {maxUnits} units (all {totalMs:F1} ms, max {maxMs:F3} ms a step), allocated {alloc / 1024} KB on a repeat, after = a fresh build ({bad} tiles differ), far tile NotReady while repaired {farWaited}, near tile exact {nearExact}; ";
            }
            Program.Check(ok, $"HM7. a closed tile's repair runs in Step's units (64 a step here): {line}");
        }
        // ---------------------------------------------------------------- HM5 source moved / dropped / cap / edges
        {
            var g = new Grid { W = 12, H = 3, Ox = 0, Oy = 0, C = new int[12, 3] };
            for (int x = 0; x < 12; x++) for (int y = 0; y < 3; y++) g.C[x, y] = y == 1 ? 1 : -1;
            g.C[6, 1] = 2;   // a door tile on the corridor
            var m = Build(g, (0, 1));
            var way = new List<(int x, int y)>();
            bool corridor = m.Leg((11, 1), 4, way, out int total, out bool reached) == AIHomeMap.Answer.Ready && total == 12 && !reached && way.SequenceEqual(new[] { (10, 1), (9, 1), (8, 1), (7, 1) });
            // the source moved: until rebuilt a far start is not ready; the old answers are gone
            m.Begin((11, 1));
            bool moved = m.Leg((0, 1), 30, way, out _, out _) == AIHomeMap.Answer.NotReady;
            while (!m.Step(64)) { }
            bool rebuilt = m.Leg((0, 1), 30, way, out total, out reached) == AIHomeMap.Answer.Ready && total == 12 && reached && way.Count == 11;
            // a world change: Clear drops everything
            m.Clear();
            bool cleared = m.Leg((0, 1), 30, way, out _, out _) == AIHomeMap.Answer.NoSource && m.Tiles == 0 && m.Blocks == 0;
            // a closed tile: start on it (answered from its neighbours), a closed source (no way anywhere, as the forward search)
            g.C[5, 1] = -1;
            m = Build(g, (0, 1));
            bool startClosed = m.Leg((5, 1), 30, way, out total, out _) == AIHomeMap.Answer.Ready && total == 5 && m.Leg((7, 1), 30, way, out _, out _) == AIHomeMap.Answer.Unreachable;
            var closedSrc = Build(g, (5, 1));
            bool srcClosed = closedSrc.Leg((4, 1), 30, way, out _, out _) == AIHomeMap.Answer.Unreachable && AITunnelSearch.Find((4, 1), (5, 1), (int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), g.Cost) == null;
            bool atSource = m.Leg((0, 1), 30, way, out total, out reached) == AIHomeMap.Answer.Ready && total == 0 && reached && way.Count == 0;
            // the tile cap: a map of at most 5 tiles
            g.C[5, 1] = 1;
            var capped = new AIHomeMap(g.Cost, 5); capped.Begin((0, 1)); while (!capped.Step(64)) { }
            bool cap = capped.Capped && capped.Tiles == 5 && capped.Leg((7, 1), 30, way, out total, out _) == AIHomeMap.Answer.Capped;
            bool zero = false; try { new AIHomeMap((x, y) => 0).Begin((0, 0)); } catch (ArgumentOutOfRangeException) { zero = true; }
            // memory: 6 bytes a tile in 32x32 blocks
            var big = new Grid { W = 300, H = 300, Ox = -150, Oy = -150, C = new int[300, 300] };
            for (int x = 0; x < 300; x++) for (int y = 0; y < 300; y++) big.C[x, y] = 1;
            var bm = Build(big, (0, 0));
            bool mem = bm.Tiles == 90000 && bm.Blocks <= 121 && bm.Bytes < 1_000_000;
            Program.Check(corridor && moved && rebuilt && cleared && startClosed && srcClosed && atSource && cap && zero && mem,
                $"HM5. a corridor with a door: the first 4 tiles, cost 12, not yet home ({corridor}); source moved: not ready until rebuilt ({moved}/{rebuilt}); a world change clears ({cleared}); start on a closed tile answered from its neighbours, behind it unreachable ({startClosed}); a closed source: no way, as the forward search ({srcClosed}); start = source ({atSource}); the tile cap ({cap}); a 0 cost refused ({zero}); 300x300 open: {bm.Tiles} tiles in {bm.Blocks} blocks, {bm.Bytes / 1024} KB ({mem})");
        }
        // ---------------------------------------------------------------- HM6 changes while the map is still building
        {
            var r = new Random(606);
            int bad = 0, changes = 0;
            for (int k = 0; k < 60; k++)
            {
                var g = Make(r, r.Next(8, 50), r.Next(8, 50), 0.3, 0.1);
                var src = Pick(r, g);
                var m = new AIHomeMap(g.Cost); m.Begin(src);
                bool done = false;
                while (!done)
                {
                    done = m.Step(1 + r.Next(40));
                    if (r.Next(3) == 0)
                    {
                        var t = Pick(r, g);
                        g.C[t.x - g.Ox, t.y - g.Oy] = r.Next(3) == 0 ? -1 : 1 + r.Next(2);
                        if (m.TileChanged(t.x, t.y)) changes++;
                        done = false;
                    }
                }
                var fresh = Build(g, src);
                foreach (var t in g.Tiles()) if (fresh.DistAt(t.x, t.y) != m.DistAt(t.x, t.y)) { bad++; break; }
            }
            Program.Check(bad == 0 && changes > 100, $"HM6. {changes} cost changes while the map was still building (a walk-map observation in the middle of a build): the finished map = a fresh build ({bad} maps differ)");
        }
    }
}
