// SORD (commit 3, 옮기기 · 막힘 · 예약 풀림): the order book's moves into a chest for the owner (FromOrder owed → DepositFor, kept apart from
// the old deposits), the reservation released by the owner's Keep, a member that left, the herewait before a clear, the put step's deposit,
// the deferred hold and the answers that take it off, and the off switch for each of these places.
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunMove() { Keys(); Release(); Clear(); Away(); Sim2(); Wait2(); Holds(); Off3(); }
    const string Chest = "chest:Chest@3,3";

    // ---- SORD-KEY · SORD-OWED (중5 · 하1)
    static void Keys()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 3, "Claude", Chest, "old", 0, from: F);
        r.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        r.AddOwed("ChatGPT", Bar, 1, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        var rows = r.Owed("ChatGPT"); var sum = r.OwedSummed("ChatGPT");
        Program.Check(rows.Count == 2 && rows.Exists(o => o.FromOrder && o.Count == 3) && rows.Exists(o => !o.FromOrder && o.Count == 3) && sum.Count == 2 && sum.Exists(o => o.FromOrder),
            "SORD-KEY AddOwed / OwedSummed: an order move for Claude stays its own row beside the old owed for Claude (the words show it apart)");
        // StoreConfirmed: the order move first (even after a smaller rank), its DepositFor kept apart from the old one in the same chest
        r.AddOwed("ChatGPT", Bar, 2, "", Chest, "surplus", 0, from: F);
        int done = r.StoreConfirmed("ChatGPT", Bar, 4, Chest, true, 100);   // one base rank (고침 1 하6: the base rank comes first, SORD-FIX4)
        var dep = r.DepositFor("Claude");
        Program.Check(done == 4 && dep.Count == 2 && dep.Exists(d => d.FromOrder && d.Count == 3) && dep.Exists(d => !d.FromOrder && d.Count == 1),
            $"SORD-OWED StoreConfirmed puts the order move (FromOrder ForMember) first within a base rank: 3 → an order DepositFor, then 1 of the old → an old DepositFor ({dep.Count} rows)");
        // TakeConfirmed: a pickup takes the order deposit first, any other take the old one first
        var t1 = Reg2(); t1.TakeConfirmed("Claude", Bar, 1, Chest); var a1 = t1.DepositFor("Claude");
        var t2 = Reg2(); t2.TakeConfirmed("Claude", Bar, 1, Chest, pickup: true); var a2 = t2.DepositFor("Claude");
        Program.Check(a1.Find(d => !d.FromOrder).Count == 1 && a1.Find(d => d.FromOrder).Count == 3 && a2.Find(d => d.FromOrder).Count == 2 && a2.Find(d => !d.FromOrder).Count == 2,
            "SORD-KEY TakeConfirmed: a pickup step's take shrinks the order deposit first, any other take the old one first");
        // Publish: the old deposit by the draws (RawDraw 0 → gone), the order deposit by Keep
        var p1 = Reg2(); var pub = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string> { Bar } }; p1.Publish(pub, 0);
        var b1 = p1.DepositFor("Claude");
        Program.Check(b1.Count == 1 && b1[0].FromOrder && pub.Released.Count == 0, "SORD-KEY with Keep holding the item: the old deposit goes by the draws rule (none drawn), the order deposit stays");
        var p2 = Reg2(); var pub2 = new SharePublish { Member = "Claude", Source = "s" }; p2.Publish(pub2, 0);
        Program.Check(p2.DepositFor("Claude").Count == 0 && pub2.Released.Count == 0, "SORD-KEY off (Keep null): both go by the old draws rule (on → off: the order deposits are let go as before)");
        Program.Check(AIShareBoard.OwedText(new[] { new ShareOwed { Item = Bar, Count = 2, ForMember = "Claude", From = F, FromOrder = true } }) == $"{Bar} 2(Claude)({F}에서 옮김)" && Src("AIShare.cs").Contains("Keep = OrderKeep() };"), "SORD-OWED the owed words say '(F에서 옮김)'; the publish carries Keep");
    }
    static ShareRegistry Reg2()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "old", 0, from: F); r.AddOwed("ChatGPT", Bar, 3, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        r.StoreConfirmed("ChatGPT", Bar, 5, Chest, true, 50);
        return r;
    }

    // ---- SORD-REL (4-7, registry and book): Keep releases at once, a member that left, TTL as before
    static void Release()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F, fromOrder: true); r.AddOwed("ChatGPT", Bar, 3, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        r.StoreConfirmed("ChatGPT", Bar, 3, Chest, true, 10);   // 3 in the chest for Claude, 2 still in ChatGPT's bag
        r.AddOwed("Gemini", Bar, 1, "Claude", Chest, "old", 0, from: F);
        var keep = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string> { Bar }, RawDraw = new Dictionary<string, int> { [Bar] = 0 } };
        r.Publish(keep, 0);
        bool kept = r.DepositFor("Claude").Count == 1 && r.OwedForOthers("ChatGPT", Bar) == 2;
        var drop = new SharePublish { Member = "Claude", Source = "s2", Keep = new HashSet<string>() }; r.Publish(drop, 1000);
        var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 5, 0); b.Lines(F, Bar)[0].Moved = 5;
        int closed = 0; foreach (var it in drop.Released) closed += b.CloseMoved("Claude", it);
        Program.Check(kept && r.DepositFor("Claude").Count == 0 && r.OwedForOthers("ChatGPT", Bar) == 0 && r.OwedCount("ChatGPT", Bar) == 2 && r.OwedForOthers("Gemini", Bar) == 1
            && drop.Released.Contains(Bar) && closed == 5 && b.Lines(F, Bar).Count == 0,
            "SORD-REL Keep holds the item: the chest share and the bag share stay Claude's; out of Keep: both public at once (chest: gone, bag: surplus), the book's moved share closed; an old owed untouched");
        // a member that left: on — what others carry for it is surplus; off — as before (its deposits go, the owed for it stays its)
        var w1 = new ShareRegistry(); w1.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, fromOrder: true); w1.Withdraw("Claude", true);
        var w0 = new ShareRegistry(); w0.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0); w0.Withdraw("Claude", false);
        Program.Check(w1.OwedForOthers("ChatGPT", Bar) == 0 && w1.OwedCount("ChatGPT", Bar) == 2 && w0.OwedForOthers("ChatGPT", Bar) == 2, "SORD-REL a member that left: on, its carried share is surplus; off, as before");
        // TTL: as before (the owed becomes surplus, the deposits go)
        var e = new ShareRegistry(); e.Publish(new SharePublish { Member = "Claude", Source = "s" }, 0); e.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, fromOrder: true);
        e.Expire((long)(AIShareRules.TtlSeconds * 1000f) + 10);
        Program.Check(e.OwedForOthers("ChatGPT", Bar) == 0, "SORD-REL TTL as before");
    }

    // ---- SORD-CLR (꼭2 · 꼭3 · 중1): a clear of an Away share → Moved → the owner's reservation; a clear's public part → the claims (no backed share)
    static void Clear()
    {
        var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 3, 0); b.NotePut("Gemini", F, Bar, Ore, 2, 1000);
        var st = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away };
        var reg = new ShareRegistry();
        var cp = new SharePublish { Member = "Claude", Source = "s" }; cp.Backed.Add(new ShareBacked { Item = Bar, Where = F, Count = 5, Now = 5 }); reg.Publish(cp, 0);   // the old composition: Claude's published Now covered the whole output
        var took = b.NoteTake("ChatGPT", F, Bar, 5, 0, 5, 0, States(b, st));
        foreach (var (who, n) in took.Moved) reg.AddOwed("ChatGPT", Bar, n, who, Chest, "order", 0, from: F, fromOrder: true);   // AIShare.NoteOwedOrder
        foreach (var (who, n) in reg.DepositOwners("ChatGPT", Bar, took.Freed + took.UnknownDeposit, F, false)) reg.AddOwed("ChatGPT", Bar, n, who, Chest, "pub", 0, from: F);
        var old = new ShareRegistry(); old.Publish(cp, 0); var oldOwners = old.DepositOwners("ChatGPT", Bar, 5, F, true);
        Program.Check(took.MovedAll == 3 && took.Freed == 2 && reg.Owed("ChatGPT").Find(o => o.ForMember == "Claude" && o.FromOrder).Count == 3 && reg.Owed("ChatGPT").Find(o => o.ForMember == "").Count == 2
            && oldOwners.Exists(o => o.Member == "Claude" && o.N == 5),
            "SORD-CLR a clear of an Away share: Claude's 3 → its reservation (FromOrder); Gemini's public 2 → surplus, not Claude's (꼭3; the old way gave Claude all 5)");
        var sm = Src("AISmelt.cs");
        int put = sm.IndexOf("if (g.mode == \"put\")\n        {\n            var r = k == null ? null : Recipe(server, k.id, g.item);");
        Program.Check(put > 0 && sm.IndexOf("if (AIShare.SmeltOrderOn && sp.owedItems.Count > 0)", put) > put && sm.IndexOf("AIShare.MarkStepOwed(sp.owedItems, k?.key);", put) > put,
            "SORD-CLR (꼭2) on: a put step that cleared beyond my share marks it owed — the deposit step goes in right after the put (off: as before)");
        Program.Check(sm.Contains("if (clear == \"output\" && HereWaitFor(w, p, k, x, v, outIdx, out var hw, out hereToo)) { res.Add(hw); return res; }")
            && sm.Contains("if (HereWaitFor(w, p, k, cx, v, outIdx, out var hw, out bool hereToo)) res.Add(hw);")
            && sm.Contains("ClearCandidate(w, p, k, cx, outIdx, \"출력 칸\", $\"다른 결과물이 {output} 가공을 막음\", hereToo)")
            && sm.Contains("var took = OrderConfirmed(x, units, received, x.Mine >= 0 ? Math.Min(received, x.Mine) : received, after, x.HereToo);"),
            "SORD-CLR (중1) the herewait before a clear in the put step and in the take step (D6 scene: another result blocks mine); after it the clear moves the Here share too");
        // a clear after the wait: the Here line is moved (its owner's reservation), never freed
        var h = new SmeltOrderBook(); h.NotePut("Claude", F, Bar, Ore, 3, 0);
        var hw = h.NoteTake("ChatGPT", F, Bar, 3, 0, 3, 0, States(h, new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Here }), hereToo: true);
        var hn = new SmeltOrderBook(); hn.NotePut("Claude", F, Bar, Ore, 3, 0);
        var hx = hn.NoteTake("ChatGPT", F, Bar, 3, 0, 3, 0, States(hn, new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Here }));
        Program.Check(hw.MovedAll == 3 && hx.MovedAll == 0 && hx.UnknownDeposit == 3, "SORD-CLR the clear after the 30 s wait moves the Here share for its owner; before it, the book never writes a Here line");
    }

    // ---- SORD-AWAY: no take that only moves; no chest — the Away share stays; the mover may not use what it carries for the owner
    static void Away()
    {
        // ChatGPT's own 0 here (all Claude's, Away): SplitTake moves nothing (B5)
        var s0 = AIShareClaims.SplitTake(3, 99, 2, 0, true, 0, 0, true, 9999, 0);
        // ChatGPT's last 1 out with Claude's Away 3 behind it in the output: finishes, deposits the 3 (Here only kept out)
        var s1 = AIShareClaims.SplitTake(4, 99, 1, 0, true, 1, 0, true, 9999, 0);
        var s2 = AIShareClaims.SplitTake(4, 99, 1, 0, true, 1, 0, true, 0, 0);   // no chest: only mine
        var s3 = AIShareClaims.SplitTake(4, 99, 1, 0, true, 1, 0, true, 9999, 3);   // off (Claude's 3 kept out as before) / Here
        var r = new ShareRegistry(); r.AddOwed("ChatGPT", Bar, 3, "Claude", Chest, "order", 0, fromOrder: true);
        Program.Check(s0.Total == 0 && s1.Mine == 1 && s1.Deposit == 3 && s2.Deposit == 0 && s3.Deposit == 0 && r.OwedForOthers("ChatGPT", Bar) == 3 && r.BagLessOwed("ChatGPT", Bar, 3) == 0,
            "SORD-AWAY no take only to move (mine 0 → nothing); my finishing take moves the Away share into a chest; no chest → it stays; the mover may not use it (owed for Claude)");
        var sm = Src("AISmelt.cs");
        Program.Check(sm.Contains("public int KeepOut => Order ? Math.Min(OthersNow, HereNow) : OthersNow;") && sm.Contains("inPlan, depOk ? DepositRoomAny : 0, t.KeepOut);") && sm.Contains("t.OutN, t.Takeable, room, t.KeepOut);"),
            "SORD-AWAY the take split (and its split again right before sending) keeps out only the Here share with the order on; off: every other's backed share as before");
    }

    // ---- SORD-SIM2 (판 0): Claude put 12 and is away (its take still in its plan); ChatGPT put 4 after and takes beside — it never waits for
    // Claude's bars as its own, and its finishing take moves Claude's bars out into a chest (Claude's reservation)
    static void Sim2()
    {
        var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 12, 0); b.NotePut("ChatGPT", F, Bar, Ore, 4, 1000);
        var st = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["ChatGPT"] = SmeltLineState.Here };
        int got = 0, moved = 0, takeableClaude = 0; double end = -1; const double piece = 7.3;
        for (double t = 0.5; t < 200 && got < 4; t += 0.5)
        {
            int done = Math.Min(16, (int)Math.Floor(t / piece)), outN = done - got - moved, inN = 16 - done;
            var a = b.Allocate(F, Bar, outN, inN, "ChatGPT", 0, null, States(b, st));
            int takeable = AIShareClaims.TakeableMine(outN, a.OthersNow, a.PublicNow, a.MineNow);
            if (takeable > a.MineNow) takeableClaude++;
            int comingMine = AIShareClaims.ComingMine(inN, a.PublicNow, a.PublicNow + a.PublicComing, a.MineComing, a.OthersComing);
            var sp = AIShareClaims.SplitTake(outN, 99, 4 - got, 0, true, takeable, comingMine, true, 9999, Math.Min(a.OthersNow, a.HereNow));
            if (sp.Mine > 0)
            {
                var w = b.NoteTake("ChatGPT", F, Bar, sp.Total, sp.Mine, outN, inN, States(b, st));
                got += w.Mine; moved += w.MovedAll; end = t;
            }
        }
        var line = b.Lines(F, Bar);
        Program.Check(got == 4 && moved == 12 && takeableClaude == 0 && end < 16 * piece + 1 && line.Count == 1 && line[0].Member == "Claude" && line[0].MovedOpen == 12,
            $"SORD-SIM2 Claude away: ChatGPT takes its own 4 only (never Claude's as its own: {takeableClaude}), and the finishing take moves Claude's 12 into a chest for it (moved {moved}, Claude's moved share open {line[0].MovedOpen}); ChatGPT ends at {end:0.0} s, its last bar");
    }

    // ---- SORD-WAIT2 (중2 · 중1): the waits' seconds, Stale, the ① rule lines
    static void Wait2()
    {
        Program.Check(SmeltOrderWait.Seconds(0, 0) == 10 && SmeltOrderWait.Seconds(0, 25000) == 5 && SmeltOrderWait.Seconds(0, 29500) == 1 && SmeltOrderWait.Seconds(0, 30000) == 0,
            "SORD-WAIT2 a wait choice is min(10 s, what is left of 30 s); 30 s over → 0 (clear / end)");
        var P = CraftScriptParams.Default;
        CraftRow R(string role, string key, string kind) => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = role };
        CraftFacts Fx(string mode) => new CraftFacts { Step = GoalKind.Smelt, Mode = mode, Now = 0, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };
        var put = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltHereWait, "smeltwait:herewait:1", "smeltwait") }, Fx("put"), P);
        var take = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltHereWait, "smeltwait:herewait:1", "smeltwait") }, Fx("take"), P);
        var pick = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltPickWait, "smeltwait:pickupwait:1", "smeltwait") }, Fx("take"), P);
        var conf = new CraftScriptState(1).Decide(new List<CraftRow> { R(CraftRole.SmeltWait, "smeltwait:confirm:1", "smeltwait") }, Fx("put"), P);
        Program.Check(put.Rule == "C2-주인기다림" && take.Rule == "C2-주인기다림" && pick.Rule == "C2-맡기기기다림" && conf.Rule == "C2-확인기다림" && !put.Blocked && !take.Blocked,
            $"SORD-WAIT2 the ① rule lines: herewait in a put / a take → C2-주인기다림, pickupwait → C2-맡기기기다림; the old wait rows as before ({put.Rule}, {take.Rule}, {pick.Rule}, {conf.Rule})");
        var sm = Src("AISmelt.cs"); var br = Src("AIBrain.CraftScript.cs");
        Program.Check(sm.Contains("if (c.kind == \"smeltwait\" && x.Mode == SmeltOrderWait.Here) return HereWaitStale(live.view, x);") && sm.Contains("return a.HereNow > 0 ? null : \"곁에서 꺼내던 주인이 떠났거나 다 꺼냄\";")
            && br.Contains("if (k == \"smeltwait\") return c.smelt?.Mode == SmeltOrderWait.Here ? CraftRole.SmeltHereWait : c.smelt?.Mode == SmeltOrderWait.Pickup ? CraftRole.SmeltPickWait : CraftRole.SmeltWait;"),
            "SORD-WAIT2 the herewait passes Stale while that share and its owner beside are there (30 s at most); the brain gives its row its own role only for these modes");
    }

    // ---- SORD-REL answers · SORD-DEF (중4 · 하2 · 하4)
    static void Holds()
    {
        var b = new SmeltOrderBook(); var h = b.OpenHold("Grok", F, Bar, 0); var h2 = b.OpenHold("Grok", F, Bar, 5);
        Program.Check(ReferenceEquals(h, h2) && b.HoldsOf("Grok").Count == 1 && b.CloseHolds("Grok", x => x.Told) == 0 && b.CloseHolds("Grok", null) == 1, "SORD-REL a hold per station and result; closing takes only the ones asked");
        var so = Src("AIPlanner.SmeltOrder.cs"); var ex = Src("AIExperience.cs"); var ov = Src("AIPlanner.SmeltOverlap.cs");
        var closers = AIPlannerCloser();
        Program.Check(closers.SetEquals(new[] { "keep", "hold", "hold-refuse", "set" }) && !closers.Contains("ask") && !closers.Contains("talk-only") && !closers.Contains("set-refused"),
            "SORD-REL (중4) keep / hold (refuse too) / set take the deferred hold off; ask, talk-only, a set refused all keep it (HEAD 결정: ask is no answer not to take it)");
        int pr = ex.IndexOf("public static void PlanResult(string result, int report");
        Program.Check(pr > 0 && ex.IndexOf("if (result == \"accepted\") { try { AIPlanner.SmeltHoldAfterAnswer(decision); }", pr) > pr && ex.IndexOf("if (result == \"accepted\") { try { AIPlanner.SmeltHoldAfterAnswer(decision); }", pr) < pr + 600
            && so.Contains("var told = AIShare.Order.HoldsOf(me).FindAll(h => h.Told);") && so.Contains("AIShare.OrderForce();"),
            "SORD-REL the answers taken (every one passes AIExperience.PlanResult: keep, ask, hold, the overlap keep, set; a limit not fixed has none) close only the holds that report said, and publish at that tick (Gate.Force)");
        Program.Check(ov.Contains("if (AIShare.SmeltOrderOn) { AIShare.Order.OpenHold(AIAgent.Cur.Name, station, output, (long)(nowU * 1000)); AIShare.OrderForce();")
            && Src("AIShare.SmeltOrder.cs").Contains("Order.HoldsOf(me, _sigHolds);") && Src("AIShare.SmeltOrder.cs").Contains("_sigHolds, _pickupOf, hereSt, hereOut, _sigSpare)"),
            "SORD-REL K1Defer opens the deferred hold (on only), and the hold is part of my signal (시설 보유 b)");
        Program.Check(ov.Contains("if (AIShare.SmeltOrderOn) rows.AddRange(OrderHoldRows(listedKeys));") && so.Contains("h.Told = true;") && so.Contains("if (left + moved <= 0)"),
            "SORD-DEF (하4) while a hold is open its smelt_deferred line goes on (after its batch ended too) and says it; a hold of nothing closes (impl.md 편차 4)");
    }
    static HashSet<string> AIPlannerCloser()
    {
        var so = Src("AIPlanner.SmeltOrder.cs");
        int i = so.IndexOf("OrderHoldClosers = new HashSet<string>(StringComparer.Ordinal) {"); var s = new HashSet<string>();
        if (i < 0) return s;
        int a = so.IndexOf('{', i + 60), z = so.IndexOf('}', a);
        foreach (var w in so.Substring(a + 1, z - a - 1).Split(',')) s.Add(w.Trim().Trim('"'));
        return s;
    }

    // ---- SORD-OFF (commit 3): the places of 10장 this commit adds
    static void Off3()
    {
        var sh = Src("AIShare.cs"); var so = Src("AIShare.SmeltOrder.cs"); var sm = Src("AISmelt.cs"); var pso = Src("AIPlanner.SmeltOrder.cs");
        var rows = new (string what, bool ok)[]
        {
            ("#6 NoteOwed", sm.Contains("owedBatch = AIShare.SmeltOrderOn && took != null ? AIShare.NoteOwedOrder(x.Output, took, x.Key, x.DepChest) : AIShare.NoteOwed(x.Output, owed, x.Key, x.DepChest, x.Mode == \"clear\");")),
            ("#7 · #7b herewait", sm.Contains("if (!AIShare.SmeltOrderOn || v == null || v.OutputN <= 0 || string.IsNullOrEmpty(v.OutputItem)) return false;")),
            ("#8 put GoalDone", sm.Contains("if (AIShare.SmeltOrderOn && sp.owedItems.Count > 0)")),
            ("#10 Publish (Keep null off)", so.Contains("private static HashSet<string> OrderKeep() => SmeltOrderOn && Order.Signals.TryGetValue(AIAgent.Cur.Name, out var s) ? new HashSet<string>(s.Keep, StringComparer.Ordinal) : null;")),
            ("#10b answers", pso.Contains("if (!AIShare.SmeltOrderOn || !OrderHoldClosers.Contains(decision ?? \"\")) return;")),
            ("#11 Withdraw", sh.Contains("Registry.Withdraw(member, SmeltOrderOn);")),
            ("#16 K1Defer hold", Src("AIPlanner.SmeltOverlap.cs").Contains("if (AIShare.SmeltOrderOn) { AIShare.Order.OpenHold(")),
            ("4-5 split", sm.Contains("public int KeepOut => Order ? Math.Min(OthersNow, HereNow) : OthersNow;")),
        };
        var bad = new List<string>(); foreach (var r in rows) if (!r.ok) bad.Add(r.what);
        Program.Check(bad.Count == 0, $"SORD-OFF every place of commit 3 is behind smeltorder (off = as before): {(bad.Count == 0 ? $"{rows.Length} places" : "missing " + string.Join(", ", bad))}");
        // the neutral places (10장 끝): with no FromOrder row the keys and orders are as before
        var r0 = new ShareRegistry(); r0.AddOwed("A", Bar, 2, "B", Chest, "", 0); r0.AddOwed("A", Bar, 3, "", Chest, "", 0); r0.AddOwed("A", Bar, 1, "B", Chest, "", 0);
        int n0 = r0.StoreConfirmed("A", Bar, 2, Chest, true, 0);
        Program.Check(r0.Owed("A").Count == 2 && n0 == 2 && r0.DepositFor("B").Count == 1 && r0.DepositFor("B")[0].Count == 2 && r0.OwedForOthers("A", Bar) == 1,
            "SORD-OFF neutral places: with no FromOrder row AddOwed merges, StoreConfirmed takes another's share first, as before");
    }
}
