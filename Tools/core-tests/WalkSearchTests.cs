using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using C = AITravelRules.Cell;

// The searches of Core/AIWalkSearch.cs run in one go, for the checks that ask for a path at once. capped: more than maxCells cells would be needed.
public static class OneGo
{
    public static List<C> KnownPathToward(C start, C goal, IDictionary<C, bool> observed, Func<C, bool> allowed, float tolerance, Func<C, bool> openToo, int maxCells, out bool capped, out int dequeued)
        => KnownPathToward(start, goal, observed, allowed, tolerance, openToo, maxCells, null, out capped, out dequeued);
    public static List<C> KnownPathToward(C start, C goal, IDictionary<C, bool> observed, Func<C, bool> allowed, float tolerance, Func<C, bool> openToo, int maxCells, Func<C, C, bool> edgeAllowed, out bool capped, out int dequeued)
        => KnownPathTowardAvoiding(start, goal, observed, allowed, tolerance, openToo, null, maxCells, edgeAllowed, out _, out capped, out dequeued);
    public static List<C> KnownPathTowardAvoiding(C start, C goal, IDictionary<C, bool> observed, Func<C, bool> allowed, float tolerance, Func<C, bool> openToo, (int x, int y, int r)[] zones, int maxCells, out bool usedFallback, out bool capped, out int dequeued)
        => KnownPathTowardAvoiding(start, goal, observed, allowed, tolerance, openToo, zones, maxCells, null, out usedFallback, out capped, out dequeued);
    public static List<C> KnownPathTowardAvoiding(C start, C goal, IDictionary<C, bool> observed, Func<C, bool> allowed, float tolerance, Func<C, bool> openToo, (int x, int y, int r)[] zones, int maxCells, Func<C, C, bool> edgeAllowed, out bool usedFallback, out bool capped, out int dequeued)
    {
        var s = new WalkPlanSearch(new WalkTry { Start = start, Goal = goal, Observed = observed, Allowed = allowed, Tolerance = tolerance, OpenToo = openToo, AvoidZones = zones, EdgeAllowed = edgeAllowed });
        capped = !s.Step(maxCells);
        usedFallback = s.UsedFallback; dequeued = s.Dequeued;
        s.Abandon();
        return s.Path;
    }
}

public static class WalkSearchTests
{
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static void Check(bool ok, string msg) => Program.Check(ok, msg);
    static readonly C[] Dirs = AITravelRules.Directions;

    public static void Run()
    {
        SameInSlices();
        FarWays();
        Tries();
        OtherGoal();
        Join();
        Connected();
        Waits();
        FarWalk();
        Wiring();
    }

    // WS far: the search's way through the danger zones, when none leads round them, is every other walk's; the walk to a far edge of the seen map stops instead
    static void FarWalk()
    {
        var hall = new Dictionary<C, bool>(); for (int x = 0; x <= 20; x++) hall[new C(x, 0)] = true;
        var wide = new Dictionary<C, bool>(); for (int x = 0; x <= 20; x++) for (int y = 0; y <= 9; y++) wide[new C(x, y)] = true;
        WalkPlanSearch Way(Dictionary<C, bool> m)
        {
            var q = new WalkPlanSearch(new WalkTry { Start = new C(0, 0), Goal = new C(20, 0), Observed = m, AvoidZones = new[] { (10, 0, 3) } });
            while (!q.Step(64)) { }
            return q;
        }
        var through = Way(hall); var round = Way(wide);
        string step = Src("AIWalkStep.cs"), skill = Src("AITunnelSkill.cs"); int refuse = skill.IndexOf("if (_segWalk.Walk.ThroughZones)", StringComparison.Ordinal);
        Check(through.Path != null && through.UsedFallback && round.Path != null && !round.UsedFallback
            && step.Contains("internal bool ThroughZones => _avoidFallback && _path != null;") && step.Contains("if (ZonesOverride == null) return CurrentAvoidZones();") && step.Contains("_planZones = ZonesNow();") && step.Contains("var az = ZonesNow();")
            && refuse > 0 && skill.IndexOf("return res.Input;", refuse, StringComparison.Ordinal) > refuse && skill.Contains("_segWalk.Walk.ZonesOverride = () => AIFarExplore.Zones(server, player);"),
            "WS far. a way only through a danger zone: every other walk takes it, the far walk ends before a step of it; round one, it is walked");
    }

