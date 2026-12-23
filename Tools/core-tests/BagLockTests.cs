// Item locks: the ledger, the file and the words (Core/AIBagLock.cs), and what the bag's store, the deposits, the carried list and a code
// store step about to start do under them (the product's members in BagLockScene).
using System;
using System.Collections.Generic;
using System.Linq;

namespace BagLockScene
{
public static class BagLockTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "BAGLOCK " + what);

    public static void Run()
    {
        Ledger();
        File();
        BagRows();
        Deposits();
        Carried();
        StepStart();
    }

    static Dictionary<string, int> Want(params (string item, int n)[] w) => w.ToDictionary(x => x.item, x => x.n, StringComparer.Ordinal);

    static void Ledger()
    {
        var l = new AIBagLock(); var refused = new List<LockRefusal>();
        Check(l.Text() == "잠근 품목 없음" && l.Count == 0 && l.KeepOf("Wood") == 0 && l.KeepOf(null) == 0 && l.Apply(null, refused).Count == 0, "nothing is locked at first");
        var first = l.Apply(Want(("WallDirtBlock", 100), ("CookedSoup", AIBagLock.All), ("Torch", 0)), refused);
        Check(first.SequenceEqual(new[] { "CookedSoup", "WallDirtBlock" }) && refused.Count == 0 && l.Text() == "CookedSoup 전부 남김 · WallDirtBlock 100개 남김"
            && l.KeepOf("CookedSoup") == AIBagLock.All && l.KeepOf("WallDirtBlock") == 100 && l.KeepOf("Torch") == 0, "a lock of all and of a number; unlocking what is not locked changes nothing: " + l.Text());
        var again = l.Apply(Want(("WallDirtBlock", 100), ("CookedSoup", AIBagLock.All), ("Torch", 0)), refused);
        var over = l.Apply(Want(("WallDirtBlock", 20), ("CookedSoup", 0)), refused);
        Check(again.Count == 0 && over.SequenceEqual(new[] { "CookedSoup", "WallDirtBlock" }) && l.Text() == "WallDirtBlock 20개 남김", "the same answer twice changes nothing; a value is overwritten, 0 unlocks, an item not named stays");
        var full = new AIBagLock(); full.Apply(Enumerable.Range(0, AIBagLock.MaxItems).ToDictionary(i => "Item" + i.ToString("D2"), i => 1), refused);
        var c = full.Apply(Want(("Zee", 1), ("Zed", 5), ("Item04", 7), ("Item03", 0)), refused);
        Check(AIBagLock.MaxItems == 30 && c.SequenceEqual(new[] { "Item03", "Item04", "Zed" }) && full.Count == 30 && full.KeepOf("Item04") == 7 && full.KeepOf("Zed") == 5 && full.KeepOf("Zee") == 0
            && refused.Count == 1 && refused[0].RawKey == "Zee" && refused[0].Kind == LockRefuseKind.OverMax, "30 at most: the unlocks first, then the locked ones, then the new ones by name; the rest refused");
        full.Clear();
        Check(full.Count == 0 && LockRefusal.Line(refused) == "lock: Zee 적용 안 됨(잠금은 30개까지)" && LockRefusal.Line(null) == "", "cleared; the refusal's words");
    }

    static void File()
    {
        var l = new AIBagLock(); l.Apply(Want(("WallDirtBlock", 100), ("CookedSoup", AIBagLock.All)), null);
        string text = BagLockStore.Write(l.Items);
        bool read = BagLockStore.TryRead(text, out var back);
        var l2 = new AIBagLock(); l2.Apply(back, null);
        Check(BagLockStore.FileName == "bag-lock.json" && text == "{\"version\":1,\"lock\":{\"CookedSoup\":true,\"WallDirtBlock\":100}}" && read && l2.Text() == l.Text()
            && BagLockStore.TryRead(BagLockStore.Write(null), out var none) && none.Count == 0, "the file: written and read back the same: " + text);
        string many = "{\"version\":1,\"lock\":{" + string.Join(",", Enumerable.Range(0, 31).Select(i => $"\"I{i}\":1")) + "}}";
        var bad = new[] { null, "", "x", "[]", "{\"version\":1,\"lock\":{\"Wood\":1", "{\"version\":2,\"lock\":{}}", "{\"version\":1}", "{\"version\":1,\"lock\":{\"Wood\":0}}", "{\"version\":1,\"lock\":{\"Wood\":-1}}",
            "{\"version\":1,\"lock\":{\"Slime\":2,\"3x\":1}}", many };
        Check(bad.All(t => !BagLockStore.TryRead(t, out var got) && got.Count == 0), "the file: torn, other-version, bad values or names, more than 30 → not read");
    }

    static void Bag(params (ObjectID id, int variation, int n)[] slots)
    {
        foreach (var s in slots) AIInventory.Slots.Add(new ContainedObjectsBuffer { objectID = s.id, variation = s.variation, amount = s.n });
    }
    static void Lock(string item, int n) => AIPlanner.Locks.Apply(Want((item, n)), null);

    static void BagRows()
    {
        DigFillDebt.ClearAll(); DigFillDebt.SyncWorld("w");
        AIShare.Reset();
        Bag((ObjectID.CookedSoup, 3, 4), (ObjectID.CookedSoup, 7, 3), (ObjectID.CopperSword, 0, 1), (ObjectID.Wood, 0, 30), (ObjectID.CopperBar, 0, 10));
        AIShare.Registry.AddOwed("Claude", "CopperBar", 3, "Grok", "", "", 1); AIShare.Registry.AddOwed("Claude", "CopperBar", 2, "", "", "", 1);
        string open = AIShare.Tidy();
        Lock("CookedSoup", AIBagLock.All); Lock("Wood", 12); Lock("CopperBar", 4);
        string locked = AIShare.Tidy();
        Check(open == "CookedSoup:7/keep0,CopperBar:7/keep3,Wood:30/keep0" && locked == "CopperBar:3/keep7,Wood:18/keep12",
            $"the bag's rows: a dish of any variation counts as one item, gear stays, only others' share is held back ({open}); the locks on top ({locked})");
        // one plain wall in front, one variation behind, one dug-out spot to refill
        AIShare.Reset();
        Bag((ObjectID.WallDirtBlock, 0, 1), (ObjectID.WallDirtBlock, 5, 1));
        string free = AIShare.Tidy();
        DigFillDebt.Of("claude").Add(10, 0, (int)ObjectID.WallDirtBlock, 1, "dig:10,0", "cut", true);
        string owedOne = AIShare.Tidy();
        AIDigFillDebtBook.Ready = false; string unread = AIShare.Tidy(); AIDigFillDebtBook.Ready = true;
        AIInventory.Slots.Clear(); Bag((ObjectID.WallDirtBlock, 0, 5), (ObjectID.WallDirtBlock, 5, 3));
        string rest = AIShare.Tidy();
        Lock("WallDirtBlock", 2); string both = AIShare.Tidy();
        DigFillDebt.ClearAll();
        Check(free == "WallDirtBlock:2/keep0" && owedOne == "" && unread == "WallDirtBlock:2/keep0" && rest == "WallDirtBlock:4/keep4" && both == "WallDirtBlock:2/keep6",
            $"refill walls: with a spot to refill only plain blocks are counted and one stays ({owedOne}|{rest}), none to refill or a book not read → all go ({free}|{unread}); a lock adds to it ({both})");
        Check(AIPlayerSpikeMod.Errors.Count == 0, "no error: " + string.Join(" | ", AIPlayerSpikeMod.Errors));
    }

    const string Here = "station:Furnace@1,1", Away = "station:Furnace@101,1";
    static void Owe(int n, string forMember, string from) => AIShare.Registry.AddOwed("Claude", "Wood", n, forMember, "", "", 1, from: from);

    static void Deposits()
    {
        string At(int keep, params (int n, string who, string from)[] owed)
        {
            AIShare.Reset(); Bag((ObjectID.Wood, 0, 11));
            foreach (var o in owed) Owe(o.n, o.who, o.from);
            if (keep != 0) Lock("Wood", keep);
            return AIShare.Deposits();
        }
        string open = At(0, (8, "", Here)), surplus = At(AIBagLock.All, (8, "", Here)), part = At(5, (8, "", Here));
        string others = At(AIBagLock.All, (8, "", Here), (3, "Grok", Here)), away = At(AIBagLock.All, (3, "Grok", Away), (8, "", Here));
        Check(open == "store Wood 8 chest:1,1" && surplus == "" && part == "store Wood 6 chest:1,1" && others == "store Wood 3 chest:1,1" && away == "",
            $"a deposit of what I may keep stops at the lock ({surplus}|{part}); another's share of this base goes in though locked ({others}), one of another base does not open the way for mine ({away})");
        // what the lock keeps is let go of the ledger before any chest is looked at; what goes in stays on it
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(8, "", Here); Owe(3, "Grok", Here); AIShare.NoChest = true; Lock("Wood", 5);
        AIShare.Deposits(); int half = AIShare.Registry.OwedCount("Claude", "Wood"); int halfEvents = AIPlanner.Events.Count;
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(8, "", Here); AIShare.NoChest = true; Lock("Wood", AIBagLock.All);
        AIShare.Deposits();
        Check(half == 6 && halfEvents == 1 && AIShare.Registry.OwedCount("Claude", "Wood") == 0 && AIShare.ChestLooks == 0 && AIPlanner.Events.Count == 0,
            $"a locked surplus leaves the ledger ({half} of 11 left at a lock of 5) and looks for no chest, tells no missing one");
        // two bases' surplus: the lock lets go only of the rows of the base it is deposited in
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(3, "", Away); Owe(3, "", Here); Lock("Wood", AIBagLock.All);
        string noneHere = AIShare.Deposits(), rowsLeft = string.Join(",", AIShare.Registry.Owed("Claude").ConvertAll(o => o.From + ":" + o.Count));
        Check(noneHere == "" && rowsLeft == Away + ":3", $"the other base's surplus stays on the ledger ({rowsLeft})");
        // a store step of the plan names the item: its surplus waits for that step, another's share does not
        string Planned(string kind, params PlanStep[] steps)
        {
            AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(8, "", Here); Owe(3, "Grok", Here);
            var plan = AIPlanner.S.Plan;
            plan.Set("llm:a#1", steps);
            if (kind != null) { plan.ByCode.Add(steps[0]); plan.CodeKind[steps[0]] = kind; }
            return AIShare.Deposits();
        }
        const string Both = "store Wood 11 chest:1,1", Owed3 = "store Wood 3 chest:1,1";
        var craft = new PlanStep("craft", "Torch", 1);
        string later = Planned(null, craft, new PlanStep("store", "Wood", 0, "chest:9,9")), slot = Planned(null, new PlanStep("store", null, -1, "chest:9,9", slot: 0)), routed = Planned("route", new PlanStep("store", "Wood", 5, "chest:2,2"));
        string bare = Planned(null, new PlanStep("store", null, -1, "base")), code = Planned("tidy", new PlanStep("store", "Wood", 0, "chest:2,2"), craft), other = Planned(null, new PlanStep("store", "CopperBar", 0, "chest:9,9"));
        Check(later == Owed3 && slot == Owed3 && routed == Owed3 && bare == Both && code == Both && other == Both && AIShare.Registry.OwedCount("Claude", "Wood") == 11 && AIPlayerSpikeMod.Errors.Count == 0,
            $"surplus the plan's own store names is left to it ({later}|{slot}|{routed}); a bare store, a code step and another item leave it to the deposit ({bare}|{code}|{other})");
        string chest = Planned(null, craft, new PlanStep("store", null, -1, "chest:9,9")), area = Planned(null, new PlanStep("store", null, -1, "area:0,0,16")), baseArea = Planned(null, new PlanStep("store", null, -1, "base:area:0,0,16")), noPlace = Planned(null, new PlanStep("store", null, -1, null));
        AIShare.Reset(); Bag((ObjectID.CookedSoup, 0, 4)); AIShare.Registry.AddOwed("Claude", "CookedSoup", 4, "", "", "", 1, from: Here);
        AIPlanner.S.Plan.Set("llm:a#1", new[] { new PlanStep("store", null, -1, "chest:9,9") }); string food = AIShare.Deposits();
        Check(chest == Owed3 && area == Owed3 && baseArea == Owed3 && noPlace == Both && food == "store CookedSoup 4 chest:1,1" && AIPlayerSpikeMod.Errors.Count == 0,
            $"a store naming only a chest or an area keeps the surplus it takes ({chest}|{area}|{baseArea}), not what it does not take ({food}); one naming no place keeps none ({noPlace})");
        var reg = new ShareRegistry(); reg.AddOwed("Claude", "Wood", 3, "Grok", "", "", 1, from: Away); reg.AddOwed("Claude", "Wood", 2, "Gemini", "", "", 1, from: Here);
        var bases = new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:100,0", false, 100, 0) };
        Func<ShareOwed, int> main = o => AIShareBases.StoreRank(bases, o, 0);
        int back = reg.ReturnFirst("Claude", "Wood", main), all = reg.ReturnFirst("Claude", "Wood", null);
        reg.AddOwed("Claude", "Wood", 4, "", "", "", 1, from: Here);
        reg.StoreConfirmed("Claude", "Wood", back, "chest:1,1", true, 2, main);
        Check(back == 2 && all == 5 && reg.OwedForOthers("Claude", "Wood") == 3 && reg.OwedCount("Claude", "Wood") == 7 && reg.ReturnFirst("Claude", "Wood", main) == 0,
            $"ReturnFirst counts what a store there takes off others' shares first ({back}), as StoreConfirmed takes it");
    }

    static void Carried()
    {
        string At(Action act)
        {
            AIShare.Reset(); Bag((ObjectID.Wood, 0, 12));
            act();
            return AIShare._defer.Count("Claude", "Wood") + ":" + AIShare.Deposits(carried: true);
        }
        void Carry() => AIShare._defer.Add("Claude", new[] { ("Wood", 10) }, it => AIPlanner.Locks.KeepOf(it) != 0);
        void LockWood(int n) { if (AIPlanner.Locks.Apply(Want(("Wood", n)), null).Count > 0 && n != 0) AIShare.DeferLock(new World(), default, "Wood"); }
        string lockedFirst = At(() => { LockWood(AIBagLock.All); Carry(); });
        string lockedAfter = At(() => { Carry(); LockWood(AIBagLock.All); });
        string some = At(() => { Carry(); LockWood(5); });
        string same = At(() => { LockWood(AIBagLock.All); Carry(); LockWood(AIBagLock.All); });
        string loose = At(() => { Carry(); LockWood(1); });
        Check(lockedFirst == "10:store Wood 10 chest:1,1" && lockedAfter == "0:" && some == "7:store Wood 7 chest:1,1" && same == lockedFirst && loose == "10:store Wood 10 chest:1,1" && AIShare.DeferSaves == 0,
            $"what a named store left to be put in at the base: a lock after it cuts it to what the lock leaves over ({lockedAfter}|{some}), a lock before it or the same lock again does not ({lockedFirst}|{same}|{loose})");
        // carried 10 of 12, then a lock of 5 (7 left on the list), then 3 of it used: the bag still ends at the lock
        string used = At(() => { Carry(); LockWood(5); AIInventory.Slots.Clear(); Bag((ObjectID.Wood, 0, 9)); });
        string relocked = At(() => { LockWood(5); Carry(); LockWood(6); }), named = At(() => { Carry(); LockWood(5); Carry(); });
        var book = new DeferBook(); book.Add("Claude", new[] { ("Wood", 4) }, _ => true); int marked = book.OverLock("Claude", "Wood");
        book.Stored("Claude", "Wood", 4); book.Add("Claude", new[] { ("Wood", 2) }); int fresh = book.OverLock("Claude", "Wood");
        book.Add("Claude", new[] { ("Wood", 1) }, _ => true); string file = book.Write(); book.Load(file);
        Check(used == "7:store Wood 4 chest:1,1" && relocked == "6:store Wood 6 chest:1,1" && named == "17:store Wood 10 chest:1,1" && marked == 4 && fresh == 0 && book.Count("Claude", "Wood") == 3 && book.OverLock("Claude", "Wood") == 0,
            $"only what a store named while the item was locked goes over the lock ({used}|{relocked}|{named}); a list read from the file goes by the lock");
        // carried 10 before the lock (5 of it left in the bag), then 1 named while locked: only that 1 goes over the lock, once
        string one = At(() => { Carry(); LockWood(5); AIInventory.Slots.Clear(); Bag((ObjectID.Wood, 0, 5)); AIShare._defer.Add("Claude", new[] { ("Wood", 1) }, _ => true); });
        AIShare._defer.Stored("Claude", "Wood", 1); int spent = AIShare._defer.OverLock("Claude", "Wood");
        Check(one == "8:store Wood 1 chest:1,1" && spent == 0, $"the count named while locked goes over the lock, not what was carried before it ({one}); put in, it is used up ({spent})");
        // what goes over the lock does so in the main base only, and not after the member left
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 10)); LockWood(AIBagLock.All); AIShare._defer.Add("Claude", new[] { ("Wood", 3) }, _ => true); AIShare._defer.Add("Grok", new[] { ("Wood", 2) }, _ => true);
        int atMain = AIShare.LockCap("Wood", 3, 10, 0), atOutpost = AIShare.LockCap("Wood", 3, 10, 1), nowhere = AIShare.LockCap("Wood", 3, 10, -1);
        AIShare._defer.MemberLeft("Claude"); int back = AIShare.LockCap("Wood", 3, 10, 0);
        Check(atMain == 3 && atOutpost == 0 && nowhere == 0 && back == 0 && AIShare._defer.Count("Claude", "Wood") == 3 && AIShare._defer.OverLock("Grok", "Wood") == 2
            && BagTidyTests.Src("AIShare.cs").Contains("        _defer.MemberLeft(member);"),
            $"over the lock in the main base only ({atMain}|{atOutpost}|{nowhere}); a member that left and came back goes by the lock ({back}), another's stays");
        // the bag full on the way: the steps to the main base's chests leave the lock's count too
        string Full(int bag) { AIShare.Reset(); Bag((ObjectID.Wood, 0, 12)); Carry(); LockWood(5); AIInventory.Slots.Clear(); Bag((ObjectID.Wood, 0, bag)); return AIShare.Return(); }
        string nine = Full(9), five = Full(5);
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 12)); Carry(); string noLock = AIShare.Return();
        Check(nine == "store Wood 4 chest:1,1" && five == "" && noLock == "store Wood 10 chest:1,1" && AIPlayerSpikeMod.Errors.Count == 0, $"the return with a full bag stops at the lock ({nine}|{five}|{noLock})");
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 12)); Carry(); LockWood(5);
        Check(AIShare.DeferSaves == 1 && AIPlayerSpikeMod.Errors.Count == 0, "the cut list is saved once");
    }

    static void StepStart()
    {
        PlanStep Tidy(int count = 0) => new PlanStep("store", "Wood", count, "chest:1,1", keep: 2);
        string Start(PlanStep st, string kind, int keep) { AIPlanner.Locks = new AIBagLock(); if (keep != 0) Lock("Wood", keep); return AIPlanner.Recheck(st, kind); }
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 7));
        var st = Tidy();
        string open = Start(st, "tidy", 0), more = Start(st, "tidy", 3), again = Start(st, "tidy", 3), less = Start(st, "tidy", 1), off = Start(st, "tidy", 0), all = Start(st, "tidy", AIBagLock.All), over = Start(st, "tidy", 9);
        Check(open == "store Wood chest:1,1 keep=2" && more == "store Wood chest:1,1 keep=5" && again == more && less == "store Wood chest:1,1 keep=3" && off == open && all == "pass" && over == "pass"
            && AIPlanner.Passed.Count == 2 && AIPlanner.Passed[0].EndsWith("| 잠근 만큼 남겨 넣을 것 없음"),
            $"a tidy step about to start follows the lock now: {open} / {more} / {less} / {all}");
        var part = Tidy(4); part.KeepLock = 2;
        var copy = part.Copy();
        Check(Start(part, "tidy", 5) == "store Wood 2 chest:1,1 keep=5" && part.KeepLock == 5 && copy.KeepLock == 2 && AIPlanShare.Copy(copy, 1).KeepLock == 2 && !copy.Text.Contains("Lock"),
            "a part of a split store puts no more than the lock leaves; the copies carry the lock's part");
        // the deposit steps, and the steps the check leaves alone
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(8, "", Here); Owe(3, "Grok", Here);
        PlanStep Dep(int n) => new PlanStep("store", "Wood", n, "chest:1,1");
        string depOpen = Start(Dep(11), "deposit", 0), depAll = Start(Dep(11), "deposit", AIBagLock.All), depSome = Start(Dep(11), "deposit", 6);
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 11)); Owe(8, "", Here);
        string depNone = Start(Dep(8), "deposit", AIBagLock.All), named = Start(Dep(8), null, AIBagLock.All), route = Start(Dep(8), "route", AIBagLock.All);
        string gear = Start(new PlanStep("store", "CopperSword", 1, "chest:1,1", slot: 4), "tidy", 0);
        Check(depOpen == "store Wood 11 chest:1,1" && depAll == "store Wood 3 chest:1,1" && depSome == "store Wood 5 chest:1,1" && depNone == "pass"
            && named == "store Wood 8 chest:1,1" && route == named && gear == "store CopperSword 1 chest:1,1 slot=4",
            $"a deposit step takes the lock's cap ({depAll}|{depSome}|{depNone}); a store that names its item and a gear slot are as they were");
        // a route step of a store that named neither item nor slot follows the lock, one that named its item does not
        string Routed(PlanStep origin, int keep)
        {
            AIShare.Reset(); Bag((ObjectID.Wood, 0, 11));
            var plan = AIPlanner.S.Plan; var step = Dep(8);
            plan.Set("llm:a#1", new[] { origin }); plan.RouteReplace(0, new[] { step }, new StoreRouteOrigin { Step = origin });
            return Start(step, "route", keep);
        }
        var bareArea = new PlanStep("store", null, -1, "area:0,0,16");
        string bareAll = Routed(bareArea, AIBagLock.All), bareSome = Routed(bareArea, 5), bareOpen = Routed(bareArea, 0);
        string itemArea = Routed(new PlanStep("store", "Wood", 8, "area:0,0,16"), AIBagLock.All), slotArea = Routed(new PlanStep("store", null, -1, "area:0,0,16", slot: 0), AIBagLock.All);
        Check(bareAll == "pass" && bareSome == "pass" && bareOpen == named && itemArea == named && slotArea == named,
            $"an item locked after an unnamed area store was split stays in the bag ({bareAll}|{bareSome}); a named item or slot goes on ({itemArea}|{slotArea})");
        // a store naming an item and a slot is not split while the slot does not hold the item
        AIShare.Reset(); Bag((ObjectID.Wood, 0, 7), (ObjectID.CopperBar, 0, 3), (ObjectID.None, 0, 0));
        bool Lacks(string item, int slot, string verb = "store") => AIShare.StoreSlotLacksItem(new World(), default, new PlanStep(verb, item, 0, "area:0,0,16", slot: slot));
        Check(!Lacks("Wood", 0) && Lacks("Wood", 1) && Lacks("Wood", 2) && Lacks("Wood", 9) && !Lacks("Wood", -1) && !Lacks(null, 1) && !Lacks("Wood", 1, "drop"), "a slot that holds another item, nothing or is no slot does not hold the item named");
        string gate = BagTidyTests.Src("AIPlanner.StoreRoute.cs");
        int gateAt = gate.IndexOf("private static bool StoreRouteGate(", StringComparison.Ordinal), firstAt = gate.IndexOf("private static bool StoreRouteFirst(", StringComparison.Ordinal);
        int gateSlot = gate.IndexOf("AIShare.StoreSlotLacksItem(server, player, st)) return false;", gateAt, StringComparison.Ordinal), firstSlot = gate.IndexOf("AIShare.StoreSlotLacksItem(server, player, c)) return false;", firstAt, StringComparison.Ordinal);
        Check(gateSlot > gateAt && gateSlot < gate.IndexOf("return RouteRecheck(", gateAt, StringComparison.Ordinal) && gateSlot < gate.IndexOf("StoreDeferGate(", gateAt, StringComparison.Ordinal)
            && firstSlot > firstAt && firstSlot < gate.IndexOf("AIShare.StoreDeferPick(", firstAt, StringComparison.Ordinal), "the slot is looked at before the step is split or carried, at its start and at a new plan's first step");
        int at = gate.IndexOf("if (LockRecheck(server, player, st, kind)) return true;", StringComparison.Ordinal), sort = gate.IndexOf("if (!AITestSwitches.ChestSortActive) return false;", StringComparison.Ordinal);
        Check(at > 0 && sort > at, "the step's start asks the lock before chest sorting is looked at");
        string planner = BagTidyTests.Src("AIPlanner.BagLock.cs");
        Check(planner.Contains("if (locks.KeepOf(item) != 0) AIShare.DeferLock(server, player, item);") && planner.Contains("foreach (var item in changed)"), "the carried list is cut only for a value that changed and is not an unlock");
        string tick = BagTidyTests.Src("AIPlanner.cs");
        int tickAt = tick.IndexOf("public static void Tick(World server, Entity player, float now)", StringComparison.Ordinal), sync = tick.IndexOf("        LockSync();", StringComparison.Ordinal), join = tick.IndexOf("JoinStartTick(server, player, now);", StringComparison.Ordinal);
        Check(tickAt > 0 && sync > tickAt && join > sync && planner.Contains("LockKeep(string item) => S.BagLock.KeepOf(item);") && planner.Contains("BagLockText() => S.BagLock.Text();"),
            "the world's lock file is read at the front of the planner's tick; the stores and the report read the locks in memory");
        // the other code stores that name no item
        string bas = BagTidyTests.Src("AIBase.cs"), inv = BagTidyTests.Src("AIInventory.cs");
        Check(bas.Contains("=> StorableKind(server, id, variation) && AIPlanner.LockKeep(id.ToString()) == 0;") && !inv.Contains("AIBase.StorableKind(") && inv.Split(new[] { "AIBase.BareStoreTakes(" }, StringSplitOptions.None).Length == 4
            && BagTidyTests.Src("AIBase.Facts.cs").Contains("StorableKinds(server, player);")
            && BagTidyTests.Src("AIBaseWidenStoreRun.cs").Contains("AIBaseWidenSteps.IsWallItem(b.id) && AIPlanner.LockKeep(b.id.ToString()) == 0"),
            "a store naming neither item nor slot reads one rule (BareStoreTakes); bag_storable lists the locked ones too; the widening leaves a locked wall kind in the bag");
    }
}
}
