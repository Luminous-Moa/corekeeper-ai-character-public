// SORD (commit 2, the read side): the line's state by the signals (SORD3), two members beside one furnace tick by tick on the book
// (SORD-SIM1), SmeltTakeFresh's othersNowPublished (SORD-FRESH), WaitModel's queue end with the order (SORD-WAIT), the words, and the
// off switch (SORD-OFF: every read branch behind AIShare.SmeltOrderOn; off = the values as before).
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunRead() { States(); Reuse(); Sim1(); Fresh(); WaitQueue(); Words(); Off2(); }

    static PlanStep Take(string item, string where) => new PlanStep("smelt", item, 0, where, mode: "take");

    // ---- the signal is made every frame: the one replaced is filled again, and a frame with nothing new allocates nothing
    static void Reuse()
    {
        var b = new SmeltOrderBook();
        b.NotePut("Claude", F, Bar, Ore, 4, 0); b.NotePut("Claude", F2, Bar, Ore, 3, 0); b.NotePut("Grok", F2, Bar, Ore, 3, 1);
        b.Holds.Add(new SmeltHold { Owner = "Claude", Station = F2, Output = Bar });
        var craft = new PlanStep("craft", "CopperPickaxe", 1);
        var cases = new (List<PlanStep> steps, int from, bool holds, string here, string hereOut)[] {
            (new List<PlanStep> { Take(null, F), craft }, 0, true, F, Bar), (new List<PlanStep> { craft }, 0, false, null, null),
            (new List<PlanStep> { craft, Take(Bar, F2) }, 1, false, null, null), (new List<PlanStep>(), 0, true, F2, null), (new List<PlanStep>(), 0, false, null, null) };
        SmeltOrderSignal spare = null; bool same = true; var lines = new List<SmeltOrderEntry>(); var holds = new List<SmeltHold>();
        foreach (var c in cases)
        {
            lines.Clear(); holds.Clear(); b.LinesOf("Claude", lines); if (c.holds) b.HoldsOf("Claude", holds);
            var fresh = SmeltOrderRules.Signal("Claude", c.steps, c.from, b.LinesOf("Claude"), c.holds ? b.HoldsOf("Claude") : null, null, c.here, c.hereOut);
            spare = SmeltOrderRules.Signal("Claude", c.steps, c.from, lines, holds, null, c.here, c.hereOut, spare);
            same &= spare.Same(fresh) && fresh.Same(spare) && spare.Sig() == fresh.Sig() && spare.Keep.SetEquals(fresh.Keep) && spare.Member == "Claude";
        }
        Program.Check(same, "SORD-REUSE1 a signal filled again reads as a new one, whatever it held before");
        var x = SmeltOrderRules.Signal("Claude", cases[0].steps, 0, lines, null, null, null, null);
        Program.Check(!x.Same(null) && !x.Same(SmeltOrderRules.Signal("Claude", cases[0].steps, 0, lines, null, null, F, Bar)) && !x.Same(SmeltOrderRules.Signal("Claude", cases[1].steps, 0, lines, null, null, null, null)),
            "SORD-REUSE2 another Here or other holds are not the same signal");
        // a plan with no smelt step (most frames)
        var plan = new List<PlanStep> { craft, new PlanStep("gather", "Wood", 5) }; var into = new List<PlanStep>();
        var last = SmeltOrderRules.Signal("Claude", plan, 0, new List<SmeltOrderEntry>(), null, null, null, null);
        long now = long.MaxValue, before = long.MaxValue;
        for (int k = 0; k < 50; k++)
        {
            long t0 = GC.GetAllocatedBytesForCurrentThread();
            into.Clear(); lines.Clear(); holds.Clear(); into.AddRange(plan); b.LinesOf("Nobody", lines); b.HoldsOf("Nobody", holds);
            spare = SmeltOrderRules.Signal("Claude", into, 0, lines, holds, null, null, null, spare); bool eq = last.Same(spare);
            now = Math.Min(now, GC.GetAllocatedBytesForCurrentThread() - t0);
            long t1 = GC.GetAllocatedBytesForCurrentThread();
            var old = SmeltOrderRules.Signal("Claude", new List<PlanStep>(plan), 0, b.LinesOf("Nobody"), b.HoldsOf("Nobody"), null, null, null); eq &= last.Sig() == old.Sig();
            before = Math.Min(before, GC.GetAllocatedBytesForCurrentThread() - t1);
            if (!eq) { now = -1; break; }
        }
        Program.Check(now == 0, $"SORD-REUSE3 a frame with nothing new allocates {now} bytes (made anew and compared as text: {before})");
        var so = Src("AIShare.SmeltOrder.cs");
        Program.Check(so.Contains("if (Order.Signals.TryGetValue(me, out var was) && was.Same(sig)) { _sigSpare = sig; return; }") && so.Contains("Order.Signals[me] = sig; _sigSpare = was;"),
            "SORD-REUSE4 only a signal the book no longer holds is filled again");
    }

    // ---- SORD3 상태 (중1 · 중6 · 하3 · 하7)
    static void States()
    {
        var b = new SmeltOrderBook();
        b.NotePut("Claude", F, Bar, Ore, 4, 0); b.NotePut("Claude", F, Iron, "IronOre", 2, 0); b.NotePut("Claude", F2, Bar, Ore, 3, 0); b.NotePut("Grok", F2, Bar, Ore, 3, 1);
        var mine = b.LinesOf("Claude");
        var s1 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { Take(null, F) }, 0, mine, null, null, null, null);
        Program.Check(s1.Holds.SetEquals(new[] { SmeltOrderBook.KeyOf(F, Bar), SmeltOrderBook.KeyOf(F, Iron) }), $"SORD3 a take naming no result holds my lines' results at that station only ({string.Join(",", s1.Holds)})");
        var s2 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { Take(Bar, null) }, 0, mine, null, null, null, null);
        Program.Check(s2.Holds.SetEquals(new[] { SmeltOrderBook.KeyOf(F, Bar), SmeltOrderBook.KeyOf(F2, Bar) }) && !s2.Holds.Contains(SmeltOrderBook.KeyOf(F2, "IronBar")),
            "SORD3 a take naming no station holds that result at every station with my line (never every item)");
        var s3 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { Take(Bar, F), new PlanStep("craft", "CopperPickaxe", 1) }, 1, mine, null, null, null, null);
        Program.Check(s3.Holds.Count == 0, "SORD3 a take behind the running step is not a hold");
        // 중6: a pickup of that result does not make its stacking line (another station, no take) held
        var picks = new PlanStep("take", Bar, 3, "chest:1,1");
        var s4 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { picks }, 0, mine, null, st => ReferenceEquals(st, picks) ? (F, Bar) : ((string, string)?)null, null, null);
        b.Signals["Claude"] = s4;
        Program.Check(s4.Holds.Count == 0 && s4.Picks.Contains(SmeltOrderBook.KeyOf(F, Bar)) && s4.Keep.Contains(Bar) && b.StateOf(b.Lines(F2, Bar)[0], m => true) == SmeltLineState.Public && b.StateOf(b.Lines(F, Bar)[0], m => true) == SmeltLineState.Public,
            "SORD3 (중6) a pickup step ahead keeps its item (Keep) but holds no output line — the stacking line of that result is public");
        // a deferred hold (b) holds its (station, result)
        var s5 = SmeltOrderRules.Signal("Claude", new List<PlanStep>(), 0, mine, new List<SmeltHold> { new SmeltHold { Owner = "Claude", Station = F2, Output = Bar } }, null, null, null);
        Program.Check(s5.Holds.Contains(SmeltOrderBook.KeyOf(F2, Bar)) && s5.Keep.Contains(Bar), "SORD3 an open deferred hold holds its station and result");
        // Here: the running take beside the station; an owner not in the registry (TTL) is Public whatever its last signal
        var s6 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { Take(Bar, F) }, 0, mine, null, null, F, Bar);
        b.Signals["Claude"] = s6;
        Program.Check(b.StateOf(b.Lines(F, Bar)[0], m => true) == SmeltLineState.Here && b.StateOf(b.Lines(F, Bar)[0], m => m != "Claude") == SmeltLineState.Public,
            "SORD3 Here while taking beside it; an owner out of the registry (TTL) reads Public (하3)");
        var s7 = SmeltOrderRules.Signal("Claude", new List<PlanStep> { Take(null, F) }, 0, mine, null, null, F, null);
        Program.Check(s7.HereAt(F, Bar) && s7.HereAt(F, Iron) && !s7.HereAt(F2, Bar), "SORD3 a running take naming no result is Here for that station's results");
        var so = Src("AIShare.SmeltOrder.cs"); var sm = Src("AISmelt.cs");
        Program.Check(so.Contains("if (AISmelt.HereAt(server, player, smeltWhere)) { hereSt = smeltWhere; hereOut = item; }") && sm.Contains("Now - v.SeenUnix > 2) return false;")
            && sm.Contains("return math.distance(p.xz, new float2(x, y)) <= AIBase.ChestReach + 0.5f;") && Src("AIShare.cs").IndexOf("OrderSignalTick(server, player);") < Src("AIShare.cs").IndexOf("if (m.Gate.Due(sig, look, now) == null) return;"),
            "SORD3 (중1) HereAt in the owner's own tick, before its gate: the running take, the station seen within 2 s, within the take's reach (walking there is not Here)");
    }

    // ---- SORD-SIM1: Claude puts ea first, Grok eb a little after; both take beside the furnace (Here), every publish phase
    sealed class Furn
    {
        public int N; public double Piece, Gap; public int Taken;
        int Count(double t, double shift) => Math.Max(0, Math.Min(N, (int)Math.Floor((t - shift) / Piece + 1e-9)));
        public int Input(double t) => N - Count(t, 0);
        public int Out(double t) => Count(t, Gap) - Taken;
    }
    sealed class SimResult { public int[] Got = new int[2]; public double[] End = new double[2]; public int OthersTaken, Alternate, Double, DoubleBefore, Short; }
    static SimResult Two(int ea, int eb, double phA, double phB, double gap, double piece = 7.3, double tMax = 400)
    {
        var f = new Furn { N = ea + eb, Piece = piece, Gap = gap };
        var book = new SmeltOrderBook(); var reg = new ShareRegistry(); var stock = new ShareStock { ChestsKnown = true };
        string[] name = { "Claude", "Grok" }; int[] exp = { ea, eb };
        book.NotePut("Claude", F, Bar, Ore, ea, 0); book.NotePut("Grok", F, Bar, Ore, eb, 500);
        foreach (var n in name) book.Signals[n] = SmeltOrderRules.Signal(n, new List<PlanStep> { new PlanStep("smelt", Bar, 0, F, mode: "take") }, 0, book.LinesOf(n), null, null, F, Bar);
        Func<SmeltOrderEntry, SmeltLineState> stateOf = e => book.StateOf(e, m => true);
        var r = new SimResult(); var gr = new[] { new SmeltComingGrace(), new SmeltComingGrace() };
        bool[] ended = { false, false }; double[] nextPub = { phA, phB }, nextDec = { 0.5, 0.5 };
        string GK = SmeltOrderBook.KeyOf(F, Bar); int lastTaker = -1;
        void Publish(int i, double t)
        {
            int inN = f.Input(t), outN = f.Out(t);
            var a = book.Allocate(F, Bar, outN, inN, name[i], 0, null, stateOf);
            var p = new SharePublish { Member = name[i], Index = i, Source = "llm:" + name[i] };
            if (!ended[i] && a.MineLeft > 0) p.Backed.Add(new ShareBacked { Item = Bar, Where = F, Count = a.MineLeft, Now = a.MineNow });
            reg.Publish(p, (long)(t * 1000));
            stock = new ShareStock { ChestsKnown = true, StationNow = outN, StationComing = inN }; stock.AtStation[F] = outN + inN; stock.StationOut[F] = outN;
        }
        Publish(0, 0); Publish(1, 0);
        for (double t = 0.1; t <= tMax && !(ended[0] && ended[1]); t += 0.1)
        {
            long ms = (long)Math.Round(t * 1000);
            int in0 = f.Input(t), out0 = f.Out(t);
            // one look, both members' reads: no piece in two Nows
            var a0 = book.Allocate(F, Bar, out0, in0, "Claude", 0, null, stateOf); var a1 = book.Allocate(F, Bar, out0, in0, "Grok", 0, null, stateOf);
            if (a0.MineNow + a1.MineNow > out0) r.Double++;
            // before (each member's own share counted alone, AIShareClaims.MineFresh by its put record: BackedLeft(put − taken), Now = min(left, out))
            int b0 = Math.Min(AIShareClaims.BackedLeft(ea, r.Got[0], out0, in0, true), out0), b1 = Math.Min(AIShareClaims.BackedLeft(eb, r.Got[1], out0, in0, true), out0);
            if (!ended[0] && !ended[1] && b0 + b1 > out0) r.DoubleBefore++;
            for (int i = 0; i < 2; i++)
            {
                if (ended[i]) continue;
                int inN = f.Input(t), outN = f.Out(t);
                int transit = gr[i].Transit(GK, inN, outN, r.Got[i], ms);
                var a = book.Allocate(F, Bar, outN, inN, name[i], transit, null, stateOf);
                reg.BackedAt(name[i], Bar, F, out int myPub, out _, out int othPub, out _);
                var c = reg.Count(name[i], Bar, stock, ms);
                var fm = SmeltTakeFresh.Of(outN, inN, transit, a.MineNow, a.MineComing, a.OthersNow, a.OthersComing, c.UsableNow, c.UsableWithComing, stock.StationOut.TryGetValue(F, out int ob) ? ob : -1, myPub, othPub);
                int tk = fm.Takeable, cm = fm.ComingMine;
                gr[i].NoteMine(cm, transit);
                if (transit > 0) cm += gr[i].MineInTransit(transit);
                int need = exp[i] - r.Got[i];
                var e = AISmeltRules.TakeOutcome(r.Got[i], exp[i], need, true, tk, cm, "", out _, F, Bar);
                if (e != TakeEnd.NotYet) { ended[i] = true; r.End[i] = t; Publish(i, t); continue; }
                if (t >= nextDec[i])
                {
                    int take = Math.Min(Math.Min(tk, outN), need);
                    if (take > 0)
                    {
                        var w = book.NoteTake(name[i], F, Bar, take, take, outN, inN, stateOf);
                        r.OthersTaken += w.MineFreed + w.MovedAll + w.Freed + w.Unknown;
                        if (lastTaker >= 0 && lastTaker != i && i == 0) r.Alternate++;
                        lastTaker = i; r.Got[i] += take; f.Taken += take;
                    }
                    nextDec[i] = t + 0.5;
                }
                if (t >= nextPub[i]) { Publish(i, t); nextPub[i] += AIShareRules.RepublishSeconds; }
            }
        }
        for (int i = 0; i < 2; i++) if (r.Got[i] < exp[i]) r.Short++;
        return r;
    }
    static void Sim1()
    {
        foreach (var (ea, eb, gap) in new[] { (12, 8, 0.0), (12, 8, 0.6), (4, 4, 0.6), (1, 2, 0.0) })
        {
            int others = 0, alt = 0, dbl = 0, shortN = 0, late = 0, before = 0; double worst = 0;
            for (int pa = 0; pa < 10; pa++) for (int pb = 0; pb < 10; pb++)
            {
                var r = Two(ea, eb, pa * 0.2, pb * 0.2, gap);
                others += r.OthersTaken; alt += r.Alternate; dbl += r.Double; shortN += r.Short; if (r.DoubleBefore > 0) before++;
                double over = r.End[0] - (ea * 7.3 + gap); worst = Math.Max(worst, over);
                if (over > 1.0) late++;
            }
            Program.Check(others == 0 && alt == 0 && dbl == 0 && shortN == 0 && late == 0 && (ea + eb < 4 || before > 0),
                $"SORD-SIM1 {ea}+{eb} (gap {gap}): 100 publish phases — another's line taken {others}, turn about {alt}, one piece in two Nows {dbl}, short {shortN}, the first's end later than its last piece + 1 s in {late} (worst +{worst:0.0} s); before (each share alone) one bar in two Nows in {before}/100 phases");
        }
    }

    // ---- SORD-FRESH (중5): othersNowPublished
    static void Fresh()
    {
        // 9-2 SP ① with the order on: Claude put 1 first, Grok 2 after, the first bar out — it is Claude's (Here): Grok's takeable 0
        // (SP ① itself, the off composition, keeps its values: either may take it)
        var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 1, 0); b.NotePut("Grok", F, Bar, Ore, 2, 100);
        foreach (var n in new[] { "Claude", "Grok" }) b.Signals[n] = SmeltOrderRules.Signal(n, new List<PlanStep> { Take(Bar, F) }, 0, b.LinesOf(n), null, null, F, Bar);
        var ga = b.Allocate(F, Bar, 1, 2, "Grok", 0, null, e => b.StateOf(e, m => true)); var ca = b.Allocate(F, Bar, 1, 2, "Claude", 0, null, e => b.StateOf(e, m => true));
        var g = SmeltTakeFresh.Of(1, 2, 0, ga.MineNow, ga.MineComing, ga.OthersNow, ga.OthersComing, 0, 0, 1, 0, 1); var c = SmeltTakeFresh.Of(1, 2, 0, ca.MineNow, ca.MineComing, ca.OthersNow, ca.OthersComing, 0, 0, 1, 1, 0);
        Program.Check(g.Takeable == 0 && g.ComingMine == 2 && c.Takeable == 1 && c.ComingMine == 0, $"SORD SP ① (on): the first bar is Claude's, who put first — Grok takeable {g.Takeable} (coming {g.ComingMine}), Claude {c.Takeable}");
        var rnd = new Random(7); int same = 0, all = 0;
        for (int k = 0; k < 500; k++)
        {
            int outN = rnd.Next(0, 6), inN = rnd.Next(0, 6), mn = rnd.Next(0, 3), mc = rnd.Next(0, 3), on = rnd.Next(0, 3), oc = rnd.Next(0, 3), un = rnd.Next(0, 6), uwc = un + rnd.Next(0, 6), ob = rnd.Next(-1, 6);
            var x = SmeltTakeFresh.Of(outN, inN, 0, mn, mc, on, oc, un, uwc, ob, -1); var y = SmeltTakeFresh.Of(outN, inN, 0, mn, mc, on, oc, un, uwc, ob, -1, on);
            all++; if (x.Takeable == y.Takeable && x.ComingMine == y.ComingMine && x.UsableNow == y.UsableNow) same++;
        }
        Program.Check(same == all, $"SORD-FRESH the others' published Now equal to their Now (or -1, off): the same as before in {same}/{all}");
        // the book says the bar is public, the last publish had it as another's Now (the pool left it out): it joins the pool now
        var old = SmeltTakeFresh.Of(1, 1, 0, 0, 0, 0, 0, 0, 1, 1, 0); var now = SmeltTakeFresh.Of(1, 1, 0, 0, 0, 0, 0, 0, 1, 1, 0, 1);
        Program.Check(old.Takeable == 0 && now.Takeable == 1 && now.UsableNow == 1, $"SORD-FRESH a bar the book reads public but the board still has as another's Now is takeable ({old.Takeable} → {now.Takeable})");
        // TE resplit / pool / shares that agree, again with the published values handed as they are
        int mn2 = 0, mc2 = 1, on2 = 0, oc2 = 0; SmeltTakeFresh.Resplit(1, 0, ref mn2, ref mc2, ref on2, ref oc2);
        var free = SmeltTakeFresh.Of(1, 0, 0, 0, 0, 0, 0, 0, 1, 0, -1, 0); var agree = SmeltTakeFresh.Of(1, 3, 0, 1, 3, 0, 0, 0, 3, 1, 1, 0);
        Program.Check(mn2 == 1 && mc2 == 0 && free.Takeable == 1 && !agree.Moved && agree.Takeable == 1 && agree.ComingMine == 3,
            "SORD-FRESH TE resplit / pool / 'shares that agree' hold with the published values handed in");
    }

    // ---- SORD-WAIT: WaitModel's queue end leaves another's held line out (it is not shared out to me any more)
    static void WaitQueue()
    {
        var q = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Claude", At = 0, N = 12, Done = true }, new SmeltPut { Who = "Grok", At = 1, N = 8, Done = true, Owned = true } }, 7.3f);
        var w = SmeltOverlap.WaitModel(q, new SmeltTakeAt { Who = "Claude", At = 0 }, 7.3f);
        var q0 = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Claude", At = 0, N = 12, Done = true }, new SmeltPut { Who = "Grok", At = 1, N = 8, Done = true } }, 7.3f);
        var w0 = SmeltOverlap.WaitModel(q0, new SmeltTakeAt { Who = "Claude", At = 0 }, 7.3f);
        var qa = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Grok", At = 0, N = 8, Done = true, Owned = true }, new SmeltPut { Who = "Claude", At = 1, N = 4, Done = true } }, 7.3f);
        var wa = SmeltOverlap.WaitModel(qa, new SmeltTakeAt { Who = "Claude", At = 1 }, 7.3f);
        Program.Check(Math.Abs(w.W - 87.6) < 0.01 && Math.Abs(w0.W - 146) < 0.01 && Math.Abs(wa.End - 12 * 7.3) < 0.01,
            $"SORD-WAIT the queue end leaves out another's held line behind mine ({w.W:0.0} s; as before {w0.W:0.0} s), one ahead of mine still delays my start (end {wa.End:0.0})");
    }

    // ---- 9-2: the words that change with the order on
    static void Words()
    {
        var f = new OverlapFacts { Me = "Claude", TakeNo = 2, PlanCount = 3, TakeText = "smelt take CopperBar", Station = F, Output = Bar, Model = SmeltOverlap.QueueEnd, W = 80f, Per = 7.3f, Line = new List<SmeltPut>(), Unknown = new List<string>(), Other = new List<string>() };
        string off = SmeltOverlap.Text(f); f.Order = true; string on = SmeltOverlap.Text(f);
        Program.Check(off.Contains("지금 규칙에서는 같은 곁에 선 멤버가 나오는 것을 나눠 가져 줄 끝까지 갈 수 있음") && on.Contains("넣은 순서대로 나누므로 네 몫 뒤에 넣은 남의 몫은 기다리지 않음") && !on.Contains("나눠 가져"),
            "SORD words: smelt_overlap's take with no count says the order with it on (off: the words as before)");
        var sm = Src("AISmelt.cs");
        Program.Check(sm.Contains("if (t.Order)") && sm.Contains("자리 비운 멤버의 먼저 넣은 몫") && sm.Contains("else if (t.OthersNow + t.OthersComing > 0) parts.Add($\"남이 넣은 것의 결과"),
            "SORD words: TakeNote splits the members beside and away with it on; off: its words as before");
    }

    // ---- SORD-OFF (commit 2): every read branch is behind AIShare.SmeltOrderOn; off keeps the values as before
    static void Off2()
    {
        var sh = Src("AIShare.Shares.cs"); var so = Src("AIShare.SmeltOrder.cs"); var sm = Src("AISmelt.cs"); var ov = Src("AIPlanner.SmeltOverlap.cs");
        var rows = new (string what, bool ok)[]
        {
            ("#1 PutBacked", sh.Contains("if (SmeltOrderOn) { try { return OrderBacked(server); }") && sh.Contains("if (b.left > 0 && PlanTakes(st, steps, b.output, b.key))")),
            ("#3 BackedAt", sh.Contains("if (SmeltOrderOn && M.Server != null && M.Server.IsCreated && AISmelt.OrderLook(M.Server, where, item, out int oN, out int oP, out int oI))") && sh.Contains("AIShareClaims.MineFresh(mine, left, outNow, ref myNow, ref myComing);")),
            ("#4 TakeShareOf", sm.Contains("int othersPub = -1;\n            if (AIShare.SmeltOrderOn)\n            {\n                var oa = AIShare.OrderAlloc(k.key, output, t.OutN, t.Coming, transit);") && sm.Contains("else\n            {\n                AIShare.BackedAt(output, k.key, out t.MyNow, out t.MyComing, out t.OthersNow, out t.OthersComing);")),
            ("#5 SmeltTakeFresh othersNowPublished -1 off", sm.Contains("AIShare.MyPublishedNow(output, k.key), othersPub);")),
            ("#14 SmeltLineNow / WaitModel", ov.Contains("if (n > 0 && !AIShare.SmeltOrderOn) line.Add(") && ov.Contains("if (AIShare.SmeltOrderOn)\n            foreach (var e in AIShare.Order.Lines(station, output))")),
            ("#15 words", ov.Contains("int mineN = AIShare.SmeltOrderOn ?") && sm.Contains("if (!AIShare.SmeltOrderOn) { left = 0; moved = 0; return; }") && ov.Contains("Order = AIShare.SmeltOrderOn,")),
            ("#17 signal", so.Contains("if (!SmeltOrderOn) { Order.Signals.Remove(me); return; }")),
            ("#18 ShareLookSig", sm.Contains("if (AIShare.SmeltOrderOn) foreach (var e in AIShare.Order.LinesOf(AIAgent.Cur.Name)) h += SharePublishGate.LoadPart(")),
        };
        var bad = new List<string>(); foreach (var r in rows) if (!r.ok) bad.Add(r.what);
        Program.Check(bad.Count == 0, $"SORD-OFF every read branch of commit 2 is behind smeltorder (off = as before): {(bad.Count == 0 ? $"{rows.Length} places" : "missing " + string.Join(", ", bad))}");
        // off with no signal: every line is Public, so the book changes nothing even where it is read (the WaitModel line has no Owned)
        var b = new SmeltOrderBook(); var e1 = b.NotePut("Claude", F, Bar, Ore, 3, 0);
        var q = SmeltOverlap.Queue(new List<SmeltPut> { new SmeltPut { Who = "Claude", At = 0, N = 3, Done = true }, new SmeltPut { Who = "Grok", At = 0, N = 2, Done = true } }, 7f);
        Program.Check(b.StateOf(e1, m => true) == SmeltLineState.Public && Math.Abs(SmeltOverlap.WaitModel(q, new SmeltTakeAt { Who = "Claude", At = 0 }, 7f).W - 35) < 0.01,
            "SORD-OFF no signal → every line Public; WaitModel without Owned is the queue end as before");
    }
}
