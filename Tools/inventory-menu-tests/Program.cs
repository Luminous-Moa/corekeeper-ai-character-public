// Run: powershell -File Tools/inventory-menu-tests/run.ps1
// Actual AIInventoryMenu + AIInventory over the life-inventory fake world (no game, no model).
using Unity.Entities;
using Unity.Transforms;
static partial class Program
{
    static int count, failed;
    static void Check(bool ok, string message) { Console.WriteLine((ok ? "PASS " : "FAIL ") + message); count++; if (!ok) failed++; }
    static ContainedObjectsBuffer Item(ObjectID id, int state = 100) => new() { objectData = new() { objectID = id, amount = state } };
    static (World, Entity, DynamicBuffer<ContainedObjectsBuffer>) Setup()
    {
        AIAgent.Cur = new(); AIInventory.Reset(); AIInventoryMenu.Reset(); AIBase.Memories.Clear(); AITeammates.Seen.Clear();
        var w = new World(); var p = new Entity { Index = 1 };
        var b = new DynamicBuffer<ContainedObjectsBuffer>(); for (int i = 0; i < 70; i++) b.Add(default); w.EntityManager.PutBuffer(p, b);
        var iv = new DynamicBuffer<InventoryBuffer>();
        // 2026-11-10 가방상자-결함수정: as in the game (InventoryConverter.cs:37-57) the gear slots lie in no InventoryBuffer
        iv.Add(new() { startIndex = 0, size = 40, sizeX = 10, sizeY = 4, maxSize = 40, extraInventorySizeSlot = 47 });
        w.EntityManager.PutBuffer(p, iv); w.EntityManager.PutBuffer(p, new DynamicBuffer<UIActionBuffer>()); w.EntityManager.Put(p, new LocalTransform());
        w.EntityManager.Put(p, new EquipmentCD { helmSlotIndex = 40, breastSlotIndex = 41, pantsSlotIndex = 42, necklaceSlotIndex = 43, ring1SlotIndex = 44, ring2SlotIndex = 45, offHandIndex = 46, bagIndex = 47, lanternIndex = 48, pouch1Index = 49 });
        return (w, p, b);
    }
    static AICandidate Find(List<AICandidate> list, string action) => list.Find(c => c.inventoryMenu != null && c.inventoryMenu.action == action);
    // N3 (2026-11-09 재실기 t934.9-940.3: follow goal, host off screen; root:enter -> categories (도구 4, 무기 1, ...) ->
    // cancel, 20 times in 5.4 s; again 14 times at t1001.7-1006.4). The actual menu remembers the look.
    static void LookMemory()
    {
        var (w, p, b) = Setup();
        b[2] = Item(ObjectID.MiningPick); b[3] = Item(ObjectID.MiningPick); b[6] = Item(ObjectID.CopperSword); b[12] = Item(ObjectID.Mushroom, 30);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Other };
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        UnityEngine.Time.realtimeSinceStartup = 934.9f;
        var enter = Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && !enter.desc.Contains("펼쳐 봄"), "N3: a menu never looked into is offered plainly");
        AIInventoryMenu.ApplyNavigation(w, p, enter, out _);
        AIInventoryMenu.Candidates(w, p, o, "");   // the categories page the model saw
        UnityEngine.Time.realtimeSinceStartup = 935.1f;
        AIInventoryMenu.ApplyNavigation(w, p, Find(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"), out _);
        UnityEngine.Time.realtimeSinceStartup = 935.4f;
        enter = Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(!AIInventoryMenu.Active && enter != null && enter.heldOpen && !enter.listFitsGoal && enter.desc.Contains("최근 0초 전에 펼쳐 봄: 분류 목록(도구·무기·섭취물) — 고른 것 없이 닫음, 그 뒤 내용 같음"),
            "N3/F1 (t935.4 #265): right after a cancel without a choice the unchanged menu is held (marked for the build's goal rule; no bag goal: no goal way) and says the last look — " + enter?.desc);
        b[12] = Item(ObjectID.Mushroom, 29);   // ate one: a count changes, the kinds do not
        UnityEngine.Time.realtimeSinceStartup = 950f;
        Check(Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter")?.heldOpen == true, "N3: a count change (one eaten) keeps the hold");
        UnityEngine.Time.realtimeSinceStartup = 965.2f;
        enter = Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && !enter.heldOpen && enter.desc.Contains("최근 30초 전에 펼쳐 봄: 분류 목록(도구·무기·섭취물) — 고른 것 없이 닫음, 그 뒤 내용 같음"),
            "N3: after 30 s the entry comes back and says what the last look saw — " + enter?.desc);
        AIInventoryMenu.ApplyNavigation(w, p, enter, out _); AIInventoryMenu.Candidates(w, p, o, "");
        AIInventoryMenu.ApplyNavigation(w, p, Find(AIInventoryMenu.Candidates(w, p, o, ""), "back"), out _);
        Check(!AIInventoryMenu.Active && Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter")?.heldOpen == true, "N3: 'back' out of the first step closes the menu like cancel");
        b[20] = Item(ObjectID.Bow);   // picked up a new kind
        enter = Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && !enter.heldOpen && enter.desc.Contains("그 뒤 바뀜(새로 생김 Bow)"), "N3: a new item kind offers the menu again at once and names it — " + enter?.desc);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Other };
        b[20] = default;
        Check(Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter") is AICandidate fresh && !fresh.desc.Contains("펼쳐 봄") && !fresh.heldOpen, "N3: a new goal starts a new memory");
        // F1 (검수 2026-11-09, 재실기 #506): goal "기지 상자에 CopperBar 보관" (CopperOre stands in for CopperBar here) with it in the bag — the menu holds the
        // goal's way, so its held entry is marked as fitting the goal (the build keeps it, ListBrowseMemory.Apply)
        b[14] = Item(ObjectID.CopperOre, 26);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Store, item = ObjectID.CopperOre, where = "base" };
        UnityEngine.Time.realtimeSinceStartup = 1320f;
        AIInventoryMenu.ApplyNavigation(w, p, Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter"), out _); AIInventoryMenu.Candidates(w, p, o, "");
        AIInventoryMenu.ApplyNavigation(w, p, Find(AIInventoryMenu.Candidates(w, p, o, ""), "cancel"), out _);
        UnityEngine.Time.realtimeSinceStartup = 1321f;
        enter = Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter");
        Check(enter != null && enter.heldOpen && enter.listFitsGoal && enter.desc.Contains("최근 1초 전에 펼쳐 봄") && enter.desc.Contains("고른 것 없이 닫음"),
            "F1 (#506): under the store goal the held entry is the goal's way (kept by the build) and says the last look — " + enter?.desc);
        b[14] = default;
        Check(Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter") is AICandidate noBar && !noBar.listFitsGoal, "F1: without the goal item in the bag the menu holds no way to the store goal");
        b[14] = Item(ObjectID.CopperOre, 26);
        AIGoals.Goal = new AIGoal { kind = GoalKind.Home };
        Check(Find(AIInventoryMenu.Candidates(w, p, o, ""), "enter") is AICandidate follow && !follow.listFitsGoal, "F1: a goal that is no bag goal (home) finds no way in the menu");
        b[14] = default;
        UnityEngine.Time.realtimeSinceStartup = 0;
    }
    static int Main()
    {
        var (w, p, b) = Setup();
        b[12] = Item(ObjectID.CopperBreastArmor); b[3] = Item(ObjectID.MiningPick);
        var goal = new AIGoal { kind = GoalKind.Give, item = ObjectID.CopperBreastArmor, count = 1, where = "Luminous" };
        AIGoals.Goal = goal; AIInventory.GoalSet(w, p, goal);
        var o = new AIObservation { pos = AIBody.Pos(w, p) };
        var enter = AIInventoryMenu.Candidates(w, p, o, "");
        AIInventoryMenu.ApplyNavigation(w, p, enter[0], out _);
        var categories = AIInventoryMenu.Candidates(w, p, o, "");
        var wear = categories.Find(c => c.desc.StartsWith("분류 착용 장비")); var tools = categories.Find(c => c.desc.StartsWith("분류 도구"));
        Check(wear != null && wear.desc.Contains("목표 품목 CopperBreastArmor 1칸 — 현재 목표의 갈래") && tools != null && !tools.desc.Contains("목표 품목"),
            "category choice marks the class holding the goal item, other classes unmarked");
        Check(categories.FindAll(c => c.desc.StartsWith("분류 ")).Count == 2, "marking keeps every category choice (none removed or merged)");
        AIInventoryMenu.ApplyNavigation(w, p, tools, out _);
        string relation = AIInventoryMenu.GoalRelation(w, p, goal);
        Check(relation.Contains("가방 12('착용 장비')") && relation.Contains("'도구'에 없음")
            && relation.Contains("수령자 Luminous(안 보임) 수령 0/1") && relation.Contains("보이는 동료에게 전달"),
            "rejected-completion facts name the item's slot and class, the open class lacking it, the recipient and receipt");
        AIInventoryMenu.ApplyNavigation(w, p, Find(AIInventoryMenu.Candidates(w, p, o, ""), "back"), out _);
        AIInventoryMenu.ApplyNavigation(w, p, AIInventoryMenu.Candidates(w, p, o, "").Find(c => c.desc.StartsWith("분류 착용 장비")), out _);
        var items = AIInventoryMenu.Candidates(w, p, o, "");
        Check(items.Exists(c => c.desc.Contains("가방 12") && c.desc.Contains("목표 품목")), "item choice marks the goal item");
        Check(AIInventoryMenu.GoalRelation(w, p, goal).Contains("'착용 장비'에 있음"), "relation reflects the class now open");
        AIGoals.Goal = new AIGoal { kind = GoalKind.Other };
        AIInventoryMenu.Reset(); AIInventoryMenu.ApplyNavigation(w, p, AIInventoryMenu.Candidates(w, p, o, "")[0], out _);
        Check(!AIInventoryMenu.Candidates(w, p, o, "").Exists(c => c.desc.Contains("목표 품목")), "no inventory goal: no marks");
        LookMemory();
        ChestTreeScenes(); Review2Tree(); Review3Tree(); Bagfix2Tree(); Bagfix3Menu(); Bagfix4Where(); Bagfix4TargetChest(); Bagfix4Navs(); Bagfix4Hold(); Bagfix4NoWay(); Bagfix4Ops(); Bagfix4NamedHold(); Bagfix4KeptLoop(); Bagfix4ChestHoldKinds();
        Bagfix5KeptBody(); Bagfix5GoalChestNoWay(); Bagfix5FullGoalChest(); Bagfix5WalledChest(); Bagfix5DirectFromStart(); Bagfix5PlaceMarks();
        Console.WriteLine($"INVENTORY MENU CHECKS {count}, FAILED {failed}");
        return failed;
    }
}
