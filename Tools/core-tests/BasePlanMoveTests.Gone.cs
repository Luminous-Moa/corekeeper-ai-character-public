// BASEPLANMOVE (Gone): a base design move whose object leaves its tile before it is struck — the watch on its tile (Core
// AIBasePlanMoveWatch: Watched · WatchLook · Gain), the judgement when it is not there (AIBasePlanMove.Gone, Reserved, Holds), the hand over,
// the chest and member waits, the grave keeping its phase, the words, and the game's wiring (AIBaseTidyWatch, AIBaseTidyRun, AIBasePlan).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void Gone() { GoneWatch(); GoneGain(); GoneJudge(); GoneHand(); GoneWaits(); GoneGrave(); GoneWords(); GoneGame(); GoneMore(); GoneTakeChest(); }

    static BasePlanMove GwMove(string id, string item, string state, string phase = "", string worker = "", string carrier = "", int x = 5, int y = -7)
        => new BasePlanMove { Id = id, Item = item, EntX = x, EntY = y, Owner = "ai", Origin = "ai", State = state, Phase = phase, Worker = worker, Carrier = carrier, To = "s" + id };
    static GoneCount GwCount(int host = -1, params (string k, int n)[] bags)
    {
        var g = new GoneCount { Host = host };
        foreach (var b in bags) g.Bags[b.k] = b.n;
        return g;
    }
    static GoneCount GwChests(params (string k, int n)[] chests)
    {
        var g = new GoneCount();
        foreach (var c in chests) g.Chests[c.k] = c.n;
        return g;
    }
    static MoveWatch GwSeen(GoneCount b) => new MoveWatch { Seen = true, Gone = true, GoneMs = 1, Base = b };

    // W1 · W2 · W3 · W4 · W5: which moves are watched; seen standing, then two empty sure looks with no gap → gone (once)
    static void GoneWatch()
    {
        Program.Check(AIBasePlanMove.Watched(GwMove("m1", "Furnace", "ok")) && AIBasePlanMove.Watched(GwMove("m1", "Furnace", "ok_kept"))
                      && AIBasePlanMove.Watched(GwMove("m1", "Furnace", "doing", "check")) && AIBasePlanMove.Watched(GwMove("m1", "Furnace", "doing", "walk"))
                      && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "doing", "break")) && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "doing", "seek"))
                      && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "doing", "search")) && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "carry", "place"))
                      && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "paused")) && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "planned")) && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "asked"))
                      && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "grave", "place")) && !AIBasePlanMove.Watched(GwMove("m1", "Furnace", "done")) && !AIBasePlanMove.Watched(null),
            "BASEPLANMOVE W1: watched — ok · ok_kept · doing check / walk only (nothing struck yet)");

        var never = new MoveWatch(); bool any = false;
        for (int t = 0; t < 6; t++) any |= AIBasePlanMove.WatchLook(never, "Furnace", true, "", t * 1000);
        Program.Check(!any && !never.Gone && !never.Missed && !never.Seen, "BASEPLANMOVE W2: never seen standing — empty looks however many are no 'gone'");

        var w3 = new MoveWatch();
        bool a0 = AIBasePlanMove.WatchLook(w3, "Furnace", true, "Furnace", 0), a1 = AIBasePlanMove.WatchLook(w3, "Furnace", true, "", 1000), a2 = AIBasePlanMove.WatchLook(w3, "Furnace", true, "", 2000);
        bool a3 = AIBasePlanMove.WatchLook(w3, "Furnace", true, "", 3000), a4 = AIBasePlanMove.WatchLook(w3, "Furnace", true, "Furnace", 4000);
        Program.Check(!a0 && !a1 && a2 && !a3 && !a4 && w3.Gone && w3.GoneMs == 2000 && !w3.Missed,
            $"BASEPLANMOVE W3: seen → empty → empty → gone (true once at the second empty look, {w3.GoneMs}); later looks say nothing (standing again too)");

        var w4a = new MoveWatch();
        AIBasePlanMove.WatchLook(w4a, "Furnace", true, "Furnace", 0); AIBasePlanMove.WatchLook(w4a, "Furnace", false, "", 1000);
        bool b1 = AIBasePlanMove.WatchLook(w4a, "Furnace", true, "", 2000), b2 = AIBasePlanMove.WatchLook(w4a, "Furnace", true, "", 3000);
        var w4b = new MoveWatch();
        AIBasePlanMove.WatchLook(w4b, "Furnace", true, "Furnace", 0);
        bool c1 = AIBasePlanMove.WatchLook(w4b, "Furnace", true, "", 4000), c2 = AIBasePlanMove.WatchLook(w4b, "Furnace", true, "", 5000);
        var w4c = new MoveWatch();
        AIBasePlanMove.WatchLook(w4c, "Furnace", true, "Furnace", 0); AIBasePlanMove.WatchLook(w4c, "Furnace", false, "", 1000); AIBasePlanMove.WatchLook(w4c, "Furnace", true, "Furnace", 2000);
        bool d1 = AIBasePlanMove.WatchLook(w4c, "Furnace", true, "", 3000), d2 = AIBasePlanMove.WatchLook(w4c, "Furnace", true, "", 4000);
        Program.Check(!b1 && !b2 && w4a.Missed && !w4a.Gone && !c1 && !c2 && w4b.Missed && !w4b.Gone && !d1 && d2 && w4c.Gone && !w4c.Missed,
            "BASEPLANMOVE W4: seen → not loaded → empty ×2 → missed (not gone); seen → a look 4 s later empty → missed; seen → not loaded → seen again → empty ×2 → gone (seeing it again closes the gap)");

        var w5 = new MoveWatch();
        AIBasePlanMove.WatchLook(w5, "Furnace", true, "Furnace", 0); AIBasePlanMove.WatchLook(w5, "Furnace", true, "", 1000);
        AIBasePlanMove.WatchLook(w5, "Furnace", true, "Furnace", 2000); bool e1 = AIBasePlanMove.WatchLook(w5, "Furnace", true, "", 3000);
        var w5b = new MoveWatch();
        AIBasePlanMove.WatchLook(w5b, "Furnace", true, "Furnace", 0); AIBasePlanMove.WatchLook(w5b, "Furnace", true, "", 1000);
        AIBasePlanMove.WatchLook(w5b, "Furnace", true, "InventoryChest", 2000); bool e2 = AIBasePlanMove.WatchLook(w5b, "Furnace", true, "", 3000);
        Program.Check(!e1 && !w5.Gone && w5.Empty == 1 && !e2 && !w5b.Gone && w5b.Empty == 1,
            "BASEPLANMOVE W5: seen → empty → seen → empty is not gone; another object on the tile starts the empty count over");
    }

    // W6 · W7 · W8 · W9 · W10 · W11: which count rose since it went
    static void GoneGain()
    {
        var b1 = GwCount(-1, ("X", 0));
        var g1 = AIBasePlanMove.Gain(b1, GwCount(-1, ("X", 1)), n => true, false);
        var b2 = GwCount(-1, ("X", 0));
        var g2 = AIBasePlanMove.Gain(b2, GwCount(-1, ("X", 1)), n => false, false);
        var g2b = AIBasePlanMove.Gain(b2, GwCount(-1, ("X", 1)), n => true, false);
        var m = GwMove("m4", "WoodenWorkBench", "ok", x: 5, y: -7);
        bool atEdge = AIBasePlanMove.NearTile(m, 13, -7) && AIBasePlanMove.NearTile(m, -3, 1) && !AIBasePlanMove.NearTile(m, 14, -7) && !AIBasePlanMove.NearTile(m, 5, -16);
        var g3 = AIBasePlanMove.Gain(GwCount(-1, ("X", 0)), GwCount(-1, ("X", 1)), n => AIBasePlanMove.NearTile(m, 11, -4), false);   // outside the base, 6 tiles from its tile
        Program.Check(g1 == (GainAct.Member, "X") && b1.Bags["X"] == 0 && g2.act == GainAct.None && b2.Bags["X"] == 1 && g2b.act == GainAct.None && atEdge && g3 == (GainAct.Member, "X"),
            "BASEPLANMOVE W6: a member near (in the base) 0→1 → that member; 0→1 far → none, its count moved up (coming into the base later: still none); 0→1 within 8 tiles of the tile outside the base → that member");

        var g4 = AIBasePlanMove.Gain(GwChests(("2,-1", 0)), GwChests(("2,-1", 1)), n => true, false);
        var g5 = AIBasePlanMove.Gain(GwCount(0), GwCount(1), n => true, true);
        var b6 = GwCount(0); var g6 = AIBasePlanMove.Gain(b6, GwCount(1), n => true, false);
        var b7 = GwCount(-1); var g7 = AIBasePlanMove.Gain(b7, GwCount(2), n => true, true); var g7b = AIBasePlanMove.Gain(b7, GwCount(3), n => true, true);
        var both = GwCount(-1, ("X", 0)); both.Chests["2,-1"] = 0; var nowBoth = GwCount(-1, ("X", 1)); nowBoth.Chests["2,-1"] = 1;
        var g8 = AIBasePlanMove.Gain(both, nowBoth, n => true, false);
        Program.Check(g4 == (GainAct.Chest, "2,-1") && g5.act == GainAct.Host && g6.act == GainAct.None && b6.Host == 1 && g7.act == GainAct.None && b7.Host == 2 && g7b.act == GainAct.Host && g8 == (GainAct.Member, "X"),
            "BASEPLANMOVE W7: a main base chest 0→1 → the chest; the host near 0→1 → the host, far → none (moved up); the host not read at the time → its first read is the count; a member and a chest both → the member");

        var b9 = new GoneCount();
        var late = AIBasePlanMove.Gain(b9, GwCount(-1, ("Grok", 1)), n => true, true); var lateC = AIBasePlanMove.Gain(b9, GwChests(("1,1", 2)), n => true, true);
        var spare = AIBasePlanMove.Gain(GwCount(-1, ("X", 1)), GwCount(-1, ("X", 1)), n => true, false);
        Program.Check(late.act == GainAct.None && b9.Bags["Grok"] == 1 && lateC.act == GainAct.None && b9.Chests["1,1"] == 2 && spare.act == GainAct.None,
            "BASEPLANMOVE W8 · W9: a member or chest seen for the first time later — its count then is the count (none); a spare held when it went (1 → 1) is no pick-up");

        // W10: m8 (CopperAnvil, standing) struck and carried by X while m9 (the same item, gone) is watched — X's bag 0→1 is m8's, not m9's
        var r10 = new BasePlanRecord();
        var m8 = GwMove("m8", "CopperAnvil", "doing", "break", worker: "X", x: 1, y: -10); var m9 = GwMove("m9", "CopperAnvil", "ok", x: 3, y: -10);
        r10.Moves.Add(m8); r10.Moves.Add(m9);
        var b10 = GwCount(-1, ("X", AIBasePlanMove.Own(r10, m9, "X", 0)));
        var g10 = AIBasePlanMove.Gain(b10, GwCount(-1, ("X", AIBasePlanMove.Own(r10, m9, "X", 1))), n => true, false);
        AIBasePlanMove.Picked(m8, "X", Now);
        var g10b = AIBasePlanMove.Gain(b10, GwCount(-1, ("X", AIBasePlanMove.Own(r10, m9, "X", 1))), n => true, false);
        Program.Check(g10.act == GainAct.None && g10b.act == GainAct.None && AIBasePlanMove.Own(r10, m9, "X", 1) == 0,
            "BASEPLANMOVE W10: another move of the same item struck or carried by X (break · carry) — X's own count of it is 0, no pick-up for the gone move");

        // W11: two of an item gone, X picks up one → one move handed over; X picks up the second → the other
        var r11 = new BasePlanRecord();
        var m4 = GwMove("m4", "WoodenWorkBench", "ok", x: 5, y: -7); var m5 = GwMove("m5", "WoodenWorkBench", "ok", x: 3, y: -7);
        r11.Moves.Add(m4); r11.Moves.Add(m5);
        var b4 = GwCount(-1, ("X", 0)); var b5 = GwCount(-1, ("X", 0));
        var h4 = AIBasePlanMove.Gain(b4, GwCount(-1, ("X", AIBasePlanMove.Own(r11, m4, "X", 1))), n => true, false);
        if (h4.act == GainAct.Member) { AIBasePlanMove.Claim(m4, "X", Now); AIBasePlanMove.HandOver(m4, "X", AIBasePlanMove.HandBag0(1, AIBasePlanMove.Reserved(r11, m4.Item, "X", m4)), Now); }
        var h5 = AIBasePlanMove.Gain(b5, GwCount(-1, ("X", AIBasePlanMove.Own(r11, m5, "X", 1))), n => true, false);
        var h5b = AIBasePlanMove.Gain(b5, GwCount(-1, ("X", AIBasePlanMove.Own(r11, m5, "X", 2))), n => true, false);
        Program.Check(h4 == (GainAct.Member, "X") && m4.State == "carry" && m4.Bag0 == 0 && AIBasePlanMove.Reserved(r11, "WoodenWorkBench", "X", m5) == 1 && h5.act == GainAct.None && h5b == (GainAct.Member, "X"),
            $"BASEPLANMOVE W11: two gone, X picks up one — only m4 handed over (its share then counted, {h5.act} for m5); X picks up the second — m5");
    }

    // W12 · W13 · W14 · W15: the judgement when it is not on its tile
    static void GoneJudge()
    {
        var r = new BasePlanRecord(); var m = GwMove("m4", "WoodenWorkBench", "ok"); r.Moves.Add(m);
        var empty = new MoveSight { EntSeen = false };
        MoveWatch W() { var b = GwCount(0, ("X", 0)); b.Chests["2,-1"] = 0; return GwSeen(b); }
        GoneCount N(int x = 0, int chest = 0, int host = 0) { var g = GwCount(host, ("X", x)); g.Chests["2,-1"] = chest; return g; }
        var held = new List<MoveHolder> { new MoveHolder { Member = "X", N = 1, Near = true } };
        var j1 = AIBasePlanMove.Gone(r, m, empty, W(), N(x: 1), null, false, "Me", n => true, false);
        var j2 = AIBasePlanMove.Gone(r, m, empty, W(), N(chest: 1), null, false, "Me", n => true, false);
        var j3 = AIBasePlanMove.Gone(r, m, empty, W(), N(host: 1), null, false, "Me", n => true, true);
        var j4 = AIBasePlanMove.Gone(r, m, empty, W(), N(), null, true, "Me", n => true, false);
        var j5 = AIBasePlanMove.Gone(r, m, empty, W(), N(), held, false, "Me", n => true, false);
        Program.Check(j1 == (AIBasePlanMove.GoneAct.Hand, "X") && j2 == (AIBasePlanMove.GoneAct.ChestWait, "2,-1") && j3.act == AIBasePlanMove.GoneAct.Host
                      && j4.act == AIBasePlanMove.GoneAct.Ground && j5.act == AIBasePlanMove.GoneAct.Seek,
            "BASEPLANMOVE W12: seen go — a member's rise → hand, a chest's → chest wait, the host's → host; no rise and a drop round it → ground, else seek (a spare held when it went is no rise)");

        var near2 = new List<MoveHolder> { new MoveHolder { Member = "Y", N = 1, Near = true }, new MoveHolder { Member = "Me", N = 1, Near = true } };
        var k1 = AIBasePlanMove.Gone(r, m, empty, null, null, held, false, "Me", null, false);
        var k2 = AIBasePlanMove.Gone(r, m, empty, null, null, near2, false, "Me", null, false);
        var rs = new BasePlanRecord(); var ms = GwMove("m1", "SalvageAndRepairStation", "ok"); rs.Moves.Add(ms);
        var k3 = AIBasePlanMove.Gone(rs, ms, empty, null, null, held, false, "Me", null, false);
        var k4 = AIBasePlanMove.Gone(rs, ms, empty, null, null, new List<MoveHolder> { new MoveHolder { Member = "X", N = 2, Near = true } }, false, "Me", null, false);
        var rr = new BasePlanRecord(); var mr = GwMove("m4", "WoodenWorkBench", "ok"); rr.Moves.Add(mr); rr.Moves.Add(GwMove("m5", "WoodenWorkBench", "carry", "place", carrier: "X"));
        var k5 = AIBasePlanMove.Gone(rr, mr, empty, null, null, held, false, "Me", null, false);
        var k6 = AIBasePlanMove.Gone(r, m, empty, null, null, new List<MoveHolder> { new MoveHolder { Member = "Far", N = 1, Near = false } }, false, "Me", null, false);
        var k7 = AIBasePlanMove.Gone(r, m, empty, null, null, new List<MoveHolder>(), true, "Me", null, false);
        var k8 = AIBasePlanMove.Gone(r, m, empty, null, null, new List<MoveHolder>(), false, "Me", null, false);
        var k9 = AIBasePlanMove.Gone(r, m, empty, new MoveWatch { Seen = true, Missed = true }, null, held, false, "Me", null, false);
        var k10 = AIBasePlanMove.Gone(r, m, empty, new MoveWatch { Seen = true, Gone = true }, null, held, false, "Me", null, false);   // gone with no counts read then
        Program.Check(k1 == (AIBasePlanMove.GoneAct.Hand, "X") && k2 == (AIBasePlanMove.GoneAct.Hand, "Me") && k3.act == AIBasePlanMove.GoneAct.Seek && k4 == (AIBasePlanMove.GoneAct.Hand, "X")
                      && k5.act == AIBasePlanMove.GoneAct.Seek && k6 == (AIBasePlanMove.GoneAct.Away, "Far") && k7.act == AIBasePlanMove.GoneAct.Ground && k8.act == AIBasePlanMove.GoneAct.Seek
                      && k9 == (AIBasePlanMove.GoneAct.Hand, "X") && k10 == (AIBasePlanMove.GoneAct.Hand, "X")
                      && AIBasePlanMove.PickedMin("SalvageAndRepairStation") == 2 && AIBasePlanMove.PickedMin("WoodenWorkBench") == 1,
            "BASEPLANMOVE W13: not seen go (no watch, missed) — a near member holding it → hand (me first); the salvage station: 1 is not holding, 2 is; another move's share left out; only one outside → away; none and a drop → ground; else seek");

        var o = AIBasePlanMove.Gone(r, m, new MoveSight { EntSeen = true, ItemThere = "InventoryChest" }, W(), N(x: 1), held, true, "Me", n => true, true);
        Program.Check(o == (AIBasePlanMove.GoneAct.Other, "InventoryChest"), "BASEPLANMOVE W14: another object on its tile → other (before any count)");

        var r15 = new BasePlanRecord();
        var grave = GwMove("g", "Anvil", "grave", "place", carrier: "X"); var brk = GwMove("b", "Anvil", "doing", "break", worker: "X"); var chk = GwMove("c", "Anvil", "doing", "check", worker: "X");
        var wlk = GwMove("w", "Anvil", "doing", "walk", worker: "X"); var sk = GwMove("k", "Anvil", "doing", "seek", worker: "X"); var cr = GwMove("r", "Anvil", "carry", "place", carrier: "X");
        var other = GwMove("o", "Furnace", "carry", "place", carrier: "X"); var theirs = GwMove("t", "Anvil", "carry", "place", carrier: "Y");
        foreach (var x in new[] { grave, brk, chk, wlk, sk, cr, other, theirs }) r15.Moves.Add(x);
        Program.Check(AIBasePlanMove.Reserved(r15, "Anvil", "X", null) == 2 && AIBasePlanMove.Reserved(r15, "Anvil", "X", brk) == 1 && AIBasePlanMove.Reserved(r15, "Anvil", "Y", null) == 1
                      && AIBasePlanMove.Own(r15, cr, "X", 3) == 1 && AIBasePlanMove.Own(r15, cr, "X", 0) == 0,
            "BASEPLANMOVE W15: the other moves' share — a grave is not in the bag (not counted); a doing break with no carrier counts for its worker; check · walk · seek not; the move itself not; its own count also less the moves in its grave; never below 0");
    }

    // W16 · W17 · W18: handed over, placed in turn; several to one member; the 60 min yes
    static void GoneHand()
    {
        var r = new BasePlanRecord();
        var a = GwMove("mA", "Anvil", "ok", x: 1, y: -10); var b = GwMove("mB", "Anvil", "ok", x: 3, y: -10);
        r.Moves.Add(a); r.Moves.Add(b); r.Slots.Add(new BasePlanSlot { Id = "smA", X = -6, Y = 3 }); r.Slots.Add(new BasePlanSlot { Id = "smB", X = -7, Y = 3 });
        AIBasePlanMove.Claim(a, "X", Now); AIBasePlanMove.HandOver(a, "X", AIBasePlanMove.HandBag0(1, AIBasePlanMove.Reserved(r, "Anvil", "X", a)), Now);
        AIBasePlanMove.Claim(b, "X", Now); AIBasePlanMove.HandOver(b, "X", AIBasePlanMove.HandBag0(2, AIBasePlanMove.Reserved(r, "Anvil", "X", b)), Now);
        var first = AIBasePlanMove.Resume(a, 2 > a.Bag0, false);
        AIBasePlanMove.Placed(r, a, Now + 5);
        var second = AIBasePlanMove.Resume(b, 1 > b.Bag0, false);
        var back = GwMove("mR", "Anvil", "doing", "restore", worker: "Y"); AIBasePlanMove.HandOver(back, "X", 0, Now);
        Program.Check(AIBasePlanMove.HandBag0(2, 1) == 0 && AIBasePlanMove.HandBag0(3, 0) == 2 && AIBasePlanMove.HandBag0(0, 0) == 0
                      && a.State == "done" && b.State == "carry" && b.Phase == "place" && b.Carrier == "X" && b.Worker == "X" && b.Bag0 == 0 && b.NextTry == 0 && b.Fail == ""
                      && first == AIBasePlanMove.ResumeAct.Place && second == AIBasePlanMove.ResumeAct.Place && back.Phase == "restore" && back.Carrier == "X",
            "BASEPLANMOVE W16: Bag0 of a hand over = bag − the other moves' share − 1 (2, 1 → 0); two of an item handed over are placed in turn (have 2 > 0, then 1 > 0); a put back stays a put back");

        var r17 = new BasePlanRecord();
        var m2 = GwMove("m2", "Furnace", "ok", x: 9, y: 9);
        var m4 = GwMove("m4", "WoodenWorkBench", "ok"); var m6 = GwMove("m6", "CopperWorkbench", "ok", x: 4, y: -7); var m9 = GwMove("m9", "CopperAnvil", "ok", x: 3, y: -10);
        foreach (var x in new[] { m2, m4, m6, m9 }) r17.Moves.Add(x);
        foreach (var x in new[] { m4, m6, m9 }) { AIBasePlanMove.Claim(x, "Gemini", Now); AIBasePlanMove.HandOver(x, "Gemini", 0, Now); }
        var t1 = AIBasePlanMove.Tidy(r17, Look("Gemini", 0), new Dictionary<string, float>());
        var t2 = AIBasePlanMove.Tidy(r17, Look("Grok", 1), new Dictionary<string, float>());
        AIBasePlanMove.Placed(r17, m4, Now + 10);
        var t3 = AIBasePlanMove.Tidy(r17, Look("Gemini", 2), new Dictionary<string, float>());
        Program.Check(t1 == (AIBasePlanMove.TidyAct.Resume, m4) && t2.act == AIBasePlanMove.TidyAct.None && t3 == (AIBasePlanMove.TidyAct.Resume, m6),
            "BASEPLANMOVE W17: three handed to one member — it places them in the list's order (m4, then m6); another member takes no move meanwhile (one at a time)");

        var p = new BasePlanMove { Id = "m1", Item = "Furnace", Owner = "unknown", Origin = "unknown", State = "ok", OkUnix = Now - 3700, Tries = 0 };
        string why = AIBasePlanMove.Claim(p, "X", Now);
        bool notYet = why != "" && p.State == "ok_kept" && p.Carrier == "";
        string again = AIBasePlanMove.Claim(p, "X", Now + 1);
        if (again == "") AIBasePlanMove.HandOver(p, "X", 0, Now + 1);
        Program.Check(notYet && again == "" && p.State == "carry",
            $"BASEPLANMOVE W18: a person's yes past 60 min before its first try — the claim says why (ok_kept, not handed over: {why}); the next look claims it and hands it over");
    }

    // W19 · W20 · W21 · W22 · W23 · W24 · W25 · W26: saved and read back; the seek on the old rules; the waits
    static void GoneWaits()
    {
        var fr = new BasePlanRecord { BaseId = "base" };
        var hand = GwMove("m1", "WoodenWorkBench", "carry", "place", worker: "X", carrier: "X"); hand.Bag0 = 1;
        var seek = GwMove("m2", "CopperAnvil", "doing", "seek", worker: "X");
        var cw = GwMove("m3", "Furnace", "ok"); AIBasePlanMove.ChestWait(cw, 2, -1, Now);
        var mw = GwMove("m4", "Anvil", "ok"); AIBasePlanMove.MemberWait(mw, "Grok", Now);
        var gv = GwMove("m5", "CopperWorkbench", "carry", "place", carrier: "X"); AIBasePlanMove.Graved(gv, -3, 7, Now);
        foreach (var x in new[] { hand, seek, cw, mw, gv }) fr.Moves.Add(x);
        var fs = new AIBasePlanSet(); fs.Put(fr); string ft = fs.Write();
        var rb = AIBasePlanSet.TryRead(ft, out var fset, null) == AIBasePlanSet.ReadResult.Ok ? fset.Find("base") : null;
        BasePlanMove B(string id) => rb?.Moves.Find(x => x.Id == id);
        Program.Check(rb != null && rb.Moves.Count == 5 && B("m1").State == "carry" && B("m1").Carrier == "X" && B("m1").Bag0 == 1 && B("m2").Phase == "seek" && B("m2").Worker == "X"
                      && AIBasePlanMove.ChestOf(B("m3"), out int cx, out int cy) && cx == 2 && cy == -1 && AIBasePlanMove.WaitMember(B("m4")) == "Grok"
                      && B("m5").State == "grave" && B("m5").Phase == "place" && B("m5").GraveX == -3 && fset.Write() == ft,
            "BASEPLANMOVE W19: a hand over, a seek, a chest wait, a member wait and a grave (phase place) written and read back as they were");

        var r = new BasePlanRecord();
        var s1 = GwMove("m1", "Furnace", "doing", "seek", worker: "X"); var s2 = GwMove("m2", "Anvil", "doing", "seek", worker: "X"); var s3 = GwMove("m3", "CookingPot", "doing", "seek", worker: "Gone");
        var s4 = GwMove("m4", "Workbench", "doing", "seek", worker: "X");
        r.Moves.Add(s1); r.Moves.Add(s2); r.Moves.Add(s3); r.Moves.Add(s4);
        AIBasePlanMove.EndAll(r, AIBasePlanMove.SwitchWhy, Now);
        var r2 = new BasePlanRecord(); r2.Moves.Add(s2); s2.State = "doing"; s2.Phase = "seek"; s2.Fail = "";
        bool stop = AIBasePlanMove.HostStop(r2, s2, Now);
        var r3 = new BasePlanRecord(); s3.State = "doing"; s3.Phase = "seek"; r3.Moves.Add(s3);
        var free = AIBasePlanMove.Tidy(r3, Look("X", 0, joined: n => n != "Gone"), new Dictionary<string, float>());
        if (free.act == AIBasePlanMove.TidyAct.Free) AIBasePlanMove.Unclaim(free.m, true);
        var r4 = new BasePlanRecord(); s4.State = "doing"; s4.Phase = "seek"; r4.Moves.Add(s4);
        var retry = AIBasePlanMove.RetryAfter(r4, s4, "seek walk: no way", Now);
        Program.Check(s1.State == "dropped" && s1.Fail == AIBasePlanMove.SwitchWhy && stop && s2.State == "dropped" && free.act == AIBasePlanMove.TidyAct.Free && s3.State == "ok" && s3.Phase == "" && s3.Worker == ""
                      && retry == AIBasePlanMove.RetryOut.Again && s4.State == "ok" && s4.Phase == "" && AIBasePlanMove.Going(GwMove("x", "Furnace", "doing", "seek")),
            "BASEPLANMOVE W20: a seek is not struck — the switch off and '/ai stop' drop it, its member gone gives it back (ok), a walk failure tries it again from ok");

        var see = GwMove("m1", "Furnace", "ok", x: 5, y: -7);
        Program.Check(AIBasePlanMove.SeekSees(see, 8, -4) && AIBasePlanMove.SeekSees(see, 2, -10) && !AIBasePlanMove.SeekSees(see, 9, -7) && !AIBasePlanMove.SeekSees(see, 5, -11)
                      && AIBasePlanMove.InGroundTiles(see, 9, -3) && !AIBasePlanMove.InGroundTiles(see, 10, -7)
                      && AIBasePlanMove.SeekChestsBefore("SalvageAndRepairStation") == 1 && AIBasePlanMove.SeekChestsBefore("Furnace") == 0,
            "BASEPLANMOVE W21: a seek stands within 3 tiles of the tile to look round it; a drop within 4 tiles is its drop; a seek not seen go counts a chest from PickedMin up");

        var rw = new BasePlanRecord(); rw.Slots.Add(new BasePlanSlot { Id = "sw", ForMove = "m1" });
        var c = GwMove("m1", "Furnace", "ok"); c.To = "sw"; AIBasePlanMove.Claim(c, "Gemini", Now); AIBasePlanMove.ChestWait(c, 2, -1, Now);
        var mm = GwMove("m2", "Anvil", "ok"); AIBasePlanMove.MemberWait(mm, "Grok", Now);
        var ok = GwMove("m3", "Workbench", "ok");
        rw.Moves.Add(c); rw.Moves.Add(mm); rw.Moves.Add(ok);
        var tw = AIBasePlanMove.Tidy(rw, Look("Gemini", 0), new Dictionary<string, float>());
        Program.Check(c.State == "paused" && c.Fail == "chest 2,-1" && c.Worker == "" && c.Carrier == "" && c.Phase == "" && c.Bag0 == 0 && rw.Slots[0].ForMove == "m1"
                      && AIBasePlanMove.Waiting(c) && AIBasePlanMove.Waiting(mm) && mm.Fail == "member Grok" && !AIBasePlanMove.Waiting(GwMove("x", "Furnace", "paused")) && !AIBasePlanMove.ChestOf(mm, out _, out _)
                      && tw == (AIBasePlanMove.TidyAct.Claim, ok),
            "BASEPLANMOVE W22: a chest wait — paused 'chest 2,-1', no worker, its target kept; a member wait 'member Grok'; neither is claimed, the base's other ok move is");

        var m23 = GwMove("m1", "WoodenWorkBench", "paused"); var r23 = new BasePlanRecord(); r23.Moves.Add(m23);
        string z1 = AIBasePlanMove.ChestTaken(r23, m23, GwCount(-1, ("Z", 0), ("Y", 1)), GwCount(-1, ("Z", 1), ("Y", 1)), n => true, null);
        var m23s = GwMove("m2", "SalvageAndRepairStation", "paused"); r23.Moves.Add(m23s);
        string z2 = AIBasePlanMove.ChestTaken(r23, m23s, GwCount(-1, ("Z", 0)), GwCount(-1, ("Z", 1)), n => true, null);
        var far = GwCount(-1, ("Z", 0));
        string z3 = AIBasePlanMove.ChestTaken(r23, m23, far, GwCount(-1, ("Z", 1)), n => false, null);
        string z4 = AIBasePlanMove.ChestTaken(r23, m23, null, null, null, new List<MoveHolder> { new MoveHolder { Member = "Z", N = 1, Near = true } });
        string z5 = AIBasePlanMove.ChestTaken(r23, m23s, null, null, null, new List<MoveHolder> { new MoveHolder { Member = "Z", N = 1, Near = true } });
        string z6 = AIBasePlanMove.ChestTaken(r23, m23s, null, null, null, new List<MoveHolder> { new MoveHolder { Member = "Z", N = 2, Near = true } });
        Program.Check(z1 == "Z" && z2 == "Z" && z3 == "" && far.Bags["Z"] == 1 && z4 == "Z" && z5 == "" && z6 == "Z",
            "BASEPLANMOVE W23: a chest wait — a member in the base up one since the wait began takes it (the salvage station too: 0→1); a rise outside the base is no take (moved up); after a restart (no counts) — holding it (PickedMin)");

        var r24 = new BasePlanRecord(); var w24 = GwMove("m1", "Anvil", "paused"); AIBasePlanMove.MemberWait(w24, "Grok", Now - 7200); r24.Moves.Add(w24);
        var a1 = AIBasePlanMove.MemberWaitNow(r24, w24, new MoveHolder { Member = "Grok", N = 1, Near = true });
        var a2 = AIBasePlanMove.MemberWaitNow(r24, w24, null);
        var a3 = AIBasePlanMove.MemberWaitNow(r24, w24, new MoveHolder { Member = "Grok", N = 0, Near = true });
        var a4 = AIBasePlanMove.MemberWaitNow(r24, w24, new MoveHolder { Member = "Grok", N = 1, Near = false });
        bool longOk = !AIBasePlanMove.PauseIfLong(r24, w24, Now) && w24.State == "paused";
        AIBasePlanMove.WaitBack(w24, Now);
        Program.Check(a1 == AIBasePlanMove.MemberWaitAct.Hand && a2 == AIBasePlanMove.MemberWaitAct.Back && a3 == AIBasePlanMove.MemberWaitAct.Back && a4 == AIBasePlanMove.MemberWaitAct.Keep
                      && longOk && w24.State == "ok" && w24.Fail == "",
            "BASEPLANMOVE W24: a member wait — the member in and holding it → hand over; gone or not holding it → ok again; holding it outside → still waiting, past 30 min too");

        var r25 = new BasePlanRecord(); r25.Slots.Add(new BasePlanSlot { Id = "s1", ForMove = "m1" });
        var w25 = GwMove("m1", "Furnace", "ok"); w25.To = "s1"; AIBasePlanMove.ChestWait(w25, 2, -1, Now - 1801); r25.Moves.Add(w25);
        bool ended = AIBasePlanMove.PauseIfLong(r25, w25, Now);
        Program.Check(ended && w25.State == "dropped" && w25.Fail.Contains("chest 2,-1") && r25.Slots[0].ForMove == "",
            "BASEPLANMOVE W25: a chest wait 30 min → dropped (no line), its target mark let go");

        var r26 = new BasePlanRecord(); var c26 = GwMove("m1", "Furnace", "ok"); AIBasePlanMove.ChestWait(c26, 2, -1, Now); var w26 = GwMove("m2", "Anvil", "ok"); AIBasePlanMove.MemberWait(w26, "Grok", Now);
        r26.Moves.Add(c26); r26.Moves.Add(w26);
        AIBasePlanMove.SwitchOff(r26, Now + 1);
        var g1 = Applied(null, Judged(Room()), Now);
        var gw = g1.Moves.Find(x => x.Item == "WoodenWorkBench"); AIBasePlanMove.Claim(gw, "Gemini", Now); AIBasePlanMove.ChestWait(gw, 2, -1, Now); gw.EntX = 40; gw.EntY = 40;   // in a chest: the next design no longer sees it on a tile
        var g2 = Applied(g1, Judged(Room()), Now + 100);
        var gw2 = g2.Moves.Find(x => x.Id == gw.Id);
        Program.Check(c26.State == "dropped" && w26.State == "dropped" && gw2 != null && gw2.State == "dropped" && gw2.Fail == AIBasePlanMove.Redesign,
            "BASEPLANMOVE W26: the switch off ends both waits (dropped); a new design ends a chest wait (dropped: redesign)");
    }

    // W27: a grave keeps its phase — back in the bag, placed on the design slot (a put back on its own tile)
    static void GoneGrave()
    {
        var p = GwMove("m1", "Furnace", "carry", "place", carrier: "X"); AIBasePlanMove.Graved(p, 4, 4, Now);
        var q = GwMove("m2", "Furnace", "carry", "restore", carrier: "X"); AIBasePlanMove.Graved(q, 4, 4, Now);
        var e = GwMove("m3", "Furnace", "carry", "", carrier: "X"); AIBasePlanMove.Graved(e, 4, 4, Now);
        var off = new BasePlanRecord(); var s = GwMove("m4", "Furnace", "carry", "place", carrier: "X"); AIBasePlanMove.Graved(s, 1, 1, Now); off.Moves.Add(s); AIBasePlanMove.SwitchOff(off, Now);
        Program.Check(p.State == "grave" && p.Phase == "place" && p.GraveX == 4 && AIBasePlanMove.Resume(p, true, false) == AIBasePlanMove.ResumeAct.Place
                      && q.Phase == "restore" && AIBasePlanMove.Resume(q, true, false) == AIBasePlanMove.ResumeAct.Restore && AIBasePlanMove.Resume(p, false, false) == AIBasePlanMove.ResumeAct.None
                      && e.Phase == "place" && s.State == "grave" && s.Phase == "restore",
            "BASEPLANMOVE W27: down while carrying → grave with its phase kept; back in the bag a place goes to the design slot, a put back to its own tile, not in the bag nothing; the switch off turns it to a put back");
    }

    // W28: the words
    static void GoneWords()
    {
        Program.Check(AIBasePlanAsk.HandText("WoodenWorkBench") == "아까 주운 작업대를 기지 설계 자리에 놓을게요."
                      && AIBasePlanAsk.TakenText("WoodenWorkBench") == "상자에서 꺼낸 작업대를 기지 설계 자리에 놓을게요."
                      && AIBasePlanAsk.ChestWaitText("WoodenWorkBench", 2, -1) == "작업대가 기지 상자(2,-1)에 들어가 있어요 — 하던 일 끝나면 꺼내서 기지 설계 자리에 놓을게요."
                      && AIBasePlanAsk.ChestLostText("Furnace", 2, -1) == "화로가 상자(2,-1)에 들어가 있어요 — 옮기기는 그만둘게요."
                      && AIBasePlanAsk.HostText("WoodenWorkBench") == "작업대를 주우셨네요 — 옮기기는 그만둘게요."
                      && AIBasePlanAsk.OtherText("WoodenWorkBench", 5, -7, "InventoryChest") == "작업대가 있던 자리(5,-7)에 다른 물건(상자)이 있어서 옮기기는 그만둘게요."
                      && AIBasePlanAsk.GraveText("WoodenWorkBench", 3, 4, false) == "작업대를 들고 있다가 쓰러졌어요 — 무덤(3,4)에 있을 거예요. 되찾으면 기지 설계 자리에 놓을게요."
                      && AIBasePlanAsk.GraveText("Furnace", 3, 4, true) == "화로를 들고 있다가 쓰러졌어요 — 무덤(3,4)에 있을 거예요. 되찾으면 원래 자리에 놓을게요.",
            "BASEPLANMOVE W28: the lines — picked up, taken out, in a chest, a put back in a chest, the host picked it up, another object there, down with it (place / put back)");
    }

    // W29: the game's lines
    static string GwSrc(string rel) => Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n"), @"//[^\n]*", "");
    static string GwBody(string src, string head)
    {
        int a = src.IndexOf(head, StringComparison.Ordinal); if (a < 0) return "";
        int b = src.IndexOf("\n    }\n", a, StringComparison.Ordinal);
        return b > a ? src.Substring(a, b - a) : src.Substring(a);
    }
    static void GoneGame()
    {
        string plan = GwSrc("AIBasePlan.cs"), watch = GwSrc("AIBaseTidyWatch.cs"), run = GwSrc("AIBaseTidyRun.cs"), moves = GwSrc("AIBasePlan.Moves.cs");
        string combat = GwSrc("AICombat.cs"), feats = GwSrc("AIGoalFeatures.cs"), bas = GwSrc("AIBase.cs");
        int ask = plan.IndexOf("MoveAskTick(server, rec);", StringComparison.Ordinal), wt = plan.IndexOf("if (rec != null && rec.AtPoint(l.X, l.Y)) { try { AIBaseTidyWatch.Watch(server, rec); } catch (Exception e)", StringComparison.Ordinal);
        int widen = plan.IndexOf("WidenLook(rec, l);", StringComparison.Ordinal);
        Program.Check(ask > 0 && wt > ask && widen > wt, "BASEPLANMOVE W29a: the watch runs in the look once a second (this base point), in its own try, after the questions and before the widening");

        string look = GwBody(watch, "static void Look(World server, BasePlanRecord rec)");
        int none = look.IndexOf("if (look.Count == 0 && !gone && !wait && !carry) return;", StringComparison.Ordinal);
        int circ = look.IndexOf("AIBaseStockReader.SureTiles(server)", StringComparison.Ordinal), placed = look.IndexOf("AIEdge.PlacedOn(server, tiles)", StringComparison.Ordinal);
        Program.Check(none > 0 && circ > none && placed > none && look.Contains("!AIBasePlan.MoveOn") && !watch.Contains("PlacedAt(") && !Regex.IsMatch(watch, @"\b(AILoadArea|LoadHold|LoadRing)\b")
                      && look.Contains("AIBaseStockReader.MoveHeld(\"move:\" + Key(rec, m), sure(m.EntX, m.EntY), now)") && GwBody(GwSrc("AIBaseStock.cs"), "public static Func<int, int, bool> SureTiles(World server)").Contains("AILoadArea.TileIn(circles, x, y, LoadRing.Immediate) && AILoadArea.EnableIn(cams, x, y)") && AIBasePlanMove.GapMs == LoadHold.GapMs
                      && watch.Contains("using (AIFrameProf.S(\"baseplan.movewatch\")) Look(server, rec);") && watch.Contains("AIBaseStockReader.ChestEntities(server)")
                      && !watch.Contains("TakeOffer(")
                      && Array.IndexOf(AIPerfWatch.Watched, "baseplan.movewatch") == AIPerfWatch.Watched.Length - 1,
            "BASEPLANMOVE W29b: nothing to watch ends the look before any query; the tiles' load by the immediate and enable circles held 3 s; the placed objects in one query (no PlacedAt); measured as baseplan.movewatch; the chests by the stock reader's query; old TakeOffer removed");

        string start = GwBody(run, "public override bool Start(World server, Entity player, float now)"), tick = GwBody(run, "public override BodyInput Tick(World server, Entity player, float now)");
        string owns = GwBody(run, "public static bool Owns(World server, Entity player, float now)");
        int sk = start.IndexOf("if (m.State == BasePlanMove.Doing && m.Phase == \"seek\")", StringComparison.Ordinal), goOn = start.IndexOf("if (m.State == BasePlanMove.Carry || m.State == BasePlanMove.Grave ||", StringComparison.Ordinal);
        int gone = start.IndexOf("if (bad == \"tile\" || bad.StartsWith(\"id \", StringComparison.Ordinal)) return OnGone(server, player, now, rec, m, sight);", StringComparison.Ordinal);
        int fail = start.IndexOf("AIBasePlanMove.Failed(rec, m, \"object changed: \" + bad, unix);", StringComparison.Ordinal);
        int settle = owns.IndexOf("AIBaseTidyWatch.Settle(server, rec, mv, sight, Me, unix)", StringComparison.Ordinal), claim = owns.IndexOf("AIBasePlanMove.Claim(mv, Me, unix)", StringComparison.Ordinal);
        int reread = tick.IndexOf("AIBody.InventoryCounts(server, player).TryGetValue(_item, out _bagBefore);", StringComparison.Ordinal), brk = tick.IndexOf("m.Phase = \"break\"; m.Bag0 = _bagBefore;", StringComparison.Ordinal);
        Program.Check(!bas.Contains("TakeFromChest(")
                      && sk > 0 && goOn > sk && start.Substring(sk, goOn - sk).Contains("OnGone(") && gone > 0 && fail > gone && settle > 0 && claim > settle
                      && GwBody(run, "bool OnGone(").Contains("AIBaseTidyWatch.Settle(server, rec, m, sight, Me, AIBasePlan.Unix)")
                      && GwBody(run, "bool StartPick(World server, Entity player, float now)").Contains("return OnGone(")
                      && !run.Contains("AIShare.Board.Chests") && !run.Contains("\"object changed: \" + wait") && !run.Contains("after the walk the tile holds")
                      && tick.Contains("AIBaseTidyRun.Tell(AIBasePlanAsk.OtherText(m.Item, m.EntX, m.EntY, itemThere));") && reread > 0 && brk > reread
                      && tick.Contains("inBag >= _placeBag &&") && !run.Contains("inBag > m.Bag0") && GwBody(run, "bool StartPlace(World server, Entity player, float now, bool restore)").Contains("TryGetValue(_item, out _placeBag);")
                      && tick.Contains("AIBaseTidyWatch.Apply(server, rec, m, AIBasePlanMove.GoneAct.Hand, who, Me, unix);") && tick.Contains("AIBaseTidyWatch.Apply(server, rec, m, AIBasePlanMove.GoneAct.ChestWait, who, Me, unix);")
                      && watch.Contains("Say(who, AIBasePlanAsk.HandText(m.Item, m.Phase == \"restore\"));") && run.Contains("if (End == SkillEnd.Down) AIBaseTidyWatch.CarrierDown(Me, _lastTile);"),
            "BASEPLANMOVE W29c: old TakeFromChest removed; a seek judged again before the going-on block; not on its tile → judged (never 'object changed: tile'), before the claim too; another object at the strike told; the bag read again before the first swing; the place watched against the bag when it began; a search's pick-up and chest by the watch's hand over; down → CarrierDown");

        Program.Check(GwBody(moves, "public static bool MovingNow(string item, string except)").Contains("m.Phase != \"seek\"") && GwBody(moves, "static int CarriedForMove(string member, string item)").Contains("m.Phase != \"seek\"")
                      && GwBody(moves, "public static bool MoveDropAt(").Contains("m.Phase == \"seek\"")
                      && GwBody(combat, "private static void Down(World server").Contains("AIBaseTidyWatch.CarrierDown(AIAgent.Cur?.Name, dt);")
                      && !feats.Contains("TakeOffer(") && owns.Contains("case AIBasePlanMove.TidyAct.TakeChest:"),
            "BASEPLANMOVE W29d: a seek holds nothing (not carried, not in another placing) and its drop is left to it; a member's down grave its carried moves; chest take runs via AIBaseTidyRun TakeChest (no TakeOffer in AIGoalFeatures)");
    }

    // W31 ~ W39: the counts from the first empty look and its holder, '/ai stop' on every carry, the grave's share, the put back's words, the
    // save after a hand over, one judgement a claim, the last steps to a drop, the reads kept down, the keys by record
    static void GoneMore()
    {
        var r = new BasePlanRecord(); var m = GwMove("m4", "WoodenWorkBench", "ok"); r.Moves.Add(m);
        var held = new List<MoveHolder> { new MoveHolder { Member = "X", N = 1, Near = true } };
        var w = new MoveWatch();
        AIBasePlanMove.WatchLook(w, m.Item, true, m.Item, 0); AIBasePlanMove.WatchLook(w, m.Item, true, "", 1000);
        bool first = AIBasePlanMove.FirstEmpty(w); if (first) w.Early = GwCount(-1, ("X", 0));
        bool gone = AIBasePlanMove.WatchLook(w, m.Item, true, "", 2000);
        AIBasePlanMove.Confirm(r, m, w, GwCount(-1, ("X", 1)), held, n => true, false);
        var g1 = AIBasePlanMove.SeenGain(r, m, w, GwCount(-1, ("X", 1)), held, n => true, false);
        var w2 = new MoveWatch { Seen = true, Gone = true, Early = GwCount(-1, ("X", 1)) };
        AIBasePlanMove.Confirm(r, m, w2, GwCount(-1, ("X", 1)), held, n => true, false);
        var g2 = AIBasePlanMove.SeenGain(r, m, w2, GwCount(-1, ("X", 1)), held, n => true, false);
        var j2 = AIBasePlanMove.Gone(r, m, new MoveSight(), w2, GwCount(-1, ("X", 1)), held, false, "Me", n => true, false);
        var rs = new BasePlanRecord(); var ms = GwMove("m1", "SalvageAndRepairStation", "ok"); rs.Moves.Add(ms);
        var w3 = new MoveWatch { Seen = true, Gone = true, Early = GwCount(-1, ("X", 1)) };
        AIBasePlanMove.Confirm(rs, ms, w3, GwCount(-1, ("X", 1)), held, n => true, false);
        var w4 = new MoveWatch { Seen = true, Gone = true, Early = GwCount(-1, ("X", 1)) };
        AIBasePlanMove.Confirm(r, m, w4, GwCount(-1, ("X", 1)), new List<MoveHolder> { new MoveHolder { Member = "X", N = 1, Near = false } }, n => false, false);
        var w5 = new MoveWatch();
        AIBasePlanMove.WatchLook(w5, m.Item, true, m.Item, 0); AIBasePlanMove.WatchLook(w5, m.Item, true, "", 1000); w5.Early = GwCount(-1, ("X", 0));
        AIBasePlanMove.WatchLook(w5, m.Item, true, m.Item, 2000);
        Program.Check(first && gone && w.Base != null && w.Base.Bags["X"] == 0 && w.Holder == "" && g1 == (GainAct.Member, "X")
                      && w2.Holder == "X" && g2 == (GainAct.Member, "X") && j2 == (AIBasePlanMove.GoneAct.Hand, "X") && w3.Holder == "" && w4.Holder == ""
                      && w5.Early == null && !AIBasePlanMove.FirstEmpty(w5),
            "BASEPLANMOVE W31: the counts of the first empty look are the base (a pick-up between the two empty looks is a rise); no rise and a near member holding it when it is found gone → that member (the salvage station needs 2, a far one is none); standing again drops the first empty look's counts");

        var rh = new BasePlanRecord();
        var c1 = GwMove("m4", "WoodenWorkBench", "carry", "place", worker: "Gemini", carrier: "Gemini"); var c2 = GwMove("m6", "CopperWorkbench", "carry", "place", worker: "Gemini", carrier: "Gemini");
        rh.Moves.Add(c1); rh.Moves.Add(c2);
        foreach (var x in rh.Moves.FindAll(x => AIBasePlanMove.Going(x) && x.Carrier == "Gemini")) AIBasePlanMove.HostStop(rh, x, Now);
        string run = GwSrc("AIBaseTidyRun.cs"), watch = GwSrc("AIBaseTidyWatch.cs");
        string stop = GwBody(run, "public static void HostStop()");
        Program.Check(c1.Phase == "restore" && c2.Phase == "restore" && stop.Contains("foreach (var m in rec.Moves.FindAll(x => AIBasePlanMove.Going(x) && (x.Carrier == me || x.Carrier == \"\" && x.Worker == me)))") && !stop.Contains("rec.Moves.Find("),
            "BASEPLANMOVE W32: '/ai stop' puts back every move the member carries (two handed over → both put back)");

        var rg = new BasePlanRecord();
        var gm = GwMove("m4", "WoodenWorkBench", "grave", "place", carrier: "X"); var om = GwMove("m5", "WoodenWorkBench", "ok"); rg.Moves.Add(gm); rg.Moves.Add(om);
        var bg = GwCount(-1, ("X", AIBasePlanMove.Own(rg, om, "X", 0)));
        var gg1 = AIBasePlanMove.Gain(bg, GwCount(-1, ("X", AIBasePlanMove.Own(rg, om, "X", 1))), n => true, false);
        var gg2 = AIBasePlanMove.Gain(bg, GwCount(-1, ("X", AIBasePlanMove.Own(rg, om, "X", 2))), n => true, false);
        string ct = AIBasePlanMove.ChestTaken(rg, om, GwCount(-1, ("X", 0)), GwCount(-1, ("X", AIBasePlanMove.Own(rg, om, "X", 1))), n => true, null);
        bool holds = AIBasePlanMove.Holds(rg, om, new MoveHolder { Member = "X", N = 1, Near = true });
        Program.Check(AIBasePlanMove.InGrave(rg, "WoodenWorkBench", "X", om) == 1 && AIBasePlanMove.InGrave(rg, "WoodenWorkBench", "X", gm) == 0 && gg1.act == GainAct.None && gg2 == (GainAct.Member, "X") && ct == "" && !holds,
            "BASEPLANMOVE W33: what comes into a bag goes first to the moves in that member's grave — one back from the grave is no pick-up (watch, chest wait, holding); a second one is");

        Program.Check(AIBasePlanAsk.HandText("WoodenWorkBench", true) == "아까 주운 작업대를 원래 자리에 다시 놓을게요." && AIBasePlanAsk.HandText("WoodenWorkBench") == "아까 주운 작업대를 기지 설계 자리에 놓을게요."
                      && watch.Contains("Say(who, AIBasePlanAsk.HandText(m.Item, m.Phase == \"restore\"));") && watch.Contains("Say(x, AIBasePlanAsk.HandText(m.Item, m.Phase == \"restore\"));"),
            "BASEPLANMOVE W34: a put back picked up by another member is said as a put back (its own tile), a place as the design's slot");

        string owns = GwBody(run, "public static bool Owns(World server, Entity player, float now)"), save = GwBody(watch, "internal static void SaveHanded(World server, Entity player, string me)");
        Program.Check(owns.IndexOf("AIBaseTidyWatch.SaveHanded(server, player, Me);", StringComparison.Ordinal) >= 0 && owns.IndexOf("AIBaseTidyWatch.SaveHanded(", StringComparison.Ordinal) < owns.IndexOf("AIBasePlanMove.Tidy(", StringComparison.Ordinal)
                      && save.Contains("AICharacterStore.SaveFromServer(server, player, \"basemove handed\");") && save.Contains("!_handed.Remove(me)")
                      && Regex.Matches(watch, @"_handed\.Add\(").Count == 3,
            "BASEPLANMOVE W35: a move handed over (the watch or a search, a chest take, a member coming in) — the member's character saved in its own next tick, once");

        string start = GwBody(run, "public override bool Start(World server, Entity player, float now)");
        int js = start.IndexOf("if (AIBaseTidyWatch.JustSettled(rec, m)) return StartSeek(server, player, now, rec, m);", StringComparison.Ordinal), sight = start.IndexOf("var again = AIBaseTidyRun.Sight(server, rec, m);", StringComparison.Ordinal);
        Program.Check(js > 0 && sight > js && watch.Contains("m.Phase = \"seek\"; _settled = (Key(rec, m), Time.frameCount);"),
            "BASEPLANMOVE W36: a claim judged a seek — its skill walks without judging (and saving) again that frame");

        string tick = GwBody(run, "public override BodyInput Tick(World server, Entity player, float now)");
        string walkStep = GwSrc("AIWalkStep.cs");
        Program.Check(tick.Contains("_walk.Step(server, player, now, out var walkIn, arriveNow: reached, holdSlot: 0, directOk: () => AIEdge.DirectStepOk(server, me, dir), directDir: dir)")
                      && tick.Contains("if (ns == WalkStatus.Arrived)")
                      && walkStep.Contains("var sm = AIDoorPass.SkillMove(0f, 0f, directOk, directDir.x, directDir.y);")
                      && GwBody(run, "bool SeekThere(World server, Entity player, float3 me, BasePlanMove m)").Contains("AutoPickUpItemCD>(player).pickupDistance"),
            "BASEPLANMOVE W37: a seek to a drop arrives when the drop is within the pick-up reach — past the way's end AIWalkStep goes straight at the drop");

        string look = GwBody(watch, "static void Look(World server, BasePlanRecord rec)");
        Program.Check(look.Contains("var placed = tiles.Count > 0 ? AIEdge.PlacedOn(server, tiles) : null;") && look.Contains("if (l) tiles.Add(new int2(m.EntX, m.EntY));")
                      && look.Contains("bool due = now - _countAt >= CountEveryMs || now < _countAt;") && watch.Contains("const long CountEveryMs = 2000;")
                      && !start.Contains("ChestCounts(") && tick.Contains("_chests = AIBaseTidyWatch.ChestCounts(server, m.Item);") && tick.Contains("_chestAt = now + ChestEvery;"),
            "BASEPLANMOVE W38: no placed-object scan without a surely loaded tile; a gone move nobody took and the waits read the counts every 2 s; the chests read right before the strike and every 2 s while searching");

        Program.Check(watch.Contains("static string Key(BasePlanRecord rec, BasePlanMove m) => (rec?.BaseId ?? \"\") + \"|\" + (m?.Id ?? \"\");")
                      && !Regex.IsMatch(watch, @"_(watch|wait)(\.TryGetValue|\.Remove|\[)\(?m\.Id"),
            "BASEPLANMOVE W39: the watch, the chest waits and the load hold keyed by the record and the move (not the id alone)");
    }

    // W40 ~ W45: chest-wait TakeChest flow, mutual exclusion, real-goal non-preemption, scope checks, /ai stop order, byte invariance, resurrection guards
    static void GoneTakeChest()
    {
        // W40: TidyAct.TakeChest basic, CanTakeChest==null compat, Claim priority over TakeChest, AnyTakeRunning blocks BEFORE Claim, RunningTake Hold/Pause
        var r = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var cw = GwMove("m1", "WoodenWorkBench", "ok"); AIBasePlanMove.ChestWait(cw, 2, -1, Now);
        var ok = GwMove("m2", "Furnace", "ok");
        r.Moves.Add(cw); r.Moves.Add(ok);
        var kCompat = Look("Gemini", 0);   // CanTakeChest == null
        var tCompat = AIBasePlanMove.Tidy(new BasePlanRecord { BaseId = "base", Moves = { cw } }, kCompat, new Dictionary<string, float>());
        var kPri = Look("Gemini", 0); kPri.CanTakeChest = _ => true;
        var tPri = AIBasePlanMove.Tidy(r, kPri, new Dictionary<string, float>());   // Claim wins over TakeChest
        var kAny = Look("Grok", 0); kAny.AnyTakeRunning = true; kAny.CanTakeChest = _ => true;
        var tAny = AIBasePlanMove.Tidy(r, kAny, new Dictionary<string, float>());   // AnyTakeRunning blocks even Ok Claim
        ok.State = BasePlanMove.Done;
        var kTake = Look("Gemini", 0); kTake.CanTakeChest = _ => true;
        var tTake = AIBasePlanMove.Tidy(r, kTake, new Dictionary<string, float>());
        var kHold = Look("Gemini", 0, running: true); kHold.RunningTake = true;
        var kCombat = Look("Gemini", 0, running: true, combat: true); kCombat.RunningTake = true;
        var kDown = Look("Gemini", 0, running: true, down: true); kDown.RunningTake = true;
        var kDanger = Look("Gemini", 0, running: true); kDanger.RunningTake = true; kDanger.Danger = true;
        bool guardCalled = false;
        var kBusy = Look("Gemini", 0, running: true); kBusy.CanTakeChest = _ => { guardCalled = true; return true; };
        var kOff = Look("Gemini", 0); kOff.MoveOn = false; kOff.CanTakeChest = _ => { guardCalled = true; return true; };
        var kOther = Look("Gemini", 0); kOther.Here = false; kOther.CanTakeChest = _ => { guardCalled = true; return true; };
        var tBusy = AIBasePlanMove.Tidy(r, kBusy, new Dictionary<string, float>());
        var tOff = AIBasePlanMove.Tidy(r, kOff, new Dictionary<string, float>());
        var tOther = AIBasePlanMove.Tidy(r, kOther, new Dictionary<string, float>());
        Program.Check(tCompat.act == AIBasePlanMove.TidyAct.None
                      && tPri == (AIBasePlanMove.TidyAct.Claim, ok)
                      && tAny.act == AIBasePlanMove.TidyAct.None
                      && tTake == (AIBasePlanMove.TidyAct.TakeChest, cw)
                      && AIBasePlanMove.Tidy(r, kHold, new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.Hold
                      && AIBasePlanMove.Tidy(r, kCombat, new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.Pause
                      && AIBasePlanMove.Tidy(r, kDown, new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.Pause
                      && AIBasePlanMove.Tidy(r, kDanger, new Dictionary<string, float>()).act == AIBasePlanMove.TidyAct.Pause
                      && tBusy.act == AIBasePlanMove.TidyAct.None && tOff.act == AIBasePlanMove.TidyAct.None && tOther.act == AIBasePlanMove.TidyAct.None && !guardCalled,
            "BASEPLANMOVE W40: TidyAct.TakeChest (null compat, Claim before TakeChest, AnyTakeRunning blocks before Claim, RunningTake Hold/Pause on combat/down/danger, guards skip CanTakeChest)");

        // W41: RealGoalChoiceBusy blocks preemption; per-member own-tick eligibility; world-scoped backoff & failure ladder (60/180/600s)
        var r2 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var cw2 = GwMove("m1", "WoodenWorkBench", "ok"); AIBasePlanMove.ChestWait(cw2, 2, -1, Now); r2.Moves.Add(cw2);
        var trBack = new BasePlanTakeTracker();
        string tkW1 = BasePlanTakeTracker.TakeKey("world-1", r2, cw2);
        string tkW2 = BasePlanTakeTracker.TakeKey("world-2", r2, cw2);
        trBack.RecordFail(tkW1, Now); // 60s
        bool f1In = trBack.IsBackedOff(tkW1, Now + 59) && !trBack.IsBackedOff(tkW1, Now + 60) && !trBack.IsBackedOff(tkW2, Now + 10);
        trBack.RecordFail(tkW1, Now + 60); // 180s
        bool f2In = trBack.IsBackedOff(tkW1, Now + 239) && !trBack.IsBackedOff(tkW1, Now + 240);
        trBack.RecordFail(tkW1, Now + 240); // 600s
        bool f3In = trBack.IsBackedOff(tkW1, Now + 839) && !trBack.IsBackedOff(tkW1, Now + 840);
        var clocks2 = new Dictionary<string, float>(StringComparer.Ordinal);
        var kNear = Look("Near", 0); kNear.CanTakeChest = m => !trBack.IsBackedOff(BasePlanTakeTracker.TakeKey("world-1", r2, m), Now + 30);
        var kFar = Look("Far", 0); kFar.CanTakeChest = m => !trBack.IsBackedOff(BasePlanTakeTracker.TakeKey("world-2", r2, m), Now + 30);
        var tNear = AIBasePlanMove.Tidy(r2, kNear, clocks2);
        var tFar = AIBasePlanMove.Tidy(r2, kFar, clocks2);
        string brain = GwSrc("AIBrain.cs"), run = GwSrc("AIBaseTidyRun.cs"), cmds = GwSrc("AIBody.Commands.cs");
        string invSrc = GwSrc("AIInventory.cs"), invMoveSrc = GwSrc("AIInventoryMove.cs");
        string canTake = GwBody(run, "static bool CanTakeChest(");
        int busyIdx = canTake.IndexOf("if (AIBrain.RealGoalChoiceBusy) return false;", StringComparison.Ordinal);
        int inMainIdx = canTake.IndexOf("AIBasePlanPlace.InMain(", StringComparison.Ordinal);
        Program.Check(f1In && f2In && f3In && tNear.act == AIBasePlanMove.TidyAct.None && tFar == (AIBasePlanMove.TidyAct.TakeChest, cw2)
                      && brain.Contains("internal static bool RealGoalChoiceBusy => Goal.IsReal && (S.Preparation != null || _held != null || StepScriptHasPendingPick());")
                      && busyIdx >= 0 && inMainIdx > busyIdx && !run.Contains("NearestEligibleForChest")
                      && canTake.Contains("takeRun.HostStopRev == AIGoals.GoalRevision")
                      && canTake.Contains("AIBody.BagHasRoomFor(server, player, item)")
                      && canTake.Contains("_takeTracker.IsBackedOff(TakeKey(rec, m), unix)"),
            "BASEPLANMOVE W41: RealGoalChoiceBusy checked first, world-scoped backoff 60/180/600s, and own-tick eligibility via BasePlanTakeTracker");

        // W42 & R5: actual BasePlanTakeTracker.AnyTakeRunning + SettleTakeRun across two-member tick orders:
        // (1) reversed tick order + 2000ms ChestLook protected by actual SettleTakeRun 5s grace backoff (taken=1, hand=1, placed=1)
        // (2) R5: when A's running take becomes invalid (move expired / base moved / switch off), B's tick excludes A from mutual exclusion
        //     WITHOUT clearing A's TakeRun, so A's next tick still sees myTake=true and reaches SameScopeAndMoveValid==false -> AIBody.Stop!
        var r3 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        r3.Slots.Add(new BasePlanSlot { Id = "sm1", X = -5, Y = 3, ForMove = "m1" });
        var cw3 = GwMove("m1", "WoodenWorkBench", "ok"); cw3.To = "sm1"; AIBasePlanMove.ChestWait(cw3, 2, -1, Now); r3.Moves.Add(cw3);
        var waitBase = GwCount(-1, ("A", 0), ("B", 0));
        var tracker = new BasePlanTakeTracker();
        string tk3 = BasePlanTakeTracker.TakeKey("w1", r3, cw3);
        var skillStatus = new Dictionary<object, BasePlanTakeStatus>();
        object skillA = new object();
        int takenCount = 0, handCount = 0, placedCount = 0;
        var clocks3 = new Dictionary<string, float>(StringComparer.Ordinal);
        // t=0: A starts TakeChest
        var kA0 = Look("A", 0); kA0.CanTakeChest = m => !tracker.IsBackedOff(BasePlanTakeTracker.TakeKey("w1", r3, m), Now);
        if (AIBasePlanMove.Tidy(r3, kA0, clocks3).act == AIBasePlanMove.TidyAct.TakeChest)
        {
            takenCount++;
            skillStatus[skillA] = BasePlanTakeStatus.Running;
            var trA = tracker.TakeOf("A");
            trA.Handle = skillA; trA.WorldId = "w1"; trA.BaseId = "base"; trA.BaseX = 0; trA.BaseY = 0;
            trA.MoveId = "m1"; trA.MoveKey = tk3; trA.Item = "WoodenWorkBench"; trA.ChestX = 2; trA.ChestY = -1; trA.StartAt = 0f;
        }
        // t=0.5: B ticks while A is running -> actual AnyTakeRunning returns true
        bool bSeesRunning = tracker.AnyTakeRunning("B", "w1", r3, true, true, true, Now, _ => true, h => skillStatus[h], _ => "");
        var kB0 = Look("B", 0.5f); kB0.AnyTakeRunning = bSeesRunning; kB0.CanTakeChest = m => !tracker.IsBackedOff(BasePlanTakeTracker.TakeKey("w1", r3, m), Now);
        bool bBlockedRunning = AIBasePlanMove.Tidy(r3, kB0, clocks3).act == AIBasePlanMove.TidyAct.None;
        // t=1 (unix=Now+1): A's take finishes Done; reversed order: B ticks BEFORE A's next tick and BEFORE 2000ms ChestLook
        skillStatus[skillA] = BasePlanTakeStatus.Done;
        bool bAnyAfterDone = tracker.AnyTakeRunning("B", "w1", r3, true, true, true, Now + 1, _ => true, h => skillStatus[h], _ => "");
        bool bBlockedGrace = true;
        for (int dt = 1; dt <= 5; dt++)
        {
            long u = Now + dt;
            var kBg = Look("B", dt + 1); kBg.Unix = u; kBg.AnyTakeRunning = bAnyAfterDone;
            kBg.CanTakeChest = m => !tracker.IsBackedOff(BasePlanTakeTracker.TakeKey("w1", r3, m), u);
            if (AIBasePlanMove.Tidy(r3, kBg, clocks3).act != AIBasePlanMove.TidyAct.None) bBlockedGrace = false;
        }
        // t=3 (2s after Done): ChestLook sees A gained 1 -> HandOver to A (carry)
        string whoTaken = AIBasePlanMove.ChestTaken(r3, cw3, waitBase, GwCount(-1, ("A", 1), ("B", 0)), _ => true, null);
        if (whoTaken == "A") { AIBasePlanMove.HandOver(cw3, "A", 0, Now + 3); handCount++; }
        var tResA = AIBasePlanMove.Tidy(r3, Look("A", 4), clocks3);
        if (tResA == (AIBasePlanMove.TidyAct.Resume, cw3)) { AIBasePlanMove.Placed(r3, cw3, Now + 4); placedCount++; }

        // R5 two-tick test: A's running take becomes invalid (move dropped / base moved / switch off); B ticks first, then A ticks
        var r5 = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var cw5 = GwMove("m5", "Furnace", "ok"); AIBasePlanMove.ChestWait(cw5, 4, 2, Now);
        var ok5 = GwMove("m6", "Anvil", "ok");
        r5.Moves.Add(cw5); r5.Moves.Add(ok5);
        var tr5 = new BasePlanTakeTracker();
        object skillA5 = new object();
        var runA5 = tr5.TakeOf("A");
        runA5.Handle = skillA5; runA5.WorldId = "w1"; runA5.BaseId = "base"; runA5.BaseX = 0; runA5.BaseY = 0;
        runA5.MoveId = "m5"; runA5.MoveKey = BasePlanTakeTracker.TakeKey("w1", r5, cw5); runA5.Item = "Furnace"; runA5.ChestX = 4; runA5.ChestY = 2;
        // Move expires (Dropped) while skillA5 is still Running
        cw5.State = BasePlanMove.Dropped;
        // Tick 1: B ticks first -> AnyTakeRunning excludes A (returns false) WITHOUT clearing A's Handle
        bool bAnyInvalid = tr5.AnyTakeRunning("B", "w1", r5, true, true, true, Now + 2, _ => true, _ => BasePlanTakeStatus.Running, _ => "");
        bool aHandlePreservedForOwnStop = ReferenceEquals(tr5.TakeOf("A").Handle, skillA5);
        var bCanProceed = AIBasePlanMove.Tidy(r5, new TidyLook { Me = "B", On = true, MoveOn = true, Here = true, Now = 2, Unix = Now + 2, AnyTakeRunning = bAnyInvalid, CanTakeChest = _ => true }, new Dictionary<string, float>());
        // Tick 2: A ticks -> sees myTake == true, SameScopeAndMoveValid == false -> stops & clears own TakeRun
        bool aMyTake = ReferenceEquals(skillA5, tr5.TakeOf("A").Handle);
        bool aStillValid = BasePlanTakeTracker.SameScopeAndMoveValid("w1", r5, true, true, true, tr5.TakeOf("A"), "A");
        if (aMyTake && !aStillValid) BasePlanTakeTracker.ClearTakeRun(tr5.TakeOf("A"));
        // Member leave (!joined("A")) does clear A's stale record
        var trLeave = new BasePlanTakeTracker();
        var runAL = trLeave.TakeOf("A");
        runAL.Handle = new object(); runAL.WorldId = "w1"; runAL.BaseId = "base"; runAL.MoveId = "m6"; runAL.Item = "Anvil";
        bool bAnyAfterLeave = trLeave.AnyTakeRunning("B", "w1", r5, true, true, true, Now + 3, n => n != "A", _ => BasePlanTakeStatus.Running, _ => "");
        bool leftMemberCleared = trLeave.TakeOf("A").Handle == null;

        Program.Check(takenCount == 1 && bSeesRunning && bBlockedRunning && !bAnyAfterDone && bBlockedGrace && handCount == 1 && placedCount == 1 && cw3.State == BasePlanMove.Done
                      && !bAnyInvalid && aHandlePreservedForOwnStop && bCanProceed == (AIBasePlanMove.TidyAct.Claim, ok5)
                      && aMyTake && !aStillValid && tr5.TakeOf("A").Handle == null
                      && !bAnyAfterLeave && leftMemberCleared,
            "BASEPLANMOVE W42/R5: real BasePlanTakeTracker enforces reversed-tick 5s grace (taken=1,hand=1,placed=1) and preserves invalid running TakeRun for owner's own Stop");

        // W43 & R6: sameScope 7-field snapshot + StartTakeChest silentFailure isolation (ErrandEnded / RecordFailure 0)
        var recMove = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        bool atOrigin = recMove.AtPoint(0, 0);
        recMove.BaseX = 12; recMove.BaseY = -4;
        bool atMoved = recMove.AtPoint(0, 0);
        string owns = GwBody(run, "public static bool Owns(World server, Entity player, float now)");
        string startTake = GwBody(run, "static bool StartTakeChest(");
        Program.Check(atOrigin && !atMoved
                      && owns.Contains("BasePlanTakeTracker.SameScopeAndMoveValid(")
                      && startTake.Contains("AIBaseStockReader.ChestEntities(server)")
                      && startTake.Contains("AIBase.View(server, e, float3.zero)")
                      && startTake.Contains("AIBase.KnownChests()")
                      && startTake.Contains("BasePlanTakeTracker.TakeMemWaitBackoffSeconds")
                      && startTake.Contains("AIInventory.ErrandRoute(server, player, mem, out int steps")
                      && startTake.Contains("AIInventory.ErrandMove(\"errand_take\", mem, item, -1, 1, -1, default,")
                      && startTake.Contains("move.silentFailure = true;")
                      && startTake.Contains("AIInventory.Stale(server, player, move)")
                      && startTake.Contains("AIBrain.CancelPendingChoices(") && startTake.Contains("AIBrain.StepScriptDropPicks(")
                      && startTake.Contains("AIActions.Make(AIInventory.MenuCandidate(move))") && startTake.Contains("AIBody.StartSkill(server, player, skill, now)")
                      && startTake.Contains("takeRun.WorldId =") && startTake.Contains("takeRun.BaseX = rec.BaseX;") && startTake.Contains("takeRun.BaseY = rec.BaseY;")
                      && invMoveSrc.Contains("public bool silentFailure;")
                      && invSrc.Contains("public override bool SuppressFailureReport => _move != null && _move.silentFailure || _drop?.Unconfirmed == true;")
                      && invSrc.Contains("if (AIInventory.Errand(_move.mode) && !_move.silentFailure) _errandGoal = AIGoals.Goal;")
                      && invSrc.Contains("if (_move == null || !_move.silentFailure)")
                      && brain.Contains("|| s.SuppressFailureReport;"),
            "BASEPLANMOVE W43/R6: SameScopeAndMoveValid, ErrandMove pipeline with silentFailure=true, and ErrandEnded/RecordFailure isolation verified");

        // W44: /ai stop order (HostStop < ClearGoal < SalvTakeHostStop < TakeHostStop < hard Stop), TakeHostStop preserves HostStopRev, backoff ladder & serialization byte invariance
        int stopAt = cmds.IndexOf("case \"stop\":", StringComparison.Ordinal);
        int iHost = cmds.IndexOf("AIBaseTidyRun.HostStop();", stopAt, StringComparison.Ordinal);
        int iClear = cmds.IndexOf("AIBrain.ClearGoal(", stopAt, StringComparison.Ordinal);
        int iSalv = cmds.IndexOf("AIBrain.SalvTakeHostStop();", stopAt, StringComparison.Ordinal);
        int iTake = cmds.IndexOf("AIBaseTidyRun.TakeHostStop();", stopAt, StringComparison.Ordinal);
        int iHard = cmds.IndexOf("Stop(server, player, now, \"/ai stop\", hard: true);", stopAt, StringComparison.Ordinal);
        string takeStop = GwBody(run, "public static void TakeHostStop()");
        var rSer = new BasePlanRecord { BaseId = "base", BaseX = 0, BaseY = 0 };
        var cwSer = GwMove("m1", "Furnace", "ok"); AIBasePlanMove.ChestWait(cwSer, 2, -1, Now); rSer.Moves.Add(cwSer);
        var setSer = new AIBasePlanSet(); setSer.Put(rSer);
        string bytesBefore = setSer.Write();
        var kSer = Look("Gemini", 0); kSer.CanTakeChest = _ => true;
        var serAct = AIBasePlanMove.Tidy(rSer, kSer, new Dictionary<string, float>());
        string bytesAfter = setSer.Write();
        bool noMoveMutation = !startTake.Contains("mv.State =") && !startTake.Contains("mv.Fail =") && !startTake.Contains("mv.Unix =") && !startTake.Contains("mv.NextTry =")
                              && !takeStop.Contains(".State =") && !takeStop.Contains(".Fail =");
        var revTest = new BasePlanTakeTracker();
        var revRun = revTest.TakeOf("A"); revRun.HostStopRev = 7; revRun.Handle = new object();
        BasePlanTakeTracker.ClearTakeRun(revRun);
        Program.Check(stopAt > 0 && iHost > stopAt && iClear > iHost && iSalv > iClear && iTake > iSalv && iHard > iTake
                      && takeStop.Contains("run.HostStopRev = AIGoals.GoalRevision;") && takeStop.Contains("BasePlanTakeTracker.ClearTakeRun(run);")
                      && revRun.HostStopRev == 7 && revRun.Handle == null
                      && BasePlanTakeTracker.TakeFailLadder.Length == 3 && BasePlanTakeTracker.TakeFailLadder[0] == 60 && BasePlanTakeTracker.TakeFailLadder[1] == 180 && BasePlanTakeTracker.TakeFailLadder[2] == 600
                      && BasePlanTakeTracker.TakeLimitSeconds == 30f && BasePlanTakeTracker.TakeHandoverGraceSeconds == 5 && BasePlanTakeTracker.TakeMemWaitBackoffSeconds == 5
                      && serAct == (AIBasePlanMove.TidyAct.TakeChest, cwSer) && bytesBefore == bytesAfter && noMoveMutation,
            "BASEPLANMOVE W44: /ai stop calls TakeHostStop after ClearGoal/SalvTakeHostStop, ClearTakeRun preserves HostStopRev, ladder 60/180/600s, BasePlanMove bytes unchanged");

        // W45: scoped resurrection guards (removed dead functions stay gone; the ground fix's block take is OfferForScript's fetch)
        string flowSrc = GwSrc("Core/AIBasePlanMoveFlow.cs"), askSrc = GwSrc("Core/AIBasePlanAsk.cs");
        string watchSrc = GwSrc("AIBaseTidyWatch.cs"), featsSrc = GwSrc("AIGoalFeatures.cs"), baseSrc = GwSrc("AIBase.cs");
        string gfixSrc = GwSrc("Core/AIFarmGroundFix.cs");
        Program.Check(!flowSrc.Contains("TakeLife(")
                      && !askSrc.Contains("MoveTakeWords(")
                      && !watchSrc.Contains("TakeOffer(")
                      && !featsSrc.Contains("TakeOffer(")
                      && !baseSrc.Contains("TakeFromChest(")
                      && !gfixSrc.Contains("TakeLife(")
                      && GwSrc("AIFarmGroundFixRun.cs").Contains("ok = AIFarmFetch.GroundFixBlockCandidate(server, player, o, curKey, t, ts, blocks, out var fetchOffer, out run, out bud, out bagFull, needCount: wantCount);")
                      && GwSrc("AIFarmFetch.cs").Contains("int ask = FarmGroundFixBatchRules.AskCount(needCount, bagRoom, out bool itemBagFull);"),
            "BASEPLANMOVE W45: removed dead functions (AIBasePlanMove.TakeLife, AIBasePlanAsk.MoveTakeWords, AIBaseTidyWatch.TakeOffer, AIBase.TakeFromChest, AIFarmGroundFix.TakeLife) stay gone; the ground fix's block take is OfferForScript's fetch of the tile's block, asked by the ground's fix tiles (AskCount)");
    }
}