    static Dictionary<C, bool> Random(Random r, int w, int h, double seen, double open)
    {
        var m = new Dictionary<C, bool>();
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (r.NextDouble() < seen) m[new C(x, y)] = r.NextDouble() < open;
        return m;
    }
    static string Text(List<C> p) => p == null ? "none" : string.Join(" ", p.Select(c => c.X + "," + c.Y));
    static bool Walks(C from, List<C> p, Func<C, bool> open)
    {
        foreach (var c in p) { if (Math.Abs(c.X - from.X) + Math.Abs(c.Y - from.Y) != 1 || !open(c)) return false; from = c; }
        return true;
    }

    // WS1: a search in slices of 1 / 32 cells gives the path, the zones' answer and the cells of the search in one go
    static void SameInSlices()
    {
        var r = new Random(20261225); int n = 0, ways = 0, fallbacks = 0, second = 0; var bad = new List<string>();
        for (int k = 0; k < 400; k++)
        {
            var m = Random(r, 22, 22, 0.95, 0.75);
            C At() => new C(r.Next(22), r.Next(22));
            C s = At(), s2 = At(), g = At(); float tol = r.Next(3) * 0.75f;
            var zones = r.Next(2) == 0 ? null : new[] { (r.Next(22), r.Next(22), 1 + r.Next(5)) };
            C ea = At(); var ed = Dirs[r.Next(4)]; Func<C, C, bool> edge = r.Next(2) == 0 ? (Func<C, C, bool>)null : (a, b) => !(a.Equals(ea) && b.X == ea.X + ed.X && b.Y == ea.Y + ed.Y);
            WalkTry T(C from) => new WalkTry { Start = from, Goal = g, Observed = m, Tolerance = tol, AvoidZones = zones, EdgeAllowed = edge };
            string Go(int slice)
            {
                var q = new WalkPlanSearch(new[] { T(s), T(s2) });
                while (!q.Step(slice)) { }
                string t = $"{Text(q.Path)} found={q.Found} through={q.UsedFallback} cells={q.Dequeued}";
                if (slice == int.MaxValue) { n++; if (q.Path != null) { ways++; if (q.UsedFallback) fallbacks++; if (q.Found == 1) second++; } }
                q.Abandon();
                return t;
            }
            string all = Go(int.MaxValue);
            if (Go(1) != all || Go(32) != all) bad.Add($"{k}: {all}");
        }
        Check(bad.Count == 0 && ways > 150 && fallbacks > 10 && second > 10, $"WS1. searches in slices of 1 and 32 cells = the same search in one go on {n} random maps ({ways} with a way, {fallbacks} through a zone, {second} from the second start) {(bad.Count > 0 ? bad[0] : "")}");
    }

    // WS2: a way that needs more than 6,000 cells is found; without one the search ends after every cell it can reach
    static void FarWays()
    {
        var m = new Dictionary<C, bool>();
        for (int x = 0; x < 160; x++) for (int y = 0; y < 160; y++) m[new C(x, y)] = !(y == 80 && x > 0);   // the only gap in the wall is at the far left
        var q = new WalkPlanSearch(new WalkTry { Start = new C(159, 0), Goal = new C(159, 159), Observed = m });
        int slices = 1; while (!q.Step(500)) slices++;
        m[new C(0, 80)] = false;
        var shut = new WalkPlanSearch(new WalkTry { Start = new C(159, 0), Goal = new C(159, 159), Observed = m });
        while (!shut.Step(500)) { }
        Check(q.Path != null && q.Path.Count == 159 * 3 && q.Dequeued > 6000 && slices > 10 && shut.Path == null && shut.Dequeued == 160 * 80,
            $"WS2. a way of {q.Path?.Count} tiles is found after {q.Dequeued} cells in {slices} slices; with its gap shut the answer is no way only after all {shut.Dequeued} cells of this side");
        shut.Abandon();
    }

