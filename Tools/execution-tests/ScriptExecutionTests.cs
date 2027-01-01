using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

internal static class ScriptExecutionTests
{
    static World W => Harness.World;
    static Entity Player => Harness.Player;
    static void Gather()
    {
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 20, "llm:gemini#1");
    }
    static bool Start(float now, bool running = false)
    {
        Time.frameCount++;
        return AIBrain.RunGuardWatchAndPrepareForTest(W, Player, now, 100, running);
    }
    static void Finish(float now)
    {
        for (int i = 0; i < 30 && AIBrain.HasActivePreparationForTest; ++i)
        {
            Time.frameCount++;
            Time.realtimeSinceStartup = now;
            AIBrain.RunStepPreparationForTest(W, Player, now);
        }
        if (AIBrain.HasActivePreparationForTest) throw new InvalidOperationException("Preparation did not finish");
    }
    static AICandidate Ore() => new AICandidate { kind = "mine", key = "mine:2,0", tile = new int2(2, 0),
        progress = true, itemId = ObjectID.CopperOre };
    static void Select(float now, params AICandidate[] rows)
    {
        Time.realtimeSinceStartup = now;
        var prep = new AIBrain.Preparation { Candidates = new List<AICandidate>(rows) };
        AIBrain.RunCompletePrepForTest(W, Player, now, prep);
    }

    internal static void Run(Action<bool, string> check)
    {
        Gather();
        Select(10, Ore());
        bool scheduled = AIBrain.HasPendingChoices && AIBody.Current == null;
        AIBrain.ApplyPicksForTest(10.1f);
        check(scheduled && AIBody.Current?.Key == "mine:2,0" && !AIBrain.HasPendingChoices && AIPlanner.Replans == 0,
            "gather picks the matching ore and starts it on the next tick");
        Gather();
        Select(10, Ore());
        AIGathering.LimitBlock = "상한에 닿음";
        AIBrain.ApplyPicksForTest(10.1f);
        check(AIBody.Current == null && !AIBrain.HasPendingChoices && AIBrain._needCall && AIGoals.Goal.IsReal,
            "a newly observed limit revokes a real gather pick at recheck");

        Gather();
        Select(12);
        bool blocked = AIGoals.Observation.Contains("목표 진척 후보 없음") && AIPlanner.Replans == 0;
        AIBrain.ApplyPicksForTest(12.1f);
        AIPlanner.CompleteTransport();
        Select(14.2f);
        AIBrain.ApplyPicksForTest(14.3f);
        check(blocked && AIPlanner.Replans == 1 && AIBrain.RetryAtForTest > 14.3f
            && AIGoals.Goal.IsReal && AIBody.Current == null && !AIPlanner.Pending,
            "empty gather observations leave one script stall report and a retry");

        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Craft, ObjectID.CopperBar, "구리 주괴", 2, "llm:gemini#1");
        Select(9, new AICandidate { kind = "craft", key = "craft:CopperBar", itemId = ObjectID.CopperBar, progress = true });
        bool craft = AIBrain.LastCraftDecisionForTest?.Index == 0 && AIBrain.HasPendingChoices;
        AIBrain.ApplyPicksForTest(9.1f);
        check(craft && AIBody.Current?.Key == "craft:CopperBar" && !AIBrain.HasPendingChoices,
            "the craft owner selects the exact row with the production defaults");
        MeaningsFromStructure(check);
        ToolShortApply(check);
        NoExploreAbsentApply(check);
        RetreatAndReturn(check);
        FailureRecovery(check);
        BuildFallbackImmediateReportOrder(check);
        BreachAfterGoal(check);
        EventOwnership(check);
        CombatIssueOrder(check);
        IdleWork(check);
        Motion(check);
        FarmHandover(check);
        MoveDangerWaitStop(check);
        FledBoundaryAndStop(check);
        FledDetourAndGraveExecution(check);
    }

    // R5t on the real gather script: no goal target and the build's tool-short reduction 40 — at apply, a planned damage at or below 40
    // ends the step blocked (tool_weak, MiningShort's words); a damage above it now (a tool taken or mended since the build) does not
    // end it, the script looks again
    static void ToolShortApply(Action<bool, string> check)
    {
        foreach (int gross in new[] { 40, 41 })
        {
            Gather();
            AIBrain._toolShortRed = 40; AIToolFacts.MiningShortGross = gross;
            try
            {
                var prep = new AIBrain.Preparation { Candidates = new List<AICandidate> { new AICandidate { kind = "wait", key = "wait" } } };
                prep.Observation.health = 100; prep.Observation.maxHealth = 100; prep.Observation.hunger = 100;
                Time.realtimeSinceStartup = 10f;
                AIBrain.RunCompletePrepForTest(W, Player, 10f, prep);
                string rule = AIBrain.GatherRuleForTest;
                AIBrain.ApplyPicksForTest(10.1f);
                var end = AIPlanner.LastEndForTest;
                if (gross == 40)
                    check(rule == "R5t-도구부족막힘" && end != null && end.Outcome == "blocked" && end.Cls == "tool_weak" && (end.EndWhy ?? "").EndsWith("지금 가진 캐는 도구로 못 캠") && !AIGoals.Goal.IsReal,
                        $"R5t at apply: planned damage 40 against reduction 40 — the step ends blocked, tool_weak ({rule}, {end?.Outcome}/{end?.Cls}, '{end?.EndWhy}')");
                else
                    check(rule == "R5t-도구부족막힘" && end == null && AIGoals.Goal.IsReal && AIBrain._needCall && AIBrain.NeedReasonForTest.Contains("지금 도구로 캘 수 있어"),
                        $"R5t at apply: planned damage 41 now above reduction 40 — not ended, looked at again ({rule}, end={end?.Outcome}, goal={AIGoals.Goal.IsReal}, '{AIBrain.NeedReasonForTest}')");
            }
            finally { AIBrain._toolShortRed = 0; AIToolFacts.MiningShortGross = 0; }
        }
    }

    // R5g on the real gather script: non-explorable gather target (PlayerGrave) absent in view ends blocked (NothingToDo) without exploring;
    // when visible in view (e.g. blocked path), it does not falsely report absence and never takes known-exit exploration.
    static void NoExploreAbsentApply(Action<bool, string> check)
    {
        foreach (bool vis in new[] { false, true })
        {
            Gather();
            AIBrain._nonExploreGoal = true;
            AIBrain._nonExploreVisible = vis;
            try
            {
                var prep = new AIBrain.Preparation
                {
                    Candidates = new List<AICandidate>
                    {
                        new AICandidate { kind = "mine", key = "mine:1,0", tile = new int2(1, 0), itemId = ObjectID.CopperOre, progress = false },
                        new AICandidate { kind = "explore", key = "explore:known", tile = new int2(10, 0), exploreUnexplored = false },
                        new AICandidate { kind = "wait", key = "wait" }
                    }
                };
                prep.Observation.health = 100; prep.Observation.maxHealth = 100; prep.Observation.hunger = 100;
                Time.realtimeSinceStartup = 10f;
                AIBrain.RunCompletePrepForTest(W, Player, 10f, prep);
                string rule = AIBrain.GatherRuleForTest;
                AIBrain.ApplyPicksForTest(10.1f);
                var end = AIPlanner.LastEndForTest;
                if (!vis)
                    check(rule == "R5g-시야내대상없음" && end != null && end.Outcome == "blocked" && end.Cls == AIStepResult.ClsOf(StepWhy.NothingToDo) && !AIGoals.Goal.IsReal,
                        $"R5g at apply (absent + off-goal ore): ends blocked NothingToDo without exploring or HandOffOre ({rule}, {end?.Outcome}/{end?.Cls})");
                else
                    check(rule != "R5g-시야내대상없음" && rule != "R5-기다리며탐험" && rule != "R6o-목표밖광석" && end == null && AIGoals.Goal.IsReal,
                        $"R5g at apply (visible): no false absence block, no known-exit exploration, no HandOffOre ({rule}, end={end?.Outcome})");
            }
            finally { AIBrain._nonExploreGoal = false; AIBrain._nonExploreVisible = false; }
        }
        // PG-C1: AIGoals.CheckDone holds completion while an own-grave BreakSkill is settling recovery, then completes once settled.
        Gather();
        AIGoals.Goal.count = 1;
        AIGoals.Goal.startCount = 0;
        AIGoals.Goal.countIs = AIGoalCount.More;
        AIBody.Bag[ObjectID.CopperOre] = 1;
        var bk = new BreakSkill { Status = SkillStatus.Running, GraveRecoveryPending = true };
        AIBody.Current = bk;
        try
        {
            AIGoals.CheckSoon();
            bool held = !AIGoals.CheckDone(W, Player, 11f) && AIGoals.Goal.IsReal && AIBody.Current == bk;
            bk.GraveRecoveryPending = false;
            bk.Status = SkillStatus.Done;
            AIGoals.CheckSoon();
            bool done = AIGoals.CheckDone(W, Player, 11.5f) && !AIGoals.Goal.IsReal;
            check(held && done, $"PG-C1 CheckDone: holds while BreakSkill.GraveRecoveryPending=true and completes once settled (held={held}, done={done})");
        }
        finally { AIBody.Current = null; AIBody.Bag.Clear(); }
    }

    // The gather rules read the candidate's healing and explosive-wall fields; the same words with the opposite field change the pick.
    static void MeaningsFromStructure(Action<bool, string> check)
    {
        foreach (bool overTime in new[] { true, false })
        {
            Gather();
            var eat = new AICandidate { kind = "eat", key = "eat:HeartBerry", itemId = ObjectID.HeartBerry, healOverTime = overTime };
            var prep = new AIBrain.Preparation { Candidates = new List<AICandidate> { Ore(), eat } };
            prep.Observation.health = 20; prep.Observation.maxHealth = 100; prep.Observation.hunger = 90;
            AIBrain.RunCompletePrepForTest(W, Player, 10, prep);
            string rule = AIBrain.GatherRuleForTest, key = AIBrain.GatherRowKeyForTest;
            check(overTime ? rule == StepHealRule.LowRule && key == eat.key : rule != StepHealRule.LowRule && key == "mine:2,0",
                (overTime ? "an eat row with healOverTime and empty words" : "an eat row with healing words but no healOverTime")
                + " at 20/100 health: " + rule + " " + key);
        }
        foreach (bool marked in new[] { true, false })
        {
            Gather();
            var near = new AICandidate { kind = "mine", key = "mine:2,0", tile = new int2(2, 0), progress = true, itemId = ObjectID.CopperOre,
                explosiveWall = marked };
            var far = new AICandidate { kind = "mine", key = "mine:6,0", tile = new int2(6, 0), progress = true, itemId = ObjectID.CopperOre };
            Select(10, near, far);
            string key = AIBrain.GatherRowKeyForTest;
            check(marked ? key == far.key : key == near.key,
                (marked ? "a mine row with explosiveWall and plain words is passed over" : "a mine row with the hazard words but no explosiveWall is taken") + ": " + key);
        }
        Gather();
        var group = new AICandidate { kind = "gather_group", key = "gather:mine:2,0|mine:3,0", tile = new int2(2, 0), progress = true, itemId = ObjectID.CopperOre,
            resources = new[] { "CopperOre@2,0", "CopperOre@3,0" }, explosiveWall = true };
        var plain = new AICandidate { kind = "mine", key = "mine:9,0", tile = new int2(9, 0), progress = true, itemId = ObjectID.CopperOre };
        Select(10, group, plain);
        check(AIBrain.GatherRowKeyForTest == plain.key, "a gather group whose member wall is explosive is passed over by its field: " + AIBrain.GatherRowKeyForTest);
    }

    static void RetreatAndReturn(Action<bool, string> check)
    {
        foreach (string kind in new[] { "retreat", "away" })
        {
            Gather();
            var escape = new AICandidate { kind = kind, key = kind == "away" ? "away:near" : "retreat:4,0",
                tile = new int2(4, 0) };
            var job = new AIBrain.Preparation { Candidates = new List<AICandidate> { Ore(), escape } };
            job.Observation.health = 30;
            job.Observation.enemies.Add(new SeenEnemy { entity = new Entity { Index = 21 }, dist = 5 });
            AIBrain.RunCompletePrepForTest(W, Player, 10, job);
            bool danger = AIBrain.GatherRuleForTest == "R1-위급물러남";
            AIBrain.ApplyPicksForTest(10.1f);
            var started = AIBody.Current;
            job.Observation.enemies.Clear();
            job.Observation.health = 80;
            job.Candidates.Add(new AICandidate { kind = "continue", key = escape.key, run = started?.Run ?? 0 });
            AIBrain.RunCompletePrepForTest(W, Player, 11, job);
            bool kept = AIBrain.GatherRuleForTest == "R1-물러남유지";
            AIBrain.ApplyPicksForTest(11.1f);
            kept &= AIBody.Current == started;
            AIBrain.RunCompletePrepForTest(W, Player, 15, job);
            AIBrain.ApplyPicksForTest(15.1f);
            check(danger && started?.Key == escape.key && kept && AIBody.Current?.Key == "mine:2,0"
                && AIGoals.Goal.kind == GoalKind.Gather && AIPlanner.Replans == 0,
                "R1 starts " + kind + ", keeps it through the minimum hold, then returns to ore after recovery");
        }
    }

    static void FailureRecovery(Action<bool, string> check)
    {
        Gather();
        var old = new ProbeSkill("mine:old");
        AIBody.StartSkill(W, Player, old, 1);
        var reason = new InvalidOperationException("injected gathering observation fault");
        AIApproachRules.BeforeFacts = () => throw reason;
        bool retries = true, deliveries = true;
        for (int i = 1; i <= 4; ++i)
        {
            float now = 10 + 4 * i;
            AIBrain.SeedPending();
            retries &= Start(now, true);
            Finish(now);
            retries &= AIBrain.BuildFailedCount == i && AIBrain.LastBuildException == reason
                && !AIBrain.HasPendingChoices && AIBrain.RetryAtForTest == now + AIBrain.Settings().waitSeconds
                && AIBrain._needCall && !Start(AIBrain.RetryAtForTest - 0.01f, true)
                && AIGoals.Goal.IsReal && AIBody.Current == old;
            int expected = i < 3 ? 0 : 1;
            deliveries &= AIPlanner.Replans == expected && AIPlayerSpikeMod.ErrorReplies == expected && !AIPlanner.Pending;
            if (i == 3)
            {
                deliveries &= AIPlanner.InFlightEventRecordsForTest().FindAll(e =>
                    e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback).Count == 1
                    && AIPlanner.LastRequestBody != null && AIPlanner.LastRequestBody.Contains("선택지 준비 3번 연속 실패");
                AIPlanner.CompleteTransport();
            }
        }
        check(retries && AIGoals.Observation.Contains("목표 진척 후보 없음"),
            "complete gather failure preserves the exception, running work and retry deadline through four attempts");
        check(deliveries, "only the third consecutive failure notifies the host and sends one upper request");
        AIApproachRules.BeforeFacts = null;
        bool resumed = Start(30, true);
        Finish(30);
        check(resumed && AIBrain.BuildFailedCount == 0 && AIBrain.HasPendingChoices && AIBody.Current == old,
            "the next successful preparation clears the failure streak before applying the new choice");

        foreach (var scenario in new[] { "progress", "combat", "revision", "catalog", "craft", "empty" })
        {
            Gather();
            if (scenario == "craft")
                AIGoals.SetGoal(W, Player, GoalKind.Craft, ObjectID.CopperBar, "구리 주괴", 2, "llm:gemini#2");
            ExpeditionQuery catalog = null;
            if (scenario == "catalog")
            {
                // an unevaluated deferred main-goal route in the catalog: the goal check after the error holds blockage observation
                catalog = AIExpedition.BeginBuild();
                catalog.Add("dig:3,3", "travel", "dig", 3, 3, "기억한 광석 CopperOre (3,3)");
                catalog.MarkDeferred("dig:3,3");
                catalog.SetGoal(new Dictionary<string, string> { [ObjectID.CopperOre.ToString()] = "목표 품목" });
                AIExpedition.Compose(W, Player, new AIObservation(), new List<AICandidate>(), catalog);
            }
            AIBrain.SeedPending();
            AIApproachRules.BeforeFacts = () =>
            {
                if (scenario == "combat") AIBrain.SetCombatForTest(true);
                if (scenario == "revision") AIBrain.Revision++;
                throw reason;
            };
            Exception observed = null;
            try
            {
                var rows = scenario == "progress" ? new[] { Ore() } : Array.Empty<AICandidate>();
                if (catalog == null) Select(10, rows);
                else
                {
                    Time.realtimeSinceStartup = 10;
                    AIBrain.RunCompletePrepWithCatalogForTest(10, new AIBrain.Preparation { Candidates = new List<AICandidate>(rows) }, catalog);
                }
            }
            catch (InvalidOperationException ex) { observed = ex; }
            if (scenario == "empty")
                check(observed == reason && !AIBrain.HasPendingChoices && AIPlanner.Replans == 0 && AIGoals.Observation.Contains("목표 진척 후보 없음"),
                    "pick error with no progress row and nothing observed still checks the goal (no list skips it): the real blockage is observed");
            else
                check(observed == reason && !AIBrain.HasPendingChoices && AIPlanner.Replans == 0
                    && !AIGoals.Observation.Contains("목표 진척 후보 없음"),
                    "pick error preserves the original cause without a false blockage for " + scenario);
        }
    }

    sealed class FramedBuildException : InvalidOperationException
    {
        private readonly string _stack;
        public FramedBuildException(string msg, string stack) : base(msg) { _stack = stack; }
        public override string StackTrace => _stack;
    }

    static List<string> ParseEventsFromReportBody(string bodyJson)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(bodyJson)) return list;
        using (var doc = JsonDocument.Parse(bodyJson))
        {
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("report", out var reportEl))
            {
                if (reportEl.ValueKind == JsonValueKind.Object) root = reportEl;
                else if (reportEl.ValueKind == JsonValueKind.String) root = JsonDocument.Parse(reportEl.GetString()).RootElement;
            }
            list.AddRange(TestExecInputs.TimelineEventTexts(root));
        }
        return list;
    }

    static void BuildFallbackImmediateReportOrder(Action<bool, string> check)
    {
        // 1) N6': Watching=true, no in-flight request, PendingFree=true -> both with mod frame and without mod frame.
        // Verifies state writes (retryAt, pending pick drop, fails, type, frame) complete BEFORE RequestReplan -> BuildReport
        // inside the same BuildFailed call, and exact events JSON matches 08 baseline verbatim.
        var cases = new[]
        {
            (
                label: "with-frame",
                stack: "  at AIBrain+CandBuild+<AssembleSteps>d__106.MoveNext () [0x00903] in C:\\mod\\AIBrain.Candidates.cs:1231 \n  at AIBrain.Loop () in C:\\mod\\AIBrain.Loop.cs:10 ",
                expectedFrame: "AIBrain.Candidates.cs:1231",
                expectedEvent: "선택지 준비 3번 연속 실패(FramedBuildException at AIBrain.Candidates.cs:1231). 잠시 뒤 다시 준비합니다."
            ),
            (
                label: "no-frame",
                stack: "  at ExternalLib.Worker.Run () ",
                expectedFrame: "",
                expectedEvent: "선택지 준비 3번 연속 실패(FramedBuildException). 잠시 뒤 다시 준비합니다."
            ),
        };
        foreach (var tc in cases)
        {
            Gather();
            AIBody.StartSkill(W, Player, new ProbeSkill("mine:old"), 1);
            var ex = new FramedBuildException("injected N6 build failure", tc.stack);
            AIApproachRules.BeforeFacts = () => throw ex;

            // Failures 1 & 2: no BuildFallback event, no report, no chat reply; state records count/type/frame.
            bool firstTwoOk = true;
            for (int i = 1; i <= 2; i++)
            {
                float t = 10f + 4f * i;
                firstTwoOk &= Start(t, true);
                Finish(t);
                var fbSoFar = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
                firstTwoOk &= AIBrain.BuildFailedCount == i
                    && AIBrain.BuildFailTypeForTest == "FramedBuildException"
                    && AIBrain.BuildFailFrameForTest == tc.expectedFrame
                    && AIPlanner.Replans == 0
                    && fbSoFar.Count == 0
                    && AIPlayerSpikeMod.ErrorReplies == 0;
            }

            // Seed a real step-script pending pick so BuildFailed must drop it before RequestReplan -> BuildReport.
            AIApproachRules.BeforeFacts = null;
            Select(20f, Ore());
            bool hadStepPick = AIBrain.StepScriptHasPendingPickForTest();
            AIBrain.NeedCallForTest = true;
            AIApproachRules.BeforeFacts = () => throw ex;

            bool hookFired = false;
            bool preStateOk = false;
            bool preEventOk = false;
            bool preChatOrderOk = false;
            AIPlanner.BeforeBuildReportHook = _ =>
            {
                hookFired = true;
                preStateOk = AIBrain.BuildRetryAtForTest == AIBrain.RetryAtForTest
                    && AIBrain.BuildRetryAtForTest > 0f
                    && !AIBrain.StepScriptHasPendingPickForTest()
                    && AIBrain.BuildFailedCount == 3
                    && AIBrain.BuildFailTypeForTest == "FramedBuildException"
                    && AIBrain.BuildFailFrameForTest == tc.expectedFrame;
                var fbPending = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
                var ev = fbPending.Count == 1 ? fbPending[0] : null;
                var payload = ev?.Payload as BuildFallbackPayload;
                preEventOk = ev != null
                    && ev.ObsText == ""
                    && ev.Subject.Count == 3
                    && ev.Subject.Flag
                    && ev.CauseId == "llm:gemini#1"
                    && payload != null
                    && payload.ErrorType == "FramedBuildException"
                    && payload.ModFrame == tc.expectedFrame;
                preChatOrderOk = AIPlayerSpikeMod.ErrorReplies == 0;
            };

            bool ran3 = Start(25f, true);
            Finish(25f);
            AIPlanner.BeforeBuildReportHook = null;

            var sentEvents = ParseEventsFromReportBody(AIPlanner.LastRequestBody);
            bool sentExact = sentEvents.FindAll(s => s == tc.expectedEvent).Count == 1;
            var fbInFlight = AIPlanner.InFlightEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
            var fbPendingAfter = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
            bool postOk = AIPlanner.Replans == 1
                && fbInFlight.Count == 1
                && fbPendingAfter.Count == 0
                && AIPlayerSpikeMod.ErrorReplies == 1
                && AIPlayerSpikeMod.LastErrorReply == "AI " + tc.expectedEvent;

            // 4th consecutive failure: no second event, no second replan, no second error reply.
            AIPlanner.CompleteTransport();
            bool ran4 = Start(30f, true);
            Finish(30f);
            bool fourthQuiet = ran4 && AIBrain.BuildFailedCount == 4
                && AIPlanner.Replans == 1
                && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback).Count == 0
                && AIPlayerSpikeMod.ErrorReplies == 1;

            // Success resets streak and type/frame; a new 3-failure streak reports again once.
            AIApproachRules.BeforeFacts = null;
            bool recovered = Start(35f, true);
            Finish(35f);
            bool resetOk = recovered && AIBrain.BuildFailedCount == 0
                && AIBrain.BuildFailTypeForTest == ""
                && AIBrain.BuildFailFrameForTest == ""
                && AIBrain.BuildRetryAtForTest == 0f;

            AIApproachRules.BeforeFacts = () => throw ex;
            for (int i = 1; i <= 3; i++)
            {
                float t = 40f + 4f * i;
                AIBrain.NeedCallForTest = true;
                Start(t, true);
                Finish(t);
            }
            bool secondStreakReported = AIBrain.BuildFailedCount == 3
                && AIPlanner.Replans == 2
                && AIPlayerSpikeMod.ErrorReplies == 2
                && ParseEventsFromReportBody(AIPlanner.LastRequestBody).Contains(tc.expectedEvent);

            check(firstTwoOk && hadStepPick && ran3 && hookFired && preStateOk && preEventOk && preChatOrderOk
                && sentExact && postOk && fourthQuiet && resetOk && secondStreakReported,
                $"9b-A05 N6' ({tc.label}): BuildFailed records retry/pick-drop/count/type/frame before RequestReplan -> immediate Report, emits exact events line, suppresses 4th, resets on success (f2={firstTwoOk} pick={hadStepPick} r3={ran3} hook={hookFired} pre={preStateOk} ev={preEventOk} chat={preChatOrderOk} sent={sentExact} post={postOk} f4={fourthQuiet} rst={resetOk} s2={secondStreakReported})");
        }

        // 2) Watching=false -> force AddEventRecord once only (never RequestReplan, no immediate HTTP send).
        {
            Gather();
            AIBody.StartSkill(W, Player, new ProbeSkill("mine:old"), 1);
            AIPlanner.IsWatching = false;
            var ex = new FramedBuildException("not watching", "  at X.Run () in C:\\mod\\AIBrain.Candidates.cs:99 ");
            AIApproachRules.BeforeFacts = () => throw ex;
            for (int i = 1; i <= 3; i++) { Start(10f + 4f * i, true); Finish(10f + 4f * i); }
            var fbPending = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
            var p = fbPending.Count == 1 ? fbPending[0].Payload as BuildFallbackPayload : null;
            check(fbPending.Count == 1 && !fbPending[0].Subject.Flag && fbPending[0].Subject.Count == 3 && fbPending[0].ObsText == ""
                && p != null && p.ErrorType == "FramedBuildException" && p.ModFrame == "AIBrain.Candidates.cs:99"
                && AIPlanner.Replans == 0 && AIPlanner.LastRequestBody == null && AIPlayerSpikeMod.ErrorReplies == 1,
                $"9b-A05 (not watching): BuildFailed queues exactly one force BuildFallback event without RequestReplan (cnt={fbPending.Count} fails={AIBrain.BuildFailedCount} replans={AIPlanner.Replans} err={AIPlayerSpikeMod.ErrorReplies})");
        }

        // 3) Watching=true with in-flight request -> queues event once and takes waiting replan slot over smelt_overlap.
        {
            Gather();
            AIBody.StartSkill(W, Player, new ProbeSkill("mine:old"), 1);
            AIPlanner.ReportForTest(W, Player, "periodic");
            AIPlanner.SetPendingTriggerForTest("smelt_overlap");
            int sendsBefore = UnityEngine.Networking.UnityWebRequest.SendCalls;
            var ex = new FramedBuildException("in-flight", "");
            AIApproachRules.BeforeFacts = () => throw ex;
            for (int i = 1; i <= 3; i++) { Start(10f + 4f * i, true); Finish(10f + 4f * i); }
            var fbPending = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
            check(fbPending.Count == 1
                && fbPending[0].Subject.Flag
                && AIPlanner.PendingTriggerForTest == ReplanWait.Trigger
                && UnityEngine.Networking.UnityWebRequest.SendCalls == sendsBefore
                && AIPlayerSpikeMod.ErrorReplies == 1,
                $"9b-A05 (in-flight): BuildFailed queues event once and promotes waiting action_replan over smelt_overlap without a second send (cnt={fbPending.Count} trig={AIPlanner.PendingTriggerForTest} sends={UnityEngine.Networking.UnityWebRequest.SendCalls}/{sendsBefore})");
        }

        // 4) Watching=true with PendingFree=false (host_said waiting, no in-flight) -> queues event only, keeps host_said, no immediate send.
        {
            Gather();
            AIBody.StartSkill(W, Player, new ProbeSkill("mine:old"), 1);
            AIPlanner.SetPendingTriggerForTest("host_said");
            int sendsBefore = UnityEngine.Networking.UnityWebRequest.SendCalls;
            var ex = new FramedBuildException("pending-not-free", "");
            AIApproachRules.BeforeFacts = () => throw ex;
            for (int i = 1; i <= 3; i++) { Start(10f + 4f * i, true); Finish(10f + 4f * i); }
            var fbPending = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.SessionFlow && e.SubKind == (int)SessionEventKind.BuildFallback);
            check(fbPending.Count == 1
                && AIPlanner.PendingTriggerForTest == "host_said"
                && UnityEngine.Networking.UnityWebRequest.SendCalls == sendsBefore
                && AIPlayerSpikeMod.ErrorReplies == 1,
                $"9b-A05 (PendingFree=false): BuildFailed queues event once, preserves host_said trigger, and skips immediate report (cnt={fbPending.Count} trig={AIPlanner.PendingTriggerForTest} sends={UnityEngine.Networking.UnityWebRequest.SendCalls}/{sendsBefore})");
        }
    }

    static void BreachAfterGoal(Action<bool, string> check)
    {
        bool DuringGather()
        {
            Gather();
            AIEdge.SetEdgeScanForTest(1, (3, 1));
            AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 9));
            Select(10, Ore());
            AIBrain.ApplyPicksForTest(10.1f);
            return AIBody.Current?.Key == "mine:2,0" && !AIGoals.CheckDone(W, Player, 11)
                && AIEdge.BreachPending && !AIBrain._issuePending && AIBrain.IssueForTest == 0;
        }
        bool CompleteGather()
        {
            AIBody.Bag[ObjectID.CopperOre] = 20;
            Time.realtimeSinceStartup = 12;
            return AIGoals.CheckDone(W, Player, 12);
        }

        foreach (bool repair in new[] { false, true })
        {
            bool kept = DuringGather();
            bool ended = CompleteGather();
            bool settled = AIPlanner.LastEndForTest?.Outcome == "completed";
            bool woke = AIGoals.Goal.kind == GoalKind.None && AIEdge.BreachPending && AIBrain._issuePending
                && AIBrain.IssueForTest == 1 && AIBrain.RetainedNeedBreach && AIBrain._needCall;
            bool started = Start(13);
            var prep = AIBrain.ActivePreparationForTest;
            if (repair && prep != null)
                prep.Candidates.Add(new AICandidate { kind = "edgerepair", key = "edgerepair:3,1",
                    tiles = new List<int2> { new int2(3, 1) } });
            Finish(13);
            bool waiting = prep?.Breach == true && AIBrain.HasPendingChoices && AIBody.Current == null
                && AIBrain._issuePending && AIEdge.BreachPending;
            AIBrain.ApplyPicksForTest(13.1f);
            bool applied = repair ? AIBody.Current?.Key == "edgerepair:3,1" : AIBody.Current == null && !AIBrain._needCall;
            AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 16));
            check(kept && ended && settled && woke && started && waiting && applied
                && !AIEdge.BreachPending && !AIBrain._issuePending && !AIBrain.RetainedNeedBreach
                && !Start(16, repair) && AIBrain.IssueForTest == 1 && AIBrain.PreparationsForTest == 1,
                repair ? "a breach survives gathering and wakes once on completion, settling only when repair starts"
                       : "a breach survives gathering and wakes once after normal settlement, clearing on the no-action verdict");
        }

        // Install an immediate successor inside settlement, before EndGoal checks for pending breaches.
        bool held = DuringGather();
        AIPlanner.BeforeBuildReportHook = _ =>
            AIGoals.SetGoal(W, Player, GoalKind.Gather, ObjectID.Wood, "나무", 5, "llm:gemini#2");
        bool firstEnded = CompleteGather();
        AIPlanner.BeforeBuildReportHook = null;
        bool deferred = AIGoals.Goal.IsReal && AIGoals.Goal.item == ObjectID.Wood
            && AIEdge.BreachPending && !AIBrain._issuePending && AIBrain.IssueForTest == 0;
        AIPlanner.CompleteTransport();
        AIBody.Bag[ObjectID.Wood] = 5;
        Time.realtimeSinceStartup = 14;
        bool nextEnded = AIGoals.CheckDone(W, Player, 14);
        check(held && firstEnded && deferred && nextEnded && AIGoals.Goal.kind == GoalKind.None
            && AIEdge.BreachPending && AIBrain._issuePending && AIBrain.IssueForTest == 1,
            "an immediate successor keeps the breach pending until the last real goal ends");

        foreach (string change in new[] { "host stop", "replaced plan", "repaired wall" })
        {
            bool pending = DuringGather();
            bool done = true;
            if (change == "host stop") AIGoals.HandleGoalCommand(W, Player, new[] { "/ai", "goal", "none" });
            else
            {
                if (change == "replaced plan") AIEdge.SetEdgeScanForTest(2, (3, 1));
                else AIEdge.SetEdgeScanForTest(1);
                done = CompleteGather();
            }
            check(pending && done && AIGoals.Goal.kind == GoalKind.None && !AIEdge.BreachPending
                && !AIBrain._issuePending && AIBrain.IssueForTest == 0 && !Start(15),
                "no stale breach wakes idle work after " + change);
        }
    }

    static void EventOwnership(Action<bool, string> check)
    {
        Harness.Reset();
        bool quiet = true;
        for (int i = 0; i <= 30; ++i)
        {
            AIBrain._needCall = true;
            quiet &= !Start(i);
        }
        check(quiet && AIBrain.PreparationsForTest == 0 && !AIBrain._issuePending, "quiet idle does no periodic preparation");
        AIEdge.SetEdgeScanForTest(1, (3, 1));
        AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 31));
        bool started = Start(31);
        int first = AIBrain.IssueForTest;
        AIEdge.SetEdgeScanForTest(1, (3, 1), (4, 1));
        AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 32));
        Finish(32);
        AIBrain.ApplyPicksForTest(32.1f);
        bool next = AIBrain._issuePending && AIBrain._needCall && AIBrain.IssueForTest == first + 1 && AIEdge.BreachPending;
        var member = AIAgent.Cur;
        AIAgent.Cur = new AIAgent { Id = "another" };
        bool separate = AIBrain.IssueForTest == 0 && !AIBrain._issuePending && !AIEdge.BreachPending;
        AIBrain.WakeNoneIssue();
        AIAgent.Cur = member;
        bool again = Start(34);
        Finish(34);
        AIBrain.ApplyPicksForTest(34.1f);
        check(started && next && separate && again && !AIBrain._issuePending && !AIEdge.BreachPending && !Start(36),
            "a newer breach survives the earlier observation, stays local and settles only on its own pass");

        Harness.Reset();
        AIBrain._hpAtLastCall = 100;
        bool hurt = AIBrain.RunGuardWatchAndPrepareForTest(W, Player, 41, 50);
        var combat = new CombatScriptState(1);
        AIBrain.TakeCombatForTest(combat);
        bool taken = !AIBrain.HasActivePreparationForTest && !AIBrain._issuePending;
        AIBrain.WakeNoneIssue();
        AIBrain.TakeCombatForTest(combat);
        check(hurt && taken && AIBrain._issuePending && AIBrain._needCall,
            "combat consumes its own trigger once and preserves later events");
        Harness.Reset();
        AIGrave.Visible.Add(new AIGrave.Lost { e = new Entity { Index = 8 }, tile = new int2(1, 1), dist = 1.4f });
        AIBrain.SetCombatForTest(true);
        bool skipped = !Start(50) && !AIBrain._issuePending;
        AIBrain.SetCombatForTest(false);
        bool woke = Start(51);
        Finish(51);
        AIBrain.ApplyPicksForTest(51.1f);
        check(skipped && woke && AIBrain.IssueForTest == 1 && !Start(52),
            "the first post-combat grave sighting wakes once");
    }

    static void CombatIssueOrder(Action<bool, string> check)
    {
        void Enemy(int id)
        {
            var foe = new Entity { Index = id };
            W.EntityManager.Positions[foe] = new float3(5, 0, 0);
            AIBrain.VisibleEnemiesForTest.Add((foe, ObjectID.YellowFirefly, 5f));
        }

        foreach (string first in new[] { "grave", "breach", "threat" })
        {
            Harness.Reset();
            var tile = new int2(1, 1);
            AICandidate work = null;
            if (first == "grave")
            {
                AIGrave.Visible.Add(new AIGrave.Lost { e = new Entity { Index = 8 }, tile = tile, dist = 1.4f });
                work = new AICandidate { kind = "grave", key = "grave:8", tile = tile };
            }
            else if (first == "breach")
            {
                AIEdge.SetEdgeScanForTest(1, (1, 1));
                AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 60));
                work = new AICandidate { kind = "edgerepair", key = "edgerepair:1,1", tiles = new List<int2> { tile } };
            }
            else Enemy(9);

            bool started = Start(60);
            if (work != null) AIBrain.ActivePreparationForTest?.Candidates.Add(work);
            Finish(60);
            bool waiting = started && AIBrain.HasPendingChoices && AIBrain._issuePending && AIBrain.IssueForTest == 1;
            Enemy(10);
            AICombatChoices.On = true;
            AIBrain.SetCombatForTest(true);
            bool interrupted = !Start(61) && AIBrain.IssueForTest == 2 && AIBrain._issuePending;
            var fight = new CombatScriptState(1u) { FightN = 1, InCharge = true };
            AIBrain.TakeCombatForTest(fight);
            bool owed = work != null;
            bool taken = !AIBrain.HasPendingChoices && AIBrain._issuePending == owed && AIBrain._needCall == owed
                && AIEdge.BreachPending == (first == "breach");

            AIBrain.VisibleEnemiesForTest.Clear();
            AICombatChoices.End("전투 모드 끝");
            AIBrain.SyncCombatModeOff();
            var skill = new CombatScriptSkill { Run = 11 };
            skill.SetEndForTest(SkillStatus.Done, selfEnd: CombatSelfEnd.ModeEnded, reason: "전투 모드 끝");
            AIBrain.CombatScriptSkillEndForTest(skill, fight, 63);
            AIBrain.OnSkillEnded(skill, 63);
            AIBrain.RunFrameForTest(64, false);
            if (AIEdge.PlanActive) AIBrain.NoteBreachForTest(AIEdge.NewBreach(W, Player, 64));
            bool resumed = Start(64);
            if (work != null) AIBrain.ActivePreparationForTest?.Candidates.Add(work);
            Finish(64);
            bool observed = !fight.InCharge && !AIBrain._sd && resumed == owed && AIBrain.HasPendingChoices == owed
                && AIBrain._issuePending == owed && AIEdge.BreachPending == (first == "breach");
            AIBrain.ApplyPicksForTest(64.1f);
            check(waiting && interrupted && taken && observed && AIBody.Current?.Key == work?.key
                && !AIBrain._issuePending && !AIEdge.BreachPending && !Start(66, AIBody.Current != null)
                && AIBrain.IssueForTest == 2 && AIBrain.PreparationsForTest == (owed ? 2 : 1),
                owed ? "a pending " + first + " survives a later threat and is observed once after combat without self-defence"
                     : "combat consumes consecutive threats together without an idle observation on return");
        }
    }

    static void IdleWork(Action<bool, string> check)
    {
        {
            Harness.Reset();
            AIPlanner.Idle.Start("fixture", 0);
            var grave = new AICandidate { kind = "grave", key = "grave:1", tile = new int2(1, 0) };
            var old = new ProbeSkill("previous") { Run = 8 };
            AIBody.StartSkill(W, Player, old, 1);
            AIMotion.AtBoundary = false;
            AIBrain.WakeNoneIssue();
            Select(3, grave);
            AIBrain.ApplyPicksForTest(3.1f);
            bool held = AIBrain._issuePending && AIBrain.HeldKeyForTest == grave.key && AIBody.Current == old;
            AIBrain.WakeNoneIssue();
            AIMotion.AtBoundary = true;
            AIBrain.ApplyHeldForTest(3.2f);
            check(held && AIBody.Current?.Key == grave.key && AIBrain._issuePending && AIBrain._needCall,
                "idle work starts its held reflex without consuming a newer issue");
        }

        Harness.Reset();
        AIPlanner.Idle.Start("fixture", 0);
        AIBody.Bag[ObjectID.Wood] = 40;
        AIBody.Bag[ObjectID.CopperOre] = 12;
        AITestSwitches.ChestSortActive = true;
        try
        {
            AIBrain.WakeNoneIssue();
            Select(3);
            AIBrain.ApplyPicksForTest(3.1f);
            check(AIBody.Current == null && !AIBrain.HasPendingChoices && AIBody.Bag[ObjectID.Wood] == 40
                && AIBody.Bag[ObjectID.CopperOre] == 12, "idle work leaves ordinary stock in the bag");
        }
        finally { AITestSwitches.ChestSortActive = false; }

        Harness.Reset();
        AIPlanner.Idle.Start("fixture", 0);
        AIBody.Bag[ObjectID.Wood] = 5;
        AIPlanner.TestIdleDeposits.Add(new PlanStep("store", "Wood", 2, "chest:1,0"));
        try
        {
            AIBrain.WakeNoneIssue();
            Select(3);
            AIBrain.ApplyPicksForTest(3.1f);
            check(Harness.Trace.Contains("IDLE deposit Wood: deposit route unavailable")
                && AIPlanner.Idle.DepositRestUntil > 3 && !AIPlanner.Idle.DepositRunning
                && AIBody.Current == null && AIBody.Bag[ObjectID.Wood] == 5,
                "an unavailable owed deposit reports the route and waits without starting an errand");
        }
        finally { AIPlanner.TestIdleDeposits.Clear(); }

        Harness.Reset();
        AIBrain.WakeNoneIssue();
        AIApproachRules.BeforeFacts = () => throw new InvalidOperationException("issue observation failed");
        Select(5);
        bool retry1 = AIBrain._issuePending && AIBrain.RetryAtForTest == 7;
        Select(7);
        bool retry2 = AIBrain._issuePending && AIBrain.RetryAtForTest == 9;
        Select(9);
        check(retry1 && retry2 && !AIBrain._issuePending && !AIBrain.HasPendingChoices && !AIBrain._needCall
            && AIPlayerSpikeMod.ErrorCount == 3, "no-goal observation errors retry twice and then settle only that issue");

        Harness.Reset();
        AIBrain.NoteNoneReobserveAfterCombat();
        AIBrain.RunFrameForTest(12, false);
        int seen = AIBrain.IssueForTest;
        AIBrain.RunFrameForTest(13, false);
        check(seen == 1 && AIBrain.IssueForTest == seen && AIBrain._issuePending, "one observation follows a completed combat handback");
        var debt = DigFillDebt.Of(AIAgent.Cur.Id);
        debt.Add(3, 0, (int)ObjectID.WallDirtBlock, 1, "fixture", "보수");
        try
        {
            Select(14, new AICandidate { kind = "place", key = "fill:3,0", tile = new int2(3, 0), placeDebtFill = true });
            bool debtArmed = AIBrain.DebtPendingForTest;
            AIBrain.NoteNoneReobserveAfterCombat();
            AIGoals.HandleGoalCommand(W, Player, new[] { "/ai", "goal", "none" });
            debt.Remove(3, 0);
            AIBrain.RunFrameForTest(15, false);
            bool cleared = !AIBrain.HasPendingChoices && !AIBrain._issuePending && !AIBrain._needCall;
            AIBrain.WakeNoneIssue();
            check(debtArmed && cleared && AIBrain._issuePending && AIBrain._needCall,
                "host clear while already idle drops debt and return markers without disabling later safety events");
        }
        finally { debt.Remove(3, 0); }
    }

    static void FarmHandover(Action<bool, string> check)
    {
        foreach (bool stop in new[] { false, true })
        {
            Harness.Reset();
            AIGoals.SetGoal(W, Player, GoalKind.Farm, ObjectID.None, "씨앗 심기", 0, "llm:f#1", null, -1, -1, "plant");
            var old = new ProbeSkill("previous") { Run = 23 };
            AIBody.StartSkill(W, Player, old, 1);
            var plant = new AICandidate { kind = "farm", key = "farm:plant:1,1" };
            var box = new AIBrain.FarmBuildBox { Snap = new AIFarm.Snap(), SuppliedActionCount = 1 };
            box.MetaByKey[plant.key] = new AIBrain.FarmRowMeta { Role = FarmRole.Plant, SeedId = "HeartBerrySeed" };
            box.SuppliedFarmKeys.Add(plant.key);
            var prep = new AIBrain.Preparation { FarmBox = box, Candidates = new List<AICandidate> { plant } };
            AIMotion.AtBoundary = false;
            AIBrain.RunCompletePrepForTest(W, Player, 2, prep);
            AIBrain.ApplyPicksForTest(2.1f);
            bool held = AIBrain.HeldKeyForTest == plant.key && AIBrain.FarmStartArmedForTest;
            if (stop)
            {
                AIGoals.HandleGoalCommand(W, Player, new[] { "/ai", "goal", "none" });
                check(held && !AIBrain.HasPendingChoices && !AIBrain.FarmStartArmedForTest && !AIGoals.Goal.IsReal
                    && AIBody.Current == null, "host cancellation revokes a held farm switch and its start metadata");
                continue;
            }
            var probe = new DestApproachProbe { X = 25, Y = 0, Eligible = true, Prefix = "농사 자리 접근",
                TargetKey = "farm:tile@25,0", TargetLabel = "지정 일굴 칸 (25,0)" };
            int rev = AIBrain.Revision;
            bool moved = AIBrain.RequestDestApproach(W, Player, "farm", in probe, triggerRebuild: false);
            AIMotion.AtBoundary = true;
            AIBrain.ApplyHeldForTest(2.2f);
            check(held && moved && AIBrain.Revision == rev && AIBrain.MoveScriptInCharge && AIBrain.FarmScriptGoal && !AIBrain.FarmScriptInCharge
                && !AIBrain.HasPendingChoices && !AIBrain.FarmStartArmedForTest && AIBody.Current == old,
                "a destination takeover at the same revision invalidates both a farm switch and its metadata");
        }
    }

    static void FledBoundaryAndStop(Action<bool, string> check)
    {
        Harness.Reset();
        var way = new AIWayMemory();
        var spot = way.NoteFlight(16, 0, CombatFleeCause.Boss, 1, FightSpotParams.Default);
        var facts = new MoveRunFacts { Step = GoalKind.Home, Way = way, Now = 10f, HasDest = true };
        var grave = new MoveRunRow { Kind = "grave", Progress = true, InHotZone = true, HotZoneSpotId = spot.Id };
        check(AIBrain.FledBoundaryForTest(facts, grave).id < 0, "a nearby grave does not block a home trip");
        facts.Step = GoalKind.Grave;
        check(AIBrain.FledBoundaryForTest(facts, grave).id == spot.Id, "the goal grave can block its own approach");
        grave.Progress = false;
        check(AIBrain.FledBoundaryForTest(facts, grave).id < 0, "another grave is not the grave goal");
        facts.Step = GoalKind.Home;
        facts.DestFar = new DestGlobalFacts { Kind = DestGlobalKind.ZoneShut, ZoneShutSpotId = spot.Id };
        var open = new MoveRunRow { Kind = "dig", ExKey = "dig:0,0", Dest = true, DestWalls = 2 };
        var cont = new MoveRow { Kind = "continue", Progress = true };
        facts.RunningKey = "dig:0,0";
        var shut = AIBrain.FledBoundaryForTest(facts);
        var local = AIBrain.FledBoundaryForTest(facts, open);
        var running = AIBrain.FledBoundaryForTest(facts, cont);
        check(shut.id == spot.Id && !shut.firstLayer && local.firstLayer && local.id < 0 && running.firstLayer && running.id < 0,
            "a closed global route only blocks when neither a destination nor a continuing walk can progress");
        open.InHotZone = true; open.HotZoneSpotId = spot.Id;
        check(AIBrain.FledBoundaryForTest(facts, open, cont).firstLayer, "a running detour survives a blocked new destination row");

        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Home, ObjectID.None, "기지", 1, "llm:m#1");
        var approach = new BreakSkill("grave:42") { IsGrave = true };
        AIBody.StartSkill(W, Player, approach, 1);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick(), new AIObservation { pos = float3.zero }, false, false);
        AIBrain.SeedPending();
        bool pending = AIBrain.HeldKeyForTest != null && AIBrain.MovePendingForTest;
        AIBrain.StopPushForTest(W, Player, 2);
        bool dropped = AIBrain.HeldKeyForTest == null && !AIBrain.MovePendingForTest;
        AIBrain.ApplyHeldForTest(2);
        check(pending && dropped && approach.Status == SkillStatus.Cancelled && AIBody.Current == null,
            "stopping a push cancels grave approach, pending move and held switch before same-frame apply");
    }

    static void MoveDangerWaitStop(Action<bool, string> check)
    {
        // RuleDangerWait with c == null stops running destination walk via extracted production StopSkillForDangerWait.
        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Home, ObjectID.None, "기지", 1, "llm:m#1");
        var walk = new TunnelSkill("dig:0,0");
        AIBody.StartSkill(W, Player, walk, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = StepScriptState.RuleDangerWait, Why = "위험 구역 대기" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        check(AIBody.Current == null && walk.Status == SkillStatus.Cancelled && AIBody.Stops == 1 && walk.Reason == "위험 구역 대기: 작업 중단",
            $"MoveScriptApply stops running walk on RuleDangerWait with null pick (cur={AIBody.Current?.Key}, stops={AIBody.Stops}, reason='{walk.Reason}')");

        // M-따라가기위험대기 with c == null also stops running movement via production StopSkillForDangerWait.
        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Follow, ObjectID.None, "호스트", 1, "llm:m#2");
        var followWalk = new TunnelSkill("follow:host");
        AIBody.StartSkill(W, Player, followWalk, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = "M-따라가기위험대기", Why = "따라가기 위험 대기" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        check(AIBody.Current == null && followWalk.Status == SkillStatus.Cancelled && AIBody.Stops == 1 && followWalk.Reason == "위험 구역 대기: 작업 중단",
            $"MoveScriptApply stops running walk on M-따라가기위험대기 with null pick (cur={AIBody.Current?.Key}, stops={AIBody.Stops}, reason='{followWalk.Reason}')");

        // Ordinary null pick (e.g. M-할일없음) does not invoke StopSkillForDangerWait.
        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Home, ObjectID.None, "기지", 1, "llm:m#3");
        var keepWalk = new TunnelSkill("dig:0,0");
        AIBody.StartSkill(W, Player, keepWalk, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = "M-할일없음", Why = "할 일 없음" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        check(AIBody.Current == keepWalk && keepWalk.Status == SkillStatus.Running && AIBody.Stops == 0,
            $"MoveScriptApply leaves running skill intact on non-danger null pick (cur={AIBody.Current?.Key}, stops={AIBody.Stops})");

        // Production StopSkillForDangerWait preserves running away: and eat: skills.
        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Home, ObjectID.None, "기지", 1, "llm:m#4");
        var awaySkill = new ProbeSkill("away:near");
        AIBody.StartSkill(W, Player, awaySkill, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = StepScriptState.RuleDangerWait, Why = "위험 구역 대기" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        bool awayKept = AIBody.Current == awaySkill && awaySkill.Status == SkillStatus.Running && AIBody.Stops == 0;

        Harness.Reset();
        AIGoals.SetGoal(W, Player, GoalKind.Home, ObjectID.None, "기지", 1, "llm:m#5");
        var eatSkill = new EatSkill(ObjectID.CopperOre);
        AIBody.StartSkill(W, Player, eatSkill, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = StepScriptState.RuleDangerWait, Why = "위험 구역 대기" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        bool eatKept = AIBody.Current == eatSkill && eatSkill.Status == SkillStatus.Running && AIBody.Stops == 0;
        check(awayKept && eatKept,
            $"Production StopSkillForDangerWait preserves away: and eat: skills (awayKept={awayKept}, eatKept={eatKept})");
    }

    static void FledDetourAndGraveExecution(Action<bool, string> check)
    {
        // 1) WalkOnly dest approach preserves running BreakSkill(IsGrave=true) while still stopping non-grave BreakSkill
        Harness.Reset();
        var dp = new Entity { Index = 1 };
        AIBrain.RegisterDestApproachArea(new DestApproachArea { Id = "wo-grave", OwnsGoal = () => true });
        AIGoals.SetGoal(W, dp, GoalKind.Place, ObjectID.Torch, "횃불", 1, "llm:g#1");
        AIBody.PosValue = float3.zero;
        AIBrain.SetCombatForTest(false);
        AIDetonate.Waiting = false;
        var woReq = new DestApproachProbe
        {
            X = 18, Y = 0, WalkOnly = true,
            Prefix = "놓기 자리 접근", TargetLabel = "기지 계획 자리 (18,0)", TargetKey = "plan:g1@18,0",
        };
        bool woOn = AIBrain.RequestDestApproach(W, dp, "wo-grave", in woReq, triggerRebuild: false) && AIBrain.DestApproachWalkOnlyForBody;
        var grBk = new BreakSkill("grave:10") { IsGrave = true };
        AIBody.StartSkill(W, dp, grBk, 1f);
        AIBrain.RunStopNonWalkOnlySkillForDestApproachForTest(W, dp);
        bool gravePreserved = woOn && AIBody.Current == grBk && AIBody.Stops == 0;

        var normBk = new BreakSkill("break:11") { IsGrave = false };
        AIBody.StartSkill(W, dp, normBk, 2f);
        AIBrain.RunStopNonWalkOnlySkillForDestApproachForTest(W, dp);
        bool nonGraveStopped = AIBody.Current == null && AIBody.Stops == 1;
        check(gravePreserved && nonGraveStopped,
            $"StopNonWalkOnlySkillForDestApproach preserves BreakSkill(IsGrave) and stops non-grave (woOn={woOn}, grave={gravePreserved}, nonGrave={nonGraveStopped})");

        // 2) NoteDangerWaitReport: 14.9s=0 -> 15.0s=1 replan -> 30.0s=still 1, pure fact wording without "우회 경로 없음"
        void TickWait(string owner, int rev, string rule, int sid, bool transient, float from, float to, float step = 2f)
        {
            for (float t = from; t < to - 1e-4f; t += step)
                AIBrain.RunNoteDangerWaitForTest(W, Player, owner, rev, rule, sid, transient, t);
            AIBrain.RunNoteDangerWaitForTest(W, Player, owner, rev, rule, sid, transient, to);
        }

        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:d#1");
        int rev1 = AIGoals.GoalRevision;
        var spot = AIWayLayer.Memory.Of().NoteFlight(12f, 4f, CombatFleeCause.Unwinnable, 5f, FightSpotParams.Default);
        TickWait("move", rev1, StepScriptState.RuleDangerWait, spot.Id, false, 10f, 24.9f);
        int repBefore = AIPlanner.Replans;
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", rev1, StepScriptState.RuleDangerWait, spot.Id, false, 25.0f);
        int repAt15 = AIPlanner.Replans;
        var inFlightAt15 = AIPlanner.InFlightEventRecordsForTest();
        string obsAt15 = inFlightAt15.Count > 0 ? inFlightAt15[inFlightAt15.Count - 1].ObsText : "";
        AIPlanner.CompleteTransport();
        TickWait("move", rev1, StepScriptState.RuleDangerWait, spot.Id, false, 27.0f, 40.0f);
        int repAt30 = AIPlanner.Replans;
        check(repBefore == 0 && repAt15 == 1 && repAt30 == 1
            && obsAt15.Contains("안전거리 대기") && !obsAt15.Contains("우회 경로 없음"),
            $"NoteDangerWaitReport 15s cadence & pure fact text: before={repBefore}, at15={repAt15}, at30={repAt30}, obs='{obsAt15}'");

        // 3) GoalRevision change & 4s continuity gap reset Since; stale ownerGoalRev / transientWait / follow-wait ignored
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "첫목적지", 1, "llm:d#2a");
        int revA = AIGoals.GoalRevision;
        var spotGap = AIWayLayer.Memory.Of().NoteFlight(12f, 4f, CombatFleeCause.Unwinnable, 5f, FightSpotParams.Default);
        TickWait("move", revA, StepScriptState.RuleDangerWait, spotGap.Id, false, 10f, 24f); // 14s under revA
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "새목적지", 1, "llm:d#2b");
        int revB = AIGoals.GoalRevision;
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", revA, StepScriptState.RuleDangerWait, spotGap.Id, false, 25f); // stale rev ignored
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", revB, StepScriptState.RuleDangerWait, spotGap.Id, true, 25f);  // transientWait ignored
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", revB, "M-따라가기위험대기", spotGap.Id, false, 25f);            // follow wait ignored
        TickWait("move", revB, StepScriptState.RuleDangerWait, spotGap.Id, false, 26f, 40f); // 14s under revB -> 0 replan (Since reset on rev change)
        int repRev14 = AIPlanner.Replans;
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", revB, StepScriptState.RuleDangerWait, spotGap.Id, false, 41f); // 15s under revB -> 1 replan
        int repRev15 = AIPlanner.Replans;
        AIPlanner.CompleteTransport();

        // 4s gap (50f -> 56f) resets Since to 56f under a fresh GoalRevision
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "공백목적지", 1, "llm:d#2c");
        int revC = AIGoals.GoalRevision;
        TickWait("move", revC, StepScriptState.RuleDangerWait, spotGap.Id, false, 42f, 50f); // 8s accumulated
        TickWait("move", revC, StepScriptState.RuleDangerWait, spotGap.Id, false, 56f, 70f); // 6s gap (>4s) resets Since to 56f; at 70f only 14s
        int repGap14 = AIPlanner.Replans;
        AIBrain.RunNoteDangerWaitForTest(W, Player, "move", revC, StepScriptState.RuleDangerWait, spotGap.Id, false, 71f); // 15s since 56f -> +1
        int repGap15 = AIPlanner.Replans;
        check(repRev14 == 0 && repRev15 == 1 && repGap14 == 1 && repGap15 == 2,
            $"NoteDangerWaitReport goalRev/gap/exclusions: rev14={repRev14}, rev15={repRev15}, gap14={repGap14}, gap15={repGap15}");

        // 4) GoalKind.None uses AddEventRecord only (0 replans); Maintenance 15s wakes once
        Harness.Reset();
        AIPlanner.Auto = true;
        var spotNone = AIWayLayer.Memory.Of().NoteFlight(8f, 0f, CombatFleeCause.Unwinnable, 5f, FightSpotParams.Default);
        TickWait("none", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotNone.Id, false, 10f, 25f);
        var pendingNone = AIPlanner.PendingEventRecordsForTest();
        bool noneEventOnly = AIPlanner.Replans == 0 && pendingNone.Count == 1
            && pendingNone[0].Kind == EventKind.ExecutionObserved
            && pendingNone[0].ObsText.Contains("안전거리 대기")
            && !pendingNone[0].ObsText.Contains("우회 경로 없음");

        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Maintenance, ObjectID.None, "정비", 1, "llm:maint#1");
        var spotMaint = AIWayLayer.Memory.Of().NoteFlight(8f, 0f, CombatFleeCause.Unwinnable, 5f, FightSpotParams.Default);
        TickWait("maintenance", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotMaint.Id, false, 10f, 25f);
        bool maintWoke = AIPlanner.Replans == 1;
        check(noneEventOnly && maintWoke,
            $"NoteDangerWaitReport GoalKind.None event-only & Maintenance wake: noneOk={noneEventOnly}, maintWoke={maintWoke}");

        // 5) 2nd flight MoveRunPick.SaySpotId duplicate suppression vs SaySpotId == -1
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:s#1");
        var spotSay = AIWayLayer.Memory.Of().NoteFlight(10f, 0f, CombatFleeCause.Health, 5f, FightSpotParams.Default);
        AIWayLayer.Memory.Of().NoteFlight(10f, 0f, CombatFleeCause.Health, 8f, FightSpotParams.Default);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = StepScriptState.RuleDangerWait, Why = "2차 도주", Replan = true, ReplanReason = "2차 도주", SaySpotId = spotSay.Id },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        AIPlanner.CompleteTransport();
        int replansAfterSay = AIPlanner.Replans;
        TickWait("move", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotSay.Id, false, 10f, 26f);
        bool suppressedExactSpot = AIPlanner.Replans == replansAfterSay;

        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:s#2");
        var spotOther = AIWayLayer.Memory.Of().NoteFlight(10f, 0f, CombatFleeCause.Unwinnable, 5f, FightSpotParams.Default);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Index = -1, Rule = "M-할일없음", Why = "다른 사유", Replan = true, ReplanReason = "다른 사유", SaySpotId = -1 },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: null);
        AIBrain.RunMoveScriptApplyForTest(W, Player, 10f);
        AIPlanner.CompleteTransport();
        int replansAfterOther = AIPlanner.Replans;
        TickWait("move", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotOther.Id, false, 10f, 26f);
        bool unsuppressedMinusOne = AIPlanner.Replans == replansAfterOther + 1;
        check(suppressedExactSpot && unsuppressedMinusOne,
            $"MoveRunPick.SaySpotId dedup: exactSpotSuppressed={suppressedExactSpot}, minusOneStillWakes={unsuppressedMinusOne}");

        // 6) MoveScriptEnded floor-hazard 2 types apply 30s cooldown; 4 non-floor types & plain cancel do not
        string[] floorReasons = { HazardStepSkill.NameDamageFloor + "으로 중단", HazardStepSkill.NameContHazard + "으로 중단" };
        bool floorCoolOk = true;
        for (int i = 0; i < floorReasons.Length; i++)
        {
            Harness.Reset();
            AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:hc#" + i);
            string key = "grave:" + (70 + i);
            AIBrain.CommitGraveFollowForTest(key);
            var bk = new BreakSkill(key) { IsGrave = true, Status = SkillStatus.Cancelled, Reason = floorReasons[i] };
            AIBrain.RunMoveScriptEndedForTest(bk, 100f);
            if (!AIBrain.IsGraveHazardCoolingForTest(key, 129f) || AIBrain.IsGraveHazardCoolingForTest(key, 131f))
                floorCoolOk = false;
        }
        string[] nonFloorReasons = { "비전투 탄 비킴", "원거리 사선 이탈", "근접 전조 비킴", "보스 통과 횡회피", "사용자 중단" };
        bool nonFloorNoCoolOk = true;
        for (int i = 0; i < nonFloorReasons.Length; i++)
        {
            Harness.Reset();
            AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:nhc#" + i);
            string key = "grave:" + (80 + i);
            AIBrain.CommitGraveFollowForTest(key);
            var bk = new BreakSkill(key) { IsGrave = true, Status = SkillStatus.Cancelled, Reason = nonFloorReasons[i] };
            AIBrain.RunMoveScriptEndedForTest(bk, 100f);
            if (AIBrain.IsGraveHazardCoolingForTest(key, 101f))
                nonFloorNoCoolOk = false;
        }
        check(floorCoolOk && nonFloorNoCoolOk,
            $"MoveScriptEnded grave hazard cancel filter: floor2Cool={floorCoolOk}, nonFloor5NoCool={nonFloorNoCoolOk}");

        // 7) InvalidateMoveFledRound clears cache and records 15s guard block per (target, fledSig)
        Harness.Reset();
        var tile = new int2(12, 5);
        AIBrain.SeedMoveFledRoundForTest(tile);
        int beforeInv = AIBrain.MoveFledRoundCountForTest;
        AIBrain.InvalidateMoveFledRound(tile, guardCancelled: true, fledSig: 12345L, now: 100f);
        bool guardBlocked = AIBrain.IsMoveFledGuardBlockedForTest(tile, 12345L, 114.9f)
            && !AIBrain.IsMoveFledGuardBlockedForTest(tile, 99999L, 110f)
            && !AIBrain.IsMoveFledGuardBlockedForTest(tile, 12345L, 115.1f);
        AIBrain.InvalidateMoveFledRound(tile, guardCancelled: true, fledSig: 12345L, now: 200f);
        AIBrain.MoveFledRoundsClear();
        bool clearedByReset = !AIBrain.IsMoveFledGuardBlockedForTest(tile, 12345L, 205f);
        check(beforeInv == 1 && AIBrain.MoveFledRoundCountForTest == 0 && guardBlocked && clearedByReset,
            $"InvalidateMoveFledRound cache & 15s guard block (before={beforeInv}, after={AIBrain.MoveFledRoundCountForTest}, blocked={guardBlocked}, cleared={clearedByReset})");

        // 8) InspectOwnGraveHazard uses AIEdge.StandOk (excludes objects & shut doors), keeps SafeStand off on normal graves, and finds safe stand on hazardous graves
        Harness.Reset();
        var graveAt = new int2(10, 0);
        var meAt = new int2(8, 0);
        AITileReader.WalkableHook = p => true;
        AIBrain.InspectOwnGraveHazardForTest(W, dp, meAt, graveAt, out bool nGraveHaz, out bool nAdjHaz, out bool nFound, out _);
        bool normalOk = !nGraveHaz && !nAdjHaz && nFound;

        // Adjacent hazard at (10,1), object at nearest (9,0), shut door at (10,-1) -> picks remaining safe StandOk tile (11,0)
        AIContinuousHazard.TileHazardousHook = (x, y) => x == 10 && y == 1;
        AIObjects.BlockedForTest.Add(new int2(9, 0));
        AIEdge.ShutDoorsForTest.Add(new int2(10, -1));
        AIBrain.InspectOwnGraveHazardForTest(W, dp, meAt, graveAt, out bool aGraveHaz, out bool aAdjHaz, out bool aFound, out int2 aStand);
        bool standOkFilter = !aGraveHaz && aAdjHaz && aFound && aStand.Equals(new int2(11, 0));

        // Hazardous grave tile itself with (11,0) safe -> graveTileHaz=true, foundSafeStand=true at (11,0)
        AIContinuousHazard.TileHazardousHook = (x, y) => (x == 10 && y == 0) || (x == 10 && y == 1);
        AIBrain.InspectOwnGraveHazardForTest(W, dp, meAt, graveAt, out bool hGraveHaz, out _, out bool hFound, out int2 hStand);
        bool hazGraveWithSafeStand = hGraveHaz && hFound && hStand.Equals(new int2(11, 0));

        // All 4 cardinals blocked/hazardous -> foundSafeStand=false
        AIObjects.BlockedForTest.Add(new int2(11, 0));
        AIBrain.InspectOwnGraveHazardForTest(W, dp, meAt, graveAt, out bool allGraveHaz, out _, out bool allFound, out _);
        bool allBlockedOk = allGraveHaz && !allFound;
        check(normalOk && standOkFilter && hazGraveWithSafeStand && allBlockedOk,
            $"InspectOwnGraveHazard StandOk & hazard split: normal={normalOk}, filter={standOkFilter}({aStand}), hazSafe={hazGraveWithSafeStand}({hStand}), allBlocked={allBlockedOk}");

        // 9) FledDetourCrossesAvoidZone rejects detours crossing LLM avoid_zone and exempts headed graves
        var avoidList = new List<AvoidZone> { new AvoidZone { X = 10, Y = 12, R = 4, Why = "위험" } };
        var badDetour = new List<int2> { new int2(0, 0), new int2(0, 12), new int2(20, 12), new int2(20, 0) };
        var goodDetour = new List<int2> { new int2(0, 0), new int2(0, -12), new int2(20, -12), new int2(20, 0) };
        bool azBad = AIBrain.FledDetourCrossesAvoidZoneForTest(avoidList, float3.zero, new int2(20, 0), badDetour, headedGrave: false);
        bool azGood = !AIBrain.FledDetourCrossesAvoidZoneForTest(avoidList, float3.zero, new int2(20, 0), goodDetour, headedGrave: false);
        bool azHeadedGrave = !AIBrain.FledDetourCrossesAvoidZoneForTest(avoidList, float3.zero, new int2(20, 0), badDetour, headedGrave: true);
        check(azBad && azGood && azHeadedGrave,
            $"FledDetourCrossesAvoidZone LLM avoid_zone recheck: bad={azBad}, good={azGood}, headedGraveExempt={azHeadedGrave}");

        // 10) NoteDangerWaitReport live recheck suppresses stale report when 1st-flight gate is already open, and wakes when gate is closed
        Harness.Reset();
        AIPlanner.Auto = true;
        AIGoals.SetGoal(W, Player, GoalKind.Goto, ObjectID.None, "동굴", 1, "llm:live#1");
        var spotFirst = AIWayLayer.Memory.Of().NoteFlight(10f, 0f, CombatFleeCause.Health, 5f, FightSpotParams.Default);
        AIBrain.LiveDangerHpForTest = 100; AIBrain.LiveDangerMaxHpForTest = 100; // gate open
        TickWait("move", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotFirst.Id, false, 10f, 26f);
        bool staleSuppressed = AIPlanner.Replans == 0;
        AIBrain.LiveDangerHpForTest = 50; // gate closed (50% < 80%, has heal food)
        AIBrain.LiveDangerHasHealFoodForTest = true;
        TickWait("move", AIGoals.GoalRevision, StepScriptState.RuleDangerWait, spotFirst.Id, false, 28f, 44f);
        var inFlightClosed = AIPlanner.InFlightEventRecordsForTest();
        bool closedWoke = AIPlanner.Replans == 1 && inFlightClosed.Count > 0 && inFlightClosed[inFlightClosed.Count - 1].ObsText.Contains("체력 회복 문 닫힘");
        check(staleSuppressed && closedWoke,
            $"NoteDangerWaitReport live gate recheck: staleOpenSuppressed={staleSuppressed}, closedGateWoke={closedWoke}");
    }

    static void Motion(Action<bool, string> check)
    {
        Gather();
        var running = new ProbeSkill("previous") { Run = 1 };
        AIBody.StartSkill(W, Player, running, 0);
        AIMotion.AtBoundary = false;
        Select(10, Ore());
        AIBrain.ApplyPicksForTest(10.1f);
        bool held = AIBrain.HeldKeyForTest == "mine:2,0" && AIBody.Current == running;
        AIMotion.AtBoundary = true;
        AIBrain.ApplyHeldForTest(10.2f);
        check(held && AIBody.Current?.Key == "mine:2,0" && !AIBrain.HasPendingChoices,
            "a real gather switch waits for a motion boundary and applies once");

        Gather();
        AIBody.StartSkill(W, Player, new ProbeSkill("previous"), 0);
        AIMotion.AtBoundary = false;
        Select(20, Ore());
        AIBrain.ApplyPicksForTest(20.1f);
        bool before = AIBrain.HeldKeyForTest == "mine:2,0";
        AIMotion.AtBoundary = true;
        AIBrain.TakeCombatForTest(new CombatScriptState(2));
        check(before && !AIBrain.HasPendingChoices && AIBody.Current?.Key == "previous",
            "combat takeover at the same boundary drops a held choice before it can start");
    }
}
