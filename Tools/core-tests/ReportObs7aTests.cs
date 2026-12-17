// Structured report observation DTOs, pure JSON field renderers,
// deep-copy immutability, non-creating Peek source contracts, and AIWFields registrations.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReportObs7aTests
{
    static void Check(bool ok, string what, string detail = "")
        => Program.Check(ok, detail == "" ? what : what + " — " + detail);

    static string Esc(string s) => TestReportInputs.Esc(s);

    static JsonDocument ParseField(string fieldFragment) => TestReportInputs.ParseField(fieldFragment);

    static List<string> ReadNearArray(JsonElement exp)
    {
        var list = new List<string>();
        foreach (var el in exp.GetProperty("near").EnumerateArray())
            list.Add(el.GetString());
        return list;
    }

    static GoalObsFact MakeGoalObs(string comp = "", string blocked = "", string noChoice = "")
        => TestReportInputs.GoalObs(comp, blocked, noChoice);

    public static void Run()
    {
        TestExpeditionSpec();
        TestScenesMeta8();
        TestLifeObservation();
        TestGoalObservation();
        TestExecutionAndS3Suppression();
        TestCraftNeededLifetimeAndNarrowSuppression();
        TestPlanShortWalkAndOwnership();
        TestObsBridgeJson();
        TestA22StructuredPrepGoalAndDig();
        TestDeepCopyImmutability();
        TestPeekContractsAndWFields();
    }

    static void TestExpeditionSpec()
    {
        // Empty fact: at omitted, near empty array, no limits/limit_error/resume
        using (var doc = ParseField(AIReportObs.ExpeditionField(ExpeditionObsFact.Empty, true, Esc)))
        {
            var exp = doc.RootElement.GetProperty("expedition_observation");
            Check(!exp.TryGetProperty("at", out _)
                && exp.GetProperty("near").GetArrayLength() == 0
                && !exp.TryGetProperty("limits", out _)
                && !exp.TryGetProperty("limit_error", out _)
                && !exp.TryGetProperty("resume", out _),
                "RO1. empty ExpeditionObsFact omits at/limits/limit_error/resume and renders near:[]");
        }

        // Yield priority promotion via AIReportRelevance.Why and explicit valuable=false handling
        var planItems = AIReportRelevance.PlanItems(new[] { "HeartBerry" });
        var valuable = new Dictionary<string, bool>(StringComparer.Ordinal) { { "CopperOre", false }, { "TinOre", true } };
        bool plantByName = AIReportRelevance.Why("HeartBerryPlant", planItems, valuable) != null;
        bool plantByYield = AIReportRelevance.Why("HeartBerry", planItems, valuable) != null;
        bool copperDenied = AIReportRelevance.Why("CopperOre", planItems, valuable) == null;
        var planWithCopper = AIReportRelevance.PlanItems(new[] { "CopperOre" });
        bool copperPlanOverridesValuableFalse = AIReportRelevance.Why("CopperOre", planWithCopper, valuable) != null;
        Check(!plantByName && plantByYield && copperDenied && copperPlanOverridesValuableFalse,
            "RO2. yield priority promotion lifts HeartBerryPlant via HeartBerry while explicit valuable=false is respected outside planItems");

        var previousInfo = AIReportRelevance.Info;
        try
        {
            AIReportRelevance.Info = id => id switch
            {
                "CopperOre" => new AIReportRelevance.ItemFacts { IsOre = true, OreToolLevel = 2 },
                "TinOre" => new AIReportRelevance.ItemFacts { IsOre = true, OreToolLevel = 4 },
                "IronOre" => new AIReportRelevance.ItemFacts { IsOre = true, Rarity = 1, OreToolLevel = 6 },
                "GoldOre" => new AIReportRelevance.ItemFacts { IsOre = true, Rarity = 2, OreToolLevel = 6 },
                "Crystal" => new AIReportRelevance.ItemFacts { IsOre = true },
                "FakeOre" => new AIReportRelevance.ItemFacts(),
                _ => null
            };
            foreach (int level in new[] { 0, 1, 2, 3, 4, 5, 6, 7, 9 })
                Check(AIReportRelevance.ValuableKind("CopperOre", level) == (level <= 2 ? "광석" : null)
                    && AIReportRelevance.ValuableKind("TinOre", level) == (level <= 4 ? "광석" : null)
                    && AIReportRelevance.ValuableKind("IronOre", level) == (level <= 6 ? "광석" : null)
                    && AIReportRelevance.ValuableKind("GoldOre", level) == "광석",
                    "RO2 ore tiers at current tool level " + level);
            Check(AIReportRelevance.ValuableKind("Crystal", 9) == "광석"
                && AIReportRelevance.ValuableKind("FakeOre") == null && AIReportRelevance.ValuableKind("UnknownOre") == null
                && AIReportRelevance.Why("TinOre", planItems, valuable, 9) == "상위 지정 값진 종류"
                && AIReportRelevance.Why("CopperOre", planWithCopper, valuable, 9) == "계획 품목"
                && AIReportRelevance.Why("CopperOre", planItems, valuable, 1) == null,
                "RO2 tile classification, missing tier and plan/override precedence");
        }
        finally { AIReportRelevance.Info = previousInfo; }

        // Labels, 3-tier sort (priority -> non-wall -> terrain wall), exact float dist, tie-breaker X->Y, slim vs full, limits (order=-1), limit_error, no resume
        var entries = new List<ExpeditionNearEntry>
        {
            new ExpeditionNearEntry("", "", 0, 0, 1.0, false, false),
            new ExpeditionNearEntry("None", "", 0, 0, 1.0, false, false),
            // Priority wood root with equal-distance tie (1,5) vs (1,2) vs (0,9) -> (0,9) wins
            new ExpeditionNearEntry("Wood", "root", 1, 5, 3.0, isPriority: true, isTerrainWall: false),
            new ExpeditionNearEntry("Wood", "root", 1, 2, 3.0, isPriority: true, isTerrainWall: false),
            new ExpeditionNearEntry("Wood", "root", 0, 9, 3.0, isPriority: true, isTerrainWall: false),
            // Priority pickup
            new ExpeditionNearEntry("TinOre", "pickup", -4, 7, 4.2, isPriority: true, isTerrainWall: false),
            // Priority terrain wall stays in priority tier
            new ExpeditionNearEntry("WallStoneBlock", "", 8, 1, 5.0, isPriority: true, isTerrainWall: AIReportObs.IsTerrainWallItem("WallStoneBlock", "")),
            // Normal resources: exact float dist 1.9 < 2.0 (both round to 2)
            new ExpeditionNearEntry("HeartBerryPlant", "", 2, 0, 2.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("RootPlant", "", 1, 1, 1.9, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("Mushroom", "", 3, 0, 3.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("Fiber", "", 4, 0, 4.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("CarrockPlant", "", 5, 0, 5.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("BombPepperPlant", "", 6, 0, 6.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("GlowTulipPlant", "", 7, 0, 7.0, isPriority: false, isTerrainWall: false),
            new ExpeditionNearEntry("GlowTulipPlant", "", 8, 0, 8.0, isPriority: false, isTerrainWall: false),
            // Non-priority terrain wall closer than normal resources must still sort AFTER non-wall resources
            new ExpeditionNearEntry("WallDirtBlock", "", 0, 1, 1.0, isPriority: false, isTerrainWall: AIReportObs.IsTerrainWallItem("WallDirtBlock", "")),
            new ExpeditionNearEntry("WallDirtBlock", "", 0, 2, 1.2, isPriority: false, isTerrainWall: AIReportObs.IsTerrainWallItem("WallDirtBlock", "")),
            // Equal-distance tie on same X: (1,5) vs (1,2) -> (1,2)
            new ExpeditionNearEntry("CopperOre", "", 1, 5, 2.5, isPriority: true, isTerrainWall: false),
            new ExpeditionNearEntry("CopperOre", "", 1, 2, 2.5, isPriority: true, isTerrainWall: false),
        };
        var limits = new List<ExpeditionLimitFact>
        {
            new ExpeditionLimitFact(-1, "CopperOre", 3, 15),
            new ExpeditionLimitFact(7, "TinOre", 2, 10),
        };
        var obs = new ExpeditionObsFact("15,-4", 1794320000, entries, limits, LimitOwnerErrorKind.AmbiguousOrder, -1);

        using (var doc = ParseField(AIReportObs.ExpeditionField(obs, slim: true, Esc)))
        {
            var exp = doc.RootElement.GetProperty("expedition_observation");
            var near = ReadNearArray(exp);
            Check(exp.GetProperty("at").GetString() == "15,-4"
                && !exp.TryGetProperty("resume", out _)
                && exp.GetProperty("limit_error").GetString() == AIReportEventsReplan.FormatLimitOwnerError(LimitOwnerErrorKind.AmbiguousOrder),
                "RO3. at and limit_error emitted, resume key never emitted");
            // Priority order: CopperOre(2.5) -> Wood(큰 뿌리)(3.0) -> TinOre(바닥)(4.2) -> WallStoneBlock(5.0)
            // Normal top 6: RootPlant(1.9) -> HeartBerryPlant(2.0) -> Mushroom(3.0) -> Fiber(4.0) -> CarrockPlant(5.0) -> BombPepperPlant(6.0)
            // Omitted: GlowTulipPlant(2) + WallDirtBlock(2) = 4
            Check(near.Count == 4 + 6 + 1
                && near[0] == "CopperOre 2곳(최소 2칸, 대표 1,2)"
                && near[1] == "Wood(큰 뿌리) 3곳(최소 3칸, 대표 0,9)"
                && near[2] == "TinOre(바닥) 1곳(최소 4칸, 대표 -4,7)"
                && near[3] == "WallStoneBlock 1곳(최소 5칸, 대표 8,1)"
                && near[4] == "RootPlant 1곳(최소 2칸)"
                && near[5] == "HeartBerryPlant 1곳(최소 2칸)"
                && near[9] == "BombPepperPlant 1곳(최소 6칸)"
                && near[10] == ExpSlim.More(4, "관측 대상"),
                "RO4. slim near applies 3-tier sort, exact dist (1.9<2.0), stable X->Y tie-breaker, cap 6 + More",
                string.Join(" | ", near));
            var limArr = exp.GetProperty("limits");
            Check(limArr.GetArrayLength() == 2
                && limArr[0].GetProperty("order").GetInt32() == -1
                && limArr[0].GetProperty("item").GetString() == "CopperOre"
                && limArr[0].GetProperty("acquired").GetInt64() == 3
                && limArr[0].GetProperty("max").GetInt32() == 15
                && limArr[1].GetProperty("order").GetInt32() == 7,
                "RO5. limits renders order (including -1), item, acquired, max");
        }

        using (var doc = ParseField(AIReportObs.ExpeditionField(obs, slim: false, Esc)))
        {
            var near = ReadNearArray(doc.RootElement.GetProperty("expedition_observation"));
            Check(near.Count == 12
                && near[10] == "GlowTulipPlant 2곳(최소 7칸)"
                && near[11] == "WallDirtBlock 2곳(최소 1칸)"
                && !near.Any(x => x.Contains("더 있음")),
                "RO6. slim:false renders all groups with non-priority terrain walls last and no More line",
                string.Join(" | ", near));
        }

        // IsTerrainWallItem boundary: pickup WallDirtBlock is not a terrain wall
        Check(AIReportObs.IsTerrainWallItem("WallDirtBlock", "")
            && !AIReportObs.IsTerrainWallItem("WallDirtBlock", "pickup")
            && !AIReportObs.IsTerrainWallItem("CopperOre", ""),
            "RO7. IsTerrainWallItem classifies plain Wall*Block only (not pickup or ore)");
    }

    static void TestScenesMeta8()
    {
        // S1: gather-start (Wood priority rep 16,-7; RootPlant 1.9 < HeartBerryPlant 2.0 before WallDirtBlock 1.0)
        var s1Near = new List<ExpeditionNearEntry>();
        for (int i = 0; i < 6; i++) s1Near.Add(new ExpeditionNearEntry("Wood", "root", 16 + i, -7, 3.0 + i * 0.5, true, false));
        for (int i = 0; i < 4; i++) s1Near.Add(new ExpeditionNearEntry("WallDirtBlock", "", 15 + i, -3, 1.0 + i, false, true));
        for (int i = 0; i < 4; i++) s1Near.Add(new ExpeditionNearEntry("RootPlant", "", 14, -4 - i, 1.9 + i, false, false));
        s1Near.Add(new ExpeditionNearEntry("HeartBerryPlant", "", 17, -4, 2.0, false, false));
        using (var doc = ParseField(AIReportObs.ExpeditionField(new ExpeditionObsFact("15,-4", 1, s1Near, null), true, Esc)))
        {
            var exp = doc.RootElement.GetProperty("expedition_observation");
            var near = ReadNearArray(exp);
            Check(exp.GetProperty("at").GetString() == "15,-4"
                && near[0] == "Wood(큰 뿌리) 6곳(최소 3칸, 대표 16,-7)"
                && near[1] == "RootPlant 4곳(최소 2칸)"
                && near[2] == "HeartBerryPlant 1곳(최소 2칸)"
                && near[3] == "WallDirtBlock 4곳(최소 1칸)",
                "RO8-S1. gather-start: priority Wood(큰 뿌리) rep 16,-7, RootPlant(1.9) < HeartBerryPlant(2.0), WallDirtBlock after non-walls",
                string.Join(" | ", near));
        }

        // S2: grave-replan (exec without bracket header, life without "생활 목록 닫힘.")
        var s2LifeFact = new LifeResultFact("inventory", "take", false, 0, 6, 6, 6, 0, "상자에서 꺼내 가방 수령 확인", LifeResultOutcome.Success);
        string s2LifeRes = AIReportObs.RenderLifeResult(s2LifeFact);
        var s2Life = new LifeObsFact(s2LifeFact, 12, 100, 10);
        var s2Exec = new ExecutionObsFact("통로 탐색: 새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음.", "통로 탐색", "", false, 10, "내 무덤 열기", 16, 101, 10, -1, "", 0, "", null);
        Check(AIReportObs.LifeField(s2Life, Esc) == $"\"life_observation\":\"{Esc(s2LifeRes)}\","
            && !AIReportObs.LifeField(s2Life, Esc).Contains("생활 목록 닫힘")
            && AIReportObs.ExecutionField(s2Exec, s2Life, Esc) == "\"execution_observation\":\"통로 탐색: 새 공간 출구 선택 필요. 공간 요약과 출구는 출구 후보에 있음.\",",
            "RO8-S2. grave-replan: life drops closed prefix and exec drops internal bracket header");

        // S3: farm-life-fail (same Run 94 suppresses duplicate life result in execution_observation)
        var s3LifeFact = new LifeResultFact("farm", "plant", true, 0, 1, 0, 0, 0, "changed_tiles", LifeResultOutcome.Success);
        string s3Res = AIReportObs.RenderLifeResult(s3LifeFact);
        var s3Life = new LifeObsFact(s3LifeFact, 94, 200, 45);
        var s3Exec = new ExecutionObsFact(s3Res, "농사", "", true, 45, "밭 가꾸기", 94, 200, 45, -1, "", 0, "", null);
        Check(AIReportObs.LifeField(s3Life, Esc) == $"\"life_observation\":\"{Esc(s3Res)}\","
            && AIReportObs.ExecutionField(s3Exec, s3Life, Esc) == "\"execution_observation\":\"없음\",",
            "RO8-S3. farm-life-fail: same Run 94 suppresses duplicate life result in execution_observation");

        // S4: plan-short (empty active observations produce "없음" with no empty ": " tail)
        var s4Exec = new ExecutionObsFact("", "", "", false, 2, "없음", 76, 0, 2, 2, "없음", 76, "", Array.Empty<ActiveObsEntry>());
        Check(AIReportObs.ExecutionField(s4Exec, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"없음\",",
            "RO8-S4. plan-short: empty active observations drop trailing empty colon");

        // S5: limits-periodic (WitchDoctorBreastArmor(바닥), CopperOre priority rep tile, no "(그중 CopperOre 대상 ...)", limits order=1)
        var s5Entries = new List<ExpeditionNearEntry>
        {
            new ExpeditionNearEntry("CopperOre", "", -25, -118, 3.6, true, false),
            new ExpeditionNearEntry("WitchDoctorBreastArmor", "pickup", -11, -116, 11.0, false, false),
            new ExpeditionNearEntry("Wood", "root", -16, -116, 6.0, false, false),
            new ExpeditionNearEntry("WallDirtBlock", "", -21, -116, 1.0, false, true),
        };
        var s5Limits = new[] { new ExpeditionLimitFact(1, "CopperOre", 0, 15) };
        using (var doc = ParseField(AIReportObs.ExpeditionField(new ExpeditionObsFact("-22,-116", 300, s5Entries, s5Limits), true, Esc)))
        {
            var exp = doc.RootElement.GetProperty("expedition_observation");
            var near = ReadNearArray(exp);
            Check(near[0] == "CopperOre 1곳(최소 4칸, 대표 -25,-118)"
                && near.Contains("Wood(큰 뿌리) 1곳(최소 6칸)")
                && near.Contains("WitchDoctorBreastArmor(바닥) 1곳(최소 11칸)")
                && !near.Any(x => x.Contains("그중 CopperOre"))
                && exp.GetProperty("limits")[0].GetProperty("max").GetInt32() == 15,
                "RO8-S5. limits-periodic: priority CopperOre with rep tile, pickup label, no legacy subcount line, limits kept",
                string.Join(" | ", near));
        }

        // S6: stale-return (CopperOre rep -90,-135, limits present, no resume key)
        var s6Entries = new[]
        {
            new ExpeditionNearEntry("CopperOre", "", -90, -135, 3.0, true, false),
            new ExpeditionNearEntry("CarrockPlant", "", -88, -132, 2.0, false, false),
            new ExpeditionNearEntry("WallSandBlock", "", -89, -132, 1.0, false, true),
        };
        using (var doc = ParseField(AIReportObs.ExpeditionField(new ExpeditionObsFact("-90,-132", 400, s6Entries, s5Limits), true, Esc)))
        {
            var exp = doc.RootElement.GetProperty("expedition_observation");
            var near = ReadNearArray(exp);
            Check(exp.GetProperty("at").GetString() == "-90,-132"
                && !exp.TryGetProperty("resume", out _)
                && near[0] == "CopperOre 1곳(최소 3칸, 대표 -90,-135)"
                && near[1] == "CarrockPlant 1곳(최소 2칸)"
                && near[2] == "WallSandBlock 1곳(최소 1칸)",
                "RO8-S6. stale-return: CopperOre priority rep -90,-135, CarrockPlant before WallSandBlock, no resume");
        }

        // S7: stale-craftneed (goal ended -> HasRealGoal=false clears stale craft_needed)
        var s7Prep = new CraftPrepFacts(false, 4, 5, new[] { CraftPrepEntry.CraftShortage("ScarletHelm", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("ScarletBar", 5) }) }, false, null);
        Check(AIReportObs.CraftNeededField(s7Prep, Esc) == "\"craft_needed\":\"\",",
            "RO8-S7. stale-craftneed: ended goal clears stale craft_needed");

        // S8: live-craftneed (closed empty life omitted, empty exec tail dropped, valid live craft_needed kept)
        var s8Life = LifeObsFact.Empty;
        var s8Exec = new ExecutionObsFact("", "", "", false, 15, "밭 가꾸기", 52, 0, 15, 15, "밭 가꾸기", 52, "", Array.Empty<ActiveObsEntry>());
        var s8Entry = CraftPrepEntry.CraftShortage("WoodenHoe", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("Wood", 3) }, "", isPlainCurrentCraftShortage: false);
        var s8Prep = new CraftPrepFacts(true, 15, 15, new[] { s8Entry }, false, null);
        Check(AIReportObs.LifeField(s8Life, Esc) == ""
            && AIReportObs.ExecutionField(s8Exec, s8Life, Esc) == "\"execution_observation\":\"없음\","
            && AIReportObs.CraftNeededField(s8Prep, Esc) == $"\"craft_needed\":\"{Esc(AIReportObs.RenderCraftPrepEntry(s8Entry))}\",",
            "RO8-S8. live-craftneed: closed empty life omitted, empty exec tail dropped, live craft_needed preserved");
    }

    static void TestLifeObservation()
    {
        string emptyOut = AIReportObs.LifeField(LifeObsFact.Empty, Esc);
        Check(emptyOut == "" && !emptyOut.Contains("생활 목록 열림:") && !emptyOut.Contains("생활 목록 닫힘."),
            "RO9. empty LifeObsFact omits life_observation and never emits menu state");

        var successFact = new LifeResultFact("farm", "hoe", true, 4, 4, 4, 0, 0, "changed_tiles", LifeResultOutcome.Success);
        string successOut = AIReportObs.LifeField(new LifeObsFact(successFact, 5, 100, 3), Esc);
        Check(successOut == $"\"life_observation\":\"{Esc(AIReportObs.RenderLifeResult(successFact))}\","
            && !successOut.Contains("생활 목록 열림:") && !successOut.Contains("프로그램이 생활 목록을 닫음"),
            "RO10. life success result renders structured result without menu state");

        var failedFact = new LifeResultFact("farm", "water", true, 4, 4, 0, 0, 4, "changed_tiles", LifeResultOutcome.AllFailed, "길 없음");
        string failedOut = AIReportObs.LifeField(new LifeObsFact(failedFact, 6, 101, 4), Esc);
        Check(failedOut.Contains(" · 실패 이유: 길 없음") && !failedOut.Contains("생활 목록"),
            "RO11. life AllFailed result appends failure reason");

        var partialFact = new LifeResultFact("farm", "water", true, 4, 4, 2, 0, 2, "changed_tiles", LifeResultOutcome.PartialFailed, "일부 칸 막힘");
        string partialOut = AIReportObs.LifeField(new LifeObsFact(partialFact, 7, 102, 4), Esc);
        Check(partialOut.Contains(" · 일부 미완료 사유: 일부 칸 막힘") && !partialOut.Contains("생활 목록"),
            "RO12. life PartialFailed result appends partial reason");

        var nullResult = new LifeObsFact(null, 0, 0, -1);
        Check(!nullResult.HasResult && AIReportObs.LifeField(nullResult, Esc) == "",
            "RO14. null LifeResultFact omits life_observation");
    }

    static void TestGoalObservation()
    {
        Check(AIReportObs.GoalField(GoalObsFact.Empty, Esc) == "", "RO15. empty GoalObsFact omits goal_observation");
        Check(AIReportObs.GoalField(MakeGoalObs(blocked: "길 없음"), Esc) == "\"goal_observation\":\"길 없음\",", "RO16. single Blocked");
        Check(AIReportObs.GoalField(MakeGoalObs(comp: "수량 충족"), Esc) == "\"goal_observation\":\"수량 충족\",", "RO17. single Completion");
        Check(AIReportObs.GoalField(MakeGoalObs(noChoice: "설치 위치 없음"), Esc) == "\"goal_observation\":\"놓기 선택지 지금 없음 — 설치 위치 없음\",", "RO18. single NoChoice");

        var mixed = MakeGoalObs(comp: "  수량 3/5 / 추가 확보 필요 ", blocked: "벽 막힘 /  / 길 우회", noChoice: "설치 칸 부족 / 시야 밖");
        Check(AIReportObs.GoalField(mixed, Esc)
            == "\"goal_observation\":\"수량 3/5 / 추가 확보 필요 / 벽 막힘 /  / 길 우회 / 놓기 선택지 지금 없음 — 설치 칸 부족 / 시야 밖\",",
            "RO22. completion, blockage and placement appear in order without splitting the contents of a field");
        Check(AIReportObs.GoalField(MakeGoalObs(comp: "목표 상태 / 없음", blocked: "경로 [1] 없음"), Esc)
            == "\"goal_observation\":\"목표 상태 / 없음 / 경로 [1] 없음\",",
            "RO23. literal absence and bracketed text inside a goal fact survive upper rendering");
    }

    static void TestExecutionAndS3Suppression()
    {
        // Part 1 only (current goal vs prior goal)
        var p1Cur = new ExecutionObsFact("벽 파기 끝", "파들어가기", "k1", false, 5, "구리 모으기", 10, 100, 5, -1, "", 0, "", null);
        Check(AIReportObs.ExecutionField(p1Cur, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"벽 파기 끝\",",
            "RO25. execution part 1 only on current goal");

        var p1Prev = new ExecutionObsFact("벽 파기 끝", "파들어가기", "k1", false, 4, "구리 모으기", 10, 100, 5, -1, "", 0, "", null);
        Check(AIReportObs.ExecutionField(p1Prev, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"앞 목표 '구리 모으기' 실행 결과: 벽 파기 끝\",",
            "RO26. execution part 1 only on prior goal");

        // Part 2 only (NO leading "없음 / ")
        var p2Cur = new ExecutionObsFact("", "", "", false, 5, "", 0, 0, 5, 5, "탐험", 12, "탐험", new[] { new ActiveObsEntry("a", "출구 발견"), new ActiveObsEntry("b", "적 멀음") });
        Check(AIReportObs.ExecutionField(p2Cur, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"실행 중 관측: 출구 발견 / 적 멀음\",",
            "RO27. execution part 2 only has no leading '없음 / '");

        var p2Prev = new ExecutionObsFact("", "", "", false, 5, "", 0, 0, 5, 4, "구리 모으기", 13, "채집", new[] { new ActiveObsEntry("a", "벽 1칸 남음") });
        Check(AIReportObs.ExecutionField(p2Prev, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"앞 목표 '구리 모으기'에서 이어 실행 중: 벽 1칸 남음\",",
            "RO28. execution part 2 on prior goal names prior goal");

        // Both parts
        var both = new ExecutionObsFact("중간 보고", "탐험", "k1", false, 5, "탐험", 11, 102, 5, 5, "탐험", 11, "탐험", new[] { new ActiveObsEntry("k2", "막다른 길") });
        Check(AIReportObs.ExecutionField(both, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"중간 보고 / 실행 중 관측: 막다른 길\",",
            "RO29. execution both parts joined with ' / '");

        // Neither -> "없음"
        Check(AIReportObs.ExecutionField(ExecutionObsFact.Empty, LifeObsFact.Empty, Esc) == "\"execution_observation\":\"없음\",",
            "RO30. empty execution renders '없음'");

        // S3 same Run suppression vs boundaries (structural IsLifeResult comparison)
        var lifeRes = new LifeResultFact("farm", "hoe", true, 4, 4, 0, 0, 4, "changed_tiles", LifeResultOutcome.AllFailed, "칸 변화 없음");
        var life = new LifeObsFact(lifeRes, 42, 200, 8);
        var dupSameRun = new ExecutionObsFact("농사 실패: 칸 변화 없음", "농사", "", true, 8, "밭 가꾸기", 42, 200, 8, -1, "", 0, "", null);
        Check(AIReportObs.ExecutionField(dupSameRun, life, Esc) == "\"execution_observation\":\"없음\",",
            "RO31. same Run + same GoalRev + IsLifeResult suppresses duplicate life result");

        var diffRun = new ExecutionObsFact("농사 실패: 칸 변화 없음", "농사", "", true, 8, "밭 가꾸기", 43, 201, 8, -1, "", 0, "", null);
        Check(AIReportObs.ExecutionField(diffRun, life, Esc) == "\"execution_observation\":\"농사 실패: 칸 변화 없음\",",
            "RO32. different Run with IsLifeResult is NOT suppressed");

        var prevGoalSameRun = new ExecutionObsFact("농사 실패: 칸 변화 없음", "농사", "", true, 7, "밭 가꾸기", 42, 200, 8, -1, "", 0, "", null);
        Check(AIReportObs.ExecutionField(prevGoalSameRun, life, Esc) == "\"execution_observation\":\"앞 목표 '밭 가꾸기' 실행 결과: 농사 실패: 칸 변화 없음\",",
            "RO33. prior goal result with same Run is NOT suppressed");

        var dupWithActive = new ExecutionObsFact("농사 실패: 칸 변화 없음", "농사", "", true, 8, "밭 가꾸기", 42, 200, 8, 8, "밭 가꾸기", 42, "농사", new[] { new ActiveObsEntry("can", "물뿌리개 10/100") });
        Check(AIReportObs.ExecutionField(dupWithActive, life, Esc) == "\"execution_observation\":\"실행 중 관측: 물뿌리개 10/100\",",
            "RO34. S3 suppression preserves active observations without leading '없음 / '");

        var staleLifeRev = new LifeObsFact(lifeRes, 42, 200, 7);
        Check(AIReportObs.ExecutionField(dupSameRun, staleLifeRev, Esc) == "\"execution_observation\":\"농사 실패: 칸 변화 없음\",",
            "RO34b. mismatched life.ResultGoalRev != x.GoalRev is NOT suppressed even when Run matches");
    }

    static void TestCraftNeededLifetimeAndNarrowSuppression()
    {
        var singlePlain = CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("CopperBar", 2) }, "", isPlainCurrentCraftShortage: true);
        var multiPlain = CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("CopperBar", 2), new CraftPrepShortageItem("Wood", 4) }, "", isPlainCurrentCraftShortage: true);
        var nonPlainExactWhy = CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", false, "CopperWorkbench", 1f, 2f, 3.0f, false, AIStockScope.NearKind.Craft, new[] { new CraftPrepShortageItem("CopperBar", 2) }, "station:CopperWorkbench@1,2 못 닿음", isPlainCurrentCraftShortage: false);
        var noStation = CraftPrepEntry.NoMakePlace("CopperWorkbench", "목표 품목", "CopperWorkbench은(는) TinWorkbench에서 만듦(재료 정보 없음)");
        string singleText = AIReportObs.RenderCraftPrepEntry(singlePlain);
        string nonPlainText = AIReportObs.RenderCraftPrepEntry(nonPlainExactWhy);
        string noStationText = AIReportObs.RenderCraftPrepEntry(noStation);

        var planMiss = new Dictionary<string, int>(StringComparer.Ordinal) { { "CopperBar", 2 }, { "Wood", 4 } };

        // No real goal or mismatched goal revision -> cleared
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(false, 3, 3, new[] { singlePlain }, false, null), Esc) == "\"craft_needed\":\"\",",
            "RO35. craft_needed cleared when HasRealGoal is false");
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 2, 3, new[] { singlePlain }, false, null), Esc) == "\"craft_needed\":\"\",",
            "RO36. craft_needed cleared when GoalRev != CurrentGoalRev");

        // Exact match on active owned plan -> suppressed
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { singlePlain }, true, planMiss), Esc) == "\"craft_needed\":\"\",",
            "RO37. active owned plan + plain current shortage exact single-item match is suppressed");
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { multiPlain }, true, planMiss), Esc) == "\"craft_needed\":\"\",",
            "RO38. active owned plan + plain current shortage exact multi-item match is suppressed");

        // Narrow non-suppression boundaries: different lack, different item, held plan, exactWhy / non-plain, station note
        var diffLack = new Dictionary<string, int>(StringComparer.Ordinal) { { "CopperBar", 3 } };
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { singlePlain }, true, diffLack), Esc) == $"\"craft_needed\":\"{Esc(singleText)}\",",
            "RO39. different lack count is preserved");

        var diffItem = new Dictionary<string, int>(StringComparer.Ordinal) { { "TinBar", 2 } };
        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { singlePlain }, true, diffItem), Esc) == $"\"craft_needed\":\"{Esc(singleText)}\",",
            "RO40. different item in plan.short is preserved");

        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { singlePlain }, false, planMiss), Esc) == $"\"craft_needed\":\"{Esc(singleText)}\",",
            "RO41. held or non-owning plan preserves craft_needed");

        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { nonPlainExactWhy, noStation }, true, planMiss), Esc) == $"\"craft_needed\":\"{Esc(nonPlainText)} / {Esc(noStationText)}\",",
            "RO42. exactWhy and station-prep notes are preserved even when plan.short matches materials");

        Check(AIReportObs.CraftNeededField(new CraftPrepFacts(true, 3, 3, new[] { singlePlain, noStation }, true, planMiss), Esc) == $"\"craft_needed\":\"{Esc(noStationText)}\",",
            "RO43. mixed entries suppress only the exact matched plain shortage and keep companion facts");
    }

    static void TestPlanShortWalkAndOwnership()
    {
        var server = new PlanShortScene.World();
        var player = new PlanShortScene.Entity();

        // 1) Active owned plan: step 0 confirmed shortages summed; step >= 1 only item excluded
        var worldMulti = new PlanWorld
        {
            ChestRange = 10,
            BagMaterial = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperBar"] = 1 },
            Craft = (item, where) => item == "CopperPick"
                ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("CopperBar", 3), ("Wood", 5) } }
                : item == "TinHelm"
                    ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("TinBar", 4) } }
                    : null,
        };
        PlanShortScene.AIPlanner.Reset(worldMulti);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#30", new List<PlanStep>
        {
            new PlanStep("craft", "CopperPick", 1),
            new PlanStep("craft", "TinHelm", 1),
        });
        PlanShortScene.AIGoals.Goal = new PlanShortScene.AIGoal { IsReal = true, kind = GoalKind.Craft, source = "llm:a#30" };
        var fOwned = new PlanShortScene.ReportFacts();
        string shortOwned = PlanShortScene.AIPlanner.PlanShortGather(server, player, fOwned);
        Check(!string.IsNullOrEmpty(shortOwned)
            && fOwned.PlanShortActiveOwnsGoal
            && fOwned.PlanShortCurrentMissing != null
            && fOwned.PlanShortCurrentMissing.Count == 2
            && fOwned.PlanShortCurrentMissing["CopperBar"] == 2
            && fOwned.PlanShortCurrentMissing["Wood"] == 5
            && !fOwned.PlanShortCurrentMissing.ContainsKey("TinBar"),
            "RO43a. active owned PlanShortGather populates confirmed step-0 missing counts and excludes step >= 1 items",
            shortOwned ?? "null");

        // 2) Same material short in BOTH step 0 and step 1: excluded from suppression map because plan.short sums both steps
        var worldSameMat = new PlanWorld
        {
            ChestRange = 10,
            Craft = (item, where) => item == "CopperPick"
                ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("CopperBar", 3), ("Wood", 2) } }
                : item == "CopperSword"
                    ? new PlanCraftCost { OutPerCall = 1, Costs = new List<(string, int)> { ("CopperBar", 4) } }
                    : null,
        };
        var walkSame = AIPlanMaterials.Walk(new List<PlanStep>
        {
            new PlanStep("craft", "CopperPick", 1),
            new PlanStep("craft", "CopperSword", 1),
        }, worldSameMat);
        var missSame = AIPlanMaterials.CurrentStepDirectMissing(walkSame);
        Check(walkSame.DirectByItem["CopperBar"] == 7
            && missSame != null
            && !missSame.ContainsKey("CopperBar")
            && missSame.TryGetValue("Wood", out int woodMiss) && woodMiss == 2,
            "RO43b. item short in both step 0 and later step is excluded from CurrentStepDirectMissing while step-0-only Wood stays");

        // 3) Estimated recipe row in step 0 is excluded from CurrentStepDirectMissing
        var worldEst = new PlanWorld
        {
            ChestRange = 10,
            Craft = (item, where) => item == "CopperPick"
                ? new PlanCraftCost { OutPerCall = 1, Estimated = true, Costs = new List<(string, int)> { ("CopperBar", 3) } }
                : null,
        };
        var walkEst = AIPlanMaterials.Walk(new List<PlanStep> { new PlanStep("craft", "CopperPick", 1) }, worldEst);
        var missEst = AIPlanMaterials.CurrentStepDirectMissing(walkEst);
        Check(walkEst.Short && missEst == null,
            "RO43c. estimated recipe shortages in step 0 are excluded from CurrentStepDirectMissing");

        // 4) Held plan or non-owning goal sets PlanShortActiveOwnsGoal=false and PlanShortCurrentMissing=null
        PlanShortScene.AIPlanner.Reset(worldMulti);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#31", new List<PlanStep> { new PlanStep("craft", "CopperPick", 1) });
        PlanShortScene.AIPlanner.S.Plan.Hold(AIStepResult.Decide(new StepEndIn { Path = StepPath.ExecBlocked, Step = "craft", InPlan = true, PlanAt = 1, PlanOf = 1 }), 10f);
        PlanShortScene.AIGoals.Goal = new PlanShortScene.AIGoal { IsReal = true, kind = GoalKind.Craft, source = "llm:a#31" };
        var fHeld = new PlanShortScene.ReportFacts();
        string shortHeld = PlanShortScene.AIPlanner.PlanShortGather(server, player, fHeld);
        Check(!string.IsNullOrEmpty(shortHeld) && !fHeld.PlanShortActiveOwnsGoal && fHeld.PlanShortCurrentMissing == null,
            "RO43d. held plan never marks active ownership or suppression map");

        PlanShortScene.AIPlanner.Reset(worldMulti);
        PlanShortScene.AIPlanner.S.Plan.Set("llm:a#32", new List<PlanStep> { new PlanStep("craft", "CopperPick", 1) });
        PlanShortScene.AIGoals.Goal = new PlanShortScene.AIGoal { IsReal = true, kind = GoalKind.Craft, source = "host" };
        var fOther = new PlanShortScene.ReportFacts();
        string shortOther = PlanShortScene.AIPlanner.PlanShortGather(server, player, fOther);
        Check(!string.IsNullOrEmpty(shortOther) && !fOther.PlanShortActiveOwnsGoal && fOther.PlanShortCurrentMissing == null,
            "RO43e. active plan that does not own the current goal never marks ownership or suppression map");
    }

    static void TestObsBridgeJson()
    {
        var suppressedEntry = CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[]
        {
            new CraftPrepShortageItem("Wood", 4),
            new CraftPrepShortageItem("CopperBar", 2),
        }, "", isPlainCurrentCraftShortage: true);
        var dupEntry = CraftPrepEntry.CraftShortage("CopperPick2", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[]
        {
            new CraftPrepShortageItem("CopperBar", 2),
        }, "", isPlainCurrentCraftShortage: true);
        var keptEntry = CraftPrepEntry.CraftShortage("TinHelm", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, new[]
        {
            new CraftPrepShortageItem("TinBar", 3),
        }, "", isPlainCurrentCraftShortage: true);
        var planMiss = new Dictionary<string, int>(StringComparer.Ordinal) { ["CopperBar"] = 2, ["Wood"] = 4 };
        var prep = new CraftPrepFacts(true, 4, 4, new[] { suppressedEntry, dupEntry, keptEntry }, true, planMiss);
        var items = AIReportObs.SuppressedCraftItems(prep);
        string json = AIReportObs.BridgeJson(new ReportObsFacts(ExpeditionObsFact.Empty, LifeObsFact.Empty, GoalObsFact.Empty, ExecutionObsFact.Empty, prep), Esc);
        string emptyJson = AIReportObs.BridgeJson(ReportObsFacts.Empty, Esc);
        string nullJson = AIReportObs.BridgeJson(null, Esc);
        Check(items.Count == 2 && items[0] == "CopperBar" && items[1] == "Wood"
            && json == "{\"v\":1,\"suppressed_craft_items\":[\"CopperBar\",\"Wood\"]}"
            && emptyJson == "{\"v\":1,\"suppressed_craft_items\":[]}"
            && nullJson == "{\"v\":0,\"suppressed_craft_items\":[]}",
            "RO43f. SuppressedCraftItems and BridgeJson emit deduplicated sorted suppressed items only, plus empty v1 and null v0 contracts",
            $"{json} | {emptyJson} | {nullJson}");
    }

    static void TestA22StructuredPrepGoalAndDig()
    {
        // 1) All CraftPrepKind variants render exact Korean wording in Core without pre-rendered Text on CraftPrepEntry.
        var mats = new[] { new CraftPrepMaterialFact("Wood", 8, 3), new CraftPrepMaterialFact("CopperBar", 4, 1) };
        string smeltPut = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.SmeltPutShortage("CopperOre", 10));
        string smeltOnly = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.SmeltOnly("CopperBar", 2, "CopperPick의 재료", new CraftPrepSmeltFact(
            hasStation: true, stationKey: "station:Furnace@3,-2", stationInView: false, stationKinds: new[] { "Furnace" },
            hasRecipe: true, inputItem: "CopperOre", perOutput: 5, seconds: 4f, bagCount: 4, chestCount: 6, chestWord: AIStockScope.NearSmeltLabel,
            readyOutputs: new[] { new CraftPrepSmeltReadyItem("station:Furnace@3,-2", 1, estimated: true) })));
        string smeltMissingSt = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.SmeltOnly("TinBar", 1, "목표 품목", new CraftPrepSmeltFact(
            hasStation: false, stationKey: "", stationInView: false, stationKinds: new[] { "Furnace", "SmelterKiln" },
            hasRecipe: true, inputItem: "TinOre", perOutput: 5, seconds: 5f, bagCount: 2, chestCount: 0, chestWord: "", readyOutputs: null)));
        string pinned = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.PinnedWhereUnavailable("CopperPick", "목표 품목", "station:CopperWorkbench@4,5", ""));
        string pinnedWhy = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.PinnedWhereUnavailable("CopperPick", "목표 품목", "station:CopperWorkbench@4,5", "경로 차단"));
        string remWalk = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.RememberedStationWalkable("CopperPick", "목표 품목", "CopperWorkbench", 4, 5, 12.4f, 940, 1000, 14, false, mats));
        string remNoWay = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.RememberedStationNoWay("CopperPick", "목표 품목", "CopperWorkbench", 4, 5, 12.4f, 940, 1000, "벽 막힘", mats));
        string needsSpot = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.StationNeedsSpot("CopperPick", "목표 품목", "CopperWorkbench"));
        string noPlace = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.NoMakePlace("CopperPick", "목표 품목", "CopperPick은(는) CopperWorkbench에서 만듦(재료 CopperBar 1/4 모자람 3) — CopperWorkbench을(를) 만드는 곳을 모름(본 제작대 레시피에 없음)"));
        string inBagOk = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.StationInBag("CopperPick", "목표 품목", "WoodenWorkBench", null, mats));
        string inBagNo = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.StationInBag("CopperPick", "목표 품목", "WoodenWorkBench", "자리 없음", mats));
        string shortActual = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", false, "CopperWorkbench", 4f, 5f, 3.2f, true, AIStockScope.NearKind.Craft, new[] { new CraftPrepShortageItem("CopperBar", 2), new CraftPrepShortageItem("Wood", 4) }, "", true));
        string shortEst = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, false, AIStockScope.NearKind.Hand, new[] { new CraftPrepShortageItem("Wood", 3) }, "재료 확인 불가", false));
        string exactUnavail = AIReportObs.RenderCraftPrepEntry(CraftPrepEntry.CraftExactUnavailable("CopperPick", "목표 품목", false, "CopperWorkbench", 4f, 5f, 3.2f, ""));

        Check(typeof(CraftPrepEntry).GetField("Text") == null
            && smeltPut == $"자동 가공 넣기: 가방·{AIStockScope.NearSmeltLabel}를 합쳐 CopperOre 10개 더 필요(모으거나 먼 상자에서 꺼내 옴; 시설 10칸 안 상자의 것은 레시피 버튼이 바로 씀)"
            && smeltOnly == $"CopperBar 2개 더(CopperPick의 재료): 자동 가공 품목 — craft로 만들지 않음. station:Furnace@3,-2(기억, 화면 밖)에 smelt put(CopperBar 2개분, 재료 CopperOre 10개(가방 4개·{AIStockScope.NearSmeltLabel} 6개), 1개 약 4초) → 다른 일 또는 곁에서 기다림 → smelt take; station:Furnace@3,-2 출력에 CopperBar 1개 있음(추정)(smelt take, 기지 공용)"
            && smeltMissingSt == "TinBar 1개 더(목표 품목): 자동 가공 품목 — craft로 만들지 않음. 아는 Furnace/SmelterKiln 없음 — 먼저 만들어 놓음(place)에 smelt put(TinBar 1개분, 재료 TinOre 5개(가방 2개), 1개 약 5초) → 다른 일 또는 곁에서 기다림 → smelt take"
            && pinned == "CopperPick(목표 품목): 지정한 제작대 station:CopperWorkbench@4,5에서 만들 수 없음 — 지정 제작대 미관측 또는 경로 없음"
            && pinnedWhy == "CopperPick(목표 품목): 지정한 제작대 station:CopperWorkbench@4,5에서 만들 수 없음 — 경로 차단"
            && remWalk == "CopperPick(목표 품목): CopperWorkbench에서 만듦 — 지금 안 보이지만 기억한 CopperWorkbench (4,5) 12칸, 1분 전에 봄(지금은 화면 밖이라 지금 상태는 모름), 아는 길 14칸; 재료 먼저(Wood 3/8, CopperBar 1/4)"
            && remNoWay == "CopperPick(목표 품목): CopperWorkbench에서 만듦 — 기억한 CopperWorkbench (4,5) 12칸, 1분 전에 봄(지금은 화면 밖이라 지금 상태는 모름), 그러나 갈 길 없음(벽 막힘); 재료 Wood 3/8, CopperBar 1/4"
            && needsSpot == "CopperPick(목표 품목): 가방에 CopperWorkbench 있으나 기지 설계가 없어 놓지 않음 — place로 자리를 정해야 함"
            && noPlace == "CopperPick(목표 품목): 만들 곳 없음 — CopperPick은(는) CopperWorkbench에서 만듦(재료 CopperBar 1/4 모자람 3) — CopperWorkbench을(를) 만드는 곳을 모름(본 제작대 레시피에 없음)"
            && inBagOk == "CopperPick(목표 품목): WoodenWorkBench에서 만듦 — 가방에 WoodenWorkBench 있음, 놓으면 됨(재료 Wood 3/8, CopperBar 1/4)"
            && inBagNo == "CopperPick(목표 품목): WoodenWorkBench에서 만듦 — 자리 없음(재료 Wood 3/8, CopperBar 1/4)"
            && shortActual == $"CopperPick(목표 품목): 제작대 CopperWorkbench (4,5) 3.2칸 실제 레시피 재료 CopperBar 2개 더, Wood 4개 더 필요(가방·{AIStockScope.NearCraftLabel})"
            && shortEst == "CopperPick(목표 품목): 손에서(제작대 없이) 준비 추정 재료 Wood 3개 더 필요(가방)(실제 레시피 비용은 실행 후보에서 다시 확인); 실제 제작 선택지를 만들지 못한 이유 — 재료 확인 불가"
            && exactUnavail == "CopperPick(목표 품목): 제작대 CopperWorkbench (4,5) 3.2칸의 실제 제작 선택지를 만들지 못함 — 실제 레시피/비용/출력 공간 조건 미확인 또는 부족; 실행 가능하다고 추측하지 않음",
            "RO43g. 9b-A22 structured CraftPrepEntry removes Text field and renders all 10 kinds byte-identically in Core");

        // 2) ExecutionObsFact renders GoalRef/ActiveGoalRef (immutable StepRefFact copies) and DigExploreFact in Core.
        var goalRef = StepRefFact.Of(new GoalRefFact(GoalKind.Gather, "CopperOre", true, "구리 광석", 10, -1, -1, -1, -1, null, false, "", "", "", false));
        var srcStep = new PlanStep("goto", null, 0, "ore:CopperOre@11,-13");
        var activeRef = StepRefFact.Of(srcStep);
        srcStep.Where = "mutated:0,0";
        var digExec = new ExecutionObsFact("벽 파기 끝", "파들어가기", "k1", false, 4, goalRef, 10, 100, 5, 4, activeRef, 11, "이동",
            new[] { new ActiveObsEntry("a", "출구 발견") }, new DigExploreFact(true, 17, 23));
        var digOnlyExec = new ExecutionObsFact("", "", "", false, 5, StepRefFact.None, 0, 0, 5, -1, StepRefFact.None, 0, "", null, new DigExploreFact(true, 9, 4));
        var digInactive = new ExecutionObsFact("", "", "", false, 5, StepRefFact.None, 0, 0, 5, -1, StepRefFact.None, 0, "", null, DigExploreFact.Inactive);
        Check(AIReportObs.ExecutionField(digExec, LifeObsFact.Empty, Esc)
                == "\"execution_observation\":\"앞 목표 '구리 광석(CopperOre) 10개 모으기' 실행 결과: 벽 파기 끝 / 앞 목표 'goto ore:CopperOre@11,-13'에서 이어 실행 중: 출구 발견 / 채굴 탐험 누적: 판 벽 17개 · 시작점에서 23칸\","
            && AIReportObs.ExecutionField(digOnlyExec, LifeObsFact.Empty, Esc)
                == "\"execution_observation\":\"채굴 탐험 누적: 판 벽 9개 · 시작점에서 4칸\","
            && AIReportObs.ExecutionField(digInactive, LifeObsFact.Empty, Esc)
                == "\"execution_observation\":\"없음\",",
            "RO43h. 9b-A22 ExecutionObsFact renders StepRefFact goal/active copies (immutable after source PlanStep mutation) and DigExploreFact in Core");
    }

    static void TestDeepCopyImmutability()
    {
        var nearList = new List<ExpeditionNearEntry> { new ExpeditionNearEntry("CopperOre", "", 2, 3, 4.0, true, false) };
        var limList = new List<ExpeditionLimitFact> { new ExpeditionLimitFact(1, "CopperOre", 2, 10) };
        var expFact = new ExpeditionObsFact("1,1", 500, nearList, limList);
        string expBefore = AIReportObs.ExpeditionField(expFact, true, Esc);
        nearList.Clear();
        limList.Clear();
        string expAfter = AIReportObs.ExpeditionField(expFact, true, Esc);

        var activeObs = new List<ActiveObsEntry> { new ActiveObsEntry("wait", "벽 앞 대기") };
        var execFact = new ExecutionObsFact("채집 진행", "채집", "progress", false, 3, "구리 모으기", 5, 501, 3, 3, "구리 모으기", 5, "채집", activeObs);
        string execBefore = AIReportObs.ExecutionField(execFact, LifeObsFact.Empty, Esc);
        activeObs[0] = new ActiveObsEntry("wait", "변조됨");
        activeObs.Add(new ActiveObsEntry("extra", "추가됨"));
        string execAfter = AIReportObs.ExecutionField(execFact, LifeObsFact.Empty, Esc);

        var missList = new List<CraftPrepShortageItem> { new CraftPrepShortageItem("CopperBar", 2) };
        var entryList = new List<CraftPrepEntry> { CraftPrepEntry.CraftShortage("CopperPick", "목표 품목", true, "", 0f, 0f, 0f, true, AIStockScope.NearKind.Hand, missList, "", true) };
        var planMap = new Dictionary<string, int>(StringComparer.Ordinal) { { "CopperBar", 2 } };
        var prepFact = new CraftPrepFacts(true, 3, 3, entryList, true, planMap);
        string prepBefore = AIReportObs.CraftNeededField(prepFact, Esc);
        missList.Clear();
        entryList.Clear();
        planMap["CopperBar"] = 99;
        planMap.Clear();
        string prepAfter = AIReportObs.CraftNeededField(prepFact, Esc);

        Check(expBefore == expAfter && execBefore == execAfter && prepBefore == prepAfter,
            "RO44. mutating source lists and dictionaries after DTO construction leaves re-rendered bytes 100% identical");
    }

    static void TestPeekContractsAndWFields()
    {
        // AIReportObsGather.cs and all Peek* methods must never call Get<State> or .Get<
        var gatherRoot = RoslynRules.Parse("AIReportObsGather.cs");
        string gatherText = gatherRoot.ToFullString();
        Check(!gatherText.Contains(".Get<"), "RO45. AIReportObsGather.cs has zero Get<T> calls");

        var peekSpecs = new (string file, string method)[]
        {
            ("AIExpedition.cs", "PeekUpperObs"),
            ("AILife.cs", "PeekUpperObs"),
            ("AIGoals.cs", "PeekObs"),
            ("AIGoals.cs", "PeekGoalRevision"),
            ("AIGoals.cs", "PeekHasRealGoal"),
            ("AIBrain.Loop.cs", "PeekExecutionObs"),
            ("AIBrain.Loop.cs", "PeekPrepFacts"),
            ("AIBody.cs", "PeekCurrent"),
            ("AIPlaces.cs", "PeekNoChoice"),
            ("AIPlaces.cs", "PeekNoChoiceText"),
            ("AIPlanner.PlanShort.cs", "PeekPlanAndExtraItems"),
        };
        var badPeeks = new List<string>();
        foreach (var (file, method) in peekSpecs)
        {
            var root = RoslynRules.Parse(file);
            var decl = root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.ValueText == method);
            if (decl == null) { badPeeks.Add($"{file}:{method} missing"); continue; }
            string body = decl.ToFullString();
            if (body.Contains(".Get<") || body.Contains("Get<State>")) badPeeks.Add($"{file}:{method} calls Get<T>");
        }
        Check(badPeeks.Count == 0, "RO46. Peek observation methods are non-creating (0 Get<T> calls)", string.Join(" | ", badPeeks));

        var expedition = RoslynRules.Parse("AIExpedition.cs");
        Check(RoslynRules.HasCall(RoslynRules.FindMethod(expedition, "PeekUpperObs"), "AnyYieldPriority")
            && !RoslynRules.HasCall(expedition, "ReplanPremiseLost")
            && !RoslynRules.HasCall(RoslynRules.Parse("AIBrain.GatherScript.cs"), "ReplanPremiseLost")
            && !RoslynRules.HasCall(RoslynRules.Parse("AIBrain.Loop.Cycle.cs"), "ReplanPremiseLost"),
            "RO47. expedition observations retain yield priority without producing type 19 during gather or preparation");

        // All 8 new state fields are registered in Core/AIWFields.cs
        var registered = new HashSet<string>(AIWFields.Table.Select(l => l.Split('\t')[0]), StringComparer.Ordinal);
        var expected = new[]
        {
            "AIBrain.State.ExecutionUnix",
            "AIBrain.State._prepEntries",
            "AIBrain.State._prepNoteGoalRev",
            "AIExpedition.State.LastObservedUnix",
            "AIExpedition.State.ObservedEntries",
            "AILife.State.ResultGoalRev",
            "AILife.State.ResultRun",
            "AILife.State.ResultUnix",
        };
        var missingFields = expected.Where(k => !registered.Contains(k)).ToList();
        Check(missingFields.Count == 0, "RO48. all 8 new observation/prep state fields registered in AIWFields.Table", string.Join(", ", missingFields));
    }
}
