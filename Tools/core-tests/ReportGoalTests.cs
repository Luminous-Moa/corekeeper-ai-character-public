// ReportGoalTests — the report's goal, result, plan and order fields drawn by Core/AIReportGoal from one GoalFacts.
// RG-0: the three parts on fixed values are the golden bytes below (a running goal with and without last_ended, no goal with the last
//       end / a down goal / nothing, the step with the keep-going word, recent_ended with a row that went on past its count, a running
//       and a held plan, dropped steps, open host orders with their notes, the last decision and why_ended); the fields goal_now, step,
//       extra, plan and plan_max are also the bytes of the copy below (BeforeHead / BeforePlan: AIPlanReport.Render at 7aa3f471b).
// RG-1: every end is the one last end — a Settled result and an end outside Settle (Cleared: Replace · the same goal again · Hold · Host ·
//       Upper · Code) — and goal / last_ended / why_ended / recent_ended[0] show that end; an Orphaned result is made as before and takes
//       only the Cleared end's Shown · By · Orders; the two ends not recorded (the K3 side gather, a host store going on).
// RG-2: the shown words (Shown): a plan step's goal shows its step, a code step its mark; the key words (Step) the other modules compare stay.
// RG-3: no cut: a 300-character why in full in the ten places.
// RG-5: an ended thing's ago_s is the report's wall clock less the end's (goal, last_ended, recent_ended, last_decision).
// RG-6: an ended goal's orders (goal and last_ended "orders") = the host orders it was set with ∪ the ones its source followed just
//       before the end (before they were closed): a plan step, a host /ai goal (its end and its replace), /ai stop (read before Disable
//       closes them: orders [1]), a step that could not start (followed at Decide), an order a keep answer's follow joined while the goal
//       ran; every goal keeps its set orders; body report_unix is the report's Gather clock; a reset clears the last end and decision.
// RG-8: OutcomeWord(outcome, by) gives the words the cause sentence gave, the same as the experience record's OutcomeKo.
// RG-9: body goal_facts (AIReportGoal.BridgeJson, beside the report): the running goal, the plan's steps still to do as plan.next /
//       plan.stopped.left list them (running, stopped, held), the orders with a /ai goal's goal values, JSON; the wiring (Gather takes
//       the values, Settle keeps them, the body line sends them before report and stock, the /ai goal order keeps its goal); last, the
//       last end's values (a held plan's maintain step shown in its step's words: do, item, mode, slot), and where each end takes them.
// RG-10: an answer's why in one place: last_decision carries it; why_ended, plan.stopped.why and the order event of an end or change the
//        answer made point to it while last_decision is that answer (else the why in full); an end no answer made keeps its reason. A
//        later report (last_decision another answer): the why once — why_ended when the last end is that answer's, else the latest open
//        order of that answer; its other notes point there. A refusing hold's event line points to last_decision.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportGoalTests
{
    static string Esc(string s) { var j = JsonSerializer.Serialize(s ?? ""); return j.Substring(1, j.Length - 2); }
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static PropertyDeclarationSyntax FindProp(SyntaxNode root, string name)
        => root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name);

    // ---- the drawing before (AIPlanReport.Render at 7aa3f471b, its lines with the state read from g): only its unchanged fields are compared
    static string BeforeHead(GoalFacts g, Func<string, string> Esc)
    {
        var sb = new StringBuilder();
        float nowT = g.NowT;
        string gsrc = g.By;
        sb.Append(g.Real ? $"\"goal_now\":{{\"text\":\"{Esc(g.Text)}\",\"by\":\"{gsrc}\",\"for_s\":{(int)(nowT - g.StartTime)},\"mode\":\"{Esc(g.Mode)}\",\"second\":\"{Esc(g.Second)}\",\"where\":\"{Esc(g.Where)}\",\"count\":{g.Count},\"max_count\":{(g.MaxCount < 0 ? "null" : g.MaxCount.ToString())},\"max_order\":{(g.MaxOrder < 0 ? "null" : g.MaxOrder.ToString())}{(string.IsNullOrEmpty(g.Note) ? "" : $",\"note\":\"{Esc(g.Note)}\"")}}}," : $"\"goal_now\":{{\"text\":\"없음\",\"by\":\"{gsrc}\"}},");
        if (g.StepOk) sb.Append($"\"step\":{BeforeStepJson(g.CountIs, g.Count, g.StepHave, g.StepGot, g.StepBag, g.GatherMoreWord)},");
        else sb.Append("\"step\":null,");
        sb.Append($"\"extra\":{AIExtraGoalList.RenderJson(g.Extra, Esc)},");
        return sb.ToString();
    }
    static string BeforePlan(GoalFacts g, Func<string, string> Esc)
    {
        string hw = g.Plan != null && g.Plan.IsHeld ? AIStepResult.StoppedWhy(g.Plan.Held.Result, ReferenceEquals(g.LastEnd, g.Plan.Held.Result), g.Unix) : null;
        return $"\"plan\":{g.Plan.ReportJson(Esc, hw)},\"plan_max\":{0},";
    }
    // AIGoalCount.StepJson at 7aa3f471b (the end brace cut off and put back: C18)
    static string BeforeStepJson5(string countIs, int count, AIGoalCount.HaveResult have, long acquired, int bagNow)
    {
        long progress = AIGoalCount.Progress(countIs, have.Total, acquired);
        long left = Math.Max(0L, count - progress);
        var sb = new StringBuilder("{");
        sb.Append($"\"count_is\":\"{countIs}\",\"count\":{count},");
        if (countIs == AIGoalCount.Total)
        {
            sb.Append($"\"have\":{have.Total},");
            if (have.ChestsOn) sb.Append($"\"bag\":{have.Bag},\"chests\":{have.Chests},");
        }
        else sb.Append($"\"acquired\":{acquired},\"bag\":{bagNow},");
        if (have.Broken > 0) sb.Append($"\"broken\":{have.Broken},");
        sb.Append($"\"left\":{left},\"close\":{(AIStepRules.Close(progress, count) ? "true" : "false")}}}");
        return sb.ToString();
    }
    static string BeforeStepJson(string countIs, int count, AIGoalCount.HaveResult have, long acquired, int bagNow, string more)
    {
        string j = BeforeStepJson5(countIs, count, have, acquired, bagNow);
        if (more == null) return j;
        long over = Math.Max(0L, AIGoalCount.Progress(countIs, have.Total, acquired) - count);
        return j.Substring(0, j.Length - 1) + (more == "on" ? $",\"over\":{over}" : "") + $",\"more\":\"{more}\"}}";
    }

    // the parts as one JSON object (each part ends with ',')
    static JsonElement Obj(string parts) => JsonDocument.Parse("{" + parts.TrimEnd(',') + "}").RootElement;
    static string Field(JsonElement o, string k) => o.TryGetProperty(k, out var v) ? v.GetRawText() : null;
    static string Draw(GoalFacts g) => AIReportGoal.Head(g, Esc) + AIReportGoal.PlanPart(g, Esc) + AIReportGoal.Tail(g, Esc);

    // ---- fixed values
    const float Now = 500f; const long Unix = 1794320000;
    static StepResult Result(string step, string source, StepPath path = StepPath.Finished, float at = 470f, string detail = "요청 수량 확보 \"10/10\"", long agoS = 30)
        => AIStepResult.Decide(new StepEndIn { Path = path, Step = step, Source = source, GoalDo = "gather", Detail = detail, At = at, Unix = Unix - agoS, InPlan = true, PlanAt = 1, PlanOf = 2, DoneN = -1, GroundCut = -1, HeldCut = -1 });
    static GoalFacts Facts()
    {
        var plan = new AIPlanQueue();
        plan.Set("llm:gpt#4", new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("store", "Wood", 0, "base"), new PlanStep("home", null, 0) });
        var orders = new AIHostOrders();
        orders.Add(new HostOrder { Id = 1, Text = "@ChatGPT 나무 \"10\"개", At = 300f, State = "따름", Note = "나무 모을게" }, null);
        orders.Add(new HostOrder { Id = 2, Text = "/ai goal gather Wood 5", At = 420f, State = "받음" }, null);
        var running = new PlanStep("take", "Wood", 10, "base");
        var dropped = new PlanDroppedNote(); dropped.Set("plan", 3, new List<PlanStep> { running, new PlanStep("home", null, 0) }, running, "6개 꺼냄", "llm:gpt#2");
        var ended = new List<AIGoalCount.EndedRow>
        {
            new AIGoalCount.EndedRow { Do = "gather", Item = "CopperOre", CountIs = "total", End = "completed", Count = 5, HaveThen = 6, Got = 6, At = 400f, Unix = Unix - 100, Orders = new List<int> { 1 } },
            new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", CountIs = "more", End = "replaced", By = "craft WoodHelm 1", Count = 10, HaveThen = -1, Got = -1, At = 480f, Unix = Unix - 20, Over = 4, MoreStop = "bag" },
            new AIGoalCount.EndedRow { Do = "craft", Item = "WoodHelm", CountIs = "total", End = "blocked", Count = 1, HaveThen = 0, Got = 0, At = 490f, Unix = Unix - 10, Over = -1, MoreStop = "heal" },
        };
        return new GoalFacts
        {
            NowT = Now, Unix = Unix, Real = true, Source = "llm:gpt#4", Text = "나무(Wood) 10개 모으기", Mode = "", Second = "", Where = "", Note = "", CountIs = "total",
            Count = 10, MaxCount = 30, MaxOrder = 1, StartTime = 460.5f, By = "me",
            LastEnd = Result("store CopperOre base", "llm:gpt#3"), DownGoal = null,
            StepOk = true, StepHave = new AIGoalCount.HaveResult { Total = 7, Bag = 5, Chests = 2, ChestsOn = true, Broken = 1 }, StepGot = 3, StepBag = 5, GatherMoreWord = "on",
            Ended = ended, HaveNow = new Dictionary<string, int> { [GoalFacts.HaveKey("gather", "CopperOre")] = 9, [GoalFacts.HaveKey("gather", "Wood")] = 14 },
            Extra = new List<ExtraGoalView> { new ExtraGoalView { Item = "Stone", Count = 5, Have = 0, Filled = false, Why = "" } },
            Plan = plan, Dropped = dropped, Orders = orders,
            LastDecision = new DecisionFacts { Decision = "set", Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("store", "Wood", 0, "base") }, Order = "follow", Why = "\"나무\" 부탁", Report = 3, At = 455.2f, Unix = Unix - 45 },
        };
    }

    static void Golden(string id, GoalFacts g, string want)
    {
        string a = Draw(g);
        int k = 0; while (k < a.Length && k < want.Length && a[k] == want[k]) k++;
        Check(a == want, $"RG-0 {id}: the golden bytes{(a == want ? "" : $" — first difference at {k}: now «{a.Substring(Math.Max(0, k - 30), Math.Min(90, a.Length - Math.Max(0, k - 30)))}» want «{want.Substring(Math.Max(0, k - 30), Math.Min(90, want.Length - Math.Max(0, k - 30)))}»")}");
        var now = Obj(a); var before = Obj(BeforeHead(g, Esc) + BeforePlan(g, Esc));
        bool same = true; string diff = "";
        foreach (var key in new[] { "goal_now", "step", "extra", "plan", "plan_max" }) if (Field(now, key) != Field(before, key)) { same = false; diff += " " + key; }
        Check(same, $"RG-0 {id}: goal_now · step · extra · plan · plan_max the bytes the report drew before{(same ? "" : " — differ:" + diff)}");
        if (Environment.GetEnvironmentVariable("RG_DUMP") is string dump && dump != "") File.AppendAllText(dump, id + "\n" + a + "\n\n");
    }

    public static void Run()
    {
        Rg0(); Rg1(); Rg2(); Rg3(); Rg5(); Rg6(); Rg8(); Rg9(); Rg10(); Stage9bA21Extra();
    }

    static void Stage9bA21Extra()
    {
        // Parity between AIExtraGoalList.ReportJson and Core RenderJson(Seen(have), esc), including escaping and filled marks
        var list = new AIExtraGoalList();
        Check(AIExtraGoalList.RenderJson(null, Esc) == "[]" && AIExtraGoalList.RenderJson(list.Seen(_ => 0), Esc) == "[]",
            "9b-A21 extra 1. empty/null extra views render as []");
        list.Replace(new List<ExtraGoal>
        {
            new ExtraGoal { Item = "Wood", Count = 10, Why = "횃불 \"준비\"\n급함" },
            new ExtraGoal { Item = "TinOre", Count = 5, Why = "" },
        });
        Func<string, int> have = it => it == "Wood" ? 12 : 2;
        list.Fill(have);
        var views = list.Seen(have);
        string byList = list.ReportJson(have, Esc);
        string byRender = AIExtraGoalList.RenderJson(views, Esc);
        Check(byRender == byList
            && byRender == "[{\"item\":\"Wood\",\"count\":10,\"have\":12,\"filled\":true,\"why\":\"\\uD683\\uBD88 \\u0022\\uC900\\uBE44\\u0022\\n\\uAE09\\uD568\"},{\"item\":\"TinOre\",\"count\":5,\"have\":2,\"filled\":false,\"why\":\"\"}]",
            $"9b-A21 extra 2. RenderJson(Seen) matches ReportJson bytes (filled/unfilled/escaped): {byRender}");

        // GoalFacts.CloneSnapshot detaches Extra so mutating the draft list or live AIExtraGoalList does not change Head output
        var raw = Facts();
        var draftExtra = new List<ExtraGoalView>(views);
        raw.Extra = draftExtra;
        var snap = GoalFacts.CloneSnapshot(raw);
        string headBefore = AIReportGoal.Head(snap, Esc);
        draftExtra.Clear();
        list.Clear();
        string headAfter = AIReportGoal.Head(snap, Esc);
        Check(headBefore == headAfter && headBefore.Contains($"\"extra\":{byRender},"),
            "9b-A21 extra 3. GoalFacts.CloneSnapshot detaches Extra values from caller list and live AIExtraGoalList");

        // Producer wiring: AIPlanner.GoalFactsGather passes Extra values, Core/AIReportGoal renders via AIExtraGoalList.RenderJson
        var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var rg = RoslynRules.Parse("Core/AIReportGoal.cs");
        Check(RoslynRules.HasCall(gf, "ExtraReportFacts") && !RoslynRules.HasIdentifier(gf, "ExtraReportJson")
            && RoslynRules.FindMethod(pl, "ExtraReportFacts") != null && !RoslynRules.HasIdentifier(pl, "ExtraReportJson")
            && RoslynRules.HasCall(rg, "AIExtraGoalList.RenderJson") && !RoslynRules.HasIdentifier(rg, "ExtraJson"),
            "9b-A21 extra 4. GoalFactsGather hands over ExtraGoalView values via ExtraReportFacts and Core/AIReportGoal renders via AIExtraGoalList.RenderJson");
    }

    static void Rg0()
    {
        var g = Facts();
        Golden("running goal, the last end another source's (last_ended), step with more on, recent_ended with two past-count rows, plan, dropped, orders, decision", g, G0);
        g = Facts(); g.LastEnd = Result(g.Text, "llm:gpt#4", at: 470f); Golden("running goal, its own source's end after it started (last_ended: only a same-goal replace in its frame is hidden)", g, G1);
        g = Facts(); g.LastEnd = Result(g.Text, "llm:gpt#4", at: 400f); Golden("running goal, its own source's end before it started (last_ended)", g, G2);
        g = Facts(); g.GatherMoreWord = "ready"; g.CountIs = "more"; g.StepHave.Broken = 0; Golden("step count_is more, more ready", g, G3);
        g = Facts(); g.GatherMoreWord = null; g.StepHave.ChestsOn = false; Golden("step without the keep-going word", g, G4);
        g = Facts(); g.StepOk = false; g.Ended = new List<AIGoalCount.EndedRow>(); Golden("no step, no ended rows", g, G5);
        g = Facts(); g.Real = false; g.By = "none"; Golden("no goal: the last end as goal", g, G6);
        g = Facts(); g.Real = false; g.By = "none"; g.DownGoal = "구리 광석(CopperOre) 5개 모으기"; Golden("no goal: a down report's goal", g, G7);
        g = Facts(); g.Real = false; g.By = "none"; g.LastEnd = null; g.LastDecision = null; g.Dropped = new PlanDroppedNote(); Golden("nothing: no last end, no decision, no dropped steps", g, G8);
        g = Facts(); g.LastEnd = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, detail: "나무가 \"안\" 보임"); g.Plan.Hold(g.LastEnd, 480f); g.Note = "짧은 가방"; g.MaxCount = -1; g.MaxOrder = -1;
        Golden("a held plan and its why, a goal note, no ceiling", g, G9);
        g = Facts(); g.Plan = new AIPlanQueue(); g.Orders = new AIHostOrders(); Golden("no plan, no orders", g, G10);
        // the notes: an answer's (the last decision's: a pointer; an older one's: its why in full) and a result's (its words drawn now)
        g = Facts();
        AIHostOrders.Change(g.Orders.Find(1), "미룸", OrderNoteValue.OfAnswer(2, "체력이 낮아 기지부터"), "defer", null);
        AIHostOrders.Change(g.Orders.Find(2), "따름", OrderNoteValue.OfAnswer(3, "나무부터 모을게"), "follow", null);
        Golden("host orders: an older answer's note (its why), the last decision's answer (a pointer)", g, G11);
        g = Facts(); var blocked = Result("store Wood base", "llm:gpt#4", StepPath.ExecBlocked, detail: "넣을 상자 없음");
        g.Orders.Find(1).Source = "llm:gpt#4"; g.Orders.GoalEnded("llm:gpt#4", false, blocked, null);
        Golden("host order stuck by a result: its note is the result's words", g, G12);
        // an end outside Settle: a replace by another answer (shown), the same goal set again by the same source in the same frame (not shown)
        g = Facts(); g.LastEnd = AIStepResult.Cleared("replaced", EndBy.Replace, "새 목표: 나무(Wood) 10개 모으기", "gather CopperOre 5", "llm:gpt#3", 460.5f, Unix - 40, new[] { 1 });
        Golden("running goal over a replaced one (Cleared, another source)", g, G13);
        g = Facts(); g.LastEnd = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#4", 460.5f, Unix - 40, null); g.LastEnd.SameAgain = true;
        Golden("the same goal set again by the same source in the same frame (no last_ended)", g, G14);
    }

    // ---- RG-1: every end is the one last end
    static void Rg1()
    {
        // the Cleared result of each end outside Settle: its word by who ended it, no trigger, no hold, its sentence in full
        var cases = new (EndBy by, string outcome, string why, string word)[]
        {
            (EndBy.Replace, "replaced", "새 목표: 구리 광석(CopperOre) 5개 모으기", "다른 목표로 바뀜"),
            (EndBy.Replace, "replaced", "같은 목표를 다시 받음", "다른 목표로 바뀜"),
            (EndBy.Hold, "cancelled", "체력이 낮아 기지부터", "내려놓음(hold)"),
            (EndBy.Host, "cancelled", "/ai stop", "호스트가 취소"),
            (EndBy.Host, "cancelled", "/ai goal 없음", "호스트가 취소"),
            (EndBy.Upper, "cancelled", "새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "코드가 바꿈"),
            (EndBy.Code, "cancelled", "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", "코드가 바꿈"),
        };
        foreach (var c in cases)
        {
            var r = AIStepResult.Cleared(c.outcome, c.by, c.why, "gather Wood 10 (코드: 맡기기)", "llm:gpt#4", 470f, Unix - 12, new[] { 2 });
            var g = Facts(); g.Real = false; g.By = "none"; g.LastEnd = r;
            g.Ended = new List<AIGoalCount.EndedRow> { new AIGoalCount.EndedRow { Do = "gather", Item = "Wood", CountIs = "total", End = c.outcome, Count = 10, HaveThen = 3, Got = 3, At = 470f, Unix = Unix - 12 } };
            var o = Obj(Draw(g));
            string why = o.GetProperty("why_ended").GetString(), goal = o.GetProperty("goal").GetProperty("text").GetString();
            long ago = o.GetProperty("goal").GetProperty("ago_s").GetInt64(), recentAgo = o.GetProperty("recent_ended")[0].GetProperty("ago_s").GetInt64();
            Check(r.Path == StepPath.Cleared && r.Word == c.word && r.Trigger == null && !r.Holds && !r.GoesOn && r.What == c.why && r.By == c.by && r.Orders.Length == 1 && r.Shown == "gather Wood 10 (코드: 맡기기)"
                  && goal == r.Shown && why == $"{c.word} · {AIClockWords.Rel(Unix - 12, Unix)} — {c.why}" && ago == 12 && recentAgo == 12 && o.GetProperty("recent_ended")[0].GetProperty("end").GetString() == c.outcome,
                $"RG-1 Cleared {c.by} ({c.why}): goal · why_ended · recent_ended[0] the same end ({goal} / {why} / {ago}s, {recentAgo}s)");
        }
        // a Settled result is the last end too; last_ended beside a running goal shows the end before it, not its own
        {
            var g = Facts(); var settled = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, at: 450f, detail: "나무가 안 보임", agoS: 50);
            g.LastEnd = settled; var o = Obj(Draw(g));
            Check(o.GetProperty("last_ended").GetProperty("text").GetString() == "gather Wood 10" && o.GetProperty("why_ended").GetString() == $"막힘 · {AIClockWords.Rel(Unix - 50, Unix)} — 나무가 안 보임",
                "RG-1 Settle: the last end shown as last_ended · why_ended");
            // a held plan beside a running goal of the same source that started before the block (g.source llm:gpt#4, startTime 460.5,
            // the held result's At 470): shown as before (only the same goal received again by the same source in its frame is hidden)
            g = Facts(); g.LastEnd = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, at: 470f, detail: "나무가 안 보임"); g.Plan.Hold(g.LastEnd, 480f);
            o = Obj(Draw(g));
            Check(o.TryGetProperty("last_ended", out var le) && le.GetProperty("text").GetString() == "gather Wood 10" && le.GetProperty("source").GetString() == "llm:gpt#4",
                "RG-1 held plan: its blocked step shows as last_ended beside a goal of the same source (same source, after the start: shown as before)");
            var same = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#4", 460.5f, Unix, null); same.SameAgain = true;
            var other = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#3", 460.5f, Unix, null); other.SameAgain = true;
            var before = AIStepResult.Cleared("replaced", EndBy.Replace, "같은 목표를 다시 받음", "나무(Wood) 10개 모으기", "llm:gpt#4", 400f, Unix, null); before.SameAgain = true;
            bool Shows(StepResult r) { var f = Facts(); f.LastEnd = r; return Obj(Draw(f)).TryGetProperty("last_ended", out _); }
            Check(!Shows(same) && Shows(other) && Shows(before), "RG-1 hidden only: the same goal received again by the same source in its frame (another source, an earlier frame: shown)");
        }
        // an Orphaned result: made as before (path, reason, word, trigger, hold), then it takes only the Cleared end's Shown · By · Orders
        {
            var x = new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "목표가 계획 밖에서 지워짐", ClearedOutcome = "cancelled", ClearedCls = "",
                EndWhy = "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", ClearedBy = EndBy.Code, InPlan = true, PlanAt = 2, PlanOf = 3, DoneN = -1, GroundCut = -1, HeldCut = -1 };
            var o = AIStepResult.Decide(x);
            bool before = o.Path == StepPath.Orphaned && o.What == "목표가 계획 밖에서 지워짐" && o.Word == "코드가 바꿈" && o.Trigger == "plan_step_failed" && o.Holds && !o.GoesOn && o.Outcome == "cancelled" && o.Step == "gather Wood 10";
            var cleared = AIStepResult.Cleared("cancelled", EndBy.Code, x.EndWhy, "gather Wood 10 (코드: 준비)", "llm:gpt#4", 470f, Unix - 5, new[] { 1, 3 });
            AIStepResult.TakeCleared(o, cleared);
            Check(before && o.Path == StepPath.Orphaned && o.What == "목표가 계획 밖에서 지워짐" && o.Word == "코드가 바꿈" && o.Trigger == "plan_step_failed" && o.Holds && o.Step == "gather Wood 10"
                  && o.Shown == cleared.Shown && o.By == EndBy.Code && o.Orders.Length == 2,
                "RG-1 Orphaned: the result as before (path · what · word · trigger · holds · step), Shown · By · Orders from the Cleared end");
            var host = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "home", Source = "llm:gpt#4", Detail = "목표가 계획 밖에서 지워짐", ClearedOutcome = "cancelled", ClearedBy = EndBy.Host, DoneN = -1, GroundCut = -1, HeldCut = -1 });
            var none = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "home", Source = "llm:gpt#4", Detail = "목표가 계획 밖에서 지워짐", DoneN = -1, GroundCut = -1, HeldCut = -1 });
            Check(host.Word == "호스트가 취소" && none.Word == "막힘" && none.Outcome == "blocked", "RG-1 Orphaned word by who cleared it (Host: 호스트가 취소), not mine: 막힘 as before");
        }
        // the wiring: the ends outside Settle go to NoteCleared (ClearGoal without a result, SetGoal over a running goal); Settle's go to
        // RecordLast; the Orphaned takeover only of the end that is still the last; HeldWhy compares the last end
        var goals = RoslynRules.Parse("AIGoals.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var coreGoal = RoslynRules.Parse("Core/AIReportGoal.cs");
        var resetEnded = RoslynRules.FindMethod(goals, "ResetEnded");
        var clearGoal = RoslynRules.FindMethod(goals, "ClearGoal", null, 1);
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.NoteCleared"));
        var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
        var decideNow = RoslynRules.FindMethod(sr, "DecideNow");
        var settle = RoslynRules.FindMethod(sr, "Settle");
        var plReset = RoslynRules.FindMethod(pl, "Reset");
        Check(RoslynRules.HasIdentifier(goals, "LastCleared")
              && RoslynRules.HasMemberAccess(resetEnded, "S.LastCleared") && RoslynRules.HasCall(resetEnded, "S.Ended.Clear"),
            "RG-1 wiring: AIGoals.LastCleared is stored per member in AIGoals.State and cleared by ResetEnded");
        bool setGoalOrder = RoslynRules.OrderOk(setGoal,
            n => RoslynRules.CallSpan(n, "AIPlanner.NoteCleared"),
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            });
        Check(RoslynRules.HasCall(clearGoal, "AIPlanner.NoteCleared") && setGoalOrder
              && RoslynRules.HasCall(setGoal, "AIPlanner.IsAnswerSource"),
            "RG-1 wiring: ClearGoal without a result and SetGoal over a running goal (before it is replaced) record the end (NoteCleared)");
        Check(RoslynRules.HasCall(noteCleared, "K3SideOwns") && RoslynRules.HasAssignmentTo(noteCleared, "r.SameAgain")
              && RoslynRules.HasAssignmentTo(sr, "LastEnd")
              && RoslynRules.HasCall(noteCleared, "AIStepResult.Cleared") && RoslynRules.HasCall(noteCleared, "AIStepResult.OrdersOf")
              && RoslynRules.HasCall(decideNow, "AIStepResult.TakeCleared")
              && RoslynRules.HasCall(coreGoal, "ReferenceEquals") && RoslynRules.HasMemberAccess(coreGoal, "g.LastEnd")
              && !sr.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv => RoslynRules.MatchesCall(inv, "ReferenceEquals") && RoslynRules.HasMemberAccess(inv.ArgumentList, "S.Last")),
            "RG-1 wiring: NoteCleared (not the K3 side gather; the step's words or the goal's), RecordLast writes the last end, the Orphaned takeover, heldWhy on the last end");
        bool settleOrder = RoslynRules.OrderOk(settle,
            n => RoslynRules.CallSpan(n, "K3SideOwns"),
            n => RoslynRules.CallSpan(n, "HostStoreGoOn"),
            n => RoslynRules.CallSpan(n, "RunSteps"));
        var k3File = RoslynRules.Parse("AIPlanner.CraftK3.cs");
        Check(settleOrder && RoslynRules.HasCall(goals, "ClearGoal")
              && RoslynRules.HasCall(k3File, "AIGoals.ClearGoal") && RoslynRules.HasMemberAccess(k3File, "EndBy.Code"),
            "RG-1 the two ends not recorded (named exceptions): the K3 side gather (no result, no By, NoteCleared skips K3SideOwns) and a host store going on (Settle returns before RecordLast)");
        // who ended it, at each ClearGoal without a result
        var cmds = RoslynRules.Parse("AIBody.Commands.cs");
        var mats = RoslynRules.Parse("AIPlanner.Materials.cs");
        var cask = RoslynRules.Parse("AIPlanner.CraftAsk.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        Check(RoslynRules.HasCall(cmds, "AIBrain.ClearGoal") && RoslynRules.HasMemberAccess(cmds, "EndBy.Host")
              && RoslynRules.HasStringLiteral(goals, "/ai goal 없음", false) && RoslynRules.HasMemberAccess(goals, "EndBy.Host")
              && RoslynRules.HasMemberAccess(pl, "EndBy.Hold") && RoslynRules.HasMemberAccess(pl, "EndBy.Upper")
              && RoslynRules.HasMemberAccess(mats, "EndBy.Upper") && RoslynRules.HasMemberAccess(mats, "EndBy.Code")
              && RoslynRules.CountMemberAccess(cask, "EndBy.Code") >= 2
              && RoslynRules.HasMemberAccess(share, "EndBy.Code")
              && RoslynRules.HasAssignmentTo(pl, "ClearedBy"),
            "RG-1 By at every ClearGoal without a result: Host (/ai stop, /ai goal 없음) · Hold · Upper (two) · Code (four); the Orphaned result reads it from LastCleared");
        Check(RoslynRules.HasAssignmentTo(plReset, "S.LastEnd") && RoslynRules.HasAssignmentTo(plReset, "S.LastDecision") && RoslynRules.HasCall(plReset, "S.Orders.Clear"),
            "RG-1 a reset clears the last end and the last decision with the last result");
    }

    // ---- RG-2: the shown words and the key words
    static void Rg2()
    {
        StepEndIn In(StepPath p, string step, bool fromGoal, string goalStep) => new StepEndIn { Path = p, Step = step, Source = "llm:gpt#4", GoalDo = "gather", InPlan = true, PlanAt = 1, PlanOf = 2, FromGoal = fromGoal, GoalStep = goalStep, Detail = "d", DoneN = -1, GroundCut = -1, HeldCut = -1 };
        var done = AIStepResult.Decide(In(StepPath.Finished, "나무(Wood) 10개 모으기", true, "gather Wood 10"));
        var code = AIStepResult.Decide(In(StepPath.Finished, "기지 상자에 Wood 보관", true, "store Wood base (코드: 맡기기)"));
        var off = AIStepResult.Decide(In(StepPath.Finished, "나무(Wood) 10개 모으기", true, ""));
        var cannot = AIStepResult.Decide(In(StepPath.CannotStart, "craft CopperHelm 1", false, null));
        var marked = AIStepResult.Decide(In(StepPath.Finished, "store CopperOre base (미룸)", false, null));
        Check(done.Shown == "gather Wood 10" && done.Step == "나무(Wood) 10개 모으기" && code.Shown == "store Wood base (코드: 맡기기)" && off.Shown == off.Step
              && cannot.Shown == "craft CopperHelm 1" && marked.Shown == "store CopperOre base (미룸)",
            "RG-2 Shown: a plan step's goal shows its step (with the code's mark), a goal outside a plan its words; StepCannotStart / StepMet / OnGoalEnded keep their words and marks; Step (the key) is the end path's");
        Check(AIStepResult.EventLine(done, false) == "계획 1/2단계 완료: gather Wood 10" && AIStepResult.OrderNote(done) == "gather Wood 10 완료(계획 1/2단계)",
            "RG-2 events and host_order.note read Shown");
        // a plan step that ended without its goal (it could not start, its aim already held): its words with the code's mark, as other ends show it
        var x0 = In(StepPath.CannotStart, "store Wood base", false, null); x0.Shown = "store Wood base (코드: 맡기기)";
        var marked0 = AIStepResult.Decide(x0);
        Check(marked0.Shown == "store Wood base (코드: 맡기기)" && marked0.Step == "store Wood base" && AIStepResult.EventLine(marked0, false) == "계획 1/2단계 막힘: store Wood base (코드: 맡기기)" && AIStepResult.OrderNote(marked0) == "store Wood base (코드: 맡기기) 막힘(계획 1/2단계)",
            "RG-2 a step that could not start / was met already: Shown its words with the code's mark (StepShown), Step the key words");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var smelt = RoslynRules.Parse("AISmelt.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        var cask = RoslynRules.Parse("AIPlanner.CraftAsk.cs");
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.StepTextOf"));
        var stepShown = RoslynRules.FindMethod(sr, "StepShown");
        var stepTextOf = RoslynRules.FindMethod(sr, "StepTextOf");
        bool stepTextBeforeAssign = RoslynRules.OrderOk(setGoal,
            n => RoslynRules.CallSpan(n, "AIPlanner.StepTextOf"),
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            });
        Check(RoslynRules.HasMemberAccess(goals, "Goal.stepText") && RoslynRules.HasCall(pl, "StepShown")
              && stepTextBeforeAssign
              && RoslynRules.HasCall(stepShown, "AIPlanCode.ReportMark") && RoslynRules.HasCall(stepTextOf, "StepShown")
              && RoslynRules.HasCall(cask, "SetGoalFrom"),
            "RG-2 stepText: a goal set for the plan takes the plan's step now (StartMovedStep's SetGoalFrom too), ApplyStepExtras the step it started; EndIn carries it");
        // the key words: the modules that compare the step's words get Step (the goal's text), as before
        Check(RoslynRules.HasCall(sr, "AISmelt.UnusedAfterStep") && RoslynRules.HasCall(sr, "OverlapPutDone") && RoslynRules.HasCall(sr, "ShareAfterDone")
              && RoslynRules.HasAssignmentTo(smelt, "s.unusedText") && RoslynRules.HasMemberAccess(smelt, "s.unusedText")
              && RoslynRules.HasMemberAccess(smelt, "s.putDoneText") && RoslynRules.HasMemberAccess(smelt, "s.owedText")
              && RoslynRules.HasCall(share, "AISmelt.OwedAfterStep") && RoslynRules.HasCall(share, "PickupAfterDone"),
            "RG-2 key words: PauseNow (N7) · OverlapPutDone (G2) · ShareAfterDone (OwedAfterStep · PickupAfterDone) get r.Step, compared with the goal's text as before");
    }

    // ---- RG-3: no cut in the ten places
    static void Rg3()
    {
        string w300 = new string('가', 150) + new string('b', 150);
        // host_order.note: an answer's why (not the last decision's) in full
        var orders = new AIHostOrders(); var o = new HostOrder { Id = 1, Text = "x", At = 0f, State = "받음" }; orders.Add(o, null);
        orders.ApplyAnswer("defer", null, "host_said", 1, false, OrderNoteValue.OfAnswer(7, w300), w300, null, null);
        Check(orders.ReportFields(0f, s => s, 8).Contains($"\"note\":\"네 지난 답(보고 #7)의 까닭: {w300}\"") && orders.ReportFields(0f, s => s, 7).Contains("\"note\":\"보고 #7 답 — 까닭은 last_decision\""),
            "RG-3 host_order.note: the answer's why in full with source prefix (another answer is the last decision), a pointer when it is the last decision's");
        // last_decision: the why in full
        var d = new DecisionFacts { Decision = "keep", Why = w300, Report = 7, Unix = Unix };
        var g = Facts(); g.LastDecision = d;
        Check(Obj(Draw(g)).GetProperty("last_decision").GetProperty("what").GetString() == "keep — " + w300, "RG-3 last_decision: the why in full");
        // plan.stopped.why of a plan a hold stopped, why_ended of a hold / a skipped soft step / an empty take / a skipped chest
        var q = new AIPlanQueue(); q.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1) }); q.Stop("hold: " + w300);
        Check(q.ReportJson(s => s).Contains("hold: " + w300), "RG-3 plan.stopped.why: the hold's why in full");
        var hold = AIStepResult.Cleared("cancelled", EndBy.Hold, w300, "gather Wood 1", "llm:a#1", 0f, Unix, null);   // the hold's Said: its why without the record's head
        var soft = AIStepResult.Decide(new StepEndIn { Path = StepPath.SoftFail, Step = "store Wood base (코드: 맡기기)", Detail = "맡기기 건너뜀 — " + w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        var empty = AIStepResult.Decide(new StepEndIn { Path = StepPath.EmptyPass, Step = "take Wood 1", Detail = w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        var chest = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "store Wood base (상자 건너뜀)", Detail = "상자 건너뜀 — " + w300, DoneN = -1, GroundCut = -1, HeldCut = -1 });
        Check(AIStepResult.WhyEnded(hold, Unix).EndsWith(" — " + w300, StringComparison.Ordinal) && !AIStepResult.WhyEnded(hold, Unix).Contains(ExpRun.UpperHoldWhy) && AIStepResult.WhyEnded(soft, Unix).EndsWith("건너뜀 — " + w300, StringComparison.Ordinal)
              && AIStepResult.WhyEnded(empty, Unix).EndsWith(w300, StringComparison.Ordinal) && AIStepResult.WhyEnded(chest, Unix).EndsWith("상자 건너뜀 — " + w300, StringComparison.Ordinal),
            "RG-3 why_ended: a hold's, a skipped soft step's, an empty take's and a skipped chest's reason in full");
        // the ten places in the source: no Trim left on them
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var share = RoslynRules.Parse("AIPlanner.Share.cs");
        var cs = RoslynRules.Parse("AIPlanner.ChestSort.cs");
        var setOrder = RoslynRules.FindMethod(pl, "SetOrder");
        var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
        var addOrderEv = RoslynRules.FindMethod(sr, "AddOrderEvent");
        var softSkip = RoslynRules.FindMethod(share, "SoftSkip");
        bool noTrimIn(SyntaxNode node) => !RoslynRules.HasCall(node, "Trim");
        Check(RoslynRules.HasCall(setOrder, "AIHostOrders.Change") && noTrimIn(setOrder)
              && RoslynRules.HasCall(pl, "OrderNoteValue.OfAnswer")
              && RoslynRules.HasCall(applyHold, "AIHostOrders.Change") && RoslynRules.HasCall(applyHold, "S.Plan.Stop")
              && RoslynRules.HasCall(applyHold, "AIGoals.ClearGoal") && noTrimIn(applyHold)
              && RoslynRules.HasCall(pl, "AddOrderEvent")
              && RoslynRules.HasCall(addOrderEv, "EventRecord.FromOrderChanged") && noTrimIn(addOrderEv)
              && RoslynRules.HasCall(softSkip, "AIPlanShare.Label") && noTrimIn(softSkip)
              && RoslynRules.HasMemberAccess(share, "StepPath.EmptyPass") && RoslynRules.HasStringLiteral(share, "빈손 꺼내기")
              && RoslynRules.HasCall(cs, "AIChestSort.FormatPlace") && noTrimIn(cs),
            "RG-3 the ten places of 2-5 carry their words whole (no Trim)");
    }

    // ---- RG-5: one wall clock for the ended things
    static void Rg5()
    {
        var g = Facts(); g.Real = false; g.By = "none";
        g.LastEnd = Result("store CopperOre base", "llm:gpt#3", at: 100f, agoS: 42);   // its realtime says 400 s ago, its wall clock 42
        g.LastDecision.Unix = Unix - 77; g.LastDecision.At = 1f;
        g.Ended[2].Unix = Unix - 9; g.Ended[2].At = 10f;
        var o = Obj(Draw(g));
        Check(o.GetProperty("goal").GetProperty("ago_s").GetInt64() == 42 && o.GetProperty("last_decision").GetProperty("ago_s").GetInt64() == 77 && o.GetProperty("recent_ended")[0].GetProperty("ago_s").GetInt64() == 9,
            "RG-5 goal (ended), last_decision and recent_ended: ago_s = the report's unix − the end's unix (not the realtime)");
        g = Facts(); g.LastEnd = Result("store CopperOre base", "llm:gpt#3", at: 100f, agoS: 42); o = Obj(Draw(g));
        Check(o.GetProperty("last_ended").GetProperty("ago_s").GetInt64() == 42, "RG-5 last_ended: the same wall clock");
    }

    // ---- RG-6: an ended goal's orders = the orders it was set with ∪ the ones its source followed just before the end
    static void Rg6()
    {
        const string Src4 = "llm:gpt#4";
        int[] Ids(AIHostOrders o, string src) => o.Carried(src).ConvertAll(h => h.Id).ToArray();
        string Join(int[] a) => string.Join(",", a ?? new int[0]);
        string Field(GoalFacts g, string key) { var o = Obj(Draw(g)); return o.TryGetProperty(key, out var f) && f.TryGetProperty("orders", out var v) ? v.GetRawText() : null; }
        GoalFacts Ended(StepResult r) { var g = Facts(); g.Real = false; g.By = "none"; g.LastEnd = r; return g; }
        GoalFacts Beside(StepResult r) { var g = Facts(); g.LastEnd = r; return g; }
        HostOrder Order(AIHostOrders l, int id, string text, string state, string src) { var o = new HostOrder { Id = id, Text = text, At = 300f + id, State = state, Source = src }; l.Add(o, null); return o; }
        StepResult EndOf(StepPath path, string step, int[] set, int[] carried, string goalStep = "gather Wood 10")
            => AIStepResult.Decide(new StepEndIn { Path = path, Step = step, Source = Src4, GoalDo = "gather", Detail = "요청 수량 확보", FromGoal = path != StepPath.CannotStart, GoalStep = path != StepPath.CannotStart ? goalStep : null,
                                                   GoalOrders = set, Carried = carried, At = 470f, Unix = Unix - 30, InPlan = true, PlanAt = 1, PlanOf = 2, DoneN = -1, GroundCut = -1, HeldCut = -1 });

        Check(Join(AIStepResult.OrdersOf(new[] { 3, 1 }, new[] { 1, 4 }, null)) == "1,3,4" && AIStepResult.OrdersOf().Length == 0 && AIStepResult.OrdersOf(null, null).Length == 0,
            "RG-6 OrdersOf: every id of the lists once, the oldest first; none given: []");
        var journal = RoslynRules.FindMethod(RoslynRules.Parse("AIWText.cs"), "FieldsOfLocked");
        Check(RoslynRules.Compact(journal).Contains("!(fi.DeclaringType==typeof(AIGoal)&&fi.Name==nameof(AIGoal.ordersBeforeTransfer))"),
            "RG-6 the scene journal excludes the transient goal field");
        var memoryKeys = new[] { "ordersBeforeTransfer", "ordersSet", "ordersEnd", "orders_set", "orders_end" };
        bool NoMemoryKeys(string text) => !memoryKeys.Any(key => text.Contains(key, StringComparison.OrdinalIgnoreCase));
        foreach (string file in new[] { "Core/AIReportGoal.cs", "Core/AIStepResult.cs" })
            Check(NoMemoryKeys(RoslynRules.Compact(RoslynRules.Parse(file))), "RG-6 " + file + " keeps memory-only keys out of its data and renderers");

        // a plan step: the plan's source followed order #1 when the step's goal was set and still at its end; Settle's OrderNote closes it after
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = Ids(l, Src4);
            var r = EndOf(StepPath.ExecBlocked, "나무(Wood) 10개 모으기", set, Ids(l, Src4));
            l.GoalEnded(Src4, false, r, null);
            Check(Join(r.Orders) == "1" && l.Find(1).State == "막힘" && Ids(l, Src4).Length == 0 && Field(Ended(r), "goal") == "[1]" && Field(Beside(r), "last_ended") == "[1]",
                $"RG-6 a plan step: its result's orders [1] (set ∪ at Decide), kept after Settle closes the order; goal (ended) and last_ended carry them ({Field(Ended(r), "goal")})");
        }
        // a host /ai goal: set with its own order; ended by a result, and replaced by the next /ai goal (the end is recorded before OnHostGoal stops the order)
        {
            var l = new AIHostOrders(); Order(l, 5, "/ai goal gather Wood 5", "따름", "host");
            int[] set = Ids(l, "host");
            var done = AIStepResult.Decide(new StepEndIn { Path = StepPath.Finished, Step = "나무(Wood) 5개 모으기", Source = "host", FromGoal = true, GoalStep = "", GoalOrders = set, Carried = Ids(l, "host"), At = 470f, Unix = Unix - 30, DoneN = -1, GroundCut = -1, HeldCut = -1 });
            var replaced = AIStepResult.Cleared("replaced", EndBy.Replace, "새 목표: 구리 광석(CopperOre) 5개 모으기", "나무(Wood) 5개 모으기", "host", 470f, Unix - 30, AIStepResult.OrdersOf(set, Ids(l, "host"), null));
            AIHostOrders.Change(l.Find(5), "멈춤", "호스트가 새 /ai goal로 바꿈", "host /ai goal", null);   // OnHostGoal, after the end was recorded
            var goals = RoslynRules.Parse("AIGoals.cs");
            var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.OnHostGoal"));
            bool notedBeforeHost = RoslynRules.OrderOk(setGoal,
                n => RoslynRules.CallSpan(n, "AIPlanner.NoteCleared"),
                n => RoslynRules.CallSpan(n, "AIPlanner.OnHostGoal"));
            Check(Join(set) == "5" && Join(done.Orders) == "5" && Join(replaced.Orders) == "5" && Field(Ended(done), "goal") == "[5]" && Field(Beside(replaced), "last_ended") == "[5]" && notedBeforeHost,
                "RG-6 a host /ai goal: its order #5 on its end and on its replace (SetGoal records the end before OnHostGoal stops the order)");
        }
        // /ai stop: Disable closes every open order (멈춤) before the goal is cleared — the stop reads them first and passes them on
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = new int[0];   // the goal was set before the order was followed (a keep answer's follow): only the end reads it
            int[] before = Ids(l, Src4);
            string owed = null, endedSrc = null; bool next = false, watch = false;
            var stopRes = AIPlanStop.Apply(new AIPlanQueue(), l, "/ai stop", null, ref owed, ref endedSrc, ref next, ref watch, out bool stopAny);
            string ev = stopAny ? AIPlanStop.EventText(stopRes.Why, stopRes.ClosedIds, stopRes.HadPlan) : null;
            int[] after = Ids(l, Src4);
            var lost = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, null));
            var r = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, before));
            Check(ev != null && l.Find(1).State == "멈춤" && after.Length == 0 && lost.Orders.Length == 0 && Join(r.Orders) == "1" && Field(Ended(r), "goal") == "[1]" && r.Word == "호스트가 취소",
                $"RG-6 /ai stop: read after Disable the orders are [] (closed); read before it the end carries orders [1] ({Field(Ended(r), "goal")})");
            var cmds = RoslynRules.Parse("AIBody.Commands.cs");
            var goals = RoslynRules.Parse("AIGoals.cs");
            var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
            var stopCmd = cmds.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => RoslynRules.HasCall(m, "AIPlanner.Disable"));
            bool stopOrder = RoslynRules.OrderOk(stopCmd,
                n => RoslynRules.CallSpan(n, "AIPlanner.CarriedIds"),
                n => RoslynRules.CallSpan(n, "AIPlanner.Disable"),
                n => RoslynRules.CallSpan(n, "AIBrain.ClearGoal"));
            var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
            var carriedIds = RoslynRules.FindMethod(sr, "CarriedIds");
            Check(stopOrder && RoslynRules.HasCall(goals, "AIPlanner.NoteCleared")
                  && RoslynRules.HasCall(noteCleared, "AIStepResult.OrdersOf")
                  && RoslynRules.HasCall(carriedIds, "S.Orders.Carried"),
                "RG-6 /ai stop wiring: the orders read before Disable, passed in GoalEnd.Orders to ClearGoal, NoteCleared adds them to the set ones and the ones followed now");
        }
        // a step that could not start: no goal ran — the orders its source followed at Decide
        {
            var l = new AIHostOrders(); Order(l, 3, "@ChatGPT 상자에 넣어", "따름", Src4);
            var r = EndOf(StepPath.CannotStart, "store Wood base", null, Ids(l, Src4));
            var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var decideNow = RoslynRules.FindMethod(sr, "DecideNow");
            var scs = RoslynRules.FindMethod(pl, "StepCannotStart");
            Check(Join(r.Orders) == "3" && r.Shown == "store Wood base" && Field(Ended(r), "goal") == "[3]"
                  && RoslynRules.HasAssignmentTo(decideNow, "x.Carried") && RoslynRules.HasCall(decideNow, "CarriedIds")
                  && RoslynRules.HasCall(scs, "DecideNow") && RoslynRules.HasMemberAccess(scs, "StepPath.CannotStart"),
                "RG-6 a step that could not start: the orders followed at Decide (DecideNow reads them for every result)");
        }
        // an order a keep answer's follow joined while the goal ran: bound through ApplyAnswer + BindKeepFollow (never manually assigned)
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = Ids(l, Src4);
            var joined = Order(l, 4, "@ChatGPT 돌도 챙겨", "받음", "");
            l.ApplyAnswer("follow", null, "host_said", 4, false, OrderNoteValue.OfAnswer(6, "나무와 함께"), "keep follow", null, null, out var expFollow);
            bool bound = l.BindKeepFollow(expFollow, HeldAnswerOutcome.NotHandled, Src4, null, null);
            var r = EndOf(StepPath.Finished, "나무(Wood) 10개 모으기", set, Ids(l, Src4));
            var held = AIStepResult.Cleared("cancelled", EndBy.Hold, "체력이 낮아 기지부터", "gather Wood 10", Src4, 470f, Unix - 30, AIStepResult.OrdersOf(set, Ids(l, Src4), null));
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
            bool clearBeforePutOff = RoslynRules.OrderOk(applyHold,
                n => RoslynRules.CallSpan(n, "AIGoals.ClearGoal"),
                n => RoslynRules.CallSpan(n, "S.Orders.PutOff"));
            Check(bound && joined.Source == Src4 && Join(set) == "1" && Join(r.Orders) == "1,4" && Join(held.Orders) == "1,4" && Field(Beside(r), "last_ended") == "[1,4]" && clearBeforePutOff,
                $"RG-6 an order followed while the goal ran (keep): bound via BindKeepFollow and carried with the set one ({Join(r.Orders)}); a hold clears the goal before it puts the orders off");
            var memory = new ExpEndExtra();
            memory.SelectOrders(true, set, r.ToGoalEnd().Orders, null, Ids(l, Src4));
            var snapshot = GoalFacts.CloneSnapshot(Beside(r));
            var report = Obj(Draw(snapshot));
            var side = JsonDocument.Parse(AIReportGoal.BridgeJson(snapshot, Esc)).RootElement;
            var result = JsonSerializer.SerializeToElement(snapshot.LastEnd, new JsonSerializerOptions { IncludeFields = true });
            Check(Join(memory.ordersSet) == "1" && Join(memory.ordersEnd) == "1,4"
                && report.GetProperty("last_ended").GetProperty("orders").GetRawText() == "[1,4]"
                && result.GetProperty("Orders").GetRawText() == "[1,4]" && side.GetProperty("last").GetProperty("do").GetString() == "gather"
                && new[] { report, side, result }.All(row => NoMemoryKeys(row.GetRawText())),
                "RG-6 the real result, report and goal_facts preserve the report's union without exposing the transient field or memory snapshots");

            // 5-branch BindKeepFollow contract:
            // (1) follow omitted: existing followed/orphan order ownership untouched
            var b1 = new AIHostOrders();
            var b1Owned = Order(b1, 1, "기존 계획 지시", "따름", "llm:other#1");
            var b1Orphan = Order(b1, 2, "기존 고아", "따름", "");
            b1.ApplyAnswer(null, null, "periodic", 2, false, OrderNoteValue.OfAnswer(7, "계속"), "keep", null, null, out var exp1);
            b1.BindKeepFollow(exp1, HeldAnswerOutcome.Resumed, "llm:gpt#9", null, null);
            Check(b1Owned.Source == "llm:other#1" && b1Orphan.Source == "" && b1Orphan.State == "따름",
                "RG-6 keep/ask follow omitted leaves existing followed orders untouched");

            // (2a) Resumed: explicit follow binds to resumed plan source; another plan's owned order stays untouched
            var b2 = new AIHostOrders();
            var b2Other = Order(b2, 1, "다른 계획", "따름", "llm:other#1");
            var b2Stuck = Order(b2, 2, "막힌 지시", "막힘", "");
            b2.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(8, "다시 시도"), "keep", null, null, out var exp2);
            b2.BindKeepFollow(exp2, HeldAnswerOutcome.Resumed, "llm:gpt#4", null, null);
            var b2Blocked = EndOf(StepPath.ExecBlocked, "나무(Wood) 10개 모으기", Ids(b2, "llm:gpt#4"), Ids(b2, "llm:gpt#4"));
            b2.GoalEnded("llm:gpt#4", false, b2Blocked, null);
            Check(b2Other.Source == "llm:other#1" && Join(b2Blocked.Orders) == "2" && b2Stuck.State == "막힘",
                "RG-6 Resumed binds explicit follow to resumed plan source (propagating to goal.orders and 막힘 on failure) while keeping other-plan ownership");

            // (2b) AcceptedNext: explicit follow binds to resumed plan source for the next step and transitions to 막힘 on failure
            var b3 = new AIHostOrders();
            var b3Other = Order(b3, 1, "다른 계획", "따름", "llm:other#1");
            var b3Next = Order(b3, 2, "후속 단계 지시", "막힘", "");
            b3.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(8, "다음 단계 진행"), "keep", null, null, out var exp3);
            bool b3Bound = b3.BindKeepFollow(exp3, HeldAnswerOutcome.AcceptedNext, "llm:gpt#5", null, null);
            string b3SrcBeforeFail = b3Next.Source;
            var b3Blocked = EndOf(StepPath.ExecBlocked, "호스트 따라가기", Ids(b3, "llm:gpt#5"), Ids(b3, "llm:gpt#5"));
            b3.GoalEnded("llm:gpt#5", false, b3Blocked, null);
            Check(b3Bound && b3Other.Source == "llm:other#1" && b3SrcBeforeFail == "llm:gpt#5" && Join(b3Blocked.Orders) == "2" && b3Next.State == "막힘",
                "RG-6 AcceptedNext binds explicit follow to resumed plan source (propagating to goal.orders and 막힘 on failure) while keeping other-plan ownership");

            // (3) AcceptedClosed / no target: newly-followed empty-source order reverts to 미룸 with noteRejected (zero orphans)
            var b4 = new AIHostOrders();
            var b4Order = Order(b4, 3, "마지막 단계 지시", "막힘", "");
            string rej4 = null;
            b4.ApplyAnswer("follow", null, "goal_stalled", 3, false, OrderNoteValue.OfAnswer(9, "받아들임"), "accept", null, null, out var exp4);
            b4.BindKeepFollow(exp4, HeldAnswerOutcome.AcceptedClosed, null, null, msg => rej4 = msg);
            Check(b4Order.State == "미룸" && b4Order.Source == null && rej4 != null,
                "RG-6 AcceptedClosed / no target reverts newly-followed order to 미룸 without leaving an orphan");

            // (4) Rejected held answer: never binds to held plan source, reverts newly-followed order to 미룸, preserves existing owner
            var b5 = new AIHostOrders();
            var b5Owned = Order(b5, 1, "다른 계획", "따름", "llm:other#2");
            var b5New = Order(b5, 2, "재개 거절 지시", "막힘", "");
            string rej5 = null;
            b5.ApplyAnswer("follow", new Dictionary<int, string> { [1] = "follow" }, "goal_stalled", 2, false, OrderNoteValue.OfAnswer(10, "거절"), "keep", null, null, out var exp5);
            b5.BindKeepFollow(exp5, HeldAnswerOutcome.Rejected, "llm:gpt#4", null, msg => rej5 = msg);
            Check(b5Owned.Source == "llm:other#2" && b5Owned.State == "따름" && b5New.State == "미룸" && b5New.Source == null && rej5 != null,
                "RG-6 Rejected held answer never binds to held source and reverts newly-followed order to 미룸");
        }
        // every goal keeps the orders it was set with (not only a counted one); the end of a running goal reads them (EndIn); a down goal has no end's orders
        {
            var goals = RoslynRules.Parse("AIGoals.cs");
            var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
                .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasAssignmentTo(m, "g.hostOrders"));
            bool hostOrdersUnconditional = !setGoal.DescendantNodes().OfType<IfStatementSyntax>().Any(i =>
                RoslynRules.HasMemberAccess(i.Condition, "g.countIs") && RoslynRules.HasAssignmentTo(i.Statement, "g.hostOrders"));
            var g = Facts(); g.Real = false; g.By = "none"; g.DownGoal = "구리 광석(CopperOre) 5개 모으기";
            Check(RoslynRules.HasCall(setGoal, "AIPlanner.Cur.Orders.Carried") && hostOrdersUnconditional
                  && RoslynRules.HasMemberAccess(goals, "Goal.hostOrders")
                  && RoslynRules.HasMemberAccess(goals, "GoalKind.Gather") && RoslynRules.HasMemberAccess(goals, "GoalKind.Craft")
                  && Field(g, "goal") == null && Field(Ended(null), "goal") == null,
                "RG-6 every goal keeps its set orders (recent_ended still rows only gather / craft); EndIn passes them; a down goal or no end: no orders key");
        }
        // B8: body report_unix is the report's Gather clock (ReportFacts.Unix, returned on BuiltReport); B3: a reset clears the last end and decision
        {
            var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
            var pl = RoslynRules.Parse("AIPlanner.cs");
            var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
            var plEv = RoslynRules.Parse("AIPlanner.Events.cs");
            var rp = RoslynRules.Parse("AIPlanReport.cs");
            var rg = RoslynRules.Parse("AIReportGather.cs");
            var plReset = RoslynRules.FindMethod(pl, "Reset");
            var plState = pl.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "State");
            Check(RoslynRules.HasMemberAccess(gf, "f.NowT") && RoslynRules.HasMemberAccess(gf, "f.Unix")
                  && rp.DescendantNodes().OfType<ClassDeclarationSyntax>().Any(c => c.Identifier.ValueText == "BuiltReport")
                  && RoslynRules.FindMethod(rp, "BuildReport") != null
                  && RoslynRules.HasMemberAccess(rp, "f.Unix")
                  && RoslynRules.HasAssignmentTo(rg, "F.ReportId") && RoslynRules.HasAssignmentTo(rg, "reportId")
                  && !RoslynRules.HasIdentifier(plState, "ReportGoal") && !RoslynRules.HasIdentifier(plState, "ReportGear") && !RoslynRules.HasIdentifier(plState, "ReportStock")
                  && !RoslynRules.HasMemberAccess(pl, "S.ReportGoal") && !RoslynRules.HasMemberAccess(pl, "S.ReportGear") && !RoslynRules.HasMemberAccess(pl, "S.ReportStock"),
                "RG-6 B8: body report_unix = BuiltReport.Unix from Gather, reportId is written via out immediately on increment, and State has no Report* snapshot fields");
            Check(RoslynRules.HasAssignmentTo(plReset, "S.LastEnd") && RoslynRules.HasAssignmentTo(plReset, "S.LastDecision"),
                "RG-6 B3: AIPlanner.Reset clears the last end and the last decision (WORLDSWAP too)");
            var plTrees = new[] { pl, plDel, plEv };
            bool hasClearEventsAfterCalls = plTrees.Any(t => t.DescendantNodes().OfType<BlockSyntax>().Any(b =>
            {
                for (int i = 0; i + 1 < b.Statements.Count; i++)
                    if (RoslynRules.HasIdentifier(b.Statements[i], "Calls") && RoslynRules.HasCall(b.Statements[i + 1], "ClearEvents")) return true;
                return false;
            }));
            Check(RoslynRules.HasCall(rg, "AIPlanner.TakeEventsForReport")
                  && RoslynRules.HasCall(rg, "AIPlanner.EventsFactsGather")
                  && RoslynRules.HasAssignmentTo(rg, "F.SentChestHostGen")
                  && RoslynRules.HasCall(rp, "AIReportEvents.EventsField")
                  && RoslynRules.HasMemberAccess(rp, "f.ChatFacts") && RoslynRules.HasMemberAccess(rp, "f.SentChestHostGen")
                  && !hasClearEventsAfterCalls
                  && RoslynRules.HasMemberAccess(plDel, "d.ChestHostGenSnapshot") && RoslynRules.HasAssignmentTo(plDel, "S.ChestHostEvent")
                  && RoslynRules.FindMethod(plDel, "SettleDelivery") != null
                  && RoslynRules.FindMethod(plDel, "SendHeldRequest") != null
                  && RoslynRules.FindMethod(plDel, "FinishAnswer") != null
                  && RoslynRules.HasMemberAccess(plDel, "S._inAnswer")
                  && RoslynRules.HasAssignmentTo(plReset, "S._inAnswer"),
                "RG-6 delivery settlement captures TakenEvents/EventsFacts/ChatFacts/ChestHostGenSnapshot, settles only via SettleDelivery, and FinishAnswer guards synchronous Report via _inAnswer");
        }
    }

    // ---- RG-8: result words by stored EndBy value match legacy record conversion on load
    static void Rg8()
    {
        var pairs = new (EndBy by, string cause, string word)[]
        {
            (EndBy.Host, "/ai stop", "호스트가 취소"), (EndBy.Host, "/ai goal 없음", "호스트가 취소"),
            (EndBy.Hold, ExpRun.UpperHoldWhy + "기다림", "내려놓음(hold)"),
            (EndBy.Upper, "새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "코드가 바꿈"),
            (EndBy.Code, "실행기 막힘 직전 재확인: 준비 단계를 넣어 다시 시작", "코드가 바꿈"), (EndBy.Code, "먼저 하던 뒤 단계를 원래 차례로 되돌림", "코드가 바꿈"),
            (EndBy.Code, "제련 기다리는 동안 뒤 단계 먼저", "코드가 바꿈"), (EndBy.Code, "공용: 가방의 남의 몫을 먼저 맡김 — 맡기기 단계를 앞에 넣어 다시 시작", "코드가 바꿈"),
            (EndBy.None, "꺼내기 미룸: x", "코드가 바꿈"),
        };
        bool ok = true; string bad = "";
        foreach (var p in pairs)
        {
            string byValue = AIStepResult.OutcomeWord("cancelled", p.by), expBy = ExpReport.OutcomeKo("cancelled", p.by);
            var legacyJson = $"{{\"run\":\"r1\",\"key\":\"gather:Wood\",\"outcome\":\"cancelled\",\"cause\":{ExpJson.S(p.cause)}}}";
            var legacy = ExpRun.From(ExpJson.Parse(legacyJson) as Dictionary<string, object>);
            string expLegacy = legacy != null ? ExpReport.OutcomeKo(legacy.outcome, legacy.by) : "";
            if (byValue != p.word || expBy != p.word || expLegacy != p.word) { ok = false; bad += $" {p.by}:{byValue}/{expBy}/{expLegacy}"; }
        }
        foreach (var o in new[] { "completed", "blocked", "exhausted", "replaced", "system", "unknown", "empty" })
        {
            string baseWord = AIStepResult.OutcomeWord(o, EndBy.None);
            foreach (var by in new[] { EndBy.None, EndBy.Host, EndBy.Hold, EndBy.Code, EndBy.Upper, EndBy.Replace })
                if (AIStepResult.OutcomeWord(o, by) != baseWord || ExpReport.OutcomeKo(o, by) != baseWord) { ok = false; bad += $" {o}/{by}"; }
        }
        Check(ok && AIStepResult.OutcomeWord("replaced", EndBy.Replace) == ExpReport.OutcomeKo("replaced"), "RG-8 OutcomeWord(outcome, by) and ExpReport.OutcomeKo(outcome, by) agree with legacy load conversion across all 9 pairs" + bad);
        var core = RoslynRules.Parse("Core/AIStepResult.cs");
        bool hasCauseOutcomeWord = core.DescendantNodes().OfType<MethodDeclarationSyntax>().Any(m =>
            m.Identifier.ValueText == "OutcomeWord" && m.ParameterList.Parameters.Count == 2
            && m.ParameterList.Parameters[1].Type.ToString() == "string");
        Check(!hasCauseOutcomeWord && !RoslynRules.HasIdentifier(core, "ByOfCause")
              && RoslynRules.HasMemberAccess(core, "x.ClearedBy") && RoslynRules.HasCall(core, "OutcomeWord"),
            "RG-8 AIStepResult drops cause-based OutcomeWord/ByOfCause; result words select solely by EndBy value");
    }

    // ---- RG-9: body goal_facts — the values the bridge's fact lines take beside the report
    static void Rg9()
    {
        JsonElement Side(GoalFacts g) => JsonDocument.Parse(AIReportGoal.BridgeJson(g, Esc)).RootElement;
        string StepsOf(JsonElement j)
        {
            var l = new List<string>();
            foreach (var s in j.GetProperty("plan").EnumerateArray())
                l.Add($"{s.GetProperty("at").GetString()}/{s.GetProperty("do").GetString()}/{s.GetProperty("item").GetString()}/{s.GetProperty("count").GetInt32()}/{s.GetProperty("count_is").GetString()}/{s.GetProperty("mode").GetString()}");
            return string.Join(" | ", l);
        }
        List<PlanStep> Four() => new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("craft", "WoodHelm", 2) { CountIs = "more" }, new PlanStep("smelt", "CopperBar", 5, "station:Furnace@3,4", mode: "take"), new PlanStep("home", null, 0) };
        GoalFacts With(Action<GoalFacts> f)
        {
            var g = Facts(); g.Plan.Set("llm:gpt#4", Four()); g.Do = "gather"; g.Item = "Wood";
            g.Orders.Find(2).Goal = new OrderGoal { Do = "gather", Item = "Wood", Count = 5 };
            f?.Invoke(g);
            g.Steps = AIReportGoal.StepsOf(g.Plan); g.SideOrders = AIReportGoal.OrdersOf(g.Orders, g.NowT);
            return g;
        }
        string Want(string at) => $"{at}/craft/WoodHelm/2/more/ | {at}/smelt/CopperBar/5//take | {at}/home//0//";

        var g0 = With(null); var j = Side(g0); var plan = Obj(Draw(g0)).GetProperty("plan");
        var now = j.GetProperty("now");
        Check(j.GetProperty("v").GetInt32() == AIReportGoal.SideV && AIReportGoal.SideV == 5 && now.GetProperty("do").GetString() == "gather" && now.GetProperty("item").GetString() == "Wood"
              && now.GetProperty("count").GetInt32() == 10 && !now.TryGetProperty("count_is", out _) && now.GetProperty("mode").GetString() == "" && now.GetProperty("slot").GetInt32() == -1,
            "RG-9 now: the running goal's kind (wire word), item, count, mode and slot (v5, no count_is)");
        var gSlot = With(g => { g.Do = "maintain"; g.Item = "CopperMiningPick"; g.Mode = "repair"; g.Slot = 14; });
        Check(Side(gSlot).GetProperty("now").GetProperty("slot").GetInt32() == 14, "RG-9 now.slot carries the running goal slot");
        var planNow = j.GetProperty("plan_now");
        Check(planNow.GetProperty("do").GetString() == "gather" && planNow.GetProperty("item").GetString() == "Wood"
              && StepsOf(j) == Want("next") && plan.GetProperty("next").GetArrayLength() == 3 && !plan.TryGetProperty("stopped", out _)
              && !j.GetProperty("plan")[0].TryGetProperty("where", out _),
            $"RG-9 plan: active plan exposes current step in plan_now and only next steps in plan[] (without where): {StepsOf(j)}");
        var o = j.GetProperty("orders");
        Check(j.GetProperty("latest_order_id").GetInt32() == 2 && o.GetArrayLength() == 2
              && o[0].GetProperty("id").GetInt32() == 1 && o[0].GetProperty("state").GetString() == "따름" && o[0].GetProperty("is_cmd").GetBoolean() == false && o[0].GetProperty("goal").ValueKind == JsonValueKind.Null
              && o[1].GetProperty("id").GetInt32() == 2 && o[1].GetProperty("state").GetString() == "받음" && o[1].GetProperty("is_cmd").GetBoolean() == true && o[1].GetProperty("ago_s").GetInt32() == (int)(g0.NowT - g0.Orders.Find(2).At) && o[1].GetProperty("goal").GetProperty("do").GetString() == "gather"
              && o[1].GetProperty("goal").GetProperty("item").GetString() == "Wood" && o[1].GetProperty("goal").GetProperty("count").GetInt32() == 5,
            "RG-9 orders: latest_order_id, id/state/text/is_cmd/ago_s/unix/goal values");
        var gs = With(g => g.Plan.Stop("hold: W10", answerReport: 10, head: "hold"));
        gs.LastDecision = new DecisionFacts { Report = 10, Decision = "hold", Order = "defer", Why = "W10", Steps = new List<PlanStep> { new PlanStep("gather", "Wood", 10) } };
        var js = Side(gs); var ps = Obj(Draw(gs)).GetProperty("plan");
        var stoppedEl = js.GetProperty("stopped");
        var ldEl = js.GetProperty("last_decision");
        string stoppedWhyDrawn = ps.GetProperty("stopped").GetProperty("why").GetString();
        Check(StepsOf(js) == Want("left") && js.GetProperty("plan_now").ValueKind == JsonValueKind.Null && ps.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3 && !ps.TryGetProperty("next", out _)
              && stoppedEl.GetProperty("at_do").GetString() == "gather" && stoppedEl.GetProperty("at_item").GetString() == "Wood"
              && stoppedEl.GetProperty("answer_report").GetInt32() == 10
              && stoppedEl.GetProperty("ptr_pre").GetString() + AIStepResult.AnswerPointer(10) + stoppedEl.GetProperty("ptr_post").GetString() == stoppedWhyDrawn
              && stoppedEl.GetProperty("move_blocked").GetBoolean() == false && stoppedEl.GetProperty("items").GetArrayLength() == 0
              && ldEl.GetProperty("report").GetInt32() == 10
              && ldEl.GetProperty("head").GetString() == "hold gather Wood 10, 호스트 지시 defer"
              && ldEl.GetProperty("why").GetString() == "W10"
              && !ldEl.TryGetProperty("decision", out _) && !ldEl.TryGetProperty("order", out _) && !ldEl.TryGetProperty("steps", out _),
            $"RG-9 plan stopped + last_decision: plan_now is null, at_do/at_item and ptr_pre+AnswerPointer+ptr_post match rendered stopped.why, last_decision keeps only report/head/why: {StepsOf(js)}");
        var gh = With(g => { g.Plan.Hold(Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked), 480f); }); var jh = Side(gh); var ph = Obj(Draw(gh)).GetProperty("plan");
        Check(gh.Plan.IsHeld && jh.GetProperty("plan_now").ValueKind == JsonValueKind.Null && StepsOf(jh) == "held/gather/Wood/10// | " + Want("left") && jh.GetProperty("plan")[0].GetProperty("slot").GetInt32() == -1
              && jh.GetProperty("stopped").GetProperty("at_do").GetString() == "gather" && jh.GetProperty("stopped").GetProperty("at_item").GetString() == "Wood"
              && jh.GetProperty("stopped").GetProperty("answer_report").GetInt32() == 0
              && ph.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3,
            $"RG-9 plan: a held plan has null plan_now and includes its held step followed by plan.stopped.left (with slot) and stopped at_do/at_item: {StepsOf(jh)}");
        var gn = With(g => { g.Real = false; g.By = "none"; g.Plan.Clear(); }); var jn = Side(gn);
        Check(jn.GetProperty("now").ValueKind == JsonValueKind.Null && jn.GetProperty("plan_now").ValueKind == JsonValueKind.Null && jn.GetProperty("plan").GetArrayLength() == 0 && jn.GetProperty("stopped").ValueKind == JsonValueKind.Null && AIReportGoal.BridgeJson(null, Esc) == "{\"v\":0}",
            "RG-9 no goal: now null; no plan: plan_now null and no steps; no stopped: null; no goal facts at all: {\"v\":0}");
        var gq = With(g => g.LastDecision = new DecisionFacts { Report = 7, Decision = "keep", Why = "tile:1,2\"x\\y" });
        Check(Side(gq).GetProperty("last_decision").GetProperty("why").GetString() == "tile:1,2\"x\\y", "RG-9 escaped values read back verbatim");
        // last: v4 fields + WhyEndedPointer exact split across diverse shapes
        JsonElement LastEl(GoalFacts g) => Side(g).GetProperty("last");
        var maint = new PlanStep("maintain", "CopperMiningPick", 0, "station:SalvageAndRepairStation@-40,15", slot: 14, mode: "repair");
        var cannot = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, Step = maint.Text, Source = "llm:gemini#3", GoalDo = "maintain", Detail = "ScrapPart 1개 부족(main 0/1)", DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(maint) });
        var gm = With(g => { g.Real = false; g.By = "none"; g.LastEnd = cannot; g.Plan.Hold(cannot, 480f); });
        var om = Obj(Draw(gm));
        var lm = LastEl(gm);
        Check(lm.GetProperty("do").GetString() == "maintain" && lm.GetProperty("item").GetString() == "CopperMiningPick" && lm.GetProperty("mode").GetString() == "repair" && lm.GetProperty("slot").GetInt32() == 14
              && !lm.TryGetProperty("outcome", out _) && !lm.TryGetProperty("by", out _)
              && lm.GetProperty("answer_report").GetInt32() == 0 && lm.GetProperty("ptr_pre").GetString() == "" && lm.GetProperty("ptr_post").GetString() == ""
              && lm.GetProperty("move_blocked").GetBoolean() == false && lm.GetProperty("items").GetArrayLength() == 0
              && om.GetProperty("goal").GetProperty("text").GetString() == maint.Text && Side(gm).GetProperty("now").ValueKind == JsonValueKind.Null,
            $"RG-9 last: a held plan's maintain step carries v5 values without outcome/by: {lm.GetRawText()}");
        var goalEnd = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "장비 정비 repair 1회 · item=WoodSword · slot=6", Source = "host", GoalDo = "maintain", DoneN = -1, GroundCut = -1, HeldCut = -1, FromGoal = true,
            Ended = new EndedGoal { Do = "maintain", Item = "WoodSword", Mode = "repair", Slot = 6 } });
        var known = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "gather Wood 10", "llm:gpt#4", 470f, Unix, null); known.Answer = 10; known.AnswerWhy = "W10"; known.Ended = new EndedGoal { Do = "gather", Item = "Wood" };
        var orphan = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "목표가 계획 밖에서 지워짐", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        AIStepResult.TakeCleared(orphan, known);
        var bare = Result("store CopperOre base", "llm:gpt#3");
        var gPtr = With(g => { g.LastEnd = known; g.LastDecision = new DecisionFacts { Report = 10, Decision = "hold", Why = "W10" }; });
        var lPtr = LastEl(gPtr);
        string whyDrawn = AIStepResult.WhyEndedIn(known, gPtr.Unix, 10);
        // Diverse WhyEndedPointer vs WhyEndedIn equality shapes: empty What, full optional fields (Nth=1 vs Nth=2), zero Unix, mismatch
        var rich1 = AIStepResult.Cleared("blocked", EndBy.Upper, "사유 본문", "farm Wood", "llm:gpt#4", 470f, Unix - 90, null);
        rich1.Answer = 10; rich1.AnswerWhy = "W10"; rich1.Handling = StepHandling.RetriedOtherChest; rich1.AcceptedBy = 8;
        rich1.DoneN = 2; rich1.DoneM = 5; rich1.Nth = 1; rich1.AgainWords = "같은 시도"; rich1.Where = "기지 밖"; rich1.Change = "땅이 같음"; rich1.Basis = "근거 내용";
        var rich2 = rich1.Copy(); rich2.Nth = 2;
        var zeroUnix = AIStepResult.Cleared("cancelled", EndBy.Hold, "호스트 중단", "gather Wood 10", "llm:gpt#4", 470f, 0, null);
        zeroUnix.Answer = 10; zeroUnix.AnswerWhy = "W10"; zeroUnix.Basis = "근거";
        bool ptrShapesOk = AIStepResult.WhyEndedPointer(rich1, Unix, 10, out string r1Pre, out string r1Post) == 10
            && r1Pre + AIStepResult.AnswerPointer(10) + r1Post == AIStepResult.WhyEndedIn(rich1, Unix, 10)
            && AIStepResult.WhyEndedPointer(rich2, Unix, 10, out string r2Pre, out string r2Post) == 10
            && r2Pre + AIStepResult.AnswerPointer(10) + r2Post == AIStepResult.WhyEndedIn(rich2, Unix, 10)
            && !r2Post.Contains("같은 시도")
            && AIStepResult.WhyEndedPointer(zeroUnix, Unix, 10, out string zPre, out string zPost) == 10
            && zPre + AIStepResult.AnswerPointer(10) + zPost == AIStepResult.WhyEndedIn(zeroUnix, Unix, 10)
            && AIStepResult.WhyEndedPointer(rich1, Unix, 11, out string mPre, out string mPost) == 0 && mPre == "" && mPost == "";
        Check(LastEl(With(g => g.LastEnd = goalEnd)).GetProperty("slot").GetInt32() == 6
              && !lPtr.TryGetProperty("by", out _) && !lPtr.TryGetProperty("outcome", out _)
              && lPtr.GetProperty("answer_report").GetInt32() == 10
              && lPtr.GetProperty("ptr_pre").GetString() + AIStepResult.AnswerPointer(10) + lPtr.GetProperty("ptr_post").GetString() == whyDrawn
              && ptrShapesOk
              && ReferenceEquals(orphan.Ended, known.Ended)
              && LastEl(With(g => g.LastEnd = bare)).GetProperty("do").GetString() == "gather"
              && LastEl(With(g => g.LastEnd = null)).ValueKind == JsonValueKind.Null,
            "RG-9 last: v4 fields + ptr_pre/ptr_post reconstruct WhyEndedIn byte-for-byte across empty/rich/Nth2/zeroUnix/mismatch shapes");
        var ok0 = EndedGoal.Of(new PlanStep("gather", "null", 3));
        Check(EndedGoal.Of(null) == null && ok0.Item == "" && ok0.Slot == -1 && ok0.Mode == "", "RG-9 EndedGoal.Of: a step's do, item (none: \"\"), mode and slot (-1 none)");

        var pl = RoslynRules.Parse("AIPlanner.cs");
        var plDel = RoslynRules.Parse("AIPlanner.Delivery.cs");
        var gf = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var rp = RoslynRules.Parse("AIPlanReport.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var coreGoal = RoslynRules.Parse("Core/AIReportGoal.cs");
        var reportImpl = RoslynRules.FindMethod(plDel, "ReportImpl");
        var cloneSnap = RoslynRules.FindMethod(coreGoal, "CloneSnapshot");
        Check(RoslynRules.HasCall(reportImpl, "BuildReport") && RoslynRules.HasMemberAccess(reportImpl, "AIBrain.GoalRevision")
              && RoslynRules.HasCall(reportImpl, "AIReportGoal.BridgeJson") && RoslynRules.HasCall(reportImpl, "AIReportEvents.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportGear.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportVitals.BridgeJson") && RoslynRules.HasCall(reportImpl, "AIReportWorld.BridgeJson")
              && RoslynRules.HasCall(reportImpl, "AIReportStock.BridgeJson")
              && RoslynRules.HasMemberAccess(rp, "f.Goal") && RoslynRules.HasMemberAccess(rp, "f.EventsFacts")
              && RoslynRules.HasMemberAccess(rp, "f.Gear")
              && RoslynRules.HasMemberAccess(rp, "f.Stock") && RoslynRules.HasMemberAccess(rp, "f.World")
              && RoslynRules.HasCall(gf, "GoalFacts.CloneSnapshot")
              && RoslynRules.HasCall(cloneSnap, "AIPlanQueue.CloneOf") && RoslynRules.HasCall(cloneSnap, "AIHostOrders.CloneOf")
              && RoslynRules.HasCall(cloneSnap, "AIReportGoal.StepsOf") && RoslynRules.HasCall(cloneSnap, "AIReportGoal.OrdersOf")
              && RoslynRules.HasCall(gf, "AIGoalKinds.Of"),
            "RG-9 wiring: Gather takes goal/events/side facts, BuildReport returns them locally in BuiltReport, and ReportImpl serializes them beside report");
        var setGoal = goals.DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == "SetGoal" && RoslynRules.HasCall(m, "AIPlanner.OnHostGoal"));
        bool goalBeforeHost = RoslynRules.OrderOk(setGoal,
            n =>
            {
                var assign = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(a => RoslynRules.Compact(a.Left) == "Goal" && RoslynRules.Compact(a.Right) == "g");
                return assign == null ? -1 : assign.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "AIPlanner.OnHostGoal"));
        var orderGoalOf = RoslynRules.FindMethod(gf, "OrderGoalOf");
        Check(RoslynRules.HasCall(pl, "OrderGoalOf") && RoslynRules.HasMemberAccess(pl, "AIPlayerSpikeMod.HostCommandSeq")
              && RoslynRules.HasStringLiteral(pl, "chat#", false) && goalBeforeHost
              && RoslynRules.HasCall(orderGoalOf, "AIGoalKinds.Of") && RoslynRules.HasMemberAccess(orderGoalOf, "g.count"),
            "RG-9 wiring: the /ai goal order keeps the goal just set (SetGoal sets Goal before OnHostGoal), a chat order none");
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        Check(RoslynRules.HasCall(goals, "AIPlanner.EndedOf") && RoslynRules.HasAssignmentTo(sr, "r.Ended")
              && RoslynRules.HasCall(pl, "EndedGoal.Of") && RoslynRules.HasCall(sr, "EndedGoal.Of")
              && RoslynRules.HasMemberAccess(sr, "g.slot"),
            "RG-9 wiring: last's values — a goal's end (EndIn), a Cleared end (NoteCleared), a step that cannot start or is met already (its PlanStep)");
    }

    // ---- RG-10: one place for an answer's why. An end the answer made (a hold, a set over a running goal, a new plan whose first step
    // cannot start): last_decision carries the why; why_ended, plan.stopped.why and the order event point to it while last_decision is
    // that answer, else they carry the why in full. An end no answer made: why_ended carries its reason (a held plan points to why_ended).
    static void Rg10()
    {
        string W = "체력이 낮고 \"구리\"가 모자라 기지부터 들러 회복하고 다시 감";   // the hold's why
        const int K = 12;
        GoalFacts Hold(int lastDecision)
        {
            var g = Facts(); g.Real = false; g.By = "none";
            var r = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "gather Wood 10", "llm:gpt#4", 470f, Unix - 3, null); r.Answer = K; r.AnswerWhy = W;
            g.LastEnd = r;
            g.Plan.Stop($"hold: {W}", K, "hold");
            var orders = new AIHostOrders(); var o = new HostOrder { Id = 5, Text = "@ChatGPT 나무", At = 300f, State = "따름" }; orders.Add(o, null);
            AIHostOrders.Change(o, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, null);
            g.Orders = orders;
            g.LastDecision = new DecisionFacts { Decision = "hold", Order = "defer", Why = W, Report = lastDecision, Unix = Unix - 2 };
            return g;
        }
        int Count(string s, string w) { int n = 0; for (int i = s.IndexOf(w, StringComparison.Ordinal); i >= 0; i = s.IndexOf(w, i + 1, StringComparison.Ordinal)) n++; return n; }
        var g12 = Hold(K); string a = Draw(g12); var o12 = Obj(a);
        string pointer = AIStepResult.AnswerPointer(K);
        Check(pointer == "까닭은 last_decision(보고 #12 답)" && o12.GetProperty("why_ended").GetString() == $"내려놓음(hold) · {AIClockWords.Rel(Unix - 3, Unix)} — {pointer}"
              && o12.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "hold, " + pointer
              && o12.GetProperty("host_order").GetProperty("note").GetString() == "보고 #12 답 — 까닭은 last_decision"
              && o12.GetProperty("last_decision").GetProperty("report").GetInt32() == K
              && o12.GetProperty("last_decision").GetProperty("what").GetString() == "hold, 호스트 지시 defer — " + W && Count(a, Esc(W)) == 1,
            $"RG-10 a hold answer's next report: the why once (last_decision); why_ended, plan.stopped.why and the note point to it: {o12.GetProperty("why_ended").GetString()} | {o12.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString()}");
        string PrefixedW = $"네 지난 답(보고 #{K})의 까닭: {W}";
        var g13 = Hold(K + 1); var o13 = Obj(Draw(g13));
        Check(o13.GetProperty("why_ended").GetString().EndsWith(" — " + PrefixedW, StringComparison.Ordinal) && o13.GetProperty("plan").GetProperty("stopped").GetProperty("why").GetString() == "hold: " + W
              && o13.GetProperty("host_order").GetProperty("note").GetString() == "보고 #12 답 — 까닭은 why_ended",
            "RG-10 last_decision is a later answer: why_ended carries the hold's why with past-answer prefix and plan.stopped.why carries it in full; the note of that answer points to why_ended");
        // the report after the next answer (#k+2, last_decision a keep; the plan's stop went when that answer came): the hold's why once.
        // The hold's end is why_ended: it carries the why, every note of the hold points to it. No end of the hold (a refusing hold, or a
        // later end): the open order of the hold with the largest id carries it, the other notes point to that order (a closed latest too).
        var blockedEnd = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, detail: "나무가 안 보임");
        GoalFacts Later(bool holdEnd, bool latestClosed)
        {
            var g = Hold(K + 1); g.Plan.ForgetStopped();
            var three = new HostOrder { Id = 3, Text = "@ChatGPT 돌", At = 200f, State = "따름" }; var five = new HostOrder { Id = 5, Text = "@ChatGPT 나무", At = 300f, State = "따름" };
            var orders = new AIHostOrders(); orders.Add(three, null); orders.Add(five, null);
            AIHostOrders.Change(three, "미룸", OrderNoteValue.OfAnswer(K, W), "hold", null);
            AIHostOrders.Change(five, latestClosed ? "포기" : "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, null);
            g.Orders = orders;
            if (!holdEnd) g.LastEnd = blockedEnd;
            g.LastDecision = new DecisionFacts { Decision = "keep", Why = "기지에서 회복 기다림", Report = K + 1, Unix = Unix - 1 };
            return g;
        }
        var gE = Later(true, false); string aE = Draw(gE); var oE = Obj(aE);
        var gN = Later(false, false); string aN = Draw(gN); var oN = Obj(aN);
        var gC = Later(false, true); string aC = Draw(gC); var oC = Obj(aC);
        string Note(JsonElement o, string field, int i = -1) => (i < 0 ? o.GetProperty(field) : o.GetProperty(field)[i]).GetProperty("note").GetString();
        // each note drawn alone (an old answer's note in full) with why_ended: the why three times
        int before = Count(AIStepResult.WhyEndedIn(gE.LastEnd, Unix, K + 1), PrefixedW);
        foreach (var x in gE.Orders.All) if (AIHostOrders.NoteText(x, K + 1) == PrefixedW) before++;
        Check(oE.GetProperty("why_ended").GetString().EndsWith(" — " + PrefixedW, StringComparison.Ordinal) && Note(oE, "host_order") == "보고 #12 답 — 까닭은 why_ended" && Note(oE, "host_orders_open", 0) == "보고 #12 답 — 까닭은 why_ended"
              && oE.GetProperty("plan").ValueKind == JsonValueKind.Null && Count(aE, Esc(W)) == 1 && before == 3,
            $"RG-10 #k+2 with the hold's end: why_ended carries the prefixed why, both notes point to it — the why once (was {before}): {aE}");
        Check(!oN.GetProperty("why_ended").GetString().Contains(W) && Note(oN, "host_order") == PrefixedW && Note(oN, "host_orders_open", 0) == "보고 #12 답 — 까닭은 지시 #5 메모" && Count(aN, Esc(W)) == 1
              && Note(oC, "host_order") == "보고 #12 답 — 까닭은 지시 #3 메모" && Note(oC, "host_orders_open", 0) == PrefixedW && Count(aC, Esc(W)) == 1,
            $"RG-10 #k+2 without the hold's end: the latest open order of that answer carries the prefixed why, the other note points to it (a closed latest points to the open one) — the why once: {aN} | {aC}");
        // the answer's other ends: its set over a running goal, a new plan's first step that cannot start
        var rep = AIStepResult.Cleared("replaced", EndBy.Replace, "새 목표: 구리 광석(CopperOre) 5개 모으기", "gather Wood 10", "llm:gpt#4", 470f, Unix, null); rep.Answer = K; rep.AnswerWhy = W;
        var up = AIStepResult.Cleared("cancelled", EndBy.Upper, "새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄", "gather Wood 10", "llm:gpt#4", 470f, Unix, null); up.Answer = K; up.AnswerWhy = W;
        Check(AIStepResult.WhyEndedIn(rep, Unix, K) == "다른 목표로 바뀜 · 방금 — 새 목표: 구리 광석(CopperOre) 5개 모으기 · " + pointer
              && AIStepResult.WhyEndedIn(up, Unix, K) == "코드가 바꿈 · 방금 — 새 계획을 받았으나 1단계를 시작할 수 없어 하던 목표를 끝냄 · " + pointer
              && AIStepResult.WhyEndedIn(rep, Unix, 7) == "다른 목표로 바뀜 · 방금 — 새 목표: 구리 광석(CopperOre) 5개 모으기 · " + PrefixedW && AIStepResult.WhyEnded(rep, Unix) == "다른 목표로 바뀜 · 방금 — 새 목표: 구리 광석(CopperOre) 5개 모으기" && rep.What == "새 목표: 구리 광석(CopperOre) 5개 모으기",
            "RG-10 a set over a running goal and a new plan's first step that cannot start: the end's words, then the pointer (another last_decision: the prefixed why)");
        // ends no answer made: why_ended carries the reason; a held plan points to why_ended
        var host = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", "host", 470f, Unix, null);
        var blocked = Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked, detail: "나무가 안 보임");
        Check(AIStepResult.WhyEndedIn(host, Unix, K) == "호스트가 취소 · 방금 — /ai stop" && AIStepResult.WhyEndedIn(blocked, Unix, K).EndsWith(" — 나무가 안 보임", StringComparison.Ordinal)
              && AIStepResult.StoppedWhy(blocked, true) == "붙잡힘 — 막힘, 까닭은 why_ended",
            "RG-10 ends no answer made (/ai stop, a Settled block): why_ended carries the reason; the held plan's stop points to why_ended");
        // plan.stopped.why: the answer's stop only while these stop words are the plan's
        var q = new AIPlanQueue(); q.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1), new PlanStep("home", null, 0) }); q.Stop("hold: " + W, K, "hold");
        bool pt = q.ReportJson(s => s, null, K).Contains("\"why\":\"hold, " + pointer + "\""), older = q.ReportJson(s => s, null, K + 1).Contains("\"why\":\"hold: " + W + "\"");
        q.Set("llm:a#2", new List<PlanStep> { new PlanStep("gather", "Wood", 1) }); q.Stop("호스트가 /ai goal로 목표를 걸었음");
        bool other = q.ReportJson(s => s, null, K).Contains("\"why\":\"호스트가 /ai goal로 목표를 걸었음\"");
        q.ForgetStopped();
        Check(pt && older && other && q.ReportJson(s => s, null, K) == "null", "RG-10 plan.stopped.why: the hold's stop points while last_decision is its answer; a later answer: in full; another stop: its words; forgotten: none");
        // Structured OrderState/Changed across all 4 production paths x (same / different answer) and pre-clear wasSource capture
        string RenderOne(EventRecord rec, int ld) => AIReportEvents.RenderEvents(new ReportEventsFacts(new[] { rec }, 0, ld))[0];
        var l = new AIHostOrders(); var h = new HostOrder { Id = 5, Text = "x", At = 0f, State = "따름", Source = "llm:a#5" }; l.Add(h, null);
        EventRecord lastRec = null; string capturedSource = null;
        OrderChanged cb = (o, was, why, ws) => { capturedSource = ws; lastRec = EventRecord.FromOrderChanged(o, why, ws, unix: 1000, goalRev: 2); };
        AIHostOrders.Change(h, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, cb); var holdRec = lastRec; string holdSrc = capturedSource;
        var l2 = new AIHostOrders(); var d = new HostOrder { Id = 6, Text = "y", At = 0f, State = "받음" }; l2.Add(d, null);
        l2.ApplyAnswer("drop", null, "host_said", 6, false, OrderNoteValue.OfAnswer(K, W), W, cb, null); var dropRec = lastRec;
        var p = new HostOrder { Id = 7, Text = "z", At = 0f, State = "따름", Source = "llm:a#1" }; var l3 = new AIHostOrders(); l3.Add(p, null);
        l3.PutOff("llm:a#1", null, "hold로 내려놓음: 다녀올게", "hold", cb); var putRec = lastRec;
        p.State = "따름"; p.Source = "llm:a#1"; l3.GoalEnded("llm:a#1", false, blocked, cb); var resRec = lastRec;
        Check(holdSrc == "llm:a#5" && holdRec.CauseId == "llm:a#5" && h.Source == null
              && RenderOne(holdRec, K) == $"호스트 지시 #5을 미룸(hold, {pointer})" && RenderOne(holdRec, K + 1) == $"호스트 지시 #5을 미룸(hold: {W})"
              && RenderOne(dropRec, K) == $"호스트 지시 #6을 포기({pointer})" && RenderOne(dropRec, K + 1) == $"호스트 지시 #6을 포기({W})"
              && RenderOne(putRec, K) == "호스트 지시 #7을 미룸(hold)" && RenderOne(putRec, K + 1) == "호스트 지시 #7을 미룸(hold)"
              && RenderOne(resRec, K) == "호스트 지시 #7을 막힘(따르던 단계 막힘)" && RenderOne(resRec, K + 1) == "호스트 지시 #7을 막힘(따르던 단계 막힘)",
            "RG-10 structured OrderState/Changed renders pointer vs full across all 4 paths and preserves pre-clear CauseId");
        // Other events stay unchanged alongside pointer/full transitions
        var other2 = EventRecord.PlanAllDone(2, "llm:a#1", unix: 1001);
        var shown = AIReportEvents.RenderEvents(new ReportEventsFacts(new[] { holdRec, other2 }, 0, K));
        var later = AIReportEvents.RenderEvents(new ReportEventsFacts(new[] { holdRec, other2 }, 0, K + 1));
        Check(shown[0] == $"호스트 지시 #5을 미룸(hold, {pointer})" && later[0] == $"호스트 지시 #5을 미룸(hold: {W})"
              && shown[1] == "계획 2단계를 모두 끝냄" && later[1] == "계획 2단계를 모두 끝냄",
            "RG-10 RenderEvents renders pointer for matching last_decision and full for later answer while leaving other events untouched");
        // PutOff with an answer note and why="hold" is NOT pointer-eligible even when last_decision matches
        var ho = new AIHostOrders(); var f1 = new HostOrder { Id = 1, Text = "a", At = 0f, State = "따름", Source = "llm:a#1" }; ho.Add(f1, null);
        ho.PutOff("llm:a#1", null, OrderNoteValue.OfAnswer(K, W), "hold", cb);
        Check(f1.State == "미룸" && AIHostOrders.NoteText(f1, K) == "보고 #12 답 — 까닭은 last_decision" && AIHostOrders.NoteText(f1, K + 1) == PrefixedW
              && !lastRec.Subject.Flag && lastRec.AnswerReport == 0 && lastRec.CauseId == "llm:a#1"
              && RenderOne(lastRec, K) == "호스트 지시 #1을 미룸(hold)" && RenderOne(lastRec, K + 1) == "호스트 지시 #1을 미룸(hold)"
              && AIHostOrders.NoteText(f1, K + 1, K) == "보고 #12 답 — 까닭은 why_ended" && AIHostOrders.NoteText(f1, K + 1, 0, 4) == "보고 #12 답 — 까닭은 지시 #4 메모"
              && AIHostOrders.NoteText(f1, K + 1, 0, 1) == PrefixedW && AIHostOrders.NoteText(f1, K, K, 4) == "보고 #12 답 — 까닭은 last_decision",
            "RG-10 PutOff with answer note keeps order note pointer rules while event renders '미룸(hold)' for both same and later answers");
        // Refusing hold: structured OrderState/HoldRefused renders pointer vs full purely in RenderEvents
        var refuseRec = EventRecord.OrderHoldRefused(new HostOrder { Id = 5, State = "미룸" }, K, W, HoldRunningKind.Plan, planAt: 1, planOf: 2, unix: 1002, goalRev: 2);
        string refuse = $"호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold, {pointer}). 하던 계획 1/2단계은(는) 그대로 계속함", refuseFull = $"호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: {W}). 하던 계획 1/2단계은(는) 그대로 계속함";
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var applyHold = RoslynRules.FindMethod(pl, "ApplyHold");
        Check(RenderOne(refuseRec, K) == refuse && RenderOne(refuseRec, K + 1) == refuseFull
              && !RoslynRules.HasCall(applyHold, "AIStepResult.AnswerPointer")
              && RoslynRules.HasCall(applyHold, "AddEventRecord") && RoslynRules.HasCall(applyHold, "EventRecord.OrderHoldRefused"),
            "RG-10 refusing hold records OrderState/HoldRefused values; RenderEvents switches pointer vs full by last_decision");
        // /ai stop: one event line naming every order it closed; the closings write no line each (OnOrderStopped)
        var so = new AIHostOrders(); so.Add(new HostOrder { Id = 1, Text = "a", At = 0f, State = "따름", Source = "llm:a#1" }, null); so.Add(new HostOrder { Id = 3, Text = "b", At = 0f, State = "미룸" }, null);
        var sq = new AIPlanQueue(); sq.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1) });
        string ow = null, es = null; bool nx = false, hw = false; var seen = new List<int>();
        var stopRes = AIPlanStop.Apply(sq, so, "/ai stop", (o, was, why, _) => seen.Add(o.Id), ref ow, ref es, ref nx, ref hw, out bool stopAny);
        string stopEv = stopAny ? AIPlanStop.EventText(stopRes.Why, stopRes.ClosedIds, stopRes.HadPlan) : null;
        var gfStop = RoslynRules.Parse("AIPlanner.GoalFacts.cs");
        var onOrderStopped = RoslynRules.FindMethod(gfStop, "OnOrderStopped");
        Check(stopEv == "호스트가 멈춤(/ai stop, 열린 지시 2개 닫음: #1 #3, 계획 버림)" && string.Join(",", seen) == "1,3"
              && RoslynRules.HasCall(pl, "AIPlanStop.Apply") && RoslynRules.HasIdentifier(pl, "OnOrderStopped")
              && !RoslynRules.HasCall(onOrderStopped, "AddEventRecord"),
            $"RG-10 /ai stop: one event line with every order it closed ({stopEv}); the closings are logged and recorded, no line each");
        // the wiring: the hold's stop and end, the answer's ends marked, the set's source the one IsAnswerSource names, last_decision set
        // before the hold and the set apply it
        var sr = RoslynRules.Parse("AIPlanner.StepResult.cs");
        var goals = RoslynRules.Parse("AIGoals.cs");
        var coreGoal = RoslynRules.Parse("Core/AIReportGoal.cs");
        var apply = RoslynRules.FindMethod(pl, "Apply");
        bool applyOrder = RoslynRules.OrderOk(apply,
            n => RoslynRules.CallSpan(n, "OnOrder"),
            n =>
            {
                var a = n.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                    .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S.LastDecision");
                return a == null ? -1 : a.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "ApplyHold"));
        int ldSpan = apply.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .FirstOrDefault(x => RoslynRules.Compact(x.Left) == "S.LastDecision")?.SpanStart ?? -1;
        int setSrcSpan = apply.DescendantNodes().OfType<VariableDeclaratorSyntax>()
            .FirstOrDefault(v => v.Identifier.ValueText == "src" && v.Initializer != null && RoslynRules.HasStringLiteral(v.Initializer, "llm:"))?.SpanStart ?? -1;
        var noteCleared = RoslynRules.FindMethod(sr, "NoteCleared");
        var isAnswerSource = RoslynRules.FindMethod(sr, "IsAnswerSource");
        var addOrderEv = RoslynRules.FindMethod(sr, "AddOrderEvent");
        var lastAnswerProp = FindProp(gfStop, "LastAnswer");
        Check(applyOrder && ldSpan >= 0 && setSrcSpan > ldSpan
              && RoslynRules.HasAssignmentTo(noteCleared, "r.Answer") && RoslynRules.HasAssignmentTo(noteCleared, "r.AnswerWhy")
              && RoslynRules.HasMemberAccess(lastAnswerProp, "S.LastDecision")
              && RoslynRules.HasMemberAccess(isAnswerSource, "LastAnswer.Report")
              && RoslynRules.HasCall(pl, "AddOrderEvent")
              && RoslynRules.HasCall(addOrderEv, "EventRecord.FromOrderChanged") && RoslynRules.HasCall(addOrderEv, "AddEventRecord") && !RoslynRules.HasCall(addOrderEv, "EventRecord.ExecObserved")
              && RoslynRules.HasCall(applyHold, "S.Plan.Stop") && RoslynRules.HasMemberAccess(applyHold, "EndBy.Hold")
              && RoslynRules.HasCall(goals, "AIPlanner.IsAnswerSource")
              && RoslynRules.HasCall(coreGoal, "AIStepResult.WhyEndedIn") && RoslynRules.HasCall(coreGoal, "g.Plan.ReportJson"),
            "RG-10 wiring: last_decision is set after the order changes and before the hold and the set apply (one answer: its report number); the ends it makes take it; the report draws by last_decision's report");
    }

    // ---- the goldens (the three parts' bytes, an ended goal's orders with them; RG_DUMP=<file> writes what the parts draw now)
    const string G0 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G1 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G2 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G3 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""more"",""count"":10,""acquired"":3,""bag"":5,""left"":7,""close"":false,""more"":""ready""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G4 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""broken"":1,""left"":3,""close"":false},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G5 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":null,""recent_ended"":[],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G6 = @"""goal"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G7 = @"""goal"":{""source"":"""",""text"":""\uAD6C\uB9AC \uAD11\uC11D(CopperOre) 5\uAC1C \uBAA8\uC73C\uAE30""},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G8 = @"""goal"":{""source"":"""",""text"":""""},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":null,""why_ended"":"""",";
    const string G9 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""gather Wood 10"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":null,""max_order"":null,""note"":""\uC9E7\uC740 \uAC00\uBC29""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""stopped"":{""at"":""gather Wood 10"",""why"":""\uBD99\uC7A1\uD798 \u2014 \uB9C9\uD798, \uAE4C\uB2ED\uC740 why_ended"",""left"":[""store Wood base"",""home""]}},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB9C9\uD798 \u00B7 \uBC29\uAE08 \u2014 \uB098\uBB34\uAC00 \u0022\uC548\u0022 \uBCF4\uC784"",";
    const string G10 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":null,""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":null,""host_orders_open"":[],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G11 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uB530\uB984"",""note"":""\uBCF4\uACE0 #3 \uB2F5 \u2014 \uAE4C\uB2ED\uC740 last_decision""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uBBF8\uB8F8"",""note"":""\uB124 \uC9C0\uB09C \uB2F5(\uBCF4\uACE0 #2)\uC758 \uAE4C\uB2ED: \uCCB4\uB825\uC774 \uB0AE\uC544 \uAE30\uC9C0\uBD80\uD130""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G12 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB9C9\uD798"",""note"":""store Wood base \uB9C9\uD798(\uACC4\uD68D 1/2\uB2E8\uACC4)""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G13 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""gather CopperOre 5"",""ago_s"":40,""orders"":[1]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB2E4\uB978 \uBAA9\uD45C\uB85C \uBC14\uB01C \u00B7 \uBC29\uAE08 \u2014 \uC0C8 \uBAA9\uD45C: \uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",";
    const string G14 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5,""have"":0,""filled"":false,""why"":""""}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""report"":3,""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB2E4\uB978 \uBAA9\uD45C\uB85C \uBC14\uB01C \u00B7 \uBC29\uAE08 \u2014 \uAC19\uC740 \uBAA9\uD45C\uB97C \uB2E4\uC2DC \uBC1B\uC74C"",";
}
