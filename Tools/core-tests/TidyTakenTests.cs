// 사용자 결정 D-K5b (2026-11-15, 기지자원동기화 live-k5/cause.md 3-1 · 3-3 · 3-4 (나)): the T1 tidy keeps in the bag what this plan's
// take steps took out (the host's ask or the member's own); more of the item than that, and a material no take of the plan brought,
// is tidied as before (5-2 '남는 자원'). The scene of K5 R / S3a: 'take CopperBar 2 chest:…' the last step, at the main base.
using System.Collections.Generic;

public static class TidyTakenTests
{
    static string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));

    public static void Run()
    {
        ExplicitRequest();
        ExplicitNeeds();
        LaterCookPlaceSlot();
        ExplicitStart();
        // the plan of the R scene: one take, ended well (the last step) at the main base → T1 runs
        var ended = new List<PlanStep> { new PlanStep("take", "CopperBar", 2, "chest:-92,32") };
        var queue = new AIPlanQueue(); queue.Set("host", ended);
        var taken = TidyBagNeeds.Taken(queue, true);
        int Took(string it) => taken.TryGetValue(it, out int n) ? n : 0;
        bool t1 = AIPlanShare.T1(true, false, true, "");
        var none = new List<PlanStep>();
        var needs = new TidyBagNeeds(none, null, taken);
        TidyItem Item(string it, int bag) => needs.Row(it, ShareKind.Material, bag, 0, out _);

        // the bag holds just what was taken: nothing to tidy (before D-K5b: store CopperBar keep=0, Put 2 — the loop of R / S3a)
        var p1 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 2) }, null);
        var before = AIShareRules.TidyPlan(new List<TidyItem> { new TidyItem { Item = "CopperBar", Kind = ShareKind.Material, Bag = 2, PlanNeed = AIShareRules.PlanNeed("CopperBar", 0, none) } }, null);
        Program.Check(t1 && Took("CopperBar") == 2 && p1.Count == 0 && Txt(before) == "CopperBar:2/keep0",
            $"TIDYT-1. T1 after 'take CopperBar 2': the 2 taken stay in the bag (Put 0; without the taken count: {Txt(before)})");
        // more in the bag than was taken: the rest is tidied, the taken kept (keep=2)
        var p2 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 5) }, null);
        Program.Check(Txt(p2) == "CopperBar:3/keep2", $"TIDYT-2. took 2, bag 5: Put 3, keep 2 ({Txt(p2)})");
        // a material the plan did not take (OFF's Wood): tidied as now
        var p3 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 2), Item("Wood", 7) }, null);
        Program.Check(Txt(p3) == "Wood:7/keep0", $"TIDYT-3. Wood no take brought: Put 7 as before; CopperBar kept ({Txt(p3)})");

        // PlanTaken: chest takes only (smelt / cook take are not), summed per item, a count left out is 1; T2's plan need unchanged
        var mixed = AIShareRules.PlanTaken(new List<PlanStep> {
            new PlanStep("take", "Wood", 4, "chest:InventoryChest@-76,38"), new PlanStep("craft", "WoodenWorkBench", 1), new PlanStep("take", "Wood", 3),
            new PlanStep("take", "Fiber", 0), new PlanStep("smelt", "CopperBar", 2, "station:Furnace@0,0", mode: "take"), new PlanStep("cook", null, 2, "pot:CookingPot@3,4", mode: "take"), null });
        Program.Check(mixed.Count == 2 && mixed["Wood"] == 7 && mixed["Fiber"] == 1 && !mixed.ContainsKey("CopperBar") && AIShareRules.PlanTaken(null).Count == 0
            && AIShareRules.PlanNeed("Wood", 4, new List<PlanStep> { new PlanStep("gather", "Wood", 40) }) == 40 && AIShareRules.PlanNeed("Wood", 0, none, 3) == 3 && AIShareRules.PlanNeed("Wood", 0, none, -2) == 0,
            "TIDYT-taken. PlanTaken: the take steps' counts by item (Wood 4 + 3, Fiber count left out → 1), no smelt / cook take; PlanNeed with no taken as before, taken added");

        Program.Check(TidyBagNeeds.Taken(queue, false).Count == 0 && queue.Current == ended[0],
            "T2 protects only finished takes. Including the current take at step completion leaves the queue unchanged");
        var walk = new ShareWalk(); walk.LaterBagUse["Wood"] = 9; walk.UnknownNeed.Add("Furnace");
        var rest = new List<PlanStep> { new PlanStep("gather", "Wood", 7) };
        var fromWalk = new TidyBagNeeds(rest, walk, mixed);
        var wood = fromWalk.Row("Wood", ShareKind.Material, 30, 2, out int got);
        var furnace = fromWalk.Row("Furnace", ShareKind.Station, 1, 0, out _);
        var fromEnd = new TidyBagNeeds(null, null, null);
        Program.Check(got == 7 && wood.PlanNeed == 16 && wood.Bag == 30 && wood.Owed == 2 && !wood.NeedUnknown && furnace.NeedUnknown
            && !fromEnd.Row("Furnace", ShareKind.Station, 1, 0, out _).NeedUnknown,
            "A matching walk supplies later use and unknown costs. A completed plan has no later needs");
    }

    static void ExplicitRequest()
    {
        var parsed = AIPlanProtocol.Read("{\"answer\":{\"decision\":\"set\",\"goal\":{\"do\":\"store\"},\"plan\":["
            + "{\"do\":\"store\",\"where\":\"base:main\"},{\"do\":\"store\",\"where\":\"base\"},{\"do\":\"store\",\"item\":\"none\"},"
            + "{\"do\":\"store\",\"count\":0},{\"do\":\"store\",\"slot\":0},{\"do\":\"store\",\"keep\":0},"
            + "{\"do\":\"store\",\"item\":\"Wood\"},{\"do\":\"store\",\"where\":\"chest:1,1\"}]}}").Answer;
        var goal = new PlanStep(parsed.GoalDo, parsed.GoalItem, parsed.GoalCount, parsed.GoalWhere, parsed.GoalKeep, parsed.GoalSlot);
        var inputs = parsed.Plan;
        Program.Check(AIInventoryGoalForm.IsTidy(goal) && inputs.FindAll(AIInventoryGoalForm.IsTidy).Count == 3
            && AIStoreRoute.Mark(inputs, _ => ChestSortScope.Full) == 5 && !inputs[0].StoreRoute && !inputs[1].StoreRoute && !inputs[2].StoreRoute
            && inputs[3].Count == 0 && inputs[3].StoreRoute && inputs[4].Slot == 0 && inputs[5].Keep == 0,
            "TIDYT request: bare store, base, or base:main with no selectors bypass role expansion");
        var queue = new AIPlanQueue();
        var next = new PlanStep("use", "Mushroom", 1);
        var rows = new[] { new PlanStep("store", "Wood", 0, "chest:1,1", keep: 3), new PlanStep("store", "Torch", 0, "chest:1,1", keep: 0) };
        queue.Set("llm:test", new[] { new PlanStep("home", null, -1), goal, next });
        bool notYet = !queue.ReplaceTidy(goal, rows);
        queue.Advance();
        bool expanded = queue.ReplaceTidy(goal, rows);
        queue.Hold(null, 1f);
        queue.ResumeHeld();
        Program.Check(notYet && expanded && queue.Index == 1 && queue.Current == rows[0] && queue.RestartStep == rows[0]
            && !queue.ReplaceTidy(goal, rows) && queue.Count == 4 && queue.KindOf(rows[0]) == AIPlanCode.Tidy
            && queue.Advance() == rows[1] && queue.Advance() == next && !queue.HasNext,
            "TIDYT queue: one replacement at the current index, no repeat on resume, then the original use");
        queue.Set("llm:finish", new[] { goal });
        Program.Check(queue.ReplaceTidy(goal, rows) && queue.Advance() == rows[1] && !queue.HasNext && queue.Advance() == null && !queue.Active,
            "TIDYT queue: the last store ends the plan after the last expanded row");
    }

    static void ExplicitNeeds()
    {
        var rest = new List<PlanStep> {
            new PlanStep("use", "mushroom", -1), new PlanStep("craft", "Soup", 1), new PlanStep("use", "Mushroom", 1),
            new PlanStep("use", "Mushroom", 2), new PlanStep("use", "Mushroom", 0), new PlanStep("use", "Potion", 1, slot: 4),
            new PlanStep("store", "Wood", 2), new PlanStep("store", null, -1)
        };
        var world = new PlanWorld();
        world.BagMaterial["Mushroom"] = world.BagTotal["Mushroom"] = 16;
        world.Craft = (item, where) => new PlanCraftCost { Costs = new List<(string, int)> { ("Mushroom", 3) } };
        var walk = AIPlanMaterials.Walk(rest, world).ShareWalk;
        int before = walk.LaterBagUse["Mushroom"];
        TidyBagNeeds.ProtectLater(rest, walk, s => s.Item == "mushroom" ? "Mushroom" : s.Item, () => new string[0]);
        var needs = new TidyBagNeeds(rest, walk, new Dictionary<string, int> { ["Mushroom"] = 2 });
        var food = needs.Row("Mushroom", ShareKind.Food, 16, 1, out _);
        food.Lock = 1;
        var puts = AIShareRules.TidyPlan(new[] { food, needs.Row("Wood", ShareKind.Material, 7, 0, out _),
            needs.Row("Potion", ShareKind.Material, 4, 0, out _) }, null);
        Program.Check(before == 3 && walk.LaterBagUse["Mushroom"] == 7 && puts.Count == 1 && puts[0].Put == 5
            && puts[0].Keep == 11 && puts[0].KeepFrom(20) == 15 && puts[0].KeepFrom(12) == 11,
            "TIDYT needs: valid uses (including multi-count, ignoring count=0) plus craft, take, lock, owed and carried amounts. Preserve slotted use and later store in full");
        var wall = new TidyItem { Item = "Dirt", Kind = ShareKind.Block, Bag = 250 };
        int tidy = AIShareRules.TidyPlan(new[] { wall }, null)[0].Put;
        wall.Lock = 200;
        Program.Check(tidy == 250 && AIShareRules.TidyPlan(new[] { wall }, null)[0].Put == 50, "TIDYT walls: all of them unless locked");

        // Saturating addition guards LaterBagUse, PlanTaken, and PlanNeed against int overflow.
        var bigWalk = new ShareWalk();
        bigWalk.LaterBagUse["Mushroom"] = int.MaxValue - 1;
        var bigUse = new List<PlanStep> { new PlanStep("use", "Mushroom", 10), new PlanStep("use", "Mushroom", int.MaxValue) };
        TidyBagNeeds.ProtectLater(bigUse, bigWalk, s => s.Item, () => new string[0]);
        var bigTaken = AIShareRules.PlanTaken(new List<PlanStep> { new PlanStep("take", "Wood", int.MaxValue), new PlanStep("take", "Wood", 5) });
        int bigPlanNeed = AIShareRules.PlanNeed("Mushroom", int.MaxValue, new List<PlanStep> { new PlanStep("gather", "Mushroom", 10) }, 5);
        Program.Check(bigWalk.LaterBagUse["Mushroom"] == int.MaxValue && bigTaken["Wood"] == int.MaxValue && bigPlanNeed == int.MaxValue,
            "TIDYT overflow: ProtectLater, PlanTaken, and PlanNeed saturate at int.MaxValue instead of wrapping negative");
    }

    // a bare store in front of the step: what each bag item puts in
    static void LaterCookPlaceSlot()
    {
        var bag = new SortedDictionary<string, int>(System.StringComparer.Ordinal) { ["GlowingTulipFlower"] = 4, ["HeartBerry"] = 6, ["Mushroom"] = 3, ["WallDirtBlock"] = 50, ["Wood"] = 9 };
        var cookable = new[] { "GlowingTulipFlower", "HeartBerry", "Mushroom" };
        string Puts(out PlanWalkResult walk, params PlanStep[] later)
        {
            var world = new PlanWorld();
            foreach (var kv in bag) world.BagMaterial[kv.Key] = world.BagTotal[kv.Key] = kv.Value;
            walk = AIPlanMaterials.Walk(later, world);
            TidyBagNeeds.ProtectLater(later, walk.ShareWalk, s => AIInventoryGoalForm.NoItem(s.Item) ? s.Slot == 4 ? "Wood" : null : s.Item, () => cookable);
            var needs = new TidyBagNeeds(later, walk.ShareWalk, null); var rows = new List<TidyItem>();
            foreach (var kv in bag) rows.Add(needs.Row(kv.Key, kv.Key == "WallDirtBlock" ? ShareKind.Block : ShareKind.Food, kv.Value, 0, out _));
            return string.Join(",", AIShareRules.TidyPlan(rows, null).ConvertAll(x => x.Item + ":" + x.Put));
        }
        PlanStep Cook(string mode, string item, string second = null) => new PlanStep("cook", item, -1, mode: mode, second: second);
        const string All = "GlowingTulipFlower:4,HeartBerry:6,Mushroom:3,WallDirtBlock:50,Wood:9", NoCookable = "WallDirtBlock:50,Wood:9";
        // store base → cook put item=HeartBerry second=GlowingTulipFlower
        string pair = Puts(out _, Cook("put", "HeartBerry", "GlowingTulipFlower"));
        Program.Check(pair == "Mushroom:3,WallDirtBlock:50,Wood:9", "TIDYT cook: both named ingredients of a later cook stay in the bag: " + pair);
        string one = Puts(out _, Cook("put", "HeartBerry")), none = Puts(out _, Cook("put", null)), any = Puts(out _, Cook(null, null)), fill = Puts(out _, Cook("fill", null));
        string fillNamed = Puts(out _, Cook("fill", "HeartBerry")), take = Puts(out _, Cook("take", null), Cook("wait", null));
        Program.Check(one == NoCookable && none == NoCookable && any == NoCookable && fill == NoCookable && fillNamed == "GlowingTulipFlower:4,Mushroom:3,WallDirtBlock:50,Wood:9" && take == All,
            $"TIDYT cook: an ingredient the step picks itself keeps every ingredient; a named fill keeps its own, take and wait none ({one} | {fillNamed} | {take})");
        string line = Puts(out var lineWalk, new PlanStep("place", "WallDirtBlock", -1, "line:0,0,11,0")), rect = Puts(out _, new PlanStep("place", "WallDirtBlock", -1, "rect:3,3,1,1"));
        string wide = Puts(out var wideWalk, new PlanStep("place", "WallDirtBlock", -1, "rect:0,0,9,9")), tile = Puts(out _, new PlanStep("place", "WallDirtBlock", -1, "tile:1,1"));
        Program.Check(line.Contains("WallDirtBlock:38") && rect.Contains("WallDirtBlock:41") && !wide.Contains("WallDirtBlock") && tile.Contains("WallDirtBlock:49") && !lineWalk.Short && !wideWalk.Short,
            $"TIDYT place: a line / rect keeps one a tile (12, 9, all 50 for 100 tiles), a tile one; no shortage is told for it ({line} | {rect} | {wide} | {tile})");
        string slot = Puts(out _, new PlanStep("store", null, -1, "chest:5,0", slot: 4)), empty = Puts(out _, new PlanStep("store", null, -1, "chest:5,0", slot: 7));
        Program.Check(slot == "GlowingTulipFlower:4,HeartBerry:6,Mushroom:3,WallDirtBlock:50" && empty == All, $"TIDYT slot: a later store of a slot keeps the item in it ({slot}); an empty slot keeps nothing");
    }

    static void ExplicitStart()
    {
        string Start(string scenario) => PlannerStartScene.Run("current", "tidy-" + scenario);
        Program.Check(Start("empty") == "chest- tidy pass" && Start("way") == "chest- tidy blocked-ChestNoWay-True"
            && Start("unknown") == "chest- tidy blocked-ChestUnknown-False" && Start("full") == "chest- tidy blocked-NoChestRoom-False"
            && Start("read") == "chest- tidy blocked-ChestUnknown-False" && Start("replaced") == "chest- tidy replace blocked-ChestUnknown-False",
            "TIDYT start: empty passes, all blocked or unreadable stops before installing any goal");
        string expanded = "chest- tidy replace route-Wood owed-Wood check-Wood-dirty goal-Wood";
        Program.Check(Start("part") == expanded && Start("base") == expanded && PlannerStartScene.Run("next", "tidy-ok") == "advance share defer- " + expanded
            && !Start("code").Contains(" tidy ") && !Start("host").Contains(" tidy "),
            "TIDYT start: available rows (including where=base) run through the ordinary gates after a prior return. Code and host steps bypass tidy");
        string eventText = AIReportEvents.RenderEvent(EventRecord.StorageTidyNoChest("Wood", 3, null, reason: "Wood 3개 — 상자 접근 실패"), 0, 0);
        string tidySrc = BagTidyTests.Src("AIShare.Tidy.cs");
        string unusedSrc = BagTidyTests.Src("AIPlanner.UnusedMove.cs");
        string storeRouteSrc = BagTidyTests.Src("AIShare.StoreRoute.cs");
        var combined = ChestBlock.Combine(new[] {
            ChestBlock.FromErrand(ErrandFailKind.ChestFull, "CopperBar 10개 정리 — 자리 없음"),
            ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "Wood 20개 정리 — 가는 길 막힘"),
            ChestBlock.FromErrand(ErrandFailKind.ChestFull, "CopperSword 가방 칸 7 — [안 씀] 상자에 남은 자리 없음"),
        });
        var overlapBases = new[] { new ShareBase("base", true, 0, 0), new ShareBase("tile:30,0", false, 30, 0) };
        Program.Check(eventText.Contains("Wood 3개 — 상자 접근 실패") && eventText.Contains("가방에 둠")
            && combined != null && combined.Kind == StepWhy.ChestNoWay && combined.MoveBlocked
            && combined.Words.Contains("CopperBar 10개 정리") && combined.Words.Contains("Wood 20개 정리")
            && combined.Words.Contains("CopperSword 가방 칸 7")
            && tidySrc.Contains("missed.Add(EventRecord.StorageTidyNoChest(t.Item, left, AIShareBases.WordOf(SharedBases(), main), reason: why));")
            && tidySrc.Contains("block = ChestBlock.Combine(missedBlocks);")
            && tidySrc.Contains("if (res.Count > 0)") && tidySrc.Contains("emitWaiting?.Invoke();")
            && unusedSrc.Contains("missedEvents.Add(EventRecord.StorageTidyNoChest(p?.Item, p == null ? 0 : 1, null, reason: reason.Words));")
            && unusedSrc.Contains("emitWaiting = () =>") && !unusedSrc.Contains("if (missedEvents != null)")
            && AIShareBases.InBase(overlapBases[0], 17, 0) && AIShareBases.IndexAt(overlapBases, 17, 0) == 1
            && storeRouteSrc.Contains("if (tidyOnly)") && storeRouteSrc.Contains("b = AIShareBases.Main(SharedBases());"),
            "TIDYT total/partial & main-base repick: total failure preserves all item/gear reasons in one combined block with 0 tidy/unused events; tidyOnly repick stays in main base across overlap boundary");
    }
}
