// Verbatim method slices extracted from frozen AIBase.cs; supporting calls are stubs.
using System.Collections.Generic;
using Inventory;
using Unity.Entities;
using ChestMem = AIBase.ChestMem;
using ChestView = AIBase.ChestView;
using Unity.Mathematics;
using Unity.Transforms;
public static class ReviewBase {
public static bool BareStoreTakes(World server, ObjectID id, int variation)
        => StorableKind(server, id, variation) && AIPlanner.LockKeep(id.ToString()) == 0;
public static List<(int slot, ObjectID id, int amount)> Storable(World server, Entity player, ObjectID filter)
        => SlotsOf(server, player, (id, variation) => filter != ObjectID.None ? id == filter : BareStoreTakes(server, id, variation));
    // The same slots of every storable kind, locked or not.
    public static List<(int slot, ObjectID id, int amount)> StorableKinds(World server, Entity player)
        => SlotsOf(server, player, (id, variation) => StorableKind(server, id, variation));
    private static List<(int slot, ObjectID id, int amount)> SlotsOf(World server, Entity player, System.Func<ObjectID, int, bool> takes)
    {
        var res = new List<(int, ObjectID, int)>();
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return res;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = AIBody.MainEnd(em, player, buf.Length);
        for (int i = 0; i < end; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None || !takes(id, buf[i].variation)) continue;
            var info = PugDatabase.GetObjectInfo(id, buf[i].variation);
            if (info == null) continue;
            res.Add((i, id, info.isStackable ? buf[i].amount : 1));
        }
        return res;
    }
public static ObjectID ChestTarget(World server, Entity player)
    {
        if (AIBrain.Goal.kind != GoalKind.Store) return ObjectID.None;
        var storable = Storable(server, player, AIBrain.Goal.item);
        if (storable.Count == 0) return ObjectID.None;
        // 상자-후보-기지밖 (E): sorting on and the roles deciding — room is a role chest that takes a storable item (else the old count)
        if (BaseRoomForStore(server, player, storable, AIBrain.Goal.where, () => StoreRoomChests(AIBrain.Goal.where).Exists(c => !AIChestWay.Of(c.tile).NoWay && (c.openedUnix == 0 || c.free > 0)))) return ObjectID.None;   // a chest found with no way lately does not count as room
        ObjectID ci = ChestItem(server, player);
        if (ci == ObjectID.None) return ObjectID.None;
        AIBody.InventoryCounts(server, player).TryGetValue(ci, out int have);
        if (have > 0) return ObjectID.None;
        // 가방 남김 기본값 후속 (2026-11-24, 위험 2): sorting on puts chests away — one a main-base chest holds is taken out (Candidates' take line), not made
        if (AITestSwitches.ChestSortActive && AIChestSort.ChestFrom(have, true, StoredChestKnown(ci)) == AIChestSort.FromChest) return ObjectID.None;
        if (AITestSwitches.ChestSortActive && !AIShare.ChestPrepCraftOk(server, player, ci, AIBrain.Goal.where)) return ObjectID.None;   // 상자분류정리 K3 3-7 3 (보관base-통합 A11: the base words → the main base, AIShare.StoreBase)
        return ci;
    }
public static bool MayStackStored(World server, Entity player, ChestMem memory, (int slot, ObjectID id, int amount) item)
    {
        if (!memory.items.ContainsKey(item.id)) return false;
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var bag = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        return item.slot >= 0 && item.slot < bag.Length && PugDatabase.GetObjectInfo(item.id, bag[item.slot].variation)?.isStackable == true;
    }
public static bool MayStoreKnownChest(World server, Entity player, ChestMem memory,
        List<(int slot, ObjectID id, int amount)> bag, List<ChestView> inView)
    {
        var visible = inView.Find(c => c.id == memory.id && math.all(AIBody.TileOf(c.pos) == memory.tile));
        if (visible == null || memory.openedUnix == 0)
            return memory.openedUnix == 0 || memory.free > 0 || bag.Exists(x => MayStackStored(server, player, memory, x));
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return false;
        var actual = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        return bag.Exists(x => x.slot >= 0 && x.slot < actual.Length && actual[x.slot].objectID == x.id &&
            AIInventory.HasStoreRoom(server, visible.entity, actual[x.slot]));
    }
