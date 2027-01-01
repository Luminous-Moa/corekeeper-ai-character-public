// Farm script boundary verification on real verbatim-extracted production code:
// CompletePreparationSteps -> StepScriptPickSafe -> FarmScriptPickSafe/Pick/Apply,
// FarmScriptOnStarting/OnGoalEnded/CombatAway, TrackFarmWalkForward/IsFarmWalkingForward,
// AIFarm.SeederPatchPredicate, AIFarm.ScriptPlantSeedFor, and RecordAreaVerdictForScript -> AreaVerdictFor.
using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Entities;
using Unity.Mathematics;

public static class FarmBoundaryTests
{
    static List<string> SentEvents(string body)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(body)) return list;
        using (var doc = JsonDocument.Parse(body))
        {
            var root = doc.RootElement.TryGetProperty("report", out var rep) ? rep : doc.RootElement;
            list.AddRange(TestExecInputs.TimelineEventTexts(root));
        }
        return list;
    }
    static AIBrain.Preparation MakePrep(List<AICandidate> cands, AIBrain.FarmBuildBox box = null, float now = 0f)
    {
        return new AIBrain.Preparation
        {
            Observation = new AIObservation { time = now, pos = AIBody.PosValue, health = 100, maxHealth = 100, hunger = 80 },
            Candidates = cands ?? new List<AICandidate>(),
            Trigger = "test",
            GoalRevision = AIBrain.Revision,
            FarmBox = box,
        };
    }

    static void CountedPlantGround(Action<bool, string> check)
    {
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 1, "llm:g#plant", "farm", -1, -1, "plant");
        var tile = new int2(-4, -6);
        var snap = new AIFarm.Snap { plan = new FarmPlanView() };
        snap.plan.SeedOf[(tile.x, tile.y)] = "HeartBerrySeed";
        snap.field.Add(tile);
        snap.bare.Add(tile);
        AIFarm.SetScriptPlantSeed("SeedB");
        AIFarmSeedGround.MismatchGroundAt = (seed, t) => seed == ObjectID.HeartBerrySeed && t.Equals(tile) ? "Stone" : null;
        var box = new AIBrain.FarmBuildBox { Snap = snap, PlantCandidates = new List<int2> { tile }, EligibleCount = 1 };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, MakePrep(new List<AICandidate>(), box, 10f));
        var pick = AIBrain.FarmLastDecisionForTest;
        check(pick.Kind == FarmPickKind.Block && pick.BlockedKind == StepWhy.GroundMismatch
            && pick.WriteEmptyAct && pick.EmptyActCode == "0" && box.GroundCuts.Tiles.Count == 1 && AIFarm.EmptyActRecorded == 0,
            "Counted itemless planting reports its mismatched planned tile before recording the failure");
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 10.1f);
        check(AIFarm.EmptyActRecorded == 1 && AIPlanner.LastEndForTest?.Cls == AIStepResult.ClsOf(StepWhy.GroundMismatch),
            "Counted planting writes the ground failure once on application");
    }

    static void HeldGroundWords(Action<bool, string> check)
    {
        var cuts = new AIFarm.PlantGroundCuts();
        cuts.Add(ObjectID.HeartBerrySeed, new List<string> { "Dirt" }, new List<(int, int, string)> { (3, 3, "Crystal"), (4, 3, "Crystal") });
        string Describe(List<int2> mine)
        {
            var visible = cuts.Within(mine);
            if (visible.Groups.Count == 0) return "";
            var group = visible.Groups[0];
            return AIFarmGroundWords.Note(group.tiles.Count, new Dictionary<string, int> { ["Crystal"] = group.tiles.Count },
                group.seed.ToString(), group.grounds, null, null, AIFarmGroundWords.PlanRoom);
        }
        var empty = new List<(int x, int y, string ground)>();
        string held = AIFarmGroundWords.EmptyWords(empty, null, null, 2, Describe);
        empty.Add((3, 3, "Crystal"));
        string mixed = AIFarmGroundWords.EmptyWords(empty, null, null, 2, Describe);
        check(held == "빈 밭 칸 0, 씨앗 가방 2" && mixed.Contains("빈 밭 칸 1, 씨앗 가방 2, 빈 칸 1칸은 Crystal")
            && cuts.Tiles.Count == 2 && cuts.Groups[0].tiles.Count == 2,
            "Held plots stay in the full verdict but are omitted from the empty plot description");
    }

    public static void Run(Action<bool, string> check)
    {
        CountedPlantGround(check);
        HeldGroundWords(check);
        // 1. Only the selected plant row is armed, then consumed once by the real application path.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#0", null, -1, -1, "plant");
        var ctrlPlant = new AICandidate { kind = "farm", key = "farm:plant:1,1" };
        var ctrlBox = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap(), SuppliedActionCount = 1 };
        ctrlBox.MetaByKey[ctrlPlant.key] = new AIBrain.FarmRowMeta { Role = FarmRole.Plant, SeedId = "HeartBerrySeed" };
        ctrlBox.SuppliedFarmKeys.Add(ctrlPlant.key);
        var ctrlPrep = MakePrep(new List<AICandidate> { ctrlPlant }, ctrlBox, 10f);
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, ctrlPrep);
        bool selectedPlant = AIBrain.FarmLastDecisionForTest?.Kind == FarmPickKind.Action
            && AIBrain.FarmPendingPickForTest == ctrlPlant && AIBody.Current == null;
        AIBrain.ApplyPicksForTest(10.1f);
        var started = AIBody.Current;
        AIBrain.ApplyPicksForTest(10.2f);
        check(selectedPlant && started is FarmSkill && started.Key == ctrlPlant.key && AIBody.Current == started
            && !AIBrain.HasPendingChoices && !AIBrain.FarmStartArmedForTest,
            "farm selection starts the selected row once and consumes its metadata");

        // Transfer control before applying the next pick.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#0", null, -1, -1, "plant");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, ctrlPrep);
        bool armed = AIBrain.FarmPendingPickForTest == ctrlPlant;
        AITestControl.Held = true;
        AIBrain.ApplyPicksForTest(10.1f);
        check(armed && AIBrain.FarmScriptGoal && !AIBrain.FarmScriptInCharge && !AIBrain.HasPendingChoices
            && !AIBrain.FarmStartArmedForTest && AIBody.Current == null, "host control discards the selected farm row before start (the farm goal stays the goal, the script not in charge)");

        // 1b. Owned Follow goal dispatches through real CompletePreparationSteps -> MoveScriptPickSafe.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "host");
        var followPrep = MakePrep(new List<AICandidate>
        {
            new AICandidate { value = "1", kind = "follow", key = "follow:2", progress = true },
            new AICandidate { value = "2", kind = "wait", key = "wait" },
        }, null, 10f);
        followPrep.FollowHost = new AIBrain.FollowHostState
        {
            Known = true, Visible = true, Alive = true, Near = false,
            Key = "follow:2", Label = "Luminous", X = 12f, Y = 0f,
        };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, followPrep);
        check(AIBrain.MoveLastDecisionForTest != null
            && AIBrain.MoveLastDecisionForTest.Rule == "M-호스트따라가기",
            $"follow dispatch picks the host row (rule={AIBrain.MoveLastDecisionForTest?.Rule})");

        // 1c. MoveScriptPickSafe exception seal: when body is running commit A, restores A after B-mutation,
        //     exactly one matching event on errors 3..5, and an unapplied commit mismatching the body is cleared.
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "host");
        AIPlanner.Cur.Delivery = null; AIPlanner.Cur.Inbox.Clear(); AIPlanner.LastRequestBody = null;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, followPrep);
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 10.1f);
        bool commitASet = AIBrain.MoveStateForTest != null && AIBrain.MoveStateForTest.CommitKey == "follow:2"
            && AIBrain.MoveStateForTest.CommitRunKey == "follow:2"
            && AIBrain.MoveStateForTest.CommitCat == MoveRunState.CatFollow
            && AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running && AIBody.Current.Key == "follow:2";
        AIApproachRules.BeforeFacts = () =>
        {
            var st = AIBrain.MoveStateForTest;
            st.CommitKey = "exit:9,9"; st.CommitRunKey = "travel:area:1:9,9"; st.CommitCat = MoveScriptState.CatExplore; st.CommitAt = UnityEngine.Time.realtimeSinceStartup;
            throw new InvalidOperationException("injected move pick boom");
        };
        bool restored1 = false, retry2 = false, replanAt3 = false, noDupAt45 = false;
        string e3Diag = "";
        for (int attempt = 1; attempt <= 5; attempt++)
        {
            UnityEngine.Time.frameCount++;
            AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f + attempt, followPrep);
            if (attempt == 1)
                restored1 = AIBrain.MoveStateForTest.CommitKey == "follow:2" && AIBrain.MoveStateForTest.CommitCat == MoveRunState.CatFollow
                    && AIBrain.MoveConsecutiveErrorsForTest == 1 && AIPlanner.Replans == 0 && AIBrain._needCall;
            if (attempt == 2)
                retry2 = AIBrain.MoveStateForTest.CommitKey == "follow:2" && AIBrain.MoveConsecutiveErrorsForTest == 2 && AIPlanner.Replans == 0 && AIBrain._needCall;
            if (attempt == 3)
            {
                var evs3 = SentEvents(AIPlanner.LastRequestBody);
                e3Diag = $"bodyLen={(AIPlanner.LastRequestBody ?? "").Length},evs={string.Join("|", evs3)}";
                int matchCount3 = evs3.FindAll(s => s.Contains("스크립트 내부 예외 3회 반복")).Count;
                replanAt3 = AIBrain.MoveStateForTest.CommitKey == "follow:2" && AIBrain.MoveConsecutiveErrorsForTest == 3
                    && AIBrain.MoveErrorReportedForTest && AIPlanner.Replans == 1 && !AIBrain._needCall
                    && matchCount3 == 1;
                // Clear delivery so ReplanPending becomes false before attempts 4 and 5.
                AIPlanner.Cur.Delivery = null; AIPlanner.Cur.Inbox.Clear();
            }
            if (attempt == 5)
                noDupAt45 = AIBrain.MoveStateForTest.CommitKey == "follow:2" && AIBrain.MoveConsecutiveErrorsForTest == 5
                    && AIBrain.MoveErrorReportedForTest && AIPlanner.Replans == 1;
        }
        // Unapplied commit B while body still runs A -> exception must NOT restore B (must clear commit).
        AIBrain.MoveStateForTest.CommitKey = "dig:9,9";
        AIBrain.MoveStateForTest.CommitRunKey = "dig:9,9";
        AIBrain.MoveStateForTest.CommitCat = MoveScriptState.CatExplore;
        AIApproachRules.BeforeFacts = () => throw new InvalidOperationException("unapplied B mismatch boom");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 20f, followPrep);
        bool mismatchCleared = AIBrain.MoveStateForTest.CommitKey == "" && AIBrain.MoveStateForTest.CommitRunKey == "";
        // Unapplied commit B while body is idle -> exception must clear commit too.
        AIBody.Current = null;
        AIBrain.MoveStateForTest.CommitKey = "dig:8,8";
        AIBrain.MoveStateForTest.CommitRunKey = "dig:8,8";
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 21f, followPrep);
        bool idleCleared = AIBrain.MoveStateForTest.CommitKey == "" && AIBrain.MoveStateForTest.CommitRunKey == "";
        AIApproachRules.BeforeFacts = null;
        check(commitASet && restored1 && retry2 && replanAt3 && noDupAt45 && mismatchCleared && idleCleared,
            $"move pick exception seal: live commitA restored, unapplied B cleared, 1 replan across 3..5 errors (init={commitASet}, e1={restored1}, e2={retry2}, e3={replanAt3}, e5={noDupAt45}, mismatchClr={mismatchCleared}, idleClr={idleCleared}, {e3Diag})");

        // 1d. Follow finite 1-time reporting through real MoveScriptApply -> AIPlanner.RequestReplan -> MarkFollowReported:
        //     dropped Apply preserves first report; after send, 240s+ elapsed adds 0 reports.
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "host");
        AIPlanner.Cur.Delivery = null; AIPlanner.Cur.Inbox.Clear(); AIPlanner.LastRequestBody = null;
        AIBrain.Preparation MakeUnknownFollowPrep(float t)
        {
            var p = MakePrep(new List<AICandidate> { new AICandidate { value = "1", kind = "wait", key = "wait" } }, null, t);
            p.FollowHost = new AIBrain.FollowHostState { Alive = true };
            return p;
        }
        // Pick at t=10, drop before Apply via combat -> first report must NOT be lost.
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 10f, MakeUnknownFollowPrep(10f));
        AIBrain.SetCombatForTest(true);
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 10.1f);
        AIBrain.SetCombatForTest(false);
        bool droppedNoReport = AIPlanner.Replans == 0;
        // Retry at t=15 -> Apply sends exactly 1 report into real AIPlanner report event queue.
        UnityEngine.Time.frameCount++;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 15f, MakeUnknownFollowPrep(15f));
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 15.1f);
        var sentFollowEvs = SentEvents(AIPlanner.LastRequestBody);
        int followMatchCount = sentFollowEvs.FindAll(s => s.Contains("따라가기: 호스트 위치를 알 수 없음")).Count;
        bool firstReportSent = AIPlanner.Replans == 1 && followMatchCount == 1;
        string d1Diag = $"bodyLen={(AIPlanner.LastRequestBody ?? "").Length},evs={string.Join("|", sentFollowEvs)}";
        // Clear pending delivery as if upper planner replied with keep, then run at t=140, t=260, t=380 (240s+ later).
        AIPlanner.Cur.Delivery = null; AIPlanner.Cur.Inbox.Clear();
        UnityEngine.Time.frameCount++;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 140f, MakeUnknownFollowPrep(140f));
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 140.1f);
        UnityEngine.Time.frameCount++;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 260f, MakeUnknownFollowPrep(260f));
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 260.1f);
        UnityEngine.Time.frameCount++;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 380f, MakeUnknownFollowPrep(380f));
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 380.1f);
        check(droppedNoReport && firstReportSent && AIPlanner.Replans == 1,
            $"follow finite report via real MoveScriptApply: drop preserves first ({droppedNoReport}), sent once ({firstReportSent}), 240s+ stays 1 (replans={AIPlanner.Replans}, {d1Diag})");

        // 1e. HostWatch key separation & apply transitions: WaitSkill -> HostWatch(A) -> HostWatch(B)
        //     returns ApplyNow at motion boundary, Hold mid-motion, and actually replaces Target on Apply.
        Harness.Reset();
        var hostA = new Entity { Index = 10 };
        var hostB = new Entity { Index = 20 };
        var cWaitPlain = new AICandidate { kind = "wait", key = "wait" };
        var cWaitA = new AICandidate { kind = "wait", key = "wait:host:10", entity = hostA };
        var cWaitB = new AICandidate { kind = "wait", key = "wait:host:20", entity = hostB };
        AIBrain.ApplyCandidate(cWaitPlain, 10f);
        var s0 = AIBody.Current;
        bool startedPlain = s0 is WaitSkill && s0.Key == "wait";
        var gateHoldA = AIRunGate.Decide(cWaitA.kind, cWaitA.key, 0, true, s0.Run, s0.Key, atBoundary: false, emergency: false);
        var gateNowA = AIRunGate.Decide(cWaitA.kind, cWaitA.key, 0, true, s0.Run, s0.Key, atBoundary: true, emergency: false);
        AIBrain.ApplyCandidate(cWaitA, 11f);
        var sA = AIBody.Current as HostWatchSkill;
        bool switchedToA = sA != null && sA.Key == "wait:host:10" && sA.Target == hostA;
        var gateHoldB = AIRunGate.Decide(cWaitB.kind, cWaitB.key, 0, true, sA.Run, sA.Key, atBoundary: false, emergency: false);
        var gateNowB = AIRunGate.Decide(cWaitB.kind, cWaitB.key, 0, true, sA.Run, sA.Key, atBoundary: true, emergency: false);
        var gateContB = AIRunGate.Decide(cWaitB.kind, cWaitB.key, 0, true, sA.Run, "wait:host:20", atBoundary: true, emergency: false);
        AIBrain.ApplyCandidate(cWaitB, 12f);
        var sB = AIBody.Current as HostWatchSkill;
        bool switchedToB = sB != null && sB.Key == "wait:host:20" && sB.Target == hostB;
        check(startedPlain && gateHoldA == AnswerOutcome.Hold && gateNowA == AnswerOutcome.ApplyNow && switchedToA
            && gateHoldB == AnswerOutcome.Hold && gateNowB == AnswerOutcome.ApplyNow && gateContB == AnswerOutcome.Continue && switchedToB,
            $"host watch apply transitions: plain={startedPlain}, holdA={gateHoldA}, nowA={gateNowA}, toA={switchedToA}, holdB={gateHoldB}, nowB={gateNowB}, toB={switchedToB}");

        // 2. Farm script Load exception: real CompletePreparationSteps -> real FarmScriptPickSafe -> 0 EndReports, StandRetry -> 3rd Block(Stalled).
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#1", null, -1, -1, "plant");
        var loadFailBox = new AIBrain.FarmBuildBox { LoadFailed = true, LoadError = "GroundFix boom" };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 20f, MakePrep(new List<AICandidate>(), loadFailBox, 20f));
        bool firstRetry = AIPlanner.EndReports == 0 && AIGoals.Goal.IsReal
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry;
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 20.1f);
        bool retryScheduled = AIBrain.RetryAtForTest > 20f && AIBrain._needCall;
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 22f, MakePrep(new List<AICandidate>(), loadFailBox, 22f));
        bool secondRetry = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry;
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 22.1f);
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 24f, MakePrep(new List<AICandidate>(), loadFailBox, 24f));
        check(firstRetry && secondRetry && retryScheduled && AIPlanner.EndReports == 0
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Block && AIBrain.FarmLastDecisionForTest.BlockedKind == StepWhy.Stalled,
            "farm boundary load exception: real CompletePreparationSteps -> 0 EndReports, StandRetry on 1st-2nd, Block(Stalled) on 3rd");

        // 3. Farm script Pick exception: real FarmScriptPickSafe catches exception from FarmScriptPick -> StandRetry.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "물 주기", 0, "llm:g#2", null, -1, -1, "water");
        AIApproachRules.BeforeFacts = () => throw new InvalidOperationException("injected pick failure");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 30f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox(), 30f));
        AIApproachRules.BeforeFacts = null;
        check(AIPlanner.EndReports == 0 && AIGoals.Goal.IsReal
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry && AIBrain.FarmStateForTest.ConsecutiveErrors == 1,
            "farm boundary pick exception: real FarmScriptPickSafe catches throw -> 0 EndReports, StandRetry");

        // 4. A partial load is retried without ending the goal.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:g#3", null, -1, -1, "hoe");
        var budBox = new AIBrain.FarmBuildBox { BudgetExhausted = true, Snap = new AIFarm.Snap() };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 40f, MakePrep(new List<AICandidate>(), budBox, 40f));
        bool budOk = AIPlanner.EndReports == 0 && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry;
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 40.1f);
        check(budOk && AIBrain.RetryAtForTest > 40.1f && AIGoals.Goal.IsReal,
            "farm partial load (BudgetExhausted) schedules a retry and preserves the goal");

        // 5b. Auto farm (mode "") whose field work waits for a missing hoe / water can: the real pick → FarmEndRule.Resolve → EndBlocked
        //     path ends the step blocked (NoItem) with the tool facts in its words and the chosen tools as its related items, one tool
        //     read a missing tool; a tool whose work the field does not have is not named.
        foreach (var (noHoe, noCan, name) in new[] { (true, false, "no hoe"), (false, true, "no water can"), (true, true, "neither") })
        {
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "농사", 0, "llm:g#tool", null, -1, -1, "");
            AIToolFacts.MissingFor = k => k == ToolKind.Hoe ? ("지금 만들 수 있는 가장 좋은 괭이: CopperHoe(만드는 곳 손) 재료 CopperBar 0/4 모자람 4", "CopperHoe")
                : ("지금 만들 수 있는 가장 좋은 물뿌리개: WaterCan(만드는 곳 손) 재료 CopperBar 1/5 모자람 4", "WaterCan");
            AIFarm.StallNoteResult = "할 수 있는 밭 일이 없음";
            var snapT = new AIFarm.Snap { Want = 3, SeedsAvail = true };
            var toolBox = new AIBrain.FarmBuildBox { HasHoe = !noHoe, HasCan = !noCan, Snap = snapT };
            AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 70f, MakePrep(new List<AICandidate>(), toolBox, 70f));
            AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 70.1f);
            var end = AIPlanner.LastEndForTest;
            string why = end?.EndWhy ?? "";
            var wantItems = new List<string>(); if (noHoe) wantItems.Add("CopperHoe"); if (noCan) wantItems.Add("WaterCan");
            check(!AIGoals.Goal.IsReal && end != null && end.Outcome == "blocked" && AIStepResult.ClsOf(StepWhy.NoItem) == end.Cls
                && why.Contains("할 수 있는 밭 일이 없음") && why.Contains("괭이 없음 — 지금 만들 수 있는 가장 좋은 괭이: CopperHoe") == noHoe
                && why.Contains("물뿌리개 없음 — 지금 만들 수 있는 가장 좋은 물뿌리개: WaterCan") == noCan
                && string.Join(",", end.RelatedItems) == string.Join(",", wantItems) && AIToolFacts.MissingCalls == wantItems.Count,
                $"farm auto {name}: blocked with the missing tool's facts and related items through the real pick and end (why='{why}', items={string.Join(",", end?.RelatedItems ?? new List<string>())}, cls={end?.Cls}, reads={AIToolFacts.MissingCalls})");
        }
        // With no tillable tile the room fact already supplies the shovel. No second lookup for a hoe.
        foreach (int count in new[] { 0, 1 })
        {
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "일구기", count, "llm:g#shovel", "farm", -1, -1, "hoe");
            int hoeReads = 0;
            AIToolFacts.MissingFor = kind =>
            {
                if (kind == ToolKind.Hoe) hoeReads++;
                return kind == ToolKind.Shovel ? ("지금 만들 수 있는 가장 좋은 삽: CopperShovel", "CopperShovel") : ("괭이 제작", "CopperHoe");
            };
            var shovelSnap = new AIFarm.Snap
            {
                plan = new FarmPlanView { GroundFixLeft = 11, GroundFixNoShovel = true, GroundFixBlockedWhy = "사용 가능한 삽이 없음" }
            };
            var shovelBox = new AIBrain.FarmBuildBox { Snap = shovelSnap, HasHoe = false };
            AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 75f, MakePrep(new List<AICandidate>(), shovelBox, 75f));
            string needed = string.Join(",", AIBrain.FarmNeedToolItemsForTest);
            AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 75.1f);
            var end = AIPlanner.LastEndForTest;
            string why = end?.EndWhy ?? "";
            check(end?.Outcome == "blocked" && end.Cls == AIStepResult.ClsOf(StepWhy.NoItem)
                && why.Contains("모두 삽 없음") && why.Contains("CopperShovel")
                && needed == "CopperShovel" && string.Join(",", end.RelatedItems) == needed
                && hoeReads == 0 && AIToolFacts.MissingCalls == 1,
                $"farm hoe count={count}: shovel facts and related item survive the block without another tool lookup ({why})");
        }
        // … the field has no hoe work (no plot worth digging): the stall block names no hoe
        {
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "농사", 0, "llm:g#tool2", null, -1, -1, "");
            AIToolFacts.MissingFor = k => ("x", k.ToString());
            AIFarm.StallNoteResult = "할 수 있는 밭 일이 없음";
            var noWorkBox = new AIBrain.FarmBuildBox { HasHoe = false, HasCan = true, Snap = new AIFarm.Snap { Want = 0 } };
            AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 80f, MakePrep(new List<AICandidate>(), noWorkBox, 80f));
            AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 80.1f);
            var end = AIPlanner.LastEndForTest;
            check(end != null && end.Outcome == "blocked" && !(end.EndWhy ?? "").Contains("괭이 없음") && end.RelatedItems.Count == 0 && AIToolFacts.MissingCalls == 0,
                $"farm auto: no hoe but no plot worth digging — the stall block names no tool (why='{end?.EndWhy}', reads={AIToolFacts.MissingCalls})");
        }

        // 6. Cancel / goal clear synchronously releases farm _retryAt without clobbering a later non-farm retry.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "심기", 0, "llm:g#5", null, -1, -1, "plant");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 60f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { BudgetExhausted = true, Snap = new AIFarm.Snap() }, 60f));
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 60.1f);
        bool retrySetBeforeEnd = AIBrain.RetryAtForTest > 60f;
        AIGoals.ClearGoal(new GoalEnd("cancelled", "cancelled", ""));
        bool retryClearedOnEnd = AIBrain.RetryAtForTest == 0f;
        // Verify another area's later _retryAt is not clobbered.
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "심기", 0, "llm:g#5b", null, -1, -1, "plant");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 62f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { BudgetExhausted = true, Snap = new AIFarm.Snap() }, 62f));
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 62.1f);
        AIBrain.RetryAtForTest = 999f;
        AIGoals.ClearGoal(new GoalEnd("cancelled", "cancelled", ""));
        bool laterRetryPreserved = AIBrain.RetryAtForTest == 999f;
        check(retrySetBeforeEnd && retryClearedOnEnd && laterRetryPreserved,
            "farm boundary goal end: clears farm _retryAt synchronously without clobbering a later retry");

        // 7. Combat takeover clears farm _retryAt via FarmScriptCombatAway (AICombatEvents.Taken handler) and resumes cleanly after combat.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "심기", 0, "llm:g#6", null, -1, -1, "plant");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 70f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { BudgetExhausted = true, Snap = new AIFarm.Snap() }, 70f));
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 70.1f);
        bool retrySetBeforeCombat = AIBrain.RetryAtForTest > 70f;
        AIBrain.SetCombatForTest(true);
        AIBrain.RunFarmCombatAwayForTest(AIAgent.Cur.Id);
        bool combatClearedRetry = !AIBrain.FarmScriptInCharge && AIBrain.RetryAtForTest == 0f;
        AIBrain.SetCombatForTest(false);
        var resumeBox = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap() };
        var resumePlant = new AICandidate { kind = "farm", key = "farm:plant:2,2" };
        resumeBox.MetaByKey[resumePlant.key] = new AIBrain.FarmRowMeta { Role = FarmRole.Plant, SeedId = "HeartBerrySeed" };
        resumeBox.SuppliedActionCount = 1;
        resumeBox.SuppliedFarmKeys.Add(resumePlant.key);
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 72f, MakePrep(new List<AICandidate> { resumePlant }, resumeBox, 72f));
        check(retrySetBeforeCombat && combatClearedRetry && AIBrain.FarmScriptInCharge
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action
            && AIBrain.FarmPendingPickForTest?.key == "farm:plant:2,2",
            "farm boundary combat takeover & return: FarmScriptCombatAway clears _retryAt, return picks farm Action");

        // 8. InventoryChoiceSurface retains direct farm/dig/root choices.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#7", null, -1, -1, "plant");
        var farmOrdinary = new List<AICandidate>
        {
            new AICandidate { kind = "farm", key = "farm:plant:1,2" },
            new AICandidate { kind = "dig", key = "dig:3,4" },
            new AICandidate { kind = "root", key = "root:2,2" },
        };
        var farmSurfaced = AIBrain.Surface(Harness.World, Harness.Player, new AIObservation(), farmOrdinary);
        check(farmSurfaced.Exists(c => c.key == "farm:plant:1,2") && farmSurfaced.Exists(c => c.key == "dig:3,4") && farmSurfaced.Exists(c => c.key == "root:2,2"),
            "farm boundary InventoryChoiceSurface: keeps direct farm/dig/root rows");

        // 9. Adopted seed vs candidate ranking + real RecordAreaVerdictForScript -> real AreaVerdictNote -> real EndGoal -> real AreaVerdictFor (DoneN=2, DoneM=3, ground_mismatch, plan held).
        //    SeedA is rank 1 in Build 2, but SeedB was actually started via FarmScriptOnStarting.
        //    Tile (3,1) Turf fits SeedA (0 mismatches) but mismatches SeedB (1 mismatch). Settlement MUST use SeedB -> 2/3 ground_mismatch!
        Harness.Reset();
        var order = new HostOrder { Id = 42, Text = "씨앗 심고 집에 돌아와", State = "따름", Source = "llm:gemini#42" };
        AIPlanner.Orders.Add(order, null);
        var planSteps = new List<PlanStep>
        {
            new PlanStep("farm", null, 0, "", -1, -1, "plant"),
            new PlanStep("home", null, 0, "", -1, -1, ""),
        };
        AIPlanner.ApplyPlanForTest(Harness.World, Harness.Player, 80f, planSteps, new List<HostOrder> { order }, "llm:gemini#42");
        // Build 1: SeedB starts via real FarmScriptOnStarting.
        var candB = new AICandidate { kind = "farm", key = "farm:plant:SeedB:1,1" };
        var metaB = new AIBrain.FarmRowMeta { Role = FarmRole.Plant, SeedId = "SeedB" };
        var box1 = new AIBrain.FarmBuildBox { SelectedPlantSeed = "SeedA", Snap = new AIFarm.Snap() };
        AIBrain.ArmFarmPendingStartForTest(candB, metaB, box1);
        AIBrain.FarmScriptOnStarting(Harness.World, Harness.Player, candB, new ProbeSkill(candB.key));
        // After planting 2 tiles of SeedB, 1 bare tile (3,1) remains: SeedA fits Turf, SeedB mismatches Turf!
        AILife.ConfirmedWorkCount = 2;
        AIFarmSeedGround.MismatchGroundAt = (seed, tile) => seed == ObjectID.SeedB && tile.x == 3 && tile.y == 1 ? "Turf" : null;
        var snap2 = new AIFarm.Snap();
        snap2.field.Add(new int2(1, 1));
        snap2.field.Add(new int2(2, 1));
        snap2.field.Add(new int2(3, 1));
        snap2.bare.Add(new int2(3, 1));
        // Build 2: SeedA is rank 1 again in box2.SelectedPlantSeed, yet adopted SeedB MUST govern settlement.
        var box2 = new AIBrain.FarmBuildBox { SelectedPlantSeed = "SeedA", Snap = snap2 };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 85f, MakePrep(new List<AICandidate>(), box2, 85f));
        bool pickedAreaVerdict = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.CompleteWithAreaVerdict;
        AIBrain.RunFarmApplyForTest(Harness.World, Harness.Player, 90f);
        var held = AIPlanner.Cur.Plan.Held;
        check(pickedAreaVerdict && !AIGoals.Goal.IsReal
            && held != null && held.Index == 0 && held.Steps.Count == 2
            && held.Result != null && held.Result.DoneN == 2 && held.Result.DoneM == 3
            && held.Result.Outcome == "blocked" && held.Result.Cls == "ground_mismatch"
            && AIPlanner.EndReports == 1,
            $"farm boundary adopted seed + real RecordAreaVerdictForScript -> AreaVerdictFor: picked={pickedAreaVerdict}, DoneN={held?.Result?.DoneN}, DoneM={held?.Result?.DoneM}, outcome={held?.Result?.Outcome}, cls={held?.Result?.Cls}");

        // 10. ScriptPlantSeedFor pre-adoption tile patch seed (not global Order[0]) and non-script non-interference.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#10", null, -1, -1, "plant");
        var fpOrder = new BasePlanFarm { Unix = 10, Total = 2 };
        fpOrder.Crops.Add(new BasePlanCrop { Seed = "SeedA", Tiles = 1 });
        fpOrder.Crops.Add(new BasePlanCrop { Seed = "SeedC", Tiles = 1 });
        fpOrder.Patches.Add(new BasePlanPatch { Seed = "SeedA", Runs = { (0, 0, 0) } });
        fpOrder.Patches.Add(new BasePlanPatch { Seed = "SeedC", Runs = { (4, 4, 4) } });
        var pvIn = new FarmPlanViewInput { Farm = fpOrder };
        pvIn.Seeds["SeedA"] = 5; pvIn.Bag["SeedA"] = 5;
        pvIn.Seeds["SeedC"] = 5; pvIn.Bag["SeedC"] = 5;
        pvIn.Tiles.Add(new FarmPlanTile { X = 0, Y = 0, Seed = "SeedA", InView = true, Tilled = true, Mine = true });
        pvIn.Tiles.Add(new FarmPlanTile { X = 4, Y = 4, Seed = "SeedC", InView = true, Tilled = true, Mine = true });
        var pvOrder = FarmPlanView.Make(pvIn);
        var snapPatch = new AIFarm.Snap { plan = pvOrder };
        // Before any adoption, tile (4,4) has patch SeedC even though Order[0] is SeedA.
        string tilePatchSeed = AIFarm.ScriptPlantSeedFor(AIGoals.Goal, snapPatch, new List<int2> { new int2(4, 4) }, "SeedA");
        // When script is NOT in charge (e.g., combat or non-farm), ScriptPlantSeedFor must return "".
        AIFarm.SetScriptPlantSeed("SeedB");
        AIBrain.SetCombatForTest(true);
        string nonScriptSeed = AIFarm.ScriptPlantSeedFor(AIGoals.Goal, snapPatch, new List<int2> { new int2(4, 4) }, "SeedA");
        AIBrain.SetCombatForTest(false);
        check(pvOrder.Order.Count >= 2 && pvOrder.Order[0] == "SeedA" && tilePatchSeed == "SeedC" && nonScriptSeed == "",
            $"farm boundary ScriptPlantSeedFor: pre-adoption tile patch='{tilePatchSeed}' (Order[0]='{(pvOrder.Order.Count > 0 ? pvOrder.Order[0] : "")}'), non-script='{nonScriptSeed}'");

        // 11. Seeder PlanRequired execution attribute + partial size buffer non-promotion + plan key & direct planNow check.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Follow, ObjectID.None, "", 0, "host");
        AIBasePlan.FarmPlanExistsOrPendingResult = true;
        AIBasePlan.FarmPlanAtResult = null; // outside main base
        var otherGoalSel = new AIFarm.Selection { Mode = "plant", Seeder = true, PlanRequired = false };
        otherGoalSel.SeedItems.Add(new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed });
        var predOtherGoal = AIFarm.SeederPatchPredicate(Harness.World, Harness.Player, otherGoalSel);
        var farmPlanSel = new AIFarm.Selection { Mode = "plant", Seeder = true, PlanRequired = true };
        farmPlanSel.SeedItems.Add(new ContainedObjectsBuffer { objectID = ObjectID.HeartBerrySeed });
        var predPlanMissing = AIFarm.SeederPatchPredicate(Harness.World, Harness.Player, farmPlanSel);
        bool planReqMatrix = !FarmPlanView.SeederPlanRequired(false, false, false, false, true)
            && !FarmPlanView.SeederPlanRequired(true, true, true, true, true)
            && FarmPlanView.SeederPlanRequired(true, false, false, true, true)
            && FarmPlanView.SeederPlanRequired(true, false, true, false, false);
        // Partial buffer read refuses exact range promotion; 1x1 fixed and complete read succeed.
        bool partialBufRefused = !AIToolSize.ResolveRange(3, prefabRead: true, resizable: true, bufferRead: false, variation: -1, out int kPart) && kPart == -1;
        bool unreadPrefabRefused = !AIToolSize.ResolveRange(3, prefabRead: false, resizable: false, bufferRead: true, variation: 0, out int kPre) && kPre == -1;
        bool fixed1x1Ok = AIToolSize.ResolveRange(1, prefabRead: false, resizable: false, bufferRead: false, variation: -1, out int k1) && k1 == 1;
        bool fullReadOk = AIToolSize.ResolveRange(3, prefabRead: true, resizable: true, bufferRead: true, variation: 1, out int k2) && k2 == 2;
        // Direct planNow check + StructuralKey detects BaseId, recUnix, and middle run differences.
        var fKey1 = new BasePlanFarm { Unix = 100, Total = 6 };
        fKey1.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6 });
        fKey1.Patches.Add(new BasePlanPatch { Seed = "HeartBerrySeed", Runs = { (0, 0, 1), (0, 1, 1), (0, 2, 1) } });
        var fKey2 = new BasePlanFarm { Unix = 100, Total = 6 };
        fKey2.Crops.Add(new BasePlanCrop { Seed = "HeartBerrySeed", Tiles = 6 });
        fKey2.Patches.Add(new BasePlanPatch { Seed = "HeartBerrySeed", Runs = { (0, 0, 1), (2, 1, 3), (0, 2, 1) } });
        bool keyDiffs = FarmPlanView.StructuralKey(fKey1, null, "baseA", 10) != FarmPlanView.StructuralKey(fKey1, null, "baseB", 10)
            && FarmPlanView.StructuralKey(fKey1, null, "baseA", 10) != FarmPlanView.StructuralKey(fKey1, null, "baseA", 11)
            && FarmPlanView.StructuralKey(fKey1, null, "baseA", 10) != FarmPlanView.StructuralKey(fKey2, null, "baseA", 10);
        var planNowDirect = new AIBasePlan.FarmPlanNow { BaseId = "baseA", RecUnix = 10, Farm = fKey2 };
        planNowDirect.Tiles.Add((2, 1, "HeartBerrySeed"));
        planNowDirect.Tiles.Add((0, 1, "GlowTulipSeed"));
        AIBasePlan.FarmPlanAtResult = planNowDirect;
        var predDirect = AIFarm.SeederPatchPredicate(Harness.World, Harness.Player, farmPlanSel);
        bool directOk = predDirect != null && predDirect(new int2(2, 1)) && !predDirect(new int2(0, 1));
        check(predOtherGoal == null && predPlanMissing != null && !predPlanMissing(new int2(0, 0))
            && planReqMatrix && partialBufRefused && unreadPrefabRefused && fixed1x1Ok && fullReadOk && keyDiffs && directOk,
            $"farm boundary seeder PlanRequired/ResolveRange/planKey: otherGoalNull={predOtherGoal == null}, missingRefuse={predPlanMissing != null && !predPlanMissing(new int2(0, 0))}, partialBuf={partialBufRefused}, keyDiffs={keyDiffs}, directOk={directOk}");

        // 12. Non-TunnelSkill (TakeSkill) forward walk exemption vs stationary stall block on real TrackFarmWalkForward + FarmScriptPick.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#12", null, -1, -1, "plant");
        var takeMoving = new TakeSkill("take:SeedA:20,20");
        takeMoving.Status = SkillStatus.Running;
        var moveBox = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap(), SelectedPlantSeed = "SeedA" };
        var takeCand = new AICandidate { kind = "take", key = takeMoving.Key };
        moveBox.MetaByKey[takeCand.key] = new AIBrain.FarmRowMeta { Role = FarmRole.SeedFetch, SeedId = "SeedA" };
        moveBox.SuppliedActionCount = 1;
        moveBox.SuppliedFarmKeys.Add(takeCand.key);
        // Pick & commit TakeSkill at t=0, then start it and walk forward >= 0.4f every second for 65 seconds.
        AIBody.Current = null;
        AIBody.PosValue = new float3(0f, 0f, 0f);
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 0f, MakePrep(new List<AICandidate> { takeCand }, moveBox, 0f));
        bool movingCommitted = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action && AIBrain.FarmPendingPickForTest?.key == takeMoving.Key;
        AIBody.Current = takeMoving;
        AIBrain.RunFarmTrackWalkForTest(takeMoving, AIBody.PosValue.xz, 0f);
        bool movingExempt = movingCommitted;
        for (int sec = 1; sec <= 65; sec++)
        {
            AIBody.PosValue = new float3(sec * 1.0f, 0f, 0f);
            AIBrain.RunFarmTrackWalkForTest(takeMoving, AIBody.PosValue.xz, sec);
            if (sec % 5 == 0 || sec == 1 || sec == 61 || sec == 65)
            {
                AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, sec, MakePrep(new List<AICandidate> { new AICandidate { kind = "continue", key = takeMoving.Key } }, moveBox, sec));
                if (!AIBrain.FarmIsWalkingForwardForTest(takeMoving, sec) || AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Block)
                    movingExempt = false;
            }
        }
        // Stationary TakeSkill with same committed key for 61 seconds (5s heartbeats) must Block(Stalled).
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:g#12b", null, -1, -1, "plant");
        var takeStuck = new TakeSkill("take:SeedA:20,20");
        takeStuck.Status = SkillStatus.Running;
        var stuckBox = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap(), SelectedPlantSeed = "SeedA" };
        var stuckCand = new AICandidate { kind = "take", key = takeStuck.Key };
        stuckBox.MetaByKey[stuckCand.key] = new AIBrain.FarmRowMeta { Role = FarmRole.SeedFetch, SeedId = "SeedA" };
        stuckBox.SuppliedActionCount = 1;
        stuckBox.SuppliedFarmKeys.Add(stuckCand.key);
        AIBody.Current = null;
        AIBody.PosValue = new float3(0f, 0f, 0f);
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 0f, MakePrep(new List<AICandidate> { stuckCand }, stuckBox, 0f));
        bool stuckCommitted = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action && AIBrain.FarmPendingPickForTest?.key == takeStuck.Key;
        AIBody.Current = takeStuck;
        for (int sec = 1; sec <= 62; sec++)
        {
            AIBrain.RunFarmTrackWalkForTest(takeStuck, AIBody.PosValue.xz, sec);
            if (sec == 1 || sec % 5 == 0 || sec == 61 || sec == 62)
            {
                AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, sec, MakePrep(new List<AICandidate> { new AICandidate { kind = "continue", key = takeStuck.Key } }, stuckBox, sec));
                if (AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Block) break;
            }
        }
        bool stationaryBlocked = stuckCommitted && !AIBrain.FarmIsWalkingForwardForTest(takeStuck, 62f)
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Block
            && AIBrain.FarmLastDecisionForTest.BlockedKind == StepWhy.Stalled;
        check(movingExempt && stationaryBlocked,
            $"farm boundary TakeSkill walk progress: moving65sExempt={movingExempt}, stationary61sBlocked={stationaryBlocked}");

        // 13. Builtin "farm" DestApproachArea registration, in-view walkOnly stand gate (role-aware, 0 false handback), and off-screen route handback.
        var dp = new Entity { Index = 1 };
        Harness.Reset();
        bool hasFarmBuiltin = AIBrain.HasDestApproachArea("farm");
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#1", where: "tile:8,0", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        FarmRole seenStandRole = FarmRole.None;
        AIFarm.CanWalkReachStandHook = (_, __, role) => { seenStandRole = role; return false; };
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(7, 0) };
        AIApproach.FirstCachedHook = _ =>
        {
            var tp = new TunnelPlan();
            tp.path.Add(new int2(7, 0));
            return tp;
        };
        var standBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int standBudget = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(8, 0), "기억한 밭", "test", "",
            FarmRole.DesignatedTileWalk, designated: true, ref standBudget, standBox, out _, out _, out _, out bool standDeferred);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), standBox, 10f));
        bool standPicked = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.RequestApproach
            && AIBrain.FarmLastDecisionForTest.Rule == "F-지정목적지접근";
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        bool standEntered = AIBrain.DestApproachOn && AIBrain.ActiveDestApproachForTest()?.AreaId == "farm";
        var standObs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 };
        // In-view tile (8,0) with walkOnly blocked must not hand back even though FirstCachedHook returns a dig route.
        var pBlocked = AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, standObs, "farm:tile@8,0");
        AIBrain.UpdateDestApproach(Harness.World, dp, standObs);
        bool noFalseHandback = pBlocked.Eligible && !pBlocked.CanActNow && pBlocked.RouteSteps == -1
            && AIBrain.DestApproachOn && seenStandRole == FarmRole.DesignatedTileWalk;
        // Once walkOnly opens, Probe returns CanActNow=true and UpdateDestApproach hands back (handback-act).
        AIFarm.CanWalkReachStandHook = (_, __, role) => { seenStandRole = role; return true; };
        var pOpen = AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, standObs, "farm:tile@8,0");
        AIBrain.UpdateDestApproach(Harness.World, dp, standObs);
        bool handbackAct = pOpen.CanActNow && !AIBrain.DestApproachOn
            && AIBrain.FarmApproachDeferredCountForTest == 0 && seenStandRole == FarmRole.DesignatedTileWalk;
        // GroundOutWalk in-view tile (6,0): forwards GroundOutWalk role, blocks false handback, and hands back when walkOnly opens.
        FarmRole seenGfRole = FarmRole.None;
        AIFarm.CanWalkReachStandHook = (_, __, role) => { seenGfRole = role; return false; };
        var gfBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int gfBudget = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(6, 0), "밭 바닥 고르기 칸", "test", "",
            FarmRole.GroundOutWalk, designated: false, ref gfBudget, gfBox, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 11f, MakePrep(new List<AICandidate>(), gfBox, 11f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 11.1f);
        var pGfBlocked = AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, standObs, "farm:tile@6,0");
        AIBrain.UpdateDestApproach(Harness.World, dp, standObs);
        bool gfNoFalseHandback = pGfBlocked.Eligible && !pGfBlocked.CanActNow && pGfBlocked.RouteSteps == -1
            && AIBrain.DestApproachOn && seenGfRole == FarmRole.GroundOutWalk;
        AIFarm.CanWalkReachStandHook = (_, __, role) => { seenGfRole = role; return true; };
        var pGfOpen = AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, standObs, "farm:tile@6,0");
        AIBrain.UpdateDestApproach(Harness.World, dp, standObs);
        bool gfHandbackAct = pGfOpen.CanActNow && !AIBrain.DestApproachOn && seenGfRole == FarmRole.GroundOutWalk;
        // Off-screen tile (25,0): routeSteps from FirstCached triggers handback-route & clears deferred keys.
        var offBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int offBudget = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(25, 0), "기억한 밭", "test", "",
            FarmRole.FieldWalk, designated: false, ref offBudget, offBox, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 12f, MakePrep(new List<AICandidate>(), offBox, 12f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 12.1f);
        var pOffRoute = AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, standObs, "farm:tile@25,0");
        AIBrain.UpdateDestApproach(Harness.World, dp, standObs);
        bool offHandback = pOffRoute.Eligible && !pOffRoute.CanActNow && pOffRoute.RouteSteps == 1 && !AIBrain.DestApproachOn;
        check(hasFarmBuiltin && standDeferred && standPicked && standEntered && noFalseHandback && handbackAct
            && gfNoFalseHandback && gfHandbackAct && offHandback,
            $"farm boundary dest-approach builtin & stand gate: builtin={hasFarmBuiltin} enter={standEntered} noFalseHb={noFalseHandback} hbAct={handbackAct} gfNoFalse={gfNoFalseHandback} gfHb={gfHandbackAct} offHb={offHandback}");

        // 14. Progress isolation: unrelated Done skill, bag block +3, and observed plots increase preserve clocks and LastApproachBlock, 4th reentry exhausts; ConfirmedWork increase resets only target key clock.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#2", where: "tile:25,0", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var progObs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 };
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(24, 0) };
        AIApproach.FirstCachedHook = _ => null;
        AIBrain.FarmBuildBox MakeApproachBox(int2 tile, int bagBlocks, bool direct = true, int plots = 0)
        {
            var b = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { plots = plots }, BagBlockCount = bagBlocks };
            int bud = 8;
            AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, tile, "기억한 밭", "test", "",
                direct ? FarmRole.DesignatedTileWalk : FarmRole.FieldWalk, direct, ref bud, b, out _, out _, out _, out _);
            return b;
        }
        // Baseline pick + enter A (25,0), advance 20s on clock.
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(25, 0), 0, plots: 1), 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        for (float t = 10.5f; t <= 30.5f; t += 0.5f) AIBrain.DestApproachFrame(Harness.World, dp, t);
        // Unrelated dig skill Done during approach must not reset clock.
        AIBrain.RunFarmScriptEndedForTest(new TunnelSkill("dig:10,0") { Status = SkillStatus.Done }, 30.6f);
        float elapsedAfterDone = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
        // Handback A, then pick with bagBlocks +3 and observed plots +5 -> clock must remain 20s.
        AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(24, 0)); return tp; };
        AIBrain.UpdateDestApproach(Harness.World, dp, progObs);
        AIApproach.FirstCachedHook = _ => null;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 32f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(25, 0), 3, plots: 6), 32f));
        float elapsedAfterBagAndPlots = AIBrain.DestApproachStateForTest().KeyClocks["farm:tile@25,0"].NoCloserElapsed;
        bool preservedAfterNonWork = Math.Abs(elapsedAfterDone - 20f) < 0.01f && Math.Abs(elapsedAfterBagAndPlots - 20f) < 0.01f;
        // Complete 3 no-progress reentries (reentry #1 at t=32.1, #2, #3), then 4th reentry exhausts.
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 32.1f);
        for (int r = 2; r <= 3; r++)
        {
            AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(24, 0)); return tp; };
            AIBrain.UpdateDestApproach(Harness.World, dp, progObs);
            AIApproach.FirstCachedHook = _ => null;
            AIBrain.RunCompletePrepForTest(Harness.World, dp, 32f + r * 2f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(25, 0), 3 * r, plots: 6 + r), 32f + r * 2f));
            AIBrain.RunFarmApplyForTest(Harness.World, dp, 32.1f + r * 2f);
        }
        bool notExhaustedAt3 = AIBrain.DestApproachOn && !AIBrain.IsDestApproachExhausted("farm:tile@25,0");
        AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(24, 0)); return tp; };
        AIBrain.UpdateDestApproach(Harness.World, dp, progObs);
        AIApproach.FirstCachedHook = _ => null;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 45f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(25, 0), 12, plots: 12), 45f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 45.1f);
        int progRev = AIGoals.GoalRevision;
        bool exhaustedAt4 = !AIBrain.DestApproachOn
            && AIBrain.IsDestApproachExhausted("farm:tile@25,0")
            && AIBrain.FarmLastApproachBlockRevForTest == progRev
            && AIBrain.FarmLastApproachBlockWhyForTest.Contains("진척 없이 재진입 4회");
        // Subsequent build with bag blocks + ConfirmedWork increase must not clear LastApproachBlockRev.
        AILife.ConfirmedWorkCount = 1;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 47f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap(), BagBlockCount = 15 }, 47f));
        bool blockReasonKept = AIBrain.FarmLastApproachBlockRevForTest == progRev;
        // ConfirmedWork increase resets only the active target key clock (B), leaving A's clock intact.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#2b", where: "", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        AIFarm.CollectGoStandsHook = (_, t) => new List<int2> { new int2(t.x - 1, t.y) };
        AIApproach.FirstCachedHook = _ => null;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(25, 0), 0, direct: false), 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        for (float t = 10.5f; t <= 25.5f; t += 0.5f) AIBrain.DestApproachFrame(Harness.World, dp, t);
        AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(24, 0)); return tp; };
        AIBrain.UpdateDestApproach(Harness.World, dp, progObs);
        AIApproach.FirstCachedHook = _ => null;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 30f, MakePrep(new List<AICandidate>(), MakeApproachBox(new int2(-25, 0), 0, direct: false), 30f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 30.1f);
        for (float t = 30.5f; t <= 40.5f; t += 0.5f) AIBrain.DestApproachFrame(Harness.World, dp, t);
        AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(-24, 0)); return tp; };
        AIBrain.UpdateDestApproach(Harness.World, dp, progObs);
        AILife.ConfirmedWorkCount = 1;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 42f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() }, 42f));
        var stProgB = AIBrain.DestApproachStateForTest();
        bool keyScopedReset = Math.Abs(stProgB.KeyClocks["farm:tile@25,0"].NoCloserElapsed - 15f) < 0.01f
            && Math.Abs(stProgB.KeyClocks["farm:tile@-25,0"].NoCloserElapsed) < 0.01f
            && stProgB.KeyClocks["farm:tile@-25,0"].BestDist < 0f;
        check(preservedAfterNonWork && notExhaustedAt3 && exhaustedAt4 && blockReasonKept && keyScopedReset,
            $"farm boundary progress isolation: nonWork={preservedAfterNonWork} pre3={notExhaustedAt3} ex4={exhaustedAt4} keepBlk={blockReasonKept} keyReset={keyScopedReset}");

        // 15. Production LoadDesignatedHoeWalks on 12-tile designated rect enters RequestApproach in 1 build with 0 no-route notes, preserves RouteWhy on deferred repeat, and resets on MapRev bump.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#3", where: "rect:20,0,22,3", keep: -1, slot: -1, mode: "hoe");
        AIFarm.LastGoFailWhyResult = "갈 길 없음(벽 막힘)";
        var rectTiles = AIFarm.AreaTiles("rect:20,0,22,3");
        var dhBox1 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        var dhCands1 = new List<AICandidate>();
        int dhBudget1 = 8;
        AIBrain.RunLoadDesignatedHoeWalksForTest(Harness.World, dp, float3.zero, rectTiles, "", ref dhBudget1, dhBox1, _ => false, (c, m) =>
        {
            dhBox1.MetaByKey[c.key] = m;
            dhBox1.SuppliedActionCount++;
            dhBox1.SuppliedFarmKeys.Add(c.key);
            dhCands1.Add(c);
        });
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(dhCands1, dhBox1, 10f));
        bool dhBuild1Approach = rectTiles.Count == 12
            && AIFarm.GoOptionExCalls == 3
            && dhBudget1 == 5
            && !dhBox1.BudgetExhausted
            && dhBox1.ApproachProbe.Eligible
            && dhBox1.ApproachProbe.RouteWhy == "갈 길 없음(벽 막힘)"
            && AIFarm.HoeNoRouteTiles.Count == 0
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.RequestApproach
            && AIBrain.FarmLastDecisionForTest.Rule == "F-지정목적지접근";
        // Same MapRev: deferred keys skip GoOptionEx (0 budget spent) and preserve the stored RouteWhy.
        AIFarm.LastGoFailWhyResult = "";
        var dhBox2 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int dhBudget2 = 8;
        AIBrain.RunLoadDesignatedHoeWalksForTest(Harness.World, dp, float3.zero, rectTiles, "", ref dhBudget2, dhBox2, _ => false, (_, __) => { });
        bool dhZeroBudgetRepeat = AIFarm.GoOptionExCalls == 3 && dhBudget2 == 8
            && dhBox2.ApproachProbe.Eligible && dhBox2.ApproachProbe.RouteWhy == "갈 길 없음(벽 막힘)";
        // MapRev bump clears ApproachDeferredKeys and re-queries GoOptionEx.
        AITravel.MapRev++;
        var dhBox3 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int dhBudget3 = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, rectTiles[0], "지정 일굴 칸", "test", "",
            FarmRole.DesignatedHoeWalk, designated: true, ref dhBudget3, dhBox3, out _, out _, out _, out _);
        bool dhMapRevCleared = AIFarm.GoOptionExCalls == 4 && dhBudget3 == 7;
        check(dhBuild1Approach && dhZeroBudgetRepeat && dhMapRevCleared,
            $"farm boundary designated hoe loop + MapRev: build1={dhBuild1Approach} zeroBud={dhZeroBudgetRepeat} mapRev={dhMapRevCleared}");

        // 16. RequestDestApproach==false splits replanPending hold (StandRetry, 0 exhaustion) vs reentry exhaustion (single recording, duplicate key ignored).
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#4", where: "tile:25,0", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var splitObs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 };
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(24, 0) };
        var splitProbe = new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = -1, X = 25, Y = 0,
            Prefix = "농사 자리 접근", TargetLabel = "지정 일굴 칸 (25,0)", TargetKey = "farm:tile@25,0",
        };
        for (int i = 0; i < 4; i++)
        {
            AIApproach.FirstCachedHook = _ => null;
            AIBrain.RequestDestApproach(Harness.World, dp, "farm", in splitProbe, triggerRebuild: false);
            AIApproach.FirstCachedHook = _ => { var tp = new TunnelPlan(); tp.path.Add(new int2(24, 0)); return tp; };
            AIBrain.UpdateDestApproach(Harness.World, dp, splitObs);
        }
        // Part A: replanPending=true -> StandRetry without recording exhaustion.
        AIPlanner.SetReplanPendingForTest(true);
        var holdBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap(), ApproachProbe = splitProbe, ApproachRole = FarmRole.DesignatedHoeWalk };
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 50f, MakePrep(new List<AICandidate>(), holdBox, 50f));
        AIBrain.NeedCallForTest = false;
        AIBrain.RetryAtForTest = 0f;
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 50.1f);
        bool replanHold = !AIBrain.IsDestApproachExhausted("farm:tile@25,0")
            && AIBrain.FarmApproachExhaustedCountForTest == 0
            && AIBrain.FarmLastApproachBlockRevForTest == -1
            && AIBrain.RetryAtForTest > 50f
            && AIBrain.NeedCallForTest;
        // Part B: replanPending=false -> RecordFarmApproachExhausted -> FarmScriptBlockFromApproach single recorder.
        AIPlanner.SetReplanPendingForTest(false);
        var exBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap(), ApproachProbe = splitProbe, ApproachRole = FarmRole.DesignatedHoeWalk };
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 52f, MakePrep(new List<AICandidate>(), exBox, 52f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 52.1f);
        bool exhaustRecorded = AIBrain.IsDestApproachExhausted("farm:tile@25,0")
            && AIBrain.FarmApproachExhaustedCountForTest == 1
            && AIBrain.FarmLastApproachBlockRevForTest == AIGoals.GoalRevision
            && AIBrain.FarmLastApproachBlockWhyForTest.Contains("진척 없이 재진입 4회")
            && AIFarm.HoeNoRouteTiles.Count == 1
            && AIFarm.HoeNoRouteTiles.Contains(new int2(25, 0));
        // Re-delivering the same exhausted key does not duplicate counts or no-route records.
        var exBoxDup = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap(), ApproachProbe = splitProbe, ApproachRole = FarmRole.DesignatedHoeWalk };
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 54f, MakePrep(new List<AICandidate>(), exBoxDup, 54f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 54.1f);
        bool dedupOk = AIBrain.FarmApproachExhaustedCountForTest == 1 && AIFarm.HoeNoRouteTiles.Count == 1;
        check(replanHold && exhaustRecorded && dedupOk,
            $"farm boundary RequestDestApproach false split: replanHold={replanHold} exhaustRec={exhaustRecorded} dedup={dedupOk}");

        // 17. Candidate ownership during approach, !Goal.byCode guard, multi-target A->B->C exhaustion & cap(3) -> EndBlocked(MoveBlocked=true), and same-key route recovery clearing LastApproachBlock.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#5", where: "", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var multiObs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 };
        int2[] multiTiles = new[] { new int2(20, 0), new int2(25, 0), new int2(30, 0), new int2(35, 0) };
        bool ownsDuringApproach = false;
        bool byCodeBlockedProbe = false;
        bool byCodeBlockedTry = false;
        bool switchedB = false;
        for (int k = 0; k < 3; k++)
        {
            var mb = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
            int bud = 8;
            for (int i = 0; i < multiTiles.Length; i++)
                AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, multiTiles[i], "밭", "test", "",
                    FarmRole.FieldWalk, designated: false, ref bud, mb, out _, out _, out _, out _);
            AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f + k * 10f, MakePrep(new List<AICandidate>(), mb, 10f + k * 10f));
            AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f + k * 10f);
            if (k == 0)
            {
                ownsDuringApproach = AIBrain.DestApproachOn && !AIBrain.FarmScriptInCharge && AIBrain.FarmScriptGoal && !AIBrain.HasPendingChoices && !AIBrain.FarmStartArmedForTest;
                AIGoals.Goal.byCode = true;
                byCodeBlockedProbe = !AIBrain.RunFarmDestApproachProbeForTest(Harness.World, dp, multiObs, "farm:tile@20,0").Eligible;
                var byCodeBox = new AIBrain.FarmBuildBox();
                int byBud = 8;
                AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(40, 0), "밭", "test", "",
                    FarmRole.FieldWalk, designated: false, ref byBud, byCodeBox, out _, out _, out _, out bool byDef);
                byCodeBlockedTry = !byCodeBox.ApproachProbe.Eligible && !byDef;
                AIGoals.Goal.byCode = false;
            }
            if (k == 1)
                switchedB = AIBrain.DestApproachOn && AIBrain.ActiveDestApproachForTest()?.TargetKey == "farm:tile@25,0";
            AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음" },
                multiObs, partial: false, replanPending: false);
            AIBrain.RunMoveScriptApplyForTest(Harness.World, dp, 15f + k * 10f);
        }
        // After 3 targets exhausted (cap=3), 4th target D (35,0) cannot enter approach and FarmScript settles EndBlocked(MoveBlocked=true).
        var capBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int capBud = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, multiTiles[3], "밭", "test", "",
            FarmRole.FieldWalk, designated: false, ref capBud, capBox, out _, out _, out _, out bool capDef);
        bool capStopped4th = AIBrain.FarmApproachExhaustedCountForTest == 3 && !capBox.ApproachProbe.Eligible && !capDef;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 60f, MakePrep(new List<AICandidate>(), capBox, 60f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 60.1f);
        bool capEndedBlocked = !AIGoals.Goal.IsReal
            && AIPlanner.EndReports == 1
            && AIPlanner.LastEndForTest != null
            && AIPlanner.LastEndForTest.Outcome == "blocked"
            && AIPlanner.LastEndForTest.MoveBlocked
            && (AIPlanner.LastEndForTest.EndWhy ?? "").Contains("농사 자리 접근");
        // Same-key route recovery clears LastApproachBlockRev.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#5b", where: "", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var recBox1 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int recBud1 = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(20, 0), "밭", "test", "",
            FarmRole.FieldWalk, designated: false, ref recBud1, recBox1, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), recBox1, 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음" },
            multiObs, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(Harness.World, dp, 15f);
        bool hadBlockBeforeRecovery = AIBrain.FarmLastApproachBlockRevForTest == AIGoals.GoalRevision;
        AIFarm.GoOptionExHook = (tile, _) => tile.Equals(new int2(20, 0))
            ? (true, new AICandidate { kind = "dig", key = "dig:20,0", tile = tile }, false, false)
            : (false, null, false, false);
        var recBox2 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int recBud2 = 8;
        bool recoveredWalk = AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(20, 0), "밭", "test", "",
            FarmRole.FieldWalk, designated: false, ref recBud2, recBox2, out _, out _, out _, out _);
        bool clearedAfterRecovery = hadBlockBeforeRecovery && recoveredWalk && AIBrain.FarmLastApproachBlockRevForTest == -1;
        check(ownsDuringApproach && byCodeBlockedProbe && byCodeBlockedTry && switchedB && capStopped4th && capEndedBlocked && clearedAfterRecovery,
            $"farm boundary ownership/byCode/cap/recovery: owns={ownsDuringApproach} byCode={byCodeBlockedProbe && byCodeBlockedTry} swB={switchedB} cap4={capStopped4th} endBlk={capEndedBlocked} clearRec={clearedAfterRecovery}");

        // 18. Real designated FarmAreaStep goal (Count=0, CountlessLifeMode=false, rect 12 tiles) appends range progress n/m on approach exhaustion EndBlocked.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#6", where: "rect:20,0,22,3", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        AILife.ConfirmedWorkCount = 4;
        bool areaIsNotCountless = !AIGoals.CountlessLifeMode(AIGoals.Goal)
            && AIFarm.AreaTileCountForScript(float3.zero, AIGoals.Goal) == 12;
        var areaEnterBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        int areaBud = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(20, 0), "지정 일굴 칸", "test", "",
            FarmRole.DesignatedHoeWalk, designated: true, ref areaBud, areaEnterBox, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), areaEnterBox, 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음" },
            new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 }, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(Harness.World, dp, 15f);
        var areaEndBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 20f, MakePrep(new List<AICandidate>(), areaEndBox, 20f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 20.1f);
        string areaEndWhy = AIPlanner.LastEndForTest?.EndWhy ?? "";
        bool areaBlockedWithProgress = areaIsNotCountless
            && !AIGoals.Goal.IsReal
            && AIPlanner.EndReports == 1
            && AIPlanner.LastEndForTest != null
            && AIPlanner.LastEndForTest.Outcome == "blocked"
            && AIPlanner.LastEndForTest.MoveBlocked
            && areaEndWhy.Contains("농사 자리 접근")
            && areaEndWhy.Contains("범위 진행 4/12(남은 8칸)");
        check(areaBlockedWithProgress,
            $"farm boundary FarmAreaStep exhaustion progress: notCountless={areaIsNotCountless} moveBlocked={AIPlanner.LastEndForTest?.MoveBlocked} why='{areaEndWhy}'");

        // 19. Production LoadPlanRoomOutWalks scans beyond 6 tiles and across budgets before requesting destination approach.
        // Part A: 7 tiles, first 6 unreachable, 7th has a known route -> picks walk row in build 1 with 0 RequestApproach.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#7a", where: "", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var rooms7 = new List<(int x, int y)>();
        for (int i = 0; i < 7; i++) rooms7.Add((20 + i, 0));
        AIFarm.GoOptionExHook = (tile, _) => tile.Equals(new int2(26, 0))
            ? (true, new AICandidate { kind = "dig", key = "dig:26,0", tile = tile }, false, false)
            : (false, null, false, false);
        var r7Box = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        var r7Cands = new List<AICandidate>();
        int r7Bud = 8;
        AIBrain.RunLoadPlanRoomOutWalksForTest(Harness.World, dp, float3.zero, rooms7, "", ref r7Bud, r7Box, _ => false, (c, m) =>
        {
            r7Box.MetaByKey[c.key] = m;
            r7Box.SuppliedActionCount++;
            r7Box.SuppliedFarmKeys.Add(c.key);
            r7Cands.Add(c);
        });
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(r7Cands, r7Box, 10f));
        bool seventhWalkPicked = r7Cands.Count == 1
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action
            && AIBrain.FarmLastDecisionForTest.Rule == "F-계획일굴칸이동"
            && AIBrain.FarmPendingPickForTest?.key == "dig:26,0"
            && !AIBrain.DestApproachOn;
        // Part B: 10 tiles, first 9 unreachable, 10th has a known route -> build 1 yields StandRetry (BudgetExhausted, 0 approach), build 2 picks 10th walk (0 approach).
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "일구기", 0, "llm:da#7b", where: "", keep: -1, slot: -1, mode: "hoe");
        AIBody.PosValue = float3.zero;
        var rooms10 = new List<(int x, int y)>();
        for (int i = 0; i < 10; i++) rooms10.Add((20 + i, 0));
        AIFarm.GoOptionExHook = (tile, _) => tile.Equals(new int2(29, 0))
            ? (true, new AICandidate { kind = "dig", key = "dig:29,0", tile = tile }, false, false)
            : (false, null, false, false);
        var r10Box1 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        var r10Cands1 = new List<AICandidate>();
        int r10Bud1 = 8;
        AIBrain.RunLoadPlanRoomOutWalksForTest(Harness.World, dp, float3.zero, rooms10, "", ref r10Bud1, r10Box1, _ => false, (c, m) =>
        {
            r10Box1.MetaByKey[c.key] = m;
            r10Box1.SuppliedActionCount++;
            r10Box1.SuppliedFarmKeys.Add(c.key);
            r10Cands1.Add(c);
        });
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(r10Cands1, r10Box1, 10f));
        bool tenthBuild1Waits = r10Cands1.Count == 0
            && r10Box1.BudgetExhausted
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry
            && AIBrain.FarmLastDecisionForTest.Rule == "F-잠시대기"
            && !AIBrain.DestApproachOn;
        var r10Box2 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap() };
        var r10Cands2 = new List<AICandidate>();
        int r10Bud2 = 8;
        AIBrain.RunLoadPlanRoomOutWalksForTest(Harness.World, dp, float3.zero, rooms10, "", ref r10Bud2, r10Box2, _ => false, (c, m) =>
        {
            r10Box2.MetaByKey[c.key] = m;
            r10Box2.SuppliedActionCount++;
            r10Box2.SuppliedFarmKeys.Add(c.key);
            r10Cands2.Add(c);
        });
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 12f, MakePrep(r10Cands2, r10Box2, 12f));
        bool tenthBuild2Walks = r10Cands2.Count == 1
            && !r10Box2.BudgetExhausted
            && AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action
            && AIBrain.FarmLastDecisionForTest.Rule == "F-계획일굴칸이동"
            && AIBrain.FarmPendingPickForTest?.key == "dig:29,0"
            && !AIBrain.DestApproachOn;
        check(seventhWalkPicked && tenthBuild1Waits && tenthBuild2Walks,
            $"farm boundary uncapped PlanRoomOutWalk: 7thWalk={seventhWalkPicked} 10thB1Wait={tenthBuild1Waits} 10thB2Walk={tenthBuild2Walks}");

        HandbackPartialAndUnownedTravel(check);
        CheckedPlots(check);
        HeldGround(check);
    }

    // Reproduces the 12-18 live handback deadlock:
    // (1) Partial-route handback keeps shared AIWayLayer.Memory PlanNone intact while letting the handed-back farm goal bypass PlanNoneOut
    //     to take over the new walk leg (surviving a mid-build cancel before start, and clearing once FarmScriptOnStarting actually starts).
    // (2) When farm cannot take over after handback while an unowned TravelSkill is still running, FarmScript re-enters DestApproach
    //     (F-목적지접근) instead of deadlocking in F-잠시대기, whereas a UserCommand TravelSkill or owned FarmSkill still waits.
    static void HandbackPartialAndUnownedTravel(Action<bool, string> check)
    {
        var dp = Harness.Player;
        var target = new int2(25, 0);
        var obs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100, hunger = 80 };

        // Part A: Partial-route handback with global PlanNoneOut=true -> survives PreparationChanged -> takes over walk & replaces TravelSkill.
        Harness.Reset();
        AIFarm.RespectPlanNoneInStub = true;
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "밭 가꾸기", 0, "llm:hb#1", where: "", keep: -1, slot: -1, mode: "");
        AIBody.PosValue = float3.zero;
        AIWayLayer.Memory.Planned(target, WayPlanSays.None, "길 없음", "farm:go:25,0");
        bool globalNoneBefore = AIWayLayer.Memory.PlanNoneOut(target, false);
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(24, 0) };
        AIApproach.FirstCachedHook = _ => null;

        // Enter DestApproach for (25,0) and simulate TravelSkill running under MoveScript.
        var enterBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { Want = 4 } };
        int bud = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, target, "기지 밭 자리", "test", "",
            FarmRole.BaseHomeWalk, designated: false, ref bud, enterBox, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), enterBox, 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        var travel = new TravelSkill { Key = "travel", Status = SkillStatus.Running };
        AIBody.Current = travel;

        // DestApproach probes a valid partial route (FrontAtEdge=true) -> hands back without clearing global PlanNoneOut.
        AIApproach.FirstCachedHook = _ =>
        {
            var tp = new TunnelPlan { partial = true, FrontAtEdge = true };
            tp.path.Add(new int2(12, 0));
            return tp;
        };
        AIBrain.UpdateDestApproach(Harness.World, dp, obs);
        bool handedBackPartial = !AIBrain.DestApproachOn
            && AIWayLayer.Memory.PlanNoneOut(target, false)
            && AIBrain.FarmApproachHandbackPartialKeyForTest == "farm:tile@25,0";

        // Simulate build 1 (cancelled before start) + build 2: both still bypass PlanNoneOut for (25,0), while another tile (30,0) does not.
        AIWayLayer.Memory.Planned(new int2(30, 0), WayPlanSays.None, "길 없음", "farm:go:30,0");
        AIFarm.GoOptionExHook = (tile, _) => (true, new AICandidate { kind = "dig", key = $"dig:{tile.x},{tile.y}", tile = tile }, false, false);
        var hbBox1 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { Want = 4 } };
        int hbBud1 = 8;
        bool otherBlocked = !AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, new int2(30, 0), "다른 밭", "test", "travel",
            FarmRole.FieldWalk, designated: false, ref hbBud1, hbBox1, out _, out _, out _, out _);
        bool tookLeg1 = AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, target, "기지 밭 자리", "test", "travel",
            FarmRole.BaseHomeWalk, designated: false, ref hbBud1, hbBox1, out var walkCand1, out _, out _, out _);
        bool survivedBeforeStart = AIBrain.FarmApproachHandbackPartialKeyForTest == "farm:tile@25,0";

        // Build 2 actually picks and starts the walk leg -> FarmScriptOnStarting clears ApproachHandbackPartialKey; global PlanNoneOut stays intact.
        var hbBox2 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { Want = 4 } };
        int hbBud2 = 8;
        bool tookLeg2 = AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, target, "기지 밭 자리", "test", "travel",
            FarmRole.BaseHomeWalk, designated: false, ref hbBud2, hbBox2, out var walkCand2, out _, out _, out _);
        var hbCands = new List<AICandidate>();
        if (walkCand2 != null)
        {
            hbBox2.MetaByKey[walkCand2.key] = new AIBrain.FarmRowMeta { Role = FarmRole.BaseHomeWalk, TileX = target.x, TileY = target.y };
            hbBox2.SuppliedActionCount++;
            hbBox2.SuppliedFarmKeys.Add(walkCand2.key);
            hbCands.Add(walkCand2);
        }
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 12f, MakePrep(hbCands, hbBox2, 12f));
        bool pickedWalkOverTravel = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.Action
            && AIBrain.FarmPendingPickForTest?.key == "dig:25,0";
        AIBrain.ArmFarmPendingStartForTest(walkCand2, hbBox2.MetaByKey[walkCand2.key], hbBox2);
        AIBrain.FarmScriptOnStarting(Harness.World, dp, walkCand2, new ProbeSkill(walkCand2.key));
        bool clearedAfterStart = AIBrain.FarmApproachHandbackPartialKeyForTest == ""
            && AIWayLayer.Memory.PlanNoneOut(target, false);

        // Part B: If farm cannot take over after handback while unowned TravelSkill is still running, re-enters DestApproach instead of F-잠시대기 deadlock.
        Harness.Reset();
        AIFarm.RespectPlanNoneInStub = true;
        AIGoals.SetGoal(Harness.World, dp, GoalKind.Farm, ObjectID.None, "밭 가꾸기", 0, "llm:hb#2", where: "", keep: -1, slot: -1, mode: "");
        AIBody.PosValue = float3.zero;
        AIWayLayer.Memory.Planned(target, WayPlanSays.None, "길 없음", "farm:go:25,0");
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(24, 0) };
        AIApproach.FirstCachedHook = _ => null;

        var enterBox2 = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { Want = 4 } };
        int bud2 = 8;
        AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, target, "기지 밭 자리", "test", "",
            FarmRole.BaseHomeWalk, designated: false, ref bud2, enterBox2, out _, out _, out _, out _);
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 10f, MakePrep(new List<AICandidate>(), enterBox2, 10f));
        AIBrain.RunFarmApplyForTest(Harness.World, dp, 10.1f);
        var orphanTravel = new TravelSkill { Key = "travel", Status = SkillStatus.Running, UserCommand = false };
        AIBody.Current = orphanTravel;
        // Track recent walk movement on TravelSkill to prove RunningWalkingForward does not exempt unowned travel.
        AIBrain.RunFarmTrackWalkForTest(orphanTravel, new float2(0f, 0f), 10.2f);
        AIBrain.RunFarmTrackWalkForTest(orphanTravel, new float2(1f, 0f), 10.5f);

        AIApproach.FirstCachedHook = _ =>
        {
            var tp = new TunnelPlan { partial = true, FrontAtEdge = true };
            tp.path.Add(new int2(12, 0));
            return tp;
        };
        AIBrain.UpdateDestApproach(Harness.World, dp, obs);

        // Route disappears before FarmScriptLoad -> TryFarmApproach clears partial key and registers ApproachProbe.
        AIFarm.GoOptionExHook = (_, __) => (false, null, false, false);
        var missBox = new AIBrain.FarmBuildBox { HasHoe = true, HasCan = true, Snap = new AIFarm.Snap { Want = 4 } };
        int missBud = 8;
        bool missWalk = AIBrain.RunTryFarmApproachForTest(Harness.World, dp, float3.zero, target, "기지 밭 자리", "test", "travel",
            FarmRole.BaseHomeWalk, designated: false, ref missBud, missBox, out _, out _, out _, out bool missDef);
        bool partialClearedOnMiss = !missWalk && missDef && AIBrain.FarmApproachHandbackPartialKeyForTest == "";
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 11f, MakePrep(new List<AICandidate>(), missBox, 11f));
        bool reenteredNotStandRetry = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.RequestApproach
            && AIBrain.FarmLastDecisionForTest.Rule == "F-목적지접근";

        // Contrast: UserCommand TravelSkill or owned FarmSkill still waits in F-잠시대기.
        orphanTravel.UserCommand = true;
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 11.5f, MakePrep(new List<AICandidate>(), missBox, 11.5f));
        bool userTravelWaits = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry
            && AIBrain.FarmLastDecisionForTest.Rule == "F-잠시대기";

        AIBody.Current = new FarmSkill("farm:hoe:1,1") { Status = SkillStatus.Running };
        AIBrain.RunCompletePrepForTest(Harness.World, dp, 12f, MakePrep(new List<AICandidate>(), missBox, 12f));
        bool ownedFarmWaits = AIBrain.FarmLastDecisionForTest.Kind == FarmPickKind.StandRetry
            && AIBrain.FarmLastDecisionForTest.Rule == "F-잠시대기";

        check(globalNoneBefore && handedBackPartial && otherBlocked && tookLeg1 && survivedBeforeStart && tookLeg2
              && pickedWalkOverTravel && clearedAfterStart && partialClearedOnMiss && reenteredNotStandRetry
              && userTravelWaits && ownedFarmWaits,
            $"farm boundary partial handback & unowned travel: hbPartial={handedBackPartial} otherBlk={otherBlocked} leg1={tookLeg1} surv={survivedBeforeStart} leg2={tookLeg2} pick={pickedWalkOverTravel} clr={clearedAfterStart} missClr={partialClearedOnMiss} reenter={reenteredNotStandRetry} userWait={userTravelWaits} ownWait={ownedFarmWaits}");
    }

    static void HeldGround(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        float now = 1f;
        const string same = "땅이 지난 막힘 때와 같음", changed = "땅이 지난 막힘 때와 달라짐";
        const string basis = "이 단계에서 확인한 밭 15칸 모두 할 칸 없음, 길 없음 1칸, 120초 뒤 다시 고름";
        void Start(string mode, string source) => AIPlanner.ApplyPlanForTest(w, p, now, new List<PlanStep>
        {
            new PlanStep("farm", null, 0, "", -1, -1, mode), new PlanStep("home", null, 0)
        }, new List<HostOrder>(), source);
        // TCD1 1-8②: from the 3rd block of the held step's line a keep waits, held, until 30 s after that block; the planner tick
        // then starts it again (before that a keep starts it at once)
        int waitedRight = 0, waitedWrong = 0, atOnce = 0;
        void Retry()
        {
            int report = AIPlanner.ReqReportForTest;
            int nth = AIPlanner.Cur.Plan.Held?.Result?.Nth ?? 0;
            float heldAt = AIPlanner.Cur.Plan.Held?.At ?? now;
            UnityEngine.Time.realtimeSinceStartup = ++now;
            AIPlanner.AnswerForTest(() => AIPlanner.ApplyKeepAskForTest(w, p, now,
                new PlanAnswerJ { decision = "keep", why = "다시 시도" }, new PlanAnswer { Decision = "keep" }, report));
            AIPlanner.TickNextStep(w, p, now);
            if (nth < AIPlanHoldRules.RepeatWaitFrom) { if (!AIPlanner.Cur.Plan.IsHeld) atOnce++; else waitedWrong++; return; }
            var waiting = AIPlanner.Cur.Plan.Held;
            bool heldNow = waiting != null && Math.Abs(waiting.ResumeAt - (heldAt + AIPlanHoldRules.RepeatWaitSeconds)) < 1e-3f;
            float at = waiting?.ResumeAt ?? now;
            UnityEngine.Time.realtimeSinceStartup = now = at - 0.5f;
            AIPlanner.TickNextStep(w, p, now);
            bool stillHeld = AIPlanner.Cur.Plan.IsHeld;
            UnityEngine.Time.realtimeSinceStartup = now = at;
            AIPlanner.TickNextStep(w, p, now);
            if (heldNow && stillHeld && !AIPlanner.Cur.Plan.IsHeld) waitedRight++; else waitedWrong++;
        }

        // Water #8–18: the approach has no verdict. The next ten blocks come from the same field.
        Start("water", "llm:gemini#6");
        const string approach = "농사 자리 접근: (-170,175)까지 아는 길 없음";
        AIGoals.EndBlocked(w, p, now, approach);
        var first = AIPlanner.Cur.Plan.Held?.Result;
        check(first?.Nth == 1 && first.Change == "" && AIStepResult.WhyEnded(first, first.Unix).Contains(approach)
            && AIPlanner.EndReports == 1, "farm held ground: the first approach failure keeps its reason");
        var snap = new AIFarm.Snap();
        for (int i = 0; i < 15; i++) snap.field.Add(new int2(-170 + i, 175));
        for (int n = 2; n <= 11; n++)
        {
            Retry();
            AIFarm.RecordAreaVerdictForScript(w, p, AIGoals.Goal, AILife.ForGoal(AIGoals.Goal), snap,
                new List<int2> { snap.field[0] }, null, basis);
            AIGoals.EndGoal(w, p, now, AIGoals.EndIn(StepPath.Finished, basis, null), EndOrder.ClearStopReport, "water");
            var held = AIPlanner.Cur.Plan.Held;
            var r = held?.Result;
            string why = AIStepResult.WhyEnded(r, r?.Unix ?? 0);
            check(held?.Index == 0 && held.Steps.Count == 2 && r?.Nth == n && r.Trigger == "goal_stalled"
                && AIPlanner.EndReports == n && r.Cls == "held_tiles" && r.Change == (n == 2 ? "" : same)
                && why.Contains("된 칸 0/1") && why.Contains("안 된 칸 (-170,175)") && why.Contains(basis)
                && !why.Contains(changed) && why.Contains(same) == (n > 2)
                && AIPlanner.Cur.Plan.ReportJson(s => s).Contains($"같은 단계 {n}번째 막힘"),
                $"farm held ground: water block {n} after an approach, reports={AIPlanner.EndReports}, why={why}");
        }

        // RangeGround in the fixture always reads Turf. Supply other observations at the step input.
        void Observe(string scene, string expected, params (int x, int y, string ground)[] tiles)
        {
            int n = AIPlanner.EndReports + 1;
            Retry();
            var x = AIGoals.EndIn(StepPath.AreaEnd, "", null);
            x.AreaStep = true; x.DoneN = 0; x.GroundCut = 0; x.HeldCut = 1;
            x.HeldTiles = new List<(int, int)> { (1, 1) };
            x.AreaGround = AIAreaVerdict.GroundSign(tiles);
            AIGoals.EndGoal(w, p, now, x, EndOrder.ClearStopReport, scene);
            var held = AIPlanner.Cur.Plan.Held;
            var r = held?.Result;
            string why = AIStepResult.WhyEnded(r, r?.Unix ?? 0);
            check(held?.Index == 0 && held.Steps.Count == 2 && r?.Nth == n && AIPlanner.EndReports == n
                && r.Trigger == "goal_stalled" && r.Cls == "held_tiles" && r.DoneN == 0 && r.DoneM == 1
                && r.Change == expected && (expected == "" ? !why.Contains("땅이 지난 막힘 때와") : why.Contains(expected)),
                $"farm held ground: {scene}, expected '{expected}', block={r?.Nth}, reports={AIPlanner.EndReports}, why={why}");
        }
        Observe("smaller field", "", (1, 1, "Crystal"));
        Observe("larger field", "", (1, 1, "Crystal"), (2, 1, "Dirt"));
        Observe("same size, another tile", "", (1, 1, "Crystal"), (3, 1, "Dirt"));
        Observe("reordered", same, (3, 1, "Dirt"), (1, 1, "Crystal"));
        Observe("swapped ground", changed, (3, 1, "Crystal"), (1, 1, "Dirt"));
        Observe("changed tile", changed, (3, 1, "Dirt"), (1, 1, "Dirt"));
        Observe("before gap", "", (1, 1, "Dirt"));
        Observe("missing now", "");
        Observe("missing twice", "");
        Observe("missing before", "", (1, 1, "Dirt"));
        Observe("second full observation after gap", same, (1, 1, "Dirt"));
        Retry();
        AIGoals.EndBlocked(w, p, now, approach);
        Observe("approach broke the comparison", "", (1, 1, "Dirt"));
        AIPlanner.AnswerForTest(() => Start("harvest", "llm:gemini#30"));
        AIGoals.EndBlocked(w, p, now, approach);
        check(AIPlanner.Cur.Plan.Held?.Result?.Nth == 1, "farm held ground: a different first step starts a new count");
        check(atOnce == 2 && waitedRight >= 20 && waitedWrong == 0,
            $"farm held ground (TCD1 1-8②): a keep after blocks 1–2 starts again at once ({atOnce}); from the 3rd it waits held until 30 s after the last block, then the planner tick starts it ({waitedRight} right, {waitedWrong} wrong)");
    }

    // The farm script's checked plots on the real FarmScriptOnStarting / FarmScriptEnded / FarmWorkTiles: a started farm row notes
    // its build's range plots in view with nothing to do, the unchecked plot walk every one of them; a farm skill of the step's
    // act notes the tiles it did that have no work left at its end, another act or a step with no mode none.
    static void CheckedPlots(Action<bool, string> check)
    {
        var q = new int2(1, 1); var dry = new int2(2, 1); var ripe = new int2(3, 1); var empty = new int2(4, 1); var root = new int2(5, 1);
        string Notes() => string.Join("; ", AIFarm.CheckedNotes.ConvertAll(n => $"{n.why} [{string.Join(" ", n.plots.ConvertAll(t => $"({t.x},{t.y})"))}] {n.inView}/{n.work}"));

        // start: a water row notes the idle plots only; the unchecked plot walk notes every range plot in view; nothing armed, nothing noted
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "물 주기", 0, "llm:g#c1", null, -1, -1, "water");
        var box = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap(), Request = AILife.ForGoal(AIGoals.Goal) };
        box.InViewPlotsToNote = new List<int2> { q, dry };
        box.InViewIdlePlots = new List<int2> { q };
        var waterRow = new AICandidate { kind = "farm", key = "farm:water:2,1" };
        AIBrain.ArmFarmPendingStartForTest(waterRow, new AIBrain.FarmRowMeta { Role = FarmRole.Water, TileX = 2, TileY = 1 }, box);
        AIBrain.FarmScriptOnStarting(Harness.World, Harness.Player, waterRow, new ProbeSkill(waterRow.key));
        bool rowIdle = AIFarm.CheckedNotes.Count == 1 && AIFarm.CheckedNotes[0].why == "start"
            && AIFarm.CheckedNotes[0].plots.Count == 1 && AIFarm.CheckedNotes[0].plots[0].Equals(q)
            && AIFarm.CheckedNotes[0].inView == 2 && AIFarm.CheckedNotes[0].work == 1;
        string rowNotes = Notes();
        AIFarm.CheckedNotes.Clear();
        var walkRow = new AICandidate { kind = "dig", key = "dig:9,9" };
        AIBrain.ArmFarmPendingStartForTest(walkRow, new AIBrain.FarmRowMeta { Role = FarmRole.UncheckedPlotWalk, TileX = 9, TileY = 9, IsUncheckedPlotWalk = true }, box);
        AIBrain.FarmScriptOnStarting(Harness.World, Harness.Player, walkRow, new ProbeSkill(walkRow.key));
        bool walkAll = AIFarm.CheckedNotes.Count == 1 && AIFarm.CheckedNotes[0].why == "start-walk" && AIFarm.CheckedNotes[0].plots.Count == 2;
        string walkNotes = Notes();
        AIFarm.CheckedNotes.Clear();
        AIBrain.FarmScriptOnStarting(Harness.World, Harness.Player, waterRow, new ProbeSkill(waterRow.key));   // its pending start was used
        bool unarmed = AIFarm.CheckedNotes.Count == 0;
        check(rowIdle && walkAll && unarmed,
            $"farm checked plots at start: a water row notes the idle plot only {rowIdle} ({rowNotes}); the unchecked plot walk every range plot in view {walkAll} ({walkNotes}); no pending start, none {unarmed}");

        // FarmWorkTiles: the act's Eligible tiles; with no mode harvest, plant and water together; the root plots always
        AIFarm.EligibleHook = r => r.Mode == "water" ? new List<int2> { dry } : r.Mode == "harvest" ? new List<int2> { ripe } : r.Mode == "plant" ? new List<int2> { empty } : new List<int2>();
        var rootSnap = new AIFarm.Snap(); rootSnap.roots.Add(root);
        var waterReq = new LifeSelection { Mode = "water", Where = "farm" };
        var noModeReq = new LifeSelection { Mode = "", Where = "" };
        var wWork = AIBrain.RunFarmWorkTilesForTest(waterReq, rootSnap);
        var nWork = AIBrain.RunFarmWorkTilesForTest(noModeReq, rootSnap);
        bool workSet = wWork.SetEquals(new[] { dry, root }) && nWork.SetEquals(new[] { dry, ripe, empty, root });

        // end: a water skill in the water step notes the tiles it did without work left; another act, another skill, a step with no mode: none
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 20f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap() }, 20f));
        AIGoalCountSources.CurrentForTest = true;
        AIFarm.CheckedNotes.Clear();
        var waterSkill = new FarmSkill("farm:water:1,1") { ActMode = "water", Status = SkillStatus.Done };
        waterSkill.Counted.Add(q); waterSkill.Counted.Add(dry);   // dry: still with work at the end (the hook says so)
        AIBrain.RunFarmScriptEndedForTest(waterSkill, 21f);
        bool endDone = AIFarm.CheckedNotes.Count == 1 && AIFarm.CheckedNotes[0].why == "end"
            && AIFarm.CheckedNotes[0].plots.Count == 1 && AIFarm.CheckedNotes[0].plots[0].Equals(q);
        string endNotes = Notes();
        AIFarm.CheckedNotes.Clear();
        var plantSkill = new FarmSkill("farm:plant:1,1") { ActMode = "plant", Status = SkillStatus.Done };
        plantSkill.Counted.Add(q);
        AIBrain.RunFarmScriptEndedForTest(plantSkill, 22f);
        AIBrain.RunFarmScriptEndedForTest(new ProbeSkill("dig:1,1") { Status = SkillStatus.Done }, 22.5f);
        bool otherNone = AIFarm.CheckedNotes.Count == 0;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Farm, ObjectID.None, "밭 가꾸기", 0, "llm:g#c2", null, -1, -1, "");
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, 30f, MakePrep(new List<AICandidate>(), new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap() }, 30f));
        AIFarm.CheckedNotes.Clear();
        var noModeSkill = new FarmSkill("farm:water:1,1") { ActMode = "water", Status = SkillStatus.Done };
        noModeSkill.Counted.Add(q);
        AIBrain.RunFarmScriptEndedForTest(noModeSkill, 31f);
        bool noModeNone = AIFarm.CheckedNotes.Count == 0;
        AIGoalCountSources.CurrentForTest = false;
        check(workSet && endDone && otherNone && noModeNone,
            $"farm checked plots at a farm skill's end: work set water {workSet} ([{string.Join(" ", new List<int2>(wWork).ConvertAll(t => $"({t.x},{t.y})"))}] / no mode {nWork.Count}); the water skill notes the done tile without work {endDone} ({endNotes}); another act or skill none {otherNone}; a step with no mode none {noModeNone}");
    }
}
