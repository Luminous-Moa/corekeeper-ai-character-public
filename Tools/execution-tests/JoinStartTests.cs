using System;
using System.IO;
using System.Text.Json;
using UnityEngine;
using UnityEngine.Networking;

// The join switch uses the Core file watcher. The test process never reads a live character's settings.
namespace UnityEngine
{
    public static class Application
    {
        public static readonly string persistentDataPath = Path.Combine(AppContext.BaseDirectory, "offline");
    }
}

internal static class JoinStartTests
{
    internal static void Run(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;
        var watch = AIFileFlags.Watch;
        int maxPaths = watch.MaxPaths;
        var probe = watch.Probe;
        bool off = false;
        string seen = null;
        try
        {
            watch.MaxPaths = 0;
            watch.Probe = path => { seen = path; return new AIFileWatch.Stat { Exists = off }; };
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            AIPlanner.JoinStartOwed();
            AIPlanner.TickJoinForTest(12.99f);
            check(AIPlanner.Cur.JoinStart.Owed && !AIPlanner.Auto && UnityWebRequest.SendCalls == 0 && seen == null,
                "Join waits three seconds before reading the switch or requesting a plan");
            AIPlanner.TickJoinForTest(13f);
            AIPlanner.TickJoinForTest(14f);
            using (var body = JsonDocument.Parse(AIPlanner.LastRequestBody))
            {
                var report = body.RootElement.GetProperty("report");
                var events = report.GetProperty("events");
                check(seen == Path.Combine(Application.persistentDataPath, "AIPlayers", "joinstart.off")
                    && AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && !AIPlanner.Pending
                    && UnityWebRequest.SendCalls == 1 && report.GetProperty("trigger").GetString() == "auto_on"
                    && events.GetArrayLength() == 1 && events[0].GetString() == AIJoinStart.Event,
                    "Join without a decision key sends one auto_on with the join event at the settle boundary");
            }

            Harness.Reset();
            off = true;
            AIPlanner.JoinStartOwed();
            AIPlanner.TickJoinForTest(3f);
            off = false;
            AIPlanner.TickJoinForTest(4f);
            check(!AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && UnityWebRequest.SendCalls == 0,
                "joinstart.off consumes the owed start without a later catch-up call");

            Harness.Reset();
            AIPlanner.JoinStartOwed();
            AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "auto" });
            AIPlanner.TickJoinForTest(3f);
            check(AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && !AIPlanner.Pending
                && UnityWebRequest.SendCalls == 1 && AIPlanner.InFlightEventRecordsForTest().Count == 0
                && Harness.Trace.Exists(x => x.Contains("스크립트가 행동을 실행합니다")),
                "A host auto command before settle suppresses the join event and duplicate report");

            Harness.Reset();
            AIPlanner.JoinStartOwed();
            AIPlanner.OnHostSaid(w, p, "안녕");
            AIPlanner.CompleteTransport();
            AIPlanner.TickJoinForTest(3f);
            check(AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && !AIPlanner.Pending
                && !AIPlanner.HasInFlightForTest && UnityWebRequest.SendCalls == 1,
                "A report sent earlier this join enables auto without a second report");

            Harness.Reset();
            AIPlanner.JoinStartOwed();
            AIPlanner.Disable("/ai stop", w, p);
            AIPlanner.TickJoinForTest(3f);
            bool stopped = !AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && UnityWebRequest.SendCalls == 0;
            AIPlanner.JoinStartOwed();
            AIPlanner.Reset();
            AIPlanner.TickJoinForTest(6f);
            check(stopped && !AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && UnityWebRequest.SendCalls == 0,
                "Host stop before auto and a join reset both cancel the outstanding start");

            Harness.Reset();
            AIPlanner.JoinStartOwed();
            UnityWebRequest.OnSend = () => throw new IOException("offline send failed");
            bool failed = false;
            try { AIPlanner.TickJoinForTest(3f); }
            catch (IOException) { failed = true; }
            finally { UnityWebRequest.OnSend = null; }
            AIPlanner.TickJoinForTest(4f);
            var pending = AIPlanner.PendingEventRecordsForTest();
            check(failed && AIPlanner.Auto && !AIPlanner.Cur.JoinStart.Owed && AIPlanner.PendingTriggerForTest == "auto_on"
                && pending.Count == 1 && AIReportEvents.RenderEvent(pending[0], 0, 0) == AIJoinStart.Event
                && AIPlanner.EndReports == 1 && !AIPlanner.HasInFlightForTest,
                "A failed join dispatch restores the event for the ordinary retry and never starts a second join");
        }
        finally
        {
            watch.Probe = probe;
            watch.MaxPaths = maxPaths;
        }

        Harness.Reset();
        AIPlanner.JoinStartOwed();
        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "craft", "UnknownCraftItem", "4" });
        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "정비", "repair" });
        check(!AIGoals.Goal.IsReal && AIGoals.GoalRevision == 0 && AIPlanner.Orders.Latest == null
            && UnityWebRequest.SendCalls == 0 && Harness.Trace.Exists(x => x.StartsWith("사용법: /ai goal 만들기")),
            "Unknown items and disabled test-only commands cannot set a goal or create a host order");

        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "구리", "3", "합계" });
        var goal = AIGoals.Goal;
        var order = AIPlanner.Orders.Latest;
        check(goal.kind == GoalKind.Gather && goal.source == "host" && goal.item == ObjectID.CopperOre
            && goal.count == 3 && goal.countIs == AIGoalCount.Total && AIGoals.GoalRevision == 1 && AIBrain.Revision == 1
            && AIBrain._needCall && order != null && order.IsCmd && order.Source == "host"
            && goal.hostOrders.Length == 1 && goal.hostOrders[0] == order.Id && AIPlanner.Orders.OpenAll().Count == 1
            && UnityWebRequest.SendCalls == 1 && AIPlanner.Cur.Delivery.Trigger == "host_goal",
            "A keyless host goal creates one watched order, binds its number, and wakes the new revision");
        Time.realtimeSinceStartup = 1f;
        var prep = new AIBrain.Preparation();
        prep.Candidates.Add(new AICandidate { kind = "mine", key = "mine:1,2", itemId = ObjectID.CopperOre,
            tile = new Unity.Mathematics.int2(1, 2), progress = true, desc = "구리 광맥" });
        AIBrain.RunCompletePrepForTest(w, p, 1f, prep);
        bool selected = AIBrain.HasPendingChoices && AIBody.Current == null;
        AIBrain.ApplyPicksForTest(1.1f);
        var run = AIBody.Current;
        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "none" });
        AIPlanner.TickJoinForTest(3f);
        check(selected && run != null && run.Key == "mine:1,2" && run.Status == SkillStatus.Cancelled && AIBody.Current == null
            && !AIGoals.Goal.IsReal && AIGoals.GoalRevision == 2 && !AIPlanner.Auto && !AIPlanner.HasInFlightForTest
            && !AIPlanner.Cur.JoinStart.Owed && !order.Open && UnityWebRequest.SendCalls == 1,
            "Goal none stops the selected work, closes its host order and prevents a pending join from restarting it");
    }
}
