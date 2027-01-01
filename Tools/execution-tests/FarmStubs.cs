using System;
using Unity.Mathematics;
using System.Collections.Generic;
using Unity.Entities;

public enum FarmFetchLedger { Seed, Block }
public static partial class AIFarm
{
    public sealed class Selection
    {
        public string Mode, Key, Where, UpperWhere;
        public bool Attack, Seeder, PlanRequired;
        public readonly List<ContainedObjectsBuffer> SeedItems = new List<ContainedObjectsBuffer>();
    }
    public struct Crop { }
    public sealed class Snap
    {
        public FarmPlanView plan;
        public Dictionary<int2, Crop> crops;
        public readonly List<int2> bare = new List<int2>();
        public readonly List<int2> field = new List<int2>();
        public readonly List<int2> dry = new List<int2>();
        public readonly List<int2> roots = new List<int2>();
        public int Want;
        public bool SeedsAvail;
        public int plots;
        public ObjectID can;
    }
    public static Func<ObjectID, bool> IsRootPlantSeedHook;
    public static bool IsSeed(World server, ObjectID id)
        => id == ObjectID.HeartBerrySeed || id == ObjectID.GlowTulipSeed || id == ObjectID.CarrockSeed
        || id == ObjectID.RootSeed || id == ObjectID.CoralRootSeed || id == ObjectID.GleamRootSeed
        || id == ObjectID.SeedA || id == ObjectID.SeedB || id == ObjectID.SeedC;
    internal static bool IsRootPlantSeed(World server, ObjectID seed)
        => IsRootPlantSeedHook != null
            ? IsRootPlantSeedHook(seed)
            : seed == ObjectID.RootSeed || seed == ObjectID.CoralRootSeed || seed == ObjectID.GleamRootSeed || seed == ObjectID.RootPlant;
    public static int KnownWaterCount;
    public static int HarvestedCount;
    public static bool GoalDoneResult;
    public static FarmGoalDoneFact GoalDoneFactResult;
    public static string StallNoteResult = "";
    public static int EmptyActRecorded;
    public static bool GoalDone(World server, Entity player, out FarmGoalDoneFact fact)
    {
        fact = GoalDoneFactResult ?? (GoalDoneResult ? FarmGoalDoneFact.ExplicitCount(AIBrain.Goal?.mode ?? "", AIBrain.Goal?.count ?? 0) : FarmGoalDoneFact.Empty);
        return GoalDoneResult;
    }
    public static string StallNote(World server, Entity player) => StallNoteResult;
    internal static bool IsDesignatedFarm(LifeSelection request, string upperWhere)
        => AIWayMemory.HasFarmCoordWhere(request?.Where) || AIWayMemory.HasFarmCoordWhere(upperWhere);
    private static string GoalWhere(LifeSelection request) => request?.Where;
    public static readonly List<int2> FieldTilesForTest = new List<int2>();
    public static List<int2> FieldTiles(float3 me) => FieldTilesForTest;
    private static List<int2> RangeRoots(World w, Entity p, float3 me, string mode, string item, string where, string upper, Snap snap, out string noHand)
    { noHand = null; return new List<int2>(); }
    private static List<(int x, int y, string ground)> RangeGround(World server, List<int2> area)
    {
        var res = new List<(int x, int y, string ground)>();
        if (area != null) foreach (var t in area) res.Add((t.x, t.y, "Turf"));
        return res;
    }
    private static bool EmptyFacts(World w, Entity p, float3 me, LifeSelection request, Snap snap, int n,
        List<int2> held, PlantGroundCuts cuts, out string code, out string text, out List<string> shovelItems)
    {
        shovelItems = null;
        text = "남은 작업 칸 없음";
        if (request.Mode == "hoe" && n == 0 && snap.plan?.GroundFixNoShovel == true)
        {
            string tool = AIToolFacts.Missing(w, p, ToolKind.Shovel, out shovelItems, head: false);
            text = $"바닥 고르기 남은 {snap.plan.GroundFixLeft}칸을 지금 할 수 없음(가방·기지 상자·동료 모두 삽 없음 — {tool}). 밭: 괭이 없음";
        }
        if (request.Mode == "plant")
            return AIFarmPlotOrder.EmptyVerdict(new AIFarmPlotOrder.EmptyIn { Mode = request.Mode, Item = request.Item, Eligible = n }, out code, out _);
        code = "0";
        return true;
    }
    internal static void RecordEmptyActNow(World w, Entity p, LifeSelection req, Snap snap, float3 me, string code, string why, PlantGroundCuts cuts) { EmptyActRecorded++; }
    internal static void NoteHoeWalkStarted(string key, int2 tile) { }
    internal static void NoteHoeWalkEnded(AISkill skill) { }
    public static readonly List<int2> HoeNoRouteTiles = new List<int2>();
    public static readonly List<int2> UncheckedNoWayTiles = new List<int2>();
    internal static void NoteHoeTileNoRoute(int2 tile, string why) { HoeNoRouteTiles.Add(tile); }
    internal static void NoteHoeWalkNoRoute(string why) { }
    internal static void NoteUncheckedNoWay(int2 t) { UncheckedNoWayTiles.Add(t); }
    internal static int CheckedStepBegin() => 0;
    public static readonly List<(string why, List<int2> plots, int inView, int work)> CheckedNotes = new List<(string, List<int2>, int, int)>();
    internal static void NotePlotsChecked(World w, float3 me, LifeSelection req, Snap snap, List<int2> plots, string why, int inView = -1, int work = -1)
    { if (plots == null || plots.Count == 0 || req == null || snap == null) return; CheckedNotes.Add((why, new List<int2>(plots), inView, work)); }
    public static Func<LifeSelection, List<int2>> EligibleHook;
    internal static List<int2> EligibleForScript(World w, Entity p, float3 me, LifeSelection request, Snap snap, out List<int2> avoided)
    { avoided = new List<int2>(); return EligibleHook != null ? EligibleHook(request) : new List<int2>(); }
    public static Func<Snap> TakeHook;
    public static Snap Take(World server, Entity player, float3 me) => TakeHook != null ? TakeHook() : new Snap();
    internal static List<FarmBagSeed> BagSeedsRaw(World w, Entity p, out int total) { total = 0; return new List<FarmBagSeed>(); }
    public static Func<int2, int, (bool ok, AICandidate walk, bool running, bool budgetExhausted)> GoOptionExHook;
    public static int GoOptionExCalls;
    public static bool RespectPlanNoneInStub;
    public static bool LastGoOptionBypassPlanNone;
    public static int GoOptionExBypassCalls;
    public static string LastGoFailWhyResult = "";
    public static Func<float3, int2, List<int2>> CollectGoStandsHook;
    public static Func<float3, int2, FarmRole, bool> CanWalkReachStandHook;
    internal static bool GoOptionEx(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, ref int searchBudgetLeft, out AICandidate c, out bool running, out bool budgetExhausted, bool designated = false, bool bypassPlanNone = false)
    {
        GoOptionExCalls++;
        LastGoOptionBypassPlanNone = bypassPlanNone;
        if (bypassPlanNone) GoOptionExBypassCalls++;
        c = null; running = false; budgetExhausted = false;
        if (RespectPlanNoneInStub && !designated && !bypassPlanNone && AIWayLayer.Memory.PlanNoneOut(at, false)) return false;
        if (searchBudgetLeft <= 0) { budgetExhausted = true; return false; }
        searchBudgetLeft--;
        if (GoOptionExHook != null)
        {
            var r = GoOptionExHook(at, searchBudgetLeft);
            c = r.walk; running = r.running; budgetExhausted = r.budgetExhausted;
            return r.ok;
        }
        return false;
    }
    internal static string LastGoFailWhy() => LastGoFailWhyResult;
    internal static List<int2> CollectGoStandsForScript(World server, Entity player, float3 me, int2 at)
        => CollectGoStandsHook != null ? CollectGoStandsHook(me, at) : new List<int2>();
    internal static bool CanWalkReachStandForScript(World server, Entity player, float3 me, int2 target, FarmRole role)
        => CanWalkReachStandHook != null && CanWalkReachStandHook(me, target, role);
    public static void ResetForTest()
    {
        KnownWaterCount = 0; HarvestedCount = 0; GoalDoneResult = false; GoalDoneFactResult = null; StallNoteResult = "";
        IsRootPlantSeedHook = null;
        EmptyActRecorded = 0;
        GoOptionExHook = null; GoOptionExCalls = 0; RespectPlanNoneInStub = false; LastGoOptionBypassPlanNone = false; GoOptionExBypassCalls = 0; LastGoFailWhyResult = "";
        CollectGoStandsHook = null; CanWalkReachStandHook = null;
        FieldTilesForTest.Clear();
        HoeNoRouteTiles.Clear(); UncheckedNoWayTiles.Clear();
        CheckedNotes.Clear(); EligibleHook = null; TakeHook = null;
        if (AIAgent.Cur != null) _memBoxes.Remove(AIAgent.Cur);
    }
}
public static class AIFarmSeedGround
{
    public static Func<ObjectID, int2, string> MismatchGroundAt;
    public static ObjectID SeedOf(string itemKey)
    {
        if (string.IsNullOrEmpty(itemKey)) return ObjectID.None;
        int hash = itemKey.IndexOf('#');
        string raw = hash >= 0 ? itemKey.Substring(0, hash) : itemKey;
        return Enum.TryParse(raw, out ObjectID id) ? id : ObjectID.None;
    }
    public static List<(int x, int y, string ground)> Cut(World w, Entity p, ObjectID seed, List<int2> empty, out List<string> grounds)
    {
        grounds = new List<string>();
        var cut = new List<(int x, int y, string ground)>();
        if (seed == ObjectID.None || empty == null || MismatchGroundAt == null) return cut;
        for (int i = 0; i < empty.Count; i++)
        {
            string g = MismatchGroundAt(seed, empty[i]);
            if (!string.IsNullOrEmpty(g)) cut.Add((empty[i].x, empty[i].y, g));
        }
        return cut;
    }
    public static void ResetForTest() { MismatchGroundAt = null; }
}
public static class AIFarmFetch
{
    internal static void NoteStarted(World server, Entity player, AISkill skill, FarmFetchLedger ledger, string key, string itemName, ObjectID itemId, int cx, int cy) { }
    internal static void NotePlantOutWalkStarted(AISkill skill, int2 tile) { }
    internal static void Ended(AISkill skill) { }
}
public static class AIFarmRoots
{
    public static void Ended(AISkill skill) { }
    internal static void NoteOffered(int2 t) { }
    public static void Sort(List<int2> covered, string noHand, List<int2> toCut, List<(int2 t, string why)> left) { }
    public static void SortReachable(World w, Entity p, float3 me, Dictionary<int2, AIFarm.Crop> crops, List<int2> covered, string noHand, List<int2> toCut, List<(int2 t, string why)> left) { }
}
public static class AIFarmSeedFetch
{
    public static readonly List<int2> NoWalkTiles = new List<int2>();
    public static void Ended(AISkill skill) { }
    internal static void NoteNoWalk(int rev, int2 tile, string why) { NoWalkTiles.Add(tile); }
    public static void ResetForTest() { NoWalkTiles.Clear(); }
}

