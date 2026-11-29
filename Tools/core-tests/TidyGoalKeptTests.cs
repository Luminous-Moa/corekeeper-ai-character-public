// 기지 선택 실기 결함 1·2 (2026-11-26, 2026-11-26-기지선택-실기 live-result.md 9절 · diag-tidy.md; 사용자 결정 안 A "다음 목표·계획까지"):
// a host goal (not a plan's step) that ended well keeps what it left in the bag from the idle tidy (T3 · ⑥) until the next goal or plan.
// 결함 1 — 'take GoldOre 3 where=base:main' done, then put back at once; 결함 2 — 'store Wood 10' done, then the other 20 put in.
using System.Collections.Generic;

public static class TidyGoalKeptTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "TIDYGK " + what);
    static string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));
    // the T3 / ⑥ rows for a bag: kept as TidyIdleRows reads them (the stopped plan's takes, none here, merged with the goal's)
    static string Rows(AITidyGoalKept k, params (string item, int bag)[] bag)
    {
        var needs = new TidyBagNeeds(new List<PlanStep>(), null, AIShareRules.MergeTaken(null, k.Kept));
        var items = new List<TidyItem>();
        foreach (var b in bag) items.Add(needs.Row(b.item, ShareKind.Material, b.bag, 0, out _));
        return Txt(AIShareRules.TidyPlan(items, null, AIShareRules.TidyAt.Idle));
    }

    public static void Run()
    {
        var done = new GoalEnd(ExpRun.ProgramCompletedWhy, "completed");
        var chosen = new GoalEnd(ExpRun.ChosenCompletedWhy, "completed");
        var blocked = new GoalEnd("실행기 막힘: 넣을 상자 없음", "blocked");
        var stop = new GoalEnd(ExpRun.UpperStopWhy, "completed");
        Check(AITidyGoalKept.EndedWell(done) && AITidyGoalKept.EndedWell(chosen) && !AITidyGoalKept.EndedWell(blocked) && !AITidyGoalKept.EndedWell(stop)
            && !AITidyGoalKept.EndedWell(new GoalEnd("/ai goal 없음", "cancelled")),
            "1. ended well = completed by the observed condition or the action model's choice; blocked / cancelled / an upper-LLM step.stop are not");

        // 결함 1 (P4a): take GoldOre 3 done, bag 3 → kept 3, the tidy puts nothing (before: GoldOre 3 put back)
        var k = new AITidyGoalKept();
        string before = Rows(k, ("GoldOre", 3));
        k.Ended(GoalKind.Take, "GoldOre", 3, -1, true, false, 3);
        Check(k.Kept.Count == 1 && k.Kept["GoldOre"] == 3 && Rows(k, ("GoldOre", 3)) == "" && before == "GoldOre:3/keep0",
            $"2. take GoldOre 3 done: kept 3, no tidy row (before the fix: {before})");
        // more of it in the bag than was taken (5): the 2 extra are tidied as before; an item the goal did not touch (Wood) too
        Check(Rows(k, ("GoldOre", 5), ("Wood", 7)) == "GoldOre:2/keep3,Wood:7/keep0", $"3. bag GoldOre 5 + Wood 7: GoldOre 2 and Wood 7 put, GoldOre 3 kept ({Rows(k, ("GoldOre", 5), ("Wood", 7))})");

        // 결함 2 (P2): store Wood 10 done, 20 left in the bag → kept 20
        var s = new AITidyGoalKept();
        s.Ended(GoalKind.Store, "Wood", 10, -1, true, false, 20);
        Check(s.Kept["Wood"] == 20 && Rows(s, ("Wood", 20)) == "", $"4. store Wood 10 done, bag 20: kept 20, no tidy row ({Rows(s, ("Wood", 20))})");
        // a store with a keep and no count keeps what it left; a store of everything keeps nothing (whatever stayed was not meant to)
        Check(AITidyGoalKept.Count(GoalKind.Store, 0, 5, true, false, 5) == 5 && AITidyGoalKept.Count(GoalKind.Store, 0, -1, true, false, 4) == 0,
            "5. store keep 5 → 5 kept; store all (no count, no keep) → nothing kept");

        // the next goal or plan ends it: the tidy is as before again
        s.Release();
        Check(s.Kept.Count == 0 && Rows(s, ("Wood", 20)) == "Wood:20/keep0", $"6. a new goal / plan set: nothing kept, Wood 20 tidied as before ({Rows(s, ("Wood", 20))})");

        // nothing kept: a blocked goal, a plan's own step (its records keep it: PlanTaken · T1Kept), another kind, an empty bag, no item
        var n = new AITidyGoalKept();
        n.Ended(GoalKind.Store, "TinOre", 5, -1, AITidyGoalKept.EndedWell(blocked), false, 5);
        n.Ended(GoalKind.Take, "IronOre", 2, -1, true, true, 2);
        n.Ended(GoalKind.Gather, "Wood", 10, -1, true, false, 10);
        n.Ended(GoalKind.Take, "CopperOre", 3, -1, true, false, 0);
        n.Ended(GoalKind.Take, "", 3, -1, true, false, 3);
        Check(n.Kept.Count == 0, "7. blocked store, a plan's take, a gather, an empty bag, no item: nothing kept");
        // a take of no count keeps the bag count; a take count above the bag keeps the bag; two goals keep the larger per item
        var m = new AITidyGoalKept();
        m.Ended(GoalKind.Take, "Fiber", 0, -1, true, false, 6);
        m.Ended(GoalKind.Take, "Slime", 5, -1, true, false, 2);
        m.Ended(GoalKind.Take, "Fiber", 2, -1, true, false, 8);
        Check(m.Kept["Fiber"] == 6 && m.Kept["Slime"] == 2, "8. take no count → bag 6; take 5 with bag 2 → 2; Fiber again 2 → the larger 6 stays");

        // the wiring: the goal's end before it is cleared, T3 and ⑥ both read the record, a new goal and a new plan end it
        string goals = BagTidyTests.Src("AIGoals.cs"), bag = BagTidyTests.Src("AIShare.BagTidy.cs");
        int clear = goals.IndexOf("public static void ClearGoal("), hook = goals.IndexOf("AIShare.TidyGoalEnded(", clear), reset = goals.IndexOf("Goal = new AIGoal();", clear);
        int set = goals.IndexOf("Goal = g;"), rel = goals.IndexOf("if (g.IsReal) AIShare.TidyGoalKeptRelease(\"goal\");", set), after = goals.IndexOf("S.Completion = S.Blocked", set);
        Check(clear > 0 && hook > clear && hook < reset && goals.Contains("AIPlanner.Cur.Plan.Owns(Goal.source)") && set > 0 && rel > set && rel < after
            && bag.Contains("var taken = AIShareRules.MergeTaken(wait ? null : r.T3Taken, r.GoalKept.Kept);")
            && bag.Contains("Bag.LastPlanSource = source ?? \"\"; TidyGoalKeptRelease(\"plan\");"),
            "9. wiring: ClearGoal records before the goal is cleared (a plan's step told apart), T3 and ⑥ merge the record, SetGoal and TidyPlanSet release it");
    }
}
