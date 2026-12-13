// SORD 고침 1 (review-impl.md 꼭1 · 하4 · 하7): the owner back right after another deposited its share — the board still shows the chest before
// the deposit (a base stock table read up to 2 s later). Presence by the whole order deposits; 행방 모름 only after the same nothing has stood
// LostHoldMs; the pickup's ② end the same way; a station's own deposits only (From). The values go through the registry, the stock and the
// Core judge the game side calls (SmeltOrderBackJudge).
using System;
using System.Collections.Generic;

public static partial class SmeltOrderTests
{
    public static void RunFix1() { JustDeposited(); ZeroHold(); PickGone(); Stations(); Wiring5(); }

    const string ChestK = "chest:Chest@3,3";
    static ShareStock StockChest(int inChest) { var s = new ShareStock { ChestsKnown = true }; s.InChest[ChestK] = inChest; s.ChestNow = inChest; return s; }
    // ChatGPT moved Claude's 3 out of F (FromOrder owed) and deposited them into the chest
    static ShareRegistry Deposited(int n = 3, string from = F)
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, n, "Claude", ChestK, "order", 0, from: from, fromOrder: true);
        r.StoreConfirmed("ChatGPT", Bar, n, ChestK, true, 1000);
        return r;
    }

    // ---- 꼭1: right after the deposit the board still says 0 in that chest
    static void JustDeposited()
    {
        var r = Deposited(); var stale = StockChest(0);
        var dep = r.OrderDeposits("Claude", Bar, stale, F);
        var zero = new SmeltZeroWatch();
        var f = SmeltOrderBackJudge.Judge(3, dep, r.OrderOwedFor("Claude", Bar, F), 0, true, 0, true, zero, "k", 1000);
        // the old count (cut to the board) and the old rule (no hold): 행방 모름 at once
        int cut = 0; foreach (var c in dep) cut += c.cut;
        var old = SmeltOrderBack.End(0, 3, cut, 0, true);
        Program.Check(dep.Count == 1 && dep[0].whole == 3 && dep[0].cut == 0 && f.End == SmeltBackEnd.Moved && f.Steps.Count == 1 && f.Steps[0].n == 3 && old == SmeltBackEnd.LostShort,
            $"SORD-FIX1 (꼭1) right after the deposit (board still 0 there): the whole deposit 3 is there → Done(옮겨짐) with a pickup of 3 ({f.End}); by the board's count it was 행방 모름 at once ({old})");
        // the pickup step at once: its ② end does not fire on the stale board, and not once the board shows it
        var pz = new SmeltZeroWatch();
        bool g0 = SmeltOrderBackJudge.PickupGone(dep[0].whole, dep[0].cut, pz, "p", 1000), g1 = SmeltOrderBackJudge.PickupGone(dep[0].whole, dep[0].cut, pz, "p", 2900);
        var fresh = r.OrderDeposits("Claude", Bar, StockChest(3), F);
        bool g2 = SmeltOrderBackJudge.PickupGone(fresh[0].whole, fresh[0].cut, pz, "p", 3100), g3 = SmeltOrderBackJudge.PickupGone(fresh[0].whole, fresh[0].cut, pz, "p", 9000);
        Program.Check(!g0 && !g1 && !g2 && !g3, "SORD-FIX1 (꼭1 · 편차 6) the pickup's 0-left end waits out the board's lag (2 s) and never fires once the deposit shows");
        // the bag share deposited meanwhile: the pickupwait's bag 0 does not end it as 행방 모름 (the whole deposit counts)
        var w = new ShareRegistry(); w.AddOwed("ChatGPT", Bar, 3, "Claude", ChestK, "order", 0, from: F, fromOrder: true);
        var fw = SmeltOrderBackJudge.Judge(3, w.OrderDeposits("Claude", Bar, stale, F), w.OrderOwedFor("Claude", Bar, F), 0, true, 0, false, new SmeltZeroWatch(), "w", 0);
        w.StoreConfirmed("ChatGPT", Bar, 3, ChestK, true, 500);
        var fd = SmeltOrderBackJudge.Judge(3, w.OrderDeposits("Claude", Bar, stale, F), w.OrderOwedFor("Claude", Bar, F), 0, true, 0, true, new SmeltZeroWatch(), "w", 600);
        Program.Check(fw.End == SmeltBackEnd.PickupWait && fd.End == SmeltBackEnd.Moved, $"SORD-FIX1 (6-4 셋째 줄) pickupwait while ChatGPT carries it; the moment it deposits → Done(옮겨짐), board lag or not ({fw.End} → {fd.End})");
    }

    // ---- 꼭1: 행방 모름 only when the same nothing stood LostHoldMs
    static void ZeroHold()
    {
        var none = new List<(string, int, int)>(); var z = new SmeltZeroWatch();
        var a = SmeltOrderBackJudge.Judge(3, none, 0, 0, true, 0, true, z, "k", 0);
        var b = SmeltOrderBackJudge.Judge(3, none, 0, 0, true, 0, true, z, "k", 1500);
        var c = SmeltOrderBackJudge.Judge(3, none, 0, 0, true, 0, true, z, "k", 2600);
        var z2 = new SmeltZeroWatch();
        SmeltOrderBackJudge.Judge(3, none, 0, 0, true, 0, true, z2, "k", 0);
        SmeltOrderBackJudge.Judge(3, none, 1, 0, true, 0, false, z2, "k", 1500);   // something seen in a bag between
        var d = SmeltOrderBackJudge.Judge(3, none, 0, 0, true, 0, true, z2, "k", 2600);
        Program.Check(a.End == SmeltBackEnd.Unsure && b.End == SmeltBackEnd.Unsure && c.End == SmeltBackEnd.LostShort && d.End == SmeltBackEnd.Unsure && a.ZeroLeftMs == SmeltOrderBack.LostHoldMs,
            $"SORD-FIX1 (꼭1) 행방 모름 only after nothing of it stood {SmeltOrderBack.LostHoldMs} ms ({a.End}, {b.End}, {c.End}); a sighting between starts it over ({d.End})");
        // 8장 재접속 (a real loss): registry empty, the book's moved share 5 — 행방 모름 after the hold, not a pickup of 0
        var e = SmeltOrderBackJudge.Judge(5, none, 0, 0, true, 0, true, z, "r", 0); var e2 = SmeltOrderBackJudge.Judge(5, none, 0, 0, true, 0, true, z, "r", 3000);
        Program.Check(e.End == SmeltBackEnd.Unsure && e2.End == SmeltBackEnd.LostShort && e2.Steps.Count == 0, "SORD-FIX1 after a reconnect: 행방 모름 (closed) once the hold passed, no pickup of 0");
    }

    // ---- 편차 6 (0-left pickup end) with the same rule: a host took them from the chest — the whole deposit still says 3, the board 0
    static void PickGone()
    {
        var pz = new SmeltZeroWatch();
        bool a = SmeltOrderBackJudge.PickupGone(3, 0, pz, "h", 0), b = SmeltOrderBackJudge.PickupGone(3, 0, pz, "h", 2000), c = SmeltOrderBackJudge.PickupGone(3, 0, pz, "h", 2600);
        bool d = SmeltOrderBackJudge.PickupGone(0, 0, new SmeltZeroWatch(), "t", 0);
        Program.Check(!a && !b && c && !d, "SORD-FIX1 (편차 6) the pickup ends short when the chest shows none of mine for the hold (a host took it), not at the first look");
    }

    // ---- 하4: a station's own deposits only; no more than its moved share
    static void Stations()
    {
        var r = new ShareRegistry();
        r.AddOwed("ChatGPT", Bar, 3, "Claude", ChestK, "order", 0, from: F, fromOrder: true); r.AddOwed("Grok", Bar, 4, "Claude", ChestK, "order", 0, from: F2, fromOrder: true);
        r.StoreConfirmed("ChatGPT", Bar, 3, ChestK, true, 10); r.StoreConfirmed("Grok", Bar, 4, ChestK, true, 20);
        var f1 = r.OrderDeposits("Claude", Bar, StockChest(7), F); var f2 = r.OrderDeposits("Claude", Bar, StockChest(7), F2); var all = r.OrderDeposits("Claude", Bar, StockChest(7));
        var j = SmeltOrderBackJudge.Judge(2, all, 0, 0, true, 0, true, new SmeltZeroWatch(), "s", 0);
        Program.Check(f1.Count == 1 && f1[0].whole == 3 && f2[0].whole == 4 && all[0].whole == 7 && r.DepositFor("Claude").Count == 2 && j.InChest == 2 && j.Steps[0].n == 2,
            "SORD-FIX1 (하4) each station's order deposits apart (From): F's 3, F2's 4 — a take at F sees F's only; the pickups no more than that station's moved share");
    }

    static void Wiring5()
    {
        var sm = Src("AISmelt.cs"); var so = Src("AIShare.SmeltOrder.cs"); var pso = Src("AIPlanner.SmeltOrder.cs");
        Program.Check(sm.Contains("var f = SmeltOrderBackJudge.Judge(moved, chests, bag, AIShare.Order.LeftOf(me, k.key, output), visible, ts != null ? ts.Takeable + ts.ComingMine : -1, over, s.zero, BackKey(k.key, output, g), NowMs);")
            && sm.Contains("AIShare.OrderReserved(output, k.key, out var chests, out int bag, out string bagChest);") && so.Contains("chests = Registry.OrderDeposits(me, item, StockOf(item), station);")
            && sm.Contains("if (back == SmeltBackEnd.PickupWait || back == SmeltBackEnd.Unsure) return false;") && sm.Contains("if (b == null || b.End != SmeltBackEnd.PickupWait && b.End != SmeltBackEnd.Unsure) return false;")
            && so.Contains("if (!SmeltOrderBackJudge.PickupGone(whole, cut, _pickZero,") && pso.Contains("var chests = all.FindAll(c => c.whole > 0).ConvertAll(c => (chest: c.chest, n: c.whole));"),
            "SORD-FIX1 wiring: the take's end, its wait while Unsure, the pickup's ② end and its chests at start all read the whole deposits of that station (Core judge)");
        Program.Check(Src("Core/AIReportWorld.cs").Contains("$\", 옮겨진 {moved}개는 행방 모름(예약 없음)\"") && sm.Contains("if (!AIShare.SmeltOrderOn) return \"smeltorder.off\";"),
            "SORD-FIX1 (하7) a deferred hold's line says 행방 모름 when nothing of its moved share is reserved; the waits end when turned off (review 5절)");
    }
}
