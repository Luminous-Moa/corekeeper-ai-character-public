using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] FarmPlotsAndTools =
    {
        ("FPL", FarmPlotsTests.Run),   // 밭 공용 (2026-11-28): the world's shared field ledger, the field to tend, the crop rule, the host order's place
        ("FP", FarmPlotOrderTests.Run),   // farmstale (2026-11-14): the new plot order in Core, the hoe check of SelectionStale
        ("VR", ViewRectTests.Run),   // 시야 범위 맞추기 (2026-12-03): Core/AIViewRect — the tiles CanSee sees as one rectangle, every view scan through it
        ("HR", FarmHoeRuleTests.Run),   // farmhoe (2026-11-14): a chosen tile a hoe press of this run dug is this run's work
        ("RG", FarmRangeTests.Run),
        ("FA", FarmApproachTests.Run),   // farmrange 6 (2026-11-14): the farm skill's walk and aim clock (base14e fill loop)   // farmrange (2026-11-14): a farm tool press over its whole area (start, predicted action, before/after)
        ("FK", FarmFixTests.Run),   // farmfix (2026-11-14): base14e2 live defects B (RootPlant, harmful hoe press held back, not chosen again) and A (no-change cap, hit reach)
    };

    static readonly (string, Action)[] FarmRoutesAndFlow =
    {
        ("FD", FarmDefectTests.Run),   // farmdefect (2026-11-16): base14g farm defects 7 / 2 / 1 (area step end, goal rect bound, empty step)
        ("FR", FarmRouteTests.Run),   // farmroute (2026-11-16): a far field with no way is not searched again every judgement (c3c4 P1 D-a)
        ("FF", FarmFlowTests.Run),   // farmflow C1 (2026-11-15): FarmSkill.Tick's order as Core AIFarmFlow, run on FakeFarmGame (FF0 = the old Tick)
        ("FM3D", FarmMemory3dTests.Run),
    };

    static readonly (string, Action)[] FarmPlans =
    {
        ("FARMPLAN", FarmPlanTests.Run),   // 기지 설계 ①단계 B6 (Core/AIFarmPlanRules.cs, BasePlanTool.cs): the farm_plan text and check, the offline B6 cases and their check (path, farm room, keep, coordinates)
        ("FARMROOT", FarmRootTests.Run),   // the plan's empty tiles by one seed count (the end, the fetch, the failed fetches and walks), a big root over a plot (cut, not watered or planted; a crop plot kept)
        ("FARMVIEW", FarmPlanViewTests.Run),   // 기지 설계 ①단계 B11 (Core/AIFarmPlanView.cs, patches in AIFarmPlanFacts.Attach, AIFarmPlotOrder.PlanRoom; AIFarm.cs · AIBasePlan.cs lines): the farm goal by the farm plan — Want · SeedsAvail · the end (M5 · N4) · the hoe's tiles (M6 · H9) · plant on the patch · the walk (G8) · the widen line (G9 · N3)
        ("GROUNDFIX", FarmGroundFixTests.Run),   // the ground fix's rules (Core/AIFarmGroundFix.cs): a new tile, the pit row, the dig's limits, the fill and its put back, the pit fill (owner, taking over, filler, first tick, water), the book
        ("FARMBEDS", FarmBedsTests.Run),   // the farm_plan answer's beds (Core/AIFarmBeds.cs): the shape, the bed tiles, the crop's tiles, the 40 fix cap, the block simulation, no beds, off, not known, widening
        ("FRC", FarmRootConfirmTests.Run), // pre-execution 1-time confirmation gate for root-spreading seed planting outside farm_plan.Crops
        ("FS", FarmScriptTests.Run),       // farm step script rules (Core/AIFarmScript.cs): auto priority, seed selection, hoe+GroundFix, end contract, stall & interrupts
        ("TB", TileBlockerRulesTests.Run), // generic tile-blocker classification, transient deferral, and failure detail formatting
    };
}
