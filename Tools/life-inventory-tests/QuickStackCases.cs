using Unity.Entities;
static partial class Program
{
    static DynamicBuffer<LockedObjectsBuffer> Locks(World w, Entity p, int n = 70)
    {
        var l = new DynamicBuffer<LockedObjectsBuffer>(); for (int i = 0; i < n; i++) l.Add(default);
        w.EntityManager.PutBuffer(p, l); return l;
    }
    static void QuickStackCases()
    {
        // ---- the one helper every direct bag swap goes through
        var (w, p, b) = Setup(); var locks = Locks(w, p);
        b[5] = Item(ObjectID.Wood, 0, 20); b[12] = Item(ObjectID.CopperSword);
        locks[12] = new LockedObjectsBuffer { Value = true };
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.Wood && locks[5].Value && !locks[12].Value,
            "quick stack: a buffer swap takes the lock along with the locked item (slot 12 → 5)");
        locks[5] = default; locks[30] = new LockedObjectsBuffer { Value = true };
        b[30] = default;
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 30);
        Check(b[30].objectID == ObjectID.CopperSword && b[5].objectID == ObjectID.None && !locks[30].Value && !locks[5].Value,
            "quick stack: an item moved into a locked empty slot — the empty slot's lock does not go onto the item, and no lock is left on the slot that is empty now (as the game's own swap)");
        (w, p, b) = Setup(); locks = Locks(w, p);
        b[5] = default; b[12] = Item(ObjectID.CopperSword); locks[12] = new LockedObjectsBuffer { Value = true };
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        bool toEmpty = b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.None && locks[5].Value && !locks[12].Value;
        b[12] = Item(ObjectID.Wood, 0, 20);
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(toEmpty && b[12].objectID == ObjectID.CopperSword && b[5].objectID == ObjectID.Wood && locks[12].Value && !locks[5].Value,
            "quick stack: a locked item moved into an empty slot takes its lock and the slot it left is unlocked; exchanged with an unlocked item the two locks change places");
        (w, p, b) = Setup();
        b[5] = Item(ObjectID.Wood, 0, 20); b[12] = Item(ObjectID.CopperSword);
        AIQuickStack.SwapSlots(w.EntityManager, p, b, 5, 12);
        Check(b[5].objectID == ObjectID.CopperSword && b[12].objectID == ObjectID.Wood, "quick stack: an entity with no lock buffer: the items are exchanged as before");
        // the production hand choice (BodyHands: AIBody's own lines) — a locked bag weapon brought into the hotbar keeps its lock
        (w, p, b) = RealLayout(); Goal(w, p, new() { kind = GoalKind.Explore }); locks = Locks(w, p, b.Length);
        b[20] = Item(ObjectID.CopperSword); locks[20] = new LockedObjectsBuffer { Value = true };
        int hot = BodyHands.WeaponSlotForAttack(w, p, out _, out string handSwap);
        Check(hot >= 0 && hot < 10 && b[hot].objectID == ObjectID.CopperSword && locks[hot].Value && !locks[20].Value,
            $"quick stack: the attack hand's bag weapon swapped into hotbar slot {hot} brings its lock; the bag slot it left is unlocked ('{handSwap}')");
    }
}
