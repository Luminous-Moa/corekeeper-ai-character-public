// CoopExecutionTests — execution boundary checks for AlertEventQueue<CoopAlertEvent> settlement,
// CoopSendNow gating (Watching / InCombatNow), and bidirectional coop <-> set atomic consistency in AIPlanner.Apply.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

public static class CoopExecutionTests
{
    private static List<CoopMemberInfo> Online3() => new List<CoopMemberInfo>
    {
        new CoopMemberInfo("gemini", "Gemini"),
        new CoopMemberInfo("claude", "Claude"),
        new CoopMemberInfo("gpt", "ChatGPT"),
    };

    private static void SeedCoopAlert(string reqId = "c1", string text = "[c1] Claude의 도움 요청", float at = 10f)
    {
        AIPlanner.Cur.CoopAlert.Add(new CoopAlertEvent
        {
            RequestId = reqId,
            Kind = CoopKind.Help,
            EventKind = "opened",
            ActorId = "claude",
            ActorName = "Claude",
            Text = text,
            CreatedAt = at,
            NotifyAt = at,
            TimelineSeq = AITimelineSeq.Next(),
        });
    }

    public static void Run(Action<bool, string> check)
    {
        AlertQueueAndSettlement(check);
        CoopSendNowGuards(check);
        BidirectionalAtomicApply(check);
    }

    private static void AlertQueueAndSettlement(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) 409 busy -> AlertsSettled(taken: false) calls CoopAlert.Lost() and restores pending alert
        Harness.Reset();
        AIPlanner.Auto = true;
        Time.realtimeSinceStartup = 10f;
        SeedCoopAlert("c1", "[c1] Claude 도움 요청", 10f);
        TestExecInputs.QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        bool inFlightOnSend = !AIPlanner.Cur.CoopAlert.HasPending && AIPlanner.Cur.CoopAlert.HasInFlight;
        AIPlanner.FinishAnswerForTest(w, p, 12f);
        bool restoredOnLost = inFlightOnSend
            && AIPlanner.Cur.CoopAlert.HasPending
            && !AIPlanner.Cur.CoopAlert.HasInFlight
            && AIPlanner.Cur.CoopAlert.Pending.Count == 1
            && AIPlanner.Cur.CoopAlert.Pending[0].RequestId == "c1";