public static bool HasStorePrepAlternative(World server, Entity player, AIObservation o, AIGoal g)
    {
        if (g == null || !g.IsReal || g.kind != GoalKind.Store || AIChestAreas.GoalChest(g.where, out _)) return false;
        try
        {
            var bag = Storable(server, player, g.item);
            if (bag.Count == 0) return false;
            float3 pos = o != null ? o.pos : AIBody.Pos(server, player);
            bool baseWords = AIInventory.IsBaseWhere(g.where);
            if (StoreAwayFromBase(g, pos))
            {
                if (BaseStand(server, player, out int2 stand) && AIBrain.CanUseApproachPlan(AIBrain.PlanC(server, player, stand, out _)))
                    return true;
                return false;
            }
            ObjectID ci = ChestItem(server, player);
            if (ci == ObjectID.None) return false;
            AIBody.InventoryCounts(server, player).TryGetValue(ci, out int haveChest);
            var inView = ChestsInView(server, player);
            bool baseRoom = BaseRoomForStore(server, player, bag, g.where, () => StoreRoomChests(g.where).Exists(m2 => !AIChestWay.Of(m2.tile).NoWay && MayStoreKnownChest(server, player, m2, bag, inView)));
            if (baseRoom) return false;
            if (!AIShare.ChestPrepPlaceOk(server, player, ci)) return false;
            if (haveChest > 0)
            {
                var pp = AIBasePlanPlace.ProbePlanSlot(server, player, ci);
                if (pp.Handled) return pp.CanActNow || pp.RouteSteps >= 0 || pp.Waiting;
                var boundary = baseWords ? StoreSpotTiles(AIBody.TileOf(pos), AIPlaceSpot.SearchR + 3, InMainBase) : null;
                var opts = AIPlaceSpot.Candidates(server, player, ci, "상자 놓기", "", true, out _, out _, false, null, false, null, false, boundary, baseWords ? "본 기지 범위" : null);
                if (opts.Count > 0) return true;
            }
            if (AITestSwitches.ChestSortActive && AIChestSort.ChestFrom(haveChest, true, StoredChestKnown(ci)) == AIChestSort.FromChest)
            {
                foreach (var c in KnownChests())
                {
                    if (!StoredChestOk(c, ci)) continue;
                    if (InViewChest(inView, c)) return true;
                    var stands = AIInventory.ChestStands(server, player, c, out _);
                    if (AIBrain.CanUseApproachPlan(AIApproach.FirstCached(server, player, stands, out _, out _))) return true;
                }
            }
            return false;
        }
        catch { return false; }
    }
