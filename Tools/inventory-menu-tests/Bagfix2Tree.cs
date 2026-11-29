// 가방상자 실기결함 (2026-11-10, work/2026-11/2026-11-10-가방상자-실기/analysis.md) on the actual bag menu:
//   5 the menu walked to the same item and cancelled again and again (27 times '인벤토리 → 착용 장비 → head 51 → 전체 취소')
//   7 '손에 들기' offered for the item already in the hand (#809-#823, hotbar 8 InventoryChest held, three times)
using Unity.Entities;
using Unity.Mathematics;
static partial class Program
{
    // enter → the category holding `slot` → that item: its operations
    static List<AICandidate> ItemOps(World w, Entity p, AIObservation o, int slot)
    {
        AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
        var names = AIInventoryMenu.Candidates(w, p, o, "").FindAll(c => c.inventoryMenu != null && c.inventoryMenu.action.StartsWith("category:", System.StringComparison.Ordinal)).ConvertAll(c => c.inventoryMenu.action);
        foreach (var name in names)
        {
            AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));   // each category from a fresh look (offered tokens change per step)
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), name));
            var item = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:" + slot);
            if (item != null) { Go(w, p, item); return AIInventoryMenu.Candidates(w, p, o, ""); }
        }
        return new List<AICandidate>();
    }
    static void Bagfix2Tree()
    {
        // 7: hotbar 8 holds the chest item and the hand holds it — no '손에 들기' on it
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); SetGoal(w, p, new AIGoal { kind = GoalKind.Other });
        b[8] = Item(ObjectID.Wood, 5); b[2] = Item(ObjectID.CopperSword);
        w.EntityManager.Put(p, new EquippedObjectCD { equippedSlotIndex = 8, containedObject = b[8] });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var ops = ItemOps(w, p, o, 8);
        Check(ops.Count > 0 && Pick(ops, "operation:hold") == null, "실기결함 7: the item in the hand offers no '손에 들기' (" + string.Join(", ", ops.ConvertAll(c => c.inventoryMenu?.action)) + ")");
        ops = ItemOps(w, p, o, 2);
        Check(Pick(ops, "operation:hold") != null, "실기결함 7: another hotbar item still offers '손에 들기'");

        // 5: three looks entered and cancelled without a choice and without a body action — the entry is held
        (w, p, b) = Setup(); AIBase.ClearNeeds(); SetGoal(w, p, new AIGoal { kind = GoalKind.Place, item = ObjectID.Chest, count = 15, where = "tile:-40,10" });
        b[8] = Item(ObjectID.Chest, 3); b[12] = Item(ObjectID.CopperHelm); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset();
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        var root = AIInventoryMenu.Candidates(w, p, o, "");
        Check(Pick(root, "enter") == null, "실기결함 5: after 3 looks cancelled without a choice and no body action the bag menu entry is held (" + string.Join(" | ", root.ConvertAll(c => c.desc)) + ")");
        Bagfix2TreeAfter(w, p, b, o);
    }
}
