// 꺼내기 이른 끝 (base14 실기 k1a t=1955.8 11/12, sl-k1 t=2932.6 3/4; work/2026-11/2026-11-14-꺼내기이른끝/fix.md): a furnace and one
// member's take run tick by tick on the Core the game uses — SmeltComingGrace (the piece in process), the share registry (the member's
// backed share published every RepublishSeconds, the board's station row from that publish), AIShareClaims / SmeltTakeFresh (what is
// mine now / coming) and AISmeltRules.TakeOutcome (the step's end). The take checks every tick (GoalDone) before the publish of that
// tick (AIBody: the goal, then AIShare.Tick); it acts at its decision times (a take, else a wait of WaitSeconds as the game's C2 rule).
using System;
using System.Collections.Generic;

public static class TakeEarlyEndTests
{
    const string Me = "Claude", Item = "CopperBar", Key = "station:Furnace@-83,29", GK = Key + "|" + Item;

    // The furnace as the live log shows it: the ore of a piece stays in the input until the piece is done (k1a t=1950.7: input 1, 5 s
    // left; sl-k1 t=2930.1: 3 s left; k1-putback t=728.6: 2 s left), and the bar shows gap seconds after the ore left (0: the same tick).
    sealed class Furnace
    {
        public int N; public double Start, Piece, Gap; public int Taken;
        int Count(double t, double shift) => Math.Max(0, Math.Min(N, (int)Math.Floor((t - shift - Start) / Piece + 1e-9)));
        public int Input(double t) => N - Count(t, 0);
        public int Out(double t) => Count(t, Gap) - Taken;
        public float TimerLeft(double t) { int d = Count(t, 0); return d >= N ? -1f : (float)(Start + (d + 1) * Piece - t); }
    }

    public sealed class Result { public int Got; public double EndT; public string Text = ""; public TakeEnd End; }

    // n results put at t=0; count: the take's count (0: none — the walk's need, n − got, as k1a); fresh: SmeltTakeFresh (false: the
    // composition before this fix); pubPhase: when the first republish falls after the put.
    public static Result Run(int n, int count, double piece, double gap, double pubPhase, bool fresh, double tMax = 200)
    {
        var f = new Furnace { N = n, Start = 0, Piece = piece, Gap = gap };
        var r = new SmeltRecipe(Item, "CopperOre", 1, 7f);
        var reg = new ShareRegistry(); var grace = new SmeltComingGrace(); var stock = new ShareStock { ChestsKnown = true };
        int got = 0; double nextDecision = 0.5, nextPub = pubPhase; const double dt = 0.1;
        void Publish(double t)
        {
            int inN = f.Input(t), outN = f.Out(t);
            int left = AIShareClaims.BackedLeft(n, got, outN, inN, true);   // AISmelt.PutBackedNow: min(Expected − Taken, out + still to come)
            var p = new SharePublish { Member = Me, Index = 0, Source = "llm:claude#8" };
            if (left > 0) p.Backed.Add(new ShareBacked { Item = Item, Where = Key, Count = left, Now = Math.Min(left, outN), Why = "내가 넣은 CopperOre의 결과" });
            reg.Publish(p, (long)(t * 1000));
            stock = new ShareStock { ChestsKnown = true, StationNow = outN, StationComing = inN };   // AIShare.UploadMemory: the board's row from this look
            stock.AtStation[Key] = outN + inN; stock.StationOut[Key] = outN;
        }
        Publish(0);
        for (double t = dt; t <= tMax; t += dt)
        {
            long ms = (long)Math.Round(t * 1000);
            int inN = f.Input(t), outN = f.Out(t);
            // AISmelt.TakeShareOf (no count: the walk's need left; a count: count − got)
            int transit = grace.Transit(GK, inN, outN, got, ms);
            reg.BackedAt(Me, Item, Key, out int mn, out int mc, out int on, out int oc);
            bool shareOn = mn + mc + on + oc > 0;
            int takeable = outN, comingMine = inN;
            if (shareOn)
            {
                var c = reg.Count(Me, Item, stock, ms);
                if (fresh)
                {
                    var fm = SmeltTakeFresh.Of(outN, inN, transit, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, stock.StationOut.TryGetValue(Key, out int ob) ? ob : -1);
                    takeable = fm.Takeable; comingMine = fm.ComingMine;
                }
                else { takeable = AIShareClaims.TakeableMine(outN, on, c.UsableNow, mn); comingMine = AIShareClaims.ComingMine(inN, c.UsableNow, c.UsableWithComing, mc, oc); }
            }
            grace.NoteMine(comingMine, transit);
            if (transit > 0) comingMine += shareOn ? grace.MineInTransit(transit) : transit;
            int needLeft = count > 0 ? count - got : n - got;
            // AISmelt.GoalDone
            var end = AISmeltRules.TakeOutcome(got, count, needLeft, true, takeable, comingMine, "", out string text, Key, Item);
            if (end != TakeEnd.NotYet) return new Result { Got = got, EndT = t, Text = text, End = end };
            // the C2 rules at a decision time: a take of what is mine, else a wait beside the station
            if (t >= nextDecision)
            {
                int take = Math.Min(Math.Min(takeable, outN), needLeft);
                if (take > 0) { got += take; f.Taken += take; nextDecision = t + 0.5; }
                else if (comingMine > 0)
                {
                    var v = new SmeltView { Key = Key, InputItem = inN > 0 ? "CopperOre" : "", InputN = inN, OutputItem = Item, OutputN = outN, TimerLeft = f.TimerLeft(t), Visible = true };
                    nextDecision = t + AISmeltRules.WaitSeconds(AISmeltRules.Remaining(v, r), r.Seconds);
                }
                else nextDecision = t + 0.5;
            }
            if (t >= nextPub) { Publish(t); nextPub += AIShareRules.RepublishSeconds; }
        }
        return new Result { Got = got, EndT = tMax, Text = "time out", End = TakeEnd.NotYet };
    }

