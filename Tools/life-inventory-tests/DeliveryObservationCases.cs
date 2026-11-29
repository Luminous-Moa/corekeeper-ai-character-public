using Unity.Entities;
using Unity.Transforms;

static partial class Program
{
    static (World world, Entity sender, DynamicBuffer<ContainedObjectsBuffer> bag,
        Entity recipient, DynamicBuffer<ContainedObjectsBuffer> receiverBag, InventorySkill skill) DeliverySetup()
    {
        var (world, sender, bag) = Setup();
        bag[12] = Item(ObjectID.CopperBreastArmor, 1, 75);
        var recipient = new Entity { Index = 3 };
        var receiverBag = new DynamicBuffer<ContainedObjectsBuffer>();
        for (int i = 0; i < 70; i++) receiverBag.Add(default);
        world.EntityManager.PutBuffer(recipient, receiverBag);
        world.EntityManager.Put(recipient, new LocalTransform());
        AITeammates.Seen.Add(new SeenPlayer { entity = recipient, name = "Friend" });
        Goal(world, sender, new AIGoal { kind = GoalKind.Give, item = ObjectID.CopperBreastArmor, count = 1, where = "Friend" });
        var move = AIInventory.Candidates(world, sender, Observe(world, sender), "").First().inventory;
        return (world, sender, bag, recipient, receiverBag, Start(world, sender, move));
    }

    static Entity ArmorFloor(World world, int index, Entity recipient, bool captureSource = true, int dropper = 1)
    {
        var floor = new Entity { Index = index };
        var contents = new DynamicBuffer<ContainedObjectsBuffer>();
        contents.Add(Item(ObjectID.CopperBreastArmor, 1, 75));
        world.EntityManager.PutBuffer(floor, contents);
        world.EntityManager.Put(floor, new LocalTransform());
        world.EntityManager.Put(floor, new PickUpItemCD { targetEntity = new Entity { Index = dropper }, state = PickUpItemState.BlockPickupUntilReEnterStart });
        if (captureSource)
        {
            world.GetOrCreateSystemManaged<InventoryDeliverySourceObservationSystem>().TestUpdate();
            world.EntityManager.Put(floor, new PickUpItemCD { targetEntity = recipient, state = PickUpItemState.HasBeenPickedUp });
        }
        return floor;
    }

