// merge-search-tests `crossfill` C11 (mapwhy, 2026-11-25 막힘까닭 설계 6-2; 사용자 결정 Q1·Q2 (나)) — built only when the tree has Core/AIMapWhy.cs and
// FillCaps.StaleWhy (MergeSearchTests.csproj; an older tree, e.g. the old commit of a compare, builds CrossFillCheck without it).
// The REAL AITunnel plans (ReadFact's stale branch, CostOf, the walk-only cost, FillNext's stale-open tiles, the validation, NoteStale):
//   C11a off (StaleWhy false, the reason Water): as C8 — shut, the TUNNEL-STALE line without why= / open=
//   C11b on, the reason one that opens (water, pit, lava, wall, big root, critters): a way through the tile, staleOpen 1, its cost the open walk's + 3
//        (StaleCost = FillCost), Open false; the walk's own (validated) plan too
//   C11c on, walk only: no way through it (검수 I2)
//   C11d on, the reason an object, another layer or Unknown (an old memory): shut, the walk's TUNNEL-STALE line says why= and open=0
//   C11e on, a base covers the tile: shut
//   C11f the live C5 shape: a water band 3 wide seen before, past it k columns remembered blocked (water then) and ground now, a way round 32 longer:
//        on — straight across (fills 3, stale-open k) for k 1 and 7; off — round
//   C11h 검수 중요 1 (the pickup option, TunnelPlan.OpenOrStale / StaleWalkWords as AIBrain.Candidates.Gather asks them): a dig plan whose only obstacle
//        is a stale-open tile is neither an open way nor a dig — with a longer open way round, the option takes that walk-only plan (Open, no stale
//        tile: the off answer's path); with none, the words say no open way is known and the walk looks at the tile (never "벽 0개 뚫고"); off: as before
//   C11g the blocks short (a bag of 2 for a band of 3): the fill way closed, round with the fact; the plan with fills closed (noFill) still opens a
//        stale tile (its layers are ground: no block needed)
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

