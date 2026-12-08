using System;
using System.Collections.Generic;
using System.Linq;

public static class TunnelSearchJobTests
{
    private static bool PathEqual(List<(int x, int y)> a, List<(int x, int y)> b) =>
        a == null ? b == null : b != null && a.SequenceEqual(b);

    public static void Run()
    {
        foreach (int budget in new[] { 1, 7, 1000000 })
        {
            CheckFind("weighted ties", (0, 0), (6, 5), (0, 0), (6, 5), (x, y) => (x + y) % 3 + 1, 120000, budget);
            CheckFind("zero costs", (0, 0), (5, 4), (0, 0), (5, 4), (x, y) => (x + y) % 2, 120000, budget);
            CheckFind("no way", (0, 0), (3, 3), (0, 0), (3, 3), (x, y) => x == 2 ? -1 : 1, 120000, budget);
            CheckFind("empty path", (2, 2), (2, 2), (0, 0), (3, 3), (x, y) => 1, 1, budget);
            CheckFind("int boundary", (int.MaxValue - 2, int.MinValue), (int.MaxValue, int.MinValue),
                (int.MaxValue - 2, int.MinValue), (int.MaxValue, int.MinValue + 1), (x, y) => 1, 120000, budget);
            foreach (int cap in new[] { 0, 1, 5, 8, 9, 10, 20 })
                CheckFind("cap " + cap, (0, 0), (8, 0), (0, 0), (8, 0), (x, y) => 1, cap, budget);

            CheckAvoidEdge("target edge exception", (0, 0), (4, 0), (0, 0), (4, 0), (x, y) => 1,
                (x, y) => x == 4, 120000, budget);
            CheckAvoidEdge("edge fallback", (0, 0), (4, 0), (0, 0), (4, 0), (x, y) => 1,
                (x, y) => x == 2, 120000, budget);
            CheckAvoidEdge("detour around edge", (0, 0), (2, 0), (0, 0), (2, 8), (x, y) => 1,
                (x, y) => x == 1 && y < 8, 120000, budget);
            CheckAvoidEdge("both no way", (0, 0), (4, 0), (0, 0), (4, 0), (x, y) => x == 3 ? -1 : 1,
                (x, y) => x == 1, 120000, budget);
            foreach (int cap in new[] { 0, 1, 2, 4, 5 })
                CheckAvoidEdge("cap " + cap, (0, 0), (4, 0), (0, 0), (4, 1), (x, y) => 1,
                    (x, y) => x == 1 && y == 0, cap, budget);
        }

        // Seeded irregular maps exercise heap ties, stale queue entries and both pass outcomes.
        var random = new Random(97136);
        for (int sample = 0; sample < 20; sample++)
        {
            var costs = new int[9, 7]; var edge = new bool[9, 7];
            for (int x = 0; x < 9; x++) for (int y = 0; y < 7; y++)
            { costs[x, y] = random.Next(0, 5) == 0 ? -1 : random.Next(0, 9); edge[x, y] = random.Next(0, 5) == 0; }
            costs[8, 6] = 1;
            foreach (int budget in new[] { 1, 7, 1000000 })
                CheckAvoidEdge("seeded " + sample, (0, 0), (8, 6), (0, 0), (8, 6), (x, y) => costs[x, y],
                    (x, y) => edge[x, y], sample % 3 == 0 ? 25 : 120000, budget);
        }
        var longRoute = new AITunnelSearch.FindJob((0, 0), (200, 0), (0, 0), (200, 0), (x, y) => 1);
        longRoute.Step(201);
        Program.Check(!longRoute.IsCompleted && longRoute.Result == null, "job: finding target still yields before long path reconstruction");
        longRoute.Step(10);
        Program.Check(!longRoute.IsCompleted && longRoute.LastStepWork == 10, "job: reconstruction obeys its own work budget");
        while (!longRoute.Step(7)) { }
        double elapsed = longRoute.ElapsedMilliseconds;
        Program.Check(longRoute.Step(7) && longRoute.LastStepWork == 0 && longRoute.ElapsedMilliseconds == elapsed,
            "job: completed steps are idempotent and do not inflate active timing");
    }

