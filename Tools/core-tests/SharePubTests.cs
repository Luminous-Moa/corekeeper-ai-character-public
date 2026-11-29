// SP — 공용 게시 틈 (2026-11-14, work/2026-11/2026-11-14-공용게시틈; 꺼내기 이른 끝 fix.md '공용 쪽에 넘길 것' 1 · 2): the publish gate
// (SharePublishGate: a change in what a member sees of its stations publishes at the next tick) and the board's station rows by the
// time of their own look (ShareBoard.PutStation, StateMs in ms). A furnace with two takers (and an onlooker) run tick by tick on the
// Core the game uses — each member's look, its take check (SmeltTakeFresh, before its publish of that tick as AIBody does), its
// decision and its publish through the gate onto one ShareRegistry and one ShareBoard (AIShare.StockOf read from the board).
using System;
using System.Collections.Generic;

public static class SharePubTests
{
    const string Item = "CopperBar", Ore = "CopperOre", Key = "station:Furnace@-83,29", GK = Key + "|" + Item;

    public static void Run() { Gate(); Board(); Forms(); FormThree(); FormFour(); Sim(); }

    // ---- 1. the gate
    static void Gate()
    {
        var g = new SharePublishGate();
        long look0 = SharePublishGate.LookPart(Key, Ore, 3, Item, 0) + SharePublishGate.LoadPart(Key, 3, 0);
        string a = g.Due("llm:claude#8|2|3|7|False", look0, 10.0f);
        string b = g.Due("llm:claude#8|2|3|7|False", look0, 10.1f);
        string c = g.Due("llm:claude#8|2|3|7|False", look0, 11.9f);
        string d = g.Due("llm:claude#8|2|3|7|False", look0, 12.0f);
        Program.Check(a == "plan" && b == null && c == null && d == "period", $"SP gate: the first tick publishes; the same plan and look not again before RepublishSeconds ({a},{b},{c},{d})");
        // the 12th bar comes out at 13.0 (input 1 → 0, output 0 → 1): published at the next tick, not at 14.0
        long look1 = SharePublishGate.LookPart(Key, Ore, 0, Item, 1) + SharePublishGate.LoadPart(Key, 3, 0);
        string e = g.Due("llm:claude#8|2|3|7|False", look0, 12.9f), f = g.Due("llm:claude#8|2|3|7|False", look1, 13.0f);
        Program.Check(e == null && f == "look" && g.LastAt == 13.0f, $"SP gate 1: a station that changed is published at the next tick ({e} at 12.9, {f} at 13.0; was: at 14.0)");
        // a take moves the output at 13.1 and its confirm moves Taken at 13.2 — held to LookRepublishSeconds, then published once
        long look2 = SharePublishGate.LookPart(Key, Ore, 0, Item, 0) + SharePublishGate.LoadPart(Key, 3, 0);
        long look3 = SharePublishGate.LookPart(Key, Ore, 0, Item, 0) + SharePublishGate.LoadPart(Key, 3, 1);
        string h1 = g.Due("llm:claude#8|2|3|7|False", look2, 13.1f), h2 = g.Due("llm:claude#8|2|3|7|False", look3, 13.2f), h3 = g.Due("llm:claude#8|2|3|7|False", look3, 13.3f), h4 = g.Due("llm:claude#8|2|3|7|False", look3, 13.4f);
        Program.Check(h1 == null && h2 == null && h3 == "look" && h4 == null && g.LookHeld == 2,
            $"SP gate: look changes within LookRepublishSeconds wait for it and go once ({h1},{h2},{h3},{h4}; held ticks {g.LookHeld})");
        string p1 = g.Due("llm:claude#8|3|3|8|False", look3, 13.35f);
        g.Force(); string p2 = g.Due("llm:claude#8|3|3|8|False", look3, 13.36f);
        Program.Check(p1 == "plan" && p2 == "plan" && g.ByPlan == 3 && g.ByLook == 2 && g.ByPeriod == 1 && g.Published == 6,
            $"SP gate: a plan change and Force publish at once as before ({p1},{p2}; counts {g.Published} = plan {g.ByPlan} + look {g.ByLook} + period {g.ByPeriod})");
        // the look number: order-free, every slot counts, no timer in it
        long x1 = SharePublishGate.LookPart("station:Furnace@1,1", Ore, 2, Item, 1) + SharePublishGate.LookPart(Key, Ore, 3, Item, 0);
        long x2 = SharePublishGate.LookPart(Key, Ore, 3, Item, 0) + SharePublishGate.LookPart("station:Furnace@1,1", Ore, 2, Item, 1);
        long x3 = SharePublishGate.LookPart(Key, Ore, 3, Item, 1) + SharePublishGate.LookPart("station:Furnace@1,1", Ore, 2, Item, 1);
        long x4 = SharePublishGate.LookPart(Key, Ore, 3, Item, 0) + SharePublishGate.LookPart("station:Furnace@1,1", Ore, 2, "TinBar", 1);
        Program.Check(x1 == x2 && x1 != x3 && x1 != x4 && SharePublishGate.LoadPart(Key, 3, 0) != SharePublishGate.LoadPart(Key, 3, 1),
            "SP gate: the look is order-free (two stations either way), and an output count, an item or a taken count changes it");
        // cost: one furnace (12 pieces, 7.3 s each) watched at 60 ticks/s for 100 s with 12 takes — publishes stay near the 2 s ones
        var gc = new SharePublishGate(); int taken = 0;
        for (int i = 0; i <= 6000; i++)
        {
            float t = i / 60f; int done = Math.Min(12, (int)Math.Floor(t / 7.3));
            if (taken < done && t >= done * 7.3 + 0.5) taken = done;   // a take half a second after each bar
            gc.Due("plan", SharePublishGate.LookPart(Key, Ore, 12 - done, Item, done - taken) + SharePublishGate.LoadPart(Key, 12, taken), t);
        }
        Program.Check(gc.ByLook >= 20 && gc.ByLook <= 28 && gc.Published >= 50 && gc.Published <= 80,
            $"SP gate cost: 100 s of a 12-piece furnace with 12 takes at 60 ticks/s → {gc.Published} publishes (period {gc.ByPeriod}, look {gc.ByLook}: one per bar out and one per take) — before 51");
        // a burst: the look changes every tick for 10 s → no more than one publish per LookRepublishSeconds
        var gb = new SharePublishGate();
        for (int i = 0; i <= 600; i++) gb.Due("plan", i, i / 60f);
        Program.Check(gb.Published <= (int)(10f / AIShareRules.LookRepublishSeconds) + 2,
            $"SP gate cost: a look that changes every tick for 10 s publishes {gb.Published} times (at most one per {AIShareRules.LookRepublishSeconds} s)");
    }

