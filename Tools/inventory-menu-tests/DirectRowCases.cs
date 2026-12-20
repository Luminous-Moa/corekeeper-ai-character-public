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
    static string Row(AICandidate c) => c == null ? "none" : $"{c.inventory?.mode} {c.inventory?.count} progress={c.progress} mark={c.goalChestDirect} — {c.inventory?.label}";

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
        Check(first != null && AIInventoryMenu.IsGoalChestDirect(first) && first.inventory.mode == "errand_store" && first.inventory.count == 1 && first.progress && first.inventory.label.Contains("chest:3,0"),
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
            var noWay = new ChestBlocks();
            Check(AIInventoryMenu.GoalChestFirst(w, p, o, "", noWay) == null && AIInventoryMenu.ScriptChestErrand(w, p, o, "") == null
                && noWay.Summary(false, "상자", 1000).Kind == StepWhy.ChestNoWay,
                "DIRECT 4: a named chest with no known way gives a route failure and no errand");
            (w, p, b) = Setup(); AIBase.ClearNeeds(); b[0] = Item(ObjectID.IronSword); Remember(new int2(-39, 14), true, 60, 30, (ObjectID.Wood, 3)); AIBase.SealNeeds();
            SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:-39,14" });
            noWay = new ChestBlocks();
            Check(AIInventoryMenu.GoalChestFirst(w, p, o, "", noWay) == null && noWay.Summary(true, "상자", 1000).Kind == StepWhy.ChestNoWay,
                "DIRECT 4: a store to a named chest with no known way keeps the route failure");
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
        Check(direct != null && direct.inventory.mode == "hold" && direct.inventory.from == 0 && direct.progress && direct.inventory.label.Contains("LaserDrillTool") && direct.inventory.label.Contains("손에 들기"),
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
            Check(row != null && row.inventory.mode == "errand_take" && row.inventory.count == 5, "DIRECT WALL: the take errand is offered for the walled chest — " + Row(row));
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

    static void TakeReplacementCases()
    {
        static AIGoal Take(int n, int slot = 0) => new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = n, slot = slot, where = "chest:1,0" };
        var (w, p, bag) = Setup();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIBase.ClearNeeds();
        var tile = new int2(1, 0);
        var (box, contents) = TreeChest(w, 70, tile, (ObjectID.Wood, 8), (ObjectID.Wood, 9));
        var memory = Remember(tile, false, 40, 34, (ObjectID.Wood, 17));
        AIBase.SealNeeds();
        AICraft.Requests.Clear();
        AIInventory.Opened(box);
        var requested = Take(3);
        SetGoal(w, p, requested);
        try
        {
            AIShare.TestQuota = 2;
            int writes = AIShare.TestQuotaUpdates, reads = AIBaseStockReader.TestReadOne;
            var rows = AIInventory.CandidatesFor(w, p, o, "", requested, requested);
            var candidate = rows.Find(r => r.inventory?.mode == "take");
            Check(candidate?.inventory.count == 2 && AIInventory.Stale(w, p, candidate.inventory) == null
                && writes == AIShare.TestQuotaUpdates && reads == AIBaseStockReader.TestReadOne,
                "open chest candidate 3→2 and Stale do not write or clear TakeCut or update stock");
            if (candidate != null)
            {
                var direct = new InventorySkill(candidate.inventory);
                bool started = direct.Start(w, p, 1);
                requested.count = 1;
                direct.Tick(w, p, 2);
                Check(started && direct.Status == SkillStatus.Cancelled && AICraft.Requests.Count == 0, "direct take checks current remainder before posting");
            }
        }
        finally { AIShare.TestQuota = int.MaxValue; AIInventory.CloseChest(); }

        foreach (var replacement in new[] { Take(1), Take(5, 1) })
        {
            SetGoal(w, p, Take(5));
            var row = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
            var skill = row == null ? null : new InventorySkill(row.inventory);
            bool started = skill?.Start(w, p, 3) == true;
            int ends = AIBase.ErrandEndCount;
            SetGoal(w, p, replacement);
            if (started) skill.Tick(w, p, 4);
            var next = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
            Check(started && skill.Status == SkillStatus.Cancelled && AICraft.Requests.Count == 0 && ends == AIBase.ErrandEndCount
                && AIInventory.MovedForGoal(replacement) == 0 && next?.inventory.count == replacement.count && next.inventory.errandSlot == replacement.slot,
                $"old errand sends nothing after take 5 → {replacement.count} slot {replacement.slot}, new request remains available");
        }

        SetGoal(w, p, Take(5));
        AIExperience.OpenRunId = "take-before";
        AIExperience.ChestOks.Clear();
        var posted = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        var pending = posted == null ? null : Run(w, p, posted);
        var after = Take(1, 1);
        SetGoal(w, p, after);
        AIExperience.OpenRunId = "take-after";
        if (AICraft.Requests.Count == 1)
        {
            var request = AICraft.Requests[0];
            contents[request.from] = Item(ObjectID.Wood, 8 - request.count);
            bag[request.to] = Item(ObjectID.Wood, request.count);
        }
        pending?.Tick(w, p, 1);
        Check(pending?.Status == SkillStatus.Cancelled && AICraft.Requests.Count == 1 && AIInventory.MovedForGoal(after) == 0
            && AIExperience.ChestOks.Count == 1 && AIExperience.ChestOks[0].run == "take-before",
            "an observed in-flight receipt stays with its posted run after replacement, without a second send");
        AIExperience.ChestOks.Clear(); AICraft.Requests.Clear();
        SetGoal(w, p, Take(2));
        var unconfirmed = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        var waiting = unconfirmed == null ? null : Run(w, p, unconfirmed);
        var newGoal = Take(1);
        SetGoal(w, p, newGoal);
        waiting?.Tick(w, p, 1);
        Check(waiting?.Status == SkillStatus.Cancelled && AICraft.Requests.Count == 1 && AIInventory.MovedForGoal(newGoal) == 0
            && AIExperience.ChestOks.Count == 0, "an unconfirmed posted take is neither resent nor credited to the replacement goal");
        AIExperience.OpenRunId = "";
        AICraft.Requests.Clear();
        AIBase.TestOutOfView = true;
        try
        {
            memory.items.Clear(); memory.fromTable = true; memory.tableFresh = false;
            SetGoal(w, p, Take(2, -1));
            var stale = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
            memory.tableFresh = true;
            var blocks = new ChestBlocks();
            var confirmed = AIInventoryMenu.GoalChestFirst(w, p, o, "", blocks);
            Check(stale?.inventory.unconfirmedNamed == true && stale.inventory.count == 2 && confirmed == null
                && blocks.Summary(false, "상자", 1000).Kind == StepWhy.NotInChest, "named chest at zero: inspect stale memory, respect a fresh confirmed table");
        }
        finally { AIBase.TestOutOfView = false; }
    }

    static void ExactChestSlotCases()
    {
        var (w, p, bag) = Setup();
        var tile = new int2(1, 0);
        AIBase.ClearNeeds();
        var (chest, contents) = TreeChest(w, 74, tile);
        var invs = w.EntityManager.GetBuffer<InventoryBuffer>(chest);
        var inv = invs[0]; inv.startIndex = 2; inv.size = 34; invs[0] = inv;
        contents[2] = Item(ObjectID.Wood, 9);
        contents[4] = Item(ObjectID.Wood, 2);
        Remember(tile, false, 10, 32, (ObjectID.Wood, 11));
        AIBase.SealNeeds();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var goal = new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, slot = 2, where = "chest:1,0" };
        SetGoal(w, p, goal);
        AICraft.Requests.Clear();
        var row = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        Check(row?.inventory.errandSlot == 2 && row.inventory.count == 2, "take pins the requested chest-relative slot");
        if (row == null) return;
        var skill = Run(w, p, row);
        Check(AICraft.Requests.Count == 1 && AICraft.Requests[0].from == 4 && AICraft.Requests[0].count == 2,
            $"take queues only the pinned stack despite another matching stack: {skill.Reason}");
        if (AICraft.Requests.Count != 1) return;
        bag[AICraft.Requests[0].to] = contents[4]; contents[4] = default;
        skill.Tick(w, p, 1); skill.Tick(w, p, 2);
        Check(AIInventory.MovedForGoal(goal) == 2 && AIInventory.GoalDone(w, p, out _) && AICraft.Requests.Count == 1,
            "receipt credits the exact take once without over-taking");
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 6, slot = 2, where = "chest:1,0" });
        AICraft.Requests.Clear();
        contents[4] = Item(ObjectID.Mushroom, 1);
        var failed = new ChestBlocks();
        Check(AIInventoryMenu.GoalChestFirst(w, p, o, "", failed) == null && failed.Summary(false, "상자", 1000).Kind == StepWhy.NotInChest,
            "a different item in the named slot cannot be replaced by matching stock elsewhere");
        contents[4] = Item(ObjectID.Wood, 1);
        row = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        Check(row?.inventory.count == 1, "the exact take cannot exceed its slot's quantity");
        if (row == null) return;
        skill = new InventorySkill(row.inventory);
        bool started = skill.Start(w, p, 3);
        contents[4] = default;
        skill.Tick(w, p, 3);
        Check(started && skill.ErrandFail == ErrandFailKind.MissingItem && AICraft.Requests.Count == 0,
            "slot emptied before open: no other slot, no transfer");
        var storeGoal = new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 1, slot = 3, where = "chest:1,0" };
        bag[3] = Item(ObjectID.Wood, 2);
        SetGoal(w, p, storeGoal);
        var store = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        int ended = AIBase.ErrandEndCount;
        bag[3] = Item(ObjectID.Wood, 3);
        Check(store != null && !new InventorySkill(store.inventory).Start(w, p, 4) && AIBase.ErrandEndCount == ended
            && AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks()) != null && AICraft.Requests.Count == 0,
            "a pickup between build and start drops a stale row and permits a new choice without a failed errand");
    }

    static void ChestFailureCases()
    {
        var (w, p, b) = Setup();
        AIBase.ClearNeeds();
        var tile = new int2(1, 0);
        var (_, contents) = TreeChest(w, 64, tile, (ObjectID.Wood, 8));
        Remember(tile, false, 180, 35, (ObjectID.Wood, 1));
        AIBase.SealNeeds();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        for (int i = 0; i < 40; i++) b[i] = Item(ObjectID.IronSword, 1);
        foreach (string where in new[] { "chest:1,0", "base:main", "" })
        {
            var blocks = new ChestBlocks();
            SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 3, where = where });
            var row = AIInventoryMenu.GoalChestFirst(w, p, o, "", blocks);
            var failure = blocks.Summary(false, "상자", 1000);
            Check(row == null && failure.Kind == StepWhy.BagNoRoom && !failure.MoveBlocked && failure.Words.Contains("재고 8개") && failure.Words.Contains("내 몫 8개"),
                $"visible Wood overrides stale stock, full bag explains take where={where}: {failure.Words}");
        }
        var idle = AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 3, "chest:1,0", "", out var blocked);
        Check(idle == null && blocked?.Kind == StepWhy.BagNoRoom, "repair/sort idle row shares the full bag cause");
        b[3] = default;
        var invs = w.EntityManager.GetBuffer<InventoryBuffer>(p);
        var inv = invs[0]; inv.objectsGetLockedInPlace = true; invs[0] = inv;
        Check(AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 3, "chest:1,0", "", out blocked) == null &&
            blocked?.Kind == StepWhy.BagNoRoom, "locked empty slot cannot receive the take");
        inv.objectsGetLockedInPlace = false; invs[0] = inv;
        var take = AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 3, "chest:1,0", "", out blocked);
        Check(take != null && blocked == null, "cleared slot allows take");
        AIShare.TestQuota = 0;
        try
        {
            AIChestStock.TestNoWay = true;
            AIShare.TestCutWrites = 0;
            var probe = AIInventoryMenu.ProbeTakeApproach(w, p, o, AIGoals.Goal, "", null, null);
            Check(!probe.Eligible && AIShare.TestCutWrites == 0, "a route probe does not record a share cut");
            var blocks = new ChestBlocks();
            AIInventoryMenu.GoalChestFirst(w, p, o, "", blocks);
            Check(blocks.Summary(false, "상자", 1000).Kind == StepWhy.ShareShort && AIShare.TestCutWrites > 0,
                "old route failure alone cannot turn a zero share into a route block");
            AIShare.TestNearbyQuota = 8;
            blocks = new ChestBlocks();
            AIInventoryMenu.GoalChestFirst(w, p, o, "", blocks);
            Check(blocks.Summary(false, "상자", 1000).Kind == StepWhy.ChestNoWay, "a measured loss of reachable stock explains the cut");
            AIChestStock.TestNoWay = false;
            Check(AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 3, "chest:1,0", "", out blocked) == null &&
                blocked?.Kind == StepWhy.ShareShort, "zero share has its own cause");
            if (take != null)
            {
                AICraft.Requests.Clear();
                var skill = Run(w, p, take);
                Check(skill.Status == SkillStatus.Failed && skill.ErrandFail == ErrandFailKind.ShareShort && AICraft.Requests.Count == 0,
                    $"changed quota before transfer blocks without sending: {skill.Reason}");
            }
        }
        finally { AIShare.TestQuota = int.MaxValue; AIShare.TestNearbyQuota = 0; AIChestStock.TestNoWay = false; }
        contents[0] = default;
        Check(AIInventoryMenu.IdleTakeRow(w, p, o, ObjectID.Wood, 3, "chest:1,0", "", out blocked) == null &&
            blocked?.Kind == StepWhy.NotInChest, "visible empty chest overrides an old positive memory");
        var another = new int2(2, 0);
        TreeChest(w, 65, another, (ObjectID.Wood, 3));
        Remember(another, false, 180, 35, (ObjectID.Wood, 3));
        var first = AIInventoryMenu.GoalChestFirst(w, p, o, "", new ChestBlocks());
        Check(first != null && first.inventory.errandTile.Equals(another), "a usable chest wins over an earlier empty chest");
        Check(AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.Wood, 1, "chest:1,0", "", out blocked) == null &&
            blocked?.Kind == StepWhy.NoItem, "empty store source differs from a full chest");
        b[3] = Item(ObjectID.Wood, 2);
        var store = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.Wood, 1, "chest:1,0", "", out blocked);
        b[3] = default;
        AICraft.Requests.Clear();
        Check(store != null && Run(w, p, store).ErrandFail == ErrandFailKind.NoItem && AICraft.Requests.Count == 0,
            "store source gone before start retains NoItem and sends nothing");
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
        Check(take != null && take.inventory.mode == "errand_take" && take.inventory.errandTile.Equals(new int2(-8, 2)) && take.inventory.label.Contains("chest:-8,2"), "DIRECT RUN D3: the take errand of the remembered chest — " + Row(take));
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
        Check(idle != null && !idle.progress && idle.inventory.mode == "errand_store" && AIInventoryMenu.GoalChestFirst(w, p, o, "") == null,
            "DIRECT RUN F9: an errand into a chest outside the goal's place is no goal progress and says so; the goal's first supply gives none — " + Row(idle));
        if (idle != null)
        {
            var idleSkill = new InventorySkill(idle.inventory);
            Check(idleSkill.ErrandMode == "errand_store" && idleSkill.ErrandItem == ObjectID.CopperOre && idleSkill.ErrandRemaining == 7,
                "DIRECT RUN IDLE-REM: InventorySkill exposes structured ErrandMode/ErrandItem/ErrandRemaining for an in-flight idle deposit");
        }

        // slot>=0 code:tidy store targeting a full chest records StepWhy.NoChestRoom in ChestBlocks and yields no direct row
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        var fullSpot = new int2(4, -7);
        b[16] = Item(ObjectID.IronSword);
        var (_, fullBuf) = TreeChest(w, 25, fullSpot);
        for (int i = 0; i < fullBuf.Length; i++) fullBuf[i] = Item(ObjectID.IronSword);
        Remember(fullSpot, true, 30, 0, (ObjectID.IronSword, 36));
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:4,-7", slot = 16, byCode = true });
        AIBase.SealNeeds();
        o = new AIObservation { pos = AIBody.Pos(w, p) };
        var fullBlocks = new ChestBlocks();
        var fullRow = AIInventoryMenu.GoalChestFirst(w, p, o, "", fullBlocks);
        var fullSum = fullBlocks.Summary(true, "지목한 상자 chest:4,-7", System.DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        Check(fullRow == null && fullSum.Kind == StepWhy.NoChestRoom,
            $"DIRECT RUN SLOT-FULL: slot>=0 store into full chest returns null and records NoChestRoom (kind={fullSum.Kind}, why='{fullSum.Words}')");

        // BAG2-C2 multi-slot (2+2): once IDLE finishes slot 13, the deferred front code:deposit for remaining 2 selects slot 14 without key collision or ChestUnknown
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        var multiSpot = new int2(10, -2);
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(9, 0, -2) });
        b[13] = Item(ObjectID.CopperOre, 2);
        b[14] = Item(ObjectID.CopperOre, 2);
        var (_, multiBuf) = TreeChest(w, 26, multiSpot);
        Remember(multiSpot, true, 30, 36);
        AIBase.SealNeeds();
        o = new AIObservation { pos = AIBody.Pos(w, p) };
        var idleSlot13 = AIInventoryMenu.IdleStoreRow(w, p, o, ObjectID.CopperOre, 2, "chest:10,-2", "");
        bool idlePicked13 = idleSlot13 != null && idleSlot13.inventory.from == 13 && idleSlot13.inventory.count == 2;
        if (idleSlot13 != null)
        {
            var s13 = Run(w, p, idleSlot13);
            b[13] = default; multiBuf[0] = Item(ObjectID.CopperOre, 2);
            s13.Tick(w, p, 1); s13.Tick(w, p, 2);
            bool s13Done = s13.Status == SkillStatus.Done && s13.ErrandRemaining == 0;
            SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, count = 2, where = "chest:10,-2", byCode = true });
            var remBlocks = new ChestBlocks();
            var remRow = AIInventoryMenu.GoalChestFirst(w, p, o, "", remBlocks);
            Check(idlePicked13 && s13Done && remRow != null && remRow.progress && remRow.inventory.from == 14 && remRow.inventory.count == 2,
                $"DIRECT RUN MULTI-SLOT: after IDLE deposits slot 13, deferred code:deposit selects slot 14 with no key collision (done={s13Done}, from={remRow?.inventory?.from}, cnt={remRow?.inventory?.count})");
        }
        else Check(false, "DIRECT RUN MULTI-SLOT: expected IdleStoreRow on slot 13");
    }
}
