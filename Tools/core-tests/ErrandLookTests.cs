// Structured unseen-terrain chest errand handoff tests replacing legacy AIErrandLook.
using System;
using System.Collections.Generic;
using System.IO;

public static class ErrandLookTests
{
    public static void Run()
    {
        UnseenFailClassification();
        UnseenHandbackReentryCap();
        LegacyLookRemovedWiring();
    }

    static void UnseenFailClassification()
    {
        var unseenBlock = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (4, 0), GoalOpen = true };
        unseenBlock.Blocks.Add((NoWayBlock.Unseen, "", "", new List<(int x, int y)> { (5, 0) }));

        var wallOnly = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (4, 0), GoalOpen = true };
        wallOnly.Blocks.Add((NoWayBlock.Wall, "WallStone", "", new List<(int x, int y)> { (5, 0) }));

        var goalUnseen = new NoWayFacts { Start = (0, 0), Goal = (10, 0), Closest = (4, 0), GoalOpen = false, GoalBlock = (NoWayBlock.Unseen, "", "") };

        bool fromPlan = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: true, noWay: null, noStandHasUnseenNeighbor: false);
        bool fromNoWay = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, noWay: unseenBlock, noStandHasUnseenNeighbor: false);
        bool fromGoalUnseen = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, noWay: goalUnseen, noStandHasUnseenNeighbor: false);
        bool fromNeighbor = AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, noWay: null, noStandHasUnseenNeighbor: true);
        bool observedBlocked = !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.WalkBlocked, planUnseen: false, noWay: wallOnly, noStandHasUnseenNeighbor: false);
        bool nonWalkKinds = !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.ChestFull, true, unseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.MissingItem, true, unseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.Other, true, unseenBlock, true)
            && !AIDestApproachRules.IsErrandWalkUnseenFail(ErrandFailKind.None, true, unseenBlock, true);

        Program.Check(fromPlan && fromNoWay && fromGoalUnseen && fromNeighbor && observedBlocked && nonWalkKinds,
            $"ERRAND-UNSEEN structured classification (plan={fromPlan}, noWay={fromNoWay}, goal={fromGoalUnseen}, neighbor={fromNeighbor}, observedBlocked={observedBlocked}, nonWalkKinds={nonWalkKinds})");
    }

    static void UnseenHandbackReentryCap()
    {
        var st = new DestApproachState();
        bool r1 = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:10,20", 18f);
        bool r2 = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:10,20", 18f);
        bool r3 = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:10,20", 18f);
        bool r4 = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:10,20", 18f);
        bool exhausted = st.ExhaustedKeys.Contains("chest:10,20");
        bool otherStillOk = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:30,40", 15f);
        bool progressResets = AIDestApproachRules.RecordUnseenHandback(st, 1, "chest:30,40", 12f)
            && st.KeyClocks["chest:30,40"].NoProgressReentries == 0;

        Program.Check(r1 && r2 && r3 && !r4 && exhausted && otherStillOk && progressResets,
            $"ERRAND-UNSEEN immediate handback cap & progress reset (r1={r1}, r2={r2}, r3={r3}, r4={r4}, exhausted={exhausted}, other={otherStillOk}, reset={progressResets})");
    }

    static void LegacyLookRemovedWiring()
    {
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        bool lookFileGone = !File.Exists(Path.Combine(scripts, "Core", "AIErrandLook.cs"));
        string inv = File.ReadAllText(Path.Combine(scripts, "AIInventory.cs"));
        string cs = File.ReadAllText(Path.Combine(scripts, "AIBrain.CraftScript.cs"));
        string bse = File.ReadAllText(Path.Combine(scripts, "AIBase.cs"));
        string da = File.ReadAllText(Path.Combine(scripts, "AIBrain.DestApproach.cs"));

        bool invClean = !inv.Contains("AIErrandLook") && !inv.Contains("ErrandLookTile") && !inv.Contains("ErrandCutWhileLooking")
            && !inv.Contains("AITravel.Novelty") && !inv.Contains("ErrandLooks")
            && inv.Contains("AIDestApproachRules.IsErrandWalkUnseenFail");
        bool csClean = !cs.Contains("ErrandLooks") && cs.Contains("CraftScriptReleaseDefer");
        bool handoffWired = bse.Contains("TryMatchErrandUnseenFail") && bse.Contains("ClearErrandFailFor")
            && da.Contains("CraftDestApproachOnEnter") && da.Contains("ConsumeReadyUnseenErrandFail")
            && da.Contains("RecordUnseenHandback");

        Program.Check(lookFileGone && invClean && csClean && handoffWired,
            $"ERRAND-UNSEEN wiring: AIErrandLook removed and structured handoff active (fileGone={lookFileGone}, inv={invClean}, cs={csClean}, handoff={handoffWired})");
    }
}
