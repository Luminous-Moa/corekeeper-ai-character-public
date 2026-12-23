// UP: the upper plan path fixes of the 2026-11-09 re-run (fix-merge 54e4e4c5; analysis N6, N7, N12). The scenes with the
// production planner (t1406.9, t1283.8) are in Tools/execution-tests/UpperPlanTests.cs; these are the Core rules.
using System;
using System.Collections.Generic;

public static class UpperPlanFixTests
{
    public static void Run()
    {
        // ---- N6: what a hold means (AIPlanRules.Hold): a refusal of a new request, or a stop
        Program.Check(AIPlanRules.Hold("defer", true, "받음", true) == HoldMeaning.Refuse && AIPlanRules.Hold(" Drop ", true, "받음", true) == HoldMeaning.Refuse,
            "N6 t1406.9: hold + defer / drop of the new request (받음) while a goal runs: refusal, the goal goes on");
        Program.Check(AIPlanRules.Hold("follow", true, "받음", true) == HoldMeaning.Stop, "N6: hold + follow (the host asked to wait): stop");
        Program.Check(AIPlanRules.Hold(null, true, "받음", true) == HoldMeaning.Stop && AIPlanRules.Hold("answered", true, "받음", true) == HoldMeaning.Stop
            && AIPlanRules.Hold("done", true, "받음", true) == HoldMeaning.Stop, "N6: hold without defer / drop: stop as before");
        Program.Check(AIPlanRules.Hold("defer", true, "따름", true) == HoldMeaning.Stop && AIPlanRules.Hold("defer", true, "미룸", true) == HoldMeaning.Stop
            && AIPlanRules.Hold("defer", true, "막힘", true) == HoldMeaning.Stop,
            "N6: declining an instruction that is not new (the running work follows it, or it was put off / stuck already): stop");
        Program.Check(AIPlanRules.Hold("defer", false, "받음", true) == HoldMeaning.Stop, "N6: the report did not carry that instruction (a newer one came): stop");
        Program.Check(AIPlanRules.Hold("defer", true, "받음", false) == HoldMeaning.Stop, "N6: nothing running: stop (stands as before)");
        string brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("단 active 최신 지시가 '받음'이고 기존 목표가 있을 때 hold+order defer/drop은 그 지시만 미룸/포기하고 기존 목표 유지")
            && brief.Contains("현 목표 중단은 set, keep·ask의 step.stop, 또는 일반 hold."),
            "N6: the brief states the refusal fact and the explicit ways to end the running goal");
        // S1 (독립 검수 2026-11-09): the host-order rule says the hold condition the code has (AIPlanRules.Hold: 받음 and work
        // running), not "every hold defer / drop goes on"; and the host_said "order is required" rule says what an order-less
        // hold does (ApplyHold: HoldPutsOff -> 미룸), so the two sentences agree
        Program.Check(!brief.Contains("keep이나 hold에 쓴 defer·drop은 그 지시만 미루거나 포기하고, 그 전부터 하던 목표·계획은 이어 간다")
            && brief.Contains("keep 또는 새 '받음' 지시+기존 목표 상태의 hold에 쓴 defer·drop은 기존 목표 유지; 그 밖의 hold는 내려놓고 대기")
            && brief.Contains("**wake.trigger가 host_said면 반드시 쓴다**(예외: order 생략 hold는 새 지시 미룸+하던 일 내려놓음)")
            && AIPlanRules.HoldPutsOff(null) && AIPlanRules.HoldPutsOff("") && !AIPlanRules.HoldPutsOff("follow"),
            "S1: the brief's hold + defer / drop sentence has the code's condition, and the order-less hold is stated as the exception to 'order required'");