    public static void Run()
    {
        // 1. the live forms, every publish phase (0.0 … 1.9 s after the put)
        foreach (var (n, count, piece, gap, name) in new[] {
            (12, 0, 7.3, 0.0, "k1a 12 put, take with no count, the bar out the tick the ore leaves"),
            (4, 4, 7.3, 0.0, "sl-k1 4 put, take 4"),
            (12, 0, 7.3, 0.6, "k1a with the D6 gap 0.6 s"),
            (12, 12, 8.7, 0.0, "12 put, take 12, 8.7 s a piece") })
        {
            int oldShort = 0, newShort = 0; double oldEnd = 0; string oldText = "", bad = "";
            for (int ph = 0; ph < 20; ph++)
            {
                var o = Run(n, count, piece, gap, ph * 0.1, false);
                var w = Run(n, count, piece, gap, ph * 0.1, true);
                if (o.Got < n) { oldShort++; oldEnd = o.EndT; oldText = o.Text; }
                if (w.Got != n || w.End != TakeEnd.Done) { newShort++; bad = $"phase {ph * 0.1:0.0}: {w.Got}/{n} {w.End} t={w.EndT:0.0} {w.Text}"; }
            }
            Program.Check(oldShort > 0, $"TE {name}: before — the take ends one short in {oldShort}/20 publish phases (e.g. t={oldEnd:0.0}: {oldText})");
            Program.Check(newShort == 0, $"TE {name}: after — {n}/{n} in every publish phase{(bad == "" ? "" : " — " + bad)}");
        }
        // the k1a end: the last piece done at 12 × 7.3 = 87.6 s; before, the step ends there with 11 ('나올 것이 더 없음', no shortfall words)
        var k1aOld = Run(12, 0, 7.3, 0.0, 1.0, false); var k1aNew = Run(12, 0, 7.3, 0.0, 1.0, true);
        Program.Check(k1aOld.Got == 11 && Math.Abs(k1aOld.EndT - 87.6) < 0.15 && k1aOld.Text.Contains("나올 것이 더 없음(이번 단계 가방 확보 11개)"),
            $"TE k1a: before — ends at the bar's own tick {k1aOld.EndT:0.0} with 11 ({k1aOld.Text})");
        Program.Check(k1aNew.Got == 12 && k1aNew.End == TakeEnd.Done && k1aNew.EndT < 89.0, $"TE k1a: after — the 12th bar taken at once, done {k1aNew.Got}/12 at {k1aNew.EndT:0.0} ({k1aNew.Text})");
        var slOld = Run(4, 4, 7.3, 0.0, 1.0, false); var slNew = Run(4, 4, 7.3, 0.0, 1.0, true);
        Program.Check(slOld.Got == 3 && slOld.Text.Contains("1개 모자람") && slNew.Got == 4 && slNew.Text.Contains("4/4"),
            $"TE sl-k1: before 3/4 '{slOld.Text}', after '{slNew.Text}'");

        // 2. the re-split itself
        int mn = 0, mc = 1, on = 0, oc = 0;
        SmeltTakeFresh.Resplit(1, 0, ref mn, ref mc, ref on, ref oc);
        Program.Check(mn == 1 && mc == 0, "TE resplit: my backed piece published as coming, now in the output and nothing in the input → mine now");
        mn = 0; mc = 1; SmeltTakeFresh.Resplit(0, 1, ref mn, ref mc, ref on, ref oc);
        Program.Check(mn == 0 && mc == 1, "TE resplit: the piece in process (transit) keeps my backed share coming");
        mn = 1; mc = 0; SmeltTakeFresh.Resplit(0, 0, ref mn, ref mc, ref on, ref oc);
        Program.Check(mn == 0 && mc == 0, "TE resplit: my backed bar already taken (output 0 now) is no longer mine now — never more than the station holds");
        mn = 0; mc = 1; on = 0; oc = 1;
        SmeltTakeFresh.Resplit(1, 1, ref mn, ref mc, ref on, ref oc);
        Program.Check(on == 0 && oc == 1 && mn == 0 && mc == 1, "TE resplit: one of two came out, whose not known (each one's coming fits the input) — nobody's now, both still coming (review-2: no guess for me)");
        mn = 0; mc = 0; on = 0; oc = 1;
        SmeltTakeFresh.Resplit(1, 0, ref mn, ref mc, ref on, ref oc);
        var o2 = SmeltTakeFresh.Of(1, 0, 0, 0, 0, 0, 1, 0, 0, 0);
        Program.Check(on == 1 && oc == 0 && o2.Takeable == 0 && o2.ComingMine == 0, "TE resplit: another's backed bar that just came out is theirs — not takeable for me");
        // a free bar (no backed share, someone else claims CopperBar elsewhere): the board's output behind the look
        var free = SmeltTakeFresh.Of(1, 0, 0, 0, 0, 0, 0, 0, 1, 0);
        Program.Check(free.Takeable == 1 && free.UsableNow == 1, "TE pool: a free bar that came out since the board's row joins the pool now (takeable 1, not 'nothing more')");
        var gone = SmeltTakeFresh.Of(0, 0, 0, 0, 0, 0, 0, 1, 1, 1);
        Program.Check(gone.Takeable == 0 && gone.UsableNow == 0, "TE pool: a bar the board still shows but the look does not (taken since) leaves the pool now");
        var same = SmeltTakeFresh.Of(1, 3, 0, 1, 3, 0, 0, 0, 0, 1);
        Program.Check(!same.Moved && same.Takeable == 1 && same.ComingMine == 3, "TE: shares that agree with the look are used as they are (nothing moved)");
        RunTwo();
    }

