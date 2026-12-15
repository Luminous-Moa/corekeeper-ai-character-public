// 막힘 결과 실기(2026-12-02) 결함 고침: the scenes the live run found, as the rules and the planner's source say them.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Unity.Mathematics;

public static partial class StepResultTests
{
    static void LiveFix()
    {
        MetStep();
        ObservedOnce();
        GroundSame();
        WhereBound();
        AcceptIdleLine();
    }

    // SR-L5: the plan closed by accepting its held last step sends no end report (L:6816) — its IDLE line no longer says 'the end report first' (L:6817)
    static void AcceptIdleLine()
    {
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var idle = RoslynRules.FindMethod(pl, "IdleStart");
        var held = RoslynRules.FindMethod(sr, "HeldAnswer");
        var acceptIf = held.DescendantNodes().OfType<IfStatementSyntax>().FirstOrDefault(i => RoslynRules.HasCall(i.Condition, "S.Plan.AcceptHeld"));
        bool acceptNoEndReport = acceptIf != null && acceptIf.Statement.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "IdleStart")
            && inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "endReport" && a.Expression.ToString() == "false"));
        Check(acceptNoEndReport && !RoslynRules.HasCall(acceptIf.Statement, "Report")
            && RoslynRules.HasStringLiteral(idle, "the end report first, then the periodic look")
            && RoslynRules.HasStringLiteral(idle, "no end report: the periodic look"),
            "SR-L5 the accepted last step's IDLE line says no end report goes; a plan that ended well with its end report keeps 'the end report first'");
        var runSteps = RoslynRules.FindMethod(sr, "RunSteps");
        bool settleIdleWithReport = runSteps.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "IdleStart")
            && RoslynRules.HasStringLiteral(inv.ArgumentList, ": 끝남")
            && !inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "endReport" && a.Expression.ToString() == "false"));
        Check(settleIdleWithReport, "SR-L5 Settle's idle start after a good end is the one with its end report (endReport left true)");
    }

    // SR-L4: a plan step that cannot start because its where is wrong (L:905 farm rect:11,-10,13,-8 outside the farm room) is a
    // place-bound block: by_goal of the seed does not stand as '풀리지 않음' (r2 did)
    static void WhereBound()
    {
        AIStepRefusal.Clear();
        Check(AIStepRefusal.WhereWords(null) == null && !AIStepRefusal.WhereBound, "SR-L4 no refusal: no mark");
        string room = "밭은 기지 안 밭 계획 자리에서만 일굼 — rect:11,-10,13,-8는 밭 계획 자리(밭 구역 (14,-7)~(17,-4)) 밖이라 밭으로 삼지 않음";
        Check(AIStepRefusal.WhereWords(room) == room && AIStepRefusal.WhereBound && !AIStepRefusal.Met, "SR-L4 a where refusal marks WhereBound");
        AIStepRefusal.Clear();
        Check(!AIStepRefusal.WhereBound, "SR-L4 cleared with the met mark");

        var x = In(StepPath.CannotStart, "farm HeartBerrySeed rect:11,-10,13,-8 mode=plant", "farm"); x.Why = StepWhy.WrongWhere; x.Detail = room;
        var r = AIStepResult.Decide(x);
        Check(r.Cls == "wrong_where" && r.PlaceBound && r.Holds && r.Trigger == "plan_step_failed" && AIStepResult.PlaceBoundCls("wrong_where"),
            "SR-L4 CannotStart with its where the cause: wrong_where, place-bound, still held and asked (plan_step_failed)");
        var store = In(StepPath.CannotStart, "store CopperBar 6 base", "store"); store.Why = StepWhy.None;
        var rs = AIStepResult.Decide(store);
        Check(rs.Cls == "no_place" && !rs.PlaceBound, "SR-L4 a store with no chest room is no_place, judged (not place-bound) as before");
        Check(ExpReport.ClsKo("wrong_where") == "where 자리가 맞지 않음", "SR-L4 its class words");

        var book = new ExpBook();
        var bad = Run("s2.1", "farm:HeartBerrySeed", "blocked", "wrong_where", 1000); bad.secs = 0; book.Add(bad);
        string kp = ExpReport.KeyPart(book.ByKey["farm:HeartBerrySeed"], new ExpCond(), 1003, null, null);
        Check(kp.Contains("\"block\":\"없음\"") && kp.Contains("자리에 묶인 막힘 1번(where 자리가 맞지 않음) — 그 자리만의 사실(판정 밖)")
            && ExpReport.BlocksSinceDone(book.ByKey["farm:HeartBerrySeed"]).Count == 0,
            "SR-L4 by_goal: one wrong where does not make the seed's planting '풀리지 않음' (block 없음, the note counts it)");

        var pl = RoslynRules.Parse("AIPlanner.cs");
        var places = RoslynRules.Parse("AIPlaces.cs");
        var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
        var go = RoslynRules.FindMethod(places, "CheckGoto");
        var put = RoslynRules.FindMethod(places, "CheckPlace");
        Check(RoslynRules.HasCall(pl, "OutsideFarmRoom") && RoslynRules.HasCall(pl, "AIStepRefusal.WhereWords")
            && RoslynRules.CountCalls(go, "AIStepRefusal.WhereWords") >= 2
            && RoslynRules.CountCalls(put, "AIStepRefusal.WhereWords") >= 2
            && RoslynRules.HasMemberAccess(scs, "mark.WhereBound") && RoslynRules.HasMemberAccess(scs, "StepWhy.WrongWhere"),
            "SR-L4 the where refusals mark it (farm room, goto / place where form and place), StepCannotStart passes it to Decide");
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Check(brief.Contains("자리에 묶인 막힘(땅이 씨앗과 안 맞음·실패해 잠시 빼 둔 칸·where 자리가 맞지 않음"), "SR-L4 the brief names it among the place-bound blocks");
    }

    // SR-L3: G1 0/7 → G2 0/5 with the ground untouched (big roots grew over two empty Crystal plots, leaving the empty plots) said
    // '땅이 지난 막힘 때와 달라짐': the held step's ground signature is the range's ground, not the tiles not done
    static void GroundSame()
    {
        var range = new List<(int, int, string)>();
        for (int y = -6; y <= -4; y++) for (int x = 15; x <= 17; x++) range.Add((x, y, "Crystal"));
        StepResult Blocked(List<(int, int, string)> ground, params (int, int)[] cut)
        {
            var c = new List<(int, int, string)>(); foreach (var t in cut) c.Add((t.Item1, t.Item2, "Crystal"));
            return AIStepResult.Decide(new StepEndIn { Path = StepPath.AreaEnd, AreaStep = true, DoneN = 0, GroundCut = c.Count, HeldCut = 0, CutTiles = c, AreaGround = AIAreaVerdict.GroundSign(ground) });
        }
        var g1 = Blocked(range, (15, -6), (15, -5), (15, -4), (16, -4), (16, -5), (17, -5), (17, -4));
        var g2 = Blocked(range, (15, -5), (15, -4), (16, -5), (16, -4), (17, -4));
        Check(g1.DoneM == 7 && g2.DoneM == 5 && AIAreaVerdict.Sign(g1) == AIAreaVerdict.Sign(g2) && !string.IsNullOrEmpty(g1.AreaGround.tiles),
            "SR-L3 fewer tiles not done on the same ground (0/7 → 0/5): the same ground signature (땅이 지난 막힘 때와 같음)");
        var dirt = new List<(int, int, string)>(range); dirt[3] = (15, -5, "Dirt");
        var g3 = Blocked(dirt, (15, -4), (16, -5), (16, -4), (17, -4));
        Check(g3.AreaGround.tiles == g2.AreaGround.tiles && g3.AreaGround.layers != g2.AreaGround.layers,
            "SR-L3 a range tile's ground changed (Crystal → Dirt) on the same coordinates");
        var shuffled = new List<(int, int, string)>(dirt); shuffled.Reverse();
        Check(AIAreaVerdict.GroundSign(shuffled) == AIAreaVerdict.Sign(g3.Copy()), "SR-L3 a shuffled mixed field and a copied result retain each tile's ground");
        var empty = AIAreaVerdict.GroundSign(Array.Empty<(int, int, string)>());
        Check(empty == AIAreaVerdict.Sign(null) && empty == AIAreaVerdict.GroundSign(null) && string.IsNullOrEmpty(empty.tiles)
            && !string.IsNullOrEmpty(AIAreaVerdict.GroundSign(new[] { (15, -5, "-") }).tiles),
            "SR-L3 no observation is distinct from an observed tile without a ground layer");

        var fsr = RoslynRules.Parse("AIFarm.StepResult.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var rangeGround = RoslynRules.FindMethod(fsr, "RangeGround");
        // The reader supplies the same default wall for a loaded bare tile and an unloaded tile.
        var asm = RoslynScene.Compile("FarmGroundScene", @"
using System.Collections.Generic;
using Unity.Mathematics;
using World = System.Boolean;
public static class Field
{
    enum TileType { ground, dugUpGround, wateredGround, wall }
    enum Tileset { Dirt, Crystal }
    sealed class AITileReader
    {
        readonly bool secondLoaded;
        public AITileReader(World loaded) { secondLoaded = loaded; }
        public bool Loaded(int2 p, out bool bare) { bare = p.x == 2 && secondLoaded; return p.x != 2 || secondLoaded; }
        public (TileType tileType, int tileset)[] Layers(int2 p) => p.x == 2
            ? new[] { (TileType.wall, 2) } : new[] { (TileType.ground, 0), (TileType.dugUpGround, 1) };
    }
" + rangeGround + "}");
        var read = asm.GetType("Field").GetMethod("RangeGround", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .CreateDelegate<Func<bool, List<int2>, List<(int, int, string)>>>();
        var area = new List<int2> { new int2(1, 1), new int2(2, 1) };
        Check(AIAreaVerdict.GroundSign(read(true, area)) == AIAreaVerdict.GroundSign(new[] { (1, 1, "Crystal"), (2, 1, "-") }),
            "SR-L3 a loaded bare tile stays in the range and the tilled layer takes priority");
        var lastUnloaded = AIAreaVerdict.GroundSign(read(false, area));
        area.Reverse();
        Check(lastUnloaded == empty && AIAreaVerdict.GroundSign(read(false, area)) == empty,
            "SR-L3 one unloaded tile invalidates the entire ground observation, first or last");
        Check(RoslynRules.HasCall(fsr, "AIAreaVerdict.GroundSign") && RoslynRules.HasCall(fsr, "RangeGround")
            && RoslynRules.HasAssignmentTo(fsr, "x.AreaGround")
            && RoslynRules.HasMemberAccess(rangeGround, "TileType.dugUpGround")
            && RoslynRules.HasMemberAccess(rangeGround, "TileType.ground")
            && !RoslynRules.HasCall(rangeGround, "Top")
            && RoslynRules.HasCall(sr, "AIAreaVerdict.Sign"),
            "SR-L3 wiring: AreaJudge notes every range tile's ground (its tilled or ground layer, not the top: a root over it is not ground), the held step compares that");
    }

    // SR-L2: structured goal-condition observations matching a step result's What or Basis are dropped via production predicate; general, empty, or partial-match observations stay
    static void ObservedOnce()
    {
        string basis = "범위 다 봄 — mode plant, rect:15,-6,17,-4 지금 할 칸 0(범위 안 밭 9칸 모두 보임), 빈 칸 7칸은 Crystal — HeartBerrySeed는 Dirt에서만 자람";
        var q = new EventQueue();
        q.Add(EventRecord.ExecObserved(basis, goalRev: 5, isGoalCondition: false, unix: 100));
        q.Add(EventRecord.ExecObserved("범위 다 봄 — mode harvest, rect:15,-6,17,-4 지금 할 칸 0(범위 안 밭 9칸 모두 보임)", goalRev: 5, isGoalCondition: true, unix: 101));
        q.Add(EventRecord.PlanAllDone(3, "llm:a#1", unix: 102));
        q.Add(EventRecord.ExecObserved(basis, goalRev: 5, isGoalCondition: true, unix: 103));
        q.Add(EventRecord.ExecObserved("", goalRev: 5, isGoalCondition: true, unix: 104));
        q.Add(EventRecord.ExecObserved("접두 " + basis, goalRev: 5, isGoalCondition: true, unix: 105));

        // 1) Basis-only match (What differs): drops matching GoalCondition, keeps General/other/empty/suffix-partial
        var basisOnly = new StepResult { What = "다른 막힘 사유", Basis = basis };
        int n = q.RemovePendingAndInFlight(ev => AIReportEvents.GoalConditionMatchesResult(ev, basisOnly));
        var left = q.Take();
        var lines = new List<string>(left.Count);
        for (int i = 0; i < left.Count; i++) lines.Add(AIReportEvents.RenderEvent(left[i], 0, 0));
        Check(n == 1 && left.Count == 5
              && lines[0] == "실행 관측(" + basis + ")"
              && lines[1].Contains("mode harvest")
              && lines.Exists(l => l.Contains("접두 " + basis))
              && !lines.Exists(l => l == "실행 관측(" + AIPlanRules.GoalObservedHead + basis + ")"),
            "SR-L2 Basis-only match drops only exact GoalCondition; General, other GoalCondition, empty, and suffix-partial stay");
        q.Lost();

        // 2) Empty What/Basis never drops empty GoalCondition; suffix partial What never drops
        int emptyDrop = q.RemovePendingAndInFlight(ev => AIReportEvents.GoalConditionMatchesResult(ev, new StepResult { What = "", Basis = "" }));
        int partialDrop = q.RemovePendingAndInFlight(ev => AIReportEvents.GoalConditionMatchesResult(ev, new StepResult { What = basis, Basis = "" }));
        Check(emptyDrop == 0 && partialDrop == 0 && q.PendingCount == 5,
            "SR-L2 empty What/Basis preserves empty GoalCondition and partial suffix match drops nothing");

        // 3) What-only exact match drops matching GoalCondition
        var go = new EventQueue();
        go.Add(EventRecord.ExecObserved("칸 (4,-9) 도착(0.4칸)", goalRev: 75, isGoalCondition: true, unix: 110));
        go.Add(EventRecord.ExecObserved("도착(0.4칸)", goalRev: 75, isGoalCondition: true, unix: 111));
        int goDrop = go.RemovePendingAndInFlight(ev => AIReportEvents.GoalConditionMatchesResult(ev, new StepResult { What = "칸 (4,-9) 도착(0.4칸)", Basis = "" }));
        Check(goDrop == 1 && go.PendingCount == 1,
            "SR-L2 What-only exact match drops matching GoalCondition while keeping suffix-only observation");

        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var evCore = RoslynRules.Parse("Core/AIReportEvents.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var add = RoslynRules.FindMethod(sr, "AddResultEvent");
        var pred = RoslynRules.FindMethod(evCore, "GoalConditionMatchesResult");
        Check(RoslynRules.HasCall(add, "S.Events.RemovePendingAndInFlight")
            && RoslynRules.HasCall(add, "AIReportEvents.GoalConditionMatchesResult")
            && RoslynRules.HasMemberAccess(pred, "EventKind.ExecutionObserved")
            && RoslynRules.HasMemberAccess(pred, "ExecEventKind.GoalCondition")
            && RoslynRules.HasMemberAccess(pred, "r.What") && RoslynRules.HasMemberAccess(pred, "r.Basis")
            && RoslynRules.OrderOk(add,
                n => RoslynRules.CallSpan(n, "S.Events.RemovePendingAndInFlight"),
                n => RoslynRules.CallSpan(n, "AddEventRecord"))
            && RoslynRules.HasCall(goals, "AIBrain.ObserveGoalCondition")
            && !RoslynRules.HasStringLiteral(goals, "목표 조건 관측: ", false),
            "SR-L2 AddResultEvent delegates to AIReportEvents.GoalConditionMatchesResult before AddEventRecord; AIGoals calls AIBrain.ObserveGoalCondition");
    }

    // SR-L1: a goto / home step already where it stands (L:7932 'goto tile:4,-9' cannot start: 이미 칸 (4,-9)에 있음) is done, not a block
    static void MetStep()
    {
        AIStepRefusal.Clear();
        string w = AIStepRefusal.MetWords("이미 칸 (4,-9)에 있음(0.4칸)");
        Check(AIStepRefusal.Met && w == "이미 칸 (4,-9)에 있음(0.4칸)", "SR-L1 the met mark: set with the check's words, the words as they were");
        AIStepRefusal.Clear();
        Check(!AIStepRefusal.Met, "SR-L1 cleared before a step's check");

        var x = In(StepPath.Finished, "goto tile:4,-9", "goto"); x.PlanAt = 4; x.PlanOf = 4; x.Detail = w;
        var r = AIStepResult.Decide(x);
        long now = Local(2026, 12, 2, 12, 0, 0); r.Unix = now;
        Check(r.Outcome == "completed" && !r.Holds && r.Trigger == "goal_done" && AIStepResult.WhyEnded(r, now) == "완료 · 방금 — 이미 칸 (4,-9)에 있음(0.4칸)",
            "SR-L1 the met step's result: completed (not held), why_ended '완료 · 방금 — 이미 칸 …에 있음'");
        var last = AIStepResult.SettleSteps(r, true, true, false, false);
        var mid = AIStepResult.SettleSteps(r, true, false, false, false);
        Check(last.Contains(SettleStep.PlanEnd) && !last.Contains(SettleStep.Hold) && last.FindAll(s => s == SettleStep.Report).Count == 1
            && mid.Contains(SettleStep.Advance) && !mid.Contains(SettleStep.Report) && !mid.Contains(SettleStep.Hold),
            "SR-L1 a met last step ends the plan (one plan_done), a met middle step goes on without a call — never held");

        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var places = RoslynRules.Parse("AIPlaces.cs");
        var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
        var met = RoslynRules.FindMethod(sr, "StepMet");
        var prep = RoslynRules.FindMethod(pl, "PreparePlannedStep");
        Check(RoslynRules.HasCall(places, "AIStepRefusal.MetWords") && RoslynRules.HasStringLiteral(places, "goto here — 이미 지금 자리", false)
            && RoslynRules.HasCall(places, "Arrived")
            && RoslynRules.HasCall(pl, "AIStepRefusal.MetWords") && RoslynRules.HasStringLiteral(pl, "이미 기지에 있음", false),
            "SR-L1 the checks that refuse a step whose aim already holds mark it (goto here, goto arrived, home at the base)");
        Check(RoslynRules.HasCall(scs, "StepMet")
            && RoslynRules.OrderOk(scs,
                n => RoslynRules.MemberAccessSpan(n, "mark.Met"),
                n => RoslynRules.MemberAccessSpan(n, "StepPath.CannotStart"))
            && RoslynRules.HasMemberAccess(met, "StepPath.Finished") && RoslynRules.HasCall(met, "Settle") && RoslynRules.HasCall(met, "DecideNow")
            && !RoslynRules.HasCall(met, "Report") && !RoslynRules.HasIdentifier(met, "Hold"),
            "SR-L1 StepCannotStart passes a met step over as done (Finished through Settle), before the CannotStart result");
        Check(RoslynRules.OrderOk(prep,
                n => RoslynRules.CallSpan(n, "AIStepRefusal.Clear"),
                n => RoslynRules.CallSpan(n, "StoreRouteGate"))
            && RoslynRules.CountCalls(pl, "AIStepRefusal.Clear") >= 2,
            "SR-L1 the mark is the step's own check's: cleared before a plan step's gates and before a received step 1's recheck");
    }
}
