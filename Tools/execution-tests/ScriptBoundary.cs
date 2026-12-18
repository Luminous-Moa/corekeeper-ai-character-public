// Input-only game boundaries and access to the real scheduler, area dispatch and motion gate.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static class AIDigFillDebtBook
{
    internal static bool EnsureWorld(string world, float now) => world == AIPlayerSpikeMod.WorldId;
}
public static class AIWallData
{
    internal static float3 BodyPos(World server, Entity player) => AIBody.Pos(server, player);
}
public static class RootPull
{
    public static Func<World, Entity, ObjectID, bool> GoalBagFullHook;
    internal static bool GoalBagFull(World server, Entity player, ObjectID item) => GoalBagFullHook != null && GoalBagFullHook(server, player, item);
}
public sealed class AIGatherSkill : StubWorkSkill
{
    internal bool RootNow(out int2 at) { at = default; return false; }
    internal string NowKey => Key;
}
public sealed class TravelSkill : StubWorkSkill
{
    public bool Moving, Halted, WaitingForExit;
    public MoveHalt HaltWhy;
}
public sealed class PlaceTarget { public int2 Center; public string Label; }
public class MaintenanceSkill : StubWorkSkill { public long PendingRun; }

public static partial class AIBrain
{
    public static void ApplyGatherPageForTest(List<AICandidate> choices, ExpeditionQuery catalog, bool frontierPending, float now)
    {
        var previous = _building;
        var prep = new Preparation { Candidates = choices };
        prep.Context.Query = catalog;
        _building = prep.Context;
        S._fPending = frontierPending;
        S._gatherFacts = "관측한 광맥 고갈";
        try { RunCompletePrepForTest(Harness.World, Harness.Player, now, prep); }
        finally { _building = previous; }
        StepScriptApply(Harness.World, Harness.Player, now + 0.01f);
    }
    // the preparation of a build whose catalog holds observed targets (the build's Query), as CandBuild leaves it
    internal static void RunCompletePrepWithCatalogForTest(float now, Preparation prep, ExpeditionQuery catalog)
    {
        var previous = _building;
        prep.Context.Query = catalog;
        _building = prep.Context;
        try { RunCompletePrepForTest(Harness.World, Harness.Player, now, prep); }
        finally { _building = previous; }
    }
    internal static void ResetCraftScriptForTest() { _csRuns.Clear(); _csLoaded.Clear(); }
    internal static DirectEndKind DirectEndForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.GoalRev == AIGoals.GoalRevision ? r.DirectEnd : DirectEndKind.None;
    internal static string DirectEndReasonForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.GoalRev == AIGoals.GoalRevision ? r.DirectEndReason : "";
    internal static CraftPick CraftDecisionForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) ? r.Decision : null;
    internal static bool CraftPendingForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.Pending;
    internal static List<AICandidate> LoadDirectRowsForTest(float now)
    {
        var add = new List<AICandidate>();
        CraftScriptLoadDirect(Harness.World, Harness.Player, now, add);
        return add;
    }
    internal static void PickCraftDirectForTest(float now, List<AICandidate> cands, AIObservation o = null)
    {
        var prep = new Preparation { Candidates = cands, Observation = o ?? new AIObservation() };
        CraftScriptPickSafe(Harness.World, Harness.Player, now, prep, prep.Observation, cands);
    }
    internal static void ApplyCraftDirectForTest(float now) => CraftScriptApply(Harness.World, Harness.Player, now);
    // look / sort_chest: the real probe of the picked chest, the chest kept for this goal revision and the count of cut walks
    internal static DestApproachProbe DirectChestProbeForTest() => DirectChestApproachProbe(Harness.World, Harness.Player);
    internal static int2? DirectChestPinForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.ChestPinRev == AIGoals.GoalRevision ? r.ChestPinTile : (int2?)null;
    internal static int DirectInterruptsForTest => _csRuns.TryGetValue(AIAgent.Cur?.Id ?? "", out var r) && r.DirectInterruptsRev == AIGoals.GoalRevision ? r.DirectInterrupts : 0;
    internal static bool IsDownForTest { get => S._wasDown; set => S._wasDown = value; }
    internal static void SetInCombatForTest(bool on) => S._inCombat = on;
    internal static bool GoalCheckDueForTest(float now)
    {
        var f = typeof(AIGoals).GetProperty("_lastGoalCheck", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        float last = (float)f.GetValue(null);
        return AIRunGate.GoalCheckDue(now, last);
    }
    internal static void ApplyPicksForTest(float now) => StepScriptApply(Harness.World, Harness.Player, now);
    internal static void ApplyHeldForTest(float now) => TryApplyHeld(Harness.World, Harness.Player, now);
    internal static void TakeCombatForTest(CombatScriptState st) => CombatScriptCancelPendingChoices(st);
    internal static void NoteBreachForTest(string reason) => NoteBreach(reason);
    internal static void RunFrameForTest(float now, bool running) => StepScriptFrame(Harness.World, Harness.Player, now, running);
    internal static bool IdleHoldForTest(bool running) => IdleHold(running);
    internal static bool DebtPendingForTest => DebtStateOf(MbWho).Pick != null;
    internal static int IssueForTest => S._issueSeq;
    internal static string GatherRuleForTest => GsRun.Decision?.Rule;
    internal static string GatherRowKeyForTest => GsRun.Row?.Key;
    internal static GatherPick GatherDecisionForTest => GsRun.Decision;
    internal static bool GatherPendingForTest => GsRun.Pending;
    internal static GatherScriptState GatherStateForTest => GsRun.St;
    internal static int GatherUpperCallsForTest => GsRun.UpperCalls;
    internal static bool AutoTidyTriedForTest => S._autoTidyTried;
    internal static bool BagTidyRunningForTest => S._bagTidyRunning;
    internal static bool? ObserveBagFullForTest() => ObserveBagFullTick(Harness.World, Harness.Player);
    internal static bool TryStartAutoBagTidyForTest(float now, bool blastWait = false)
    {
        bool prevWait = AIDetonate.Waiting;
        if (blastWait) AIDetonate.Waiting = true;
        try { return TryStartAutoBagTidy(Harness.World, Harness.Player, now); }
        finally { if (blastWait) AIDetonate.Waiting = prevWait; }
    }
    internal static bool IsAutoBagTidyRunningForTest => IsAutoBagTidyRunning();
    internal static bool RunAutoTidyAndStepBoundaryForTest(float now, bool blastWait = false)
    {
        UnityEngine.Time.realtimeSinceStartup = now;
        bool? bagFull = ObserveBagFullTick(Harness.World, Harness.Player);
        if (AIGoals.CheckDone(Harness.World, Harness.Player, now)) return false;
        bool prevWait = AIDetonate.Waiting;
        if (blastWait) AIDetonate.Waiting = true;
        bool started;
        try { started = TryStartAutoBagTidy(Harness.World, Harness.Player, now, bagFull); }
        finally { if (blastWait) AIDetonate.Waiting = prevWait; }
        bool active = started || IsAutoBagTidyRunning();
        if (!active) StepScriptApply(Harness.World, Harness.Player, now);
        return active;
    }
    internal static int MoveTidyDoneRevForTest => MsRun.TidyDoneRev;
    internal static int MoveTidyRevForTest => MsRun.TidyRev;
    internal static bool MoveTidyOwedForTest => MoveTidyOwed(MsRun);
    internal static void ResetAutoBagTidyFlagsForTest() { S._autoTidyTried = false; S._bagTidyRunning = false; }
    internal static Action<World, Entity, Preparation, AIObservation, List<AICandidate>, List<GatherRow>, GatherFacts> GatherHandFillHook;
    internal static Action<World, Entity, Preparation, AIObservation, List<AICandidate>, List<GatherRow>, GatherFacts> GatherMoreFillHook;
    internal static Action<GatherScriptState, GatherPick, GatherFacts> GatherMoreAfterHook;
    internal static void ResetGatherHooksForTest() { GatherHandFillHook = null; GatherMoreFillHook = null; GatherMoreAfterHook = null; }
    internal static string HeldKeyForTest => _held?.key;
    internal static int PreparationsForTest { get; private set; }
    public static bool RunGuardWatchAndPrepareForTest(World server, Entity player, float now, int hpNow, bool running = false)
    {
        Time.realtimeSinceStartup = now;
        if (!running && Goal.kind == GoalKind.None) NoGoalWatch(server, player, hpNow, now);
        var before = S.Preparation;
        TryBeginPreparation(server, player, now, running, AIDetonate.Waiting);
        if (S.Preparation == null || S.Preparation == before) return false;
        PreparationsForTest++;
        return true;
    }

    // A frame's candidates and observation are provided by the fixture instead of the ECS scan.
    private sealed class CandBuild { }
    private static void FarmScriptLoad(World world, Entity player, AIObservation o, CandBuild build, List<AICandidate> rows)
        => throw new InvalidOperationException("Farm candidate scan is outside this fixture");
    private static void MaintenanceScriptLoad(World world, Entity player, AIObservation o, CandBuild build, List<AICandidate> rows)
        => throw new InvalidOperationException("Maintenance candidate scan is outside this fixture");
    private static void GatherHandFill(World server, Entity player, Preparation job, AIObservation o, List<AICandidate> candidates, List<GatherRow> rows, GatherFacts f)
        => GatherHandFillHook?.Invoke(server, player, job, o, candidates, rows, f);
    private static void GatherHandLog(GatherScriptState st) { }
    private static void GatherMoreFill(World server, Entity player, Preparation job, AIObservation o, List<AICandidate> candidates, List<GatherRow> rows, GatherFacts f)
        => GatherMoreFillHook?.Invoke(server, player, job, o, candidates, rows, f);
    private static void GatherMoreAfter(GatherScriptState st, GatherPick decision, GatherFacts f)
        => GatherMoreAfterHook?.Invoke(st, decision, f);
    private static bool TryBlindCachedPlan(Dictionary<long, (TunnelPlan plan, string why)> plans, int2 tile, bool trapped, out TunnelPlan plan, int maxFills)
    { plan = null; return false; }
    private static TunnelPlan PlanC(World server, Entity player, int2 tile, out string why, bool walkOnly = false, bool noExplosive = false)
    { why = ""; return null; }
    private static string MoveViaDoor(TunnelPlan way) => "";
    private static void MoveOthersOn(TunnelPlan way, MoveRunRow r, Func<int2, ObjectID, bool> placed) { }
    private static void MoveOthersRound(World server, Entity player, MoveRunRow r, AICandidate c, TunnelPlan way)
        => throw new InvalidOperationException("Unexpected wall detour");
    private static bool TryOreObject(World server, int tileset, out ObjectID item) { item = default; return false; }
    private static void CraftMaterialFacts(World server, Entity player, AIObservation o, CraftFacts f) { }
    private static List<AIBase.ChestMem> OrderedChests(World server, Entity player, bool store) => AIBase.KnownChests();
    private static string Seen(AIBase.ChestMem m, bool store, long nowUnix) => "";
}

