// 사용자 결정 D-K5b (2026-11-15, 기지자원동기화 live-k5/cause.md 3-1 · 3-3 · 3-4 (나)): the T1 tidy keeps in the bag what this plan's
// take steps took out (the host's ask or the member's own); more of the item than that, and a material no take of the plan brought,
// is tidied as before (5-2 '남는 자원'). The scene of K5 R / S3a: 'take CopperBar 2 chest:…' the last step, at the main base.
using System.Collections.Generic;

public static class TidyTakenTests
{
    static string Txt(List<TidyPut> l) => string.Join(",", l.ConvertAll(x => $"{x.Item}:{x.Put}/keep{x.Keep}"));

    public static void Run()
    {
        // the plan of the R scene: one take, ended well (the last step) at the main base → T1 runs
        var ended = new List<PlanStep> { new PlanStep("take", "CopperBar", 2, "chest:-92,32") };
        var queue = new AIPlanQueue(); queue.Set("host", ended);
        var taken = TidyBagNeeds.Taken(queue, true);
        int Took(string it) => taken.TryGetValue(it, out int n) ? n : 0;
        bool t1 = AIPlanShare.T1(true, false, true, "");
        var none = new List<PlanStep>();
        var needs = new TidyBagNeeds(none, null, taken);
        TidyItem Item(string it, int bag) => needs.Row(it, ShareKind.Material, bag, 0, out _);

        // the bag holds just what was taken: nothing to tidy (before D-K5b: store CopperBar keep=0, Put 2 — the loop of R / S3a)
        var p1 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 2) }, null);
        var before = AIShareRules.TidyPlan(new List<TidyItem> { new TidyItem { Item = "CopperBar", Kind = ShareKind.Material, Bag = 2, PlanNeed = AIShareRules.PlanNeed("CopperBar", 0, none) } }, null);
        Program.Check(t1 && Took("CopperBar") == 2 && p1.Count == 0 && Txt(before) == "CopperBar:2/keep0",
            $"TIDYT-1. T1 after 'take CopperBar 2': the 2 taken stay in the bag (Put 0; without the taken count: {Txt(before)})");
        // more in the bag than was taken: the rest is tidied, the taken kept (keep=2)
        var p2 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 5) }, null);
        Program.Check(Txt(p2) == "CopperBar:3/keep2", $"TIDYT-2. took 2, bag 5: Put 3, keep 2 ({Txt(p2)})");
        // a material the plan did not take (OFF's Wood): tidied as now
        var p3 = AIShareRules.TidyPlan(new List<TidyItem> { Item("CopperBar", 2), Item("Wood", 7) }, null);
        Program.Check(Txt(p3) == "Wood:7/keep0", $"TIDYT-3. Wood no take brought: Put 7 as before; CopperBar kept ({Txt(p3)})");

        // PlanTaken: chest takes only (smelt / cook take are not), summed per item, a count left out is 1; T2's plan need unchanged
        var mixed = AIShareRules.PlanTaken(new List<PlanStep> {
            new PlanStep("take", "Wood", 4, "chest:InventoryChest@-76,38"), new PlanStep("craft", "WoodenWorkBench", 1), new PlanStep("take", "Wood", 3),
            new PlanStep("take", "Fiber", 0), new PlanStep("smelt", "CopperBar", 2, "station:Furnace@0,0", mode: "take"), new PlanStep("cook", null, 2, "pot:CookingPot@3,4", mode: "take"), null });
        Program.Check(mixed.Count == 2 && mixed["Wood"] == 7 && mixed["Fiber"] == 1 && !mixed.ContainsKey("CopperBar") && AIShareRules.PlanTaken(null).Count == 0
            && AIShareRules.PlanNeed("Wood", 4, new List<PlanStep> { new PlanStep("gather", "Wood", 40) }) == 40 && AIShareRules.PlanNeed("Wood", 0, none, 3) == 3 && AIShareRules.PlanNeed("Wood", 0, none, -2) == 0,
            "TIDYT-taken. PlanTaken: the take steps' counts by item (Wood 4 + 3, Fiber count left out → 1), no smelt / cook take; PlanNeed with no taken as before, taken added");

        Program.Check(TidyBagNeeds.Taken(queue, false).Count == 0 && queue.Current == ended[0],
            "T2 protects only finished takes. Including the current take at step completion leaves the queue unchanged");
        var walk = new ShareWalk(); walk.LaterBagUse["Wood"] = 9; walk.UnknownNeed.Add("Furnace");
        var rest = new List<PlanStep> { new PlanStep("gather", "Wood", 7) };
        var fromWalk = new TidyBagNeeds(rest, walk, mixed, new HashSet<string> { "Wood" });
        var wood = fromWalk.Row("Wood", ShareKind.Material, 30, 2, out int got);
        var furnace = fromWalk.Row("Furnace", ShareKind.Station, 1, 0, out _);
        var fromNames = new TidyBagNeeds(rest, null, mixed, new HashSet<string> { "Furnace" });
        var fromEnd = new TidyBagNeeds(null, null, null);
        Program.Check(got == 7 && wood.PlanNeed == 16 && wood.Bag == 30 && wood.Owed == 2 && !wood.NeedUnknown && furnace.NeedUnknown
            && fromNames.Row("Wood", ShareKind.Material, 30, 2, out _).PlanNeed == 14
            && fromNames.Row("Furnace", ShareKind.Station, 1, 0, out _).NeedUnknown
            && !fromEnd.Row("Furnace", ShareKind.Station, 1, 0, out _).NeedUnknown,
            "A matching walk supplies later use and unknown costs. Without one, the caller's protected names apply. A completed plan has no later needs");
    }
}
