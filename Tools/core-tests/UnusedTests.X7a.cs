// 안 쓰는 물건 정리 X7a (design.md 5-1 · 3-3 · 4-4, 7-2 X7a 1 ~ 8, HEAD 결정 '표시가 그 칸에 없을 때' · 'NoRoom 까닭 말'): the marked bag gear moved —
// Core/AIUnusedMove.cs (BagMoves, the [안 씀] room and the spare, Q5 (a), the 나눔 chest piece), GearJudged.Look's H4 rule for marks, PlaceAllowed's
// [안 씀] want, Sync's placed [안 씀], Expand's NoRoom words — by value; the game wiring by its calls.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class UnusedTests
{
    static GearPiece Bag(string item, int slot, int amount, string owner = "Grok", int max = 100) => P(item, "MiningPick", 40, GearAt.Bag, owner, slot, amount, max);
    static List<GearMove> Moves(GearJudged j, List<GearPiece> pieces, Func<SortChest> unusedTo, Func<GearPiece, string> shareTo, List<string> ev, out int waiting, List<string> deferred = null, ICollection<string> failed = null)
        => AIUnusedMove.BagMoves(j, pieces, "Grok", unusedTo, shareTo, failed, ev, out waiting, deferred);

    public static void RunX7a()
    {
        bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try { X7aCore(); X7aPlace(); X7aWiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static void X7aCore()
    {
        long t0 = 2_000_000;
        var (rows, t) = Base();
        Func<SortChest> To() => AIUnusedMove.UnusedTo(new UnusedRoom(rows, t, 0, 0), () => AIUnusedMove.PickSpare(rows, t));
        Func<GearPiece, string> gearChest = p => "chest:-5,-1";

        // ---- 1 the four the same → a move into the nearest [안 씀] with room
        var j = new GearJudged(); var u = Bag("CopperMiningPick", 7, 12); j.Answer(u, Judge.Unused, 60, "Grok", t0);
        var ev = new List<string>(); var pieces = new List<GearPiece> { Bag("CopperMiningPick", 7, 12), Bag("CopperMiningPick", 8, 100) };
        j.Look(pieces, "Grok", false, null, t0 + 1);
        var mv = Moves(j, pieces, To(), gearChest, ev, out int w1);
        Check(mv.Count == 1 && mv[0].Slot == 7 && mv[0].Dur == 12 && mv[0].To == "chest:5,3" && mv[0].ToKey == K(5, 3) && mv[0].Value == Judge.Unused && w1 == 0 && ev.Count == 0,
            $"X7a-1 the four the same (slot 7 · item · variation · 12%): a move into [안 씀] 5,3 ({string.Join(" | ", mv.Select(m => m.Text))})");

        // ---- 2 the hotbar swapped a better piece of the name into the slot (durability up): no move, the mark goes; used since (down): 씀, no move
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        pieces = new List<GearPiece> { Bag("CopperMiningPick", 7, 100) }; ev = new List<string>();
        ev.AddRange(j.Look(pieces, "Grok", false, null, t0 + 1)); mv = Moves(j, pieces, To(), gearChest, ev, out _);
        Check(mv.Count == 0 && j.Get(GearJudged.BagKey("Grok", 7, "CopperMiningPick", 0)) == null && ev.Count == 1 && ev[0].Contains("표시 지움 — 다른 조각"),
            $"X7a-2 H4 a better piece came into the marked slot (12 → 100): not moved, the mark goes ({string.Join(" | ", ev)})");
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 50), Judge.Unused, 60, "Grok", t0);
        pieces = new List<GearPiece> { Bag("CopperMiningPick", 7, 40) }; ev = new List<string>();
        ev.AddRange(j.Look(pieces, "Grok", false, null, t0 + 1)); mv = Moves(j, pieces, To(), gearChest, ev, out _);
        Check(mv.Count == 0 && j.Get(GearJudged.BagKey("Grok", 7, "CopperMiningPick", 0))?.Value == Judge.Use && ev.Count == 1 && ev[0].Contains("표시 뒤 씀 — 옮기지 않음"),
            "X7a-2 H4 used since the mark (50 → 40): not moved, taken back as 씀");

        // ---- 3 HEAD 결정: the slot changed — the same item · variation with durability ≤ the shown one, the hand / chosen hand left out
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        var hand = Bag("CopperMiningPick", 2, 12); hand.Guard = true;
        pieces = new List<GearPiece> { hand, Bag("CopperMiningPick", 4, 12), Bag("CopperMiningPick", 5, 100) }; ev = new List<string>();
        ev.AddRange(j.Look(pieces, "Grok", false, null, t0 + 1)); mv = Moves(j, pieces, To(), gearChest, ev, out _);
        Check(mv.Count == 1 && mv[0].Slot == 4 && j.Get(GearJudged.BagKey("Grok", 4, "CopperMiningPick", 0))?.Value == Judge.Unused && j.Get(GearJudged.BagKey("Grok", 7, "CopperMiningPick", 0)) == null && ev.Count == 0,
            "X7a-3 the slot changed (7 → 4): the mark follows the same three (the hand's 12% left out, the 100% not ≤ 12) and that slot moves");
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 50), Judge.Share, 60, "Grok", t0);
        pieces = new List<GearPiece> { Bag("CopperMiningPick", 3, 45) }; ev = new List<string>();
        ev.AddRange(j.Look(pieces, "Grok", false, null, t0 + 1)); mv = Moves(j, pieces, To(), gearChest, ev, out _);
        Check(mv.Count == 0 && j.Get(GearJudged.BagKey("Grok", 3, "CopperMiningPick", 0))?.Value == Judge.Use && ev.Count == 1 && ev[0].Contains("표시 뒤 씀"),
            "X7a-3 HEAD 결정: found in another slot with less durability (50 → 45, used since) — followed, then the mark taken back (씀), no move");
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0);
        pieces = new List<GearPiece> { hand }; ev = new List<string>();
        ev.AddRange(j.Look(pieces, "Grok", false, null, t0 + 1));
        Check(j.Count == 0 && ev.Count == 1 && ev[0].Contains("표시 지움 — 그 칸에도 다른 칸에도 없음(다음 보고에서 다시 물음)") && j.Due(Bag("CopperMiningPick", 9, 12), 60, t0 + 2),
            $"X7a-3 HEAD 결정: not found (only in the hand) — the mark goes with an event; the piece is new again (asked at the next report) ({string.Join(" | ", ev)})");
        // a 씀 record found nowhere is left (30 days), as X4
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Use, 60, "Grok", t0);
        Check(j.Look(new List<GearPiece>(), "Grok", false, null, t0 + 1).Count == 0 && j.Count == 1, "X7a-3 a 씀 record not found stays (L3-2: 30 days) — only marks go");

        // ---- 4 the spare (3-3): far from the stations first, then more slots, then key; one per base at a time (B11)
        var sp = new List<SortChest> { C(1, 1), C(2, 2), C(3, 3), C(0, 9, ("Fiber", 1)) };
        sp[0].NearStation = true; sp[0].Slots = 36; sp[1].Slots = 18; sp[2].Slots = 27;
        var st = new ChestRoleTable { Assigned = true }; st.Of(K(9, 9)).R[1] = 1;
        var pick = AIUnusedMove.PickSpare(sp, st);
        sp[2].NearStation = true; var pick2 = AIUnusedMove.PickSpare(sp, st);
        st.Of(K(2, 2)).R[5] = 1; var pick3 = AIUnusedMove.PickSpare(sp, st);
        Check(pick?.Key == K(3, 3) && pick2?.Key == K(2, 2) && pick3?.Key == K(1, 1) && AIUnusedMove.PickSpare(new List<SortChest> { C(0, 9, ("Fiber", 1)) }, st) == null,
            "X7a-4 the spare: an empty one with no role, outside the stations' 10 tiles first (36 slots beside a station loses), then more slots (27 > 18; both beside: 36 > 27), a role or contents: never");
        var board = new UnusedSpareBoard();
        Check(board.Try("main", "Grok", 0) && board.Try("main", "Grok", 1000) && !board.Try("main", "Gemini", 59_000) && board.Try("main", "Gemini", 61_000) && board.Try("out", "Grok", 61_000),
            "X7a-4 B11: one spare take per base at a time (another member within 60 s waits)");
        // [안 씀] full → the spare becomes the target; two pieces into one empty spare; no spare → waiting
        var (rf, tf) = Base(); rf.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12), Judge.Unused, 60, "Grok", t0); j.Answer(Bag("WoodMiningPick", 9, 80), Judge.Unused, 60, "Grok", t0);
        pieces = new List<GearPiece> { Bag("CopperMiningPick", 7, 12), Bag("WoodMiningPick", 9, 80) };
        int spares = 0; SortChest given = null;
        Func<SortChest> spare = () => { spares++; var c = AIUnusedMove.PickSpare(rf, tf); if (c != null) { tf = AIChestRoles.SetUnused(tf, rf, c.Key, true, 0, "code"); given = c; } return c; };
        mv = Moves(j, pieces, AIUnusedMove.UnusedTo(new UnusedRoom(rf, tf, 0, 0), spare), gearChest, new List<string>(), out int w4);
        Check(mv.Count == 2 && given != null && mv.All(m => m.ToKey == given.Key) && spares == 1 && w4 == 0 && tf.IsUnused(given.Key) && tf.Get(given.Key).By == "code",
            $"X7a-4 [안 씀] full: one empty spare made [안 씀] (by code) takes both pieces ({given?.Key})");
        var (rn, tn) = Base(); rn.Find(c => c.X == 5 && c.Y == 3).Free = 0; rn.RemoveAll(c => c.Empty);
        var dn = new List<string>();
        mv = Moves(j, pieces, AIUnusedMove.UnusedTo(new UnusedRoom(rn, tn, 0, 0), () => AIUnusedMove.PickSpare(rn, tn)), gearChest, new List<string>(), out int w5, dn);
        Check(mv.Count == 0 && w5 == 2 && j.Get(GearJudged.BagKey("Grok", 7, "CopperMiningPick", 0))?.Value == Judge.Unused && AIUnusedMove.WaitEvent(w5) == "unused: 안 쓰는 장비 상자에 자리 없음(빈 상자 없음) — 2개 옮기지 못함, 상자 1개 놓기 허용",
            "X7a-5 Q5 (a): [안 씀] full and no empty spare — nothing moves, 2 wait (the marks stay), the event says one chest may be placed");

        // ---- 6 · 7 나눔 → the gear chest (never [안 씀]); no gear chest room → stays, said, mark kept
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 8, 100), Judge.Share, 60, "Grok", t0);
        pieces = new List<GearPiece> { Bag("CopperMiningPick", 8, 100) };
        mv = Moves(j, pieces, To(), gearChest, new List<string>(), out _);
        Check(mv.Count == 1 && mv[0].To == "chest:-5,-1" && mv[0].ToKey == "" && mv[0].Value == Judge.Share, "X7a-6 N3 나눔: into the gear chest DepositChestIn picks (K5), not [안 씀] though it has room");
        dn = new List<string>();
        mv = Moves(j, pieces, To(), p => null, new List<string>(), out int w7, dn);
        Check(mv.Count == 0 && w7 == 0 && dn.Count == 1 && dn[0] == "gear: CopperMiningPick 가방 칸 8 나눔 — 장비 상자 자리 없음, 가방에 둠" && j.Get(pieces[0].Key)?.Value == Judge.Share,
            "X7a-7 나눔 with no gear chest room: stays in the bag, said, the mark kept — never [안 씀], never counted as waiting for a chest");

        // ---- 8 M4 a plan uses it: deferred (mark kept); the plan over → moved. A guarded piece: the mark goes. A failed item: left out
        j = new GearJudged(); j.Answer(Bag("CopperSword", 4, 90), Judge.Share, 30, "Grok", t0);
        var sw = Bag("CopperSword", 4, 90); sw.PlanUse = GearPlanUse.Step("give", "CopperSword"); dn = new List<string>();
        mv = Moves(j, new List<GearPiece> { sw }, To(), gearChest, new List<string>(), out _, dn);
        sw.PlanUse = GearPlanUse.None; var mv2 = Moves(j, new List<GearPiece> { sw }, To(), gearChest, new List<string>(), out _);
        Check(mv.Count == 0 && dn.Count == 1 && dn[0].Contains("옮김 미룸 — 남은 단계 give CopperSword") && mv2.Count == 1 && mv2[0].Slot == 4,
            "X7a-8 M4: a stopped plan's give CopperSword keeps it (deferred, said), the plan over → the next tidy moves it");
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 1, 30), Judge.Unused, 60, "Grok", t0);
        var g1 = Bag("CopperMiningPick", 1, 30); g1.Guard = true; ev = new List<string>();
        mv = Moves(j, new List<GearPiece> { g1 }, To(), gearChest, ev, out _);
        var j2 = new GearJudged(); j2.Answer(Bag("CopperMiningPick", 1, 30), Judge.Unused, 60, "Grok", t0);
        var mv3 = Moves(j2, new List<GearPiece> { Bag("CopperMiningPick", 1, 30) }, To(), gearChest, new List<string>(), out _, null, new HashSet<string> { "CopperMiningPick" });
        Check(mv.Count == 0 && j.Count == 0 && ev.Count == 1 && ev[0].Contains("손·고른 손·하나뿐인 도구·정리 운반이라 옮기지 않음") && mv3.Count == 0 && j2.Count == 1,
            "X7a-8 2-7 a piece guarded since (the hand, the only pick): the mark goes with an event; an item whose tidy failed in this plan: left out (the mark kept)");
        // another member's marks are not mine
        j = new GearJudged(); j.Answer(Bag("CopperMiningPick", 7, 12, "Gemini"), Judge.Unused, 60, "Gemini", t0);
        Check(Moves(j, new List<GearPiece> { Bag("CopperMiningPick", 7, 12, "Gemini") }, To(), gearChest, new List<string>(), out _).Count == 0, "X7a-1 D1: only my own bag's marks move");

        // ---- 9 the 나눔 done: the chest's piece (same three, no record first) is 씀(나눔), the bag record goes
        j = new GearJudged(); var shp = Bag("CopperMiningPick", 8, 100); j.Answer(shp, Judge.Share, 60, "Grok", t0);
        var c4 = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 4, 100, 100, K(-5, -1), -5, -1); var c5 = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 5, 100, 100, K(-5, -1), -5, -1);
        var c6 = P("CopperMiningPick", "MiningPick", 40, GearAt.Chest, "", 6, 70, 100, K(-5, -1), -5, -1);
        j.Answer(c4, Judge.Use, 60, "Gemini", t0);
        var into = AIUnusedMove.SharedPiece(new[] { c6, c4, c5 }, -5, -1, "CopperMiningPick", 0, 100, j);
        j.SharedInto(shp.Key, into, 60, t0 + 5);
        Check(into == c5 && j.Get(shp.Key) == null && j.Get(c5.Key)?.Value == Judge.UseShared && j.Get(c4.Key)?.By == "Gemini" && AIUnusedMove.SharedPiece(new[] { c6 }, -5, -1, "CopperMiningPick", 0, 100, j) == null,
            "X7a-6 2-7 the 나눔 done: the chest piece of the same three with no record (slot 5, not the judged slot 4, not the 70%) is 씀(나눔); the bag record goes");

        // ---- the wait board (Q5 (a)): each member's count, 10 minutes
        var wb = new UnusedWaitBoard(); wb.Set("main", "Grok", 2, 0); wb.Set("main", "Gemini", 1, 0); wb.Set("out", "Grok", 5, 0);
        int a = wb.Waiting("main", 1000); wb.Set("main", "Gemini", 0, 2000);
        Check(a == 3 && wb.Waiting("main", 3000) == 2 && wb.Waiting("main", UnusedWaitBoard.KeepMs + 10) == 0, "X7a-5 the wait board: the members' counts of a base (3), a 0 takes one out, 10 minutes then none");
    }

    static void X7aPlace()
    {
        // ---- 5 Q5 (a): PlaceAllowed — when PlaceBase skips (!d.Allow, e.g. a non-empty <70% spare exists that [안 씀] cannot take),
        //      and every [안 씀] is full with pieces waiting → one chest allowed for [안 씀]. When no <70% spare exists, PlaceBase allows a normal chest (Group -1).
        var (rows, t) = Base(); rows.RemoveAll(c => c.Empty); foreach (var c in rows) c.Free = 0;
        var partialSpare = C(8, 7, ("Wood", 1)); partialSpare.Free = 17;   // non-empty spare at 5% (<70%) -> PlaceBase skips
        var rowsBlocked = new List<SortChest>(rows) { partialSpare };
        ChestPlaceFacts F(int waiting) => new ChestPlaceFacts { IsChest = true, InBase = true, Count = 1, Chests = rowsBlocked, Roles = t, TableLive = true, BaseId = "main", UnusedWaiting = waiting };
        var d = AIChestSort.PlaceAllowed(F(3));
        Check(d.Checked && d.Allow && d.Count == 1 && d.Group == AIUnusedMove.PlacedMark && d.Why.Contains("[안 씀] 상자에 자리 없음(안 쓰는 장비 3개 기다림). 새 상자는 [안 씀]"),
            $"X7a-5 Q5 (a): non-empty <70% spare blocks general chest, [안 씀] full, 3 waiting → one chest allowed, its role [안 씀] ({d.Why})");
        var dGeneral = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, Count = 1, Chests = rows, Roles = t, TableLive = true, BaseId = "main", UnusedWaiting = 3 });
        var d0 = AIChestSort.PlaceAllowed(F(0));
        rowsBlocked.Find(c => c.X == 5 && c.Y == 3).Free = 1; var dRoom = AIChestSort.PlaceAllowed(F(3)); rowsBlocked.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        var withEmpty = new List<SortChest>(rowsBlocked) { C(9, 9) };
        var dEmpty = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, Count = 1, Chests = withEmpty, Roles = t, TableLive = true, BaseId = "main", UnusedWaiting = 3 });
        Check(dGeneral.Allow && dGeneral.Group == -1 && !d0.Allow && !dRoom.Allow && dRoom.Group != AIUnusedMove.PlacedMark && !dEmpty.Allow && dEmpty.Fact.SkipKind == ChestSkipKind.UnclassifiedRoom,
            "X7a-5 Q5 (a) only then: roled-only base keeps normal chest (Group -1); nothing waiting or [안 씀] with room or an empty spare → not [안 씀]");
        // HEAD 결정 11-19 (나): an empty chest with a role ([안 씀] never takes it) is not counted while pieces wait — one chest is allowed; no role
        // is taken away. Without waiting pieces, with an empty spare, with [안 씀] room, an unseen chest or another member's chest on its way: as before
        var roledEmpty = C(9, 9); var rE = new List<SortChest>(rowsBlocked) { roledEmpty }; t.Of(K(9, 9)).R[1] = 2;
        ChestPlaceFacts FE(int waiting, List<SortChest> rr, int placing = 0) => new ChestPlaceFacts { IsChest = true, InBase = true, Count = 1, Chests = rr, Roles = t, TableLive = true, BaseId = "main", UnusedWaiting = waiting, Placing = placing };
        var dRoled = AIChestSort.PlaceAllowed(FE(2, rE));
        var dRoled0 = AIChestSort.PlaceAllowed(FE(0, rE));
        var rES = new List<SortChest>(rE) { C(8, 8) }; var dSpare = AIChestSort.PlaceAllowed(FE(2, rES));
        var rEU = new List<SortChest>(rE); var unseen = C(7, 7); unseen.Opened = false; rEU.Add(unseen); var dUnseen = AIChestSort.PlaceAllowed(FE(2, rEU));
        var dPlacing = AIChestSort.PlaceAllowed(FE(2, rE, 1));
        rowsBlocked.Find(c => c.X == 5 && c.Y == 3).Free = 1; var dRoom2 = AIChestSort.PlaceAllowed(FE(2, rE)); rowsBlocked.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        Check(dRoled.Allow && dRoled.Count == 1 && dRoled.Group == AIUnusedMove.PlacedMark && dRoled.Why.Contains("빈 여분 없고(용도 있는 빈 상자 1개는 [안 씀]이 받지 않음) [안 씀] 상자에 자리 없음(안 쓰는 장비 2개 기다림)")
            && t.Get(K(9, 9)).R[1] == 2 && !t.Keep(K(9, 9)) && dRoled.Assign == null,
            $"X7a-5 HEAD (나): only an empty [광물2] (a role) + non-empty <70% spare and [안 씀] full, 2 waiting → one chest, for [안 씀]; the [광물2] keeps its role ({dRoled.Why})");
        Check(!dRoled0.Allow && !dSpare.Allow && dSpare.Fact.SkipKind == ChestSkipKind.UnclassifiedRoom && !dUnseen.Allow && dUnseen.Group != AIUnusedMove.PlacedMark && !dPlacing.Allow && dPlacing.Group != AIUnusedMove.PlacedMark
            && !dRoom2.Allow && dRoom2.Group != AIUnusedMove.PlacedMark,
            "X7a-5 HEAD (나) only then: no waiting, empty spare, unseen chest, another member's chest on its way, or [안 씀] room → not allowed");
        t.Map.Remove(K(9, 9));
        // no [안 씀] at all and a non-empty <70% spare: one chest for [안 씀]
        var (r2, t2) = Base(false); r2.RemoveAll(c => c.Empty); foreach (var c in r2) c.Free = 0;
        var p2 = C(8, 7, ("Wood", 1)); p2.Free = 17; r2.Add(p2);
        var dNone = AIChestSort.PlaceAllowed(new ChestPlaceFacts { IsChest = true, InBase = true, Count = 1, Chests = r2, Roles = t2, TableLive = true, BaseId = "main", UnusedWaiting = 1 });
        Check(dNone.Allow && dNone.Group == AIUnusedMove.PlacedMark, "X7a-5 Q5 (a): no [안 씀] chest yet and non-empty <70% spare — one chest, for [안 씀]");
        // the placed chest becomes [안 씀] (Sync, the placing g)
        var (r3, t3) = Base(); var nc = C(7, 7); r3.Add(nc);
        var sync = AIChestRoles.Sync(t3, r3, true, (x, y) => x == 7 && y == 7 ? AIUnusedMove.PlacedMark : -1, G, S, 5);
        Check(sync.Changed && sync.Table.IsUnused(nc.Key) && sync.Table.Label(nc.Key) == "[안 씀2]" && sync.Table.Get(nc.Key).By == "놓기" && sync.Log.Exists(l => l.Contains("placed for [안 씀]")),
            "X7a-5 Q5 (a): the chest placed through that check becomes [안 씀] ([안 씀2] beside 5,3), by 놓기");

        // ---- HEAD 결정 (impl-2 넣기 위험): a gear store named into a full [안 씀] — NoRoom says '[안 씀] 상자에 자리 없음'
        var (r4, t4) = Base(); r4.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        var ask = new StoreAsk { Item = "CopperPickaxe", Named = "chest:5,3", NamedKey = K(5, 3) };
        var ex = AIChestSort.Expand(ask, new[] { SI("CopperPickaxe", 1, 7) }, r4, t4, true, 0, 0);
        var ex2 = AIChestSort.Expand(new StoreAsk { Item = "CopperOre", Named = "chest:5,3", NamedKey = K(5, 3) }, new[] { SI("CopperOre", 5) }, r4.Select(c => { var v = C(c.X, c.Y); v.Free = 0; return v; }).ToList(), t4, true, 0, 0);
        Check(ex.Status == ExpandStatus.NoRoom && ex.UnusedFull && ex.Why == "넣을 상자 없음 — [안 씀] 상자에 자리 없음" && ex2.Status == ExpandStatus.NoRoom && !ex2.UnusedFull && ex2.Why == "넣을 상자 없음 — 용도·넘침 상자 모두 가득(표)",
            $"X7a HEAD: a gear store into a full [안 씀] — '{ex.Why}'; a non-gear store with every chest full keeps '{ex2.Why}'");
    }

    static void X7aWiring()
    {
        string share = BagTidyTests.Src("AIShare.Tidy.cs"), bag = BagTidyTests.Src("AIShare.BagTidy.cs"), cs = BagTidyTests.Src("AIBrain.CraftScript.cs"), menu = BagTidyTests.Src("AIInventoryMenu.cs"),
            pshare = BagTidyTests.Src("AIPlanner.Share.cs"), sort = BagTidyTests.Src("AIShare.ChestSort.cs"), mv = BagTidyTests.Src("AIPlanner.UnusedMove.cs");
        Check(share.Contains("if (AITestSwitches.ChestSortActive) res.AddRange(AIPlanner.UnusedSteps(")
            && share.Contains("AppendTidySteps(res,") && bag.Contains("AppendTidySteps(res,")
            && bag.Contains("res.AddRange(AIPlanner.UnusedRows(w, p, wait, "),
            "X7a wiring 5-1: T1 · T2 (TidySteps), ① · ② (NamedTidySteps) put the moves as store steps; T3 · ⑥ as rows after the bag rows");
        Check(System.Text.RegularExpressions.Regex.Matches(cs, @"IdleStoreRow\(server, player, o, id, d\.TidyCount, d\.TidyWhere, AIBody\.Current\?\.Key \?\? """", AIPlanner\.UnusedRowSlot\(server, player, d\.Item, d\.TidyWhere\)\)").Count == 2
            && menu.Contains("string where, string currentKey, int slot = -1)") && menu.Contains("&& (slot == -1 || i.slot == slot));"),
            "X7a wiring: the idle tidy's two store rows (T3 · ⑥) name the gear row's slot; IdleStoreRow's slot (-1 the first as before, -2 none)");
        Check(pshare.Contains("if (cur.Slot >= 0) UnusedStepDone(server, player, cur);")
            && sort.Contains("f.UnusedWaiting = UnusedWaitBoard.Shared.Waiting(b.Id, now);")
            && mv.Contains("new PlanStep(\"store\", mv.Item, 1, mv.To, slot: mv.Slot)") && mv.Contains("if (!AITestSwitches.ChestSortActive || server == null) return none;"),
            "X7a wiring: a gear step done → its ledger; the place check reads the waiting count; the step 'store <item> 1 chest:x,y slot=<n>'; off → none");
        Check(AIUnusedAsk.Event(new AIUnusedAsk.Result { }) == null && !System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md")).Contains("다음 빌드") && BagTidyTests.Src("Core/AIUnusedAsk.cs").Contains("\" 받음(옮김 기다림)\""),
            "X7a: the answer's event says '받음(옮김 기다림)' and brief.md has no '다음 빌드'");
    }
}
