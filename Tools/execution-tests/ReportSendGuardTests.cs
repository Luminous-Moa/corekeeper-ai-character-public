using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Networking;

public static class ReportSendGuardTests
{
    private static AIRecordWriter StartBlockedWriter(out ManualResetEventSlim gate, out string tmpDir)
    {
        tmpDir = Path.Combine(Path.GetTempPath(), "ck-exec-held-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var entered = new ManualResetEventSlim(false);
        var release = new ManualResetEventSlim(false);
        gate = release;
        var w = new AIRecordWriter(false)
        {
            BeforeWrite = (_, __) => { entered.Set(); release.Wait(5000); }
        };
        w.Append(Path.Combine(tmpDir, "events.jsonl"), "{}\n");
        entered.Wait(2000);
        return w;
    }

    private static void StopWriter(AIRecordWriter w, ManualResetEventSlim gate, string tmpDir)
    {
        try { gate?.Set(); } catch { }
        try { w?.Stop(2000); } catch { }
        try { AIRecords.Writer = AIRecordWriter.Inline; } catch { }
        try { if (tmpDir != null && Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
    }

    public static void Run(Action<bool, string> check)
    {
        // 1. Immediate send failure rolls back alerts/tidy and preserves events, host flag, chatSeen and DownGoal
        Harness.Reset();
        AIPlanner.AddEvent("ev-fail-1", true);
        AIPlanner.NoteChestHostEvent();
        AIPlanner.ChatLastSeq = 7;
        AIPlanner.Cur.DownGoal = "gather Wood 5";
        UnityWebRequest.OnSend = () => throw new InvalidOperationException("transport down");
        bool threw = false;
        try { AIPlanner.ReportForTest(Harness.World, Harness.Player, "goal_done"); }
        catch (InvalidOperationException) { threw = true; }
        var afterImmFail = AIPlanner.EventsSnapshotForTest();
        check(threw && !AIPlanner.HasInFlightForTest
              && AIPlanner.AlertsSettledFalseCount == 1 && AIPlanner.BagTidyRollbackCount == 1 && AIPlanner.DisposedRequests == 1
              && afterImmFail.Count == 1 && afterImmFail[0] == "ev-fail-1"
              && AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chatSeen == 0 && AIPlanner.Cur.DownGoal == "gather Wood 5",
            "immediate send failure rolls back alerts/tidy and preserves pending events, ChestHostEvent, _chatSeen and DownGoal");

        // 1B. Immediate send removes captured pre-build events while preserving post-build events and newer ChestHostEvent generation
        Harness.Reset();
        AIPlanner.AddEvent("ev-before", true);
        AIPlanner.NoteChestHostEvent();
        AIPlanner.AfterBuildReportHook = _ =>
        {
            AIPlanner.AddEvent("ev-after", true);
            AIPlanner.NoteChestHostEvent();
        };
        AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
        var rem1B = AIPlanner.EventsSnapshotForTest();
        check(rem1B.Count == 1 && rem1B[0] == "ev-after" && AIPlanner.Cur.ChestHostEvent,
            "immediate send removes pre-build events while preserving post-build events and newer ChestHostEvent generation");

        // 1C. Immediate send clears ChestHostEvent when generation is unchanged after BuildReport while keeping post-build events
        Harness.Reset();
        AIPlanner.AddEvent("ev-before", true);
        AIPlanner.NoteChestHostEvent();
        AIPlanner.AfterBuildReportHook = _ => AIPlanner.AddEvent("ev-after", true);
        AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
        var rem1C = AIPlanner.EventsSnapshotForTest();
        check(rem1C.Count == 1 && rem1C[0] == "ev-after" && !AIPlanner.Cur.ChestHostEvent,
            "immediate send clears ChestHostEvent on unchanged generation while keeping post-build events");

        // 2A & 2B. Held report preserves state after Gather/ReportImpl and keeps all state intact if held send throws
        Harness.Reset();
        AIRecordWriter writer = null; ManualResetEventSlim gate = null; string tmpDir = null;
        try
        {
            writer = StartBlockedWriter(out gate, out tmpDir);
            AIRecords.Writer = writer;
            AIPlanner.AddEvent("ev-held-1", true);
            AIPlanner.NoteChestHostEvent();
            AIPlanner.ChatLastSeq = 11;
            AIPlanner.Cur.DownGoal = "gather CopperOre 5";
            AIPlanner.ReportForTest(Harness.World, Harness.Player, "back_up");
            var beforeSend = AIPlanner.EventsSnapshotForTest();
            check(AIPlanner.Cur._reqHeld && AIPlanner.HasInFlightForTest
                  && beforeSend.Count == 1 && beforeSend[0] == "ev-held-1"
                  && AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chatSeen == 0 && AIPlanner.Cur.DownGoal == "gather CopperOre 5",
                "held report retains pending events, ChestHostEvent, _chatSeen and DownGoal after Gather until actual send");

            UnityWebRequest.OnSend = () => throw new InvalidOperationException("held transport down");
            AIPlanner.SendHeldForTest();
            var afterHeldFail = AIPlanner.EventsSnapshotForTest();
            check(!AIPlanner.HasInFlightForTest
                  && AIPlanner.AlertsSettledFalseCount == 1 && AIPlanner.BagTidyRollbackCount == 1 && AIPlanner.DisposedRequests == 1
                  && afterHeldFail.Count == 1 && afterHeldFail[0] == "ev-held-1"
                  && AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chatSeen == 0 && AIPlanner.Cur.DownGoal == "gather CopperOre 5",
                "held send failure rolls back alerts/tidy, disposes request and preserves events, ChestHostEvent, _chatSeen and DownGoal");
        }
        finally { StopWriter(writer, gate, tmpDir); }

        // 2C. Front event cancelled + new event added + newer NoteChestHostEvent during hold -> only surviving captured items removed, newer flag/chat kept
        Harness.Reset();
        writer = null; gate = null; tmpDir = null;
        try
        {
            writer = StartBlockedWriter(out gate, out tmpDir);
            AIRecords.Writer = writer;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.TinOre, "주석", 5, "llm:a#1");
            AIPlanner.AddExecutionObservation("mine: front obs");
            AIPlanner.AddEvent("ev-captured-2", true);
            AIPlanner.NoteChestHostEvent();
            AIPlanner.ChatLastSeq = 15;
            AIPlanner.Cur.DownGoal = "gather TinOre 5";
            AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");

            int cancelled = AIPlanner.CancelPendingSkillObservations("mine");
            AIPlanner.AddEvent("ev-added-during-hold", true);
            AIPlanner.NoteChestHostEvent();
            AIPlanner.ChatLastSeq = 19;
            AIPlanner.SendHeldForTest();

            var rem = AIPlanner.EventsSnapshotForTest();
            check(cancelled == 1 && rem.Count == 1 && rem[0] == "ev-added-during-hold"
                  && AIPlanner.Cur.ChestHostEvent
                  && AIPlanner.Cur._chatSeen == 15
                  && AIPlanner.Cur.DownGoal == null,
                "held send removes only captured events that survived front cancellation, preserves events/host flag/chat added during hold, and settles captured chat/DownGoal");
        }
        finally { StopWriter(writer, gate, tmpDir); }

        // 2D. Held send with unchanged _chestHostGen clears ChestHostEvent
        Harness.Reset();
        writer = null; gate = null; tmpDir = null;
        try
        {
            writer = StartBlockedWriter(out gate, out tmpDir);
            AIRecords.Writer = writer;
            AIPlanner.AddEvent("ev-gen-same", true);
            AIPlanner.NoteChestHostEvent();
            AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
            AIPlanner.SendHeldForTest();
            check(AIPlanner.EventsSnapshotForTest().Count == 0 && !AIPlanner.Cur.ChestHostEvent,
                "held send with unchanged host-event generation clears ChestHostEvent and sent events");
        }
        finally { StopWriter(writer, gate, tmpDir); }

        // 2E. Tick held branch keeps waiting while writer is blocked, sends once after Flush, then stops entering held branch
        Harness.Reset();
        writer = null; gate = null; tmpDir = null;
        try
        {
            writer = StartBlockedWriter(out gate, out tmpDir);
            AIRecords.Writer = writer;
            int sendCount = 0;
            UnityWebRequest.OnSend = () => sendCount++;
            AIPlanner.AddEvent("ev-tick-held", true);
            AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
            bool blockedReturned = AIPlanner.TickHeldBranchForTest();
            check(blockedReturned && sendCount == 0 && AIPlanner.Cur._reqHeld,
                "Tick held branch returns early without sending while record writer barrier is not done");

            gate.Set();
            bool flushed = AIRecords.Writer.Flush(2000);
            bool sentReturned = AIPlanner.TickHeldBranchForTest();
            bool afterSentReturned = AIPlanner.TickHeldBranchForTest();
            check(flushed && sentReturned && !AIPlanner.Cur._reqHeld && sendCount == 1 && !afterSentReturned,
                "Tick held branch sends held report once after writer Flush and falls through on subsequent ticks");

            string plannerSrc = ReadPlannerSource();
            int heldIdx = plannerSrc.IndexOf("using (AIFrameProf.S(\"pl.held\"))\n        if (S._reqHeld)\n", StringComparison.Ordinal);
            string heldBlock = heldIdx >= 0 ? plannerSrc.Substring(heldIdx, Math.Min(200, plannerSrc.Length - heldIdx)) : "";
            check(heldIdx >= 0 && heldBlock.Contains("TickHeldRequest();") && heldBlock.Contains("return;"),
                "AIPlanner.Tick keeps pl.held newline layout with TickHeldRequest call and early return");
        }
        finally { StopWriter(writer, gate, tmpDir); }

        // 3A. FinishAnswer guards synchronous EndByStop report and dispatches on next tick
        Harness.Reset();
        Time.realtimeSinceStartup = 50f;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:a#1");
        AIPlanner.TestAnswerHook = (w, p, now, req) =>
        {
            AIPlanner.EndByStopForTest(w, p, now, AIGoals.Goal, 1);
            check(AIPlanner.Cur._inAnswer && AIPlanner.EndReports == 0 && !AIPlanner.HasInFlightForTest && AIPlanner.PendingTriggerForTest == "goal_done",
                "FinishAnswer defers synchronous EndByStop report without sending during Answer");
        };
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 50f);
        check(!AIPlanner.Cur._inAnswer && AIPlanner.EndReports == 0 && AIPlanner.PendingTriggerForTest == "goal_done" && AIPlanner.RetryAtForTest == 50f,
            "FinishAnswer resets _inAnswer after settling and leaves EndByStop trigger ready for next tick");
        AIPlanner.TickPending(Harness.World, Harness.Player, 50.1f);
        check(AIPlanner.EndReports == 1 && !AIPlanner.Pending,
            "next tick dispatches the deferred EndByStop report");

        // 3B. FinishAnswer guards synchronous ReportCompletionConflict report and dispatches on next tick
        Harness.Reset();
        Time.realtimeSinceStartup = 60f;
        var order = new HostOrder { Id = 1, Text = "장비 세트를 전달해줘", State = "따름", Source = "old-plan" };
        AIPlanner.Orders.Add(order, null);
        AIPlanner.Cur.Plan.Set("old-plan", new List<PlanStep> { new PlanStep("gather", "CopperOre", 5), new PlanStep("give", "CopperBreastArmor", 1) });
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "old-plan");
        AIPlanner.OrderReportForTest(1);
        var conflictAns = new PlanAnswerJ { decision = "set", order = "done", why = "완료 선언" };
        AIPlanner.TestAnswerHook = (w, p, now, req) =>
        {
            AIPlanner.ApplyOrderBoundaryForTest(w, p, now, conflictAns, 0, "거절");
            check(AIPlanner.Replans == 0 && !AIPlanner.HasInFlightForTest && AIPlanner.PendingTriggerForTest == "action_replan",
                "FinishAnswer defers synchronous ReportCompletionConflict report without sending during Answer");
        };
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 60f);
        check(!AIPlanner.Cur._inAnswer && AIPlanner.Replans == 0 && AIPlanner.PendingTriggerForTest == "action_replan",
            "FinishAnswer exits with _inAnswer=false and conflict trigger queued");
        AIPlanner.TickPending(Harness.World, Harness.Player, 60.1f);
        check(AIPlanner.Replans == 1 && !AIPlanner.Pending,
            "next tick dispatches the deferred completion-conflict report");

