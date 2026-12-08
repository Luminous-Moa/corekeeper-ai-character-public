// AIReportGoal — the report's goal, result, plan and order fields drawn from one value set (GoalFacts) the report's Gather takes at
// its end (AIPlanner.GoalFactsGather). Unity-free (Tools/core-tests ReportGoalTests). Three parts, in the report's field order
// (AIPlanReport.Render calls each where its fields stand):
//  - Head: goal, last_ended, goal_now, step, recent_ended, extra
//  - PlanPart: plan, plan_dropped, plan_max, host_order, host_orders_open
//  - Tail: last_decision, why_ended
// Each part ends with the ',' after its last field, as the report text around it expects.
// BridgeJson: the same values beside the report for the bridge (body goal_facts, never in the prompt; Tools/ai-bridge/goalfacts.mjs).
using System;
using System.Collections.Generic;
using System.Text;

// One report's values of the goal, the last result, the plan and the orders (a local of one report, never kept)
public sealed class GoalFacts
{
    public float NowT; public long Unix;
    // the goal running now, its values when the report was gathered
    public bool Real; public string Source = "", Text = "", Mode = "", Second = "", Where = "", Note, CountIs = "", By = "none";
    public int Count, MaxCount = -1, MaxOrder = -1, Slot = -1; public float StartTime;
    // the last end (a step or a goal that ended, through Settle or outside it: AIPlanner.State.LastEnd), and the goal of a down
    // report whose goal ended before the report
    public StepResult LastEnd; public string DownGoal;
    // the running gather / craft step's count (AIGoals.StepProgress) and its keep-going word
    public bool StepOk; public AIGoalCount.HaveResult StepHave; public long StepGot; public int StepBag; public string GatherMoreWord;
    // the ended gather / craft steps and the completion total of each (do|item) shown
    public List<AIGoalCount.EndedRow> Ended = new List<AIGoalCount.EndedRow>(); public Dictionary<string, int> HaveNow = new Dictionary<string, int>();
    public string ExtraJson = "[]";
    // the plan and the steps an answer left out
    public AIPlanQueue Plan; public PlanDroppedNote Dropped;
    public AIHostOrders Orders;
    public DecisionFacts LastDecision;
    // body goal_facts: the running goal's kind (its wire word) and item ("" for none), the plan's steps still to do and the host
    // orders the member holds, as values taken with the rest (AIReportGoal.StepsOf / OrdersOf)
    public string Do = "", Item = "";
    public List<SideStep> Steps = new List<SideStep>();
    public List<SideOrder> SideOrders = new List<SideOrder>();
    public string PlanShort;

    public static string HaveKey(string d, string item) => (d ?? "") + "|" + (item ?? "");
}

// A plan step still to do, as body goal_facts.plan says it: At "next" (the running plan's steps after the one running, plan.next),
// "held" (the held plan's stopped step, plan.stopped.at) or "left" (the steps left of the plan that stopped or is held, plan.stopped.left)
public sealed class SideStep
{
    public string Do = "", Item = "", CountIs = "", Mode = "", Where = "", At = "";
    public int Count, Slot = -1;
}

// EndedGoal (Core/AIStepResult.cs) of a plan step
public sealed partial class EndedGoal
{
    // a plan step that ended without a goal of its own (it could not start, its aim already held)
    public static EndedGoal Of(PlanStep st) => st == null ? null : new EndedGoal
    {
        Do = st.Do ?? "", Item = string.IsNullOrEmpty(st.Item) || st.Item == "null" ? "" : st.Item, Mode = st.Mode ?? "", Slot = st.Slot,
    };
}

// A host order the member holds, as body goal_facts.orders says it: its id, its state, the goal a /ai goal set (null: a chat line)
public sealed class SideOrder
{
    public int Id; public string State = ""; public OrderGoal Goal;
}

// The last answer taken (AIPlanner.State.LastDecision): its values, drawn when a report is built
public sealed class DecisionFacts
{
    public string Decision = "", Order, Why = "";
    public List<string> Steps;   // the answer's step words (null: the answer had no plan)
    public int Report;           // the report the answer was to
    public float At; public long Unix;
    // "{결정} {단계 → …}, 호스트 지시 {order} — {why}"
    public string Text => $"{Decision}{(Steps != null ? " " + string.Join(" → ", Steps) : "")}{(string.IsNullOrEmpty(Order) ? "" : $", 호스트 지시 {Order}")} — {Why}";
}

