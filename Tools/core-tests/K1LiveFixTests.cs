// K1 실기 결함 반영 (live-k1/live-result.md, 2026-11-13): each defect's Core rule run on the scene the live log shows.
using System;
using System.Collections.Generic;

public static class K1LiveFixTests
{
    // B1 (결함 1, l2b2 t=1424.7 → 1425.6): the give-first kept 'give CopperMiningPick' (the pickaxe in the bag was there before the plan);
    // the idle work then gave it from the stopped plan's give steps. The kept-as-not-made gives are the idle work's to leave too.
    public static void RunB1()
    {
        var put = new PlanStep("smelt", "CopperBar", 2, "station:Furnace@-83,29", mode: "put");
        var take = new PlanStep("smelt", "CopperBar", 2, "station:Furnace@-83,29", mode: "take");
        var craft2 = new PlanStep("craft", "CopperMiningPick", 1);
        var give = new PlanStep("give", "CopperMiningPick", 2, "Luminous");
        var bag = new Dictionary<string, int> { ["CopperMiningPick"] = 1 };
        var pre = new Dictionary<string, int> { ["CopperMiningPick"] = 1 };
    }

    // B2 (결함 2, nl-two2 t=1920.7): report #9 carried #5 (the outpost words); #6 came while it was on the way; the answer gave
    // add_outpost with order done → 'done' named no instruction (#6 is the latest now) and the base action was dropped.
    public static void RunB2()
    {
        var ho = new AIHostOrders();
        ho.Add(new HostOrder { Id = 5, Text = "@Gemini 지금 내가 선 자리를 새 전초기지로 더해 줘", At = 1900f, State = "받음", Line = "chat#40" }, null);
        ho.Add(new HostOrder { Id = 6, Text = "@Gemini 그리고 구리 곡괭이 하나 만들어", At = 1910f, State = "받음", Line = "chat#41" }, null);
        var applied = new HashSet<string>();
        var from = AIWorldBaseRules.OrderFor("done", null, ho, 5, applied);
        Program.Check(from?.Id == 5 && AIWorldBaseRules.Gate(from, applied) == null, $"K1L B2: the base action of the answer to report #9 comes from the open #5 it carried (was: none) ({from?.Id})");
        applied.Add(AIWorldBaseRules.OrderKey(from));
        var again = AIWorldBaseRules.OrderFor("done", null, ho, 5, applied);
        Program.Check(again == null || AIWorldBaseRules.Gate(again, applied) != null, "K1L B2: once applied for #5 (any member), the same instruction does not change the bases again");
        Program.Check(AIWorldBaseRules.OrderFor(null, null, ho, 5, new HashSet<string>()) == null && AIWorldBaseRules.OrderFor("defer", null, ho, 5, new HashSet<string>()) == null,
            "K1L B2: an answer that follows or ends nothing (no order, defer) still applies no base action");
        Program.Check(AIWorldBaseRules.OrderFor("done", null, ho, 4, new HashSet<string>()) == null, "K1L B2: an instruction the report did not carry (#5 came after report seq 4) is not taken");
        var ho2 = new AIHostOrders();
        ho2.Add(new HostOrder { Id = 1, Text = "@Gemini 여기 전초기지로 하자", State = "받음", Line = "c1" }, null);
        ho2.Add(new HostOrder { Id = 2, Text = "@Gemini 여기도 전초기지", State = "받음", Line = "c2" }, null);
        ho2.Add(new HostOrder { Id = 3, Text = "@Gemini 고마워", State = "받음", Line = "c3" }, null);
        Program.Check(AIWorldBaseRules.OrderFor("follow", null, ho2, 3, new HashSet<string>())?.Id == 2, "K1L B2: of several open base instructions, the latest");
    }

