using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Networking;

public static class CoopProgressExecutionTests
{
    public static void Run(Action<bool, string> check)
    {
        var previous = AIAgent.All;
        try
        {
            Harness.Reset();
            var owner = AIAgent.Cur;
            var peer = new AIAgent { Id = "claude", Name = "Claude" };
            var second = new AIAgent { Id = "gpt", Name = "ChatGPT" };
            var other = new AIAgent { Id = "grok", Name = "Grok" };
            AIAgent.All = new[] { owner, peer, second, other };
            var online = new List<CoopMemberInfo>();
            foreach (var agent in AIAgent.All)
            {
                online.Add(new CoopMemberInfo(agent.Id, agent.Name));
                Harness.World.EntityManager.Positions[AIPlayerSpikeMod.ServerPlayerOf(agent)] = default;
                using (AIAgent.Enter(agent)) AIPlanner.Cur.HeldWatch = true;
            }
            Harness.World.EntityManager.Positions[AIPlayerSpikeMod.ServerPlayerOf(peer)] = new float3(3, 0, -4);
            var board = AIPlanner.CoopBoardForTests;
            CoopView View(AIAgent agent)
            {
                using (AIAgent.Enter(agent))
                    return AIPlanner.BuildCoopViews(Harness.World, agent.Id, Time.realtimeSinceStartup)[0];
            }
            string Open(CoopKind kind, string item = "", int need = 1)
            {
                board.Clear();
                return board.TryApply(owner.Id, owner.Name, new CoopOpRequest {
                    Op = CoopOpKind.Open, Kind = kind, What = "협동", Item = item, Need = need
                }, online, 1f).RequestId;
            }
            void Accept(string id, AIAgent agent)
                => board.TryApply(agent.Id, agent.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = id }, online, 2f);

            string escort = Open(CoopKind.Escort, need: 2);
            Accept(escort, peer);
            var firstPartner = View(peer);
            var ownerAfterFirst = View(owner);
            check(firstPartner.State == "active" && firstPartner.Role == "partner"
                && firstPartner.Progress.Count == 2 && firstPartner.Progress[0].MemberId == owner.Id
                && firstPartner.Progress[1].MemberId == peer.Id && ownerAfterFirst.Progress.Count == 2
                && ownerAfterFirst.Progress[0].At == "" && ownerAfterFirst.Progress[0].Dist == null
                && ownerAfterFirst.Progress[1].At == "tile:3,-4" && ownerAfterFirst.Progress[1].Dist == 5,
                "COOP-R4 first escort accept immediately starts active partner with relative at/dist");
            Accept(escort, second);
            var overCap = board.TryApply(other.Id, other.Name, new CoopOpRequest { Op = CoopOpKind.Accept, RequestId = escort }, online, 3f);
            var selected = View(second);
            var excluded = View(other);
            check(!overCap.Ok && selected.Role == "partner" && selected.Progress.Count == 3
                && selected.Progress[0].MemberId == owner.Id
                && selected.Progress[1].MemberId == peer.Id && selected.Progress[1].At == "tile:3,-4" && selected.Progress[1].Dist == 5
                && selected.Progress[2].MemberId == second.Id && selected.Progress[2].At == "" && selected.Progress[2].Dist == null
                && View(owner).Progress.Count == 3
                && excluded.Role == "" && excluded.Progress.Count == 0,
                "COOP-R4 mid-join escort exposes all participant progress rows (self omits at/dist) and rejects over-capacity accept");

            // Escort next steps expose next 2 steps regardless of role or verb (e.g., repair -> goto -> recover_grave)
            using (AIAgent.Enter(peer))
            {
                var plan = AIPlanner.Cur.Plan;
                plan.Set("llm:claude#esc", new[] {
                    new PlanStep("maintain", null, 1, mode: "repair"),
                    new PlanStep("goto", null, 1, "tile:50,-20"),
                    new PlanStep("recover_grave", null, 1, "tile:50,-20"),
                    new PlanStep("home", null, 1)
                });
                AIGoals.Goal = new AIGoal { kind = GoalKind.Maintenance, mode = "repair", source = plan.Source };
                var p = View(owner).Progress[1];
                check(p.Now == "maintain repair" && p.Next.Count == 2
                    && p.Next[0] == "goto tile:50,-20" && p.Next[1] == "recover_grave tile:50,-20" && p.MoreSteps,
                    "COOP-C escort progress exposes next 2 steps neutrally regardless of verb");
                // COOP-C3: held plan also exposes up to 2 upcoming steps instead of contradictory next:[] + more:true
                plan.Hold(null, 3.5f);
                AIGoals.Goal = new AIGoal();
                var heldEsc = View(owner).Progress[1];
                check(heldEsc.Wait == "held" && heldEsc.Blocked
                    && heldEsc.Next != null && heldEsc.Next.Count == 2
                    && heldEsc.Next[0] == "maintain repair" && heldEsc.Next[1] == "goto tile:50,-20" && heldEsc.MoreSteps,
                    "COOP-C3 held escort plan reports actual upcoming steps and remaining more flag");
                plan.Clear();
            }

            string help = Open(CoopKind.Help, "HeartBerry", 2);
            Accept(help, peer);
            using (AIAgent.Enter(peer))
            {
                var plan = AIPlanner.Cur.Plan;
                const string item = "HeartBerry", source = "llm:claude#1";
                var put = new PlanStep("cook", item, 1, mode: "put", second: "Carrock");
                var harvest = new PlanStep("farm", item, 1, mode: "harvest");
                var take = new PlanStep("cook", item, 1, mode: "take");
                var give = new PlanStep("give", item, 1, owner.Name);
                plan.Set(source, new[] { put, harvest, put, take, give });
                AIGoals.Goal = new AIGoal { kind = GoalKind.Cook, item = ObjectID.HeartBerry, mode = "put", source = source };
                var v = View(owner);
                var progress = v.Progress[1];
                check(v.State == "open" && v.Progress.Count == 2
                    && progress.Now == "" && !progress.Blocked
                    && progress.Next.Count == 2 && progress.Next[0] == "farm HeartBerry"
                    && progress.Next[1] == "cook HeartBerry"
                    && progress.MoreSteps && View(second).Progress.Count == 0,
                    "COOP-R4/C7 partially filled help shares relevant harvest/take item steps");
                plan.Advance();
                AIGoals.Goal = new AIGoal { kind = GoalKind.Farm, item = ObjectID.HeartBerry, mode = "harvest", source = source };
                check(View(owner).Progress[1].Now == "farm HeartBerry", "COOP-C7 harvest is item preparation");
                AIGoals.Goal = new AIGoal();
                plan.Hold(null, 4f);
                check(View(owner).Progress[1].Blocked, "COOP-C7 held harvest blocks item preparation");
                plan.Set(source, new[] { put });
                plan.Hold(null, 5f);
                check(!View(owner).Progress[1].Blocked, "COOP-C7 cooking input cannot block help for that ingredient");
                plan.Set(source, new[] { take });
                AIGoals.Goal = new AIGoal { kind = GoalKind.Cook, item = ObjectID.HeartBerry, mode = "take", source = source };
                check(View(owner).Progress[1].Now == "cook HeartBerry", "COOP-C7 cook take shares the output item");
                plan.Clear();
            }
            Accept(help, second);
            check(View(owner).Progress.Count == 3 && View(peer).Progress.Count == 2 && View(other).Progress.Count == 0,
                "COOP-R4 active help separates both partners and observers");
            board.TryApply(owner.Id, owner.Name, new CoopOpRequest { Op = CoopOpKind.Cancel, RequestId = help }, online, 6f);
            check(View(owner).Progress.Count == 0 && View(peer).Progress.Count == 0, "COOP-R4 closed help hides details");

            string work = Open(CoopKind.Help);
            Accept(work, second);
            using (AIAgent.Enter(second))
            {
                var plan = AIPlanner.Cur.Plan;
                plan.Set("llm:gpt#1", new[] { new PlanStep("gather", "Wood", 1),
                    new PlanStep("craft", "Torch", 1), new PlanStep("goto", null, 1, "tile:82,96") });
                AIGoals.Goal = new AIGoal { kind = GoalKind.Gather, item = ObjectID.Wood, source = plan.Source };
                var p = View(owner).Progress[1];
                check(p.Now == "gather Wood" && p.Next.Count == 1 && p.Next[0] == "craft Torch" && p.MoreSteps
                    && View(peer).Progress.Count == 0,
                    "COOP-R4 task help shares just the current and immediate next steps");
            }

            string id = Open(CoopKind.Escort);
            Accept(id, peer);
            FollowBoundary(check, owner, peer);
        }
        finally
        {
            AIAgent.All = previous;
            Harness.Reset();
        }
    }

    private static void FollowBoundary(Action<bool, string> check, AIAgent owner, AIAgent peer)
    {
        var world = Harness.World;
        var player = AIPlayerSpikeMod.ServerPlayerOf(peer);
        world.EntityManager.Positions[AIPlayerSpikeMod.ServerPlayerOf(owner)] = new float3(80, 0, 0);
        world.EntityManager.Positions[player] = default;
        const string source = "llm:gemini#2", tile = "tile:90,0";
        var steps = new List<PlanStep> { new PlanStep("goto", null, 1, tile) };
        AIPlanner.Cur.Plan.Set(source, steps);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Goto, where = tile, source = source };
        CoopProgressView Progress()
            => AIPlanner.BuildCoopViews(world, owner.Id, Time.realtimeSinceStartup)[0].Progress[1];
        void QueueKeep()
            => TestExecInputs.QueueJson(TestExecInputs.AnswerJson("keep", AIPlanner.Cur._reportId + 1, AIBrain.GoalRevision));
        void CheckOwnerNoWake(float now, string label)
        {
            using (AIAgent.Enter(owner))
            {
                AIPlanner.Auto = true;
                var actor = AIPlayerSpikeMod.ServerPlayerOf(owner);
                int sent = UnityWebRequest.SendCalls;
                Time.realtimeSinceStartup = now;
                AIPlanner.TickCoop(world, actor, now);
                AIPlanner.TickPending(world, actor, now);
                var delivery = AIPlanner.Cur.Delivery;
                if (delivery != null) AIPlanner.FinishAnswerForTest(world, actor, now + 0.1f);
                check(UnityWebRequest.SendCalls == sent && delivery == null
                    && AIPlanner.Cur.Delivery == null && !AIPlanner.Pending && !AIPlanner.Cur.CoopAlert.HasPending, label);
            }
        }
        using (AIAgent.Enter(peer))
        {
            AIPlanner.Auto = true;
            void Follow() => AIGoals.SetGoal(world, player, GoalKind.Follow, ObjectID.None, "", 0, "llm:claude#2", owner.Name);
            Follow();
            // Seed owner's baseline so follow-block transitions below are checked for zero auto-wakes.
            using (AIAgent.Enter(owner))
            {
                var actor = AIPlayerSpikeMod.ServerPlayerOf(owner);
                AIPlanner.CoopBoardForTests.DrainReadyAlerts(owner.Id, 10f);
                AIPlanner.TickCoop(world, actor, 5f);
            }
            MoveRunPick Pick(float now, bool near = false)
            {
                Time.realtimeSinceStartup = now;
                var prep = new AIBrain.Preparation
                {
                    Observation = new AIObservation { time = now, health = 100, maxHealth = 100, hunger = 80 },
                    Candidates = new List<AICandidate> { new AICandidate { value = "1", kind = "wait", key = "wait" } },
                    Trigger = "test", GoalRevision = AIBrain.Revision,
                    FollowHost = new AIBrain.FollowHostState { Known = true, Alive = true, IsAi = true, Near = near,
                        Key = "follow:1", Label = owner.Name, X = near ? 2 : 80, Dist = near ? 2 : 80 }
                };
                AIBrain.RunCompletePrepForTest(world, player, now, prep);
                return AIBrain.MoveLastDecisionForTest;
            }
            var first = Pick(10f);
            check(first.Nothing && !Progress().Blocked,
                "COOP-C7 distance and uncommitted no-path candidate do not block follow");
            AIBrain.SetCombatForTest(true);
            AIBrain.RunMoveApplyForTest(world, player, 10.1f);
            AIBrain.SetCombatForTest(false);
            check(!Progress().Blocked, "COOP-C7 combat-discarded follow result stays unpublished");
            QueueKeep();
            Pick(15f);
            AIBrain.RunMoveApplyForTest(world, player, 15.1f);
            var blocked = Progress();
            check(blocked.Now == "follow Gemini" && blocked.Blocked && blocked.Wait == "blocked",
                "COOP-C7 applied no-path publishes blocked state on progress");
            CheckOwnerNoWake(15.2f, "COOP-C7 blocked follow does not auto-wake requester");
            AIPlanner.FinishAnswerForTest(world, player, 16f);
            int oldRev = AIBrain.GoalRevision;
            Time.realtimeSinceStartup = 17.2f;
            TestExecInputs.QueueJson(TestExecInputs.AnswerJson("set", AIPlanner.Cur._reportId + 1, oldRev,
                extraFields: "\"plan\":[{\"do\":\"follow\",\"where\":\"Gemini\"}]"));
            AIPlanner.ReportForTest(world, player, "periodic");
            AIPlanner.FinishAnswerForTest(world, player, 17.4f);
            var pending = Progress();
            check(AIBrain.GoalRevision > oldRev && AIPlanner.Cur.LastDecision?.Decision == "set"
                && pending.Now == "follow Gemini" && !pending.Blocked && pending.Wait != "blocked",
                "COOP-F3 reapplying the same follow hides the previous block before the first decision");
            CheckOwnerNoWake(18f, "COOP-F3 no requester wake before the new decision");
            AIPlanner.TickCoop(world, player, 18f);
            var again = Pick(18.5f);
            if (again.Replan) QueueKeep();
            AIBrain.RunMoveApplyForTest(world, player, 18.6f);
            check(Progress().Blocked, "COOP-F3 same path is blocked again after decision");
            if (AIPlanner.Cur.Delivery != null) AIPlanner.FinishAnswerForTest(world, player, 18.8f);
            CheckOwnerNoWake(19f, "COOP-F3 same block after set sends zero extra requester reports");
            Pick(20f, true);
            check(Progress().Blocked, "COOP-C7 pending recovery does not clear the applied failure");
            AIBrain.RunMoveApplyForTest(world, player, 20.1f);
            check(!Progress().Blocked, "COOP-C7 applied recovery clears follow failure");
            CheckOwnerNoWake(21f, "COOP-F3 actual recovery clears the previous occurrence silently");
            if (Pick(25f).Replan) QueueKeep();
            AIBrain.RunMoveApplyForTest(world, player, 25.1f);
            bool blockedAgain = Progress().Blocked;
            if (AIPlanner.Cur.Delivery != null) AIPlanner.FinishAnswerForTest(world, player, 25.2f);
            CheckOwnerNoWake(26f, "COOP-F3 blocking after actual recovery sends zero auto requester reports");
            CheckOwnerNoWake(27f, "COOP-F3 sustained second block is not auto-reported");
            Follow();
            check(blockedAgain && !Progress().Blocked, "COOP-C7 replacement goal does not inherit the prior block");
        }
    }
}