    // ---- 2. the board keeps the newer look of a station
    static BoardStation Row(string by, long ms, int inN, int outN, bool known = true)
        => new BoardStation { Key = Key, Kind = "Furnace", X = -83, Y = 29, SeenBy = by, SeenMs = ms, Process = true, StateKnown = known, InputItem = inN > 0 ? Ore : "", InputN = inN, OutputItem = Item, OutputN = outN, Coming = inN, Visible = true };
    static void Board()
    {
        // k1a t=1955.8: Claude saw the 12th bar out (input 0, output 1); Grok's look from 0.7 s before (input 1, output 0) came after it
        var before = new ShareBoard(); before.PutStation(Row("Claude", 1955000, 0, 1)); before.PutStation(Row("Grok", 1955000, 1, 0));
        var now = new ShareBoard(); now.PutStation(Row("Claude", 1955800, 0, 1)); now.PutStation(Row("Grok", 1955100, 1, 0));
        var bs = before.Stations[Key]; var ns = now.Stations[Key];
        Program.Check(bs.SeenBy == "Grok" && bs.OutputN == 0 && ns.SeenBy == "Claude" && ns.OutputN == 1 && ns.InputN == 0,
            $"SP board 2: within one second the older look no longer overwrites the newer (seconds: {bs.SeenBy}'s output {bs.OutputN}; ms: {ns.SeenBy}'s output {ns.OutputN})");
        now.PutStation(Row("Grok", 1956900, 0, 1));
        Program.Check(now.Stations[Key].SeenBy == "Grok" && now.Stations[Key].StateMs == 1956900, "SP board: a newer look from another member wins as before");
        // a sighting without slot state (another member's memory) moved the seen time on; a state row newer than the kept state still goes in
        var mix = new ShareBoard(); mix.PutStation(Row("Claude", 1000, 2, 0)); mix.PutStation(Row("Gemini", 3000, 0, 0, known: false));
        bool kept = mix.Stations[Key].InputN == 2 && mix.Stations[Key].SeenMs == 3000;
        mix.PutStation(Row("Grok", 2000, 1, 1));
        var m = mix.Stations[Key];
        Program.Check(kept && m.InputN == 1 && m.OutputN == 1 && m.StateMs == 2000, $"SP board: a stateless sighting keeps the state but does not shut out a newer state (input {m.InputN}, output {m.OutputN}, state at {m.StateMs})");
        mix.PutStation(Row("Claude", 1500, 2, 0));
        Program.Check(mix.Stations[Key].InputN == 1, "SP board: a state older than the kept one stays out");
        // the same look again (an out-of-view estimate made later from it): the later upload takes it (ties are kept as before)
        var same = new ShareBoard(); same.PutStation(Row("Claude", 4000, 2, 0)); var est = Row("Claude", 4000, 1, 1); est.Visible = false; same.PutStation(est);
        Program.Check(same.Stations[Key].OutputN == 1, "SP board: an estimate from the same look replaces it (the time ties)");
    }

