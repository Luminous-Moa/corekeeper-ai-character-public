// 2026-11-10 가방상자-결함수정 D1/D5: the player's slots in the order the game's InventoryConverter adds them (Convert,
// InventoryConverter.cs:35-157) with the InventoryBuffers it makes: main 0-49 (sizeX 10 x sizeY 4 = 40 open, maxSize 50,
// extra-size slot = bag), crafting output (cursor) 50, gear 51-58 (head, necklace, chest, legs, ring1, ring2, offhand,
// bag), sell/trash 59-65, vanity 66-68, presets 2-3 gear 69-82, pet 83, lantern 84, upgrade 85, then four pouches
// (pouch slot + its own 10-slot InventoryBuffer starting right after it: 86/87-96, 97/98-107, 108/109-118, 119/120-129).
// Only main and the pouch inventories are InventoryBuffers; every gear, upgrade and cursor slot lies outside them
// (live 2026-11-06: head 51, chest 53, legs 54, vanity 66-68, work/ai-panel-integration-20261106/04-live-verification.md:139).
using Unity.Entities;
using Unity.Transforms;
static partial class Program
{
    const int RHead = 51, RNeck = 52, RChest = 53, RLegs = 54, RRing1 = 55, ROff = 57, RBag = 58, RVanityHead = 66, RPet = 83, RLantern = 84, RUpgrade = 85, RPouch1 = 86, RCursor = 50;
    static (World, Entity, DynamicBuffer<ContainedObjectsBuffer>) RealLayout()
    {
        AIAgent.Cur = new(); AIInventory.Reset(); AIBase.Memories.Clear(); AITeammates.Seen.Clear(); AICraft.Requests.Clear();
        var w = new World(); var p = new Entity { Index = 1 };
        var b = new DynamicBuffer<ContainedObjectsBuffer>(); for (int i = 0; i < 130; i++) b.Add(default); w.EntityManager.PutBuffer(p, b);
        var iv = new DynamicBuffer<InventoryBuffer>();
        iv.Add(new() { startIndex = 0, sizeX = 10, sizeY = 4, extraSize = 0, size = 40, maxSize = 50, extraInventorySizeSlot = RBag });
        for (int k = 0; k < 4; k++) iv.Add(new() { startIndex = RPouch1 + 11 * k + 1, sizeX = 10, sizeY = 0, extraSize = 0, size = 0, maxSize = 10, extraInventorySizeSlot = RPouch1 + 11 * k });
        w.EntityManager.PutBuffer(p, iv); w.EntityManager.PutBuffer(p, new DynamicBuffer<UIActionBuffer>()); w.EntityManager.Put(p, new LocalTransform());
        w.EntityManager.Put(p, new EquipmentCD { helmSlotIndex = RHead, necklaceSlotIndex = RNeck, breastSlotIndex = RChest, pantsSlotIndex = RLegs, ring1SlotIndex = RRing1, ring2SlotIndex = RRing1 + 1, offHandIndex = ROff, bagIndex = RBag, lanternIndex = RLantern, pouch1Index = RPouch1, pouchStride = 11 });
        w.EntityManager.Put(p, new VanitySlotsCD { helmVanitySlotIndex = RVanityHead, breastVanitySlotIndex = RVanityHead + 1, pantsVanitySlotIndex = RVanityHead + 2 });
        w.EntityManager.Put(p, new PetOwnerCD { SlotIndex = RPet });
        w.EntityManager.Put(p, new UpgradeSlotCD { slotIndex = RUpgrade });
        w.EntityManager.Put(p, new CraftingCD { outputSlotIndex = RCursor });
        return (w, p, b);
    }
    static List<AIInventoryMove> Ops(World w, Entity p, int slot, string mode) => AIInventory.MenuMoves(w, p, p, slot, mode, Entity.Null, Entity.Null, "", 1);
    static void RealLayoutCases()
    {
        var (w, p, b) = RealLayout(); b[12] = Item(ObjectID.CopperHelm); Goal(w, p, new() { kind = GoalKind.Explore });
        var equip = Ops(w, p, 12, "equip");
        Check(equip.Exists(m => m.to == RHead && m.destination == "head"), "REAL D1: a helm in the bag can be worn on the head slot that lies in no InventoryBuffer");
        Check(equip.Exists(m => m.to == RVanityHead) && equip.TrueForAll(m => m.to == RHead || m.to == RVanityHead), "REAL D1: the helm's targets are only the head and vanity head slots (slot kind / ObjectType pair)");
        var head = equip.Find(m => m.to == RHead);
        Check(head != null && AIInventory.Stale(w, p, head) == null, "REAL D1: the wear move survives the stale check at the game's slot layout");
        if (head != null)
        {
            var skill = Start(w, p, head); Check(AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "swap", "REAL D1: wearing posts one normal Swap");
            Swap(w, head); skill.Tick(w, p, 1); Check(skill.Status == SkillStatus.Done && b[RHead].objectID == ObjectID.CopperHelm, "REAL D1: the worn helm is observed on the head slot");
        }
        else { Check(false, "REAL D1: wearing posts one normal Swap"); Check(false, "REAL D1: the worn helm is observed on the head slot"); }

        (w, p, b) = RealLayout(); b[12] = Item(ObjectID.CopperHelm, 2); b[RHead] = Item(ObjectID.CopperHelm, 0, 50); Goal(w, p, new() { kind = GoalKind.Explore });
        var swap = Ops(w, p, 12, "equip").Find(m => m.to == RHead); Check(swap != null && swap.beforeTo.objectID == ObjectID.CopperHelm && AIInventory.Stale(w, p, swap) == null, "REAL D1: an occupied head slot is exchanged (the old helm goes to the source bag slot)");
        Check(Ops(w, p, RHead, "unequip").Count > 0, "REAL D1: a worn helm can be taken off into an empty bag slot");

        (w, p, b) = RealLayout(); b[12] = Item(ObjectID.CopperBreastArmor); b[13] = Item(ObjectID.CopperPantsArmor); b[14] = Item(ObjectID.Necklace); b[15] = Item(ObjectID.Ring); b[16] = Item(ObjectID.WoodenShield);
        b[17] = Item(ObjectID.Bag); b[18] = Item(ObjectID.SmallLantern); b[19] = Item(ObjectID.PetDog); b[20] = Item(ObjectID.Pouch); Goal(w, p, new() { kind = GoalKind.Explore });
        (int slot, int to, string name)[] kinds = { (12, RChest, "chest"), (13, RLegs, "legs"), (14, RNeck, "necklace"), (15, RRing1, "ring1"), (16, ROff, "offhand"), (17, RBag, "bag"), (18, RLantern, "lantern"), (19, RPet, "pet"), (20, RPouch1, "pouch1") };
        foreach (var k in kinds) Check(Ops(w, p, k.slot, "equip").Exists(m => m.to == k.to && m.destination == k.name), "REAL D1: " + k.name + " item can be worn on its own slot outside every InventoryBuffer");
        Check(AIInventory.SlotAllows(w, p, RHead, b[12]) != null && AIInventory.SlotAllows(w, p, RChest, b[12]) == null, "REAL D1: a gear slot refuses another kind (chest armor on the head) and takes its own");
        Check(AIInventory.SlotAllows(w, p, RCursor, b[12]) != null, "REAL D1: the cursor (crafting output) slot is still no destination");

        (w, p, b) = RealLayout(); b[RUpgrade] = Item(ObjectID.CopperSword);
        Check(AIInventory.CanRemove(w, p, RHead) && AIInventory.CanRemove(w, p, RUpgrade) && !AIInventory.CanRemove(w, p, RCursor), "REAL D5: worn gear and the upgrade slot can be taken from; the cursor slot cannot");
        Check(AIInventory.SlotAllows(w, p, RUpgrade, Item(ObjectID.CopperSword)) == null && AIInventory.InventoryEnd(w, p, RUpgrade) == RUpgrade + 1, "REAL D5: the player's upgrade slot is a one-slot MoveAmount range");
        Check(AIInventory.InventoryEnd(w, p, 12) == 40 && AIInventory.InventoryEnd(w, p, RPouch1 + 1) == -1, "REAL: main range ends at the open size; an empty pouch inventory has size 0");

        // D5: maintenance moves go into / out of the player's own upgrade slot; the forge (no InventoryBuffer) is only the crafter
        (w, p, b) = RealLayout(); b[12] = Item(ObjectID.CopperSword, 3, 200); b[RChest] = Item(ObjectID.CopperBreastArmor, 1, 100);
        var forge = new Entity { Index = 9 }; w.EntityManager.Put(forge, new ObjectDataCD { objectID = ObjectID.UpgradeForge }); w.EntityManager.Put(forge, new LocalTransform());
        var put = new AIInventoryMove { mode = "maintenance_put", fromEntity = p, toEntity = p, from = 12, to = RUpgrade, count = 1, beforeFrom = b[12], beforeTo = b[RUpgrade], chest = forge, maintenance = new MaintenanceRequest() };
        Check(AIInventory.Stale(w, p, put) == null, "REAL D5: a bag item can be put into the player's upgrade slot (outside every InventoryBuffer)");
        var putWorn = new AIInventoryMove { mode = "maintenance_put", fromEntity = p, toEntity = p, from = RChest, to = RUpgrade, count = 1, beforeFrom = b[RChest], beforeTo = b[RUpgrade], chest = forge, maintenance = new MaintenanceRequest() };
        Check(AIInventory.Stale(w, p, putWorn) == null, "REAL D5: a worn chest armor can be put into the upgrade slot directly");
        var toForge = new AIInventoryMove { mode = "maintenance_put", fromEntity = p, toEntity = forge, from = 12, to = 0, count = 1, beforeFrom = b[12], chest = forge, maintenance = new MaintenanceRequest() };
        Check(AIInventory.Stale(w, p, toForge) != null, "REAL D5: the old forge-inventory target is refused");
        b[RUpgrade] = b[12]; b[12] = default;
        var take = new AIInventoryMove { mode = "maintenance_take", fromEntity = p, toEntity = p, from = RUpgrade, to = 12, count = 1, beforeFrom = b[RUpgrade], beforeTo = b[12], chest = forge, maintenance = new MaintenanceRequest() };
        Check(AIInventory.Stale(w, p, take) == null, "REAL D5: the item is taken back from the own upgrade slot into the main bag");
        var back = Start(w, p, take); b[12] = Item(ObjectID.Wood, 0, 5);   // its slot in the bag was filled before the request's turn
        back.Tick(w, p, 7f); bool waited = back.Status == SkillStatus.Running;
        back.Tick(w, p, 8.5f); back.Cleanup(w);
        Check(waited && back.Status == SkillStatus.Failed && b[RUpgrade].objectID == ObjectID.CopperSword, $"REAL D5: a take back whose slot was filled meanwhile ends failed after its time, the item still in the upgrade slot ({back.Status}: {back.Reason})");
        b[12] = default;
        take.chest = new Entity { Index = 99 }; put.chest = take.chest;   // 검수 1 F3: the forge is gone (removed / its chunk unloaded)
        Check(AIInventory.Stale(w, p, take) == null && AIInventory.Stale(w, p, put) != null, "REAL D5 (검수 1 F3): with the forge gone the item still comes back from the own upgrade slot; a new put needs the forge");

        // D8: quick stack only into a chest that still has room for that kind
        (w, p, b) = RealLayout(); b[12] = Item(ObjectID.Wood, 0, 5); var (box, items) = Chest(w);
        for (int i = 0; i < items.Length; i++) items[i] = Item(ObjectID.Wood, 0, 9999);
        Check(AIInventoryBulk.Matches(w, p, new List<Entity> { box }, false).Count == 0, "D8: a chest full of Wood (no stack room, no empty slot) is no quick-stack target");
        items[3] = default;
        Check(AIInventoryBulk.Matches(w, p, new List<Entity> { box }, false).Count == 1, "D8: the same chest with one empty slot takes the bag's Wood");
    }
}