        // 3C. Priority rules inside _inAnswer: >= keeps latest on tie, preserves higher priority, preserves future _retryAt
        Harness.Reset();
        Time.realtimeSinceStartup = 70f;
        AIPlanner.RetryAtForTest = 190f;
        AIPlanner.TestAnswerHook = (w, p, now, req) =>
        {
            AIPlanner.ReportForTest(w, p, "goal_done");
            AIPlanner.ReportForTest(w, p, "action_replan");
            check(AIPlanner.PendingTriggerForTest == "action_replan" && AIPlanner.RetryAtForTest == 190f,
                "inside FinishAnswer equal priority (>=) keeps latest trigger and preserves future _retryAt");
            AIPlanner.ReportForTest(w, p, "fight_end");
            AIPlanner.ReportForTest(w, p, "goal_done");
            check(AIPlanner.PendingTriggerForTest == "fight_end",
                "inside FinishAnswer lower-priority trigger does not replace higher-priority trigger");
            AIPlanner.ReportForTest(w, p, "host_said");
            AIPlanner.ReportForTest(w, p, "host_goal");
            check(AIPlanner.PendingTriggerForTest == "host_goal",
                "inside FinishAnswer equal high-priority trigger replaces with latest");
        };
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 70f);
        check(!AIPlanner.Cur._inAnswer && AIPlanner.EndReports == 0 && AIPlanner.Replans == 0,
            "priority checks inside FinishAnswer perform zero synchronous sends");

        // 3D. Exception in Answer still resets _inAnswer to false via outer finally
        Harness.Reset();
        bool ansThrew = false;
        AIPlanner.TestAnswerHook = (w, p, now, req) => throw new InvalidOperationException("boom in answer");
        try { AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 80f); }
        catch (InvalidOperationException) { ansThrew = true; }
        check(ansThrew && !AIPlanner.Cur._inAnswer,
            "FinishAnswer outer finally resets _inAnswer to false even when Answer throws");

        // 3E. _inAnswer stays true across OwedAfter, AlertsSettled and BagTidyAnswerEnd and defers synchronous reports until return
        Harness.Reset();
        Time.realtimeSinceStartup = 90f;
        var settledStages = new List<string>();
        bool allInAnswer = true;
        bool deferredDuringSettle = true;
        AIPlanner.TestSettleHook = stage =>
        {
            settledStages.Add(stage);
            if (!AIPlanner.Cur._inAnswer) allInAnswer = false;
            AIPlanner.ReportForTest(Harness.World, Harness.Player, "periodic");
            if (AIPlanner.EndReports != 0 || AIPlanner.HasInFlightForTest) deferredDuringSettle = false;
        };
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 90f);
        check(settledStages.Count == 3
              && settledStages[0] == "OwedAfter" && settledStages[1] == "AlertsSettled" && settledStages[2] == "BagTidyAnswerEnd"
              && allInAnswer && deferredDuringSettle && !AIPlanner.Cur._inAnswer && AIPlanner.PendingTriggerForTest == "periodic",
            "FinishAnswer keeps _inAnswer true across all settling hooks, defers synchronous reports inside them, and resets _inAnswer after returning");

        // 4. CodeHandles assigns Handling only when RouteBlocked retries with another chest (Retried / Done / Held / None)
        Harness.Reset();
        StepResult MakeBlockedResult() => AIStepResult.Decide(new StepEndIn
        {
            Path = StepPath.ExecBlocked, Step = "store CopperOre 10 chest:2,-2", Source = "llm:a#1",
            GoalDo = "store", Detail = "상자 가득", At = 10f, Unix = 1000, InPlan = true, PlanAt = 1, PlanOf = 1,
            DoneN = -1, GroundCut = -1, HeldCut = -1,
        });

        AIPlanner.TestRouteBlockedHook = (World w, Unity.Entities.Entity p, string trig, string why, out bool retried) => { retried = true; return true; };
        var rRetried = MakeBlockedResult();
        bool hRetried = AIPlanner.CodeHandlesForTest(Harness.World, Harness.Player, rRetried, "goal_stalled", 10f);
        string whyRetried = AIStepResult.WhyEnded(rRetried, 1000);
        check(hRetried && rRetried.Handling == "다른 상자로 다시" && whyRetried.Contains("다른 상자로 다시"),
            "CodeHandles sets Handling='다른 상자로 다시' when RouteBlocked retries with another chest");

        AIPlanner.TestRouteBlockedHook = (World w, Unity.Entities.Entity p, string trig, string why, out bool retried) => { retried = false; return true; };
        var rDone = MakeBlockedResult();
        bool hDone = AIPlanner.CodeHandlesForTest(Harness.World, Harness.Player, rDone, "goal_stalled", 10f);
        string whyDone = AIStepResult.WhyEnded(rDone, 1000);
        check(hDone && rDone.Handling == "" && !whyDone.Contains("다른 상자로 다시"),
            "CodeHandles leaves Handling empty when RouteBlocked finishes with nothing left to put");

        AIPlanner.TestRouteBlockedHook = (World w, Unity.Entities.Entity p, string trig, string why, out bool retried) => { retried = false; return true; };
        var rHeld = MakeBlockedResult();
        bool hHeld = AIPlanner.CodeHandlesForTest(Harness.World, Harness.Player, rHeld, "goal_stalled", 10f);
        check(hHeld && rHeld.Handling == "",
            "CodeHandles leaves Handling empty when RouteBlocked holds an owed store step");

        AIPlanner.TestRouteBlockedHook = (World w, Unity.Entities.Entity p, string trig, string why, out bool retried) => { retried = false; return false; };
        var rNone = MakeBlockedResult();
        bool hNone = AIPlanner.CodeHandlesForTest(Harness.World, Harness.Player, rNone, "goal_stalled", 10f);
        check(!hNone && rNone.Handling == "",
            "CodeHandles returns false with empty Handling when RouteBlocked does not handle the block");
    }

    private static string ReadPlannerSource()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && !string.IsNullOrEmpty(dir); i++)
        {
            string candidate = Path.Combine(dir, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs");
            if (File.Exists(candidate)) return File.ReadAllText(candidate).Replace("\r\n", "\n");
            dir = Path.GetDirectoryName(dir);
        }
        return "";
    }
}
