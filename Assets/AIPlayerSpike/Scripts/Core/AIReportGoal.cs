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
using System.Collections.ObjectModel;
using System.Text;

// One report's values of the goal, the last result, the plan and the orders (a local of one report, never kept)
public sealed class GoalFacts
{
    public float NowT; public long Unix;
    // the goal running now, its values when the report was gathered
    public bool Real; public string Source = "", Text = "", Mode = "", Second = "", Where = "", Note, CountIs = "", By = "none";
    public int Count, MaxCount = -1, MaxOrder = -1, Slot = -1; public float StartTime;
    public int[] Slots; public bool All; public int[] RepairSlots;
    // the last end (a step or a goal that ended, through Settle or outside it: AIPlanner.State.LastEnd), and the goal of a down
    // report whose goal ended before the report
    public StepResult LastEnd; public string DownGoal;
    public bool HeldIsLastEnd;
    // the running gather / craft step's count (AIGoals.StepProgress) and its keep-going word
    public bool StepOk; public AIGoalCount.HaveResult StepHave; public long StepGot; public int StepBag; public string GatherMoreWord;
    // the ended gather / craft steps and the completion total of each (do|item) shown
    public IReadOnlyList<AIGoalCount.EndedRow> Ended = new List<AIGoalCount.EndedRow>(); public IReadOnlyDictionary<string, int> HaveNow = new Dictionary<string, int>();
    public IReadOnlyList<ExtraGoalView> Extra = new List<ExtraGoalView>();
    // the plan and the steps an answer left out
    public AIPlanQueue Plan; public PlanDroppedNote Dropped;
    public AIHostOrders Orders;
    public DecisionFacts LastDecision;
    // body goal_facts: the running goal's kind (its wire word) and item ("" for none), the plan's steps still to do and the host
    // orders the member holds, as values taken with the rest (AIReportGoal.StepsOf / OrdersOf)
    public string Do = "", Item = "";
    public IReadOnlyList<SideStep> Steps = new List<SideStep>();
    public IReadOnlyList<SideOrder> SideOrders = new List<SideOrder>();
    public PlanShortFacts PlanShort;
    public string LastAnswerRejected;

    public static string HaveKey(string d, string item) => (d ?? "") + "|" + (item ?? "");

    // Deep-clones a live GoalFacts draft into a detached, read-only snapshot for rendering and bridge serialization.
    public static GoalFacts CloneSnapshot(GoalFacts raw)
    {
        if (raw == null) return null;
        var planClone = AIPlanQueue.CloneOf(raw.Plan);
        var ordersClone = AIHostOrders.CloneOf(raw.Orders);
        AIGoalCount.EndedRow[] endedArr;
        if (raw.Ended == null || raw.Ended.Count == 0)
        {
            endedArr = new AIGoalCount.EndedRow[0];
        }
        else
        {
            endedArr = new AIGoalCount.EndedRow[raw.Ended.Count];
            for (int i = 0; i < raw.Ended.Count; i++) endedArr[i] = CopyEndedRow(raw.Ended[i]);
        }
        var haveNowCopy = new Dictionary<string, int>();
        if (raw.HaveNow != null)
            foreach (var kv in raw.HaveNow) haveNowCopy[kv.Key] = kv.Value;
        ExtraGoalView[] extraArr;
        if (raw.Extra == null || raw.Extra.Count == 0)
        {
            extraArr = new ExtraGoalView[0];
        }
        else
        {
            extraArr = new ExtraGoalView[raw.Extra.Count];
            for (int i = 0; i < raw.Extra.Count; i++) extraArr[i] = raw.Extra[i];
        }
        var steps = AIReportGoal.StepsOf(planClone);
        var sideOrders = AIReportGoal.OrdersOf(ordersClone, raw.NowT);
        return new GoalFacts
        {
            NowT = raw.NowT, Unix = raw.Unix,
            Real = raw.Real, Source = raw.Source, Text = raw.Text, Mode = raw.Mode, Second = raw.Second, Where = raw.Where, Note = raw.Note, CountIs = raw.CountIs,
            Count = raw.Count, MaxCount = raw.MaxCount, MaxOrder = raw.MaxOrder, Slot = raw.Slot, StartTime = raw.StartTime, By = raw.By,
            Slots = AIMaintenanceScript.CopySlots(raw.Slots), All = raw.All,
            RepairSlots = AIMaintenanceScript.CopySlots(raw.RepairSlots),
            LastEnd = StepResult.CopyOf(raw.LastEnd), DownGoal = raw.DownGoal,
            HeldIsLastEnd = raw.HeldIsLastEnd || (raw.Plan != null && raw.Plan.IsHeld && ReferenceEquals(raw.LastEnd, raw.Plan.Held.Result)),
            StepOk = raw.StepOk, StepHave = CopyHaveResult(raw.StepHave), StepGot = raw.StepGot, StepBag = raw.StepBag, GatherMoreWord = raw.GatherMoreWord,
            Ended = Array.AsReadOnly(endedArr),
            HaveNow = new ReadOnlyDictionary<string, int>(haveNowCopy),
            Extra = Array.AsReadOnly(extraArr),
            Plan = planClone,
            Dropped = PlanDroppedNote.CloneOf(raw.Dropped),
            Orders = ordersClone,
            LastDecision = DecisionFacts.CopyOf(raw.LastDecision),
            Do = raw.Do, Item = raw.Item,
            Steps = steps.AsReadOnly(),
            SideOrders = sideOrders.AsReadOnly(),
            PlanShort = PlanShortFacts.CopyOf(raw.PlanShort),
            LastAnswerRejected = raw.LastAnswerRejected,
        };
    }

