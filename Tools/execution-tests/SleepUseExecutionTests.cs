using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class SleepUseExecutionTests
{
    private static AICandidate SleepCand(string key = "sleep:1:1")
        => new AICandidate { kind = "sleep", key = key, progress = true };

    private static AICandidate UseCand(AIGoal goal, string key = "inventory:use:3:0", int from = 3, int to = 0)
        => new AICandidate
        {
            kind = "inventory",
            actionMode = "use",
            key = key,
            progress = true,
            inventory = new AIInventoryMove { mode = "use", key = key, from = from, to = to, goal = goal },
        };

    private static AICandidate ContCand(AISkill cur)
        => new AICandidate { kind = "continue", key = cur.Key, run = cur.Run, progress = true };

    private static List<AICandidate> LoadPickApplyDirect(float now, List<AICandidate> extra = null)
    {
        Time.realtimeSinceStartup = now;
        var cands = extra != null ? new List<AICandidate>(extra) : new List<AICandidate>();
        cands.AddRange(AIBrain.LoadDirectRowsForTest(now));
        AIBrain.PickCraftDirectForTest(now, cands);
        AIBrain.ApplyCraftDirectForTest(now + 0.01f);
        return cands;
    }

    public static void Run(Action<bool, string> check)
    {
        TestContractAndTransitions(check);
        TestTakeoverAndSettle1(check);
        TestTakeoverAndSettle2(check);
        TestTakeoverAndSettle3(check);
        TestSameAimHandoff(check);
        TestSameAimHandoffClosingTail(check);
        TestRunningStopAndAcceptance(check);
        TestPlanStepCounts(check);
        TestEarlyDoneFullHungerAdvancesPlan(check);
    }

    // Multi-count hunger food early completion settles as Succeeded and advances immediately to the next plan step.
    private static void TestEarlyDoneFullHungerAdvancesPlan(Action<bool, string> check)
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        var steps = new List<PlanStep>
        {
            new PlanStep("use", "HeartBerry", 10),
            new PlanStep("home", null, 0),
        };
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f, steps, new List<HostOrder>(), "llm:a#full-hunger");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        var inv = AIBody.Current as InventorySkill;
        bool started = inv != null && inv.DirectUse && AIGoals.Goal.kind == GoalKind.Use && AIGoals.Goal.count == 10;
        inv.DirectUseEarlyDone = true;
        inv.RecordConsumedForTest(3, "HeartBerry 3/10회 사용 후 중단(배고픔 100 도달)");
        inv.UseInputSent = false;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        bool recorded = AIBody.Current == null && AIBrain.DirectEndForTest == DirectEndKind.Succeeded;
        bool settled = AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f);
        bool completedOk = settled
            && AIPlanner.LastEndForTest?.Outcome == "completed"
            && AIPlanner.LastEndForTest?.What.Contains("3/10회 사용 후 중단(배고픔 100 도달)") == true
            && AIPlanner.Cur.Plan.Active;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.2f);
        bool advancedHome = AIGoals.Goal.kind == GoalKind.Home && AIPlanner.Cur.Plan.Index == 1 && AIPlanner.EndReports == 0;
        check(started && recorded && completedOk && advancedHome,
            $"use count early done at full hunger settles Succeeded and advances to home: start={started}, rec={recorded}, ok={completedOk}, home={advancedHome}");
        Harness.Reset();
    }

    // The count a plan step's start hands to the goal check and to the goal: step 1 of a set plan its own Count, a later
    // step what is left of it (GoalCount) after the preparation before it.
    private static void TestPlanStepCounts(Action<bool, string> check)
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        var checkedCounts = new List<int>();
        AIPlanner.TestCheckGoalHook = (d, item, count) => { checkedCounts.Add(count); return null; };
        var steps = new List<PlanStep>
        {
            new PlanStep("take", "HealingPotion", 3) { Covered = 1 },
            new PlanStep("take", "HealingPotion", 6) { Covered = 4 },
        };
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f, steps, new List<HostOrder>(), "llm:a#1");
        bool firstOwnCount = AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.count == 3 && AIPlanner.Cur.Plan.Index == 0;
        AIInventory.Observed = true;
        bool firstDone = AIGoals.CheckDone(Harness.World, Harness.Player, 2f);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.1f);
        bool nextRest = AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.count == 2 && AIPlanner.Cur.Plan.Index == 1
            && checkedCounts.Count == 1 && checkedCounts[0] == 2;
        check(firstOwnCount && firstDone && nextRest,
            $"plan step counts: a set plan's step 1 starts with its own Count, the next take is checked and set with its GoalCount (first={firstOwnCount} done={firstDone} next={nextRest} checked=[{string.Join(",", checkedCounts)}] goal={AIGoals.Goal.kind}/{AIGoals.Goal.count})");
        Harness.Reset();
    }

    // P 계약·전이: take -> use plan advance, sync start failure, unstarted block (no recheck/replan hold),
    // loader exception propagation, foreign/old skill isolation, StallNote suppression while busy.
    private static void TestContractAndTransitions(Action<bool, string> check)
    {
        // 1) Two-step plan: take -> use completes end-to-end with plan_done
        Harness.Reset();
        AIPlanner.Auto = true;
        var steps = new List<PlanStep>
        {
            new PlanStep("take", "HealingPotion", 1),
            new PlanStep("use", "HealingPotion", 1),
        };
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f, steps, new List<HostOrder>(), "llm:a#1");
        bool step1Take = AIGoals.Goal.kind == GoalKind.Take && AIPlanner.Cur.Plan.Index == 0;
        AIInventory.Observed = true;
        bool takeDone = AIGoals.CheckDone(Harness.World, Harness.Player, 2f);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.1f);
        bool step2Use = takeDone && AIGoals.Goal.kind == GoalKind.Use && AIPlanner.Cur.Plan.Index == 1 && AIGoals.Goal.count == 1 && AIGoals.Goal.slot == -1;
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(2.2f);
        var inv = AIBody.Current as InventorySkill;
        bool startedUse = inv != null && inv.DirectUse && inv.ObservationGoalRevision == AIGoals.GoalRevision;
        bool stallEmptyRunning = AIGoalFeatures.StallNote(Harness.World, Harness.Player, GoalKind.Use) == "";
        // Foreign / old-rev skill ending must not create or overwrite DirectEnd
        var foreign = new InventorySkill(new AIInventoryMove { mode = "equip", key = "inventory:equip:0:1", goal = AIGoals.Goal }) { Status = SkillStatus.Failed, Reason = "외부 실패" };
        AIBrain.OnSkillEnded(foreign, 2.5f);
        bool foreignIgnored = AIBrain.DirectEndForTest == DirectEndKind.None;
        inv.RecordConsumedForTest(1, "HealingPotion 사용 확인: 사용 입력 뒤 같은 물품 수량 2→1");
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 3f);
        bool recordedSucceeded = AIBody.Current == null && AIBrain.DirectEndForTest == DirectEndKind.Succeeded;
        bool stallEmptyWaiting = AIGoalFeatures.StallNote(Harness.World, Harness.Player, GoalKind.Use) == "";
        bool useDone = AIGoals.CheckDone(Harness.World, Harness.Player, 3.1f);
        string sentTrigger = "";
        if (!string.IsNullOrEmpty(AIPlanner.LastRequestBody))
            using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
                sentTrigger = TestExecInputs.TriggerOf(doc.RootElement.GetProperty("report"));
        bool planDone = useDone && !AIGoals.Goal.IsReal && !AIPlanner.Cur.Plan.Active
            && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.LastEndForTest?.Trigger == "goal_done"
            && sentTrigger == "plan_done" && Harness.Trace.Exists(t => t.StartsWith("report plan_done ", StringComparison.Ordinal))
            && AIPlanner.EndReports == 1;
        // Re-check does not re-settle
        bool noResettlement = !AIGoals.CheckDone(Harness.World, Harness.Player, 4f) && AIPlanner.EndReports == 1;
        check(step1Take && step2Use && startedUse && stallEmptyRunning && foreignIgnored && recordedSucceeded && stallEmptyWaiting && planDone && noResettlement,
            $"P 계약·전이 (take→use 완주·이방 끝 무시·중복 정산 0): take={step1Take}, use={step2Use}, start={startedUse}, stall={stallEmptyRunning}/{stallEmptyWaiting}, foreign={foreignIgnored}, rec={recordedSucceeded}, done={planDone}, noRe={noResettlement}");

        // 2) Synchronous start failure settles once as ExecBlocked / goal_stalled
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#2");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:9:1"), null);
        AIActions.MakeHook = c => c.kind == "sleep" ? new SleepSkill(c.key) { FailOnStart = true, StartFailReason = "침대가 없음" } : null;
        LoadPickApplyDirect(1f);
        bool syncFailedRecorded = AIBody.Current == null && AIBrain.DirectEndForTest == DirectEndKind.Blocked
            && AIBrain.DirectEndReasonForTest.Contains("침대가 없음") && AIBrain.DirectEndReasonForTest.Contains("잠듦 확인 아니오");
        bool syncSettled = AIGoals.CheckDone(Harness.World, Harness.Player, 1.1f);
        bool syncOutcome = syncSettled && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.Trigger == "goal_stalled" && AIPlanner.LastEndForTest?.Cls == ""
            && AIPlanner.EndReports == 1 && !AIGoals.CheckDone(Harness.World, Harness.Player, 2f);
        check(syncFailedRecorded && syncOutcome,
            $"P 계약·전이 (동기 시작 실패 1회 막힘 정산): recorded={syncFailedRecorded}, outcome={syncOutcome}");

        // 3) Unstarted missing row blocks with absence reason (no deposit/empty/C5 rechecks), and ReplanPending defers block
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#3");
        AIBed.ScriptSleepRowHook = (_, __) => (null, AIBedChoice.AllTaken);
        bool stallUnstarted = AIGoalFeatures.StallNote(Harness.World, Harness.Player, GoalKind.Sleep) == AIBedChoice.AllTaken;
        AIPlanner.SetReplanPendingForTest(true);
        LoadPickApplyDirect(1f);
        bool replanHeld = AIGoals.Goal.IsReal && AIBrain.CraftDecisionForTest?.Rule == "C-재계획대기" && !AIBrain.CraftDecisionForTest.Blocked && AIPlanner.EndReports == 0;
        AIPlanner.SetReplanPendingForTest(false);
        LoadPickApplyDirect(2f);
        bool unstartedBlocked = !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What == AIBedChoice.AllTaken
            && AIPlanner.DepositFirstRecheckCalls == 0 && AIPlanner.EmptyTakeRecheckCalls == 0 && AIPlanner.BlockedRecheckCalls == 0
            && AIPlanner.EndReports == 1;
        check(stallUnstarted && replanHeld && unstartedBlocked,
            $"P 계약·전이 (미시작 부재 사유·재계획 대기 구별·재검사 0): stall={stallUnstarted}, replanHeld={replanHeld}, blocked={unstartedBlocked}");

        // 4) Loader exception propagates (not swallowed as empty row)
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#4");
        AIInventory.ScriptUseRowHook = (_, __) => throw new InvalidOperationException("world unreadable");
        bool threw = false;
        try { AIBrain.LoadDirectRowsForTest(1f); } catch (InvalidOperationException) { threw = true; }
        check(threw && AIGoals.Goal.IsReal, $"P 계약·전이 (공급 로드 예외 준비 실패 전파): threw={threw}");

        // 5) Combat takeover drops unapplied pick; combat cancel before sleep settles once after combat
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#5");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:5:1"), null);
        var preCands = AIBrain.LoadDirectRowsForTest(1f);
        AIBrain.PickCraftDirectForTest(1f, preCands);
        bool pendingBeforeCombat = AIBrain.CraftPendingForTest;
        AIBrain.TakeCombatForTest(new CombatScriptState(1));
        bool droppedByCombat = !AIBrain.CraftPendingForTest && AIBody.StartSkillCalls == 0;
        AIBrain.ApplyCraftDirectForTest(1.1f);
        bool noApplyAfterCombatDrop = AIBody.Current == null && AIBody.StartSkillCalls == 0;
        check(pendingBeforeCombat && droppedByCombat && noApplyAfterCombatDrop,
            $"P 계약·전이 (전투 인수 보류 폐기·재적용 0): pending={pendingBeforeCombat}, dropped={droppedByCombat}, noApply={noApplyAfterCombatDrop}");
    }

    // P · 인수와 정산 ①: R1 retreat cancels walking sleep, non-combat hazard defers unstarted block and running settlement,
    // no automatic non-combat eating or 'no food' sentences for sleep/use while craft keeps R3/R4.
    private static void TestTakeoverAndSettle1(Action<bool, string> check)
    {
        // 1) R1 retreat cancels walking sleep; settlement waits until retreat ends, then settles once
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#10");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        var sleep = AIBody.Current as SleepSkill;
        bool walking = sleep != null && !sleep.SawSleep;
        var obsDanger = new AIObservation { health = 20, maxHealth = 100, hunger = 10 };
        obsDanger.enemies.Add(new SeenEnemy { id = ObjectID.YellowFirefly, dist = 4f });
        var dangerCands = new List<AICandidate>
        {
            ContCand(sleep),
            new AICandidate { kind = "eat", key = "eat:Berry", itemId = ObjectID.Wood, healOverTime = true },
            new AICandidate { kind = "retreat", key = "retreat:5,5" },
        };
        AIBrain.PickCraftDirectForTest(2f, dangerCands, obsDanger);
        bool r1Picked = AIBrain.CraftDecisionForTest?.Rule == "R1-위급물러남";
        AIBrain.ApplyCraftDirectForTest(2.1f);
        bool retreatReplacedSleep = AIBody.Current != null && AIBody.Current.Key == "retreat:5,5"
            && sleep.Status == SkillStatus.Cancelled && AIBrain.DirectEndForTest == DirectEndKind.Blocked;
        // While retreat runs, CheckDone must defer and NOT force-stop retreat
        bool deferredDuringRetreat = !AIGoals.CheckDone(Harness.World, Harness.Player, 2.2f)
            && AIGoals.Goal.IsReal && AIBody.Current != null && AIBody.Current.Key == "retreat:5,5";
        // Retreat ends -> CheckDone settles cancelled sleep once
        AIBody.Current.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 3f);
        bool settledAfterRetreat = AIGoals.CheckDone(Harness.World, Harness.Player, 3.1f)
            && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.EndReports == 1;
        check(walking && r1Picked && retreatReplacedSleep && deferredDuringRetreat && settledAfterRetreat,
            $"P·인수와 정산 ① (R1 물러나기 우선·유지·회피 뒤 1회 정산): walk={walking}, r1={r1Picked}, repl={retreatReplacedSleep}, defer={deferredDuringRetreat}, settle={settledAfterRetreat}");

        // 2) Unstarted hazard takeover: drops pending pick, defers missing-row block while hazard runs, re-observes after hazard ends
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#11");
        AIInventory.ScriptUseRowHook = (_, __) => (null, "가방·파우치에 HealingPotion이 없음");
        var hazard = new ProbeSkill("hazard_step") { Name = "위험 바닥 비킴" };
        AIBody.StartSkill(Harness.World, Harness.Player, hazard, 1f);
        // While hazard runs with no use row, Pick defers instead of blocking
        LoadPickApplyDirect(1.2f);
        bool hazardUnstartedDeferred = AIGoals.Goal.IsReal && AIBody.Current == hazard
            && AIBrain.CraftDecisionForTest?.Rule == "C-직접타기술대기" && !AIBrain.CraftDecisionForTest.Blocked && AIPlanner.EndReports == 0;
        // Hazard ends and potion is now available -> re-observes and starts use
        hazard.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(2.1f);
        bool startedAfterHazard = AIBody.Current is InventorySkill u && u.DirectUse && AIGoals.Goal.IsReal;
        check(hazardUnstartedDeferred && startedAfterHazard,
            $"P·인수와 정산 ① (비전투 비킴 중 미시작 막힘 보류·종료 후 재관측): defer={hazardUnstartedDeferred}, start={startedAfterHazard}");

        // 3) No non-combat R3/R4 eat and no 'no food' sentences in sleep/use while keeping eat row indices intact
        var rows = new List<CraftRow>
        {
            new CraftRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = 50, HungerAdd = 20 },
            new CraftRow { Kind = "sleep", Key = "sleep:2:1", ExKey = "sleep:2:1", Role = CraftRole.Direct },
        };
        var fLow = new CraftFacts { Step = GoalKind.Sleep, Now = 10f, Hp = 20, MaxHp = 100, Hunger = 5, StepKey = "1:sleep" };
        var pickSleep = new CraftScriptState(1).Decide(rows, fLow, CraftScriptParams.Default);
        bool sleepNoEat = pickSleep.Index == 1 && pickSleep.Rule == "C8-잠자기"
            && !pickSleep.Why.Contains("먹을 것이 없음") && !pickSleep.Why.Contains("회복 음식이 없음");
        var rowsNoFood = new List<CraftRow> { new CraftRow { Kind = "sleep", Key = "sleep:2:1", ExKey = "sleep:2:1", Role = CraftRole.Direct } };
        var pickSleepNoFood = new CraftScriptState(1).Decide(rowsNoFood, fLow, CraftScriptParams.Default);
        bool noFoodTextAbsent = pickSleepNoFood.Index == 0 && !pickSleepNoFood.Why.Contains("먹을 것이 없음") && !pickSleepNoFood.Why.Contains("회복 음식이 없음");
        // Control: Craft with same low HP/hunger DOES pick R3 eat
        var fCraft = new CraftFacts { Step = GoalKind.Craft, Now = 10f, Hp = 20, MaxHp = 100, Hunger = 5, StepKey = "2:craft" };
        var craftRows = new List<CraftRow>
        {
            new CraftRow { Kind = "eat", Key = "eat:Berry", ExKey = "eat:Berry", Heal = true, HealHp = 50, HungerAdd = 20 },
            new CraftRow { Kind = "craft", Key = "craft:Wood", ExKey = "craft:Wood", Role = CraftRole.Exact },
        };
        var pickCraft = new CraftScriptState(1).Decide(craftRows, fCraft, CraftScriptParams.Default);
        bool craftStillEats = pickCraft.Index == 0 && pickCraft.Rule.StartsWith("R3", StringComparison.Ordinal);
        check(sleepNoEat && noFoodTextAbsent && craftStillEats,
            $"P·인수와 정산 ① (두 목표 비전투 식사·음식 없음 문장 0, 인덱스 유지, 타 목표 식사 유지): sleepNoEat={sleepNoEat}, noText={noFoodTextAbsent}, craftEat={craftStillEats}");
    }

    // P · 인수와 정산 ②: combat cancels right after potion/instrument input; on combat release build/pick runs before CheckDone ->
    // 0 resupply/re-pick, 1 Unconfirmed, 0 plan advance.
    private static void TestTakeoverAndSettle2(Action<bool, string> check)
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        var steps = new List<PlanStep>
        {
            new PlanStep("use", "HealingPotion", 1),
            new PlanStep("sleep", null, -1),
        };
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f, steps, new List<HostOrder>(), "llm:a#20");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        var inv = AIBody.Current as InventorySkill;
        inv.UseInputSent = true;
        int startsAfterFirst = AIBody.StartSkillCalls;
        // Combat takes over and cancels use right after input
        AIBrain.SetInCombatForTest(true);
        AIBody.Stop(Harness.World, Harness.Player, 2f, "전투 인수", hard: false);
        bool endedUnconfirmed = AIBody.Current == null && AIBrain.DirectEndForTest == DirectEndKind.Unconfirmed;
        // Combat releases; preparation/pick/apply runs BEFORE CheckDone
        AIBrain.SetInCombatForTest(false);
        var loaded = AIBrain.LoadDirectRowsForTest(3f);
        // Even if an old candidate from a split prep is fed into Pick/Apply, it must not start a new run or block
        var staleList = new List<AICandidate> { UseCand(AIGoals.Goal, "inventory:use:3:0") };
        AIBrain.PickCraftDirectForTest(3f, staleList);
        AIBrain.ApplyCraftDirectForTest(3.01f);
        bool noResupplyOrRepick = loaded.Count == 0 && AIBrain.CraftDecisionForTest?.Rule == "C-직접정산대기"
            && !AIBrain.CraftDecisionForTest.Blocked && AIBody.Current == null && AIBody.StartSkillCalls == startsAfterFirst;
        // Now CheckDone settles Unconfirmed once and holds plan (no advance to step 2)
        bool settled = AIGoals.CheckDone(Harness.World, Harness.Player, 3.1f);
        bool outcomeOk = settled && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "unknown"
            && AIPlanner.LastEndForTest?.Trigger == "goal_stalled" && AIPlanner.Cur.Plan.IsHeld
            && AIPlanner.Cur.Plan.Held.Index == 0 && AIPlanner.EndReports == 1;
        check(endedUnconfirmed && noResupplyOrRepick && outcomeOk,
            $"P·인수와 정산 ② (입력 직후 전투 취소→해제 틱 재공급/재선택 0·결과 모름 1회·전진 0): unc={endedUnconfirmed}, noRe={noResupplyOrRepick}, ok={outcomeOk}");
    }

    // P · 인수와 정산 ③: combat-time CheckDone consumes CheckSoon & defers settlement; after combat release with GoalCheckDue=false
    // assert exact preconditions (same rev, DirectEnd!=None, unsettled, GoalCheckDue=false, !InCombatNow) before old held/split-prep Pick/Apply ->
    // 0 reapply/new Run, then next due CheckDone settles original end once.
    private static void TestTakeoverAndSettle3(Action<bool, string> check)
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#30");
        int rev = AIGoals.GoalRevision;
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1f);
        var inv = AIBody.Current as InventorySkill;
        inv.UseInputSent = true;
        int starts0 = AIBody.StartSkillCalls;

        // Combat enters and cancels skill (OnSkillEnded calls CheckSoon)
        AIBrain.SetInCombatForTest(true);
        AIBody.Stop(Harness.World, Harness.Player, 10f, "전투 인수", hard: false);
        // One CheckDone during combat consumes CheckSoon, updates _lastGoalCheck=10.0, and defers settlement
        bool deferredInCombat = !AIGoals.CheckDone(Harness.World, Harness.Player, 10f);
        // Release combat 0.2s later (< 0.5s GoalCheckDue window)
        AIBrain.SetInCombatForTest(false);

        // Mandatory precondition assertion right before Pick/Apply
        bool preconditions = deferredInCombat
            && AIGoals.Goal.IsReal
            && AIGoals.GoalRevision == rev
            && AIBrain.DirectEndForTest == DirectEndKind.Unconfirmed
            && !AIBrain.GoalCheckDueForTest(10.2f)
            && !AIBrain.InCombatNow;
        check(preconditions,
            $"P·인수와 정산 ③ (선행 조건: 같은 판·종료 사실 있음·미정산·GoalCheckDue=false·전투 해제): deferred={deferredInCombat}, rev={AIGoals.GoalRevision == rev}, end={AIBrain.DirectEndForTest}, due={AIBrain.GoalCheckDueForTest(10.2f)}, combat={AIBrain.InCombatNow}");

        // CheckDone at 10.2f waits (GoalCheckDue=false); split prep & Load & Pick & Apply must not re-apply or start a new Run
        bool stillWaiting = !AIGoals.CheckDone(Harness.World, Harness.Player, 10.2f);
        var loaded = AIBrain.LoadDirectRowsForTest(10.2f);
        AIBrain.PickCraftDirectForTest(10.2f, new List<AICandidate> { UseCand(AIGoals.Goal) });
        AIBrain.ApplyCraftDirectForTest(10.25f);
        bool noReapply = stillWaiting && loaded.Count == 0 && AIBody.Current == null && AIBody.StartSkillCalls == starts0 && AIGoals.Goal.IsReal && AIPlanner.EndReports == 0;

        // Next due CheckDone (>= 0.5s after 10.0f) settles the original Unconfirmed result once
        bool settledAtDue = AIGoals.CheckDone(Harness.World, Harness.Player, 10.6f)
            && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "unknown" && AIPlanner.EndReports == 1;
        bool noSecondSettle = !AIGoals.CheckDone(Harness.World, Harness.Player, 12f) && AIPlanner.EndReports == 1;
        check(noReapply && settledAtDue && noSecondSettle,
            $"P·인수와 정산 ③ (미경과 구간 재적용/새 Run 0 → 다음 유효 판정 1회 정산): noReapply={noReapply}, settled={settledAtDue}, noSecond={noSecondSettle}");
    }

    // P · 재수신: same-aim handoff for running sleep, running use (standalone set & plan step 1), ended-awaiting-settlement,
    // and non-handoff for different slot, different goal, and after settlement.
    private static void TestSameAimHandoff(Action<bool, string> check)
    {
        // 1) Sleeping -> re-received as plan [sleep, home]: keeps same Run, 0 wake/block, settles on new rev & advances to home
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#40");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        var sleep = AIBody.Current as SleepSkill;
        sleep.SawSleep = true;
        int run0 = sleep.Run, rev0 = AIGoals.GoalRevision, starts0 = AIBody.StartSkillCalls;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 2f,
            new List<PlanStep> { new PlanStep("sleep", null, -1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#41");
        int rev1 = AIGoals.GoalRevision;
        bool sleepHandedOff = rev1 == rev0 + 1 && AIBody.Current == sleep && sleep.Run == run0
            && sleep.ObservationGoalRevision == rev1 && sleep.Status == SkillStatus.Running
            && AIBody.StartSkillCalls == starts0 && AIBody.Stops == 0;
        // Pick on new rev chooses continue, not a new sleep row
        var loadAfter = AIBrain.LoadDirectRowsForTest(2.1f);
        AIBrain.PickCraftDirectForTest(2.1f, new List<AICandidate> { ContCand(sleep), SleepCand("sleep:1:1") });
        bool picksContinue = loadAfter.Count == 0 && AIBrain.CraftDecisionForTest?.Rule == "C-하던일계속";
        sleep.Status = SkillStatus.Done;
        sleep.Reason = "체력 가득";
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 5f);
        bool sleepDoneAdvances = AIGoals.CheckDone(Harness.World, Harness.Player, 5.1f)
            && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.LastEndForTest?.GoalRev == rev1
            && AIPlanner.Cur.Plan.Active;
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 5.2f);
        bool nextIsHome = AIGoals.Goal.kind == GoalKind.Home && AIPlanner.Cur.Plan.Index == 1;
        check(sleepHandedOff && picksContinue && sleepDoneAdvances && nextIsHome,
            $"P·재수신 (자는 중 새 계획 첫 단계 인계·깨움/막힘 0·후속 단계 전진): handoff={sleepHandedOff}, cont={picksContinue}, done={sleepDoneAdvances}, next={nextIsHome}");

        // 2) Running use (slot omitted -1, right after input) -> standalone set with same omitted slot -> keeps Run & settles on new rev
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#42", null, -1, -1);
        var origGoal = AIGoals.Goal;
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1f);
        var use = AIBody.Current as InventorySkill;
        use.UseInputSent = true;
        int useRun0 = use.Run, useRev0 = AIGoals.GoalRevision, useStarts0 = AIBody.StartSkillCalls;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#43", null, -1, -1);
        int useRev1 = AIGoals.GoalRevision;
        bool useHandedOff = useRev1 == useRev0 + 1 && AIBody.Current == use && use.Run == useRun0
            && use.ObservationGoalRevision == useRev1 && ReferenceEquals(use.Move.goal, AIGoals.Goal)
            && !AIInventory.Observed && AIBody.StartSkillCalls == useStarts0;
        use.RecordConsumedForTest(1, "HealingPotion 사용 확인: 2→1");
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        bool useSettledNew = AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f)
            && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.LastEndForTest?.GoalRev == useRev1
            && use.CompletedCalls == 1 && use.AteCalls == 1;
        check(useHandedOff && useSettledNew,
            $"P·재수신 (입력 직후 같은 use 단독 set 인계·중복 소비 0): handoff={useHandedOff}, settled={useSettledNew}");

        // 3) Ended-awaiting-settlement in combat -> same-aim re-receive transfers end fact to new rev
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#44");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        var sleep2 = AIBody.Current as SleepSkill;
        sleep2.SawSleep = true;
        AIBrain.SetInCombatForTest(true);
        AIBody.Stop(Harness.World, Harness.Player, 2f, "전투로 깸", hard: false);
        bool endedBeforeRe = AIBrain.DirectEndForTest == DirectEndKind.Succeeded;
        int endRev0 = AIGoals.GoalRevision;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#45");
        int endRev1 = AIGoals.GoalRevision;
        bool transferredEnd = endRev1 == endRev0 + 1 && AIBrain.DirectEndForTest == DirectEndKind.Succeeded;
        AIBrain.SetInCombatForTest(false);
        bool settledTransferred = AIGoals.CheckDone(Harness.World, Harness.Player, 3f)
            && AIPlanner.LastEndForTest?.Outcome == "completed" && AIPlanner.LastEndForTest?.GoalRev == endRev1 && AIPlanner.EndReports == 1;
        check(endedBeforeRe && transferredEnd && settledTransferred,
            $"P·재수신 (종료 후 정산 대기 중 인계→새 판 1회 정산): before={endedBeforeRe}, xfer={transferredEnd}, settled={settledTransferred}");

        // 4) Non-handoff: different slot (slot=3 vs slot=4) cancels old direct run without attributing to new rev
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#46", null, -1, 3);
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal, "inventory:use:3:0", 3, 0), null);
        LoadPickApplyDirect(1f);
        var slot3Skill = AIBody.Current as InventorySkill;
        int stopsBeforeDiffSlot = AIBody.Stops;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#47", null, -1, 4);
        bool diffSlotCancelled = AIBody.Current == null && slot3Skill.Status == SkillStatus.Cancelled
            && AIBody.Stops == stopsBeforeDiffSlot + 1
            && AIBrain.DirectEndForTest == DirectEndKind.None && AIGoals.Goal.slot == 4;
        // Different goal (sleep -> gather) cancels old sleep without attributing to gather
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#48");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        var oldSleep = AIBody.Current as SleepSkill;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:a#49");
        bool diffGoalCancelled = AIBody.Current == null && oldSleep.Status == SkillStatus.Cancelled && AIGoals.Goal.kind == GoalKind.Gather;
        // After settlement, a fresh set opens a new Run
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#50");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        var firstSleep = AIBody.Current as SleepSkill;
        firstSleep.SawSleep = true; firstSleep.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#51");
        LoadPickApplyDirect(3f);
        var secondSleep = AIBody.Current as SleepSkill;
        bool freshRunAfterSettle = secondSleep != null && secondSleep.Run != firstSleep.Run;
        check(diffSlotCancelled && diffGoalCancelled && freshRunAfterSettle,
            $"P·재수신 (다른 슬롯·다른 목표 취소·정산 뒤 새 회차): diffSlot={diffSlotCancelled}, diffGoal={diffGoalCancelled}, fresh={freshRunAfterSettle}");
    }

    // P · 재수신 · 문 닫기: potion input -> consume confirmed -> door-closing tail Running -> same use re-received
    // (standalone set AND new plan first step) -> tail ends -> original Done restored -> settled ONCE on new rev.
    private static void TestSameAimHandoffClosingTail(Action<bool, string> check)
    {
        foreach (bool asPlan in new[] { false, true })
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#60", null, -1, 3);
            var origGoal = AIGoals.Goal;
            int rev0 = AIGoals.GoalRevision;
            AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal, "inventory:use:3:0", 3, 0), null);
            LoadPickApplyDirect(1f);
            var inv = AIBody.Current as InventorySkill;
            int run0 = inv.Run, starts0 = AIBody.StartSkillCalls;

            // Consumption confirmed, then real CompleteOrStartTail enters closing tail (Status becomes Running)
            inv.RecordConsumedForTest(1, "HealingPotion 사용 확인: 사용 입력 뒤 같은 물품 수량 2→1", isFood: true);
            AIEdge.TailStartHook = (_, __, ___, ____) => true;
            AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
            bool preTailState = AIBody.TailRunning && AIBody.Current == inv && inv.Status == SkillStatus.Running
                && inv.Run == run0 && inv.ConfirmedWork == 1 && AIBrain.DirectEndForTest == DirectEndKind.None
                && inv.CompletedCalls == 1 && inv.AteCalls == 1;

            // Re-receive same use (standalone set or new plan [use(slot=3), sleep])
            if (asPlan)
                AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 2.5f,
                    new List<PlanStep> { new PlanStep("use", "HealingPotion", 1, null, -1, 3), new PlanStep("sleep", null, -1) },
                    new List<HostOrder>(), "llm:a#61");
            else
                AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#61", null, -1, 3);

            int rev1 = AIGoals.GoalRevision;
            var goal1 = AIGoals.Goal;
            bool postReReceive = rev1 == rev0 + 1
                && !AIInventory.Observed && AIInventory.LastResultText == ""
                && AIBody.TailRunning && AIBody.Current == inv && inv.Run == run0
                && inv.ObservationGoalRevision == rev1
                && ReferenceEquals(inv.Move.goal, goal1)
                && AIBody.StartSkillCalls == starts0
                && inv.CompletedCalls == 1 && inv.AteCalls == 1;

            // While tail still runs: 0 early settlement, 0 resupply
            AIEdge.TailTickHook = (_, __, ___) => (false, "");
            bool tailStillRunning = !AIBody.TickTailForTest(Harness.World, Harness.Player, 2.7f)
                && !AIGoals.CheckDone(Harness.World, Harness.Player, 2.8f)
                && AIBrain.LoadDirectRowsForTest(2.8f).Count == 0
                && AIBrain.DirectEndForTest == DirectEndKind.None && AIPlanner.EndReports == 0;

            // Tail finishes -> real TickClosingTail restores original Done & calls EndSkill -> CraftScriptEnded records Succeeded on rev1
            AIEdge.TailTickHook = (_, __, ___) => (true, "문 닫음");
            bool tailEnded = AIBody.TickTailForTest(Harness.World, Harness.Player, 3f)
                && AIBody.Current == null && !AIBody.TailRunning
                && inv.Status == SkillStatus.Done && inv.ConfirmedWork == 1
                && AIBrain.DirectEndForTest == DirectEndKind.Succeeded;

            bool settledOnce = AIGoals.CheckDone(Harness.World, Harness.Player, 3.1f)
                && AIPlanner.LastEndForTest?.Outcome == "completed"
                && AIPlanner.LastEndForTest?.GoalRev == rev1
                && AIBody.StartSkillCalls == starts0
                && inv.CompletedCalls == 1 && inv.AteCalls == 1
                && ReferenceEquals(inv.Move.goal, goal1);

            bool followUpOk = true;
            if (asPlan)
            {
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 3.2f);
                followUpOk = AIGoals.Goal.kind == GoalKind.Sleep && AIPlanner.Cur.Plan.Index == 1 && AIPlanner.EndReports == 0;
            }
            else
            {
                followUpOk = !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1;
            }

            check(preTailState && postReReceive && tailStillRunning && tailEnded && settledOnce && followUpOk,
                $"P·재수신·문 닫기 ({(asPlan ? "새 계획 첫 단계" : "단독 set")}): pre={preTailState}, re={postReReceive}, during={tailStillRunning}, tailEnd={tailEnded}, settle={settledOnce}, follow={followUpOk}");
        }
    }

    // P · stop: stop while walking / asleep / after swap / after input / after consume (tail) / combat-deferred (same & replaced rev),
    // and held result keep (retry) vs keep + step.stop (accept without converting to completed) vs ask.
    private static void TestRunningStopAndAcceptance(Action<bool, string> check)
    {
        // 1) Walking sleep (SawSleep=false) + stop -> ExecBlocked, 0 completed/advance
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("sleep", null, -1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#70");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1.1f);
        var sleepWalk = AIBody.Current as SleepSkill;
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2f, AIGoals.Goal, 70);
        bool walkStopOk = !AIGoals.Goal.IsReal && sleepWalk.Status == SkillStatus.Cancelled
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest?.Trigger == "goal_stalled"
            && AIPlanner.LastEndForTest?.StopAnswerReport == 70
            && AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.Index == 0;

        // 2) Asleep sleep (SawSleep=true) + stop -> Finished, plan advances
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("sleep", null, -1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#71");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1.1f);
        var sleepAsleep = AIBody.Current as SleepSkill;
        sleepAsleep.SawSleep = true;
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2f, AIGoals.Goal, 71);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 2.1f);
        bool asleepStopOk = AIPlanner.LastEndForTest?.Outcome == "completed"
            && AIPlanner.LastEndForTest?.StopAnswerReport == 71
            && AIGoals.Goal.kind == GoalKind.Home && AIPlanner.Cur.Plan.Index == 1;

        // 3) Use after swap only (UseInputSent=false) + stop -> ExecBlocked, 0 advance
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("use", "HealingPotion", 1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#72");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2f, AIGoals.Goal, 72);
        bool swapOnlyStopOk = !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What.Contains("사용 입력을 보내기 전에 끝남") == true
            && AIPlanner.LastEndForTest?.StopAnswerReport == 72 && AIPlanner.Cur.Plan.IsHeld;

        // 4) Use right after input (UseInputSent=true, ConfirmedWork=0) + stop -> Unconfirmed, 0 advance
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("use", "HealingPotion", 1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#73");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        ((InventorySkill)AIBody.Current).UseInputSent = true;
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2f, AIGoals.Goal, 73);
        bool afterInputStopOk = !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "unknown"
            && AIPlanner.LastEndForTest?.Trigger == "goal_stalled"
            && AIPlanner.LastEndForTest?.What.Contains("사용 입력을 보낸 뒤 결과 확인 전에 끝남") == true
            && AIPlanner.LastEndForTest?.StopAnswerReport == 73 && AIPlanner.Cur.Plan.IsHeld;

        check(walkStopOk && asleepStopOk && swapOnlyStopOk && afterInputStopOk,
            $"P·stop (걷기 막힘·잠듦 완료·교환만 막힘·입력 후 결과 모름): walk={walkStopOk}, asleep={asleepStopOk}, swap={swapOnlyStopOk}, input={afterInputStopOk}");

        // 5) Delayed stop by closing tail (TryTail on cancel) & KeepTail after consumption -> Stop not repeated, 1 event & 1 settlement
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#74");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1f);
        AIEdge.TailStartHook = (_, __, ___, ____) => true;
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2f, AIGoals.Goal, 74);
        int tailStartCount1 = AIEdge.TailStartCalls;
        int stopCount1 = AIBody.Stops;
        int keepTailStops1 = AIBody.KeepTailStops;
        // Repeated TickPendingStop while tail runs must NOT re-call Stop (neither TryTail nor KeepTail) or emit PlanStepStopped
        bool tickWhileTail1 = !AIPlanner.TickPendingStop(Harness.World, Harness.Player, 2.2f);
        bool tickWhileTail2 = !AIPlanner.TickPendingStop(Harness.World, Harness.Player, 2.4f);
        bool noRepeatStop = stopCount1 == 1 && AIBody.Stops == 1 && keepTailStops1 == 0 && AIBody.KeepTailStops == 0
            && AIEdge.TailStartCalls == tailStartCount1 && AIGoals.Goal.IsReal
            && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.PlanState && e.SubKind == (int)PlanEventKind.StepStopped).Count == 0;
        // Finish tail -> CheckDone defers to TickPendingStop so StopAnswerReport & PlanStepStopped fire once
        AIEdge.TailTickHook = (_, __, ___) => (true, "문 닫음");
        AIBody.TickTailForTest(Harness.World, Harness.Player, 3f);
        bool checkDoneDeferred = !AIGoals.CheckDone(Harness.World, Harness.Player, 3.05f);
        bool pendingSettled = AIPlanner.TickPendingStop(Harness.World, Harness.Player, 3.06f);
        bool tailStopOnce = pendingSettled && !AIGoals.Goal.IsReal
            && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.StopAnswerReport == 74
            && AIPlanner.EndReports == 1;
        // After consumption inside KeepTail + stop -> finishes as Finished (completed) with StopAnswerReport == 75 and 0 repeated KeepTail stops
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "HealingPotion", 1, "llm:a#75");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1f);
        var invTail = (InventorySkill)AIBody.Current;
        invTail.RecordConsumedForTest(1, "HealingPotion 사용 확인: 2→1");
        AIEdge.TailStartHook = (_, __, ___, ____) => true;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        AIPlanner.EndByStopForTest(Harness.World, Harness.Player, 2.1f, AIGoals.Goal, 75);
        bool keepTailRunning = AIBody.TailRunning && AIGoals.Goal.IsReal && AIBody.Stops == 1 && AIBody.KeepTailStops == 1;
        bool keepTailNoRepeat = !AIPlanner.TickPendingStop(Harness.World, Harness.Player, 2.5f) && AIBody.Stops == 1 && AIBody.KeepTailStops == 1;
        AIEdge.TailTickHook = (_, __, ___) => (true, "문 닫음");
        AIBody.TickTailForTest(Harness.World, Harness.Player, 3f);
        bool keepTailFinished = AIPlanner.TickPendingStop(Harness.World, Harness.Player, 3.1f)
            && AIPlanner.LastEndForTest?.Outcome == "completed"
            && AIPlanner.LastEndForTest?.StopAnswerReport == 75;
        check(tickWhileTail1 && tickWhileTail2 && noRepeatStop && checkDoneDeferred && tailStopOnce && keepTailRunning && keepTailNoRepeat && keepTailFinished,
            $"P·stop (문 닫기 지연 보류·Stop 반복 0·소비 뒤 꼬리 성공·StopAnswerReport=75): t1={tickWhileTail1}, t2={tickWhileTail2}, noRep={noRepeatStop}, def={checkDoneDeferred}, once={tailStopOnce}, keep={keepTailRunning}/{keepTailNoRepeat}/{keepTailFinished}");

        // 6) Combat-deferred stop: unstarted closes before direct pick; replaced goal drops stop; CheckDone-first drops stop
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#76");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        AIBrain.SetInCombatForTest(true);
        string stepRes = AIPlanner.ApplyStep(Harness.World, Harness.Player, 1f, -1, true, AIGoals.Goal, true);
        AIBrain.SetInCombatForTest(false);
        // While pending stop is held, LoadDirectRows returns 0 rows; TickPendingStop closes before any start
        bool blockedSupply = AIBrain.LoadDirectRowsForTest(1.5f).Count == 0;
        bool unstartedClosed = AIPlanner.TickPendingStop(Harness.World, Harness.Player, 1.6f)
            && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIPlanner.LastEndForTest?.What == "확인 전 상위 중단" && AIBody.StartSkillCalls == 0;
        // Replaced goal before combat release drops pending stop
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#77");
        AIBrain.SetInCombatForTest(true);
        AIPlanner.ApplyStep(Harness.World, Harness.Player, 1f, -1, true, AIGoals.Goal, true);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Home, ObjectID.None, "", 0, "llm:a#78");
        AIBrain.SetInCombatForTest(false);
        bool replacedDropped = !AIPlanner.TickPendingStop(Harness.World, Harness.Player, 2f) && AIGoals.Goal.kind == GoalKind.Home;
        // CheckDone settles before TickPendingStop -> pending stop dropped
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:a#79");
        AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
        LoadPickApplyDirect(1f);
        ((SleepSkill)AIBody.Current).SawSleep = true;
        AIBrain.SetInCombatForTest(true);
        AIPlanner.ApplyStep(Harness.World, Harness.Player, 1.5f, -1, true, AIGoals.Goal, true);
        AIBody.Stop(Harness.World, Harness.Player, 1.6f, "전투로 깸", hard: false);
        AIBrain.SetInCombatForTest(false);
        bool checkDoneFirst = AIGoals.CheckDone(Harness.World, Harness.Player, 2f)
            && AIPlanner.LastEndForTest?.Outcome == "completed"
            && !AIPlanner.TickPendingStop(Harness.World, Harness.Player, 2.01f)
            && AIPlanner.EndReports == 1;
        check(stepRes == "stop pending: fight" && blockedSupply && unstartedClosed && replacedDropped && checkDoneFirst,
            $"P·stop (전투 보류 미시작 선종료·교체 폐기·CheckDone 선 정산 폐기): res={stepRes}, blk={blockedSupply}, un={unstartedClosed}, repl={replacedDropped}, cd1={checkDoneFirst}");

        // 7) Held plan answers on Unconfirmed: ask stays held, keep retries, keep+step.stop accepts (next step / last step no report)
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("use", "HealingPotion", 1), new PlanStep("home", null, 0) },
            new List<HostOrder>(), "llm:a#80");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        ((InventorySkill)AIBody.Current).UseInputSent = true;
        AIBody.Current.Status = SkillStatus.Done;
        AIBody.Current.Reason = "확인된 결과 없음";
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f);
        int heldReport = AIPlanner.Cur._reportId;
        AIPlanner.CompleteTransport();
        // ask keeps held
        AIPlanner.ApplyKeepAskForTest(Harness.World, Harness.Player, 3f,
            new PlanAnswerJ { decision = "ask", say = "다시 마실까?", why = "결과 모름 확인" },
            new PlanAnswer { Decision = "ask" }, heldReport);
        bool askKeptHeld = AIPlanner.Cur.Plan.IsHeld;
        // keep + step.stop accepts original Unconfirmed without converting to completed, advances to home
        int startsBeforeAccept = AIBody.StartSkillCalls;
        AIPlanner.ApplyKeepAskForTest(Harness.World, Harness.Player, 3.5f,
            new PlanAnswerJ { decision = "keep", why = "미확인 수용하고 기지로" },
            new PlanAnswer { Decision = "keep", HasStep = true, StepStop = true, StepCount = -1 }, heldReport);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 3.6f);
        bool acceptNextOk = !AIPlanner.Cur.Plan.IsHeld && AIGoals.Goal.kind == GoalKind.Home
            && AIPlanner.Cur.Plan.Index == 1 && AIPlanner.LastEndForTest?.Outcome == "unknown"
            && AIPlanner.LastEndForTest?.AcceptedBy == heldReport && AIBody.StartSkillCalls == startsBeforeAccept;

        // Held on last step: keep retries; then held again -> keep + step.stop closes plan with 0 extra reports
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
            new List<PlanStep> { new PlanStep("use", "HealingPotion", 1) },
            new List<HostOrder>(), "llm:a#81");
        AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
        LoadPickApplyDirect(1.1f);
        ((InventorySkill)AIBody.Current).UseInputSent = true;
        AIBody.Current.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
        AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f);
        int heldRep1 = AIPlanner.Cur._reportId;
        AIPlanner.CompleteTransport();
        // keep resumes as a new attempt
        AIPlanner.ApplyKeepAskForTest(Harness.World, Harness.Player, 3f,
            new PlanAnswerJ { decision = "keep", why = "다시 시도" },
            new PlanAnswer { Decision = "keep" }, heldRep1);
        AIPlanner.TickNextStep(Harness.World, Harness.Player, 3.1f);
        bool keepResumed = AIGoals.Goal.kind == GoalKind.Use && !AIPlanner.Cur.Plan.IsHeld;
        LoadPickApplyDirect(3.2f);
        ((InventorySkill)AIBody.Current).UseInputSent = true;
        AIBody.Current.Status = SkillStatus.Done;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 4f);
        AIGoals.CheckDone(Harness.World, Harness.Player, 4.1f);
        int heldRep2 = AIPlanner.Cur._reportId;
        int reportsBeforeAcceptLast = AIPlanner.EndReports;
        AIPlanner.CompleteTransport();
        AIPlanner.ApplyKeepAskForTest(Harness.World, Harness.Player, 5f,
            new PlanAnswerJ { decision = "keep", why = "마지막 미확인 수용" },
            new PlanAnswer { Decision = "keep", HasStep = true, StepStop = true, StepCount = -1 }, heldRep2);
        bool acceptLastClosed = !AIPlanner.Cur.Plan.Active && !AIPlanner.Cur.Plan.IsHeld
            && !AIGoals.Goal.IsReal && AIPlanner.EndReports == reportsBeforeAcceptLast
            && AIPlanner.LastEndForTest?.Outcome == "unknown" && AIPlanner.LastEndForTest?.AcceptedBy == heldRep2;
        check(askKeptHeld && acceptNextOk && keepResumed && acceptLastClosed,
            $"P·stop (붙잡힌 결과 ask 유지·keep 재시도·keep+stop 수용 다음 단계/마지막 무보고): ask={askKeptHeld}, accNext={acceptNextOk}, resume={keepResumed}, accLast={acceptLastClosed}");

        // 8) JD6-3: 4 transitions of Unconfirmed vs Blocked on same held step (unknown->unknown, unknown->blocked, blocked->unknown, blocked->blocked)
        {
            (int nth, string planJson) RunHoldPair(bool firstUnc, bool secondUnc)
            {
                Harness.Reset();
                AIPlanner.Auto = true;
                AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 1f,
                    new List<PlanStep> { new PlanStep("use", "HealingPotion", 1), new PlanStep("home", null, 0) },
                    new List<HostOrder>(), "llm:jd63#1");
                AIInventory.ScriptUseRowHook = (_, __) => (UseCand(AIGoals.Goal), null);
                // 1st attempt
                LoadPickApplyDirect(1.1f);
                var s1 = (InventorySkill)AIBody.Current;
                s1.UseInputSent = firstUnc;
                s1.Status = firstUnc ? SkillStatus.Done : SkillStatus.Failed;
                s1.Reason = firstUnc ? "결과 미확인" : "사용 실패";
                AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
                AIGoals.CheckDone(Harness.World, Harness.Player, 2.1f);
                int r1 = AIPlanner.Cur._reportId;
                AIPlanner.CompleteTransport();
                AIPlanner.ApplyKeepAskForTest(Harness.World, Harness.Player, 3f,
                    new PlanAnswerJ { decision = "keep", why = "재시도" },
                    new PlanAnswer { Decision = "keep" }, r1);
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 3.1f);
                // 2nd attempt
                LoadPickApplyDirect(3.2f);
                var s2 = (InventorySkill)AIBody.Current;
                s2.UseInputSent = secondUnc;
                s2.Status = secondUnc ? SkillStatus.Done : SkillStatus.Failed;
                s2.Reason = secondUnc ? "결과 미확인" : "사용 실패";
                AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 4f);
                AIGoals.CheckDone(Harness.World, Harness.Player, 4.1f);
                var res = AIPlanner.Cur.Plan.Held.Result;
                string planJson = AIPlanner.Cur.Plan.ReportJson(s => s);
                return (res.Nth, planJson);
            }
            var uu = RunHoldPair(true, true);
            var ub = RunHoldPair(true, false);
            var bu = RunHoldPair(false, true);
            var bb = RunHoldPair(false, false);
            bool ok4 = uu.nth == 0 && uu.planJson.Contains("\"why\":\"붙잡힘 — 결과 모름\"")
                && ub.nth == 1 && ub.planJson.Contains("\"why\":\"붙잡힘 — 막힘\"")
                && bu.nth == 0 && bu.planJson.Contains("\"why\":\"붙잡힘 — 결과 모름\"")
                && bb.nth == 2 && bb.planJson.Contains("\"why\":\"붙잡힘 — 막힘 · 같은 단계 2번째 막힘\"");
            check(ok4, $"JD6-3 4-transition HoldNow/held plan why (uu={uu.nth}/{uu.planJson}, ub={ub.nth}/{ub.planJson}, bu={bu.nth}/{bu.planJson}, bb={bb.nth}/{bb.planJson})");
        }

        // 9) JD6-4: use rejects numeric/undeclared/comma/alias strings while accepting declared ObjectID; C# protocol rejects ""/"null" on sleep/use
        {
            bool badItems = !AIGoals.TryDeclaredItemPublic("1", out _, out _)
                && !AIGoals.TryDeclaredItemPublic("999999", out _, out _)
                && !AIGoals.TryDeclaredItemPublic("Wood,WallDirtBlock", out _, out _)
                && !AIGoals.TryDeclaredItemPublic("흙", out _, out _)
                && !AIGoals.TryDeclaredItemPublic("dirt", out _, out _)
                && AIGoals.TryDeclaredItemPublic("HealingPotion", out var hpId, out _) && hpId == ObjectID.HealingPotion
                && AIGoals.TryItemPublic("흙", out var dirtId, out _) && dirtId == ObjectID.WallDirtBlock;
            string RejectOf(string answerJson)
            {
                Harness.Reset();
                AIPlanner.Auto = true;
                var reply = AIPlanProtocol.Read("{\"ok\":true,\"answer\":" + answerJson + "}");
                var a = reply.Answer;
                if (a.HasGoal)
                {
                    var goal = new PlanStep(a.GoalDo, a.GoalItem, a.GoalCount, a.GoalWhere, a.GoalKeep, a.GoalSlot, a.GoalMode, a.GoalSecond, a.GoalMaxCount, a.GoalMaxOrder)
                    { Slots = a.GoalSlots, All = a.GoalAll, SlotsInvalid = a.GoalSlotsInvalid, AllInvalid = a.GoalAllInvalid, AllGiven = a.GoalAllGiven, CountGiven = a.GoalCountGiven };
                    return AIPlanner.CheckGoalForTest(Harness.World, Harness.Player, goal, goal.Count);
                }
                string firstErr = null;
                foreach (var st in a.Plan) { var e = AIPlanner.CheckGoalForTest(Harness.World, Harness.Player, st, st.Count); if (e != null) { firstErr = e; break; } }
                return firstErr;
            }
            bool badRejected = RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"1\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"Wood,CopperOre\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"흙\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"sleep\",\"item\":\"\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"sleep\",\"where\":\"null\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"null\"}}") != null
                && RejectOf("{\"decision\":\"set\",\"plan\":[{\"do\":\"sleep\",\"item\":\"\"},{\"do\":\"home\"}]}") != null
                && RejectOf("{\"decision\":\"set\",\"plan\":[{\"do\":\"home\"},{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":\"null\"}]}") != null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"sleep\",\"item\":null}}") == null
                && RejectOf("{\"decision\":\"set\",\"goal\":{\"do\":\"use\",\"item\":\"HealingPotion\",\"where\":null}}") == null;
            check(badItems && badRejected, $"JD6-4: use strict ObjectID + sleep/use empty/\"null\" rejection (items={badItems} rej={badRejected})");

            // 9b) F1/F2 pol.upper-ask-no-refuse + pol.llm-notice-clear: real ReportForTest -> FinishAnswerForTest paths
            try
            {
                void SeedUseInfo()
                {
                    PugDatabase.ResetForTest();
                    PugDatabase.InfoMap[ObjectID.Wood] = new ObjectInfo { objectType = ObjectType.NonUsable };
                    PugDatabase.InfoMap[ObjectID.CopperOre] = new ObjectInfo { objectType = ObjectType.NonUsable };
                    PugDatabase.InfoMap[ObjectID.HeartBerry] = new ObjectInfo { objectType = ObjectType.Eatable };
                    PugDatabase.InfoMap[ObjectID.Torch] = new ObjectInfo { objectType = ObjectType.CastingItem };
                    PugDatabase.InfoMap[ObjectID.YellowFirefly] = new ObjectInfo { objectType = ObjectType.Instrument };
                }
                void QueueAnswer(string json)
                {
                    UnityEngine.Networking.UnityWebRequest.ScriptedResponses.Enqueue(req =>
                    {
                        req.result = UnityEngine.Networking.UnityWebRequest.Result.Success;
                        req.responseCode = 200;
                        req.downloadHandler.text = json;
                        req.isDone = true;
                    });
                }
                string SetGoalJson(int report, int rev, string goalOrPlan)
                    => $"{{\"ok\":true,\"answer\":{{\"decision\":\"set\",\"for\":{{\"report\":{report},\"goal_rev\":{rev}}},\"why\":\"test\",{goalOrPlan}}}}}";

                // (i) Standalone non-usable `use Wood`: accepted (cut=-1), blocks immediately on first direct tick (goal_stalled) with clear reason.
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 10f;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"goal\":{\"do\":\"use\",\"item\":\"Wood\"}"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 11f);
                bool standaloneAccepted = AIPlanner.Applied == 1 && string.IsNullOrEmpty(AIPlanner.RejectedForTest)
                    && AIGoals.Goal.kind == GoalKind.Use && AIGoals.Goal.item == ObjectID.Wood;
                LoadPickApplyDirect(11.1f);
                bool standaloneBlocked = !AIGoals.Goal.IsReal
                    && AIPlanner.LastEndForTest?.Outcome == "blocked"
                    && AIPlanner.LastEndForTest?.Trigger == "goal_stalled"
                    && (AIPlanner.LastEndForTest?.What ?? "").Contains(AIInventoryRules.InvalidUseCorePhrase)
                    && AIPlanner.LastEndForTest.What.Contains("자동 식사로도 먹지 않음")
                    && AIPlanner.LastEndForTest.What.Contains("배고픔 안내에서 확인");

                // (ii) Adjacent [take Wood, use Wood] at step 1: accepted, ReceiveFailed blocks before walking (plan_step_failed, immediate retryAt==now).
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 20f;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 21f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 21f);
                bool pairStep1Blocked = AIPlanner.Applied == 1 && string.IsNullOrEmpty(AIPlanner.RejectedForTest)
                    && !AIGoals.Goal.IsReal && AIPlanner.Cur.Plan.IsHeld
                    && AIPlanner.LastEndForTest?.Outcome == "blocked"
                    && AIPlanner.LastEndForTest?.Trigger == "plan_step_failed"
                    && (AIPlanner.LastEndForTest?.What ?? "").Contains(AIInventoryRules.InvalidUseCorePhrase)
                    && AIPlanner.LastEndForTest.What.Contains("꺼내지 않고 막힘")
                    && AIPlanner.PendingTriggerForTest == "plan_step_failed"
                    && Math.Abs(AIPlanner.RetryAtForTest - 21f) < 0.01f;

                // (iii) Repeat identical [take Wood, use Wood] within 30s (queue=true path): unified policy reports immediately (retryAt==now, no 30s report delay); higher-priority host_said not overwritten.
                Time.realtimeSinceStartup = 22f;
                QueueAnswer(SetGoalJson(2, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.TickPending(Harness.World, Harness.Player, 22f);
                Time.realtimeSinceStartup = 23f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 23f);
                bool repeatImmediateQueued = AIPlanner.Applied == 2 && string.IsNullOrEmpty(AIPlanner.RejectedForTest)
                    && AIPlanner.Cur.Plan.IsHeld
                    && AIPlanner.PendingTriggerForTest == "plan_step_failed"
                    && Math.Abs(AIPlanner.RetryAtForTest - 23f) < 0.01f;

                // Higher-priority waiting host_said is preserved when a repeated invalid-use block fires.
                Time.realtimeSinceStartup = 24f;
                QueueAnswer(SetGoalJson(3, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                AIPlanner.SetPendingTriggerForTest("host_said");
                AIPlanner.RetryAtForTest = 25f;
                Time.realtimeSinceStartup = 24.5f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 24.5f);
                bool repeatPreservedHost = AIPlanner.PendingTriggerForTest == "host_said" && Math.Abs(AIPlanner.RetryAtForTest - 25f) < 0.01f;

                // (iv) Standalone `take Wood` (no `use` after): accepted and starts GoalKind.Take normally.
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 30f;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"goal\":{\"do\":\"take\",\"item\":\"Wood\",\"count\":1}"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 31f);
                bool standaloneTakeOk = AIPlanner.Applied == 1 && AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Take && AIGoals.Goal.item == ObjectID.Wood;

                // (v) Multi-step [store CopperOre, take Wood, use Wood]: step 1 starts; advancing to step 2 blocks in PreparePlannedStep
                // BEFORE ShareBeforeStep/DeferReturnBefore (NU-C3); 2nd submission within 30s (queue=false path) reports immediately without 30s delay.
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 40f;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"store\",\"item\":\"CopperOre\",\"count\":1},{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 41f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 41f);
                bool step1StoreStarted = AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Store;
                AIInventory.Observed = true;
                Time.realtimeSinceStartup = 42f;
                AIGoals.CheckDone(Harness.World, Harness.Player, 42f);
                AIPlanner.ShareBeforeCallsForTest = 0; AIPlanner.DeferReturnBeforeCallsForTest = 0;
                // Queue the 2nd identical multi-step answer BEFORE TickNextStep sends report #2 on step-2 block.
                QueueAnswer(SetGoalJson(2, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"store\",\"item\":\"CopperOre\",\"count\":1},{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                Time.realtimeSinceStartup = 42.1f;
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 42.1f);
                bool step2BlockedBeforeWalk = !AIGoals.Goal.IsReal && AIPlanner.Cur.Plan.IsHeld
                    && AIPlanner.ShareBeforeCallsForTest == 0 && AIPlanner.DeferReturnBeforeCallsForTest == 0
                    && AIPlanner.LastEndForTest?.Outcome == "blocked"
                    && AIPlanner.LastEndForTest?.Trigger == "plan_step_failed"
                    && (AIPlanner.LastEndForTest?.What ?? "").Contains(AIInventoryRules.InvalidUseCorePhrase)
                    && AIPlanner.LastEndForTest.What.Contains("꺼내지 않고 막힘");

                // 2nd submission of [store CopperOre, take Wood, use Wood] within 30s (queue=false): step-2 block dispatches report immediately.
                Time.realtimeSinceStartup = 43f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 43f);
                bool step1RepeatStarted = AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Store;
                AIInventory.Observed = true;
                Time.realtimeSinceStartup = 44f;
                AIGoals.CheckDone(Harness.World, Harness.Player, 44f);
                Time.realtimeSinceStartup = 44.1f;
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 44.1f);
                bool multiStepRepeatImmediate = !AIGoals.Goal.IsReal && AIPlanner.Cur.Plan.IsHeld
                    && AIPlanner.HasInFlightForTest;

                // (vi) NU-C2: When no known chest exists (CheckGoal returns "지정 범위에 알고 있는 상자가 없음"),
                // [take Wood, use Wood] is STILL accepted and blocked immediately via ReceiveFailed, while standalone take Wood & bad-form take are refused.
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 50f;
                AIPlanner.TestCheckGoalHook = (d, item, count) => d == "take" ? "지정 범위에 알고 있는 상자가 없음" : null;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 51f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 51f);
                bool unknownChestPairBlocked = AIPlanner.Applied == 1 && string.IsNullOrEmpty(AIPlanner.RejectedForTest)
                    && AIPlanner.Cur.Plan.IsHeld && AIPlanner.LastEndForTest?.Trigger == "plan_step_failed"
                    && (AIPlanner.LastEndForTest?.What ?? "").Contains(AIInventoryRules.InvalidUseCorePhrase)
                    && AIPlanner.LastEndForTest.What.Contains("꺼내지 않고 막힘");

                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 55f;
                AIPlanner.TestCheckGoalHook = (d, item, count) => d == "take" ? "지정 범위에 알고 있는 상자가 없음" : null;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"goal\":{\"do\":\"take\",\"item\":\"Wood\",\"count\":1}"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 56f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 56f);
                bool unknownChestSoloTakeRefused = AIPlanner.RejectedForTest?.Contains("지정 범위에 알고 있는 상자가 없음") == true;

                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 58f;
                AIPlanner.TestCheckGoalHook = (d, item, count) => d == "take" ? "지정 범위에 알고 있는 상자가 없음" : null;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":0},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 59f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 59f);
                bool badFormPairRefused = !string.IsNullOrEmpty(AIPlanner.RejectedForTest) && !AIPlanner.Cur.Plan.IsHeld;

                // (vii) Unified AIPlanHold keep: 2nd block reports immediately; 3rd block keep resumes after RepeatWaitSeconds (30s).
                Harness.Reset(); SeedUseInfo(); AIPlanner.Auto = true; Time.realtimeSinceStartup = 60f;
                QueueAnswer(SetGoalJson(1, AIBrain.GoalRevision, "\"plan\":[{\"do\":\"take\",\"item\":\"Wood\",\"count\":1},{\"do\":\"use\",\"item\":\"Wood\"}]"));
                AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
                Time.realtimeSinceStartup = 61f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 61f);
                QueueAnswer($"{{\"ok\":true,\"answer\":{{\"decision\":\"keep\",\"for\":{{\"report\":2,\"goal_rev\":{AIBrain.GoalRevision}}},\"why\":\"retry keep 2\"}}}}");
                Time.realtimeSinceStartup = 62f;
                AIPlanner.TickPending(Harness.World, Harness.Player, 62f);
                Time.realtimeSinceStartup = 62.5f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 62.5f);
                QueueAnswer($"{{\"ok\":true,\"answer\":{{\"decision\":\"keep\",\"for\":{{\"report\":3,\"goal_rev\":{AIBrain.GoalRevision}}},\"why\":\"retry keep 3\"}}}}");
                Time.realtimeSinceStartup = 63f;
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 63f);
                bool keep2Immediate = AIPlanner.Cur.Plan.IsHeld && AIPlanner.HasInFlightForTest && AIPlanner.LastEndForTest?.Nth == 2;
                Time.realtimeSinceStartup = 63.5f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 63.5f);
                QueueAnswer($"{{\"ok\":true,\"answer\":{{\"decision\":\"keep\",\"for\":{{\"report\":4,\"goal_rev\":{AIBrain.GoalRevision}}},\"why\":\"retry keep 4\"}}}}");
                Time.realtimeSinceStartup = 64f;
                AIPlanner.TickNextStep(Harness.World, Harness.Player, 64f);
                Time.realtimeSinceStartup = 64.5f;
                AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 64.5f);
                bool keep3Delayed30s = AIPlanner.Cur.Plan.IsHeld && AIPlanner.LastEndForTest?.Nth == 3
                    && AIPlanner.Cur.Plan.Held != null && Math.Abs(AIPlanner.Cur.Plan.Held.ResumeAt - (64f + AIPlanHoldRules.RepeatWaitSeconds)) < 0.01f;

                check(standaloneAccepted && standaloneBlocked && pairStep1Blocked && repeatImmediateQueued && repeatPreservedHost && standaloneTakeOk
                    && step1StoreStarted && step2BlockedBeforeWalk && step1RepeatStarted && multiStepRepeatImmediate
                    && unknownChestPairBlocked && unknownChestSoloTakeRefused && badFormPairRefused && keep2Immediate && keep3Delayed30s,
                    $"F1/F2 non-usable use execution: solo={standaloneAccepted}/{standaloneBlocked}, pair1={pairStep1Blocked}, repeatQ={repeatImmediateQueued}/{repeatPreservedHost}, takeSolo={standaloneTakeOk}, step2={step1StoreStarted}/{step2BlockedBeforeWalk}, multiRep={step1RepeatStarted}/{multiStepRepeatImmediate}, noChest={unknownChestPairBlocked}/{unknownChestSoloTakeRefused}/{badFormPairRefused}, keep={keep2Immediate}/{keep3Delayed30s}");
            }
            finally
            {
                PugDatabase.ResetForTest();
            }
        }

        // 10) JD6-6: Non-combat EatSkill cancelled on sleep/use accept (0 unsent secondary, no 3s hang); combat EatSkill kept; ReplanPending defers general Blocked only
        {
            // (a) Non-combat EatSkill cancelled on sleep & use accept; same-frame input dropped via ShouldDropFrameInput
            foreach (var directKind in new[] { GoalKind.Sleep, GoalKind.Use })
            {
                Harness.Reset();
                AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:jd66#1");
                var nonCombatEat = new EatSkill(ObjectID.HeartBerry, combatOwned: false);
                AIBody.StartSkill(Harness.World, Harness.Player, nonCombatEat, 1f);
                int stopsBefore = AIBody.Stops;
                AIGoals.SetGoal(Harness.World, Harness.Player, directKind, directKind == GoalKind.Use ? ObjectID.HealingPotion : ObjectID.None, directKind == GoalKind.Use ? "HealingPotion" : "", directKind == GoalKind.Use ? 1 : 0, "llm:jd66#2");
                bool dropFrameInput = AIWalkStepRules.ShouldDropFrameInput(true, ReferenceEquals(AIBody.Current, nonCombatEat), AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running, false, AIBody.TailOn);
                check(nonCombatEat.Status == SkillStatus.Cancelled && AIBody.Current == null && AIBody.Stops == stopsBefore + 1 && dropFrameInput,
                    $"JD6-6 ({directKind}): non-combat EatSkill cancelled on accept and same-tick secondary input dropped");
            }
            // (b) Combat-owned EatSkill (or active combat) is preserved on sleep/use accept
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:jd66#3");
            var combatEat = new EatSkill(ObjectID.HeartBerry, combatOwned: true);
            AIBody.StartSkill(Harness.World, Harness.Player, combatEat, 1f);
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:jd66#4");
            bool combatEatKept = AIBody.Current == combatEat && combatEat.Status == SkillStatus.Running && AIBody.Stops == 0;

            // (c) ReplanPending defers CraftScriptCheckDirectDone (Blocked only, preserving DirectEnd) and ApplyDirectBlocked; Succeeded & step.stop NOT deferred
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:jd66#5");
            AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
            LoadPickApplyDirect(1f);
            AIBody.Stop(Harness.World, Harness.Player, 2f, "중단");   // DirectEndKind.Blocked recorded
            AIPlanner.SetReplanPendingForTest(true);
            bool deferredBlocked = !AIGoals.CheckDone(Harness.World, Harness.Player, 2.5f)
                && AIGoals.Goal.IsReal && AIBrain.DirectEndForTest == DirectEndKind.Blocked && AIPlanner.EndReports == 0;
            AIPlanner.SetReplanPendingForTest(false);
            bool settledBlockedAfter = AIGoals.CheckDone(Harness.World, Harness.Player, 3.1f)
                && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.EndReports == 1;

            // Succeeded is NOT deferred by ReplanPending
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:jd66#6");
            AIBed.ScriptSleepRowHook = (_, __) => (SleepCand("sleep:1:1"), null);
            LoadPickApplyDirect(1f);
            ((SleepSkill)AIBody.Current).SawSleep = true;
            AIBody.Current.Status = SkillStatus.Done;
            AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
            AIPlanner.SetReplanPendingForTest(true);
            bool succeededNotDeferred = AIGoals.CheckDone(Harness.World, Harness.Player, 2.5f)
                && !AIGoals.Goal.IsReal && AIPlanner.LastEndForTest?.Outcome == "completed";

            // ApplyDirectBlocked defers if ReplanPending flips true between Pick and Apply
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:jd66#7");
            AIBed.ScriptSleepRowHook = (_, __) => (null, AIBedChoice.AllTaken);
            var noRowCands = AIBrain.LoadDirectRowsForTest(1f);
            AIBrain.PickCraftDirectForTest(1f, noRowCands);
            AIPlanner.SetReplanPendingForTest(true);
            AIBrain.ApplyCraftDirectForTest(1.1f);
            bool applyBlockedDeferred = AIGoals.Goal.IsReal && AIPlanner.EndReports == 0;
            AIPlanner.SetReplanPendingForTest(false);

            check(combatEatKept && deferredBlocked && settledBlockedAfter && succeededNotDeferred && applyBlockedDeferred,
                $"JD6-6 (combatEat={combatEatKept} defBlk={deferredBlocked} setBlk={settledBlockedAfter} succ={succeededNotDeferred} appDef={applyBlockedDeferred})");
        }

        // 11) JD6-7: Unstarted sleep missing bed emits bed absence once in why_ended with 0 duplicate ExecutionObserved/General (other general obs preserved)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Sleep, ObjectID.None, "", 0, "llm:jd67#1");
            AIBed.ScriptSleepRowHook = (_, __) => (null, AIBedChoice.AllTaken);
            AIBrain.ObserveExecution("다른 일반 관측 사실", notifyUpper: true);
            var prep = new AIBrain.Preparation { Candidates = AIBrain.LoadDirectRowsForTest(1f), Observation = new AIObservation() };
            AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 1f, prep);
            AIBrain.ApplyCraftDirectForTest(1.1f);
            string body = AIPlanner.LastRequestBody ?? "";
            int bedMentionsInEvents = 0, otherGeneralInEvents = 0;
            string stepEndWhat = "";
            using (var doc = JsonDocument.Parse(body))
            {
                var rep = doc.RootElement.GetProperty("report");
                foreach (var se in TestExecInputs.TimelineItems(rep, "step_end"))
                    if (se.TryGetProperty("what", out var wEl)) stepEndWhat = wEl.GetString() ?? "";
                foreach (var s in TestExecInputs.TimelineEventTexts(rep))
                {
                    if (s.Contains(AIBedChoice.AllTaken)) bedMentionsInEvents++;
                    if (s.Contains("다른 일반 관측 사실")) otherGeneralInEvents++;
                }
                foreach (var s in TestExecInputs.TimelineTexts(rep, "execution_observation"))
                {
                    if (s.Contains("다른 일반 관측 사실")) otherGeneralInEvents++;
                }
            }
            check(!AIGoals.Goal.IsReal && stepEndWhat.Contains(AIBedChoice.AllTaken) && bedMentionsInEvents == 0 && otherGeneralInEvents == 1,
                $"JD6-7 sleep absence reported once in timeline step_end.what with 0 duplicate General event and other General preserved (what={stepEndWhat}, bedEv={bedMentionsInEvents}, otherEv={otherGeneralInEvents})");
        }

        // 12) Host /ai goal Korean multi-word parsing, homonym rejection, and TryItemPublic purity
        {
            var prevLookup = AIGoals.HostKoreanItemLookup;
            try
            {
                var exact = new Dictionary<string, List<(string idName, string displayName)>>(StringComparer.OrdinalIgnoreCase)
                {
                    ["원기 베리"] = new List<(string, string)> { ("HeartBerry", "원기 베리") },
                    ["구리 광석"] = new List<(string, string)> { ("CopperOre", "구리 광석") },
                    ["구리 곡괭이"] = new List<(string, string)> { ("CopperMiningPick", "구리 곡괭이") },
                    ["이끼 블록"] = new List<(string, string)> { ("WallDirtBlock", "이끼 블록"), ("Wood", "이끼 블록") },
                };
                var compact = new Dictionary<string, List<(string idName, string displayName)>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in exact) compact[AIHostItemNames.NormalizeKoreanKey(kv.Key)] = kv.Value;
                AIGoals.HostKoreanItemLookup = q => AIHostItemNames.LookupKoreanMap(q, exact, compact);

                // TryItemPublic stays strictly 4 aliases + declared English ObjectID even when host Korean lookup is wired.
                bool publicPure = !AIGoals.TryItemPublic("원기 베리", out _, out _)
                    && !AIGoals.TryItemPublic("원기베리", out _, out _)
                    && AIGoals.TryItemPublic("구리", out var aliasId, out _) && aliasId == ObjectID.CopperOre
                    && AIGoals.TryItemPublic("HeartBerry", out var engId, out _) && engId == ObjectID.HeartBerry;
                check(publicPure, "LH-exec-1: AIGoals.TryItemPublic ignores host Korean lookup while keeping aliases and declared ObjectID");

                // /ai goal 원기 베리 3 -> Gather HeartBerry x3 more
                Harness.Reset();
                AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "원기", "베리", "3" });
                check(AIGoals.Goal.kind == GoalKind.Gather && AIGoals.Goal.item == ObjectID.HeartBerry && AIGoals.Goal.count == 3 && AIGoals.Goal.countIs == AIGoalCount.More,
                    $"LH-exec-2: HandleGoalCommand '/ai goal 원기 베리 3' sets Gather HeartBerry x3 more (got {AIGoals.Goal.kind}/{AIGoals.Goal.item}/{AIGoals.Goal.count}/{AIGoals.Goal.countIs})");

                // /ai goal 구리 광석 5 합계 -> Gather CopperOre x5 total
                Harness.Reset();
                AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "구리", "광석", "5", "합계" });
                check(AIGoals.Goal.kind == GoalKind.Gather && AIGoals.Goal.item == ObjectID.CopperOre && AIGoals.Goal.count == 5 && AIGoals.Goal.countIs == AIGoalCount.Total,
                    $"LH-exec-3: HandleGoalCommand '/ai goal 구리 광석 5 합계' sets Gather CopperOre x5 total (got {AIGoals.Goal.kind}/{AIGoals.Goal.item}/{AIGoals.Goal.count}/{AIGoals.Goal.countIs})");

                // /ai goal 만들기 구리 곡괭이 2 -> Craft CopperMiningPick x2 more
                Harness.Reset();
                AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "만들기", "구리", "곡괭이", "2" });
                check(AIGoals.Goal.kind == GoalKind.Craft && AIGoals.Goal.item == ObjectID.CopperMiningPick && AIGoals.Goal.count == 2 && AIGoals.Goal.countIs == AIGoalCount.More,
                    $"LH-exec-4: HandleGoalCommand '/ai goal 만들기 구리 곡괭이 2' sets Craft CopperMiningPick x2 (got {AIGoals.Goal.kind}/{AIGoals.Goal.item}/{AIGoals.Goal.count})");

                // /ai goal 이끼 블록 2 -> rejected (no goal set, reply mentions both ObjectIDs)
                Harness.Reset();
                AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "이끼", "블록", "2" });
                bool ambRej = !AIGoals.Goal.IsReal && Harness.Trace.Exists(r => r.Contains("WallDirtBlock") && r.Contains("Wood"));
                check(ambRej, "LH-exec-5: HandleGoalCommand rejects homonym Korean item with candidate ObjectIDs");

                // /ai goal 구리 없는단어 -> rejected (no goal set)
                Harness.Reset();
                AIGoals.HandleGoalCommand(Harness.World, Harness.Player, new[] { "/ai", "goal", "구리", "없는단어" });
                check(!AIGoals.Goal.IsReal, "LH-exec-6: HandleGoalCommand rejects unrecognized trailing word after alias instead of setting count=1");
            }
            finally
            {
                AIGoals.HostKoreanItemLookup = prevLookup;
            }
        }
    }
}