    // WS3: the tries in turn: the first with a path answers; the slice is shared
    static void Tries()
    {
        var m = new Dictionary<C, bool>();
        for (int x = 0; x < 10; x++) { m[new C(x, 0)] = true; m[new C(x, 2)] = true; }
        WalkTry T(int y, int gx) => new WalkTry { Start = new C(0, y), Goal = new C(gx, 2), Observed = m };
        var q = new WalkPlanSearch(new[] { T(0, 9), T(2, 9), T(2, 5) });
        int before = 0; bool within = true; while (!q.Step(4)) { within &= q.Dequeued - before <= 4; before = q.Dequeued; }
        var none = new WalkPlanSearch(new WalkTry[0]);
        Check(q.Found == 1 && q.Path.Count == 9 && within && q.FoundTry.Start.Equals(new C(0, 2)) && none.Done && none.Path == null,
            $"WS3. the first try has no way (10 cells looked at), the second gives the path; a slice of 4 looks at no more than 4 cells over both");
    }

    // WS4: a search that ended without a path tells whether another goal would do (the target moved meanwhile)
    static void OtherGoal()
    {
        var r = new Random(77); int n = 0, yes = 0; var bad = new List<string>();
        for (int k = 0; k < 300; k++)
        {
            var m = Random(r, 16, 16, 0.95, 0.6); C At() => new C(r.Next(16), r.Next(16)); C s = At(), g = At(), g2 = At(); float tol = r.Next(3) * 0.75f;
            var zones = r.Next(2) == 0 ? null : new[] { (r.Next(16), r.Next(16), 2) };
            var q = new WalkPlanSearch(new WalkTry { Start = s, Goal = g, Observed = m, Tolerance = tol, AvoidZones = zones });
            q.Step(int.MaxValue);
            if (q.Path != null || !AITravelRules.HasReachableApproach(g, tol, m, null, null)) { q.Abandon(); continue; }
            bool told = q.ReachedFor(g2), real = BfsWay.KnownPath(s, g2, m, null, tol) != null;
            n++; if (real) yes++; if (told != real) bad.Add($"{k}: told {told}, a way {real}");
            q.Abandon();
        }
        Check(bad.Count == 0 && n > 60 && yes > 15 && yes < n, $"WS4. after 'no way' to one goal the search says rightly whether another can be reached, {n} maps ({yes} can) {(bad.Count > 0 ? bad[0] : "")}");
    }

    // WS5: the body moved while its path was searched: from where it is onto that path, to the same end
    static void Join()
    {
        var r = new Random(5); int n = 0, on = 0, off = 0, cut = 0; var bad = new List<string>();
        for (int k = 0; k < 500; k++)
        {
            var m = Random(r, 20, 20, 1, 0.68); C At() => new C(r.Next(20), r.Next(20)); C s = At(), g = At(), now = At(); m[s] = m[now] = true;
            var q = new WalkPlanSearch(new WalkTry { Start = s, Goal = g, Observed = m }); q.Step(int.MaxValue);
            if (q.Path == null || q.Path.Count == 0) { q.Abandon(); continue; }
            var j = new PathJoinSearch(now, q.FoundTry, q.Path); while (!j.Step(3)) { }
            n++;
            bool way = BfsWay.KnownPath(now, s, m) != null;
            int at = now.Equals(s) ? 0 : q.Path.IndexOf(now) + 1;
            if (j.Path == null) { cut++; if (way) bad.Add($"{k}: no join though the start can be reached"); continue; }
            C end = j.Path.Count > 0 ? j.Path[j.Path.Count - 1] : now;
            if (!way || !end.Equals(g) || !Walks(now, j.Path, c => m.TryGetValue(c, out bool w) && w)) bad.Add($"{k}: {Text(j.Path)}");
            if (now.Equals(s) || at > 0) { on++; if (j.Path.Count != q.Path.Count - at) bad.Add($"{k}: on the path already, yet {j.Path.Count} tiles for {q.Path.Count - at}"); } else off++;
        }
        Check(bad.Count == 0 && on > 10 && off > 100 && cut > 5, $"WS5. joined onto the found path from another tile, {n} maps ({on} already on it: the rest of it; {off} off it; {cut} shut away from it: none) {(bad.Count > 0 ? bad[0] : "")}");
    }