public static bool TestStoredChestKnown;
public static bool TestStoreAwayFromBase;
public static System.Func<int2, TunnelPlan> TestPlanC;
private static bool StorableKind(World w,ObjectID id,int variation)=>AIBase.StorableKind(w,id,variation);
private static ObjectID ChestItem(World w,Entity p)=>ObjectID.Chest;
private static List<AIBase.ChestMem> BaseChests()=>new();
private static List<AIBase.ChestMem> StoreRoomChests(string where)=>BaseChests();
private static bool BaseRoomForStore(World w,Entity p,List<(int slot, ObjectID id, int amount)> storable,string where,System.Func<bool> legacyRoom)=>legacyRoom();
private static bool StoredChestKnown(ObjectID ci)=>TestStoredChestKnown;
private static bool StoreAwayFromBase(AIGoal g,float3 pos)=>TestStoreAwayFromBase;
private static bool BaseStand(World w,Entity p,out int2 stand){stand=default;return TestStoreAwayFromBase;}
private static List<ChestView> ChestsInView(World w,Entity p)=>AIBase.ChestsInView(w,p);
private static List<ChestMem> KnownChests()=>AIBase.KnownChests();
private static bool StoredChestOk(ChestMem c,ObjectID ci)=>c.items.TryGetValue(ci,out int n)&&n>0;
private static bool InViewChest(List<ChestView> inView,ChestMem c)=>inView.Exists(x=>math.all(AIBody.TileOf(x.pos)==c.tile)&&x.id==c.id);
private static List<int2> StoreSpotTiles(int2 c,int r,System.Func<int2,bool> inBase)=>null;
private static bool InMainBase(int2 tile)=>AIBase.InMainBase(tile);
private sealed class PlanSlotProbe { public bool Handled, CanActNow, Waiting; public int RouteSteps = -1; }
private static class AIBasePlanPlace { public static PlanSlotProbe ProbePlanSlot(World w,Entity p,ObjectID ci)=>new(); }
private static class AIPlaceSpot { public const int SearchR=6; public static List<AICandidate> Candidates(World w,Entity p,ObjectID item,string head,string why,bool prog,out string w1,out string w2,bool b1,object area,bool areaOnly,object hold,bool plan,List<int2> boundary,string label){w1="";w2="";return new();} }
}
public static partial class AIBrain {public static AIGoal Goal=>AIGoals.Goal;internal static bool CraftScriptGive(AIGoal g)=>AIPlanner.SalvagingGoal(g);internal static TunnelPlan PlanC(World w,Entity p,int2 t,out string why){why="";return ReviewBase.TestPlanC!=null?ReviewBase.TestPlanC(t):null;}}
public class StoreSkill : AISkill
{
    private readonly Entity _chest;
    private readonly ObjectID _filter;
    private readonly AIWalkStep _walk = new AIWalkStep();
    private bool _opened;
    private float _doneSendingAt = -1f;
    private int _sent, _sentSlot = -1;   // _sent: the requests that moved something (the one not looked at yet too); _sentSlot: its bag slot (-1: none)
    private ContainedObjectsBuffer _sentItem;
    private Unity.NetCode.NetworkTick _sentTick;
    private readonly HashSet<int> _stuck = new HashSet<int>();   // slots a processed request took nothing from
    private string _stopWhy = "", _stopWhyShape = "";
    private Dictionary<ObjectID, int> _before;
    private int2 _tile;
    public StoreSkill(Entity chest, ObjectID filter) { Name = "상자에 넣기"; _chest = chest; _filter = filter; string rawKey = "store:" + chest.Index; SetWorkKey(rawKey, FailureWorkKeyFact.Named(rawKey, "store:#")); }

