using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Entities;
using UnityEngine.Networking;

internal static class Stage9aC1ExecutionTests
{
    private static string AnswerJson(string decision, int reportId, int goalRev, string say = "", string why = "ok")
        => TestExecInputs.AnswerJson(decision, reportId, goalRev, say, why);

    private static void QueueJson(string body, long code = 200)
        => TestExecInputs.QueueJson(body, code);

    private static string LastSentReportJson()
        => TestExecInputs.LastSentReportJson();

    private static void SeedPlanDropAndRejected(World w, Entity p)
    {
        var droppedStep = new PlanStep("gather", "CopperOre", 5);
        AIPlanner.Cur.PlanDrop.Set("plan", 3, new List<PlanStep> { droppedStep }, null, null, "llm:a#3");
        AIPlanner.AddEventRecord(EventRecord.PlanDropped("plan", new List<StepRefFact> { StepRefFact.Of(droppedStep) }, -1, null, StepRefFact.None, "llm:a#3", 3, AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: true);
        AIPlanner.Cur._rejected = "이전 계획 거절 사유";
        AIPlanner.AddEventRecord(EventRecord.PlanCut(1, 3, AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: true);
    }

    public static void Run(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) Path 1: /ai stop (Disable -> ClearGoal) -> non-forced event blocked while off -> Enable/TurnOn resume.
        //    Preserves prior non-forced P, PlanDropped, PlanCut, stop R, forced R2; omits plan_dropped; emits last_answer_rejected:null.
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.Cur.Plan.Set("llm:a#3", new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "llm:a#3");
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "나무 모아 와", State = "따름", Source = "llm:a#3" }, null);
            AIPlanner.AddEventRecord(EventRecord.ExecInstantDone("base", 1f, AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: false); // P
            SeedPlanDropAndRejected(w, p);
            AIPlanner.NoteChestHostEvent();

            // /ai stop order: Disable first, then ClearGoal
            AIPlanner.Disable("/ai stop", w, p);
            AIGoals.ClearGoal(new GoalEnd("host stop", "cancelled", "") { By = EndBy.Host });

            bool clearedOnDisable = !AIPlanner.Cur.PlanDrop.Has && AIPlanner.RejectedForTest == null && !AIPlanner.Auto;
            // While off (not watching), non-forced Q is dropped by EventKept, while forced R2 is accepted.
            long qSeq = AIPlanner.AddEventRecord(EventRecord.ExecInstantDone("outpost", 2f, AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: false);
            long r2Seq = AIPlanner.AddEventRecord(EventRecord.SessionBuildFallback(3, "forced-while-off", "", AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: true);

            AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "auto" });
            string reportJson = LastSentReportJson();

            using (var doc = JsonDocument.Parse(reportJson))
            {
                var root = doc.RootElement;
                var evArr = root.GetProperty("events");
                var evLines = new List<string>();
                for (int i = 0; i < evArr.GetArrayLength(); i++) evLines.Add(evArr[i].GetString());
                bool hasP = evLines.Exists(s => s.Contains("base"));
                bool hasDropEv = evLines.Exists(s => s.Contains("빠진 단계"));
                bool hasCutEv = evLines.Exists(s => s.Contains("1단계까지만"));
                bool hasStopR = evLines.Exists(s => s.Contains("/ai stop"));
                bool hasR2 = evLines.Exists(s => s.Contains("forced-while-off"));
                bool noQ = !evLines.Exists(s => s.Contains("outpost"));
                bool rejectedIsNull = root.GetProperty("last_answer_rejected").ValueKind == JsonValueKind.Null
                    && reportJson.EndsWith(",\"last_answer_rejected\":null}", StringComparison.Ordinal);
                bool planDroppedOmitted = !root.TryGetProperty("plan_dropped", out _) && !reportJson.Contains("\"plan_dropped\"");
                check(clearedOnDisable && qSeq == 0 && r2Seq > 0
                      && hasP && hasDropEv && hasCutEv && hasStopR && hasR2 && noQ
                      && rejectedIsNull && planDroppedOmitted && AIPlanner.Cur.ChestHostEvent,
                    "S9A-C1 V1/V4/N6 Path 1 (/ai stop -> resume): preserves P/PlanDropped/PlanCut/stop/R2, blocks off-time Q, omits plan_dropped and emits last_answer_rejected:null in sent JSON");
            }
        }

