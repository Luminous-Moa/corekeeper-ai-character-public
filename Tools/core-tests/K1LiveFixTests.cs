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
        var gives = AIPlanQueue.Salvage(new List<PlanStep> { craft2, give }, bag, to => true, null, null, take, new List<PlanStep> { new PlanStep("craft", "CopperMiningPick", 1), put }, pre);
        var keeps = AIPlanQueue.IdleKeeps(gives);
        Program.Check(gives.Count == 1 && gives[0].Outcome == SalvageOutcome.Kept && gives[0].Why.StartsWith(AIPlanQueue.NotMadeHead) && keeps.Count == 1 && ReferenceEquals(keeps[0], give),
            $"K1L B1: the give-first keeps the pickaxe from before the plan ({gives[0].Result}) — and that give step is one the idle work leaves too");
        var unseen = AIPlanQueue.Salvage(new List<PlanStep> { new PlanStep("give", "Wood", 3, "Luminous") }, new Dictionary<string, int> { ["Wood"] = 5 }, to => false);
        Program.Check(unseen[0].Outcome == SalvageOutcome.Kept && AIPlanQueue.IdleKeeps(unseen).Count == 0, "K1L B1: a give kept only because the recipient is out of view stays the idle work's (it gives when they come into view)");
        var made = AIPlanQueue.Salvage(new List<PlanStep> { craft2, give }, new Dictionary<string, int> { ["CopperMiningPick"] = 2 }, to => true, null, null, take, null, pre);
        Program.Check(made[0].Outcome == SalvageOutcome.Pending && made[0].Count == 1 && AIPlanQueue.IdleKeeps(made).Count == 0, "K1L B1: what the plan did make (2 − 1 before) is given first as before; nothing kept from the idle work");
        Program.Check(AIPlanQueue.IdleKeeps(null).Count == 0, "K1L B1: no gives → nothing");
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

    // 검수 review-k3 G3: the new hooks' wiring, read from the sources (moved or dropped, these fail)
    static string Src(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static string Between(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); if (i < 0) return ""; int j = s.IndexOf(b, i + a.Length, StringComparison.Ordinal); return j < 0 ? s.Substring(i) : s.Substring(i, j - i); }
    public static void RunWiring()
    {
        string pl = Src("AIPlanner.cs"), k3 = Src("AIPlanner.CraftK3.cs"), ask = Src("AIPlanner.CraftAsk.cs"), place = Src("AIPlace.cs");
        string ended = Between(pl, "public static void OnGoalEnded(", "\n    }\n");
        int salv = ended.IndexOf("if (S.Plan.Salvaging) { bool given"), stepEnded = ended.IndexOf("if (K3StepEnded(server, player, done, trigger, goalText, why)) return;"), takeDone = ended.IndexOf("if (done) K1TakeDone(Time.realtimeSinceStartup);");
        int soft = ended.IndexOf("if (AIPlanShare.Soft(kind)) { SoftSkip(server, player, S.Plan.Current, kind, $\"{trigger}: {why}\"); return; }"), blocked = ended.IndexOf("if (K3Blocked(server, player, trigger, goalText, why, source)) return;"), trySalv = ended.IndexOf("if (TrySalvage(server, player, $\"{goalText}: {why}\", trigger, ev,");
        Program.Check(salv > 0 && stepEnded > salv && takeDone > stepEnded && soft > takeDone && blocked > soft && trySalv > blocked,
            "K3 wiring: OnGoalEnded — the K3 step's end after the give-first check, the K1 take wait closed on a done end, K3Blocked after the soft skip and before the give-first");
        string tick = Between(pl, "public static void Tick(World server, Entity player, float now)", "TickGear(server, player, now);");
        int kt = tick.IndexOf("K3Tick(server, player, now);"), orphan = tick.IndexOf("AIPlanRules.PlanOrphaned(");
        Program.Check(kt > 0 && orphan > kt && tick.Contains("S.Plan.Source) && !K3Waiting)") && tick.Contains("else if (K3Orphaned(server, player)) { }")
            && tick.IndexOf("else if (K3Orphaned(server, player)) { }") < tick.IndexOf("lost its goal outside the plan; the rest stops"),
            "K3 wiring: Tick — K3Tick before the orphan check, the plan not orphaned while the way is read (!K3Waiting), a K3 step that lost its goal passed over before the stop branch (G4)");
        string idle = Between(pl, "private static void IdleStart(", "\n    }\n"), trys = Between(pl, "private static bool TrySalvage(", "\n    }\n");
        Program.Check(idle.Contains("if (S._salvNotMade.Contains(st))") && trys.IndexOf("AIPlanQueue.IdleKeeps(gives)") > 0 && trys.IndexOf("AIPlanQueue.IdleKeeps(gives)") < trys.IndexOf("S.Plan.BeginSalvage(")
            && pl.Contains("S._salvNotMade.Clear();"), "K3 wiring: B1 — TrySalvage notes the kept-as-not-made gives before BeginSalvage, IdleStart leaves them, Reset clears");
        string apply = Between(k3, "private static bool K3Apply(", "\n    }\n");
        int seen = apply.IndexOf("K3Flow.ShareSeen(g, S._shareBefore);"), share = apply.IndexOf("ShareBeforeStep(server, player, g, true);"), start = apply.IndexOf("StartCurrentStep(server, player, now);"), rep = apply.IndexOf("Report(server, player, trigger);");
        Program.Check(seen > 0 && share > seen && start > share && rep > start && apply.Contains("S._c5Used.Remove(st);"),
            "K3 wiring: K3Apply — the deposit only (done first, its own turn marked), then the start, then the goal_stalled report; C5 let run again for the blocked step");
        string coll = Between(k3, "private static K3Facts K3Collect(", "\n    }\n");
        Program.Check(coll.Contains("K3Share.Extra(w, t.Item, f.SharedItemAll)") && coll.Contains("K3Owed);") && Between(k3, "private static void K3Tick(", "\n    }\n").Contains("AIBrain.StepRememberedWay(server, player, j)"),
            "K3 wiring: K3Collect counts only the shared stock the walk could not (S1) and leaves out what I owe (A2); K3Tick reads one plan a tick");
        string wait = Between(ask, "private static void TickSmeltWait(", "\n    }\n");
        int wt = wait.IndexOf("K1WayTick(server, player, now);"), col = wait.IndexOf("K1Collect(server, player, take,");
        Program.Check(wt > 0 && col > wt && wait.IndexOf("if (AIBrain.InCombatNow || _req != null) return;") < wt && ask.Contains("K1Ways.CellOf(me.x, me.z), now)") && ask.Contains("K1Ways.CellOf(me.x, me.z));"),
            "K3 wiring: K1 — the way read one step per 2 s tick before the facts (not in a fight or with a report on the way), its result used only at this cell and lately (G2)");
        string ov = Between(place, "public static bool OverlapAt(", "\n    }\n");
        Program.Check(ov.Contains("ComponentType.ReadOnly<PlayerGhost>()") && ov.Contains("if (e == player) continue;") && ov.Contains("_stillBodies.Still(") && ov.Contains("if (still < StillBodies.StillSeconds) continue;"),
            "K3 wiring: B4 — OverlapAt counts another person standing still StillSeconds on the tile (not the member placing)");
    }

    static void Check(bool ok, string what) => Program.Check(ok, what);
}
