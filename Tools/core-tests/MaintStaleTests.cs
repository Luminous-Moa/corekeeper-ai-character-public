// 결함 8 (base14g 실기 2026-11-15, defect8.md): the maintenance line of the report carried the result sentence of
// another goal. AIMaintenance.State.LastResult was never cleared at a goal change or /ai stop, and Report added it as it
// was: after the C-2 salvage the first report of B's new repair goal (r77) said the old salvage sentence and no
// "ScrapPart 1개 부족(main 0/1)" (the action judgement had not run under the new goal yet), so the bridge gave no lacking
// line. Now every write notes the goal revision (LastResultRev) and Report asks AIMaintenanceRules.LastResultUse.
//   MS1-MS2 the rules; MS3-MS7 the flow on a small model of State / AIGoals / Report; MS8 the sources the model stands for.
//   The live sentences are in Tools/ai-bridge/test/fixtures/maintenance-stale-report.json (the bridge test reads them too).
using System;
using System.IO;
using System.Text.Json;

public static class MaintStaleTests
{
    static void C(bool ok, string what, string got = "") => Program.Check(ok, got == "" ? what : what + " — got " + got);

    // AIMaintenance.State's sentence and revision (written through the LastResult setter), the salvage record sentence,
    // AIGoals' goal revision (SetGoal +1; ClearGoal +1 for a real goal) and AIMaintenance.Report.
    sealed class Sim
    {
        public int GoalRev, Rechecks; public bool Runs, Maint; public string Mode = "";
        public string Text = ""; public int TextRev = -1;
        public string Salvage;   // the in-flight salvage record's sentence (null: none)
        public string Judge;     // what ExactCandidate writes under the goal now (null: a candidate is found, it writes nothing)
        public void Write(string t) { Text = t; TextRev = GoalRev; }
        public void Set(bool maint, string mode) { Runs = true; Maint = maint; Mode = mode; GoalRev++; }
        public void Clear() { if (Runs) GoalRev++; Runs = false; Maint = false; Mode = ""; }
        // 검수 권고 1: a record settled (SettledResult) — the sentence keeps the revision its request was posted under
        public void Settle(string t, int postedRev, bool forGoalNow = false) { Text = t; TextRev = AIMaintenanceRules.RecordResultRev(postedRev, GoalRev, forGoalNow); }
        public Action Observe;   // what Report's own ObservePending settles first (null: nothing)
        public string Report()
        {
            Observe?.Invoke(); Observe = null;
            bool cost = AIMaintenanceRules.CostGoal(Runs && Maint, Mode);
            int use = AIMaintenanceRules.LastResultUse(TextRev, GoalRev, Runs, cost, false);
            if (use == AIMaintenanceRules.LastRecheck)
            {
                Rechecks++; if (Judge != null) Write(Judge);
                use = AIMaintenanceRules.LastResultUse(TextRev, GoalRev, Runs, cost, true);
                if (use == AIMaintenanceRules.LastHide) Write("");
            }
            return AIMaintenanceRules.ReportText(null, null, Salvage, use == AIMaintenanceRules.LastShow ? Text : "");
        }
    }

