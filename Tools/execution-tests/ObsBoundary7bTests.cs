// Live production execution-tests for upper observation boundary, AISkill ObserveOnce/RefreshPendingObservation
// tick state, mirror lifetime across goal change and combat hand-back, atomic observation removal,
// explicit limits, local menu holds, life failures and the actual report JSON.
using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Mathematics;
using UnityEngine.Networking;
using UnityEngine;

public static class ObsBoundary7bTests
{
    static string Esc(string s) => AIPlanReport.EscOf(s);

    public static void Run(Action<bool, string> check)
    {
        TestObserveOnceTickOrderAndRefresh(check);
        TestGoalChangeAndCombatHandbackLifetime(check);
        TestAtomicRemoveObservation(check);
        TestEnforceExplicitLimit(check);
        TestLifeExecutionFailures(check);
        TestGoalBlockedSpacingProduction(check);
        TestGoalBlockedChanges(check);
    }

    static void TestObserveOnceTickOrderAndRefresh(Action<bool, string> check)
    {
        // Sequence: lowerOnly A -> allowed B -> re-observe A -> RefreshPendingObservation must clear upper part1
        // while the current skill retains A and active observations keep only B.
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리 모으기", 10, "llm:a#1");
        var skill = new ProbeSkill("gather:1") { Name = "묶음 채집", Run = 11 };
        AIBody.StartSkill(w, p, skill, 0f);

        Time.realtimeSinceStartup = 1f;
        skill.BeginObservationTick();
        skill.Observe("lower-A", "새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음.", lowerOnly: true);
        var obsAfterA = AIBrain.PeekExecutionObs();
        string fieldAfterA = AIReportObs.ExecutionField(obsAfterA, LifeObsFact.Empty, Esc);
        string retainedAfterA = AIBrain.RetainedExecutionReason;

        Time.realtimeSinceStartup = 2f;
        skill.BeginObservationTick();
        skill.Observe("upper-B", "상한 도달");
        var obsAfterB = AIBrain.PeekExecutionObs();
        string fieldAfterB = AIReportObs.ExecutionField(obsAfterB, LifeObsFact.Empty, Esc);

        // Re-observe A (already in _observations): tick state must flip back to lowerOnly A before early return
        Time.realtimeSinceStartup = 3f;
        skill.BeginObservationTick();
        skill.Observe("lower-A", "새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음.", lowerOnly: true);

        // RefreshPendingObservation after ExecutionReviewSeconds: the skill refreshes A, upper mirror clears (no stale B in part1)
        Time.realtimeSinceStartup = 6f;
        skill.RefreshPendingObservation(6f);
        var obsAfterRefresh = AIBrain.PeekExecutionObs();
        string fieldAfterRefresh = AIReportObs.ExecutionField(obsAfterRefresh, LifeObsFact.Empty, Esc);

        check(fieldAfterA == "\"execution_observation\":\"없음\","
            && retainedAfterA == "묶음 채집: 새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음."
            && fieldAfterB == "\"execution_observation\":\"실행 중 관측: 상한 도달\","
            && obsAfterRefresh.Reason == ""
            && fieldAfterRefresh == "\"execution_observation\":\"실행 중 관측: 상한 도달\","
            && AIBrain.RetainedExecutionReason == "묶음 채집: 새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음. (대기 조건 재관측, 현재 실행 6.0초 경과)"
            && obsAfterRefresh.ActiveObservations.Count == 1 && obsAfterRefresh.ActiveObservations[0].Key == "upper-B"
            && skill.ExecutionObservations.Count == 2
            && skill.ExecutionObservations[0] == "새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음."
            && skill.ExecutionObservations[1] == "상한 도달",
            "OB7B-1: production ObserveOnce lowerOnly A -> upper B -> re-observe A -> RefreshPendingObservation keeps only B in the upper report and A in the local refresh");
    }

    static void TestGoalChangeAndCombatHandbackLifetime(Action<bool, string> check)
    {
        // 1) Goal change clears upper mirror; same running skill refreshing later attributes to its original GoalRev/GoalText
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리 10개", 10, "llm:a#1");
        int oldRev = AIGoals.GoalRevision;
        string oldText = AIGoals.Goal.Text;
        var skill = new ProbeSkill("gather:2") { Name = "채집", Run = 22 };
        AIBody.StartSkill(w, p, skill, 0f);

        Time.realtimeSinceStartup = 1f;
        skill.BeginObservationTick();
        skill.Observe("wait-1", "광맥 대기");
        var beforeGoalChange = AIBrain.PeekExecutionObs();

        // Switch goal without stopping the skill (as when upper goal changes while a run continues)
        AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "탐험", 1, "llm:a#2");
        int newRev = AIGoals.GoalRevision;
        AIBody.Current = skill;
        var rightAfterGoalChange = AIBrain.PeekExecutionObs();

        // Skill refreshes the same condition under the new goal -> upper mirror must carry oldRev / oldText (source attribution)
        Time.realtimeSinceStartup = 5f;
        skill.BeginObservationTick();
        skill.Observe("wait-1", "광맥 대기");
        skill.RefreshPendingObservation(5f);
        var afterRefresh = AIBrain.PeekExecutionObs();
        string fieldAfterRefresh = AIReportObs.ExecutionField(afterRefresh, LifeObsFact.Empty, Esc);

        check(beforeGoalChange.GoalRev == oldRev && beforeGoalChange.Reason == "채집: 광맥 대기"
            && rightAfterGoalChange.Reason == "" && rightAfterGoalChange.GoalRev == newRev
            && afterRefresh.GoalRev == oldRev && afterRefresh.GoalText == oldText && afterRefresh.Run == 22
            && fieldAfterRefresh == $"\"execution_observation\":\"앞 목표 '{oldText}'에서 이어 실행 중: 광맥 대기\",",
            "OB7B-2: OnGoalObservationChanged clears upper mirror and subsequent RefreshPendingObservation attributes to source.ObservationGoalRevision/Text");

