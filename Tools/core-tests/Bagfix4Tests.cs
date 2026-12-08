// BF4 — 가방상자 실기 3판 (bagfix3 11e30587, 2026-11-11, work/2026-11/2026-11-10-가방상자-실기2/analysis-3.md): the Unity-free
// rules and the wiring of the fixes. The menus themselves run in Tools/inventory-menu-tests (Bagfix4*) and the life page in
// Tools/life-craft-tests (Bagfix4LifeChecks).
using System;
using System.IO;

public static class Bagfix4Tests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    public static void Run()
    {
        Where5();
        Prep7();
        Prep7Combat();
        Bagfix4WordTests.Run();
        Bagfix4Review2Tests.Run();
    }

    // 결함 7 (walled: 242 builds in 2 minutes inside the bag menu, each a full preparation — 9.2 plans, 5.2 unsliced, 242/242
    // over 40 ms): while the bag menu is open the build reuses the last preparation of the same goal (the tree-only rule drops
    // everything it makes), and a build that reused it but ends with the menu closed is made again in full. The rule is read
    // by reflection so this check fails (not just does not compile) before the fix.
    static void Prep7()
    {
        var rule = Type.GetType("MenuPrep");
        Func<bool, bool, bool, bool> reuse = rule == null ? (Func<bool, bool, bool, bool>)null : (a, p, same) => (bool)rule.GetMethod("Reuse").Invoke(null, rule.GetMethod("Reuse").GetParameters().Length == 4 ? new object[] { a, p, same, false } : new object[] { a, p, same });
        Func<bool, bool, bool> again = rule == null ? (Func<bool, bool, bool>)null : (r, a) => (bool)rule.GetMethod("RebuildAfter").Invoke(null, new object[] { r, a });
        Program.Check(reuse != null && reuse(true, false, true) && !reuse(false, false, true) && !reuse(true, true, true) && !reuse(true, false, false),
            "BF4 7a. the preparation is reused only while the bag menu is open, for a decision build (no prefetch), after a full preparation of the same goal");
        Program.Check(again != null && again(true, false) && !again(true, true) && !again(false, false),
            "BF4 7b. a build that reused the preparation and ends with the menu closed is built again in full (no stale preparation behind a closed menu)");
        string cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(cand.Contains("else if (menuReuse) { wanted = new List<ObjectID>(S._wantedNow); lCraft = new List<AICandidate>(); }")
            && cand.Contains("if (AIEdge.PlanActive && !combatPrep) if (!menuReuse) { try { AddEdge(AIEdge.Candidates(") && cand.Contains("if (AIEdge.PlanActive && !combatPrep) if (!menuReuse) { try { AddEdge(AIEdge.GuardCandidates(")
            && loop.Contains("bool reusePrep = MenuPrep.Reuse(AIInventoryMenu.Active, prefetch, S._prepGoalRev == AIGoals.GoalRevision, AICombatMode.SkipNonCombatPrep(AICombatChoices.On, prefetch));")
            && loop.Contains("if (!reusePrep) AIBase.BeginNeeds();")
            && loop.Contains("if (MenuPrep.RebuildAfter(b.PrepReused, AIInventoryMenu.Active))"),
            "BF4 7c. wiring: the bag-menu build skips WantedItems / goal features / edge (keeps the last wanted items and chest needs) and builds again when the menu closed meanwhile");
    }
    // 검수 2 작은 것 6: a combat build (the non-combat preparation skipped) never reuses the menu preparation, so its chest needs start
    // empty as before (BeginNeeds)
    static void Prep7Combat()
    {
        var m = Type.GetType("MenuPrep")?.GetMethod("Reuse");
        bool ok = m != null && m.GetParameters().Length == 4 && (bool)m.Invoke(null, new object[] { true, false, true, false }) && !(bool)m.Invoke(null, new object[] { true, false, true, true });
        Program.Check(ok, "BF4 7d (검수 2 작은 것 6). the reuse rule sees the combat build: a combat build in the bag menu prepares as the combat build does (needs start empty)");
    }
    // 결함 5: chest:<ID>@x,y (places) and chest:x,y (chest ids) are one where
    static void Where5()
    {
        Program.Check(AIInventoryRules.ChestWhere("chest:CopperChest@-32,-1") == "chest:-32,-1" && AIInventoryRules.ChestWhere("chest:InventoryChest@4,-12") == "chest:4,-12"
            && AIInventoryRules.ChestWhere("chest:-32,-1") == "chest:-32,-1" && AIInventoryRules.ChestWhere(null) == null && AIInventoryRules.ChestWhere("base:area:0,0,8") == "base:area:0,0,8",
            "BF4 5a. chest:<ID>@x,y is chest:x,y; other wheres are unchanged");
        string goals = Src("AIGoals.cs"), inv = Src("AIInventory.cs");
        Program.Check(goals.Contains("g.where = (kind == GoalKind.Store || kind == GoalKind.Take ? AIInventoryRules.ChestWhere(where) : where) ?? \"\";")
            && inv.Contains("if (kind == GoalKind.Store || kind == GoalKind.Take) where = AIInventoryRules.ChestWhere(where);"),
            "BF4 5b. wiring: a store / take goal's where is checked and kept in the chest:x,y form");
    }
}
public static class Bagfix4WordTests
{
    // 결함 8: the wear goal's words are the operation's words ('조작 착용·교체'), not '장착·교체'
    public static void Run()
    {
        string text = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIGoalText.cs"));
        Program.Check(text.Contains("g.kind == GoalKind.Equip ? \"착용·교체\"") && !text.Contains("장착·교체"), "BF4 8c. the wear goal says '착용·교체' as the bag menu's operation does");
    }
}
public static class Bagfix4Review2Tests
{
    // 검수 2 고칠 것 2: the kept entry stays kept for a bounded number of empty looks (the menu run is Tools/inventory-menu-tests Bagfix4KeptLoop)
    public static void Run()
    {
        Program.Check(MenuRepeatHold.KeptLoops > ListBrowseMemory.RepeatLimit && MenuRepeatHold.KeptLoops <= 3 * ListBrowseMemory.RepeatLimit,
            $"BF4 R2-2. a list kept on the goal's way stays kept for {MenuRepeatHold.KeptLoops} empty looks at most, then the repeat hold's own rule");
    }
}
