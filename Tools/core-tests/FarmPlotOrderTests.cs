using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Unity.Mathematics;
using Random = System.Random;

// farmstale (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmstale-impl-1.md): AIFarm.NewPlotTiles' pick order moved to
// Core/AIFarmPlotOrder (O(C^2) for n = all instead of O(C^2 x F)); SelectionStale checks a hoe tile with the scan's rule
// (NewPlotOk) instead of the whole ordered list per tile. The order is checked against the old loop, copied here as it was
// at base-20261114c (14f30c7d); the mod's side is pinned by its source text.
public static class FarmPlotOrderTests
{
    // AIFarm.NewPlotTiles' pick loop at 14f30c7d (field = S.plots.Keys, then each pick appended)
    static List<int2> OldOrder(List<int2> candIn, ICollection<int2> plots, int2 b, float2 me, int n)
    {
        var res = new List<int2>();
        var cand = new List<int2>(candIn);
        var field = new List<int2>(plots);
        for (int k = 0; k < n && cand.Count > 0; k++)
        {
            int bi = -1; float bs = float.MaxValue;
            for (int i = 0; i < cand.Count; i++)
            {
                var t = cand[i];
                float score;
                if (field.Count > 0)
                {
                    float near = float.MaxValue;
                    foreach (var f in field) near = math.min(near, math.distance((float2)t, (float2)f));
                    score = near * 10f + math.distance((float2)t, (float2)b);
                }
                else score = math.distance(me, (float2)t);
                if (score < bs) { bs = score; bi = i; }
            }
            res.Add(cand[bi]); field.Add(cand[bi]); cand.RemoveAt(bi);
        }
        return res;
    }

    // a view box (31 x 18 tiles, the fallback view) around b, in NewPlotTiles' scan order, each tile kept with chance keep
    static List<int2> Cand(Random r, int2 b, double keep, int rx = 15, int ry = 9)
    {
        var l = new List<int2>();
        for (int x = -rx; x <= rx; x++) for (int y = -ry; y <= ry; y++) if (r.NextDouble() < keep) l.Add(b + new int2(x, y));
        return l;
    }
    static HashSet<int2> Plots(Random r, int2 b, int count)
    {
        var s = new HashSet<int2>();
        while (s.Count < count) s.Add(b + new int2(r.Next(-6, 7), r.Next(-4, 5)));
        return s;
    }
    static bool Same(List<int2> a, List<int2> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (!a[i].Equals(b[i])) return false;
        return true;
    }

