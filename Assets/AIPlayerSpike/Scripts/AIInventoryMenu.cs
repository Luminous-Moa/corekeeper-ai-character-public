// Inventory selection is a menu, not a body skill. Only a confirmed leaf carries a normal game operation.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

internal sealed class AIInventoryMenuFrame
{
    internal string step = "categories", category = "", mode = "", digits = "", recipientName = "", sourceRole = "", chestArea = "";
    internal bool fromChest, selected, hasChest, unconfirmedNamed;
    // 상자 트리 재설계 (사용자 결정 2026-11-10): the chest work is chosen to the end from afar; the chosen remembered item
    // (take) and the amount bound of the errand step
    internal ObjectID errandItem = ObjectID.None;
    internal int errandMax;
    internal string errandGear = "";   // F6: the gear slot name of a wear errand
    internal int errandSlot = -1, errandVariation = -1, errandDur = -1;   // 안 쓰는 물건 정리 X7b (5-2): a take of one marked chest slot (-1: by name)
    internal Entity source, chest, recipient;
    internal ObjectID chestId;
    internal int2 chestTile;
    internal int slot = -1, count;
    internal ContainedObjectsBuffer before;
    internal AIInventoryMove template;
    internal AIInventoryMenuFrame Copy() => (AIInventoryMenuFrame)MemberwiseClone();
}

public sealed class AIInventoryMenuChoice
{
    public readonly int revision;
    public readonly string node, action;
    public readonly bool IsLeaf;
    internal readonly AIInventoryMenuFrame next;
    internal readonly bool replace;
    internal AIInventoryMenuChoice(int revision, string node, string action, AIInventoryMenuFrame next, bool replace = false, bool leaf = false)
    { this.revision = revision; this.node = node; this.action = action; this.next = next?.Copy(); this.replace = replace; IsLeaf = leaf; }
}

public static class AIInventoryMenu
{
    private sealed class State
    {
        internal int revision;
        internal World world;
        internal Entity player;
        internal AIGoal goal;
        internal string notice = "";
        internal bool leafless;   // 가방상자 실기4 결함 5c: the step last built offered nothing but back / cancel
        internal readonly List<AIInventoryMenuFrame> path = new List<AIInventoryMenuFrame>();
        internal AIInventoryMenuFrame Current => path.Count == 0 ? null : path[path.Count - 1];
    }
    private sealed class Item
    {
        internal Entity source;
        internal int slot;
        internal string location, category;
        internal ContainedObjectsBuffer value;
    }
    private static readonly Dictionary<AIAgent, State> States = new Dictionary<AIAgent, State>();
    private static int _revision;
    private static int NextRevision() => unchecked(++_revision);
    private static State S
    {
        get
        {
            var who = AIAgent.Cur;
            if (!States.TryGetValue(who, out var state)) States[who] = state = new State { revision = NextRevision() };
            return state;
        }
    }
    public static bool Active => S.Current != null;
    // N3 (2026-11-09 재실기 t934.9-940.3, t1001.7-1006.4: root:enter <-> categories:cancel 20 and 14 times): what the last
    // look into the menu saw (Core ListBrowseMemory). Kept apart from State, which Reset() replaces on every life-list step;
    // a new goal starts a new memory. Only a chosen leaf counts as using the look (the menu holds no other action).
    private sealed class Look
    {
        internal object goal;
        internal string signature = "";
        internal bool holdLogged;
        internal readonly ListBrowseMemory memory = new ListBrowseMemory("분류 목록만 보고 들어가지 않음");
        internal readonly MenuRepeatHold hold = new MenuRepeatHold();   // 가방상자 실기결함 5
        internal readonly PendingReports stall = new PendingReports();   // the reports for the upper LLM, all sent together
        internal bool placeSeen, placeHas; internal string placeWhy = "";   // 가방상자 실기결함 4: the place goal's own choice, last build
        internal bool keptStopped;   // 검수 2 고칠 것 2: the kept entry (goalWay) was withheld after MenuRepeatHold.KeptLoops empty looks
    }
    // 가방상자 실기결함 5: an action was chosen (the empty looks in a row start over); the upper LLM answered (a hold ends);
    // the hold's report, once (AIExpedition.ChoicesSent sends it while a real goal is watched)
    public static void BodyAction() => L.memory.BodyAction();
    public static void UpperAnswered() => L.hold.Answered();
    public static List<string> TakeStallReports() => L.stall.TakeAll();
    // 가방상자 실기결함 4: whether the place goal's own choices (place / walk to the place) exist now, and why not (AIPlaceGoal).
    // A placeable item of the goal says it on its bag line: placing is chosen among the goal's options (they carry the spot
    // and what placing there does), not from the bag menu.
    public static void NotePlaceChoice(bool has, string why) { var look = L; look.placeSeen = true; look.placeHas = has; look.placeWhy = why ?? ""; }
    private static string PlaceNote(ObjectID item)
    {
        var g = AIGoals.Goal; var look = L;
        if (g == null || g.kind != GoalKind.Place || g.item != item || !look.placeSeen) return "";
        return look.placeHas ? " · 놓기는 목표 선택지에서 고름(지금 있음)" : $" · 놓기는 목표 선택지에서 고름(지금 없음{(look.placeWhy == "" ? "" : " — " + look.placeWhy)})";
    }
    private static readonly Dictionary<AIAgent, Look> Looks = new Dictionary<AIAgent, Look>();
    private static Look L
    {
        get
        {
            var who = AIAgent.Cur;
            if (!Looks.TryGetValue(who, out var look) || !ReferenceEquals(look.goal, AIGoals.Goal)) Looks[who] = look = new Look { goal = AIGoals.Goal };
            return look;
        }
    }
    private static float Now => UnityEngine.Time.realtimeSinceStartup;
    // The menu's contents by kind (the meaningful-change signature): carried item kinds, the known chests (the same set the chest
    // steps list — 기지 자원 원칙 1b: with basestock.on a base chest is the table's), presets — never counts.
    private static string LookSignature(World world, Entity player)
    {
        var kinds = new List<string>();
        foreach (var item in Items(world, player, new AIInventoryMenuFrame { source = player })) kinds.Add(item.value.objectID.ToString());
        foreach (var chest in AIBase.KnownChests()) kinds.Add($"상자 {chest.tile.x},{chest.tile.y}");
        int presets = AIInventoryBulk.PresetCount(world, player);
        if (presets > 1) kinds.Add("착용 프리셋 " + presets + "개");
        return ListBrowseMemory.Signature(kinds);
    }
    public static void Reset(string reason = "가방 선택 초기화")
    {
        States[AIAgent.Cur] = new State { revision = NextRevision(), notice = reason ?? "" };
    }
    private static void Ensure(World world, Entity player)
    {
        var s = S;
        if (ReferenceEquals(s.world, world) && s.player == player && ReferenceEquals(s.goal, AIGoals.Goal)) return;
        s.path.Clear(); s.revision = NextRevision(); s.world = world; s.player = player; s.goal = AIGoals.Goal;
        s.notice = "목표/캐릭터/월드 변경으로 이전 가방 선택을 닫음. 몸 동작과 부탁은 메뉴가 변경하지 않음";
    }
    private static string Node => S.Current?.step ?? "root";
    private static void Replace(AIInventoryMenuFrame frame, string notice)
    {
        var s = S;
        if (s.path.Count == 0) s.path.Add(frame.Copy()); else s.path[s.path.Count - 1] = frame.Copy();
        s.revision = NextRevision(); s.notice = notice ?? "";
    }
    private static AIBase.ChestMem Memory(AIInventoryMenuFrame frame) => frame != null && frame.hasChest ?
        AIBase.KnownChests().Find(c => c.id == frame.chestId && math.all(c.tile == frame.chestTile)) : null;
    private static bool Readable(World world, Entity player) => world != null && world.IsCreated && world.EntityManager.Exists(player) &&
        world.EntityManager.HasBuffer<ContainedObjectsBuffer>(player) && world.EntityManager.HasBuffer<InventoryBuffer>(player);

