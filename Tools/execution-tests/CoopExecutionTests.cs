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
        ScenarioDownActiveEscort(check);
        ScenarioHeldNearDiscarded(check);
        ScenarioEscortGraveLinkSafety(check);
        ScenarioMidJoinOpenedKeptUntilFull(check);
        ScenarioPartnerRevivedAllParticipants(check);
        ScenarioChatWakeAfterRollbackAndReverify(check);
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
                && peerReportJson.Contains("\"trigger\":\"coop_update\"");

            // 2) CN-C1: 3-party active coop -> broadcast notify -> partner cancels (Left, req stays Active with partner2)
            //    -> partner's pending notified is superseded (0 wakes), while partner2's notified stays pending.
            board.TryApply(requester.Id, requester.Name, new CoopOpRequest
            {
                Op = CoopOpKind.Notify, RequestId = id, Note = "모두 북쪽으로"
            }, Online3(), 7f);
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
}
