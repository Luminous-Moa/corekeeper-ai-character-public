// GC: 목표 수 규칙 1단계 (2026-11-12, work/2026-11/2026-11-11-채집스크립트/goalcount-design.md 개정 5, 6-1 시험 표).
// Core/AIGoalCount (count_is, Have, NeedToAdd, step JSON, recent_ended) and the wiring in the Unity sources (read as text).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

public static class GoalCountTests
{
    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static AIGoalCount.BagItem B(int n, bool broken = false, bool gear = false, bool cursor = false, int variation = 0, int slot = 0)
        => new AIGoalCount.BagItem { Amount = n, Broken = broken, Gear = gear, Cursor = cursor, Variation = variation, Slot = slot };
    static AIGoalCount.HaveResult Bag(params int[] n)
    {
        var l = new List<AIGoalCount.BagItem>(); foreach (int x in n) l.Add(B(x));
        return AIGoalCount.Have(l, null, null, false);
    }
    static string Esc(string s) => s;
    static AIGoalCount.EndedRow Row(string d, string item, string end, float at, long got = 0, int haveThen = 0, string countIs = "more", string by = null)
        => new AIGoalCount.EndedRow { Do = d, Item = item, End = end, At = at, Unix = (long)at, Got = got, HaveThen = haveThen, CountIs = countIs, Count = 25, By = by };

