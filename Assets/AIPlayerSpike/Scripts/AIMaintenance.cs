// Single-item maintenance through the normal game cost helpers and UI requests. No inventory data is written here.
using System;
using System.Collections.Generic;
using Inventory;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;

public sealed class MaintenanceCost
{
    public ObjectID Item;
    public int Needed, Available;
}

public sealed class MaintenanceRequest
{
    public string Mode, Where, Key;
    public string Owner;
    public World World;
    public LifeSelection Selection;
    public Entity Player, Station;
    public int SourceSlot = -1, InputSlot = -1;
    public bool SourceGear;
    public int2 Tile;
    public ContainedObjectsBuffer BeforeItem, BeforeInput;
    public int BeforeAmount, ExpectedAmount, BeforeLevel, ExpectedLevel;
    public long PendingRun;
    public readonly List<MaintenanceCost> Costs = new List<MaintenanceCost>();
    // salvage (2026-11-11): what the game's formula gives for this exact item (shown before the choice, compared after),
    // and whether this request continues an item this character already put into the station (no second put).
    public int ExpectedScrap;
    public bool Resume;
    public readonly List<(ObjectID item, int min, int max)> Parts = new List<(ObjectID, int, int)>();
}

public static partial class AIMaintenance
{
    private sealed class State
    {
        public World World;
        public Entity Player;
        public long NextRun;
        public Pending Pending;   // upgrade / recover (the item put into a forge)
        public Pending Repair;    // a posted repair (no item input): kept apart so a repair is not blocked by a forge pending
        public Pending Salvage;   // a salvage (2026-11-11): the item put into the station's own slot, then the salvage request
        public SalvageEnd SalvageEnded;    // the goal whose one salvage request was posted, and how it came out
        public SalvagePin SalvagePinned;   // the exact item of the salvage goal, fixed when the goal was set
        // 결함 8 (base14g 2026-11-15): every write of the result sentence notes the goal revision it was written under, so
        // the report does not carry one goal's sentence into another's (AIMaintenanceRules.LastResultUse)
        public string LastResultText = "";
        public int LastResultRev = -1;
        // unusedfix-8c (code-review-8c 재검수 하-a3): the ScrapPart the active repair goal is about to spend (its cost), under that goal's revision — tidy
        // keeps it in the bag (RepairKeep); -1 none
        public int RepairScrapNeed = -1, RepairNeedRev = -1;
        public string LastResult { get => LastResultText; set { LastResultText = value; LastResultRev = AIGoals.GoalRevision; } }
    }
    private static readonly Dictionary<AIAgent, State> States = new Dictionary<AIAgent, State>();
    private static State Sync(World world, Entity player)
    {
        var owner = AIAgent.Cur;
        if (!States.TryGetValue(owner, out var s) || !ReferenceEquals(s.World, world) || s.Player != player)
            States[owner] = s = new State { World = world, Player = player };
        return s;
    }
    public static void Reset() { States.Remove(AIAgent.Cur); }
    private static ObjectID Facility(string mode) => mode == "repair" || mode == "salvage" ? ObjectID.SalvageAndRepairStation : ObjectID.UpgradeForge;
    private static string Where(ObjectID id, int2 tile) => $"station:{id}@{tile.x},{tile.y}";
    private static bool ItemMatches(string selector, ObjectID item) => string.IsNullOrEmpty(selector) || selector.Split('#')[0] == item.ToString();
    private static bool SameObject(ContainedObjectsBuffer a, ContainedObjectsBuffer b) => a.objectID == b.objectID && a.auxDataIndex == b.auxDataIndex && a.objectID != ObjectID.None;
    private static bool ActiveSlot(World world, Entity player, int slot, out bool gear)
    {
        gear = AIInventory.GearSlots(world, player).Exists(x => x.slot == slot);
        return gear || AIInventory.IsCarried(world, player, slot);   // 2026-11-08 M4: worn pouch slots too (game repair UI accepts them)
    }
    private static Dictionary<ObjectID, int> Main(World world, Entity player)
    {
        var result = new Dictionary<ObjectID, int>();
        foreach (int slot in AIInventory.CarriedSlots(world, player))   // main + worn pouches: the game pays costs from the player's whole buffer (review L13; chests 미확인)
            if (AIInventory.Read(world, player, slot, out var item) && item.objectID != ObjectID.None)
            { result.TryGetValue(item.objectID, out int n); result[item.objectID] = n + AIInventory.Quantity(item); }
        return result;
    }
    private static string MaterialChanges(World world, Entity player, Pending pending)
    {
        var now = Main(world, player); var facts = new List<string>();
        foreach (var cost in pending.Request.Costs)
        {
            pending.MaterialsBefore.TryGetValue(cost.Item, out int before); now.TryGetValue(cost.Item, out int after);
            facts.Add($"{cost.Item} 가방·파우치 {before}→{after}, 실제 감소 {math.max(0, before - after)}, 요청 비용 {cost.Needed}");
        }
        return string.Join(" / ", facts);
    }
    private static void BeforeMaterials(World world, Entity player, Pending pending)
    {
        pending.MaterialsBefore.Clear();
        var all = Main(world, player);
        foreach (var cost in pending.Request.Costs) { all.TryGetValue(cost.Item, out int amount); pending.MaterialsBefore[cost.Item] = amount; }
    }
    private static bool Station(World world, Entity player, Entity station, ObjectID id, out int2 tile, out int input, out string why)
    {
        tile = default; input = -1; why = "정비 시설 미확인";
        var em = world.EntityManager;
        if (!em.Exists(station) || !em.HasComponent<ObjectDataCD>(station) || em.GetComponentData<ObjectDataCD>(station).objectID != id || !em.HasComponent<LocalTransform>(station)) return false;
        tile = AIBody.TileOf(em.GetComponentData<LocalTransform>(station).Position);
        if (!AIVision.CanSee(AIBody.Pos(world, player), tile)) { why = "선택 정비 시설이 현재 관측 밖"; return false; }
        if (!em.HasComponent<CraftingCD>(station)) { why = "선택 시설의 runtime CraftingCD 없음"; return false; }
        if (id == ObjectID.UpgradeForge)
        {
            // D5 (2026-11-10 가방상자-결함수정): the forge holds nothing. Its UI's one slot is the player's own upgrade slot
            // (UpgradeSlotCD; UpgradeSlotHandler.cs:13-17, UpgradeForgeUI.Upgrade), and the forge is only the crafting entity
            // of Create.Upgrade(player, player, forge, upgradeSlot, …) (CraftingHandler.Upgrade).
            input = AIInventory.UpgradeSlot(world, player);
            if (input < 0) { why = "플레이어 업그레이드 칸(UpgradeSlotCD) 없음"; return false; }
            if (!AIInventory.Read(world, player, input, out _)) { why = "플레이어 업그레이드 칸을 읽을 수 없음"; return false; }
        }
        why = null; return true;
    }
    private static List<(Entity entity, ObjectID id, int2 tile)> Stations(World world, Entity player, string mode)
    {
        var result = new List<(Entity, ObjectID, int2)>(); var em = world.EntityManager; ObjectID wanted = Facility(mode);
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var entities = q.ToEntityArray(Allocator.Temp))
            foreach (var entity in entities)
                if (em.GetComponentData<ObjectDataCD>(entity).objectID == wanted && Station(world, player, entity, wanted, out var tile, out _, out _)) result.Add((entity, wanted, tile));
        return result;
    }
    // The public game helper supplies costs; this method only copies its result and compares main inventory quantities.
#pragma warning disable CS0618 // The approved runtime entry is the game's public PugQuerySystem singleton/lookup API.
    public static bool ReadCosts(World world, Entity player, Entity station, string mode, ContainedObjectsBuffer item, MaintenanceRequest request, out string why)
    {
        if (mode != "repair" && mode != "upgrade") { why = "이 정비 mode에는 새 비용/강화 요청이 없음"; return false; }
        why = "게임 비용 lookup/DB 미확인";
        try
        {
            var query = world.GetExistingSystemManaged<PugQuerySystem>();
            if (query == null || !query.TryGetSingleton<PugDatabase.DatabaseBankCD>(out var database)) return false;
            var levels = query.GetBufferLookup<LevelEntitiesBuffer>(true);
            var durability = query.GetComponentLookup<DurabilityCD>(true);
            var level = query.GetComponentLookup<LevelCD>(true);
            var contained = query.GetBufferLookup<ContainedObjectsBuffer>(true);
            var inventoriesLookup = query.GetBufferLookup<InventoryBuffer>(true);
            Entity primary = PugDatabase.GetPrimaryPrefabEntity(item.objectID, database.databaseBankBlob, item.variation);
            if (primary == Entity.Null) return false;
            using (var inventories = new NativeList<Entity>(Allocator.Temp))
            {
                inventories.Add(player);
                if (mode == "repair")
                {
                    if (!durability.TryGetComponent(primary, out var d) || !InventoryUtility.CanBeRepaired(primary, item, levels, durability, false)) { why = "장비가 일반 수리 대상이 아니거나 이미 최대 내구도"; return false; }
                    request.BeforeAmount = item.amount; request.ExpectedAmount = d.maxDurability;
                    if (item.amount >= d.maxDurability) { why = "이미 최대 내구도"; return false; }
                    using (var costs = InventoryUtility.GetCraftingMaterialInfosForRecipe(database, contained, inventoriesLookup,
                        query.GetComponentLookup<AnvilCD>(true), query.GetComponentLookup<ObjectDataCD>(true), query.GetBufferLookup<SummarizedConditionsBuffer>(true),
                        durability, query.GetComponentLookup<PrioritizedRepairMaterialCD>(true), level,
                        new ObjectWithAmount { objectID = item.objectID, amount = item.amount }, default, inventories, 1, true, false, station, player, Allocator.Temp))
                    { if (!costs.IsCreated) return false; CopyCosts(world, player, request, costs); }
                }
                else
                {
                    if (!InventoryUtility.CanBeUpgraded(levels, query.GetComponentLookup<ObjectCategoryTagsCD>(true), primary) || !level.TryGetComponent(primary, out var l)) { why = "장비의 레벨 업그레이드 규칙 미확인"; return false; }
                    request.BeforeLevel = item.variation > 0 ? item.variation : l.level; request.ExpectedLevel = request.BeforeLevel + 1;
                    if (request.BeforeLevel >= LevelScaling.GetMaxLevel()) { why = "이미 최대 레벨"; return false; }
                    if (!query.TryGetSingleton<UpgradeCostsTableCD>(out var table)) { why = "업그레이드 비용표 미확인"; return false; }
                    using (var costs = InventoryUtility.GetCraftingMaterialInfosForUpgrade(contained, inventoriesLookup, database, table, request.ExpectedLevel, inventories, 1, Allocator.Temp))
                    { if (!costs.IsCreated) return false; CopyCosts(world, player, request, costs); }
                }
            }
            why = null; return true;
        }
        catch (Exception e) { why = "게임 비용 미확인: " + e.GetType().Name; return false; }
    }
    private static void CopyCosts(World world, Entity player, MaintenanceRequest request, NativeList<PugDatabase.MaterialInfoData> data)
    {
        request.Costs.Clear(); var main = Main(world, player); var needs = new Dictionary<ObjectID, int>();
        for (int i = 0; i < data.Length; i++) { needs.TryGetValue(data[i].objectID, out int n); needs[data[i].objectID] = n + data[i].amountNeeded; }
        var ids = new List<ObjectID>(needs.Keys); ids.Sort((a, b) => ((int)a).CompareTo((int)b));
        foreach (var id in ids) { main.TryGetValue(id, out int amount); request.Costs.Add(new MaintenanceCost { Item = id, Needed = needs[id], Available = amount }); }
    }
    private static bool CostsEqual(MaintenanceRequest a, MaintenanceRequest b)
    {
        if (a.Costs.Count != b.Costs.Count || a.ExpectedAmount != b.ExpectedAmount || a.BeforeLevel != b.BeforeLevel || a.ExpectedLevel != b.ExpectedLevel) return false;
        for (int i = 0; i < a.Costs.Count; i++) if (a.Costs[i].Item != b.Costs[i].Item || a.Costs[i].Needed != b.Costs[i].Needed) return false;
        return true;
    }
    // TEST ONLY (/ai maintcost <slot> [repair|upgrade], 치트모드-전투보완 9; behind testcmds.on): what the game says a repair
    // or upgrade of the item in that slot costs (ReadCosts, the same read the maintenance choice uses) at the nearest
    // facility of that mode on the server — in view or not; the facility's where word is given for /ai goal 정비.
    // Reads only: nothing is queued and no pending state is touched.
    public static string TestOnlyCost(World world, Entity player, int slot, string mode, out string log)
    {
        var em = world.EntityManager;
        if (!AIInventory.Read(world, player, slot, out var item) || item.objectID == ObjectID.None) { log = $"slot={slot} mode={mode} result='empty slot'"; return $"{slot}번 칸에 물품 없음"; }
        bool eligible = Eligible(world, player, slot, mode, out _, out bool gear);
        ObjectID wanted = Facility(mode);
        Entity station = Entity.Null; int2 tile = default; float best = float.MaxValue; float3 me = AIBody.Pos(world, player);
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var entities = q.ToEntityArray(Allocator.Temp))
            foreach (var e in entities)
            {
                if (em.GetComponentData<ObjectDataCD>(e).objectID != wanted || em.HasComponent<PlayerGhost>(e)) continue;
                float d = math.distance(em.GetComponentData<LocalTransform>(e).Position.xz, me.xz);
                if (d < best) { best = d; station = e; tile = AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position); }
            }
        if (station == Entity.Null) { log = $"slot={slot} mode={mode} item={item.objectID} result='no {wanted} on the server'"; return $"{slot}번 칸 {AIInventory.Text(item)}: 서버에 {wanted} 없음(비용은 시설이 있어야 읽음)"; }
        string where = Where(wanted, tile);
        bool seen = AIVision.CanSee(me, tile);
        var request = new MaintenanceRequest { Mode = mode, World = world, Player = player, SourceSlot = slot, SourceGear = gear, BeforeItem = item, Station = station, Tile = tile, Where = where };
        if (!ReadCosts(world, player, station, mode, item, request, out string why))
        {
            log = $"slot={slot} mode={mode} item={item.objectID} where='{where}' seen={seen} eligible={eligible} result='{why}'";
            return $"{slot}번 칸 {AIInventory.Text(item)} {mode}: 비용 못 읽음 — {why} (시설 {where}{(seen ? "" : ", 지금 안 보임")})";
        }
        string missing = Missing(request);
        string effect = mode == "repair" ? $"내구 {request.BeforeAmount} -> {request.ExpectedAmount}" : $"레벨 {request.BeforeLevel} -> {request.ExpectedLevel}";
        log = $"slot={slot} mode={mode} item={item.objectID} where='{where}' seen={seen} eligible={eligible} costs=[{CostsText(request)}] missing=[{missing ?? ""}] before={(mode == "repair" ? request.BeforeAmount : request.BeforeLevel)} after={(mode == "repair" ? request.ExpectedAmount : request.ExpectedLevel)}";
        return $"{slot}번 칸 {AIInventory.Text(item)} {mode}: 비용 {CostsText(request)}; {effect}; {(missing == null ? "재료 충분" : missing)}; 시설 where={where}{(seen ? "" : "(지금 안 보임)")}{(eligible ? "" : "; 이 칸·물품은 정비 선택 대상이 아님(착용 중·쌓이는 물품 등)")}";
    }
    private static string Missing(MaintenanceRequest request)
    {
        var missing = new List<string>();
        foreach (var cost in request.Costs) if (cost.Available < cost.Needed) missing.Add($"{cost.Item} {cost.Needed - cost.Available}개 부족(main {cost.Available}/{cost.Needed})");
        return missing.Count == 0 ? null : string.Join(", ", missing);
    }
    // unusedfix-8c (사용자 결정 나): the take row of a repair's ScrapPart shortfall — the known chests (AIBase.KnownChests, the same chests ScrapHad's shared
    // count comes from) seen holding ScrapPart, what it may take of each (ShareTakeCap: another member's share, a reserved one stay), nearest the station,
    // then nearest the member (AIRepairFacts.PlanScrap); the row is the chest take errand with no goal (AIInventoryMenu.IdleTakeRow). null: none to
    // take; still: what stays short after the chests ("" when the bag's shortfall is no ScrapPart). Graves are not looked at.
    private static AICandidate ScrapFetch(World world, Entity player, AIObservation observation, string currentKey, MaintenanceRequest request, int2 station, out string still)
    {
        still = "";
        int shortBy = 0; foreach (var c in request.Costs) if (c.Item == ObjectID.ScrapPart && c.Available < c.Needed) shortBy += c.Needed - c.Available;
        if (shortBy <= 0) return null;
        var chests = new List<AIRepairFacts.ScrapChest>();
        foreach (var m in AIBase.KnownChests())
        {
            int seen = m != null && m.openedUnix > 0 && m.items != null && m.items.TryGetValue(ObjectID.ScrapPart, out int n) ? n : 0;
            if (seen <= 0) continue;
            int may = AIInventory.ShareTakeCap(m.tile, ObjectID.ScrapPart, seen, seen);
            chests.Add(new AIRepairFacts.ScrapChest { Key = $"chest:{m.tile.x},{m.tile.y}", X = m.tile.x, Y = m.tile.y, Seen = seen, May = may });
        }
        if (observation == null) observation = AIObservation.Take(world, player, false);
        int2 me = AIBody.TileOf(observation.pos);
        // unusedfix-8d (⑩ 실기 12-4: "chests give 51" while the table said 40): the chests' remembered counts may include stale or out-of-table ones — capped
        // by what maintain_options says it may use of the shared stock (AIShare.Usable, as ScrapHad)
        int usable = -1; try { usable = Math.Max(0, AIShare.Usable(ObjectID.ScrapPart.ToString()).MineChestNow); } catch { }
        var plan = AIRepairFacts.PlanScrap(chests, shortBy, station.x, station.y, me.x, me.y, usable);
        // 재검수 하-a2: the chests in that order, the first one a row can be made for (a chest of no table, no way, the running take: the next)
        foreach (var c in plan.Order)
        {
            int take = Math.Min(shortBy, Math.Min(c.May, c.Seen));
            var row = AIInventoryMenu.IdleTakeRow(world, player, observation, ObjectID.ScrapPart, take, c.Key, currentKey);
            if (row == null) continue;
            // 재검수 하-a1: the repair's reason only (the idle sort's head IdleTakeRow puts first is left out)
            row.desc = AIRepairFacts.FetchWords(take, c.Key, shortBy) + AIRepairFacts.WithoutIdleHead(row.desc);
            AIPlayerSpikeMod.Log($"MAINT {AIAgent.Cur?.Name}: repair short of ScrapPart {shortBy} in the bag — take {take} from {c.Key} (chests give {plan.Total})");
            return row;
        }
        still = AIRepairFacts.StillShortWords(shortBy, 0);   // 하-a2: nothing could be taken — what stays short is all of it
        return null;
    }
    // 재검수 하-a3 (사용자: 이번에는 좁게, 일반 폐품 지킴은 리팩터링 뒤 자동 수리 일에서): the ScrapPart this member's active repair goal is about to spend —
    // tidy keeps it in the bag while that goal is open (AIBasePlan.Carried adds it: the one 'not tidied' count every tidy path reads). Only the current
    // member, only ScrapPart, only a real maintenance repair goal of the revision the cost was read under; 0 otherwise
    internal static int RepairKeep(string member, string item)
    {
        try
        {
            var me = AIAgent.Cur; if (me == null || member != me.Name || item != ObjectID.ScrapPart.ToString()) return 0;
            if (!States.TryGetValue(me, out var s)) return 0;
            var g = AIGoals.Goal;
            return AIRepairFacts.KeepFor(g != null && g.IsReal && g.kind == GoalKind.Maintenance, g?.mode, s.RepairNeedRev == AIGoals.GoalRevision, s.RepairScrapNeed);
        }
        catch { return 0; }
    }
    private static string CostsText(MaintenanceRequest request) => request.Costs.Count == 0 ? "게임 helper 비용0" : string.Join(", ", request.Costs.ConvertAll(c => $"{c.Item} {c.Needed}(main {c.Available})"));
    private static string Identity(ContainedObjectsBuffer item) => $"{item.objectID}:v{item.variation}:a{item.auxDataIndex}:n{item.amount}:u{item.variationUpdateCount}";
    private static bool Eligible(World world, Entity player, int slot, string mode, out ContainedObjectsBuffer item, out bool gear)
    {
        item = default;
        if (!ActiveSlot(world, player, slot, out gear) || !AIInventory.Read(world, player, slot, out item) || item.objectID == ObjectID.None || AIInventory.Info(item)?.isStackable != false) return false;
        try
        {
            var q = world.GetExistingSystemManaged<PugQuerySystem>();
            if (q == null || !q.TryGetSingleton<PugDatabase.DatabaseBankCD>(out var bank)) return false;
            var primary = PugDatabase.GetPrimaryPrefabEntity(item.objectID, bank.databaseBankBlob, item.variation);
            return mode == "repair" ? InventoryUtility.CanBeRepaired(primary, item, q.GetBufferLookup<LevelEntitiesBuffer>(true), q.GetComponentLookup<DurabilityCD>(true), false)
                : InventoryUtility.CanBeUpgraded(q.GetBufferLookup<LevelEntitiesBuffer>(true), q.GetComponentLookup<ObjectCategoryTagsCD>(true), primary);
        }
        catch { return false; }
    }
