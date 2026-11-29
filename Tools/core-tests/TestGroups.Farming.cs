using System;

internal static partial class TestGroups
{
    static readonly (string, Action)[] FarmPlotsAndTools =
    {
        ("FP", FarmPlotOrderTests.Run),   // farmstale (2026-11-14): the new plot order in Core, the hoe check of SelectionStale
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
    };

    static readonly (string, Action)[] FarmPlans =
    {
        ("FARMPLAN", FarmPlanTests.Run),   // 기지 설계 ①단계 B6 (Core/AIFarmPlanRules.cs, BasePlanTool.cs): the farm_plan text and check, the offline B6 cases and their check (path, farm room, keep, coordinates)
        ("FARMVIEW", FarmPlanViewTests.Run),   // 기지 설계 ①단계 B11 (Core/AIFarmPlanView.cs, patches in AIFarmPlanFacts.Attach, AIFarmPlotOrder.PlanRoom; AIFarm.cs · AIBasePlan.cs lines): the farm goal by the farm plan — Want · SeedsAvail · the end (M5 · N4) · the hoe's tiles (M6 · H9) · plant on the patch · the walk (G8) · the widen line (G9 · N3)
    };
}
