// CoopExecutionTests — execution boundary checks for AlertEventQueue<CoopAlertEvent> settlement,
// CoopSendNow gating, bidirectional coop <-> set atomic apply & immediate retry on capacity full,
// and C-plan free coordination (vanguard departure, proximity arrival, prep->move, combat quiet, active down).
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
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

    private static string OpenHelp()
    {
        return AIPlanner.CoopBoardForTests.TryApply("claude", "Claude",
            new CoopOpRequest { Op=CoopOpKind.Open, Kind=CoopKind.Help, What="도움 요청", Need=1 },
            Online3(), Time.realtimeSinceStartup).RequestId;
    }

    public static void Run(Action<bool, string> check)
    {
        AlertQueueAndSettlement(check);
        CoopSendNowGuards(check);
        HeldHelpChanges(check, true);
        HeldHelpChanges(check, false);
        BidirectionalAtomicApply(check);
        ScenarioVanguardDeparture(check);
        ScenarioProximityArrivalAndHysteresis(check);
        ScenarioNoAutoProgressOrBlockedWakes(check);
        ScenarioActiveNotify(check);
        ScenarioSmartNotifyPingPongAndFollowGuard(check);
        ScenarioSmartNotifyDeferredOutcomes(check);
        ScenarioHeldNonUrgentNotifiedDeferred(check);
        ScenarioDownActiveEscort(check);
        ScenarioHeldNearDiscarded(check);
        ScenarioEscortGraveLinkSafety(check);
        ScenarioMidJoinOpenedKeptUntilFull(check);
        ScenarioPartnerRevivedAllParticipants(check);
        ScenarioChatWakeAfterRollbackAndReverify(check);
        ScenarioE17MultiNoticeOneToOneSettlement(check);
        ScenarioE18ItemReceivedAndIntercept(check);
        ScenarioE18DirectMentionHoldWake(check);
        ScenarioGate2Regressions(check);
    }

    private static void HeldHelpChanges(Action<bool,string> check, bool invitation)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var claude = new AIAgent { Id="claude", Name="Claude" };
        var gpt = new AIAgent { Id="gpt", Name="ChatGPT" };
        AIAgent.All = new[] { AIAgent.Cur, claude, gpt };
        var board = AIPlanner.CoopBoardForTests;
        AIPlanner.Auto = true;
        var s = AIPlanner.Cur;
        var w = Harness.World;
        var p = Harness.Player;
        var writer = ReportSendGuardTests.StartBlockedWriter(out var gate, out var tmpDir);
        var claudeEnt = AIPlayerSpikeMod.ServerPlayerOf(claude);
        var gptEnt = AIPlayerSpikeMod.ServerPlayerOf(gpt);
        w.EntityManager.Positions[claudeEnt] = new float3(10, 0, 0);
        w.EntityManager.Positions[gptEnt] = new float3(20, 0, 0);
        void Down(Unity.Entities.Entity e) { w.EntityManager.Healths[e] = 0; }
        try
        {
            Time.realtimeSinceStartup = 1f; Time.frameCount++;
            string id = invitation ? OpenHelp() : board.TryApply("gemini", "Gemini",
                new CoopOpRequest { Op=CoopOpKind.Open, Kind=CoopKind.Help, What="목재 수집", Need=2 }, Online3(), 1f).RequestId;
            var accept = new CoopOpRequest { Op=CoopOpKind.Accept, RequestId=id };
            if (!invitation)
            {
                board.TryApply(claude.Id, claude.Name, accept, Online3(), 2f);
                board.TryApply(gpt.Id, gpt.Name, accept, Online3(), 3f);
                board.DrainReadyAlerts("gemini", 8f);
                Down(claudeEnt);
            }
            AIRecords.Writer = writer;
            Time.realtimeSinceStartup = 9f; Time.frameCount++;
            AIPlanner.TickCoop(w,p,9f);
            AIPlanner.TickPending(w,p,9f);
            var d = s.Delivery;
            var request = d?.Req;
            check(d?.Held == true && s.CoopAlert.InFlight.Count == 1 && (invitation
                ? s.CoopAlert.InFlight[0].EventKind == "opened"
                : d.CoopShown?.Count == 1 && d.CoopShown.Notices[0].ActorId == claude.Id && d.CoopShown.Notices[0].Kind == "down"),
                invitation ? "COOP-F2 valid invitation held" : "COOP-F4 first down partner held");
            if (invitation)
            {
                board.TryApply(gpt.Id, gpt.Name, accept, Online3(), 9.1f);
                check(board.FindRequest(id)?.State == CoopState.Active, "COOP-F2 other partner filled sole slot");
            }
            else Down(gptEnt);
            gate.Set();
            check(writer.Flush(2000), "COOP held help writer released");
            Time.realtimeSinceStartup = 9.2f; Time.frameCount++;
            AIPlanner.TickHeldBranchForTest(9.2f);
            check(request?.InstanceSendCalls == 0 && request.Disposed && s.Delivery == null && UnityWebRequest.SendCalls == 0,
                invitation ? "COOP-F2 stale invitation discarded" : "COOP-F4 one-partner body discarded");
            if (invitation)
                check(!AIPlanner.Pending && !s.CoopAlert.HasPending && !s.CoopAlert.HasInFlight, "COOP-F2 no restored invitation");
            else
            {
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision));
                AIPlanner.TickPending(w,p,9.3f);
                var shown = s.Delivery?.CoopShown?.Notices;
                check(shown?.Count == 2 && shown.Exists(n => n.ActorId == claude.Id && n.Kind == "down")
                    && shown.Exists(n => n.ActorId == gpt.Id && n.Kind == "down"),
                    "COOP-F4 rebuilt report shows both down partners");
                AIPlanner.FinishAnswerForTest(w,p,9.4f);
            }
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            AIPlanner.TickCoop(w,p,10f);
            AIPlanner.TickPending(w,p,10f);
            check(!AIPlanner.Pending && s.Delivery == null && !s.CoopAlert.HasPending
                && (invitation ? UnityWebRequest.SendCalls == 0 : UnityWebRequest.SendCalls == 1 && s.LastAnsweredReportId == 2),
                invitation ? "COOP-F2 no invitation sent or rescheduled" : "COOP-F4 both changes settled in one dispatch");
        }
        finally
        {
            w.EntityManager.Healths.Remove(claudeEnt);
            w.EntityManager.Healths.Remove(gptEnt);
            w.EntityManager.Positions.Remove(claudeEnt);
            w.EntityManager.Positions.Remove(gptEnt);
            ReportSendGuardTests.StopWriter(writer, gate, tmpDir);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Example 1: Requester opens grave escort -> Partner accepts & sets goto grave in the same answer ->
    // Requester sees partner's at/dist/now on the single "accepted" report -> starts escort & follows partner freely (0 duplicate wakes, no departure lock).
    private static void ScenarioVanguardDeparture(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur; // gemini
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(12, 0, -8);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 회수", Where = "tile:50,-20", Need = 1
            }, Online3(), 1f).RequestId;
            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;

            // Partner receives opened, answers accept + set goto tile:50,-20 in one reply.
            using (AIAgent.Enter(partner))
            {
                AIPlanner.Auto = true;
                Time.realtimeSinceStartup = 2f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                    extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + id + "\"},\"goal\":{\"do\":\"goto\",\"where\":\"tile:50,-20\"}"));
                AIPlanner.TickCoop(w, peerEnt, 2f);
                AIPlanner.TickPending(w, peerEnt, 2f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 2.2f);
            }

            // Requester wakes once with "accepted" (already Active immediately on partner accept), sees partner's goto tile:50,-20 + at/dist, and sets follow partner.
            int sendsBefore = UnityWebRequest.SendCalls;
            Time.realtimeSinceStartup = 3f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"follow\",\"where\":\"ChatGPT\"}"));
            AIPlanner.TickCoop(w, reqEnt, 3f);
            AIPlanner.TickPending(w, reqEnt, 3f);
            string reqJson = TestExecInputs.LastSentReportJson();
            AIPlanner.FinishAnswerForTest(w, reqEnt, 3.2f);
            var root = (Dictionary<string, object>)ExpJson.Parse(reqJson);
            var team = (Dictionary<string, object>)((Dictionary<string, object>)((Dictionary<string, object>)root["state"])["world"])["team"];
            var coopRow = (Dictionary<string, object>)((List<object>)team["coop"])[0];
            var peerProg = (Dictionary<string, object>)((List<object>)coopRow["progress"])[1];
            bool hasNow = (string)peerProg["now"] == "goto tile:50,-20";
            bool hasAt = (string)peerProg["at"] == "tile:12,-8";
            bool hasDist = Convert.ToInt32(peerProg["dist"]) == 14;
            bool noOldFields = !coopRow.ContainsKey("waiting_for") && !coopRow.ContainsKey("joined")
                && !peerProg.ContainsKey("follow") && !peerProg.ContainsKey("joined");
            bool sawVanguard = hasNow && hasAt && hasDist && noOldFields;

            // Next ticks: partner is still going to tile:50,-20 -> 0 duplicate wakes on requester!
            Time.realtimeSinceStartup = 4f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 4f);
            AIPlanner.TickPending(w, reqEnt, 4f);
            bool noDupWake = UnityWebRequest.SendCalls == sendsBefore + 1
                && board.FindRequest(id).State == CoopState.Active
                && AIGoals.Goal.kind == GoalKind.Follow && !AIPlanner.Pending;

            check(sawVanguard && noDupWake,
                $"COOP-C-EX1 vanguard departure: now={hasNow} at={hasAt} dist={hasDist} noOld={noOldFields} noDup={noDupWake}");
        }
        finally
        {
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Example 2: Requester holds waiting -> Partner walks from 30 tiles to 5 tiles ->
    // Requester gets 1 near_arrival wake immediately, follower partner gets 0 redundant near_arrival wake.
    private static void ScenarioProximityArrivalAndHysteresis(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur;
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(30, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Where = "tile:50,-20", Need = 1
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.DrainReadyAlerts(requester.Id, 4f);
            board.DrainReadyAlerts(partner.Id, 4f);

            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partner))
            {
                AIPlanner.Auto = true;
                AIGoals.SetGoal(w, peerEnt, GoalKind.Follow, ObjectID.None, "", 0, "llm:gpt#1", requester.Name);
                AIPlanner.TickCoop(w, peerEnt, 4f);
            }
            // Seed requester baseline at dist=30
            AIPlanner.TickCoop(w, reqEnt, 4f);
            AIPlanner.TickPending(w, reqEnt, 4f);
            int sendsAtSeed = UnityWebRequest.SendCalls;

            // Partner arrives within 5 tiles (<=8)
            w.EntityManager.Positions[peerEnt] = new float3(5, 0, 0);
            Time.realtimeSinceStartup = 6f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
            AIPlanner.TickCoop(w, reqEnt, 6f);
            AIPlanner.TickPending(w, reqEnt, 6f);
            var reqDelivery = AIPlanner.Cur.Delivery;
            bool reqWokeNear = reqDelivery?.CoopShown?.Notices?.Exists(n => n.Kind == "near_arrival" && n.ActorId == partner.Id) == true
                && TestExecInputs.LastSentReportJson().Contains("\"dist\":5");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 6.2f);

            // Follower partner itself gets 0 redundant near_arrival wake!
            Time.frameCount++;
            int sendsBeforePeer = UnityWebRequest.SendCalls;
            using (AIAgent.Enter(partner))
            {
                AIPlanner.TickCoop(w, peerEnt, 6.5f);
                AIPlanner.TickPending(w, peerEnt, 6.5f);
            }
            bool peerSuppressed = UnityWebRequest.SendCalls == sendsBeforePeer;

            // Drift to 20 tiles (inside hysteresis <=28) and back to 5 tiles -> 0 extra wakes
            w.EntityManager.Positions[peerEnt] = new float3(20, 0, 0);
            AIPlanner.TickCoop(w, reqEnt, 8f);
            w.EntityManager.Positions[peerEnt] = new float3(5, 0, 0);
            AIPlanner.TickCoop(w, reqEnt, 9f);
            AIPlanner.TickPending(w, reqEnt, 9f);
            bool hystHeld = UnityWebRequest.SendCalls == sendsAtSeed + 1;

            // Leave >28 tiles (30 tiles) then return to 6 tiles -> 1 re-armed near_arrival wake
            w.EntityManager.Positions[peerEnt] = new float3(30, 0, 0);
            AIPlanner.TickCoop(w, reqEnt, 11f);
            w.EntityManager.Positions[peerEnt] = new float3(6, 0, 0);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision));
            AIPlanner.TickCoop(w, reqEnt, 12f);
            AIPlanner.TickPending(w, reqEnt, 12f);
            bool rearmedWake = AIPlanner.Cur.Delivery?.CoopShown?.Notices?.Exists(n => n.Kind == "near_arrival") == true;
            AIPlanner.FinishAnswerForTest(w, reqEnt, 12.2f);

            check(reqWokeNear && peerSuppressed && hystHeld && rearmedWake,
                $"COOP-C-EX2 proximity arrival: reqWake={reqWokeNear} peerSup={peerSuppressed} hyst={hystHeld} rearm={rearmedWake}");
        }
        finally
        {
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Action switches (prep/goto/home), held/blocked state, and combat flicker produce 0 automatic wakes,
    // while progress[] still reflects now/wait/blocked accurately when read.
    private static void ScenarioNoAutoProgressOrBlockedWakes(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur;
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(25, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행", Where = "tile:50,-20", Need = 1
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.DrainReadyAlerts(requester.Id, 4f);
            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;

            using (AIAgent.Enter(partner))
            {
                AIPlanner.Cur.HeldWatch = false;
                AIGoals.Goal = new AIGoal { kind = GoalKind.Use, item = ObjectID.HealingPotion, source = "llm:gpt#1" };
            }
            Time.realtimeSinceStartup = 4f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 4f);
            AIPlanner.TickPending(w, reqEnt, 4f);

            // Switch prep -> goto (with non-empty GoalObs BlockedFact while moving) -> combat -> home -> held blocked: ALL 0 automatic wakes
            bool obsBlockedPopulated = false;
            using (AIAgent.Enter(partner))
            {
                AIGoals.Goal = new AIGoal { kind = GoalKind.Goto, where = "tile:50,-20", source = "llm:gpt#1" };
                AIGoals.CheckAfterBuild(w, peerEnt, 5f, new GoalBuildFacts { SkippedCandidates = new List<string> { "원거리 이동 중 임시 건너뜀" } });
                obsBlockedPopulated = !AIGoals.PeekObs().Blocked.IsEmpty;
            }
            var movingObsView = AIPlanner.BuildCoopViews(w, requester.Id, 5f)[0].Progress[1];
            Time.realtimeSinceStartup = 5f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 5f);
            AIPlanner.TickPending(w, reqEnt, 5f);

            using (AIAgent.Enter(partner)) AIBrain.SetInCombatForTest(true);
            var combatView = AIPlanner.BuildCoopViews(w, requester.Id, 6f)[0].Progress[1];
            Time.realtimeSinceStartup = 6f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 6f);
            AIPlanner.TickPending(w, reqEnt, 6f);
            using (AIAgent.Enter(partner))
            {
                AIBrain.SetInCombatForTest(false);
                AIGoals.Goal = new AIGoal { kind = GoalKind.Home, source = "llm:gpt#1" };
            }
            Time.realtimeSinceStartup = 7f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 7f);
            AIPlanner.TickPending(w, reqEnt, 7f);

            using (AIAgent.Enter(partner))
            {
                var plan = AIPlanner.Cur.Plan;
                string src = "llm:gpt#2";
                plan.Set(src, new[] { new PlanStep("goto", null, 1, "tile:50,-20") });
                plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "goto tile:50,-20", Source = src, InPlan = true, PlanAt = 1, PlanOf = 1 }), 8f);
                AIGoals.Goal = new AIGoal();
            }
            var heldView = AIPlanner.BuildCoopViews(w, requester.Id, 8f)[0].Progress[1];
            Time.realtimeSinceStartup = 8f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 8f);
            AIPlanner.TickPending(w, reqEnt, 8f);

            bool zeroAutoWakes = UnityWebRequest.SendCalls == 0 && !AIPlanner.Pending;
            bool noFalseMovingBlocked = obsBlockedPopulated && !movingObsView.Blocked && movingObsView.Wait != "blocked";
            bool viewsOk = noFalseMovingBlocked && combatView.Now == "goto tile:50,-20" && combatView.Wait == "combat"
                && heldView.Wait == "held" && heldView.Blocked;

            check(zeroAutoWakes && viewsOk,
                $"COOP-C-EX3 no auto progress/blocked wakes: zeroWakes={zeroAutoWakes} noFalseObs={noFalseMovingBlocked} views={viewsOk}");
        }
        finally
        {
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    private static string ActiveEscort(AIAgent owner, params AIAgent[] partners)
    {
        var board = AIPlanner.CoopBoardForTests;
        var online = AIPlanner.CoopOnlineForTest;
        string id = board.TryApply(owner.Id, owner.Name, new CoopOpRequest
            { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행", Need = partners.Length }, online, 1f).RequestId;
        foreach (var peer in partners)
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online, 2f);
        foreach (var member in online) board.DrainReadyAlerts(member.Id, 6f);
        return id;
    }

    private static string NotifyJson(string id, string to = "")
        => "{\"op\":\"notify\",\"id\":\"" + id + "\",\"note\":\"합류\"" + (to == "" ? "" : ",\"to\":\"" + to + "\"") + "}";

    private static void ScenarioSmartNotifyPingPongAndFollowGuard(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var me = AIAgent.Cur;
        var follow = new AIAgent { Id = "claude", Name = "Claude" };
        var wait = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var move = new AIAgent { Id = "grok", Name = "Grok" };
        AIAgent.All = new[] { me, follow, wait, move };
        var board = AIPlanner.CoopBoardForTests;
        var w = Harness.World;
        try
        {
            AIPlanner.CoopOnlineForTest = AIAgent.All.Select(a => new CoopMemberInfo(a.Id, a.Name)).ToList();
            for (int i = 0; i < AIAgent.All.Length; i++)
            {
                var agent = AIAgent.All[i];
                w.EntityManager.Positions[AIPlayerSpikeMod.ServerPlayerOf(agent)] = new float3(10 * i, 0, 0);
                using (AIAgent.Enter(agent)) AIPlanner.Auto = true;
            }
            using (AIAgent.Enter(follow)) AIGoals.Goal = new AIGoal { kind = GoalKind.Follow, where = me.Name };
            using (AIAgent.Enter(wait)) AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(move)) AIGoals.Goal = new AIGoal { kind = GoalKind.Goto, where = "tile:60,0" };
            string id = ActiveEscort(me, follow, wait, move);
            var player = AIPlayerSpikeMod.ServerPlayerOf(me);
            void Announce(int report, string goal, string to = "")
            {
                Time.realtimeSinceStartup = 10f * report;
                string fields = "\"coop\":" + NotifyJson(id, to) + (goal == null ? "" : ",\"goal\":" + goal);
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson(goal == null ? "keep" : "set", report, AIBrain.GoalRevision,
                    say: report == 1 ? "같이 가자" : "", extraFields: fields));
                AIPlanner.ReportForTest(w, player, "periodic");
                AIPlanner.FinishAnswerForTest(w, player, Time.realtimeSinceStartup);
            }
            bool AllReceived(float now, bool urgent) => new[] { follow, wait, move }.All(peer =>
            {
                var events = board.DrainReadyAlerts(peer.Id, now);
                return events.Count == 1 && events[0].EventKind == "notified" && events[0].Urgent == urgent;
            });

            Announce(1, "{\"do\":\"goto\",\"where\":\"tile:60,0\"}");
            check(AIGoals.Goal.kind == GoalKind.Goto && !board.HasPendingAlertsFor(follow.Id, id),
                "A new route leaves the smooth follower asleep");
            foreach (var peer in new[] { wait, move })
            using (AIAgent.Enter(peer))
            {
                var p = AIPlayerSpikeMod.ServerPlayerOf(peer);
                string say = peer.Name + " 준비됐어";
                Time.realtimeSinceStartup++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision, say: say,
                    extraFields: "\"coop\":" + NotifyJson(id)));
                AIPlanner.TickCoop(w, p, Time.realtimeSinceStartup);
                AIPlanner.TickPending(w, p, Time.realtimeSinceStartup);
                var events = AIPlanner.Cur.CoopAlert.InFlight;
                check(AIPlanner.Cur.Delivery?.Trigger == AIPlanner.CoopTrigger
                    && events.Count(e => e.EventKind == "notified" && e.ActorId == me.Id) == 1
                    && !events.Any(e => e.EventKind == "chat_wake"), peer.Name + " receives a single call even with say");
                AIPlanner.FinishAnswerForTest(w, p, Time.realtimeSinceStartup);
                check(AIPlanner.Cur.LastDecision?.Decision == "keep" && AIPlanner.Cur.LastDecision.PartialRejects == null
                    && AIExperience.ChatSaidCalls.Any(call => call.text == say) && !board.HasPendingAlertsFor(me.Id, id),
                    peer.Name + " speaks without waking the requester or recording a rejection");
            }
            var chat = board.DrainReadyAlerts(wait.Id, 12f);
            check(chat.Count == 1 && chat[0].EventKind == "chat_wake" && chat[0].ActorId == move.Id,
                "An absorbed reply still wakes a waiting peer through chat");
            Announce(2, "{\"do\":\"home\"}");
            check(AllReceived(20f, true), "Home reaches all participants immediately");
            Announce(3, null, "all");
            check(AllReceived(30f, false), "Independent all bypasses follow without marking a retreat");
            Announce(4, null, follow.Name);
            check(board.DrainReadyAlerts(follow.Id, 40f).Count == 1 && !board.HasPendingAlertsFor(wait.Id, id)
                && !board.HasPendingAlertsFor(move.Id, id), "A named follower alone wakes");
            AIPlanner.TestIsBossRetreatStepHook = step => step.Do == "goto" && step.Where == "tile:99,0";
            Announce(5, "{\"do\":\"goto\",\"where\":\"tile:99,0\"}");
            check(AllReceived(50f, true), "An explicit boss retreat reaches even the smooth follower");
        }
        finally
        {
            foreach (var agent in AIAgent.All) w.EntityManager.Positions.Remove(AIPlayerSpikeMod.ServerPlayerOf(agent));
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    private static void ScenarioSmartNotifyDeferredOutcomes(Action<bool, string> check)
    {
        var old = AIAgent.All;
        var w = Harness.World;
        var p = Harness.Player;
        const string src = "llm:gemini#0";
        const string limit = ",\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]";
        const string home = ",\"goal\":{\"do\":\"home\"}";
        const string stop = ",\"step\":{\"stop\":true}";
        var board = AIPlanner.CoopBoardForTests;
        string Setup(bool accepting = false)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            Time.realtimeSinceStartup = 10f;
            var peer = new AIAgent { Id = "claude", Name = "Claude" };
            AIAgent.All = new[] { AIAgent.Cur, peer };
            AIPlanner.CoopOnlineForTest = Online3();
            if (accepting) return OpenHelp();
            string id = ActiveEscort(AIAgent.Cur, peer);
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Notify, RequestId = id, Note = "어디야" },
                AIPlanner.CoopOnlineForTest, 9f);
            return id;
        }
        void Answer(string decision, string ops, string extra = "", string order = null, Action afterBuild = null)
        {
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson(decision, 1, AIBrain.GoalRevision, order: order,
                extraFields: "\"coop\":" + ops + extra));
            AIPlanner.ReportForTest(w, p, "periodic");
            afterBuild?.Invoke();
            AIPlanner.FinishAnswerForTest(w, p, 11f);
        }
        bool Absorbed(string id, int rejects = 0) => AIPlanner.Cur.LastAnsweredReportId == 1
            && AIPlanner.Cur.LastDecision?.Report == 1 && (AIPlanner.Cur.LastDecision.PartialRejects?.Count ?? 0) == rejects
            && !board.HasPendingAlertsFor("claude", id) && board.FindRequest(id).UpdatedAt == 9f;
        bool Delivered() => board.DrainReadyAlerts("claude", 11f).Count(e => e.EventKind == "notified" && !e.Urgent) == 1;
        void Working() => AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, src);
        try
        {
            foreach (bool accepting in new[] { false, true })
            {
                string request = Setup(accepting);
                AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = src }, null);
                AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = src }, null);
                AIPlanner.Cur.Plan.Set(src, new List<PlanStep> { new PlanStep("explore", null, 1) });
                AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, src);
                string ops = NotifyJson(request);
                if (accepting) ops = "[{\"op\":\"accept\",\"id\":\"" + request + "\"}," + ops + "]";
                Answer("set", ops, limit);
                check(AIPlanner.Cur._ansPartial && AIPlanner.Cur.Plan.Source == src && AIGoals.Goal.kind == GoalKind.Explore
                    && (accepting ? board.FindRequest(request).State == CoopState.Open
                        && AIPlanner.Cur.LastDecision?.PartialRejects?.Count == 2
                        && !board.HasPendingAlertsFor("claude", request) : Absorbed(request, 1)),
                    "Limit rejection settles before notify, paired accept=" + accepting);
            }
            string id = Setup();
            AIPlanner.Cur.Plan.Set(src, new[] { new PlanStep("explore", null, 1) });
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, src);
            AIPlanner.TestOverlapAllCredited = true;
            AIPlanner.Cur.OverlapAlert.Add(new OverlapAlertEvent(1, 30100, 0, "batch", "head", 30090, "", -1f, 120f,
                new OverlapFacts { Station = "station:Furnace@3,0", Output = "CopperBar", W = 120f }), 30090);
            Answer("set", NotifyJson(id), ",\"plan\":[{\"do\":\"smelt\",\"item\":\"CopperBar\",\"mode\":\"put\",\"count\":1}]");
            check(Absorbed(id) && AIPlanner.Cur.Plan.Source == src && AIGoals.Goal.kind == GoalKind.Explore
                && AIExperience.PlanResultCalls.Any(call => call.decision == "keep"), "Fully credited overlap stays unchanged");

            id = Setup();
            AIPlanner.TestCheckGoalHook = (verb, item, count) => "귀환 불가";
            Answer("set", NotifyJson(id), home);
            check(Absorbed(id, 1) && !AIGoals.Goal.IsReal, "Refused home has no urgency");

            id = Setup();
            AIPlanner.Cur._hostAskedAgain = true;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"coop\":" + NotifyJson(id) + home));
            AIPlanner.ReportForTest(w, p, "host_said");
            AIVitals.Downs++;
            AIPlanner.FinishAnswerForTest(w, p, 11f);
            check(Absorbed(id) && !AIGoals.Goal.IsReal && AIExperience.PlanResultCalls.Any(call => call.decision == "talk-only"),
                "A talk-only answer cannot signal the cancelled retreat");

            foreach (bool returningHome in new[] { true, false })
            {
                foreach (bool replying in new[] { false, true })
                {
                    id = Setup();
                    if (!replying) board.DrainReadyAlerts("gemini", 10f);
                    var kind = returningHome ? GoalKind.Home : GoalKind.Goto;
                    string where = returningHome ? null : "tile:99,0";
                    AIGoals.SetGoal(w, p, kind, ObjectID.None, "", 1, src, where);
                    AIPlanner.TestIsBossRetreatStepHook = step => step.Do == "goto" && step.Where == "tile:99,0";
                    Answer("set", NotifyJson(id), returningHome ? home : ",\"goal\":{\"do\":\"goto\",\"where\":\"tile:99,0\"}");
                    check(AIGoals.Goal.kind == kind && AIPlanner.Cur.Plan.Active && (replying ? Absorbed(id) : Delivered()),
                        $"Repeated {kind} retreat is non-urgent and absorbs only a reply (replying={replying})");
                }
            }

            id = Setup();
            AIPlanner.Cur.Plan.Set(src, new[] { new PlanStep("recover_grave", null, 1) });
            AIGoals.Goal = new AIGoal { kind = GoalKind.Grave, where = "tile:10,10", source = src };
            Answer("set", NotifyJson(id), ",\"goal\":{\"do\":\"recover_grave\"}");
            check(Absorbed(id) && AIPlanner.Cur.Plan.Current?.Do == "recover_grave" && AIPlanner.Cur.Plan.Source != src,
                "Reissuing the original grave step ignores its resolved tile");

            id = Setup();
            AIPlanner.Cur.Plan.Set(src, new List<PlanStep> { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(null, 9f);
            Answer("keep", NotifyJson(id));
            check(Delivered() && AIPlanner.Cur.Plan.Active && !AIPlanner.Cur.Plan.IsHeld, "Resuming a held step delivers a reply");
            id = Setup();
            AIPlanner.Cur.Plan.Set(src, new[] { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(new StepResult { Nth = AIPlanHoldRules.RepeatWaitFrom }, 9f);
            Answer("keep", NotifyJson(id));
            check(Absorbed(id) && AIPlanner.Cur.Plan.IsHeld && AIPlanner.Cur.Plan.Held.ResumeAt > 11f,
                "A keep waiting for the repeated block to clear does not resume the step");
            id = Setup();
            AIPlanner.Cur.Plan.Set(src, new[] { new PlanStep("gather", "Wood", 5) });
            AIPlanner.Cur.Plan.Hold(null, 9f);
            Answer("keep", NotifyJson(id), stop);
            check(Delivered() && !AIPlanner.Cur.Plan.Keeps, "Accepting the last held step closes the plan and delivers a reply");
            id = Setup();
            Working();
            Answer("keep", NotifyJson(id), stop);
            check(Delivered() && !AIGoals.Goal.IsReal, "An applied stop is a transition");
            id = Setup();
            Working();
            Answer("keep", NotifyJson(id), stop, afterBuild: () => AIBrain.SetInCombatForTest(true));
            check(Absorbed(id) && AIPlanner.HasPendingStopFor(AIGoals.Goal), "A combat-deferred stop is unchanged");
            AIBrain.SetInCombatForTest(false);
            id = Setup();
            Working();
            Answer("keep", NotifyJson(id), stop, afterBuild: () => AIGoals.Goal = new AIGoal { kind = GoalKind.Explore });
            check(Absorbed(id, 1) && AIGoals.Goal.kind == GoalKind.Explore, "A replaced step rejects stop without a transition");

            id = Setup();
            Working();
            Answer("hold", NotifyJson(id));
            check(Delivered() && AIPlanner.Cur.HeldWatch && !AIGoals.Goal.IsReal, "Stopping work to hold delivers");
            id = Setup();
            AIPlanner.Cur.HeldWatch = true;
            AIPlanner.Idle.Start("waiting", 9f);
            Answer("hold", NotifyJson(id));
            check(Delivered() && !AIPlanner.Idle.Active, "Stopping idle work counts as a transition");
            id = Setup();
            AIPlanner.Cur.HeldWatch = true;
            Answer("hold", NotifyJson(id));
            check(Absorbed(id), "Repeated hold is unchanged");
            id = Setup();
            Working();
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "돌아와", State = "받음" }, null);
            AIPlanner.Cur.HostOrderSeq = 1;
            Answer("hold", NotifyJson(id), order: "defer");
            check(Absorbed(id) && AIGoals.Goal.IsReal, "Declining an order while working is unchanged");

            foreach (string op in new[] { "done", "cancel" })
            {
                id = Setup();
                Answer("keep", "[" + NotifyJson(id) + ",{\"op\":\"" + op + "\",\"id\":\"" + id + "\",\"note\":\"끝\"}]");
                var events = board.DrainReadyAlerts("claude", 11f);
                check(board.FindRequest(id).IsClosed && AIPlanner.Cur.LastDecision?.PartialRejects?.Count == 1
                    && events.Count == 1 && events[0].Text.Contains("끝") && events[0].EventKind != "notified",
                    op + " closes the request before the deferred call");
            }
        }
        finally { AIAgent.All = old; Harness.Reset(); }
    }

    private static void ScenarioHeldNonUrgentNotifiedDeferred(Action<bool, string> check)
    {
        foreach (string incoming in new[] { "ordinary", "home", "done" })
        {
            Harness.Reset();
            var old = AIAgent.All;
            var peer = new AIAgent { Id = "claude", Name = "Claude" };
            AIAgent.All = new[] { AIAgent.Cur, peer };
            var writer = ReportSendGuardTests.StartBlockedWriter(out var gate, out var tmpDir);
            try
            {
                var w = Harness.World;
                var p = Harness.Player;
                AIPlanner.Auto = true;
                AIPlanner.CoopOnlineForTest = Online3();
                var board = AIPlanner.CoopBoardForTests;
                string id = ActiveEscort(AIAgent.Cur, peer);
                void Send(string note) => board.TryApply(peer.Id, peer.Name, new CoopOpRequest
                    { Op = note == "done" ? CoopOpKind.Done : CoopOpKind.Notify, RequestId = id, Note = note },
                    AIPlanner.CoopOnlineForTest, Time.realtimeSinceStartup,
                    notifyCtx: new CoopNotifyContext { UrgentTransition = note == "home" });
                AIRecords.Writer = writer;
                int builds = 0;
                AIPlanner.BeforeBuildReportHook = _ => builds++;
                Time.realtimeSinceStartup = 10f;
                Send("first");
                AIPlanner.TickCoop(w, p, 10f);
                AIPlanner.TickPending(w, p, 10f);
                var s = AIPlanner.Cur;
                var original = s.Delivery?.Req;
                check(s.Delivery?.Held == true && builds == 1 && UnityWebRequest.SendCalls == 0, incoming + " starts with one held report");
                Time.realtimeSinceStartup = 10.2f;
                Time.frameCount++;
                Send(incoming);
                gate.Set();
                check(writer.Flush(2000), "Coop report barrier released");
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", incoming == "ordinary" ? 1 : 2, AIBrain.GoalRevision));
                AIPlanner.TickHeldBranchForTest(10.2f);
                if (incoming == "ordinary")
                {
                    check(original?.InstanceSendCalls == 1 && UnityWebRequest.SendCalls == 1 && builds == 1
                        && s.CoopAlert.Pending.Any(e => e.Text.Contains(incoming))
                        && s.CoopAlert.InFlight.Any(e => e.Text.Contains("first"))
                        && !TestExecInputs.LastSentReportJson().Contains(incoming), "Ordinary notify leaves the held body intact");
                    AIPlanner.FinishAnswerForTest(w, p, 10.3f);
                    Time.realtimeSinceStartup = 11f;
                    TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision));
                    AIPlanner.TickCoop(w, p, 11f);
                    AIPlanner.TickPending(w, p, 11f);
                    check(builds == 2 && UnityWebRequest.SendCalls == 2 && s.CoopAlert.InFlight.Any(e => e.Text.Contains(incoming))
                        && !s.CoopAlert.InFlight.Any(e => e.Text.Contains("first")), "The next report carries the deferred call once");
                }
                else
                {
                    check(original?.InstanceSendCalls == 0 && original.Disposed && s.Delivery == null,
                        incoming + " invalidates the held report");
                    Time.frameCount++;
                    AIPlanner.TickPending(w, p, 10.3f);
                    check(builds == 2 && UnityWebRequest.SendCalls == 1 && s.CoopAlert.InFlight.Any(e =>
                        e.Text.Contains(incoming) && (incoming == "done" ? e.EventKind == "done" : e.Urgent)),
                        incoming + " is included in the rebuilt report");
                }
                AIPlanner.FinishAnswerForTest(w, p, 11.2f);
            }
            finally
            {
                ReportSendGuardTests.StopWriter(writer, gate, tmpDir);
                AIAgent.All = old;
                Harness.Reset();
            }
        }
    }

    // Active escort/help notify immediately wakes target with coop_event text;
    // leaving a 3-party coop, closing, or pruning (>60s) supersedes stale pending notify alerts.
    private static void ScenarioActiveNotify(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur; // gemini
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var partner2 = new AIAgent { Id = "claude", Name = "Claude" };
        AIAgent.All = new[] { requester, partner, partner2 };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        var peer2Ent = AIPlayerSpikeMod.ServerPlayerOf(partner2);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(25, 0, 0);
        w.EntityManager.Positions[peer2Ent] = new float3(30, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 회수", Where = "tile:50,-20", Need = 2
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.TryApply(partner2.Id, partner2.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2.2f);
            board.DrainReadyAlerts(requester.Id, 4f);
            board.DrainReadyAlerts(partner.Id, 4f);
            board.DrainReadyAlerts(partner2.Id, 4f);

            AIPlanner.Auto = true;
            using (AIAgent.Enter(partner)) AIPlanner.Auto = true;
            using (AIAgent.Enter(partner2)) AIPlanner.Auto = true;

            // 1) Requester sends notify via LLM answer -> partner wakes immediately with coop_update carrying the note.
            Time.realtimeSinceStartup = 5f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision,
                say: "@ChatGPT 북쪽으로 우회하자!",
                extraFields: "\"coop\":{\"op\":\"notify\",\"id\":\"" + id + "\",\"note\":\"북쪽으로 우회하자\",\"to\":\"ChatGPT\"}"));
            AIPlanner.ReportForTest(w, reqEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 5.2f);

            string peerReportJson = "";
            using (AIAgent.Enter(partner))
            {
                Time.realtimeSinceStartup = 6f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
                AIPlanner.TickCoop(w, peerEnt, 6f);
                AIPlanner.TickPending(w, peerEnt, 6f);
                peerReportJson = TestExecInputs.LastSentReportJson();
                AIPlanner.FinishAnswerForTest(w, peerEnt, 6.2f);
            }
            bool wokeWithNote = peerReportJson.Contains("Gemini의 알림: 북쪽으로 우회하자")
                && peerReportJson.Contains("\"trigger\":\"coop_update\"") && !board.HasPendingAlertsFor(partner2.Id, id);

            // 2) CN-C1: 3-party active coop -> broadcast notify -> partner cancels (Left, req stays Active with partner2)
            //    -> partner's pending notified is superseded (0 wakes), while partner2's notified stays pending.
            var broadcast = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Notify, RequestId = id, Note = "모두 북쪽으로"
            }, Online3(), 7f);
            check(broadcast.Ok && broadcast.DeliveredCount == 2, "Requester announcement reaches both partners");
            using (AIAgent.Enter(partner))
            {
                AIBrain.SetInCombatForTest(true);
                AIPlanner.TickCoop(w, peerEnt, 7f); // drained into partner's Pending while in combat
            }
            using (AIAgent.Enter(partner2))
            {
                AIBrain.SetInCombatForTest(true);
                AIPlanner.TickCoop(w, peer2Ent, 7f); // drained into partner2's Pending while in combat
            }
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = id, Note = "이탈" }, Online3(), 7.5f);
            bool stillActiveWithPeer2 = board.FindRequest(id)?.State == CoopState.Active;
            bool leftSuperseded = false;
            using (AIAgent.Enter(partner))
            {
                AIBrain.SetInCombatForTest(false);
                Time.frameCount++;
                int sendsBefore = UnityWebRequest.SendCalls;
                AIPlanner.TickCoop(w, peerEnt, 8f);
                AIPlanner.TickPending(w, peerEnt, 8f);
                leftSuperseded = UnityWebRequest.SendCalls == sendsBefore
                    && !AIPlanner.Cur.CoopAlert.HasPending && !AIPlanner.Pending;
            }
            bool remainingKept = false;
            using (AIAgent.Enter(partner2))
            {
                AIBrain.SetInCombatForTest(false);
                AIPlanner.TickCoop(w, peer2Ent, 8f);
                var p2 = AIPlanner.Cur.CoopAlert.Pending;
                for (int i = 0; i < p2.Count; i++) if (p2[i].EventKind == "notified") remainingKept = true;
            }

            // 3) CN-C1: Close request + prune (>60s, FindRequest == null) -> pending notified is superseded while done alert remains.
            board.TryApply(requester.Id, requester.Name, new CoopOpRequest { Op = CoopOpKind.Done, RequestId = id, Note = "끝" }, Online3(), 9f);
            board.TickExpire(75f, new[] { requester.Id, partner.Id, partner2.Id });
            bool prunedNull = board.FindRequest(id) == null;
            bool prunedSuperseded = false;
            using (AIAgent.Enter(partner2))
            {
                AIPlanner.TickCoop(w, peer2Ent, 75f);
                bool hasNotified = false, hasDone = false;
                var pending = AIPlanner.Cur.CoopAlert.Pending;
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i].EventKind == "notified") hasNotified = true;
                    if (pending[i].EventKind == "done") hasDone = true;
                }
                prunedSuperseded = prunedNull && !hasNotified && hasDone;
            }

            check(wokeWithNote && stillActiveWithPeer2 && leftSuperseded && remainingKept && prunedSuperseded,
                $"COOP-C-EX6 active notify: woke={wokeWithNote} active3={stillActiveWithPeer2} leftSup={leftSuperseded} remKept={remainingKept} prunedSup={prunedSuperseded}");
        }
        finally
        {
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            w.EntityManager.Positions.Remove(peer2Ent);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Active escort stays Active when partner goes down, and immediately wakes requester with wait:"down" + at/dist.
    private static void ScenarioDownActiveEscort(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur;
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(20, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "보스 동행", Where = "tile:50,-20", Need = 1
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.DrainReadyAlerts(requester.Id, 4f);
            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partner)) AIPlanner.Cur.HeldWatch = true;
            Time.realtimeSinceStartup = 4f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 4f);

            // Partner goes down: OnCoopDown wakes requester's tick immediately without cancelling escort.
            w.EntityManager.Healths[peerEnt] = 0;
            AIPlanner.OnCoopDown(partner.Id, 4.1f);
            bool stillActive = board.FindRequest(id).State == CoopState.Active;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
            AIPlanner.TickCoop(w, reqEnt, 4.1f);
            AIPlanner.TickPending(w, reqEnt, 4.1f);
            string json = TestExecInputs.LastSentReportJson();
            bool wokeDown = AIPlanner.Cur.Delivery?.CoopShown?.Notices?.Exists(n => n.Kind == "down" && n.ActorId == partner.Id) == true
                && json.Contains("\"wait\":\"down\"") && json.Contains("\"at\":\"tile:20,0\"") && json.Contains("\"dist\":20");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 4.2f);
            // Second tick while still down -> 0 duplicate wakes
            AIPlanner.TickCoop(w, reqEnt, 5f);
            AIPlanner.TickPending(w, reqEnt, 5f);
            bool noDup = UnityWebRequest.SendCalls == 1;

            check(stillActive && wokeDown && noDup,
                $"COOP-C-EX4 down active escort: active={stillActive} wokeDown={wokeDown} noDup={noDup}");
        }
        finally
        {
            w.EntityManager.Healths.Remove(peerEnt);
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Held near_arrival report is discarded before transport if partner moves >12 tiles away while waiting for barrier.
    private static void ScenarioHeldNearDiscarded(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur;
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(partner);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[peerEnt] = new float3(30, 0, 0);
        var writer = ReportSendGuardTests.StartBlockedWriter(out var gate, out var tmpDir);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행", Need = 1
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.DrainReadyAlerts(requester.Id, 4f);
            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partner)) AIPlanner.Cur.HeldWatch = true;
            Time.realtimeSinceStartup = 4f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 4f);

            AIRecords.Writer = writer;
            w.EntityManager.Positions[peerEnt] = new float3(5, 0, 0);
            Time.realtimeSinceStartup = 5f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 5f);
            AIPlanner.TickPending(w, reqEnt, 5f);
            var held = AIPlanner.Cur.Delivery;
            var req = held?.Req;
            bool heldOk = held?.Held == true && held.CoopShown?.Notices?.Exists(n => n.Kind == "near_arrival") == true;

            // Partner moves far (>28) while held -> barrier release discards stale near_arrival with 0 sends.
            w.EntityManager.Positions[peerEnt] = new float3(30, 0, 0);
            gate.Set();
            check(writer.Flush(2000), "COOP-C-EX5 writer released");
            Time.realtimeSinceStartup = 5.2f; Time.frameCount++;
            AIPlanner.TickHeldBranchForTest(5.2f);
            bool discarded = heldOk && req?.InstanceSendCalls == 0 && req.Disposed
                && AIPlanner.Cur.Delivery == null && UnityWebRequest.SendCalls == 0 && !AIPlanner.Pending;
            check(discarded, $"COOP-C-EX5 stale held near_arrival discarded: held={heldOk} discarded={discarded}");
        }
        finally
        {
            ReportSendGuardTests.StopWriter(writer, gate, tmpDir);
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(peerEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // COOP-C1: Unrelated grave recovery does not link to a boss/mine escort with a different destination,
    // while keep+start on an already-running recover_grave links the matching grave.
    private static void ScenarioEscortGraveLinkSafety(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur;
        var partner = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { requester, partner };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        try
        {
            AIPlanner.Auto = true;
            AIPlanner.CoopOnlineForTest = Online3();
            AIGrave.Visible.Clear();
            AIGrave.Visible.Add(new AIGrave.Lost { tile = new int2(10, 10) });
            var board = AIPlanner.CoopBoardForTests;

            // 1) Boss escort at tile:200,50 -> requester starts recover_grave at (10,10) -> MUST NOT link grave!
            string bossId = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "보스방 동행", Where = "tile:200,50", Need = 1
            }, Online3(), 1f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = bossId }, Online3(), 2f);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"goal\":{\"do\":\"recover_grave\",\"where\":\"tile:10,10\"}"));
            AIPlanner.ReportForTest(w, reqEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 4f);
            var bossReq = board.FindRequest(bossId);
            bool bossUnlinked = bossReq != null && !bossReq.HasGraveLink;
            board.TryApply(requester.Id, requester.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = bossId }, Online3(), 5f);

            // 2) Unspecified escort opened while already running recover_grave -> keep+notify links grave (10,10)!
            string graveId = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 회수 동행", Need = 1
            }, Online3(), 40f).RequestId;
            board.TryApply(partner.Id, partner.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = graveId }, Online3(), 41f);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision,
                extraFields: "\"coop\":{\"op\":\"notify\",\"id\":\"" + graveId + "\",\"note\":\"출발하자\"}"));
            AIPlanner.ReportForTest(w, reqEnt, AIPlanner.CoopTrigger);
            AIPlanner.FinishAnswerForTest(w, reqEnt, 42f);
            var graveReq = board.FindRequest(graveId);
            bool keepLinked = graveReq != null && graveReq.State == CoopState.Active
                && graveReq.HasGraveLink && graveReq.GraveX == 10 && graveReq.GraveY == 10;

            check(bossUnlinked && keepLinked,
                $"COOP-C1 grave link safety: bossUnlinked={bossUnlinked} keepLinked={keepLinked}");
        }
        finally
        {
            AIGrave.Visible.Clear();
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    private static void AlertQueueAndSettlement(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) 409 busy -> AlertsSettled(taken: false) calls CoopAlert.Lost() and restores pending alert
        Harness.Reset();
        AIPlanner.Auto = true;
        Time.realtimeSinceStartup = 10f; Time.frameCount++;
        string invitation = OpenHelp();
        TestExecInputs.QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        bool inFlightOnSend = !AIPlanner.Cur.CoopAlert.HasPending && AIPlanner.Cur.CoopAlert.HasInFlight;
        AIPlanner.FinishAnswerForTest(w, p, 12f);
        bool restoredOnLost = inFlightOnSend
            && AIPlanner.Cur.CoopAlert.HasPending
            && !AIPlanner.Cur.CoopAlert.HasInFlight
            && AIPlanner.Cur.CoopAlert.Pending.Count == 1
            && AIPlanner.Cur.CoopAlert.Pending[0].RequestId == invitation;

        // 2) 200 keep -> AlertsSettled(taken: true) calls CoopAlert.Answered() and clears queue
        Harness.Reset();
        AIPlanner.Auto = true;
        Time.realtimeSinceStartup = 20f; Time.frameCount++;
        OpenHelp();
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 22f);
        bool clearedOnAnswered = !AIPlanner.Cur.CoopAlert.HasPending && !AIPlanner.Cur.CoopAlert.HasInFlight;

        // 3) OnCoopAnswerApplied releases WaitActorReply only when the actor speaks (say != empty) and TimelineSeqAtGather >= DoneSeq
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 30f; Time.frameCount++;
        var board = AIPlanner.CoopBoardForTests;
        var openRes = board.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 1개", Item = "CopperOre", Count = 1 }, Online3(), 30f);
        board.TryApply("gemini", "Gemini", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = openRes.RequestId }, Online3(), 31f);
        board.DrainReadyAlerts("claude", 31f);
        long doneSeq = AITimelineSeq.Next();
        board.OnItemDelivered("gemini", "Gemini", "claude", "CopperOre", 1, 32f, doneSeq);
        bool waitingBeforeReply = !board.HasReadyAlerts("claude", 35f);
        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
        AIPlanner.ReportForTest(w, p, "goal_done");
        AIPlanner.FinishAnswerForTest(w, p, 34f);
        bool stillWaitingAfterSilentKeep = !board.HasReadyAlerts("claude", 34f);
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
        Time.realtimeSinceStartup = 10f; Time.frameCount++;
        OpenHelp();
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
        Time.realtimeSinceStartup = 20f; Time.frameCount++;
        OpenHelp();
        AIPlanner.SetPendingTriggerForTest(AIPlanner.CoopTrigger);
        AIPlanner.RetryAtForTest = 20f;
        AIPlanner.TickPending(w, p, 20f);
        bool deferredInCombat = UnityWebRequest.SendCalls == 0
            && AIPlanner.PendingTriggerForTest == AIPlanner.CoopTrigger
            && AIPlanner.RetryAtForTest >= 22f - 1e-4f
            && AIPlanner.Cur.CoopAlert.HasPending;

        // 3) Once combat ends and now >= retryAt, coop_update sends cleanly
        AIBrain.SetInCombatForTest(false);
        Time.realtimeSinceStartup = 22f; Time.frameCount++;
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

        // 1) A refused accept: the goal given with it starts at once (idle, and in place of a running goal), and the refusal is an
        // alert to the member itself (not duplicated into RejectedForTest); the same accept again is not told
        bool Refused(bool busy, string goalJson, GoalKind kind)
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIPlanner.CoopOnlineForTest = Online3();
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            if (busy) AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "", 1, "llm:gemini#0");
            var board = AIPlanner.CoopBoardForTests;
            var req = board.TryApply("claude", "Claude", new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "무덤 동행", Where = "tile:50,-20", Need = 1 }, Online3(), 10f);
            board.TryApply("gpt", "ChatGPT", new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req.RequestId }, Online3(), 11f);
            board.DrainReadyAlerts("gemini", 11.5f);
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + req.RequestId + "\"},\"goal\":" + goalJson));
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.FinishAnswerForTest(w, p, 12f);
            var told = board.DrainReadyAlerts("gemini", 12f);
            bool once = told.Count == 1 && told[0].EventKind == "refused" && told[0].RequestId == req.RequestId
                && !board.TellRefused("gemini", "Gemini", CoopOpKind.Accept, req.RequestId, "x", 13f);
            bool noDupReject = AIPlanner.RejectedForTest == null || !AIPlanner.RejectedForTest.Contains("정원");
            return once && noDupReject && AIGoals.Goal.IsReal && AIGoals.Goal.kind == kind && AIPlanner.PendingTriggerForTest != "retry"
                && !board.FindRequest(req.RequestId).IsPartner("gemini");
        }
        const string gotoJson = "{\"do\":\"goto\",\"where\":\"tile:50,-20\"}";
        bool acceptIdle = Refused(false, gotoJson, GoalKind.Goto);
        bool acceptBusy = Refused(true, gotoJson, GoalKind.Goto);
        bool acceptUnrelated = Refused(false, "{\"do\":\"explore\"}", GoalKind.Explore);

        // 4) Reverse rollback on BindPlanLimits refusal: accept(Help) rolled back, non-commit decline preserved,
        //    W59: RollbackCommitWhy is sent once as board "refused" alert and NOT duplicated into RejectedForTest.
        Harness.Reset();
        AIPlanner.Auto = true;
        AIPlanner.CoopOnlineForTest = Online3();
        Time.realtimeSinceStartup = 10f; Time.frameCount++;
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
        board4.DrainReadyAlerts("gemini", 10f);

        TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
            extraFields: "\"coop\":[{\"op\":\"decline\",\"id\":\"" + reqDecline.RequestId + "\",\"note\":\"바쁨\"},{\"op\":\"accept\",\"id\":\"" + reqAccept.RequestId + "\"}],"
                + "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
        AIPlanner.ReportForTest(w, p, AIPlanner.CoopTrigger);
        AIPlanner.FinishAnswerForTest(w, p, 11f);

        var accReqAfter = board4.FindRequest(reqAccept.RequestId);
        var decReqAfter = board4.FindRequest(reqDecline.RequestId);
        var rbRefused = board4.DrainReadyAlerts("gemini", 11f).FindAll(a => a.EventKind == "refused" && a.RequestId == reqAccept.RequestId);
        bool coopAlertSettledOnPartial = !AIPlanner.Cur.CoopAlert.HasPending && !AIPlanner.Cur.CoopAlert.HasInFlight;
        bool w59NoDupRollback = rbRefused.Count == 1 && rbRefused[0].Text.Contains(AICoopApply.RollbackCommitWhy)
            && (AIPlanner.RejectedForTest == null || !AIPlanner.RejectedForTest.Contains(AICoopApply.RollbackCommitWhy));
        bool reverseRollbackOk = accReqAfter != null && accReqAfter.State == CoopState.Open && !accReqAfter.IsPartner("gemini")
            && board4.DrainReadyAlerts("claude", 11f).Count == 0
            && decReqAfter != null && decReqAfter.IsDeclined("gemini")
            && w59NoDupRollback
            && coopAlertSettledOnPartial;

        check(acceptIdle && acceptBusy && acceptUnrelated && reverseRollbackOk,
            $"COOP-EX-3 refused accept single-channel & rollback: idle={acceptIdle} busy={acceptBusy} unrelated={acceptUnrelated} revBindRollback={reverseRollbackOk} w59={w59NoDupRollback} partialCoopSettled={coopAlertSettledOnPartial}");
    }

    // E7: After first accept immediately starts an escort (need=2), unresponded invited peer C keeps its "opened" alert
    // while CanAcceptMore() is true, and discards it once capacity fills.
    private static void ScenarioMidJoinOpenedKeptUntilFull(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur; // gemini
        var bob = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var carol = new AIAgent { Id = "claude", Name = "Claude" };
        var dave = new AIAgent { Id = "grok", Name = "Grok" };
        AIAgent.All = new[] { requester, bob, carol, dave };
        var online4 = new List<CoopMemberInfo>
        {
            new CoopMemberInfo(requester.Id, requester.Name),
            new CoopMemberInfo(bob.Id, bob.Name),
            new CoopMemberInfo(carol.Id, carol.Name),
            new CoopMemberInfo(dave.Id, dave.Name),
        };
        var w = Harness.World;
        var carolEnt = AIPlayerSpikeMod.ServerPlayerOf(carol);
        var daveEnt = AIPlayerSpikeMod.ServerPlayerOf(dave);
        try
        {
            AIPlanner.CoopOnlineForTest = online4;
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "2명 동행", Need = 2
            }, online4, 1f).RequestId;
            // Bob accepts -> Active immediately, 1 slot still open
            board.TryApply(bob.Id, bob.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online4, 2f);

            // Carol (unresponded) ticks while 1 slot remains -> "opened" alert is KEPT (not superseded)
            bool carolKeptOpened;
            using (AIAgent.Enter(carol))
            {
                AIPlanner.Auto = true;
                AIPlanner.Cur.HeldWatch = true;
                Time.realtimeSinceStartup = 3f; Time.frameCount++;
                AIPlanner.TickCoop(w, carolEnt, 3f);
                carolKeptOpened = AIPlanner.Cur.CoopAlert.HasPending
                    && AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "opened" && e.RequestId == id);
            }

            // Carol mid-joins -> capacity now full (2/2)
            board.TryApply(carol.Id, carol.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online4, 4f);

            // Dave (still unresponded) ticks after full -> "opened" alert is superseded and discarded
            bool daveDiscarded;
            using (AIAgent.Enter(dave))
            {
                AIPlanner.Auto = true;
                AIPlanner.Cur.HeldWatch = true;
                Time.realtimeSinceStartup = 5f; Time.frameCount++;
                AIPlanner.TickCoop(w, daveEnt, 5f);
                daveDiscarded = !AIPlanner.Cur.CoopAlert.HasPending;
            }

            check(carolKeptOpened && daveDiscarded,
                $"COOP-EX-4 mid-join opened alert lifecycle: keptWhileOpen={carolKeptOpened} discardedWhenFull={daveDiscarded}");
        }
        finally
        {
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // E8-2: Partner B goes down then revives -> BOTH requester A and other partner C receive "revived" alert & immediate wake.
    private static void ScenarioPartnerRevivedAllParticipants(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur; // gemini
        var partnerB = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var partnerC = new AIAgent { Id = "claude", Name = "Claude" };
        AIAgent.All = new[] { requester, partnerB, partnerC };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var bEnt = AIPlayerSpikeMod.ServerPlayerOf(partnerB);
        var cEnt = AIPlayerSpikeMod.ServerPlayerOf(partnerC);
        w.EntityManager.Positions[reqEnt] = new float3(0, 0, 0);
        w.EntityManager.Positions[bEnt] = new float3(20, 0, 0);
        w.EntityManager.Positions[cEnt] = new float3(25, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            var board = AIPlanner.CoopBoardForTests;
            string id = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "3인 동행"
            }, Online3(), 1f).RequestId;
            board.TryApply(partnerB.Id, partnerB.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2f);
            board.TryApply(partnerC.Id, partnerC.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, Online3(), 2.5f);
            board.DrainReadyAlerts(requester.Id, 3f);
            board.DrainReadyAlerts(partnerB.Id, 3f);
            board.DrainReadyAlerts(partnerC.Id, 3f);

            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partnerC)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; }

            // Partner B goes down then revives
            w.EntityManager.Healths[bEnt] = 0;
            AIPlanner.OnCoopDown(partnerB.Id, 5f);
            w.EntityManager.Healths[bEnt] = 100;
            AIPlanner.OnCoopRevived(partnerB.Id, 10f);

            // Requester wakes with revived
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 10f);
            bool reqHasRevived = AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "revived" && e.ActorId == partnerB.Id);

            // Other partner C ALSO wakes with revived (not blocked by COOP-R4 progress privacy)
            bool cHasRevived;
            using (AIAgent.Enter(partnerC))
            {
                Time.realtimeSinceStartup = 10f; Time.frameCount++;
                AIPlanner.TickCoop(w, cEnt, 10f);
                cHasRevived = AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "revived" && e.ActorId == partnerB.Id);
            }

            check(reqHasRevived && cHasRevived,
                $"COOP-EX-5 partner revived notifies requester and all partners: req={reqHasRevived} partnerC={cHasRevived}");
        }
        finally
        {
            w.EntityManager.Healths.Remove(bEnt);
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(bEnt);
            w.EntityManager.Positions.Remove(cEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // E8-3: (a) BindPlanLimits rollback does NOT erase chat_wake for a pure-hold peer in another Active coop;
    //       (b) if the peer leaves pure hold before send, SupersededCoopAlert discards the stale chat_wake.
    private static void ScenarioChatWakeAfterRollbackAndReverify(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var speaker = AIAgent.Cur; // gemini
        var heldPeer = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var otherReq = new AIAgent { Id = "claude", Name = "Claude" };
        AIAgent.All = new[] { speaker, heldPeer, otherReq };
        var w = Harness.World;
        var spkEnt = AIPlayerSpikeMod.ServerPlayerOf(speaker);
        var heldEnt = AIPlayerSpikeMod.ServerPlayerOf(heldPeer);
        try
        {
            AIPlanner.Auto = true;
            AIPlanner.CoopOnlineForTest = Online3();
            Time.realtimeSinceStartup = 10f; Time.frameCount++;

            var board = AIPlanner.CoopBoardForTests;
            // Active escort between speaker and heldPeer (who is in pure hold)
            string activeId = board.TryApply(heldPeer.Id, heldPeer.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행 대기"
            }, Online3(), 1f).RequestId;
            board.TryApply(speaker.Id, speaker.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = activeId }, Online3(), 2f);
            board.DrainReadyAlerts(heldPeer.Id, 3f);
            board.DrainReadyAlerts(speaker.Id, 3f);

            using (AIAgent.Enter(heldPeer))
            {
                AIPlanner.Auto = true;
                AIPlanner.Cur.HeldWatch = true;
                AIGoals.Goal = new AIGoal();
            }

            // Open help from otherReq that speaker tries to accept alongside a BindPlanLimits-rejected set + say
            string helpId = board.TryApply(otherReq.Id, otherReq.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 10개", Item = "CopperOre", Count = 10, Need = 1
            }, Online3(), 5f).RequestId;
            board.DrainReadyAlerts(speaker.Id, 5f);

            const string src = "llm:gemini#0";
            AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름", Source = src }, null);
            AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름", Source = src }, null);
            AIPlanner.Cur.Plan.Set(src, new List<PlanStep> { new PlanStep("explore", null, 1) });
            AIGoals.SetGoal(w, spkEnt, GoalKind.Explore, ObjectID.None, "", 1, src);

            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                say: "잠깐만, 곧 갈게!",
                extraFields: "\"coop\":{\"op\":\"accept\",\"id\":\"" + helpId + "\"},"
                    + "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10f);

            // (a) helpId accept was rolled back, yet chat_wake for heldPeer in activeId SURVIVED!
            bool helpRolledBack = board.FindRequest(helpId).State == CoopState.Open && !board.FindRequest(helpId).IsPartner(speaker.Id);
            bool wakeSurvivedRollback;
            using (AIAgent.Enter(heldPeer))
            {
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                AIPlanner.TickCoop(w, heldEnt, 10.5f);
                wakeSurvivedRollback = AIPlanner.Cur.CoopAlert.HasPending
                    && AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "chat_wake" && e.RequestId == activeId
                        && !e.Text.Contains("잠깐만"));
                // (b) Running non-wait skill (e.g. goal-less BreakSkill) disqualifies pure hold -> SupersededCoopAlert discards stale chat_wake
                AIBody.Current = new BreakSkill { Status = SkillStatus.Running, IsGrave = true };
                AIPlanner.Cur._coopNextAt = 0f;
                AIPlanner.TickCoop(w, heldEnt, 11f);
                AIBody.Current = null;
            }
            bool supersededOnRunningSkill;
            using (AIAgent.Enter(heldPeer))
                supersededOnRunningSkill = !AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "chat_wake");

            check(helpRolledBack && wakeSurvivedRollback && supersededOnRunningSkill,
                $"COOP-EX-6 chat_wake rollback survival & reverify: rb={helpRolledBack} survived={wakeSurvivedRollback} superseded={supersededOnRunningSkill}");
        }
        finally
        {
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // E17: Multiple progress notices on the top priority request (down + straggle) are all emitted in timeline(coop_event)
    // and settled 1:1 on Accept, while omitted progress notices on a second request remain unsettled.
    private static void ScenarioE17MultiNoticeOneToOneSettlement(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var requester = AIAgent.Cur; // gemini
        var partnerB = new AIAgent { Id = "claude", Name = "Claude" };
        var partnerC = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        var partnerD = new AIAgent { Id = "grok", Name = "Grok" };
        AIAgent.All = new[] { requester, partnerB, partnerC, partnerD };
        var online4 = new List<CoopMemberInfo>
        {
            new CoopMemberInfo(requester.Id, requester.Name),
            new CoopMemberInfo(partnerB.Id, partnerB.Name),
            new CoopMemberInfo(partnerC.Id, partnerC.Name),
            new CoopMemberInfo(partnerD.Id, partnerD.Name),
        };
        var w = Harness.World;
        var reqEnt = AIPlayerSpikeMod.ServerPlayerOf(requester);
        var bEnt = AIPlayerSpikeMod.ServerPlayerOf(partnerB);
        var cEnt = AIPlayerSpikeMod.ServerPlayerOf(partnerC);
        var dEnt = AIPlayerSpikeMod.ServerPlayerOf(partnerD);
        w.EntityManager.Positions[reqEnt] = new float3(60, 0, 0);
        w.EntityManager.Positions[bEnt] = new float3(65, 0, 0);
        w.EntityManager.Positions[cEnt] = new float3(68, 0, 0);
        w.EntityManager.Positions[dEnt] = new float3(64, 0, 0);
        try
        {
            AIPlanner.CoopOnlineForTest = online4;
            AIPlanner.Auto = true;
            AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partnerB)) AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partnerC)) AIPlanner.Cur.HeldWatch = true;
            using (AIAgent.Enter(partnerD)) AIPlanner.Cur.HeldWatch = true;
            AIShare.TestInBase = (x, y) => false;
            var board = AIPlanner.CoopBoardForTests;

            // Request 2 (older UpdatedAt): partnerD is requester, requester is partner
            string req2 = board.TryApply(partnerD.Id, partnerD.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "원정 2", Need = 1
            }, online4, 1f).RequestId;
            board.TryApply(requester.Id, requester.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req2 }, online4, 1.5f);

            // Request 1 (newer UpdatedAt -> first in SnapshotFor): requester + partnerB + partnerC
            string req1 = board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "원정 1", Need = 2
            }, online4, 2f).RequestId;
            board.TryApply(partnerB.Id, partnerB.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req1 }, online4, 2.5f);
            board.TryApply(partnerC.Id, partnerC.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = req1 }, online4, 3f);

            board.DrainReadyAlerts(requester.Id, 4f);
            // Seed out-of-base proximity (<=20 tiles) for req1 so straggle arms for partnerC.
            Time.realtimeSinceStartup = 4f; Time.frameCount++;
            AIPlanner.TickCoop(w, reqEnt, 4f);

            // Trigger simultaneous down (partnerB) + straggle (partnerC at dist=45) on req1, AND down (partnerD) on req2.
            w.EntityManager.Healths[bEnt] = 0;
            w.EntityManager.Positions[cEnt] = new float3(105, 0, 0);
            w.EntityManager.Healths[dEnt] = 0;

            Time.realtimeSinceStartup = 5f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 1, AIBrain.GoalRevision));
            AIPlanner.TickCoop(w, reqEnt, 5f);
            AIPlanner.TickPending(w, reqEnt, 5f);
            string json1 = TestExecInputs.LastSentReportJson();
            var shown1 = AIPlanner.Cur.Delivery?.CoopShown?.Notices;
            bool firstDeliveredBoth = shown1 != null && shown1.Count == 2
                && shown1.Exists(n => n.RequestId == req1 && n.ActorId == partnerB.Id && n.Kind == "down")
                && shown1.Exists(n => n.RequestId == req1 && n.ActorId == partnerC.Id && n.Kind == "straggle")
                && json1.Contains("Claude 쓰러짐") && json1.Contains("ChatGPT 동행에서 멀리 떨어짐(45칸)");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 5.2f);

            // Next tick: req1 notices are settled (0 repeat), while req2's omitted down notice STILL fires!
            Time.realtimeSinceStartup = 6f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", 2, AIBrain.GoalRevision));
            AIPlanner.TickCoop(w, reqEnt, 6f);
            AIPlanner.TickPending(w, reqEnt, 6f);
            string json2 = TestExecInputs.LastSentReportJson();
            var shown2 = AIPlanner.Cur.Delivery?.CoopShown?.Notices;
            bool secondStillFires = shown2 != null && shown2.Count == 1
                && shown2[0].RequestId == req2 && shown2[0].ActorId == partnerD.Id && shown2[0].Kind == "down"
                && json2.Contains("Grok 쓰러짐") && !json2.Contains("ChatGPT 동행에서 멀리 떨어짐");
            AIPlanner.FinishAnswerForTest(w, reqEnt, 6.2f);

            check(firstDeliveredBoth && secondStillFires,
                $"COOP-EX-7 E17 multi-notice 1:1 settlement: firstBoth={firstDeliveredBoth} secondPreserved={secondStillFires}");
        }
        finally
        {
            w.EntityManager.Healths.Remove(bEnt);
            w.EntityManager.Healths.Remove(dEnt);
            w.EntityManager.Positions.Remove(reqEnt);
            w.EntityManager.Positions.Remove(bEnt);
            w.EntityManager.Positions.Remove(cEnt);
            w.EntityManager.Positions.Remove(dEnt);
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // E18-1: Normal give emits item_received event + wake (0 duplicate when coop help completes),
    // third-party AI intercept emits intercept event + wake, and in-flight delivery defers follow-up wake without loss.
    private static void ScenarioE18ItemReceivedAndIntercept(Action<bool, string> check)
    {
        Harness.Reset();
        var old = AIAgent.All;
        var sender = AIAgent.Cur; // gemini
        var receiver = new AIAgent { Id = "claude", Name = "Claude" };
        var third = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        AIAgent.All = new[] { sender, receiver, third };
        var w = Harness.World;
        var recvEnt = AIPlayerSpikeMod.ServerPlayerOf(receiver);
        var thirdEnt = AIPlayerSpikeMod.ServerPlayerOf(third);
        try
        {
            AIPlanner.CoopOnlineForTest = Online3();
            using (AIAgent.Enter(receiver)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; }
            using (AIAgent.Enter(third)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; }

            // 1) Normal give (completed == 0) -> item_received event + wake
            AIPlanner.OnCoopItemDelivered(sender.Id, receiver.Id, "Wood", 5, 10f);
            bool normalWoke = false;
            using (AIAgent.Enter(receiver))
            {
                Time.realtimeSinceStartup = 11.8f; Time.frameCount++;
                AIPlanner.TickItemReceived(w, recvEnt, 11.8f);
                bool queued = AIPlanner.PendingTriggerForTest == AIPlanner.ItemReceivedTrigger;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision));
                AIPlanner.TickPending(w, recvEnt, 11.8f);
                string json = TestExecInputs.LastSentReportJson();
                normalWoke = queued && json.Contains("\"trigger\":\"item_received\"")
                    && json.Contains("Gemini에게서 Wood 5개 건네받음");
                AIPlanner.FinishAnswerForTest(w, recvEnt, 12f);
            }

            // 2) Coop help auto-complete (completed > 0) -> 0 duplicate item_received
            var board = AIPlanner.CoopBoardForTests;
            string helpId = board.TryApply(receiver.Id, receiver.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "구리 3개", Item = "CopperOre", Count = 3, Need = 1
            }, Online3(), 15f).RequestId;
            board.TryApply(sender.Id, sender.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = helpId }, Online3(), 16f);
            AIPlanner.OnCoopItemDelivered(sender.Id, receiver.Id, "CopperOre", 3, 20f);
            bool helpNoDup;
            using (AIAgent.Enter(receiver))
                helpNoDup = !AIPlanner.Cur.ItemReceived.HasPending && board.FindRequest(helpId).State == CoopState.Done;

            // 3) Third-party AI intercept -> intercept event + item_received wake
            AIPlanner.OnGiveInterceptedByOther(sender.Id, third.Id, receiver.Name, "CopperBar", 3, 30f);
            bool interceptWoke = false;
            using (AIAgent.Enter(third))
            {
                Time.realtimeSinceStartup = 31.8f; Time.frameCount++;
                AIPlanner.TickItemReceived(w, thirdEnt, 31.8f);
                bool queued = AIPlanner.PendingTriggerForTest == AIPlanner.ItemReceivedTrigger;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision));
                AIPlanner.TickPending(w, thirdEnt, 31.8f);
                string json = TestExecInputs.LastSentReportJson();
                interceptWoke = queued && json.Contains("\"trigger\":\"item_received\"")
                    && json.Contains("Gemini이(가) Claude에게 건넨 CopperBar 3개를 내가 대신 주움");
                AIPlanner.FinishAnswerForTest(w, thirdEnt, 32f);
            }

            // 4) In-flight report while item_received drains -> follow-up wake fires after completion (not lost),
            //    and already-answered event produces 0 extra wake.
            bool inFlightFollowUp = false, consumedNoExtra = false;
            using (AIAgent.Enter(receiver))
            {
                Time.realtimeSinceStartup = 40f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision));
                AIPlanner.ReportForTest(w, recvEnt, "periodic");
                AIPlanner.OnCoopItemDelivered(sender.Id, receiver.Id, "TinOre", 4, 40f);
                Time.realtimeSinceStartup = 41.8f; Time.frameCount++;
                AIPlanner.TickItemReceived(w, recvEnt, 41.8f);
                bool deferredWhileInFlight = AIPlanner.Cur.LightweightWake.PendingItemReceivedSeq > 0
                    && AIPlanner.PendingTriggerForTest == null;
                AIPlanner.FinishAnswerForTest(w, recvEnt, 42f);
                Time.realtimeSinceStartup = 42.1f; Time.frameCount++;
                AIPlanner.TickItemReceived(w, recvEnt, 42.1f);
                bool wokeAfter = AIPlanner.PendingTriggerForTest == AIPlanner.ItemReceivedTrigger;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 3, AIBrain.GoalRevision));
                AIPlanner.TickPending(w, recvEnt, 42.1f);
                string json = TestExecInputs.LastSentReportJson();
                inFlightFollowUp = deferredWhileInFlight && wokeAfter && json.Contains("Gemini에게서 TinOre 4개 건네받음");
                AIPlanner.FinishAnswerForTest(w, recvEnt, 42.2f);

                // Next tick after event was answered -> 0 extra wake
                int sendsBefore = UnityWebRequest.SendCalls;
                AIPlanner.TickItemReceived(w, recvEnt, 43f);
                AIPlanner.TickPending(w, recvEnt, 43f);
                consumedNoExtra = UnityWebRequest.SendCalls == sendsBefore && AIPlanner.PendingTriggerForTest == null;
            }

            check(normalWoke && helpNoDup && interceptWoke && inFlightFollowUp && consumedNoExtra,
                $"COOP-EX-8 E18-1 item_received & intercept: normal={normalWoke} helpNoDup={helpNoDup} intercept={interceptWoke} followUp={inFlightFollowUp} noExtra={consumedNoExtra}");
        }
        finally
        {
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // E18-3: Single @name wakes pure-hold peer outside coop with 1-hop block (preserved across retry & host_said piggyback),
    // defers during in-flight delivery, drops cleanly in combat without spending cooldown, survives 409 retry, and preserves E8.
    private static void ScenarioE18DirectMentionHoldWake(Action<bool, string> check)
    {
        var old = AIAgent.All;
        void Setup(out AIAgent speaker, out AIAgent peer, out AIAgent worker)
        {
            Harness.Reset();
            speaker = AIAgent.Cur; // gemini
            peer = new AIAgent { Id = "gpt", Name = "ChatGPT" };
            worker = new AIAgent { Id = "claude", Name = "Claude" };
            AIAgent.All = new[] { speaker, peer, worker };
            AIPlanner.CoopOnlineForTest = Online3();
            using (AIAgent.Enter(speaker)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; AIGoals.Goal = new AIGoal(); }
            using (AIAgent.Enter(peer)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; AIGoals.Goal = new AIGoal(); }
            using (AIAgent.Enter(worker)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = false; AIGoals.Goal = new AIGoal { kind = GoalKind.Gather, item = ObjectID.Wood, count = 5 }; }
        }

        try
        {
            // 1) Direct @ChatGPT wakes held peer (chat_wake); peer's reply @Gemini is blocked by E18 1-hop; working peer / @all ignored.
            Setup(out var spk, out var peer, out var worker);
            var w = Harness.World;
            var spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 구리 좀 줄 수 있어?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case1Woke = false, case1HopBlocked = false;
            using (AIAgent.Enter(peer))
            {
                bool queued = AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger;
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@Gemini 응 줄 수 있어!"));
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                string json = TestExecInputs.LastSentReportJson();
                case1Woke = queued && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true
                    && json.Contains("\"trigger\":\"chat_wake\"") && json.Contains("@ChatGPT 구리 좀 줄 수 있어?") && !json.Contains("coop_event");
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
            }
            case1HopBlocked = AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // 2) Rejected chat_wake reply -> AskAgainNow retry 2nd reply ALSO keeps E18 1-hop block.
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 도와줄래?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case2RetryOrigin = false, case2HopBlocked = false;
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson("{\"error\":\"parse\",\"detail\":\"bad json\"}");
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
                bool queuedRetry = AIPlanner.PendingTriggerForTest == "retry" && AIPlanner.Cur.LightweightWake.ReaskDirectChatOrigin;
                Time.realtimeSinceStartup = 10.7f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@Gemini 재질문 답이야!"));
                AIPlanner.TickPending(w, peerEnt, 10.7f);
                case2RetryOrigin = queuedRetry && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.8f);
            }
            case2HopBlocked = AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // 3) host_said piggyback carrying direct mention -> reply ALSO keeps E18 1-hop block.
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 어디야?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case3PiggybackOrigin = false, case3HopBlocked = false;
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@Gemini 기지야!", order: "answered"));
                AIPlanner.OnHostSaid(w, peerEnt, "안녕", direct: true);
                case3PiggybackOrigin = AIPlanner.Cur.Delivery?.Trigger == "host_said" && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
            }
            case3HopBlocked = AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // 4) In-flight report when @ChatGPT arrives: stays hold -> follow-up chat_wake; leaves hold (set) -> 0 send & 0 cooldown spent.
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            bool case4StayHoldWoke = false, case4LeftHoldNoSpend = false;
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision));
                AIPlanner.ReportForTest(w, peerEnt, "periodic");
            }
            Time.realtimeSinceStartup = 10.1f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 잠깐 볼래?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.2f);
            using (AIAgent.Enter(peer))
            {
                bool deferred = AIPlanner.Cur.LightweightWake.DirectChatSeq > 0 && AIPlanner.PendingTriggerForTest == null;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.3f);
                Time.realtimeSinceStartup = 10.4f; Time.frameCount++;
                AIPlanner.TickDirectChatWake(10.4f);
                case4StayHoldWoke = deferred && AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger;
            }
            // 4b: peer leaves hold via set -> 0 send & 0 cooldown spent (next @ChatGPT after returning to hold wakes immediately)
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, extraFields: "\"goal\":{\"do\":\"explore\"}"));
                AIPlanner.ReportForTest(w, peerEnt, "periodic");
            }
            Time.realtimeSinceStartup = 10.1f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 잠깐"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.2f);
            using (AIAgent.Enter(peer))
            {
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.3f);
                AIPlanner.TickDirectChatWake(10.4f);
                bool clearedOnSet = AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;
                // Peer returns to pure hold right away (within 25s) -> cooldown was NOT spent, so a fresh @ChatGPT wakes immediately!
                AIPlanner.Cur.Plan.Clear();
                AIGoals.Goal = new AIGoal();
                AIPlanner.Cur.HeldWatch = true;
                case4LeftHoldNoSpend = clearedOnSet;
            }
            Time.realtimeSinceStartup = 12f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@ChatGPT 이제 한가해?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 12.1f);
            using (AIAgent.Enter(peer))
                case4LeftHoldNoSpend &= AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger;

            // 5) Combat before ChatWakeSendNow -> immediate discard with 0 send & 0 cooldown spent.
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 여기 봐"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case5CombatDiscard = false;
            using (AIAgent.Enter(peer))
            {
                AIBrain.SetInCombatForTest(true);
                int sendsBefore = UnityWebRequest.SendCalls;
                Time.realtimeSinceStartup = 10.2f; Time.frameCount++;
                AIPlanner.TickPending(w, peerEnt, 10.2f);
                case5CombatDiscard = UnityWebRequest.SendCalls == sendsBefore && AIPlanner.PendingTriggerForTest == null
                    && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;
                AIBrain.SetInCombatForTest(false);
            }
            // Fresh @ChatGPT at 12s (within 25s) still wakes because combat discard spent 0 cooldown!
            Time.realtimeSinceStartup = 12f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@ChatGPT 전투 끝났어?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 12.1f);
            using (AIAgent.Enter(peer))
                case5CombatDiscard &= AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger;

            // 6) 409 busy on chat_wake -> retries at now+5f without self-cooldown block (DirectChatConsumed == true).
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 도와줘"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case6Retry409 = false;
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueError(UnityWebRequest.Result.ProtocolError, 409, "Conflict", "{\"error\":\"busy\"}");
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
                bool queued409 = AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger && AIPlanner.Cur.LightweightWake.DirectChatConsumed;
                Time.realtimeSinceStartup = 16f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision));
                int sendsBefore = UnityWebRequest.SendCalls;
                AIPlanner.TickPending(w, peerEnt, 16f);
                case6Retry409 = queued409 && UnityWebRequest.SendCalls == sendsBefore + 1
                    && AIPlanner.Cur.Delivery?.Trigger == AIPlanner.ChatWakeTrigger;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 16.2f);
            }

            // 7) Active coop shared between speaker and peer: E8 coop_update fires once (0 E18 chat_wake),
            //    and peer's reply say STILL wakes speaker via E8 (E8 preserved!).
            Setup(out spk, out peer, out worker);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            var board = AIPlanner.CoopBoardForTests;
            string escId = board.TryApply(spk.Id, spk.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "동행" }, Online3(), 1f).RequestId;
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escId }, Online3(), 2f);
            board.DrainReadyAlerts(spk.Id, 3f);
            board.DrainReadyAlerts(peer.Id, 3f);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 출발하자"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool case7E8Only = false, case7E8ReplyPreserved = false;
            using (AIAgent.Enter(peer))
            {
                bool noDirectWake = AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                AIPlanner.TickCoop(w, peerEnt, 10.5f);
                case7E8Only = noDirectWake && AIPlanner.PendingTriggerForTest == AIPlanner.CoopTrigger
                    && AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "chat_wake");
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@Gemini 그래 출발하자!"));
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
            }
            Time.realtimeSinceStartup = 11f; Time.frameCount++;
            AIPlanner.TickCoop(w, spkEnt, 11f);
            case7E8ReplyPreserved = AIPlanner.PendingTriggerForTest == AIPlanner.CoopTrigger
                && AIPlanner.Cur.CoopAlert.Pending.Any(e => e.EventKind == "chat_wake");

            check(case1Woke && case1HopBlocked && case2RetryOrigin && case2HopBlocked
                && case3PiggybackOrigin && case3HopBlocked && case4StayHoldWoke && case4LeftHoldNoSpend
                && case5CombatDiscard && case6Retry409 && case7E8Only && case7E8ReplyPreserved,
                $"COOP-EX-9 E18-3 direct @name hold wake: c1=({case1Woke},{case1HopBlocked}) c2=({case2RetryOrigin},{case2HopBlocked}) c3=({case3PiggybackOrigin},{case3HopBlocked}) c4=({case4StayHoldWoke},{case4LeftHoldNoSpend}) c5={case5CombatDiscard} c6={case6Retry409} c7=({case7E8Only},{case7E8ReplyPreserved})");
        }
        finally
        {
            AIAgent.All = old;
            Harness.Reset();
        }
    }

    // Gate 2 regressions: (A) 2 consecutive rejected chat_wake answers stop without infinite re-queue;
    // (B) refusedAll retry keeps E18 1-hop; (C) BindPlanLimits retry keeps E18 1-hop;
    // (D) direct @mention arriving while host_said is already pending keeps E18 1-hop;
    // (E) held chat_wake discarded on combat before dispatch spends 0 cooldown;
    // (F) 3-member active escort OnCoopDown includes other partners in activeCoopPeers (help keeps requester only).
    private static void ScenarioGate2Regressions(Action<bool, string> check)
    {
        var old = AIAgent.All;
        void Setup(out AIAgent spk, out AIAgent peer, out AIAgent third)
        {
            Harness.Reset();
            spk = AIAgent.Cur; // gemini
            peer = new AIAgent { Id = "gpt", Name = "ChatGPT" };
            third = new AIAgent { Id = "claude", Name = "Claude" };
            AIAgent.All = new[] { spk, peer, third };
            AIPlanner.CoopOnlineForTest = Online3();
            using (AIAgent.Enter(spk)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; AIGoals.Goal = new AIGoal(); }
            using (AIAgent.Enter(peer)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; AIGoals.Goal = new AIGoal(); }
            using (AIAgent.Enter(third)) { AIPlanner.Auto = true; AIPlanner.Cur.HeldWatch = true; AIGoals.Goal = new AIGoal(); }
        }

        try
        {
            // A) 2 consecutive rejected chat_wake answers -> TickDirectChatWake clears with 0 infinite re-queue.
            Setup(out var spk, out var peer, out var third);
            var w = Harness.World;
            var spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            var peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 안녕"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool caseANoLoop = false;
            using (AIAgent.Enter(peer))
            {
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 99, AIBrain.GoalRevision)); // mismatch #1 -> retry
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
                bool queuedRetry = AIPlanner.PendingTriggerForTest == "retry";
                Time.realtimeSinceStartup = 10.7f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 99, AIBrain.GoalRevision)); // mismatch #2 -> Lost, no retry
                AIPlanner.TickPending(w, peerEnt, 10.7f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.8f);
                int sendsBefore = UnityWebRequest.SendCalls;
                Time.realtimeSinceStartup = 11f; Time.frameCount++;
                AIPlanner.TickDirectChatWake(11f);
                AIPlanner.TickPending(w, peerEnt, 11f);
                caseANoLoop = queuedRetry && AIPlanner.PendingTriggerForTest == null
                    && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0 && UnityWebRequest.SendCalls == sendsBefore;
            }

            // B) refusedAll retry keeps E18 1-hop block.
            Setup(out spk, out peer, out third);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 도와줄래?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool caseBRefusedAllHop = false;
            using (AIAgent.Enter(peer))
            {
                AIPlanner.TestCheckGoalHook = (d, item, count) => d == "explore" ? "지금 탐험 불가" : null;
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision, say: "@Gemini 첫 답", extraFields: "\"goal\":{\"do\":\"explore\"}"));
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
                AIPlanner.TestCheckGoalHook = null;
                bool retryCarried = AIPlanner.PendingTriggerForTest == "retry" && AIPlanner.Cur.LightweightWake.ReaskDirectChatOrigin;
                Time.realtimeSinceStartup = 10.7f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@Gemini 거절 재질문 답"));
                AIPlanner.TickPending(w, peerEnt, 10.7f);
                caseBRefusedAllHop = retryCarried && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.8f);
            }
            caseBRefusedAllHop &= AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // C) BindPlanLimits retry keeps E18 1-hop block.
            Setup(out spk, out peer, out third);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 구리 캐줄래?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic");
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
            bool caseCBindLimitHop = false;
            using (AIAgent.Enter(peer))
            {
                AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 최대 10개", State = "따름" }, null);
                AIPlanner.Orders.Add(new HostOrder { Id = 2, Text = "나무도 모아줘", State = "따름" }, null);
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", 1, AIBrain.GoalRevision,
                    extraFields: "\"plan\":[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":10,\"max_count\":10}]"));
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
                bool retryCarried = AIPlanner.PendingTriggerForTest == "retry" && AIPlanner.Cur.LightweightWake.ReaskDirectChatOrigin;
                Time.realtimeSinceStartup = 10.7f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@Gemini 한도 재질문 답"));
                AIPlanner.TickPending(w, peerEnt, 10.7f);
                caseCBindLimitHop = retryCarried && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.8f);
            }
            caseCBindLimitHop &= AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // D) Direct @mention arriving while host_said is already pending in peer.Inbox preserves E18 1-hop on that host_said.
            Setup(out spk, out peer, out third);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            Time.realtimeSinceStartup = 10f; Time.frameCount++;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 어디야?"));
            AIPlanner.ReportForTest(w, spkEnt, "periodic"); // takes this frame's report turn
            using (AIAgent.Enter(peer))
                AIPlanner.OnHostSaid(w, peerEnt, "안녕", direct: true); // deferred into peer.Inbox as pending host_said
            AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f); // speaker says @ChatGPT while peer already has pending host_said!
            bool caseDPendingHostHop = false;
            using (AIAgent.Enter(peer))
            {
                bool seqRecorded = AIPlanner.PendingTriggerForTest == "host_said"
                    && AIPlanner.Cur.LightweightWake.DirectChatSeq > 0
                    && !AIPlanner.Cur.LightweightWake.DirectChatWakeQueued;
                Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@Gemini 기지야!", order: "answered"));
                AIPlanner.TickPending(w, peerEnt, 10.5f);
                caseDPendingHostHop = seqRecorded && AIPlanner.Cur.Delivery?.Trigger == "host_said"
                    && AIPlanner.Cur.Delivery?.IsDirectChatWakeOrigin == true;
                AIPlanner.FinishAnswerForTest(w, peerEnt, 10.6f);
            }
            caseDPendingHostHop &= AIPlanner.PendingTriggerForTest == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;

            // E) Held chat_wake discarded on combat before actual HTTP dispatch spends 0 cooldown.
            Setup(out spk, out peer, out third);
            spkEnt = AIPlayerSpikeMod.ServerPlayerOf(spk);
            peerEnt = AIPlayerSpikeMod.ServerPlayerOf(peer);
            var writer = ReportSendGuardTests.StartBlockedWriter(out var gate, out var tmpDir);
            bool caseEHeldNoCooldown = false;
            try
            {
                Time.realtimeSinceStartup = 10f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 1, AIBrain.GoalRevision, say: "@ChatGPT 잠깐"));
                AIPlanner.ReportForTest(w, spkEnt, "periodic");
                AIPlanner.FinishAnswerForTest(w, spkEnt, 10.1f);
                using (AIAgent.Enter(peer))
                {
                    AIRecords.Writer = writer;
                    Time.realtimeSinceStartup = 10.5f; Time.frameCount++;
                    int sendsBefore = UnityWebRequest.SendCalls;
                    AIPlanner.TickPending(w, peerEnt, 10.5f);
                    bool heldNotConsumed = AIPlanner.Cur.Delivery?.Held == true && !AIPlanner.Cur.LightweightWake.DirectChatConsumed;
                    AIBrain.SetInCombatForTest(true);
                    gate.Set();
                    writer.Flush(2000);
                    Time.realtimeSinceStartup = 10.6f; Time.frameCount++;
                    AIPlanner.TickHeldBranchForTest(10.6f);
                    caseEHeldNoCooldown = heldNotConsumed && UnityWebRequest.SendCalls == sendsBefore
                        && AIPlanner.Cur.Delivery == null && AIPlanner.Cur.LightweightWake.DirectChatSeq == 0;
                    AIBrain.SetInCombatForTest(false);
                    AIRecords.Writer = AIRecordWriter.Inline;
                }
                // Within 25s cooldown window, fresh @ChatGPT wakes immediately because held discard spent 0 cooldown!
                Time.realtimeSinceStartup = 12f; Time.frameCount++;
                TestExecInputs.QueueJson(TestExecInputs.AnswerJson("hold", 2, AIBrain.GoalRevision, say: "@ChatGPT 전투 끝났어?"));
                AIPlanner.ReportForTest(w, spkEnt, "periodic");
                AIPlanner.FinishAnswerForTest(w, spkEnt, 12.1f);
                using (AIAgent.Enter(peer))
                    caseEHeldNoCooldown &= AIPlanner.PendingTriggerForTest == AIPlanner.ChatWakeTrigger;
            }
            finally
            {
                ReportSendGuardTests.StopWriter(writer, gate, tmpDir);
            }

            // F) 3-member active escort OnCoopDown(partner) includes requester + other partner in activeCoopPeers; help keeps requester only.
            Setup(out spk, out peer, out third);
            var board = AIPlanner.CoopBoardForTests;
            HashSet<string> escPeers = null, helpPeers = null;
            string escId = board.TryApply(spk.Id, spk.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Escort, What = "보스 동행", Need = 2 }, Online3(), 1f).RequestId;
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escId }, Online3(), 2f);
            board.TryApply(third.Id, third.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escId }, Online3(), 2.5f);
            AIPlanner.TestOnBossDownPeers = (downId, peers) => escPeers = peers;
            AIPlanner.OnCoopDown(peer.Id, 5f);
            board.Clear();
            string helpId = board.TryApply(spk.Id, spk.Name, new CoopOpRequest { Op = CoopOpKind.Open, Kind = CoopKind.Help, What = "도움", Need = 2 }, Online3(), 6f).RequestId;
            board.TryApply(peer.Id, peer.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = helpId }, Online3(), 7f);
            board.TryApply(third.Id, third.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = helpId }, Online3(), 7.5f);
            AIPlanner.TestOnBossDownPeers = (downId, peers) => helpPeers = peers;
            AIPlanner.OnCoopDown(peer.Id, 8f);
            bool caseFBossDownPeers = escPeers != null && escPeers.Contains(spk.Id) && escPeers.Contains(third.Id) && !escPeers.Contains(peer.Id)
                && helpPeers != null && helpPeers.Contains(spk.Id) && !helpPeers.Contains(third.Id);

            check(caseANoLoop && caseBRefusedAllHop && caseCBindLimitHop && caseDPendingHostHop && caseEHeldNoCooldown && caseFBossDownPeers,
                $"COOP-EX-10 Gate 2 regressions: noLoop={caseANoLoop} refAll={caseBRefusedAllHop} bindLim={caseCBindLimitHop} pendHost={caseDPendingHostHop} heldNoCd={caseEHeldNoCooldown} bossPeers={caseFBossDownPeers}");
        }
        finally
        {
            AIAgent.All = old;
            Harness.Reset();
        }
    }
}
