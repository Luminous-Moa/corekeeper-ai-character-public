// CHAIN — Core/AICraftChain.cs: where this character can make a thing now, and the chain of stations to it.
using System;
using System.Collections.Generic;
using System.IO;

public static class CraftChainTests
{
    static ChainInput In(Dictionary<string, List<string>> recipes, Dictionary<string, (int, string, int)> places, params string[] hand)
    {
        var c = new ChainInput();
        foreach (var h in hand) { c.Hand.Add(h); c.Open.Add(h); }
        foreach (var kv in recipes) { c.StationRecipes[kv.Key] = kv.Value; foreach (var r in kv.Value) c.Open.Add(r); }
        foreach (var kv in places) c.Places[kv.Key] = kv.Value;
        c.Mats = id => new List<(string Item, int Need, int Have)> { ("Wood", 2, 2) };
        return c;
    }
    static Dictionary<string, List<string>> R(params (string station, string[] items)[] rows)
    {
        var d = new Dictionary<string, List<string>>();
        foreach (var r in rows) d[r.station] = new List<string>(r.items);
        return d;
    }
    static Dictionary<string, (int, string, int)> P(params (string station, int rank, string words, int inBag)[] rows)
    {
        var d = new Dictionary<string, (int, string, int)>();
        foreach (var r in rows) d[r.station] = (r.rank, r.words, r.inBag);
        return d;
    }
    static string Chain(ChainInput c, string item)
    {
        var links = AICraftChain.Find(c, item, out bool unknown, out string stuck, out bool loop);
        return AICraftChain.Words(item, links, unknown, stuck, loop);
    }

