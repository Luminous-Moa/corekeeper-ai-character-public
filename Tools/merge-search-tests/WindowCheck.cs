// merge-search-tests `window` / `windowbench` (모드성능 S4, 설계 2026-11-23 2-A 시험): the REAL AITunnel batch plans with the
// decision window (PlanBatch.WindowRadius 40) against the same code with the window off (PlanBatch.WindowOff = the old unbounded
// searches), on random known caves bigger than the window.
//   W1 near targets (Chebyshev ≤ NearTiles = 28 from the start): single searches (the merged ones, as a build runs them) and the
//      shared trees' queries, old against new, ask by ask. Must hold (fails otherwise):
//        - the new graph is the old one cut to the window: a near target the old code did not find is not found; a route found is
//          never cheaper than the old one;
//        - an old route (and its edge way plan.alt) inside the window: found again at the same cost;
//        - exact: an old route of cost < R found in pass 1 (no edge pass): the old search popped the target before it could reach
//          the window's edge, so the new one makes the same pushes and pops — the whole plan line the same (route, walls, hits, facts,
//          reason, tool-short reduction, visited list) for single searches, the route for shared-tree queries (their facts count the
//          whole tree: the window's, not the known map's).
//      Counted, not failed: other differences (a cheaper old route through outside the window, equal-cost ties, facts).
//      A near target's leg to the known ground's end (farleg D5: unseen ground on its side) is counted, not compared (FarLegCheck F3).
//   W2 far targets (outside the window): a first leg (partial). A front gate's leg (farleg) is checked as a joined route in the window
//      ending at its gate (its own rules: FarLegCheck F2); an old edge gate's leg (no front gate) — its gate is on the window's edge, the leg a joined route from the
//      start to it inside the window, its cost = the search's own distance; the gate's g + h is the least of every edge tile the
//      same pass reaches (checked by planning each edge tile on its own); a pass-2 leg only when pass 1 reaches no edge tile
//      (pol.edge-door-first). Null only when the start's area lies inside the window (then the old code had no way either).
//      Counted: old found / not found against new leg / null, and the estimate (leg + straight rest) against the old cost.
//   W3 the bound: every new batch reads ≤ (2R+1)² tiles (CapturedTileCount), also on a 2000×2000 known world (4 million tiles).
//   windowbench: one decision's searches (14 asks: shared trees + queries + walk-only singles) on known worlds 100..2000 wide —
//      tiles and .NET ms, window against unbounded, and the frames it takes in steps of 32 units under the S1 budget
//      (120 Hz 1.25 ms, 60 Hz 2.5 ms) on this runtime.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Mathematics;
using Random = System.Random;

public static class WindowCheck
{
    const int R = AIWindowLeg.Radius, NearTiles = 28;
    static readonly PropertyInfo PathCostProp = typeof(AITunnel.PlanJob).GetProperty("PathCost", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
    static readonly FieldInfo PlanField = typeof(AITunnel.PlanJob).GetField("plan", BindingFlags.NonPublic | BindingFlags.Instance);
    static int fails;
    static void Fail(string s) { fails++; if (fails <= 12) Console.WriteLine("[FAIL] " + s); }
    static void WindowOff(bool off) => Program.WindowOffField.SetValue(null, off);
    static long Cost(AITunnel.PlanJob j) => (long)PathCostProp.GetValue(j);
    static long Cheb(int2 a, int2 b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));
    static bool InWin(int2 s, int2 t) => Cheb(s, t) <= R;
    static bool PathIn(int2 s, TunnelPlan p) => p == null || p.path.All(t => InWin(s, t));
    static string RouteOf(TunnelPlan p)
    {
        if (p == null) return "null";
        var sb = new StringBuilder();
        sb.Append(string.Join(" ", p.path.Select(t => $"{t.x},{t.y}"))).Append(" | ").Append(string.Join(" ", p.walls.Select(w => $"{w.p.x},{w.p.y}:{w.hits}")));
        sb.Append($" | hits {p.totalHits} edge {p.edgeRoute} passes {p.passes}");
        return sb.ToString();
    }