    static bool Joined(C a, C b, Func<C, bool> open, int slice) { var s = new ConnectedSearch(a, b, open); while (!s.Step(slice)) { } return s.Joined; }
    // WS6: joined or not, as the whole search says; a pocket is told after a look at the pocket
    static void Connected()
    {
        var r = new Random(6); int n = 0, yes = 0, bad = 0;
        for (int k = 0; k < 400; k++)
        {
            var m = Random(r, 18, 18, 0.95, 0.6); C a = new C(r.Next(18), r.Next(18)), b = new C(r.Next(18), r.Next(18));
            bool real = a.Equals(b) || BfsWay.KnownPath(a, b, m, null, 0f) != null, told = Joined(a, b, c => m.TryGetValue(c, out bool w) && w, 1 + k % 9);
            n++; if (real) yes++; if (real != told) bad++;
        }
        var big = new Dictionary<C, bool>();
        for (int x = 0; x < 200; x++) for (int y = 0; y < 200; y++) big[new C(x, y)] = !(Math.Max(Math.Abs(x - 100), Math.Abs(y - 100)) == 3);
        int asked = 0; bool pocket = Joined(new C(10, 10), new C(100, 100), c => { asked++; return big.TryGetValue(c, out bool w) && w; }, 32);
        Check(bad == 0 && yes > 60 && yes < n && !pocket && asked < 400, $"WS6. ConnectedSearch in slices = a way exists, on {n} random maps ({yes} joined); a 25-tile pocket in open ground of 40,000 is told after {asked} looks");
    }

    // WS7: a follow's limits do not count the time its way was searched
    static void Waits()
    {
        FollowStateMachine Late(float paused)
        {
            var s = new FollowStateMachine(); s.Reset(0f, (0f, 0f)); s.EnterNoWay(1f, (0f, 0f), "길 없음", null);
            if (paused > 0f) s.Paused(paused);
            return s;
        }
        var a = Late(0f); var b = Late(3f);
        Check(a.IsNoWayExpired(5f) && !b.IsNoWayExpired(7.9f) && b.IsNoWayExpired(8f) && a.Check30s(31f, 0f, false) == Limit30Result.FailNoPath && b.Check30s(31f, 3f, false) == Limit30Result.Continue,
            "WS7. 3 s of searching move the 4 s no-way grace and the 30 s limit on by 3 s");
    }

