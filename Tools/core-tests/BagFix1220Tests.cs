using System;
using System.Collections.Generic;
using System.IO;

public static class BagFix1220Tests
{
    static void Check(bool ok, string what) => Program.Check(ok, "BAGFIX1220 " + what);
    static string Src(string rel) => Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel));

    public static void Run()
    {
        SlotReserveRules();
        TidySplits();
        CodeStoreRepickAndSoftSkip();
        CodeStoreSplits();
        WiringChecks();
    }

    static void SlotReserveRules()
    {
        // Pure ChestSlotReserve invariants
        var none = new Dictionary<StackKey, int>();
        ShareChestSpot Spot(int item, int free, Dictionary<StackKey, int> stacks, bool opened = true)
            => new ShareChestSpot { Key = "chest:4,-7", Opened = opened, Free = free, Slots = 18, Stacks = stacks, Tail = new StackKey(item) };
        const int Sword = 1, Helm = 2, Wood = 3, Ore = 4;
        var res = new ChestSlotReserve();
        var s1 = Spot(Sword, 1, none);
        res.Apply(s1);
        res.Reserve(s1, 1, 1);
        var s2 = Spot(Helm, 1, none);
        res.Apply(s2);
        Check(s2.Free == 0 && AIShareClaims.Room(s2, 1) == 0,
            "1a: non-stackable reservation consumes 1 free slot on an opened chest");

        var resMerge = new ChestSlotReserve();
        var woodOn = new Dictionary<StackKey, int> { [new StackKey(Wood)] = 20 };
        var m1 = Spot(Wood, 1, woodOn);
        resMerge.Apply(m1);
        resMerge.Reserve(m1, 10, 9999);
        var m2 = Spot(Sword, 1, woodOn);
        resMerge.Apply(m2);
        Check(m2.Free == 1 && m2.Stacks[new StackKey(Wood)] == 10 && woodOn[new StackKey(Wood)] == 20,
            "1b: stackable merging into an existing stack consumes 0 new slots, only its room; the chest's own row is not changed");

        var resNewStack = new ChestSlotReserve();
        var n1 = Spot(Wood, 1, none);
        resNewStack.Apply(n1);
        resNewStack.Reserve(n1, 10, 9999);
        var nSame = Spot(Wood, 1, none);
        resNewStack.Apply(nSame);
        nSame.Parts = new List<StackPart> { new StackPart { Key = new StackKey(Wood), N = 20000 } };
        var nVariant = Spot(Wood, 1, none);
        resNewStack.Apply(nVariant);
        nVariant.Parts = new List<StackPart> { new StackPart { Key = new StackKey(Wood, 5), N = 5 } };
        var nOther = Spot(Ore, 1, none);
        resNewStack.Apply(nOther);
        nOther.Parts = new List<StackPart>();
        Check(nSame.Free == 0 && AIShareClaims.Room(nSame, 9999) == 9989 && AIShareClaims.Room(nVariant, 9999) == 0
            && nOther.Free == 0 && AIShareClaims.Room(nOther, 9999) == 0,
            "1c: new stackable consumes 1 slot; the same stack still merges into it, another variation or item does not");

        var resUnopened = new ChestSlotReserve();
        var u1 = Spot(Sword, 0, null, opened: false);
        resUnopened.Apply(u1);
        resUnopened.Reserve(u1, 1, 1);
        var u2 = Spot(Helm, 0, null, opened: false);
        resUnopened.Apply(u2);
        Check(!u2.Opened && AIShareClaims.Room(u2, 1) == AIShareClaims.RoomUnknown,
            "1d: unopened chest keeps unknown-room semantics across reservations");

        // the stacks not known: only the slots used are counted
        var resUnread = new ChestSlotReserve();
        var r1 = Spot(Wood, 2, null); r1.HasItem = 9990;
        resUnread.Apply(r1);
        resUnread.Reserve(r1, 20, 9999);
        var r2 = Spot(Ore, 2, null);
        resUnread.Apply(r2);
        Check(r2.Free == 1 && r2.Stacks == null && resUnread.HasReservation("chest:4,-7") && !resUnread.HasReservation("chest:6,-7"),
            "1j: a chest whose stacks are not known counts the slots a reservation used");

        // Real StoreRouteScene.AIShare.DepositChestInInternal with ChestSlotReserve
        var server = new StoreRouteScene.World();
        var main = new ShareBase("main", true, 0, 0);
        var roles1 = new ChestRoleTable { Assigned = true };
        roles1.Of("c1").R[ChestGroup.Gear] = 1;
        roles1.Of("c1").R[ChestGroup.Block] = 1;
        var rows1 = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 1 }
        };
        StoreRouteScene.AIShare.Reset(1000, 1, rows1, (_, __, ___, ____) => roles1);
        var rSingle = new ChestSlotReserve();
        var bFirst = new ChestBlocks();
        var pick1 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.CopperHelm, 0, 0, main, blocks: bFirst, reserve: rSingle);
        if (pick1 != null) rSingle.Reserve(pick1, 1, 1);
        var bSecond = new ChestBlocks();
        var pick2 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.TinSword, 0, 0, main, blocks: bSecond, reserve: rSingle);
        var sum2 = bSecond.Summary(true, "TinSword 정리", 100);
        Check(pick1 != null && pick1.Key == "chest:4,-7" && pick2 == null && sum2.Kind == StepWhy.NoChestRoom,
            $"1e: DepositChestInInternal with reserve blocks second non-stackable on 1-slot chest with NoChestRoom (p1={pick1?.Key}, p2={pick2?.Key}, kind={sum2.Kind})");

        // Spill to second chest when first chest's last free slot is reserved
        var roles2 = new ChestRoleTable { Assigned = true };
        roles2.Of("c1").R[ChestGroup.Gear] = 1;
        roles2.Of("c2").R[ChestGroup.Gear] = 2;
        var rows2 = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 1 },
            new SortChest { Key = "c2", X = 6, Y = -7, Opened = true, Live = true, Slots = 18, Free = 1 },
        };
        StoreRouteScene.AIShare.Reset(1000, 2, rows2, (_, __, ___, ____) => roles2);
        var rTwo = new ChestSlotReserve();
        var sp1 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.CopperHelm, 0, 0, main, reserve: rTwo);
        if (sp1 != null) rTwo.Reserve(sp1, 1, 1);
        var sp2 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.TinSword, 0, 0, main, reserve: rTwo);
        Check(sp1 != null && sp1.Key == "chest:4,-7" && sp2 != null && sp2.Key == "chest:6,-7",
            $"1f: second non-stackable spills to second chest once first chest's free slot is reserved ({sp1?.Key} -> {sp2?.Key})");

        // Stackable existing merge leaves 1 free slot available for gear
        var cMerge = new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 1 };
        cMerge.Items["Wood"] = 10;
        StoreRouteScene.AIShare.Reset(1000, 3, new List<SortChest> { cMerge }, (_, __, ___, ____) => roles1);
        var rStack = new ChestSlotReserve();
        var stWood = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.Wood, 0, 0, main, reserve: rStack);
        if (stWood != null) rStack.Reserve(stWood, 15, AIShareClaims.RoomUnknown);
        var stGear = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.TinSword, 0, 0, main, reserve: rStack);
        Check(stWood != null && stWood.Key == "chest:4,-7" && stGear != null && stGear.Key == "chest:4,-7",
            "1g: stackable merge on existing stack keeps remaining free slot available for subsequent gear");

        // Unopened chest still accepts multiple assignments
        var cUnopen = new SortChest { Key = "c1", X = 4, Y = -7, Opened = false, Live = true, Slots = 18, Free = 0 };
        StoreRouteScene.AIShare.Reset(1000, 4, new List<SortChest> { cUnopen }, (_, __, ___, ____) => roles1);
        var rUnopen = new ChestSlotReserve();
        var uPick1 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.CopperHelm, 0, 0, main, reserve: rUnopen);
        if (uPick1 != null) rUnopen.Reserve(uPick1, 1, 1);
        var uPick2 = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.TinSword, 0, 0, main, reserve: rUnopen);
        Check(uPick1 != null && uPick1.Key == "chest:4,-7" && uPick2 != null && uPick2.Key == "chest:4,-7",
            "1h: unopened chest preserves unknown-room assignment for multiple items");

        // BAG2-C1: [안 씀] spare promotion excludes empty spare chests already reserved in the same tidy pass
        var spareRoles = new ChestRoleTable { Assigned = true };
        spareRoles.Of("gear1").R[ChestGroup.Gear] = 1;
        var spareRows = new List<SortChest>
        {
            new SortChest { Key = "gear1", X = 1, Y = 0, Opened = true, Live = true, Slots = 18, Free = 0 },
            new SortChest { Key = "sp1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 18 },
            new SortChest { Key = "sp2", X = 6, Y = -7, Opened = true, Live = true, Slots = 18, Free = 18 },
        };
        StoreRouteScene.AIShare.Reset(1000, 5, spareRows, (_, __, ___, ____) => spareRoles);
        var rSpare = new ChestSlotReserve();
        var spTaken = StoreRouteScene.AIShare.DepositChestInInternal(server, default, StoreRouteScene.ObjectID.CopperHelm, 0, 0, main, reserve: rSpare);
        if (spTaken != null) rSpare.Reserve(spTaken, 1, 1);
        var sparePick1 = AIUnusedMove.PickSpare(spareRows, spareRoles, rSpare);
        var onlyReservedRows = new List<SortChest> { spareRows[0], spareRows[1] };
        var sparePickNone = AIUnusedMove.PickSpare(onlyReservedRows, spareRoles, rSpare);
        Check(spTaken != null && spTaken.Key == "chest:4,-7"
            && rSpare.HasReservation("chest:4,-7") && !rSpare.HasReservation("chest:6,-7")
            && sparePick1 != null && sparePick1.Key == "sp2"
            && sparePickNone == null,
            $"1i: PickSpare excludes spare chest reserved by tidy/share in the same pass (taken={spTaken?.Key}, alt={sparePick1?.Key}, none={sparePickNone?.Key})");
    }

    // [블록] chests in rank order at (4,-7), (5,-7) …; every one opened, its free slots and what its stacks take of a Wood variation
    static void BlockChests(int ver, params (int free, int variation, int room)[] chests)
    {
        var roles = new ChestRoleTable { Assigned = true };
        var rows = new List<SortChest>();
        for (int i = 0; i < chests.Length; i++)
        {
            var c = new SortChest { Key = "c" + i, X = 4 + i, Y = -7, Opened = true, Live = true, Slots = 18, Free = chests[i].free };
            var stacks = new Dictionary<StackKey, int>();
            if (chests[i].room > 0) { stacks[new StackKey((int)StoreRouteScene.ObjectID.Wood, chests[i].variation)] = chests[i].room; c.Items["Wood"] = 9999 - chests[i].room; }
            c.Stacks = stacks;
            roles.Of(c.Key).R[ChestGroup.Block] = i + 1;
            rows.Add(c);
        }
        StoreRouteScene.AIShare.Reset(1000, ver, rows, (_, __, ___, ____) => roles);
    }
    static void WoodBag(params (int variation, int n)[] slots)
    {
        StoreRouteScene.AIInventory.Bag.Clear();
        int sum = 0;
        foreach (var (variation, n) in slots) { StoreRouteScene.AIInventoryMenu.Slots.Add((StoreRouteScene.ObjectID.Wood, variation, n)); sum += n; }
        StoreRouteScene.AIInventory.Bag[StoreRouteScene.ObjectID.Wood] = sum;
    }

    // the real TidyItemSteps: one item over the chests that have room for it
    static void TidySplits()
    {
        var missed = new List<EventRecord>(); var blocks = new List<ChestBlock>();
        string Run(TidyPut t)
        {
            missed.Clear(); blocks.Clear();
            return string.Join(" | ", StoreRouteScene.AIShare.TidyItem(t, missed, blocks).ConvertAll(x => x.Text));
        }
        BlockChests(20, (0, 5, 2), (18, 0, 0)); WoodBag((5, 7));
        string two = Run(new TidyPut { Item = "Wood", Put = 7 });
        Check(two == "store Wood 2 chest:4,-7 keep=0 | store Wood chest:5,-7 keep=0" && missed.Count == 0 && blocks.Count == 0,
            "3a: 7 of a variation, the first chest takes 2 → 2 there and the rest in the next chest: " + two);

        BlockChests(21, (0, 0, 100), (18, 0, 0)); WoodBag((0, 3), (5, 4));
        string variants = Run(new TidyPut { Item = "Wood", Put = 6, Keep = 1 });
        Check(variants == "store Wood 3 chest:4,-7 keep=1 | store Wood chest:5,-7 keep=1",
            "3b: only the first bag slot stacks in the first chest → the second slot's variation goes into the next: " + variants);

        BlockChests(22, (0, 0, 1), (0, 0, 1), (0, 0, 1), (0, 0, 1)); WoodBag((0, 7));
        string three = Run(new TidyPut { Item = "Wood", Put = 7 });
        Check(three == "store Wood 1 chest:4,-7 keep=0 | store Wood 1 chest:5,-7 keep=0 | store Wood 1 chest:6,-7 keep=0"
              && missed.Count == 1 && AIReportEvents.RenderEvent(missed[0], 0, 0) == "tidy: Wood 4개는 상자 3곳에 나눠 넣고 남음 — 가방에 둠" && blocks.Count == 0,
            "3c: three chests at most, what is left is said: " + three);

        BlockChests(23, (0, 0, 100)); WoodBag((5, 7));
        string none = Run(new TidyPut { Item = "Wood", Put = 7 });
        Check(none == "" && missed.Count == 1 && blocks.Count == 1 && blocks[0].Kind == StepWhy.NoChestRoom,
            "3d: a chest holding only another variation with no free slot takes nothing — the item is blocked for room");
        StoreRouteScene.AIInventoryMenu.Slots.Clear(); StoreRouteScene.AIInventory.Bag.Clear();
    }

    // the real CodeStoreRecheck: a code store step about to start
    static void CodeStoreSplits()
    {
        string Run(PlanStep st) => string.Join(" | ", StoreRouteScene.AIPlanner.Recheck(st, AIPlanShare.Tidy));
        BlockChests(30, (0, 5, 2), (18, 0, 0)); WoodBag((5, 8));
        string keep = Run(new PlanStep("store", "Wood", 0, "chest:4,-7", keep: 1));
        string count = Run(new PlanStep("store", "Wood", 7, "chest:4,-7", keep: 1));
        Check(keep == "store Wood 2 chest:4,-7 keep=1 | store Wood chest:4,-7 keep=1" && count == "store Wood 2 chest:4,-7 keep=1 | store Wood 5 chest:4,-7 keep=1"
              && StoreRouteScene.AIPlanner.S._shareWalkDirty,
            $"2g: the chest takes 2 of 7 now → this step 2, the rest right after it with the same keep ({keep} / {count})");
        string fits = Run(new PlanStep("store", "Wood", 2, "chest:4,-7", keep: 1));
        Check(fits == "store Wood 2 chest:4,-7 keep=1", "2h: a step its chest takes whole stays as planned: " + fits);

        BlockChests(31, (0, 0, 100), (0, 5, 3), (18, 0, 0)); WoodBag((5, 7));
        string moved = Run(new PlanStep("store", "Wood", 0, "chest:4,-7", keep: 0));
        Check(moved == "store Wood 3 chest:5,-7 keep=0 | store Wood chest:5,-7 keep=0",
            "2i: no room for the bag's variation → the next chest, as much as it takes, the rest into the same chest: " + moved);

        // a step that fails with its chest as it was: the rest goes with it, a step into another chest stays, and the plan comes to its next step
        BlockChests(32, (0, 5, 2), (18, 0, 0)); WoodBag((5, 8));
        string ran = string.Join(" | ", StoreRouteScene.AIPlanner.FailAll(AIPlanShare.Tidy, 20,
            new PlanStep("store", "Wood", 0, "chest:4,-7", keep: 1), new PlanStep("store", "Wood", 0, "chest:5,-7", keep: 1)));
        Check(ran == "store Wood 2 chest:4,-7 keep=1 | store Wood chest:5,-7 keep=1 | goto base",
            "2j: a failed part is not split again in the same chest; the step into another chest still runs: " + ran);
        StoreRouteScene.AIInventoryMenu.Slots.Clear(); StoreRouteScene.AIInventory.Bag.Clear();
    }

    static void CodeStoreRepickAndSoftSkip()
    {
        var server = new StoreRouteScene.World();
        var roles = new ChestRoleTable { Assigned = true };
        roles.Of("c1").R[ChestGroup.Gear] = 1;
        roles.Of("c2").R[ChestGroup.Gear] = 2;

        // 2a: Full chest with no alternative -> immediate skip with StepWhy.NoChestRoom (both tidyOnly=true and false)
        var fullOnly = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 0 },
        };
        StoreRouteScene.AIShare.Reset(1000, 10, fullOnly, (_, __, ___, ____) => roles);
        var st = new PlanStep("store", "TinSword", 1, "chest:4,-7", slot: 16);
        string kTidyFull = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipTidyFull, out StepWhy whyTidyFull, tidyOnly: true);
        string kDepFull = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipDepFull, out StepWhy whyDepFull, tidyOnly: false);
        Check(kTidyFull == null && skipTidyFull && whyTidyFull == StepWhy.NoChestRoom
            && kDepFull == null && skipDepFull && whyDepFull == StepWhy.NoChestRoom,
            $"2a: full chest without alternative sets skipNoAlt with NoChestRoom (tidy={skipTidyFull}/{whyTidyFull}, dep={skipDepFull}/{whyDepFull})");

        // 2b: Full chest with an alternative chest with room -> repicks to alternative
        var fullWithAlt = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 0 },
            new SortChest { Key = "c2", X = 6, Y = -7, Opened = true, Live = true, Slots = 18, Free = 2 },
        };
        StoreRouteScene.AIShare.Reset(1000, 11, fullWithAlt, (_, __, ___, ____) => roles);
        string kAlt = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out int cntAlt, out bool skipAlt, out StepWhy whyAlt, tidyOnly: true);
        Check(kAlt == "chest:6,-7" && cntAlt == 1 && !skipAlt && whyAlt == StepWhy.None,
            $"2b: full chest with free alternative repicks cleanly (key={kAlt}, count={cntAlt}, skip={skipAlt})");

        // 2c: Way-blocked chest WITH room: tidyOnly=true without healthy alt keeps trying (skipNoAlt=false); tidyOnly=false skips with ChestNoWay
        var wayRows = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 2 },
        };
        StoreRouteScene.AIShare.Reset(1000, 12, wayRows, (_, __, ___, ____) => roles);
        StoreRouteScene.AIWayLayer.Memory.ChestRankFn = t => t.x == 4 && t.y == -7 ? 1 : 0;
        string kTidyWay = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipTidyWay, out StepWhy whyTidyWay, tidyOnly: true);
        string kDepWay = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipDepWay, out StepWhy whyDepWay, tidyOnly: false);
        Check(kTidyWay == null && !skipTidyWay && whyTidyWay == StepWhy.None
            && kDepWay == null && skipDepWay && whyDepWay == StepWhy.ChestNoWay,
            $"2c: way-blocked chest with room preserves tidy retry policy while deposit skips with ChestNoWay (tidy={skipTidyWay}/{whyTidyWay}, dep={skipDepWay}/{whyDepWay})");

        // 2d: Way-blocked chest WITH room + healthy alternative -> tidyOnly=true repicks to healthy alt
        var wayWithHealthy = new List<SortChest>
        {
            new SortChest { Key = "c1", X = 4, Y = -7, Opened = true, Live = true, Slots = 18, Free = 2 },
            new SortChest { Key = "c2", X = 6, Y = -7, Opened = true, Live = true, Slots = 18, Free = 2 },
        };
        StoreRouteScene.AIShare.Reset(1000, 13, wayWithHealthy, (_, __, ___, ____) => roles);
        StoreRouteScene.AIWayLayer.Memory.ChestRankFn = t => t.x == 4 && t.y == -7 ? 1 : 0;
        string kTidyHealthy = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipTidyHealthy, out StepWhy whyTidyHealthy, tidyOnly: true);
        Check(kTidyHealthy == "chest:6,-7" && !skipTidyHealthy && whyTidyHealthy == StepWhy.None,
            $"2d: way-blocked tidy chest repicks to healthy alternative ({kTidyHealthy})");

        // 2e: AIStepResult SoftFail classifies StepWhy.NoChestRoom and StepWhy.ChestNoWay
        var rFull = AIStepResult.Decide(new StepEndIn { Path = StepPath.SoftFail, Why = StepWhy.NoChestRoom, Step = "store TinSword 1 chest:4,-7 slot=16 (code:tidy)", Source = "llm:1", GoalDo = "store", Detail = "정리 건너뜀 — 상자 chest:4,-7 자리 부족으로 대체 상자 없음" });
        var rWay = AIStepResult.Decide(new StepEndIn { Path = StepPath.SoftFail, Why = StepWhy.ChestNoWay, Step = "store TinSword 1 chest:4,-7 (code:deposit)", Source = "llm:1", GoalDo = "store", Detail = "공용 맡기기 건너뜀 — 상자 chest:4,-7 접근 실패 기록으로 대체 상자 없음" });
        Check(rFull.Handling == StepHandling.SoftSkipped && rFull.GoesOn && rFull.Cls == "no_place"
            && rWay.Handling == StepHandling.SoftSkipped && rWay.GoesOn && rWay.Cls == "chest_no_way",
            $"2e: SoftFail maps StepWhy to exact cls (full={rFull.Cls}, way={rWay.Cls})");

        // 2f (R-2): Vanished chest (not in live base table) with no alternative skips as ChestUnknown, not NoChestRoom
        var otherFullRows = new List<SortChest>
        {
            new SortChest { Key = "c2", X = 6, Y = -7, Opened = true, Live = true, Slots = 18, Free = 0 },
        };
        StoreRouteScene.AIShare.Reset(1000, 14, otherFullRows, (_, __, ___, ____) => roles);
        string kGone = StoreRouteScene.AIShare.CodeStoreRepick(server, default, st, out _, out bool skipGone, out StepWhy whyGone, tidyOnly: true);
        Check(kGone == null && skipGone && whyGone == StepWhy.ChestUnknown,
            $"2f: vanished chest without alternative skips as ChestUnknown rather than NoChestRoom (skip={skipGone}, why={whyGone})");
    }

    static void WiringChecks()
    {
        string features = Src("AIGoalFeatures.cs");
        string planner = Src("AIPlanner.cs");
        string plannerShare = Src("AIPlanner.Share.cs");
        string plannerRoute = Src("AIPlanner.StoreRoute.cs");
        string unusedMove = Src("AIPlanner.UnusedMove.cs");
        string shareUnused = Src("AIShare.Unused.cs");

        Check(!features.Contains("AIInventory.Candidates("),
            "4a: AIGoalFeatures no longer publishes legacy AIInventory.Candidates for slot-bound store/take");
        Check(planner.Contains("if (DeferForIdleDeposit(server, player))")
            && planner.Contains("if (PrepareDeferredCurrentStep(server, player)) StartCurrentStep(server, player, now);")
            && plannerShare.Contains("UMove.Steps.Remove(st);")
            && plannerRoute.Contains("out StepWhy skipWhy")
            && plannerRoute.Contains("SoftSkip(server, player, st, kind, why, skipWhy);")
            && unusedMove.Contains("AIShare.UnusedTakeSpare(mainId, rows, roles, reserve)")
            && shareUnused.Contains("AIUnusedMove.PickSpare(rows, roles, reserve)"),
            "4b: planner defers ShareSetFront during IDLE deposit, UnusedTakeSpare passes reserve, SoftSide cleans UMove.Steps, and CodeStoreRecheck forwards StepWhy");
    }
}