public static partial class CrossFillCheck
{
    static partial void MapWhyStale()
    {
        // C8's corridor: y 0 open, every other tile a wall with no data (shut); (20,0) remembered blocked with a reason, ground now; seen from (0,0) radius 6
        void Corridor(byte why)
        {
            Band(K.Open, 0, 0);
            Sim.ViewRadius = 6f; Sim.PlaceLines.Clear();
            for (int x = -10; x <= 30; x++) for (int y = -45; y <= 45; y++) if (y != 0) { var c = Sim.Map[new int2(x, y)]; c.Kind = K.Wall; c.Tileset = 9; Sim.Map[new int2(x, y)] = c; }
            var st = Sim.Map[new int2(20, 0)]; st.Map = AITravel.MapBlocked; st.Why = why; Sim.Map[new int2(20, 0)] = st;
        }
        FillCaps On(Func<int, int, bool> inBase = null, FillItem? item = null) { var c = Caps(inBase, item ?? Dirt200); c.StaleWhy = true; return c; }
        var t = new int2(28, 0);
        var one = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1 } };
        var walkOnly = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1, WalkOnly = true } };
        string LastLine() => Sim.PlaceLines.Count == 0 ? "" : Sim.PlaceLines[Sim.PlaceLines.Count - 1];

        // the open walk's cost (the tile remembered walkable) — the stale-open way is this + 3
        Corridor(AIMapWhy.Unknown);
        { var st = Sim.Map[new int2(20, 0)]; st.Map = AITravel.MapWalk; Sim.Map[new int2(20, 0)] = st; }
        long walkCost = Plans(one, On(), true, false, out _)[0].cost;

        // C11a off
        {
            Corridor(AIMapWhy.Water);
            var offCaps = Caps(null, Dirt200);   // StaleWhy false: the switch off (crossfill on)
            var p = Plans(one, offCaps, true, false, out _);
            var b = Body(t, offCaps); string line = LastLine();
            bool ok = p[0].plan == null && b.Result == null && line.Contains("stale=1 at=(20,0):top=ground/0 (out of view") && !line.Contains("why=") && !line.Contains("open=");
            if (!ok) Fail($"C11a off: decision {(p[0].plan == null ? "none" : "a way")}, body {(b.Result == null ? "none" : "a way")}, line '{line}'");
            Console.WriteLine($"C11a mapwhy off (reason water): shut as C8; the line '{line}'");
        }
        // C11b on — every reason that opens
        var opens = new[] { AIMapWhy.Water, AIMapWhy.Pit, AIMapWhy.Lava, AIMapWhy.Wall, AIMapWhy.Root, AIMapWhy.Critter };
        var shuts = new[] { AIMapWhy.Object, AIMapWhy.Other, AIMapWhy.Unknown };
        string exB = null;
        foreach (var why in opens)
        {
            Corridor(why);
            var p = Plans(one, On(), true, false, out _);
            var plan = p[0].plan;
            var b = Body(t, On());
            bool ok = plan != null && plan.path.Any(q => math.all(q == new int2(20, 0))) && plan.staleOpen == 1 && math.all(plan.StaleTiles[0] == new int2(20, 0)) && !plan.Open
                && plan.walls.Count == 0 && plan.fills.Count == 0 && p[0].cost == walkCost + (AIFillCross.StaleCost - 1)
                && b.Result != null && b.Result.staleOpen == 1 && !b.Result.Open;
            if (!ok) Fail($"C11b on why={AIMapWhy.Letter(why)}: {(plan == null ? "none" : $"path {plan.path.Count} stale {plan.staleOpen} open {plan.Open} cost {p[0].cost} (walk {walkCost})")}, body {(b.Result == null ? $"none '{b.Reason}'" : $"stale {b.Result.staleOpen}")}");
            if (exB == null && plan != null) exB = $"why={AIMapWhy.Letter(why)}: path {plan.path.Count}, stale-open {plan.staleOpen}, cost {p[0].cost} = walk {walkCost} + {p[0].cost - walkCost}, Open {plan.Open}";
            // C11c walk only
            var w = Plans(walkOnly, On(), true, false, out _);
            if (w[0].plan != null) Fail($"C11c walk only why={AIMapWhy.Letter(why)}: a way through the stale-open tile");
        }
        Console.WriteLine($"C11b mapwhy on, reasons {string.Join("", opens.Select(AIMapWhy.Letter))} open (the walk's own validated plan too): {exB}; C11c walk only: no way");
        // C11c′ (검수 사소 1): a walk-only body plan keeps the stale-open tile shut and says it so (stale=1 open=0), not as an object
        {
            Corridor(AIMapWhy.Water);
            var caps = On();
            AITunnel.PlanBatch.FillCapsFor = (s, pl, pos) => caps;
            var j = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, t, walkOnly: true);
            while (!j.Step(32)) { }
            AITunnel.PlanBatch.FillCapsFor = null;
            string line = LastLine();
            if (j.Result != null || !line.Contains("stale=1 open=0 at=(20,0):top=ground/0 why=W")) Fail($"C11c′ walk-only body: {(j.Result == null ? "none" : "a way")}, line '{line}'");
            Console.WriteLine($"C11c′ walk-only body plan: '{line}'");
        }
        // C11d on — the reasons that stay shut, said
        var lines = new List<string>();
        foreach (var why in shuts)
        {
            Corridor(why);
            var p = Plans(one, On(), true, false, out _);
            var b = Body(t, On()); string line = LastLine();
            bool ok = p[0].plan == null && b.Result == null && line.Contains($"stale=1 open=0 at=(20,0):top=ground/0 why={AIMapWhy.Letter(why)} (out of view");
            if (!ok) Fail($"C11d on why={AIMapWhy.Letter(why)}: decision {(p[0].plan == null ? "none" : "a way")}, body {(b.Result == null ? "none" : "a way")}, line '{line}'");
            lines.Add(line);
        }
        Console.WriteLine($"C11d mapwhy on, reasons {string.Join("", shuts.Select(AIMapWhy.Letter))} shut: '{lines[0]}'");
        // C11e on — a base covers the tile
        {
            Corridor(AIMapWhy.Water);
            var p = Plans(one, On((x, y) => x == 20 && y == 0), true, false, out _);
            if (p[0].plan != null) Fail("C11e base: a way through a stale tile in a base");
            Console.WriteLine($"C11e mapwhy on, the tile in a base: {(p[0].plan == null ? "shut" : "a way")}");
        }
        // C11f · C11g the live C5 shape
        void C5(int k, bool band = true)
        {
            Sim.Map = new Dictionary<int2, SimCell>(); Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>(); Sim.Gen = null;
            Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)> { [1] = (true, 10, 0, ObjectID.DirtWall) };
            Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>(); Sim.Explosive = new HashSet<ObjectID>();
            Sim.ThrowAt = null; Sim.ThrowAlways = false; Sim.Reads.Clear(); Sim.EdgeAsks.Clear(); Sim.PlaceLog.Clear(); Sim.PlaceLines.Clear();
            Sim.ViewRadius = 6f; Sim.EdgeActive = false; Sim.Effect = 0; Sim.Pos = new float3(0, 0, 0);
            for (int x = -5; x <= 45; x++)
                for (int y = -25; y <= 25; y++)
                {
                    var c = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk };
                    if (Math.Abs(y) <= 15 && band && x >= 12 && x <= 14) { c.Kind = K.Water; c.Map = AITravel.MapBlocked; c.Why = AIMapWhy.Water; }   // the band, seen before (out of view now)
                    if (Math.Abs(y) <= 15 && x >= 15 && x < 15 + k) { c.Map = AITravel.MapBlocked; c.Why = AIMapWhy.Water; }   // past it: water then, ground now
                    if (Math.Abs(y) == 25 || x == -5 || x == 45) { c.Kind = K.Wall; c.Tileset = 9; }
                    Sim.Map[new int2(x, y)] = c;
                }
        }
        var c5 = new List<Program.Ask> { new Program.Ask { T = new int2(38, 0), Damage = -1 } };
        var exF = new List<string>();
        foreach (int k in new[] { 1, 7 })
        {
            C5(k);
            var on = Plans(c5, On(), true, false, out _)[0];
            var off = Plans(c5, Caps(null, Dirt200), true, false, out _)[0];
            bool okOn = on.plan != null && on.plan.fills.Count == 3 && on.plan.staleOpen == k && on.plan.walls.Count == 0;
            bool okOff = off.plan != null && off.plan.fills.Count == 0 && off.plan.staleOpen == 0 && off.plan.path.Count > on.plan?.path.Count;
            if (!okOn || !okOff) Fail($"C11f C5 k={k}: on {(on.plan == null ? "none" : $"path {on.plan.path.Count} fills {on.plan.fills.Count} stale {on.plan.staleOpen} cost {on.cost}")}, off {(off.plan == null ? "none" : $"path {off.plan.path.Count} fills {off.plan.fills.Count} cost {off.cost}")}");
            exF.Add($"k={k}: on path {on.plan?.path.Count} (fills {on.plan?.fills.Count}, stale-open {on.plan?.staleOpen}, cost {on.cost}) / off round path {off.plan?.path.Count} (cost {off.cost})");
        }
        Console.WriteLine($"C11f C5 shape: {string.Join("; ", exF)}");
        {
            C5(1);
            var two = new FillItem(1, 2, false, true, true, false);
            var g = Plans(c5, On(null, two), true, false, out _)[0];
            bool okG = g.plan != null && g.plan.noFill && g.plan.fills.Count == 0 && g.plan.staleOpen == 0 && g.plan.fillNote.Contains("모자라");
            C5(1, band: false);
            var nf = Plans(c5, On(), true, true, out _)[0];   // the plan with fills closed (noFill): the stale tile still opens
            bool okNf = nf.plan != null && nf.plan.staleOpen == 1;
            if (!okG || !okNf) Fail($"C11g blocks short: {(g.plan == null ? "none" : $"noFill {g.plan.noFill} fills {g.plan.fills.Count} stale {g.plan.staleOpen} note '{g.plan.fillNote}'")}; noFill over a stale tile {(nf.plan == null ? "none" : $"stale {nf.plan.staleOpen}")}");
            Console.WriteLine($"C11g blocks short: round, '{g.plan?.fillNote}'; a noFill plan over a stale tile: stale-open {nf.plan?.staleOpen}");
        }
        // C11h the pickup option's way
        {
            var pair = new List<Program.Ask> { new Program.Ask { T = t, Damage = -1 }, new Program.Ask { T = t, Damage = -1, WalkOnly = true } };
            void Round(bool round)
            {
                Corridor(AIMapWhy.Water);
                if (!round) return;
                for (int x = 18; x <= 22; x++) for (int y = 1; y <= 2; y++) if (y == 2 || x == 18 || x == 22) { var c = Sim.Map[new int2(x, y)]; c.Kind = K.Open; Sim.Map[new int2(x, y)] = c; }   // a way round (y 2), 4 tiles longer
            }
            Round(true);
            var on = Plans(pair, On(), true, false, out _);
            var way = TunnelPlan.OpenOrStale(on[0].plan, () => on[1].plan);
            var off = Plans(pair, Caps(null, Dirt200), true, false, out _);
            var offWay = TunnelPlan.OpenOrStale(off[0].plan, () => off[1].plan);
            bool okRound = on[0].plan != null && on[0].plan.StaleOnly && !on[0].plan.Open && way != null && way.Open && way.staleOpen == 0 && !way.StaleOnly
                && off[0].plan != null && off[0].plan.Open && ReferenceEquals(offWay, off[0].plan) && way.path.SequenceEqual(off[0].plan.path);
            Round(false);
            var no = Plans(pair, On(), true, false, out _);
            var noWay = TunnelPlan.OpenOrStale(no[0].plan, () => no[1].plan);
            string words = noWay?.StaleWalkWords() ?? "";
            bool okNone = no[1].plan == null && ReferenceEquals(noWay, no[0].plan) && noWay.StaleOnly && words.StartsWith("아는 열린 길은 없음. 길 28칸 가운데 1칸은 화면 밖에서 막혔다고 기억")
                && !words.Contains("벽 0개") && !words.Contains("뚫");
            if (!okRound || !okNone) Fail($"C11h pickup way: round — dig {(on[0].plan == null ? "none" : $"stale-only {on[0].plan.StaleOnly} path {on[0].plan.path.Count}")}, way {(way == null ? "none" : $"open {way.Open} path {way.path.Count}")}, off {(off[0].plan == null ? "none" : $"open {off[0].plan.Open} path {off[0].plan.path.Count}")}; none — walk-only {(no[1].plan == null ? "none" : "a way")}, words '{words}'");
            Console.WriteLine($"C11h pickup way: dig over the stale tile (path {on[0].plan?.path.Count}) → the open way round (path {way?.path.Count}, = off's {off[0].plan?.path.Count}); no way round → '{words}'");
        }
    }
}