        // 2) /ai goal 없음 order (ClearGoal -> Disable) clears PlanDrop & _rejected, preserves events,
        //    and the next sent report JSON carries all events, omits plan_dropped, and emits last_answer_rejected:null.
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 5, "host");
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "/ai goal gather Wood 5", State = "따름", Source = "host", IsCmd = true }, null);
            SeedPlanDropAndRejected(w, p);

            AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "none" });

            bool cleared = !AIPlanner.Cur.PlanDrop.Has && AIPlanner.RejectedForTest == null && !AIPlanner.Auto;
            AIPlanner.OnHostSaid(w, p, "@클로드 뭐 해?", lineSeq: 55);
            string reportJson = LastSentReportJson();
            using (var doc = JsonDocument.Parse(reportJson))
            {
                var root = doc.RootElement;
                var evArr = root.GetProperty("events");
                var evLines = new List<string>();
                for (int i = 0; i < evArr.GetArrayLength(); i++) evLines.Add(evArr[i].GetString());
                bool hasAll = evLines.Exists(s => s.Contains("빠진 단계")) && evLines.Exists(s => s.Contains("1단계까지만")) && evLines.Exists(s => s.Contains("/ai goal 없음"));
                bool planDroppedOmitted = !root.TryGetProperty("plan_dropped", out _) && !reportJson.Contains("\"plan_dropped\"");
                bool rejectedIsNull = root.GetProperty("last_answer_rejected").ValueKind == JsonValueKind.Null
                    && reportJson.EndsWith(",\"last_answer_rejected\":null}", StringComparison.Ordinal);
                check(cleared && hasAll && planDroppedOmitted && rejectedIsNull,
                    "S9A-C1 N6 /ai goal 없음 (ClearGoal -> Disable): sent JSON preserves events, omits plan_dropped, and emits last_answer_rejected:null");
            }
        }

        // 3) Disable early-return path (!Auto && Delivery == null) still clears PlanDrop & _rejected,
        //    and a follow-up OnHostSaid report (without TurnOn/Enable) reflects the cleared state in sent JSON.
        {
            Harness.Reset();
            AIPlanner.Auto = false;
            SeedPlanDropAndRejected(w, p);

            AIPlanner.Disable("/ai stop", w, p);
            bool clearedEarly = !AIPlanner.Cur.PlanDrop.Has && AIPlanner.RejectedForTest == null;

            AIPlanner.OnHostSaid(w, p, "@클로드 뭐 해?", lineSeq: 77);
            string reportJson = LastSentReportJson();
            using (var doc = JsonDocument.Parse(reportJson))
            {
                var root = doc.RootElement;
                var evArr = root.GetProperty("events");
                var evLines = new List<string>();
                for (int i = 0; i < evArr.GetArrayLength(); i++) evLines.Add(evArr[i].GetString());
                bool rejectedIsNull = root.GetProperty("last_answer_rejected").ValueKind == JsonValueKind.Null
                    && reportJson.EndsWith(",\"last_answer_rejected\":null}", StringComparison.Ordinal);
                bool planDroppedOmitted = !root.TryGetProperty("plan_dropped", out _) && !reportJson.Contains("\"plan_dropped\"");
                bool priorEventsKept = evLines.Exists(s => s.Contains("빠진 단계")) && evLines.Exists(s => s.Contains("1단계까지만"));
                bool orderHasChatSeq = AIPlanner.Orders.Latest != null && AIPlanner.Orders.Latest.ChatSeq == 77 && AIPlanner.Orders.Latest.Line == "chat#77";
                check(clearedEarly && rejectedIsNull && planDroppedOmitted && priorEventsKept && orderHasChatSeq,
                    "S9A-C1 N6 Disable early-return (!Auto && Delivery==null) clears PlanDrop/_rejected before return and follow-up host_said sent JSON reflects it");
            }
        }

        // 4) Path 2: Already Auto == true re-enable (TurnOn) preserves PlanDrop, _rejected, events, ChestHostEvent in sent JSON,
        //    while resetting backoff (_down / _downTold / _retryAt).
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            SeedPlanDropAndRejected(w, p);
            AIPlanner.NoteChestHostEvent();
            AIPlanner.Cur._down = "bridge 503";
            AIPlanner.Cur._downTold = true;
            AIPlanner.RetryAtForTest = 999f;

            AIPlanner.TurnOnForTest("/ai goal 알아서");
            bool backoffReset = AIPlanner.Cur._down == null && !AIPlanner.Cur._downTold && AIPlanner.RetryAtForTest == -1f;
            AIPlanner.ReportForTest(w, p, "auto_on");
            string reportJson = LastSentReportJson();
            using (var doc = JsonDocument.Parse(reportJson))
            {
                var root = doc.RootElement;
                bool preserved = AIPlanner.Auto
                    && AIPlanner.Cur.PlanDrop.Has
                    && root.TryGetProperty("plan_dropped", out var pdEl) && pdEl.ValueKind == JsonValueKind.Object
                    && root.GetProperty("last_answer_rejected").GetString() == "이전 계획 거절 사유"
                    && AIPlanner.Cur.ChestHostEvent;
                check(preserved && backoffReset,
                    "S9A-C1 V4/N6 Path 2 (already Auto re-enable): preserves plan_dropped/_rejected/ChestHostEvent in sent JSON and resets backoff");
            }
        }

        // 5) Path 3: JoinStart Go.On -> TurnOn without its own report preserves PlanDrop, _rejected, events, ChestHostEvent.
        {
            Harness.Reset();
            AIPlanner.JoinStartOwed();
            AIPlanner.OnHostSaid(w, p, "@클로드 안녕", lineSeq: 5); // creates in-flight report
            SeedPlanDropAndRejected(w, p);
            AIPlanner.NoteChestHostEvent();
            int reportsBefore = AIPlanner.EndReports;
            AIPlanner.TickJoinForTest(AIJoinStart.SettleSeconds + 1f);
            check(!AIPlanner.Cur.JoinStart.Owed && AIPlanner.HasInFlightForTest && !AIPlanner.Pending
                  && AIPlanner.Auto
                  && AIPlanner.EndReports == reportsBefore
                  && AIPlanner.Cur.PlanDrop.Has
                  && AIPlanner.RejectedForTest == "이전 계획 거절 사유"
                  && AIPlanner.Cur.Events.PendingCount == 2
                  && AIPlanner.Cur.ChestHostEvent,
                "S9A-C1 V4 Path 3 (JoinStart Go.On): turns Auto on with no report of its own and preserves PlanDrop/_rejected/events/ChestHostEvent");
        }

        // 6) Path 4: Reset -> JoinStart Go.OnAndReport -> TurnOn -> SessionJoinStarted preserves pre-join forced event + join start event.
        {
            Harness.Reset();
            AIPlanner.Reset();
            AIPlanner.JoinStartOwed();
            AIPlanner.AddEventRecord(EventRecord.SessionBuildFallback(3, "pre-join-forced", "", AIPlanner.UnixNowForTest, AIBrain.GoalRevision), force: true);
            AIPlanner.TickJoinForTest(AIJoinStart.SettleSeconds);
            AIPlanner.TickJoinForTest(AIJoinStart.SettleSeconds + 1f);
            string reportJson = LastSentReportJson();
            using (var doc = JsonDocument.Parse(reportJson))
            {
                var root = doc.RootElement;
                var evArr = root.GetProperty("events");
                var evLines = new List<string>();
                for (int i = 0; i < evArr.GetArrayLength(); i++) evLines.Add(evArr[i].GetString());
                check(!AIPlanner.Cur.JoinStart.Owed && AIPlanner.Auto && AIPlanner.Calls == 1 && !AIPlanner.Pending
                      && !AIPlanner.Cur.PlanDrop.Has
                      && root.GetProperty("last_answer_rejected").ValueKind == JsonValueKind.Null
                      && evLines.Exists(s => s.Contains("pre-join-forced"))
                      && evLines.FindAll(s => s == AIJoinStart.Event).Count == 1,
                    "S9A-C1 V4 Path 4 (Reset -> JoinStart Go.OnAndReport): preserves pre-join forced event and SessionJoinStarted with clean PlanDrop/_rejected");
            }
        }

        // 7) ChestHostEvent generation parity across TurnOn, Lost, and stale-generation answer acceptance.
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.NoteChestHostEvent(); // gen 1
            QueueJson(AnswerJson("keep", 1, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "periodic"); // report #1 captures gen 1
            int gen1 = AIPlanner.Cur._chestHostGen;
            AIPlanner.TurnOnForTest("re-enable-while-inflight");
            AIPlanner.DropRequestForHold("lost-with-chest-host");
            bool keptAfterLost = AIPlanner.Cur.ChestHostEvent && AIPlanner.Cur._chestHostGen == gen1;

            QueueJson(AnswerJson("keep", 2, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "periodic"); // report #2 captures gen 1
            AIPlanner.NoteChestHostEvent(); // gen 2 while report #2 is in flight
            AIPlanner.FinishAnswerForTest(w, p, 10f); // accepts report #2 (gen 1 != gen 2) -> must NOT clear ChestHostEvent
            bool keptAfterStaleGen = AIPlanner.Cur.ChestHostEvent;

            QueueJson(AnswerJson("keep", 3, AIBrain.GoalRevision));
            AIPlanner.ReportForTest(w, p, "periodic"); // report #3 captures gen 2
            AIPlanner.FinishAnswerForTest(w, p, 12f); // accepts report #3 (gen 2 == gen 2) -> clears ChestHostEvent
            bool clearedOnMatchingGen = !AIPlanner.Cur.ChestHostEvent;

            check(keptAfterLost && keptAfterStaleGen && clearedOnMatchingGen,
                "S9A-C1 N6 ChestHostEvent survives TurnOn/Lost and clears only when accepted report matches latest generation");
        }
    }
}
