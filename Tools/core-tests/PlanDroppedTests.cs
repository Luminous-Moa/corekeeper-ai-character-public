// PD: 실행층 정비 ① 커밋 7 — the steps a set answer left out of the original plan (design 5-6, Core/AIPlanDropped.cs): the
// count, the event, the report key plan_dropped and its life, and the Apply wiring (the order 지킬 것 1~3, 10~12).
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class PlanDroppedTests
{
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
        // the event and plan_dropped say the step that ran in one form: "(빠질 때 …)" (the event keeps PlanDroppedNote's step values:
        // StepRefs, RunningAt, Progress)
        var pn = new PlanDroppedNote(); pn.Set(AIPlanDropped.FromPlan, 3, d, d[0], "6개 꺼냄", "llm:a#2");
        string ev2 = AIPlanDropped.EventText(AIPlanDropped.FromPlan, pn.StepTexts(), null), pj = pn.Json(s => s);
        var dropEv = EventRecord.PlanDropped(AIPlanDropped.FromPlan, pn.StepRefs(), pn.RunningAt(), pn.Progress, StepRefFact.None, "llm:a#2", 3);
        d[0].Count = 1; d[0].Where = "station:Furnace@9,9";   // the plan's step changes after the event was made
        string ev3 = AIReportEvents.RenderEvent(dropEv, 0, 0);
        var pl = RoslynRules.Parse("AIPlanner.cs");
        var dropNote = RoslynRules.FindMethod(pl, "DropNote");
        bool dropNoteEvent = dropNote.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(inv =>
            RoslynRules.MatchesCall(inv, "AddEventRecord")
            && RoslynRules.HasCall(inv.ArgumentList, "EventRecord.PlanDropped")
            && RoslynRules.HasCall(inv.ArgumentList, "S.PlanDrop.StepRefs") && RoslynRules.HasCall(inv.ArgumentList, "S.PlanDrop.RunningAt"));
        Program.Check(ev2.Contains("smelt CopperBar 25 station:Furnace@0,-2 mode=put (빠질 때 6개 꺼냄) → ") && pj.Contains("smelt CopperBar 25 station:Furnace@0,-2 mode=put (빠질 때 6개 꺼냄)")
                      && ev3 == ev2 && dropNoteEvent,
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
        var rep = RoslynRules.Parse("AIPlanReport.cs");
        var apply = RoslynRules.FindMethod(pl, "Apply");
        var dropSnap = RoslynRules.FindMethod(pl, "DropSnapshot");
        var resetM = RoslynRules.FindMethod(pl, "Reset");
        bool orderOk = RoslynRules.OrderOk(apply,
            n => RoslynRules.CallSpan(n, "DropSnapshot"),
            n => RoslynRules.CallSpan(n, "S.Plan.ForgetStopped"),
            n => RoslynRules.CallSpan(n, "steps.RemoveRange"),
            n => RoslynRules.CallSpan(n, "AIExpedition.BindPlanLimits"),
            n => RoslynRules.CallSpan(n, "S.Plan.Set"),
            n =>
            {
                var fe = n.DescendantNodes().OfType<ForEachStatementSyntax>()
                    .FirstOrDefault(f => RoslynRules.Compact(f.Expression) == "carry" && RoslynRules.HasAssignmentTo(f.Statement, "o.Source"));
                return fe == null ? -1 : fe.SpanStart;
            },
            n => RoslynRules.CallSpan(n, "DropNote"));
        Program.Check(orderOk,
            "order (지킬 것 1·2): O · N are noted before ForgetStopped (and before the cut); the event and plan_dropped come after BindPlanLimits, Set and carry");
        Program.Check(RoslynRules.HasMemberAccess(dropSnap, "S.Plan.ByCode")
            && RoslynRules.HasMemberAccess(dropNote, "v.O") && RoslynRules.HasCall(dropNote, "S.PlanDrop.Clear"),
            "N as written (copied before the cut and before P2), the code's steps; nothing to compare with → the earlier plan_dropped cleared (지킬 것 10)");
        Program.Check(RoslynRules.HasMemberAccess(dropSnap, "S.Plan.Paused") && RoslynRules.HasMemberAccess(dropSnap, "S.Plan.Current")
            && RoslynRules.HasCall(dropSnap, "GoalSource.IsHost")
            && RoslynRules.HasMemberAccess(dropSnap, "S.Plan.IsHeld")
            && RoslynRules.HasMemberAccess(dropSnap, "AIPlanDropped.FromStopped") && RoslynRules.HasMemberAccess(dropSnap, "S.Plan.HeldStep"),
            "O: 1 the plan running (its step now unless Paused) · 2 a plan held at its blocked step (stopped_plan) · 3 the host's goal");
        var part = RoslynRules.Parse("Core/AIReportGoal.cs");
        var planPart = RoslynRules.FindMethod(part, "PlanPart");
        bool reportOrder = RoslynRules.HasCall(rep, "AIReportGoal.PlanPart")
            && RoslynRules.OrderOk(planPart,
                n => RoslynRules.CallSpan(n, "g.Plan.ReportJson"),
                n =>
                {
                    var lit = n.DescendantNodes().OfType<InterpolatedStringTextSyntax>()
                        .FirstOrDefault(t => t.TextToken.ValueText.Contains("\"plan_dropped\":"));
                    return lit == null ? -1 : lit.SpanStart;
                },
                n =>
                {
                    var lit = n.DescendantNodes().OfType<InterpolatedStringTextSyntax>()
                        .FirstOrDefault(t => t.TextToken.ValueText.Contains("\"plan_max\":"));
                    return lit == null ? -1 : lit.SpanStart;
                });
        Program.Check(reportOrder, "report: the top-level key plan_dropped right after plan, left out when there is nothing (지킬 것 11)");
        var rg = RoslynRules.Parse("AIReportGather.cs");
        Program.Check(RoslynRules.HasCall(pl, "S.PlanDrop.Mark") && RoslynRules.HasCall(pl, "S.PlanDrop.OwnerLive")
            && RoslynRules.HasCall(rg, "AIPlanner.DroppedMark")
            && RoslynRules.HasCall(pl, "S.PlanDrop.Settled")
            && RoslynRules.HasCall(resetM, "S.Idle.Stop") && RoslynRules.HasCall(resetM, "S.PlanDrop.Clear"),
            "life (지킬 것 12): the last report is the one built once the plan is neither running nor held, cleared when its answer is taken (AlertsSettled), cleared by the reset");
        var coreDrop = RoslynRules.Parse("Core/AIPlanDropped.cs");
        Program.Check(RoslynRules.FindMethod(coreDrop, "DroppedBySet") != null
            && !RoslynRules.HasCall(pl, "steps.Add") && !RoslynRules.HasCall(pl, "steps.Insert"),
            "위쪽 LLM 원칙: the answer's steps are only counted — none is added or rewritten");
    }
}
