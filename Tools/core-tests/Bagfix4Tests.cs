// BF4 — 가방상자 실기 3판 (bagfix3 11e30587, 2026-11-11, work/2026-11/2026-11-10-가방상자-실기2/analysis-3.md): the Unity-free
// rules and the wiring of the fixes. The direct inventory rows run in Tools/inventory-menu-tests (DirectRowCases) and the life page in
// Tools/life-craft-tests (Bagfix4LifeChecks).
using System;
using System.IO;
using System.Text.RegularExpressions;

public static class Bagfix4Tests
{
    static string Src(string name) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));
    public static void Run()
    {
        Where5();
        Prep7();
        Bagfix4WordTests.Run();
    }

    // 결함 7: every decision build runs the goal's full preparation (wanted items, goal features, the base edge's guard rows) with
    // this build's chest needs started empty; no build reuses an earlier preparation.
    static void Prep7()
    {
        string cand = Src("AIBrain.Candidates.cs"), loop = Src("AIBrain.Loop.cs");
        Program.Check(cand.Contains("wanted = WantedItems(server, player, out lCraft);")
            && Regex.IsMatch(cand, @"AIGoalFeatures\.AddCandidates\(server, player, o, curKey, lCraft,[^\r\n]+\);")
            && !cand.Contains("PrepReused") && !cand.Contains("ReusePrep")
            && Regex.Matches(cand, @"AddEdge\(AIEdge\.Candidates\(").Count == 0
            && Regex.Matches(cand, @"AddEdge\(AIEdge\.GuardCandidates\(").Count == 1
            && cand.Contains("if (AIEdge.PlanActive) { try { AddEdge(AIEdge.GuardCandidates(")
            && loop.Contains("        AIBase.BeginNeeds();   // this build's chest needs start empty")
            && loop.Contains("new CandBuild(server, player, o, breachCall);")
            && !loop.Contains("MenuPrep") && !loop.Contains("_prepGoalRev"),
            "BF4 7. wiring: every build prepares the goal in full (WantedItems, goal features, the guard rows once) and starts its chest needs empty");
    }
    // 결함 5: chest:<ID>@x,y (places) and chest:x,y (chest ids) are one where
    static void Where5()
    {
        Program.Check(AIInventoryRules.ChestWhere("chest:CopperChest@-32,-1") == "chest:-32,-1" && AIInventoryRules.ChestWhere("chest:InventoryChest@4,-12") == "chest:4,-12"
            && AIInventoryRules.ChestWhere("chest:-32,-1") == "chest:-32,-1"
            && AIInventoryRules.ChestWhere("chest:+042,010") == "chest:42,10"
            && AIInventoryRules.ChestWhere("chest:042,-003") == "chest:42,-3"
            && AIInventoryRules.ChestWhere("chest:InventoryChest@+042,010") == "chest:42,10"
            && AIInventoryRules.ChestWhere("chest:foo") == "chest:foo"
            && AIInventoryRules.ChestWhere("chest:42,10,1") == "chest:42,10,1"
            && AIInventoryRules.ChestWhere("chest: 42,10") == "chest: 42,10"
            && AIInventoryRules.ChestWhere(null) == null && AIInventoryRules.ChestWhere("base:area:0,0,8") == "base:area:0,0,8",
            "BF4 5a. chest:<ID>@x,y and non-canonical chest:x,y normalize to chest:x,y; other wheres are unchanged");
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
        string text = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIGoalText.cs"));
        Program.Check(text.Contains("g.kind == GoalKind.Equip ? \"착용·교체\"") && !text.Contains("장착·교체"), "BF4 8c. the wear goal says '착용·교체'");
    }
}
