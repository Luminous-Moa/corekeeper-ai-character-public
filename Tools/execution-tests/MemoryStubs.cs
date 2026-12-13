using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

// AIExperience members extracted in ExtractExperience.ps1 run on the real recorder in a fresh offline character directory.
internal static partial class RecordedExperience
{
    private static State S;
    internal static bool Enabled => S != null;
    internal static void Attach(ExpRecorder recorder) =>
        S = recorder == null ? null : new State { rec = recorder, world = recorder.World };
    private static ExpRecorder Rec(World server, Entity player) => S.rec;
    private static ExpCond Cond(World server, Entity player) => new ExpCond();
    private static string BiomeAt(World server, int2 tile) => "";
    private static (int miss, int st) CraftState(World server, Entity player, ObjectID item) => (-1, -1);
}

public static class AIExperience
{
    public static void FacilityOk(AIGoal goal, string mode, string item, string where)
    {
        if (RecordedExperience.Enabled) RecordedExperience.FacilityOk(goal, mode, item, where);
    }
    public static ExpRun FacilityRun(AIGoal goal) => RecordedExperience.Enabled ? RecordedExperience.FacilityRun(goal) : null;
    public static ExpRun OpenRun(World w, Entity p) => RecordedExperience.OpenRun(w, p);
    public static void Act(World w, Entity p, string run, AIActFact f) => RecordedExperience.Act(w, p, run, f);
    public static readonly List<(string instruction, string was, string now, int report, string trigger, string src)> OrderCalls = new List<(string, string, string, int, string, string)>();
    public static readonly List<(string text, string trigger)> ChatSaidCalls = new List<(string, string)>();
    public static readonly List<(string result, int report, string trigger, string decision, string reason)> PlanResultCalls = new List<(string, int, string, string, string)>();
    public static Action OnOrderHook;
    public static Action<string, string> OnPlanResultHook;
    public static void ResetForTest() { OrderCalls.Clear(); ChatSaidCalls.Clear(); PlanResultCalls.Clear(); OnOrderHook = null; OnPlanResultHook = null; RecordedExperience.Attach(null); }
    public static void GoalEnding(AIGoal goal, GoalEnd end)
    {
        Harness.Trace.Add("experience end " + end.Outcome);
        if (RecordedExperience.Enabled) RecordedExperience.GoalEnding(goal, end);
    }
    public static void GoalStarting(World w, Entity p, AIGoal oldGoal, AIGoal newGoal)
    {
        if (RecordedExperience.Enabled) RecordedExperience.GoalStarting(w, p, oldGoal, newGoal);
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

public static partial class AIActLog
{
    public static void FlushRunning(World server, Entity player) { }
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