// No remembered chests, recipes, pinned deliveries or shared deposits in the script selection fixture.
public static partial class AIBasePlan { public static int WaitTicks; public static bool On; }
public static partial class AIBase
{
    public static int2 BaseTile;
    public sealed class ChestMem
    {
        public int2 tile;
        public bool fromTable, tableFresh;
        public int free;
        public long openedUnix;
        public readonly Dictionary<ObjectID, int> items = new Dictionary<ObjectID, int>();
    }
    internal static List<ChestMem> KnownChests() => new List<ChestMem>();
    internal static bool InWorldBase(int2 tile) => false;
    internal static List<(int slot, ObjectID id)> Storable(World server, Entity player, ObjectID item) => new List<(int, ObjectID)>();
}
public static class AIChestAreas
{
    internal static bool GoalChest(string where, out int2 tile) { tile = default; return false; }
}
public static class AIChestWay
{
    internal static ChestWay Check(World server, Entity player, AIBase.ChestMem chest) => default;
}
public static partial class AIChestStock
{
    internal static StockPart TakeIn(World server, Entity player, string where, ObjectID item, HashSet<int2> visibleTiles = null, long nowUnix = 0) => null;
    internal static AIBase.ChestMem MemAt(int x, int y) => null;
}
public static partial class AIShare
{
    internal static bool InMainBase(float x, float y) => true;
    internal static bool TidyIdleRunning => false;
    internal static List<(string item, int count, string where)> TestTidyRows;
    internal static List<(string item, int count, string where)> TidyIdleRows(World w, Entity p, bool wait) => TestTidyRows ?? new List<(string, int, string)>();
    internal static void SortIdleFacts(World server, Entity player, AIObservation o, IdleWorkState st, float now, IdleFacts f) { }
    internal static AICandidate SortRow(World server, Entity player, AIObservation o, IdleDecision d, string currentKey, float now) => null;
    internal static void SortApplied(IdleSortPick p, string key) { }
    internal static void DeferIdleTry(string item) { }
    internal static void DeferDepositFailed(string item) { }
    internal static void TidyErrandApplied(bool wait, string item, int count, string where) { }
    internal static bool OwedHostIs(string item, string where) => false;
    internal static List<(int x, int y)> OwedStoreOrder(World server, Entity player, ObjectID item) => new List<(int, int)>();
    internal static bool StoreRoledChests(World server, Entity player, List<ObjectID> items, out List<(AIBase.ChestMem m, ObjectID it)> picks)
    { picks = null; return false; }
}
// the base quick stack's game side (AIQuickStack.cs): what a look reads and whether a round was started
public static partial class AIQuickStack
{
    internal static bool BusyNow, HoldsReflex, TestReady;
    internal static int Begins;
    internal static void ResetForTest() { BusyNow = HoldsReflex = TestReady = false; Begins = 0; }
    internal static bool Ready(World server, Entity player, AIObservation o, IList<(string item, int count, string where)> tidy, bool wait, float now) => TestReady;
    internal static bool Begin(World server, Entity player, float now) { Begins++; BusyNow = true; return true; }
}
public static partial class AIInventory
{
    internal static bool FloorCounts(AIGoal goal, out int put, out int bagAfter) { put = bagAfter = 0; return false; }
    internal static void UnequipBlockFact(World server, Entity player, AIGoal goal, out UnequipBlockKind kind, out string why)
    { kind = default; why = ""; }
    internal static int Available(World server, Entity player, ObjectID item) => AIBody.Bag.TryGetValue(item, out var n) ? n : 0;
    internal static int Quantity(ContainedObjectsBuffer buf) => 0;
    internal static int ChestRoom(World server, Entity chest, ContainedObjectsBuffer buf) => 0;
    internal static int ChestCount(World server, Entity chest, ObjectID item, int variation) => 0;
    internal static Entity MenuVisibleChest(World server, Entity player, AIBase.ChestMem chest) => Entity.Null;
    internal static string ErrandRoute(World server, Entity player, AIBase.ChestMem chest, out int steps) { steps = -1; return ""; }
    internal static string TakeUnusedWhy(World server, Entity player, AIGoal goal, AIBase.ChestMem chest, int count) => null;
    internal static List<int2> ChestStands(World server, Entity player, AIBase.ChestMem chest, out bool wall) { wall = false; return new List<int2>(); }
    internal static bool UseKind(ObjectInfo info) => info != null && (info.objectType == ObjectType.Eatable || info.objectType == ObjectType.CastingItem || info.objectType == ObjectType.Instrument);
}
public static partial class AIPlanner
{
    internal static List<PlanStep> IdleDeposits(World server, Entity player) => new List<PlanStep>();
    internal static int UnusedRowSlot(World server, Entity player, string item, string where) => -1;
    internal static int UnusedCarrySlot(World server, Entity player, string item) => -1;
}