    // This is a new possession-menu grouping based on actual game ObjectType, not a claim about the creative UI.
    internal static string Category(ContainedObjectsBuffer value)
    {
        var info = AIInventory.Info(value);
        if (info == null) return "기타·분류 불명";
        switch (info.objectType.ToString())
        {
            case "Helm": case "BreastArmor": case "PantsArmor": case "Necklace": case "Ring": case "Offhand": case "Bag": case "Lantern": case "Pouch": return "착용 장비";
            case "MeleeWeapon": case "RangeWeapon": case "SummoningWeapon": case "ThrowingWeapon": case "BeamWeapon": return "무기";
            case "Shovel": case "Hoe": case "MiningPick": case "PaintTool": case "FishingRod": case "BugNet": case "Sledge": case "RoofingTool": case "DrillTool": case "WaterCan": case "Bucket": case "Seeder": return "도구";
            case "CastingItem": return "사용 아이템";
            case "Eatable": return "섭취물";
            case "PlaceablePrefab": case "TrainingDummy": return "설치물";
            case "Critter": case "Pet": case "Creature": return "생물·반려동물";
            case "Valuable": return "귀중품";
            case "UniqueCraftingComponent": return "특수 제작 부품";
            case "KeyItem": return "열쇠·중요 물품";
            case "Instrument": return "악기";
            case "NonUsable": return "재료·기타";
            default: return "기타·분류 불명";
        }
    }
    private static string ItemText(ContainedObjectsBuffer value)
    {
        var info = AIInventory.Info(value);
        string amount = info == null ? $"원시 상태 {value.amount}, 수량/상태 불명" : $"상태 {value.amount}, 개수 {AIInventory.Quantity(value)}";
        return $"{value.objectID} (변형 {value.variation}, {amount})";
    }
    private static string SourceRole(World world, Entity player, Entity source, int slot, bool fromChest, Entity chest)
    {
        if (fromChest)
        {
            var em = world.EntityManager;
            if (source != chest || !em.Exists(chest) || !em.HasBuffer<InventoryBuffer>(chest)) return "관측 상자 위치 아님";
            var inventories = em.GetBuffer<InventoryBuffer>(chest, true);
            return inventories.Length > 0 && slot >= inventories[0].startIndex && slot < inventories[0].startIndex + inventories[0].size ? "관측한 상자" : "상자 인벤토리 범위 밖";
        }
        if (source != player) return "자기 보유 위치 아님";
        if (AIInventory.IsMain(world, player, slot)) return slot < 10 ? "핫바" : "주 가방";
        foreach (var pouch in AIInventory.Pouches(world, player)) if (slot >= pouch.start && slot < pouch.end) return "파우치" + (pouch.pouch + 1);
        foreach (var gear in AIInventory.GearSlots(world, player)) if (gear.slot == slot) return "현재 착용 " + gear.name;
        return "현재 주 가방/착용 범위 밖";
    }
    private static List<Item> Items(World world, Entity player, AIInventoryMenuFrame frame)
    {
        var result = new List<Item>(); if (!Readable(world, player)) return result;
        var seen = new HashSet<int>();
        void Add(Entity source, int slot, string location)
        {
            if (!seen.Add(slot) || !AIInventory.Read(world, source, slot, out var value) || value.objectID == ObjectID.None) return;
            result.Add(new Item { source = source, slot = slot, location = location, value = value, category = Category(value) });
        }
        if (frame.fromChest)
        {
            if (!AIInventory.MenuChestOpened(world, player, frame.chest)) return result;
            var inv = world.EntityManager.GetBuffer<InventoryBuffer>(frame.chest, true); if (inv.Length == 0) return result;
            for (int i = inv[0].startIndex; i < inv[0].startIndex + inv[0].size; i++) Add(frame.chest, i, $"상자 chest:{frame.chestTile.x},{frame.chestTile.y} 슬롯 {i}");
        }
        else
        {
            for (int i = AIInventory.MainStart(world, player); i < AIInventory.MainEnd(world, player); i++) Add(player, i, i < 10 ? "핫바 " + i : "가방 " + i);
            // 2026-11-08 B1: the separate inventories of worn pouches (game puts matching pickups there first).
            foreach (var pouch in AIInventory.Pouches(world, player)) for (int i = pouch.start; i < pouch.end; i++) Add(player, i, $"파우치{pouch.pouch + 1} 칸 {i}");
            foreach (var gear in AIInventory.GearSlots(world, player)) Add(player, gear.slot, $"현재 착용 {gear.name} 슬롯 {gear.slot}");
        }
        return result;
    }
    private static AICandidate Navigation(string action, string label, AIInventoryMenuFrame next = null, bool replace = false)
    {
        var token = new AIInventoryMenuChoice(S.revision, Node, action, next, replace);
        return new AICandidate { kind = "inventory_menu", key = $"inventory-menu:{token.revision}:{token.node}:{action}:{label}", desc = label + " · 선택 단계만 변경, 물품/몸 동작/목표는 변경하지 않음", inventoryMenu = token };
    }
    private static AICandidate Leaf(AICandidate candidate, AIInventoryMenuFrame next = null)
    {
        candidate.inventoryMenu = new AIInventoryMenuChoice(S.revision, Node, "execute", next, true, true);
        candidate.desc = "실행 확인 — " + candidate.desc;
        return candidate;
    }
    private static void Common(List<AICandidate> result, string fact = null)
    {
        result.Add(Navigation("back", "이전 선택 단계로 돌아가기" + (fact == null ? "" : " · " + fact)));   // 실기3 결함 4: a step with no execution says why
        result.Add(Navigation("cancel", "가방 선택 전체 취소 — 원래 부탁과 진행 중 몸 동작은 유지"));
    }
    private static string ValidateFrame(World world, Entity player, AIInventoryMenuFrame frame)
    {
        if (frame == null) return null;
        if (frame.hasChest && Memory(frame) == null) return "선택한 상자 기억/소유가 바뀜";
        if (frame.selected)
        {
            string role = SourceRole(world, player, frame.source, frame.slot, frame.fromChest, frame.chest);
            if (role != frame.sourceRole) return $"선택한 물품의 위치 역할이 바뀜: 슬롯 {frame.slot}, {frame.sourceRole} → {role}";
        }
        if (frame.selected && (!AIInventory.Read(world, frame.source, frame.slot, out var current) || !current.EqualsExact(frame.before))) return "선택한 물품의 슬롯/변형/상태가 바뀜";
        if (frame.template != null)
        {
            string stale = AIInventory.Stale(world, player, frame.template);
            if (stale != null) return stale;
        }
        return null;
    }
    private static void Recover(World world, Entity player, string why)
    {
        var s = S; var current = s.Current;
        if (current == null) return;
        int items = s.path.FindLastIndex(f => f.step == "items");
        if (items >= 0) s.path.RemoveRange(items + 1, s.path.Count - items - 1);
        else { s.path.Clear(); s.path.Add(new AIInventoryMenuFrame { source = player }); }
        s.revision = NextRevision(); s.notice = why + ". 현재 실제 물품에서 다시 고름";
    }
    // ---- 상자 트리 재설계 (사용자 결정 2026-11-10; 11-08 pol.chest-open-mode '연 상자의 일과 닫기만 선택'을 대체): there is
    // no chest open mode. A chest's work is chosen to the end here from the chest memory (what was inside when it was last
    // opened, and when), and the leaf is an errand: the AI walks there, opens it, compares, does it, closes it.
    // What other features need from chests (AIBase.ShownNeeds: a craft material short, food while hungry, seeds) is said
    // on the steps as facts; the choice count does not grow.
    // 검수 2 N-F4 (2026-11-10): on the take side the goal item is a need from chests only for a goal that takes it out of a
    // chest (Take, a chest its where allows), or that uses it (Equip, Hold, Give) while the bag has none — a store goal's
    // item, or a chest outside the take goal's where, is no need (NeedsInChests, the chest facts, the item order and the
    // nearest mark all use this one definition)
    private static bool GoalNeedsFromChest(World world, Entity player, AIBase.ChestMem memory, ObjectID id)
    {
        var g = AIGoals.Goal;
        if (id == ObjectID.None || GoalItem() != id) return false;
        if (g.kind == GoalKind.Take) return memory == null || AIInventory.ChestWhere(world, player, g.where, memory, g.item);   // 기지 자원 원칙 ③-1: a take's where
        // 가방상자 검수 3 r3: only carried slots count (a worn ring is not one to wear again); a give needs the rest of its count
        int carried = 0; foreach (var i in Items(world, player, new AIInventoryMenuFrame { source = player })) if (i.value.objectID == id && i.source == player && AIInventory.IsCarried(world, player, i.slot)) carried += AIInventory.Quantity(i.value);
        if (g.kind == GoalKind.Equip || g.kind == GoalKind.Hold) return carried == 0;
        if (g.kind == GoalKind.Give) return carried < math.max(1, g.count - AIInventory.MovedForGoal(g));
        return false;
    }
    private static bool Needed(World world, Entity player, AIBase.ChestMem memory, ObjectID id) => AIBase.NeedFor(id) != null || GoalNeedsFromChest(world, player, memory, id);
    private static string NeedText(World world, Entity player, AIBase.ChestMem memory, ObjectID id)
    {
        var need = AIBase.NeedFor(id);
        string goal = GoalNeedsFromChest(world, player, memory, id) ? "현재 목표 품목" : null;
        if (need == null) return goal == null ? "" : " · " + goal;
        return " · 필요: " + need.why + (goal != null ? ", " + goal : "");
    }
    private static int Remembered(AIBase.ChestMem memory, ObjectID id) => memory != null && memory.openedUnix > 0 && memory.items != null && memory.items.TryGetValue(id, out int n) ? n : 0;
    // 기지 자원 원칙 1b (2026-11-15, live-k5/principle-gap.md 2-3 4): the chest words of the menu. With basestock.on the chests are the
    // known ones (a base chest is the table's, seen or not): "아는 상자(기지 상자는 표)"; a table copy's contents are no memory ("기억 n개" →
    // "n개", "기억보다" → "표보다"). Off: the words as before (no table copies).
    private const string ChestsWord = "아는 상자(기지 상자는 표)";
    private static string MemoryWord(AIBase.ChestMem m) => m != null && m.fromTable ? "" : "기억 ";
    private static string ThanWord(AIBase.ChestMem m) => m != null && m.fromTable ? "표보다" : "기억보다";
    // The needs some known chest holds: "필요한 Wood(만들 것의 재료 1개 모자람)가 기억한 상자 2곳에 있음" (max 3 kinds).
    private static string NeedsInChests(World world, Entity player)
    {
        var parts = new List<string>(); var chests = AIBase.KnownChests(); var said = new HashSet<ObjectID>();
        // 가방상자 검수 3 R3-F1: the goal entry is filtered by the goal's rule only (GoalNeedsFromChest: a take goal's where, a
        // store goal never), a need entry by its need only — so a store goal's Wood that is also a craft material keeps the
        // material's words, and a take goal counts only the chests its where allows. A goal entry that finds none lets the
        // need entry of the same kind speak.
        var wanted = new List<(ObjectID id, string why, bool goal)>();
        if (GoalItem() != ObjectID.None) wanted.Add((GoalItem(), "현재 목표 품목", true));
        foreach (var need in AIBase.ShownNeeds) foreach (var id in need.ids) wanted.Add((id, need.why, false));
        foreach (var w in wanted)
        {
            if (parts.Count >= 3 || said.Contains(w.id)) continue;
            var holding = chests.FindAll(c => Remembered(c, w.id) > 0 && (!w.goal || GoalNeedsFromChest(world, player, c, w.id)));
            if (holding.Count == 0) continue;
            said.Add(w.id);
            int nearest = NearestSteps(world, player, holding, out _);   // 권장 문구 1: the errand's known way
            parts.Add($"필요한 {w.id}({w.why})가 {ChestsWord} {holding.Count}곳에 있음" + (nearest > 0 ? $"(가장 가까운 곳 {nearest}칸)" : nearest == 0 ? "(가장 가까운 곳은 손 닿는 곳)" : holding.Count == 1 ? "(그 상자로 가는 아는 길 없음)" : $"(가까운 {math.min(holding.Count, NearestPlanned)}곳 모두 아는 길 없음)"));   // 검수 2 s11; 가방상자 실기5 고칠 것 6 (다)
        }
        return parts.Count == 0 ? "" : " · " + string.Join("; ", parts);
    }
    // 기지 자원 원칙 ② (2026-11-15, live-k5/principle-gap.md 2-3 3): the entry's one line of what the base chests of the table hold, summed
    // (the goal's item and the shown needs first, AIBaseStock.SumKinds kinds at most) — the action LLM sees the base's resources whether or
    // not a need names them. basestock.on only ("" off, and with no read table chest).
    private static string BaseSumNote()
    {
        var sum = new Dictionary<string, int>(StringComparer.Ordinal); int chests = 0; long oldest = long.MaxValue; bool stale = false;
        foreach (var c in AIBase.KnownChests())
        {
            if (!c.fromTable || c.openedUnix <= 0 || c.items == null) continue;
            chests++; oldest = Math.Min(oldest, c.openedUnix); stale |= c.tableStale;
            foreach (var kv in c.items) if (kv.Value > 0) { string k = kv.Key.ToString(); sum.TryGetValue(k, out int n); sum[k] = n + kv.Value; }
        }
        if (chests == 0) return "";
        var first = new List<string>();
        if (GoalItem() != ObjectID.None) first.Add(GoalItem().ToString());
        foreach (var need in AIBase.ShownNeeds) foreach (var id in need.ids) if (!first.Contains(id.ToString())) first.Add(id.ToString());
        string line = AIBaseStock.SumLine(chests, AIMemory.Ago(oldest), stale, sum, first);
        return line == "" ? "" : " · " + line;
    }
    // The known-way tiles to the nearest of these chests (the errand's way, AIInventory.ErrandRoute; -1 none known).
    // 검수 2 N-F6: a way is planned only for the NearestPlanned chests nearest in a straight line (a plan can cost ~16 ms
    // when the PlanC cache is cold; a base of 20-30 chests made one per chest on every build)
    internal const int NearestPlanned = 3;
    internal static int NearestSteps(World world, Entity player, List<AIBase.ChestMem> chests, out AIBase.ChestMem nearest)
    {
        using var timed = AIFrameProf.S("inventory.nearest");   // 검수 2 N-F6: measured in the live frame table
        int best = -1; nearest = null;
        var me = AIBody.Pos(world, player).xz;
        var order = new List<AIBase.ChestMem>(chests);
        order.Sort((a, b) => { int c = math.distance(me, (float2)a.tile).CompareTo(math.distance(me, (float2)b.tile)); return c != 0 ? c : a.tile.x != b.tile.x ? a.tile.x.CompareTo(b.tile.x) : a.tile.y.CompareTo(b.tile.y); });
        for (int i = 0; i < order.Count && i < NearestPlanned; i++) { var c = order[i]; AIInventory.ErrandRoute(world, player, c, out int steps); if (steps >= 0 && (best < 0 || steps < best)) { best = steps; nearest = c; } }
        return best;
    }
    private static bool HoldsNeeded(World world, Entity player, AIBase.ChestMem c) { foreach (var kv in c.items) if (kv.Value > 0 && Needed(world, player, c, kv.Key)) return true; return false; }
    private static string ChestFacts(World world, Entity player, AIBase.ChestMem memory, AIObservation observation, string route = null)
    {
        float dist = math.distance(observation.pos.xz, (float2)memory.tile);
        string far = route ?? $"여기서 {dist:F0}칸";
        if (memory.openedUnix == 0) return $"내용 모름(연 적 없음), {far}";
        var needs = new List<string>();
        foreach (var kv in memory.items) if (kv.Value > 0 && Needed(world, player, memory, kv.Key)) needs.Add($"{kv.Key} {kv.Value}");
        return $"{(memory.fromTable ? "아는 내용" : "기억한 내용")}({AIBase.ContentsWhen(memory)}): {AIBase.ItemsText(memory.items)}, 빈 칸 {memory.free}/{memory.slots}, {far}" + (needs.Count > 0 ? " · 필요 물품 " + string.Join(", ", needs) + (memory.fromTable ? "(표)" : "(기억)") : "");   // 기지 자원 원칙 1b: a table copy's words
    }
    private static string Where(AIInventoryMenuFrame frame) => $"chest:{frame.chestTile.x},{frame.chestTile.y}";
    // 가방상자 실기3 결함 4 (3b #542: the store errand to chest:-39,14 '아는 길 없음(… 도구 부족 벽 48개 …)' picked at 0.78, FAILED in 0.0 s):
    // the chosen chest's errand steps stop at the chest when no way to it is known; the fact goes on the step (null: a way)
    private static string NoWay(World world, Entity player, AIInventoryMenuFrame frame)
    {
        var memory = Memory(frame); if (memory == null) return null;
        string route = AIInventory.ErrandRoute(world, player, memory, out int steps);
        return steps < 0 ? AIInventory.ErrandNoWayText(Where(frame), route) : null;
    }
    // 가방상자 실기4 결함 5: the no-way words of the chest the current store / take goal names (null: no such chest, or a way)
    private static string GoalChestNoWay(World world, Entity player, string mode)
    {
        if (AIInventory.GoalChestWhere(mode, out int2 tile) == null) return null;
        var memory = AIBase.KnownChests().Find(m => math.all(m.tile == tile)); if (memory == null) return null;
        string route = AIInventory.ErrandRoute(world, player, memory, out int steps);
        return steps < 0 ? route : null;
    }
    [ThreadStatic] private static bool _probeNoRoute;