#pragma warning restore CS0618
    public static string CheckGoal(World world, Entity player, ObjectID item, int slot, string mode, string where)
    {
        if (!AIMaintenanceRules.Mode(mode)) return "정비 mode는 " + AIMaintenanceRules.Modes + "만 가능";
        var state = Sync(world, player); ObservePending(world, player, state);
        if (mode == "salvage")
        {
            // 분해 (2026-11-11): the item and the exact bag slot, both, and the slot holds that item now — or it is the item
            // this character already put into the station under the same goal words (the salvage is taken up again)
            string name = item == ObjectID.None ? null : item.ToString();
            string form = AIMaintenanceRules.SalvageForm(name, slot); if (form != null) return form;
            var parked = state.Salvage;
            bool parkedNames = parked != null && parked.PutConfirmed && parked.Request.BeforeItem.objectID == item && parked.Request.SourceSlot == slot;
            // 검수(2026-11-15) M3: an item of that name in the slot now is the goal's item (PinSalvage fixes it), checked as a
            // new request — the parked one is then taken back first, not salvaged by this goal
            bool slotHolds = AIInventory.Read(world, player, slot, out var atSlot) && atSlot.objectID == item;
            if (AIMaintenanceRules.SalvageGoalResumes(parkedNames, slotHolds))
            {
                // M2: the parked item is looked at again now (not when its request is already out: L2, the goal takes it over)
                string last = parked.PostedKind == "put" ? LastTool(world, player, -1, parked.Current) : null;
                if (last != null) return $"분해대에 넣어 둔 {AIInventory.Text(parked.Current)}: {last}";
            }
            else { string target = SalvageSlot(world, player, slot, name, slot, out _); if (target != null) return target; }
        }
        else
        if (mode == "recover") return state.Pending?.PutConfirmed == true && (item == ObjectID.None || item == state.Pending.Request.BeforeItem.objectID)
            && (slot < 0 || slot == state.Pending.Request.SourceSlot) && AIMaintenanceRules.WhereMatches(where, state.Pending.Request.Where)
            ? null : "현재 캐릭터가 정상 투입을 확인한 해당 장비/시설의 pending 물품 없음";
        if (mode == "salvage") { }   // its item and slot were checked above (SalvageSlot, or the item already put into the station)
        else if (slot >= 0)
        {
            if (!ActiveSlot(world, player, slot, out _) || !AIInventory.Read(world, player, slot, out var selected) || selected.objectID == ObjectID.None || item != ObjectID.None && selected.objectID != item) return "지정한 현재 장비 슬롯/품목이 일치하지 않음";
        }
        else if (item != ObjectID.None)
        {
            bool found = false; var slots = SourceSlots(world, player);
            foreach (int source in slots) if (AIInventory.Read(world, player, source, out var selected) && selected.objectID == item) { found = true; break; }
            if (!found) return "지정한 장비 품목이 main/활성 장비 슬롯에 없음";
        }
        if (!string.IsNullOrEmpty(where) && where.IndexOf('@') < 0)
        {
            // 가방상자 실기결함 2: the kind alone — taken when exactly one such station is known (the tile is filled at the choice)
            AIMaintenanceRules.ResolveWhere(where, Facility(mode).ToString(), KnownWheres(world, player, mode), out string bareWhy);
            return bareWhy;
        }
        if (!string.IsNullOrEmpty(where))
        {
            string prefix = "station:" + Facility(mode) + "@";
            if (!where.StartsWith(prefix, StringComparison.Ordinal)) return "정비 작업과 지정 시설의 종류가 다름";
            bool known = Stations(world, player, mode).Exists(x => Where(x.id, x.tile) == where);
            foreach (var memory in AIMemory.RememberedStations(AIBody.Pos(world, player))) if (Where(memory.id, memory.tile) == where) known = true;
            if (!known) return "지정 정비 시설은 현재 관측/기존 기억에 없음";
        }
        return null;
    }
    private static List<int> SourceSlots(World world, Entity player)
    {
        var slots = new List<int>();
        foreach (int i in AIInventory.CarriedSlots(world, player)) slots.Add(i);   // main + worn pouch inventories (2026-11-08 M4)
        foreach (var gear in AIInventory.GearSlots(world, player)) if (!slots.Contains(gear.slot)) slots.Add(gear.slot);
        slots.Sort(); return slots;
    }
    public static List<AILife.Entry> LifeEntries(World world, Entity player, AIObservation observation, string currentKey, LifeSelection selection)
    {
        var s = Sync(world, player); ObservePending(world, player, s); var result = new List<AILife.Entry>();
        if (string.IsNullOrEmpty(selection.Mode))
        {
            result.Add(new AILife.Entry { Op = "mode", Id = "repair", Text = "일반 수리 — 장비 하나의 실제 내구도/비용 확인(내구 강화 아님)" });
            result.Add(new AILife.Entry { Op = "mode", Id = "upgrade", Text = "레벨 업그레이드 — 정확 장비 하나를 자기 업그레이드 칸에 넣어 대장간에서 한 단계 올리고 main 가방으로 회수" });
            if (s.Pending?.PutConfirmed == true) result.Add(new AILife.Entry { Op = "mode", Id = "recover", Text = "자기 pending 회수 — 게시 요청 처리 확인 뒤 정확 투입물만 회수" });
            if (s.Pending != null) result.Add(new AILife.Entry { Text = PendingText(s.Pending) });
            if (s.Repair != null) result.Add(new AILife.Entry { Text = PendingText(s.Repair) });
            // 분해: offered only under the upper goal that names the item and the slot (it cannot be undone)
            if (SalvageGoal() != null) result.Add(new AILife.Entry { Op = "mode", Id = "salvage", Text = "분해 — 현재 목표가 item·slot으로 정한 가방 물건 하나를 분해대에 넣어 폐품 조각(ScrapPart)과 재료 일부로 바꿈(되돌릴 수 없음)" });
            if (s.Salvage != null) result.Add(new AILife.Entry { Text = SalvageText(s.Salvage) });
            var back = ReturnCandidate(world, player, observation);
            if (back != null) result.Add(new AILife.Entry { Id = back.key, Text = back.desc, Candidate = back });
            var abandon = AbandonCandidate(world, player, s);
            if (abandon != null) result.Add(new AILife.Entry { Id = abandon.key, Text = abandon.desc, Candidate = abandon });
            return result;
        }
        if (!AIMaintenanceRules.Mode(selection.Mode)) { result.Add(new AILife.Entry { Text = "알 수 없는 정비 mode; " + AIMaintenanceRules.Modes + "만 지원" }); return result; }
        if (selection.Slot < 0)
        {
            if (selection.Mode == "salvage")
            {
                // only the goal's own slot is listed: the action model never picks another thing to destroy
                var g = SalvageGoal();
                if (g == null) result.Add(new AILife.Entry { Text = "분해는 되돌릴 수 없어 현재 목표가 item·slot을 둘 다 정한 물건만 가능; 지금 그런 목표 없음" });
                else if (s.Salvage != null)
                {
                    // 검수(2026-11-15) L3: '이어서 분해' only when the choice would take it (the same rule as SalvageCandidate)
                    string why = EndedFor(s, g)?.Fact ?? ResumeWhy(world, player, s, s.Salvage, g);
                    result.Add(why != null ? new AILife.Entry { Text = SalvageText(s.Salvage) + "; " + why }
                        : new AILife.Entry { Op = "slot", Id = g.slot.ToString(), Text = $"원래 슬롯 {g.slot}: {AIInventory.Text(s.Salvage.Current)} — 이미 분해대 칸에 넣어 둠; 이어서 분해. {SalvageText(s.Salvage)}" });
                }
                else
                {
                    ContainedObjectsBuffer target = default;
                    string why = EndedFor(s, g)?.Fact ?? SalvageSlot(world, player, g.slot, g.item.ToString(), g.slot, out target) ?? PinWhy(s, g, target);
                    result.Add(why != null ? new AILife.Entry { Text = why }
                        : new AILife.Entry { Op = "slot", Id = g.slot.ToString(), Text = $"가방 슬롯 {g.slot}: {AIInventory.Text(target)} — 현재 목표가 정한 분해 대상(되돌릴 수 없음). 시설 선택 후 예상 결과 확인" });
                }
                return result;
            }
            if (selection.Mode == "recover")
            {
                if (s.Pending?.PutConfirmed == true) result.Add(new AILife.Entry { Op = "slot", Id = s.Pending.Request.SourceSlot.ToString(), Text = $"자기 pending: 원래 장비 슬롯 {s.Pending.Request.SourceSlot}, {AIInventory.Text(s.Pending.Current)}. {PendingText(s.Pending)}" });
                else result.Add(new AILife.Entry { Text = "자기 투입을 확인한 pending 없음; 기존 대장간 물품을 채택하지 않음" });
                return result;
            }
            foreach (int slot in SourceSlots(world, player))
                if (Eligible(world, player, slot, selection.Mode, out var item, out bool gear))
                {
                    var resolved = selection.Copy(); resolved.Item = item.objectID.ToString(); resolved.Slot = slot; resolved = AILife.Resolve(resolved);
                    result.Add(new AILife.Entry { Op = "slot", Id = slot.ToString(), Text = $"{(gear ? "활성 착용" : "main 가방")} 슬롯 {slot}: {AIInventory.Text(item)} — {(resolved.MatchesGoal ? "현재 목표의 정확 장비 선택" : "원래 단계 밖의 별도 행동1회; 목표 진척 제외")}. 시설 선택 후 실제 효과/비용 확인" });
                }
            if (result.Count == 0) result.Add(new AILife.Entry { Text = "현재 main/활성 장비 슬롯에서 해당 정비 규칙이 확인된 장비 없음" });
            return result;
        }
        if (string.IsNullOrEmpty(selection.Where))
        {
            if (selection.Mode == "recover")
            {
                if (s.Pending?.PutConfirmed == true) result.Add(new AILife.Entry { Op = "where", Id = s.Pending.Request.Where, Text = s.Pending.Request.Where + " — 자신의 정확 pending 위치; " + PendingText(s.Pending) });
                return result;
            }
            var visible = new HashSet<string>(StringComparer.Ordinal);
            foreach (var station in Stations(world, player, selection.Mode))
            {
                string id = Where(station.id, station.tile); visible.Add(id);
                result.Add(new AILife.Entry { Op = "where", Id = id, Text = $"{id} — 현재 관측, 거리 {math.distance(observation.pos.xz, (float2)station.tile):F1}칸" });
            }
            foreach (var memory in AIMemory.RememberedStations(observation.pos))
            {
                string id = Where(memory.id, memory.tile);
                if (memory.id != Facility(selection.Mode) || visible.Contains(id)) continue;
                result.Add(new AILife.Entry { Op = "where", Id = id, Text = $"{id} — 화면 밖, {AIMemory.Ago(memory.seenUnix)} 마지막 관측; 현재 입력/비용 상태 모름, 가서 확인" });
            }
            if (result.Count == 0) result.Add(new AILife.Entry { Text = "해당 수리대/대장간이 현재 관측 또는 기존 제작대 기억에 없음" });
            return result;
        }
        var candidate = ExactCandidate(world, player, observation, currentKey, selection);
        if (candidate != null) result.Add(new AILife.Entry { Id = candidate.key, Text = candidate.desc, Candidate = candidate });
        else
        {
            string shown = ShownResult(s);   // 결함 8 검수 권고 2: not the sentence of another goal
            result.Add(new AILife.Entry { Text = shown == "" ? "선택 정비 조건 미확인; 현재 장비/시설/재료/자기 pending을 다시 확인" : shown });
            var abandon = selection.Mode == "recover" ? AbandonCandidate(world, player, s) : null;
            if (abandon != null) result.Add(new AILife.Entry { Id = abandon.key, Text = abandon.desc, Candidate = abandon });
        }
        return result;
    }
    // 가방상자 실기결함 2: the station:<ID>@x,y of every known station of the mode's kind (in view, then remembered)
    private static List<string> KnownWheres(World world, Entity player, string mode)
    {
        var list = new List<string>();
        foreach (var x in Stations(world, player, mode)) list.Add(Where(x.id, x.tile));
        foreach (var memory in AIMemory.RememberedStations(AIBody.Pos(world, player))) if (memory.id == Facility(mode)) list.Add(Where(memory.id, memory.tile));
        return list;
    }
    // 검수 1 M1: the where a new maintenance goal keeps (AIGoals.SetGoal) — a kind-only where becomes the one known station
    public static string GoalWhere(World world, Entity player, string mode, string where)
    {
        if (!AIMaintenanceRules.BareStation(where)) return where;
        // 검수 2 n1: a recover goal takes the item back from this player's own upgrade slot (D5) — its where is the pending's
        // forge, never another one that happens to be the only one known now (that blocked the recovery's where check)
        if (mode == "recover")
        {
            var st = Sync(world, player); ObservePending(world, player, st);
            return st.Pending?.PutConfirmed == true && AIMaintenanceRules.WhereMatches(where, st.Pending.Request.Where) ? st.Pending.Request.Where : where;
        }
        try { return AIMaintenanceRules.GoalWhere(where, Facility(mode).ToString(), KnownWheres(world, player, mode)); }
        catch (Exception e) { AIPlayerSpikeMod.LogError("maintenance: goal where failed", e); return where; }
    }
    public static AICandidate ExactCandidate(World world, Entity player, AIObservation observation, string currentKey, LifeSelection selection)
    {
        var s = Sync(world, player); ObservePending(world, player, s);
        if (selection == null || !AIMaintenanceRules.Mode(selection.Mode)) return null;
        if (selection.Mode == "salvage") return SalvageCandidate(world, player, observation, selection, s);
        string salvaging = SalvageInFlight(world, player, s); if (salvaging != null) { s.LastResult = salvaging; return null; }
        if (s.Pending != null)
        {
            if (selection.Mode == "recover" || selection.Mode == "upgrade" && s.Pending.Upgraded && SameOriginalGoal(s.Pending)) return Recovery(world, player, selection, s);
            if (selection.Mode != "repair") { s.LastResult = PendingText(s.Pending) + "; 새 장비 투입은 기존 요청 확인·명시 회수 후 선택(투입 없는 일반 수리는 가능)"; return null; }
            string blocked = RepairBlockedBy(world, player, s); if (blocked != null) { s.LastResult = blocked; return null; }
        }
        if (s.Repair != null && selection.Mode != "recover") { s.LastResult = PendingText(s.Repair) + "; 게시한 수리 요청 처리 확인 전 새 정비 없음"; return null; }
        if (selection.Mode == "recover") return null;
        // 가방상자 실기결함 2: the reasons a direct choice is not made are said (the input's maintenance line had none)
        if (selection.Slot < 0) { s.LastResult = "정비할 장비 칸이 정해지지 않음(생활 목록 '장비 정비'에서 장비를 고르거나 계획에 slot)"; return null; }
        string where = AIMaintenanceRules.ResolveWhere(selection.Where, Facility(selection.Mode).ToString(), KnownWheres(world, player, selection.Mode), out string whereWhy);
        if (where == null) { s.LastResult = whereWhy; return null; }
        if (!Eligible(world, player, selection.Slot, selection.Mode, out var item, out bool gear)) { s.LastResult = "정확한 현재 main/활성 장비 슬롯의 대상/정비 규칙이 없음"; return null; }
        // 가방상자 실기결함 2: the goal's item (fixed when the goal was set, AIGoals.SetGoal) is the slot's item, or no choice
        string changed = AIMaintenanceRules.SlotItemChanged(selection.Item, item.objectID.ToString(), selection.Slot);
        if (changed != null) { s.LastResult = changed; return null; }
        var chosen = selection.Copy(); chosen.Item = item.objectID.ToString(); chosen.Where = where; chosen = AILife.Resolve(chosen);
        if (AILife.RequestSatisfied(chosen)) { s.LastResult = "현재 정비 요청량1의 실제 결과가 이미 확인됨"; return null; }
        if (observation == null) observation = AIObservation.Take(world, player, false);
        var stations = Stations(world, player, chosen.Mode); var at = stations.Find(x => Where(x.id, x.tile) == chosen.Where);
        if (at.entity == Entity.Null)
        {
            foreach (var memory in AIMemory.RememberedStations(observation.pos))
            {
                if (memory.id != Facility(chosen.Mode) || Where(memory.id, memory.tile) != chosen.Where || AIVision.CanSee(observation.pos, memory.tile)) continue;
                var route = AIApproach.FirstCached(world, player, AICraft.StandTilesFor(world, player, memory), out int2 stand, out _);
                if (route == null) return null;
                var move = AIApproach.WalkCandidate(stand, "기억한 정비 시설", false, $"{chosen.Where}로 가서 확인 — {AIMemory.Ago(memory.seenUnix)} 마지막 관측; 현재 입력·비용 상태 모름. 도착 뒤 정비를 다시 선택"); move.life = chosen; return move;
            }
            s.LastResult = "선택 시설의 현재 모습 또는 기존 기억 없음"; return null;
        }
        if (!Station(world, player, at.entity, Facility(chosen.Mode), out var tile, out int input, out string why)) { s.LastResult = why; return null; }
        var request = new MaintenanceRequest { Mode = chosen.Mode, Selection = chosen.Copy(), World = world, Owner = AIAgent.Cur.Id, Player = player, SourceSlot = chosen.Slot, SourceGear = gear, BeforeItem = item, Station = at.entity, Tile = tile, Where = chosen.Where, InputSlot = input };
        if (!ReadCosts(world, player, at.entity, chosen.Mode, item, request, out why)) { s.LastResult = why; return null; }
        if (chosen.Mode == "repair" && chosen.MatchesGoal)   // 하-a3: what the active repair goal spends — tidy keeps it in the bag (RepairKeep)
        { int need = 0; foreach (var c in request.Costs) if (c.Item == ObjectID.ScrapPart) need += c.Needed; s.RepairScrapNeed = need; s.RepairNeedRev = AIGoals.GoalRevision; }
        why = Missing(request);
        if (why != null && chosen.Mode == "repair")
        {
            // unusedfix-8c (사용자 결정 나): the repair's ScrapPart short in the bag — take the shortfall from a shared chest it may use first, then repair
            // (the take is the repair's own way, not a separate goal: no goal on the row; the repair is chosen again once the bag has it)
            var fetch = ScrapFetch(world, player, observation, currentKey, request, tile, out string still);
            if (fetch != null) { fetch.life = AIRepairFacts.FetchLife(chosen, fetch.itemCount); fetch.progress = chosen.MatchesGoal; s.LastResult = $"{chosen.Where} 장비 {AIInventory.Text(item)}: 실제 비용 {CostsText(request)}; {why} — {fetch.desc}"; return fetch; }
            if (still != "") why += "; " + still;
        }
        if (why != null) { s.LastResult = $"{chosen.Where} 장비 {AIInventory.Text(item)}: 실제 비용 {CostsText(request)}; {why}. 상자 꺼내기/준비 또는 request_plan 필요"; return null; }
        if (chosen.Mode == "upgrade")
        {
            if (!AIInventory.Read(world, player, input, out request.BeforeInput) || request.BeforeInput.objectID != ObjectID.None) { s.LastResult = "자기 업그레이드 칸에 이미 물품이 있음; 옮기거나 자기 pending으로 채택하지 않음"; return null; }
            if (AIInventory.Destination(world, player, item, true, out int room) < 0 || room < 1) { s.LastResult = "업그레이드 전 main 가방 회수 공간 없음"; return null; }
            if (!AIInventory.CanRemove(world, player, chosen.Slot)) { s.LastResult = "선택 장비 출발 슬롯 꺼내기 제한"; return null; }
            why = AIInventory.CapacityAfterRemoval(world, player, chosen.Slot); if (why != null) { s.LastResult = why; return null; }
        }
        string stage = chosen.Mode == "repair" ? "max" + request.ExpectedAmount : $"level{request.BeforeLevel}>{request.ExpectedLevel}";
        request.Key = $"maintain:{chosen.Mode}:{player.Index}.{player.Version}:s{chosen.Slot}:{Identity(item)}:{at.entity.Index}.{at.entity.Version}:i{input}:{stage}:one";
        chosen.OfferedCount = 1;
        string effect = chosen.Mode == "repair" ? $"내구도 {request.BeforeAmount}→{request.ExpectedAmount}" : $"레벨 {request.BeforeLevel}→{request.ExpectedLevel}, 자기 업그레이드 칸 투입·대장간 강화 뒤 main 회수까지";
        return new AICandidate { kind = "maintain", key = request.Key, desc = $"장비 정비 {chosen.Mode} — 슬롯 {chosen.Slot} {AIInventory.Text(item)}, {chosen.Where}, {effect}. 실제 비용 {CostsText(request)}. 거리 {math.distance(observation.pos.xz, (float2)tile):F1}칸. 요청1회; 정상 요청 처리와 장비/재료/가방 결과를 구별해 확인", entity = at.entity, tile = tile, itemId = item.objectID, itemVariation = item.variation, itemCount = 1, life = chosen, maintenance = request, progress = chosen.MatchesGoal };
    }
    private static bool SameOriginalGoal(Pending p) => p.Request.Selection?.Goal != null && ReferenceEquals(p.Request.Selection.Goal, AIGoals.Goal) && p.Request.Selection.GoalRevision == AIGoals.GoalRevision;
    private static AICandidate Recovery(World world, Entity player, LifeSelection selection, State s)
    {
        var p = s.Pending;
        if (p == null || !p.PutConfirmed || selection.Slot >= 0 && selection.Slot != p.Request.SourceSlot || !AIMaintenanceRules.WhereMatches(selection.Where, p.Request.Where) || !ItemMatches(selection.Item, p.Request.BeforeItem.objectID)) { s.LastResult = "선택 조건에 맞는 자기 투입 pending 없음"; return null; }
        if (p.Lost != null) { s.LastResult = LostText(p); return null; }
        var chosen = selection.Copy(); chosen.Item = p.Request.BeforeItem.objectID.ToString(); chosen.Slot = p.Request.SourceSlot; chosen.Where = p.Request.Where; chosen.Mode = "recover";
        bool finishes = AIMaintenanceRules.RecoveryCompletesUpgrade(p.Upgraded, SameOriginalGoal(p), p.Request.Selection.GoalRevision, AIGoals.GoalRevision);
        if (finishes) chosen = p.Request.Selection.Copy();
        chosen = AILife.Resolve(chosen); chosen.OfferedCount = 1;
        if (AILife.RequestSatisfied(chosen)) return null;
        // D5: the pending item is in this player's own upgrade slot — taken back where the AI stands, no forge walk
        string why;
        if (AIInventory.UpgradeSlot(world, player) != p.Request.InputSlot) { s.LastResult = "자기 업그레이드 칸 위치가 바뀜"; return null; }
        if (!p.TakeConfirmed && (why = QueueReady(world, player, p, true)) != null) { s.LastResult = why; return null; }
        var request = new MaintenanceRequest { Mode = "recover", Selection = chosen.Copy(), World = world, Owner = AIAgent.Cur.Id, Player = player, SourceSlot = p.Request.SourceSlot, SourceGear = p.Request.SourceGear, BeforeItem = p.Request.BeforeItem, BeforeInput = p.Current, Station = p.Request.Station, Tile = p.Request.Tile, Where = p.Request.Where, InputSlot = p.Request.InputSlot, BeforeLevel = p.Request.BeforeLevel, ExpectedLevel = p.Request.ExpectedLevel, PendingRun = p.Run };
        request.Key = $"maintain:recover:{player.Index}.{player.Version}:p{p.Run}:{Identity(p.Current)}:{request.Station.Index}.{request.Station.Version}:i{request.InputSlot}:level{request.BeforeLevel}>{request.ExpectedLevel}:one";
        return new AICandidate { kind = "maintain", key = request.Key, entity = request.Station, tile = request.Tile, itemId = p.Current.objectID, itemVariation = p.Current.variation, itemCount = 1, life = chosen, maintenance = request, progress = chosen.MatchesGoal,
            desc = $"자기 pending 회수 — 자기 업그레이드 칸 {p.Request.InputSlot}(강화 대장간 {p.Request.Where}), {AIInventory.Text(p.Current)}. {(finishes ? "이미 강화된 정확 물품을 받아 현재 업그레이드 단계 마무리; 강화 재요청 없음" : p.Upgraded ? "확인된 업그레이드 물품 회수; 이전/새 upgrade 목표 진척에는 합산하지 않음" : "강화되지 않은 원본 회수; upgrade 성공 아님")}. {PendingText(p)}" };
    }
    public static string Stale(World world, Entity player, AICandidate candidate) => candidate.maintenance == null ? "정비 요청 payload 없음" : Stale(world, player, candidate.maintenance);
    internal static string Stale(World world, Entity player, MaintenanceRequest request)
    {
        if (request == null || request.Player != player || request.Owner != AIAgent.Cur.Id || !ReferenceEquals(request.World, world)) return "정비 요청 월드/캐릭터/플레이어 신원 변경";
        var s = Sync(world, player); ObservePending(world, player, s);
        if (request.Mode == "abandon") return s.Pending != null && s.Pending.Run == request.PendingRun && s.Pending.Lost != null ? null : "포기할 회수 불가 pending이 바뀜(다시 확인됨/이미 정리됨)";
        if (request.Mode == "salvage_return") return ReturnStale(world, player, request, s);
        if (!AIMaintenanceRules.Mode(request.Mode)) return "정비 mode가 유효하지 않음";
        string common = AILife.ExecuteStale(new AICandidate { life = request.Selection }); if (common != null) return common;
        if (request.Mode == "salvage") return SalvageStale(world, player, request, s);
        string salvaging = SalvageInFlight(world, player, s); if (salvaging != null) return salvaging;
        if (request.Mode == "recover")
        {
            if (s.Pending == null || s.Pending.Run != request.PendingRun || !s.Pending.PutConfirmed) return "정확한 자기 pending이 바뀜";
            if (AIInventory.UpgradeSlot(world, player) != request.InputSlot) return "자기 업그레이드 칸 위치 변경";   // D5: own slot, no forge needed
            return s.Pending.TakeConfirmed ? null : QueueReady(world, player, s.Pending, true);
        }
        if (s.Repair != null) return "기존 자기 수리 요청의 처리가 남아 있음";
        if (request.Mode == "repair") { string blocked = RepairBlockedBy(world, player, s); if (blocked != null) return blocked; }
        else if (s.Pending != null) return "기존 자기 정비 요청/투입물의 처리가 남아 있음";
        if (!ActiveSlot(world, player, request.SourceSlot, out bool gear) || gear != request.SourceGear || !AIInventory.Read(world, player, request.SourceSlot, out var item) || !item.EqualsExact(request.BeforeItem)) return "선택 장비의 슬롯/활성 프리셋/variation/aux/상태가 바뀜";
        if (!Station(world, player, request.Station, Facility(request.Mode), out var t, out int at, out string reason) || math.any(t != request.Tile) || at != request.InputSlot) return reason ?? "선택 정비 시설 위치/입력 변경";
        string gate = AIInventory.Gate(world, player); if (gate != null) return gate;
        var costs = new MaintenanceRequest();
        if (!ReadCosts(world, player, request.Station, request.Mode, item, costs, out reason)) return reason;
        if (!CostsEqual(request, costs)) return "선택 뒤 실제 정비 비용/효과가 바뀜";
        reason = Missing(costs); if (reason != null) return reason;
        if (request.Mode == "upgrade")
        {
            if (!AIInventory.Read(world, player, request.InputSlot, out var input) || !input.EqualsExact(request.BeforeInput) || input.objectID != ObjectID.None) return "자기 업그레이드 칸이 바뀜; 기존 물품을 대체하지 않음";
            if (AIInventory.Destination(world, player, item, true, out int room) < 0 || room < 1) return "main 회수 공간이 사라짐";
            if (!AIInventory.CanRemove(world, player, request.SourceSlot)) return "출발 슬롯 꺼내기 제한";
            return AIInventory.CapacityAfterRemoval(world, player, request.SourceSlot);
        }
        return null;
    }
    public static AISkill Make(AICandidate candidate) => candidate.maintenance?.Mode == "abandon"
        ? (AISkill)new MaintenanceAbandonSkill(candidate.maintenance) { Key = candidate.key }
        : candidate.maintenance?.Mode == "salvage" ? (AISkill)new SalvageSkill(candidate.maintenance) { Key = candidate.key }
        : candidate.maintenance?.Mode == "salvage_return" ? (AISkill)new SalvageReturnSkill(candidate.maintenance) { Key = candidate.key }
        : new MaintenanceSkill(candidate.maintenance) { Key = candidate.key };
    private static string PendingText(Pending p) => $"정비 run{p.Run}, {p.Request.Mode}, {p.Request.Where}, 원래 슬롯 {p.Request.SourceSlot}, 투입 {(p.PutConfirmed ? "양쪽 확인" : "미확인")}, 레벨 변화 {(p.Upgraded ? "확인" : "미확인")}, main 회수 {(p.TakeConfirmed ? "확인" : "미확인")}, 게시 {p.PostedKind}/{(p.Posted ? p.PostedTick.ToString() : "없음")}. {p.Observation}{(p.Lost != null ? " " + LostText(p) : "")}";
    public static string Report(World world, Entity player)
    {
        var s = Sync(world, player); ObservePending(world, player, s);
        // 결함 8: the result sentence of another goal is not carried; under a repair / upgrade goal it is judged again here,
        // so the first report of the goal already says what it lacks (the action judgement may not have run yet)
        var goal = AIGoals.Goal;
        bool runs = goal != null && goal.IsReal, cost = AIMaintenanceRules.CostGoal(runs && goal.kind == GoalKind.Maintenance, goal?.mode);
        int use = AIMaintenanceRules.LastResultUse(s.LastResultRev, AIGoals.GoalRevision, runs, cost, false);
        if (use == AIMaintenanceRules.LastRecheck)
        {
            try { ExactCandidate(world, player, null, "", AILife.ForGoal(goal)); }
            catch (Exception e) { AIPlayerSpikeMod.LogError("maintenance: report recheck failed", e); }
            use = AIMaintenanceRules.LastResultUse(s.LastResultRev, AIGoals.GoalRevision, runs, cost, true);
            // a candidate was found (it writes nothing): the old sentence is dropped, so this goal is judged here once
            if (use == AIMaintenanceRules.LastHide) s.LastResult = "";
        }
        return AIMaintenanceRules.ReportText(s.Pending == null ? null : PendingText(s.Pending), s.Repair == null ? null : PendingText(s.Repair), s.Salvage == null ? null : SalvageText(s.Salvage),
            use == AIMaintenanceRules.LastShow ? s.LastResult : "");
    }
    // 결함 8 검수 권고 1: a record settled under a later goal (the observer, the report's own ObservePending) is the fact of
    // the goal its last request was posted under, not of the goal that runs when it is seen; forGoalNow: the record's goal
    // is the one of now (a salvage request taken over by the same goal set again)
    private static void SettledResult(State s, Pending p, string text, bool forGoalNow = false)
    {
        s.LastResult = text;
        s.LastResultRev = AIMaintenanceRules.RecordResultRev(p.PostedRev, AIGoals.GoalRevision, forGoalNow);
    }
    // 검수 권고 2: the result sentence as the goal of now may see it (the same rule as Report, after its judgement)
    private static string ShownResult(State s)
    {
        var goal = AIGoals.Goal;
        bool runs = goal != null && goal.IsReal, cost = AIMaintenanceRules.CostGoal(runs && goal.kind == GoalKind.Maintenance, goal?.mode);
        return AIMaintenanceRules.LastResultUse(s.LastResultRev, AIGoals.GoalRevision, runs, cost, true) == AIMaintenanceRules.LastShow ? s.LastResult : "";
    }
    // M3 (02-spec §6 blocks a new item input only): a repair puts nothing into a forge. It waits only while the forge
    // pending's own posted request is unprocessed, so two requests are never in flight at once.
    private static string RepairBlockedBy(World world, Entity player, State s)
    {
        var p = s.Pending;
        if (p == null || !p.Posted || QueueReady(world, player, p, false) == null) return null;
        return PendingText(p) + "; 자기 업그레이드/회수 요청 처리 확인 뒤 일반 수리 가능";
    }
    // ------------------------------------------------------------------ M2: a pending that cannot be recovered
    private static string LostText(Pending p)
    {
        string what = $"자기 pending 장비 {AIInventory.Text(p.Current)}(원래 슬롯 {p.Request.SourceSlot}, 투입 {(p.PutConfirmed ? "확인" : "미확인")}, 레벨 변화 {(p.Upgraded ? "확인" : "미확인")})를 {p.Request.Where}에서 돌려받을 수 없음: {p.Lost}(직접 보고 확인)";
        return what + ". " + LostWho(p);
    }
    private static string LostWho(Pending p)
    {
        return "자기 업그레이드 칸은 이 캐릭터의 칸이라 다른 플레이어가 꺼낼 수 없음; 어디로 갔는지는 확인 못 함";
    }
    private static void ObserveLoss(World world, Entity player, Pending p)
    {
        // D5: the item is in the player's own upgrade slot — a missing forge only stops the upgrade, never loses the item
        string lost = null;
        if (p.PutConfirmed && !p.TakeConfirmed && (!p.Posted || QueueReady(world, player, p, false) == null)
            && AIInventory.Read(world, player, p.Request.InputSlot, out var item) && !SameObject(item, p.Request.BeforeItem))
        {
            if (p.PostedKind == "take")
            {
                // Review-3 R2: the own take counts as received only when one more of the exact item was seen on the player
                // after it was posted (still held now, or seen arriving earlier and moved since).
                if (p.TakeArrivedSeen || HeldCount(world, player, p.Current) > p.HeldBeforeTake)
                {
                    bool held = HeldCount(world, player, p.Current) > p.HeldBeforeTake;
                    p.OwnTakeDone = held ? $"자기 회수 요청 처리 확인, 장비 {AIInventory.Text(p.Current)}가 이 캐릭터에게 들어온 것을 봄(지금 지님)"
                        : $"자기 회수 요청 처리 확인, 장비 {AIInventory.Text(p.Current)}가 이 캐릭터에게 들어온 것을 봤고 그 뒤 옮겨짐(옮긴 곳은 이 기록으로 확인하지 않음)";
                    return;
                }
                // Processed, the input no longer holds it, and it never arrived here: someone may have taken it first.
                lost = item.objectID == ObjectID.None ? "자기 회수 요청은 처리됐지만 장비가 이 캐릭터에게 들어온 것을 보지 못함(대장간 입력 칸 빔; 남이 먼저 꺼냈거나, 받은 직후 관측 전에 몸에서 나갔을 수 있음)"
                    : $"자기 회수 요청은 처리됐지만 장비가 이 캐릭터에게 들어온 것을 보지 못함(자기 업그레이드 칸에 다른 물건 {AIInventory.Text(item)})";
            }
            else
            lost = item.objectID == ObjectID.None ? "자기 업그레이드 칸이 비어 있음" : $"자기 업그레이드 칸에 다른 물건({AIInventory.Text(item)})";
        }
        if (lost == null) { p.Lost = null; p.LostPlayers = null; return; }
        if (p.Lost == lost) return;
        p.Lost = lost; p.LostPlayers = null;   // the upgrade slot is this player's own; nobody else takes from it
    }
    // How many of this exact item (kind, level, aux identity) the player holds anywhere in its buffer.
    private static int HeldCount(World world, Entity player, ContainedObjectsBuffer item)
    {
        var em = world.EntityManager; if (item.objectID == ObjectID.None || !em.HasBuffer<ContainedObjectsBuffer>(player)) return 0;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true); int n = 0;
        for (int i = 0; i < buf.Length; i++) if (buf[i].objectID == item.objectID && (item.auxDataIndex != 0 ? buf[i].auxDataIndex == item.auxDataIndex : buf[i].variation == item.variation)) n++;   // review-4 F4: an aux identity does not depend on the level the pending last saw
        return n;
    }
    private static AICandidate AbandonCandidate(World world, Entity player, State s)
    {
        var p = s.Pending; if (p?.Lost == null) return null;
        var request = new MaintenanceRequest { Mode = "abandon", World = world, Owner = AIAgent.Cur.Id, Player = player, PendingRun = p.Run, SourceSlot = p.Request.SourceSlot, BeforeItem = p.Current, Station = p.Request.Station, Tile = p.Request.Tile, Where = p.Request.Where };
        request.Key = $"maintain:abandon:{player.Index}.{player.Version}:p{p.Run}";
        return new AICandidate { kind = "maintain", key = request.Key, maintenance = request, progress = false, itemId = p.Current.objectID, itemVariation = p.Current.variation,
            desc = $"자기 pending 장비 포기 — {LostText(p)}. 고르면 이 장비의 회수 기록만 지움(장비는 돌아오지 않음); 이후 수리·업그레이드를 다시 고를 수 있음. 잃은 상황은 위쪽 판단에 알림" };
    }
    // The action model chose to give the pending up: it is cleared, and the upper LLM is told what happened (it decides
    // whether to say anything to anyone; no instruction is given).
    internal static string Abandon(World world, Entity player, MaintenanceRequest request)
    {
        var s = Sync(world, player); ObservePending(world, player, s);
        string stale = Stale(world, player, request); if (stale != null) return stale;
        var p = s.Pending; string fact = LostText(p);
        s.Pending = null; s.LastResult = "회수 불가 자기 pending 포기(장비 미회수): " + fact;
        AIPlanner.RequestReplan(world, player, $"정비 장비를 잃음 — 행동 판단이 회수를 포기함: {fact}");
        return null;
    }
    public static string StallNote(World world, Entity player) => Report(world, player);
    public static bool GoalDone(World world, Entity player, out string note)
    {
        note = Report(world, player);
        if (AIGoals.Goal.kind != GoalKind.Maintenance) return false;
        var selected = AILife.ForGoal(AIGoals.Goal);
        bool done = AILife.RequestSatisfied(selected);
        if (done) note = "정확 장비 정비 작업1의 실제 결과 확인. " + note;
        // 분해: the request's skill was gone when the change was seen (ObserveSalvage) — the seen change still completes it
        if (!done && States.TryGetValue(AIAgent.Cur, out var st) && EndedFor(st, AIGoals.Goal)?.Stage == 1) { done = true; note = "분해 요청 뒤 실제 결과 확인(스킬이 끝난 뒤 관측). " + note; }
        return done;
    }
    private static bool SameChange(InventoryChangeData a, InventoryChangeData b) => a.inventoryAction == b.inventoryAction && a.inventory1 == b.inventory1 && a.entityOrInventory2 == b.entityOrInventory2 && a.index1 == b.index1 && a.index2 == b.index2;
    private static bool SameCraft(CraftActionData a, CraftActionData b) => a.craftAction == b.craftAction && a.targetInventoryEntity == b.targetInventoryEntity && a.int0 == b.int0 && a.craftingEntity == b.craftingEntity;
    private static string QueueReady(World world, Entity player, Pending p, bool exactInput)
    {
        if (!p.Posted) return exactInput && !ObserveExactInput(world, p) ? "정확한 자기 pending 입력을 현재 확인하지 못함" : null;
        var em = world.EntityManager;
        try
        {
            em.CompleteDependencyBeforeRO<UIActionsCD>();
            if (!em.HasComponent<UIActionsCD>(player)) return "요청 처리 미확인; UIActionsCD 없음, 회수 대기";
            NetworkTick current;
            using (var time = em.CreateEntityQuery(ComponentType.ReadOnly<NetworkTime>()))
            { if (time.CalculateEntityCount() != 1) return "요청 처리 미확인; server tick 없음, 회수 대기"; current = time.GetSingleton<NetworkTime>().ServerTick; }
            var applied = em.GetComponentData<UIActionsCD>(player).lastActionTick;
            bool pending = false, read = false;
            if (p.PostedKind == "craft")
            {
                em.CompleteDependencyBeforeRO<CraftBuffer>();
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<CraftBuffer>()))
                using (var entities = q.ToEntityArray(Allocator.Temp))
                    foreach (var entity in entities) { read = true; foreach (var entry in em.GetBuffer<CraftBuffer>(entity, true)) if (entry.playerEntity == player && SameCraft(entry.craftActionData, p.Craft)) pending = true; }
            }
            else
            {
                em.CompleteDependencyBeforeRO<InventoryChangeBuffer>();
                using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<InventoryChangeBuffer>()))
                using (var entities = q.ToEntityArray(Allocator.Temp))
                    foreach (var entity in entities) { read = true; foreach (var entry in em.GetBuffer<InventoryChangeBuffer>(entity, true)) if (entry.playerEntity == player && SameChange(entry.inventoryChangeData, p.Change)) pending = true; }
            }
            bool input = !exactInput || ObserveExactInput(world, p);
            if (!read) return "요청 처리 미확인; 소비 버퍼를 읽을 수 없음, 회수 대기";
            return AIMaintenanceRules.RecoveryReady(current.IsValid && current.IsNewerThan(p.PostedTick), applied.IsValid && !p.PostedTick.IsNewerThan(applied), pending, input);
        }
        catch (Exception e) { return "요청 처리 미확인; " + e.GetType().Name + ", 회수 대기"; }
    }
    // D5: the pending item sits in the player's own upgrade slot, seen without the forge in view
    private static bool ObserveExactInput(World world, Pending p) => p.PutConfirmed
        && AIInventory.UpgradeSlot(world, p.Request.Player) == p.Request.InputSlot
        && AIInventory.Read(world, p.Request.Player, p.Request.InputSlot, out var current) && current.EqualsExact(p.Current);
    private static void ObservePending(World world, Entity player, State s)
    {
        ObserveSalvage(world, player, s);
        var r = s.Repair;
        if (r != null && r.Posted && QueueReady(world, player, r, false) == null)
        {
            // A repair targets this player's own slot. Once processing is proven, no station inventory is read.
            bool stationVisible = Station(world, player, r.Request.Station, ObjectID.SalvageAndRepairStation, out _, out _, out string stationWhy);
            bool repaired = ConfirmRepair(world, player, r.Request, new PendingHandle(r), out string fact);
            SettledResult(s, r, (repaired ? "게시한 일반 수리의 실제 내구도 변화 확인" : "게시한 일반 수리 요청 소비 확인; target 변화 미확인") + ". " + fact
                + (stationVisible ? "" : ". 시설 현재 관측: " + stationWhy + "; 시설 buffer는 읽지 않음"));
            // The original skill records its own ILifeResult, if still running. Observation never records a second run.
            s.Repair = null;
        }
        var p = s.Pending; if (p == null) return;
        Rebind(world, p, ObjectID.UpgradeForge);
        if (p.Posted && p.PostedKind == "take" && !p.TakeArrivedSeen && HeldCount(world, player, p.Current) > p.HeldBeforeTake) p.TakeArrivedSeen = true;   // review-3 R2
        ObserveUpgrade(world, player, p);
        ObserveLoss(world, player, p);
        // A running recovery of this pending settles its own receipt; otherwise the observed own take ends it here.
        if (p.OwnTakeDone != null && !(AIBody.Current is MaintenanceSkill running && running.Status == SkillStatus.Running && running.PendingRun == p.Run))
        {
            s.Pending = null;
            SettledResult(s, p, p.OwnTakeDone + (p.Upgraded ? $"; 레벨 {p.Request.BeforeLevel}→{p.Current.variation} 변화는 대장간에서 확인됨" : "; 업그레이드 레벨 변화는 확인 못 함") + ". 이 정비 기록을 마침(회수 완료로 기록)");
        }
    }
    // The server unloads a chunk with no player near it and makes a new entity when it loads again
    // (UnloadToSerializeWorldSystem), so the pending's forge is found again by its tile and kind before anything reads it.
    private static bool AtTile(EntityManager em, Entity e, ObjectID id, int2 tile) => e != Entity.Null && em.Exists(e) && em.HasComponent<ObjectDataCD>(e)
        && em.GetComponentData<ObjectDataCD>(e).objectID == id && em.HasComponent<LocalTransform>(e) && math.all(AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position) == tile);
    private static Entity FindAt(World world, ObjectID id, int2 tile)
    {
        var em = world.EntityManager;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var entities = q.ToEntityArray(Allocator.Temp))
            foreach (var e in entities) if (AtTile(em, e, id, tile)) return e;
        return Entity.Null;
    }
    private static void Rebind(World world, Pending p, ObjectID id)
    {
        var em = world.EntityManager; var old = p.Request.Station;
        if (AtTile(em, old, id, p.Request.Tile)) return;
        var found = FindAt(world, id, p.Request.Tile); if (found == Entity.Null) return;
        p.Request.Station = found;   // D5: the item stays in the player's upgrade slot; only the crafting forge is found again
        foreach (var move in new[] { p.PutMove, p.TakeMove }) if (move != null && move.chest == old) move.chest = found;
        p.Observation = $"대장간 엔티티가 다시 만들어짐(청크 재로드로 보임); 같은 자리 {p.Request.Where}의 대장간에 다시 연결";
    }
    private static void ObserveUpgrade(World world, Entity player, Pending p)
    {
        if (AIInventory.UpgradeSlot(world, player) != p.Request.InputSlot)
        { p.Observation = "자기 업그레이드 칸 위치가 바뀜; 마지막 pending 관측만 보존"; return; }
        if (!p.PutConfirmed && p.PutMove != null && p.Posted && p.PostedKind == "put" && QueueReady(world, player, p, false) == null && p.PutMove.ObservedAmount(world, pendingMaintenance: true) == 1)
        { p.ConfirmForgePut(world); p.Observation = "정상 투입의 출발 감소/자기 업그레이드 칸 증가1 확인"; }
        if (!p.PutConfirmed) return;
        if (p.PostedKind == "craft" && AIInventory.Read(world, p.Request.Player, p.Request.InputSlot, out var item) && SameObject(item, p.Request.BeforeItem))
        {
            if (p.Upgraded)
            {
                if (!item.EqualsExact(p.Current)) p.Observation = "이미 확인한 업그레이드 물품의 정확 variation/내구도/상태 stamp가 바뀜; pending 재채택/회수 차단";
            }
            else if (item.variation == p.Request.ExpectedLevel) { p.Current = item; p.Upgraded = true; p.MaterialFact = MaterialChanges(world, player, p) + (p.RepairBeforeLevel ? "; 레벨 변화를 보기 전에 일반 수리를 게시해 그 재료 소비가 위 감소에 섞였을 수 있음" : ""); p.Observation = $"레벨 {p.Request.BeforeLevel}→{item.variation} 변화 확인, 가방 미회수. {p.MaterialFact}"; }
            else if (item.variation == p.Request.BeforeItem.variation) p.Current = item;
            else p.Observation = "예상과 다른 레벨 변화; 임의 재강화/회수 대상 대체 없음";
        }
        if (!p.TakeConfirmed && p.TakeMove != null && p.PostedKind == "take" && QueueReady(world, player, p, false) == null && p.TakeMove.ObservedAmount(world, pendingMaintenance: true) == 1
            && p.ConfirmForgeTake(world, p.TakeMove))
            p.Observation = "자기 pending 출발 감소와 main 가방 정확 snapshot 수령1 확인";
    }
    public static string StaleMove(World world, Entity player, AIInventoryMove move)
    {
        var s = Sync(world, player); var p = s.Pending;
        if (move.maintenance == null || p == null || move.maintenance.PendingRun != p.Run || move.chest != p.Request.Station) return "정비 이동의 자기 pending/시설 binding 불일치";
        if (move.mode == AIInventoryMove.ForgePut)
        {
            if (!Station(world, player, move.chest, ObjectID.UpgradeForge, out var tile, out int input, out string why) || math.any(tile != p.Request.Tile) || input != p.Request.InputSlot) return why ?? "대장간 위치/업그레이드 칸 변경";
            if (!ReferenceEquals(move, p.PutMove) || p.PutConfirmed) return "새 물품 투입을 허용할 pending 상태가 아님";
            if (!ActiveSlot(world, player, move.from, out bool gear) || gear != p.Request.SourceGear) return "투입 장비의 활성 프리셋/슬롯 변경";
            return null;
        }
        if (!p.PutConfirmed || !ReferenceEquals(move, p.TakeMove) || p.TakeConfirmed) return "회수할 정확 자기 pending 상태가 아님";
        if (AIInventory.UpgradeSlot(world, player) != p.Request.InputSlot) return "자기 업그레이드 칸 위치 변경";   // D5: own slot, no forge needed
        return QueueReady(world, player, p, true);
    }
    public static string SlotBarrier(World world, Entity player, AIInventoryMove move)
    {
        var s = Sync(world, player);
        return Barrier(world, player, s.Pending, move) ?? Barrier(world, player, s.Repair, move) ?? SalvageBarrier(world, player, s.Salvage, move);
    }
    private static string Barrier(World world, Entity player, Pending p, AIInventoryMove move)
    {
        if (p == null || !p.Posted) return null;
        if (ReferenceEquals(move, p.PutMove) || ReferenceEquals(move, p.TakeMove)) return null;
        if (QueueReady(world, player, p, false) == null) return null;
        bool source = move.fromEntity == player && move.from == p.Request.SourceSlot || move.toEntity == player && move.to == p.Request.SourceSlot;
        bool forge = p.Request.InputSlot >= 0 && (move.fromEntity == player && move.from == p.Request.InputSlot || move.toEntity == player && move.to == p.Request.InputSlot);   // D5: own upgrade slot
        bool transfer = p.PostedKind != "craft" && (Touches(move, p.Change.inventory1, p.Change.index1) || Touches(move, p.Change.entityOrInventory2, p.Change.index2));
        return source || forge || transfer ? "자기 정비 요청 처리 미확인; 해당 정확 슬롯 교환/이동 대기" : null;
    }
    private static bool Touches(AIInventoryMove move, Entity inventory, int slot) => move.fromEntity == inventory && move.from == slot || move.toEntity == inventory && move.to == slot;
    public static void MovePosted(World world, Entity player, AIInventoryMove move, NetworkTick tick, InventoryChangeData data)
    {
        var s = Sync(world, player); var p = s.Pending;
        if (p == null || move.maintenance == null || move.maintenance.PendingRun != p.Run) return;
        p.RecordPost(tick, data, move.mode == AIInventoryMove.ForgePut ? "put" : "take");
        p.Observation = "정상 이동 요청 게시; 처리/양쪽 이동 미확인";
        if (p.PostedKind == "take") { p.HeldBeforeTake = HeldCount(world, player, p.Current); p.TakeArrivedSeen = false; }
    }
    public static string MoveReceiptReady(World world, Entity player, AIInventoryMove move)
    {
        var s = Sync(world, player); var p = s.Pending;
        if (p == null || move.maintenance?.PendingRun != p.Run) return "정비 이동 pending이 바뀜";
        if (move.mode == AIInventoryMove.ForgeTake && (!move.beforeFrom.EqualsExact(p.Current)
            || !AIInventory.Read(world, move.toEntity, move.to, out var received) || !move.MatchesEquipmentReceipt(received))) return "회수한 main 물품의 정상 이동 variation/상태 전이 미확인";
        return QueueReady(world, player, p, false);
    }
    public static string MoveObservationReady(World world, Entity player, AIInventoryMove move)
    {
        var p = Sync(world, player).Pending;
        if (p == null || move.maintenance?.PendingRun != p.Run) return "정비 이동의 자기 pending 변경";
        if (move.mode == AIInventoryMove.ForgeTake) return AIInventory.UpgradeSlot(world, player) == p.Request.InputSlot ? null : "자기 업그레이드 칸 위치 변경";   // D5: no forge needed to take back
        if (!Station(world, player, move.chest, ObjectID.UpgradeForge, out var tile, out int input, out string why) || math.any(tile != p.Request.Tile) || input != p.Request.InputSlot) return why ?? "정비 시설 위치/업그레이드 칸 변경";
        return math.distance(AIBody.Pos(world, player).xz, (float2)tile) > AICraft.StationRange ? "정비 물품 이동 중 시설 거리 이탈" : null;
    }
    public static void MoveObserved(World world, Entity player, AIInventoryMove move, int confirmed)
    {
        var s = Sync(world, player); var p = s.Pending;
        if (confirmed != 1 || p == null || move.maintenance?.PendingRun != p.Run) return;
        if (move.mode == AIInventoryMove.ForgePut) p.ConfirmForgePut(world);
        else p.ConfirmForgeTake(world, move);
        p.Observation = move.mode == AIInventoryMove.ForgePut ? "양쪽 변화로 자기 투입1 확인" : "양쪽 변화로 자기 pending main 회수1 확인";
    }
    internal static PendingHandle Begin(World world, Entity player, MaintenanceRequest request)
    {
        var s = Sync(world, player);
        if (request.Mode == "recover") return s.Pending == null || s.Pending.Run != request.PendingRun ? null : new PendingHandle(s.Pending);
        if (s.Repair != null || SalvageInFlight(world, player, s) != null) return null;
        if (request.Mode == "repair") { if (RepairBlockedBy(world, player, s) != null) return null; }
        else if (s.Pending != null) return null;
        var p = new Pending { Run = ++s.NextRun, Request = request, Current = request.BeforeItem };
        request.PendingRun = p.Run;
        if (request.Mode == "repair") { s.Repair = p; if (s.Pending != null && !s.Pending.Upgraded) s.Pending.RepairBeforeLevel = true; }
        else s.Pending = p;
        return new PendingHandle(p);
    }
    internal sealed class PendingHandle
    {
        internal readonly Pending Value;
        internal PendingHandle(Pending p) { Value = p; }
    }
    internal static AIInventoryMove Put(World world, Entity player, MaintenanceRequest request, PendingHandle handle)
    {
        var p = handle.Value;
        var move = new AIInventoryMove { mode = AIInventoryMove.ForgePut, key = request.Key + ":put", label = "정확 장비 자기 업그레이드 칸 투입1", fromEntity = player, toEntity = player, from = request.SourceSlot, to = request.InputSlot, count = 1, beforeFrom = request.BeforeItem, beforeTo = request.BeforeInput, chest = request.Station, goal = null, maintenance = request };
        p.PutMove = move; return move;
    }
    internal static AIInventoryMove Take(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why)
    {
        var p = handle.Value; why = QueueReady(world, player, p, true); if (why != null) return null;
        int slot = RecoveryDestination(world, player, request.SourceSlot, p.Current, out int room);
        if (slot < 0 || room < 1 || !AIInventory.Read(world, player, slot, out var before)) { why = "정확 main 가방 회수 공간 없음; 자기 업그레이드 칸에 그대로 둠"; return null; }
        var move = new AIInventoryMove { mode = AIInventoryMove.ForgeTake, key = request.Key + ":take", label = "자기 업그레이드 칸에서 main 가방 회수1", fromEntity = player, toEntity = player, from = request.InputSlot, to = slot, count = 1, beforeFrom = p.Current, beforeTo = before, chest = request.Station, goal = null, maintenance = request };
        p.TakeMove = move; return move;
    }
    private static int RecoveryDestination(World world, Entity player, int source, ContainedObjectsBuffer item, out int room)
    {
        int first = AIInventory.Destination(world, player, item, true, out room);
        bool sourceMain = source >= 0 && AIInventory.IsMain(world, player, source);
        int slot = AIMaintenanceRules.RecoverySlot(source, sourceMain,
            sourceMain && AIInventory.Read(world, player, source, out var original) && original.objectID == ObjectID.None,
            sourceMain && AIInventory.SlotAllows(world, player, source, item) == null, first);
        if (slot != first) room = 1;
        return slot;
    }
    internal static bool Post(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why)
    {
        var p = handle.Value;
        if (!Station(world, player, request.Station, Facility(request.Mode), out var tile, out int input, out why) || math.any(tile != request.Tile) || input != request.InputSlot) { why = why ?? "정비 시설 위치/입력 변경"; return false; }
        if (math.distance(AIBody.Pos(world, player).xz, (float2)request.Tile) > AICraft.StationRange) { why = "정비 요청 직전 시설 거리 이탈"; return false; }
        string gate = AIInventory.Gate(world, player); if (gate != null) { why = gate; return false; }
        if (p.Posted && QueueReady(world, player, p, request.Mode != "repair") != null) { why = "직전 자기 요청 처리 미확인; 새 정비 요청 없음"; return false; }
        var actual = new MaintenanceRequest(); var item = request.BeforeItem;
        if (request.Mode == "upgrade")
        {
            if (!p.PutConfirmed || !ObserveExactInput(world, p)) { why = "자기 투입/정확 forge 입력 미확인"; return false; }
            item = p.Current;
        }
        else if (!ActiveSlot(world, player, request.SourceSlot, out bool gear) || gear != request.SourceGear || !AIInventory.Read(world, player, request.SourceSlot, out item) || !item.EqualsExact(request.BeforeItem))
        { why = "게시 직전 선택 장비 슬롯/프리셋/정확 상태 변경"; return false; }
        if (!ReadCosts(world, player, request.Station, request.Mode, item, actual, out why) || !CostsEqual(request, actual)) { why = why ?? "게시 직전 실제 비용/효과 변경"; return false; }
        why = Missing(actual); if (why != null) return false;
        var data = request.Mode == "repair" ? Create.RepairOrReinforce(player, request.SourceSlot, item.objectID, 1, request.Station, player, false, false)
            : Create.Upgrade(player, player, request.Station, request.InputSlot, item.objectID, 1, false);   // D5: target inventory = the player (its upgrade slot), crafter = the forge
        BeforeMaterials(world, player, p);
        if (!AICraft.QueueCraftAction(world, player, data, out var tick, out why)) return false;
        p.RecordPost(tick, data);
        p.Observation = "정상 정비 요청 게시; 소비/장비 변화 미확인";
        return true;
    }
    internal static string Processed(World world, Entity player, PendingHandle handle, bool input) => QueueReady(world, player, handle.Value, input);
    internal static bool Upgraded(World world, Entity player, PendingHandle handle) { var s = Sync(world, player); ObservePending(world, player, s); return handle.Value.Upgraded; }
    internal static bool Received(PendingHandle handle) => handle.Value.TakeConfirmed;
    internal static bool ReceivedIdentity(PendingHandle handle, out int observedLevel)
    {
        var p = handle.Value; observedLevel = p.ReceivedItem.variation;
        return p.TakeConfirmed && p.TakeMove != null && p.TakeMove.MatchesEquipmentReceipt(p.ReceivedItem) && p.TakeMove.beforeFrom.EqualsExact(p.Current)
            && SameObject(p.ReceivedItem, p.Request.BeforeItem);
    }
    internal static string Changes(World world, Entity player, PendingHandle handle) => handle.Value.MaterialFact ?? MaterialChanges(world, player, handle.Value);
    internal static string LiveTarget(World world, Entity player, MaintenanceRequest request, PendingHandle handle)
    {
        if (!ReferenceEquals(request.World, world) || request.Player != player || request.Owner != AIAgent.Cur.Id) return "정비 실행 중 월드/캐릭터/플레이어 신원 변경";
        var p = handle?.Value;
        bool ownSlotOnly = request.Mode == "recover" || p?.PostedKind == "take";   // D5: taking back from the own upgrade slot needs no forge
        if (!ownSlotOnly)
        {
            if (!Station(world, player, request.Station, Facility(request.Mode), out var tile, out int input, out string why) || math.any(tile != request.Tile) || input != request.InputSlot) return why ?? "정비 시설 위치/입력 변경";
            if (math.distance(AIBody.Pos(world, player).xz, (float2)tile) > AICraft.StationRange) return "정비 관측 중 시설 거리 이탈";
        }
        else if (AIInventory.UpgradeSlot(world, player) != request.InputSlot) return "자기 업그레이드 칸 위치 변경";
        if (request.Mode == "repair")
        {
            if (!ActiveSlot(world, player, request.SourceSlot, out bool gear) || gear != request.SourceGear || !AIInventory.Read(world, player, request.SourceSlot, out var target) || !AIInventory.Identity(target, request.BeforeItem)) return "게시한 수리 대상 슬롯/활성 프리셋/물품 신원 변경";
        }
        else if (p?.PutConfirmed == true && p.PostedKind != "take")
        {
            if (!AIInventory.Read(world, player, request.InputSlot, out var target) || !SameObject(target, request.BeforeItem)) return "자기 pending 물품 신원 변경; 다른 물건으로 대체하지 않음";
            if (p.Upgraded && !target.EqualsExact(p.Current)) return "확인된 업그레이드 물품의 정확 snapshot이 바뀜; 재채택/회수 없음";
            if (target.variation != request.BeforeItem.variation && target.variation != request.ExpectedLevel) return "자기 pending에 예상과 다른 레벨; 재요청/대체 실행 없음";
        }
        return null;
    }
    internal static bool ConfirmRepair(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string fact)
    {
        var p = handle.Value;
        if (!AIInventory.Read(world, player, request.SourceSlot, out var item)) { fact = "수리 대상 슬롯 미관측"; return false; }
        bool same = AIInventory.Identity(item, request.BeforeItem);
        int confirmed = AIMaintenanceRules.RepairConfirmed(same, request.BeforeItem.amount, item.amount, request.ExpectedAmount);
        fact = $"장비 {AIInventory.Text(request.BeforeItem)}→{AIInventory.Text(item)}, 내구도 변화 {(confirmed == 1 ? "확인" : "미확인")}. {MaterialChanges(world, player, p)}";
        return confirmed == 1;
    }
    internal static void Complete(World world, Entity player, PendingHandle handle, string result)
    {
        var s = Sync(world, player); s.LastResult = result;
        if (ReferenceEquals(s.Pending, handle.Value)) s.Pending = null;
        if (ReferenceEquals(s.Repair, handle.Value)) s.Repair = null;
        if (ReferenceEquals(s.Salvage, handle.Value)) s.Salvage = null;
    }
    internal static void Retain(World world, Entity player, PendingHandle handle, string result)
    {
        var s = Sync(world, player); s.LastResult = result; if (handle != null) handle.Value.Observation = result;
    }
    internal static void CleanupIntent(World world, Entity player, PendingHandle handle)
    {
        if (handle == null || !States.TryGetValue(AIAgent.Cur, out var s) || !ReferenceEquals(s.World, world) || s.Player != player) return;
        var p = handle.Value;
        if (p.Posted || p.PutConfirmed) return;
        if (ReferenceEquals(s.Pending, p)) s.Pending = null;
        else if (ReferenceEquals(s.Repair, p)) s.Repair = null;
        else if (ReferenceEquals(s.Salvage, p)) s.Salvage = null;
        else return;
        s.LastResult = "게시/로컬 큐 등록·실제 투입이 없던 정비 intent 정리; 물품/목표 변경 없음";
    }

    // ================================================================== salvage (분해, 2026-11-11)
    // The game's salvage (decomp C:/Dev/_ref/corekeeper-decomp): the station is an inventory of its own
    // (SalvageAndRepairUI: 2×3 slots; SalvageAndRepairStation.Use opens it as the active crafting handler). The player puts
    // items into it and the button posts ONE inventory change, the SalvageAll of Create.cs:510-521 with (station, player,
    // playerPos, start, size) (SalvageAndRepairUI.Salvage → InventoryHandler.SalvageAll :453-460), which the server runs as
    // InventoryUtility.SalvageAll (:1205-1247; InventoryUpdateSystem.cs:964): every salvageable item in that slot range is
    // destroyed, the player gets ScrapPart (sum) and a part of each item's recipe materials (TrySalvageObject :1267-1345).
    // Not the CraftAction family of repair: a normal MoveAmount into the station, then that inventory change.
    // The AI's request is narrower than the button on purpose: the range is the ONE station slot it put its item into
    // (start = that slot, size = 1), so nothing another player left in the station is ever salvaged with it. The station must
    // carry a RandomCD: without it the server destroys the item first and then gives nothing (:1280-1292).
    //
    // 검수 뒤 보강 (2026-11-11): what one run does next is AIMaintenanceRules.SalvageNext (the skill and the observer both);
    // a goal gets ONE salvage request (SalvageEnd: after it is posted the goal never puts or posts again, and it ends as
    // completed only by the seen change, else closed as it is); the exact item is fixed when the goal is set (SalvagePin);
    // the results must fit the bag before anything is posted; the last usable pick / weapon is refused; an item left in
    // the station is offered back to the bag when the current goal is not its salvage.
    internal sealed class SalvageEnd
    {
        public AIGoal Goal;
        public int Stage;      // 0 = the request is posted, result not seen yet; 1 = done (item gone + ScrapPart up); 2 = processed, result not fully confirmed
        public string Fact = "";
        public string Where = "";   // the station of the request (L2: the same goal set again takes the request over)
    }
    internal sealed class SalvagePin
    {
        public AIGoal Goal;
        public bool Known;     // the goal's item was read in the goal's slot when the goal was set
        public ContainedObjectsBuffer Item;
    }
    private static AIGoal SalvageGoal()
    {
        var g = AIGoals.Goal;
        return g != null && g.kind == GoalKind.Maintenance && g.mode == "salvage" && g.item != ObjectID.None && g.slot >= 0 ? g : null;
    }
    private static SalvageEnd EndedFor(State s, AIGoal g) => g != null && s.SalvageEnded != null && ReferenceEquals(s.SalvageEnded.Goal, g) ? s.SalvageEnded : null;
    // AIGoals.SetGoal: the exact item in the goal's slot now is the one this goal salvages (AIMaintenanceRules.SalvagePinned).
    public static void PinSalvage(World world, Entity player, AIGoal g)
    {
        if (g == null || g.mode != "salvage") return;
        var s = Sync(world, player);
        var pin = new SalvagePin { Goal = g };
        pin.Known = g.slot >= 0 && AIInventory.Read(world, player, g.slot, out pin.Item) && pin.Item.objectID != ObjectID.None && pin.Item.objectID == g.item;
        s.SalvagePinned = pin;
        // 검수(2026-11-15) L2: the same goal set again while this character's request for the old one is out and not settled
        // takes that request over — its result completes or closes this goal, and this goal never posts again
        var e = s.SalvageEnded;
        if (e != null && e.Goal != null && !ReferenceEquals(e.Goal, g)
            && AIMaintenanceRules.SalvageTakesOver(e.Stage == 0, e.Goal.item == g.item && e.Goal.slot == g.slot, AIMaintenanceRules.WhereMatches(g.where, e.Where), pin.Known))
            e.Goal = g;
    }
    private static string PinWhy(State s, AIGoal g, ContainedObjectsBuffer item)
    {
        var pin = s.SalvagePinned; bool known = pin != null && g != null && ReferenceEquals(pin.Goal, g) && pin.Known;
        return AIMaintenanceRules.SalvagePinned(known, known && item.EqualsExact(pin.Item));
    }
    // AIGoals.CheckDone: this goal's one salvage request was processed and the result was not fully seen — the goal is
    // closed as it is (not completed), with the fact for the report.
    public static bool SalvageUnconfirmed(World world, Entity player, AIGoal g, out string fact)
    {
        fact = "";
        var s = Sync(world, player); ObservePending(world, player, s);
        var ended = EndedFor(s, g);
        if (ended == null || ended.Stage != 2) return false;
        fact = ended.Fact; return true;
    }
    // 분해대 되찾기 자동 (2026-11-25): the put item is taken back by the code (AutoTake below) unless a salvage goal of that
    // item and slot takes it up; the record's last verdict words (AutoNote) say why it still sits there
    private static string SalvageText(Pending p) => $"분해 run{p.Run}, {p.Request.Where}, 원래 슬롯 {p.Request.SourceSlot}, {AIInventory.Text(p.Current)}, 분해대 칸 {p.Request.InputSlot} 투입 {(p.PutConfirmed ? "양쪽 확인(물건은 분해대 칸에 있음; 같은 item·slot의 salvage 목표로 이어서 분해하지 않으면 분해대 가까이에서 프로그램이 자동으로 가방에 되찾음)" : "미확인")}, 게시 {p.PostedKind}/{(p.Posted ? p.PostedTick.ToString() : "없음")}. {p.Observation}{(string.IsNullOrEmpty(p.AutoNote) ? "" : " " + p.AutoNote)}";
    // A posted salvage step (the put, the salvage or the take back) the server has not shown as processed yet: nothing else is posted meanwhile.
    private static string SalvageInFlight(World world, Entity player, State s)
    {
        var p = s.Salvage;
        if (p == null || !p.Posted || QueueReady(world, player, p, false) == null) return null;
        return SalvageText(p) + "; 게시한 분해 요청 처리 확인 전 새 정비 없음";
    }
    private static string SalvageBarrier(World world, Entity player, Pending p, AIInventoryMove move)
    {
        if (p == null || !p.Posted || QueueReady(world, player, p, false) == null) return null;
        return Touches(move, player, p.Request.SourceSlot) || Touches(move, p.Request.Station, p.Request.InputSlot) || p.TakeMove != null && Touches(move, player, p.TakeMove.to)
            ? "자기 분해 요청 처리 미확인; 해당 정확 슬롯 교환/이동 대기" : null;
    }
    // ------------------------------------------------------------------ 공용생활 6-3 (커밋 11): maintain_options
    // The report's comparison of the five ways for each worn / broken piece (tools, weapons, worn armor — AIGearState.Read),
    // Core/AIGearCompare: the full lines on a gear trigger, a gear state change since this member's last report, or maintain
    // words in the situation (words); else "" (as when nothing is worn). Reads only (the game's repair cost at a
    // remembered repair station, the salvage formulas); nothing is queued. The field with its trailing comma.
    private static readonly Dictionary<string, string> _optSig = new Dictionary<string, string>(StringComparer.Ordinal);
    public static string MaintainOptionsField(World world, Entity player, string trigger, string words, Func<string, string> esc)
    {
        var items = AIGearState.Read(world, player);
        var worn = items.FindAll(g => g.Max > 0 && !AIGearWear.Good(g));
        string me = AIAgent.Cur.Name;
        if (worn.Count == 0) { _optSig[me] = ""; return ""; }
        var place = new Dictionary<int, string>();
        foreach (var s in AIInventory.GearSlots(world, player)) place[s.slot] = s.name == "head" ? "머리 착용" : s.name == "chest" ? "몸 착용" : s.name == "legs" ? "다리 착용" : "착용 " + s.name;
        var cases = new List<GearCase>();
        foreach (var g in worn) cases.Add(new GearCase { Id = g.Id, Place = place.TryGetValue(g.Slot, out string pl) ? pl : "슬롯 " + g.Slot, Amount = g.Amount, Max = g.Max, Armor = g.Role == GearRole.Armor });
        string sig = AIGearCompare.StateSig(cases);
        bool changed = !_optSig.TryGetValue(me, out string was) || was != sig;
        _optSig[me] = sig;
        if (!AIGearCompare.Full(trigger, changed, words)) return "";   // 커밋 11 편차: no one-line form (me.gear names the worn pieces; R0 size)
        var station = RepairStationKnown(world, player, out int2 stTile);
        for (int i = 0; i < cases.Count; i++) { try { FillCase(world, player, worn[i], cases[i], station, stTile); } catch (Exception e) { AIPlayerSpikeMod.LogError("maintenance: options read failed for " + cases[i].Id, e); } }
        var have = ScrapHad(world, player);
        var cands = SalvageOptions(world, player);
        // unusedfix-8d (⑩ 실기 12-6): a station in the bag (none known placed) — said as the repair facts say it, no ⑤ build line (AIRepairFacts.InBagWords)
        if (station == Entity.Null && Main(world, player).ContainsKey(ObjectID.SalvageAndRepairStation)) foreach (var c in cases) c.RepairAt = AIRepairFacts.InBagWords;
        string build = station == Entity.Null && (cases.Count == 0 || cases[0].RepairAt == "") ? BuildStationText(world, player) : "";
        var lines = new List<string>();
        foreach (var c in cases) lines.Add(AIGearCompare.Line(c, have, cands, build));
        string set = AIGearCompare.SetLine(cases, have, cands); if (set != "") lines.Add(set);
        AIPlayerSpikeMod.Log("MAINT " + me + ": maintain_options full (" + (trigger ?? "") + (changed ? ", state changed" : "") + "): " + string.Join(" | ", lines));
        return "\"maintain_options\":[" + string.Join(",", lines.ConvertAll(l => "\"" + esc(l) + "\"")) + "],";
    }
    // unusedfix-8c (sim-repair V1, 사용자 결정 '수리대는 늘 있다고 보고, 가방에 들고 다니는 경우도'): this member's repair context — the ScrapPart it
    // has split as maintain_options says it (ScrapHad: bag · shared it may use · graves; code-review-8c 중-1: maintain repair spends the bag's only),
    // a known standing station (RepairStationKnown, as maintain repair uses), a station item in its bag, the station's recipe (the knowledge graph's)
    // with what it has (bag + shared) — kept 5 s per member. Built only where the repair facts are said (me.gear, gear_alert, the tidy_ask lines;
    // 중-3: not on every gear read). A carried station is no repair station for maintain repair: Run needs a placed one it remembers
    // (RepairStationKnown), so the words say to place it.
    private static readonly Dictionary<string, (float at, RepairCtx ctx, Entity station, int2 tile)> _repairCtx = new Dictionary<string, (float, RepairCtx, Entity, int2)>(StringComparer.Ordinal);
    private static (RepairCtx ctx, Entity station, int2 tile) RepairContext(World world, Entity player)
    {
        string me = AIAgent.Cur?.Id ?? ""; float now = UnityEngine.Time.realtimeSinceStartup;
        if (me != "" && _repairCtx.TryGetValue(me, out var c) && now - c.at < 5f && now >= c.at && (c.station == Entity.Null || world.EntityManager.Exists(c.station))) return (c.ctx, c.station, c.tile);
        var ctx = new RepairCtx(); Entity st = Entity.Null; int2 tile = default;
        try { var h = ScrapHad(world, player); ctx.ScrapBag = h.Bag; ctx.ScrapShared = h.Shared; ctx.ScrapGraves = h.Graves; } catch { }
        try { st = RepairStationKnown(world, player, out tile); if (st != Entity.Null) ctx.StationKey = AIRepairFacts.StationKey(tile.x, tile.y); } catch { }
        var bag = Main(world, player);
        ctx.StationInBag = bag.ContainsKey(ObjectID.SalvageAndRepairStation);
        foreach (var (name, need) in AIGearWords.StationRecipe)
        {
            int have = 0;
            if (Enum.TryParse(name, out ObjectID id)) { bag.TryGetValue(id, out have); try { have += Math.Max(0, AIShare.Usable(name).MineChestNow); } catch { } }
            ctx.Build.Add((name, need, have));
        }
        if (me != "") _repairCtx[me] = (now, ctx, st, tile);
        return (ctx, st, tile);
    }
    // one broken piece's repair facts: the cost as maintain_options counts it (RepairCostOf: the game's at the known station for a bag slot, else
    // the formula at the piece's level — 중-2), the knowledge graph's base cost only when neither reads; "" when none is known. slot: the bag slot
    // (-1 a chest piece); variation: its level
    internal static string RepairWords(World world, Entity player, string itemName, int variation, int amount, int max, int slot)
    {
        if (!Enum.TryParse(itemName, out ObjectID id)) return "";
        var (ctx, st, tile) = RepairContext(world, player);
        var item = new ContainedObjectsBuffer { objectData = new ObjectDataCD { objectID = id, variation = variation, amount = amount } };
        if (slot >= 0 && AIInventory.Read(world, player, slot, out var real) && real.objectID == id) item = real;
        int cost = AIRepairFacts.PickCost(RepairCostOf(world, player, item, slot, max, st, tile, out _), AIGearWords.Repair(itemName));
        return AIRepairFacts.Words(cost, ctx);
    }
    // the broken items of a gear read with their repair facts (me.gear in the report, the gear_broken alert) — the plain read stays without
    // them (the action model's "장비 상태", every judgment loop: 중-3)
    internal static List<GearItem> WithRepair(World world, Entity player, List<GearItem> items)
    {
        if (items == null) return items;
        for (int i = 0; i < items.Count; i++)
        {
            var g = items[i];
            if (g.Max <= 0 || g.Amount > 0) continue;
            try { g.Repair = RepairWords(world, player, g.Id, g.Variation, g.Amount, g.Max, g.Slot); items[i] = g; } catch { }
        }
        return items;
    }
    // a repair station this member remembers (its own memory: only what it saw) and finds on the server at that tile, the nearest
    private static Entity RepairStationKnown(World world, Entity player, out int2 tile)
    {
        tile = default; Entity best = Entity.Null; float bd = float.MaxValue; var me = AIBody.Pos(world, player).xz;
        var known = new HashSet<int2>();
        foreach (var s in AIMemory.AllStations()) if (s.id == ObjectID.SalvageAndRepairStation) known.Add(s.tile);
        if (known.Count == 0) return Entity.Null;
        var em = world.EntityManager;
        using (var q = em.CreateEntityQuery(ComponentType.ReadOnly<ObjectDataCD>(), ComponentType.ReadOnly<LocalTransform>()))
        using (var entities = q.ToEntityArray(Allocator.Temp))
            foreach (var e in entities)
            {
                if (em.GetComponentData<ObjectDataCD>(e).objectID != ObjectID.SalvageAndRepairStation || em.HasComponent<PlayerGhost>(e)) continue;
                var t = AIBody.TileOf(em.GetComponentData<LocalTransform>(e).Position);
                if (!known.Contains(t)) continue;
                float d = math.distance((float2)t, me);
                if (d < bd) { bd = d; best = e; tile = t; }
            }
        return best;
    }
    // one piece's repair ScrapPart as maintain_options counts it: the game's cost at the known station (the bag slot read with the level its
    // variation is and any cost cut — ReadCosts), else the formula at its own level (its variation's prefab: FullRepair(level, repairCostMultiplier),
    // the missing share); -1 when neither can be read. slot < 0 (a chest piece): the formula only
    private static int RepairCostOf(World world, Entity player, ContainedObjectsBuffer item, int slot, int max, Entity station, int2 stTile, out bool byGame)
    {
        byGame = false;
        if (station != Entity.Null && slot >= 0)
        {
            var req = new MaintenanceRequest { Mode = "repair", World = world, Player = player, SourceSlot = slot, BeforeItem = item, Station = station, Tile = stTile };
            if (ReadCosts(world, player, station, "repair", item, req, out _))
            {
                int scrap = 0; foreach (var cost in req.Costs) if (cost.Item == ObjectID.ScrapPart) scrap += cost.Needed;
                byGame = true; return scrap;
            }
        }
        if (Bank(world, out var bank))
        {
            var em = world.EntityManager; Entity varied = PugDatabase.GetPrimaryPrefabEntity(item.objectID, bank.databaseBankBlob, item.variation);
            if (varied != Entity.Null && em.Exists(varied) && em.HasComponent<DurabilityCD>(varied) && em.HasComponent<LevelCD>(varied))
                return AIGearCompare.RepairScrap(AIGearCompare.FullRepair(em.GetComponentData<LevelCD>(varied).level, em.GetComponentData<DurabilityCD>(varied).repairCostMultiplier), item.amount, max);
        }
        return -1;
    }
    private static void FillCase(World world, Entity player, GearItem g, GearCase c, Entity station, int2 stTile)
    {
        if (!AIInventory.Read(world, player, g.Slot, out var item) || item.objectID == ObjectID.None) return;
        // (1) the game's cost at the remembered station, else the formula (knowledge data item-durability) — RepairCostOf, the one count the
        // repair facts use too (unusedfix-8c 중-2: the same number in one report)
        int rc = RepairCostOf(world, player, item, g.Slot, g.Max, station, stTile, out bool byGame);
        if (rc >= 0) { c.RepairScrap = rc; c.RepairByGame = byGame; }
        if (station != Entity.Null) c.RepairAt = "@" + stTile.x + "," + stTile.y;
        // (3) its own salvage
        if (SalvageKind(world, item) == null)
        {
            var sreq = new MaintenanceRequest();
            if (SalvageExpect(world, item, sreq, out _))
            {
                c.SalvageScrap = sreq.ExpectedScrap;
                c.SalvageBack = string.Join(", ", sreq.Parts.ConvertAll(x => x.item + " " + (x.min == x.max ? x.min.ToString() : x.min + "~" + x.max)));
            }
        }
        // (4) a new one: the recipe, per material the bag and what I may use of the shared stock
        c.NewCost = CostText(world, player, item.objectID);
        if (c.NewCost != "" && AICraft.KnownRecipe(world, player, item.objectID, out string at)) c.NewAt = at;
    }
    private static string CostText(World world, Entity player, ObjectID id)
    {
        var mats = AICraft.Materials(world, player, id, 1);
        if (mats.Count == 0) return "";
        var parts = new List<string>();
        foreach (var m in mats)
        {
            int shared = 0;
            try { shared = Math.Max(0, AIShare.Usable(m.id.ToString()).MineChestNow); } catch { }
            parts.Add(m.id + " " + m.need + "(가방 " + m.have + (shared > 0 ? "·공용 " + shared : "") + ")");
        }
        return string.Join(", ", parts);
    }
    private static string BuildStationText(World world, Entity player) => CostText(world, player, ObjectID.SalvageAndRepairStation);
    // the ScrapPart had: the bag, what I may use of the shared base, what my graves hold (lost on a down, not picked up)
    private static ScrapHave ScrapHad(World world, Entity player)
    {
        var h = new ScrapHave();
        Main(world, player).TryGetValue(ObjectID.ScrapPart, out h.Bag);
        try { h.Shared = Math.Max(0, AIShare.Usable(ObjectID.ScrapPart.ToString()).MineChestNow); } catch { }
        try
        {
            foreach (var (loss, _) in AIVitals.TrackedGraves())
                if (!loss.Gone && loss.Items.TryGetValue(ObjectID.ScrapPart.ToString(), out int n) && n > 0) { h.Graves += n; if (h.GraveAt == "") h.GraveAt = "tile:" + loss.GraveX + "," + loss.GraveZ; }
        }
        catch { }
        return h;
    }
    // (2) the bag's salvage candidates as the salvage step would take them (a carried slot, not worn, not the hand, not the chosen
    // pick / weapon, a kind the game salvages), picked one after another (AIGearCompare.Pick, I13 as corrected)
    private static List<SalvageOption> SalvageOptions(World world, Entity player)
    {
        var all = new List<SalvageOption>(); int miners = 0, weapons = 0;
        int held = AIInventory.HeldSlot(world, player);
        bool hasPick = AIInventory.TryChosenHand(world, player, true, out int pick, out _, out _), hasWeapon = AIInventory.TryChosenHand(world, player, false, out int weapon, out _, out _);
        foreach (int i in AIInventory.CarriedSlots(world, player))
        {
            if (!AIInventory.Read(world, player, i, out var x) || x.objectID == ObjectID.None) continue;
            var info = AIInventory.Info(x); if (info == null) continue;
            if (AIShare.SortCarried(world, player, x.objectID)) continue;   // 상자분류정리 K7 review-k7 F2: a sort carry is the base's — never salvaged (버리기 없음; off: never)
            bool mines = AIHandCapabilities.Mines(info.objectType.ToString(), x.objectID.ToString()), wpn = AIHandCapabilities.IsWeapon(info.objectType.ToString());
            bool broken = PlayerController.ItemIsBroken(x.objectData);
            if (!broken) { if (mines) miners++; if (wpn) weapons++; }
            if (AIMaintenanceRules.SalvagePlace(true, AIInventory.IsGear(world, player, i), i == held, hasPick && pick == i || hasWeapon && weapon == i) != null || SalvageKind(world, x) != null) continue;
            var req = new MaintenanceRequest(); if (!SalvageExpect(world, x, req, out _)) continue;
            int max = AIGearState.MaxDurability(x);
            all.Add(new SalvageOption { Id = x.objectID.ToString(), Slot = i, Percent = max > 0 ? AIGearWear.Percent(x.amount, max) : 100, Level = Math.Max(0, x.variation), Scrap = req.ExpectedScrap, Broken = broken, Mines = mines, Weapon = wpn });
        }
        return AIGearCompare.Pick(all, miners, weapons);
    }

    // The goal's item in the goal's slot, in a bag / pouch slot that is neither worn, nor the hand, nor the pick / weapon this
    // character works with (AIInventory.TryChosenHand), not its last usable pick / weapon, of a kind the game salvages.
    private static string SalvageSlot(World world, Entity player, int slot, string goalItem, int goalSlot, out ContainedObjectsBuffer item)
    {
        item = default;
        bool chosen = AIInventory.TryChosenHand(world, player, true, out int pick, out _, out _) && pick == slot || AIInventory.TryChosenHand(world, player, false, out int weapon, out _, out _) && weapon == slot;
        string place = AIMaintenanceRules.SalvagePlace(AIInventory.IsCarried(world, player, slot), AIInventory.IsGear(world, player, slot), slot == AIInventory.HeldSlot(world, player), chosen);
        if (place != null) return place;
        if (!AIInventory.Read(world, player, slot, out item)) return "분해할 가방 칸을 읽을 수 없음";
        if (AIShare.SortCarried(world, player, item.objectID)) return "정리 운반 중인 기지 공용 물건이라 분해하지 않음(곧 용도 상자에 넣음)";   // 상자분류정리 K7 review-k7 F2 (버리기 없음; off: never)
        string target = AIMaintenanceRules.SalvageTarget(goalItem, goalSlot, item.objectID.ToString(), slot); if (target != null) return target;
        string last = LastTool(world, player, slot, item); if (last != null) return last;
        return SalvageKind(world, item);
    }
    // 검수 3절: with or without a hold record, the last not-broken pick (mining tool) or weapon the character carries stays.
    private static string LastTool(World world, Entity player, int slot, ContainedObjectsBuffer item)
    {
        var info = AIInventory.Info(item); if (info == null) return null;
        bool mines = AIHandCapabilities.Mines(info.objectType.ToString(), item.objectID.ToString()), weapon = AIHandCapabilities.IsWeapon(info.objectType.ToString());
        if (!mines && !weapon) return null;
        // 검수(2026-11-15) M6: the count is AIMaintenanceRules.SalvageLastToolSeen; here only what each carried slot holds.
        // slot -1: the item is not in the bag (it sits in the station: the resume and the request, review M2)
        var carried = AIInventory.CarriedSlots(world, player);
        return AIMaintenanceRules.SalvageLastToolSeen(mines, weapon, PlayerController.ItemIsBroken(item.objectData), carried.Count, k =>
        {
            int i = carried[k];
            if (i == slot || !AIInventory.Read(world, player, i, out var other) || other.objectID == ObjectID.None) return (false, false, false, false);
            var o = AIInventory.Info(other); if (o == null) return (false, false, false, false);
            return (true, PlayerController.ItemIsBroken(other.objectData), AIHandCapabilities.Mines(o.objectType.ToString(), other.objectID.ToString()), AIHandCapabilities.IsWeapon(o.objectType.ToString()));
        });
    }