    // B3 (결함 3, k1-putback t=727.9 → 730.4) — taken back (공용 게시 틈 2026-11-14, D6 몫): the hold for the piece's own time (HoldFor,
    // 4d57f512) stood on 'the last ore left the input when its piece started'. The log says otherwise: at 728.6 the last wait said
    // 'CopperBar 1개 더, 남은 약 2초' — AISmeltRules.Remaining, which is 0 unless the input holds the ore (its timer 2 s) — and the end
    // 730.4 is that piece's end (k1d 954.4 '4초' → 957.8, k1e 2178.4 '6초' → 2183.8 alike): the bar came out between two publishes
    // (꺼내기 이른 끝, TE). The piece stays coming by the input itself; the grace holds only the D6 gap, GraceMs.
    public static void RunB3()
    {
        const string K = "station:Furnace@-83,29|CopperBar";
        var r = new SmeltRecipe("CopperBar", "CopperOre", 1, 7f);
        TakeEnd At(SmeltComingGrace g, long ms, int coming, int outN, int got)
        {
            int tr = g.Transit(K, coming, outN, got, ms); g.NoteMine(coming, tr);
            return AISmeltRules.TakeOutcome(got, 12, -1, true, outN, coming + g.MineInTransit(tr), "", out _);
        }
        var wait = new SmeltView { Key = "station:Furnace@-83,29", Station = "Furnace", InputItem = "CopperOre", InputN = 1, TimerLeft = 2f, Visible = true };
        var empty = new SmeltView { Key = "station:Furnace@-83,29", Station = "Furnace", TimerLeft = 2f, Visible = true };
        Program.Check(AISmeltRules.Remaining(wait, r) == 2f && AISmeltRules.Coming(wait, r) == 1 && AISmeltRules.Remaining(empty, r) == 0f,
            "K1L B3 (taken back): the wait's '남은 약 2초 · 1개 더' is read only with the ore in the input — an empty input says 0 s whatever the timer");
        var g1 = new SmeltComingGrace();
        var a1 = At(g1, 727900, 1, 0, 11); var a2 = At(g1, 728600, 1, 0, 11); var a3 = At(g1, 730300, 1, 0, 11);
        var a4 = At(g1, 730400, 0, 1, 11);   // the piece done: input −1 and output +1 in one look
        Program.Check(a1 == TakeEnd.NotYet && a2 == TakeEnd.NotYet && a3 == TakeEnd.NotYet && a4 == TakeEnd.NotYet && !g1.Holding(K, 730400),
            "K1L B3 (log form): the last ore in the input until its piece is done (727.9 → 730.3 coming 1), then the bar out (730.4): never Done with 11, nothing held as in process");
        var n5 = AISmeltRules.TakeOutcome(12, 12, -1, true, 0, 0, "", out string t5);
        Program.Check(n5 == TakeEnd.Done && t5.Contains("12/12"), "K1L B3: taken → 12/12 done");
        var d = new SmeltComingGrace(); At(d, 0, 1, 0, 11);
        var d1 = At(d, 1000, 0, 0, 11); int dIn = d.Transit(K, 0, 0, 11, 1000); var d2 = At(d, 1600, 0, 1, 11);
        Program.Check(d1 == TakeEnd.NotYet && dIn == 1 && d2 == TakeEnd.NotYet && !d.Holding(K, 1600), "K1L B3: the D6 gap (the ore gone 0.6 s before the bar shows) is still held as in process");
        var lost = new SmeltComingGrace(); lost.Transit(K, 1, 0, 0, 0);
        int still = lost.Transit(K, 0, 0, 0, 1000), gone = lost.Transit(K, 0, 0, 0, 1000 + SmeltComingGrace.GraceMs + 1);
        var lostEnd = AISmeltRules.TakeOutcome(0, 1, -1, true, 0, lost.MineInTransit(gone), "", out _);
        Program.Check(still == 1 && gone == 0 && lostEnd != TakeEnd.NotYet,
            $"K1L B3: a piece that never shows (taken out by someone unseen) is coming for {SmeltComingGrace.GraceMs} ms only — not the 10.75 s of the taken-back hold");
    }

    // B4 (결함 4, l4b): Gemini on hold stood on the first place tile (-81,33); players were left out of the overlap, the game refused
    // 39 presses in 31 s. A person standing still StillSeconds on the tile is a body there; one passing by is not.
    public static void RunB4()
    {
        var sb = new StillBodies();
        float x = -81.1f, z = 33.2f;
        bool onTile = AIPlaceGrid.OverlapsPlaceBox(-81, 33, x - StillBodies.BodyHalf, z - StillBodies.BodyHalf, x + StillBodies.BodyHalf, z + StillBodies.BodyHalf);
        bool nextTile = AIPlaceGrid.OverlapsPlaceBox(-78, 33, x - StillBodies.BodyHalf, z - StillBodies.BodyHalf, x + StillBodies.BodyHalf, z + StillBodies.BodyHalf);
        Program.Check(onTile && !nextTile, "K1L B4: the held member's body box is on (-81,33), not on (-78,33) (the tile it was placed on after)");
        float s0 = sb.Still(7, x, z, 100f), s1 = sb.Still(7, x + 0.05f, z, 101.5f), s2 = sb.Still(7, x, z - 0.1f, 103.2f);
        Program.Check(s0 == 0f && s1 < StillBodies.StillSeconds && s2 >= StillBodies.StillSeconds && sb.Blocks(7, x, z, 104f),
            $"K1L B4: first seen 0 s, 1.5 s later not yet, 3.2 s still (small sway kept) → a body on the tile ({s0},{s1},{s2})");
        Program.Check(sb.Still(7, x + 1f, z, 105f) == 0f && !sb.Blocks(7, x + 1f, z, 106f), "K1L B4: it moved a tile → counted again from 0 (one walking by is not a body)");
        Program.Check(sb.Still(9, x, z, 200f) == 0f && sb.Still(9, x, z, 240f) == 0f, "K1L B4: not looked at for more than ForgetSeconds → from 0 again");
        Program.Check(StillBodies.Note(x, z, -81, 33, 31f).Contains("31초째 멈춰 선 사람") && StillBodies.Note(x, z, -81, 33, 31f).Contains("(-81,33)"), "K1L B4: the words of the left-out tile");
        var many = new StillBodies(); for (int i = 0; i < StillBodies.Keep + 10; i++) many.Still(i, 0, 0, i < 10 ? 0f : 100f);
        Program.Check(many.Count <= StillBodies.Keep + 1, $"K1L B4: old records are dropped ({many.Count})");
    }

