using System;
using System.Collections.Generic;
using System.IO;

// Minimal stand-ins for running the real AIShare.ChestSort.cs ChestPlaceCheck / Judge / Roles / RolesFor / TakePlacedG
// extracted into namespace ChestSortProbeScene via SrcCut.
namespace ChestSortProbeScene
{
    public sealed class World { }
    public struct Entity { public int Index; }
    public enum ObjectID { None, InventoryChest, CopperOre, Wood }

    public static class UnityEngine
    {
        public static class Application
        {
            public static string persistentDataPath = Path.Combine(Path.GetTempPath(), "ck-chestsort-probe-scene");
        }
    }

    public static class AITestSwitches
    {
        public static bool ChestSortActive;
    }

    public sealed class AIGoal
    {
        public ObjectID item = ObjectID.InventoryChest;
        public int count = 1;
        public string source = "llm:Alice#1";
    }

    public sealed class AIAgent
    {
        public string Name = "Alice";
        public static AIAgent Cur = new AIAgent();
    }

    public static class AIPlayerSpikeMod
    {
        public static string WorldId = "w1";
        public static readonly List<string> Logs = new List<string>();
        public static void Log(string msg) => Logs.Add(msg);
        public static void LogError(string msg, Exception e = null) => Logs.Add("ERR: " + msg);
    }

    public static class AIPlanner
    {
        public sealed class PlanView
        {
            public bool Owns(string src) => false;
            public List<PlanStep> Rest() => null;
        }
        public sealed class StateView { public PlanView Plan = new PlanView(); }
        public static StateView Cur = new StateView();
    }

    public static class AIFrameProf
    {
        private sealed class Dummy : IDisposable { public void Dispose() { } }
        public static IDisposable S(string name) => new Dummy();
    }

    public static class AIRecords
    {
        public static readonly AIRecordWriter Writer = new AIRecordWriter(sync: true);
        public static bool WaitPathResult = true;
        public static bool WaitPath(string path, string what, int timeoutMs = 5000, bool full = false) => WaitPathResult;
    }

    public static class AIChestSortBase
    {
        public static ShareBase Base;
        public static bool HasBase = true;
        public static List<SortChest> RowList = new List<SortChest>();
        public static bool Live = true;

        public static bool BaseAt(float x, float y, out ShareBase b)
        {
            b = Base;
            return HasBase;
        }

        public static List<SortChest> Rows(string baseId, out bool live)
        {
            live = Live;
            return new List<SortChest>(RowList);
        }
    }

    public static partial class AIShare
    {
        private static ChestRoleStore _roles;
        private static string _rolesWorld;
        private static bool _rolesDirty, _rolesMemoryOnly;
        private static long _rolesRetryMs;
        private static readonly Dictionary<string, (int g, long ms)> _placedG = new Dictionary<string, (int g, long ms)>(StringComparer.Ordinal);

        public static long NowMsValue = 1_000_000L;
        public static long UnixValue = 1_700_000_000L;
        public static int SaveRolesCalls;
        public static List<ChestWant> WantList = new List<ChestWant>();

        private static long NowMs => NowMsValue;
        private static long Unix => UnixValue;
        private static string PlacedKey(string baseId, int x, int y) => baseId + "|" + x + "," + y;
        public static string RolesPath(string worldId) => Path.Combine(UnityEngine.Application.persistentDataPath, "AIPlayers", worldId, ChestRoleStore.FileName);

        public static bool IsChestItem(World server, ObjectID id) => id == ObjectID.InventoryChest;

        private static void SaveRoles()
        {
            SaveRolesCalls++;
            _rolesDirty = false;
        }

        private static void MarkNear(List<SortChest> rows) { }

        private static int GroupOfName(World server, string item)
        {
            if (item == "CopperOre") return ChestGroup.Mineral;
            if (item == "Wood") return ChestGroup.Material;
            return 0;
        }

        private static int StackOfName(World server, string item) => 999;

        private static List<ChestWant> WantNow(World server, Entity player, IList<PlanStep> laterSteps, Dictionary<string, int> taken)
            => new List<ChestWant>(WantList);

        private static Dictionary<string, int> PlanTakenNow() => null;

        public static void Reset(string worldId = "w1")
        {
            AITestSwitches.ChestSortActive = true;
            AIAgent.Cur = new AIAgent { Name = "Alice" };
            AIPlayerSpikeMod.WorldId = worldId;
            AIPlayerSpikeMod.Logs.Clear();
            AIChestSortBase.Base = new ShareBase("base", true, 0, 0);
            AIChestSortBase.HasBase = true;
            AIChestSortBase.RowList = new List<SortChest>();
            AIChestSortBase.Live = true;
            _roles = null;
            _rolesWorld = null;
            _rolesDirty = false;
            _rolesMemoryOnly = false;
            _rolesRetryMs = 0;
            AIRecords.WaitPathResult = true;
            _placedG.Clear();
            NowMsValue = 1_000_000L;
            UnixValue = 1_700_000_000L;
            SaveRolesCalls = 0;
            WantList = new List<ChestWant>();
            ChestPlacingBoard.Shared.Clear();
            ChestSkipRepeat.Shared.Clear();
            ChestPassLog.Shared.Clear();
            UnusedWaitBoard.Shared.Clear();
        }

        public static void SeedRoles(string worldId, ChestRoleStore store, bool dirty = false)
        {
            _rolesWorld = worldId;
            _roles = store;
            _rolesDirty = dirty;
            _rolesMemoryOnly = false;
            _rolesRetryMs = 0;
        }

        public static void SeedPlacedG(string baseId, int x, int y, int group)
            => _placedG[PlacedKey(baseId, x, y)] = (group, NowMsValue);

        public static ChestRoleStore CurrentStore => _roles;
        public static bool CurrentRolesDirty => _rolesDirty;
        public static int PlacedGCount => _placedG.Count;
        public static bool HasPlacedG(string baseId, int x, int y) => _placedG.ContainsKey(PlacedKey(baseId, x, y));
    }
}
