// Leaving a base can only insert an owed deposit.
using System.Collections.Generic;

public static class ShareLeaveTests
{
    static PlanStep S(string d, string item, int n = 0, string where = null, string mode = null) => new PlanStep(d, item, n, where, mode: mode);
    static readonly float R = AIShareRules.TidyRadius;

    public static void Run()
    {
        foreach (int distance in new[] { 25, 700 })
        {
            var leave = S("goto", null, where: $"tile:{distance},0");
            var seen = new HashSet<PlanStep>();
            Program.Check(AIPlanShare.LeavesBase(leave, 0, 0, R)
                && AIPlanShare.BeforeStep(leave, null, false, seen)
                && !AIPlanShare.BeforeStep(leave, null, false, seen)
                && !AIPlanShare.BeforeStep(leave, null, true, new HashSet<PlanStep>()),
                $"SHL departure {distance}: only one check and none in a host plan");
        }

        var planner = RoslynRules.Parse("AIPlanner.Share.cs");
        var before = RoslynRules.FindMethod(planner, "ShareBeforeStep", "AIPlanner");
        Program.Check(RoslynRules.HasCall(before, "AIPlanShare.LeavesBase")
            && RoslynRules.HasCall(before, "AIShare.DepositSteps")
            && !RoslynRules.HasCall(before, "ShareLeave") && !RoslynRules.HasCall(before, "BlockRefill")
            && !RoslynRules.HasCall(before, "AIShare.TidySteps") && !RoslynRules.HasMemberAccess(before, "AIPlanShare.Tidy"),
            "SHL departure preserves the owed deposit without estimating trip length or handling personal stock");
        Program.Check(PlannerStartScene.Run("next", "chest", first: true) == "advance share-first defer-store chest-store"
            && PlannerStartScene.Run("moved", "chest", first: true) == "share-first defer-store chest-store",
            "SHL wiring: StartNextStep and the K1 moved step still pass whether the step is done first (the once-per-step set only)");
    }
}
