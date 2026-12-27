using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 기억 정비 (2026-11-12): the memory records the check found empty — what it was doing at a down (R1), the down's own
// moment (R3), the whole say (R5), the count of a run that did not end by itself (R2) and where things happened (R4).
// The pure parts are tested here; the parts bound to Unity are pinned by their source text (as FixRound3 R6a-e).
public static class MemRecTests
{
    public static void Run()
    {
        // R1: d.goal / d.doing
        Program.Check(AIDownCause.GoalAtDown(false, "") == "없음" && AIDownCause.GoalAtDown(false, "구리 광석 25개 모으기") == "없음"
            && AIDownCause.GoalAtDown(true, "") == "없음" && AIDownCause.GoalAtDown(true, "구리 광석(CopperOre) 25개 모으기") == "구리 광석(CopperOre) 25개 모으기",
            "MR1a. d.goal: the goal's text, '없음' without a real goal (실기 4판: the record said nothing and the character named an ended goal)");
        Program.Check(AIDownCause.DoingAtDown("없음", "'캐기'(mine:-32,32)") == "'캐기'(mine:-32,32)" && AIDownCause.DoingAtDown("TunnelSkill mine:3,49", "'캐기'(mine:3,49)") == "TunnelSkill mine:3,49"
            && AIDownCause.DoingAtDown("", "") == "없음" && AIDownCause.DoingAtDown(null, null) == "없음",
            "MR1b. d.doing: the running skill, else the last choice, else '없음'");
        // R3: the enemies in view at the down, nearest first, each once
        var seen = AIDownCause.SeenNearestFirst(new List<(string, float)> { ("SlimeBlob", 4.0f), ("Caveling", 1.2f), ("SlimeBlob", 2.5f), ("", 0.5f) });
        Program.Check(string.Join(",", seen) == "Caveling,SlimeBlob" && AIDownCause.SeenNearestFirst(null).Count == 0,
            "MR3a. the enemies at the down: nearest first, each kind once, no empty names");

        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string combat = File.ReadAllText(Path.Combine(scripts, "AICombat.cs")), exp = File.ReadAllText(Path.Combine(scripts, "AIExperience.cs")),
            planner = File.ReadAllText(Path.Combine(scripts, "AIPlanner.cs"));
        Program.Check(combat.Contains("Goal = AIDownCause.GoalAtDown(AIBrain.Goal != null && AIBrain.Goal.IsReal, AIBrain.Goal?.Text), Skill = cur,")
            && combat.Contains("Last = _choices.Count > 0 ? _choices[_choices.Count - 1] : \"\", Cond = condNow, SeenNow = seenNow")
            && combat.IndexOf("Goal = AIDownCause.GoalAtDown(", StringComparison.Ordinal) < combat.IndexOf("S._lastDown = info;", StringComparison.Ordinal),
            "MR1c. AIVitals.Down fills the goal, the skill, the last choice, the conditions and the enemies before it keeps the down");
        Program.Check(combat.Contains("try { condNow = AIExperience.Cond(server, player); }") && combat.Contains("seenNow = AIDownCause.SeenNearestFirst("),
            "MR3b. AIVitals.Down reads the conditions and the enemies at the down itself");
        Program.Check(exp.Contains("if (info?.SeenNow != null) enemies = new List<string>(info.SeenNow);")
            && exp.Contains("r.Down(enemies, cause, info?.Cond ?? Cond(server, player), info?.By,")
            && exp.Contains("info?.Goal, info != null ? AIDownCause.DoingAtDown(info.Skill, info.Last) : null, info?.Last, PeopleNear(server, player));"),
            "MR3c. AIExperience.OnDown writes the down's own enemies and conditions (its own reading only when AIVitals had none) and R1's goal/doing/last");
        // R5: the whole say
        Program.Check(planner.Contains("AIExperience.ChatSaid(say, _reqTrigger, S._ansAbout);") && !planner.Contains("AIExperience.ChatSaid(t, ")
            && exp.Contains("\\\"role\\\":\\\"me\\\",\\\"host\\\":{ExpJson.S(host)},\\\"text\\\":{ExpJson.S(ExpRun.Cap(text))},"),
            "MR5a. the memory gets the whole say (it got the chat window's 80 + '…'; up to the 2000 cap)");
        // R2·R4: every end gets the values the game side can read
        string smelt = File.ReadAllText(Path.Combine(scripts, "AISmelt.cs"));
        Program.Check(exp.Contains("started ? EndExtra(s, r, g, recordOrders: true, stopOrders: end.Orders) : new ExpEndExtra()")
            && exp.Contains("GoalEnding(g, result.ToGoalEnd(), started: false);") && exp.Contains("if (r.GoalEnd(g, why, end.Outcome, end.Cls, got, c, WorkArea(s), x, keepCauseOnComplete: end.KeepCauseOnComplete))"),
            "MR2a. a started goal's end (completed, blocked, cancelled) writes the end values, an unstarted step skips the observations");
        Program.Check(exp.Contains("bool splitWhere = chestPoint || g.kind == GoalKind.Follow;")
            && exp.Contains("bool otherRun = p != null && (KeyOf(p) != KeyOf(g) || splitWhere && (p.where ?? \"\") != (g.where ?? \"\"));")
            && exp.Contains("p != null && r.Open != null && otherRun ? EndExtra(s, r, p, recordOrders: true) : null,"),
            "MR2b. a goal replaced by another: the replaced run gets its count, took, moved and tile (it ended got -1)");
        Program.Check(exp.Contains("EndExtra(s, s.rec, AIGoals.Goal != null && AIGoals.Goal.IsReal ? AIGoals.Goal : null));"),
            "MR2c. a reset end keeps got -1 (검수 1-2: AIBrain.Reset clears the goal before AIPlanner.Reset, so nothing is read; the reset order is not moved)");
        Program.Check(exp.Contains("int start = ExpRun.RunStart(r.Open != null ? r.Open.start : -1, g.startCount);") && exp.Contains("x.got = AIGoalCount.RunGot(have, start);")
            && exp.Contains("var have = AIGoalCountSources.Have(s.server, s.player, g.item, default, false);")
            && exp.Contains("if (g.kind == GoalKind.Smelt) x.took = AISmelt.TookFor(g);") && smelt.Contains("internal static int TookFor(AIGoal g)"),
            "MR2d. got is counted as the step's completion counts (goalcount-fix 2) from the run's own start; smelt took from AISmelt's own progress");
        // 검수 1-3 (M2): the run's start, not the goal's — a goal set again with a later start count must not shrink got
        Program.Check(ExpRun.RunStart(3, 15) == 3 && ExpRun.RunStart(-1, 15) == 15 && ExpRun.RunStart(20, 15) == 15,
            "MR2e. got is measured from the run's own start (3 when the goal was set again at 15), else the goal's");
        // 검수 1-1: a smelt goal replaced by another smelt goal — the progress is already the new goal's: -1, not a wrong 0
        int iTook = smelt.IndexOf("internal static int TookFor(AIGoal g)", StringComparison.Ordinal);
        int iKey = smelt.IndexOf("if (S.progressKey != GoalKey(g)) return -1;", iTook < 0 ? 0 : iTook, StringComparison.Ordinal);
        int iProg = smelt.IndexOf("Progress(out _, out int received);", iTook < 0 ? 0 : iTook, StringComparison.Ordinal);
        Program.Check(iTook >= 0 && iKey > iTook && iProg > iKey,
            "MR2f. TookFor: a progress kept for another key (SetGoal ran OnGoalSet(new) first) gives -1 before Progress() could zero it");
        // 검수 1-4: one roomy ceiling for the upper LLM's words in memory
        string w2500 = new string('가', 2500);
        Program.Check(ExpRun.Cap("짧은 말") == "짧은 말" && ExpRun.Cap(null) == "" && ExpRun.Cap(new string('가', 2000)).Length == 2000
            && ExpRun.Cap(w2500) == new string('가', 2000) + "…(500자 생략)",
            "MR6a. the cap: up to 2000 characters as they are; past it the head and '…(N자 생략)'");
        Program.Check(exp.Contains("\\\"text\\\":{ExpJson.S(ExpRun.Cap(text))},")
            && exp.Contains("\\\"why\\\":{ExpJson.S(ExpRun.Cap(why))},\\\"say\\\":{ExpJson.S(ExpRun.Cap(say))},\\\"reason\\\":{ExpJson.S(ExpRun.Cap(reason))}"),
            "MR6b. chat me and plan_result say / why / reason go through the cap");
        Program.Check(exp.Contains("r.Event(\"back_up\", r.Open?.run, null, \"game\", $\"{{\\\"hp\\\":{hp}{Here()}}}\");")
            && exp.Contains("\\\"count\\\":{kv.Value}{Here()}}}\");") && exp.Contains("private static string Here() => Place(new List<string>());")
            && exp.Contains("spot: Here());"),
            "MR4a. back_up, item_first and a goal's start carry the tile and the people near (no new keys)");
        OrderSnapshots();
    }

