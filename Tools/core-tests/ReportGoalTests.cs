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
using System.Text;
using System.Text.Json;

public static class ReportGoalTests
{
    static string Esc(string s) { var j = JsonSerializer.Serialize(s ?? ""); return j.Substring(1, j.Length - 2); }
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static void Check(bool ok, string what) => Program.Check(ok, what);

    // ---- the drawing before (AIPlanReport.Render at 7aa3f471b, its lines with the state read from g): only its unchanged fields are compared
    static string BeforeHead(GoalFacts g, Func<string, string> Esc)
    {
        var sb = new StringBuilder();
        float nowT = g.NowT;
        string gsrc = g.By;
        sb.Append(g.Real ? $"\"goal_now\":{{\"text\":\"{Esc(g.Text)}\",\"by\":\"{gsrc}\",\"for_s\":{(int)(nowT - g.StartTime)},\"mode\":\"{Esc(g.Mode)}\",\"second\":\"{Esc(g.Second)}\",\"where\":\"{Esc(g.Where)}\",\"count\":{g.Count},\"max_count\":{(g.MaxCount < 0 ? "null" : g.MaxCount.ToString())},\"max_order\":{(g.MaxOrder < 0 ? "null" : g.MaxOrder.ToString())}{(string.IsNullOrEmpty(g.Note) ? "" : $",\"note\":\"{Esc(g.Note)}\"")}}}," : $"\"goal_now\":{{\"text\":\"없음\",\"by\":\"{gsrc}\"}},");
        if (g.StepOk) sb.Append($"\"step\":{BeforeStepJson(g.CountIs, g.Count, g.StepHave, g.StepGot, g.StepBag, g.GatherMoreWord)},");
        else sb.Append("\"step\":null,");
        sb.Append($"\"extra\":{g.ExtraJson},");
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
            ExtraJson = "[{\"item\":\"Stone\",\"count\":5}]",
            Plan = plan, Dropped = dropped, Orders = orders,
            LastDecision = new DecisionFacts { Decision = "set", Steps = new List<string> { "gather Wood 10", "store Wood base" }, Order = "follow", Why = "\"나무\" 부탁", Report = 3, At = 455.2f, Unix = Unix - 45 },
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
        Rg0(); Rg1(); Rg2(); Rg3(); Rg5(); Rg6(); Rg8(); Rg9(); Rg10();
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
        string goals = Src("AIGoals.cs"), sr = Src("AIPlanner.StepResult.cs"), pl = Src("AIPlanner.cs");
        Check(goals.Contains("public (string Source, string Outcome, string Cls, string Why, EndBy By, StepResult Result) LastCleared;")
              && goals.Contains("public static (string Source, string Outcome, string Cls, string Why, EndBy By, StepResult Result) LastCleared { get => S.LastCleared; set => S.LastCleared = value; }")
              && goals.Contains("public static void ResetEnded() { S.Ended.Clear(); S.LastCleared = default; }"),
            "RG-1 wiring: AIGoals.LastCleared is stored per member in AIGoals.State and cleared by ResetEnded");
        Check(goals.Contains("if (real) LastCleared = (Goal.source, e.Outcome, e.Cls, e.Why, e.By, e.Result == null ? AIPlanner.NoteCleared(Goal, e.Outcome, e.By, e.Said ?? e.Why, Time.realtimeSinceStartup, ordersBefore: e.Orders, byAnswer: e.ByAnswer) : null);")
              && goals.Contains("if (Goal.IsReal) AIPlanner.NoteCleared(Goal, \"replaced\", EndBy.Replace, SameAim(Goal, g) ? \"같은 목표를 다시 받음\" : $\"새 목표: {g.Text}\", now, SameAim(Goal, g), byAnswer: AIPlanner.IsAnswerSource(g.source));")
              && goals.IndexOf("AIPlanner.NoteCleared(Goal, \"replaced\"", StringComparison.Ordinal) < goals.IndexOf("        Goal = g;\n", StringComparison.Ordinal),
            "RG-1 wiring: ClearGoal without a result and SetGoal over a running goal (before it is replaced) record the end (NoteCleared)");
        Check(sr.Contains("if (g == null || !g.IsReal || K3SideOwns(g.source)) return null;") && sr.Contains("r.SameAgain = sameAgain;") && sr.Contains("        LastEnd = r;")
              && sr.Contains("var r = AIStepResult.Cleared(outcome, by, why, string.IsNullOrEmpty(g.stepText) ? g.Text : g.stepText, g.source, at, UnixNow, AIStepResult.OrdersOf(g.hostOrders, CarriedIds(g.source), ordersBefore));")
              && sr.Contains("if (x.Path == StepPath.Orphaned && lc.Result != null && lc.Source == x.Source && ReferenceEquals(LastEnd, lc.Result)) AIStepResult.TakeCleared(r, lc.Result);")
              && Src("Core/AIReportGoal.cs").Contains("ReferenceEquals(g.LastEnd, g.Plan.Held.Result)") && !sr.Contains("ReferenceEquals(S.Last,"),
            "RG-1 wiring: NoteCleared (not the K3 side gather; the step's words or the goal's), RecordLast writes the last end, the Orphaned takeover, heldWhy on the last end");
        int goOn = sr.IndexOf("if (HostStoreGoOn(server, player, trigger, r.Step, r.Source)) return;", StringComparison.Ordinal), run = sr.IndexOf("RunSteps(server, player, r, AIStepResult.SettleSteps(", StringComparison.Ordinal);
        int k3 = sr.IndexOf("if (K3SideOwns(r.Source)) { K3SideEnded(", StringComparison.Ordinal);
        Check(goOn > 0 && run > goOn && k3 > 0 && k3 < goOn && goals.Contains("ClearGoal(new GoalEnd(x.EndWhy ?? x.Detail ?? \"\", done ? \"completed\" : \"blocked\"));")
              && Src("AIPlanner.CraftK3.cs").Contains("AIGoals.ClearGoal(new GoalEnd(\"K3 곁 원료 캐기 끝: 위쪽 답\", \"cancelled\"));"),
            "RG-1 the two ends not recorded (named exceptions): the K3 side gather (no result, no By, NoteCleared skips K3SideOwns) and a host store going on (Settle returns before RecordLast)");
        // who ended it, at each ClearGoal without a result
        Check(Src("AIBody.Commands.cs").Contains("AIBrain.ClearGoal(new GoalEnd(\"/ai stop\", \"cancelled\") { By = EndBy.Host, Orders = stopOrders });")
              && goals.Contains("ClearGoal(new GoalEnd(\"/ai goal 없음\", \"cancelled\") { By = EndBy.Host });")
              && pl.Contains("AIGoals.ClearGoal(new GoalEnd(ExpRun.UpperHoldWhy + a.why, \"cancelled\") { By = EndBy.Hold, Said = \"\", ByAnswer = true });")
              && pl.Contains("AIGoals.ClearGoal(new GoalEnd(endReason, \"cancelled\") { By = EndBy.Upper, ByAnswer = true });")
              && Src("AIPlanner.Materials.cs").Contains("하던 목표를 끝냄\", \"cancelled\") { By = EndBy.Upper, ByAnswer = true });")
              && Src("AIPlanner.Materials.cs").Contains("준비 단계를 넣어 다시 시작\", \"cancelled\") { By = EndBy.Code });")
              && Src("AIPlanner.CraftAsk.cs").Contains("원래 차례로 되돌림\", \"cancelled\") { By = EndBy.Code });")
              && Src("AIPlanner.CraftAsk.cs").Contains("뒤 단계 먼저\", \"cancelled\") { By = EndBy.Code });")
              && Src("AIPlanner.Share.cs").Contains("맡기기 단계를 앞에 넣어 다시 시작\", \"cancelled\") { By = EndBy.Code });")
              && pl.Contains("ClearedBy = mine ? lc.By : EndBy.None"),
            "RG-1 By at every ClearGoal without a result: Host (/ai stop, /ai goal 없음) · Hold · Upper (two) · Code (four); the Orphaned result reads it from LastCleared");
        Check(pl.Contains("S.LastEnd = null;") && pl.Contains("S.LastDecision = null; S.Orders.Clear();"), "RG-1 a reset clears the last end and the last decision with the last result");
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
        string goals = Src("AIGoals.cs"), pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs"), smelt = Src("AISmelt.cs"), share = Src("AIPlanner.Share.cs");
        Check(goals.Contains("HeldCut = -1, FromGoal = true, GoalStep = Goal.stepText, GoalOrders = Goal.hostOrders, Ended = AIPlanner.EndedOf(Goal) };") && pl.Contains("g.endWhy = \"\"; g.stepText = StepShown(st);")
              && goals.Contains("g.stepText = AIPlanner.StepTextOf(source);") && goals.IndexOf("g.stepText = AIPlanner.StepTextOf(source);", StringComparison.Ordinal) < goals.IndexOf("        Goal = g;\n", StringComparison.Ordinal)
              && sr.Contains("internal static string StepShown(PlanStep st) => st == null ? \"\" : st.Text + AIPlanCode.ReportMark(S.Plan.KindOf(st));")
              && sr.Contains("internal static string StepTextOf(string source) => S.Plan.Owns(source) && S.Plan.Current != null ? StepShown(S.Plan.Current) : \"\";")
              && Src("AIPlanner.CraftAsk.cs").Contains("SetGoalFrom(server, player, st.Do, st.Item, st.GoalCount, S.Plan.Source,"),
            "RG-2 stepText: a goal set for the plan takes the plan's step now (StartMovedStep's SetGoalFrom too), ApplyStepExtras the step it started; EndIn carries it");
        // the key words: the modules that compare the step's words get Step (the goal's text), as before
        Check(sr.Contains("string unused = AISmelt.UnusedAfterStep(r.Source, r.Step);") && sr.Contains("OverlapPutDone(r.Source, r.Step);") && sr.Contains("ShareAfterDone(server, player, r.Step, r.Source);")
              && smelt.Contains("s.unusedSource = g.source; s.unusedText = g.Text;") && smelt.Contains("return u != null && s.unusedSource == source && s.unusedText == goalText ? u : null;")
              && smelt.Contains("s.putDoneText == goalText") && smelt.Contains("s.owedText == goalText") && share.Contains("string owed = AISmelt.OwedAfterStep(source, goalText);")
              && share.Contains("PickupAfterDone(server, player, goalText, source);"),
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
        string pl = Src("AIPlanner.cs"), share = Src("AIPlanner.Share.cs"), cs = Src("AIPlanner.ChestSort.cs");
        Check(pl.Contains("private static void SetOrder(HostOrder o, string st, string note, string why) => AIHostOrders.Change(o, st, note, why, OnOrderChanged);")   // :526
              && pl.Contains("            OrderNoteValue.OfAnswer(_reqReport, a.why), a.why, OnOrderChanged,\n            m => AIPlayerSpikeMod.Log($\"ORDER {AIAgent.Cur.Name} (report #{_reqReport}): {m}\"), out explicitFollow);")
              && pl.Contains("AIHostOrders.Change(lo, \"미룸\", OrderNoteValue.OfAnswer(_reqReport, a.why), \"hold: \" + a.why, OnOrderChanged);")
              && pl.Contains("Why = a.why ?? \"\", Report = _reqReport, At = now, Unix = UnixNow };")   // :1707
              && pl.Contains("if (S.Plan.Active) S.Plan.Stop($\"hold: {a.why}\", _reqReport, \"hold\");")   // :856
              && pl.Contains("AIGoals.ClearGoal(new GoalEnd(ExpRun.UpperHoldWhy + a.why, \"cancelled\") { By = EndBy.Hold, Said = \"\", ByAnswer = true });")   // :861
              && pl.Contains("AddOrderEvent(o, why);") && Src("AIPlanner.StepResult.cs").Contains("string line = $\"호스트 지시 #{o.Id}을 {o.State}({AIHostOrders.EventWhy(o, why)})\", full = $\"호스트 지시 #{o.Id}을 {o.State}({why})\";")   // :510
              && share.Contains("Detail = $\"{AIPlanShare.Label(kind)} 건너뜀 — {why}\"")   // Share :40
              && share.Contains("AIGoals.EndIn(StepPath.EmptyPass, emptyText, \"빈손 꺼내기 — 완료 아님: \" + emptyText)")   // Share :552
              && cs.Contains("\"상자 건너뜀\" + (why != \"\" ? \" — \" + AIChestSortPlan.Bare(why) : \"\")"),   // ChestSort :85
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
            string goals = Src("AIGoals.cs");
            int noted = goals.IndexOf("if (Goal.IsReal) AIPlanner.NoteCleared(Goal, \"replaced\"", StringComparison.Ordinal), onHost = goals.IndexOf("AIPlanner.OnHostGoal(server, player, g.Text);", StringComparison.Ordinal);
            Check(Join(set) == "5" && Join(done.Orders) == "5" && Join(replaced.Orders) == "5" && Field(Ended(done), "goal") == "[5]" && Field(Beside(replaced), "last_ended") == "[5]" && noted > 0 && onHost > noted,
                "RG-6 a host /ai goal: its order #5 on its end and on its replace (SetGoal records the end before OnHostGoal stops the order)");
        }
        // /ai stop: Disable closes every open order (멈춤) before the goal is cleared — the stop reads them first and passes them on
        {
            var l = new AIHostOrders(); Order(l, 1, "@ChatGPT 나무 10개", "따름", Src4);
            int[] set = new int[0];   // the goal was set before the order was followed (a keep answer's follow): only the end reads it
            int[] before = Ids(l, Src4);
            string owed = null, endedSrc = null; bool next = false, watch = false;
            string ev = AIPlanStop.Apply(new AIPlanQueue(), l, "/ai stop", null, ref owed, ref endedSrc, ref next, ref watch);
            int[] after = Ids(l, Src4);
            var lost = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, null));
            var r = AIStepResult.Cleared("cancelled", EndBy.Host, "/ai stop", "gather Wood 10", Src4, 470f, Unix - 5, AIStepResult.OrdersOf(set, after, before));
            Check(ev != null && l.Find(1).State == "멈춤" && after.Length == 0 && lost.Orders.Length == 0 && Join(r.Orders) == "1" && Field(Ended(r), "goal") == "[1]" && r.Word == "호스트가 취소",
                $"RG-6 /ai stop: read after Disable the orders are [] (closed); read before it the end carries orders [1] ({Field(Ended(r), "goal")})");
            string cmds = Src("AIBody.Commands.cs"), goals = Src("AIGoals.cs"), sr = Src("AIPlanner.StepResult.cs");
            int read = cmds.IndexOf("int[] stopOrders = AIPlanner.CarriedIds(AIBrain.Goal.source);", StringComparison.Ordinal), dis = cmds.IndexOf("AIPlanner.Disable(\"/ai stop\", server, player);", StringComparison.Ordinal),
                clear = cmds.IndexOf("AIBrain.ClearGoal(new GoalEnd(\"/ai stop\", \"cancelled\") { By = EndBy.Host, Orders = stopOrders });", StringComparison.Ordinal);
            Check(read > 0 && dis > read && clear > dis && goals.Contains("AIPlanner.NoteCleared(Goal, e.Outcome, e.By, e.Said ?? e.Why, Time.realtimeSinceStartup, ordersBefore: e.Orders, byAnswer: e.ByAnswer)")
                  && sr.Contains("AIStepResult.OrdersOf(g.hostOrders, CarriedIds(g.source), ordersBefore)") && sr.Contains("internal static int[] CarriedIds(string source) => S.Orders.Carried(source).ConvertAll(o => o.Id).ToArray();"),
                "RG-6 /ai stop wiring: the orders read before Disable, passed in GoalEnd.Orders to ClearGoal, NoteCleared adds them to the set ones and the ones followed now");
        }
        // a step that could not start: no goal ran — the orders its source followed at Decide
        {
            var l = new AIHostOrders(); Order(l, 3, "@ChatGPT 상자에 넣어", "따름", Src4);
            var r = EndOf(StepPath.CannotStart, "store Wood base", null, Ids(l, Src4));
            Check(Join(r.Orders) == "3" && r.Shown == "store Wood base" && Field(Ended(r), "goal") == "[3]"
                  && Src("AIPlanner.StepResult.cs").Contains("x.Carried = CarriedIds(x.Source);") && Src("AIPlanner.cs").Contains("var r = DecideNow(new StepEndIn { Path = StepPath.CannotStart,"),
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
            string pl = Src("AIPlanner.cs");
            int holdClear = pl.IndexOf("AIGoals.ClearGoal(new GoalEnd(ExpRun.UpperHoldWhy + a.why, \"cancelled\") { By = EndBy.Hold, Said = \"\", ByAnswer = true });", StringComparison.Ordinal), putOff = pl.IndexOf("S.Orders.PutOff(goalSrc,", StringComparison.Ordinal);
            Check(bound && joined.Source == Src4 && Join(set) == "1" && Join(r.Orders) == "1,4" && Join(held.Orders) == "1,4" && Field(Beside(r), "last_ended") == "[1,4]" && holdClear > 0 && putOff > holdClear,
                $"RG-6 an order followed while the goal ran (keep): bound via BindKeepFollow and carried with the set one ({Join(r.Orders)}); a hold clears the goal before it puts the orders off");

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
            string goals = Src("AIGoals.cs");
            var g = Facts(); g.Real = false; g.By = "none"; g.DownGoal = "구리 광석(CopperOre) 5개 모으기";
            Check(goals.Contains("        g.hostOrders = AIPlanner.Cur.Orders.Carried(source).ConvertAll(o => o.Id).ToArray();") && !goals.Contains("if (g.countIs != \"\") g.hostOrders")
                  && goals.Contains("GoalStep = Goal.stepText, GoalOrders = Goal.hostOrders, Ended = AIPlanner.EndedOf(Goal) };") && goals.Contains("if (g == null || (g.kind != GoalKind.Gather && g.kind != GoalKind.Craft)) return;")
                  && Field(g, "goal") == null && Field(Ended(null), "goal") == null,
                "RG-6 every goal keeps its set orders (recent_ended still rows only gather / craft); EndIn passes them; a down goal or no end: no orders key");
        }
        // B8: body report_unix is the report's Gather clock (ReportFacts.Unix, returned on BuiltReport); B3: a reset clears the last end and decision
        {
            string gf = Src("AIPlanner.GoalFacts.cs"), reset = Src("AIPlanner.cs"), rp = Src("AIPlanReport.cs"), rg = Src("AIReportGather.cs");
            int at = reset.IndexOf("public static void Reset(string why = \"reset\")", StringComparison.Ordinal); reset = at < 0 ? "" : reset.Substring(at, Math.Min(3000, reset.Length - at));
            Check(gf.Contains("NowT = f.NowT, Unix = f.Unix,")
                  && rp.Contains("internal sealed class BuiltReport")
                  && rp.Contains("internal static BuiltReport BuildReport(World server, Entity player, string trigger, out int reportId)")
                  && rp.Contains("Unix = f.Unix,")
                  && rg.Contains("F.ReportId = ++S._reportId;") && rg.Contains("reportId = F.ReportId;")
                  && !Src("AIPlanner.cs").Contains("public GoalFacts ReportGoal") && !Src("AIPlanner.cs").Contains("public ReportGearFacts ReportGear") && !Src("AIPlanner.cs").Contains("public ReportStockFacts ReportStock")
                  && !Src("AIPlanner.cs").Contains("S.ReportGoal") && !Src("AIPlanner.cs").Contains("S.ReportGear") && !Src("AIPlanner.cs").Contains("S.ReportStock"),
                "RG-6 B8: body report_unix = BuiltReport.Unix from Gather, reportId is written via out immediately on increment, and State has no Report* snapshot fields");
            Check(reset.Contains("S.LastEnd = null;") && reset.Contains("S.LastDecision = null;"), "RG-6 B3: AIPlanner.Reset clears the last end and the last decision (WORLDSWAP too)");
            string plAll = Src("AIPlanner.cs");
            int sendPos = plAll.IndexOf("if (!S._reqHeld) { RecordsFailedBefore(rid); _req.SendWebRequest(); ClearSentEvents(built.SentEvents, built.SentChestHostGen); }", StringComparison.Ordinal);
            Check(rg.Contains("F.SentEvents = F.Events;")
                  && rg.Contains("F.SentChestHostGen = S._chestHostGen;")
                  && rp.Contains("SentEvents = f.SentEvents,")
                  && rp.Contains("SentChestHostGen = f.SentChestHostGen,")
                  && sendPos > 0
                  && !plAll.Contains("Calls++;\n        ClearEvents();")
                  && plAll.Contains("internal static void ClearSentEvents(List<string> sentEvents, int sentChestHostGen)")
                  && plAll.Contains("if (S._chestHostGen == sentChestHostGen) S.ChestHostEvent = false;")
                  && plAll.Contains("private static void SendHeldRequest()")
                  && plAll.Contains("private static void FinishAnswer(World server, Entity player, float now, UnityWebRequest req)")
                  && plAll.Contains("if (S._inAnswer)")
                  && reset.Contains("S._inAnswer = false;"),
                "RG-6 delayed-send settlement captures SentEvents/SentChestHostGen, settles only on actual send, and FinishAnswer guards synchronous Report via _inAnswer");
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
        string core = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIStepResult.cs"));
        Check(!core.Contains("OutcomeWord(string outcome, string cause)") && !core.Contains("ByOfCause(")
              && core.Contains("Set(r, o, OutcomeWord(o, x.ClearedBy), \"plan_step_failed\", false);"),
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
                l.Add($"{s.GetProperty("at").GetString()}/{s.GetProperty("do").GetString()}/{s.GetProperty("item").GetString()}/{s.GetProperty("count").GetInt32()}/{s.GetProperty("count_is").GetString()}/{s.GetProperty("mode").GetString()}/{s.GetProperty("where").GetString()}");
            return string.Join(" | ", l);
        }
        List<PlanStep> Four() => new List<PlanStep> { new PlanStep("gather", "Wood", 10), new PlanStep("craft", "WoodHelm", 2) { CountIs = "more" }, new PlanStep("smelt", "CopperBar", 5, "station:Furnace@3,4", mode: "take"), new PlanStep("home", null, 0) };
        GoalFacts With(Action<GoalFacts> f)
        {
            var g = Facts(); g.Plan.Set("llm:gpt#4", Four()); g.Do = "gather"; g.Item = "Wood";
            g.Orders.Find(2).Goal = new OrderGoal { Do = "gather", Item = "Wood", Count = 5 };
            f?.Invoke(g);
            g.Steps = AIReportGoal.StepsOf(g.Plan); g.SideOrders = AIReportGoal.OrdersOf(g.Orders);
            return g;
        }
        string Want(string at) => $"{at}/craft/WoodHelm/2/more// | {at}/smelt/CopperBar/5//take/station:Furnace@3,4 | {at}/home//0///";

        var g0 = With(null); var j = Side(g0); var plan = Obj(Draw(g0)).GetProperty("plan");
        var now = j.GetProperty("now");
        Check(j.GetProperty("v").GetInt32() == AIReportGoal.SideV && AIReportGoal.SideV == 3 && now.GetProperty("do").GetString() == "gather" && now.GetProperty("item").GetString() == "Wood"
              && now.GetProperty("count").GetInt32() == 10 && now.GetProperty("count_is").GetString() == "total" && now.GetProperty("mode").GetString() == "" && now.GetProperty("slot").GetInt32() == -1,
            "RG-9 now: the running goal's kind (wire word), item, count, count_is, mode and slot");
        var gSlot = With(g => { g.Do = "maintain"; g.Item = "CopperMiningPick"; g.Mode = "repair"; g.Slot = 14; });
        Check(Side(gSlot).GetProperty("now").GetProperty("slot").GetInt32() == 14, "RG-9 now.slot carries the running goal slot");
        Check(StepsOf(j) == Want("next") && plan.GetProperty("next").GetArrayLength() == 3 && !plan.TryGetProperty("stopped", out _),
            $"RG-9 plan: a running plan's steps after the one running, in plan.next's order (count_is, mode, where as values): {StepsOf(j)}");
        var o = j.GetProperty("orders");
        Check(o.GetArrayLength() == 2 && o[0].GetProperty("id").GetInt32() == 1 && o[0].GetProperty("state").GetString() == "따름" && o[0].GetProperty("goal").ValueKind == JsonValueKind.Null
              && o[1].GetProperty("id").GetInt32() == 2 && o[1].GetProperty("state").GetString() == "받음" && o[1].GetProperty("goal").GetProperty("do").GetString() == "gather"
              && o[1].GetProperty("goal").GetProperty("item").GetString() == "Wood" && o[1].GetProperty("goal").GetProperty("count").GetInt32() == 5,
            "RG-9 orders: every order the member holds, oldest first, its id and state; a /ai goal's goal values, a chat line's goal null");
        var gs = With(g => g.Plan.Stop("호스트가 /ai goal로 목표를 걸었음")); var js = Side(gs); var ps = Obj(Draw(gs)).GetProperty("plan");
        Check(StepsOf(js) == Want("left") && ps.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3 && !ps.TryGetProperty("next", out _),
            $"RG-9 plan: a stopped plan's steps left, as plan.stopped.left: {StepsOf(js)}");
        var gh = With(g => { g.Plan.Hold(Result("gather Wood 10", "llm:gpt#4", StepPath.ExecBlocked), 480f); }); var jh = Side(gh); var ph = Obj(Draw(gh)).GetProperty("plan");
        Check(gh.Plan.IsHeld && StepsOf(jh) == "held/gather/Wood/10/// | " + Want("left") && jh.GetProperty("plan")[0].GetProperty("slot").GetInt32() == -1 && ph.GetProperty("stopped").GetProperty("left").GetArrayLength() == 3,
            $"RG-9 plan: a held plan includes its held step followed by plan.stopped.left (with slot): {StepsOf(jh)}");
        var gn = With(g => { g.Real = false; g.By = "none"; g.Plan.Clear(); }); var jn = Side(gn);
        Check(jn.GetProperty("now").ValueKind == JsonValueKind.Null && jn.GetProperty("plan").GetArrayLength() == 0 && AIReportGoal.BridgeJson(null, Esc) == "{\"v\":0}",
            "RG-9 no goal: now null; no plan: no steps; no goal facts at all: {\"v\":0} (the bridge: not known)");
        var gq = With(g => g.Plan.Set("llm:gpt#4", new List<PlanStep> { new PlanStep("gather", "Wood", 1), new PlanStep("goto", null, 0, "tile:1,2\"x\\y") }));
        Check(Side(gq).GetProperty("plan")[0].GetProperty("where").GetString() == "tile:1,2\"x\\y", "RG-9 the values escaped: the JSON reads back the where as it is");
        // last: the last end's values — a held plan's maintain step that could not start (goal shows the step's words), a goal's end
        // (EndIn's values), a Cleared end (NoteCleared's), an Orphaned result (the Cleared end's), an end whose values are not known
        // (its wire do alone), no end (null)
        string Last(GoalFacts g) => Side(g).GetProperty("last").GetRawText();
        var maint = new PlanStep("maintain", "CopperMiningPick", 0, "station:SalvageAndRepairStation@-40,15", slot: 14, mode: "repair");
        var cannot = AIStepResult.Decide(new StepEndIn { Path = StepPath.CannotStart, Step = maint.Text, Source = "llm:gemini#3", GoalDo = "maintain", Detail = "ScrapPart 1개 부족(main 0/1)", DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(maint) });
        var gm = With(g => { g.Real = false; g.By = "none"; g.LastEnd = cannot; g.Plan.Hold(cannot, 480f); });
        var om = Obj(Draw(gm));
        Check(Last(gm) == "{\"do\":\"maintain\",\"item\":\"CopperMiningPick\",\"mode\":\"repair\",\"slot\":14}" && om.GetProperty("goal").GetProperty("text").GetString() == maint.Text && Side(gm).GetProperty("now").ValueKind == JsonValueKind.Null,
            $"RG-9 last: a held plan's maintain step — goal shows the step's words ({maint.Text}), last its values: {Last(gm)}");
        var goalEnd = AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "장비 정비 repair 1회 · item=WoodSword · slot=6", Source = "host", GoalDo = "maintain", DoneN = -1, GroundCut = -1, HeldCut = -1, FromGoal = true,
            Ended = new EndedGoal { Do = "maintain", Item = "WoodSword", Mode = "repair", Slot = 6 } });
        var known = AIStepResult.Cleared("cancelled", EndBy.Hold, "", "gather Wood 10", "llm:gpt#4", 470f, Unix, null); known.Ended = new EndedGoal { Do = "gather", Item = "Wood" };
        var orphan = AIStepResult.Decide(new StepEndIn { Path = StepPath.Orphaned, Step = "gather Wood 10", Source = "llm:gpt#4", GoalDo = "gather", Detail = "목표가 계획 밖에서 지워짐", DoneN = -1, GroundCut = -1, HeldCut = -1 });
        AIStepResult.TakeCleared(orphan, known);
        var bare = Result("store CopperOre base", "llm:gpt#3");
        Check(Last(With(g => g.LastEnd = goalEnd)) == "{\"do\":\"maintain\",\"item\":\"WoodSword\",\"mode\":\"repair\",\"slot\":6}" && Last(With(g => g.LastEnd = known)) == "{\"do\":\"gather\",\"item\":\"Wood\",\"mode\":\"\",\"slot\":-1}"
              && ReferenceEquals(orphan.Ended, known.Ended) && Last(With(g => g.LastEnd = bare)) == "{\"do\":\"gather\",\"item\":\"\",\"mode\":\"\",\"slot\":-1}" && Last(With(g => g.LastEnd = null)) == "null",
            "RG-9 last: a goal's end and a Cleared end carry their values, an Orphaned result the Cleared end's; values not known: the wire do alone; no end: null");
        var ok0 = EndedGoal.Of(new PlanStep("gather", "null", 3));
        Check(EndedGoal.Of(null) == null && ok0.Item == "" && ok0.Slot == -1 && ok0.Mode == "", "RG-9 EndedGoal.Of: a step's do, item (none: \"\"), mode and slot (-1 none)");

        string pl = Src("AIPlanner.cs"), gf = Src("AIPlanner.GoalFacts.cs"), rp = Src("AIPlanReport.cs"), goals = Src("AIGoals.cs");
        Check(pl.Contains("var built = BuildReport(server, player, trigger, out rid);")
              && pl.Contains("\\\"goal_rev\\\":{AIBrain.GoalRevision},\\\"goal_facts\\\":{AIReportGoal.BridgeJson(built.Goal, AIPlanReport.EscOf)},\\\"gear_facts\\\":{AIReportGear.BridgeJson(built.Gear, AIPlanReport.EscOf)},\\\"vitals_facts\\\":{AIReportVitals.BridgeJson(built.Vitals, AIPlanReport.EscOf)},\\\"world_facts\\\":{AIReportWorld.BridgeJson(built.World, AIPlanReport.EscOf)},\\\"report_unix\\\":{built.Unix},\\\"report\\\":{report},\\\"stock\\\":{AIReportStock.BridgeJson(built.Stock)}}}\";")
              && rp.Contains("Goal = f.Goal,") && rp.Contains("Gear = f.Gear,") && rp.Contains("Stock = f.Stock,") && rp.Contains("World = f.World,")
              && gf.Contains("Steps = AIReportGoal.StepsOf(S.Plan), SideOrders = AIReportGoal.OrdersOf(S.Orders),") && gf.Contains("Do = cg.IsReal ? AIGoalKinds.Of(cg.kind)?.WireName ?? \"\" : \"\", Item = cg.item == ObjectID.None ? \"\" : cg.item.ToString(),"),
            "RG-9 wiring: Gather takes the values, BuildReport returns them locally in BuiltReport, and ReportImpl serializes them beside report");
        int setAt = goals.IndexOf("        Goal = g;\n", StringComparison.Ordinal), hostAt = goals.IndexOf("AIPlanner.OnHostGoal(server, player, g.Text);", StringComparison.Ordinal);
        Check(pl.Contains("Source = \"host\", Goal = OrderGoalOf(AIGoals.Goal), Line = \"cmd#\" + AIPlayerSpikeMod.HostCommandSeq })") && pl.Contains("State = \"받음\", Line = lineSeq > 0 ? \"chat#\" + lineSeq : \"\" })")
              && setAt > 0 && hostAt > setAt && gf.Contains("Do = AIGoalKinds.Of(g.kind)?.WireName ?? \"\", Item = g.item == ObjectID.None ? \"\" : g.item.ToString(), Count = g.count"),
            "RG-9 wiring: the /ai goal order keeps the goal just set (SetGoal sets Goal before OnHostGoal), a chat order none");
        string sr = Src("AIPlanner.StepResult.cs");
        Check(goals.Contains("GoalStep = Goal.stepText, GoalOrders = Goal.hostOrders, Ended = AIPlanner.EndedOf(Goal) };") && sr.Contains("r.SameAgain = sameAgain; r.Ended = EndedOf(g);")
              && pl.Contains("Detail = bad, DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(st), Shown = StepShown(st) });") && sr.Contains("Detail = words, DoneN = -1, GroundCut = -1, HeldCut = -1, Ended = EndedGoal.Of(st), Shown = StepShown(st) }), queue);")
              && sr.Contains("Mode = g.mode ?? \"\", Slot = g.slot };"),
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
        // the order event: an answer's change points (the words before its why kept), other changes as they are
        var l = new AIHostOrders(); var h = new HostOrder { Id = 5, Text = "x", At = 0f, State = "따름" }; l.Add(h, null);
        string ev = null; OrderChanged cb = (o, was, why) => ev = $"호스트 지시 #{o.Id}을 {o.State}({AIHostOrders.EventWhy(o, why)})";
        AIHostOrders.Change(h, "미룸", OrderNoteValue.OfAnswer(K, W), "hold: " + W, cb); string holdEv = ev;
        var l2 = new AIHostOrders(); var d = new HostOrder { Id = 6, Text = "y", At = 0f, State = "받음" }; l2.Add(d, null);
        l2.ApplyAnswer("drop", null, "host_said", 6, false, OrderNoteValue.OfAnswer(K, W), W, cb, null); string dropEv = ev;
        var p = new HostOrder { Id = 7, Text = "z", At = 0f, State = "따름", Source = "llm:a#1" }; var l3 = new AIHostOrders(); l3.Add(p, null);
        l3.PutOff("llm:a#1", null, "hold로 내려놓음: 다녀올게", "hold", cb); string putEv = ev;
        p.State = "따름"; p.Source = "llm:a#1"; l3.GoalEnded("llm:a#1", false, blocked, cb); string resEv = ev;
        Check(holdEv == $"호스트 지시 #5을 미룸(hold, {pointer})" && dropEv == $"호스트 지시 #6을 포기({pointer})" && putEv == "호스트 지시 #7을 미룸(hold)" && resEv == "호스트 지시 #7을 막힘(따르던 단계 막힘)",
            $"RG-10 the order event: a hold's and another answer's change point to last_decision; a put-off and a result's change as they are ({holdEv} | {dropEv} | {putEv} | {resEv})");
        // the order event a report shows: a pointer while its answer is the report's last_decision, else the line in full (the line kept
        // with its answer as a value, AIOrderEvents); other lines as they are
        string evNow = holdEv, other2 = "계획 1/2단계 완료: gather Wood 10";
        AIOrderEvents.Note(evNow, K, $"호스트 지시 #5을 미룸(hold: {W})");
        var shown = AIOrderEvents.For(new List<string> { evNow, other2 }, K); var later = AIOrderEvents.For(new List<string> { evNow, other2 }, K + 1);
        Check(shown[0] == evNow && later[0] == $"호스트 지시 #5을 미룸(hold: {W})" && shown[1] == other2 && later[1] == other2 && AIOrderEvents.For(null, K) == null,
            "RG-10 the order event shown by the report's last_decision: its answer → the pointer; a later answer → the line with the why in full");
        // a hold puts off the other followed orders with this answer's note (a pointer while it is last_decision), not its say or why again
        var ho = new AIHostOrders(); var f1 = new HostOrder { Id = 1, Text = "a", At = 0f, State = "따름", Source = "llm:a#1" }; ho.Add(f1, null);
        ho.PutOff("llm:a#1", null, OrderNoteValue.OfAnswer(K, W), "hold", cb);
        Check(f1.State == "미룸" && AIHostOrders.NoteText(f1, K) == "보고 #12 답 — 까닭은 last_decision" && AIHostOrders.NoteText(f1, K + 1) == PrefixedW && ev == "호스트 지시 #1을 미룸(hold)"
              && AIHostOrders.NoteText(f1, K + 1, K) == "보고 #12 답 — 까닭은 why_ended" && AIHostOrders.NoteText(f1, K + 1, 0, 4) == "보고 #12 답 — 까닭은 지시 #4 메모"
              && AIHostOrders.NoteText(f1, K + 1, 0, 1) == PrefixedW && AIHostOrders.NoteText(f1, K, K, 4) == "보고 #12 답 — 까닭은 last_decision",
            "RG-10 a hold's put-off orders: the note is this answer — a pointer to last_decision while it is that answer, to why_ended while the last end is that answer's, to the order carrying it, else its prefixed why; the event 'hold'");
        // a refusing hold (no end): its event line points to last_decision, a later report's shows it with the why in full
        string refuse = $"호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold, {pointer}). 하던 계획 1/2단계은(는) 그대로 계속함", refuseFull = $"호스트 부탁 #5을(를) 지금 하지 않음(미룸, hold: {W}). 하던 계획 1/2단계은(는) 그대로 계속함";
        AIOrderEvents.Note(refuse, K, refuseFull);
        string plRefuse = Src("AIPlanner.cs");
        Check(AIOrderEvents.For(new List<string> { refuse }, K)[0] == refuse && AIOrderEvents.For(new List<string> { refuse }, K + 1)[0] == refuseFull
              && plRefuse.Contains("string refuse = $\"호스트 부탁 #{lo?.Id}을(를) 지금 하지 않음({lo?.State}, hold, {AIStepResult.AnswerPointer(_reqReport)}). 하던 {running}은(는) 그대로 계속함\"; AddEvent(refuse, true); AIOrderEvents.Note(refuse, _reqReport, $\"호스트 부탁 #{lo?.Id}을(를) 지금 하지 않음({lo?.State}, hold: {a.why}). 하던 {running}은(는) 그대로 계속함\");"),
            "RG-10 a refusing hold's event line: a pointer to last_decision (no cut), the why in full when a later answer is last_decision");
        // /ai stop: one event line naming every order it closed; the closings write no line each (OnOrderStopped)
        var so = new AIHostOrders(); so.Add(new HostOrder { Id = 1, Text = "a", At = 0f, State = "따름", Source = "llm:a#1" }, null); so.Add(new HostOrder { Id = 3, Text = "b", At = 0f, State = "미룸" }, null);
        var sq = new AIPlanQueue(); sq.Set("llm:a#1", new List<PlanStep> { new PlanStep("gather", "Wood", 1) });
        string ow = null, es = null; bool nx = false, hw = false; var seen = new List<int>();
        string stopEv = AIPlanStop.Apply(sq, so, "/ai stop", (o, was, why) => seen.Add(o.Id), ref ow, ref es, ref nx, ref hw);
        string plStop = Src("AIPlanner.cs"), srStop = Src("AIPlanner.GoalFacts.cs");
        int stopFn = srStop.IndexOf("private static void OnOrderStopped(HostOrder o, string was, string why)", StringComparison.Ordinal), stopEnd = stopFn < 0 ? -1 : srStop.IndexOf("\n    }", stopFn, StringComparison.Ordinal);
        Check(stopEv == "호스트가 멈춤(/ai stop, 열린 지시 2개 닫음: #1 #3, 계획 버림)" && string.Join(",", seen) == "1,3"
              && plStop.Contains("string ev = AIPlanStop.Apply(st.Plan, st.Orders, why, OnOrderStopped,") && stopEnd > stopFn && !srStop.Substring(stopFn, stopEnd - stopFn).Contains("AddEvent("),
            $"RG-10 /ai stop: one event line with every order it closed ({stopEv}); the closings are logged and recorded, no line each");
        // the wiring: the hold's stop and end, the answer's ends marked, the set's source the one IsAnswerSource names, last_decision set
        // before the hold and the set apply it
        string pl = Src("AIPlanner.cs"), sr = Src("AIPlanner.StepResult.cs"), goals = Src("AIGoals.cs");
        int ld = pl.IndexOf("S.LastDecision = new DecisionFacts {", StringComparison.Ordinal), hold = pl.IndexOf("ApplyHold(server, player, now, a, holdMeaning, S.Orders.Latest, secs, reply.RecallSummaryRaw);", StringComparison.Ordinal),
            set = pl.IndexOf("string src = $\"llm:{AIAgent.Cur.Id}#{_reqReport}\";", StringComparison.Ordinal), onOrder = pl.IndexOf("try { followed = OnOrder(server, player, now, a,", StringComparison.Ordinal);
        Check(ld > 0 && hold > ld && set > ld && onOrder > 0 && onOrder < ld && pl.Contains("Why = a.why ?? \"\", Report = _reqReport,")
              && sr.Contains("if (byAnswer && LastAnswer != null) { r.Answer = LastAnswer.Report; r.AnswerWhy = LastAnswer.Why; }") && Src("AIPlanner.GoalFacts.cs").Contains("private static DecisionFacts LastAnswer => S.LastDecision;")
              && sr.Contains("internal static bool IsAnswerSource(string source) => LastAnswer != null && source == $\"llm:{AIAgent.Cur.Id}#{LastAnswer.Report}\";")
              && pl.Contains("AddOrderEvent(o, why);") && Src("AIPlanner.StepResult.cs").Contains("string line = $\"호스트 지시 #{o.Id}을 {o.State}({AIHostOrders.EventWhy(o, why)})\", full = $\"호스트 지시 #{o.Id}을 {o.State}({why})\";")
              && pl.Contains("if (S.Plan.Active) S.Plan.Stop($\"hold: {a.why}\", _reqReport, \"hold\");")
              && pl.Contains("{ By = EndBy.Hold, Said = \"\", ByAnswer = true });") && goals.Contains("byAnswer: AIPlanner.IsAnswerSource(g.source));")
              && Src("Core/AIReportGoal.cs").Contains("AIStepResult.WhyEndedIn(g.LastEnd, g.Unix, g.LastDecision?.Report ?? 0)") && Src("Core/AIReportGoal.cs").Contains("g.Plan.ReportJson(esc, heldWhy, g.LastDecision?.Report ?? 0, g.PlanShort)")
              && Src("AIPlanner.StepResult.cs").Contains("if (_events.Count > 0 && ReferenceEquals(_events[_events.Count - 1], line)) AIOrderEvents.Note(line, o.NoteReport, full);"),
            "RG-10 wiring: last_decision is set after the order changes and before the hold and the set apply (one answer: its report number); the ends it makes take it; the report draws by last_decision's report");
    }

    // ---- the goldens (the three parts' bytes, an ended goal's orders with them; RG_DUMP=<file> writes what the parts draw now)
    const string G0 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G1 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G2 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G3 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""more"",""count"":10,""acquired"":3,""bag"":5,""left"":7,""close"":false,""more"":""ready""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G4 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""broken"":1,""left"":3,""close"":false},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G5 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":null,""recent_ended"":[],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G6 = @"""goal"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G7 = @"""goal"":{""source"":"""",""text"":""\uAD6C\uB9AC \uAD11\uC11D(CopperOre) 5\uAC1C \uBAA8\uC73C\uAE30""},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G8 = @"""goal"":{""source"":"""",""text"":""""},""goal_now"":{""text"":""없음"",""by"":""none""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":null,""why_ended"":"""",";
    const string G9 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#4"",""text"":""gather Wood 10"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":null,""max_order"":null,""note"":""\uC9E7\uC740 \uAC00\uBC29""},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""stopped"":{""at"":""gather Wood 10"",""why"":""\uBD99\uC7A1\uD798 \u2014 \uB9C9\uD798, \uAE4C\uB2ED\uC740 why_ended"",""left"":[""store Wood base"",""home""]}},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB9C9\uD798 \u00B7 \uBC29\uAE08 \u2014 \uB098\uBB34\uAC00 \u0022\uC548\u0022 \uBCF4\uC784"",";
    const string G10 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":null,""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":null,""host_orders_open"":[],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G11 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uB530\uB984"",""note"":""\uBCF4\uACE0 #3 \uB2F5 \u2014 \uAE4C\uB2ED\uC740 last_decision""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uBBF8\uB8F8"",""note"":""\uB124 \uC9C0\uB09C \uB2F5(\uBCF4\uACE0 #2)\uC758 \uAE4C\uB2ED: \uCCB4\uB825\uC774 \uB0AE\uC544 \uAE30\uC9C0\uBD80\uD130""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G12 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""store CopperOre base"",""ago_s"":30,""orders"":[]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB9C9\uD798"",""note"":""store Wood base \uB9C9\uD798(\uACC4\uD68D 1/2\uB2E8\uACC4)""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uC644\uB8CC \u00B7 \uBC29\uAE08 \u2014 \uC694\uCCAD \uC218\uB7C9 \uD655\uBCF4 \u002210/10\u0022"",";
    const string G13 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""last_ended"":{""source"":""llm:gpt#3"",""text"":""gather CopperOre 5"",""ago_s"":40,""orders"":[1]},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB2E4\uB978 \uBAA9\uD45C\uB85C \uBC14\uB01C \u00B7 \uBC29\uAE08 \u2014 \uC0C8 \uBAA9\uD45C: \uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",";
    const string G14 = @"""goal"":{""source"":""llm:gpt#4"",""now"":true},""goal_now"":{""text"":""\uB098\uBB34(Wood) 10\uAC1C \uBAA8\uC73C\uAE30"",""by"":""me"",""for_s"":39,""mode"":"""",""second"":"""",""where"":"""",""count"":10,""max_count"":30,""max_order"":1},""step"":{""count_is"":""total"",""count"":10,""have"":7,""bag"":5,""chests"":2,""broken"":1,""left"":3,""close"":false,""over"":0,""more"":""on""},""recent_ended"":[{""do"":""craft"",""item"":""WoodHelm"",""count"":1,""count_is"":""total"",""end"":""blocked"",""by"":null,""got"":0,""have_then"":0,""have_now"":0,""ago_s"":10,""orders"":[],""over"":null,""more_stop"":""heal""},{""do"":""gather"",""item"":""Wood"",""count"":10,""count_is"":""more"",""end"":""replaced"",""by"":""craft WoodHelm 1"",""got"":null,""have_then"":null,""have_now"":14,""ago_s"":20,""orders"":[],""over"":4,""more_stop"":""bag""},{""do"":""gather"",""item"":""CopperOre"",""count"":5,""count_is"":""total"",""end"":""completed"",""by"":null,""got"":6,""have_then"":6,""have_now"":9,""ago_s"":100,""orders"":[1]}],""extra"":[{""item"":""Stone"",""count"":5}],""plan"":{""step"":1,""of"":3,""now"":""gather Wood 10"",""next"":[""store Wood base"",""home""]},""plan_dropped"":{""from"":""plan"",""by_report"":3,""steps"":[""take Wood 10 base (\uBE60\uC9C8 \uB54C 6\uAC1C \uAEBC\uB0C4)"",""home""]},""plan_max"":0,""host_order"":{""id"":2,""text"":""/ai goal gather Wood 5"",""ago_s"":80,""state"":""\uBC1B\uC74C""},""host_orders_open"":[{""id"":1,""text"":""@ChatGPT \uB098\uBB34 \u002210\u0022\uAC1C"",""ago_s"":200,""state"":""\uB530\uB984"",""note"":""\uB098\uBB34 \uBAA8\uC744\uAC8C""}],""last_decision"":{""ago_s"":45,""what"":""set gather Wood 10 \u2192 store Wood base, \uD638\uC2A4\uD2B8 \uC9C0\uC2DC follow \u2014 \u0022\uB098\uBB34\u0022 \uBD80\uD0C1""},""why_ended"":""\uB2E4\uB978 \uBAA9\uD45C\uB85C \uBC14\uB01C \u00B7 \uBC29\uAE08 \u2014 \uAC19\uC740 \uBAA9\uD45C\uB97C \uB2E4\uC2DC \uBC1B\uC74C"",";
}