    // B8 (결함 8, k1a · k1-putback · k1d): the take ended (its processing out) and the plan ended; the wait note's end was '단계 바뀜'
    public static void RunB8()
    {
        var st = new K1State();
        var sc = new K1Screen { Verdict = K1Verdict.Wait, Why = "꺼내기 뒤 단계 없음" };
        var notes = new List<(string key, float waited, string end)>();
        K1Flow.Next(st, "T1", sc, "K1|T1#0|-", 0, 100f, (y, w) => { }, (k, w) => notes.Add((k, w, "판단 바뀜")), out _);
        Program.Check(st.WaitKey == "K1|T1#0|-", "K1L B8: a wait is open at the take");
        string k1 = K1Flow.TakeDone(st, true, 130f, out float waited);
        if (k1 != null) notes.Add((k1, waited, K1Rule.WaitEnd(true)));
        string later = st.CloseWait(132f, out _);   // the next 2 s tick: the plan has ended (the old path wrote '단계 바뀜' here)
        Program.Check(k1 == "K1|T1#0|-" && waited == 30f && notes.Count == 1 && notes[0].end == "가공 끝" && later == null,
            "K1L B8: the take step ended done → the wait closes '가공 끝' at once (30 s); the next tick finds nothing open (no '단계 바뀜')");
        var st2 = new K1State();
        K1Flow.Next(st2, "T2", sc, "K1|T2#0|-", 0, 0f, (y, w) => { }, (k, w) => { }, out _);
        Program.Check(K1Flow.TakeDone(st2, false, 5f, out _) == null && st2.WaitKey != null && K1Flow.TakeDone(null, true, 5f, out _) == null,
            "K1L B8: another step ending (not the take) leaves the wait to the tick as before");
    }

    // 검수 review-k3 G1: the B2 fallback took a base instruction the same answer put off, and an instruction put off long ago
    public static void RunG1()
    {
        var ho = new AIHostOrders();
        ho.Add(new HostOrder { Id = 5, Text = "@Gemini 여기 전초기지 더해", State = "받음", Line = "c5" }, null);
        ho.Add(new HostOrder { Id = 6, Text = "@Gemini 곡괭이 만들어", State = "받음", Line = "c6" }, null);
        var a = AIWorldBaseRules.OrderFor("follow", new Dictionary<int, string> { { 5, "defer" } }, ho, 6, new HashSet<string>());
        var b = AIWorldBaseRules.OrderFor("follow", new Dictionary<int, string> { { 5, "drop" } }, ho, 6, new HashSet<string>());
        Program.Check((a == null || a.Id == 6) && AIWorldBaseRules.Gate(a, new HashSet<string>()) != null && (b == null || b.Id == 6),
            $"K1L G1: follow #6 with orders {{5: defer}} (or drop) → #5 is not the base action's instruction (not applied) ({a?.Id})");
        var ho2 = new AIHostOrders();
        ho2.Add(new HostOrder { Id = 3, Text = "@Gemini 여기 전초기지로 하자", State = "미룸", Line = "c3" }, null);
        ho2.Add(new HostOrder { Id = 8, Text = "@Gemini 구리 캐 와", State = "받음", Line = "c8" }, null);
        var c = AIWorldBaseRules.OrderFor("follow", null, ho2, 8, new HashSet<string>());
        Program.Check(c?.Id == 8 && AIWorldBaseRules.Gate(c, new HashSet<string>()) != null, "K1L G1: an instruction put off long ago (미룸) is not taken; following #8 alone is refused for no base words");
        var ho3 = new AIHostOrders();
        ho3.Add(new HostOrder { Id = 4, Text = "@Gemini 여기 전초기지로 하자", State = "막힘", Line = "c4" }, null);
        ho3.Add(new HostOrder { Id = 5, Text = "@Gemini 구리 캐 와", State = "따름", Line = "c5" }, null);
        Program.Check(AIWorldBaseRules.OrderFor("done", null, ho3, 5, new HashSet<string>())?.Id == 4, "K1L G1: an open one being taken (막힘 · 따름 · 받음) is still the fallback");
    }

