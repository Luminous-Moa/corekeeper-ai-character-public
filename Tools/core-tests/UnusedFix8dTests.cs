// unusedfix-8d (2026-11-20, 합본 ⑩ 실기 900c55a4 live-result.md 0절 · R1 t=1475.8~1477.6 · W-a3 · W-b · W-c): the maintain repair goal closed as done
// on the very tick its scrap take ("수리에 쓸 폐품 조각 1개를 공용 상자 chest:-76,35에서 꺼냄") ended — 4 of 4, no repair. The take row carried the repair's
// life selection (AIMaintenance.ExactCandidate: fetch.life = chosen), so AILife.Ended recorded the take's confirmed work (1 ScrapPart) as the
// repair's work 1 of 1 and AIMaintenance.GoalDone saw the request satisfied. The take is a preparation: it now carries no life selection
// (AIRepairFacts.FetchLife); the goal completes as before only by the repair's own result (its durability seen changed).
using System;
using System.Collections.Generic;
using System.Linq;

public static class UnusedFix8dTests
{
    static void Check(bool ok, string what) => Program.Check(ok, "UF8D " + what);
    sealed class Result : ILifeResult { public int ConfirmedWork { get; set; } public int ConfirmedReceived { get; set; } public int RequestedWork { get; set; } public string ResultStage { get; set; } = ""; }

