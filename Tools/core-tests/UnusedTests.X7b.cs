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
        try { X7bCore(); X7bNext(); X7bTrip(); X7bEnds(); X7bWiring(); }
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
        var ev = j.Look(new[] { other, c7 }, null, true, null, 10);
        Check(j.Get(c7.Key)?.Value == Judge.Unused && j.Get(c2.Key) == null && ev.Count == 0, "X7b-2 5-3: a chest mark follows its piece to another slot of the same chest (the three the same), not to another chest");
        ev = j.Look(new[] { other, c2b }, null, true, null, 11);
        Check(j.Count == 0 && ev.Count == 1 && ev[0].Contains("상자 칸 7 표시 지움"), $"X7b-2 5-3: found in no slot of its chest — the mark goes, one event ({string.Join(" | ", ev)})");
        // the marks to take out: the ledger's chest 안씀 only
        j = new GearJudged(); j.Answer(c2, Judge.Unused, 40, "Grok", 0); j.Answer(c7, Judge.Use, 40, "Grok", 0); j.Answer(Bag("CopperPickaxe", 3, 50), Judge.Unused, 40, "Grok", 0);
        var cm = AIUnusedMove.ChestMarks(j);
        Check(cm.Count == 1 && cm[0].Chest == K(-5, -1) && cm[0].Slot == 2 && cm[0].Item == "CopperPickaxe" && cm[0].Variation == 0 && cm[0].Dur == 12 && cm[0].Key == c2.Key,
            "X7b-1 the chest marks: a chest 안씀 record parsed (chest, slot, item, variation, the shown durability); 씀 and bag marks not");
        // MoveToBag: the chest record goes, the bag slot is 안씀 on its way, not asked again; no such chest record → nothing
        var at15 = Bag("CopperPickaxe", 15, 12);
        bool had = j.MoveToBag(c2.Key, at15.Key, 12, 50); var e = j.Get(at15.Key);
        Check(had && j.Get(c2.Key) == null && e != null && e.Value == Judge.Unused && e.By == AIUnusedMove.MovingBy && e.Dur == 12 && e.Kind == "MiningPick" && e.Best == 40 && !j.Due(at15, 99, 9999)
            && AIUnusedMove.Moving(j, "Grok") == at15.Key && AIUnusedMove.Moving(j, "Gemini") == null && !j.MoveToBag(c2.Key, at15.Key, 12, 50),
            "X7b the mark goes from the chest slot to the bag slot it came into (its kind and best kept), not asked again");
        Check(j.MoveToBag(c7.Key, null, 0, 50) && j.Get(c7.Key) == null, "X7b the arrival slot not known → the chest record only goes");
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
        Trip.UnusedTakeConfirmed(new UnusedTripScene.World(), default, K(-5, -1), UnusedTripScene.ObjectID.CopperSword, to);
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
        Trip.UnusedTakeConfirmed(w, default, K(4, 1), cs, 11);
        Trip.UnusedTakeConfirmed(w, default, K(-5, -1), UnusedTripScene.ObjectID.TinSword, 11);
        bool notMine = j.Count == 1 && j.Get(chestKey) != null;
        Trip.UnusedTakeConfirmed(w, default, K(-5, -1), cs, 15); Trip.UnusedTakeEnded(true, "");
        string k15 = GearJudged.BagKey("Grok", 15, "CopperSword", 0);
        Check(notMine && j.Count == 1 && j.Get(k15)?.By == AIUnusedMove.MovingBy && j.Get(k15).Value == Judge.Unused, "T16 the same sword at 11, the piece into 15 → the mark on 15 only (another chest's or item's take is not it)");
        // on its way: a deposit of that slot into [안 씀], no other take
        var c = P("TinSword", "MeleeWeapon", 40, GearAt.Chest, "", 6, 30, 100, K(-5, -1), -5, -1); j.Answer(c, Judge.Unused, 60, "Grok", 0);
        d = Trip.Look();
        Check(d.Action == "deposit" && d.Item == "CopperSword" && d.DepositCount == 1 && d.DepositWhere == "chest:5,3" && d.DepositSlot == 15, "T16 a piece on its way goes first (its very slot, into [안 씀]); nothing new is taken out: " + d.Line);
        Trip.Idle.DepositRunning = true;
        Check(Trip.Look().Action == "wait", "X7b its deposit running → nothing else");
        // a set ended the idle work while it walked: the confirmed put still ends the record
        Trip.Idle.Stop("답: set");
        Trip.UnusedMovedIn(w, K(-5, -1), cs, 15, 0); Trip.UnusedMovedIn(w, K(5, 3), cs, 11, 0);
        bool kept = j.Get(k15) != null && Trip.Events.Count == 0;
        Trip.UnusedMovedIn(w, K(5, 3), cs, 15, 0);
        Check(kept && j.Get(k15) == null && Trip.Events.Count == 1 && Trip.Events[0] == "gear: CopperSword 가방 칸 15 → [안 씀] 5,3 넣음",
            "T16 a set came on the way: the put into [안 씀] ends the record with one event (another chest or another slot does not): " + string.Join(" | ", Trip.Events));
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
        Check(inv.Contains("AIShare.NoteStored(world, move.chest, move.beforeFrom.objectID, moved, move.from, move.beforeFrom.variation);") && inv.Contains("moved, move.salvageTake, move.to);")
            && share.Contains("AIPlanner.UnusedMovedIn(world, key, item, fromSlot, variation);") && share.Contains("AIPlanner.UnusedTakeConfirmed(M.Server, M.Player, key, item, toSlot);")
            && share.Contains("if (AITestSwitches.ChestSortActive && M.Server != null) AIPlanner.UnusedTakenOut("),
            "X7b wiring: a confirmed put names the bag slot it left, a confirmed take the slot it came into; a take out of [안 씀] is 씀(꺼내 씀)");
        Check(cs.Contains("AIPlanner.UnusedIdleFacts(server, player, o, f);") && cs.Contains("out ChestBlock block, d.DepositSlot);") && cs.Contains("AIPlanner.UnusedTakeRow(server, player, o, d.Unused,") && cs.Contains("AIPlanner.UnusedTakeApplied(d.Unused, c.key ?? \"\");")
            && cs.Contains("AIPlanner.UnusedTakeEnded(s.Status == SkillStatus.Done, s.Reason)") && sort.Contains("AIPlanner.UnusedTripClear();") && sort.Contains("_unusedRoomSaid.Clear();"),
            "X7b wiring: the idle work's facts, row, start and end; the world left clears the takes and what was said of the waits for room");
    }
}