        // 2) CombatScriptDropWalkObservations hand-back clears both ExecutionReason and upper mirror
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "탐험", 1, "llm:a#3");
        var cb = new CombatScriptSkill("combat_script") { Run = 33 };
        AIBody.StartSkill(w, p, cb, 0f);
        AIBrain.ObserveExecution("전투 스크립트: 길이 막힘", cb, obsKey: "cb-walk");
        var beforeHandback = AIBrain.PeekExecutionObs();
        cb.SetEndForTest(SkillStatus.Done);
        var st = new CombatScriptState(1u) { FightN = 1 };
        AIBrain.CombatScriptSkillEndForTest(cb, st, 10f);
        var afterHandback = AIBrain.PeekExecutionObs();
        check(beforeHandback.Reason == "전투 스크립트: 길이 막힘"
            && AIBrain.RetainedExecutionReason == ""
            && afterHandback.Reason == ""
            && afterHandback.SkillName == ""
            && afterHandback.Key == "",
            "OB7B-3: CombatScriptDropWalkObservations clears upper mirror alongside ExecutionReason");
    }

    static void TestAtomicRemoveObservation(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "제작", 1, "llm:a#4");
        var skill = new ProbeSkill("craft:1") { Name = "제작", Run = 44 };
        AIBody.StartSkill(w, p, skill, 0f);

        skill.Observe("k0", "하위 전용 0", lowerOnly: true);
        skill.Observe("k1", "상위 대기 1");
        skill.Observe("k2", "하위 전용 2", lowerOnly: true);
        skill.Observe("k3", "상위 관측 3");

        // Remove middle indices in reverse order (as AICraft.cs:1133 does)
        skill.DropObservationAt(2);
        skill.DropObservationAt(0);
        var obs = AIBrain.PeekExecutionObs();
        check(skill.ExecutionObservations.Count == 2
            && skill.ExecutionObservationMeta.Count == 2
            && skill.ExecutionObservations[0] == "상위 대기 1"
            && skill.ExecutionObservations[1] == "상위 관측 3"
            && obs.ActiveObservations.Count == 2
            && obs.ActiveObservations[0].Key == "k1" && obs.ActiveObservations[0].Text == "상위 대기 1"
            && obs.ActiveObservations[1].Key == "k3" && obs.ActiveObservations[1].Text == "상위 관측 3",
            "OB7B-4: RemoveExecutionObservationAt keeps ExecutionObservations and ExecutionObservationMeta 1:1 synchronized");
    }

    static void TestEnforceExplicitLimit(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIPlanner.Auto = true;
        AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = "llm:a#5" }, null);
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:a#5", null, -1, -1, null, null, 10, 1);
        var mine = new AICandidate { kind = "gather_group", key = "ore-patch", itemId = ObjectID.CopperOre, progress = true, gather = new AIGatherSelection() };
        AIExpedition.Compose(w, p, new AIObservation(), new List<AICandidate> { mine });
        AIBrain.ApplyCandidate(mine, 0f);
        AIGathering.LimitBlock = "원부탁#1 CopperOre 최대 10 도달";
        AIExpedition.EnforceExplicitLimit(w, p, 2f);

        var obs = AIBrain.PeekExecutionObs();
        var pendingEvs = AIPlanner.EventsSnapshotForTest();
        string expectedUpper = "명시 확보 조건으로 추가 몸 입력 보류: 원부탁#1 CopperOre 최대 10 도달";
        check(AIBrain.RetainedExecutionReason == expectedUpper && obs.Reason == expectedUpper
            && AIBody.Current == null && AIGoals.Goal.kind == GoalKind.Gather && AIPlanner.Orders.Latest.Open
            && pendingEvs.Count == 1 && pendingEvs[0] == $"실행 관측({expectedUpper})",
            "OB7B-5: the explicit limit stops input, keeps the goal and order, and reports a single unadorned fact");
    }

    static JsonElement SentReport()
    {
        using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
            return doc.RootElement.GetProperty("report").Clone();
    }

    // The world supplies a completed skill. The production life binding, skill end, failure ledger and planner handle it.
    sealed class LifeRun : ProbeSkill, ILifeResult
    {
        public int ConfirmedWork { get; set; }
        public int ConfirmedReceived => ConfirmedWork;
        public int RequestedWork => 2;
        public string ResultStage => "received";
        public LifeRun(int run, string name) : base("life:" + name) { Run = run; Name = name; }
    }

    static LifeRun StartLife(int run, string name = "제작")
    {
        var skill = new LifeRun(run, name);
        var selection = AILife.ForGoal(AIGoals.Goal);
        var row = new AICandidate { kind = selection.Branch, key = skill.Key, life = selection };
        AILife.Starting(row, skill);
        AIBody.StartSkill(Harness.World, Harness.Player, skill, Time.realtimeSinceStartup);
        return skill;
    }

    static void EndLife(LifeRun skill, string reason, int done = 0)
    {
        skill.Status = reason == null ? SkillStatus.Done : SkillStatus.Failed;
        skill.Reason = reason ?? "";
        skill.ConfirmedWork = done;
        AIBody.Current = null;
        AIBrain.OnSkillEnded(skill, ++Time.realtimeSinceStartup);
    }

    static void HandOffLife()
    {
        AIExpedition.Compose(Harness.World, Harness.Player, new AIObservation(), new List<AICandidate>());
        AIExpedition.ChoicesSent();
    }

    static void TestLifeExecutionFailures(Action<bool, string> check)
    {
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Craft, ObjectID.Wood, "제작", 4, "llm:a#6");
        for (int i = 0; i < 4; i++)
        {
            HandOffLife();
            check(AIPlanner.Replans == 0 && !AIPlanner.Pending && AIPlanner.Cur.Events.LastSeq == 0 && !AILife.PeekUpperObs().HasResult,
                $"OB7B-6: a hand-off with no ended life execution has no upper effect and no result (pass {i + 1})");
        }

        const string reason = "작업대가 닿지 않음";
        const string repeat = "'제작'(제작 · Wood) 실행이 같은 이유(작업대가 닿지 않음)로 2번 연달아 실패함";
        int rev = AIGoals.GoalRevision;
        EndLife(StartLife(1), reason);
        HandOffLife();
        check(AIPlanner.Replans == 0 && AIPlanner.Cur.Events.LastSeq == 0
            && AILife.PeekUpperObs().ResultRun == 1 && AIPlanner.Cur.Failures.PendingGroupCount == 1,
            "OB7B-6a: a first no-progress failure records the run without asking for a plan");
        ReportSendGuardTests.QueueBusyThenKeep(1, rev);
        EndLife(StartLife(2), reason);
        HandOffLife();
        var records = AIPlanner.InFlightEventRecordsForTest();
        var report = SentReport();
        var recent = TestExecInputs.TimelineFailureGroups(report);
        var evTexts = TestExecInputs.TimelineEventTexts(report);
        var lifeTexts = TestExecInputs.TimelineTexts(report, "life_observation");
        var execTexts = TestExecInputs.TimelineTexts(report, "execution_observation");
        var lp0 = records.Count == 1 ? records[0].Payload as LifeRepeatFailurePayload : null;
        check(records.Count == 1 && records[0].Kind == EventKind.ExecutionObserved
            && records[0].SubKind == (int)ExecEventKind.General && records[0].GoalRev == rev
            && records[0].ObsText == "" && lp0 != null
            && lp0.Failure.GoalRev == rev && lp0.Failure.Run == 2 && lp0.Failure.Repeats == 2
            && lp0.Failure.SameReason == reason && AILifeWords.RepeatFailureText(lp0.Failure) == repeat
            && AIPlanner.Replans == 1
            && TestExecInputs.TriggerOf(report) == "action_replan"
            && evTexts.Count == 1 && evTexts[0] == "실행 관측(" + repeat + ")"
            && !report.GetRawText().Contains("생활 목록")
            && lifeTexts.Count == 1 && lifeTexts[0].Contains("실패 이유: " + reason)
            && execTexts.Count == 0
            && recent.Count == 1 && recent[0].GetProperty("count").GetInt32() == 2
            && recent[0].GetProperty("goal").GetString() == AIGoals.Goal.Text
            && AILife.PeekUpperObs().ResultRun == 2 && AILife.PeekUpperObs().ResultGoalRev == rev,
            "OB7B-6b: only the second consecutive execution failure requests a plan, with the result and failure ledger in the same report");
        EndLife(StartLife(3), reason);
        HandOffLife();
        check(AIPlanner.Replans == 1 && !AIPlanner.Pending && AIPlanner.Cur.Events.LastSeq == 1
            && AILife.PeekUpperObs().ResultRun == 3, "OB7B-6c: a third failure updates the result without enqueuing a second report");

        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 4f);
        HandOffLife();
        AIPlanner.TickPending(Harness.World, Harness.Player, 8.99f);
        bool pending = AIPlanner.PendingTriggerForTest == "action_replan" && AIPlanner.Cur.Events.PendingCount == 1
            && AIPlanner.Cur.Failures.PendingGroupCount == 1 && UnityWebRequest.SendCalls == 1;
        AIPlanner.TickPending(Harness.World, Harness.Player, 9f);
        var retry = SentReport();
        var retryFails = TestExecInputs.TimelineFailureGroups(retry);
        var retryEvs = TestExecInputs.TimelineEventTexts(retry);
        var resent = AIPlanner.InFlightEventRecordsForTest();
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 10f);
        HandOffLife();
        check(pending && resent.Count == 1 && resent[0].Seq == records[0].Seq && resent[0].GoalRev == rev
            && retryFails.Count == 1 && retryFails[0].GetProperty("count").GetInt32() == 3
            && retryEvs.Count == 1 && retryEvs[0] == "실행 관측(" + repeat + ")"
            && AIPlanner.Cur.LastAnsweredReportId == 2 && !AIPlanner.Pending && !AIPlanner.HasInFlightForTest
            && AIPlanner.Cur.Events.PendingCount == 0 && AIPlanner.Cur.Failures.PendingGroupCount == 0
            && AIPlanner.Cur.Failures.InFlightGroupCount == 0 && UnityWebRequest.SendCalls == 2,
            "OB7B-6 retry: only the planner retries a busy report, preserving the event and merging the third failure until acceptance");

        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#7");
        EndLife(StartLife(4), reason);
        EndLife(StartLife(5), "가방이 가득 참");
        EndLife(StartLife(6), null, 1);
        EndLife(StartLife(7), "가방이 가득 참");
        HandOffLife();
        check(AIPlanner.Cur.Events.LastSeq == 0 && AILife.ConfirmedWork(AIGoals.Goal) == 1
            && AILife.PeekUpperObs().Result.Left == 3, "OB7B-6d: a new cause and a success both break the repeat sequence");
        EndLife(StartLife(8), "가방이 가득 참");
        EndLife(StartLife(9), reason);
        EndLife(StartLife(10), reason);
        HandOffLife();
        records = AIPlanner.InFlightEventRecordsForTest();
        report = SentReport();
        var events = TestExecInputs.TimelineEventTexts(report);
        var lpA = records.Count == 2 ? records[0].Payload as LifeRepeatFailurePayload : null;
        var lpB = records.Count == 2 ? records[1].Payload as LifeRepeatFailurePayload : null;
        const string bagFullRepeat = "'제작'(제작 · Wood) 실행이 같은 이유(가방이 가득 참)로 2번 연달아 실패함";
        check(AIPlanner.Replans == 1 && !AIPlanner.Pending && records.Count == 2 && events.Count == 2
            && lpA != null && lpB != null
            && lpA.Failure.SameReason == "가방이 가득 참" && lpA.Failure.Run == 8 && lpA.Failure.GoalRev == AIGoals.GoalRevision
            && lpB.Failure.SameReason == reason && lpB.Failure.Run == 10 && lpB.Failure.GoalRev == AIGoals.GoalRevision
            && records.TrueForAll(e => e.Kind == EventKind.ExecutionObserved && e.SubKind == (int)ExecEventKind.General && e.ObsText == "" && e.GoalRev == AIGoals.GoalRevision)
            && events[0] == "실행 관측(" + bagFullRepeat + ")"
            && events[1] == "실행 관측(" + repeat + ")"
            && Harness.Trace.Exists(s => s.Contains($"life execution failure goalRev={AIGoals.GoalRevision} run=8 "))
            && Harness.Trace.Exists(s => s.Contains($"life execution failure goalRev={AIGoals.GoalRevision} run=10 ")),
            "OB7B-6e: prior failures and the final request carry their original runs in order and share one upper input");

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.None, "", 4, "llm:a#8", null, -1, -1, "water");
        EndLife(StartLife(11, "물 주기"), "물 없음");
        EndLife(StartLife(12, "물 주기"), "물 없음");
        HandOffLife();
        check(AILife.PeekUpperObs().ResultRun == 12 && AIPlanner.Cur.Failures.PendingGroupCount == 1
            && AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0,
            "OB7B-6f: farm-owned failures remain in the result and ledger without a second owner reporting them");

        TestReplacedLifeRun(check);
        TestLifeQueueOwnership(check);
        TestLifeHandoffN6AndBoundaries(check);
    }

    static void TestReplacedLifeRun(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#9");
        string oldText = AIGoals.Goal.Text;
        int oldRevision = AIGoals.GoalRevision;
        var old = StartLife(21);
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 7, "llm:a#10");
        EndLife(old, "설비가 멀어짐", 1);
        var obs = AIBrain.PeekExecutionObs();
        var ledger = AIPlanner.TakeRecentFailuresFacts(AIPlanner.UnixNowForTest, Time.realtimeSinceStartup);
        AIPlanner.Cur.Failures.Lost();
        AIPlanner.ReportForTest(w, p, "periodic");
        var report = SentReport();
        var execObsTexts = TestExecInputs.TimelineTexts(report, "execution_observation");
        var failGroups = TestExecInputs.TimelineFailureGroups(report);
        check(obs.GoalRev == oldRevision && obs.GoalText == oldText && obs.Run == 21 && obs.IsLifeResult
            && obs.Reason.Contains("목표에 남은 3개") && !AILife.PeekUpperObs().HasResult
            && AILife.ConfirmedWork(AIGoals.Goal) == 0
            && ledger.Groups.Count == 1 && ledger.Groups[0].GoalRev == oldRevision && ledger.Groups[0].Goal == oldText
            && TestExecInputs.TimelineItems(report, "life_observation").Count == 0
            && execObsTexts.Count == 1 && execObsTexts[0] == $"앞 목표 '{oldText}' 실행 결과: {obs.Reason}"
            && failGroups.Count == 1 && failGroups[0].GetProperty("goal").GetString() == oldText,
            "OB7B-6g: a late result keeps its original run, goal, remaining amount and ledger without changing the replacement goal");
        AIPlanner.CompleteTransport();
        EndLife(StartLife(22), "설비가 멀어짐");
        HandOffLife();
        check(AILife.PeekUpperObs().ResultRun == 22 && AILife.PeekUpperObs().Result.Left == 7
            && AIPlanner.Replans == 0 && AIPlanner.Cur.Events.LastSeq == 0,
            "OB7B-6h: an old failure does not count toward the first failure under the replacement goal");
        EndLife(StartLife(23), "설비가 멀어짐");
        HandOffLife();
        var sent = AIPlanner.InFlightEventRecordsForTest();
        check(sent.Count == 1 && sent[0].GoalRev == AIGoals.GoalRevision && AIPlanner.Replans == 1,
            "OB7B-6i: only the second failure on the replacement goal wakes its planner");
    }

    static void TestLifeQueueOwnership(Action<bool, string> check)
    {
        Harness.Reset();
        var w = Harness.World;
        var p = Harness.Player;
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#11");
        string[] reasons = { "첫 원인", "둘째 원인", "셋째 원인", "넷째 원인", "마지막 원인" };
        for (int i = 0; i < reasons.Length; i++)
        {
            EndLife(StartLife(30 + 2 * i), reasons[i]);
            EndLife(StartLife(31 + 2 * i), reasons[i]);
        }
        using (AIAgent.Enter(new AIAgent { Id = "other" }))
        {
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:b#1");
            HandOffLife();
            check(AIPlanner.Replans == 0 && AIPlanner.Cur.Events.LastSeq == 0 && !AILife.PeekUpperObs().HasResult,
                "OB7B-6j: a different member cannot drain another member's failures");
        }
        HandOffLife();
        HandOffLife();
        var rows = AIPlanner.InFlightEventRecordsForTest();
        var sentEvents = TestExecInputs.TimelineEventTexts(SentReport());
        bool ordered = rows.Count == 4 && sentEvents.Count == 4;
        for (int i = 0; ordered && i < 4; i++)
        {
            var lp = rows[i].Payload as LifeRepeatFailurePayload;
            ordered = lp != null && rows[i].ObsText == ""
                && lp.Failure.SameReason == reasons[i + 1] && lp.Failure.GoalRev == AIGoals.GoalRevision
                && rows[i].GoalRev == AIGoals.GoalRevision
                && sentEvents[i] == "실행 관측(" + AILifeWords.RepeatFailureText(lp.Failure) + ")";
        }
        check(ordered && AIPlanner.Replans == 1 && !AIPlanner.Pending && AIPlanner.Cur.Events.PendingCount == 0,
            "OB7B-6k: the queue drops its oldest of five facts, dispatches four in order and drains only once");

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#12");
        EndLife(StartLife(40), reasons[0]);
        EndLife(StartLife(41), reasons[0]);
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#13");
        HandOffLife();
        check(AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0,
            "OB7B-6l: replacing a goal with the same target still clears its undelivered execution failures");
    }

    static LifeRun StartLifeSelection(int run, string name, LifeSelection sel)
    {
        var skill = new LifeRun(run, name);
        var row = new AICandidate { kind = sel.Branch, key = skill.Key, life = sel };
        AILife.Starting(row, skill);
        AIBody.StartSkill(Harness.World, Harness.Player, skill, Time.realtimeSinceStartup);
        return skill;
    }

    static void TestLifeHandoffN6AndBoundaries(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // N6'-5a: n=3 repeated failures at GoalRevision 0 -> ChoicesSent drains queue, adds n-1 force + last RequestReplan,
        // and the same call's sent LastRequestBody carries all 3 events in order with GoalRev=0, distinct Runs, byte-identical text & events_facts.
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.Goal = new AIGoal { kind = GoalKind.Craft, item = ObjectID.Wood, itemName = "나무", count = 4, source = "llm:n6#0" };
            int startRev = AIGoals.GoalRevision; // 0
            string[] reasons = { "작업대가 닿지 않음", "재료가 부족함", "가방에 빈 칸이 없음" };
            int[] expectedRuns = { 52, 54, 56 };
            for (int i = 0; i < reasons.Length; i++)
            {
                EndLife(StartLife(expectedRuns[i] - 1), reasons[i]);
                EndLife(StartLife(expectedRuns[i]), reasons[i]);
            }

            bool hookFired = false, preStateOk = false;
            AIPlanner.BeforeBuildReportHook = _ =>
            {
                hookFired = true;
                var pend = AIPlanner.PendingEventRecordsForTest();
                bool drained = AILife.TakeExecutionFailures().Count == 0;
                bool threeOk = pend.Count == 3;
                for (int i = 0; threeOk && i < 3; i++)
                {
                    var lp = pend[i].Payload as LifeRepeatFailurePayload;
                    threeOk = pend[i].Kind == EventKind.ExecutionObserved
                        && pend[i].SubKind == (int)ExecEventKind.General
                        && pend[i].ObsText == ""
                        && pend[i].GoalRev == 0
                        && lp != null && lp.Failure.GoalRev == 0 && lp.Failure.Run == expectedRuns[i]
                        && lp.Failure.SameReason == reasons[i] && lp.Failure.Repeats == 2
                        && (i < 2 ? (!pend[i].Subject.Flag && pend[i].CauseId == "") : (pend[i].Subject.Flag && pend[i].CauseId == "llm:n6#0"));
                }
                preStateOk = drained && threeOk;
            };
            AIPlanner.LastRequestBody = null;
            HandOffLife();
            AIPlanner.BeforeBuildReportHook = null;

            bool bodyOk = false;
            if (!string.IsNullOrEmpty(AIPlanner.LastRequestBody))
            {
                using (var doc = JsonDocument.Parse(AIPlanner.LastRequestBody))
                {
                    var rep = doc.RootElement.GetProperty("report");
                    var evs = TestExecInputs.TimelineEventTexts(rep);
                    var ef = doc.RootElement.GetProperty("events_facts");
                    bool linesOk = evs.Count == 3
                        && ef.GetProperty("v").GetInt32() == 2
                        && !ef.TryGetProperty("events", out _)
                        && ef.GetProperty("chat").GetArrayLength() == 0
                        && TestExecInputs.TriggerOf(rep) == ReplanWait.Trigger;
                    for (int i = 0; linesOk && i < 3; i++)
                    {
                        string expected = $"실행 관측('제작'(제작 · Wood) 실행이 같은 이유({reasons[i]})로 2번 연달아 실패함)";
                        linesOk = evs[i] == expected;
                    }
                    bodyOk = linesOk;
                }
            }
            var inflight = AIPlanner.InFlightEventRecordsForTest();
            bool inflightOk = inflight.Count == 3
                && inflight[0].GoalRev == 0 && (inflight[0].Payload as LifeRepeatFailurePayload)?.Failure.Run == 52
                && inflight[1].GoalRev == 0 && (inflight[1].Payload as LifeRepeatFailurePayload)?.Failure.Run == 54
                && inflight[2].GoalRev == 0 && (inflight[2].Payload as LifeRepeatFailurePayload)?.Failure.Run == 56;
            // Lost + re-take preserves Payload, GoalRev=0, Run, and Seq
            bool lostOk = false;
            if (inflight.Count == 3)
            {
                long seq0 = inflight[0].Seq, seq1 = inflight[1].Seq, seq2 = inflight[2].Seq;
                AIPlanner.Cur.Events.Lost();
                var retaken = AIPlanner.Cur.Events.Take();
                lostOk = retaken.Count == 3
                    && retaken[0].Seq == seq0 && retaken[0].GoalRev == 0 && (retaken[0].Payload as LifeRepeatFailurePayload)?.Failure.Run == 52
                    && retaken[1].Seq == seq1 && retaken[1].GoalRev == 0 && (retaken[1].Payload as LifeRepeatFailurePayload)?.Failure.Run == 54
                    && retaken[2].Seq == seq2 && retaken[2].GoalRev == 0 && (retaken[2].Payload as LifeRepeatFailurePayload)?.Failure.Run == 56;
            }

            check(startRev == 0 && hookFired && preStateOk && bodyOk && inflightOk && lostOk && AIPlanner.Replans == 1,
                $"9b-A08 N6'-5a: ChoicesSent n=3 GoalRev=0 immediate report (pre={preStateOk}, body={bodyOk}, inflight={inflightOk}, lost={lostOk})");
        }

        // N6'-5b: preserveGoalRev=true keeps GoalRev=0 on both force AddEventRecord and RequestReplan even when AIBrain.GoalRevision > 0;
        // non-life RequestReplan still stamps current AIBrain.GoalRevision.
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:n6#1");
            int curRev = AIBrain.GoalRevision; // > 0
            var fForce = new LifeRepeatFailureFact("제작", "craft", "", "Wood", "", "앞 실패", 2, 0, 61);
            var fReplan = new LifeRepeatFailureFact("제작", "craft", "", "Wood", "", "끝 실패", 2, 0, 62);
            AIPlanner.AddEventRecord(EventRecord.ExecLifeRepeat(fForce), force: true, preserveGoalRev: true);
            AIPlanner.RequestReplan(w, p, EventRecord.ExecLifeRepeat(fReplan), aboutGoal: true);
            var sent = AIPlanner.InFlightEventRecordsForTest();
            bool lifeZeroOk = curRev > 0 && sent.Count == 2
                && sent[0].GoalRev == 0 && sent[0].Unix > 0 && (sent[0].Payload as LifeRepeatFailurePayload)?.Failure.Run == 61 && !sent[0].Subject.Flag
                && sent[1].GoalRev == 0 && sent[1].Unix > 0 && (sent[1].Payload as LifeRepeatFailurePayload)?.Failure.Run == 62 && sent[1].Subject.Flag && sent[1].CauseId == "llm:n6#1";

            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#2");
            int gatherRev = AIBrain.GoalRevision;
            AIPlanner.RequestReplan(w, p, EventRecord.ReplanGatherScriptStall("막힘", Array.Empty<string>(), "구리"), aboutGoal: true);
            var nonLife = AIPlanner.InFlightEventRecordsForTest();
            bool nonLifeStampsCur = gatherRev > 0 && nonLife.Count == 1 && nonLife[0].GoalRev == gatherRev;
            check(lifeZeroOk && nonLifeStampsCur,
                $"9b-A08 N6'-5b: GoalRev=0 preserved on life force+RequestReplan while non-life stamps current GoalRevision (life={lifeZeroOk}, nonLife={nonLifeStampsCur})");
        }

        // N6'-5c: in-flight waiting slot priority (empty & over smelt_overlap) and PendingFree=false (host_said) omits Report call
        {
            // In-flight + smelt_overlap -> action_replan supersedes smelt_overlap, both events queued in order
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:n6#3");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.SetPendingTriggerForTest("smelt_overlap");
            AIPlanner.LastRequestBody = null;
            EndLife(StartLife(71), "원인A"); EndLife(StartLife(72), "원인A");
            EndLife(StartLife(73), "원인B"); EndLife(StartLife(74), "원인B");
            HandOffLife();
            var pendIf = AIPlanner.PendingEventRecordsForTest();
            bool inFlightOk = AIPlanner.LastRequestBody == null
                && AIPlanner.PendingTriggerForTest == ReplanWait.Trigger
                && pendIf.Count == 2
                && (pendIf[0].Payload as LifeRepeatFailurePayload)?.Failure.Run == 72
                && (pendIf[1].Payload as LifeRepeatFailurePayload)?.Failure.Run == 74
                && pendIf[1].Subject.Flag;

            // No in-flight + PendingFree=false (host_said) -> both events queued, Report not called, trigger stays host_said
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:n6#4");
            AIPlanner.SetPendingTriggerForTest("host_said");
            AIPlanner.LastRequestBody = null;
            EndLife(StartLife(81), "원인C"); EndLife(StartLife(82), "원인C");
            EndLife(StartLife(83), "원인D"); EndLife(StartLife(84), "원인D");
            HandOffLife();
            var pendBlocked = AIPlanner.PendingEventRecordsForTest();
            bool pendingFreeFalseOk = AIPlanner.LastRequestBody == null && AIPlanner.Replans == 0
                && AIPlanner.PendingTriggerForTest == "host_said"
                && pendBlocked.Count == 2
                && (pendBlocked[0].Payload as LifeRepeatFailurePayload)?.Failure.Run == 82
                && (pendBlocked[1].Payload as LifeRepeatFailurePayload)?.Failure.Run == 84;
            check(inFlightOk && pendingFreeFalseOk,
                $"9b-A08 N6'-5c: in-flight slot priority ({inFlightOk}) and PendingFree=false omits Report while keeping events ({pendingFreeFalseOk})");
        }

        // N6'-5d: no server / no real goal / Watching off -> ChoicesSent drains queue without re-enqueueing
        {
            // 1) Watching off
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:n6#5a");
            bool drainedWatchOff;
            try
            {
                AIPlanner.IsWatching = false;
                EndLife(StartLife(91), "감시꺼짐"); EndLife(StartLife(92), "감시꺼짐");
                HandOffLife();
                drainedWatchOff = AILife.TakeExecutionFailures().Count == 0 && AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0;
                AIPlanner.ClearIsWatchingOverrideForTest();
                HandOffLife();
                drainedWatchOff &= AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0;
            }
            finally { AIPlanner.ClearIsWatchingOverrideForTest(); }

            // 2) No real goal (unmatched failure queued under GoalKind.None)
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.Goal = new AIGoal { kind = GoalKind.None };
            var noneSel = new LifeSelection { Branch = "craft", Mode = "", Item = "Wood", MatchesGoal = false, Goal = null, GoalRevision = AIGoals.GoalRevision };
            EndLife(StartLifeSelection(93, "제작", noneSel), "목표없음");
            EndLife(StartLifeSelection(94, "제작", noneSel), "목표없음");
            HandOffLife();
            bool drainedNoGoal = AILife.TakeExecutionFailures().Count == 0 && AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0;

            // 3) No server (real goal set without AIExpedition.Observe/Compose so s.Server == null)
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.Goal = new AIGoal { kind = GoalKind.Craft, item = ObjectID.Wood, itemName = "나무", count = 4, source = "llm:n6#5c" };
            EndLife(StartLife(95), "서버없음"); EndLife(StartLife(96), "서버없음");
            AIExpedition.ChoicesSent();
            bool drainedNoServer = AILife.TakeExecutionFailures().Count == 0 && AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0;
            HandOffLife();
            drainedNoServer &= AIPlanner.Cur.Events.LastSeq == 0 && AIPlanner.Replans == 0;

            check(drainedWatchOff && drainedNoGoal && drainedNoServer,
                $"9b-A08 N6'-5d: ChoicesSent drains without re-enqueueing when watching off ({drainedWatchOff}), no real goal ({drainedNoGoal}), or no server ({drainedNoServer})");
        }

        // N6'-5e: second-difference suppression (keeps first Run), clear/clearout alias suppression, rect ordering suppression, bag-tail separation, Reset clearing
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Cook, ObjectID.None, "", 2, "llm:n6#6", null, -1, -1, "put");
            int rev = AIGoals.GoalRevision;
            var cookA = new LifeSelection { Branch = "cook", Mode = "put", Item = "HeartBerry", Second = "GlowTulip", Where = "pot:CookingPot@1,2", MatchesGoal = false, GoalRevision = rev };
            var cookB = new LifeSelection { Branch = "cook", Mode = "put", Item = "HeartBerry", Second = "BombPepper", Where = "pot:CookingPot@1,2", MatchesGoal = false, GoalRevision = rev };
            EndLife(StartLifeSelection(101, "요리", cookA), "솥 소실"); EndLife(StartLifeSelection(102, "요리", cookA), "솥 소실");
            EndLife(StartLifeSelection(103, "요리", cookB), "솥 소실"); EndLife(StartLifeSelection(104, "요리", cookB), "솥 소실");
            var clearA = new LifeSelection { Branch = "cook", Mode = "clear", Where = "pot:CookingPot@1,2", MatchesGoal = false, GoalRevision = rev };
            var clearB = new LifeSelection { Branch = "cook", Mode = "clearout", Where = "pot:CookingPot@1,2", MatchesGoal = false, GoalRevision = rev };
            EndLife(StartLifeSelection(111, "요리", clearA), "솥 비움 실패"); EndLife(StartLifeSelection(112, "요리", clearA), "솥 비움 실패");
            EndLife(StartLifeSelection(113, "요리", clearB), "솥 비움 실패"); EndLife(StartLifeSelection(114, "요리", clearB), "솥 비움 실패");
            var rectA = new LifeSelection { Branch = "farm", Mode = "hoe", Where = "rect:5,9,1,2", MatchesGoal = false, GoalRevision = rev };
            var rectB = new LifeSelection { Branch = "farm", Mode = "hoe", Where = "rect:1,2,5,9", MatchesGoal = false, GoalRevision = rev };
            EndLife(StartLifeSelection(121, "밭 일구기", rectA), "길 없음"); EndLife(StartLifeSelection(122, "밭 일구기", rectA), "길 없음");
            EndLife(StartLifeSelection(123, "밭 일구기", rectB), "길 없음"); EndLife(StartLifeSelection(124, "밭 일구기", rectB), "길 없음");
            var drained = AILife.TakeExecutionFailures();
            bool suppressOk = drained.Count == 3
                && drained[0].Run == 102 && drained[0].Mode == "put"
                && drained[1].Run == 112 && drained[1].Mode == "clear"
                && drained[2].Run == 122 && drained[2].Where == "rect:5,9,1,2";

            // Bag tail separation on SameReason (same Shape after repeat reset, distinct Head tails) + Reset clears queue
            var invSel = new LifeSelection { Branch = "inventory", Mode = "store", Item = "Wood", Where = "chest:1,2", MatchesGoal = false, GoalRevision = rev };
            LifeRun RunBagTail(int run, string text)
            {
                var sk = StartLifeSelection(run, "가방 조작", invSel);
                sk.SetFailure(FailureReasonFact.Fixed(text, "실패"));
                EndLife(sk, text);
                return sk;
            }
            RunBagTail(131, "실패 · 가방 변화 없음");
            RunBagTail(132, "실패 · 가방 변화 없음");
            EndLife(StartLifeSelection(133, "가방 조작", invSel), null, 1);
            RunBagTail(134, "실패 · 가방 Wood +2");
            RunBagTail(135, "실패 · 가방 Wood +2");
            var bagRows = AILife.TakeExecutionFailures();
            bool bagSepOk = bagRows.Count == 2
                && bagRows[0].Run == 132 && bagRows[0].SameReason == "실패 · 가방 변화 없음"
                && bagRows[1].Run == 135 && bagRows[1].SameReason == "실패 · 가방 Wood +2";

            EndLife(StartLifeSelection(141, "가방 조작", invSel), "리셋전");
            EndLife(StartLifeSelection(142, "가방 조작", invSel), "리셋전");
            AILife.Reset();
            bool resetCleared = AILife.TakeExecutionFailures().Count == 0;

            check(suppressOk && bagSepOk && resetCleared,
                $"9b-A08 N6'-5e: second/alias/rect suppression keeps first Run ({suppressOk}), bag tails stay distinct ({bagSepOk}), Reset clears queue ({resetCleared})");
        }
    }

    static void TestGoalBlockedChanges(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Home, ObjectID.None, "", 1, "llm:a#14");
        AIBrain.ObservePreparedRowsForTest("", "", null, null);
        AIGoals.CheckAfterBuild(w, p, 2f, new GoalBuildFacts());
        var feature = AIGoals.PeekObs().Blocked;
        AIPlanner.ReportForTest(w, p, "periodic");
        var goalObsTexts1 = TestExecInputs.TimelineTexts(SentReport(), "goal_observation");
        check(feature.DomainNote == "no accessible facility" && AIPlanner.Cur.Events.InFlightCount == 1
            && goalObsTexts1.Count == 1 && goalObsTexts1[0] == feature.DomainNote,
            "OB7B-7c: repeated feature blockage carries the original domain note once");

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#15");
        var blocks = new List<string> { "문 (1,2)" };
        AIBrain.ObservePreparedRowsForTest("나무 부족", "공방 확인", blocks, null);
        var first = AIGoals.PeekObs().Blocked;
        var same = new GoalBuildFacts { GatherFacts = "나무 부족", PrepNote = "공방 확인", BlockedTargets = blocks };
        AIGoals.CheckAfterBuild(w, p, 2f, same);
        blocks[0] = "문 (1,3)";
        AIGoals.CheckAfterBuild(w, p, 3f, same);
        same.PrepNote = "작업대 확인";
        AIGoals.CheckAfterBuild(w, p, 4f, same);
        same.GatherFacts = "나무 소진";
        AIGoals.CheckAfterBuild(w, p, 5f, same);
        AIGoals.CheckAfterBuild(w, p, 6f, same);
        AIPlanner.ReportForTest(w, p, "periodic");
        var sent = AIPlanner.InFlightEventRecordsForTest();
        var goalObsTexts2 = TestExecInputs.TimelineTexts(SentReport(), "goal_observation");
        check(first.BlockedTargets.Count == 1 && first.BlockedTargets[0] == "문 (1,2)"
            && sent.Count == 4 && sent[0].ObsText.EndsWith("문 (1,2)") && sent[1].ObsText.EndsWith("문 (1,3)")
            && sent[2].ObsText.Contains("나무 부족 작업대 확인") && sent[3].ObsText.Contains("나무 소진 작업대 확인")
            && goalObsTexts2.Count == 1 && goalObsTexts2[0] == "목표 진척 후보 없음. 나무 소진 작업대 확인 문 (1,3)",
            "OB7B-7d: craft reports one change per target, preparation or gathering fact and does not mutate the first observation");

        AIPlanner.CompleteTransport();
        AIGoals.CheckAfterBuild(w, p, 7f, new GoalBuildFacts { HasProgress = true });
        AIGoals.CheckAfterBuild(w, p, 8f, new GoalBuildFacts { FrontierPending = true });
        AIGoals.CheckAfterBuild(w, p, 9f, new GoalBuildFacts { InCombat = true });
        AIGoals.CheckAfterBuild(w, p, 10f, new GoalBuildFacts { InventorySelectionPending = true });
        var request = new DestApproachProbe { Eligible = true, TargetKey = "station:workbench", X = 30, Y = 0 };
        bool approaching = AIBrain.RequestDestApproach(w, p, "craft", request);
        AIGoals.CheckAfterBuild(w, p, 11f, same);
        AIPlanner.ReportForTest(w, p, "periodic");
        check(approaching && AIBrain.DestApproachOn && AIGoals.PeekObs().Blocked.IsEmpty
            && TestExecInputs.TimelineItems(SentReport(), "goal_observation").Count == 0 && AIPlanner.Cur.Events.LastSeq == 4
            && AIPlanner.Replans == 0,
            "OB7B-7e: recovery clears the blockage and incomplete lists, combat and destination approach create no false event");
    }

    static void TestGoalBlockedSpacingProduction(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        var invCases = new (string label, string gather, string prep, List<string> blocks, List<string> skips, string expectedBlocked, string expectedWork)[]
        {
            ("front-blank", "", "준비A", new List<string> { "벽 (1,2)" }, null,
                "목표 진척 후보 없음.  준비A 벽 (1,2)",
                "목표 진척 후보 없음.  준비A 벽 (1,2)"),
            ("middle-blank", "관측한 광맥 고갈", "", new List<string> { "알려진 경로 없음" }, null,
                "목표 진척 후보 없음. 관측한 광맥 고갈  알려진 경로 없음",
                "목표 진척 후보 없음. 관측한 광맥 고갈  알려진 경로 없음"),
            ("end-blank", "관측한 광맥 고갈", "준비A", null, null,
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A ",
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A"),
            ("all-blank", "", "", null, null,
                "목표 진척 후보 없음.   ",
                "목표 진척 후보 없음."),
            ("end-blank+skip", "관측한 광맥 고갈", "준비A", null, new List<string> { "후보C" },
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A  지난 실패로 뺀 후보: 후보C",
                "목표 진척 후보 없음. 관측한 광맥 고갈 준비A  지난 실패로 뺀 후보: 후보C"),
        };

        foreach (var tc in invCases)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:a#9");
            AIExpedition.Compose(w, p, new AIObservation { pos = new float3(10, 0, -4) }, new List<AICandidate>());
            AIBrain.ObservePreparedRowsForTest(tc.gather, tc.prep, tc.blocks, tc.skips);
            var obs = AIGoals.PeekObs();
            AIGoals.CheckAfterBuild(w, p, 2f, new GoalBuildFacts
            {
                GatherFacts = tc.gather, PrepNote = tc.prep,
                BlockedTargets = tc.blocks, SkippedCandidates = tc.skips,
            });
            AIPlanner.ReportForTest(w, p, "periodic");
            var report = SentReport();
            var events = AIPlanner.InFlightEventRecordsForTest();
            var goalObsTexts = TestExecInputs.TimelineTexts(report, "goal_observation");
            var execObsTexts = TestExecInputs.TimelineTexts(report, "execution_observation");
            var evTexts = TestExecInputs.TimelineEventTexts(report);
            check(obs.Blocked.GatherFacts == tc.gather && obs.Blocked.PrepNote == tc.prep
                && AIReportObs.RenderGoalBlocked(obs.Blocked) == tc.expectedBlocked
                && goalObsTexts.Count == 1 && goalObsTexts[0] == tc.expectedBlocked
                && events.Count == 1 && events[0].Kind == EventKind.ExecutionObserved && events[0].ObsText == tc.expectedBlocked
                && execObsTexts.Count == 0 && evTexts.Count == 0 && AIPlanner.Replans == 0,
                $"OB7B-7a: complete gather preparation preserves exact facts and reports a repeated blockage once without duplicating into event/execution_observation ({tc.label})");
        }

        // Production AIGoals.CheckAfterBuild for Explore blank-piece cases
        var exploreCases = new (string label, string frontier, List<string> blocks, List<string> skips, string expectedBlocked)[]
        {
            ("front-blank", "", new List<string> { "벽 (1,2)" }, null, "새 탐색 후보 없음.  벽 (1,2)"),
            ("end-blank", "끝 0곳", null, null, "새 탐색 후보 없음. 끝 0곳"),
            ("all-blank", "", null, null, "새 탐색 후보 없음."),
            ("all-blank+skip", "", null, new List<string> { "후보C" }, "새 탐색 후보 없음. 지난 실패로 뺀 후보: 후보C"),
        };

        foreach (var tc in exploreCases)
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:a#10");
            AIBrain.ObservePreparedRowsForTest("", "", tc.blocks, tc.skips, tc.frontier);
            var obs = AIGoals.PeekObs();
            AIPlanner.ReportForTest(w, p, "periodic");
            var expGoalObs = TestExecInputs.TimelineTexts(SentReport(), "goal_observation");
            check(obs.Blocked.ExploreFrontier == tc.frontier && AIReportObs.RenderGoalBlocked(obs.Blocked) == tc.expectedBlocked
                && expGoalObs.Count == 1 && expGoalObs[0] == tc.expectedBlocked
                && AIPlanner.Replans == 0,
                $"OB7B-7b: exploration frontier and excluded rows render in the upper report ({tc.label})");
        }

        // Deferred catalog scope across Craft, Explore, Feature, browse-leaf caching, excluded-goal stability and Cook progress.
        {
            ExpeditionQuery MakeUnrelatedCatalog(Dictionary<string, string> goalRoles = null)
            {
                var q = AIExpedition.BeginBuild();
                q.Add("dig:90,90", "travel", "dig", 90, 90, "기억한 광석 CopperOre (90,90)");
                q.MarkDeferred("dig:90,90");
                q.Add("mine:1,2", "gather", "WallDirtBlock", 1, 2, "흙벽");
                if (goalRoles != null) q.SetGoal(goalRoles);
                return q;
            }

            ExpeditionQuery MakePendingMaterialCatalog()
            {
                var q = MakeUnrelatedCatalog(new Dictionary<string, string> { ["TinOre"] = "목표 재료" });
                q.Add("dig:50,50", "travel", "dig", 50, 50, "기억한 광석 TinOre (50,50)");
                q.MarkDeferred("dig:50,50");
                return q;
            }

            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#20");
            var craftQ = MakeUnrelatedCatalog(new Dictionary<string, string> { ["Wood"] = "목표 품목" });
            AIBrain.ObservePreparedRowsForTest("나무 소진", "작업대 확인", null, null, "", craftQ);
            check(AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.Inventory
                && AIReportObs.RenderGoalBlocked(AIGoals.PeekObs().Blocked).Contains("목표 진척 후보 없음."),
                "Craft blockage observation is not suppressed by unrelated deferred ore");

            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#21");
            var craftPending = MakeUnrelatedCatalog(new Dictionary<string, string> { ["Wood"] = "목표 품목", ["TinOre"] = "목표 재료" });
            craftPending.Add("dig:50,50", "travel", "dig", 50, 50, "기억한 광석 TinOre (50,50)");
            craftPending.MarkDeferred("dig:50,50");
            AIBrain.ObservePreparedRowsForTest("재료 확인", "작업대 확인", null, null, "", craftPending);
            check(AIGoals.PeekObs().Blocked.IsEmpty,
                "Craft blockage observation is held while a deferred main-goal material route is unevaluated");

            // JD6-7: With menus removed, a Craft material dig moved to browseable has no live execution/handoff path:
            // SettleEvaluated clears deferred and stale Found cache so blockage observes consistently across builds without flicker.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#21b");
            var obsZero = new AIObservation { pos = new float3(0, 0, 0) };
            Time.realtimeSinceStartup = 100f;
            var craftLeafQ1 = MakePendingMaterialCatalog();
            AIExpedition.RouteResult("dig:50,50", WayPlanSays.Found, "", 50, 50, "기억한 광석 TinOre (50,50)", 0);
            craftLeafQ1.MarkEvaluatedFound("dig:50,50");
            var foundDig = new AICandidate { kind = "dig", key = "dig:50,50", tile = new int2(50, 50), itemId = ObjectID.TinOre, progress = true, targetLabel = "기억한 광석 TinOre" };
            var surface1 = AIExpedition.Compose(w, p, obsZero, new List<AICandidate> { foundDig }, craftLeafQ1);
            bool uncached1 = !AIExpedition.PlanCached("dig:50,50");
            AIBrain.ObservePreparedRowsForTest("재료 확인", "작업대 확인", null, null, "", craftLeafQ1, surface1, 100f);
            bool b1Ok = !surface1.Contains(foundDig) && uncached1 && !craftLeafQ1.HasPendingMainGoalTarget
                && AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.Inventory && AIPlanner.Cur.Events.LastSeq == 1;

            Time.realtimeSinceStartup = 104f; // next build: no stale Found cache, blockage stays consistent without duplicate event
            var craftLeafQ2 = MakePendingMaterialCatalog();
            bool uncached2 = !AIExpedition.PlanCached("dig:50,50");
            AIExpedition.RouteResult("dig:50,50", WayPlanSays.Found, "", 50, 50, "기억한 광석 TinOre (50,50)", 0);
            craftLeafQ2.MarkEvaluatedFound("dig:50,50");
            var surface2 = AIExpedition.Compose(w, p, obsZero, new List<AICandidate> { foundDig }, craftLeafQ2);
            AIBrain.ObservePreparedRowsForTest("재료 확인", "작업대 확인", null, null, "", craftLeafQ2, surface2, 104f);
            bool b2Ok = uncached2 && !AIExpedition.PlanCached("dig:50,50") && !craftLeafQ2.HasPendingMainGoalTarget
                && AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.Inventory && AIPlanner.Cur.Events.LastSeq == 1;

            // Gather control: Gather keeps its progress dig direct (KeepGoalDirect) and does not get stripped as a Craft browseable dig
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.TinOre, "주석", 4, "llm:a#21g");
            Time.realtimeSinceStartup = 120f;
            var gatherQ = MakePendingMaterialCatalog();
            AIExpedition.RouteResult("dig:50,50", WayPlanSays.Found, "", 50, 50, "기억한 광석 TinOre (50,50)", 0);
            gatherQ.MarkEvaluatedFound("dig:50,50");
            AIExpedition.KeepGoalDirect = true;
            var gatherSurf = AIExpedition.Compose(w, p, obsZero, new List<AICandidate> { foundDig }, gatherQ);
            AIExpedition.KeepGoalDirect = false;
            bool b3Ok = gatherSurf.Contains(foundDig) && AIExpedition.PlanCached("dig:50,50");
            check(b1Ok && b2Ok && b3Ok,
                "JD6-7: Craft browseable material dig clears deferred and stale Found cache cleanly while Gather direct dig stays intact");

            // Craft found route dropped before Compose (neither direct nor browseable) clears pending and drops stale Found cache.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Wood, "나무", 4, "llm:a#21c");
            Time.realtimeSinceStartup = 200f;
            var dropQ1 = MakePendingMaterialCatalog();
            AIExpedition.RouteResult("dig:50,50", WayPlanSays.Found, "", 50, 50, "기억한 광석 TinOre (50,50)", 0);
            dropQ1.MarkEvaluatedFound("dig:50,50");
            var dropSurf1 = AIExpedition.Compose(w, p, obsZero, new List<AICandidate>(), dropQ1);
            bool dropUncached = !AIExpedition.PlanCached("dig:50,50");
            AIBrain.ObservePreparedRowsForTest("재료 없음", "작업대 확인", null, null, "", dropQ1, dropSurf1, 200f);
            long seqAfterDrop1 = AIPlanner.Cur.Events.LastSeq;
            Time.realtimeSinceStartup = 202f;
            var dropQ2 = MakePendingMaterialCatalog();
            AIExpedition.RouteResult("dig:50,50", WayPlanSays.Found, "", 50, 50, "기억한 광석 TinOre (50,50)", 0);
            dropQ2.MarkEvaluatedFound("dig:50,50");
            var dropSurf2 = AIExpedition.Compose(w, p, obsZero, new List<AICandidate>(), dropQ2);
            AIBrain.ObservePreparedRowsForTest("재료 없음", "작업대 확인", null, null, "", dropQ2, dropSurf2, 202f);
            check(dropUncached && !dropQ1.HasPendingMainGoalTarget && AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.Inventory
                && seqAfterDrop1 == 1 && AIPlanner.Cur.Events.LastSeq == 1,
                "Craft found route dropped before Compose reports blockage once without 10s cache flicker");

            // Explore and Feature goals ignore even a pending main-goal material catalog because GoalItemGathered is false.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:a#22");
            var exploreQ = MakePendingMaterialCatalog();
            check(exploreQ.HasPendingMainGoalTarget, "Explore test fixture holds a genuinely pending material target");
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "끝 0곳", exploreQ);
            check(AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.Explore
                && AIReportObs.RenderGoalBlocked(AIGoals.PeekObs().Blocked) == "새 탐색 후보 없음. 끝 0곳",
                "Explore blockage observation is not suppressed even when catalog has a pending material target");

            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Home, ObjectID.None, "", 1, "llm:a#23");
            var homeQ = MakePendingMaterialCatalog();
            check(homeQ.HasPendingMainGoalTarget, "Feature test fixture holds a genuinely pending material target");
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "", homeQ);
            check(AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.FeatureStall
                && AIGoals.PeekObs().Blocked.DomainNote == "no accessible facility",
                "Feature blockage observation is not suppressed even when catalog has a pending material target");

            // ExcludedGoalNote stays stable as seconds pass so CheckAfterBuild emits ExecutionObserved only once.
            Harness.Reset();
            AIBody.PosValue = new float3(0, 0, 0);
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:a#24");
            Time.realtimeSinceStartup = 300f;
            var exSeed = AIExpedition.BeginBuild();
            exSeed.Add("dig:60,60", "travel", "dig", 60, 60, "기억한 광석 CopperOre (60,60)");
            exSeed.MarkDeferred("dig:60,60");
            exSeed.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
            AIExpedition.RouteResult("dig:60,60", WayPlanSays.None, "가는 길 없음", 60, 60, "기억한 광석 CopperOre (60,60)", 0);
            string noteAt302 = "", noteAt306 = "";
            long seqAt302 = 0, seqAt306 = 0;
            foreach (float t in new[] { 302f, 304f, 306f })
            {
                Time.realtimeSinceStartup = t;
                var qTick = AIExpedition.BeginBuild();
                qTick.Add("dig:60,60", "travel", "dig", 60, 60, "기억한 광석 CopperOre (60,60)");
                qTick.MarkDeferred("dig:60,60");
                qTick.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
                string xn = AIExpedition.ExcludedGoalNote(qTick);
                if (t == 302f) noteAt302 = xn;
                if (t == 306f) noteAt306 = xn;
                AIBrain.ObservePreparedRowsForTest("관측한 광맥 고갈", "", new List<string> { xn }, null, "", qTick, null, t);
                if (t == 302f) seqAt302 = AIPlanner.Cur.Events.LastSeq;
                if (t == 306f) seqAt306 = AIPlanner.Cur.Events.LastSeq;
            }
            check(noteAt302 != "" && noteAt302 == noteAt306 && !noteAt302.Contains("늦어도")
                && seqAt302 == 1 && seqAt306 == 1,
                "ExcludedGoalNote omits countdown seconds so repeated builds emit ExecutionObserved only once");

            // Cook normal progress (clearout pick, look-again wait, countless completion) suppresses false FeatureStall while real block keeps it.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Cook, ObjectID.None, "", 2, "llm:a#25", null, -1, -1, mode: "put");
            var clearoutRow = new AICandidate { kind = "cook", key = "cook:clearout:1", actionMode = "clearout", progress = false };
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "", MakeUnrelatedCatalog(), new List<AICandidate> { clearoutRow }, 400f);
            check(AIBrain.LastCraftDecisionForTest != null && !AIBrain.LastCraftDecisionForTest.Blocked
                && AIGoals.PeekObs().Blocked.IsEmpty,
                "Cook clearout pick (progress=false) does not emit false FeatureStall");

            Harness.Reset();
            AICook.CookLeftForTest = 12f;
            AIGoals.SetGoal(w, p, GoalKind.Cook, ObjectID.None, "", 2, "llm:a#26", null, -1, -1, mode: "take");
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "", MakeUnrelatedCatalog(), new List<AICandidate>(), 402f);
            check(AIBrain.LastCraftDecisionForTest != null && AIBrain.LastCraftDecisionForTest.Rule == CraftScriptState.CookLookAgainRule
                && !AIBrain.LastCraftDecisionForTest.Blocked && AIGoals.PeekObs().Blocked.IsEmpty,
                "Cook look-again wait does not emit false FeatureStall");

            Harness.Reset();
            AICook.CookLeftForTest = -1f;
            AIGoals.SetGoal(w, p, GoalKind.Cook, ObjectID.None, "", 0, "llm:a#27", null, -1, -1, mode: "take");
            AIBrain.SetCookWorkForTest(1);
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "", MakeUnrelatedCatalog(), new List<AICandidate>(), 404f);
            check(AIBrain.LastCraftDecisionForTest != null && AIBrain.LastCraftDecisionForTest.Completed
                && AIGoals.PeekObs().Blocked.IsEmpty,
                "Cook countless completion decision does not emit false FeatureStall before Apply");

            Harness.Reset();
            AICook.CookLeftForTest = -1f;
            AIGoals.SetGoal(w, p, GoalKind.Cook, ObjectID.None, "", 2, "llm:a#28", null, -1, -1, mode: "take");
            AIBrain.ObservePreparedRowsForTest("", "", null, null, "", MakeUnrelatedCatalog(), new List<AICandidate>(), 406f);
            check(AIBrain.LastCraftDecisionForTest != null && AIBrain.LastCraftDecisionForTest.Blocked
                && AIGoals.PeekObs().Blocked.Kind == GoalBlockedKind.FeatureStall,
                "Cook real blocked decision still records FeatureStall");
        }
    }
}

public static partial class AIBrain
{
    internal static void SetCookWorkForTest(int count) { var run = CsRun; CsState(run, Time.realtimeSinceStartup); run.CookWork = count; }
    internal static void ObservePreparedRowsForTest(string gather, string prep, List<string> blocks, List<string> skipped,
        string frontier = "", ExpeditionQuery query = null, List<AICandidate> candidates = null, float now = 1f)
    {
        S._gatherFacts = gather;
        S._prepNote = prep;
        S._exploreFrontierNote = frontier;
        S._blockedTargets.Clear();
        if (blocks != null) S._blockedTargets.AddRange(blocks);
        S._skippedCandidates.Clear();
        if (skipped != null) S._skippedCandidates.AddRange(skipped);
        Time.realtimeSinceStartup = now;
        var previous = _building;
        var prepJob = new Preparation { Candidates = candidates ?? new List<AICandidate>() };
        if (query != null) prepJob.Context.Query = query;
        _building = prepJob.Context;
        try { RunCompletePrepForTest(Harness.World, Harness.Player, now, prepJob); }
        finally { _building = previous; }
    }
}
