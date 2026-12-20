using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class FailureReportTests
{
    public static void Run()
    {
        Program.Check(FailureReasonFact.Fixed("(-78,33) 0.1초 -", "(#,#) #초 -", "(-78,33)").Shape == FailureReasonFact.Fixed("(12,-5) 12.5초 -", "(#,#) #초 -", "(12,-5)").Shape,
            "failure structured shape preserves standalone hyphens");
        var bagA = FailureReasonFact.Fixed("(1,2) 길 없음 · 가방 변화 없음", "(#,#) 길 없음", "(1,2)");
        var bagB = FailureReasonFact.Fixed("(3,4) 길 없음 · 가방 1개", "(#,#) 길 없음", "(3,4)");
        var multiA = FailureReasonFact.Fixed("안 된 칸: (1,2) 길 없음; (3,4) 길 없음", "안 된 칸: (#,#) 길 없음; (#,#) 길 없음");
        var multiB = FailureReasonFact.Fixed("안 된 칸: (1,2) 길 없음", "안 된 칸: (#,#) 길 없음");
        Program.Check(bagA.Shape == bagB.Shape && multiA.Shape != multiB.Shape,
            "failure reason fact keeps its structured shape and omits the bag tail when shaped by producer; tile clauses stay unsplit");
        TileFailureTests.Run();
        string key = AIFailureText.LifeRepeatKey("farm", "hoe", "Seed#v1", "", "tile:-78,33", "농사");
        Program.Check(key == AIFailureText.LifeRepeatKey("farm", "hoe", "Seed#v2", "", "tile:-77,33", "농사") && key != AIFailureText.LifeRepeatKey("farm", "water", "Seed", "", "tile:-77,33", "농사"), "life repeat keeps action and item while shaping coordinates");
        const string farmBase0 = "농사 · 일구기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 1칸 / 이번 실행이 시도한 1칸 / 일이 된 것으로 확인한 0칸 / 가방에 받은 것 0개 / 목표에 남은 1칸";
        const string farmBase1 = "농사 · 일구기 결과(칸 상태가 바뀐 것으로 셈): 목표 요청 1칸 / 이번 실행이 시도한 1칸 / 일이 된 것으로 확인한 1칸 / 가방에 받은 것 0개 / 목표에 남은 0칸";
        var lifeAllFail = new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(true, 0, 1, false, ""), "");
        var lifeOk = new LifeResultFact("farm", "hoe", true, 1, 1, 1, 0, 0, "changed_tiles", AIReportObs.ClassifyLifeOutcome(false, 1, 1, false, ""), "");
        var lifePart = new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(false, 0, 1, true, "안 된 칸 1곳 · 옆에 설 칸 없음 — (1,1)"), "안 된 칸 1곳 · 옆에 설 칸 없음 — (1,1)");
        var lifeNotPart = new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(false, 0, 1, false, "안 된 칸 1곳"), "");
        Program.Check(AIReportObs.RenderLifeResult(lifeAllFail) == farmBase0 + " · 실패 이유: 사유 미기재"
            && AIReportObs.RenderLifeResult(lifeOk) == farmBase1
            && AIReportObs.RenderLifeResult(lifePart) == farmBase0 + " · 일부 미완료 사유: 안 된 칸 1곳 · 옆에 설 칸 없음 — (1,1)"
            && AIReportObs.RenderLifeResult(lifeNotPart) == farmBase0,
            "life result carries failure and partial failure reasons via ClassifyLifeOutcome + RenderLifeResult");
        string lifeLong = new string('가', 400);
        var lifeLongFact = new LifeResultFact("farm", "hoe", true, 1, 1, 0, 0, 1, "changed_tiles", AIReportObs.ClassifyLifeOutcome(true, 0, 1, false, lifeLong), lifeLong);
        Program.Check(AIReportObs.RenderLifeResult(lifeLongFact) == farmBase0 + " · 실패 이유: " + lifeLong && TileFailures.MaxChars == 260, "Q1: the life reason whole (400 characters, no cut), the tiles' words 260");
        var b = new FailureReportBuffer();
        for (int i = 0; i < 4; i++) b.AddStructured("farm", "farm:#,#", "(#,#) 길 없음", "(" + i + ",0) 길 없음", new[] { $"({i},0)" }, "goal", i);
        b.AddStructured("farm", "farm:#,#", "(#,#) 길 없음", "(3,0) 길 없음", new[] { "(3,0)" }, "goal", 4);
        var g = b.Take(out int mg, out int mc);
        Program.Check(g.Count == 1 && g[0].Count == 5 && g[0].Targets.Count == 3 && g[0].ExtraTargets == 1, "failure groups count distinct targets");
        Program.Check(FailureReportBuffer.ToReportJson(g, mg, mc, 5, x => x.Replace("\\", "\\\\").Replace("\"", "\\\"")).Contains("\"targets_more\":1"), "failure report serializes targets");
        b.AddStructured("farm", "farm:#,#", "(#,#) 길 없음", "(4,0) 길 없음", new[] { "(4,0)" }, "new", 6);
        b.AddStructured("dig", "dig:#,#", "blocked", "blocked", new[] { "(1,0)" }, "", 7); b.Lost();
        var peek = b.PeekAll(); g = b.Take(out mg, out mc);
        Program.Check(peek.Count == 2 && g.Count == 2 && g[0].Count == 6 && g[0].Goal == "new", "lost report merges with pending and peek is non-consuming");
        b.Take(out mg, out mc); b.Answered(); Program.Check(b.Take(out mg, out mc).Count == 0, "repeated take restores and acknowledgement consumes"); b.Clear();
        for (int i = 0; i < 70; i++) b.AddStructured("skill" + i, "key", "reason", "reason", new[] { "key" }, "", i);
        for (int i = 0; i < 199; i++) b.AddStructured("skill0", "key", "reason", "reason", new[] { "key" }, "", i);
        g = b.Take(out mg, out mc); Program.Check(g.Count == 12 && g[0].Count == 200 && mg == 58 && mc == 58, "tracked groups and overflow are counted");
        Program.Check(AIFieldText.ResultChars == 480, "failure text limits: the expedition result's budget");
        BoundariesAndWiring();
        A07StructuredEquivalenceTests();
    }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static void BoundariesAndWiring()
    {
        Program.Check(AIFailureText.WhereShape("tile:-78,33") == "tile:#,#" && AIFailureText.WhereShape("rect:1,2,3,4") == "rect:#,#,#,#" && AIFailureText.WhereShape("station:CopperWorkbench@-10,5") == "station:CopperWorkbench@#,#", "structured where shapes preserve protocol separators");
        Program.Check(AIFailureText.CleanReason("a😀z") == "a😀z" && AIFailureText.CleanReason(" \n\t ") == "사유 미기재", "reason keeps every character (surrogate pairs too), a blank one says so");
        string reportSrc = Src("Core/AIFailureReport.cs");
        Program.Check(!reportSrc.Contains("TrimReason") && !reportSrc.Contains("AITextCut") && !File.Exists(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AITextCut.cs")), "no reason cut is left in the failure report");
        Program.Check(AIFailureText.CleanReason("a\n\tb\u0001") == "a b" && AIFailureText.CleanReason("") == "사유 미기재" && AIFailureText.CleanReason(new string('x', 400)) == new string('x', 400), "reason removes controls and supplies fallback, never cut");
        string station = AIFailureText.LifeRepeatKey("craft", "make", "ore", "", "station:CopperWorkbench@-10,5", "craft");
        Program.Check(station != AIFailureText.LifeRepeatKey("craft", "make", "ore", "", "station:TinWorkbench@-10,5", "craft") && station != AIFailureText.LifeRepeatKey("craft", "make", "bar", "", "station:CopperWorkbench@-10,5", "craft") && station != AIFailureText.LifeRepeatKey("craft", "take", "ore", "", "station:CopperWorkbench@-10,5", "craft"), "life keys distinguish station, item and action");
        foreach (string place in new[] { "field", "chest" }) Program.Check(AIFailureText.LifeRepeatKey("life", "take", "ore", "", place + ":-10,5", "life") == AIFailureText.LifeRepeatKey("life", "take", "ore", "", place + ":20,-7", "life"), "life keys group locations of the same kind");
        var b = new FailureReportBuffer();
        for (int i = 0; i < 64; i++) b.AddStructured("skill" + i, "key", "reason", "reason", new[] { "key" }, "", 10);
        for (int i = 0; i < 200; i++) b.AddStructured("skill64", "key", "reason", "reason", new[] { "key" }, "", 10);
        b.Take(out int mg, out int mc);
        Program.Check(mg == 53 && mc == 252 && b.InFlightGroupCount == 65, "overflow counts unique groups and every occurrence");
        for (int i = 0; i < 64; i++) b.AddStructured("skill" + i, "key", "reason", "reason", new[] { "key" }, "", 10);
        b.AddStructured("skill64", "key", "reason", "reason", new[] { "key" }, "", 10); b.Lost();
        Program.Check(b.PendingGroupCount == 65, "lost report deduplicates overflow keys");
        b.Take(out mg, out mc); Program.Check(mg == 53 && mc == 305, "lost report preserves overflow occurrences");
        b.Clear();
        for (int i = 0; i < 64; i++) b.AddStructured("fill" + i, "key", "reason", "reason", new[] { "key" }, "", 1);
        for (int i = 0; i < 200; i++) b.AddStructured("B", "key", "reason", "reason", new[] { "key" }, "", 1);
        b.Take(out mg, out mc); b.AddStructured("B", "key", "reason", "reason", new[] { "key" }, "", 2); b.Lost();
        Program.Check(b.PeekAll().Single(x => x.Skill == "B").Count == 201 && b.PendingGroupCount == 65, "lost overflow merges exact count into pending group");
        var g = b.Take(out mg, out mc); Program.Check(g[0].Skill == "B" && g[0].Count == 201 && mg == 53 && mc == 53, "merged overflow does not remain in more count");
        b.Clear();
        for (int i = 0; i < 64; i++) b.AddStructured("fill" + i, "key", "reason", "reason", new[] { "key" }, "", 1);
        for (int repeat = 0; repeat < 3; repeat++) for (int i = 0; i < 514; i++) b.AddStructured("overflow" + i, "key", "reason", "reason", new[] { "key" }, "", 1);
        Program.Check(b.PendingGroupCount == 577, "overflow beyond tracked keys contributes one group");
        b.Take(out mg, out mc); Program.Check(mg == 565 && mc == 1594 && b.InFlightGroupCount == 577, "repeated untracked overflow does not inflate more groups");
        b.Clear(); b.AddStructured("skill", "tile:#,#", "blocked #", "blocked 1", new[] { "(1,1)" }, "old", 10); b.Take(out mg, out mc);
        b.AddStructured("skill", "tile:#,#", "blocked #", "blocked 2", new[] { "(2,2)" }, "new", 10);
        var peek = b.PeekAll(); b.Lost(); var merged = b.PeekAll();
        Program.Check(peek[0].Reason == "blocked 2" && merged[0].Reason == peek[0].Reason && merged[0].Goal == "new", "equal timestamps retain the latest reason across retries");
        b.Clear(); for (int i = 0; i < 100; i++) b.AddStructured("skill", "tile:#,#", "blocked (#,#)", "blocked (" + i + ",0)", new[] { $"({i},0)" }, "", i);
        b.Take(out mg, out mc); b.AddStructured("skill", "tile:#,#", "blocked (#,#)", "blocked (99,0)", new[] { "(99,0)" }, "", 101); b.Lost();
        Program.Check(b.PeekAll()[0].ExtraTargets == 97, "target identities survive copying and retry merges beyond 64");
        var groups = new List<FailureGroup> { new FailureGroup { Skill = "quote\"slash\\", Reason = "line\nnext", Goal = "goal", Count = 1, LastAt = 3 } };
        string json = FailureReportBuffer.ToReportJson(groups, 1, 2, 5, x => x.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n"));
        var rows = (List<object>)ExpJson.Parse(json); var row = (Dictionary<string, object>)rows[0]; var more = (Dictionary<string, object>)rows[1];
        Program.Check((string)row["skill"] == "quote\"slash\\" && (string)row["reason"] == "line\nnext" && more.ContainsKey("more_groups") && more.ContainsKey("more_count"), "report JSON round trips escaped text and overflow structure");
        b.Clear();
        b.AddStructured("꺼내기", "inventory:take:#", "상자 접근 실패", "상자 접근 실패", new[] { "inventory:take:1" }, "Wood 꺼내기", 10, unix: 100, goalRev: 7);
        var original = b.TakeFacts(100, 10).Groups.Single();
        b.Lost();
        var retried = b.TakeFacts(101, 11).Groups.Single();
        Program.Check(original.GoalRev == 7 && original.Goal == "Wood 꺼내기" && retried.GoalRev == original.GoalRev
            && retried.Goal == original.Goal && retried.Reason == original.Reason && retried.Count == 1,
            "a lost report retains the original life goal, reason and count when retried");
        string longReason = new string('x', 350);
        Program.Check(AIFieldText.Result("skill", longReason, new List<string>()).Contains(longReason), "field result retains a 350-character reason");
        string eighty = new string('z', 80);
        var move = new MoveRunState(1) { CommitKey = "key", CommitRunKey = "run" }; move.NoteEnd("run", 1, eighty, 1, new MoveRunParams { FailExcludeSeconds = 10 });
        var craft = new CraftScriptState(1) { CommitKey = "key", CommitRunKey = "run" }; craft.NoteEnd("run", 1, eighty, false, 1, new CraftScriptParams { FailExcludeSeconds = 10 });
        Program.Check(move.ExcludedText(2).Contains(eighty) && craft.ExcludedText(2).Contains(eighty), "move and craft retain 80-character failure reasons");
        string brain = Src("AIBrain.cs"), planner = Src("AIPlanner.cs") + "\n" + Src("AIPlanner.Delivery.cs"), life = Src("AILife.cs");
        int eligible = brain.IndexOf("if (s.Status == SkillStatus.Failed && !ignoredSkill && !isDown && !AIOutcomes.DownText(s.Reason) && !goneOther)", StringComparison.Ordinal);
        int record = brain.IndexOf("AIPlanner.RecordFailure(s.Name", StringComparison.Ordinal);
        int applying = brain.IndexOf("if (_applying || suppressGuardEnd || s.SuppressEndDeciderCall) return;", StringComparison.Ordinal);
        Program.Check(eligible >= 0 && record > eligible && applying > record
            && brain.Contains("oldLife ? s.ObservationGoalText : Goal.IsReal ? Goal.Text : \"\"")
            && brain.Contains("AIPlanner.RecordFailure(s.Name, workKey.NormalizedKey, facts?.FailShape ?? reasonFact.Shape, s.Reason, s.ResolveTargets(),")
            && Src("AIPlanner.Failures.cs").Contains("goalRev >= 0 ? goalRev : AIBrain.GoalRevision"),
            "eligible failures are recorded before the apply guard, using the prior goal for a late life failure");
        Program.Check(planner.Contains("if (taken) S.Failures.Answered(); else S.Failures.Lost();")
            && Regex.IsMatch(planner, @"S\.GearAlert\.Clear\(\); S\.SmeltAlert\.Clear\(\);\s*FindReset\(\);[^\n]*\n\s*S\.Failures\.Clear\(\);")
            && planner.Contains("internal static void ForgetUpperOffTime()\n    {\n        S.Failures.Clear();")
            && planner.Contains("S.Failures.Clear(); ClearEvents(); S._lastPlanAt")
            && planner.Contains("private static void SettleDelivery(") && planner.Contains("private static void DiscardForUpperOff(")
            && planner.Contains("RollbackUnbuilt(rid, req);") && planner.Contains("AlertsSettled(rid, false);") && planner.Contains("void OnGoalEnded("),
            "planner settles and clears reports at lifecycle boundaries");
        string obsCore = Src("Core/AIReportObs.cs");
        Program.Check(life.Contains("string failReason = facts?.FailDetail ?? skill.Reason ?? \"\";")
            && life.Contains("AIReportObs.ClassifyLifeOutcome(") && life.Contains("facts?.PartlyFailed == true")
            && life.Contains("AIBrain.ObserveExecution(AIReportObs.RenderLifeResult(result), skill, isLifeResult: true);") && obsCore.Contains("AIFailureText.CleanReason(r.FailReason)")
            && !Src("Core/AIFailureReport.cs").Contains("AppendLifeReason") && Src("AIWayLayer.Memory.cs").Contains("WayNotes.Shape(Cut(e.FailKey, 80))")
            && Src("AIWayLayer.Memory.cs").Contains("WayNotes.PlanEndRecord(") && Src("Core/AIWayNotes.cs").Contains("ev = EndEvidence(e);")
            && !Src("AIWayLayer.Memory.cs").Contains("Cut(e.FailHead")
            && life.Contains("string why = facts?.FailShape ?? skill.ResolveFailure().Shape;")
            && life.Contains("AIFailureText.LifeRepeatKey(") && Src("AIBaseWidenRun.cs").Contains("AIPlanner.RecordFailure(")
            && Src("AIBaseWidenSteps.cs").Contains("AIPlanner.RecordFailure(") && Src("AIBrain.MoveScript.cs").Contains("AIPlanner.RecordFailure("),
            "failure hooks are wired into life, widening and move scripts");
    }

    // T3 & T4: structured failure-key equivalence, ordinal tie-break, empty reasons, walk/body tails, farm causes, bag tails, MoveScript & BaseWiden sites
    static void A07StructuredEquivalenceTests()
    {
        // 1. WhereShape: protocol selectors (including farm region:) + '+'/'whitespace' boundary + base: single-level guard + CollapseShapeSpaces fast path
        var whereCases = new[]
        {
            ("tile:-78,33", "tile:#,#"),
            ("rect:19,7,22,9", "rect:#,#,#,#"),
            ("region:1,2", "region:#,#"),
            ("region:1,2;3,4", "region:#,#;#,#"),
            ("region:5,6;7,8", "region:#,#;#,#"),
            ("region:-1,2;3,-4;5,6", "region:#,#;#,#;#,#"),
            ("chest:-10,5", "chest:#,#"),
            ("field:3,-4", "field:#,#"),
            ("station:CopperWorkbench@-10,5", "station:CopperWorkbench@#,#"),
            ("pot:CookingPot@4,-7", "pot:CookingPot@#,#"),
            ("bed:Bed@0,2", "bed:Bed@#,#"),
            ("area:-16,0,16", "area:#,#,#"),
            ("base:area:-16,0,16", "base:area:#,#,#"),
            ("base:chest:5,6", "base:chest:#,#"),
            ("base:-20,10", "base:#,#"),
            ("farm", "farm"),
            ("base", "base"),
            ("hand", "hand"),
            ("내 창고 2번", "내 창고 2번"),
            ("tile:+1,2", "tile:+1,2"),
            ("tile:1, 2", "tile:1, 2"),
            ("tile: 1,2", "tile: 1,2"),
            ("region:+1,2;3,4", "region:+1,2;3,4"),
            ("region:1,2;", "region:1,2;"),
            ("base:base:1", "base:base:1"),
        };
        string cleanLiteral = "상자가 없음 — 확인 실패";
        Program.Check(whereCases.All(c => AIFailureText.WhereShape(c.Item1) == c.Item2)
            && AIFailureText.LifeRepeatKey("farm", "hoe", "", "", "region:1,2;3,4", "밭 일구기")
                == AIFailureText.LifeRepeatKey("farm", "hoe", "", "", "region:5,6;7,8", "밭 일구기")
            && ReferenceEquals(AIFailureText.CollapseShapeSpaces(cleanLiteral), cleanLiteral)
            && AIFailureText.CollapseShapeSpaces("  a\t  b\n ") == "a b",
            "T3-1. WhereShape decomposes protocol selectors incl. region:, rejects +/space/nested base:, and CollapseShapeSpaces avoids allocation when already normalized");

        // 2. LifeRepeatKey same/different pairs (Cook second & clear/clearout, Sleep/Craft/Inventory/Maintenance)
        string cookA = AIFailureText.LifeRepeatKey("cook", "fill", "Mushroom#v0", "HeartBerry#v1", "pot:CookingPot@1,2", "요리");
        string cookB = AIFailureText.LifeRepeatKey("cook", "fill", "Mushroom#v2", "HeartBerry#v3", "pot:CookingPot@-9,8", "요리");
        string cookDiffSecond = AIFailureText.LifeRepeatKey("cook", "fill", "Mushroom#v0", "GlowTulip#v0", "pot:CookingPot@1,2", "요리");
        string cookClear = AIFailureText.LifeRepeatKey("cook", "clear", "", "", "pot:CookingPot@1,2", "요리");
        string cookClearOut = AIFailureText.LifeRepeatKey("cook", "clearout", "", "", "pot:CookingPot@1,2", "요리");
        string sleepA = AIFailureText.LifeRepeatKey("rest", "sleep", "", "", "bed:Bed@1,2", "잠자기");
        string sleepB = AIFailureText.LifeRepeatKey("rest", "sleep", "", "", "bed:Bed@5,-3", "잠자기");
        Program.Check(cookA == cookB && cookA != cookDiffSecond && cookClear != cookClearOut && sleepA == sleepB
            && AIFailureText.LifeRepeatKey("maintenance", "salvage", "CopperSword#v0", "", "station:SalvageAndRepairStation@1,2", "정비")
               == AIFailureText.LifeRepeatKey("maintenance", "salvage", "CopperSword#v1", "", "station:SalvageAndRepairStation@9,-9", "정비"),
            "T3-2. LifeRepeatKey groups same life work across coordinates/variations and separates second item, clear vs clearout, and station name");

        // 3. Entity {Index}.{Version} -> single '#' (never '#.#') + AICraft ReadRecipe catch e.GetType().Name + GiveSpot Entity(#:#)
        string craftSrc = Src("AICraft.cs"), maintSrc = Src("AIMaintenance.cs"), maintSalvSrc = Src("AIMaintenance.Salvage.cs"), giveSrc = Src("AIInventory.GiveSpot.cs");
        AIMaintenanceRules.SalvageTarget("CopperSword", 3, "Wood", 3, out string salvageTargetA);
        AIMaintenanceRules.SalvageRoom(0, false, 2, out string salvageRoomA);
        AIMaintenanceRules.SlotItemChanged("CopperSword", "Wood", 3, out string slotChangedA);
        Program.Check(salvageTargetA != null && salvageTargetA.Contains("#") && !salvageTargetA.Contains("3")
            && salvageRoomA != null && salvageRoomA.Contains("#") && !salvageRoomA.Contains("2")
            && slotChangedA != null && slotChangedA.Contains("#") && !slotChangedA.Contains("3")
            && craftSrc.Contains("\"레시피 규칙 미확인: \" + e.GetType().Name")
            && !craftSrc.Contains("#.#") && !maintSrc.Contains("#.#") && !maintSalvSrc.Contains("#.#")
            && giveSrc.Contains("(Entity(#:#))"),
            "T3-3. Entity Index.Version shapes collapse to single '#', ReadRecipe catch uses e.GetType().Name, GiveSpot keeps player name verbatim with (Entity(#:#))");

        // 4. 12th-place ordinal tie-break boundary (same Count=2, LastAt=10f): '잠' (U+C7A0) < '침' (U+CE68)
        static (List<FailureGroup> groups, int mg, int mc) RunTie(bool reverseAB)
        {
            var tb = new FailureReportBuffer();
            void Put(string skill)
            {
                tb.AddStructured(skill, "k", "r", "r", new[] { "t1" }, "", 10f);
                tb.AddStructured(skill, "k", "r", "r", new[] { "t2" }, "", 10f);
            }
            for (int i = 0; i < 11; i++) Put($"가{i:D2}");
            if (reverseAB) { Put("침대 사용"); Put("잠자기"); }
            else { Put("잠자기"); Put("침대 사용"); }
            var g = tb.Take(out int mg, out int mc);
            return (g, mg, mc);
        }
        var tieFwd = RunTie(false);
        var tieRev = RunTie(true);
        Program.Check(tieFwd.groups.Count == 12 && tieFwd.groups[11].Skill == "잠자기" && tieFwd.mg == 1 && tieFwd.mc == 2
            && tieRev.groups.Count == 12 && tieRev.groups[11].Skill == "잠자기" && tieRev.mg == 1 && tieRev.mc == 2
            && tieFwd.groups.Select(x => x.GroupKey).SequenceEqual(tieRev.groups.Select(x => x.GroupKey)),
            "T3-4. 12th-place ordinal tie-break selects '잠자기' over '침대 사용' deterministically regardless of insertion order (more_groups=1, more_count=2)");

        // 5. Empty/null reason -> Shape "" and display "사유 미기재"
        var emptyBuf = new FailureReportBuffer();
        var rfEmpty = FailureReasonFact.Fixed("");
        var rfNull = FailureReasonFact.Fixed(null);
        emptyBuf.AddStructured("대기", "wait", rfEmpty.Shape, rfEmpty.Text, new[] { "wait" }, "", 1f);
        emptyBuf.AddStructured("대기", "wait", rfNull.Shape, rfNull.Text, new[] { "wait" }, "", 2f);
        var eg = emptyBuf.Take(out int emg, out int emc);
        string ej = FailureReportBuffer.ToReportJson(eg, emg, emc, 5f, s => s);
        Program.Check(rfEmpty.Shape == "" && rfNull.Shape == "" && eg.Count == 1 && eg[0].Count == 2 && eg[0].Reason == "사유 미기재"
            && ej.Contains("\"reason\":\"사유 미기재\""),
            "T3-5. Empty and null reasons share empty Shape, merge into one group, and render as '사유 미기재'");

        // 6. Walk target non-misattribution + HasWalkKey tail exclusion vs non-Walk tail inclusion
        var walkFact = WalkFailWords.Of("상자로 가지 못함: ", "길 없음(막는 것: 벽) — 내가 보거나 지나간 칸으로는 (24,7)까지 갈 수 있고 막는 칸 (23,7)", "길 없음[막힘]", "길 없음(막는 것: 벽)").ToFailureFact("상자로 가지 못함: 길 없음(막는 것: 벽) — 내가 보거나 지나간 칸으로는 (24,7)까지 갈 수 있고 막는 칸 (23,7)");
        var doorTail = FailureReasonFact.Fixed("지난 문 닫기 끊김 — 문 (3,4)이 열림", "지난 문 닫기 끊김 — 문 (#,#)이 열림", "(3,4)");
        var walkWithTail = walkFact.AppendBodyTail(" · ", doorTail);
        var plainBase = FailureReasonFact.Fixed("재료 3개 부족", "재료 #개 부족");
        var plainWithTail = plainBase.AppendBodyTail(" · ", doorTail);
        var plainWithOwnTarget = FailureReasonFact.Fixed("(1,2)에 놓지 못함", "(#,#)에 놓지 못함", "(1,2)").AppendBodyTail(" · ", doorTail);
        Program.Check(walkFact.HasWalkKey && walkFact.ReasonTarget == null
            && walkWithTail.Shape == "상자로 가지 못함: 길 없음[막힘]"
            && walkWithTail.Head == "상자로 가지 못함: 길 없음(막는 것: 벽) · 지난 문 닫기 끊김 — 문 (3,4)이 열림"
            && walkWithTail.ReasonTarget == null
            && !plainWithTail.HasWalkKey
            && plainWithTail.Shape == "재료 #개 부족 · 지난 문 닫기 끊김 — 문 (#,#)이 열림"
            && plainWithTail.ReasonTarget == "(3,4)"
            && plainWithOwnTarget.ReasonTarget == "(1,2)",
            "T3-6. Walk never misattributes reached/blocking tiles, HasWalkKey excludes body door tail from Shape while keeping Head, non-Walk includes door tail in Shape");

        // 7. Farm TileFailures: same whyCode ("no_reach") with different cause strings stay distinct; tile dedup & order preserved
        var tfA = new TileFailures("일굴 칸");
        tfA.Add(5, 6, "가지 못함: 길 없음", "벽 막힘", (4, 6), new[] { (5, 5) }, "가지 못함: 길 없음[막힘]", "벽");
        tfA.Add(5, 7, "가지 못함: 길 없음", "벽 막힘", (4, 7), new[] { (5, 5) }, "가지 못함: 길 없음[막힘]", "벽");
        tfA.Add(5, 6, "가지 못함: 길 없음", "중복", null, null, "가지 못함: 길 없음[막힘]", "물");
        var tfB = new TileFailures("일굴 칸");
        tfB.Add(5, 6, "옆에 설 칸 없음");
        Program.Check(tfA.Shape != tfB.Shape && tfA.Tiles.SequenceEqual(new[] { "(5,6)", "(5,7)" }),
            "T4-1. Farm TileFailures keeps distinct cause shapes under same whyCode and preserves first-seen tile order without duplicates");

        // 8. StoreSkill / TunnelSkill / AIBreakStand '· 가방' tail: Axis 1 & 3 merge (T), Axis 2 queue (PendingReports) stays distinct (F)
        string baseSrc = Src("AIBase.cs"), tunSrc = Src("AITunnelSkill.cs");
        var storeA = FailureReasonFact.Fixed("가방에 넣을 물건이 없음 · 가방 변화 없음", "가방에 넣을 물건이 없음");
        var storeB = FailureReasonFact.Fixed("가방에 넣을 물건이 없음 · 가방 Wood +2", "가방에 넣을 물건이 없음");
        var stBuf = new FailureReportBuffer();
        stBuf.AddStructured("보관", "store:chest:#,#", storeA.Shape, storeA.Text, new[] { "(1,2)" }, "", 1f);
        stBuf.AddStructured("보관", "store:chest:#,#", storeB.Shape, storeB.Text, new[] { "(3,4)" }, "", 2f);
        var stGroups = stBuf.Take(out _, out _);
        var pr = new PendingReports();
        pr.Add(new LifeRepeatFailureFact("가방 조작", "inventory", "store", "Wood", "chest:1,2", storeA.Text, 2, 1, 1));
        pr.Add(new LifeRepeatFailureFact("가방 조작", "inventory", "store", "Wood", "chest:1,2", storeB.Text, 2, 1, 2));
        var prRows = pr.TakeAll();
        string goneText = AIBreakStand.GoneNotMineText("Wood", 100, 100, 5f, false);
        string goneShape = AIBreakStand.GoneNotMineShape("Wood", false);
        Program.Check(storeA.Shape == storeB.Shape && stGroups.Count == 1 && stGroups[0].Count == 2
            && prRows.Count == 2 && prRows[0].SameReason == storeA.Text && prRows[1].SameReason == storeB.Text
            && goneText.Contains(" · 가방 변화 없음") && !goneShape.Contains("· 가방")
            && baseSrc.Contains("private FailureReasonFact SummaryFact(World server, Entity player, string why, string whyShape)")
            && tunSrc.Contains("tailShape = $\" · 벽 #개 뚫음{fillShape}{crossShape}\""),
            "T4-2. StoreSkill/TunnelSkill/AIBreakStand omit '· 가방' tail from Shape (Axis 1/3 merge T) while keeping full Text (Axis 2 PendingReports distinct F)");

        // 9. MoveScript 5 direct RecordFailure sites (buffer-level merge/separation with real inventory:sort_bag:#:# key; full runtime BagTidySkill payload verified in life-inventory-tests)
        string msSrc = Src("AIBrain.MoveScript.cs");
        int msRecCount = Regex.Matches(msSrc, @"(?<!AIPlanner\.|void\s)\bRecordFailure\(").Count;
        bool msAutoGuard = msSrc.Contains("if (!IsAuto) AIPlanner.RecordFailure(");
        var m1 = new TidyMove { From = 3, To = 1, Count = 5, Swap = false };
        var m2 = new TidyMove { From = 9, To = 2, Count = 12, Swap = false };
        var msBuf = new FailureReportBuffer();
        msBuf.AddStructured("무덤 뒤 가방 정렬", "inventory:sort_bag:#:#", "정리 요청 큐에 넣지 못함", "정리 요청 큐에 넣지 못함", new[] { "inventory:sort_bag:0.0:-1" }, "", 1f);
        msBuf.AddStructured("무덤 뒤 가방 정렬", "inventory:sort_bag:#:#", "정리 요청 큐에 넣지 못함", "정리 요청 큐에 넣지 못함", new[] { "inventory:sort_bag:0.0:-1" }, "", 2f);
        msBuf.AddStructured("무덤 뒤 가방 정렬", "inventory:move:#:#:#:#:#:#:#:#:#:#", $"{m1.Shape()} 실패", $"{m1} 실패", new[] { "inventory:move:1:3:1:1:5:1:0:0:5:0" }, "", 3f);
        msBuf.AddStructured("무덤 뒤 가방 정렬", $"bagtidy:{m1.Shape()}", $"{m1.Shape()} 옮기기 선택지 없음", $"{m1} 옮기기 선택지 없음", new[] { $"bagtidy:{m1}" }, "", 4f);
        msBuf.AddStructured("무덤 뒤 가방 정렬", $"bagtidy:{m2.Shape()}", $"{m2.Shape()} 옮기기 선택지 없음", $"{m2} 옮기기 선택지 없음", new[] { $"bagtidy:{m2}" }, "", 5f);
        var msGroups = msBuf.Take(out _, out _);
        Program.Check(msRecCount == 5 && msAutoGuard && m1.Shape() == "#->#x#" && m1.Shape() == m2.Shape()
            && msGroups.Count == 3
            && msGroups.Any(x => x.GroupKey == "무덤 뒤 가방 정렬|inventory:sort_bag:#:#|정리 요청 큐에 넣지 못함" && x.Count == 2)
            && msGroups.Any(x => x.GroupKey == "무덤 뒤 가방 정렬|inventory:move:#:#:#:#:#:#:#:#:#:#|#->#x# 실패" && x.Count == 1)
            && msGroups.Any(x => x.GroupKey == "무덤 뒤 가방 정렬|bagtidy:#->#x#|#->#x# 옮기기 선택지 없음" && x.Count == 2),
            "T4-3. MoveScript 5 RecordFailure sites: sort_bag (#:#) Start/Tick merge; restore Tick (inventory:move) and Start/null (bagtidy) stay separated by key source");

        // 10. BaseWiden 5 direct RecordFailure sites count + real production RoslynScene verification (Farm, Gather, Named targets, Sleep EndFact, BaseWiden 5 sites)
        string bwRunSrc = Src("AIBaseWidenRun.cs"), bwStepSrc = Src("AIBaseWidenSteps.cs");
        int bwRunRec = Regex.Matches(bwRunSrc, @"AIPlanner\.RecordFailure\(").Count;
        int bwStepRec = Regex.Matches(bwStepSrc, @"AIPlanner\.RecordFailure\(").Count;
        Program.Check(bwRunRec == 3 && bwStepRec == 2,
            "T4-4. BaseWiden keeps 5 direct RecordFailure sites (3 run + 2 seal)");
        FailureProducerSceneTests.Run();
    }
}
