// HomeCheck (merge-search-tests `home`, 모드성능 S3 2026-11-24): the home distance map (Core/AIHomeMap.cs) on the retreat way's tile
// cost (AIHomeCost.cs) against the REAL walk-only plan the flight and the retreat used (AITunnel.Plan walkOnly: ReadFact, the
// batch's objects and doors, FindWithDetourJob) on the synthetic maps of this harness (walls of many kinds, roots, water,
// objects, breakable objects, door tiles with and without a door, remembered / unknown / blocked map cells).
//   H1 the cost readings, tile by tile: AIHomeCost.Live = the walk-only cost ReadFact gives from where the member stands (in
//      view and out of view); AIHomeCost.Map = ReadFact's cost with nothing in view
//   H2 the legs, nothing in view but the start: for random starts and retreat points, the map's way costs what the real plan's
//      way costs, reaches it exactly when the plan does; how often its first 31 tiles are the very same tiles, the flight's
//      "last leg" label and RetreatSkill's waypoint (path[29]) the same
//   H3 the same with a view (2~16 tiles) over a map the member observed (the walk map as AITravel.ObserveView writes it): the
//      leg checked with Live; where Live = Map on every tile in view the costs must be equal; the rest counted (a door tile seen
//      without its door costs 1 in view, 2 remembered; a door tile shut by another object waits)
//   H4 repairs: tiles change (a wall dug / placed, a door, the walk map's cell), TileChanged on each; after each round the
//      distances = a fresh build and the legs cost what the real plan costs
// Exit code = failures; the last line "HOME CHECKS OK".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Mathematics;
using Random = System.Random;

public static class HomeCheck
{
    static readonly MethodInfo FactMethod = typeof(AITunnel.PlanBatch).GetMethod("Fact", BindingFlags.NonPublic | BindingFlags.Instance);
    static int ReadFactWalk(AITunnel.PlanBatch b, int2 t)
    {
        object f = FactMethod.Invoke(b, new object[] { t });
        var ft = f.GetType();
        bool solid = (bool)ft.GetProperty("Solid").GetValue(f);
        int cost = (int)ft.GetField("Cost").GetValue(f);
        return solid ? -1 : cost;
    }
    static AITunnel.PlanBatch Batch(float3 pos)
    {
        var b = AITunnel.BeginBatch(Program.Server, Program.Player, pos);
        while (!b.StepCapture(32)) { }
        return b;
    }
    static int fails;
    static void Fail(string s) { fails++; if (fails <= 12) Console.WriteLine("[FAIL] " + s); }
    static AIHomeMap Build(int2 src)
    {
        var m = new AIHomeMap((x, y) => AIHomeCost.Map(new int2(x, y)));
        m.Begin((src.x, src.y));
        while (!m.Step(4096)) { }
        return m;
    }
    static int Sum(IEnumerable<int2> path, Func<int2, int> cost) { int s = 0; foreach (var t in path) s += cost(t); return s; }
    // the cells as this member's walk map would hold them after seeing them all (AITravel.ObserveView): walkable and no object
    // but an own door → walk, else blocked
    static void Observed()
    {
        foreach (var k in Sim.Map.Keys.ToList())
        {
            var c = Sim.Map[k];
            c.Map = AITravel.MapWalk;
            Sim.Map[k] = Sim.Observe(c);
        }
    }
    // most cells walked (the random map states leave few ways): 9 in 10 cells MapWalk, the rest as drawn
    static void Walked(Random r) { foreach (var k in Sim.Map.Keys.ToList()) { var c = Sim.Map[k]; if (r.NextDouble() < 0.9) c.Map = AITravel.MapWalk; Sim.Map[k] = c; } }
    static TunnelPlan OldPlan(int2 start, int2 target, out string why)
    {
        Sim.Pos = new float3(start.x, 0, start.y);
        return AITunnel.Plan(Program.Server, Program.Player, target, out why, -1, false, walkOnly: true);
    }