public sealed class FarmSkill : ProbeSkill { public bool SeederBlocked; public string ActMode { get; set; } = ""; public readonly List<int2> Counted = new List<int2>(); internal IReadOnlyCollection<int2> CountedTiles => Counted; public FarmSkill(string key = "farm") : base(key) { } }
public sealed class GroundFixSkill : ProbeSkill { public GroundFixSkill(string key = "groundfix") : base(key) { } }

public static partial class AIBrain
{
    internal static void RunFarmApplyForTest(World server, Entity player, float now) => FarmScriptApply(server, player, now);
    internal static void RunFarmCombatAwayForTest(string member) => FarmScriptCombatAway(member);
    internal static void RunFarmTrackWalkForTest(AISkill cur, float2 pos, float now) => TrackFarmWalkForward(FsRun, cur, pos, now);
    internal static bool FarmIsWalkingForwardForTest(AISkill cur, float now) => IsFarmWalkingForward(FsRun, cur, now);
    internal static bool RunTryFarmApproachForTest(World server, Entity player, float3 me, int2 at, string what, string why, string curKey, FarmRole role, bool designated, ref int searchBudget, FarmBuildBox box, out AICandidate walk, out bool running, out bool budgetExhausted, out bool approachDeferred)
        => TryFarmApproach(server, player, me, at, what, why, curKey, role, designated, ref searchBudget, box, out walk, out running, out budgetExhausted, out approachDeferred);
    internal static void RunLoadDesignatedHoeWalksForTest(World server, Entity player, float3 me, IReadOnlyList<int2> unseenHoe, string curKey, ref int searchBudget, FarmBuildBox box, Func<string, bool> isExcl, Action<AICandidate, FarmRowMeta> addCand)
        => LoadDesignatedHoeWalks(server, player, me, unseenHoe, curKey, ref searchBudget, box, isExcl, addCand);
    internal static void RunLoadPlanRoomOutWalksForTest(World server, Entity player, float3 me, IReadOnlyList<(int x, int y)> roomOut, string curKey, ref int searchBudget, FarmBuildBox box, Func<string, bool> isExcl, Action<AICandidate, FarmRowMeta> addCand)
        => LoadPlanRoomOutWalks(server, player, me, roomOut, curKey, ref searchBudget, box, isExcl, addCand);
    internal static DestApproachProbe RunFarmDestApproachProbeForTest(World server, Entity player, AIObservation o, string stickyTargetKey)
        => FarmDestApproachProbe(server, player, o, stickyTargetKey);
    internal static void RunFarmScriptEndedForTest(AISkill s, float now) => FarmScriptEnded(s, now);
    internal static HashSet<int2> RunFarmWorkTilesForTest(LifeSelection request, AIFarm.Snap snap) => FarmWorkTiles(Harness.World, Harness.Player, float3.zero, request, snap);
    internal static int FarmApproachDeferredCountForTest => FsRun.ApproachDeferredKeys.Count;
    internal static int FarmApproachExhaustedCountForTest => FsRun.ApproachExhaustedKeys.Count;
    internal static string FarmApproachHandbackPartialKeyForTest => FsRun.ApproachHandbackPartialKey ?? "";
    internal static int FarmLastApproachBlockRevForTest => FsRun.LastApproachBlockRev;
    internal static string FarmLastApproachBlockWhyForTest => FsRun.LastApproachBlock.Why ?? "";
    internal static void ArmFarmPendingStartForTest(AICandidate c, FarmRowMeta meta, FarmBuildBox box)
    {
        var run = FsRun;
        run.PendingStartRev = AIGoals.GoalRevision;
        run.PendingStartCandidate = c;
        run.PendingStartKey = c?.key ?? "";
        run.PendingStartMeta = meta;
        run.PendingStartBox = box;
    }
    internal static bool FarmStartArmedForTest => FsRun.PendingStartMeta != null;
    internal static FarmPick FarmLastDecisionForTest => FsRun.Decision;
    internal static List<string> FarmNeedToolItemsForTest => FsRun.Facts.NeedToolItems;
    internal static AICandidate FarmPendingPickForTest => FsRun.Pick;
    internal static FarmScriptState FarmStateForTest => FsRun.St;
    internal static void ResetFarmScriptForTest() { _fsRuns.Clear(); _retryAt = 0f; }
}