    public static void Run()
    {
        // ---- count_is values and defaults (2-1, 2-3, S7 mod side, S17)
        Program.Check(AIGoalCount.Normalize(" Total ") == "total" && AIGoalCount.Normalize("MORE") == "more" && AIGoalCount.Normalize("all") == null && AIGoalCount.Normalize(null) == null,
            "count_is: total / more in any case; anything else is no value");
        Program.Check(AIGoalCount.Resolve(null, false) == "total" && AIGoalCount.Resolve("all", false) == "total" && AIGoalCount.Resolve(null, true) == "more" && AIGoalCount.Resolve("total", true) == "total" && AIGoalCount.Resolve("more", false) == "more",
            "count_is default: the upper LLM's step total, the host's goal more; a given value wins; an unknown value is the default (never refused)");
        Program.Check(AIGoalCount.IsHostTotalWord("합계") && AIGoalCount.IsHostTotalWord("TOTAL") && AIGoalCount.IsHostTotalWord("총량") && !AIGoalCount.IsHostTotalWord("5") && !AIGoalCount.IsHostTotalWord(null),
            "S17: the host's word for total (합계 / total / 총량)");
        Program.Check(AIGoalCount.Counted("gather") && AIGoalCount.Counted("craft") && !AIGoalCount.Counted("smelt") && !AIGoalCount.Counted("give"), "count_is is for gather / craft only");

        // ---- parse (S12 protocol part): plan steps and the one goal carry count_is; not on other steps
        var a = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"plan\":[{\"do\":\"gather\",\"item\":\"Wood\",\"count\":15,\"count_is\":\"total\"},{\"do\":\"craft\",\"item\":\"WoodHelm\",\"count\":1,\"count_is\":\"more\"},{\"do\":\"smelt\",\"mode\":\"put\",\"item\":\"CopperBar\",\"count\":2,\"count_is\":\"total\"},{\"do\":\"gather\",\"item\":\"Wood\",\"count\":3,\"count_is\":\"all\"},{\"do\":\"gather\",\"item\":\"Wood\",\"count\":3}]}}").Answer;
        Program.Check(a.Plan.Count == 5 && a.Plan[0].CountIs == "total" && a.Plan[1].CountIs == "more" && a.Plan[2].CountIs == null && a.Plan[3].CountIs == null && a.Plan[4].CountIs == null,
            "parse: plan steps keep total / more; a smelt step and an unknown or left-out value have none");
        Program.Check(a.Plan[0].Text.EndsWith(" count_is=total") && !a.Plan[4].Text.Contains("count_is"), "PlanStep.Text shows a given count_is only");
        var g = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"goal\":{\"do\":\"craft\",\"item\":\"WoodHelm\",\"count\":1,\"count_is\":\"more\"}}}").Answer;
        var g2 = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"goal\":{\"do\":\"take\",\"item\":\"Wood\",\"count\":1,\"count_is\":\"more\"}}}").Answer;
        Program.Check(g.GoalCountIs == "more" && g2.GoalCountIs == null, "parse: the one goal's count_is (gather / craft only)");

        // ---- Have (3-1, S8a, S9, S11; R4 cursor)
        var mixed = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(10), B(5, variation: 3), B(1, broken: true), B(1, gear: true), B(2, cursor: true) },
            new List<AIGoalCount.ChestCount> { new AIGoalCount.ChestCount { Tile = "1,1", Amount = 9, Live = true } }, new List<int> { 15 }, false);
        Program.Check(mixed.Total == 15 && mixed.Bag == 15 && mixed.Broken == 1 && mixed.Chests == 9,
            $"S8a/S11 (검수 1 M2): total = every variation, no broken, no worn gear, not the cursor slot; a near chest is not counted with the switch off ({mixed.Total}, broken {mixed.Broken})");
        Program.Check(mixed.Material == 10 + 5 + 1 + 1 + 2 + 15,
            $"S8b: material = the whole buffer as it is (broken, worn, cursor too) + the craft chests, switch off or not ({mixed.Material})");
        var s8b = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(15) }, null, new List<int> { 15 }, false);
        Program.Check(s8b.Material == 30 && s8b.Total == 15 && AIGoalCount.NeedToAdd("total", 26, s8b.Total, 0) == 11,
            "S8b: bag 15 + workbench chest 15 = 30 for a 26 recipe (no false shortage); the completion total stays the bag");
        var s9 = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(1, broken: true) }, null, null, false);
        Program.Check(s9.Total == 0 && s9.Broken == 1 && AIGoalCount.NeedToAdd("total", 1, s9.Total, 0) == 1,
            "S9: a broken WoodMiningPick only: craft WoodMiningPick 1 (total) still has to make one");

        // 검수 1 M2: a made item waits in the cursor until the craft moves it into the bag — it does not complete the step
        // (total: the bag 0 + the cursor 1 for craft 1 is not done; more: started at 0, the cursor 1 is no gain yet), and a
        // later move into the bag does
        var inCursor = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(1, cursor: true, slot: 50) }, null, null, false);
        var inBag = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(1, slot: 12) }, null, null, false);
        Program.Check(inCursor.Total == 0 && AIGoalCount.Progress("total", inCursor.Total, 0) < 1 && AIGoalCount.Progress("more", inCursor.Total, Math.Max(0, inCursor.Bag - 0)) < 1
            && inCursor.Material == 1 && inBag.Total == 1 && AIGoalCount.Progress("total", inBag.Total, 0) >= 1,
            "M2: craft 1 with the made item in the cursor is not complete (total or more); in the bag it is; material still counts the cursor");

        // goalcount-fix 2: the experience record's got uses the same bag — 1 made with a broken pick beside it is got 1, not 2
        var madeOne = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(1, slot: 3), B(1, broken: true, slot: 4) }, null, null, false);
        Program.Check(AIGoalCount.RunGot(madeOne, 0) == 1 && AIGoalCount.RunGot(madeOne, 3) == 0 && AIGoalCount.RunGot(null, 0) == -1,
            "fix 2: a goal run's got counts the counted bag (the broken pick is not made; never below 0; no facts = -1)");
        string expSrc = Src("AIExperience.cs");
        string ending = Between(expSrc, "public static void GoalEnding(AIGoal g, GoalEnd end,", "private static (int miss, int st) CraftState(");
        Program.Check(ending.Contains("AIGoalCountSources.Have(s.server, s.player, g.item, default, false)") && ending.Contains("got = AIGoalCount.RunGot(have, start);") && !ending.Contains("InventoryCounts"),
            "fix 2: GoalEnding counts got by AIGoalCount.Have.Bag (no broken, worn or cursor), not InventoryCounts");

        // ---- 2단계 rules, defined now (S3)
        var chests = new List<AIGoalCount.ChestCount>
        {
            new AIGoalCount.ChestCount { Tile = "3,3", Amount = 20, Opened = true, ReadAgo = 300 },          // memory of an opened chest
            new AIGoalCount.ChestCount { Tile = "4,4", Amount = 5, Live = true },                            // a near chest never opened, read live
            new AIGoalCount.ChestCount { Tile = "5,5", Amount = 20, Opened = true, ReadAgo = 60 },           // memory says 20 …
            new AIGoalCount.ChestCount { Tile = "5,5", Amount = 0, Live = true },                            // … live says 0: live wins
            new AIGoalCount.ChestCount { Tile = "6,6", Amount = 7 },                                         // memory of a chest never opened: not counted
            new AIGoalCount.ChestCount { Tile = "7,7", Amount = 2, Opened = true, Durable = true },          // a tool in memory: live reads only
            new AIGoalCount.ChestCount { Tile = "3,3", Amount = 20, Opened = true, ReadAgo = 300 },          // the same chest twice
        };
        var on = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(10) }, chests, null, true);
        var off = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(10) }, chests, null, false);
        Program.Check(on.Chests == 25 && on.Total == 35 && on.ByChest.Count == 2 && on.ByChest[0].Amount == 20 && off.Total == 10 && off.Chests == 25,
            $"S3: one count per tile, live beats memory, unopened memory and durable memory not counted; switch on 35, off the bag 10 ({on.Total}/{off.Total})");

        // ---- NeedToAdd / progress (S1, S1b, S2 total part, S4)
        Program.Check(AIGoalCount.NeedToAdd("total", 20, 15, 0) == 5 && AIGoalCount.NeedToAdd("more", 20, 15, 0) == 20, "S1/S1b: dirt 15 in the bag, gather 20: total needs 5, more 20");
        int[] starts = { 3, 23, 27, 50, 64, 86, 91 };
        bool doneAt27 = false; foreach (int s in starts) if (s >= 25) { doneAt27 = AIGoalCount.NeedToAdd("total", 25, s, 0) == 0; break; }
        Program.Check(doneAt27 && AIGoalCount.NeedToAdd("total", 25, 23, 0) == 2 && AIGoalCount.NeedToAdd("more", 25, 91, 0) == 25,
            "S2: play 2's set-agains (3·23·27·50·64·86·91): total ends at the first bag of 25 (2 more after 23); more counts from 0 every time (the code never carries)");
        Program.Check(AIGoalCount.NeedToAdd("total", 25, 0, 24) == 25 && AIGoalCount.Progress("total", 0, 24) == 0,
            "S4: total 25, the bag went from 24 to 0 at a down: not ended, have 0");

        // ---- the report's step (5-1) and the work record (S14)
        string tj = AIGoalCount.StepJson("total", 25, Bag(27), 17, 27);
        string mj = AIGoalCount.StepJson("more", 25, Bag(81), 17, 81);
        Program.Check(tj == "{\"count_is\":\"total\",\"count\":25,\"have\":27,\"left\":0,\"close\":false}", "step JSON total: have, no acquired: " + tj);
        Program.Check(mj == "{\"count_is\":\"more\",\"count\":25,\"acquired\":17,\"bag\":81,\"left\":8,\"close\":false}", "step JSON more: acquired and the bag: " + mj);
        var brokenPick = AIGoalCount.Have(new List<AIGoalCount.BagItem> { B(1, broken: true) }, null, null, false);
        Program.Check(AIGoalCount.StepJson("total", 1, brokenPick, 0, 0).Contains("\"broken\":1,\"left\":1"), "step JSON: broken ones of the item as a fact (not counted)");
        string wt = AIGoalCount.WorkText("total", 25, 20, 3), wm = AIGoalCount.WorkText("more", 25, 81, 17);
        Program.Check(wt == "합계 20/25(가방); 목표 부족 5" && wm == "더 얻은 수 17/25; 목표 부족 8"
            && Regex.Match(AIGoalCount.StepJson("total", 25, Bag(20), 3, 20), "\"left\":(\\d+)").Groups[1].Value == "5",
            "S14: the work record's shortfall is the step's left (total 5, more 8)");

        // ---- Ended / recent_ended (4-2, 4-3: S5, S13, S16, S18)
        var ended = new List<AIGoalCount.EndedRow>();
        for (int i = 0; i < 10; i++) AIGoalCount.Record(ended, Row("gather", "Wood", "completed", i));
        Program.Check(ended.Count == AIGoalCount.EndedMax && ended[0].At == 2, "Ended keeps the last 8");
        var r5 = new List<AIGoalCount.EndedRow> { Row("gather", "CopperOre", "replaced", 100, got: 20, by: "craft WoodMiningPick 1"), Row("gather", "CopperOre", "completed", 200, got: 5) };
        var rec5 = AIGoalCount.Recent(r5, 300);
        Program.Check(rec5.Count == 1 && rec5[0].End == "completed" && rec5[0].Got == 5,
            "S5: an old replaced row (got 20) + a later completed one: only the completed row shows (never an older row of the same item)");
        foreach (string end in new[] { "completed", "blocked", "cancelled", "replaced" })
        {
            var one = AIGoalCount.Recent(new List<AIGoalCount.EndedRow> { Row("gather", "Wood", end, 10) }, 20);
            Program.Check(one.Count == 1 && one[0].End == end, "S5: the end is shown as it is: " + end);
        }
        var r13 = new List<AIGoalCount.EndedRow> { Row("gather", "CopperOre", "replaced", 10, got: 4, by: "gather CopperOre 25") };
        string j13 = AIGoalCount.RecentJson(r13, 40, 40, (d, it) => 30, Esc);
        Program.Check(j13 == "[{\"do\":\"gather\",\"item\":\"CopperOre\",\"count\":25,\"count_is\":\"more\",\"end\":\"replaced\",\"by\":\"gather CopperOre 25\",\"got\":4,\"have_then\":0,\"have_now\":30,\"ago_s\":30,\"orders\":[]}]",
            "S13/S18: recent_ended keys and order as in 4-3: " + j13);
        var r16 = new List<AIGoalCount.EndedRow> { Row("gather", "CopperOre", "replaced", 0, got: 20, haveThen: 20) };
        Program.Check(AIGoalCount.RecentJson(r16, 5, 5, (d, it) => 2, Esc).Contains("\"have_then\":20,\"have_now\":2"), "S16: a smelt that used the ore shows as have_then 20 > have_now 2");
        var r18 = new List<AIGoalCount.EndedRow>
        {
            Row("gather", "Stone", "completed", 0),                       // older than 30 min at now 2000
            Row("gather", "Wood", "completed", 1000), Row("smelt", "CopperBar", "completed", 1100),
            Row("craft", "WoodHelm", "completed", 1200), Row("gather", "TinOre", "replaced", 1300),
            Row("gather", "CopperOre", "replaced", 1400), Row("craft", "Torch", "completed", 1500),
            Row("gather", "Wood", "replaced", 1600),
        };
        var rec18 = AIGoalCount.Recent(r18, 2000);
        Program.Check(rec18.Count == 4 && rec18[0].Item == "Wood" && rec18[0].End == "replaced" && rec18[1].Item == "Torch" && rec18[2].Item == "CopperOre" && rec18[3].Item == "TinOre"
            && !rec18.Exists(x => x.Do == "smelt" || x.Item == "Stone"),
            "S18: gather / craft only, one per do+item (the newest), newest first, at most 4, within 30 minutes");
        Program.Check(AIGoalCount.Recent(new List<AIGoalCount.EndedRow> { Row("gather", "Wood", "completed", 0) }, 1801).Count == 0, "S18: a row older than 30 minutes is not shown");
        // 검수 1 S4: got / have_then not known (the world was not found at the end) are null, not a false 0
        var unknown = new List<AIGoalCount.EndedRow> { Row("gather", "Wood", "cancelled", 10, got: -1, haveThen: -1) };
        Program.Check(AIGoalCount.RecentJson(unknown, 20, 20, (d, it) => 3, Esc).Contains("\"got\":null,\"have_then\":null,\"have_now\":3") && AIGoalCount.PrevNote(unknown, "gather", "Wood", 20).Contains("got ?"),
            "S4: unknown got / have_then are null in recent_ended (? in the log)");
        Program.Check(AIGoalCount.PrevNote(r5, "gather", "CopperOre", 210) == " prev=(completed, got 5, 10s)" && AIGoalCount.PrevNote(r5, "craft", "CopperOre", 210) == "", "GOAL set log: the newest row of the same do+item");

        // ---- wiring in the Unity sources (read as text)
        string goals = Src("AIGoals.cs"), planner = Src("AIPlanner.cs"), report = Src("AIPlanReport.cs"), exped = Src("AIExpedition.cs");
        // S5b: ClearGoal is the one place for every end but an overwrite; EndGoal clears first and records nothing itself
        string clear = Between(goals, "public static void ClearGoal(GoalEnd e)", "public static void HandleGoalCommand(");
        Program.Check(Count(clear, "RecordEnded(") == 2 && clear.Contains("e.Outcome") && clear.IndexOf("RecordEnded(") < clear.IndexOf("Goal = new AIGoal();"),
            "S5b: ClearGoal records the end with e.Outcome before the goal is cleared");
        string endGoal = Between(goals, "public static void EndGoal(", "public enum EndOrder");
        Program.Check(endGoal.Contains("ClearGoal(r.ToGoalEnd());") && !endGoal.Contains("RecordEnded"), "S5b: EndGoal records nothing itself (one row per completion)");
        // S13: an overwrite (the same key too) is recorded as replaced between the ledger flush and the goal change
        string setGoal = Between(goals, "public static void SetGoal(World server, Entity player, GoalKind kind, ObjectID item, string itemName, int count, string source, string where, int keep, int slot", "// The /ai goal confirmation line");
        int flush = setGoal.IndexOf("AIExpedition.Observe(server, player);"), rep = setGoal.IndexOf("RecordEnded(server, player, Goal, \"replaced\", g.Text, now, replaceEndSeq, replaceEndSeq)"), set = setGoal.IndexOf("Goal = g;");
        Program.Check(flush >= 0 && rep > flush && set > rep, "S13: SetGoal records replaced after AIExpedition.Observe and before Goal = g");
        Program.Check(setGoal.Contains("g.countIs = AIGoalCount.Resolve(countIs, GoalSource.IsHost(source));") && setGoal.Contains("g.hostOrders = "),
            "SetGoal resolves count_is by who set it and takes the host orders then (R2)");
        // S12: the step's CountIs reaches SetGoal on both start paths and survives BindPlanLimits
        var plannerRoot = RoslynRules.Parse("AIPlanner.cs");
        var setGoalFrom = RoslynRules.FindMethod(plannerRoot, "SetGoalFrom", "AIPlanner");
        Program.Check(RoslynRules.HasCallWithArg(RoslynRules.FindMethod(plannerRoot, "StartNextStep", "AIPlanner"), "SetGoalFrom", 2, "st")
            && RoslynRules.HasCallWithArg(RoslynRules.FindMethod(plannerRoot, "Apply", "AIPlanner"), "SetGoalFrom", 2, "steps[0]")
            && setGoalFrom.ParameterList.Parameters.Count == 5 && setGoalFrom.ParameterList.Parameters[2].Type.ToString() == "PlanStep"
            && RoslynRules.HasCallWithArg(setGoalFrom, "AIGoals.SetGoal", 14, "st.CountIs") && planner.Contains("{ CountIs = an?.GoalCountIs,"),
            "S12: both start paths hand SetGoalFrom the whole step and it passes the step's CountIs to SetGoal; the one-goal answer carries its count_is");
        Program.Check(!Regex.IsMatch(exped, @"steps\[i\]\s*=\s*new PlanStep") && exped.Contains("step.MaxOrder=owner.Id;"),
            "S12: BindPlanLimits changes MaxOrder in place (no new PlanStep that would lose CountIs)");
        // S17: the host words (multi-word item spans followed by [N] [합계|total])
        Program.Check(goals.Contains("AIHostItemNames.TryParseCountAndMode(parts, argStart, out n, out string gatherCountIs")
            && goals.Contains("AIHostItemNames.TryParseCountAndMode(parts, argStart, out n, out string craftCountIs")
            && goals.Contains("countIs: gatherCountIs") && goals.Contains("countIs: craftCountIs"),
            "S17: /ai goal <item...> [N] [합계] and 만들기 <item...> [N] [합계] resolve count_is via TryParseCountAndMode");
        string fz = Src("Core/AIReportFourZone.cs");
        Program.Check(report.Contains("AIReportFourZone.Render(input)") && fz.Contains("AIGoalCount.StepJson(g.CountIs") && fz.Contains("AIGoalCount.Recent(prevEnded, nowT)") && fz.Contains("RenderRecentEndedRowJson("),
            "the 4-zone report carries state.work.step (StepJson) and recent.ended");
        Program.Check(exped.Contains("AIGoalCount.WorkText(Goal.countIs"), "S14: the expedition work record uses the same count as the step");
        // 검수 1 S6: the completion compares the progress (total: the bag total, more: the gain), and the craft / prep needs use NeedToAdd
        string refresh = Between(goals, "private static string RefreshCompletion(", "public static bool CheckAfterBuild(");
        Program.Check(refresh.Contains("StepProgress(server, player, out var have, out long received, out int count, out long progress);") && refresh.Contains("if (progress >= Goal.count)") && !refresh.Contains("if (received >= Goal.count)"),
            "S6: RefreshCompletion completes on progress (count_is), not on the gain alone");
        string sources = Src("AIGoalCountSources.cs"), craft = Src("AICraft.cs"), prep = Src("AIBrain.Prep.cs");
        Program.Check(craft.Contains("int mainRemaining = AIGoalCount.NeedToAdd(goal.countIs, goal.count,") && prep.Contains("AIGoalCount.NeedToAdd(Goal.countIs, Goal.count,"),
            "S6: the craft request and the preparation target use NeedToAdd by the step's count_is");
        // M2 world side: the collector marks the cursor slot (CraftingCD.outputSlotIndex), so Have leaves it out of the completion
        Program.Check(sources.Contains("CraftingCD>(player).outputSlotIndex") && sources.Contains("Cursor = x.slot == cursor"),
            "M2: AIGoalCountSources marks the cursor slot for Have");
        // S7: the completion count skips the craft-chest query
        Program.Check(goals.Contains("have = AIGoalCountSources.Have(server, player, g.item, default, false);") && sources.Contains("if (material && server != null"),
            "S7: the completion count does not query the craft chests (material false)");
        // S5: the host orders are taken after OnHostGoal (the new host order made, the one before stopped)
        int onHost = setGoal.IndexOf("AIPlanner.OnHostGoal(server, player, g);"), orders = setGoal.IndexOf("g.hostOrders = AIPlanner.Cur.Orders.Carried(source)");
        Program.Check(onHost >= 0 && orders > onHost && Count(setGoal, "g.hostOrders =") == 1, "S5: hostOrders is taken after OnHostGoal");
        Program.Check(Src("AIBrain.cs").Contains("AIGoals.ResetEnded();"), "S10: a world entry clears the ended rows");
        // 검수 1 M1·S1: the brief says what the code does (a left-out count_is is total; a lower count ends the step)
        string brief = File.ReadAllText(Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
        Program.Check(brief.Contains("count_is를 빼면 total로 센다") && !brief.Contains("다시 걸지 않는다") && !brief.Contains("작게는 못 하고") && !brief.Contains("호스트 목표는 more라서"),
            "M1/S1: brief: a left-out count_is is total; no 'do not set again' rule; a lower step.count is not refused");
    }

    static string Between(string s, string from, string to)
    {
        int a = s.IndexOf(from); if (a < 0) return "";
        int b = s.IndexOf(to, a + from.Length); return b < 0 ? s.Substring(a) : s.Substring(a, b - a);
    }
    static int Count(string s, string what) { int n = 0, i = 0; while ((i = s.IndexOf(what, i)) >= 0) { n++; i += what.Length; } return n; }
}