    public static int Run(int seed, int n)
    {
        fails = 0;
        var cells = new List<int2>();
        // ---------------------------------------------------------------- H1 the cost readings
        int tiles = 0, liveDiff = 0, mapDiff = 0, oovTileReads = 0;
        for (int s = 4; s < n + 4; s++)
        {
            Program.BuildMap(new Random(seed * 7919 + s), s, out _, out _, out _); Sim.ThrowAt = null;
            var tr = new AITileReader(Program.Server);
            var blocked = AIObjects.BlockedInView(Program.Server, Program.Player, out _);
            var b = Batch(Sim.Pos);
            var keep = Sim.Pos; var far = new float3(1e6f, 0, 1e6f);
            var b2 = Batch(far);
            var ts = Sim.Map.Keys.ToList(); var mn = ts.Aggregate((a, c) => math.min(a, c)); ts.Add(mn - 1); ts.Add(new int2(mn.x - 3, mn.y));   // and two tiles off the map
            foreach (var t in ts)
            {
                tiles++;
                int live = AIHomeCost.Live(Program.Server, tr, t, keep, blocked), real = ReadFactWalk(b, t);
                if (live != real) { liveDiff++; if (liveDiff <= 3) Fail($"H1 scenario {s} tile ({t.x},{t.y}) {Sim.Map.GetValueOrDefault(t).Kind}: Live {live}, ReadFact {real}"); }
                int reads0 = Sim.TileReads;
                int map = AIHomeCost.Map(t), real2 = ReadFactWalk(b2, t);
                oovTileReads += Sim.TileReads - reads0;
                if (map != real2) { mapDiff++; if (mapDiff <= 3) Fail($"H1 scenario {s} tile ({t.x},{t.y}): Map {map}, ReadFact out of view {real2}"); }
            }
            Sim.Pos = keep;
        }
        if (oovTileReads != 0) Fail($"H1 out-of-view tr.Read expected 0, got {oovTileReads}");
        Console.WriteLine($"H1 cost readings: {tiles} tiles of {n} maps — Live = ReadFact from the stand ({liveDiff} differ), Map = ReadFact with nothing in view ({mapDiff} differ), out-of-view tr.Read {oovTileReads}");
        // H1b: WaterOverGround, Pit, Lava, legacy unknown-tileset Wall/Root, and host-door priority — consistent across Live/Map/ReadFact (with and without FillCaps) and 0 false validation cancels
        {
            Sim.Map = new Dictionary<int2, SimCell>();
            Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
            Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 20, 0, ObjectID.DirtWall) };
            Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 20, 0, ObjectID.BigRoot) };
            Sim.HostDoors = new HashSet<int2> { new int2(7, 0), new int2(8, 0) };
            Sim.ThrowAt = null; Sim.ViewRadius = 20f; Sim.Pos = new float3(0, 0, 0);
            Sim.Map[new int2(0, 0)] = Sim.Observe(new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk });
            Sim.Map[new int2(1, 0)] = Sim.Observe(new SimCell { Kind = K.WaterGround, Mem = true, Map = AITravel.MapWalk });
            Sim.Map[new int2(2, 0)] = Sim.Observe(new SimCell { Kind = K.Pit, Mem = true, Map = AITravel.MapWalk });
            Sim.Map[new int2(3, 0)] = Sim.Observe(new SimCell { Kind = K.Lava, Mem = true, Map = AITravel.MapWalk });
            Sim.Map[new int2(4, 0)] = new SimCell { Kind = K.Wall, Tileset = 1, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Wall, HasMemTileset = false, MemTilesetUnknown = true };
            Sim.Map[new int2(5, 0)] = new SimCell { Kind = K.Root, Tileset = 1, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Root, HasMemTileset = false, MemTilesetUnknown = true };
            Sim.Map[new int2(6, 0)] = Sim.Observe(new SimCell { Kind = K.Water, Mem = true, Map = AITravel.MapWalk });
            Sim.Map[new int2(7, 0)] = Sim.Observe(new SimCell { Kind = K.Obj, Mem = true, Map = AITravel.MapWalk, DoorThere = true, DoorBlocked = true });
            Sim.Map[new int2(8, 0)] = Sim.Observe(new SimCell { Kind = K.Wall, Tileset = 1, Mem = true, Map = AITravel.MapWalk });
            var tr = new AITileReader(Program.Server);
            var blocked = AIObjects.BlockedInView(Program.Server, Program.Player, out _);
            var caps = new FillCaps();
            caps.Items.Add(new FillItem(1, 50, false, true, true, false));
            caps.Items.Add(new FillItem(4, 50, false, false, false, true));
            try
            {
                var bNull = Batch(Sim.Pos);
                var bFarNull = Batch(new float3(1e6f, 0, 1e6f));
                AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => caps;
                var bCaps = Batch(Sim.Pos);
                var bFarCaps = Batch(new float3(1e6f, 0, 1e6f));
                int h1bDiff = 0, h1bOovReads = 0;
                foreach (var t in Sim.Map.Keys)
                {
                    int live = AIHomeCost.Live(Program.Server, tr, t, Sim.Pos, blocked);
                    int rfNull = ReadFactWalk(bNull, t), rfCaps = ReadFactWalk(bCaps, t);
                    if (live != rfNull || live != rfCaps) { h1bDiff++; Fail($"H1b in-view ({t.x},{t.y}) {Sim.Map[t].Kind}: Live {live}, rfNull {rfNull}, rfCaps {rfCaps}"); }
                    int r0 = Sim.TileReads;
                    int map = AIHomeCost.Map(t), rfFarNull = ReadFactWalk(bFarNull, t), rfFarCaps = ReadFactWalk(bFarCaps, t);
                    h1bOovReads += Sim.TileReads - r0;
                    if (map != rfFarNull || map != rfFarCaps) { h1bDiff++; Fail($"H1b oov ({t.x},{t.y}) {Sim.Map[t].Kind}: Map {map}, rfFarNull {rfFarNull}, rfFarCaps {rfFarCaps}"); }
                }
                bool specialOk = AIHomeCost.Map(new int2(1, 0)) < 0 && AIHomeCost.Map(new int2(2, 0)) < 0 && AIHomeCost.Map(new int2(3, 0)) < 0
                    && AIHomeCost.Map(new int2(4, 0)) < 0 && AIHomeCost.Map(new int2(5, 0)) < 0
                    && AIHomeCost.Map(new int2(7, 0)) == 2 && AIHomeCost.Map(new int2(8, 0)) < 0;
                int vr0 = Sim.TileReads;
                bFarNull.BeginValidation();
                while (!bFarNull.StepValidation(32)) { }
                h1bOovReads += Sim.TileReads - vr0;
                if (!specialOk || bFarNull.Changed || h1bOovReads != 0 || h1bDiff != 0)
                    Fail($"H1b special terrains: specialOk={specialOk}, valChanged={bFarNull.Changed}, oovReads={h1bOovReads}, diff={h1bDiff}");
                Program.ReleaseBatch(bNull); Program.ReleaseBatch(bFarNull); Program.ReleaseBatch(bCaps); Program.ReleaseBatch(bFarCaps);
            }
            finally { AITunnel.PlanBatch.FillCapsFor = null; Sim.HostDoors.Clear(); }
        }
        // ---------------------------------------------------------------- H2 the legs, nothing in view
        int asks = 0, reachDiff = 0, costDiff = 0, ready = 0, same31 = 0, labelDiff = 0, wpSame = 0, unreach = 0, invalid = 0;
        var whys = new Dictionary<string, int>();
        for (int s = 4; s < n + 4; s++)
        {
            var r = new Random(seed * 7919 + s);
            Program.BuildMap(r, s, out _, out _, out _); Sim.ThrowAt = null; Sim.ViewRadius = 0.01f;
            Walked(r);
            cells = Sim.Map.Keys.ToList();
            var target = cells[r.Next(cells.Count)];
            var m = Build(target);
            for (int k = 0; k < 12; k++)
            {
                var start = cells[r.Next(cells.Count)];
                if (math.all(start == target)) continue;
                asks++;
                var plan = OldPlan(start, target, out string why);
                var way = new List<(int x, int y)>();
                var a = m.Leg((start.x, start.y), 31, way, out int total, out bool reached);
                bool oldOk = plan != null && plan.walls.Count == 0 && plan.path.Count > 0;
                if (oldOk != (a == AIHomeMap.Answer.Ready)) { reachDiff++; Fail($"H2 scenario {s} ({start.x},{start.y})->({target.x},{target.y}): plan {(oldOk ? "way" : "none '" + why + "'")}, map {a}"); continue; }
                if (!oldOk) { unreach++; whys[why] = whys.GetValueOrDefault(why) + 1; if (a != AIHomeMap.Answer.Unreachable) reachDiff++; continue; }
                ready++;
                int oldCost = Sum(plan.path, t => AIHomeCost.Map(t));
                if (oldCost != total) { costDiff++; Fail($"H2 scenario {s}: plan cost {oldCost}, map {total}"); }
                // the leg: adjacent open tiles from the start
                var prev = (start.x, start.y);
                foreach (var t in way) { if (Math.Abs(t.x - prev.Item1) + Math.Abs(t.y - prev.Item2) != 1 || AIHomeCost.Map(new int2(t.x, t.y)) < 0) { invalid++; break; } prev = t; }
                var p31 = plan.path.Take(31).Select(t => (t.x, t.y)).ToList();
                if (way.SequenceEqual(p31)) same31++;
                if ((plan.path.Count > 30) != (way.Count > 30)) labelDiff++;
                var oldWp = plan.path.Count > 30 ? plan.path[29] : target;
                var newWp = way.Count > 30 ? new int2(way[29].x, way[29].y) : target;
                if (math.all(oldWp == newWp)) wpSame++;
            }
        }
        if (invalid > 0) Fail($"H2: {invalid} legs not adjacent open tiles");
        Console.WriteLine($"H2 legs (nothing in view): {asks} asks, {ready} with a way: cost equal ({costDiff} differ), reachability equal ({reachDiff} differ), {unreach} without a way ({string.Join("; ", whys.Select(kv => $"'{kv.Key}' {kv.Value}"))}); the very same first 31 tiles {same31}/{ready}, last-leg label differs {labelDiff}, RetreatSkill waypoint the same {wpSame}/{ready}");
        // ---------------------------------------------------------------- H3 with a view
        int vAsks = 0, vReady = 0, vEqual = 0, vCheaperOld = 0, vWait = 0, vConsistent = 0, vBad = 0, vNone = 0;
        for (int s = 4; s < n + 4; s++)
        {
            var r = new Random(seed * 7919 + s + 77);
            Program.BuildMap(r, s, out _, out _, out _); Sim.ThrowAt = null; Observed();
            Sim.ViewRadius = (float)(2 + r.NextDouble() * 14);
            cells = Sim.Map.Keys.ToList();
            var target = cells[r.Next(cells.Count)];
            var tr = new AITileReader(Program.Server);
            var m = Build(target);
            for (int k = 0; k < 8; k++)
            {
                var start = cells[r.Next(cells.Count)];
                if (math.all(start == target)) continue;
                vAsks++;
                var plan = OldPlan(start, target, out _);
                var pos = Sim.Pos;
                var blocked = AIObjects.BlockedInView(Program.Server, Program.Player, out _);
                bool consistent = cells.All(t => !AIVision.CanSee(pos, t) || AIHomeCost.Live(Program.Server, tr, t, pos, blocked) == AIHomeCost.Map(t));
                if (consistent) vConsistent++;
                Func<int2, int> live = t => AIHomeCost.Live(Program.Server, tr, t, pos, blocked);
                var way = new List<(int x, int y)>();
                var a = m.Leg((start.x, start.y), 31, way, out int total, out _);
                bool shut = a == AIHomeMap.Answer.Ready && way.Any(t => live(new int2(t.x, t.y)) < 0);
                bool oldOk = plan != null && plan.path.Count > 0;
                if (shut) { vWait++; if (consistent) { vBad++; Fail($"H3 scenario {s}: a leg tile shut in a consistent view"); } continue; }
                if (a != AIHomeMap.Answer.Ready || !oldOk)
                {
                    if (consistent && oldOk != (a == AIHomeMap.Answer.Ready)) { vBad++; Fail($"H3 scenario {s}: reach differs in a consistent view (plan {oldOk}, map {a})"); }
                    if (!oldOk && a != AIHomeMap.Answer.Ready) vNone++;
                    else if (oldOk) vCheaperOld++;   // (an in-view door the map holds closed: the old plan found a way)
                    continue;
                }
                vReady++;
                int oldCost = Sum(plan.path, live);
                if (oldCost == total) vEqual++;
                else if (oldCost < total) { vCheaperOld++; if (consistent) { vBad++; Fail($"H3 scenario {s}: cost {oldCost} vs {total} in a consistent view"); } }
                else { vBad++; Fail($"H3 scenario {s}: the map's way {total} is cheaper than the real plan's {oldCost}"); }
            }
        }
        Console.WriteLine($"H3 legs with a view (observed map): {vAsks} asks, consistent views {vConsistent} (all equal there: {vBad} wrong); ready {vReady}, equal cost {vEqual}, the old plan cheaper or only it found a way {vCheaperOld} (a door tile seen without its door: 1 in view, 2 remembered), a leg tile shut now → wait {vWait}, no way either {vNone}");
        // ---------------------------------------------------------------- H4 repairs on the synthetic world
        int rounds = 0, changed = 0, rBad = 0, rAsks = 0;
        for (int s = 4; s < Math.Min(n, 120) + 4; s++)
        {
            var r = new Random(seed * 7919 + s + 991);
            Program.BuildMap(r, s, out _, out _, out _); Sim.ThrowAt = null; Sim.ViewRadius = 0.01f;
            Walked(r);
            cells = Sim.Map.Keys.ToList();
            var target = cells[r.Next(cells.Count)];
            var m = Build(target);
            for (int round = 0; round < 12; round++)
            {
                rounds++;
                int cn = 1 + r.Next(4);
                for (int j = 0; j < cn; j++)
                {
                    var t = r.Next(10) == 0 ? target : cells[r.Next(cells.Count)];
                    var c = Sim.Map[t];
                    switch (r.Next(5))
                    {
                        case 0: c.Kind = c.Kind == K.Wall ? K.Open : K.Wall; c.Tileset = 1; c.Map = AITravel.MapWalk; c = Sim.Observe(c); break;   // dug / placed (observed)
                        case 1: c.Kind = c.Kind == K.Door ? K.Open : K.Door; break;                  // a door placed / taken
                        case 2: c.Map = c.Map == AITravel.MapWalk ? AITravel.MapBlocked : AITravel.MapWalk; c.OverGround = false; break;   // the walk map's cell
                        case 3: c.Map = c.Map == AITravel.MapUnknown ? AITravel.MapWalk : AITravel.MapUnknown; c.Mem = !c.Mem; c.OverGround = false; break;
                        default: c.Kind = K.Open; c.Map = AITravel.MapWalk; c.OverGround = false; break;
                    }
                    Sim.Map[t] = c;
                    if (m.TileChanged(t.x, t.y)) changed++;
                }
                while (!m.Step(37)) { }
                var fresh = Build(target);
                foreach (var t in cells) if (fresh.DistAt(t.x, t.y) != m.DistAt(t.x, t.y)) { rBad++; Fail($"H4 scenario {s} round {round}: ({t.x},{t.y}) repaired {m.DistAt(t.x, t.y)}, fresh {fresh.DistAt(t.x, t.y)}"); break; }
                for (int k = 0; k < 3; k++)
                {
                    var start = cells[r.Next(cells.Count)];
                    if (math.all(start == target)) continue;
                    rAsks++;
                    var plan = OldPlan(start, target, out _);
                    var a = m.Leg((start.x, start.y), 31, null, out int total, out _);
                    bool oldOk = plan != null && plan.path.Count > 0;
                    if (oldOk != (a == AIHomeMap.Answer.Ready) || oldOk && Sum(plan.path, t => AIHomeCost.Map(t)) != total) { rBad++; Fail($"H4 scenario {s} round {round}: the real plan and the repaired map differ"); }
                }
            }
        }
        Console.WriteLine($"H4 repairs: {rounds} rounds, {changed} cost changes, after each the distances = a fresh build and {rAsks} legs = the real plan ({rBad} wrong)");
        if (tiles < 10000 || ready < 300 || vConsistent < 50) Fail($"too few cases (tiles {tiles}, ready {ready}, consistent {vConsistent})");
        Console.WriteLine(fails == 0 ? "HOME CHECKS OK" : $"HOME CHECKS FAILED ({fails})");
        return fails;
    }
}

