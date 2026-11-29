// MVG: 이동탐험 커밋 5 (2026-11-13-이동탐험-설계 2-0 · 2-1의 5 · 2-5 · 2-5-1 · 2-8; 사용자 결정 2026-11-14 바꿈 1 · 2) — the move
// rules for goto · home · the grave (Core/AIMoveRun.cs), and their wiring (AIBrain.MoveScript.cs, AIBrain.Candidates.Explore.cs,
// AIGrave.cs, AITravel.cs).
//   design 7장 커밋 5: a goto with no known way gets the map verdict's digs / a way known or a walk running gets none / a dig
//     whose way crosses an explosive wall is never picked (a way round it is)
//   바꿈 1: the base edge way is taken when it saves enough and the walls can be closed again — past them a wall block is
//     picked up when short, the opening is closed from the side the body is on; no blocks and no bag room, someone else's
//     wall, a small gain: the way round; no repair row: left open, said, no edge way again
//   바꿈 2: after the grave the bag is sorted once (fewer than 2 items outside the hotbar: not), what left the hotbar goes back
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static class MoveGotoTests
{
    static readonly MoveRunParams P = MoveRunParams.Default;

    static MoveRunRow Walk(int x, int y, int steps = 20, int walls = 0, string key = null, (int x, int y)[] edge = null, bool inside = false)
    {
        string k = key ?? $"dig:{x},{y}";
        return new MoveRunRow { Kind = "dig", Key = k, ExKey = k, X = x, Y = y, Dist = steps, Progress = true, Dest = true, DestSteps = steps, DestWalls = walls, EdgeTiles = edge, DestInside = inside };
    }
    static MoveRunRow EdgeWay(int x, int y, (int x, int y)[] edge, float gain = 30f, int others = 0, bool room = true, bool inside = false, int steps = 30)
    {
        var r = Walk(x, y, steps, edge.Length, $"digedge:{x},{y}", edge, inside);
        r.Detour = true; r.EdgeGain = gain; r.EdgeOthers = others; r.EdgeBagRoom = room;
        return r;
    }
    static MoveRunRow Exit(int gx, int gy, int path, int fx, int fy, bool known = false)
    {
        string key = $"travel:area:1:{gx},{gy}";
        var r = new MoveRunRow { Kind = "explore", Key = key, ExKey = MoveRunState.ExKeyOf("explore", key, gx, gy), Dist = 3, X = gx, Y = gy, GateSteps = 3, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Visits = 0, Side = 1 };
        if (!known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRunRow Dig(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Dist = 6f, X = x, Y = y, DigMark = AIExploreJudge.DigNew, Path = 9 };
    static MoveRunRow Ctl(string kind, string key = null, bool progress = false) => new MoveRunRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind, Progress = progress };
    static MoveRunRow Repair(int x, int y, bool outside) { string k = $"edgerepair:{x},{y}" + (outside ? ":out" : ""); return new MoveRunRow { Kind = "edgerepair", Key = k, ExKey = k, X = x, Y = y, Tiles = new[] { (x, y) }, Outside = outside }; }
    static MoveRunRow Block(int x, int y, bool comes = false) => new MoveRunRow { Kind = "pickup", Key = $"goto:{x},{y}", ExKey = $"goto:{x},{y}", X = x, Y = y, Dist = 2f, WallBlock = true, ComesByItself = comes };
    static MoveRunFacts G(float now, float x, float y, GoalKind step = GoalKind.Goto, float dx = 60f, float dy = 0f, string running = "", int seen = 100, int blocks = 10, bool inside = false,
        (int x, int y)[] open = null, bool tidy = false, float enemy = -1f, bool hasDest = true)
        => new MoveRunFacts { Step = step, Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = enemy, RunningKey = running, SeenCells = seen,
            HasDest = hasDest, DestX = dx, DestY = dy, DestLabel = "시험 장소", BlocksInBag = blocks, BodyInside = inside, EdgeOpen = open, TidyOwed = tidy };
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);
    static string K(List<MoveRow> rows, MovePick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    public static void Run()
    {
        Registry(); DestWalk(); TowardDest(); Blocked(); Explosive(); Grave(); Progress(); EdgeWay1(); EdgeWayRound(); EdgeLeftOpen(); Tidy(); Defer(); Wiring();
        Review1(); Review2(); Review3(); HostDoor(); Review4(); Drift(); Drift2(); BlindDig(); BlindDig2(); BlindDig3(); BlindScenes(); BlockedWords(); TeamDoor(); HostDoorGather(); HostDoorOwed(); HostDoorEveryWalk(); TeamDoorWorld(); BlindFence(); Review2Fix();
    }

    static void Registry()
    {
        Program.Check(MoveStepRules.It.Owns(GoalKind.Goto) && MoveStepRules.It.Owns(GoalKind.Home) && MoveStepRules.It.Owns(GoalKind.Grave) && MoveStepRules.It.Owns(GoalKind.Explore) && !MoveStepRules.It.Owns(GoalKind.Follow),
            "MVG registry: 커밋 5 — goto, home and the grave are the move rules' steps (follow: 커밋 6)");
        // design 7장 커밋 5: "아는 길 없는 가기에서 파기 줄이 나온다 / 길이 있거나 걷는 중이면 파기 줄이 없다"
        Program.Check(MoveStepRules.DestDigs(true, GoalKind.Goto, false, false) && MoveStepRules.DestDigs(true, GoalKind.Home, false, false) && MoveStepRules.DestDigs(true, GoalKind.Grave, false, false),
            "MVG 2-0: a goto / home / grave step the move rules are in charge of with no walk to the destination gets the map verdict's dig choices");
        Program.Check(!MoveStepRules.DestDigs(true, GoalKind.Goto, true, false) && MoveStepRules.DestDigs(true, GoalKind.Goto, true, true),
            "MVG 2-0: with a walk to the destination in the build no dig choices are made (the cost of todo 137 (5) is not added) — unless the rules want a way out");
        Program.Check(!MoveStepRules.DestDigs(false, GoalKind.Goto, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Explore, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Follow, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Gather, false, false),
            "MVG 2-0 (off = as before): not while the move rules are not in charge (movescript.off, a fight, a list), not for the exploration step (its own branch) or any other step");
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs");
        Program.Check(ex.Contains("if (prefetch || !wantExplore || cur is TunnelSkill || !canMine) return;") && ex.IndexOf("else if (AIBrain.MoveScriptDestDigs(lCraft))", StringComparison.Ordinal) > ex.IndexOf("else if (AIBrain.GatherScriptInCharge && ", StringComparison.Ordinal)
            && ex.IndexOf("else if (AIBrain.MoveScriptDestDigs(lCraft))", StringComparison.Ordinal) < ex.IndexOf("foreach (var step in DigOutSteps(digOutWhy ?? blindWhy, digOutWhy == null && blindWhy != null)) yield return step;", StringComparison.Ordinal),
            "MVG 2-0 wiring: the branch sits beside the gather script's and calls the same JudgeDigs — which makes nothing while a walk (TunnelSkill) runs");
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs");
        Program.Check(ms.Contains("MoveStepRules.DestDigs(MoveScriptInCharge, Goal.kind, lCraft != null && lCraft.Exists(c => c.kind == \"dig\" && c.progress && c.exploreDig == 0 && !c.digOut), MoveScriptWayOut);")
            && ms.Contains("internal static bool MoveScriptWayOut => _msRuns.TryGetValue(AIAgent.Cur.Id ?? \"\", out var r) && r.St != null && r.St.PreferDig;"),
            "MVG 2-0 wiring: 'no walk to the destination' is a goal dig in the craft list lCraft (설계 N3); the way out is the rules' PreferDig");
    }

    static void DestWalk()
    {
        var st = new MoveRunState(21);
        var rows = L(Walk(58, 0, 40), Exit(10, 0, 12, 30, 0), Ctl("wait"));
        var p = st.Decide(rows, G(0f, 0f, 0f), P);
        Program.Check(p.Index == 0 && p.Rule == "M-목적지로" && st.CommitCat == MoveRunState.CatDest && st.CommitRunKey == "dig:58,0" && p.Why.StartsWith("가기: 목적지 시험 장소(으)로 아는 길 40칸", StringComparison.Ordinal),
            $"MVG 2-5 4: the walk the build planned to the destination is picked (not an exit to new ground): {p.Rule} {K(rows, p)} '{p.Why}'");
        var cont = Ctl("continue", "dig:58,0", true);
        var p1 = st.Decide(L(cont, Exit(10, 0, 12, 30, 0)), G(1f, 2f, 0f, running: "dig:58,0"), P);
        var p2 = st.Decide(L(cont, Exit(10, 0, 12, 30, 0)), G(4f, 6f, 0f, running: "dig:58,0"), P);
        Program.Check(p1.Rule == "M-최소유지" && p2.Rule == "M-가던길계속" && p2.Index == 0, $"MVG 2-5 3: the destination walk the script started goes on: {p1.Rule}, {p2.Rule}");
        var st2 = new MoveRunState(22);
        var p3 = st2.Decide(L(cont, Exit(10, 0, 12, 30, 0)), G(0f, 2f, 0f, running: "dig:58,0"), P);
        Program.Check(p3.Rule == "M-가던길계속" && p3.Index == 0 && st2.CommitCat == MoveRunState.CatDest && st2.CommitKey == "dig:58,0",
            $"MVG 2-5 3: a destination walk the script did not start (the goal changed while it ran) is taken over, not cut for an exit: {p3.Rule} {st2.CommitKey}");
        var st3 = new MoveRunState(23);
        var p4 = st3.Decide(L(Walk(0, 50, 30, key: "dig:0,50"), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        Program.Check(p4.Rule == "M-목적지로" && p4.Why.StartsWith("귀환:", StringComparison.Ordinal), "MVG 2-5: the home step the same way (its words '귀환'): " + p4.Why);
    }

    static void TowardDest()
    {
        // two exits: the nearer one leads away from the destination (60,0), the other toward it
        MoveRunRow away() => Exit(-3, 0, 10, -30, 0); MoveRunRow toward() => Exit(3, 0, 25, 40, 0);
        var st = new MoveRunState(31);
        var rows = L(away(), toward(), Ctl("wait"));
        var p = st.Decide(rows, G(0f, 0f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-목적지쪽탐험" && p.Tier == "walk-new" && p.Why.Contains("목적지까지 직선 20") && p.Why.StartsWith("가기:", StringComparison.Ordinal) && st.DestExplores == 1,
            $"MVG 2-1의 5: no known way — the walk to new ground scored with the straight line to the destination (25 + 20 beats 10 + 90): {p.Rule} {K(rows, p)} '{p.Why}'");
        var ex = new MoveRunState(31);
        var rows2 = L(away(), toward(), Ctl("wait"));
        var pe = ex.Decide(rows2, new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, Hp = 100, MaxHp = 100, SeenCells = 100, HasDest = true, DestX = 60f }, P);
        Program.Check(pe.Index == 0 && pe.Rule == "M-걸어서새곳" && !pe.Why.Contains("목적지"), $"MVG 2-1의 5 (off = as before): the exploration step's score has no destination term (its nearer exit): {pe.Rule} {K(rows2, pe)}");
        var st2 = new MoveRunState(32);
        var p2 = st2.Decide(L(Exit(-4, 0, 0, 0, 0, known: true), Dig(5, 5), Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(p2.Rule == "M-목적지쪽파기" && p2.Tier == "dig-new" && st2.DestDigs == 1, "MVG 2-5 6: no walk to new ground — the map verdict's dig toward new ground: " + p2.Rule);
        var st3 = new MoveRunState(33);
        var p3 = st3.Decide(L(Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(p3.Nothing && p3.Replan && p3.ReplanReason.StartsWith("가기: 시험 장소까지 아는 길 없음", StringComparison.Ordinal) && p3.ReplanReason.Contains("목적지 쪽 탐험 0번, 파기 0번 해 봄") && p3.ReplanReason.Contains("지금 목적지에서 60칸"),
            "MVG 2-5 7: nothing left — said upward as facts: " + p3.ReplanReason);
        var st4 = new MoveRunState(34);
        var p4 = st4.Decide(L(Ctl("wait")), new MoveRunFacts { Step = GoalKind.Grave, Now = 0f, Hp = 100, MaxHp = 100, SeenCells = 100, HasDest = true, DestX = 5f, DestLabel = "내 무덤 (5,0)", DestWhy = "길 없음" }, P);
        Program.Check(p4.ReplanReason.StartsWith("무덤: 내 무덤 (5,0)까지 아는 길 없음(길 없음)", StringComparison.Ordinal), "MVG 2-5 7: the grave step's words: " + p4.ReplanReason);
    }

    static void Blocked()
    {
        var st = new MoveRunState(41);
        var rows = L(Walk(58, 0, 40, walls: 6), Exit(3, 0, 25, 40, 0), Ctl("wait"));
        var p = st.Decide(rows, G(0f, 0f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-목적지쪽탐험" && p.Why.Contains("벽 6개를 부숨(한도 4)"), $"MVG 2-5-1: a way breaking more than BreakMaxWalls walls — new ground toward the destination first: {p.Rule} '{p.Why}'");
        var p2 = new MoveRunState(42).Decide(L(Walk(58, 0, 40, walls: 6), Ctl("wait")), G(0f, 0f, 0f), P);
        var p3 = new MoveRunState(43).Decide(L(Walk(58, 0, 40, walls: 3), Exit(3, 0, 25, 40, 0)), G(0f, 0f, 0f), P);
        Program.Check(p2.Rule == "M-목적지로" && p2.Why.Contains("부술 벽 6개") && p3.Rule == "M-목적지로", $"MVG 2-5-1: … with no such exit the way is dug through; at most 4 walls it is walked: {p2.Rule}, {p3.Rule}");
    }

    static void Explosive()
    {
        // design 7장 커밋 5: "폭발 벽을 지나는 파기 줄은 돌아가는 길이거나 고르지 않는다"
        var boom = Walk(58, 0, 40); boom.Explosive = true;
        var p = new MoveRunState(51).Decide(L(boom, Exit(3, 0, 25, 40, 0), Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-목적지쪽탐험" && p.Why.Contains("폭발성 벽을 부수는 길이라 뺀 선택지 1개"), $"MVG 2-0: a destination walk whose way breaks an explosive wall with no way round is not picked: {p.Rule} '{p.Why}'");
        var round = Walk(58, 0, 44);   // the build's way round (digAvoidExplosive): no hazard fact, no mark
        var p2 = new MoveRunState(52).Decide(L(round, Exit(3, 0, 25, 40, 0)), G(0f, 0f, 0f), P);
        Program.Check(p2.Index == 0 && p2.Rule == "M-목적지로", "MVG 2-0: the way round explosive walls is walked: " + p2.Rule);
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), cs = NoProgressTests.Src("AIBrain.Candidates.cs");
        Program.Check(ex.Contains("if (h > 0 && AIWallData.RiskText(server, wallObj) != \"\") h = 0;") && ms.Contains("if (c.kind == \"dig\" && c.exploreDig == 0 && (c.desc ?? \"\").Contains(AIWallRisk.Note)) r.Explosive = true;")
            && cs.Contains("if (round != null && AIDetonateRules.AvoidWayOk(round.path.Count, plan.path.Count)) { c.digAvoidExplosive = true; risk = \"\";"),
            "MVG 2-0 wiring: the new branch's digs are the map verdict's (an explosive wall is never crossed), a planned way over one carries the hazard fact unless a way round was found — the rules leave the marked ones out");
    }

    static void Grave()
    {
        var st = new MoveRunState(61);
        var grave = Ctl("grave", "grave:77", true); grave.X = 5; grave.Y = 0;
        var rows = L(Walk(5, 1, 8, key: "dig:5,1"), grave, Ctl("wait"));
        var p = st.Decide(rows, G(0f, 0f, 0f, GoalKind.Grave, 5f, 0f), P);
        Program.Check(p.Index == 1 && p.Rule == "M-목적지도착동작" && p.Why.StartsWith("무덤:", StringComparison.Ordinal), $"MVG 2-5 2: the step's grave in view is opened: {p.Rule} {K(rows, p)}");
        var other = Ctl("grave", "grave:78", false);
        var p2 = new MoveRunState(62).Decide(L(Walk(5, 1, 8, key: "dig:5,1"), other), G(0f, 0f, 0f, GoalKind.Grave, 5f, 0f), P);
        Program.Check(p2.Rule == "M-목적지로", "MVG 2-5 2: another own grave (not the step's) is not opened by the rules: " + p2.Rule);
    }

    static void Progress()
    {
        // 2-0: a destination walk that brings the body no nearer for StallSeconds is left out (then new ground toward it)
        var st = new MoveRunState(71);
        st.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        var cont = Ctl("continue", "dig:58,0", true);
        MoveRunPick last = null;
        for (float t = 5f; t <= 35f && (last == null || !last.Why.Contains("자체 복구")); t += 5f) last = st.Decide(L(cont, Exit(3, 0, 25, 40, 0)), G(t, 0f, (t % 10f == 0f) ? 1f : 0f, running: "dig:58,0"), P);
        Program.Check(st.StallSteps == 1 && st.Excluded("dig:58,0", 36f) && last.Rule == "M-목적지쪽탐험" && last.Why.Contains("자체 복구 1단계"),
            $"MVG 2-0: no nearer for 30 s — the walk is left out 60 s (self-recovery) and new ground toward the destination is tried: {last.Rule} steps {st.StallSteps}");
        var st2 = new MoveRunState(72);
        st2.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        MoveRunPick l2 = null;
        for (float t = 5f; t <= 60f; t += 5f) l2 = st2.Decide(L(cont), G(t, t * 0.6f, 0f, running: "dig:58,0"), P);
        Program.Check(st2.StallSteps == 0 && l2.Rule == "M-가던길계속", $"MVG 2-0: getting nearer by more than ArriveGainTiles is progress — the walk goes on: {l2.Rule} steps {st2.StallSteps}");
        // 검수 1 K1: the frame's progress of a destination step — nearer by more than 2 tiles, the running walk's plan shorter, a wall broken, a new cell; not 12 tiles moved sideways
        MoveRunFacts W(float t, float x, float y, int left, int mined = 0) { var g = G(t, x, y, running: "dig:58,0"); g.WalkLeft = left; g.WallsMined = mined; return g; }
        Program.Check(MoveStepRules.It.Progress(st2, G(0f, 0f, 0f), G(1f, 3f, 0f)) && !MoveStepRules.It.Progress(st2, G(0f, 0f, 0f), G(1f, 0f, 14f)) && MoveStepRules.It.Progress(st2, G(0f, 0f, 0f, seen: 10), G(1f, 0f, 0f, seen: 11))
            && MoveStepRules.It.Progress(st2, W(0f, 0f, 0f, 100), W(5f, 0f, 4f, 96)) && MoveStepRules.It.Progress(st2, W(0f, 0f, 0f, 100, 1), W(5f, 0f, 0f, 100, 2)) && !MoveStepRules.It.Progress(st2, W(0f, 0f, 0f, 100), W(5f, 0f, 4f, 99)),
            "MVG 2-0 (검수 1 K1): the frame's progress of a destination step — nearer by more than 2 tiles, the running walk's plan shorter by more than 2 or a wall more broken, a new cell; not 12 tiles moved sideways");
    }

    static readonly (int x, int y)[] Wall1 = { (5, 0) };

    static void EdgeWay1()
    {
        // 바꿈 1: inside the base (body (0,0)), the destination outside; the edge way through (5,0) saves 30 tiles
        var st = new MoveRunState(81);
        var rows = L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f), Ctl("wait"));
        var p = st.Decide(rows, G(0f, 0f, 0f, inside: true, blocks: 10), P);
        Program.Check(p.Index == 1 && p.Rule == "M-기지벽지름길" && st.EdgeOn && st.EdgeTiles.Length == 1 && st.EdgeTiles[0] == (5, 0) && p.Why.Contains("30칸 짧아") && p.Why.Contains("다시 막음"),
            $"MVG 바꿈 1: the base edge way much shorter, blocks in the bag — broken through, to be closed again: {p.Rule} {K(rows, p)} '{p.Why}'");
        // still on the inside side, the wall open: the walk goes on
        var cont = Ctl("continue", "digedge:58,0", true);
        var p1 = st.Decide(L(cont, Repair(5, 0, false), Repair(5, 0, true)), G(3f, 4f, 0f, running: "digedge:58,0", inside: true, open: Wall1), P);
        Program.Check(p1.Rule == "M-가던길계속" || p1.Rule == "M-최소유지", "MVG 바꿈 1: not past the opened wall yet — the walk goes on: " + p1.Rule);
        // past it, outside: the repair closing from outside
        var rows2 = L(cont, Repair(5, 0, false), Repair(5, 0, true), Ctl("wait"));
        var p2 = st.Decide(rows2, G(5f, 8f, 0f, running: "digedge:58,0", inside: false, open: Wall1, enemy: 9f), P);
        Program.Check(p2.Index == 2 && p2.Rule == "M-기지벽다시막음" && p2.Why.Contains("바깥에서 다시 막음") && p2.Why.Contains("틈이 열린 동안 보이는 적 9칸") && p2.EdgeNote.StartsWith("past (5,0)", StringComparison.Ordinal),
            $"MVG 바꿈 1: right after passing, the opening is closed from the side the body is on (outside: ':out'); an enemy in view while open is in the record: {p2.Rule} {K(rows2, p2)} '{p2.EdgeNote}'");
        var rc = Ctl("continue", "edgerepair:5,0:out");
        var p3 = st.Decide(L(rc, Repair(5, 0, true)), G(6f, 8f, 0f, running: "edgerepair:5,0:out", inside: false, open: Wall1), P);
        Program.Check(p3.Index == 0 && p3.Rule == "M-기지벽다시막음", "MVG 바꿈 1: the repair that runs goes on: " + p3.Rule);
        var p4 = st.Decide(L(Walk(58, 0, 50), EdgeWay(58, 0, Wall1, 30f)), G(9f, 8f, 0f, inside: false, open: new (int x, int y)[0]), P);
        Program.Check(!st.EdgeOn && p4.EdgeNote.StartsWith("closed", StringComparison.Ordinal) && p4.Rule == "M-목적지로" && p4.Index == 0 && p4.Why.Contains("이미 지나고 다시 막은 기지 벽"),
            $"MVG 바꿈 1: closed again — on to the destination by the plain walk (the same wall is not broken again in this step): {p4.Rule} '{p4.EdgeNote}' '{p4.Why}'");
        // too few blocks: the dropped block nearby first
        var sb = new MoveRunState(82);
        sb.Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f, room: true)), G(0f, 0f, 0f, inside: true, blocks: 0), P);
        var rows5 = L(Ctl("continue", "digedge:58,0", true), Block(6, 1), Repair(5, 0, true));
        var p5 = sb.Decide(rows5, G(3f, 8f, 0f, running: "digedge:58,0", inside: false, open: Wall1, blocks: 0), P);
        Program.Check(sb.EdgeOn && p5.Index == 1 && p5.Rule == "M-기지벽블록줍기", $"MVG 바꿈 1: no block in the bag (the bag had room) — the dropped wall block is picked up first: {p5.Rule} {K(rows5, p5)}");
        var p5b = new MoveRunState(83).Decide(L(Walk(0, 0, 70, key: "dig:0,0"), EdgeWay(0, 0, Wall1, 30f, inside: true)), G(0f, 12f, 0f, GoalKind.Home, 0f, 0f, inside: false), P);
        Program.Check(p5b.Rule == "M-기지벽지름길", "MVG 바꿈 1: home from outside the same way (closed from inside afterwards): " + p5b.Rule);
    }

    static void EdgeWayRound()
    {
        var p = new MoveRunState(91).Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f, room: false)), G(0f, 0f, 0f, inside: true, blocks: 0), P);
        Program.Check(p.Index == 0 && p.Rule == "M-목적지로" && p.Why.Contains("기지 벽을 지나는 길은 안 감") && p.Why.Contains("가방이 차서"),
            $"MVG 바꿈 1: no block in the bag and no room for the dropped one — the way round, as before: {p.Rule} '{p.Why}'");
        var p2 = new MoveRunState(92).Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f, others: 1)), G(0f, 0f, 0f, inside: true), P);
        Program.Check(p2.Index == 0 && p2.Rule == "M-목적지로" && p2.Why.Contains("남이 지은 벽"), $"MVG 바꿈 1: a wall someone else made (the host's) — not broken, the way round: '{p2.Why}'");
        var p3 = new MoveRunState(93).Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 6f)), G(0f, 0f, 0f, inside: true), P);
        var P2 = new MoveRunParams { EdgeShortcutGainTiles = 40f };
        var p4 = new MoveRunState(94).Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f)), G(0f, 0f, 0f, inside: true), P2);
        Program.Check(p3.Rule == "M-목적지로" && p3.Why.Contains("기준 10칸") && p4.Rule == "M-목적지로" && p4.Why.Contains("기준 40칸") && P.EdgeShortcutGainTiles == AITunnelSearch.DetourGainTiles,
            $"MVG 바꿈 1: the gain must be EdgeShortcutGainTiles (from the build's own 10) — smaller: the way round: {p3.Rule}, {p4.Rule}");
        // only the edge way and it may not be taken: new ground toward the destination, never the edge way
        var rows = L(EdgeWay(58, 0, Wall1, 30f, others: 2), Exit(3, 0, 25, 40, 0), Ctl("wait"));
        var p5 = new MoveRunState(95).Decide(rows, G(0f, 0f, 0f, inside: true), P);
        Program.Check(p5.Index == 1 && p5.Rule == "M-목적지쪽탐험", $"MVG 바꿈 1: the edge way alone and not to be taken — new ground toward the destination: {p5.Rule} {K(rows, p5)}");
        // the build's only way crosses the edge itself (no way round): walked, closed again behind
        var st = new MoveRunState(96);
        var p6 = st.Decide(L(Walk(58, 0, 70, edge: Wall1)), G(0f, 0f, 0f, inside: true), P);
        Program.Check(p6.Rule == "M-목적지로" && st.EdgeOn && p6.Why.Contains("기지 벽 1칸을 지나는 길뿐"), "MVG 바꿈 1: the only way through the edge is walked and closed again behind: " + p6.Why);
    }

    static void EdgeLeftOpen()
    {
        var st = new MoveRunState(101);
        st.Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f)), G(0f, 0f, 0f, inside: true), P);
        var cont = Ctl("continue", "digedge:58,0", true);
        var p1 = st.Decide(L(cont), G(4f, 8f, 0f, running: "digedge:58,0", open: Wall1), P);
        var p2 = st.Decide(L(cont), G(15f, 14f, 0f, running: "digedge:58,0", open: Wall1, blocks: 0), P);
        Program.Check(p1.Rule == "M-가던길계속" && p1.Why.Contains("다시 막을 줄을 기다림") && p2.EdgeNote.StartsWith("left-open (5,0)", StringComparison.Ordinal) && st.EdgeNoMore && !st.EdgeOn && p2.Why.Contains("다시 막지 못함"),
            $"MVG 바꿈 1: no repair row within RecloseWaitSeconds — left open, said in the reason and the record: '{p2.EdgeNote}'");
        var p3 = st.Decide(L(Walk(58, 0, 40), EdgeWay(58, 0, new[] { (20, 0) }, 30f)), G(16f, 14f, 0f), P);
        Program.Check(p3.Index == 0 && p3.Why.Contains("다시 막지 못해"), "MVG 바꿈 1: … and no edge way again in this step: " + p3.Why);
    }

    static void Tidy()
    {
        BagSlot S(int slot, int id, int n) => new BagSlot(slot, id, 0, n);
        var before = new List<BagSlot> { S(0, 100, 1), S(3, 200, 5), S(4, 0, 0) };
        var r1 = MoveTidyRules.Restore(before, new List<BagSlot> { S(0, 100, 1), S(3, 0, 0), S(12, 200, 9), S(13, 300, 2) }, 0, 10);
        var r2 = MoveTidyRules.Restore(before, new List<BagSlot> { S(0, 100, 1), S(3, 200, 2), S(14, 200, 7), S(15, 200, 30) }, 0, 10);
        var r3 = MoveTidyRules.Restore(before, new List<BagSlot> { S(0, 100, 1), S(3, 300, 4), S(12, 200, 9) }, 0, 10);
        var r4 = MoveTidyRules.Restore(before, new List<BagSlot> { S(0, 100, 1), S(3, 200, 5), S(12, 200, 9) }, 0, 10);
        var r5 = MoveTidyRules.Restore(before, new List<BagSlot> { S(0, 100, 1), S(3, 0, 0) }, 0, 10);
        Program.Check(r1.Count == 1 && r1[0].From == 12 && r1[0].To == 3 && r1[0].Count == 5 && !r1[0].Swap,
            "MVG 바꿈 2: a hotbar stack the sort merged into a bag stack goes back to its hotbar slot (the count it had): " + string.Join(", ", r1));
        Program.Check(r2.Count == 1 && r2[0].From == 15 && r2[0].To == 3 && r2[0].Count == 3 && r3.Count == 1 && r3[0].Swap && r3[0].From == 12 && r3[0].To == 3,
            $"MVG 바꿈 2: fewer of it left there — the rest from the biggest bag stack onto it; something else there now — the whole slots exchanged: {string.Join(", ", r2)} / {string.Join(", ", r3)}");
        Program.Check(r4.Count == 0 && r5.Count == 0, "MVG 바꿈 2: nothing taken from the hotbar (the pick, the food in place) or the item no longer carried — nothing to put back");
        Program.Check(!MoveTidyRules.SortWanted(0) && !MoveTidyRules.SortWanted(1) && MoveTidyRules.SortWanted(2) && MoveTidyRules.MinSortItems == 2,
            "MVG 바꿈 2: fewer than 2 items outside the hotbar — no sort (the existing condition)");
        var st = new MoveRunState(111);
        var p = st.Decide(L(Walk(5, 1, 8, key: "dig:5,1"), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Grave, 5f, 0f, tidy: true), P);
        var p2 = st.Decide(L(Ctl("continue", "bagtidy:7"), Ctl("wait")), G(1f, 0f, 0f, GoalKind.Grave, 5f, 0f, running: "bagtidy:7", tidy: true), P);
        var p3 = new MoveRunState(112).Decide(L(Walk(5, 1, 8, key: "dig:5,1")), G(0f, 0f, 0f, GoalKind.Grave, 5f, 0f, tidy: false), P);
        Program.Check(p.Tidy && p.Index == -1 && p.Rule == "M-무덤뒤정리" && !p.Replan && p2.Index == 0 && p2.Rule == "M-무덤뒤정리" && !p2.Tidy && p3.Rule == "M-목적지로" && !p3.Tidy,
            $"MVG 바꿈 2: the grave recovered — the rules start the one bag sort, keep it while it runs; not owed — the step as before: {p.Rule}/{p.Tidy}, {p2.Rule}, {p3.Rule}");
        string gr = NoProgressTests.Src("AIGrave.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), inv = NoProgressTests.Src("AIInventory.cs");
        Program.Check(gr.Contains("if (done && AIBrain.MoveScriptGraveTidyHolds(server, player, out string wait)) { note = wait; return false; }")
            && ms.Contains("if (!MoveScriptInCharge || Goal.kind != GoalKind.Grave) return false;") && ms.Contains("want = AIInventoryBulk.Moves(server, player, \"bag\", Entity.Null).Exists(m => m.mode == \"sort_bag\");")
            && inv.Contains("return Items(world, player, math.min(end, start + 10), end) >= 2 ? null : \"정렬할 가방 물품(핫바 밖)이 2개 미만\";")
            && ms.Contains("if (now - run.TidyAt > MoveRunParams.For(AIAgent.Cur.Id).GraveTidyHoldSeconds)"),
            "MVG 바꿈 2 wiring: the grave step's end waits for the sort only with the move rules on that step (off: as before), only when the bag tree's sort is offered (fewer than 2 items outside the hotbar: not), at most GraveTidyHoldSeconds");
        Program.Check(ms.Contains("var sort = AIInventoryBulk.Moves(server, player, \"bag\", Entity.Null).Find(m => m.mode == \"sort_bag\");")
            && ms.Contains("_plan = MoveTidyRules.Restore(_before, ReadSlots(server, player, AIInventory.CarriedSlots(server, player)), _hotFrom, _hotTo);")
            && ms.Contains("var move = AIInventory.MenuMoves(server, player, player, m.From, \"move\", Entity.Null, Entity.Null, \"\", m.Swap ? 1 : m.Count).Find(x => x.to == m.To && x.swap == m.Swap);")
            && ms.Contains("if (s.Key.StartsWith(MoveRunState.TidyKeyHead, StringComparison.Ordinal) && s.Status != SkillStatus.Cancelled)"),
            "MVG 바꿈 2 wiring: the hotbar is read before the game's sort (the bag tree's sort_bag), what left it goes back by the bag menu's carried moves, and the sort's end lets the step end");
    }

    static void Defer()
    {
        var st = new MoveRunState(121);
        st.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        string d1 = st.DeferDest(1f, 20f, 0f, P);
        var p = st.Decide(L(Walk(58, 0, 40), Exit(21, 2, 10, 30, 0), Exit(-3, 0, 25, 40, 0), Ctl("wait")), G(2f, 0f, 0f), P);
        Program.Check(st.Excluded("dig:58,0", 120f) && !st.Excluded("dig:58,0", 122f) && p.Index == 2 && p.Rule == "M-목적지쪽탐험" && !p.Replan,
            $"MVG 2-8 (자리만): deferred — the walk left out 120 s, the exits within 8 tiles of the deferred place too, new ground toward the destination: {d1} → {p.Rule}");
        st.Decide(L(Walk(58, 0, 40)), G(130f, 0f, 0f), P);
        string d2 = st.DeferDest(131f, 20f, 0f, P);
        var p2 = st.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(132f, 0f, 0f), P);
        Program.Check(st.Excluded("dig:58,0", 370f) && p2.Replan && p2.ReplanReason.StartsWith("가기: 시험 장소(으)로 가는 길을 적이 막아 2번째 미룸", StringComparison.Ordinal),
            $"MVG 2-8 (자리만): the second deferral — twice as long and said upward at once: {d2} / {p2.ReplanReason}");
    }

    static void Wiring()
    {
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), t = NoProgressTests.Src("AITravel.cs");
        Program.Check(ms.Contains("if (c.kind == \"dig\" && c.progress && c.exploreDig == 0 && !c.digOut && MoveRunState.DestWalkKey(c.key)) MoveDestRow(server, player, r, c, ref craftable);")
            && ms.Contains("var plan = PlanC(server, player, c.tile, out _, true);") && ms.Contains("r.EdgeGain = AITunnelSearch.EstTiles(plan.path.Count, plan.totalHits) - AITunnelSearch.EstTiles(plan.alt.path.Count, plan.alt.totalHits);")
            && ms.Contains("if (MoveOthersWall(server, player, w.p, w.obj, ref craftable)) r.EdgeOthers++;") && ms.Contains("bool destStep = MoveRunState.IsDest(Goal.kind);"),
            "MVG wiring: a destination walk's row carries the build's cached plan (detour = the edge way's own plan), what it saves, and whose walls it opens — only at a goto / home / grave step");
        Program.Check(ms.Contains("r.Outside = (c.key ?? \"\").EndsWith(\":out\", StringComparison.Ordinal);") && ms.Contains("r.WallBlock = PugDatabase.GetObjectInfo(c.itemId, 0)?.tileType == TileType.wall; r.ComesByItself = c.comesByItself;")
            && ms.Contains("f.BodyInside = AIEdge.PlanActive && AIEdge.IsInside(AIEdge.StandTile(server, o.pos));") && ms.Contains("f.EdgeOpen = MoveEdgeOpen(server, st.EdgeTiles);"),
            "MVG 바꿈 1 wiring: the base keeping's repair rows (inside / ':out'), the wall blocks lying about, the body's side of this character's base plan and the opened walls are read as values");
        Program.Check(ms.Contains("if (run.St.EdgePast(pos.x, pos.z, inside, MoveEdgeOpen(server, run.St.EdgeTiles), MoveRunParams.For(AIAgent.Cur.Id))) { run.EdgeAsked = true; _needCall = true;")
            && ms.Contains("AIPlayerSpikeMod.Log($\"SCRIPT move edge #{_reqId}: {d.EdgeNote};"),
            "MVG 바꿈 1 wiring: past the opened walls the rules look at once (every frame's check), and what happened to them is a record line");
        Program.Check(t.Contains("internal static bool JudgeExits => AIBrain.Goal.kind == GoalKind.Explore || AIBrain.MoveScriptInCharge;"),
            "MVG 4-3 (impl-4 5장 2): the exits' verdicts widen to the steps the move rules are in charge of — movescript.off: the exploration goal only, as before");
    }

    // ---- 검수 1 반영 (review-1.md K1 · K2 · 고치면 좋음 1·3·6·7, 사용자 결정 3·4)
    static void Review1()
    {
        var cont = Ctl("continue", "dig:58,0", true);
        // K1 (탐침 D): a 120-tile planned walk, the body going at right angles to the destination 4 tiles every 5 s through seen
        // ground — the plan the walk follows gets shorter: no self-recovery, nothing said upward, the walk goes on
        var st = new MoveRunState(201);
        st.Decide(L(Walk(58, 0, 120)), G(0f, 0f, 0f), P);
        MoveRunPick p = null; bool replan = false;
        for (float t = 5f; t <= 60f; t += 5f)
        {
            var g = G(t, 0f, t * 0.8f, running: "dig:58,0"); g.WalkLeft = 120 - (int)(t * 0.8f); g.WalkWallsLeft = 0; g.WallsMined = 0;
            p = st.Decide(L(cont, Exit(3, 0, 25, 40, 0)), g, P); replan |= p.Replan;
        }
        Program.Check(p.Rule == "M-가던길계속" && st.StallSteps == 0 && !replan && !st.Excluded("dig:58,0", 61f),
            $"MVG 검수 1 K1 (탐침 D): a walk at right angles to the destination along its plan — the plan shorter is progress, no self-recovery and no false 'no known way': {p.Rule} steps {st.StallSteps} replan {replan}");
        var stw = new MoveRunState(202);
        stw.Decide(L(Walk(58, 0, 40, walls: 3)), G(0f, 0f, 0f), P);
        MoveRunPick pw = null;
        for (float t = 5f; t <= 40f; t += 5f) { var g = G(t, 0f, 0f, running: "dig:58,0"); g.WalkLeft = 40; g.WalkWallsLeft = 3; g.WallsMined = (int)(t / 12f); pw = stw.Decide(L(cont), g, P); }
        Program.Check(pw.Rule == "M-가던길계속" && stw.StallSteps == 0, $"MVG 검수 1 K1: digging through walls in place — each wall broken is progress: {pw.Rule} steps {stw.StallSteps}");
        var sts = new MoveRunState(203);
        sts.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        MoveRunPick ps = null;
        for (float t = 5f; t <= 35f && (ps == null || !ps.Why.Contains("자체 복구")); t += 5f) { var g = G(t, 0f, 0f, running: "dig:58,0"); g.WalkLeft = 40; g.WalkWallsLeft = 0; g.WallsMined = 0; ps = sts.Decide(L(cont, Exit(3, 0, 25, 40, 0)), g, P); }
        Program.Check(sts.StallSteps == 1 && ps.Why.Contains("자체 복구 1단계"), "MVG 검수 1 K1: a walk whose plan does not get shorter, nothing broken, nothing new for 30 s is still let go (self-recovery): " + ps.Rule);

        // K2 (탐침 B): the walk failed (left out 45 s) and only a known exit is near — no 'no known way' upward
        var stb = new MoveRunState(204);
        stb.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        stb.NoteEnd("dig:58,0", 1, "길 막힘", 1f, P);
        MoveRunPick pb = null; bool br = false;
        for (int i = 0; i < 6; i++) { pb = stb.Decide(L(Walk(58, 0, 40), Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), G(2f + i * 3f, 0f, 0f), P); br |= pb.Replan; }
        Program.Check(!br && !pb.Nothing && pb.Rule == "M-기다림" && pb.Why.Contains("아는 길 'dig:58,0'") && pb.Why.Contains("잠시 뺐고") && pb.DestRest.Contains("실패"),
            $"MVG 검수 1 K2 (탐침 B): the known way only left out for a while — waited for, not said upward as 'no known way': {pb.Rule} replan {br} '{pb.Why}'");
        var stb2 = new MoveRunState(205);
        stb2.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        stb2.NoteEnd("dig:58,0", 1, "길 막힘", 1f, P);
        var pb2 = stb2.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(50f, 0f, 0f), P);
        Program.Check(pb2.Rule == "M-목적지로", "MVG 검수 1 K2: … and walked again once its leave-out ends: " + pb2.Rule);

        // 고치면 좋음 1 (탐침 A): 'more than 4 walls — new ground first' holds while that exploration runs
        var sta = new MoveRunState(206);
        var a1 = sta.Decide(L(Walk(58, 0, 40, walls: 6), Exit(3, 0, 25, 40, 0), Ctl("wait")), G(0f, 0f, 0f), P);
        var tc = Ctl("continue", "travel:area:1:3,0");
        var a2 = sta.Decide(L(tc, Walk(58, 0, 40, walls: 6)), G(3f, 2f, 0f, running: "travel:area:1:3,0"), P);
        var a3 = sta.Decide(L(Walk(58, 0, 40, walls: 6), Ctl("wait")), G(30f, 9f, 0f), P);
        Program.Check(a1.Rule == "M-목적지쪽탐험" && a2.Index == 0 && (a2.Rule == "M-탐험계속" || a2.Rule == "M-최소유지") && a3.Rule == "M-목적지로",
            $"MVG 검수 1 고치면 좋음 1 (탐침 A): the exploration toward the destination goes on while it runs (the 6-wall way does not cut it), the way is dug once no new ground is left: {a1.Rule}, {a2.Rule} '{a2.Why}', {a3.Rule}");

        // 고치면 좋음 6: the dig toward the destination says it picks by the fewest walls, not by the destination's side
        var pd = new MoveRunState(207).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), Dig(5, 5), Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(pd.Rule == "M-목적지쪽파기" && pd.Why.Contains("목적지 방향을 보지 않음"), "MVG 검수 1 고치면 좋음 6: the dig's reason says the map verdict's dig does not look at the destination's side: " + pd.Why);

        // 사용자 결정 3: no way the rules pick breaks a wall someone else made — another way, else toward the destination, else said
        var ow = Walk(58, 0, 40); ow.OthersWalls = 1; ow.OthersAt = "(20,1)";
        var po = new MoveRunState(208).Decide(L(ow, Exit(3, 0, 25, 40, 0), Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(po.Index == 1 && po.Rule == "M-목적지쪽탐험" && po.Why.Contains("남이 지은 벽을 부수는 길이라 뺀 선택지 1개: (20,1)"), $"MVG 사용자 결정 3: the walk that breaks someone else's wall is not walked — new ground toward the destination: {po.Rule} '{po.Why}'");
        var od = Dig(5, 5); od.OthersWalls = 2; od.OthersAt = "(6,6)";
        var po2 = new MoveRunState(209).Decide(L(ow, od, Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(po2.Nothing && po2.Replan && po2.ReplanReason.StartsWith("가기: 시험 장소까지 가는 길이 남이 지은 벽 (20,1) 너머뿐, 다시 막을 수 없어 부수지 않음(다시 놓을 같은 블록을 가질 수 없음", StringComparison.Ordinal),
            "MVG 사용자 결정 3: no other way — said upward as the fact: " + po2.ReplanReason);
        var ew = EdgeWay(58, 0, Wall1, 30f); ew.OthersWalls = 1; ew.OthersAt = "(5,0)";
        var po3 = new MoveRunState(210).Decide(L(Walk(58, 0, 70), ew), G(0f, 0f, 0f, inside: true), P);
        var oxd = Dig(5, 5); oxd.OthersWalls = 1; oxd.OthersAt = "(6,6)";
        var po4 = new MoveRunState(211).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), oxd, Ctl("wait")), new MoveRunFacts { Step = GoalKind.Explore, Now = 0f, Hp = 100, MaxHp = 100, SeenCells = 100 }, P);
        Program.Check(po3.Rule == "M-목적지로" && po3.Index == 0 && po4.Rule == "M-가본출구",
            $"MVG 사용자 결정 3: the edge way through someone else's wall, a dig of the exploration step through one — not picked: {po3.Rule}, {po4.Rule}");
        var only = Walk(58, 0, 70, edge: Wall1); only.OthersWalls = 1; only.OthersAt = "(5,0)";
        var po5 = new MoveRunState(212).Decide(L(only, Exit(3, 0, 25, 40, 0)), G(0f, 0f, 0f, inside: true), P);
        Program.Check(po5.Rule == "M-목적지쪽탐험", "MVG 사용자 결정 3 (검수 1 고치면 좋음 4): the only way through the base edge, through someone else's wall, is not walked either: " + po5.Rule);

        // 고치면 좋음 3: the edge walk failed before it opened anything — the edge way is free again
        var sc = new MoveRunState(213);
        sc.Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f)), G(0f, 0f, 0f, inside: true), P);
        sc.NoteEnd("digedge:58,0", 1, "길 막힘", 1f, P);
        var pc = sc.Decide(L(Walk(58, 0, 70), Ctl("wait")), G(2f, 0f, 0f, inside: true, open: new (int x, int y)[0]), P);
        Program.Check(!sc.EdgeOn && pc.EdgeNote.StartsWith("released", StringComparison.Ordinal) && pc.Rule == "M-목적지로", $"MVG 검수 1 고치면 좋음 3 (탐침 C): the edge walk ended before opening the wall — nothing to close, the edge way not barred: {pc.Rule} '{pc.EdgeNote}'");
        // … it opened the wall and then stopped short (the body still inside): closed from inside
        var sd = new MoveRunState(214);
        sd.Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f)), G(0f, 0f, 0f, inside: true), P);
        sd.Decide(L(Ctl("continue", "digedge:58,0", true)), G(3f, 4f, 0f, running: "digedge:58,0", inside: true, open: Wall1), P);
        sd.NoteEnd("digedge:58,0", 1, "길 막힘", 4f, P);
        var rows6 = L(Repair(5, 0, false), Repair(5, 0, true), Ctl("wait"));
        var p6 = sd.Decide(rows6, G(5f, 4f, 0f, inside: true, open: Wall1), P);
        Program.Check(p6.Index == 0 && p6.Rule == "M-기지벽다시막음" && p6.Why.Contains("가다 멈춘 뒤") && p6.EdgeNote.StartsWith("stopped (5,0)", StringComparison.Ordinal),
            $"MVG 검수 1 고치면 좋음 3: the wall opened and the walk stopped short — closed from the side the body is on (inside): {p6.Rule} {K(rows6, p6)} '{p6.EdgeNote}'");
        // 사용자 결정 4: left open — said upward as the fact
        var se = new MoveRunState(215);
        se.Decide(L(Walk(58, 0, 70), EdgeWay(58, 0, Wall1, 30f)), G(0f, 0f, 0f, inside: true), P);
        var dcont = Ctl("continue", "digedge:58,0", true);
        se.Decide(L(dcont), G(4f, 8f, 0f, running: "digedge:58,0", open: Wall1), P);
        var p7 = se.Decide(L(dcont), G(15f, 14f, 0f, running: "digedge:58,0", open: Wall1, blocks: 0), P);
        Program.Check(p7.Replan && p7.ReplanReason.StartsWith("가기: 기지 벽 (5,0)를 열어 둔 채 지나옴(가방에 벽 블록이 없고 주울 블록도 안 보임", StringComparison.Ordinal) && p7.EdgeOpenSay != "",
            "MVG 사용자 결정 4: passed through and not closed again — said upward: " + p7.ReplanReason);

        // wiring
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), exs = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), tn = NoProgressTests.Src("AITunnel.cs"), dc = NoProgressTests.Src("AIDecisions.cs");
        Program.Check(ms.Contains("if (run.St != null && run.GoalRev != AIGoals.GoalRevision && (run.St.EdgeOn || run.St.OthersOn) && !run.EdgeEndSaid)") && ms.Contains("run.EdgeEndSaid = false;") && ms.Contains("(the step ended before they were closed) area=move")
            && ms.Contains("if (d.EdgeOpenSay != \"\" && !d.Replan) { try { AIPlanner.AddEvent(MoveRunState.StepWord(Goal.kind) + \": \" + d.EdgeOpenSay); }"),
            "MVG 사용자 결정 4 wiring: walls left open at the step's end are a left-open line and an event upward; a left-open with no request allowed now is an event");
        Program.Check(exs.Contains("bool moveOthers = AIBrain.MoveRulesWalk;") && exs.Contains("if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;")
            && ms.Contains("MoveOthersOn(server, player, way, r, ref craftable);") && ms.Contains("if (c.kind == \"dig\" && c.exploreDig == 0 && c.digOut && !c.digBlind) { try { var dp = PlanC(server, player, c.tile, out _); MoveOthersOn(server, player, dp, r, ref craftable); MoveBaseOn(server, player, dp, r); }")
            && ms.Contains("if (obj == ObjectID.None || AIEdge.RememberedWall(p)) return false;") && ms.Contains("return craftable.Contains(obj);"),
            "MVG 사용자 결정 3 wiring: the map verdict's digs cross no wall someone else made while the move rules decide (off: as before); the destination walks, the edge way and the watch's way out carry such walls");
        Program.Check(tn.Contains("internal TunnelPlan PlanNow => _plan;") && tn.Contains("internal int WallsMined => _wallsMined;")
            && ms.Contains("if (cur is TunnelSkill tw && MoveRunState.DestWalkKey(tw.Key) && tw.PlanNow is TunnelPlan wp)") && ms.Contains("f.WalkLeft = near >= 0 && nd <= 2 ? wp.path.Count - 1 - near : wp.path.Count; f.WalkWallsLeft = wp.walls.Count; f.WallsMined = tw.WallsMined;"),
            "MVG 검수 1 K1 wiring: while a destination walk runs its own plan (tiles left from the nearest plan tile, walls) and the walls it broke are the facts");
        Program.Check(dc.Contains("ON (the move rules pick the exploration, goto, home and grave steps; AIPlayers/movescript.off turns it off)"), "MVG 검수 1 고치면 좋음 7: the switch line names every step the move rules pick");

        // 고치면 좋음 (설계 6장, 12장): MOVE-FORK kind=blocked for goto / home / grave
        MoveForkRow FR(int i, string kind, string key, string text, bool dest = false, bool detour = false, int exitMark = 0, int path = -1) => new MoveForkRow { Index = i, Value = "c" + (i + 1), Kind = kind, Key = key, Text = text, Dest = dest, Detour = detour, ExitMark = exitMark, Path = path };
        var log = new MoveForkLog();
        var frows = new List<MoveForkRow> { FR(0, "dig", "dig:58,0", "목적지로 가기 — 아는 길 70칸, 부술 벽 0개, 예상 약 20초.", dest: true), FR(1, "dig", "digedge:58,0", "목적지로 가기 — 둘레를 파서 가는 짧은 길. 아는 길 30칸, 부술 벽 1개", dest: true, detour: true),
            FR(2, "explore", "travel:area:1:3,0", "탐험", exitMark: AIExploreJudge.ExitNew, path: 25), FR(3, "request_plan", "request_plan", "위쪽에 알림") };
        var made = log.Moments(frows, new MoveForkLook { Step = "goto", Now = 10f, ReqId = 7, DestStep = true, ByScript = true, Rule = "M-기지벽지름길" }, new MoveForkFacts(), 3);
        var blk = made.Find(x => x.Kind == "blocked");
        if (blk != null) log.Pick(7, 1, false, "dig", "digedge:58,0", "M-기지벽지름길", "script");
        var again = log.Moments(frows, new MoveForkLook { Step = "goto", Now = 20f, ReqId = 8, DestStep = true }, new MoveForkFacts(), 3).Find(x => x.Kind == "blocked");
        var noWay = new MoveForkLog().Moments(new List<MoveForkRow> { frows[2], frows[3] }, new MoveForkLook { Step = "home", Now = 1f, ReqId = 1, DestStep = true }, new MoveForkFacts(), 1).Find(x => x.Kind == "blocked");
        var walking = new MoveForkLog().Moments(new List<MoveForkRow> { frows[2] }, new MoveForkLook { Step = "home", Now = 1f, ReqId = 1, DestStep = true, DestWalking = true, OtherRunning = true }, new MoveForkFacts(), 1).Find(x => x.Kind == "blocked");
        var exploreStep = new MoveForkLog().Moments(frows, new MoveForkLook { Step = "explore", Now = 1f, ReqId = 1 }, new MoveForkFacts(), 1).Find(x => x.Kind == "blocked");
        string bl = blk?.Line ?? "none";
        Program.Check(blk != null && blk.Cause == "edge-way" && bl.StartsWith("MOVE-FORK id=", StringComparison.Ordinal) && bl.Contains(" kind=blocked step=goto picked=1 rule=M-기지벽지름길 by=script cause=edge-way req=#7")
            && bl.Contains("1:뚫는 길 — c2 [dig digedge:58,0]") && bl.Contains("2:돌아가는 길 — c1 [dig dig:58,0]") && bl.Contains("3:목적지 쪽 탐험 — c3") && bl.Contains("4:알림 — c4")
            && again == null && noWay != null && noWay.Cause == "no-way" && walking == null && exploreStep == null,
            "MVG 설계 6장 blocked: the edge way beside the way round is a blocked moment (four ways, the rules' pick 1), not again within 30 s; no way known (none running) is one too; not while the walk runs, not for the exploration step: " + bl);
    }

    // ---- 재검수 반영 (review-2.md K3 + HEAD 결정 1·2·3)
    static void Review2()
    {
        // 탐침 E 꼴: the home walk's plan crosses one wall someone else made; the build also planned the way with such walls closed
        // (round the open entrance) — the row shows that way: walked, nothing said upward
        var e = Walk(0, 50, 34, key: "dig:0,50"); e.OthersRound = true;   // the wiring found the way round: OthersWalls 0
        var st = new MoveRunState(301);
        var pe = st.Decide(L(e, Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        var pe2 = st.Decide(L(Ctl("continue", "dig:0,50", true)), G(5f, 0f, 6f, GoalKind.Home, 0f, 52f, running: "dig:0,50"), P);
        Program.Check(pe.Index == 0 && pe.Rule == "M-목적지로" && !pe.Replan && !pe.Why.Contains("너머뿐") && pe.Why.Contains("남이 지은 벽을 피하는 길") && pe2.Rule == "M-가던길계속",
            $"MVG 재검수 K3 (탐침 E): home to a host base with its entrance open — the way round someone else's wall is walked, no false 'beyond … only': {pe.Rule}, {pe2.Rule} '{pe.Why}'");

        // a closed host base: no way with such walls closed, one wall, its block can be had — broken through, the same block put back
        var w = Walk(0, 50, 30, key: "dig:0,50"); w.OthersWalls = 1; w.OthersAt = "(0,40)"; w.OthersCanClose = true; w.OthersObj = 1234;
        var sc = new MoveRunState(302);
        var p1 = sc.Decide(L(w, Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        Program.Check(p1.Index == 0 && p1.Rule == "M-남의벽지나다시막음" && sc.OthersOn && sc.OthersAllow == (0, 40) && p1.Why.Contains("한 칸 너머뿐") && p1.Why.Contains("같은 블록을 다시 놓음"),
            $"MVG 재검수 K3 (HEAD 결정 2): the only way is through one wall someone else made and its block can be had — it is broken through (only it: OthersAllow), to be closed again: {p1.Rule} '{p1.Why}'");
        var dc = Ctl("continue", "dig:0,50", true);
        MoveRunFacts H(float t, float x, float y, bool open, int blocks, string running = "dig:0,50") { var g = G(t, x, y, GoalKind.Home, 0f, 52f, running: running); g.OthersOpen = open; g.OthersBlocks = blocks; return g; }
        var p2 = sc.Decide(L(dc), H(3f, 0f, 39f, true, 0), P);   // the wall broken, the body in the hole: not past
        var rows3 = L(dc, new MoveRunRow { Kind = "pickup", Key = "goto:0,41", ExKey = "goto:0,41", X = 0, Y = 41, Dist = 1f, ItemId = 1234 });
        var p3 = sc.Decide(rows3, H(4f, 0f, 43f, true, 0), P);   // past it, no block in the bag: the dropped block first
        var p4 = sc.Decide(L(Ctl("wait")), H(6f, 0f, 43f, true, 1, ""), P);   // the block in the bag: put back
        Program.Check(p2.Rule == "M-가던길계속" && p3.Index == 1 && p3.Rule == "M-남의벽블록줍기" && p4.PlaceBack && p4.PlaceX == 0 && p4.PlaceY == 40 && p4.PlaceObj == 1234 && p4.Rule == "M-남의벽다시막음" && sc.CommitKey == "placeback:0,40",
            $"MVG 재검수 K3 (HEAD 결정 2): past the wall the dropped block is picked up, then the same block is put back on the same tile: {p2.Rule}, {p3.Rule}, {p4.Rule} ({p4.PlaceX},{p4.PlaceY})");
        var p5 = sc.Decide(L(Ctl("continue", "placeback:0,40"), Ctl("wait")), H(7f, 0f, 43f, true, 1, "placeback:0,40"), P);
        var p6 = sc.Decide(L(Walk(0, 50, 8, key: "dig:0,50"), Ctl("wait")), H(9f, 0f, 43f, false, 0, ""), P);
        Program.Check(p5.Index == 0 && p5.Rule == "M-남의벽다시막음" && !sc.OthersOn && p6.EdgeNote.StartsWith("others-closed (0,40)", StringComparison.Ordinal) && p6.Rule == "M-목적지로",
            $"MVG 재검수 K3 (HEAD 결정 2): the placing goes on, then the wall is there again — closed, on to the destination: {p5.Rule}, '{p6.EdgeNote}' {p6.Rule}");
        // … no block to be had after it: left open, said upward
        var sl = new MoveRunState(303);
        sl.Decide(L(w), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        sl.Decide(L(dc), H(4f, 0f, 43f, true, 0), P);
        var pl = sl.Decide(L(dc), H(15f, 0f, 46f, true, 0), P);
        Program.Check(pl.Replan && pl.ReplanReason.StartsWith("귀환: 남이 지은 벽 (0,40)를 열어 둔 채 지나옴(다시 놓을 블록이 가방에 없고 주울 것도 안 보임", StringComparison.Ordinal) && !sl.OthersOn,
            "MVG 재검수 K3 (HEAD 결정 2): the block cannot be had after it — left open and said upward: " + pl.ReplanReason);

        // the block cannot be had, or more than one such wall: not broken, said as the fact
        var nw = Walk(0, 50, 30, key: "dig:0,50"); nw.OthersWalls = 1; nw.OthersAt = "(0,40)"; nw.OthersCanClose = false; nw.OthersObj = 1234;
        var pn = new MoveRunState(304).Decide(L(nw, Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        var two = Walk(0, 50, 30, key: "dig:0,50"); two.OthersWalls = 2; two.OthersAt = "(0,40)"; two.OthersCanClose = false;
        var p2w = new MoveRunState(305).Decide(L(two, Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        Program.Check(pn.Replan && pn.ReplanReason.StartsWith("귀환: 시험 장소까지 가는 길이 남이 지은 벽 (0,40) 너머뿐, 다시 막을 수 없어 부수지 않음(다시 놓을 같은 블록을 가질 수 없음", StringComparison.Ordinal)
            && p2w.ReplanReason.Contains("다시 막을 수 없어 부수지 않음(부술 남의 벽이 2칸") && pn.Index != 0 && p2w.Index != 0,
            $"MVG 재검수 K3 (HEAD 결정 2): the block cannot be had (a full bag) / two such walls — not broken, said upward as the fact: '{pn.ReplanReason}' / '{p2w.ReplanReason}'");

        // wiring: AITunnel.cs only adds (closeWall null = as before), the move rules' walks keep someone else's walls closed
        string tn = NoProgressTests.Src("AITunnel.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs");
        Program.Check(tn.Contains("if (closeWall != null && f.Wall && cost >= 0 && closeWall(t, f.Object)) { visited.Add(t); return -1; }")
            && tn.Contains("if (!useShared && !validateOnCompletion && !PlanBatch.MergeOff && closeWall == null)") && tn.Contains("if (closeWall != null) useShared = false;")
            && Regex.Matches(tn, @"Func<int2, ObjectID, bool> closeWall = null").Count == 7   // (모드성능 S5: + BeginBodyPlan)
            && tn.Contains("if (CloseWall == null && CloseWallFor != null) CloseWall = CloseWallFor(server, player, this);")
            && tn.Contains("AITunnel.Plan(server, player, _target, out string why, -1, _allowEdge, false, WalkOnly, AvoidExplosive, CloseWall);")   // 합본 ②: 기지 설계 WalkOnly와 합침(dev-33)
            && !Regex.IsMatch(tn, @"closeWall\(t, f\.Object\)[^\n]*\n[^\n]*closeWall\(t, f\.Object\)"),
            "MVG 재검수 K3 wiring (off = as before): every planner entry gets an optional closeWall (null by default: the same cost, the same merged search), the walk takes CloseWall from the hook only at Start");
        Program.Check(ms.Contains("private static Func<int2, ObjectID, bool> MoveScriptCloseWall(World server, Entity player, TunnelSkill sk)") && ms.Contains("if (!MoveRulesWalk) return null;")
            && ms.Contains("TunnelSkill.CloseWallFor = MoveScriptCloseWall;") && ms.Contains("using (AIFrameProf.S(\"move.round\")) rp = AITunnel.Plan(server, player, tile, out rwhy, -1, false, false, false, false, close);") && ms.Contains("var rd = MoveOthersRoundOf(server, player, c.tile, r.BandWalls > 0);")
            && ms.Contains("if ((r.OthersWalls > 0 || r.BandWalls > 0) && !c.digDetour) MoveOthersRound(server, player, r, c, way, ref craftable);")   // 이동기지벽 검수 1 중2: a base wall wakes it too
            && ms.Contains("new PlaceSkill((ObjectID)d.PlaceObj, new int2(d.PlaceX, d.PlaceY)) { Key = $\"placeback:{d.PlaceX},{d.PlaceY}\" }")
            && ms.Contains("if (!_msTilesetObj.TryGetValue(tileset, out ObjectID obj))"),
            "MVG 재검수 K3 wiring: a walk started while the move rules decide keeps someone else's walls closed (but the one broken through); the row is planned once more with them closed; the block goes back by PlaceSkill; the map verdict reads the wall item once per tileset");
    }

    // ---- 재검수 3 반영 (review-3.md K4 · K5 · 고치면 좋음)
    static void Review3()
    {
        var w = Walk(0, 50, 30, key: "dig:0,50"); w.OthersWalls = 1; w.OthersAt = "(0,40)"; w.OthersCanClose = true; w.OthersObj = 1234;
        MoveRunFacts H(float t, float x, float y, bool open, int blocks, string running = "dig:0,50") { var g = G(t, x, y, GoalKind.Home, 0f, 52f, running: running); g.OthersOpen = open; g.OthersBlocks = blocks; return g; }
        var dc = Ctl("continue", "dig:0,50", true);
        // K4 (탐침 E3): the placing fails — not started again at the speed of the looks; within RecloseWaitSeconds: left open,
        // said upward, back to the destination walk
        var st = new MoveRunState(401);
        st.Decide(L(w), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        st.Decide(L(dc), H(3f, 0f, 39f, true, 1), P);
        var p1 = st.Decide(L(Ctl("wait")), H(4f, 0f, 43f, true, 1, ""), P);
        st.NoteEnd("placeback:0,40", 1, "설 칸이 없음", 5f, P);
        int again = 0; MoveRunPick last = null; bool said = false;
        for (float t = 6f; t <= 16f; t += 2f) { last = st.Decide(L(Walk(0, 50, 9, key: "dig:0,50"), Ctl("wait")), H(t, 0f, 43f, true, 1, ""), P); if (last.PlaceBack) again++; said |= last.Replan && last.ReplanReason.Contains("남이 지은 벽 (0,40)를 열어 둔 채"); }
        var after = st.Decide(L(Walk(0, 50, 9, key: "dig:0,50"), Ctl("wait")), H(140f, 0f, 43f, true, 1, ""), P);
        Program.Check(p1.PlaceBack && again == 0 && said && !st.OthersOn && after.Rule == "M-목적지로",
            $"MVG 재검수 3 K4 (탐침 E3): a failed placing is not started again within its leave-out; RecloseWaitSeconds from the pass it is left open and said upward, then on to the destination: again {again}, said {said}, {after.Rule}");
        // K5: a home walk to a host base with its door shut (the planner reads a host door as a blocked cell): the stand is right
        // inside the wall — the walk arrives at once; the step's end is held and the same block goes back first
        var sk = new MoveRunState(402);
        var wi = Walk(0, 42, 4, key: "dig:0,42"); wi.OthersWalls = 1; wi.OthersAt = "(0,40)"; wi.OthersCanClose = true; wi.OthersObj = 1234;
        var k1 = sk.Decide(L(wi, Ctl("wait")), G(0f, 0f, 37f, GoalKind.Home, 0f, 42f), P);
        bool hold0 = sk.ArrivalHold(2f, true, P);   // the walk is done at the stand (0,42), the wall at (0,40) open
        bool pastNow = sk.OthersPast(0f, 42f, true, 0f, 42f, P);
        var k2 = sk.Decide(L(Ctl("wait")), H(2.1f, 0f, 42f, true, 1, ""), P);
        bool holdLate = sk.ArrivalHold(2f + P.ArriveHoldSeconds + 1f, true, P), holdClosed = sk.ArrivalHold(3f, false, P);
        Program.Check(k1.Rule == "M-남의벽지나다시막음" && hold0 && pastNow && k2.PlaceBack && k2.PlaceY == 40 && !holdLate && !holdClosed,
            $"MVG 재검수 3 K5: the stand right inside a host wall (door shut) — at the arrival the step's end is held (at most {P.ArriveHoldSeconds:F0} s), the frame sees 'past', the block goes back before the step ends: {k1.Rule}, hold {hold0}, past {pastNow}, {k2.Rule}");
        // 고치면 좋음: a way round someone else's wall too long (AvoidWayOk) — the break-through test, with the reason
        var lw = Walk(0, 50, 30, key: "dig:0,50"); lw.OthersWalls = 1; lw.OthersAt = "(0,40)"; lw.OthersCanClose = true; lw.OthersObj = 1234; lw.OthersRoundLong = 260;
        var pl = new MoveRunState(403).Decide(L(lw, Ctl("wait")), G(0f, 0f, 0f, GoalKind.Home, 0f, 52f), P);
        Program.Check(pl.Rule == "M-남의벽지나다시막음" && pl.Why.Contains("그 벽을 피하는 길은 260칸으로 너무 멂"), "MVG 재검수 3 고치면 좋음: the way round too long is taken as none — broken through and closed again, said so: " + pl.Why);
        // wiring
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), gf = NoProgressTests.Src("AIGoalFeatures.cs");
        Program.Check(gf.Contains("case GoalFeature.Base: { bool d = AIBase.GoalDone(server, player, out note); return AIBrain.MoveScriptArrivalHolds(server, player, d, ref note); }")
            && gf.Contains("case GoalFeature.Place: { bool d = AIPlaceGoal.GoalDone(server, player, out note); return AIBrain.MoveScriptArrivalHolds(server, player, d, ref note); }")
            && ms.Contains("if (!done || !MoveScriptInCharge || Goal.kind != GoalKind.Goto && Goal.kind != GoalKind.Home) return done;")
            && ms.Contains("if (!run.St.ArrivalHold(Time.realtimeSinceStartup, open, MoveRunParams.For(AIAgent.Cur.Id))) return done;"),
            "MVG 재검수 3 K5 wiring: a goto / home step's end is held only while the move rules are in charge and a wall it opened is open (off: done as before)");
        Program.Check(ms.Contains("run.St.OthersPast(pos.x, pos.z, hasDest, odt.x, odt.y, MoveRunParams.For(AIAgent.Cur.Id))") && ms.Contains("_needReason = \"이동탐험 스크립트: 남의 벽을 지나와 같은 블록 다시 놓기\";")
            && ms.Contains("if (rd.Plan != null && r.BandWalls == 0 && !AIDetonateRules.AvoidWayOk(rd.Plan.path.Count, way.path.Count)) { r.OthersRoundLong = rd.Plan.path.Count; }")   // 이동기지벽 검수 1 중2: past a base wall any length
            // 이동 공용화 검수 1 (M1): the keep rule moved to Core MoveStepRules.RoundKept (the none part the old expression's; MVC R1
            // compares the move rules' keep with the old expression on a grid) — read through MoveRoundKept
            && ms.Contains("=> rd != null && MoveStepRules.RoundKept(rd.Plan != null, now - rd.At, math.cmax(math.abs(rd.From - me)), rd.Plan != null ? rd.Plan.path.Count : 0, math.distance((float2)me, (float2)tile), planCKeep);")
            && NoProgressTests.Src(System.IO.Path.Combine("Core", "AIMoveRun.cs")).Contains(": ageSeconds <= 10f && moved <= Math.Max(6, (int)(dist / 8f));")
            && ms.Contains("if (TunnelSkill.CloseWallFor == null) TunnelSkill.CloseWallFor = MoveScriptCloseWall;"),
            "MVG 재검수 3 wiring: the frame sees the pass of someone else's wall at once; the way round within AvoidWayOk; a no-way result kept like PlanC's; the walk's hook kept on");
    }

    // ---- 호스트 문 지나가기 (사용자 결정 2026-11-15 "사용자 문도 당연히 지나갈 수 있어야지")
    static void HostDoor()
    {
        // the door step: someone else's door found open stays open; found shut it is opened, passed and closed; own doors as before
        DoorPhase Run(bool keepOpen, bool open, out DoorPassState s)
        {
            s = new DoorPassState { KeepOpen = keepOpen };
            AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -1f, open, true, 0f);
            AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, 0.7f, open, true, 0.5f);
            return s.phase;
        }
        var kOpen = Run(true, true, out var s1); var ownOpen = Run(false, true, out var s2); var kShut = Run(true, false, out var s3);
        Program.Check(kOpen == DoorPhase.Done && s1.LeftOpen && s1.facts.Contains("열려 있던 남의 문이라 그대로 둠") && s1.presses == 0 && ownOpen == DoorPhase.Close && !s2.LeftOpen && kShut != DoorPhase.Done && !s3.LeftOpen,
            $"MVG 호스트 문: a host door found open is passed and left open; an own door found open is closed after as before; a host door found shut is not left open (opened, passed, closed): {kOpen}, {ownOpen}, {kShut}");
        // the rules: a closed host base with a door — the way through the door is walked, no wall broken; without a door — the break-through test as before
        var dw = Walk(0, 45, 18, key: "dig:0,45"); dw.ViaDoor = "(0,40)";
        var pd = new MoveRunState(501).Decide(L(dw, Ctl("wait")), G(0f, 0f, 30f, GoalKind.Home, 0f, 45f), P);
        Program.Check(pd.Rule == "M-목적지로" && pd.Index == 0 && pd.Why.Contains("남의 문 (0,40)으로(열고 지나가 원래 닫혀 있었으면 닫음)") && !pd.Why.Contains("부수"),
            $"MVG 호스트 문: home to a host base whose door is shut — the way through the door, no wall broken: {pd.Rule} '{pd.Why}'");
        var nw = Walk(0, 45, 18, key: "dig:0,45"); nw.OthersWalls = 1; nw.OthersAt = "(0,40)"; nw.OthersCanClose = true; nw.OthersObj = 1234;
        var pn = new MoveRunState(502).Decide(L(nw, Ctl("wait")), G(0f, 0f, 30f, GoalKind.Home, 0f, 45f), P);
        Program.Check(pn.Rule == "M-남의벽지나다시막음", "MVG 호스트 문: a host base with no door — the break-through test as before: " + pn.Rule);
        // MOVE-FORK blocked: the door way is a cause and an option
        var log = new MoveForkLog();
        var frows = new List<MoveForkRow> { new MoveForkRow { Index = 0, Value = "c1", Kind = "dig", Key = "dig:0,45", Text = "기지로 가기 — 아는 길 18칸, 부술 벽 0개", Dest = true, ViaDoor = "(0,40)" }, new MoveForkRow { Index = 1, Value = "c2", Kind = "request_plan", Key = "request_plan", Text = "알림" } };
        var bf = log.Moments(frows, new MoveForkLook { Step = "home", Now = 1f, ReqId = 3, DestStep = true }, new MoveForkFacts(), 1).Find(x => x.Kind == "blocked");
        if (bf != null) log.Pick(3, 0, false, "dig", "dig:0,45", "M-목적지로", "script");
        Program.Check(bf != null && bf.Cause == "door-way" && bf.Line.Contains("5:문으로 — c1 [dig dig:0,45]") && bf.Line.Contains("picked=5"),
            "MVG 호스트 문: MOVE-FORK blocked has the door way (cause door-way, option 5 문으로): " + (bf?.Line ?? "none"));
        // wiring: the new judgement at the five places only; the enemy reach and the owed close keep the old one; off = as before
        string pl = NoProgressTests.Src("AIEdge.Place.cs"), tn = NoProgressTests.Src("AITunnel.cs"), nv = NoProgressTests.Src("AINavigator.cs"), tv = NoProgressTests.Src("AITravel.cs"),
            rc = NoProgressTests.Src("AIEdge.Reach.cs"), gd = NoProgressTests.Src("AIEdge.Guard.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs");
        Program.Check(pl.Contains("public static bool PassDoorTile(int2 t) => IsWalkDoorTile(t) || TeamDoorTile(t) || ExtraWalkDoor != null && ExtraWalkDoor(t);") && pl.Contains("public static bool IsWalkDoorTile(int2 t) => S.doors.ContainsKey(t) || IsMyDoorTile(t);")
            && tn.Contains("f.WalkDoor = AIEdge.PassDoorTile(t);") && Regex.Matches(nv, @"AIEdge\.PassDoorTile\(").Count == 5 /* 이동 문 고침 M1 + review-1 R2: +1, the doors taken once for the door searches (TakeDoorsNow; MDF1) */ && tv.Contains("(!objects.Contains(p) || AIEdge.IsWalkDoorTile(p))") && !tv.Contains("PassDoorTile")
            && ReachEnemyDoorsClosed(rc) && rc.Contains("IsWalkDoorTile(t)") && !gd.Contains("PassDoorTile") && gd.Contains("if (IsWalkDoorTile(t) && math.all(StandTile(server, pos) == t))"),
            "MVG 호스트 문 wiring: the planner and the walk (four places) read the new judgement — not the stored travel map (재검수 4 K6); the enemy reach and the owed close keep IsWalkDoorTile (a host door still stops enemies)");
        // 호스트 문 모든 걸음 (HostDoorEveryWalk below): no rules gate any more — every walk, a door this character saw
        Program.Check(ms.Contains("private static bool MoveScriptHostDoor(int2 t) => _hostDoors.Pass(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true, t);")
            && !ms.Contains("HostDoorRulesInCharge =>")
            && ms.Contains("if (!_hostDoors.LookDue(AIAgent.Cur.Id, now)) return;") && nv.Contains("if (!AIEdge.IsWalkDoorTile(t)) _doorStep.KeepOpen = true;")
            && ms.Contains("foreach (var kv in doors) if (!AIEdge.IsWalkDoorTile(kv.Key) && !AIEdge.TeamDoorTile(kv.Key) && AIVision.CanSee(pos, (float2)kv.Key) && _hostDoors.Note(id, world, kv.Key))"),
            "MVG 호스트 문 wiring: a host door is passable in every walk (no rules gate), only one this character saw; the walk leaves a host door open when it was found open");
    }

    // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 B): AIEdge.Reach.cs reads PassDoorTile once — for the AI's own reach cell (DoorCell
    // aiPasses: a closed door the AI's walk passes is OwnDoor, the AI opens it); every enemy way of the reach map (open, maybe,
    // fly, flyKnown, near) and the memory layer keep a closed door — OwnDoor or ShutDoor — closed (a host door still stops enemies)
    internal static bool ReachEnemyDoorsClosed(string rc)
    {
        string bg = NoProgressTests.Src("Core/AIBaseGuard.cs");
        return Regex.Matches(rc, "PassDoorTile").Count == 1 && rc.Contains("IsWalkDoorTile(t)")
            && rc.Contains("var dc = AIBaseGuard.DoorCell(inView, doorThere, doorThere && AIDoorPass.IsOpen(dv.variation), own, S.edgeSeen.Last(t.x, t.y), !own && doorThere && PassDoorTile(t));")
            && bg.Contains("m.open = Bfs(g, from, c => c == GuardCell.Open, null, out _);")
            && bg.Contains("m.maybe = Spread(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown, noBorder);")
            && bg.Contains("m.fly = Spread(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low, noBorder);")
            && bg.Contains("m.flyKnown = Bfs(g, from, c => c == GuardCell.Open || c == GuardCell.Low, null, out _);")
            && bg.Contains("m.near = Bfs(g, from, c => c == GuardCell.Open || c == GuardCell.Unknown || c == GuardCell.Low, null, out _);")
            && bg.Contains("if (g.cell[i] == GuardCell.OwnDoor || g.cell[i] == GuardCell.ShutDoor) continue;");
    }

    // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 "B로. 있는 문을 못 지나가는게 말이 안 돼. 언제든 상호작용 가능하도록"): a host door
    // this character saw is passed by every walk — follow, farm, craft, no goal, a fight — not only by the move / gather walks
    static void HostDoorEveryWalk()
    {
        var door = new Unity.Mathematics.int2(-18, 5); const string W = "W1";
        var book = new HostDoorBook(); book.Note("a", W, door);
        // 1 (검수 1 하3: the old check called a goal-free function once per goal and fixed nothing) — the whole chain the walk asks
        // (AIEdge.PassDoorTile → ExtraWalkDoor = MoveScriptHostDoor → HostDoorBook.Pass with inCharge true) reads no goal, no rules
        // switch, no fight / list / test state: the seen gate (-18,5) passes, an unseen door (3,3) does not, and nothing else decides
        string pl0 = NoProgressTests.Src("AIEdge.Place.cs"), ms0 = NoProgressTests.Src("AIBrain.MoveScript.cs");
        var chain = Regex.Match(pl0, @"public static bool PassDoorTile\(int2 t\) => [^\n]*").Value + Regex.Match(ms0, @"private static bool MoveScriptHostDoor\(int2 t\) => [^\n;]*").Value
            + Regex.Match(ms0, @"private static IEnumerable<int2> MoveScriptHostDoorTiles\(\) => [^\n;]*").Value + Regex.Match(ms0, @"private static bool MoveCloseHook\(\) [^\n]*").Value;
        bool chainFree = chain.Contains("ExtraWalkDoor(t)") && chain.Contains("_hostDoors.Pass(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true, t)") && chain.Contains("AIEdge.ExtraWalkDoor = MoveScriptHostDoor;")
            && !Regex.IsMatch(chain, @"Goal|InCharge|_inCombat|_cmOn|AIInventoryMenu|AITestControl|AITestSwitches|MoveRulesWalk");
        Program.Check(chainFree && book.Pass("a", W, true, door) && !book.Pass("a", W, true, new Unity.Mathematics.int2(3, 3)),
            "MVG 호스트 문 모든 걸음 1: the walk's door judgement (PassDoorTile → MoveScriptHostDoor → the book, inCharge true) reads no goal / rules / fight / list / test state — a follow, farm, craft or no-goal walk passes the seen gate (-18,5) as a move walk; an unseen door is not passed");
        // 2 the owed close: a host door (KeepOpen) shut, opened by this walk's door step, is owed a close — the door step is every walk's (AINavigator.DoorStep)
        var s = new DoorPassState { KeepOpen = true };
        AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -AIDoorPass.PressAim, false, true, 0f);
        bool shut = AIDoorPass.OwesClose(s, DoorKind.Manual, false);
        AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -AIDoorPass.PressAim, true, true, 1.5f);
        bool opened = AIDoorPass.OwesClose(s, DoorKind.Manual, true);
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs").Replace("\r", ""), nv = NoProgressTests.Src("AINavigator.cs").Replace("\r", ""), bd = NoProgressTests.Src("AIBody.cs").Replace("\r", ""),
            gd = NoProgressTests.Src("AIEdge.Guard.cs"), ss = NoProgressTests.Src("AIBrain.StepScript.cs"), lp = NoProgressTests.Src("AIBrain.Loop.cs");
        int ds = nv.IndexOf("private bool DoorStep("), de = ds < 0 ? -1 : nv.IndexOf("\n    }\n", ds);
        string dsb = ds < 0 || de < 0 ? "" : nv.Substring(ds, de - ds);
        Program.Check(!shut && opened && dsb.Contains("AIEdge.OweHostDoor(server, pos, _doorTile, _doorFrom);") && !Regex.IsMatch(dsb, "InCharge|Goal\\.kind|MoveRulesWalk|AITestSwitches")
            && !gd.Contains("MoveScriptInCharge") && !gd.Contains("GatherScriptInCharge") && bd.Contains("tail = AIEdge.TailStart(server, player, Current, myHp <= 0);"),
            $"MVG 호스트 문 모든 걸음 2: a host door a follow / farm / craft walk opened is owed a close as a move walk's (the door step reads no goal / rules gate; a cut walk closes it at the skill's end): shut {shut} opened {opened}");
        // 3 the look: every body frame (AIBody.Tick, before the own-door track, after the test hold), no rules gate; once more right before a walk's door tries
        int hf = ms.IndexOf("internal static void HostDoorFrame("), he = hf < 0 ? -1 : ms.IndexOf("\n    }\n", hf);
        string hfb = hf < 0 || he < 0 ? "" : ms.Substring(hf, he - hf);
        int np = nv.IndexOf("private bool NoPathRetry("), npe = np < 0 ? -1 : nv.IndexOf("bool doorNear", np);
        Program.Check(hfb.Length > 0 && !Regex.IsMatch(hfb, "InCharge|Goal\\.kind ==|MoveRulesWalk") && hfb.Contains("if (!_hostDoors.LookDue(AIAgent.Cur.Id, now)) return;")
            && bd.IndexOf("AIBrain.HostDoorFrame(server, player, now);") > bd.IndexOf("return HeldTick(server, player, now);") && bd.IndexOf("AIBrain.HostDoorFrame(server, player, now);") < bd.IndexOf("AIEdge.TrackDoor(server, player, now);")
            && Regex.Matches(ms + ss + lp + bd, @"HostDoorFrame\(server").Count == 1
            && np > 0 && npe > np && nv.Substring(np, npe - np).Contains("AIBrain.HostDoorLookNow(server, player);"),
            "MVG 호스트 문 모든 걸음 3: the host door look runs every body frame for any skill / goal (AIBody.Tick → HostDoorFrame, no rules gate) and once more at a walk's door tries (NoPathRetry → HostDoorLookNow)");
        // 4 the not-passable line: tile, item, why; once per 30 s per character and tile
        Program.Check(nv.Contains("AIPlayerSpikeMod.Log($\"nav: door ({t.x},{t.y}) {id} not passable: {why}\");") && nv.Contains("internal const float DoorNotPassableSeconds = 30f;")
            && nv.Contains("if (_doorsNow.Contains(kv.Key) || AIDoorPass.IsOpen(kv.Value.variation)) continue;")
            && nv.Contains("if (!seen && !AIDoorPass.DoorOnTheWay(math.distance(pos.xz, (float2)kv.Key), math.distance((float2)kv.Key, (float2)Target), math.distance(pos.xz, (float2)Target))) continue;")
            && AIDoorPass.DoorOnTheWay(5f, 6f, 10f) && !AIDoorPass.DoorOnTheWay(40f, 40f, 10f) && AIDoorPass.DoorLineDetour == 12f,
            "MVG 호스트 문 모든 걸음 4 (검수 1 하1): only a closed door in view or on the way (detour ≤ 12) the walk will not pass leaves 'nav: door (x,y) <ObjectID> not passable: <why>', at most once per 30 s per character and tile; open doors and doors off the way are not named");
        // 상1 (검수 1): the follow walk re-aims its running walk when the host moves (GotoSkill.Retarget → AINavigator.Retarget) — the
        // navigator keeps the door try, the doors used / passed, a running door step and the owed close; a new walk only when none runs
        string ag = NoProgressTests.Src("AIAgents.cs").Replace("\r", ""), gt = NoProgressTests.Src("AIGotoSkill.cs").Replace("\r", "");
        int rt = nv.IndexOf("public void Retarget(World server, int2 target, float now)"), rte = rt < 0 ? -1 : nv.IndexOf("\n    }\n", rt);
        string rtb = rt < 0 || rte < 0 ? "" : nv.Substring(rt, rte - rt);
        int fo = ag.IndexOf("public class FollowSkill"), foe = fo < 0 ? -1 : ag.IndexOf("public override void Cleanup", fo);
        string fob = fo < 0 || foe < 0 ? "" : ag.Substring(fo, foe - fo);
        int ri = fob.IndexOf("_child.Retarget(server, aim, now)"), ni = fob.IndexOf("_child = new GotoSkill(aim, _name);");
        // 검수 2 중A: the door state is kept only inside the 'keep' branch (a door step / a door being walked to); outside it a re-aim
        // lets the doors used / passed and the tries go (a fresh way); nothing in Retarget drops a running door step or its owed close
        int kb = rtb.IndexOf("if (!AIDoorPass.RetargetKeepsDoors(_doorStep != null, _doorsPassable))"), ke = kb < 0 ? -1 : rtb.IndexOf("}", kb);
        string keepB = kb < 0 || ke < 0 ? "" : rtb.Substring(kb, ke - kb), outB = kb < 0 || ke < 0 ? rtb : rtb.Remove(kb, ke - kb);
        Program.Check(rtb.Length > 0 && keepB.Contains("_doorsUsed.Clear(); _doorsPassed = 0; _wayDoorTried = false; _shortHopTried = false; _knownOnly = false;") && keepB.Contains("_knownPathStale = true;")
            && !Regex.IsMatch(rtb, @"_doorStep = null|_hostOwed = false|_doorsPassable = false|_segGoal = null|Dispose\(")
            && !Regex.IsMatch(outB, @"_doorsUsed\.Clear|_doorsPassed = 0|_wayDoorTried = false")
            && rtb.Contains("if (_doorStep == null) _path = null;") && nv.Contains("if (_knownPathStale) { _knownPathStale = false;")
            && gt.Contains("_nav.Retarget(server, target, now);") && gt.Contains("public bool Retarget(World server, int2 target, float now)")
            && ri > 0 && ni > ri && fob.Contains("if (running && _child.Retarget(server, aim, now)) { _childTarget = aim; _aimFrom = t; }")
            && Regex.Matches(fob, @"new GotoSkill\(").Count == 1 && !Regex.IsMatch(fob.Substring(0, ri), @"_child\.Cleanup\(server\); } catch \{ \} }\r?\n\s*var aim"),
            "MVG 호스트 문 모든 걸음 상1 (검수 1, 2 중A): a host moving ≥2 tiles re-aims the follow walk (Retarget) — a running door step / a door being walked to and the owed close survive; otherwise the doors used and the tries start fresh for the new target");
        // 검수 2 중A simulation: out through gate G, the host comes back in through G — after the re-aim (no door step, no door walked to)
        // G is a door the next try may take again; while the AI is in G's door step the re-aim keeps G used (no back-and-forth inside one way)
        var usedSim = new HashSet<(int x, int y)> { (-18, 5) }; int passedSim = 1;
        bool keepMid = AIDoorPass.RetargetKeepsDoors(true, false) && AIDoorPass.RetargetKeepsDoors(false, true);
        if (!AIDoorPass.RetargetKeepsDoors(false, false)) { usedSim.Clear(); passedSim = 0; }
        var gBack = AIPlaces.NearDoor((-18, 7), (-18, 2), new List<(int x, int y)>(), usedSim.Contains((-18, 5)) ? new List<(int x, int y)>() : new List<(int x, int y)> { (-18, 5) }, out var gNd);
        var stepBack = AIDoorPass.NoPathNext(gBack, false, !AIDoorPass.MoreDoors(passedSim), true, false, false, true, false);
        Program.Check(keepMid && gBack && gNd == (-18, 5) && stepBack == AIDoorPass.NoPathStep.OwnDoor,
            $"MVG 호스트 문 모든 걸음 중A (검수 2): the host goes out and back in through the same gate — after the re-aim the gate is tried again (near door {gBack} {gNd}, next {stepBack}), not '길 없음(문 1개를 지난 뒤에도…)'; kept while in its door step / walking to it ({keepMid})");
        // 검수 2 중C: the host standing in a door tile (not known walkable) — the running follow walk is not replaced (no start failure), re-aimed next tick
        Program.Check(fob.Contains("else if (running) { }") && fob.IndexOf("else if (running) { }") > fob.IndexOf("if (running && _child.Retarget(server, aim, now))") && fob.IndexOf("else if (running) { }") < ni
            && gt.Contains("if (!AITravel.KnownWalkable(target)) return false;"),
            "MVG 호스트 문 모든 걸음 중C (검수 2): a host tile not known walkable (it stands in the gate) keeps the running follow walk and its aim — no '걷기 시작 실패' at the gate");
        // 검수 2 중B: an owed host door still open after a skill's end is kept within 8 tiles (the close option keeps coming), dropped with a left-open line beyond or when down
        bool k3 = AIBaseGuard.HostOweKept(false, 3f), k8 = AIBaseGuard.HostOweKept(false, 8f), k9 = AIBaseGuard.HostOweKept(false, 9f), kd = AIBaseGuard.HostOweKept(true, 1f);
        int tsb = gd.IndexOf("public static bool TailStart("), tse = tsb < 0 ? -1 : gd.IndexOf("// review S1:", tsb);
        string tsbB = tsb < 0 || tse < 0 ? "" : gd.Substring(tsb, tse - tsb);
        int ohb = gd.IndexOf("public static void OweHostDoor("), ohe = ohb < 0 ? -1 : gd.IndexOf("s.owe.door = (t.x, t.y); s.owe.host = true;", ohb);
        string ohB = ohb < 0 || ohe < 0 ? "" : gd.Substring(ohb, ohe - ohb);
        Program.Check(k3 && k8 && !k9 && !kd && AIBaseGuard.HostOweKeepTiles == 8f
            && tsbB.Contains("if (AIBaseGuard.HostOweKept(down, hd)) AIPlayerSpikeMod.Log(") && tsbB.Contains("else { HostDoorLeftOpen(server, d, down ? \"쓰러짐\" : $\"끊긴 뒤 문에서 {hd:F1}칸 떨어짐\"); s.owe.door = null; s.owe.host = false; }")
            && ohB.Contains("HostDoorLeftOpen(server, s.owe.door.Value, $\"다른 남의 문 ({t.x},{t.y})을 지나며 닫기 빚이 바뀜\");") && ohB.Contains("AIDoorPass.IsOpen(pv.variation)"),
            $"MVG 호스트 문 모든 걸음 중B (검수 2): a host door left open at a skill's end is still owed within 8 tiles (3 {k3}, 8 {k8}) — dropped with the left-open line at 9 ({!k9}) or when down ({!kd}); a new host door's owe over an old one still open says the old one left open");
        // 중2 (검수 1): doors in a row — past one door the next try may take the next door (OwnDoor / way door again), up to MaxDoorsPerWalk
        AIDoorPass.NoPathStep Next(int passed) => AIDoorPass.NoPathNext(true, false, !AIDoorPass.MoreDoors(passed), true, false, false, true, false);
        bool way1 = AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, !AIDoorPass.MoreDoors(1), false), way3 = AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, !AIDoorPass.MoreDoors(3), false);
        Program.Check(Next(0) == AIDoorPass.NoPathStep.OwnDoor && Next(1) == AIDoorPass.NoPathStep.OwnDoor && Next(2) == AIDoorPass.NoPathStep.OwnDoor && Next(3) == AIDoorPass.NoPathStep.FailAfterDoor
            && way1 && !way3 && AIDoorPass.MaxDoorsPerWalk == 3
            && nv.Contains("_doorsUsed.Add(_doorTile); _doorsPassed++; _wayDoorTried = false; _walkBudget += AIDoorPass.DoorStepBudget;")
            && nv.Contains("bool doorNear = !_doorsPassable && !DoorsCapped && OwnDoorToward(at, Target, out viaDoor);") && !nv.Contains("_passedDoor"),
            $"MVG 호스트 문 모든 걸음 중2 (검수 1): the yard gate then the house door — after one door the next door is tried (own door {Next(1)}, way door {way1}); the third door too ({Next(2)}); past three the walk ends ({Next(3)})");
        // 중1 (검수 1): a host door this AI opened and still owes (a walk cut by a new choice) is offered a close like an own door
        string cd = NoProgressTests.Src("AIBrain.Candidates.cs");
        int dc = gd.IndexOf("public static List<AICandidate> DoorCloseCandidates("), dce = dc < 0 ? -1 : gd.IndexOf("\n    }\n", dc);
        string dcb = dc < 0 || dce < 0 ? "" : gd.Substring(dc, dce - dc).Replace("\r", "");
        Program.Check(dcb.Contains("if (!s.planSet && s.myDoors.Count == 0 && !HostDoorOwed) return res;") && dcb.Contains("if (hostOwed.HasValue && !all.Contains(hostOwed.Value)) all.Add(hostOwed.Value);")
            && dcb.Contains("남의 문(내가 열고 지나감), ") && gd.Contains("public static bool HostDoorOwed { get { var o = S.owe; return o.host && o.door.HasValue; } }")
            && cd.Contains("if (AIEdge.PlanActive || AIEdge.HasMyDoors || AIEdge.HostDoorOwed) { try { lDoor = AIEdge.DoorCloseCandidates(server, o); }"),
            "MVG 호스트 문 모든 걸음 중1 (검수 1): an owed host door (opened by a walk cut before its close) is offered '문 닫기' at the next decisions (within 8 tiles, open), as an own door");
        // 하2 (검수 1): the reach words name someone else's door "문", not "내 문"
        var rOther = new EnemyReach { kind = ReachKind.Door, steps = 4, door = (3, 3), doorOther = true }; var rOwn = new EnemyReach { kind = ReachKind.Door, steps = 4, door = (3, 3) };
        string tOther = AIBaseGuard.OwnReachText(-1, rOther, 9f), tOwn = AIBaseGuard.OwnReachText(-1, rOwn, 9f);
        Program.Check(tOther == "내가 갈 아는 길 4칸(문 (3,3) 지나서)." && tOwn == "내가 갈 아는 길 4칸(내 문 (3,3) 지나서).",
            $"MVG 호스트 문 모든 걸음 하2 (검수 1): someone else's door on the AI's way is '문 (x,y)', its own '내 문 (x,y)': '{tOther}' / '{tOwn}'");
        // 5 the AI's own reach (AIBaseGuard): a closed door the AI's walk passes is OwnDoor (the AI opens it); one it does not pass ShutDoor; enemies keep both closed
        bool own = AIBaseGuard.DoorCell(true, true, false, false, null, true) == GuardCell.OwnDoor, shutOther = AIBaseGuard.DoorCell(true, true, false, false) == GuardCell.ShutDoor,
            openOther = AIBaseGuard.DoorCell(true, true, true, false, null, true) == GuardCell.Open, gone = AIBaseGuard.DoorCell(false, false, false, false, null, true) == null;
        // a closed corridor (x=3, y 1..5, walls all round, nothing at the window border) with a host gate across it at (3,3)
        var g = GuardGrid.Make(0, 0, 7, GuardCell.Closed);
        for (int y = 1; y <= 5; y++) g.cell[g.Idx(3, y)] = GuardCell.Open;
        g.cell[g.Idx(3, 3)] = AIBaseGuard.DoorCell(true, true, false, false, null, true).Value;
        g.otherDoor = new bool[g.cell.Length]; g.otherDoor[g.Idx(3, 3)] = true;   // 검수 1 하2: the game side marks it someone else's
        var m = AIBaseGuard.Reach(g, (3, 2));
        var far = AIBaseGuard.ReachOf(m, (3, 4));
        g.cell[g.Idx(3, 3)] = AIBaseGuard.DoorCell(true, true, false, false).Value;   // the same door before (not passed): ShutDoor
        var farOld = AIBaseGuard.ReachOf(AIBaseGuard.Reach(g, (3, 2)), (3, 4));
        Program.Check(own && shutOther && openOther && gone && far.kind == ReachKind.Door && far.door == (3, 3) && far.doorOther && !far.walks && !far.comes
            && farOld.kind != ReachKind.Door && farOld.walks == far.walks && farOld.comes == far.comes && farOld.otherDoor && !far.otherDoor,
            $"MVG 호스트 문 모든 걸음 5: the AI reaches past a closed host door it passes (Door via (3,3)); a walker enemy beyond does not come through it (as before), and the close note no longer says someone else's door: kind {far.kind} via {far.door} walks {far.walks} comes {far.comes} other {far.otherDoor}; before: kind {farOld.kind} walks {farOld.walks} comes {farOld.comes} other {farOld.otherDoor}");
        Program.Check(ReachEnemyDoorsClosed(NoProgressTests.Src("AIEdge.Reach.cs")),
            "MVG 호스트 문 모든 걸음 6: AIEdge.Reach reads PassDoorTile only for the AI's door cell; every enemy way keeps OwnDoor / ShutDoor closed (enemy logic unchanged)");
    }

    // ---- 재검수 4 반영 (review-4.md K6 + 고치면 좋음 1)
    static void Review4()
    {
        string tv = NoProgressTests.Src("AITravel.cs"), nv = NoProgressTests.Src("AINavigator.cs"), tn = NoProgressTests.Src("AITunnel.cs"), gd = NoProgressTests.Src("AIEdge.Guard.cs"), bg = NoProgressTests.Src("Core/AIBaseGuard.cs");
        // K6: the stored travel map is written as before 13474533 — only own doors walkable (the observe line, nothing else reads the hook there)
        Program.Check(tv.Contains("                bool walk = cell.Walkable && (!objects.Contains(p) || AIEdge.IsWalkDoorTile(p));") && !tv.Contains("PassDoorTile") && !tv.Contains("ExtraWalkDoor")
            && tv.Contains("if (!s.Map.TryGetValue(key, out bool old) || old != walk) { s.Map[key] = walk; s.Grid.Set(key, walk);"),
            "MVG 재검수 4 K6 (off = as before): the stored travel map writes a door walkable only when it is this character's own (the line of before 13474533) — a host door the move rules pass is never stored as walkable");
        // … and the widening is at the reading places only: the walk's allowed cells (host doors only, not own ones: those are read as before) and the planner's out-of-view cells
        Program.Check(nv.Contains("Func<int2, bool> allowed = n => (AITravel.KnownWalkable(n) || _doorsPassable && AIEdge.PassDoorTile(n) && !AIEdge.IsWalkDoorTile(n)) && (!_knownOnly || KnownAtStart(n))")
            && tn.Contains("if (!f.Seen && AIEdge.PassDoorTile(t) && !AIEdge.IsWalkDoorTile(t)) { f.WalkDoor = true; f.Blocked = blocked.Contains(t); f.Cost = AITunnelSearch.DoorTileCost(false, f.Blocked, false); return f; }") && tn.Contains("if (!f.Seen && f.Mapped != AITravel.MapWalk)"),
            "MVG 재검수 4 K6: the host door is let through where it is read — the walk's allowed cells and the planner's out-of-view cell (both false with the hook off: as before)");
        // 커밋 5 실기 ⑤ (2026-11-15: 'plan/walk mismatch at (53,49): planned open, not observed walkable' at the host door — the walk
        // step's check read the saved map only): the tunnel walk's step check takes a host door the move rules let through, as the
        // navigator's allowed cells do (false with the hook off: as before)
        Program.Check(tn.Contains("while (i < last && (AITravel.KnownWalkable(path[i + 1]) || AIEdge.PassDoorTile(path[i + 1]) && !AIEdge.IsWalkDoorTile(path[i + 1]))) i++;"),
            "MVG 실기 ⑤: the tunnel walk's WalkableUpTo takes a host door the move rules let through (the plan/walk mismatch at the host door)");
        // 고치면 좋음 1 (사용자: 기지 안전): a host door the walk opened is owed a close like an own door; cut (a fight) it is closed at the
        // skill's end; not closable — one left-open line and an event upward. The enemy reach is not changed
        // (호스트문채집 검수 1 H1: the owed close is AIDoorPass.OwesClose asked after Step — HostDoorOwed below runs it)
        Program.Check(nv.Contains("if (!_hostOwed && AIDoorPass.OwesClose(_doorStep, d2.kind, openNow)) { _hostOwed = true; AIEdge.OweHostDoor(server, pos, _doorTile, _doorFrom); }")
            && gd.Contains("if (!s.planSet && s.myDoors.Count == 0 && !s.owe.host) { s.owe.door = null; return; }") && gd.Contains("if (!s.owe.door.HasValue) s.owe.host = false;")
            && gd.Contains("HostDoorLeftOpen(server, d, down ? \"쓰러짐\" :") && gd.Contains("HostDoorLeftOpen(server, d, \"닫기 실패: \" + s.owe.st.fail);")
            && gd.Contains("AIPlanner.AddEvent($\"남의 문 ({d.x},{d.y})를 열어 둔 채 남김({why})\");") && bg.Contains("public bool host;"),
            "MVG 재검수 4 고치면 좋음 1: a host door the walk opened (shut before) is owed a close — after a cut too (the skill's end); not closable: a left-open line and an event upward");
        var o = new DoorOwe();
        AIBaseGuard.NoteDoorState(o, true, true);
        Program.Check(!o.host && !o.door.HasValue && NoProgressTests.Src("AIEdge.Reach.cs").Contains("IsWalkDoorTile(t)") && ReachEnemyDoorsClosed(NoProgressTests.Src("AIEdge.Reach.cs")),
            "MVG 재검수 4: nothing owed by default (no host flag), the enemy reach still reads IsWalkDoorTile only (a host door stops enemies)");
        // 검수 5: an own door written over a host door's owed close clears the host mark, and the host door so dropped (still open) is said left open
        string gd1 = gd.Replace("\r", "");
        Program.Check(gd1.Contains("            AIBaseGuard.NoteDoorTile(s.owe, (t.x, t.y), true, s.offDoorSet ? (s.offDoor.x, s.offDoor.y) : ((int, int)?)null);\n            s.owe.host = false;")
            && gd1.Contains("HostDoorLeftOpen(server, s.owe.door.Value, $\"자기 문 ({t.x},{t.y})을 지나며 닫기 빚이 바뀜\");"),
            "MVG 검수 5: an own door owed over a host door's close is not a host door (no false host left-open), and the host door dropped so, still open, is said left open first");
    }

    // 사용자 결정 2026-11-15 "1. 고치자" (커밋 5 실기 ⑥b·⑤: on open ground the walk toward the destination always found an outlet and
    // the body went 48~66 tiles away, the fact late or never): the fence nearest + DriftTiles and the fact once per crossing
    static void Drift()
    {
        var off = new MoveRunParams { DriftTiles = 0f };
        // look 1: body (50,0), destination (60,0) — nearest 10. The away exit (new ground (30,0), 30 from the destination) scores
        // better (5 + 30 < 40 + 5) but lies past 10 + 16: not picked; with DriftTiles 0 it is (as before)
        MoveRunRow farA() => Exit(48, 0, 5, 30, 0); MoveRunRow nearA() => Exit(52, 0, 40, 55, 0);
        var st = new MoveRunState(91);
        var r0 = L(farA(), nearA(), Ctl("wait"));
        var p0 = st.Decide(r0, G(0f, 50f, 0f, seen: 100), P);
        var p0off = new MoveRunState(91).Decide(L(farA(), nearA(), Ctl("wait")), G(0f, 50f, 0f, seen: 100), off);
        Program.Check(p0.Index == 1 && p0.Rule == "M-목적지쪽탐험" && p0.Why.Contains("목적지에서 멀어지는 선택지 1개 뺌: 가장 가까웠던 10칸 + 상한 16칸 밖") && st.NearLine == 10f && !p0.Replan
            && p0off.Index == 0 && !p0off.Why.Contains("멀어지는"),
            $"MVG 헤맴 상한 1: an exploration row past nearest + DriftTiles is not picked (DriftTiles 0: as before): {K(r0, p0)} '{p0.Why}' / off {p0off.Index}");
        // the body goes away anyway (a fight, a way round), new cells coming at every look: within +16 nothing is said …
        var p1 = st.Decide(L(Exit(33, 0, 3, 20, 0), Exit(35, 0, 3, 45, 0), Ctl("wait")), G(10f, 34f, 0f, seen: 110), P);
        Program.Check(!p1.Replan && !st.DriftOn && p1.Index == 1, $"MVG 헤맴 상한 2: 26 from the destination (nearest 10 + 16) is not past the fence yet; the row toward it is picked: {p1.Index} replan {p1.Replan}");
        // … past it (28 > 26) the fact goes upward once, and the row back toward the destination is still picked (the farther one is not)
        var r2 = L(Exit(31, 0, 3, 15, 0), Exit(33, 0, 3, 40, 0), Ctl("wait"));
        var p2 = st.Decide(r2, G(20f, 32f, 0f, seen: 120), P);
        Program.Check(p2.Replan && st.DriftOn && st.DriftSays == 1 && p2.ReplanReason.StartsWith("가기: 시험 장소에서 멀어짐 — 가장 가까웠던 10칸에서 지금 28칸(상한 +16). 목적지 쪽 탐험 ", StringComparison.Ordinal)
            && p2.Index == 1 && p2.Rule == "M-목적지쪽탐험",
            $"MVG 헤맴 상한 3: past nearest + 16 — said upward once as the fact, the row back toward the destination picked: {K(r2, p2)} '{p2.ReplanReason}'");
        // still past it after the gap (ReplanGapSeconds): not said again
        var p3 = st.Decide(L(Exit(30, 0, 3, 14, 0), Exit(32, 0, 3, 40, 0), Ctl("wait")), G(20f + P.ReplanGapSeconds + 1f, 31f, 0f, seen: 130), P);
        Program.Check(!p3.Replan && st.DriftOn && st.DriftSays == 1 && p3.Index == 1, $"MVG 헤맴 상한 4: one fact per crossing — still past the fence after the gap, nothing more upward: replan {p3.Replan} says {st.DriftSays}");
        // only rows past the fence: the existing 'nothing to pick' — said upward with the fence in the facts
        var st5 = new MoveRunState(95);
        st5.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10 (nothing to pick: said)
        var p5 = st5.Decide(L(Exit(47, 0, 3, 20, 0), Ctl("wait")), G(1f + P.ReplanGapSeconds, 48f, 0f, seen: 101), P);
        Program.Check(p5.Nothing && p5.Replan && p5.ReplanReason.StartsWith("가기: 시험 장소까지 아는 길 없음", StringComparison.Ordinal) && p5.ReplanReason.Contains("목적지에서 멀어지는 탐험 선택지 1개는 고르지 않음(목적지에서 가장 가까웠던 10칸 + 상한 16칸 밖)") && p5.Rule == "M-기다림",
            $"MVG 헤맴 상한 5: every exploration row past the fence — the existing 'nothing to pick' (said upward, the fence in its facts): {p5.Rule} '{p5.ReplanReason}'");
        // back within nearest + 16 - ArriveGainTiles the crossing is over: away again after the gap — a second fact
        st.Decide(L(Exit(43, 0, 3, 50, 0), Ctl("wait")), G(200f, 42f, 0f, seen: 140), P);
        Program.Check(!st.DriftOn, "MVG 헤맴 상한 6: back within nearest + 16 - 2 the crossing is over");
        var p7 = st.Decide(L(Exit(31, 0, 3, 40, 0), Ctl("wait")), G(20f + 2f * P.ReplanGapSeconds + 2f, 30f, 0f, seen: 150), P);
        Program.Check(p7.Replan && st.DriftSays == 2 && p7.ReplanReason.Contains("가장 가까웠던 10칸에서 지금 30칸"), $"MVG 헤맴 상한 7: a new crossing is said again: says {st.DriftSays} '{p7.ReplanReason}'");
        // a running exploration of the script whose new ground lies past the fence (the nearest came closer) is let go — the run stops
        var st8 = new MoveRunState(98);
        var ex8 = Exit(38, 0, 3, 25, 0);
        var p8 = st8.Decide(L(ex8, Ctl("wait")), G(0f, 40f, 0f, seen: 100), P);   // nearest 20: (25,0) is 35 ≤ 36
        Program.Check(p8.Index == 0 && st8.CommitKey == ex8.ExKey, $"MVG 헤맴 상한 8a: the exit is taken: {p8.Rule} {st8.CommitKey}");
        var p8b = st8.Decide(L(Ctl("continue", ex8.Key), Ctl("stop_action")), G(5f, 48f, 0f, running: ex8.Key, seen: 110), P);   // nearest 12: 35 > 28
        Program.Check(p8b.Rule == "M-탐색멈춤" && p8b.Why.Contains("목적지에서 멀어짐: 가던 탐험 'exit:38,0'의 목표(25,0)가 목적지에서 35칸(가장 가까웠던 12칸 + 상한 16) — 놓고 다시 고름") && st8.CommitKey == "",
            $"MVG 헤맴 상한 8: a running exploration toward ground past the fence is let go (the run stops): {p8b.Rule} '{p8b.Why}'");
        // the exploration step (no destination) is not fenced: the same rows, the same pick and words with or without DriftTiles
        MoveRunFacts E(float t, float x, int seen) => new MoveRunFacts { Step = GoalKind.Explore, Now = t, X = x, Hp = 100, MaxHp = 100, SeenCells = seen, HasDest = true, DestX = 60f };
        var sa = new MoveRunState(99); var sb = new MoveRunState(99);
        bool same = true; string diff = "";
        for (int i = 0; i < 4; i++)
        {
            var ra = L(Exit(48 - 4 * i, 0, 5, 30 - 4 * i, 0), Exit(52, 0, 40, 55, 0), Ctl("wait"));
            var rb = L(Exit(48 - 4 * i, 0, 5, 30 - 4 * i, 0), Exit(52, 0, 40, 55, 0), Ctl("wait"));
            var a = sa.Decide(ra, E(10f * i, 50f - 6f * i, 100 + i), P); var b = sb.Decide(rb, E(10f * i, 50f - 6f * i, 100 + i), off);
            if (a.Index != b.Index || a.Rule != b.Rule || a.Why != b.Why || a.Replan != b.Replan) { same = false; diff = $"{i}: {a.Rule} '{a.Why}' / {b.Rule} '{b.Why}'"; }
        }
        Program.Check(same && sa.DriftSays == 0 && sa.NearLine < 0f, "MVG 헤맴 상한 9 (off = as before): the exploration step has no fence and no fact — the same picks with DriftTiles 0: " + diff);
        // a destination step with no destination known (HasDest false): no fence either
        var sn = new MoveRunState(100);
        var pn = sn.Decide(L(farA(), nearA(), Ctl("wait")), G(0f, 50f, 0f, seen: 100, hasDest: false), P);
        Program.Check(pn.Index == 0 && sn.NearLine < 0f, "MVG 헤맴 상한 10: no destination known — no fence: " + pn.Index);
    }

    // 헤맴 상한 검수 1 (review-1.md K1 · 고치면 좋음 1 · 2, HEAD 결정)
    static void Drift2()
    {
        var cont = Ctl("continue", "dig:58,0", true);
        // K1 (탐침 D 꼴): a 120-tile planned walk at right angles to the destination (60,0) — at t=60 the body stands at (0,48), 77
        // from it (nearest 60 + 16 = 76): past the fence on the script's walk, kept as a crossing already said
        MoveRunState Walk120(uint seed)
        {
            var s = new MoveRunState(seed);
            s.Decide(L(Walk(58, 0, 120)), G(0f, 0f, 0f), P);
            for (float t = 5f; t <= 60f; t += 5f)
            {
                var g = G(t, 0f, t * 0.8f, running: "dig:58,0"); g.WalkLeft = 120 - (int)(t * 0.8f); g.WalkWallsLeft = 0; g.WallsMined = 0;
                s.Decide(L(cont, Exit(3, 0, 25, 40, 0)), g, P);
            }
            return s;
        }
        bool Again(MoveRunState s, float t0, Action cut)
        {
            // the walk runs again from the known way, then it is cut again after the gap: nothing more upward
            bool rp = false;
            for (float t = t0; t <= t0 + 20f; t += 5f)
            {
                var g = G(t, 0f, 50f, running: "dig:58,0"); g.WalkLeft = 70 - (int)(t - t0); g.WalkWallsLeft = 0; g.WallsMined = 0;   // the plan shorter: progress (no self-recovery limit)
                rp |= s.Decide(L(cont), g, P).Replan;
            }
            cut();
            var p = s.Decide(L(Walk(58, 0, 70), Exit(-3, 50, 5, -40, 50), Ctl("wait")), G(t0 + P.ReplanGapSeconds + 30f, 0f, 50f), P);
            return !rp && !p.Replan && p.Rule == "M-목적지로";
        }
        // (a) a fight (Away) cuts the walk — the next look picks the known way again, nothing said upward; twice: nothing either
        var sa = Walk120(301);
        bool onA = sa.DriftOn;
        sa.Away();
        var pa = sa.Decide(L(Walk(58, 0, 72), Exit(-3, 48, 5, -40, 48), Ctl("wait")), G(61f, 0f, 48f), P);
        bool againA = Again(sa, 70f, () => sa.Away());
        Program.Check(onA && pa.Rule == "M-목적지로" && !pa.Replan && againA && sa.DriftSays == 0 && sa.DriftOn,
            $"MVG 헤맴 상한 검수 1 K1 (a): a walk on its plan past nearest + 16, cut by a fight — the known way picked again, no request upward; cut twice: none either: on {onA} {pa.Rule} replan {pa.Replan} again {againA} says {sa.DriftSays}");
        // (b) a cancel (NoteEnd 2) the same
        var sb = Walk120(302);
        sb.NoteEnd("dig:58,0", 2, "취소", 61f, P);
        var pb = sb.Decide(L(Walk(58, 0, 72), Ctl("wait")), G(61.5f, 0f, 48f), P);
        bool againB = Again(sb, 70f, () => sb.NoteEnd("dig:58,0", 2, "취소", 70f + P.ReplanGapSeconds + 29f, P));
        Program.Check(pb.Rule == "M-목적지로" && !pb.Replan && againB && sb.DriftSays == 0,
            $"MVG 헤맴 상한 검수 1 K1 (b): the walk cancelled — the known way again, no request upward; twice: none: {pb.Rule} replan {pb.Replan} again {againB} says {sb.DriftSays}");
        // (c) the fence stays: cut with no known way in the build, the exploration row farther than now is not picked (nothing said)
        var sc = Walk120(303);
        sc.Away();
        var rc = L(Exit(-3, 48, 5, -40, 48), Exit(3, 46, 9, 20, 40), Ctl("wait"));
        var pc = sc.Decide(rc, G(61f, 0f, 48f), P);
        Program.Check(pc.Index == 1 && pc.Rule == "M-목적지쪽탐험" && pc.Why.Contains("목적지에서 멀어지는 선택지 1개 뺌") && !pc.Replan && sc.DriftOn,
            $"MVG 헤맴 상한 검수 1 K1 (c): the crossing kept from the walk keeps the fence (the farther row left out) and says nothing: {K(rc, pc)} replan {pc.Replan} '{pc.Why}'");
        // 고치면 좋음 1: no progress (self-recovery used up) and past the fence at one look — both facts said
        var su = new MoveRunState(311);
        su.Decide(L(Exit(52, 0, 3, 55, 0), Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10
        su.StallSteps = P.MaxSelfSteps + 1;
        var pu = su.Decide(L(Exit(33, 0, 3, 40, 0), Ctl("wait")), G(10f, 32f, 0f, seen: 100), P);
        Program.Check(pu.Replan && pu.ReplanReason.StartsWith("가기: 시험 장소 쪽으로 진척 없이", StringComparison.Ordinal) && pu.ReplanReason.Contains("목적지에서 가장 가까웠던 10칸에서 지금 28칸으로 멀어짐(상한 +16).") && su.DriftSays == 1,
            "MVG 헤맴 상한 검수 1 고치면 좋음 1: 'no progress' and the crossing at one look — the no-progress fact first, the crossing kept beside it: " + pu.ReplanReason);
        // 고치면 좋음 2: the run halts (a dead end) at the look its target falls past the fence — the halt's memory is left first
        var sh = new MoveRunState(321);
        var ex = Exit(38, 0, 3, 25, 0);
        sh.Decide(L(ex, Ctl("wait")), G(0f, 40f, 0f, seen: 100), P);   // nearest 20: (25,0) is 35 ≤ 36
        var gh = G(5f, 48f, 0f, running: ex.Key, seen: 110); gh.Halt = MoveHalt.DeadEnd; gh.HaltId = "end:1"; gh.Standing = true;   // nearest 12: 35 > 28
        var ph = sh.Decide(L(Ctl("continue", ex.Key), Ctl("stop_action")), gh, P);
        Program.Check(sh.Halts == 1 && ph.Halt == "DeadEnd" && sh.Excluded(ex.ExKey, 6f) && sh.CommitKey == "" && ph.Rule == "M-탐색멈춤" && !ph.Why.Contains("가던 탐험"),
            $"MVG 헤맴 상한 검수 1 고치면 좋음 2: a halt at the same look keeps its memory (the dead end left out) — the fence's let-go comes after it: halts {sh.Halts} {ph.Halt} {ph.Rule} '{ph.Why}'");
    }

    // 못 본 곳 파기 (사용자 결정 2026-11-15 "파고 들어가게 고치자"; gpt막힘조사 findings.md 장면 A: no new ground on foot, no verdict dig,
    // three known exits walked, then '걸어서도 파서도 갈 새 곳 없음' upward) — the build's dig into ground not seen yet
    // (AIBrain.DigOutSteps blind) is the rules' pick before the known exits and before anything is said upward
    static MoveRunRow Blind(int x, int y, string key = null)
    {
        string k = key ?? $"dig:{x},{y}";
        return new MoveRunRow { Kind = "dig", Key = k, ExKey = k, X = x, Y = y, Dist = 8f, DigOut = true, Blind = true };
    }
    static MoveRunFacts Ex(float now, float x, float y, int seen = 100, bool pending = false, string note = "", string running = "")
        => new MoveRunFacts { Step = GoalKind.Explore, Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = seen, BlindPending = pending, BlindNote = note, RunningKey = running };
    static void BlindDig()
    {
        var off = new MoveRunParams { DigBlindMaxWalls = 0 };
        // 1 the closed pocket: all seen ground walked, one known exit, the dig into ground not seen yet — picked (before the known exit)
        var st = new MoveRunState(401);
        var r1 = L(Exit(-4, 0, 0, 0, 0, known: true), Blind(12, 0), Ctl("wait"));
        var p1 = st.Decide(r1, Ex(0f, 0f, 0f), P);
        var q1 = new MoveRunState(401).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p1.Index == 1 && p1.Rule == "M-못본곳파기" && p1.Tier == "dig-out" && p1.Why.Contains("못 본 곳으로 벽을 파 들어감") && st.BlindDigs == 1 && !p1.Replan && st.CommitCat == MoveScriptState.CatExplore
            && q1.Rule == "M-가본출구",
            $"MVG 못 본 곳 파기 1: the closed pocket — the dig into ground not seen yet is picked before the known exits (without it: the known exit): {K(r1, p1)} {p1.Rule} / {q1.Rule}");
        // 2 off (DigBlindMaxWalls 0: the build makes no such row) — nothing to pick is said upward as before (no blind words); on: the count and why there was none
        var p2off = new MoveRunState(402).Decide(L(Ctl("wait")), Ex(0f, 0f, 0f), off);
        var p2 = new MoveRunState(402).Decide(L(Ctl("wait")), Ex(0f, 0f, 0f, note: "기억한 탐색 끝 3곳 가운데 3곳을 봤고 벽 16개·걷기 80칸 안에서 팔 수 있는 길 없음"), P);
        Program.Check(p2off.Nothing && p2off.Replan && !p2off.ReplanReason.Contains("못 본 곳") && p2.Nothing && p2.Replan
            && p2.ReplanReason.Contains("못 본 곳 파기 0번 해 봄(기억한 탐색 끝 3곳 가운데 3곳을 봤고 벽 16개·걷기 80칸 안에서 팔 수 있는 길 없음).") && p2.ReplanReason.StartsWith(p2off.ReplanReason.Substring(0, 40), StringComparison.Ordinal),
            $"MVG 못 본 곳 파기 2: off — said upward as before; on — the blind digs tried and why there were none are in the facts: off '{p2off.ReplanReason}' / on '{p2.ReplanReason}'");
        // 3 the order the build tries the ends in: a dest step — nearest its destination; an exploration — the most ground not seen yet; ties the cheaper
        var ends = new List<(int x, int y, int novelty, int cost)> { (10, 0, 3, 50), (-10, 0, 9, 80), (0, 10, 9, 40), (30, 0, 1, 200) };
        var od = MoveBlindRules.Order(ends, true, 60f, 0f); var oe = MoveBlindRules.Order(ends, false, 0f, 0f);
        Program.Check(string.Join(",", od) == "3,0,2,1" && string.Join(",", oe) == "2,1,0,3",
            $"MVG 못 본 곳 파기 3: dest — the end nearest the destination first; exploration — the most not-seen ground first, the cheaper of two equal: dest {string.Join(",", od)} explore {string.Join(",", oe)}");
        Program.Check(MoveBlindRules.WayNo(16, 96, P) == null && MoveBlindRules.WayNo(17, 30, P) == "부술 벽 17개(한도 16)" && MoveBlindRules.WayNo(16, 97, P) == "걷는 길 81칸(한도 80)",
            "MVG 못 본 곳 파기 3b: a way within 16 walls and 80 walked tiles (the walls not counted as walked) is offered, past either limit not");
        // 4 someone else's wall, an explosive wall on its way: never picked (the known exit instead)
        var bo = Blind(12, 0); bo.OthersWalls = 1; bo.OthersAt = "(6,0)";
        var bx = Blind(0, 12); bx.Explosive = true;
        var p4 = new MoveRunState(404).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), bo, bx, Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p4.Rule == "M-가본출구" && p4.Index == 0, "MVG 못 본 곳 파기 4: a blind dig through a wall someone else made or an explosive wall is not picked: " + p4.Rule);
        // 5 the map verdict's dig (to seen ground) comes first
        var r5 = L(Blind(12, 0), Dig(5, 5), Ctl("wait"));
        var p5 = new MoveRunState(405).Decide(r5, Ex(0f, 0f, 0f), P);
        Program.Check(p5.Index == 1 && p5.Rule == "M-파서새곳", $"MVG 못 본 곳 파기 5: a verdict dig is picked before the blind dig: {K(r5, p5)} {p5.Rule}");
        // 6 broke through: ground new on foot in the rows while the blind dig runs — normal exploration from here
        var st6 = new MoveRunState(406);
        var b6 = Blind(12, 0);
        st6.Decide(L(Exit(-4, 0, 0, 0, 0, known: true), b6, Ctl("wait")), Ex(0f, 0f, 0f), P);
        var r6 = L(Ctl("continue", b6.Key), Exit(11, 0, 6, 20, 0));
        var p6 = st6.Decide(r6, Ex(1f, 10f, 0f, seen: 120, running: b6.Key), P);
        var st6b = new MoveRunState(406);
        st6b.Decide(L(Exit(-4, 0, 0, 0, 0, known: true), b6, Ctl("wait")), Ex(0f, 0f, 0f), P);
        var p6b = st6b.Decide(L(Ctl("continue", b6.Key)), Ex(1f, 6f, 0f, seen: 105, running: b6.Key), P);
        Program.Check(p6.Index == 1 && p6.Rule == "M-걸어서새곳" && p6.Why.Contains("못 본 곳 파기 'dig:12,0'로 걸어서 갈 새 곳이 보여 보통 탐험으로") && p6b.Rule == "M-최소유지",
            $"MVG 못 본 곳 파기 6: broke through — ground new on foot: the dig is let go, normal exploration; none yet: the dig goes on: {K(r6, p6)} {p6.Rule} / {p6b.Rule}");
        // 7 the build's search for them still runs: nothing said upward, the body waits
        var p7 = new MoveRunState(407).Decide(L(Ctl("wait")), Ex(0f, 0f, 0f, pending: true), P);
        Program.Check(!p7.Nothing && !p7.Replan && p7.Rule == "M-기다림" && p7.Why.Contains("못 본 곳으로 파 들어갈 길을 찾는 중이라 기다림"),
            $"MVG 못 본 곳 파기 7: while the build's search runs nothing is said upward: {p7.Rule} replan {p7.Replan} '{p7.Why}'");
        // 8 the blind dig failed (left out FailExcludeSeconds) and nothing else — said upward with the count
        var st8 = new MoveRunState(408);
        var b8 = Blind(12, 0);
        st8.Decide(L(b8, Ctl("wait")), Ex(0f, 0f, 0f), P);
        st8.NoteEnd(b8.Key, 1, "길 없음", 3f, P);
        var p8 = st8.Decide(L(b8, Ctl("wait")), Ex(4f, 0f, 0f), P);
        Program.Check(p8.Nothing && p8.Replan && p8.ReplanReason.Contains("못 본 곳 파기 1번 해 봄."),
            "MVG 못 본 곳 파기 8: the blind dig failed and is left out — then said upward, with the blind digs tried: " + p8.ReplanReason);
        // 9 a dest step: the blind dig is its 'no known way' pick (toward the destination) — not past the fence (DriftTiles wins)
        var st9 = new MoveRunState(409);
        var r9 = L(Blind(-30, 0), Blind(20, 0), Ctl("wait"));
        var p9 = st9.Decide(r9, G(0f, 0f, 0f), P);   // destination (60,0), nearest 60: (-30,0) is 90 > 76 — fenced
        Program.Check(p9.Index == 1 && p9.Rule == "M-못본곳파기" && p9.Why.StartsWith("가기:", StringComparison.Ordinal) && p9.Why.Contains("목적지에서 멀어지는 선택지 1개 뺌") && st9.BlindDigs == 1 && st9.DestDigs == 0,
            $"MVG 못 본 곳 파기 9: a dest step's blind dig — the one past the fence is not picked: {K(r9, p9)} {p9.Rule} '{p9.Why}'");
        // 10 wiring: the build opens the watch's way out for the rules (not the watch's own), its limits, ways and marks; the rows and the facts
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), blind = NoProgressTests.Src("AIBrain.BlindDig.cs");
        var exl = ex.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("//", StringComparison.Ordinal) && l.Contains("AIBrain.MoveScriptBlind")).ToList();
        Program.Check(exl.Count == 6 && exl[0].StartsWith("var bq = blind ? AIBrain.MoveScriptBlindQueue(", StringComparison.Ordinal) && exl[1].StartsWith("try { plan = blind ? AIBrain.MoveScriptBlindPlan(server, player, f.t, out planWhy) : PlanC(server, player, f.t, out planWhy); }", StringComparison.Ordinal)
            && exl[2].StartsWith("bool heap = false; string no = blind ? AIBrain.MoveScriptBlindNo(", StringComparison.Ordinal) && exl[3] == "if (blind) AIBrain.MoveScriptBlindMark(lDigExplore[lDigExplore.Count - 1]);"
            && exl[4].StartsWith("if (blind && added == 0) st._blindNote =", StringComparison.Ordinal) && exl[5] == "if (!AIBrain.MoveScriptBlindWanted(lCraft)) return null;"
            && ex.Contains("var bq = blind ? AIBrain.MoveScriptBlindQueue("),
            "MVG 못 본 곳 파기 10 (off = as before): the build names the move rules for the blind digs at six lines only, each behind blind (its gate MoveScriptBlindWanted): " + exl.Count);
        Program.Check(blind.Contains("internal static bool MoveScriptBlindWanted(List<AICandidate> lCraft) => MoveScriptInCharge && MoveRunParams.For(AIAgent.Cur.Id).DigBlindMaxWalls > 0")
            && blind.Contains("&& (Goal.kind == GoalKind.Explore || MoveRunState.IsDest(Goal.kind) && MoveScriptDestDigs(lCraft));")
            && blind.Contains("if (AIEdge.PlanActive && AIEdge.OpensEdge(w.p)) return") && blind.Contains("if (tr.HasWall(w.p, out TileCD wc, out _, out _) && MoveScriptOthersWall(server, player, w.p, wc.tileset)) return")
            && ex.Contains("if (!_judgedNow || JudgeWalk.New || lDigExplore.Exists(c => c.exploreDig != 0)) return null;")
            && ex.Contains("foreach (var step in DigOutSteps(digOutWhy ?? blindWhy, digOutWhy == null && blindWhy != null)) yield return step;")
            && blind.Contains("internal static TunnelPlan MoveScriptBlindPlan(World server, Entity player, int2 t, out string why) => PlanC(server, player, t, out why, noExplosive: true);")
            && blind.Contains("internal static void MoveScriptBlindMark(AICandidate c) { c.digBlind = true; c.digAvoidExplosive = true; c.digEdgeOk = new List<int2>(); }")
            && ex.Contains("if (blind) { AICandidateAssembler.FailNote(_fails, k, tnow, FailMemorySeconds, out bool leaveOut); if (leaveOut) continue; }"),
            "MVG 못 본 곳 파기 10 wiring: the move rules in charge (an exploration, a dest step with no walk), no new ground on foot, no verdict dig, DigBlindMaxWalls > 0 — the watch's way out opened blind: round explosive walls, not through the base edge or someone else's wall, within the limits, left out after failures");
        Program.Check(ms.Contains("if (c.kind == \"dig\") { r.X = c.tile.x; r.Y = c.tile.y; r.Blind = c.digBlind; }") && ms.Contains("f.BlindPending = S._blindPending;"),
            "MVG 못 본 곳 파기 10 wiring: a dig row carries its place (the fence reads it — 0,0 before) and the blind mark; the facts carry the build's search still running and its note");
    }

    // 못 본 곳 파기 검수 1 (review-1.md K1 · 좋음 1 · 2, HEAD 결정)
    static void BlindDig2()
    {
        // K1: a heap of far ends with much not-seen ground (past 80 + 16 tiles) and an end a few walls away — the near one is planned first
        var ends = new List<(int x, int y, int novelty, int cost)> { (100, 0, 20, 300), (101, 0, 20, 302), (102, 1, 19, 305), (103, 0, 19, 306), (8, 0, 3, 30) };
        var pk = MoveBlindRules.Pick(ends, 0, 0, false, 0f, 0f, P, (List<(int x, int y, int r)>)null);
        Program.Check(pk.Count == 1 && pk[0] == 4, "MVG 못 본 곳 파기 검수 1 K1: the far heap (Manhattan > 96) is left out before any plan — the near end is the first planned: " + string.Join(",", pk));
        // … a dest step whose ends toward the destination are all past 96: only the one within reach
        var de = new List<(int x, int y, int novelty, int cost)> { (150, 0, 5, 400), (152, 2, 5, 405), (10, 5, 2, 40) };
        var pd = MoveBlindRules.Pick(de, 0, 0, true, 200f, 0f, P, (List<(int x, int y, int r)>)null);
        Program.Check(pd.Count == 1 && pd[0] == 2, "MVG 못 본 곳 파기 검수 1 K1: a dest step with only far ends toward the destination — the reachable one: " + string.Join(",", pd));
        Program.Check(MoveBlindRules.Reachable(0, 0, 50, 46, P) && !MoveBlindRules.Reachable(0, 0, 50, 47, P) && MoveBlindRules.Reachable(0, 0, -96, 0, P),
            "MVG 못 본 곳 파기 검수 1 K1: the bound — Manhattan body → end at most 80 + 16 (the way steps four neighbours: its tiles are at least that)");
        // … the ends near one refused / failed lately are skipped: the next heap gets the plans
        var he = new List<(int x, int y, int novelty, int cost)> { (20, 0, 9, 40), (21, 0, 9, 41), (22, 1, 9, 42), (0, 15, 5, 30) };
        var ph = MoveBlindRules.Pick(he, 0, 0, false, 0f, 0f, P, new List<(int x, int y)> { (20, 0) });
        Program.Check(ph.Count == 1 && ph[0] == 3 && MoveBlindRules.NearAny(26, 6, new List<(int x, int y)> { (20, 0) }) && !MoveBlindRules.NearAny(27, 0, new List<(int x, int y)> { (20, 0) }),
            "MVG 못 본 곳 파기 검수 1 K1: the ends within 6 tiles of a refused / failed end are not planned — the other end gets the plan: " + string.Join(",", ph));
        // 좋음 1: the same blind dig failing twice in a step — it and the blind digs within 6 tiles are not picked again in this step; a far one is
        var st = new MoveRunState(501);
        var b = Blind(12, 0); var bn = Blind(15, 3, "dig:15,3"); var bf = Blind(-20, 0, "dig:-20,0");
        st.Decide(L(b, Ctl("wait")), Ex(0f, 0f, 0f), P); st.NoteEnd(b.Key, 1, "길 없음", 2f, P);
        var p1 = st.Decide(L(b, Ctl("wait")), Ex(50f, 0f, 0f), P);   // past the 45 s leave-out: picked again
        st.NoteEnd(b.Key, 1, "길 없음", 52f, P);
        var p2 = st.Decide(L(b, bn, bf, Ctl("wait")), Ex(500f, 0f, 0f), P);
        Program.Check(p1.Rule == "M-못본곳파기" && st.BlindDead == 1 && p2.Rule == "M-못본곳파기" && p2.Index == 2,
            $"MVG 못 본 곳 파기 검수 1 좋음 1: twice failed — that dig and its neighbours are left out for the step, a far one is picked: dead {st.BlindDead} {p2.Rule} {p2.Index}");
        var p3 = new MoveRunState(502).Decide(L(b, bn, Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p3.Index == 0, "MVG 못 본 곳 파기 검수 1 좋음 1: a new step starts with no such memory: " + p3.Index);
        // wiring: the build leaves the unreachable / avoided ends out before planning, skips the neighbours of one just refused, remembers
        // refusals 60 s and failures 90 s; the hazard re-plan leaves a blind dig alone (planned and walked round explosive walls already)
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), cs = NoProgressTests.Src("AIBrain.Candidates.cs");
        var limited = MoveBlindRules.BuildQueue(ends, 0, 0, P, null, false, 0, 0, -1);
        Program.Check(limited.Next() == 4 && limited.Next() == -1 && limited.Fenced == 0
            && ex.Contains("var bq = blind ? AIBrain.MoveScriptBlindQueue(server, player, ends.ConvertAll(e => (e.t.x, e.t.y, e.novelty, e.cost)), me, BlindAvoid(ends)) : null;")
            && ex.Contains("int qi = bq != null ? bq.Next() : qn < ends.Count ? qn : -1;") && ex.Contains("tries++; bq?.Planned();")
            && ex.Contains("if (blind && BlindNearTried(f.t, tried)) continue;") && ex.Contains("if (blind) BlindRefused(f.t, tried, tnow, true); continue; }") && ex.Contains("BlindRefused(f.t, tried, tnow, heap); continue; }")
            && ex.Contains("tnow - ff.last <= MoveBlindRules.FailedSeconds) pts.Add((e.t.x, e.t.y, MoveBlindRules.RefuseRadius(true)));") && ex.Contains("S._blindAvoid.Add((t.x, t.y, tnow + MoveBlindRules.RefusedSeconds, r));")
            && cs.Contains("if (c.kind == \"dig\" && c.exploreDig == 0 && !c.digBlind)"),
            "MVG 못 본 곳 파기 검수 1 wiring: the reach bound and the avoided heaps before the four plans, the build's refusal (60 s) and failure (90 s) memory; the hazard re-plan does not take a blind dig back");
    }

    // 못 본 곳 파기 재검수 K2 (HEAD 결정): an end refused by the walls / walked tiles limits does not hide its neighbours
    static void BlindDig3()
    {
        // the review's scene: dest (100,0), body (0,0); A (60,0) nearest the destination refused (walls 17), B (55,0) 5 tiles toward the body (walls 12)
        var ends = new List<(int x, int y, int novelty, int cost)> { (60, 0, 4, 200), (55, 0, 4, 150) };
        var limitA = new List<(int x, int y, int r)> { (60, 0, MoveBlindRules.RefuseRadius(false)) };
        var heapA = new List<(int x, int y, int r)> { (60, 0, MoveBlindRules.RefuseRadius(true)) };
        var pl = MoveBlindRules.Pick(ends, 0, 0, true, 100f, 0f, P, limitA);
        var ph = MoveBlindRules.Pick(ends, 0, 0, true, 100f, 0f, P, heapA);
        Program.Check(pl.Count == 1 && pl[0] == 1 && ph.Count == 0 && MoveBlindRules.RefuseRadius(false) == 0 && MoveBlindRules.RefuseRadius(true) == MoveBlindRules.ClusterTiles
            && MoveBlindRules.Covered(55, 0, limitA) == false && MoveBlindRules.Covered(60, 0, limitA) && MoveBlindRules.Covered(55, 0, heapA),
            $"MVG 못 본 곳 파기 재검수 K2: A refused by the walls limit hides only itself — B (5 tiles toward the body) is planned; A with no way (or the edge, someone else's wall, a failure) still hides B: limit {string.Join(",", pl)} / heap {string.Join(",", ph)}");
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), ms = NoProgressTests.Src("AIBrain.BlindDig.cs");
        Program.Check(ex.Contains("bool heap = false; string no = blind ? AIBrain.MoveScriptBlindNo(server, player, tr, plan, out heap) : null;")
            && ms.Contains("heap = false;\n        string no = MoveBlindRules.WayNo(") | ms.Contains("heap = false;\r\n        string no = MoveBlindRules.WayNo(")
            && ms.Contains("if (no != null) return no;\n        heap = true;") | ms.Contains("if (no != null) return no;\r\n        heap = true;"),
            "MVG 못 본 곳 파기 재검수 K2 wiring: the limits' refusal is not a heap (the end alone), the base edge / someone else's wall is; no way is a heap too");
    }

    // 팀 문 지나기 (2026-11-15, 기지범위 dev-8c · 채집 dev-c5): a door another AI member placed is a door every walk of this character opens,
    // passes and closes (the host door's way) — no longer a blocked cell that makes every way out of that member's base a wall broken
    static void TeamDoor()
    {
        string pl = NoProgressTests.Src("AIEdge.Place.cs"), tn = NoProgressTests.Src("AITunnel.cs"), nv = NoProgressTests.Src("AINavigator.cs"), tv = NoProgressTests.Src("AITravel.cs"),
            rc = NoProgressTests.Src("AIEdge.Reach.cs"), gd = NoProgressTests.Src("AIEdge.Guard.cs"), ag = NoProgressTests.Src("AIAgents.cs"), eg = NoProgressTests.Src("AIEdge.cs");
        // which doors: the other members' own memory of the doors they placed or adopted (their edge doors and my doors), read without making a slot; never one only seen
        Program.Check(pl.Contains("var s = a.Peek<State>(AISlot.BaseEdge);") && pl.Contains("if (s != null && (s.doors.ContainsKey(t) || s.myDoors.Contains(t))) return !IsWalkDoorTile(t);") && pl.Contains("if (a == me || AIMemory.WorldOfPeek(a) != w) continue;")
            && ag.Contains("internal T Peek<T>(int slot) where T : class => Slots[slot] as T;")
            && eg.Contains("else if (IsDoorItem(server, item) && edgeT) s.doors[tile] = item;") && eg.Contains("else if (NoteMyDoor(server, item, tile)) return;"),
            "MVG 팀 문: a team door is one another AI member's memory holds as placed / adopted (State.doors, myDoors) — not this character's own, never a door only seen");
        // where: the planner (cost: a door tile, not a blocked cell), the walk's allowed cells and door step, the door search when the game finds no way — every walk (no move-rules gate)
        Program.Check(pl.Contains("public static bool PassDoorTile(int2 t) => IsWalkDoorTile(t) || TeamDoorTile(t) || ExtraWalkDoor != null && ExtraWalkDoor(t);")
            && tn.Contains("f.WalkDoor = AIEdge.PassDoorTile(t);") && tn.Contains("if (!f.Seen && AIEdge.PassDoorTile(t) && !AIEdge.IsWalkDoorTile(t)) { f.WalkDoor = true;")
            && nv.Contains("foreach (var d in AIEdge.TeamDoorTiles()) if (!_doorsUsed.Contains(d) && !myD.Contains((d.x, d.y))) myD.Add((d.x, d.y));")
            && Regex.Matches(nv, @"AIEdge\.PassDoorTile\(").Count == 5 /* 이동 문 고침 M1 + review-1 R2: +1 (MDF1) */ && !pl.Contains("TeamDoorTile(t) && MoveScript"),
            "MVG 팀 문: the plan prices a team door as a door tile (not a blocked cell — no 'base wall broken' way out), the walk passes it, the door search offers it, in every walk");
        // how: kept as found (open stays open, shut is closed again, a cut walk still closes it) — the host door's step, read by !IsWalkDoorTile
        DoorPhase Run(bool keepOpen, bool open, out DoorPassState s)
        {
            s = new DoorPassState { KeepOpen = keepOpen };
            AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -1f, open, true, 0f);
            AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, 0.7f, open, true, 0.5f);
            return s.phase;
        }
        var kOpen = Run(true, true, out var s1); var kShut = Run(true, false, out var s3);
        Program.Check(nv.Contains("if (!AIEdge.IsWalkDoorTile(t)) _doorStep.KeepOpen = true;") && nv.Contains("AIEdge.OweHostDoor(server, pos, _doorTile, _doorFrom);")
            && kOpen == DoorPhase.Done && s1.LeftOpen && kShut != DoorPhase.Done && !s3.LeftOpen,
            $"MVG 팀 문: the walk keeps a team door as it found it — open stays open, shut is opened, passed and closed (owed like a host door): {kOpen}, {kShut}");
        // what stays: own doors and the host door hook as before; the enemy reach, the owed close of own doors and the saved travel map read IsWalkDoorTile; no door is broken
        Program.Check(pl.Contains("public static bool IsWalkDoorTile(int2 t) => S.doors.ContainsKey(t) || IsMyDoorTile(t);") && pl.Contains("public static System.Func<int2, bool> ExtraWalkDoor;")
            && ReachEnemyDoorsClosed(rc) && !rc.Contains("TeamDoor") && !gd.Contains("PassDoorTile") && !gd.Contains("TeamDoor") && !tv.Contains("PassDoorTile") && !tv.Contains("TeamDoor")
            && !tn.Contains("TeamDoor"),
            "MVG 팀 문 (as before): own doors and the host door hook unchanged; the enemy reach, the own close and the saved travel map do not read team doors (a team door still stops enemies, is not stored walkable)");
    }

    // 호스트 문 채집 (HEAD 결정 2026-11-15, 사용자 결정 "사용자 문도 당연히 지나갈 수 있어야지"): a host door this character saw is a
    // door the walk opens, passes and closes while the gather rules are in charge too (not only the move rules); the memory is
    // the character's (Core/AIHostDoors.cs HostDoorBook), apart from the move run; neither in charge: false / no tiles as before
    static void HostDoorGather()
    {
        var d1 = new Unity.Mathematics.int2(10, 4); var d2 = new Unity.Mathematics.int2(12, 4);
        const string W1 = "W1", W2 = "W2";
        // 1 the memory: per character and world; passable / listed only while the rules are in charge
        var book = new HostDoorBook();
        bool n1 = book.Note("a", W1, d1), n1again = book.Note("a", W1, d1);
        Program.Check(n1 && !n1again && book.Pass("a", W1, true, d1) && !book.Pass("a", W1, false, d1) && !book.Pass("a", W1, true, d2) && !book.Pass("b", W1, true, d1)
            && book.Tiles("a", W1, true).Contains(d1) && !book.Tiles("a", W1, false).Any() && !book.Tiles("b", W1, true).Any() && !book.Pass(null, W1, true, d1),
            "MVG 호스트 문 채집 1: a seen host door is passable and listed for that character only, and only while the move or the gather rules are in charge (neither: false / no tiles)");
        // 2 a step's end keeps it: the move step ends (not in charge), a gather step takes over — the same door is passable again with no new look
        bool moveStep = book.Pass("a", W1, true, d1), between = book.Pass("a", W1, false, d1), gatherStep = book.Pass("a", W1, true, d1);
        Program.Check(moveStep && !between && gatherStep && book.Count("a", W1) == 1,
            "MVG 호스트 문 채집 2: the memory outlives the move step (no move run needed): a door seen in a move step is passed in the next gather step");
        // 3 the look's clock is the character's: a second call within LookSeconds does not look again; another character has its own
        bool l0 = book.LookDue("a", 10f), l1 = book.LookDue("a", 10f + HostDoorBook.LookSeconds * 0.4f), l2 = book.LookDue("a", 10f + HostDoorBook.LookSeconds), lb = book.LookDue("b", 10.1f);
        Program.Check(l0 && !l1 && l2 && lb && HostDoorBook.LookSeconds == 0.5f,
            $"MVG 호스트 문 채집 3: one look per character every 0.5 s (a second caller in the same frame does not look twice): {l0} {l1} {l2} {lb}");
        // 4 forgotten when seen gone (or now one's own), as before
        book.Note("a", W1, d2);
        int gone = book.Forget("a", W1, t => t.Equals(d2));
        Program.Check(gone == 1 && !book.Pass("a", W1, true, d2) && book.Pass("a", W1, true, d1) && book.Forget("nobody", W1, t => true) == 0,
            "MVG 호스트 문 채집 4: a remembered tile seen with no door (or now one's own) is forgotten; the others stay");
        // 4b 호스트문채집 검수 1 M1: the world changes (W1 → W2 in one game session) — the door seen in W1 is not passable nor listed in W2,
        // whoever reads first (the planner, the walk); a door seen in W2 is W2's; a look in W2 forgetting all it sees gone leaves W1's;
        // back in W1 its door is there again
        bool w2Pass = book.Pass("a", W2, true, d1), w2Tiles = book.Tiles("a", W2, true).Any();
        bool w2Note = book.Note("a", W2, d2);
        bool w2Own = book.Pass("a", W2, true, d2) && !book.Pass("a", W2, true, d1) && !book.Pass("a", W1, true, d2);
        int w2Forget = book.Forget("a", W2, t => true);
        bool backW1 = book.Pass("a", W1, true, d1) && book.Count("a", W1) == 1 && book.Count("a", W2) == 0 && !book.Pass("a", null, true, d1);
        Program.Check(!w2Pass && !w2Tiles && w2Note && w2Own && w2Forget == 1 && backW1,
            $"MVG 호스트문채집 검수 1 M1: the book is by (character, world) — a door seen in W1 is not let through in W2, W2's own are W2's, back in W1 its door is there: W2 pass {w2Pass} tiles {w2Tiles} own {w2Own} forget {w2Forget} back {backW1}");
        // 5 wiring: the gate, the memory out of the move run, the look once a frame from the common frame before the areas
        string ms = NoProgressTests.Src("AIBrain.MoveScript.cs").Replace("\r", ""), ss = NoProgressTests.Src("AIBrain.StepScript.cs").Replace("\r", ""),
            gs = NoProgressTests.Src("AIBrain.GatherScript.cs"), lp = NoProgressTests.Src("AIBrain.Loop.cs"), nv = NoProgressTests.Src("AINavigator.cs"), gd = NoProgressTests.Src("AIEdge.Guard.cs"), bd = NoProgressTests.Src("AIBody.cs");
        int fs = ms.IndexOf("internal static void HostDoorFrame("), fe = fs < 0 ? -1 : ms.IndexOf("\n    }\n", fs);
        string hf = fs < 0 || fe < 0 ? "" : ms.Substring(fs, fe - fs);
        int mf = ms.IndexOf("private static void MoveScriptFrame("), mfe = mf < 0 ? -1 : ms.IndexOf("\n    }\n", mf);
        string mfb = mf < 0 || mfe < 0 ? "" : ms.Substring(mf, mfe - mf);
        int sf = ss.IndexOf("private static void StepScriptFrame("), sfe = sf < 0 ? -1 : ss.IndexOf("\n    }\n", sf);
        string sfb = sf < 0 || sfe < 0 ? "" : ss.Substring(sf, sfe - sf);
        // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 B): the rules gate is gone — the hook passes the book with inCharge true (every walk)
        Program.Check(!ms.Contains("HostDoorRulesInCharge =>")
            && ms.Contains("private static bool MoveScriptHostDoor(int2 t) => _hostDoors.Pass(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true, t);")
            && ms.Contains("private static IEnumerable<int2> MoveScriptHostDoorTiles() => _hostDoors.Tiles(AIAgent.Cur?.Id, AIPlayerSpikeMod.WorldId, true);")
            && ms.Contains("private static readonly HostDoorBook _hostDoors = new HostDoorBook();") && !ms.Contains("run.HostDoors") && !ms.Contains("HostDoorLookAt"),
            "MVG 호스트 문 채집 5 (모든 걸음): the hook reads no rules gate (every walk: a fight, a list, any step); the doors are the character's book, not the move run's");
        Program.Check(!hf.Contains("MoveScriptInCharge") && !hf.Contains("GatherScriptInCharge")
            && hf.Contains("if (AIEdge.ExtraWalkDoor == null) { AIEdge.ExtraWalkDoor = MoveScriptHostDoor; AIEdge.ExtraWalkDoorTiles = MoveScriptHostDoorTiles; }")
            && hf.IndexOf("ExtraWalkDoor == null") < hf.IndexOf("LookDue") && hf.Contains("MoveLookHostDoors(server, player, HostDoorArea());")
            && mfb.Length > 0 && !mfb.Contains("MoveLookHostDoors") && !mfb.Contains("ExtraWalkDoor") && mfb.Contains("if (TunnelSkill.CloseWallFor == null) TunnelSkill.CloseWallFor = MoveScriptCloseWall;")
            && !sfb.Contains("HostDoorFrame(server") && bd.Contains("AIBrain.HostDoorFrame(server, player, now);")
            && Regex.Matches(ms + ss + gs + lp + bd, @"HostDoorFrame\(server").Count == 1 && Regex.Matches(ms, @"MoveLookHostDoors\(server").Count == 2,
            "MVG 호스트 문 채집 6 (모든 걸음): the look and the hook's keep-on run every body frame (AIBody.Tick), not from the step scripts' frame; the move frame does not look; one more look at a walk's door tries (HostDoorLookNow)");
        Program.Check(ms.Contains("_hostDoors.Note(id, world, kv.Key)) AIPlayerSpikeMod.Log($\"EDGE host door: someone else's door {kv.Value.id} at ({kv.Key.x},{kv.Key.y}) seen — every walk may open, pass and close it area={area}\");")
            && ms.Contains("private static string HostDoorArea() => $\"{Goal.kind}/{AIBody.Current?.Name ?? \"none\"}\";")
            && ms.Contains("_hostDoors.Forget(id, world, t => !doors.ContainsKey(t) && AIVision.CanSee(pos, (float2)t) || AIEdge.IsWalkDoorTile(t) || AIEdge.TeamDoorTile(t));"),
            "MVG 호스트 문 채집 7 (모든 걸음): the seen line says the goal / skill it was seen in (area=Follow/goto …); a door seen gone, or one's own, is forgotten as before");
        // 6 the owed close is the walk's, not the rules': a gather walk through a host door owes and closes it as a move walk does
        Program.Check(!nv.Contains("MoveScriptInCharge") && !nv.Contains("GatherScriptInCharge") && nv.Contains("AIEdge.OweHostDoor(server, pos, _doorTile, _doorFrom);")
            && !gd.Contains("MoveScriptInCharge") && !gd.Contains("GatherScriptInCharge") && gd.Contains("if (!s.planSet && s.myDoors.Count == 0 && !s.owe.host) { s.owe.door = null; return; }")
            && bd.Contains("AIEdge.TrackDoor(server, player, now);") && bd.Contains("tail = AIEdge.TailStart(server, player, Current, myHp <= 0);"),
            "MVG 호스트 문 채집 8: the door step's owed close (AINavigator.DoorStep → OweHostDoor, AIEdge.TrackDoor every body frame, TailStart at a skill's end) reads no rules gate — a gather walk owes and pays it as a move walk");
    }

    // 호스트문채집 검수 1 H1 (HEAD 결정): someone else's door (a team door, a host door: KeepOpen) is owed a close only when this step opened
    // it — AIDoorPass.OwesClose asked after Step on the same frame (its first frame sets LeftOpen for a door found open). Asked before
    // Step (as AINavigator did), a door open from the start was owed, and its 'left open' was said upward at the skill's end
    static void HostDoorOwed()
    {
        // the door (0,0), passage north (0,1); the body on the near press spot (0,-0.63)
        DoorPassState Fresh() => new DoorPassState { KeepOpen = true };
        bool Frame(DoorPassState s, DoorKind kind, bool open, float now)
        {
            AIDoorPass.Step(s, kind, 0f, 0f, 0f, 1f, 0f, -AIDoorPass.PressAim, open, true, now);
            return AIDoorPass.OwesClose(s, kind, open);
        }
        // (a) open from the start: no close owed on the first frame nor after it (LeftOpen); asked before the first Step it would be (the old order)
        var sa = Fresh();
        bool before = AIDoorPass.OwesClose(sa, DoorKind.Manual, true);
        bool a1 = Frame(sa, DoorKind.Manual, true, 0f), a2 = Frame(sa, DoorKind.Manual, true, 0.2f);
        Program.Check(before && !a1 && !a2 && sa.LeftOpen,
            $"MVG 호스트문채집 검수 1 H1 (a): a team / host door open from the start owes no close after Step (LeftOpen on the first frame) — before Step it did (the defect): before {before} first {a1} next {a2} left {sa.LeftOpen}");
        // (b) shut, then opened by this step: nothing owed while shut, owed on the frame it is seen open (phase Pass, not LeftOpen)
        var sb = Fresh();
        bool b1 = Frame(sb, DoorKind.Manual, false, 0f), b2 = Frame(sb, DoorKind.Manual, true, 1.5f);
        Program.Check(!b1 && b2 && sb.phase == DoorPhase.Pass && !sb.LeftOpen,
            $"MVG 호스트문채집 검수 1 H1 (b): a door this step opened (shut before) is owed a close: shut {b1} opened {b2} phase {sb.phase}");
        // (c) an auto door: never owed (it shuts by itself); an own door (KeepOpen false): not here (AIEdge.TrackDoor owes it)
        var sc = Fresh();
        bool c1 = Frame(sc, DoorKind.Auto, true, 0f), c2 = Frame(sc, DoorKind.Auto, true, 0.2f);
        var so = new DoorPassState();
        bool o1 = Frame(so, DoorKind.Manual, false, 0f), o2 = Frame(so, DoorKind.Manual, true, 1.5f);
        Program.Check(!c1 && !c2 && !o1 && !o2 && !AIDoorPass.OwesClose(null, DoorKind.Manual, true),
            $"MVG 호스트문채집 검수 1 H1 (c): an auto door owes nothing, nor an own door here (TrackDoor's): auto {c1}/{c2} own {o1}/{o2}");
        // wiring: the walk asks it after Step, with the open state Step was given
        string nv = NoProgressTests.Src("AINavigator.cs");
        int step = nv.IndexOf("var o = AIDoorPass.Step(_doorStep, d2.kind, _doorTile.x, _doorTile.y, _doorDir.x, _doorDir.y, pos.x, pos.z, openNow, pressDone, now);", StringComparison.Ordinal);
        int owe = nv.IndexOf("if (!_hostOwed && AIDoorPass.OwesClose(_doorStep, d2.kind, openNow)) { _hostOwed = true; AIEdge.OweHostDoor(server, pos, _doorTile, _doorFrom); }", StringComparison.Ordinal);
        Program.Check(step > 0 && owe > step && Regex.Matches(nv, @"AIEdge\.OweHostDoor\(").Count == 1 && !nv.Contains("_doorStep.KeepOpen && !_doorStep.LeftOpen"),
            $"MVG 호스트문채집 검수 1 H1 wiring: AINavigator.DoorStep asks AIDoorPass.OwesClose after Step (one place): step {step} owe {owe}");
    }

    // 호스트문채집 검수 1 M1: a team door is read only from a member whose memory is loaded for this world (the BasePlans form) — the
    // State a member kept from the world before is not read (source: TeamDoorTile needs the live members)
    static void TeamDoorWorld()
    {
        string pl = NoProgressTests.Src("AIEdge.Place.cs"), bp = NoProgressTests.Src("AIEdge.BasePlan.cs");
        int ts = pl.IndexOf("public static bool TeamDoorTile(int2 t)", StringComparison.Ordinal), tl = pl.IndexOf("public static IEnumerable<int2> TeamDoorTiles()", StringComparison.Ordinal),
            pd = pl.IndexOf("public static bool PassDoorTile(int2 t)", StringComparison.Ordinal);
        string one = ts >= 0 && tl > ts ? pl.Substring(ts, tl - ts) : "", all = tl >= 0 && pd > tl ? pl.Substring(tl, pd - tl) : "";
        Program.Check(one.Contains("string w = AIPlayerSpikeMod.WorldId;") && one.Contains("if (string.IsNullOrEmpty(w)) return false;") && one.Contains("if (a == me || AIMemory.WorldOfPeek(a) != w) continue;")
            && one.IndexOf("AIMemory.WorldOfPeek(a) != w", StringComparison.Ordinal) < one.IndexOf("a.Peek<State>(AISlot.BaseEdge)", StringComparison.Ordinal)
            && all.Contains("string w = AIPlayerSpikeMod.WorldId;") && all.Contains("if (string.IsNullOrEmpty(w)) yield break;") && all.Contains("if (a == me || AIMemory.WorldOfPeek(a) != w) continue;")
            && all.IndexOf("AIMemory.WorldOfPeek(a) != w", StringComparison.Ordinal) < all.IndexOf("a.Peek<State>(AISlot.BaseEdge)", StringComparison.Ordinal)
            && bp.Contains("m = AIMemory.WorldOf(a) == w ? LivePlan(a, w) : SavedPlan(a, w, now);"),
            "MVG 호스트문채집 검수 1 M1: TeamDoorTile / TeamDoorTiles skip a member whose memory is of another world (AIMemory.WorldOf != WorldId) before reading its doors — the form of AIEdge.BasePlans");
    }

    // 호스트문채집 검수 2 (review-2.md N1 · N2 · N3, HEAD 결정): the blind round closes by running out or by an offer, the build's memory is of
    // one goal and one world; while a round offers nothing, 'nothing to pick' waits up to RoundWaitSeconds; another world clears my doors
    static void Review2Fix()
    {
        // N1: RoundAfter — an offer or running out closes the round; a build offering nothing opens it once (its start kept)
        bool closed = false; float since = -1f;
        MoveBlindRules.RoundAfter(false, 0, 5f, ref closed, ref since); bool open1 = !closed && since == 5f;
        MoveBlindRules.RoundAfter(false, 0, 10f, ref closed, ref since); bool open2 = !closed && since == 5f;
        MoveBlindRules.RoundAfter(false, 2, 15f, ref closed, ref since); bool byOffer = closed && since == -1f;
        MoveBlindRules.RoundAfter(false, 0, 20f, ref closed, ref since); bool reopen = !closed && since == 20f;
        MoveBlindRules.RoundAfter(true, 0, 25f, ref closed, ref since); bool byEnd = closed && since == -1f;
        Program.Check(open1 && open2 && byOffer && reopen && byEnd,
            $"MVG 호스트문채집 검수 2 N1: the round closes at an offer or when the queue runs out; one offering nothing keeps its start: {open1} {open2} {byOffer} {reopen} {byEnd}");
        // N1: the memory's scope — another goal (revision) or another world drops it; the same keeps it
        int atRev = int.MinValue; string atWorld = null;
        bool sc0 = MoveBlindRules.NewScope(3, "W1", ref atRev, ref atWorld), sc1 = MoveBlindRules.NewScope(3, "W1", ref atRev, ref atWorld),
            sc2 = MoveBlindRules.NewScope(4, "W1", ref atRev, ref atWorld), sc3 = MoveBlindRules.NewScope(4, "W2", ref atRev, ref atWorld),
            sc4 = MoveBlindRules.NewScope(4, null, ref atRev, ref atWorld), sc5 = MoveBlindRules.NewScope(4, "", ref atRev, ref atWorld);
        Program.Check(sc0 && !sc1 && sc2 && sc3 && sc4 && !sc5 && atRev == 4 && atWorld == "",
            $"MVG 호스트문채집 검수 2 N1: the build's refusal memory is of one goal and one world (NewScope): {sc0} {sc1} {sc2} {sc3} {sc4} {sc5}");
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), ms = NoProgressTests.Src("AIBrain.MoveScript.cs"), bs = NoProgressTests.Src("AIBrain.cs");
        int scope = ex.IndexOf("if (MoveBlindRules.NewScope(AIGoals.GoalRevision, AIPlayerSpikeMod.WorldId, ref sb._blindRev, ref sb._blindWorld)) { sb._blindAvoid.Clear(); sb._blindRound = false; sb._blindOpenSince = -1f; }", StringComparison.Ordinal);
        int forget = ex.IndexOf("MoveBlindRules.ForgetRefused(S._blindAvoid, tnow, S._blindRound);", StringComparison.Ordinal);
        Program.Check(scope > 0 && forget > scope && ex.Contains("if (blind) { MoveBlindRules.RoundAfter(ranOut, added, tnow, ref st._blindRound, ref st._blindOpenSince); st._blindOpen = !st._blindRound; }")
            && Regex.Matches(ex, @"S\._blindPending = false; S\._blindNote = """"; S\._blindOpen = false;").Count == 2
            && bs.Contains("public float _blindOpenSince = -1f; public bool _blindOpen; public int _blindRev = int.MinValue; public string _blindWorld;"),
            "MVG 호스트문채집 검수 2 N1 wiring: the build drops the memory of another goal / world before letting refusals go, closes the round by an offer too, and marks a build ending in an open round");
        // N2: a round open with nothing offered yet — no 'nothing to pick', the rules wait (said why); past RoundWaitSeconds it is said, with the
        // wait limit; a closed round with nothing in the fence: said at once (BlindFence pn)
        var gw = G(0f, 0f, 0f); gw.BlindRoundFor = 30f;
        var pw = new MoveRunState(751).Decide(L(Ctl("wait")), gw, P);
        var go = G(0f, 0f, 0f); go.BlindRoundFor = MoveBlindRules.RoundWaitSeconds + 1f;
        var po = new MoveRunState(752).Decide(L(Ctl("wait")), go, P);
        var gx = G(0f, 0f, 0f); gx.BlindRoundFor = MoveBlindRules.RoundWaitSeconds;
        var px = new MoveRunState(753).Decide(L(Ctl("wait")), gx, P);
        var ge = Ex(0f, 0f, 0f); ge.BlindRoundFor = 30f;
        var pe = new MoveRunState(754).Decide(L(Ctl("wait")), ge, P);
        Program.Check(MoveBlindRules.RoundWaitSeconds == 150f && !pw.Nothing && !pw.Replan && pw.Rule == "M-기다림" && pw.Why.Contains("못 본 곳 끝을 차례로 보는 중이라 기다림(한 바퀴 30초째, 상한 150초)")
            && po.Nothing && po.Replan && po.ReplanReason.Contains("못 본 곳 끝을 다 보기 전에 상한 기다림 넘김(150초).") && !px.Nothing && !pe.Nothing && !pe.Replan
            && !MoveBlindRules.RoundWait(-1f) && !MoveBlindRules.RoundOver(-1f),
            $"MVG 호스트문채집 검수 2 N2: a round still open — the rules wait for the next build (a dest step and an exploration); past 150 s 'nothing to pick' goes up with the wait limit: {pw.Rule} '{pw.Why}' / '{po.ReplanReason}'");
        Program.Check(ms.Contains("f.BlindRoundFor = S._blindOpen && S._blindOpenSince >= 0f ? Time.realtimeSinceStartup - S._blindOpenSince : -1f;"),
            "MVG 호스트문채집 검수 2 N2 wiring: the facts carry how long the open round has run (only after a build that ended in it)");
        // N3: another world clears my doors (AIMemory.Ensure → AIEdge.ClearWorld) — they are the readers of my doors: this member's own door
        // (IsMyDoorTile), another member's team door (TeamDoorTile: s.myDoors), the save (ExportMyDoors); the test command keeps them
        string mem = NoProgressTests.Src("AIMemory.cs"), eg = NoProgressTests.Src("AIEdge.cs"), pl = NoProgressTests.Src("AIEdge.Place.cs");
        int ens = mem.IndexOf("private static bool Ensure()", StringComparison.Ordinal), imp = mem.IndexOf("AIEdge.Import(d);", StringComparison.Ordinal), cw = mem.IndexOf("AIEdge.ClearWorld();", StringComparison.Ordinal);
        int cm = eg.IndexOf("public static void ClearMemory()", StringComparison.Ordinal), cmEnd = cm < 0 ? -1 : eg.IndexOf("\n", cm, StringComparison.Ordinal);
        string clearMem = cm >= 0 && cmEnd > cm ? eg.Substring(cm, cmEnd - cm) : "";
        Program.Check(ens > 0 && cw > ens && imp > cw && !mem.Contains("AIEdge.ClearMemory();")
            && eg.Contains("public static void ClearWorld() { ClearMemory(); var s = S; s.myDoors.Clear(); s.myDoorLook.Clear(); s.myDoorLookAt = -1f; }")
            && clearMem.Length > 0 && !clearMem.Contains("myDoors") && eg.Contains("ClearMemory(); AIMemory.MarkDirty(); AIMemory.Save(true); AIPlayerSpikeMod.Reply(\"[시험용] 둘레 기억을 지움\");")
            && eg.Contains("public static bool IsMyDoorTile(int2 t) => !S.doors.ContainsKey(t) && (S.myDoors.Contains(t)")
            && pl.Contains("if (s != null && (s.doors.ContainsKey(t) || s.myDoors.Contains(t))) return !IsWalkDoorTile(t);") && pl.Contains("foreach (var t in S.myDoors) { l.Add(t.x); l.Add(t.y); }"),
            "MVG 호스트문채집 검수 2 N3: a member moving W1 → W2 drops its W1 doors before the W2 memory loads — no W1 door is its own door, another member's team door or written to W2's save; '/ai edge forget' still keeps my doors");
        // L4: the team door reads the member's world without making its memory slot
        Program.Check(mem.Contains("internal static string WorldOfPeek(AIAgent a) => a.Peek<State>(AISlot.Memory)?._world;") && Regex.Matches(pl, @"AIMemory\.WorldOfPeek\(a\) != w").Count == 2 && !pl.Contains("AIMemory.WorldOf(a)"),
            "MVG 호스트문채집 검수 2 L4: TeamDoorTile(s) read the world with WorldOfPeek (no memory slot made for a member not loaded yet)");
    }

    // 호스트문채집 검수 1 M2 (HEAD 결정 (가): a dest step digs behind the body, but only within the fence): the build's fence is the rules'
    // (MoveRunState.Fenced), the refusals let go only after a whole round, nothing in the fence goes upward (the scenes: BlindScenes ⑥~⑧)
    static void BlindFence()
    {
        var off = new MoveRunParams { DriftTiles = 0f };
        // the fence: max(nearest + DriftTiles, the body now); off or no nearest yet: none
        Program.Check(MoveBlindRules.FenceLine(60f, 60f, P) == 76f && MoveBlindRules.FenceLine(40f, 60f, P) == 60f && MoveBlindRules.FenceLine(60f, 80f, P) == 80f
            && MoveBlindRules.FenceLine(60f, 60f, off) == -1f && MoveBlindRules.FenceLine(-1f, 60f, P) == -1f
            && MoveBlindRules.InFence(-3, 0, true, 60f, 0f, 76f) && !MoveBlindRules.InFence(-20, 0, true, 60f, 0f, 76f) && MoveBlindRules.InFence(-20, 0, false, 60f, 0f, 76f) && MoveBlindRules.InFence(-90, 0, true, 60f, 0f, -1f),
            "MVG 호스트문채집 검수 1 M2: the build's fence — the farthest from the destination the rules pick (nearest + 16 or the body now); off / no nearest: none; an exploration has none");
        // the build's fence is the rules' own: after a look at (0,0) for (60,0) (nearest 60) — 76; the body nearer now (50): 66; another destination: from the body anew
        var st = new MoveRunState(731);
        st.Decide(L(Ctl("wait")), G(0f, 0f, 0f), P);
        float f1 = st.BuildFence(60f, 0f, 60f, P), f2 = st.BuildFence(60f, 0f, 50f, P), f3 = st.BuildFence(0f, 60f, 40f, P), f4 = new MoveRunState(732).BuildFence(60f, 0f, 60f, P);
        Program.Check(st.NearLine == 60f && f1 == 76f && f2 == 66f && f3 == 56f && f4 == 76f && st.BuildFence(60f, 0f, 60f, off) == -1f,
            $"MVG 호스트문채집 검수 1 M2: MoveRunState.BuildFence — the rules' nearest with the body where the build stands: {f1} {f2} {f3} {f4}");
        // the rules agree: N1 (-3,0) of the K4 scene (63 from (60,0), inside 76) is picked as the dig behind; (-5,0) after the body was at 40 (fence 60) is not
        var sp = new MoveRunState(733);
        var rp = L(Blind(-3, 0), Ctl("wait"));
        var pp = sp.Decide(rp, G(0f, 0f, 0f), P);
        var sq = new MoveRunState(734);
        sq.Decide(L(Ctl("wait")), G(0f, 20f, 0f), P);   // nearest 40
        var rq = L(Blind(-5, 0), Ctl("wait"));
        var pq = sq.Decide(rq, G(1f, 0f, 0f), P);
        Program.Check(pp.Index == 0 && pp.Rule == "M-못본곳파기" && sq.NearLine == 40f && K(rq, pq) != "dig:-5,0" && pq.Why.Contains("목적지에서 멀어지는 선택지 1개 뺌"),
            $"MVG 호스트문채집 검수 1 M2: the rules pick the dig behind inside the fence (N1) and not past it: {K(rp, pp)} {pp.Rule} / {K(rq, pq)} '{pq.Why}'");
        // nothing inside the fence: 'nothing to pick' goes upward with the build's note (the ends past the fence said)
        var gn = G(0f, 0f, 0f); gn.BlindNote = "기억한 탐색 끝 4곳 가운데 3곳을 봤고 벽 16개·걷기 80칸 안에서 팔 수 있는 길 없음, 목적지에서 멀어지는 끝 1곳은 헤맴 상한 밖이라 뺌";
        var pn = new MoveRunState(735).Decide(L(Ctl("wait")), gn, P);
        Program.Check(pn.Nothing && pn.Replan && pn.ReplanReason.Contains("못 본 곳 파기 0번 해 봄(" + gn.BlindNote + ")"),
            "MVG 호스트문채집 검수 1 M2: no end inside the fence — 'nothing to pick' is said upward, with the ends left out past the fence: " + pn.ReplanReason);
        // the refusals: let go only after a whole round (the last build's queue ran out)
        var mem = new List<(int x, int y, float until, int r)> { (1, 0, 10f, 0), (2, 0, 100f, 0) };
        int k0 = MoveBlindRules.ForgetRefused(mem, 50f, false); int c0 = mem.Count;
        int k1 = MoveBlindRules.ForgetRefused(mem, 50f, true); int c1 = mem.Count;
        Program.Check(k0 == 0 && c0 == 2 && k1 == 1 && c1 == 1 && mem[0].x == 2 && MoveBlindRules.ForgetRefused(null, 50f, true) == 0,
            $"MVG 호스트문채집 검수 1 M2: a refusal past RefusedSeconds stays until a whole round was seen, then it goes (the fresher one stays): {k0}/{c0} {k1}/{c1}");
        // wiring
        string ex = NoProgressTests.Src("AIBrain.Candidates.Explore.cs"), ms = NoProgressTests.Src("AIBrain.BlindDig.cs");
        Program.Check(ex.Contains("MoveBlindRules.ForgetRefused(S._blindAvoid, tnow, S._blindRound);") && !ex.Contains("S._blindAvoid.RemoveAll(")
            && ex.Contains("if (qi < 0) { ranOut = true; break; }") && ex.Contains("if (blind) { MoveBlindRules.RoundAfter(ranOut, added, tnow, ref st._blindRound, ref st._blindOpenSince); st._blindOpen = !st._blindRound; }")
            && ex.Contains("(bq != null && bq.Fenced > 0 ? $\", 목적지에서 멀어지는 끝 {bq.Fenced}곳은 헤맴 상한 밖이라 뺌\" : \"\")")
            && ms.Contains("? run.St.BuildFence(dest.x, dest.y, bodyLine, P) : MoveBlindRules.FenceLine(bodyLine, bodyLine, P);") && ms.Contains("run.St != null && run.GoalRev == AIGoals.GoalRevision")
            && MoveBlindRules.BuildQueue(new List<(int, int, int, int)> { (0, 0, 4, 1), (10, 0, 1, 1) }, 0, 0, P, null, true, 10, 0, 4).Fenced == 1,
            "MVG 호스트문채집 검수 1 M2 wiring: the build lets the refusals go after a whole round, leaves the ends past the rules' fence out of both orders and says how many");
    }

    // 막힘 말 나누기 (사용자 결정 2026-11-15 "막힘 말 나누기 하자"; gpt막힘조사 findings.md ③ · ④-2): the exit not found again after
    // the map was analysed anew is its own halt with its own words (no wall or collision was read); the upward fact says the
    // map verdict's range for 'dig to new ground'
    static void BlockedWords()
    {
        // 1 the halt kind and words: the crossing's re-find failing is Relost, not Blocked; an older 'blocked' sentence stays Blocked
        Program.Check(MoveRunState.HaltOf("gone:(3,4)", AITravelRules.RelostReason, true) == MoveHalt.Relost && MoveRunState.HaltWords(MoveHalt.Relost) == "지도가 바뀌어 고른 출구를 다시 못 찾음"
            && !AITravelRules.RelostReason.Contains("막히") && AITravelRules.RelostReason.Contains("벽·막힘을 확인한 것은 아님")
            && MoveRunState.HaltOf("gone:(3,4)", "고른 출구가 건너는 중에 막히거나 다르게 보임. 다른 출구는 실행 쪽(이동 규칙·채집 스크립트, 그 밖의 목표면 판단기)이 다시 고름.", true) == MoveHalt.Blocked
            && MoveRunState.HaltWords(MoveHalt.Blocked) == "건너는 중 출구가 막힘",
            "MVG 막힘 말 1: the exit not found again after the map changed is MoveHalt.Relost with its own words (no '막힘'); the older blocked sentence is still Blocked");
        // 2 the travel skill says it so, and the other 'blocked' words that read no wall: the reserved exit gone from the analysis, the seen side
        string tv = NoProgressTests.Src("AITravel.cs");
        Program.Check(tv.Contains("return Halt(server, AITravelRules.RelostHalt, \"gone:\" + _crossing.Gate, AITravelRules.RelostReason);")
            && !tv.Contains("\"고른 출구가 막힘\"") && !tv.Contains("막힘 또는 모양이 바뀜") && tv.Contains("(모양이 바뀜, 벽·막힘을 확인한 것은 아님)")
            && !tv.Contains("\"고른 쪽 끝이 막힘\"") && tv.Contains("passages.Count == 0 ? \"고른 쪽 끝에 이어지는 통로 없음\" : \"고른 쪽 끝에서 통로가 여럿\"")
            && tv.Contains("\"선택한 통로가 지금 막힘\""),
            "MVG 막힘 말 2: AITravel says the re-find failure with the Relost words; the reserved exit gone from the analysis and the seen side no longer say '막힘'; the walkable check's real '막힘' stays");
        // 3 the upward fact: the map verdict's range (its constants) and the blind digs tried
        var p3 = new MoveRunState(601).Decide(L(Ctl("wait")), Ex(0f, 0f, 0f), P);
        var st4 = new MoveRunState(602); st4.Decide(L(Exit(4, 0, 0, 0, 0, known: true)), Ex(0f, 0f, 0f), P); st4.StallSteps = P.MaxSelfSteps + 1;
        var p4 = st4.Decide(L(Exit(4, 0, 0, 0, 0, known: true)), Ex(1f + P.ReplanGapSeconds, 0f, 0f), P);
        string range = $"지도 판정(본 땅까지 벽 {AIExploreJudge.DigMaxWalls}개·걸음 포함 {AIExploreJudge.DigMaxSteps}칸 안)으로 파서 갈 새 곳 없음";
        Program.Check(p3.Replan && p3.ReplanReason.StartsWith("탐험: 본 땅 둘레에 걸어서 갈 새 곳 없음, " + range, StringComparison.Ordinal) && p3.ReplanReason.Contains("못 본 곳 파기 0번 해 봄")
            && p4.Replan && p4.ReplanReason.Contains(range) && range.Contains("벽 4개·걸음 포함 30칸"),
            $"MVG 막힘 말 3: the upward fact says the verdict's range (벽 {AIExploreJudge.DigMaxWalls}·{AIExploreJudge.DigMaxSteps}칸) and the blind digs tried — nothing to pick / no progress: '{p3.ReplanReason}' / '{p4.ReplanReason}'");
    }

    // 못 본 곳 파기 재검수 K3 · K4 (HEAD 결정): the build's plan order as one scene table (the fourth order defect: every scene at once).
    // The build is the loop of AIBrain.DigOutSteps blind: the queue (main, near, main, near), at most DigOutPlanTries plans and
    // DigOutChoices offered in plan order; an end refused by the limits is remembered alone (K2: radius 0) for the next builds.
    // Returns the build (1-based) at which the first choice is offered (0: none in maxBuilds) and the choices of that build in order.
    // 호스트문채집 검수 1 M2: with the clock — build b at b * every seconds, a refusal remembered RefusedSeconds (AIBrain.BlindAvoid:
    // MoveBlindRules.ForgetRefused, let go only after a build whose queue ran out; roundHold false: on its own clock, as before) — and
    // the dest step's fence (fence: MoveBlindRules.FenceLine; -1 none). every 0: the clock stands (the refusals stay, as the table had it)
    // 호스트문채집 검수 2 N1·N2: the round closes as the build closes it (MoveBlindRules.RoundAfter: ran out or offered; closeOnOffer false:
    // ran out only, the commit before); openFor — each build that offered nothing, how long its round was open then (MoveRunFacts.
    // BlindRoundFor; -1: closed); planLog — (build, end) of every plan; keepGoing — the rules pick none: the builds go on to maxBuilds
    // (the first build that offered is returned)
    static int BlindBuilds(List<(int x, int y, int novelty, int cost)> ends, bool hasDest, float dx, float dy, Func<int, bool> fits, int maxBuilds, out List<int> offered,
        float every = 0f, float fence = -1f, bool roundHold = true, bool closeOnOffer = true, List<float> openFor = null, List<(int b, int i)> planLog = null, bool keepGoing = false)
    {
        var memory = new List<(int x, int y, float until, int r)>(); offered = new List<int>(); bool round = false; float openSince = -1f; int first = 0;
        for (int b = 1; b <= maxBuilds; b++)
        {
            float now = b * every;
            MoveBlindRules.ForgetRefused(memory, now, round || !roundHold);
            var avoid = memory.ConvertAll(m => (m.x, m.y, m.r));
            var q = new MoveBlindRules.Queue(MoveBlindRules.NearOrder(ends, 0, 0, P, avoid, hasDest, dx, dy, fence), MoveBlindRules.Pick(ends, 0, 0, hasDest, dx, dy, P, avoid, fence));
            int plans = 0; offered = new List<int>(); bool ranOut = false;
            for (; ; )
            {
                int i = q.Next();
                if (i < 0) { ranOut = true; break; }
                if (offered.Count >= AINoProgress.DigOutChoices || plans >= AINoProgress.DigOutPlanTries) break;
                plans++; q.Planned(); planLog?.Add((b, i));
                if (fits(i)) offered.Add(i); else memory.Add((ends[i].x, ends[i].y, now + MoveBlindRules.RefusedSeconds, MoveBlindRules.RefuseRadius(false)));
            }
            MoveBlindRules.RoundAfter(ranOut, closeOnOffer ? offered.Count : 0, now, ref round, ref openSince);
            if (offered.Count == 0) openFor?.Add(round ? -1f : now - openSince);
            if (offered.Count > 0 && first == 0) first = b;
            if (offered.Count > 0 && !keepGoing) return b;
        }
        return first;
    }
    static void BlindScenes()
    {
        var table = new List<string>(); bool all = true;
        void Row(string scene, bool ok, string got) { table.Add($"{(ok ? "OK" : "FAIL")} {scene}: {got}"); all &= ok; }
        List<(int x, int y, int novelty, int cost)> Band(int n) { var e = new List<(int x, int y, int novelty, int cost)>(); for (int i = 0; i < n; i++) { int m = 81 + i % 16; int y = i / 16; e.Add((m - y, y, 20, 90 + i)); } return e; }
        // ① a far band refused by the walked-tiles limit (Manhattan 81~96, Novelty 20) and a near end that fits
        foreach (int n in new[] { 40, 100 })
        {
            var e = Band(n); e.Add((-6, 0, 5, 40)); int near = e.Count - 1;
            int b = BlindBuilds(e, false, 0f, 0f, i => i == near, 60, out var off);
            Row($"① explore band {n} + near (-6,0)", b == 1 && off.Count == 1 && off[0] == near, $"build {b}, offered [{string.Join(",", off)}]");
            var e2 = Band(n); e2.Add((6, 0, 5, 40)); int near2 = e2.Count - 1;
            int b2 = BlindBuilds(e2, true, 200f, 0f, i => i == near2, 60, out var off2);
            Row($"① dest (200,0) band {n} + near toward (6,0)", b2 == 1 && off2.Count == 1 && off2[0] == near2, $"build {b2}, offered [{string.Join(",", off2)}]");
            // the near end behind the body (206 > 200 + 4 from the destination): not a near end — the main order reaches it once the band is used up
            int b3 = BlindBuilds(e, true, 200f, 0f, i => i == near, 60, out var off3);
            Row($"① dest (200,0) band {n} + near behind (-6,0) [recorded]", b3 == (n + 3) / 4 + 1 && off3.Count == 1 && off3[0] == near, $"build {b3} (4 plans a build on the band first), offered [{string.Join(",", off3)}]");
        }
        // ② the review's K4 scene: body (0,0), destination (60,0); N1 (-3,0), N2 (0,3), D (8,0) all fit — D is offered and first
        var k4 = new List<(int x, int y, int novelty, int cost)> { (-3, 0, 4, 20), (0, 3, 4, 21), (8, 0, 4, 40) };
        int bk = BlindBuilds(k4, true, 60f, 0f, i => true, 5, out var ok4);
        Row("② K4 N1 (-3,0) · N2 (0,3) · D (8,0), dest (60,0)", bk == 1 && ok4.Count == 2 && ok4[0] == 2 && ok4[1] == 0, $"build {bk}, offered [{string.Join(",", ok4)}] (2 = D first, then N1)");
        // ③ the ends toward the destination refused by the limits, only a near one on the other side fits (not a near end: 65 > 60 + 4)
        var r3 = new List<(int x, int y, int novelty, int cost)> { (20, 0, 4, 60), (25, 1, 4, 70), (30, 0, 4, 80), (-5, 0, 4, 20) };
        int b3a = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out var o3a);
        var r3b = new List<(int x, int y, int novelty, int cost)> { (20, 0, 4, 60), (25, 1, 4, 70), (30, 0, 4, 80), (33, 2, 4, 85), (36, 0, 4, 90), (-5, 0, 4, 20) };
        int b3b = BlindBuilds(r3b, true, 60f, 0f, i => i == 5, 5, out var o3b);
        Row("③ dest (60,0): 3 toward refused, (-5,0) behind fits [recorded]", b3a == 1 && o3a.Count == 1 && o3a[0] == 3, $"build {b3a}, offered [{string.Join(",", o3a)}] — dug behind (main order's last), not 'nothing to pick'");
        Row("③ dest (60,0): 5 toward refused, (-5,0) behind fits [recorded]", b3b == 2 && o3b.Count == 1 && o3b[0] == 5, $"build {b3b}, offered [{string.Join(",", o3b)}] — the refusals remembered, the next build reaches it");
        // ④ exploration: a far end with much not-seen ground (30,0) Novelty 25 and near small gaps (2,0) · (0,2) Novelty 2, all fit — the far one first
        var e4 = new List<(int x, int y, int novelty, int cost)> { (2, 0, 2, 10), (0, 2, 2, 11), (30, 0, 25, 70) };
        int b4 = BlindBuilds(e4, false, 0f, 0f, i => true, 5, out var o4);
        Row("④ explore (30,0) N25 + (2,0)·(0,2) N2", b4 == 1 && o4.Count == 2 && o4[0] == 2 && o4[1] == 0, $"build {b4}, offered [{string.Join(",", o4)}] (2 = the wide one first)");
        // ⑤ the K2 scene: A (60,0) nearest the destination (100,0) refused by the walls limit, B (55,0) fits — B; A with no way hides B
        var k2 = new List<(int x, int y, int novelty, int cost)> { (60, 0, 4, 200), (55, 0, 4, 150) };
        int b5 = BlindBuilds(k2, true, 100f, 0f, i => i == 1, 5, out var o5);
        var heap = MoveBlindRules.Pick(k2, 0, 0, true, 100f, 0f, P, new List<(int x, int y, int r)> { (60, 0, MoveBlindRules.RefuseRadius(true)) });
        Row("⑤ K2 A (60,0) walls 17 / B (55,0), dest (100,0)", b5 == 1 && o5.Count == 1 && o5[0] == 1 && heap.Count == 0, $"build {b5}, offered [{string.Join(",", o5)}]; A with no way: Pick [{string.Join(",", heap)}]");
        // ⑥ 호스트문채집 검수 1 M2: the clock runs (a build every 5 s, a refusal remembered 60 s) — 100 ends toward the destination (200,0)
        // refused by the limits, (-6,0) behind fits (206: inside the fence 200 + 16). The refusals let go only after a whole round: the
        // 26th build offers it; on their own clock (before) the first refused came back first and it was never planned
        var m2e = Band(100); m2e.Add((-6, 0, 5, 40)); int m2behind = m2e.Count - 1;
        float m2f = MoveBlindRules.FenceLine(200f, 200f, P);
        var m2open = new List<float>();
        int m2b = BlindBuilds(m2e, true, 200f, 0f, i => i == m2behind, 60, out var m2o, every: 5f, fence: m2f, openFor: m2open);
        int m2old = BlindBuilds(m2e, true, 200f, 0f, i => i == m2behind, 60, out _, every: 5f, fence: m2f, roundHold: false);
        // 호스트문채집 검수 2 N2: the 25 builds before it offer nothing with the round open (0 … 120 s, within RoundWaitSeconds) — the rules
        // say no 'nothing to pick' at any of them (they wait for the next build)
        bool m2quiet = m2open.Count == 25 && m2open.TrueForAll(m2v => m2v >= 0f && m2v <= MoveBlindRules.RoundWaitSeconds) && m2open[0] == 0f && m2open[24] == 120f
            && m2open.TrueForAll(m2v => { var m2g = G(m2v, 0f, 0f, dx: 200f); m2g.BlindRoundFor = m2v; var m2p = new MoveRunState(741).Decide(L(Ctl("wait")), m2g, P); return !m2p.Nothing && !m2p.Replan; });
        Row("⑥ M2 dest (200,0): 100 toward refused + (-6,0) behind, a build every 5 s", m2f == 216f && m2b == 26 && m2o.Count == 1 && m2o[0] == m2behind && m2old == 0 && m2quiet,
            $"fence {m2f}, build {m2b}, offered [{string.Join(",", m2o)}]; refusals let go on their own clock (before): build {m2old} (0 = never); round open before it [{string.Join(",", m2open)}] — nothing said upward {m2quiet}");
        // ⑦ M2: an end behind past the fence is never planned — the body came to 40 before and stands at 60 now (fence max(40 + 16, 60) = 60,
        // (-5,0) is 65); the ends toward refused, nothing offered (the queue runs out: 'nothing to pick' goes up, BlindFence). With the
        // nearest 60 (fence 76) the same end is planned and offered (③)
        float m2f7 = MoveBlindRules.FenceLine(40f, 60f, P), m2f7b = MoveBlindRules.FenceLine(60f, 60f, P);
        int m2b7 = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out _, every: 5f, fence: m2f7);
        int m2b7b = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out var m2o7b, every: 5f, fence: m2f7b);
        var m2p7 = MoveBlindRules.Pick(r3, 0, 0, true, 60f, 0f, P, (List<(int x, int y, int r)>)null, m2f7);
        var m2n7 = MoveBlindRules.NearOrder(r3, 0, 0, P, null, true, 60f, 0f, m2f7);
        Row("⑦ M2 dest (60,0): (-5,0) behind past the fence (nearest 40, body 60)", m2f7 == 60f && m2b7 == 0 && m2p7.Count == 3 && !m2p7.Contains(3) && !m2n7.Contains(3)
            && MoveBlindRules.FencedOut(r3, 0, 0, P, true, 60f, 0f, m2f7) == 1 && MoveBlindRules.FencedOut(new List<(int x, int y, int novelty, int cost)> { (-200, 0, 4, 20) }, 0, 0, P, true, 60f, 0f, m2f7) == 0 && m2f7b == 76f && m2b7b == 1 && m2o7b.Count == 1 && m2o7b[0] == 3,
            $"fence {m2f7}: build {m2b7}, Pick [{string.Join(",", m2p7)}], near [{string.Join(",", m2n7)}]; fence {m2f7b}: build {m2b7b}, offered [{string.Join(",", m2o7b)}]");
        // ⑧ M2: the K4 scene ② with D refused — N1 (-3,0), 3 tiles behind the body (63 from the destination: inside the fence 76), is offered first
        float m2f8 = MoveBlindRules.FenceLine(60f, 60f, P);
        int m2b8 = BlindBuilds(k4, true, 60f, 0f, i => i != 2, 5, out var m2o8, every: 5f, fence: m2f8);
        Row("⑧ M2 K4 ② D (8,0) refused, dest (60,0)", m2b8 == 1 && m2o8.Count == 2 && m2o8[0] == 0 && m2o8[1] == 1 && MoveBlindRules.InFence(-3, 0, true, 60f, 0f, m2f8),
            $"build {m2b8}, offered [{string.Join(",", m2o8)}] (0 = N1 behind first, inside the fence {m2f8})");
        // ⑨ 호스트문채집 검수 2 N1: an exploration — every build offers the two near ends (they fit) and the rules pick neither, the far band
        // is refused. The round closes at every offer, so a refusal lets go after RefusedSeconds: band end 0 (refused at build 1, 5 s) is
        // planned again at build 13 (65 s). Closed by running out only (the commit before) it was never planned again
        var m2e9 = Band(40); m2e9.Add((-6, 0, 5, 40)); m2e9.Add((0, -6, 5, 41)); int m2n9 = m2e9.Count - 2;
        var m2log9 = new List<(int b, int i)>(); var m2log9old = new List<(int b, int i)>();
        int m2b9 = BlindBuilds(m2e9, false, 0f, 0f, i => i >= m2n9, 20, out var m2o9, every: 5f, planLog: m2log9, keepGoing: true);
        BlindBuilds(m2e9, false, 0f, 0f, i => i >= m2n9, 20, out _, every: 5f, closeOnOffer: false, planLog: m2log9old, keepGoing: true);
        string m2z9 = string.Join(",", m2log9.FindAll(m2x => m2x.i == 0).ConvertAll(m2x => m2x.b)), m2z9old = string.Join(",", m2log9old.FindAll(m2x => m2x.i == 0).ConvertAll(m2x => m2x.b));
        Row("⑨ N1 explore: two near ends offered every build, never picked; band 40 refused, a build every 5 s", m2b9 == 1 && m2o9.Count == 2 && m2z9 == "1,13" && m2z9old == "1",
            $"first offer at build {m2b9}; band end 0 planned at builds [{m2z9}] (round closed by running out only: [{m2z9old}])");
        // the queue itself: main, near, main, near; an end in both once; a skipped end keeps the turn
        var qq = new MoveBlindRules.Queue(new List<int> { 3, 1, 2 }, new List<int> { 1, 0, 4 });
        var got = new List<int>(); for (int i; (i = qq.Next()) >= 0;) { got.Add(i); qq.Planned(); }
        var qs = new MoveBlindRules.Queue(new List<int> { 3, 1 }, new List<int> { 0, 4 });
        int s1 = qs.Next(); int s2 = qs.Next(); qs.Planned(); int s3 = qs.Next();
        Row("queue main 1,0,4 / near 3,1,2", string.Join(",", got) == "1,3,0,2,4" && s1 == 0 && s2 == 4 && s3 == 3, $"[{string.Join(",", got)}]; skip keeps the turn: {s1},{s2},{s3}");
        Program.Check(all, "MVG 못 본 곳 파기 장면 표 (재검수 K3 · K4):\n    " + string.Join("\n    ", table));
    }

}
