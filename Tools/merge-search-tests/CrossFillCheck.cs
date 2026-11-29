// merge-search-tests `crossfill` (2026-11-24 물건너기 설계 6절 M7): the REAL AITunnel batch plans (ReadFact, CostOf, FillNext) on water /
// pit / lava bands, the fill caps injected as the game's capture would give them (PlanBatch.FillCapsFor). Built only when the tree has
// Core/AIFillCross.cs.
//   C1 no caps (the switch off) and caps with no fill item plan every ask the same line as no hook at all.
//   C2 with fill items: a plan's fill tiles are the route's Fill tiles in route order, never in walls; its cost is never more than the
//      plan with the fill tiles closed (noFill), and a plan that fills is cheaper than that one or the same.
//   C3 a band in a base's range, lava without a lava block, a pit with a bridge only: no fill tile.
//   C4 the bound: one batch reads ≤ (2R+1)² tiles.
// Counted per band (kind, width, way round, bag): asks with a way, fills, tiles read, time.
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

public static partial class CrossFillCheck
{
    static int fails;
    static partial void RetreatPocket();   // (crossfill2 F1·F2: C10, RetreatWayCheck.cs)
    static partial void MapWhyStale();   // (mapwhy: C11, MapWhyCheck.cs)
    static void Fail(string s) { fails++; if (fails <= 12) Console.WriteLine("[FAIL] " + s); }

