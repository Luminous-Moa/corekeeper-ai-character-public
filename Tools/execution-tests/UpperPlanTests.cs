// 재실기 2026-11-09 (fix-merge 54e4e4c5) N6 / N7: the upper plan path, against the production planner code run.ps1
// extracts (AIPlanner.ApplyHold, OnGoalEnded, the order application) and the linked AIGoals / AIHostOrders / AIPlanRules.
using System;
using System.Collections.Generic;
using UnityEngine;

public static class UpperPlanTests
{
#if !BASELINE
    // t1406.9: the follow step of the plan answered for request #8 runs ('호스트 따라가기'); the host asks something new
    // (#11, 받음); the upper LLM answers hold + order defer (no copper ore to put). The answer's order is applied first
    // (as Apply does), then the hold.
    private static (HostOrder carried, HostOrder asked) FollowWhileAsked(string newState = "받음")
    {
        Harness.Reset();
        var carried = new HostOrder { Id = 8, Text = "@Gemini 용광로(39,-13)에 구리 광석 20개를 넣어 둔 뒤 나한테 돌아와. 다 제련되면 나중에 꺼내 줘.", State = "따름", Source = "llm:gemini#30" };
        AIPlanner.Orders.Add(carried, null);
        AIPlanner.Cur.Plan.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("follow", null, 0) });
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "llm:gemini#30");
        AIBody.StartSkill(Harness.World, Harness.Player, new ProbeSkill("follow-run"), 0);
        var asked = new HostOrder { Id = 11, Text = "@Gemini 나를 따라오면서 용광로에 구리 광석 5개를 지금 바로 넣어 줘. 광석은 캐지 말아 줘.", State = newState };
        AIPlanner.Orders.Add(asked, null);
        AIPlanner.OrderReportForTest(11);
        return (carried, asked);
    }

    public static void Run(Action<bool, string> check)
    {
        // ---- N6: a hold that declines the new request keeps the follow (t1406.9: it went and 131 s had no goal)
        var (carried, asked) = FollowWhileAsked();
        var goal = AIGoals.Goal; var body = AIBody.Current;
        var refuse = new PlanAnswerJ { decision = "hold", order = "defer", say = "가방과 근처 상자에 구리 광석이 없어요! 광석을 캐지 않고는 용광로에 넣을 수 없어요.", why = "가방과 주변 상자에 구리 광석이 전혀 없어 지시를 미루고 안내" };
        var meaning = AIPlanner.HoldForTest(refuse);
        check(meaning == HoldMeaning.Refuse && asked.State == "미룸", "N6 t1406.9: hold + defer of the new request #11 is a refusal; #11 is put off");
        check(ReferenceEquals(AIGoals.Goal, goal) && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Follow && AIBody.Current == body && body.Status == SkillStatus.Running,
            "N6 t1406.9: the follow that ran before the request goes on (same goal, same body run, no stop)");
        check(AIPlanner.Cur.Plan.Active && AIPlanner.Cur.Plan.Source == "llm:gemini#30" && carried.State == "따름" && carried.Source == "llm:gemini#30",
            "N6 t1406.9: the plan and the earlier request #8 it carries stay as they were (not put off)");
        check(AIPlanner.Cur.HeldWatch && !Harness.Trace.Exists(t => t.StartsWith("experience end")),
            "N6 t1406.9: still watched (the put-off request comes back), and no goal run was ended");

        // drop is a refusal too
        (carried, asked) = FollowWhileAsked();
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "drop", why = "할 수 없음" });
        check(meaning == HoldMeaning.Refuse && asked.State == "포기" && AIGoals.Goal.kind == GoalKind.Follow && carried.State == "따름",
            "N6: hold + drop of the new request also only drops the request");

        // the host asked to wait (order follow): the hold stops the follow and stands (검수 B1, 실게임2 N2)
        (carried, asked) = FollowWhileAsked();
        body = AIBody.Current;
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "follow", why = "호스트가 여기서 기다리라고 함" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && !AIPlanner.Cur.Plan.Active && asked.State == "따름" && carried.State == "미룸" && body.Status != SkillStatus.Running,
            "N6: hold + follow (the host said wait) stops: goal and plan down, the body stops, the plan's request #8 put off, #11 followed");
        check(Harness.Trace.Exists(t => t == "experience end cancelled"), "N6: the stopped goal run ends as cancelled");

        // a hold with no new request (low health on a periodic look, no order): stop as before
        (carried, asked) = FollowWhileAsked("미룸");
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", why = "체력이 낮아 서서 기다림" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && carried.State == "미룸",
            "N6: a hold without a new request (no order) still stops and stands");

        // declining the request the running work follows is putting that work down: stop
        (carried, asked) = FollowWhileAsked();
        AIPlanner.OrderReportForTest(8);
        AIPlanner.Orders = new AIHostOrders(); AIPlanner.Orders.Add(carried, null);
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "defer", why = "준비가 먼저" });
        check(meaning == HoldMeaning.Stop && !AIGoals.Goal.IsReal && carried.State == "미룸",
            "N6: hold + defer of the request the running plan follows (#8, 따름) puts that plan down");

        // nothing runs: a refusal and a stop look the same (stand), and the member stays watched
        Harness.Reset();
        asked = new HostOrder { Id = 3, Text = "@Gemini 철 갑옷 만들어 줘", State = "받음" };
        AIPlanner.Orders.Add(asked, null); AIPlanner.OrderReportForTest(3);
        meaning = AIPlanner.HoldForTest(new PlanAnswerJ { decision = "hold", order = "defer", why = "재료 없음" });
        check(meaning == HoldMeaning.Stop && asked.State == "미룸" && AIPlanner.Cur.HeldWatch && !AIGoals.Goal.IsReal,
            "N6: with nothing running a declining hold stands as before and stays watched");

        RunPause(check);
    }

    // t1283.8: plan [smelt take CopperBar 16 → follow] (answer #30); the take finishes with 16 bars in the bag that the
    // follow does not use. Before: 'next follow without a call' in the same frame, the upper LLM never decided.
    private static void TakeThenFollow()
    {
        Harness.Reset();
        AIPlanner.Cur.Plan.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 16, "station:Furnace@39,-13", -1, -1, "take"), new PlanStep("follow", null, 0) });
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Smelt, ObjectID.None, "CopperBar", 16, "llm:gemini#30", "station:Furnace@39,-13", -1, -1, "take");
        AIBody.StartSkill(Harness.World, Harness.Player, new ProbeSkill("smelt-take"), 0);
    }
    private static bool EndTake(float now)
    {
        AISmelt.Unused = "CopperBar 16개"; AIGoalFeatures.Done = true; Time.realtimeSinceStartup = now;
        bool ended = AIGoals.CheckDone(Harness.World, Harness.Player, now);
        AIGoalFeatures.Done = false;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, now + 0.05f);   // production would start the next step here
        return ended;
    }

    private static void RunPause(Action<bool, string> check)
    {
        // ---- N7: the plan waits for one call; keep starts the next step as it was
        TakeThenFollow();
        bool ended = EndTake(1);
        var plan = AIPlanner.Cur.Plan;
        check(ended && !AIGoals.Goal.IsReal && plan.Active && plan.Paused != null && plan.Index == 0 && Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7 t1283.8: the take ended with bars no later step uses: the follow does not start by itself, the upper LLM is called (plan_step_unused)");
        string pj = plan.ReportJson(x => x);
        check(pj.Contains("\"paused\":") && pj.Contains("CopperBar 16개") && pj.Contains("쓰이지 않음") && pj.Contains("\"next\":[\"follow\"]"),
            "N7: the report's plan shows the taken item and count, that the rest does not use it, and the remaining steps: " + pj);
        AIPlanner.AnswerForTest(null);   // keep: nothing replaces the plan
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2);
        check(plan.Paused == null && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Follow && AIGoals.Goal.source == "llm:gemini#30" && plan.Index == 1,
            "N7: keep (or a failed / dropped answer) ends the wait: the next step 'follow' starts as planned");

        // set: the upper LLM stores the bars first; the new plan replaces the waiting one
        TakeThenFollow(); EndTake(1);
        AIPlanner.AnswerForTest(() => AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 2,
            new List<PlanStep> { new PlanStep("store", "CopperBar", -1), new PlanStep("follow", null, 0) }, new List<HostOrder>(), "llm:gemini#32"));
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.05f);
        check(AIGoals.Goal.kind == GoalKind.Store && AIPlanner.Cur.Plan.Source == "llm:gemini#32" && AIPlanner.Cur.Plan.Paused == null,
            "N7: set [store CopperBar → follow] replaces the waiting plan; its first step runs");

        // the scene as it was: another report (#31, fight_end) was on the way when the take ended
        TakeThenFollow();
        AIPlanner.RequestReplan(Harness.World, Harness.Player, "fight_end fixture");
        int first = AIPlanner.ReqReportForTest;
        EndTake(1);
        check(AIPlanner.Cur.Plan.Paused != null && AIPlanner.Pending && AIPlanner.Cur._pauseReport == 0,
            "N7: with a report on the way the call waits behind it; the plan waits too");
        AIPlanner.AnswerForTest(null);   // the earlier report's keep says nothing about the bars
        check(AIPlanner.Cur.Plan.Paused != null && !AIGoals.Goal.IsReal, "N7: the answer to the earlier report does not end the wait");
        AIPlanner.TickPending(Harness.World, Harness.Player, 3);
        check(AIPlanner.Cur._pauseReport > first && Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7: plan_step_unused goes next; its answer is the one the plan waits for");
        AIPlanner.AnswerForTest(null);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 4);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null, "N7: its answer (keep) starts the follow");

        // no answer in time: the plan goes on, the member does not stand waiting
        TakeThenFollow(); EndTake(1);
        AIPlanner.PauseTickForTest(1 + AIPlanRules.PauseMaxSeconds - 1);
        check(AIPlanner.Cur.Plan.Paused != null, "N7: still waiting before the time limit");
        AIPlanner.PauseTickForTest(1 + AIPlanRules.PauseMaxSeconds);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 200);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null, "N7: no answer within the stale limit: the next step starts");

        // the upper LLM cannot be asked now (limit / bridge down): no wait at all, the plan goes on as before
        TakeThenFollow(); AIPlanner.HoldOrderRetryForTest(1000);
        EndTake(1);
        check(AIGoals.Goal.kind == GoalKind.Follow && AIPlanner.Cur.Plan.Paused == null && !Harness.Trace.Exists(t => t.StartsWith("report " + AIPlanRules.PauseTrigger)),
            "N7: with the upper LLM unavailable the plan does not wait (the next step starts)");

        // every taken result used later (Unused null): unchanged, no call
        TakeThenFollow(); AISmelt.Unused = null; AIGoalFeatures.Done = true;
        AIGoals.CheckDone(Harness.World, Harness.Player, 1); AIGoalFeatures.Done = false;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 1.05f);
        check(AIGoals.Goal.kind == GoalKind.Follow && !Harness.Trace.Exists(t => t.StartsWith("report ")), "N7: results the rest uses: the next step starts without a call, as before");
    }
#endif
}

#if !BASELINE
public static partial class AIPlanner
{
    // Apply's hold path in its order: the meaning is read, the answer's order is applied, then the hold.
    public static HoldMeaning HoldForTest(PlanAnswerJ a)
    {
        var meaning = HoldMeaningNow(a.order);
        ApplyOrderBoundaryForTest(Harness.World, Harness.Player, Time.realtimeSinceStartup, a, -1, null);
        ApplyHold(Harness.World, Harness.Player, Time.realtimeSinceStartup, a, meaning, S.Orders.Latest, 1f, null);
        return meaning;
    }

    // Tick's answer handling around the answer (apply: what the answer does): the report on the way is done, then the
    // wait after a step is settled with that report's id (Tick's finally).
    public static void AnswerForTest(Action apply)
    {
        int answered = _reqReport;
        CompleteTransport();
        apply?.Invoke();
        PauseSettle(answered, Time.realtimeSinceStartup);
    }
    public static void PauseTickForTest(float now) => PauseSettle(-1, now);
    public static int ReqReportForTest => _reqReport;
}
#endif
