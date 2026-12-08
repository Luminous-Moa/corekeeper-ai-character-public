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
    static List<AICandidate> Generic() => new List<AICandidate> { CandidateSlices.Walk(),CandidateSlices.Frontier() };
    // The build's catalog as the production build registers it with the list closed: walks and the dig-out ends to remembered
    // exploration ends are planned direct (not registered), and so is a remembered ore of the gather step's own item; a
    // remembered ore of another item is a deferred route in the catalog (its candidate is built only when its leaf is shown).
    static ExpeditionQuery Catalog(params AICandidate[] deferred)
    {
        var q=AIExpedition.BeginBuild();
        foreach(var c in deferred) q.Add(c.key,"travel","dig",c.tile.x,c.tile.y,c.targetLabel);
        q.SetGoal(new Dictionary<string,string>{{AIGoals.Goal.item.ToString(),"목표 품목"}});
        q.Seal(128);
        return q;
    }
    static void Report(List<AICandidate> page,ExpeditionQuery catalog)
    {
        AIExpedition.Compose(Harness.World,Harness.Player,new AIObservation(),page,catalog);
        // as the production build: a catalog with targets is a pending list selection, not an observed blockage
        var facts=CandidateSlices.Facts(page);facts.InventorySelectionPending=catalog.Count>0;
        AIGoals.CheckAfterBuild(Harness.World,Harness.Player,1,facts);
        AIExpedition.AfterBuild(Harness.World,Harness.Player,page,false);
    }
    public static void Main()
    {
        foreach(var kind in new[]{GoalKind.Gather,GoalKind.Home,GoalKind.Goto})
        {
            Goal(kind);var page=Generic();
            Check(page.Count==2 && page[0].kind=="explore" && page[1].kind=="dig",kind+" retains both general exploration candidates");
            Check(!CandidateSlices.Facts(page).HasProgress,kind+" general exploration does not assert task progress");
        }
        Goal(GoalKind.Explore);var explore=Generic();
        Check(explore.TrueForAll(c=>c.progress)&&CandidateSlices.Facts(explore).HasProgress,"Explore counts both walking and remembered-frontier exploration");
        Goal(GoalKind.Gather);var exhausted=Generic();Report(exhausted,Catalog());Report(exhausted,Catalog());
        Check(AIGoals.Observation.Contains("목표 진척 후보 없음")&&AIPlanner.Replans==1,"production frontier candidate -> HasProgress -> premise-loss report once");
        Check(AIGoals.Goal.kind==GoalKind.Gather&&exhausted.Exists(c=>c.key=="frontier"),"report preserves goal and optional exploration");
        Goal(GoalKind.Gather);var remembered=Generic();remembered.Add(CandidateSlices.Ore(ObjectID.CopperOre));Report(remembered,Catalog());
        Check(CandidateSlices.Facts(remembered).HasProgress&&AIPlanner.Replans==0,"remembered target ore remains a real gathering alternative and suppresses false exhaustion");
        // A remembered ore of another item is no target progress. Its deferred route is a list target, so the list's premise
        // report is held on this build; at a gather step the gather script asks upward itself after its own tries (core-tests GS R5).
        Goal(GoalKind.Gather);var other=Generic();var wood=CandidateSlices.Ore(ObjectID.Wood);other.Add(wood);Report(other,Catalog(wood));
        Check(!CandidateSlices.Facts(other).HasProgress&&AIPlanner.Replans==0&&AIGoals.Goal.kind==GoalKind.Gather,"remembered unrelated material is no target progress; its list target holds the list's premise report");
        Console.WriteLine($"Candidate progress production checks: {tests-failed}/{tests}");
        Console.WriteLine(failed==0?$"CANDIDATE PROGRESS CHECKS OK ({tests})":$"FAILED {failed} of {tests}");
        Environment.ExitCode=failed;
    }
}
