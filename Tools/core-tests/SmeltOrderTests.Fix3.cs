// SORD 고침 1 (review-impl.md 중2 · 중3 · 하3, SIM3): the deferred owner's chest take as its answer to take it out (HEAD 결정), the pickup links
// per member (pruned, the oldest dead ones first over the cap), the pickup's take giving back only the order deposits' part, and the O-2 scene
// run through the book, the signals, the registry and the Core judge: who may use the deferred share before the answer, and after each answer.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunFix3() { LinksPerMember(); ChestTakeHold(); OrderCut(); Sim3(); Wiring7(); }

    // ---- 중3
    static void LinksPerMember()
    {
        var live = new HashSet<PlanStep>();
        var book = new SmeltOrderBook();
        var a = book.Pickups("Grok"); var b = book.Pickups("Claude");
        var keep = new PlanStep("take", Bar, 3, "chest:3,3"); live.Add(keep);
        a.Add(keep, F, Bar, s => live.Contains(s));
        for (int i = 0; i < SmeltPickLinks.Cap + 10; i++) b.Add(new PlanStep("take", Bar, 1, "chest:3,3"), F2, Bar, s => live.Contains(s));   // another member's many dead links
        var extra = new List<PlanStep>(); for (int i = 0; i < SmeltPickLinks.Cap + 5; i++) { var s = new PlanStep("take", Iron, 1, "chest:3,3"); extra.Add(s); a.Add(s, F, Iron, x => live.Contains(x)); }
        Program.Check(a.TryGet(keep, out var l) && l.station == F && a.Count == SmeltPickLinks.Cap && b.Count == SmeltPickLinks.Cap && !a.TryGet(extra[0], out _) && a.TryGet(extra[extra.Count - 1], out _),
            $"SORD-FIX3 (중3) over the cap the oldest dead links go first, a live one never (mine kept after {SmeltPickLinks.Cap + 5} more); another member's links are its own ({b.Count})");
        foreach (var s in extra) live.Add(s);
        for (int i = 0; i < 10; i++) { var s = new PlanStep("take", Iron, 1, "chest:3,3"); live.Add(s); a.Add(s, F, Iron, x => live.Contains(x)); }
        Program.Check(a.Count > SmeltPickLinks.Cap && a.TryGet(keep, out _), "SORD-FIX3 (중3) live links are never dropped for the cap (it may be passed)");
        live.Clear(); live.Add(keep); int gone = a.Prune(s => live.Contains(s));
        Program.Check(gone > 0 && a.Count == 1 && a.TryGet(keep, out _), $"SORD-FIX3 (중3) the links of steps that ended or left the plan go ({gone}); the live pickup stays");
    }

    // ---- 중2: my chest take of a result with a moved share open holds it
    static void ChestTakeHold()
    {
        var b = new SmeltOrderBook(); var e = b.NotePut("Grok", F, Bar, Ore, 10, 0); e.Moved = 10;
        var chestTake = new PlanStep("take", Bar, 10, "chest:3,3"); var other = new PlanStep("take", Iron, 2, "chest:3,3"); var noChest = new PlanStep("take", Bar, 2);
        var o1 = SmeltOrderChestTake.Of(chestTake, b.LinesOf("Grok")); var o2 = SmeltOrderChestTake.Of(other, b.LinesOf("Grok")); var o3 = SmeltOrderChestTake.Of(noChest, b.LinesOf("Grok"));
        var s = SmeltOrderRules.Signal("Grok", new List<PlanStep> { chestTake }, 0, b.LinesOf("Grok"), null, st => SmeltOrderChestTake.Of(st, b.LinesOf("Grok")), null, null);
        e.PickedUp = 10; var o4 = SmeltOrderChestTake.Of(chestTake, b.LinesOf("Grok"));
        Program.Check(o1.HasValue && o1.Value.station == F && !o2.HasValue && !o3.HasValue && s.Picks.Contains(SmeltOrderBook.KeyOf(F, Bar)) && s.Keep.Contains(Bar) && s.Holds.Count == 0 && !o4.HasValue,
            "SORD-FIX3 (중2) my chest take of that result is a pickup hold while its moved share is open (Keep); another item, no chest, or nothing open: none");
    }

    // ---- 하3: the pickup's take gives the book back only what came off the order deposits
    static void OrderCut()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 2, "Claude", ChestK, "old", 0, from: F); r.AddOwed("ChatGPT", Bar, 3, "Claude", ChestK, "order", 0, from: F, fromOrder: true);
        r.StoreConfirmed("ChatGPT", Bar, 5, ChestK, true, 50);
        int all = r.TakeConfirmed("Claude", Bar, 5, ChestK, true, out int oc);
        Program.Check(all == 5 && oc == 3, $"SORD-FIX3 (하3) a pickup took 5 (3 order, 2 old deposits): the book's moved share goes back by {oc}, not {all}");
    }

    // ---- SIM3 (O-2): Claude 17 first, Grok 10 after and deferred (its hold), Gemini has no share. Each stage reads Gemini's usable count.
    sealed class O2
    {
        public SmeltOrderBook B = new SmeltOrderBook(); public ShareRegistry R = new ShareRegistry(); public SmeltPickLinks GrokLinks => B.Pickups("Grok");
        public List<PlanStep> GrokPlan = new List<PlanStep>(); public int GrokIndex; public int ChestN; public string Note = "";
        public Func<SmeltOrderEntry, SmeltLineState> State => e => B.StateOf(e, m => true);
        public void Signal(string who, List<PlanStep> plan, int index, string here)
            => B.Signals[who] = SmeltOrderRules.Signal(who, plan, index, B.LinesOf(who), B.HoldsOf(who), s => who == "Grok" && GrokLinks.TryGet(s, out var l) ? l : SmeltOrderChestTake.Of(s, B.LinesOf(who)), here, here == null ? null : Bar);
        public SharePublish PubGrok(long ms) { Signal("Grok", GrokPlan, GrokIndex, null); var p = new SharePublish { Member = "Grok", Source = "llm:grok", Keep = new HashSet<string>(B.Signals["Grok"].Keep) }; R.Publish(p, ms); foreach (var it in p.Released) B.CloseMoved("Grok", it); return p; }
        public int GeminiUsable(long ms) { var st = StockChest(ChestN); return R.Count("Gemini", Bar, st, ms).UsableNow; }
    }
    static O2 O2Scene()
    {
        var s = new O2();
        s.B.NotePut("Claude", F, Bar, Ore, 17, 0); s.B.NotePut("Grok", F, Bar, Ore, 10, 1000);
        s.B.OpenHold("Grok", F, Bar, 2000);   // K1Defer
        s.Signal("Claude", new List<PlanStep> { Take(Bar, F) }, 0, F); s.PubGrok(2000);
        s.R.Publish(new SharePublish { Member = "Claude", Source = "llm:claude", Keep = new HashSet<string> { Bar } }, 2000);
        // Claude takes its 17 as they come; Gemini never may take Grok's (all 27 out: Grok's 10 left in the output)
        int got = 0, othersTaken = 0, geminiTakeable = 0; const double piece = 7.3;
        for (double t = 0.5; t <= 27 * piece + 1; t += 0.5)
        {
            int done = Math.Min(27, (int)Math.Floor(t / piece)), outN = done - got, inN = 27 - done;
            var c = s.B.Allocate(F, Bar, outN, inN, "Claude", 0, null, s.State);
            if (c.MineNow > 0) { var w = s.B.NoteTake("Claude", F, Bar, c.MineNow, c.MineNow, outN, inN, s.State); othersTaken += w.MineFreed + w.MovedAll + w.Freed; got += w.Mine; }
            var g = s.B.Allocate(F, Bar, done - got, inN, "Gemini", 0, null, s.State);
            geminiTakeable += AIShareClaims.TakeableMine(done - got, g.OthersNow, g.PublicNow, g.MineNow);
        }
        s.Note = $"Claude got {got}, took of others {othersTaken}, Gemini takeable summed {geminiTakeable}";
        if (got != 17 || othersTaken != 0 || geminiTakeable != 0) s.Note = "BAD " + s.Note;
        // Claude's next put (IronBar) finds Grok's 10 in the output: Grok is away → cleared at once, moved for Grok as sent, deposited
        s.Signal("Claude", new List<PlanStep>(), 0, null);
        var ca = s.B.Allocate(F, Bar, 10, 0, "Claude", 0, null, s.State);
        var took = s.B.NoteTake("Claude", F, Bar, 10, 0, 10, 0, s.State, plan: SmeltOrderPlan.Deposit(ca, "Claude", 0, 10, false));
        foreach (var (who, n) in took.Moved) s.R.AddOwed("Claude", Bar, n, who, ChestK, "order", 3000, from: F, fromOrder: true);
        s.R.StoreConfirmed("Claude", Bar, 10, ChestK, true, 4000); s.ChestN = 10;
        return s;
    }
    static void Sim3()
    {
        // before the answer: the chest share is Grok's (Gemini 0)
        var a = O2Scene(); a.PubGrok(5000);
        int before = a.GeminiUsable(5000);
        Program.Check(!a.Note.StartsWith("BAD") && before == 0 && a.R.DepositFor("Grok").Count == 1 && a.B.MovedOpenOf("Grok", F, Bar) == 10,
            $"SORD-SIM3 O-2: {a.Note}; Claude's clear moved Grok's 10 into a chest as Grok's — before Grok answers Gemini may use {before}");
        // (가) Grok answers 'not taking it' (keep): the hold closes → public at once
        a.B.CloseHolds("Grok", null); var pa = a.PubGrok(6000);
        Program.Check(pa.Released.Contains(Bar) && a.GeminiUsable(6000) == 10 && a.B.MovedOpenOf("Grok", F, Bar) == 0, $"SORD-SIM3 (가) Grok answers keep with no take: public at once (Gemini may use {a.GeminiUsable(6000)})");
        // (나) Grok answers set [smelt take]: the hold closes, its take holds it; the take ends Done(옮겨짐) → a pickup step holds it until it took them
        var b = O2Scene(); b.PubGrok(5000);
        var take = Take(Bar, F); b.GrokPlan = new List<PlanStep> { take }; b.GrokIndex = 0; b.B.CloseHolds("Grok", null);
        bool heldByTake = b.PubGrok(6000).Released.Count == 0 && b.GeminiUsable(6000) == 0;
        var dep = b.R.OrderDeposits("Grok", Bar, StockChest(10), F);
        var end = SmeltOrderBackJudge.Judge(b.B.MovedOpenOf("Grok", F, Bar), dep, b.R.OrderOwedFor("Grok", Bar, F), b.B.LeftOf("Grok", F, Bar), true, 0, true, new SmeltZeroWatch(), "g", 6000);
        var pick = new PlanStep("take", Bar, end.Steps.Count > 0 ? end.Steps[0].n : 0, "chest:3,3");
        b.GrokPlan = new List<PlanStep> { take, pick }; b.GrokIndex = 1; b.GrokLinks.Add(pick, F, Bar);
        bool heldByPick = b.PubGrok(7000).Released.Count == 0 && b.GeminiUsable(7000) == 0;
        int all = b.R.TakeConfirmed("Grok", Bar, 10, ChestK, true, out int oc); b.B.PickedUp("Grok", F, Bar, oc); b.ChestN = 0; b.GrokIndex = 2;
        var pb = b.PubGrok(8000);
        Program.Check(heldByTake && end.End == SmeltBackEnd.Moved && pick.Count == 10 && heldByPick && oc == 10 && b.B.MovedOpenOf("Grok", F, Bar) == 0 && pb.Released.Count == 0,
            $"SORD-SIM3 (나) Grok answers set with a smelt take: held by the take, then Done(옮겨짐) → a pickup of {pick.Count} holds it until Grok takes them all (Gemini 0 throughout)");
        // (다) Grok answers set [take CopperBar 10 chest:…] (HEAD 결정 중2): held while that step is ahead; it takes them (pickup order)
        var c = O2Scene(); c.PubGrok(5000);
        var chestTake = new PlanStep("take", Bar, 10, "chest:3,3"); c.GrokPlan = new List<PlanStep> { chestTake }; c.GrokIndex = 0; c.B.CloseHolds("Grok", null);
        var pc = c.PubGrok(6000); int gc = c.GeminiUsable(6000);
        c.R.TakeConfirmed("Grok", Bar, 10, ChestK, true, out int oc2); c.B.PickedUp("Grok", F, Bar, oc2); c.ChestN = 0; c.GrokIndex = 1;
        Program.Check(pc.Released.Count == 0 && gc == 0 && oc2 == 10 && c.B.MovedOpenOf("Grok", F, Bar) == 0, $"SORD-SIM3 (다) Grok answers with a chest take of it: still Grok's while that step is ahead (Gemini {gc}); its take uses the reservation");
        // (다') that chest take left the plan before it ran (a new plan without it): public at once
        var d = O2Scene(); d.PubGrok(5000);
        d.GrokPlan = new List<PlanStep> { new PlanStep("take", Bar, 10, "chest:3,3") }; d.GrokIndex = 0; d.B.CloseHolds("Grok", null); d.PubGrok(6000);
        d.GrokPlan = new List<PlanStep> { new PlanStep("craft", "CopperPickaxe", 1) }; var pd = d.PubGrok(7000);
        Program.Check(pd.Released.Contains(Bar) && d.GeminiUsable(7000) == 10, "SORD-SIM3 (다') the chest take left the plan before it ran: public at once");
        // (라) Grok answers ask (a question): the hold stays (HEAD 결정) — still Grok's
        var e = O2Scene(); e.PubGrok(5000); var pe = e.PubGrok(6000);
        Program.Check(pe.Released.Count == 0 && e.GeminiUsable(6000) == 0 && e.B.HoldsOf("Grok").Count == 1, "SORD-SIM3 (라) ask / no answer yet: the deferred hold stays, the share Grok's");
    }

    static void Wiring7()
    {
        var so = Src("AIShare.SmeltOrder.cs"); var sh = Src("AIShare.Deposits.cs"); var pso = Src("AIPlanner.SmeltOrder.cs");
        Program.Check(so.Contains(".Prune(_liveStep);") && so.Contains("return SmeltOrderOn ? SmeltOrderChestTake.Of(s, myLines) : null;") && so.Contains("_pickupOf = s => PickupOf(s, _sigLines);")
            && sh.Contains("PickupNow(item.ToString(), out pst, out pout, false);") && sh.Contains("Order.PickedUp(AIAgent.Cur.Name, pst, pout, orderCut);")
            && Src("Core/AIReportWorld.cs").Contains("smelt take나 그 몫이 든 상자에서 take로 꺼내기로 답하면"),
            "SORD-FIX3 wiring: links per member (pruned every tick, gone with the member), the chest take as a pickup hold and its take's order, the book given back by the order part, the hold line says the chest take keeps it");
    }
}
