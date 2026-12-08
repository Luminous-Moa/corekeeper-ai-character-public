// PD: 실행층 정비 ① 커밋 7 — the steps a set answer left out of the original plan (design 5-6, Core/AIPlanDropped.cs): the
// count, the event, the report key plan_dropped and its life, and the Apply wiring (the order 지킬 것 1~3, 10~12).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class PlanDroppedTests
{
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    static string T(List<PlanStep> l) => string.Join(" | ", l.Select(x => x.Text));
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");

    public static void Run()
    {
        // play 2 (r#26 ...): set [the pickaxe → gather CopperOre 25] against [gather CopperOre 25 now] — nothing dropped
        var o = new List<PlanStep> { S("gather", "CopperOre", 25) };
        var n = new List<PlanStep> { S("craft", "CopperMiningPick", 1, "station:Anvil@1,0"), S("gather", "CopperOre", 25) };
        var d = AIPlanDropped.DroppedBySet(o, null, n, -1, out int code, out int tail);
        Program.Check(d.Count == 0 && code == 0 && tail == 0, "play 2: the answer writes the step again (count may differ) — nothing dropped: " + T(d));
        n[1] = S("gather", "CopperOre", 8);
        Program.Check(AIPlanDropped.DroppedBySet(o, null, n, -1, out _, out _).Count == 0, "alike: the same do · item · where · mode, another count");
        // a plan whose rest the answer left out
        o = new List<PlanStep> { S("gather", "CopperOre", 25), S("smelt", "CopperBar", 25, "station:Furnace@0,-2", "put"), S("smelt", "CopperBar", 0, "station:Furnace@0,-2", "take"), S("craft", "CopperHelm", 1, "station:Anvil@1,0") };
        n = new List<PlanStep> { S("craft", "CopperMiningPick", 1, "station:Anvil@1,0"), S("gather", "CopperOre", 25) };
        d = AIPlanDropped.DroppedBySet(o, null, n, -1, out _, out _);
        string ev = AIPlanDropped.EventText(AIPlanDropped.FromPlan, d.ConvertAll(x => x.Text), null);
        Program.Check(d.Count == 3 && ev.StartsWith("이 답으로 원래 계획에서 빠진 단계 3개: smelt CopperBar 25 station:Furnace@0,-2 mode=put → "), "a plan's rest left out: the event lists them in order: " + ev);
        // the event and plan_dropped say the step that ran in one form: "(빠질 때 …)" (the event takes PlanDroppedNote.StepTexts)
        var pn = new PlanDroppedNote(); pn.Set(AIPlanDropped.FromPlan, 3, d, d[0], "6개 꺼냄", "llm:a#2");
        string ev2 = AIPlanDropped.EventText(AIPlanDropped.FromPlan, pn.StepTexts(), null), pj = pn.Json(s => s);
        string plDrop = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.cs"));
        Program.Check(ev2.Contains("smelt CopperBar 25 station:Furnace@0,-2 mode=put (빠질 때 6개 꺼냄) → ") && pj.Contains("smelt CopperBar 25 station:Furnace@0,-2 mode=put (빠질 때 6개 꺼냄)")
                      && plDrop.Contains("AddEvent(AIPlanDropped.EventText(v.From, S.PlanDrop.StepTexts(), v.HostGoal), true);"),
            "the dropped steps' event and plan_dropped: one form of the running step's progress (빠질 때 …): " + ev2);
        // a smelt put vs take is another step (mode)
        Program.Check(!AIPlanDropped.Alike(S("smelt", "CopperBar", 5, "station:F", "put"), S("smelt", "CopperBar", 5, "station:F", "take")), "alike: smelt put and take differ (mode)");
        // the host's goal
        ev = AIPlanDropped.EventText(AIPlanDropped.FromHostGoal, new List<string> { "gather CopperOre 25" }, "구리 광석(CopperOre) 25개 모으기");
        Program.Check(ev == "호스트가 건 목표 '구리 광석(CopperOre) 25개 모으기'가 이 답에 없음", "the host's goal not in the answer: " + ev);
        // the cut tail: alike only to a step the answer could not take → not dropped (last_answer_rejected says it)
        o = new List<PlanStep> { S("craft", "CopperHelm", 1, "station:Anvil@1,0"), S("give", "CopperHelm", 1, "host") };
        n = new List<PlanStep> { S("craft", "CopperHelm", 1, "station:Anvil@1,0"), S("give", "CopperHelm", 1, "host") };
        d = AIPlanDropped.DroppedBySet(o, null, n, 1, out _, out tail);
        Program.Check(d.Count == 0 && tail == 1, "the cut tail: a step alike only to a cut step is not dropped (counted as cut-tail-skipped)");
        // the code's steps (P2 · C5, by reference) are left out of O
        var put = S("smelt", "CopperBar", 3, "station:Furnace@0,-2", "put"); var take = S("smelt", "CopperBar", 3, "station:Furnace@0,-2", "take"); var sword = S("craft", "CopperSword", 1, "station:Anvil@1,0");
        o = new List<PlanStep> { put, take, sword };
        d = AIPlanDropped.DroppedBySet(o, new HashSet<PlanStep> { put, take }, new List<PlanStep> { sword }, -1, out code, out _);
        Program.Check(d.Count == 0 && code == 2, "by=code: the steps code put in are never 'dropped by this answer'");
        // the queue's by=code set (지킬 것 8): Set / Clear empty it, ForgetStopped takes the stopped plan's out, Stop keeps it
        var q = new AIPlanQueue(); q.Set("llm:a#1", new List<PlanStep> { put, take, sword }); q.ByCode.Add(put); q.ByCode.Add(take);
        q.Stop("막힘"); bool kept = q.ByCode.Contains(put) && q.ByCode.Contains(take);
        q.ForgetStopped(); bool forgot = q.ByCode.Count == 0;
        q.Set("llm:a#2", new List<PlanStep> { sword }); q.ByCode.Add(sword); q.Set("llm:a#3", new List<PlanStep> { sword }); bool set = q.ByCode.Count == 0;
        q.ByCode.Add(sword); q.Clear();
        Program.Check(kept && forgot && set && q.ByCode.Count == 0, "by=code set: kept over Stop (the stopped steps are the same objects), emptied by ForgetStopped, Set and Clear");
        // the JSON
        string j = AIPlanDropped.Json(AIPlanDropped.FromStopped, 31, new List<string> { "give CopperSword 1 host", "smelt CopperBar 27 station:F mode=put (15개분 넣음)" }, Esc);
        Program.Check(j == "{\"from\":\"stopped_plan\",\"by_report\":31,\"steps\":[\"give CopperSword 1 host\",\"smelt CopperBar 27 station:F mode=put (15개분 넣음)\"]}", "json: from · by_report · steps (a running step's progress phrase in its text): " + j);
        // the life (지킬 것 12): every report while the plan lives; the report built once it is not active is the last; cleared
        // when that report's answer is taken; a lost answer carries it again
        var note = new PlanDroppedNote(); note.Set(AIPlanDropped.FromPlan, 30, new List<PlanStep> { new PlanStep("craft", "CopperHelm", 1) }, null, null, "llm:a#30");
        bool r31 = note.ForReport(31, Esc, true) != null, s31 = note.Settled(31, true);
        bool r32 = note.ForReport(32, Esc, true) != null;   // host_said, fight_end: carried
        bool r33 = note.ForReport(33, Esc, false) != null;  // plan_done: the plan ended — last
        bool s33lost = note.Settled(33, false);             // 409 / parse error / stale: not taken
        bool r34 = note.ForReport(34, Esc, false) != null;  // carried again
        bool s34 = note.Settled(34, true);
        Program.Check(r31 && !s31 && r32 && r33 && !s33lost && r34 && s34 && !note.Has && note.ForReport(35, Esc, false) == null,
            "life: carried on every report while the plan runs (an answer taken then does not end it), the plan_done report is the last, a lost answer carries it again, cleared once that answer is taken");

        // ---- the Apply wiring (지킬 것 1~3, 10~12)
        string pl = Src("AIPlanner.cs"), rep = Src("AIPlanReport.cs");
        int snap = pl.IndexOf("DropView drop = AITestSwitches.CraftScript && a.decision == \"set\" && steps != null ? DropSnapshot(steps) : null;"), forget = pl.IndexOf("S.Plan.ForgetStopped();   // a stopped plan was shown in this answer's report");
        int cutAt = pl.IndexOf("if (cut > 0) { steps.RemoveRange(cut, steps.Count - cut);"), bind = pl.IndexOf("string limitOwner = AIExpedition.BindPlanLimits(steps, carry);"), setAt = pl.IndexOf("        S.Plan.Set(src, steps);"), carryAt = pl.IndexOf("foreach (var o in carry) o.Source = src;"), note7 = pl.IndexOf("if (drop != null) DropNote(drop, cut, src);");
        Program.Check(snap > 0 && snap < forget && forget < cutAt && cutAt < bind && bind < setAt && setAt < carryAt && carryAt < note7,
            "order (지킬 것 1·2): O · N are noted before ForgetStopped (and before the cut); the event and plan_dropped come after BindPlanLimits, Set and carry");
        Program.Check(pl.Contains("var v = new DropView { N = new List<PlanStep>(steps), ByCode = new HashSet<PlanStep>(S.Plan.ByCode) };")
            && pl.Contains("if (v.O == null)") && pl.Contains("S.PlanDrop.Clear();"),
            "N as written (copied before the cut and before P2), the code's steps; nothing to compare with → the earlier plan_dropped cleared (지킬 것 10)");
        Program.Check(pl.Contains("if (S.Plan.Paused == null && S.Plan.Current != null) { v.O.Add(S.Plan.Current); v.Running = S.Plan.Current; }") && pl.Contains("else if (g.IsReal && GoalSource.IsHost(g.source))")
            && pl.Contains("else if (S.Plan.IsHeld)") && pl.Contains("v.From = AIPlanDropped.FromStopped; v.O = new List<PlanStep> { S.Plan.HeldStep };"),
            "O: 1 the plan running (its step now unless Paused) · 2 a plan held at its blocked step (stopped_plan) · 3 the host's goal");
        string part = Src("Core/AIReportGoal.cs");   // 프롬프트 구조 2단계: plan, plan_dropped, plan_max drawn by Core/AIReportGoal.PlanPart (Render calls it)
        int planKey = part.IndexOf("sb.Append($\"\\\"plan\\\":{g.Plan.ReportJson(esc, heldWhy, g.LastDecision?.Report ?? 0, g.PlanShort)},\");"), dropKey = part.IndexOf("string dropped = g.Dropped?.Json(esc); if (dropped != null) sb.Append($\"\\\"plan_dropped\\\":{dropped},\");"), maxKey = part.IndexOf("sb.Append($\"\\\"plan_max\\\":{0},\");");
        planKey = rep.Contains("sb.Append(AIReportGoal.PlanPart(f.Goal, Esc));") ? planKey : -1;
        Program.Check(planKey > 0 && dropKey > planKey && dropKey < maxKey, "report: the top-level key plan_dropped right after plan, left out when there is nothing (지킬 것 11)");
        Program.Check(pl.Contains("S.PlanDrop.Mark(reportId, S.PlanDrop.OwnerLive(S.Plan));") && Src("AIReportGather.cs").Contains("AIPlanner.DroppedMark(F.ReportId);")
            && pl.Contains("if (S.PlanDrop.Settled(_reqReport, taken))") && pl.Contains("S.Idle.Stop(\"초기화\"); S.PlanDrop.Clear();"),
            "life (지킬 것 12): the last report is the one built once the plan is neither running nor held, cleared when its answer is taken (AlertsSettled), cleared by the reset");
        Program.Check(Src("Core/AIPlanDropped.cs").Contains("public static List<PlanStep> DroppedBySet(") && !pl.Contains("steps.Add(") && !pl.Contains("steps.Insert("),
            "위쪽 LLM 원칙: the answer's steps are only counted — none is added or rewritten");
    }
}