    // 검수 review-k3 G2: the K1 way read handed out a result from another place / long ago while it read again
    public static void RunG2()
    {
        var ways = new K1Ways();
        RememberedWayJob Begin(string it) => new RememberedWayJob(new List<RememberedWayJob.Cand> { new RememberedWayJob.Cand { X = 1, Y = 1, Vein = 0, Seen = "" } }, 100, 1f);
        bool Step(RememberedWayJob j) { if (j.Next(out var c)) j.Feed(c, true, 10, 1, 2, ""); return j.Done; }
        var items = new List<string> { "CopperOre" };
        string a = K1Ways.CellOf(-81.5, 30.4), b = K1Ways.CellOf(-30.2, 28.9);
        ways.Tick(items, 0f, Begin, Step, a); ways.Tick(items, 2f, Begin, Step, a);
        Program.Check(a == "-11,3" && ways.Last("CopperOre", a, 3f)?.Cost == 11, $"K1L G2: read at furnace A's cell ({a}) → cost 11 there");
        Program.Check(ways.Last("CopperOre", b, 3f) == null && ways.Last("CopperOre", a, 2f + K1Params.WayStaleSeconds + 1f) == null,
            "K1L G2: at another cell, or more than WayStaleSeconds later, the old cost is not handed out ('reading' → wait)");
        ways.Tick(items, 600f, Begin, Step, b);
        Program.Check(ways.Reading("CopperOre") && ways.Last("CopperOre", b, 600f) == null, "K1L G2: 600 s later at furnace B: read again, nothing used meanwhile");
        ways.Tick(items, 602f, Begin, Step, b);
        Program.Check(ways.Last("CopperOre", b, 603f)?.Cost == 11 && ways.Last("CopperOre", a, 603f) == null, "K1L G2: the new read is B's");
        ways.Tick(items, 610f, Begin, Step, K1Ways.CellOf(-15.0, 28.9));
        Program.Check(ways.Reading("CopperOre"), "K1L G2: the body moved to another cell within WayFreshSeconds → read again at once");
        var w2 = new K1Ways(); w2.Tick(items, 0f, Begin, Step, a); w2.Tick(items, 2f, Begin, Step, a); w2.Tick(items, 25f, Begin, Step, a);
        Program.Check(w2.Reading("CopperOre") && w2.Last("CopperOre", a, 25f)?.Cost == 11, "K1L G2: the same cell 23 s later — read again, the last result kept meanwhile (as before)");
    }

