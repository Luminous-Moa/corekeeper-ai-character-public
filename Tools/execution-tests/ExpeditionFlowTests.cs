using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public sealed class LazyLeaf { public AICandidate C; }
public static class ExpeditionFlowTests
{
    // an observed resource as the upper report reads it (AIExpedition.PeekUpperObs)
    static bool SeenNear(string item, int x, int y)
    {
        foreach (var e in AIExpedition.PeekUpperObs(new HashSet<string>(StringComparer.Ordinal), null).Near) if (e.Item == item && e.X == x && e.Y == y) return true;
        return false;
    }
    // a visible group's selection with its member targets
    static AIGatherSelection GroupOf(ObjectID item, params int2[] tiles)
    {
        var members = new AIGatherTarget[tiles.Length];
        for (int k = 0; k < tiles.Length; k++) members[k] = new AIGatherTarget { Kind = "mine", Item = item, Tile = tiles[k] };
        return new AIGatherSelection { Targets = members };
    }

    public static void Run(Action<bool, string> check)
    {
        Harness.Reset(); var w = Harness.World; var p = Harness.Player;
        AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 갑옷 만들어줘", State = "따름", Source = "llm:gemini#1" }, null);
        AIPlanner.Cur.Plan.Set("llm:gemini#1", new List<PlanStep> { new PlanStep("gather", "CopperOre", 200), new PlanStep("home", null, 1), new PlanStep("store", "CopperOre", 200), new PlanStep("craft", "CopperBreastArmor", 1) });
        // this flow deposits before it chooses the finish, so the step counts what it gained (more); the default (total, the bag
        // now) is checked after it
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",200,"llm:gemini#1",null,-1,-1,countIs:"more");
        var original = AIGoals.Goal;
        AIBody.Bag[ObjectID.CopperOre] = 0; AIBody.Bag[ObjectID.Wood] = 0;
        var mine = new AICandidate { kind = "gather_group", key = "ore-patch", itemId = ObjectID.CopperOre, progress = true, gather = new AIGatherSelection() };
        var wood = new AICandidate { kind = "mine", key = "wood-patch", itemId = ObjectID.Wood };
        var o = new AIObservation();
        var choices = AIExpedition.Compose(w,p,o,new List<AICandidate> { mine, wood });
        AIBrain.ApplyCandidate(mine,0); var mainSkill = AIBody.Current;
        // the direct surface: the goal group stays, the side wall leaves the surface (its sighting stays an observed fact); no list entry
        check(choices.Count == 1 && choices.Contains(mine) && !choices.Contains(wood) && !choices.Exists(c => c.kind == "expedition_nav")
            && SeenNear("Wood", wood.tile.x, wood.tile.y) && AIBody.Current == mainSkill && ReferenceEquals(original,AIGoals.Goal),
            "the direct surface keeps the goal group and leaves the side resource out without a list entry; its sighting stays observed; body and goal stay");
        var repeat = AIExpedition.Compose(w,p,o,new List<AICandidate> { mine, wood });
        check(repeat.Count == 1 && repeat.Contains(mine) && AIBody.Current == mainSkill && AIPlanner.Replans == 0,
            "the same build again offers the same surface and changes nothing (no repeated selection, no report)");
        AIBody.Bag[ObjectID.CopperOre] = 120; AIExpedition.Observe(w,p);
        AIBrain.ApplyCandidate(wood,4); Time.realtimeSinceStartup = 6;
        AIBody.Bag[ObjectID.Wood] = 2; AIExpedition.Observe(w,p);
        choices = AIExpedition.Compose(w,p,o,new List<AICandidate> { mine, wood });
        var resume = choices.Find(c => c.kind == "expedition_resume");
        check(resume?.resume == mine && ReferenceEquals(original,AIGoals.Goal), "side work retains original fixed candidate and goal for resume");
        AIBrain.ApplyCandidate(resume,7);
        check(AIBody.Current.Key == mine.key && AIExpedition.Gathered(original,120) == 120, "actual Apply resumes main work with preserved accumulated receipt");
        // (2026-11-08: reaching the count is completed by the program in AIGoals.CheckDone — GoalCompletionTests; this flow
        // keeps the goal to check the leaving reports, so CheckDone is not run here)
        AIBody.Bag[ObjectID.CopperOre] = 220; AIExpedition.Observe(w,p);
        check(AIExpedition.Gathered(original,220) >= 200 && AIBody.Current.Status == SkillStatus.Running, "200+ actual acquisition is recorded by the expedition ledger without a return");
        var returnWalk = new AICandidate { kind = "retreat", key = "return", tile = new int2(40,0) };
        AIExpedition.Compose(w,p,o,new List<AICandidate> { mine, wood }); AIBrain.ApplyCandidate(returnWalk,9);
        check(AIPlanner.Replans == 1 && AIBody.Current.Key == "return", "leaving unreviewed opportunity reports while selected movement continues");
        AIBrain.ApplyCandidate(wood,10); AIBrain.ApplyCandidate(returnWalk,11);
        check(AIPlanner.Replans == 1 && !AIPlanner.Pending, "identical leaving opportunity does not enqueue duplicate replan");
        AIExpedition.Sent(1); AIExpedition.Accepted(1);
        AIBrain.ApplyCandidate(wood,12); AIBrain.ApplyCandidate(returnWalk,13);
        check(AIPlanner.Replans == 1 && !AIPlanner.Pending, "accepted report marks reported opportunity facts reviewed");
        var fresh = new AICandidate {kind="pickup",key="new-opportunity",itemId=ObjectID.TinOre,itemCount=2};
        AIExpedition.Compose(w,p,o,new List<AICandidate>{fresh}); AIBrain.ApplyCandidate(returnWalk,13.5f);
        check(AIPlanner.Pending && AIPlanner.Replans==1 && AIBody.Current.Key=="return", "new observed opportunity queues followup while first report and body remain in flight");
        AIPlanner.CompleteTransport(); AIPlanner.TickPending(w,p,14);
        using (var sent=System.Text.Json.JsonDocument.Parse(AIPlanner.LastRequestBody))
        {
            var report=sent.RootElement.GetProperty("report");
            var work=TestExecInputs.WorkOf(report);
            var evTexts=TestExecInputs.TimelineEventTexts(report);
            bool hasTinPickup = false;
            foreach (var nearEl in work.GetProperty("expedition").GetProperty("near").EnumerateArray())
                if ((nearEl.GetString() ?? "").Contains("TinOre(바닥)")) hasTinPickup = true;
            check(AIPlanner.Replans==2 && !AIPlanner.Pending && evTexts.Count>0
                && evTexts[0].Contains("TinOre@")
                && hasTinPickup,
                "production AddEvent pending dispatch Report serialization retain the new fact and structured state.work.expedition in 4-zone HTTP payload");
        }
        AIBody.Bag[ObjectID.CopperOre] = 0; AIExpedition.Observe(w,p);
        check(AIExpedition.Gathered(original,0) == 220, "deposit does not erase accumulated gathering progress");
        check(AIExpedition.Report().Contains("home") && AIExpedition.Report().Contains("CopperBreastArmor") && AIPlanner.Orders.Latest.Open, "report carries return storage crafting plan while original request remains open");
        AIGoals.CheckDone(w, p, 14);
        check(!AIGoals.Goal.IsReal && AIPlanner.Orders.Latest.Open, "program step completion does not complete original request");
        AIPlanner.TickNextStep(w,p,15);
        check(AIGoals.Goal.kind == GoalKind.Home && AIPlanner.Cur.Plan.Rest()[0].Do == "store", "production finish callback and next-tick scheduler consume home goal");
        AIGoalFeatures.Done = true;
        AIGoals.CheckDone(w, p, 16); AIPlanner.TickNextStep(w,p,17);
        check(AIGoals.Goal.kind == GoalKind.Store && AIPlanner.Orders.Latest.Open, "production home completion starts storage without completing original request");
        AIInventory.Observed = true;
        AIGoals.CheckDone(w, p, 18); AIPlanner.TickNextStep(w,p,19);
        check(AIGoals.Goal.kind == GoalKind.Craft && AIGoals.Goal.item == ObjectID.CopperBreastArmor, "production storage completion consumes the planned crafting goal");
        // the same scene with the upper step's default count (total): after the deposit the bag holds none, the step stays
        Harness.Reset();
        AIPlanner.Orders.Add(new HostOrder { Id = 1, Text = "구리 갑옷 만들어줘", State = "따름", Source = "llm:gemini#1" }, null);
        AIPlanner.Cur.Plan.Set("llm:gemini#1", new List<PlanStep> { new PlanStep("gather", "CopperOre", 200), new PlanStep("home", null, 1) });
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",200,"llm:gemini#1");
        var totalStep = AIGoals.Goal;
        AIExpedition.Compose(w,p,o,new List<AICandidate>{mine}); AIBrain.ApplyCandidate(mine,0);
        AIBody.Bag[ObjectID.CopperOre] = 0; AIExpedition.Observe(w,p);
        AIBody.Bag[ObjectID.CopperOre] = 220; AIExpedition.Observe(w,p);
        AIBody.Bag[ObjectID.CopperOre] = 0; AIExpedition.Observe(w,p);
        AIGoals.CheckDone(w, p, 1); AIPlanner.TickNextStep(w,p,2);
        check(ReferenceEquals(totalStep, AIGoals.Goal) && AIGoals.Goal.IsReal && !AIGoals.CompletionObserved && AIPlanner.Cur.Plan.Index == 0 && AIPlanner.Orders.Latest.Open,
            "a total step with the bag emptied by a deposit does not complete: the goal and the plan stay");
        Harness.Reset();
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",50,"llm:gemini#2","tile:20,30");
        AIExpedition.Compose(w,p,o,new List<AICandidate>{mine}); AIBrain.ApplyCandidate(mine,0);
        AIBody.Bag[ObjectID.CopperOre] = 20; AIExpedition.Observe(w,p);
        AIPlanner.Cur.Plan.Set("llm:gemini#3",new List<PlanStep> {new PlanStep("home",null,1),new PlanStep("store","CopperOre",20),new PlanStep("gather","CopperOre",30,"tile:20,30")});
        AIGoals.SetGoal(w,p,GoalKind.Home,ObjectID.None,"",1,"llm:gemini#3");
        var interrupted = AIExpedition.Report();
        // the step before is said as "합계 기준: 확보 20/50" (the count of the report's step)
        check(interrupted.Contains("50개 모으기 합계 기준: 확보 20/50") && interrupted.Contains("tile:20,30"), "early return retains original goal acquired shortage and work location");
        AIGoalFeatures.Done = true;
        AIGoals.CheckDone(w, p, 2); AIPlanner.TickNextStep(w,p,3);
        AIBody.Bag[ObjectID.CopperOre] = 0; AIExpedition.Observe(w,p);
        AIInventory.Observed = true;
        AIGoals.CheckDone(w, p, 4); AIPlanner.TickNextStep(w,p,5);
        check(AIGoals.Goal.kind == GoalKind.Gather && AIGoals.Goal.count == 30 && AIGoals.Goal.where == "tile:20,30" && AIExpedition.Report().Contains("합계 기준: 확보 20/50"), "upper planned remainder is consumed after return storage with prior acquisition and location preserved");
        Harness.Reset(); AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",10,"llm:gemini#2");
        AIExpedition.Compose(w,p,o,new List<AICandidate>());
        var exhausted = new GoalBuildFacts { GatherFacts = "관측한 광맥 고갈", BlockedTargets = new List<string> { "알려진 경로 없음" } };
        int observed = AIBrain.RetainedExecutionRevision;
        AIGoals.CheckAfterBuild(w,p,1,exhausted);
        AIGoals.CheckAfterBuild(w,p,2,exhausted);
        check(AIBrain.RetainedExecutionRevision == observed + 1 && AIPlanner.Replans == 0 && AIGoals.Goal.IsReal,
            "exhaustion updates the observation once and leaves replanning to the gather script");
        bool Crosses(ExpeditionQuery q)
        {
            try { AIExpedition.Compose(w,p,o,new List<AICandidate> { mine }, q); return false; }
            catch (InvalidOperationException) { return true; }
        }
        var me = AIAgent.Cur;
        var built = AIExpedition.BeginBuild();
        check(built.Owner == me.Id && built.World == AIPlayerSpikeMod.WorldId && built.GoalRevision == AIGoals.GoalRevision && !Crosses(built),
            "a build's catalog is its owner's, world's and goal revision's");
        AIAgent.Cur = new AIAgent { Id = "other" };
        check(Crosses(built), "a build's catalog cannot cross character ownership");
        AIAgent.Cur = me; AIPlayerSpikeMod.WorldId = "other-world";
        check(Crosses(built), "a build's catalog cannot cross worlds");
        AIPlayerSpikeMod.WorldId = "test";
        var beforeGoal = AIExpedition.BeginBuild();
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",11,"llm:gemini#2");
        check(Crosses(beforeGoal), "a build's catalog cannot cross a goal change");
        Harness.Reset();
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",10,"llm:gemini#4");
        AIExpedition.Compose(w,p,o,new List<AICandidate>{mine}); AIBrain.ApplyCandidate(mine,0);
        AIGathering.LimitBlock = "명시 상한에 비해 다음 채집 최대 산출량 미확인";
        AIExpedition.EnforceExplicitLimit(w,p,1);
        check(AIBody.Current != null, "ordinary target quantity never activates explicit-limit body guard");
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",10,"llm:gemini#5",null,-1,-1,null,null,10);
        AIExpedition.EnforceExplicitLimit(w,p,2);
        check(AIBody.Current == null && AIGoals.Goal.IsReal && AIBrain.RetainedExecutionRevision > 0, "new explicit upper condition stops further gathering input and wakes local judgment without completing goal");
        choices = AIExpedition.Compose(w,p,o,new List<AICandidate>{mine});
        check(!choices.Exists(c=>c.kind=="gather_group") && AIActions.Stale(w,p,mine)!=null, "explicitly unexecutable collection is excluded and in-flight selection rechecked");
        Harness.Reset();
        var order=new HostOrder {Id=7,Text="구리는 최대10개만 가져와",State="따름",Source="old-source"};
        AIPlanner.Orders.Add(order,null);
        var boundedPlan=new List<PlanStep> {new PlanStep("home",null,1),new PlanStep("gather","CopperOre",10,null,-1,-1,null,null,10)};
        AIPlanner.ApplyPlanForTest(w,p,0,boundedPlan,new List<HostOrder>{order},"bounded-plan");
        check(AIGoals.Goal.kind==GoalKind.Home && boundedPlan[1].MaxOrder==7 && AIExpedition.ActiveLimits().Count==1,
            "production plan bind resolves single original owner and registers future gather condition during preceding home stage");
        AIGoalFeatures.Done = true;
        AIGoals.CheckDone(w, p, 1); AIPlanner.TickNextStep(w,p,2);
        AIExpedition.Compose(w,p,o,new List<AICandidate>{mine}); AIBrain.ApplyCandidate(mine,3);
        AIBody.Bag[ObjectID.CopperOre]=5; AIExpedition.Observe(w,p);
        check(AIExpedition.ActiveLimits()[0].Acquired==5 && AIExpedition.ActiveLimits()[0].OrderId==7,"actual receipt is accumulated by original owner and item");
        AIGoals.SetGoal(w,p,GoalKind.Home,ObjectID.None,"",1,"bounded-plan");
        AIBrain.ApplyCandidate(new AICandidate{kind="stop_action"},4);
        AIBody.Bag[ObjectID.CopperOre]=0; AIExpedition.Observe(w,p);
        check(AIExpedition.ActiveLimits().Count==1 && AIExpedition.ActiveLimits()[0].Acquired==5 && AIExpedition.Report().Contains("원부탁#7 CopperOre 최대 10 / 실제확보 5"),
            "home and deposit preserve the original user condition and observed acquisition in report");
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",20,"bounded-plan");
        check(AIExpedition.ActiveLimits()[0].Maximum==10,"new upper target without max field does not erase original user maximum");
        var oldGoal=AIGoals.Goal;
        AIPlanner.ApplyPlanForTest(w,p,5,new List<PlanStep>{new PlanStep("gather","CopperOre",11,null,-1,-1,null,null,11,7)},new List<HostOrder>{order},"illegal-change");
        check(ReferenceEquals(oldGoal,AIGoals.Goal) && AIPlanner.Pending && AIExpedition.ActiveLimits()[0].Maximum==10,
            "production accepted-plan path rejects silent original-condition change and queues report without replacing goal");
        var other=new HostOrder {Id=8,Text="다른 물건 작업",State="따름",Source="other-plan"}; AIPlanner.Orders.Add(other,null);
        var ambiguous=new List<PlanStep>{new PlanStep("gather","CopperOre",10,null,-1,-1,null,null,10)};
        AIPlanner.ApplyPlanForTest(w,p,6,ambiguous,new List<HostOrder>{order,other},"ambiguous-plan");
        check(ReferenceEquals(oldGoal,AIGoals.Goal) && ambiguous[0].MaxOrder<0,"multiple original requests require explicit condition owner and cannot become unlimited execution");
        {
            var rAmb = AIExpedition.BindPlanLimits(
                new List<PlanStep>
                {
                    new PlanStep("gather", "TinOre", 5, null, -1, -1, null, null, 5, 7),
                    new PlanStep("gather", "CopperOre", 10, null, -1, -1, null, null, 10)
                },
                new List<HostOrder> { order, other });
            var rUnk = AIExpedition.BindPlanLimits(
                new List<PlanStep>
                {
                    new PlanStep("gather", "TinOre", 5, null, -1, -1, null, null, 5, 7),
                    new PlanStep("gather", "NoSuchOre", 6, null, -1, -1, null, null, 6, 7)
                },
                new List<HostOrder> { order });
            var rChg = AIExpedition.BindPlanLimits(
                new List<PlanStep>
                {
                    new PlanStep("gather", "TinOre", 5, null, -1, -1, null, null, 5, 7),
                    new PlanStep("gather", "CopperOre", 12, null, -1, -1, null, null, 12, 7)
                },
                new List<HostOrder> { order });
            bool noPartialAdditions = AIExpedition.ActiveLimits().Count == 1 && AIExpedition.ActiveLimits()[0].Item == "CopperOre" && AIExpedition.ActiveLimits()[0].Maximum == 10;
            var okStep = new PlanStep("gather", "CopperOre", 10, null, -1, -1, null, null, 10, 7) { CountIs = "have" };
            var rOk = AIExpedition.BindPlanLimits(new List<PlanStep> { okStep }, new List<HostOrder> { order, other });
            check(rAmb != null && rAmb.Kind == PlanLimitRejectKind.AmbiguousOwner
                && rUnk != null && rUnk.Kind == PlanLimitRejectKind.UnknownItem && rUnk.Item == "NoSuchOre"
                && rChg != null && rChg.Kind == PlanLimitRejectKind.MaxChanged && rChg.OrderId == 7 && rChg.ExistingMax == 10
                && noPartialAdditions && rOk == null && okStep.MaxOrder == 7 && okStep.CountIs == "have",
                "9b-A09: BindPlanLimits returns structured rejection for all 3 causes without committing partial additions and mutates MaxOrder in place on success");
        }
        check(AIExpedition.BindPlanLimits(new List<PlanStep>{new PlanStep("gather","CopperOre",10,null,-1,-1,null,null,10,7)},new List<HostOrder>{order,other})==null,
            "explicit max_order identifies the correct request among multiple carried requests");
        AIGoals.SetGoal(w,p,GoalKind.Gather,ObjectID.CopperOre,"구리",10,"other-plan");
        check(AIExpedition.ActiveLimits().Count==0,"unrelated original request does not inherit another request maximum");
        AIExpedition.Compose(w,p,o,new List<AICandidate>{mine}); AIBrain.ApplyCandidate(mine,7);
        AIBody.Bag[ObjectID.CopperOre]=4; AIExpedition.Observe(w,p); AIBrain.ApplyCandidate(new AICandidate{kind="stop_action"},8);
        order.Source="resumed-plan"; AIGoals.SetGoal(w,p,GoalKind.Home,ObjectID.None,"",1,"resumed-plan");
        check(AIExpedition.ActiveLimits()[0].Acquired==5,"replanning source change resumes original condition without counting separate request receipt");
        order.State="미룸"; order.Source=null;
        AIGoals.SetGoal(w,p,GoalKind.Home,ObjectID.None,"",1,"other-plan");
        check(AIExpedition.ActiveLimits().Count==0,"put-off request condition is retained but not imposed on another request");
        order.State="따름";order.Source="resumed-again";
        AIGoals.SetGoal(w,p,GoalKind.Home,ObjectID.None,"",1,"resumed-again");
        check(AIExpedition.ActiveLimits().Count==1 && AIExpedition.ActiveLimits()[0].Acquired==5,"resuming original put-off request restores its condition and progress");
        order.State="끝남";order.Source=null;
        check(AIExpedition.ActiveLimits().Count==0,"completed original request releases its quantity condition");
        BrowseTests(check);
    }