public static partial class AIReportGoal
{
    public static string Head(GoalFacts g, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        float nowT = g.NowT;
        var last = g.LastEnd;
        string lastText = last?.Shown ?? "", lastSource = last?.Source ?? "";
        // the wall clock of the report and of the end; the host orders the ended goal followed (StepResult.Orders)
        string endTail = last == null ? "" : $",\"ago_s\":{g.Unix - last.Unix},\"orders\":[{string.Join(",", last.Orders ?? new int[0])}]";
        if (g.Real)
        {
            sb.Append($"\"goal\":{{\"source\":\"{esc(g.Source)}\",\"now\":true}},");   // its words and state: goal_now
            // every last end but the one the running goal replaced as the same goal again, by the same source, in the same frame
            if (lastText != "" && !(last.SameAgain && last.Source == g.Source && last.At >= g.StartTime)) sb.Append($"\"last_ended\":{{\"source\":\"{esc(lastSource)}\",\"text\":\"{esc(lastText)}\"{endTail}}},");
        }
        else if (g.DownGoal != null) sb.Append($"\"goal\":{{\"source\":\"\",\"text\":\"{esc(g.DownGoal)}\"}},");
        else sb.Append($"\"goal\":{{\"source\":\"{esc(lastSource)}\",\"text\":\"{esc(lastText)}\"{endTail}}},");
        sb.Append(g.Real ? $"\"goal_now\":{{\"text\":\"{esc(g.Text)}\",\"by\":\"{g.By}\",\"for_s\":{(int)(nowT - g.StartTime)},\"mode\":\"{esc(g.Mode)}\",\"second\":\"{esc(g.Second)}\",\"where\":\"{esc(g.Where)}\",\"count\":{g.Count},\"max_count\":{(g.MaxCount < 0 ? "null" : g.MaxCount.ToString())},\"max_order\":{(g.MaxOrder < 0 ? "null" : g.MaxOrder.ToString())}{(string.IsNullOrEmpty(g.Note) ? "" : $",\"note\":\"{esc(g.Note)}\"")}}}," : $"\"goal_now\":{{\"text\":\"없음\",\"by\":\"{g.By}\"}},");
        if (g.StepOk) sb.Append($"\"step\":{AIGoalCount.StepJson(g.CountIs, g.Count, g.StepHave, g.StepGot, g.StepBag, g.GatherMoreWord)},");
        else sb.Append("\"step\":null,");
        sb.Append($"\"recent_ended\":{AIGoalCount.RecentJson(g.Ended, nowT, g.Unix, (d, it) => g.HaveNow.TryGetValue(GoalFacts.HaveKey(d, it), out int n) ? n : 0, esc)},");
        sb.Append($"\"extra\":{g.ExtraJson},");
        return sb.ToString();
    }

    public static string PlanPart(GoalFacts g, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        string heldWhy = g.Plan != null && g.Plan.IsHeld ? AIStepResult.StoppedWhy(g.Plan.Held.Result, ReferenceEquals(g.LastEnd, g.Plan.Held.Result), g.Unix) : null;
        sb.Append($"\"plan\":{g.Plan.ReportJson(esc, heldWhy, g.LastDecision?.Report ?? 0, g.PlanShort)},");
        { string dropped = g.Dropped?.Json(esc); if (dropped != null) sb.Append($"\"plan_dropped\":{dropped},"); }
        sb.Append($"\"plan_max\":{0},");
        sb.Append(g.Orders.ReportFields(g.NowT, esc, g.LastDecision?.Report ?? 0, g.LastEnd?.Answer ?? 0)).Append(',');
        return sb.ToString();
    }

    public static string Tail(GoalFacts g, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        sb.Append(g.LastDecision == null ? "\"last_decision\":null," : $"\"last_decision\":{{\"ago_s\":{g.Unix - g.LastDecision.Unix},\"what\":\"{esc(g.LastDecision.Text)}\"}},");
        sb.Append($"\"why_ended\":\"{esc(AIStepResult.WhyEndedIn(g.LastEnd, g.Unix, g.LastDecision?.Report ?? 0))}\",");   // the last result and its reason, in full only here (an answer's why: last_decision's)
        return sb.ToString();
    }

    // ---- body goal_facts (beside the report, never in the prompt): the values the bridge's fact lines take their seeds from
    // (Tools/ai-bridge/goalfacts.mjs), so it does not read them again from the report's words
    //   {"v":3,"now":{"do","item","count","count_is","mode","slot"}|null,"last":{"do","item","mode","slot"}|null,
    //    "plan":[{"do","item","count","count_is","mode","where","slot","at"}],"orders":[{"id","state","goal":{"do","item","count"}|null}]}
    // last: the last end's values (LastEnd, the end goal and last_ended show; its values not known: its wire do alone, slot -1)
    // No goal facts (no report built): {"v":0} — the bridge reads that as not known.
    public const int SideV = 3;

    // the plan's steps still to do, as plan.next / plan.stopped.at / plan.stopped.left list them (AIPlanQueue.ReportJson, a held plan: HeldReportJson)
    public static List<SideStep> StepsOf(AIPlanQueue plan)
    {
        var r = new List<SideStep>();
        if (plan == null) return r;
        void Add(List<PlanStep> steps, string at) { foreach (var st in steps) if (st != null) r.Add(Side(st, at)); }
        if (plan.IsHeld)
        {
            if (plan.HeldStep != null) r.Add(Side(plan.HeldStep, "held"));
            Add(plan.HeldRest(), "left");
            return r;
        }
        if (plan.Active) Add(plan.Rest(), "next");
        if (plan.StoppedWhy != null && plan.StoppedRest != null) Add(plan.StoppedRest, "left");
        return r;
    }

    public static List<PlanStep> ActiveStepsOf(AIPlanQueue plan) =>
        plan != null && plan.Active ? plan.Steps() : new List<PlanStep>();

    public static List<PlanStep> HeldStepsOf(AIPlanQueue plan) =>
        plan != null && plan.IsHeld && plan.Held?.Steps != null ? new List<PlanStep>(plan.Held.Steps) : new List<PlanStep>();

    public static string PlanKindOf(AIPlanQueue plan, PlanStep st) =>
        plan == null ? null : plan.KindOf(st);
    static SideStep Side(PlanStep st, string at) => new SideStep
    {
        Do = st.Do ?? "", Item = string.IsNullOrEmpty(st.Item) || st.Item == "null" ? "" : st.Item, Count = st.Count,
        CountIs = st.CountIs ?? "", Mode = st.Mode ?? "", Where = st.Where ?? "", Slot = st.Slot, At = at,
    };

    // the host orders the member holds (the latest and the open earlier ones), oldest first
    public static List<SideOrder> OrdersOf(AIHostOrders orders)
    {
        var r = new List<SideOrder>();
        if (orders == null) return r;
        foreach (var o in orders.All) r.Add(new SideOrder { Id = o.Id, State = o.State ?? "", Goal = o.Goal });
        return r;
    }

    public static string BridgeJson(GoalFacts g, Func<string, string> esc)
    {
        if (g == null) return "{\"v\":0}";
        string N(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string S(string s) => "\"" + esc(s ?? "") + "\"";
        var sb = new StringBuilder();
        sb.Append("{\"v\":").Append(N(SideV)).Append(",\"now\":");
        if (g.Real) sb.Append($"{{\"do\":{S(g.Do)},\"item\":{S(g.Item)},\"count\":{N(g.Count)},\"count_is\":{S(g.CountIs)},\"mode\":{S(g.Mode)},\"slot\":{N(g.Slot)}}}");
        else sb.Append("null");
        sb.Append(",\"last\":");
        if (g.LastEnd == null) sb.Append("null");
        else
        {
            var e = g.LastEnd.Ended ?? new EndedGoal { Do = g.LastEnd.GoalDo ?? "" };
            sb.Append($"{{\"do\":{S(e.Do)},\"item\":{S(e.Item)},\"mode\":{S(e.Mode)},\"slot\":{N(e.Slot)}}}");
        }
        sb.Append(",\"plan\":[");
        for (int i = 0; i < g.Steps.Count; i++)
        {
            var s = g.Steps[i];
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"do\":{S(s.Do)},\"item\":{S(s.Item)},\"count\":{N(s.Count)},\"count_is\":{S(s.CountIs)},\"mode\":{S(s.Mode)},\"where\":{S(s.Where)},\"slot\":{N(s.Slot)},\"at\":{S(s.At)}}}");
        }
        sb.Append("],\"orders\":[");
        for (int i = 0; i < g.SideOrders.Count; i++)
        {
            var o = g.SideOrders[i];
            if (i > 0) sb.Append(',');
            sb.Append($"{{\"id\":{N(o.Id)},\"state\":{S(o.State)},\"goal\":");
            if (o.Goal == null) sb.Append("null");
            else sb.Append($"{{\"do\":{S(o.Goal.Do)},\"item\":{S(o.Goal.Item)},\"count\":{N(o.Goal.Count)}}}");
            sb.Append('}');
        }
        sb.Append("]}");
        return sb.ToString();
    }
}