    public static void Run()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "test", "fixtures", "maintenance-stale-report.json")));
        var root = data.RootElement;
        string salvaged = root.GetProperty("salvage_result").GetString(), lack = root.GetProperty("lack_result").GetString();
        C(lack.EndsWith("ScrapPart 1개 부족(main 0/1). " + AIReportGear.ShortageHint("repair", false), StringComparison.Ordinal),
            "MS0. the shared fixture keeps the missing amount and current repair hint");
        // The bridge fixture retains the historical support suffix outside the upper report.
        string beforeLive = root.GetProperty("before").GetString(), afterLive = root.GetProperty("after").GetString();
        C(beforeLive.EndsWith(AIMaintenanceRules.ReportTail, StringComparison.Ordinal) && afterLive.EndsWith(AIMaintenanceRules.ReportTail, StringComparison.Ordinal), "MS0. the live lines end with the support words (ReportTail)");
        string before = beforeLive.Substring(0, beforeLive.Length - AIMaintenanceRules.ReportTail.Length), after = afterLive.Substring(0, afterLive.Length - AIMaintenanceRules.ReportTail.Length);
        const int Show = AIMaintenanceRules.LastShow, Recheck = AIMaintenanceRules.LastRecheck, Hide = AIMaintenanceRules.LastHide;

        // MS1. the rule
        bool same = true;
        foreach (bool runs in new[] { false, true }) foreach (bool cost in new[] { false, true }) foreach (bool re in new[] { false, true })
            same &= AIMaintenanceRules.LastResultUse(4, 4, runs, cost, re) == Show;
        C(same, "MS1a. a sentence written under the goal revision of now is shown, whatever the goal");
        C(AIMaintenanceRules.LastResultUse(2, 4, true, true, false) == Recheck && AIMaintenanceRules.LastResultUse(2, 4, true, true, true) == Hide,
            "MS1b. another revision under a repair / upgrade goal: judged again; still another revision after that: not shown");
        C(AIMaintenanceRules.LastResultUse(2, 4, true, false, false) == Hide && AIMaintenanceRules.LastResultUse(3, 4, true, false, false) == Hide && AIMaintenanceRules.LastResultUse(3, 4, true, false, true) == Hide,
            "MS1c. another revision under another goal (a gather, a salvage / recover maintenance goal): not shown, not judged again");
        C(AIMaintenanceRules.LastResultUse(3, 4, false, false, false) == Show && AIMaintenanceRules.LastResultUse(2, 4, false, false, false) == Hide && AIMaintenanceRules.LastResultUse(-1, 0, false, false, false) == Hide,
            "MS1d. no goal runs: the sentence of the goal that just ended (one revision before) is shown (the bridge's lackfix N1); an older one is not");
        C(AIMaintenanceRules.CostGoal(true, "repair") && AIMaintenanceRules.CostGoal(true, "reinforce") && AIMaintenanceRules.CostGoal(true, "upgrade") && !AIMaintenanceRules.CostGoal(true, "salvage") && !AIMaintenanceRules.CostGoal(true, "recover")
            && !AIMaintenanceRules.CostGoal(false, "repair") && !AIMaintenanceRules.CostGoal(true, ""),
            "MS1e. judged again only under a maintenance goal of a mode that reads a cost (repair, reinforce, upgrade)");
        // MS2. the report text: the same words as before the fix; the records go in apart from the result sentence
        C(AIMaintenanceRules.ReportText(null, null, null, salvaged) + AIMaintenanceRules.ReportTail == beforeLive && AIMaintenanceRules.ReportText(null, null, null, lack) + AIMaintenanceRules.ReportTail == afterLive,
            "MS2a. ReportText and ReportTail make the live r77 / r78 maintenance lines from their sentences (the words did not change)");
        string rec = AIMaintenanceRules.ReportText("정비 run3, upgrade …", "정비 run4, repair …", "분해 run5 …", "");
        C(rec == "장비 정비: 정비 run3, upgrade … 정비 run4, repair … 분해 run5 …" && !rec.Contains("지원") && !rec.Contains("자기 pending 없음"),
            "MS2b. the pending / repair / salvage records are said in their places", rec);

        // MS3. the live B flow: salvage goal, its sentence, /ai stop, the repair goal — the first report carries the shortage
        var a = new Sim();
        a.Set(true, "salvage"); a.Write(salvaged);
        string a1 = a.Report();
        a.Clear(); string a2 = a.Report();
        a.Set(true, "repair"); a.Judge = lack;
        string a3 = a.Report(); int checks3 = a.Rechecks; string a4 = a.Report();
        C(a1 == before && a2 == before, "MS3a. the salvage sentence is shown under its goal and after it ends with no goal set (the fact just seen)");
        C(a3 == after && a3.Contains("개 부족(main") && !a3.Contains("분해 요청은 처리됐으나") && checks3 == 1,
            "MS3b. salvage settled → repair goal set: the FIRST report says 'ScrapPart 1개 부족(main 0/1)', not the old salvage sentence (judged once at the report)", a3);
        C(a4 == after && a.Rechecks == 1, "MS3c. the next report: the sentence is this goal's now, not judged again");
        // MS4. C-2 3rd try: stopped 0.9 s after the request; the observer settles under no goal; then the repair goal
        var b = new Sim();
        b.Set(true, "salvage"); b.Clear(); b.Write(salvaged);
        string b1 = b.Report();
        b.Set(true, "repair"); b.Judge = lack; string b2 = b.Report();
        C(b1 == before && b2 == after, "MS4. stop, then the observer's settle under no goal (shown), then the repair goal: the first report is the shortage", b2);
        // MS5. another goal after the salvage: the old sentence is not carried, nothing is judged
        foreach (var (maint, mode, what) in new[] { (false, "", "a gather goal"), (true, "salvage", "another salvage goal"), (true, "recover", "a recover goal") })
        {
            var c = new Sim(); c.Set(true, "salvage"); c.Write(salvaged); c.Set(maint, mode); c.Judge = lack;
            string r = c.Report();
            C(r == AIMaintenanceRules.ReportText(null, null, null, "") && c.Rechecks == 0, "MS5. salvage settled → " + what + ": no old sentence in the first report, no judgement made for it", r);
        }
        // MS6. a repair goal whose judgement finds a candidate (nothing written): nothing old is shown
        var d = new Sim(); d.Set(true, "salvage"); d.Write(salvaged); d.Set(true, "repair"); d.Judge = null;
        string d1 = d.Report(), d2 = d.Report();
        C(d1 == AIMaintenanceRules.ReportText(null, null, null, "") && d2 == d1 && d.Rechecks == 1 && d.TextRev == d.GoalRev,
            "MS6. the repair can be made now (a candidate, no sentence written): the old sentence is dropped, not shown, and the goal is judged at the report once", d1);
        // MS7. an in-flight salvage record under another goal: the record stays (a fact whatever the goal), the old sentence does not
        var e = new Sim(); e.Set(true, "salvage"); e.Write(salvaged); e.Salvage = "분해 run2, 분해대 칸 0에 넣음 확인"; e.Set(false, "");
        string e1 = e.Report();
        C(e1.EndsWith("분해 run2, 분해대 칸 0에 넣음 확인", StringComparison.Ordinal) && !e1.Contains("분해 요청은 처리됐으나"), "MS7. a salvage record still open under a gather goal: its sentence is said, the old result is not", e1);
        // MS7b. what the fix changes: without the revision (the old Report) the repair goal's first report was r77
        C(AIMaintenanceRules.ReportText(null, null, null, salvaged) == before && !before.Contains("개 부족(main"), "MS7b. the old Report (the sentence as it was) gave r77: no shortage words in it");

        // MS8. the sources the model stands for
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string src = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.cs")).Replace("\r\n", "\n"), goals = File.ReadAllText(Path.Combine(scripts, "AIGoals.cs")).Replace("\r\n", "\n");
        string salvageSrc = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Salvage.cs")).Replace("\r\n", "\n");
        string allMaint = src + "\n" + salvageSrc;
        int Count(string s, string w) => s.Split(new[] { w }, StringSplitOptions.None).Length - 1;
        string resSrc = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Results.cs")).Replace("\r\n", "\n");
        C(src.Contains("public string LastResult") && src.Contains("get => AIMaintenanceFacts.RenderResult(LastResultFact);")
            && src.Contains("set => RecordCheckFail(this, value);") && !src.Contains("LastResultText")
            && Count(allMaint, "LastResultRev = ") == 1 && src.Contains("public int LastResultRev = -1;")
            && resSrc.Contains("s.LastResultRev = rev;") && resSrc.Contains("s.LastShortage = shortage;") && resSrc.Contains("s.LastResultFact = fact;")
            && src.Contains("AIMaintenanceRules.RecordResultRev(p.PostedRev, AIGoals.GoalRevision, forGoalNow)"),
            "MS8a. source: every write of the result fact goes through the single WriteResult point in AIMaintenance.Results without LastResultText double storage; only SettledResult uses RecordResultRev");
        string rsrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMaintenance.Report.cs")).Replace("\r\n", "\n");
        int at = rsrc.IndexOf("public static int ReportGather(World world, Entity player)", StringComparison.Ordinal);
        // ReportGather (the writes) and ReportDraw (the line), one after the other, behind Report
        string report = at < 0 || !rsrc.Contains("public static string Report(World world, Entity player) => ReportDraw(world, player, ReportGather(world, player));") ? "" : rsrc.Substring(at);
        string[] wiring =
        {
            "bool runs = goal != null && goal.IsReal, cost = AIMaintenanceRules.CostGoal(runs && goal.kind == GoalKind.Maintenance, goal?.mode);",
            "int use = AIMaintenanceRules.LastResultUse(s.LastResultRev, AIGoals.GoalRevision, runs, cost, false);",
            "if (use == AIMaintenanceRules.LastRecheck && !AIBrain.MaintenanceScriptOwnsCandidates)",
            "try { ExactCandidate(world, player, null, \"\", AILife.ForGoal(goal)); }",
            "use = AIMaintenanceRules.LastResultUse(s.LastResultRev, AIGoals.GoalRevision, runs, cost, true);",
            "if (use == AIMaintenanceRules.LastHide) s.LastResult = \"\";",
            "return AIMaintenanceRules.ReportText(s.Pending == null ? null : PendingText(s.Pending), s.Repair == null ? null : PendingText(s.Repair), s.Salvage == null ? null : SalvageText(s.Salvage),",
            "use == AIMaintenanceRules.LastShow ? s.LastResult : \"\");",
        };
        var missing = Array.FindAll(wiring, w => !report.Contains(w));
        C(missing.Length == 0 && !report.Contains("+ s.LastResult +") && System.Text.RegularExpressions.Regex.Matches(report, @"\bs\.LastResult\b").Count == 2,
            "MS8b. source: Report asks LastResultUse, judges again by ExactCandidate under a repair / upgrade goal, and says the sentence only when shown", string.Join(" | ", missing));
        C(src.Contains("missing.Add(AIRepairFacts.LackWords(cost.Item.ToString(), cost.Needed, cost.Stock, out string shape));")
            && src.Contains("ReportMissing(s, request, chosen, why, scrapBlock);")
            && src.Contains("AIReportGear.ShortageHint(chosen.Mode, scrapShort, block)")
            && src.Contains("AIRepairFacts.NeedsMaterials(block) ? BuildShortageFact(request, chosen, NowUnix(), AIGoals.GoalRevision) : null")
            && src.Contains("if (observation == null) observation = AIObservation.Take(world, player, false);"),
            "MS8c. source: the judgement writes the shortage with ShortageHint and LastShortage, and takes its own observation when given none (the report passes none)");
        C(goals.Contains("Revision++; if (real) S.GoalRevision++;") && goals.Contains("Revision++; S.GoalRevision++;"),
            "MS8d. source: the goal revision counts one at a goal set and one at the clear of a real goal (/ai stop too) — as the model counts");

        // ---- 결함 8 검수(review-defect8.md) 권고 1 · 2
        // MS9. rule: a settled record's sentence keeps the revision its last request was posted under
        C(AIMaintenanceRules.RecordResultRev(3, 5, false) == 3 && AIMaintenanceRules.RecordResultRev(5, 5, false) == 5 && AIMaintenanceRules.RecordResultRev(-1, 5, false) == 5
            && AIMaintenanceRules.RecordResultRev(6, 5, false) == 5 && AIMaintenanceRules.RecordResultRev(3, 5, true) == 5,
            "MS9. RecordResultRev: the post revision (never after now); now when it is not known or the record's goal is the one of now");
        // MS10. 반례 1: the salvage request is out (not processed) when the repair goal is set; Report's own ObservePending
        // settles it first — the first report is the shortage, not the salvage sentence
        var f = new Sim(); f.Set(true, "salvage"); int posted = f.GoalRev; f.Set(true, "repair"); f.Judge = lack;
        f.Observe = () => f.Settle(salvaged, posted);
        string f1 = f.Report();
        var fOld = new Sim(); fOld.Set(true, "salvage"); fOld.Set(true, "repair"); fOld.Judge = lack; fOld.Observe = () => fOld.Write(salvaged);
        string fOld1 = fOld.Report();
        C(f1 == after && f.Rechecks == 1 && fOld1 == before,
            "MS10. salvage request out → repair goal set → settled at the start of the first Report: the shortage, no old salvage sentence (written with the revision of now it was r77 again)", f1);
        // MS11. 반례 2 · 3: the put-and-left record's item is gone, seen under a gather goal (the record's put was posted under
        // the salvage goal): the sentence is not said in that goal's reports
        var g = new Sim(); g.Set(true, "salvage"); int put = g.GoalRev; g.Clear(); g.Set(false, ""); g.Judge = lack;
        g.Settle("분해대 station:SalvageAndRepairStation@-75,33 칸 0에 넣어 둔 WoodMiningPick이(가) 그 칸에 없음", put);
        string g1 = g.Report();
        C(g1 == AIMaintenanceRules.ReportText(null, null, null, "") && g.Rechecks == 0, "MS11. a record of the salvage goal settled under a later gather goal: not in that goal's reports", g1);
        // MS12. the same salvage goal set again took the request over (forGoalNow): its result is this goal's
        var h = new Sim(); h.Set(true, "salvage"); int first = h.GoalRev; h.Set(true, "salvage"); h.Settle(salvaged, first, true);
        C(h.Report() == before, "MS12. a salvage request taken over by the same goal set again: its settle sentence is said under that goal");
        // MS14. the sources: every post notes its revision, the six settle writes go through SettledResult
        string[] settle =
        {
            "SettledResult(s, r, repairOutcome);",
            "SettledResult(s, p, MaintenanceResultFact.UpgradeOwnTakeOutcome(p.OwnTakeDone, p.Upgraded, p.Request.BeforeLevel, p.Current.variation));",
            "SettledResult(s, p, outcome, ReferenceEquals(s.SalvageEnded?.Goal, AIGoals.Goal), runId); fact = result;",
            "SettledResult(s, p, MaintenanceResultFact.TextOutcome($\"분해대 {p.Request.Where} 칸 {p.Request.InputSlot}에 넣어 둔 {AIInventory.Text(p.Current)}이(가) 그 칸에 없음",
        };
        var miss2 = Array.FindAll(settle, w => !allMaint.Contains(w));
        TradeScene.TradeChecks.Posts();
        C(miss2.Length == 0 && Count(allMaint, "SettledResult(s, ") == 7
            && !allMaint.Contains(": s.LastResult });"),
            "MS14. source: the repair / upgrade / salvage / put-failed / take-back / item-gone / station-gone settles write by SettledResult",
            string.Join(" | ", miss2) + " settled " + Count(allMaint, "SettledResult(s, "));

        string skillsSrc = File.ReadAllText(Path.Combine(scripts, "AIMaintenance.Skills.cs")).Replace("\r\n", "\n");
        C(src.Contains("public static string Stale(World world, Entity player, AICandidate candidate) => candidate.maintenance == null ? \"정비 요청 payload 없음\" : Stale(world, player, candidate.maintenance);")
            && src.Contains("internal static string StaleRequest(World world, Entity player, MaintenanceRequest request) => request == null ? \"정비 요청 payload 없음\" : Stale(world, player, request);")
            && src.Contains("internal static string Stale(World world, Entity player, MaintenanceRequest request)")
            && src.Contains("if (request == null || request.Player != player || request.Owner != AIAgent.Cur.Id || !ReferenceEquals(request.World, world)) return \"정비 요청 월드/캐릭터/플레이어 신원 변경\";")
            && Count(skillsSrc, "AIMaintenance.StaleRequest(world, player, _request)") == 3
            && !skillsSrc.Contains("new AICandidate") && !skillsSrc.Contains("MaintenanceAbandonSkill") && !src.Contains("request.Mode == \"abandon\""),
            "MS15. source: StaleRequest preserves the null-payload and identity-mismatch reasons while the 3 skill stale checks call it directly without allocating AICandidate (no manual abandon skill or its stale mode)",
            $"staleRequestCalls={Count(skillsSrc, "AIMaintenance.StaleRequest(world, player, _request)")}");
    }
}
