using System;
using System.Collections.Generic;
using System.Linq;

internal static partial class TestGroups
{
    // Blocks run in this order. The movement replay observers span several groups, and both
    // occurrences of GC and P1 must run when those names are selected.
    internal static IEnumerable<(string name, Action run)> InRunOrder() => new[]
    {
        Protocol, CraftPlanning, TileReads, CraftProgressAndChestMemory, GoalAndActionRules,
        InventoryAndMaintenance, TunnelSearch, ThreatAndOutcome, MemoryAndLogging, FarmPlotsAndTools,
        BaseStock, FarmRoutesAndFlow, ExecutionAndPlacement, ChatAndReports, DecisionSafety,
        RecordedRecovery, ChoiceAndPlanRegressions, SceneReplay, CombatModes, GameFactsAndProgress,
        MoveAndGatherReplay, MovementAndExploration,
        CraftingAndSmelting, FriendlyFire, SharedWorkAndBaseCraft, CombatScripts, BaseArea, BasePlans,
        BaseWidening, FarmPlans, RootGathering, ChestSorting, GatheringAndBaseWalls,
        OrdersAndMemoryDatabase, DigFill, BagTidyingAndUnusedGear, RailProtection,
        new (string, Action)[] { ("DESIG-C1", DesignatedOrderTests.RunC1), ("DESIG-C2", DesignatedOrderTests.RunC2), ("DESIG-C3", DesignatedOrderTests.RunC3), ("DESIG-C4", DesignatedOrderTests.RunC4) },
        new (string, Action)[] { ("NONE", NoneScriptTests.Run), ("STEPAREA", StepAreaWiringTests.Run), ("COOP", CoopBoardTests.Run) },
    }.SelectMany(block => block);
}
