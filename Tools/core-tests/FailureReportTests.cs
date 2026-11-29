using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class FailureReportTests
{
    public static void Run()
    {
        Program.Check(AIFailureText.NumberShape("(-78,33) 0.1초 -") == AIFailureText.NumberShape("(12,-5) 12.5초 -"), "failure number shape preserves standalone hyphens");
        string one = "안 된 칸: (-78,33) 길 없음 · 가방 변화 없음";
        string many = "안 된 칸: (-77,33) 길 없음; (-76,33) 길 없음 · 가방 변화 없음";
        Program.Check(AIFailureText.NormalizeReason(one) == AIFailureText.NormalizeReason(many), "failure reason deduplicates tile clauses");
        string key = AIFailureText.LifeRepeatKey("farm", "hoe", "Seed#v1", "", "tile:-78,33", "농사");
        Program.Check(key == AIFailureText.LifeRepeatKey("farm", "hoe", "Seed#v2", "", "tile:-77,33", "농사") && key != AIFailureText.LifeRepeatKey("farm", "water", "Seed", "", "tile:-77,33", "농사"), "life repeat keeps action and item while shaping coordinates");
        Program.Check(AIFailureText.AppendLifeReason("결과", true, 0, 1, "").Contains("사유 미기재") && AIFailureText.AppendLifeReason("결과", false, 1, 1, "")=="결과" && AIFailureText.AppendLifeReason("결과", false, 0, 1, "안 된 칸: 막힘").Contains("일부 미완료 사유"), "life result carries failure and partial failure reasons");
        var b = new FailureReportBuffer();
        for (int i = 0; i < 4; i++) b.Add("farm", "farm:" + i + ",0", "(" + i + ",0) 길 없음", "goal", i);
        b.Add("farm", "farm:3,0", "(3,0) 길 없음", "goal", 4);
        var g = b.Take(out int mg, out int mc);
        Program.Check(g.Count == 1 && g[0].Count == 5 && g[0].Targets.Count == 3 && g[0].ExtraTargets == 1, "failure groups count distinct targets");
        Program.Check(FailureReportBuffer.ToReportJson(g, mg, mc, 5, x => x.Replace("\\", "\\\\").Replace("\"", "\\\"")).Contains("\"targets_more\":1"), "failure report serializes targets");
        b.Add("farm", "farm:4,0", "(4,0) 길 없음", "new", 6); b.Add("dig", "dig:1,0", "blocked", "", 7); b.Lost();
        var peek = b.PeekAll(); g = b.Take(out mg, out mc);
        Program.Check(peek.Count == 2 && g.Count == 2 && g[0].Count == 6 && g[0].Goal == "new", "lost report merges with pending and peek is non-consuming");
        b.Take(out mg, out mc); b.Answered(); Program.Check(b.Take(out mg, out mc).Count == 0, "repeated take restores and acknowledgement consumes"); b.Clear();
        for (int i = 0; i < 70; i++) b.Add("skill" + i, "key", "reason", "", i);
        for (int i = 0; i < 199; i++) b.Add("skill0", "key", "reason", "", i);
        g = b.Take(out mg, out mc); Program.Check(g.Count == 12 && g[0].Count == 200 && mg == 58 && mc == 58, "tracked groups and overflow are counted");
        Program.Check(AIFieldText.ResultChars == 480 && StepScriptState.FailReasonChars == 120, "failure text limits");
        BoundariesAndWiring();
    }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static void BoundariesAndWiring()
    {
        Program.Check(AIFailureText.NumberShape("1-2") == "#-#" && AIFailureText.NumberShape("(-78,33)") == AIFailureText.NumberShape("(12,-5)") && AIFailureText.NumberShape("0.1초 - 막힘") == "#초 - 막힘", "number shapes preserve separators");
        Program.Check(AIFailureText.TrimReason("abc", 0) == "" && AIFailureText.TrimReason("abc", -1) == "" && AIFailureText.TrimReason("abc", 1) == "…", "reason length boundaries");
        string clipped = AIFailureText.TrimReason("a😀z", 3);
        Program.Check(clipped == "a…" && !char.IsHighSurrogate(clipped[clipped.Length - 2]) && AIFailureText.TrimReason(new string('x', 301)).EndsWith("…"), "reason truncation preserves surrogate pairs");
        Program.Check(AIFailureText.TrimReason("a\n\tb\u0001") == "a b" && AIFailureText.TrimReason("") == "사유 미기재", "reason removes controls and supplies fallback");
        string station = AIFailureText.LifeRepeatKey("craft", "make", "ore", "", "station:CopperWorkbench@-10,5", "craft");
        Program.Check(station != AIFailureText.LifeRepeatKey("craft", "make", "ore", "", "station:TinWorkbench@-10,5", "craft") && station != AIFailureText.LifeRepeatKey("craft", "make", "bar", "", "station:CopperWorkbench@-10,5", "craft") && station != AIFailureText.LifeRepeatKey("craft", "take", "ore", "", "station:CopperWorkbench@-10,5", "craft"), "life keys distinguish station, item and action");
        foreach (string place in new[] { "field", "chest" }) Program.Check(AIFailureText.LifeRepeatKey("life", "take", "ore", "", place + ":-10,5", "life") == AIFailureText.LifeRepeatKey("life", "take", "ore", "", place + ":20,-7", "life"), "life keys group locations of the same kind");
        var b = new FailureReportBuffer();
        for (int i = 0; i < 64; i++) b.Add("skill" + i, "key", "reason", "", 10);
        for (int i = 0; i < 200; i++) b.Add("skill64", "key", "reason", "", 10);
        b.Take(out int mg, out int mc);
        Program.Check(mg == 53 && mc == 252 && b.InFlightGroupCount == 65, "overflow counts unique groups and every occurrence");
        for (int i = 0; i < 64; i++) b.Add("skill" + i, "key", "reason", "", 10);
        b.Add("skill64", "key", "reason", "", 10); b.Lost();
        Program.Check(b.PendingGroupCount == 65, "lost report deduplicates overflow keys");
        b.Take(out mg, out mc); Program.Check(mg == 53 && mc == 305, "lost report preserves overflow occurrences");
        b.Clear();
        for (int i = 0; i < 64; i++) b.Add("fill" + i, "key", "reason", "", 1);
        for (int i = 0; i < 200; i++) b.Add("B", "key", "reason", "", 1);
        b.Take(out mg, out mc); b.Add("B", "key", "reason", "", 2); b.Lost();
        Program.Check(b.PeekAll().Single(x => x.Skill == "B").Count == 201 && b.PendingGroupCount == 65, "lost overflow merges exact count into pending group");
        var g = b.Take(out mg, out mc); Program.Check(g[0].Skill == "B" && g[0].Count == 201 && mg == 53 && mc == 53, "merged overflow does not remain in more count");
        b.Clear();
        for (int i = 0; i < 64; i++) b.Add("fill" + i, "key", "reason", "", 1);
        for (int repeat = 0; repeat < 3; repeat++) for (int i = 0; i < 514; i++) b.Add("overflow" + i, "key", "reason", "", 1);
        Program.Check(b.PendingGroupCount == 577, "overflow beyond tracked keys contributes one group");
        b.Take(out mg, out mc); Program.Check(mg == 565 && mc == 1594 && b.InFlightGroupCount == 577, "repeated untracked overflow does not inflate more groups");
        b.Clear(); b.Add("skill", "tile:1,1", "blocked 1", "old", 10); b.Take(out mg, out mc);
        b.Add("skill", "tile:2,2", "blocked 2", "new", 10);
        var peek = b.PeekAll(); b.Lost(); var merged = b.PeekAll();
        Program.Check(peek[0].Reason == "blocked 2" && merged[0].Reason == peek[0].Reason && merged[0].Goal == "new", "equal timestamps retain the latest reason across retries");
        b.Clear(); for (int i = 0; i < 100; i++) b.Add("skill", "tile:" + i + ",0", "blocked (" + i + ",0)", "", i);
        b.Take(out mg, out mc); b.Add("skill", "tile:99,0", "blocked (99,0)", "", 101); b.Lost();
        Program.Check(b.PeekAll()[0].ExtraTargets == 97, "target identities survive copying and retry merges beyond 64");
        var groups = new List<FailureGroup> { new FailureGroup { Skill = "quote\"slash\\", Reason = "line\nnext", Goal = "goal", Count = 1, LastAt = 3 } };
        string json = FailureReportBuffer.ToReportJson(groups, 1, 2, 5, x => x.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n"));
        var rows = (List<object>)ExpJson.Parse(json); var row = (Dictionary<string, object>)rows[0]; var more = (Dictionary<string, object>)rows[1];
        Program.Check((string)row["skill"] == "quote\"slash\\" && (string)row["reason"] == "line\nnext" && more.ContainsKey("more_groups") && more.ContainsKey("more_count"), "report JSON round trips escaped text and overflow structure");
        var verdict = new NoProgressVerdict(); string plain = AINoProgress.ReportText(verdict, "goal");
        Program.Check(AINoProgress.ReportText(verdict, "goal", "") == plain && AINoProgress.ReportText(verdict, "goal", "failure").Contains("failure"), "no-progress report includes optional summary");
        string longReason = new string('x', 350);
        Program.Check(AIFieldText.Result("skill", longReason, new List<string>()).Contains(longReason), "field result retains a 350-character reason");
        string eighty = new string('z', 80);
        var move = new MoveRunState(1) { CommitKey = "key", CommitRunKey = "run" }; move.NoteEnd("run", 1, eighty, 1, new MoveRunParams { FailExcludeSeconds = 10 });
        var craft = new CraftScriptState(1) { CommitKey = "key", CommitRunKey = "run" }; craft.NoteEnd("run", 1, eighty, false, 1, new CraftScriptParams { FailExcludeSeconds = 10 });
        Program.Check(move.ExcludedText(2).Contains(eighty) && craft.ExcludedText(2).Contains(eighty), "move and craft retain 80-character failure reasons");
        string brain = Src("AIBrain.cs"), planner = Src("AIPlanner.cs"), life = Src("AILife.cs");
        int record = brain.IndexOf("AIPlanner.RecordFailure(s.Name", StringComparison.Ordinal), applying = brain.IndexOf("if (_applying)", record, StringComparison.Ordinal);
        Program.Check(record >= 0 && applying > record && brain.Substring(brain.LastIndexOf("if (s.Status == SkillStatus.Failed", record, StringComparison.Ordinal), record - brain.LastIndexOf("if (s.Status == SkillStatus.Failed", record, StringComparison.Ordinal)).Contains("!AIOutcomes.DownText(s.Reason)") && Regex.Matches(brain, @"\bbool shortAct\s*=").Count == 1, "brain records eligible failures before applying return");
        Program.Check(planner.Contains("if (taken) S.Failures.Answered(); else S.Failures.Lost();") && Regex.IsMatch(planner, @"S\.GearAlert\.Clear\(\); S\.SmeltAlert\.Clear\(\);\s*FindReset\(\);[^\n]*\n\s*S\.Failures\.Clear\(\);") && planner.Contains("internal static void ForgetUpperOffTime()\n    {\n        S.Failures.Clear();") && planner.Contains("S.Failures.Clear(); _events.Clear(); S._lastPlanAt") && planner.Contains("catch { S._reqHeld = false; AlertsSettled(false); if (rid > 0) BagTidyAnswerEnd(rid, false);") && planner.Contains("void OnGoalEnded(") && Src("AIBrain.NoProgress.cs").Contains("AIPlanner.RecentFailuresSummary("), "planner settles and clears reports at lifecycle boundaries");
        Program.Check(life.Contains("AIFailureText.AppendLifeReason(") && life.Contains("AIFailureText.LifeRepeatKey(") && Src("AIBaseWidenRun.cs").Contains("AIPlanner.RecordFailure(") && Src("AIBaseWidenSteps.cs").Contains("AIPlanner.RecordFailure(") && Src("AIBrain.MoveScript.cs").Contains("AIPlanner.RecordFailure("), "failure hooks are wired into life, widening and move scripts");
    }
}
