// The goal's direct inventory rows on the actual AIInventoryMenu / AIInventory over the life-inventory fake world: the store /
// take goal's first chest errand (GoalChestFirst) and the rules' errand (ScriptChestErrand), the direct hold (ScriptDirectLeaf),
// the idle store errand (IdleStoreRow), the way to a walled-in chest, and the errands run at the chest.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static (Entity, DynamicBuffer<ContainedObjectsBuffer>) TreeChest(World w, int index, int2 tile, params (ObjectID id, int n)[] items)
    {
        var e = new Entity { Index = index }; var buf = new DynamicBuffer<ContainedObjectsBuffer>(); for (int i = 0; i < 36; i++) buf.Add(default);
        for (int i = 0; i < items.Length; i++) buf[i] = Item(items[i].id, items[i].n);
        w.EntityManager.PutBuffer(e, buf); var iv = new DynamicBuffer<InventoryBuffer>(); iv.Add(new() { size = 36, sizeX = 9, sizeY = 4, maxSize = 36, extraInventorySizeSlot = -1 }); w.EntityManager.PutBuffer(e, iv);
        w.EntityManager.Put(e, new LocalTransform { Position = new float3(tile.x, 0, tile.y) }); w.EntityManager.Put(e, new ObjectDataCD { objectID = ObjectID.Chest }); w.EntityManager.Put(e, new InventoryAutoTransferEnabledCD());
        return (e, buf);
    }
    static AIBase.ChestMem Remember(int2 tile, bool placed, long ago, int free, params (ObjectID id, int n)[] items)
    {
        var m = new AIBase.ChestMem { id = ObjectID.Chest, tile = tile, placed = placed, slots = 36, free = free, openedUnix = ago < 0 ? 0 : System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ago };
        foreach (var x in items) m.items[x.id] = x.n;
        AIBase.Memories.Add(m); return m;
    }
    static void SetGoal(World w, Entity p, AIGoal goal) { AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal); }
    static InventorySkill Run(World w, Entity p, AICandidate row)
    {
        var skill = new InventorySkill(row.inventory);
        if (skill.Start(w, p, 0)) skill.Tick(w, p, 0);
        return skill;
    }
    static string Row(AICandidate c) => c == null ? "none" : $"{c.inventory?.mode} {c.inventory?.count} progress={c.progress} mark={c.goalChestDirect} — {c.desc}";

    // 실기5 고칠 것 4 · 검수2 2 · 실기4 작은 것 · 실기3 결함 4: a store / take goal naming its chest gets that chest's errand from the
    // first supply (the goal's remainder; a take: up to what the chest was seen holding); none for a chest with no known way or no
    // room, and no other chest stands in for a named one; a goal naming no chest gets the rules' errand, marked the same way; the
    // rows the craft rules load later carry no mark
    static void DirectFirstSupply()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.IronSword); Remember(new int2(3, 0), false, 60, 30); Remember(new int2(-3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var first = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        Check(first != null && AIInventoryMenu.IsGoalChestDirect(first) && first.inventory.mode == "errand_store" && first.inventory.count == 1 && first.progress && first.desc.Contains("chest:3,0"),
            "DIRECT 1: a store goal naming its chest gets the chest's store errand from the first supply, marked — " + Row(first));
        Check(first != null && AIInventory.Stale(w, p, first.inventory) == null, "DIRECT 1: the errand is current (it can be chosen)");
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); Remember(new int2(-3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:3,0" });
        first = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        Check(first != null && first.inventory.mode == "errand_store" && first.inventory.count == 10 && first.progress, "DIRECT 2: a store goal to chest:3,0 stores the remainder 10 — " + Row(first));
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 4)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        first = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        Check(first != null && AIInventoryMenu.IsGoalChestDirect(first) && first.inventory.mode == "errand_take" && first.inventory.count == 2 && first.progress,
            "DIRECT 3: a take goal naming its chest takes 2 of the remembered 4 — " + Row(first));
        AIApproach.TestNoRoute = true;
        try
        {
            Check(AIInventoryMenu.GoalChestFirst(w, p, o, "") == null && AIInventoryMenu.ScriptChestErrand(w, p, o, "") == null,
                "DIRECT 4: a named chest with no known way gives no errand (no row that fails at once)");
            (w, p, b) = Setup(); AIBase.ClearNeeds(); b[0] = Item(ObjectID.IronSword); Remember(new int2(-39, 14), true, 60, 30, (ObjectID.Wood, 3)); AIBase.SealNeeds();
            SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:-39,14" });
            Check(AIInventoryMenu.GoalChestFirst(w, p, o, "") == null, "DIRECT 4: a store to a named chest with no known way gives no errand either");
        }
        finally { AIApproach.TestNoRoute = false; }
        Check(AIInventoryMenu.GoalChestFirst(w, p, o, "") is AICandidate withWay && withWay.inventory.mode == "errand_store", "DIRECT 4: with a known way the same goal gets its errand");
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10 });
        first = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        Check(first != null && AIInventoryMenu.IsGoalChestDirect(first) && first.inventory.mode == "errand_store", "DIRECT 5: a store goal naming no chest gets the rules' store errand, marked — " + Row(first));
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10);
        var full = new (ObjectID, int)[36]; for (int i = 0; i < 36; i++) full[i] = (ObjectID.IronSword, 1);
        TreeChest(w, 44, new int2(1, 0), full); Remember(new int2(1, 0), false, 60, 0, (ObjectID.IronSword, 36)); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:1,0" });
        Check(AIInventoryMenu.GoalChestFirst(w, p, o, "") == null && AIInventoryMenu.ScriptChestErrand(w, p, o, "") == null,
            "DIRECT 6: a named chest in view with no room gives no errand, and no other chest stands in for it");
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[16] = Item(ObjectID.IronSword); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hand" });
        Check(AIInventoryMenu.GoalChestFirst(w, p, o, "") == null, "DIRECT 7: a hold goal gets no chest errand from the first supply");
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 5)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3 });
        first = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        var later = AIInventoryMenu.ScriptChestErrand(w, p, o, "");
        Check(first != null && first.goalChestDirect && AIInventoryMenu.IsGoalChestDirect(first) && first.inventory.mode == "errand_take" && first.inventory.count == 3
            && later != null && later.key == first.key && !later.goalChestDirect && !AIInventoryMenu.IsGoalChestDirect(later),
            "DIRECT 8: a take of Wood 3 naming no chest is marked by the first supply; the same errand loaded later is not — " + Row(first));
    }

    // 실기3 결함 3b · 검수2 3: the hold goal's own move is a direct row (ScriptDirectLeaf) — the goal item's own hotbar slot first; a
    // hold goal naming a hotbar slot that holds gear takes that slot (the goal's only way), and no other slot is goal progress
    static void DirectHold()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.LaserDrillTool); b[1] = Item(ObjectID.MiningPick); b[6] = Item(ObjectID.CopperSword);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.LaserDrillTool, count = 1, where = "hand" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var direct = AIInventoryMenu.ScriptDirectLeaf(w, p, o, "");
        Check(direct != null && direct.inventory.mode == "hold" && direct.inventory.from == 0 && direct.progress && direct.desc.Contains("LaserDrillTool") && direct.desc.Contains("손에 들기"),
            "DIRECT HOLD 1: a hold goal's own hold is a direct row from the item's hotbar slot — " + Row(direct));
        Check(direct != null && AIInventory.Stale(w, p, direct.inventory) == null, "DIRECT HOLD 1: the row is current");
        if (direct != null)
        {
            var skill = Run(w, p, direct);
            Check(skill.Status != SkillStatus.Failed, "DIRECT HOLD 1: the row starts as an inventory move — " + skill.Reason);
        }
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.CopperHelm); b[1] = Item(ObjectID.MiningPick); b[16] = Item(ObjectID.IronSword);
        for (int i = 2; i < 10; i++) b[i] = Item(ObjectID.Wood, 1);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hotbar:0" });
        var moves = AIInventory.MenuMoves(w, p, p, 16, "hold", Entity.Null, Entity.Null, "", 1);
        Check(moves.Exists(m => m.to == 0 && m.goal != null), "DIRECT HOLD 2: the hotbar slot the hold goal names is offered even with gear in it (the goal's way) — " + string.Join(" | ", moves.ConvertAll(m => m.label)));
        Check(!moves.Exists(m => m.to != 0 && m.goal != null), "DIRECT HOLD 2: other slots are no goal progress (the goal named hotbar 0)");
        direct = AIInventoryMenu.ScriptDirectLeaf(w, p, o, "");
        Check(direct != null && direct.inventory.mode == "hold" && direct.inventory.to == 0 && direct.progress, "DIRECT HOLD 2: the direct row moves the sword into the named hotbar 0 — " + Row(direct));
    }

    // 실기4 결함 6: a chest with no walkable tile round it is reached through one of the walls round it — the errand is offered with
    // its way, and its walk digs that wall away (TunnelSkill, target wall)
    static void DirectWalledChest()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 5)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 5, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) }; var memory = AIBase.OwnChests().Find(m => m.tile.x == 3);
        AICraft.TestNoStands = true; AICraft.TestWallStands = null; AIBase.TestOutOfView = true;
        try
        {
            AIInventory.ErrandRoute(w, p, memory, out int none);
            Check(none < 0 && AIInventoryMenu.GoalChestFirst(w, p, o, "") == null, "DIRECT WALL: setup — no walkable tile and no known wall round the chest: no way, no errand");
            AICraft.TestWallStands = new List<int2> { new int2(2, 0), new int2(3, 1) }; AIApproach.TestWalls = 1;
            string route = AIInventory.ErrandRoute(w, p, memory, out int steps);
            Check(steps >= 0 && route.Contains("부술"), "DIRECT WALL: a chest closed in by walls has a way through a wall round it — " + route);
            var chestStands = typeof(AIInventory).GetMethod("ChestStands", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            List<int2> Stands(out bool isWall) { isWall = false; if (chestStands == null) return new List<int2>(); var a = new object[] { w, p, memory, false }; var r = (List<int2>)chestStands.Invoke(null, a); isWall = (bool)a[3]; return r; }
            var stands = Stands(out bool wall);
            Check(wall && stands.Count == 2 && stands[0].Equals(new int2(2, 0)), "DIRECT WALL: its stands are the wall tiles round it (marked as walls)");
            var row = AIInventoryMenu.GoalChestFirst(w, p, o, "");
            Check(row != null && row.inventory.mode == "errand_take" && row.inventory.count == 5 && row.desc.Contains("부술"), "DIRECT WALL: the take errand is offered and says the way with the wall to break — " + Row(row));
            if (row != null)
            {
                TunnelSkill.LastWall = false; TunnelSkill.LastTarget = default; Run(w, p, row);
                Check(TunnelSkill.LastWall && TunnelSkill.LastTarget.Equals(new int2(2, 0)), $"DIRECT WALL: the errand's walk targets that wall as a wall to dig away (target {TunnelSkill.LastTarget.x},{TunnelSkill.LastTarget.y}, wall {TunnelSkill.LastWall})");
            }
            AICraft.TestNoStands = false;
            var plain = Stands(out wall);
            Check(chestStands != null && plain.Count > 0 && !wall, "DIRECT WALL: a chest with a walkable tile round it keeps its walkable stands");
        }
        finally { AICraft.TestNoStands = false; AICraft.TestWallStands = null; AIBase.TestOutOfView = false; AIApproach.TestWalls = 0; }
    }

    // 상자 트리 재설계 D3 · D4 · 검수 1 F9: the errand rows run at the chest — a take from a chest that differs from its memory tells the
    // contents and moves nothing; a store queues one move of the chosen amount and ends with the goal done; an errand into a chest
    // outside the goal's place is no goal progress and says so
    static void DirectErrandRuns()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.Wood, 3); b[1] = Item(ObjectID.Mushroom, 1);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 1 });
        TreeChest(w, 22, new int2(-8, 2), (ObjectID.Mushroom, 2)); Remember(new int2(-8, 2), false, 600, 33, (ObjectID.Wood, 4), (ObjectID.Mushroom, 2));
        AIBase.SealNeeds();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIBase.TestOutOfView = true;
        AICandidate take;
        try { take = AIInventoryMenu.ScriptChestErrand(w, p, o, ""); }
        finally { AIBase.TestOutOfView = false; }
        Check(take != null && take.inventory.mode == "errand_take" && take.desc.Contains("chest:-8,2") && take.desc.Contains("고르면 그 상자로 걸어가 열고 꺼내"), "DIRECT RUN D3: the take errand of the remembered chest — " + Row(take));
        if (take != null)
        {
            w.EntityManager.Put(p, new LocalTransform { Position = new float3(-7, 0, 2) });   // the walk arrives next to the chest (the fake walk does not move the body)
            var skill = Run(w, p, take);
            for (int t = 1; t < 6 && skill.Status == SkillStatus.Running; t++) skill.Tick(w, p, t);
            Check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("열어 보니 기억과 다름: Wood 기억 4개 → 지금 0개") && !AIInventory.ChestIsOpen && AICraft.Requests.Count == 0,
                "[" + skill.Reason + "] DIRECT RUN D3: arriving to a chest that differs from the memory tells the actual contents and moves nothing");
        }

        (w, p, b) = Setup(); AIBase.ClearNeeds();
        var spot = new int2(37, -12); w.EntityManager.Put(p, new LocalTransform { Position = new float3(35, 0, -12) });
        b[13] = Item(ObjectID.CopperOre, 7); b[0] = Item(ObjectID.Wood, 20);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, count = 7 });
        var (box, items) = TreeChest(w, 23, spot); Remember(spot, true, 30, 36); AIBase.SealNeeds();
        o = new AIObservation { pos = AIBody.Pos(w, p) };
        var store = AIInventoryMenu.GoalChestFirst(w, p, o, "");
        Check(store != null && store.inventory.mode == "errand_store" && store.inventory.count == 7 && store.progress, "DIRECT RUN D4: the store errand for the goal's 7 — " + Row(store));
        if (store != null)
        {
            AICraft.Requests.Clear();
            var skill = Run(w, p, store);
            Check(AIInventory.ChestIsOpen && AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "move" && AICraft.Requests[0].count == 7, "DIRECT RUN D4: at the chest the errand opens it and queues one MoveAmount of 7");
            b[13] = default; items[0] = Item(ObjectID.CopperOre, 7); skill.Tick(w, p, 1); skill.Tick(w, p, 2);
            Check(skill.Status == SkillStatus.Done && !AIInventory.ChestIsOpen && AIInventory.GoalDone(w, p, out _), "DIRECT RUN D4: the receipt is observed, the chest closed and the store goal completed");
        }

        (w, p, b) = Setup(); AIBase.ClearNeeds(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(35, 0, -12) });
        b[13] = Item(ObjectID.CopperOre, 7); SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, count = 7, where = "chest:99,99" });
        TreeChest(w, 24, spot); Remember(spot, true, 30, 36); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        var idle = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.CopperOre, 7, "chest:37,-12", "");
        Check(idle != null && !idle.progress && idle.desc.Contains("목표의 장소(chest:99,99) 밖 상자라 목표 진척에 안 셈") && AIInventoryMenu.GoalChestFirst(w, p, o, "") == null,
            "DIRECT RUN F9: an errand into a chest outside the goal's place is no goal progress and says so; the goal's first supply gives none — " + Row(idle));
    }
}
