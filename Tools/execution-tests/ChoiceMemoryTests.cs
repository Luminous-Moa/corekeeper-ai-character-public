// The candidate the build offers (AICandidate, extracted from AIDecisions.cs by run.ps1) and what the failure memory reads of it.
// CT1: a candidate knows whether it was given a place — none for continue, a tile given at (3,4) or at (0,0) is one.
// The goal chest's direct errand (the real choice surface, AIBrain.InventoryChoiceSurface): the chest the store / take named is
// never left out by its failures — they are said on it; its chest's walk failures are found by the chest's cell, its acts that
// failed by the errand's what, chest and item (a goal set again with another count is the same errand).
using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class ChoiceMemoryTests
{
    public static void Run(Action<bool, string> check)
    {
        var cont = new AICandidate { kind = "continue", key = "dig:5,6" };
        var dig = new AICandidate { kind = "dig", key = "dig:3,4", tile = new int2(3, 4) };
        var origin = new AICandidate { kind = "mine", key = "mine:0,0", tile = default };
        check(!cont.hasTile && dig.hasTile && dig.tile.x == 3 && dig.tile.y == 4 && origin.hasTile && origin.tile.x == 0,
            $"CT1 a candidate's place: continue none ({cont.hasTile}), a tile (3,4) given ({dig.hasTile}), a tile (0,0) given ({origin.hasTile})");
        DirectErrand(check);
        DesignatedChoiceMemory(check);
        StoredChestPrep(check);
        StoredChestPlaced(check);
        SlotStoreFullAndIdleDeposit(check);
    }

    // ● the chest the preparation took out is placed: two full base chests, the chest stored in (42,2). Its take frees one slot there and
    // the store's errand puts the goal's new item into it. One new item and nothing else to put: the goal ends there, the chest stays in
    // the bag. At the next store goal the place check finds room for the rest of its want (food on a stack) and skips — the marked chest is
    // placed all the same (AIChestSort.PrepPlaceGo), the ① rules' store step places it, not '넣을 상자 없음'. Two new items: the check still
    // goes (the second has no room) — as it did. Placed (Clear) or put back (Seen with none in the bag), another chest of the item that
    // comes later is not marked; nor a take of another key, one offered under another goal, another world; an empty chest in the base:
    // as the check says
    static void StoredChestPlaced(Action<bool, string> check)
    {
        const string takeKey = "take:86582:InventoryChest", chest = "InventoryChest", world = "w1";
        SortChest Chest(string key, int free, params (string item, int n)[] items)
        {
            var c = new SortChest { Key = key, Slots = 18, Free = free };
            foreach (var (item, n) in items) c.Items[item] = n;
            return c;
        }
        ChestWant W(string item, int g, int n, int stack) => new ChestWant { Item = item, Group = g, N = n, Stack = stack };
        ChestPlaceDecision Judge(List<SortChest> rows, params ChestWant[] want) => AIChestSort.PlaceAllowed(new ChestPlaceFacts
            { IsChest = true, InBase = true, TableLive = true, BaseId = "base", Count = 1, Chests = rows, Want = new List<ChestWant>(want) });
        var food = W("Mushroom", ChestGroup.Food, 1, 999);
        SortChest Home() => Chest("chest:InventoryChest@2,-12", 0, ("Mushroom", 3), ("Wood", 999));
        // before the take: the stored chest's chest full, the new item has no room — the take line is offered (the check goes)
        var before = Judge(new List<SortChest> { Home(), Chest("chest:InventoryChest@42,2", 0, ("InventoryChest", 1), ("CopperOre", 999)) }, W("WallStoneBricksBlock", ChestGroup.Block, 5, 999), food);
        object goal = new object(), nextGoal = new object();
        PrepChestMark Taken()
        {
            var m = new PrepChestMark();
            m.Offered(goal, takeKey);
            m.Took(goal, takeKey, chest, 1, world);
            return m;
        }
        var mark = Taken();
        // non-empty <70% chest (Empty == 0): PlaceAllowed skips, yet the marked prep chest is still placed via PrepPlaceGo
        var partial = new List<SortChest> { Home(), Chest("chest:InventoryChest@42,2", 9, ("WallStoneBricksBlock", 5), ("CopperOre", 999)) };
        var one = Judge(partial, food);
        bool oneGo = AIChestSort.PrepPlaceGo(one, mark.For(chest, 1, world));
        // all full (>=70%): PlaceAllowed allows directly
        var full = new List<SortChest> { Home(), Chest("chest:InventoryChest@42,2", 0, ("WallStoneBricksBlock", 5), ("CopperOre", 999)) };
        var two = Judge(full, W("ScarletOre", ChestGroup.Mineral, 5, 999), food);
        bool twoGo = AIChestSort.PrepPlaceGo(two, mark.For(chest, 1, world)), twoUnmarked = AIChestSort.PrepPlaceGo(two, false);
        // placed: the mark goes, another chest of the item later is not marked; put back (none in the bag seen), then one more: not marked
        var placedMark = Taken(); placedMark.Clear();
        var putBack = Taken(); putBack.Seen(chest, 0);
        var putBack2 = Taken(); bool gone = !putBack2.For(chest, 0, world) && !putBack2.For(chest, 1, world);
        var otherGoal = new PrepChestMark(); otherGoal.Offered(nextGoal, takeKey); otherGoal.Took(goal, takeKey, chest, 1, world);
        var otherKey = new PrepChestMark(); otherKey.Offered(goal, takeKey); otherKey.Took(goal, "take:9:InventoryChest", chest, 1, world);
        bool notMarked = !placedMark.For(chest, 1, world) && !putBack.For(chest, 1, world) && gone && !mark.For("WoodenWorkBench", 1, world) && !mark.For(chest, 1, "w2")
                         && !otherGoal.For(chest, 1, world) && !otherKey.For(chest, 1, world) && !placedMark.Set && !otherKey.Set;
        // an empty chest in the base: no chest placed (the items go there)
        var withEmpty = Judge(new List<SortChest> { Home(), Chest("chest:InventoryChest@5,-11", 18) }, food);
        bool emptyGo = AIChestSort.PrepPlaceGo(withEmpty, true);
        // the ① rules' store step (the next goal) with the place row the line gives (and without it)
        CraftRow Row(string kind, string key) => new CraftRow { Kind = kind, Key = key, ExKey = key, Role = CraftScriptState.StorePrepRow(kind, true) ? CraftRole.ChestPrep : "" };
        CraftFacts Store() => new CraftFacts { Step = GoalKind.Store, Now = 1f, StepKey = "s2", Hp = 100, MaxHp = 100, Hunger = 80 };
        var placeRows = new List<CraftRow> { Row("place", "place:InventoryChest@36,4") };
        var placed = new CraftScriptState(1).Decide(oneGo ? placeRows : new List<CraftRow>(), Store(), CraftScriptParams.Default);
        check(before.Checked && before.Allow && one.Checked && !one.Allow && one.Empty == 0 && one.Log.StartsWith("CHEST-SKIP") && oneGo
              && !placed.Blocked && placed.Rule == "C6-상자준비" && placed.Index == 0
              && two.Checked && two.Allow && twoGo && twoUnmarked && notMarked && withEmpty.Checked && !withEmpty.Allow && withEmpty.Empty == 1 && !emptyGo,
            $"● the chest the preparation took out: one new item, the goal ended with it in the bag — at the next store the check '{one.Log}' skips, the marked chest is placed ({oneGo}; {placed.Rule}, blocked {placed.Blocked} '{placed.BlockedWhy}'); two — '{two.Log}' as before ({twoGo}/{twoUnmarked}); placed / put back / not that take / another world: not marked ({notMarked}); an empty chest in the base: not placed ({emptyGo})");
    }

    // ● a store with no chest to put into, a chest stored in a base chest in view: the build's take of it (AIBase, labelled
    // AIChestSort.StoredChestTakeLabel) passes the real bag surface — the other flat take rows do not — and the ① rules' store step takes
    // it as its chest preparation. Without a row or evidence, the cause remains unknown.
    static void StoredChestPrep(Action<bool, string> check)
    {
        Harness.Reset();
        const string stored = "take:86582:InventoryChest", material = "take:9:CopperOre";
        var ordinary = new List<AICandidate>
        {
            new AICandidate { kind = "take", key = stored, progress = true, targetLabel = AIChestSort.StoredChestTakeLabel },
            new AICandidate { kind = "take", key = material, progress = true },
        };
        var shown = AIBrain.Surface(Harness.World, Harness.Player, new AIObservation(), ordinary);
        var rows = shown.ConvertAll(c => new CraftRow { Kind = c.kind, Key = c.key, ExKey = c.key, Role = CraftScriptState.StorePrepRow(c.kind, c.progress) ? CraftRole.ChestPrep : "" });
        CraftFacts Store() => new CraftFacts { Step = GoalKind.Store, Now = 1f, StepKey = "s1", Hp = 100, MaxHp = 100, Hunger = 80 };
        var p = new CraftScriptState(1).Decide(rows, Store(), CraftScriptParams.Default);
        var none = new CraftScriptState(1).Decide(new List<CraftRow>(), Store(), CraftScriptParams.Default);
        check(shown.Exists(c => c.key == stored) && !shown.Exists(c => c.key == material) && !p.Blocked && p.Rule == "C6-상자준비" && p.Index >= 0 && rows[p.Index].Key == stored
              && none.Blocked && none.BlockedKind == StepWhy.ChestUnknown && !none.MoveBlocked && none.BlockedWhy == "상자 조작이 막힌 원인 미확인",
            $"● stored chest take: the labelled take passes the bag surface (the material take does not: {string.Join(" ", shown.ConvertAll(c => c.key))}); the store step takes it ({p.Rule} {(p.Index >= 0 ? rows[p.Index].Key : "-")}, blocked {p.Blocked}); without it: '{none.BlockedWhy}'");
        AIInventoryMenu.ResetForTest();

        foreach (var reason in new[] { new ChestBlock(StepWhy.BagNoRoom, "가방 자리 없음"),
            new ChestBlock(StepWhy.NotInChest, "꺼낼 품목 없음"), new ChestBlock(StepWhy.ChestNoWay, "길 없음", true) })
        {
            Harness.Reset();
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Take, ObjectID.Wood, "Wood", 2, "llm:take#1");
            // Self-defence advances the brain's revision without replacing the goal.
            AIBrain.Revision++;
            var blocks = new ChestBlocks();
            bool empty = reason.Kind == StepWhy.NotInChest;
            blocks.Note(1, 2, "Wood", empty ? 0 : 12, empty ? 0 : 6, 0, true, reason);
            AIBrain.PickCraftDirectForTest(1f, new List<AICandidate>(), blocks: blocks);
            var blocked = AIBrain.LastCraftDecisionForTest;
            check(AIBrain.Revision != AIGoals.GoalRevision && blocked?.BlockedKind == reason.Kind && blocked.Blocked
                  && blocked.MoveBlocked == reason.MoveBlocked && blocked.BlockedWhy.Contains(reason.Words)
                  && (empty ? blocked.BlockedWhy.Contains("재고 0개") :
                      blocked.BlockedWhy.Contains("12개") && blocked.BlockedWhy.Contains("내 몫 6개")),
                $"take after self-defence retains {reason.Kind} and observed stock ('{blocked?.BlockedWhy}')");
        }
    }

    // ● the direct errand: two walk failures of the goal's chest across two goals (the entrance notes them at the chest's cell) — the
    // errand stays with 'failed twice' said; two 'not all went in' failures of the same errand with another count left — one record
    static void DirectErrand(Action<bool, string> check)
    {
        Harness.Reset();
        string k5 = "inventory:errand_store:2,-12:7:0:18:5", k3 = "inventory:errand_store:2,-12:7:0:18:3";
        var mem = AIWayLayer.Memory.Mem; var me = AIWayLayer.Memory.Here();
        void Walk(string key) => mem.Note(WayPlace.Tile(2, -12, 0f, false, key), WayReason.Failed, WayNotes.Shape("기억한 상자 chest:2,-12로 가지 못함: 길 막힘"), new WayEvidence { Blocks = "기억한 상자 chest:2,-12로 가지 못함: 길 막힘" }, WayNotes.ActOther, "실패: 길 막힘", me.Now, me.Unix);
        Walk(k5); Walk(k3);
        List<AICandidate> Surface(string key)
        {
            AIInventoryMenu.ChestErrandHook = (_, __, ___, ____) => new AICandidate { kind = "inventory", key = key, inventory = new AIInventoryMove { mode = "errand_store" } };
            return AIBrain.Surface(Harness.World, Harness.Player, new AIObservation(), new List<AICandidate>());
        }
        var walked = Surface(k3).Find(c => c.key == k3);
        var walkedAsk = AIWayLayer.Choices.AskNamed("inventory", k3);
        Harness.Reset(); mem = AIWayLayer.Memory.Mem; me = AIWayLayer.Memory.Here();
        void Act(string key) => mem.Note(WayNotes.PlaceOfEnd(new WalkEnd { Status = WalkEndStatus.Failed, ChoiceKey = key, RunKey = key }, act: true), WayReason.ActFailed, WayNotes.Shape("다 들어가지 않음"), new WayEvidence { Blocks = "열어 보니 CopperBar 5개가 다 들어가지 않음" }, WayNotes.ActOther, "실패: 다 들어가지 않음", me.Now, me.Unix);
        Act(k5); Act(k3);
        var acted = Surface(k3).Find(c => c.key == k3);
        var actedAsk = AIWayLayer.Choices.AskNamed("inventory", k3);
        check(walked != null && walkedAsk.Kind == WayVerdictKind.UseWithFact && walkedAsk.Rec != null && walkedAsk.Rec.Count == 2
              && acted != null && actedAsk.Kind == WayVerdictKind.UseWithFact && actedAsk.Rec != null && actedAsk.Rec.Count == 2,
            $"● direct errand: the goal chest's errand stays after two walk failures (asked as named: {walkedAsk.Kind}, failures {walkedAsk.Rec?.Count}); two acts failed with another count are one record ({actedAsk.Kind}, failures {actedAsk.Rec?.Count})");
        AIInventoryMenu.ResetForTest();
    }

    // Goal-designated candidate (NoSkip): passes AskChoice(Named, NoSkip) after PlanNone and Failed x2 with Named ChoiceNote wording.
    static void DesignatedChoiceMemory(Action<bool, string> check)
    {
        Harness.Reset();
        var mem = AIWayLayer.Memory.Mem; var me = AIWayLayer.Memory.Here();
        mem.NotePlanNone(me, 8, 9, "길 없음", "dig:8,9", null, true, 1);
        var farmCand = new AICandidate { kind = "farm", key = "farm:8,9", tile = new int2(8, 9), progress = true };
        var asm = new AsmCand
        {
            kind = farmCand.kind, key = farmCand.key, hasTile = farmCand.hasTile, tx = farmCand.tile.x, ty = farmCand.tile.y,
            noSkip = AIWayMemory.IsGoalDesignated(GoalKind.Farm, "tile:8,9", farmCand.kind, farmCand.key, farmCand.progress, farmCand.digOut, farmCand.exploreDig, false, farmCand.walkTarget),
        };
        var chooser = asm.noSkip ? WayChooser.Named : WayChooser.Code;
        var vFarm = mem.AskChoice(chooser, new WayChoiceAsk { Kind = asm.kind, Key = asm.key, HasTile = asm.hasTile, X = asm.tx, Y = asm.ty, NoSkip = asm.noSkip }, me);
        string farmNote = vFarm.Rec == null ? "" : mem.ChoiceNote(vFarm.Rec, chooser, me.Unix);

        mem.Note(WayPlace.Choice("follow:7", (12, 12)), WayReason.Failed, "k", new WayEvidence { Blocks = "벽 막힘" }, WayNotes.ActOther, "실패: 벽 막힘", me.Now, me.Unix);
        bool followNoSkip = AIWayMemory.IsGoalDesignated(GoalKind.Follow, "", "follow", "follow:7", true, false, 0, false, WalkTargetKind.None);
        var vFollow1 = mem.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = 12, Y = 12, NoSkip = followNoSkip }, me);
        string followNote = vFollow1.Rec == null ? "" : mem.ChoiceNote(vFollow1.Rec, WayChooser.Named, me.Unix);
        mem.Note(WayPlace.Choice("follow:7", (12, 12)), WayReason.Failed, "k", new WayEvidence { Blocks = "벽 막힘" }, WayNotes.ActOther, "실패: 벽 막힘", me.Now, me.Unix);
        var vFollow2 = mem.AskChoice(WayChooser.Named, new WayChoiceAsk { Kind = "follow", Key = "follow:7", HasTile = true, X = 12, Y = 12, NoSkip = followNoSkip }, me);

        check(asm.noSkip && vFarm.Kind == WayVerdictKind.UseWithFact && !vFarm.Skip && farmNote.Contains("그 뒤 바뀐 것 없음")
              && followNoSkip && vFollow1.Kind == WayVerdictKind.UseWithFact && !followNote.Contains("45초 동안 후보에서 빠짐") && followNote.Contains("그 뒤 바뀐 것 없음")
              && vFollow2.Kind == WayVerdictKind.UseWithFact && !vFollow2.Skip,
            $"● designated candidate memory: farm noSkip={asm.noSkip} ({vFarm.Kind}), follow x1/x2 ({vFollow1.Kind}/{vFollow2.Kind}), Named note ok");
    }

    static void SlotStoreFullAndIdleDeposit(Action<bool, string> check)
    {
        // 1. InventoryChoiceSurface strips legacy life-bound errand_store / errand_take rows while preserving non-errand life rows.
        Harness.Reset();
        var ordinary = new List<AICandidate>
        {
            new AICandidate { kind = "inventory", key = "inventory:errand_store:4,-7:1:0:16:1", progress = true, life = new LifeSelection { Mode = "store", Slot = 16 }, inventory = new AIInventoryMove { mode = "errand_store" } },
            new AICandidate { kind = "inventory", key = "inventory:errand_take:4,-7:1:0:-1:1", progress = true, life = new LifeSelection { Mode = "take", Slot = 0 }, inventory = new AIInventoryMove { mode = "errand_take" } },
            new AICandidate { kind = "inventory", key = "life-other", life = new LifeSelection() },
        };
        var shown = AIBrain.Surface(Harness.World, Harness.Player, new AIObservation(), ordinary);
        check(!shown.Exists(c => c.inventory != null && (c.inventory.mode == "errand_store" || c.inventory.mode == "errand_take"))
              && shown.Exists(c => c.key == "life-other"),
            $"● surface strips legacy life-bound errand_store/errand_take while keeping other life rows ({string.Join(" ", shown.ConvertAll(c => c.key))})");

        // 2. CraftScriptPick reports StepWhy.NoChestRoom (not ChestUnknown) even if an unroled progress=true candidate is present.
        Harness.Reset();
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Store, ObjectID.CopperSword, "CopperSword", 1, "llm:tidy#1", "chest:4,-7", -1, 16);
        var blocks = new ChestBlocks();
        blocks.Note(4, -7, "CopperSword", 0, -1, 100, true, new ChestBlock(StepWhy.NoChestRoom, "1개를 넣을 상자 공간 부족"));
        var rogue = new List<AICandidate>
        {
            new AICandidate { kind = "inventory", key = "inventory:errand_store:4,-7:99:0:16:1", progress = true, inventory = new AIInventoryMove { mode = "errand_store" } },
        };
        AIBrain.PickCraftDirectForTest(1f, rogue, blocks: blocks);
        var dec = AIBrain.LastCraftDecisionForTest;
        check(dec != null && dec.Blocked && dec.BlockedKind == StepWhy.NoChestRoom && dec.BlockedWhy.Contains("상자 공간 부족"),
            $"● slot>=0 full chest retains NoChestRoom even with unroled progress row (kind={dec?.BlockedKind}, why='{dec?.BlockedWhy}')");

        // 3. TryRunningIdleDeposit / IsIdleDepositInFlight read structured errand_store fields and reject door-closing tails.
        Harness.Reset();
        bool noneWhenEmpty = !AIBrain.TryRunningIdleDeposit(out _, out _) && !AIBrain.IsIdleDepositInFlight();
        var mv = new AIInventoryMove { mode = "errand_store", key = "inventory:errand_store:10,-2:5:0:13:2", errandItem = ObjectID.CopperBar, count = 2 };
        var sk = new InventorySkill(mv) { Status = SkillStatus.Running };
        AIBody.StartSkill(Harness.World, Harness.Player, sk, 1f);
        AIBrain.SetIdleDepositKeyForTest(mv.key);
        bool fullHit = AIBrain.TryRunningIdleDeposit(out var it1, out int cnt1) && it1 == ObjectID.CopperBar && cnt1 == 2 && AIBrain.IsIdleDepositInFlight();
        sk.ConfirmedWork = 1;
        bool partialHit = AIBrain.TryRunningIdleDeposit(out var it2, out int cnt2) && it2 == ObjectID.CopperBar && cnt2 == 1;
        AIBody.BeginTail();
        bool ignoredInTail = AIBody.TailRunning && !AIBrain.TryRunningIdleDeposit(out _, out _) && !AIBrain.IsIdleDepositInFlight();
        sk.Status = SkillStatus.Done;
        bool noneWhenDone = !AIBrain.TryRunningIdleDeposit(out _, out _) && !AIBrain.IsIdleDepositInFlight();
        AIBrain.SetIdleDepositKeyForTest("");
        check(noneWhenEmpty && fullHit && partialHit && ignoredInTail && noneWhenDone,
            $"● TryRunningIdleDeposit reads structured errand_store and excludes closing tails (empty={noneWhenEmpty}, full={fullHit}({it1}:{cnt1}), part={partialHit}({it2}:{cnt2}), tail={ignoredInTail}, done={noneWhenDone})");

        // 4. BAG2-C2: DeferForIdleDeposit + TickDeferredCurrentStep protects in-flight IDLE deposit until end, then runs ShareSetFront against current owed state.
        // 4a. Normal completion: owed clears to 0 before ShareSetFront runs -> no duplicate code:deposit; original step 1 starts.
        // 4b. Mid-way cancellation: owed stays > 0 -> ShareSetFront inserts code:deposit at front and starts it.
        // 4c. Multi-slot (2+2, total owed 4): IDLE finishes slot 13 (2 units, owed 4->2) -> ShareSetFront inserts remaining 2 without currentKey/slot collision.
        // 4d. Door-closing tail: DeferForIdleDeposit does not defer.
        (bool ok, string msg) RunDeferCase(string name, int initialOwed, int idleCount, bool completeIdle, bool tailOnly)
        {
            Harness.Reset();
            int owed = initialOwed;
            int frontCalls = 0, startCalls = 0;
            PlanStep started = null;
            var mvCase = new AIInventoryMove { mode = "errand_store", key = "inventory:errand_store:10,-2:5:0:13:" + idleCount, errandItem = ObjectID.CopperBar, count = idleCount };
            var skCase = new InventorySkill(mvCase) { Status = SkillStatus.Running };
            AIBody.StartSkill(Harness.World, Harness.Player, skCase, 1f);
            AIBrain.SetIdleDepositKeyForTest(mvCase.key);
            if (tailOnly) AIBody.BeginTail();

            var origStep = new PlanStep("goto", null, -1, "tile:20,0");
            AIPlanner.Cur.Plan.Set("llm:set#1", new List<PlanStep> { origStep });
            AIPlanner.Cur.PlanTrigger = "goal_done";
            AIPlanner.TestShareSetFrontHook = (_, __) =>
            {
                frontCalls++;
                if (owed > 0)
                    AIPlanner.Cur.Plan.InsertBefore(0, new List<PlanStep> { new PlanStep("store", "CopperBar", owed, "chest:10,-2") }, AIPlanShare.Deposit);
            };
            AIPlanner.TestStartCurrentStepHook = (_, __, ___) =>
            {
                startCalls++;
                started = AIPlanner.Cur.Plan.Current;
            };
            try
            {
                bool deferred = AIPlanner.DeferForIdleDepositForTest(Harness.World, Harness.Player);
                if (tailOnly)
                    return (!deferred && !AIPlanner.Cur._shareFrontPending && !AIPlanner.Cur._startCurrent, $"{name}: deferred={deferred}");
                if (!deferred || !AIPlanner.Cur._startCurrent || !AIPlanner.Cur._shareFrontPending)
                    return (false, $"{name}: expected defer");

                // While IDLE deposit is still running, TickDeferredCurrentStep keeps holding and never cancels IDLE deposit.
                AIPlanner.TickDeferredCurrentStepForTest(Harness.World, Harness.Player, 1.2f);
                bool heldWhileRunning = frontCalls == 0 && startCalls == 0 && skCase.Status == SkillStatus.Running && AIPlanner.Cur._shareFrontPending;

                // IDLE deposit finishes or gets cancelled.
                if (completeIdle)
                {
                    owed = Math.Max(0, owed - idleCount);
                    skCase.ConfirmedWork = idleCount;
                    skCase.Status = SkillStatus.Done;
                }
                else
                {
                    skCase.Status = SkillStatus.Cancelled;
                }
                AIBrain.SetIdleDepositKeyForTest("");
                AIPlanner.TickDeferredCurrentStepForTest(Harness.World, Harness.Player, 1.5f);

                bool released = !AIPlanner.Cur._startCurrent && !AIPlanner.Cur._shareFrontPending && frontCalls == 1 && startCalls == 1;
                bool stepOk = owed == 0
                    ? ReferenceEquals(started, origStep) && AIPlanner.Cur.Plan.Count == 1
                    : started != null && started.Do == "store" && started.Item == "CopperBar" && started.Count == owed && AIPlanner.Cur.Plan.KindOf(started) == AIPlanShare.Deposit;
                return (heldWhileRunning && released && stepOk,
                    $"{name}: held={heldWhileRunning} rel={released} started={started?.Text} owed={owed}");
            }
            finally
            {
                AIPlanner.TestShareSetFrontHook = null;
                AIPlanner.TestStartCurrentStepHook = null;
                AIBrain.SetIdleDepositKeyForTest("");
            }
        }
        var cDone = RunDeferCase("done", 1, 1, completeIdle: true, tailOnly: false);
        var cCancel = RunDeferCase("cancel", 1, 1, completeIdle: false, tailOnly: false);
        var cMulti = RunDeferCase("multi2+2", 4, 2, completeIdle: true, tailOnly: false);
        var cTail = RunDeferCase("tail", 1, 1, completeIdle: true, tailOnly: true);
        check(cDone.ok && cCancel.ok && cMulti.ok && cTail.ok,
            $"● BAG2-C2 IDLE deposit deferral handoff ({cDone.msg} | {cCancel.msg} | {cMulti.msg} | {cTail.msg})");
    }
}
