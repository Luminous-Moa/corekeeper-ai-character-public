// merge-search-tests `farleg` (design-3-farleg 6-2, F1): the REAL AITunnel batch plans on fogged caves (the ground past a square round
// the start never seen: MapUnknown, no memory), the far-leg rule off (PlanBatch.FarLegNew false: the old edge gate, as before) against
// on (the front gate, AIWindowLeg.FrontJob). Built only when AIWindowLeg has FrontJob (MergeSearchTests.csproj).
//   F1 a target with a way in the window: the plan line the same off and on (the rule reads only a search with no way).
//   F2 a far target: on gives the front gate (settled, ≥ ProgressMin closer by the straight line than the start, its leg a joined route
//      inside the window, the leg's drift ≤ 16 past the start's distance, FarNote "목표 쪽 아는 땅 끝") or no front gate (then the old
//      gate's leg kept, noCloser, FarNote "더 가까워질 길 없음"); off a leg → on never null; off no gate (the edge unseen) → on a front leg or null.
//   F3 an inside target with no way: on gives a leg only with unseen ground on its side (nearFront, D5); the reason says the target's
//      side (D4: "목표 쪽").
//   F4 the bound: one batch reads ≤ (2R+1)² tiles with the rule on.
// Counted: far asks whose old gate went away from the target (gate h > start h) and what the front rule gave them.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using Random = System.Random;

public static class FarLegCheck
{
    const int R = AIWindowLeg.Radius;
    static int fails;
    static void Fail(string s) { fails++; if (fails <= 12) Console.WriteLine("[FAIL] " + s); }
    static double H(int2 a, int2 b) => AITrip.Dist((a.x, a.y), (b.x, b.y));
    static long Cheb(int2 a, int2 b) => Math.Max(Math.Abs(a.x - b.x), Math.Abs(a.y - b.y));