// merge-search-tests `homebench` (모드성능 S3): on a 320x320 known cave (12% walls, door tiles 1%), a retreat point at one corner
// and a member 150~250 tiles away: the old whole walk-only plan to the point, the home map's whole build, the work until the
// member's tile is final, and one leg ask (31 tiles) — times on this runtime (.NET, not the game's Mono: a ratio, not the frame)
public static class HomeBench
{
    public static int Run()
    {
        var r = new Random(3);
        Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall) };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>(); Sim.ThrowAt = null; Sim.EdgeActive = false; Sim.ViewRadius = 0.01f;
        int n = 320;
        for (int x = 0; x < n; x++) for (int y = 0; y < n; y++)
        {
            double p = r.NextDouble();
            Sim.Map[new int2(x, y)] = Sim.Observe(new SimCell { Kind = p < 0.12 ? K.Wall : p < 0.13 ? K.Door : K.Open, Tileset = 1, Mem = true, Map = p < 0.12 ? AITravel.MapBlocked : AITravel.MapWalk });
        }
        var rp = new int2(2, 2); var c0 = Sim.Map[rp]; c0.Kind = K.Open; c0.Map = AITravel.MapWalk; Sim.Map[rp] = c0;
        foreach (var d in new[] { 150, 200, 250 })
        {
            var me = new int2(2 + d * 7 / 10, 2 + d * 7 / 10); var cm = Sim.Map[me]; cm.Kind = K.Open; cm.Map = AITravel.MapWalk; Sim.Map[me] = cm;
            Sim.Pos = new float3(me.x, 0, me.y);
            double old = double.MaxValue, build = double.MaxValue, ask = double.MaxValue; long popsFinal = 0, popsAll = 0; int tiles = 0, oldLen = -1;
            for (int rep = 0; rep < 5; rep++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var plan = AITunnel.Plan(Program.Server, Program.Player, rp, out _, -1, false, walkOnly: true);
                old = Math.Min(old, sw.Elapsed.TotalMilliseconds); oldLen = plan?.path.Count ?? -1;
                var m = new AIHomeMap((x, y) => AIHomeCost.Map(new int2(x, y)));
                sw.Restart(); m.Begin((rp.x, rp.y));
                long pf = -1;
                while (!m.Step(64)) { if (pf < 0 && m.Leg((me.x, me.y), 1, null, out _, out _) == AIHomeMap.Answer.Ready) pf = m.Pops; }
                build = Math.Min(build, sw.Elapsed.TotalMilliseconds); popsFinal = pf < 0 ? m.Pops : pf; popsAll = m.Pops; tiles = m.Tiles;
                var way = new List<(int x, int y)>();
                sw.Restart(); for (int k = 0; k < 100; k++) m.Leg((me.x, me.y), 31, way, out _, out _);
                ask = Math.Min(ask, sw.Elapsed.TotalMilliseconds / 100);
            }
            Console.WriteLine($"HOMEBENCH d={d}: old whole walk-only plan {old:F2} ms ({oldLen} tiles); home map build {build:F2} ms ({tiles} tiles, {popsAll} units; the member final after {popsFinal} units = {100.0 * popsFinal / popsAll:F0}%); one leg ask {ask * 1000:F1} us");
        }
        return 0;
    }
}
