using System;
using System.Collections.Generic;
using System.Linq;

// mergesearch-20261113: AITunnelMerge (one continued expansion per graph) against separate FindWithDetourJob runs on
// seeded maps — routes, the detour choice, caps, closed edge counts, the tiles asked in first-ask order and the facts
// folded over them (an independent copy of PlanJob.Cost's visit rules). Tools/merge-search-tests does the same with the
// real AITunnel plans.
public static class TunnelMergeTests
{
    private struct Cell { public int Cost, Hits, Red, Example; public bool Edge, Unknown, ToolShort, RedOk; }

    public static void Run()
    {
        var random = new Random(20261113);
        int checks = 0, bad = 0, fallbacks = 0, existing = 0, capped = 0, second = 0, detours = 0;
        string firstBad = null;
        for (int sample = 0; sample < 300; sample++)
        {
            int w = random.Next(2, 16), h = random.Next(1, 12);
            var map = new Cell[w, h];
            for (int x = 0; x < w; x++)
                for (int y = 0; y < h; y++)
                {
                    var c = new Cell();
                    int p = random.Next(10);
                    if (p == 0) { c.Cost = -1; c.Unknown = true; }
                    else if (p == 1) { c.Cost = -1; c.ToolShort = true; c.RedOk = random.Next(3) > 0; c.Red = random.Next(0, 3) == 0 ? 0 : random.Next(1, 60); c.Example = random.Next(0, 4); }
                    else if (p == 2) c.Cost = -1;
                    else c.Cost = random.Next(0, 9);
                    c.Edge = random.Next(6) == 0;
                    c.Hits = random.Next(-1, 6);
                    map[x, y] = c;
                }
            var start = (random.Next(w), random.Next(h));
            int guard = sample % 4 == 0 ? random.Next(0, 40) : 120000;
            var lo = (0, 0); var hi = (w - 1, h - 1);
            Func<int, int, int> hitsOf = (x, y) => map[x, y].Hits;
            Func<int, int, bool> edge = (x, y) => map[x, y].Edge;
            // the merged side: one closed and one open expansion, made when first asked
            AITunnelMerge.Expansion closedE = null, openE = null;
            AITunnelMerge.CostFn cost = (int x, int y, out AITunnelMerge.AskFact f) =>
            {
                var c = map[x, y];
                f = new AITunnelMerge.AskFact { Unknown = c.Unknown, ToolShort = c.ToolShort, RedOk = c.RedOk, Red = c.Red, Example = c.Example, ExampleIsNone = c.Example == 0 };
                return c.Cost;
            };
            Func<bool, AITunnelMerge.Expansion> get = closed => closed
                ? closedE ?? (closedE = new AITunnelMerge.Expansion(start, lo, hi, cost, edge, guard))
                : openE ?? (openE = new AITunnelMerge.Expansion(start, lo, hi, cost, null, guard));
            int n = random.Next(1, 9);
            for (int i = 0; i < n; i++)
            {
                (int, int) target = random.Next(8) == 0 ? start : (random.Next(-1, w + 1), random.Next(-1, h + 1));
                bool allowEdge = random.Next(5) == 0, detourCheck = random.Next(2) == 0;
                bool pass1Closed = !allowEdge;
                // the separate search with PlanJob.Cost's visit rules
                var visited = new List<(int, int)>(); var seen = new HashSet<(int, int)>();
                int unknown = 0, tool = 0, red = 0, example = 0;
                Func<int, int, int> traced = (x, y) =>
                {
                    var c = map[x, y];
                    if (seen.Add((x, y)))
                    {
                        visited.Add((x, y));
                        if (c.Unknown) unknown++;
                        else if (c.ToolShort) { tool++; if (example == 0) example = c.Example; if (c.RedOk) red = red == 0 ? c.Red : Math.Min(red, c.Red); }
                    }
                    return c.Cost;
                };
                var job = new AITunnelSearch.FindWithDetourJob(start, target, lo, hi, traced, allowEdge ? (Func<int, int, bool>)((x, y) => false) : edge, hitsOf, detourCheck && !allowEdge, guard);
                while (!job.Step(random.Next(1, 50))) { }
                var q = new AITunnelMerge.Query(c => get(c && pass1Closed), target, hitsOf, detourCheck && !allowEdge, pass1Closed);
                while (!q.Step(random.Next(1, 50))) { }
                checks++;
                if (q.NeedsFallback)
                {
                    fallbacks++;
                    bool inside = target.Item1 >= 0 && target.Item2 >= 0 && target.Item1 < w && target.Item2 < h;
                    if (!(pass1Closed && inside && map[target.Item1, target.Item2].Edge && map[target.Item1, target.Item2].Cost >= 0)) { bad++; firstBad = firstBad ?? $"sample {sample} target {target}: fallback for a target that is no closed edge wall"; }
                    continue;
                }
                if (q.FromExisting) existing++;
                if (job.FirstCapped) capped++;
                if (job.Passes == 2) second++;
                if (job.Detour != null) detours++;
                var f = q.Facts;
                string diff =
                    !Same(job.Result, q.Result) ? "route" : !Same(job.Detour, q.Detour) ? "detour" :
                    job.UsedEdge != q.UsedEdge ? "usedEdge" : (allowEdge ? 0 : job.EdgeClosed) != q.EdgeClosed ? $"edgeClosed {job.EdgeClosed}/{q.EdgeClosed}" :
                    job.FirstCapped != q.FirstCapped ? "firstCapped" : job.AllCapped != q.AllCapped ? "allCapped" :
                    job.FirstEst != q.FirstEst || job.DetourEst != q.DetourEst ? "estimates" : job.Passes != q.Passes ? "passes" :
                    !visited.SequenceEqual(q.Visited()) ? "visited" :
                    unknown != f.Unknown || tool != f.ToolShort || red != f.Red || (tool > 0 && example != f.Example) ? $"facts {unknown}/{tool}/{red}/{example} vs {f.Unknown}/{f.ToolShort}/{f.Red}/{f.Example}" : null;
                if (diff != null) { bad++; firstBad = firstBad ?? $"sample {sample} target {target} allowEdge {allowEdge} detour {detourCheck} guard {guard}: {diff}"; }
            }
        }
        Program.Check(bad == 0, $"merge: {checks} targets on 300 maps match their separate searches (route, detour, caps, edge count, visited order, facts){(firstBad != null ? " — first: " + firstBad : "")}");
        Program.Check(fallbacks > 0 && existing > 0 && capped > 0 && second > 0 && detours > 0,
            $"merge: the samples cover a fallback ({fallbacks}), answers from an existing expansion ({existing}), caps ({capped}), second passes ({second}) and offered detours ({detours})");

        // A settled target is read back without a new pop; an unreachable one runs the expansion out once.
        var line = new AITunnelMerge.Expansion((0, 0), (0, 0), (9, 0), (int x, int y, out AITunnelMerge.AskFact f) => { f = default; return x == 6 ? -1 : 1; }, null);
        Func<bool, AITunnelMerge.Expansion> one = _ => line;
        var far = new AITunnelMerge.Query(one, (5, 0), null, false, false);
        while (!far.Step(1000)) { }
        int pops = line.Pops;
        var near = new AITunnelMerge.Query(one, (3, 0), null, false, false);
        while (!near.Step(1000)) { }
        Program.Check(near.FromExisting && line.Pops == pops && near.Result.Count == 3 && far.Result.Count == 5, "merge: a target settled by an earlier query is read back with no new pop");
        var none1 = new AITunnelMerge.Query(one, (8, 0), null, false, false); while (!none1.Step(1000)) { }
        int afterNone = line.Pops;
        var none2 = new AITunnelMerge.Query(one, (9, 0), null, false, false); while (!none2.Step(1000)) { }
        Program.Check(none1.Result == null && none2.Result == null && !none2.FirstCapped && none2.FromExisting && line.Pops == afterNone,
            "merge: the second unreachable target reuses the run-out expansion (FirstOfThree's failures search once)");
        // the expansion asks no tile past the pop the latest query needed (the separate search's reads)
        var asked = new List<(int, int)>();
        var lazy = new AITunnelMerge.Expansion((0, 0), (0, 0), (9, 0), (int x, int y, out AITunnelMerge.AskFact f) => { f = default; asked.Add((x, y)); return 1; }, null);
        var q3 = new AITunnelMerge.Query(_ => lazy, (3, 0), null, false, false); while (!q3.Step(1000)) { }
        Program.Check(asked.SequenceEqual(new[] { (1, 0), (2, 0), (0, 0), (3, 0) }) && !asked.Contains((4, 0)),
            "merge: the target's own neighbours are not asked until a later target needs them");
        // an exception mid-pop breaks the expansion; the owner makes a new one
        bool thrown = false; int calls = 0;
        var fragile = new AITunnelMerge.Expansion((0, 0), (0, 0), (9, 0), (int x, int y, out AITunnelMerge.AskFact f) => { f = default; if (++calls == 3) throw new InvalidOperationException("read"); return 1; }, null);
        try { var qq = new AITunnelMerge.Query(_ => fragile, (6, 0), null, false, false); while (!qq.Step(1000)) { } } catch (InvalidOperationException) { thrown = true; }
        Program.Check(thrown && fragile.Broken && fragile.Done, "merge: an exception inside an expansion marks it broken (not resumed half done)");
    }

    private static bool Same(List<(int x, int y)> a, List<(int x, int y)> b) => a == null ? b == null : b != null && a.SequenceEqual(b);
}
