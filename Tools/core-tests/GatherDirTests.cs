// GSD: the gather script's exploration heading (갈래 유지 2026-11-12, Core/AIGatherHead.cs) — a picked way is kept until it
// is reached, blocked, no longer offered, too old, or something else takes over; without a head the walk-new exits are
// scored by code (the way, the times gone through, the last direction, a remembered goal target, the exit just left).
// Ground: user play 3 (evidence-user-play3/Player.log, @Grok t=537~541: exits 15,-3 and 14,-5 of two spaces side by
// side picked in turn every 0.5-1 s) and 실기 6판 B2r (travel_turn picked in turn 6 times in 5 s).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class GatherDirTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;
    static readonly GatherScriptParams Old = new GatherScriptParams { HeadKeep = false };
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f));

    // a walking exit with its verdict: gate (gx, gy), the body's steps to it, the way to new ground through it, and the new
    // ground found (fx, fy); toHead: the gate's measured steps to the head (-1: not measured)
    static GatherRow Exit(int gx, int gy, int gateSteps, int path, int fx, int fy, int toHead = -1, int visits = 0, string kind = "travel_turn", bool cell = true)
    {
        string key = kind == "travel_turn" ? $"travel:turn:80:1#{gx}#{gy}:{gx},{gy}" : $"travel:area:1:{gx},{gy}";
        var r = new GatherRow { Kind = kind, Key = key, Dist = gateSteps, ExKey = GatherScriptState.ExKeyOf(kind, key, "Wood", gx, gy), X = gx, Y = gy,
            ExitMark = AIExploreJudge.ExitNew, Path = path, GateSteps = gateSteps, ToHead = toHead, Visits = visits };
        if (cell) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static GatherRow Cont(string key) => new GatherRow { Kind = "continue", Key = key };
    static GatherRow Mine(int x, int y, float dist) => new GatherRow { Kind = "mine", Key = $"mine:{x},{y}", Progress = true, Dist = dist, X = x, Y = y, HasPos = true, ExKey = $"mine:{x},{y}" };
    static GatherRow Remembered(int x, int y, float dist) => new GatherRow { Kind = "dig", Key = $"dig:{x},{y}", Progress = true, Remembered = true, Dist = dist, X = x, Y = y, HasPos = true, ExKey = $"dig:{x},{y}" };
    static GatherRow Retreat() => new GatherRow { Kind = "retreat", Key = "retreat:0,0", ExKey = "retreat:0,0" };
    static GatherRow Known(int gx, int gy) { var r = Exit(gx, gy, 3, 9, 0, 0, cell: false, kind: "explore"); r.ExitMark = AIExploreJudge.ExitKnown; return r; }
    static GatherFacts F(float now, float x, float y, int hp = 100, float enemy = -1f, int seen = 100, string running = "")
        => new GatherFacts { Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80, EnemyDist = enemy, GoalCount = 0, SeenCells = seen, RunningKey = running };
    static string Gate(List<GatherRow> rows, GatherPick p) => p.Index < 0 ? "none" : $"{rows[p.Index].X},{rows[p.Index].Y}";

    public static void Run()
    {
        GrokTwoSpaces(); B2rInPlace(); SmallBetterElsewhere(); Releases(); Scores(); Parse(); StepsBetween(); Wiring(); Before();
        Review1(); WireDoor(); B3AsLogged(); ExitForbidsSpace(); WireSource();
    }

    // ---- user play 3, Grok t=537~541: in space 128 the exit 15,-3 (into 129) has the shortest way to new ground; in 129 the
    // exit 14,-5 (back into 128) has, by a step, a shorter way than the exit 12,-4 that goes on west — the verdict does not
    // forbid the space asked from, so either gate "leads" to the same new ground. The seconds and positions of the log.
    static List<GatherRow> In128(int toHeadA = -1) => new List<GatherRow> { Exit(15, -3, 6, 69, -55, -4, toHeadA), Exit(22, -3, 2, 80, 90, -3) };
    static List<GatherRow> In129(int toHeadB = -1, int toHeadC = -1) => new List<GatherRow> { Exit(14, -5, 2, 70, -55, -5, toHeadB), Exit(12, -4, 3, 71, -55, -4, toHeadC) };
    static void GrokTwoSpaces()
    {
        // as it was (HeadKeep false): 15,-3 / 14,-5 / 15,-3 / 14,-5 … — the log's five turns
        var st = new GatherScriptState(7); var seq = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            bool in128 = i % 2 == 0; var rows = in128 ? In128() : In129();
            var p = st.Decide(rows, F(537.1f + i * 0.6f, in128 ? 20f : 15f, in128 ? -4f : -3f, seen: 100), Old);
            seq.Add(Gate(rows, p));
        }
        int flips = 0; for (int i = 2; i < seq.Count; i++) if (seq[i] == seq[i - 2] && seq[i] != seq[i - 1]) flips++;
        Program.Check(seq.Take(4).SequenceEqual(new[] { "15,-3", "14,-5", "15,-3", "14,-5" }), "GSD Grok (before): the two exits of the two spaces are picked in turn, as in the log: " + string.Join(" ", seq));

        // with the head: 15,-3 sets the head (-55,-4); in 129 the exit on the way to it is 12,-4 (3 + 66) not 14,-5 (2 + 71)
        st = new GatherScriptState(7);
        var r1 = In128(); var p1 = st.Decide(r1, F(537.1f, 20f, -4f), P);
        var r2 = In129(toHeadB: 71, toHeadC: 66); var p2 = st.Decide(r2, F(537.7f, 15f, -3f), P);
        Program.Check(Gate(r1, p1) == "15,-3" && st.HeadOn && st.HeadX == -55 && st.HeadY == -4 && p1.Why.Contains("갈래 끝(-55,-4)으로 정하고"),
            $"GSD Grok: the first exit sets the head at its new ground (-55,-4): {Gate(r1, p1)} head {st.HeadOn} {st.HeadX},{st.HeadY} / {p1.Why}");
        Program.Check(Gate(r2, p2) == "12,-4" && p2.Rule == "R6c-갈래유지" && st.HeadOn,
            $"GSD Grok: in 129 the exit that goes on to the head (12,-4: 3 + 66) is taken, not the one back into 128 (14,-5: 2 + 71, the shorter way to any new ground): {Gate(r2, p2)} {p2.Rule}");
        // … also without the measured steps (the straight line from the gate): 14,-5 2 + 69.0 > 12,-4 3 + 67.0
        st = new GatherScriptState(7); st.Decide(In128(), F(537.1f, 20f, -4f), P);
        var r3 = In129(); var p3 = st.Decide(r3, F(537.7f, 15f, -3f), P);
        Program.Check(Gate(r3, p3) == "12,-4", "GSD Grok: without the measured steps the straight line from each gate to the head keeps the way too: " + Gate(r3, p3));
        // six looks: never back through a gate just come through
        st = new GatherScriptState(7); seq.Clear();
        for (int i = 0; i < 6; i++)
        {
            bool in128 = i % 2 == 0; var rows = in128 ? In128(toHeadA: 63) : In129(71, 66);
            var p = st.Decide(rows, F(537.1f + i * 0.6f, in128 ? 20f : 15f, in128 ? -4f : -3f), P);
            seq.Add(Gate(rows, p));
        }
        Program.Check(!seq.Contains("14,-5") && st.StallSteps == 0, "GSD Grok: over six asks the exit back into 128 is never picked and no wander step is needed: " + string.Join(" ", seq));
    }

    // ---- 실기 6판 B2r: two exits in one place whose ways to new ground flip by a tile as the body moves (6 picks in 5 s)
    static void B2rInPlace()
    {
        List<GatherRow> Rows(int i) => new List<GatherRow> { Exit(-1, 0, 1, i % 2 == 0 ? 30 : 31, -30, 0), Exit(1, 0, 1, i % 2 == 0 ? 31 : 30, -29, 1) };
        var before = new GatherScriptState(3); var seqB = new List<string>();
        for (int i = 0; i < 6; i++) { var rows = Rows(i); var p = before.Decide(rows, F(100f + i * 0.8f, -2.5f * i, 0f), Old); seqB.Add(Gate(rows, p)); }
        var st = new GatherScriptState(3); var seq = new List<string>();
        for (int i = 0; i < 6; i++) { var rows = Rows(i); var p = st.Decide(rows, F(100f + i * 0.8f, -2.5f * i, 0f), P); seq.Add(Gate(rows, p)); }
        int sw(List<string> s) { int n = 0; for (int i = 1; i < s.Count; i++) if (s[i] != s[i - 1]) n++; return n; }
        Program.Check(sw(seqB) >= 4 && sw(seq) == 0 && st.HeadOn,
            $"GSD B2r: the way that flips by a tile no longer turns the pick (switches before {sw(seqB)} — {string.Join(" ", seqB)}; now {sw(seq)} — {string.Join(" ", seq)})");
    }

    // ---- another exit whose way to some other new ground is much shorter now does not turn a held head
    static void SmallBetterElsewhere()
    {
        var st = new GatherScriptState(5);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 60, -60, 0), Exit(2, 0, 2, 70, 70, 0) }, F(10f, 0f, 0f), P);
        var rows = new List<GatherRow> { Exit(-12, 0, 2, 50, -60, 1), Exit(-8, 3, 1, 10, -5, 12) };
        var p = st.Decide(rows, F(12f, -10f, 0f), P);
        Program.Check(Gate(rows, p) == "-12,0" && p.Rule == "R6c-갈래유지", "GSD: an exit with a far shorter way to other new ground (10 against 50) does not turn the held head: " + Gate(rows, p) + " " + p.Rule);
    }

    static void Releases()
    {
        // arrived: the body within HeadArriveTiles of the head — a new head, the one going on in the same direction first
        var st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        var rows = new List<GatherRow> { Exit(-31, 0, 1, 35, -60, 0), Exit(-27, 0, 2, 32, 0, 5) };
        var p = st.Decide(rows, F(20f, -29f, 0f), P);
        Program.Check(Gate(rows, p) == "-31,0" && st.HeadDropWhy.Contains("닿음") && st.HeadX == -60 && p.Why.Contains("가던 방향"),
            $"GSD release (reached): the head is let go at its new ground and the next one goes on west (35 − 10 for the direction < 32): {Gate(rows, p)} / {st.HeadDropWhy} / {p.Why}");

        // not offered: no exit leads within HeadMatchTiles of the head any more
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        rows = new List<GatherRow> { Exit(0, 5, 2, 20, 0, 30), Exit(5, 0, 2, 25, 30, 0) };
        p = st.Decide(rows, F(12f, -5f, 0f), P);
        Program.Check(st.HeadDropWhy.Contains("출구가 더 없음") && p.Rule == "R6c-걸어서새곳" && st.HeadX == 0 && st.HeadY == 30, "GSD release (not offered): the head is let go and a new one is scored: " + st.HeadDropWhy + " / " + p.Rule);

        // blocked: the exploration run failed — its new ground is given up for HeadDropSeconds
        st = new GatherScriptState(11);
        var e1 = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0, kind: "explore"), Exit(2, 0, 2, 40, 30, 0, kind: "explore") };
        p = st.Decide(e1, F(10f, 0f, 0f), P);
        st.NoteEnd(e1[p.Index].Key, 1, "길이 막힘", 12f, P);
        bool gave = st.GaveUpNear(-30f, 0f, 13f, P) && !st.HeadOn;
        var e2 = new List<GatherRow> { Exit(0, -3, 2, 25, -29, 1, kind: "explore"), Exit(2, 0, 2, 40, 30, 0, kind: "explore") };   // another gate to the given-up new ground, shorter
        p = st.Decide(e2, F(13f, 0f, 0f), P);
        Program.Check(gave && Gate(e2, p) == "2,0" && st.HeadDropWhy.Contains("실패"), $"GSD release (blocked): the failed head is given up and its new ground is not set out for again at once: {Gate(e2, p)} / {st.HeadDropWhy}");
        Program.Check(!st.GaveUpNear(-30f, 0f, 12f + P.HeadDropSeconds + 1f, P), "GSD release (blocked): … for HeadDropSeconds only");

        // a goal target shows: R6a takes it and the head is let go
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        rows = new List<GatherRow> { Exit(-12, 0, 2, 20, -30, 0), Mine(-6, 3, 4f) };
        p = st.Decide(rows, F(12f, -8f, 0f), P);
        Program.Check(p.Rule == "R6a-보이는대상" && !st.HeadOn && st.HeadDropWhy.Contains("목표 대상"), "GSD release (target): a visible goal target is taken and the head let go: " + p.Rule + " / " + st.HeadDropWhy);

        // danger: the retreat (R1) lets the head go
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        rows = new List<GatherRow> { Exit(-12, 0, 2, 20, -30, 0), Retreat() };
        p = st.Decide(rows, F(12f, -8f, 0f, hp: 25, enemy: 4f), P);
        Program.Check(p.Rule == "R1-위급물러남" && !st.HeadOn && st.HeadDropWhy.Contains("위급"), "GSD release (danger): the retreat lets the head go: " + p.Rule + " / " + st.HeadDropWhy);

        // too long: a head that stays put and is not reached in HeadMaxSeconds is given up
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(2, 0, 2, 45, 30, 0) }, F(10f, 0f, 0f), P);
        rows = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(2, 0, 2, 45, 30, 0) };
        p = st.Decide(rows, F(10f + P.HeadMaxSeconds + 1f, -4f, 0f, seen: 100), P);
        Program.Check(st.HeadDropWhy.Contains("못 닿음") && Gate(rows, p) == "2,0" && st.GaveUpNear(-30f, 0f, 75f, P), "GSD release (too long): the head not reached in time is given up and the other way taken: " + st.HeadDropWhy + " / " + Gate(rows, p));
        // … but a head that moves on with its new ground is not too long
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        for (int i = 1; i <= 4; i++) p = st.Decide(new List<GatherRow> { Exit(-2 - 6 * i, 0, 2, 30, -30 - 6 * i, 0) }, F(10f + 25f * i, -6f * i, 0f, seen: 100 + i), P);
        Program.Check(st.HeadOn && p.Rule == "R6c-갈래유지" && st.HeadX == -54, $"GSD: a head that moves on with the new ground it follows is kept over {P.HeadMaxSeconds} s ({st.HeadX}, {p.Rule})");

        // the script away (a fight): the head is let go
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        st.Away();
        st.Decide(new List<GatherRow> { Known(3, 3) }, F(12f, 0f, 0f), P);
        Program.Check(!st.HeadOn && st.HeadDropWhy.Contains("자리를 비움"), "GSD release (away): after the script was away the head is gone: " + st.HeadDropWhy);

        // a known exit takes over (no walk-new exit offered): the head is let go
        st = new GatherScriptState(11);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        rows = new List<GatherRow> { Known(3, 3) };
        p = st.Decide(rows, F(12f, -1f, 0f), P);
        Program.Check(p.Rule == "R6f-가본출구" && !st.HeadOn, "GSD release (known exit): with only a known exit left it is walked and the head let go: " + p.Rule);
    }

    static void Scores()
    {
        // times gone through: VisitTiles each
        var st = new GatherScriptState(13);
        var rows = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0, visits: 2), Exit(2, 0, 2, 35, 30, 0) };
        var p = st.Decide(rows, F(10f, 0f, 0f), P);
        Program.Check(Gate(rows, p) == "2,0", "GSD score: an exit gone through twice (30 + 16) loses to a fresh one (35): " + Gate(rows, p) + " / " + p.Why);
        // a remembered goal target's direction (it is not walked to: left out after a failure)
        st = new GatherScriptState(13);
        rows = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(2, 0, 2, 40, 30, 0), Remembered(60, 1, 60f) };
        st.Leave("dig:60,1", 60f, "실패", 9f);
        p = st.Decide(rows, F(10f, 0f, 0f), P);
        Program.Check(Gate(rows, p) == "2,0" && p.Why.Contains("기억한 목표 대상 쪽"), "GSD score: the way toward a remembered goal target (40 − 15) wins over a shorter one away from it (30): " + Gate(rows, p) + " / " + p.Why);
        // the exit picked two picks ago (A → B → A): BackTiles
        st = new GatherScriptState(13);
        var a = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0, cell: false), Exit(2, 0, 2, 31, 30, 0, cell: false) };
        st.Decide(a, F(10f, 0f, 0f), P);
        st.Decide(new List<GatherRow> { Exit(2, 0, 2, 30, 30, 0, cell: false) }, F(11f, 3f, 0f), P);
        rows = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(0, 4, 2, 31, 0, 30) };
        p = st.Decide(rows, F(12f, 1f, 0f), P);
        Program.Check(Gate(rows, p) == "0,4", "GSD score: the exit picked two picks ago (30 + 20) loses to another (31): " + Gate(rows, p) + " / " + p.Why);
    }

    static void Parse()
    {
        Program.Check(GatherScriptState.VisitsOf("출구 남동 통로 (14,-5) 2칸. 1번 감, 마지막: 공간 128로 이어짐(4칸).") == 1
            && GatherScriptState.VisitsOf("출구 서 통로 (15,-3) 2칸(방향은 공간 기준). 12번 감, 마지막: 공간 129로 이어짐(7칸).") == 12
            && GatherScriptState.VisitsOf("출구 서 통로 (15,-3) 6칸. 다른 공간으로 이어짐(미탐색).") == 0 && GatherScriptState.VisitsOf(null) == 0,
            "GSD: the times an exit was gone through are read from its own record ('N번 감'; 0 when the record has none)");
    }

    static void StepsBetween()
    {
        // two rooms joined at the top and at the bottom; '?' never observed
        string[] map = {
            "?????????",
            "?...#...?",
            "?.@.....?",
            "?...#...?",
            "?.......?",
            "?????????" };
        int H = map.Length;
        int St(AITravelRules.Cell c) { int r = H - 1 - c.Y; if (r < 0 || r >= H || c.X < 0 || c.X >= map[r].Length) return -1; char ch = map[r][c.X]; return ch == '?' ? -1 : ch == '#' ? 0 : 1; }
        var look = AIExploreJudge.LookFrom(new AITravelRules.Cell(2, 3), St, 16);
        int d1 = look.StepsBetween(new AITravelRules.Cell(2, 3), new AITravelRules.Cell(6, 3));
        int d2 = look.StepsBetween(new AITravelRules.Cell(3, 4), new AITravelRules.Cell(7, 4));
        int d3 = look.StepsBetween(new AITravelRules.Cell(2, 3), new AITravelRules.Cell(4, 4));
        Program.Check(d1 == 4 && d2 == 6 && d3 == -1, $"GSD: the steps on foot between two cells of the observed map (through the gap 4, round the wall 6, into a wall -1): {d1} {d2} {d3}");
        var here = new AITravelRules.Cell(2, 3);
        var gate = new AITravelRules.Cell(3, 3);
        var v = new AIExploreJudge.ExitVerdict { Judged = true, New = true, Cell = new AITravelRules.Cell(6, 3), Steps = 3 };
        var row = new GatherRow { Visits = 12 };
        int headWalk = -2;
        row.ReadExit(look, v, gate, here, null, new GatherScriptState(5), ref headWalk);
        Program.Check(row.X == 3 && row.Y == 3 && row.GateSteps == 1 && row.Path == 4 && row.FX == 6 && row.FY == 3 && row.HasFrontier
            && row.Visits == 12 && !row.Entrance && row.ToHead == -1 && headWalk == -2,
            "GSD: a fresh gather exit carries its gate and frontier distances; the exit's own visits and entrance survive measurement");
    }

    static void Wiring()
    {
        string s = Src(Path.Combine("Core", "AIGatherScript.cs"));
        // 이동탐험 커밋 2: the walk-new pick moved with the exploration rules (ExploreStep, Core/AIMoveScript.cs); the gather rules call it
        Program.Check(s.Contains("var explored = ExploreStep(rows, f, P, ask, pick, out List<int> known);")
            && Src(Path.Combine("Core", "AIMoveScript.cs")).Contains("walkNew = WalkNewPick(rows, walkCands, f, P, ask.Hint, ask.Dest, out string walkRule, out string walkWhy);")
            && s.Contains("if (status == 1 && cat == CatExplore) DropHead(") && s.Contains("if (interrupt.Rule.StartsWith(\"R1\", StringComparison.Ordinal)) DropHead(")
            && s.Contains("if (cat == CatTarget || cat == CatExplore && tier != \"walk-new\") DropHead("),
            "GSD wiring: the walk-new pick goes through the head; a failed run, the danger retreat, a target, a dig or a known exit let it go");
    }

    // rows without a verdict cell (the scenes of before, the limited edition): the shortest way to new ground, no head
    static void Before()
    {
        var st = new GatherScriptState(17);
        var rows = new List<GatherRow> { Exit(-2, 0, 2, 9, 0, 0, cell: false), Exit(2, 0, 2, 4, 0, 0, cell: false) };
        var p = st.Decide(rows, F(10f, 0f, 0f), P);
        Program.Check(Gate(rows, p) == "2,0" && !st.HeadOn && p.Rule == "R6c-걸어서새곳" && p.Why == "캘 대상이 없어 걸어서 갈 새 곳으로",
            "GSD: rows without the verdict's cell are picked as before (the shortest way, the same words) and set no head: " + p.Why);
    }

    // ---- 검수 1 (gatherdir-review-1.md; the reviewer's probe scratchpad/gsdprobe/Probe.cs a·b·c·d)
    static void Review1()
    {
        // the wiring as it is (look.Exit forbids only the cell the body stands on): every exit of a space gets the same far
        // new ground (-55,-4), the ways differ by a tile or two — as at Grok t=537~541 ("new ground on foot 69/70/75 steps")
        List<GatherRow> S128(int ta = -1, int td = -1) => new List<GatherRow> { Exit(15, -3, 6, 69, -55, -4, ta), Exit(22, -3, 2, 80, -55, -4, td) };
        List<GatherRow> S129(int tb = -1, int tc = -1) => new List<GatherRow> { Exit(14, -5, 2, 70, -55, -4, tb), Exit(12, -4, 3, 71, -55, -4, tc) };
        var old = new GatherScriptState(7); var seqO = new List<string>();
        for (int i = 0; i < 4; i++) { bool a = i % 2 == 0; var rows = a ? S128() : S129(); seqO.Add(Gate(rows, old.Decide(rows, F(537.1f + i * 0.6f, a ? 20f : 15f, a ? -4f : -3f), Old))); }
        var st = new GatherScriptState(7); var seq = new List<string>();
        for (int i = 0; i < 4; i++) { bool a = i % 2 == 0; var rows = a ? S128(63, 78) : S129(71, 66); seq.Add(Gate(rows, st.Decide(rows, F(537.1f + i * 0.6f, a ? 20f : 15f, a ? -4f : -3f), P))); }
        var st2 = new GatherScriptState(7); var seq2 = new List<string>();
        for (int i = 0; i < 4; i++) { bool a = i % 2 == 0; var rows = a ? S128() : S129(); seq2.Add(Gate(rows, st2.Decide(rows, F(537.1f + i * 0.6f, a ? 20f : 15f, a ? -4f : -3f), P))); }
        Program.Check(seqO.SequenceEqual(new[] { "15,-3", "14,-5", "15,-3", "14,-5" }) && !seq.Contains("14,-5") && !seq2.Contains("14,-5"),
            $"GSD review 1-5 (every exit of a space with the same new ground, as the wiring gives it): before {string.Join(" ", seqO)}; with the head, measured {string.Join(" ", seq)}, straight line {string.Join(" ", seq2)} — never back into 128");

        // 1-2 (탐침 a): every exit leads to the ground just given up — the exit is walked but no head is set there again
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 70, -60, 0), Exit(2, 0, 2, 72, -60, 0) }, F(10f, 0f, 0f), P);
        var rs = new List<GatherRow> { Exit(-2, 0, 2, 70, -60, 0), Exit(2, 0, 2, 72, -60, 0) };
        var p = st.Decide(rs, F(75f, -1f, 0f, seen: 101), P);
        Program.Check(st.HeadDropWhy.Contains("못 닿음") && !st.HeadOn && p.Index >= 0 && p.Why.Contains("갈래로 정하지 않음") && !p.Why.Contains("가던 방향"),
            $"GSD review 1-2 (probe a): after a head is given up, an exit that only leads back to it is walked without setting it as the head again and without the direction bonus: head {st.HeadOn} / {p.Why}");
        // 1-2: a given-up head leaves no direction bonus (west 35 would beat east 30 with − 10)
        st = new GatherScriptState(1);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 70, -60, 0) }, F(10f, 0f, 0f), P);
        rs = new List<GatherRow> { Exit(-2, 0, 2, 35, -40, 12), Exit(2, 0, 2, 30, 40, 0) };
        p = st.Decide(rs, F(75f, -1f, 0f, seen: 101), P);
        Program.Check(Gate(rs, p) == "2,0" && !p.Why.Contains("가던 방향"), "GSD review 1-2: the direction of a given-up head gets no bonus (35 west against 30 east): " + Gate(rs, p) + " / " + p.Why);

        // 1-4 (탐침 c): the exit followed twice in a row is not "the exit just left" when the head is let go
        st = new GatherScriptState(3);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(2, 0, 2, 35, 30, 0) }, F(10f, 0f, 0f), P);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 1, 29, -30, 0), Exit(2, 0, 3, 36, 30, 0) }, F(11f, -1f, 0f), P);
        rs = new List<GatherRow> { Exit(-2, 0, 1, 29, -45, 0), Exit(2, 0, 3, 36, 30, 0) };
        p = st.Decide(rs, F(12f, -1f, 0f), P);
        Program.Check(Gate(rs, p) == "-2,0" && !p.Why.Contains("방금 나온 출구") && st.HeadDropWhy.Contains("출구가 더 없음"),
            $"GSD review 1-4 (probe c): the head let go after the same exit twice, that exit is not punished as the one just left: {Gate(rs, p)} / {p.Why}");
        Program.Check(P.BackSeconds <= P.LoopWindowSeconds, $"GSD review 1-4: BackSeconds ({P.BackSeconds}) is within the pick record's window ({P.LoopWindowSeconds})");

        // 1-3 (탐침 d): a head that only goes to and fro between two cells of the unseen edge while the body goes nowhere is
        // given up after HeadMaxSeconds
        st = new GatherScriptState(4);
        st.Decide(new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0) }, F(10f, 0f, 0f), P);
        bool gaveUp = false; float at = -1f;
        for (int i = 1; i <= 10 && !gaveUp; i++)
        {
            int fy = i % 2 == 0 ? 0 : 2;
            var rows = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, fy) };   // its new ground 2 tiles to and fro each ask
            st.Decide(rows, F(10f + 15f * i, i % 2 == 0 ? 0f : 5f, 0f, seen: 100 + i), P);
            if (st.HeadDropWhy.Contains("못 닿음")) { gaveUp = true; at = 10f + 15f * i; }
        }
        Program.Check(gaveUp && at <= 10f + 30f + P.HeadMaxSeconds + 15f && !st.HeadOn,   /* one step back toward it counts once as getting on, then the clock runs */ $"GSD review 1-3 (probe d): the head going to and fro while the body gets nowhere is given up (at {at:F0} s; was never in 150 s)");

        // 1-5: a remembered target behind an explosive wall does not pull the exploration its way
        st = new GatherScriptState(13);
        var boom = Remembered(60, 1, 60f); boom.Explosive = true;
        rs = new List<GatherRow> { Exit(-2, 0, 2, 30, -30, 0), Exit(2, 0, 2, 40, 30, 0), boom };
        p = st.Decide(rs, F(10f, 0f, 0f), P);
        Program.Check(Gate(rs, p) == "-2,0" && !p.Why.Contains("기억한 목표 대상 쪽"), "GSD review 1-5: a remembered target behind an explosive wall gives no pull (30 west, not 40 − 15 east): " + Gate(rs, p));
    }

    // ---- gatherwire-review-1 2-2 (the reviewer's probe 1, scratchpad/new/Tools/core-tests/ReviewProbe.cs): a one-cell connector
    // C=(0,5) between space A (south) and space B (north). In A the start row C leads to new ground (0,40) — the head. Through C,
    // in B the body at (0,8) is offered C again (the way back into A: its own new ground (30,0), 3 + 35 to the head) and H=(0,15)
    // (new ground (0,40), 7 + 25). The pick goes on to H, not back through the door it came in by (no entrance mark on the rows,
    // as after an eat).
    static void WireDoor()
    {
        var st = new GatherScriptState(7);
        var a = new List<GatherRow> { Exit(0, 5, 5, 40, 0, 40, kind: "explore"), Exit(10, 0, 10, 60, 30, 0, kind: "explore") };
        var p0 = st.Decide(a, F(100f, 0f, 0f), P);
        var b = new List<GatherRow> { Exit(0, 5, 3, 38, 30, 0, toHead: 35, kind: "explore"), Exit(0, 15, 7, 32, 0, 40, toHead: 25, kind: "explore") };
        var p1 = st.Decide(b, F(103f, 0f, 8f), P);
        Program.Check(Gate(a, p0) == "0,5" && Gate(b, p1) == "0,15" && p1.Rule == "R6c-갈래유지",
            $"GSD door (review 2-2): through a one-cell connector the held head goes on north (0,15), not back through the door it came in by: in A {Gate(a, p0)}, in B {Gate(b, p1)} {p1.Rule}");
    }

    // ---- 실기 8판 B3 1차 as the log shows it (evidence-live8/seg-on-gs1-b3-try1.log t=969~984; gatherwire-review-1 2-1): the
    // body goes to and fro between the gates (-45,-42) and the space's middle (-44,-48) — the exploration run (TravelSkill) at
    // the boundary of spaces 197 / 192 walks back into 197 to its middle each time (nav 977.4~978.1: 5 times in 0.7 s; analysis
    // in gatherwire-impl-1.md 검수 1 반영). The exit picks in turn are its result; the script cannot end it, the wander watch
    // does: within LoopPicks picks in LoopWindowSeconds, the body inside MoveTiles, the exits are left out and a dig comes first.
    static void B3AsLogged()
    {
        var st = new GatherScriptState(19); var seq = new List<string>(); int watch = -1;
        st.Decide(new List<GatherRow> { Exit(-46, -42, 8, 74, -80, -22), Exit(-44, -42, 1, 69, -80, -22) }, F(971.4f, -45f, -42f), P);   // sets the head (-80,-22)
        for (int i = 0; i < 8; i++)
        {
            var rows = i % 2 == 0
                ? new List<GatherRow> { Exit(-46, -42, 8, 74, -80, -22, toHead: 66), Exit(-44, -42, 1, 69, -80, -22, toHead: 68) }
                : new List<GatherRow> { Exit(-46, -42, 1, 67, -80, -22, toHead: 66), Exit(-44, -42, 2, 70, -80, -22, toHead: 68) };
            bool mid = i % 2 == 0;
            var p = st.Decide(rows, F(972f + i * 1.6f, mid ? -44f : -45f, mid ? -48f : -42f), P);
            seq.Add(Gate(rows, p) + ":" + p.Rule);
            if (watch < 0 && (p.Why ?? "").Contains("자체 복구")) watch = i;
        }
        Program.Check(watch >= 0 && watch <= P.LoopPicks,
            $"GSD B3 as logged: the run's to-and-fro at the space boundary makes the exits picked in turn; the wander watch ends it at pick {watch} ({string.Join(" ", seq)})");
    }

    // ---- 채집 출구 판정 (gatherdir-review-1 고치면 좋을 것 1): a space of two rows with two gates north; the left gate's corridor
    // reaches unseen ground at once, the right one's after 11 steps. Forbidding only the body's cell, the right gate "leads" back
    // through the space to the left gate's new ground (6 steps); forbidding the space (AITravel.ExitVerdict's way), to its own.
    static void ExitForbidsSpace()
    {
        string[] map = {
            "#######",
            "#####.?",
            "#####.#", "#####.#", "#####.#", "#####.#", "#####.#", "#####.#", "#####.#", "#####.#", "#####.#",
            "#?###.#",
            "#.###.#",
            "#.....#",
            "#.....#",
            "#######" };
        int H = map.Length;
        int St(AITravelRules.Cell c) { int r = H - 1 - c.Y; if (r < 0 || r >= H || c.X < 0 || c.X >= map[r].Length) return -1; char ch = map[r][c.X]; return ch == '?' ? -1 : ch == '#' ? 0 : 1; }
        var body = new AITravelRules.Cell(3, 1); var gateL = new AITravelRules.Cell(1, 3); var gateR = new AITravelRules.Cell(5, 3);
        bool InSpace(AITravelRules.Cell c) => c.X >= 1 && c.X <= 5 && (c.Y == 1 || c.Y == 2);
        var look = AIExploreJudge.LookFrom(body, St, 16);
        int w0 = look.Work; var oldR = look.Exit(gateR, c => c.Equals(body)); int wOld = look.Work - w0;
        var oldL = look.Exit(gateL, c => c.Equals(body));
        var look2 = AIExploreJudge.LookFrom(body, St, 16);
        w0 = look2.Work; var newR = look2.Exit(gateR, InSpace, 1); int wNew = look2.Work - w0;
        var newL = look2.Exit(gateL, InSpace, 1);
        Program.Check(oldR.New && oldR.Cell.Equals(gateL) && oldL.Cell.Equals(gateL) && newR.New && newR.Cell.Equals(new AITravelRules.Cell(5, 14)) && newR.Steps == 11 && newL.Cell.Equals(gateL),
            $"GSD exit verdict: the body's cell alone → both gates reach the same new ground ({oldR.Cell.X},{oldR.Cell.Y} / {oldL.Cell.X},{oldL.Cell.Y}); the space forbidden → each its own ({newR.Cell.X},{newR.Cell.Y} in {newR.Steps} / {newL.Cell.X},{newL.Cell.Y}); cells looked at for the right gate {wOld} → {wNew}");
    }

    static void WireSource()
    {
        string g = Src("AIBrain.GatherScript.cs"), t = Src("AITravel.cs"), d = Src("AIDecisions.cs");
        Program.Check(g.Contains("if (c.exploreArea != 0) { if (areas == null) areas = AITravel.Areas(at); space = AITravel.AreaById(areas, c.exploreArea); }")
            && g.Contains("var v = space != null ? look.Exit(gate, cell => space.Contains(cell), space.Index + 1) : look.Exit(gate, cell => cell.Equals(here));")
            && t.Contains("exploreArea = AreaId(area),") && t.Contains("exploreArea = AITravel.AreaId(area),") && t.Contains("exploreArea = AITravel.AreaId(asked),")
            && t.Contains("return look.Exit(e.Gate, c => area.Contains(c), area.Index + 1);") && d.Contains("public int exploreArea;"),
            "GSD wiring: a walking exit of a space (start, restart, turn of the asked space) carries the space's id, and the gather script's verdict forbids that space with AITravel.ExitVerdict's cache key; a corridor way forbids the body's cell");
    }
}
