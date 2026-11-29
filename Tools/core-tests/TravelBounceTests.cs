// TBB: the travel run's area entry. Two areas in contact (8판 B3 t=976.5-978.1, 9판 gd2 t=551.6-553.9): the walk flipped
// between two areas several times a second with no answer from the gather script in between — the walk into one area toward
// its centre stepped on a cell of the area just left, which counted as a new visit (asked again, walked toward the other
// centre, stepped back). AITravelRules.BounceBack: a step back into the area just left while walking in or standing for the
// answer, within 2 s and 2 cells of the last cell walked in it, is not a new visit. A crossing or following there is (it
// means to go there), and so is a later or deeper step. Not the target: 9판 B3 118↔290 / 118↔104 were crossings the gather
// script answered each time (travelpp-review-1.md). The entry loop below is TravelSkill.Tick's (AITravel.cs) on cells: one
// area per cell, the mode, the last cell in the visit, the diagnostics called every tick (AITravelRules.EntryDiagState).
using System;
using System.Collections.Generic;
using System.IO;

public static class TravelBounceTests
{
    sealed class Walker
    {
        public int Visit; public AITravelRules.Cell VisitCell, LeaveCell; public float LeaveAt = -1f;
        public string Mode = "Wander"; public int Asks; public bool UseBounce = true;
        public readonly AITravelRules.EntryDiagState Diag = new AITravelRules.EntryDiagState(); public readonly List<string> Lines = new List<string>();
        public void Step(Func<AITravelRules.Cell, int> areaAt, AITravelRules.Cell here, float now)
        {
            int id = areaAt(here);
            bool entering = id != 0 && id != Visit, bounce = false;
            if (entering)
            {
                int leftNow = LeaveAt >= 0f ? areaAt(LeaveCell) : 0;
                bounce = UseBounce && AITravelRules.BounceBack(Mode == "Wander" || Mode == "Wait", id, leftNow, now - LeaveAt, AIAreaRules.Dist(here, LeaveCell));
                if (bounce) entering = false;
            }
            var say = Diag.Tick(id, Visit, entering, bounce, now, out var s);
            if (s != null) Lines.Add("sum:" + s);
            if (say == AITravelRules.EntryDiagState.Say.Entry) Lines.Add($"entry:{Visit}->{id}");
            if (say == AITravelRules.EntryDiagState.Say.Bounce) Lines.Add($"bounce:{Visit}->{id}");
            if (entering)
            {
                if (Visit != 0) { LeaveCell = VisitCell; LeaveAt = now; }
                Visit = id; VisitCell = here; Asks++; Mode = "Wander";   // asks the new area's exits and walks in
            }
            if (id != 0 && id == Visit) VisitCell = here;
        }
        public void End() { var s = Diag.Flush(); if (s != null) Lines.Add("end:" + s); }
    }
    static AITravelRules.Cell C(int x, int y) => new AITravelRules.Cell(x, y);
    // A = 118 (x < 0), B = 290 (x >= 0), except a notch: (0,1) and (0,2) belong to A (the border is not straight)
    static int Area(AITravelRules.Cell c) => c.X < 0 || c.X == 0 && (c.Y == 1 || c.Y == 2) ? 118 : 290;

    static Walker Walk(bool useBounce, params (int x, int y, float t, string mode)[] steps)
    {
        var w = new Walker { UseBounce = useBounce };
        w.Visit = Area(C(steps[0].x, steps[0].y)); w.VisitCell = C(steps[0].x, steps[0].y);
        foreach (var s in steps) { if (s.mode != null) w.Mode = s.mode; w.Step(Area, C(s.x, s.y), s.t); }
        w.End();
        return w;
    }

    public static void Run()
    {
        PingPong(); NormalCross(); DeadEndBack(); NotB3(); LaterOrDeeper(); DiagLines(); DiagLateDeep(); Repeats(); Runs(); Wiring(); AnalysisTimes();
    }