#pragma warning disable CS0618 // The approved runtime entry is the game's public PugQuerySystem singleton API.
    private static bool Bank(World world, out PugDatabase.DatabaseBankCD bank)
    {
        bank = default;
        var q = world.GetExistingSystemManaged<PugQuerySystem>();
        return q != null && q.TryGetSingleton<PugDatabase.DatabaseBankCD>(out bank);
    }
#pragma warning restore CS0618
    private static string SalvageKind(World world, ContainedObjectsBuffer item)
    {
        try
        {
            var info = AIInventory.Info(item); var baseInfo = PugDatabase.GetObjectInfo(item.objectID) ?? info;
            if (info == null || !Bank(world, out var bank)) return "분해 대상의 게임 물품 정보 미확인";
            var em = world.EntityManager;
            // the server judges the prefab without the variation (TrySalvageObject :1273)
            Entity primary = PugDatabase.GetPrimaryPrefabEntity(item.objectID, bank.databaseBankBlob);
            if (primary == Entity.Null || !em.Exists(primary)) return "분해 대상의 게임 prefab 미확인";
            bool levelled = em.HasBuffer<LevelEntitiesBuffer>(primary);
            bool tagged = em.HasComponent<ObjectCategoryTagsCD>(primary) && ObjectCategoryTagsCD.HasTag(em.GetComponentData<ObjectCategoryTagsCD>(primary).tagsBitMask, ObjectCategoryTag.CanBeSalvaged);
            return AIMaintenanceRules.SalvageKind(info.isStackable || baseInfo.isStackable, levelled, tagged, info.rarity == Rarity.Legendary || baseInfo.rarity == Rarity.Legendary);
        }
        catch (Exception e) { return "분해 대상 규칙 미확인: " + e.GetType().Name; }
    }
    // What the game's formulas give for this exact item (GetScrapPartsValue :1249-1263 with the item's variation prefab;
    // the materials from the base ObjectInfo and the base prefab's max durability, TrySalvageObject :1281-1300).
    private static bool SalvageExpect(World world, ContainedObjectsBuffer item, MaintenanceRequest request, out string why)
    {
        why = "분해 예상 결과 미확인"; request.Parts.Clear();
        try
        {
            if (!Bank(world, out var bank)) return false;
            var em = world.EntityManager;
            Entity varied = PugDatabase.GetPrimaryPrefabEntity(item.objectID, bank.databaseBankBlob, item.variation), primary = PugDatabase.GetPrimaryPrefabEntity(item.objectID, bank.databaseBankBlob);
            bool both = varied != Entity.Null && em.Exists(varied) && em.HasComponent<DurabilityCD>(varied) && em.HasComponent<LevelCD>(varied);
            request.ExpectedScrap = AIMaintenanceRules.SalvageScrap(both, both ? em.GetComponentData<LevelCD>(varied).level : 0, both ? em.GetComponentData<DurabilityCD>(varied).repairCostMultiplier : 0f);
            int max = primary != Entity.Null && em.Exists(primary) && em.HasComponent<DurabilityCD>(primary) ? em.GetComponentData<DurabilityCD>(primary).maxDurability : 0;
            var info = PugDatabase.GetObjectInfo(item.objectID) ?? AIInventory.Info(item);
            if (info?.requiredObjectsToCraft != null)
                foreach (var part in info.requiredObjectsToCraft)
                {
                    if (part == null || part.objectID == ObjectID.None) continue;
                    AIMaintenanceRules.SalvageMaterial(part.amount, item.amount, max, info.salvageMultiplier, out int lo, out int hi);
                    if (hi > 0) request.Parts.Add((part.objectID, lo, hi));
                }
            why = null; return true;
        }
        catch (Exception e) { why = "분해 예상 결과 미확인: " + e.GetType().Name; return false; }
    }
    private static string ExpectText(MaintenanceRequest request)
    {
        string parts = request.Parts.Count == 0 ? "" : ", 재료 일부 " + string.Join(", ", request.Parts.ConvertAll(x => $"{x.item} {(x.min == x.max ? x.min.ToString() : x.min + "~" + x.max)}"));
        return $"ScrapPart {request.ExpectedScrap}{parts}(게임 식으로 계산한 예상)";
    }
    // 검수 고칠 것 1: do the results fit the main bag? Seen before the put and again before the salvage request
    // (AIMaintenanceRules.SalvageRoom). itemInBag: the item still sits in its bag slot, which the put will empty.
    // A stack "has room" when the most that can come still fits under the game's 9999 (CreateObject :411-412).
    // 검수(2026-11-15) M5: the count is AIMaintenanceRules.SalvageRoomSeen; here only what each main slot holds (a slot that
    // cannot be read counts as nothing: neither empty nor a stack).
    private static string SalvageRoomWhy(World world, Entity player, MaintenanceRequest request, bool itemInBag)
    {
        int start = AIInventory.MainStart(world, player), end = AIInventory.MainEnd(world, player);
        var parts = request.Parts;
        return AIMaintenanceRules.SalvageRoomSeen(Math.Max(0, end - start), k =>
        {
            if (!AIInventory.Read(world, player, start + k, out var x)) return (-1, 0, false);
            return x.objectID == ObjectID.None ? (0, 0, false) : ((int)x.objectID, x.amount, AIInventory.Info(x)?.isStackable == true);
        }, itemInBag && AIInventory.IsMain(world, player, request.SourceSlot), (int)ObjectID.ScrapPart, request.ExpectedScrap, parts.Count, j => ((int)parts[j].item, parts[j].max));
    }
    // The station's own slots (inventory 0, the range the game's button sends) and the RandomCD the server needs.
    private static bool SalvageInventory(World world, Entity station, out int start, out int size, out string why)
    {
        start = 0; size = 0; var em = world.EntityManager;
        if (!em.Exists(station) || !em.HasBuffer<InventoryBuffer>(station) || !em.HasBuffer<ContainedObjectsBuffer>(station)) { why = "분해대의 보관 칸(InventoryBuffer)을 읽을 수 없음"; return false; }
        var inventories = em.GetBuffer<InventoryBuffer>(station, true);
        if (inventories.Length == 0 || inventories[0].size <= 0) { why = "분해대 보관 칸 설정 없음"; return false; }
        start = inventories[0].startIndex; size = inventories[0].size;
        if (start < 0 || start + size > em.GetBuffer<ContainedObjectsBuffer>(station, true).Length) { why = "분해대 보관 칸 범위가 실제 칸 수와 다름"; return false; }
        if (inventories[0].cantAddObjectsToInventory) { why = "분해대 보관 칸 넣기 제한"; return false; }
        if (!em.HasComponent<RandomCD>(station)) { why = "분해대에 RandomCD 없음(게임이 물건만 없애고 결과를 주지 않는 경우라 요청하지 않음)"; return false; }
        why = null; return true;
    }
    // 검수(2026-11-15) M2·L3: whether the current goal salvages the item already put into the station, by one rule
    // (AIMaintenanceRules.SalvageResumeWhy) for the choice, the life list, the revalidation and the take-back offer; the
    // last usable pick / weapon is looked at again now (the bag without the put item).
    private static string ResumeWhy(World world, Entity player, State s, Pending p, AIGoal g)
    {
        if (g == null || p == null) return "분해 목표 또는 분해대 투입 기록 없음";
        var pin = s.SalvagePinned; bool pinned = pin != null && ReferenceEquals(pin.Goal, g) && pin.Known;
        return AIMaintenanceRules.SalvageResumeWhy(new AIMaintenanceRules.SalvageResumeFacts
        {
            Closed = EndedFor(s, g) != null,
            PutSeenIdle = p.PutConfirmed && p.PostedKind == "put",
            NamesPutItemAndSlot = g.slot == p.Request.SourceSlot && g.item == p.Request.BeforeItem.objectID,
            PinKnown = pinned, PinIsThePutItem = pinned && pin.Item.EqualsExact(p.Request.BeforeItem),
            LastTool = LastTool(world, player, -1, p.Current),
        });
    }
    private static bool ResumesIt(World world, Entity player, State s, Pending p, AIGoal g) => g != null && p != null && ResumeWhy(world, player, s, p, g) == null;
    private static AICandidate SalvageCandidate(World world, Entity player, AIObservation observation, LifeSelection selection, State s)
    {
        var g = SalvageGoal();
        if (g == null) { s.LastResult = "분해는 되돌릴 수 없어 현재 목표가 item·slot을 둘 다 정한 물건만 실행(행동 판단기의 별도 선택으로는 하지 않음)"; return null; }
        // one salvage request per goal: after it was posted this goal never puts or posts again
        var ended = EndedFor(s, g);
        if (ended != null) { s.LastResult = ended.Fact + " 이 목표로는 다시 넣거나 분해하지 않음"; return null; }
        if (s.Repair != null) { s.LastResult = PendingText(s.Repair) + "; 게시한 수리 요청 처리 확인 전 분해 없음"; return null; }
        if (s.Pending != null && s.Pending.Posted && QueueReady(world, player, s.Pending, false) != null) { s.LastResult = PendingText(s.Pending) + "; 자기 업그레이드/회수 요청 처리 확인 뒤 분해 가능"; return null; }
        var p = s.Salvage;
        if (p != null && (!p.PutConfirmed || p.PostedKind != "put")) { s.LastResult = SalvageText(p) + "; 게시한 분해대 요청의 처리·결과 확인 대기"; return null; }
        bool resume = p != null;
        if (selection.Slot < 0) { s.LastResult = "분해할 가방 칸이 정해지지 않음"; return null; }
        ContainedObjectsBuffer item; string where;
        if (resume)
        {
            string resumeWhy = selection.Slot != p.Request.SourceSlot || !AIMaintenanceRules.WhereMatches(selection.Where, p.Request.Where) ? AIMaintenanceRules.ResumeNotThisGoal : ResumeWhy(world, player, s, p, g);
            if (resumeWhy != null) { s.LastResult = SalvageText(p) + "; " + resumeWhy; return null; }
            item = p.Current; where = p.Request.Where;
        }
        else
        {
            where = AIMaintenanceRules.ResolveWhere(selection.Where, Facility("salvage").ToString(), KnownWheres(world, player, "salvage"), out string whereWhy);
            if (where == null) { s.LastResult = whereWhy; return null; }
            string target = SalvageSlot(world, player, selection.Slot, g.item.ToString(), g.slot, out item) ?? PinWhy(s, g, item);
            if (target != null) { s.LastResult = target; return null; }
        }
        var chosen = selection.Copy(); chosen.Item = item.objectID.ToString(); chosen.Where = where; chosen = AILife.Resolve(chosen);
        if (!chosen.MatchesGoal) { s.LastResult = "고른 분해 선택이 현재 목표의 item·slot·where와 다름; 분해하지 않음"; return null; }
        if (AILife.RequestSatisfied(chosen)) { s.LastResult = "현재 분해 요청1의 실제 결과가 이미 확인됨"; return null; }
        if (observation == null) observation = AIObservation.Take(world, player, false);
        var at = Stations(world, player, "salvage").Find(x => Where(x.id, x.tile) == chosen.Where);
        if (at.entity == Entity.Null)
        {
            foreach (var memory in AIMemory.RememberedStations(observation.pos))
            {
                if (memory.id != ObjectID.SalvageAndRepairStation || Where(memory.id, memory.tile) != chosen.Where || AIVision.CanSee(observation.pos, memory.tile)) continue;
                var route = AIApproach.FirstCached(world, player, AICraft.StandTilesFor(world, player, memory), out int2 stand, out _);
                if (route == null) return null;
                var move = AIApproach.WalkCandidate(stand, "기억한 정비 시설", false, $"{chosen.Where}로 가서 확인 — {AIMemory.Ago(memory.seenUnix)} 마지막 관측; 현재 보관 칸 상태 모름. 도착 뒤 분해를 다시 선택"); move.life = chosen; return move;
            }
            s.LastResult = "선택 시설의 현재 모습 또는 기존 기억 없음"; return null;
        }
        if (!Station(world, player, at.entity, ObjectID.SalvageAndRepairStation, out var tile, out _, out string why)) { s.LastResult = why; return null; }
        if (!SalvageInventory(world, at.entity, out int start, out int size, out why)) { s.LastResult = why; return null; }
        int input; ContainedObjectsBuffer beforeInput = default;
        if (resume)
        {
            input = p.Request.InputSlot;
            if (p.Request.Station != at.entity || !AIInventory.Read(world, at.entity, input, out var inside) || !inside.EqualsExact(p.Current)) { s.LastResult = SalvageText(p) + "; 분해대 그 칸의 물건을 넣은 그대로 확인하지 못함"; return null; }
        }
        else
        {
            Entity stationEntity = at.entity;
            input = AIMaintenanceRules.SalvageInputSlot(start, size, i => AIInventory.Read(world, stationEntity, i, out var x) && x.objectID == ObjectID.None);
            if (input < 0) { s.LastResult = $"{chosen.Where} 분해대 보관 칸 {size}개가 모두 차 있음; 넣을 빈칸 없음"; return null; }
            if (!AIInventory.Read(world, at.entity, input, out beforeInput)) { s.LastResult = "분해대 빈칸을 읽을 수 없음"; return null; }
            if (!AIInventory.CanRemove(world, player, chosen.Slot)) { s.LastResult = "분해 대상 출발 슬롯 꺼내기 제한"; return null; }
            why = AIInventory.SlotAllows(world, at.entity, input, item); if (why != null) { s.LastResult = "분해대 칸: " + why; return null; }
        }
        var request = new MaintenanceRequest { Mode = "salvage", Selection = chosen.Copy(), World = world, Owner = AIAgent.Cur.Id, Player = player, SourceSlot = chosen.Slot, SourceGear = false, BeforeItem = resume ? p.Request.BeforeItem : item, BeforeInput = beforeInput, Station = at.entity, Tile = tile, Where = chosen.Where, InputSlot = input, Resume = resume, PendingRun = resume ? p.Run : 0 };
        if (!SalvageExpect(world, item, request, out why)) { s.LastResult = why; return null; }
        // the results must fit the bag before anything is posted (they are dropped at the feet otherwise)
        why = SalvageRoomWhy(world, player, request, !resume); if (why != null) { s.LastResult = $"{chosen.Where} {AIInventory.Text(item)}: {why}"; return null; }
        request.Key = $"maintain:salvage:{player.Index}.{player.Version}:s{chosen.Slot}:{Identity(item)}:{at.entity.Index}.{at.entity.Version}:i{input}:{(resume ? "resume" + p.Run : "new")}:one";
        chosen.OfferedCount = 1;
        return new AICandidate { kind = "maintain", key = request.Key, entity = at.entity, tile = tile, itemId = item.objectID, itemVariation = item.variation, itemCount = 1, life = chosen, maintenance = request, progress = chosen.MatchesGoal,
            desc = $"물건 분해 salvage — 슬롯 {chosen.Slot} {AIInventory.Text(item)}, {chosen.Where}{(resume ? $"(이미 분해대 칸 {input}에 넣어 둠; 이어서 분해)" : "")}. 되돌릴 수 없음: 이 물건이 사라지고 {ExpectText(request)}을(를) 가방으로 받음. 거리 {math.distance(observation.pos.xz, (float2)tile):F1}칸. {(resume ? "" : "분해대 빈칸에 넣기1회 뒤 ")}그 칸만 분해 요청1회; 요청 처리와 물건 사라짐·가방의 폐품 조각 증가를 구별해 확인" };
    }
    // The goal still names this item and slot, and it is the goal this request was chosen for.
    private static bool GoalNames(MaintenanceRequest request)
    {
        var g = SalvageGoal();
        return g != null && g.item == request.BeforeItem.objectID && g.slot == request.SourceSlot && ReferenceEquals(request.Selection?.Goal, g);
    }
    // The checks of a new (not yet put) salvage: the goal still names this item and slot, the slot still holds the exact
    // item fixed when the goal was set, the results fit the bag, the chosen station slot is still empty and takes it.
    private static string SalvagePutReady(World world, Entity player, MaintenanceRequest request, State s)
    {
        if (!GoalNames(request)) return "분해 목표(item·slot)가 바뀜; 분해하지 않음";
        var g = SalvageGoal();
        string target = SalvageSlot(world, player, request.SourceSlot, g.item.ToString(), g.slot, out var item) ?? PinWhy(s, g, item); if (target != null) return target;
        if (!item.EqualsExact(request.BeforeItem)) return "선택 뒤 분해 대상의 variation/aux/상태가 바뀜";
        string room = SalvageRoomWhy(world, player, request, true); if (room != null) return room;
        if (!AIInventory.Read(world, request.Station, request.InputSlot, out var input) || !input.EqualsExact(request.BeforeInput) || input.objectID != ObjectID.None) return "고른 분해대 빈칸이 더는 비어 있지 않음";
        if (!AIInventory.CanRemove(world, player, request.SourceSlot)) return "분해 대상 출발 슬롯 꺼내기 제한";
        return AIInventory.SlotAllows(world, request.Station, request.InputSlot, item);
    }
    private static string SalvageStale(World world, Entity player, MaintenanceRequest request, State s)
    {
        if (!GoalNames(request)) return "분해 목표(item·slot)가 바뀜; 분해하지 않음";
        var ended = EndedFor(s, SalvageGoal()); if (ended != null) return ended.Fact + " 이 목표로는 다시 넣거나 분해하지 않음";
        if (s.Repair != null) return "기존 자기 수리 요청의 처리가 남아 있음";
        if (s.Pending != null && s.Pending.Posted && QueueReady(world, player, s.Pending, false) != null) return "기존 자기 업그레이드/회수 요청의 처리가 남아 있음";
        if (!Station(world, player, request.Station, ObjectID.SalvageAndRepairStation, out var t, out _, out string reason) || math.any(t != request.Tile)) return reason ?? "선택 분해대 위치 변경";
        if (!SalvageInventory(world, request.Station, out _, out _, out reason)) return reason;
        string gate = AIInventory.Gate(world, player); if (gate != null) return gate;
        var p = s.Salvage;
        if (request.Resume)
        {
            if (p == null || p.Run != request.PendingRun || !p.PutConfirmed || p.PostedKind != "put") return "이어서 분해할 자기 투입 기록이 바뀜";
            if (QueueReady(world, player, p, false) != null) return "직전 자기 분해 요청 처리 미확인";
            if (!AIInventory.Read(world, request.Station, request.InputSlot, out var inside) || !inside.EqualsExact(p.Current)) return "분해대에 넣어 둔 물건이 그 칸에서 바뀜; 분해하지 않음";
            return ResumeWhy(world, player, s, p, SalvageGoal()) ?? SalvageRoomWhy(world, player, request, false);
        }
        if (p != null) return "기존 자기 분해 요청/투입물의 처리가 남아 있음";
        return SalvagePutReady(world, player, request, s);
    }
    internal static PendingHandle BeginSalvage(World world, Entity player, MaintenanceRequest request)
    {
        var s = Sync(world, player);
        if (EndedFor(s, request.Selection?.Goal as AIGoal) != null) return null;
        if (request.Resume) return s.Salvage != null && s.Salvage.Run == request.PendingRun && s.Salvage.PutConfirmed && s.Salvage.PostedKind == "put" ? new PendingHandle(s.Salvage) : null;
        if (s.Salvage != null || s.Repair != null || s.Pending != null && s.Pending.Posted && QueueReady(world, player, s.Pending, false) != null) return null;
        var p = new Pending { Run = ++s.NextRun, Request = request, Current = request.BeforeItem };
        request.PendingRun = p.Run; s.Salvage = p;
        return new PendingHandle(p);
    }
    internal static string SalvageLive(World world, Entity player, MaintenanceRequest request)
    {
        if (!ReferenceEquals(request.World, world) || request.Player != player || request.Owner != AIAgent.Cur.Id) return "분해 실행 중 월드/캐릭터/플레이어 신원 변경";
        if (!Station(world, player, request.Station, ObjectID.SalvageAndRepairStation, out var tile, out _, out string why) || math.any(tile != request.Tile)) return why ?? "분해대 위치 변경";
        return math.distance(AIBody.Pos(world, player).xz, (float2)tile) > AICraft.StationRange ? "분해 중 시설 거리 이탈" : null;
    }
    // What this run does next (AIMaintenanceRules.SalvageNext) from what is seen now; why = the words of a wait or a refusal.
    internal static string SalvageStep(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why)
    {
        var p = handle.Value; var s = Sync(world, player); why = null;
        ObserveSalvagePut(world, player, p);
        string waiting = p.Posted ? QueueReady(world, player, p, false) : null;
        var f = new AIMaintenanceRules.SalvageFacts
        {
            Closed = EndedFor(s, request.Selection?.Goal as AIGoal) != null,
            GoalNames = GoalNames(request),
            PutPosted = p.Posted || p.PutConfirmed,
            PutProcessed = p.PostedKind != "put" || waiting == null,
            PutSeen = p.PutConfirmed,
            ExactInStation = AIInventory.Read(world, request.Station, request.InputSlot, out var inside) && inside.EqualsExact(p.Current),
            SalvagePosted = p.PostedKind == "salvage",
            SalvageProcessed = p.PostedKind == "salvage" && waiting == null,
        };
        string room = f.SalvagePosted ? null : SalvageRoomWhy(world, player, request, !f.PutPosted);
        f.Room = room == null;
        if (f.SalvagePosted && f.SalvageProcessed) SalvageSeen(world, player, p, out f.ItemGone, out f.ScrapUp);
        string step = AIMaintenanceRules.SalvageNext(f);
        switch (step)
        {
            case AIMaintenanceRules.StepWaitPut: case AIMaintenanceRules.StepWaitSalvage: why = waiting ?? "요청 처리 미확인"; break;
            case AIMaintenanceRules.StepRefuseClosed: why = EndedFor(s, request.Selection?.Goal as AIGoal)?.Fact + " 이 목표로는 다시 넣거나 분해하지 않음"; break;
            case AIMaintenanceRules.StepRefuseGoal: why = f.PutSeen ? "분해 목표(item·slot)가 바뀜; 분해하지 않음(물건은 분해대 칸에 남음; 분해대 가까이에서 프로그램이 자동으로 가방에 되찾음)" : "분해 목표(item·slot)가 바뀜; 분해하지 않음"; break;
            case AIMaintenanceRules.StepRefuseRoom: why = room + (f.PutSeen ? "(물건은 분해대 칸에 남음; 다른 목표로 가방을 비우는 동안 프로그램이 물건을 가방 빈칸으로 되찾음 — 비운 뒤 같은 item·slot으로 다시 분해)" : ""); break;
            case AIMaintenanceRules.StepRefuseChanged: why = "분해대 칸의 물건이 넣은 것과 다름; 분해하지 않음"; break;
        }
        return step;
    }
    // Step 1: the normal MoveAmount of the exact item from the bag slot into the chosen empty station slot (what dragging
    // it into the station's window sends). Posted once; ObserveSalvagePut tells when both sides show it.
    internal static bool SalvagePut(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why)
    {
        var p = handle.Value; var s = Sync(world, player);
        if (!ReferenceEquals(s.Salvage, p)) { why = "자기 분해 기록이 바뀜; 넣지 않음"; return false; }
        if (p.Posted) { why = "이미 게시한 분해 요청이 있음; 다시 넣지 않음"; return false; }
        if (EndedFor(s, request.Selection?.Goal as AIGoal) != null) { why = "이 목표의 분해 요청은 이미 나갔음; 다시 넣지 않음"; return false; }
        why = SalvagePutReady(world, player, request, s); if (why != null) return false;
        if (!SalvageInventory(world, request.Station, out int start, out int size, out why)) return false;
        why = AIInventory.Gate(world, player); if (why != null) return false;
        var move = new AIInventoryMove { mode = "salvage_put", key = request.Key + ":put", label = "정확 물건 분해대 빈칸 투입1", fromEntity = player, toEntity = request.Station, from = request.SourceSlot, to = request.InputSlot, count = 1, beforeFrom = request.BeforeItem, beforeTo = request.BeforeInput, chest = request.Station, goal = null, maintenance = request };
        why = Barrier(world, player, s.Pending, move); if (why != null) return false;
        var change = Create.MoveAmount(player, request.SourceSlot, request.Station, request.InputSlot, start + size, 1, false);
        if (!AICraft.QueueInventoryChange(world, player, change, out var tick, out why)) return false;
        p.PutMove = move;
        p.RecordPost(tick, change, "put");
        p.Observation = "분해대 투입 요청 게시; 처리/양쪽 이동 미확인";
        return true;
    }
    // The put as seen: the request was processed and the chosen station slot holds exactly the item — the bag slot lost it (both
    // sides counted) or, 실기 결함 후보 1 (2026-11-26, PL:2478), the bag slot no longer holds it because something else filled it right
    // after the put (AIMaintenanceRules.SalvagePutSeen). Then the record stays "put" (the item is in the station): the same goal
    // salvages it on, any other goal has it taken back by the code (AutoTake), and the report says so.
    private static void ObserveSalvagePut(World world, Entity player, Pending p)
    {
        if (p.PutConfirmed || !p.Posted || p.PostedKind != "put" || p.PutMove == null || QueueReady(world, player, p, false) != null) return;
        bool both = p.PutMove.ObservedAmount(world, pendingMaintenance: true) == 1;
        bool inStation = AIInventory.Read(world, p.Request.Station, p.Request.InputSlot, out var put) && p.PutMove.MatchesEquipmentReceipt(put);
        bool stillInBag = AIInventory.Read(world, player, p.Request.SourceSlot, out var from) && from.EqualsExact(p.Request.BeforeItem);
        if (AIMaintenanceRules.SalvagePutSeen(both, inStation, stillInBag))
            p.ConfirmSalvagePut(put, both ? null : $"투입 확인: 분해대 칸 {p.Request.InputSlot}에 넣은 물건 그대로 있음(가방 칸 {p.Request.SourceSlot}은 그새 {AIInventory.Text(from)}(으)로 바뀜)");
    }
    // The put request was processed and the move is not seen: the record ends with what is seen (no retry, no salvage).
    internal static string SalvagePutFailed(World world, Entity player, PendingHandle handle) => SalvagePutFailed(world, player, Sync(world, player), handle.Value);
    private static string SalvagePutFailed(World world, Entity player, State s, Pending p)
    {
        bool untouched = AIInventory.Read(world, player, p.Request.SourceSlot, out var from) && from.EqualsExact(p.Request.BeforeItem);
        string fact = untouched ? "분해대 투입 요청은 처리됐지만 물건이 가방 칸에 그대로 있음(이동 없음); 분해하지 않음"
            : $"분해대 투입 요청은 처리됐지만 고른 분해대 칸 {p.Request.InputSlot}에서 물건을 확인하지 못함(가방 칸 {p.Request.SourceSlot}은 바뀜; {p.Request.Where}의 보관 칸을 직접 확인); 분해 요청 없음";
        if (ReferenceEquals(s.Salvage, p)) s.Salvage = null;
        SettledResult(s, p, fact);
        return fact;
    }
    // Step 2: the game's salvage inventory change on the one station slot that holds the confirmed item. Never repeated:
    // from here on the goal it was posted for is closed for any further put or request (SalvageEnd).
    internal static bool PostSalvage(World world, Entity player, MaintenanceRequest request, PendingHandle handle, out string why)
    {
        var p = handle.Value; var s = Sync(world, player);
        if (!ReferenceEquals(s.Salvage, p)) { why = "자기 분해 기록이 바뀜; 분해 요청 없음"; return false; }
        if (p.PostedKind != "put") { why = "이미 게시한 분해대 요청이 있음; 다시 요청하지 않음"; return false; }
        var g = SalvageGoal();
        // 검수(2026-11-15): whether the request goes out is AIMaintenanceRules.SalvagePostWhy; M2: the last usable pick /
        // weapon is looked at again here (the item sits in the station, so the bag is counted without it), resume or not
        bool names = GoalNames(request);
        bool exact = g != null && AIInventory.Read(world, request.Station, request.InputSlot, out var inside) && inside.EqualsExact(p.Current) && inside.objectID == g.item;
        why = AIMaintenanceRules.SalvagePostWhy(new AIMaintenanceRules.SalvagePostFacts
        {
            GoalNames = names, Closed = EndedFor(s, g) != null,
            Station = SalvageLive(world, player, request) ?? (SalvageInventory(world, request.Station, out _, out _, out string inventoryWhy) ? null : inventoryWhy) ?? AIInventory.Gate(world, player),
            PutSeen = p.PutConfirmed, PrevProcessed = QueueReady(world, player, p, false) == null, ExactInStation = exact,
            Kind = exact ? SalvageKind(world, p.Current) : null,
            Room = SalvageRoomWhy(world, player, request, false),
            LastTool = exact ? LastTool(world, player, -1, p.Current) : null,
        });
        if (why != null) return false;
        p.MaterialsBefore.Clear(); var held = Main(world, player);
        held.TryGetValue(ObjectID.ScrapPart, out int scrap); p.MaterialsBefore[ObjectID.ScrapPart] = scrap;
        foreach (var part in request.Parts) { held.TryGetValue(part.item, out int n); p.MaterialsBefore[part.item] = n; }
        var data = Create.SalvageAll(request.Station, player, AIBody.Pos(world, player), request.InputSlot, 1);
        if (!AICraft.QueueInventoryChange(world, player, data, out var tick, out why)) return false;
        p.Request.ExpectedScrap = request.ExpectedScrap;
        if (!ReferenceEquals(p.Request, request)) { p.Request.Parts.Clear(); p.Request.Parts.AddRange(request.Parts); }
        p.RecordPost(tick, data, "salvage");
        p.Observation = "분해 요청 게시; 소비/물건·가방 변화 미확인";
        s.SalvageEnded = new SalvageEnd { Goal = g, Stage = 0, Where = request.Where, Fact = $"이 목표의 분해 요청은 이미 게시됨({AIInventory.Text(p.Current)}, {request.Where} 칸 {request.InputSlot}); 처리·결과 확인 대기." };
        return true;
    }
    // What is seen after the salvage request: the item left the station slot / the bag's ScrapPart went up.
    private static void SalvageSeen(World world, Entity player, Pending p, out bool gone, out bool scrapUp)
    {
        gone = AIInventory.Read(world, p.Request.Station, p.Request.InputSlot, out var inside) && !SameObject(inside, p.Current);
        var now = Main(world, player); now.TryGetValue(ObjectID.ScrapPart, out int after); p.MaterialsBefore.TryGetValue(ObjectID.ScrapPart, out int before);
        scrapUp = after > before;
    }
    private static bool ConfirmSalvage(World world, Entity player, Pending p, out string fact, out bool read, out bool gone, out bool exact)
    {
        var request = p.Request;
        read = AIInventory.Read(world, request.Station, request.InputSlot, out var inside);
        gone = read && !SameObject(inside, p.Current);
        exact = read && inside.EqualsExact(p.Current);
        var now = Main(world, player); now.TryGetValue(ObjectID.ScrapPart, out int after); p.MaterialsBefore.TryGetValue(ObjectID.ScrapPart, out int before);
        int confirmed = AIMaintenanceRules.SalvageConfirmed(gone, before, after);
        var parts = new List<string>();
        foreach (var part in request.Parts)
        {
            if (part.item == ObjectID.ScrapPart) continue;
            p.MaterialsBefore.TryGetValue(part.item, out int b); now.TryGetValue(part.item, out int a);
            parts.Add($"{part.item} {b}→{a}(예상 +{(part.min == part.max ? part.min.ToString() : part.min + "~" + part.max)})");
        }
        // 검수(2026-11-15) M1: the reason of "gone, ScrapPart not up" from what is seen now (AIMaintenanceRules.SalvageNoScrapWhy),
        // not always a full bag — room was looked at right before the request
        string noScrap = "";
        if (gone && after <= before)
        {
            bool roomNow = SalvageRoomWhy(world, player, new MaintenanceRequest { ExpectedScrap = request.ExpectedScrap, SourceSlot = -1 }, false) == null;
            noScrap = "; " + AIMaintenanceRules.SalvageNoScrapWhy(roomNow, inside.objectID == ObjectID.None, AIInventory.Text(inside));
        }
        fact = $"분해 대상 {AIInventory.Text(p.Current)}: 분해대 칸 {request.InputSlot}{(gone ? "에서 사라짐 확인" : exact ? "에 넣은 그대로 있음(분해되지 않음)" : read ? "에 같은 물건이 있으나 넣은 때와 상태가 다름(직접 확인)" : " 미관측")}; ScrapPart 가방·파우치 {before}→{after}(예상 +{request.ExpectedScrap})"
            + (parts.Count == 0 ? "" : "; 재료 " + string.Join(", ", parts))
            + noScrap;
        return confirmed == 1;
    }
    // The processed salvage request is settled once, by the running skill or by the observer: the record ends, and the
    // goal it was posted for is marked done (seen change) or unconfirmed (closed as it is by AIGoals.CheckDone) — in
    // both cases that goal never puts or posts again.
    internal static bool SettleSalvage(World world, Entity player, PendingHandle handle, out string fact) => SettleSalvage(world, player, Sync(world, player), handle.Value, out fact);
    private static bool SettleSalvage(World world, Entity player, State s, Pending p, out string fact)
    {
        bool done = ConfirmSalvage(world, player, p, out fact, out bool read, out bool gone, out bool exact);
        // 검수(2026-11-15) M1: the item seen exactly as put, still in the station slot — the record stays as "put and left
        // there", so the take back (ReturnCandidate) is offered; the goal is still closed and never posts again
        string settle = AIMaintenanceRules.SalvageSettle(done, read, gone, exact);
        bool keep = settle == AIMaintenanceRules.SettleKeepPut;
        string result = (done ? "분해 대상 사라짐과 가방의 폐품 조각 증가 확인. "
            : keep ? $"분해 요청은 처리됐으나 물건이 분해대 칸 {p.Request.InputSlot}에 넣은 그대로 남음(분해되지 않음; 완료로 치지 않고 이 목표를 닫음; 같은 목표로 다시 분해하지 않음). 물건은 분해대 가까이에서 프로그램이 자동으로 가방에 되찾음. "
            : "분해 요청은 처리됐으나 결과 확인이 완전하지 않음(완료로 치지 않고 이 목표를 닫음; 같은 item·slot으로 이어서 분해하지 않음). ") + fact;
        if (s.SalvageEnded != null && s.SalvageEnded.Stage == 0) { s.SalvageEnded.Stage = done ? 1 : 2; s.SalvageEnded.Fact = result; }
        if (ReferenceEquals(s.Salvage, p))
        {
            if (keep) p.RetainSalvageInput();
            else s.Salvage = null;
        }
        SettledResult(s, p, result, ReferenceEquals(s.SalvageEnded?.Goal, AIGoals.Goal)); fact = result;
        return done;
    }

    // ---- 검수 고칠 것 4: an item put into the station and left there is taken back to the bag (not salvaged)
    private static bool ReturnOffered(World world, Entity player, State s)
    {
        var p = s.Salvage; if (p == null) return false;
        return AIMaintenanceRules.SalvageOfferReturn(p.PutConfirmed && p.PostedKind == "put", p.PostedKind == "salvage", p.Posted && QueueReady(world, player, p, false) != null, ResumesIt(world, player, s, p, SalvageGoal()));
    }
    // Offered under any goal (AIGoalFeatures) while the current goal is not this item's salvage: the action model takes the
    // item back; then another salvage goal is free to run.
    public static AICandidate ReturnCandidate(World world, Entity player, AIObservation observation)
    {
        if (!States.TryGetValue(AIAgent.Cur, out var known) || known.Salvage == null) return null;
        var s = Sync(world, player); ObservePending(world, player, s);
        var p = s.Salvage;
        if (p == null || !ReturnOffered(world, player, s)) return null;
        if (!Station(world, player, p.Request.Station, ObjectID.SalvageAndRepairStation, out var tile, out _, out _) || math.any(tile != p.Request.Tile)) return null;
        if (!AIInventory.Read(world, p.Request.Station, p.Request.InputSlot, out var inside) || !inside.EqualsExact(p.Current)) return null;
        if (AIInventory.Destination(world, player, p.Current, true, out int room) < 0 || room < 1) return null;
        var request = new MaintenanceRequest { Mode = "salvage_return", World = world, Owner = AIAgent.Cur.Id, Player = player, PendingRun = p.Run, SourceSlot = p.Request.SourceSlot, BeforeItem = p.Current, Station = p.Request.Station, Tile = tile, Where = p.Request.Where, InputSlot = p.Request.InputSlot };
        request.Key = $"maintain:salvage_return:{player.Index}.{player.Version}:p{p.Run}";
        float3 pos = observation != null ? observation.pos : AIBody.Pos(world, player);
        return new AICandidate { kind = "maintain", key = request.Key, entity = request.Station, tile = tile, itemId = p.Current.objectID, itemVariation = p.Current.variation, itemCount = 1, maintenance = request, progress = false,
            desc = $"분해대에 넣어 둔 물건 되찾기 — {request.Where} 칸 {request.InputSlot}의 {AIInventory.Text(p.Current)}을(를) 가방으로 되돌림(분해하지 않음). 지금 목표는 이 물건의 분해가 아니며, 되찾기 전에는 다른 분해를 시작할 수 없음. 거리 {math.distance(pos.xz, (float2)tile):F1}칸. 정상 이동 요청1회; 양쪽 변화로 확인" };
    }
    // 분해대 되찾기 자동 (2026-11-25, 사용자 결정 "코드가 할 수 있는 간단한 일은 코드가 한다"; AIBrain.SalvTake.cs): the brain's
    // step-boundary look. The facts of the put record, the goal now (ResumesIt), the station and the bag are read here,
    // AIMaintenanceRules.AutoTake judges them, and the verdict's words go on the record (the report's salvage line). On "go"
    // the take is ReturnCandidate's — the same request, skill and guards as the decision model's '되찾기' choice.
    // on / busy / hostStopped: the brain's (the switch; a skill runs, a fight, a menu …; the host's /ai stop with no goal since);
    // danger: AIBaseTidyRun.Danger, read only when everything else says go (an observation; 재검수 하-R3: its own verdict and words).
    // null when nothing is started now.
    public static AICandidate AutoTake(World world, Entity player, float now, bool on, bool busy, bool hostStopped, Func<bool> danger, out string verdict, out long run)
    {
        verdict = AIMaintenanceRules.AutoTakeNone; run = 0;
        if (!States.TryGetValue(AIAgent.Cur, out var known) || known.Salvage == null) return null;   // one dictionary lookup without a record
        var s = Sync(world, player); ObservePending(world, player, s);
        var p = s.Salvage; if (p == null) return null;
        run = p.Run;
        bool seen = Station(world, player, p.Request.Station, ObjectID.SalvageAndRepairStation, out var tile, out _, out _) && !math.any(tile != p.Request.Tile);
        bool there = seen && AIInventory.Read(world, p.Request.Station, p.Request.InputSlot, out var inside) && inside.EqualsExact(p.Current);
        bool bagRoom = AIInventory.Destination(world, player, p.Current, true, out int room) >= 0 && room >= 1;
        int rev = AIGoals.GoalRevision;
        var f = new AIMaintenanceRules.AutoTakeFacts
        {
            On = on, Busy = busy, HostStopped = hostStopped,
            PutSeen = p.PutConfirmed && p.PostedKind == "put", SalvagePosted = p.PostedKind == "salvage", InFlight = p.Posted && QueueReady(world, player, p, false) != null,
            GoalResumes = ResumesIt(world, player, s, p, SalvageGoal()),   // the one rule of the choice, the revalidation and the model's take-back offer
            StationSeen = seen, ItemThere = there, BagRoom = bagRoom,
            Dist = math.distance(AIBody.Pos(world, player).xz, (float2)p.Request.Tile),
            Fails = AIMaintenanceRules.AutoTakeFailsNow(p.AutoFails, p.AutoFailRev, rev),   // 검수 하-4: a new goal counts again
            FailsAll = p.AutoFailsAll, SinceFail = p.AutoFailsAll > 0 ? now - p.AutoFailAt : 0f,   // 재검수 하-R2: the wait and the cap over every goal
            LetGos = AIMaintenanceRules.AutoTakeFailsNow(p.AutoLetGos, p.AutoLetGoRev, rev), SinceLetGo = p.AutoLetGos > 0 ? now - p.AutoLetGoAt : 0f,   // 재검수 하-R1
        };
        verdict = AIMaintenanceRules.AutoTake(f);
        if (verdict == AIMaintenanceRules.AutoTakeGo && danger != null && danger()) { f.Danger = true; verdict = AIMaintenanceRules.AutoTake(f); }
        p.AutoNote = AIMaintenanceRules.AutoTakeNote(verdict, f.Dist, seen, p.AutoLastFail);
        if (verdict != AIMaintenanceRules.AutoTakeGo) return null;
        var c = ReturnCandidate(world, player, null);
        if (c == null) { verdict = AIMaintenanceRules.AutoTakeNone; p.AutoNote = ""; }
        return c;
    }
    // The brain's take skill for that put failed (AIMaintenanceRules.AutoTakeEndCounts: a cancel — a goal change, /ai stop, a
    // reconnect, a fight — is no failure; the time limit is one): counted under the goal of now and over every goal, so the next
    // try waits (AutoTakeRetrySeconds from this failure, any goal) and the code stops after AutoTakeMaxFails for this goal or
    // AutoTakeMaxFailsAll for this put. A settled record (taken back, or gone from the slot) is no longer there: nothing to count.
    public static void AutoTakeFailed(World world, Entity player, long run, string why, float now)
    {
        if (!States.TryGetValue(AIAgent.Cur, out var s) || s.Salvage == null || s.Salvage.Run != run) return;
        var p = s.Salvage;
        p.AutoFails = AIMaintenanceRules.AutoTakeFailsNow(p.AutoFails, p.AutoFailRev, AIGoals.GoalRevision) + 1; p.AutoFailRev = AIGoals.GoalRevision; p.AutoFailsAll++; p.AutoFailAt = now; p.AutoLastFail = string.IsNullOrEmpty(why) ? "이유 없음" : why.Length > 60 ? why.Substring(0, 60) : why;
        p.AutoNote = AIMaintenanceRules.AutoTakeNote(p.AutoFailsAll >= AIMaintenanceRules.AutoTakeMaxFailsAll ? AIMaintenanceRules.AutoTakeGaveUpAll : p.AutoFails >= AIMaintenanceRules.AutoTakeMaxFails ? AIMaintenanceRules.AutoTakeGaveUp : AIMaintenanceRules.AutoTakeWait, 0f, true, p.AutoLastFail);
    }
    // 재검수 하-R1: the brain let the code's take go for danger / a fight (no failure): no start for AutoTakeLetGoWaitSeconds, and the
    // code stops for this goal after AutoTakeMaxLetGos (an enemy that never comes near the station's way cannot make it walk back and forth)
    public static void AutoTakeLetGo(long run, float now)
    {
        if (!States.TryGetValue(AIAgent.Cur, out var s) || s.Salvage == null || s.Salvage.Run != run) return;
        var p = s.Salvage;
        p.AutoLetGos = AIMaintenanceRules.AutoTakeFailsNow(p.AutoLetGos, p.AutoLetGoRev, AIGoals.GoalRevision) + 1; p.AutoLetGoRev = AIGoals.GoalRevision; p.AutoLetGoAt = now;
        p.AutoNote = AIMaintenanceRules.AutoTakeNote(p.AutoLetGos >= AIMaintenanceRules.AutoTakeMaxLetGos ? AIMaintenanceRules.AutoTakeLetGoOut : AIMaintenanceRules.AutoTakeLetGoWait, 0f, true, p.AutoLastFail);
    }
    private static string ReturnStale(World world, Entity player, MaintenanceRequest request, State s)
    {
        var p = s.Salvage;
        if (p == null || p.Run != request.PendingRun || !p.PutConfirmed || p.PostedKind == "salvage") return "되찾을 분해대 투입 기록이 바뀜(이미 정리됐거나 분해 요청이 나감)";
        if (p.PostedKind == "take") return null;   // posted by the running skill: it waits for the result
        if (ResumesIt(world, player, s, p, SalvageGoal())) return "현재 목표가 이 물건의 분해를 이어 감; 되찾지 않음";
        if (QueueReady(world, player, p, false) != null) return "직전 자기 분해대 요청 처리 미확인";
        if (!Station(world, player, request.Station, ObjectID.SalvageAndRepairStation, out var t, out _, out string reason) || math.any(t != request.Tile)) return reason ?? "분해대 위치 변경";
        string gate = AIInventory.Gate(world, player); if (gate != null) return gate;
        return AIInventory.Read(world, request.Station, request.InputSlot, out var inside) && inside.EqualsExact(p.Current) ? null : "분해대에 넣어 둔 물건이 그 칸에서 바뀜";
    }
    internal static bool ReturnTake(World world, Entity player, MaintenanceRequest request, out string why)
    {
        var s = Sync(world, player); var p = s.Salvage;
        why = ReturnStale(world, player, request, s); if (why != null) return false;
        if (p.PostedKind != "put") { why = "이미 되찾기 요청을 게시함"; return false; }
        if (math.distance(AIBody.Pos(world, player).xz, (float2)request.Tile) > AICraft.StationRange) { why = "되찾기 직전 시설 거리 이탈"; return false; }
        int slot = RecoveryDestination(world, player, request.SourceSlot, p.Current, out int room);
        if (slot < 0 || room < 1 || !AIInventory.Read(world, player, slot, out var before) || before.objectID != ObjectID.None) { why = "가방에 되찾을 빈칸 없음; 분해대 칸에 그대로 둠"; return false; }
        var move = new AIInventoryMove { mode = "salvage_take", key = request.Key + ":take", label = "분해대 칸에서 가방으로 되찾기1", fromEntity = request.Station, toEntity = player, from = request.InputSlot, to = slot, count = 1, beforeFrom = p.Current, beforeTo = before, chest = request.Station, goal = null, maintenance = request };
        why = Barrier(world, player, s.Pending, move); if (why != null) return false;
        var change = Create.MoveAmount(request.Station, request.InputSlot, player, slot, AIInventory.InventoryEnd(world, player, slot), 1, false);
        if (!AICraft.QueueInventoryChange(world, player, change, out var tick, out why)) return false;
        p.TakeMove = move;
        p.RecordPost(tick, change, "take");
        p.Observation = "되찾기 요청 게시; 처리/양쪽 이동 미확인";
        return true;
    }
    // null while the take request is not processed yet (wait = the words); then the record is settled: got = received.
    internal static string ReturnSeen(World world, Entity player, MaintenanceRequest request, out bool settled, out bool got)
    {
        var s = Sync(world, player); var p = s.Salvage; settled = false; got = false;
        if (p == null || p.Run != request.PendingRun || p.PostedKind != "take") { settled = true; return s.LastResult; }
        string waiting = QueueReady(world, player, p, false); if (waiting != null) return waiting;
        settled = true; return SettleReturn(world, player, s, p, out got);
    }
    private static string SettleReturn(World world, Entity player, State s, Pending p, out bool got)
    {
        got = p.TakeMove != null && p.TakeMove.ObservedAmount(world, pendingMaintenance: true) == 1 && AIInventory.Read(world, player, p.TakeMove.to, out var received) && p.TakeMove.MatchesEquipmentReceipt(received);
        string fact = got ? $"분해대 {p.Request.Where} 칸 {p.Request.InputSlot}에 넣어 둔 {AIInventory.Text(p.Current)}을(를) 가방 칸 {p.TakeMove.to}(으)로 되찾음(분해하지 않음; 양쪽 변화 확인)"
            : $"분해대 되찾기 요청은 처리됐지만 양쪽 이동을 확인하지 못함({p.Request.Where}의 보관 칸과 가방을 직접 확인); 이 분해 기록을 마침";
        if (ReferenceEquals(s.Salvage, p)) s.Salvage = null;
        SettledResult(s, p, fact);
        return fact;
    }
    private static void ObserveSalvage(World world, Entity player, State s)
    {
        var p = s.Salvage; if (p == null) return;
        var em = world.EntityManager;
        // the server makes a new entity when the station's chunk loads again: found by its tile and kind (as the forge, Rebind)
        if (!AtTile(em, p.Request.Station, ObjectID.SalvageAndRepairStation, p.Request.Tile))
        {
            var found = FindAt(world, ObjectID.SalvageAndRepairStation, p.Request.Tile);
            if (found != Entity.Null) { p.Request.Station = found; if (p.PutMove != null) { p.PutMove.toEntity = found; p.PutMove.chest = found; } }
        }
        bool running = AIBody.Current is SalvageSkill skill && skill.Status == SkillStatus.Running && skill.PendingRun == p.Run
            || AIBody.Current is SalvageReturnSkill back && back.Status == SkillStatus.Running && back.PendingRun == p.Run;
        if (running || !p.Posted) return;   // the running skill settles its own steps; an unposted intent is cleared by its Cleanup
        if (QueueReady(world, player, p, false) != null) return;
        // 검수 2절 (a): the salvage request was posted and its skill is gone — settled here by the same rule; the goal
        // it was posted for is done or closed, never taken up again
        if (p.PostedKind == "salvage") { SettleSalvage(world, player, s, p, out _); return; }
        if (p.PostedKind == "take") { SettleReturn(world, player, s, p, out _); return; }
        if (!p.PutConfirmed)
        {
            ObserveSalvagePut(world, player, p);
            if (!p.PutConfirmed) SalvagePutFailed(world, player, s, p);
            return;
        }
        // put and left there (the skill was stopped before the salvage request): still there?
        if (AIInventory.Read(world, p.Request.Station, p.Request.InputSlot, out var inside) && !inside.EqualsExact(p.Current))
        {
            SettledResult(s, p, $"분해대 {p.Request.Where} 칸 {p.Request.InputSlot}에 넣어 둔 {AIInventory.Text(p.Current)}이(가) 그 칸에 없음(지금 {AIInventory.Text(inside)}; 누가 꺼냈거나 분해했을 수 있음, 직접 확인). 이 분해 기록을 마침");
            s.Salvage = null;
        }
    }
}

