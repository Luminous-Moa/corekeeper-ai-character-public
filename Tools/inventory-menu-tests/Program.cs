// Run: powershell -File Tools/inventory-menu-tests/run.ps1
// The goal's direct inventory rows on the actual AIInventoryMenu + AIInventory over the life-inventory fake world (no game, no model).
using Unity.Entities;
using Unity.Transforms;
static partial class Program
{
    static int count, failed;
    static void Check(bool ok, string message) { Console.WriteLine((ok ? "PASS " : "FAIL ") + message); count++; if (!ok) failed++; }
    static ContainedObjectsBuffer Item(ObjectID id, int state = 100) => new() { objectData = new() { objectID = id, amount = state } };
    static (World, Entity, DynamicBuffer<ContainedObjectsBuffer>) Setup()
    {
        AIAgent.Cur = new(); AIInventory.Reset(); AIBase.Memories.Clear(); AITeammates.Seen.Clear(); AICraft.NextTick = 1; AICraft.SettledTick = 0;
        var w = new World(); var p = new Entity { Index = 1 };
        var b = new DynamicBuffer<ContainedObjectsBuffer>(); for (int i = 0; i < 70; i++) b.Add(default); w.EntityManager.PutBuffer(p, b);
        var iv = new DynamicBuffer<InventoryBuffer>();
        // 2026-11-10 가방상자-결함수정: as in the game (InventoryConverter.cs:37-57) the gear slots lie in no InventoryBuffer
        iv.Add(new() { startIndex = 0, size = 40, sizeX = 10, sizeY = 4, maxSize = 40, extraInventorySizeSlot = 47 });
        w.EntityManager.PutBuffer(p, iv); w.EntityManager.PutBuffer(p, new DynamicBuffer<UIActionBuffer>()); w.EntityManager.Put(p, new LocalTransform());
        w.EntityManager.Put(p, new EquipmentCD { helmSlotIndex = 40, breastSlotIndex = 41, pantsSlotIndex = 42, necklaceSlotIndex = 43, ring1SlotIndex = 44, ring2SlotIndex = 45, offHandIndex = 46, bagIndex = 47, lanternIndex = 48, pouch1Index = 49 });
        return (w, p, b);
    }
    static int Main()
    {
        DirectFirstSupply(); DirectHold(); DirectWalledChest(); DirectErrandRuns();
        ChestFailureCases();
        ExactChestSlotCases();
        TakeReplacementCases();
        WalkStage5aMenuChecks();
        ChestPointMenuChecks();
        Console.WriteLine($"INVENTORY DIRECT ROW CHECKS {count}, FAILED {failed}");
        return failed;
    }
}