    public override bool Start(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        if (!em.Exists(_chest) || !em.HasBuffer<ContainedObjectsBuffer>(_chest)) { Status = SkillStatus.Failed; Reason = "상자가 없음"; return false; }
        if (AIBase.Storable(server, player, _filter).Count == 0) { Status = SkillStatus.Failed; Reason = "가방에 넣을 것이 없음"; return false; }
        _before = AIBody.InventoryCounts(server, player);
        float3 cp = em.GetComponentData<LocalTransform>(_chest).Position;
        _tile = AIBody.TileOf(cp);
        Facts.Add($"chest at ({cp.x:F1},{cp.z:F1}); storable {AIBase.StorableText(AIBase.Storable(server, player, _filter))}");
        if (math.distance(AIBody.Pos(server, player).xz, cp.xz) > AIBase.ChestReach)
            _walk.Start(server, player, AIBody.TileOf(cp), AIBase.ChestReach - 0.4f, now);
        return true;
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        if (!em.Exists(_chest) || !em.HasBuffer<ContainedObjectsBuffer>(_chest)) { AIBase.Forget(_tile, "gone while storing"); return Finish(_sent > 0 ? SkillStatus.Done : SkillStatus.Failed, SummaryFact(server, player, "상자가 사라짐", "상자가 사라짐")); }
        float3 cp = em.GetComponentData<LocalTransform>(_chest).Position;
        if (_walk.Active)
        {
            var st = _walk.Step(server, player, now, out var walkIn, arriveNow: math.distance(AIBody.Pos(server, player).xz, cp.xz) <= AIBase.ChestReach, holdSlot: -1);
            if (st == WalkStatus.Failed) return FinishWalkFail(_walk, "상자로 가지 못함: ");
            if (st == WalkStatus.Arrived) _walk.Stop();
            else return walkIn;
        }
        if (!_opened)
        {
            _opened = true;
            var m = AIBase.NoteOpened(server, _chest);
            if (m == null) return Finish(SkillStatus.Failed, "상자로 열어 볼 수 없음");
            AIPlayerSpikeMod.Log($"SKILL 상자에 넣기: opened chest {AIBase.ChestText(m, AIBody.Pos(server, player))}");
        }
        if (_doneSendingAt < 0f)
        {
            if (_sentSlot >= 0)
            {
                if (!AICraft.UIActionSettled(server, player, _sentTick)) return new BodyInput { face = AIBody.DirTo(AIBody.Pos(server, player), cp.xz), slot = -1 };
                if (AIInventory.Read(server, player, _sentSlot, out var left) && AIInventory.Identity(left, _sentItem) && AIInventory.Quantity(left) == AIInventory.Quantity(_sentItem)) { _stuck.Add(_sentSlot); _sent--; }
                _sentSlot = -1;
            }
            var bag = AIBase.Storable(server, player, _filter);
            var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
            int pick = -1, to = -1, n = 0;
            foreach (var x in bag)
            {
                if (_stuck.Contains(x.slot)) continue;
                to = AIInventory.Destination(server, _chest, buf[x.slot], false, out int room);
                if (to >= 0) { pick = x.slot; n = math.min(x.amount, room); break; }
            }
            if (pick < 0)
            {
                string why = _stuck.Count > 0 ? "더 옮겨지지 않음" : "상자에 자리가 없음";
                _stopWhy = bag.Count == 0 ? "넣을 것을 모두 넣음" : $"{why}(남은 것 {AIBase.StorableText(bag)})";
                _stopWhyShape = bag.Count == 0 ? "넣을 것을 모두 넣음" : $"{why}(남은 것 {AIBase.StorableShape(bag)})";
                _doneSendingAt = now;
            }
            else
            {
                var inv = em.GetBuffer<InventoryBuffer>(_chest, true);
                int end = inv[0].startIndex + inv[0].size;
                _sentItem = buf[pick];
                if (!AICraft.QueueInventoryChange(server, player, Create.MoveAmount(player, pick, _chest, to, end, n, false), out _sentTick, out string why))
                    return Finish(SkillStatus.Failed, $"옮기기 요청을 넣지 못함({why})");
                AIPlayerSpikeMod.Log($"SKILL 상자에 넣기: move slot {pick} {_sentItem.objectID} x{n} into the chest slot {to} (MoveAmount)");
                _sent++; _sentSlot = pick;
                if (_sent > 60) ObserveOnce("store-count", "60칸 넘게 옮김. 넣을 것을 다 넣거나 상자에 자리가 없을 때까지 이어 감");
            }
            return new BodyInput { face = AIBody.DirTo(AIBody.Pos(server, player), cp.xz), slot = -1 };
        }
        // the last move takes a tick or two to land
        if (now - _doneSendingAt < 0.5f) return BodyInput.Idle;
        AIBase.NoteOpened(server, _chest);
        if (_sent == 0) return Finish(SkillStatus.Failed, SummaryFact(server, player, _stopWhy, _stopWhyShape));
        return Finish(SkillStatus.Done, Summary(server, player, _stopWhy));
    }

    private string Summary(World server, Entity player, string why) => $"{why} · 가방 {AIBody.InventoryDiff(_before ?? new Dictionary<ObjectID, int>(), AIBody.InventoryCounts(server, player))}";
    private FailureReasonFact SummaryFact(World server, Entity player, string why, string whyShape)
    {
        string text = Summary(server, player, why);
        return new FailureReasonFact(text, string.IsNullOrEmpty(whyShape) ? (why ?? "") : whyShape, text, null, false);
    }