public abstract class MaintenanceStationSkill : AISkill
{
    protected readonly MaintenanceRequest _request;
    protected string _phase = "created";
    private readonly string _arrivalPhase;
    private readonly AINavigator _nav = new AINavigator();
    internal long PendingRun => _request?.PendingRun ?? 0;
    protected virtual bool NeedsStation => true;

    protected MaintenanceStationSkill(MaintenanceRequest request, string name, string arrivalPhase)
    {
        _request = request; Name = name; Key = request?.Key ?? "maintain:missing"; _arrivalPhase = arrivalPhase;
    }
    public sealed override bool Start(World world, Entity player, float now)
    {
        string why = AIMaintenance.Stale(world, player, new AICandidate { maintenance = _request });
        if (why != null) { Status = SkillStatus.Failed; Reason = why; return false; }
        if (NeedsStation && math.distance(AIBody.Pos(world, player).xz, (float2)_request.Tile) > AICraft.StationRange)
        {
            _nav.Start(world, player, _request.Tile, AICraft.StationRange - 0.2f, now, _request.Station);
            _phase = "approach";
        }
        else _phase = _arrivalPhase;
        return true;
    }
    public sealed override BodyInput Tick(World world, Entity player, float now)
    {
        if (_phase == "approach")
        {
            var status = _nav.Tick(world, player, now, out float2 move);
            if (status == NavStatus.Failed) return Finish(SkillStatus.Failed, "정비 시설 접근 실패: " + _nav.FailReason);
            if (status != NavStatus.Arrived) return new BodyInput { move = move, slot = -1 };
            _nav.Dispose(world); _phase = _arrivalPhase;
        }
        return WorkTick(world, player, now);
    }
    protected abstract BodyInput WorkTick(World world, Entity player, float now);
    public override void Cleanup(World world) => _nav.Dispose(world);
}