    // a band of `kind` across x 5 .. 5+w-1 for |y| <= half (open past it: the way round), all seen; the target east of it
    static void Band(K kind, int w, int half)
    {
        Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>(); Sim.Gen = null;
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall) };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>(); Sim.Explosive = new HashSet<ObjectID>();
        Sim.ThrowAt = null; Sim.ThrowAlways = false; Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear();
        Sim.ViewRadius = 60f; Sim.EdgeActive = false; Sim.Effect = 0; Sim.Pos = new float3(0, 0, 0);
        for (int x = -10; x <= 30; x++)
            for (int y = -45; y <= 45; y++)
            {
                var c = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk };
                if (x >= 5 && x < 5 + w && Math.Abs(y) <= half) c.Kind = kind;
                if (y == 3 && x >= -3 && x <= 2) { c.Kind = K.Wall; c.Tileset = 1; }   // a few dirt walls, to see walls and fills apart
                Sim.Map[new int2(x, y)] = c;
            }
    }

    static FillCaps Caps(Func<int, int, bool> inBase, params FillItem[] items) { var c = new FillCaps { InBase = inBase }; c.Items.AddRange(items); return c; }
    // the walk's own plan (a body plan: its own batch and search, validated) with the caps hook set
    static AITunnel.PlanJob Body(int2 t, FillCaps caps)
    {
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => caps;
        var j = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, t);
        while (!j.Step(32)) { }
        AITunnel.PlanBatch.FillCapsFor = null;
        return j;
    }
    static string NoReason(string line) => System.Text.RegularExpressions.Regex.Replace(line, " reason '.*?' red ", " reason - red ");   // 검수 S3: the whole line but the reason
    static FillCaps BanCaps(Func<int, int, bool> banned, params FillItem[] items) { var c = new FillCaps { Banned = banned }; c.Items.AddRange(items); return c; }
    static readonly FillItem Dirt200 = new FillItem(1, 200, false, true, true, false), Dirt5 = new FillItem(1, 5, false, true, true, false), Bridge9 = new FillItem(3, 9, true, true, false, false), Lava3 = new FillItem(4, 3, false, false, false, true);

    static List<(string line, TunnelPlan plan, long cost, AITunnel.PlanJob job)> Plans(List<Program.Ask> asks, FillCaps caps, bool hook, bool noFill, out int tiles)
    {
        AITunnel.PlanBatch.FillCapsFor = hook ? (s, p, pos) => caps : (Func<Unity.Entities.World, Unity.Entities.Entity, float3, FillCaps>)null;
        var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
        while (!batch.StepCapture(32)) { }
        var res = new List<(string, TunnelPlan, long, AITunnel.PlanJob)>();
        for (int i = 0; i < asks.Count; i++)
        {
            var a = asks[i];
            var j = noFill ? new AITunnel.PlanJob(batch, a.T, -1, a.AllowEdge, a.Detour, false, false, a.WalkOnly, a.NoExplosive, null, null, true) : Program.Begin(batch, a);
            while (!j.Step(32)) { }
            res.Add((Program.Describe(j, a, i), j.Result, j.PathCost, j));
        }
        tiles = batch.CapturedTileCount;
        AITunnel.PlanBatch.FillCapsFor = null;
        return res;
    }

    public static int Run(int seed, int n)
    {
        fails = 0;
        var asks = new List<Program.Ask>
        {
            new Program.Ask { T = new int2(25, 0), Damage = -1 }, new Program.Ask { T = new int2(25, 10), Damage = -1, Detour = true },
            new Program.Ask { T = new int2(20, -5), Damage = -1, WalkOnly = true }, new Program.Ask { T = new int2(0, 6), Damage = -1 },
        };
        var kinds = new[] { K.Water, K.Pit, K.Lava };
        int bands = 0, filledPlans = 0, fillTiles = 0, maxTiles = 0; double msOff = 0, msOn = 0;
        string ex = null, exShort = null, exRound = null; int replaced = 0, shortFacts = 0, openFillOnly = 0;
        foreach (var kind in kinds)
            foreach (int w in new[] { 1, 3, 10 })
                foreach (int half in new[] { 6, 30, 60 })   // (60: across the whole map — no way round)
                {
                    Band(kind, w, half); bands++;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var none = Plans(asks, null, false, false, out _); msOff += sw.Elapsed.TotalMilliseconds;
                    var nullCaps = Plans(asks, null, true, false, out _);
                    var empty = Plans(asks, Caps(null), true, false, out _);
                    for (int i = 0; i < asks.Count; i++)
                        if (none[i].line != nullCaps[i].line || NoReason(none[i].line) != NoReason(empty[i].line)) Fail($"C1 {kind} w{w} h{half} ask {i}: no caps / no fill item differs from no hook");   // (crossfill2 C1 · 검수 S3: an empty bag with the switch on says more in its reason — the rest of the line the same)
                    var bags = new List<(string name, FillCaps caps)>
                    {
                        ("dirt200", Caps(null, Dirt200)), ("dirt5", Caps(null, Dirt5)), ("bridge9", Caps(null, Bridge9)), ("lava3", Caps(null, Lava3)),
                        ("dirt200-base", Caps((x, y) => x >= 4 && x <= 6 + w, Dirt200)),
                        ("dirt200-ban", BanCaps((x, y) => x >= 4 && x <= 6 + w, Dirt200)),   // 검수 I3 (다): the member's cells failed within 10 min
                    };
                    foreach (var (name, caps) in bags)
                    {
                        sw.Restart();
                        var on = Plans(asks, caps, true, false, out int tiles); msOn += sw.Elapsed.TotalMilliseconds;
                        var closed = Plans(asks, caps, true, true, out _);
                        maxTiles = Math.Max(maxTiles, tiles);
                        if (tiles > AIWindowLeg.MaxTiles) Fail($"C4 {kind} w{w} {name}: {tiles} tiles");
                        bool canKind = kind == K.Water ? name != "lava3" : kind == K.Pit ? name.StartsWith("dirt") : name == "lava3";
                        bool inBase = name.EndsWith("-base") || name.EndsWith("-ban");
                        for (int i = 0; i < asks.Count; i++)
                        {
                            var p = on[i].plan; var q = closed[i].plan;
                            if (p == null) { if (q != null) Fail($"C2 {kind} w{w} h{half} {name} ask {i}: fills closed has a way, fills open none"); if (on[i].job.Reason.Contains("메우려면 블록")) { shortFacts++; if (exShort == null) exShort = on[i].job.Reason; } continue; }
                            // C5 (X4, 3-3): a plan never fills more than the bag holds — else the plan with the fill tiles closed and its fact
                            if (!AIFillCross.Enough(caps.Items, p.FillsOf(FillKind.Water), p.FillsOf(FillKind.Pit), p.FillsOf(FillKind.Lava), out _)) Fail($"C5 {kind} w{w} {name} ask {i}: {p.fills.Count} fill tiles over the bag");
                            if (p.noFill) { replaced++; if (p.fillNote == "" || p.fills.Count > 0) Fail($"C5 {kind} w{w} {name} ask {i}: a noFill result without its fact"); if (exRound == null) exRound = p.fillNote; }
                            var onPath = new List<int2>();
                            foreach (var t in p.path) if (Sim.Map.TryGetValue(t, out var c) && (c.Kind == K.Water || c.Kind == K.Pit || c.Kind == K.Lava)) onPath.Add(t);
                            bool order = p.fills.Count == onPath.Count && p.fills.Select(f => f.p).SequenceEqual(onPath);
                            bool apart = !p.walls.Any(x => p.fills.Any(f => math.all(f.p == x.p)));
                            if (!order || !apart) Fail($"C2 {kind} w{w} h{half} {name} ask {i}: fills {p.fills.Count} vs route band tiles {onPath.Count} (order {order}, apart from walls {apart})");
                            if (q != null && on[i].cost > closed[i].cost) Fail($"C2 {kind} w{w} h{half} {name} ask {i}: cost {on[i].cost} > closed {closed[i].cost}");
                            if (p.fills.Count > 0 && q != null && on[i].cost > closed[i].cost) Fail("C2 fills dearer");
                            if (p.fills.Count > 0 && (!canKind || inBase || asks[i].WalkOnly)) Fail($"C3 {kind} w{w} {name} ask {i}: {p.fills.Count} fill tiles where none may be");
                            if (p.Open != (p.walls.Count == 0 && p.fills.Count == 0) || p.fills.Count > 0 && p.Open) Fail($"C6 {kind} w{w} {name} ask {i}: Open with fill tiles");   // 검수 I1
                            if (p.fills.Count == 0 && p.Open != (p.walls.Count == 0)) Fail("C6 Open without fills is not walls == 0");
                            if (p.fills.Count > 0 && p.walls.Count == 0) openFillOnly++;
                            if (q != null && q.fills.Count > 0) Fail($"C2 {kind} w{w} {name} ask {i}: a noFill plan with fills");
                            if (p.fills.Count > 0) { filledPlans++; fillTiles += p.fills.Count; if (ex == null) ex = $"{kind} w{w} h{half} {name} ask {i}: path {p.path.Count} fills {p.fills.Count} walls {p.walls.Count} cost {on[i].cost} (closed: {(q == null ? "none" : $"path {q.path.Count} cost {closed[i].cost}")})"; }
                        }
                    }
                }
        // C7 (crossfill2 C3): water over ground — off: walked over as before (its top is ground); on: no way through it, said in the reason
        {
            Band(K.WaterGround, 1, 60);
            var one = new List<Program.Ask> { new Program.Ask { T = new int2(25, 0), Damage = -1 } };
            var offP = Plans(one, null, false, false, out _); var onP = Plans(one, Caps(null, Dirt200), true, false, out _);
            bool offThrough = offP[0].plan != null && offP[0].plan.path.Any(t => t.x == 5);
            var onB = Body(new int2(25, 0), Caps(null, Dirt200));   // (재검수 N1: the walk's own plan says the tiles; a merged decision plan, no way only)
            bool onBlocked = onP[0].plan == null && onB.Result == null && onB.Reason.Contains("바닥 위 물");
            if (!offThrough || !onBlocked) Fail($"C7 water over ground: off through {offThrough}, on blocked + said {onBlocked} ('{onB.Reason}')");
            Console.WriteLine($"C7 water over ground: off walks over it {offThrough}; on: no way, the walk's reason '{onB.Reason}'");
        }
        // C8 (crossfill2 C5 · 검수 I3): a corridor tile out of view last seen blocked whose layers are open now — shut off and on (design S7); on, it is
        // noted once (TUNNEL-STALE, the stub's LogChangedBy key stale:<target>)
        {
            Band(K.Open, 0, 0);
            Sim.ViewRadius = 6f;
            for (int x = -10; x <= 30; x++) for (int y = -45; y <= 45; y++) if (y != 0) { var c = Sim.Map[new int2(x, y)]; c.Kind = K.Wall; c.Tileset = 9; Sim.Map[new int2(x, y)] = c; }   // (tileset 9: no wall data — no dig)
            var st = Sim.Map[new int2(20, 0)]; st.Map = AITravel.MapBlocked; Sim.Map[new int2(20, 0)] = st;
            var one = new List<Program.Ask> { new Program.Ask { T = new int2(28, 0), Damage = -1 } };
            var offP = Plans(one, null, false, false, out _); bool offNote = Sim.PlaceLog.Exists(s => s.StartsWith("stale:"));
            var onP = Plans(one, Caps(null, Dirt200), true, false, out _); bool decisionNote = Sim.PlaceLog.Exists(s => s.StartsWith("stale:"));   // (재검수 N1: a decision plan never notes)
            var bp = Body(new int2(28, 0), Caps(null, Dirt200)); bool onNote = Sim.PlaceLog.Exists(s => s.StartsWith("stale:28,0 => 1"));
            bool ok = offP[0].plan == null && onP[0].plan == null && bp.Result == null && !offNote && !decisionNote && onNote;
            if (!ok) Fail($"C8 stale: off {(offP[0].plan == null ? "none" : "a way")} note {offNote}, on {(onP[0].plan == null ? "none" : "a way")} note {onNote}");
            Console.WriteLine($"C8 a tile last seen blocked, open now (out of view): shut off and on; noted on {onNote}, off {offNote}");
        }
        // C9 (crossfill2 D1, 실기 2 P1:4498·6472): far leg NEW — with crossfill on the far-leg facts (BlockWords) split the C1·C3 facts out: water over
        // ground apart from the water not filled, a tile only remembered blocked out of view apart from the objects; crossfill off: the far-leg words as before
        {
            AITunnel.PlanBatch.FarLegNew = true;
            Band(K.WaterGround, 1, 60);
            var og = Body(new int2(25, 0), Caps(null, Dirt200));
            Band(K.Open, 0, 0); Sim.ViewRadius = 6f;
            for (int x = -10; x <= 30; x++) for (int y = -45; y <= 45; y++) if (y != 0) { var c = Sim.Map[new int2(x, y)]; c.Kind = K.Wall; c.Tileset = 9; Sim.Map[new int2(x, y)] = c; }
            var st2 = Sim.Map[new int2(20, 0)]; st2.Map = AITravel.MapBlocked; Sim.Map[new int2(20, 0)] = st2;
            var sb = Body(new int2(28, 0), Caps(null, Dirt200));
            var sbOff = Body(new int2(28, 0), null);
            AITunnel.PlanBatch.FarLegNew = false;
            bool ok9 = og.Result == null && System.Text.RegularExpressions.Regex.IsMatch(og.Reason, @"목표 쪽 바닥 위 물 [0-9]+칸\(지나갈 수 없고 메우면 벽이 섬\)") && !og.Reason.Contains("물·구덩이")
                && sb.Result == null && sb.Reason.Contains("목표 쪽 화면 밖에서 막힘으로 기억한 칸 1칸") && !sb.Reason.Contains("막힌 칸(물체")
                && sbOff.Result == null && sbOff.Reason.Contains("목표 쪽 막힌 칸(물체·문·닫은 벽) 1칸") && !sbOff.Reason.Contains("화면 밖");
            if (!ok9) Fail($"C9 far leg facts: '{og.Reason}' / '{sb.Reason}' / off '{sbOff.Reason}'");
            Console.WriteLine($"C9 far leg NEW: on '{og.Reason}' / '{sb.Reason}'; crossfill off '{sbOff.Reason}'");
        }
        RetreatPocket();   // C10 (crossfill2 F1·F2): RetreatWayCheck.cs, when the tree has TunnelPlan.ShutLeg
        MapWhyStale();   // C11 (mapwhy): MapWhyCheck.cs, when the tree has FillCaps.StaleWhy
        Console.WriteLine($"bands {bands} × bags 6 × asks {asks.Count}: plans that fill {filledPlans}, fill tiles {fillTiles}; tiles one batch read max {maxTiles} (bound {AIWindowLeg.MaxTiles}); time no hook {msOff:F1} ms, with caps {msOn:F1} ms (.NET)");
        Console.WriteLine($"C5 blocks short: the way round taken {replaced}, no way and the fact said {shortFacts}");
        Console.WriteLine($"C6 plans with fill tiles and no wall (no open walk: Open false) {openFillOnly}"); if (openFillOnly == 0) Fail("C6: no fill-only plan seen");
        Console.WriteLine($"EX {ex}"); Console.WriteLine($"EX round:{exRound}"); Console.WriteLine($"EX short: {exShort}");
        if (replaced == 0 || shortFacts == 0) Fail("C5: no blocks-short case seen");
        if (filledPlans == 0) Fail("no plan filled at all");
        if (TunnelPlan.NoFills.Count != 0) Fail("S10: the shared empty fills list was added to");   // 검수 S10
        Console.WriteLine(fails == 0 ? "CROSSFILL CHECKS OK" : $"CROSSFILL CHECKS FAILED {fails}");
        return fails;
    }

    // crossfill-alloc (재검수 N1, HEAD 결정): the switch on against off on the random scenarios — bytes per preparation batch (capture, the
    // plans merged as the decision builds them, the validation, the release) and the TUNNEL-STALE notes the walk's own plans (body plans) make
    public static int AllocOn(int seed, int n)
    {
        var caps = Caps(null, Dirt200);
        int filling = 0, waterTiles = 0;
        long Batch(List<Program.Ask> asks, bool on)
        {
            AITunnel.PlanBatch.FillCapsFor = on ? (s, p, pos) => caps : (Func<Unity.Entities.World, Unity.Entities.Entity, float3, FillCaps>)null;
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
            while (!batch.StepCapture(32)) { }
            foreach (var a in asks) { var j = Program.Begin(batch, a); j.RunUntilDone(); if (on && j.Result != null && j.Result.fills.Count > 0) filling++; }
            batch.BeginValidation(); while (!batch.StepValidation(32)) { }
            Program.ReleaseBatch(batch);
            long b1 = GC.GetAllocatedBytesForCurrentThread();
            AITunnel.PlanBatch.FillCapsFor = null;
            return b1 - b0;
        }
        var off = new List<long>(); var on = new List<long>(); int bodies = 0, notes = 0, staleTiles = 0;
        for (int s = 4; s < 4 + n; s++)
        {
            var r = new System.Random(seed * 7919 + s);
            Program.BuildMap(r, s, out var asks, out _, out _);
            Sim.ThrowAt = null;
            off.Add(Batch(asks, false)); on.Add(Batch(asks, true)); foreach (var kv in Sim.Map) if (kv.Value.Kind == K.Water) waterTiles++;
            Sim.PlaceLog.Clear();
            for (int i = 0; i < asks.Count && i < 4; i++) { if (asks[i].WalkOnly) continue; Body(asks[i].T, caps); bodies++; }
            notes += Sim.PlaceLog.Count(x => x.StartsWith("stale:"));
        }
        foreach (var kv in Sim.Map) if (kv.Value.Map == AITravel.MapBlocked) staleTiles++;
        long Med(List<long> v) { var l = v.OrderBy(x => x).ToList(); return l[l.Count / 2]; }
        Console.WriteLine($"CROSSFILL-ALLOC {n} scenarios: bytes per batch off median {Med(off)} B mean {(long)off.Average()} B; on median {Med(on)} B mean {(long)on.Average()} B (+{Med(on) - Med(off)} B median, +{(long)(on.Average() - off.Average())} B mean); water tiles in the maps {waterTiles}, plans that fill {filling}");
        Console.WriteLine($"CROSSFILL-LINES the walk's own plans {bodies}: TUNNEL-STALE notes {notes} (decision plans: none by rule); map tiles last seen blocked in the last map {staleTiles}");
        Console.WriteLine("CROSSFILL ALLOC DONE");
        return 0;
    }
}
