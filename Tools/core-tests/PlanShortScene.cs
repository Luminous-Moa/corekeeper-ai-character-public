// Minimal game-API stand-ins for running the real AIPlanner.PlanShortGather, WalkStepsReadOnly, and
// RunningDoneReadOnly production methods extracted into namespace PlanShortScene.
using System;
using System.Collections.Generic;

namespace PlanShortScene
{
    public sealed class World { }
    public struct Entity { }
    public sealed class StockSnap { public List<StockChest> Chests = new List<StockChest>(); public List<StockPart> Parts = new List<StockPart>(); }

    public static class AITestSwitches
    {
        public static bool ChestSortActive = false;
    }

    public static class AIPlayerSpikeMod
    {
        public static readonly List<string> Errors = new List<string>();
        public static void LogError(string msg, Exception e) => Errors.Add(msg + ": " + e?.Message);
    }

    public static class AISmelt
    {
        public sealed class Known { }
        public static int PutUnits, ReceivedUnits;
        public static void StepProgressReadOnly(out int put, out int got) { put = PutUnits; got = ReceivedUnits; }
    }

    public static class AIMemory
    {
        public sealed class Station { }
    }

    public static class AIShare
    {
        public static int OwedForOthersReadOnly(string item) => 0;
    }

    public sealed class AIGoal
    {
        public bool IsReal;
        public GoalKind kind;
        public string source = "";
        public string mode = "", item = "";
    }

    public static class AIPlaceGoal
    {
        public static int Placed;
        public static int PlacedSinceStart(string item) => Placed;
    }

    public static class AIGoals
    {
        public static AIGoal Goal = new AIGoal();
    }

    public static class AIInventory
    {
        public static Func<AIGoal, int> MovedForGoalFn;
        public static bool OwnsGoal(AIGoal g) => g != null && (AIGoalKinds.IsInventory(g.kind) || g.kind == GoalKind.Store);
        public static int MovedForGoal(AIGoal g) => MovedForGoalFn != null ? MovedForGoalFn(g) : 0;
    }

    public sealed class ReportFacts
    {
        public StockSnap StockSnap = new StockSnap();
        public List<ShareBase> SharedBases = new List<ShareBase>();
        public Func<ShareBase, float, float, bool?> BaseAreaHook;
        public List<AISmelt.Known> Stations = new List<AISmelt.Known>();
        public List<AIMemory.Station> MemoryStations = new List<AIMemory.Station>();
        public List<AIMemory.Station> PlanStations;
        public GoalFacts Goal = new GoalFacts();
        public ReportStockFacts Stock = new ReportStockFacts();
        public bool PlanShortActiveOwnsGoal;
        public Dictionary<string, int> PlanShortCurrentMissing;
        public bool StepOk;
        public long StepGot;
    }

    public static partial class AIPlanner
    {
        public sealed class State
        {
            public AIPlanQueue Plan = new AIPlanQueue();
        }

        public static State S = new State();
        public static PlanWorld NextWorld = new PlanWorld();
        public static List<AIMemory.Station> LastMemStations;

        private static PlanWorld PlanWorldReadOnly(
            World server, Entity player, IList<PlanStep> steps,
            List<AISmelt.Known> knownStations, List<AIMemory.Station> memStations,
            List<StockChest> stockChests, List<StockPart> stockParts,
            List<ShareBase> bases, Func<ShareBase, float, float, bool?> area)
        {
            LastMemStations = memStations;
            return NextWorld;
        }

        public static void Reset(PlanWorld world)
        {
            S = new State();
            NextWorld = world ?? new PlanWorld();
            LastMemStations = null;
            AITestSwitches.ChestSortActive = false;
            AIPlayerSpikeMod.Errors.Clear();
            AIGoals.Goal = new AIGoal();
            AISmelt.PutUnits = 0;
            AIPlaceGoal.Placed = 0;
            AISmelt.ReceivedUnits = 0;
            AIInventory.MovedForGoalFn = null;
        }
    }
}