    static string Flat(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); int j = i < 0 ? -1 : s.IndexOf(b, i, StringComparison.Ordinal); return j < 0 ? "" : s.Substring(i, j - i); }
    static void Wiring()
    {
        string nav = Src("AIWalkStep.cs"), flat = Flat(nav), jobs = Src("AIBodyPlans.cs"), core = Src("Core/AIWalkSearch.cs"), travel = Src("AITravel.cs");
        string take = Flat(Between(nav, "private WalkStatus? TakeSearch(", "private WalkStatus? TakePath(")), retarget = Flat(Between(nav, "public void Retarget(", "public void Waited("));
        Check(!core.Contains("maxCells") && !travel.Contains("out capped") && !nav.Contains("maxCells") && !Src("Core/AITravelRules.cs").Contains("WalkMaxCells") && !Src("Core/AIDoorPass.cs").Contains("WayDoorMaxCells"),
            "WS8. no walk search has a cell cap");
        Check(take.Contains("if (!_search.Done) { if (_path != null && !AtPathEnd(pos)) return null; Searching = true; return WalkStatus.Moving; }")
            && flat.Contains("if (Searching) ShiftClocks(now - _stepAt); Searching = false; _stepAt = now;")
            && retarget.Contains("if (_doorStep == null) _wantPath = true; if (_reach == null && !AIDoorPass.RetargetKeepsDoors(") && !retarget.Contains("DropSearch") && !retarget.Contains("ClearPath")
            && take.Contains("new PathJoinSearch(AITravel.Cell(cur), _found, _foundPath)") && take.Contains("otherGoal && _plan.ReachedFor(AITravel.Cell(goal))") && take.Contains("_reach != null && !math.all(Target == _reachTarget) && _reach.ReachedFor(AITravel.Cell(Target))")
            && nav.Contains("_wantPath = otherGoal && _path != null;"),
            "WS9. AIWalkStep: while a way is searched the walk goes on along its old path or stands with its clocks stopped; a new target is searched by the walk itself and never drops a question on the way to 'no way'; a moved body joins the found path");
        Check(nav.Contains("AIBodyPlans.Begin(\"walk\", _plan, from, _planGoal, CombatLane)") && nav.Contains("Ask(\"walk.known\"") && nav.Contains("Ask(\"walk.door\"") && nav.Contains("Ask(\"walk.bypass\"")
            && jobs.Contains("while (!t.Step(StepUnits) && sw.Elapsed.TotalMilliseconds < allowMs) { }") && Src("AICombatScriptSkill.Flee.cs").Contains("_fWalk = new AIWalkStep { CombatLane = true };"),
            "WS10. every search of the walk runs on the shared path budget (a flight's in the combat lane)");
        Check(Src("AIAgents.cs").Contains("if (_child != null && _child.Searching) { _state.Paused(now - _tickAt); _searched += now - _tickAt; }") && Src("AIAgents.cs").Contains("_state.Check30s(now, StartTime + _searched, Holding)")
            && Src("AICombatScriptSkill.GuardApproach.cs").Contains("_gWalk.Searching && _gApproachStartAt >= 0f) _gApproachStartAt += Math.Max(0f, now - _gFrameAt);"),
            "WS11. the follow's and the guard approach's own limits leave the search time out");
        Check(Src("AIDetonate.cs").Contains("if (looking && !hasRetreat)") && Src("AIDetonate.cs").Contains("string name = $\"stand:{t.x},{t.y}\";") && Src("AIDetonate.cs").Contains("if (!looking) foreach (var name in known.Keys) AIBodyPlans.SetNamed(name, null);"), "WS12. a detonation's stand: joined or not, looked for on the shared budget; not known yet = not offered in this build");

        // WS13. Weighted soft avoidance for static damage floors (DamageFloorStepCost = 8, +7 penalty per hazard tile)
        {
            // Grid: direct path (0,0)->(1,0)->(2,0) has 1 acid tile at (1,0); dry detour around y=1 adds 2 extra steps (total 4 < 1+8=9) -> detours
            var obsShort = new Dictionary<C, bool>();
            for (int x = 0; x <= 2; x++) { obsShort[new C(x, 0)] = true; obsShort[new C(x, 1)] = true; }
            var acidCell = new C(1, 0);
            var tryDetour = new WalkTry
            {
                Start = new C(0, 0), Goal = new C(2, 0), Observed = obsShort,
                StepCost = c => c.Equals(acidCell) ? AIWayRules.DamageFloorStepCost : 1,
            };
            var planDetour = new WalkPlanSearch(tryDetour);
            while (!planDetour.Step(64)) { }
            bool avoidedShort = planDetour.Path != null && !planDetour.Path.Contains(acidCell) && !planDetour.UsedFallback;

            // Only path through acid tile -> crosses it cleanly without setting UsedFallback
            var obsOnly = new Dictionary<C, bool> { [new C(0, 0)] = true, [acidCell] = true, [new C(2, 0)] = true };
            var tryOnly = new WalkTry
            {
                Start = new C(0, 0), Goal = new C(2, 0), Observed = obsOnly,
                StepCost = c => c.Equals(acidCell) ? AIWayRules.DamageFloorStepCost : 1,
            };
            var planOnly = new WalkPlanSearch(tryOnly);
            while (!planOnly.Step(64)) { }
            bool crossedOnly = planOnly.Path != null && planOnly.Path.Contains(acidCell) && !planOnly.UsedFallback;

            // PathJoinSearch with StepCost also avoids damage floor on the join segment
            var joinObs = new Dictionary<C, bool>();
            for (int x = 0; x <= 3; x++) { joinObs[new C(x, 0)] = true; joinObs[new C(x, 1)] = true; }
            var joinAcid = new C(1, 0);
            var foundTry = new WalkTry
            {
                Start = new C(2, 0), Goal = new C(3, 0), Observed = joinObs,
                StepCost = c => c.Equals(joinAcid) ? AIWayRules.DamageFloorStepCost : 1,
            };
            var joinSearch = new PathJoinSearch(new C(0, 0), in foundTry, new List<C> { new C(3, 0) });
            while (!joinSearch.Step(64)) { }
            bool joinAvoided = joinSearch.Path != null && !joinSearch.Path.Contains(joinAcid);

            Check(avoidedShort && crossedOnly && joinAvoided,
                $"WS13. damage-floor weighted shortest path: avoidedShort={avoidedShort}, crossedOnly={crossedOnly}, joinAvoided={joinAvoided}");
        }
    }
}
