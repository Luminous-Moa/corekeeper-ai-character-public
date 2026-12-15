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
            skill.Tick(w, p, 0.1f); // posts MoveOrDropAmount & snapshots bag=0, chest=10, postedRun=run-farm-take-1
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
                "TakeSkill does not record ChestOk when bag increases after post while chest count is unchanged");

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
            skill3.Tick(w3, p3, 0.3f); // bag=4 (c-_before=4 >= 4), chest still 10 -> 0 ChestOk
            Check(skill3.Status == SkillStatus.Done && AIExperience.ChestOks.Count == 0,
                "TakeSkill does not record ChestOk when bag gained during walk and chest did not decrease after post");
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
            storeSkill.Tick(w, p, 0.2f); // sends MoveOrDropItem
            b[0] = default; // bag emptied
            storeSkill.Tick(w, p, 0.4f); // sets _doneSendingAt
            storeSkill.Tick(w, p, 1.0f); // 0.6s later -> Done
            Check(storeSkill.Status == SkillStatus.Done && AIExperience.ChestOks.Count == 0,
                "StoreSkill simple Done records 0 ChestOk");
        }

        AIExperience.OpenRunId = "";
        AIExperience.ChestOks.Clear();
    }
}