    // ---- 3. the two forms fix.md left to the shared side (single scenes on the registry)
    static ShareStock Stock(ShareBoard b)
    {
        var s = new ShareStock { ChestsKnown = true };
        foreach (var r in b.Stations.Values)
        {
            if (!r.Process || !r.StateKnown || r.OutputItem != Item) continue;
            s.StationNow += Math.Max(0, r.OutputN); s.StationComing += Math.Max(0, r.Coming);
            s.AtStation[r.Key] = Math.Max(0, r.OutputN) + Math.Max(0, r.Coming); s.StationOut[r.Key] = Math.Max(0, r.OutputN);
        }
        return s;
    }
    static SmeltTakeMine Look(ShareRegistry reg, ShareBoard b, string me, int outN, int inN, long ms)
    {
        reg.BackedAt(me, Item, Key, out int mn, out int mc, out int on, out int oc);
        var st = Stock(b); var c = reg.Count(me, Item, st, ms);
        return SmeltTakeFresh.Of(outN, inN, 0, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, st.StationOut.TryGetValue(Key, out int ob) ? ob : -1);
    }
    static void Pub(ShareRegistry reg, ShareBoard b, string m, int idx, int expected, int got, int outN, int inN, long ms, bool on = true)
    {
        int left = AIShareClaims.BackedLeft(expected, got, outN, inN, on);
        var p = new SharePublish { Member = m, Index = idx, Source = "llm:" + m };
        if (left > 0) p.Backed.Add(new ShareBacked { Item = Item, Where = Key, Count = left, Now = Math.Min(left, outN) });
        reg.Publish(p, ms);
        b.PutStation(Row(m, ms, inN, outN));
    }
    static void Forms()
    {
        // ① both hold the same bar as Now: Claude put 1 first, Grok 2 after; the first bar out (out 1, in 2), both published at once
        var r1 = new ShareRegistry(); var b1 = new ShareBoard();
        Pub(r1, b1, "Claude", 0, 1, 0, 1, 2, 7300); Pub(r1, b1, "Grok", 1, 2, 0, 1, 2, 7300);
        var c1 = Look(r1, b1, "Claude", 1, 2, 7300); var g1 = Look(r1, b1, "Grok", 1, 2, 7300);
        // Grok takes it first; at the next tick both see output 0 (Grok: got 1) and publish (the gate: their looks changed)
        Pub(r1, b1, "Grok", 1, 2, 1, 0, 2, 7400); Pub(r1, b1, "Claude", 0, 1, 0, 0, 2, 7400);
        var c2 = Look(r1, b1, "Claude", 0, 2, 7400); var g2 = Look(r1, b1, "Grok", 0, 2, 7400);
        Program.Check(c1.Takeable == 1 && g1.Takeable == 1 && c2.Takeable == 0 && c2.ComingMine == 1 && g2.ComingMine == 1 && c2.ComingMine + g2.ComingMine == 2,
            $"SP ① same bar as both members' Now: either may take it (Claude {c1.Takeable}, Grok {g1.Takeable}); after Grok's take and the next publishes each still has 1 coming of the 2 in the input ({c2.ComingMine}+{g2.ComingMine}) — the bars are alike and each one's share is its own put less its own takes");
        // ② Grok took its own bar (out 1 → 0) and its publish waits LookRepublishSeconds; my last bar comes out in that wait (out 1, in 0)
        var r2 = new ShareRegistry(); var b2 = new ShareBoard(); var gate = new SharePublishGate();
        Pub(r2, b2, "Claude", 0, 4, 3, 1, 1, 20000); Pub(r2, b2, "Grok", 1, 1, 0, 1, 1, 20000);   // Grok's bar out (both hold it as Now); mine still in the input
        gate.Due("Grok", 1, 20.0f);
        string held = gate.Due("Grok", 2, 20.1f);                         // Grok took it at 20.1: held (published at 20.0)
        var mine = Look(r2, b2, "Claude", 1, 0, 20200);                      // 20.2: my last bar out, Grok's Now 1 still on the registry
        var end = AISmeltRules.TakeOutcome(3, 4, 1, true, mine.Takeable, mine.ComingMine, "", out string text, Key, Item);
        string go = gate.Due("Grok", 2, 20.25f);
        if (go != null) Pub(r2, b2, "Grok", 1, 1, 1, 1, 0, 20250);
        r2.BackedAt("Claude", Item, Key, out _, out _, out int on, out int oc);
        Program.Check(held == null && mine.Takeable == 1 && end == TakeEnd.NotYet && go == "look" && on + oc == 0,
            $"SP ② another took its bar and its publish waits ≤ {AIShareRules.LookRepublishSeconds} s; my last bar out in that wait is still takeable (SmeltTakeFresh: {mine.Takeable}, not '{text}'); Grok's publish at 20.25 clears its share");
    }

