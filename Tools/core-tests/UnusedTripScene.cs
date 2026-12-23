// Game values for the whole AIPlanner.UnusedCarry.cs and AIShare.UnusedChestRoom, compiled by SrcCut into namespace UnusedTripScene: one main
// base (its rows, roles and judged ledger), the bag of the member in scope and the errand running now.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace UnusedTripScene
{
    public sealed class World { }
    public struct Entity { }
    public enum ObjectID { None = 0, CopperSword, TinSword }
    public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation, amount; }
    public sealed class SeenEnemy { public float dist; }
    public sealed class AIObservation { public readonly List<SeenEnemy> enemies = new List<SeenEnemy>(); }
    public sealed class AICandidate { public string key = ""; }
    public static class AITestSwitches { public static bool ChestSortActive = true; }
    public static class AIAgent
    {
        public sealed class Member { public string Name = ""; }
        public static Member Cur = new Member { Name = "Grok" };
    }
    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Errors = new List<string>();
        public static void Log(string msg) { }
        public static void LogError(string msg, Exception e) => Errors.Add(msg + ": " + e?.Message);
    }
    public static class AIBody
    {
        public sealed class Skill { public string Key = ""; }
        public static Skill Current;
        public static int BagFree = 20;
        public static float3 Pos(World w, Entity p) => float3.zero;
        public static int BagEmptySlots(World w, Entity p) => BagFree;
    }
    public static class AIInventory
    {
        public static readonly SortedDictionary<int, ContainedObjectsBuffer> Bag = new SortedDictionary<int, ContainedObjectsBuffer>();
        public static bool IsMain(World w, Entity p, int slot) => slot >= 0 && slot < 50;
        public static bool Read(World w, Entity p, int slot, out ContainedObjectsBuffer x) { Bag.TryGetValue(slot, out x); return true; }
    }
    public static class AIInventoryMenu
    {
        public static bool NoRow;
        public static AICandidate IdleTakeRow(World w, Entity p, AIObservation o, ObjectID item, int want, string where, string currentKey, out ChestBlock block, int slot, int variation, int dur)
        {
            block = null;
            return NoRow ? null : new AICandidate { key = $"take:{where}:{item}:{want}:s{slot}" };
        }
    }
    public static class AIWayLayer { public static class Memory { public static int ChestRank(int2 tile) => 0; } }
    public static class AIChestSortBase { public static long AgeMs; public static long TableAgeMs(string id, long nowMs) => AgeMs; }
    public static class AIUnusedGearFacts
    {
        public static readonly HashSet<int> Guarded = new HashSet<int>(), Planned = new HashSet<int>();
        public static GearFacts Read(World w, Entity p, bool chests, out List<string> unusedChests)
        {
            unusedChests = new List<string>();
            var f = new GearFacts { Me = AIAgent.Cur.Name };
            foreach (var kv in AIInventory.Bag)
                f.Pieces.Add(new GearPiece { Item = kv.Value.objectID.ToString(), Variation = kv.Value.variation, Kind = "MeleeWeapon", Amount = kv.Value.amount, Max = 100, At = GearAt.Bag, Owner = f.Me, Slot = kv.Key,
                    Guard = Guarded.Contains(kv.Key), PlanUse = Planned.Contains(kv.Key) ? GearPlanUse.Step("give", kv.Value.objectID.ToString()) : GearPlanUse.None });
            return f;
        }
    }
    public static partial class AIShare
    {
        public static List<SortChest> Rows; public static ChestRoleTable Roles;
        public static UnusedSkipFacts Skip = new UnusedSkipFacts();
        internal const string ChestMarks = "chest";
        private static readonly Dictionary<string, int> _unusedRoomSaid = new Dictionary<string, int>();
        private static long NowMs => AIPlanner.Ms;
        public static bool MainRoledRows(World w, out string mainId, out List<SortChest> rows, out ChestRoleTable roles) { mainId = "main"; rows = Rows; roles = Roles; return true; }
        public static ChestRoleTable UnusedMainRoles(World w, out string mainId) { mainId = "main"; return Roles; }
        public static UnusedSkipFacts UnusedSkipFactsOf(World w, List<SortChest> rows) { Skip.Rows = rows; return Skip; }
        public static SortChest UnusedTakeSpare(string mainId, List<SortChest> rows, ChestRoleTable roles)
        {
            var c = AIUnusedMove.PickSpare(rows, roles);
            if (c != null) Roles = AIChestRoles.SetUnused(roles, rows, c.Key, true, 0, "code");
            return c;
        }
        internal static void Reset() { _unusedRoomSaid.Clear(); Skip = new UnusedSkipFacts(); }
    }
    public static partial class AIPlanner
    {
        public static long Ms;
        internal static readonly GearJudgedSlot _unusedWorld = new GearJudgedSlot();
        internal static readonly IdleWorkState Idle = new IdleWorkState();
        internal static readonly List<string> Events = new List<string>();
        private static long UnusedNowMs => Ms;
        private static long UnusedUnix => Ms / 1000;
        private static GearJudged UnusedJudged() => _unusedWorld.J;
        private static void UnusedSave() { _unusedWorld.Dirty = false; }
        public static long AddEventRecord(EventRecord draft, bool force = true) { Events.Add(AIReportEvents.RenderEvent(draft, 0, 0)); return Events.Count; }

        // a fresh world: the base, an empty ledger and bag, the idle work running
        internal static GearJudged Reset(List<SortChest> rows, ChestRoleTable roles)
        {
            UnusedTripClear(); AIShare.Reset();
            AIShare.Rows = rows; AIShare.Roles = roles;
            _unusedWorld.Reset("w"); _unusedWorld.J = new GearJudged();
            AIInventory.Bag.Clear(); AIUnusedGearFacts.Guarded.Clear(); AIUnusedGearFacts.Planned.Clear();
            AIBody.Current = null; AIBody.BagFree = 20; AIInventoryMenu.NoRow = false; AIChestSortBase.AgeMs = 0;
            AIAgent.Cur = new AIAgent.Member { Name = "Grok" };
            Events.Clear(); AIPlayerSpikeMod.Errors.Clear();
            Idle.Start("plan stopped", 0f);
            return _unusedWorld.J;
        }
        // one look of the idle work at the base (AIBrain.IdlePick's order: the facts, then Decide)
        internal static IdleDecision Look(AIObservation o = null)
        {
            var f = new IdleFacts { InBase = true, InBag = _ => 1, WaitRow = 0 };
            UnusedIdleFacts(new World(), default, o ?? new AIObservation(), f);
            return AIIdleWork.Decide(Idle, f, IdleWorkParams.Default);
        }
        // the take errand of a look's pick starts
        internal static void StartTake(IdleUnusedPick p)
        {
            var row = UnusedTakeRow(new World(), default, new AIObservation(), p, "");
            UnusedTakeApplied(p, row.key);
            AIBody.Current = new AIBody.Skill { Key = row.key };
        }
    }
}