    private static void CheckFind(string name, (int x, int y) start, (int x, int y) target, (int x, int y) lo,
        (int x, int y) hi, Func<int, int, int> cost, int cap, int budget)
    {
        var expectedTrace = new List<(int, int)>(); var trace = new List<(int, int)>();
        var expected = TunnelSearchOriginal.Find(start, target, lo, hi, (x, y) => { expectedTrace.Add((x, y)); return cost(x, y); }, out bool capped, cap);
        var job = new AITunnelSearch.FindJob(start, target, lo, hi, (x, y) => { trace.Add((x, y)); return cost(x, y); }, cap);
        bool bound = !job.Step(0) && !job.Step(-3) && job.LastStepWork == 0 && trace.Count == 0;
        int steps = 0;
        while (!job.IsCompleted && steps++ < 1000000)
        {
            int before = trace.Count;
            job.Step(budget);
            bound &= job.LastStepWork > 0 && job.LastStepWork <= budget && trace.Count - before <= 4L * budget;
        }
        Program.Check(bound && job.IsCompleted && job.Capped == capped && PathEqual(job.Result, expected) && trace.SequenceEqual(expectedTrace),
            $"find job: {name}, budget {budget}: original path/cap/callback order and bounded work");
    }

    private static void CheckAvoidEdge(string name, (int x, int y) start, (int x, int y) target, (int x, int y) lo,
        (int x, int y) hi, Func<int, int, int> cost, Func<int, int, bool> edge, int cap, int budget)
    {
        var expectedTrace = new List<string>(); var trace = new List<string>();
        Func<int, int, int> Cost(List<string> t) => (x, y) => { t.Add($"c{x},{y}"); return cost(x, y); };
        Func<int, int, bool> Edge(List<string> t) => (x, y) => { t.Add($"e{x},{y}"); return edge(x, y); };
        var expected = TunnelSearchOriginal.FindAvoidingEdge(start, target, lo, hi, Cost(expectedTrace), Edge(expectedTrace),
            out bool usedEdge, out int closed, out bool firstCap, out bool allCap,
            out int passes, out _, out _, cap);
        var job = new AITunnelSearch.FindAvoidingEdgeJob(start, target, lo, hi, Cost(trace), Edge(trace), cap);
        bool bound = !job.Step(0) && !job.Step(-3) && job.LastStepWork == 0 && trace.Count == 0;
        int steps = 0;
        while (!job.IsCompleted && steps++ < 1000000)
        {
            int before = trace.Count;
            job.Step(budget);
            bound &= job.LastStepWork > 0 && job.LastStepWork <= budget && trace.Count - before <= 8L * budget;
        }
        bool same = PathEqual(job.Result, expected) && job.UsedEdge == usedEdge && job.EdgeClosed == closed &&
            job.FirstCapped == firstCap && job.AllCapped == allCap && job.Passes == passes;
        double ms1 = job.Ms1, ms2 = job.Ms2;
        bound &= job.Step(budget) && job.LastStepWork == 0 && job.Ms1 == ms1 && job.Ms2 == ms2 && ms1 >= 0 && ms2 >= 0 && (passes != 1 || ms2 == 0);
        Program.Check(bound && job.IsCompleted && same && trace.SequenceEqual(expectedTrace),
            $"avoid-edge job: {name}, budget {budget}: original results/all flags/callback order and bounded work");
    }
}

// Frozen pre-job implementation below is an independent oracle, intentionally not a call to the new wrappers.
// AITunnelSearch (Core) — the route search of the dig plan (AITunnel.Plan) without Unity: a cheapest-cost search on tiles
// (4 directions, the same order and heap as before), and the two passes of 제작대-놓기 실게임반영 검수 E1: first with the
// walls that open the base edge closed, then — only when there is no way — with them open (the plan then says so with the
// edge sentences). Not a rule against the edge: a way by a door or around comes first, the edge way stays possible.
// Tools/core-tests PlaceGoalTests checks the door-or-edge choice on small maps.



internal static class TunnelSearchOriginal
{
    public const int DoorStepCost = 2;   // 실게임 D1: an own / my door tile on a dig route (the open / close time)

    // E4 + D1: a remembered door tile (own edge door or my door). seen: in view now; blockedNow: an object blocks it in
    // view; doorThere: a door is seen on it. A door seen there (or the tile out of view: the memory) is a way through at
    // DoorStepCost; in view with another object on it and no door: blocked; in view and empty: an open tile (1).
    public static int DoorTileCost(bool seen, bool blockedNow, bool doorThere)
    {
        if (!seen || doorThere) return DoorStepCost;
        return blockedNow ? -1 : 1;
    }

