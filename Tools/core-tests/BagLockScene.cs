// Game values for the members SrcCut copies into namespace BagLockScene: the bag rows of a store (AIShare.ReadTidyItems and what it calls),
// the deposits and the carried list under a lock (LockCap, DepositSteps, DeferLock, DeferDeposits, DeferReturnSteps), StoreSlotLacksItem,
// AIPlanner.LockRecheck and LlmStoreItems.
// One member at the main base (0,0) beside an outpost (100,0), one chest that takes everything (NoChest: none).
using System;
using System.Collections.Generic;

namespace BagLockScene
{
    namespace UnityEngine { public static class Time { public static float realtimeSinceStartup = 0f; } }

    public sealed class World { }
    public struct Entity { }
    public struct float3 { public float x, z; }
    public enum ObjectID { None = 0, CookedSoup, CopperBar, CopperSword, WallDirtBlock, Wood }
    public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation, amount; }
    public static class PugTilemap { public enum TileType { none, wall } }
    public sealed class ObjectInfo { public PugTilemap.TileType tileType; }
    public static class PugDatabase
    {
        public static ObjectInfo GetObjectInfo(ObjectID id, int variation) => new ObjectInfo { tileType = id == ObjectID.WallDirtBlock ? PugTilemap.TileType.wall : PugTilemap.TileType.none };
    }
    public static class AIAgent
    {
        public sealed class Member { public string Name = "Claude", Id = "claude"; }
        public static readonly Member Cur = new Member();
    }
    public static class AIPlayerSpikeMod
    {
        public static string WorldIdNow = "w";
        public static readonly List<string> Errors = new List<string>();
        public static void Log(string msg) { }
        public static void LogError(string msg, Exception e) => Errors.Add(msg + ": " + e?.Message);
    }
    public static class AIInventory
    {
        public static readonly List<ContainedObjectsBuffer> Slots = new List<ContainedObjectsBuffer>();
        public static int MainStart(World w, Entity p) => 0;
        public static int MainEnd(World w, Entity p) => Slots.Count;
        public static bool Read(World w, Entity p, int slot, out ContainedObjectsBuffer x) { x = slot >= 0 && slot < Slots.Count ? Slots[slot] : default; return slot >= 0 && slot < Slots.Count; }
        public static int Quantity(ContainedObjectsBuffer x) => x.amount;
        public static int Available(World w, Entity p, ObjectID id) { int n = 0; foreach (var x in Slots) if (x.objectID == id) n += x.amount; return n; }
    }
    public static class AIBrain
    {
        public static bool TryItemPublic(string word, out ObjectID id, out string name) { name = word; return Enum.TryParse(word ?? "", out id) && id != ObjectID.None; }
    }
    public static class AIBase
    {
        public static List<(int slot, ObjectID id, int amount)> Storable(World w, Entity p, ObjectID filter)
        {
            var l = new List<(int slot, ObjectID id, int amount)>();
            for (int i = 0; i < AIInventory.Slots.Count; i++)
            {
                var x = AIInventory.Slots[i];
                if (filter != ObjectID.None ? x.objectID == filter : x.objectID != ObjectID.CookedSoup && x.objectID != ObjectID.CopperSword && AIPlanner.LockKeep(x.objectID.ToString()) == 0) l.Add((i, x.objectID, x.amount));
            }
            return l;
        }
    }
    public static class AIChestAreas
    {
        public static bool NamesChest(string where) => StoreRouteScene.AIChestAreas.NamesChest(where);
        public static string AreaOf(string where) => StoreRouteScene.AIChestAreas.AreaOf(where);
    }
    // the member stands outside every base with a full bag
    public static class AIBody { public static float3 Pos(World w, Entity p) => default; public static int BagEmptySlots(World w, Entity p) => 0; }
    public static class AIChestSortBase { public static bool BaseAt(float x, float z, out ShareBase b) { b = default; return false; } }
    public static class AIBasePlan
    {
        public static int Carried(string member, string item) => 0;
        public static int WidenKeep(string member, ObjectID item) => 0;
    }
    public static class AIDigFillDebtBook { public static bool Ready = true; public static bool EnsureWorld(string world, float now) => Ready; }
    public static class AITunnel { public sealed class MaterialPlans : IDisposable { public void Dispose() { } } }

    public static partial class AIShare
    {
        private sealed class Mine
        {
            public readonly World Server = new World(); public readonly Entity Player = default; public readonly float X = 0f, Y = 0f; public readonly bool Placed = true;
            public readonly HashSet<string> Said = new HashSet<string>(StringComparer.Ordinal);
            public readonly ShareDepositState Deposits = new ShareDepositState();
        }
        private static Mine M = new Mine();
        private static long NowMs => 1000;
        internal static ShareRegistry Registry = new ShareRegistry();
        internal static DeferBook _defer = new DeferBook();
        private static bool _deferDirty;
        internal static int DeferSaves;
        private static readonly Dictionary<string, long> _deferCountAt = new Dictionary<string, long>(StringComparer.Ordinal);
        private static readonly Dictionary<string, long> _deferBackAt = new Dictionary<string, long>(StringComparer.Ordinal);
        private static bool DeferActive => true;
        private static ExpandResult StoreRouteExpand(World w, Entity p, PlanStep st, int moved, out StoreAsk ask)
        {
            ask = null; var r = new ExpandResult();
            r.Steps.Add(new RouteStep { Item = st.Item, Count = st.Count, X = 1, Y = 1 });
            return r;
        }
        private static void DeferLoad() { }
        private static void DeferSave() { DeferSaves++; _deferDirty = false; }
        internal static List<ShareBase> SharedBases() => new List<ShareBase> { new ShareBase("base", true, 0, 0), new ShareBase("tile:100,0", false, 100, 0) };
        private static ChestSortScope ScopeOfBase(ShareBase b) => b.Main ? ChestSortScope.Full : ChestSortScope.CapOnly;
        private static ShareKind KindOn(World w, ObjectID id) => id == ObjectID.CopperSword ? ShareKind.Tool : id == ObjectID.CookedSoup ? ShareKind.Food : id == ObjectID.WallDirtBlock ? ShareKind.Block : ShareKind.Material;
        private static ShareChestSpot DepositChestInInternal(World w, Entity p, ObjectID item, float x, float y, ShareBase b, AITunnel.MaterialPlans materialPlans = null) { ChestLooks++; return NoChest ? null : new ShareChestSpot { Key = "chest:1,1", X = 1, Y = 1 }; }
        internal static bool NoChest;
        internal static int ChestLooks;
        private static int DepositRoom(ShareChestSpot spot, ObjectID item) => AIShareClaims.RoomUnknown;

        internal static void Reset()
        {
            M = new Mine(); Registry = new ShareRegistry(); _defer = new DeferBook(); _deferCountAt.Clear(); _deferBackAt.Clear(); DeferSaves = 0; NoChest = false; ChestLooks = 0;
            AIInventory.Slots.Clear(); AIPlayerSpikeMod.Errors.Clear(); AIDigFillDebtBook.Ready = true;
            AIPlanner.Locks = new AIBagLock(); AIPlanner.Passed.Clear(); AIPlanner.Events.Clear(); AIPlanner.S = new AIPlanner.State();
        }
        // what a store of the bag puts in now
        internal static string Tidy()
        {
            var items = ReadTidyItems(new World(), default, new TidyBagNeeds(null, null, null), keepCarried: true, keepWiden: true);
            return string.Join(",", AIShareRules.TidyPlan(items, null).ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.KeepFrom(AIInventory.Available(null, default, (ObjectID)Enum.Parse(typeof(ObjectID), x.Item)))}"));
        }
        // what goes into the main base's chests first when the bag is full on the way
        internal static string Return() => string.Join(",", DeferReturnSteps(new World(), default, false, null).ConvertAll(s => s.Text));
        internal static string Deposits(bool carried = false) => string.Join(",", DepositSteps(true, carried).ConvertAll(s => s.Text));
    }

    public static partial class AIPlanner
    {
        internal sealed class State { public readonly AIPlanQueue Plan = new AIPlanQueue(); }
        internal static State S = new State();
        private static class GoalSource { public static bool IsLlm(string source) => (source ?? "").StartsWith("llm"); }
        internal static AIBagLock Locks = new AIBagLock();
        internal static readonly List<string> Passed = new List<string>(), Events = new List<string>();
        internal static int LockKeep(string item) => Locks.KeepOf(item);
        internal static long AddEventRecord(EventRecord draft, bool force = true) { Events.Add(AIReportEvents.RenderEvent(draft, 0, 0)); return Events.Count; }
        private static void RoutePass(World w, Entity p, PlanStep st, string why) => Passed.Add(st.Text + " | " + why);
        // the start check of a step put in as kind: "pass", or the step as it starts
        internal static string Recheck(PlanStep st, string kind) => LockRecheck(new World(), default, st, kind) ? "pass" : st.Text;
    }
}
