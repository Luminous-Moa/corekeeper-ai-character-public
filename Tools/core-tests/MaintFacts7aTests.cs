// Structured maintenance result facts, 3-slot Retain duplicate suppression, and Celeris parity checks.
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class MaintFacts7aTests
{
    static void Check(bool ok, string what, string detail = "")
        => Program.Check(ok, detail == "" ? what : what + " — " + detail);

    static MaintenanceSlotFact Slot(string kind, string where, string obs, int retainRunId)
        => new MaintenanceSlotFact
        {
            Kind = kind,
            Mode = kind,
            Where = where,
            SourceSlot = 12,
            InputSlot = 0,
            ItemId = "CopperMiningPick",
            ItemVariation = 0,
            ItemAmount = 10,
            ItemMax = 90,
            ItemQuantity = 1,
            ItemRole = GearRole.Pick,
            PutConfirmed = true,
            Posted = false,
            Observation = obs,
            RetainRunId = retainRunId,
        };

    static MaintenanceResultFact RetainResult(MaintenanceSlotKind slotKind, int runId, string text)
        => new MaintenanceResultFact
        {
            Kind = MaintenanceResultKind.Retain,
            Text = text,
            GoalRev = 5,
            Unix = 1794320100,
            RunId = runId,
            SlotKind = slotKind,
        };

    static int CountOccurrences(string text, string needle)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(needle)) return 0;
        int n = 0, idx = 0;
        while ((idx = text.IndexOf(needle, idx, StringComparison.Ordinal)) >= 0) { n++; idx += needle.Length; }
        return n;
    }

    public static void Run()
    {
        TestThreeSlotRetainSuppression();
        TestNonSuppressionBoundaries();
        TestCelerisParity();
        TestPendingRuntimeAndCopy();
        TestStructuredOutcomesT5();
        TestSourceContracts();
        TestWFieldsRegistration();
    }

    static void TestThreeSlotRetainSuppression()
    {
        const string msg = "정비 관측 중 시설 거리 이탈";

        // Pending slot Retain duplicate suppressed in upper report
        var fPending = TestReportInputs.MaintGear(new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 11),
            Result = RetainResult(MaintenanceSlotKind.Pending, 11, msg),
        });
        string pendingOut = AIReportGear.MaintenanceObservationField(fPending);
        Check(AIMaintenanceFacts.SuppressRetainDuplicate(fPending.Maintenance)
            && CountOccurrences(pendingOut, msg) == 1
            && pendingOut == AIMaintenanceRules.ReportText(AIReportGear.RenderPending(fPending.Maintenance.Pending), null, null, ""),
            "MF1a. Pending slot Retain from the same run suppresses duplicate trailing sentence in upper report", pendingOut);

        // Repair slot Retain duplicate suppressed in upper report
        var fRepair = TestReportInputs.MaintGear(new MaintenanceStateSnapshot
        {
            Repair = Slot("repair", "station:SalvageAndRepairStation@-8,4", msg, retainRunId: 22),
            Result = RetainResult(MaintenanceSlotKind.Repair, 22, msg),
        });
        string repairOut = AIReportGear.MaintenanceObservationField(fRepair);
        Check(AIMaintenanceFacts.SuppressRetainDuplicate(fRepair.Maintenance)
            && CountOccurrences(repairOut, msg) == 1
            && repairOut == AIMaintenanceRules.ReportText(null, AIReportGear.RenderPending(fRepair.Maintenance.Repair), null, ""),
            "MF1b. Repair slot Retain from the same run suppresses duplicate trailing sentence in upper report", repairOut);

        // Salvage slot Retain duplicate suppressed in upper report
        var fSalvage = TestReportInputs.MaintGear(new MaintenanceStateSnapshot
        {
            Salvage = Slot("salvage", "station:SalvageAndRepairStation@-8,4", msg, retainRunId: 33),
            Result = RetainResult(MaintenanceSlotKind.Salvage, 33, msg),
        });
        string salvageOut = AIReportGear.MaintenanceObservationField(fSalvage);
        Check(AIMaintenanceFacts.SuppressRetainDuplicate(fSalvage.Maintenance)
            && CountOccurrences(salvageOut, msg) == 1
            && salvageOut == AIMaintenanceRules.ReportText(null, null, AIReportGear.RenderSalvage(fSalvage.Maintenance.Salvage), ""),
            "MF1c. Salvage slot Retain from the same run suppresses duplicate trailing sentence in upper report", salvageOut);
    }

    static void TestNonSuppressionBoundaries()
    {
        const string msg = "정확 main 가방 회수 공간 없음; 자기 업그레이드 칸에 그대로 둠";

        // 1. SlotKind == None (no matching handle)
        var noHandle = new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 10),
            Result = RetainResult(MaintenanceSlotKind.None, 10, msg),
        };
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(noHandle)
            && CountOccurrences(AIReportGear.MaintenanceObservationField(TestReportInputs.MaintGear(noHandle)), msg) == 2,
            "MF2a. SlotKind == None does not suppress trailing result");

        // 2. Target slot cleared (null)
        var slotGone = new MaintenanceStateSnapshot
        {
            Pending = null,
            Result = RetainResult(MaintenanceSlotKind.Pending, 10, msg),
        };
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(slotGone)
            && AIReportGear.MaintenanceObservationField(TestReportInputs.MaintGear(slotGone)).Contains(msg),
            "MF2b. Cleared slot does not suppress trailing result");

        // 3. Different RunId or non-positive RunId
        var diffRun = new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 9),
            Result = RetainResult(MaintenanceSlotKind.Pending, 10, msg),
        };
        var zeroRun = new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 0),
            Result = RetainResult(MaintenanceSlotKind.Pending, 0, msg),
        };
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(diffRun) && !AIMaintenanceFacts.SuppressRetainDuplicate(zeroRun),
            "MF2c. Mismatched or zero RunId does not suppress trailing result");

        // 4. Subsequent observation overwrote slot (RetainRunId cleared to 0)
        var overwritten = new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 0),
            Result = RetainResult(MaintenanceSlotKind.Pending, 10, msg),
        };
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(overwritten)
            && CountOccurrences(AIReportGear.MaintenanceObservationField(TestReportInputs.MaintGear(overwritten)), msg) == 2,
            "MF2d. Slot overwritten by a later observation (RetainRunId == 0) does not suppress trailing result");

        // 5. Different text (e.g. RetainSalvageInput slot observation vs settled result sentence)
        var diffText = new MaintenanceStateSnapshot
        {
            Salvage = Slot("salvage", "station:SalvageAndRepairStation@-8,4", "분해 요청 처리 뒤에도 분해대 칸에 넣은 그대로 있음; 되찾기 가능", retainRunId: 10),
            Result = RetainResult(MaintenanceSlotKind.Salvage, 10, "분해 요청은 처리됐으나 물건이 분해대 칸 0에 넣은 그대로 남음"),
        };
        string diffOut = AIReportGear.MaintenanceObservationField(TestReportInputs.MaintGear(diffText));
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(diffText)
            && diffOut.Contains("되찾기 가능")
            && diffOut.Contains("분해 요청은 처리됐으나 물건이 분해대 칸 0에 넣은 그대로 남음"),
            "MF2e. Different slot observation and result text are both kept", diffOut);

        // 6. Non-Retain result kinds and cross-slot mismatch never suppress
        foreach (var kind in new[] { MaintenanceResultKind.None, MaintenanceResultKind.Outcome, MaintenanceResultKind.Shortage, MaintenanceResultKind.CheckFail })
        {
            var nonRetain = new MaintenanceStateSnapshot
            {
                Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 10),
                Result = new MaintenanceResultFact { Kind = kind, Text = msg, GoalRev = 5, Unix = 1, RunId = 10, SlotKind = MaintenanceSlotKind.Pending },
            };
            Check(!AIMaintenanceFacts.SuppressRetainDuplicate(nonRetain), "MF2f. Non-Retain kind does not suppress: " + kind);
        }

        var wrongSlot = new MaintenanceStateSnapshot
        {
            Repair = Slot("repair", "station:SalvageAndRepairStation@-8,4", msg, retainRunId: 10),
            Result = RetainResult(MaintenanceSlotKind.Pending, 10, msg),
        };
        var nullResult = new MaintenanceStateSnapshot
        {
            Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, retainRunId: 10),
            Result = null,
        };
        Check(!AIMaintenanceFacts.SuppressRetainDuplicate(wrongSlot) && !AIMaintenanceFacts.SuppressRetainDuplicate(nullResult),
            "MF2g. Cross-slot mismatch and null Result do not suppress trailing result");
    }

    static void TestCelerisParity()
    {
        // Fixed baseline string literals for idle, Pending, Repair, Salvage, Lost, AutoNote, and Retain 2x output.
        string idleOut = AIMaintenanceRules.ReportText(null, null, null, "");
        Check(idleOut == "장비 정비: 자기 pending 없음",
            "MF3-idle. Celeris idle report matches exact fixed baseline literal", idleOut);

        const string msg = "분해 중 시설 거리 이탈";
        var pendingSnap = new MaintenanceStateSnapshot { Pending = Slot("upgrade", "station:UpgradeForge@2,1", msg, 41), Result = RetainResult(MaintenanceSlotKind.Pending, 41, msg) };
        var repairSnap = new MaintenanceStateSnapshot { Repair = Slot("repair", "station:SalvageAndRepairStation@-8,4", msg, 42), Result = RetainResult(MaintenanceSlotKind.Repair, 42, msg) };
        var salvageSnap = new MaintenanceStateSnapshot { Salvage = Slot("salvage", "station:SalvageAndRepairStation@-8,4", msg, 43), Result = RetainResult(MaintenanceSlotKind.Salvage, 43, msg) };

        const string expectedPendingUpper = "장비 정비: 진행 중 정비(upgrade, station:UpgradeForge@2,1, 원래 슬롯 12): 투입 양쪽 확인, 레벨 변화 미확인, 가방 회수 미확인, 게시된 요청 없음. 분해 중 시설 거리 이탈";
        const string expectedPendingCeleris = expectedPendingUpper + " " + msg;
        const string expectedRepairUpper = "장비 정비: 자기 pending 없음. 진행 중 정비(repair, station:SalvageAndRepairStation@-8,4, 원래 슬롯 12): 투입 양쪽 확인, 레벨 변화 미확인, 가방 회수 미확인, 게시된 요청 없음. 분해 중 시설 거리 이탈";
        const string expectedRepairCeleris = expectedRepairUpper + " " + msg;
        const string expectedSalvageUpper = "장비 정비: 자기 pending 없음. 진행 중 분해(station:SalvageAndRepairStation@-8,4, 원래 슬롯 12, CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)): 분해대 칸 0 투입 양쪽 확인(물건은 분해대 칸에 있음), 게시된 요청 없음. 분해 중 시설 거리 이탈";
        const string expectedSalvageCeleris = expectedSalvageUpper + " " + msg;

        var cases = new[]
        {
            (name: "Pending", snap: pendingSnap, expUpper: expectedPendingUpper, expCeleris: expectedPendingCeleris),
            (name: "Repair", snap: repairSnap, expUpper: expectedRepairUpper, expCeleris: expectedRepairCeleris),
            (name: "Salvage", snap: salvageSnap, expUpper: expectedSalvageUpper, expCeleris: expectedSalvageCeleris),
        };
        foreach (var c in cases)
        {
            string pText = c.snap.Pending == null ? null : AIReportGear.RenderPending(c.snap.Pending);
            string rText = c.snap.Repair == null ? null : AIReportGear.RenderPending(c.snap.Repair);
            string sText = c.snap.Salvage == null ? null : AIReportGear.RenderSalvage(c.snap.Salvage);
            string upper = AIReportGear.MaintenanceObservationField(new ReportGearFacts { Maintenance = c.snap });
            string celeris = AIMaintenanceRules.ReportText(pText, rText, sText, AIMaintenanceFacts.RenderResult(c.snap.Result));
            Check(upper == c.expUpper && celeris == c.expCeleris,
                $"MF3.{c.name}: upper suppresses Retain duplicate and Celeris matches fixed baseline literal byte-for-byte",
                $"upper='{upper}' || celeris='{celeris}'");
        }

        // Lost pending slot matches fixed baseline literal
        var lostSlot = Slot("upgrade", "station:UpgradeForge@2,1", "회수 대기", 0);
        lostSlot.Lost = "자기 업그레이드 칸이 비어 있음";
        string lostActual = AIMaintenanceRules.ReportText(AIReportGear.RenderPending(lostSlot), null, null, "");
        const string expectedLost = "장비 정비: 진행 중 정비(upgrade, station:UpgradeForge@2,1, 원래 슬롯 12): 투입 양쪽 확인, 레벨 변화 미확인, 가방 회수 미확인, 게시된 요청 없음. 회수 대기 자기 pending 장비 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)(원래 슬롯 12, 투입 확인, 레벨 변화 미확인)를 station:UpgradeForge@2,1에서 돌려받을 수 없음: 자기 업그레이드 칸이 비어 있음(직접 보고 확인). 자기 업그레이드 칸은 이 캐릭터의 칸이라 다른 플레이어가 꺼낼 수 없음; 어디로 갔는지는 확인 못 함";
        Check(lostActual == expectedLost,
            "MF3-lost. Pending with Lost matches exact fixed baseline literal", lostActual);

        // Salvage slot with AutoNote matches fixed baseline literal
        var autoSlot = Slot("salvage", "station:SalvageAndRepairStation@-8,4", "분해대 칸에 남음.", 0);
        autoSlot.AutoNote = "가방에 빈칸이 없어 자동 되찾기를 못 함 — 가방에 빈칸이 생기면 프로그램이 되찾음";
        string autoActual = AIMaintenanceRules.ReportText(null, null, AIReportGear.RenderSalvage(autoSlot), "");
        const string expectedAuto = "장비 정비: 자기 pending 없음. 진행 중 분해(station:SalvageAndRepairStation@-8,4, 원래 슬롯 12, CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)): 분해대 칸 0 투입 양쪽 확인(물건은 분해대 칸에 있음), 게시된 요청 없음. 분해대 칸에 남음. 가방에 빈칸이 없어 자동 되찾기를 못 함 — 가방에 빈칸이 생기면 프로그램이 되찾음";
        Check(autoActual == expectedAuto,
            "MF3-auto. Salvage with AutoNote matches exact fixed baseline literal", autoActual);

        string reportSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIMaintenance.Report.cs")).Replace("\r\n", "\n");
        Check(reportSrc.Contains("if (use == AIMaintenanceRules.LastHide) s.LastResult = \"\";")
            && reportSrc.Contains("use == AIMaintenanceRules.LastShow ? s.LastResult : \"\");")
            && !reportSrc.Contains("SuppressRetainDuplicate"),
            "MF3b. AIMaintenance.Report.cs keeps Celeris ReportDraw unchanged and preserves LastHide clear");
    }

    static void TestPendingRuntimeAndCopy()
    {
        var orig = new MaintenanceResultFact
        {
            Kind = MaintenanceResultKind.Retain,
            Text = "회수 대기",
            GoalRev = 7,
            Unix = 1794320999,
            RunId = 15,
            SlotKind = MaintenanceSlotKind.Repair,
        };
        var copy = AIMaintenanceFacts.CopyResult(orig);
        orig.Text = "changed";
        orig.RunId = 99;
        Check(copy != null && copy.Kind == MaintenanceResultKind.Retain && copy.Text == "회수 대기"
            && copy.GoalRev == 7 && copy.Unix == 1794320999 && copy.RunId == 15
            && copy.SlotKind == MaintenanceSlotKind.Repair
            && AIMaintenanceFacts.CopyResult(null) == null,
            "MF4a. AIMaintenanceFacts.CopyResult produces an isolated copy and handles null");

        // Outcome facts preserve skill RunId (>0) vs late-observer RunId (0) without triggering Retain suppression
        var skillOutcome = new MaintenanceResultFact { Kind = MaintenanceResultKind.Outcome, Text = "분해 완료", GoalRev = 8, Unix = 100, RunId = 27, SlotKind = MaintenanceSlotKind.Salvage };
        var lateOutcome = new MaintenanceResultFact { Kind = MaintenanceResultKind.Outcome, Text = "늦은 정산", GoalRev = 8, Unix = 101, RunId = 0, SlotKind = MaintenanceSlotKind.Salvage };
        var copiedSkill = AIMaintenanceFacts.CopyResult(skillOutcome);
        var copiedLate = AIMaintenanceFacts.CopyResult(lateOutcome);
        Check(copiedSkill.RunId == 27 && copiedLate.RunId == 0
            && !AIMaintenanceFacts.SuppressRetainDuplicate(new MaintenanceStateSnapshot { Salvage = Slot("salvage", "station:SalvageAndRepairStation@-8,4", "분해 완료", 27), Result = copiedSkill }),
            "MF4c. Outcome facts preserve skill RunId > 0 and late-settlement RunId == 0 without Retain suppression");

        var pending = new TradeScene.AIMaintenance.Pending { Observation = "retained", RetainRunId = 17 };
        pending.SetObservation("후속 관측");
        bool afterSet = pending.Observation == "후속 관측" && pending.RetainRunId == 0;

        pending.RetainRunId = 18;
        pending.RetainSalvageInput();
        bool afterRetainInput = pending.PostedKind == "put" && pending.RetainRunId == 0 && pending.Observation.Contains("되찾기 가능");

        pending.RetainRunId = 19;
        pending.ConfirmSalvagePut(default);
        bool afterSalvagePut = pending.PutConfirmed && pending.RetainRunId == 0 && pending.Observation.Contains("투입");

        Check(afterSet && afterRetainInput && afterSalvagePut,
            "MF4b. Pending.SetObservation, RetainSalvageInput, and ConfirmSalvagePut clear RetainRunId to 0");
    }

    static void TestStructuredOutcomesT5()
    {
        var brokenPick = new MaintenanceItemFact("CopperMiningPick", 0, 0, 90, 1, GearRole.Pick, 0, 0);
        var fixedPick = new MaintenanceItemFact("CopperMiningPick", 0, 90, 90, 1, GearRole.Pick, 0, 0);
        var wornPick = new MaintenanceItemFact("CopperMiningPick", 0, 10, 90, 1, GearRole.Pick, 0, 0);
        var mats = new[] { new MaintenanceMaterialDelta("ScrapPart", 5, 2, 3) };

        var repSkill = MaintenanceResultFact.RepairOutcome(true, false, true, brokenPick, fixedPick, mats);
        string repSkillStr = AIMaintenanceFacts.RenderResult(repSkill);
        const string expRepSkill = "실제 내구도 변화 확인; 재료 결과는 별도. 장비 CopperMiningPick(변형 0, 부서짐(내구도 0/최대 90) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준), 개수 1)→CopperMiningPick(변형 0, 새것(내구도 90/90), 개수 1), 내구도 변화 확인. ScrapPart 가방·파우치 5→2, 실제 감소 3, 요청 비용 3";
        var repLate = MaintenanceResultFact.RepairOutcome(false, true, true, wornPick, wornPick, mats, "선택 정비 시설이 현재 관측 밖");
        string repLateStr = AIMaintenanceFacts.RenderResult(repLate);
        const string expRepLate = "게시한 일반 수리 요청 소비 확인; target 변화 미확인. 장비 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)→CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1), 내구도 변화 미확인. ScrapPart 가방·파우치 5→2, 실제 감소 3, 요청 비용 3. 시설 현재 관측: 선택 정비 시설이 현재 관측 밖; 시설 buffer는 읽지 않음";
        Check(repSkillStr == expRepSkill && repLateStr == expRepLate
            && repSkillStr.Contains("들고 쳐도") && repLateStr.Contains("곧 부서짐"),
            "MF7a. Structured RepairOutcome renders skill and late-observer durability/material/wear parity", repSkillStr + " || " + repLateStr);

        var upg = MaintenanceResultFact.UpgradeOutcome(true, new[] { new MaintenanceMaterialDelta("TinBar", 8, 5, 3) }, repairBeforeLevel: true);
        string upgStr = AIMaintenanceFacts.RenderResult(upg);
        const string expUpg = "정확한 레벨 변화와 main 가방 회수1 확인. TinBar 가방·파우치 8→5, 실제 감소 3, 요청 비용 3; 레벨 변화를 보기 전에 일반 수리나 강화를 게시해 그 재료 소비가 위 감소에 섞였을 수 있음";
        var salv = MaintenanceResultFact.SalvageOutcome(true, false, 0, true, true, false, wornPick, 4, 7, 3,
            new[] { new MaintenanceSalvagePartDelta("CopperBar", 1, 3, 2, 2) }, "");
        string salvStr = AIMaintenanceFacts.RenderResult(salv);
        const string expSalv = "분해 대상 사라짐과 가방의 폐품 조각 증가 확인. 분해 대상 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1): 분해대 칸 0에서 사라짐 확인; ScrapPart 가방·파우치 4→7(예상 +3); 재료 CopperBar 1→3(예상 +2)";
        Check(upgStr == expUpg && salvStr == expSalv,
            "MF7b. Structured UpgradeOutcome and SalvageOutcome render exact baseline parity", upgStr + " || " + salvStr);

        var lostManual = new MaintenanceLostFact(false, "upgrade", 12, wornPick, "station:UpgradeForge@2,1", "자기 업그레이드 칸이 비어 있음", 3, true, false);
        var lostAuto = new MaintenanceLostFact(true, "upgrade", 12, wornPick, "station:UpgradeForge@2,1", "자기 업그레이드 칸이 비어 있음", 3, true, false);
        string manualRes = AIMaintenanceFacts.RenderResult(MaintenanceResultFact.PendingLost(lostManual, 5, 100, 19));
        string autoRes = AIMaintenanceFacts.RenderResult(MaintenanceResultFact.PendingLost(lostAuto, 5, 100, 0));
        string goneRes = AIMaintenanceFacts.RenderResult(MaintenanceResultFact.SalvageStationGone("station:SalvageAndRepairStation@3,4", brokenPick, 5, 100, 0));
        Check(manualRes.StartsWith("회수 불가 자기 pending 포기(장비 미회수): 자기 pending 장비 CopperMiningPick", StringComparison.Ordinal)
            && autoRes.StartsWith("회수 불가 자기 pending 자동 포기(장비 미회수): 자기 pending 장비 CopperMiningPick", StringComparison.Ordinal)
            && manualRes.Contains("곧 부서짐")
            && goneRes == "분해대 station:SalvageAndRepairStation@3,4가 자리에서 사라져 넣어 둔 CopperMiningPick(변형 0, 부서짐(내구도 0/최대 90) — 들고 쳐도 도구 효과 없음(캐기는 맨손 수준), 개수 1)을(를) 확인하지 못해 회수 기록을 마침",
            "MF7c. PendingLost distinguishes manual vs auto outcome prefix and SalvageStationGone renders structured snapshot", manualRes);
    }

    static void TestSourceContracts()
    {
        var maintTree = RoslynRules.Parse("AIMaintenance.cs");
        var salvageTree = RoslynRules.Parse("AIMaintenance.Salvage.cs");
        var pendingTree = RoslynRules.Parse("AIMaintenance.Pending.cs");
        var testPutTree = RoslynRules.Parse("AIMaintenance.TestPut.cs");
        var resultsTree = RoslynRules.Parse("AIMaintenance.Results.cs");
        var skillsTree = RoslynRules.Parse("AIMaintenance.Skills.cs");
        var factsTree = RoslynRules.Parse("AIMaintenance.Facts.cs");

        // Every Observation write in AIMaintenance.cs, AIMaintenance.Salvage.cs and AIMaintenance.TestPut.cs goes through SetSlotObservation
        int rawMaintObs = RoslynRules.CountAssignmentsTo(maintTree, "Observation") + RoslynRules.CountAssignmentsTo(salvageTree, "Observation");
        int rawTestPutObs = RoslynRules.CountAssignmentsTo(testPutTree, "Observation");
        int setSlotCallsMaint = RoslynRules.CountCalls(maintTree, "SetSlotObservation") + RoslynRules.CountCalls(salvageTree, "SetSlotObservation");
        int setSlotCallsTestPut = RoslynRules.CountCalls(testPutTree, "SetSlotObservation");
        Check(rawMaintObs == 0 && rawTestPutObs == 0 && setSlotCallsMaint == 13 && setSlotCallsTestPut == 1,
            "MF5a. All non-Retain Observation writes in AIMaintenance.cs, AIMaintenance.Salvage.cs and AIMaintenance.TestPut.cs go through SetSlotObservation",
            $"rawMaint={rawMaintObs} rawTestPut={rawTestPutObs} callsMaint={setSlotCallsMaint} callsTestPut={setSlotCallsTestPut}");

        // AIMaintenance.Pending.cs assigns Observation only inside SetObservation, which clears RetainRunId = 0
        var setObsMethod = RoslynRules.FindMethod(pendingTree, "SetObservation", "Pending");
        var retainInputMethod = RoslynRules.FindMethod(pendingTree, "RetainSalvageInput", "Pending");
        var confirmSalvageMethod = RoslynRules.FindMethod(pendingTree, "ConfirmSalvagePut", "Pending");
        int rawPendingObs = RoslynRules.CountAssignmentsTo(pendingTree, "Observation");
        Check(rawPendingObs == 1
            && RoslynRules.HasAssignmentTo(setObsMethod, "Observation")
            && RoslynRules.HasAssignmentTo(setObsMethod, "RetainRunId")
            && RoslynRules.HasCall(retainInputMethod, "SetObservation")
            && RoslynRules.HasCall(confirmSalvageMethod, "SetObservation"),
            "MF5b. AIMaintenance.Pending.cs writes Observation only inside SetObservation and clears RetainRunId");

        // AIMaintenance.Results.cs: RecordRetain resolves slot by ReferenceEquals and sets RetainRunId; SetSlotObservation delegates to SetObservation
        var slotKindMethod = RoslynRules.FindMethod(resultsTree, "SlotKindOf");
        var recordRetainMethod = RoslynRules.FindMethod(resultsTree, "RecordRetain");
        var setSlotMethod = RoslynRules.FindMethod(resultsTree, "SetSlotObservation");
        int rawResultsObs = RoslynRules.CountAssignmentsTo(resultsTree, "Observation");
        Check(rawResultsObs == 1
            && RoslynRules.HasCall(slotKindMethod, "ReferenceEquals")
            && RoslynRules.HasMemberAccess(slotKindMethod, "s.Pending")
            && RoslynRules.HasMemberAccess(slotKindMethod, "s.Repair")
            && RoslynRules.HasMemberAccess(slotKindMethod, "s.Salvage")
            && RoslynRules.HasAssignmentTo(recordRetainMethod, "Observation")
            && RoslynRules.HasAssignmentTo(recordRetainMethod, "RetainRunId")
            && RoslynRules.HasCall(setSlotMethod, "SetObservation"),
            "MF5c. AIMaintenance.Results.cs resolves all 3 slots by ReferenceEquals and sets RetainRunId only in RecordRetain");

        // Every Retain and Complete call in AIMaintenance.Skills.cs passes Run (5 arguments)
        var retainCalls = skillsTree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIMaintenance.Retain")).ToList();
        var completeCalls = skillsTree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIMaintenance.Complete")).ToList();
        bool allRetainPassRun = retainCalls.Count == 10
            && retainCalls.All(inv => inv.ArgumentList.Arguments.Count == 5 && RoslynRules.Compact(inv.ArgumentList.Arguments[4].Expression) == "Run");
        bool allCompletePassRun = completeCalls.Count == 2
            && completeCalls.All(inv => inv.ArgumentList.Arguments.Count == 5 && RoslynRules.Compact(inv.ArgumentList.Arguments[4].Expression) == "Run");
        Check(allRetainPassRun && allCompletePassRun,
            "MF5d. Every Retain and Complete call in AIMaintenance.Skills.cs passes skill Run",
            $"retain={retainCalls.Count} complete={completeCalls.Count}");

        // Skill-driven salvage settlement calls pass Run, while late observer paths keep default runId = 0
        var putFailedCalls = skillsTree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIMaintenance.SalvagePutFailed")).ToList();
        var settleSalvageCalls = skillsTree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIMaintenance.SettleSalvage")).ToList();
        var returnSeenCalls = skillsTree.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "AIMaintenance.ReturnSeen")).ToList();
        var settledMethod = RoslynRules.FindMethod(maintTree, "SettledResult");
        var obsPendingMethod = RoslynRules.FindMethod(maintTree, "ObservePending");
        var obsSalvageMethod = RoslynRules.FindMethod(salvageTree, "ObserveSalvage");
        bool skillSettlesPassRun = putFailedCalls.Count == 1 && putFailedCalls[0].ArgumentList.Arguments.Count == 4 && RoslynRules.Compact(putFailedCalls[0].ArgumentList.Arguments[3].Expression) == "Run"
            && settleSalvageCalls.Count == 1 && settleSalvageCalls[0].ArgumentList.Arguments.Count == 5 && RoslynRules.Compact(settleSalvageCalls[0].ArgumentList.Arguments[4].Expression) == "Run"
            && returnSeenCalls.Count == 1 && returnSeenCalls[0].ArgumentList.Arguments.Count == 6 && RoslynRules.Compact(returnSeenCalls[0].ArgumentList.Arguments[5].Expression) == "Run";
        bool settledForwardsRun = settledMethod != null
            && settledMethod.ParameterList.Parameters.Any(p => p.Identifier.ValueText == "runId")
            && settledMethod.ToFullString().Contains("runId, slotKind");
        bool NoNamedRunId(InvocationExpressionSyntax inv)
            => !inv.ArgumentList.Arguments.Any(a => a.NameColon?.Name.Identifier.ValueText == "runId");
        var pendingSettled = obsPendingMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "SettledResult")).ToList();
        var salvageSettled = obsSalvageMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "SettledResult")).ToList();
        var salvageSettle = obsSalvageMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "SettleSalvage")).ToList();
        var salvageReturn = obsSalvageMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "SettleReturn")).ToList();
        var salvagePutFail = obsSalvageMethod.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Where(inv => RoslynRules.MatchesCall(inv, "SalvagePutFailed")).ToList();
        bool lateObserversDefaultZero = pendingSettled.Count == 2 && pendingSettled.All(inv => inv.ArgumentList.Arguments.Count <= 4 && NoNamedRunId(inv))
            && salvageSettled.Count == 1 && salvageSettled.All(inv => inv.ArgumentList.Arguments.Count <= 4 && NoNamedRunId(inv))
            && salvageSettle.Count == 1 && salvageSettle.All(inv => inv.ArgumentList.Arguments.Count == 5 && NoNamedRunId(inv))
            && salvageReturn.Count == 1 && salvageReturn.All(inv => inv.ArgumentList.Arguments.Count == 5 && NoNamedRunId(inv))
            && salvagePutFail.Count == 1 && salvagePutFail.All(inv => inv.ArgumentList.Arguments.Count == 4 && NoNamedRunId(inv));
        Check(skillSettlesPassRun && settledForwardsRun && lateObserversDefaultZero,
            "MF5f. Skill salvage settlements forward Run to SettledResult/RecordOutcome while late observers keep runId = 0",
            $"skill={skillSettlesPassRun} settled={settledForwardsRun} late={lateObserversDefaultZero} p={pendingSettled.Count} s={salvageSettled.Count}/{salvageSettle.Count}/{salvageReturn.Count}/{salvagePutFail.Count}");

        // AIMaintenance.Facts.cs copies RetainRunId and calls AIMaintenanceFacts.CopyResult
        var snapMethod = RoslynRules.FindMethod(factsTree, "SnapshotOf");
        var readMethod = RoslynRules.FindMethod(factsTree, "ReadMaintenanceState");
        Check(RoslynRules.HasMemberAccess(snapMethod, "p.RetainRunId")
            && RoslynRules.HasMemberAccess(readMethod, "s.LastResultFact")
            && RoslynRules.HasCall(readMethod, "AIMaintenanceFacts.CopyResult"),
            "MF5e. AIMaintenance.Facts.cs copies RetainRunId in SnapshotOf and uses CopyResult in ReadMaintenanceState");
    }

    static void TestWFieldsRegistration()
    {
        bool registered = AIWFields.Table.Any(line => line.StartsWith("AIMaintenance.State.LastResultFact\tS\t", StringComparison.Ordinal));
        Check(registered, "MF6. Core/AIWFields.cs registers AIMaintenance.State.LastResultFact as S");
    }
}
