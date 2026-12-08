// GMR: Verifies removal of the old 2-tile base wall band and unification onto PlacedWallCloser + DigFillWalk.
using System;
using System.IO;

public static class GatherRingTests
{
    public static void Run() { Wiring(); DirectMineFilter(); }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name));

    static void Wiring()
    {
        string pol = Src("AIWayLayer.Policy.cs");
        string tn = Src("AITunnelSkill.cs");
        string bw = Src("AIBrain.BaseWalls.cs");
        string gh = Src("AIBrain.GatherHand.cs");
        string ss = Src("AIBrain.StepScript.cs");
        string cmd = Src("AIBody.Commands.cs");

        Program.Check(
            pol.Contains("ClosePlaced") && pol.Contains("PlacedWallCloser(server, player)")
            && !pol.Contains("GatherBaseCloseWall") && !pol.Contains("BasePlanMap"),
            "GMR-policy: AIWayLayer.WalkPolicy uses ClosePlaced via PlacedWallCloser with no BasePlanMap");
        Program.Check(
            tn.Contains("AIWayLayer.WalkPolicy(server, player, this, preClose, _allowEdge)")
            && !tn.Contains("BaseClosedWhy") && !tn.Contains("FillBand") && !tn.Contains("FillPlans"),
            "GMR-tunnel: TunnelSkill consumes unified WalkPolicy with no band/BaseClosed remnants");
        Program.Check(
            !bw.Contains("GatherBaseCloseWall") && !bw.Contains("GatherBaseTrapped") && !bw.Contains("BasePlanMap")
            && !gh.Contains("GatherScriptEndedBase") && ss.Contains("Ended = GatherScriptEnded,")
            && cmd.Contains("UserCommand = true"),
            "GMR-cleanup: base wall band hooks and GatherScriptEndedBase removed; /ai dig keeps UserCommand=true");
    }

    static void DirectMineFilter()
    {
        string g = Src("AIBrain.Candidates.Gather.cs");
        string eg = Src("AIEdge.Guard.cs");
        string ms = Src("AIMineSkill.cs");
        Program.Check(
            g.Contains("AIWayLayer.PlacedWallCloser(server, player)")
            && eg.Contains("AIWayLayer.PlacedWallCloser(server, player)")
            && !ms.Contains("BandGuard") && !ms.Contains("BandRefuseFor"),
            "GMR-mine: direct mine and repair material filter via PlacedWallCloser; MineSkill BandGuard removed");
    }
}