    private static AIGoalCount.EndedRow CopyEndedRow(AIGoalCount.EndedRow src)
    {
        if (src == null) return null;
        return new AIGoalCount.EndedRow
        {
            Do = src.Do, Item = src.Item, CountIs = src.CountIs, End = src.End, By = src.By,
            Count = src.Count, HaveThen = src.HaveThen, Got = src.Got,
            Orders = src.Orders == null ? null : new List<int>(src.Orders),
            At = src.At, Unix = src.Unix, Over = src.Over, MoreStop = src.MoreStop,
        };
    }

    private static AIGoalCount.HaveResult CopyHaveResult(AIGoalCount.HaveResult src)
    {
        if (src == null) return null;
        return new AIGoalCount.HaveResult
        {
            Total = src.Total, Material = src.Material, Bag = src.Bag,
            Chests = src.Chests, Broken = src.Broken, ChestsOn = src.ChestsOn,
            ByChest = src.ByChest == null ? new List<AIGoalCount.ChestCount>() : new List<AIGoalCount.ChestCount>(src.ByChest),
        };
    }
}

// A plan step still to do, as body goal_facts.plan says it: At "next" (the running plan's steps after the one running, plan.next),
// "held" (the held plan's stopped step, plan.stopped.at) or "left" (the steps left of the plan that stopped or is held, plan.stopped.left)
public sealed class SideStep
{
    public string Do = "", Item = "", CountIs = "", Mode = "", At = "";
    public int Count, Slot = -1;
    public int[] Slots;
    public bool All;

    public SideStep Copy() => CopyOf(this);

    public static SideStep CopyOf(SideStep src)
    {
        if (src == null) return null;
        var copy = new SideStep();
        copy.Do = src.Do;
        copy.Item = src.Item;
        copy.CountIs = src.CountIs;
        copy.Mode = src.Mode;
        copy.At = src.At;
        copy.Count = src.Count;
        copy.Slot = src.Slot;
        copy.Slots = src.Slots != null ? (int[])src.Slots.Clone() : null;
        copy.All = src.All;
        return copy;
    }
}

// EndedGoal (Core/AIStepResult.cs) of a plan step
public sealed partial class EndedGoal
{
    // a plan step that ended without a goal of its own (it could not start, its aim already held)
    public static EndedGoal Of(PlanStep st) => st == null ? null : new EndedGoal
    {
        Do = st.Do ?? "", Item = string.IsNullOrEmpty(st.Item) || st.Item == "null" ? "" : st.Item, Mode = st.Mode ?? "", Slot = st.Slot,
        Slots = AIMaintenanceScript.CopySlots(st.Slots), All = st.All,
    };
}