    static void DeliveryObservationChecks()
    {
        var (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        receiverBag[3] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 7);
        Check(skill.Status == SkillStatus.Running && !AIInventory.GoalDone(world, sender, out _),
            "missing floor plus matching two-sided counts alone does not assert delivery");
        Check(skill.Progress(world, sender).Contains("전 0, 현재 1, 증가 1"),
            "receiver quantity is measured even when floor was never bound");
        skill.Tick(world, sender, 30);
        Check(AICraft.Requests.Count == 1, "pending receipt observes without sending another drop");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        var floor = ArmorFloor(world, 300, recipient);
        // Real system callback at the inventory consumer boundary, before the next render-frame skill Tick.
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[41] = Item(ObjectID.CopperBreastArmor, 1, 74);
        skill.Tick(world, sender, 1);
        Check(skill.Status == SkillStatus.Done && AIInventory.GoalDone(world, sender, out _),
            "server consumer observation survives a floor created and consumed between skill ticks");
        Check(skill.ConfirmedReceived == 1 && AICraft.Requests.Count == 1,
            "received armor moved into worn slot with durability change counts once");
        skill.Cleanup(world);
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        floor = ArmorFloor(world, 301, new Entity { Index = 8 });
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 1);
        Check(skill.Status == SkillStatus.Failed && !AIInventory.GoalDone(world, sender, out _),
            "other player's captured pickup cannot be credited to recipient's incidental gain");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        ArmorFloor(world, 302, recipient, false);
        ArmorFloor(world, 303, recipient, false);
        world.GetOrCreateSystemManaged<InventoryDeliverySourceObservationSystem>().TestUpdate();
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 1);
        Check(skill.Status != SkillStatus.Done && !AIInventory.GoalDone(world, sender, out _),
            "simultaneous identical floor objects keep source attribution ambiguous");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        floor = ArmorFloor(world, 305, recipient, true, 8);
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 7);
        Check(skill.Status == SkillStatus.Running && !AIInventory.GoalDone(world, sender, out _),
            "another sender's identical floor seen first cannot be attributed to this drop");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        skill.Cleanup(world);
        floor = ArmorFloor(world, 306, recipient);
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 7);
        Check(skill.Status == SkillStatus.Running && !AIInventory.GoalDone(world, sender, out _),
            "cleanup unregisters source and pickup observers");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        world.EntityManager.Remove(recipient);
        skill.Tick(world, sender, 7);
        Check(skill.Progress(world, sender).Contains("수령자 전체 가방·착용 미관측"),
            "unavailable recipient inventory is unobserved rather than zero received");

        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        floor = ArmorFloor(world, 304, recipient);
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 1);
        Check(skill.Status == SkillStatus.Running && !AIInventory.GoalDone(world, sender, out _),
            "captured pickup intent with unconsumed floor does not prove receipt");

        // 실행층 정비 ① (2026-11-11, design 2-5 규칙 3; 검수 1 HEAD decision 2026-11-12): the give limits hold only for a give run
        // first (AIPlanner.SalvagingGoal) with craftscript on — then no receipt 6 s after the drop fails the give and the floor is
        // noted for the planner's give-first; every other give (switch on or off, the cases above) waits as before
        AITestSwitches.CraftScript = true;
        try
        {
            (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
            bag[12] = default;
            skill.Tick(world, sender, 7);
            Check(skill.Status == SkillStatus.Running && AIInventory.FloorLeft(AIGoals.Goal) == null && !AIInventory.DropSent(AIGoals.Goal),
                "craftscript on, not a give run first: past 6 s after the drop the give still waits for its receipt (as before)");

            AIPlanner.Salvaging = true;
            (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
            bag[12] = default;
            Check(AIInventory.DropSent(AIGoals.Goal), "craftscript on, a give run first: the drop sent is noted (the planner waits for the receipt limit)");
            skill.Tick(world, sender, 5);
            Check(skill.Status == SkillStatus.Running && AIInventory.FloorLeft(AIGoals.Goal) == null, "a give run first: within 6 s of the drop the give still waits for its receipt");
            skill.Tick(world, sender, 7);
            Check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("수령 한도") && skill.Reason.Contains("바닥에 둠")
                && AIInventory.FloorLeft(AIGoals.Goal) == "바닥에 둠: CopperBreastArmor 1 (Friend 곁, 수령 확인 안 됨)" && AICraft.Requests.Count == 1 && !AIInventory.GoalDone(world, sender, out _)
                && !AIInventory.Delivered(AIGoals.Goal),
                "a give run first: no receipt 6 s after the drop — failed, no second drop, the floor noted: " + skill.Reason);
            // 검수 1 작은 것 1: GoalSet itself clears the notes (the same goal object set again: FloorLeft's reference check cannot hide it)
            var same = AIGoals.Goal;
            AIInventory.GoalSet(world, sender, same);
            Check(AIInventory.FloorLeft(same) == null && !AIInventory.DropSent(same), "GoalSet clears the floor and drop notes (the same goal set again)");
        }
        finally { AITestSwitches.CraftScript = false; AIPlanner.Salvaging = false; }
        // a confirmed give is Delivered (the planner counts a give run first as given only then, 검수 1 작은 것 8)
        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        floor = ArmorFloor(world, 308, recipient);
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[41] = Item(ObjectID.CopperBreastArmor, 1, 74);
        skill.Tick(world, sender, 1);
        Check(skill.Status == SkillStatus.Done && AIInventory.Delivered(AIGoals.Goal) && !AIInventory.Delivered(new AIGoal()), "a confirmed give is Delivered for its own goal only");
        skill.Cleanup(world);
    }
}
