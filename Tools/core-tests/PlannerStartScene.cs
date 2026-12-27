// The planner entry methods compile from the mod sources (SrcCut). Only game reads, goal installation and gate
// decisions are supplied here. Each row records the step a gate received and the shared walk's dirtiness.
using System.Collections.Generic;

static partial class PlannerStartScene
{
    private struct World { }
    private struct Entity { }
    private static class S
    {
        public static bool _shareWalkDirty, _planNext;
        public static bool _startCurrent { set { if (value) Mark("next-tick"); } }
        public static class Plan
        {
            public static bool Active => true;
            public static int Count => 2;
            public static int Index => 1;
            public static bool HasNext => scenario != "covered-last";
            public static string Source => scenario == "tidy-host" ? "host" : "llm:test";
            public static PlanStep Current;
            public static PlanStep Advance() { Mark("advance"); return Current; }
            public static PlanStep RestartStep => null;   // 막힘 결과: the held step to start again (none here)
            public static int RestartDone => 0;
            public static void ClearRestart() { }
            public static bool IsFirst(PlanStep st) => ahead;
            public static string KindOf(PlanStep st) => scenario == "soft" || scenario == "tidy-code" ? AIPlanShare.Deposit : null;
            public static bool ReplaceTidy(PlanStep step, IList<PlanStep> rows)
            {
                Mark("replace");
                if (scenario == "tidy-replaced" || Current != step) return false;
                Current = rows[0];
                return true;
            }
            public static class Interleave { public static void Budget(bool on, float now) => Mark("budget"); }
        }
    }
    private static class AIBrain
    {
        public static class Goal { public static bool IsReal; }
        public static void CancelPendingChoices(string why) => Mark(why);
        public static bool IsIdleDepositInFlight() => false;
    }
    private static class AIGoals { public static object Goal => null; public static void ClearGoal(GoalEnd end) => Mark(end.Why + "-" + end.Outcome); }
    private static class AIInventory { public static void CarryUseProgress(object goal, int done) { } }
    private static class AIBody { public static void Stop(World w, Entity e, float now, string why, bool hard) => Mark(why + "-" + hard); }
    private static class AIAgent { internal class Agent { public string Name => "Claude"; } public static Agent Cur = new Agent(); }
    private static class AIDetonate { public static bool LockedFor(object agent) => false; }
    private static class AIPlayerSpikeMod
    {
        public static void Log(string message) { }
        public static void LogError(string message, System.Exception e) { }
    }
    private static class GoalSource { public static bool IsLlm(string source) => source.StartsWith("llm"); }