        // 2) 200 keep -> AlertsSettled(taken: true) calls CoopAlert.Answered() and clears queue
        Harness.Reset();
        AIPlanner.Auto = true;
        Time.realtimeSinceStartup = 20f;
        SeedCoopAlert("c2", "[c2] Claude 동행 요청", 20f);
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 22f);
        bool clearedOnAnswered = !AIPlanner.Cur.CoopAlert.HasPending && !AIPlanner.Cur.CoopAlert.HasInFlight;

        // 3) OnCoopAnswerApplied releases WaitActorReply only when the actor speaks (say != empty) and TimelineSeqAtGather >= DoneSeq
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 30f;
        var board = AIPlanner.CoopBoardForTests;
        var openRes = board.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 1개", Item = "CopperOre", Count = 1 }, Online3(), 30f);
        board.TryApply("gemini", "Gemini", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openRes.RequestId }, Online3(), 31f);
        board.DrainReadyAlerts("claude", 31f);
        long doneSeq = AITimelineSeq.Next();
        board.OnItemDelivered("gemini", "Gemini", "claude", "CopperOre", 1, 32f, doneSeq);
        bool waitingBeforeReply = !board.HasReadyAlerts("claude", 35f);
        // Silent keep (no say) does NOT prematurely release WaitActorReply before the 10s fallback.
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
        AIPlanner.ReportForTest(w, p, "goal_done");
        AIPlanner.FinishAnswerForTest(w, p, 34f);
        bool stillWaitingAfterSilentKeep = !board.HasReadyAlerts("claude", 34f);
        // Answer with say releases WaitActorReply immediately.
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision, say: "구리 건넸어!"));
        AIPlanner.ReportForTest(w, p, "goal_done");
        AIPlanner.FinishAnswerForTest(w, p, 35f);
        bool releasedAfterReply = waitingBeforeReply && stillWaitingAfterSilentKeep && board.DrainReadyAlerts("claude", 35f).Count == 1;

        check(restoredOnLost && clearedOnAnswered && releasedAfterReply,
            $"COOP-EX-1 AlertEventQueue<CoopAlertEvent> & AlertsSettled: lostRestore={restoredOnLost} answeredClear={clearedOnAnswered} silentHold={stillWaitingAfterSilentKeep} waitReplyRelease={releasedAfterReply}");
    }

    private static void CoopSendNowGuards(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) Watching == false drops coop_update pending trigger without sending HTTP (alert stays in CoopAlert)
        Harness.Reset();
        AIPlanner.Auto = false;
        Time.realtimeSinceStartup = 10f;
        SeedCoopAlert();
        AIPlanner.SetPendingTriggerForTest(AIPlanner.CoopTrigger);
        AIPlanner.RetryAtForTest = 10f;
        AIPlanner.TickPending(w, p, 10f);
        bool droppedWhenNotWatching = UnityWebRequest.SendCalls == 0
            && AIPlanner.PendingTriggerForTest == null
            && AIPlanner.Cur.CoopAlert.HasPending;

        // 2) Watching == true && InCombatNow == true defers coop_update with retryAt >= now + 2f
        Harness.Reset();
        AIPlanner.Auto = true;
        AIBrain.SetInCombatForTest(true);
        Time.realtimeSinceStartup = 20f;
        SeedCoopAlert();
        AIPlanner.SetPendingTriggerForTest(AIPlanner.CoopTrigger);
        AIPlanner.RetryAtForTest = 20f;
        AIPlanner.TickPending(w, p, 20f);
        bool deferredInCombat = UnityWebRequest.SendCalls == 0
            && AIPlanner.PendingTriggerForTest == AIPlanner.CoopTrigger
            && AIPlanner.RetryAtForTest >= 22f - 1e-4f
            && AIPlanner.Cur.CoopAlert.HasPending;

        // 3) Once combat ends and now >= retryAt, coop_update sends cleanly
        AIBrain.SetInCombatForTest(false);
        Time.realtimeSinceStartup = 22f;
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
        AIPlanner.TickPending(w, p, 22f);
        bool sentAfterCombat = UnityWebRequest.SendCalls == 1 && AIPlanner.PendingTriggerForTest == null;
        AIPlanner.FinishAnswerForTest(w, p, 23f);

        // 4) Direct CoopSendNow with no pending CoopAlert drops trigger
        Harness.Reset();
        AIPlanner.Auto = true;
        string trig = AIPlanner.CoopTrigger;
        float retry = 30f;
        bool emptyDropped = !AIPlanner.CoopSendNow(30f, ref trig, ref retry) && trig == null;

        check(droppedWhenNotWatching && deferredInCombat && sentAfterCombat && emptyDropped,
            $"COOP-EX-2 CoopSendNow guards: notWatching={droppedWhenNotWatching} combatDefer={deferredInCombat} afterCombat={sentAfterCombat} emptyDrop={emptyDropped}");
    }

    private static void BidirectionalAtomicApply(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) Forward co-rejection on CapacityFull (idle Gemini -> co-rejects dependent give, queues 1 immediate retry)
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 10f;
        var board = AIPlanner.CoopBoardForTests;
        var h1 = board.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 광석 2개", Item = "CopperOre", Count = 2, Need = 1 }, Online3(), 10f);
        board.TryApply("gpt", "ChatGPT", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = h1.RequestId }, Online3(), 11f);

        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
            say: "내가 구리 줄게",
            extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + h1.RequestId + "\"},\"goal\":{\"do\":\"give\",\"item\":\"CopperOre\",\"count\":2,\"where\":\"Claude\"}"));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 12f);
        bool fwdIdleRejected = !AIGoals.Goal.IsReal
            && AIPlanner.RejectedForTest != null && AIPlanner.RejectedForTest.Contains(AICoopApply.CoRejectSetWhy)
            && AIPlanner.PendingTriggerForTest == "retry"
            && !board.FindRequest(h1.RequestId).IsPartner("gemini");

        // 2) Forward co-rejection while already running a goal -> preserves existing goal, no immediate retry
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 10f;
        AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:gemini#0");
        var runningGoal = AIGoals.Goal;
        var board2 = AIPlanner.CoopBoardForTests;
        var h2 = board2.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 2개", Item = "CopperOre", Count = 2, Need = 1 }, Online3(), 10f);
        board2.TryApply("gpt", "ChatGPT", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = h2.RequestId }, Online3(), 11f);

        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
            extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + h2.RequestId + "\"},\"goal\":{\"do\":\"give\",\"item\":\"CopperOre\",\"count\":2,\"where\":\"Claude\"}"));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 12f);
        bool fwdBusyPreserved = ReferenceEquals(runningGoal, AIGoals.Goal)
            && AIPlanner.RejectedForTest != null && AIPlanner.RejectedForTest.Contains(AICoopApply.CoRejectSetWhy)
            && AIPlanner.PendingTriggerForTest == null;

        // 3) Forward: unrelated set (explore) succeeds even when accept fails CapacityFull
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 10f;
        var board3 = AIPlanner.CoopBoardForTests;
        var h3 = board3.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 2개", Item = "CopperOre", Count = 2, Need = 1 }, Online3(), 10f);
        board3.TryApply("gpt", "ChatGPT", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = h3.RequestId }, Online3(), 11f);
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
            extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + h3.RequestId + "\"},\"goal\":{\"do\":\"explore\"}"));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 12f);
        bool fwdUnrelatedAccepted = AIGoals.Goal.IsReal && AIGoals.Goal.kind == GoalKind.Explore;

        // 4) Reverse rollback on BindPlanLimits refusal: accept(Help) rolled back, non-commit decline preserved, CoopAlert settled as answered (no re-wake loop)
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 10f;
        const string src = "llm:gemini#0";
        AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = src }, null);
        AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = src }, null);
        AIPlanner.Cur.Plan.Set(src, new List<PlanStep> { new PlanStep("explore", null, 1) });
        AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, src);

        var board4 = AIPlanner.CoopBoardForTests;
        var reqAccept = board4.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 10개", Item = "CopperOre", Count = 10, Need = 1 }, Online3(), 10f);
        var reqDecline = board4.TryApply("gpt", "ChatGPT", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, Online3(), 10f);
        board4.DrainReadyAlerts("claude", 10f);
        board4.DrainReadyAlerts("gpt", 10f);
        SeedCoopAlert(reqAccept.RequestId, "[c1] Claude 구리 10개 요청", 10f);

        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
            extraFields: "\"coop\":[{\"op\":\"decline\",\"id\":\"" + reqDecline.RequestId + "\",\"note\":\"바쁨\"},{\"op\":\"accept\",\"id\":\"" + reqAccept.RequestId + "\"}],"
                + "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 11f);

        var accReqAfter = board4.FindRequest(reqAccept.RequestId);
        var decReqAfter = board4.FindRequest(reqDecline.RequestId);
        bool coopAlertSettledOnPartial = !AIPlanner.Cur.CoopAlert.HasPending && !AIPlanner.Cur.CoopAlert.HasInFlight;
        bool reverseRollbackOk = accReqAfter != null && accReqAfter.State == CoopState.Open && !accReqAfter.IsPartner("gemini")
            && board4.DrainReadyAlerts("claude", 11f).Count == 0
            && decReqAfter != null && decReqAfter.IsDeclined("gemini")
            && AIPlanner.RejectedForTest != null && AIPlanner.RejectedForTest.Contains(AICoopApply.RollbackCommitWhy)
            && coopAlertSettledOnPartial;

        check(fwdIdleRejected && fwdBusyPreserved && fwdUnrelatedAccepted && reverseRollbackOk,
            $"COOP-EX-3 bidirectional coop<->set atomic apply: fwdIdle={fwdIdleRejected} fwdBusy={fwdBusyPreserved} fwdUnrel={fwdUnrelatedAccepted} revBindRollback={reverseRollbackOk} partialCoopSettled={coopAlertSettledOnPartial}");
    }
}