    // ③ (the publish gate made this one common — both publish Now = min(left, out) as soon as a bar is out): 4+4, Grok got 3 and published
    // its last share as the bar in the output (Count 1, Now 1); Claude took that bar this tick; Grok checks before its own publish
    static void FormThree()
    {
        var r3 = new ShareRegistry(); var b3 = new ShareBoard();
        Pub(r3, b3, "Claude", 0, 4, 2, 1, 3, 36500); Pub(r3, b3, "Grok", 1, 4, 3, 1, 3, 36500);
        r3.BackedAt("Grok", Item, Key, out int mn, out int mc, out int on, out int oc);
        TakeEnd Check(int myNow, int myComing)
        {
            var st = Stock(b3); var c = r3.Count("Grok", Item, st, 36600);
            var fm = SmeltTakeFresh.Of(0, 3, 0, myNow, myComing, on, oc, c.UsableNow, c.UsableWithComing, st.StationOut.TryGetValue(Key, out int ob) ? ob : -1);
            return AISmeltRules.TakeOutcome(3, 4, 1, true, fm.Takeable, fm.ComingMine, "", out _, Key, Item);
        }
        var asPublished = Check(mn, mc);
        int fn = mn, fc = mc; AIShareClaims.MineFresh(true, AIShareClaims.BackedLeft(4, 3, 0, 3, true), 0, ref fn, ref fc);
        var now = Check(fn, fc);
        int zn = 0, zc = 0; AIShareClaims.MineFresh(false, 2, 1, ref zn, ref zc);
        Program.Check(mn == 1 && mc == 0 && asPublished == TakeEnd.Done && fn == 0 && fc == 1 && now == TakeEnd.NotYet && zn == 0 && zc == 0,
            $"SP ③ the bar both held as Now went to Claude: by Grok's published share its last one is gone (Done 3/4), by its record and look now it is still coming (now {fn}, coming {fc}: NotYet); no record of mine there / not in my plan → as published");
    }

