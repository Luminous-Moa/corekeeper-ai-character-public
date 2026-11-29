// 가방상자 실기3 검수 2 (review-2.md, 2026-11-11): the follow-up fixes on the actual AIInventoryMenu / AIInventory.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    // 검수 2 고칠 것 3: a hold goal naming a hotbar slot that holds gear (hold IronSword where=hotbar:0, a helm there) — the
    // gear-slot exclusion took the goal's only way away; the bag menu and the chest errand take the named slot (ChestHoldSlot)
    static void Bagfix4NamedHold()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.CopperHelm); b[1] = Item(ObjectID.MiningPick); b[16] = Item(ObjectID.IronSword);
        for (int i = 2; i < 10; i++) b[i] = Item(ObjectID.Wood, 1);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hotbar:0" });
        var moves = AIInventory.MenuMoves(w, p, p, 16, "hold", Entity.Null, Entity.Null, "", 1);
        Check(moves.Exists(m => m.to == 0 && m.goal != null), "검수2 3: the hotbar slot the hold goal names is offered even with gear in it (the goal's way) — " + string.Join(" | ", moves.ConvertAll(m => m.label)));
        Check(!moves.Exists(m => m.to != 0 && m.goal != null), "검수2 3: other slots are no goal progress (the goal named hotbar 0)");
        // the chest errand: the leaf names hotbar 0, and the errand at the chest swaps into hotbar 0
        (w, p, b) = Setup(); AIBase.ClearNeeds(); AICraft.Requests.Clear();
        b[0] = Item(ObjectID.CopperHelm); b[1] = Item(ObjectID.MiningPick); for (int i = 2; i < 10; i++) b[i] = Item(ObjectID.Wood, 1);
        b[16] = Item(ObjectID.IronSword);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hotbar:0" });
        b[16] = default;
        TreeChest(w, 41, new int2(1, 0), (ObjectID.Wood, 1), (ObjectID.IronSword, 1)); Remember(new int2(1, 0), true, 60, 34, (ObjectID.Wood, 1), (ObjectID.IronSword, 1)); AIBase.SealNeeds();   // the sword in chest slot 1 (not slot 0 = hotbar 0)
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:1:0"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.IronSword));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestop:errand_hold"));
        var leaf = AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && leaf.desc.Contains("핫바 0에 넣어 손에 듦") && leaf.progress, "검수2 3: the chest hold leaf names the goal's hotbar 0 and is goal progress — " + leaf?.desc);
        if (leaf != null)
        {
            Run(w, p, leaf);
            Check(AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "swap" && AICraft.Requests[0].to == 0,
                "검수2 3: the errand at the chest swaps into the slot its leaf named (hotbar 0) — " + (AICraft.Requests.Count > 0 ? AICraft.Requests[0].mode + " to " + AICraft.Requests[0].to : "no request"));
        }
    }
    // 검수 2 고칠 것 2: a store / take goal whose kept entry (goalWay) loops — the goal chest's errand is offered beside the entry
    // (the remainder), and an entry that keeps looping without one stops being kept after KeptLoops empty looks
    static void Bagfix4KeptLoop()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); Remember(new int2(-3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:3,0" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 1747f;
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        var root = AIInventoryMenu.Candidates(w, p, o, "");
        var direct = root.Find(c => c.inventory != null && c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(Pick(root, "enter")?.heldOpen == true && direct != null && direct.inventory.mode == "errand_store" && direct.inventory.count == 10 && direct.progress && direct.desc.Contains("chest:3,0"),
            "검수2 2: a store goal to chest:3,0 gets the goal chest's store errand (the remainder 10) beside the kept entry — " + Line(root));
        Check(direct != null && AIInventoryMenu.Stale(w, p, direct) == null, "검수2 2: the direct errand is current");
        // a take goal: the remembered amount up to the remainder
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 4)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 2, where = "chest:3,0" });
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        root = AIInventoryMenu.Candidates(w, p, o, "");
        direct = root.Find(c => c.inventory != null && c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(direct != null && direct.inventory.mode == "errand_take" && direct.inventory.count == 2 && direct.progress, "검수2 2: a take goal gets the goal chest's take errand (2 of the remembered 4) — " + Line(root));
        // no direct errand possible (the store goal names no chest): the kept entry stops being kept after the kept loops
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10 }); AIPlayerSpikeMod.Lines.Clear();
        int offered = 0;
        for (int i = 0; i < 12; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); if (enter == null) break;
            offered++; Go(w, p, enter); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        Check(offered < 12, $"검수2 2: without a direct errand the kept entry is withheld after {offered} empty looks (the repeat hold's own rule) — " + string.Join(" / ", AIPlayerSpikeMod.Lines));
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 검수 2 작은 것 7: the chest item's hold operation follows the bag menu's rule (Holdable, or the item a hold goal names)
    static void Bagfix4ChestHoldKinds()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[5] = Item(ObjectID.Guitar);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.Guitar, count = 1, where = "hand" });
        b[5] = default;
        TreeChest(w, 42, new int2(1, 0), (ObjectID.Guitar, 1)); Remember(new int2(1, 0), true, 60, 35, (ObjectID.Guitar, 1)); AIBase.SealNeeds();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:1:0"));
        var guitar = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.Guitar);
        Check(guitar != null, "검수2 7: setup — the chest guitar is listed");
        if (guitar == null) return;
        Go(w, p, guitar);
        var ops = AIInventoryMenu.Candidates(w, p, o, "");
        Check(Pick(ops, "chestop:errand_hold") != null, "검수2 7: the item a hold goal names gets the chest's 손에 들기 as in the bag menu (the same rule) — " + Line(ops));
    }
}
