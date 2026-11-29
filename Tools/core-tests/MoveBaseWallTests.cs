// MBW: 이동기지벽 (2026-11-17, 사용자 결정 via HEAD 2026-11-16: "기지는 다 공통으로 쓰는 것이라 내 벽·네 벽 개념이 없다", "기지에서 나갈
// 길이 벽뿐이면 그냥 파고 나가야지"; investigate-4d.md). 4d: Claude in Gemini's dirt ring — the map verdict's way was safe (the G15
// filter, on a stale map), but the dig skill planned the real way again with only the walls someone else made closed and dug the
// ring. Now the move rules plan, check and walk with the gather side's judgment (Core/AIBaseWalls.cs, commit 3b5e79e3):
//   exec      a goto / explore whose way round by the door is long: the walk (closed by the band) goes round, no ring wall broken;
//             with nothing closed (before) it digs straight through the ring
//   outer     a double ring's outer layer is a base wall (the old G15 filter: only the layer next to the room)
//   chest     the ring cell behind a chest by the wall is a base wall (the old filter: not next to an inside tile)
//   own       this character's own plan is protected too (the old filter left its own plan out)
//   trapped   sealed in, no way out without breaking a base wall: nothing closed, the walk digs out; the map verdict offers its digs
//             past the ring (the trapped line); a door out: not trapped, nothing offered past the ring
//   gate      the walk closer is on while the move rules walk (not a user's /ai dig), off as before
//   wiring    the one base hook for the move walks (TunnelSkill.BaseCloseFor), the move side's trapped key opens it, the map verdict's
//             band filter and trapped read, the blind dig's check, the way round someone else's walls, the view read before the verdict
using System;
using System.Collections.Generic;
using System.Linq;

public static class MoveBaseWallTests
{
    public static void Run() { Exec(); Outer(); Chest(); Own(); Trapped(); Verdict(); Gate(); Wiring(); SecondBase(); Rows(); Escalation(); OwnEdge(); Review2(); AnyWalk(); FightDig(); MineBand(); Review6(); Review8(); }

    // ---- the scene: a room x 0..8, y 0..8; a dirt ring two layers thick (Chebyshev 1..2 from the room); open ground round it to 12
    // (the box's edge rock); a door through both layers at (4,-1)/(4,-2) when asked; a chest at (8,4) when asked (an object: blocked)
    sealed class World
    {
        public bool Door, ChestAt, ObjGap;   // ObjGap (검수 1 중3): the door's two cells hold objects instead (not walls, not walkable)
        public bool Blocked((int x, int y) c) => ObjGap && c.x == 4 && (c.y == -1 || c.y == -2);
        public static int Ring(int x, int y) { int dx = Math.Max(0 - x, x - 8), dy = Math.Max(0 - y, y - 8); return Math.Max(Math.Max(dx, dy), 0); }
        public bool In((int x, int y) c) => Ring(c.x, c.y) <= 12;
        public bool Wall((int x, int y) c)
        {
            if (!In(c)) return true;
            if (ChestAt && c == (8, 4)) return true;
            if ((Door || ObjGap) && c.x == 4 && (c.y == -1 || c.y == -2)) return false;
            int r = Ring(c.x, c.y);
            return r == 1 || r == 2;
        }
        public int State(int x, int y) { int r = Ring(x, y); if (r > 12) return -1; return Wall((x, y)) || Blocked((x, y)) ? 0 : 1; }
    }
    static List<(int x, int y)> Inside(World w)
    {
        var l = new List<(int x, int y)>();
        for (int x = 0; x <= 8; x++) for (int y = 0; y <= 8; y++) if (!(w.ChestAt && (x, y) == (8, 4))) l.Add((x, y));
        return l;
    }
    static List<BasePlanMap> Plans(World w, string who = "gemini") => new List<BasePlanMap> { BasePlanMap.From(Inside(w), null, null, null, who) };

    // the dig skill's planner in small (AITunnel: a step 1, a wall 3 more, a closed wall no way): the tiles after the start, each a wall or not
    static List<(int x, int y, bool wall)> Plan(World w, (int x, int y) s, (int x, int y) t, Func<(int x, int y), bool> closed)
    {
        var dist = new Dictionary<(int x, int y), int> { [s] = 0 }; var from = new Dictionary<(int x, int y), (int x, int y)>();
        var q = new SortedSet<(int d, int x, int y)> { (0, s.x, s.y) };
        while (q.Count > 0)
        {
            var m = q.Min; q.Remove(m); var c = (m.x, m.y);
            if (c == t) break;
            if (m.d > dist[c]) continue;
            foreach (var n in new[] { (c.Item1 + 1, c.Item2), (c.Item1 - 1, c.Item2), (c.Item1, c.Item2 + 1), (c.Item1, c.Item2 - 1) })
            {
                if (!w.In(n) || w.Blocked(n)) continue;
                bool wall = w.Wall(n);
                if (wall && closed != null && closed(n)) continue;
                int d = m.d + 1 + (wall ? 3 : 0);
                if (dist.TryGetValue(n, out int old) && old <= d) continue;
                dist[n] = d; from[n] = c; q.Add((d, n.Item1, n.Item2));
            }
        }
        if (!dist.ContainsKey(t)) return null;
        var path = new List<(int x, int y, bool wall)>();
        for (var c = t; c != s; c = from[c]) path.Add((c.x, c.y, w.Wall(c)));
        path.Reverse();
        return path;
    }
    // the walk's judgment at its start (AIBrain.BaseWalls.cs GatherBaseCloser for a move walk): the way out read (GatherBaseTrapped's
    // BasePlanMap.WayOut with the band), trapped (or the move side's trapped key: held), the closer
    static (string way, bool trapped, Func<(int x, int y), bool> close) WalkJudge(World w, List<BasePlanMap> plans, (int x, int y) me, bool moveTrappedKey = false)
    {
        var seen = new HashSet<(int x, int y)> { me }; var q = new Queue<(int x, int y)>(); q.Enqueue(me);
        while (q.Count > 0) { var c = q.Dequeue(); foreach (var n in new[] { (c.x + 1, c.y), (c.x - 1, c.y), (c.x, c.y + 1), (c.x, c.y - 1) }) if (w.In(n) && !w.Wall(n) && !w.Blocked(n) && seen.Add(n)) q.Enqueue(n); }
        Func<(int x, int y), bool> isWall = w.Wall;   // one reader for the whole judgment (the band's cache)
        string way = BasePlanMap.WayOut(plans, me.x, me.y, false, c => seen.Contains(c), c => w.In(c) && !w.Wall(c), null, isWall);
        bool trapped = moveTrappedKey || way != "" && BasePlanMap.Trapped(way, false);
        return (way, trapped, BasePlanMap.WalkCloser(plans, isWall, trapped));
    }
    static List<(int x, int y)> BaseBroken(List<(int x, int y, bool wall)> path, List<BasePlanMap> plans, World w)
    {
        Func<(int x, int y), bool> isWall = w.Wall;
        return path == null ? new List<(int x, int y)>() : path.Where(t => t.wall && BasePlanMap.InAnyBaseWall(plans, t.x, t.y, isWall)).Select(t => (t.x, t.y)).ToList();
    }

    // ---- exec: in the room by its east wall, a goto east of the ring; the door is on the south side (the way round ~2x longer)
    static void Exec()
    {
        var w = new World { Door = true }; var plans = Plans(w); var me = (8, 4); var goal = (15, 4);
        var before = Plan(w, me, goal, null);
        var j = WalkJudge(w, plans, me);
        var after = Plan(w, me, goal, j.close);
        var bb = BaseBroken(before, plans, w); var ab = BaseBroken(after, plans, w);
        Program.Check(bb.Count == 2 && bb.Contains((9, 4)) && bb.Contains((10, 4)) && j.way == "walkout" && !j.trapped && j.close != null && after != null && ab.Count == 0
            && after.Any(t => (t.x, t.y) == (4, -2)) && after.Count > 2 * before.Count && after[after.Count - 1].x == 15,
            $"MBW-exec: a goto east of Gemini's dirt ring from the room — before: the walk dug {string.Join(" ", bb)} ({before.Count} tiles); now the way out is '{j.way}', not trapped, the walk closes the base walls and goes round by the south door ({after.Count} tiles, base walls broken {ab.Count})");
    }