    // Checks whether a directly named store/take goal passes the exact ChestErrand eligibility rules without requiring a cached route.
    internal static bool CanNamedChestErrandExceptRoute(World world, Entity player, AIObservation observation, AIGoal g, out AIBase.ChestMem memory)
    {
        memory = null;
        if (g == null || !g.IsReal || g.byCode || (g.kind != GoalKind.Store && g.kind != GoalKind.Take)) return false;
        bool store = g.kind == GoalKind.Store;
        if (AIInventory.GoalChestWhere(store ? "store" : "take", out int2 tile) == null) return false;
        Ensure(world, player); if (!Readable(world, player)) return false;
        memory = AIChestStock.MemAt(tile.x, tile.y);
        if (memory == null) return false;
        var items = new List<ObjectID>();
        if (g.item != ObjectID.None) items.Add(g.item);
        else if (store) foreach (var x in AIBase.Storable(world, player, ObjectID.None)) if (!items.Contains(x.id)) items.Add(x.id);
        if (items.Count == 0) return false;
        var obs = observation ?? AIObservation.Take(world, player, false);
        _probeNoRoute = true;
        try
        {
            foreach (var it in items)
                if (ChestErrand(world, player, obs, "", g, memory, it) != null) return true;
            return false;
        }
        finally { _probeNoRoute = false; }
    }

