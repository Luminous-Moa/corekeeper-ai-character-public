// K3BW: Verifies removal of K3 SeenBase / BaseCut / 'basewall' rejection (gather walks use unified 20-tile dig-fill).
using System;
using System.Collections.Generic;
using System.IO;

public static class K3BaseWallTests
{
    static K3Facts Base() => new K3Facts
    {
        Step = "craft CopperHelm 1 station:Anvil@1,0", StepNo = 1, PlanCount = 2, Why = "실행기 막힘: 재료 부족", Source = "llm:a#1",
        Short = new List<K3ShortRow> { new K3ShortRow { Item = "CopperBar", Missing = 3, Raw = "CopperOre", Per = 1, RawNeed = 3, Smelted = true } },
        Hp = 100, HpMax = 100, Enemies = 0, Pick = "CopperMiningPick",
    };

    public static void Run() { Rule(); Wiring(); }

    static void Rule()
    {
        var f = Base(); f.SeenDist = 6; f.SeenX = -72; f.SeenY = 26;
        var pre = K3Rule.Pre(f);
        Program.Check(pre.Verdict == K3Verdict.Yes && pre.Place == "보임" && pre.X == -72,
            $"K3BW-seen: nearest seen ore opens K3 without BaseCut filtering ({pre.Verdict} {pre.Line})");

        var f2 = Base();
        f2.Way = new GatherWayFact { Found = true, TileX = -80, TileY = 20, Walk = 20, Walls = 3, Hits = 6, Cost = 23, Durability = 300, BaseWalls = 2 };
        var res = K3Rule.Final(f2);
        Program.Check(res.Verdict == K3Verdict.Yes && res.Place == "기억" && res.X == -80,
            $"K3BW-way: remembered way with BaseWalls=2 is no longer rejected by K3 ({res.Verdict} {res.Line})");
    }

    static void Wiring()
    {
        string k3 = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlanner.CraftK3.cs"));
        string core = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AICraftK3.cs"));
        Program.Check(!k3.Contains("K3SeenBase") && !k3.Contains("K3SeenRow") && !core.Contains("PickSeen(") && !core.Contains("\"basewall\""),
            "K3BW-wiring: K3SeenBase, PickSeen, and basewall rejection removed");
    }
}
