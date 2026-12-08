// GVB: Verifies removal of visible-target HandBaseOut / BaseCut (gather walks use unified 20-tile dig-fill in TunnelSkill).
using System;
using System.Collections.Generic;
using System.IO;

public static class GatherVisibleBwTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run() { VisibleProceeds(); Wiring(); }

    static GatherRow Vis(int x, int y, int walk, int walls, int bw, int cell) => new GatherRow
    {
        Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = walls * 2, Dist = walk, BaseWalls = bw, BaseCell = cell,
    };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now) => new GatherFacts
    {
        Now = now, X = -82f, Y = 31f, Hp = 100, MaxHp = 100, Hunger = 80,
        PickDur = 400, PickSpare = 0, BagEmpty = 20, HandQ2 = true, GoalLeft = 3,
    };

    static void VisibleProceeds()
    {
        var st = new GatherScriptState(501);
        var near = Vis(-72, 26, 15, 2, bw: 1, cell: 1);
        var p = st.Decide(new List<GatherRow> { near, Ctl("wait") }, F(10f), P);
        Program.Check(p.Index == 0 && p.Rule == "R6a-보이는대상",
            $"GVB-proceeds: visible dig target proceeds without HandBaseOut cut ({p.Rule})");
    }

    static void Wiring()
    {
        string gsc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIGatherScript.cs"));
        string gh = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIGatherHand.cs"));
        Program.Check(!gsc.Contains("HandBaseOut(") && !gh.Contains("BaseCut(") && !gh.Contains("HandBaseOut("),
            "GVB-wiring: HandBaseOut and BaseCut removed from gather hand rules");
    }
}
