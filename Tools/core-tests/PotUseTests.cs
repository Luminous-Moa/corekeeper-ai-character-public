// 솥 공용 (2026-11-28): the pot judgement (Core/AIPotUse.cs) — Use / Mine / Avoid from what the pot holds and every member's put records.
using System;
using System.Collections.Generic;
using System.IO;

public static class PotUseTests
{
    const int Mush = 1, Berry = 2, Root = 3, Soup = 10, Stew = 11;
    static PotRecord Rec(string who, int a, int b, int dish, long at, bool putting = false) => new PotRecord { Member = who, InA = a, InB = b, Dish = dish, AtMs = at, Putting = putting };
    static PotState St(int a, int na, int b, int nb, int outId = 0, int outN = 0) => new PotState { InA = a, NA = na, InB = b, NB = nb, OutId = outId, OutN = outN };
    static List<PotRecord> L(params PotRecord[] r) => new List<PotRecord>(r);

    public static void Run()
    {
        long now = 100000;
        // PU1 · PU1b
        var u = AIPotUse.Decide(St(0, 0, 0, 0), "A", L(), now);
        Program.Check(u.Kind == PotUseKind.Use && AIPotUse.Allows(u, "put") && !AIPotUse.Allows(u, "fill"), "PU1: inputs and output empty → Use, put allowed (no fill)");
        u = AIPotUse.Decide(St(0, 0, 0, 0, Soup, 3), "B", L(Rec("A", Mush, Berry, Soup, 1000)), now);
        Program.Check(u.Kind == PotUseKind.Use && AIPotUse.Allows(u, "take") && AIPotUse.Allows(u, "clearout") && u.By == "A", "PU1b: inputs empty, another's finished dish in the output → Use (take, clearout)");
        // PU2
        u = AIPotUse.Decide(St(Mush, 2, Berry, 2), "A", L(Rec("A", Mush, Berry, Soup, 1000)), now);
        Program.Check(u.Kind == PotUseKind.Mine && AIPotUse.Allows(u, "fill") && AIPotUse.Allows(u, "clear") && AIPotUse.Allows(u, "take"), "PU2: my record matches the inputs → Mine, every mode");
        // PU3 (M2: another's dish cooking with some output — nothing comes out)
        u = AIPotUse.Decide(St(Mush, 2, Berry, 2, Soup, 1), "B", L(Rec("A", Mush, Berry, Soup, 1000)), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Cooking && u.By == "A" && !AIPotUse.Allows(u, "take") && !AIPotUse.Allows(u, "wait") && !AIPotUse.Allows(u, "clearout") && u.Why.Contains("A가 요리 중"),
            "PU3: another's record, both inputs full → Avoid·Cooking by A, no take even with output: " + u.Why);
        // PU4 (the host: no record)
        u = AIPotUse.Decide(St(Mush, 2, Berry, 2), "B", L(), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Cooking && u.By == "" && u.Why.Contains("누가 넣었는지 모르는"), "PU4: no record, both inputs full (the host) → Avoid·Cooking, by nobody known");
        // PU5 (B1: an old record of A, a later one of B with B's ingredients)
        var recs = L(Rec("A", Mush, Berry, Soup, 1000), Rec("B", Root, Berry, Stew, 5000));
        var st5 = St(Root, 3, Berry, 3);
        Program.Check(AIPotUse.Decide(st5, "A", recs, now).Kind == PotUseKind.Avoid && AIPotUse.Decide(st5, "A", recs, now).By == "B", "PU5: A's old record no longer matches; the pot is B's → A avoids");
        Program.Check(AIPotUse.Decide(st5, "B", recs, now).Kind == PotUseKind.Mine, "PU5: B's later record matches → B: Mine");
        var same = L(Rec("A", Mush, Berry, Soup, 1000), Rec("B", Mush, Berry, Soup, 5000));
        Program.Check(AIPotUse.Decide(St(Mush, 1, Berry, 1), "B", same, now).Kind == PotUseKind.Mine && AIPotUse.Decide(St(Mush, 1, Berry, 1), "A", same, now).Kind == PotUseKind.Avoid,
            "PU5: two records match the same inputs → the later one wins");
        // PU6 (B3)
        u = AIPotUse.Decide(St(0, 0, 0, 0), "B", L(Rec("A", Mush, Berry, Soup, now - 500, true)), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Putting && u.Why.Contains("A가 넣는 중") && !AIPotUse.Allows(u, "put"), "PU6: another member sending into an empty pot → Avoid (넣는 중)");
        Program.Check(AIPotUse.Decide(St(0, 0, 0, 0), "A", L(Rec("A", Mush, Berry, Soup, now - 500, true)), now).Kind == PotUseKind.Mine, "PU6: my own sending → Mine");
        u = AIPotUse.Decide(St(Mush, 2, 0, 0), "B", L(Rec("A", Mush, Berry, Soup, now - 500, true)), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Putting && !u.Stalled, "PU6: input0 in, A still sending input1 → Avoid (넣는 중), not stalled");
        // PU7 (Q-a: one input left, nobody sending)
        u = AIPotUse.Decide(St(Mush, 2, 0, 0), "B", L(Rec("A", Mush, Berry, Soup, 1000)), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Stalled && !u.Cooking && AIPotUse.Allows(u, "clearout") && !AIPotUse.Allows(u, "put") && !AIPotUse.Allows(u, "fill") && !u.Why.Contains("요리 중이") && !u.Why.Contains("약 30초"),
            "PU7: one input left, another's record → Avoid·Stalled, clearout only, no 'cooking' words: " + u.Why);
        u = AIPotUse.Decide(St(Mush, 2, 0, 0), "A", L(Rec("A", Mush, Berry, Soup, 1000)), now);
        Program.Check(u.Kind == PotUseKind.Mine && AIPotUse.Allows(u, "fill") && AIPotUse.Allows(u, "clear"), "PU7: the one who put it → Mine (fill, clear)");
        u = AIPotUse.Decide(St(Mush, 2, 0, 0), "B", L(), now);
        Program.Check(u.Kind == PotUseKind.Avoid && u.Stalled && u.By == "", "PU7: an asymmetric leftover nobody's record names → stalled too");
        // PU8 MineGone
        var a = Rec("A", Mush, Berry, Soup, 1000);
        Program.Check(AIPotUse.MineGone(a, St(Root, 2, Berry, 2)), "PU8: my record, another's ingredients and no dish of mine in the output → gone");
        Program.Check(!AIPotUse.MineGone(a, St(Root, 2, Berry, 2, Soup, 2)), "PU8: my dish still in the output → not gone");
        Program.Check(AIPotUse.MineGone(a, St(0, 0, 0, 0)), "PU8: inputs and output empty → gone");
        Program.Check(!AIPotUse.MineGone(a, St(Mush, 1, Berry, 1)), "PU8: my ingredients still in → not gone");
        Program.Check(!AIPotUse.MineGone(Rec("A", Mush, Berry, Soup, now, true), St(0, 0, 0, 0)), "PU8: a record still sending is not gone");
        // PU8b (N4)
        Program.Check(!AIPotUse.Matches(a, St(0, 0, 0, 0, Stew, 2), now) && !AIPotUse.Matches(a, St(0, 0, 0, 0), now), "PU8b: inputs empty, the output empty or another dish → my record does not match (dropped)");
        Program.Check(AIPotUse.Matches(a, St(0, 0, 0, 0, Soup, 2), now) && AIPotUse.OutputMine("A", St(0, 0, 0, 0, Soup, 2), L(a), now), "PU8b: inputs empty, my dish in the output → matches, OutputMine");
        Program.Check(!AIPotUse.OutputMine("A", St(0, 0, 0, 0, Soup, 2), L(a, Rec("B", Mush, Berry, Soup, 5000)), now), "PU8b: another's later record of the same dish matches → not OutputMine");
        Program.Check(!AIPotUse.OutputMine("B", St(0, 0, 0, 0, Soup, 2), L(a), now), "PU8b: no record of mine → not OutputMine");
        // PU9 (H1): a gone mark keeps an older sighting off the board
        var board = new ShareBoard();
        board.MarkGone("station:CookingPot@3,4", 2000);
        board.PutStation(new BoardStation { Key = "station:CookingPot@3,4", Kind = "CookingPot", X = 3, Y = 4, Pot = true, SeenMs = 1500 });
        Program.Check(!board.Stations.ContainsKey("station:CookingPot@3,4"), "PU9: a pot seen gone is not put back by an older sighting");
        board.PutStation(new BoardStation { Key = "station:CookingPot@3,4", Kind = "CookingPot", X = 3, Y = 4, Pot = true, SeenMs = 2500 });
        Program.Check(board.Stations.ContainsKey("station:CookingPot@3,4"), "PU9: a newer sighting puts it back");
        // PU10: a pot key is no station key for the deposit (the deposit goes to the base the member stands in)
        Program.Check(!AISmeltRules.TryStationTile("pot:CookingPot@3,4", out _, out _) && AISmeltRules.TryStationTile("station:CookingPot@3,4", out int sx, out int sy) && sx == 3 && sy == 4,
            "PU10: TryStationTile reads station: keys only (a pot: key deposits to the standing base)");
        // PU11 (N3)
        var p = Rec("A", Mush, Berry, Soup, 0, true);
        Program.Check(AIPotUse.Live(p, 9900) && !AIPotUse.Live(p, 10100) && AIPotUse.PuttingMaxMs == 10000, "PU11: a Putting record is read for 10 s (9.9 s yes, 10.1 s no)");
        Program.Check(AIPotUse.Decide(St(0, 0, 0, 0), "B", L(p), 10100).Kind == PotUseKind.Use, "PU11: an expired Putting no longer keeps others off");
    }