    // AILife.RequestSatisfied (a game file) is: MatchesGoal && Goal is AIGoal && count > 0 && Remaining == 0 — a selection that is not the goal's is never satisfied
    static bool AILife_RequestSatisfied(LifeSelection s) => s != null && s.MatchesGoal && s.Goal != null;
    public static void Run()
    {
        var goal = new object(); var progress = new LifeProgress(); progress.Reset(goal, 17);
        var repair = new LifeSelection { Branch = "maintenance", Mode = "repair", Item = "WoodSword", Slot = 12, Where = "station:SalvageAndRepairStation@-81,33", Goal = goal, GoalRevision = 17, MatchesGoal = true, RequestedCount = 1 };
        // 1. the scrap take ends (the errand's ConfirmedWork 1, ConfirmedReceived 1) under the selection its row carries
        var fetchLife = AIRepairFacts.FetchLife(repair, 1);
        bool recorded = fetchLife != null && progress.Record(101, fetchLife, new Result { ConfirmedWork = 1, ConfirmedReceived = 1, RequestedWork = 1, ResultStage = "가방·파우치 수령 확인" });
        Check(!recorded && progress.Remaining(repair, 1) == 1, $"R1 the scrap take done: the repair goal stays open (live: '정확 장비 정비 작업1의 실제 결과 확인' on the take's tick) — remaining {progress.Remaining(repair, 1)}");
        // 2. the repair itself ends: its result completes the goal (the repair completion rule as before)
        bool repaired = progress.Record(102, repair, new Result { ConfirmedWork = 1, RequestedWork = 1, ResultStage = "수리 확인" });
        Check(repaired && progress.Remaining(repair, 1) == 0, "R1 then the repair's own result: the goal done (remaining 0)");
        Check(fetchLife != null && !fetchLife.MatchesGoal && fetchLife.Goal == null && fetchLife.Branch == "inventory" && fetchLife.Mode == "take" && fetchLife.Item == "ScrapPart" && fetchLife.GoalRevision == 17 && !AILife_RequestSatisfied(fetchLife),
            "R1 · 8d 중-1 the take row carries a selection of its own (inventory / take ScrapPart, not the goal's): a life row, its work never the repair's");
        // code-review-8d 중-1: life list open + maintain goal + bag short of scrap — the fetch row (a life row by its selection) survives the tree-only rule;
        // a plain bag row (no selection) is left out as before
        var rows = new List<(string kind, string key, string tree)> { ("inventory", "inventory:errand_take:-76,35:1648:-1:-1:1", fetchLife != null ? "life" : "bag"), ("inventory", "inventory:errand_store:x", "bag"), ("life_nav", "life:1:close", "life") };
        AIFieldChoices.TreeOnly(rows, false, true, false, false, 80, out bool[] keepRows);
        string loop = BagTidyTests.Src("AIBrain.Loop.Build.cs");
        Check(BagTidyTests.Src("AILife.cs").Contains("=> selection?.MatchesGoal == true && selection.Goal is AIGoal g && g.count > 0 && Remaining(selection) == 0;") && BagTidyTests.Src("AILife.cs").Contains("if (s.Cursor.Open && r.ConfirmedWork == 0 && r.ConfirmedReceived == 0)"),
            "8d 하-1 wiring: RequestSatisfied needs the goal's selection (never the fetch's); a failed bound run closes the open list and counts repeats for the upper LLM (the fetch now reaches it)");
        Check(keepRows[0] && !keepRows[1] && keepRows[2] && loop.Contains("c.kind == \"life_nav\" || c.life != null ? \"life\""),
            "8d 중-1 the life list open: the scrap fetch row stays (a life row: TreeOnly maps c.life != null to the life tree), a bag row without a selection is left out");
        string mt = BagTidyTests.Src("AIMaintenance.cs");
        Check(mt.Contains("fetch.life = AIRepairFacts.FetchLife(chosen, fetch.itemCount);") && mt.Contains("bool done = AILife.RequestSatisfied(selected);"), "wiring: the fetch row's life from FetchLife; GoalDone still by the request's confirmed work");
        // (a) 12-4 "chests give 51" while the table said 40: remembered counts capped by what maintain_options says it may use of the shared stock
        var two = new List<AIRepairFacts.ScrapChest> { new AIRepairFacts.ScrapChest { Key = "chest:-76,35", X = -76, Y = 35, Seen = 40, May = 40 }, new AIRepairFacts.ScrapChest { Key = "chest:-90,20", X = -90, Y = 20, Seen = 11, May = 11 } };
        var capped = AIRepairFacts.PlanScrap(two, 1, -81, 33, -80, 33, 40); var uncapped = AIRepairFacts.PlanScrap(two, 1, -81, 33, -80, 33);
        Check(uncapped.Total == 51 && capped.Total == 40 && capped.Take == 1 && capped.TakeKey == "chest:-76,35" && AIRepairFacts.PlanScrap(two, 1, -81, 33, -80, 33, 0).Take == 0,
            $"(a) the chests' total capped by the usable shared count ({uncapped.Total} → {capped.Total}); none usable: no take");
        Check(mt.Contains("var plan = AIRepairFacts.PlanScrap(chests, shortBy, station.x, station.y, me.x, me.y, usable);") && mt.Contains("usable = Math.Max(0, AIShare.Usable(ObjectID.ScrapPart.ToString()).MineChestNow);"), "(a) wiring: the cap is AIShare.Usable (as ScrapHad's 공용)");
        // (c) 12-6 a station in the bag: maintain_options says it as the repair facts do, no ⑤ build line
        var gc = new GearCase { Id = "WoodPantsArmor", Place = "슬롯 12", Amount = 0, Max = 100, RepairScrap = 1, RepairAt = AIRepairFacts.InBagWords };
        string line = AIGearCompare.Line(gc, new ScrapHave { Bag = 1 }, new List<SalvageOption>(), "");
        Check(line.Contains("①수리 ScrapPart 1(수리대 가방에 있음(놓고 수리), 식으로 계산)") && !line.Contains("⑤수리대 짓기") && !line.Contains("아는 수리대 없음")
            && AIRepairFacts.Words(1, new RepairCtx { ScrapBag = 1, StationInBag = true }).Contains("수리대 가방에 있음(놓고 수리)"), "(c) maintain_options with the station in the bag: '수리대 가방에 있음(놓고 수리)', no ⑤ — the same as gear_broken / me.gear: " + line);
        Check(BagTidyTests.Src("AIMaintenance.Facts.cs").Contains("rs.StationInMyBag = mainInv.TryGetValue(ObjectID.SalvageAndRepairStation, out int mine) && mine > 0;")
            && BagTidyTests.Src("Core/AIReportGear.cs").Contains("string repairAt = rs.HasKnown ? $\"@{rs.KnownX},{rs.KnownY}\" : rs.StationInMyBag ? AIRepairFacts.InBagWords : \"\";"), "(c) wiring: maintain_options marks the bag's station when none is known placed");
    }
}
