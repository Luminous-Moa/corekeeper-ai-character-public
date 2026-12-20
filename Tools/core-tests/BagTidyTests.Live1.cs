// Default storage decisions are made only when the plan reaches store.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BagTidyTests
{
    public static void RunLive1()
    {
        var defaults = new[] { ShareKind.Seed, ShareKind.Chest, ShareKind.Explosive, ShareKind.Other };
        Check(defaults.All(k => AIShareRules.KeepOn(k) == 0), "LIVE1 D1-1 the default keep count still applies at execution");
        string rep = Src("AIPlanner.BagTidy.cs"), rows = Src("AIShare.BagTidy.cs");
        Check(!rows.Contains("TidyAskRows(") && !rows.Contains("PutRowsTo(")
              && !rep.Contains("MaterialPlans") && !rep.Contains("PutTold") && !rep.Contains("tidy_put"),
            "LIVE1 D1-2 no storage preview or destination lookup when gathering a report");
        Check(AIReportGear.BagTidyJson(new BagTidyDraft(), new ReportGearFacts(), null) == "",
            "LIVE1 D1-3 ordinary bag items without a gear question or stash settings add no field");

        // Counts taken by the plan remain protected when it explicitly requests storage.
        var m = AIShareRules.PlanTaken(new[] { new PlanStep("take", "HeartBerrySeed", 3) });
        var t3 = AIShareRules.TidyPlan(new List<TidyItem> { new TidyItem { Item = "HeartBerrySeed", Kind = ShareKind.Seed, Bag = 3, On = true,
            PlanNeed = AIShareRules.PlanNeed("HeartBerrySeed", 0, new List<PlanStep>(), m["HeartBerrySeed"]) } }, null);
        Check(t3.Count == 0, $"LIVE1 D3 the 3 seeds taken by the plan stay in the bag ({Txt(t3)})");
    }
}