    private static AICandidate ErrandLeaf(World world, Entity player, AIObservation observation, AIInventoryMenuFrame frame, string mode, ObjectID item, int count)
    {
        var memory = Memory(frame); if (memory == null) return null;
        string at = Where(frame);
        int routeSteps = 0;
        string route = _probeNoRoute ? "" : AIInventory.ErrandRoute(world, player, memory, out routeSteps);
        if (!_probeNoRoute && routeSteps < 0) return null;
        string label; int from = -1; ContainedObjectsBuffer source = default; int variation = -1; int holdSlot = -1;
        switch (mode)
        {
            case "errand_take":
                label = memory.openedUnix == 0
                    ? $"상자 {at}에서 {item} {count}개 꺼내기 — 고르면 그 상자로 걸어가 열고 꺼내 가방에 넣음. {AIStockScope.UnseenMark}, {route}. 도착해 열어 보고 {count}개보다 적으면 꺼내지 않고 지금 내용을 알림{NeedText(world, player, memory, item)}"
                    : $"상자 {at}에서 {item} {count}개 꺼내기 — 고르면 그 상자로 걸어가 열고 꺼내 가방에 넣음. {MemoryWord(memory)}{item} {Remembered(memory, item)}개({AIBase.ContentsWhen(memory)}), {route}. 도착해 {ThanWord(memory)} 적으면 꺼내지 않고 지금 내용을 알림{NeedText(world, player, memory, item)}";
                break;
            case "errand_store":
                from = frame.slot; source = frame.before; variation = frame.before.variation; item = frame.before.objectID;
                label = $"{SlotLabel(world, player, frame.slot)} {item} {count}개를 상자 {at}에 넣기 — 고르면 그 상자로 걸어가 열고 넣음. {MemoryWord(memory)}빈 칸 {memory.free}/{memory.slots}" + (Remembered(memory, item) > 0 ? $", 같은 {item} {Remembered(memory, item)}개" : "") + $"({(memory.openedUnix == 0 ? "연 적 없음" : AIBase.ContentsWhen(memory))}), {route}. 도착해 자리가 모자라면 넣지 않고 지금 내용을 알림";
                break;
            case "errand_equip":
            {
                var gear = AIInventory.GearSlots(world, player).Find(x => x.name == frame.errandGear); AIInventory.Read(world, player, gear.slot, out var worn);
                label = $"상자 {at}의 {item}을(를) {frame.errandGear}({gear.slot})에 착용 — 고르면 그 상자로 걸어가 열고 꺼내 바로 착용함, 이전 {AIInventory.Text(worn)} → 상자 칸. {MemoryWord(memory)}{item} {Remembered(memory, item)}개({AIBase.ContentsWhen(memory)}), {route}. 도착해 {ThanWord(memory)} 적으면 착용하지 않고 지금 내용을 알림{NeedText(world, player, memory, item)}";
                break;
            }
            case "errand_hold":
            {
                // 검수 2 N-F3: the slot the errand takes (ChestHoldSlot) and what goes into the chest, as the wear leaf says
                holdSlot = AIInventory.ChestHoldSlot(world, player, item); if (holdSlot < 0) return null;
                AIInventory.Read(world, player, holdSlot, out var there);
                string into = there.objectID == ObjectID.None ? $"빈 핫바 {holdSlot}에 넣어 손에 듦" : $"핫바 {holdSlot}에 넣어 손에 듦, 이전 {AIInventory.Text(there)} → 상자 칸";
                label = $"상자 {at}의 {item}을(를) 손에 들기 — 고르면 그 상자로 걸어가 열고 꺼내 {into}. {MemoryWord(memory)}{item} {Remembered(memory, item)}개({AIBase.ContentsWhen(memory)}), {route}. 도착해 {ThanWord(memory)} 적으면 들지 않고 지금 내용을 알림{NeedText(world, player, memory, item)}";
                break;
            }
            case "errand_sort":
                label = $"상자 {at} 정렬 — 고르면 그 상자로 걸어가 열고 상자 안 물품을 정렬함. {ChestFacts(world, player, memory, observation, route)}";
                break;
            case "errand_stack":
                label = $"상자 {at}에 같은 종류 빠른 쌓기 — 고르면 그 상자로 걸어가 열고, 상자에 이미 든 종류의 내 가방·파우치 물품을 넣음. {ChestFacts(world, player, memory, observation, route)}";
                break;
            default:
                label = memory.openedUnix == 0 ? $"상자 {at} 내용 모름 — 가서 열어보기: 고르면 그 상자로 걸어가 열어 지금 내용을 기억함(물품은 옮기지 않음). {route}"
                    : $"상자 {at} 지금 내용 보기 — 고르면 그 상자로 걸어가 열어 지금 내용을 기억함(물품은 옮기지 않음). {ChestFacts(world, player, memory, observation, route)}";
                mode = "errand_look"; break;
        }
        // 검수 1 F9 (2026-11-10): progress only for a chest the goal's where allows (a base store goal: a base chest); a chest
        // outside it says so
        var g = AIGoals.Goal;
        bool goalKind = g != null && item != ObjectID.None && (mode == "errand_take" && g.kind == GoalKind.Take || mode == "errand_store" && g.kind == GoalKind.Store || mode == "errand_equip" && g.kind == GoalKind.Equip || mode == "errand_hold" && g.kind == GoalKind.Hold) && (g.item == ObjectID.None || g.item == item);
        // 검수 2 N-F2: a wear / hold goal's where names the slot, not a chest — the same slot rule as the progress the errand's
        // own move gets (AIInventory.MenuGoal: the goal's bag slot, a vanity slot only when named, the named ring / hotbar slot)
        bool inWhere = goalKind && (mode == "errand_equip" ? g.slot < 0 && AIInventory.WantsSlot(g.where, frame.errandGear)
            : mode == "errand_hold" ? g.slot < 0 && (g.where == "hand" || AIInventory.WantsSlot(g.where, "hotbar:" + holdSlot))
            : AIInventory.ChestWhere(world, player, g.where, memory, mode == "errand_take" ? item : ObjectID.None, mode == "errand_store"));   // 기지 자원 원칙 ③-1: a take's where
        if (goalKind && !inWhere)
            label += mode != "errand_equip" && mode != "errand_hold" ? $" · 목표의 장소({g.where}) 밖 상자라 목표 진척에 안 셈"
                : g.slot >= 0 ? $" · 목표는 {SlotLabel(world, player, g.slot)}의 물품이라 상자의 것은 목표 진척에 안 셈"
                : mode == "errand_equip" ? $" · 목표의 칸({(string.IsNullOrEmpty(g.where) || g.where == "null" ? "꾸미기 아닌 칸" : g.where)})이 아니라 목표 진척에 안 셈"
                : $" · 목표의 칸({g.where})이 아닌 핫바 {holdSlot}라 목표 진척에 안 셈";
        var move = AIInventory.ErrandMove(mode, memory, item, variation, count, from, source, label);
        move.unconfirmedNamed = frame.unconfirmedNamed;
        if (mode == "errand_equip") move.destination = frame.errandGear;
        if (frame.errandSlot >= 0) { move.errandSlot = frame.errandSlot; move.errandVariation = frame.errandVariation; move.errandDur = frame.errandDur; move.key += ":s" + frame.errandSlot; }   // X7b: that very slot
        if (AIInventory.Stale(world, player, move) != null) return null;
        bool progress = goalKind && inWhere;
        var candidate = AIInventory.MenuCandidate(move); candidate.progress = progress;
        return Leaf(candidate);
    }
    private static string SlotLabel(World world, Entity player, int slot) => AIInventory.SlotName(world, player, slot);
    // F6: take always; wear when a gear slot takes its kind; hold for a weapon / what mines (V6)
    private static List<string> ChestOps(World world, Entity player, ObjectID item)
    {
        var ops = new List<string> { "errand_take" }; var info = PugDatabase.GetObjectInfo(item, 0); if (info == null) return ops;
        if (AIInventory.GearSlots(world, player).Exists(x => x.type == info.objectType)) ops.Add("errand_equip");
        // 가방상자 실기결함 7: no hold of a chest item the hand already holds (the same kind, working)
        if (AIInventory.HoldKind(item, info.objectType.ToString()) /* 검수 2 작은 것 7: the bag menu hold rule */ && AIInventory.ChestHoldSlot(world, player, item) >= 0 && !HandHolds(world, player, item)) ops.Add("errand_hold");   // 검수 2 N-F3
        return ops;
    }
    private static bool HandHolds(World world, Entity player, ObjectID item)
    {
        int held = AIInventory.HeldSlot(world, player);
        return held >= 0 && AIInventory.Read(world, player, held, out var inHand) && inHand.objectID == item && !PlayerController.ItemIsBroken(inHand.objectData);
    }
    // 검수 2 N-F3: a weapon / tool that cannot be held now says why on its chest item (before the walk, not at the chest)
    private static string HoldNote(World world, Entity player, ObjectID item)
    {
        var info = PugDatabase.GetObjectInfo(item, 0);
        return info != null && AIInventory.HoldKind(item, info.objectType.ToString()) && AIInventory.ChestHoldSlot(world, player, item) < 0
            ? " · 손에 들기 없음(핫바에 빈 칸이 없고 남은 칸이 손에 든 물품·장비·도구뿐이라 맞바꾸지 않음)" : "";
    }
    // 검수 1 S1 (2026-11-10): a store goal without an item (e.g. "기지에 보관") stores every storable carried kind — such an
    // item is marked on the bag steps as the goal's target (as the goal item is for a named store)
    private static bool StoreTarget(World world, Item item) { var g = AIGoals.Goal; return g != null && g.kind == GoalKind.Store && g.item == ObjectID.None && g.slot < 0 && item.source != Entity.Null && AIInventory.IsCarried(world, S.player, item.slot) && AIBase.StorableKind(world, item.value.objectID, item.value.variation); }
    // The amount bound of an errand step: a take up to what the chest was seen holding, a store up to the chosen slot's count.
    private static int ErrandMax(World world, Entity player, AIInventoryMenuFrame frame) => frame.errandMax;
    public static List<AICandidate> Candidates(World world, Entity player, AIObservation observation, string currentKey)
    {
        Ensure(world, player); var result = new List<AICandidate>(); if (!Readable(world, player)) return result;
        if (!Active)
        {
            // N3: a menu closed without a choice, contents unchanged by kind, is held for a while; its entry says what that
            // look saw. F1: the held entry is marked, and the build keeps it while the menu holds a way to the goal
            // (FitsGoal) or nothing else moves the goal (ListBrowseMemory.Apply).
            var look = L; look.signature = LookSignature(world, player);
            // 가방상자 실기결함 5: RepeatLimit empty looks in a row hold the entry (whatever the goal rule) until the contents change
            string stall = look.hold.Check(look.memory, look.signature, Now, AIGoals.GoalRevision, "가방 메뉴", out bool repeatHeld);
            // 가방상자 실기2 [6]: the menu that holds the goal's way keeps its entry under the hold (marked held, said why)
            // 검수 2 고칠 것 2: the entry is kept on the goal's way for KeptLoops empty looks at most; then the hold's own rule (the
            // entry withheld until the contents change, the upper LLM answers or MaxSeconds pass), said once
            // 가방상자 실기4 결함 4: the looks of this hold (a body action between them does not start the kept loops over)
            int heldLooks = look.hold.HeldLooks(look.memory);
            bool fits = FitsGoal(world, player), goalWay = repeatHeld && fits && heldLooks < MenuRepeatHold.KeptLoops;
            if (repeatHeld && fits && !goalWay && !look.keptStopped)
            {
                look.keptStopped = true;
                string ended = MenuRepeatHold.KeptEndText("가방 메뉴", heldLooks, look.memory.LastLook(Now));
                look.stall.Add(ended);
                AIPlayerSpikeMod.Log($"INVENTORY MENU: kept entry withheld after {heldLooks} empty looks — " + ended);
            }
            if (!repeatHeld) look.keptStopped = false;
            if (stall != null && goalWay) stall = MenuRepeatHold.KeptReport("가방 메뉴", look.memory.EmptyCloses, look.memory.LastLook(Now));
            if (stall != null) { look.stall.Add(stall); AIPlayerSpikeMod.Log("INVENTORY MENU: entry held — " + stall); }
            // 가방상자 실기5 고칠 것 4 (e5 #42, 3b #66: 13 choices, 10 of them corridor starts, the store only behind the two entries —
            // five decisions away; the model explored): a store / take goal naming its chest gets that chest's errand from the
            // first decision, before the entry — whatever the entry's hold (none for a chest with no known way or no room,
            // GoalChestErrand). Hold / wear goals as before (beside the kept entry only).
            var chestDirect = GoalChestDirect(world, player, observation, currentKey);
            if (chestDirect != null) result.Add(chestDirect);
            if (repeatHeld && !goalWay) return result;
            look.memory.ForOpen(Now, look.signature, out bool hold, out string seenNote);
            if (hold != look.holdLogged) { look.holdLogged = hold; if (hold) AIPlayerSpikeMod.Log("INVENTORY MENU: enter look unchanged (closed without a choice, contents unchanged by kind)"); }
            if (goalWay) seenNote = MenuRepeatHold.KeptNote(look.memory.EmptyCloses, look.memory.LastLook(Now));
            var enter = Navigation("enter", "인벤토리에서 물품 분류와 가능한 조작 고르기" + seenNote + GoalBranchNote(world, player) + NeedsInChests(world, player) + BaseSumNote(), new AIInventoryMenuFrame { source = player });   // 상자 트리: the needs a remembered chest holds; 기지 자원 원칙 ②: the base chests' sum
            enter.heldOpen = hold || goalWay; enter.listFitsGoal = fits && !goalWay;
            result.Add(enter);
            if (goalWay && chestDirect == null) { var direct = GoalDirectLeaf(world, player, observation, currentKey); if (direct != null) result.Add(direct); }   // 실기3 결함 3b
            return result;
        }
        string changed = ValidateFrame(world, player, S.Current);
        if (changed != null) Recover(world, player, changed);
        var frame = S.Current;
        string lookText = null;   // N3: what this look shows (said by the entry after a close without a choice)
        string stepFact = null;   // 실기3 결함 4: why this step offers no errand (no known way to the chosen chest)
        switch (frame.step)
        {
            case "categories":
            {
                var groups = new SortedDictionary<string, int>(StringComparer.Ordinal);
                var goalSlots = new Dictionary<string, int>(StringComparer.Ordinal); var goalItem = GoalItem();
                foreach (var item in Items(world, player, frame))
                {
                    groups.TryGetValue(item.category, out int n); groups[item.category] = n + 1;
                    if (goalItem != ObjectID.None && item.value.objectID == goalItem || StoreTarget(world, item)) { goalSlots.TryGetValue(item.category, out int g); goalSlots[item.category] = g + 1; }
                }
                lookText = "분류 목록(" + string.Join("·", groups.Keys) + ")";
                foreach (var group in groups)
                {
                    var next = frame.Copy(); next.step = "items"; next.category = group.Key;
                    goalSlots.TryGetValue(group.Key, out int goalCount);
                    // 가방상자 실기3 결함 3a (t272.9 #53: '무기' 0 picks in 66 under "hold LaserDrillTool"): the goal item's name and that this
                    // category is the goal's branch
                    result.Add(Navigation("category:" + group.Key, $"분류 {group.Key} — 실제 보유 슬롯 {group.Value}개" + (goalCount > 0 ? $" · {(goalItem != ObjectID.None ? "목표 품목 " + goalItem : "보관 목표 대상")} {goalCount}칸 — 현재 목표의 갈래" : "")   /* 가방상자 검수 2 s13: the item step's words */, next));
                }
                int knownChests = AIBase.KnownChests().Count;   // 기지 자원 원칙 1b: the chests the chest steps list
                if (knownChests > 0)
                {
                    var next = new AIInventoryMenuFrame { step = "chests", source = player, mode = "take" };
                    result.Add(Navigation("own-chests", $"상자에서 꺼내기·상자 일(모든 상자 공용) — {ChestsWord} {knownChests}개에서 상자와 물품·수량을 고르면 그 상자로 가서 함{NeedsInChests(world, player)}", next));
                }
                if (AIInventoryBulk.Moves(world, player, "bag", Entity.Null).Count > 0) { var bulk = frame.Copy(); bulk.step = "bulk"; result.Add(Navigation("bulk", "가방 전체 조작 고르기 — 정렬, 근처 상자에 같은 종류 빠른 쌓기", bulk)); }
                int presetCount = AIInventoryBulk.PresetCount(world, player);
                if (presetCount > 1) { var presets = frame.Copy(); presets.step = "presets"; result.Add(Navigation("presets", $"착용 프리셋 보기·전환 — 현재 프리셋 {AIInventoryBulk.ActivePreset(world, player) + 1}/{presetCount}, 다른 프리셋의 착용 장비 확인", presets)); }
                break;
            }
            case "items":
                foreach (var item in Items(world, player, frame)) if (item.category == frame.category)
                {
                    var next = frame.Copy(); next.step = "operations"; next.source = item.source; next.slot = item.slot; next.before = item.value; next.selected = true; next.template = null;
                    next.sourceRole = SourceRole(world, player, item.source, item.slot, frame.fromChest, frame.chest);
                    result.Add(Navigation("item:" + item.slot, item.location + " · " + ItemText(item.value) + (GoalItem() != ObjectID.None && item.value.objectID == GoalItem() ? " · 목표 품목" : StoreTarget(world, item) ? " · 보관 목표 대상" : "") + PlaceNote(item.value.objectID), next));   // (bag items keep the goal mark; chest needs are said on the chest steps)
                }
                break;
            case "chest":
            {
                // take side: the remembered items (each → amount → confirm), then the chest's own work; an unopened chest
                // offers only the look
                var memory = Memory(frame); if (memory == null) break;
                stepFact = NoWay(world, player, frame); if (stepFact != null) break;   // 실기3 결함 4
                if (memory.openedUnix == 0)
                {
                    var look = ErrandLeaf(world, player, observation, frame, "errand_look", ObjectID.None, 1); if (look != null && look.key != currentKey) result.Add(look);
                    break;
                }
                var kinds = new List<KeyValuePair<ObjectID, int>>(memory.items); kinds.Sort((a, b) => { bool na = Needed(world, player, memory, a.Key), nb = Needed(world, player, memory, b.Key); return na != nb ? nb.CompareTo(na) : string.CompareOrdinal(a.Key.ToString(), b.Key.ToString()); });   // 권장 문구 2
                foreach (var kv in kinds)
                {
                    if (kv.Value <= 0) continue;
                    var next = frame.Copy(); next.errandItem = kv.Key; next.errandMax = kv.Value; next.mode = "errand_take";
                    // F6: gear or a weapon / tool gets the operation step; anything else (one operation) goes on to the amount
                    next.step = ChestOps(world, player, kv.Key).Count > 1 ? "chestop" : "errandqty";
                    result.Add(Navigation("chestitem:" + (int)kv.Key, $"꺼낼 물품 {kv.Key} — {MemoryWord(memory)}{kv.Value}개({AIBase.ContentsWhen(memory)}){NeedText(world, player, memory, kv.Key)}{HoldNote(world, player, kv.Key)}", next));
                }
                foreach (var mode in new[] { "errand_look", "errand_sort", "errand_stack" })
                {
                    if (mode == "errand_sort" && memory.items.Count < 2) continue;
                    if (mode == "errand_stack" && AIShare.QuickStackOffAt(world, memory.tile.x, memory.tile.y)) continue;   // 상자분류정리 K5 4-3-4: no quick stack into the sorted base (off: as before)
                    if (mode == "errand_stack" && !Items(world, player, new AIInventoryMenuFrame { source = player }).Exists(i => Remembered(memory, i.value.objectID) > 0 && AIInventory.IsCarried(world, player, i.slot) && AIInventory.Info(i.value)?.isStackable == true)) continue;   // 검수 1 S15: quick stack moves stackable kinds only
                    var leaf = ErrandLeaf(world, player, observation, frame, mode, ObjectID.None, 1); if (leaf != null && leaf.key != currentKey) result.Add(leaf);
                }
                break;
            }
            case "chestop":
            {
                // F6: what to do with the chest's item — take it into the bag, wear it, or hold it — done by one errand
                foreach (string op in ChestOps(world, player, frame.errandItem))
                {
                    var next = frame.Copy(); next.mode = op;
                    if (op == "errand_take") next.step = "errandqty";
                    else if (op == "errand_equip") next.step = "errandgear";
                    else { next.step = "confirm"; next.count = 1; }
                    result.Add(Navigation("chestop:" + op, "조작 " + (op == "errand_take" ? "가방·파우치로 꺼내기" : op == "errand_equip" ? "착용·교체" : "손에 들기") + GoalOperationNote(GoalItem() != ObjectID.None && frame.errandItem == GoalItem(), op), next));   // 실기3 결함 8
                }
                break;
            }
            case "errandgear":
            {
                // F6: the gear slot as the bag menu's wear (each matching slot; what it holds now)
                var info = PugDatabase.GetObjectInfo(frame.errandItem, 0);
                if (info != null) foreach (var slot in AIInventory.GearSlots(world, player)) if (slot.type == info.objectType)
                {
                    AIInventory.Read(world, player, slot.slot, out var worn);
                    var next = frame.Copy(); next.step = "confirm"; next.count = 1; next.errandGear = slot.name;
                    result.Add(Navigation("gear:" + slot.name, $"목적 슬롯 선택 — 착용 {frame.errandItem} 상자 {Where(frame)} → {slot.name}({slot.slot}), 이전 {AIInventory.Text(worn)} → 상자 칸", next));
                }
                break;
            }
            case "errandqty":
            {
                stepFact = NoWay(world, player, frame); if (stepFact != null) break;   // 실기3 결함 4: the store side stops at the chest
                int maximum = ErrandMax(world, player, frame); if (maximum <= 0) break;
                var amounts = new HashSet<int>();
                void AddAmount(int count, string label)
                {
                    if (count <= 0 || count > maximum || !amounts.Add(count)) return;
                    var next = frame.Copy(); next.step = "confirm"; next.count = count;
                    result.Add(Navigation("quantity:" + count, label, next));
                }
                ObjectID item = frame.mode == "errand_take" ? frame.errandItem : frame.before.objectID;
                var need = AIBase.NeedFor(item);
                // the amount a need or the request names comes first (an equal plain amount is then not repeated)
                if (need != null && need.count > 0 && frame.mode == "errand_take") AddAmount(math.min(need.count, maximum), $"필요한 {math.min(need.count, maximum)}개({need.why})");   // 검수 1 F4: a need is no amount to store away
                var goal = AIGoals.Goal; var chestMemory = Memory(frame);
                if (goal != null && goal.count > 0 && (goal.item == item || goal.item == ObjectID.None) && (frame.mode == "errand_take" && goal.kind == GoalKind.Take || frame.mode == "errand_store" && goal.kind == GoalKind.Store)
                    && chestMemory != null && AIInventory.ChestWhere(world, player, goal.where, chestMemory, frame.mode == "errand_take" ? item : ObjectID.None, frame.mode == "errand_store"))   // 검수 1 F9; 기지 자원 원칙 ③-1
                { int left = math.max(0, goal.count - AIInventory.MovedForGoal(goal)); AddAmount(math.min(left, maximum), $"현재 부탁 잔량 {left}개 중 가능한 {math.min(left, maximum)}개"); }
                AddAmount(1, "수량 1개");
                AddAmount(maximum, frame.mode == "errand_take" ? $"{(chestMemory != null && chestMemory.fromTable ? "상자의 전량" : "기억한 전량")} {maximum}개" : $"이 칸의 전량 {maximum}개");   // 기지 자원 원칙 1b
                var digits = frame.Copy(); digits.step = "number"; digits.digits = "";
                result.Add(Navigation("custom-quantity", $"다른 정확한 수량 입력 — 1~{maximum}, 각 자리 선택 후 확정", digits));
                break;
            }
            case "operations": AddOperations(world, player, frame, result); break;
            case "bulk": case "presets":
                foreach (var move in AIInventoryBulk.Moves(world, player, frame.step == "bulk" ? "bag" : "presets", frame.chest))
                    if (move.key != currentKey) result.Add(Leaf(AIInventory.MenuCandidate(move)));
                break;
            case "chests":
            {
                var memories = AIChestAreas.Within(AIBase.KnownChests(), AIInventory.ChestTile, frame.chestArea); memories.Sort((a, b) => a.tile.x != b.tile.x ? a.tile.x.CompareTo(b.tile.x) : a.tile.y.CompareTo(b.tile.y));   // 기지 자원 원칙 1b
                var areas = AIChestAreas.Split(memories, AIInventory.ChestTile, frame.chestArea);
                // 가방상자 실기3 결함 1 (3b, 3c): the goal's chest (store / take where chest:x,y) is marked on its area and itself, and
                // leads the step — an area step offers it at once, before the areas
                string goalWhere = AIInventory.GoalChestWhere(frame.mode == "store" ? "store" : "take", out int2 goalTile);
                var goalMemory = goalWhere == null ? null : memories.Find(m => math.all(m.tile == goalTile));
                // 가방상자 실기4 결함 5b (#339: '현재 목표 상자' chosen again and again, the no-way fact only inside it): the goal's
                // chest says on its own line that no way to it is known
                string goalNoWay = goalMemory == null ? null : GoalChestNoWay(world, player, frame.mode == "store" ? "store" : "take");
                AIBase.ChestMem nearestNeeded = null; int nearestSteps = -1;
                var placeMarks = AIInventory.GoalPlace(frame.mode == "store" ? "store" : "take");   // 가방상자 실기5 고칠 것 6
                void AddChest(AIBase.ChestMem memory)
                {
                    var next = frame.Copy(); next.hasChest = true; next.chestId = memory.id; next.chestTile = memory.tile; next.chest = Entity.Null; next.template = null;
                    if (frame.mode == "store") { next.step = "errandqty"; next.errandMax = AIInventory.Quantity(frame.before); next.mode = "errand_store"; }
                    else next.step = "chest";
                    result.Add(Navigation("chest:" + memory.tile.x + ":" + memory.tile.y,
                        $"상자 chest:{memory.tile.x},{memory.tile.y} · {memory.id} — {ChestFacts(world, player, memory, observation)}{(ReferenceEquals(memory, nearestNeeded) ? $" · 필요 물품이 있는 상자 중 가장 가까움({(nearestSteps == 0 ? "손 닿는 곳" : "아는 길 " + nearestSteps + "칸")})" : "")}{(ReferenceEquals(memory, goalMemory) ? AIChestAreas.GoalChestNote + (goalNoWay == null ? "" : $" · 지금 이 상자로 가는 {goalNoWay} — 들어가도 실행 선택지 없음") : "")}{(placeMarks == null ? "" : placeMarks.For(world, player, memory))}", next));
                }
                if (areas != null)
                {
                    if (goalMemory != null) AddChest(goalMemory);
                    int holding = goalMemory == null ? -1 : areas.FindIndex(a => AIChestAreas.Holds(a.id, goalTile));
                    if (holding > 0) { var first = areas[holding]; areas.RemoveAt(holding); areas.Insert(0, first); }
                    foreach (var area in areas)
                    {
                        var deeper = frame.Copy(); deeper.step = "chests"; deeper.chestArea = area.id; deeper.template = null;
                        result.Add(Navigation("chestarea:" + area.id, AIChestAreas.Text(area, AIInventory.ChestTile, observation.pos.xz) + (goalMemory != null && AIChestAreas.Holds(area.id, goalTile) ? AIChestAreas.GoalAreaNote(goalWhere) : "") + (placeMarks == null ? "" : placeMarks.ForArea(area.id)), deeper));
                    }
                    break;
                }
                if (frame.mode != "store") nearestSteps = NearestSteps(world, player, memories.FindAll(c => HoldsNeeded(world, player, c)), out nearestNeeded);   // 권장 문구 3 (검수 2 s10·s11: by the known way, said with it)
                if (goalMemory != null) { memories.Remove(goalMemory); memories.Insert(0, goalMemory); }
                foreach (var memory in memories) AddChest(memory);
                break;
            }
            case "recipients":
                foreach (var recipient in AITeammates.Visible(world, player)) if (recipient.entity != player && (recipient.maxHealth <= 0 || recipient.health > 0))
                {
                    var moves = AIInventory.MenuMoves(world, player, frame.source, frame.slot, "give", Entity.Null, recipient.entity, recipient.name, 1);
                    if (moves.Count == 0) continue;
                    var next = Arguments(frame, moves[0], world, player);
                    result.Add(Navigation("recipient:" + recipient.entity.Index, "수령 대상 " + recipient.name + " — 접근 후 바닥 물품과 실제 수령을 확인", next));
                }
                break;
            case "destinations":
                foreach (var move in AIInventory.MenuMoves(world, player, frame.source, frame.slot, frame.mode, frame.chest, frame.recipient, frame.recipientName, 1))
                {
                    var next = Arguments(frame, move, world, player);
                    // 사실 수정 2026-11-09 (재실기 #123 "보관 CopperOre(개수 7) 1개" then 7 moved): the destination step lists moves with a
                    // placeholder count 1; the amount is the next step's, so the label does not say "1개"
                    result.Add(Navigation("destination:" + move.toEntity.Index + ":" + move.to, "목적 슬롯 선택 — " + AIInventoryText.DestinationLabel(move.label, next.step == "quantity"), next));   // 검수 고칠 것-3: only when the next step is the quantity
                }
                break;
            case "quantity": AddQuantities(world, player, frame, result); break;
            case "number": AddDigits(world, player, frame, result); break;
            case "confirm":
            {
                if (AIInventory.Errand(frame.mode))
                {
                    var leaf = ErrandLeaf(world, player, observation, frame, frame.mode, frame.errandItem, frame.count);
                    if (leaf != null && leaf.key != currentKey) result.Add(leaf);
                    else if (leaf == null) stepFact = NoWay(world, player, frame);   // 실기3 결함 4: the way was lost after the chest was chosen
                    break;
                }
                var move = FinalMove(world, player, frame);
                if (move != null && move.key != currentKey) result.Add(Leaf(AIInventory.MenuCandidate(move)));
                break;
            }
        }
        L.memory.Saw(lookText ?? PathText());
        S.leafless = result.Count == 0;   // 가방상자 실기4 결함 5c: this step offers only back / cancel
        Common(result, stepFact);
        return result;
    }
    private static AIInventoryMenuFrame Arguments(AIInventoryMenuFrame frame, AIInventoryMove move, World world, Entity player)
    {
        var next = frame.Copy(); next.template = move; next.recipient = move.recipient; next.recipientName = move.recipientName;
        int maximum = AIInventory.MenuMaximum(world, player, move);
        next.step = move.mode == "equip" || move.mode == "unequip" || move.mode == "hold" || move.mode == "use" || move.swap || maximum == 1 ? "confirm" : "quantity";
        next.count = next.step == "confirm" ? 1 : 0; return next;
    }
    private static void AddOperations(World world, Entity player, AIInventoryMenuFrame frame, List<AICandidate> result)
    {
        // 2026-11-08: chest items can be taken, worn or held directly (B7); carried items can also be used (B4) and moved,
        // split, merged or swapped inside bag/pouches (B8); worn items can be stored/dropped/given directly (B7). An item
        // without DB info keeps the whole-slot moves (store/take/move) instead of no operation at all (B9).
        var operations = new[] { "use", "equip", "unequip", "hold", "move", "store", "drop", "give" };   // 상자 트리: chest items are taken through the chest steps
        bool gear = !frame.fromChest && AIInventory.IsGear(world, player, frame.slot);
        foreach (string mode in operations)
        {
            var next = frame.Copy(); next.mode = mode; next.template = null;
            if (mode == "store")
            {
                if (!(AIInventory.IsCarried(world, player, frame.slot) || gear) || AIBase.KnownChests().Count == 0 || AIInventory.Gate(world, player) != null) continue;   // 기지 자원 원칙 1b
                next.step = "chests"; next.hasChest = false; next.chest = Entity.Null;
            }
            else if (mode == "give")
            {
                bool possible = false;
                foreach (var recipient in AITeammates.Visible(world, player)) if (recipient.entity != player && (recipient.maxHealth <= 0 || recipient.health > 0) &&
                    AIInventory.MenuMoves(world, player, frame.source, frame.slot, mode, Entity.Null, recipient.entity, recipient.name, 1).Count > 0) possible = true;
                if (!possible) continue;
                next.step = "recipients";
            }
            else
            {
                var moves = AIInventory.MenuMoves(world, player, frame.source, frame.slot, mode, frame.chest, Entity.Null, "", 1);
                if (moves.Count == 0) continue;
                if (mode == "drop") next = Arguments(next, moves[0], world, player);
                else next.step = "destinations";
            }
            result.Add(Navigation("operation:" + mode, "조작 " + Operation(mode) + GoalOperationNote(GoalItem() != ObjectID.None ? frame.before.objectID == GoalItem() : StoreTarget(world, new Item { source = frame.source, slot = frame.slot, value = frame.before }), mode), next));
        }
    }
    // 가방상자 실기3 결함 8 (necklace #959: '손에 들기' 0.42 over '착용·교체' 0.34 under the wear goal): the operation step marks the
    // current goal's own operation on the goal's item (as the category and item steps mark the goal item)
    private static string GoalOperationNote(bool goalItem, string mode)
    {
        var g = AIGoals.Goal;
        if (!AIInventory.OwnsGoal(g) || !goalItem) return "";   // goalItem: the goal item (an unnamed store goal: a store target, StoreTarget)
        bool own = g.kind == GoalKind.Equip && (mode == "equip" || mode == "errand_equip") || g.kind == GoalKind.Unequip && mode == "unequip" || g.kind == GoalKind.Hold && (mode == "hold" || mode == "errand_hold")
            || g.kind == GoalKind.Store && mode == "store" || g.kind == GoalKind.Take && mode == "errand_take" || g.kind == GoalKind.Drop && mode == "drop" || g.kind == GoalKind.Give && mode == "give";
        return own ? " · 현재 목표의 조작" : "";
    }
    private static string Operation(string mode)
    {
        switch (mode)
        {
            case "equip": return "착용·교체"; case "unequip": return "착용 해제"; case "hold": return "손에 들기";
            case "store": return "상자에 보관(모든 상자 공용)"; case "take": return "가방·파우치로 꺼내기";
            case "use": return "사용(먹기·쓰기·연주)"; case "move": return "가방·파우치 안 옮기기(나누기·합치기·자리 바꾸기)"; case "drop": return "바닥에 내려놓기"; case "give": return "보이는 동료에게 전달";
            default: return mode;
        }
    }
    private static void AddQuantities(World world, Entity player, AIInventoryMenuFrame frame, List<AICandidate> result)
    {
        int maximum = AIInventory.MenuMaximum(world, player, frame.template); if (maximum <= 0) return;
        var amounts = new HashSet<int>();
        void Add(int count, string label)
        {
            if (count <= 0 || count > maximum || !amounts.Add(count)) return;
            var next = frame.Copy(); next.step = "confirm"; next.count = count;
            result.Add(Navigation("quantity:" + count, label, next));
        }
        Add(1, "수량 1개");
        int requested = AIInventory.MenuRequestedCount(AIInventory.MenuGoal(world, player, frame.template));
        if (requested > 0) Add(math.min(requested, maximum), $"현재 부탁 잔량 {requested}개 중 이 슬롯에서 가능한 {math.min(requested, maximum)}개");
        Add(maximum, $"이 물품/목적 슬롯에서 현재 가능한 전량 {maximum}개");
        var digits = frame.Copy(); digits.step = "number"; digits.digits = "";
        result.Add(Navigation("custom-quantity", $"다른 정확한 수량 입력 — 1~{maximum}, 각 자리 선택 후 확정", digits));
    }
    private static void AddDigits(World world, Entity player, AIInventoryMenuFrame frame, List<AICandidate> result)
    {
        int maximum = AIInventory.Errand(frame.mode) ? ErrandMax(world, player, frame) : AIInventory.MenuMaximum(world, player, frame.template); if (maximum <= 0) return;
        for (int digit = 0; digit <= 9; digit++)
        {
            string text = frame.digits + digit;
            if (!int.TryParse(text, out int value) || value > maximum || text.Length > maximum.ToString().Length) continue;
            var next = frame.Copy(); next.digits = text;
            result.Add(Navigation("digit:" + digit, "수량 자리 " + digit + $" 추가 → {text} (유효 범위 1~{maximum})", next, true));
        }
        if (frame.digits.Length > 0)
        {
            var delete = frame.Copy(); delete.digits = delete.digits.Substring(0, delete.digits.Length - 1);
            result.Add(Navigation("erase-digit", "마지막 수량 자리 지우기", delete, true));
        }
        if (int.TryParse(frame.digits, out int quantity) && quantity > 0 && quantity <= maximum)
        {
            var next = frame.Copy(); next.step = "confirm"; next.count = quantity;
            result.Add(Navigation("number-confirm", $"정확한 수량 {quantity}개로 확정 — 아직 물품은 움직이지 않음", next));
        }
    }
    private static AIInventoryMove FinalMove(World world, Entity player, AIInventoryMenuFrame frame)
    {
        if (frame.template == null || frame.count <= 0) return null;
        var original = frame.template;
        var move = AIInventory.MenuMoves(world, player, frame.source, frame.slot, frame.mode, frame.chest, frame.recipient, frame.recipientName, frame.count)
            .Find(x => x.toEntity == original.toEntity && x.to == original.to && x.recipient == original.recipient && x.beforeFrom.EqualsExact(original.beforeFrom) && x.beforeTo.EqualsExact(original.beforeTo));
        return move;
    }
    public static string Stale(World world, Entity player, AICandidate candidate)
    {
        var token = candidate?.inventoryMenu; if (token == null) return null;
        Ensure(world, player);
        if (token.revision != S.revision || token.node != Node) return "이전 가방 메뉴 단계의 답(revision/node가 바뀜)";
        if (!token.IsLeaf && (token.action == "back" || token.action == "cancel")) return null;
        string changed = ValidateFrame(world, player, S.Current) ?? ValidateFrame(world, player, token.next);
        if (changed != null) { Recover(world, player, changed); return changed; }
        if (token.IsLeaf && candidate.inventory != null)
        {
            changed = AIInventory.Stale(world, player, candidate.inventory);
            if (changed != null) { Recover(world, player, changed); return changed; }
        }
        return null;
    }
    public static bool ApplyNavigation(World world, Entity player, AICandidate candidate, out string note)
    {
        note = ""; if (candidate?.kind != "inventory_menu") return false;
        string stale = Stale(world, player, candidate);
        if (stale != null) { note = stale; return true; }
        var token = candidate.inventoryMenu;
        if (token.action == "cancel") { L.memory.Closed(Now); S.path.Clear(); S.revision = NextRevision(); S.notice = note = "가방 선택만 전체 취소. 원래 부탁/목표/몸 동작 유지"; return true; }
        if (token.action == "back")
        {
            // 실기3 결함 2: one step up is browsing (not counted). 가방상자 실기4 결함 5c (3d: 'chest:-47,13 → 뒤로' 70 + 69 times,
            // about 15 decisions per open): the step up out of a step that offered nothing but back / cancel is counted
            bool leafless = S.leafless; S.leafless = false;
            if (L.memory.Navigated(PathText() + "|back", false, !leafless) && S.path.Count > 1) { CloseAfterNavs(out note); return true; }
            if (S.path.Count > 0) S.path.RemoveAt(S.path.Count - 1);
            if (S.path.Count == 0) L.memory.Closed(Now);   // N3: back out of the first step closes the menu
            S.revision = NextRevision(); S.notice = note = "이전 가방 선택 단계로 돌아감. 물품/목표/몸 동작 유지"; return true;
        }
        if (token.next == null) { note = "가방 메뉴의 다음 단계가 없음"; return true; }
        if (token.action == "enter") L.memory.Opened(Now, L.signature);   // N3
        else if (L.memory.Navigated(PathText() + "|" + token.action, true))
        {
            // 가방상자 실기3 결함 2 (3c '핫바 9 Wood → 상자에 보관 → 뒤로 → 뒤로' ×16, '상자에서 꺼내기·상자 일 ↔ 뒤로' ×83): walked inside
            // MaxNavsWithoutLeaf times without a leaf (as the gather / move list, AIExpedition.NavCloses) — the program closes the
            // menu, an empty look, so the repeat stop (MenuRepeatHold) counts it
            CloseAfterNavs(out note);
            return true;
        }
        if (token.replace && S.path.Count > 0) S.path[S.path.Count - 1] = token.next.Copy(); else S.path.Add(token.next.Copy());
        S.revision = NextRevision(); S.notice = note = "가방 선택 단계: " + PathText(); return true;
    }
    private static void CloseAfterNavs(out string note)
    {
        L.memory.Closed(Now); S.path.Clear(); S.revision = NextRevision(); S.leafless = false;
        S.notice = note = $"가방 메뉴 안에서 {ListBrowseMemory.MaxNavsWithoutLeaf}번 오가며 실행을 고르지 않아 프로그램이 메뉴를 닫음(고른 것 없이 닫음으로 셈). 물품/목표/몸 동작 유지";
        AIPlayerSpikeMod.Log($"INVENTORY MENU: closed after {ListBrowseMemory.MaxNavsWithoutLeaf} navigations without choosing a leaf");
    }
    public static void NoteLeafSelected(AICandidate candidate)
    {
        var token = candidate?.inventoryMenu;
        if (token == null || !token.IsLeaf || token.revision != S.revision || token.node != Node) return;
        L.memory.Used();   // N3: the look led to an operation
        S.path.Clear(); S.revision = NextRevision(); S.notice = "최종 물품 조작을 선택함. 성공은 정상 게임 요청 후 실제 상태로 확인";
    }
    private static string PathText()
    {
        var parts = new List<string> { "인벤토리" };
        foreach (var frame in S.path)
        {
            if (frame.step == "items") parts.Add(frame.category);
            else if (frame.step == "operations") parts.Add($"슬롯 {frame.slot} {frame.before.objectID}");
            else if (frame.step == "chests") parts.Add(frame.mode == "store" ? "넣을 상자" : "상자에서 꺼내기·상자 일");
            else if (frame.step == "chest") parts.Add($"상자 {frame.chestTile.x},{frame.chestTile.y}");
            else if (frame.step == "chestop") parts.Add($"상자 {frame.chestTile.x},{frame.chestTile.y} {frame.errandItem} 조작");
            else if (frame.step == "errandgear") parts.Add("착용 목적 슬롯");
            else if (frame.step == "errandqty") parts.Add($"상자 {frame.chestTile.x},{frame.chestTile.y} {(frame.mode == "errand_take" ? frame.errandItem + " 꺼낼" : "넣을")} 수량");
            else if (frame.step == "destinations") parts.Add(Operation(frame.mode) + " 목적 슬롯");
            else if (frame.step == "recipients") parts.Add("전달 대상");
            else if (frame.step == "quantity" || frame.step == "number") parts.Add("수량" + (frame.digits.Length > 0 ? " " + frame.digits : ""));
            else if (frame.step == "confirm") parts.Add($"실행 확인 {frame.count}개");
            else if (frame.step == "bulk") parts.Add("가방 전체 조작");
            else if (frame.step == "presets") parts.Add("착용 프리셋");
        }
        return string.Join(" → ", parts);
    }
    // The current inventory goal's item, marked as a fact on menu choices (2026-11-08 4/4 C). The tree is unchanged.
    private static ObjectID GoalItem()
    {
        var goal = AIGoals.Goal;
        return goal != null && AIInventory.OwnsGoal(goal) ? goal.item : ObjectID.None;
    }
    // 가방상자 실기2 [4] (live #55: "hold LaserDrillTool" went into '도구'; the item is a BeamWeapon in '무기'): the entry says
    // which category holds the current goal's item (a take goal: the chest step), as the life list's entry says the branch
    private static string GoalBranchNote(World world, Entity player)
    {
        var g = AIGoals.Goal;
        if (g == null || !AIInventory.OwnsGoal(g)) return "";
        var goalItem = GoalItem(); var cats = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var item in Items(world, player, new AIInventoryMenuFrame { source = player }))
            if (goalItem != ObjectID.None && item.value.objectID == goalItem || StoreTarget(world, item)) cats.Add(item.category);
        var words = new List<string>();
        if (cats.Count > 0) words.Add(string.Join("·", cats) + " 분류");
        if (g.kind == GoalKind.Take && AIBase.KnownChests().Count > 0) words.Add("상자에서 꺼내기");   // 기지 자원 원칙 1b
        return LifeGoalPath.EntryGoalNote(g.Text, string.Join(", ", words));
    }
    // 가방상자 실기3 결함 3b (t274.5-312.3: the kept entry of "hold LaserDrillTool" opened and cancelled 54 times, nothing ended
    // the loop): once the goal's way was left empty RepeatLimit times (the entry kept as goalWay), the goal's own operation on a
    // carried goal item is offered beside the entry as a leaf, as the maintenance goal's direct choice — a goal progress
    // choice, so the build's held-entry rule (ListBrowseMemory.Apply) drops the kept entry beside it. Hold and wear goals (one
    // move each): the item's own hotbar slot first, then an empty one, then the rest.
    private const string DirectHead = "현재 목표 바로 실행(가방 메뉴를 거치지 않음) — ";
    // 가방상자 실기5 고칠 것 4: the goal chest's own errand of a store / take goal naming its chest (null: no such goal, or no
    // errand possible now), and whether a choice is that leaf (the choice list puts it first)
    // Direct chest errand on the first menu screen for store/take goals: the named chest errand first, or ScriptChestErrand when no chest is named.
    private static AICandidate GoalChestDirect(World world, Entity player, AIObservation observation, string currentKey)
    {
        var g = AIGoals.Goal;
        if (!AIInventory.OwnsGoal(g) || g.kind != GoalKind.Store && g.kind != GoalKind.Take) return null;
        var direct = g.item == ObjectID.None ? null : GoalChestErrand(world, player, observation, currentKey, g);
        if (direct == null) direct = ScriptChestErrand(world, player, observation, currentKey);
        return direct;
    }
    public static bool IsGoalChestDirect(AICandidate c) => c != null && c.inventory != null && c.inventoryMenu != null && c.inventoryMenu.IsLeaf && AIInventory.Errand(c.inventory.mode) && c.desc != null && c.desc.StartsWith(DirectHead, StringComparison.Ordinal);
    private static AICandidate GoalDirectLeaf(World world, Entity player, AIObservation observation, string currentKey)
    {
        var g = AIGoals.Goal;
        if (!AIInventory.OwnsGoal(g) || g.item == ObjectID.None) return null;
        if (g.kind == GoalKind.Store || g.kind == GoalKind.Take) return GoalChestErrand(world, player, observation, currentKey, g);   // 검수 2 고칠 것 2
        if (g.kind != GoalKind.Hold && g.kind != GoalKind.Equip) return null;
        AIInventoryMove best = null; int bestRank = int.MaxValue;
        foreach (var item in Items(world, player, new AIInventoryMenuFrame { source = player }))
        {
            if (item.value.objectID != g.item || !AIInventory.IsCarried(world, player, item.slot)) continue;
            foreach (var move in AIInventory.MenuMoves(world, player, player, item.slot, g.kind == GoalKind.Hold ? "hold" : "equip", Entity.Null, Entity.Null, "", 1))
            {
                if (move.goal == null || move.key == currentKey) continue;
                int rank = move.from == move.to ? 0 : move.beforeTo.objectID == ObjectID.None ? 1 : 2;
                if (rank < bestRank) { best = move; bestRank = rank; }
            }
        }
        if (best == null) return null;
        var candidate = AIInventory.MenuCandidate(best);
        candidate.inventoryMenu = new AIInventoryMenuChoice(S.revision, Node, "execute", null, true, true);
        candidate.desc = DirectHead + candidate.desc;
        return candidate;
    }
    // 검수 2 고칠 것 2 (탐침: 'Wood → 상자에 보관 → 뒤로 → 뒤로' closed and kept again 12 rounds, 180 decisions): a store / take goal
    // naming its chest (where chest:x,y) gets that chest's errand beside the kept entry — the goal's remainder (a store: what
    // the first carried slot of the item can give, keep honoured; a take: up to what the chest was seen holding). The chest
    // step's own errand leaf (ErrandLeaf: its known way, the goal progress); none when that leaf would not be goal progress.
    private static AICandidate GoalChestErrand(World world, Entity player, AIObservation observation, string currentKey, AIGoal g)
    {
        bool store = g.kind == GoalKind.Store;
        string where = AIInventory.GoalChestWhere(store ? "store" : "take", out int2 tile); if (where == null) return null;
        var memory = AIBase.KnownChests().Find(m => math.all(m.tile == tile)); if (memory == null) return null;
        return ChestErrand(world, player, observation, currentKey, g, memory);
    }
    // 실행층 정비 ① 커밋 3 (design 2-4 · 2-6): the ① rules' rows of the current goal — loaded only while they are in charge
    // (AIBrain.CraftScriptLoad). Equip / hold: the direct leaf whatever the menu's hold. A store / take naming no chest: the
    // errand of the chest the rules choose — a take: the nearest remembered chest seen holding the item; a store: the nearest
    // chest the errand can put the amount into. null: none.
    internal static AICandidate ScriptDirectLeaf(World world, Entity player, AIObservation observation, string currentKey)
    {
        var g = AIGoals.Goal;
        if (g == null || g.kind != GoalKind.Equip && g.kind != GoalKind.Hold) return null;
        Ensure(world, player); if (!Readable(world, player)) return null;
        return GoalDirectLeaf(world, player, observation, currentKey);
    }
    // Builds a chest errand candidate for a store/take goal. A named chest (where chest:x,y) stays pinned to that chest only.
    internal static AICandidate ScriptChestErrand(World world, Entity player, AIObservation observation, string currentKey)
    {
        var g = AIGoals.Goal;
        if (g == null || g.kind != GoalKind.Store && (g.kind != GoalKind.Take || !AIInventory.OwnsGoal(g)) || g.item == ObjectID.None && g.kind != GoalKind.Store) return null;
        bool named = AIInventory.GoalChestWhere(g.kind == GoalKind.Store ? "store" : "take", out int2 tile) != null;
        if (named && g.item != ObjectID.None) return null;   // a named chest with an item: its own direct row (GoalChestDirect)
        Ensure(world, player); if (!Readable(world, player)) return null;
        var items = new List<ObjectID>();
        if (g.item != ObjectID.None) items.Add(g.item);
        else foreach (var x in AIBase.Storable(world, player, ObjectID.None)) if (!items.Contains(x.id)) items.Add(x.id);
        if (items.Count == 0) return null;
        if (AIBasePick.Is(g.where)) return PickedBaseErrand(world, player, observation, currentKey, g, items);   // 기지 선택: that base only
        // 상자분류정리 K5 4-3-3: a store naming no chest in the sorted base — each item's role chest first, no nearest-chest fallback (3-7; off / not
        // sorted: the lines below as they were)
        // 기지 선택 base 통일 (2026-11-26, 사용자 결정 "llm이 지정 안하고 기지라고만 하면 코어쪽 우선"): a store whose where is the base words
        // (base · base:area:…) — the main base's role chests (AIShare.StoreRoledChestsMain), not the base I stand in; where none as before
        bool baseWord = g.kind == GoalKind.Store && !named && AIInventory.IsBaseWhere(g.where);
        if (g.kind == GoalKind.Store && !named && (baseWord ? AIShare.StoreRoledChestsMain(world, player, items, out var roled) : AIShare.StoreRoledChests(world, player, items, out roled))) { foreach (var (rm, rit) in roled) { var rl = ChestErrand(world, player, observation, currentKey, g, rm, rit); if (rl != null) return rl; } return null; }
        var chests = ScriptChestOrder(world, player, observation.pos.xz, g, named, tile, baseWord, out bool mainNext);
        foreach (var memory in chests)
            foreach (var it in items)
            {
                if (g.kind == GoalKind.Take && Remembered(memory, it) <= 0) continue;
                var leaf = ChestErrand(world, player, observation, currentKey, g, memory, it);
                if (leaf != null) return leaf;
            }
        // 상자-후보-기지밖 ⑥ (사용자 결정 "본 기지로 가게 고쳐줘"): sorting on, a store naming no place, the base I stand in not deciding and
        // no chest above taking anything — the main base's role chests (AIShare.StoreRoledChestsMain; the sorted main base's chests were left
        // out above by PrepStoreOk, its roles place things there). None there either: no row, '넣을 상자 없음' as before
        if (mainNext && AIShare.StoreRoledChestsMain(world, player, items, out var mainPicks))
            foreach (var (mm, mit) in mainPicks) { var ml = ChestErrand(world, player, observation, currentKey, g, mm, mit); if (ml != null) return ml; }
        return null;
    }
    // the chests a store / take naming no chest (or an area, the base words) may go to, in the order they are tried: the failure memory's
    // order first (WayChestOrder: a chest a walk failed at lately, then one with no way found, after the others — a past failure never leaves
    // a chest out), then the nearest. mainNext: the main base's role chests come after them (상자-후보-기지밖 ⑥). The ① rules' blocked words
    // name the chests not gone to yet from the same list
    internal static List<AIBase.ChestMem> ScriptChestOrder(World world, Entity player, float2 here, AIGoal g, bool named, int2 tile, bool baseWord, out bool mainNext)
    {
        var chests = AIBase.KnownChests();
        if (named) chests = chests.FindAll(m => math.all(m.tile == tile));
        // base 통일: the base words — the main base's chests only (the goal counts only those: AIInventory.ChestWhere), sorting on or off; no
        // outpost chest first, no other base after (none there: no row — the base store's old take / place / make lines, AIBase.Candidates)
        if (baseWord) chests = chests.FindAll(m => AIInventory.BaseWhereChest(world, player, true, g.where, m.tile));   // 보관base-통합: the one chest rule (검수 사소 3: with a base area's area)
        // 상자-후보-기지밖 F1: sorting on and the roles not deciding — a store naming no chest or area offers no chest outside every world base
        // here too (AIBase.Candidates' rule A, AIChestSort.StoreChestOffered); off: every known chest as before
        // F1 검수 사소 2: nor a chest of a sorted base (AIShare.PrepStoreOk, Candidates' K5 3-7 1 · 4 — no 'any chest' store into it; the roles
        // place things there); a store naming an area keeps every chest as asked
        mainNext = false;
        if (g.kind == GoalKind.Store && !named && AITestSwitches.ChestSortActive)
        {
            bool namedWhere = AIChestSort.StoreNamesPlace(g.where, AIInventory.IsBaseWhere(g.where));
            chests = chests.FindAll(m => AIChestSort.StoreChestOffered(true, namedWhere, AIBase.InWorldBase(m.tile)) && (namedWhere || AIShare.PrepStoreOk(world, m.tile.x, m.tile.y)));
            mainNext = !namedWhere && !baseWord;   // base 통일: the base words are the main base already (no ⑥ step after)
        }
        chests.Sort((a, b) => { int r = AIWayLayer.Memory.ChestRank(a.tile).CompareTo(AIWayLayer.Memory.ChestRank(b.tile)); return r != 0 ? r : math.distance((float2)a.tile, here).CompareTo(math.distance((float2)b.tile, here)); });
        return chests;
    }
    // 기지 선택 (2026-11-26, 사용자 결정 "기지를 선택할 수 있게 해줘" · 꺼내기도 "같이 하자"): a store / take whose where picks a base
    // (AIBasePick: base:main · base:tile:x,y) — that base's chests only, no other base after. A store into the main base with sorting on
    // and its roles deciding: each item's role chest (AIShare.StoreRoledChestsMain), nothing else; otherwise (an outpost — not sorted —,
    // sorting off, the roles not deciding) the base's known chests nearest first. A take: the base's chests remembered holding the item.
    // null: no row — the step ends blocked with the reason (AIBrain.CraftScript, AIBasePick.StoreWhy / TakeWhy)
    internal static AICandidate PickedBaseErrand(World world, Entity player, AIObservation observation, string currentKey, AIGoal g, List<ObjectID> items)
    {
        if (!AIBasePick.Parse(g.where, out bool main, out _, out _)) return null;
        if (g.kind == GoalKind.Store && main && AITestSwitches.ChestSortActive && AIShare.StoreRoledChestsMain(world, player, items, out var picks))
        {
            foreach (var (pm, pit) in picks) { var pl = ChestErrand(world, player, observation, currentKey, g, pm, pit); if (pl != null) return pl; }
            return null;
        }
        var here = observation.pos.xz;
        // 기지 선택 검수 사소 3: a store — no 'any chest' into the sorted main base (AIShare.PrepStoreOk, Candidates' K5 3-7 1 · 4): an outpost
        // whose range overlaps the main base's does not put things into the main base's chests past its roles (off: always true)
        var chests = AIBase.KnownChests().FindAll(m => AIBase.InPickedBase(g.where, m.tile) && (g.kind != GoalKind.Store || AIShare.PrepStoreOk(world, m.tile.x, m.tile.y)));
        chests.Sort((a, b) => math.distance((float2)a.tile, here).CompareTo(math.distance((float2)b.tile, here)));
        foreach (var memory in chests)
            foreach (var it in items)
            {
                if (g.kind == GoalKind.Take && Remembered(memory, it) <= 0) continue;
                var leaf = ChestErrand(world, player, observation, currentKey, g, memory, it);
                if (leaf != null) return leaf;
            }
        return null;
    }
    // 공용생활 (share-design-craft-review R3 2b): the idle work's owed deposit — the chest's store errand with no goal (a goal would
    // raise the goal revision and the stop report's answer would be dropped, 4-0), into the chest the 공용 ledger named (one I know:
    // AIBase.KnownChests — my memory; with basestock.on a base chest is the table's, K5 결함 1a). null: no such chest, no way,
    // nothing carried, or no room seen. 안 쓰는 물건 정리 X7a · X7b (design 5-1 · 5-2): slot — a marked gear piece's very slot (default -1: as before)
    internal static AICandidate IdleStoreRow(World world, Entity player, AIObservation observation, ObjectID item, int want, string where, string currentKey, int slot = -1)
    {
        if (item == ObjectID.None || want <= 0 || !AIPlanCode.TileOf(where, out int cx, out int cy)) return null;
        Ensure(world, player); if (!Readable(world, player)) return null;
        var memory = AIBase.KnownChests().Find(m => m.tile.x == cx && m.tile.y == cy); if (memory == null) return null;
        var carried = Items(world, player, new AIInventoryMenuFrame { source = player }).Find(i => i.value.objectID == item && AIInventory.IsCarried(world, player, i.slot) && (slot == -1 || i.slot == slot));   // 안 쓰는 물건 정리 X7a · X7b: slot ≥ 0 that very slot; -2 none (a gear row whose piece is gone); -1 the first, as before
        if (carried == null) return null;
        int count = math.min(want, AIInventory.Quantity(carried.value)); if (count <= 0) return null;
        var visible = AIInventory.MenuVisibleChest(world, player, memory);
        if (visible != Entity.Null ? AIInventory.ChestRoom(world, visible, carried.value) < count : memory.openedUnix != 0 && memory.free <= 0 && Remembered(memory, item) <= 0) return null;
        var frame = new AIInventoryMenuFrame { source = player, hasChest = true, chestId = memory.id, chestTile = memory.tile, chest = Entity.Null, step = "confirm", mode = "errand_store", slot = carried.slot, before = carried.value, selected = true, count = count };
        frame.sourceRole = SourceRole(world, player, player, carried.slot, false, Entity.Null);
        var leaf = ErrandLeaf(world, player, observation, frame, "errand_store", item, count);
        if (leaf == null || leaf.key == currentKey) return null;
        leaf.desc = "대기 중 맡기기(가방의 남의 몫을 기지 공용 상자로) — " + leaf.desc;
        return leaf;
    }
    // 상자분류정리 K7 (design 5-1): the sort's take — IdleStoreRow's take form, the chest's take errand with no goal (a goal would raise the goal
    // revision, 4-0), out of a base chest I know (AIBase.KnownChests: the table's), no more than it was seen holding and than I may take
    // (ShareTakeCap: others' plan shares stay where they are). null: no such chest, no way, none there, none I may take. 안 쓰는 물건 정리 X7b (5-2):
    // slot · variation · dur — a marked piece's chest slot and the three (default -1: by name, as before)
    internal static AICandidate IdleTakeRow(World world, Entity player, AIObservation observation, ObjectID item, int want, string where, string currentKey, int slot = -1, int variation = -1, int dur = -1)
    {
        if (item == ObjectID.None || want <= 0 || !AIPlanCode.TileOf(where, out int cx, out int cy)) return null;
        Ensure(world, player); if (!Readable(world, player)) return null;
        var memory = AIShare.SortChestAt(cx, cy); if (memory == null) return null;   // the table's chest (KnownChests, through the sort's one place)
        int seen = Remembered(memory, item); if (seen <= 0) return null;
        int count = AIInventory.ShareTakeCap(memory.tile, item, seen, math.min(want, seen)); if (count <= 0) return null;
        var frame = new AIInventoryMenuFrame { source = player, hasChest = true, chestId = memory.id, chestTile = memory.tile, chest = Entity.Null, step = "confirm", mode = "errand_take", errandItem = item, errandMax = seen, count = count, errandSlot = slot, errandVariation = variation, errandDur = dur };
        var leaf = ErrandLeaf(world, player, observation, frame, "errand_take", item, count);
        if (leaf == null || leaf.key == currentKey) return null;
        leaf.desc = "대기 중 정리(제자리 아닌 물건을 용도 상자로 옮기려고 꺼냄) — " + leaf.desc;
        return leaf;
    }
    // 제작쪽 실기결함 5: item — the item of the errand (a store naming no item: one storable item of the bag); None: the goal's item
    private static AICandidate ChestErrand(World world, Entity player, AIObservation observation, string currentKey, AIGoal g, AIBase.ChestMem memory, ObjectID item = ObjectID.None)
    {
        var it = item != ObjectID.None ? item : g.item;
        bool store = g.kind == GoalKind.Store;
        int left = g.count > 0 ? math.max(0, g.count - AIInventory.MovedForGoal(g)) : 0;
        var visible = AIInventory.MenuVisibleChest(world, player, memory);
        bool directNamed = !g.byCode && AIInventory.GoalChestWhere(store ? "store" : "take", out int2 goalTile) != null && math.all(goalTile == memory.tile);
        var frame = new AIInventoryMenuFrame { source = player, hasChest = true, chestId = memory.id, chestTile = memory.tile, chest = Entity.Null };
        AICandidate leaf;
        if (!store)
        {
            int seen = visible != Entity.Null ? AIInventory.ChestCount(world, visible, it, -1) : Remembered(memory, it);
            bool confirmed = visible != Entity.Null || AIBaseStockTake.ConfirmedTable(memory.fromTable, memory.tableFresh, memory.openedUnix);
            int unseen = seen <= 0 ? AIBaseStockTake.UnseenNamedTakeCount(directNamed, confirmed, g.count, AIInventory.MovedForGoal(g)) : -1;
            if (seen <= 0 && unseen < 0) return null;
            int count = unseen >= 0 ? unseen : AIBaseStockTake.ErrandTakeCount(true, g.count, AIInventory.MovedForGoal(g), seen); if (count <= 0) return null;
            count = AIInventory.ShareTakeCap(memory.tile, it, unseen >= 0 ? count : seen, count); if (count <= 0) return null;
            frame.step = "confirm"; frame.mode = "errand_take"; frame.errandItem = it; frame.errandMax = unseen >= 0 ? count : seen; frame.count = count;
            frame.unconfirmedNamed = directNamed && !confirmed;
            leaf = ErrandLeaf(world, player, observation, frame, "errand_take", it, count);
        }
        else
        {
            var carried = Items(world, player, new AIInventoryMenuFrame { source = player }).Find(i => i.value.objectID == it && AIInventory.IsCarried(world, player, i.slot) && (g.slot < 0 || i.slot == g.slot));
            if (carried == null) return null;
            int storeLeft = AIBaseStockTake.ErrandStoreLeft(g.count, AIInventory.MovedForGoal(g)); if (storeLeft == 0) return null;
            int count = AIInventoryRules.MoveCount(AIInventory.Available(world, player, it), AIInventory.Quantity(carried.value), left, g.keep); if (count <= 0) return null;
            bool outOfViewFull = (directNamed ? AIBaseStockTake.ConfirmedTable(memory.fromTable, memory.tableFresh, memory.openedUnix) : memory.openedUnix != 0) && memory.free <= 0 && Remembered(memory, it) <= 0;
            if (visible != Entity.Null ? AIInventory.ChestRoom(world, visible, carried.value) < count : outOfViewFull) return null;
            frame.step = "confirm"; frame.mode = "errand_store"; frame.slot = carried.slot; frame.before = carried.value; frame.selected = true; frame.count = count;
            frame.sourceRole = SourceRole(world, player, player, carried.slot, false, Entity.Null);
            leaf = ErrandLeaf(world, player, observation, frame, "errand_store", it, count);
        }
        if (leaf == null || leaf.key == currentKey || !leaf.progress) return null;
        const string confirm = "실행 확인 — ";
        leaf.desc = DirectHead + (leaf.desc.StartsWith(confirm, StringComparison.Ordinal) ? leaf.desc.Substring(confirm.Length) : leaf.desc);
        return leaf;
    }
    // F1 (검수 2026-11-09, 재실기 #506): the menu holds a way to the current goal — a bag goal (store / take / give / drop /
    // equip / hold ...) whose item is in the bag the menu shows (a take's item comes from a chest; a goal without an item
    // is any bag item).
    private static bool FitsGoal(World world, Entity player)
    {
        var goal = AIGoals.Goal;
        if (goal == null || !AIInventory.OwnsGoal(goal)) return false;
        // 가방상자 실기4 결함 5a (3d t1252-1285: 90 menu decisions): a store / take goal naming a chest (where chest:x,y) with no
        // known way has no way in the menu either (its chest step stops at the no-way fact) — the entry is not kept as the goal's way
        if ((goal.kind == GoalKind.Take || goal.kind == GoalKind.Store) && GoalChestNoWay(world, player, goal.kind == GoalKind.Store ? "store" : "take") != null) return false;
        if (goal.item == ObjectID.None || goal.kind == GoalKind.Take) return true;
        foreach (var item in Items(world, player, new AIInventoryMenuFrame { source = player })) if (item.value.objectID == goal.item) return true;
        return false;
    }
    // Facts for a rejected step completion: the goal's item, where it is now, and how the open menu relates to it.
    public static string GoalRelation(World world, Entity player, AIGoal goal)
    {
        if (goal == null || goal.item == ObjectID.None || !Readable(world, player)) return "";
        var found = Items(world, player, new AIInventoryMenuFrame { source = player }).FindAll(i => i.value.objectID == goal.item);
        var parts = new List<string> { $"{goal.item} {goal.count}개" };
        if (goal.kind == GoalKind.Give)
            parts.Add($"수령자 {goal.where}({(AIInventory.RecipientVisible(world, player, goal.where) ? "보임" : "안 보임")}) 수령 {AIInventory.MovedForGoal(goal)}/{goal.count}");
        if (found.Count == 0) parts.Add("가방·착용 칸에 없음");
        else
        {
            var where = new List<string>();
            for (int i = 0; i < found.Count && i < 4; i++) where.Add($"{found[i].location}('{found[i].category}')");
            parts.Add("위치 " + string.Join(", ", where) + (found.Count > 4 ? $" 외 {found.Count - 4}칸" : ""));
        }
        var frame = S.Current;
        if (frame == null) parts.Add("메뉴 닫힘");
        else
        {
            parts.Add("메뉴 " + PathText());
            if (frame.step == "items" && !frame.fromChest)
                parts.Add(found.Exists(i => i.category == frame.category) ? $"'{frame.category}'에 있음" : $"'{frame.category}'에 없음");
            else if (frame.selected && frame.step != "chests")
                parts.Add(frame.before.objectID == goal.item ? "고른 물품이 목표 품목" : $"고른 물품 {frame.before.objectID}은 목표 품목 아님");
        }
        string operation = Operation(goal.kind.ToString().ToLowerInvariant());
        return "목표 품목과 메뉴: " + string.Join("; ", parts) + $". 남은 실행: 그 물품을 골라 '{operation}'.";
    }
    public static string PromptLine() => Active ? $"가방 선택 메뉴: {PathText()}. 현재 단계 자식만 선택하며 뒤로/전체 취소 가능. {S.notice}" :
        "가방 선택 메뉴: 닫힘. 인벤토리 진입에서 실제 보유 물품의 분류부터 선택. " + S.notice;
    public static string PromptLine(World world, Entity player) { Ensure(world, player); return PromptLine(); }
}
