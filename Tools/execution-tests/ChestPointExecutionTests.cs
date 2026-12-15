using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// look / sort_chest on the real direct settlement (the extracted CraftScript, DestApproach, OnSkillEnded, AIGoals and planner
// members). The chest pick, the errand row and the pointed-chest probe are boundaries the tests fill; the errand skill's ends are
// said with InventorySkill's *ForTest calls.
public static class ChestPointExecutionTests
{
    private static World W => Harness.World;
    private static Entity P => Harness.Player;
    private static ChestPointPick At(int x, int y) => new ChestPointPick { Found = true, X = x, Y = y, Why = "" };
    private static ChestPointPick NoPick(string why) => new ChestPointPick { Found = false, Why = why };
    private static void Set(GoalKind kind, string where, string source) => AIGoals.SetGoal(W, P, kind, ObjectID.None, "", 0, source, where);

    private static void LoadPickApply(float now)
    {
        Time.realtimeSinceStartup = now;
        var cands = AIBrain.LoadDirectRowsForTest(now);
        AIBrain.PickCraftDirectForTest(now, cands);
        AIBrain.ApplyCraftDirectForTest(now + 0.01f);
    }
    private static InventorySkill Start(float now) { LoadPickApply(now); return AIBody.Current as InventorySkill; }
    private static void Fresh(Func<GoalKind, string, ChestPointPick> pick = null)
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        AIInventory.PickChestPointHook = pick ?? ((k, w) => At(3, 5));
    }
    // the approach probe as the build asks it: the real look / sort_chest probe over the pointed-chest boundary
    private static void WireProbe(Func<int> steps)
    {
        AIBrain.CraftProbeHookForTest = (s, p, o, sticky) => AIBrain.DirectChestProbeForTest();
        AIInventoryMenu.ChestPointProbeHook = (tile, allow) => allow == null || allow(tile) ? AIInventoryMenu.ChestPointProbe(tile, steps()) : default;
    }
    private static void EndInterrupt(float now)
    {
        AIBody.Current.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(W, P, now);
    }

    public static void Run(Action<bool, string> check)
    {
        TestFormAndStart(check);
        TestLook(check);
        TestSort(check);
        TestUnknownNotRecorded(check);
        TestStop(check);
        TestInterrupts(check);
        TestHandoff(check);
        TestApproach(check);
        TestAreaPinAndEat(check);
    }

    // the real StepForm through the planner's goal check; the where a goal keeps; a plan step that completes and goes on
    private static void TestFormAndStart(Action<bool, string> check)
    {
        Fresh();
        string Form(string d, string item, int count, string where, int keep = -1, int slot = -1)
            => AIPlanner.CheckGoalForTest(W, P, new PlanStep(d, item, count, where, keep, slot), count);
        bool forms = Form("look", null, -1, "chest:3,5") == null && Form("look", null, -1, "chest:Chest@3,5") == null
            && Form("look", null, -1, "area:0,-32,32") == null && Form("sort_chest", null, -1, "base:area:0,0,16") == null
            && Form("look", null, -1, null) == AIChestPointRules.LookFormError && Form("look", null, -1, "base") == AIChestPointRules.LookFormError
            && Form("look", "Wood", -1, "chest:3,5") == AIChestPointRules.LookFormError && Form("look", null, 1, "chest:3,5") == AIChestPointRules.LookFormError
            && Form("sort_chest", null, -1, "chest:3,5", keep: 0) == AIChestPointRules.SortFormError && Form("sort_chest", null, -1, "chest:3,5", slot: 2) == AIChestPointRules.SortFormError
            && Form("sort_chest", null, -1, "area:0,0,0") == AIChestPointRules.SortFormError;
        AIStepRefusal.Clear();
        AIInventory.ChestPointKnownWhyHook = w => w == "chest:9,9" ? AIChestPointRules.NoChestWhy(w) : null;
        string unknown = Form("look", null, -1, "chest:Chest@9,9");
        bool unknownRefused = unknown == "상자 chest:9,9를 기억하지 못함" && AIStepRefusal.WhereBound && Form("look", null, -1, "chest:3,5") == null;
        check(forms && unknownRefused, $"look / sort_chest start check: the real StepForm takes the four where forms and no other field, then a where naming no known chest is refused as place-bound (forms={forms}, unknown='{unknown}')");

        Fresh();
        Set(GoalKind.Look, "chest:Chest@3,5", "llm:a#1");
        bool whereOne = AIGoals.Goal.where == "chest:3,5" && AIGoals.Goal.Text == "상자 chest:3,5 열어 보기";
        Set(GoalKind.SortChest, "base:area:0,0,32", "llm:a#2");
        bool whereArea = AIGoals.Goal.where == "base:area:0,0,32" && AIGoals.Goal.Text == "상자 base:area:0,0,32 정렬";
        check(whereOne && whereArea, $"look / sort_chest goal where: a chest in the one form chest:x,y, an area as written (one={whereOne}, area={whereArea}, text='{AIGoals.Goal.Text}')");

        Fresh();
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("look", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#3");
        bool step1 = AIGoals.Goal.kind == GoalKind.Look && AIGoals.Goal.where == "chest:3,5" && AIPlanner.Cur.Plan.Index == 0;
        var inv = Start(1.1f);
        inv.DoneErrandForTest("상자 chest:3,5를 열어 현재 내용 관측: Chest (3,5) 1칸: 방금 열었을 때 빈 칸 20/36, 든 것 Wood 30");
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool done = AIGoals.CheckDone(W, P, 2.1f) && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.Cur.Plan.Active;
        AIPlanner.TickNextStep(W, P, 2.2f);
        bool next = AIGoals.Goal.kind == GoalKind.Home && AIPlanner.Cur.Plan.Index == 1;
        check(step1 && done && next, $"look as a plan step: starts with its where, completes when the chest is read and the plan goes on (start={step1}, done={done}, next={next})");
    }

    private static void TestLook(Action<bool, string> check)
    {
        // success: the errand of the goal's own kind, the end kind once, the chest noted for the report
        Fresh();
        Set(GoalKind.Look, "chest:3,5", "llm:a#10");
        int rev = AIGoals.GoalRevision;
        var inv = Start(1f);
        bool started = inv != null && inv.ErrandMode == "errand_look" && inv.MoveGoalKind == GoalKind.Look && inv.Move.errandTile.x == 3 && inv.Move.errandTile.y == 5
            && inv.ObservationGoalRevision == rev && AIBrain.IsDirectSkillRunningFor(GoalKind.Look, rev);
        var foreign = new InventorySkill(new AIInventoryMove { mode = "errand_look", key = "inventory:errand_look:9,9:0:-1:-1:1", errandTile = new int2(9, 9) }) { Status = SkillStatus.Failed, Reason = "생활 목록의 열어 보기 실패" };
        AIBrain.OnSkillEnded(foreign, 1.5f);
        bool foreignIgnored = AIBrain.DirectEndForTest == DirectEndKind.None;
        string read = "상자 chest:3,5를 열어 현재 내용 관측: Chest (3,5) 1칸: 방금 열었을 때 빈 칸 20/36, 든 것 CopperOre 12, Wood 30";
        inv.DoneErrandForTest(read);
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool recorded = AIBrain.DirectEndForTest == DirectEndKind.Succeeded && AIBase.LookedTile.x == 3 && AIBase.LookedTile.y == 5 && AIBase.LookedUnix > 0;
        bool settled = AIGoals.CheckDone(W, P, 2.1f) && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "completed"
            && AIPlanner.LastEndForTest?.Trigger == "goal_done" && AIPlanner.LastEndForTest?.What?.Contains("열어 현재 내용 관측: Chest (3,5)") == true && AIPlanner.EndReports == 1
            && !AIGoals.CheckDone(W, P, 3f) && AIPlanner.EndReports == 1;
        check(started && foreignIgnored && recorded && settled,
            $"look success: the goal's errand_look, a goal-less errand's end ignored, Succeeded once with the read words, the chest noted (start={started}, foreign={foreignIgnored}, rec={recorded}, settle={settled})");

        // blocked: no chest picked (no walk), no row (no known way), the errand failing at the chest
        Fresh((k, w) => NoPick(AIChestPointRules.NoChestWhy(w)));
        Set(GoalKind.Look, "chest:9,9", "llm:a#11");
        LoadPickApply(1f);
        bool noPick = !AIGoals.Goal.IsReal && AIBody.StartSkillCalls == 0 && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What == "상자 chest:9,9를 기억하지 못함" && AIPlanner.EndReports == 1;
        Fresh();
        Set(GoalKind.Look, "chest:3,5", "llm:a#12");
        string noWay = "상자 chest:3,5로 가는 아는 길 없음(벽에 막힘) — 이 상자 심부름은 지금 실행 선택지 없음";
        AIInventory.ScriptChestPointRowHook = (g, t) => (null, noWay);
        LoadPickApply(1f);
        bool noRow = !AIGoals.Goal.IsReal && AIBody.StartSkillCalls == 0 && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What == noWay;
        Fresh();
        Set(GoalKind.Look, "chest:3,5", "llm:a#13");
        var gone = Start(1f);
        gone.FailErrandForTest("고른 상자 chest:3,5의 기억이 사라짐(부서졌거나 다른 것으로 바뀜)");
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool failed = AIBrain.DirectEndForTest == DirectEndKind.Blocked && AIBrain.LoadDirectRowsForTest(2.05f).Count == 0
            && AIGoals.CheckDone(W, P, 2.1f) && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What.Contains("기억이 사라짐") == true
            && AIBase.LookedUnix == 0 && AIPlanner.EndReports == 1;
        check(noPick && noRow && failed, $"look blocked: no chest picked / no row (no walk started), the errand failing at the chest — one blocked end each, no second errand (pick={noPick}, row={noRow}, fail={failed})");
    }

    private static void TestSort(Action<bool, string> check)
    {
        Fresh();
        Set(GoalKind.SortChest, "chest:Chest@3,5", "llm:a#20");
        var inv = Start(1f);
        bool started = inv != null && inv.ErrandMode == "errand_sort" && inv.MoveGoalKind == GoalKind.SortChest && AIGoals.Goal.where == "chest:3,5";
        string sorted = "상자 chest:3,5 정렬: 상자 정렬 실제 칸 순서 변화 4칸 관측(물품 종류별 총량 그대로)";
        inv.SortRequested = true;
        inv.DoneErrandForTest(sorted);
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool ok = AIBrain.DirectEndForTest == DirectEndKind.Succeeded && AIBase.LookedUnix == 0
            && AIGoals.CheckDone(W, P, 2.1f) && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.LastEndForTest?.What?.Contains("칸 순서 변화 4칸 관측") == true;
        check(started && ok, $"sort_chest success: the goal's errand_sort, Succeeded with the observed slot change; no just-looked note (start={started}, ok={ok})");

        // fewer than two used slots: confirmed before any walk (no skill), or seen at the chest before the request
        string nothing = "정렬할 것이 없음 — 상자 chest:3,5에 물건이 든 칸 1칸(2칸 미만으로 확인됨)";
        Fresh((k, w) => NoPick(nothing));
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#21");
        LoadPickApply(1f);
        bool before = !AIGoals.Goal.IsReal && AIBody.StartSkillCalls == 0 && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What == nothing;
        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#22");
        var atChest = Start(1f);
        atChest.FailErrandForTest("열어 보니 정렬할 것이 없음 — 지금 상자 Chest (3,5) 1칸: 방금 열었을 때 빈 칸 35/36, 든 것 Wood 30");
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool there = AIBrain.DirectEndForTest == DirectEndKind.Blocked && !atChest.SortRequested
            && AIGoals.CheckDone(W, P, 2.1f) && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What.Contains("정렬할 것이 없음") == true;
        check(before && there, $"sort_chest with fewer than two used slots: blocked before the request — with no walk when confirmed, at the chest otherwise (before={before}, there={there})");
    }

    // the sort's time limit: result unknown, and no failure of the chest, the way memory or the failure list; a bag sort's and
    // any other failed end are recorded as before
    private static void TestUnknownNotRecorded(Action<bool, string> check)
    {
        Fresh();
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("sort_chest", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#30");
        var goal = AIGoals.Goal;
        var inv = Start(1.1f);
        string timedOut = "상자 chest:3,5 정렬: 정리 요청 후 8초 동안 정리 결과를 확인하지 못함 — 이미 정렬됐거나 옮길 같은 물품·빈 자리가 없었을 수 있음";
        inv.TimeOutSortForTest(timedOut);
        AIBody.CompleteCurrentForTest(W, P, 10f);
        bool unconfirmed = AIBrain.DirectEndForTest == DirectEndKind.Unconfirmed && inv.DirectUnconfirmed;
        bool noChestFail = !AIBase.ErrandFailedFor(goal);
        bool noWayEnd = inv.EndValue == null;
        bool noFailure = AIPlanner.Cur.Failures.PendingGroupCount == 0;
        bool settled = AIGoals.CheckDone(W, P, 10.1f) && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "unknown"
            && AIPlanner.LastEndForTest?.Trigger == "goal_stalled" && AIPlanner.LastEndForTest?.What?.Contains("8초 동안 정리 결과를 확인하지 못함") == true
            && AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.Index == 0 && AIPlanner.EndReports == 1;
        check(unconfirmed, $"sort_chest time limit: the end kind is Unconfirmed (end={AIBrain.DirectEndForTest})");
        check(noChestFail, "sort_chest time limit: no failed errand kept for the chest under the goal (AIBase.ErrandFailedFor false)");
        check(noWayEnd, "sort_chest time limit: the way memory is not told the end (AIWayLayer.Ended not called)");
        check(noFailure, $"sort_chest time limit: nothing in the failure list (recent_failures; pending groups {AIPlanner.Cur.Failures.PendingGroupCount})");
        check(settled, $"sort_chest time limit: settled once as result unknown (goal_stalled), the plan held at the step (outcome={AIPlanner.LastEndForTest?.Outcome})");

        // control 1: another failed end of the same goal's errand is recorded in all three
        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#31");
        var g2 = AIGoals.Goal;
        var closed = Start(1f);
        closed.FailErrandForTest("상자 chest:3,5를 열 수 없음");
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool recordedAll = AIBase.ErrandFailedFor(g2) && closed.EndValue != null && AIPlanner.Cur.Failures.PendingGroupCount == 1 && AIBrain.DirectEndForTest == DirectEndKind.Blocked;
        // control 2: a bag sort's time limit (no goal bound) is a failed end as before
        Fresh();
        var bag = new InventorySkill(new AIInventoryMove { mode = "sort_bag", key = "inventory:sort_bag:0.0:0" }) { Key = "inventory:sort_bag:0.0:0" };
        AIBody.StartSkill(W, P, bag, 1f);
        bag.SortTimedOut = true;
        bag.Status = SkillStatus.Failed; bag.Reason = "정리 요청 후 8초 동안 정리 결과를 확인하지 못함";
        AIBody.CompleteCurrentForTest(W, P, 9.5f);
        bool bagAsBefore = !bag.DirectUnconfirmed && bag.EndValue != null && AIPlanner.Cur.Failures.PendingGroupCount == 1;
        check(recordedAll && bagAsBefore, $"other failed ends stay recorded: a sort_chest errand that cannot open its chest (chest · way memory · failure list), and a bag sort's time limit (recorded={recordedAll}, bag={bagAsBefore})");
    }

    private static void TestStop(Action<bool, string> check)
    {
        // look: stopped before the chest is read — blocked
        Fresh();
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("look", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#40");
        var look = Start(1.1f);
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 40);
        bool lookStop = !AIGoals.Goal.IsReal && look.Status == SkillStatus.Cancelled && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What.Contains("상자를 열어 보기 전에 끝남") == true && AIPlanner.LastEndForTest?.StopAnswerReport == 40 && AIPlanner.Cur.Plan.IsHeld;
        // sort_chest: stopped before the request — blocked
        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#41");
        var s1 = Start(1f);
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 41);
        bool beforeReq = !AIGoals.Goal.IsReal && s1.Status == SkillStatus.Cancelled && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What.Contains("정렬 요청을 보내기 전에 끝남") == true && AIPlanner.LastEndForTest?.StopAnswerReport == 41;
        // sort_chest: stopped after the request — result unknown
        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#42");
        var s2 = Start(1f);
        s2.SortRequested = true;
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 42);
        bool afterReq = !AIGoals.Goal.IsReal && s2.Status == SkillStatus.Cancelled && AIPlanner.LastEndForTest?.Outcome == "unknown"
            && AIPlanner.LastEndForTest?.Trigger == "goal_stalled" && AIPlanner.LastEndForTest?.What.Contains("정렬 요청을 보낸 뒤 결과 확인 전에 끝남") == true
            && AIPlanner.LastEndForTest?.StopAnswerReport == 42 && AIPlanner.EndReports == 1;
        check(lookStop && beforeReq && afterReq, $"step.stop on a running look / sort_chest: look and a sort before its request blocked, a sort after its request result unknown (look={lookStop}, before={beforeReq}, after={afterReq})");
    }

    // a walk cut by a fight / hazard step / meal is no end: the same chest again; five cuts in one goal end it blocked
    private static void TestInterrupts(Action<bool, string> check)
    {
        Fresh();
        Set(GoalKind.Look, "area:0,0,32", "llm:a#50");
        var first = Start(1f);
        AIBody.StartSkill(W, P, new ProbeSkill("combat_script") { Name = "전투" }, 2f);
        bool cut = first.Status == SkillStatus.Cancelled && AIBrain.DirectEndForTest == DirectEndKind.None && AIBrain.DirectInterruptsForTest == 1
            && AIGoals.Goal.IsReal && !AIBase.ErrandFailedFor(AIGoals.Goal) && AIPlanner.EndReports == 0;
        bool noSettleWhileCut = !AIGoals.CheckDone(W, P, 2.1f) && AIGoals.Goal.IsReal;
        EndInterrupt(3f);
        var second = Start(3.1f);
        bool again = second != null && !ReferenceEquals(second, first) && second.ErrandMode == "errand_look" && second.Move.errandTile.x == 3 && second.Move.errandTile.y == 5
            && AIInventory.PickChestPointCalls == 1;
        second.DoneErrandForTest("상자 chest:3,5를 열어 현재 내용 관측: 비어 있음");
        AIBody.CompleteCurrentForTest(W, P, 4f);
        bool done = AIBrain.DirectEndForTest == DirectEndKind.Succeeded && AIGoals.CheckDone(W, P, 4.1f) && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.EndReports == 1;
        check(cut && noSettleWhileCut && again && done, $"look cut by a fight: no end kind, the same chest supplied again after it, then success (cut={cut}, wait={noSettleWhileCut}, again={again}, done={done})");

        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#51");
        float t = 1f; int started = 0; bool earlyEnd = false;
        for (int i = 1; i <= AIChestPointRules.MaxInterrupts; i++)
        {
            var errand = Start(t);
            if (errand != null) started++;
            AIBody.StartSkill(W, P, new ProbeSkill("hazard_step") { Name = "위험 바닥 비킴" }, t + 0.5f);
            if (i < AIChestPointRules.MaxInterrupts && AIBrain.DirectEndForTest != DirectEndKind.None) earlyEnd = true;
            EndInterrupt(t + 1f);
            t += 2f;
        }
        bool fifth = started == AIChestPointRules.MaxInterrupts && !earlyEnd && AIBrain.DirectEndForTest == DirectEndKind.Blocked
            && AIBrain.DirectEndReasonForTest.StartsWith(AIChestPointRules.InterruptedWhy, StringComparison.Ordinal)
            && AIBrain.LoadDirectRowsForTest(t).Count == 0;
        bool settled = AIGoals.CheckDone(W, P, t + 0.6f) && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What.Contains(AIChestPointRules.InterruptedWhy) == true && AIPlanner.EndReports == 1;
        check(fifth && settled, $"sort_chest cut five times in one goal: blocked with '{AIChestPointRules.InterruptedWhy}', no sixth errand (fifth={fifth}, started={started}, settled={settled})");

        // a cut after the sort's request is result unknown (the request is not sent again)
        Fresh();
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#52");
        var req = Start(1f);
        req.SortRequested = true;
        AIBody.StartSkill(W, P, new ProbeSkill("combat_script") { Name = "전투" }, 2f);
        bool unknown = AIBrain.DirectEndForTest == DirectEndKind.Unconfirmed && AIBrain.DirectInterruptsForTest == 0;
        EndInterrupt(3f);
        bool noAgain = AIBrain.LoadDirectRowsForTest(3.1f).Count == 0 && AIGoals.CheckDone(W, P, 3.2f) && AIPlanner.LastEndForTest?.Outcome == "unknown";
        check(unknown && noAgain, $"sort_chest cut after its request: result unknown, not supplied again (unknown={unknown}, noAgain={noAgain})");
    }

    private static void TestHandoff(Action<bool, string> check)
    {
        // the same where set again while the errand runs: the run goes on — its chest, its skill, the goal a failure is recorded under
        Fresh();
        Set(GoalKind.Look, "area:0,0,32", "llm:a#60");
        var g0 = AIGoals.Goal; int rev0 = AIGoals.GoalRevision;
        var inv = Start(1f);
        int starts0 = AIBody.StartSkillCalls;
        Set(GoalKind.Look, "area:0,0,32", "llm:a#61");
        var g1 = AIGoals.Goal; int rev1 = AIGoals.GoalRevision;
        bool handed = rev1 == rev0 + 1 && !ReferenceEquals(g0, g1) && AIBody.Current == inv && inv.Status == SkillStatus.Running
            && inv.ObservationGoalRevision == rev1 && ReferenceEquals(inv.Move.goal, g1) && ReferenceEquals(inv.ErrandGoal, g1)
            && AIBody.Stops == 0 && AIBody.StartSkillCalls == starts0 && AIBrain.IsDirectSkillRunningFor(GoalKind.Look, rev1);
        bool pinKept = AIBrain.DirectChestPinForTest is int2 pin && pin.x == 3 && pin.y == 5 && AIInventory.PickChestPointCalls == 1
            && g1.note == AIChestPointRules.PickedNote(3, 5) && AIBrain.LoadDirectRowsForTest(1.5f).Count == 0;
        inv.FailErrandForTest("상자 chest:3,5를 열 수 없음");
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool failOnNew = AIBase.ErrandFailedFor(g1) && !AIBase.ErrandFailedFor(g0) && AIBrain.DirectEndForTest == DirectEndKind.Blocked
            && AIGoals.CheckDone(W, P, 2.1f) && AIPlanner.LastEndForTest?.GoalRev == rev1 && AIPlanner.EndReports == 1;
        check(handed && pinKept && failOnNew, $"look set again with the same where: the errand goes on under the new goal, the picked chest kept, a later failure recorded under the new goal (handoff={handed}, pin={pinKept}, fail={failOnNew})");

        // sort_chest: chest:<ID>@x,y and chest:x,y are the same where; the request already sent goes on with the run
        Fresh();
        Set(GoalKind.SortChest, "chest:Chest@3,5", "llm:a#62");
        int srev0 = AIGoals.GoalRevision;
        var sort = Start(1f);
        sort.SortRequested = true;
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#63");
        int srev1 = AIGoals.GoalRevision;
        bool sameWhere = srev1 == srev0 + 1 && AIBody.Current == sort && sort.Status == SkillStatus.Running && sort.SortRequested
            && sort.ObservationGoalRevision == srev1 && ReferenceEquals(sort.Move.goal, AIGoals.Goal) && AIBody.Stops == 0;
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 63);
        bool requestKept = AIPlanner.LastEndForTest?.Outcome == "unknown" && AIPlanner.LastEndForTest?.GoalRev == srev1;
        check(sameWhere && requestKept, $"sort_chest set again as chest:x,y after chest:<ID>@x,y: one run, its sent request kept (a stop then is result unknown) (same={sameWhere}, kept={requestKept})");

        // another where: the old run is cancelled with no end on the new goal, the new goal picks anew
        Fresh((k, w) => w == "chest:7,7" ? At(7, 7) : At(3, 5));
        Set(GoalKind.Look, "chest:3,5", "llm:a#64");
        var old = Start(1f);
        Set(GoalKind.Look, "chest:7,7", "llm:a#65");
        bool replaced = old.Status == SkillStatus.Cancelled && AIBody.Current == null && AIBody.Stops == 1 && AIBrain.DirectEndForTest == DirectEndKind.None
            && AIBrain.DirectInterruptsForTest == 0 && AIBrain.DirectChestPinForTest == null && AIGoals.Goal.where == "chest:7,7";
        var fresh = Start(2f);
        bool newRun = fresh != null && fresh.Move.errandTile.x == 7 && fresh.Move.errandTile.y == 7 && ReferenceEquals(fresh.Move.goal, AIGoals.Goal);
        check(replaced && newRun, $"look set again with another where: the old errand cancelled with nothing carried, a new run to the new chest (replaced={replaced}, new={newRun})");
    }

    private static void TestApproach(Action<bool, string> check)
    {
        // the errand's walk found unseen ground: no end kind — the approach takes it, hands back when a way is known, the errand again
        Fresh();
        int steps = 6;
        WireProbe(() => steps);
        Set(GoalKind.Look, "chest:3,5", "llm:a#70");
        var goal = AIGoals.Goal;
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool wayKnown = !AIBrain.DestApproachOn && AIBrain.CraftScriptInCharge;
        var inv = Start(1f);
        inv.FailErrandForTest("기억한 상자 chest:3,5로 가지 못함: 못 본 땅에 막힘", ErrandFailKind.WalkBlocked, unseen: true);
        AIBody.CompleteCurrentForTest(W, P, 2f);
        bool leftToApproach = AIBrain.DirectEndForTest == DirectEndKind.None && AIBase.ErrandFailedFor(goal) && AIGoals.Goal.IsReal && AIBrain.DirectInterruptsForTest == 0;
        steps = -1;
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool approaching = AIBrain.DestApproachOn && !AIBrain.CraftScriptInCharge && !AIBase.ErrandFailedFor(goal)
            && !AIGoals.CheckDone(W, P, 2.5f) && AIGoals.Goal.IsReal && AIPlanner.EndReports == 0;
        steps = 4;
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool handedBack = !AIBrain.DestApproachOn && AIBrain.CraftScriptInCharge;
        var again = Start(3f);
        bool resupplied = again != null && !ReferenceEquals(again, inv) && again.Move.errandTile.x == 3 && again.Move.errandTile.y == 5 && AIInventory.PickChestPointCalls == 1;
        again.DoneErrandForTest("상자 chest:3,5를 열어 현재 내용 관측: 비어 있음");
        AIBody.CompleteCurrentForTest(W, P, 4f);
        bool done = AIGoals.CheckDone(W, P, 4.1f) && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.EndReports == 1;
        check(wayKnown && leftToApproach && approaching && handedBack && resupplied && done,
            $"look whose walk found unseen ground: no end kind, the approach on (the craft rules not in charge: no errand supplied), handed back with a way, the same chest's errand again, success (way={wayKnown}, left={leftToApproach}, on={approaching}, back={handedBack}, again={resupplied}, done={done})");

        // an unseen walk failure the approach does not take (the chest is no longer probed): the errand's own words block the step
        Fresh();
        steps = 6;
        WireProbe(() => steps);
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#71");
        var lost = Start(1f);
        string lostWhy = "기억한 상자 chest:3,5로 가지 못함: 못 본 땅에 막힘";
        lost.FailErrandForTest(lostWhy, ErrandFailKind.WalkBlocked, unseen: true);
        AIBody.CompleteCurrentForTest(W, P, 2f);
        AIInventoryMenu.ChestPointProbeHook = (tile, allow) => default;
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        LoadPickApply(2.1f);
        bool notTaken = !AIGoals.Goal.IsReal && !AIBrain.DestApproachOn && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What == lostWhy
            && AIBody.Current == null && AIPlanner.EndReports == 1;
        check(notTaken, $"sort_chest whose unseen walk failure the approach does not take: blocked with the errand's words, no second errand (blocked={notTaken}, what='{AIPlanner.LastEndForTest?.What}')");

        // the approach gives up: the run's end kind is Blocked with the approach's words, settled where direct ends are
        Fresh();
        steps = -1;
        WireProbe(() => steps);
        Set(GoalKind.Look, "chest:3,5", "llm:a#72");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool onFirst = AIBrain.DestApproachOn && !AIBrain.CraftScriptInCharge && AIBody.StartSkillCalls == 0;
        string gaveUp = "지목 상자 접근: 지목 상자 (3,5) 쪽으로 진척 없이 재진입 4회(상한 3회, 가장 가까웠던 20칸, 지금 20칸)";
        AIBrain.MarkDestApproachExhaustedForTest();
        AIBrain.DispatchDestApproachBlocked(W, P, 5f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Reentry, Why = gaveUp, X = 3, Y = 5, TargetKey = "chest:3,5", TargetLabel = "지목 상자 (3,5)" });
        bool endKind = AIBrain.DirectEndForTest == DirectEndKind.Blocked && AIBrain.DirectEndReasonForTest == gaveUp && AIGoals.Goal.IsReal && AIPlanner.EndReports == 0;
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool noReentry = !AIBrain.DestApproachOn && AIBrain.LoadDirectRowsForTest(5.1f).Count == 0;
        bool settled = AIGoals.CheckDone(W, P, 5.6f) && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.What == gaveUp && AIPlanner.EndReports == 1;
        check(onFirst && endKind && noReentry && settled, $"look whose approach gives up: DirectEnd Blocked with the approach's words, then one blocked settlement (on={onFirst}, end={endKind}, noReentry={noReentry}, settled={settled})");

        // step.stop while the approach walks: the approach let go and the stop settled in the same call
        Fresh();
        steps = -1;
        WireProbe(() => steps);
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("sort_chest", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#73");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        var walk = new ProbeSkill("dig:3,5") { Name = "걷기" };
        AIBody.StartSkill(W, P, walk, 1.5f);
        bool walking = AIBrain.DestApproachOn && AIBody.Current == walk && walk.Status == SkillStatus.Running;
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 73);
        bool sameTick = !AIGoals.Goal.IsReal && !AIBrain.DestApproachOn && walk.Status == SkillStatus.Cancelled && AIBody.Current == null
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.StopAnswerReport == 73 && AIPlanner.Cur.Plan.IsHeld
            && !AIPlanner.HasPendingStopFor(AIGoals.Goal) && AIPlanner.EndReports == 1;
        check(walking && sameTick, $"step.stop while the approach walks to the chest: the approach let go and the step settled blocked in the same call (walking={walking}, settled={sameTick}, outcome={AIPlanner.LastEndForTest?.Outcome})");

        // the approach's walk is whatever the move rules committed to under this goal (here an exploration run, no dig: key): stopped too
        Fresh();
        steps = -1;
        WireProbe(() => steps);
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("look", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#74");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        var explore = new ProbeSkill("explore:exit:1") { Name = "탐험" };
        AIBody.StartSkill(W, P, explore, 1.5f);
        bool notYetOwned = AIBrain.DestApproachOn && !AIBrain.DestApproachOwnsSkill(explore);
        AIBrain.CommitMoveRunForTest("explore:exit:1");
        bool owned = AIBrain.DestApproachOwnsSkill(explore);
        AIPlanner.EndByStopForTest(W, P, 2f, AIGoals.Goal, 74);
        bool committedStopped = !AIGoals.Goal.IsReal && !AIBrain.DestApproachOn && explore.Status == SkillStatus.Cancelled && AIBody.Current == null && AIBody.Stops == 1
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.StopAnswerReport == 74 && AIPlanner.EndReports == 1;
        check(notYetOwned && owned && committedStopped, $"step.stop while the approach's committed run goes: a run the move rules did not commit to is not the approach's, the committed one is stopped and the step settled in the same call (before={notYetOwned}, owned={owned}, settled={committedStopped})");

        // a meal running while the approach is on is not the approach's walk: the stop lets the approach go, leaves the meal, and
        // settles when the meal ended
        Fresh();
        steps = -1;
        WireProbe(() => steps);
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("look", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#75");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        var meal = new EatSkill(ObjectID.HeartBerry);
        AIBody.StartSkill(W, P, meal, 1.5f);
        var mealGoal = AIGoals.Goal;
        bool mealNotOwned = AIBrain.DestApproachOn && !AIBrain.DestApproachOwnsSkill(meal);
        AIPlanner.EndByStopForTest(W, P, 2f, mealGoal, 75);
        bool mealKept = meal.Status == SkillStatus.Running && AIBody.Current == meal && AIBody.Stops == 0 && !AIBrain.DestApproachOn
            && AIGoals.Goal.IsReal && AIPlanner.HasPendingStopFor(mealGoal) && AIPlanner.EndReports == 0;
        bool mealHeld = !AIPlanner.TickPendingStop(W, P, 2.5f) && meal.Status == SkillStatus.Running && AIBody.Stops == 0 && AIGoals.Goal.IsReal;
        EndInterrupt(3f);
        bool mealSettled = meal.Status == SkillStatus.Done && AIPlanner.TickPendingStop(W, P, 3.1f) && !AIGoals.Goal.IsReal && AIBody.Stops == 0
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.StopAnswerReport == 75 && AIPlanner.Cur.Plan.IsHeld && AIPlanner.EndReports == 1;
        check(mealNotOwned && mealKept && mealHeld && mealSettled, $"step.stop while a meal runs under the approach: the approach let go, the meal never stopped, the stop held and settled once when the meal ended (notOwned={mealNotOwned}, kept={mealKept}, held={mealHeld}, settled={mealSettled})");

        // the stopped walk closes a door behind it: the stop is held through the closing tail (no second stop), then settled once
        Fresh();
        steps = -1;
        WireProbe(() => steps);
        AIPlanner.ApplyPlanForTest(W, P, 1f, new List<PlanStep> { new PlanStep("sort_chest", null, -1, "chest:3,5"), new PlanStep("home", null, 0) }, new List<HostOrder>(), "llm:a#76");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        var doorWalk = new ProbeSkill("dig:3,5") { Name = "걷기" };
        AIBody.StartSkill(W, P, doorWalk, 1.5f);
        var doorGoal = AIGoals.Goal;
        AIEdge.TailStartHook = (_, __, ___, ____) => true;
        AIPlanner.EndByStopForTest(W, P, 2f, doorGoal, 76);
        bool tailHeld = AIBody.TailRunning && AIBody.Current == doorWalk && AIBody.Stops == 1 && !AIBrain.DestApproachOn
            && AIGoals.Goal.IsReal && AIPlanner.HasPendingStopFor(doorGoal) && AIPlanner.EndReports == 0;
        bool tailNoRepeat = !AIPlanner.TickPendingStop(W, P, 2.3f) && AIBody.Stops == 1 && AIBody.KeepTailStops == 0 && AIBody.TailRunning && AIGoals.Goal.IsReal;
        AIEdge.TailTickHook = (_, __, ___) => (true, "문 닫음");
        AIBody.TickTailForTest(W, P, 3f);
        bool tailSettled = AIBody.Current == null && !AIBody.TailRunning && AIPlanner.TickPendingStop(W, P, 3.1f) && !AIGoals.Goal.IsReal && AIBody.Stops == 1
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.StopAnswerReport == 76 && AIPlanner.Cur.Plan.IsHeld && AIPlanner.EndReports == 1;
        check(tailHeld && tailNoRepeat && tailSettled, $"step.stop while the approach walks and its stop closes a door: one stop, held through the closing tail, settled once after it (held={tailHeld}, noRepeat={tailNoRepeat}, settled={tailSettled})");
    }

    private static void TestAreaPinAndEat(Action<bool, string> check)
    {
        // an area: the chest is picked once — the probe (first in a build) and the errand row name the same chest
        int asked = 0;
        Fresh((k, w) => ++asked == 1 ? At(3, 5) : At(9, 9));
        int steps = 5;
        WireProbe(() => steps);
        Set(GoalKind.Look, "area:0,0,32", "llm:a#80");
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool probed = AIInventoryMenu.ChestPointProbeTiles.Count == 1 && AIInventoryMenu.ChestPointProbeTiles[0].x == 3 && AIInventoryMenu.ChestPointProbeTiles[0].y == 5;
        var inv = Start(1f);
        AIBrain.UpdateDestApproach(W, P, new AIObservation());
        bool sameChest = inv != null && inv.Move.errandTile.x == 3 && inv.Move.errandTile.y == 5 && asked == 1 && AIInventory.PickChestPointCalls == 1
            && AIInventoryMenu.ChestPointProbeTiles.TrueForAll(t => t.x == 3 && t.y == 5);
        bool said = AIGoals.Goal.Text == "상자 area:0,0,32 열어 보기" && AIGoals.Goal.note == "고른 상자 chest:3,5";
        check(probed && sameChest && said, $"look in an area: one pick for the goal — the probe and the errand row name the same chest, said in the goal's note (probe={probed}, same={sameChest}, note='{AIGoals.Goal.note}')");

        // look / sort_chest leave a running meal alone (they eat on their way); sleep stops it
        Fresh();
        var eat = new EatSkill(ObjectID.HeartBerry);
        AIBody.StartSkill(W, P, eat, 1f);
        Set(GoalKind.Look, "chest:3,5", "llm:a#81");
        bool lookKeeps = AIBody.Current == eat && eat.Status == SkillStatus.Running && AIBody.Stops == 0;
        Set(GoalKind.SortChest, "chest:3,5", "llm:a#82");
        bool sortKeeps = AIBody.Current == eat && eat.Status == SkillStatus.Running && AIBody.Stops == 0;
        AIGoals.SetGoal(W, P, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#83");
        bool sleepStops = eat.Status == SkillStatus.Cancelled && AIBody.Stops == 1;
        check(lookKeeps && sortKeeps && sleepStops, $"a non-combat meal: kept when a look / sort_chest goal is set, stopped by sleep as before (look={lookKeeps}, sort={sortKeeps}, sleep={sleepStops})");
    }
}