    public override string Progress(World server, Entity player) => _walk.Active ? "상자로 가는 중" : $"{_sent}칸 넣음";
    public override void Cleanup(World server) { _walk.Stop(); }
}
public class TakeSkill : AISkill
{
    private readonly Entity _chest;
    private readonly ObjectID _item;
    private readonly int _amount;
    private readonly AIWalkStep _walk = new AIWalkStep();
    private bool _sent;
    private bool _pendingNoted;
    private float _sentAt;
    private string _postedRun = "";
    private int _expect, _bagBeforeSend, _chestBeforeSend;   // _expect: the number the posted requests move
    private Unity.NetCode.NetworkTick _tick = Unity.NetCode.NetworkTick.Invalid;   // the last posted request
    private Dictionary<ObjectID, int> _invBefore;
    private int2 _tile;
    internal int PreRecordedWayId = -1;
    internal int Asked => _amount;
    internal int Received { get; private set; }
    public TakeSkill(Entity chest, ObjectID item, int amount) { Name = "상자에서 꺼내기"; _chest = chest; _item = item; _amount = math.max(1, amount); string rawKey = $"take:{chest.Index}:{item}"; SetWorkKey(rawKey, FailureWorkKeyFact.Named(rawKey, $"take:#:{item}")); }

    public override bool Start(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        if (!em.Exists(_chest) || !em.HasBuffer<ContainedObjectsBuffer>(_chest)) { Status = SkillStatus.Failed; Reason = "상자가 없음"; return false; }
        _invBefore = AIBody.InventoryCounts(server, player);
        _invBefore.TryGetValue(_item, out int before);
        float3 cp = em.GetComponentData<LocalTransform>(_chest).Position;
        _tile = AIBody.TileOf(cp);
        Facts.Add($"take {_item} x{_amount} from chest at ({cp.x:F1},{cp.z:F1}); bag had {before}");
        if (math.distance(AIBody.Pos(server, player).xz, cp.xz) > AIBase.ChestReach)
        {
            ObjectID chestId = em.HasComponent<ObjectDataCD>(_chest) ? em.GetComponentData<ObjectDataCD>(_chest).objectID : ObjectID.None;
            var stands = AICraft.StandTilesFor(server, player, new AIMemory.Station { id = chestId, tile = _tile });
            if (InventorySkill.TryPickFastStand(server, player, stands, cp, out int2 walkStand))
                _walk.Start(server, player, walkStand, InventorySkill.FastChestStandTol, now);
            else
                _walk.Start(server, player, AIBody.TileOf(cp), AIBase.ChestReach - 0.4f, now);
        }
        return true;
    }