    public static void Run()
    {
        // FP1: the same tiles in the same order as the old loop, n = all and small n, with and without plots
        var r = new Random(20261114);
        int cases = 0, same = 0;
        foreach (int plotCount in new[] { 0, 1, 3, 12, 40 })
            foreach (double keep in new[] { 0.05, 0.3, 0.8, 1.0 })
                foreach (int n in new[] { 1, 2, 8, 30, int.MaxValue })
                {
                    var b = new int2(r.Next(-100, 100), r.Next(-100, 100));
                    var me = new float2(b.x + (float)r.NextDouble() - 0.5f, b.y + (float)r.NextDouble() - 0.5f);
                    var cand = Cand(r, b, keep);
                    var plots = Plots(r, b, plotCount);
                    foreach (var p in plots) cand.Remove(p);   // the scan leaves plot tiles out
                    var copy = new List<int2>(cand);
                    cases++;
                    if (Same(OldOrder(cand, plots, b, me, n), AIFarmPlotOrder.Order(cand, plots, b, me, n)) && Same(copy, cand)) same++;
                }
        // ties: a symmetric field (equal scores everywhere) picks the first in scan order, as the strict '<' did
        {
            var b = new int2(0, 0); var plots = new HashSet<int2> { new int2(0, 0) };
            var cand = Cand(new Random(1), b, 1.0, 3, 3); cand.Remove(new int2(0, 0));
            cases++;
            if (Same(OldOrder(cand, plots, b, new float2(0f, 0f), int.MaxValue), AIFarmPlotOrder.Order(cand, plots, b, new float2(0f, 0f), int.MaxValue))) same++;
        }
        Program.Check(same == cases, $"FP1. new plot order = the old loop's, tile by tile ({same}/{cases} cases: plots 0-40, view 5-100% ground, n 1..all, ties)");

        // FP2: empty input, n = 0
        Program.Check(AIFarmPlotOrder.Order(new List<int2>(), new HashSet<int2>(), new int2(0, 0), new float2(0f, 0f), int.MaxValue).Count == 0
            && AIFarmPlotOrder.Order(new List<int2> { new int2(1, 1) }, new HashSet<int2>(), new int2(0, 0), new float2(0f, 0f), 0).Count == 0,
            "FP2. no candidate or n = 0: no tile");

        // FP3: time for one full view (31 x 18 all ground, 12 plots, n = all): the old loop against the new one
        {
            var rr = new Random(7); var b = new int2(-81, 36);
            var cand = Cand(rr, b, 1.0); var plots = Plots(rr, b, 12); foreach (var p in plots) cand.Remove(p);
            AIFarmPlotOrder.Order(cand, plots, b, (float2)b, 3); OldOrder(cand, plots, b, (float2)b, 3);   // jit
            // 2026-11-23 (시험흔들림): best of 3 for each (one switch-out of the test thread inside the new order's ~1 ms
            // was enough to break the 10x on a busy machine); the limits are the same
            double oldMs = double.MaxValue, newMs = double.MaxValue; List<int2> o = null, nw = null;
            for (int k = 0; k < 3; k++)
            {
                var sw = Stopwatch.StartNew(); o = OldOrder(cand, plots, b, (float2)b, int.MaxValue); oldMs = Math.Min(oldMs, sw.Elapsed.TotalMilliseconds);
                sw.Restart(); nw = AIFarmPlotOrder.Order(cand, plots, b, (float2)b, int.MaxValue); newMs = Math.Min(newMs, sw.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"  FP3 info: {cand.Count} candidates, 12 plots, n = all: old loop {oldMs:F1} ms, new {newMs:F2} ms (.NET, not the game's Mono)");
            Program.Check(Same(o, nw) && newMs * 10 < oldMs && newMs < 50, $"FP3. one full view ordered at least 10x faster than the old loop and under 50 ms (old {oldMs:F1} ms, new {newMs:F2} ms)");
        }

        // FP4: the mod's side by its source text: SelectionStale never orders the whole list, NewPlotTiles orders through Core
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : null;
            bool ok = src != null;
            if (ok)
            {
                int s0 = src.IndexOf("public static string SelectionStale(", StringComparison.Ordinal);
                int s1 = s0 < 0 ? -1 : src.IndexOf("public static string TileStale(", s0, StringComparison.Ordinal);
                string stale = s0 >= 0 && s1 > s0 ? src.Substring(s0, s1 - s0) : "";
                ok = stale.Contains("NewPlotOk(") && stale.Contains("InPlotScan(") && !stale.Contains("NewPlotTiles(")
                    && src.Contains("AIFarmPlotOrder.Order(cand, S.plots.Keys, b, me.xz, n)")
                    && !src.Contains("foreach (var f in field) near = math.min(near")
                    // farmhoe (review L1): the scan's box, the one-tile box and the rule all go through Core's tested functions
                    && src.Contains("int2 r = AIFarmPlotOrder.ScanRadius(AIVision.HalfExtents());")
                    && src.Contains("for (int x = -r.x; x <= r.x; x++)") && src.Contains("for (int y = -r.y; y <= r.y; y++)")
                    && src.Contains("private static bool InPlotScan(float3 me, int2 t) => AIFarmPlotOrder.InScan(AIBody.TileOf(me), AIFarmPlotOrder.ScanRadius(AIVision.HalfExtents()), t);")
                    && src.Contains("bool inView = AIVision.CanSee(me, t), isPlot = S.plots.ContainsKey(t), isBlocked = blocked.Contains(t);")
                    && src.Contains("bool ground = top.tileType == TileType.ground, hoeable = ground && Hoeable(server, player, top.tileset);")
                    && src.Contains("return AIFarmPlotOrder.NewPlot(inView, isPlot, isBlocked, ground, hoeable, HasStand(tr, t));");
            }
            Program.Check(ok, "FP4. AIFarm.cs: SelectionStale checks a hoe tile by NewPlotOk/InPlotScan (no NewPlotTiles), NewPlotTiles orders by AIFarmPlotOrder, the old loop is gone; the scan box, InPlotScan and NewPlotOk go through Core's ScanRadius/InScan/NewPlot");
        }

        // FP5 (farmhoe, review L1): the scan radius at its bounds — ceil of the half extent
        Program.Check(AIFarmPlotOrder.ScanRadius(new float2(15f, 8.5f)).Equals(new int2(15, 9))
            && AIFarmPlotOrder.ScanRadius(new float2(15.0001f, 9f)).Equals(new int2(16, 9))
            && AIFarmPlotOrder.ScanRadius(new float2(0f, 0.2f)).Equals(new int2(0, 1)),
            "FP5. ScanRadius = ceil(half): 15 -> 15, 15.0001 -> 16, 8.5 -> 9, 0 -> 0, 0.2 -> 1");

        // FP6: InScan at its bounds, the scan loop's tiles = the InScan tiles, and every tile in view (AIVision.CanSee's
        // rule |t - me| <= half, copied here) around the AI's tile (AIBody.TileOf: round) is inside the box
        {
            var b0 = new int2(-81, 36); var r0 = new int2(15, 9);
            bool bounds = AIFarmPlotOrder.InScan(b0, r0, b0 + new int2(15, 9)) && AIFarmPlotOrder.InScan(b0, r0, b0 - new int2(15, 9))
                && !AIFarmPlotOrder.InScan(b0, r0, b0 + new int2(16, 0)) && !AIFarmPlotOrder.InScan(b0, r0, b0 - new int2(0, 10))
                && !AIFarmPlotOrder.InScan(b0, r0, b0 + new int2(-16, 9)) && AIFarmPlotOrder.InScan(b0, r0, b0);
            var rq = new Random(36); int boxCases = 0, loopSame = 0, covered = 0;
            foreach (var half in new[] { new float2(15f, 8.5f), new float2(15f, 9f), new float2(14.3f, 8.01f), new float2(20.75f, 11.5f), new float2(1f, 1f) })
                for (int k = 0; k < 40; k++)
                {
                    var me = new float2(-81f + (float)rq.NextDouble() * 3f - 1.5f, 36f + (float)rq.NextDouble() * 3f - 1.5f);
                    if (k == 0) me = new float2(-81f, 36f);
                    if (k == 1) me = new float2(-80.5f, 36.5f);   // round half to even edge
                    var b = new int2((int)math.round(me.x), (int)math.round(me.y));
                    var rad = AIFarmPlotOrder.ScanRadius(half);
                    var loop = new HashSet<int2>();
                    for (int x = -rad.x; x <= rad.x; x++) for (int y = -rad.y; y <= rad.y; y++) loop.Add(b + new int2(x, y));
                    bool inLoop = true, cover = true;
                    for (int x = -rad.x - 3; x <= rad.x + 3; x++)
                        for (int y = -rad.y - 3; y <= rad.y + 3; y++)
                        {
                            var t = b + new int2(x, y);
                            if (AIFarmPlotOrder.InScan(b, rad, t) != loop.Contains(t)) inLoop = false;
                            var d = math.abs((float2)t - me);
                            if (d.x <= half.x && d.y <= half.y && !AIFarmPlotOrder.InScan(b, rad, t)) cover = false;
                        }
                    boxCases++; if (inLoop) loopSame++; if (cover) covered++;
                }
            Program.Check(bounds && loopSame == boxCases && covered == boxCases,
                $"FP6. InScan: b +- r inside, one past outside; the scan loop's tiles = InScan's ({loopSame}/{boxCases}); every tile in view inside the box ({covered}/{boxCases})");
        }

        // FP7: NewPlot is true only with every condition met (all 64 combinations)
        {
            int trues = 0; bool allOk = false;
            for (int m = 0; m < 64; m++)
            {
                bool v = AIFarmPlotOrder.NewPlot((m & 1) != 0, (m & 2) != 0, (m & 4) != 0, (m & 8) != 0, (m & 16) != 0, (m & 32) != 0);
                if (v) { trues++; allOk = m == (1 | 8 | 16 | 32); }
            }
            Program.Check(trues == 1 && allOk, "FP7. NewPlot: in view, not a plot, not blocked, ground, hoeable, a stand — only that one of 64 combinations");
        }
    }
}