    private static string scenario;
    private static bool ahead;
    private static readonly List<string> trace = new List<string>();
    private static void Mark(string action) => trace.Add(action);
    private static PlanStep ShareBeforeStep(World w, Entity e, PlanStep st, bool isFirst)
    { Mark(isFirst ? "share-first" : "share"); return scenario == "replace" ? new PlanStep("store", "deposit", 1) : st; }
    private static PlanStep DeferReturnBefore(World w, Entity e, PlanStep st)
    { Mark("defer-" + st.Item); return scenario == "replace" ? new PlanStep("store", "return", 1) : st; }
    // CoveredTakeGate is the planner's own (SrcCut); what it calls:
    private static long AddEventRecord(EventRecord draft, bool force = true, bool preserveGoalRev = false)
    {
        if (draft != null) Mark("event:" + AIReportEvents.RenderEvent(draft, 0, 0));
        return 1;
    }
    private static void OnGoalEnded(World w, Entity e, string trigger, string goalText, string why, string source) => Mark("ended-" + trigger + ":" + why);
    private static int BagTotalOf(World w, Entity e, string item) => 6;
    private static bool ChestStepGate(World w, Entity e, PlanStep st) { Mark("chest-" + st.Item); return scenario == "chest"; }
    private static List<PlanStep> TidyRows(World w, Entity e, out ChestBlock block)
    {
        Mark("tidy");
        if (scenario == "tidy-read") throw new System.InvalidOperationException();
        block = scenario == "tidy-way" ? ChestBlock.FromErrand(ErrandFailKind.WalkBlocked, "way")
            : scenario == "tidy-full" || scenario == "tidy-part" ? ChestBlock.FromErrand(ErrandFailKind.ChestFull, "full")
            : scenario == "tidy-unknown" ? ChestBlock.Unknown() : null;
        if (scenario == "tidy-empty" || block != null && scenario != "tidy-part") return new List<PlanStep>();
        return new List<PlanStep> { new PlanStep("store", "Wood", 0, "chest:1,1", keep: 3) };
    }
    private static void RoutePass(World w, Entity e, PlanStep st, string why) => Mark("pass");
    private static bool StoreRouteGate(World w, Entity e, ref PlanStep st, float now)
    { Mark("route-" + st.Item); if (scenario == "replace" || scenario == "owed") st = new PlanStep("store", "routed", 1); return scenario == "route"; }
    private static bool OwedStoreGate(World w, Entity e, PlanStep st) { Mark("owed-" + st.Item); return scenario == "owed"; }
    private static string TakeForInvalidUseWhy(PlanStep st) => null;
    private static bool IsInvalidUseStep(PlanStep st) => false;
    private static string CheckGoal(World w, Entity e, PlanStep st, int count)
    {
        Mark("check-" + st.Item + (st.Do == "take" ? "-" + count : "") + (S._shareWalkDirty ? "-dirty" : "-clean"));
        if (scenario != "reject" && scenario != "soft") return null;
        AIStepShort.Mark();
        return "unavailable";
    }
    private static bool C5Fill(World w, Entity e, PlanStep st, string bad) { Mark("fill-" + bad); return false; }
    private static void SoftSkip(World w, Entity e, PlanStep st, string kind, string reason) => Mark("skip-" + st.Item);
    private static bool K1PutBack(World w, Entity e, float now, string reason, K1PutBackKind kind, double elapsedSec = 0d, double leftAtStartSec = 0d, string trigger = "", string detail = "", bool orphaned = false) { Mark("back"); return true; }
    private static void StepCannotStart(World w, Entity e, float now, PlanStep st, string bad, bool queue) => Mark("fail-" + bad);
    private static void StepCannotStart(World w, Entity e, float now, PlanStep st, string bad, bool queue, ChestBlock block)
        => Mark("blocked-" + block.Kind + "-" + block.MoveBlocked);
    private static void SetGoalFrom(World w, Entity e, PlanStep st, int count, string source) => Mark("goal-" + st.Item + (st.Do == "take" ? "-" + count : ""));
    private static void ApplyStepExtras(PlanStep st) { }
    private static void FacilityClaimSpills(string src, int fromIndex = -1) { }

    // take CopperBar 6 base:main with covered of it brought by the preparation in front of it
    static PlanStep Take(int covered) => new PlanStep("take", "CopperBar", 6, "base:main") { Covered = covered };

    internal static string DeferFirst(bool running)
    {
        trace.Clear();
        AIBrain.Goal.IsReal = running;
        bool ended = DeferReceivedFirstStep(default, default, 1f, "end", "cancel", "stop");
        AIBrain.Goal.IsReal = false;
        return string.Join(" ", trace) + " ended=" + ended;
    }

    internal static string Run(string entry, string decision, bool first = false)
    {
        trace.Clear();
        ahead = first;
        scenario = decision;
        bool wasShort = AIStepShort.Marked;
        S._shareWalkDirty = false;
        S.Plan.Current = decision == "covered" || decision == "covered-last" ? Take(6) : decision == "partial" ? Take(4) : new PlanStep("store", "store", 1);
        if (decision == "tidy-base") S.Plan.Current = new PlanStep("store", null, -1, AIWorldBaseSet.MainId);
        else if (decision.StartsWith("tidy-")) S.Plan.Current = new PlanStep("store", null, -1, AIBasePick.Main);
        switch (entry)
        {
            case "next": StartNextStep(default, default, 1f); break;
            case "moved": StartMovedStep(default, default, 1f); break;
            case "current": StartCurrentStep(default, default, 1f); break;
            default: throw new System.ArgumentOutOfRangeException(nameof(entry));
        }
        if (wasShort) AIStepShort.Mark(); else AIStepShort.Clear();
        return string.Join(" ", trace);
    }
}
