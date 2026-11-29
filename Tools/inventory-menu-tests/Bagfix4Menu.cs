// 가방상자 실기 3판 (bagfix3 11e30587, 2026-11-11, work/2026-11/2026-11-10-가방상자-실기2/analysis-3.md '제품 결함으로 고쳐야 할
// 것'): the actual AIInventoryMenu / AIInventory over the life-inventory fake world.
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    // 결함 1 (3b #536-#540, 3c t1747.8-1782): 52 remembered chests split into areas; the store goal named chest:-39,4 but the
    // bag menu's area and chest steps never said which held it — the judge took another area and another chest.
    static void Bagfix4Chests(int2 goalChest)
    {
        for (int x = -64; x < -33; x += 3) for (int y = 0; y < 12; y += 3) Remember(new int2(x, y), false, 60, 30);
        for (int x = -30; x < -20; x += 2) Remember(new int2(x, 2), false, 60, 30);
        Remember(goalChest, false, 60, 30, (ObjectID.CopperOre, 4));
    }
    static string Line(List<AICandidate> list) => string.Join(" | ", list.ConvertAll(c => c.inventoryMenu?.action + " " + c.desc));
    static void Bagfix4TargetChest()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.Wood, 10); Bagfix4Chests(new int2(-39, 4)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:-39,4" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.desc.StartsWith("분류 재료·기타")));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:9")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:store"));
        var chests = AIInventoryMenu.Candidates(w, p, o, "");
        var holding = chests.Find(c => c.inventoryMenu?.action == "chestarea:area:-64,0,32");
        Check(holding != null && holding.desc.Contains("현재 목표 상자 chest:-39,4 있음"), "실기3 결함 1: the store chest step's area holding the goal's chest says so — " + Line(chests));
        Check(chests[0].inventoryMenu?.action == "chest:-39:4" && chests[0].desc.Contains("현재 목표 상자"), "실기3 결함 1: the goal's chest is the first line of the area step (straight to it) — " + Line(chests));
        var other = chests.Find(c => c.inventoryMenu?.action == "chestarea:area:-32,0,32");
        Check(other != null && !other.desc.Contains("현재 목표 상자"), "실기3 결함 1: another area is not marked");
        Go(w, p, chests[0]);
        var qty = AIInventoryMenu.Candidates(w, p, o, "");
        Check(qty.Exists(c => c.desc.StartsWith("현재 부탁 잔량 10개")), "실기3 결함 1: the goal's chest chosen from the first line leads to its amount step (the goal's remainder) — " + Line(qty));
        // take side: own chests → the goal's chest first
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Bagfix4Chests(new int2(-39, 4)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, count = 2, where = "chest:-39,4" });
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        chests = AIInventoryMenu.Candidates(w, p, o, "");
        Check(chests[0].inventoryMenu?.action == "chest:-39:4" && chests.Exists(c => c.inventoryMenu?.action == "chestarea:area:-64,0,32" && c.desc.Contains("현재 목표 상자 chest:-39,4 있음")),
            "실기3 결함 1: the take side's chest step leads with the goal's chest and marks its area — " + Line(chests));
        Go(w, p, Pick(chests, "chestarea:area:-64,0,32")); var inner = AIInventoryMenu.Candidates(w, p, o, "");
        Check(inner[0].desc.Contains("현재 목표 상자"), "실기3 결함 1: inside the area the goal's chest or its smaller area comes first, marked — " + Line(inner));
    }
    // 결함 2 (3c t1747.8-1782 '핫바 9 Wood → 상자에 보관 → 뒤로 → 뒤로' ×16, the take scene '상자에서 꺼내기·상자 일 ↔ 뒤로' ×83):
    // the menu was walked inside without a leaf and never closed, so the repeat stop (empty closes) never counted.
    static void Bagfix4Navs()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[9] = Item(ObjectID.Wood, 10); Remember(new int2(3, 0), false, 60, 30); Remember(new int2(-3, 0), false, 60, 30); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.Wood, count = 10, where = "chest:9,9" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 1747f; AIPlayerSpikeMod.Lines.Clear();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.desc.StartsWith("분류 재료·기타")));
        int cycles = 0;
        for (; cycles < 12 && AIInventoryMenu.Active; cycles++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:9")); if (!AIInventoryMenu.Active) break;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:store")); if (!AIInventoryMenu.Active) break;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "back")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "back"));
        }
        Check(!AIInventoryMenu.Active && cycles <= 4 && AIPlayerSpikeMod.Lines.Exists(l => l.Contains("navigations without choosing a leaf")),
            $"실기3 결함 2: walking the menu back and forth without a leaf closes it (after {cycles} cycles; MaxNavsWithoutLeaf {ListBrowseMemory.MaxNavsWithoutLeaf}) — " + string.Join(" / ", AIPlayerSpikeMod.Lines));
        UnityEngine.Time.realtimeSinceStartup += 1f;
        var enter = Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && enter.desc.Contains("고른 것 없이 닫음"), "실기3 결함 2: that close is an empty look the entry says — " + enter?.desc);
        // the take scene: own chests ↔ back
        (w, p, b) = Setup(); AIBase.ClearNeeds(); Remember(new int2(3, 0), false, 60, 30, (ObjectID.Wood, 2)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Take, item = ObjectID.Wood, count = 10, where = "chest:3,0" }); AIPlayerSpikeMod.Lines.Clear();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
        for (cycles = 0; cycles < 20 && AIInventoryMenu.Active; cycles++)
        {
            UnityEngine.Time.realtimeSinceStartup += 0.5f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests")); if (!AIInventoryMenu.Active) break;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "back"));
        }
        Check(!AIInventoryMenu.Active && cycles <= 8, $"실기3 결함 2: own chests ↔ back is closed too (after {cycles} cycles)");
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 결함 3 (t272.5-312.5: goal "hold LaserDrillTool", '분류 무기 — 실제 보유 슬롯 2개 · 목표 품목 1칸' chosen 0 times in 66, cancel
    // 66 times; the kept entry (goalWay) had nothing that ended the loop — 54 empty closes)
    static void Bagfix4Hold()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.LaserDrillTool); b[1] = Item(ObjectID.MiningPick); b[6] = Item(ObjectID.CopperSword);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.LaserDrillTool, count = 1, where = "hand" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 272f; AIPlayerSpikeMod.Lines.Clear();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
        var cats = AIInventoryMenu.Candidates(w, p, o, "");
        var weapons = cats.Find(c => c.inventoryMenu?.action == "category:무기");
        Check(weapons != null && weapons.desc.Contains("목표 품목 LaserDrillTool 1칸 — 현재 목표의 갈래"), "실기3 결함 3a: the category step names the goal item and says it is the goal's branch — " + weapons?.desc);
        Go(w, p, Pick(cats, "cancel"));
        for (int i = 0; i < 3; i++)
        {
            UnityEngine.Time.realtimeSinceStartup += 1f;
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"));
        }
        UnityEngine.Time.realtimeSinceStartup += 1f;
        var root = AIInventoryMenu.Candidates(w, p, o, "");
        var enter = Pick(root, "enter");
        var direct = root.Find(c => c.inventory != null && c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(enter != null && enter.heldOpen && direct != null && direct.inventory.mode == "hold" && direct.inventory.from == 0 && direct.progress && direct.desc.Contains("LaserDrillTool") && direct.desc.Contains("손에 들기"),
            "실기3 결함 3b: after the goal's way was left empty RepeatLimit times, the goal's own hold is offered as a leaf beside the kept entry — " + Line(root));
        // the build's held-entry rule: beside that progress choice the kept entry goes (the loop ends)
        var rows = root.ConvertAll(c => (c.heldOpen, c.listFitsGoal, c.progress, c.inventoryMenu?.action ?? c.key));
        ListBrowseMemory.Apply(rows, true, out bool[] keep);
        Check(direct != null && !keep[root.IndexOf(enter)] && keep[root.IndexOf(direct)], "실기3 결함 3b: the held entry is dropped beside the direct hold (ListBrowseMemory.Apply), the direct hold stays");
        if (direct != null)
        {
            Check(AIInventoryMenu.Stale(w, p, direct) == null, "실기3 결함 3b: the direct hold is current (not a stale menu answer)");
            var skill = Run(w, p, direct);
            Check(skill.Status != SkillStatus.Failed, "실기3 결함 3b: the direct hold starts as the bag menu's hold does — " + skill.Reason);
        }
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    // 결함 4 (3b #542: '… 아는 길 없음(… 도구 부족 벽 48개 …)' was an execution choice, picked at 0.78, FAILED in 0.0 s): an errand
    // to a chest with no known way is no execution choice; the step says the fact
    static void Bagfix4NoWay()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.IronSword); Remember(new int2(-39, 14), true, 60, 30, (ObjectID.Wood, 3)); AIBase.SealNeeds();
        SetGoal(w, p, new AIGoal { kind = GoalKind.Store, item = ObjectID.IronSword, count = 1, where = "chest:-39,4" });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        AIApproach.TestNoRoute = true;
        try
        {
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:무기"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:0")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:store"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chest:-39:14"));
            var step = AIInventoryMenu.Candidates(w, p, o, "");
            Check(!step.Exists(c => c.inventoryMenu != null && (c.inventoryMenu.action.StartsWith("quantity") || c.inventoryMenu.action == "custom-quantity")) && step.Exists(c => c.inventoryMenu?.action == "back" && c.desc.Contains("아는 길 없음") && c.desc.Contains("실행 선택지 없음")),
                "실기3 결함 4: a store to a chest with no known way stops at the chest — no amount leads on to a leaf that fails at once; the step says the fact — " + Line(step));
            // take side: the chest step offers no item to take, nor look / sort leaves
            AIInventoryMenu.Reset();
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
            Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chest:-39:14"));
            step = AIInventoryMenu.Candidates(w, p, o, "");
            Check(!step.Exists(c => c.inventoryMenu != null && (c.inventoryMenu.action.StartsWith("chestitem:") || c.inventoryMenu.IsLeaf)) && step.Exists(c => c.inventoryMenu?.action == "back" && c.desc.Contains("아는 길 없음")),
                "실기3 결함 4: the take side's chest step with no known way offers no item / errand — " + Line(step));
        }
        finally { AIApproach.TestNoRoute = false; }
        AIInventoryMenu.Reset();
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chest:-39:14"));
        Check(AIInventoryMenu.Candidates(w, p, o, "").Exists(c => c.inventoryMenu != null && c.inventoryMenu.action.StartsWith("chestitem:")), "실기3 결함 4: with a known way the chest step is as before");
    }
    // 결함 8 (necklace #959·#965, offhand #977: '조작 손에 들기' 0.42 over '조작 착용·교체' 0.34 under "장착·교체 IronChunkNecklace";
    // 3b-noswap t1646.2: 'IronBar → 손에 들기 → hotbar:0' pushed the IronHelm there into the bag)
    static void Bagfix4Ops()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[5] = Item(ObjectID.Necklace); b[16] = Item(ObjectID.Wood, 5);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Equip, item = ObjectID.Necklace, count = 1 });
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:착용 장비"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:5"));
        var ops = AIInventoryMenu.Candidates(w, p, o, "");
        var equip = Pick(ops, "operation:equip");
        Check(equip != null && equip.desc.Contains("현재 목표의 조작") && !ops.Exists(c => c.inventoryMenu?.action != "operation:equip" && c.desc.Contains("현재 목표의 조작")),
            "실기3 결함 8: the operation step marks the goal's own operation (wear) only — " + Line(ops));
        Check(Pick(ops, "operation:hold") == null, "실기3 결함 8: a necklace (no weapon / tool) has no '손에 들기' in the bag menu — " + Line(ops));
        // a material: no hold either
        AIInventoryMenu.Reset(); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:재료·기타"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:16"));
        Check(Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:hold") == null, "실기3 결함 8: a material (IronBar in the live run) has no '손에 들기'");
        // a weapon from the bag: its hold never swaps with a hotbar slot holding gear (the ChestHoldSlot rule)
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.CopperHelm); b[1] = Item(ObjectID.MiningPick); b[16] = Item(ObjectID.IronSword);
        for (int i = 2; i < 10; i++) b[i] = Item(ObjectID.Wood, 1);
        SetGoal(w, p, new AIGoal { kind = GoalKind.Hold, item = ObjectID.IronSword, count = 1, where = "hand" });
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "category:무기"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:16"));
        ops = AIInventoryMenu.Candidates(w, p, o, "");
        var hold = Pick(ops, "operation:hold");
        Check(hold != null && hold.desc.Contains("현재 목표의 조작"), "실기3 결함 8: a weapon keeps its hold, marked as the goal's operation — " + Line(ops));
        Go(w, p, hold); var dests = AIInventoryMenu.Candidates(w, p, o, "");
        Check(dests.Exists(c => c.desc.Contains("hotbar:2")) && !dests.Exists(c => c.desc.Contains("hotbar:0") || c.desc.Contains("CopperHelm")),
            "실기3 결함 8: the hold's hotbar slots leave out the one holding gear (the helm is not pushed into the bag) — " + Line(dests));
    }
    // 결함 5 (S8c 8b): the upper LLM's places name a chest "chest:<ID>@x,y"; store / take took only "chest:x,y" and refused
    // the other form ("알고 있는 상자 식별자가 아님").
    static void Bagfix4Where()
    {
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[3] = Item(ObjectID.Wood, 10);
        TreeChest(w, 31, new int2(-32, -1), (ObjectID.CopperOre, 4)); Remember(new int2(-32, -1), true, 60, 30, (ObjectID.CopperOre, 4));
        string take = AIInventory.CheckGoal(w, p, GoalKind.Take, ObjectID.CopperOre, 2, "chest:CopperChest@-32,-1", -1, -1);
        Check(take == null, "실기3 결함 5: a take goal naming the chest as places do (chest:<ID>@x,y) is accepted — " + take);
        string store = AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.Wood, 10, "chest:InventoryChest@-32,-1", -1, -1);
        Check(store == null, "실기3 결함 5: a store goal naming the chest as places do (chest:<ID>@x,y) is accepted — " + store);
        Check(AIInventory.CheckGoal(w, p, GoalKind.Store, ObjectID.Wood, 10, "chest:InventoryChest@5,5", -1, -1) != null, "실기3 결함 5: an unknown chest is still refused in either form");
        Check(AIInventoryRules.ChestWhere("chest:CopperChest@-32,-1") == "chest:-32,-1" && AIInventoryRules.ChestWhere("chest:-32,-1") == "chest:-32,-1"
            && AIInventoryRules.ChestWhere("base") == "base" && AIInventoryRules.ChestWhere("area:-64,0,32") == "area:-64,0,32" && AIInventoryRules.ChestWhere("chest:X@a,b") == "chest:X@a,b",
            "실기3 결함 5: the one chest form is chest:x,y (AIGoals.SetGoal keeps the goal's where in it); other wheres unchanged");
        // the goal set with the places form is then the chest:x,y goal every chest step compares with
        var goal = new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, count = 2, where = AIInventoryRules.ChestWhere("chest:CopperChest@-32,-1") }; SetGoal(w, p, goal);
        Check(AIInventory.ChestWhere(w, p, goal.where, AIBase.Memories.Find(m => m.tile.x == -32)), "실기3 결함 5: the remembered chest is the goal's chest");
    }
}
