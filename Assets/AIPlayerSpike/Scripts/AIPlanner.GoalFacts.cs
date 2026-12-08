// AIPlanner — the report's goal facts (Core/AIReportGoal GoalFacts): the values of the goal running now, the last result, the
// plan and the host orders, taken at the end of the report's Gather (AIReportGather.Run) and drawn by Core/AIReportGoal. Reads
// only: GoalFactsGather writes none of the planner's or the game's state (render-writes --root AIPlanner.GoalFactsGather). Beside them: the
// last answer (last_decision) an end points to, and how /ai stop's order closings are logged (OnOrderStopped).
using System;
using System.Collections.Generic;
using Unity.Entities;

public static partial class AIPlanner
{
    // the last end (AIPlanner.StepResult: RecordLast and NoteCleared write it)
    private static StepResult LastEnd { get => S.LastEnd; set => S.LastEnd = value; }
    // the last answer taken (last_decision): an end it makes points to its why (NoteCleared, IsAnswerSource)
    private static DecisionFacts LastAnswer => S.LastDecision;

    internal static GoalFacts GoalFactsGather(World server, Entity player, ReportFacts f)
    {
        var cg = AIBrain.Goal;
        var g = new GoalFacts
        {
            NowT = f.NowT, Unix = f.Unix,
            Real = cg.IsReal, Source = cg.source, Text = cg.Text, Mode = cg.mode, Second = cg.second, Where = cg.where, Note = cg.note, CountIs = cg.countIs,
            Count = cg.count, MaxCount = cg.maxCount, MaxOrder = cg.maxOrder, Slot = cg.slot, StartTime = cg.startTime,
            By = !cg.IsReal ? "none" : GoalSource.IsHost(cg.source) ? "host" : GoalSource.IsLlm(cg.source) ? "me" : cg.source,
            LastEnd = S.LastEnd, DownGoal = S.DownGoal,
            StepOk = f.StepOk, StepHave = f.StepHave, StepGot = f.StepGot, StepBag = f.StepBag, GatherMoreWord = f.GatherMoreWord,
            Ended = new List<AIGoalCount.EndedRow>(AIGoals.Ended),
            ExtraJson = ExtraReportJson(server, player, AIPlanReport.EscOf),
            Plan = S.Plan, Dropped = S.PlanDrop, Orders = S.Orders,
            LastDecision = S.LastDecision,
            // body goal_facts: the goal's kind and item, the plan's steps still to do, the orders (values, Core/AIReportGoal)
            Do = cg.IsReal ? AIGoalKinds.Of(cg.kind)?.WireName ?? "" : "", Item = cg.item == ObjectID.None ? "" : cg.item.ToString(),
            Steps = AIReportGoal.StepsOf(S.Plan), SideOrders = AIReportGoal.OrdersOf(S.Orders),
        };
        // recent_ended's have_now: the completion total now of each row shown
        foreach (var e in AIGoalCount.Recent(g.Ended, f.NowT))
        {
            string k = GoalFacts.HaveKey(e.Do, e.Item);
            if (!g.HaveNow.ContainsKey(k)) g.HaveNow[k] = AIGoals.TryItemPublic(e.Item, out ObjectID rid, out _) ? AIGoalCountSources.Total(server, player, rid) : 0;
        }
        return g;
    }

    // the goal values a /ai goal order keeps (HostOrder.Goal, set where OnHostGoal makes the order)
    private static OrderGoal OrderGoalOf(AIGoal g)
        => new OrderGoal { Do = AIGoalKinds.Of(g.kind)?.WireName ?? "", Item = g.item == ObjectID.None ? "" : g.item.ToString(), Count = g.count };

    // /ai stop's closing of the open orders (AIPlanStop.Apply): logged and recorded as OnOrderChanged does; no event line each — the stop's
    // one event line names every order it closed
    private static void OnOrderStopped(HostOrder o, string was, string why)
    {
        AIPlayerSpikeMod.Log($"ORDER {AIAgent.Cur.Name}: host instruction #{o.Id} '{Trim(o.Text, 100)}' {was} -> {o.State} (report #{_reqReport}): {Trim(why, 160)}");
        AIExperience.Order(o.Text, was, o.State, why, _reqReport, _reqTrigger, S._orderAbout);
    }

    internal static void RecordGearSlotHistory(Action<GearSlotHistoryRing, long> record)
    {
        record?.Invoke(S.GearSlotHistory, UnixNow);
    }

    internal static GearSlotHistorySnapshot SnapshotGearSlotHistory() => S.GearSlotHistory.Snapshot();
}