    // ---- the caves: a known world wider than the window, the start inside it, asks near / mid / far
    static readonly Dictionary<int, (bool, int, int, ObjectID)> WallData = new Dictionary<int, (bool, int, int, ObjectID)>
    {
        [1] = (true, 10, 0, ObjectID.DirtWall), [2] = (true, 30, 10, ObjectID.StoneWall), [3] = (true, 50, 25, ObjectID.TinWall),
        [4] = (true, 80, 40, ObjectID.IronWall), [5] = (false, 0, 0, ObjectID.None), [6] = (true, 20, 0, ObjectID.BombWall),
        [7] = (true, 90, 60, ObjectID.None), [8] = (true, 40, 0, ObjectID.ScarletWall),
    };
    static void Reset()
    {
        Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>(); Sim.Gen = null;
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)>(WallData);
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 20, 0, ObjectID.BigRoot), [2] = (true, 60, 55, ObjectID.BigRoot), [3] = (false, 0, 0, ObjectID.None) };
        Sim.Explosive = new HashSet<ObjectID> { ObjectID.BombWall };
        Sim.ThrowAt = null; Sim.ThrowAlways = false;
        Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
    }
    static void Cave(Random r, int id, out int2 start, out List<Program.Ask> asks)
    {
        Reset();
        int w = r.Next(130, 260), h = r.Next(130, 260), ox = r.Next(-300, 300), oy = r.Next(-300, 300);
        double pWall = 0.04 + r.NextDouble() * 0.36, pWater = r.NextDouble() * 0.06, pTough = r.NextDouble() * 0.5;
        Sim.ViewRadius = (float)(2 + r.NextDouble() * 14);
        bool ring = id % 5 == 4;
        Sim.EdgeActive = ring || r.NextDouble() < 0.5;
        Sim.Effect = r.Next(0, 31);
        start = new int2(ox + w / 2 + r.Next(-w / 5, w / 5 + 1), oy + h / 2 + r.Next(-h / 5, h / 5 + 1));
        Sim.Pos = new float3(start.x, 0, start.y);
        int ringR = r.Next(6, 30), ent = 100;
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                var t = new int2(ox + x, oy + y);
                var c = new SimCell();
                double p = r.NextDouble();
                if (p < pWall) { c.Kind = K.Wall; c.Tileset = r.NextDouble() < pTough ? 4 + r.Next(2) * 3 : 1 + r.Next(8); }
                else if (p < pWall + pWater) c.Kind = K.Water;
                else if (p < pWall + pWater + 0.01) { c.Kind = K.Root; c.Tileset = 1 + r.Next(3); }
                else if (p < pWall + pWater + 0.02) { c.Kind = K.Door; c.DoorThere = r.Next(2) == 0; c.DoorBlocked = r.Next(2) == 0; }
                else if (p < pWall + pWater + 0.03) c.Kind = K.Obj;
                else if (p < pWall + pWater + 0.04) { c.Kind = K.Brk; Sim.Breakables[t] = (r.Next(5, 40), r.Next(0, 12), r.Next(2) == 0 ? ObjectID.Pot : ObjectID.Crate, r.Next(1, 3), ent++); }
                else c.Kind = K.Open;
                c.Mem = r.NextDouble() < 0.9;
                double m = r.NextDouble();
                c.Map = m < 0.82 ? AITravel.MapWalk : m < 0.92 ? AITravel.MapUnknown : AITravel.MapBlocked;
                int d = Math.Abs(t.x - start.x) + Math.Abs(t.y - start.y);
                if (c.Kind == K.Wall && (d == ringR || d == ringR + 1) && r.NextDouble() < 0.8) c.Edge = true;
                if (ring && d == ringR) { bool gap = t.x > start.x && Math.Abs(t.y - start.y) <= 1; c.Kind = gap ? K.Open : K.Wall; c.Tileset = 1; c.Edge = !gap; c.Mem = true; c.Map = AITravel.MapWalk; }
                if (c.Map != AITravel.MapUnknown) c = Sim.Observe(c);
                Sim.Map[t] = c;
            }
        var sc = Sim.Map[start]; sc.Kind = K.Open; sc.Map = AITravel.MapWalk; sc = Sim.Observe(sc); Sim.Map[start] = sc;
        asks = new List<Program.Ask>(); var st0 = start;
        int2 Off(int lo, int hi)
        {
            while (true)
            {
                var t = new int2(st0.x + r.Next(-hi, hi + 1), st0.y + r.Next(-hi, hi + 1));
                long c = Cheb(st0, t);
                if (c >= lo && c <= hi && Sim.Map.ContainsKey(t)) return t;
            }
        }
        for (int i = 0; i < 16; i++)
        {
            var a = new Program.Ask { Damage = -1 };
            a.T = i < 9 ? Off(0, NearTiles) : i < 11 ? Off(NearTiles + 1, R) : i < 15 ? Off(R + 1, Math.Min(Math.Max(w, h), 140)) : new int2(start.x + 300 + r.Next(50), start.y - 300);
            double f = r.NextDouble();
            a.WalkOnly = f < 0.18; a.NoExplosive = !a.WalkOnly && f < 0.32;
            a.AllowEdge = r.NextDouble() < 0.1;
            if (r.NextDouble() < 0.05) a.Damage = r.Next(21, 70);
            asks.Add(a);
        }
    }

    sealed class Run1 { public List<AITunnel.PlanJob> Jobs = new List<AITunnel.PlanJob>(); public List<string> Lines = new List<string>(); public AITunnel.PlanBatch Batch; public int Tiles; }
    static Run1 Singles(List<Program.Ask> asks, bool off)
    {
        WindowOff(off);
        var run = new Run1 { Batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos) };
        while (!run.Batch.StepCapture(32)) { }
        for (int i = 0; i < asks.Count; i++)
        {
            var job = Program.Begin(run.Batch, asks[i]);
            while (!job.Step(32)) { }
            run.Jobs.Add(job); run.Lines.Add(Program.Describe(job, asks[i], i));
        }
        run.Tiles = run.Batch.CapturedTileCount;
        return run;
    }
    static bool Plain(Program.Ask a) => !a.WalkOnly && !a.NoExplosive && a.Damage < 0;
    static Run1 Shared(List<Program.Ask> asks, bool off)
    {
        WindowOff(off);
        var run = new Run1 { Batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos) };
        while (!run.Batch.StepCapture(32)) { }
        while (!run.Batch.StepSearches(32)) { }
        for (int i = 0; i < asks.Count; i++)
        {
            if (!Plain(asks[i])) { run.Jobs.Add(null); run.Lines.Add(null); continue; }
            var job = run.Batch.BeginPlan(asks[i].T, -1, asks[i].AllowEdge);
            while (!job.Step(32)) { }
            run.Jobs.Add(job); run.Lines.Add(Program.Describe(job, asks[i], i));
        }
        run.Tiles = run.Batch.CapturedTileCount;
        return run;
    }

    // W1 / W2 counters
    static int nearAsks, nearExact, nearSameRoute, nearSameCost, nearOtherCost, nearOldFound, nearNewFound, nearOutsideOld, nearReasonOnly, nearExactShould, nearCut;
    static int sharedNear, sharedExact, sharedSameCost, sharedOther, sharedExactShould;
    static int nearFront, farFront;
    static int farAsks, farOldFound, farOldNone, farLeg, farNull, farLegOldNone, farPass2, farGateChecked;
    static readonly List<double> farRatio = new List<double>();
    static int tilesMax, tilesOldMax, bodyAsks;

    static AITunnel.PlanJob InvokeBodyPlan(MethodInfo body, Program.Ask a, AILegHint legHint)
    {
        var ps = body.GetParameters();
        var args = new object[ps.Length];
        object[] head = { Program.Server, Program.Player, Sim.Pos, a.T, a.Damage, a.AllowEdge, a.WalkOnly, a.NoExplosive, null, legHint, null, -1 };
        for (int i = 0; i < ps.Length; i++)
            args[i] = i < head.Length ? head[i] : (ps[i].HasDefaultValue ? ps[i].DefaultValue : null);
        return (AITunnel.PlanJob)body.Invoke(null, args);
    }

    // farleg 검수 L2 (`bodylines`, run.sh --compare-body <rev>): the walk's own plans (AITunnel.BeginBodyPlan with an EMPTY AILegHint, as the
    // dig walk passes before a trip — the old code read it as none) on the window caves, half of them fogged past a square round the
    // start: one line each (the plan, its first leg's gate / rest / turn). The far-leg rule off (its default) must give the old lines.
    public static int BodyLines(int seed, int n)
    {
        var body = typeof(AITunnel).GetMethod("BeginBodyPlan");
        if (body == null) { Console.WriteLine("BODYLINES: no BeginBodyPlan"); return 1; }
        ulong all = 14695981039346656037UL; int count = 0;
        for (int s = 0; s < n; s++)
        {
            var r = new Random(seed * 15485863 + s);
            Cave(r, s, out var start, out var asks);
            if (s % 2 == 1)
            {
                int fog = r.Next(6, 40);
                foreach (var k in Sim.Map.Keys.ToList()) if (Cheb(start, k) > fog) { var c = Sim.Map[k]; c.Mem = false; c.Map = AITravel.MapUnknown; Sim.Map[k] = c; }
            }
            for (int i = 0; i < asks.Count; i++)
            {
                var a = asks[i];
                var j = InvokeBodyPlan(body, a, new AILegHint());
                while (!j.Step(32)) { }
                var p = j.Result;
                string l = Program.Describe(j, a, i) + (p == null ? "" : $" partial {p.partial} gate {p.gate.x},{p.gate.y} rest {p.estRestTiles} turned {p.legTurned} taboo {p.legTaboo} cut {p.windowCut}");
                Console.WriteLine($"B {s} {l}"); count++;
                foreach (char ch in l) { all ^= ch; all *= 1099511628211UL; }
            }
        }
        Console.WriteLine($"BODYDIGEST {all:x16} lines {count}");
        return 0;
    }

    public static int Run(int seed, int n)
    {
        fails = 0;
        for (int s = 0; s < n; s++)
        {
            var r = new Random(seed * 104729 + s);
            Cave(r, s, out var start, out var asks);
            var o = Singles(asks, true); var w = Singles(asks, false);
            tilesOldMax = Math.Max(tilesOldMax, o.Tiles); tilesMax = Math.Max(tilesMax, w.Tiles);
            if (w.Tiles > AIWindowLeg.MaxTiles) Fail($"W3 scenario {s}: single searches read {w.Tiles} tiles > {AIWindowLeg.MaxTiles}");
            for (int i = 0; i < asks.Count; i++)
            {
                var a = asks[i];
                var oj = o.Jobs[i]; var wj = w.Jobs[i];
                var op = oj.Result; var wp = wj.Result;
                if (Cheb(start, a.T) <= NearTiles) Near(s, i, start, a, oj, wj, o.Lines[i], w.Lines[i]);
                else if (!InWin(start, a.T)) Far(s, i, start, a, oj, wj, w.Batch);
                else CheckSubgraph(s, i, start, "single, mid", oj, wj);
            }
            // W4 (모드성능 S5): the body's plan on the path worker (AITunnel.BeginBodyPlan from where it stands, stepped 32 units a frame) =
            // the synchronous AITunnel.Plan it replaced (BeginPlan run whole), ask by ask
            var bodyNew = typeof(AITunnel).GetMethod("BeginBodyPlan");
            if (bodyNew != null)
                for (int i = 0; i < asks.Count; i += 3)
                {
                    var a = asks[i];
                    var sj = AITunnel.BeginPlan(Program.Server, Program.Player, a.T, a.Damage, allowEdge: a.AllowEdge, walkOnly: a.WalkOnly, noExplosive: a.NoExplosive);
                    sj.RunUntilDone();
                    var bj = InvokeBodyPlan(bodyNew, a, null);
                    while (!bj.Step(32)) { }
                    bodyAsks++;
                    string sl = Program.Describe(sj, a, i), bl = Program.Describe(bj, a, i);
                    if (sl != bl) Fail($"W4 scenario {s} ask {i}: the body plan on the worker differs from the synchronous plan; sync: {Trim(sl)} / body: {Trim(bl)}");
                }
            // the shared trees (plain asks)
            var os = Shared(asks, true); var ws = Shared(asks, false);
            tilesOldMax = Math.Max(tilesOldMax, os.Tiles); tilesMax = Math.Max(tilesMax, ws.Tiles);
            if (ws.Tiles > AIWindowLeg.MaxTiles) Fail($"W3 scenario {s}: shared trees read {ws.Tiles} tiles > {AIWindowLeg.MaxTiles}");
            for (int i = 0; i < asks.Count; i++)
            {
                if (os.Jobs[i] == null) continue;
                var a = asks[i]; var oj = os.Jobs[i]; var wj = ws.Jobs[i];
                if (Cheb(start, a.T) <= NearTiles)
                {
                    sharedNear++;
                    var op = oj.Result; var wp = wj.Result;
                    bool should = op != null && !op.edgeRoute && Cost(oj) < R;
                    if (should) sharedExactShould++;
                    if (RouteOf(op) == RouteOf(wp)) sharedExact++;
                    else if (should) Fail($"W1 scenario {s} ask {i} (shared): an old route of cost {Cost(oj)} < {R} differs\n  old: {Trim(RouteOf(op))}\n  new: {Trim(RouteOf(wp))}");
                    else if (op != null && wp != null && Cost(oj) == Cost(wj)) sharedSameCost++;
                    else
                    {
                        sharedOther++;
                        CheckSubgraph(s, i, start, "shared", oj, wj);
                    }
                }
                else if (!InWin(start, a.T)) Far(s, i, start, a, oj, wj, ws.Batch, shared: true);
            }
        }
        // W3 on a 2000×2000 known world: every tile known and walked, 12% walls (procedural, not stored)
        foreach (int size in new[] { 100, 400, 2000 })
        {
            Procedural(size, 12);
            WindowOff(false);
            var asks = DecisionAsks(new int2(size / 2, size / 2), size);
            var b = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
            while (!b.StepCapture(32)) { }
            while (!b.StepSearches(32)) { }
            foreach (var a in asks) { var j = a.WalkOnly ? Program.Begin(b, a) : b.BeginPlan(a.T, -1, false); while (!j.Step(32)) { } }
            Console.WriteLine($"W3 known world {size}x{size}: one decision (shared trees + {asks.Count} asks) read {b.CapturedTileCount} tiles (bound {AIWindowLeg.MaxTiles}), first legs {b.FarPlans}");
            if (b.CapturedTileCount > AIWindowLeg.MaxTiles) Fail($"W3 {size}x{size}: {b.CapturedTileCount} tiles");
        }
        Sim.Gen = null;
        WindowOff(false);
        Console.WriteLine($"W1 near (Chebyshev <= {NearTiles}) single searches: {nearAsks} asks; old found {nearOldFound}, new found {nearNewFound}; whole line identical {nearExact} (required {nearExactShould}: old route cost < {R} in pass 1); same route, facts differ {nearSameRoute}; same cost, other tiles {nearSameCost}; reason only (window note) {nearReasonOnly}; cheaper old way outside the window {nearOutsideOld}; other {nearOtherCost}; no way in the window while the edge was reached {nearCut}; a leg to the known ground's end (farleg D5) {nearFront}");
        Console.WriteLine($"W1 near shared-tree queries: {sharedNear}; route identical {sharedExact} (required {sharedExactShould}); same cost other tiles {sharedSameCost}; other {sharedOther}");
        Console.WriteLine($"W2 far (outside the window): {farAsks} asks; front gate legs {farFront}; old found {farOldFound} / none {farOldNone}; new first leg {farLeg} (of which the old code found no way {farLegOldNone}; pass 2 legs {farPass2}), new null {farNull}; gates checked against every edge tile {farGateChecked}");
        if (farRatio.Count > 0) { farRatio.Sort(); Console.WriteLine($"W2 estimate (leg cost + straight rest) / old route cost, where the old code found one: median {farRatio[farRatio.Count / 2]:F2}, p10 {farRatio[farRatio.Count / 10]:F2}, p90 {farRatio[farRatio.Count * 9 / 10]:F2}, min {farRatio[0]:F2}, max {farRatio[farRatio.Count - 1]:F2}"); }
        Console.WriteLine($"W4 the body's plan on the path worker (32 units a step) = the synchronous AITunnel.Plan: {bodyAsks} asks");
        Console.WriteLine($"W3 tiles one batch read: window max {tilesMax} (bound {AIWindowLeg.MaxTiles}), unbounded max {tilesOldMax}");
        Console.WriteLine(fails == 0 ? "WINDOW CHECKS OK" : $"WINDOW CHECKS FAILED ({fails})");
        return fails;
    }
    static string Trim(string s) => s.Length > 300 ? s.Substring(0, 300) + "…" : s;
    static string NoCut(string line) => line.Replace(AITunnel.PlanJob.WindowCutWords(R), "");

    static void CheckSubgraph(int s, int i, int2 start, string kind, AITunnel.PlanJob oj, AITunnel.PlanJob wj)
    {
        var op = oj.Result; var wp = wj.Result;
        if (wp != null && wp.partial && wp.nearFront) return;   // farleg D5: an inside target's leg to the known ground's end (FarLegCheck F3)
        if (op == null && wp != null) Fail($"W1 scenario {s} ask {i} ({kind}): no old way, a new one");
        if (op != null && wp != null && Cost(wj) < Cost(oj) && wp.edgeRoute == op.edgeRoute) Fail($"W1 scenario {s} ask {i} ({kind}): a new route cheaper than the old ({Cost(wj)} < {Cost(oj)})");
        if (op != null && PathIn(start, op) && (wp == null || Cost(wj) != Cost(oj) || wp.edgeRoute != op.edgeRoute)) Fail($"W1 scenario {s} ask {i} ({kind}): the old route lies in the window but the new one differs (old {Cost(oj)}, new {(wp == null ? "none" : Cost(wj).ToString())})");
    }

    static void Near(int s, int i, int2 start, Program.Ask a, AITunnel.PlanJob oj, AITunnel.PlanJob wj, string ol, string wl)
    {
        nearAsks++;
        var op = oj.Result; var wp = wj.Result;
        if (op != null) nearOldFound++;
        if (wp != null) nearNewFound++;
        if (wp != null && wp.partial && wp.nearFront) { nearFront++; return; }   // farleg D5: an inside target with unseen ground on its side (FarLegCheck F3)
        if (wp != null && wp.partial) Fail($"W1 scenario {s} ask {i}: a near target got a first leg");
        if (((TunnelPlan)PlanField.GetValue(wj)).windowCut) nearCut++;
        bool should = op != null && !op.edgeRoute && Cost(oj) < R;
        if (should) nearExactShould++;
        if (ol == wl) { nearExact++; return; }
        if (should) { Fail($"W1 scenario {s} ask {i}: an old route of cost {Cost(oj)} < {R} — the plan line differs\n  old: {Trim(ol)}\n  new: {Trim(wl)}"); return; }
        if (NoCut(ol) == NoCut(wl)) { nearReasonOnly++; return; }
        CheckSubgraph(s, i, start, "single", oj, wj);
        if (RouteOf(op) == RouteOf(wp)) nearSameRoute++;
        else if (op != null && wp != null && Cost(oj) == Cost(wj)) nearSameCost++;
        else if (op != null && !PathIn(start, op)) nearOutsideOld++;
        else nearOtherCost++;
    }

    static void Far(int s, int i, int2 start, Program.Ask a, AITunnel.PlanJob oj, AITunnel.PlanJob wj, AITunnel.PlanBatch batch, bool shared = false)
    {
        farAsks++;
        var op = oj.Result; var wp = wj.Result;
        if (op != null) farOldFound++; else farOldNone++;
        if (wp == null)
        {
            farNull++;
            if (op != null) Fail($"W2 scenario {s} ask {i}: no first leg while the old code found a way (the start's area reaches outside the window)");
            return;
        }
        if (!wp.partial) { Fail($"W2 scenario {s} ask {i}: a far target's plan is not a first leg"); return; }
        farLeg++; if (op == null) farLegOldNone++; if (wp.edgeRoute) farPass2++;
        var lo = new int2(start.x - R, start.y - R); var hi = new int2(start.x + R, start.y + R);
        var g = wp.gate;
        if (wp.gateFront)
        {
            // farleg: the front gate is the leg (its rules: FarLegCheck F2) — a joined route in the window ending at its gate
            farFront++;
            var fpath = wp.path; var fprev = start;
            if (fpath.Count == 0 || !math.all(fpath[fpath.Count - 1] == g)) Fail($"W2 scenario {s} ask {i}: the front leg does not end at its gate");
            foreach (var t in fpath) { if (Math.Abs(t.x - fprev.x) + Math.Abs(t.y - fprev.y) != 1 || !InWin(start, t)) { Fail($"W2 scenario {s} ask {i}: the front leg is not a joined route in the window at ({t.x},{t.y})"); break; } fprev = t; }
            if (wp.estRestTiles != Math.Abs(g.x - a.T.x) + Math.Abs(g.y - a.T.y)) Fail($"W2 scenario {s} ask {i}: the front leg's estRestTiles {wp.estRestTiles} is not the straight distance");
            if (op != null && Cost(oj) > 0) farRatio.Add((double)(Cost(wj) + wp.estRestTiles) / Cost(oj));
            return;
        }
        bool onEdge = (g.x == lo.x || g.x == hi.x || g.y == lo.y || g.y == hi.y) && InWin(start, g);
        if (!onEdge) Fail($"W2 scenario {s} ask {i}: gate ({g.x},{g.y}) not on the window's edge");
        var path = wp.path;
        if (path.Count == 0 || !math.all(path[path.Count - 1] == g)) Fail($"W2 scenario {s} ask {i}: the leg does not end at its gate");
        var prev = start;
        foreach (var t in path)
        {
            if (Math.Abs(t.x - prev.x) + Math.Abs(t.y - prev.y) != 1 || !InWin(start, t)) { Fail($"W2 scenario {s} ask {i}: the leg is not a joined route in the window at ({t.x},{t.y})"); break; }
            prev = t;
        }
        if (wp.estRestTiles != Math.Abs(g.x - a.T.x) + Math.Abs(g.y - a.T.y)) Fail($"W2 scenario {s} ask {i}: estRestTiles {wp.estRestTiles} is not the straight distance");
        long score = Cost(wj) + wp.estRestTiles;
        if (op != null && Cost(oj) > 0) farRatio.Add((double)score / Cost(oj));
        // the gate against every edge tile of the same pass, each planned on its own (single searches; a shared-tree leg against the
        // shared trees' own queries); an edge tile that opens the edge is left out (pass 1 never enters it, a single plan to it does)
        if (farGateChecked >= 400 || !Plain(a) && shared) return;
        farGateChecked++;
        long best = BestEdge(batch, start, a, wp.edgeRoute, shared, out var bt);
        if (best != score) Fail($"W2 scenario {s} ask {i}{(shared ? " (shared)" : "")}: gate ({g.x},{g.y}) g+h {score}, the best edge tile ({bt.x},{bt.y}) {best}");
    }

    // the old edge gate's rule (OldLeg): the least g + h over every edge tile of the window the same pass reaches, each planned on its
    // own in the batch (a shared-tree leg against the shared trees' own queries); an edge tile that opens the edge is left out (pass 1
    // never enters it, a single plan to it does). Used for the far legs here, the no-front-gate legs (FarLegCheck) and a pocket's
    // edge leg (RetreatWayCheck).
    internal static long BestEdge(AITunnel.PlanBatch batch, int2 start, Program.Ask a, bool edgeRoute, bool shared, out int2 bt)
    {
        var lo = new int2(start.x - R, start.y - R); var hi = new int2(start.x + R, start.y + R);
        long best = long.MaxValue; bt = default;
        foreach (var e in AIWindowLeg.Edge((lo.x, lo.y), (hi.x, hi.y)))
        {
            var et = new int2(e.x, e.y);
            if (!edgeRoute && !a.AllowEdge && !a.WalkOnly && Sim.EdgeActive && Sim.Cell(et, out var ec) && ec.Edge && ec.Kind == K.Wall) continue;
            var ej = shared ? batch.BeginPlan(et, a.Damage, a.AllowEdge) : batch.BeginSinglePlan(et, a.Damage, a.AllowEdge, a.WalkOnly, a.NoExplosive);
            while (!ej.Step(4096)) { }
            var ep = ej.Result;
            if (ep == null || ep.partial || ep.edgeRoute != edgeRoute && !a.AllowEdge && !a.WalkOnly) continue;
            long sc = Cost(ej) + Math.Abs(et.x - a.T.x) + Math.Abs(et.y - a.T.y);
            if (sc < best) { best = sc; bt = et; }
        }
        return best;
    }
    // the old edge gate's leg checked as W2 does: on the window's edge, a joined route in the window ending at its gate, the rest the
    // straight distance, its g + h the least of every edge tile (BestEdge). "" when it holds, else what is wrong
    internal static string OldGateFault(AITunnel.PlanBatch batch, int2 start, Program.Ask a, TunnelPlan leg, long legCost)
    {
        var lo = new int2(start.x - R, start.y - R); var hi = new int2(start.x + R, start.y + R); var g = leg.gate;
        if (!((g.x == lo.x || g.x == hi.x || g.y == lo.y || g.y == hi.y) && InWin(start, g))) return $"gate ({g.x},{g.y}) not on the window's edge";
        if (leg.path.Count == 0 || !math.all(leg.path[leg.path.Count - 1] == g)) return "the leg does not end at its gate";
        var prev = start;
        foreach (var t in leg.path) { if (Math.Abs(t.x - prev.x) + Math.Abs(t.y - prev.y) != 1 || !InWin(start, t)) return $"the leg is not a joined route in the window at ({t.x},{t.y})"; prev = t; }
        if (leg.estRestTiles != Math.Abs(g.x - a.T.x) + Math.Abs(g.y - a.T.y)) return $"estRestTiles {leg.estRestTiles} is not the straight distance";
        long score = legCost + leg.estRestTiles, best = BestEdge(batch, start, a, leg.edgeRoute, false, out var bt);
        return best == score ? "" : $"gate ({g.x},{g.y}) g+h {score}, the best edge tile ({bt.x},{bt.y}) {best}";
    }
    internal static long PathCostOf(AITunnel.PlanJob j) => Cost(j);

    // ---- the per-decision cost
    static void Procedural(int size, int wallPct)
    {
        Reset();
        Sim.ViewRadius = 0.01f; Sim.EdgeActive = false; Sim.Effect = 0;
        Sim.Gen = t =>
        {
            if (t.x < 0 || t.y < 0 || t.x >= size || t.y >= size) return null;
            uint h = (uint)(t.x * 73856093) ^ (uint)(t.y * 19349663); h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            bool wall = h % 100 < (uint)wallPct && !(t.x == size / 2 && t.y == size / 2);
            return Sim.Observe(new SimCell { Kind = wall ? K.Wall : K.Open, Tileset = h % 7 == 0 ? 4 : 1, Mem = true, Map = wall ? AITravel.MapBlocked : AITravel.MapWalk });
        };
        Sim.Pos = new float3(size / 2, 0, size / 2);
    }
    // a decision's routes: 6 remembered ores (3 near, 3 far), 4 goal routes, 2 frontier ends, a follow and the base (detour), 2 walk-only
    static List<Program.Ask> DecisionAsks(int2 c, int size)
    {
        int f = Math.Max(10, size / 2 - 5), m = Math.Min(f, 30);
        var d = new (int, int)[] { (12, 5), (-20, 9), (6, -25), (f, 0), (-f, f / 2), (0, -f), (m, m), (-m, 3), (f / 2, f), (-f, -f), (f, -f / 3), (-3, f), (25, -8), (-m, -m) };
        var l = d.Select((v, i) => new Program.Ask { T = new int2(c.x + v.Item1, c.y + v.Item2), Damage = -1 }).ToList();
        l.Add(new Program.Ask { T = new int2(c.x + 15, c.y + 15), Damage = -1, WalkOnly = true });
        l.Add(new Program.Ask { T = new int2(c.x - f, c.y), Damage = -1, WalkOnly = true });
        return l;
    }
    public static int Bench()
    {
        Console.WriteLine("WINDOWBENCH one decision's searches (shared trees + 14 queries + 2 walk-only singles), known world N×N (12% walls, 1 in 7 tool-short), start in the middle; .NET ms (best of 3), tiles read, frames in 32-unit steps under the S1 budget on this runtime");
        foreach (int size in new[] { 100, 200, 400, 800, 1200, 2000 })
            foreach (bool off in new[] { false, true })
            {
                if (off && size > 800) continue;   // unbounded: the trees stop at their 120000-pop cap there (a capped old tree answers little)
                Procedural(size, 12);
                WindowOff(off);
                double best = double.MaxValue; int tiles = 0, legs = 0; long exp = 0; int f120 = 0, f60 = 0;
                for (int rep = 0; rep < 3; rep++)
                {
                    var asks = DecisionAsks(new int2(size / 2, size / 2), size);
                    var sw = Stopwatch.StartNew();
                    var b = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
                    while (!b.StepCapture(32)) { }
                    while (!b.StepSearches(4096)) { }
                    foreach (var a in asks) { var j = a.WalkOnly ? Program.Begin(b, a) : b.BeginPlan(a.T, -1, false); j.RunUntilDone(); }
                    b.BeginValidation(); while (!b.StepValidation(4096)) { }
                    sw.Stop();
                    if (sw.Elapsed.TotalMilliseconds < best) { best = sw.Elapsed.TotalMilliseconds; tiles = b.CapturedTileCount; legs = b.FarPlans; exp = b.ExpandedTotal; }
                    if (rep == 0) { f120 = Frames(size, off, 1.25); f60 = Frames(size, off, 2.5); }
                }
                Console.WriteLine($"WINDOWBENCH {size}x{size} {(off ? "unbounded" : "window R40")}: {best:F1} ms, tiles {tiles}, tree expansions {exp}, first legs {legs}, frames at 1.25 ms {f120} / at 2.5 ms {f60}");
            }
        Sim.Gen = null; WindowOff(false);
        return 0;
    }
    // the same decision in steps of 32 units, a frame taking steps until its budget is used (one step is not cut, as AIPrepQueue)
    static int Frames(int size, bool off, double budgetMs)
    {
        Procedural(size, 12); WindowOff(off);
        var asks = DecisionAsks(new int2(size / 2, size / 2), size);
        var steps = DecisionSteps(asks).GetEnumerator();
        int frames = 0; bool more = true;
        while (more)
        {
            frames++;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalMilliseconds < budgetMs && (more = steps.MoveNext())) { }
        }
        return frames;
    }
    static IEnumerable<int> DecisionSteps(List<Program.Ask> asks)
    {
        var b = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
        while (!b.StepCapture(32)) yield return 1;
        while (!b.StepSearches(32)) yield return 1;
        foreach (var a in asks) { var j = a.WalkOnly ? Program.Begin(b, a) : b.BeginPlan(a.T, -1, false); while (!j.Step(32)) yield return 1; }
        b.BeginValidation(); while (!b.StepValidation(32)) yield return 1;
    }
}
