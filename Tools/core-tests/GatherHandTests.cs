// GHR: 채집 손 규칙 (handrule-design.md 개정 3, 6-1; Core/AIGatherHand.cs) — Q1 (a trip to a remembered goal target) and
// Q2 (an ore outside the goal on the way) by hand rules, only with GatherFacts.Hand (gatherhand.on).
//   A  the C# rules give the JS answers of the yes / no test on every scene (fixtures/gather-hand.tsv, made by
//      gather-hand-fixture.mjs from the test's own files; the 3b reference is defined in that tool)
//   B  the scores (information lines) and the lower bound of Q2 with the ore-count line on test
//   C  the rules plugged into the script: a scene's facts as rows → R6b on 'yes', the exploration / R5 on 'no'
//   and the scenes of 6-1 (running, defer, R6b0, gate, none, off, held, hp, ask-once, log, pull …)
// Runs after MVD2 (the differential watch is off: these looks change the picks on purpose).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

public static class GatherHandTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run()
    {
        Fixture();
        Running(); Defer(); R6b0(); Gate(); None(); Off(); Held(); Hp(); AskOnce(); Log(); Pull();
        OffClock(); OffCount(); OffBag(); OffMany(); Side();   // H3 (Q2)
        Above(); K3Entry();   // H5 (K3 입구)
        Resume(); HeldNoExit(); HeadLine1(); OffLetGo();   // 검수 반영 (handrule-impl-1-review: I1 · I2, 시험 보강)
        HaveDrop();   // 채집 얻음 셈 (have-fix, 2026-11-13): the put-off clock's goal items item by item
        PutOffDigs();   // dev-04 분석 6: the dig choices while Q1 puts the remembered targets off
        Wiring();
        DefaultOn();   // 손규칙기본켬 (2026-11-15): on by default, gatherhand.off = the script as before
    }

    // ---- rows and facts
    static GatherRow Rem(int x, int y, int walk, int walls, int hits, float dist = -1f) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = hits, Dist = dist >= 0f ? dist : walk, Seen = "1분_전" };
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, float fx, float fy, string id = null) => new GatherRow { Kind = "explore", Key = $"travel:area:{id ?? "1"}:{gx},{gy}", ExKey = $"exit:{gx},{gy}",
        Dist = gateSteps, X = gx, Y = gy, GateSteps = gateSteps, Path = path, ExitMark = AIExploreJudge.ExitNew, HasFrontier = true, FX = fx, FY = fy, Visits = 0, Rec = "미탐색" };
    static GatherRow Off(int x, int y, string item, int seen, bool side = false, float fromX = 0f, float fromY = 0f) => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", ExKey = $"mine:{x},{y}",
        OffOre = true, Side = side, Item = item, OreSeen = seen, HasPos = true, X = x, Y = y, Dist = (float)Math.Sqrt((x - fromX) * (x - fromX) + (y - fromY) * (y - fromY)) };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, int hp = 100, int pick = 400, string running = "", int goal = 0, bool hand = true) => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80,
        PickDur = pick, PickSpare = 0, BagEmpty = 20, Hand = hand, HandQ2 = hand, RunningKey = running, GoalCount = goal, GoalLeft = 5 };
    static object HandField(GatherScriptState st, string name)
    {
        var h = typeof(GatherScriptState).GetField("_hand", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(st);
        return h.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance).GetValue(h);
    }

    // ---- A · B · C: the fixture
    sealed class Scene { public Dictionary<string, string> V = new Dictionary<string, string>(); public string this[string k] => V[k]; public int I(string k) => int.Parse(V[k], CultureInfo.InvariantCulture); public float Fl(string k) => float.Parse(V[k], CultureInfo.InvariantCulture); }
    static List<Scene> Load(out List<string> sha)
    {
        sha = new List<string>();
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "gather-hand.tsv");
        if (!File.Exists(path)) path = Path.Combine(Directory.GetCurrentDirectory(), "Tools", "core-tests", "fixtures", "gather-hand.tsv");
        var l = new List<Scene>(); string[] head = null;
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith("# sha256", StringComparison.Ordinal)) { sha.Add(line); continue; }
            if (line.StartsWith("#", StringComparison.Ordinal) || line.Trim() == "") continue;
            var c = line.Split('\t');
            if (head == null) { head = c; continue; }
            var s = new Scene(); for (int i = 0; i < head.Length; i++) s.V[head[i]] = c[i];
            l.Add(s);
        }
        return l;
    }
    static GatherQ1Facts Q1Of(Scene s, bool idle) => new GatherQ1Facts { PickDur = s.I("pickDur"), Hits = s.I("hits"), Cost = s.Fl("cost"), HpFrac = s.Fl("hp") / s.Fl("maxHp"),
        Idle = idle ? s.Fl("idle") : -1f, WalkNew = s.Fl("walkNew"), DigNew = s.Fl("digNew") };
    static GatherQ2Facts Q2Of(Scene s, bool ores) => new GatherQ2Facts { BagEmpty = s.I("bagEmpty"), AimedEnemy = s.Fl("aimed"), HpFrac = s.Fl("hp") / s.Fl("maxHp"), Extra = s.Fl("extra"), Walls = s.I("walls"), OreSeen = ores ? s.I("oreSeen") : 0 };

    static void Fixture()
    {
        var all = Load(out var sha);
        var q1 = all.Where(s => s["q"] == "Q1").ToList(); var q2 = all.Where(s => s["q"] == "Q2").ToList();
        Program.Check(all.Count == 583 && q1.Count == 363 && q2.Count == 220 && sha.Count == 7, $"GHR fixture: {all.Count} scenes (Q1 {q1.Count}, Q2 {q2.Count}) with the sources' sha256 ({sha.Count}) — fixtures/gather-hand.tsv (gather-hand-fixture.mjs --check sees the sources unchanged)");
        // A
        var bad = new List<string>();
        foreach (var s in q1) { var a = AIGatherHand.Q1Rule(Q1Of(s, false), P); if ((a.Yes ? 1 : 0) != s.I("js_q1")) bad.Add(s["id"]); }
        Program.Check(bad.Count == 0, $"GHR A: Q1Rule (no put-off) gives the first test's JS q1Rule answer on all {q1.Count} Q1 scenes{(bad.Count > 0 ? " — differ: " + string.Join(",", bad.Take(8)) : "")}");
        bad.Clear();
        foreach (var s in q1) { var a = AIGatherHand.Q1Rule(Q1Of(s, true), P); if ((a.Yes ? 1 : 0) != s.I("js_q1d") || a.Line != s["js_q1d_line"]) bad.Add(s["id"] + ":" + a.Line + "/" + s["js_q1d_line"]); }
        Program.Check(bad.Count == 0, $"GHR A: Q1Rule with the put-off line gives the fixture tool's 3b reference (1 → 2 → 4 → 3b → 3 → 5) answer and line on all {q1.Count} Q1 scenes ({q1.Count(s => s["js_q1d_line"] == "3b")} by 3b){(bad.Count > 0 ? " — differ: " + string.Join(",", bad.Take(8)) : "")}");
        bad.Clear();
        foreach (var s in q2) { if ((AIGatherHand.Q2Rule(Q2Of(s, false), P).Yes ? 1 : 0) != s.I("js_q2")) bad.Add(s["id"] + "/q2"); if ((AIGatherHand.Q2Rule(Q2Of(s, true), P).Yes ? 1 : 0) != s.I("js_q2n")) bad.Add(s["id"] + "/ore"); }
        Program.Check(bad.Count == 0, $"GHR A: Q2Rule gives the JS q2Rule answer (no ore count) and the ore-count line's answer on all {q2.Count} Q2 scenes{(bad.Count > 0 ? " — differ: " + string.Join(",", bad.Take(8)) : "")}");
        // B: the scenes the second test scored, its consensus labels
        double Acc(IEnumerable<Scene> set, Func<Scene, bool> yes) { var l = set.ToList(); return l.Count == 0 ? 0 : l.Count(s => (yes(s) ? 1 : 0) == s.I("lab")) / (double)l.Count; }
        IEnumerable<Scene> Of(List<Scene> l, string split) => l.Where(s => s["scored"] == "1" && s["lab"] != "-" && s["split"] == split);
        double q1te = Acc(Of(q1, "test"), s => AIGatherHand.Q1Rule(Q1Of(s, false), P).Yes), q1d = Acc(Of(q1, "test"), s => AIGatherHand.Q1Rule(Q1Of(s, true), P).Yes);
        var deferTest = Of(q1, "test").Where(s => s["group"] == "격자-미룸");
        double q1dd = Acc(deferTest, s => AIGatherHand.Q1Rule(Q1Of(s, true), P).Yes);
        double q2te = Acc(Of(q2, "test"), s => AIGatherHand.Q2Rule(Q2Of(s, false), P).Yes), q2n = Acc(Of(q2, "test"), s => AIGatherHand.Q2Rule(Q2Of(s, true), P).Yes);
        Program.Check(true, $"GHR B (information): Q1 test (n {Of(q1, "test").Count()}) hand rules {q1te:P1}, with the put-off line {q1d:P1} (its put-off scenes {q1dd:P1}, n {deferTest.Count()} — [사후] in hybrid.md); Q2 test (n {Of(q2, "test").Count()}) hand rules {q2te:P1}");
        Program.Check(q2n >= 0.976 - 1e-9, $"GHR B: Q2 with the ore-count line on test {q2n:P1} ≥ 97.6% (the second test's value)");
        // C: plugged into the script (scenes the script can state: no put-off — the clock is the state's —, no dug-to new ground)
        int ok = 0, n = 0; bad.Clear();
        foreach (var s in q1)
        {
            if (s.Fl("idle") >= 0f || s.Fl("digNew") >= 0f && s.Fl("walkNew") < 0f) continue;
            n++;
            var st = new GatherScriptState(5);
            int cost = (int)s.Fl("cost");
            var rows = new List<GatherRow> { Rem(40, 0, cost, 0, s.I("hits")), Ctl("wait") };
            if (s.Fl("walkNew") >= 0f) rows.Insert(1, Exit(-3, 0, (int)s.Fl("walkNew"), (int)s.Fl("walkNew") + 10, -20f, 0f));
            var f = F(10f, 0f, 0f, hp: (int)Math.Round(s.Fl("hp") / s.Fl("maxHp") * 1000), pick: s.I("pickDur")); f.MaxHp = 1000;
            var p = st.Decide(rows, f, P);
            bool yes = s.I("js_q1") == 1;
            bool good = yes ? p.Rule == "R6b-기억한대상" : p.Rule == "R6c-걸어서새곳" || p.Rule == "R6f-가본출구" || p.Rule.StartsWith("R5", StringComparison.Ordinal);
            if (good) ok++; else bad.Add(s["id"] + ":" + p.Rule);
        }
        FixtureQ2(q2);
        Program.Check(ok == n && n > 200, $"GHR C (Q1): the scene's facts as rows into the script — {ok}/{n} scenes pick R6b on the JS 'yes' and the exploration / R5 on 'no'{(bad.Count > 0 ? " — differ: " + string.Join(",", bad.Take(6)) : "")}");
    }

    // Q2 into the script: the scene's ore half its extra tiles away with nowhere to go on to (there and back = the extra), the
    // walls 0 scenes (a standing mine)
    static void FixtureQ2(List<Scene> q2)
    {
        int ok = 0, n = 0; var bad = new List<string>();
        foreach (var s in q2)
        {
            if (s.I("walls") != 0) continue;
            n++;
            var st = new GatherScriptState(6);
            float d = s.Fl("extra") / 2f;
            var m = new GatherRow { Kind = "mine", Key = "mine:ore", ExKey = "mine:ore", OffOre = true, Item = "TinOre", OreSeen = s.I("oreSeen"), HasPos = true, X = d, Y = 0f, Dist = d };
            var f = F(10f, 0f, 0f, hp: (int)Math.Round(s.Fl("hp") / s.Fl("maxHp") * 1000)); f.MaxHp = 1000; f.BagEmpty = s.I("bagEmpty"); f.AimedEnemy = s.Fl("aimed");
            var p = st.Decide(new List<GatherRow> { m, Ctl("wait") }, f, P);
            bool yes = s.I("js_q2n") == 1, good = yes ? p.Rule == "R6o-목표밖광석" : p.Rule != "R6o-목표밖광석";
            if (good) ok++; else bad.Add(s["id"] + ":" + p.Rule);
        }
        Program.Check(ok == n && n > 100, $"GHR C (Q2): the scene's facts as rows into the script — {ok}/{n} scenes (no walls) pick R6o on the JS 'yes' (with the ore-count line) and something else on 'no'{(bad.Count > 0 ? " — differ: " + string.Join(",", bad.Take(6)) : "")}");
    }

    // ---- GHR-offore-clock (F5): no goal item nor new cell for 140 s, then R6o — 15 s of it later no self-recovery step, no
    // PreferDig, no request upward, the head's clock put off as long; the watch that sees it leaves only that ore out
    static void OffClock()
    {
        (GatherScriptState st, List<string> rules, int steps0, bool replan, GatherRow m) Run(bool watch)
        {
            var st = new GatherScriptState(121); var e = Exit(3, 0, 3, 30, 40f, 0f, "oc");
            st.Decide(new List<GatherRow> { e, Ctl("wait") }, F(0f, 0f, 0f), P);
            for (int t = 1; t < 140; t++) st.Decide(new List<GatherRow> { Ctl("continue"), Ctl("wait") }, F(t, t, 0f, running: e.Key), P);
            var m = Off(142, 1, "TinOre", 1, fromX: 140f);
            var rules = new List<string>();
            var p0 = st.Decide(new List<GatherRow> { m, Ctl("continue"), Ctl("wait") }, F(140f, 140f, 0f, running: e.Key), P); rules.Add(p0.Rule);
            int steps0 = st.StallSteps; bool replan = false;
            for (int t = 141; t <= 155; t++)
            {
                var f = F(t, 140f, 0f, running: m.Key); if (watch && t >= 150) f.WatchStalled = true;
                var q = st.Decide(new List<GatherRow> { m, Ctl("continue"), Ctl("wait") }, f, P); rules.Add(q.Rule); replan |= q.Replan;
            }
            return (st, rules, steps0, replan, m);
        }
        var (a, ra, s0, rp, m1) = Run(false);
        Program.Check(ra[0] == "R6o-목표밖광석" && ra.Skip(1).All(x => x == "R6o-챙기기계속") && a.StallSteps == s0 && !a.PreferDig && !rp && Math.Abs(a.HeadAt - 15f) < 0.01f,
            $"GHR-offore-clock: 140 s without a goal item, then an off-ore mine for 15 s — {ra[0]} then {string.Join(",", ra.Skip(1).Distinct())}, self-recovery steps {s0} → {a.StallSteps}, PreferDig {a.PreferDig}, request upward {rp}, the head's clock put off to {a.HeadAt:F1} (A4)");
        var (b, rb, s1, rp2, m2) = Run(true);
        Program.Check(b.StallSteps == s1 && !b.PreferDig && b.Excluded(m2.ExKey, 156f) && rb.Last() != "R6o-챙기기계속",
            $"GHR-offore-clock: the no-progress watch on the off-ore mine leaves only that ore out (excluded {b.Excluded(m2.ExKey, 156f)}, steps {s1} → {b.StallSteps}, PreferDig {b.PreferDig}, then {rb.Last()})");
    }

    // ---- GHR-offore-count: an off-ore end changes none of the target counts, keeps the trip (HeadKey) going
    static void OffCount()
    {
        foreach (int status in new[] { 0, 1 })
        {
            var st = new GatherScriptState(131); var t = Rem(0, 60, 70, 5, 10); var m = Off(1, 5, "TinOre", 2, fromX: 0f, fromY: 2f);
            var p0 = st.Decide(new List<GatherRow> { t, Ctl("wait") }, F(0f, 0f, 0f), P);
            var p1 = st.Decide(new List<GatherRow> { t, m, Ctl("continue"), Ctl("wait") }, F(1f, 0f, 1f, running: t.Key), P);   // 검수 보강 (M21): not within 2 s of the target's start
            if (p1.Rule != "R6-하던채집계속") Program.Check(false, "GHR-offore-count: within 2 s of a target's start no R6o — " + p1.Rule);
            int fails = st.FailsInRow, dng = st.DoneNoGain;
            var p3 = st.Decide(new List<GatherRow> { t, m, Ctl("continue"), Ctl("wait") }, F(3f, 0f, 2f, running: t.Key), P);
            var p5 = st.Decide(new List<GatherRow> { t, m, Ctl("continue"), Ctl("wait") }, F(5f, 1f, 4f, running: m.Key), P);
            st.NoteEnd(m.Key, status, status == 0 ? "" : "막힘", 6f, P);
            object doneKey = typeof(GatherScriptState).GetField("_doneKey", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(st);
            var p7 = st.Decide(new List<GatherRow> { t, Ctl("wait") }, F(7f, 1f, 4f), P);
            string stats = st.HandStatsText();
            Program.Check(p0.Rule == "R6b-기억한대상" && p3.Rule == "R6o-목표밖광석" && p5.Rule == "R6o-챙기기계속" && st.FailsInRow == fails && st.DoneNoGain == dng && doneKey == null && p7.Rule == "R6b-기억한대상" && st.HeadKey == t.ExKey
                && (status == 0 ? stats.EndsWith("offore walls 1", StringComparison.Ordinal) : st.Excluded(m.ExKey, 7f)),
                $"GHR-offore-count ({(status == 0 ? "done" : "failed")}): a trip going ({p0.Rule}) takes the ore beside its way ({p3.Rule}, {p5.Rule}); its end leaves FailsInRow {st.FailsInRow}, DoneNoGain {st.DoneNoGain}, no 'done' to judge, the trip {st.HeadKey} goes on ({p7.Rule}){(status == 0 ? " — " + stats : ", the ore left out")}");
        }
    }

    // ---- GHR-offore-bag: one goal item — 2 empty slots yes, 1 no; two goal items not in the bag yet — 2 no, 3 yes
    static void OffBag()
    {
        string R(int empty, int missing)
        {
            var st = new GatherScriptState(141); var f = F(10f, 0f, 0f); f.BagEmpty = empty; f.GoalMissing = missing;
            return st.Decide(new List<GatherRow> { Off(3, 0, "TinOre", 1), Ctl("wait") }, f, P).Rule;
        }
        string a = R(2, 1), b = R(1, 1), c = R(2, 2), d = R(3, 2);
        Program.Check(a == "R6o-목표밖광석" && b != a && c != a && d == a, $"GHR-offore-bag: one goal item: 2 empty slots {a}, 1 {b}; two goal items not in the bag: 2 {c}, 3 {d}");
    }

    // ---- GHR-offore-many: 24 tiles more — 4 of that ore in view no, 5 yes (the limit 30)
    static void OffMany()
    {
        string R(int seen) => new GatherScriptState(151).Decide(new List<GatherRow> { Off(12, 0, "CopperOre", seen), Ctl("wait") }, F(10f, 0f, 0f), P).Rule;
        string a = R(4), b = R(5);
        Program.Check(a != "R6o-목표밖광석" && b == "R6o-목표밖광석", $"GHR-offore-many: an ore 12 tiles away with nowhere to go on (24 more): 4 in view {a}, 5 in view {b}");
    }

    // ---- GHR-side: an unfilled secondary goal's ore before any ore at the same extra; a visible goal target nearer goes first
    static void Side()
    {
        var st = new GatherScriptState(161);
        var p = st.Decide(new List<GatherRow> { Off(5, 0, "CopperOre", 1), Off(0, 5, "TinOre", 1, side: true), Ctl("wait") }, F(10f, 0f, 0f), P);
        var st2 = new GatherScriptState(162);
        var v = new GatherRow { Kind = "mine", Key = "mine:2,0", ExKey = "mine:2,0", Progress = true, HasPos = true, X = 2, Y = 0, Dist = 2f };
        var p2 = st2.Decide(new List<GatherRow> { Off(3, 0, "TinOre", 1), v, Ctl("wait") }, F(10f, 0f, 0f), P);
        var recs = st.TakeHandRecords();
        Program.Check(p.Rule == "R6o-목표밖광석" && st.CommitKey == "mine:0,5" && st.CommitTier == "offore-side" && p2.Rule == "R6a-보이는대상" && recs.Any(r => r.Q == "Q2" && r.Get("side") == "1"),
            $"GHR-side: the secondary goal's ore is taken first at the same extra ({p.Rule} {st.CommitKey} {st.CommitTier}); a visible goal target nearer than the ore goes first ({p2.Rule}); {recs.FirstOrDefault(r => r.Q == "Q2")?.Text()}");
    }

    // ---- GHR-running (F1 · R2): the exploration that runs is the 'near new ground' — what is left to its gate (3 → … → 0
    // once passed), never the 35 to its new ground
    static void Running()
    {
        var st = new GatherScriptState(11);
        var target = Rem(0, 100, 120, 10, 20);
        var exit = Exit(3, 0, 3, 35, 35f, 0f);
        var p = st.Decide(new List<GatherRow> { target, exit, Ctl("wait") }, F(10f, 0f, 0f), P);
        bool first = p.Rule == "R6c-걸어서새곳" && st.CommitKey == exit.ExKey;
        var rules = new List<string>(); bool noB = true;
        float x = 0f;
        for (int k = 1; k <= 30; k++)
        {
            x = k <= 3 ? k * 1f : 3f + (k - 3) * 1.5f;   // through the gate at 3, then on 40 tiles past it
            var q = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("wait") }, F(10f + k, x, 0f, running: exit.Key), P);
            rules.Add(q.Rule); if (q.Rule.StartsWith("R6b", StringComparison.Ordinal)) noB = false;
        }
        var recs = st.TakeHandRecords();
        var r0 = recs.FirstOrDefault(r => r.Q == "Q1");
        Program.Check(first && noB && rules.Skip(2).All(r => r == "R6-탐험계속") && r0 != null && r0.Line == "3" && r0.Get("new") == "gate3" && r0.Get("path") == "35",
            $"GHR-running: a running exploration whose gate is 3 tiles away and new ground 35 keeps line 3 'no' (R6-탐험계속, no R6b) while the body walks to the gate and {x - 3:F0} tiles past it (0 once passed, never 35) — {string.Join(" ", rules.Distinct())}; record {r0?.Text()}");
        // a dig to new ground that runs: its cell is the gate
        var st2 = new GatherScriptState(12);
        var dig = new GatherRow { Kind = "dig", Key = "dig:5,0", ExKey = "dig:5,0", Dist = 5f, X = 5, Y = 0, DigMark = AIExploreJudge.DigNew, Path = 40 };
        var d1 = st2.Decide(new List<GatherRow> { target, dig, Ctl("wait") }, F(10f, 0f, 0f), P);
        Program.Check(d1.Rule == "R6b-기억한대상", $"GHR-running: with only a dig to new ground offered (not asked: 파서 갈 새 곳 모름) Q1 says yes by line 5 — {d1.Rule}");
        // a dig to new ground taken (no remembered target then) and running, a target remembered after: its cell is the gate
        var st3 = new GatherScriptState(13);
        var e1 = st3.Decide(new List<GatherRow> { dig, Ctl("wait") }, F(10f, 0f, 0f), P);
        var e2 = st3.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("wait") }, F(13f, 1f, 0f, running: dig.Key), P);
        var dr = st3.TakeHandRecords().FirstOrDefault(r => r.Q == "Q1");
        Program.Check(e1.Rule == "R6d-파서새곳" && e2.Rule == "R6-탐험계속" && dr != null && dr.Line == "3" && dr.Get("new") == "gate4" && dr.Get("rec") == "돌고있음",
            $"GHR-running: a running dig to new ground counts with its dig cell as the gate (4 tiles left) — {e1.Rule} → {e2.Rule}; {dr?.Text()}");
    }

    // ---- GHR-defer (F1): an open cave where new exits come all the time: the first R6b when 120 s pass with no goal item
    // (3b); a goal item on the way starts the 120 s again; a trip that failed within 2 s leaves the clock as it was
    static void Defer()
    {
        float T0 = 100f;
        (float first, GatherScriptState st, List<HandRecord> recs) Sim(int gainAt, Func<int, int> goalOf = null, int awayFrom = -1, int awayTo = -1)
        {
            var st = new GatherScriptState(21); var recs = new List<HandRecord>();
            var target = Rem(0, 200, 150, 20, 40);
            string runKey = ""; float x = 0f; int goal = 0; GatherRow exit = null;
            for (int k = 0; k <= 400; k++)
            {
                float now = T0 + k; x = k;
                if (gainAt >= 0 && k == gainAt) goal++;
                if (goalOf != null) goal = goalOf(k);
                if (k == awayFrom) st.Away();
                if (k >= awayFrom && k < awayTo) continue;   // the script is away (a fight): no look
                var rows = new List<GatherRow> { target, Ctl("wait") };
                if (k % 10 == 0)
                {
                    if (exit != null) st.NoteEnd(exit.Key, 0, "", now - 0.1f, P);
                    exit = Exit((int)x + 3, 0, 3, 30, x + 20f, 0f, "c" + k); rows.Insert(1, exit); runKey = "";
                }
                else { rows.Insert(1, Ctl("continue")); runKey = exit.Key; }
                var p = st.Decide(rows, F(now, x, 0f, running: runKey, goal: goal), P);
                recs.AddRange(st.TakeHandRecords());
                if (p.Rule == "R6b-기억한대상") return (now, st, recs);
                if (p.Rule == "R6c-걸어서새곳") runKey = exit.Key;
            }
            return (-1f, st, recs);
        }
        var (f1, st1, rec1) = Sim(-1);
        var yes = rec1.LastOrDefault(r => r.Q == "Q1" && r.Ans == "yes");
        Program.Check(f1 >= T0 + 120f && f1 <= T0 + 121f && yes != null && yes.Line == "3b" && rec1.First(r => r.Q == "Q1").Line == "3",
            $"GHR-defer: first 'no' by line 3 at {T0}, no R6b before, the first R6b at {f1} (put off 120 s with no goal item, line 3b; record {yes?.Text()})");
        var (f2, _, rec2) = Sim(60);
        var y2 = rec2.LastOrDefault(r => r.Q == "Q1" && r.Ans == "yes");
        Program.Check(f2 >= T0 + 180f && f2 <= T0 + 181f && y2 != null && y2.Line == "3b" && y2.Get("got") == "1",
            $"GHR-defer: a goal item got 60 s in starts the 120 s again — the first R6b at {f2} (record got={y2?.Get("got")} idle={y2?.Get("idle")} defer={y2?.Get("defer")})");
        // 검수 시험 보강 (M2b): a count that fell (stored, used) and rose again to where it was is no gain — 120 s as before
        var (f3, _, rec3) = Sim(-1, k => k < 30 ? 1 : k < 60 ? 0 : 1);
        Program.Check(f3 >= T0 + 120f && f3 <= T0 + 121f, $"GHR-defer: a goal count 1 → 0 (30 s) → 1 (60 s) is no gain — the first R6b still at {f3}");
        // 검수 시험 보강 (M10): 50 s away (a fight) do not count — the first R6b 50 s later
        var (f4, _, _) = Sim(-1, null, 40, 90);
        Program.Check(f4 >= T0 + 170f && f4 <= T0 + 172f, $"GHR-defer: 50 s with the script away (40 → 90; 51 s from the last look) are taken out of the put-off clock — the first R6b at {f4} (3b at 171; the exploration taken at 170 holds its 2 s first; without it: 120)");
        // a trip of 3b that failed after 1.5 s: the clock is not set back (the next look takes it again)
        var st = st1; var target = Rem(0, 200, 150, 20, 40);
        float t = f1 + 1f;
        var a1 = st.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("wait") }, F(t, 121f, 0f, running: target.Key), P);
        st.NoteEnd(target.Key, 1, "길이 막힘", t + 0.5f, P);
        float deferAt = (float)HandField(st, "DeferAt");
        var a2 = st.Decide(new List<GatherRow> { target, Ctl("wait") }, F(t + 1f, 121f, 0f), P);
        var outs = st.TakeHandRecords().Where(r => r.Out).ToList();
        Program.Check(a1.Rule == "R6-하던채집계속" && deferAt >= 0f && a2.Rule == "R6b-기억한대상" && outs.Count == 1 && outs[0].Get("end") == "fail" && outs[0].Get("line") == "3b",
            $"GHR-defer: a 3b trip that failed within 2 s does not set the clock back (put off since {deferAt}; next look {a2.Rule}); SCRIPT-HAND-OUT {outs.FirstOrDefault()?.Text()}");
        // a trip that went on 2 s: the clock starts over
        var st3 = Sim(-1).st; var b1 = st3.Decide(new List<GatherRow> { target, Ctl("continue"), Ctl("wait") }, F(f1 + 3f, 121f, 0f, running: target.Key), P);
        Program.Check(b1.Rule == "R6-하던채집계속" && (float)HandField(st3, "DeferAt") < 0f, "GHR-defer: a trip that went on MinHoldSeconds (2 s) starts the put-off clock over");
    }

    // ---- GHR-have (채집 얻음 셈, have-fix 2026-11-13; have-drop.md): the goal count was the sum of the step's item and the
    // materials the build wants now, so a material no longer short fell out of it (live14 N1: copper 0 + wood 4 = 4 → 0).
    // The put-off clock's 'goal item' reads the items one by one: a material leaving the set is neither a gain nor a loss.
    const int Cu = 101, Wd = 202;   // CopperOre, Wood (any two item ids)
    static GatherFacts Bag(GatherFacts f, int cu, int wood, bool woodCounted)
    {
        f.GoalBag = new Dictionary<int, int> { { Cu, cu }, { Wd, wood } };
        f.GoalItems = woodCounted ? new[] { Cu, Wd } : new[] { Cu };
        f.GoalCount = cu + (woodCounted ? wood : 0);   // the sum as the wiring writes it (have=); not read for 'gained'
        return f;
    }
    static void HaveDrop()
    {
        float T0 = 100f;
        (float first, HandRecord yes) Sim(Func<int, (int cu, int wood, bool counted)> bagOf)
        {
            var st = new GatherScriptState(21); var recs = new List<HandRecord>();
            var target = Rem(0, 200, 150, 20, 40);
            string runKey = ""; GatherRow exit = null;
            for (int k = 0; k <= 400; k++)
            {
                float now = T0 + k, x = k;
                var rows = new List<GatherRow> { target, Ctl("wait") };
                if (k % 10 == 0)
                {
                    if (exit != null) st.NoteEnd(exit.Key, 0, "", now - 0.1f, P);
                    exit = Exit((int)x + 3, 0, 3, 30, x + 20f, 0f, "c" + k); rows.Insert(1, exit); runKey = "";
                }
                else { rows.Insert(1, Ctl("continue")); runKey = exit.Key; }
                var b = bagOf(k);
                var p = st.Decide(rows, Bag(F(now, x, 0f, running: runKey), b.cu, b.wood, b.counted), P);
                recs.AddRange(st.TakeHandRecords());
                if (p.Rule == "R6b-기억한대상") return (now, recs.LastOrDefault(r => r.Q == "Q1" && r.Ans == "yes"));
                if (p.Rule == "R6c-걸어서새곳") runKey = exit.Key;
            }
            return (-1f, null);
        }
        // the wood (short: counted) gathered 0 → 4 at 10 s, no longer short at 20 s (leaves the set, still 4 in the bag), a copper ore at 60 s
        var (f1, y1) = Sim(k => (k >= 60 ? 1 : 0, k >= 10 ? 4 : 0, k < 20));
        Program.Check(f1 >= T0 + 180f && f1 <= T0 + 181f && y1 != null && y1.Line == "3b" && y1.Get("got") == "5",
            $"GHR-have: the wood leaves the counted set (sum 4 → 0), then a copper ore — counted as a goal item at once (got 4 + 1), the 120 s start again at 60 s: first R6b at {f1} (the sum: 130, the copper stayed under the most 4) record got={y1?.Get("got")} idle={y1?.Get("idle")}");
        // the wood only leaves: no gain and no loss — 120 s from its last rise (10 s)
        var (f2, y2) = Sim(k => (0, k >= 10 ? 4 : 0, k < 20));
        Program.Check(f2 >= T0 + 130f && f2 <= T0 + 131f && y2 != null && y2.Get("got") == "4",
            $"GHR-have: a material that only leaves the set is no goal item — first R6b at {f2} (120 s after the wood's last rise at 10 s), got={y2?.Get("got")}");
        // a material that comes into the set with some in the bag already (6 wood, 30 s) is no goal item either
        var (f3, y3) = Sim(k => (0, k >= 10 && k < 30 ? 4 : k >= 30 ? 6 : 0, k < 20 || k >= 30));
        Program.Check(f3 >= T0 + 130f && f3 <= T0 + 131f && y3 != null && y3.Get("got") == "4",
            $"GHR-have: wood counted again at 30 s with 6 in the bag (it rose while not counted) is no goal item — first R6b at {f3} (the sum: 150, 6 over the most 4), got={y3?.Get("got")}");
        // the look that sees the wood rise 4 → 8 is the look it stops being short: that rise is a gain (read from the bag)
        var (f4, y4) = Sim(k => (0, k >= 20 ? 8 : k >= 10 ? 4 : 0, k < 20));
        Program.Check(f4 >= T0 + 140f && f4 <= T0 + 141f && y4 != null && y4.Get("got") == "8",
            $"GHR-have: the wood's last rise (4 → 8) seen at the look it leaves the set still counts — first R6b at {f4}, got={y4?.Get("got")}");
        // per item, the most since the put-off started still holds (개정 3 확인 고치면 좋음 3): copper 1 → 0 → 1 is no gain
        var (f5, y5) = Sim(k => (k >= 20 && k < 40 ? 1 : k >= 60 ? 1 : 0, 0, true));
        Program.Check(f5 >= T0 + 140f && f5 <= T0 + 141f && y5 != null && y5.Get("got") == "1",
            $"GHR-have: copper 1 (20 s) → 0 (40 s, used) → 1 (60 s) is one goal item, at 20 s — first R6b at {f5}, got={y5?.Get("got")}");
        // 검수 review-have 고치면 좋음 2: wood 10 (counted) leaves the set at 20 s, is used down to 3 outside it (30 s), comes back in
        // at 40 s and is gathered back to 10 (50 s) — under its most since the put-off started: no gain (the most is kept while it is out)
        var (f6, y6) = Sim(k => (0, k >= 10 && k < 30 ? 10 : k >= 50 ? 10 : k >= 30 ? 3 : 0, k < 20 || k >= 40));
        Program.Check(f6 >= T0 + 130f && f6 <= T0 + 131f && y6 != null && y6.Get("got") == "10",
            $"GHR-have: wood out of the set, used 10 → 3, back in and back to 10 is no goal item (its most 10 kept) — first R6b at {f6} (forgetting: 170), got={y6?.Get("got")}");
        // … and over its most it is: back to 12 at 50 s → 2 more, the 120 s from 50 s
        var (f7, y7) = Sim(k => (0, k >= 10 && k < 30 ? 10 : k >= 50 ? 12 : k >= 30 ? 3 : 0, k < 20 || k >= 40));
        Program.Check(f7 >= T0 + 170f && f7 <= T0 + 171f && y7 != null && y7.Get("got") == "12",
            $"GHR-have: back in and over its most (12 > 10) counts the rise over the most — first R6b at {f7}, got={y7?.Get("got")}");
        // the trip's record (SCRIPT-HAND-OUT gained): taken with copper 0 + wood 4 (short), the wood leaves, one copper ore — gained 1 (the sum: 0)
        var tst = new GatherScriptState(23); var near = Rem(0, 20, 20, 0, 5);
        var t1 = tst.Decide(new List<GatherRow> { near, Ctl("wait") }, Bag(F(10f, 0f, 0f), 0, 4, true), P);
        var t2 = tst.Decide(new List<GatherRow> { near, Ctl("continue"), Ctl("wait") }, Bag(F(11f, 0f, 5f, running: near.Key), 0, 4, false), P);
        tst.NoteEnd(near.Key, 0, "", 12f, P);
        tst.Decide(new List<GatherRow> { Ctl("wait") }, Bag(F(12.5f, 0f, 20f), 1, 4, false), P);
        var tout = tst.TakeHandRecords().Where(r => r.Out).ToList();
        Program.Check(t1.Rule == "R6b-기억한대상" && t2.Rule == "R6-하던채집계속" && tout.Count == 1 && tout[0].Get("end") == "done" && tout[0].Get("gained") == "1",
            $"GHR-have: SCRIPT-HAND-OUT gained is item by item — the wood left the set during the trip, one copper ore: {t1.Rule} → {t2.Rule}; {string.Join(" | ", tout.Select(r => r.Text()))}");
    }

    // ---- GHR-putoff (dev-04 분석 6; pingpong-h1.md 5절 후보 2): the build made the exploration's dig choices for the gather
    // script only with no goal step, and a remembered target counted as one — while Q1 said 'no' (the trip put off) the script
    // explored without them (R6d only after NOPROGRESS). GatherScriptState.HandPutOff: Q1 put the targets off and no trip is
    // set or held; the build (AIBrain.GatherHandPutOff, gatherhand.on only) then makes them as with no remembered target.
    static void PutOffDigs()
    {
        var far = Rem(0, 200, 150, 20, 40); var near = Rem(0, 20, 20, 0, 5); var exit = Exit(3, 0, 3, 20, 20f, 0f);
        var st = new GatherScriptState(51);
        var p1 = st.Decide(new List<GatherRow> { far, exit, Ctl("wait") }, F(10f, 0f, 0f), P);
        bool off1 = st.HandPutOff;
        var p2 = st.Decide(new List<GatherRow> { far, near, Ctl("wait") }, F(11f, 0f, 0f), P);
        bool off2 = st.HandPutOff;
        var p3 = st.Decide(new List<GatherRow> { far, near, Ctl("continue"), Ctl("wait") }, F(12f, 0f, 1f, running: near.Key), P);
        bool off3 = st.HandPutOff;
        var noHand = new GatherScriptState(52);
        noHand.Decide(new List<GatherRow> { far, exit, Ctl("wait") }, F(10f, 0f, 0f, hand: false), P);
        Program.Check(p1.Rule == "R6c-걸어서새곳" && off1 && p2.Rule == "R6b-기억한대상" && !off2 && !off3 && !noHand.HandPutOff,
            $"GHR-putoff: Q1 'no' (line 3, the trip put off) → put off ({p1.Rule}, {off1}); a trip taken (line 2) or running → not ({p2.Rule} {off2}, {p3.Rule} {off3}); hand rules off → never ({noHand.HandPutOff})");
        // 검수 review-have 고치면 좋음 1: line 1 (the pick lacks the hits) and line 4 (health low) put the trip off too, but no dig
        // choices then — digging spends the short pick / digs into new ground while waiting to heal
        var s1 = new GatherScriptState(53);
        s1.Decide(new List<GatherRow> { Rem(10, 0, 20, 10, 40), exit, Ctl("wait") }, F(10f, 0f, 0f, pick: 10), P);
        var r1 = s1.TakeHandRecords().LastOrDefault(r => r.Q == "Q1");
        var s4 = new GatherScriptState(54);
        s4.Decide(new List<GatherRow> { far, exit, Ctl("wait") }, F(10f, 0f, 0f, hp: 30), P);
        var r4 = s4.TakeHandRecords().LastOrDefault(r => r.Q == "Q1");
        var s3 = new GatherScriptState(55);
        s3.Decide(new List<GatherRow> { far, exit, Ctl("wait") }, F(10f, 0f, 0f), P);
        var r3 = s3.TakeHandRecords().LastOrDefault(r => r.Q == "Q1");
        Program.Check(r1?.Ans == "no" && r1.Line == "1" && !s1.HandPutOff && r4?.Ans == "no" && r4.Line == "4" && !s4.HandPutOff && r3?.Ans == "no" && r3.Line == "3" && s3.HandPutOff,
            $"GHR-putoff by line: Q1 'no' line 1 → {s1.HandPutOff} ({r1?.Text()}), line 4 → {s4.HandPutOff} ({r4?.Text()}), line 3 → {s3.HandPutOff} ({r3?.Text()})");
        string build = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.Explore.cs"));
        string gs = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.GatherScript.cs"));
        Program.Check(build.Contains("&& !lDig.Exists(c => c.progress) && (!lRemember.Exists(c => c.progress) || AIBrain.GatherHandPutOff))")
            && gs.Contains("internal static bool GatherHandPutOff => AITestSwitches.GatherHand && GatherScriptGoal &&"),
            "GHR-putoff wiring: the gather script's dig choices are made with remembered targets only while the hand rules put them off (gatherhand.on; off: the build as before)");
    }

    // ---- GHR-R6b0 (F2): every target held by line 1 and nothing to explore → no R6b at all (R5 with the fact); a line-1
    // target that is the cheapest is passed over for the next one
    static void R6b0()
    {
        var st = new GatherScriptState(31); int b = 0; GatherPick last = null; string up = null;
        var rows = new List<GatherRow> { Rem(10, 0, 20, 10, 40), Rem(-30, 0, 60, 5, 12), Ctl("wait") };
        for (int k = 0; k < 40; k++) { last = st.Decide(rows, F(10f + k * 3f, 0f, 0f, pick: 10), P); if (last.Rule.StartsWith("R6b", StringComparison.Ordinal)) b++; if (last.Replan && up == null) up = last.ReplanReason; }
        Program.Check(b == 0 && last.Rule.StartsWith("R5", StringComparison.Ordinal) && st.Replans >= 1 && up != null && up.Contains("곡괭이 내구 10 < 칠 횟수"),
            $"GHR-R6b0: every remembered target needs more hits than the pick has (line 1), no exploration — R6b 0 times in 40 looks, {last.Rule}, upward asked {st.Replans} time(s) with the fact: '{Cut(up)}'");
        var st2 = new GatherScriptState(32);
        var p = st2.Decide(new List<GatherRow> { Rem(10, 0, 20, 10, 40), Rem(-30, 0, 60, 5, 12), Ctl("wait") }, F(10f, 0f, 0f, pick: 30), P);
        Program.Check(p.Rule == "R6b-기억한대상" && st2.CommitKey == "dig:-30,0", $"GHR-R6b0: the cheapest target needs 40 hits with 30 left on the pick — the next one (12 hits) is taken: {p.Rule} {st2.CommitKey}");
    }

    // ---- GHR-gate (F4): gate 3, new ground 35 — line 3 reads GateSteps (3); the record has path=35
    static void Gate()
    {
        var st = new GatherScriptState(41);
        var p = st.Decide(new List<GatherRow> { Rem(0, 90, 100, 10, 20), Exit(3, 0, 3, 35, 35f, 0f), Ctl("wait") }, F(10f, 0f, 0f), P);
        var r = st.TakeHandRecords().First(x => x.Q == "Q1");
        Program.Check(p.Rule == "R6c-걸어서새곳" && r.Ans == "no" && r.Line == "3" && r.Get("new") == "gate3" && r.Get("path") == "35" && r.Get("gateMan") == "3" && r.Get("rec") == "미탐색",
            $"GHR-gate: line 3 reads the steps to the gate (3 ≤ 30), not the 35 to new ground — {p.Rule}; {r.Text()}");
        var st2 = new GatherScriptState(42);
        var p2 = st2.Decide(new List<GatherRow> { Rem(0, 90, 100, 10, 20), Exit(31, 0, 31, 33, 40f, 0f), Ctl("wait") }, F(10f, 0f, 0f), P);
        Program.Check(p2.Rule == "R6b-기억한대상", $"GHR-gate: a gate 31 steps away is no near new ground — line 5, {p2.Rule}");
    }

    // ---- GHR-none: no new ground on foot (the dug-to ground is not known) → line 5 'yes'
    static void None()
    {
        var st = new GatherScriptState(51);
        var p = st.Decide(new List<GatherRow> { Rem(0, 90, 160, 30, 60), Ctl("wait") }, F(10f, 0f, 0f), P);
        var r = st.TakeHandRecords().First();
        Program.Check(p.Rule == "R6b-기억한대상" && r.Line == "5" && r.Ans == "yes" && r.Get("new") == "-", $"GHR-none: no new ground on foot → line 5 'yes', R6b — {r.Text()}");
    }

    // ---- GHR-off (F3): Hand false → the same picks as the script right before (PreMoveGather.cs, the copy MVD compares) on the
    // looks of the scenes above, and no record
    static T Conv<T>(object n) where T : new()
    {
        var o = new T();
        foreach (var fn in n.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            var fo = typeof(T).GetField(fn.Name, BindingFlags.Public | BindingFlags.Instance);
            if (fo != null && !fo.IsInitOnly && fo.FieldType.IsAssignableFrom(fn.FieldType)) fo.SetValue(o, fn.GetValue(n));
        }
        return o;
    }
    static void Off()
    {
        var a = new GatherScriptState(61); var b = new PreMove.GatherScriptState(61); var Po = new PreMove.GatherScriptParams();
        int looks = 0, diff = 0; string first = "";
        var target = Rem(0, 100, 120, 10, 20); var line1 = Rem(10, 0, 20, 10, 400);
        for (int k = 0; k < 120; k++)
        {
            var rows = new List<GatherRow> { target, line1, k % 7 == 0 ? Exit(k + 3, 0, 3, 35, k + 35f, 0f, "o" + k) : Ctl("continue"), Ctl("wait") };
            var f = F(10f + k, k, 0f, hp: k % 50 < 20 ? 30 : 90, pick: 10, running: k % 7 == 0 ? "" : "dig:0,100", hand: false);
            var pa = a.Decide(rows, f, P); var pb = b.Decide(rows.Select(r => Conv<PreMove.GatherRow>(r)).ToList(), Conv<PreMove.GatherFacts>(f), Po);
            looks++;
            if (pa.Rule != pb.Rule || pa.Index != pb.Index || pa.Why != pb.Why || pa.Replan != pb.Replan) { diff++; if (first == "") first = $"#{k} {pa.Rule}/{pb.Rule}"; }
            if (k % 13 == 5) { a.NoteEnd("dig:0,100", 1, "막힘", 10.5f + k, P); b.NoteEnd("dig:0,100", 1, "막힘", 10.5f + k, Po); }
        }
        Program.Check(diff == 0 && a.TakeHandRecords().Count == 0 && a.TakeHandEnd() == null,
            $"GHR-off: with GatherFacts.Hand false the script picks as before the hand rules ({looks} looks against PreMoveGather.cs: differences {diff}{(first != "" ? ", first " + first : "")}) and writes no record");
    }

    // ---- GHR-held: a trip that runs keeps going when new ground shows up; below 35 % health with more than 40 left it is let go
    // (no failure counted) — 채집결함고침 3: and the body rests then (R5-체력기다림; before: R6c, the new ground beside it)
    static void Held()
    {
        var st = new GatherScriptState(71);
        var target = Rem(0, 80, 90, 10, 20);
        var p0 = st.Decide(new List<GatherRow> { target, Ctl("wait") }, F(10f, 0f, 0f), P);
        var p1 = st.Decide(new List<GatherRow> { target, Exit(3, 0, 3, 10, 10f, 0f), Ctl("continue"), Ctl("wait") }, F(13f, 0f, 2f, running: target.Key), P);
        int fails = st.FailsInRow;
        var p2 = st.Decide(new List<GatherRow> { target, Exit(3, 0, 3, 10, 10f, 0f), Ctl("continue"), Ctl("wait") }, F(15f, 0f, 4f, hp: 30, running: target.Key), P);
        var recs = st.TakeHandRecords();
        Program.Check(p0.Rule == "R6b-기억한대상" && p1.Rule == "R6-하던채집계속" && p2.Rule == "R5-체력기다림" && st.HeadKey == "" && st.FailsInRow == fails
            && recs.Any(r => r.Q == "Q1-hold" && r.Ans == "no" && r.Line == "4") && recs.Any(r => r.Out && r.Get("end") == "left"),
            $"GHR-held: a trip keeps going when new ground shows up ({p1.Rule}); at 30 % health with 100 left it is let go ({p2.Rule}, HeadKey '{st.HeadKey}', failures {st.FailsInRow}) — {string.Join(" | ", recs.Select(r => r.Q + " " + r.Ans + " " + r.Line + (r.Out ? " out " + r.Get("end") : "")))}");
    }

    // ---- GHR-hp: 34 % no, 45 % no (not back yet), 50 % yes
    static void Hp()
    {
        var st = new GatherScriptState(81); var rows = new List<GatherRow> { Rem(0, 90, 100, 10, 20), Ctl("wait") };
        var a = st.Decide(rows, F(10f, 0f, 0f, hp: 34), P); var b = st.Decide(rows, F(11f, 0f, 0f, hp: 45), P); var c = st.Decide(rows, F(12f, 0f, 0f, hp: 50), P);
        var st2 = new GatherScriptState(82); var d = st2.Decide(rows, F(10f, 0f, 0f, hp: 45), P);
        Program.Check(!a.Rule.StartsWith("R6b") && !b.Rule.StartsWith("R6b") && c.Rule == "R6b-기억한대상" && d.Rule == "R6b-기억한대상",
            $"GHR-hp: 34 % → no ({a.Rule}), then 45 % → still no ({b.Rule}), 50 % → yes ({c.Rule}); 45 % without being lower first → yes ({d.Rule})");
    }

    // ---- GHR-ask-once: lines 1 · 4 tell upward once per bundle, HandAskSeconds after it began; the bundle ends with a goal item
    static void AskOnce()
    {
        var st = new GatherScriptState(91); int asked = 0; string why = ""; float at = -1f;
        for (int k = 0; k <= 400; k++)
        {
            var rows = new List<GatherRow> { Rem(0, 90, 100, 10, 60), Exit(k + 3, 0, 3, 10, k + 20f, 0f, "a" + k), Ctl("wait") };
            var f = F(10f + k, k, 0f, pick: 20); f.SeenCells = k;   // something new is seen all the time (no 'nothing for 150 s' request)
            var p = st.Decide(rows, f, P);
            if (p.Replan) { asked++; why = p.ReplanReason; if (at < 0f) at = k; }
        }
        Program.Check(asked == 1 && at >= 60f && at <= 61f && why.Contains("곡괭이 내구 20 < 칠 횟수 60"),
            $"GHR-ask-once: line 1 'no' for 400 s with something to explore — told upward once, {at} s in: '{Cut(why)}'");
        // the bundle ends with a goal item; the next 'no' starts a new one
        var st2 = new GatherScriptState(92); int n2 = 0;
        for (int k = 0; k <= 400; k++)
        {
            var rows = new List<GatherRow> { Rem(0, 90, 100, 10, 60), Exit(k + 3, 0, 3, 10, k + 20f, 0f, "b" + k), Ctl("wait") };
            var f = F(10f + k, k, 0f, pick: 20, goal: k >= 100 ? 1 : 0); f.SeenCells = k;
            var p = st2.Decide(rows, f, P);
            if (p.Replan) n2++;
        }
        Program.Check(n2 == 2, $"GHR-ask-once: a goal item 100 s in ends the bundle — told upward {n2} times in 400 s (one per bundle, 120 s apart at most once)");
    }

    // ---- GHR-log: an answer that stays the same writes nothing again; the record has every fact of 4장 (2)
    static void Log()
    {
        var st = new GatherScriptState(101); var ex = Exit(3, 0, 3, 10, 20f, 0f); var rows = new List<GatherRow> { Rem(0, 90, 100, 10, 20), ex, Ctl("wait") };
        var f = F(10f, 0f, 0f); f.HandMore = "pickname=CopperMiningPick pickmax=400 enemies=Caveling@10.6/aim";
        st.Decide(rows, f, P);
        var r1 = st.TakeHandRecords();
        var run = new List<GatherRow> { rows[0], Ctl("continue"), Ctl("wait") };
        for (int k = 1; k < 10; k++) st.Decide(run, F(10f + k, k * 0.3f, 0f, running: ex.Key), P);
        var r2 = st.TakeHandRecords();
        string[] keys = { "n", "cost", "walk", "walls", "hits", "seen", "pick", "spare", "new", "path", "gateMan", "rec", "dig", "hp", "careful", "hunger", "bag", "defer", "idle", "got", "by", "have", "left", "aimed", "downs", "held", "above", "more" };
        var miss = r1.Count == 1 ? keys.Where(k => r1[0].Get(k) == null).ToList() : keys.ToList();
        Program.Check(r1.Count == 1 && r2.Count == 0 && miss.Count == 0 && r1[0].Text().StartsWith("SCRIPT-HAND q=Q1 key=dig:0,90 ans=no line=3 was=- facts{", StringComparison.Ordinal),
            $"GHR-log: one SCRIPT-HAND line, none for nine looks with the same answer; facts of 4장 (2) all there{(miss.Count > 0 ? " — missing " + string.Join(",", miss) : "")}: {r1.FirstOrDefault()?.Text()}");
        var sts = st.HandStatsText();
        Program.Check(sts.StartsWith("hand q1 yes 0 no 1 by line(3:0/1)", StringComparison.Ordinal), "GHR-log: SCRIPT-STATS tail — " + sts);
    }

    // ---- the cell that pulls the exploration (PullCell, ExploreAsk.Hint): not a target left out for a tool-short wall (이동탐험
    // 커밋 2 검수: no check held that condition), not a target line 1 holds (A5)
    static void Pull()
    {
        string Why(string leaveWhy, bool hand, int pick, int hits)
        {
            var st = new GatherScriptState(111);
            var target = Rem(60, 0, 100, 10, hits);
            if (leaveWhy != null) st.Leave(target.ExKey, 60f, leaveWhy, 9f);
            var rows = new List<GatherRow> { target, Exit(3, 0, 3, 20, 20f, 0f, "e"), Exit(-3, 0, 3, 18, -20f, 0f, "w"), Ctl("wait") };
            return st.Decide(rows, F(10f, 0f, 0f, pick: pick, hand: hand), P).Why;
        }
        string other = Why("시험: 다른 까닭", false, 400, 20), tool = Why("실패: 도구 부족(구리 곡괭이 필요)", false, 400, 20);
        Program.Check(other.Contains("기억한 목표 대상 쪽") && !tool.Contains("기억한 목표 대상 쪽"),
            $"GHR-pull: a remembered target left out for another reason pulls the exploration ('{Cut(other)}'); one left out for a tool-short wall does not ('{Cut(tool)}')");
        string far = Why(null, true, 400, 20), held = Why(null, true, 10, 20);
        Program.Check(far.Contains("기억한 목표 대상 쪽") && !held.Contains("기억한 목표 대상 쪽"),
            $"GHR-pull (A5): with the hand rules a target Q1 says no to by line 3 still pulls ('{Cut(far)}'); one held by line 1 (the pick wears out first) does not ('{Cut(held)}')");
    }

    // ---- H5 (K3 입구, 제작 쪽 K1 · K2 · K3 · K4 · K6 · K7)
    // GHR-above: a step the upper side decided — new ground 5 tiles away and still the trip (line C), no Q2; lines 1 · 4 end the step (K5)
    static void Above()
    {
        var st = new GatherScriptState(171);
        var f = F(10f, 0f, 0f); f.FromAbove = true; f.HandQ2 = false;
        var p = st.Decide(new List<GatherRow> { Rem(0, 90, 100, 10, 20), Exit(5, 0, 5, 10, 20f, 0f), Off(2, 0, "TinOre", 8), Ctl("wait") }, f, P);
        var r = st.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1");
        var st2 = new GatherScriptState(172);
        var f2 = F(10f, 0f, 0f); f2.FromAbove = true; f2.HandQ2 = true;   // Q2 stays off at a K3 step even if the wiring said otherwise
        var p2 = st2.Decide(new List<GatherRow> { Off(2, 0, "TinOre", 8), Exit(5, 0, 5, 10, 20f, 0f), Ctl("wait") }, f2, P);
        var st3 = new GatherScriptState(173);
        var f3 = F(10f, 0f, 0f, hp: 30); f3.FromAbove = true;
        var p3 = st3.Decide(new List<GatherRow> { Rem(0, 90, 100, 10, 20), Exit(5, 0, 5, 10, 20f, 0f), Ctl("wait") }, f3, P);
        string end = st3.TakeHandEnd();
        Program.Check(p.Rule == "R6b-기억한대상" && r != null && r.Line == "C" && r.Get("above") == "1" && p2.Rule != "R6o-목표밖광석" && p3.Rule != "R6b-기억한대상" && end != null && end.Contains("체력 30/100") && st3.TakeHandEnd() == null,
            $"GHR-above: at a K3 step new ground 5 tiles away does not hold the trip back ({p.Rule}, line {r?.Line}); no Q2 ({p2.Rule}); at 30 % health line 4 ends the step once (K5: '{Cut(end)}')");
    }

    static void K3Entry()
    {
        var st = new PlanStep("gather", "CopperOre", 3) { MaxSeconds = 240, By = AIGatherHand.ByCraftK3, FromAbove = true };
        var plain = new PlanStep("gather", "CopperOre", 3);
        Program.Check(st.Text == "gather CopperOre 3 max_s=240 by=craft-K3 위에서정함" && plain.Text == "gather CopperOre 3" && plain.MaxSeconds == -1 && plain.By == null && !plain.FromAbove,
            $"GHR K1: a K3 step's text '{st.Text}'; a step without the extras reads as before ('{plain.Text}')");
        string t = AIGatherHand.MaxSecondsText(240, 1, 3);
        Program.Check(t == "최대 240초가 지나 이 단계를 끝냄(확보 1/3, 모자람 2)", "GHR K4: the end of a max_s step says what is short — " + t);
        // K6: the read job — nearest first, a vein closed only by a found way, at most 3 plans, one plan per step (a fake plan)
        var cands = new List<RememberedWayJob.Cand> {
            new RememberedWayJob.Cand { X = 10, Y = 0, Vein = 0, Seen = "1분 전" }, new RememberedWayJob.Cand { X = 11, Y = 0, Vein = 0 },
            new RememberedWayJob.Cand { X = 20, Y = 0, Vein = 1 }, new RememberedWayJob.Cand { X = 21, Y = 0, Vein = 1, Seen = "5분 전" }, new RememberedWayJob.Cand { X = 30, Y = 0, Vein = 2 } };
        // 검수 보강 (M18): a failed plan does not close its vein — the vein's next ore (21) is tried
        var plans = new Dictionary<int, (bool ok, int walk, int walls, int hits)> { [10] = (true, 40, 10, 20), [11] = (true, 1, 0, 0), [20] = (false, 0, 0, 0), [21] = (true, 25, 3, 6), [30] = (true, 1, 0, 0) };
        var job = new RememberedWayJob(cands, 300); var planned = new List<int>(); int steps = 0, most = 0;
        while (!job.Done && steps < 20)
        {
            steps++; int before = planned.Count;
            if (job.Next(out var c)) { planned.Add(c.X); var pl = plans[c.X]; job.Feed(c, pl.ok, pl.walk, pl.walls, pl.hits, pl.ok ? "" : "길 없음"); }
            most = Math.Max(most, planned.Count - before);
        }
        var w = job.Result;
        Program.Check(string.Join(",", planned) == "10,20,21" && most == 1 && w.Found && w.TileX == 21 && w.Cost == 28f && w.Hits == 6 && w.Tried == 3 && w.SeenAgo == "5분 전" && w.Durability == 300,
            $"GHR K6: the read job plans one ore per step (most {most}), nearest first, the same vein's next ore skipped after a found way, 3 plans at most ({string.Join(",", planned)}) — the cheapest found: ({w.TileX},{w.TileY}) cost {w.Cost} hits {w.Hits}, seen {w.SeenAgo}, pick {w.Durability}");
        var cp = w.Copy(); cp.Cost = 999f; cp.TileX = -1;
        Program.Check(w.Cost == 28f && w.TileX == 21, "GHR K6: a cached result is handed out as a copy (the cache keeps its own)");
        var none = new RememberedWayJob(new List<RememberedWayJob.Cand>(), -1);
        Program.Check(none.Done && !none.Result.Found && none.Result.Why != "", $"GHR K6: no remembered ore — done at once, Found false ('{none.Result.Why}')");
        // K7: the craft side's look beforehand at lines 1 · 4 with the same Q1Rule (fromAbove)
        var a1 = AIGatherHand.Q1Rule(w.Q1(90, 100), P, fromAbove: true);
        w.Durability = 4; var a2 = AIGatherHand.Q1Rule(w.Q1(90, 100), P, fromAbove: true); var a3 = AIGatherHand.Q1Rule(new GatherWayFact { Found = true, Cost = 80, Hits = 10, Durability = 100 }.Q1(20, 100), P, fromAbove: true);
        Program.Check(a1.Yes && a1.Line == "2" && !a2.Yes && a2.Line == "1" && !a3.Yes && a3.Line == "4",
            $"GHR K7: Q1Rule(fromAbove) on a read way — cost 28: {a1}; a pick of 4 against 6 hits: {a2}; 20 % health at cost 80: {a3}");
    }

    // ---- 검수 반영 (handrule-impl-1-review.md)
    // GHR-resume (I1): a trip stopped by eating / a retreat comes back as its resume row — health 30 % or a pick that wears out
    // first: not resumed (Q1-hold no, line 4 / 1), the trip let go; with health and pick fine it is resumed as before
    static void Resume()
    {
        string Run(int hp, int pick, out List<HandRecord> recs, out string head)
        {
            var st = new GatherScriptState(181); var t = Rem(0, 90, 100, 10, 20);
            st.Decide(new List<GatherRow> { t, Ctl("wait") }, F(0f, 0f, 0f), P);
            st.Decide(new List<GatherRow> { t, Ctl("continue"), Ctl("wait") }, F(3f, 0f, 1f, running: t.Key), P);
            var res = new GatherRow { Kind = "expedition_resume", Key = t.Key, ExKey = t.ExKey, Progress = true, Remembered = true, HasPos = true, X = t.X, Y = t.Y, Walk = 98, Walls = 10, Hits = 20, Dist = 89f };
            var p = st.Decide(new List<GatherRow> { res, Ctl("wait") }, F(20f, 0f, 2f, hp: hp, pick: pick), P);
            recs = st.TakeHandRecords(); head = st.HeadKey;
            return p.Rule;
        }
        string a = Run(30, 400, out var ra, out string ha), b = Run(90, 10, out var rb, out string hb), c = Run(90, 400, out _, out string hc);
        Program.Check(a != "R6-하던채집재개" && ra.Any(r => r.Q == "Q1-hold" && r.Ans == "no" && r.Line == "4") && ha == ""
            && b != "R6-하던채집재개" && rb.Any(r => r.Q == "Q1-hold" && r.Ans == "no" && r.Line == "1") && hb == ""
            && c == "R6-하던채집재개" && hc != "",
            $"GHR-resume (I1): a stopped trip's resume row at 30 % health → {a} (Q1-hold no line 4, trip let go), with a pick that wears out first → {b} (line 1), with both fine → {c}");
    }

    // GHR-held, no exit (I2): a trip let go inside its own tunnel (no exploration, no known exit) is not kept digging by
    // R5-하던일유지 — the look and the next one wait
    static void HeldNoExit()
    {
        foreach (var (hp, pick) in new[] { (30, 400), (90, 10) })
        {
            var st = new GatherScriptState(191); var t = Rem(0, 90, 100, 10, 20);
            st.Decide(new List<GatherRow> { t, Ctl("wait") }, F(0f, 0f, 0f), P);
            var p1 = st.Decide(new List<GatherRow> { t, Ctl("continue"), Ctl("wait") }, F(3f, 0f, 1f, running: t.Key), P);
            var p2 = st.Decide(new List<GatherRow> { t, Ctl("continue"), Ctl("wait") }, F(5f, 0f, 2f, hp: hp, pick: pick, running: t.Key), P);
            var p3 = st.Decide(new List<GatherRow> { t, Ctl("continue"), Ctl("wait") }, F(6f, 0f, 2f, hp: hp, pick: pick, running: t.Key), P);
            var p4 = st.Decide(new List<GatherRow> { t, Ctl("continue"), Ctl("wait") }, F(7f, 0f, 2f, hp: hp, pick: pick, running: "mine:9,9"), P);   // something else runs: kept as before
            Program.Check(p1.Rule == "R6-하던채집계속" && p2.Rule != "R5-하던일유지" && p3.Rule != "R5-하던일유지" && p2.Rule.StartsWith("R5", StringComparison.Ordinal) && st.HeadKey == "" && p4.Rule == "R5-하던일유지",
                $"GHR-held, no exit (I2, {(hp < 50 ? "health 30 %" : "pick 10 < 20 hits")}): the trip let go in its tunnel — {p2.Rule}, then {p3.Rule} (not R5-하던일유지); another action that runs is still kept ({p4.Rule})");
        }
    }

    // 검수 보강 (M7b): a trip set out on and stopped on the way (not running) — a cheaper target that line 1 holds is not taken
    static void HeadLine1()
    {
        var st = new GatherScriptState(201); var t = Rem(0, 90, 90, 10, 10); var l = Rem(5, 0, 15, 5, 400);
        var p0 = st.Decide(new List<GatherRow> { t, l, Ctl("wait") }, F(0f, 0f, 0f, pick: 300), P);
        var p1 = st.Decide(new List<GatherRow> { t, l, Ctl("wait") }, F(10f, 0f, 5f, pick: 300), P);
        Program.Check(p0.Rule == "R6b-기억한대상" && p1.Rule == "R6b-기억한대상" && st.CommitKey == t.ExKey && st.HeadKey == t.ExKey,
            $"GHR-held (M7b): the trip {t.ExKey} goes on ({p1.Rule} {st.CommitKey}); the cheaper {l.ExKey} that the pick cannot finish (400 hits, 300 left) is not taken");
    }

    // 검수 보강 (M14): an off-ore mine let go while it is mined when a line of Q2 says no (health 30 %) — no failure counted
    static void OffLetGo()
    {
        var st = new GatherScriptState(211); var m = Off(3, 0, "TinOre", 1);
        var p0 = st.Decide(new List<GatherRow> { m, Ctl("wait") }, F(0f, 0f, 0f), P);
        var p1 = st.Decide(new List<GatherRow> { m, Ctl("continue"), Ctl("wait") }, F(3f, 1f, 0f, running: m.Key), P);
        var p2 = st.Decide(new List<GatherRow> { m, Ctl("continue"), Ctl("wait") }, F(5f, 1f, 0f, hp: 30, running: m.Key), P);
        var recs = st.TakeHandRecords();
        Program.Check(p0.Rule == "R6o-목표밖광석" && p1.Rule == "R6o-챙기기계속" && p2.Rule != "R6o-챙기기계속" && st.CommitCat != GatherScriptState.CatOffOre && st.FailsInRow == 0 && !st.Excluded(m.ExKey, 6f)
            && recs.Any(r => r.Q == "Q2" && r.Ans == "no" && r.Line == "hp"),
            $"GHR-offore (M14): an off-ore mine is let go at 30 % health while mined ({p1.Rule} → {p2.Rule}; Q2 no line hp; not left out, no failure)");
    }

    // ---- the wiring (H2 · H4): outside its own file (AIBrain.GatherHand.cs) every line of the brain that touches the hand
    // rules is behind AITestSwitches.GatherHand — without gatherhand.on no fact is filled, no row loaded, no line written
    static void Wiring()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"); var bad = new List<string>(); int n = 0;
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
        {
            string name = Path.GetFileName(file); if (name == "AIBrain.GatherHand.cs" || name == "AIDecisions.cs") continue;
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim(); if (t.StartsWith("//", StringComparison.Ordinal)) continue;
                if (!(t.Contains("GatherHandFill(") || t.Contains("GatherHandLog(") || t.Contains("HandStatsText(") || t.Contains("GatherHandOff") || t.Contains("GatherHandEnd("))) continue;
                n++; bool guarded = false; for (int j = i; j >= 0 && j >= i - 3; j--) if (lines[j].Trim().StartsWith("if (AITestSwitches.GatherHand", StringComparison.Ordinal)) guarded = true;   // on the line, or the block under it
                if (!guarded) bad.Add(name + ":" + (i + 1));
            }
        }
        Program.Check(n >= 3 && bad.Count == 0, $"GHR wiring: the {n} lines outside AIBrain.GatherHand.cs that call the hand rules' wiring are all behind AITestSwitches.GatherHand (gatherhand.on){(bad.Count > 0 ? " — not: " + string.Join(", ", bad) : "")}");
    }

    // ---- 손규칙기본켬 (2026-11-15, 사용자 결정): the hand rules are on by default (AITestSwitches.GatherHandDefaultOn), gatherhand.off
    // turns them off (off wins), gatherhand.on turns them on (an old file = the default's state). Off: AITestSwitches.GatherHand
    // false, which is what no file gave before — every reader of it is a form where false is the script as before (below), so
    // 'gatherhand.off = the script before the hand rules' is the old 'no gatherhand.on' (MVD · SSD: GatherFacts.Hand false).
    static void DefaultOn()
    {
        Program.Check(AIGatherHand.SwitchOn(true, false, false) && AIGatherHand.SwitchOn(true, true, false) && !AIGatherHand.SwitchOn(true, false, true) && !AIGatherHand.SwitchOn(true, true, true)
            && !AIGatherHand.SwitchOn(false, false, false) && AIGatherHand.SwitchOn(false, true, false) && !AIGatherHand.SwitchOn(false, true, true),
            "GHR-default switch: no file → the default (on), gatherhand.on → on (an old file is fine), gatherhand.off → off, both → off (off wins)");
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), d = File.ReadAllText(Path.Combine(dir, "AIDecisions.cs"));
        int setters = d.Split('\n').Count(l => l.Contains("GatherHand = ") && !l.Trim().StartsWith("//"));
        Program.Check(d.Contains("public const bool GatherHandDefaultOn = true;") && d.Contains("bool ghOn = GatherHandDefaultOn, ghOnFile = false, ghOffFile = false;")
            && d.Contains("ghOnFile = File.Exists(Path.Combine(Dir, \"gatherhand.on\")); ghOffFile = File.Exists(Path.Combine(Dir, \"gatherhand.off\"));")
            && d.Contains("ghOn = AIGatherHand.SwitchOn(GatherHandDefaultOn, ghOnFile, ghOffFile);") && d.Contains("if (ghOn != GatherHand || !_ghLogged) { GatherHand = ghOn; _ghLogged = true;") && setters == 1,
            $"GHR-default wiring: AITestSwitches reads gatherhand.on / gatherhand.off through AIGatherHand.SwitchOn with GatherHandDefaultOn = true, and sets GatherHand in that one line ({setters})");
        // every reader of AITestSwitches.GatherHand: a guard (false: the line is skipped), the K3 read's '!GatherHand → held' (false:
        // the held pick alone, as before 채집결함고침 1), or the first term of GatherHandPutOff (false: false)
        var bad = new List<string>(); int n = 0;
        foreach (var file in Directory.GetFiles(dir, "*.cs"))
        {
            string name = Path.GetFileName(file); if (name == "AIDecisions.cs") continue;
            var lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim(); if (t.StartsWith("//") || !t.Contains("AITestSwitches.GatherHand")) continue;
                n++;
                bool ok = t.StartsWith("if (AITestSwitches.GatherHand) ") || t.StartsWith("if (AITestSwitches.GatherHand && ") || t.StartsWith("if (AITestSwitches.GatherHand || Goal.fromAbove) ")
                    || t.StartsWith("if (!AITestSwitches.GatherHand) dur = held;") || t.StartsWith("internal static bool GatherHandPutOff => AITestSwitches.GatherHand && ");
                if (!ok) bad.Add(name + ":" + (i + 1));
            }
        }
        Program.Check(n >= 7 && bad.Count == 0, $"GHR-default off: the {n} readers of AITestSwitches.GatherHand are each a form where false (gatherhand.off) is the script as before{(bad.Count > 0 ? " — not: " + string.Join(", ", bad) : "")}");
        string hand = File.ReadAllText(Path.Combine(dir, "AIBrain.GatherHand.cs")), gs = File.ReadAllText(Path.Combine(dir, "AIBrain.GatherScript.cs"));
        int mark = hand.IndexOf("internal static void GatherHandOffMark(", StringComparison.Ordinal);
        bool markFirst = mark > 0 && hand.IndexOf("if (!GatherScriptInCharge) return;", mark, StringComparison.Ordinal) is int mf && mf > 0 && mf - mark < 200;
        int offOres = hand.IndexOf("internal static HashSet<string> GatherHandOffOres(", StringComparison.Ordinal);
        bool oresFirst = offOres > 0 && hand.IndexOf("if (!GatherScriptInCharge) return keep;", offOres, StringComparison.Ordinal) is int of && of > 0 && of - offOres < 900;
        bool putOff = gs.Contains("internal static bool GatherHandPutOff => AITestSwitches.GatherHand && GatherScriptGoal && ");
        Program.Check(markFirst && oresFirst && putOff, "GHR-default: hand rules mark and keep off-goal ores only while gathering, and put off remembered targets only for a gather goal");
    }

    static string Cut(string s) => s == null ? "" : s.Length <= 200 ? s : s.Substring(0, 200) + "…";
}
