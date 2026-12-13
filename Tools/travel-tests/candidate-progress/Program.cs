using System;
using System.Collections.Generic;
public static class CandidateProgressProgram
{
    static int tests, failed;
    static void Check(bool ok,string name) { tests++; if(!ok)failed++; Console.WriteLine((ok?"  [OK] ":"  [FAIL] ")+name); }
    static void Goal(GoalKind kind)
    {
        Harness.Reset();
        AIGoals.SetGoal(Harness.World,Harness.Player,kind,ObjectID.CopperOre,"copper",20,"llm:test#1");
    }
    static List<AICandidate> Generic() => new List<AICandidate> { CandidateSlices.WalkArea(),CandidateSlices.Walk(),CandidateSlices.Frontier() };
    // The build's catalog as the production build registers it: walks and the dig-out ends to remembered exploration ends are
    // planned direct (not registered), and so is a remembered ore of the gather step's own item; a remembered ore of another
    // item is a deferred route in the catalog (an observed target, not a choice).
    static ExpeditionQuery Catalog(params AICandidate[] deferred)
    {
        var q=AIExpedition.BeginBuild();
        foreach(var c in deferred) { q.Add(c.key,"travel","dig",c.tile.x,c.tile.y,c.targetLabel); q.MarkDeferred(c.key); }
        q.SetGoal(new Dictionary<string,string>{{AIGoals.Goal.item.ToString(),"목표 품목"}});
        return q;
    }
    static void Report(List<AICandidate> page, ExpeditionQuery catalog, float now, bool pending = false)
    {
        var choices = AIExpedition.Compose(Harness.World, Harness.Player, new AIObservation(), new List<AICandidate>(page), catalog);
        AIBrain.ApplyGatherPageForTest(choices, catalog, pending, now);
    }
    static int ReplansOf(int kind) => AIPlanner.InFlightEventRecordsForTest().FindAll(e =>
        e.Kind == EventKind.ReplanRequest && e.SubKind == kind).Count + AIPlanner.PendingEventRecordsForTest().FindAll(e =>
        e.Kind == EventKind.ReplanRequest && e.SubKind == kind).Count;
    public static void Main()
    {
        foreach(var kind in new[]{GoalKind.Gather,GoalKind.Home,GoalKind.Goto})
        {
            Goal(kind);var page=Generic();
            Check(page.Count==3 && page[0].kind=="explore" && page[1].kind=="explore" && page[2].kind=="dig",kind+" retains area-exit, corridor-walk and frontier exploration candidates");
            Check(!page[0].progress && !page[1].progress && !page[2].progress && !CandidateSlices.Facts(page).HasProgress,kind+" general exploration does not assert task progress");
        }
        Goal(GoalKind.Explore);var explore=Generic();
        Check(explore[0].progress && explore[1].progress && explore[2].progress && CandidateSlices.Facts(explore).HasProgress,"Explore counts area-exit, corridor-walk and remembered-frontier exploration");
        Goal(GoalKind.Gather);
        var exhausted = Generic();
        int before = AIBrain.RetainedExecutionRevision;
        Report(exhausted, Catalog(), 10);
        var first = AIBody.Current;
        Report(exhausted, Catalog(), 12);
        Check(AIGoals.Observation.Contains("목표 진척 후보 없음") && AIBrain.RetainedExecutionRevision == before + 1
            && AIPlanner.Replans == 0 && ReplansOf(19) == 0, "general exploration leaves a stable blockage observation without premise loss");
        Check(AIGoals.Goal.kind == GoalKind.Gather && first != null && exhausted.Exists(c => c.key == first.Key),
            "a gather step can still start an exploration row");

        Goal(GoalKind.Gather);
        var openWalk = Generic();
        bool pending = MoveBlindRules.ShouldSetFrontierPending(true, false);
        Report(openWalk, Catalog(), 20, pending);
        int observed = AIBrain.RetainedExecutionRevision;
        Report(openWalk, Catalog(), 22, pending);
        Report(openWalk, Catalog(), 24, pending);
        Check(!pending && AIPlanner.Replans == 0 && AIGoals.Observation.Contains("목표 진척 후보 없음")
            && observed == AIBrain.RetainedExecutionRevision, "frontier searches preserve the same open-walk blockage observation");

        Goal(GoalKind.Gather);
        var remembered = Generic();
        var target = CandidateSlices.Ore(ObjectID.CopperOre);
        remembered.Add(target);
        Report(remembered, Catalog(), 30);
        Check(CandidateSlices.Facts(remembered).HasProgress && AIPlanner.Replans == 0 && AIBody.Current?.Key == target.key
            && !AIGoals.Observation.Contains("목표 진척 후보 없음"), "remembered target ore takes priority and prevents false exhaustion");
        Goal(GoalKind.Gather);
        var other = Generic();
        var wood = CandidateSlices.Ore(ObjectID.Wood);
        other.Add(wood);
        Report(other, Catalog(wood), 40);
        Check(!CandidateSlices.Facts(other).HasProgress && AIPlanner.Replans == 0 && AIGoals.Goal.kind == GoalKind.Gather
            && AIGoals.Observation.Contains("목표 진척 후보 없음"), "an unrelated catalog target does not suppress the blockage observation");

        Goal(GoalKind.Gather);
        var pendingCopper = CandidateSlices.Ore(ObjectID.CopperOre);
        var pendingCatalog = Catalog(pendingCopper);
        Report(Generic(), pendingCatalog, 42);
        Check(AIPlanner.Replans == 0 && !AIGoals.Observation.Contains("목표 진척 후보 없음"),
            "an unevaluated deferred main-goal target holds the blockage observation");
        pendingCatalog.ClearDeferred(pendingCopper.key);
        Report(Generic(), pendingCatalog, 44);
        Check(AIPlanner.Replans == 0 && AIGoals.Observation.Contains("목표 진척 후보 없음"),
            "once the deferred main-goal target is cleared after evaluation, the blockage observation is recorded");

        Goal(GoalKind.Gather);
        var excludedCopper = CandidateSlices.Ore(ObjectID.CopperOre);
        var excludedCatalog = Catalog(excludedCopper);
        excludedCatalog.Excluded = k => k == excludedCopper.key;
        Report(Generic(), excludedCatalog, 45);
        Check(AIPlanner.Replans == 0 && AIGoals.Observation.Contains("목표 진척 후보 없음"),
            "an excluded (dead-end) deferred main-goal target does not hold the blockage observation");

        Goal(GoalKind.Gather);
        var secondaryWood = CandidateSlices.Ore(ObjectID.Wood);
        var secondaryCatalog = AIExpedition.BeginBuild();
        secondaryCatalog.Add(secondaryWood.key, "travel", "dig", secondaryWood.tile.x, secondaryWood.tile.y, secondaryWood.targetLabel);
        secondaryCatalog.MarkDeferred(secondaryWood.key);
        secondaryCatalog.SetGoal(new Dictionary<string, string>
        {
            [AIGoals.Goal.item.ToString()] = "목표 품목",
            [ObjectID.Wood.ToString()] = ExpeditionQuery.SecondaryGoalRole,
        });
        Report(Generic(), secondaryCatalog, 46);
        Check(AIPlanner.Replans == 0 && AIGoals.Observation.Contains("목표 진척 후보 없음"),
            "a deferred secondary-goal target does not suppress the main goal blockage observation");

        Goal(GoalKind.Gather);
        Report(new List<AICandidate>(), Catalog(), 50);
        Report(new List<AICandidate>(), Catalog(), 52);
        Check(AIPlanner.Replans == 1 && ReplansOf((int)ReplanKind.GatherScriptStall) == 1 && ReplansOf(19) == 0
            && AIGoals.Goal.IsReal && AIBody.Current == null, "no alternative triggers the gather script stall once");
        Goal(GoalKind.Gather);
        var failure = new InvalidOperationException("gather selection");
        AIApproachRules.BeforeFacts = () => throw failure;
        Exception caught = null;
        try { Report(Generic(), Catalog(), 60); }
        catch (InvalidOperationException ex) { caught = ex; }
        finally { AIApproachRules.BeforeFacts = null; }
        Check(caught == failure && AIGoals.Observation.Contains("목표 진척 후보 없음") && AIPlanner.Replans == 0
            && ReplansOf(19) == 0 && !AIBrain.HasPendingChoices, "a complete failed selection records only current observation facts");
        Console.WriteLine($"Candidate progress production checks: {tests-failed}/{tests}");
        Console.WriteLine(failed==0?$"CANDIDATE PROGRESS CHECKS OK ({tests})":$"FAILED {failed} of {tests}");
        Environment.ExitCode=failed;
    }
}