// A host order the member holds, as body goal_facts.orders says it: its id, state, text, command flag, elapsed seconds, unix time, and /ai goal values (null: a chat line)
public sealed class SideOrder
{
    public int Id; public string State = ""; public string Text = ""; public bool IsCmd; public int AgoS; public long Unix; public OrderGoal Goal;

    public SideOrder Copy() => CopyOf(this);

    public static SideOrder CopyOf(SideOrder src)
    {
        if (src == null) return null;
        var copy = new SideOrder();
        copy.Id = src.Id;
        copy.State = src.State;
        copy.Text = src.Text;
        copy.IsCmd = src.IsCmd;
        copy.AgoS = src.AgoS;
        copy.Unix = src.Unix;
        copy.Goal = OrderGoal.CopyOf(src.Goal);
        return copy;
    }
}

// The last answer taken (AIPlanner.State.LastDecision): its values, drawn when a report is built
public sealed class DecisionFacts
{
    public string Decision = "", Order, Why = "";
    public IReadOnlyList<PlanStep> Steps;   // null when the answer had no plan
    public int Report;                      // report number this answer responded to
    public float At; public long Unix;

    public string Head => $"{Decision}{(Steps != null ? " " + JoinStepText(Steps) : "")}{(string.IsNullOrEmpty(Order) ? "" : $", 호스트 지시 {Order}")}";
    public string Text => $"{Head} — {Why}";

    public static IReadOnlyList<PlanStep> CopySteps(IReadOnlyList<PlanStep> src)
    {
        if (src == null) return null;
        var arr = new PlanStep[src.Count];
        for (int i = 0; i < src.Count; i++) arr[i] = PlanStep.CopyOf(src[i]);
        return Array.AsReadOnly(arr);
    }

    private static string JoinStepText(IReadOnlyList<PlanStep> steps)
    {
        if (steps == null || steps.Count == 0) return "";
        var parts = new string[steps.Count];
        for (int i = 0; i < steps.Count; i++) parts[i] = steps[i]?.Text ?? "";
        return string.Join(" → ", parts);
    }

    public DecisionFacts Copy() => CopyOf(this);

