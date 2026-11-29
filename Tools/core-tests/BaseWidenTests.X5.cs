// BASEWIDENSTORE (X5): 기지 넓히기 1차 X5 (plan-6 3.9 · 3.10 · HEAD 덧붙임 상자분류 맞물림 · 4.2 X5; Core/AIBaseWidenStore.cs, AIBaseWidenStoreRun.cs,
// AIHostUse.UseWait, AIBasePlanMove.RetryAfter / HostUsingNow, AIShare.WidenChestCheck) — where the dug blocks go (상자분류 on: an empty chest →
// that chest / all full → one chest made / nothing to put in → none; its [블록] chest first; off: the block chest, a new one when full, another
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
    static List<StoreChestView> Views(List<SortChest> rows, string block) => rows.ConvertAll(r => new StoreChestView { Key = r.Key, X = r.X, Y = r.Y, Room = r.Free > 0, Empty = r.Empty, Dist = r.X });

    static void X5SortOn()
    {
        // HEAD 덧붙임 X6 시험 셋: 상자분류 켬 — an empty chest → that chest; all full → one chest made; nothing to put in → none
        var rowsE = new List<SortChest> { Row("chest:1,1", 1, 1, 5, ("Wood", 999)), Row("chest:2,1", 2, 1, 18) };   // a nearer chest with room, and an empty one
        var fe = AIBaseWiden.WidenPlaceFacts(rowsE, null, true, "base", "WallDirtBlock", 20, 999, 0);
        var de = AIChestSort.PlaceAllowed(fe);
        var pe = AIBaseWiden.StorePick(Views(rowsE, "WallDirtBlock"), 20, true, de, true);
        var rowsF = new List<SortChest> { Row("chest:1,1", 1, 1, 0, ("Wood", 999)), Row("chest:2,1", 2, 1, 0, ("Stone", 999)) };
        var ff = AIBaseWiden.WidenPlaceFacts(rowsF, null, true, "base", "WallDirtBlock", 20, 999, 0);
        var df = AIChestSort.PlaceAllowed(ff);
        var pf = AIBaseWiden.StorePick(Views(rowsF, "WallDirtBlock"), 20, true, df, true);
        var f0 = AIBaseWiden.WidenPlaceFacts(rowsF, null, true, "base", "WallDirtBlock", 0, 999, 0);
        var d0 = AIChestSort.PlaceAllowed(f0);
        var p0 = AIBaseWiden.StorePick(Views(rowsF, "WallDirtBlock"), 0, true, d0, true);
        Program.Check(fe.Widen && fe.Want.Single().Group == ChestGroup.Block && fe.Want[0].N == 20 && de.Checked && !de.Allow && pe == (AIBaseWiden.StoreChest, "chest:2,1")
                      && df.Checked && df.Allow && pf.kind == AIBaseWiden.StoreMake && d0.Checked && !d0.Allow && p0.kind == "",
            "BASEWIDENSTORE 상자분류 켬 (HEAD 덧붙임): PlaceAllowed with want = the dug blocks (블록, Widen) — an empty chest → the blocks go there (no new chest); every chest full → one chest made and placed; nothing to put in → no chest");
        // its [블록] chest with room first; PlaceAllowed not read (table not live: passes, not Checked) → as off
        var views = Views(rowsF, "WallDirtBlock"); views.Add(new StoreChestView { Key = "chest:9,9", X = 9, Y = 9, Room = true, Block = true, Dist = 9 });
        var pb = AIBaseWiden.StorePick(views, 20, true, df, true);
        var pass = AIChestSort.PlaceAllowed(AIBaseWiden.WidenPlaceFacts(rowsF, null, false, "base", "WallDirtBlock", 20, 999, 0));
        var pp = AIBaseWiden.StorePick(Views(rowsF, "WallDirtBlock"), 20, true, pass, false);
        Program.Check(pb == (AIBaseWiden.StoreChest, "chest:9,9") && !pass.Checked && pp.kind == AIBaseWiden.StoreBag,
            "BASEWIDENSTORE the [블록] chest with room first (HEAD ①); a table not read yet → as 상자분류 off (no chest made here: the bag)");
        var ppm = AIBaseWiden.StorePick(Views(rowsF, "WallDirtBlock"), 20, true, pass, true);
        Program.Check(ppm.kind == AIBaseWiden.StoreBag, "BASEWIDENSTORE X13 (review-impl1 하15): 상자분류 on with the table not read — no new chest even when one could be made (no PlaceAllowed): another chest with room, else the bag");
    }

    static void X5SortOff()
    {
        var v = new List<StoreChestView> { new StoreChestView { Key = "chest:1,1", Room = true, Dist = 1 }, new StoreChestView { Key = "chest:5,5", Block = true, Room = true, Dist = 5 } };
        var a = AIBaseWiden.StorePick(v, 10, false, null, true);
        v[1].Room = false; var b = AIBaseWiden.StorePick(v, 10, false, null, true);
        var c = AIBaseWiden.StorePick(v, 10, false, null, false);
        v[0].Room = false; var e = AIBaseWiden.StorePick(v, 10, false, null, false);
        var none = AIBaseWiden.StorePick(new List<StoreChestView>(), 10, false, null, true);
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
        Program.Check(share.Contains("AIBaseWiden.KeepShare(AIBasePlan.WidenKeep(me, kv.Key), available, ref widenLeft)") && plan.Contains("if (!AIBaseWiden.SealFlow || !AIBaseWidenSteps.IsWallItem(item)) return 0;"),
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
                      && store.Contains("new PlaceSkill(_chestItem, _spot) { Judged = true }") && sort.Contains("var f = AIBaseWiden.WidenPlaceFacts(rows, roles, live, b.Id,") && NoComments(Src("AIBaseWidenStoreRun.cs")).Contains("if (AIBaseWiden.StoreTakes(dec, pick)) AIShare.ChestTaken(dec);"),
            "BASEWIDENSTORE HEAD 덧붙임 ③ ④: the widen store's chest asked PlaceAllowed (its '놓는 중' kept by ChestTaken, ChestPlaced at the place), its PlaceSkill marked Judged so the store / place goal lines do not stop it");
        Program.Check(store.Contains("if (!AIBaseWidenStoreRun.WaitOver(d, ct, AIBasePlan.Unix, AIHostUse.Using(AIBaseTidyRun.HostUse(), ct.x, ct.y, 1, 1)))") && store.Contains("bool over = AIBaseWiden.StoreHostWait(_hostSince, k, true, unix);")
                      && tidy.Contains("AIBasePlanMove.HostUsingNow(mv, HostUsing(mv), unix)") && tidy.Contains("AIBasePlanMove.HostUsingNow(m, AIBaseTidyRun.HostUsing(m), unix)")
                      && steps.Contains("int moved = AIBaseWiden.StoreBegin(d, rec, unix);") && steps.Contains("step == AIBaseWiden.PhStore ? new BaseStoreSkill(d.Id)"),
            "BASEWIDENSTORE the host using the chest to put in: that chest only, 30 min (A8); the move's claim and gate on the same clock; the store's start and its skill");
    }
}