    // K1 later gather round trip from remembered way cost (GatherWayFact) and K1Ways tick progression.
    public static void RunK1Way()
    {
        K1Way way = null;
        var w = new K1LaterWorld
        {
            Bag = new Dictionary<string, int> { { "CopperMiningPick", 1 } }, Output = "CopperBar", Station = "station:Furnace@0,0", MeX = 0, MeY = 0,
            Mines = id => id.EndsWith("MiningPick", StringComparison.Ordinal),
            NearestSource = item => item == "CopperOre" ? ((double, string)?)(20.0, "기억한 CopperOre 광맥(보고 0초 전 기준)") : null,
            Way = item => item == "CopperOre" ? way : null,
        };
        var later = new List<PlanStep> { new PlanStep("gather", "CopperOre", 5) };
        way = new K1Way { State = K1Way.Found, Cost = 34, Label = "기억한 CopperOre 광맥 (-41,12) 길 30칸·벽 4" };
        var r = K1Later.Rows(later, w)[0];
        Program.Check(r.Dist == 20 && r.Way == K1Way.Found && r.WayCost == 34 && r.Guess == 18, $"K1 어림: the remembered way's cost 34 (walk + walls) → 2×34÷4+1 = 18 s, not the straight 20 tiles' 11 s (guess {r.Guess})");
        var f = new K1Facts { Left = 40, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { r } };
        var sc = K1Rule.Screen(f, K1Rule.Pick(f));
        Program.Check(sc.Verdict == K1Verdict.Do && sc.Why.Contains("왕복 어림 18초") && sc.Why.Contains("길 비용 34"), $"K1 어림: 40 s ≥ 2 × 18 → do it first ({sc.Why})");
        var f30 = new K1Facts { Left = 35, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { r } };
        Program.Check(K1Rule.Screen(f30, K1Rule.Pick(f30)).Verdict == K1Verdict.Wait, "K1 어림: 35 s < 2 × 18 → wait (with the straight line it was 35 ≥ 22: do)");
        way = new K1Way { State = K1Way.Reading };
        var rr = K1Later.Rows(later, w)[0]; var fr = new K1Facts { Left = 60, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rr } };
        var scr = K1Rule.Screen(fr, K1Rule.Pick(fr));
        Program.Check(rr.Guess == null && scr.Verdict == K1Verdict.Wait && scr.Why.Contains("길 읽는 중"), $"K1 어림: the way still read → no guess, wait this tick ({scr.Why})");
        way = new K1Way { State = K1Way.None, Label = "(-41,12) 길 없음" };
        var rn = K1Later.Rows(later, w)[0]; var fn = new K1Facts { Left = 60, Output = "CopperBar", Enemies = 0, Hp = 100, HpMax = 100, Later = new List<K1Row> { rn } };
        Program.Check(rn.Guess == null && K1Rule.Screen(fn, K1Rule.Pick(fn)).Why.Contains("가는 길 없음"), "K1 어림: no way to any remembered ore (none in view) → wait (the straight line would have guessed 11 s)");
        way = new K1Way { State = K1Way.Seen, Cost = 6.5, Label = "보이는 CopperOre 광맥" };
        Program.Check(K1Later.Rows(later, w)[0].Guess == 4.3, "K1 어림: an ore in view → its straight 6.5 tiles (2×6.5÷4+1 = 4.25 → 4.3)");
        way = null;
        Program.Check(K1Later.Rows(later, w)[0].Guess == 11, "K1 어림: not read (no reader) → the straight guess as before (11 s)");
        Program.Check(K1Later.Rows(new List<PlanStep> { new PlanStep("gather", "Wood", 5) }, w)[0].Guess == null, "K1 어림: Wood (no way read, no source) → no guess as before");
        way = new K1Way { State = K1Way.Found, Cost = 34 };
        var sb = new System.Text.StringBuilder(); K1Json.Row(sb, K1Later.Rows(later, w)[0]);
        Program.Check(sb.ToString().Contains("\"어림초\":18") && sb.ToString().Contains("\"길\":\"found\",\"길비용\":34"), "K1 어림: the record row says the way and its cost: " + sb);
        Program.Check(K1Rule.IsOre("CopperOre") && !K1Rule.IsOre("CopperBar") && !K1Rule.IsOre(""), "K1 IsOre: matches *Ore names only");

