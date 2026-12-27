using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

// AIExperience members extracted in ExtractExperience.ps1 run on the real recorder in a fresh offline character directory.
internal static partial class RecordedExperience
{
    private static State S;
    internal static bool Enabled => S != null;
    internal static void Attach(ExpRecorder recorder)
    {
        if (recorder == null) { S = null; return; }
        S = new State { rec = recorder, world = recorder.World, trackWorld = recorder.World };
        S.facilityNoPaths.CopyFrom(recorder.RestoredFacilityNoPaths);
    }
    private static ExpRecorder Rec(World server, Entity player) => S.rec;
    private static ExpCond Cond(World server, Entity player) => new ExpCond();
    private static string BiomeAt(World server, int2 tile) => "";
    private static List<string> PeopleNear(World server, Entity player) => new List<string>();
    private static void BossLeft(State s, ExpRecorder r, State.SeenBoss b, string why) { }
    private static (int miss, int st) CraftState(World server, Entity player, ObjectID item) => (-1, -1);
}

public static class AIExperience
{
    public static string CurrentOpenRunId() => RecordedExperience.Enabled ? RecordedExperience.CurrentOpenRunId() : "";
    public static void ChestOk(string postedRun, string mode, string item, int2 tile)
    {
        if (RecordedExperience.Enabled) RecordedExperience.ChestOk(postedRun, mode, item, tile);
    }
    public static int FacilityOkCallCount;
    public static void FacilityOk(AIGoal goal, string mode, string item, string where)
    {
        FacilityOkCallCount++;
        if (RecordedExperience.Enabled) RecordedExperience.FacilityOk(goal, mode, item, where);
    }
    public static ExpRun FacilityRun(AIGoal goal) => RecordedExperience.Enabled ? RecordedExperience.FacilityRun(goal) : null;
    public static ExpRun OpenRun(World w, Entity p) => RecordedExperience.Enabled ? RecordedExperience.OpenRun(w, p) : null;
    public static long Act(World w, Entity p, string run, AIActFact f) => RecordedExperience.Enabled ? RecordedExperience.Act(w, p, run, f) : -1;
    internal static void ActAround(World w, Entity p, AIActFact f) { if (RecordedExperience.Enabled) RecordedExperience.ActAround(w, p, f); }
    public static void NoteFacilityNoPath(AIGoal goal, (int id, int x, int y) way, long actId)
    {
        if (RecordedExperience.Enabled) RecordedExperience.NoteFacilityNoPath(goal, way, actId);
    }
    public static bool TryFindLiveFacilityNoPath(AIGoal goal, World server, Entity player, float now, out FacilityNoPathRef entry)
    {
        entry = default;
        return RecordedExperience.Enabled && RecordedExperience.TryFindLiveFacilityNoPath(goal, server, player, now, out entry);
    }
    public static long CurrentFailToken() => RecordedExperience.Enabled ? RecordedExperience.CurrentFailToken() : 0;
    public static ReportFailRefSnapshot SnapshotFailRefs(IReadOnlyList<(int id, int x, int y)> liveNoPaths, HashSet<long> keepTokens = null)
        => RecordedExperience.Enabled ? RecordedExperience.SnapshotFailRefs(liveNoPaths, keepTokens) : null;
    public static readonly List<(string instruction, string was, string now, int report, string trigger, string src)> OrderCalls = new List<(string, string, string, int, string, string)>();
    public static readonly List<(string text, string trigger)> ChatSaidCalls = new List<(string, string)>();
    public static readonly List<(string result, int report, string trigger, string decision, string reason)> PlanResultCalls = new List<(string, int, string, string, string)>();
    public static Action OnOrderHook;
    public static Action<string, string> OnPlanResultHook;
    public static void ResetForTest() { FacilityOkCallCount = 0; OrderCalls.Clear(); ChatSaidCalls.Clear(); PlanResultCalls.Clear(); OnOrderHook = null; OnPlanResultHook = null; RecordedExperience.Attach(null); AIReportGather.LiveNoPathsForTest = null; }
    public static void GoalEnding(AIGoal goal, GoalEnd end)
    {
        Harness.Trace.Add("experience end " + end.Outcome);
        if (RecordedExperience.Enabled) RecordedExperience.GoalEnding(goal, end);
    }
    public static void GoalStarting(World w, Entity p, AIGoal oldGoal, AIGoal newGoal, long endSeq = 0, long timelineSeq = 0)
    {
        if (RecordedExperience.Enabled) RecordedExperience.GoalStarting(w, p, oldGoal, newGoal, endSeq, timelineSeq);
    }
    public static void NoteUseCarried(AIGoal g, int carried)
    {
        if (RecordedExperience.Enabled) RecordedExperience.NoteUseCarried(g, carried);
    }
    public static void StepNotStarted(World w, Entity p, PlanStep st, StepResult r)
    {
        Harness.Trace.Add("experience not started " + r.Outcome);
        if (RecordedExperience.Enabled) RecordedExperience.StepNotStarted(w, p, st, r);
    }
    public static void PlanResult(string result, int report, string trigger, string decision, string goal, string why, string say, string reason, float secs, string recall = null, IList<string> about = null)
    {
        PlanResultCalls.Add((result, report, trigger, decision, reason));
        Harness.Trace.Add($"plan result {result} {decision}");
        if (RecordedExperience.Enabled) RecordedExperience.PlanResult(result, report, trigger, decision, goal, why, say, reason, secs, recall, about);
        OnPlanResultHook?.Invoke(result, decision);
    }
    public static void OnReset(string why = null, int lastReport = 0, IList<int> closedIds = null, bool joined = false)
    {
        Harness.Trace.Add($"experience reset {why} lastReport={lastReport}");
        if (RecordedExperience.Enabled) RecordedExperience.OnReset(why, lastReport, closedIds, joined);
    }
    public static void Order(string instruction, string was, string now, string why, int report, string trigger, IList<string> about = null, string src = "llm", string extra = null, bool noLoad = false)
    {
        OrderCalls.Add((instruction, was, now, report, trigger, src));
        if (RecordedExperience.Enabled) RecordedExperience.Order(instruction, was, now, why, report, trigger, about, src, extra, noLoad);
        OnOrderHook?.Invoke();
    }
    public static void ChatSaid(string text, string trigger, IList<string> about = null) => ChatSaidCalls.Add((text, trigger));
    internal static ChatFileExtra ChatExtra(string full, int[] tile) => null;
    internal static int[] TileNow() => null;
    public static void Problem(string text, string say, int report, string trigger) => Harness.Trace.Add($"problem #{report} {text}");
}

public static partial class AIInventory
{
    internal static string RecipientName(World w, Entity p, string where) => "host";
}

public static partial class AIBody
{
    public static string HostName() => "host";
}

public static partial class AIMemory
{
    public static int CountOres(ObjectID id) => 0;
}

public static partial class AISmelt
{
    internal static int TookFor(AIGoal g) => ReceivedUnits;
}

public static partial class AIPlanner
{
    internal static void SmeltHoldAfterAnswer(string decision) { }
}

public static partial class AITestSwitches
{
    public static bool ActLog = true;
}

public static partial class AIDetonate
{
    internal static Func<bool> LockedForTest;
}

internal static partial class AIReportGather
{
    internal static List<(int id, int x, int y)> LiveNoPathsForTest;
    internal static List<(int id, int x, int y)> CaptureNoPathsNow(World server, Entity player, float nowT) => LiveNoPathsForTest;
}
