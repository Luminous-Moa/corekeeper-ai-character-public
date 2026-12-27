using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;

// FE: the far exploration's pure rules (Core/AIFarExplore.cs) — the ends of the seen land from one tile, the danger zones given up in turn,
// which end is taken, the blocked spots, when the direction is asked and what the answer changes, the question's body and its reply.
public static class FarExploreTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);

    // a seen map: open tiles, shut ones, doors (open); every other tile is unseen
    sealed class Land
    {
        public readonly HashSet<(int x, int y)> Open = new HashSet<(int x, int y)>(), Shut = new HashSet<(int x, int y)>(), Doors = new HashSet<(int x, int y)>();
        public bool Seen(int x, int y) => Open.Contains((x, y)) || Shut.Contains((x, y));
        public int Cost(int x, int y) => Open.Contains((x, y)) ? Doors.Contains((x, y)) ? 2 : 1 : -1;
        public bool Door(int x, int y) => Doors.Contains((x, y));
        // open tiles x0..x1 × y0..y1 with a shut rim (what is open already stays open)
        public Land Room(int x0, int y0, int x1, int y1)
        {
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) { Open.Add((x, y)); Shut.Remove((x, y)); }
            for (int x = x0 - 1; x <= x1 + 1; x++) for (int y = y0 - 1; y <= y1 + 1; y++) if (!Open.Contains((x, y))) Shut.Add((x, y));
            return this;
        }
        public FarExploreLook Look((int x, int y) from, (int x, int y, int r)[] zones = null, int units = 64)
        {
            var l = new FarExploreLook(from, Seen, Cost, Door, zones);
            while (!l.Step(units)) { }
            return l;
        }
        public Dictionary<(int x, int y), int> Steps((int x, int y) from)
        {
            var d = new Dictionary<(int x, int y), int> { [from] = 0 }; var q = new Queue<(int x, int y)>(); q.Enqueue(from);
            while (q.Count > 0) { var c = q.Dequeue(); foreach (var n in Beside(c)) if (Open.Contains(n) && !d.ContainsKey(n)) { d[n] = d[c] + 1; q.Enqueue(n); } }
            return d;
        }
    }
    static (int x, int y)[] Beside((int x, int y) c) => new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) };
    static bool Joined((int x, int y) from, List<int2> way)
    {
        var at = from;
        foreach (var t in way) { if (Math.Abs(t.x - at.x) + Math.Abs(t.y - at.y) != 1) return false; at = (t.x, t.y); }
        return true;
    }
    static FarEnd E(int x, int y, int steps) => new FarEnd(x, y, steps);
    static string T(FarPick p) => p == null ? "none" : $"({p.End.X},{p.End.Y}) by={p.By} tier={p.Tier} apart={p.Apart} spread={p.Spread}";
    static bool Is(FarPick p, int x, int y, string by) => p != null && p.End.X == x && p.End.Y == y && p.By == by;

    public static void Run()
    {
        Search(); Zones(); Picks(); Spreads(); WhenAsked(); Answers(); Blocks(); Levels(); Ores(); DownSpots(); Legs(); Results(); Wiring();
    }

    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static int Count(string s, string what) { int n = 0; for (int i = s.IndexOf(what, StringComparison.Ordinal); i >= 0; i = s.IndexOf(what, i + 1, StringComparison.Ordinal)) n++; return n; }
    static void Wiring()
    {
        // FE8-8: the words of the answer that set the plan — kept through the keeps, another plan's in their place, none for a goal of another source
        string pl = Src("AIPlanner.cs"); int set = pl.IndexOf("S.Plan.Set(src, steps);", StringComparison.Ordinal), why = pl.IndexOf("S.PlanWhy = (src, a.why ?? \"\");", StringComparison.Ordinal);
        Check(set > 0 && why > set && Count(pl, "S.PlanWhy = ") == 2 && pl.Contains("S.PlanWhy = default;\n        AIFarExplore.Reset();") && pl.Contains("why = S.PlanWhy.source != null && S.PlanWhy.source == AIGoals.Goal.source ? S.PlanWhy.why : \"\";")
            && pl.Contains("DeepGearApply(server, player, reply.Deep);\n        AIFarExplore.TakeDeep(reply.Deep);"),
            "FE8-8. why the exploration was set is written where a plan is set and nowhere else, read only for a goal of that plan, and gone with the join");
        // MV far 12: a retreat outside a fight lets the destination go where it starts, at once or after the hold for the motion — with none held it does nothing more
        string mv = Src("AIBrain.MoveScript.cs"), fe = Src("AIFarExplore.cs"), motion = Src("AIBrain.Loop.Motion.cs");
        int sw = motion.IndexOf("private static void Switch(", StringComparison.Ordinal), apply = motion.IndexOf("Apply(server, player, now, c);", Math.Max(0, sw), StringComparison.Ordinal), retreat = motion.IndexOf("AIFarExplore.NoteRetreat(server, player, now);", StringComparison.Ordinal);
        Check(sw > 0 && apply > sw && retreat > apply && !mv.Contains("NoteRetreat") && fe.Contains("if (dir < 0) return;") && mv.Contains("try { AIFarExplore.NoteFled(r); }") && mv.Contains("try { AIFarExplore.WalkEnded(s, now); }"),
            "FE wiring: the retreats, the flights and the walk's end reach the far exploration");
        Check(Count(fe, "GoalLook(s);") == 2 && fe.Contains("FarExploreRules.Back(good, h.Level, way, me)") && fe.Contains("FarExploreRules.Released(s.Result, zones,") && fe.Contains("FarExploreRules.Reopened(s.Result, AITravel.MapRev, now)") && fe.Contains("DropAsk(s, \"dropped\"); s.Choice = null; s.Book.Undo();")
            && fe.Contains("!AIBrain.MoveScriptNothing;") && fe.Contains("|| Released(s, zones))) DropChoice(s, again: true);") && fe.Contains("if (Released(s, zones)) { DropChoice(s, again: true);") && fe.Contains("Released(s, zones) ? new FarSettled") && fe.Contains("s.Counting || s.Book.ByProgram ||") && fe.Contains("if (Walk != null && Here(s) && !AIBody.TailRunning && !AIDetonate.Locked) AIBody.Stop(")
            && mv.Contains("!d.FarZoneShut && !AIFarExplore.Relooking"), "FE wiring: the goal's direction is looked at before a row and at every look, the results go by the rules, 'nothing left' is the move rules' word");
    }

    static void Search()
    {
        // FE1: a long bent way: the end past 160 tiles, its steps the shortest, the route whole
        {
            var m = new Land().Room(0, 0, 200, 0).Room(200, 1, 200, 40);
            m.Shut.Remove((200, 41));
            var l = m.Look((0, 0)); var d = m.Steps((0, 0));
            var way = l.Ends.Count == 1 ? l.Route(l.Ends[0].X, l.Ends[0].Y) : null;
            Check(l.Ends.Count == 1 && l.Ends[0].X == 200 && l.Ends[0].Y == 40 && l.Ends[0].Steps == 240 && d[(200, 40)] == 240 && way != null && way.Count == 240 && way[0].Equals(new int2(1, 0))
                && way[239].Equals(new int2(200, 40)) && Joined((0, 0), way), $"FE1. an end {l.Ends.FirstOrDefault().Steps} steps away over a bent way: the shortest steps, the route from beside the start to the end");
        }
        // FE2: every walked tile beside an unseen one, and no other; more tiles than the home maps' default cap
        {
            var r = new System.Random(20261227); int bad = 0, all = 0, single = 0;
            for (int k = 0; k < 40; k++)
            {
                var m = new Land();
                for (int x = 0; x < 40; x++) for (int y = 0; y < 40; y++) { double p = r.NextDouble(); if (p < 0.72) m.Open.Add((x, y)); else if (p < 0.96) m.Shut.Add((x, y)); }
                for (int i = -1; i <= 40; i++) foreach (var c in new[] { (i, -1), (i, 40), (-1, i), (40, i) }) m.Shut.Add(c);
                m.Open.Add((20, 20)); m.Shut.Remove((20, 20));
                var want = m.Steps((20, 20)).Where(kv => kv.Value > 0 && Beside(kv.Key).Any(n => !m.Seen(n.x, n.y))).ToDictionary(kv => kv.Key, kv => kv.Value);
                single += want.Keys.Count(c => Beside(c).Count(n => !m.Seen(n.x, n.y)) == 1);
                var got = m.Look((20, 20), null, 1 + r.Next(80)).Ends; all += got.Count;
                if (got.Count != want.Count || got.Any(e => !want.TryGetValue((e.X, e.Y), out int s) || s != e.Steps) || got.Zip(got.Skip(1), (a, b) => a.Steps <= b.Steps).Any(o => !o)) bad++;
            }
            const int side = 520;
            var big = new FarExploreLook((0, 0), (x, y) => x >= -1 && y >= -1 && x <= side && y <= side && !(x == side && y == side - 1), (x, y) => x >= 0 && y >= 0 && x < side && y < side ? 1 : -1, (x, y) => false, null);
            while (!big.Step(4096)) { }
            Check(bad == 0 && all > 500 && single > 100 && side * side > AIHomeMap.DefaultMaxTiles && big.Tiles == side * side && big.Ends.Count == 1 && big.Ends[0].X == side - 1 && big.Ends[0].Y == side - 1 && big.Ends[0].Steps == 2 * (side - 1),
                $"FE2. the ends of 40 random lands = all of them counted ({all}, {single} beside one unseen tile; {bad} lands differ), by steps; {big.Tiles} tiles are not cut");
        }
        // FE3: through a door (one step), never an end itself; nothing behind a shut tile
        {
            var m = new Land().Room(0, 0, 10, 0).Room(20, 0, 24, 0);
            m.Doors.Add((5, 0)); m.Shut.Remove((5, 1)); m.Shut.Remove((11, 0)); m.Shut.Remove((25, 0)); m.Shut.Add((11, 1)); m.Shut.Add((19, 0));
            var l = m.Look((0, 0));
            Check(l.Ends.Count == 1 && l.Ends[0].X == 10 && l.Ends[0].Steps == 10 && l.StepsTo(24, 0) < 0, $"FE3. past a door every tile is one step, the door beside an unseen tile is no end, a shut-off end is not reached ({l.Ends.Count} ends)");
        }
        // FE5: an unseen tile seen while the search still ran leaves no end
        {
            var m = new Land().Room(0, 0, 9, 0); m.Shut.Remove((10, 0));
            var l = new FarExploreLook((0, 0), m.Seen, m.Cost, m.Door, null);
            bool early = l.Step(int.MaxValue);   // the distance map
            m.Shut.Add((10, 0));
            while (!l.Step(64)) { }
            Check(!early && l.Ends.Count == 0, "FE5. a tile seen before the ends are gathered makes no end");
        }
    }

    static void Zones()
    {
        var m = new Land().Room(0, 0, 40, 40); m.Shut.Remove((41, 20));
        var zone = new[] { (20, 20, 8) };
        var round = m.Look((0, 20), zone); var way = round.Route(40, 20);
        bool kept = way != null && way.All(t => FarExploreRules.Dist(t.x, t.y, 20, 20) > 8);
        var inside = m.Look((20, 24), zone);
        var hall = new Land().Room(0, 0, 30, 0); hall.Shut.Remove((31, 0));
        var shut = hall.Look((0, 0), new[] { (15, 0, 3) }); var open = hall.Look((0, 0));
        var edge = new Land().Room(0, 0, 10, 0); edge.Shut.Remove((11, 0));
        var beside = edge.Look((0, 0), new[] { (13, 0, 2) });
        Check(kept && round.Ends.Count == 1 && round.Ends[0].Steps > 40 && inside.Ends.Count == 1 && inside.Ends[0].X == 40, $"FE4. the way goes round a danger zone ({way?.Count} steps instead of 40); from inside one it leads out");
        Check(shut.Ends.Count == 0 && shut.ZoneShut && open.Ends.Count == 1 && !open.ZoneShut && beside.Ends.Count == 1 && beside.Ends[0].X == 10, "FE4. a hall shut by a zone gives no end and says so; an end whose unseen side lies in a zone is one");
    }

    static void Picks()
    {
        var b = (0, 0);
        FarPick At(int? goal, params FarEnd[] ends) => FarExploreRules.Pick(new FarPickAsk { Ends = ends, Base = b, GoalAngle = goal });
        // FE6: the fan over north, and how it widens
        var over = new[] { At(0, E(100, 0, 1), E(-17, 98, 50)), At(0, E(100, 0, 1), E(17, 98, 50)) };
        Check(over.All(p => p.End.Steps == 50 && p.Tier == 45) && At(0, E(0, -90, 1), E(94, 34, 9)).Tier == 90 && At(0, E(0, -90, 1)).Tier == 360 && At(0, E(0, -90, 1)).Widened && !over[0].Widened,
            "FE6. 350° and 10° both lie within 45° of 0°; with nothing there the fan opens to 90° and then to all");
        // FE7: no direction
        var a = new[] { E(90, 5, 10), E(0, 100, 50) };
        FarPick None(params (int x, int y)[] mates) => FarExploreRules.Pick(new FarPickAsk { Ends = a, Base = b, Mates = mates });
        Check(Is(None(), 90, 5, "none") && Is(None((100, 0)), 0, 100, "none") && Is(None((100, 0), (0, 100)), 90, 5, "none"),
            "FE7. with no direction: the nearest; not where a mate heads (45° apart); the nearest when every way is a mate's");
        // FE8: a failure takes the ends within 6 tiles with it
        var left = FarExploreRules.Settle(new[] { E(10, 0, 5), E(16, 0, 8), E(17, 0, 9) }, 0, false, new FarZone[0], new[] { new FarFail(10, 0, false) }, null, 0f).Left;
        Check(left.Count == 1 && left[0].X == 17, "FE8. the ends within 6 tiles of a failure are left out");
        // FE8-1: the order of what decides
        var ends = new[] { E(0, 100, 50), E(100, 0, 60), E(0, -100, 70), E(-100, 0, 80) };
        FarPickAsk All() => new FarPickAsk { Ends = ends, Base = b, Resume = (-100, 0), GoalAngle = 90, ModelDir = 4, LastDir = 6, DeepAngle = 0 };
        var q = All(); var got = new List<string>();
        got.Add(T(FarExploreRules.Pick(q))); q.Resume = null; got.Add(T(FarExploreRules.Pick(q))); q.GoalAngle = null; got.Add(T(FarExploreRules.Pick(q)));
        q.ModelDir = -1; got.Add(T(FarExploreRules.Pick(q))); q.LastDir = -1; got.Add(T(FarExploreRules.Pick(q))); q.DeepAngle = null; got.Add(T(FarExploreRules.Pick(q)));
        string[] want = { "(-100,0) by=resume", "(100,0) by=goal", "(0,-100) by=model", "(-100,0) by=last", "(0,100) by=deep", "(0,100) by=none" };
        Check(got.Zip(want, (g, w) => g.StartsWith(w, StringComparison.Ordinal)).All(x => x), "FE8-1. what decides, in turn: " + string.Join(" · ", got));
        // FE8-2: away from the mates' destinations
        FarPick North(int far, params (int x, int y)[] mates) => FarExploreRules.Pick(new FarPickAsk { Ends = new[] { E(100, 0, 40), E(0, 100, 50), E(50, 130, far) }, Base = b, ModelDir = 0, Mates = mates });
        FarPick one = FarExploreRules.Pick(new FarPickAsk { Ends = new[] { E(100, 0, 40), E(0, 100, 50) }, Base = b, ModelDir = 0, Mates = new[] { (0, 110) } });
        Check(Is(North(120, (0, 110)), 50, 130, "model") && North(120, (0, 110)).Apart && Is(North(201, (0, 110)), 0, 100, "model") && Is(one, 0, 100, "model") && !one.Apart && Is(North(120), 0, 100, "model"),
            "FE8-2. an end within 40 tiles of a mate's destination is passed over for one at most 150 steps farther, in the same direction only");
        // FE8-4-3: a mate left for it between the pick and the start
        var fan = North(120).Fan; var list = new[] { E(100, 0, 40), E(0, 100, 50), E(50, 130, 120) };
        var other = FarExploreRules.Other(list, b, fan, E(0, 100, 50), new[] { (5, 100) });
        Check(other.HasValue && other.Value.X == 50 && !FarExploreRules.Other(list, b, fan, E(0, 100, 50), new[] { (200, 0) }).HasValue && !FarExploreRules.Other(new[] { list[0], list[1] }, b, fan, list[1], new[] { (5, 100) }).HasValue,
            "FE8-4-3. taken by a mate meanwhile: another end of the same direction; with none, it goes as picked");
    }

    static void Spreads()
    {
        int[] Of(int n) => Enumerable.Range(0, n).Select(i => FarExploreRules.SpreadOf(i, n)).ToArray();
        var ends = new[] { 57, 79, 101, 123 }.Select((g, i) => E((int)Math.Round(300 * Math.Sin(g * Math.PI / 180)), (int)Math.Round(300 * Math.Cos(g * Math.PI / 180)), 300 + i)).ToArray();
        var mates = new List<(int x, int y)>(); var taken = new HashSet<(int, int)>();
        foreach (int s in Of(4))
        {
            var p = FarExploreRules.Pick(new FarPickAsk { Ends = ends, Base = (0, 0), DeepAngle = 90, Spread = s, Mates = mates.ToArray() });
            taken.Add((p.End.X, p.End.Y)); mates.Add((p.End.X, p.End.Y));
        }
        var goal = FarExploreRules.Pick(new FarPickAsk { Ends = ends, Base = (0, 0), GoalAngle = 90, DeepAngle = 0, Spread = 33 });
        var model = FarExploreRules.Pick(new FarPickAsk { Ends = ends, Base = (0, 0), ModelDir = 2, DeepAngle = 0, Spread = 33 });
        Check(Of(1).SequenceEqual(new[] { 0 }) && Of(2).SequenceEqual(new[] { -11, 11 }) && Of(4).SequenceEqual(new[] { -33, -11, 11, 33 }) && taken.Count == 4 && goal.Spread == 0 && goal.By == "goal" && model.Spread == 0 && model.By == "model",
            $"FE8-3. the members spread round the deep thought's angle only, and four of them take {taken.Count} ends");
    }

    static FarEnd?[] Dirs(params int[] on) { var d = new FarEnd?[8]; foreach (int i in on) d[i] = E(1, 1, 1); return d; }
    static FarAnswer Yes(FarExploreBook b, int dir) => new FarAnswer { Ok = true, Id = b.Question.Id, Dir = dir };

    static void WhenAsked()
    {
        // FE8-4
        var b = new FarExploreBook();
        bool first = b.WhyNot(100, false, 3, true) == null && b.WhyNot(100, true, 3, true) == "" && b.WhyNot(100, false, 1, true) == "one-way" && b.WhyNot(100, false, 3, false) == "upper-off";
        b.Send(100, Dirs(0, 2)); b.Answered(Yes(b, 2), 104, 1);
        bool known = b.WhyNot(105, false, 3, true) == "" && b.Waiting(105) == 2;
        b.Picked(2, false, 105, 1); b.LeftFor();
        bool gap = b.WhyNot(110, false, 3, true) == "gap" && b.Waiting(110) < 0 && b.Recent(110) == 2;
        b.Ask(FarWhy.Blocked); bool blocked = b.WhyNot(110, false, 3, true) == null;
        b.Send(110, Dirs(0, 2)); b.Answered(Yes(b, 0), 112, 1); b.Picked(0, false, 112, 1); b.LeftFor();
        b.Ask(FarWhy.Blocked); bool again = b.WhyNot(120, false, 3, true) == "gap" && b.WhyNot(171, false, 3, true) == null;
        bool always = true;
        foreach (var w in new[] { FarWhy.Down, FarWhy.Fled, FarWhy.Deep }) { b.Ask(w); b.Ask(FarWhy.Blocked); always &= b.NextWhy == w && b.WhyNot(121, false, 3, true) == null; }
        Check(first && known && gap && blocked && again && always, $"FE8-4. asked or not: with the goal's direction, one way, the upper model off, a pick not left for yet, the same reason within 60 s ({first},{known},{gap},{blocked},{again},{always})");
        for (int i = 0; i < 2; i++) { b.Send(200 + i, Dirs(0, 2)); b.Unanswered(200 + i); }
        bool program = b.WhyNot(202, false, 3, true) == "" && b.ByProgram;
        b.Picked(0, true, 202, 1); b.LeftFor(); b.Ask(FarWhy.Down);
        Check(program && b.WhyNot(300, false, 3, true) == "rest" && b.WhyNot(502, false, 3, true) == null, "FE8-4. two questions in a row without an answer: none for five minutes, whatever the reason");

        // FE8-4-1: the deep thought's angle changes
        var c = new FarExploreBook(); bool came = c.TakeDeep(180);
        c.Send(10, Dirs(0, 2)); c.Answered(Yes(c, 2), 12, 1); c.Ask(FarWhy.Down); c.Send(13, Dirs(0, 2));
        bool same = !c.TakeDeep(180) && c.Question != null && c.Last != null;
        bool turned = c.TakeDeep(0) && c.Question == null && c.Last == null;
        var p = FarExploreRules.Pick(new FarPickAsk { Ends = new[] { E(100, 0, 10), E(0, 100, 50) }, Base = (0, 0), ModelDir = c.Waiting(14), LastDir = c.Recent(14), DeepAngle = c.DeepAngle });
        Check(came && same && turned && Is(p, 0, 100, "deep") && c.TakeDeep(null) && !c.DeepAngle.HasValue, "FE8-4-1. another angle drops the last answer and the question on its way, and is what is picked by when none can be asked; the same one changes nothing");

        // the reason stays until a destination is picked by it: an answer, or none, that comes on the way is used
        var onWay = new FarExploreBook(); onWay.TakeDeep(0); onWay.Ask(FarWhy.Deep); onWay.Send(10, Dirs(0, 2)); onWay.Answered(Yes(onWay, 2), 12, 1);
        bool answer = onWay.NextWhy == FarWhy.Deep && onWay.Waiting(12) == 2 && onWay.WhyNot(12, false, 2, true) == ""; onWay.Picked(2, false, 12, 1); answer &= onWay.NextWhy == FarWhy.Leave;
        onWay.Ask(FarWhy.Deep); onWay.LeftFor(); onWay.Send(20, Dirs(0, 2)); onWay.Unanswered(28);
        bool silent = onWay.NextWhy == FarWhy.Deep && onWay.WhyNot(28, false, 2, true) == ""; onWay.Picked(0, true, 28, 1); silent &= onWay.NextWhy == FarWhy.Leave && !onWay.ByProgram;
        Check(answer && silent, $"FE8-4-1. asked on the way: the answer ({answer}), or that there is none ({silent}), is picked by before the reason goes");

        // the goal's own direction, a leaving that does not come, another goal
        var g = new FarExploreBook(); g.Send(10, Dirs(0, 2)); g.Answered(Yes(g, 2), 12, 1); g.Picked(2, false, 12, 1);
        bool goal = g.TakeGoal(90) && g.Waiting(13) < 0; g.LegArrived = true; goal &= !g.TakeGoal(90) && g.LegArrived; g.Send(14, Dirs(0, 2)); goal &= g.TakeGoal(180) && g.Question == null && !g.LegArrived && g.TakeGoal(null) && !g.LegAngle.HasValue;
        g.Send(20, Dirs(0, 2)); g.Answered(Yes(g, 2), 22, 1); g.Undo(); g.Ask(FarWhy.Down); bool undone = g.Last == null && g.WhyNot(23, false, 2, true) == null;
        g.Send(24, Dirs(0, 2)); g.Unanswered(32); g.GoalGone(); bool gone = g.NextWhy == FarWhy.Leave && !g.ByProgram && g.Question == null;
        g.Send(90, Dirs(0, 2)); g.Answered(Yes(g, 2), 92, 1); g.Picked(2, false, 92, 1); g.LeftFor(); g.Undo(); bool left = g.Recent(93) == 2;
        Check(goal && undone && gone && left, $"FE8-4-1. a pick not left for goes with another goal direction ({goal}), with a down or a push back before leaving ({undone}), and with the exploration ({gone}); one left for stays known ({left})");

        // FE8-4-2: 8 seconds
        var t = new FarExploreBook(); t.TakeDeep(90); t.Send(100, Dirs(0, 2)); var late = Yes(t, 0);
        bool waits = !t.TimedOut(107.9f) && t.TimedOut(108f);
        t.Unanswered(108f);
        var by = FarExploreRules.Pick(new FarPickAsk { Ends = new[] { E(0, 100, 10), E(100, 0, 50) }, Base = (0, 0), ModelDir = t.Waiting(108f), LastDir = t.Recent(108f), DeepAngle = t.DeepAngle });
        bool nothing = t.Answered(late, 109f, 1) == null && t.Last == null && t.ByProgram && t.Question == null;
        Check(waits && t.WhyNot(108f, false, 2, true) == "" && Is(by, 100, 0, "deep") && nothing, "FE8-4-2. no answer in 8 s: the program's pick at once; the answer that comes after changes nothing");
    }

    // the question and the answer of the contract (Tools/ai-bridge explore-dir.mjs reads and writes the same)
    const string Body = @"{""v"":1,""member"":""gemini"",""world"":""e9c5e193243d3aa937c9c0b8864e2083"",""ask_id"":7,""limit_ms"":8000,""ask"":""blocked"",
 ""me"":{""x"":-21,""y"":20,""hp"":239,""max_hp"":239,""hunger"":58},
 ""reason"":""미탐사 외곽을 탐험해 금광석을 찾음"",""needs"":[{""item"":""GoldOre"",""n"":12},{""item"":""IronOre"",""n"":null}],
 ""last"":{""d"":1,""at"":1766700000},
 ""far"":{""base"":{""main"":true,""x"":0,""y"":0},""at"":1766700800,""from"":[-21,20],
  ""dirs"":[[388,22,239],[412,140,151],[432,210,30],[401,150,-140],[427,-20,-250],null,[396,-230,10],[406,-150,170]],
  ""exp"":[{""d"":1,""block"":[1,1766700780]},{""d"":2,""down"":[2,1766698400,""Caveling""],""fled"":[1,1766700200]}],
  ""events"":[[""pick"",140,151,1766699800,1],[""arrived"",140,151,1766700260],[""blocked"",150,155,1766700780,1]],
  ""mates"":[{""id"":""gpt"",""angle"":null,""to"":[-120,-160]},{""id"":""claude"",""angle"":null,""to"":null}]},
 ""ores"":[[4,""GoldOre"",21,249],[2,""CopperOre"",75,166]]}";
    const string Reply = @"{""ok"":true,""ask_id"":7,""dir"":4,""why"":""금광석을 본 쪽이고 북동은 방금 막혔다"",""ms"":4620,""way"":""claude-cli"",""model"":""claude-haiku-5-5""}";

    static void Answers()
    {
        // FE8-5
        var far = new FarFacts { BaseMain = true, Base = (0, 0), From = (-21, 20), At = 1766700800 };
        far.Dirs[0] = E(22, 239, 388); far.Dirs[1] = E(140, 151, 412); far.Dirs[2] = E(210, 30, 432); far.Dirs[3] = E(150, -140, 401); far.Dirs[4] = E(-20, -250, 427); far.Dirs[6] = E(-230, 10, 396); far.Dirs[7] = E(-150, 170, 406);
        far.Exp = FarExploreRules.Experience((0, 0), new[] { (200, 10, 1766690000L, "Larva"), (190, 5, 1766698400L, "Caveling") },
            new[] { new FarBlock { Dir = 1, Unix = 1766700780 }, new FarBlock { Dir = 2, Unix = 1766700200, Fled = true } });
        far.Events.Add(new FarEvent { Kind = "pick", X = 140, Y = 151, Unix = 1766699800, Dir = 1 }); far.Events.Add(new FarEvent { Kind = "arrived", X = 140, Y = 151, Unix = 1766700260, Dir = -1 }); far.Events.Add(new FarEvent { Kind = "blocked", X = 150, Y = 155, Unix = 1766700780, Dir = 1 });
        far.Mates.Add(new FarMate { Id = "gpt", To = (-120, -160) }); far.Mates.Add(new FarMate { Id = "claude" });
        string made = FarExploreJson.Ask(new FarAskBody
        {
            Member = "gemini", World = "e9c5e193243d3aa937c9c0b8864e2083", Id = 7, LimitMs = 8000, Why = FarWhy.Blocked, Me = (-21, 20), Hp = 239, MaxHp = 239, Hunger = 58, Reason = "미탐사 외곽을 탐험해 금광석을 찾음",
            Needs = new (string item, int? n)[] { ("GoldOre", 12), ("IronOre", null) }, Last = new FarLastPick { Dir = 1, Unix = 1766700000 }, Far = far, Ores = new[] { (4, "GoldOre", 21, 249), (2, "CopperOre", 75, 166) },
        });
        string want = string.Concat(Body.Replace("\r", "").Split('\n').Select(s => s.TrimStart(' ')));
        Check(made == want, "FE8-5. the question's body as the contract has it" + (made == want ? "" : ": " + made));
        FarExploreBook Asked() { var b = new FarExploreBook(); for (int i = 0; i < 7; i++) b.Send(i, Dirs(0, 4)); return b; }   // the seventh question
        var a = FarExploreJson.Read(Reply); var ok = Asked(); string took = ok.Answered(a, 10, 5);
        var id = Asked(); id.Send(7, Dirs(0, 4)); var dir = new FarExploreBook(); for (int i = 0; i < 7; i++) dir.Send(i, Dirs(0, 1));
        var no = Asked(); string said = no.Answered(FarExploreJson.Read("{\"ok\":false,\"ask_id\":7,\"error\":\"limit\",\"detail\":\"x\"}"), 10, 5);
        var gone = Asked(); gone.DropQuestion();
        Check(took == "" && ok.Waiting(11) == 4 && ok.Last.Model && a.Ms == 4620 && a.Model == "claude-haiku-5-5" && id.Answered(a, 10, 5) == "parse" && id.ByProgram && dir.Answered(a, 10, 5) == "parse" && dir.Last == null
            && said == "limit" && no.ByProgram && FarExploreJson.Read("<html>404</html>") == null && FarExploreJson.Read("") == null && Asked().Answered(null, 10, 5) == "parse" && gone.Answered(a, 10, 5) == null && gone.Last == null && !gone.ByProgram,
            "FE8-5. the answer taken; another question's, a direction not offered, a failure and no JSON are the program's to pick; with no question waiting it changes nothing");
    }

    static void Blocks()
    {
        // FE8-6
        var route = new List<int2> { new int2(1, 0), new int2(2, 0), new int2(3, 0) };
        var seen = FarExploreRules.BlockedTile(route, (x, y) => x != 2, (0, 0), out bool fromRoute); var body = FarExploreRules.BlockedTile(route, (x, y) => true, (0, 0), out bool other);
        Check(seen == (2, 0) && fromRoute && body == (0, 0) && !other && !FarExploreRules.BlockedTile(null, (x, y) => true, null, out _).HasValue, "FE8-6. a blocked walk is noted at the first shut tile ahead on its route, else where the body stood");
        var l = new List<FarBlock>(); var r = new List<int>(); var secs = new List<float>();
        for (int i = 0; i < 6; i++) { var b = FarExploreRules.AddBlock(l, i * 5, 0, 2, i == 3, i, 0); r.Add(b.R); secs.Add(b.Until - i); }
        var far = FarExploreRules.AddBlock(l, 500, 0, 2, false, 6, 0);
        var late = FarExploreRules.AddBlock(l, 0, 0, 2, false, 5 + 720 + 241, 0);
        Check(r.SequenceEqual(new[] { 6, 12, 24, 48, 96, 96 }) && secs.SequenceEqual(new[] { 45f, 90f, 180f, 360f, 720f, 720f }) && far.R == 6 && late.R == 6,
            "FE8-6. blocked again near it: 6 → 96 tiles and 45 → 720 s, at most 16 times; far from it, or four minutes after the last was let go, from the start: " + string.Join(",", r));
    }

    static void Levels()
    {
        // FE8-6-1
        var ends = new[] { E(10, 0, 5), E(60, 0, 50) };
        var zAll = new[] { new FarZone(0, 9, 6, FarZoneKind.Block), new FarZone(0, 40, 20, FarZoneKind.Down) };
        var zDown = new[] { zAll[1] }; var zNone = new FarZone[0];
        var fails = new[] { new FarFail(10, 0, false), new FarFail(60, 0, false) }; var dark = new[] { new FarFail(10, 0, true), new FarFail(60, 0, true) };
        var beside = new List<FarBlock> { new FarBlock { X = 10, Y = 0, Mult = 16, Until = 99 } };
        FarSettled S(int level, FarZone[] z, FarFail[] f, List<FarBlock> bl = null, FarEnd[] e = null, bool shut = false, float now = 0f) => FarExploreRules.Settle(e ?? ends, level, shut, z, f, bl, now);
        var up = S(0, zAll, fails); var freed = S(1, zAll, null, beside); var down = S(1, zAll, fails, beside); var last = S(2, zAll, fails); var none = S(2, zAll, dark); var some = S(2, zAll, new[] { fails[0], dark[1] });
        Check(up.Kind == FarSettleKind.SearchAgain && up.Level == 1 && freed.Kind == FarSettleKind.Ends && freed.Left.Count == 2 && S(0, zAll, null, beside).Kind == FarSettleKind.SearchAgain && down.Kind == FarSettleKind.SearchAgain && down.Level == 2
            && S(0, zDown, fails).Level == 2 && last.Kind == FarSettleKind.Resting && none.Kind == FarSettleKind.Zero && some.Kind == FarSettleKind.Resting && S(1, zNone, dark).Kind == FarSettleKind.Zero && S(0, zNone, null, beside, null, false, 100f).Left.Count == 2,
            "FE8-6-1. no end left: without the blocked spots' zones, then the ends beside a blocked spot, then without the downs' zones; ends walked to for nothing are none, one that lets go in time is waited for");
        // FE8-7: the downs' zones are given up, the avoided places not
        var empty = new FarEnd[0];
        Check(S(0, zDown, null, null, empty, true).Kind == FarSettleKind.SearchAgain && S(0, new[] { new FarZone(0, 0, 9, FarZoneKind.Avoid) }, null, null, empty, true).Kind == FarSettleKind.ZoneShut && S(2, zDown, null, null, empty, true).Kind == FarSettleKind.ZoneShut && S(2, zDown, null, null, empty).Kind == FarSettleKind.Zero
            && FarExploreRules.ZonesAt(zAll, 0).Length == 2 && FarExploreRules.ZonesAt(zAll, 1).Length == 1 && FarExploreRules.ZonesAt(zAll, 2).Length == 0,
            "FE8-7. shut by the downs alone: searched again without them; shut by an avoided place: said, not walked through");
    }

    static void Ores()
    {
        // FE8-6-2
        var m = new Land().Room(-40, -40, 40, 40);
        string OreAt(int x, int y) => (x * 7 + y * 13) % 31 == 0 ? x > 0 ? "CopperOre" : "TinOre" : null;
        var tiles = new List<int2>(); for (int x = -40; x <= 40; x++) for (int y = -40; y <= 40; y++) tiles.Add(new int2(x, y));
        var whole = m.Look((0, 0)); whole.CountOres(tiles); while (!whole.OreStep(int.MaxValue, OreAt, (0, 0))) { }
        var parts = m.Look((0, 0)); parts.CountOres(tiles.GetRange(0, 9)); parts.OreStep(64, OreAt, (0, 0)); parts.CountOres(tiles); bool cut = !parts.OreStep(64, OreAt, (0, 0)) && parts.OreCells == 64; int turns = 1; while (!parts.OreStep(64, OreAt, (0, 0))) turns++;
        bool same = whole.Ores.Count == parts.Ores.Count && whole.Ores.All(kv => parts.Ores.TryGetValue(kv.Key, out var v) && v == kv.Value);
        var top = FarExploreRules.TopOres(new Dictionary<(int dir, string item), (int n, int near)> { [(2, "A")] = (9, 30), [(2, "B")] = (8, 31), [(2, "C")] = (7, 32), [(2, "D")] = (1, 99), [(0, "A")] = (1, 40) }, new (string item, int? n)[] { ("D", null) });
        Check(cut && turns > 10 && same && whole.Ores.Count > 4 && whole.Ores.Values.All(v => v.near > 20) && string.Join(" ", top.Select(o => o.dir + o.item)) == "0A 2D 2A 2B",
            $"FE8-6-2. the ores counted 64 tiles at a time ({turns} times) = counted at once, those within 20 tiles of the base left out; three kinds a direction, the needed one first");
    }

    static void DownSpots()
    {
        // FE8-7
        const long now = 1766700000L;
        DownEntry D(long hoursAgo, double x, bool spot = true) => new DownEntry { HasSpot = spot, X = x, Z = 5, Unix = now - hoursAgo * 3600, Killer = "Caveling" };
        var l = FarExploreRules.Downs(new[] { D(23, 100), D(25, 200), D(1, 3), D(1, 300, false), null }, now, (x, y) => x < 10);
        Check(l.Count == 1 && l[0].x == 100 && l[0].y == 5 && l[0].by == "Caveling", "FE8-7. a down 23 h ago is gone round, one 25 h ago, one in the main base and a line without a spot are not");
    }

    static void Legs()
    {
        var way = Enumerable.Range(0, 200).Select(i => new int2(i, 0)).ToList();
        int Leg(int at, Func<int2, bool> shut = null, Func<int2, bool> zone = null) => FarExploreRules.LegIndex(way, at, shut ?? (t => false), zone ?? (t => false));
        var from = FarExploreRules.RouteFrom(way, new int2(50, 3), 8);
        Check(Leg(0) == 40 && Leg(170) == 199 && Leg(0, t => t.x >= 35 && t.x <= 45) == 34 && Leg(0, t => t.x >= 5 && t.x <= 60) == 61 && Leg(0, null, t => t.x >= 30 && t.x <= 70) == 71 && Leg(150, t => true) == 199
            && from != null && from[0].x == 50 && from.Count == 150 && FarExploreRules.RouteFrom(way, new int2(50, 9), 8) == null,
            "FE legs: 40 steps on along the route, drawn back from a door or a shut tile, past a danger zone, the last tile as it is; the route joined again within 8 tiles");
        Check(FarExploreRules.GoalAngle("angle:0") == 0 && FarExploreRules.GoalAngle("angle:359") == 359 && FarExploreRules.GoalAngle("angle:360") == null && FarExploreRules.GoalAngle("angle:-5") == null && FarExploreRules.GoalAngle("tile:3,4") == null && FarExploreRules.GoalAngle(null) == null
            && FarExploreRules.GoalNote("angle:0") == "(북 0° 쪽)" && FarExploreRules.GoalNote("angle:200") == "(남 200° 쪽)" && FarExploreRules.GoalNote("") == "", "FE the goal's direction: angle:0 … angle:359 only, in words beside the goal");
    }

    static void Results()
    {
        // back to the held destination: a map searched for it from where the body stands, no other
        var way = Enumerable.Range(1, 60).Select(i => new int2(i, 0)).ToList();
        FarBack Back(bool forHold, int level, List<int2> w, int y) => FarExploreRules.Back(new FarResult { ForHold = forHold, Level = level }, 1, w, new int2(20, y));
        Check(Back(false, 1, way, 12) == FarBack.Search && Back(false, 1, way, 0) == FarBack.Search && Back(true, 1, way, 12) == FarBack.Search && Back(true, 0, way, 0) == FarBack.Search && Back(true, 1, way, 3) == FarBack.Take && Back(true, 1, null, 0) == FarBack.Unreached
            && FarExploreRules.Back(null, 1, null, new int2(0, 0)) == FarBack.Search, "FE off the held way by more than 8 tiles: searched again from there, the way taken when it passes the body, let go when none is found");
        // a result that gave zones up, and one that had nothing
        var old = new FarFail(10, 0, false); var dark = new FarFail(60, 0, true); var zone = new[] { new FarZone(90, 0, 20, FarZoneKind.Down) };
        FarResult Up(int level, bool forHold = false) => new FarResult { Level = level, ForHold = forHold, Zones = zone, Kept = new List<FarFail> { old, dark }, Rev = 7, At = 100f };
        var kept = FarExploreRules.Settle(new[] { E(10, 0, 5) }, 0, false, zone, new[] { old, new FarFail(300, 0, false) }, null, 0f).Kept;
        Check(!FarExploreRules.Released(Up(2), zone, new[] { dark, old }) && FarExploreRules.Released(Up(2), zone, new[] { dark }) && FarExploreRules.Released(Up(2), new FarZone[0], new[] { dark, old }) && !FarExploreRules.Released(Up(0), zone, new FarFail[0])
            && FarExploreRules.Released(Up(1, true), zone, new[] { dark, old }) && kept.Count == 1 && kept[0].X == 10, "FE8-6-1. zones given up: once what left the ends out is let go, a way round them is looked for first again");
        // a blocked spot let go while the first look ran: not the downs' zones next but the first look again, once
        var spot = new FarZone(50, 0, 6, FarZoneKind.Block); var ran = new FarResult { Zones = new[] { spot, zone[0] } }; var next = new FarResult { Zones = zone };
        FarSettled Then(FarResult q, FarZone[] now) => FarExploreRules.Freed(q, FarExploreRules.Settle(new FarEnd[0], q.Level, true, now, null, null, 0f), now);
        Check(Then(ran, zone).Kind == FarSettleKind.SearchAgain && Then(ran, zone).Level == 0 && Then(next, zone).Kind == FarSettleKind.SearchAgain && Then(next, zone).Level == 2 && Then(ran, ran.Zones).Level == 1,
            "FE8-6-1. a zone let go during the look: looked for with the zones there are now before more are given up, and only once");
        Check(!FarExploreRules.Reopened(Up(0), 7, 500f) && !FarExploreRules.Reopened(Up(0), 8, 129f) && FarExploreRules.Reopened(Up(0), 8, 130f), "FE nothing found is looked at again once the map changed, 30 s after at the earliest");
        var spots = new List<FarBlock> { new FarBlock { Until = 10f }, new FarBlock { Until = 100f } }; FarExploreRules.Forget(spots, 251f);
        Check(spots.Count == 1 && spots[0].Until == 100f, "FE a blocked spot is told of for four minutes after it is let go");

        var a = new FarZone(50, 0, 6, FarZoneKind.Block); var b = new FarZone(90, 0, 20, FarZoneKind.Down);
        var r = new FarResult { Start = (0, 0), Seen = 1000, Gen = 1, Zones = new[] { a } };
        bool St(int x, int seen, int gen, bool nothing, params FarZone[] now) => FarExploreRules.Stale(r, (x, 0), seen, gen, now, nothing);
        Check(!St(32, 2024, 1, false, a) && St(33, 1000, 1, false, a) && St(0, 2025, 1, false, a) && St(0, 1000, 2, false, a) && St(0, 1000, 1, false, a, b) && !St(0, 1000, 1, false) && St(0, 1000, 1, true) && FarExploreRules.Stale(null, (0, 0), 0, 0, new FarZone[0], false),
            "FE a result is looked for anew after 32 tiles, 1024 more seen tiles, another map or one more danger zone; one zone less only when nothing was left to go to (FE8-6-1)");
    }
}