// 분해 (2026-11-11): one exact bag item → the station's empty slot (normal MoveAmount) → the game's salvage request on that
// one slot → done when the item is seen gone and the bag's ScrapPart is seen up. Each request is posted once. What comes
// next is AIMaintenanceRules.SalvageNext from what is seen now (AIMaintenance.SalvageStep).
public sealed class SalvageSkill : MaintenanceStationSkill, ILifeResult
{
    private bool _putNoted;
    private AIMaintenance.PendingHandle _pending;
    public int RequestedWork => 1;
    public int ConfirmedWork { get; private set; }
    public int ConfirmedReceived { get; private set; }
    public string ResultStage { get; private set; } = "미실행";
    public SalvageSkill(MaintenanceRequest request) : base(request, "물건 분해", "revalidate") { }
    protected override BodyInput WorkTick(World world, Entity player, float now)
    {
        if (_phase == "revalidate")
        {
            string stale = AIMaintenance.Stale(world, player, new AICandidate { maintenance = _request });
            if (stale != null) return Finish(SkillStatus.Failed, stale);
            if (math.distance(AIBody.Pos(world, player).xz, (float2)_request.Tile) > AICraft.StationRange) return Finish(SkillStatus.Failed, "분해 요청 직전 시설 거리 이탈");
            _pending = AIMaintenance.BeginSalvage(world, player, _request);
            if (_pending == null) return Finish(SkillStatus.Failed, "다른 자기 정비 intent/pending이 이미 있거나 이 목표의 분해 요청이 이미 나갔음");
            _phase = "run";
        }
        if (_pending == null) return BodyInput.Idle;
        string step = AIMaintenance.SalvageStep(world, player, _request, _pending, out string why);
        _phase = step;
        // the posted salvage request is waited for and settled even when the station went out of reach meanwhile
        if (step != AIMaintenanceRules.StepWaitSalvage && step != AIMaintenanceRules.StepDone && step != AIMaintenanceRules.StepUnconfirmed)
        {
            string live = AIMaintenance.SalvageLive(world, player, _request);
            if (live != null) { AIMaintenance.Retain(world, player, _pending, live); ResultStage = live; return Finish(SkillStatus.Failed, live); }
        }
        switch (step)
        {
            case AIMaintenanceRules.StepPut:
                if (!AIMaintenance.SalvagePut(world, player, _request, _pending, out why)) return Refuse(world, player, why);
                ResultStage = "분해대 투입 요청1회 게시; 처리/양쪽 이동 확인 중";
                return BodyInput.Idle;
            case AIMaintenanceRules.StepWaitPut:
            case AIMaintenanceRules.StepWaitSalvage:
                ResultStage = why; ObserveOnce("salvage-" + step, why);
                return BodyInput.Idle;
            case AIMaintenanceRules.StepPutFailed:
                why = AIMaintenance.SalvagePutFailed(world, player, _pending); ResultStage = why;
                return Finish(SkillStatus.Failed, why);
            case AIMaintenanceRules.StepPost:
                if (!_request.Resume && !_putNoted) { _putNoted = true; Facts.Add("분해대 빈칸 투입1: 가방 칸 감소와 분해대 칸 증가 확인"); }
                if (!AIMaintenance.PostSalvage(world, player, _request, _pending, out why)) return Refuse(world, player, why);
                ResultStage = "분해 요청1회 게시; 처리/물건·가방 변화 확인 중";
                return BodyInput.Idle;
            case AIMaintenanceRules.StepDone:
            case AIMaintenanceRules.StepUnconfirmed:
                bool done = AIMaintenance.SettleSalvage(world, player, _pending, out string fact);
                ConfirmedWork = done ? 1 : 0;
                ResultStage = done ? "분해 대상 사라짐과 가방의 폐품 조각 증가 확인" : "분해 요청 처리 확인, 결과(물건 사라짐·폐품 조각 증가) 확인이 완전하지 않음; 재요청 없음, 이 목표는 닫힘";
                Facts.Add(fact);
                return Finish(SkillStatus.Done, fact);
            default:
                return Refuse(world, player, why ?? "분해 조건이 바뀜");
        }
    }
    private BodyInput Refuse(World world, Entity player, string why)
    {
        ResultStage = why; AIMaintenance.Retain(world, player, _pending, why);
        return Finish(SkillStatus.Failed, why);
    }
    public override string Progress(World world, Entity player) => _phase + ": " + ResultStage;
    public override void Cleanup(World world) { base.Cleanup(world); if (_request != null) AIMaintenance.CleanupIntent(world, _request.Player, _pending); }
}

