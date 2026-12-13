// V6 (사용자 결정 2026-11-10, work/2026-11/2026-11-10-무기선택지-최적화/report.md): the chosen-hand record holds only a
// weapon / what mines, an invalid record is forgotten, and a hand swap protects the held item and gear.
// The player slots are the game's layout (RealLayout: main 0-49 in InventoryBuffer[0], gear 51-58 outside every buffer).
using Unity.Entities;
static partial class Program
{
    static void Held(World w, Entity p, int slot, ContainedObjectsBuffer item) => w.EntityManager.Put(p, new EquippedObjectCD { equippedSlotIndex = slot, containedObject = item });
    static void HoldDone(World w, Entity p, int slot) => AIInventory.Completed(w, p, new AIInventoryMove { mode = "hold", to = slot }, "held");
    static void V6Cases()
    {
        // 2: a held helm is no chosen weapon (before: S.weapon = the helm, every attack / break choice removed)
        var (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[6] = Item(ObjectID.CopperHelm); b[12] = Item(ObjectID.CopperSword); Held(w, p, 6, b[6]); HoldDone(w, p, 6);
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out _) && !AIInventory.TryChosenHand(w, p, true, out _, out _, out _), "V6 2: holding a helm records neither a chosen weapon nor a chosen pick");
        b[7] = Item(ObjectID.WoodenShield); Held(w, p, 7, b[7]); HoldDone(w, p, 7);
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out _), "V6 2: holding a shield (Offhand) records no chosen weapon");
        // a held weapon is the chosen weapon; when its slot changes the record is forgotten (4), also after it comes back
        b[5] = Item(ObjectID.IronSword); Held(w, p, 5, b[5]); HoldDone(w, p, 5);
        Check(AIInventory.TryChosenHand(w, p, false, out int chosen, out _, out _) && chosen == 5, "V6 2: holding a sword records it as the chosen weapon");
        var sword = b[5]; b[5] = Item(ObjectID.CopperHelm);
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out _), "V6 4: a chosen weapon whose slot changed is forgotten (false: the default rule applies)");
        b[5] = sword;
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out _), "V6 4: the forgotten record does not come back with the item");
        b[5] = Item(ObjectID.IronSword, 0, 0); Held(w, p, 5, b[5]); HoldDone(w, p, 5);   // broken (durability 0)
        Check(!AIInventory.TryChosenHand(w, p, false, out _, out _, out _), "V6 4: a broken chosen weapon is forgotten (the default rule: a working weapon first)");
        // 3: a mining weapon is both the chosen weapon and the chosen pick
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        b[4] = Item(ObjectID.LaserDrillTool); Held(w, p, 4, b[4]); HoldDone(w, p, 4);
        Check(AIInventory.TryChosenHand(w, p, false, out int ws, out _, out _) && ws == 4 && AIInventory.TryChosenHand(w, p, true, out int ps, out _, out _) && ps == 4, "V6 3: a held LaserDrillTool is the chosen weapon and the chosen pick (no swap to fight or to mine)");
        // The body keeps the held item, equipment and tools when making room.
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore });
        for (int i = 0; i < 10; i++) b[i] = Item(ObjectID.MiningPick);
        b[9] = Item(ObjectID.Wood, 0, 2); b[8] = Item(ObjectID.Ring); b[1] = Item(ObjectID.Wood, 0, 5); b[20] = Item(ObjectID.CopperSword); Held(w, p, 9, b[9]);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) == 1 && b[1].objectID == ObjectID.CopperSword
            && b[9].objectID == ObjectID.Wood && b[8].objectID == ObjectID.Ring,
            "V6 6: a swap uses the free material slot and leaves the held item and gear in place");
        b[1] = Item(ObjectID.MiningPick); b[20] = Item(ObjectID.CopperSword);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) < 0 && b[20].objectID == ObjectID.CopperSword,
            "V6 6: a hotbar of tools, the held item and gear leaves no slot for a swap");
        for (int i = 0; i < 10; i++) b[i] = Item(i % 2 == 0 ? ObjectID.CopperHelm : ObjectID.Ring);
        Check(BodyHands.WeaponSlotForAttack(w, p, out _, out _) < 0 && b[20].objectID == ObjectID.CopperSword,
            "V6 6: a hotbar of gear leaves the bag item untouched");
    }
}