    public static void Run()
    {
        // 1. by hand
        var c1 = In(R(), P(), "X");
        string w1 = Chain(c1, "X");
        Program.Check(w1 == "X은(는) 손으로 만듦(재료 Wood 2/2)", $"CHAIN-1 a hand recipe ({w1})");

        // 2. at a station in view
        var c2 = In(R(("S", new[] { "X" })), P(("S", 0, "station:S@1,2, 화면 안", 0)));
        string w2 = Chain(c2, "X");
        Program.Check(w2 == "X은(는) S(station:S@1,2, 화면 안)에서 만듦(재료 Wood 2/2)", $"CHAIN-2 a station in view ({w2})");

        // 3. two links: X at TinWorkbench (no place), TinWorkbench at a remembered CopperWorkbench
        var c3 = In(R(("TinWorkbench", new[] { "X" }), ("CopperWorkbench", new[] { "TinWorkbench" })), P(("CopperWorkbench", 1, "station:CopperWorkbench@5,5, 기억·화면 밖", 0)));
        string w3 = Chain(c3, "X");
        Program.Check(w3 == "X은(는) TinWorkbench에서 만듦(재료 Wood 2/2) — TinWorkbench은(는) CopperWorkbench(station:CopperWorkbench@5,5, 기억·화면 밖)에서 만듦(재료 Wood 2/2)", $"CHAIN-3 the chain to the end ({w3})");

        // 4. the station's maker is not known
        var c4 = In(R(("S", new[] { "X" })), P());
        string w4 = Chain(c4, "X");
        Program.Check(w4 == "X은(는) S에서 만듦(재료 Wood 2/2) — S을(를) 만드는 곳을 모름(본 제작대 레시피에 없음)", $"CHAIN-4 no maker of the station ({w4})");

        // 5. not open
        string w5 = Chain(c4, "Y");
        Program.Check(w5.StartsWith("아는 제작법이 아님 'Y'") && w5.Contains("game how"), $"CHAIN-5 not a known recipe ({w5})");

        // 6. loops end: T makes itself; T and C make each other
        var c6a = In(R(("T", new[] { "X", "T" })), P());
        string w6a = Chain(c6a, "X");
        Program.Check(w6a == "X은(는) T에서 만듦(재료 Wood 2/2) — T을(를) 만드는 제작대도 놓인 곳을 모름(만드는 곳이 이 사슬 안의 제작대뿐)", $"CHAIN-6a a self loop ends ({w6a})");
        var c6b = In(R(("T", new[] { "X", "C" }), ("C", new[] { "T" })), P());
        string w6b = Chain(c6b, "X");
        Program.Check(w6b == "X은(는) T에서 만듦(재료 Wood 2/2) — T은(는) C에서 만듦(재료 Wood 2/2) — C을(를) 만드는 제작대도 놓인 곳을 모름(만드는 곳이 이 사슬 안의 제작대뿐)", $"CHAIN-6b a mutual loop ends ({w6b})");

        // 7. two ends at the same depth: the smaller Rank
        var c7 = In(R(("A", new[] { "X" }), ("B", new[] { "X" })), P(("A", 2, "가방에 1개 — 놓아야 씀", 1), ("B", 0, "station:B@0,0, 화면 안", 0)));
        string w7 = Chain(c7, "X");
        Program.Check(w7 == "X은(는) B(station:B@0,0, 화면 안)에서 만듦(재료 Wood 2/2)", $"CHAIN-7a one item, two placed makers: rank 0 ({w7})");
        var c7b = In(R(("A1", new[] { "X" }), ("A2", new[] { "X" }), ("M2", new[] { "A1" }), ("M0", new[] { "A2" })), P(("M2", 2, "가방에 1개 — 놓아야 씀", 1), ("M0", 0, "station:M0@0,0, 화면 안", 0)));
        string w7b = Chain(c7b, "X");
        Program.Check(w7b.Contains("A2은(는) M0(station:M0@0,0, 화면 안)") && !w7b.Contains("A1"), $"CHAIN-7b two ends at one depth: rank 0 ({w7b})");

        // 8. the materials words
        string m8 = AICraftChain.MatsWords(new List<(string Item, int Need, int Have)> { ("Wood", 8, 3) });
        Program.Check(m8 == "재료 Wood 3/8 모자람 5", $"CHAIN-8 a short material ({m8})");
        Program.Check(AICraftChain.MatsWords(new List<(string Item, int Need, int Have)>()) == "재료 정보 없음"
            && AICraftChain.MatsWords(new List<(string Item, int Need, int Have)> { ("Wood", 2, 2), ("Stone", 1, 0) }) == "재료 Wood 2/2·Stone 0/1 모자람 1", "CHAIN-8b none · two");

        // 9. Craftable: the hand, the screen before the bag, an item kept at its first place
        var c9 = In(R(("S", new[] { "Y" }), ("S2", new[] { "Y", "Z" })), P(("S", 0, "station:S@1,1, 화면 안", 0), ("S2", 2, "가방에 1개 — 놓아야 씀", 1)), "X");
        var made = AICraftChain.Craftable(c9);
        Program.Check(made.Count == 3 && made["X"].Rank == -1 && made["X"].Words == "손" && made["Y"].Station == "S" && made["Y"].Rank == 0
            && made["Z"].Station == "S2" && made["Z"].Rank == 2 && made["Z"].InBag == 1, "CHAIN-9 Craftable: hand X, Y in view first, Z from the bag");
        Program.Check(AICraftChain.HasPlace(c9, "Z") && !AICraftChain.HasPlace(c4, "X"), "CHAIN-9b HasPlace");
        Program.Check(AICraftChain.BagStation(c9, "Z") == "S2" && AICraftChain.BagStation(c9, "Y") == "S2" && AICraftChain.BagStation(c9, "X") == null, "CHAIN-9c BagStation: the bag station that makes it");
        Program.Check(AICraftChain.MakerOf(c3, "X") == "TinWorkbench" && AICraftChain.MakerOf(c3, "Nothing") == null, "CHAIN-9d MakerOf");
        Program.Check(AICraftChain.PlaceText(made["X"]) == "손" && AICraftChain.PlaceText(made["Y"]) == "station:S@1,1, 화면 안" && AICraftChain.PlaceText(made["Z"]) == "S2(가방에 1개 — 놓아야 씀)",
            "CHAIN-9e PlaceText: the hand, a placed station's words, a bag station by its name");

        // 10. the open set is the button stations' recipes only (the game side leaves a process station's recipes out)
        string craft = Src("AICraft.cs");
        string chainFor = Body(craft, "internal static ChainInput ChainInputFor(");
        Program.Check(chainFor.Contains("AIKnowledge.OpenStationKinds(server, player, withTiles, inv)") && chainFor.Contains("if (!PrefabManual(server, k)) continue;")
            && chainFor.IndexOf("if (!PrefabManual(server, k)) continue;", StringComparison.Ordinal) < chainFor.IndexOf("c.Open.Add(r.ToString())", StringComparison.Ordinal),
            "CHAIN-10 ChainInputFor opens the recipes of button stations only (a furnace's CopperBar is not in Open)");
        // (the run on a seen furnace whose CopperBar is left out: life-craft-tests 'M3 open set')

        // 11. one open rule: the mod's open kinds take the remembered and base board stations; the report's places carry the board's
        string know = Src("AIKnowledge.cs");
        string open = Body(know, "public static HashSet<ObjectID> OpenStationKinds(");
        string items = Body(know, "public static List<ObjectID> KnownItems(World world, Entity player, AIObservation withTiles, Dictionary<ObjectID, int> inv)");
        Program.Check(open.Contains("S.seen.Keys") && open.Contains("foreach (var kv in inv) known.Add(kv.Key);") && open.Contains("observation.objects")
            && open.Contains("AICraft.KnownMemoryAndBaseStations(observation.pos)") && items.Contains("OpenStationKinds(world, player, withTiles, inv)"),
            "CHAIN-11a OpenStationKinds: seen · bag · in view · remembered and base board; KnownItems starts from it");
        Program.Check(Src("AIReportGather.cs").Contains("foreach (var st in planStations)")
            && Src("AIReportWorld.Facts.cs").Contains("foreach (var st in f.SharedStations)") && Src("AIBase.Facts.cs").Contains("foreach (var st in f.SharedStations)")
            && Src("Core/AIReportWorld.cs").Contains("teamShown.Contains(l.Key)"),
            "CHAIN-11b the base board's stations go to places and to body.stock.stations (the team report takes them out of places; the bridge reads the stock's, ai-bridge game-open (c'))");

        // 12. the craft check's refusal and the place refusal use the chain
        string planner = Src("AIPlanner.cs");
        Program.Check(planner.Contains("string.IsNullOrEmpty(craftAt) ? AICraft.CraftWayRefusal(server, player, cid) : AICraft.KnownRecipe(server, player, cid, out _) ? null : AICraft.ChainFact(server, player, cid)")
            && !planner.Contains("AICraft.CraftFact(") && Src("AIPlaces.cs").Contains("shortWhy = $\"가방에 {id} 없음 — {AICraft.ChainFact(server, player, id)}\";")
            && !craft.Contains("public static string CraftFact("),
            "CHAIN-12 craft start · place refusal say the chain; the one-step CraftFact is gone");

        // 13. TCD1 1-8③ (T4 ③ 3e PL:33251): a station in the bag that makes the goal item, not placed — the craft block says the
        // chain's '가방에 n개 — 놓아야 씀' and not '가방에 놓을 제작대도 없었음' (BagStation from the same chain input as the words)
        {
            var c13 = In(R(("CopperWorkbench", new[] { "CopperHoe" })), P(("CopperWorkbench", 2, "가방에 3개 — 놓아야 씀", 3))); c13.Bag.Add("CopperWorkbench");
            var links13 = AICraftChain.Find(c13, "CopperHoe", out bool u13, out string st13, out bool lp13);
            string words13 = AICraftChain.Words("CopperHoe", links13, u13, st13, lp13);
            var f13 = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "ch13", Hp = 100, MaxHp = 100, Hunger = 80, StationKnown = false,
                BagStation = AICraftChain.BagHas(c13, "CopperHoe"), StationNote = "막힌 때 CopperHoe을(를) 만드는 제작대를 보지도 기억하지도 않았음 — " + words13 };
            var b13 = new CraftScriptState(1).Decide(new List<CraftRow>(), f13, CraftScriptParams.Default);
            var c13n = In(R(("CopperWorkbench", new[] { "CopperHoe" })), P());
            var l13n = AICraftChain.Find(c13n, "CopperHoe", out bool u13n, out string s13n, out bool lp13n);
            var f13n = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "ch13n", Hp = 100, MaxHp = 100, Hunger = 80, StationKnown = false,
                BagStation = AICraftChain.BagHas(c13n, "CopperHoe"), StationNote = "막힌 때 CopperHoe을(를) 만드는 제작대를 보지도 기억하지도 않았음 — " + AICraftChain.Words("CopperHoe", l13n, u13n, s13n, lp13n) };
            var b13n = new CraftScriptState(1).Decide(new List<CraftRow>(), f13n, CraftScriptParams.Default);
            Program.Check(b13.Blocked && b13.BlockedWhy.Contains("가방에 3개 — 놓아야 씀") && !b13.BlockedWhy.Contains("가방에 놓을 제작대도 없었음")
                && b13n.Blocked && b13n.BlockedWhy.Contains("가방에 놓을 제작대도 없었음"),
                "CHAIN-13 a bag station that makes it: the chain's '놓아야 씀' without '놓을 제작대도 없었음'; none in the bag: '도 없었음' stays");
            // TCD1-6: the same kind remembered (its best place rank 1) and in the bag, the goal naming a station tile not seen (F15)
            var c13m = In(R(("CopperWorkbench", new[] { "CopperHoe" })), P(("CopperWorkbench", 1, "station:CopperWorkbench@4,4, 기억·화면 밖", 0))); c13m.Bag.Add("CopperWorkbench");
            var f13m = new CraftFacts { Step = GoalKind.Craft, Now = 0f, StepKey = "ch13m", Hp = 100, MaxHp = 100, Hunger = 80, StationKnown = false,
                BagStation = AICraftChain.BagHas(c13m, "CopperHoe"), StationNote = "막힌 때 목표가 정한 제작대 station:CopperWorkbench@9,9를 보지도 기억하지도 않았음" };
            var b13m = new CraftScriptState(1).Decide(new List<CraftRow>(), f13m, CraftScriptParams.Default);
            Program.Check(AICraftChain.BagStation(c13m, "CopperHoe") == null && AICraftChain.BagHas(c13m, "CopperHoe") && b13m.Blocked && !b13m.BlockedWhy.Contains("가방에 놓을 제작대도 없었음"),
                "CHAIN-13 (TCD1-6) a kind remembered and in the bag, the goal's station tile unseen: the bag still has it — no '놓을 제작대도 없었음'");
            string facts13 = Body(Src("AIBrain.CraftScript.cs"), "private static void CraftStationFacts(");
            string craft13 = Src("AICraft.cs");
            Program.Check(facts13.Contains("f.BagStation = AICraft.HasBagStation(server, player, Goal.item);") && !facts13.Contains("f.BagStation = S._craftBlockedStationKind")
                && Body(craft13, "internal static bool HasBagStation(").Contains("AICraftChain.BagHas(input ?? ChainInputFor(server, player), item.ToString())")
                && craft13.Contains("Put(kv.Key, 2, $\"가방에 {kv.Value}개 — 놓아야 씀\", kv.Value); c.Bag.Add(kv.Key.ToString());"),
                "CHAIN-13 CraftFacts.BagStation is 'the bag had a station that makes it' read from the bag (ChainInput.Bag), not from the best place nor the no-design flag");
        }
    }

    static string Src(string name) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", name)).Replace("\r\n", "\n");
    static string Body(string src, string head)
    {
        int i = src.IndexOf(head, StringComparison.Ordinal);
        if (i < 0) return "";
        int b = src.IndexOf('{', i), depth = 0;
        for (int k = b; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(i, k - i + 1);
        }
        return src.Substring(i);
    }
}