    static void OrderSnapshots()
    {
        var x = new ExpEndExtra();
        var set = new[] { 9, 7, 9 };
        var before = new[] { 8, 7, 8 };
        var carried = new[] { 11 };
        x.SelectOrders(true, set, null, before, carried);
        set[0] = 10; before[1] = 12;
        Program.Check(x.ordersSet.SequenceEqual(new[] { 7, 9 }) && x.ordersEnd.SequenceEqual(new[] { 7, 8 }),
            "MR7a. setting and transfer snapshots are independent sorted copies, each id once");
        var empty = Array.Empty<int>();
        x.SelectOrders(true, empty, empty, before, carried);
        Program.Check(x.ordersSet.Length == 0 && x.ordersEnd.Length == 0, "MR7b. observed empty at set and before stop stays empty");
        x.SelectOrders(true, null, null, empty, carried);
        Program.Check(x.ordersSet == null && x.ordersEnd.Length == 0, "MR7c. empty before transfer wins over a later carried set");
        x.SelectOrders(true, new[] { 0, 7 }, null, null, carried);
        Program.Check(x.ordersSet == null && x.ordersEnd.SequenceEqual(carried), "MR7d. unknown set and known carried end are independent");
        x.SelectOrders(true, new[] { 7 }, new[] { 7, -1 }, before, carried);
        Program.Check(x.ordersSet.Single() == 7 && x.ordersEnd == null, "MR7e. a malformed stop list is unknown, with no fallback to later ids");
        x.SelectOrders(false, set, carried, before, carried);
        Program.Check(x.ordersSet == null && x.ordersEnd == null, "MR7f. a different goal or run leaves both snapshots unknown");

        ExpRun Read(string fields) => ExpRun.From(ExpJson.Parse("{\"run\":\"s.1\",\"key\":\"farm\"" + fields + "}") as Dictionary<string, object>);
        var sorted = Read(",\"orders_set\":[2147483647,7,7],\"orders_end\":[]");
        Program.Check(sorted.ToJson().Contains("\"orders_set\":[7,2147483647],\"orders_end\":[]") && !Read("").ToJson().Contains("\"orders_"),
            "MR7g. stored arrays are sorted and unique, [] survives, old omissions stay absent");
        foreach (string bad in new[] { "null", "7", "\"7\"", "[0]", "[7,-2]", "[7,2147483648]", "[7,1.5]", "[7,true]", "[7,\"8\"]", "[7,null]" })
        {
            var read = Read(",\"orders_set\":" + bad + ",\"orders_end\":[7]");
            Program.Check(read.ordersSet == null && !read.ToJson().Contains("\"orders_set\"") && read.ordersEnd.Single() == 7,
                "MR7h. reject the entire invalid array while keeping its valid counterpart " + bad);
        }
    }
}