    // ④ 검수 1 R1 (review-1.md, the reviewer's d6repro): 12 put, 11 taken, the last ore in the input; the piece done at 9.0 (the ore gone) and
    // the bar shows at 9.6 (D6). The gate publishes the gap's look (input 0, output 0); at 9.6 the check runs before that tick's publish.
    // Another member holds CopperBar (a plan claim, or a backed share at another furnace) so the take counts shares.
    static TakeEnd FourScene(bool grokClaim, bool grokElsewhere, bool gapPublish, int rule, out string why, out int at93)
    {
        var reg = new ShareRegistry(); var b = new ShareBoard(); var gr = new SmeltComingGrace();
        if (grokClaim) { var g = new SharePublish { Member = "Grok", Index = 1, Source = "llm:Grok" }; g.Claims.Add(new ShareClaim { Member = "Grok", Item = Item, Count = 2, Source = "llm:Grok", Step = 0, StepText = "craft" }); reg.Publish(g, 1000); }
        if (grokElsewhere) { const string K2 = "station:Furnace@-70,29"; var g = new SharePublish { Member = "Grok", Index = 1, Source = "llm:Grok" }; g.Backed.Add(new ShareBacked { Item = Item, Where = K2, Count = 3, Now = 0 }); reg.Publish(g, 1000); var r2 = Row("Grok", 1000, 3, 0); r2.Key = K2; b.PutStation(r2); }
        // rule 1: 구현 1 (my share now only while my last publish held one; the publish counts no piece in process); 2: 구현 2
        void PubMe(int outN, int inN, long ms)
        {
            int left = AIShareClaims.BackedLeft(12, 11, outN, inN + (rule == 2 ? gr.InProcess(GK, ms) : 0), true);
            var p = new SharePublish { Member = "Claude", Index = 0, Source = "llm:Claude" };
            if (left > 0) p.Backed.Add(new ShareBacked { Item = Item, Where = Key, Count = left, Now = Math.Min(left, outN) });
            reg.Publish(p, ms); b.PutStation(Row("Claude", ms, inN, outN));
        }
        TakeEnd Look(int outN, int inN, long ms, out string w, out int coming)
        {
            int transit = gr.Transit(GK, inN, outN, 11, ms);
            reg.BackedAt("Claude", Item, Key, out int mn, out int mc, out int on, out int oc);
            int pub = mn, left = AIShareClaims.BackedLeft(12, 11, outN, inN + (rule == 2 ? transit : 0), true);
            AIShareClaims.MineFresh(rule == 2 || mn + mc > 0, left, outN, ref mn, ref mc);
            bool shareOn = mn + mc + on + oc > 0 || AIPlanShare.HeldByOthers(reg, "Claude", Item, ms);
            int tk = outN, cm = inN;
            if (shareOn)
            {
                var st = Stock(b); var c = reg.Count("Claude", Item, st, ms);
                var fm = SmeltTakeFresh.Of(outN, inN, transit, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, st.StationOut.TryGetValue(Key, out int ob) ? ob : -1, rule == 2 ? pub : -1);
                tk = fm.Takeable; cm = fm.ComingMine;
            }
            gr.NoteMine(cm, transit);
            if (transit > 0) cm += shareOn ? gr.MineInTransit(transit) : transit;
            coming = cm;
            return AISmeltRules.TakeOutcome(11, 12, 1, true, tk, cm, "", out w, Key, Item);
        }
        PubMe(0, 1, 2000); Look(0, 1, 2000, out _, out _); Look(0, 1, 8900, out _, out _);
        Look(0, 0, 9000, out _, out _);
        if (gapPublish) PubMe(0, 0, 9000);
        var e93 = Look(0, 0, 9300, out _, out at93);
        var e = Look(1, 0, 9600, out why, out _);
        if (e93 != TakeEnd.NotYet) { why = "9.3: " + why; return e93; }
        return e;
    }
    static void FormFour()
    {
        var o1 = FourScene(true, false, true, 1, out string w1, out _);
        var o2 = FourScene(false, true, true, 1, out string w2, out _);
        var n0 = FourScene(true, false, false, 2, out _, out _);
        var n1 = FourScene(true, false, true, 2, out string v1, out int c93);
        var n2 = FourScene(false, true, true, 2, out string v2, out _);
        var n3 = FourScene(false, false, true, 2, out _, out _);
        Program.Check(o1 == TakeEnd.Done && w1.Contains("1개 모자람") && o2 == TakeEnd.Done && w2.Contains("1개 모자람"),
            $"SP ④ 구현 1: the gap's publish dropped my share and the bar's first check ended one short (Grok's claim: '{w1}'; Grok backed elsewhere: '{w2}')");
        Program.Check(n0 == TakeEnd.NotYet && n1 == TakeEnd.NotYet && n2 == TakeEnd.NotYet && n3 == TakeEnd.NotYet && c93 >= 1,
            $"SP ④ 구현 2: my share by my record while my plan takes it, the piece in process counted — NotYet in the gap (9.3, coming {c93}) and at the bar (Grok's claim: {n1}, Grok elsewhere: {n2}, alone: {n3}, no gap publish: {n0}){(v1 == "" ? "" : " " + v1)}{(v2 == "" ? "" : " " + v2)}");
    }

