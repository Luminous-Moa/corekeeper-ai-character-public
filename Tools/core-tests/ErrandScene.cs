// 상자-후보-기지밖 F1 (2026-11-26, 사용자 결정 "그 관문을 치우자"): the stand-ins the cut AIInventoryMenu.ScriptChestErrand runs on (with the
// real AIInventory.OwnsGoal · GoalChestWhere · IsBaseWhere and AIChestAreas.GoalChest · IsArea; srccut/SrcCut.cs → obj/srccut.g.cs,
// namespace ErrandScene), and the scene: a bag of storable things, a base chest Ck far off and a remembered chest outside every base
// close by. A bare store ('보관' with item · count · keep · slot · where all empty) gets an errand row (before F1: none — the first line
// returned null); with chest sorting on it is never the outside chest; a store naming a chest / an area is as asked; a take as before.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace ErrandScene
{
    public enum ObjectID { None = 0, CopperOre = 1, Wood = 2, Torch = 3, WoodenChest = 4 }
    public sealed class World { }
    public struct Entity { public int Id; public static readonly Entity Null; public static bool operator ==(Entity a, Entity b) => a.Id == b.Id; public static bool operator !=(Entity a, Entity b) => a.Id != b.Id; public override bool Equals(object o) => o is Entity e && e.Id == Id; public override int GetHashCode() => Id; }
    // 보관base-통합: the member's tile (the cut StoreAwayFromBase)
    public static class AIBody { public static int2 TileOf(float3 p) => new int2((int)math.round(p.x), (int)math.round(p.z)); }
    public sealed class AIObservation { public float3 pos; }
    public sealed class AICandidate { public string key; public int2 tile; public ObjectID item; }
    public sealed class AIGoal { public GoalKind kind; public ObjectID item = ObjectID.None; public int count, keep = -1, slot = -1; public string where = ""; public bool byCode; }
    public static class AIGoals { public static AIGoal Goal = new AIGoal(); }
    public static class AITestSwitches { public static bool ChestSortActive; }
    public static partial class AIBase
    {
        static bool IsChestItem(World server, ObjectID id) => id == ObjectID.WoodenChest;   // for the cut BaseRoomForStore
        public sealed class ChestMem { public int id; public int2 tile; public bool full; public long openedUnix = 1; public HashSet<ObjectID> takeRows = new HashSet<ObjectID>(); }
        public static readonly List<ChestMem> Known = new List<ChestMem>();
        public static readonly HashSet<int2> BaseTiles = new HashSet<int2>();
        public static readonly List<(int slot, ObjectID id, int amount)> Bag = new List<(int, ObjectID, int)>();
        public static List<ChestMem> KnownChests() => new List<ChestMem>(Known);
        public static List<(int slot, ObjectID id, int amount)> Storable(World w, Entity p, ObjectID filter) => Bag.FindAll(x => filter == ObjectID.None || x.id == filter);
        internal static bool InWorldBase(int2 tile) => BaseTiles.Contains(tile);
        // 기지 선택: the tiles of each picked base (AIBasePick where → its chest tiles; the real one asks AIWorldBaseSet.InPickedBase)
        public static readonly Dictionary<string, HashSet<int2>> PickTiles = new Dictionary<string, HashSet<int2>>();
        internal static bool InPickedBase(string where, int2 tile) => where != null && PickTiles.TryGetValue(where, out var s) && s.Contains(tile);
        // 기지 선택 base 범위: every world base's chests (the real one: Bases().InBases over the memory) — the old count's set
        public static List<ChestMem> BaseChests() => Known.FindAll(c => BaseTiles.Contains(c.tile));
        // 보관base-통합: standing at the core point (the real one: within HomeArrive of the base point) — the take's gate (the cut AtBaseFor)
        public static bool AtCore;
        public static bool ArrivedAtBase(World w, Entity p, out float d) { d = AtCore ? 0f : 30f; return AtCore; }
    }
    // the failure memory's order of a chest (AIWayLayer.Memory.ChestRank: 0 no record, 1 a walk failed there, 2 a way not found)
    public static class AIWayLayer { public static class Memory { public static readonly Dictionary<int2, int> Rank = new Dictionary<int2, int>(); public static int ChestRank(int2 t) => Rank.TryGetValue(t, out int r) ? r : 0; } }
    public static class AIShare
    {
        public static bool RolesDecide; public static readonly Dictionary<ObjectID, int2> RoleChest = new Dictionary<ObjectID, int2>();
        // the tiles of a sorted base (its table Live, roles made): no 'any chest' store into them (AIShare.PrepStoreOk — off: always true)
        public static readonly HashSet<int2> SortedTiles = new HashSet<int2>();
        public static bool PrepStoreOk(World server, int x, int y) => !(AITestSwitches.ChestSortActive && SortedTiles.Contains(new int2(x, y)));
        public static bool StoreRoledChests(World world, Entity player, List<ObjectID> items, out List<(AIBase.ChestMem m, ObjectID it)> picks, ChestBlocks blocks = null)
        {
            picks = new List<(AIBase.ChestMem, ObjectID)>();
            if (!AITestSwitches.ChestSortActive || !RolesDecide) return false;
            foreach (var it in items)
                if (RoleChest.TryGetValue(it, out var t)) { var m = AIBase.Known.Find(c => math.all(c.tile == t)); if (m != null) picks.Add((m, it)); }
            return true;
        }
        // 상자-후보-기지밖 ⑥: the main base's roles (the base I stand in not deciding) — MainRolesDecide: the main base sorted, its table Live
        public static bool MainRolesDecide; public static readonly Dictionary<ObjectID, int2> MainRoleChest = new Dictionary<ObjectID, int2>();
        public static int MainCalls;   // 검수 사소 1: how often the main-base step was asked (a named area must not ask it)
        public static bool StoreRoledChestsMain(World world, Entity player, List<ObjectID> items, out List<(AIBase.ChestMem m, ObjectID it)> picks, ChestBlocks blocks = null)
        {
            MainCalls++;
            picks = new List<(AIBase.ChestMem, ObjectID)>();
            if (!AITestSwitches.ChestSortActive || !MainRolesDecide) return false;
            foreach (var it in items)
                if (MainRoleChest.TryGetValue(it, out var t)) { var m = AIBase.Known.Find(c => math.all(c.tile == t)); if (m != null) picks.Add((m, it)); }
            return true;
        }
        // a store naming an area: its base's roles decide (AreaRolesDecide) — the first chest inside the area with room
        public static bool AreaRolesDecide;
        public static bool StoreRoledChestsFor(World world, Entity player, string where, List<ObjectID> items, out List<(AIBase.ChestMem m, ObjectID it)> picks, ChestBlocks blocks = null)
        {
            string area = where != null && where.StartsWith("base:area:", StringComparison.Ordinal) ? where.Substring(5) : where;
            if (!AIChestAreas.IsArea(area)) return AIInventory.IsBaseWhere(where) ? StoreRoledChestsMain(world, player, items, out picks, blocks) : StoreRoledChests(world, player, items, out picks, blocks);
            picks = new List<(AIBase.ChestMem, ObjectID)>();
            if (!AITestSwitches.ChestSortActive || !AreaRolesDecide) return false;
            var m = AIBase.Known.Find(c => AIChestAreas.Holds(area, c.tile) && !c.full);
            if (m != null) foreach (var it in items) picks.Add((m, it));
            return true;
        }
        public static List<ShareBase> SharedBases()
        {
            var l = new List<ShareBase>();
            foreach (var t in AIBase.BaseTiles)
            {
                bool main = t.x == -82 && t.y == 32;
                l.Add(new ShareBase(main ? "base" : $"tile:{t.x},{t.y}", main, t.x, t.y));
            }
            return l;
        }
    }
    public static partial class AIInventory
    {
        public static readonly HashSet<int2> CoreSide = new HashSet<int2>();
        public static readonly HashSet<int2> VisibleTiles = new HashSet<int2>();
        internal static Func<long, int2, bool> JustLookedAt;
        internal static HashSet<int2> VisibleChestTiles(World world, Entity player) => new HashSet<int2>(VisibleTiles);
        static bool BaseTableTake(AIBase.ChestMem chest, ObjectID takeItem) => false;
        internal static bool BaseChestContext(World world, Entity player, int2 tile) => CoreSide.Contains(tile);
        static bool InArea(string area, AIBase.ChestMem chest) => AIChestAreas.Holds(area, chest.tile);
        internal static Entity MenuVisibleChest(World world, Entity player, AIBase.ChestMem m) => m != null && VisibleTiles.Contains(m.tile) ? new Entity { Id = m.id } : Entity.Null;
        internal static int MovedForGoal(AIGoal goal) => 0;
    }
    public static partial class AIChestAreas { }
    public static partial class AIInventoryMenu
    {
        private static int2? _nextPreferredChestTile;
        static bool Readable(World world, Entity player) => true;
        // Only the leaf responses are fixtures. The extracted ChestErrandCore decides scope and routing.
        static AICandidate ChestErrand(World world, Entity player, AIObservation observation, string currentKey, AIGoal g, AIBase.ChestMem memory, ObjectID item = ObjectID.None, ChestBlocks blocks = null)
            => ChestErrandCore(world, player, observation, currentKey, g, memory, item, false, blocks);
        static AICandidate TakeRow(World w, Entity player, string key, AIBase.ChestMem m, ObjectID item, int want, int moved,
            bool allowUnopened, ChestBlocks blocks, out ChestBlock block, int slot = -1, bool exactSlot = false)
        {
            block = null;
            return m.takeRows.Contains(item) ? Row(m, item, "take") : null;
        }
        static AICandidate StoreRow(World w, Entity player, string key, AIBase.ChestMem m, ObjectID item, int slot,
            int left, int keep, bool confirmedOnly, ChestBlocks blocks, out ChestBlock block)
        {
            block = null;
            return m.full ? null : Row(m, item, "store");
        }
        static AICandidate Row(AIBase.ChestMem m, ObjectID item, string op)
            => new AICandidate { key = $"errand_{op} {m.tile.x},{m.tile.y} {item}", tile = m.tile, item = item };
    }

    internal static class ErrandTests
    {
        static void C(bool ok, string what) => Program.Check(ok, what);
        static readonly int2 Ck = new int2(-82, 32), Outside = new int2(-30, 5), Outpost = new int2(40, 40);

        static void Reset(bool sortOn, bool rolesDecide)
        {
            AITestSwitches.ChestSortActive = sortOn; AIShare.RolesDecide = rolesDecide; AIShare.RoleChest.Clear(); AIShare.SortedTiles.Clear(); AIShare.MainRolesDecide = false; AIShare.MainRoleChest.Clear(); AIShare.AreaRolesDecide = false;
            AIBase.Known.Clear(); AIBase.BaseTiles.Clear(); AIBase.Bag.Clear(); AIBase.PickTiles.Clear(); AIInventory.CoreSide.Clear(); AIInventory.VisibleTiles.Clear(); AIInventory.JustLookedAt = null;
            AIBase.Known.Add(new AIBase.ChestMem { id = 1, tile = Ck });                                          // the base chest, far
            AIBase.Known.Add(new AIBase.ChestMem { id = 2, tile = Outside, takeRows = { ObjectID.CopperOre } });   // outside every base, near
            AIBase.BaseTiles.Add(Ck);
            AIBase.Bag.Add((10, ObjectID.CopperOre, 20)); AIBase.Bag.Add((11, ObjectID.Wood, 15)); AIBase.Bag.Add((12, ObjectID.Torch, 5));
        }
        static AICandidate Run(AIGoal g) { AIGoals.Goal = g; return AIInventoryMenu.ScriptChestErrand(new World(), new Entity(), new AIObservation { pos = new float3(-25, 0, 5) }, ""); }
        static AIGoal Bare() => new AIGoal { kind = GoalKind.Store };

        internal static void Run()
        {
            // 0. OwnsGoal itself is as it was: a bare store is not the bag module's (only ScriptChestErrand's first line changed)
            C(!AIInventory.OwnsGoal(Bare()) && AIInventory.OwnsGoal(new AIGoal { kind = GoalKind.Store, where = "base" }) && AIInventory.OwnsGoal(new AIGoal { kind = GoalKind.Take }),
                "F1-0 OwnsGoal unchanged: a bare store is not owned, a store with where and every take are");
            // 1. sorting off: the bare store gets an errand (before F1: null at the first line) — the nearest known chest, as the old chest order
            Reset(false, false);
            var r = Run(Bare());
            C(r != null && r.key.StartsWith("errand_store ", StringComparison.Ordinal), "F1-1 off: a bare store gets an errand row (was null: '넣을 상자 없음' / a walk) — " + (r?.key ?? "null"));
            C(r != null && math.all(r.tile == Outside) && r.item == ObjectID.CopperOre, "F1-1 off: every known chest as before (the nearest, the bag's first storable item)");
            // OS2 · CT-G1 (이동 재구축 3c-3): the failure memory's order before the nearest — a walk failed lately at the near chest: the far one
            // first; the near one is not left out (alone it is still tried)
            AIWayLayer.Memory.Rank[Outside] = 1; var ro = Run(Bare());
            AIBase.Known.RemoveAll(m => math.all(m.tile == Ck)); var alone = Run(Bare()); AIWayLayer.Memory.Rank.Clear();
            C(ro != null && math.all(ro.tile == Ck) && alone != null && math.all(alone.tile == Outside), "OS2 the failure memory orders the chests (a walk failed at the near one: the far one first), never leaves one out — " + (ro?.key ?? "null") + " / " + (alone?.key ?? "null"));
            // 2. sorting on, the roles not deciding (not sorted / table not Live): never the chest outside every base, the base chest instead
            Reset(true, false);
            r = Run(Bare());
            C(r != null && math.all(r.tile == Ck), "F1-2 on, roles not deciding: the bare store's errand goes to the base chest Ck, not the nearer outside chest — " + (r?.key ?? "null"));
            AIBase.BaseTiles.Add(Outpost); AIBase.Known.Add(new AIBase.ChestMem { id = 3, tile = Outpost });
            r = Run(Bare());
            C(r != null && !math.all(r.tile == Outside), "F1-2 on: an outpost counts as a base (its chest may be picked), the outside chest still not");
            // only the outside chest known: no errand (no walk out there)
            Reset(true, false); AIBase.Known.RemoveAll(m => math.all(m.tile == Ck));
            C(Run(Bare()) == null, "F1-2 on, only an outside chest known: no errand (the bare store does not walk outside the bases)");
            C(Run(new AIGoal { kind = GoalKind.Store, where = "base" }) == null, "F1-2 on, where=base: the outside chest not offered either");
            // 3. sorting on, the roles deciding: each item's role chest, the first one with an errand
            Reset(true, true); AIShare.RoleChest[ObjectID.Wood] = Ck;
            r = Run(Bare());
            C(r != null && math.all(r.tile == Ck) && r.item == ObjectID.Wood, "F1-3 on, roles deciding: the role chest of a storable item (Wood → Ck) — " + (r?.key ?? "null"));
            AIShare.RoleChest.Clear();
            C(Run(Bare()) == null, "F1-3 on, roles deciding, no role chest takes anything: no row (no nearest-chest fallback, 3-7)");
            // 4. a store naming a chest / an area is as asked (outside chests too)
            Reset(true, false);
            r = Run(new AIGoal { kind = GoalKind.Store, where = "chest:" + Outside.x + "," + Outside.y });
            C(r != null && math.all(r.tile == Outside), "F1-4 on, where=chest:x,y outside every base (no item): that chest as asked");
            r = Run(new AIGoal { kind = GoalKind.Store, where = "area:-30,5,10" });
            C(r != null && math.all(r.tile == Outside), "F1-4 on, where=area:…: not filtered (the nearest known chest, as before)");
            // 5. nothing storable: no row; a full base chest: no row (on)
            Reset(true, false); AIBase.Bag.Clear();
            C(Run(Bare()) == null, "F1-5 a bare store with nothing storable: no row");
            Reset(true, false); AIBase.Known.Find(m => math.all(m.tile == Ck)).full = true;
            C(Run(Bare()) == null, "F1-5 on, the base chest full and only an outside chest else: no row (not the outside chest)");
            // 6. default take (where omitted) uses active scope only; explicit chest/area/base still reaches outside chests
            Reset(true, false);
            C(Run(new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre }) == null,
                "F1-6a default take without where skips out-of-view non-base chest");
            C(Run(new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, where = "null" }) == null,
                "F1-6b default take with where=\"null\" skips out-of-view non-base chest");
            r = Run(new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre, where = "area:-30,5,10" });
            C(r != null && r.key.StartsWith("errand_take ", StringComparison.Ordinal) && math.all(r.tile == Outside),
                "F1-6c explicit area take still reaches out-of-view outside chest");
            AIInventory.VisibleTiles.Add(Outside);
            r = Run(new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre });
            C(r != null && r.key.StartsWith("errand_take ", StringComparison.Ordinal) && math.all(r.tile == Outside),
                "F1-6d default take includes outside chest while in view");
            AIInventory.VisibleTiles.Clear();
            AIInventory.JustLookedAt = (unix, t) => math.all(t == Outside);
            r = Run(new AIGoal { kind = GoalKind.Take, item = ObjectID.CopperOre });
            C(r != null && r.key.StartsWith("errand_take ", StringComparison.Ordinal) && math.all(r.tile == Outside),
                "F1-6e default take includes outside chest while just looked");
            AIInventory.JustLookedAt = null;
            C(Run(new AIGoal { kind = GoalKind.Take }) == null, "F1-6f a take naming no item: no row");
            // 7. another goal kind: none
            C(Run(new AIGoal { kind = GoalKind.Give, item = ObjectID.Wood }) == null && Run(new AIGoal { kind = GoalKind.None }) == null, "F1-7 a give / no goal: no row");

            // 8. (F1 검수 사소 2) sorting on, the roles not deciding where the AI stands: no 'any chest' errand into a sorted base's chest
            // (AIShare.PrepStoreOk, as Candidates' loops) — an unsorted outpost's chest instead; a store naming an area the same
            Reset(true, false); AIShare.SortedTiles.Add(Ck);
            C(Run(Bare()) == null, "F1-8 on, the base chest Ck in a sorted base (roles not deciding here): a bare store gets no 'any chest' errand into it");
            AIBase.BaseTiles.Add(Outpost); AIBase.Known.Add(new AIBase.ChestMem { id = 3, tile = Outpost });
            r = Run(Bare());
            C(r != null && math.all(r.tile == Outpost), "F1-8 on: the unsorted outpost's chest instead of the sorted base's Ck — " + (r?.key ?? "null"));
            AIBase.Known.RemoveAll(m => math.all(m.tile == Outpost) || math.all(m.tile == Outside));
            r = Run(new AIGoal { kind = GoalKind.Store, where = "area:-82,32,10" });
            var one = Run(new AIGoal { kind = GoalKind.Store, where = "chest:-82,32" });
            C(r == null && one != null && math.all(one.tile == Ck), "F1-8 on, where=area:…: no 'any chest' errand into the sorted base's chest either; the chest itself named: as asked");
            Reset(false, false); AIShare.SortedTiles.Add(Ck); AIBase.Known.RemoveAll(m => math.all(m.tile == Outside));
            r = Run(Bare());
            C(r != null && math.all(r.tile == Ck), "F1-8 off: no sorted-base filter (as before)");

            // 9. (F1 검수 중요 1) AIBase.BaseRoomForStore as it is: 'a base chest has room' for the take / place / make lines
            var bag = new List<(int slot, ObjectID id, int amount)> { (10, ObjectID.CopperOre, 20), (11, ObjectID.Wood, 15) };
            bool Room(string where, bool old) => AIBase.BaseRoomForStore(new World(), new Entity(), bag, where, () => old);
            Reset(true, true);   // on, the roles deciding, no role chest takes CopperOre or Wood
            C(!Room("", true) && !Room(null, true), "F1-9 on, roles deciding, no role chest takes the bag's things: no room for a store naming no place (the old count's true not used)");
            C(Room("chest:-30,5", true) && !Room("chest:-30,5", false), "F1-9 on, roles deciding, where=chest:x,y: the old count (its place is the one asked — no chest placed / made at base for it)");
            C(Room("area:-30,5,10", true) && !Room("area:-30,5,10", false), "F1-9 on, roles deciding, where=area:…: the old count");
            AIShare.RoleChest[ObjectID.Wood] = Ck;
            C(Room("", false), "F1-9 on, roles deciding, a role chest takes Wood: room (whatever the old count)");
            C(!Room("chest:-30,5", false), "F1-9 on, a role chest takes Wood but where=chest:x,y: still the old count (false here)");
            Reset(false, true); AIShare.RoleChest[ObjectID.Wood] = Ck;
            C(Room("", true) && !Room("", false) && !Room("chest:-30,5", false), "F1-9 off: the old count always");
            Reset(true, true);
            var chestsOnly = new List<(int slot, ObjectID id, int amount)> { (12, ObjectID.WoodenChest, 1) };
            C(AIBase.BaseRoomForStore(new World(), new Entity(), chestsOnly, "", () => true) && !AIBase.BaseRoomForStore(new World(), new Entity(), chestsOnly, "", () => false),
                "F1-9 on, only chest items to put: the old count (they are placed, not put)");

            // 10. (⑥ 사용자 결정 "본 기지로 가게 고쳐줘") sorting on, standing in an unsorted outpost (roles not deciding here) whose chest is
            // full, the main base sorted (Ck, its roles deciding): the bare store's errand goes to the main base's role chest
            void Outpost6(bool outpostFull)
            {
                Reset(true, false); AIShare.SortedTiles.Add(Ck); AIShare.MainRolesDecide = true;
                AIBase.Known.RemoveAll(m => math.all(m.tile == Outside));
                AIBase.BaseTiles.Add(Outpost); AIBase.Known.Add(new AIBase.ChestMem { id = 3, tile = Outpost, full = outpostFull });
            }
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            r = Run(Bare());
            C(r != null && math.all(r.tile == Ck) && r.item == ObjectID.Wood, "F1-10 on, the unsorted outpost's chest full: the main base's role chest (Wood → Ck) — " + (r?.key ?? "null"));
            C(Room("", false) && Room("base", false), "F1-10 on, roles not deciding here, a main-base role chest takes Wood: room (no chest placed / made at the outpost)");
            Outpost6(false); AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            r = Run(Bare());
            C(r != null && math.all(r.tile == Outpost), "F1-10 on, the outpost's chest has room: it first (the main base only after) — " + (r?.key ?? "null"));
            Outpost6(true);
            C(Run(Bare()) == null, "F1-10 on, the outpost full and no main-base role chest takes anything: no row ('넣을 상자 없음' as before)");
            C(!Room("", false) && Room("", true), "F1-10 on, no main-base role chest takes anything: the old count");
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck; AIBase.Known.Find(m => math.all(m.tile == Ck)).full = true;
            C(Run(Bare()) == null, "F1-10 on, the main base's role chest full too: no row");
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            C(Run(new AIGoal { kind = GoalKind.Store, where = "chest:" + Outpost.x + "," + Outpost.y }) == null, "F1-10 on, where=chest:x,y (the full outpost chest): that chest only, no main-base fallback");
            // where=area: the main-base step adds nothing to it
            var withMain = Run(new AIGoal { kind = GoalKind.Store, where = "area:40,40,4" });
            AIShare.MainRolesDecide = false;
            var noMain = Run(new AIGoal { kind = GoalKind.Store, where = "area:40,40,4" });
            AIShare.MainRolesDecide = true;
            C((withMain?.key ?? "null") == (noMain?.key ?? "null"), "F1-10 on, where=area:…: no main-base step (the same row with or without the main base's roles) — " + (withMain?.key ?? "null"));
            // 검수 사소 1: every chest the loop sees full, so a wrong main-base step would be reached — a named area never asks it
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck; AIBase.Known.ForEach(m => m.full = true);
            AIShare.MainCalls = 0; var areaFull = Run(new AIGoal { kind = GoalKind.Store, where = "area:40,40,4" });
            C(areaFull == null && AIShare.MainCalls == 0, "F1-10 on, where=area:…, every chest full: no row and the main-base step never asked — calls " + AIShare.MainCalls);
            AIShare.MainCalls = 0; Run(Bare());
            C(AIShare.MainCalls > 0, "F1-10 on, a bare store, every chest full: the main-base step asked (the area check above can fail) — calls " + AIShare.MainCalls);
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            C(!Room("chest:40,40", false) && !Room("area:40,40,4", false), "F1-10 on, a named place: the old count (no main-base room)");
            // T5a an area of a sorted base, its roles deciding: a chest inside the area only; none there takes it → no row, though another has room
            Reset(true, true); AIShare.SortedTiles.Add(Ck); AIShare.AreaRolesDecide = true;
            var beside = new int2(-79, 32); AIBase.BaseTiles.Add(beside); AIBase.Known.Insert(0, new AIBase.ChestMem { id = 6, tile = beside });
            foreach (var it in new[] { ObjectID.CopperOre, ObjectID.Wood, ObjectID.Torch }) { AIShare.RoleChest[it] = beside; AIShare.MainRoleChest[it] = beside; }
            AIShare.MainRolesDecide = true; AIShare.MainCalls = 0;
            r = Run(new AIGoal { kind = GoalKind.Store, where = "area:-82,32,2" });
            AIBase.Known.Find(m => math.all(m.tile == Ck)).full = true;
            var areaNone = Run(new AIGoal { kind = GoalKind.Store, where = "area:-82,32,2" });
            C(r != null && math.all(r.tile == Ck) && areaNone == null && AIShare.MainCalls == 0, "T5a on, where=area:…, its roles deciding: the chest inside the area; full → no row, not the role chest outside it — " + (r?.key ?? "null") + " / " + (areaNone?.key ?? "null"));
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            // 검수 중요 1: the old count first — room there: the main-base pick not asked; none there: asked
            AIShare.MainCalls = 0; C(Room("", true) && AIShare.MainCalls == 0, "F1-10 on, roles not deciding here, the old count has room: true without asking the main base — calls " + AIShare.MainCalls);
            AIShare.MainCalls = 0; C(Room("", false) && AIShare.MainCalls == 1, "F1-10 on, the old count has none: the main base asked once and takes Wood — calls " + AIShare.MainCalls);
            Outpost6(true); AIShare.MainRoleChest[ObjectID.Wood] = Ck; AITestSwitches.ChestSortActive = false;
            r = Run(Bare());
            C(r != null && math.all(r.tile == Ck), "F1-10 off: every known chest as before (the full outpost skipped, Ck the next) — " + (r?.key ?? "null"));
            C(!Room("", false), "F1-10 off: the old count always");

            RunPick();
        }

        // 기지 선택 (2026-11-26, 사용자 결정 "기지를 선택할 수 있게 해줘" · 꺼내기도 "같이 하자"): where base:main / base:tile:x,y — that
        // base's chests only, no other base after, no chest prepared for it
        static readonly string PickOutpost = AIBasePick.Outpost(Outpost.x, Outpost.y);
        static void PickScene(bool sortOn)
        {
            Reset(sortOn, false); AIBase.Known.Find(m => math.all(m.tile == Outside)).takeRows.Clear();
            AIBase.BaseTiles.Add(Outpost); AIBase.Known.Add(new AIBase.ChestMem { id = 3, tile = Outpost });
            AIBase.PickTiles[AIBasePick.Main] = new HashSet<int2> { Ck };
            AIBase.PickTiles[PickOutpost] = new HashSet<int2> { Outpost };
        }
        static AIGoal Pick(string where, GoalKind kind = GoalKind.Store, ObjectID item = ObjectID.None) => new AIGoal { kind = kind, where = where, item = item };
        static void RunPick()
        {
            // the Ck base chest is far, the outside chest near (the bare store's nearest), the outpost chest between
            PickScene(true);
            var r = Run(Pick(PickOutpost));
            C(r != null && math.all(r.tile == Outpost), "BP-1 on, store where=base:tile (outpost): the outpost's chest — " + (r?.key ?? "null"));
            r = Run(Pick(AIBasePick.Main));
            C(r != null && math.all(r.tile == Ck), "BP-1 on, store where=base:main (roles not deciding): the main base's chest, not the nearer outpost / outside — " + (r?.key ?? "null"));
            PickScene(false);
            r = Run(Pick(AIBasePick.Main));
            C(r != null && math.all(r.tile == Ck), "BP-1 off, store where=base:main: the main base's chest (not the nearest known chest) — " + (r?.key ?? "null"));
            // the picked base full: no other base (not the main base's role chest, not the outside chest)
            PickScene(true); AIShare.MainRolesDecide = true; AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            AIBase.Known.Find(m => math.all(m.tile == Outpost)).full = true;
            C(Run(Pick(PickOutpost)) == null, "BP-2 on, the picked outpost full: no row (no main-base role chest after, no other chest) — the step ends blocked");
            PickScene(false); AIBase.Known.Find(m => math.all(m.tile == Ck)).full = true;
            C(Run(Pick(AIBasePick.Main)) == null, "BP-2 off, the picked main base full: no row (the outpost / outside chests not used)");
            // the main base sorted, its roles deciding: each item's role chest only
            PickScene(true); AIShare.MainRolesDecide = true; AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            r = Run(Pick(AIBasePick.Main));
            C(r != null && math.all(r.tile == Ck) && r.item == ObjectID.Wood, "BP-3 on, base:main with its roles deciding: the role chest of a storable item (Wood → Ck) — " + (r?.key ?? "null"));
            AIShare.MainRoleChest.Clear(); AIBase.PickTiles[AIBasePick.Main].Add(new int2(-80, 30)); AIBase.Known.Add(new AIBase.ChestMem { id = 4, tile = new int2(-80, 30) });
            C(Run(Pick(AIBasePick.Main)) == null, "BP-3 on, base:main, roles deciding and no role chest takes anything: no row (no 'any chest' of the main base)");
            AIShare.MainRolesDecide = false;
            r = Run(Pick(AIBasePick.Main));
            C(r != null && AIBase.PickTiles[AIBasePick.Main].Contains(r.tile), "BP-3 on, base:main, its roles not deciding (table not Live): a main-base chest — " + (r?.key ?? "null"));
            // an item store into the picked base: the item only
            PickScene(true);
            r = Run(Pick(PickOutpost, GoalKind.Store, ObjectID.Torch));
            C(r != null && math.all(r.tile == Outpost) && r.item == ObjectID.Torch, "BP-4 on, store Torch where=base:tile: the outpost's chest, Torch — " + (r?.key ?? "null"));
            // a take: the picked base's chests that hold the item
            PickScene(true); AIBase.Known.Find(m => math.all(m.tile == Outside)).takeRows.Add(ObjectID.CopperOre);
            C(Run(Pick(PickOutpost, GoalKind.Take, ObjectID.CopperOre)) == null, "BP-5 take CopperOre where=base:tile, only the outside chest holds it: no row (no other base / outside chest)");
            AIBase.Known.Find(m => math.all(m.tile == Ck)).takeRows.Add(ObjectID.CopperOre);
            C(Run(Pick(PickOutpost, GoalKind.Take, ObjectID.CopperOre)) == null, "BP-5 take where=base:tile, the main base holds it: still no row (not the main base)");
            r = Run(Pick(AIBasePick.Main, GoalKind.Take, ObjectID.CopperOre));
            C(r != null && r.key.StartsWith("errand_take ", StringComparison.Ordinal) && math.all(r.tile == Ck), "BP-5 take where=base:main: the main base chest that holds it, not the nearer outside one — " + (r?.key ?? "null"));
            // no chest is prepared for a picked base (the take / place / make lines off: BaseRoomForStore counts it as room)
            var bag = new List<(int slot, ObjectID id, int amount)> { (10, ObjectID.CopperOre, 20) };
            PickScene(true); AIShare.RolesDecide = true;
            C(AIBase.BaseRoomForStore(new World(), new Entity(), bag, AIBasePick.Main, () => false) && AIBase.BaseRoomForStore(new World(), new Entity(), bag, PickOutpost, () => false),
                "BP-6 on, a picked base: 'room' whatever the counts (no chest taken / placed / made for it)");
            AITestSwitches.ChestSortActive = false;
            C(AIBase.BaseRoomForStore(new World(), new Entity(), bag, PickOutpost, () => false) && !AIBase.BaseRoomForStore(new World(), new Entity(), bag, "", () => false),
                "BP-6 off, a picked base: 'room' too; no pick: the old count as before");
            // the other where forms are as before (not picks)
            PickScene(true);
            r = Run(Pick("base"));
            C(r != null && !math.all(r.tile == Outside), "BP-7 on, where=base: as before (the base chests, not a pick) — " + (r?.key ?? "null"));

            // 검수 중요 1: AIBase.Candidates' store in view / walk to a remembered chest (AIBase.StoreChestFor, the real filter) — a picked
            // base's chests only, so its chests full or with no way give no walk to another base or outside ('다른 기지로 넘기지 않음')
            bool Offer(string where, int2 tile, bool sortOn)
            {
                var g = Pick(where); var m = AIBase.Known.Find(c => math.all(c.tile == tile));
                bool named = sortOn && AIChestSort.StoreNamesPlace(g.where, AIInventory.IsBaseWhere(g.where));
                return AIBase.StoreChestFor(new World(), g, m, sortOn, named);
            }
            PickScene(true);
            C(Offer(AIBasePick.Main, Ck, true) && !Offer(AIBasePick.Main, Outside, true) && !Offer(AIBasePick.Main, Outpost, true),
                "BP-8 on, store where=base:main: the walk / store-in-view filter offers the main base's chest only (not the outside chest base:main's 'named place' let through, not the outpost)");
            C(Offer(PickOutpost, Outpost, true) && !Offer(PickOutpost, Ck, true) && !Offer(PickOutpost, Outside, true), "BP-8 on, store where=base:tile: the outpost's chest only");
            PickScene(false);
            C(Offer(AIBasePick.Main, Ck, false) && !Offer(AIBasePick.Main, Outside, false) && !Offer(AIBasePick.Main, Outpost, false), "BP-8 off, store where=base:main: the main base's chest only (off let every chest through before)");
            C(Offer("", Outside, false) && Offer("", Outpost, false), "BP-8 off, no pick: every chest as before");
            // 기지 선택 base 범위 (재검수 중요 B): where=base is the main base — the walk / store-in-view filter offers no outpost chest (it
            // offered every chest before, and the walk went where the goal never counts)
            C(Offer("base", Ck, false) && !Offer("base", Outpost, false) && !Offer("base", Outside, false), "BP-8 off, store where=base: the main base's chest only (no outpost / outside walk)");
            PickScene(true);
            C(Offer("base", Ck, true) && !Offer("base", Outpost, true) && !Offer("base", Outside, true), "BP-8 on, store where=base: the main base's chest only (base reads as a named place on, which let every chest through)");
            PickScene(true);
            C(!Offer("", Outside, true) && Offer("", Outpost, true) && Offer("chest:" + Outside.x + "," + Outside.y, Outside, true), "BP-8 on, no pick: no chest outside every base unless a place is named (상자-후보-기지밖 A as before)");
            AIShare.SortedTiles.Add(Ck);
            C(!Offer("", Ck, true) && !Offer(AIBasePick.Main, Ck, true), "BP-8 on, a chest of the sorted base: no 'any chest' line (K5 3-7 as before)");

            // 검수 사소 3: an outpost overlapping the sorted main base — base:tile does not put things into the main base's chest past its roles
            PickScene(true); AIBase.PickTiles[PickOutpost].Add(Ck); AIShare.SortedTiles.Add(Ck);
            AIBase.Known.Find(m => math.all(m.tile == Outpost)).full = true;
            C(Run(Pick(PickOutpost)) == null, "BP-9 on, the picked outpost full, the overlapped sorted main-base chest: no row (no 'any chest' into the sorted base)");
            AIBase.Known.Find(m => math.all(m.tile == Ck)).takeRows.Add(ObjectID.CopperOre);
            r = Run(Pick(PickOutpost, GoalKind.Take, ObjectID.CopperOre));
            C(r != null && math.all(r.tile == Ck), "BP-9 take where=base:tile from the overlapped chest: as before (only a store keeps out of the sorted base) — " + (r?.key ?? "null"));
            AITestSwitches.ChestSortActive = false;
            r = Run(Pick(PickOutpost));
            C(r != null && math.all(r.tile == Ck), "BP-9 off: the overlapped chest is the outpost's too (no sorted base) — " + (r?.key ?? "null"));

            RunBaseWord();
        }

        // 기지 선택 base 통일 (2026-11-26, 사용자 결정 "llm이 지정 안하고 기지라고만 하면 코어쪽 우선"): a store where=base is the main base
        // (its roles / its chests), not the base I stand in — standing in an unsorted outpost whose chest OutNear is the nearest with room
        static readonly int2 OutNear = new int2(-18, 5);   // 7 from the AI at (-25,5): nearer than every base chest, farther than the outside one
        static void BaseWordScene(bool sortOn)
        {
            PickScene(sortOn);
            AIBase.BaseTiles.Add(OutNear); AIBase.Known.Add(new AIBase.ChestMem { id = 5, tile = OutNear }); AIBase.PickTiles[PickOutpost].Add(OutNear);
        }
        static void RunBaseWord()
        {
            // on, no roles deciding anywhere: base → the main base's chest Ck; none → the outpost's nearer chest (as before)
            BaseWordScene(true);
            var r = Run(Pick("base"));
            C(r != null && math.all(r.tile == Ck), "BU-1 on, roles not deciding, standing at an outpost with room: where=base goes to the main base's chest, not the outpost's — " + (r?.key ?? "null"));
            r = Run(Bare());
            C(r != null && math.all(r.tile == OutNear), "BU-1 on, where none: the outpost's chest first (as before) — " + (r?.key ?? "null"));
            // on, the outpost's roles deciding (Wood → OutNear) and the main base's (Wood → Ck): base → the main base's role chest
            BaseWordScene(true); AIShare.RolesDecide = true; AIShare.RoleChest[ObjectID.Wood] = OutNear; AIShare.MainRolesDecide = true; AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            r = Run(Pick("base"));
            C(r != null && math.all(r.tile == Ck) && r.item == ObjectID.Wood, "BU-2 on, roles deciding: where=base takes the main base's role chest (Wood → Ck), not the base I stand in — " + (r?.key ?? "null"));
            r = Run(Bare());
            C(r != null && math.all(r.tile == OutNear), "BU-2 on, where none: the roles of the base I stand in (as before) — " + (r?.key ?? "null"));
            // off: base → the main base's chest, not the nearest known chest
            BaseWordScene(false);
            r = Run(Pick("base"));
            C(r != null && math.all(r.tile == Ck), "BU-3 off: where=base goes to the main base's chest, not the nearest known one — " + (r?.key ?? "null"));
            r = Run(Bare());
            C(r != null && math.all(r.tile == Outside), "BU-3 off, where none: the nearest known chest (as before) — " + (r?.key ?? "null"));
            // the main base's chest full: no row (no outpost chest after; the base store's take / place / make lines as before)
            BaseWordScene(true); AIBase.Known.Find(m => math.all(m.tile == Ck)).full = true; AIShare.MainCalls = 0;
            C(Run(Pick("base")) == null, "BU-4 on, the main base's chest full: where=base gets no row (not the outpost's chest, no ⑥ step)");
            // BaseRoomForStore: base reads the main base's roles; not deciding there → the old count
            var bag = new List<(int slot, ObjectID id, int amount)> { (10, ObjectID.CopperOre, 20), (11, ObjectID.Wood, 15) };
            bool Room(string where, bool old) => AIBase.BaseRoomForStore(new World(), new Entity(), bag, where, () => old);
            BaseWordScene(true); AIShare.RolesDecide = true; AIShare.RoleChest[ObjectID.Wood] = OutNear;
            C(!Room("base", false) && Room("base", true) && Room("", false), "BU-5 on, the outpost's roles take Wood, the main base's not deciding: where=base is the old count (not the outpost's roles); none: the outpost's roles (as before)");
            AIShare.MainRolesDecide = true; AIShare.MainRoleChest[ObjectID.Wood] = Ck;
            C(Room("base", false), "BU-5 on, the main base's role chest takes Wood: where=base has room");
            AIShare.MainRoleChest.Clear();
            C(!Room("base", true), "BU-5 on, the main base's roles deciding, none takes the bag: where=base no room (the old count's true not used)");

            // 기지 선택 base 범위 (재검수 중요 A): the row is one the game offers — the scene's ChestErrand asks the real ChestWhere. Ck is in the
            // main base and far from the core (CoreSide empty: not the chest in reach at the core); where=base still gets Ck's row
            BaseWordScene(true);
            r = Run(Pick("base"));
            C(r != null && math.all(r.tile == Ck), "BU-6 on, at an outpost, the main base's chest far from the core: where=base gets its row (ChestWhere counts it) — " + (r?.key ?? "null"));
            BaseWordScene(false);
            r = Run(Pick("base"));
            C(r != null && math.all(r.tile == Ck), "BU-6 off: the same — " + (r?.key ?? "null"));
            var ckMem = AIBase.Known.Find(m => math.all(m.tile == Ck)); var outMem = AIBase.Known.Find(m => math.all(m.tile == OutNear));
            C(AIInventory.ChestWhere(new World(), new Entity(), "base", ckMem, ObjectID.None, true) && !AIInventory.ChestWhere(new World(), new Entity(), "base", outMem, ObjectID.None, true),
                "BU-7 ChestWhere store base: a main-base chest anywhere in it, not an outpost chest");
            C(!AIInventory.ChestWhere(new World(), new Entity(), "base", ckMem, ObjectID.CopperOre, false), "BU-7 ChestWhere take base: the chest in reach at the core only (as before; Ck is not)");
            AIInventory.CoreSide.Add(Ck);
            C(AIInventory.ChestWhere(new World(), new Entity(), "base", ckMem, ObjectID.CopperOre, false), "BU-7 ChestWhere take base: the chest in reach at the core (as before)");
            // 재검수 중요 B: the old count's chests — where=base the main base's only (an outpost chest with room is no main-base room)
            BaseWordScene(true);
            var rc = AIBase.StoreRoomChests("base"); var any = AIBase.StoreRoomChests("");
            C(rc.Exists(m => math.all(m.tile == Ck)) && !rc.Exists(m => math.all(m.tile == OutNear)) && !rc.Exists(m => math.all(m.tile == Outpost)),
                "BU-8 the old count's chests, where=base: the main base's chest only (no outpost chest)");
            C(any.Exists(m => math.all(m.tile == Ck)) && any.Exists(m => math.all(m.tile == OutNear)), "BU-8 the old count's chests, where none: every base's chests (as before)");
            RunStoreBase();
        }

        // 보관base-통합 (2026-11-26, 안 1 "한 곳으로 모으기"): the one gate (AIInventory.AtBaseFor → Core BaseGate), the one chest rule
        // (AIInventory.BaseWhereChest) and AIBase.StoreAwayFromBase, cut as they are; Ck is the main base's chest far from the core
        static void RunStoreBase()
        {
            BaseWordScene(true); AIBase.AtCore = false;
            var w = new World(); var p = new Entity();
            // BS-1 the gate: a store never waits for the core — to list its chests nor to be done; a take lists at the core and completes where its count is met
            C(AIInventory.AtBaseFor(w, p, "base", true) && AIInventory.AtBaseFor(w, p, "base", true, true) && AIInventory.AtBaseFor(w, p, "base:area:-90,30,16", true, true),
                "BS-1 store base away from the core: the gate open (list and done) — no walk to the core point, done where its chests took it");
            C(!AIInventory.AtBaseFor(w, p, "base", false) && AIInventory.AtBaseFor(w, p, "base", false, true) && AIInventory.AtBaseFor(w, p, "", false) && AIInventory.AtBaseFor(w, p, "chest:-82,32", false, true),
                "BS-1 take base away from the core: lists at the core, done where its count is met; where not the base words: open");
            AIBase.AtCore = true;
            C(AIInventory.AtBaseFor(w, p, "base", false) && AIInventory.AtBaseFor(w, p, "base", false, true), "BS-1 take base at the core: open");
            AIBase.AtCore = false;
            // BS-2 the chest rule: a store — the main base's chest far from the core yes, an outpost's no; a take — only in reach at the core
            var store = new AIGoal { kind = GoalKind.Store, where = "base" }; var take = new AIGoal { kind = GoalKind.Take, where = "base", item = ObjectID.Wood };
            C(AIInventory.BaseWhereChest(w, p, store, Ck) && !AIInventory.BaseWhereChest(w, p, store, OutNear) && !AIInventory.BaseWhereChest(w, p, store, Outside),
                "BS-2 store base chest: the main base's far chest, not the outpost's or one outside");
            C(!AIInventory.BaseWhereChest(w, p, take, Ck), "BS-2 take base chest: not a far main-base chest (in reach at the core only, as before)");
            AIInventory.CoreSide.Add(Ck);
            C(AIInventory.BaseWhereChest(w, p, take, Ck) && AIInventory.BaseWhereChest(w, p, store, Ck), "BS-2 the chest in reach at the core: a take's and a store's");
            AIInventory.CoreSide.Clear();
            // BS-3 outside the main base (the home walk / the place line): a base-words store at the outpost yes, inside the main base no
            float3 atOutpost = new float3(OutNear.x, 0, OutNear.y), atCk = new float3(Ck.x, 0, Ck.y);
            C(AIBase.StoreAwayFromBase(store, atOutpost) && !AIBase.StoreAwayFromBase(store, atCk),
                "BS-3 store base: away at the outpost (walk home, no chest placed there), not inside the main base far from the core (no core walk, a chest may be placed)");
            C(!AIBase.StoreAwayFromBase(new AIGoal { kind = GoalKind.Store }, atOutpost) && !AIBase.StoreAwayFromBase(take, atOutpost) && !AIBase.StoreAwayFromBase(new AIGoal { kind = GoalKind.Store, where = "chest:-82,32" }, atOutpost),
                "BS-3 a store naming no place, a take, a named chest: never 'away' here (as before)");
            // BS-4 a store with a count: none left — no row (3차 검수 E)
            C(AIBaseStockTake.ErrandStoreLeft(10, 10) == 0 && AIBaseStockTake.ErrandStoreLeft(10, 12) == 0 && AIBaseStockTake.ErrandStoreLeft(10, 3) == 7 && AIBaseStockTake.ErrandStoreLeft(0, 5) == -1,
                "BS-4 store count met: no errand row (10/10, 12/10 → 0), the rest otherwise (3/10 → 7), no count: no limit (-1)");
            // BS-5 the wiring: every caller asks the one gate / the one chest rule (AILife's match, the candidates, the chest path)
            string inv = BagTidyTests.Src("AIInventory.cs"), life = BagTidyTests.Src("AILife.cs"), bas = BagTidyTests.Src("AIBase.cs"), menu = BagTidyTests.Src("AIInventoryMenu.cs"), sort = BagTidyTests.Src("AIShare.ChestSort.cs");
            C(inv.Contains("if (!AtBaseFor(world, player, g.where, g.kind == GoalKind.Store))") && !inv.Contains("IsBaseWhere(g.where) && !AIBase.ArrivedAtBase(world, player, out _)")
              && inv.Contains("if (g.kind == GoalKind.Store) return \"본 기지 범위 안에 지금 넣을 수 있는 상자/슬롯이 없음\";"),
                "BS-5 ChestCandidates ask AtBaseFor (a store's base gate wherever I stand); the stall words");
            C(life.Contains("AIInventory.BaseWhereChest(S.World, S.Player, g, new int2(x,y))") && life.Contains("AIInventory.BaseWhereChest(S.World, S.Player, g, t)") && !life.Contains("AIInventory.BaseChestContext("),
                "BS-5 AILife's base match (base, base:area): the producer's one chest rule (a far main-base chest matches a store base goal)");
            C(bas.Contains("(g.kind == GoalKind.Store && StoreAwayFromBase(g, pos) && bd > HomeArrive)") && bas.Contains("if (!AIInventory.AtBaseFor(server, player, g.where, true)) continue;")
              && bas.Contains("bool placeHere = !StoreAwayFromBase(g, pos);") && bas.Contains("&& placeHere && !BaseRoom()   // 보관base-통합 A10")
              && bas.Contains("!AIInventory.BaseWhereChest(server, Entity.Null, true, g.where, m.tile)) return false;") && !bas.Contains("if (g.where == \"base\" && !atBase) continue;")
              && menu.Contains("if (baseWord) chests = chests.FindAll(m => AIInventory.BaseWhereChest(world, player, true, g.where, m.tile));")
              && menu.Contains("int moved = AIInventory.MovedForGoal(g);")
              && menu.Contains("int left = AIBaseStockTake.ErrandStoreLeft(g.count, moved);\n        if (left == 0) return null;")
              && sort.Contains("if (!(AIInventory.IsBaseWhere(where) && StoreBase(server, player, where, out b))) b = StandingBase(p.x, p.z);"),
                "BS-5 AIBase's home walk / visible row / place lines, StoreChestFor, the chest errand and the met count, the make-a-chest base (StoreBase)");

            // 보관base-통합 검수 사소 3: a base area keeps to its area in the one chest rule (BaseWhereChest with where) — StoreChestFor and the
            // chest errand too. Ck2 is a second main-base chest nearer the AI, outside the area that holds Ck
            BaseWordScene(false);
            var Ck2 = new int2(-60, 10); const string Area = "base:area:-90,25,12";   // x -90..-79, y 25..36: Ck (-82,32) in, Ck2 out
            AIBase.Known.Add(new AIBase.ChestMem { id = 6, tile = Ck2 }); AIBase.BaseTiles.Add(Ck2); AIBase.PickTiles[AIBasePick.Main].Add(Ck2);
            C(AIInventory.BaseWhereChest(w, p, true, Area, Ck) && !AIInventory.BaseWhereChest(w, p, true, Area, Ck2) && AIInventory.BaseWhereChest(w, p, true, "base", Ck2),
                "BS-6 the chest rule with where: base:area keeps to its area (Ck in, Ck2 out), base takes every main-base chest");
            var areaStore = new AIGoal { kind = GoalKind.Store, where = Area };
            C(AIBase.StoreChestFor(new World(), areaStore, AIBase.Known.Find(m => math.all(m.tile == Ck)), false, false) && !AIBase.StoreChestFor(new World(), areaStore, AIBase.Known.Find(m => math.all(m.tile == Ck2)), false, false),
                "BS-6 StoreChestFor (the walk / visible store row) for base:area: the area's chest only");
            var ra = Run(areaStore); var rb = Run(new AIGoal { kind = GoalKind.Store, where = "base" });
            C(ra != null && math.all(ra.tile == Ck) && rb != null && math.all(rb.tile == Ck2),
                "BS-6 the chest errand: base:area goes to the area's chest Ck, not the nearer Ck2 outside it; base goes to the nearer Ck2 — " + (ra?.key ?? "null") + " / " + (rb?.key ?? "null"));
            // 보관base-통합 검수 사소 1: the place line's boundary — the tiles round me the range rule takes (the real InMainBase here)
            var spot = AIBase.StoreSpotTiles(Ck, 2, AIBase.InMainBase);
            C(spot.Contains(Ck) && !spot.Contains(Ck + new int2(1, 0)) && AIBase.StoreSpotTiles(new int2(0, 0), 2, t => t.x <= 0).Count == 15,
                "BS-7 StoreSpotTiles: only the tiles inside the main base's range (a spot past the range edge is no chest of the goal)");
            // BS-8 the wiring of 사소 1 · 2: the place line's boundary and ChestCandidates keep the sort's rule
            C(bas.Contains("baseWords ? StoreSpotTiles(AIBody.TileOf(pos), AIPlaceSpot.SearchR + 3, InMainBase) : null")
              && inv.Contains("if (g.kind == GoalKind.Store && IsBaseWhere(g.where)) scope = scope.FindAll(memory => AIShare.PrepStoreOk(world, memory.tile.x, memory.tile.y));"),
                "BS-8 the place line's boundary (the main base's range) and ChestCandidates' scope: no 'any chest' store into the sorted base");
        }
    }

    // 기지 선택: the parse, the world base set's membership, the blocked words (Core, no scene)
    internal static class BasePickTests
    {
        static void C(bool ok, string what) => Program.Check(ok, what);
        internal static void Run()
        {
            C(AIBasePick.Parse("base:main", out bool m, out _, out _) && m, "BP-P1 base:main is the main base pick");
            C(AIBasePick.Parse("base:tile:-52,23", out m, out int x, out int y) && !m && x == -52 && y == 23, "BP-P1 base:tile:-52,23 is the outpost pick at (-52,23)");
            C(!AIBasePick.Is("base") && !AIBasePick.Is("base:area:1,2,8") && !AIBasePick.Is("tile:1,2") && !AIBasePick.Is("base:tile:1") && !AIBasePick.Is("base:tile:a,b") && !AIBasePick.Is("") && !AIBasePick.Is(null) && !AIBasePick.Is("chest:1,2"),
                "BP-P1 base · base:area:… · tile:… · chest:… · broken forms are not picks");
            C(AIBasePick.Of(AIWorldBaseSet.MainId, 5, 6) == "base:main" && AIBasePick.Of(AIWorldBaseSet.OutpostId(-52, 23), -52, 23) == "base:tile:-52,23", "BP-P1 the world base ids map to the picks");
            var set = new AIWorldBaseSet(); set.SetMain(10, 10, 1, "host"); set.AddOutpost(-52, 23, 2, "host", out _);
            float r = AIShareRules.BaseChestRadius;
            C(set.InPickedBase(true, 0, 0, 12, 11, r, out bool k) && k && !set.InPickedBase(true, 0, 0, -50, 23, r, out _), "BP-P2 main pick: a tile in the main base, not one in the outpost");
            C(set.InPickedBase(false, -52, 23, -50, 22, r, out k) && k && !set.InPickedBase(false, -52, 23, 12, 11, r, out _), "BP-P2 outpost pick: a tile in that outpost, not one in the main base");
            C(!set.InPickedBase(false, 99, 99, 99, 99, r, out k) && !k, "BP-P2 a pick of no outpost: unknown, nothing in it");
            // 기지 선택 base 범위 (사용자 확인: '본 기지 범위'는 반경을 직접 쓰지 않고 공용 기지 판정): the main base's range judged by the LLM
            // (AIShareBases.Area — base-areas.json, AIBaseArea.ShareArea) answers first; the radius only when there is none. Here the area holds
            // (40,40) far past the radius and leaves out (12,11) inside it — the main pick (AIBase.InMainBase's) follows the area
            var areaBefore = AIShareBases.Area;
            try
            {
                AIShareBases.Area = (b, ax, ay) => b.Main ? (bool?)(ax >= 30 && ax <= 50 && ay >= 30 && ay <= 50) : null;
                C(set.InPickedBase(true, 0, 0, 40, 40, r, out k) && k && !set.InPickedBase(true, 0, 0, 12, 11, r, out _),
                    "BP-P2b main pick with an LLM range: a tile in the range far past the radius is in, a tile in the radius outside the range is out");
                C(set.InPickedBase(false, -52, 23, -50, 22, r, out _), "BP-P2b an outpost (no range of its own): the radius as before");
            }
            finally { AIShareBases.Area = areaBefore; }
            C(set.InPickedBase(true, 0, 0, 12, 11, r, out _) && !set.InPickedBase(true, 0, 0, 40, 40, r, out _), "BP-P2b no range: the radius again");
            // Exercise the same summary used by the brain for picked bases with different failure evidence.
            const string where = "base:tile:-52,23";
            TakeScene.AIBase.Known.Clear();
            TakeScene.AIInventory.HasNamed = false;
            var goal = TakeScene.AIGoals.Goal = new TakeScene.AIGoal { kind = GoalKind.Store, where = where, item = TakeScene.ObjectID.Wood };
            TakeScene.AIBase.Picked = null;
            string gone = TakeScene.TakeNoteCut.Format(new ChestBlocks()).Words;
            TakeScene.AIBase.Picked = where;
            string noChest = TakeScene.TakeNoteCut.Format(new ChestBlocks()).Words;
            TakeScene.AIBase.Known.Add(new TakeScene.AIBase.ChestMem { tile = new int2(-52,23) });
            string noRole = TakeScene.TakeNoteCut.Format(new ChestBlocks { RoleMiss = true }).Words;
            C(gone.Contains("지금 기지가 아님") && noChest.Contains("아는 상자 없음") && noRole.Contains("용도 상자 없음"),
                $"BP-P3b base scope distinguishes gone, no chest and no role: {gone} / {noChest} / {noRole}");
            var facts = new ChestBlocks();
            facts.Note(-52,23,"Wood",-1,-1,0,true,new ChestBlock(StepWhy.NoChestRoom,"넣을 자리 없음"));
            var sw = TakeScene.TakeNoteCut.Format(facts);
            goal.kind = GoalKind.Take;
            facts = new ChestBlocks();
            facts.Note(-52,23,"Wood",0,0,0,true,new ChestBlock(StepWhy.NotInChest,"꺼낼 품목 없음"));
            var tw = TakeScene.TakeNoteCut.Format(facts);
            C(sw.Kind == StepWhy.NoChestRoom && sw.Words.Contains(where) && sw.Words.Contains("다른 기지로 넘기지 않음")
                && tw.Kind == StepWhy.NotInChest && tw.Words.Contains(where) && tw.Words.Contains("다른 기지에서 찾지 않음"),
                $"BP-P3 preserves selected scope and reason: {sw.Words} / {tw.Words}");
            TakeScene.AIBase.Picked = null;
            string d = AIBasePick.Desc(true, 10, 10, 34), od = AIBasePick.Desc(false, -52, 23, 5);
            C(d == "본 기지 (10,10) 34칸" && od == "전초기지 (-52,23) 5칸", "BP-P4 the chest_ids desc of a pick: the base's name, tile and distance — " + d + " | " + od);
            // the words the upper LLM gets: the report lists the picks, the brief says the form and what it does (code and words in step)
            string inv = BagTidyTests.Src("AIInventory.cs"), brief = System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Tools", "ai-bridge", "brief.md"));
            C(inv.Contains("foreach (var b in AIBase.WorldBases()) inv.ChestIds.Add(new StockChestIdRow { Id = AIBasePick.Of(b.id, b.x, b.y), Kind = StockChestIdKind.Base, Main = b.main, X = b.x, Y = b.y, Dist = ")
            && System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.Facts.cs")).Contains("Id = AIBasePick.Of(b.id, b.x, b.y),"), "BP-P5 inventory_actions.chest_ids carries every world base as a pick (base:main, base:tile:x,y)");
            C(brief.Contains("base:main·base:tile:x,y") && brief.Contains("기지 where는 그 기지 상자만 쓰고 부족 시 막힘") && brief.Contains("{\"do\":\"store\",\"where\":\"base:main\"}") && brief.Contains("기지 where는 그 기지 내 한정, 상자 미마련"),
                "BP-P5 brief.md: the base where forms, no other base, no chest prepared, the example");
            // 검수 중요 2: base is the main base in the code (ChestWhere's base context, StoreBase, the home walk) — the brief no longer says
            // 'base … 지금 선 기지부터'; the omitted where is the one that starts at the base I stand in
            C(!brief.Contains("base로 주면 지금 선 기지부터") && brief.Contains("base는 본 기지이며") && brief.Contains("품목 지정 보관에서 where 생략(상자 정리 ON) 시 현재 기지→본 기지·기지 밖 미사용")
                && brief.Contains("본 기지에서 상자·구역을 지목하지 않은 store는 코드가 용도 상자를 고르고, 용도 상자가 가득 차면 [안 씀]을 뺀 다른 상자의 빈칸에 넣는다"),
                "BP-P5 brief.md: base is the main base, the omitted where starts at the base I stand in (sorting on), the role note on the main base");
            // base 통일 (사용자 결정 "기지라고만 하면 코어쪽 우선"): base's main-base chests wherever I stand, and how it differs from base:main
            C(brief.Contains("base는 본 기지이며 자리 없으면 상자 배치·제작 가능") && brief.Contains("기지 where는 그 기지 내 한정, 상자 미마련"),
                "BU-P brief.md: base is the main base wherever I stand (its role chests when sorting), unlike base:main a chest may be prepared");
        }
    }
}
