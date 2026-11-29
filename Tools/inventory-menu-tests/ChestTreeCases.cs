// 상자 트리 재설계 (사용자 결정 2026-11-10, 가방상자-결함수정): the chest work chosen to the end from afar, with the needs of
// other features said on the steps. Two live scenes are walked step by step and every step's choices are written out
// (.generated/chest-tree-examples.txt) for the choice simulation:
//   D3 (Player-prev.log t=753): goal "Mushroom 3개 모으기"; the craft of a WoodMiningPick is short 1 Wood (가방 3/4), and the
//      remembered chests hold Wood — the hidden flat take was the only place this was said.
//   D4 (decisions-110124 #113-125): CopperOre 7 in bag slot 13 to the AI's own InventoryChest at (37,-12) — before, the
//      chosen item / store / chest was dropped when the chest opened and chosen again in the chest open mode.
using System.Text;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
static partial class Program
{
    static readonly StringBuilder Tree = new StringBuilder();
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
    static List<AICandidate> Step(World w, Entity p, AIObservation o, string title)
    {
        var list = AIInventoryMenu.Candidates(w, p, o, "");
        Tree.AppendLine($"[{title}] {AIInventoryMenu.PromptLine()}");
        for (int i = 0; i < list.Count; i++) Tree.AppendLine($"  c{i + 1} [{list[i].kind} {list[i].key}] {list[i].desc}");
        return list;
    }
    static AICandidate Pick(List<AICandidate> list, string actionPrefix) => list.Find(c => c.inventoryMenu != null && c.inventoryMenu.action.StartsWith(actionPrefix, System.StringComparison.Ordinal));
    static void Go(World w, Entity p, AICandidate c) { if (c == null) throw new System.InvalidOperationException("missing choice"); AIInventoryMenu.ApplyNavigation(w, p, c, out _); }
    static InventorySkill Run(World w, Entity p, AICandidate leaf)
    {
        AIInventoryMenu.NoteLeafSelected(leaf); var skill = new InventorySkill(leaf.inventory);
        if (!skill.Start(w, p, 0)) { Tree.AppendLine("  → 시작 거절: " + skill.Reason); return skill; }
        skill.Tick(w, p, 0); return skill;
    }
    static void ChestTreeScenes()
    {
        // ---------------- D3: Wood for the pick while gathering mushrooms
        Tree.AppendLine("=== D3: 버섯 모으기 중 곡괭이 재료 Wood 1개 부족 — 기억한 상자에 Wood");
        var (w, p, b) = Setup(); AIBase.ClearNeeds();
        b[0] = Item(ObjectID.Wood, 3); b[1] = Item(ObjectID.Mushroom, 1); b[2] = Item(ObjectID.MiningPick, 0);
        var goal = new AIGoal { kind = GoalKind.Other, itemName = "Mushroom" }; AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal);
        TreeChest(w, 21, new int2(5, 3), (ObjectID.Wood, 12), (ObjectID.CopperOre, 30)); Remember(new int2(5, 3), true, 180, 34, (ObjectID.Wood, 12), (ObjectID.CopperOre, 30));
        var (farBox, farItems) = TreeChest(w, 22, new int2(-8, 2), (ObjectID.Mushroom, 2)); Remember(new int2(-8, 2), false, 600, 33, (ObjectID.Wood, 4), (ObjectID.Mushroom, 2));
        Remember(new int2(12, -6), false, -1, 0);
        AIBase.NoteNeed(new[] { ObjectID.Wood }, 1, "WoodMiningPick 만들 재료 1개 모자람", "material:Wood"); AIBase.SealNeeds();   // as AIBase.Candidates notes the craft shortage
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var root = Step(w, p, o, "D3 입구");
        Check(Pick(root, "enter").desc.Contains("필요한 Wood(WoodMiningPick 만들 재료 1개 모자람)가 기억한 상자 2곳에 있음(가장 가까운 곳 3칸)"), "TREE D3: the entry says the needed Wood is in 2 remembered chests");
        Go(w, p, Pick(root, "enter")); var cats = Step(w, p, o, "D3 분류");
        Check(Pick(cats, "own-chests").desc.Contains("필요한 Wood"), "TREE D3: the chest entry carries the need");
        Go(w, p, Pick(cats, "own-chests")); var chests = Step(w, p, o, "D3 상자 고르기");
        Check(chests.Exists(c => c.desc.Contains("chest:5,3") && c.desc.Contains("필요 물품 Wood 12(기억)")) && chests.Count(c => c.desc.Contains("필요 물품이 있는 상자 중 가장 가까움")) == 1 && chests.Exists(c => c.desc.Contains("chest:12,-6") && c.desc.Contains("내용 모름")), "TREE D3: each chest says its remembered contents, the needed kind, or that it is unknown");
        Go(w, p, chests.Find(c => c.inventoryMenu?.action == "chest:-8:2")); var chest = Step(w, p, o, "D3 상자 chest:-8,2");
        Check(chest.FindIndex(c => c.desc.StartsWith("꺼낼 물품 Wood")) == 0 && chest.Exists(c => c.desc.StartsWith("꺼낼 물품 Wood — 기억 4개") && c.desc.Contains("필요: WoodMiningPick 만들 재료 1개 모자람")), "TREE D3: the chest's remembered Wood is marked needed");
        Go(w, p, Pick(chest, "chestitem:" + (int)ObjectID.Wood)); var qty = Step(w, p, o, "D3 Wood 꺼낼 수량");
        Check(qty.Exists(c => c.desc.StartsWith("필요한 1개(WoodMiningPick 만들 재료 1개 모자람)")), "TREE D3: the amount step offers the needed amount");
        Go(w, p, qty.Find(c => c.desc.StartsWith("필요한 1개"))); var confirm = Step(w, p, o, "D3 실행 확인");
        var leaf = confirm.Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && leaf.inventory.mode == "errand_take" && leaf.desc.Contains("고르면 그 상자로 걸어가 열고 꺼내"), "TREE D3: the leaf is the take errand");
        // the memory said Wood 4, the chest holds none now: the fact is told, nothing is taken, no other chest is tried
        w.EntityManager.Put(p, new LocalTransform { Position = new float3(-7, 0, 2) });   // the walk arrives next to the chest (the fake walk does not move the body)
        var skill = Run(w, p, leaf);
        for (int t = 1; t < 6 && skill.Status == SkillStatus.Running; t++) skill.Tick(w, p, t);
        Tree.AppendLine($"  → 실행: {skill.Status} — {skill.Reason}");
        Check(skill.Status == SkillStatus.Failed && skill.Reason.Contains("열어 보니 기억과 다름: Wood 기억 4개 → 지금 0개") && !AIInventory.ChestIsOpen && AICraft.Requests.Count == 0, "[" + skill.Reason + "] TREE D3: arriving to a chest that differs from the memory tells the actual contents and moves nothing");
        var again = Step(w, p, o, "D3 도착 뒤 다시 판단(메뉴 닫힘)");
        Check(again.Count == 1 && !Pick(again, "enter").desc.Contains("chest:-8,2"), "TREE D3: the next decision starts from the closed menu with the memory updated");

        // ---------------- D4: CopperOre into the own chest at (37,-12)
        Tree.AppendLine();
        Tree.AppendLine("=== D4: 가방 13 CopperOre 7개를 내가 놓은 상자 chest:37,-12에 보관");
        (w, p, b) = Setup(); AIBase.ClearNeeds();
        var spot = new int2(37, -12); w.EntityManager.Put(p, new LocalTransform { Position = new float3(35, 0, -12) });
        b[13] = Item(ObjectID.CopperOre, 7); b[0] = Item(ObjectID.Wood, 20);
        goal = new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, count = 7 }; AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal);
        var (box, items) = TreeChest(w, 23, spot); Remember(spot, true, 30, 36);
        AIBase.NoteNeed(new[] { ObjectID.CopperOre }, 3, "CopperBar 제련 재료 3개 모자람", "material:CopperOre"); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };   // 검수 1 F4: a need of the stored kind
        Go(w, p, Pick(Step(w, p, o, "D4 입구"), "enter")); cats = Step(w, p, o, "D4 분류");
        Go(w, p, cats.Find(c => c.desc.StartsWith("분류 재료·기타"))); var bag = Step(w, p, o, "D4 재료·기타");
        Go(w, p, Pick(bag, "item:13")); var ops = Step(w, p, o, "D4 가방 13 CopperOre 조작");
        Go(w, p, Pick(ops, "operation:store")); chests = Step(w, p, o, "D4 넣을 상자");
        Go(w, p, chests.Find(c => c.inventoryMenu?.action == "chest:37:-12")); qty = Step(w, p, o, "D4 넣을 수량");
        Check(qty.Exists(c => c.desc.StartsWith("현재 부탁 잔량 7개")), "TREE D4: the store amount step offers the request's remainder");
        Check(!qty.Exists(c => c.desc.StartsWith("필요한")), "TREE D4 (검수 1 F4): a need is no amount to store away");
        Go(w, p, qty.Find(c => c.desc.StartsWith("현재 부탁 잔량 7개"))); confirm = Step(w, p, o, "D4 실행 확인");
        leaf = confirm.Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && leaf.inventory.mode == "errand_store" && leaf.progress, "TREE D4: the leaf is the store errand for the goal");
        skill = Run(w, p, leaf);
        Check(AIInventory.ChestIsOpen && AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "move" && AICraft.Requests[0].count == 7, "TREE D4: at the chest the errand opens it and queues one MoveAmount of 7 — the choices made far away are kept");
        b[13] = default; items[0] = Item(ObjectID.CopperOre, 7); skill.Tick(w, p, 1); skill.Tick(w, p, 2);
        Tree.AppendLine($"  → 실행: {skill.Status} — {skill.Reason}");
        Check(skill.Status == SkillStatus.Done && !AIInventory.ChestIsOpen && AIInventory.GoalDone(w, p, out _), "TREE D4: the receipt is observed, the chest closed and the store goal completed");

        // 검수 1 F9: a store goal for another chest — this chest's errand is no goal progress and says so; no request amount
        (w, p, b) = Setup(); AIBase.ClearNeeds(); w.EntityManager.Put(p, new LocalTransform { Position = new float3(35, 0, -12) });
        b[13] = Item(ObjectID.CopperOre, 7); goal = new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, count = 7, where = "chest:99,99" }; AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal);
        TreeChest(w, 24, spot); Remember(spot, true, 30, 36); AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.desc.StartsWith("분류 재료·기타")));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "item:13")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "operation:store"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:37:-12")); qty = AIInventoryMenu.Candidates(w, p, o, "");
        Check(!qty.Exists(c => c.desc.StartsWith("현재 부탁 잔량")), "TREE (검수 1 F9): another chest than the goal's offers no request amount");
        Go(w, p, qty.Find(c => c.desc.StartsWith("수량 1개"))); leaf = AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && !leaf.progress && leaf.desc.Contains("목표의 장소(chest:99,99) 밖 상자라 목표 진척에 안 셈"), "TREE (검수 1 F9): the leaf is no goal progress and says so");

        // F6 (사용자 결정 2026-11-10): chest → item → operation → (gear slot) → confirm; one errand takes it out and wears / holds it
        Tree.AppendLine(); Tree.AppendLine("=== F6: 상자 속 투구 착용·검 손에 들기");
        (w, p, b) = Setup(); AIBase.ClearNeeds(); goal = new AIGoal { kind = GoalKind.Other }; AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal);
        var (gearBox, gearItems) = TreeChest(w, 25, new int2(1, 0), (ObjectID.CopperHelm, 1), (ObjectID.CopperSword, 1)); Remember(new int2(1, 0), true, 60, 34, (ObjectID.CopperHelm, 1), (ObjectID.CopperSword, 1));
        AIBase.SealNeeds(); o = new AIObservation { pos = AIBody.Pos(w, p) };
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:1:0")); chest = Step(w, p, o, "F6 상자 chest:1,0");
        Go(w, p, Pick(chest, "chestitem:" + (int)ObjectID.CopperHelm)); var chestOps = Step(w, p, o, "F6 투구 조작");
        Check(chestOps.Exists(c => c.inventoryMenu?.action == "chestop:errand_take") && chestOps.Exists(c => c.inventoryMenu?.action == "chestop:errand_equip") && !chestOps.Exists(c => c.inventoryMenu?.action == "chestop:errand_hold"), "TREE F6: a chest helm offers take and wear (no hold: not a weapon)");
        Go(w, p, Pick(chestOps, "chestop:errand_equip")); var gears = Step(w, p, o, "F6 투구 착용 칸");
        Go(w, p, Pick(gears, "gear:head")); confirm = Step(w, p, o, "F6 투구 실행 확인");
        leaf = confirm.Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && leaf.inventory.mode == "errand_equip" && leaf.inventory.destination == "head" && leaf.desc.Contains("꺼내 바로 착용함"), "TREE F6: the leaf is the wear errand for the head slot");
        AICraft.Requests.Clear();
        skill = Run(w, p, leaf);
        Check(AICraft.Requests.Count == 1 && AICraft.Requests[0].mode == "swap" && AICraft.Requests[0].fromEntity == gearBox, "TREE F6: at the chest the errand swaps the helm from the chest onto the head (one Swap)");
        Check(skill.ResultStage.Contains("꺼내 착용 중") && !skill.ResultStage.Contains("빠른 쌓기"), "TREE 검수 2 N-F1: the wear errand's progress says the wear, not a quick stack (" + skill.ResultStage + ")");
        (gearItems[0], b[40]) = (b[40], gearItems[0]); skill.Tick(w, p, 1);
        Tree.AppendLine($"  → 실행: {skill.Status} — {skill.Reason}");
        Check(skill.Status == SkillStatus.Done && b[40].objectID == ObjectID.CopperHelm && !AIInventory.ChestIsOpen, "TREE F6: the helm is observed on the head, the chest closed");
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "enter")); Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "own-chests"));
        Go(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.inventoryMenu?.action == "chest:1:0"));
        Go(w, p, Pick(AIInventoryMenu.Candidates(w, p, o, ""), "chestitem:" + (int)ObjectID.CopperSword)); chestOps = Step(w, p, o, "F6 검 조작");
        Check(chestOps.Exists(c => c.inventoryMenu?.action == "chestop:errand_hold") && !chestOps.Exists(c => c.inventoryMenu?.action == "chestop:errand_equip"), "TREE F6: a chest sword offers take and hold");
        Go(w, p, Pick(chestOps, "chestop:errand_hold")); confirm = Step(w, p, o, "F6 검 실행 확인");
        leaf = confirm.Find(c => c.inventoryMenu != null && c.inventoryMenu.IsLeaf);
        Check(leaf != null && leaf.inventory.mode == "errand_hold" && leaf.desc.Contains("꺼내 빈 핫바 0에 넣어 손에 듦"), "TREE F6: the leaf is the hold errand (검수 2 N-F3: it names the hotbar slot it takes)");

        string file = System.IO.Path.Combine(System.AppContext.BaseDirectory, "../../../.generated/chest-tree-examples.txt");
        System.IO.File.WriteAllText(file, Tree.ToString(), Encoding.UTF8);
        Console.WriteLine("CHEST TREE EXAMPLES written: " + System.IO.Path.GetFullPath(file));
    }
}
