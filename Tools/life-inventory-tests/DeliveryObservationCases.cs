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

    static void DropObservationChecks()
    {
        foreach (string evidence in new[] { "missing", "old", "other", "ambiguous", "pickup" })
        {
            var (w, p, bag) = Setup();
            bag[12] = Item(ObjectID.CopperBreastArmor, 1, 75);
            var other = new Entity { Index = 3 };
            if (evidence == "old") ArmorFloor(w, 309, other, false);
            Goal(w, p, new AIGoal { kind = GoalKind.Drop, item = ObjectID.CopperBreastArmor, count = 1 });
            var move = AIInventory.ScriptDropRows(w, p, Observe(w, p), "").Single().inventory;
            var skill = Start(w, p, move);
            bag[41] = bag[12]; bag[12] = default;
            skill.Tick(w, p, 0.1f);
            Check(skill.Status == SkillStatus.Running && AIInventory.ScriptDropRows(w, p, Observe(w, p), "").Count == 0,
                "drop: slot move into equipment does not confirm or allow a duplicate");
            bag[41] = default;
            if (evidence == "ambiguous")
            {
                ArmorFloor(w, 310, other, false);
                ArmorFloor(w, 311, other, false);
                w.GetOrCreateSystemManaged<InventoryDeliverySourceObservationSystem>().TestUpdate();
                w.EntityManager.Remove(new Entity { Index = 311 });
            }
            if (evidence == "pickup" || evidence == "other")
            {
                var floor = ArmorFloor(w, 312, other, true, evidence == "other" ? 8 : 1);
                w.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
                w.EntityManager.Remove(floor);
            }
            skill.Tick(w, p, 0.2f);
            Check(skill.Status == SkillStatus.Done && skill.ConfirmedWork == 1 && AICraft.Requests.Count == 1
                && AIInventory.GoalDone(w, p, out string note) && note == skill.Reason && !note.Contains("수령")
                && note.Contains(evidence == "pickup" ? "fixture 습득 요청 관측 1개" : "바닥 귀속 미확인 1개"),
                $"drop: exact equipment reduction confirms independently of {evidence} and preserves only bound evidence");
            skill.Cleanup(w);
        }
        {
            var (w, p, bag) = Setup();
            bag[1] = Item(ObjectID.Wood, 1, 5, 2);
            bag[2] = Item(ObjectID.Wood, 1, 3, 4);
            Goal(w, p, new AIGoal { kind = GoalKind.Drop, item = ObjectID.Wood, slot = 1, count = 3 });
            var skill = Start(w, p, AIInventory.ScriptDropRows(w, p, Observe(w, p), "").Single().inventory);
            bag[65] = bag[1]; bag[1] = default; bag[2] = default;
            skill.Tick(w, p, 5.99f);
            Check(skill.Status == SkillStatus.Running, "drop: moving to cursor and losing a different aux item cannot confirm");
            bag[65] = Item(ObjectID.Wood, 1, 4, 2);
            skill.Tick(w, p, 6f);
            skill.Cleanup(w);
            Check(skill.Status == SkillStatus.Failed && AIInventory.DropFor(AIGoals.Goal).Unconfirmed && !AIInventory.GoalDone(w, p, out _)
                && AIInventory.MovedForGoal(AIGoals.Goal) == 0 && AICraft.Requests.Count == 1,
                "drop: partial reduction at six seconds closes as unconfirmed, without credit or repeat");
        }
        {
            var (w, p, bag) = Setup();
            var plan = AIPlanner.Cur.Plan;
            var step = new PlanStep("drop", "Wood", 5);
            plan.Set("llm:test#1", new[] { step });
            AIGoal NewGoal() => new AIGoal { kind = GoalKind.Drop, item = ObjectID.Wood, count = 5, source = plan.Source };
            bag[1] = Item(ObjectID.Wood, 0, 2);
            bag[2] = Item(ObjectID.Wood, 0, 9);
            Goal(w, p, NewGoal());
            AIInventoryMove Pick(int i) => AIInventory.ScriptDropRows(w, p, Observe(w, p), "").Single(c => c.inventory.from == i).inventory;
            var first = Pick(1);
            var stale = Pick(2);
            AICraft.RefuseQueue = true;
            var rejected = Start(w, p, first);
            AICraft.RefuseQueue = false;
            rejected.Cleanup(w);
            Check(rejected.Status == SkillStatus.Failed && AICraft.Requests.Count == 0 && AIInventory.MovedForGoal(AIGoals.Goal) == 0,
                "drop: rejected request did not move anything or lock the step");
            var accepted = Start(w, p, Pick(1));
            bag[1] = default;
            accepted.Tick(w, p, 1f);
            accepted.Cleanup(w);
            Check(!new InventorySkill(stale).Start(w, p, 2f) && Pick(2).count == 3,
                "drop: stale choice cannot exceed the remaining count");
            var cut = Start(w, p, Pick(2));
            cut.Cleanup(w);
            plan.Hold(new StepResult { Done = 2 }, 3f);
            plan.ResumeHeld();
            Goal(w, p, NewGoal());
            Check(AIInventory.DropUnconfirmed(step) && AIInventory.MovedForGoal(AIGoals.Goal) == 2
                && AIInventory.ScriptDropRows(w, p, Observe(w, p), "").Count == 0 && AICraft.Requests.Count == 2,
                "drop: keep preserves previous stack and prevents a second request after interruption");
            plan.Set("llm:test#2", new[] { new PlanStep("drop", "Wood", 5) });
            Goal(w, p, NewGoal());
            var next = Start(w, p, Pick(2));
            plan.Clear();
            Goal(w, p, NewGoal());
            next.Cleanup(w);
            Check(AICraft.Requests.Count == 3 && Pick(2).count == 5 && !AIInventory.DropFor(AIGoals.Goal).Unconfirmed,
                "drop: a replacement plan may send, late cleanup cannot close the next direct order");
        }
    }

    static void DeliveryObservationChecks()
    {
        DropObservationChecks();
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

        // Cancelled third-party pull followed by designated recipient pickup confirms normal delivery (no false intercept).
        (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
        bag[12] = default;
        floor = ArmorFloor(world, 312, recipient, captureSource: false);
        world.GetOrCreateSystemManaged<InventoryDeliverySourceObservationSystem>().TestUpdate();
        world.EntityManager.Put(floor, new PickUpItemCD { targetEntity = new Entity { Index = 8 }, state = PickUpItemState.IsBeingPickedUp });
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Put(floor, new PickUpItemCD { targetEntity = recipient, state = PickUpItemState.HasBeenPickedUp });
        world.GetOrCreateSystemManaged<InventoryDeliveryObservationSystem>().TestUpdate();
        world.EntityManager.Remove(floor);
        receiverBag[0] = Item(ObjectID.CopperBreastArmor, 1, 75);
        skill.Tick(world, sender, 1);
        Check(skill.Status == SkillStatus.Done && AIInventory.GoalDone(world, sender, out _),
            "cancelled third-party pull followed by designated recipient pickup confirms normal delivery");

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

        // Only the planner's give-first run has a six-second receipt limit.
        try
        {
            (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
            bag[12] = default;
            skill.Tick(world, sender, 7);
            Check(skill.Status == SkillStatus.Running && AIInventory.FloorLeft(AIGoals.Goal) == null,
                "ordinary give: past 6 s after the drop the give still waits for its receipt (as before)");

            AIPlanner.Salvaging = true;
            (world, sender, bag, recipient, receiverBag, skill) = DeliverySetup();
            bag[12] = default;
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
            Check(AIInventory.FloorLeft(same) == null, "GoalSet clears the floor note (the same goal set again)");
        }
        finally { AIPlanner.Salvaging = false; }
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