    // 검수 R1 · R2 (review.md): two members backing one station. Each publishes its own Now = min(left, out) (AIShare.PutBacked), so both
    // often hold the same bar as Now; the re-split keeps each published Now (no more than the output) and moves to now only what no longer
    // fits in what comes — my share is never lost to theirs, and theirs is never counted mine.
    static SmeltTakeMine Look(ShareRegistry reg, string me, int outN, int inN, long ms, int boardOut = -1, int boardIn = -1)
    {
        reg.BackedAt(me, Item, Key, out int mn, out int mc, out int on, out int oc);
        if (boardOut < 0) { boardOut = outN; boardIn = inN; }
        var st = new ShareStock { ChestsKnown = true, StationNow = boardOut, StationComing = boardIn }; st.AtStation[Key] = boardOut + boardIn; st.StationOut[Key] = boardOut;
        var c = reg.Count(me, Item, st, ms);
        return SmeltTakeFresh.Of(outN, inN, 0, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, boardOut);
    }
    static void PubBacked(ShareRegistry reg, string m, int idx, int count, int now, long ms)
    {
        var p = new SharePublish { Member = m, Index = idx, Source = "llm:" + m };
        if (count > 0) p.Backed.Add(new ShareBacked { Item = Item, Where = Key, Count = count, Now = now });
        reg.Publish(p, ms);
    }
    public static void RunTwo()
    {
        // A: Claude put 1 first (its bar is out), Grok put 2 after (in the input); published Claude 1/Now 1, Grok 2/Now 1
        var ra = new ShareRegistry(); PubBacked(ra, Me, 0, 1, 1, 1000); PubBacked(ra, "Grok", 1, 2, 1, 1000);
        var aC = Look(ra, Me, 1, 2, 2000); var aG = Look(ra, "Grok", 1, 2, 2000);
        var aEnd = AISmeltRules.TakeOutcome(0, 1, 1, true, aC.Takeable, aC.ComingMine, "", out string aText, Key, Item);
        // Grok's own publish also holds that bar as Now (Count 2, Now = min(2, out 1)) — both seeing it as theirs comes from the publishes
        // (the same in the base form; the shared side's), so for Grok only: its 2 are not lost (now + coming = 2)
        Program.Check(aC.Takeable == 1 && aEnd == TakeEnd.NotYet && aG.Takeable + aG.ComingMine == 2,
            $"TE2 A: my bar out, Grok's 2 in, both published the bar as Now — I may take it (takeable {aC.Takeable}, not '{aText}'); Grok's 2 kept ({aG.Takeable} now + {aG.ComingMine} coming)");
        // B (review trace 4+4, t=29.3): out 2, in 4; published Claude 2/Now 2 (got 2 of 4), Grok 4/Now 2
        var rb = new ShareRegistry(); PubBacked(rb, Me, 0, 2, 2, 1000); PubBacked(rb, "Grok", 1, 4, 2, 1000);
        var bC = Look(rb, Me, 2, 4, 2000);
        var bEnd = AISmeltRules.TakeOutcome(2, 4, 2, true, bC.Takeable, bC.ComingMine, "", out string bText, Key, Item);
        Program.Check(bC.Takeable == 2 && bEnd == TakeEnd.NotYet, $"TE2 B: 4+4 with out 2 / in 4 — my 2 in the output are takeable ({bC.Takeable}/{bC.ComingMine}), not 'Done 2/4' ({bText})");
        int mn = 1, mc = 0, on = 1, oc = 2; SmeltTakeFresh.Resplit(1, 2, ref mn, ref mc, ref on, ref oc);
        Program.Check(mn == 1 && mc == 0 && on == 1 && oc == 2, "TE2 resplit: shares that fit the look are kept as published (A: no Now cut away, nothing lost)");

        // the two-member furnace, 10×10 publish phases each (7.3 s a piece, counted takes of their own puts, Claude put first)
        // C (review R3): Grok took its own bar since its publish (Now 1 stale), then my last bar came out (I published coming 1); got 3 of 4
        var rc = new ShareRegistry(); PubBacked(rc, Me, 0, 1, 0, 1000); PubBacked(rc, "Grok", 1, 1, 1, 1000);
        var cC = Look(rc, Me, 1, 0, 2000);
        var cEnd = AISmeltRules.TakeOutcome(3, 4, 1, true, cC.Takeable, cC.ComingMine, "", out string cText, Key, Item);
        Program.Check(cC.Takeable == 1 && cEnd == TakeEnd.NotYet, $"TE2 C: my last bar out while Grok's stale Now still holds one — takeable {cC.Takeable}, not '{cText}'");
        // D: no backed share of mine, Grok's 1 still coming; a free bar came out between publishes (board out 0 / in 2, now out 1 / in 1)
        var rd = new ShareRegistry(); PubBacked(rd, Me, 0, 0, 0, 1000); PubBacked(rd, "Grok", 1, 1, 0, 1000);
        var dC = Look(rd, Me, 1, 1, 2000, 0, 2);
        Program.Check(dC.Takeable == 1, $"TE2 D: a free bar that came out between publishes is takeable ({dC.Takeable})");
        // review-2 (1+2, phases 0.0/1.2, t=14.9): Grok got 1 of 2; out 0, in 1 (its own last ore); Claude's stale publish still 'coming 1'
        var re = new ShareRegistry(); PubBacked(re, Me, 0, 1, 0, 1000); PubBacked(re, "Grok", 1, 1, 0, 1000);
        var eG = Look(re, "Grok", 0, 1, 2000);
        var eEnd = AISmeltRules.TakeOutcome(1, 2, 1, true, eG.Takeable, eG.ComingMine, "", out string eText, Key, Item);
        var (e1, e2) = Two(true, 0.0, 1.2, 1, 2);
        Program.Check(eG.ComingMine >= 1 && eEnd == TakeEnd.NotYet && e1 == 1 && e2 == 2,
            $"TE2 1+2 (0.0/1.2): another's stale 'coming 1' does not take the input from my own last ore — Grok waits (coming {eG.ComingMine}, not '{eText}'); the run ends 1/1 · {e2}/2");

        foreach (var (ea, eb, all) in new[] { (4, 4, false), (12, 4, false), (1, 2, false), (2, 2, false) })
        {
            int oldShort = 0, newShort = 0, newOnly = 0, maxNew = 0;
            for (int pa = 0; pa < 10; pa++) for (int pb = 0; pb < 10; pb++)
            {
                var (oa, ob) = Two(false, pa * 0.2, pb * 0.2, ea, eb); var (na, nb) = Two(true, pa * 0.2, pb * 0.2, ea, eb);
                bool os = oa < ea || ob < eb, ns = na < ea || nb < eb;
                if (os) oldShort++; if (ns) newShort++; if (ns && !os) newOnly++;
                maxNew = Math.Max(maxNew, Math.Max(ea - na, eb - nb));
            }
            Program.Check(newOnly == 0 && maxNew <= 1 && newShort <= oldShort && (!all || newShort == 0),
                $"TE2 sim {ea}+{eb}: short before {oldShort}/100, after {newShort}/100 (after only {newOnly}), most short after {maxNew} — none short only after the fix, at most 1" + (all ? ", every phase full" : ""));
        }
    }
    // two members (Claude put ea first, Grok eb after), each with its own publish phase; returns what each got
    static (int, int) Two(bool fresh, double phA, double phB, int ea, int eb, double piece = 7.3, double tMax = 300)
    {
        int n = ea + eb, taken = 0;
        int Done(double t) => Math.Max(0, Math.Min(n, (int)Math.Floor(t / piece + 1e-9)));
        var reg = new ShareRegistry(); var board = new ShareStock { ChestsKnown = true, StationComing = n };
        string[] name = { Me, "Grok" }; int[] exp = { ea, eb }, got = { 0, 0 }; bool[] ended = { false, false };
        double[] nextPub = { phA, phB }, nextDec = { 0.5, 0.5 }; var gr = new[] { new SmeltComingGrace(), new SmeltComingGrace() };
        void Publish(int i, double t)
        {
            int inN = n - Done(t), outN = Done(t) - taken, left = AIShareClaims.BackedLeft(exp[i], got[i], outN, inN, !ended[i]);
            PubBacked(reg, name[i], i, left, Math.Min(left, outN), (long)(t * 1000));
            board = new ShareStock { ChestsKnown = true, StationNow = outN, StationComing = inN }; board.AtStation[Key] = outN + inN; board.StationOut[Key] = outN;
        }
        Publish(0, 0); Publish(1, 0);
        for (double t = 0.1; t <= tMax && !(ended[0] && ended[1]); t += 0.1)
        {
            long ms = (long)Math.Round(t * 1000);
            for (int i = 0; i < 2; i++)
            {
                if (ended[i]) continue;
                int inN = n - Done(t), outN = Done(t) - taken;
                int transit = gr[i].Transit(GK, inN, outN, got[i], ms);
                reg.BackedAt(name[i], Item, Key, out int mn, out int mc, out int on, out int oc);
                bool shareOn = mn + mc + on + oc > 0; int tk = outN, cm = inN;
                if (shareOn)
                {
                    var c = reg.Count(name[i], Item, board, ms);
                    if (fresh) { var fm = SmeltTakeFresh.Of(outN, inN, transit, mn, mc, on, oc, c.UsableNow, c.UsableWithComing, board.StationOut.TryGetValue(Key, out int ob) ? ob : -1); tk = fm.Takeable; cm = fm.ComingMine; }
                    else { tk = AIShareClaims.TakeableMine(outN, on, c.UsableNow, mn); cm = AIShareClaims.ComingMine(inN, c.UsableNow, c.UsableWithComing, mc, oc); }
                }
                gr[i].NoteMine(cm, transit);
                if (transit > 0) cm += shareOn ? gr[i].MineInTransit(transit) : transit;
                int need = exp[i] - got[i];
                var e = AISmeltRules.TakeOutcome(got[i], exp[i], need, true, tk, cm, "", out _, Key, Item);
                if (e == TakeEnd.Done) { ended[i] = true; Publish(i, t); continue; }
                if (t >= nextDec[i]) { int take = Math.Min(Math.Min(tk, outN), need); if (take > 0) { got[i] += take; taken += take; } nextDec[i] = t + 0.5; }
                if (t >= nextPub[i]) { Publish(i, t); nextPub[i] += AIShareRules.RepublishSeconds; }
            }
        }
        return (got[0], got[1]);
    }
}
