using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

static partial class Program
{
    static void ChestOkCases()
    {
        // 1) AIInventory.CheckGoal acceptance parity for canonical, non-canonical, and @-form chest wheres
        {
            var (w, p, b) = Setup();
            b[0] = Item(ObjectID.CopperOre, 0, 5);
            AIBase.Memories.Add(new AIBase.ChestMem { id = ObjectID.Chest, tile = new int2(42, 10), openedUnix = 1 });
            bool storeCan = AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.CopperOre, 1, "chest:42,10", -1, -1) == null;
            bool storePlus = AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.CopperOre, 1, "chest:+042,010", -1, -1) == null;
            bool storeAt = AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.CopperOre, 1, "chest:InventoryChest@42,10", -1, -1) == null;
            bool takeCan = AIInventory.CheckGoal(w, p, GoalKind.Take, ObjectID.CopperOre, 1, "chest:42,10", -1, -1) == null;
            bool takePlus = AIInventory.CheckGoal(w, p, GoalKind.Take, ObjectID.CopperOre, 1, "chest:+042,010", -1, -1) == null;
            bool takeAt = AIInventory.CheckGoal(w, p, GoalKind.Take, ObjectID.CopperOre, 1, "chest:InventoryChest@42,10", -1, -1) == null;
            bool unknownRejected = AIInventory.CheckGoal(w, p, GoalKind.Take, ObjectID.CopperOre, 1, "chest:+042,011", -1, -1) != null
                && AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.CopperOre, 1, "chest:foo", -1, -1) != null;
            Check(storeCan && storePlus && storeAt && takeCan && takePlus && takeAt && unknownRejected,
                "CheckGoal accepts chest:42,10, chest:+042,010, and chest:InventoryChest@42,10 equally for store/take and rejects unknown/invalid");
        }

        // 1b) A store naming a chest and no item: a locked item (all of it, or a number) stays whole, and the goal is done once the rest is in
        try
        {
            AIBase.TestAlsoStorable = ObjectID.CopperOre;
            foreach (int keep in new[] { AIBagLock.All, 3 })
            {
                var (w, p, b) = Setup();
                var (chest, box) = Chest(w);
                AIBase.NoteOpened(w, chest);
                b[0] = Item(ObjectID.Wood, 0, 10); b[1] = Item(ObjectID.CopperOre, 0, 5);
                AIPlanner.Locks.Clear();
                AIPlanner.Locks.Apply(new Dictionary<string, int> { ["Wood"] = keep }, null);
                string Slots(List<(int slot, ObjectID id, int amount)> l) => string.Join(",", l.ConvertAll(x => x.slot + ":" + x.id));
                Check(Slots(ReviewBase.Storable(w, p, ObjectID.None)) == "1:CopperOre" && Slots(ReviewBase.StorableKinds(w, p)) == "0:Wood,1:CopperOre"
                    && Slots(ReviewBase.Storable(w, p, ObjectID.Wood)) == "0:Wood", "a locked item is left out of what an unnamed store takes; the report's list and a store naming it still have it");
                Goal(w, p, new AIGoal { kind = GoalKind.Store, where = "chest:1,0" });
                AIInventory.Opened(chest);
                var stores = AIInventory.Candidates(w, p, Observe(w, p), "").FindAll(x => x.inventory?.mode == "store");
                Check(stores.Count == 1 && stores[0].inventory.from == 1, "a store naming the chest offers the unlocked copper only");
                var skill = Start(w, p, stores[0].inventory);
                b[1] = default; box[0] = Item(ObjectID.CopperOre, 0, 5);
                skill.Tick(w, p, 1f);
                Check(skill.Status == SkillStatus.Done && AIInventory.GoalDone(w, p, out _), "the copper is in: the goal is done with the locked wood (" + keep + ") still in the bag");
            }
        }
        finally { AIBase.TestAlsoStorable = ObjectID.None; AIPlanner.Locks.Clear(); }

        // 2) InventorySkill TransferTick & SwapTick post -> confirm -> AIExperience.ChestOk run binding
        {
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-store-1";
            var (w, p, b) = Setup();
            var (chest, box) = Chest(w);
            AIBase.NoteOpened(w, chest);
            b[0] = Item(ObjectID.Wood, 0, 30);

            // Partial TransferTick store posts under run-store-1; changing OpenRunId before confirm keeps posted run
            Goal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, keep = 10, where = "chest:1,0" });
            var inspectMove = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "inspect")?.inventory;
            if (inspectMove != null) Start(w, p, inspectMove);
            else AIInventory.Opened(chest);
            var storeMove = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "store").inventory;
            var storeSkill = Start(w, p, storeMove);
            Check(AIExperience.ChestOks.Count == 0, "TransferTick store does not record ChestOk before observed slot changes");
            AIExperience.OpenRunId = "run-other-after-post";
            b[0] = Item(ObjectID.Wood, 0, 10);
            box[0] = Item(ObjectID.Wood, 0, 20);
            storeSkill.Tick(w, p, 1f);
            Check(storeSkill.Status == SkillStatus.Done
                && AIExperience.ChestOks.Count == 1
                && AIExperience.ChestOks[0].run == "run-store-1"
                && AIExperience.ChestOks[0].mode == "store"
                && AIExperience.ChestOks[0].item == "Wood"
                && math.all(AIExperience.ChestOks[0].tile == new int2(1, 0)),
                "TransferTick store records ChestOk with posted run id even if OpenRunId changed before confirmation");

            // Whole-slot SwapTick take (swap = true) under maintenance ScrapFetch-style take preserves posted run & NoteOpened tile
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-swap-take";
            box[1] = Item(ObjectID.CopperSword, 0, 100);
            AIBase.NoteOpened(w, chest);
            var maintGoal = new AIGoal { kind = GoalKind.Maintenance, mode = "repair" };
            Goal(w, p, maintGoal);
            AIInventory.Opened(chest);
            var swapMove = new AIInventoryMove
            {
                mode = "take",
                swap = true,
                key = "inv:take:swap",
                label = "swap take",
                fromEntity = chest,
                toEntity = p,
                from = 1,
                to = 5,
                count = 1,
                beforeFrom = box[1],
                beforeTo = b[5],
                chest = chest,
                goal = maintGoal
            };
            var swapSkill = Start(w, p, swapMove);
            AIExperience.OpenRunId = "run-replaced";
            Swap(w, swapMove);
            swapSkill.Tick(w, p, 1f);
            Check(swapSkill.Status == SkillStatus.Done
                && AIExperience.ChestOks.Count == 1
                && AIExperience.ChestOks[0].run == "run-swap-take"
                && AIExperience.ChestOks[0].mode == "take"
                && AIExperience.ChestOks[0].item == "CopperSword"
                && math.all(AIExperience.ChestOks[0].tile == new int2(1, 0)),
                "SwapTick take records ChestOk with posted run id and chest tile across non-chest goals");

            // Non-chest move (bag-to-bag hold) never calls ChestOk
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-hold";
            b[12] = Item(ObjectID.CopperSword);
            b[4] = default;
            Goal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.CopperSword, slot = 12, where = "hotbar:4", count = 1 });
            var holdMove = AIInventory.Candidates(w, p, Observe(w, p), "")[0].inventory;
            var holdSkill = Start(w, p, holdMove);
            Swap(w, holdMove);
            w.EntityManager.Put(p, new EquippedObjectCD { equippedSlotIndex = 4, containedObject = b[4] });
            holdSkill.Tick(w, p, 1f);
            Check(holdSkill.Status == SkillStatus.Done && AIExperience.ChestOks.Count == 0,
                "non-chest InventorySkill hold records 0 ChestOk");
        }

        // 3) TakeSkill actual post -> confirm: chest decrease + bag increase required, opened?.tile preferred, bag-only gain blocked
        {
            // 3a) Normal move: chest decreases and bag increases -> ChestOk gets posted run & NoteOpened tile
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-farm-take-1";
            AIBase.NoteOpenedOverride = null;
            var (w, p, b) = Setup();
            var (chest, box) = Chest(w);
            box[0] = Item(ObjectID.Wood, 0, 10);
            AIBase.NoteOpened(w, chest);
            var skill = new TakeSkill(chest, ObjectID.Wood, 4);
            Check(skill.Start(w, p, 0f), "TakeSkill starts with live chest");
            skill.Tick(w, p, 0.1f); // posts MoveAmount & snapshots bag=0, chest=10, postedRun=run-farm-take-1
            Check(AIExperience.ChestOks.Count == 0, "TakeSkill does not record ChestOk on post tick");
            AIExperience.OpenRunId = "run-farm-take-2";
            box[0] = Item(ObjectID.Wood, 0, 6);
            b[0] = Item(ObjectID.Wood, 0, 4);
            var movedTile = new int2(9, -3);
            AIBase.NoteOpenedOverride = (world, ent) => new AIBase.ChestMem
            {
                id = ObjectID.Chest,
                tile = movedTile,
                openedUnix = 2,
                items = new Dictionary<ObjectID, int> { { ObjectID.Wood, 6 } }
            };
            try
            {
                skill.Tick(w, p, 0.2f);
            }
            finally
            {
                AIBase.NoteOpenedOverride = null;
            }
            Check(skill.Status == SkillStatus.Done
                && AIExperience.ChestOks.Count == 1
                && AIExperience.ChestOks[0].run == "run-farm-take-1"
                && AIExperience.ChestOks[0].mode == "take"
                && AIExperience.ChestOks[0].item == "Wood"
                && math.all(AIExperience.ChestOks[0].tile == movedTile),
                "TakeSkill records ChestOk with posted run and NoteOpened tile when chest decreases and bag increases");

            // 3b) Negative control A: bag increases AFTER post from another source while chest is unchanged -> 0 ChestOk
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-farm-take-bagonly";
            var (w2, p2, b2) = Setup();
            var (chest2, box2) = Chest(w2);
            box2[0] = Item(ObjectID.Wood, 0, 10);
            AIBase.NoteOpened(w2, chest2);
            var skill2 = new TakeSkill(chest2, ObjectID.Wood, 4);
            skill2.Start(w2, p2, 0f);
            skill2.Tick(w2, p2, 0.1f); // posts: bagBeforeSend=0, chestBeforeSend=10
            b2[0] = Item(ObjectID.Wood, 0, 4); // bag gained without chest decreasing!
            skill2.Tick(w2, p2, 0.2f);
            Check(skill2.Status == SkillStatus.Done && AIExperience.ChestOks.Count == 0,
                "TakeSkill records 0 ChestOk when bag increases after post while chest count is unchanged");

            // 3c) Negative control B: bag increases DURING walk BEFORE post while chest is unchanged -> 0 ChestOk
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-farm-take-walkgain";
            var (w3, p3, b3) = Setup();
            var (chest3, box3) = Chest(w3);
            w3.EntityManager.Put(chest3, new LocalTransform { Position = new float3(5f, 0f, 0f) });
            AIBase.Memories[AIBase.Memories.Count - 1].tile = new int2(5, 0);
            box3[0] = Item(ObjectID.Wood, 0, 10);
            AIWalkStep.TestState = WalkStatus.Moving;
            var skill3 = new TakeSkill(chest3, ObjectID.Wood, 4);
            skill3.Start(w3, p3, 0f);
            skill3.Tick(w3, p3, 0.1f); // walking
            b3[0] = Item(ObjectID.Wood, 0, 4); // picked up during walk
            w3.EntityManager.Put(p3, new LocalTransform { Position = new float3(4.5f, 0f, 0f) });
            AIWalkStep.TestState = WalkStatus.Arrived;
            skill3.Tick(w3, p3, 0.2f); // arrives, posts: bagBeforeSend=4, chestBeforeSend=10
            skill3.Tick(w3, p3, 0.3f); // nothing received since the post
            bool walkGainWaits = skill3.Status == SkillStatus.Running;
            AICraft.SettledTick = AICraft.NextTick;
            skill3.Tick(w3, p3, 0.4f);
            Check(walkGainWaits && skill3.Status == SkillStatus.Failed && skill3.Received == 0 && AIExperience.ChestOks.Count == 0,
                "TakeSkill does not count what the bag gained during the walk: 0 received, 0 ChestOk");
        }

        // 3d) TakeSkill ends with the number received once its last request is processed
        {
            (World w, Entity p, DynamicBuffer<ContainedObjectsBuffer> b, DynamicBuffer<ContainedObjectsBuffer> box, TakeSkill skill) Sent(int amount, params int[] inChest)
            {
                var (w, p, b) = Setup();
                var (chest, box) = Chest(w);
                for (int i = 0; i < inChest.Length; i++) box[i] = Item(ObjectID.Wood, 0, inChest[i]);
                var skill = new TakeSkill(chest, ObjectID.Wood, amount);
                skill.Start(w, p, 0f);
                skill.Tick(w, p, 0.1f);
                return (w, p, b, box, skill);
            }
            var part = Sent(10, 10);
            part.box[0] = default; part.b[0] = Item(ObjectID.Wood, 0, 7);
            part.skill.Tick(part.w, part.p, 60f);
            bool waits = part.skill.Status == SkillStatus.Running && AICraft.Requests.Count == 1;
            AICraft.SettledTick = AICraft.NextTick;
            part.skill.Tick(part.w, part.p, 60.1f);
            Check(waits && part.skill.Status == SkillStatus.Done && part.skill.Received == 7 && part.skill.Asked == 10 && part.skill.Reason.Contains("7개 꺼냄(요청 10개, 상자에 남은 수 0)"),
                "TakeSkill waits while the request is not processed, then ends done with the 7 of 10 it got (" + part.skill.Reason + ")");

            var few = Sent(10, 7);
            bool asked7 = AICraft.Requests.Count == 1 && AICraft.Requests[0].count == 7;
            few.box[0] = default; few.b[0] = Item(ObjectID.Wood, 0, 7);
            few.skill.Tick(few.w, few.p, 0.2f);
            Check(asked7 && few.skill.Status == SkillStatus.Done && few.skill.Received == 7 && few.skill.Reason.Contains("7개 꺼냄(요청 10개, 상자에 남은 수 0)"),
                "TakeSkill that found 7 in the chest and got all 7 is done at once and still tells the 10 asked (" + few.skill.Reason + ")");

            var none = Sent(4, 10);
            bool noDrop = AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "move" && AICraft.Requests[0].to == -1;
            for (int i = 0; i < AIInventory.MainEnd(none.w, none.p) - 2; i++) none.b[i] = Item(ObjectID.CopperSword);
            AICraft.SettledTick = AICraft.NextTick;
            none.skill.Tick(none.w, none.p, 0.2f);
            Check(noDrop && none.skill.Status == SkillStatus.Failed && none.skill.Received == 0 && none.skill.Reason == "꺼내기 요청은 처리됐지만 받은 Wood 0개(상자에 남은 수 10 · 가방 빈 칸 2)"
                && none.skill.ResolveFailure().Shape == "꺼내기 요청은 처리됐지만 받은 Wood #개(상자에 남은 수 # · 가방 빈 칸 #)",
                "TakeSkill asks for a move that drops nothing; one that got nothing from a processed request fails with that reason (" + none.skill.Reason + ")");

            var all = Sent(4, 10);
            all.box[0] = Item(ObjectID.Wood, 0, 6); all.b[0] = Item(ObjectID.Wood, 0, 4);
            all.skill.Tick(all.w, all.p, 0.2f);
            Check(all.skill.Status == SkillStatus.Done && all.skill.Received == 4 && all.skill.Reason.StartsWith("상자에서 Wood 4개 꺼냄 · 가방 "),
                "TakeSkill that got all it asked for is done at once (" + all.skill.Reason + ")");

            var two = Sent(8, 5, 5);
            bool two2 = AICraft.Requests.Count == 2 && AICraft.Requests[0].count == 5 && AICraft.Requests[1].count == 3;
            two.box[0] = default; two.b[0] = Item(ObjectID.Wood, 0, 5);
            AICraft.SettledTick = 1;
            two.skill.Tick(two.w, two.p, 0.2f);
            bool lastWaits = two.skill.Status == SkillStatus.Running;
            AICraft.SettledTick = 2;
            two.skill.Tick(two.w, two.p, 0.3f);
            Check(two2 && lastWaits && two.skill.Status == SkillStatus.Done && two.skill.Received == 5 && two.skill.Reason.Contains("(요청 8개, 상자에 남은 수 5)"),
                "TakeSkill with two requests waits for the last one (" + two.skill.Reason + ")");
        }

        // 5) ObservedTransferSettled before/after UIActionSettled and 8s chest transfer timeout
        {
            // Shared-source take: chest 30 -> 10 (concurrent -10), bag 0 -> 10
            var (w, p, b) = Setup();
            var (chest, box) = Chest(w);
            box[0] = Item(ObjectID.Wood, 0, 30);
            AIBase.NoteOpened(w, chest);
            AIInventory.Opened(chest);
            Goal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 10, where = "chest:1,0" });
            var takeMove = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "take").inventory;
            var takeSkill = Start(w, p, takeMove);
            box[0] = Item(ObjectID.Wood, 0, 10);
            b[takeMove.to] = Item(ObjectID.Wood, 0, 10);
            takeSkill.Tick(w, p, 0.5f);
            bool beforeSettleRunning = takeSkill.Status == SkillStatus.Running;
            AICraft.SettledTick = AICraft.NextTick;
            takeSkill.Tick(w, p, 0.6f);
            Check(beforeSettleRunning && takeSkill.Status == SkillStatus.Done && takeSkill.ConfirmedWork == 10,
                "ObservedTransferSettled take waits until UIActionSettled then confirms 10 on shared-source concurrent take");

            // Shared-destination store: bag 30 -> 20, chest 5 -> 25 (concurrent +10)
            (w, p, b) = Setup();
            (chest, box) = Chest(w);
            b[0] = Item(ObjectID.Wood, 0, 30);
            box[0] = Item(ObjectID.Wood, 0, 5);
            AIBase.NoteOpened(w, chest);
            AIInventory.Opened(chest);
            Goal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, keep = 20, where = "chest:1,0" });
            var storeMove = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "store").inventory;
            var storeSkill = Start(w, p, storeMove);
            b[0] = Item(ObjectID.Wood, 0, 20);
            box[storeMove.to] = Item(ObjectID.Wood, 0, 25);
            storeSkill.Tick(w, p, 0.5f);
            bool storeBeforeSettle = storeSkill.Status == SkillStatus.Running;
            AICraft.SettledTick = AICraft.NextTick;
            storeSkill.Tick(w, p, 0.6f);
            Check(storeBeforeSettle && storeSkill.Status == SkillStatus.Done && storeSkill.ConfirmedWork == 10,
                "ObservedTransferSettled store waits until UIActionSettled then confirms 10 on shared-destination concurrent store");

            // Chest transfer 8s timeout fails without retry
            (w, p, b) = Setup();
            (chest, box) = Chest(w);
            b[0] = Item(ObjectID.Wood, 0, 10);
            AIBase.NoteOpened(w, chest);
            AIInventory.Opened(chest);
            Goal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, keep = 5, where = "chest:1,0" });
            var timeoutMove = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "store").inventory;
            var timeoutSkill = Start(w, p, timeoutMove);
            timeoutSkill.Tick(w, p, 8f);
            bool waitingAt8 = timeoutSkill.Status == SkillStatus.Running;
            timeoutSkill.Tick(w, p, 8.1f);
            Check(waitingAt8 && timeoutSkill.Status == SkillStatus.Failed
                && timeoutSkill.Reason.Contains("상자 이동 요청 후 8초 동안") && AICraft.Requests.Count == 1,
                "Chest transfer times out at >8s with 1 request (" + timeoutSkill.Reason + ")");
        }

        // 4) StoreSkill simple Done is excluded from ChestOk
        {
            AIExperience.ChestOks.Clear();
            AIExperience.OpenRunId = "run-simple-store";
            var (w, p, b) = Setup();
            var (chest, box) = Chest(w);
            b[0] = Item(ObjectID.Wood, 0, 5);
            var storeSkill = new StoreSkill(chest, ObjectID.Wood);
            Check(storeSkill.Start(w, p, 0f), "StoreSkill starts with storable Wood");
            storeSkill.Tick(w, p, 0.2f); // sends MoveAmount
            b[0] = default; // bag emptied
            AICraft.SettledTick = AICraft.NextTick;
            storeSkill.Tick(w, p, 0.4f); // sets _doneSendingAt
            storeSkill.Tick(w, p, 1.0f); // 0.6s later -> Done
            Check(storeSkill.Status == SkillStatus.Done && AIExperience.ChestOks.Count == 0,
                "StoreSkill simple Done records 0 ChestOk");
        }

        // 6) StoreSkill asks for no more than the chest takes, one request at a time
        {
            (World w, Entity p, DynamicBuffer<ContainedObjectsBuffer> b, StoreSkill skill, DynamicBuffer<ContainedObjectsBuffer> box) Scene(int inChest, params int[] wood)
            {
                var (w, p, b) = Setup();
                var (chest, box) = Chest(w);
                box[0] = Item(ObjectID.Wood, 0, inChest);
                for (int i = 1; i < 8; i++) box[i] = Item(ObjectID.CopperSword);
                for (int i = 0; i < wood.Length; i++) b[i] = Item(ObjectID.Wood, 0, wood[i]);
                var skill = new StoreSkill(chest, ObjectID.Wood);
                skill.Start(w, p, 0f);
                skill.Tick(w, p, 0.2f);
                return (w, p, b, skill, box);
            }
            var full = Scene(9999, 5);
            full.skill.Tick(full.w, full.p, 1f);
            Check(full.skill.Status == SkillStatus.Failed && full.skill.Reason.Contains("상자에 자리가 없음") && AICraft.Requests.Count == 0,
                "StoreSkill sends nothing into a full stack with no empty slot (" + full.skill.Reason + ")");

            var part = Scene(9899, 500);
            bool sent100 = AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "move" && AICraft.Requests[0].from == 0 && AICraft.Requests[0].to == 0 && AICraft.Requests[0].count == 100;
            part.skill.Tick(part.w, part.p, 0.9f);
            bool waited = AICraft.Requests.Count == 1 && part.skill.Status == SkillStatus.Running;
            part.b[0] = Item(ObjectID.Wood, 0, 400); part.box[0] = Item(ObjectID.Wood, 0, 9999);
            AICraft.SettledTick = AICraft.NextTick;
            part.skill.Tick(part.w, part.p, 1f);
            part.skill.Tick(part.w, part.p, 2f);
            Check(sent100 && waited && AICraft.Requests.Count == 1 && part.skill.Status == SkillStatus.Done,
                "StoreSkill moves the 100 the chest takes of 500, waits until it is processed and keeps the rest (" + part.skill.Reason + ")");

            var stuck = Scene(100, 5, 6);
            AICraft.SettledTick = AICraft.NextTick;
            stuck.skill.Tick(stuck.w, stuck.p, 0.3f);
            Check(AICraft.Requests.Count == 2 && AICraft.Requests[0].from == 0 && AICraft.Requests[1].from == 1 && AICraft.Requests[1].count == 6,
                "StoreSkill leaves out a slot whose processed request moved nothing and goes on with the next");
            AICraft.SettledTick = AICraft.NextTick;
            stuck.skill.Tick(stuck.w, stuck.p, 0.4f);
            stuck.skill.Tick(stuck.w, stuck.p, 1f);
            Check(stuck.skill.Status == SkillStatus.Failed && stuck.skill.Reason.Contains("더 옮겨지지 않음"),
                "StoreSkill whose processed requests all moved nothing put nothing: failed (" + stuck.skill.Reason + ")");

            // an empty slot in front of a stack of the same block: the stack first, then the empty slot
            var (w2, p2, b2) = Setup();
            var (chest2, box2) = Chest(w2);
            for (int i = 0; i < 8; i++) box2[i] = Item(ObjectID.CopperSword);
            box2[0] = default; box2[1] = Item(ObjectID.Wood, 0, 9990);
            var put = Item(ObjectID.Wood, 0, 20);
            int merge = AIInventory.Destination(w2, chest2, put, false, out int mergeRoom);
            box2[1] = Item(ObjectID.Wood, 0, 9999);
            int empty = AIInventory.Destination(w2, chest2, put, false, out int emptyRoom);
            box2[0] = Item(ObjectID.CopperSword);
            int none = AIInventory.Destination(w2, chest2, put, false, out int noRoom);
            Check(merge == 1 && mergeRoom == 9 && empty == 0 && emptyRoom == 9999 && none == -1 && noRoom == 0,
                $"a put goes on a stack first ({merge}, {mergeRoom}), then into an empty slot ({empty}, {emptyRoom})");
        }

        // 7) the stack key, the counted room and the live chest's room agree
        {
            var (w, p, b) = Setup();
            var (chest, box) = Chest(w);
            box[0] = Item(ObjectID.Wood, 0, 9990); box[1] = Item(ObjectID.Wood, 1, 9900); box[2] = Item(ObjectID.Wood, 1, 9000, aux: 3);
            for (int i = 3; i < 8; i++) box[i] = Item(ObjectID.CopperSword);
            var stacks = new Dictionary<StackKey, int>();
            for (int i = 0; i < 3; i++) stacks[AIInventory.KeyOf(box[i])] = AIInventory.MaxStackAmount - box[i].amount;
            var asked = new[] { Item(ObjectID.Wood, 0, 500), Item(ObjectID.Wood, 1, 500), Item(ObjectID.Wood, 1, 2000, aux: 3), Item(ObjectID.Wood, 2, 500), Item(ObjectID.CopperSword) };
            bool same = true, keys = true;
            foreach (int free in new[] { 0, 1 })
            {
                if (free == 1) box[7] = default;
                foreach (var x in asked)
                {
                    int n = AIInventory.Quantity(x);
                    var parts = new List<StackPart> { new StackPart { Key = AIInventory.KeyOf(x), N = n } };
                    AIInventory.TryChestRoom(w, chest, x, out int live);
                    int fits = AIChestRoom.Fits(free, stacks, parts, AIInventory.KeyOf(x), x.objectID == ObjectID.Wood ? AIInventory.MaxStackAmount : 1);
                    if (fits != System.Math.Min(live, AIShareClaims.RoomUnknown)) same = false;
                }
            }
            foreach (var x in asked) foreach (var y in asked) if (AIInventory.KeyOf(x).Equals(AIInventory.KeyOf(y)) != AIInventory.Identity(x, y)) keys = false;
            Check(same, "AIChestRoom.Fits counts one bag slot as TryChestRoom reads the chest");
            Check(keys, "KeyOf is equal exactly when Identity is");
        }

        AIExperience.OpenRunId = "";
        AIExperience.ChestOks.Clear();
    }

    // the batch salvage's take from an [안 씀] chest: a piece the deep thought keeps is not taken, by an amount or by the whole slot
    static void SalvageTakeKeptChecks()
    {
        foreach (bool swap in new[] { true, false }) foreach (bool kept in new[] { true, false })
        {
            var (w, p, _) = Setup();
            var (chest, box) = Chest(w); AIInventory.Opened(chest);
            box[0] = Item(ObjectID.CopperSword, 0, 80);
            Goal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperSword, count = 1, where = "chest:1,0" });
            var move = AIInventory.Candidates(w, p, Observe(w, p), "").Find(x => x.inventory?.mode == "take").inventory;
            move.salvageTake = true; move.swap = swap;
            AIShare.TestDeepKept = kept;
            var skill = Start(w, p, move);
            AIShare.TestDeepKept = false;
            Check(kept ? skill.Status == SkillStatus.Failed && AICraft.Requests.Count == 0 && box[0].objectID == ObjectID.CopperSword
                    : skill.Status == SkillStatus.Running && AICraft.Requests.Count == 1,
                $"salvage take: a piece the deep thought keeps stays, any other is asked for (swap={swap}, kept={kept}, status={skill.Status}, requests={AICraft.Requests.Count})");
            skill.Cleanup(w);
        }
    }
}
