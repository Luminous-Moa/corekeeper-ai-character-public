// Game values for the whole AIPlanner.UnusedCarry.cs and AIShare.UnusedChestRoom, compiled by SrcCut into namespace UnusedTripScene: one main
// base (its rows, roles and judged ledger), the bag of the member in scope and the errand running now.
using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace UnusedTripScene
{
    public sealed class World { }
    public struct Entity { public string Key; public static Entity Null => default; }   // a chest: its table key
    public enum ObjectID { None = 0, CopperSword, TinSword, Snowball }   // Snowball: the one that stacks (its amount is its count)
    public struct ContainedObjectsBuffer { public ObjectID objectID; public int variation, amount, auxDataIndex; }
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
    public static partial class AIInventory
    {
        internal sealed class Looked { public SlotLook look = new SlotLook(); }
        internal static readonly Looked S = new Looked();
        internal static void WatchSlots(World w, Entity p) { }   // the tests look at the bag themselves
        internal static InventoryStamp Stamp(ContainedObjectsBuffer x) => new InventoryStamp((int)x.objectID, x.variation, x.auxDataIndex, x.amount, 0, false);
        public static readonly SortedDictionary<int, ContainedObjectsBuffer> Bag = new SortedDictionary<int, ContainedObjectsBuffer>();
        public static readonly Dictionary<string, SortedDictionary<int, ContainedObjectsBuffer>> Boxes = new Dictionary<string, SortedDictionary<int, ContainedObjectsBuffer>>();   // by chest key
        internal static int Quantity(ContainedObjectsBuffer x) => x.objectID == ObjectID.None ? 0 : x.objectID == ObjectID.Snowball ? x.amount : 1;
        public static bool IsMain(World w, Entity p, int slot) => slot >= 0 && slot < 50;
        public static bool Read(World w, Entity p, int slot, out ContainedObjectsBuffer x) { Bag.TryGetValue(slot, out x); return true; }
        public static List<int> CarriedSlots(World w, Entity p) { var l = new List<int>(); for (int i = 0; i < 50; i++) l.Add(i); return l; }
        public static IEnumerable<int> GiveSlots(World w, Entity p, ObjectID item, bool drop = false)   // a drop: the most worn first
        {
            var l = new List<(int slot, int amount, int max)>(); foreach (var kv in Bag) if (kv.Value.objectID == item) l.Add((kv.Key, kv.Value.amount, 100));
            return drop ? AIGearWear.DropOrder(l) : AIGearWear.GiveOrder(l);
        }
    }
    public static class AIBrain { public static bool TryItemPublic(string word, out ObjectID id, out string name) { name = word; return Enum.TryParse(word ?? "", out id) && id != ObjectID.None; } }
    public sealed class AIGoal { public GoalKind kind = GoalKind.Maintenance; public ObjectID item; public int slot = -1; public int[] slots; public string mode = "salvage", from = "", where = ""; }
    public static class AIGoals { public static int GoalRevision = 1; }
    public sealed class MaintenanceRequest { public SlotPin Pin; public int SourceSlot = -1; public ContainedObjectsBuffer BeforeItem; }
    // the member's salvage state; what reads and writes it is the game's (SrcCut)
    public static partial class AIMaintenance
    {
        internal sealed class Pending { public bool PutConfirmed; public string PostedKind = ""; public MaintenanceRequest Request; public ContainedObjectsBuffer Current; }
        internal sealed class SalvageEnd { public AIGoal Goal; public int Stage, Slot = -1; public string Where = ""; }
        internal sealed class SalvagePin { public AIGoal Goal; public SlotPin Pin; public InventoryStamp Stamp; public bool Known => Stamp.Id != 0; }
        internal sealed class State { public Pending Salvage, Repair; public SalvageEnd SalvageEnded; public SalvagePin SalvagePinned; public GoalSalvageState SalvageGoal; public GoalRepairState RepairGoal; }
        private static readonly Dictionary<AIAgent.Member, State> States = new Dictionary<AIAgent.Member, State>();
        private static State Sync(World w, Entity p) { if (!States.TryGetValue(AIAgent.Cur, out var s)) States[AIAgent.Cur] = s = new State(); return s; }
        private static string LastTool(World w, Entity p, int slot, ContainedObjectsBuffer item) => null;
        internal static State Now => Sync(new World(), default);
        // a salvage step's goal is set, as AIPlanner.SetGoalFrom does
        internal static AIGoal Start(PlanStep st)
        {
            Enum.TryParse(st.Item ?? "", out ObjectID item); AIGoals.GoalRevision++;
            var g = new AIGoal { item = item, slot = st.Slot, slots = st.Slots };
            PinSalvage(new World(), default, g, AISlotPins.ForGoal(st));
            return g;
        }
        // that piece was put into the station
        internal static void Put(SlotPin pin, ContainedObjectsBuffer item)
            => Now.Salvage = new Pending { PutConfirmed = true, PostedKind = "put", Current = item, Request = new MaintenanceRequest { Pin = pin, SourceSlot = pin.Slot, BeforeItem = item } };
        // where the goal's piece is, and why what stands there is not salvaged (null: it is); why the put piece is not salvaged on
        internal static int SlotOf(AIGoal g) { ActiveSalvageTarget(Now, g, out _, out int slot, out _, out _, out _); return slot; }
        internal static string TakeWhy(AIGoal g) { AIInventory.Read(new World(), default, SlotOf(g), out var x); return PinWhy(Now, g, x); }
        internal static string GoOnWhy(AIGoal g) => ResumeWhy(new World(), default, Now, Now.Salvage, g);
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
        public static bool NoBag;   // the member's bag cannot be read
        public static GearPiece Piece(World w, ContainedObjectsBuffer x)
            => x.objectID == ObjectID.None ? null : new GearPiece { Item = x.objectID.ToString(), Variation = x.variation, Kind = "MeleeWeapon", Amount = x.amount, Max = 100 };
        public static GearFacts Read(World w, Entity p, bool chests, out List<string> unusedChests)
        {
            unusedChests = new List<string>();
            var f = new GearFacts { Me = AIAgent.Cur.Name };
            if (NoBag) { f.Unread.Add(f.Me); return f; }
            foreach (var kv in AIInventory.Bag)
                f.Pieces.Add(new GearPiece { Item = kv.Value.objectID.ToString(), Variation = kv.Value.variation, Kind = "MeleeWeapon", Amount = kv.Value.amount, Max = 100, At = GearAt.Bag, Owner = f.Me, Slot = kv.Key,
                    Guard = Guarded.Contains(kv.Key), PlanUse = Planned.Contains(kv.Key) ? GearPlanUse.Step("give", kv.Value.objectID.ToString()) : GearPlanUse.None });
            if (chests) foreach (var box in AIInventory.Boxes.Keys) Box(w, box, f, unusedChests);
            return f;
        }
        public static GearFacts ReadMine(World w, Entity p, Entity chest, out List<string> unusedChests)
        {
            var f = Read(w, p, false, out unusedChests);
            if (chest.Key != null) Box(w, chest.Key, f, unusedChests);
            return f;
        }
        static void Box(World w, string key, GearFacts f, List<string> unusedChests)
        {
            bool unused = AIShare.Roles.IsUnused(key);
            if (unused) unusedChests.Add(key);
            f.ChestsRead.Add(key); if (AIShare.Roles.Keep(key) && !unused) f.LeftOut.Add(key);
            foreach (var kv in AIInventory.Boxes[key])
            {
                var x = Piece(w, kv.Value); x.At = GearAt.Chest; x.Chest = key; x.Slot = kv.Key; x.InUnused = unused;
                (unused ? f.UnusedPieces : f.Pieces).Add(x);
            }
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
        public static bool Away;   // the member is not at the main base
        public static bool InMainBase(float x, float z) => !Away;
        public static ChestRoleTable UnusedMainRoles(World w, out string mainId) => UnusedMainRoles(w, out mainId, out _);
        public static ChestRoleTable UnusedMainRoles(World w, out string mainId, out List<SortChest> rows) { mainId = "main"; rows = Rows; return Roles; }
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
        internal sealed class ReportSent { public Dictionary<int, SlotPin> BagShown; }
        internal sealed class DeepState { public bool DeepOn; public readonly Dictionary<int, long> DeepAsked = new Dictionary<int, long>(); public ReportSent Delivery; public readonly AIPlanQueue Plan = new AIPlanQueue(); public readonly PlanDroppedNote PlanDrop = new PlanDroppedNote(); public readonly List<PlanStep> _pinSteps = new List<PlanStep>(); public readonly AIUnusedAsked UnusedAsked = new AIUnusedAsked(); }
        internal static readonly DeepState S = new DeepState();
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
            AIInventory.Bag.Clear(); AIInventory.Boxes.Clear(); AIUnusedGearFacts.Guarded.Clear(); AIUnusedGearFacts.Planned.Clear();
            AIBody.Current = null; AIBody.BagFree = 20; AIInventoryMenu.NoRow = false; AIChestSortBase.AgeMs = 0;
            AIAgent.Cur = new AIAgent.Member { Name = "Grok" };
            Events.Clear(); AIPlayerSpikeMod.Errors.Clear();
            Idle.Start("plan stopped", 0f); S.DeepOn = false; S.DeepAsked.Clear(); S.Delivery = null; S.Plan.Clear(); S.PlanDrop.Clear(); S.UnusedAsked.Clear();
            return _unusedWorld.J;
        }
        // a report is made of the bag now; the steps of its answer; why one cannot start now; the words asking for the kept gear in the first `taken` ones
        internal static void Report() => S.Delivery = new ReportSent { BagShown = BagSlotsNow(new World(), default) };
        internal static List<PlanStep> Answered(params PlanStep[] steps) { var l = new List<PlanStep>(steps); PinSlots(l); return l; }
        internal static string WhyNot(PlanStep st) => SlotPinWhy(new World(), default, st);
        internal static string KeepAsk(int taken, params PlanStep[] steps) => DeepKeepConfirm(new World(), default, new List<PlanStep>(steps), taken);
        // the surface's gear question of a report made now
        internal static UnusedGearDraft Ask(bool asker = false) { S.UnusedAsked.Clear(); return UnusedGearGather(new World(), default, 1, "plan_done", false, asker, 0f); }
        // the base's chests as the deep thought of the member in scope gets them; HostHoldOpen: the host's stop; OtherAsks: another member has the base
        internal static bool HostHoldOpen, OtherAsks;
        private static bool UnusedAsker(bool inMain, bool mayAsk) => inMain && mayAsk && !OtherAsks;
        internal static DeepStockFacts Stock() => DeepStockGather(new World(), default, _unusedWorld.J, UnusedUnix);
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
