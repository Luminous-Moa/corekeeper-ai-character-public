// Verbatim method slices extracted from frozen AIBase.cs; supporting calls are stubs.
using Unity.Entities;
using ChestMem = AIBase.ChestMem;
using ChestView = AIBase.ChestView;
using Unity.Mathematics;
public static class ReviewBase {
public static List<(int slot, ObjectID id, int amount)> Storable(World server, Entity player, ObjectID filter)
    {
        var res = new List<(int, ObjectID, int)>();
        var em = server.EntityManager;
        if (!em.HasBuffer<ContainedObjectsBuffer>(player)) return res;
        var buf = em.GetBuffer<ContainedObjectsBuffer>(player, true);
        int end = AIBody.MainEnd(em, player, buf.Length);
        for (int i = 0; i < end; i++)
        {
            var id = buf[i].objectID;
            if (id == ObjectID.None || (filter != ObjectID.None && id != filter)) continue;
            // food stays in the bag unless the store goal names it (보관 Mushroom: put that food away)
            if (filter == ObjectID.None && !StorableKind(server, id, buf[i].variation)) continue;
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
                if (BaseStand(server, player, out int2 stand) && AIBrain.PlanC(server, player, stand, out _) != null)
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
                    AIInventory.ErrandRoute(server, player, c, out int steps, recordFound: false);
                    if (steps >= 0) return true;
                }
            }
            return false;
        }
        catch { return false; }
    }
public static bool TestStoredChestKnown;
private static bool StorableKind(World w,ObjectID id,int variation)=>AIBase.StorableKind(w,id,variation);
private static ObjectID ChestItem(World w,Entity p)=>ObjectID.Chest;
private static List<AIBase.ChestMem> BaseChests()=>new();
private static List<AIBase.ChestMem> StoreRoomChests(string where)=>BaseChests();
private static bool BaseRoomForStore(World w,Entity p,List<(int slot, ObjectID id, int amount)> storable,string where,System.Func<bool> legacyRoom)=>legacyRoom();
private static bool StoredChestKnown(ObjectID ci)=>TestStoredChestKnown;
private static bool StoreAwayFromBase(AIGoal g,float3 pos)=>false;
private static bool BaseStand(World w,Entity p,out int2 stand){stand=default;return false;}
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
public static partial class AIBrain {public static AIGoal Goal=>AIGoals.Goal;internal static bool CraftScriptGive(AIGoal g)=>AIPlanner.SalvagingGoal(g);internal static TunnelPlan PlanC(World w,Entity p,int2 t,out string why){why="";return null;}}