// 검수 고칠 것 4 (2026-11-11): the item this character put into the station and did not salvage goes back to its bag —
// one normal MoveAmount from the station slot to an empty main slot, done when both sides show it.
public sealed class SalvageReturnSkill : MaintenanceStationSkill
{
    private string _stage = "미실행";
    public SalvageReturnSkill(MaintenanceRequest request) : base(request, "분해대에 넣어 둔 물건 되찾기", "take") { }
    protected override BodyInput WorkTick(World world, Entity player, float now)
    {
        if (_phase == "take")
        {
            if (!AIMaintenance.ReturnTake(world, player, _request, out string why)) { _stage = why; return Finish(SkillStatus.Failed, why); }
            _phase = "wait"; _stage = "되찾기 요청1회 게시; 처리/양쪽 이동 확인 중";
            return BodyInput.Idle;
        }
        if (_phase == "wait")
        {
            string text = AIMaintenance.ReturnSeen(world, player, _request, out bool settled, out bool got);
            _stage = text;
            if (!settled) { ObserveOnce("salvage-return-pending", text); return BodyInput.Idle; }
            Facts.Add(text);
            return Finish(got ? SkillStatus.Done : SkillStatus.Failed, text);
        }
        return BodyInput.Idle;
    }
    public override string Progress(World world, Entity player) => _phase + ": " + _stage;
}

