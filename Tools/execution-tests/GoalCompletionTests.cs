using System;
using System.Collections.Generic;

// 2026-11-08 user decision ("효과 없는 선택지 빼는걸로 해서 완료 여부는 코드가 결정하게 해"): a measured step (count,
// arrival, facility result) is completed by the program when its condition is observed (AIGoals.CheckDone); the field
// model is not offered finish_goal for it. A late finish_goal answer still goes through FinishChosen, which rejects it
// against the current facts (the guard below). Unmeasured goals (explore, follow) are still ended by the model.
public static class GoalCompletionTests
{
    public static void Run(Action<bool, string> check)
    {
        var world = Harness.World;
        var player = Harness.Player;
        Harness.Reset(); AIBrain.SetCombatForTest(false);
        AIPlanner.Orders.Add(new HostOrder { Id = 20, Text = "장비를 만들어 전달해줘", State = "따름", Source = "completion-plan" }, null);
        AIPlanner.Cur.Plan.Set("completion-plan", new List<PlanStep>
        {
            new PlanStep("gather", "CopperOre", 5),
            new PlanStep("craft", "CopperBreastArmor", 1)
        });
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "completion-plan");
        var goal = AIGoals.Goal;
        var selected = new ProbeSkill("mine:1,2");
        AIBody.StartSkill(world, player, selected, 0);
        int revision = AIBrain.Revision;
        AIBrain.ApplyChosen(world, player, 1, "finish_goal");
        AIPlanner.TickNextStep(world, player, 2);
        check(ReferenceEquals(AIGoals.Goal, goal) && AIBrain.Revision == revision && AIPlanner.Cur.Plan.Index == 0,
            "guard: a late finish answer at 0/5 keeps the same goal and plan step");
        check(AIBody.Current == selected && selected.Status == SkillStatus.Running && AIBody.Stops == 0,
            "guard: the rejected finish does not stop the current selected body");
        check(AIPlanner.Orders.Latest.Open && AIPlanner.EndReports == 0 && AIBrain._needCall,
            "guard: the rejected finish preserves the instruction and schedules local judgment");
        check(AIGoals.Observation.Contains("0/5") && AIBrain.RetainedExecutionReason.Contains("0/5") && AIBrain.RetainedExecutionReason.Contains("프로그램이 완료"),
            "guard: the rejection states the shortfall and that the program completes a measured step");
        AIBody.Bag[ObjectID.CopperOre] = 3;
        bool ended = AIGoals.CheckDone(world, player, 1.6f);
        check(!ended && AIGoals.Observation.Contains("3/5") && !AIGoals.Observation.Contains("0/5"),
            "below the count the step goes on and the observation refreshes its quantity");
        AIBody.Bag[ObjectID.CopperOre] = 5;
        ended = AIGoals.CheckDone(world, player, 2.2f);
        AIPlanner.TickNextStep(world, player, 2.3f);
        check(ended && selected.Status == SkillStatus.Cancelled && AIGoals.Goal.kind == GoalKind.Craft && AIPlanner.Cur.Plan.Index == 1 && AIPlanner.Orders.Latest.Open,
            "5/5 is completed by the program: the body run stops, the next plan step starts, the request stays open");
        check(!AIGoals.Observation.Contains("0/5"), "next goal clears rejected completion facts");

        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Craft, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "craft-source");
        AIBody.Bag[ObjectID.CopperBreastArmor] = 1;
        ended = AIGoals.CheckDone(world, player, 1);
        check(ended && !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1, "craft whose 1/1 output is observed is completed by the program");
        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Craft, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "craft-source");
        AIBrain.ApplyChosen(world, player, 1.1f, "finish_goal");
        check(AIGoals.Goal.kind == GoalKind.Craft && !AIGoals.CompletionObserved && AIGoals.Observation.Contains("0/1"),
            "guard: a late finish answer rereads the craft output inside the half-second observation throttle");

        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Give, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "give-source");
        selected = new ProbeSkill("inventory:give");
        AIBody.StartSkill(world, player, selected, 0);
        AIGoalFeatures.Guidance = "목표와 가방 메뉴의 관계: 현재 분류 '도구'에는 이 품목 없음";
        AIBrain.ApplyChosen(world, player, 1, "finish_goal");
        check(AIGoals.Goal.kind == GoalKind.Give && AIBody.Current == selected && AIPlanner.EndReports == 0,
            "guard: give without an observed receipt stays on the same step after a late finish answer");
        check(AIGoals.Observation.Contains("'도구'에는 이 품목 없음") && AIBrain.RetainedExecutionReason.Contains("'도구'에는 이 품목 없음"),
            "rejected give completion carries the item/menu relation into the next judgment");
        check(AIBrain.RetainedExecutionReason.Contains("(거절 시점)"), "the execution observation labels the relation as of the rejection");
        AIGoalFeatures.Guidance = "목표와 가방 메뉴의 관계: 현재 분류 '착용 장비'에 이 품목 있음";
        AIGoals.CheckDone(world, player, 1.6f);
        check(AIGoals.Observation.Contains("'착용 장비'에 이 품목 있음") && !AIGoals.Observation.Contains("'도구'에는 이 품목 없음"),
            "검수 F3: after the menu moves, the goal observation shows the current relation, not the rejection-time one");
        AIGoalFeatures.Guidance = "";
        AIInventory.Observed = true;
        ended = AIGoals.CheckDone(world, player, 2.2f);
        check(ended && !AIGoals.Goal.IsReal && AIBody.Current == null && AIPlanner.EndReports == 1,
            "give with an observed receipt is completed by the program without another delivery action");

        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Home, ObjectID.None, "", 1, "home-source");
        AIBrain.ApplyChosen(world, player, 1.1f, "finish_goal");
        check(AIGoals.Goal.kind == GoalKind.Home && !AIGoals.CompletionObserved,
            "guard: a late finish answer before arrival keeps the home step");
        AIBrain.ApplyChosen(world, player, 2, "request_plan");
        check(AIPlanner.Replans == 1 && AIGoals.Goal.kind == GoalKind.Home,
            "failed completion leaves the existing explicit replan control usable");
        AIGoalFeatures.Done = true;
        ended = AIGoals.CheckDone(world, player, 2.6f);
        check(ended && !AIGoals.Goal.IsReal, "arrival is completed by the program (its report waits behind the pending replan)");

        // a fight holds the completion (the condition stays observed); losing the output meanwhile is a new fact
        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Craft, ObjectID.CopperBreastArmor, "구리 흉갑", 1, "lost-output");
        AIBrain.SetCombatForTest(true);
        AIBody.Bag[ObjectID.CopperBreastArmor] = 1;
        ended = AIGoals.CheckDone(world, player, 1);
        check(!ended && AIGoals.Goal.IsReal && AIGoals.CompletionObserved, "in a fight the observed completion waits instead of cutting the fight");
        int completeRevision = AIBrain.RetainedExecutionRevision;
        AIBrain.AcknowledgeObservationForTest(completeRevision);
        AIBrain.SetObservationTransportForTest(true, false);
        AIBody.Bag[ObjectID.CopperBreastArmor] = 0;
        AIGoals.CheckDone(world, player, 1.6f);
        check(!AIGoals.CompletionObserved && AIBrain._needCall && AIBrain.RetainedExecutionRevision == completeRevision + 1 &&
            AIBrain.ExecutionObservation.Contains("0/1") && AIBrain.ExecutionObservation.Contains("현재 목표"),
            "losing an observed completion while transport is pending publishes a new current-goal fact");
        AIBrain.AcknowledgeObservationForTest(completeRevision);
        check(AIBrain.HasUnaskedObservationForTest,
            "old request acknowledgement cannot consume the newer lost-completion observation");
        AIBody.Bag[ObjectID.CopperBreastArmor] = 1; AIBrain.SetCombatForTest(false);
        ended = AIGoals.CheckDone(world, player, 2.2f);
        check(ended && !AIGoals.Goal.IsReal, "after the fight the observed completion is done by the program");

        foreach (var kind in new[] { GoalKind.Explore, GoalKind.Follow })
        {
            Harness.Reset();
            AIGoals.SetGoal(world, player, kind, ObjectID.None, "", 1, "judged-end");
            check(!AIGoals.Measured(kind) && !AIGoals.CheckDone(world, player, 1) && AIGoals.Goal.IsReal, "unmeasured " + kind + " is not completed by the program");
            string r = AIPlanner.ApplyStep(world, player, 1.6f, -1, true);
            check(r == "stopped" && !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1,
                "2026-11-08: the upper LLM's step.stop ends the unmeasured " + kind + " step (the field model has no finish_goal)");
        }

        // 2026-11-08 목표계층: the upper LLM's step.count (more farming / lower to what is acquired) and step.stop
        Harness.Reset(); AIBrain.SetCombatForTest(false);
        AIPlanner.Cur.Plan.Set("step-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("craft", "CopperBreastArmor", 1) });
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "step-plan");
        AIBody.Bag[ObjectID.CopperOre] = 3;
        string res = AIPlanner.ApplyStep(world, player, 1, 20, false);
        check(res == "count 5->20" && AIGoals.Goal.count == 20 && AIPlanner.Cur.Plan.Current.Count == 20, "step.count raises the gather step 5 -> 20 (and the plan step)");
        AIBody.Bag[ObjectID.CopperOre] = 5;
        check(!AIGoals.CheckDone(world, player, 1.6f) && AIGoals.Goal.IsReal && !AIGoals.CompletionObserved
            && AIGoals.StepAcquired(world, player, out long got, out _) && got == 5, "5/20 goes on after the raise");
        // a count lowered under what is acquired is taken, not refused
        res = AIPlanner.ApplyStep(world, player, 2, 4, false);
        check(res == "count 20->4" && AIGoals.Goal.count == 4 && AIPlanner.Cur.Plan.Current.Count == 4, "step.count below what is acquired is taken (20 -> 4 at 5 acquired)");
        bool done = AIGoals.CheckDone(world, player, 2.7f);
        AIPlanner.TickNextStep(world, player, 2.8f);
        check(done && AIGoals.Goal.kind == GoalKind.Craft && AIPlanner.Cur.Plan.Index == 1, "step.count down to under the acquired 5: the program completes the step, the plan goes on");
        // and a count lowered to exactly what is acquired
        Harness.Reset(); AIBrain.SetCombatForTest(false);
        AIPlanner.Cur.Plan.Set("step-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("craft", "CopperBreastArmor", 1) });
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "step-plan");
        AIBody.Bag[ObjectID.CopperOre] = 3;
        AIPlanner.ApplyStep(world, player, 1, 20, false);
        AIBody.Bag[ObjectID.CopperOre] = 5;
        res = AIPlanner.ApplyStep(world, player, 2, 5, false);
        done = AIGoals.CheckDone(world, player, 2.7f);
        AIPlanner.TickNextStep(world, player, 2.8f);
        check(res == "count 20->5" && done && AIGoals.Goal.kind == GoalKind.Craft && AIPlanner.Cur.Plan.Index == 1, "step.count down to exactly the acquired 5: the program completes the step, the plan goes on");

        Harness.Reset();
        AIPlanner.Cur.Plan.Set("stop-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 8), new PlanStep("craft", "CopperBreastArmor", 1) });
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "stop-plan");
        var mining = new ProbeSkill("mine:4,4"); AIBody.StartSkill(world, player, mining, 0);
        AIBody.Bag[ObjectID.CopperOre] = 2;
        res = AIPlanner.ApplyStep(world, player, 1, -1, true);
        AIPlanner.TickNextStep(world, player, 1.1f);
        check(res == "stopped" && mining.Status == SkillStatus.Cancelled && AIGoals.Goal.kind == GoalKind.Craft && AIPlanner.Cur.Plan.Index == 1, "step.stop at 2/8 ends the farming step: the body stops, the next plan step starts");

        Harness.Reset();
        check(AIPlanner.ApplyStep(world, player, 1, -1, true).StartsWith("stop refused"), "step.stop with no step is refused");
        AIGoals.SetGoal(world, player, GoalKind.Home, ObjectID.None, "", 1, "home-step");
        res = AIPlanner.ApplyStep(world, player, 1, 9, false);
        check(res.StartsWith("count refused") && AIGoals.Goal.kind == GoalKind.Home, "step.count on a step that is not gather/craft is refused");
        check(AIPlanner.ApplyStep(world, player, 1, -2, false).StartsWith("count refused"), "a bad step.count (-2) is refused");
        foreach (var kind in new[] { GoalKind.Gather, GoalKind.Craft, GoalKind.Give, GoalKind.Home, GoalKind.Store, GoalKind.Equip })
            check(AIGoals.Measured(kind), "measured step kind " + kind + " is completed by the program (no finish_goal offered)");

        // review 막음-1 (2026-11-08): a step answer binds to the step its report showed. The report goes out at 7/8, the step
        // completes and the craft step starts while the answer is in flight; the answer's step.count / step.stop is refused.
        foreach (bool stopAnswer in new[] { false, true })
        {
            Harness.Reset(); AIBrain.SetCombatForTest(false);
            AIPlanner.Cur.Plan.Set("adv-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 8), new PlanStep("craft", "CopperBreastArmor", 1) });
            AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "adv-plan");
            AIBody.Bag[ObjectID.CopperOre] = 7;
            AIPlanner.Cur._reqGoal = AIGoals.Goal;   // what AIPlanner.Send records with the report (S._reqGoal = AIGoals.Goal)
            AIBody.Bag[ObjectID.CopperOre] = 8;
            bool advanced = AIGoals.CheckDone(world, player, 1);
            AIPlanner.TickNextStep(world, player, 1.1f);
            res = AIPlanner.ApplyStep(world, player, 2, stopAnswer ? -1 : 20, stopAnswer, AIPlanner.Cur._reqGoal, true);
            check(advanced && res == "refused: step changed" && AIGoals.Goal.kind == GoalKind.Craft && AIGoals.Goal.IsReal && AIGoals.Goal.count == 1
                && AIPlanner.Cur.Plan.Index == 1 && AIPlanner.Cur.Plan.Current.Count == 1,
                $"review 막음-1: step.{(stopAnswer ? "stop" : "count 20")} answered for the finished gather step is not applied to the craft step that started meanwhile");
        }
        Harness.Reset(); AIBrain.SetCombatForTest(false);
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "same-step");
        AIBody.Bag[ObjectID.CopperOre] = 3;
        res = AIPlanner.ApplyStep(world, player, 1, 12, false, AIGoals.Goal, true);
        check(res == "count 8->12" && AIGoals.Goal.count == 12, "review 막음-1: the same step as reported takes the step.count");
        string root = System.AppContext.BaseDirectory;
        while (root != null && !System.IO.Directory.Exists(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike"))) root = System.IO.Path.GetDirectoryName(root.TrimEnd(System.IO.Path.DirectorySeparatorChar));
        string plannerSrc = root == null ? "" : System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
        check(plannerSrc.Contains("S._reqGoal = AIGoals.Goal;") && plannerSrc.Contains("ApplyStep(server, player, now, an.StepCount, an.StepStop, S._reqGoal, true)"),
            "review 막음-1: Send records the reported step and the keep/ask answer path applies step bound to it");
        check(AIPlanner.AppendRejected("set의 step 적용 안 함", "계획을 1단계까지만 받음") == "set의 step 적용 안 함 / 계획을 1단계까지만 받음"
            && plannerSrc.Contains("_rejected = AppendRejected(_rejected, cutNote)"), "review 작은 것 2: rejection notes are joined, not overwritten");

        // re-review A: a count-less cook wait / farm water step is unmeasured — the program never completes it; the upper LLM's
        // step.stop ends it and the plan goes on
        foreach (var (kind, mode) in new[] { (GoalKind.Cook, "wait"), (GoalKind.Farm, "water") })
        {
            Harness.Reset(); AIBrain.SetCombatForTest(false);
            AIPlanner.Cur.Plan.Set("life-plan", new List<PlanStep> { new PlanStep(kind == GoalKind.Cook ? "cook" : "farm", null, -1, null, -1, -1, mode, null), new PlanStep("gather", "Wood", 2) });
            AIGoals.SetGoal(world, player, kind, ObjectID.None, "", -1, "life-plan", null, -1, -1, mode);
            bool auto = AIGoals.CheckDone(world, player, 1);
            check(!auto && AIGoals.Goal.IsReal && !AIGoals.MeasuredStep(AIGoals.Goal), $"re-review A: count-less {kind} {mode} is not completed by the program");
            res = AIPlanner.ApplyStep(world, player, 2, -1, true, AIGoals.Goal, true);
            AIPlanner.TickNextStep(world, player, 2.1f);
            check(res == "stopped" && AIGoals.Goal.kind == GoalKind.Gather && AIPlanner.Cur.Plan.Index == 1, $"re-review A: the upper LLM's step.stop ends the count-less {kind} {mode} step and the plan goes on");
        }

        // re-review f: visible targets of an unfilled secondary goal stay direct like the main goal's (nearest 3 main + 3 secondary)
        Harness.Reset(); AIBrain.SetCombatForTest(false);
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "extra-direct");
        AIExpedition.ExtraGoalItems.Clear(); AIExpedition.ExtraGoalItems.Add("TinOre");
        var pool = new List<AICandidate>();
        for (int i = 0; i < 5; i++) pool.Add(new AICandidate { kind = "mine", key = "mine:tin" + i, tile = new Unity.Mathematics.int2(i + 1, 0), itemId = ObjectID.TinOre, desc = "주석 벽" });
        for (int i = 0; i < 4; i++) pool.Add(new AICandidate { kind = "mine", key = "mine:cu" + i, tile = new Unity.Mathematics.int2(0, i + 1), itemId = ObjectID.CopperOre, progress = true, desc = "구리 벽" });
        pool.Add(new AICandidate { kind = "mine", key = "mine:wood", tile = new Unity.Mathematics.int2(1, 1), itemId = ObjectID.Wood, desc = "나무 벽" });
        var shown = AIExpedition.Compose(world, player, new AIObservation(), pool);
        bool Has(string k) => shown.Exists(c => c.key == k);
        check(Has("mine:tin0") && Has("mine:tin1") && Has("mine:tin2") && !Has("mine:tin3") && !Has("mine:tin4")
            && Has("mine:cu0") && Has("mine:cu1") && Has("mine:cu2") && !Has("mine:cu3") && !Has("mine:wood"),
            "re-review f: the nearest 3 visible main-goal targets and the nearest 3 visible secondary-goal targets stay direct; the rest go into the list");
        AIExpedition.ExtraGoalItems.Clear();

        // review 고칠 것-4: the upper LLM's step.stop waits through a close fight like the program's completion
        Harness.Reset();
        AIPlanner.Cur.Plan.Set("fight-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 8), new PlanStep("craft", "CopperBreastArmor", 1) });
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "fight-plan");
        var swing = new ProbeSkill("attack:1"); AIBody.StartSkill(world, player, swing, 0);
        AIBrain.SetCombatForTest(true);
        res = AIPlanner.ApplyStep(world, player, 1, -1, true, AIGoals.Goal, true);
        bool held = !AIPlanner.TickPendingStop(world, player, 1.2f);
        check(res == "stop pending: fight" && held && AIGoals.Goal.kind == GoalKind.Gather && swing.Status == SkillStatus.Running,
            "review 고칠 것-4: a step.stop in a close fight is held; the swing goes on");
        AIBrain.SetCombatForTest(false);
        bool stopEnded = AIPlanner.TickPendingStop(world, player, 2);
        AIPlanner.TickNextStep(world, player, 2.1f);
        check(stopEnded && AIGoals.Goal.kind == GoalKind.Craft && AIPlanner.Cur.Plan.Index == 1, "review 고칠 것-4: after the fight the held stop ends the step and the plan goes on");
        Harness.Reset();
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 8, "fight-drop");
        AIBrain.SetCombatForTest(true);
        AIPlanner.ApplyStep(world, player, 1, -1, true, AIGoals.Goal, true);
        AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.TinOre, "주석", 4, "new-step");
        AIBrain.SetCombatForTest(false);
        check(!AIPlanner.TickPendingStop(world, player, 2) && AIGoals.Goal.IsReal && AIGoals.Goal.item == ObjectID.TinOre && AIPlanner.Cur._pendingStop == null,
            "review 고칠 것-4: a held stop is dropped when the step changed meanwhile");

        // LastCleared lives in AIGoals.State per member and resets in ResetEnded
        Harness.Reset();
        var memberA = new AIAgent { Id = "a", Name = "A" };
        var memberB = new AIAgent { Id = "b", Name = "B" };
        AIAgent.Cur = memberA;
        AIGoals.LastCleared = ("srcA", "cancelled", "cancelled", "whyA", EndBy.Host, null);
        AIAgent.Cur = memberB;
        check(AIGoals.LastCleared.Source == null, "AIGoals.LastCleared is isolated per AIAgent member");
        AIGoals.LastCleared = ("srcB", "completed", "completed", "whyB", EndBy.Code, null);
        AIAgent.Cur = memberA;
        check(AIGoals.LastCleared.Source == "srcA" && AIGoals.LastCleared.By == EndBy.Host, "member A retains its own LastCleared");
        AIGoals.ResetEnded();
        check(AIGoals.LastCleared.Source == null && AIGoals.LastCleared.Outcome == null, "AIGoals.ResetEnded clears LastCleared");
        AIAgent.Cur = memberB;
        check(AIGoals.LastCleared.Source == "srcB", "resetting member A does not affect member B LastCleared");
    }
}
