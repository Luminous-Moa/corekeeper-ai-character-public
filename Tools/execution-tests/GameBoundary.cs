// Game-side features the linked game files (AIGoals, AIExpedition) and the extracted members call. Each has its own tests;
// here each does nothing, as when it is off or has nothing to do. Core is linked whole (ExecutionTests.csproj).
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

public static class AIRecords { public static AIRecordWriter Writer = AIRecordWriter.Inline; }   // default inline; tests may plug an async writer to hold a report barrier
public static class AIDetonate
{
    public static bool LockedFor(AIAgent a) => false;   // the detonation lock
    internal static bool DeferStop(World server, Entity player, float now, string reason, bool hard) => false;
}
public static class AIBase { public static void SealNeeds() { } }   // the chest tree's needs
public static partial class AIShare { internal static void OwedStoreEnded(PlanStep cur, bool done) { } internal static ShareWalk MyWalk => null; }   // another's share stored; no walk record
public static partial class AIBrain
{
    internal static void DigFillDebtEnded(AISkill s) { }   // the base wall dig-and-fill
    private static void InstantDoneNote(AISkill s, float now) { }   // the walk already there
    private static void StepScriptEnded(AISkill s, float now) { }   // the step script
    private static void FollowRetryEnded(AISkill s, float now) { }   // follow retry pacing
    internal static void GatherMoreCount(World server, Entity player, int count) { }   // gathermore
}
public static partial class AIShare   // chest sorting, store routes, shares, tidy (AIShare.*.cs)
{
    internal static void TidyGoalEnded(GoalKind kind, string item, int count, int keep, bool endedWell, bool planStep, int bagAfter) { }
    internal static void TidyGoalKeptRelease(string why) { }
    internal static bool OwedHostStore(World server, Entity player, ObjectID item, int count, int keep, int slot, ref string where, out string why) { why = null; return true; }
    public static bool HostStoreRoute(World server, Entity player, ObjectID item, ref int n, ref int keep, int slot, ref string destination, bool owedRouted = false) => true;
    public static void HostStoreBound(AIGoal g) { }
    public static bool IsChestItem(World server, ObjectID id) => false;
    public static ShareBase StandingBase(float x, float y) => default;
    public static ChestPlaceDecision ChestPlaceCheckAt(World server, Entity player, int x, int y, bool craft, ObjectID item = ObjectID.None, int count = 1, string source = null) => new ChestPlaceDecision();
    public static void ChestTaken(ChestPlaceDecision d) { }
}
public static class AIMaintenance   // the maintenance goal (its rules: core-tests MaintenanceRulesTests)
{
    public static string CheckGoal(World world, Entity player, ObjectID item, int slot, string mode, string where) => null;
    public static string GoalWhere(World world, Entity player, string mode, string where) => where;
    public static void PinSalvage(World world, Entity player, AIGoal g) { }
    public static bool SalvageUnconfirmed(World world, Entity player, AIGoal g, out string fact) { fact = null; return false; }
}
public static class AIFirstRepair { public static void GoalEnding(AIGoal g, GoalEnd e) { } public static void Answered() { } }   // the repair station first
public static class AIGoalCountSources   // the goal count's sources: the bag the tests fill (AIBody.Bag); no chests, no craft chests
{
    public static AIGoalCount.HaveResult Have(World server, Entity player, ObjectID id, Entity station = default, bool material = true)
    { int n = AIBody.Bag.TryGetValue(id, out int b) ? b : 0; return new AIGoalCount.HaveResult { Total = n, Bag = n, Material = n }; }
    public static int Total(World server, Entity player, ObjectID id) => Have(server, player, id, default, false).Total;
    public static bool Current(out World server, out Entity player) { server = null; player = default; return false; }
}
public static class AIBaseWidenRun { internal static void UpperAnswered() { } }   // base widening
public struct TileCD { }
public sealed class AITileReader   // the tile reader (core-tests tileread)
{
    public AITileReader(World server) { }
    public bool HasWall(int2 p, out TileCD wall, out bool hasOre, out int oreTileset) { wall = default; hasOre = false; oreTileset = 0; return false; }
}
public struct ContainedObjectsBuffer { public ObjectID objectID; }   // a bag slot
public static partial class AIBody { public static bool TestCommandsOn => false; }   // the test command switch file
public static partial class AIPlanner { internal static void HostHeldRelease(string why) { } }   // bag tidy: the host's stop
public static partial class AIBrain   // gathermore, gather hand, the craft script's idle work
{
    internal static bool GatherMoreHold(World server, Entity player, float now, ref string detail) => false;
    internal static void GatherMoreEnded(List<AIGoalCount.EndedRow> ended, AIGoal g, string end) { }
    internal static string GatherMoreObserved(World server, Entity player, string observed, string what) => observed;
    internal static bool IdleInCharge => false;
    internal static HashSet<string> GatherHandOffOres(World server, List<AICandidate> list, Func<AICandidate, bool> movable, float px, float pz) => new HashSet<string>();
}
// body.stock is rendered from ReportStockFacts (Core/AIReportStock.BridgeJson v2); keep empty offline placeholder
public static class AIChestStock { public static string BridgeJson() => AIReportStock.BridgeJson(null); }