    private static void BrowseTests(Action<bool, string> check)
    {
        var recorded = new List<AICandidate>();
        var assembly = typeof(ExpeditionFlowTests).Assembly;
        string resource = Array.Find(assembly.GetManifestResourceNames(), n => n.EndsWith("expedition-258.json", StringComparison.Ordinal));
        using (var stream = assembly.GetManifestResourceStream(resource))
        using (var json = System.Text.Json.JsonDocument.Parse(stream))
            foreach (var entry in json.RootElement.EnumerateArray())
            {
                var candidate = new AICandidate { kind = entry.GetProperty("kind").GetString(), key = entry.GetProperty("key").GetString() };
                if (candidate.kind == "mine" || candidate.kind == "dig")
                {
                    var coordinates = candidate.key.Substring(candidate.key.IndexOf(':') + 1).Split(',');
                    candidate.tile = new int2(int.Parse(coordinates[0]), int.Parse(coordinates[1]));
                }
                recorded.Add(candidate);
            }
        check(recorded.Count == 258, "recorded live request fixture preserves all 258 original kind/key identities");
        check(recorded.FindAll(c => c.kind == "expedition_nav").Count == 1 && recorded.FindAll(c => c.kind == "inventory_menu").Count == 1,
            "the fixture keeps its original page-token rows (left out below, never turned into candidates)");
        foreach (int count in new[] { 208, 452, 7526 })
        {
            Harness.Reset(); var world = Harness.World; var player = Harness.Player; var observation = new AIObservation();
            AIGoals.SetGoal(world, player, GoalKind.Gather, ObjectID.CopperOre, "구리", 200, "browse-test");
            var leaves = count == 208 ? recorded.FindAll(c => c.kind == "mine" || c.kind == "dig") : new List<AICandidate>();
            if (count != 208)
                for (int i = 0; i < count; i++)
                    leaves.Add(new AICandidate { kind = "dig", key = "dig:" + i + "," + (-i), tile = new int2(i, -i) });
            var direct = recorded.FindAll(c => c.kind != "mine" && c.kind != "dig" && c.kind != "expedition_nav" && c.kind != "inventory_menu");
            var known = new AICandidate { kind = "dig", key = "known-home", progress = true };
            var urgent = new AICandidate { kind = "doorclose", key = "urgent-door" };
            var current = new AICandidate { kind = "continue", key = "continue-work" };
            direct.Add(known); direct.Add(urgent); direct.Add(current);
            // a concrete world row registered in the catalog: it leaves the direct surface (an observed target, not a choice)
            var worldRow = new AICandidate { kind = "dig", key = "world-dig", tile = new int2(-500, -500) };
            var chosen = new AICandidate { kind = "gather_group", key = "active-patch", itemId = ObjectID.CopperOre, gather = new AIGatherSelection(), progress = true };
            AIBrain.ApplyCandidate(chosen, 0); var skill = AIBody.Current; var goal = AIGoals.Goal;
            var planned = new HashSet<string>(StringComparer.Ordinal);
            ExpeditionQuery query = null;
            List<AICandidate> Build()
            {
                query = AIExpedition.BeginBuild();
                // 재실기 확인 G1: catalog targets are deferred routes in production (a concrete candidate is in the list from the start)
                foreach (var leaf in leaves) query.Add(leaf.key, "gather", "CopperOre", leaf.tile.x, leaf.tile.y, AIExpedition.TargetLabelOf(leaf), new LazyLeaf { C = leaf });
                query.Add(worldRow.key, "travel", "dig", worldRow.tile.x, worldRow.tile.y, AIExpedition.TargetLabelOf(worldRow), worldRow);
                query.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
                var actual = new List<AICandidate>(direct) { worldRow };
                return AIExpedition.Compose(world, player, observation, actual, query);
            }
            var result = Build();
            var keys = new HashSet<string>(StringComparer.Ordinal); foreach (var t in query.Targets) keys.Add(t.Key);
            var leafKeys = leaves.ConvertAll(c => c.key); leafKeys.Add(worldRow.key);
            check(keys.SetEquals(leafKeys) && query.Count == keys.Count, count + " catalog registers every observed target key once");
            var cells = new HashSet<string>(StringComparer.Ordinal); foreach (var l in leaves) cells.Add("CopperOre@" + l.tile.x + "," + l.tile.y);
            var near = AIExpedition.PeekUpperObs(new HashSet<string>(StringComparer.Ordinal) { "CopperOre" }, null).Near;
            var nearCells = new HashSet<string>(StringComparer.Ordinal);
            bool priority = true; foreach (var e in near) { nearCells.Add(e.Item + "@" + e.X + "," + e.Y); priority &= e.IsPriority; }
            check(nearCells.SetEquals(cells) && near.Count == cells.Count && priority, count + " every observed gather target is one near observation (the goal item: priority), read by PeekUpperObs");
            bool directKept = true; foreach (var entry in direct) directKept &= result.Contains(entry);
            check(directKept && !result.Contains(worldRow) && !result.Exists(c => leaves.Contains(c)) && result.Count == direct.Count && !result.Exists(c => c.kind == "expedition_nav"),
                count + " direct groups/current/known destination/urgent choices kept; the registered world row and the catalog leaves are not choices; no list entry");
            check(AIBody.Current == skill && ReferenceEquals(goal, AIGoals.Goal), count + " the build keeps the running body and the original goal");
            // the goal ways the build plans (production: the nearest GoalRoutePlans not excluded nor planned a moment ago) — only those get a
            // route result; found dead they leave the next build's goal ways, the others are untouched and planned next
            List<ExpeditionTarget> Nearest()
            {
                var l = new List<ExpeditionTarget>();
                foreach (var t in query.Targets) if (query.GoalItemOf(t) != null && !query.IsExcluded(t.Key) && !AIExpedition.PlanCached(t.Key)) l.Add(t);
                l.Sort((x, y) => ((long)x.X * x.X + (long)x.Y * x.Y).CompareTo((long)y.X * y.X + (long)y.Y * y.Y));
                return l.GetRange(0, Math.Min(4, l.Count));
            }
            int offerable0 = query.OfferableCount;
            var pick = Nearest();
            foreach (var t in pick) { AIExpedition.RouteResult(t.Key, WayPlanSays.None, "가는 길 없음", t.X, t.Y, t.Description, 0); planned.Add(t.Key); }
            bool othersUnplanned = true; foreach (var t in query.Targets) if (!planned.Contains(t.Key)) othersUnplanned &= !AIExpedition.PlanCached(t.Key);
            Build();
            bool deadOut = true; foreach (var k in planned) deadOut &= query.IsExcluded(k);
            var next = Nearest();
            check(pick.Count == Math.Min(4, cells.Count) && othersUnplanned && deadOut && query.OfferableCount == offerable0 - planned.Count && !next.Exists(t => planned.Contains(t.Key)) && next.Count == Math.Min(4, cells.Count - planned.Count),
                count + " only the chosen goal ways are planned; the dead ones leave the next build and the next nearest are planned instead (" + planned.Count + " planned, " + query.OfferableCount + " offerable)");
            // the resume target: the main work a side work suspended, stale once another main work replaces it
            var side = new AICandidate { kind = "mine", key = "side-wall", itemId = ObjectID.Wood, tile = new int2(3, 3) };
            AIBrain.ApplyCandidate(side, 2);
            var resume = Build().Find(c => c.kind == "expedition_resume");
            var other = new AICandidate { kind = "gather_group", key = "other-patch", itemId = ObjectID.CopperOre, gather = new AIGatherSelection(), progress = true };
            AIBrain.ApplyCandidate(other, 3);
            check(resume != null && ReferenceEquals(resume.resume, chosen) && AIActions.Stale(world, player, resume) == "재개할 원작업이 바뀜" && ReferenceEquals(goal, AIGoals.Goal),
                count + " the resume target is the suspended main work; replacing the main work makes it stale; the goal stays");
        }
        Harness.Reset();
        var w = Harness.World; var p = Harness.Player; var o = new AIObservation();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "catalog-report");
        var pending = AIExpedition.BeginBuild();
        pending.Add("mine:12,13", "gather", "CopperOre", 12, 13, "보이는 구리 관측");
        AIExpedition.Compose(w, p, o, new List<AICandidate>(), pending);
        check(SeenNear("CopperOre", 12, 13), "unprepared catalog resources retain observation facts");
        AIGoals.CheckAfterBuild(w, p, 0, new GoalBuildFacts { GatherFacts = "아직 경로 미평가", InventorySelectionPending = true });
        check(AIPlanner.Replans == 0, "unprepared browser catalog is not reported as proven absence of goal alternatives");
        AIBrain.ApplyCandidate(new AICandidate { kind = "retreat", key = "leave-catalog", tile = new int2(40, 0) }, 1);
        check(AIPlanner.Replans == 1 && SeenNear("CopperOre", 12, 13), "leaving still reports unreviewed observed resources whose routes were deferred");
        // The upper observation keeps every member of a group and the deferred resources.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "prompt-report");
        var catalog = AIExpedition.BeginBuild();
        catalog.Add("mine:30,31", "gather", "CopperOre", 30, 31, "관측한 구리");
        var veinGroup = new AICandidate { kind = "gather_group", key = "gather:mine:1,1|mine:1,2", tile = new int2(1, 1), itemId = ObjectID.CopperOre,
            resources = new[] { "CopperOre@1,1", "CopperOre@1,2" }, gather = GroupOf(ObjectID.CopperOre, new int2(1, 1), new int2(1, 2)) };
        AIExpedition.Compose(w, p, o, new List<AICandidate> { veinGroup }, catalog);
        check(SeenNear("CopperOre", 1, 1) && SeenNear("CopperOre", 1, 2) && SeenNear("CopperOre", 30, 31),
            "the upper observation keeps grouped and deferred resources");
        // 재검수 R6: a choice the bag menu took off the surface is not described as being in the browse catalog
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "prompt-report-menu");
        var visibleVein = new AICandidate { kind = "gather_group", key = "gather:mine:5,5|mine:5,6", tile = new int2(5, 5), itemId = ObjectID.CopperOre,
            resources = new[] { "CopperOre@5,5", "CopperOre@5,6" }, gather = GroupOf(ObjectID.CopperOre, new int2(5, 5), new int2(5, 6)) };
        var noCatalog = AIExpedition.BeginBuild();   // production registers no group in the catalog
        var surface = AIExpedition.Compose(w, p, o, new List<AICandidate> { visibleVein }, noCatalog);
        surface.Remove(visibleVein);   // the open bag menu narrows the same list in place
        AIExpedition.ChoicesSent();
        check(!surface.Contains(visibleVein) && SeenNear("CopperOre", 5, 5) && SeenNear("CopperOre", 5, 6),
            "resources hidden by the bag menu remain in upper observations");
        // Filtering the final choices also leaves the observed resources intact.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "prompt-report-refined");
        var copperVein = new AICandidate { kind = "gather_group", key = "gather:mine:7,7", tile = new int2(7, 7), itemId = ObjectID.CopperOre,
            resources = new[] { "CopperOre@7,7" }, gather = new AIGatherSelection() };
        var dirtGroup = new AICandidate { kind = "gather_group", key = "gather:mine:8,8|mine:8,9", tile = new int2(8, 8), itemId = ObjectID.WallDirtBlock,
            resources = new[] { "WallDirtBlock@8,8", "WallDirtBlock@8,9" }, gather = GroupOf(ObjectID.WallDirtBlock, new int2(8, 8), new int2(8, 9)) };
        var emptyCatalog = AIExpedition.BeginBuild();
        var composed = AIExpedition.Compose(w, p, o, new List<AICandidate> { copperVein, dirtGroup }, emptyCatalog);
        var sent = new List<AICandidate>(composed); sent.Remove(dirtGroup);   // RefineForGoal: 목표와 무관한 채집 gather_group 1
        AIExpedition.ChoicesSent();
        check(sent.Contains(copperVein) && !sent.Contains(dirtGroup) && SeenNear("WallDirtBlock", 8, 8) && SeenNear("WallDirtBlock", 8, 9),
            "refining a group away leaves its resource observation in the upper observation");
        // A visible break target can be recovered from the actual object when its row has no item.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "n13-none");
        AIGathering.BreakObjects[86484] = ObjectID.YellowFirefly;
        var nearFly = new AICandidate { kind = "break", key = "break:95945", entity = new Unity.Entities.Entity { Index = 95945 }, tile = new int2(10, 1), itemId = ObjectID.YellowFirefly };
        var farFly = new AICandidate { kind = "break", key = "break:86484", entity = new Unity.Entities.Entity { Index = 86484 }, tile = new int2(15, 1) };
        var flyCatalog = AIExpedition.BeginBuild();
        AIExpedition.Compose(w, p, o, new List<AICandidate> { nearFly, farFly }, flyCatalog);
        AIExpedition.ChoicesSent();
        check(SeenNear("YellowFirefly", 10, 1) && SeenNear("YellowFirefly", 15, 1),
            "both near and distant breakables reach the upper resource observations");
        AIGathering.BreakObjects.Clear();
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Home, ObjectID.None, "귀환", 1, "collision-test");
        var collision = AIExpedition.BeginBuild();
        collision.Add("dig:1,2", "travel", "dig", 1, 2, "관측한 세계 대상");
        var enemyRoute = new AICandidate { kind = "dig", key = "dig:1,2", entity = new Unity.Entities.Entity { Index = 42 } };
        var lifeRoute = new AICandidate { kind = "dig", key = "dig:1,2", life = new LifeSelection() };
        var homeRoute = new AICandidate { kind = "dig", key = "dig:1,2", progress = true };
        var worldRoute = new AICandidate { kind = "dig", key = "dig:1,2" };
        var collisions = AIExpedition.Compose(w, p, o, new List<AICandidate> { enemyRoute, lifeRoute, homeRoute, worldRoute }, collision);
        check(collisions.Contains(enemyRoute) && collisions.Contains(lifeRoute) && collisions.Contains(homeRoute) && !collisions.Contains(worldRoute),
            "same-key catalog collision preserves entity danger, life-bound execution and explicit home route independently of world leaf folding");
        LeaveReportRelevance(check);
        TravelPacing(check);
        Harness.Reset();
    }

    // 2026-11-08 항목6: while a corridor run moves, relevant sightings call at once; a common kind is offered after its
    // interval and only when seen again; not chosen doubles the interval, chosen restores it. No-goal idle calls only for issues.
    private static void TravelPacing(Action<bool, string> check)
    {
        var pacer = new TravelResourcePacer(); pacer.Sync(1); pacer.Learn("WallDirtBlock"); pacer.Learn("Wood");
        Func<string, string> why = item => item == "CopperOre" ? "계획 품목" : item == "TinOre" ? "광석" : null;
        var dirt = new[] { ("WallDirtBlock", 0, 1) };
        check(pacer.Observe(0, dirt, why).Count == 0 && !pacer.Offerable("WallDirtBlock", 1) && pacer.Observe(29, dirt, why).Count == 0,
            "a common kind is neither a call nor a choice before its first 30 s interval");
        check(pacer.Observe(31, new (string, int, int)[0], why).Count == 0 && pacer.Observe(35, dirt, why).Count == 1 && pacer.Offerable("WallDirtBlock", 35),
            "after the interval the kind calls only when it is seen again, and is then offered");
        check(pacer.Observe(36, dirt, why).Count == 0, "a due kind does not call again before it is answered");
        pacer.Sent(new[] { "WallDirtBlock" }); pacer.Answered(36, "Wood");
        check(pacer.IntervalOf("WallDirtBlock") == 60 && !pacer.Offerable("WallDirtBlock", 37) && pacer.Observe(95, dirt, why).Count == 0 && pacer.Observe(97, dirt, why).Count == 1,
            "offered but not chosen doubles the kind's interval (30 -> 60 s)");
        pacer.Sent(new[] { "WallDirtBlock" }); pacer.Answered(97, "WallDirtBlock");
        check(pacer.IntervalOf("WallDirtBlock") == TravelResourcePacer.FirstInterval, "choosing the kind restores the first interval");
        for (int i = 0; i < 10; i++) { pacer.Observe(1000 + i * 1000, dirt, why); pacer.Sent(new[] { "WallDirtBlock" }); pacer.Answered(1000 + i * 1000, null); }
        check(pacer.IntervalOf("WallDirtBlock") == TravelResourcePacer.MaxInterval, "the interval stops growing at its cap");
        var vein = pacer.Observe(5000, new[] { ("CopperOre", 10, 10), ("CopperOre", 11, 10) }, why);
        check(vein.Count == 1 && vein[0].Contains("CopperOre(계획 품목)"), "a plan item calls at once, one call for one vein");
        check(pacer.Observe(5001, new[] { ("CopperOre", 13, 10) }, why).Count == 0 && pacer.Observe(5002, new[] { ("CopperOre", 40, 10), ("TinOre", 41, 12) }, why).Count == 2,
            "the vein's next tiles do not call again; a separate vein and a valuable kind do");
        check(pacer.Observe(5003, new[] { ("PlayerGrave", 1, 1) }, why).Count == 0, "an object that was never a gather choice never calls");
        pacer.Sync(2); check(pacer.IntervalOf("WallDirtBlock") == TravelResourcePacer.FirstInterval, "a new goal/plan revision restarts every kind");

        // Compose while moving: due/relevant kinds are choices, a common kind in its interval is not.
        Harness.Reset(); var w = Harness.World; var p = Harness.Player; var o = new AIObservation();
        AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "탐험", 1, "pacing-test");
        UnityEngine.Time.realtimeSinceStartup = 100;
        var dirtChoice = new AICandidate { kind = "gather_group", key = "gather:dirt", itemId = ObjectID.WallDirtBlock, gather = new AIGatherSelection() };
        var oreChoice = new AICandidate { kind = "gather_group", key = "gather:ore", itemId = ObjectID.CopperOre, gather = new AIGatherSelection() };
        var turn = new AICandidate { kind = "travel_turn", key = "travel:turn:1:j:(0,1)" };
        var moving = AIExpedition.Compose(w, p, o, new List<AICandidate> { dirtChoice, oreChoice, turn }, null, true);
        check(!moving.Contains(dirtChoice) && moving.Contains(oreChoice) && moving.Contains(turn), "while moving, a common kind in its interval is held back; ore and the branch stay");
        var unknown = new AICandidate { kind = "gather_group", key = "gather:unknown", itemId = ObjectID.None, gather = new AIGatherSelection() };
        check(AIExpedition.Compose(w, p, o, new List<AICandidate> { unknown, turn }, null, true).Contains(unknown), "검수 F2b: a choice without a known item is never held back while moving");
        var halted = AIExpedition.Compose(w, p, o, new List<AICandidate> { dirtChoice, oreChoice, turn }, null, false);
        check(halted.Contains(dirtChoice), "at a halt or outside travel every resource choice is offered as before");
        UnityEngine.Time.realtimeSinceStartup = 140;
        var due = AIExpedition.TravelSightings(140, new[] { ("WallDirtBlock", 1, 1) });
        moving = AIExpedition.Compose(w, p, o, new List<AICandidate> { dirtChoice, turn }, null, true);
        check(due.Count == 1 && moving.Contains(dirtChoice), "a due common kind seen again calls and is offered");

        IdleGate(check);

        // Offline count (one 120 s straight-corridor walk with dirt always in view, never chosen, one plan-ore vein at 40 s,
        // one valuable vein at 100 s): calls caused by sightings.
        var sim = new TravelResourcePacer(); sim.Sync(1); sim.Learn("WallDirtBlock"); int calls = 0;
        for (float t = 0; t <= 120; t += 0.5f)
        {
            var seen = new List<(string, int, int)> { ("WallDirtBlock", (int)t, 1) };
            if (t >= 40 && t < 45) seen.Add(("CopperOre", 40 + (int)(t - 40), 2));
            if (t >= 100 && t < 102) seen.Add(("TinOre", 100, 2));
            var r = sim.Observe(t, seen, why); if (r.Count > 0) { calls++; sim.Sent(new[] { "WallDirtBlock" }); sim.Answered(t + 0.3f, null); }
        }
        Harness.Trace.Add("TRAVEL PACING SIM: sighting calls in 120 s = " + calls);
        Console.WriteLine("TRAVEL PACING SIM: sighting calls in 120 s = " + calls + " (dirt at 30 s and 90 s, ore vein at 40 s, tin at 100 s)");
        check(calls == 4, "120 s corridor: 2 common-kind calls (30 s, then 60 s later) + 1 per relevant vein");
    }

    // The idle gate uses the pending event independently of transient reason text and menu navigation.
    private static void IdleGate(Action<bool, string> check)
    {
        bool Hold(bool running = false, bool inCombat = false, bool emergency = false, bool issue = false, bool idle = false, bool debt = false)
            => AIRunGate.IdleHold(running, true, inCombat, emergency, issue, idle, debt);
        check(Hold() && !Hold(running: true) && !Hold(inCombat: true) && !Hold(emergency: true) && !Hold(issue: true)
            && !Hold(idle: true) && !Hold(debt: true) && !AIRunGate.IdleHold(false, false, false, false, false, false, false),
            "quiet idle holds until a real worker, goal, danger, issue or debt needs attention");
        Harness.Reset();
        AIBrain.WakeNoneIssue();
        AIBrain.ObserveExecution("통로 탐색: 기술 끝");
        check(AIBrain._issuePending && !AIBrain.IdleHoldForTest(false), "a pending issue survives a reason change");
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 1, "host");
        AIBrain.WakeNoneIssue();
        check(!AIBrain._issuePending, "a real goal clears prior idle events and prevents accidental new ones");
        Harness.Reset();
    }

    // 2026-11-08 이동·전달 개선 1/4: same-exploration choices are not leaving; only plan items (with recipe
    // ingredients) and valuable kinds are reported automatically, each opportunity once until reviewed.
    private static void LeaveReportRelevance(Action<bool, string> check)
    {
        Harness.Reset(); AIPlanner.ResetTransport();
        var w = Harness.World; var p = Harness.Player; var o = new AIObservation();
        AIReportRelevance.Info = item => item == "CopperBreastArmor" ? new AIReportRelevance.ItemFacts { Type = "BreastArmor", Rarity = 1, Requires = new[] { "CopperBar" } }
            : item == "CopperBar" ? new AIReportRelevance.ItemFacts { Type = "NonUsable", Requires = new[] { "CopperOre" } }
            : item == "Wood" || item == "WallDirtBlock" ? new AIReportRelevance.ItemFacts { Type = "NonUsable" } : null;
        try
        {
            AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "탐험", 1, "relevance-test");
            AIPlanner.Cur.Plan.Set("relevance-test", new List<PlanStep> { new PlanStep("explore", null, 1), new PlanStep("craft", "CopperBreastArmor", 1) });
            check(AIReportRelevance.PlanItems(new[] { "CopperBreastArmor" }).SetEquals(new[] { "CopperBreastArmor", "CopperBar", "CopperOre" }), "plan items include recipe ingredients down to ore");
            var dirt = new AICandidate { kind = "mine", key = "mine:1,1", tile = new int2(1, 1), itemId = ObjectID.WallDirtBlock };
            var wood = new AICandidate { kind = "root", key = "root:3,3", tile = new int2(3, 3), itemId = ObjectID.Wood };
            var ore = new AICandidate { kind = "mine", key = "mine:2,2", tile = new int2(2, 2), itemId = ObjectID.CopperOre };
            var tin = new AICandidate { kind = "pickup", key = "pickup:4,4", tile = new int2(4, 4), itemId = ObjectID.TinOre, itemCount = 2 };
            AIExpedition.Compose(w, p, o, new List<AICandidate> { dirt, wood, ore });
            foreach (var inRun in new[] {
                new AICandidate { kind = "travel_turn", key = "travel:turn:1:j:(0,1)", tile = new int2(0, 1) },
                new AICandidate { kind = "continue", key = "travel:explore:0,0" },
                new AICandidate { kind = "explore", key = "travel:restart:1:(0,1)", tile = new int2(0, 1) },
                new AICandidate { kind = "explore", key = "travel:reverse:1", tile = new int2(-1, 0) } })
                AIExpedition.Choosing(w, p, inRun);
            check(AIPlanner.Replans == 0, "same-exploration turn, continue, restart and reverse are not reported as leaving the site");
            var depart = new AICandidate { kind = "explore", key = "travel:explore:0,0:(1,0)", tile = new int2(1, 0) };
            AIExpedition.Choosing(w, p, depart);
            string Events()
            {
                using (var sent = System.Text.Json.JsonDocument.Parse(AIPlanner.LastRequestBody))
                {
                    var all = TestExecInputs.TimelineEventTexts(sent.RootElement.GetProperty("report"));
                    return string.Join(" / ", all);
                }
            }
            string first = AIPlanner.Replans == 1 ? Events() : "";
            check(first.Contains("CopperOre@2,2") && first.Contains("CopperOre=계획 품목") && !first.Contains("WallDirtBlock") && !first.Contains("Wood"),
                "a new departure reports the plan-material ore only, not common dirt or an unrelated root");
            AIPlanner.CompleteTransport();
            AIExpedition.Compose(w, p, o, new List<AICandidate> { dirt, wood, ore, tin });
            AIExpedition.Choosing(w, p, depart);
            AIPlanner.TickPending(w, p, 5);
            string second = AIPlanner.Replans == 2 ? Events() : "";
            check(second.Contains("TinOre@4,4") && second.Contains("TinOre=광석") && !second.Contains("CopperOre@2,2"),
                "a changed opportunity set reports only the newly seen valuable item, not the already reported ore again");
            // 검수 F4: one fact per resource — a group over a reported tile, a changed pile count, the same tile as a member
            AIPlanner.CompleteTransport();
            var group = new AICandidate { kind = "gather_group", key = "gather:mine:2,2|mine:2,3", tile = new int2(2, 2), itemId = ObjectID.CopperOre,
                resources = new[] { "CopperOre@2,2", "CopperOre@2,3" }, gather = new AIGatherSelection() };
            var tinMore = new AICandidate { kind = "pickup", key = "pickup:4,4", tile = new int2(4, 4), itemId = ObjectID.TinOre, itemCount = 5 };
            AIExpedition.Compose(w, p, o, new List<AICandidate> { ore, group, tinMore });
            AIExpedition.Choosing(w, p, depart);
            AIPlanner.TickPending(w, p, 6);
            string third = AIPlanner.Replans == 3 ? Events() : "";
            check(third.Contains("CopperOre@2,3") && !third.Contains("CopperOre@2,2") && !third.Contains("TinOre@4,4"),
                "a group over an already reported tile and a changed pile count report only the new tile");
            // user decision: the upper LLM can remove a kind from the valuable set (kept until changed)
            AIPlanner.CompleteTransport();
            check(AIExpedition.SetValuable(new Dictionary<string, bool> { ["TinOre"] = false, ["NoSuchItem"] = true }) == "TinOre-", "valuable-kind change applies known items only");
            var tinFar = new AICandidate { kind = "pickup", key = "pickup:9,9", tile = new int2(9, 9), itemId = ObjectID.TinOre, itemCount = 1 };
            AIExpedition.Compose(w, p, o, new List<AICandidate> { tinFar });
            int before = AIPlanner.Replans; AIExpedition.Choosing(w, p, depart); AIPlanner.TickPending(w, p, 7);
            check(AIPlanner.Replans == before, "a kind the upper LLM removed is no longer reported");
            AIExpedition.SetValuable(new Dictionary<string, bool> { ["TinOre"] = true });
            // the change is kept on disk per character/world and read back after a reconnect (new expedition state)
            string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "valuable-" + Guid.NewGuid().ToString("N") + ".json");
            AIExpedition.ValuablePath = () => file;
            try
            {
                AIExpedition.SetValuable(new Dictionary<string, bool> { ["CopperOre"] = false });
                AIPlayerSpikeMod.WorldId = "other"; AIExpedition.Observe(w, p); AIPlayerSpikeMod.WorldId = "test"; AIExpedition.Observe(w, p);
                bool kept = AIExpedition.SetValuable(new Dictionary<string, bool>()) == "" && System.IO.File.ReadAllText(file).Contains("\"CopperOre\":false");
                var after = new AICandidate { kind = "mine", key = "mine:50,50", tile = new int2(50, 50), itemId = ObjectID.CopperOre };
                AIGoals.SetGoal(w, p, GoalKind.Explore, ObjectID.None, "탐험", 1, "reload-test"); AIPlanner.Cur.Plan.Set("reload-test", new List<PlanStep> { new PlanStep("explore", null, 1) });
                AIPlanner.CompleteTransport(); int r0 = AIPlanner.Replans;
                AIExpedition.Compose(w, p, o, new List<AICandidate> { after }); AIExpedition.Choosing(w, p, depart); AIPlanner.TickPending(w, p, 8);
                check(kept && AIPlanner.Replans == r0, "a removed kind stays removed after a reconnect (read back from the character's file)");
                System.IO.File.WriteAllText(file, "{broken");
                AIPlayerSpikeMod.WorldId = "other"; AIExpedition.Observe(w, p); AIPlayerSpikeMod.WorldId = "test"; AIExpedition.Observe(w, p);
                AIExpedition.Compose(w, p, o, new List<AICandidate> { after }); AIExpedition.Choosing(w, p, depart); AIPlanner.TickPending(w, p, 9);
                check(AIPlanner.Replans == r0 + 1, "a broken file falls back to the default kinds (copper ore valuable again)");
            }
            finally { AIExpedition.ValuablePath = () => null; try { System.IO.File.Delete(file); } catch { } }
        }
        finally { AIReportRelevance.Info = _ => null; AIPlanner.ResetTransport(); }

        // Goal A -> Goal B transition BuildReport render freshness: all six observation/prep fields reflect Goal B on the first BuildReport.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.CopperBreastArmor, "구리 갑옷", 1, "llm:gemini#10");
        AILife.OnGoalChanged();
        AILife.ResultFact = new LifeResultFact("craft", "", true, 1, 1, 1, 1, 0, "", LifeResultOutcome.Success);
        string lifeResultA = AIReportObs.RenderLifeResult(AILife.ResultFact);
        AILife.ResultRun = 7;
        AILife.ResultGoalRev = AIGoals.GoalRevision;
        AIMaintenance.SeedResultForTest("목표 A 정비 부족 결과", AIGoals.GoalRevision);
        AIExpedition.Compose(w, p, new AIObservation { pos = new float3(3, 0, 4) },
            new List<AICandidate> { new AICandidate { kind = "mine", key = "m1", itemId = ObjectID.CopperOre, tile = new int2(5, 4) } });
        AIGoals.CheckAfterBuild(w, p, 1f, new GoalBuildFacts { GatherFacts = "목표 A 막힘 사실" });
        AIBrain.ObserveExecution("목표 A 실행 관측");
        var prepEntryA = CraftPrepEntry.CraftShortage("CopperBreastArmor", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("CopperBar", 5) });
        string expectedPrepA = AIReportObs.RenderCraftPrepEntry(prepEntryA);
        AIBrain.SeedPrepForTest(expectedPrepA, new List<CraftPrepEntry> { prepEntryA }, AIGoals.GoalRevision);
        var builtA = AIPlanReport.BuildReport(w, p, "periodic", out _);
        using (var docA = System.Text.Json.JsonDocument.Parse(builtA.ReportJson))
        {
            var rA = docA.RootElement;
            var wA = TestExecInputs.WorkOf(rA);
            var lifeA = TestExecInputs.TimelineTexts(rA, "life_observation");
            var goalA = TestExecInputs.TimelineTexts(rA, "goal_observation");
            var maintA = TestExecInputs.TimelineTexts(rA, "maintenance_result");
            var execA = TestExecInputs.TimelineTexts(rA, "execution_observation");
            check(wA.GetProperty("expedition").GetProperty("at").GetString() == "3,4"
                && lifeA.Count == 1 && lifeA[0] == lifeResultA
                && goalA.Count == 1 && goalA[0].Contains("목표 A 막힘 사실")
                && maintA.Count == 1 && maintA[0].Contains("목표 A 정비 부족 결과")
                && execA.Count == 1 && execA[0] == "목표 A 실행 관측"
                && wA.GetProperty("craft_needed").GetString() == expectedPrepA,
                "goal A BuildReport populates all six observation/prep fields in 4-zone timeline and state.work");
        }

        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.Wood, "나무", 10, "llm:gemini#11");
        AIExpedition.Compose(w, p, new AIObservation { pos = new float3(20, 0, 21) },
            new List<AICandidate> { new AICandidate { kind = "root", key = "r1", itemId = ObjectID.Wood, tile = new int2(22, 21) } });
        var builtB = AIPlanReport.BuildReport(w, p, "periodic", out _);
        using (var docB = System.Text.Json.JsonDocument.Parse(builtB.ReportJson))
        {
            var rB = docB.RootElement;
            var wB = TestExecInputs.WorkOf(rB);
            var expB = wB.GetProperty("expedition");
            var nearB = new List<string>();
            foreach (var el in expB.GetProperty("near").EnumerateArray()) nearB.Add(el.GetString() ?? "");
            check(expB.GetProperty("at").GetString() == "20,21"
                && nearB.Exists(x => x.Contains("Wood(큰 뿌리)") && x.Contains("대표 22,21"))
                && !nearB.Exists(x => x.Contains("CopperOre"))
                && TestExecInputs.TimelineItems(rB, "life_observation").Count == 0
                && TestExecInputs.TimelineItems(rB, "goal_observation").Count == 0
                && TestExecInputs.TimelineItems(rB, "maintenance_result").Count == 0
                && TestExecInputs.TimelineItems(rB, "execution_observation").Count == 0
                && !wB.TryGetProperty("maintenance", out _)
                && !wB.TryGetProperty("execution", out _)
                && !wB.TryGetProperty("craft_needed", out _),
                "goal A -> goal B transition BuildReport immediately renders fresh Goal B observations in 4-zone timeline and state.work");
        }

        // Travel-moving filter preserves a gather candidate whose gives yield matches the goal even when Pacer holds back common kinds.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.HeartBerry, "하트 베리", 5, "llm:gemini#12");
        var berryPlant = new AICandidate
        {
            kind = "break",
            key = "break:4,2",
            itemId = ObjectID.HeartBerryPlant,
            gives = new List<ObjectID> { ObjectID.HeartBerry },
            tile = new int2(4, 2),
            progress = true,
        };
        var dirtWall = new AICandidate
        {
            kind = "mine",
            key = "mine:2,0",
            itemId = ObjectID.WallDirtBlock,
            tile = new int2(2, 0),
        };
        var movingChoices = AIExpedition.Compose(w, p, new AIObservation { pos = new float3(0, 0, 0) },
            new List<AICandidate> { berryPlant, dirtWall }, travelMoving: true);
        var builtMove = AIPlanReport.BuildReport(w, p, "periodic", out _);
        using (var docMove = System.Text.Json.JsonDocument.Parse(builtMove.ReportJson))
        {
            var nearMove = new List<string>();
            foreach (var el in TestExecInputs.WorkOf(docMove.RootElement).GetProperty("expedition").GetProperty("near").EnumerateArray())
                nearMove.Add(el.GetString() ?? "");
            check(movingChoices.Exists(c => c.key == "break:4,2")
                && !movingChoices.Exists(c => c.key == "mine:2,0")
                && nearMove.Exists(x => x.StartsWith("HeartBerryPlant 1곳", StringComparison.Ordinal) && x.Contains("대표 4,2"))
                && !nearMove.Exists(x => x.StartsWith("WallDirtBlock", StringComparison.Ordinal)),
                "travelMoving preserves gives-promoted HeartBerryPlant with representative tile in expedition_observation.near while pacing out WallDirtBlock");
        }

        // PeekPlanAndExtraItems includes all kept plan steps even when Index > 0 (active and held plans).
        Harness.Reset();
        AIPlanner.Cur.Plan.Set("llm:gemini#13", new List<PlanStep>
        {
            new PlanStep("gather", "TinOre", 5),
            new PlanStep("gather", "Wood", 10),
        });
        AIPlanner.Cur.Plan.Advance();
        var activePeek = AIPlanner.PeekPlanAndExtraItems();
        AIPlanner.Cur.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "gather Wood 10", InPlan = true, PlanAt = 2, PlanOf = 2 }), 10f);
        var heldPeek = AIPlanner.PeekPlanAndExtraItems();
        check(AIPlanner.Cur.Plan.IsHeld
            && activePeek.Contains("TinOre") && activePeek.Contains("Wood")
            && heldPeek.Contains("TinOre") && heldPeek.Contains("Wood"),
            "PeekPlanAndExtraItems retains earlier-step items when Index > 0 on both active and held plans");

        // ObsFactsGather runtime immutability: calling on an empty-slot character (gpt) and on a populated character (claude) leaves every slot reference and value untouched.
        Harness.Reset();
        var claude = new AIAgent { Id = "claude", Name = "Claude" };
        var gpt = new AIAgent { Id = "gpt", Name = "ChatGPT" };
        using (AIAgent.Enter(claude))
        {
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리 모으기", 8, "llm:claude#1");
            AIPlanner.Cur.Plan.Set("llm:claude#1", new List<PlanStep> { new PlanStep("gather", "CopperOre", 8) });
            AIExpedition.Compose(w, p, new AIObservation { pos = new float3(6, 0, 7) },
                new List<AICandidate> { new AICandidate { kind = "mine", key = "mine:8,7", itemId = ObjectID.CopperOre, tile = new int2(8, 7) } });
            AIBrain.ObserveExecution("클로드 실행 관측");
            var claudePrep = CraftPrepEntry.NoStationInView("CopperPick", new[] { new CraftPrepMaterialFact("CopperBar", 4, 1) });
            AIBrain.SeedPrepForTest(AIReportObs.RenderCraftPrepEntry(claudePrep), new List<CraftPrepEntry> { claudePrep }, AIGoals.GoalRevision);
        }
        var claudeSlotsBefore = (object[])claude.Slots.Clone();
        var gptSlotsBefore = (object[])gpt.Slots.Clone();
        int claudeGoalRevBefore;
        string claudeGoalTextBefore, claudeExecBefore;
        using (AIAgent.Enter(claude))
        {
            claudeGoalRevBefore = AIGoals.GoalRevision;
            claudeGoalTextBefore = AIGoals.Goal.Text;
            claudeExecBefore = AIBrain.RetainedExecutionReason;
        }

        ReportObsFacts gptObs;
        using (AIAgent.Enter(gpt))
        {
            gptObs = AIReportObsGather.ObsFactsGather(w, p, TestExecInputs.ReportFactsForGoal());
        }
        bool gptAllNullAfterGpt = true;
        bool claudeSameAfterGpt = true;
        for (int i = 0; i < AISlot.Count; i++)
        {
            if (gpt.Slots[i] != null || gptSlotsBefore[i] != null) gptAllNullAfterGpt = false;
            if (!ReferenceEquals(claude.Slots[i], claudeSlotsBefore[i])) claudeSameAfterGpt = false;
        }

        ReportObsFacts claudeObs;
        using (AIAgent.Enter(claude))
        {
            claudeObs = AIReportObsGather.ObsFactsGather(w, p, TestExecInputs.ReportFactsForGoal(new GoalFacts { Real = true, Item = "CopperOre" }));
        }
        bool gptAllNullAfterClaude = true;
        bool claudeSameAfterClaude = true;
        for (int i = 0; i < AISlot.Count; i++)
        {
            if (gpt.Slots[i] != null) gptAllNullAfterClaude = false;
            if (!ReferenceEquals(claude.Slots[i], claudeSlotsBefore[i])) claudeSameAfterClaude = false;
        }
        bool claudeValuesUnchanged;
        using (AIAgent.Enter(claude))
        {
            claudeValuesUnchanged = AIGoals.GoalRevision == claudeGoalRevBefore
                && AIGoals.Goal.Text == claudeGoalTextBefore
                && AIBrain.RetainedExecutionReason == claudeExecBefore;
        }
        check(gptAllNullAfterGpt && claudeSameAfterGpt && gptAllNullAfterClaude && claudeSameAfterClaude && claudeValuesUnchanged
            && gptObs.Expedition.Near.Count == 0 && gptObs.Execution.Reason == ""
            && claudeObs.Expedition.At == "6,7" && claudeObs.Expedition.Near.Count == 1
            && claudeObs.Execution.Reason == "클로드 실행 관측" && claudeObs.Prep.Entries.Count == 1,
            "ObsFactsGather preserves all null slots on empty gpt and leaves all slot references and state values of claude untouched");

        C2bDelayedSummaryAndToolShortRebuild(check);
    }

    static void C2bDelayedSummaryAndToolShortRebuild(Action<bool, string> check)
    {
        // 1) AIWText immediate vs frozen parity for diverse AICandidate shapes (including adversarial text).
        var cands = new[]
        {
            new AICandidate { kind = "mine", key = "mine:3,4", itemId = ObjectID.CopperOre, tile = new int2(3, 4) },
            new AICandidate { kind = "continue", key = "mine:3,4", run = 2 },
            new AICandidate { kind = "craft", key = "craft:Torch:v0", itemId = ObjectID.Torch },
            new AICandidate { kind = "inventory", key = "inventory:errand_take:2,5:1:0:0:3", actionMode = "errand_take", inventory = new AIInventoryMove { mode = "errand_take", errandItem = ObjectID.Wood } },
            new AICandidate { kind = "stop_action", key = "control:stop:1", value = "stop_action" },
            new AICandidate { kind = "dig", key = "dig:7,8", tile = new int2(7, 8), targetLabel = "BLOCKED key=1 [tag]\nDONE" },
        };
        bool wtextParity = true;
        foreach (var c in cands)
        {
            string direct = AIWText.Of(c);
            string frozen = AIWText.Of(AIWText.Freeze(c));
            string sum = AIBrain.Summary(c);
            using var doc = System.Text.Json.JsonDocument.Parse(direct);
            string descProp = doc.RootElement.GetProperty("desc").GetString();
            if (direct != frozen || descProp != sum) wtextParity = false;
        }
        check(wtextParity, "C2b AIWText: immediate and frozen paths emit identical JSON and desc equals AIBrain.Summary");

        // 2) The tool-short rebuild, decided by the product's own build tail (AIBrain.BlocksWantToolRebuild — the one call
        //    BuildCandidateSteps makes once the left-out goal ways are in its blocks): a tool-short mine target left out asks for the
        //    rebuild once; the build run inside it and the builds after it ask for none; with a tool that is enough, none at all.
        int RunToolShortScene(bool toolShort, out bool flagAfter, out string noteAfter, out int laterRebuilds)
        {
            Harness.Reset();
            var w = Harness.World; var p = Harness.Player;
            Time.realtimeSinceStartup = 10f;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:test#1");
            AIWayLayer.Memory.Mem.NotePlanNone(AIWayLayer.Memory.Here(), 3, 4, "길 없음", "mine:3,4", null, true, 1);
            Time.realtimeSinceStartup = 12f;

            int rebuilds = 0;
            // one build's tail as the product runs it: the query with its left-out target, the blocks, the product's decision — and,
            // as the product does on 'yes', the whole build once more with the rebuild mark set round it
            void BuildPass()
            {
                var q = AIExpedition.BeginBuild();
                var mine = new AICandidate { kind = "mine", key = "mine:3,4", itemId = ObjectID.CopperOre, tile = new int2(3, 4), targetLabel = "", toolShort = toolShort };
                q.Add(mine.key, "gather", mine.itemId.ToString(), mine.tile.x, mine.tile.y, AIExpedition.TargetLabelOf(mine), mine, "wall", null, mine.toolShort);
                q.SetGoal(new Dictionary<string, string> { ["CopperOre"] = "목표 품목" });
                var blocks = new List<string>();
                string xn = AIExpedition.ExcludedGoalNote(q);
                if (xn != "") blocks.Add(xn);
                if (!AIBrain.BlocksWantToolRebuild(q, blocks)) return;
                rebuilds++;
                AIBrain.RebuildingForToolForTest = true;
                try { BuildPass(); } finally { AIBrain.RebuildingForToolForTest = false; }
            }
            BuildPass();
            flagAfter = AIBrain.BlockToolShortNow;
            noteAfter = AIBrain.BlockNoteNow;
            int firstBuild = rebuilds;
            BuildPass(); BuildPass();   // the builds after it: the same block is no longer new
            laterRebuilds = rebuilds - firstBuild;
            return firstBuild;
        }

        int shortRebuilds = RunToolShortScene(toolShort: true, out bool shortFlag, out string shortNote, out int shortLater);
        int okRebuilds = RunToolShortScene(toolShort: false, out bool okFlag, out string okNote, out int okLater);
        check(shortFlag && shortRebuilds == 1 && shortLater == 0 && shortNote.Contains("CopperOre (3,4) 도구 부족")
            && !okFlag && okRebuilds == 0 && okLater == 0 && okNote.Contains("CopperOre (3,4)") && !okNote.Contains("도구 부족"),
            $"C2b tool-short rebuild (the product's build tail): short(flag={shortFlag}, rebuilds={shortRebuilds}, later={shortLater}), enough(flag={okFlag}, rebuilds={okRebuilds}, later={okLater})");
        // the same new tool-short block met inside a rebuild, or under a goal that is no gathering: no rebuild
        {
            Harness.Reset();
            Time.realtimeSinceStartup = 10f;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:test#1b");
            ExpeditionQuery ShortQuery()
            {
                var q = AIExpedition.BeginBuild();
                var mine = new AICandidate { kind = "mine", key = "mine:3,4", itemId = ObjectID.CopperOre, tile = new int2(3, 4), targetLabel = "", toolShort = true };
                q.Add(mine.key, "gather", mine.itemId.ToString(), mine.tile.x, mine.tile.y, AIExpedition.TargetLabelOf(mine), mine, "wall", null, mine.toolShort);
                return q;
            }
            const string words = "CopperOre (3,4) 도구 부족";
            AIBrain.RebuildingForToolForTest = true;
            bool insideRebuild;
            try { insideRebuild = AIBrain.BlocksWantToolRebuild(ShortQuery(), new List<string> { words }); } finally { AIBrain.RebuildingForToolForTest = false; }
            bool markedInside = AIBrain.BlockToolShortNow && AIBrain.BlockNoteNow == words;
            AIBrain.SetBlockNote("", false);
            bool newBlock = AIBrain.BlocksWantToolRebuild(ShortQuery(), new List<string> { words });
            AIBrain.SetBlockNote("", false);
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:test#1c");
            bool otherGoal = AIBrain.BlocksWantToolRebuild(ShortQuery(), new List<string> { words });
            check(!insideRebuild && markedInside && newBlock && !otherGoal && AIBrain.BlockToolShortNow,
                $"C2b tool-short rebuild gate: inside a rebuild none (the note and mark are still set), a new block under a gather goal one, under another goal none (inside={insideRebuild}, new={newBlock}, other={otherGoal})");
        }

        // 3) Empty targetLabel structural label + Visible/Remembered prefix preservation in HiddenVisible.
        Harness.Reset();
        var w3 = Harness.World; var p3 = Harness.Player;
        AIGoals.SetGoal(w3, p3, GoalKind.Gather, ObjectID.CopperOre, "구리", 10, "llm:test#2");
        var emptyLbl = new AICandidate { kind = "mine", key = "mine:4,5", itemId = ObjectID.Wood, tile = new int2(4, 5), targetLabel = "" };
        var visLbl = new AICandidate { kind = "dig", key = "dig:6,7", itemId = ObjectID.TinOre, tile = new int2(6, 7), targetLabel = "보이는 채집 대상 TinOre" };
        var memLbl = new AICandidate { kind = "dig", key = "dig:8,9", itemId = ObjectID.HeartBerry, tile = new int2(8, 9), targetLabel = "기억한 광석 HeartBerry" };
        AIExpedition.Compose(w3, p3, new AIObservation(), new List<AICandidate> { emptyLbl, visLbl, memLbl });
        var hiddenVis = new HashSet<string>(AIExpedition.HiddenVisibleItems);
        check(AIExpedition.TargetLabelOf(emptyLbl) == "Wood (4,5)"
            && AIExpedition.TargetLabelOf(visLbl) == "보이는 채집 대상 TinOre"
            && AIExpedition.TargetLabelOf(memLbl) == "기억한 광석 HeartBerry"
            && hiddenVis.Contains("Wood") && hiddenVis.Contains("TinOre") && !hiddenVis.Contains("HeartBerry"),
            "C2b expedition labels: empty targetLabel uses structural label while visible/remembered prefixes preserve HiddenVisible semantics");
    }
}
