// SORD — 공용 용광로 몫을 넣은 순서로 나누기 (2026-11-19 design.md v5, work/2026-11/2026-11-19-공용용광로-순서; Core/AISmeltOrder.cs).
// The order book (put lines in order, Allocate a read, the take written as Taken / Moved / Freed, Trimmed on strict terms, leave /
// come back / save) and, from the game side, the wiring read from the sources (SORD-W) and the off switch (SORD-OFF).
using System;
using System.Collections.Generic;
using System.IO;

public static partial class SmeltOrderTests
{
    const string F = "station:Furnace@-83,29", F2 = "station:Furnace@-70,29", Bar = "CopperBar", Ore = "CopperOre", Iron = "IronBar";
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run() { Alloc(); Trim(); Write(); Save(); Leave(); CountMetBack(); Wiring1(); }

    // a book with these signals: the members in holds take beside (Here) or not (Away); everyone else's lines are public
    static Func<SmeltOrderEntry, SmeltLineState> States(SmeltOrderBook b, Dictionary<string, SmeltLineState> st)
        => e => st != null && st.TryGetValue(e.Member, out var s) ? s : SmeltLineState.Public;
    static int SumNow(SmeltAlloc a) { int n = a.UNow; foreach (var r in a.Rows) n += r.Now; return n; }
    static int SumLeft(SmeltAlloc a) { int n = a.U; foreach (var r in a.Rows) n += r.Left; return n; }