    // ---- outer: the double ring's outer layer — a base wall now (the old G15 filter: the layer next to the room only)
    static void Outer()
    {
        var w = new World(); var plans = Plans(w); Func<(int x, int y), bool> isWall = w.Wall;
        bool inner = BasePlanMap.InAnyBaseWall(plans, 9, 4, isWall), outer = BasePlanMap.InAnyBaseWall(plans, 10, 4, isWall), corner = BasePlanMap.InAnyBaseWall(plans, 10, 10, isWall);
        bool oldOuter = MoveStepRules.OthersPlanWall(plans, "claude", 10, 4), oldInner = MoveStepRules.OthersPlanWall(plans, "claude", 9, 4);
        // from outside: east of the ring to west of it, the door shut — the walk with the band closed goes round the ring
        var j = WalkJudge(w, plans, (14, 4)); var p = Plan(w, (14, 4), (-6, 4), j.close);
        Program.Check(inner && outer && corner && !oldOuter && oldInner && j.way == "" && !j.trapped && p != null && BaseBroken(p, plans, w).Count == 0,
            $"MBW-outer: inner {inner}, outer {outer}, outer corner {corner} are base walls (the old filter: outer {oldOuter}, inner {oldInner}); from outside (not in a base: '{j.way}') the walk goes round the ring ({p?.Count} tiles, base walls broken {BaseBroken(p, plans, w).Count})");
    }

    // ---- chest: a chest by the east wall (8,4) — the plan's inside has a hole there; the ring cell behind it (9,4)
    static void Chest()
    {
        var w = new World { Door = true, ChestAt = true }; var plans = Plans(w); Func<(int x, int y), bool> isWall = w.Wall;
        bool behind = BasePlanMap.InAnyBaseWall(plans, 9, 4, isWall), old = MoveStepRules.OthersPlanWall(plans, "claude", 9, 4);
        // standing north of the chest, the goal east: before, the walk breaks the ring beside the chest; now it goes round by the door
        var me = (8, 5); var before = Plan(w, me, (15, 4), null); var j = WalkJudge(w, plans, me); var after = Plan(w, me, (15, 4), j.close);
        Program.Check(behind && !old && BaseBroken(before, plans, w).Count > 0 && !j.trapped && after != null && BaseBroken(after, plans, w).Count == 0,
            $"MBW-chest: the ring cell behind a chest is a base wall ({behind}; the old filter {old}) — before the walk broke {string.Join(" ", BaseBroken(before, plans, w))}, now none ({BaseBroken(after, plans, w).Count})");
    }

    // ---- own: Claude's own plan — the old filter left it out (PlanOf), the shared judgment does not
    static void Own()
    {
        var w = new World { Door = true }; var plans = Plans(w, "claude"); Func<(int x, int y), bool> isWall = w.Wall;
        bool old = MoveStepRules.OthersPlanWall(plans, "claude", 9, 4), now = BasePlanMap.InAnyBaseWall(plans, 9, 4, isWall);
        var j = WalkJudge(w, plans, (8, 4)); var after = Plan(w, (8, 4), (15, 4), j.close);
        Program.Check(!old && now && j.close != null && BaseBroken(after, plans, w).Count == 0,
            $"MBW-own: Claude's own ring — the old filter {old}, the shared judgment {now}; the walk keeps it closed too (base walls broken {BaseBroken(after, plans, w).Count})");
    }

    // ---- trapped: sealed in (no door) — the way out is none, nothing closed, the walk digs out; the move side's trapped key too
    static void Trapped()
    {
        var w = new World(); var plans = Plans(w);
        var j = WalkJudge(w, plans, (8, 4)); var p = Plan(w, (8, 4), (15, 4), j.close);
        var k = WalkJudge(new World { Door = true }, plans, (8, 4), moveTrappedKey: true);
        Program.Check(j.way == "none" && j.trapped && j.close == null && p != null && BaseBroken(p, plans, w).Count == 2 && k.trapped && k.close == null,
            $"MBW-trapped: sealed in Gemini's ring — way out '{j.way}', trapped, nothing closed, the walk digs out through {string.Join(" ", BaseBroken(p, plans, w))}; a walk of a dig offered trapped (the move side's key) is open too ({k.close == null})");
    }