    // the 8판 B3 977 / 9판 gd2 551 shape: entering B, the walk in steps on A's notch three times in 1.5 s, no answer between
    static readonly (int, int, float, string)[] Clip = {
        (-1, 0, 0f, "Follow"), (0, 0, 0.2f, null), (0, 1, 0.5f, "Wander"), (1, 1, 0.8f, null), (0, 1, 1.1f, null), (1, 1, 1.4f, null), (0, 1, 1.7f, null), (1, 1, 2.0f, null), (2, 1, 2.3f, null) };
    static void PingPong()
    {
        var old = Walk(false, Clip); var now = Walk(true, Clip);
        Program.Check(old.Asks == 7 && now.Asks == 1 && now.Visit == 290,
            $"TBB unanswered flip: entering B (290) the walk in steps on A's notch three times — before {old.Asks} asks (a new visit each step), now {now.Asks} ask and the visit stays B ({now.Visit})");
    }
    // a plain crossing from A into B and on: one entry either way
    static void NormalCross()
    {
        var steps = new (int, int, float, string)[] { (-2, 0, 0f, "Cross"), (-1, 0, 0.3f, null), (0, 0, 0.6f, null), (1, 0, 0.9f, "Wander"), (2, 0, 1.2f, null), (3, 0, 1.5f, null) };
        var now = Walk(true, steps);
        Program.Check(now.Asks == 1 && now.Visit == 290, $"TBB cross: A to B and on is one entry (asks {now.Asks}, visit {now.Visit})");
    }
    // B is a dead end: the answer picks the contact exit back into A at once (Cross) — that is an entry, not a bounce
    static void DeadEndBack()
    {
        var steps = new (int, int, float, string)[] { (-1, 0, 0f, "Follow"), (0, 0, 0.2f, null), (1, 0, 0.5f, "Wait"), (0, 0, 0.9f, "Cross"), (-1, 0, 1.1f, null), (-2, 0, 1.4f, null) };
        var now = Walk(true, steps);
        Program.Check(now.Asks == 2 && now.Visit == 118, $"TBB dead end: crossing back into A right away is a new visit (asks {now.Asks}, visit {now.Visit})");
    }
    // 9판 B3 118↔290 is not this fix's: each flip came after the gather script's answer (a Cross), so every flip stays a new visit
    static void NotB3()
    {
        var steps = new (int, int, float, string)[] { (-1, 0, 0f, "Cross"), (0, 0, 0.3f, null), (-1, 0, 0.7f, "Cross"), (0, 0, 1.0f, "Cross"), (-1, 0, 1.4f, "Cross") };
        var now = Walk(true, steps);
        Program.Check(now.Asks == 4, $"TBB not 9판 B3: answered crossings back and forth stay new visits (asks {now.Asks}) — the 9판 B3 shape is not what BounceBack stops");
    }
    // walking in: a step back into A after 2 s, or 3 cells from the last cell walked in A, is a new visit
    static void LaterOrDeeper()
    {
        var late = Walk(true, (-1, 0, 0f, "Follow"), (0, 0, 0.2f, null), (1, 0, 1.0f, "Wander"), (0, 1, 2.4f, null));
        var deep = Walk(true, (-1, 0, 0f, "Follow"), (0, 0, 0.2f, null), (1, 3, 0.6f, "Wander"), (-1, 3, 1.0f, null));
        Program.Check(late.Asks == 2 && late.Visit == 118 && deep.Asks == 2 && deep.Visit == 118,
            $"TBB later/deeper: back into A after 2.2 s (asks {late.Asks}) or 3 cells from where A was left (asks {deep.Asks}) is a new visit");
    }
    // review 1: the first bounce of a visit is said in full (not folded into the entry's pair), later bounces counted per new
    // step (standing on the other area's cell for many ticks is one), said with the run's end
    static void DiagLines()
    {
        var w = new Walker(); w.Visit = 118; w.VisitCell = C(-1, 0); w.Mode = "Follow";
        w.Step(Area, C(-1, 0), 0f); w.Step(Area, C(0, 0), 0.2f); w.Mode = "Wander";
        for (int i = 0; i < 5; i++) w.Step(Area, C(0, 1), 0.5f + i * 0.02f);   // five ticks standing on the notch: one step
        w.Step(Area, C(1, 1), 0.8f);
        for (int i = 0; i < 4; i++) w.Step(Area, C(0, 1), 1.1f + i * 0.02f);   // back on the notch: the second step
        w.Step(Area, C(1, 1), 1.4f); w.Step(Area, C(0, 1), 1.7f); w.Step(Area, C(1, 1), 2.0f);
        w.End();
        var got = string.Join(" | ", w.Lines);
        Program.Check(got == "entry:118->290 | bounce:290->118 | end:bounce ignored x3 in the visit of 290",
            $"TBB diag lines: the entry, the first bounce in full, then bounces counted per new step not per tick: [{got}]");
    }
    // review 1 반영 확인: a new visit on the area already under the body (after a bounce: standing there past 2 s, or walking
    // 3 cells deep into it) is still said — folded into the pair's repeat count here, since the pair 118/290 was just said
    static void DiagLateDeep()
    {
        var late = new Walker(); late.Visit = 118; late.VisitCell = C(-1, 0); late.Mode = "Follow";
        late.Step(Area, C(-1, 0), 0f); late.Step(Area, C(0, 0), 0.2f); late.Mode = "Wander";
        late.Step(Area, C(0, 1), 0.5f); late.Step(Area, C(0, 1), 1.5f); late.Step(Area, C(0, 1), 2.4f);   // bounce, then still there at 2.2 s: a new visit
        late.End();
        var deep = new Walker(); deep.Visit = 118; deep.VisitCell = C(-1, 0); deep.Mode = "Follow";
        deep.Step(Area, C(-1, 0), 0f); deep.Step(Area, C(0, 0), 0.2f); deep.Mode = "Wander";
        deep.Step(Area, C(-1, 1), 0.5f); deep.Step(Area, C(-2, 1), 0.7f); deep.Step(Area, C(-3, 1), 0.9f);   // bounce at 1-2 cells, then 3 cells deep: a new visit
        deep.End();
        string gl = string.Join(" | ", late.Lines), gd = string.Join(" | ", deep.Lines);
        Program.Check(late.Asks == 2 && gl.Contains("bounce:290->118") && gl.Contains("repeat 118<->290 x1 new visits")
            && deep.Asks == 2 && gd.Contains("bounce:290->118") && gd.Contains("repeat 118<->290 x1 new visits"),
            $"TBB diag late/deep: the new visit on the same area after a bounce is said — late [{gl}] (asks {late.Asks}), deep [{gd}] (asks {deep.Asks})");
    }
    // new visits between the same two areas are counted per new visit and said once
    static void Repeats()
    {
        var d = new AITravelRules.EntryDiagState(); var said = new List<string>();
        void N(int under, int visit, float t) { var k = d.Tick(under, visit, true, false, t, out var s); if (s != null) said.Add(s); if (k == AITravelRules.EntryDiagState.Say.Entry) said.Add($"{visit}->{under}"); }
        N(290, 118, 0f); N(118, 290, 0.3f); N(290, 118, 0.6f); N(104, 290, 1f); N(290, 104, 30f);
        var end = d.Flush();
        Program.Check(said.Count == 4 && said[0] == "118->290" && said[1].StartsWith("repeat 118<->290 x2 new visits") && said[2] == "290->104" && said[3] == "104->290" && end == null,
            $"TBB repeats: one line per pair change, new visits counted: [{string.Join(" | ", said)}] end={end ?? "none"}");
        var d2 = new AITravelRules.EntryDiagState(); int full = 0, summaries = 0;
        for (int i = 0; i < 21; i++) { var k = d2.Tick(i % 2 == 0 ? 2 : 1, i % 2 == 0 ? 1 : 2, true, false, i * 0.1f, out var s); if (k == AITravelRules.EntryDiagState.Say.Entry) full++; if (s != null) summaries++; }
        Program.Check(full == 1 && summaries == 2 && d2.Flush() == null, $"TBB repeats: 21 new visits between two areas = 1 full line and a summary every 10 (full {full}, summaries {summaries})");
    }
    static void Runs()
    {
        var s = AITravelRules.AreaRuns(new[] { 197, 197, 118, 118, 0, 197, 197 });
        Program.Check(s == "197>118>->197", $"TBB path areas: runs merged '{s}'");
    }
    // 분석 시간 요약 (이동탐험 실기 2026-11-13): the line every SaySeconds, its numbers, and where it is asked
    static void AnalysisTimes()
    {
        var a = new AITravelRules.AnalysisTimes();
        string l0 = a.Note(2f, false, 100f), l1 = a.Note(4f, false, 110f), l2 = a.Note(9f, false, 129.9f);
        Program.Check(l0 == null && l1 == null && l2 == null, "TBA analysis times: no line before SaySeconds have passed (three analyses in 29.9 s)");
        string l3 = a.Note(1f, true, 130f);
        Program.Check(l3 == "ANALYSIS 30s: n=4 avg=4.00ms max=9.00ms model=on | total n=4 avg=4.00ms max=9.00ms", $"TBA analysis times: one line at the first analysis 30 s on — count, mean, longest, the room model's value, totals ('{l3}')");
        string l4 = a.Note(3f, true, 140f), l5 = a.Note(5f, false, 200.4f);
        Program.Check(l4 == null && l5 == "ANALYSIS 70s: n=2 avg=4.00ms max=5.00ms model=off | total n=6 avg=4.00ms max=9.00ms" && a.Total == 6,
            $"TBA analysis times: the next stretch starts at the line (its own count, mean and longest), the totals go on ('{l5}')");
        Program.Check(System.Text.RegularExpressions.Regex.IsMatch(l5, "^ANALYSIS [0-9]+s: n=[0-9]+ avg=[0-9.]+ms max=[0-9.]+ms model=(on|off) [|] total n=[0-9]+ avg=[0-9.]+ms max=[0-9.]+ms$"),
            "TBA analysis times: the line is the shape Tools/move-metrics.mjs reads");
        string t = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs")), d = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIDecisions.cs"));
        var uses = new List<string>();
        foreach (var raw in t.Split((char)10)) { string x = raw.Trim(); if (!x.StartsWith("//", StringComparison.Ordinal) && x.Contains("AnalysisTimes.Note(")) uses.Add(x); }
        Program.Check(uses.Count == 1 && uses[0].StartsWith("if (AITestSwitches.AnalysisMs) {", StringComparison.Ordinal) && t.Split(new[] { "\"ANALYSIS " }, StringSplitOptions.None).Length == 1,
            "TBA wiring: AITravel.Areas counts and says the analysis times at one place, only behind AITestSwitches.AnalysisMs (nothing without the switch files)");
        Program.Check(d.Contains("AnalysisMs = amOn || msOn || rmOn;") && d.Contains("try { amOn = File.Exists(Path.Combine(Dir, \"analysisms.on\")); } catch { }") && d.Contains("if (amOn != _amFile) { _amFile = amOn; AIPlayerSpikeMod.Log($\"SWITCH-FILE analysis ms: ")
            && d.Split(new[] { "AnalysisMs = " }, StringSplitOptions.None).Length == 2,
            "TBA wiring: AnalysisMs is true only with analysisms.on, roommodel.on or the move script on (by default since 실기 2); the switch's own line only when analysisms.on appears or goes (no line for the first state)");
    }
    // wiring: TravelSkill uses BounceBack only when walking in or standing (Wander/Wait), calls the diagnostics every tick
    static void Wiring()
    {
        var src = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITravel.cs"));
        Program.Check(src.Contains("AITravelRules.BounceBack(_mode == Mode.Wander || _mode == Mode.Wait, id, leftNow") && src.Contains("if (bounce) entering = false;")
            && src.Contains("EntryDiag(map, here, id, entering, bounce, now);") && src.Contains("TRAVEL-ENTER {_visitArea}->{id}") && src.Contains("_leaveCell = _visitCell; _leaveAt = now;"),
            "TBB wiring: AITravel entry uses BounceBack for Wander/Wait, skips the entry on a bounce, says TRAVEL-ENTER every tick through EntryDiagState and records the leave cell");
    }
}
