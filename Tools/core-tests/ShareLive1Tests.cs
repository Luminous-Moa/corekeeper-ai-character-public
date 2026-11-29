// SL1 — 공용생활 실기 1판 결함 (2026-11-13 live-result-1.md D1 …): the cases the live run showed, on the production rules
// (Core/AIShareClaims.cs, Core/AIShareRules.cs). Nothing is copied.
using System;
using System.Collections.Generic;

public static class ShareLive1Tests
{
    static SharePublish Pub(string member, int index, string source, params (string item, int n)[] claims)
    {
        var p = new SharePublish { Member = member, Index = index, Source = source, ProgressSig = "s" };
        foreach (var c in claims) p.Claims.Add(new ShareClaim { Item = c.item, Count = c.n });
        return p;
    }
    static ShareStock Chest(int n) => new ShareStock { ChestNow = n };

    public static void Run()
    {
        // ---- D1 (seg-k-sp-l3b t=5005.5–5007.6): chest:-80,37 holds CopperBar 8 (board 8); Claude's plan claims 6 first, Gemini's 2.
        // Gemini takes 2 (its share), then — before its tick uploads the chest — asks again for the rest (4): the board still says 8,
        // so its pool was 8 − 6 = 2 once more and it took 2 more (Claude then found 4 of its 6).
        const string Key = "chest:InventoryChest@-80,37";
        var r = new ShareRegistry();
        r.Publish(Pub("Claude", 0, "llm:claude#23", ("CopperBar", 6)), 1000);
        r.Publish(Pub("Gemini", 1, "llm:gemini#47", ("CopperBar", 2)), 1800);
        var g1 = r.Count("Gemini", "CopperBar", Chest(8), 2000);
        int first = AIShareRules.ChestTakeCap("CopperBar", 6, 8, 8, g1, out var s1, r.UnseenChestTake("Gemini", "CopperBar", Key, 8, 2000));
        Program.Check(g1.UsableNow == 2 && first == 2 && s1 != null && s1.Short == 4 && s1.OthersHeld == 4,
            $"SL1-D1a. chest 8 (board 8), Claude 6 first: Gemini's take of 6 → 2 (short 4, others' 4) — the log's first take ({g1.UsableNow},{first})");
        r.NoteChestTake("Gemini", "CopperBar", Key, 2, 8, 2300);
        var g2 = r.Count("Gemini", "CopperBar", Chest(8), 2600);   // the board still says 8
        int unseen = r.UnseenChestTake("Gemini", "CopperBar", Key, 8, 2600);
        int second = AIShareRules.ChestTakeCap("CopperBar", 4, 6, 8, g2, out var s2, unseen);
        int before = AIShareRules.ChestTakeCap("CopperBar", 4, 6, 8, g2, out _);   // the old call (no unseen take): the log's 2 more
        Program.Check(unseen == 2 && second == 0 && s2 != null && s2.Short == 4 && s2.OthersHeld == 4 && before == 2,
            $"SL1-D1b. the same step asks again for 4 (chest 6, board still 8): its own unseen take 2 → 0 more (short 4, others' 4); without it 2 more as in the log ({unseen},{second},{before})");
        // the board shows the take (6): the record goes, the pool is 6 − 6 = 0 by the board itself — still 0
        int seen = r.UnseenChestTake("Gemini", "CopperBar", Key, 6, 3000);
        int third = AIShareRules.ChestTakeCap("CopperBar", 4, 6, 6, r.Count("Gemini", "CopperBar", Chest(6), 3000), out _, seen);
        Program.Check(seen == 0 && third == 0 && r.UnseenChestTake("Gemini", "CopperBar", Key, 8, 3000) == 0,
            $"SL1-D1c. the board says 6 now: the record is seen (dropped), the take is still 0 — never counted twice ({seen},{third})");
        // Claude (first) arriving while the board is stale: its 6 are there and its own — another's unseen take is not its
        var r2 = new ShareRegistry();
        r2.Publish(Pub("Claude", 0, "c", ("CopperBar", 6)), 1000); r2.Publish(Pub("Gemini", 1, "g", ("CopperBar", 2)), 1800);
        r2.NoteChestTake("Gemini", "CopperBar", Key, 2, 8, 2300);
        int cu = r2.UnseenChestTake("Claude", "CopperBar", Key, 8, 2600);
        int claude = AIShareRules.ChestTakeCap("CopperBar", 6, 6, 8, r2.Count("Claude", "CopperBar", Chest(8), 2600), out var sc, cu);
        Program.Check(cu == 0 && claude == 6 && sc == null,
            $"SL1-D1d. Claude (first, 6) at the chest of 6 with the board still 8: all 6 (Gemini's unseen take is Gemini's) ({cu},{claude})");
        // a gap the others explain is not taken out of mine; an old record expires (ChestTakeSeenSeconds)
        var c5 = new ShareCount { UsableNow = 3 };
        int e5 = AIShareRules.ChestTakeCap("CopperBar", 3, 5, 8, c5, out _, 1);   // gap 3, mine 1 of it → pool 2
        r2.NoteChestTake("Grok", "CopperBar", Key, 4, 8, 0);
        Program.Check(e5 == 2 && AIShareRules.MineGone(5, 8, 1) == 1 && AIShareRules.MineGone(8, 8, 3) == 0 && r2.UnseenChestTake("Grok", "CopperBar", Key, 8, (long)(AIShareRules.ChestTakeSeenSeconds * 1000f) + 1) == 0,
            $"SL1-D1e. chest 5 vs board 8, my unseen 1: only that 1 leaves my pool (3 → 2); no gap → nothing; a record past {AIShareRules.ChestTakeSeenSeconds}s is gone ({e5})");

        // ---- D2 (seg-k-sp-l3b t=5007.7–5008.4, L3 t=2621.7–2622.6): the take moved 2 of 6, the rest was cut as another's plan share;
        // the ① rules then had nothing more to do and the step ended blocked '꺼낼 상자 없음(아는 상자에 그 품목이 없고 …)'
        string t2 = AIShareRules.TakeShortText(2, 6, "CopperBar", "chest:-80,37", 4);
        Program.Check(AIShareRules.TakeShortDone(2, 6, true) && t2 == "꺼내기 2/6개 — 4개 모자람: chest:-80,37의 CopperBar 나머지는 남의 계획 몫(그 상자 남의 몫 4)이라 꺼내지 않음",
            $"SL1-D2a. moved 2 of 6, cut by the shares in this step → done-short with the others' share words ({t2})");
        Program.Check(!AIShareRules.TakeShortDone(0, 6, true) && !AIShareRules.TakeShortDone(2, 6, false) && !AIShareRules.TakeShortDone(6, 6, true) && AIShareRules.TakeShortDone(3, 0, true),
            "SL1-D2b. moved 0 stays blocked (nothing taken), no share cut stays as before (plain shortage), the count reached is the ordinary done, a count-less take that moved some is done-short");

        // ---- D3 (seg-k-sp-l13b t=2468.1–2468.8): chest:-77,36 holds CopperBar 6. Claude's plan: its put of 2 at the furnace (backed),
        // a craft drawing 4 near (claim 4). Claude took 1 bar out (now in its bag) — the board's furnace says out 0, coming 1, but
        // Claude's published backed share still said 2 with 1 there now: Gemini's pool 6 − 1 − 4 = 1 → '곁 상자 6 중 남의 몫 5'.
        const string Fur = "station:Furnace@-83,29";
        var r3 = new ShareRegistry();
        var p3 = Pub("Claude", 0, "llm:claude#11", ("CopperBar", 4));
        p3.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 2, Now = 1, Why = "내가 넣은 CopperOre 2의 결과" });
        r3.Publish(p3, 1000);
        var st3 = new ShareStock { ChestNow = 6, StationNow = 0, StationComing = 1 };
        st3.AtStation[Fur] = 1; st3.StationOut[Fur] = 0;
        var g3 = r3.Count("Gemini", "CopperBar", st3, 2000);
        var old3 = new ShareStock { ChestNow = 6, StationNow = 0, StationComing = 1 };   // a stock that knows no station (the old count)
        var o3 = r3.Count("Gemini", "CopperBar", old3, 2000);
        var d3 = AIShareRules.ChestDrawCheck(new List<DrawNeed> { new DrawNeed { Item = "CopperBar", Need = 6, Bag = 0, NearChests = 6, NearOutside = 0 } }, _ => g3);
        Program.Check(g3.UsableNow == 2 && o3.UsableNow == 1 && d3.Count == 1 && d3[0].OthersHeld == 4 && d3[0].Short == 4 && g3.UsableWithComing == 2,
            $"SL1-D3. Claude's backed share at the furnace counts no more than it holds now (out 0, all 1): Gemini's pool 6 − 4 = 2 → others' 4 near (the log said 5; old count {o3.UsableNow}) ({g3.UsableNow},{d3[0].OthersHeld},{g3.UsableWithComing})");
        // a backed share the station still holds whole is kept whole
        var st3b = new ShareStock { ChestNow = 6, StationNow = 2, StationComing = 0 }; st3b.AtStation[Fur] = 2; st3b.StationOut[Fur] = 2;
        var p3b = Pub("Claude", 0, "c", ("CopperBar", 4)); p3b.Backed.Add(new ShareBacked { Item = "CopperBar", Where = Fur, Count = 2, Now = 2 });
        var r3b = new ShareRegistry(); r3b.Publish(p3b, 1000);
        var g3b = r3b.Count("Gemini", "CopperBar", st3b, 2000);
        Program.Check(g3b.UsableNow == 2 && g3b.OthersBacked == 2, $"SL1-D3b. the furnace holds Claude's 2: backed 2 kept (pool 8 − 2 − 4 = 2) ({g3b.UsableNow},{g3b.OthersBacked})");

        // ---- D5 (seg-k-sp-l1-try2 t=1795.7): the T1 tidy stored PlayerGrave 1 into the shared chest — the grave item is a placeable the
        // base's own tidy stores (AIBase.StorableKind), so the surplus table read it as Block (keep 0). Grave and unique pieces stay.
        var bag5 = new List<TidyItem>
        {
            new TidyItem { Item = "PlayerGrave", Kind = AIShareRules.KeepAlways("PlayerGrave", "PlaceablePrefab") ? ShareKind.Other : ShareKind.Block, Bag = 1 },
            new TidyItem { Item = "CrystalSkullShard", Kind = AIShareRules.KeepAlways("CrystalSkullShard", "UniqueCraftingComponent") ? ShareKind.Other : ShareKind.Material, Bag = 1 },
            new TidyItem { Item = "CopperOre", Kind = AIShareRules.KeepAlways("CopperOre", "NonUsable") ? ShareKind.Other : ShareKind.Material, Bag = 7 },
        };
        var put5 = AIShareRules.TidyPlan(bag5, null);
        Program.Check(put5.Count == 1 && put5[0].Item == "CopperOre" && put5[0].Put == 7 && AIShareRules.KeepAlways(AIGraveRules.GraveItem, null) && !AIShareRules.KeepAlways("Wood", "NonUsable"),
            $"SL1-D5. the tidy stores CopperOre 7 only: PlayerGrave (the grave item) and a unique crafting piece stay in the bag ({put5.Count})");

        // ---- D6 (seg-k-sp-l2c t=796.9 → 802.9 / 803.5): Gemini's take of 2 at the furnace got 1; the last ore left the input and the
        // bar was not in the output yet — 'nothing more comes for me' (Done, 1 short) 0.6 s before the bar came out.
        const string FK = "station:Furnace@-83,29|CopperBar";
        var gr = new SmeltComingGrace();
        int a6 = gr.Transit(FK, 1, 0, 1, 796900); gr.NoteMine(1, a6);             // input 1 (coming 1), out 0, got 1
        int b6 = gr.Transit(FK, 0, 0, 1, 802900); gr.NoteMine(0, b6);             // input 0, out 0: the piece is between
        var end6 = AISmeltRules.TakeOutcome(1, 2, -1, true, 0, 0 + gr.MineInTransit(b6), "", out _);
        var old6 = AISmeltRules.TakeOutcome(1, 2, -1, true, 0, 0, "", out string oldText6);
        bool hold6 = gr.Holding(FK, 803000);
        int c6 = gr.Transit(FK, 0, 1, 1, 803500);                                  // the bar is out: nothing in process
        Program.Check(a6 == 0 && b6 == 1 && gr.MineInTransit(b6) == 1 && end6 == TakeEnd.NotYet && old6 == TakeEnd.Done && hold6 && c6 == 0 && !gr.Holding(FK, 803600),
            $"SL1-D6a. the bar between the input and the output counts as coming for me: NotYet (before: Done '{oldText6}'), the wait stands; once out, nothing in process ({a6},{b6},{c6})");
        var g6 = new SmeltComingGrace();
        g6.Transit(FK, 2, 0, 0, 0);
        int n6 = g6.Transit(FK, 1, 1, 0, 1000);   // a piece done the ordinary way (input −1, output +1)
        int t6 = g6.Transit(FK, 0, 0, 1, 2000);   // the next piece's material left and the first bar was taken (got +1, out −1): 1 between
        int x6 = g6.Transit(FK, 0, 0, 1, 2000 + SmeltComingGrace.GraceMs + 1);   // never came out (taken by someone else unseen): over after GraceMs
        int k6 = g6.Transit("station:Furnace@1,1|CopperBar", 0, 0, 0, 9000);
        Program.Check(n6 == 0 && t6 == 1 && x6 == 0 && k6 == 0,
            $"SL1-D6b. an ordinary piece is no gap; a vanished piece counts only for {SmeltComingGrace.GraceMs} ms; another station starts afresh ({n6},{t6},{x6},{k6})");
    }

    // TEST ONLY /ai <member> share owe <item> <n> <owner> | clear (2026-11-13): the parse and checks (AIShareRules.ParseTestOwe) and
    // the test-marked owed entry (ShareRegistry.AddOwed test, ClearTestOwed) — the real ledger is never touched by the clear.
    public static void RunTestOwe()
    {
        var names = new[] { "Claude", "GPT", "Gemini", "Grok" };
        string Member(string w) { foreach (var n in names) if (string.Equals(n, w, StringComparison.OrdinalIgnoreCase)) return n; return null; }
        string Item(string w) => string.Equals(w, "copperbar", StringComparison.OrdinalIgnoreCase) ? "CopperBar" : string.Equals(w, "Wood", StringComparison.Ordinal) ? "Wood" : null;
        int bagN = 5, owedN = 0;
        string P(string line, out ShareTestOwe r) => AIShareRules.ParseTestOwe(line.Length == 0 ? new string[0] : line.Split(' '), "Grok", Member, Item, _ => bagN, _ => owedN, out r);

        string ok = P("copperbar 3 claude", out var r1);
        Program.Check(ok == null && !r1.Clear && r1.Item == "CopperBar" && r1.N == 3 && r1.Owner == "Claude" && r1.Bag == 5,
            $"SOWE1. 'copperbar 3 claude' with 5 in Grok's bag → CopperBar 3 for Claude (names made canonical) ({ok})");
        Program.Check(P("CopperBar 5 Claude", out _) == null && P("clear", out var rc) == null && rc.Clear && P("CLEAR", out _) == null,
            "SOWE2. n = the bag's count is allowed; 'clear' (any case) parses as the clear");
        string e0 = P("", out _), e1 = P("CopperBar 3", out _), e2 = P("clear now", out _);
        Program.Check(e0 == AIShareRules.TestOweUsage && e1 == AIShareRules.TestOweUsage && e2 == AIShareRules.TestOweUsage,
            "SOWE3. no words, two words, or 'clear' with more → the usage line");
        string e3 = P("Dirtt 3 Claude", out _), e4 = P("CopperBar 0 Claude", out _), e5 = P("CopperBar x Claude", out _), e6 = P("CopperBar -2 Claude", out _);
        Program.Check(e3 != null && e3.Contains("아는 아이템 이름이 아님") && e4 != null && e4.Contains("1 이상의 정수") && e5 != null && e5.Contains("1 이상의 정수") && e6 != null && e6.Contains("1 이상의 정수"),
            $"SOWE4. an unknown item, n 0 / not a number / negative → clear errors ({e3} | {e4})");
        string e7 = P("CopperBar 3 Bob", out _), e8 = P("CopperBar 3 grok", out _);
        Program.Check(e7 != null && e7.Contains("아는 멤버가 아님") && e8 != null && e8.Contains("다른 멤버여야 함"),
            $"SOWE5. an unknown owner, or the member itself as owner → errors ({e7} | {e8})");
        string e9 = P("CopperBar 6 Claude", out _);
        owedN = 3; string e10 = P("CopperBar 3 Claude", out _), ok2 = P("CopperBar 2 Claude", out _);
        Program.Check(e9 != null && e9.Contains("5개뿐") && e10 != null && e10.Contains("이미 맡길 몫 3개") && ok2 == null,
            $"SOWE6. n over the bag (6 of 5), or over bag − already owed (3 of 5 − 3) → errors; 2 fits ({e9} | {e10})");

        // the ledger: a test entry beside a real one of the same owner stays apart; it counts as another's share (deposit before
        // use) like a real one; the clear drops only it (what is left of it after a store)
        var reg = new ShareRegistry();
        reg.AddOwed("Grok", "CopperBar", 2, "Claude", "", "smelt", 1000);
        reg.AddOwed("Grok", "CopperBar", 3, "Claude", "", "시험용 표시", 1000, test: true);
        reg.AddOwed("Grok", "CopperBar", 1, "Claude", "", "시험용 표시", 1100, test: true);
        int others = reg.OwedForOthers("Grok", "CopperBar");
        bool mustDeposit = AIShareRules.MustDepositBeforeUse(2, 6, others);
        Program.Check(reg.Owed("Grok").Count == 2 && others == 6 && mustDeposit,
            $"SOWE7. a test entry (3 + 1 merged) sits apart from the real Claude 2; Grok carries 6 of Claude's — a use of 2 of a bag of 6 deposits first ({reg.Owed("Grok").Count},{others})");
        int stored = reg.StoreConfirmed("Grok", "CopperBar", 3, "chest:-2,1", true, 2000);
        int dropped = reg.ClearTestOwed("Grok");
        var left = reg.Owed("Grok");
        Program.Check(stored == 3 && dropped == 1 && left.Count == 1 && !left[0].Test && left[0].Count == 2 && reg.OwedForOthers("Grok", "CopperBar") == 2 && reg.ClearTestOwed("Grok") == 0 && reg.ClearTestOwed("Claude") == 0,
            $"SOWE8. a store of 3 takes the larger (test) entry 4 → 1; the clear drops that 1 only, the real Claude 2 stays; a second clear drops nothing ({stored},{dropped},{left.Count})");
    }
}