    // ---- the map verdict (AIBrain.Candidates.Explore.cs JudgeDigs' form): the band filter of every plan, within a base's reach with no
    // dig the look without it, trapped = the shared way-out read; the trapped digs offered through Pick
    static (int with, int without, string way, bool trapped, List<AIExploreJudge.Dig> picked) Judge(World w, List<BasePlanMap> plans, (int x, int y) me, BasePlanMap ownPlan = null, bool held = false, bool oldEdge = false)
    {
        var lk = AIExploreJudge.LookFrom(new AITravelRules.Cell(me.x, me.y), c => w.State(c.X, c.Y), 24);
        Func<(int x, int y), bool> bandWall = w.Wall;
        bool planFilter = true, edgeRule = true;
        Func<AITravelRules.Cell, int> hits = c => !w.Wall((c.X, c.Y)) ? 0 : edgeRule && ownPlan != null && ownPlan.Near(c.X, c.Y) ? 0 : planFilter && BasePlanMap.InAnyBaseWall(plans, c.X, c.Y, bandWall) ? 0 : 1;
        var digs = lk.Digs(hits, MoveStepRules.JudgeKeyOthers(1, plans, "", true)); int with = digs.Count, without = 0; string way = ""; bool trapped = false;
        if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(plans, me.x, me.y))
        {
            planFilter = false; edgeRule = oldEdge;   // 검수 1 하1: the trapped look lets go of the own edge too (oldEdge: as before the fix)
            var w0 = lk.Digs(hits, MoveStepRules.JudgeKeyTrapped(1)); without = w0.Count;
            if (without > 0) way = BasePlanMap.WayOut(plans, me.x, me.y, lk.Walk.New, c => lk.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => lk.State(new AITravelRules.Cell(c.x, c.y)) == 1, new List<(int x, int y)>(), bandWall);
            trapped = without > 0 && (BasePlanMap.Trapped(way, false) || held && way == "wallout");
            if (trapped) digs = MoveStepRules.JudgeDigsOffered(digs, w0, trapped);
        }
        return (with, without, way, trapped, AIExploreJudge.Pick(digs, false, lk.Walk.New));
    }
    static void Verdict()
    {
        // sealed in (own plan: whoever's base it is) — no dig with the band, trapped: the digs past the ring offered (the fewest walls: 2)
        var w = new World(); var ownPlans = Plans(w, "claude"); var own = Judge(w, ownPlans, (4, 4), ownPlan: ownPlans[0]); var gem = Judge(w, Plans(w), (4, 4));   // 검수 1 하6: the own edge rule in, let go only in the trapped look
        Program.Check(own.with == 0 && own.without > 0 && own.way == "none" && own.trapped && own.picked.Count > 0 && own.picked[0].Walls == 2
            && gem.trapped && gem.picked.Count > 0,
            $"MBW-verdict trapped: sealed in (own plan {own.trapped}, Gemini's {gem.trapped}) — no dig past the band ({own.with}), the look without it {own.without}, way out '{own.way}': its digs offered ({own.picked.Count}, first walls {(own.picked.Count > 0 ? own.picked[0].Walls : -1)})");
        // a door out: the walk leaves — no dig through the ring offered
        var wd = new World { Door = true }; var dr = Judge(wd, Plans(wd), (4, 4));
        Program.Check(!dr.trapped && dr.way != "none",
            $"MBW-verdict door: a door out — not trapped ({dr.way}), the band stays closed ({dr.picked.Count} digs, none past the ring)");
        // the line live checks read stays as it was
        string ex = Src("AIBrain.Candidates.Explore.cs");
        Program.Check(ex.Contains("AIPlayerSpikeMod.Log($\"BRAIN: explore-judge at ({me.x},{me.y}): no way out on foot — dig ways past the base perimeter offered (trapped, {without})\");"),
            "MBW-verdict line: 'BRAIN: explore-judge at (x,y): no way out on foot — dig ways past the base perimeter offered (trapped, n)' as before");
    }

    // ---- gate: the move walk's closer is on while the move rules walk, not for a user's /ai dig; off: the gather gate alone, as before
    static void Gate()
    {
        Program.Check(BasePlanMap.MoveWalkCloseOn(true, false) && !BasePlanMap.MoveWalkCloseOn(true, true) && !BasePlanMap.MoveWalkCloseOn(false, false) && !BasePlanMap.MoveWalkCloseOn(false, true),
            "MBW-gate: the move rules walk and not a user's /ai dig — the base walls closed; the move rules not walking — the gather gate alone (as before)");
    }

    // ======== 검수 1 고침 (review-1.md) ========
    // ---- 중1: trapped in Gemini's sealed ring A, the goal inside a second base B (a dirt ring with a door on its far side). The walk
    // replans every step (as TunnelSkill.NextStep) with the one closer it took at its start. Before: nothing closed for the whole walk —
    // it digs out of A and then into B's ring. Now (BasePlanMap.TrappedWalkCloser): open until the body stands out of every base's
    // reach, then every band closed — out of A, round B to its door
    sealed class Two
    {
        public readonly HashSet<(int x, int y)> Broken = new HashSet<(int x, int y)>();
        static int RingOf(int x, int y, int x0) { int dx = Math.Max(x0 - x, x - (x0 + 8)), dy = Math.Max(0 - y, y - 8); return Math.Max(Math.Max(dx, dy), 0); }
        public bool In((int x, int y) c) => c.x >= -12 && c.x <= 52 && c.y >= -12 && c.y <= 20;
        public bool Wall((int x, int y) c)
        {
            if (!In(c)) return true;
            if (Broken.Contains(c)) return false;
            if (c.y == 4 && (c.x == 39 || c.x == 40)) return false;   // B's door, east
            int a = RingOf(c.x, c.y, 0), b = RingOf(c.x, c.y, 30);
            return a == 1 || a == 2 || b == 1 || b == 2;
        }
        public static List<(int x, int y)> Room(int x0) { var l = new List<(int x, int y)>(); for (int x = x0; x <= x0 + 8; x++) for (int y = 0; y <= 8; y++) l.Add((x, y)); return l; }
    }
    static List<(int x, int y, bool wall)> Plan2(Two w, (int x, int y) s, (int x, int y) t, Func<(int x, int y), bool> closed)
    {
        var dist = new Dictionary<(int x, int y), int> { [s] = 0 }; var from = new Dictionary<(int x, int y), (int x, int y)>();
        var q = new SortedSet<(int d, int x, int y)> { (0, s.x, s.y) };
        while (q.Count > 0)
        {
            var m = q.Min; q.Remove(m); var c = (m.x, m.y);
            if (c == t) break;
            if (m.d > dist[c]) continue;
            foreach (var n in new[] { (c.Item1 + 1, c.Item2), (c.Item1 - 1, c.Item2), (c.Item1, c.Item2 + 1), (c.Item1, c.Item2 - 1) })
            {
                if (!w.In(n)) continue;
                bool wall = w.Wall(n);
                if (wall && closed != null && closed(n)) continue;
                int d = m.d + 1 + (wall ? 3 : 0);
                if (dist.TryGetValue(n, out int old) && old <= d) continue;
                dist[n] = d; from[n] = c; q.Add((d, n.Item1, n.Item2));
            }
        }
        if (!dist.ContainsKey(t)) return null;
        var path = new List<(int x, int y, bool wall)>();
        for (var c = t; c != s; c = from[c]) path.Add((c.x, c.y, w.Wall(c)));
        path.Reverse();
        return path;
    }
    static (bool arrived, List<(int x, int y)> brokeA, List<(int x, int y)> brokeB, bool said) WalkTwo(bool fixedCloser)
    {
        var w = new Two();
        var plans = new List<BasePlanMap> { BasePlanMap.From(Two.Room(0), null, null, null, "gemini"), BasePlanMap.From(Two.Room(30), null, null, null, "claude") };
        Func<(int x, int y), bool> isWall = w.Wall;
        (int x, int y) pos = (4, 4), goal = (34, 4); bool said = false;
        // the walk's start: trapped in A (WayOut none) — before the fix nothing closed (WalkCloser null), now the trapped walk's closer
        Func<(int x, int y), bool> close = fixedCloser ? BasePlanMap.TrappedWalkCloser(plans, isWall, () => pos, () => said = true) : BasePlanMap.WalkCloser(plans, isWall, true);
        var a = new List<(int x, int y)>(); var b = new List<(int x, int y)>();
        for (int step = 0; step < 400 && pos != goal; step++)
        {
            var path = Plan2(w, pos, goal, close);
            if (path == null) break;
            var n = path[0];
            if (n.wall) { if (plans[0].BaseWallCell(n.x, n.y, isWall)) a.Add((n.x, n.y)); if (plans[1].BaseWallCell(n.x, n.y, isWall)) b.Add((n.x, n.y)); w.Broken.Add((n.x, n.y)); }
            pos = (n.x, n.y);
        }
        return (pos == goal, a, b, said);
    }
    static void SecondBase()
    {
        var before = WalkTwo(false); var now = WalkTwo(true);
        Program.Check(before.arrived && before.brokeA.Count > 0 && before.brokeB.Count > 0 && now.arrived && now.brokeA.Count > 0 && now.brokeB.Count == 0 && now.said,
            $"MBW-1 중1: trapped in Gemini's ring, the goal in a second base — before, the walk dug out of A ({string.Join(" ", before.brokeA)}) and into B ({string.Join(" ", before.brokeB)}); now it digs out of A ({string.Join(" ", now.brokeA)}), the bands close again once out ({now.said}) and it walks round B to its door (B's walls broken {now.brokeB.Count})");
        bool noPlan = BasePlanMap.TrappedWalkCloser(null, c => true, () => (0, 0)) == null;
        Program.Check(noPlan, "MBW-1 중1: no plan — no closer (as WalkCloser)");
    }

    // ---- 중2: a destination row past a base wall is not picked (the walk keeps the band closed); 'break one wall someone else made and
    // put it back' never past a base wall; the way round past a base wall is taken however long (source); a walk refused for the base walls
    // leaves that choice out BaseStopExcludeSeconds, not the usual FailExcludeSeconds (no pick-fail loop every 45 s)
    static MoveRunRow DestRow(int others, int baseWalls, bool canClose)
        => new MoveRunRow { Kind = "dig", Key = "dig:0,50", ExKey = "dig:0,50", X = 0, Y = 50, Dist = 30, Progress = true, Dest = true, DestSteps = 30, DestWalls = 1,
            OthersWalls = others, OthersAt = others > 0 ? "(0,40)" : "", OthersCanClose = canClose, OthersObj = canClose ? 1234 : 0, BandWalls = baseWalls, BandAt = baseWalls > 0 ? "(0,40)" : "" };
    static MoveRunFacts Home(float now) => new MoveRunFacts { Step = GoalKind.Home, Now = now, X = 0, Y = 0, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = -1f, RunningKey = "", SeenCells = 100,
        HasDest = true, DestX = 0f, DestY = 52f, DestLabel = "시험 장소", BlocksInBag = 10 };
    static List<MoveRow> Rows(params MoveRow[] r) => new List<MoveRow>(r);
    static MoveRow Wait() => new MoveRow { Kind = "wait", Key = "wait", ExKey = "wait" };
    static void Rows()
    {
        var P = MoveRunParams.Default;
        DigFillRules.On = false;   // 기지벽 파고메우기 커밋 4: these are the digfill.off rules (as before); digfill on below
        var ctl = new MoveRunState(302).Decide(Rows(DestRow(1, 0, true), Wait()), Home(0f), P);
        var both = new MoveRunState(302).Decide(Rows(DestRow(1, 1, true), Wait()), Home(0f), P);
        var baseOnly = new MoveRunState(303).Decide(Rows(DestRow(0, 1, false), Wait()), Home(0f), P);
        var clean = new MoveRunState(304).Decide(Rows(DestRow(0, 0, false), Wait()), Home(0f), P);
        Program.Check(ctl.Index == 0 && ctl.Rule == "M-남의벽지나다시막음" && both.Index != 0 && both.Rule != "M-남의벽지나다시막음" && baseOnly.Index != 0 && clean.Index == 0,
            $"MBW-2 중2 rows (digfill.off): one wall someone else made, its block at hand — broken and put back ({ctl.Rule}); the same row past a base wall too — not ({both.Rule}); a row past a base wall only — not picked ({baseOnly.Rule}); a clean row — picked ({clean.Rule})");
        DigFillRules.On = true;
        var baseOn = new MoveRunState(303).Decide(Rows(DestRow(0, 1, false), Wait()), Home(0f), P);
        Program.Check(baseOn.Index == 0 && baseOn.Rule == "M-목적지로" && baseOn.Why.Contains("기지 벽을 파고 지나간 뒤 메우는 선택지 1개"),
            $"MBW-2 기지벽 파고메우기 커밋 4 (B8): digfill on — a row past a base wall only is picked (its walk digs and fills; {baseOn.Rule}), the step note says it as a fact");
        Program.Check(MoveStepRules.NoWayWhy(true, true, false, true) == MoveStepRules.NoWayBaseWall && MoveStepRules.NoWayWhy(true, true, false) == MoveStepRules.NoWayOthersWall
            && MoveStepRules.NoWayWhy(true, true, true, true) == null && MoveStepRules.NoWayWhy(false, true, false, true) == MoveStepRules.NoWayBlocked
            && GatherNoWay.Of(new Dictionary<string, string> { ["dig:1,1"] = MoveStepRules.NoWayBaseWall }, null, k => false).OthersOres.Count == 0,
            "MBW-2 중2 tag: no way closed past a base wall — baseWall (not othersWall, not read upward by the gather side); a way closed — none");
        // the end: refused for the base walls — left out BaseStopExcludeSeconds
        var st = new MoveRunState(305);
        var p0 = st.Decide(Rows(DestRow(0, 0, false), Wait()), Home(0f), P);
        st.NoteEnd(p0.Index == 0 ? st.CommitRunKey : "", 1, BasePlanMap.BaseClosedStop + " — 기지 벽은 파지 않음: 길 없음", 1f, P);
        var p1 = st.Decide(Rows(DestRow(0, 0, false), Wait()), Home(1f + P.FailExcludeSeconds + 5f), P);
        var p2 = st.Decide(Rows(DestRow(0, 0, false), Wait()), Home(1f + P.BaseStopExcludeSeconds + 5f), P);
        Program.Check(p0.Index == 0 && p1.Index != 0 && p2.Index == 0 && P.BaseStopExcludeSeconds > P.FailExcludeSeconds && MoveRunState.BaseStopEnd("x " + BasePlanMap.BaseClosedStop) && !MoveRunState.BaseStopEnd("길 없음"),
            $"MBW-2 중2 end: a walk refused for the base walls — the choice left out {P.BaseStopExcludeSeconds:F0}s (past {P.FailExcludeSeconds:F0}s: {p1.Rule}; after: {p2.Rule})");
        string ms = Src("AIBrain.MoveScript.cs");
        Program.Check(ms.Contains("if ((r.OthersWalls > 0 || r.BandWalls > 0) && !c.digDetour) MoveOthersRound(server, player, r, c, way, ref craftable);")
            && ms.Contains("r.OthersCanClose = r.OthersWalls == 1 && r.BandWalls == 0 && obj != ObjectID.None")
            && ms.Contains("if (rd.Plan != null && r.BandWalls == 0 && !AIDetonateRules.AvoidWayOk(")
            && ms.Contains("try { at = MoveClosedAt(server, player, plan, out baseOn); }") && ms.Contains("try { at = MoveClosedAt(server, player, plan, out _); }")
            && ms.Contains("MoveBaseOn(server, player, way, r);") && ms.Contains("MoveBaseOn(server, player, dp, r);"),
            "MBW-2 중2 wiring: the destination rows and the watch's way out count the base walls on their way, the closed search wakes for them, the way round past them any length, no break-one past them");
    }

    // ---- 중3: the trapped search reads an object cell as passable (BasePlanMap.WallOut, kept as the gather side has it) — a sealed ring
    // whose only gap holds objects reads "wallout": not trapped, the band closed, the walk finds no way. Two base wall stops in a row with
    // "wallout" at the walk's start make the move side hold it trapped (BaseStopEscalation): the verdict offers the dig out then
    static void Escalation()
    {
        var e = new BaseStopEscalation();
        bool one = e.End("c", true, "wallout", 0f), held1 = e.Held("c", 1f), two = e.End("c", true, "wallout", 2f), due = e.NeedsCheck("c", 2.5f), beforeCheck = e.Held("c", 2.5f);
        e.Confirm("c", 2.5f); bool held2 = e.Held("c", 3f) && !e.NeedsCheck("c", 3f), late = e.Held("c", 3f + BaseStopEscalation.Seconds);   // 검수 2 중A: held only after the check found no way
        var e2 = new BaseStopEscalation(); e2.End("c", true, "wallout", 0f); e2.End("c", false, "", 1f); e2.End("c", true, "wallout", 2f); bool reset = !e2.Held("c", 3f);
        var e3 = new BaseStopEscalation(); e3.End("c", true, "walknew", 0f); e3.End("c", true, "walknew", 1f); bool other = !e3.Held("c", 2f);
        var e4 = new BaseStopEscalation(); e4.End("c", true, "wallout", 0f); e4.End("c", true, "wallout", 1f); e4.Out("c"); bool cleared = !e4.Held("c", 2f) && !e4.Held("d", 2f);
        // 검수 2 중A: a walk into another base (not getting out) refused for its band never counts; a way found at the check — not held
        var e5 = new BaseStopEscalation(); e5.End("c", true, "wallout", 0f, false); e5.End("c", true, "wallout", 1f, false); bool into = !e5.NeedsCheck("c", 2f) && !e5.Held("c", 2f) && e5.Count("c") == 0;
        var e6 = new BaseStopEscalation(); e6.End("c", true, "wallout", 0f); e6.End("c", true, "wallout", 1f); bool chk = e6.NeedsCheck("c", 2f); e6.Out("c"); bool wayFound = chk && !e6.Held("c", 3f) && !e6.NeedsCheck("c", 3f);
        Program.Check(!one && !held1 && two && due && !beforeCheck && held2 && !late && reset && other && cleared && into && wayFound,
            $"MBW-3 중3 escalation: one base wall stop — not held; two in a row getting out with wallout — checked first ({due}), held only with no way ({held2}) for {BaseStopEscalation.Seconds:F0}s; another end between resets ({reset}); another way-out read does not count ({other}); out of the base clears ({cleared}); 검수 2 중A — walks into another base never count ({into}), a way found at the check is not held ({wayFound})");
        var w = new World { ObjGap = true }; var plans = Plans(w);
        var j = WalkJudge(w, plans, (4, 4)); var p = Plan(w, (4, 4), (4, -6), j.close);
        var v0 = Judge(w, plans, (4, 4)); var v1 = Judge(w, plans, (4, 4), held: true);
        Program.Check(j.way == "wallout" && !j.trapped && p == null && v0.way == "wallout" && !v0.trapped && v0.picked.Count == 0 && v1.trapped && v1.picked.Count > 0,
            $"MBW-3 중3 scene: the gap full of objects — way out '{j.way}' (the search walks through objects), not trapped, the walk finds no way ({p == null}); the verdict offers nothing ({v0.picked.Count}); held after the stops — trapped, the dig out offered ({v1.picked.Count})");
        string bw = Src("AIBrain.BaseWalls.cs"), ms = Src("AIBrain.MoveScript.cs");
        Program.Check(bw.Contains("bool escalated = move && MoveBaseStopHeldFor(server, player, f);") && bw.Contains("bool trapped = f.InBase && (BasePlanMap.Trapped(f.BaseWayOut ?? \"\", held) || MoveBaseStopHeldFor(server, player, f));")
            && bw.Contains("if (move && sk != null) _mbWalkOut[MbWho] = (sk.Key, f.BaseWayOut ?? \"\", f.InBase && !BasePlanMap.InAnyReach(plans, sk.Target.x, sk.Target.y), sk.Target);")
            && bw.Contains("if (_mbEsc.End(who, stop, w.way, UnityEngine.Time.realtimeSinceStartup, w.getOut))")
            && bw.Contains("|| w.key != s.Key) { _mbEsc.Out(who); return; }") && bw.Contains("if (_mbEsc.NeedsCheck(who, now)) MoveBaseStopCheck(server, player, who, now);")
            && bw.Contains("tk = AIBodyPlans.Begin(\"move.basestop\", AITunnel.BeginBodyPlan(server, player, bp, t, -1, false, false, false, false, close)") && bw.Contains("way = tk.Result != null;")   // 모드성능 S5: on the path worker
            && ms.Contains("try { MoveBaseStopEnd(s, endStatus); }"),
            "MBW-3 중3 wiring: a move walk's start notes its way-out read, its end counts; the walk's closer, the rows' band and the verdict read the held");
    }

    // ---- 하1: sealed in Claude's own ring (its own edge rule: AIEdge.OpensEdge) — before, the trapped look kept the own edge closed:
    // no dig without the band either, not trapped, nothing; now the trapped look lets go of it and the walk of that dig opens the edge
    static void OwnEdge()
    {
        var w = new World(); var plans = Plans(w, "claude");
        var now = Judge(w, plans, (4, 4), ownPlan: plans[0]); var old = Judge(w, plans, (4, 4), ownPlan: plans[0], oldEdge: true);
        string tn = Src("AITunnel.cs"), bw = Src("AIBrain.BaseWalls.cs");
        bool wired = tn.Contains("if (!_allowEdge && TrappedEdgeFor != null && TrappedEdgeFor(server, player, this)) { _allowEdge = true; EdgeOk = null;")
            && tn.IndexOf("if (!_allowEdge && TrappedEdgeFor != null", StringComparison.Ordinal) < tn.IndexOf("var plan = AITunnel.Plan(server, player, _target, out string why, -1, _allowEdge, false, WalkOnly, AvoidExplosive, CloseWall);", StringComparison.Ordinal)
            && bw.Contains("=> sk != null && !sk.UserCommand && AIEdge.PlanActive && MoveRulesWalk && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);");
        Program.Check(now.trapped && now.picked.Count > 0 && now.picked[0].Walls == 2 && !old.trapped && old.without == 0 && wired,
            $"MBW-4 하1: sealed in its own ring — the trapped look lets go of the own edge ({now.picked.Count} digs, walls {(now.picked.Count > 0 ? now.picked[0].Walls : -1)}; before: none without the band {old.without}); the trapped dig's walk opens the edge, its key kept ({wired})");
        // 하2 · 하3 · 하4 (source): the edge way row not offered while the bands are closed; one wall reader a frame; the view forced after a jump
        string ab = Src("AIBase.cs"), ap = Src("AIPlaces.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        Program.Check(ab.Contains("var altH = AIBrain.MoveDetourOff(server, player) ? null : AIPlaceGoal.DetourOption(plan, st,") && ap.Contains("var alt = AIBrain.MoveDetourOff(server, player) ? null : DetourOption(plan, st, t.Label,")
            && bw.Contains("internal static bool MoveDetourOff(World server, Entity player) => WalkBandOn && MoveBaseBand(server, player) != null;")   // 검수 2 중3: as 3dfeb954 (digfill on too)
            && ex.Contains("bandWall = AIBrain.MoveWallReader(server);") && ex.Contains("AITravel.ObserveView(server, player, AIBrain.JudgeViewMoved(me));")
            && bw.Contains("math.cmax(math.abs(last - me)) > 2;"),
            "MBW-5 하2·하3·하4: the edge way row not offered while the move rules keep the bands closed; the verdict, the band and a move walk share the frame's wall reader; the view read forced after the body jumped more than 2 tiles");
    }

    // ======== 검수 2 고침 (review-2.md) ========
    static void Review2()
    {
        // 중A: what counts — a walk getting OUT (the body within a base's reach, its target out of every reach); a goto into another base no
        var two = new Two(); var plans2 = new List<BasePlanMap> { BasePlanMap.From(Two.Room(0), null, null, null, "gemini"), BasePlanMap.From(Two.Room(30), null, null, null, "claude") };
        bool GetOut((int x, int y) me, (int x, int y) t) => BasePlanMap.InAnyReach(plans2, me.x, me.y) && !BasePlanMap.InAnyReach(plans2, t.x, t.y);
        bool intoB = GetOut((4, 4), (34, 4)), outOfA = GetOut((4, 4), (15, 4)), fromOutside = GetOut((20, 4), (15, 4));
        // … and the check before holding: one plan to that target with every band closed — a door out: a way (not held); sealed: none (held)
        var wd = new World { Door = true }; var pd = Plans(wd); var ws = new World(); var ps = Plans(ws);
        bool doorWay = Plan(wd, (4, 4), (4, -6), BasePlanMap.WalkCloser(pd, wd.Wall, false)) != null, sealedWay = Plan(ws, (4, 4), (4, -6), BasePlanMap.WalkCloser(ps, ws.Wall, false)) != null;
        Program.Check(!intoB && outOfA && !fromOutside && doorWay && !sealedWay,
            $"MBW-6 중A: counted only getting out (into another base {intoB}, out of A {outOfA}, from outside {fromOutside}); the check before holding — a way out with the bands closed (door {doorWay}) is not held, none (sealed {sealedWay}) is");
        // 중B: the rows' band reads the gather side's held dig-out as the walk does — held between two rings (new ground seen: walknew) opens it
        var w = new World(); var plans = Plans(w);
        Func<(int x, int y), bool> Band(string way, bool held) => BasePlanMap.WalkCloser(plans, w.Wall, BasePlanMap.Trapped(way, held));
        Program.Check(Band("walknew", true) == null && Band("walknew", false) != null && Band("none", false) == null && Band("wallout", true) != null,
            "MBW-7 중B: held and walknew — no band (the dig-out row stays); not held — closed; none — open; wallout — closed even held (as the walk)");
        // 하: re-closing by the start's bases — a near base (reach touching) does not keep the walk open
        var near = new List<BasePlanMap> { BasePlanMap.From(Two.Room(0), null, null, null, "a"), BasePlanMap.From(Two.Room(13), null, null, null, "b") };
        (int x, int y) pos = (4, 4); bool said = false;
        var cl = BasePlanMap.TrappedWalkCloser(near, c => true, () => pos, () => said = true);
        pos = (11, 4); bool atGap = cl((12, 4));   // out of A's reach (11 is 3 from A's room), within B's (11 is 2 from B's room)
        Program.Check(atGap && said && BasePlanMap.InAnyReach(near, 11, 4),
            $"MBW-8 하: out of the start base's reach while within a near base's — the bands closed again ({atGap}, told {said})");
        // 하: the 300 s leave-out let go (a way round found / a plan changed); the diagnostic line counts baseWall
        var P = MoveRunParams.Default; var st = new MoveRunState(306);
        var p0 = st.Decide(Rows(DestRow(0, 0, false), Wait()), Home(0f), P);
        st.NoteEnd(st.CommitRunKey, 1, BasePlanMap.BaseClosedStop, 1f, P);
        int n = st.ReleaseBaseStops("dig:0,50"); var p1 = st.Decide(Rows(DestRow(0, 0, false), Wait()), Home(2f + P.FailExcludeSeconds), P);
        string line = MoveNoWayLine.Key(new Dictionary<string, string> { ["dig:1,1"] = MoveStepRules.NoWayBaseWall }, 0), plain = MoveNoWayLine.Key(new Dictionary<string, string>(), 0);
        string ms = Src("AIBrain.MoveScript.cs");
        Program.Check(p0.Index == 0 && n == 1 && p1.Index == 0 && line.EndsWith(" base=1") && !plain.Contains("base=")
            && ms.Contains("MoveBaseStopRelease(r, c);") && ms.Contains("int n = changed ? run.St.ReleaseBaseStops() : r.OthersRound ? run.St.ReleaseBaseStops(r.ExKey) : 0;")
            && ms.Contains("var rd = MoveOthersRoundOf(server, player, c.tile, r.BandWalls > 0);"),
            $"MBW-9 하·중C: the base wall stop's leave-out let go ({n}, picked again {p1.Rule}); the diagnostic line '{line}' (none: '{plain}'); the row's round kept by PlanC's rule past a base wall, timed as move.round");
    }

    // ======== 하5 (HEAD 결정 2026-11-17, 사용자 "벽은 누구 것이든 안 팜") ========
    // every walk the gather script does not own closes the bands too — a fight's dig (TunnelSkill started in the combat mode: the move rules
    // do not walk then), a walk with movescript off; not a test hold, not a user's /ai dig; the gather script's walks keep their own gate
    static void AnyWalk()
    {
        bool fight = BasePlanMap.MoveWalkCloseOn(BasePlanMap.AnyWalkCloseOn(false, false, false), false);   // combat: MoveRulesWalk false, gather not in charge
        bool scriptOff = BasePlanMap.MoveWalkCloseOn(BasePlanMap.AnyWalkCloseOn(false, false, false), false);   // movescript off
        bool gatherOwn = BasePlanMap.AnyWalkCloseOn(false, true, false), held = BasePlanMap.AnyWalkCloseOn(false, false, true), user = BasePlanMap.MoveWalkCloseOn(BasePlanMap.AnyWalkCloseOn(false, false, false), true);
        bool rulesWalk = BasePlanMap.AnyWalkCloseOn(true, true, true);
        // a fight's dig from the room toward an enemy east of the ring, a door south: not trapped — round by the door; sealed — digs out
        var w = new World { Door = true }; var plans = Plans(w);
        var j = WalkJudge(w, plans, (8, 4)); var p = Plan(w, (8, 4), (15, 4), j.close);
        var ws = new World(); var ps = Plans(ws);
        (int x, int y) pos = (8, 4);
        var tc = BasePlanMap.TrappedWalkCloser(ps, ws.Wall, () => pos);   // the trapped move / fight walk's closer
        var pt = Plan(ws, pos, (15, 4), tc);
        Program.Check(fight && scriptOff && !gatherOwn && !held && !user && rulesWalk && !j.trapped && p != null && BaseBroken(p, plans, w).Count == 0 && pt != null && BaseBroken(pt, ps, ws).Count == 2,
            $"MBW-10 하5: a fight's dig and a walk with movescript off close the bands ({fight}, {scriptOff}); a gather-owned walk keeps its gate ({!gatherOwn}), a test hold and /ai dig close nothing; not trapped — the walk goes round by the door (base walls broken {BaseBroken(p, plans, w).Count}); trapped — it digs out ({BaseBroken(pt, ps, ws).Count})");
        string bw = Src("AIBrain.BaseWalls.cs");
        Program.Check(bw.Contains("bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);")
            && bw.Contains("internal static bool WalkBandOn => BasePlanMap.AnyWalkCloseOn(MoveRulesWalk, GatherScriptInCharge, AITestControl.Held);")
            && bw.Contains("if (!move && !BasePlanMap.GatherWalkCloseOn(GatherScriptInCharge, true, sk != null && sk.UserCommand)) return null;"),
            "MBW-10 하5 wiring: the one base hook — any walk not owned by the gather script (the move rules' closer), the gather script's walks by its own gate as before");
    }

    // ======== 검수 4 고침 (review-4.md) ========
    // 중1: a dig toward an enemy behind a dirt base ring (its walk keeps the band closed): no dig option, no edge way — a line in the blocked
    // targets; trapped (no band: MoveBaseBand null) the dig is offered. 하: the map verdict's band filter under the same gate
    static void FightDig()
    {
        var w = new World(); var plans = Plans(w);
        // the enemy in Gemini's sealed room, Claude outside east — the build's plan (nothing closed) breaks the ring
        var plan = Plan(w, (14, 4), (4, 4), null);
        Func<(int x, int y), bool> band = BasePlanMap.WalkCloser(plans, w.Wall, false), bandTrapped = BasePlanMap.WalkCloser(plans, w.Wall, true);
        string At(Func<(int x, int y), bool> b) { if (b == null) return null; foreach (var t in plan) if (t.wall && b((t.x, t.y))) return $"({t.x},{t.y})"; return null; }
        int offered = At(band) == null ? 1 : 0, offeredTrapped = At(bandTrapped) == null ? 1 : 0;
        string cb = Src("AIBrain.Candidates.Combat.cs"), bw = Src("AIBrain.BaseWalls.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        int gate = cb.IndexOf("string bandAt = plan != null && plan.walls.Count > 0 ? AIBrain.WalkBandAt(server, player, plan) : null;", StringComparison.Ordinal),
            stop = cb.IndexOf("if (bandAt != null) { blocks.Add($\"파 들어가기 — 적 {e.id} ({et.x},{et.y}): 기지 벽 {bandAt} 너머라 파지 않음\"); continue; }", StringComparison.Ordinal),
            dig = cb.IndexOf("lDig.Add(new AICandidate { kind = \"dig\", key = $\"dig:{et.x},{et.y}\"", StringComparison.Ordinal), alt = cb.IndexOf("var altE = AIPlaceGoal.DetourOption(plan, et,", StringComparison.Ordinal);
        bool wired = gate > 0 && stop > gate && dig > stop && alt > stop
            && bw.Contains("internal static bool WalkBandOn => BasePlanMap.AnyWalkCloseOn(MoveRulesWalk, GatherScriptInCharge, AITestControl.Held);")
            && bw.Contains("if (plan == null || !WalkBandOn) return null;")
            && ex.Contains("if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans();");
        Program.Check(offered == 0 && offeredTrapped == 1 && wired,
            $"MBW-11 검수 4 중1: the enemy behind Gemini's dirt ring — the dig and its edge way not offered (band at {At(band)}; offered {offered}), a line in the blocked targets; trapped — offered ({offeredTrapped}); the verdict's band filter under the walk's gate ({wired})");
    }

    // ======== MineSkill (HEAD 결정 2026-11-17, 사용자 "벽은 누구 것이든 안 팜") ========
    // a mine choice ("mine" action) does not stand and mine a base wall band cell unless trapped; the gate is the walk's (held during a test) and the gather script's own mines are left to its pick filter; edge repair material, a tunnel's own mining and /ai mine
    // are not checked
    static void MineBand()
    {
        var w = new World { Door = true }; var plans = Plans(w);
        string Refuse(bool gatherInCharge, bool bandOn, Func<(int x, int y), bool> band, (int x, int y) t)
            => gatherInCharge || !bandOn ? null : band != null && band(t) ? $"기지 벽 띠라 서서 캐지 않음 ({t.x},{t.y})" : null;   // AIBrain MoveMineRefuse in small
        var band = BasePlanMap.WalkCloser(plans, w.Wall, false);
        bool onBand = Refuse(false, true, band, (10, 4)) == "기지 벽 띠라 서서 캐지 않음 (10,4)", trapped = Refuse(false, true, BasePlanMap.WalkCloser(plans, w.Wall, true), (10, 4)) == null;
        bool far = Refuse(false, true, band, (12, 12)) == null, gatherOwn = Refuse(true, true, band, (10, 4)) == null;
        string ms = Src("AIMineSkill.cs"), ac = Src("AIActions.cs"), bw = Src("AIBrain.BaseWalls.cs"), tn = Src("AITunnel.cs"), cmd = Src("AIBody.Commands.cs"), ga = Src("AIGathering.cs");
        int chk = ms.IndexOf("if (BandGuard && BandRefuseFor != null)", StringComparison.Ordinal), sel = ms.IndexOf("if (!TryStandFor(tr, _target, pos, shut, standBlocked, out _stand))", StringComparison.Ordinal), data = ms.IndexOf("if (!AIWallData.TryGet(server, _wallTileset, out _hp, out _reduction, out _wallObj))", StringComparison.Ordinal);
        bool wired = chk > sel && data > chk && ms.Contains("if (no != null) { AIPlayerSpikeMod.Log($\"SKILL 캐기: {no}\"); Status = SkillStatus.Failed; Reason = no; return false; }")
            && ac.Contains("[\"mine\"] = new AIAction { Make = c => new MineSkill(c.tile, false) { BandGuard = true }, Stale = MineStale },")
            && ac.Contains("[\"edgemat\"] = new AIAction { Make = c => new MineSkill(c.tile, false), Stale = MineStale },")   // edge repair material: not checked
            && tn.Contains("_child = !brk ? new MineSkill(w.p, false) { NoPickupWait = !math.all(w.p == _target) }")   // the tunnel's own mining: its walk closes the bands
            && cmd.Contains("StartSkill(server, player, new MineSkill(new int2(x, z), false), now);")   // /ai mine: the user's
            && ga.Contains("case \"mine\": return new MineSkill(target.Tile, false);")   // a gather group's mine: the gather side's file, unchanged (its rows are filtered before the groups are made, 검수 6·7)
            && bw.Contains("if (GatherScriptInCharge || !WalkBandOn) return null;") && bw.Contains("MineSkill.BandRefuseFor = MoveMineRefuse;");
        Program.Check(onBand && trapped && far && gatherOwn && wired,
            $"MBW-12 MineSkill: a band cell refused ({onBand}), trapped — mined ({trapped}), a cell off the band ({far}); the gather script in charge — its pick filter, no check ({gatherOwn}); only the mine action is checked (edge material, the tunnel's mining, /ai mine, gather groups not) ({wired})");
    }

    // ======== 검수 6 고침 (review-6.md) ========
    sealed class Row { public string kind, key; public int x, y; public Row(string k, string ky, int a, int b) { kind = k; key = ky; x = a; y = b; } }
    static void Review6()
    {
        // 중1: the mine rows leave out a base wall band cell (the gather groups are made from those rows after); trapped — kept; the gather
        // script in charge — the rows as before (the helper returns first)
        var w = new World { Door = true }; var plans = Plans(w);
        List<Row> Rows() => new List<Row> { new Row("mine", "mine:10,4", 10, 4), new Row("mine", "mine:12,12", 12, 12), new Row("root", "root:9,4", 9, 4) };   // a candidate's kind, key, tile
        List<Row> Others() => new List<Row> { new Row("mine", "mine:10,6", 10, 6), new Row("mine", "mine:13,12", 13, 12) };   // 검수 7: lOther, the fill rows (no goal: every visible wall)
        List<Row> Out(bool gatherInCharge, bool bandOn, Func<(int x, int y), bool> band, List<string> blocks)
        {   // AIBrain.MineBandOut in small
            var l = Rows(); if (gatherInCharge || !bandOn || band == null) return l;
            int n = 0; string first = ""; l.RemoveAll(c => { if (c.kind != "mine" || !band((c.x, c.y))) return false; if (n++ == 0) first = $"({c.x},{c.y})"; return true; });
            if (n > 0) blocks.Add($"기지 벽 띠라 캐지 않음 {first}{(n > 1 ? $" 외 {n - 1}칸" : "")}"); return l;
        }
        var bl = new List<string>(); var now = Out(false, true, BasePlanMap.WalkCloser(plans, w.Wall, false), bl);
        var trapped = Out(false, true, BasePlanMap.WalkCloser(plans, w.Wall, true), new List<string>());
        var gather = Out(true, true, BasePlanMap.WalkCloser(plans, w.Wall, false), new List<string>());
        string cd = Src("AIBrain.Candidates.cs"), bw = Src("AIBrain.BaseWalls.cs"), lp = Src("AIBrain.Loop.cs"), eg = Src("AIEdge.Guard.cs");
        int asmAt = cd.IndexOf("public IEnumerable<int> AssembleSteps(Action<List<AICandidate>> complete)", StringComparison.Ordinal), outAt = cd.IndexOf("AIBrain.MineBandOut(server, player, lMine, lOther, blocks);", StringComparison.Ordinal), inAt = cd.IndexOf("if (asm != null) AsmIn(asm, o, cur, curKey, false,", StringComparison.Ordinal);
        int collect = lp.IndexOf("foreach (var step in CollectCandidateSteps(b, result => candidates = result)) yield return step;", StringComparison.Ordinal);
        int compose = lp.IndexOf("candidates = ComposeCandidateMenus(server, player, o, b, candidates);", StringComparison.Ordinal);
        bool wired = asmAt > 0 && outAt > asmAt && inAt > outAt && bw.Contains("|| GatherScriptInCharge || !WalkBandOn) return;")
            && collect >= 0 && compose > collect && lp.Contains("foreach (var step in b.AssembleSteps(complete)) yield return step;")
            && lp.Contains("if (!b.Trimmed) AIGathering.AddCandidates(server, player, o, candidates);");
        Program.Check(now.Count == 2 && !now.Exists(c => c.key == "mine:10,4") && bl.Count == 1 && bl[0] == "기지 벽 띠라 캐지 않음 (10,4)" && trapped.Count == 3 && gather.Count == 3 && wired,
            $"MBW-13 검수 6 중1: the ring cell's mine row left out ('{(bl.Count > 0 ? bl[0] : "")}'), the far wall and a root kept; trapped / the gather script in charge — as before ({trapped.Count}, {gather.Count}); before the assembly, so the gather groups made after it lack it ({wired})");
        // 검수 7: no goal — the other walls' fill rows (lOther) too, one line counting both; the groups are made from what is left
        {
            var b7 = new List<string>(); var band7 = BasePlanMap.WalkCloser(plans, w.Wall, false);
            var m7 = Rows(); var o7 = Others(); int n7 = 0; string f7 = "";
            bool Out7(Row c) { if (c.kind != "mine" || !band7((c.x, c.y))) return false; if (n7++ == 0) f7 = $"({c.x},{c.y})"; return true; }
            m7.RemoveAll(Out7); o7.RemoveAll(Out7); if (n7 > 0) b7.Add($"기지 벽 띠라 캐지 않음 {f7}{(n7 > 1 ? $" 외 {n7 - 1}칸" : "")}");
            var group = new List<Row>(m7); group.AddRange(o7);   // AIGathering.AddCandidates reads the candidates' mine rows
            string bws = Src("AIBrain.BaseWalls.cs");
            bool wired7 = bws.Contains("mines?.RemoveAll(Out); others?.RemoveAll(Out);") && bws.Contains("|| GatherScriptInCharge || !WalkBandOn) return;")
                && cd.Contains("AIBrain.MineBandOut(server, player, lMine, lOther, blocks);") && Src("AIGathering.cs").Contains("case \"mine\": return new MineSkill(target.Tile, false);");
            Program.Check(!m7.Exists(c => c.key == "mine:10,4") && !o7.Exists(c => c.key == "mine:10,6") && o7.Exists(c => c.key == "mine:13,12") && !group.Exists(c => c.key == "mine:10,4" || c.key == "mine:10,6")
                && b7.Count == 1 && b7[0] == "기지 벽 띠라 캐지 않음 (10,4) 외 1칸" && wired7,
                $"MBW-14 검수 7: no goal — the ring cells left out of the goal's and the other walls' rows ('{(b7.Count > 0 ? b7[0] : "")}'), so of the gather groups; the far wall kept (wired {wired7})");
        }
        Program.Check(MoveStepRules.RulesWalk(false, true, true, true) && MoveStepRules.RulesWalk(true, false, false, false),
            "MBW-13 검수 6 하 RulesWalk: movecommon takes gather walks; the move rules keep their own walks");
        // 하: the repair material is never a base wall band cell (any plan, own too)
        Program.Check(eg.Contains("var band = AIBrain.AnyBandNow(server);") && eg.Contains("if (band != null && band((w.p.x, w.p.y))) continue;")
            && eg.IndexOf("if (band != null && band((w.p.x, w.p.y))) continue;", StringComparison.Ordinal) < eg.IndexOf("kind = \"edgemat\"", StringComparison.Ordinal)
            && bw.Contains("try { return BasePlanMap.WalkCloser(AIEdge.BasePlans(), MoveWallReader(server), false); }"),
            "MBW-13 검수 6 하 edgemat: the repair material leaves out every plan's base wall band cell (own too, trapped or not)");
    }

    // ======== 검수 8 고침 (review-8.md 실기 조사 gm2c) ========
    // the dig rows the model may pick (next to an enclosed breakable, a visible ore behind walls, a remembered ore, an item behind walls):
    // a row whose way this build planned breaks a base wall band cell is left out (one line); a way without — kept; no plan — kept (no new
    // search); trapped / the gather script in charge — unchanged
    static void Review8()
    {
        var w = new World(); var plans = Plans(w);
        var through = Plan(w, (14, 4), (4, 4), null);   // into the sealed room: breaks the ring
        var outside = Plan(w, (14, 4), (14, 10), null); // along the open ground: no wall
        // the build's plans by row tile (BuildContext.Plans in small): the row's tile -> its way's walls
        List<(int x, int y)> W(List<(int x, int y, bool wall)> p) => p.Where(t => t.wall).Select(t => (t.x, t.y)).ToList();
        var built = new Dictionary<(int x, int y), List<(int x, int y)>> { [(4, 4)] = W(through), [(14, 10)] = W(outside) };
        string[] sources = { "lDig (enclosed breakable)", "visible ore", "lRemember", "lItem" };
        (List<string> kept, List<string> lines) Run(bool gatherInCharge, bool bandOn, Func<(int x, int y), bool> band)
        {
            var rows = new List<(string src, (int x, int y) tile)>(); foreach (var src in sources) { rows.Add((src, (4, 4))); rows.Add((src, (14, 10))); rows.Add((src, (30, 30))); }
            var lines = new List<string>(); var kept = new List<string>();
            if (gatherInCharge || !bandOn || band == null) { foreach (var r in rows) kept.Add(r.src + r.tile); return (kept, lines); }
            int n = 0; string first = "";
            foreach (var r in rows)
            {
                bool drop = false;
                if (built.TryGetValue(r.tile, out var walls)) foreach (var c in walls) if (band(c)) { if (n++ == 0) first = $"({c.x},{c.y})"; drop = true; break; }
                if (!drop) kept.Add(r.src + r.tile);
            }
            if (n > 0) lines.Add($"기지 벽 너머라 파지 않음 {first}{(n > 1 ? $" 외 {n - 1}개" : "")}");
            return (kept, lines);
        }
        var now = Run(false, true, BasePlanMap.WalkCloser(plans, w.Wall, false));
        var trapped = Run(false, true, BasePlanMap.WalkCloser(plans, w.Wall, true));
        var gather = Run(true, true, BasePlanMap.WalkCloser(plans, w.Wall, false));
        bool eachSource = true; foreach (var src in sources) eachSource &= !now.kept.Contains(src + (4, 4)) && now.kept.Contains(src + (14, 10)) && now.kept.Contains(src + (30, 30));
        string bw = Src("AIBrain.BaseWalls.cs"), cd = Src("AIBrain.Candidates.cs");
        int mineAt = cd.IndexOf("AIBrain.MineBandOut(server, player, lMine, lOther, blocks);", StringComparison.Ordinal), digAt = cd.IndexOf("AIBrain.DigBandOut(server, player, blocks, lDig, lRemember, lItem);", StringComparison.Ordinal), inAt = cd.IndexOf("if (asm != null) AsmIn(asm, o, cur, curKey, false,", StringComparison.Ordinal);
        bool wired = digAt > mineAt && inAt > digAt
            && bw.Contains("if (lists == null || GatherScriptInCharge || !WalkBandOn || _building == null) return;")
            && bw.Contains("if (c == null || c.kind != \"dig\" || c.exploreDig != 0 || c.digBlind || c.digDetour) return false;")
            && bw.Contains("if (c.digAvoidExplosive && _building.Plans.TryGetValue(NoExplosiveKey(k), out var r) && r.plan != null) plan = r.plan;")
            && bw.Contains("else if (_building.Plans.TryGetValue(k, out var p)) plan = p.plan;") && bw.Contains("if (plan == null) return false;");
        Program.Check(eachSource && now.lines.Count == 1 && now.lines[0] == "기지 벽 너머라 파지 않음 (10,4) 외 3개" && trapped.kept.Count == 12 && gather.kept.Count == 12 && wired,
            $"MBW-15 검수 8: each source's dig row past the ring left out ('{(now.lines.Count > 0 ? now.lines[0] : "")}'), a way without a wall and a row with no plan kept ({eachSource}); trapped / the gather script in charge — unchanged ({trapped.kept.Count}, {gather.kept.Count}); the build's own plans read, before the assembly ({wired})");
    }

    static string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static void Wiring()
    {
        string bw = Src("AIBrain.BaseWalls.cs"), ms = Src("AIBrain.MoveScript.cs"), ex = Src("AIBrain.Candidates.Explore.cs");
        // A: one hook closes base walls in every walk (gather and move); the move side's trapped key or the shared trapped read opens it
        bool hook = bw.Contains("bool move = BasePlanMap.MoveWalkCloseOn(WalkBandOn, sk != null && sk.UserCommand);")
            && bw.Contains("if (!move && !BasePlanMap.GatherWalkCloseOn(") && bw.Contains("else if (move) close = GatherBaseCloser(server, player, sk, true);")
            && bw.Contains("bool trapped = moveTrapped || escalated || f.InBase && BasePlanMap.Trapped(f.BaseWayOut ?? \"\", held);")
            && bw.Contains("bool moveTrapped = move && sk != null && _mcTrapped.Open(MbWho, sk.Key, UnityEngine.Time.realtimeSinceStartup);")
            && bw.Contains("close = BasePlanMap.TrappedWalkCloser(plans, isWall, () =>") && bw.Contains("else close = BasePlanMap.WalkCloser(plans, isWall, trapped);")
            && bw.Contains("string who = move && !GatherScriptInCharge ? \"move walk\" : \"gather walk\";");
        // the move rules' own closer stays the walls someone else made (기지벽 파고메우기 7차 E2: MovePlacedWall — with digfill on its own placed walls off
        // every band too; off: MoveOthersWall as is) — no second base closer in the same walk
        int cw = ms.IndexOf("private static Func<int2, ObjectID, bool> MoveScriptCloseWall(", StringComparison.Ordinal), cwe = cw < 0 ? -1 : ms.IndexOf("\n    }\n", cw, StringComparison.Ordinal);
        string cwb = cw < 0 || cwe < 0 ? "" : ms.Substring(cw, cwe - cw);
        bool one = cwb.Contains("return MoveOthersCloser(server, player, allow);") && !cwb.Contains("Band") && !cwb.Contains("BasePlanMap")
            && ms.Contains("private static Func<int2, ObjectID, bool> MoveOthersCloser(World server, Entity player, (int x, int y)? allow)\n    {\n        HashSet<ObjectID> craftable = null;\n        return (p, obj) => !(allow.HasValue && p.x == allow.Value.x && p.y == allow.Value.y) && MovePlacedWall(server, player, p, obj, ref craftable);");
        // the planned ways that are not walks: the way round someone else's walls and the blind dig's check read the same band
        // (모드성능 S5: a kept verdict's new one on the path worker with the same closer, the first one here)
        bool plans = ms.Contains("var close = MoveRoundCloser(server, player);\n            TunnelPlan rp; string rwhy;") && ms.Contains("using (AIFrameProf.S(\"move.round\")) rp = AITunnel.Plan(server, player, tile, out rwhy, -1, false, false, false, false, close);")
            && ms.Contains("AITunnel.BeginBodyPlan(server, player, bp, tile, -1, false, false, false, false, close)")
            && ms.Contains("MoveRoundCloser(server, player)); }   // 이동기지벽: and the base walls")
            && ms.Contains("var band = MoveBaseBand(server, player);\n        return band == null ? others : (p, o) => band((p.x, p.y)) || others(p, o);")
            && Src("AIBrain.BlindDig.cs").Contains("if (band != null && !DigFillRules.On && !plan.breaks.ContainsKey(w.p) && band((w.p.x, w.p.y))) return $\"기지 벽 ({w.p.x},{w.p.y})를 지남\";")   // 기지벽 파고메우기 커밋 4 (B6): digfill.off only
            && bw.Contains("_mbBand = BasePlanMap.WalkCloser(plans, isWall, trapped);") && bw.Contains("var isWall = MoveWallReader(server); var f = new GatherFacts();");
        // the verdict: the band of every plan (own too), the shared trapped read, the view read first (B)
        string jd = ex.Substring(Math.Max(0, ex.IndexOf("private void JudgeDigs(bool wayOut)", StringComparison.Ordinal)));
        int ov = jd.IndexOf("AITravel.ObserveView(server, player, AIBrain.JudgeViewMoved(me));", StringComparison.Ordinal), lj = jd.IndexOf("var look = AITravel.Judge(at);", StringComparison.Ordinal);
        bool verdict = ov > 0 && lj > ov && jd.IndexOf("if (prefetch || !wantExplore || cur is TunnelSkill || !canMine) return;", StringComparison.Ordinal) < ov
            && jd.Contains("if (planFilter && !DigFillRules.On && BasePlanMap.InAnyBaseWall(basePlans, t.x, t.y, bandWall)) return 0;")
            && jd.Contains("trapped = without > 0 && (BasePlanMap.Trapped(baseOut, false) || AIBrain.MoveBaseStopHeld(server, player, baseOut));")
            && !ex.Contains("MoveStepRules.OthersPlanWall(") && !ex.Contains("MoveStepRules.AtOthersPlan(") && !ex.Contains("MoveStepRules.JudgeOthersNoWay(");
        Program.Check(hook && one && plans && verdict,
            $"MBW-wiring: the one base hook closes the move walks' base walls, opened by the move side's trapped key or the shared trapped read ({hook}); the move rules' own closer stays someone else's walls ({one}); the way round and the blind check read the same band ({plans}); the verdict filters by the band, judges trapped by the shared read, the view read first ({verdict})");
    }
}