    public static DecisionFacts CopyOf(DecisionFacts src)
    {
        if (src == null) return null;
        var copy = new DecisionFacts();
        copy.Decision = src.Decision;
        copy.Order = src.Order;
        copy.Why = src.Why;
        copy.Steps = CopySteps(src.Steps);
        copy.Report = src.Report;
        copy.At = src.At;
        copy.Unix = src.Unix;
        return copy;
    }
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
        sb.Append($"\"extra\":{AIExtraGoalList.RenderJson(g.Extra, esc)},");
        return sb.ToString();
    }

    public static string PlanPart(GoalFacts g, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        string heldWhy = g.Plan != null && g.Plan.IsHeld ? AIStepResult.StoppedWhy(g.Plan.Held.Result, g.HeldIsLastEnd || ReferenceEquals(g.LastEnd, g.Plan.Held.Result), g.Unix) : null;
        string planShort = AIPlanMaterials.FormatShort(g.PlanShort);
        sb.Append($"\"plan\":{g.Plan.ReportJson(esc, heldWhy, g.LastDecision?.Report ?? 0, planShort)},");
        { string dropped = g.Dropped?.Json(esc); if (dropped != null) sb.Append($"\"plan_dropped\":{dropped},"); }
        sb.Append($"\"plan_max\":{0},");
        sb.Append(g.Orders.ReportFields(g.NowT, esc, g.LastDecision?.Report ?? 0, g.LastEnd?.Answer ?? 0)).Append(',');
        return sb.ToString();
    }

    public static string Tail(GoalFacts g, Func<string, string> esc)
    {
        var sb = new StringBuilder();
        sb.Append(g.LastDecision == null ? "\"last_decision\":null," : $"\"last_decision\":{{\"report\":{g.LastDecision.Report},\"ago_s\":{g.Unix - g.LastDecision.Unix},\"what\":\"{esc(g.LastDecision.Text)}\"}},");
        sb.Append($"\"why_ended\":\"{esc(AIStepResult.WhyEndedIn(g.LastEnd, g.Unix, g.LastDecision?.Report ?? 0))}\",");   // the last result and its reason, in full only here (an answer's why: last_decision's)
        return sb.ToString();
    }

    public static string LastAnswerRejectedValue(GoalFacts g, Func<string, string> esc)
    {
        string r = g?.LastAnswerRejected;
        if (r == null) return "null";
        return "\"" + (esc != null ? esc(r) : r) + "\"";
    }

    // ---- body goal_facts (beside the report, never in the prompt): structured goal, end, stopped plan, last decision,
    // remaining plan steps, and host order values for the bridge (Tools/ai-bridge/goalfacts.mjs).
    // No goal facts (no report built): {"v":0} — the bridge reads that as not known.
    public const int SideV = 5;

    // the plan's steps still to do as plan.next / plan.stopped.at / plan.stopped.left list them (active current step is plan_now)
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
        CountIs = st.CountIs ?? "", Mode = st.Mode ?? "", Slot = st.Slot, At = at,
        Slots = AIMaintenanceScript.CopySlots(st.Slots), All = st.All,
    };

    // the host orders the member holds (the latest and the open earlier ones), oldest first
    public static List<SideOrder> OrdersOf(AIHostOrders orders, float nowT)
    {
        var r = new List<SideOrder>();
        if (orders == null) return r;
        foreach (var o in orders.All)
            r.Add(new SideOrder
            {
                Id = o.Id,
                State = o.State ?? "",
                Text = o.Text ?? "",
                IsCmd = o.IsCmd || o.Goal != null,
                AgoS = (int)(nowT - o.At),
                Unix = o.Unix,
                Goal = OrderGoal.CopyOf(o.Goal),
            });
        return r;
    }

    public static string BridgeJson(GoalFacts g, Func<string, string> esc)
    {
        if (g == null) return "{\"v\":0}";
        string N(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string L(long n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string B(bool b) => b ? "true" : "false";
        string S(string s) => "\"" + (esc != null ? esc(s ?? "") : (s ?? "")) + "\"";
        int lastDecReport = g.LastDecision?.Report ?? 0;
        var sb = new StringBuilder();
        void AppendItems(IReadOnlyList<string> items)
        {
            sb.Append('[');
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(S(items[i]));
                }
            }
            sb.Append(']');
        }
        void AppendInts(int[] arr)
        {
            sb.Append('[');
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(N(arr[i]));
                }
            }
            sb.Append(']');
        }
        sb.Append("{\"v\":").Append(N(SideV)).Append(",\"now\":");
        if (g.Real)
        {
            sb.Append($"{{\"do\":{S(g.Do)},\"item\":{S(g.Item)},\"count\":{N(g.Count)},\"mode\":{S(g.Mode)},\"slot\":{N(g.Slot)}");
            if (g.Slots != null && g.Slots.Length > 0) { sb.Append(",\"slots\":"); AppendInts(g.Slots); }
            if (g.All) sb.Append(",\"all\":true");
            if (g.RepairSlots != null && g.RepairSlots.Length > 0) { sb.Append(",\"repair_slots\":"); AppendInts(g.RepairSlots); }
            sb.Append('}');
        }
        else sb.Append("null");
        sb.Append(",\"last\":");
        if (g.LastEnd == null) sb.Append("null");
        else
        {
            var e = g.LastEnd.Ended ?? new EndedGoal { Do = g.LastEnd.GoalDo ?? "" };
            int lastPtrRep = AIStepResult.WhyEndedPointer(g.LastEnd, g.Unix, lastDecReport, out string lastPtrPre, out string lastPtrPost);
            sb.Append($"{{\"do\":{S(e.Do)},\"item\":{S(e.Item)},\"mode\":{S(e.Mode)},\"slot\":{N(e.Slot)},\"answer_report\":{N(lastPtrRep)},\"ptr_pre\":{S(lastPtrPre)},\"ptr_post\":{S(lastPtrPost)},\"move_blocked\":{B(g.LastEnd.MoveBlocked)},\"items\":");
            AppendItems(g.LastEnd.RelatedItems);
            if (e.Slots != null && e.Slots.Length > 0) { sb.Append(",\"slots\":"); AppendInts(e.Slots); }
            if (e.All) sb.Append(",\"all\":true");
            sb.Append('}');
        }
        sb.Append(",\"stopped\":");
        if (g.Plan != null && (g.Plan.IsHeld || g.Plan.StoppedWhy != null))
        {
            var atStep = g.Plan.IsHeld ? g.Plan.HeldStep : g.Plan.StoppedAt;
            string atDo = atStep?.Do ?? "";
            string atItem = atStep == null || string.IsNullOrEmpty(atStep.Item) || atStep.Item == "null" ? "" : atStep.Item;
            int stopPtrRep = g.Plan.StoppedWhyPointer(lastDecReport, out string stopPtrPre, out string stopPtrPost);
            var heldRes = g.Plan.IsHeld ? g.Plan.Held?.Result : null;
            sb.Append($"{{\"at_do\":{S(atDo)},\"at_item\":{S(atItem)},\"answer_report\":{N(stopPtrRep)},\"ptr_pre\":{S(stopPtrPre)},\"ptr_post\":{S(stopPtrPost)},\"move_blocked\":{B(heldRes != null && heldRes.MoveBlocked)},\"items\":");
            AppendItems(heldRes?.RelatedItems);
            sb.Append('}');
        }
        else sb.Append("null");
        sb.Append(",\"plan_now\":");
        if (g.Plan != null && !g.Plan.IsHeld && g.Plan.Active && g.Plan.Current != null)
        {
            var cur = g.Plan.Current;
            string curItem = string.IsNullOrEmpty(cur.Item) || cur.Item == "null" ? "" : cur.Item;
            sb.Append($"{{\"do\":{S(cur.Do)},\"item\":{S(curItem)}}}");
        }
        else sb.Append("null");
        var recent = AIGoalCount.Recent(g.Ended, g.NowT);
        sb.Append(",\"recent_first\":");
        if (recent.Count == 0) sb.Append("null");
        else sb.Append($"{{\"do\":{S(recent[0].Do)},\"item\":{S(recent[0].Item)}}}");
        sb.Append(",\"last_decision\":");
        if (g.LastDecision == null) sb.Append("null");
        else
        {
            var ld = g.LastDecision;
            sb.Append($"{{\"report\":{N(ld.Report)},\"head\":{S(ld.Head)},\"why\":{S(ld.Why)}}}");
        }
        sb.Append(",\"plan\":[");
        if (g.Steps != null)
        {
            for (int i = 0; i < g.Steps.Count; i++)
            {
                var s = g.Steps[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"do\":{S(s.Do)},\"item\":{S(s.Item)},\"count\":{N(s.Count)},\"count_is\":{S(s.CountIs)},\"mode\":{S(s.Mode)},\"slot\":{N(s.Slot)},\"at\":{S(s.At)}");
                if (s.Slots != null && s.Slots.Length > 0) { sb.Append(",\"slots\":"); AppendInts(s.Slots); }
                if (s.All) sb.Append(",\"all\":true");
                sb.Append('}');
            }
        }
        int latestOrderId = g.Orders?.Latest != null
            ? g.Orders.Latest.Id
            : (g.SideOrders != null && g.SideOrders.Count > 0 ? g.SideOrders[g.SideOrders.Count - 1].Id : 0);
        sb.Append("],\"latest_order_id\":").Append(N(latestOrderId)).Append(",\"orders\":[");
        if (g.SideOrders != null)
        {
            for (int i = 0; i < g.SideOrders.Count; i++)
            {
                var o = g.SideOrders[i];
                if (i > 0) sb.Append(',');
                sb.Append($"{{\"id\":{N(o.Id)},\"state\":{S(o.State)},\"text\":{S(o.Text)},\"is_cmd\":{B(o.IsCmd)},\"ago_s\":{N(o.AgoS)},\"unix\":{L(o.Unix)},\"goal\":");
                if (o.Goal == null) sb.Append("null");
                else sb.Append($"{{\"do\":{S(o.Goal.Do)},\"item\":{S(o.Goal.Item)},\"count\":{N(o.Goal.Count)}}}");
                sb.Append('}');
            }
        }
        sb.Append("]}");
        return sb.ToString();
    }
}