    static void Cave(Random r, out int2 start, out List<Program.Ask> asks)
    {
        Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>(); Sim.Gen = null;
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)>
        {
            [1] = (true, 10, 0, ObjectID.DirtWall), [2] = (true, 30, 10, ObjectID.StoneWall), [3] = (true, 50, 25, ObjectID.TinWall),
            [4] = (true, 80, 40, ObjectID.IronWall), [5] = (false, 0, 0, ObjectID.None),
        };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 20, 0, ObjectID.BigRoot) };
        Sim.Explosive = new HashSet<ObjectID>();
        Sim.ThrowAt = null; Sim.ThrowAlways = false; Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
        int w = r.Next(150, 260), h = r.Next(150, 260), ox = r.Next(-300, 300), oy = r.Next(-300, 300);
        double pWall = 0.05 + r.NextDouble() * 0.4, pWater = r.NextDouble() * 0.08, pTough = r.NextDouble() * 0.4;
        Sim.ViewRadius = (float)(4 + r.NextDouble() * 10);
        Sim.EdgeActive = false; Sim.Effect = r.Next(0, 31);
        start = new int2(ox + w / 2, oy + h / 2);
        Sim.Pos = new float3(start.x, 0, start.y);
        bool band = r.Next(4) == 0;   // a tool-short band 5..7 tiles east of the start, the ground seen to the window and past: far targets east — no tile closer (noCloser)
        int fog = band ? 70 : r.Next(8, 70);   // (past R: the old gate finds the edge — the cases the old rule answered)
        for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                var t = new int2(ox + x, oy + y);
                var c = new SimCell();
                double p = r.NextDouble();
                if (p < pWall) { c.Kind = K.Wall; c.Tileset = r.NextDouble() < pTough ? 4 + r.Next(2) : 1 + r.Next(3); }
                else if (p < pWall + pWater) c.Kind = K.Water;
                else c.Kind = K.Open;
                if (band && t.x - start.x >= 5 && t.x - start.x <= 7) { c.Kind = K.Wall; c.Tileset = 5; }
                bool seen = Cheb(t, start) <= fog;
                c.Mem = seen; c.Map = seen ? AITravel.MapWalk : AITravel.MapUnknown;
                Sim.Map[t] = c;
            }
        var sc = Sim.Map[start]; sc.Kind = K.Open; sc.Map = AITravel.MapWalk; sc.Mem = true; Sim.Map[start] = sc;
        asks = new List<Program.Ask>(); var st0 = start;
        for (int i = 0; i < 12; i++)
        {
            int lo = i < 4 ? 0 : i < 6 ? Math.Min(fog, R) : R + 1, hi = i < 4 ? Math.Min(fog, R) : i < 6 ? R : 130;
            int2 tt;
            if (band && i >= 6) tt = new int2(st0.x + R + 1 + r.Next(90), st0.y + r.Next(-30, 31));
            else while (true) { tt = new int2(st0.x + r.Next(-hi, hi + 1), st0.y + r.Next(-hi, hi + 1)); long c = Cheb(st0, tt); if (c >= lo && c <= hi && Sim.Map.ContainsKey(tt)) break; }
            asks.Add(new Program.Ask { T = tt, Damage = -1, WalkOnly = r.NextDouble() < 0.15, Detour = r.NextDouble() < 0.4 });
        }
    }

    static (List<AITunnel.PlanJob> jobs, int tiles) Singles(List<Program.Ask> asks, bool on)
    {
        AITunnel.PlanBatch.FarLegNew = on;
        var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
        while (!batch.StepCapture(32)) { }
        var jobs = new List<AITunnel.PlanJob>();
        foreach (var a in asks) { var j = Program.Begin(batch, a); while (!j.Step(32)) { } jobs.Add(j); }
        AITunnel.PlanBatch.FarLegNew = false;
        return (jobs, batch.CapturedTileCount);
    }

    public static int Run(int seed, int n)
    {
        fails = 0;
        double msOff = 0, msOn = 0; string exFront = null, exNo = null, exNear = null, exWhy = null; int oldNone = 0, oldNoneFront = 0, nearSame = 0, nearAsks = 0, farAsks = 0, front = 0, noCloser = 0, nulls = 0, oldBack = 0, oldBackFront = 0, oldBackNo = 0, inNoWay = 0, inLeg = 0, tilesMax = 0, d4 = 0;
        var gains = new List<double>();
        for (int s = 0; s < n; s++)
        {
            var r = new Random(seed * 7919 + s);
            Cave(r, out var start, out var asks);
            var sw0 = System.Diagnostics.Stopwatch.StartNew(); var off = Singles(asks, false); msOff += sw0.Elapsed.TotalMilliseconds;
            sw0.Restart(); var on = Singles(asks, true); msOn += sw0.Elapsed.TotalMilliseconds;
            tilesMax = Math.Max(tilesMax, on.tiles);
            if (on.tiles > AIWindowLeg.MaxTiles) Fail($"F4 scenario {s}: {on.tiles} tiles > {AIWindowLeg.MaxTiles}");
            for (int i = 0; i < asks.Count; i++)
            {
                var a = asks[i]; var oj = off.jobs[i]; var nj = on.jobs[i]; var op = oj.Result; var np = nj.Result;
                bool inside = Cheb(start, a.T) <= R;
                double h0 = H(start, a.T);
                if (op != null && !op.partial)
                {
                    nearAsks++;
                    string lo = Program.Describe(oj, a, i), ln = Program.Describe(nj, a, i);
                    if (lo == ln) nearSame++; else Fail($"F1 scenario {s} ask {i}: a target with a way differs with the rule on: {lo.Substring(0, Math.Min(160, lo.Length))} / {ln.Substring(0, Math.Min(160, ln.Length))}");
                    continue;
                }
                if (!inside)
                {
                    farAsks++;
                    if (op != null && np == null) { Fail($"F2 scenario {s} ask {i}: off a leg, on null"); continue; }
                    if (np == null) { nulls++; continue; }
                    if (op == null) { oldNone++; if (np.gateFront) oldNoneFront++; else Fail($"F2 scenario {s} ask {i}: off no gate, on a leg that is no front leg"); }
                    bool back = op != null && H(op.gate, a.T) > h0;
                    if (back) oldBack++;
                    if (np.gateFront)
                    {
                        front++; if (back) oldBackFront++;
                        if (exFront == null && !a.WalkOnly) exFront = $"({a.T.x},{a.T.y}) from ({start.x},{start.y}):{np.FarNote()} | old:{(op == null ? " none" : op.FarNote())}";
                        gains.Add(h0 - H(np.gate, a.T));
                        bool ok = H(np.gate, a.T) < h0 - AIWindowLeg.ProgressMin && np.planDrift <= AIWindowLeg.DriftTiles && np.path.Count > 0 && math.all(np.path[np.path.Count - 1] == np.gate)
                            && np.path.All(t => Cheb(start, t) <= R) && np.FarNote().Contains("목표 쪽 아는 땅 끝") && !np.noCloser;
                        for (int k = 1; k < np.path.Count && ok; k++) ok = math.abs(np.path[k] - np.path[k - 1]).x + math.abs(np.path[k] - np.path[k - 1]).y == 1;
                        if (!ok) Fail($"F2 scenario {s} ask {i}: a front leg out of rule: gate ({np.gate.x},{np.gate.y}) h {H(np.gate, a.T):F1} from {h0:F1}, drift {np.planDrift:F1}, note {np.FarNote()}");
                    }
                    else
                    {
                        noCloser++; if (back) oldBackNo++;
                        if (exNo == null) exNo = $"({a.T.x},{a.T.y}) from ({start.x},{start.y}):{np.FarNote()}";
                        if (!np.noCloser || op == null || !math.all(np.gate == op.gate) || !np.FarNote().Contains(AIWindowLeg.NoCloserHead)) Fail($"F2 scenario {s} ask {i}: no front gate but not the old leg with the facts: {np.FarNote()}");
                    }
                    continue;
                }
                // inside, no way
                if (op != null) { Fail($"F3 scenario {s} ask {i}: an inside target with an old leg"); continue; }
                inNoWay++;
                if (np != null)
                {
                    inLeg++; if (exNear == null) exNear = $"({a.T.x},{a.T.y}) from ({start.x},{start.y}):{np.FarNote()}";
                    var inner = (TunnelPlan)typeof(AITunnel.PlanJob).GetField("plan", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(nj);
                    if (!np.partial || !np.nearFront || !inner.front.Unseen || H(np.gate, a.T) >= h0 - AIWindowLeg.ProgressMin || !np.FarNote().StartsWith(" 판단 창 안 목표지만 아는 길 없음"))
                        Fail($"F3 scenario {s} ask {i}: an inside leg out of rule: {np.FarNote()}");
                }
                else if (nj.Reason.Contains("목표 쪽")) { d4++; if (exWhy == null && oj.Reason != nj.Reason) exWhy = $"off: {oj.Reason} / on: {nj.Reason}"; }
                else Fail($"F3 scenario {s} ask {i}: the reason does not say the target's side: {nj.Reason}");
            }
        }
        gains.Sort();
        Console.WriteLine($"F1 targets with a way: {nearAsks}, the same line with the rule on {nearSame}");
        Console.WriteLine($"F2 far: {farAsks} asks; on null {nulls}; old no gate {oldNone} → front {oldNoneFront}; front gate {front}, no front gate (old leg + facts) {noCloser}; old gate away from the target {oldBack} → front {oldBackFront} / none {oldBackNo}; straight gain of a front leg median {(gains.Count > 0 ? gains[gains.Count / 2] : 0):F1}, min {(gains.Count > 0 ? gains[0] : 0):F1}");
        Console.WriteLine($"F3 inside with no way: {inNoWay}; a leg to the known ground's end {inLeg}; the reason says the target's side {d4}");
        Console.WriteLine($"F4 tiles one batch read with the rule on: max {tilesMax} (bound {AIWindowLeg.MaxTiles}); time per 12-ask batch off {msOff / n:F2} ms, on {msOn / n:F2} ms (.NET, after warm-up order: off first)");
        if (front == 0 || noCloser == 0 || noCloser + front != farAsks - nulls) Fail("F2: no front gate at all, or counts disagree");
        Console.WriteLine($"EX front: {exFront}"); Console.WriteLine($"EX noCloser: {exNo}"); Console.WriteLine($"EX near: {exNear}"); Console.WriteLine($"EX reason: {exWhy}");
        Console.WriteLine(fails == 0 ? "FARLEG CHECKS OK" : $"FARLEG CHECKS FAILED {fails}");
        return fails;
    }
}