    // Cheapest route from start to target within [lo, hi]; cost(x, y) < 0 = blocked. The path excludes the start and ends
    // at the target; null when none. capped (재검수 G3): the search stopped at its step cap (guardMax), not "no way".
    public static List<(int x, int y)> Find((int x, int y) start, (int x, int y) target, (int x, int y) lo, (int x, int y) hi, Func<int, int, int> cost, int guardMax = 120000) =>
        Find(start, target, lo, hi, cost, out _, guardMax);
    public static List<(int x, int y)> Find((int x, int y) start, (int x, int y) target, (int x, int y) lo, (int x, int y) hi, Func<int, int, int> cost, out bool capped, int guardMax = 120000)
    {
        var g = new Dictionary<(int, int), int>();
        var came = new Dictionary<(int, int), (int, int)>();
        var heap = new Heap();
        g[start] = 0;
        heap.Push(0, start);
        int[] dx = { 1, -1, 0, 0 }, dy = { 0, 0, 1, -1 };
        int guard = 0;
        bool found = false;
        capped = false;
        while (heap.Count > 0)
        {
            if (guard++ >= guardMax) { capped = true; break; }
            var (f, c) = heap.Pop();
            if (g.TryGetValue(c, out int cc) && f > cc) continue;
            if (c == target) { found = true; break; }
            for (int d = 0; d < 4; d++)
            {
                long nx = (long)c.Item1 + dx[d], ny = (long)c.Item2 + dy[d];
                if (nx < int.MinValue || nx > int.MaxValue || ny < int.MinValue || ny > int.MaxValue) continue;
                var n = ((int)nx, (int)ny);
                if (n.Item1 < lo.x || n.Item2 < lo.y || n.Item1 > hi.x || n.Item2 > hi.y) continue;
                int k = cost(n.Item1, n.Item2);
                if (k < 0) continue;
                int ng = f + k;
                if (g.TryGetValue(n, out int og) && og <= ng) continue;
                g[n] = ng;
                came[n] = c;
                heap.Push(ng, n);
            }
        }
        if (!found) return null;
        var path = new List<(int x, int y)>();
        var p = target;
        while (p != start) { path.Add(p); p = came[p]; }
        path.Reverse();
        return path;
    }

    // Two-pass route search: first with base-edge walls closed, then falling back with them open if no route exists.
    public static List<(int x, int y)> FindAvoidingEdge((int x, int y) start, (int x, int y) target, (int x, int y) lo, (int x, int y) hi, Func<int, int, int> cost, Func<int, int, bool> opensEdge, out bool usedEdge, out int edgeClosed, int guardMax = 120000) =>
        FindAvoidingEdge(start, target, lo, hi, cost, opensEdge, out usedEdge, out edgeClosed, out _, out _, out _, out _, out _, guardMax);

    public static List<(int x, int y)> FindAvoidingEdge((int x, int y) start, (int x, int y) target, (int x, int y) lo, (int x, int y) hi, Func<int, int, int> cost, Func<int, int, bool> opensEdge, out bool usedEdge, out int edgeClosed, out bool firstCapped, out bool allCapped, out int passes, out double ms1, out double ms2, int guardMax = 120000)
    {
        usedEdge = false; passes = 1; ms2 = 0; allCapped = false;
        var closed = new HashSet<(int, int)>();
        var edgeMemo = new Dictionary<(int, int), bool>();
        bool Opens(int x, int y) { if (!edgeMemo.TryGetValue((x, y), out bool b)) edgeMemo[(x, y)] = b = opensEdge(x, y); return b; }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var first = Find(start, target, lo, hi, (x, y) =>
        {
            int k = cost(x, y);
            if (k >= 0 && (x, y) != target && Opens(x, y)) { closed.Add((x, y)); return -1; }
            return k;
        }, out firstCapped, guardMax);
        ms1 = sw.Elapsed.TotalMilliseconds;
        edgeClosed = closed.Count;
        if (closed.Count == 0) { allCapped = first == null && firstCapped; return first; }
        if (first != null) return first;
        sw.Restart();
        var second = Find(start, target, lo, hi, cost, out bool secondCapped, guardMax);
        ms2 = sw.Elapsed.TotalMilliseconds; passes = 2;
        usedEdge = second != null; allCapped = second == null && firstCapped && secondCapped;
        return second;
    }
    private sealed class Heap
    {
        private readonly List<(int f, (int x, int y) p)> _a = new List<(int, (int, int))>();
        public int Count => _a.Count;
        public void Push(int f, (int x, int y) p)
        {
            _a.Add((f, p));
            int i = _a.Count - 1;
            while (i > 0) { int up = (i - 1) / 2; if (_a[up].f <= _a[i].f) break; (_a[up], _a[i]) = (_a[i], _a[up]); i = up; }
        }
        public (int f, (int x, int y) p) Pop()
        {
            var top = _a[0];
            var last = _a[_a.Count - 1];
            _a.RemoveAt(_a.Count - 1);
            if (_a.Count > 0)
            {
                _a[0] = last;
                int i = 0;
                while (true)
                {
                    int l = 2 * i + 1, r = l + 1, m = i;
                    if (l < _a.Count && _a[l].f < _a[m].f) m = l;
                    if (r < _a.Count && _a[r].f < _a[m].f) m = r;
                    if (m == i) break;
                    (_a[m], _a[i]) = (_a[i], _a[m]); i = m;
                }
            }
            return top;
        }
    }
}

