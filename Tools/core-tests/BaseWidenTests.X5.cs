// BASEWIDENSTORE (X5): 기지 넓히기 1차 X5 (plan-6 3.9 · 3.10 · HEAD 덧붙임 상자분류 맞물림 · 4.2 X5; Core/AIBaseWidenStore.cs, AIBaseWidenStoreRun.cs,
// AIHostUse.UseWait, AIBasePlanMove.RetryAfter / HostUsingNow, AIShare.WidenChests) — where the dug blocks go (상자분류 on: its [블록] chest →
// another chest with room → one chest made when none has room; [안 씀] · [뺌] left out; off: the block chest, a new one when full, another
// chest, the bag), the store's start (leftover doors to door_store once), the host using a chest (30 min, A8), the move ladder (B: the host
// using it is no try, 60 s, 30 min then on), what T1 keeps (behind SealFlow), the build (every step), the wiring.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BaseWidenTests
{
    public static void RunX5() { X5SortOn(); X5SortOff(); X5Begin(); X5HostWait(); X5Ladder(); X5Keep(); X5Built(); X5Wired(); }

    static SortChest Row(string key, int x, int y, int free, params (string item, int n)[] items)
    {
        var c = new SortChest { Key = key, X = x, Y = y, Slots = 18, Free = free };
        foreach (var (item, n) in items) c.Items[item] = n;
        return c;
    }
    static List<StoreChestView> Views(List<SortChest> rows, ChestRoleTable t)
    {
        var order = AIBaseWiden.BlockOrder(rows, t, "WallDirtBlock", 0, 0);
        return rows.ConvertAll(r => new StoreChestView { Key = r.Key, X = r.X, Y = r.Y, Room = r.Free > 0, Block = t != null && t.Rank(r.Key, ChestGroup.Block) > 0, Order = order[(r.X, r.Y)], Dist = r.X });
    }

    static void X5SortOn()
    {
        var was = ChestRoleTable.UnusedOn; ChestRoleTable.UnusedOn = true;
        try
        {
            // [재료] 1,1 (near) · [블록] 5,1 · [광물] 3,1 (the pair of 블록) · [안 씀] 2,1 · [뺌] 4,1
            var t = new ChestRoleTable { Assigned = true };
            t.Of("chest:1,1").R[ChestGroup.Material] = 1; t.Of("chest:5,1").R[ChestGroup.Block] = 1; t.Of("chest:3,1").R[ChestGroup.Mineral] = 1;
            var u = t.Of("chest:2,1"); u.Keep = true; u.Unused = true; t.Of("chest:4,1").Keep = true;
            List<SortChest> Rows(int block, int mineral, int material) => new List<SortChest> { Row("chest:1,1", 1, 1, material, ("Fiber", 1)), Row("chest:2,1", 2, 1, 18), Row("chest:3,1", 3, 1, mineral, ("CopperOre", 1)),
                Row("chest:4,1", 4, 1, 18), Row("chest:5,1", 5, 1, block, ("WallDirtBlock", 1)) };
            (string kind, string key) Pick(List<SortChest> rows, int want = 20, bool judged = true, bool placing = false, bool canMake = true) => AIBaseWiden.StorePick(Views(rows, t), want, true, judged, placing, canMake);
            var toBlock = Pick(Rows(1, 5, 5)); var toPair = Pick(Rows(0, 5, 5)); var toOther = Pick(Rows(0, 0, 5)); var full = Pick(Rows(0, 0, 0));
            Program.Check(toBlock == (AIBaseWiden.StoreChest, "chest:5,1") && toPair == (AIBaseWiden.StoreChest, "chest:3,1") && toOther == (AIBaseWiden.StoreChest, "chest:1,1") && full.kind == AIBaseWiden.StoreMake,
                $"BASEWIDENSTORE 상자분류 켬: the [블록] chest with room → its pair → another chest with room → one made only when none has room ({toBlock.key} · {toPair.key} · {toOther.key} · {full.kind}); [안 씀] · [뺌] never, though empty");
            var held = Pick(Rows(0, 0, 0), placing: true); var noMake = Pick(Rows(0, 0, 0), canMake: false); var nothing = Pick(Rows(0, 0, 0), want: 0); var heldRoom = Pick(Rows(0, 0, 5), placing: true);
            Program.Check(held.kind == AIBaseWiden.StoreBag && noMake.kind == AIBaseWiden.StoreBag && nothing.kind == "" && heldRoom == toOther,
                "BASEWIDENSTORE another member placing a chest, or none can be made → the bag; nothing to put in → no chest; a chest with room is used either way");
            // the table not read: no order known, the nearest with room, no new chest
            var v = new List<StoreChestView> { new StoreChestView { Key = "chest:2,1", Room = true, Dist = 2 }, new StoreChestView { Key = "chest:1,1", Room = true, Dist = 1 } };
            var near = AIBaseWiden.StorePick(v, 20, true, false, false, true); v[0].Room = v[1].Room = false; var bag = AIBaseWiden.StorePick(v, 20, true, false, false, true);
            Program.Check(near == (AIBaseWiden.StoreChest, "chest:1,1") && bag.kind == AIBaseWiden.StoreBag, "BASEWIDENSTORE X13 (review-impl1 하15): 상자분류 on with the table not read — another chest with room, else the bag; no new chest");
        }
        finally { ChestRoleTable.UnusedOn = was; }
    }

    static void X5SortOff()
    {
        var v = new List<StoreChestView> { new StoreChestView { Key = "chest:1,1", Room = true, Dist = 1 }, new StoreChestView { Key = "chest:5,5", Block = true, Room = true, Dist = 5 } };
        var a = AIBaseWiden.StorePick(v, 10, false, false, false, true);
        v[1].Room = false; var b = AIBaseWiden.StorePick(v, 10, false, false, false, true);
        var c = AIBaseWiden.StorePick(v, 10, false, false, false, false);
        v[0].Room = false; var e = AIBaseWiden.StorePick(v, 10, false, false, false, false);
        var none = AIBaseWiden.StorePick(new List<StoreChestView>(), 10, false, false, false, true);
        Program.Check(a == (AIBaseWiden.StoreChest, "chest:5,5") && b.kind == AIBaseWiden.StoreMake && c == (AIBaseWiden.StoreChest, "chest:1,1") && e.kind == AIBaseWiden.StoreBag && none.kind == AIBaseWiden.StoreMake,
            "BASEWIDENSTORE 상자분류 끔 (plan-6 3.9 결정 19 · Q1): the block chest → full: a new chest made beside it → none can be made: another base chest → none: the bag; no block chest at all → made (Q1)");
    }

    static void X5Begin()
    {
        var r = new BasePlanRecord { BaseId = "base" };
        var d = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); d.Phase = AIBaseWiden.PhStore; r.Digs.Add(d);
        d.Exits0.Add(new WidenDoor { X = 0, Y = 9, Item = "WoodDoor" });
        d.LostDoors.Add(new WidenLostDoor { EX = 0, EY = 9, State = WidenLostDoor.Open, Holder = "Gemini" });
        d.PartDoors.Add(new WidenPartDoor { X = 5, Y = 0, Item = "WoodDoor", State = WidenPartDoor.Picked, Holder = "Claude" });
        int n1 = AIBaseWiden.StoreBegin(d, r, U), n2 = AIBaseWiden.StoreBegin(d, r, U + 5);
        Program.Check(n1 == 2 && n2 == 0 && r.DoorStore.Count == 2 && r.DoorStore.Exists(x => x.Member == "Gemini") && r.DoorStore.Exists(x => x.Member == "Claude") && d.PhaseSaid,
            "BASEWIDENSTORE the store's start (3.9 하1): the leftover doors go to door_store by holder once — each holder (the worker or not) puts its own in and says so");
    }

    static void X5HostWait()
    {
        Program.Check(!AIHostUse.UseWait(0, U) && !AIHostUse.UseWait(U, U + 1799) && AIHostUse.UseWait(U, U + 1800),
            "BASEWIDENSTORE A8 (3.10): the one clock of a wait on the host using a thing — 30 min, then on (X0-7: a chest open on the host's screen takes what is put in)");
    }

    static void X5Ladder()
    {
        var r = new BasePlanRecord { BaseId = "base" };
        var m = new BasePlanMove { Id = "m1", Item = "Furnace", State = BasePlanMove.Ok };
        var o1 = AIBasePlanMove.RetryAfter(r, m, "wait host using", U);
        var o2 = AIBasePlanMove.RetryAfter(r, m, "wait host using", U + 60);
        bool waitNow = AIBasePlanMove.HostUsingNow(m, true, U + 1799), over = !AIBasePlanMove.HostUsingNow(m, true, U + 1800);
        var o3 = AIBasePlanMove.RetryAfter(r, m, "wait in use", U + 1900);
        Program.Check(o1 == AIBasePlanMove.RetryOut.Again && o2 == AIBasePlanMove.RetryOut.Again && m.Retry == 1 && m.HostWait == 0 && waitNow && over && o3 == AIBasePlanMove.RetryOut.Again,
            "BASEPLANMOVE A8 · B (plan-6 3.10, 사용자 결정 B): the host using it is no try — looked at again in 60 s (Retry not raised, never paused for it); after 30 min the claim and the gate take it as not used; another wait counts a try as before");
        var m2 = new BasePlanMove { Id = "m2", Item = "Furnace", State = BasePlanMove.Ok };
        for (int i = 0; i < 10; i++) AIBasePlanMove.RetryAfter(r, m2, "wait host using", U + i * 60);
        Program.Check(m2.State == BasePlanMove.Ok && m2.Retry == 0 && m2.NextTry == U + 9 * 60 + 60, "BASEPLANMOVE B: ten host-using waits in a row — never paused (the old ladder paused at the fourth: 14 min)");
    }

    static void X5Keep()
    {
        string share = NoComments(Src("AIShare.Tidy.cs")), plan = BasePlanSources.Widen;
        Program.Check(share.Contains("AIBaseWiden.KeepShare(AIBasePlan.WidenKeep(me, id), available, ref widenLeft)") && plan.Contains("if (!AIBaseWiden.SealFlow || !AIBaseWidenSteps.IsWallItem(item)) return 0;"),
            "BASEWIDENSTORE T1 keeps the wall blocks of an open job it works on (결정 22, KeepFor) — behind SealFlow: off, T1 as before (the KeepFor numbers: BASEWIDENDOORCORE)");
    }

    static void X5Built()
    {
        var s = new WidenState(); var r = new BasePlanRecord { BaseId = "base" };
        var a = Dug(new (int, int)[0], Rect(11, -1, 11, 1)); a.Phase = AIBaseWiden.PhStore; r.Digs.Add(a);
        string st = AIBaseWiden.NextStep(a, s, true, U);
        Program.Check(AIBaseWiden.Built.SetEquals(new[] { AIBaseWiden.PhSeal, AIBaseWiden.PhDoor, AIBaseWiden.PhEdge, AIBaseWiden.PhStore }) && st == AIBaseWiden.PhStore && a.Open,
            "BASEWIDENSTORE X5 build (4.2 하4): every step carried out — the temporary table no longer skips any (store runs, then done)");
    }

    static void X5Wired()
    {
        string place = NoComments(Src("AIPlace.cs")), store = NoComments(Src("AIBaseWidenStoreRun.cs")), sort = NoComments(Src("AIShare.ChestSort.cs")), tidy = NoComments(Src("AIBaseTidyRun.cs")), steps = NoComments(Src("AIBaseWidenSteps.cs"));
        Program.Check(place.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Store") && place.Contains("if (!Judged && AITestSwitches.ChestSortActive && AIBrain.Goal.kind == GoalKind.Place")
                      && store.Contains("new PlaceSkill(_chestItem, _spot) { Judged = true }") && sort.Contains("w.Order = AIBaseWiden.BlockOrder(rows, roles, block.ToString(),") && store.Contains("if (pick.kind == AIBaseWiden.StoreMake) AIShare.WidenMakePicked(w);"),
            "BASEWIDENSTORE HEAD 덧붙임 ③ ④: the widen store's new chest keeps the base's '놓는 중' (WidenMakePicked, ChestPlaced at the place), its PlaceSkill marked Judged so the store / place goal lines do not stop it");
        Program.Check(store.Contains("bool HostDone(BasePlanDig d) => AIBaseWidenStoreRun.WaitOver(d, _chestAt, AIBasePlan.Unix, AIHostUse.Using(AIBaseTidyRun.HostUse(), _chestAt.x, _chestAt.y, 1, 1));") && store.Contains("bool over = AIBaseWiden.StoreHostWait(_hostSince, k, true, unix);")
                      && tidy.Contains("AIBasePlanMove.HostUsingNow(mv, HostUsing(mv), unix)") && tidy.Contains("AIBasePlanMove.HostUsingNow(m, AIBaseTidyRun.HostUsing(m), unix)")
                      && steps.Contains("int moved = AIBaseWiden.StoreBegin(d, rec, unix);") && steps.Contains("step == AIBaseWiden.PhStore ? new BaseStoreSkill(d.Id)"),
            "BASEWIDENSTORE the host using the chest to put in: that chest only, 30 min (A8); the move's claim and gate on the same clock; the store's start and its skill");
        string tick = Body(store, "public override BodyInput Tick(World server, Entity player, float now)"), next = Body(store, "BodyInput Next(World server, Entity player, BasePlanDig d, float now)"),
            pick = Body(store, "Pick(World server, Entity player, BasePlanDig d, ObjectID block, int n)");
        int waitAt = tick.IndexOf("if (_ph == Ph.Wait) { if (!HostDone(d)) return Wait(now); _ph = Ph.Next; }", StringComparison.Ordinal);
        Program.Check(waitAt > 0 && waitAt < tick.IndexOf("return Next(", StringComparison.Ordinal) && next.Contains("if (!HostDone(d)) { _steps--; _ph = Ph.Wait; return Wait(now); }")
                      && store.Split(new[] { "++_steps" }, StringSplitOptions.None).Length == 2 && next.Contains("if (++_steps > 12) return Done(d);"),
            "BASEWIDENSTORE the ticks waited on the host's open chest are no tries of the turn (the 12 count only picks acted on); the base's chests are not read nor the job saved while waiting");
        int storeAt = next.IndexOf("Sub(server, player, new StoreSkill(ent, _block), Ph.Store, now);", StringComparison.Ordinal), roleAt = next.IndexOf("if (_sub != null) AIShare.WidenStoring(pick.facts, _chestAt.x, _chestAt.y);", StringComparison.Ordinal);
        Program.Check(!pick.Contains("TakeSpare") && !pick.Contains("WidenStoring(") && next.IndexOf("if (!HostDone(d))", StringComparison.Ordinal) > 0 && next.IndexOf("if (!HostDone(d))", StringComparison.Ordinal) < storeAt && storeAt < roleAt
                      && sort.Contains("w.Keys[(r.X, r.Y)] = r.Key;") && !Body(sort, "internal static void WidenStoring(").Contains("Rows("),
            "BASEWIDENSTORE a picked spare becomes [블록] when the worker starts to it, the host not using it (not while waiting): no other member takes it as [안 씀]; by the key of the chests read for the pick");
        Program.Check(store.Contains("var parts = AIInventoryMenu.StoreParts(server, player, block);") && store.Contains("bool room = AIChestRoom.Fits(c.free, c.stacks, parts, tail, stack) > 0;"),
            "BASEWIDENSTORE a chest has room when it takes the bag's first slot of the block (AIChestRoom, CHESTROOM)");
    }
}
