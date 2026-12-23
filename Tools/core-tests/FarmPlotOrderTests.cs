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
                ok = stale.Contains("NewPlotOk(") && !stale.Contains("InPlotScan(") && !stale.Contains("NewPlotTiles(")
                    && src.Contains("AIFarmPlotOrder.Order(cand, FieldTiles(me), b, me.xz, n)")
                    && !src.Contains("foreach (var f in field) near = math.min(near")
                    // the scan is the tiles in view (AIVision.ViewRect = the tiles CanSee sees, ViewRectTests), the rule goes through Core's tested NewPlot
                    && src.Contains("var view = AIVision.ViewRect(me);")
                    && src.Replace("\r\n", "\n").Contains("for (int x = view.X0; x <= view.X1; x++)\n            for (int y = view.Y0; y <= view.Y1; y++)\n            {\n                var t = new int2(x, y);\n                if (zoneOnly != null")
                    && !src.Contains("InPlotScan") && !src.Contains("ScanRadius")
                    && src.Contains("bool inView = AIVision.CanSee(me, t), isPlot = IsPlot(t), isBlocked = blocked.Contains(t);")
                    && src.Contains("bool ground = top.tileType == TileType.ground, hoeable = ground && Hoeable(server, player, top.tileset);")
                    && src.Contains("return AIFarmPlotOrder.NewPlot(inView, isPlot, isBlocked, ground, hoeable, HasStand(tr, t));");
            }
            Program.Check(ok, "FP4. AIFarm.cs: SelectionStale checks a hoe tile by NewPlotOk alone (no NewPlotTiles), NewPlotTiles orders by AIFarmPlotOrder, the old loop is gone; the scan is the tiles in view (AIVision.ViewRect), NewPlotOk goes through Core's NewPlot");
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

        // FP8: water memory spatial dedupe + cap with base protection and uncontaminated representative timestamps
        {
            var anchor = new int2(0, 0);
            var w = new Dictionary<int2, long> { [new int2(10, 10)] = 100 };
            bool nearOk = AIFarmPlotOrder.HasNearbyWater(w, new int2(11, 12))
                && !AIFarmPlotOrder.HasNearbyWater(w, new int2(13, 10))
                && !AIFarmPlotOrder.HasNearbyWater(w, new int2(10, 10));

            // 100 spaced water tiles: 24 nearest to base (old timestamps) + 76 far (newer timestamps)
            var cap = new Dictionary<int2, long>();
            for (int i = 0; i < 24; i++) cap[new int2(i * 4, 0)] = 10 + i;
            for (int i = 0; i < 76; i++) cap[new int2(300 + i * 4, 300)] = 1000 + i;
            var trimmed = AIFarmPlotOrder.TrimWaterMemory(cap, anchor);
            bool baseKept = true;
            for (int i = 0; i < 24; i++) if (!cap.ContainsKey(new int2(i * 4, 0))) baseKept = false;
            bool newestKept = cap.ContainsKey(new int2(300 + 75 * 4, 300)) && !cap.ContainsKey(new int2(300, 300));
            bool evictedDisjoint = trimmed.Count == 36 && trimmed.TrueForAll(t => !cap.ContainsKey(t));

            // Legacy bloated pond: 40x40 contiguous shore block (1600 tiles) compacted; representative keeps its own seen timestamp
            var legacy = new Dictionary<int2, long>();
            for (int x = 0; x < 40; x++)
                for (int y = 0; y < 40; y++)
                    legacy[new int2(x, y)] = 500 + x + y;
            legacy[new int2(0, 0)] = 123;
            legacy[new int2(1, 0)] = 9999;
            var removed = AIFarmPlotOrder.DedupeAndTrimWater(legacy, anchor);
            bool spaced = true;
            var keys = new List<int2>(legacy.Keys);
            for (int i = 0; i < keys.Count && spaced; i++)
                for (int j = i + 1; j < keys.Count; j++)
                    if (math.max(math.abs(keys[i].x - keys[j].x), math.abs(keys[i].y - keys[j].y)) < AIFarmPlotOrder.WaterClusterDist) { spaced = false; break; }
            bool repSeenPreserved = legacy.TryGetValue(new int2(0, 0), out long repSeen) && repSeen == 123;

            Program.Check(nearOk && evictedDisjoint && cap.Count == AIFarmPlotOrder.MaxKnownWater && baseKept && newestKept
                && removed.Count == 1600 - legacy.Count && legacy.Count <= AIFarmPlotOrder.MaxKnownWater && repSeenPreserved && spaced,
                $"FP8. Water memory dedupe + cap protects base-nearest {AIFarmPlotOrder.BaseProtectedWater}, returns exact evicted list, preserves representative seen timestamp, and compacts legacy 1600->{legacy.Count}");
        }

        // FP9: immature default shared-field harvest rejected at acceptance (> 60s or no ripening crop when all plots are visible)
        {
            string late = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 8, inView: 8, ripe: 0, nextRipeSeconds: 125f, growing: 8, dry: 0);
            string lateFarm = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", "farm", plots: 4, inView: 4, ripe: 0, nextRipeSeconds: 60.5f, growing: 4, dry: 0);
            string dryUnknown = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 6, inView: 6, ripe: 0, nextRipeSeconds: -1f, growing: 6, dry: 6);
            string emptyField = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 6, inView: 6, ripe: 0, nextRipeSeconds: -1f, growing: 0, dry: 0);
            bool allowSoon = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 8, inView: 8, ripe: 0, nextRipeSeconds: 60f, growing: 8, dry: 0) == null;
            bool allowRipe = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 8, inView: 8, ripe: 1, nextRipeSeconds: 200f, growing: 7, dry: 0) == null;
            bool allowPartialView = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 8, inView: 7, ripe: 0, nextRipeSeconds: 200f, growing: 7, dry: 0) == null;
            bool allowNoPlots = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", null, plots: 0, inView: 0, ripe: 0, nextRipeSeconds: -1f, growing: 0, dry: 0) == null;
            bool allowExplicitWhere = AIFarmPlotOrder.HarvestAcceptRefusal("harvest", "rect:0,0,3,3", plots: 8, inView: 8, ripe: 0, nextRipeSeconds: 200f, growing: 8, dry: 0) == null;
            bool allowOtherMode = AIFarmPlotOrder.HarvestAcceptRefusal("water", null, plots: 8, inView: 8, ripe: 0, nextRipeSeconds: 200f, growing: 8, dry: 8) == null;
            string plannerSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
            string farmSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs"));
            bool wired = plannerSrc.Contains("AIFarm.CanHarvestNow(") && farmSrc.Contains("AIFarmPlotOrder.HarvestAcceptRefusal(");
            Program.Check(late != null && late.Contains("125초") && late.Contains("60초 초과 대기 없음")
                && lateFarm != null && lateFarm.Contains("61초")
                && dryUnknown != null && dryUnknown.Contains("다 자란 작물 0칸") && dryUnknown.Contains("물 안 준 칸 6칸")
                && emptyField != null && emptyField.Contains("다 자란 작물 0칸") && emptyField.Contains("자라는 작물 없음")
                && allowSoon && allowRipe && allowPartialView && allowNoPlots && allowExplicitWhere && allowOtherMode && wired,
                "FP9. HarvestAcceptRefusal blocks all-visible immature/unripening default shared-field harvest and allows <=60s, ripe, partial view, explicit rect/tile, and other modes");
        }
    }
}
