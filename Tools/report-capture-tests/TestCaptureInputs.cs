// TestCaptureInputs — shared input builders for report-capture-tests (AISmelt.Known, ReportFacts).
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

internal static class TestCaptureInputs
{
    public static AISmelt.Known SmeltKnown(
        string key,
        ObjectID id,
        int x,
        int y,
        Entity? liveEntity = null,
        SmeltView view = null)
        => new AISmelt.Known
        {
            key = key,
            id = id,
            tile = new int2(x, y),
            live = liveEntity.HasValue ? new AISmelt.Live { entity = liveEntity.Value } : null,
            view = view,
        };

    public static ReportFacts GearReportFacts(
        List<GearItem> gearItems,
        long unix = 1000,
        int maintUse = 0,
        GoalFacts goal = null)
        => new ReportFacts
        {
            Unix = unix,
            O = new AIObservation(),
            GearItems = gearItems,
            MaintUse = maintUse,
            Goal = goal,
        };
}