    // ---- 4. the furnace with two takers and an onlooker, tick by tick
    sealed class Mem
    {
        public string Name; public int Idx, Exp, Got; public bool Taker, Ended; public double NextDec, NextLook, PubPhase, LookAt = -1;
        public int LookIn, LookOut; public SharePublishGate Gate = new SharePublishGate(); public SmeltComingGrace Grace = new SmeltComingGrace();
        public double NextPub;
    }
    public sealed class SimResult { public int[] Got = new int[3]; public int Publishes, Doubles; }
    // Gate: publishes through SharePublishGate (false: the old 2 s, no look); MsBoard: the board's rows timed in ms (false: seconds, as
    // before); Fresh: the take's SmeltTakeFresh (the 꺼내기 이른 끝 fix); Mine: my own share at the check — 0 as published, 1 by my record and
    // look now only while my last publish held one (구현 1), 2 by my record and look now while my plan takes it (검수 1 R1); InProcess: the
    // piece in process counted in my put share (the publish's and the check's, 검수 1 R1); Gap: seconds between the ore leaving the input
    // and the bar showing (D6, 0.6 s live); Third: the onlooker Gemini holds CopperBar (a plan claim of 2), so the takes count shares
    public sealed class Opt { public bool Gate, MsBoard, Fresh, InProcess, Third; public int Mine; public double Gap; }
    public static SimResult RunSim(int ea, int eb, double phA, double phB, double decB, Opt o, double piece = 7.3, double tMax = 300)
    {
        int n = ea + eb, taken = 0;
        int Done(double t) => t < 0 ? 0 : Math.Max(0, Math.Min(n, (int)Math.Floor(t / piece + 1e-9)));
        var reg = new ShareRegistry(); var board = new ShareBoard();
        var ms = new[] {
            new Mem { Name = "Claude", Idx = 0, Exp = ea, Taker = true, NextDec = 0.5, PubPhase = phA },
            new Mem { Name = "Grok", Idx = 1, Exp = eb, Taker = eb > 0, Ended = eb <= 0, NextDec = decB, PubPhase = phB },
            new Mem { Name = "Gemini", Idx = 2, Exp = 0, Taker = false, PubPhase = (phA + phB) / 2 } };
        var res = new SimResult();
        foreach (var m in ms) m.NextPub = m.PubPhase;
        void Publish(Mem m, double t)
        {
            long now = (long)Math.Round(t * 1000), at = (long)Math.Round(m.LookAt * 1000);
            int inProc = o.InProcess ? m.Grace.InProcess(GK, now) : 0;
            int left = AIShareClaims.BackedLeft(m.Exp, m.Got, m.LookOut, m.LookIn + inProc, m.Taker && !m.Ended);
            var p = new SharePublish { Member = m.Name, Index = m.Idx, Source = "llm:" + m.Name };
            if (left > 0) p.Backed.Add(new ShareBacked { Item = Item, Where = Key, Count = left, Now = Math.Min(left, m.LookOut) });
            if (o.Third && m.Idx == 2) p.Claims.Add(new ShareClaim { Member = m.Name, Item = Item, Count = 2, Source = p.Source, Step = 0, StepText = "craft CopperHelm" });
            reg.Publish(p, now);
            if (m.LookAt >= 0) board.PutStation(Row(m.Name, o.MsBoard ? at : at / 1000 * 1000, m.LookIn, m.LookOut));
            res.Publishes++;
        }
        for (double t = 0.1; t <= tMax && !(ms[0].Ended && ms[1].Ended); t += 0.1)
        {
            long now = (long)Math.Round(t * 1000);
            foreach (var m in ms)
            {
                int inN = n - Done(t), outN = Done(t - o.Gap) - taken;   // D6: the ore leaves when its piece is done, the bar shows Gap later
                // the look: a running take looks every tick (GoalDone); otherwise AIMemory.Observe about once a second
                bool looks = m.Taker && !m.Ended || t >= m.NextLook;
                if (looks) { m.LookIn = inN; m.LookOut = outN; m.LookAt = t; if (t >= m.NextLook) m.NextLook = t + 1.0; }
                if (m.Taker && !m.Ended)
                {
                    int transit = m.Grace.Transit(GK, inN, outN, m.Got, now);
                    reg.BackedAt(m.Name, Item, Key, out int mn, out int mc, out int on, out int oc);
                    int pubNow = mn;
                    // AIShare.BackedAt: my own share by my record and my look now
                    int fresh = AIShareClaims.BackedLeft(m.Exp, m.Got, outN, inN + (o.InProcess ? transit : 0), true);
                    if (o.Mine == 1) AIShareClaims.MineFresh(mn + mc > 0, fresh, outN, ref mn, ref mc);
                    else if (o.Mine == 2) AIShareClaims.MineFresh(true, fresh, outN, ref mn, ref mc);
                    bool shareOn = mn + mc + on + oc > 0 || AIPlanShare.HeldByOthers(reg, m.Name, Item, now); int tk = outN, cm = inN;
                    if (shareOn)
                    {
                        var st = Stock(board); var c = reg.Count(m.Name, Item, st, now);
                        if (o.Fresh) { var fm = SmeltTakeFresh.Of(outN, inN, transit, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, st.StationOut.TryGetValue(Key, out int ob) ? ob : -1, o.Mine == 2 ? pubNow : -1); tk = fm.Takeable; cm = fm.ComingMine; }
                        else { tk = AIShareClaims.TakeableMine(outN, on, c.UsableNow, mn); cm = AIShareClaims.ComingMine(inN, c.UsableNow, c.UsableWithComing, mc, oc); }
                        if (m.Idx == 0 && outN == 1 && mn >= 1 && on >= 1) res.Doubles++;
                    }
                    m.Grace.NoteMine(cm, transit);
                    if (transit > 0) cm += shareOn ? m.Grace.MineInTransit(transit) : transit;
                    int need = m.Exp - m.Got;
                    var e = AISmeltRules.TakeOutcome(m.Got, m.Exp, need, true, tk, cm, "", out _, Key, Item);
                    if (e == TakeEnd.Done) { m.Ended = true; m.Gate.Force(); }
                    else if (t >= m.NextDec)
                    {
                        int take = Math.Min(Math.Min(tk, outN), need);
                        if (take > 0) { m.Got += take; taken += take; m.LookOut -= take; }   // the take is seen in the next look; the put record's taken moves now
                        m.NextDec = t + 0.5;
                    }
                }
                if (o.Gate)
                {
                    long look = m.LookAt < 0 ? 0 : SharePublishGate.LookPart(Key, m.LookIn > 0 ? Ore : "", m.LookIn, Item, m.LookOut) + SharePublishGate.LoadPart(Key, m.Exp, m.Got);
                    if (m.Gate.Due(m.Ended ? "done" : "take", look, (float)(t + m.PubPhase)) != null) Publish(m, t);
                }
                else if (t >= m.NextPub || m.Ended && m.Gate.PlanSig == null) { Publish(m, t); m.NextPub = t + AIShareRules.RepublishSeconds; m.Gate.PlanSig = "x"; }
            }
        }
        for (int i = 0; i < 3; i++) res.Got[i] = ms[i].Got;
        return res;
    }
    static void Sim()
    {
        var before = new Opt();
        var takeFix = new Opt { Fresh = true };
        var gateAsPub = new Opt { Gate = true, MsBoard = true, Fresh = true };
        var impl1 = new Opt { Gate = true, MsBoard = true, Fresh = true, Mine = 1 };
        var all = new Opt { Gate = true, MsBoard = true, Fresh = true, Mine = 2, InProcess = true };
        var shared = new Opt { Gate = true, MsBoard = true, Mine = 2, InProcess = true };
        var secBoard = new Opt { Gate = true, Fresh = true, Mine = 2, InProcess = true };
        Opt[] modes = { before, takeFix, gateAsPub, impl1, all, shared, secBoard };
        // the forms: 4+4, 12+4, 1+2, 2+2 (TE2's) as before; then with the D6 gap (0.6 s) and Gemini holding CopperBar (검수 1 R1), also 12 alone
        // (k1a). Publish phases 10×10 and Grok's decision phase 0.5 / 0.3 (it may take a shared bar first)
        foreach (var (ea, eb, gap, third) in new[] { (4, 4, 0.0, false), (12, 4, 0.0, false), (1, 2, 0.0, false), (2, 2, 0.0, false),
                                                    (12, 0, 0.6, true), (4, 4, 0.6, true), (12, 4, 0.6, true), (1, 2, 0.6, true) })
        {
            var n = new Dictionary<Opt, int>(); int oldPub = 0, newPub = 0, doubles = 0, runs = 0; string bad = "";
            foreach (var m in modes) { n[m] = 0; m.Gap = gap; m.Third = third; }
            foreach (double decB in eb > 0 ? new[] { 0.5, 0.3 } : new[] { 0.5 })
                for (int pa = 0; pa < 10; pa++) for (int pb = 0; pb < 10; pb++)
                {
                    double a = pa * 0.2, b = pb * 0.2; runs++;
                    foreach (var m in modes)
                    {
                        var r = RunSim(ea, eb, a, b, decB, m);
                        if (r.Got[0] < ea || r.Got[1] < eb) { n[m]++; if (m == all) bad = $"phases {a:0.0}/{b:0.0} dec {decB}: {r.Got[0]}/{ea} {r.Got[1]}/{eb}"; }
                        if (m == takeFix) oldPub += r.Publishes; else if (m == all) { newPub += r.Publishes; doubles += r.Doubles; }
                    }
                }
            string name = $"{ea}+{eb}{(gap > 0 ? $", D6 gap {gap} s" : "")}{(third ? ", Gemini holds CopperBar" : "")}";
            Program.Check(n[all] == 0 && n[shared] == 0 && n[secBoard] == 0 && (!third || n[impl1] > 0),
                $"SP sim {name} ({runs} runs): short — before {n[before]}, take fix only {n[takeFix]}, + publish gate (my share as published) {n[gateAsPub]}, 구현 1 (my share now while published) {n[impl1]}, all {n[all]}, shared fixes only {n[shared]}, board in seconds {n[secBoard]}{(bad == "" ? "" : " — " + bad)}; ticks where both held one bar as Now {doubles}");
            Program.Check(newPub <= oldPub * 2, $"SP sim {name}: publishes {newPub} against {oldPub} with the 2 s only (×{(double)newPub / Math.Max(1, oldPub):0.00})");
        }
    }
}