        var ways = new K1Ways(); int plans = 0, begins = 0;
        RememberedWayJob Begin(string it)
        {
            begins++;
            if (it == "TinOre") return new RememberedWayJob(new List<RememberedWayJob.Cand>(), 100);
            var c = new List<RememberedWayJob.Cand>(); for (int i = 0; i < 2; i++) c.Add(new RememberedWayJob.Cand { X = i, Y = 9, Vein = i, Seen = "" });
            return new RememberedWayJob(c, 100, 1f);
        }
        bool Step(RememberedWayJob j) { if (j.Next(out var c)) { plans++; j.Feed(c, c.X == 1, 10 + c.X, 1, 2, "길 없음"); } return j.Done; }
        var items = new List<string> { "CopperOre", "TinOre" };
        ways.Tick(items, 0f, Begin, Step);
        Program.Check(plans == 1 && ways.Reading("CopperOre") && ways.Last("CopperOre") == null && ways.Version == 0, "K1 ways: tick 1 — CopperOre begun, one plan, still reading");
        ways.Tick(items, 2f, Begin, Step); ways.Tick(items, 4f, Begin, Step);
        var cu = ways.Last("CopperOre");
        Program.Check(plans == 2 && cu != null && cu.Found && cu.TileX == 1 && cu.Cost == 12 && ways.Version == 1 && !ways.Reading("CopperOre"), $"K1 ways: one plan a tick — the 2nd ore found (cost 12), the read ends on the 3rd tick (plans {plans})");
        Program.Check(ways.Last("TinOre") == null, "K1 ways: TinOre not begun while CopperOre was read");
        ways.Tick(items, 6f, Begin, Step);
        Program.Check(ways.Last("TinOre") != null && !ways.Last("TinOre").Found && ways.Version == 2 && plans == 2, "K1 ways: TinOre (nothing remembered) done at once, no plan");
        int b0 = begins; ways.Tick(items, 8f, Begin, Step);
        Program.Check(begins == b0 && plans == 2, "K1 ways: both fresh → nothing read");
        ways.Tick(items, 4f + K1Params.WayFreshSeconds + 1f, Begin, Step);
        Program.Check(begins == b0 + 1 && ways.Last("CopperOre") != null && ways.Reading("CopperOre"), "K1 ways: after WayFreshSeconds read again; the last result is kept meanwhile");
        Program.Check(K1Cache.Signature("T", 0, later, 0, new Dictionary<string, int>(), 1, 2, "s", 1) != K1Cache.Signature("T", 0, later, 0, new Dictionary<string, int>(), 1, 2, "s", 2),
            "K1 ways: a finished read changes the cache signature (the rows are counted again with it)");
    }

    // PlanRecipeSeen keeps real recipes read at named stations so C5 fills away from the station.
    public static void RunRecipeSeen()
    {
        const string Anvil = "station:CopperAnvil@-75,36", Furnace = "station:Furnace@-83,29";
        var craft = new PlanStep("craft", "CopperHelm", 1, Anvil) { CountIs = "more" }; var give = new PlanStep("give", "CopperHelm", 1, "Luminous");
        var plan = new List<PlanStep> { craft, give };
        var seen = new PlanRecipeSeen();
        PlanWorld World(bool remember)
        {
            var w = new PlanWorld();
            foreach (var kv in new Dictionary<string, int> { ["CopperBar"] = 3, ["CopperOre"] = 3 }) { w.BagMaterial[kv.Key] = kv.Value; w.BagTotal[kv.Key] = kv.Value; }
            w.Craft = (item, where) => item != "CopperHelm" ? null : (remember ? seen.Recall(item, where) : null) ?? new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) }, Estimated = true };
            w.Smelt = (output, where) => output == "CopperBar" ? new PlanSmeltCost { Station = Furnace, Input = "CopperOre", Per = 1, Seconds = 7f } : null;
            return w;
        }
        seen.Note("CopperHelm", Anvil, new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } });
        seen.Note("CopperHelm", "station:CopperAnvil@0,0", new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) }, Estimated = true });
        seen.Note("CopperHelm", null, new PlanCraftCost { Costs = new List<(string, int)> { ("CopperBar", 6) } });
        Program.Check(seen.Count == 1 && seen.Recall("CopperHelm", Anvil) != null && !seen.Recall("CopperHelm", Anvil).Estimated && seen.Recall("CopperHelm", "station:CopperAnvil@0,0") == null && seen.Recall("CopperHelm", null) == null,
            "RecipeSeen: real read at named station is kept; estimate or unnamed station is not");

        var wb = World(false); var fb = AIPlanMaterials.Fill(plan, wb);
        AIPlanReceive.C5Inserts(fb, craft, out bool filledB);
        Program.Check(fb.Inserts.Count == 0 && !filledB && fb.After.Direct.Exists(d => d.Estimated),
            "RecipeSeen: without remembered recipe, away-from-station estimate skips C5 fill");

        var wa = World(true); var fa = AIPlanMaterials.Fill(plan, wa);
        var ins = AIPlanReceive.C5Inserts(fa, craft, out bool filledA);
        Program.Check(filledA && ins.Count == 2 && ins[0].Do == "smelt" && ins[0].Mode == "put" && ins[0].Count == 3 && ins[0].Where == Furnace && ins[1].Mode == "take" && ins[1].Count == 3,
            "RecipeSeen: with remembered recipe at named station, C5 fills smelt put + take");
    }

    // A count-less smelt take is not ended early by a stale walk that counted 0 at the station.
    public static void RunTakeNoCount()
    {
        const double Put = 2094.0, Piece = 7.0, Arrive = 2120.2; const int N = 12;
        int OutAt(double t) => Math.Max(0, Math.Min(N, (int)Math.Floor((t - Put) / Piece + 1e-9)));
        (int got, double t, TakeEnd end, string text) Take(bool staleWalk)
        {
            int got = 0;
            for (double t = Arrive; t < Put + N * Piece + 30; t += 0.5)
            {
                int outNow = OutAt(t) - got; got += outNow;
                int coming = N - OutAt(t);
                int walkTake = staleWalk ? 0 : coming;
                int stepLeft = 0;
                int need = AISmeltRules.WalkTakeNeed(false, true, true, walkTake, 0, ref stepLeft);
                var end = AISmeltRules.TakeOutcome(got, 0, need, true, 0, coming, "", out string text, "station:Furnace@-78,37", "CopperBar");
                if (end != TakeEnd.NotYet) return (got, t, end, text);
            }
            return (got, -1, TakeEnd.NotYet, "");
        }
        var after = Take(true);
        Program.Check(after.end == TakeEnd.Done && after.got == 12 && after.t >= Put + N * Piece - 0.01 && after.text.Contains("나올 것이 더 없음") && after.text.Contains("12개"),
            $"WalkTakeNeed: stale 0 walk does not end count-less take early — all 12 taken at t={after.t:F1}");
        var fresh = Take(false);
        Program.Check(fresh.end == TakeEnd.Done && fresh.got == 12, $"WalkTakeNeed: fresh walk ends at 12 too ({fresh.got})");
        int sl = 5; int n1 = AISmeltRules.WalkTakeNeed(false, true, true, 0, 0, ref sl);
        int sl2 = 5; int n2 = AISmeltRules.WalkTakeNeed(false, true, true, 9, 2, ref sl2);
        int sl3 = 5; int n3 = AISmeltRules.WalkTakeNeed(false, true, false, 9, 0, ref sl3);
        int sl4 = 4; int n4 = AISmeltRules.WalkTakeNeed(true, true, true, 0, 2, ref sl4);
        int sl5 = 4; int n5 = AISmeltRules.WalkTakeNeed(true, false, false, 0, 0, ref sl5);
        int sl6 = 5; int n6 = AISmeltRules.WalkTakeNeed(false, false, false, 0, 0, ref sl6);
        Program.Check(n1 == -1 && sl == 5 && n2 == 11 && sl2 == 9 && n3 == -1 && n4 == 6 && n5 == 4 && n6 == -1,
            $"WalkTakeNeed rules ({n1},{n2},{n3},{n4},{n5},{n6})");
    }

    public static void RunRememberedWays()
    {
        var me = new GatherWayTests.Here(); me.M.B = (0, 0); var mem = new AIWayMemory();
        mem.NotePlanNone(me, 10, 0, "도구 부족 벽 43개(감소 54)", "dig:10,0", null, true, 1);
        mem.NotePlanNone(me, 12, 0, "가는 길 없음", "dig:12,0", null, true, 1);
        WayFail Rec(int x, int y) => mem.PlanNoneOut(me, x, y, true, out var r) ? r : null;
        var all = new List<RememberedWayJob.Cand>();
        foreach (var x in new[] { 10, 11, 12, 13 }) all.Add(new RememberedWayJob.Cand { X = x, Y = 0, Vein = x, Seen = "1분 전" });
        var cands = RememberedWayJob.Begin(all, (x, y) => x == 11, Rec, me.Unix + 90, out var skipped);
        bool one = cands.Count == 1 && cands[0].X == 13 && skipped.Count == 2 && skipped[0].X == 10;
        var none = RememberedWayJob.Begin(all.GetRange(0, 3), (x, y) => x == 11, Rec, me.Unix + 90, out var sk2);
        var job = new RememberedWayJob(none, 200, 1f, sk2);
        Program.Check(one && none.Count == 0 && job.Done && !job.Result.Found && job.Result.Why == "기억한 광석 2곳 모두 길 없음(가장 가까운 (10,0): 도구 부족 벽 43개(감소 54), 1분 전)",
            $"K1L remembered-ways skip: two ores with a way not found and one in the explosive table — one candidate, two passed over; none left — the words say them: {job.Result.Why}");
        mem.NoteTripStop(me, (13, 0), (5, 0), (8, 0), 5, "구간 4개를 갔으나 가까워지지 않음", "k");
        var none2 = RememberedWayJob.Begin(all, (x, y) => x == 11, Rec, me.Unix + 90, out var sk3);
        string w2 = new RememberedWayJob(none2, 200, 1f, sk3).Result.Why;
        Program.Check(none2.Count == 0 && sk3.Count == 3 && w2 == "기억한 광석 3곳 모두 갈 수 없음(길 못 찾음 2곳, 먼 길 구간 이동 멈춤 1곳; 가장 가까운 (10,0): 도구 부족 벽 43개(감소 54), 1분 전)",
            "K1L remembered-ways skip: a far walk's stop among the ores passed over is no '길 없음' — '갈 수 없음' with the counts: " + w2);
        Program.Check(RememberedWayJob.EndOf(WayPlanSays.None, false) == CraftWayEnd.NotePlanNone && RememberedWayJob.EndOf(WayPlanSays.None, true) == CraftWayEnd.NotePlanNone
            && RememberedWayJob.EndOf(WayPlanSays.Found, true) == CraftWayEnd.Explosive && RememberedWayJob.EndOf(WayPlanSays.Leg, true) == CraftWayEnd.Explosive
            && RememberedWayJob.EndOf(WayPlanSays.Found, false) == CraftWayEnd.Found && RememberedWayJob.EndOf(WayPlanSays.Leg, false) == CraftWayEnd.Leg,
            "K1L remembered-ways explosive: EndOf classifies None/Explosive/Found/Leg across all 6 branches");
        string gw = Src("AIBrain.GatherWays.cs");
        int saysAt = gw.IndexOf("var says = AIWayLayer.Memory.PlanResult(tile, plan, key, ref why);", StringComparison.Ordinal), riskAt = gw.IndexOf("string risk = AIWallRisk.RouteText(plan,", StringComparison.Ordinal);
        Program.Check(saysAt >= 0 && riskAt > saysAt && gw.Contains("if (says == WayPlanSays.None) plan = null;") && gw.Contains("switch (RememberedWayJob.EndOf(says, explosiveNoRound))")
            && gw.Contains("case CraftWayEnd.Explosive: mem.Explosive[key] = now + WayExplosiveSeconds; break;") && gw.Contains("default: AIWayLayer.Memory.Planned(tile, says, why, key); break;")
            && gw.Contains("job.Feed(c, plan != null,") && gw.Contains("var cands = RememberedWayJob.Begin(all,") && !gw.Contains("Dead") && !gw.Contains("planNull"),
            "K1L remembered-ways wiring: GatherWays asks plan answer first, routes explosive walls via EndOf, and chooses candidates via Begin");
    }

    static string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }
    public static void RunWiring()
    {
        string pl = Src("AIPlanner.cs"), ask = Src("AIPlanner.CraftAsk.cs"), place = Src("AIPlace.cs");
        string sr = Src("AIPlanner.StepResult.cs"), ended = Between(sr, "internal static void Settle(", "\n    }\n");
        int owed = ended.IndexOf("AIShare.OwedStoreEnded(S.Plan.Current, done);"), soft = ended.IndexOf("if (r.Path == StepPath.SoftFail) SoftSide(r);");
        int takeDone = ended.IndexOf("DoneSide(server, player, r, now, done);");
        Program.Check(owed >= 0 && soft > owed && takeDone > soft && Between(sr, "private static void DoneSide(", "\n    }\n").Contains("K1TakeDone(now);"),
            "K1L wiring: Settle runs OwedStoreEnded, SoftSide, DoneSide (closing K1 take wait)");
        string wait = Between(ask, "private static void TickSmeltWait(", "\n    }\n");
        int wt = wait.IndexOf("K1WayTick(server, player, now);"), col = wait.IndexOf("K1Collect(server, player, take,");
        Program.Check(wt > 0 && col > wt && wait.IndexOf("if (AIBrain.InCombatNow || _req != null) return;") < wt
            && ask.Contains("K1Ways.CellOf(me.x, me.z), now)") && ask.Contains("K1Ways.CellOf(me.x, me.z));") && ask.Contains("K1Rule.IsOre("),
            "K1L wiring: K1 ticks remembered-way reads before collecting facts, uses cell-scoped results, and calls K1Rule.IsOre");
        string ov = Between(place, "public static bool OverlapAt(", "\n    }\n");
        Program.Check(ov.Contains("ComponentType.ReadOnly<PlayerGhost>()") && ov.Contains("if (e == player) continue;") && ov.Contains("_stillBodies.Still(") && ov.Contains("if (still < StillBodies.StillSeconds) continue;"),
            "K1L wiring: B4 — OverlapAt counts another person standing still StillSeconds on the tile");
        string craftOf = Between(Src("AIPlanner.Materials.cs"), "PlanCraftCost CraftOf(string item, string where)", "crafts[k] = c; return c;");
        int note = craftOf.IndexOf("S._recipeSeen.Note(item, at, c);"), recall = craftOf.IndexOf("S._recipeSeen.Recall(item, at)"), est = craftOf.IndexOf("c.Estimated = true;");
        Program.Check(note > 0 && recall > note && est > recall && pl.Contains("S._recipeSeen.Clear();"),
            "K1L wiring: PlanWorldNow keeps real recipes at named stations and recalls before estimate; Reset clears them");
    }

    static void Check(bool ok, string what) => Program.Check(ok, what);
}
