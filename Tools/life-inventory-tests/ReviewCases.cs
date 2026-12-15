// 검수 1 (2026-11-10, work/2026-11/2026-11-10-가방상자-결함수정/review-1.md): F2 the errand walks the known way (TunnelSkill)
// and its errand says that way; F8 the store errand keeps the goal's reserve and the storable-kind rule.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static void ReviewCases()
    {
        // F2: a far remembered chest — the leaf says the known way, the errand walks it with the wall-breaking walk
        var (w, p, b) = Setup(); var (chest, box) = Chest(w); w.EntityManager.Put(chest, new LocalTransform { Position = new float3(6, 0, 0) });
        AIBase.Memories.Clear(); AIBase.Memories.Add(new() { id = ObjectID.Chest, tile = new int2(6, 0), slots = 8, free = 7, openedUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(), items = new() { [ObjectID.Wood] = 5 } });
        box[0] = Item(ObjectID.Wood, 0, 5);
        Goal(w, p, new() { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:6,0" });
        var sel = new LifeSelection { Branch = "inventory", Mode = "take", Where = "chest:6,0", RequestedCount = 2, MatchesGoal = true, Goal = AIGoals.Goal };
        var take = AIInventory.LifeErrands(w, p, Observe(w, p), "", sel, ChestMemory(sel.Where), out _).Find(c => c.inventory.mode == "errand_take");
        string route = AIInventory.ErrandRoute(w, p, ChestMemory(sel.Where), out int steps);
        Check(take != null && steps == 3 && route.Contains("아는 길 3칸, 부술 벽 0개, 예상 약 1초") && !route.Contains("여기서 6칸"), "검수 1 F2: the errand route says the known way (tiles, walls, time), as the move choices do");
        AIApproach.TestWalls = 1;
        int plans = TunnelSkill.PlanStarted, fasts = TunnelSkill.FastStarted;
        var skill = new InventorySkill(take.inventory); skill.Start(w, p, 0); skill.Tick(w, p, 0); AIApproach.TestWalls = 0;
        Check(TunnelSkill.PlanStarted == plans + 1 && TunnelSkill.FastStarted == fasts + 1 && skill.Status == SkillStatus.Failed && skill.Reason.Contains("손 닿는 거리(2칸) 안에 들지 못함"), "검수 1 F2: the errand walks with the remembered-chest walk (walls broken on the way), and says when the chest is not in reach on arrival");
        // F8: the goal's reserve stays (Wood 30, keep 10 → 20); an unnamed store leaves non-storable kinds
        (w, p, b) = Setup(); (chest, box) = Chest(w); AIBase.Memories[0].openedUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(); AIBase.Memories[0].slots = 8; AIBase.Memories[0].free = 8;
        b[0] = Item(ObjectID.Wood, 0, 30); b[1] = Item(ObjectID.CopperSword);
        Goal(w, p, new() { kind = GoalKind.Store, item = ObjectID.Wood, keep = 10, where = "chest:1,0" });
        sel = new LifeSelection { Branch = "inventory", Mode = "store", Where = "chest:1,0", MatchesGoal = true, Goal = AIGoals.Goal };
        var stores = AIInventory.LifeErrands(w, p, Observe(w, p), "", sel, ChestMemory(sel.Where), out _).FindAll(c => c.inventory.mode == "errand_store");
        Check(stores.Count == 1 && stores[0].inventory.count == 20, "검수 1 F8: the store errand keeps the goal's reserve (30 Wood, keep 10: 20 go)");
        Goal(w, p, new() { kind = GoalKind.Store, where = "chest:1,0" });
        sel = new LifeSelection { Branch = "inventory", Mode = "store", Where = "chest:1,0", MatchesGoal = true, Goal = AIGoals.Goal };
        stores = AIInventory.LifeErrands(w, p, Observe(w, p), "", sel, ChestMemory(sel.Where), out _).FindAll(c => c.inventory.mode == "errand_store");
        Check(stores.TrueForAll(c => c.inventory.beforeFrom.objectID == ObjectID.Wood) && stores.Count == 1, "검수 1 F8: an unnamed store offers only storable kinds (the sword stays)");
    }
}
