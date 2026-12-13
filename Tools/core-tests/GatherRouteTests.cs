// GRO: the gather script's order of targets (채집 동선 2026-11-11, Core/AIGatherScript.cs RouteOrder; user play 1: "채집판 잘하긴
// 하는데 뻔히 보이는 광석 안캐고 다른데 가서 캔 다음 다시 와서 캐는 광경이 자주 보이네. 동선이 너무 비효율적이야").
//   - the rules one by one: least cost, a draw only among ties, what runs is finished, a stop only for a clearly nearer
//     target, a failed / gainless target taken again once, a trip to a remembered target kept;
//   - the user's log scenes as inputs (evidence-user-play1/Player.log.copy #42~#47, #116~#138): the same ores walked by a
//     small body model with the choosing as it was (RouteOrder off, and the build's route memo that hid targets) and as it
//     is — tiles moved, walks back, targets given up for another one;
//   - the wiring lines in the brain files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class GatherRouteTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static readonly GatherScriptParams PO = new GatherScriptParams { RouteOrder = false };

    static GatherRow Row(string kind, string key, float dist, int tx, int ty, bool remembered = false)
        => new GatherRow { Kind = kind, Key = key, Progress = true, Dist = dist, Remembered = remembered, X = tx, Y = ty, HasPos = true, ExKey = GatherScriptState.ExKeyOf(kind, key, "CopperOre", tx, ty) };
    static GatherRow Mine(int x, int y, float dist) => Row("mine", $"mine:{x},{y}", dist, x, y);
    static GatherRow Ore(int x, int y, float dist, int walk = -1, int walls = 0) { var r = Row("dig", $"dig:{x},{y}", dist, x, y); r.Walk = walk; r.Walls = walls; return r; }
    static GatherRow Remembered(int x, int y, float dist) => Row("dig", $"dig:{x},{y}", dist, x, y, true);
    static GatherRow Cont(string key) => new GatherRow { Kind = "continue", Key = key, ExKey = key };
    static GatherFacts F(float now, int have = 0, string running = "", float x = 0f, float y = 0f, int seen = 100)
        => new GatherFacts { Now = now, Hp = 100, MaxHp = 100, Hunger = 80, GoalCount = have, SeenCells = seen, RunningKey = running, X = x, Y = y };
    static string K(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    public static void Run()
    {
        Cost(); Keep(); Ends(); Trip(); LogScene42(); LogScene116(); Wiring();
    }

    // the least cost wins; a draw only among targets whose cost is the same within TieTiles
    static void Cost()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 4f), Mine(2, 0, 5f), Mine(3, 0, 6.9f), Mine(40, 0, 7.1f) };
        var count = new int[4]; int draws = 0;
        for (uint seed = 1; seed <= 400; seed++) { var p = new GatherScriptState(seed).Decide(rows, F(0), P); count[p.Index]++; if (p.Draw >= 0) draws++; }
        Program.Check(count[0] == 400 && draws == 0, $"cost: the nearest target every time, no draw (was a weighted draw within {P.SimilarTiles} tiles): {string.Join("/", count)}, draws {draws}");
        var tie = new List<GatherRow> { Mine(1, 0, 4f), Mine(2, 0, 4.3f), Mine(3, 0, 4.6f) };
        count = new int[3]; GatherPick last = null;
        for (uint seed = 1; seed <= 400; seed++) { last = new GatherScriptState(seed).Decide(tie, F(0), P); count[last.Index]++; }
        Program.Check(count[0] > 120 && count[1] > 120 && count[2] == 0 && last.Similar == 2 && last.Draw == 1 && last.Why.Contains("동률 2개"),
            $"cost: only targets within {P.TieTiles} tile of the cheapest are drawn among, evenly ({string.Join("/", count)}); the pick says so: {last.Why}");
        var a = new GatherScriptState(12345); var b = new GatherScriptState(12345); var sa = new List<int>(); var sb = new List<int>();
        for (int i = 0; i < 20; i++) { sa.Add(a.Decide(tie, F(i * 100f), P).Index); sb.Add(b.Decide(tie, F(i * 100f), P).Index); }
        Program.Check(sa.SequenceEqual(sb) && sa.Distinct().Count() == 2, "cost: the same seed draws the same ties again: " + string.Join("", sa));
        // the way the build planned: tiles walked + cells broken
        var walled = new List<GatherRow> { Ore(3, 0, 3f, walk: 9, walls: 2), Mine(6, 0, 6f) };
        var p1 = new GatherScriptState(1).Decide(walled, F(0), P);
        Program.Check(K(walled, p1) == "mine:6,0", "cost: 3 tiles away but 9 tiles of way and 2 cells to break (11) loses to an open target 6 tiles away: " + p1.Why);
        walled = new List<GatherRow> { Ore(3, 0, 3f, walk: 3, walls: 1), Mine(6, 0, 6f) };
        p1 = new GatherScriptState(1).Decide(walled, F(0), P);
        Program.Check(K(walled, p1) == "dig:3,0" && p1.Why.Contains("길 3칸 + 부술 칸 1") && Math.Abs(GatherScriptState.CostOf(walled[0], P) - 4f) < 0.001f, "cost: 3 tiles of way and 1 cell to break (4) wins over 6 open tiles: " + p1.Why);
        // a group goes before a single target only in a tie
        var g = Row("gather_group", "gather:mine:5,0|mine:6,0", 4.2f, 5, 0); g.Group = 6;
        var grp = new List<GatherRow> { Mine(1, 0, 4f), g };
        int gi = 0; for (uint seed = 1; seed <= 100; seed++) if (new GatherScriptState(seed).Decide(grp, F(0), P).Index == 1) gi++;
        g.Dist = 5f; int gf = 0; for (uint seed = 1; seed <= 100; seed++) if (new GatherScriptState(seed).Decide(grp, F(0), P).Index == 1) gf++;
        Program.Check(gi == 100 && gf == 0, $"cost: in a tie the group is taken ({gi}/100), a tile farther it is not ({gf}/100)");
        // visible before remembered, whatever the distances; the remembered ones by cost too
        var mix = new List<GatherRow> { Remembered(30, 0, 30f), Remembered(0, 12, 12f), Mine(9, 0, 9f) };
        p1 = new GatherScriptState(1).Decide(mix, F(0), P);
        Program.Check(p1.Rule == "R6a-보이는대상" && K(mix, p1) == "mine:9,0", "order: a target in view before a remembered one");
        mix.RemoveAt(2);
        p1 = new GatherScriptState(1).Decide(mix, F(0), P);
        Program.Check(p1.Rule == "R6b-기억한대상" && K(mix, p1) == "dig:0,12", "order: of the remembered targets the nearest: " + p1.Why);
        float kx, ky;
        Program.Check(GatherScriptState.KeyTile("dig:-30,-7", out kx, out ky) && kx == -30 && ky == -7 && GatherScriptState.KeyTile("gather:mine:-37,7|mine:-37,8", out kx, out ky) && kx == -37 && ky == 7
            && !GatherScriptState.KeyTile("break:123", out kx, out ky) && !GatherScriptState.KeyTile("", out kx, out ky), "keys: the tile of a target key (a group: its first member; an entity key: none)");
    }

    // what runs is finished; a look that shows another target takes it only when it is clearly nearer (and on the way)
    static void Keep()
    {
        var st = new GatherScriptState(1);
        var first = new List<GatherRow> { Ore(20, 0, 20f) };
        st.Decide(first, F(0), P);
        // a visible target runs, 20 tiles left: a new one 12 tiles away is not half; one 6 tiles away beside the way is taken;
        // one 6 tiles away off the way is not
        var look = new List<GatherRow> { Cont("dig:20,0"), Ore(12, 1, 12f) };
        var p = st.Decide(look, F(5, running: "dig:20,0"), P);
        Program.Check(p.Rule == "R6-하던채집계속", "keep: a new target that is not clearly nearer (12 of 20 tiles left) is not taken: " + p.Rule);
        look = new List<GatherRow> { Cont("dig:20,0"), Ore(-4, 5, 6.4f) };
        p = st.Decide(look, F(5, running: "dig:20,0"), P);
        Program.Check(p.Rule == "R6-하던채집계속", "keep: a near target off the way (6 tiles away, the other side) is not taken while a visible target runs: " + p.Rule);
        look = new List<GatherRow> { Cont("dig:20,0"), Ore(6, 1, 6.1f) };
        p = st.Decide(look, F(5, running: "dig:20,0"), P);
        Program.Check(p.Rule == "R6a-가는길에들름" && K(look, p) == "dig:6,1" && st.CommitKey == "dig:6,1" && st.Detours == 1 && p.Why.Contains("먼저 들름"), "keep: a target at most half as far and on the way is taken first: " + p.Rule + " — " + p.Why);
        // with the running target at hand nothing is taken first
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Mine(3, 0, 3f) }, F(0), P);
        p = st.Decide(new List<GatherRow> { Cont("mine:3,0"), Mine(1, 0, 1f) }, F(6, running: "mine:3,0"), P);
        Program.Check(p.Rule == "R6-하던채집계속", $"keep: with the running target within {P.DetourMinLeftTiles} tiles nothing is taken first: " + p.Rule);
        // the minimum hold still counts
        st = new GatherScriptState(1);
        st.Decide(first, F(0), P);
        p = st.Decide(new List<GatherRow> { Cont("dig:20,0"), Ore(6, 1, 6.1f) }, F(1, running: "dig:20,0"), P);
        Program.Check(p.Rule == "R6-하던채집계속", "keep: not within the minimum hold of what was just started");
    }

    // a failed target / one that ended without a gain: taken again once, left out the second time in a row
    static void Ends()
    {
        var rows = new List<GatherRow> { Mine(1, 0, 1f), Mine(20, 0, 9f) };
        var st = new GatherScriptState(1);
        var p = st.Decide(rows, F(0), P);
        st.NoteEnd("mine:1,0", 1, "길 없음: 내가 보거나 지나간 칸으로는 (3,4)까지 갈 수 있고, 거기서 목적지 (5,6)까지 직선 3칸. 목적지 쪽을 막는 것: 벽 2칸 (4,5) (4,6)(기억, 종류 모름)", 0.6f, P);
        p = st.Decide(rows, F(0.7f), P);
        Program.Check(K(rows, p) == "mine:1,0" && !st.Excluded("mine:1,0", 0.7f) && st.FailsInRow == 1 && st.Retries == 1, "fail: a target that failed once is not left out — the build still offers it, so it is taken again: " + K(rows, p));
        st.NoteEnd("mine:1,0", 1, "길 없음", 1.3f, P);
        p = st.Decide(rows, F(1.4f), P);
        Program.Check(K(rows, p) == "mine:20,0" && st.Excluded("mine:1,0", 1.4f) && st.Excluded("mine:1,0", 1.3f + P.FailExcludeSeconds - 1) && !st.Excluded("mine:1,0", 1.3f + P.FailExcludeSeconds + 1) && st.FailsInRow == 2,
            $"fail: the {P.SameTargetTries}nd failure in a row leaves it out {P.FailExcludeSeconds} s and the next is tried");
        st = new GatherScriptState(1);
        st.Decide(rows, F(0), P);
        st.NoteEnd("mine:1,0", 1, "도구 부족(추정 피해 20 ≤ 감소 40)", 1f, P);
        Program.Check(st.Excluded("mine:1,0", 1.1f), "fail: a tool-short failure is left out at once");
        // the rest after MaxTargetTries failures in a row is as it was (two of one target, one of the next)
        st = new GatherScriptState(1);
        st.Decide(rows, F(0), P); st.NoteEnd("mine:1,0", 1, "막힘", 1, P);
        st.Decide(rows, F(1.1f), P); st.NoteEnd("mine:1,0", 1, "막힘", 2, P);
        st.Decide(rows, F(2.1f), P); st.NoteEnd("mine:20,0", 1, "막힘", 3, P);
        p = st.Decide(rows, F(3.1f), P);
        Program.Check(st.SkipTargetsUntil > 3.1f && st.StallSteps == 1 && p.Index < 0, $"fail: {P.MaxTargetTries} failures in a row still rest the targets ({P.TargetCoolSeconds} s)");
        // done without a gain
        st = new GatherScriptState(1);
        st.Decide(rows, F(0), P);
        st.NoteEnd("mine:1,0", 0, "", 3, P);
        p = st.Decide(rows, F(3.1f), P);
        Program.Check(K(rows, p) == "mine:1,0" && !st.Excluded("mine:1,0", 3.1f), $"done without a gain: once, the target stays a choice and is taken again (was left out {P.DoneExcludeSeconds} s at once)");
        st.NoteEnd("mine:1,0", 0, "", 6, P);
        p = st.Decide(rows, F(6.1f), P);
        Program.Check(K(rows, p) == "mine:20,0" && st.Excluded("mine:1,0", 6 + P.DoneExcludeSeconds - 1), $"done without a gain: the second time in a row it is left out {P.DoneExcludeSeconds} s");
        // a gain in between starts the count over
        st = new GatherScriptState(1);
        st.Decide(rows, F(0), P); st.NoteEnd("mine:1,0", 0, "", 3, P);
        st.Decide(rows, F(3.1f, have: 1), P); st.NoteEnd("mine:1,0", 0, "", 6, P);
        st.Decide(rows, F(6.1f, have: 1), P);
        Program.Check(!st.Excluded("mine:1,0", 6.1f), "done: a gain in between starts the count over");
        // an exit that ended without anything is left out at once, as before
        var exit = new GatherRow { Kind = "explore", Key = "travel:area:1:7,0", ExKey = "exit:7,0", ExitMark = AIExploreJudge.ExitNew, Path = 4, Dist = 3f };
        var ex = new List<GatherRow> { exit };
        st = new GatherScriptState(1);
        st.Decide(ex, F(0), P); st.NoteEnd("travel:area:1:7,0", 0, "", 3, P);
        st.Decide(ex, F(3.1f, seen: 100), P);
        Program.Check(st.Excluded("exit:7,0", 3.2f), "done: an exit that ended without a gain is left out at once (unchanged)");
    }

    // a trip to a remembered target is finished: no walking to and fro between remembered targets
    static void Trip()
    {
        var st = new GatherScriptState(1);
        var start = new List<GatherRow> { Remembered(30, 0, 30f), Remembered(-28, 0, 32f) };
        var p = st.Decide(start, F(0), P);
        Program.Check(K(start, p) == "dig:30,0" && st.HeadKey == "dig:30,0", "trip: the nearest remembered target is headed for");
        // on the way a visible target clearly nearer is taken first (left behind it would be a walk back) …
        var look = new List<GatherRow> { Cont("dig:30,0"), Ore(12, 6, 6.3f) };
        p = st.Decide(look, F(5, running: "dig:30,0", x: 10, y: 0), P);
        Program.Check(p.Rule == "R6a-가는길에들름" && st.HeadKey == "dig:30,0", "trip: a visible target clearly nearer (6 of 20 tiles left) is taken first, off the straight way too; the trip is remembered: " + p.Why);
        st.NoteEnd("dig:12,6", 0, "", 8, P);
        // … then the trip goes on although another remembered target is now a little nearer
        var after = new List<GatherRow> { Remembered(30, 0, 19f), Remembered(-2, 6, 14f) };
        p = st.Decide(after, F(8.1f, have: 1, x: 12, y: 5), P);
        Program.Check(K(after, p) == "dig:30,0" && p.Why.Contains("마저 감"), "trip: after the stop the trip goes on (the other remembered target is not half as far): " + p.Why);
        // a remembered target at most half as far is taken instead
        st = new GatherScriptState(1);
        st.Decide(start, F(0), P);
        st.Leave("dig:99,99", 1f, "x", 0f);
        var near = new List<GatherRow> { Remembered(30, 0, 19f), Remembered(14, 9, 5f) };
        st.NoteEnd("dig:30,0", 2, "", 3, P);
        p = st.Decide(near, F(20f, x: 12, y: 5), P);
        Program.Check(K(near, p) == "dig:14,9" && st.HeadKey == "dig:14,9", "trip: a remembered target at most half as far is taken instead: " + p.Why);
        // the trip ends when it arrives or its target is left out
        st = new GatherScriptState(1);
        st.Decide(start, F(0), P); st.NoteEnd("dig:30,0", 0, "", 9, P);
        Program.Check(st.HeadKey == "", "trip: arrived → no longer headed for");
        st = new GatherScriptState(1);
        st.Decide(start, F(0), P); st.NoteEnd("dig:30,0", 1, "도구 부족", 9, P);
        p = st.Decide(start, F(9.1f), P);
        Program.Check(st.HeadKey == "dig:-28,0" && K(start, p) == "dig:-28,0", "trip: failed for good → the next nearest is headed for");
        // as it was: A, B, A
        var sto = new GatherScriptState(1);
        sto.Decide(start, F(0), PO);
        p = sto.Decide(new List<GatherRow> { Cont("dig:30,0"), Ore(12, 9, 9.2f) }, F(5, running: "dig:30,0", x: 10, y: 0), PO);
        Program.Check(p.Rule == "R6a-보이는대상", "trip (as it was, RouteOrder off): any visible target ended the trip, however far beside the way");
    }

    // user play 1, DECISION #42~#47 (t=218.8~235.8): a dig to the remembered ore (-29,-7) failed after 0.5 s (its walk was
    // re-planned round an object that came into view), the ore was left out 45 s, the neighbour (-30,-7) headed for, at the
    // 5 s look that run was dropped for the newly visible (-28,-4), and (-29,-7), (-30,-7) were walked back to afterwards.
    static void LogScene42()
    {
        string failed = "(-39,-20)에 서서 (-31,-10) 쪽으로 가다가 같은 곳에서 실행 실패: 길 없음: 내가 보거나 지나간 칸으로는 (3,4)까지 갈 수 있고, 거기서 목적지 (5,6)까지 직선 3칸. 목적지 쪽을 막는 것: 벽 2칸 (4,5) (4,6)(기억, 종류 모름) (길찾기 mod-astar) · 벽 0개 뚫음 · 가방 변화 없음";
        foreach (var (pp, name) in new[] { (PO, "before"), (P, "after") })
        {
            var st = new GatherScriptState(1531540306);
            var order = new List<string>(); int switched = 0;
            // #42: no target in view, the remembered ores (-29,-7) 18.4 and (-30,-7) 17.9 tiles away (and farther ones)
            var l42 = new List<GatherRow> { Remembered(-29, -7, 18.4f), Remembered(-30, -7, 17.9f), Remembered(-52, -16, 14.5f + 20f) };
            var p = st.Decide(l42, F(218.8f, have: 5, x: -39, y: -22.5f), pp); string k = K(l42, p); order.Add(k);
            st.NoteEnd(k, 1, failed, 219.3f, pp);
            // #43: the same two, 2.8 tiles farther north
            var l43 = new List<GatherRow> { Remembered(-29, -7, 16.2f), Remembered(-30, -7, 15.5f), Remembered(-52, -16, 34f) };
            p = st.Decide(l43, F(219.4f, have: 5, x: -39, y: -19.7f), pp); string k2 = K(l43, p); order.Add(k2);
            // #44: 5 s later at (-32,-9), what runs is 2.8 tiles away; (-28,-4) came into view 6.7 tiles away
            var l44 = new List<GatherRow> { Cont(k2), Ore(-28, -4, 6.7f, walk: 7, walls: 6) };
            if (k2 != "dig:-29,-7" && !st.Excluded("dig:-29,-7", 224.5f)) l44.Add(Ore(-29, -7, 3.6f));
            p = st.Decide(l44, F(224.5f, have: 6, running: k2, x: -32, y: -9), pp);
            if (p.Rule != "R6-하던채집계속") { switched++; order.Add(K(l44, p)); }
            if (pp.RouteOrder)
                Program.Check(k == k2 && !st.Excluded(k, 219.4f) && switched == 0 && p.Rule == "R6-하던채집계속",
                    $"log #42~#44 ({name}): after its 0.5 s failure the remembered ore is taken again (not left out), and the 5 s look keeps to it: {string.Join(" → ", order)}, switched {switched}");
            else
                Program.Check(k != k2 && st.Excluded(k, 219.4f) && switched == 1 && K(l44, p) == "dig:-28,-4",
                    $"log #42~#44 ({name}, as the log): the failed ore is left out, its neighbour headed for, and the 5 s look drops that for the new one: {string.Join(" → ", order)}, switched {switched}");
        }
    }

    // ---- a small body model: ores on a plane, a body that walks straight at WalkSpeed and mines a target it reaches.
    // A look is made when an action ends and every 5 s (the script's heartbeat). An ore within View tiles (both axes) is in
    // view; a known ore out of view is a remembered one (the nearest three, one per vein, as the build makes them direct).
    // memo: the build's route memo as it was — a target in view whose way was planned less than 10 s ago from within 6
    // tiles is not planned again and so is no choice of that look (AIExpedition.PlanCached, AIBrain.Candidates.cs).
    sealed class Walk
    {
        public const float View = 12f, Speed = 5.7f, MineSeconds = 1.5f;
        public readonly List<(int x, int y)> Ores; readonly HashSet<(int, int)> gone = new HashSet<(int, int)>();
        public float X, Y, T, Moved; public int Have, Looks, Switches, Detours, Returns, PingPong, Repicks;
        public readonly List<string> Order = new List<string>(); public readonly List<string> Events = new List<string>();
        readonly GatherScriptState st; readonly GatherScriptParams pp; readonly bool memo;
        readonly Dictionary<string, (float t, float x, float y)> planned = new Dictionary<string, (float, float, float)>();
        readonly List<(float x, float y)> been = new List<(float, float)>(); readonly List<string> rem = new List<string>(); readonly HashSet<string> open = new HashSet<string>();
        string run = "";
        public Walk(IEnumerable<(int, int)> ores, float x, float y, uint seed, GatherScriptParams pp, bool memo) { Ores = ores.ToList(); X = x; Y = y; st = new GatherScriptState(seed); this.pp = pp; this.memo = memo; }
        static float D(float ax, float ay, float bx, float by) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        bool InView((int x, int y) o) => Math.Abs(o.x - X) <= View && Math.Abs(o.y - Y) <= View;

        List<GatherRow> Rows()
        {
            var rows = new List<GatherRow>();
            if (run != "") rows.Add(Cont(run));
            var left = Ores.Where(o => !gone.Contains(o)).OrderBy(o => D(X, Y, o.x, o.y)).ToList();
            int plans = 0;
            foreach (var o in left.Where(InView))
            {
                string k = $"dig:{o.x},{o.y}"; if (k == run) continue;
                if (memo && planned.TryGetValue(k, out var m) && T - m.t < 10f && D(X, Y, m.x, m.y) <= Math.Max(6f, D(m.x, m.y, o.x, o.y) / 8f)) continue;
                if (plans++ >= 4) break;
                planned[k] = (T, X, Y);
                rows.Add(Ore(o.x, o.y, D(X, Y, o.x, o.y)));
            }
            var veins = new List<(int x, int y)>();
            foreach (var o in left.Where(o => !InView(o)))
            {
                string k = $"dig:{o.x},{o.y}"; if (k == run) continue;
                if (veins.Any(v => Math.Abs(v.x - o.x) <= 1 && Math.Abs(v.y - o.y) <= 1)) continue;
                if (veins.Count >= 3) break;
                veins.Add(o); rows.Add(Remembered(o.x, o.y, D(X, Y, o.x, o.y)));
            }
            return rows;
        }
        void Look()
        {
            Looks++;
            var rows = Rows();
            var p = st.Decide(rows, new GatherFacts { Now = T, Hp = 100, MaxHp = 100, Hunger = 80, GoalCount = Have, SeenCells = 100 + (int)Moved, RunningKey = run, X = X, Y = Y }, pp);
            if (p.Index < 0 || rows[p.Index].Kind == "continue") return;
            var r = rows[p.Index]; string id = r.Key;
            if (run != "" && run != id) { if (p.Rule.Contains("가는길에들름")) Detours++; else Switches++; Events.Add($"t={T:F0} {(p.Rule.Contains("가는길에들름") ? "들름" : "갈아탐")} {run} → {id}"); }
            // the counts of Tools/gather-route-scan.mjs
            if (open.Contains(id) && Order.Count > 0 && Order[Order.Count - 1] != id) { Repicks++; Events.Add($"t={T:F0} 다시 고름 {id}"); }
            if (D(X, Y, r.X, r.Y) > 12f && been.Any(b => D(b.x, b.y, r.X, r.Y) <= 6f)) { Returns++; Events.Add($"t={T:F0} 되돌아옴 {id} ({D(X, Y, r.X, r.Y):F1}칸)"); }
            if (r.Remembered) { if (rem.Count >= 2 && rem[rem.Count - 1] != id && rem[rem.Count - 2] == id) { PingPong++; Events.Add($"t={T:F0} 왕복 {id}"); } if (rem.Count == 0 || rem[rem.Count - 1] != id) rem.Add(id); }
            if (Order.Count == 0 || Order[Order.Count - 1] != id) Order.Add(id);
            open.Add(id); run = id; been.Add((X, Y));
        }
        public void RunAll(float maxSeconds = 600f)
        {
            Look();
            float nextLook = T + 5f;
            while (gone.Count < Ores.Count && T < maxSeconds)
            {
                if (run == "") { T += 0.1f; Look(); nextLook = T + 5f; if (run == "") T += 1f; continue; }
                GatherScriptState.KeyTile(run, out float tx, out float ty);
                float d = D(X, Y, tx, ty), reach = 1f;
                float need = d > reach ? (d - reach) / Speed : 0f;
                if (T + need > nextLook)
                {
                    float dt = nextLook - T, step = dt * Speed;
                    X += (tx - X) / d * step; Y += (ty - Y) / d * step; Moved += step; T = nextLook;
                    Look(); nextLook = T + 5f;
                    continue;
                }
                if (d > reach) { float step = d - reach; X += (tx - X) / d * step; Y += (ty - Y) / d * step; Moved += step; }
                T += need + MineSeconds;
                gone.Add(((int)tx, (int)ty)); Have++; open.Remove(run); been.Add((X, Y));
                st.NoteEnd(run, 0, "", T, pp); run = "";
            }
        }
        public string Line => $"moved {Moved:F1} tiles in {T:F0} s, mined {Have}/{Ores.Count}, 갈아탐 {Switches}, 들름 {Detours}, 다시 고름 {Repicks}, 되돌아옴 {Returns}, 기억한 대상 왕복 {PingPong}";
    }

    // user play 1, DECISION #116~#138 (t=371~441): the copper ores the log names in that stretch and where the body was at
    // #118. In the log: toward (-72,6) → dropped for (-70,8) → (-43,25) 32 tiles away with (-72,6), (-73,7) 3 tiles beside
    // it → dropped for (-40,26) → (-39,26) → (-45,33) → back 38 tiles to (-72,6) → dropped for (-73,7) → (-72,6) → toward
    // (-57,34) → dropped for (-43,25) → (-53,34): 154 tiles in 12 actions (Tools/gather-route-scan.mjs --from 116 --to 140).
    static readonly (int, int)[] Scene116 = { (-72, 6), (-73, 7), (-70, 8), (-43, 25), (-40, 26), (-39, 26), (-45, 33), (-45, 32), (-57, 34), (-53, 34) };
    static void LogScene116()
    {
        // the order a person would walk: always the nearest left (the same body model, no script)
        float nx = -52f, ny = 0.65f, nn = 0f; var left = Scene116.ToList();
        while (left.Count > 0) { var o = left.OrderBy(q => Math.Sqrt((q.Item1 - nx) * (q.Item1 - nx) + (q.Item2 - ny) * (q.Item2 - ny))).First(); float d = (float)Math.Sqrt((o.Item1 - nx) * (o.Item1 - nx) + (o.Item2 - ny) * (o.Item2 - ny)); if (d > 1f) { nn += d - 1f; nx += (o.Item1 - nx) / d * (d - 1f); ny += (o.Item2 - ny) / d * (d - 1f); } left.Remove(o); }

        var after = new Walk(Scene116, -52f, 0.65f, 3262138787u, P, false); after.RunAll();
        Console.WriteLine($"  GRO scene #116~#138, after  (route order, every look plans the near targets): {after.Line}");
        Console.WriteLine($"     order: {string.Join(" → ", after.Order)}");
        foreach (var e in after.Events) Console.WriteLine("     " + e);
        Program.Check(after.Have == Scene116.Length && after.Returns == 0 && after.PingPong == 0 && after.Repicks == 0 && after.Switches == 0,
            $"log #116~#138 (after): every ore mined with no walk back, no to and fro between remembered targets, nothing given up for another target: {after.Line}");
        Program.Check(after.Moved <= nn * 1.05f, $"log #116~#138 (after): the tiles moved are those of 'always the nearest left' ({after.Moved:F1} against {nn:F1})");

        // before: the choosing as it was and the route memo that hid targets, over 40 seeds (the log's seed first)
        float sum = 0f, min = float.MaxValue; int ret = 0, sw = 0, rep = 0, ping = 0, n = 0; Walk logSeed = null;
        for (uint s = 0; s < 40; s++)
        {
            var w = new Walk(Scene116, -52f, 0.65f, s == 0 ? 3262138787u : s, PO, true); w.RunAll();
            if (s == 0) logSeed = w;
            if (w.Have != Scene116.Length) continue;
            n++; sum += w.Moved; min = Math.Min(min, w.Moved); ret += w.Returns; sw += w.Switches; rep += w.Repicks; ping += w.PingPong;
        }
        Console.WriteLine($"  GRO scene #116~#138, before (as it was, the log's seed): {logSeed.Line}");
        Console.WriteLine($"     order: {string.Join(" → ", logSeed.Order)}");
        foreach (var e in logSeed.Events) Console.WriteLine("     " + e);
        Console.WriteLine($"  GRO scene #116~#138, before over {n} seeds: moved {sum / n:F1} tiles on average (least {min:F1}), per run 갈아탐 {sw / (float)n:F1}, 다시 고름 {rep / (float)n:F1}, 되돌아옴 {ret / (float)n:F1}, 왕복 {ping / (float)n:F1}");
        Program.Check(n == 40 && after.Moved < min && after.Moved < sum / n * 0.8f && sw + rep > n,
            $"log #116~#138: after moves less than every 'before' run ({after.Moved:F1} against {sum / n:F1} on average, least {min:F1}); before gave targets up for another {(sw + rep) / (float)n:F1} times a run, walked back {ret / (float)n:F1} times");
        // which part does what: the route order alone (the memo still hiding targets), the planning alone (the old choosing)
        var orderOnly = new Walk(Scene116, -52f, 0.65f, 3262138787u, P, true); orderOnly.RunAll();
        var planOnly = new Walk(Scene116, -52f, 0.65f, 3262138787u, PO, false); planOnly.RunAll();
        Console.WriteLine($"  GRO scene #116~#138, route order alone (targets still hidden by the memo): {orderOnly.Line}");
        Console.WriteLine($"  GRO scene #116~#138, planning alone (the old choosing): {planOnly.Line}");
        Program.Check(orderOnly.Have == Scene116.Length && planOnly.Have == Scene116.Length, "log #116~#138: each part alone still mines every ore (their numbers are printed above)");
        // other scenes: scattered clusters, 30 layouts — never a walk back, never a target given up
        int bad = 0; float worst = 0f;
        for (uint s = 1; s <= 30; s++)
        {
            uint r = s * 2654435761u; Func<int, int> next = m => { r ^= r << 13; r ^= r >> 17; r ^= r << 5; return (int)(r % (uint)m); };
            var ores = new HashSet<(int, int)>();
            for (int c = 0; c < 4; c++) { int cx = next(70) - 35, cy = next(70) - 35; for (int i = 0, k = 2 + next(3); i < k; i++) ores.Add((cx + next(4), cy + next(4))); }
            var w = new Walk(ores, 0f, 0f, s, P, false); w.RunAll();
            float gx = 0f, gy = 0f, g = 0f; var l2 = ores.ToList();
            while (l2.Count > 0) { var o = l2.OrderBy(q => Math.Sqrt((q.Item1 - gx) * (q.Item1 - gx) + (q.Item2 - gy) * (q.Item2 - gy))).First(); float d = (float)Math.Sqrt((o.Item1 - gx) * (o.Item1 - gx) + (o.Item2 - gy) * (o.Item2 - gy)); if (d > 1f) { g += d - 1f; gx += (o.Item1 - gx) / d * (d - 1f); gy += (o.Item2 - gy) / d * (d - 1f); } l2.Remove(o); }
            if (w.Have != ores.Count || w.Returns > 0 || w.PingPong > 0 || w.Switches > 0 || w.Repicks > 0) { bad++; Console.WriteLine($"     layout {s}: {w.Line} — {string.Join("; ", w.Events)}"); }
            worst = Math.Max(worst, w.Moved / Math.Max(1f, g));
        }
        Program.Check(bad == 0 && worst <= 1.35f, $"30 scattered layouts (4 clusters each): no walk back, no to and fro, nothing given up; at most {worst:F2} times the tiles of 'always the nearest left' (bad {bad})");
    }

    static void Wiring()
    {
        string gs = Src("AIBrain.GatherScript.cs"), cand = Src("AIBrain.Candidates.cs"), core = Src(Path.Combine("Core", "AIGatherScript.cs"));
        Program.Check(gs.Contains("r.X = t.tile.x; r.Y = t.tile.y; r.HasPos = true;") && gs.Contains("prepared.Context.Plans.TryGetValue(((long)t.tile.x << 32) ^ (uint)t.tile.y, out var planned)") && gs.Contains("r.Walk = planned.plan.path.Count; r.Walls = planned.plan.walls.Count;"),
            "wiring: a row gets its place, and a dig the way this build planned to it (only the build's own plans are read)");
        int at = cand.IndexOf("if (AIBrain.GatherScriptInCharge)\n", StringComparison.Ordinal);
        Program.Check(at > 0 && cand.IndexOf("goalRoutes.Clear();", at, StringComparison.Ordinal) > at && cand.IndexOf("for (int i = 0; i < near.Count && i < GoalRoutePlans; i++) goalRoutes.Add(near[i]);", at, StringComparison.Ordinal) > at
            && cand.Contains("var cands = deferredRoutes.FindAll(r => !query.IsExcluded(r.Key) && !AIExpedition.PlanCached(r.Key) && query.GoalItemOf(query.Find(r.Key)) != null);")
            && cand.Contains("_building.RouteCountHint = goalRoutes.Count;") && cand.Contains("if (!goalRoutes.Contains(route)) continue;") && !cand.Contains("ShouldPrepare") && !cand.Contains("query.Seal("),
            "wiring: while the script decides, the nearest goal ways are planned in every build (a way planned a moment ago is no longer skipped — its target stays a choice); the model's flow keeps its line; only the chosen goal ways are planned (no list pages)");
        Program.Check(core.Contains("public bool RouteOrder = true;") && core.Contains("if (P.RouteOrder && visible.Count > 0)") && core.Contains("if (visible.Count > 0) return Take(Weighted(rows, visible, P, pick), \"R6a-보이는대상\""),
            "wiring: the route order is on by default; the choosing as it was stays behind RouteOrder = false");
    }
}