    public override BodyInput Tick(World server, Entity player, float now)
    {
        var em = server.EntityManager;
        if (!em.Exists(_chest) || !em.HasBuffer<ContainedObjectsBuffer>(_chest)) { AIBase.Forget(_tile, "gone while taking"); return Finish(SkillStatus.Failed, "상자가 사라짐"); }
        float3 cp = em.GetComponentData<LocalTransform>(_chest).Position;
        if (_walk.Active)
        {
            var st = _walk.Step(server, player, now, out var walkIn, arriveNow: math.distance(AIBody.Pos(server, player).xz, cp.xz) <= AIBase.ChestReach, holdSlot: -1);
            if (st == WalkStatus.Failed) { PreRecordedWayId = AIBase.StoredTakeNoRoute(server, _item, _tile, _walk.Words("상자로 가지 못함: "), _walk.FailCode, Key); return FinishWalkFail(_walk, "상자로 가지 못함: "); }
            if (st == WalkStatus.Arrived) _walk.Stop();
            else return walkIn;
        }
        if (!_sent)
        {
            float reachDist = math.distance(AIBody.Pos(server, player).xz, cp.xz);
            if (reachDist > AIBase.ChestReach)
            {
                string reachWhy = $"상자 ({_tile.x},{_tile.y}) 옆까지 걸었지만 손 닿는 거리({AIBase.ChestReach:0.#}칸) 안에 들지 못함(지금 {reachDist:0.0}칸)";
                string reachShape = "상자 (#,#) 옆까지 걸었지만 손 닿는 거리(#칸) 안에 들지 못함(지금 #칸)";
                var wf = WalkFailWords.Of("", reachWhy, null, null, "", NavFail.None, null, "", reachShape);
                PreRecordedWayId = AIBase.StoredTakeNoRoute(server, _item, _tile, wf, SkillEnd.None, Key);
                NoteWalk(wf);
                return Finish(SkillStatus.Failed, wf.Reason, SkillEnd.None);
            }
            var m = AIBase.NoteOpened(server, _chest);
            if (m == null) return Finish(SkillStatus.Failed, "상자로 열어 볼 수 없음");
            m.items.TryGetValue(_item, out int has);
            if (has <= 0) return Finish(SkillStatus.Failed, FailureReasonFact.Fixed($"열어 보니 상자에 {_item}이(가) 없음({AIBase.ChestText(m, AIBody.Pos(server, player))})", $"열어 보니 상자에 {_item}이(가) 없음({AIBase.ChestShape(m)})", $"({m.tile.x},{m.tile.y})"));
            int out_ = em.HasComponent<CraftingCD>(player) ? em.GetComponentData<CraftingCD>(player).outputSlotIndex : 50;
            var inv = em.GetBuffer<InventoryBuffer>(_chest, true);
            var buf = em.GetBuffer<ContainedObjectsBuffer>(_chest, true);
            int left = _amount;
            for (int i = inv[0].startIndex; i < inv[0].startIndex + inv[0].size && i < buf.Length && left > 0; i++)
            {
                if (buf[i].objectID != _item) continue;
                ObjectInfo info = PugDatabase.GetObjectInfo(_item, buf[i].variation);
                int n = info != null && !info.isStackable ? 1 : math.min(left, buf[i].amount);
                if (!AICraft.QueueInventoryChange(server, player, Create.MoveAmount(_chest, i, player, -1, out_, n, false), out _tick, out string why))
                    return Finish(SkillStatus.Failed, $"옮기기 요청을 넣지 못함: {why}");
                AIPlayerSpikeMod.Log($"SKILL 상자에서 꺼내기: take {_item} x{n} from chest slot {i} (MoveAmount)");
                left -= n;
            }
            _expect = _amount - left;
            AIBody.InventoryCounts(server, player).TryGetValue(_item, out _bagBeforeSend);
            _chestBeforeSend = has;
            _sent = true; _sentAt = now;
            _postedRun = AIExperience.CurrentOpenRunId();
            return BodyInput.Idle;
        }
        var invNow = AIBody.InventoryCounts(server, player);
        invNow.TryGetValue(_item, out int c);
        int got = c - _bagBeforeSend;
        if (got < _expect && !AICraft.UIActionSettled(server, player, _tick))
        {
            if (now - _sentAt > 2f)
            {
                if (!_pendingNoted) { _pendingNoted = true; AIBase.NoteOpened(server, _chest); }
                ObserveOnce("take-pending", $"상자 이동 요청 결과 확인 중: {_item} {got}/{_expect}개. 중복 요청 없이 계속 관측");
            }
            return BodyInput.Idle;
        }
        var opened = AIBase.NoteOpened(server, _chest);
        int chestLeft = -1;   // -1: not read
        if (opened?.items != null) opened.items.TryGetValue(_item, out chestLeft);
        string leftText = chestLeft < 0 ? "남은 수 미확인" : $"남은 수 {chestLeft}";
        Received = math.max(0, got);
        if (got <= 0)
            return Finish(SkillStatus.Failed, FailureReasonFact.Fixed($"꺼내기 요청은 처리됐지만 받은 {_item} 0개(상자에 {leftText} · 가방 빈 칸 {AIBody.BagEmptySlots(server, player)})",
                $"꺼내기 요청은 처리됐지만 받은 {_item} #개(상자에 {(chestLeft < 0 ? leftText : "남은 수 #")} · 가방 빈 칸 #)"));
        if (chestLeft >= 0 && _chestBeforeSend > chestLeft)
            AIExperience.ChestOk(_postedRun, "take", _item == ObjectID.None ? "" : _item.ToString(), opened.tile);
        string shortText = got < _amount ? $"(요청 {_amount}개, 상자에 {leftText})" : "";
        return Finish(SkillStatus.Done, $"상자에서 {_item} {got}개 꺼냄{shortText} · 가방 {AIBody.InventoryDiff(_invBefore, invNow)}");
    }

    public override string Progress(World server, Entity player) => _walk.Active ? "상자로 가는 중" : "꺼내는 중";
    public override void Cleanup(World server) { _walk.Stop(); }
}
