// The main base's chest gear marked 안씀, moved into [안 씀] one piece at a time: AIUnusedMove.NextTake · UnusedSkips · Moving · TakeSlot · ChestMarks,
// GearJudged.Look's chest marks and MoveToBag — by value; the whole AIPlanner.UnusedCarry.cs on game stand-ins (UnusedTripScene); the rest of the
// wiring by its calls.
using System;
using System.Collections.Generic;
using System.Linq;
using Trip = UnusedTripScene.AIPlanner;

public static partial class UnusedTests
{
    public static void RunX7b()
    {
        bool was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try { X7bCore(); X7bNext(); X7bTrip(); X7bSorted(); X7bSalvage(); X7bEnds(); X7bWiring(); }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static GearMark Mark(int x, int y, int slot, string item, int dur) => new GearMark { Key = GearJudged.ChestKey(K(x, y), slot, item, 0), Chest = K(x, y), Slot = slot, Item = item, Variation = 0, Dur = dur };

    static void X7bCore()
    {
        // ---- TakeSlot: that very slot when the three are there, else the same chest's slot of the three, else none
        var chest = new List<(int slot, string item, int variation, int amount)> { (2, "CopperPickaxe", 0, 12), (3, "CopperPickaxe", 0, 80), (4, "CopperPickaxe", 0, 100), (5, "CopperPickaxe", 0, 100) };
        var moved = new List<(int slot, string item, int variation, int amount)> { (2, "CopperPickaxe", 0, 100), (3, "CopperPickaxe", 0, 80), (7, "CopperPickaxe", 0, 12) };
        Check(AIUnusedMove.TakeSlot(chest, 2, "CopperPickaxe", 0, 12) == 2 && AIUnusedMove.TakeSlot(chest, 5, "CopperPickaxe", 0, 100) == 5 && AIUnusedMove.TakeSlot(moved, 2, "CopperPickaxe", 0, 12) == 7
            && AIUnusedMove.TakeSlot(moved, 2, "CopperPickaxe", 0, 50) == -1 && AIUnusedMove.TakeSlot(chest, 2, "CopperPickaxe", 1, 12) == -1,
            "X7b-2 the take: slot 2 (12%) itself; a 100% marked at 5 takes 5 (not 4); the slot changed → the chest's 12% at 7; none of the three (50%, another variation) → -1 (the mark goes)");
        // the ledger's chest mark follows within its chest, or goes (5-3)
        var j = new GearJudged(); var c2 = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 2, 12, 100, K(-5, -1), -5, -1); j.Answer(c2, Judge.Unused, 40, "Grok", 0);
        var c7 = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 7, 12, 100, K(-5, -1), -5, -1); var c2b = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 2, 100, 100, K(-5, -1), -5, -1);
        var other = P("CopperPickaxe", "MiningPick", 40, GearAt.Chest, "", 1, 12, 100, K(4, 1), 4, 1);
        var ev = j.Look(new[] { other, c7 }, null, new[] { K(-5, -1), K(4, 1) }, 10);
        Check(j.Get(c7.Key)?.Value == Judge.Unused && j.Get(c2.Key) == null && ev.Count == 0, "X7b-2 5-3: a chest mark follows its piece to another slot of the same chest (the three the same), not to another chest");
        ev = j.Look(new[] { other, c2b }, null, new[] { K(-5, -1), K(4, 1) }, 11);
        Check(!j.All.Any(x => x.Value.Value == Judge.Unused) && ev.Count == 1 && ev[0].Contains("상자 칸 7 표시 지움"), $"X7b-2 5-3: found in no slot of its chest — the mark goes, one event ({string.Join(" | ", ev)})");
        // the marks to take out: the ledger's chest 안씀 only
        j = new GearJudged(); j.Answer(c2, Judge.Unused, 40, "Grok", 0); j.Answer(c7, Judge.Use, 40, "Grok", 0); j.Answer(Bag("CopperPickaxe", 3, 50), Judge.Unused, 40, "Grok", 0);
        var cm = AIUnusedMove.ChestMarks(j);
        Check(cm.Count == 1 && cm[0].Chest == K(-5, -1) && cm[0].Slot == 2 && cm[0].Item == "CopperPickaxe" && cm[0].Variation == 0 && cm[0].Dur == 12 && cm[0].Key == c2.Key,
            "X7b-1 the chest marks: a chest 안씀 record parsed (chest, slot, item, variation, the shown durability); 씀 and bag marks not");
        // MoveToBag: the chest record goes, the bag slot is 안씀 on its way, not asked again; no such chest record → nothing
        var at15 = Bag("CopperPickaxe", 15, 12);
        bool had = j.MoveToBag(c2.Key, at15.Key, 12); var e = j.Get(at15.Key);
        Check(had && j.Get(c2.Key) == null && e != null && e.Value == Judge.Unused && e.By == AIUnusedMove.MovingBy && e.Dur == 12 && e.Kind == "MiningPick" && e.Best == 40 && !j.Due(at15, 99, 9999)
            && AIUnusedMove.Moving(j, "Grok") == at15.Key && AIUnusedMove.Moving(j, "Gemini") == null && !j.MoveToBag(c2.Key, at15.Key, 12),
            "X7b the mark goes from the chest slot to the bag slot it came into (its kind and best kept), not asked again");
        Check(j.MoveToBag(c7.Key, null, 0) && j.Get(c7.Key) == null, "X7b the arrival slot not known → the chest record only goes");
        // 3-4: taken out of [안 씀] on purpose → 씀(꺼내 씀), never asked again (X4's rule; the game marks it at the confirmed take)
        j = new GearJudged(); var takenOut = Bag("WoodPantsArmor", 4, 90); j.TakenOut(takenOut, 10, 0);
        Check(j.Get(takenOut.Key)?.Value == Judge.UseTaken && !j.Due(takenOut, 99, 5000), "X7b 3-4 · scene 6: a piece taken out of [안 씀] is 씀(꺼내 씀) — not asked again even when the best rises");
    }

    static void X7bNext()
    {
        var none = new HashSet<string>();
        var (rows, t) = Base();
        var marks = new List<GearMark> { Mark(5, 0, 1, "TinSword", 10), Mark(-3, 0, 4, "TinSword", 20), Mark(-3, 0, 2, "CopperSword", 30), Mark(3, 1, 0, "CopperSword", 40), Mark(5, 3, 0, "TinSword", 50) };
        string Next(HashSet<string> chests, HashSet<string> pairs, List<SortChest> r = null) { var k = AIUnusedMove.NextTake(marks, r ?? rows, t, chests, pairs, 0, 0); return k == null ? "" : k.Chest + "#" + k.Slot; }
        string near = Next(none, none), noChest = Next(new HashSet<string> { K(-3, 0) }, none), noPair = Next(none, new HashSet<string> { K(-3, 0) + "|CopperSword" });
        Check(near == K(-3, 0) + "#2" && noChest == K(3, 1) + "#0" && noPair == K(-3, 0) + "#4",
            $"T16 NextTake: the nearest chest, then the lower slot ({near}); a chest left alone → the next one ({noChest}); an item left alone there → its other mark ({noPair})");
        var tie = new List<GearMark> { Mark(-3, 0, 0, "TinSword", 10), Mark(0, 3, 0, "TinSword", 10) }; var tr = rows.ConvertAll(c => c); tr.Add(C(0, 3));
        var tk = AIUnusedMove.NextTake(tie, tr, t, none, none, 0, 0);
        Check(tk.Chest == (string.CompareOrdinal(K(-3, 0), K(0, 3)) < 0 ? K(-3, 0) : K(0, 3)), "T16 NextTake: two chests as near → the chest key's order");
        var only = new List<GearMark> { Mark(5, 3, 0, "TinSword", 50) };
        rows.Find(c => c.X == -3).Opened = false;
        string unseen = Next(none, none); bool inUnused = AIUnusedMove.NextTake(only, rows, t, none, none, 0, 0) == null;
        rows.Find(c => c.X == 5 && c.Y == 3).Free = 0;
        Check(unseen == K(3, 1) + "#0" && inUnused && Next(none, none) == "", "T16 NextTake: a chest not seen and a piece already in [안 씀] are passed over; no [안 씀] room → none");
        // what a take leaves alone: another's plan where / goal where, its take under way, its open chest; a share tied to a chest → that pair
        var b = ChestSortTests.Base18();
        var sf = new UnusedSkipFacts { Rows = b, OtherWheres = new List<string> { "chest:2,-2", "base", "chest:4,1" }, Busy = new List<string> { "chest:InventoryChest@5,0" }, OpenByOthers = new List<(int, int)> { (3, 1) }, Shares = new List<(string, string)> { ("chest:InventoryChest@-2,0", "CopperSword") } };
        var c2 = new HashSet<string>(); var p2 = new HashSet<string>(); var why = new List<string>();
        AIUnusedMove.UnusedSkips(sf, c2, p2, why);
        Check(c2.Count == 4 && c2.Contains(K(2, -2)) && c2.Contains(K(4, 1)) && c2.Contains(K(5, 0)) && c2.Contains(K(3, 1)) && p2.Count == 1 && p2.Contains(K(-2, 0) + "|CopperSword") && why.Count == 5,
            "X7b left alone: another's plan where / goal where, its take under way, its open chest ('base' names no chest), a share's item in its chest");
    }

    static UnusedTripScene.ContainedObjectsBuffer Sword(int amount) => new UnusedTripScene.ContainedObjectsBuffer { objectID = UnusedTripScene.ObjectID.CopperSword, amount = amount };
    // a fresh world with one CopperSword (40) marked at slot 2 of [장비] -5,-1
    static GearJudged TripBase(out string chestKey)
    {
        var (rows, t) = Base();
        var j = Trip.Reset(rows, t);
        var p = P("CopperSword", "MeleeWeapon", 40, GearAt.Chest, "", 2, 40, 100, K(-5, -1), -5, -1);
        j.Answer(p, Judge.Unused, 60, "Grok", 0); chestKey = p.Key;
        return j;
    }
    // … taken out into bag slot `to`
    static GearJudged TripTaken(int to)
    {
        var j = TripBase(out _);
        Trip.StartTake(Trip.Look().Unused);
        UnusedTripScene.AIInventory.Bag[to] = Sword(40);
        Trip.UnusedTakeConfirmed(new UnusedTripScene.World(), default, K(-5, -1), UnusedTripScene.ObjectID.CopperSword, 2, to, 0, false);
        Trip.UnusedTakeEnded(true, "");
        UnusedTripScene.AIBody.Current = null;
        return j;
    }

    static void X7bTrip()
    {
        var w = new UnusedTripScene.World(); const UnusedTripScene.ObjectID cs = UnusedTripScene.ObjectID.CopperSword;
        // the take of that very slot; my own sword of the same durability at 11 is left as it is
        var j = TripBase(out string chestKey);
        var d = Trip.Look();
        Check(d.Action == "unused" && d.Unused.Item == "CopperSword" && d.Unused.From == "chest:-5,-1" && d.Unused.Slot == 2 && d.Unused.Dur == 40 && d.Unused.GearKey == chestKey, "X7b the idle look takes the marked piece out of its chest slot: " + d.Line);
        UnusedTripScene.AIInventory.Bag[11] = Sword(40);
        Trip.StartTake(d.Unused);
        UnusedTripScene.AIInventory.Bag[15] = Sword(40);
        Trip.UnusedTakeConfirmed(w, default, K(4, 1), cs, 2, 11, 0, false);
        Trip.UnusedTakeConfirmed(w, default, K(-5, -1), UnusedTripScene.ObjectID.TinSword, 2, 11, 0, false);
        bool notMine = j.Count == 1 && j.Get(chestKey) != null;
        Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 2, 15, 0, false); Trip.UnusedTakeEnded(true, "");
        string k15 = GearJudged.BagKey("Grok", 15, "CopperSword", 0);
        Check(notMine && j.Count == 1 && j.Get(k15)?.By == AIUnusedMove.MovingBy && j.Get(k15).Value == Judge.Unused, "T16 the same sword at 11, the piece into 15 → the mark on 15 only (another chest's or item's take is not it)");
        // on its way: a deposit of that slot into [안 씀], no other take
        var c = P("TinSword", "MeleeWeapon", 40, GearAt.Chest, "", 6, 30, 100, K(-5, -1), -5, -1); j.Answer(c, Judge.Unused, 60, "Grok", 0);
        d = Trip.Look();
        Check(d.Action == "deposit" && d.Item == "CopperSword" && d.DepositCount == 1 && d.DepositWhere == "chest:5,3" && d.DepositSlot == 15, "T16 a piece on its way goes first (its very slot, into [안 씀]); nothing new is taken out: " + d.Line);
        Trip.Idle.DepositRunning = true;
        Check(Trip.Look().Action == "wait", "X7b its deposit running → nothing else");
        // a set ended the idle work while it walked: the confirmed put still takes the record into the chest
        Trip.Idle.Stop("답: set");
        string Boxed(int x, int y, int slot) => GearJudged.ChestKey(K(x, y), slot, "CopperSword", 0);
        int n15 = j.Get(k15).N;
        Trip.UnusedMovedIn(w, K(5, 3), cs, 11, 0, 4);
        bool kept = j.Get(k15) != null && Trip.Events.Count == 0;
        Trip.UnusedMovedIn(w, K(5, 3), cs, 15, 0, 3);
        var put = j.Get(Boxed(5, 3, 3));
        Check(kept && j.Get(k15) == null && put != null && put.N == n15 && put.Value == Judge.Unused && put.By == "" && Trip.Events.Count == 1 && Trip.Events[0] == "gear: CopperSword 가방 칸 15 → [안 씀] 5,3 넣음",
            "T16 a set came on the way: the put into [안 씀] takes the record there with one event (another slot's put does not): " + string.Join(" | ", Trip.Events));
        // … and in [안 씀] it is no more a piece to take out: with every chest full only the marks elsewhere wait
        // (nor is a record left of a chest that is no more at the base)
        j.Forget(c.Key); j.Answer(P("TinSword", "MeleeWeapon", 40, GearAt.Chest, "", 1, 30, 100, K(99, 99), 99, 99), Judge.Unused, 60, "Grok", 0); foreach (var r in UnusedTripScene.AIShare.Rows) { r.Free = 0; if (r.Empty) r.Items["Wood"] = 1; }
        Trip.Idle.Start("plan stopped", 0f);
        Check(Trip.Look().Action == "wait" && Trip.Events.Count == 1, "X7b a piece in [안 씀] and a record of a chest no more there are not counted as waiting for room");
        // taken out of [안 씀]: on purpose → 씀(꺼내 씀); for a salvage → 안씀 still, not on its way; put back it is the same record
        UnusedTripScene.AIBody.Current = null; UnusedTripScene.AIInventory.Bag[20] = Sword(40); UnusedTripScene.AIInventory.Bag[21] = Sword(40);
        string k20 = GearJudged.BagKey("Grok", 20, "CopperSword", 0), k21 = GearJudged.BagKey("Grok", 21, "CopperSword", 0);
        Trip.UnusedTakeConfirmed(w, default, K(5, 3), cs, 3, 20, 0, true);
        bool salvage = j.Get(Boxed(5, 3, 3)) == null && j.Get(k20)?.N == n15 && j.Get(k20).Value == Judge.Unused && AIUnusedMove.Moving(j, "Grok") == null;
        Trip.UnusedMovedIn(w, K(5, 3), cs, 20, 0, 3); Trip.UnusedTakeConfirmed(w, default, K(5, 3), cs, 3, 21, 0, false);
        bool purpose = j.Get(k21)?.N == n15 && j.Get(k21).Value == Judge.UseTaken;
        Trip.UnusedTakeConfirmed(w, default, K(5, 3), cs, 6, 20, 0, false);
        Check(salvage && purpose && j.Get(k20)?.Value == Judge.UseTaken && Trip.Events.Count == 1 && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "X7b out of [안 씀]: for a salvage the 안씀 stays and it is not on its way; on purpose it is 씀(꺼내 씀), with or without a record there");
        // a 안씀 piece in an ordinary chest taken on purpose → 씀(꺼내 씀): the next store does not take it to [안 씀]
        j = TripBase(out string marked); int nm = j.Get(marked).N; UnusedTripScene.AIInventory.Bag[20] = Sword(40);
        Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 2, 20, 0, false);
        Check(j.Count == 1 && j.Get(k20)?.N == nm && j.Get(k20).Value == Judge.UseTaken && Trip.Events.Count == 0, "X7b a 안씀 piece taken on purpose out of an ordinary chest is 씀(꺼내 씀), not a move to [안 씀]");
        // on its way but put into another chest: the record goes there, no [안 씀] event; a 나눔 piece is 씀(나눔) in its chest; the chest slot not known → it only goes
        j = TripTaken(15); Trip.UnusedMovedIn(w, K(-5, -1), cs, 15, 0, 7); var away = j.Get(Boxed(-5, -1, 7));
        bool elsewhere = j.Get(k15) == null && away?.Value == Judge.Unused && away.By == "" && Trip.Events.Count == 0;
        j.Answer(Bag("CopperSword", 8, 40), Judge.Share, 60, "Grok", 0); Trip.UnusedMovedIn(w, K(-5, -1), cs, 8, 0, 9);
        bool shared = j.Get(Boxed(-5, -1, 9))?.Value == Judge.UseShared;
        j.Answer(Bag("CopperSword", 8, 40), Judge.Use, 60, "Grok", 0); Trip.UnusedMovedIn(w, K(-5, -1), cs, 8, 0, -1);
        Check(elsewhere && shared && j.Count == 2 && Trip.Events.Count == 0, "X7b a put into another chest takes the record there with no [안 씀] event; 나눔 becomes 씀(나눔); the chest slot not known → the record goes");
        // [안 씀] full → an empty spare becomes [안 씀]; no spare → no deposit, one 'no room' event
        j = TripTaken(15);
        UnusedTripScene.AIShare.Rows.Find(x => x.X == 5 && x.Y == 3).Free = 0;
        d = Trip.Look(); string to = d.DepositWhere;
        var spare = UnusedTripScene.AIShare.Rows.Find(x => AIUnusedMove.Where(x) == to);
        Check(d.Action == "deposit" && spare != null && spare.Empty && to != "chest:5,3" && UnusedTripScene.AIShare.Roles.IsUnused(spare.Key), "T16 [안 씀] full on the way → an empty spare becomes [안 씀]: " + to);
        j = TripTaken(15);
        foreach (var r in UnusedTripScene.AIShare.Rows) { r.Free = 0; if (r.Empty) r.Items["Wood"] = 1; }
        var d1 = Trip.Look(); int said = Trip.Events.Count; var d2 = Trip.Look();
        Check(d1.Action == "wait" && d2.Action == "wait" && said == 1 && Trip.Events.Count == 1 && Trip.Events[0].Contains("안 쓰는 장비 1개는 [안 씀] 상자에 빈칸이 없어 지금 가방에 그대로 있음") && AIUnusedMove.Moving(j, "Grok") != null,
            "X7b no [안 씀] room and no spare → it waits in the bag, told once: " + string.Join(" | ", Trip.Events));
        // another member with nothing on its way looks: this one's wait stays and is not told again; room → only this one's own look takes it out
        UnusedTripScene.AIAgent.Cur = new UnusedTripScene.AIAgent.Member { Name = "Claude" };
        Trip.Look();
        UnusedTripScene.AIAgent.Cur = new UnusedTripScene.AIAgent.Member { Name = "Grok" };
        Trip.Look(); int told = Trip.Events.Count;
        UnusedTripScene.AIShare.Rows.Find(x => x.X == 5 && x.Y == 3).Free = 1;
        var d3 = Trip.Look();
        Check(told == 1 && d3.Action == "deposit",
            $"a piece on its way waits under its member's name (told {told} time(s) after another member's look); room again → it is put in");
        // the bag mark's own rules on the way
        j = TripTaken(15); UnusedTripScene.AIUnusedGearFacts.Planned.Add(15);
        bool planned = Trip.Look().Action == "wait" && AIUnusedMove.Moving(j, "Grok") != null;
        j = TripTaken(15); UnusedTripScene.AIUnusedGearFacts.Guarded.Add(15);
        bool guarded = Trip.Look().Action == "wait" && j.Count == 0 && Trip.Events.Count == 1 && Trip.Events[0].Contains("하나뿐인 도구라 옮기지 않음");
        Check(planned && guarded && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "X7b on the way: a plan uses it → it waits; in the hand → the mark goes with its event");
        // the arrival slot not read / outside the main bag
        j = TripTaken(60); Check(j.Count == 0, "X7b arrived outside the main bag → the mark goes, a plain piece");
    }

    // slots changed since the last look: the match right before the send puts the records where the confirmation names them
    static void X7bSorted()
    {
        var w = new UnusedTripScene.World(); const UnusedTripScene.ObjectID cs = UnusedTripScene.ObjectID.CopperSword;
        var gear = new UnusedTripScene.Entity { Key = K(-5, -1) }; var bag = UnusedTripScene.AIInventory.Bag; var boxes = UnusedTripScene.AIInventory.Boxes;
        string InBag(int slot) => GearJudged.BagKey("Grok", slot, "CopperSword", 0);
        string InBox(int slot) => GearJudged.ChestKey(K(-5, -1), slot, "CopperSword", 0);
        // the bag sorted: 90 at 3 and 30 at 4 changed places, then the 90 is put into the chest
        var j = TripBase(out string marked); j.Forget(marked); boxes[gear.Key] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer>();
        j.Answer(Bag("CopperSword", 3, 90), Judge.Use, 60, "Grok", 0); j.Answer(Bag("CopperSword", 4, 30), Judge.Unused, 60, "Grok", 0);
        int n90 = j.Get(InBag(3)).N, n30 = j.Get(InBag(4)).N;
        bag[3] = Sword(30); bag[4] = Sword(90);
        Trip.UnusedMatch(w, default, gear); bag.Remove(4); Trip.UnusedMovedIn(w, K(-5, -1), cs, 4, 0, 6);
        Check(j.Count == 2 && j.Get(InBox(6))?.N == n90 && j.Get(InBox(6)).Value == Judge.Use && j.Get(InBag(3))?.N == n30 && j.Get(InBag(3)).Value == Judge.Unused && Trip.Events.Count == 0,
            "X7b a put after a bag sort with no look: the put piece's own record goes into the chest, the other's stays with it");
        // the chest sorted: the marked sword from 2 to 7, another at 2; taken on purpose from 7
        j = TripBase(out marked); int nm = j.Get(marked).N;
        boxes[gear.Key] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(70), [7] = Sword(40) };
        Trip.UnusedMatch(w, default, gear); bag[20] = Sword(40); Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 7, 20, 0, false);
        Check(j.Get(InBag(20))?.N == nm && j.Get(InBag(20)).Value == Judge.UseTaken && j.Get(InBox(2))?.Value == Judge.Asked && j.Count == 2, "X7b a take after a chest sort: the taken piece's own record comes along");
        // … and the idle work's own take, sorted after it was picked: still on its way to [안 씀]
        j = TripBase(out marked); nm = j.Get(marked).N; Trip.StartTake(Trip.Look().Unused);
        boxes[gear.Key] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(70), [7] = Sword(40) };
        Trip.UnusedMatch(w, default, gear); bag[20] = Sword(40); Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 7, 20, 0, false); Trip.UnusedTakeEnded(true, "");
        Check(j.Get(InBag(20))?.N == nm && AIUnusedMove.Moving(j, "Grok") == InBag(20) && j.Get(InBox(2))?.Value == Judge.Asked, "X7b the idle take of a marked piece sorted to another slot: its mark comes along, on its way");
        // a [안 씀] piece with no record (a ledger of before) taken for a salvage is 안씀 in the bag: the next store puts it back
        j = TripBase(out marked); j.Forget(marked); var unused = new UnusedTripScene.Entity { Key = K(5, 3) };
        boxes[unused.Key] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [0] = Sword(40) };
        Trip.UnusedMatch(w, default, unused); bag[20] = Sword(40); Trip.UnusedTakeConfirmed(w, default, K(5, 3), cs, 0, 20, 0, true);
        Check(j.Count == 1 && j.Get(InBag(20))?.Value == Judge.Unused && AIUnusedMove.Moving(j, "Grok") == null, "X7b a [안 씀] piece the ledger did not know, taken for a salvage: 안씀 in the bag");
        // the bag emptied into a grave: the records end at the match, the same piece got back is new
        j = TripBase(out marked); j.Answer(Bag("CopperSword", 3, 90), Judge.Use, 60, "Grok", 0); int nb = j.Get(InBag(3)).N;
        Trip.UnusedMatch(w, default); bool ended = j.Get(InBag(3)) == null && j.Get(marked) != null; bag[3] = Sword(90); Trip.UnusedMatch(w, default);
        Check(ended && j.Get(InBag(3))?.Value == Judge.Asked && j.Get(InBag(3)).N != nb && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "X7b the gear lost to a grave ends its records (the chest's stay); got back it is a new piece");
        // a worn one of the item picked up, then the bag sorted, the new one into the old one's slot: matched before the sort, each keeps its own record
        j = TripBase(out marked); j.Answer(Bag("CopperSword", 3, 90), Judge.Use, 60, "Grok", 0); nb = j.Get(InBag(3)).N;
        bag[3] = Sword(90); bag[5] = Sword(30); Trip.UnusedMatch(w, default); int nn = j.Get(InBag(5)).N;
        bag[3] = Sword(30); bag[5] = Sword(90); Trip.UnusedMatch(w, default);
        Check(j.Get(InBag(5))?.N == nb && j.Get(InBag(5)).Value == Judge.Use && j.Get(InBag(3))?.N == nn && j.Get(InBag(3)).Value == Judge.Asked, "X7b matched before a sort: a newly got worn piece does not take the old one's record");
        // a chest [안 씀] no more (lifted by the host, given a role, gone from the base): what lies in it stays — its marks go with no event, nothing is taken out
        foreach (var way in new[] { "안씀 풀기", "뺌 풀기", "정함", "gone" })
        {
            j = TripBase(out marked); j.Forget(marked); string box = K(5, 3), m0 = GearJudged.ChestKey(box, 0, "CopperSword", 0), m1 = GearJudged.ChestKey(box, 1, "CopperSword", 0);
            boxes[box] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [0] = Sword(40), [1] = Sword(50) };
            Trip.UnusedMatch(w, default, unused); bool marks = j.Get(m0)?.Value == Judge.Unused && j.Get(m1)?.Value == Judge.Unused;
            j.Get(m1).Value = Judge.UseTaken;   // not a mark: it stays
            var rows = UnusedTripScene.AIShare.Rows; var t = UnusedTripScene.AIShare.Roles; var was = t.UnusedKeys();
            Trip.UnusedLifted(was, t); bool kept = j.Count == 2;   // still [안 씀]: nothing goes
            t = way == "안씀 풀기" ? AIChestRoles.SetUnused(t, rows, box, false, 1) : way == "뺌 풀기" ? AIChestRoles.SetKeep(t, rows, box, false, 1) : way == "정함" ? AIChestRoles.HostSet(t, box, ChestGroup.Gear, 1)
                : AIChestSort.OnRemoved(t, rows, box, 1) ?? t;
            UnusedTripScene.AIShare.Roles = t; Trip.UnusedLifted(was, t); bool lifted = !t.IsUnused(box) && j.Get(m0) == null && j.Get(m1)?.Value == Judge.UseTaken;
            Trip.UnusedMatch(w, default, unused);
            Check(marks && kept && lifted && j.Get(m0)?.Value == Judge.Asked && AIUnusedMove.ChestMarks(j).Count == 0 && Trip.Events.Count == 0, $"X7b a chest [안 씀] no more ({way}): its 안씀 marks go with no event, its pieces stay and are new at the next look");
        }
        Trip.UnusedTripClear();
    }

    // what a batch salvage may take out of a chest: from [안 씀] all but what the deep thought keeps, from another chest only a piece recorded 안씀
    static void X7bSalvage()
    {
        JudgedEntry E(Judge v, string src = "") => new JudgedEntry { Value = v, Src = src };
        bool other = GearJudged.SalvageOk(E(Judge.Unused), false) && GearJudged.SalvageOk(E(Judge.Unused, GearJudged.Deep), false) && !GearJudged.SalvageOk(null, false) && !GearJudged.SalvageOk(E(Judge.Use, GearJudged.Deep), false);
        foreach (Judge v in Enum.GetValues(typeof(Judge))) if (v != Judge.Unused && GearJudged.SalvageOk(E(v), false)) other = false;
        bool inUnused = GearJudged.SalvageOk(null, true) && !GearJudged.SalvageOk(E(Judge.Use, GearJudged.Deep), true) && !GearJudged.SalvageOk(E(Judge.Share, GearJudged.Deep), true) && GearJudged.SalvageOk(E(Judge.Unused, GearJudged.Deep), true);
        foreach (Judge v in Enum.GetValues(typeof(Judge))) if (!GearJudged.SalvageOk(E(v), true)) inUnused = false;
        Check(other && inUnused, "X7b salvage rule: another chest gives only a piece recorded 안씀; [안 씀] all but one the deep thought keeps");

        // one chest sorted after the pick: the marked 40 and the kept 90 of one item change slots — matched, only the slot of the 40 may be taken
        var w = new UnusedTripScene.World(); string gearChest = K(-5, -1), box = K(5, 3);
        string At(int slot) => GearJudged.ChestKey(gearChest, slot, "CopperSword", 0);
        var j = TripBase(out string marked);
        var kept = P("CopperSword", "MeleeWeapon", 40, GearAt.Chest, "", 7, 90, 100, gearChest, -5, -1); j.Answer(kept, Judge.Use, 60, "Grok", 0); j.Get(kept.Key).Src = GearJudged.Deep;
        bool before = marked == At(2) && Trip.SalvageOk(At(2), false) && !Trip.SalvageOk(At(7), false);
        UnusedTripScene.AIInventory.Boxes[gearChest] = new SortedDictionary<int, UnusedTripScene.ContainedObjectsBuffer> { [2] = Sword(90), [7] = Sword(40) };
        var read = Trip.UnusedMatch(w, default, new UnusedTripScene.Entity { Key = gearChest });
        var open = Trip.UnusedSalvageMarks(w, "", out _, out _);
        Check(before && read != null && read.ChestsRead.Contains(gearChest) && Trip.SalvageOk(At(7), false) && !Trip.SalvageOk(At(2), false) && open.Count == 1 && open.Contains(At(7)),
            "X7b salvage after a chest sort: matched, the marked piece's new slot may be taken, the kept one's may not");

        // the marks of the other chests: those of a chest in use, left out by the host or with a share deposited are not open; free again, they are
        j = TripBase(out marked); var skip = UnusedTripScene.AIShare.Skip; var rows = UnusedTripScene.AIShare.Rows; var t = UnusedTripScene.AIShare.Roles;
        var tin = P("TinSword", "MeleeWeapon", 40, GearAt.Chest, "", 1, 50, 100, K(-3, 0), -3, 0); j.Answer(tin, Judge.Unused, 60, "Grok", 0);
        var inBox = P("CopperSword", "MeleeWeapon", 40, GearAt.Chest, "", 0, 60, 100, box, 5, 3); j.Answer(inBox, Judge.Unused, 60, "Grok", 0);
        bool Open(string item, int lockedWant, string whyWant, params string[] want)
        {
            var got = Trip.UnusedSalvageMarks(w, item, out int locked, out string why);
            return locked == lockedWant && why == whyWant && got.SetEquals(want);
        }
        bool all = Open("", 0, "", marked, tin.Key), one = Open("TinSword", 0, "", tin.Key);
        skip.OtherWheres.Add("chest:-5,-1"); bool plan = Open("", 1, "-5,-1 남의 계획", tin.Key); skip.OtherWheres.Clear();
        skip.OpenByOthers.Add((-5, -1)); bool opened = Open("", 1, "-5,-1 남이 열어 둠", tin.Key); skip.OpenByOthers.Clear();
        skip.Shares.Add(("chest:-3,0", "TinSword")); bool share = Open("", 1, "-3,0 TinSword 맡긴 몫", marked); skip.Shares.Clear();
        bool freed = Open("", 0, "", marked, tin.Key);
        t = AIChestRoles.SetKeep(t, rows, gearChest, true, 1); UnusedTripScene.AIShare.Roles = t; bool left = Open("", 0, "", tin.Key);
        t = AIChestRoles.SetKeep(t, rows, gearChest, false, 2); UnusedTripScene.AIShare.Roles = t; bool back = Open("", 0, "", marked, tin.Key);
        Check(all && one && plan && opened && share && freed && left && back && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            $"X7b salvage marks: a chest in another's plan or opened by another, a deposited share, a chest left out → not taken, counted with the reason; free again → taken ({all},{one},{plan},{opened},{share},{freed},{left},{back})");

        // the host leaves a [안 씀] chest out of the sorting: a plain [뺌], its pieces no longer marked
        var was = t.UnusedKeys(); bool isUnused = t.IsUnused(box);
        t = AIChestRoles.SetKeep(t, rows, box, true, 3); UnusedTripScene.AIShare.Roles = t; Trip.UnusedLifted(was, t);
        Check(isUnused && !t.IsUnused(box) && t.Keep(box) && t.Get(box).By == "호스트" && j.Get(inBox.Key) == null && j.Get(marked)?.Value == Judge.Unused,
            "X7b [안 씀] left out by the host: [뺌], the 안씀 marks of what lies in it go, the other chests' stay");

        // another member's salvage takes the marked piece the idle work goes for: its record is that member's
        const UnusedTripScene.ObjectID cs = UnusedTripScene.ObjectID.CopperSword; string theirs = GearJudged.BagKey("Gemini", 20, "CopperSword", 0), mine = GearJudged.BagKey("Grok", 15, "CopperSword", 0);
        void TakenFirst()
        {
            var me = UnusedTripScene.AIAgent.Cur; Trip.StartTake(Trip.Look().Unused); var walk = UnusedTripScene.AIBody.Current;
            UnusedTripScene.AIAgent.Cur = new UnusedTripScene.AIAgent.Member { Name = "Gemini" }; UnusedTripScene.AIBody.Current = null;
            UnusedTripScene.AIInventory.Bag[20] = Sword(40); Trip.UnusedTakeConfirmed(w, default, gearChest, cs, 2, 20, 0, true);
            UnusedTripScene.AIAgent.Cur = me; UnusedTripScene.AIBody.Current = walk;
        }
        // … the idle work takes the kept one of the same values instead: each record stays with its own piece
        j = TripBase(out marked); int nm = j.Get(marked).N;
        kept = P("CopperSword", "MeleeWeapon", 40, GearAt.Chest, "", 7, 40, 100, gearChest, -5, -1); j.Answer(kept, Judge.Use, 60, "Grok", 0); j.Get(kept.Key).Src = GearJudged.Deep; int nk = j.Get(kept.Key).N;
        TakenFirst();
        UnusedTripScene.AIInventory.Bag[15] = Sword(40); Trip.UnusedTakeConfirmed(w, default, gearChest, cs, 7, 15, 0, false); Trip.UnusedTakeEnded(true, "");
        Check(j.Count == 2 && j.Get(theirs)?.N == nm && j.Get(theirs).Value == Judge.Unused && j.Get(mine)?.N == nk && GearJudged.DeepKept(j.Get(mine)) && !Trip.SalvageOk(mine, false) && !Trip.SalvageOk(mine, true) && AIUnusedMove.Moving(j, "Grok") == null,
            "X7b the marked piece taken first by a salvage, the kept one of the same values by the idle work: each record stays with its own piece, the kept one is not on its way to [안 씀]");
        // … there is no other: the idle work's failed take leaves the salvaged piece's record
        j = TripBase(out marked); nm = j.Get(marked).N;
        TakenFirst(); Trip.UnusedTakeEnded(false, AIUnusedMove.SlotGone + ": CopperSword 칸 2");
        Check(j.Count == 1 && j.Get(theirs)?.N == nm && j.Get(theirs).Value == Judge.Unused && Trip.Events.Count == 0 && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0,
            "X7b the idle work finds the marked piece gone with a salvage: its 안씀 record stays in that member's bag, no event");
        UnusedTripScene.AIBody.Current = null; Trip.UnusedTripClear();
    }

    static void X7bEnds()
    {
        // the piece in no slot of its chest → the mark goes, one event; another failure or no row → the mark rests; a yield counts nothing
        var j = TripBase(out string key);
        Trip.StartTake(Trip.Look().Unused); Trip.UnusedTakeEnded(false, AIUnusedMove.SlotGone + ": CopperSword 칸 2");
        Check(j.Get(key) == null && Trip.Events.Count == 1 && Trip.Events[0].StartsWith("unused: CopperSword 상자 칸 2 표시 지움"), "X7b SlotGone → the mark goes: " + string.Join(" | ", Trip.Events));
        j = TripBase(out key);
        Trip.StartTake(Trip.Look().Unused); Trip.UnusedTakeYield(); Trip.UnusedTakeEnded(false, "x");
        bool yielded = Trip.Look().Action == "unused";
        Trip.StartTake(Trip.Look().Unused); Trip.UnusedTakeEnded(false, "가는 길 없음");
        long t0 = Trip.Ms; bool rests = Trip.Look().Action == "wait" && j.Get(key) != null;
        Trip.Ms = t0 + AIUnusedMove.TakeRestMs; bool again = Trip.Look().Action == "unused"; Trip.Ms = t0;
        Check(yielded && rests && again, "X7b a take cut by a reflex is taken again at once; one that failed rests 10 minutes");
        UnusedTripScene.AIInventoryMenu.NoRow = true; Trip.UnusedTripClear();
        bool noRow = Trip.UnusedTakeRow(new UnusedTripScene.World(), default, new UnusedTripScene.AIObservation(), Trip.Look().Unused, "") == null && Trip.Look().Action == "wait";
        UnusedTripScene.AIInventoryMenu.NoRow = false; Trip.UnusedTripClear();
        Check(noRow && Trip.Look().Action == "unused", "X7b no errand row → the mark rests; T16 the world left → the failures are forgotten");
        // one member per base; the world left → the lease goes
        UnusedTripScene.AIAgent.Cur = new UnusedTripScene.AIAgent.Member { Name = "Gemini" };
        bool held = Trip.Look().Action == "wait"; Trip.UnusedTripClear();
        Check(held && Trip.Look().Action == "unused", "T16 another member takes marked gear at this base → none; the world left → the lease is empty");
        // the gates of a take
        TripBase(out _); UnusedTripScene.AIBody.BagFree = AIChestSort.MinBagFree - 1; bool bag = Trip.Look().Action == "wait";
        TripBase(out _); UnusedTripScene.AIChestSortBase.AgeMs = AIChestSort.FreshMs + 1; bool old = Trip.Look().Action == "wait";
        TripBase(out _); var o = new UnusedTripScene.AIObservation(); o.enemies.Add(new UnusedTripScene.SeenEnemy { dist = AIChestSort.EnemyNearTiles }); bool enemy = Trip.Look(o).Action == "wait";
        TripBase(out _); UnusedTripScene.AIShare.Skip.OtherWheres.Add("chest:-5,-1"); bool skip = Trip.Look().Action == "wait";
        Check(bag && old && enemy && skip && UnusedTripScene.AIPlayerSpikeMod.Errors.Count == 0, "X7b no take: the bag nearly full, the table old, an enemy near, a chest another member uses");
        Trip.UnusedTripClear();
    }

    static void X7bWiring()
    {
        string inv = BagTidyTests.Src("AIInventory.cs"), menu = BagTidyTests.Src("AIInventoryMenu.cs"), share = BagTidyTests.Src("AIShare.Deposits.cs"), cs = BagTidyTests.Src("AIBrain.CraftScript.cs"), sort = BagTidyTests.Src("AIShare.ChestSort.cs");
        Check(inv.Contains("&& (_move.errandSlot < 0 || i - inv[0].startIndex == _move.errandSlot)) sources.Add(i);") && inv.Contains("if (_move.errandSlot >= 0 && !_move.errandExactSlot && _move.mode == \"errand_take\" && !ErrandGearSlot(world)) return ErrandEnd(world, SkillStatus.Failed, $\"{AIUnusedMove.SlotGone}")
            && menu.Contains("string currentKey, int slot = -1, int variation = -1, int dur = -1)") && menu.Contains("errandSlot = slot,") && menu.Contains("errandVariation = variation, errandDur = dur,") && menu.Contains("if (frame.errandSlot >= 0) { move.errandSlot = frame.errandSlot;"),
            "X7b wiring 5-2: errandSlot — IdleTakeRow names the slot, the errand takes that slot only (else the chest's slot of the three, else it fails with SlotGone)");
        Check(inv.Contains("AIShare.NoteStored(world, move.chest, move.beforeFrom.objectID, moved, move.from, move.beforeFrom.variation, move.to);") && inv.Contains("moved, move.salvageTake, move.to, move.from, move.beforeFrom.variation);")
            && share.Contains("AIPlanner.UnusedMovedIn(world, key, item, fromSlot, variation, AIInventory.ChestLocalSlot(world, chest, chestSlot));") && share.Contains("AIPlanner.UnusedTakeConfirmed(M.Server, M.Player, key, item, AIInventory.ChestLocalSlot(world, chest, chestSlot), toSlot, variation, skipUnusedMark);")
            && share.IndexOf("AIPlanner.UnusedLeft(item, variation, fromSlot);", StringComparison.Ordinal) is int left && left > 0 && left < share.IndexOf("if (Registry.OwedCount(me, item.ToString()) <= 0) return;", left, StringComparison.Ordinal),
            "X7b wiring: a confirmed put and a confirmed take name both slots; a confirmed give or drop ends the record before the owed check");
        string salvage = BagTidyTests.Src("AIMaintenance.Salvage.cs"), maint = BagTidyTests.Src("AIMaintenance.cs"), vitals = BagTidyTests.Src("AICombat.cs");
        bool Matched(string src, string match, string send) { int at = src.IndexOf(send, StringComparison.Ordinal), m = at < 0 ? -1 : src.LastIndexOf(match, at, StringComparison.Ordinal); return m >= 0 && at - m < 400; }
        Check(Matched(inv, "MatchGear(world, player);", "Create.Swap(_move.fromEntity") && Matched(inv, "MatchGear(world, player);", "Create.MoveAmount(_move.fromEntity") && Matched(inv, "MatchGear(world, player);", "Create.DropItem(player, _move.from")
            && Matched(inv, "MatchGear(world, player);", "AIInventoryBulk.Queue(world, player, _move)")
            && Matched(salvage, "AIPlanner.UnusedMatch(world, player);", "Create.MoveAmount(player, request.SourceSlot, request.Station") && Matched(maint, "AIPlanner.UnusedMatch(world, player);", "AICraft.QueueCraftAction(world, player, data")
            && Matched(vitals, "AIPlanner.UnusedMatch(server, player);", "AIPlanner.OnBackUp(server, player);"),
            "X7b wiring: the records are matched right before every request whose confirmation names a slot (chest put / take, drop, give, salvage put, repair), before a sort and after a stand-up");
        Check(sort.Contains("SaveRoles(); AIPlanner.UnusedLifted(was, r.Table); }") && sort.Contains("AIPlanner.UnusedLifted(was, t);"), "X7b wiring: every change of the roles (the table's sync, the host's command) lets go of the marks in a chest [안 씀] no more");
        Check(cs.Contains("AIPlanner.UnusedIdleFacts(server, player, o, f);") && cs.Contains("out ChestBlock block, d.DepositSlot);") && cs.Contains("AIPlanner.UnusedTakeRow(server, player, o, d.Unused,") && cs.Contains("AIPlanner.UnusedTakeApplied(d.Unused, c.key ?? \"\");")
            && cs.Contains("AIPlanner.UnusedTakeEnded(s.Status == SkillStatus.Done, s.Reason)") && sort.Contains("AIPlanner.UnusedTripClear();") && sort.Contains("_unusedRoomSaid.Clear();"),
            "X7b wiring: the idle work's facts, row, start and end; the world left clears the takes and what was said of the waits for room");
    }
}
