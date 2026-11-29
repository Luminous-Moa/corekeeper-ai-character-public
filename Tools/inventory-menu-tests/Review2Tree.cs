// 검수 2 (2026-11-10, work/2026-11/2026-11-10-가방상자-결함수정/review-2.md) on the actual chest tree:
//   N-F2 the wear / hold leaf's goal progress is the progress its errand's move gets (MenuGoal: vanity only when named, the
//        named ring / hotbar slot, the goal's bag slot);
//   N-F3 the hold leaf names the hotbar slot it takes and what goes into the chest; with no slot to swap there is no hold
//        and the chest item says why;
//   N-F4 '필요' on the take side is only what must come out of a chest (not a store goal's item, not a chest outside the
//        take goal's where);
//   N-F6 the nearest chest by the known way is planned for the NearestPlanned chests nearest in a straight line.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static void SetGoal(World w, Entity p, AIGoal goal) { AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal); }
    // enter → own chests → chest → its item; returns the item step's choices (chestop or the amount)
    static List<AICandidate> OpenChestItem(World w, Entity p, AIObservation o, int2 tile, ObjectID item)
    {
        AIInventoryMenu.Reset();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == $"chest:{tile.x}:{tile.y}"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)item));
        return AIInventoryMenu.Candidates(w, p, o, "");
    }
    static AICandidate WearLeaf(World w, Entity p, AIObservation o, int2 tile, ObjectID item, string gear)
    {
        Go(w, p, Pick(OpenChestItem(w, p, o, tile, item), "chestop:errand_equip"));
        var gears = AIInventoryMenu.Candidates(w, p, o, ""); var slot = Pick(gears, "gear:" + gear); if (slot == null) return null;
        Go(w, p, slot); return AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
    }
    static AICandidate HoldLeaf(World w, Entity p, AIObservation o, int2 tile, ObjectID item)
    {
        var op = Pick(OpenChestItem(w, p, o, tile, item), "chestop:errand_hold"); if (op == null) return null;
        Go(w, p, op); return AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
    }
    static void Review2Tree()
    {
        var spot = new int2(1, 0);
        // ---- N-F2 ①: "IronHelm 착용" without a slot — the vanity head is no progress (MenuGoal leaves vanity out)
        var (w, p, b) = Setup(); AIBase.ClearNeeds(); w.EntityManager.Put(p, new VanitySlotsCD { helmVanitySlotIndex = 56, breastVanitySlotIndex = 57, pantsVanitySlotIndex = 58 });
        SetGoal(w, p, new AIGoal { kind = GoalKind.Equip, item = ObjectID.CopperHelm, count = 1 });
        TreeChest(w, 31, spot, (ObjectID.CopperHelm, 1)); Remember(spot, true, 60, 35, (ObjectID.CopperHelm, 1)); AIBase.SealNeeds();
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var vanity = WearLeaf(w, p, o, spot, ObjectID.CopperHelm, "vanity_head"); var head = WearLeaf(w, p, o, spot, ObjectID.CopperHelm, "head");
        Check(vanity != null && !vanity.progress && vanity.desc.Contains("목표의 칸(꾸미기 아닌 칸)이 아니라 목표 진척에 안 셈") && head != null && head.progress,
            "검수 2 N-F2: a wear goal without a slot counts the head, not the vanity head (as MenuGoal) (" + vanity?.progress + "/" + head?.progress + ")");
        // ---- N-F2 ②: "Ring 착용 ring2" — ring1 is no progress
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Equip, item = ObjectID.Ring, count = 1, where = "ring2" });
        TreeChest(w, 32, spot, (ObjectID.Ring, 1)); Remember(spot, true, 60, 35, (ObjectID.Ring, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        var ring1 = WearLeaf(w, p, o, spot, ObjectID.Ring, "ring1"); var ring2 = WearLeaf(w, p, o, spot, ObjectID.Ring, "ring2");
        Check(ring1 != null && !ring1.progress && ring1.desc.Contains("목표의 칸(ring2)이 아니라") && ring2 != null && ring2.progress, "검수 2 N-F2: a ring2 wear goal counts ring2 only");
        // ---- N-F2 ③: "CopperSword 손에 들기 hotbar:3" — the hold errand takes hotbar 3 (said, counted, and done there)
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.CopperSword, count = 1, where = "hotbar:3" });
        TreeChest(w, 33, spot, (ObjectID.CopperSword, 1)); Remember(spot, true, 60, 35, (ObjectID.CopperSword, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        var hold = HoldLeaf(w, p, o, spot, ObjectID.CopperSword);
        Check(hold != null && hold.progress && hold.desc.Contains("빈 핫바 3에 넣어 손에 듦"), "검수 2 N-F2·N-F3: a hold goal's named hotbar slot is the leaf's slot and its progress (" + hold?.desc + ")");
        AICraft.Requests.Clear(); var skill = Run(w, p, hold);
        Check(AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "swap" && AICraft.Requests[0].to == 3, "검수 2 N-F2: the hold errand swaps into the goal's hotbar 3 (" + (AICraft.Requests.Count > 0 ? AICraft.Requests[0].to.ToString() : "none") + ")");
        skill.Cleanup(w);
        // ---- N-F2 ④: a goal naming its bag slot — a chest item is never that slot
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[12] = Item(ObjectID.CopperSword);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.CopperSword, count = 1, slot = 12 });
        TreeChest(w, 34, spot, (ObjectID.CopperSword, 1)); Remember(spot, true, 60, 35, (ObjectID.CopperSword, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        hold = HoldLeaf(w, p, o, spot, ObjectID.CopperSword);
        Check(hold != null && !hold.progress && hold.desc.Contains("목표는 가방 12의 물품이라 상자의 것은 목표 진척에 안 셈"), "검수 2 N-F2: a goal on bag slot 12 is no progress for the chest's sword, and says so");

        // ---- N-F3: a full hotbar — the leaf names the slot and what goes into the chest
        (w, p, b) = Setup(); AIBase.ClearNeeds(); SetGoal(w, p, new AIGoal { kind = GoalKind.Other });
        for (int i = 0; i < 10; i++) b[i] = Item(ObjectID.Wood, 5);
        TreeChest(w, 35, spot, (ObjectID.CopperSword, 1)); Remember(spot, true, 60, 35, (ObjectID.CopperSword, 1)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        hold = HoldLeaf(w, p, o, spot, ObjectID.CopperSword);
        Check(hold != null && hold.desc.Contains("핫바 9에 넣어 손에 듦, 이전 Wood") && hold.desc.Contains("→ 상자 칸"), "검수 2 N-F3: with a full hotbar the hold leaf says hotbar 9 and that its Wood goes into the chest (" + hold?.desc + ")");
        // only tools and gear on the hotbar: no hold, and the chest item says why (before the walk)
        for (int i = 0; i < 10; i++) b[i] = Item(i % 2 == 0 ? ObjectID.MiningPick : ObjectID.CopperHelm);
        var ops = OpenChestItem(w, p, o, spot, ObjectID.CopperSword);
        AIInventoryMenu.Reset();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:1:0"));
        var swordItem = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.CopperSword);
        Check(!ops.Exists(c => c.inventoryMenu?.action == "chestop:errand_hold") && swordItem != null && swordItem.desc.Contains("손에 들기 없음(핫바에 빈 칸이 없고 남은 칸이 손에 든 물품·장비·도구뿐이라 맞바꾸지 않음)"),
            "검수 2 N-F3: a hotbar of tools and gear offers no hold and the chest item says why");

        // ---- N-F4 ①: a store goal's item is no need to take out
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[13] = Item(ObjectID.Wood, 20);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 20, where = "chest:9,9" });
        TreeChest(w, 36, new int2(5, 3), (ObjectID.Wood, 31)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.Wood, 31));
        TreeChest(w, 37, new int2(9, 9)); Remember(new int2(9, 9), true, 60, 36); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); var entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Go(w, p, entry); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests")); var list = AIInventoryMenu.Candidates(w, p, o, "");
        Go(w, p, list.Find(c => c.inventoryMenu?.action == "chest:5:3")); var woodItem = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.Wood);
        Check(!entry.desc.Contains("필요한 Wood") && !list.Exists(c => c.desc.Contains("필요 물품")) && woodItem != null && !woodItem.desc.Contains("현재 목표 품목"),
            "검수 2 N-F4: a store goal's Wood is no need on the take side (entry, chest list, chest item)");
        // ---- N-F4 ②: a take goal from chest:5,3 — the nearer chest:2,0 is outside its where: no need there, the mark on 5,3
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, count = 7, where = "chest:5,3" });
        TreeChest(w, 38, new int2(2, 0), (ObjectID.CopperOre, 10)); Remember(new int2(2, 0), true, 60, 35, (ObjectID.CopperOre, 10));
        TreeChest(w, 39, new int2(5, 3), (ObjectID.CopperOre, 30)); Remember(new int2(5, 3), true, 60, 35, (ObjectID.CopperOre, 30)); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Go(w, p, entry); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests")); list = AIInventoryMenu.Candidates(w, p, o, "");
        var near = list.Find(c => c.inventoryMenu?.action == "chest:2:0"); var goalChest = list.Find(c => c.inventoryMenu?.action == "chest:5:3");
        Check(entry.desc.Contains("필요한 CopperOre(현재 목표 품목)가 기억한 상자 1곳에 있음") && near != null && !near.desc.Contains("필요 물품") && goalChest != null && goalChest.desc.Contains("필요 물품 CopperOre 30(기억)") && goalChest.desc.Contains("필요 물품이 있는 상자 중 가장 가까움"),
            "검수 2 N-F4: a take goal's need is only in the chest its where names (entry 1 chest, the mark on chest:5,3)");

        // ---- s13: a store goal without an item names its targets on the class step as the item step does
        (w, p, b) = Setup(); AIBase.ClearNeeds(); b[13] = Item(ObjectID.Wood, 20);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, where = "chest:9,9" }); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); var classes = AIInventoryMenu.Candidates(w, p, o, "");
        Check(classes.Exists(c => c.desc.Contains("보관 목표 대상 1칸")) && !classes.Exists(c => c.desc.Contains("목표 품목")), "검수 2 s13: the class step says '보관 목표 대상' for an unnamed store goal's targets");

        // ---- N-F6: 30 base chests hold the needed Wood — the entry plans at most NearestPlanned ways
        (w, p, b) = Setup(); AIBase.ClearNeeds(); SetGoal(w, p, new AIGoal { kind = GoalKind.Other });
        for (int i = 0; i < 30; i++) { var t = new int2(3 + i % 6, 3 + i / 6); TreeChest(w, 40 + i, t, (ObjectID.Wood, 5)); Remember(t, true, 60, 35, (ObjectID.Wood, 5)); }
        AIBase.NoteNeed(new[] { ObjectID.Wood }, 4, "WoodMiningPick 만들 재료 4개 모자람", "material:Wood"); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIInventoryMenu.Reset(); AIApproach.TestPlanMs = 16; AIFrameProf.Sections.Clear(); int calls = AIApproach.Calls;
        entry = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"); int asked = AIApproach.Calls - calls;
        AIFrameProf.Sections.TryGetValue("inventory.nearest", out var nearest);
        Go(w, p, entry); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        calls = AIApproach.Calls; list = AIInventoryMenu.Candidates(w, p, o, ""); int listAsked = AIApproach.Calls - calls; AIApproach.TestPlanMs = 0;
        Console.WriteLine($"METRIC N-F6 chests_with_need=30 entry_plans={asked} entry_nearest_ms={nearest.ms:F1} (stub plan 16 ms = the cold PlanC cost of AIBrain.Preparation.cs) chest_list_plans={listAsked}; before the cap: 30 plans each");
        Check(entry.desc.Contains("필요한 Wood(WoodMiningPick 만들 재료 4개 모자람)가 기억한 상자 30곳에 있음(가장 가까운 곳 3칸)") && asked <= AIInventoryMenu.NearestPlanned && listAsked <= AIInventoryMenu.NearestPlanned && list.FindAll(c => c.desc.Contains("가장 가까움")).Count == 1,
            $"검수 2 N-F6: the entry and the chest list plan at most {AIInventoryMenu.NearestPlanned} ways for 30 chests ({asked}, {listAsked})");
    }
}