    // ---- SORD1 배정
    static void Alloc()
    {
        var b = new SmeltOrderBook();
        b.NotePut("Claude", F, Bar, Ore, 12, 0); b.NotePut("Grok", F, Bar, Ore, 8, 7000);
        var hold = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["Grok"] = SmeltLineState.Here };
        var g = b.Allocate(F, Bar, 3, 17, "Grok", 0, null, States(b, hold));
        Program.Check(g.Rows.Count == 2 && g.Rows[0].E.Member == "Claude" && g.Rows[0].Now == 3 && g.Rows[0].Coming == 9 && g.MineNow == 0 && g.MineComing == 8 && g.AwayNow == 3 && g.AwayComing == 9 && g.U == 0,
            $"SORD1 the output goes by the order the puts went in: Claude 12 first, Grok 8 after — out 3 is Claude's (now {g.Rows[0].Now}, coming {g.Rows[0].Coming}); Grok now {g.MineNow}, coming {g.MineComing}");
        Program.Check(SumNow(g) == g.Out && SumLeft(g) == g.T, $"SORD1 one piece in one line: Σ now = out ({SumNow(g)} = {g.Out}), Σ left + U = out + in ({SumLeft(g)} = {g.T})");
        var c = b.Allocate(F, Bar, 3, 17, "Claude", 0, null, States(b, hold));
        Program.Check(c.MineNow == 3 && c.HereNow == 0 && c.HereComing == 8 && c.MineNow + g.MineNow + c.PublicNow <= 3,
            $"SORD1 one look, two members: the same bar is never both members' now (Claude {c.MineNow}, Grok {g.MineNow})");
        // a put right after my own line joins it; after another's line it is a new line at the back
        b.NotePut("Grok", F, Bar, Ore, 2, 9000); b.NotePut("Claude", F, Bar, Ore, 4, 10000);
        var l = b.Lines(F, Bar);
        Program.Check(l.Count == 3 && l[1].Results == 10 && l[2].Member == "Claude" && l[2].Results == 4, $"SORD1 Grok's second put joins its own last line (10), Claude's after it is a new line at the back ({l.Count} lines)");
        // U: what no line holds is at the back and public
        var u = new SmeltOrderBook(); u.NotePut("Claude", F, Bar, Ore, 2, 0);
        var ua = u.Allocate(F, Bar, 4, 1, "Grok", 0, null, States(u, hold));
        Program.Check(ua.Rows[0].Now == 2 && ua.UNow == 2 && ua.U == 3 && ua.PublicNow == 2 && ua.PublicComing == 1, $"SORD1 U at the back: lines 2, out 4 in 1 → Claude now 2, the rest public (U {ua.U}, now {ua.UNow})");
        // in flight: counted as the sender's taking in the read, nothing written
        var f = new SmeltOrderBook(); f.NotePut("Claude", F, Bar, Ore, 4, 0); f.NotePut("Grok", F, Bar, Ore, 4, 1000);
        var fa = f.Allocate(F, Bar, 2, 4, "Grok", 0, new List<(string, int)> { ("Claude", 2) }, States(f, hold));
        Program.Check(fa.Rows[0].Left == 2 && fa.Rows[0].Now == 2 && fa.MineNow == 0 && f.Lines(F, Bar)[0].Left == 4,
            $"SORD1 a take on its way (Claude 2) counts as Claude's taking in the read only (Claude left {fa.Rows[0].Left}, book {f.Lines(F, Bar)[0].Left})");
        // more in the lines than the station: cut from the front in the read only
        var x = new SmeltOrderBook(); x.NotePut("Claude", F, Bar, Ore, 12, 0); x.NotePut("Grok", F, Bar, Ore, 8, 1000);
        var xa = x.Allocate(F, Bar, 0, 15, "Grok", 0, null, States(x, hold));
        Program.Check(xa.CutInRead == 5 && xa.Rows[0].Left == 7 && xa.MineLeft == 8 && x.Lines(F, Bar)[0].Left == 12 && x.Lines(F, Bar)[0].Trimmed == 0,
            $"SORD1 an excess (lines 20, station 15) is cut from the front inside the read only (Claude {xa.Rows[0].Left}, Grok {xa.MineLeft}; book untouched)");
        // my piece in process counts for me only
        var p = new SmeltOrderBook(); p.NotePut("Claude", F, Bar, Ore, 1, 0);
        var pa = p.Allocate(F, Bar, 0, 0, "Claude", 1, null, States(p, hold)); var pg = p.Allocate(F, Bar, 0, 0, "Grok", 0, null, States(p, hold));
        Program.Check(pa.MineComing == 1 && pg.AwayComing == 0 && pg.CutInRead == 1, $"SORD1 my piece in process (D6) is coming for me ({pa.MineComing}); another's read has nothing there yet ({pg.AwayComing})");
        // a line of mine my plan does not hold is public (anyone's, mine too)
        var pub = b.Allocate(F, Bar, 3, 21, "Claude", 0, null, States(b, new Dictionary<string, SmeltLineState> { ["Grok"] = SmeltLineState.Here }));
        Program.Check(pub.MineNow == 0 && pub.PublicNow == 3 && pub.HereComing == 10, $"SORD1 a line whose owner holds no take of it is public, mine too (public now {pub.PublicNow})");
        // the state by the signals: Here / Away / Public (no signal, not present, Gone)
        var s = new SmeltOrderBook(); var e1 = s.NotePut("Claude", F, Bar, Ore, 3, 0);
        var sig = SmeltOrderRules.Signal("Claude", new List<PlanStep> { new PlanStep("smelt", Bar, 3, F, mode: "take") }, 0, s.LinesOf("Claude"), null, null, null, null);
        s.Signals["Claude"] = sig;
        var away = s.StateOf(e1, m => true);
        sig.Here = SmeltOrderBook.KeyOf(F, Bar); var here = s.StateOf(e1, m => true);
        var gone = s.StateOf(e1, m => false);
        Program.Check(away == SmeltLineState.Away && here == SmeltLineState.Here && gone == SmeltLineState.Public && s.StateOf(e1, null) == SmeltLineState.Here,
            $"SORD1 the line's state by its owner's signal: a take ahead {away}, taking beside {here}, owner not in the registry {gone}");
    }

    // ---- SORD1b Trimmed
    static void Trim()
    {
        SmeltOrderBook B() { var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 12, 0); b.NotePut("Grok", F, Bar, Ore, 8, 1000); return b; }
        // a host took 3 from the output: lines 20, station 17
        var b1 = B();
        int a0 = b1.ObserveExcess(F, Bar, 0, 17, true, false, 10000), a1 = b1.ObserveExcess(F, Bar, 0, 17, true, false, 15000), a2 = b1.ObserveExcess(F, Bar, 0, 17, true, false, 20500);
        Program.Check(a0 == 0 && a1 == 0 && a2 == 3 && b1.Lines(F, Bar)[0].Trimmed == 3 && b1.Lines(F, Bar)[1].Trimmed == 0,
            $"SORD1b the same excess for more than {SmeltOrderBook.TrimHoldMs / 1000} s (visible, nothing in flight) is confirmed from the front ({a0},{a1},{a2}; Claude trimmed {b1.Lines(F, Bar)[0].Trimmed})");
        // a take on its way: never confirmed, and the watch starts again
        var b2 = B();
        b2.ObserveExcess(F, Bar, 0, 17, true, false, 0); int f1 = b2.ObserveExcess(F, Bar, 0, 17, true, true, 11000), f2 = b2.ObserveExcess(F, Bar, 0, 17, true, false, 12000), f3 = b2.ObserveExcess(F, Bar, 0, 17, true, false, 21000);
        Program.Check(f1 == 0 && f2 == 0 && f3 == 0 && b2.Lines(F, Bar)[0].Trimmed == 0, "SORD1b a take in flight (sent, not confirmed) is no excess: nothing confirmed, the 10 s start again after it");
        // the D6 gap: one piece between the input and the output for 0.6 s
        var b3 = B(); int d1 = b3.ObserveExcess(F, Bar, 0, 19, true, false, 0), d2 = b3.ObserveExcess(F, Bar, 1, 19, true, false, 600), d3 = b3.ObserveExcess(F, Bar, 1, 19, true, false, 30000);
        Program.Check(d1 + d2 + d3 == 0 && b3.Lines(F, Bar)[0].Trimmed == 0, "SORD1b the D6 gap (a piece out of the input, not in the output yet, 0.6 s) never trims");
        // a remembered (out of view) value never confirms
        var b4 = B(); b4.ObserveExcess(F, Bar, 0, 10, false, false, 0); int r1 = b4.ObserveExcess(F, Bar, 0, 10, false, false, 60000);
        Program.Check(r1 == 0 && b4.Lines(F, Bar)[0].Trimmed == 0, "SORD1b an out-of-view (remembered) value never confirms a trim");
        // 9 s of excess: not yet
        var b5 = B(); b5.ObserveExcess(F, Bar, 0, 17, true, false, 0); int n9 = b5.ObserveExcess(F, Bar, 0, 17, true, false, 9000);
        Program.Check(n9 == 0, "SORD1b an excess seen for less than 10 s is not confirmed");
        // the excess shrinks meanwhile (a piece came back in the output): only the part that stood all the time
        var b6 = B(); b6.ObserveExcess(F, Bar, 0, 15, true, false, 0); b6.ObserveExcess(F, Bar, 0, 18, true, false, 5000); int s6 = b6.ObserveExcess(F, Bar, 0, 15, true, false, 11000);
        Program.Check(s6 == 2, $"SORD1b only the excess that stood the whole time is confirmed ({s6} of 5 / 2)");
        // lines go only after two looks with none of it, more than GraceMs apart
        var b7 = B(); b7.Lines(F, Bar)[1].Moved = 2;
        int e1 = b7.ObserveEmpty(F, Bar, true, true, 0), e2 = b7.ObserveEmpty(F, Bar, true, true, 1500), e3 = b7.ObserveEmpty(F, Bar, true, true, 2500);
        var l7 = b7.Lines(F, Bar);
        Program.Check(e1 == 0 && e2 == 0 && e3 == 2 && l7.Count == 1 && l7[0].Member == "Grok" && l7[0].MovedOpen == 2 && l7[0].Left == 0,
            $"SORD1b a station with none of it, seen twice more than {SmeltComingGrace.GraceMs} ms apart: the lines go (one with a moved share open stays for it) — {e1},{e2},{e3}");
        var b8 = B(); b8.ObserveEmpty(F, Bar, true, true, 0); b8.ObserveEmpty(F, Bar, true, false, 1000); int e8 = b8.ObserveEmpty(F, Bar, true, true, 3000);
        Program.Check(e8 == 0 && b8.Lines(F, Bar).Count == 2, "SORD1b a look with some of it between the two resets the count (the D6 gap is not 'none')");
    }

    // ---- SORD2 적기
    static void Write()
    {
        var hold = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["Grok"] = SmeltLineState.Here, ["Gemini"] = SmeltLineState.Here };
        // Claude 3 (Away), Gemini 2 (public: no hold), ChatGPT 4 (mine); out 9: ChatGPT takes its 4 and deposits the rest
        SmeltOrderBook B() { var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 3, 0); b.NotePut("Gemini", F, Bar, Ore, 2, 1000); b.NotePut("ChatGPT", F, Bar, Ore, 4, 2000); return b; }
        var st = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Away, ["ChatGPT"] = SmeltLineState.Here };
        var b1 = B(); var t1 = b1.NoteTake("ChatGPT", F, Bar, 9, 4, 9, 0, States(b1, st));
        var l1 = b1.Lines(F, Bar);
        Program.Check(t1.Mine == 4 && t1.MovedAll == 3 && t1.Moved[0].Member == "Claude" && t1.Freed == 2 && t1.Unknown == 0 && l1.Count == 1 && l1[0].Member == "Claude" && l1[0].Moved == 3,
            $"SORD2 my 4 → Taken; the rest by the output's order: Claude's Away 3 → Moved (its reservation), Gemini's public 2 → Freed ({t1.Mine}/{t1.MovedAll}/{t1.Freed})");
        // a Here line is never written by another's take (the deposit stops before it)
        var st2 = new Dictionary<string, SmeltLineState> { ["Claude"] = SmeltLineState.Here, ["ChatGPT"] = SmeltLineState.Here };
        var b2 = B(); var t2 = b2.NoteTake("ChatGPT", F, Bar, 6, 4, 9, 0, States(b2, st2));
        Program.Check(t2.MovedAll == 0 && t2.Freed == 2 && b2.Lines(F, Bar)[0].Left == 3, $"SORD2 Claude beside its take (Here): nothing of its line is written by another's take (moved {t2.MovedAll}, public {t2.Freed})");
        // hereToo (a clear after its 30 s wait): the Here line is moved
        var b2h = B(); var t2h = b2h.NoteTake("ChatGPT", F, Bar, 9, 4, 9, 0, States(b2h, st2), hereToo: true);
        Program.Check(t2h.MovedAll == 3, "SORD2 a clear after the Here wait moves the Here line too (Moved)");
        // received less than sent: the back part shrinks first
        var b3 = B(); var t3 = b3.NoteTake("ChatGPT", F, Bar, 6, 4, 9, 0, States(b3, st));
        Program.Check(t3.Mine == 4 && t3.MovedAll == 2 && t3.Freed == 0 && b3.Lines(F, Bar)[1].Freed == 0, $"SORD2 6 of 9 received: mine 4, then the front of the deposit (Claude 2), the back (Gemini) not written ({t3.MovedAll}/{t3.Freed})");
        // beyond every line: U (logged only)
        var b4 = new SmeltOrderBook(); b4.NotePut("ChatGPT", F, Bar, Ore, 2, 0);
        var t4 = b4.NoteTake("ChatGPT", F, Bar, 5, 5, 5, 0, States(b4, st));
        Program.Check(t4.Mine == 2 && t4.MineFreed == 0 && t4.Unknown == 3, $"SORD2 what no line holds (U) is said only: mine 2 from my line, {t4.Unknown} beyond the lines");
        // mine beyond my own lines comes out of public lines first (Freed, mine to use), never an Away line
        var b5 = B(); var t5 = b5.NoteTake("ChatGPT", F, Bar, 6, 6, 9, 0, States(b5, st));
        Program.Check(t5.Mine == 4 && t5.MineFreed == 2 && t5.MovedAll == 0 && b5.Lines(F, Bar)[0].Left == 3, $"SORD2 mine 6 (my 4 + the pool's 2): the pool part is Gemini's public line, never Claude's Away line ({t5.MineFreed}, Claude left {b5.Lines(F, Bar)[0].Left})");
        // a line with nothing left goes (Tidy); one with its moved share open stays
        var b6 = new SmeltOrderBook(); b6.NotePut("ChatGPT", F, Bar, Ore, 2, 0); b6.NoteTake("ChatGPT", F, Bar, 2, 2, 2, 0, States(b6, st));
        Program.Check(b6.Lines(F, Bar).Count == 0 && b1.Lines(F, Bar)[0].MovedOpen == 3, "SORD2 a line taken out goes; a line moved for its owner stays while its moved share is open");
    }

    // ---- SORD-SAVE
    static void Save()
    {
        var b = new SmeltOrderBook();
        b.NotePut("Claude", F, Bar, Ore, 12, 1000, 1); b.NotePut("Grok", F, Bar, Ore, 4, 2000); b.NotePut("Claude", F2, Iron, "IronOre", 3, 3000, 2);
        b.Lines(F, Bar)[0].Taken = 5; b.Lines(F, Bar)[0].Moved = 2; b.Lines(F, Bar)[0].MovedClosed = 1;
        b.OpenHold("Claude", F2, Iron, 3500);
        b.Export("Claude", out var t, out var n);
        SmeltOrderBook.FromSaved(t, n, out var lines, out var holds);
        Program.Check(t.Length == 3 * SmeltOrderBook.StringsPer && n.Length == 3 * SmeltOrderBook.NumbersPer && lines.Count == 2 && holds.Count == 1
            && lines[0].Station == F && lines[0].Results == 12 && lines[0].Taken == 5 && lines[0].Moved == 2 && lines[0].MovedClosed == 1 && lines[0].PutMs == 1000
            && lines[1].Per == 2 && holds[0].Station == F2 && holds[0].Output == Iron && holds[0].AtMs == 3500,
            $"SORD-SAVE my lines and my holds round trip (lines {lines.Count}, holds {holds.Count}; Grok's line not in mine)");
        var b2 = new SmeltOrderBook(); b2.NotePut("Grok", F, Bar, Ore, 4, 2000);
        string how = b2.Rejoin("Claude", lines, holds);
        var l2 = b2.Lines(F, Bar);
        Program.Check(how == "saved" && l2.Count == 2 && l2[0].Member == "Claude" && l2[0].Left == 5 && l2[1].Member == "Grok" && b2.HoldsOf("Claude").Count == 1,
            $"SORD-SAVE saved lines go in by their put time (Claude's 1000 before Grok's 2000), with the hold ({how})");
        // an old save: made again from the put records
        var old = SmeltOrderBook.FromLoads(new[] { new SmeltLoad { Key = F, Output = Bar, Input = Ore, PerOutput = 1, Expected = 6, PutUnix = 50 }, new SmeltLoad { Key = F2, Output = Iron, Input = "IronOre", PerOutput = 2, Expected = 0, PutUnix = 40 } });
        Program.Check(old.Count == 1 && old[0].Results == 6 && old[0].PutMs == 50000, "SORD-SAVE an old save (no book fields): its lines are made from the put records (one with nothing left: none)");
        // the smeltText layout stays (three lengths still read)
        var s5 = AISmeltRules.FromSaved(new[] { F, Bar, Ore }, new long[] { 1, 70, 4, 100, 110 });
        var s6 = AISmeltRules.FromSaved(new[] { F, Bar, Ore }, new long[] { 1, 70, 4, 100, 110, 1 });
        var s7 = AISmeltRules.FromSaved(new[] { F, Bar, Ore }, new long[] { 1, 70, 6, 0, 2, 100, 110 });
        Program.Check(s5[0].Expected == 4 && s6[0].Alerted && s7[0].Expected == 4, "SORD-SAVE smeltText's three layouts read as before");
        var mem = Src("AIMemory.cs"); var sm = Src("AISmelt.cs");
        Program.Check(mem.Contains("public string[] smeltOrderText") && mem.Contains("public long[] smeltOrderNum") && mem.Contains("public int smeltOrderSaved")
            && sm.Contains("AIShare.Order.Export(AIAgent.Cur.Name, out var ot, out var on); d.smeltOrderText = ot; d.smeltOrderNum = on; d.smeltOrderSaved = 1;")
            && sm.Contains("AIShare.Order.Rejoin(me, lines, holds)"), "SORD-SAVE wiring: memory.json's new fields, written by AISmelt.Export, read by Import (Rejoin)");
    }

    // ---- SORD-LEAVE (8장, 하2)
    static void Leave()
    {
        var b = new SmeltOrderBook(); b.NotePut("Claude", F, Bar, Ore, 5, 0); b.NotePut("Grok", F, Bar, Ore, 3, 1000);
        b.Signals["Claude"] = SmeltOrderRules.Signal("Claude", new List<PlanStep> { new PlanStep("smelt", Bar, 5, F, mode: "take") }, 0, b.LinesOf("Claude"), null, null, null, null);
        var e = b.Lines(F, Bar)[0];
        var before = b.StateOf(e, m => true);
        b.Withdraw("Claude");
        var after = b.StateOf(e, m => true);
        var a = b.Allocate(F, Bar, 5, 3, "Grok", 0, null, x => b.StateOf(x, m => true));
        Program.Check(before == SmeltLineState.Away && after == SmeltLineState.Public && e.Gone && a.Rows[0].E.Member == "Claude" && a.PublicNow == 5,
            $"SORD-LEAVE a member that left: its lines are public and Gone, their place kept ({before} → {after}; public now {a.PublicNow})");
        // it comes in again: the book's Gone lines win (newer), the saved ones are dropped
        e.Taken = 2;
        string how = b.Rejoin("Claude", new List<SmeltOrderEntry> { new SmeltOrderEntry { Station = F, Output = Bar, Input = Ore, Results = 5, PutMs = 0 } }, null);
        Program.Check(how == "book" && !e.Gone && b.Lines(F, Bar).Count == 2 && b.Lines(F, Bar)[0].Left == 3, $"SORD-LEAVE come in again: the book's lines win over the saved ones ({how}, left {b.Lines(F, Bar)[0].Left})");
        var pickup = new PlanStep("take", Bar, 1, Chest);
        b.Pickups("Claude").Add(pickup, F, Bar);
        b.Pickups("Grok").Add(pickup, F, Bar);
        b.Withdraw("Claude");
        Program.Check(!b.Pickups("Claude").TryGet(pickup, out _) && b.Pickups("Grok").TryGet(pickup, out _),
            "SORD-LEAVE withdrawing forgets only the departing member's pickup links");
        b.Clear();
        Program.Check(!b.Pickups("Grok").TryGet(pickup, out _) && b.Lines(F, Bar).Count == 0 && b.Signals.Count == 0,
            "SORD-LEAVE clearing the world drops its order lines, signals and pickup links");
        string lifecycle = Src("AIShare.cs");
        Program.Check(lifecycle.Contains("Order.Withdraw(member)") && lifecycle.Contains("Order.Clear()"),
            "SORD-LEAVE the game forwards member departure and world teardown to the order book");
    }

    // ---- Counted take completed with open MovedOpen: runs production AISmelt.Confirmed, OrderBack, GoalDone, and PickupAfterStep
    static void CountMetBack()
    {
        var server = new SmeltScene.World();
        var player = new SmeltScene.Entity();

        void SetupMovedOpen(int goalCount, int depositedInChest)
        {
            SmeltScene.AISmelt.Reset(F, Bar, goalCount);
            var entry = SmeltScene.AIShare.Order.NotePut("Claude", F, Bar, Ore, 4, 0);
            entry.Taken = 2;
            entry.Moved = 2;   // MovedOpen == 2, Left == 0
            if (depositedInChest > 0)
            {
                SmeltScene.AIShare.Registry.AddOwed("ChatGPT", Bar, depositedInChest, "Claude", Chest, "order", 0, from: F, fromOrder: true);
                SmeltScene.AIShare.Registry.StoreConfirmed("ChatGPT", Bar, depositedInChest, Chest, true, 10);
                SmeltScene.AIShare.ChestStock[Chest] = depositedInChest;
            }
        }

        // 1) Own share 1/2 short + open MovedOpen -> enters OrderBack:
        //    (a) chest deposit visible -> GoalDone ends Moved and adds pickup step
        SetupMovedOpen(goalCount: 2, depositedInChest: 2);
        SmeltScene.AISmelt.SeedOwnReceived(1);
        bool shortMovedDone = SmeltScene.AISmelt.GoalDone(server, player, out string shortMovedText);
        var shortMovedPick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);
        //    (b) deposit not visible yet -> GoalDone returns false (Unsure wait, no pickup step)
        SetupMovedOpen(goalCount: 2, depositedInChest: 0);
        SmeltScene.AISmelt.SeedOwnReceived(1);
        bool shortUnsureDone = SmeltScene.AISmelt.GoalDone(server, player, out _);
        var shortUnsurePick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);

        // 2) Own share 2/2 met + open MovedOpen -> OrderBack returns AsBefore early -> GoalDone finishes Done with NO pickup step
        //    (a) even with deposited chest share present
        SetupMovedOpen(goalCount: 2, depositedInChest: 2);
        SmeltScene.AISmelt.SeedOwnReceived(2);
        bool metChestDone = SmeltScene.AISmelt.GoalDone(server, player, out string metChestText);
        var metChestPick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);
        //    (b) even with no chest deposit visible (would stall in Unsure if early guard were missing)
        SetupMovedOpen(goalCount: 2, depositedInChest: 0);
        SmeltScene.AISmelt.SeedOwnReceived(2);
        bool metUnsureDone = SmeltScene.AISmelt.GoalDone(server, player, out string metUnsureText);
        var metUnsurePick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);

        // 3) Unspecified count (count == 0) + got >= 1 + open MovedOpen -> enters OrderBack (not early-completed):
        //    (a) deposit in chest -> ends Moved with pickup step
        SetupMovedOpen(goalCount: 0, depositedInChest: 2);
        SmeltScene.AISmelt.SeedOwnReceived(2);
        bool uncountedMovedDone = SmeltScene.AISmelt.GoalDone(server, player, out _);
        var uncountedMovedPick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);
        //    (b) deposit not visible yet -> GoalDone returns false (Unsure wait, no pickup step)
        SetupMovedOpen(goalCount: 0, depositedInChest: 0);
        SmeltScene.AISmelt.SeedOwnReceived(2);
        bool uncountedUnsureDone = SmeltScene.AISmelt.GoalDone(server, player, out _);
        var uncountedUnsurePick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);

        // 4) Furnace take receives 3 total with own share 1 of 2 (x.Mine == 1) through production Confirmed -> GoalDone:
        //    s.received accumulates own share only (1, not 3), so count 2 is NOT met -> still enters OrderBack
        SetupMovedOpen(goalCount: 2, depositedInChest: 2);
        SmeltScene.AISmelt.Confirmed(
            new SmeltScene.AISmelt.Selection { Key = F, Mode = "take", Output = Bar, Mine = 1, GoalRevision = SmeltScene.AIGoals.GoalRevision },
            units: 0, received: 3, after: new SmeltView { Key = F, Visible = true });
        int ownCountAfterTake = SmeltScene.AISmelt.S.received;
        bool othersMovedDone = SmeltScene.AISmelt.GoalDone(server, player, out _);
        var othersMovedPick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);

        SetupMovedOpen(goalCount: 2, depositedInChest: 0);
        SmeltScene.AISmelt.Confirmed(
            new SmeltScene.AISmelt.Selection { Key = F, Mode = "take", Output = Bar, Mine = 1, GoalRevision = SmeltScene.AIGoals.GoalRevision },
            units: 0, received: 3, after: new SmeltView { Key = F, Visible = true });
        bool othersUnsureDone = SmeltScene.AISmelt.GoalDone(server, player, out _);
        var othersUnsurePick = SmeltScene.AISmelt.PickupAfterStep(SmeltScene.AIGoals.Goal.source, SmeltScene.AIGoals.Goal.Text);

        Program.Check(shortMovedDone && shortMovedPick != null && shortMovedPick.Chests.Count == 1 && !shortUnsureDone && shortUnsurePick == null
            && metChestDone && metChestPick == null && metChestText.Contains("2/2") && metUnsureDone && metUnsurePick == null && metUnsureText.Contains("2/2")
            && uncountedMovedDone && uncountedMovedPick != null && !uncountedUnsureDone && uncountedUnsurePick == null
            && ownCountAfterTake == 1 && othersMovedDone && othersMovedPick != null && !othersUnsureDone && othersUnsurePick == null
            && SmeltScene.AIPlayerSpikeMod.Errors.Count == 0,
            $"SORD-COUNT-MET production OrderBack/GoalDone with open MovedOpen: 1/2 short (moved={shortMovedDone}/pick={shortMovedPick != null}, unsure={shortUnsureDone}), 2/2 met (done={metChestDone}/{metUnsureDone}, pick={metChestPick != null}/{metUnsurePick != null}), uncounted (moved={uncountedMovedDone}/pick={uncountedMovedPick != null}, unsure={uncountedUnsureDone}), total 3 w/ mine 1 of 2 (got={ownCountAfterTake}, moved={othersMovedDone}/pick={othersMovedPick != null}, unsure={othersUnsureDone})");

        // 5) Conditional MovedOpen follow-up boundaries after completion:
        //    (a) no later user + FromOrder reservation -> Publish releases item -> CloseMoved clears MovedOpen
        var bRel = new SmeltOrderBook(); var eRel = bRel.NotePut("Claude", F, Bar, Ore, 4, 0); eRel.Moved = 2;
        var rRel = new ShareRegistry();
        rRel.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        rRel.StoreConfirmed("ChatGPT", Bar, 2, Chest, true, 10);
        var sigNone = SmeltOrderRules.Signal("Claude", new List<PlanStep> { new PlanStep("gather", "Wood", 5) }, 0, bRel.LinesOf("Claude"), null, null, null, null);
        var pubNone = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>(sigNone.Keep) };
        rRel.Publish(pubNone, 100);
        int closedRel = 0; foreach (var it in pubNone.Released) closedRel += bRel.CloseMoved("Claude", it);

        //    (b) later smelt take of the same output remains -> item stays in Keep -> reservation & MovedOpen preserved
        var bKeep = new SmeltOrderBook(); var eKeep = bKeep.NotePut("Claude", F, Bar, Ore, 4, 0); eKeep.Moved = 2;
        var rKeep = new ShareRegistry();
        rKeep.AddOwed("ChatGPT", Bar, 2, "Claude", Chest, "order", 0, from: F, fromOrder: true);
        rKeep.StoreConfirmed("ChatGPT", Bar, 2, Chest, true, 10);
        var sigKeep = SmeltOrderRules.Signal("Claude", new List<PlanStep> { new PlanStep("smelt", Bar, 2, F, mode: "take") }, 0, bKeep.LinesOf("Claude"), null, null, null, null);
        var pubKeep = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>(sigKeep.Keep) };
        rKeep.Publish(pubKeep, 100);

        //    (c) reconnect orphan (MovedOpen restored in book, no FromOrder reservation in registry) -> Released empty, MovedOpen stays open
        var bOrph = new SmeltOrderBook(); var eOrph = bOrph.NotePut("Claude", F, Bar, Ore, 4, 0); eOrph.Moved = 2;
        var rOrph = new ShareRegistry();
        var pubOrph = new SharePublish { Member = "Claude", Source = "s", Keep = new HashSet<string>() };
        rOrph.Publish(pubOrph, 100);

        Program.Check(pubNone.Released.Contains(Bar) && closedRel == 2 && bRel.MovedOpenOf("Claude", F, Bar) == 0
            && sigKeep.Keep.Contains(Bar) && !pubKeep.Released.Contains(Bar) && bKeep.MovedOpenOf("Claude", F, Bar) == 2
            && pubOrph.Released.Count == 0 && bOrph.MovedOpenOf("Claude", F, Bar) == 2,
            "SORD-COUNT-MET MovedOpen follow-up: released when no later use and reservation exists, preserved while a later take holds Keep, and orphan MovedOpen without reservation stays open until closed");

        // Wiring in AISmelt.cs: early return guard sits in OrderBack before Back(...), and Confirmed counts own share (mineGot)
        var sm = Src("AISmelt.cs");
        int ob = sm.IndexOf("private static SmeltBackEnd OrderBack(", StringComparison.Ordinal);
        int obEnd = sm.IndexOf("private static bool PickWaitOver(", ob, StringComparison.Ordinal);
        string obBody = ob > 0 && obEnd > ob ? sm.Substring(ob, obEnd - ob) : "";
        int guardAt = obBody.IndexOf("if (g != null && g.count > 0 && got >= g.count) return SmeltBackEnd.AsBefore;", StringComparison.Ordinal);
        int backAt = obBody.IndexOf("var b = Back(k, output, ts, g);", StringComparison.Ordinal);
        Program.Check(guardAt > 0 && backAt > guardAt
            && sm.Contains("mineGot = Math.Min(received, x.Mine);")
            && sm.Contains("else if (x.Mode == \"take\") s.received += mineGot;"),
            "SORD-COUNT-MET wiring: OrderBack returns AsBefore before Back(...) once own count is met, and Confirmed accumulates own share only");
    }

    // ---- SORD-W (commit 1): the book is written whatever the switch (a shadow) and read nowhere for a decision yet
    static void Wiring1()
    {
        var sm = Src("AISmelt.cs"); var dec = Src("AIShare.SmeltOrder.cs");
        int conf = sm.IndexOf("internal static void Confirmed(Selection x");
        int call = sm.IndexOf("var took = OrderConfirmed(x, units, received, x.Mine >= 0 ? Math.Min(received, x.Mine) : received, after, x.HereToo);", conf);
        Program.Check(conf > 0 && call > conf && !sm.Substring(conf, call - conf).Contains("SmeltOrderOn"), "SORD-W the put / take / clear confirm writes the book whatever smeltorder.off says (the shadow)");
        Program.Check(sm.Contains("OrderObserve(live);") && sm.Contains("AIShare.Order.ObserveExcess(st, output, outN, pieces, true, flying, ms)") && sm.Contains("AIShare.Order.ObserveEmpty(st, output, true,"),
            "SORD-W every look in view (AIMemory.Observe) watches the excess and the empty station (the strict Trimmed)");
        Program.Check(dec.Contains("public static bool SmeltOrderOn { get { if (!_sordSaid) SmeltOrderSwitch(Time.realtimeSinceStartup); return AITestSwitches.CraftScript && !_sordOff; } }") && dec.Contains("SmeltOrderOffFile = \"smeltorder.off\"") && Src("AIShare.cs").Contains("SmeltOrderSwitch(now);"),
            "SORD-W the switch: smeltorder.off (default on), only with craftscript on");
    }
}
