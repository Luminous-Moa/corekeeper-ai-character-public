// LR9: the goal-path rules kept from the 2026-11-09 live-run fixes (N3, F1).
using System.Collections.Generic;
using System.IO;

public static class ListRepeatTests
{
    public static void Run()
    {
        N3GoalPath();
        N3Wiring();
        F1GoalWay();
    }

    // N3 (재실기 #507/#508): which life selections fit the goal "기지 상자에 CopperBar 보관" (Store, item CopperBar)
    static void N3GoalPath()
    {
        bool Fits(string branch, string mode) => LifeGoalPath.Fits(new LifeSelection { Branch = branch, Mode = mode }, "inventory", "store", "CopperBar", null, -1);
        Program.Check(Fits("inventory", "") && !Fits("cook", "") && !Fits("craft", ""),
            "N3 (#507): only the 보관/꺼내기 branch fits the store goal");
        Program.Check(Fits("inventory", "store") && !Fits("inventory", "take"), "N3 (#508): under 보관/꺼내기 'mode:store' fits, 'mode:take' does not");
        Program.Check(!LifeGoalPath.Fits(null, "inventory", "store", "CopperBar", null, -1), "N3: no selection fits nothing (no fact)");
        Program.Check(LifeGoalPath.Selector("CopperBar#v0", "CopperBar") && LifeGoalPath.Selector("", "CopperBar") && !LifeGoalPath.Selector("TinBar", "CopperBar"),
            "N3: the selector rule is the one AILife.Matches uses (variation suffix aside, empty = unspecified)");
    }

    // the build goes from the choice surface straight to the goal refinement (no held list entries)
    static void N3Wiring()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string loop = Repo.Read(Path.Combine(scripts, "AIBrain.Loop.Build.cs")).Replace("\r\n", "\n");
        int surface = loop.IndexOf("        candidates = InventoryChoiceSurface(server, player, o, candidates);\n"),
            refine = loop.IndexOf("        candidates = RefineForGoal(server, player, candidates);");
        Program.Check(surface > 0 && refine > surface
            && !loop.Contains("ListOpenHolds") && !loop.Contains("ListBrowseMemory") && !loop.Contains("heldOpen")
            && !loop.Contains("AIExpedition.GoalWayInList") && !loop.Contains("AIExpedition.GoalLookedAndLeft"),
            "F1: the choice surface goes to the goal refinement with no list hold");
    }

    // F1 (독립 검수 2026-11-09): the visible goal targets left off the direct surface count for the goal (the refinement's set)
    static void F1GoalWay()
    {
        var g = new FieldGoal { kind = GoalKind.Craft, item = "CopperBar" }; g.wanted.Add("CopperOre");
        g.hiddenVisible.Add("WallDirtBlock");
        Program.Check(AIFieldChoices.HiddenGoal(g).Count == 0, "F1: observed dirt walls are no way to a CopperBar craft");
        g.hiddenVisible.Add("CopperOre");
        Program.Check(AIFieldChoices.HiddenGoal(g).Count == 1, "F1: an observed CopperOre is the craft's way (missing material)");
    }
}
