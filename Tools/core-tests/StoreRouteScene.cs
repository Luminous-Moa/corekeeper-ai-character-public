// Minimal game-API stand-ins for running the real AIShare.ChestSortTeamPrep, StoreRouteExpand, DepositChestIn,
// OwedStoreTurn, StoreRoledChests, and SortFullAt production entry points extracted into namespace StoreRouteScene.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace StoreRouteScene
{
    public sealed class World { }
    public struct Entity { }
    public enum ObjectID { None = 0, CopperOre, Wood, Trophy, CopperHelm, TinSword }
    public struct ContainedObjectsBuffer { public ObjectID objectID; public int amount; }

    public static class AITestSwitches
    {
        public static bool ChestSortActive = true;
    }

    public static class AIAgent
    {
        public sealed class Member { public string Name = "Claude"; }
        public static readonly Member Cur = new Member();
    }

    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Errors = new List<string>();
        public static void LogError(string msg, Exception e) => Errors.Add(msg + ": " + e?.Message);
    }

    public static class AIPlanner
    {
        public static readonly List<string> Events = new List<string>();
        public static long AddEventRecord(EventRecord draft, bool force = true, bool preserveGoalRev = false)
        {
            if (draft != null) Events.Add(AIReportEvents.RenderEvent(draft, 0, 0));
            return Events.Count;
        }
    }

    public static class AIBody
    {
        public static float3 PosValue = float3.zero;
        public static float3 Pos(World w, Entity p) => PosValue;
    }

    public static class AIBrain
    {
        public static bool TryItemPublic(string word, out ObjectID id, out string name)
        {
            name = word;
            return Enum.TryParse(word ?? "", true, out id) && id != ObjectID.None;
        }
    }

    public static class AIGoals
    {
        public static bool TryItemPublic(string word, out ObjectID id, out string name)
            => AIBrain.TryItemPublic(word, out id, out name);
    }

    public static class AITunnel
    {
        internal sealed class MaterialPlans { }
    }

    public static class AIInventory
    {
        public static Dictionary<ObjectID, int> Bag = new Dictionary<ObjectID, int>();
        public static bool IsBaseWhere(string where) => where == "base" || (where != null && where.StartsWith("base:area:", StringComparison.Ordinal));
        public static bool Read(World w, Entity p, int slot, out ContainedObjectsBuffer x) { x = default; return false; }
        public static int Available(World w, Entity p, ObjectID id) => Bag.TryGetValue(id, out int n) ? n : 0;
        public static void ErrandRoute(World w, Entity p, AIBase.ChestMem m, out int steps) { steps = 2; }
        internal static string ErrandRoute(World w, Entity p, AIBase.ChestMem m, out int steps, out string noWayWhy, bool recordFound = true, AITunnel.MaterialPlans materialPlans = null)
        {
            steps = m.NoWay ? -1 : 2;
            noWayWhy = m.NoWay ? "아는 길 없음" : "";
            return m.NoWay ? noWayWhy : "2 steps";
        }
    }

    public static class AIChestAreas
    {
        public static bool IsArea(string where) => false;
        public static bool Parse(string where, out int2 min, out int size) { min = default; size = 0; return false; }
    }

    public static class AIWayLayer
    {
        public static class Memory
        {
            public static Func<int2, int> ChestRankFn;
            public static int ChestRank(int2 tile) => ChestRankFn != null ? ChestRankFn(tile) : 0;
        }
    }

    public static class AIBase
    {
        public sealed class ChestMem
        {
            public int2 tile;
            public long openedUnix = 100;
            public int free;
            public int slots = 18;
            public bool fromTable = true;
            public bool NoWay;
            public readonly Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
        }

        public static readonly List<ChestMem> Known = new List<ChestMem>();
        public static List<ChestMem> KnownChests() => Known;
        public static bool Remembers(ChestMem c) => true;

        public static List<(int slot, ObjectID id, int amount)> Storable(World w, Entity p, ObjectID filter)
        {
            var res = new List<(int, ObjectID, int)>();
            int slot = 0;
            foreach (var kv in AIInventory.Bag)
            {
                if (kv.Value <= 0) continue;
                if (filter != ObjectID.None && kv.Key != filter) continue;
                res.Add((slot++, kv.Key, kv.Value));
            }
            return res;
        }
    }

    public static class AIChestSortBase
    {
        public static int Ver = 1;
        public static int RowsCalls;
        public static List<SortChest> LiveRows = new List<SortChest>();
        public static List<ShareBase> Bases = new List<ShareBase>();

        public static int TableVer() => Ver;
        public static List<SortChest> Rows(string id, out bool live)
        {
            RowsCalls++;
            live = true;
            var copy = new List<SortChest>(LiveRows.Count);
            foreach (var c in LiveRows)
            {
                var cp = new SortChest { Key = c.Key, X = c.X, Y = c.Y, Opened = c.Opened, Live = c.Live, Slots = c.Slots, Free = c.Free };
                foreach (var kv in c.Items) cp.Items[kv.Key] = kv.Value;
                copy.Add(cp);
            }
            return copy;
        }
        public static bool InBase(ShareBase b, float x, float y) => x >= -10 && x <= 10 && y >= -10 && y <= 10;
        public static bool BaseAt(float x, float y, out ShareBase b)
        {
            if (Bases.Count > 0 && InBase(Bases[0], x, y)) { b = Bases[0]; return true; }
            b = default;
            return false;
        }
    }

    public static class AIChestSortFacts
    {
        public static int Group(World w, ObjectID id) => ChestSortTests.GroupOf(id.ToString());
        public static ItemFacts Read(World w, ObjectID id) => new ItemFacts { Name = id.ToString(), Stack = ChestSortTests.StackOf(id.ToString()) };
    }

    public static partial class AIShare
    {
        public sealed class BoardState { public ChestTeamView Sort; }
        public static readonly BoardState Board = new BoardState();
        public static ShareRegistry Registry = new ShareRegistry();
        public static long NowMs = 1000;
        public static Func<World, ShareBase, List<SortChest>, bool, ChestRoleTable> RolesForFn;
        public static List<StoreItem> BagStoreItems = new List<StoreItem>();

        private static List<ShareBase> SharedBases() => AIChestSortBase.Bases;
        private static ChestSortScope ScopeOfBase(ShareBase b) => b.Main ? ChestSortScope.Full : ChestSortScope.CapOnly;
        private static ChestRoleTable RolesFor(World server, ShareBase b, List<SortChest> rows, bool live) => RolesForFn(server, b, rows, live);
        private static int StackOf(ObjectID id) => ChestSortTests.StackOf(id.ToString());
        public static int DepositRoom(ShareChestSpot spot, ObjectID item) => AIShareClaims.Room(spot, StackOf(item));
        private static void LogChest(string key, string line) { }
        private static List<StoreItem> StoreItemsNow(World server, Entity player, StoreAsk ask) => new List<StoreItem>(BagStoreItems);

        public static void Reset(long nowMs, int ver, List<SortChest> rows, Func<World, ShareBase, List<SortChest>, bool, ChestRoleTable> rolesFor)
        {
            RoledDrop();
            _overSaid.Clear();
            Board.Sort = null;
            Registry = new ShareRegistry();
            AIPlayerSpikeMod.Errors.Clear();
            AIPlanner.Events.Clear();
            AIWayLayer.Memory.ChestRankFn = null;
            AITestSwitches.ChestSortActive = true;
            AIBody.PosValue = float3.zero;
            NowMs = nowMs;
            AIChestSortBase.Ver = ver;
            AIChestSortBase.RowsCalls = 0;
            AIChestSortBase.LiveRows = rows;
            AIChestSortBase.Bases = new List<ShareBase> { new ShareBase("main", true, 0, 0) };
            RolesForFn = rolesFor;
            SyncKnownChests(rows);
        }

        public static void UpdateLive(int ver, List<SortChest> rows, Func<World, ShareBase, List<SortChest>, bool, ChestRoleTable> rolesFor)
        {
            AIChestSortBase.Ver = ver;
            AIChestSortBase.LiveRows = rows;
            RolesForFn = rolesFor;
            SyncKnownChests(rows);
        }

        public static void SyncKnownChests(List<SortChest> rows)
        {
            AIBase.Known.Clear();
            foreach (var c in rows)
            {
                var m = new AIBase.ChestMem { tile = new int2(c.X, c.Y), openedUnix = c.Opened ? 100 : 0, free = c.Free, slots = c.Slots };
                foreach (var kv in c.Items)
                    if (Enum.TryParse(kv.Key, out ObjectID id)) m.items[id] = kv.Value;
                AIBase.Known.Add(m);
            }
        }
    }
}