// M2: the action model gives a pending up that cannot be recovered (no body action).
public sealed class MaintenanceAbandonSkill : AISkill
{
    private readonly MaintenanceRequest _request;
    public MaintenanceAbandonSkill(MaintenanceRequest request) { _request = request; Name = "회수 불가 정비 물품 포기"; Key = request?.Key ?? "maintain:abandon"; }
    public override bool Start(World world, Entity player, float now)
    {
        string why = AIMaintenance.Stale(world, player, new AICandidate { maintenance = _request });
        if (why != null) { Status = SkillStatus.Failed; Reason = why; return false; }
        return true;
    }
    public override BodyInput Tick(World world, Entity player, float now)
    {
        string why = AIMaintenance.Abandon(world, player, _request);
        return why != null ? Finish(SkillStatus.Failed, why) : Finish(SkillStatus.Done, "회수 불가 자기 pending 포기; 장비 미회수, 위쪽 판단에 상황 알림");
    }
}

public sealed class MaintenanceSkill : MaintenanceStationSkill, ILifeResult
{
    private AIMaintenance.PendingHandle _pending;
    private InventorySkill _move;
    public int RequestedWork => 1;
    public int ConfirmedWork { get; private set; }
    public int ConfirmedReceived { get; private set; }
    public string ResultStage { get; private set; } = "미실행";
    public MaintenanceSkill(MaintenanceRequest request) : base(request, request?.Mode == "repair" ? "장비 일반 수리" : request?.Mode == "recover" ? "자기 정비 물품 회수" : "장비 단일 레벨 업그레이드", "revalidate") { }
    protected override bool NeedsStation => _request.Mode != "recover";   // recovery uses the player’s upgrade slot
    protected override BodyInput WorkTick(World world, Entity player, float now)
    {
        if (_phase == "revalidate")
        {
            string stale = AIMaintenance.Stale(world, player, new AICandidate { maintenance = _request });
            if (stale != null) return Finish(SkillStatus.Failed, stale);
            if (_request.Mode != "recover" && math.distance(AIBody.Pos(world, player).xz, (float2)_request.Tile) > AICraft.StationRange) return Finish(SkillStatus.Failed, "정비 요청 직전 시설 거리 이탈");
            _pending = AIMaintenance.Begin(world, player, _request);
            if (_pending == null) return Finish(SkillStatus.Failed, "다른 자기 정비 intent/pending이 이미 있음");
            if (_request.Mode == "recover") _phase = "take";
            else if (_request.Mode == "upgrade")
            {
                _move = new InventorySkill(AIMaintenance.Put(world, player, _request, _pending));
                if (!_move.Start(world, player, now)) return Finish(SkillStatus.Failed, _move.Reason);
                _phase = "put";
            }
            else _phase = "queue";
        }
        if (_pending != null)
        {
            string live = AIMaintenance.LiveTarget(world, player, _request, _pending);
            if (live != null) { AIMaintenance.Retain(world, player, _pending, live); ResultStage = live; return Finish(SkillStatus.Failed, live); }
        }
        if (_phase == "put")
        {
            var input = _move.Tick(world, player, now);
            if (_move.Status == SkillStatus.Failed) { AIMaintenance.Retain(world, player, _pending, _move.Reason); return Finish(SkillStatus.Failed, _move.Reason); }
            if (_move.Status != SkillStatus.Done) { ResultStage = "정상 투입 요청/양쪽 이동·게시 처리 미확인"; return input; }
            Facts.AddRange(_move.Facts); _move.Cleanup(world); _move = null; _phase = "queue";
        }
        if (_phase == "queue")
        {
            if (!AIMaintenance.Post(world, player, _request, _pending, out string why))
            { ResultStage = why; AIMaintenance.Retain(world, player, _pending, why); return Finish(SkillStatus.Failed, why); }
            _phase = "observe"; ResultStage = "정상 정비 요청1회 게시; 처리/장비/재료 변화 확인 중";
            return BodyInput.Idle;
        }
        if (_phase == "observe")
        {
            bool upgrade = _request.Mode == "upgrade";
            bool changed = upgrade && AIMaintenance.Upgraded(world, player, _pending);
            string waiting = AIMaintenance.Processed(world, player, _pending, upgrade);
            if (waiting != null) { ResultStage = waiting; ObserveOnce("maintenance-consumer-pending", waiting); return BodyInput.Idle; }
            if (!upgrade)
            {
                bool repaired = AIMaintenance.ConfirmRepair(world, player, _request, _pending, out string fact);
                ConfirmedWork = repaired ? 1 : 0; ResultStage = repaired ? "실제 내구도 변화 확인; 재료 결과는 별도" : "요청 처리 확인, 수리 상태 변화 미확인; 재요청 없음";
                Facts.Add(fact); AIMaintenance.Complete(world, player, _pending, ResultStage + ". " + fact);
                return Finish(SkillStatus.Done, ResultStage + ". " + fact);
            }
            if (!changed)
            {
                ResultStage = "업그레이드 요청 처리 확인, 예상 레벨 변화 없음; work0, 명시 recover 필요";
                string fact = AIMaintenance.Changes(world, player, _pending); Facts.Add(fact); AIMaintenance.Retain(world, player, _pending, ResultStage + ". " + fact);
                return Finish(SkillStatus.Done, ResultStage);
            }
            ResultStage = "레벨 변화 확인, 가방 미회수"; _phase = "take";
        }
        if (_phase == "take")
        {
            if (AIMaintenance.Received(_pending)) return Received(world, player);
            var move = AIMaintenance.Take(world, player, _request, _pending, out string why);
            if (move == null) { ResultStage = why; AIMaintenance.Retain(world, player, _pending, why); ObserveOnce("maintenance-take-blocked", why); return BodyInput.Idle; }
            _move = new InventorySkill(move);
            if (!_move.Start(world, player, now)) { ResultStage = _move.Reason; AIMaintenance.Retain(world, player, _pending, ResultStage); return Finish(SkillStatus.Failed, ResultStage); }
            _phase = "receive";
        }
        if (_phase == "receive")
        {
            var input = _move.Tick(world, player, now);
            if (_move.Status == SkillStatus.Failed) { AIMaintenance.Retain(world, player, _pending, _move.Reason); return Finish(SkillStatus.Failed, _move.Reason); }
            if (_move.Status != SkillStatus.Done) { ResultStage = "레벨/원본 상태와 별개로 main 가방 회수 미확인"; return input; }
            Facts.AddRange(_move.Facts); _move.Cleanup(world); _move = null; return Received(world, player);
        }
        return BodyInput.Idle;
    }
    private BodyInput Received(World world, Entity player)
    {
        bool upgraded = AIMaintenance.Upgraded(world, player, _pending);
        bool recoveringUpgrade = _request.Selection?.Mode == "upgrade";
        bool exactReceived = AIMaintenance.ReceivedIdentity(_pending, out int observedLevel);
        if (!exactReceived)
        {
            ResultStage = "회수된 main 물품의 정확 신원/variation/상태가 pending snapshot과 다름; 작업/확보 미확인";
            AIMaintenance.Retain(world, player, _pending, ResultStage); return Finish(SkillStatus.Failed, ResultStage);
        }
        ConfirmedReceived = 1;
        ConfirmedWork = _request.Mode == "upgrade" || recoveringUpgrade ? AIMaintenanceRules.UpgradeConfirmed(upgraded && exactReceived, observedLevel, _request.ExpectedLevel, true) : 1;
        ResultStage = upgraded ? "정확한 레벨 변화와 main 가방 회수1 확인" : "미강화 원본 main 회수1 확인; upgrade 성공 아님";
        string fact = AIMaintenance.Changes(world, player, _pending); Facts.Add(fact); AIMaintenance.Complete(world, player, _pending, ResultStage + ". " + fact);
        return Finish(SkillStatus.Done, ResultStage + ". " + fact);
    }
    public override string Progress(World world, Entity player) => _phase + ": " + ResultStage;
    public override void Cleanup(World world) { base.Cleanup(world); _move?.Cleanup(world); if (_request != null) AIMaintenance.CleanupIntent(world, _request.Player, _pending); }
}