        // ---- N7: a smelt step's taken results that no later step uses (t1283.8: take CopperBar 16 → follow)
        Func<string, IList<string>> mats = i => i == "CopperMiningPick" ? new[] { "CopperBar", "Wood" } : null;
        var follow = new List<(string, string, string, string, int)> { ("follow", null, null, "follow", -1) };
        Program.Check(AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 16) }, follow, mats) == "CopperBar 16개",
            "N7 t1283.8: take CopperBar 16 → follow: the bars are not used by the rest");
        Program.Check(AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 2), ("TinBar", 3), ("CopperBar", 7) }, follow, mats) == "CopperBar 9개, TinBar 3개",
            "N7: summed per item in order (the result and what was taken out first)");
        var pick = new List<(string, string, string, string, int)> { ("follow", null, null, "follow", -1), ("craft", "CopperMiningPick", null, "craft CopperMiningPick 1", -1) };
        Program.Check(AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5), ("TinBar", 3) }, pick, mats) == "TinBar 3개"
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5) }, pick, mats) == null
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5) }, new[] { ("store", "CopperBar", (string)null, "store CopperBar", -1) }, mats) == null
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5), ("TinBar", 3) }, new[] { ("store", (string)null, (string)null, "store", -1) }, mats) == null
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5) }, new[] { ("store", (string)null, (string)null, "store base:main", -1) }, mats) == null
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 5) }, new[] { ("store", (string)null, (string)null, "store slot 7", 7) }, mats) == "CopperBar 5개"
            && AISmeltRules.UnusedTaken(new List<(string, int)> { ("CopperBar", 0) }, follow, mats) == null,
            "N7: a later craft, named store, or generic itemless batch store (slot < 0) uses it; slot-targeted store does not");
        string pn = AISmeltRules.PauseNote("CopperBar 16개", new[] { "follow" });
        Program.Check(pn.Contains("CopperBar 16개") && pn.Contains("남은 계획 단계(follow)에 쓰이지 않음") && pn.Contains("keep"), "N7: the plan's paused words: item, count, not used by the rest, what keep does: " + pn);
        string store = AISmeltRules.AfterTakeNote("CopperBar", null, false);
        Program.Check(store.Contains("쓰는 단계가 없음") && store.Contains("가방에 있음") && !store.Contains("보관함(") && !store.Contains("give"),
            "N7: with no later use the completion words state facts, no store advice: " + store);

        Program.Check(AIPlanRules.PauseTrigger == "plan_step_unused" && PlanInbox.Priority(AIPlanRules.PauseTrigger) == PlanInbox.Priority("plan_step_failed"),
            "N7: the call is plan_step_unused, ranked with the plan triggers");
        Program.Check(AIPlanRules.PauseAfterStep("CopperBar 16개", true, true) && !AIPlanRules.PauseAfterStep(null, true, true)
            && !AIPlanRules.PauseAfterStep("CopperBar 16개", false, true) && !AIPlanRules.PauseAfterStep("CopperBar 16개", true, false),
            "N7: wait only for unused results, a next step, and an upper LLM that can be asked now");
        Program.Check(AIPlanRules.PauseEnds(true, 32, 32, 5) && !AIPlanRules.PauseEnds(true, 32, 31, 5) && !AIPlanRules.PauseEnds(true, 0, 31, 5)
            && AIPlanRules.PauseEnds(true, 0, -1, AIPlanRules.PauseMaxSeconds) && !AIPlanRules.PauseEnds(false, 32, 32, 999),
            "N7: the wait ends with its own report's answer or failure, or the time limit; an earlier report's answer does not end it");
        var q = new AIPlanQueue();
        q.Set("llm:gemini#30", new List<PlanStep> { new PlanStep("smelt", "CopperBar", 16, "station:Furnace@39,-13", -1, -1, "take"), new PlanStep("follow", null, 0) });
        q.Pause("기다림");
        string qj = q.ReportJson(x => x);
        Program.Check(q.Paused == "기다림" && qj.Contains("\"paused\":\"기다림\"") && qj.Contains("\"next\":[\"follow\"]"), "N7: a waiting plan shows paused next to its remaining steps: " + qj);
        q.Resume(); Program.Check(q.Paused == null && !q.ReportJson(x => x).Contains("paused") && q.Advance()?.Do == "follow", "N7: resume: the next step comes as planned");
        q.Pause("마지막"); Program.Check(q.Paused == null, "N7: the last step never waits (nothing next)");
        q.Set("a", new List<PlanStep> { new PlanStep("follow", null, 0), new PlanStep("follow", null, 0) }); q.Pause("x"); q.Stop("hold");
        Program.Check(q.Paused == null, "N7: a stopped plan does not wait");
        q.Set("a", new List<PlanStep> { new PlanStep("follow", null, 0), new PlanStep("follow", null, 0) }); q.Pause("x"); q.Set("b", new List<PlanStep> { new PlanStep("follow", null, 0) });
        Program.Check(q.Paused == null && q.Source == "b", "N7: a new plan (set) replaces the waiting one");
        Program.Check(AIPlanRules.Watching(false, false, true, false), "N7: the planner counts a waiting plan as a step about to start (watched)");
        Program.Check(brief.Contains("plan_step_unused로 1회 물음(keep=계속, set=교체)") && !brief.Contains("아니면 계획 끝에 {\"do\":\"store\",\"item\":\"CopperBar\"}처럼 store 단계를 넣어 기지 상자에 보관한다"),
            "N7: the brief names the call and states the facts instead of the store rule");

        // ---- LegacyCancelledBy disk-load compatibility and AIStepResult explicit outcomes for upper stop / chosen completion
        var holdRun = ExpRun.From(new Dictionary<string, object> { ["run"] = "u.1", ["key"] = "gather:CopperOre", ["outcome"] = "cancelled", ["cause"] = ExpRun.UpperHoldWhy + "가방과 주변 상자에 구리 광석이 전혀 없어 광석 채굴 없이 5개를 바로 넣을 수 없으므로 지시를 미루고 안내" });
        Program.Check(holdRun != null && holdRun.by == EndBy.Hold, "legacy hold record loads as EndBy.Hold: " + holdRun?.by);
        var upperStop = AIStepResult.Decide(new StepEndIn { Path = StepPath.UpperStop }).ToGoalEnd();
        var chosenDone = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, EndWhy = ExpRun.ChosenCompletedWhy }).ToGoalEnd();
        Program.Check(upperStop.Outcome == "completed" && upperStop.Why == ExpRun.UpperStopWhy
            && chosenDone.Outcome == "completed" && chosenDone.Why == ExpRun.ChosenCompletedWhy,
            "upper step.stop and chosen completion decide completed with their shared why constants");
        Program.Check(ExpRun.LegacyCancelledBy("upper LLM holding pattern") == EndBy.Code, "LegacyCancelledBy requires the exact UpperHoldWhy prefix for EndBy.Hold");
    }
}
