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
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Unity.Mathematics;

public static class MoveGotoTests
{
    // left out for the key at t: the leave-out table or the failure memory (by its time)
    static bool X(MoveRunState s, string k, float t) => s.Excluded(k, t) || s.WayLeftOut(k, t);
    static readonly MoveRunParams P = MoveRunParams.Default;
    static CompilationUnitSyntax[] TunnelTrees() => new[]
    {
        RoslynRules.Parse("AITunnel.cs"), RoslynRules.Parse("AITunnel.Batch.cs"), RoslynRules.Parse("AITunnel.Job.cs")
    };
    static PropertyDeclarationSyntax FindProp(SyntaxNode root, string name)
        => root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name);
    static FieldDeclarationSyntax FindField(SyntaxNode root, string name)
        => root.DescendantNodes().OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name));

    static MoveRunRow Walk(int x, int y, int steps = 20, int walls = 0, string key = null)
    {
        string k = key ?? $"dig:{x},{y}";
        return new MoveRunRow { Kind = "dig", Key = k, ExKey = k, X = x, Y = y, Dist = steps, Progress = true, Dest = true, DestSteps = steps, DestWalls = walls };
    }
    static MoveRunRow Exit(int gx, int gy, int path, int fx, int fy, bool known = false)
    {
        string key = $"travel:area:1:{gx},{gy}";
        var r = new MoveRunRow { Kind = "explore", Key = key, ExKey = MoveRunState.ExKeyOf("explore", key, gx, gy), Dist = 3, X = gx, Y = gy, GateSteps = 3, Path = path,
            ExitMark = known ? AIExploreJudge.ExitKnown : AIExploreJudge.ExitNew, Visits = 0 };
        if (!known) { r.FX = fx; r.FY = fy; r.HasFrontier = true; }
        return r;
    }
    static MoveRunRow Dig(int x, int y) => new MoveRunRow { Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Dist = 6f, X = x, Y = y, DigMark = AIExploreJudge.DigNew, Path = 9 };
    static MoveRunRow Ctl(string kind, string key = null, bool progress = false) => new MoveRunRow { Kind = kind, Key = key ?? kind, ExKey = key ?? kind, Progress = progress };
    static MoveRunFacts G(float now, float x, float y, GoalKind step = GoalKind.Goto, float dx = 60f, float dy = 0f, string running = "", int seen = 100,
        bool tidy = false, float enemy = -1f, bool hasDest = true)
        => new MoveRunFacts { Step = step, Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, EnemyDist = enemy, RunningKey = running, SeenCells = seen,
            HasDest = hasDest, DestX = dx, DestY = dy, DestLabel = "시험 장소", TidyOwed = tidy };
    static List<MoveRow> L(params MoveRow[] r) => new List<MoveRow>(r);
    static string K(List<MoveRow> rows, MovePick p) => p.Index < 0 ? "none" : rows[p.Index].Key;

    public static void Run()
    {
        FightGate(); Registry(); DestWalk(); TowardDest(); Blocked(); Explosive(); Grave(); Progress(); Tidy(); Defer(); Wiring();
        Review1(); Review2(); Review3(); RoundKeep(); HostDoor(); Review4(); Drift(); Drift2(); BlindDig(); BlindDig2(); BlindDig3(); BlindScenes(); BlockedWords(); TeamDoor(); HostDoorGather(); HostDoorOwed(); HostDoorEveryWalk(); TeamDoorWorld(); BlindFence(); BlindPendingTimeout(); Review2Fix(); HeldWalk(); DestRestNotify(); DestTakeoverMatch(); DangerWaitRouteAndStop(); FledDetourAndNearbyOwnGrave();
    }

    static void Registry()
    {
        Program.Check(MoveStepRules.It.Owns(GoalKind.Goto) && MoveStepRules.It.Owns(GoalKind.Home) && MoveStepRules.It.Owns(GoalKind.Grave) && MoveStepRules.It.Owns(GoalKind.Explore) && MoveStepRules.It.Owns(GoalKind.Follow),
            "MVG registry: explore, goto, home, grave, and follow are owned by the move rules");
        // design 7장 커밋 5: "아는 길 없는 가기에서 파기 줄이 나온다 / 길이 있거나 걷는 중이면 파기 줄이 없다"
        Program.Check(MoveStepRules.DestDigs(true, GoalKind.Goto, false, false) && MoveStepRules.DestDigs(true, GoalKind.Home, false, false) && MoveStepRules.DestDigs(true, GoalKind.Grave, false, false),
            "MVG 2-0: a goto / home / grave step the move rules are in charge of with no walk to the destination gets the map verdict's dig choices");
        Program.Check(!MoveStepRules.DestDigs(true, GoalKind.Goto, true, false) && MoveStepRules.DestDigs(true, GoalKind.Goto, true, true),
            "MVG 2-0: with a walk to the destination in the build no dig choices are made (the cost of todo 137 (5) is not added) — unless the rules want a way out");
        Program.Check(!MoveStepRules.DestDigs(false, GoalKind.Goto, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Explore, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Follow, false, false) && !MoveStepRules.DestDigs(true, GoalKind.Gather, false, false),
            "MVG 2-0 (off = as before): not while the move rules are not in charge (a fight, a list), not for the exploration step (its own branch) or any other step");
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        bool hasGuard = ex.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "wantExplore")
            && RoslynRules.HasIdentifier(i.Condition, "TunnelSkill") && RoslynRules.HasIdentifier(i.Condition, "canMine")
            && i.Statement.DescendantNodesAndSelf().OfType<ReturnStatementSyntax>().Any());
        int gatherSpan = RoslynRules.MemberAccessSpan(ex, "AIBrain.GatherScriptInCharge");
        int destSpan = RoslynRules.CallSpan(ex, "AIBrain.MoveScriptDestDigs");
        int digOutSpan = RoslynRules.CallSpan(ex, "DigOutSteps");
        Program.Check(hasGuard && gatherSpan >= 0 && destSpan > gatherSpan && digOutSpan > destSpan,
            "MVG 2-0 wiring: the branch sits beside the gather script's and calls the same JudgeDigs — which makes nothing while a walk (TunnelSkill) runs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var destDigs = RoslynRules.FindMethod(ms, "MoveScriptDestDigs");
        var wayOut = FindProp(ms, "MoveScriptWayOut");
        Program.Check(RoslynRules.HasCall(destDigs, "MoveStepRules.DestDigs")
            && RoslynRules.HasIdentifier(destDigs, "MoveScriptInCharge") && RoslynRules.HasIdentifier(destDigs, "MoveScriptWayOut")
            && RoslynRules.HasCall(destDigs, "lCraft.Exists") && RoslynRules.HasStringLiteral(destDigs, "dig", false)
            && RoslynRules.HasMemberAccess(destDigs, ".progress") && RoslynRules.HasMemberAccess(destDigs, ".exploreDig") && RoslynRules.HasMemberAccess(destDigs, ".digOut")
            && RoslynRules.HasCall(wayOut, "_msRuns.TryGetValue") && RoslynRules.HasMemberAccess(wayOut, ".PreferDig"),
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
        var f3 = G(0f, 0f, 0f); f3.DestJudged = true;
        var p3 = st3.Decide(L(Ctl("wait")), f3, P);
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
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var cs = RoslynRules.Parse("AIBrain.Candidates.cs");
        bool exZero = ex.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIWallData.RiskText") && RoslynRules.HasAssignmentTo(i.Statement, "h"));
        bool msMark = ms.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "c.digExplosive") && RoslynRules.HasAssignmentTo(i.Statement, "r.Explosive"));
        bool csRound = cs.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIDetonateRules.AvoidWayOk")
            && RoslynRules.HasAssignmentTo(i.Statement, "c.digAvoidExplosive") && RoslynRules.HasAssignmentTo(i.Statement, "risk"));
        Program.Check(exZero && msMark && RoslynRules.HasAssignmentTo(cs, "c.digExplosive") && csRound,
            "MVG 2-0 wiring: the new branch's digs are the map verdict's (an explosive wall is never crossed), a planned way over one sets digExplosive unless a way round was found — the rules leave the marked ones out");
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
        // Approaching via dig: switches immediately to M-목적지도착동작 once the step's grave becomes reachable.
        var stSwitch = new MoveRunState(63);
        var pApproach = stSwitch.Decide(L(Walk(5, 1, 8, key: "dig:5,1"), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Grave, 5f, 0f), P);
        var pOpen = stSwitch.Decide(L(Ctl("continue", "dig:5,1", true), grave, Ctl("wait")), G(2f, 4f, 0f, GoalKind.Grave, 5f, 0f, running: "dig:5,1"), P);
        Program.Check(pApproach.Rule == "M-목적지로" && pOpen.Index == 1 && pOpen.Rule == "M-목적지도착동작" && stSwitch.CommitRunKey == "grave:77",
            $"MVG 2-5 2 (dig->grave switch): reachable step grave preempts running approach dig: approach={pApproach.Rule}, open={pOpen.Rule}({pOpen.Index})");
    }

    static void Progress()
    {
        // 2-0: a destination walk that brings the body no nearer for StallSeconds is left out (then new ground toward it)
        var st = new MoveRunState(71);
        st.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        var cont = Ctl("continue", "dig:58,0", true);
        MoveRunPick last = null;
        for (float t = 5f; t <= 35f && (last == null || !last.Why.Contains("자체 복구")); t += 5f) last = st.Decide(L(cont, Exit(3, 0, 25, 40, 0)), G(t, 0f, (t % 10f == 0f) ? 1f : 0f, running: "dig:58,0"), P);
        Program.Check(st.StallSteps == 1 && X(st, "dig:58,0", 36f) && last.Rule == "M-목적지쪽탐험" && last.Why.Contains("자체 복구 1단계"),
            $"MVG 2-0: no nearer for 30 s — the walk is left out 60 s (self-recovery) and new ground toward the destination is tried: {last.Rule} steps {st.StallSteps}");
        var st2 = new MoveRunState(72);
        st2.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        MoveRunPick l2 = null;
        for (float t = 5f; t <= 60f; t += 5f) l2 = st2.Decide(L(cont), G(t, t * 0.6f, 0f, running: "dig:58,0"), P);
        Program.Check(st2.StallSteps == 0 && l2.Rule == "M-가던길계속", $"MVG 2-0: getting nearer by more than ArriveGainTiles is progress — the walk goes on: {l2.Rule} steps {st2.StallSteps}");
        // 검수 1 K1: the progress of a destination step as the state keeps it (NewProgressAt moves at a look that is progress) — nearer by
        // more than 2 tiles, the running walk's plan shorter, a wall broken, a new cell; not 12 tiles moved sideways
        MoveRunFacts W(float t, float x, float y, int left, int mined = 0) { var g = G(t, x, y, running: "dig:58,0"); g.WalkLeft = left; g.WallsMined = mined; return g; }
        MoveRunFacts R(float t, float x, float y, int seen = 100) => G(t, x, y, running: "dig:58,0", seen: seen);
        bool Prog(MoveRunFacts first, MoveRunFacts later) { var s = new MoveRunState(73); s.Decide(L(cont), first, P); s.Decide(L(cont), later, P); return s.NewProgressAt == later.Now; }
        bool nearer = Prog(R(0f, 0f, 0f), R(1f, 3f, 0f)), sideways = Prog(R(0f, 0f, 0f), R(1f, 0f, 14f)), newCell = Prog(R(0f, 0f, 0f, seen: 10), R(1f, 0f, 0f, seen: 11));
        bool planShorter = Prog(W(0f, 0f, 0f, 100), W(5f, 0f, 4f, 96)), wallBroken = Prog(W(0f, 0f, 0f, 100, 1), W(5f, 0f, 0f, 100, 2)), planBarely = Prog(W(0f, 0f, 0f, 100), W(5f, 0f, 4f, 99));
        Program.Check(nearer && !sideways && newCell && planShorter && wallBroken && !planBarely,
            $"MVG 2-0 (검수 1 K1): the state's progress of a destination step — nearer by more than 2 tiles, the running walk's plan shorter by more than 2 or a wall more broken, a new cell; not 12 tiles moved sideways (nearer={nearer} sideways={sideways} cell={newCell} plan={planShorter} wall={wallBroken} barely={planBarely})");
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
        var gr = RoslynRules.Parse("AIGrave.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var inv = RoslynRules.Parse("AIInventory.cs");
        var holds = RoslynRules.FindMethod(ms, "MoveScriptGraveTidyHolds");
        bool grCalls = gr.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIBrain.MoveScriptGraveTidyHolds")
            && i.Statement.DescendantNodes().OfType<ReturnStatementSyntax>().Any(r => r.Expression?.ToString() == "false"));
        bool holdsGate = holds.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "MoveScriptInCharge") && RoslynRules.HasMemberAccess(i.Condition, "GoalKind.Grave"));
        Program.Check(grCalls && holdsGate
            && RoslynRules.HasCall(holds, "AIInventoryBulk.Moves") && RoslynRules.HasStringLiteral(holds, "sort_bag", false)
            && RoslynRules.HasMemberAccess(holds, ".GraveTidyHoldSeconds")
            && RoslynRules.HasStringLiteral(inv, "정렬할 가방 물품(핫바 밖)이 2개 미만", false),
            "MVG 바꿈 2 wiring: the grave step's end waits for the sort only with the move rules on that step (off: as before), only when the bag tree's sort is offered (fewer than 2 items outside the hotbar: not), at most GraveTidyHoldSeconds");
        Program.Check(RoslynRules.HasCall(ms, "AIInventoryBulk.Moves") && RoslynRules.HasStringLiteral(ms, "sort_bag", false)
            && RoslynRules.HasCall(ms, "MoveTidyRules.Restore") && RoslynRules.HasCall(ms, "AIInventory.CarriedSlots")
            && RoslynRules.HasCall(ms, "AIInventory.MenuMoves")
            && RoslynRules.HasMemberAccess(ms, "MoveRunState.TidyKeyHead") && RoslynRules.HasMemberAccess(ms, "SkillStatus.Cancelled"),
            "MVG 바꿈 2 wiring: the hotbar is read before the game's sort (the bag tree's sort_bag), what left it goes back by the bag menu's carried moves, and the sort's end lets the step end");
    }

    // 근접여러마리 설계 2.1 · 2.4: a second flight from the same spot — the exits whose way crosses the spot are left out until the
    // deferral ends, said upward once; the destination walk (a named place) goes on; a goto step keeps its rows after the deferral (no gate)
    static void Defer()
    {
        var m = new AIWayMemory();
        var st = new MoveRunState(121);
        var g0 = G(0f, 0f, 0f); g0.Way = m;
        st.Decide(L(Walk(58, 0, 40)), g0, P);
        m.NoteFlight(20f, 0f, CombatFleeCause.Health, 0.5f, FightSpotParams.Default);
        m.NoteFlight(20f, 0f, CombatFleeCause.Health, 1f, FightSpotParams.Default);
        var g = G(2f, 0f, 0f); g.Way = m;
        var rows = L(Walk(58, 0, 40), Exit(21, 2, 10, 30, 0), Exit(-3, 0, 25, 40, 0), Ctl("wait"));
        var p = st.Decide(rows, g, P);
        Program.Check(!X(st, "dig:58,0", 3f) && p.Rule == StepScriptState.RuleDangerWait && p.Replan && p.ReplanReason.Contains("두 번째 물러남") && !m.HasSay && p.Why.Contains("싸운 자리 근처라 뺀 선택지"),
            $"MVG fight spot [M-6]: a second flight — goto crossing the deferred danger zone waits via H-위험구역대기 and reports upward once: {p.Rule} / {p.ReplanReason}");
        var g2 = G(130f, 0f, 0f); g2.Way = m;
        var p2 = st.Decide(L(Exit(21, 2, 10, 30, 0), Ctl("wait")), g2, P);
        Program.Check(p2.Index == 0, $"MVG fight spot: a goto step takes the exit through the spot once the deferral is over (the gate is the exploring's): {p2.Rule}");
    }

    // 근접여러마리 설계 2.1 through MoveRunState.Decide: the gate opens at 74 % with a food R3 does not fit (FoodRation 58) and one food is
    // eaten before going back through the spot, once; a partial build keeps the last gate value
    static void FightGate()
    {
        var m = new AIWayMemory();
        m.NoteFlight(20f, 0f, CombatFleeCause.Health, 1f, FightSpotParams.Default);
        MoveRow Food() => new MoveRow { Kind = "eat", Key = "eat:FoodRation", ExKey = "eat:FoodRation", Heal = true, HealHp = 58 };
        var st = new MoveRunState(7);
        var g = G(10f, 0f, 0f, GoalKind.Explore); g.Way = m; g.Hp = 74;
        var rows = L(Exit(21, 2, 10, 30, 0), Food(), Ctl("wait"));
        var p = st.Decide(rows, g, P);
        var g2 = G(11f, 0f, 0f, GoalKind.Explore); g2.Way = m; g2.Hp = 74;
        var p2 = st.Decide(L(Exit(21, 2, 10, 30, 0), Food(), Ctl("wait")), g2, P);
        Program.Check(p.Index == 1 && p.Rule == "M-돌아가기전먹기" && p2.Index == 0 && m.LastGate,
            $"MVG fight gate: 74 % + FoodRation only — the gate opens (R3 fits nothing), one food before going back, then the exit through the spot: {p.Rule} / {p2.Rule}");
        m.LastGate = false;
        var st3 = new MoveRunState(8);
        var g3 = G(12f, 0f, 0f, GoalKind.Explore); g3.Way = m; g3.Partial = true;
        var p3 = st3.Decide(L(Exit(21, 2, 10, 30, 0), Ctl("wait")), g3, P);
        Program.Check(p3.Index != 0 && !m.LastGate, $"MVG fight gate S5: a partial build keeps the last gate (shut) even at 100 %: {p3.Rule}");
    }

    static void Wiring()
    {
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var tv = RoslynRules.Parse("AITravel.cs");
        var destRow = RoslynRules.FindMethod(ms, "MoveDestRow");
        bool guardedDestRow = ms.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "MoveRunState.DestWalkKey") && RoslynRules.HasCall(i.Statement, "MoveDestRow"));
        var judgeExits = FindProp(tv, "JudgeExits");
        Program.Check(guardedDestRow && RoslynRules.HasCall(destRow, "PlanC") && RoslynRules.HasCall(ms, "MoveRunState.IsDest"),
            "MVG wiring: a destination walk's row carries the build's cached plan — only at a goto / home / grave step");
        Program.Check(RoslynRules.HasMemberAccess(judgeExits, "GoalKind.Explore") && RoslynRules.HasMemberAccess(judgeExits, "AIBrain.MoveScriptInCharge"),
            "MVG 4-3 (impl-4 5장 2): the exits' verdicts widen to the steps the move rules are in charge of");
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
        Program.Check(p.Rule == "M-가던길계속" && st.StallSteps == 0 && !replan && !X(st, "dig:58,0", 61f),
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

        // K2 (탐침 B): the walk failed (left out 45 s) and only a known exit is near — notifies upward once with rest reason, never 'no known way'
        var stb = new MoveRunState(204);
        stb.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        stb.NoteEnd("dig:58,0", 1, "길 막힘", 1f, P);
        MoveRunPick pb = null; int replanCount = 0; string firstReason = "";
        for (int i = 0; i < 6; i++)
        {
            pb = stb.Decide(L(Walk(58, 0, 40), Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), G(2f + i * 3f, 0f, 0f), P);
            if (pb.Replan) { replanCount++; if (firstReason == "") firstReason = pb.ReplanReason; }
        }
        Program.Check(replanCount == 1 && !pb.Nothing && pb.Rule == "M-기다림" && pb.Why.Contains("아는 길 'dig:58,0'") && pb.Why.Contains("잠시 뺐고") && pb.DestRest.Contains("실패")
            && firstReason.Contains("시험 장소") && firstReason.Contains("실패") && firstReason.Contains("초 남음"),
            $"MVG 검수 1 K2 (탐침 B): the known way left out for a while — 1 upward notice with reason, waited for, not 'no known way': {pb.Rule} replans {replanCount} '{firstReason}'");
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

        // Destination dig reason describes balanced destination direction and dig/fill cost ordering.
        var pd = new MoveRunState(207).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), Dig(5, 5), Ctl("wait")), G(0f, 0f, 0f), P);
        Program.Check(pd.Rule == "M-목적지쪽파기" && pd.Why.Contains("목적지 방향·파기"), "MVG destination dig reason describes direction and cost ordering: " + pd.Why);

        // wiring
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var exs = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var tn = RoslynRules.Parse("AITunnelSkill.cs");
        var destRow = RoslynRules.FindMethod(ms, "MoveDestRow");
        bool digOutOthers = ms.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "c.digOut") && RoslynRules.HasMemberAccess(i.Condition, "c.digBlind")
            && RoslynRules.HasCall(i.Statement, "PlanC") && RoslynRules.HasCall(i.Statement, "MoveOthersOn"));
        Program.Check(!RoslynRules.HasIdentifier(exs, "MoveScriptOthersWall")
            && RoslynRules.HasCall(destRow, "MoveOthersOn") && !digOutOthers
            && RoslynRules.HasCall(ms, "AIWayLayer.PlacedWallCloser"),
            "MVG 사용자 결정 3 wiring: destination walks count placed walls via AIWayLayer.PlacedWallCloser and DigOutSteps unifies blind digs without a dead non-blind branch");
        var planNow = FindProp(tn, "PlanNow");
        var wallsMined = FindProp(tn, "WallsMined");
        bool walkFacts = ms.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "TunnelSkill") && RoslynRules.HasCall(i.Condition, "MoveRunState.DestWalkKey")
            && RoslynRules.HasMemberAccess(i.Condition, ".PlanNow")
            && RoslynRules.HasAssignmentTo(i.Statement, "f.WalkLeft")
            && RoslynRules.HasAssignmentTo(i.Statement, "f.WalkWallsLeft")
            && RoslynRules.HasAssignmentTo(i.Statement, "f.WallsMined"));
        Program.Check(RoslynRules.HasIdentifier(planNow, "_plan") && RoslynRules.HasIdentifier(wallsMined, "_wallsMined") && walkFacts,
            "MVG 검수 1 K1 wiring: while a destination walk runs its own plan (tiles left from the nearest plan tile, walls) and the walls it broke are the facts");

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
        Program.Check(pe.Index == 0 && pe.Rule == "M-목적지로" && !pe.Replan && !pe.Why.Contains("너머뿐") && pe.Why.Contains("놓인 벽을 피하는 길") && pe2.Rule == "M-가던길계속",
            $"MVG 재검수 K3 (탐침 E): home to a host base with its entrance open — the way round placed walls is walked, no false 'beyond … only': {pe.Rule}, {pe2.Rule} '{pe.Why}'");

        // wiring: AITunnel.cs only adds (closeWall null = as before), the walk takes ClosePlaced from AIWayLayer.WalkPolicy at Start
        var tns = TunnelTrees();
        var tsk = RoslynRules.Parse("AITunnelSkill.cs");
        var pol = RoslynRules.Parse("AIWayLayer.Policy.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        bool hasCloseCheck = tns.Any(t => t.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "closeWall") && RoslynRules.HasCall(i.Condition, "closeWall")
            && i.Statement.DescendantNodes().OfType<ReturnStatementSyntax>().Any(r => r.Expression?.ToString() == "-1")));
        bool hasMergeGuard = tns.Any(t => t.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "PlanBatch.MergeOff")
            && RoslynRules.HasIdentifier(i.Condition, "closeWall") && RoslynRules.HasIdentifier(i.Condition, "banFill")));
        bool hasSharedOff = tns.Any(t => t.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "closeWall") && RoslynRules.HasAssignmentTo(i.Statement, "useShared")));
        int closeWallParams = tns.Sum(t => t.DescendantNodes().OfType<ParameterSyntax>().Count(p =>
            p.Identifier.ValueText == "closeWall" && p.Default != null && p.Default.Value.ToString() == "null"
            && RoslynRules.Compact(p.Type) == "Func<int2,ObjectID,bool>"));
        bool dupCloseCall = tns.Any(t => t.DescendantNodes().OfType<BlockSyntax>().Any(b =>
            b.Statements.Count(st => RoslynRules.HasCall(st, "closeWall")) > 1));
        bool tskPlanHasClose = tsk.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "AITunnel.Plan")
            && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "closeWall" && RoslynRules.Compact(a.Expression) == "CloseWall")
            && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "banFill"));
        Program.Check(hasCloseCheck && hasMergeGuard && hasSharedOff && closeWallParams == 7 && !dupCloseCall
            && RoslynRules.HasCall(tsk, "AIWayLayer.WalkPolicy") && RoslynRules.HasCall(pol, "PlacedWallCloser") && tskPlanHasClose,
            "MVG 재검수 K3 wiring (off = as before): every planner entry gets an optional closeWall (null by default: the same cost, the same merged search), the walk takes ClosePlaced from AIWayLayer.WalkPolicy only at Start");
        var destRow = RoslynRules.FindMethod(ms, "MoveDestRow");
        var roundM = RoslynRules.FindMethod(ms, "MoveOthersRound");
        var roundOf = RoslynRules.FindMethod(ms, "MoveOthersRoundOf");
        bool roundPlanClose = roundOf.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "AITunnel.Plan")
            && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "closeWall"));
        bool destCallsRound = destRow.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "r.OthersWalls") && RoslynRules.HasCall(i.Statement, "MoveOthersRound"));
        Program.Check(!RoslynRules.HasIdentifier(ms, "CloseWallFor") && RoslynRules.HasStringLiteral(roundOf, "move.round", false)
            && roundPlanClose && RoslynRules.HasCall(roundM, "MoveOthersRoundOf") && destCallsRound,
            "MVG 재검수 K3 wiring: destination rows plan a round way with AIWayLayer.PlacedWallCloser");
    }

    // ---- 재검수 3 반영 (review-3.md K4 · 고치면 좋음)
    static void Review3()
    {
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var mr = RoslynRules.Parse("Core/AIMoveRun.cs");
        var roundM = RoslynRules.FindMethod(ms, "MoveOthersRound");
        var roundKept = RoslynRules.FindMethod(mr, "RoundKept");
        Program.Check(!RoslynRules.HasIdentifier(ms, "OthersPast")
            && !RoslynRules.HasStringLiteral(ms, "이동탐험 스크립트: 남의 벽을 지나와 같은 블록 다시 놓기")
            && RoslynRules.HasCall(roundM, "DigFillRules.KeepPlain")
            && RoslynRules.HasMemberAccess(roundM, ".TotalEst") && RoslynRules.HasMemberAccess(roundM, ".partial")
            && RoslynRules.HasCall(ms, "MoveStepRules.RoundKept")
            && RoslynRules.HasIdentifier(roundKept, "ageSeconds") && RoslynRules.HasIdentifier(roundKept, "moved")
            && !RoslynRules.HasIdentifier(ms, "CloseWallFor"),
            "MVG 재검수 3 wiring: MoveOthersRound uses KeepPlain(TotalEst, partial) and RoundKept caching with no CloseWallFor hook");
    }

    // ---- the round's keep rule (MoveStepRules.RoundKept, read by MoveRoundKept): a found closed way kept 5 s and within 2 tiles of
    // where it was planned from, past a base wall (planCKeep) within max(2, its tiles / 10); none kept 10 s within max(6, an eighth of
    // the distance)
    static void RoundKeep()
    {
        bool mv2 = MoveStepRules.RoundKept(true, 4f, 2, 60, 30f, false), mv3 = MoveStepRules.RoundKept(true, 4f, 3, 60, 30f, false),
            g6 = MoveStepRules.RoundKept(true, 4f, 6, 60, 30f, true), g7 = MoveStepRules.RoundKept(true, 4f, 7, 60, 30f, true), gShort = MoveStepRules.RoundKept(true, 4f, 3, 15, 30f, true),
            old = MoveStepRules.RoundKept(true, 5.1f, 0, 60, 30f, true), none = MoveStepRules.RoundKept(false, 9f, 6, 0, 40f, true), noneFar = MoveStepRules.RoundKept(false, 9f, 7, 0, 40f, false),
            noneOld = MoveStepRules.RoundKept(false, 10.5f, 0, 0, 40f, false), noneLong = MoveStepRules.RoundKept(false, 9f, 10, 0, 80f, false);
        Program.Check(mv2 && !mv3 && g6 && !g7 && !gShort && !old && none && !noneFar && !noneOld && noneLong,
            $"MVG round keep: a found closed way kept 5 s and within 2 tiles, past a base wall within max(2, its tiles / 10) (60 tiles: 6); none kept 10 s within max(6, an eighth of the distance): {mv2} {mv3} {g6} {g7} {gShort} {old} {none} {noneFar} {noneOld} {noneLong}");
        int bad = 0;
        for (int moved = 0; moved <= 12; moved++) foreach (float age in new[] { 0f, 4.9f, 5f, 5.1f, 9.9f, 10f, 10.1f }) foreach (float dist in new[] { 0f, 30f, 47.9f, 48f, 100f }) foreach (bool found in new[] { false, true })
                    { bool want = found ? age <= 5f && moved <= 2 : age <= 10f && moved <= Math.Max(6, (int)(dist / 8f)); if (MoveStepRules.RoundKept(found, age, moved, 77, dist, false) != want) bad++; }
        Program.Check(bad == 0, $"MVG round keep (grid): planCKeep false keeps found ≤ 5 s within 2 tiles, none ≤ 10 s within max(6, distance / 8) ({bad})");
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
        // the rules: a closed host base with a door — the way through the door is walked, no wall broken
        var dw = Walk(0, 45, 18, key: "dig:0,45"); dw.ViaDoor = "(0,40)";
        var pd = new MoveRunState(501).Decide(L(dw, Ctl("wait")), G(0f, 0f, 30f, GoalKind.Home, 0f, 45f), P);
        Program.Check(pd.Rule == "M-목적지로" && pd.Index == 0 && pd.Why.Contains("남의 문 (0,40)으로(열고 지나가 원래 닫혀 있었으면 닫음)") && !pd.Why.Contains("부수"),
            $"MVG 호스트 문: home to a host base whose door is shut — the way through the door, no wall broken: {pd.Rule} '{pd.Why}'");
        // wiring: the new judgement at the five places only; the enemy reach and the owed close keep the old one; off = as before
        var pl = RoslynRules.Parse("AIEdge.Place.cs");
        var tns = TunnelTrees();
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var tv = RoslynRules.Parse("AITravel.cs");
        var rc = RoslynRules.Parse("AIEdge.Reach.cs");
        var gd = RoslynRules.Parse("AIEdge.Guard.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var passDoor = RoslynRules.FindMethod(pl, "PassDoorTile");
        var walkDoor = RoslynRules.FindMethod(pl, "IsWalkDoorTile");
        bool tnSetsWalkDoor = tns.Any(t => t.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
            RoslynRules.Compact(a.Left) == "f.WalkDoor" && RoslynRules.HasCall(a.Right, "AIEdge.PassDoorTile")));
        bool gdWalkStand = gd.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "IsWalkDoorTile") && RoslynRules.HasCall(i.Condition, "StandTile"));
        Program.Check(RoslynRules.HasCall(passDoor, "IsWalkDoorTile") && RoslynRules.HasCall(passDoor, "TeamDoorTile") && RoslynRules.HasCall(passDoor, "ExtraWalkDoor")
            && RoslynRules.HasCall(walkDoor, "S.doors.ContainsKey") && RoslynRules.HasCall(walkDoor, "IsMyDoorTile")
            && tnSetsWalkDoor && RoslynRules.CountCalls(nv, "AIEdge.PassDoorTile") == 5
            && RoslynRules.HasCall(tv, "AIEdge.IsWalkDoorTile") && !RoslynRules.HasIdentifier(tv, "PassDoorTile")
            && ReachEnemyDoorsClosed() && RoslynRules.HasCall(rc, "IsWalkDoorTile")
            && !RoslynRules.HasIdentifier(gd, "PassDoorTile") && gdWalkStand,
            "MVG 호스트 문 wiring: the planner and the walk (four places) read the new judgement — not the stored travel map (재검수 4 K6); the enemy reach and the owed close keep IsWalkDoorTile (a host door still stops enemies)");
        // 호스트 문 모든 걸음 (HostDoorEveryWalk below): no rules gate any more — every walk, a door this character saw
        var msHostDoor = RoslynRules.FindMethod(ms, "MoveScriptHostDoor");
        var msLook = RoslynRules.FindMethod(ms, "MoveLookHostDoors");
        bool msHostTrue = msHostDoor.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "_hostDoors.Pass") && inv.ArgumentList.Arguments.Any(a => a.Expression.ToString() == "true"));
        bool nvKeepOpen = nv.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIEdge.IsWalkDoorTile") && RoslynRules.HasAssignmentTo(i.Statement, "_doorStep.KeepOpen"));
        bool msLookNote = msLook.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIEdge.IsWalkDoorTile") && RoslynRules.HasCall(i.Condition, "AIEdge.TeamDoorTile")
            && RoslynRules.HasCall(i.Condition, "AIVision.CanSee") && RoslynRules.HasCall(i.Condition, "_hostDoors.Note"));
        Program.Check(msHostTrue && !RoslynRules.HasIdentifier(ms, "HostDoorRulesInCharge")
            && RoslynRules.HasCall(ms, "_hostDoors.LookDue") && nvKeepOpen && msLookNote,
            "MVG 호스트 문 wiring: a host door is passable in every walk (no rules gate), only one this character saw; the walk leaves a host door open when it was found open");
    }

    // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 B): AIEdge.Reach.cs reads PassDoorTile once — for the AI's own reach cell (DoorCell
    // aiPasses: a closed door the AI's walk passes is OwnDoor, the AI opens it); every enemy way of the reach map (open, maybe,
    // fly, flyKnown, near) and the memory layer keep a closed door — OwnDoor or ShutDoor — closed (a host door still stops enemies)
    internal static bool ReachEnemyDoorsClosed()
    {
        var rc = RoslynRules.Parse("AIEdge.Reach.cs");
        var bg = RoslynRules.Parse("Core/AIBaseGuard.cs");
        bool doorCellPasses = rc.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "AIBaseGuard.DoorCell")
            && inv.ArgumentList.Arguments.Count >= 6
            && RoslynRules.HasCall(inv.ArgumentList.Arguments[5], "PassDoorTile"));
        bool reachAssigns(string field, string call) => bg.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
            RoslynRules.Compact(a.Left) == field && RoslynRules.HasCall(a.Right, call)
            && !RoslynRules.HasIdentifier(a.Right, "OwnDoor") && !RoslynRules.HasIdentifier(a.Right, "ShutDoor"));
        bool skipsDoors = bg.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "GuardCell.OwnDoor")
            && RoslynRules.HasMemberAccess(i.Condition, "GuardCell.ShutDoor")
            && i.Statement.DescendantNodesAndSelf().OfType<ContinueStatementSyntax>().Any());
        return RoslynRules.CountCalls(rc, "PassDoorTile") == 1 && RoslynRules.HasCall(rc, "IsWalkDoorTile")
            && doorCellPasses
            && reachAssigns("m.open", "Bfs") && reachAssigns("m.maybe", "Spread")
            && reachAssigns("m.fly", "Spread") && reachAssigns("m.flyKnown", "Bfs") && reachAssigns("m.near", "Bfs")
            && skipsDoors;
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
        var pl0 = RoslynRules.Parse("AIEdge.Place.cs");
        var ms0 = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var chainNodes = new SyntaxNode[]
        {
            RoslynRules.FindMethod(pl0, "PassDoorTile"),
            RoslynRules.FindMethod(ms0, "MoveScriptHostDoor"),
            RoslynRules.FindMethod(ms0, "MoveScriptHostDoorTiles"),
            RoslynRules.FindMethod(ms0, "MoveCloseHook")
        };
        string[] forbiddenChainIds = { "Goal", "MoveScriptInCharge", "GatherScriptInCharge", "CraftScriptInCharge", "_inCombat", "_cmOn", "AICombatChoices", "AIInventoryMenu", "AITestControl", "AITestSwitches" };
        bool chainFree = RoslynRules.HasCall(chainNodes[0], "ExtraWalkDoor")
            && chainNodes[1].DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
                RoslynRules.MatchesCall(inv, "_hostDoors.Pass") && inv.ArgumentList.Arguments.Any(a => a.Expression.ToString() == "true"))
            && chainNodes[3].DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
                RoslynRules.Compact(a.Left) == "AIEdge.ExtraWalkDoor" && RoslynRules.Compact(a.Right) == "MoveScriptHostDoor")
            && !chainNodes.Any(n => forbiddenChainIds.Any(id => RoslynRules.HasIdentifier(n, id)));
        Program.Check(chainFree && book.Pass("a", W, true, door) && !book.Pass("a", W, true, new Unity.Mathematics.int2(3, 3)),
            "MVG 호스트 문 모든 걸음 1: the walk's door judgement (PassDoorTile → MoveScriptHostDoor → the book, inCharge true) reads no goal / rules / fight / list / test state — a follow, farm, craft or no-goal walk passes the seen gate (-18,5) as a move walk; an unseen door is not passed");
        // 2 the owed close: a host door (KeepOpen) shut, opened by this walk's door step, is owed a close — the door step is every walk's (AINavigator.DoorStep)
        var s = new DoorPassState { KeepOpen = true };
        AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -AIDoorPass.PressAim, false, true, 0f);
        bool shut = AIDoorPass.OwesClose(s, DoorKind.Manual, false);
        AIDoorPass.Step(s, DoorKind.Manual, 0f, 0f, 0f, 1f, 0f, -AIDoorPass.PressAim, true, true, 1.5f);
        bool opened = AIDoorPass.OwesClose(s, DoorKind.Manual, true);
        var ms = ms0;
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var bd = RoslynRules.Parse("AIBody.cs");
        var gd = RoslynRules.Parse("AIEdge.Guard.cs");
        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var lp = RoslynRules.Parse("AIBrain.Loop.cs");
        var doorStep = RoslynRules.FindMethod(nv, "RunDoorStep");
        Program.Check(!shut && opened && RoslynRules.HasCall(doorStep, "AIEdge.OweHostDoor")
            && !RoslynRules.HasIdentifier(doorStep, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(doorStep, "GatherScriptInCharge")
            && !RoslynRules.HasMemberAccess(doorStep, "Goal.kind") && !RoslynRules.HasIdentifier(doorStep, "AITestSwitches")
            && !RoslynRules.HasIdentifier(gd, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(gd, "GatherScriptInCharge")
            && RoslynRules.HasCall(bd, "AIEdge.TailStart"),
            $"MVG 호스트 문 모든 걸음 2: a host door a follow / farm / craft walk opened is owed a close as a move walk's (the door step reads no goal / rules gate; a cut walk closes it at the skill's end): shut {shut} opened {opened}");
        // 3 the look: every body frame (AIBody.Tick, before the own-door track, after the test hold), no rules gate; once more right before a walk's door tries
        var hostDoorFrame = RoslynRules.FindMethod(ms, "HostDoorFrame");
        var bodyTick = RoslynRules.FindMethod(bd, "Tick", "AIBody");
        var noPathRetry = RoslynRules.FindMethod(nv, "NoPathRetry");
        int hostFrameCalls = new[] { ms, ss, lp, bd }.Sum(t => RoslynRules.CountCalls(t, "HostDoorFrame"));
        Program.Check(!RoslynRules.HasIdentifier(hostDoorFrame, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(hostDoorFrame, "GatherScriptInCharge")
            && !RoslynRules.HasMemberAccess(hostDoorFrame, "Goal.kind") && RoslynRules.HasCall(hostDoorFrame, "_hostDoors.LookDue")
            && RoslynRules.OrderOk(bodyTick,
                n => RoslynRules.CallSpan(n, "HeldTick"),
                n => RoslynRules.CallSpan(n, "AIBrain.HostDoorFrame"),
                n => RoslynRules.CallSpan(n, "AIEdge.TrackDoor"))
            && hostFrameCalls == 1
            && RoslynRules.OrderOk(noPathRetry,
                n => RoslynRules.CallSpan(n, "AIBrain.HostDoorLookNow"),
                n => RoslynRules.CallSpan(n, "NoPathTry"))
            && RoslynRules.HasCall(RoslynRules.FindMethod(nv, "NoPathTry"), "OwnDoorToward"),
            "MVG 호스트 문 모든 걸음 3: the host door look runs every body frame for any skill / goal (AIBody.Tick → HostDoorFrame, no rules gate) and once more at a walk's door tries (NoPathRetry → HostDoorLookNow)");
        // 4 the not-passable line: tile, item, why; once per 30 s per character and tile
        var doorNotPassableConst = FindField(nv, "DoorNotPassableSeconds");
        Program.Check(RoslynRules.HasStringLiteral(nv, "not passable:")
            && RoslynRules.Compact(doorNotPassableConst).Contains("DoorNotPassableSeconds=30f")
            && RoslynRules.HasCall(nv, "AIDoorPass.IsOpen") && RoslynRules.HasCall(nv, "AIDoorPass.DoorOnTheWay")
            && AIDoorPass.DoorOnTheWay(5f, 6f, 10f) && !AIDoorPass.DoorOnTheWay(40f, 40f, 10f) && AIDoorPass.DoorLineDetour == 12f,
            "MVG 호스트 문 모든 걸음 4 (검수 1 하1): only a closed door in view or on the way (detour ≤ 12) the walk will not pass leaves 'nav: door (x,y) <ObjectID> not passable: <why>', at most once per 30 s per character and tile; open doors and doors off the way are not named");
        // 상1 (검수 1): the follow walk re-aims its running walk when the host moves (GotoSkill.Retarget → AINavigator.Retarget) — the
        // navigator keeps the door try, the doors used / passed, a running door step and the owed close; a new walk only when none runs
        var ag = RoslynRules.Parse("AIAgents.cs");
        var fw = RoslynRules.Parse("AIFastWalk.cs");
        var tunTree = RoslynRules.Parse("AITunnelSkill.cs");
        var navRetarget = RoslynRules.FindMethod(nv, "Retarget", null, 3);
        var runnerRetarget = RoslynRules.FindMethod(fw, "Retarget", null, 3);
        var tunnelRetarget = RoslynRules.FindMethod(tunTree, "Retarget", null, 3);
        var followClass = ag.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "FollowSkill");
        // 검수 2 중A: the door state is kept only inside the 'keep' branch (a door step / a door being walked to); outside it a re-aim
        // lets the doors used / passed and the tries go (a fresh way); nothing in Retarget drops a running door step or its owed close
        var keepIf = navRetarget.DescendantNodes().OfType<IfStatementSyntax>().FirstOrDefault(i =>
            RoslynRules.HasCall(i.Condition, "AIDoorPass.RetargetKeepsDoors"));
        bool keepBodyOk = keepIf != null
            && RoslynRules.HasCall(keepIf.Statement, "_doorsUsed.Clear")
            && RoslynRules.HasAssignmentTo(keepIf.Statement, "_doorsPassed")
            && RoslynRules.HasAssignmentTo(keepIf.Statement, "_wayDoorTried")
            && RoslynRules.HasAssignmentTo(keepIf.Statement, "_shortHopTried")
            && RoslynRules.HasAssignmentTo(keepIf.Statement, "_knownOnly")
            && RoslynRules.HasAssignmentTo(keepIf.Statement, "_knownPathStale");
        bool noDropInRetarget = !RoslynRules.HasAssignmentTo(navRetarget, "_doorStep")
            && !RoslynRules.HasAssignmentTo(navRetarget, "_hostOwed")
            && !RoslynRules.HasAssignmentTo(navRetarget, "_doorsPassable")
            && !RoslynRules.HasAssignmentTo(navRetarget, "_segGoal")
            && !RoslynRules.HasCall(navRetarget, "Stop");
        bool resetsOnlyInKeep = keepIf != null
            && RoslynRules.CountCalls(navRetarget, "_doorsUsed.Clear") == RoslynRules.CountCalls(keepIf.Statement, "_doorsUsed.Clear")
            && RoslynRules.CountAssignmentsTo(navRetarget, "_doorsPassed") == RoslynRules.CountAssignmentsTo(keepIf.Statement, "_doorsPassed")
            && RoslynRules.CountAssignmentsTo(navRetarget, "_wayDoorTried") == RoslynRules.CountAssignmentsTo(keepIf.Statement, "_wayDoorTried");
        bool pathResetGuarded = navRetarget.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasIdentifier(i.Condition, "_doorStep") && RoslynRules.HasAssignmentTo(i.Statement, "_wantPath"));
        var followFastWalkCreations = followClass.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "TunnelSkill.FastWalk")).ToList();
        int retargetSpan = RoslynRules.CallSpan(followClass, "_child.Retarget");
        int newFastSpan = followFastWalkCreations.Count == 1 ? followFastWalkCreations[0].SpanStart : -1;
        Program.Check(keepBodyOk && noDropInRetarget && resetsOnlyInKeep && pathResetGuarded
            && RoslynRules.HasIdentifier(nv, "_knownPathStale")
            && RoslynRules.HasCall(runnerRetarget, "_walk.Retarget")
            && RoslynRules.HasCall(tunnelRetarget, "_segWalk.Retarget")
            && retargetSpan >= 0 && newFastSpan > retargetSpan && followFastWalkCreations.Count == 1,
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
        bool hasElseRunning = followClass.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "_child.Retarget")
            && i.Else?.Statement is IfStatementSyntax elseIf && RoslynRules.Compact(elseIf.Condition) == "running"
            && elseIf.Else != null && elseIf.Else.SpanStart < newFastSpan);
        Program.Check(hasElseRunning && RoslynRules.HasCall(runnerRetarget, "AITravel.KnownWalkable"),
            "MVG 호스트 문 모든 걸음 중C (검수 2): a host tile not known walkable (it stands in the gate) keeps the running follow walk and its aim — no '걷기 시작 실패' at the gate");
        // 검수 2 중B: an owed host door still open after a skill's end is kept within 8 tiles (the close option keeps coming), dropped with a left-open line beyond or when down
        bool k3 = AIBaseGuard.HostOweKept(false, 3f), k8 = AIBaseGuard.HostOweKept(false, 8f), k9 = AIBaseGuard.HostOweKept(false, 9f), kd = AIBaseGuard.HostOweKept(true, 1f);
        var tailStart = RoslynRules.FindMethod(gd, "TailStart");
        var oweHostDoor = RoslynRules.FindMethod(gd, "OweHostDoor");
        bool tailKeepsOrDrops = tailStart.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIBaseGuard.HostOweKept")
            && i.Else != null && RoslynRules.HasCall(i.Else, "HostDoorLeftOpen")
            && RoslynRules.HasAssignmentTo(i.Else, "s.owe.door") && RoslynRules.HasAssignmentTo(i.Else, "s.owe.host"));
        Program.Check(k3 && k8 && !k9 && !kd && AIBaseGuard.HostOweKeepTiles == 8f
            && tailKeepsOrDrops
            && RoslynRules.HasCall(oweHostDoor, "HostDoorLeftOpen") && RoslynRules.HasCall(oweHostDoor, "AIDoorPass.IsOpen"),
            $"MVG 호스트 문 모든 걸음 중B (검수 2): a host door left open at a skill's end is still owed within 8 tiles (3 {k3}, 8 {k8}) — dropped with the left-open line at 9 ({!k9}) or when down ({!kd}); a new host door's owe over an old one still open says the old one left open");
        // 중2 (검수 1): doors in a row — past one door the next try may take the next door (OwnDoor / way door again), up to MaxDoorsPerWalk
        AIDoorPass.NoPathStep Next(int passed) => AIDoorPass.NoPathNext(true, false, !AIDoorPass.MoreDoors(passed), true, false, false, true, false);
        bool way1 = AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, !AIDoorPass.MoreDoors(1), false), way3 = AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, !AIDoorPass.MoreDoors(3), false);
        Program.Check(Next(0) == AIDoorPass.NoPathStep.OwnDoor && Next(1) == AIDoorPass.NoPathStep.OwnDoor && Next(2) == AIDoorPass.NoPathStep.OwnDoor && Next(3) == AIDoorPass.NoPathStep.FailAfterDoor
            && way1 && !way3 && AIDoorPass.MaxDoorsPerWalk == 3
            && RoslynRules.HasCall(nv, "_doorsUsed.Add") && RoslynRules.HasIdentifier(nv, "_doorsPassed")
            && RoslynRules.HasMemberAccess(nv, "AIDoorPass.DoorStepBudget") && RoslynRules.HasIdentifier(nv, "DoorsCapped")
            && !RoslynRules.HasIdentifier(nv, "_passedDoor"),
            $"MVG 호스트 문 모든 걸음 중2 (검수 1): the yard gate then the house door — after one door the next door is tried (own door {Next(1)}, way door {way1}); the third door too ({Next(2)}); past three the walk ends ({Next(3)})");
        // 중1 (검수 1): a host door this AI opened and still owes (a walk cut by a new choice) is offered a close like an own door
        var cd = RoslynRules.Parse("AIBrain.Candidates.cs");
        var doorCloseCand = RoslynRules.FindMethod(gd, "DoorCloseCandidates");
        var hostDoorOwedProp = FindProp(gd, "HostDoorOwed");
        bool cdCallsDoorClose = cd.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasMemberAccess(i.Condition, "AIEdge.HostDoorOwed") && RoslynRules.HasCall(i.Statement, "AIEdge.DoorCloseCandidates"));
        Program.Check(RoslynRules.HasIdentifier(doorCloseCand, "HostDoorOwed")
            && RoslynRules.HasCall(doorCloseCand, "all.Add")
            && RoslynRules.HasMemberAccess(hostDoorOwedProp, ".host") && RoslynRules.HasMemberAccess(hostDoorOwedProp, ".HasValue")
            && cdCallsDoorClose,
            "MVG 호스트 문 모든 걸음 중1 (검수 1): an owed host door (opened by a walk cut before its close) is offered '문 닫기' at the next decisions (within 8 tiles, open), as an own door");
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
        Program.Check(ReachEnemyDoorsClosed(),
            "MVG 호스트 문 모든 걸음 6: AIEdge.Reach reads PassDoorTile only for the AI's door cell; every enemy way keeps OwnDoor / ShutDoor closed (enemy logic unchanged)");
    }

    // ---- 재검수 4 반영 (review-4.md K6 + 고치면 좋음 1)
    static void Review4()
    {
        var tv = RoslynRules.Parse("AITravel.cs");
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var tns = TunnelTrees();
        var tsk = RoslynRules.Parse("AITunnelSkill.cs");
        var gd = RoslynRules.Parse("AIEdge.Guard.cs");
        var bg = RoslynRules.Parse("Core/AIBaseGuard.cs");
        var rc = RoslynRules.Parse("AIEdge.Reach.cs");
        // K6: the stored travel map is written as before 13474533 — only own doors walkable (the observe line, nothing else reads the hook there)
        bool tvWalkUsesOwnDoor = tv.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v =>
            v.Identifier.ValueText == "blockedObj" && v.Initializer != null
            && RoslynRules.HasCall(v.Initializer, "AIEdge.IsWalkDoorTile"))
            && tv.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v =>
                v.Identifier.ValueText == "walk" && v.Initializer != null
                && RoslynRules.HasIdentifier(v.Initializer, "blockedObj"));
        Program.Check(tvWalkUsesOwnDoor && !RoslynRules.HasIdentifier(tv, "PassDoorTile") && !RoslynRules.HasIdentifier(tv, "ExtraWalkDoor")
            && RoslynRules.HasCall(tv, "s.Grid.Set"),
            "MVG 재검수 4 K6 (off = as before): the stored travel map writes a door walkable only when it is this character's own (the line of before 13474533) — a host door the move rules pass is never stored as walkable");
        // … and the widening is at the reading places only: the walk's allowed cells (host doors only, not own ones: those are read as before) and the planner's out-of-view cells
        bool nvAllowed = nv.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v =>
            v.Identifier.ValueText == "allowed" && v.Initializer != null
            && RoslynRules.HasCall(v.Initializer, "AITravel.KnownWalkable")
            && RoslynRules.HasIdentifier(v.Initializer, "_doorsPassable")
            && RoslynRules.HasCall(v.Initializer, "AIEdge.PassDoorTile")
            && RoslynRules.HasCall(v.Initializer, "AIEdge.IsWalkDoorTile"));
        bool tnUnseenDoor = tns.Any(t =>
        {
            var rf = t.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "ReadFact");
            if (rf == null) return false;
            return RoslynRules.HasCall(rf, "AIEdge.PassDoorTile")
                && RoslynRules.HasCall(rf, "AIEdge.IsWalkDoorTile")
                && rf.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                    RoslynRules.HasIdentifier(i.Condition, "passDoor")
                    && RoslynRules.HasIdentifier(i.Condition, "ownDoor")
                    && RoslynRules.HasAssignmentTo(i.Statement, "f.WalkDoor")
                    && RoslynRules.HasCall(i.Statement, "AIWayRules.DoorCost"));
        });
        bool tnUnseenMap = tns.Any(t =>
        {
            var rf = t.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "ReadFact");
            if (rf == null) return false;
            return rf.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.HasMemberAccess(i.Condition, "f.Seen"))
                && rf.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                    RoslynRules.HasMemberAccess(i.Condition, "AITravel.MapWalk"));
        });
        Program.Check(nvAllowed && tnUnseenDoor && tnUnseenMap,
            "MVG 재검수 4 K6: the host door is let through where it is read — the walk's allowed cells and the planner's out-of-view cell (both false with the hook off: as before)");
        // 커밋 5 실기 ⑤: the tunnel walk's step check takes a host door the move rules let through
        bool tskWalkableUpTo = tsk.DescendantNodes().OfType<WhileStatementSyntax>().Any(w =>
            RoslynRules.HasCall(w.Condition, "AITravel.KnownWalkable")
            && RoslynRules.HasCall(w.Condition, "AIEdge.PassDoorTile")
            && RoslynRules.HasCall(w.Condition, "AIEdge.IsWalkDoorTile"));
        Program.Check(tskWalkableUpTo,
            "MVG 실기 ⑤: the tunnel walk's WalkableUpTo takes a host door the move rules let through (the plan/walk mismatch at the host door)");
        // 고치면 좋음 1 (사용자: 기지 안전): a host door the walk opened is owed a close like an own door; cut (a fight) it is closed at the
        // skill's end; not closable — one left-open line and an event upward. The enemy reach is not changed
        bool nvOwes = nv.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIDoorPass.OwesClose")
            && RoslynRules.HasAssignmentTo(i.Statement, "_hostOwed")
            && RoslynRules.HasCall(i.Statement, "AIEdge.OweHostDoor"));
        var doorOweType = bg.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "DoorOwe");
        Program.Check(nvOwes
            && RoslynRules.HasMemberAccess(gd, "s.owe.host")
            && RoslynRules.HasAssignmentTo(gd, "s.owe.host")
            && RoslynRules.CountCalls(gd, "HostDoorLeftOpen") >= 2
            && !RoslynRules.HasMemberAccess(gd, "HostDoorOpenWhyKind.CloseFailed")
            && RoslynRules.HasCall(gd, "AIPlanner.AddEventRecord") && RoslynRules.HasCall(gd, "EventRecord.BaseWorldHostDoorLeftOpen")
            && RoslynRules.HasIdentifier(doorOweType, "host"),
            "MVG 재검수 4 고치면 좋음 1: a host door the walk opened (shut before) is owed a close — after a cut too (the skill's end); not closable: a left-open line and an event upward");
        var o = new DoorOwe();
        AIBaseGuard.NoteDoorState(o, true, true);
        Program.Check(!o.host && !o.door.HasValue && RoslynRules.HasCall(rc, "IsWalkDoorTile") && ReachEnemyDoorsClosed(),
            "MVG 재검수 4: nothing owed by default (no host flag), the enemy reach still reads IsWalkDoorTile only (a host door stops enemies)");
        // 검수 5: an own door written over a host door's owed close clears the host mark, and the host door so dropped (still open) is said left open
        var trackDoor = RoslynRules.FindMethod(gd, "TrackDoor");
        bool ownOverHost = RoslynRules.OrderOk(trackDoor,
            n => RoslynRules.CallSpan(n, "HostDoorLeftOpen"),
            n => RoslynRules.CallSpan(n, "AIBaseGuard.NoteDoorTile"))
            && RoslynRules.HasAssignmentTo(trackDoor, "s.owe.host")
            && RoslynRules.HasMemberAccess(trackDoor, "HostDoorOpenWhyKind.ReplacedOwn");
        Program.Check(ownOverHost,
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
        // only rows past the fence: fallback unlocks the detour exit instead of stalling in M-기다림
        var st5 = new MoveRunState(95);
        st5.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10
        var ex5 = Exit(47, 0, 3, 20, 0);
        var p5 = st5.Decide(L(ex5, Ctl("wait")), G(1f + P.ReplanGapSeconds, 48f, 0f, seen: 101), P);
        var p5Hold = st5.Decide(L(Ctl("continue", ex5.Key), Ctl("stop_action")), G(2f + P.ReplanGapSeconds, 46f, 0f, running: ex5.Key, seen: 102), P);
        var p5Cont = st5.Decide(L(Ctl("continue", ex5.Key), Ctl("stop_action")), G(6f + P.ReplanGapSeconds, 44f, 0f, running: ex5.Key, seen: 103), P);
        var p5Dig = st5.Decide(L(Ctl("continue", ex5.Key), Walk(58, 0, 40, walls: 6), Ctl("wait")), G(8f + P.ReplanGapSeconds, 44f, 0f, running: ex5.Key, seen: 103), P);
        Program.Check(!p5.Nothing && !p5.Replan && p5.Index == 0 && p5.Rule == "M-목적지쪽탐험"
            && p5.Why.Contains("울타리 안 후보가 없어 울타리 밖 우회 출구 허용")
            && !p5.Notes.Contains("고르지 않음")
            && p5.DestState != null && p5.DestState.Fence.FencedExits == 1
            && p5Hold.Rule == "M-최소유지" && p5Cont.Rule == "M-탐험계속"
            && p5Dig.Rule == "M-목적지로",
            $"MVG 헤맴 상한 5: zero in-fence candidates unlocks detour exit, keeps continue across ticks, and yields to wall-heavy dest walk: p5={p5.Rule} hold={p5Hold.Rule} cont={p5Cont.Rule} dig={p5Dig.Rule}");
        // away return pushed past the fence rebases _nearLine to current distance (stationary combat return stays covered by Drift2 K1)
        var stAway = new MoveRunState(96);
        stAway.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10, _lineNow 10
        stAway.AwayAt(5f);
        var pAway = stAway.Decide(L(Exit(18, 0, 4, 5, 0), Ctl("wait")), G(15f, 20f, 0f, seen: 100), P);   // pushed to dist 40 (> 10 + 16 and > 10 + 2); (5,0) is 55 <= 40 + 16
        Program.Check(Math.Abs(stAway.NearLine - 40f) < 0.1f && !stAway.DriftOn && !pAway.Replan && pAway.Index == 0 && pAway.Rule == "M-목적지쪽탐험" && !pAway.Why.Contains("우회 출구 허용"),
            $"MVG 헤맴 상한 5b (_away rebase): pushed away during _away rebases NearLine={stAway.NearLine} driftOn={stAway.DriftOn} rule={pAway.Rule}");
        // fence fallback known exits pick nearest to destination (both M-가본출구 and M-기다리며걸음) and preserve continue across ticks
        var stKnown = new MoveRunState(97);
        stKnown.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10, fence 26
        var kFar = Exit(10, 0, 0, 0, 0, known: true);   // dist 50
        var kNear = Exit(25, 0, 0, 0, 0, known: true);  // dist 35
        var pk1 = stKnown.Decide(L(kFar, kNear, Ctl("wait")), G(5f, 48f, 0f, seen: 101), P);
        stKnown.KnownExitPicks = P.KnownExitTries;
        var pk2 = stKnown.Decide(L(kFar, kNear, Ctl("wait")), G(10f, 48f, 0f, seen: 101), P);
        var pk2Cont = stKnown.Decide(L(Ctl("continue", kNear.Key), Ctl("stop_action")), G(15f, 46f, 0f, running: kNear.Key, seen: 101), P);
        Program.Check(pk1.Index == 1 && pk1.Rule == "M-가본출구" && pk2.Index == 1 && pk2.Rule == "M-기다리며걸음" && pk2Cont.Rule == "M-탐험계속",
            $"MVG 헤맴 상한 5c (fallback known nearest): pk1={pk1.Rule}#{pk1.Index} pk2={pk2.Rule}#{pk2.Index} cont={pk2Cont.Rule}");
        // fence fallback verdict dig picks nearest to destination and reports destination-distance ordering
        var stDigFb = new MoveRunState(98);
        stDigFb.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P);   // nearest 10, fence 26
        var pDigFb = stDigFb.Decide(L(Dig(10, 0), Dig(25, 0), Ctl("wait")), G(5f, 48f, 0f, seen: 101), P);
        Program.Check(pDigFb.Index == 1 && pDigFb.Rule == "M-목적지쪽파기"
            && !pDigFb.Why.Contains("목적지 방향을 보지 않음") && pDigFb.Why.Contains("목적지 직선거리 가까운 것 먼저"),
            $"MVG 헤맴 상한 5d (fallback verdict dig): idx={pDigFb.Index} rule={pDigFb.Rule} '{pDigFb.Why}'");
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
        var gh = G(5f, 48f, 0f, running: ex.Key, seen: 110); gh.Standing = true; gh.Halted(MoveHalt.DeadEnd, "end:1");   // nearest 12: 35 > 28
        var ph = sh.DecideH(L(Ctl("continue", ex.Key), Ctl("stop_action")), gh, P);
        Program.Check(sh.Halts == 1 && ph.Halt == "DeadEnd" && X(sh, ex.ExKey, 6f) && sh.CommitKey == "" && ph.Rule == "M-탐색멈춤" && !ph.Why.Contains("가던 탐험"),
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
        var off = new MoveRunParams { DigBlindMaxWalls = 0, DigBlindMaxFills = 0 };
        // 1 the closed pocket: all seen ground walked, one known exit, the dig into ground not seen yet — picked (before the known exit)
        var st = new MoveRunState(401);
        var r1 = L(Exit(-4, 0, 0, 0, 0, known: true), Blind(12, 0), Ctl("wait"));
        var p1 = st.Decide(r1, Ex(0f, 0f, 0f), P);
        var q1 = new MoveRunState(401).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p1.Index == 1 && p1.Rule == "M-못본곳파기" && p1.Tier == "dig-new" && p1.Why.Contains("못 본 곳으로 벽을 파 들어감") && st.BlindDigs == 1 && !p1.Replan && st.CommitCat == MoveScriptState.CatExplore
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
        Program.Check(MoveBlindRules.WayNo(16, 0, 96, P) == null && MoveBlindRules.WayNo(17, 0, 30, P) == "부술 벽 17개(한도 16)" && MoveBlindRules.WayNo(16, 0, 97, P) == "걷는 길 81칸(한도 80)",
            "MVG 못 본 곳 파기 3b: a way within 16 walls and 80 walked tiles (the walls not counted as walked) is offered, past either limit not");
        // 4 an explosive wall on its way: never picked (the known exit instead)
        var bx = Blind(0, 12); bx.Explosive = true;
        var p4 = new MoveRunState(404).Decide(L(Exit(-4, 0, 0, 0, 0, known: true), bx, Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p4.Rule == "M-가본출구" && p4.Index == 0, "MVG 못 본 곳 파기 4: a blind dig through an explosive wall is not picked: " + p4.Rule);
        // 5 the map verdict's dig (to seen ground) comes first
        var r5 = L(Blind(12, 0), Dig(5, 5), Ctl("wait"));
        var p5 = new MoveRunState(405).Decide(r5, Ex(0f, 0f, 0f), P);
        Program.Check(p5.Index == 1 && p5.Rule == "M-파서새곳", $"MVG 못 본 곳 파기 5: a verdict dig is picked before the blind dig: {K(r5, p5)} {p5.Rule}");
        // 6 broke through: after MinHold, a closer open walk switches out of the blind dig; within MinHold or with no closer walk it continues
        var st6 = new MoveRunState(406);
        var b6 = Blind(12, 0); b6.EstSeconds = 12f;
        st6.Decide(L(Exit(-4, 0, 0, 0, 0, known: true), b6, Ctl("wait")), Ex(0f, 0f, 0f), P);
        var r6 = L(Ctl("continue", b6.Key), Exit(11, 0, 6, 20, 0));
        var p6Hold = st6.Decide(r6, Ex(1f, 10f, 0f, seen: 120, running: b6.Key), P);
        var p6 = st6.Decide(r6, Ex(3f, 10f, 0f, seen: 120, running: b6.Key), P);
        var st6b = new MoveRunState(406);
        st6b.Decide(L(Exit(-4, 0, 0, 0, 0, known: true), b6, Ctl("wait")), Ex(0f, 0f, 0f), P);
        var p6b = st6b.Decide(L(Ctl("continue", b6.Key)), Ex(1f, 6f, 0f, seen: 105, running: b6.Key), P);
        Program.Check(p6Hold.Rule == "M-최소유지" && p6.Index == 1 && p6.Rule == "M-걸어서새곳" && p6.Why.Contains(" [못 본 곳 파기 'dig:12,0' 중 더 가까운 열린 길(1.1초 < 남은 9.0초)이 보여 보통 탐험으로]") && p6b.Rule == "M-최소유지",
            $"MVG 못 본 곳 파기 6: broke through — within MinHold stays, after MinHold switches to closer open walk; none yet: stays: {p6Hold.Rule} / {K(r6, p6)} {p6.Rule} / {p6b.Rule}");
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
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var blind = RoslynRules.Parse("AIBrain.BlindDig.cs");
        var blindRefs = ex.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
            .Where(ma => RoslynRules.Compact(ma.Expression) == "AIBrain" && (ma.Name.Identifier.ValueText.StartsWith("MoveScriptBlind", StringComparison.Ordinal) || ma.Name.Identifier.ValueText == "ExploreBlindWanted"))
            .Select(ma => ma.Name.Identifier.ValueText).ToList();
        var wantBlind = RoslynRules.FindMethod(blind, "ExploreBlindWanted");
        var blindNo = RoslynRules.FindMethod(blind, "MoveScriptBlindNo");
        var blindPlan = RoslynRules.FindMethod(blind, "MoveScriptBlindPlan");
        var blindMark = RoslynRules.FindMethod(blind, "MoveScriptBlindMark");
        var digOutSteps = RoslynRules.FindMethod(ex, "DigOutSteps");
        bool planNoExplosive = blindPlan.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "PlanC") && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "noExplosive" && a.Expression.ToString() == "true"));
        bool skipTileBlind = digOutSteps.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIWayLayer.Memory.SkipTile"));
        Program.Check(blindRefs.Count == 5
            && blindRefs.Contains("MoveScriptBlindQueue") && blindRefs.Contains("MoveScriptBlindPlan")
            && blindRefs.Contains("MoveScriptBlindNo") && blindRefs.Contains("MoveScriptBlindMark")
            && blindRefs.Contains("ExploreBlindWanted"),
            "MVG 못 본 곳 파기 10: the build names the blind-dig helpers at five AST sites (Queue, Plan, No, Mark, ExploreBlindWanted): " + blindRefs.Count);
        Program.Check(RoslynRules.HasIdentifier(wantBlind, "MoveScriptInCharge") && RoslynRules.HasMemberAccess(wantBlind, ".DigBlindMaxWalls")
            && RoslynRules.HasMemberAccess(wantBlind, ".DigBlindMaxFills")
            && RoslynRules.HasMemberAccess(wantBlind, "GoalKind.Explore") && RoslynRules.HasCall(wantBlind, "MoveScriptDestDigs")
            && RoslynRules.HasIdentifier(wantBlind, "GatherScriptInCharge")
            && RoslynRules.HasMemberAccess(blindNo, "AIEdge.AnyPlanActive") && RoslynRules.HasCall(blindNo, "AIEdge.OpensEdge")
            && !RoslynRules.HasIdentifier(blind, "MoveScriptOthersWall")
            && RoslynRules.HasMemberAccess(ex, "JudgeWalk.New") && RoslynRules.HasCall(ex, "DigOutSteps")
            && planNoExplosive
            && RoslynRules.HasAssignmentTo(blindMark, "c.digBlind") && RoslynRules.HasAssignmentTo(blindMark, "c.digAvoidExplosive") && RoslynRules.HasAssignmentTo(blindMark, "c.digEdgeOk")
            && !RoslynRules.HasCall(ex, "AICandidateAssembler.FailNote") && skipTileBlind,
            "MVG 못 본 곳 파기 10 wiring: the move rules in charge (an exploration, a dest step with no walk), no new ground on foot, no verdict dig, DigBlindMaxWalls > 0 — the watch's way out opened blind: round explosive walls, not through the base edge, within the limits, left out after failures");
        bool digRowBlind = ms.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "dig", false) && RoslynRules.HasAssignmentTo(i.Statement, "r.X")
            && RoslynRules.HasAssignmentTo(i.Statement, "r.Y") && RoslynRules.HasAssignmentTo(i.Statement, "r.Blind"));
        Program.Check(digRowBlind && RoslynRules.HasAssignmentTo(ms, "f.BlindPending"),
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
        // 좋음 1: the same blind dig failing twice in a step (the second past the 90 s the first leaves it and its neighbours out — the
        // source's own 90 s) — it and the blind digs within 6 tiles are not picked again in this step; a far one is
        var st = new MoveRunState(501);
        var b = Blind(12, 0); var bn = Blind(15, 3, "dig:15,3"); var bf = Blind(-20, 0, "dig:-20,0");
        st.Decide(L(b, Ctl("wait")), Ex(0f, 0f, 0f), P); st.NoteEnd(b.Key, 1, "길 없음", 2f, P);
        var p0 = st.Decide(L(b, bn, bf, Ctl("wait")), Ex(50f, 0f, 0f), P);   // within 90 s: that dig and its neighbours out
        var p1 = st.Decide(L(b, Ctl("wait")), Ex(93f, 0f, 0f), P);   // past 90 s: picked again
        st.NoteEnd(b.Key, 1, "길 없음", 95f, P);
        var p2 = st.Decide(L(b, bn, bf, Ctl("wait")), Ex(500f, 0f, 0f), P);
        Program.Check(p0.Index == 2 && p1.Rule == "M-못본곳파기" && p1.Index == 0 && p2.Rule == "M-못본곳파기" && p2.Index == 2,
            $"MVG 못 본 곳 파기 검수 1 좋음 1: twice failed — that dig and its neighbours are left out for the step, a far one is picked: {p0.Index} {p1.Rule} {p2.Rule} {p2.Index}");
        var p3 = new MoveRunState(502).Decide(L(b, bn, Ctl("wait")), Ex(0f, 0f, 0f), P);
        Program.Check(p3.Index == 0, "MVG 못 본 곳 파기: a state with its own memory starts with nothing noted: " + p3.Index);
        // wiring: the build leaves the unreachable / avoided ends out before planning, skips the neighbours of one just refused, remembers
        // refusals 60 s and the failure memory's failures near an end; the hazard re-plan leaves a blind dig alone (planned and walked round explosive walls already)
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var cs = RoslynRules.Parse("AIBrain.Candidates.cs");
        var digOutSteps = RoslynRules.FindMethod(ex, "DigOutSteps");
        var limited = MoveBlindRules.BuildQueue(ends, 0, 0, P, null, false, 0, 0, -1);
        bool csSkipsBlind = cs.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "dig", false) && RoslynRules.HasMemberAccess(i.Condition, "c.digBlind"));
        Program.Check(limited.Next() == 4 && limited.Next() == -1 && limited.Fenced == 0
            && RoslynRules.HasCall(digOutSteps, "AIBrain.MoveScriptBlindQueue") && RoslynRules.HasCall(digOutSteps, "BlindAvoid")
            && RoslynRules.HasCall(digOutSteps, "bq.Next") && RoslynRules.HasMemberAccess(digOutSteps, ".Planned")
            && RoslynRules.HasCall(digOutSteps, "BlindNearTried") && RoslynRules.CountCalls(digOutSteps, "BlindRefused") >= 2
            && RoslynRules.HasCall(ex, "AIWayLayer.Choices.BlindNear") && RoslynRules.HasCall(ex, "MoveBlindRules.RefuseRadius")
            && RoslynRules.HasCall(ex, "S._blindAvoid.Add") && RoslynRules.HasMemberAccess(ex, "MoveBlindRules.RefusedSeconds")
            && csSkipsBlind,
            "MVG 못 본 곳 파기 검수 1 wiring: the reach bound and the avoided heaps before the four plans, the build's refusal (60 s) and the failure memory (a blind dig's first failure near the end, 90 s; a walk failed at it); the hazard re-plan does not take a blind dig back");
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
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var bd = RoslynRules.Parse("AIBrain.BlindDig.cs");
        var blindNo = RoslynRules.FindMethod(bd, "MoveScriptBlindNo");
        int heapFalse = blindNo.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "heap" && a.Right.ToString() == "false")?.SpanStart ?? -1;
        int wayNoSpan = RoslynRules.CallSpan(blindNo, "MoveBlindRules.WayNo");
        int heapTrue = blindNo.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "heap" && a.Right.ToString() == "true")?.SpanStart ?? -1;
        Program.Check(RoslynRules.HasCall(ex, "AIBrain.MoveScriptBlindNo")
            && heapFalse >= 0 && wayNoSpan > heapFalse && heapTrue > wayNoSpan,
            "MVG 못 본 곳 파기 재검수 K2 wiring: the limits' refusal is not a heap (the end alone), the base edge / someone else's wall is; no way is a heap too");
    }

    // 팀 문 지나기 (2026-11-15, 기지범위 dev-8c · 채집 dev-c5): a door another AI member placed is a door every walk of this character opens,
    // passes and closes (the host door's way) — no longer a blocked cell that makes every way out of that member's base a wall broken
    static void TeamDoor()
    {
        var pl = RoslynRules.Parse("AIEdge.Place.cs");
        var tns = TunnelTrees();
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var tv = RoslynRules.Parse("AITravel.cs");
        var rc = RoslynRules.Parse("AIEdge.Reach.cs");
        var gd = RoslynRules.Parse("AIEdge.Guard.cs");
        var ag = RoslynRules.Parse("AIAgents.cs");
        var eg = RoslynRules.Parse("AIEdge.cs");
        // which doors: the other members' own memory of the doors they placed or adopted (their edge doors and my doors), read without making a slot; never one only seen
        var teamTile = RoslynRules.FindMethod(pl, "TeamDoorTile");
        var peekM = RoslynRules.FindMethod(ag, "Peek");
        Program.Check(RoslynRules.HasCall(teamTile, "a.Peek") && RoslynRules.HasMemberAccess(teamTile, "AISlot.BaseEdge")
            && RoslynRules.HasCall(teamTile, "s.doors.ContainsKey") && RoslynRules.HasCall(teamTile, "s.myDoors.Contains")
            && RoslynRules.HasCall(teamTile, "IsWalkDoorTile") && RoslynRules.HasCall(teamTile, "AIMemory.WorldOfPeek")
            && peekM.TypeParameterList != null && RoslynRules.HasIdentifier(peekM, "Slots")
            && RoslynRules.HasCall(eg, "IsDoorItem") && RoslynRules.HasCall(eg, "NoteMyDoor"),
            "MVG 팀 문: a team door is one another AI member's memory holds as placed / adopted (State.doors, myDoors) — not this character's own, never a door only seen");
        // where: the planner (cost: a door tile, not a blocked cell), the walk's allowed cells and door step, the door search when the game finds no way — every walk (no move-rules gate)
        var passDoor = RoslynRules.FindMethod(pl, "PassDoorTile");
        bool tnPassDoor = tns.Any(t => t.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
            RoslynRules.Compact(a.Left) == "f.WalkDoor" && RoslynRules.HasCall(a.Right, "AIEdge.PassDoorTile")));
        bool tnUnseenPass = tns.Any(t =>
        {
            var rf = t.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == "ReadFact");
            if (rf == null) return false;
            return RoslynRules.HasCall(rf, "AIEdge.PassDoorTile")
                && RoslynRules.HasCall(rf, "AIEdge.IsWalkDoorTile")
                && rf.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                    RoslynRules.HasIdentifier(i.Condition, "passDoor")
                    && RoslynRules.HasIdentifier(i.Condition, "ownDoor")
                    && RoslynRules.HasAssignmentTo(i.Statement, "f.WalkDoor"));
        });
        Program.Check(RoslynRules.HasCall(passDoor, "IsWalkDoorTile") && RoslynRules.HasCall(passDoor, "TeamDoorTile") && RoslynRules.HasCall(passDoor, "ExtraWalkDoor")
            && tnPassDoor && tnUnseenPass
            && RoslynRules.HasCall(nv, "AIEdge.TeamDoorTiles")
            && RoslynRules.CountCalls(nv, "AIEdge.PassDoorTile") == 5
            && !RoslynRules.HasIdentifier(passDoor, "MoveScriptInCharge"),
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
        bool nvKeepOpen = nv.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "AIEdge.IsWalkDoorTile") && RoslynRules.HasAssignmentTo(i.Statement, "_doorStep.KeepOpen"));
        Program.Check(nvKeepOpen && RoslynRules.HasCall(nv, "AIEdge.OweHostDoor")
            && kOpen == DoorPhase.Done && s1.LeftOpen && kShut != DoorPhase.Done && !s3.LeftOpen,
            $"MVG 팀 문: the walk keeps a team door as it found it — open stays open, shut is opened, passed and closed (owed like a host door): {kOpen}, {kShut}");
        // what stays: own doors and the host door hook as before; the enemy reach, the owed close of own doors and the saved travel map read IsWalkDoorTile; no door is broken
        var walkDoor = RoslynRules.FindMethod(pl, "IsWalkDoorTile");
        Program.Check(RoslynRules.HasCall(walkDoor, "S.doors.ContainsKey") && RoslynRules.HasCall(walkDoor, "IsMyDoorTile")
            && RoslynRules.HasIdentifier(pl, "ExtraWalkDoor")
            && ReachEnemyDoorsClosed() && !RoslynRules.HasIdentifier(rc, "TeamDoorTile") && !RoslynRules.HasIdentifier(rc, "TeamDoorTiles")
            && !RoslynRules.HasIdentifier(gd, "PassDoorTile") && !RoslynRules.HasIdentifier(gd, "TeamDoorTile")
            && !RoslynRules.HasIdentifier(tv, "PassDoorTile") && !RoslynRules.HasIdentifier(tv, "TeamDoorTile")
            && !tns.Any(t => RoslynRules.HasIdentifier(t, "TeamDoorTile") || RoslynRules.HasIdentifier(t, "TeamDoorTiles")),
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
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var ss = RoslynRules.Parse("AIBrain.StepScript.cs");
        var gs = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var lp = RoslynRules.Parse("AIBrain.Loop.cs");
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var gd = RoslynRules.Parse("AIEdge.Guard.cs");
        var bd = RoslynRules.Parse("AIBody.cs");
        var hf = RoslynRules.FindMethod(ms, "HostDoorFrame");
        var mf = RoslynRules.FindMethod(ms, "MoveScriptFrame");
        var sf = RoslynRules.FindMethod(ss, "StepScriptFrame");
        var msHostDoor = RoslynRules.FindMethod(ms, "MoveScriptHostDoor");
        var msHostDoorTiles = RoslynRules.FindMethod(ms, "MoveScriptHostDoorTiles");
        var msHostField = FindField(ms, "_hostDoors");
        // 호스트 문 모든 걸음 (사용자 결정 2026-11-16 B): the rules gate is gone — the hook passes the book with inCharge true (every walk)
        Program.Check(!RoslynRules.HasIdentifier(ms, "HostDoorRulesInCharge")
            && msHostDoor.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv => RoslynRules.MatchesCall(inv, "_hostDoors.Pass") && inv.ArgumentList.Arguments.Any(a => a.Expression.ToString() == "true"))
            && msHostDoorTiles.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv => RoslynRules.MatchesCall(inv, "_hostDoors.Tiles") && inv.ArgumentList.Arguments.Any(a => a.Expression.ToString() == "true"))
            && RoslynRules.HasIdentifier(msHostField, "HostDoorBook") && !RoslynRules.HasMemberAccess(ms, "run.HostDoors") && !RoslynRules.HasIdentifier(ms, "HostDoorLookAt"),
            "MVG 호스트 문 채집 5 (모든 걸음): the hook reads no rules gate (every walk: a fight, a list, any step); the doors are the character's book, not the move run's");
        int hostFrameCalls = new[] { ms, ss, gs, lp, bd }.Sum(t => RoslynRules.CountCalls(t, "HostDoorFrame"));
        Program.Check(!RoslynRules.HasIdentifier(hf, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(hf, "GatherScriptInCharge")
            && RoslynRules.HasAssignmentTo(hf, "AIEdge.ExtraWalkDoor") && RoslynRules.HasAssignmentTo(hf, "AIEdge.ExtraWalkDoorTiles")
            && RoslynRules.OrderOk(hf,
                n => RoslynRules.MemberAccessSpan(n, "AIEdge.ExtraWalkDoor"),
                n => RoslynRules.CallSpan(n, "_hostDoors.LookDue"),
                n => RoslynRules.CallSpan(n, "MoveLookHostDoors"))
            && !RoslynRules.HasCall(mf, "MoveLookHostDoors") && !RoslynRules.HasMemberAccess(mf, "AIEdge.ExtraWalkDoor") && !RoslynRules.HasIdentifier(mf, "CloseWallFor")
            && !RoslynRules.HasCall(sf, "HostDoorFrame") && RoslynRules.HasCall(bd, "AIBrain.HostDoorFrame")
            && hostFrameCalls == 1 && RoslynRules.CountCalls(ms, "MoveLookHostDoors") == 2,
            "MVG 호스트 문 채집 6 (모든 걸음): the look and the hook's keep-on run every body frame (AIBody.Tick), not from the step scripts' frame; the move frame does not look; one more look at a walk's door tries (HostDoorLookNow)");
        var hostDoorArea = RoslynRules.FindMethod(ms, "HostDoorArea");
        var lookDoors = RoslynRules.FindMethod(ms, "MoveLookHostDoors");
        Program.Check(RoslynRules.HasCall(lookDoors, "_hostDoors.Note") && RoslynRules.HasStringLiteral(lookDoors, "EDGE host door:")
            && RoslynRules.HasMemberAccess(hostDoorArea, "Goal.kind") && RoslynRules.HasMemberAccess(hostDoorArea, "AIBody.Current")
            && RoslynRules.HasCall(lookDoors, "_hostDoors.Forget") && RoslynRules.HasCall(lookDoors, "AIVision.CanSee")
            && RoslynRules.HasCall(lookDoors, "AIEdge.IsWalkDoorTile") && RoslynRules.HasCall(lookDoors, "AIEdge.TeamDoorTile"),
            "MVG 호스트 문 채집 7 (모든 걸음): the seen line says the goal / skill it was seen in (area=Follow/goto …); a door seen gone, or one's own, is forgotten as before");
        // 6 the owed close is the walk's, not the rules': a gather walk through a host door owes and closes it as a move walk does
        Program.Check(!RoslynRules.HasIdentifier(nv, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(nv, "GatherScriptInCharge")
            && RoslynRules.HasCall(nv, "AIEdge.OweHostDoor")
            && !RoslynRules.HasIdentifier(gd, "MoveScriptInCharge") && !RoslynRules.HasIdentifier(gd, "GatherScriptInCharge")
            && RoslynRules.HasMemberAccess(gd, "s.owe.host")
            && RoslynRules.HasCall(bd, "AIEdge.TrackDoor") && RoslynRules.HasCall(bd, "AIEdge.TailStart"),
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
        var nv = RoslynRules.Parse("AIWalkStep.cs");
        var doorStep = RoslynRules.FindMethod(nv, "RunDoorStep");
        int step = RoslynRules.CallSpan(doorStep, "AIDoorPass.Step");
        int owe = RoslynRules.CallSpan(doorStep, "AIDoorPass.OwesClose");
        int oweHost = RoslynRules.CallSpan(doorStep, "AIEdge.OweHostDoor");
        bool oldKeepCheck = doorStep.DescendantNodes().OfType<BinaryExpressionSyntax>().Any(b =>
            RoslynRules.HasMemberAccess(b, "_doorStep.KeepOpen") && RoslynRules.HasMemberAccess(b, "_doorStep.LeftOpen"));
        var ensureOwe = RoslynRules.FindMethod(nv, "EnsureHostDoorOwed");
        Program.Check(step >= 0 && owe > step && oweHost > owe
            && RoslynRules.CountCalls(doorStep, "AIEdge.OweHostDoor") == 1
            && RoslynRules.HasCall(ensureOwe, "AIDoorPass.OwesClose")
            && RoslynRules.CountCalls(ensureOwe, "AIEdge.OweHostDoor") == 1
            && RoslynRules.CountCalls(nv, "AIEdge.OweHostDoor") == 2 && !oldKeepCheck,
            $"MVG 호스트문채집 검수 1 H1 wiring: AIWalkStep.RunDoorStep asks AIDoorPass.OwesClose after Step and EnsureHostDoorOwed checks OwesClose before OweHostDoor: step {step} owe {owe}");
    }

    // 호스트문채집 검수 1 M1: a team door is read only from a member whose memory is loaded for this world (the BasePlans form) — the
    // State a member kept from the world before is not read (source: TeamDoorTile needs the live members)
    static void TeamDoorWorld()
    {
        var pl = RoslynRules.Parse("AIEdge.Place.cs");
        var one = RoslynRules.FindMethod(pl, "TeamDoorTile");
        var all = RoslynRules.FindMethod(pl, "TeamDoorTiles");
        bool checksWorldFirst(MethodDeclarationSyntax m) =>
            RoslynRules.HasMemberAccess(m, "AIPlayerSpikeMod.WorldId")
            && RoslynRules.HasCall(m, "string.IsNullOrEmpty")
            && RoslynRules.OrderOk(m,
                n => RoslynRules.CallSpan(n, "AIMemory.WorldOfPeek"),
                n => RoslynRules.CallSpan(n, "a.Peek"));
        Program.Check(checksWorldFirst(one) && checksWorldFirst(all),
            "MVG 호스트문채집 검수 1 M1: TeamDoorTile / TeamDoorTiles skip a member whose memory is of another world (AIMemory.WorldOfPeek != WorldId) before reading its doors");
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
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var ms = RoslynRules.Parse("AIBrain.MoveScript.cs");
        bool scopeClears = ex.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Condition, "MoveBlindRules.NewScope")
            && RoslynRules.HasCall(i.Statement, "sb._blindAvoid.Clear")
            && RoslynRules.HasAssignmentTo(i.Statement, "sb._blindRound")
            && RoslynRules.HasAssignmentTo(i.Statement, "sb._blindOpenSince"));
        int scope = RoslynRules.CallSpan(ex, "MoveBlindRules.NewScope");
        int forget = RoslynRules.CallSpan(ex, "MoveBlindRules.ForgetRefused");
        bool roundUpdatesOpen = RoslynRules.HasCall(ex, "MoveBlindRules.RoundAfter")
            && RoslynRules.HasAssignmentTo(ex, "st._blindOpen");
        Program.Check(scopeClears && scope >= 0 && forget > scope && roundUpdatesOpen
            && RoslynRules.CountAssignmentsTo(ex, "S._blindOpen") == 1
            && RoslynRules.HasIdentifier(ex, "_blindOpenSince") && RoslynRules.HasIdentifier(ex, "_blindOpen")
            && RoslynRules.HasIdentifier(ex, "_blindRev") && RoslynRules.HasIdentifier(ex, "_blindWorld"),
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
        bool setsBlindRoundFor = ms.DescendantNodes().OfType<AssignmentExpressionSyntax>().Any(a =>
            RoslynRules.Compact(a.Left) == "f.BlindRoundFor"
            && RoslynRules.HasMemberAccess(a.Right, "S._blindOpen") && RoslynRules.HasMemberAccess(a.Right, "S._blindOpenSince"));
        Program.Check(setsBlindRoundFor,
            "MVG 호스트문채집 검수 2 N2 wiring: the facts carry how long the open round has run (only after a build that ended in it)");
        // N3: another world clears my doors (AIMemory.Ensure → AIEdge.ClearWorld) — they are the readers of my doors: this member's own door
        // (IsMyDoorTile), another member's team door (TeamDoorTile: s.myDoors), the save (ExportMyDoors); the test command keeps them
        var mem = RoslynRules.Parse("AIMemory.cs");
        var eg = RoslynRules.Parse("AIEdge.cs");
        var pl = RoslynRules.Parse("AIEdge.Place.cs");
        var ensure = RoslynRules.FindMethod(mem, "Ensure", "AIMemory", 0);
        var clearWorld = RoslynRules.FindMethod(eg, "ClearWorld");
        var clearMem = RoslynRules.FindMethod(eg, "ClearMemory");
        var isMyDoor = RoslynRules.FindMethod(eg, "IsMyDoorTile");
        var teamDoor = RoslynRules.FindMethod(pl, "TeamDoorTile");
        var exportMyDoors = RoslynRules.FindMethod(pl, "ExportMyDoors");
        Program.Check(RoslynRules.OrderOk(ensure,
                n => RoslynRules.CallSpan(n, "AIEdge.ClearWorld"),
                n => RoslynRules.CallSpan(n, "AIEdge.Import"))
            && !RoslynRules.HasCall(mem, "AIEdge.ClearMemory")
            && RoslynRules.HasCall(clearWorld, "ClearMemory") && RoslynRules.HasCall(clearWorld, "s.myDoors.Clear")
            && RoslynRules.HasCall(clearWorld, "s.myDoorLook.Clear") && RoslynRules.HasAssignmentTo(clearWorld, "s.myDoorLookAt")
            && RoslynRules.HasCall(clearWorld, "NotePlanMutation")
            && !RoslynRules.HasIdentifier(clearMem, "myDoors")
            && RoslynRules.HasStringLiteral(eg, "[시험용] 둘레 기억을 지움", false)
            && RoslynRules.HasCall(isMyDoor, "S.doors.ContainsKey") && RoslynRules.HasCall(isMyDoor, "S.myDoors.Contains")
            && RoslynRules.HasCall(teamDoor, "s.doors.ContainsKey") && RoslynRules.HasCall(teamDoor, "s.myDoors.Contains")
            && RoslynRules.HasMemberAccess(exportMyDoors, "S.myDoors"),
            "MVG 호스트문채집 검수 2 N3: a member moving W1 → W2 drops its W1 doors before the W2 memory loads — no W1 door is its own door, another member's team door or written to W2's save; '/ai edge forget' still keeps my doors");
        // L4: the team door reads the member's world without making its memory slot
        var worldOfPeek = RoslynRules.FindMethod(mem, "WorldOfPeek");
        Program.Check(RoslynRules.HasCall(worldOfPeek, "a.Peek") && RoslynRules.HasMemberAccess(worldOfPeek, "AISlot.Memory")
            && RoslynRules.CountCalls(pl, "AIMemory.WorldOfPeek") == 2 && !RoslynRules.HasCall(pl, "AIMemory.WorldOf"),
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
        // the rules agree: N1 (-3,0) inside the fence is picked; with an in-fence dig available, the past-fence dig is excluded;
        // when ONLY a past-fence blind dig exists, fallback unlocks it and keeps continue across ticks
        var sp = new MoveRunState(733);
        var rp = L(Blind(-3, 0), Ctl("wait"));
        var pp = sp.Decide(rp, G(0f, 0f, 0f), P);
        var sqBoth = new MoveRunState(734);
        sqBoth.Decide(L(Ctl("wait")), G(0f, 20f, 0f), P);   // nearest 40, fence max(56, 60)=60 at (0,0)
        var rqBoth = L(Blind(-5, 0), Blind(20, 0), Ctl("wait"));
        var pqBoth = sqBoth.Decide(rqBoth, G(1f, 0f, 0f), P);
        var sqOnly = new MoveRunState(736);
        sqOnly.Decide(L(Ctl("wait")), G(0f, 20f, 0f), P);   // nearest 40
        var rqOnly = L(Blind(-5, 0), Ctl("wait"));
        var pqOnly = sqOnly.Decide(rqOnly, G(1f, 0f, 0f), P);
        var pqOnlyCont = sqOnly.Decide(L(Ctl("continue", "dig:-5,0"), Ctl("stop_action")), G(6f, -1f, 0f, running: "dig:-5,0"), P);
        Program.Check(pp.Index == 0 && pp.Rule == "M-못본곳파기"
            && sqBoth.NearLine == 40f && pqBoth.Index == 1 && pqBoth.Rule == "M-못본곳파기" && pqBoth.Why.Contains("목적지에서 멀어지는 선택지 1개 뺌")
            && pqOnly.Index == 0 && pqOnly.Rule == "M-못본곳파기" && pqOnly.Why.Contains("울타리 밖 우회 출구 허용") && pqOnlyCont.Rule == "M-탐험계속",
            $"MVG 호스트문채집 검수 1 M2: in-fence blind dig beats fenced dig; solo fenced blind dig falls back and keeps continue: {K(rp, pp)} / both={K(rqBoth, pqBoth)} / solo={K(rqOnly, pqOnly)}->{pqOnlyCont.Rule}");
        // nothing inside the fence: 'nothing to pick' goes upward with the build's note (the ends past the fence said)
        var gn = G(0f, 0f, 0f); gn.BlindNote = "기억한 탐색 끝 4곳 가운데 3곳을 봤고 벽 16개·걷기 80칸 안에서 팔 수 있는 길 없음, 목적지에서 멀어지는 끝 1곳은 헤맴 상한 밖이라 뺌";
        var pn = new MoveRunState(735).Decide(L(Ctl("wait")), gn, P);
        Program.Check(pn.Nothing && pn.Replan && pn.ReplanReason.Contains("못 본 곳 파기 0번 해 봄(" + gn.BlindNote + ")"),
            "MVG 호스트문채집 검수 1 M2: no end inside the fence — 'nothing to pick' is said upward, with the ends left out past the fence: " + pn.ReplanReason);
        // the refusals: let go only after a whole round (the last build's queue ran out)
        var mem = new List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)>
        {
            (1, 0, 10f, 0, MoveBlindRules.BlindRejectKind.WallLimit),
            (2, 0, 100f, 0, MoveBlindRules.BlindRejectKind.WallLimit)
        };
        int k0 = MoveBlindRules.ForgetRefused(mem, 50f, false); int c0 = mem.Count;
        int k1 = MoveBlindRules.ForgetRefused(mem, 50f, true); int c1 = mem.Count;
        Program.Check(k0 == 0 && c0 == 2 && k1 == 1 && c1 == 1 && mem[0].x == 2 && MoveBlindRules.ForgetRefused(null, 50f, true) == 0,
            $"MVG 호스트문채집 검수 1 M2: a refusal past RefusedSeconds stays until a whole round was seen, then it goes (the fresher one stays): {k0}/{c0} {k1}/{c1}");
        // wiring
        var ex = RoslynRules.Parse("AIBrain.Candidates.Explore.cs");
        var bd = RoslynRules.Parse("AIBrain.BlindDig.cs");
        var digOutSteps = RoslynRules.FindMethod(ex, "DigOutSteps");
        var blindQueue = RoslynRules.FindMethod(bd, "MoveScriptBlindQueue");
        var tierLoop = digOutSteps.DescendantNodes().OfType<ForStatementSyntax>()
            .FirstOrDefault(f => f.Condition != null && RoslynRules.Compact(f.Condition) == "tier<3");
        string tierLoopSrc = tierLoop != null ? tierLoop.ToFullString() : "";
        int iTier0 = tierLoopSrc.IndexOf("if (tier == 0) tierEnds = directEnds;", StringComparison.Ordinal);
        int iTier1 = tierLoopSrc.IndexOf("else if (tier == 1) tierEnds = deepEnds;", StringComparison.Ordinal);
        int iTier2 = tierLoopSrc.IndexOf("bool fenceFallback = tier == 2;", StringComparison.Ordinal);
        var fbGuardIf = tierLoop?.DescendantNodes().OfType<IfStatementSyntax>()
            .FirstOrDefault(i => RoslynRules.HasIdentifier(i.Condition, "fenceFallback")
                && RoslynRules.HasIdentifier(i.Condition, "added")
                && RoslynRules.HasIdentifier(i.Condition, "ranOut")
                && RoslynRules.HasMemberAccess(i.Condition, "rejects.Fenced")
                && RoslynRules.HasMemberAccess(i.Condition, "JudgeWalk.New")
                && RoslynRules.HasIdentifier(i.Condition, "hasJudgeDig")
                && RoslynRules.HasMemberAccess(i.Condition, "AIBrain.BlindFenceFallbackWanted")
                && i.Statement.DescendantNodesAndSelf().OfType<BreakStatementSyntax>().Any());
        Program.Check(RoslynRules.HasCall(ex, "MoveBlindRules.ForgetRefused") && !RoslynRules.HasCall(ex, "S._blindAvoid.RemoveAll")
            && RoslynRules.HasAssignmentTo(digOutSteps, "ranOut") && RoslynRules.HasCall(digOutSteps, "MoveBlindRules.RoundAfter")
            && RoslynRules.HasMemberAccess(digOutSteps, "bq.Fenced") && RoslynRules.HasCall(digOutSteps, "MoveBlindRules.NoOfferNote")
            && RoslynRules.HasCall(blindQueue, "run.St.BuildFence") && RoslynRules.HasCall(blindQueue, "MoveBlindRules.FenceLine")
            && RoslynRules.HasMemberAccess(blindQueue, "AIGoals.GoalRevision")
            && tierLoop != null && iTier0 > 0 && iTier1 > iTier0 && iTier2 > 0 && iTier2 < iTier0 && fbGuardIf != null
            && tierLoopSrc.Contains("MoveBlindRules.ShouldEnterDeepTier(")
            && tierLoopSrc.Contains("allowFenceFallback: fenceFallback")
            && blindQueue.ToFullString().Contains("fenceFallback: allowFenceFallback")
            && MoveBlindRules.BuildQueue(new List<(int, int, int, int)> { (0, 0, 4, 1), (10, 0, 1, 1) }, 0, 0, P, null, true, 10, 0, 4).Fenced == 1,
            "MVG 호스트문채집 검수 1 M2 wiring: the build runs direct(0)->deep(1)->fenceFallback(2) in order, blocks fallback when earlier tiers add or queue has not run out, and forwards fenceFallback to BuildQueue");
    }

    // BlindPending wait cap: releases solo BlindPending suppression after 15s without marking NoPath or exhausting WorkApproach.
    static void BlindPendingTimeout()
    {
        var me = new WayMemoryTests.Me();
        var mem = new AIWayMemory();
        MoveRunFacts DestPend(float now, bool judged = true) => new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = now, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "시험 장소", DestJudged = judged,
            BlindPending = true, Way = mem, WayNow = new WayNowAt(me, now),
        };
        var st = new MoveRunState(761);
        var p0 = st.Decide(L(Ctl("wait")), DestPend(0f), P);
        var p10 = st.Decide(L(Ctl("wait")), DestPend(10f), P);
        var p14 = st.Decide(L(Ctl("wait")), DestPend(14.9f), P);
        var p15 = st.Decide(L(Ctl("wait")), DestPend(15f), P);
        bool noPathRec = mem.Find(WayPlace.Tile(20, 0), new WayNowAt(me, 16f)) != null;
        Program.Check(P.BlindPendingMaxWaitSeconds == 15f
            && !p0.Nothing && !p0.BlindPendingTimedOut && !p0.Replan && p0.Why.Contains("찾는 중이라 기다림")
            && !p10.Nothing && !p14.Nothing && !p14.Replan
            && p15.Nothing && p15.BlindPendingTimedOut && p15.Replan
            && !p15.Why.Contains("찾는 중이라 기다림") && p15.Why.Contains("탐색 대기 상한 초과")
            && p15.ReplanReason.Contains("못 본 곳 파기 탐색 대기가 상한(15초)을 넘어 사실로 보고함.")
            && !p15.ReplanReason.Contains("판단 창")
            && p15.DestState != null && p15.DestState.Kind == DestStateKind.NoWay
            && !p15.NoPathJudged && !noPathRec,
            $"MVG BlindPending 15s timeout: t14.9={p14.Nothing}/{p14.Replan}, t15={p15.Nothing}/{p15.BlindPendingTimedOut}/{p15.Replan}, kind={p15.DestState?.Kind}, noPath={p15.NoPathJudged}/{noPathRec} '{p15.ReplanReason}'");

        // MayAskUpward gap still gates actual upward send even after 15s solo suppression ends.
        var stGap = new MoveRunState(762);
        stGap.LastReplanAt = 5f;
        stGap.Decide(L(Ctl("wait")), Ex(10f, 0f, 0f, pending: true), P);
        var pGapHeld = stGap.Decide(L(Ctl("wait")), Ex(25f, 0f, 0f, pending: true), P);
        var pGapSent = stGap.Decide(L(Ctl("wait")), Ex(5f + P.ReplanGapSeconds + 1f, 0f, 0f, pending: true), P);
        Program.Check(pGapHeld.Nothing && pGapHeld.BlindPendingTimedOut && !pGapHeld.Replan
            && pGapSent.Nothing && pGapSent.BlindPendingTimedOut && pGapSent.Replan,
            $"MVG BlindPending MayAskUpward gap: held={pGapHeld.Nothing}/{pGapHeld.Replan}, sent={pGapSent.Nothing}/{pGapSent.Replan}");

        // AwayAt resets the BlindPending timer so waiting 10s + away + 10s does not fire early.
        var stReset = new MoveRunState(763);
        stReset.Decide(L(Ctl("wait")), Ex(0f, 0f, 0f, pending: true), P);
        stReset.Decide(L(Ctl("wait")), Ex(10f, 0f, 0f, pending: true), P);
        stReset.AwayAt(11f);
        var pAfterAway = stReset.Decide(L(Ctl("wait")), Ex(20f, 0f, 0f, pending: true), P);
        var pAfterAway10 = stReset.Decide(L(Ctl("wait")), Ex(30f, 0f, 0f, pending: true), P);
        Program.Check(!pAfterAway.Nothing && !pAfterAway10.Nothing && !pAfterAway10.BlindPendingTimedOut,
            $"MVG BlindPending AwayAt reset: t20={pAfterAway.Nothing}, t30={pAfterAway10.Nothing}");

        // WorkApproach does not exhaust as DestApproachCause.Nothing or record NoPath on BlindPending timeout alone.
        var memW = new AIWayMemory();
        MoveRunFacts WorkPend(float now) => new MoveRunFacts
        {
            Step = GoalKind.Craft, WorkApproach = true, Now = now, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "작업대", DestJudged = true,
            BlindPending = true, Way = memW, WayNow = new WayNowAt(me, now),
        };
        var stWork = new MoveRunState(764);
        stWork.Decide(L(Ctl("wait")), WorkPend(0f), P);
        var pw16 = stWork.Decide(L(Ctl("wait")), WorkPend(16f), P);
        Program.Check(pw16.Nothing && pw16.BlindPendingTimedOut && !pw16.Replan
            && pw16.WorkCause == DestApproachCause.None && !pw16.NoPathJudged && memW.Live.Count == 0,
            $"MVG BlindPending WorkApproach non-exhaust: nothing={pw16.Nothing} timedOut={pw16.BlindPendingTimedOut} replan={pw16.Replan} cause={pw16.WorkCause} live={memW.Live.Count}");

        // Follow: after an earlier no_way report, 15s BlindPending timeout uses distinct "blind_timeout" key and reports once, then deduplicates.
        MoveRunFacts FollowPend(float now, bool pending) => new MoveRunFacts
        {
            Step = GoalKind.Follow, Now = now, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 100,
            HasDest = true, DestX = 20f, DestY = 0f, DestLabel = "호스트",
            HostKnown = true, HostVisible = false, HostAlive = true, HostNear = false,
            HostKey = "follow:host", HostLabel = "호스트", HostX = 20f, HostY = 0f,
            BlindPending = pending,
        };
        var stFol = new MoveRunState(765);
        var pfNoWay = stFol.Decide(L(Ctl("wait")), FollowPend(0f, false), P);
        stFol.MarkFollowReported(pfNoWay.FollowReportKey);
        var pfWait = stFol.Decide(L(Ctl("wait")), FollowPend(130f, true), P);
        var pfWait10 = stFol.Decide(L(Ctl("wait")), FollowPend(140f, true), P);
        var pfTimeout = stFol.Decide(L(Ctl("wait")), FollowPend(145f, true), P);
        stFol.MarkFollowReported(pfTimeout.FollowReportKey);
        var pfDup = stFol.Decide(L(Ctl("wait")), FollowPend(300f, true), P);
        Program.Check(pfNoWay.Replan && pfNoWay.FollowReportKey == "follow:host|no_way"
            && !pfWait.Nothing && !pfWait.Replan && !pfWait10.Nothing && !pfWait10.Replan
            && pfTimeout.Nothing && pfTimeout.BlindPendingTimedOut && pfTimeout.Replan
            && pfTimeout.FollowReportKey == "follow:host|blind_timeout"
            && pfTimeout.ReplanReason.Contains("상한(15초)")
            && pfDup.Nothing && pfDup.BlindPendingTimedOut && !pfDup.Replan,
            $"MVG BlindPending follow timeout key: noWay={pfNoWay.FollowReportKey}, timeout={pfTimeout.Replan}/{pfTimeout.FollowReportKey}, dup={pfDup.Replan}");
    }

    // 막힘 말 나누기 (사용자 결정 2026-11-15 "막힘 말 나누기 하자"; gpt막힘조사 findings.md ③ · ④-2): the exit not found again after
    // the map was analysed anew is its own halt with its own words (no wall or collision was read); the upward fact says the
    // map verdict's range for 'dig to new ground'
    static void BlockedWords()
    {
        // 1 the halt words: the crossing's re-find failing is Relost with its own words (no '막힘')
        Program.Check(MoveRunState.HaltWords(MoveHalt.Relost) == "지도가 바뀌어 고른 출구를 다시 못 찾음"
            && !AITravelRules.RelostReason.Contains("막히") && AITravelRules.RelostReason.Contains("벽·막힘을 확인한 것은 아님"),
            "MVG 막힘 말 1: the exit not found again after the map changed is MoveHalt.Relost with its own words (no '막힘')");
        // 2 the travel skill says it so, and the other 'blocked' words that read no wall: the reserved exit gone from the analysis, the seen side
        var tv = RoslynRules.Parse("AITravel.cs");
        bool relostHalt = tv.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "Halt")
            && RoslynRules.HasMemberAccess(inv, "MoveHalt.Relost")
            && RoslynRules.HasMemberAccess(inv, "AITravelRules.RelostHalt")
            && RoslynRules.HasMemberAccess(inv, "AITravelRules.RelostReason"));
        Program.Check(relostHalt
            && !RoslynRules.HasStringLiteral(tv, "고른 출구가 막힘") && !RoslynRules.HasStringLiteral(tv, "막힘 또는 모양이 바뀜")
            && RoslynRules.HasStringLiteral(tv, "(모양이 바뀜, 벽·막힘을 확인한 것은 아님)")
            && !RoslynRules.HasStringLiteral(tv, "고른 쪽 끝이 막힘")
            && RoslynRules.HasMemberAccess(tv, "MoveHalt.SideNone") && RoslynRules.HasMemberAccess(tv, "MoveHalt.SideMany")
            && RoslynRules.HasCall(tv, "ExitOutcomes.OutcomeWord")
            && RoslynRules.HasStringLiteral(tv, "선택한 통로가 지금 막힘", false),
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
        float every = 0f, float fence = -1f, bool roundHold = true, bool closeOnOffer = true, List<float> openFor = null, List<(int b, int i)> planLog = null, bool keepGoing = false, bool allowFenceFallback = false)
    {
        var memory = new List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)>(); offered = new List<int>(); bool round = false; float openSince = -1f; int first = 0;
        for (int b = 1; b <= maxBuilds; b++)
        {
            float now = b * every;
            MoveBlindRules.ForgetRefused(memory, now, round || !roundHold);
            var avoid = memory.ConvertAll(m => (m.x, m.y, m.r));
            var q = MoveBlindRules.BuildQueue(ends, 0, 0, P, avoid, hasDest, dx, dy, fence);
            int plans = 0; offered = new List<int>(); bool ranOut = false;
            for (; ; )
            {
                int i = q.Next();
                if (i < 0) { ranOut = true; break; }
                if (offered.Count >= AINoProgress.DigOutChoices || plans >= AINoProgress.DigOutPlanTries) break;
                plans++; q.Planned(); planLog?.Add((b, i));
                if (fits(i)) offered.Add(i); else memory.Add((ends[i].x, ends[i].y, now + MoveBlindRules.RefusedSeconds, MoveBlindRules.RefuseRadius(false), MoveBlindRules.BlindRejectKind.WallLimit));
            }
            if (allowFenceFallback && offered.Count == 0 && ranOut && q.Fenced > 0)
            {
                var qFb = MoveBlindRules.BuildQueue(ends, 0, 0, P, avoid, hasDest, dx, dy, fence, fenceFallback: true);
                int fbPlans = 0; bool fbRanOut = false;
                for (; ; )
                {
                    int i = qFb.Next();
                    if (i < 0) { fbRanOut = true; break; }
                    if (offered.Count >= AINoProgress.DigOutChoices || fbPlans >= AINoProgress.DigOutPlanTries) break;
                    fbPlans++; qFb.Planned(); planLog?.Add((b, i));
                    if (fits(i)) offered.Add(i); else memory.Add((ends[i].x, ends[i].y, now + MoveBlindRules.RefusedSeconds, MoveBlindRules.RefuseRadius(false), MoveBlindRules.BlindRejectKind.WallLimit));
                }
                ranOut &= fbRanOut;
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
        // ⑦ M2 + fence fallback: in-fence ends are tried first; once exhausted, fenceFallback opens fenced ends in pure
        // destination-distance order (no NearOrder preemption)
        float m2f7 = MoveBlindRules.FenceLine(40f, 60f, P), m2f7b = MoveBlindRules.FenceLine(60f, 60f, P);
        int m2b7 = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out _, every: 5f, fence: m2f7);
        int m2b7Fb = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out var m2o7Fb, every: 5f, fence: m2f7, allowFenceFallback: true);
        int m2b7b = BlindBuilds(r3, true, 60f, 0f, i => i == 3, 5, out var m2o7b, every: 5f, fence: m2f7b);
        var m2p7 = MoveBlindRules.Pick(r3, 0, 0, true, 60f, 0f, P, (List<(int x, int y, int r)>)null, m2f7);
        var m2n7 = MoveBlindRules.NearOrder(r3, 0, 0, P, null, true, 60f, 0f, m2f7);
        // Body (0,0), dest (60,0), fence 60: (0,12)=61.19, (0,14)=61.61, (-3,0)=63.00 (manhattan 3 from body, within bodyLine+4=64).
        // fenceFallback=true must yield pure destination-distance order 0,1,2 without NearOrder cutting (-3,0) ahead of (0,14).
        var fbOrderEnds = new List<(int x, int y, int novelty, int cost)> { (0, 12, 4, 20), (0, 14, 4, 20), (-3, 0, 4, 20) };
        var qFbOrder = MoveBlindRules.BuildQueue(fbOrderEnds, 0, 0, P, null, true, 60f, 0f, m2f7, fenceFallback: true);
        var fbOrder = new List<int>();
        for (int fk; (fk = qFbOrder.Next()) >= 0;) { fbOrder.Add(fk); qFbOrder.Planned(); }
        Row("⑦ M2 dest (60,0): (-5,0) past fence 60 — blocked normally, unlocked by fallback in pure dest-distance order",
            m2f7 == 60f && m2b7 == 0 && m2b7Fb == 1 && m2o7Fb.Count == 1 && m2o7Fb[0] == 3
            && m2p7.Count == 3 && !m2p7.Contains(3) && !m2n7.Contains(3)
            && qFbOrder.Fenced == 0 && string.Join(",", fbOrder) == "0,1,2"
            && MoveBlindRules.FencedOut(r3, 0, 0, P, true, 60f, 0f, m2f7) == 1
            && MoveBlindRules.FencedOut(new List<(int x, int y, int novelty, int cost)> { (-200, 0, 4, 20) }, 0, 0, P, true, 60f, 0f, m2f7) == 0
            && m2f7b == 76f && m2b7b == 1 && m2o7b.Count == 1 && m2o7b[0] == 3,
            $"fence {m2f7}: strict={m2b7}, fallback={m2b7Fb}[{string.Join(",", m2o7Fb)}], fbOrder=[{string.Join(",", fbOrder)}]");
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

    // a way breaking more walls than BreakMaxWalls waits for a new exit toward the destination only while ExploreStep could walk
    // one: an exit past the fence or only back to ground given up does not hold it; a held way is named in what is said upward
    static void HeldWalk()
    {
        // look 1: body (50,0), destination (60,0) — nearest 10, the fence 26; look 2 from (48,0)
        MoveRunState Near(uint seed) { var s = new MoveRunState(seed); s.Decide(L(Ctl("wait")), G(0f, 50f, 0f, seen: 100), P); return s; }
        MoveRunFacts Look2() => G(1f + P.ReplanGapSeconds, 48f, 0f, seen: 101);
        // (a) the only new exit lies past the fence (its new ground (20,0) is 40 from the destination): the 8-wall way at once
        var ra = L(Walk(58, 0, 40, walls: 8), Exit(47, 0, 3, 20, 0), Ctl("wait"));
        var pa = Near(301).Decide(ra, Look2(), P);
        Program.Check(pa.Rule == "M-목적지로" && pa.Index == 0 && !pa.Nothing && pa.Why.Contains("부술 벽 8개") && pa.Why.Contains("새 곳 출구 1개는 가장 가까웠던 10칸 + 상한 16칸 밖이라 벽 8개 길로 감"),
            $"MVG 파고 가기 (a): every new exit toward the destination past the fence — the way breaking 8 walls is dug at once (was M-기다림, nothing to pick): {pa.Rule} '{pa.Why}'");
        // (b) a new exit inside the fence ((55,0): 5 from the destination) holds the way as before
        var rb = L(Walk(58, 0, 40, walls: 8), Exit(47, 0, 3, 20, 0), Exit(52, 0, 3, 55, 0), Ctl("wait"));
        var pb = Near(302).Decide(rb, Look2(), P);
        Program.Check(pb.Rule == "M-목적지쪽탐험" && pb.Index == 2 && pb.Why.Contains("벽 8개를 부숨(한도 4)") && pb.DestState != null && pb.DestState.Kind == DestStateKind.Held && DestStateWords.HeldWay(pb.DestState) == "아는 길 40칸·부술 벽 8개",
            $"MVG 파고 가기 (b): a new exit inside the fence — that new ground first, the way held: {pb.Rule} {K(rb, pb)} '{pb.Why}'");
        // (e) an explosive way stays out whatever the exits
        var boom = Walk(58, 0, 40, walls: 8); boom.Explosive = true;
        var pe1 = Near(303).Decide(L(boom, Exit(47, 0, 3, 20, 0), Ctl("wait")), Look2(), P);
        Program.Check(pe1.Rule != "M-목적지로",
            $"MVG 파고 가기 (e): an explosive way is not taken because the exits are past the fence: {pe1.Rule}");
        // (f) only a known exit inside the fence beside the far new exit: the way is dug, not the known exit walked meanwhile
        var rf = L(Walk(58, 0, 40, walls: 8), Exit(47, 0, 3, 20, 0), Exit(52, 0, 3, 0, 0, known: true), Ctl("wait"));
        var pf = Near(305).Decide(rf, Look2(), P);
        Program.Check(pf.Rule == "M-목적지로" && pf.Index == 0, $"MVG 파고 가기 (f): with no new exit to walk a known exit does not hold the 8-wall way: {pf.Rule} {K(rf, pf)}");
        // (c) held while the exploration toward the destination runs and no progress is left: the held way is said upward
        var sc = new MoveRunState(306);
        var c1 = sc.Decide(L(Walk(58, 0, 40, walls: 6), Exit(3, 0, 25, 40, 0), Ctl("wait")), G(0f, 0f, 0f), P);
        sc.StallSteps = P.MaxSelfSteps + 1;
        var c2 = sc.Decide(L(Ctl("continue", "travel:area:1:3,0"), Walk(58, 0, 40, walls: 6)), G(3f, 2f, 0f, running: "travel:area:1:3,0"), P);
        Program.Check(c1.Rule == "M-목적지쪽탐험" && c2.Index == 0 && c2.DestState != null && c2.DestState.Kind == DestStateKind.Held && DestStateWords.HeldWay(c2.DestState) == "아는 길 40칸·부술 벽 6개" && c2.Replan && c2.ReplanReason.Contains("아는 길 40칸·부술 벽 6개 길은 한도 4개를 넘어 미루는 중."),
            $"MVG 파고 가기 (c): the held way is named when no progress is said upward (not 'no known way'): {c2.Rule} '{c2.ReplanReason}'");
        // (d) the only new exit leads back into the room stood in before, to ground given up (M-포기한땅뿐): the way at once
        var sd = new MoveRunState(2048716873u);
        MoveRunFacts D(float now, float x, float y, int room) => new MoveRunFacts { Step = GoalKind.Goto, Now = now, X = x, Y = y, Hp = 100, MaxHp = 100, Hunger = 80, SeenCells = 3470, Room = room,
            HasDest = true, DestX = -90f, DestY = 80f, DestLabel = "시험 장소" };
        MoveRunRow Ex(string key, int gx, int gy, int side, int path, int fx, int fy, int[] to) => new MoveRunRow { Kind = "explore", Key = key, ExKey = MoveRunState.ExKeyOf("explore", key, gx, gy), Dist = 2, X = gx, Y = gy,
            GateSteps = 2, Path = path, ExitMark = AIExploreJudge.ExitNew, Visits = 1, ToRooms = to, FX = fx, FY = fy, HasFrontier = true };
        var dx = Ex("travel:area:600:-65,65", -65, 65, 600, 70, -80, 79, null);
        var d1 = sd.Decide(L(dx), D(560f, -63f, 63f, 600), P);
        sd.NoteEnd(dx.Key, 1, "시험: 갈래를 놓음", 561f, P);
        bool gaveUp = sd.GaveUpNear(-79f, 77f, 570.4f, P);
        var rd = L(Ex("travel:restart:84:-62,63", -62, 63, 592, 45, -79, 77, new[] { 600 }), Walk(-88, 80, 40, walls: 6), Ctl("wait"));
        var pd = sd.Decide(rd, D(570.4f, -62f, 62f, 592), P);
        Program.Check(d1.Index == 0 && gaveUp && sd.PrevRoom == 600 && pd.Rule == "M-목적지로" && pd.Index == 1 && !pd.Nothing && pd.Why.Contains("포기한 땅 쪽이라 벽 6개 길로 감") && !X(sd, "exit:-62,63", 571f),
            $"MVG 파고 가기 (d): the only new exit goes back to ground given up — the 6-wall way at once, that exit not left out (was held, then M-포기한땅뿐 and M-기다림): first {d1.Rule}, given up {gaveUp}, prev room {sd.PrevRoom}, {pd.Rule} {K(rd, pd)} '{pd.Why}'");
    }

    // Destination walk rest notification: one upward notice per rest window (45s/300s), digedge wording, no firing on keep/stop,
    // no consumption when another trigger takes the head, auto-resume after rest, and immediate retry on fresh MoveRunState.
    static void DestRestNotify()
    {
        // 1) 45s failure rest: fires once at t+5, stays silent across t+20 and t+40, then resumes after 45s.
        var st45 = new MoveRunState(401);
        st45.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        st45.NoteEnd(new WalkEnd { RunKey = "dig:58,0", Status = WalkEndStatus.Failed, Reason = "길 막힘" }, 1, 1f, P);
        var p1 = st45.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(5f, 0f, 0f, seen: 100), P);
        var p2 = st45.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(20f, 0f, 0f, seen: 101), P);
        var p3 = st45.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(40f, 0f, 0f, seen: 102), P);
        var pAfter = st45.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(50f, 0f, 0f, seen: 103), P);
        bool ok45 = p1.Replan && !p1.Nothing && p1.DestRestWait && p1.ReplanReason.Contains("시험 장소") && p1.ReplanReason.Contains("파기 칸 (58,0)") && p1.ReplanReason.Contains("41초 남음")
            && !p2.Replan && !p3.Replan && pAfter.Rule == "M-목적지로" && !pAfter.Replan;
        Program.Check(ok45, $"MVG DestRest 45s single notice & resume: p1={p1.Replan} p2={p2.Replan} p3={p3.Replan} after={pAfter.Rule} '{p1.ReplanReason}'");

        // 2) Early returns M-하던일유지 and M-탐색멈춤 clear DestRestWait and do not fire destRestSay.
        var stKeep = new MoveRunState(403);
        stKeep.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        stKeep.NoteEnd("dig:58,0", 1, "길 막힘", 1f, P);
        var pk = stKeep.Decide(L(Walk(58, 0, 40), Ctl("continue", "other:1")), G(2f, 0f, 0f, running: "other:1"), P);
        var stStop = new MoveRunState(404);
        stStop.Decide(L(Walk(58, 0, 40)), G(0f, 0f, 0f), P);
        stStop.NoteEnd("dig:58,0", 1, "길 막힘", 1f, P);
        var stopFact = G(2f, 0f, 0f, running: "travel:area:1:3,0"); stopFact.Standing = true;
        var ps = stStop.Decide(L(Walk(58, 0, 40), Ctl("stop_action", "travel:area:1:3,0")), stopFact, P);
        Program.Check(pk.Rule == "M-하던일유지" && !pk.DestRestWait && !pk.Replan && ps.Rule == "M-탐색멈춤" && !ps.DestRestWait && !ps.Replan,
            $"MVG DestRest cleared on keep/stop: keep={pk.Rule}/{pk.DestRestWait}/{pk.Replan}, stop={ps.Rule}/{ps.DestRestWait}/{ps.Replan}");

        // 3) Fresh MoveRunState (new set) retries immediately.
        var stFresh = new MoveRunState(406);
        var pf = stFresh.Decide(L(Walk(58, 0, 40), Ctl("wait")), G(5f, 0f, 0f), P);
        Program.Check(pf.Rule == "M-목적지로" && !pf.Replan, $"MVG DestRest fresh state retries immediately: {pf.Rule}");
    }

    static void DestTakeoverMatch()
    {
        // Stale dig to old destination (85,-23) is not taken over when goal switches to recover_grave at (-85,63).
        var stGrave = new MoveRunState(501);
        var graveRows = L(Ctl("continue", "dig:85,-23", true), Walk(-85, 62, 120), Exit(-10, 10, 12, -40, 30), Ctl("wait"));
        var pGrave = stGrave.Decide(graveRows, G(0f, 0f, 0f, GoalKind.Grave, -85f, 63f, running: "dig:85,-23"), P);
        Program.Check(pGrave.Rule == "M-목적지로" && pGrave.Index == 1 && stGrave.CommitRunKey == "dig:-85,62",
            $"MVG takeover mismatch (grave): stale dig:85,-23 is not taken over for grave (-85,63): {pGrave.Rule} {K(graveRows, pGrave)}");

        // Stale dig to grave (-85,63) is not taken over when goal switches to home at (0,0).
        var stHome = new MoveRunState(502);
        var homeRows = L(Ctl("continue", "dig:-85,63", true), Walk(0, 1, 90), Exit(-5, 0, 10, -2, 0), Ctl("wait"));
        var pHome = stHome.Decide(homeRows, G(0f, -40f, 20f, GoalKind.Home, 0f, 0f, running: "dig:-85,63"), P);
        Program.Check(pHome.Rule == "M-목적지로" && pHome.Index == 1 && stHome.CommitRunKey == "dig:0,1",
            $"MVG takeover mismatch (home): stale dig:-85,63 is not taken over for home (0,0): {pHome.Rule} {K(homeRows, pHome)}");

        // Exact d.Dest key match is taken over even without HasDest / beyond tolerance.
        var stExact = new MoveRunState(503);
        var exactRows = L(Ctl("continue", "dig:40,-10", true), Walk(40, -10, 35), Exit(10, 0, 12, 30, 0));
        var pExact = stExact.Decide(exactRows, G(0f, 0f, 0f, GoalKind.Goto, 0f, 0f, running: "dig:40,-10", hasDest: false), P);
        Program.Check(pExact.Rule == "M-가던길계속" && pExact.Index == 0 && stExact.CommitRunKey == "dig:40,-10",
            $"MVG takeover exact Dest row match: {pExact.Rule} {K(exactRows, pExact)}");

        // Stand tile within DestTakeoverMatchTiles (6) is taken over; beyond 6 tiles with no matching Dest row is not.
        var stNear = new MoveRunState(504);
        var pNear = stNear.Decide(L(Ctl("continue", "dig:54,0", true), Exit(10, 0, 12, 30, 0)), G(0f, 2f, 0f, GoalKind.Goto, 60f, 0f, running: "dig:54,0"), P);
        var stFar = new MoveRunState(505);
        var pFar = stFar.Decide(L(Ctl("continue", "dig:53,0", true), Exit(10, 0, 12, 30, 0)), G(0f, 2f, 0f, GoalKind.Goto, 60f, 0f, running: "dig:53,0"), P);
        Program.Check(pNear.Rule == "M-가던길계속" && pNear.Index == 0 && pFar.Rule != "M-가던길계속",
            $"MVG takeover tolerance boundary ({MoveRunState.DestTakeoverMatchTiles}): near(6)={pNear.Rule}, far(7)={pFar.Rule}");

        // MAF-1: rows containing ONLY [continue(stale dig:85,-23), stop_action, wait] under recover_grave (-85,63)
        // must stop instead of falling into M-하던일유지 (and wait if no stop_action exists).
        var stStopOnly = new MoveRunState(506);
        var staleOnlyRows = L(Ctl("continue", "dig:85,-23", true), Ctl("stop_action", "dig:85,-23"), Ctl("wait"));
        var pStopOnly = stStopOnly.Decide(staleOnlyRows, G(0f, 0f, 0f, GoalKind.Grave, -85f, 63f, running: "dig:85,-23"), P);
        var stWaitOnly = new MoveRunState(507);
        var pWaitOnly = stWaitOnly.Decide(L(Ctl("continue", "dig:85,-23", true), Ctl("wait")), G(0f, 0f, 0f, GoalKind.Grave, -85f, 63f, running: "dig:85,-23"), P);
        Program.Check(pStopOnly.Rule == "M-탐색멈춤" && pStopOnly.Index == 1 && !pStopOnly.Replan
            && pWaitOnly.Rule == "M-기다림" && pWaitOnly.Index == 1,
            $"MVG takeover mismatch fallback (MAF-1): with stop={pStopOnly.Rule}#{pStopOnly.Index} replan={pStopOnly.Replan}, without stop={pWaitOnly.Rule}#{pWaitOnly.Index}");
    }

    static void DangerWaitRouteAndStop()
    {
        // 1) MoveRunState.NearestRouteIndex, RemainingRoute & IsDangerWaitRule boundaries
        var path = new List<int2> { new int2(0, 0), new int2(1, 0), new int2(2, 0), new int2(2, 12), new int2(20, 12), new int2(20, 0) };
        var tiePath = new List<int2> { new int2(0, 0), new int2(2, 0), new int2(4, 0) };
        int idxNull = MoveRunState.NearestRouteIndex(null, new int2(0, 0), out int dNull);
        int idxEmpty = MoveRunState.NearestRouteIndex(new List<int2>(), new int2(0, 0), out int dEmpty);
        int idxTie = MoveRunState.NearestRouteIndex(tiePath, new int2(1, 0), out int dTie);
        bool nearIdxOk = idxNull == -1 && dNull == int.MaxValue
            && idxEmpty == -1 && dEmpty == int.MaxValue
            && idxTie == 1 && dTie == 1;
        var mid = MoveRunState.RemainingRoute(path, new int2(2, 12));
        var near2 = MoveRunState.RemainingRoute(path, new int2(2, 10));
        var tie = MoveRunState.RemainingRoute(tiePath, new int2(1, 0));
        var atEnd = MoveRunState.RemainingRoute(path, new int2(20, 0));
        var offRoute = MoveRunState.RemainingRoute(path, new int2(2, 9));
        var shortNull = MoveRunState.RemainingRoute(new List<int2> { new int2(0, 0) }, new int2(0, 0));
        var nullPath = MoveRunState.RemainingRoute(null, new int2(0, 0));
        bool remOk = mid != null && mid.Count == 3 && mid[0].Equals(new int2(2, 12)) && mid[2].Equals(new int2(20, 0))
            && near2 != null && near2.Count == 3 && near2[0].Equals(new int2(2, 12))
            && tie != null && tie.Count == 2 && tie[0].Equals(new int2(2, 0)) && tie[1].Equals(new int2(4, 0))
            && atEnd == null && offRoute == null && shortNull == null && nullPath == null;
        bool ruleOk = MoveRunState.IsDangerWaitRule(StepScriptState.RuleDangerWait)
            && MoveRunState.IsDangerWaitRule("M-따라가기위험대기")
            && !MoveRunState.IsDangerWaitRule("M-할일없음")
            && !MoveRunState.IsDangerWaitRule("")
            && !MoveRunState.IsDangerWaitRule(null);
        Program.Check(nearIdxOk && remOk && ruleOk,
            $"MVG danger wait helpers: NearestRouteIndex={nearIdxOk}, RemainingRoute={remOk}, IsDangerWaitRule={ruleOk}");

        // 2) Safe detour route stays M-가던길계속 even when straight chord crosses active danger spot
        var mSafe = new AIWayMemory();
        mSafe.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var detour = new List<int2> { new int2(0, 0), new int2(0, 12), new int2(20, 12), new int2(20, 0) };
        var stSafe = new MoveRunState(601);
        var startRow = Walk(20, 0, 44); startRow.Route = detour;
        var fStart = G(11f, 0f, 0f, GoalKind.Goto, 20f, 0f); fStart.Way = mSafe;
        var pStart = stSafe.Decide(L(startRow, Ctl("wait")), fStart, P);
        var contNoRoute = Ctl("continue", "dig:20,0", true);
        var fMid = G(15f, 0f, 12f, GoalKind.Goto, 20f, 0f, running: "dig:20,0"); fMid.Way = mSafe;
        var stNoRoute = new MoveRunState(602);
        stNoRoute.Decide(L(startRow, Ctl("wait")), fStart, P);
        var pFalseWait = stNoRoute.Decide(L(contNoRoute), fMid, P);
        var contDetour = Ctl("continue", "dig:20,0", true);
        contDetour.Route = MoveRunState.RemainingRoute(detour, new int2(0, 12));
        var pKeep = stSafe.Decide(L(contDetour), fMid, P);
        // Passed danger spot behind body is excluded by RemainingRoute
        var mBehind = new AIWayMemory();
        mBehind.NoteFlight(0f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var straightPath = new List<int2> { new int2(0, 0), new int2(10, 0), new int2(20, 0) };
        var stBehind = new MoveRunState(603) { CommitKey = "dig:20,0", CommitRunKey = "dig:20,0", CommitCat = MoveRunState.CatDest, CommitAt = 0f };
        var contBehind = Ctl("continue", "dig:20,0", true);
        contBehind.Route = MoveRunState.RemainingRoute(straightPath, new int2(10, 0));
        var fBehind = G(15f, 10f, 0f, GoalKind.Goto, 20f, 0f, running: "dig:20,0"); fBehind.Way = mBehind;
        var pBehind = stBehind.Decide(L(contBehind), fBehind, P);
        Program.Check(pStart.Rule == "M-목적지로" && pFalseWait.Rule == StepScriptState.RuleDangerWait
            && pKeep.Rule == "M-가던길계속" && pKeep.Index == 0
            && pBehind.Rule == "M-가던길계속" && pBehind.Index == 0,
            $"MVG continue route consistency: start={pStart.Rule}, chordWait={pFalseWait.Rule}, detourKeep={pKeep.Rule}#{pKeep.Index}, behindKeep={pBehind.Rule}#{pBehind.Index}");

        // 3) continue whose remaining Route crosses active danger spot without a wait row -> RuleDangerWait + Index=-1 + ClearCommit
        var mHot = new AIWayMemory();
        mHot.NoteFlight(10f, 12f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var stHot = new MoveRunState(604) { CommitKey = "dig:20,0", CommitRunKey = "dig:20,0", CommitCat = MoveRunState.CatDest, CommitAt = 0f };
        var contHot = Ctl("continue", "dig:20,0", true);
        contHot.Route = MoveRunState.RemainingRoute(detour, new int2(0, 12));
        var fHot = G(15f, 0f, 12f, GoalKind.Goto, 20f, 0f, running: "dig:20,0"); fHot.Way = mHot;
        var pHot = stHot.Decide(L(contHot), fHot, P);
        Program.Check(pHot.Rule == StepScriptState.RuleDangerWait && pHot.Index == -1
            && stHot.CommitRunKey == "" && stHot.CommitCat == "",
            $"MVG continue hot route without wait: rule={pHot.Rule}, idx={pHot.Index}, commit='{stHot.CommitRunKey}/{stHot.CommitCat}'");

        // 4) Wiring checks across StepScript, MoveScript, GatherScript, CraftScript, Memory, CombatScript
        var stepTree = RoslynRules.Parse("AIBrain.StepScript.cs");
        var liveBodyPos = RoslynRules.FindMethod(stepTree, "TryLiveBodyPos");
        var runRoute = RoslynRules.FindMethod(stepTree, "RunningPlannedRoute", paramCount: 4);
        var stepFoodFill = RoslynRules.FindMethod(stepTree, "StepFoodFill");
        bool stepHelperOk = RoslynRules.HasCall(liveBodyPos, "AIBody.Pos")
            && RoslynRules.HasIdentifier(runRoute, "TunnelSkill")
            && RoslynRules.HasMemberAccess(runRoute, ".IsFastWalk")
            && RoslynRules.HasMemberAccess(runRoute, ".PlanNow")
            && RoslynRules.HasCall(runRoute, "TryLiveBodyPos")
            && RoslynRules.HasCall(runRoute, "MoveRunState.RemainingRoute")
            && RoslynRules.HasCall(runRoute, "AIEdge.StandTile")
            && RoslynRules.HasCall(stepFoodFill, "TryLiveBodyPos")
            && RoslynRules.HasCallWithArg(stepFoodFill, "AIWayLayer.Memory.MarkDangerRows", 0, "livePos.x")
            && RoslynRules.HasCallWithArg(stepFoodFill, "AIWayLayer.Memory.MarkDangerRows", 1, "livePos.z");

        var msTree = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var msPick = RoslynRules.FindMethod(msTree, "MoveScriptPick");
        var msApply = RoslynRules.FindMethod(msTree, "MoveScriptApply");
        var msDestRow = RoslynRules.FindMethod(msTree, "MoveDestRow");
        var msOthersRound = RoslynRules.FindMethod(msTree, "MoveOthersRound");
        bool msDestRouteOk = RoslynRules.HasAssignmentTo(msDestRow, "r.Route")
            && RoslynRules.HasMemberAccess(msDestRow, "way.path")
            && RoslynRules.HasAssignmentTo(msOthersRound, "r.Route")
            && RoslynRules.HasMemberAccess(msOthersRound, "rd.Plan.path");
        bool msNearestOk = msPick.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasCall(i.Statement, "MoveRunState.NearestRouteIndex")
            && RoslynRules.HasAssignmentTo(i.Statement, "f.WalkLeft"));
        bool msRouteOk = msPick.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "continue", false)
            && RoslynRules.HasAssignmentTo(i.Statement, "r.Route")
            && RoslynRules.HasCall(i.Statement, "RunningPlannedRoute"));
        bool msStopOk = msApply.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.Compact(i.Condition) == "c==null"
            && RoslynRules.HasCall(i.Statement, "MoveRunState.IsDangerWaitRule")
            && RoslynRules.HasCall(i.Statement, "StopSkillForDangerWait"));

        var gsTree = RoslynRules.Parse("AIBrain.GatherScript.cs");
        var gsPick = RoslynRules.FindMethod(gsTree, "GatherScriptPick");
        var gsApply = RoslynRules.FindMethod(gsTree, "GatherScriptApply");
        bool gsRouteOk = gsPick.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "continue", false)
            && RoslynRules.HasAssignmentTo(i.Statement, "r.Route")
            && RoslynRules.HasCall(i.Statement, "RunningPlannedRoute"));
        bool gsStopOk = gsApply.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.Compact(i.Condition) == "c==null"
            && RoslynRules.HasMemberAccess(i.Statement, "StepScriptState.RuleDangerWait")
            && RoslynRules.HasCall(i.Statement, "StopSkillForDangerWait"));

        var csTree = RoslynRules.Parse("AIBrain.CraftScript.cs");
        var csApply = RoslynRules.FindMethod(csTree, "CraftScriptApply");
        bool csStopOk = csApply.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.Compact(i.Condition) == "c==null"
            && RoslynRules.HasMemberAccess(i.Statement, "StepScriptState.RuleDangerWait")
            && RoslynRules.HasCall(i.Statement, "StopSkillForDangerWait"));

        var memTree = RoslynRules.Parse("AIWayLayer.Memory.cs");
        var markDanger = RoslynRules.FindMethod(memTree, "MarkDangerRows");
        bool memContRouteOk = markDanger.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "continue", false)
            && RoslynRules.HasCallWithArg(i.Statement, "mem.PeekDanger", 9, "r is MoveRow cmv ? cmv.Route : null"));

        var cbTree = RoslynRules.Parse("AIBrain.CombatScript.cs");
        var rangedPath = RoslynRules.FindMethod(cbTree, "CheckUnguardedRangedPath");
        bool cbLoop0Ok = rangedPath.DescendantNodes().OfType<ForStatementSyntax>().Any(fs =>
            fs.Declaration != null
            && RoslynRules.Compact(fs.Declaration) == "inti=0"
            && RoslynRules.HasCallWithArg(fs.Statement, "math.distancesq", 1, "fromPos")
            && RoslynRules.HasCallWithArg(fs.Statement, "math.distancesq", 1, "toPos"));
        var markRanged = RoslynRules.FindMethod(cbTree, "MarkUnguardedRangedDangerRows");
        bool cbContRouteOk = markRanged.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "continue", false)
            && RoslynRules.HasCallWithArg(i.Statement, "CheckUnguardedRangedPath", 5, "route")
            && RoslynRules.HasMemberAccess(i.Statement, ".Route"));
        bool cbGatherDigOk = markRanged.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
            RoslynRules.HasStringLiteral(i.Condition, "dig", false)
            && RoslynRules.HasIdentifier(i.Condition, "GatherRow")
            && RoslynRules.HasMemberAccess(i.Condition, ".Progress")
            && i.Statement.DescendantNodesAndSelf().OfType<ContinueStatementSyntax>().Any())
            && !markRanged.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.Compact(i.Condition) == "r.Kind==\"dig\"&&risGatherRow");

        Program.Check(stepHelperOk && msDestRouteOk && msNearestOk && msRouteOk && msStopOk && gsRouteOk && gsStopOk && csStopOk && memContRouteOk && cbLoop0Ok && cbContRouteOk && cbGatherDigOk,
            $"MVG danger wait wiring: step={stepHelperOk}, msDest={msDestRouteOk}, msNear={msNearestOk}, msRoute={msRouteOk}, msStop={msStopOk}, gsRoute={gsRouteOk}, gsStop={gsStopOk}, csStop={csStopOk}, mem={memContRouteOk}, loop0={cbLoop0Ok}, ranged={cbContRouteOk}, gatherDig={cbGatherDigOk}");
    }

    static void FledDetourAndNearbyOwnGrave()
    {
        // 1) S5-② detour Route outside fled spot -> M-목적지로; crossing Route -> H-위험구역대기 (transient=false)
        var mem = new AIWayMemory();
        var spot = mem.NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var detourRow = Walk(20, 0, steps: 32);
        detourRow.Route = new List<int2> { new int2(0, 0), new int2(0, 12), new int2(20, 12), new int2(20, 0) };
        var stDet = new MoveRunState(701);
        var fDet = G(15f, 0f, 0f, GoalKind.Goto, 20f, 0f); fDet.Way = mem;
        var pDet = stDet.Decide(L(detourRow, Ctl("wait")), fDet, P);

        var crossRow = Walk(20, 0, steps: 20);
        crossRow.Route = new List<int2> { new int2(0, 0), new int2(10, 0), new int2(20, 0) };
        var stCross = new MoveRunState(702);
        var pCross = stCross.Decide(L(crossRow, Ctl("wait")), fDet, P);

        // farwalk 15s wait sets LastDangerWaitTransient == true
        var stFar = new MoveRunState(703);
        var farRow = new MoveRunRow { Kind = "farwalk", Key = "far:40,0", ExKey = "far:40,0", X = 40, Y = 0, Dist = 40f, InHotZone = true, HotZoneWhy = "미룸 100초", HotZoneSpotId = spot.Id };
        var fFar = G(15f, 0f, 0f, GoalKind.Explore, 0f, 0f, hasDest: false);
        fFar.Far = new FarMoveFacts { Held = true, Stay = true };
        var pFar = stFar.Decide(L(farRow, Ctl("wait")), fFar, P);
        Program.Check(pDet.Rule == "M-목적지로"
            && pCross.Rule == StepScriptState.RuleDangerWait && !stCross.LastDangerWaitTransient
            && pFar.Rule == StepScriptState.RuleDangerWait && stFar.LastDangerWaitTransient,
            $"MVG S5 detour/wait/transient: det={pDet.Rule}, cross={pCross.Rule} (tr={stCross.LastDangerWaitTransient}), far={pFar.Rule} (tr={stFar.LastDangerWaitTransient})");

        // 2) S7 nearby own grave (<=8 tiles) during Goto, Home, Explore, WorkApproach; >8 tiles / GraveHazard / OneHitNear / Careful / InHotZone deferred
        MoveRunRow OwnGraveRow(float gx, float gy, float dist, bool hazard = false, bool hot = false, string key = "grave:42")
            => new MoveRunRow { Kind = "grave", Key = key, ExKey = key, X = gx, Y = gy, Dist = dist, OwnGrave = true, GraveHazard = hazard, InHotZone = hot, HotZoneWhy = hot ? "미룸 100초" : "" };

        bool stepKindsOk = true;
        foreach (var kind in new[] { GoalKind.Goto, GoalKind.Home, GoalKind.Explore })
        {
            var stG = new MoveRunState(710);
            var fG = G(20f, 0f, 0f, kind, 20f, 0f, hasDest: kind != GoalKind.Explore);
            fG.Way = mem;
            var cross2 = Walk(20, 0, steps: 20);
            cross2.Route = new List<int2> { new int2(0, 0), new int2(10, 0), new int2(20, 0) };
            var rowsG = kind == GoalKind.Explore
                ? L(OwnGraveRow(-6f, 0f, 6f), Ctl("wait"))
                : L(cross2, OwnGraveRow(-6f, 0f, 6f), Ctl("wait"));
            var pG = stG.Decide(rowsG, fG, P);
            if (pG.Rule != "M-내무덤열기" || stG.CommitCat != MoveRunState.CatFollowGrave) stepKindsOk = false;
        }
        var stWork = new MoveRunState(711);
        var fWork = G(20f, 0f, 0f, GoalKind.Craft, 20f, 0f);
        fWork.WorkApproach = true; fWork.Way = mem;
        var pWork = stWork.Decide(L(crossRow, OwnGraveRow(-6f, 0f, 6f), Ctl("wait")), fWork, P);

        var pTooFar = new MoveRunState(712).Decide(L(OwnGraveRow(-8.5f, 0f, 8.5f), Ctl("wait")), G(20f, 0f, 0f, GoalKind.Explore, hasDest: false), P);
        var pHaz = new MoveRunState(713).Decide(L(OwnGraveRow(-4f, 0f, 4f, hazard: true), Ctl("wait")), G(20f, 0f, 0f, GoalKind.Explore, hasDest: false), P);
        var fOneHit = G(20f, 0f, 0f, GoalKind.Explore, hasDest: false); fOneHit.OneHitNear = true;
        var pOneHit = new MoveRunState(714).Decide(L(OwnGraveRow(-4f, 0f, 4f), Ctl("wait")), fOneHit, P);
        var fCareful = G(20f, 0f, 0f, GoalKind.Explore, hasDest: false); fCareful.Hp = 20;
        var pCareful = new MoveRunState(715).Decide(L(OwnGraveRow(-4f, 0f, 4f), Ctl("wait")), fCareful, P);
        var pHotGrave = new MoveRunState(716).Decide(L(OwnGraveRow(-4f, 0f, 4f, hot: true), Ctl("wait")), G(20f, 0f, 0f, GoalKind.Explore, hasDest: false), P);

        Program.Check(stepKindsOk && pWork.Rule == "M-내무덤열기" && stWork.CommitCat == MoveRunState.CatFollowGrave
            && pTooFar.Rule != "M-내무덤열기" && pHaz.Rule != "M-내무덤열기"
            && pOneHit.Rule != "M-내무덤열기" && pCareful.Rule != "M-내무덤열기" && pHotGrave.Rule != "M-내무덤열기",
            $"MVG S7 nearby own grave: kinds={stepKindsOk}, work={pWork.Rule}, far={pTooFar.Rule}, haz={pHaz.Rule}, oneHit={pOneHit.Rule}, careful={pCareful.Rule}, hot={pHotGrave.Rule}");

        // 3) Hunt + 120s deferred fled zone: inside zone blocked, outside zone opened
        var memHunt = new AIWayMemory();
        memHunt.NoteFlight(5f, 0f, CombatFleeCause.Unwinnable, 10f, FightSpotParams.Default);
        var fHunt = G(20f, 0f, 0f, GoalKind.Hunt, 30f, 0f); fHunt.Way = memHunt;
        var pHuntIn = new MoveRunState(720).Decide(L(OwnGraveRow(4f, 0f, 4f), Ctl("wait")), fHunt, P);
        var pHuntOut = new MoveRunState(721).Decide(L(OwnGraveRow(-4f, 0f, 4f), Ctl("wait")), fHunt, P);
        Program.Check(pHuntIn.Rule != "M-내무덤열기" && pHuntOut.Rule == "M-내무덤열기",
            $"MVG S7 Hunt fled check: inside={pHuntIn.Rule}, outside={pHuntOut.Rule}");

        // 4) Running own grave whose stand becomes hazardous: M-위험바닥무덤중단 with stop_action; M-하던일유지 blocked without stop_action
        var stContStop = new MoveRunState(730) { CommitKey = "grave:42", CommitRunKey = "grave:42", CommitCat = MoveRunState.CatFollowGrave, CommitAt = 0f };
        var contHaz = Ctl("continue", "grave:42", true); contHaz.GraveHazard = true;
        var stopRow = Ctl("stop_action", "control:stop:1");
        var fCont = G(25f, 0f, 0f, GoalKind.Goto, 20f, 0f, running: "grave:42");
        var pContStop = stContStop.Decide(L(contHaz, stopRow, Ctl("wait")), fCont, P);
        var stContNoStop = new MoveRunState(731) { CommitKey = "grave:42", CommitRunKey = "grave:42", CommitCat = MoveRunState.CatFollowGrave, CommitAt = 0f };
        var pContNoStop = stContNoStop.Decide(L(contHaz, Ctl("wait")), fCont, P);
        Program.Check(pContStop.Rule == "M-위험바닥무덤중단" && pContStop.Index == 1
            && pContNoStop.Rule != "M-내무덤열기계속" && pContNoStop.Rule != "M-하던일유지",
            $"MVG S7 cont GraveHazard: withStop={pContStop.Rule}#{pContStop.Index}, noStop={pContNoStop.Rule}");

        // 5) NoteEnd hazardCancelled 30s cooldown: CatFollowGrave persists across new MoveRunState; CatDest & hazardCancelled=false do not record
        var sharedCool = new Dictionary<string, float>(StringComparer.Ordinal);
        var stCool = new MoveRunState(740) { GraveHazardCooldowns = sharedCool, CommitKey = "grave:42", CommitRunKey = "grave:42", CommitCat = MoveRunState.CatFollowGrave };
        stCool.NoteEnd(new WalkEnd { RunKey = "grave:42", Reason = "위험 바닥 비킴" }, 2, 100f, P, hazardCancelled: true);
        var stNextGoal = new MoveRunState(741) { GraveHazardCooldowns = sharedCool };
        var pBlocked29 = stNextGoal.Decide(L(OwnGraveRow(-4f, 0f, 4f), Ctl("wait")), G(129f, 0f, 0f, GoalKind.Explore, hasDest: false), P);
        var pOpen31 = stNextGoal.Decide(L(OwnGraveRow(-4f, 0f, 4f), Ctl("wait")), G(131f, 0f, 0f, GoalKind.Explore, hasDest: false), P);

        var coolDest = new Dictionary<string, float>(StringComparer.Ordinal);
        var stDestEnd = new MoveRunState(742) { GraveHazardCooldowns = coolDest, CommitKey = "grave:99", CommitRunKey = "grave:99", CommitCat = MoveRunState.CatDest };
        stDestEnd.NoteEnd(new WalkEnd { RunKey = "grave:99", Reason = "위험 바닥 비킴" }, 2, 100f, P, hazardCancelled: true);

        var coolPlain = new Dictionary<string, float>(StringComparer.Ordinal);
        var stPlainEnd = new MoveRunState(743) { GraveHazardCooldowns = coolPlain, CommitKey = "grave:88", CommitRunKey = "grave:88", CommitCat = MoveRunState.CatFollowGrave };
        stPlainEnd.NoteEnd(new WalkEnd { RunKey = "grave:88", Reason = "사용자 중단" }, 2, 100f, P, hazardCancelled: false);

        Program.Check(pBlocked29.Rule != "M-내무덤열기" && pOpen31.Rule == "M-내무덤열기"
            && coolDest.Count == 0 && coolPlain.Count == 0,
            $"MVG S7 grave hazard cooldown: t+29={pBlocked29.Rule}, t+31={pOpen31.Rule}, destCount={coolDest.Count}, plainCount={coolPlain.Count}");

        // 6) S5-ThroughZones guard wiring (TunnelSkill & BreakSkill) + BreakSkill active route & arrival hazard + MoveScriptWake + NoteDangerWaitReport active recheck
        var tsTree = RoslynRules.Parse("AITunnelSkill.cs");
        var tsStart = RoslynRules.FindMethod(tsTree, "Start");
        var tsTick = RoslynRules.FindMethod(tsTree, "Tick");
        bool tsGuardOk = RoslynRules.HasMemberAccess(tsStart, ".ZonesOverride")
            && RoslynRules.HasCall(tsStart, "MergeAvoidZones")
            && tsTick.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.HasIdentifier(i.Condition, "AvoidFled")
                && RoslynRules.HasMemberAccess(i.Condition, ".ThroughZones")
                && RoslynRules.HasCall(i.Condition, "WalkPathCrossesActiveFled")
                && RoslynRules.HasCall(i.Statement, "InvalidateMoveFledRound")
                && RoslynRules.HasMemberAccess(i.Statement, "SkillStatus.Cancelled")
                && RoslynRules.HasMemberAccess(i.Statement, "SkillEnd.None")
                && RoslynRules.HasMemberAccess(i.Statement, "BodyInput.Idle"));
        var bkTree = RoslynRules.Parse("AIBreakSkills.cs");
        var bkClass = bkTree.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "BreakSkill");
        var bkStart = RoslynRules.FindMethod(bkClass, "Start");
        var bkTick = RoslynRules.FindMethod(bkClass, "Tick");
        bool bkActiveRouteOk = bkClass.DescendantNodes().OfType<PropertyDeclarationSyntax>().Any(p =>
            p.Identifier.ValueText == "ActiveWalkRoute" && RoslynRules.HasCall(p, "RemainingPath"));
        bool bkGuardOk = RoslynRules.HasMemberAccess(bkStart, ".ZonesOverride")
            && RoslynRules.HasCall(bkStart, "TunnelSkill.MergeAvoidZones")
            && bkTick.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.HasIdentifier(i.Condition, "AvoidFled")
                && RoslynRules.HasMemberAccess(i.Condition, ".ThroughZones")
                && RoslynRules.HasCall(i.Condition, "TunnelSkill.WalkPathCrossesActiveFled")
                && RoslynRules.HasCall(i.Statement, "InvalidateMoveFledRound")
                && RoslynRules.HasMemberAccess(i.Statement, "SkillStatus.Cancelled")
                && RoslynRules.HasMemberAccess(i.Statement, "SkillEnd.None"))
            && RoslynRules.HasMemberAccess(bkTick, "HazardStepSkill.NameContHazard");
        var stepTree2 = RoslynRules.Parse("AIBrain.StepScript.cs");
        var runRoute2 = RoslynRules.FindMethod(stepTree2, "RunningPlannedRoute", paramCount: 4);
        var noteWait2 = RoslynRules.FindMethod(stepTree2, "NoteDangerWaitReport");
        bool stepWiring2Ok = RoslynRules.HasMemberAccess(runRoute2, ".ActiveWalkRoute")
            && RoslynRules.HasCall(noteWait2, "AIWayLayer.Memory.TryActiveDangerSpotForReport");
        var msTree2 = RoslynRules.Parse("AIBrain.MoveScript.cs");
        var wakeGrave = RoslynRules.FindMethod(msTree2, "CheckNearbyOwnGraveWhileMoving");
        bool wakeOk = RoslynRules.HasCall(wakeGrave, "MoveScriptWake");
        var wsTree = RoslynRules.Parse("AIWalkStep.cs");
        var wsRem = RoslynRules.FindMethod(wsTree, "RemainingPath");
        bool wsRemOk = wsRem != null;
        var cancelEnd = new WalkEnd { RunKey = "dig:10,0", ChoiceKey = "dig:10,0", Status = WalkEndStatus.Cancelled, End = SkillEnd.None, Reason = "위험 구역을 피해 가는 보행 경로가 막힘" };
        bool cancelNoFailCooldown = WayNotes.OfEnd(cancelEnd, walkSkill: true, notWalk: false, blastHeld: false) == WayReason.None;
        Program.Check(tsGuardOk && bkGuardOk && bkActiveRouteOk && stepWiring2Ok && wakeOk && wsRemOk && cancelNoFailCooldown,
            $"MVG S5/S7 wiring: tunnel={tsGuardOk}, break={bkGuardOk}, bkRoute={bkActiveRouteOk}, step={stepWiring2Ok}, wake={wakeOk}, remPath={wsRemOk}, cancelNoCooldown={cancelNoFailCooldown}");

        // 7) GoalKind.Grave M-목적지도착동작 respects GraveHazard & Explore DigMode BlindPending yields to contGraveHazard
        var goalGraveHaz = new MoveRunRow { Kind = "grave", Key = "grave:50", ExKey = "grave:50", X = 3f, Y = 0f, Dist = 3f, Progress = true, OwnGrave = true, GraveHazard = true };
        var goalGraveSafe = new MoveRunRow { Kind = "grave", Key = "grave:50", ExKey = "grave:50", X = 3f, Y = 0f, Dist = 3f, Progress = true, OwnGrave = true, GraveHazard = false };
        var fGoalGr = G(20f, 0f, 0f, GoalKind.Grave, 3f, 0f);
        var pGoalHaz = new MoveRunState(750).Decide(L(goalGraveHaz, Ctl("wait")), fGoalGr, P);
        var pGoalSafe = new MoveRunState(751).Decide(L(goalGraveSafe, Ctl("wait")), fGoalGr, P);

        var stBlindHaz = new MoveRunState(752) { CommitKey = "grave:42", CommitRunKey = "grave:42", CommitCat = MoveRunState.CatFollowGrave, CommitAt = 0f };
        var fBlindHaz = G(25f, 0f, 0f, GoalKind.Explore, 0f, 0f, running: "grave:42", hasDest: false);
        fBlindHaz.DigMode = true; fBlindHaz.BlindPending = true;
        var pBlindStop = stBlindHaz.Decide(L(contHaz, stopRow, Ctl("wait")), fBlindHaz, P);
        var stBlindNoStop = new MoveRunState(753) { CommitKey = "grave:42", CommitRunKey = "grave:42", CommitCat = MoveRunState.CatFollowGrave, CommitAt = 0f };
        var pBlindWait = stBlindNoStop.Decide(L(contHaz, Ctl("wait")), fBlindHaz, P);
        Program.Check(pGoalHaz.Rule != "M-목적지도착동작" && pGoalSafe.Rule == "M-목적지도착동작"
            && pBlindStop.Rule == "M-위험바닥무덤중단" && pBlindStop.Index == 1
            && pBlindWait.Rule == "M-채굴후보대기" && pBlindWait.Index == 1,
            $"MVG S7 goal-grave hazard & BlindPending priority: goalHaz={pGoalHaz.Rule}, goalSafe={pGoalSafe.Rule}, blindStop={pBlindStop.Rule}#{pBlindStop.Index}, blindWait={pBlindWait.Rule}#{pBlindWait.Index}");
    }
}