    static string Src(string rel) { string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel); return File.Exists(f) ? File.ReadAllText(f).Replace("\r\n", "\n") : ""; }

    // the source rules of the shared pot (design 8절 꼴 검사)
    public static void RunSource()
    {
        string cook = Src("AICook.cs"), share = Src("AICook.Share.cs"), brain = Src("AIBrain.CraftScript.cs");
        Program.Check(cook != "" && share != "", "POT-SRC: AICook.cs and AICook.Share.cs read");
        foreach (var gone in new[] { "Own pots only", "다른 플레이어의 솥", "OwnPotsInView", "LegacyCandidates", "OwnPotAt", "IsOwnPot" })
            Program.Check(!cook.Contains(gone) && !share.Contains(gone), $"POT-SRC: '{gone}' is gone from AICook");
        foreach (var word in new[] { "내 솥", "남의 솥", "자기 솥", "내 요리 솥", "내가 놓은 요리 솥" })
            Program.Check(!cook.Contains(word) && !share.Contains(word), $"POT-SRC: no '{word}' in the cook words");
        Program.Check(!share.Contains("placed ?") && !share.Contains(".placed"), "POT-SRC: no placer rule gives Mine");
        Program.Check(Src("Core/AIPotUse.cs").Contains("PuttingMaxMs") && !Src("Core/AIPotUse.cs").Contains("ReleaseMs") && !share.Contains("ReleaseMs"), "POT-SRC: no release timer (PuttingMaxMs only)");
        Program.Check(brain.Contains("IsClearout") && System.Text.RegularExpressions.Regex.IsMatch(brain, @"CookWork \+= .*IsClearout|IsClearout.*CookWork \+="), "POT-SRC: the cook step's confirmed work leaves clearout out (N2)");
        int cleanup = cook.IndexOf("public override void Cleanup(", StringComparison.Ordinal);
        Program.Check(cleanup > 0 && cook.IndexOf("SettlePutting", cleanup, StringComparison.Ordinal) > cleanup, "POT-SRC: CookSkill.Cleanup settles the Putting record (N3)");
        int row = share.IndexOf("private static AICandidate ClearoutRow(", StringComparison.Ordinal);
        Program.Check(row > 0 && share.IndexOf("GoalRevision = AIGoals.GoalRevision", row, StringComparison.Ordinal) > row && share.IndexOf("Resolve(", row, StringComparison.Ordinal) < 0,
            "POT-SRC: the clearout's selection carries the goal revision of now (AILife.ExecuteStale), no Bind / Resolve");
        int team = brain.IndexOf("TeamStationWalk(World", StringComparison.Ordinal);
        Program.Check(team > 0 && brain.IndexOf("!b.Pot", team, StringComparison.Ordinal) > team, "POT-SRC: TeamStationWalk leaves pots out");
    }
}
