// Maintenance script boundary verification on verbatim-extracted production code:
// Selection and application, empty rows, posted work, errors, combat handback and destination approach.
using System;
using System.Collections.Generic;
using System.Text.Json;
using Unity.Entities;
using Unity.Mathematics;

public static class MaintenanceBoundaryTests
{
    static AIBrain.Preparation MakePrep(List<AICandidate> cands, AIBrain.MaintBuildBox box = null, float now = 0f)
    {
        return new AIBrain.Preparation
        {
            Observation = new AIObservation { time = now, pos = AIBody.PosValue, health = 100, maxHealth = 100, hunger = 80 },
            Candidates = cands ?? new List<AICandidate>(),
            Trigger = "test",
            GoalRevision = AIBrain.Revision,
            MaintBox = box,
        };
    }

    public static void Run(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1. The same repair row goes through normal dispatch and the next-tick application.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#0", null, -1, 4, "repair");
        bool onGoalSetCalled = AIMaintenance.OnGoalSetCalls == 1;
        var repairCand = new AICandidate { value = "1", kind = "maintain", key = "maintain:repair:1", progress = true };
        var repairBox = new AIBrain.MaintBuildBox { SuppliedActionCount = 1 };
        repairBox.MetaByKey[repairCand.key] = new AIBrain.MaintRowMeta { Role = MaintRole.Repair, StationWhere = "station:SalvageAndRepairStation@0,0", TargetSlot = 4 };
        repairBox.SuppliedMaintKeys.Add(repairCand.key);
        AIBrain.RunCompletePrepForTest(w, p, 10f, MakePrep(new List<AICandidate> { repairCand }, repairBox, 10f));
        bool ownedPickOk = AIBrain.MaintLastDecisionForTest != null
            && AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Action
            && AIBrain.MaintLastDecisionForTest.Rule == "M-수리"
            && AIBrain.MaintPendingPickForTest?.key == repairCand.key;

        AIBrain.ApplyPicksForTest(10.1f);
        check(onGoalSetCalled && ownedPickOk && !AIBrain.MaintPendingForTest && AIBody.Current is MaintenanceStationSkill
            && AIBody.Current.Key == repairCand.key, "maintenance starts the selected repair at the next tick");

        // 2. Empty rows resolve to Block(Stalled).
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#1", null, -1, 4, "repair");
        var emptyBox = new AIBrain.MaintBuildBox();
        AIBrain.RunCompletePrepForTest(w, p, 15f, MakePrep(new List<AICandidate>(), emptyBox, 15f));
        check(AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Block
            && AIBrain.MaintLastDecisionForTest.BlockedKind == StepWhy.Stalled,
            "maint boundary empty candidates: resolves to Block(Stalled)");

        // 3. Posted waiting: StandRetry(0.5s) under 15s, then Block(Stalled) at 15s.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#2", null, -1, 4, "repair");
        var waitBox = new AIBrain.MaintBuildBox { PostedWaiting = true };
        AIBrain.RunCompletePrepForTest(w, p, 20f, MakePrep(new List<AICandidate>(), waitBox, 20f));
        bool waitRetry1 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.StandRetry
            && AIBrain.MaintLastDecisionForTest.RetrySeconds == 0.5f;
        AIBrain.RunCompletePrepForTest(w, p, 28f, MakePrep(new List<AICandidate>(), waitBox, 28f));
        bool waitRetry2 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.StandRetry;
        AIBrain.RunCompletePrepForTest(w, p, 35.5f, MakePrep(new List<AICandidate>(), waitBox, 35.5f));
        bool waitTimedOut = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Block
            && AIBrain.MaintLastDecisionForTest.BlockedKind == StepWhy.Stalled;
        check(waitRetry1 && waitRetry2 && waitTimedOut,
            $"maint boundary posted waiting: <15s StandRetry ({waitRetry1 && waitRetry2}), >=15s Block(Stalled) ({waitTimedOut})");

        // 4. Load exception: StandRetry on 1st-2nd, Block(Stalled) on 3rd.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#3", null, -1, 4, "repair");
        var loadFailBox = new AIBrain.MaintBuildBox { LoadFailed = true, LoadError = "injected load boom" };
        AIBrain.RunCompletePrepForTest(w, p, 40f, MakePrep(new List<AICandidate>(), loadFailBox, 40f));
        bool load1 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.StandRetry;
        AIBrain.RunMaintenanceApplyForTest(w, p, 40.1f);
        bool loadRetryArmed = AIBrain.RetryAtForTest > 40f && AIBrain._needCall;
        AIBrain.RunCompletePrepForTest(w, p, 42f, MakePrep(new List<AICandidate>(), loadFailBox, 42f));
        bool load2 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.StandRetry;
        AIBrain.RunMaintenanceApplyForTest(w, p, 42.1f);
        AIBrain.RunCompletePrepForTest(w, p, 44f, MakePrep(new List<AICandidate>(), loadFailBox, 44f));
        bool load3 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Block
            && AIBrain.MaintLastDecisionForTest.BlockedKind == StepWhy.Stalled;
        check(load1 && loadRetryArmed && load2 && load3,
            "maint boundary load exception: StandRetry on 1st-2nd, Block(Stalled) on 3rd");

        // 5. Pick exception: MaintenanceScriptPickSafe catches throw -> StandRetry, ConsecutiveErrors == 1.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#4", null, -1, 4, "repair");
        AIMaintenance.GoalDoneHook = (_, __) => throw new InvalidOperationException("injected maint pick boom");
        AIBrain.RunCompletePrepForTest(w, p, 50f, MakePrep(new List<AICandidate>(), new AIBrain.MaintBuildBox(), 50f));
        AIMaintenance.GoalDoneHook = null;
        check(AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.StandRetry
            && AIBrain.MaintStateForTest.ConsecutiveErrors == 1,
            "maint boundary pick exception: MaintenanceScriptPickSafe catches throw -> StandRetry");

        // 6. Transfer control before the selected repair starts.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#5", null, -1, 4, "repair");
        AIBrain.RunCompletePrepForTest(w, p, 60f, MakePrep(new List<AICandidate> { repairCand }, repairBox, 60f));
        bool armed = AIBrain.MaintPendingPickForTest == repairCand;
        AIBrain.SetCombatForTest(true);
        AIBrain.ApplyPicksForTest(60.1f);
        check(armed && AIBrain.MaintenanceScriptOwnsCandidates && !AIBrain.MaintenanceScriptInCharge
            && !AIBrain.HasPendingChoices && AIBody.Current == null, "combat prevents the pending repair from starting");

        // 7. Combat takeover & return + ClearGoal synchronously clears retry and invokes AIMaintenance.OnGoalEnded.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#6", null, -1, 4, "repair");
        AIBrain.RunCompletePrepForTest(w, p, 70f, MakePrep(new List<AICandidate>(), new AIBrain.MaintBuildBox { PostedWaiting = true }, 70f));
        AIBrain.RunMaintenanceApplyForTest(w, p, 70.1f);
        bool retryBeforeCombat = AIBrain.RetryAtForTest > 70f;
        AIBrain.SetCombatForTest(true);
        AIBrain.RunMaintenanceCombatAwayForTest(AIAgent.Cur.Id);
        bool combatClearedRetry = !AIBrain.MaintenanceScriptInCharge && AIBrain.RetryAtForTest == 0f;
        AIBrain.SetCombatForTest(false);
        AIBrain.RunCompletePrepForTest(w, p, 72f, MakePrep(new List<AICandidate> { repairCand }, repairBox, 72f));
        bool resumedAction = AIBrain.MaintenanceScriptInCharge
            && AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Action
            && AIBrain.MaintPendingPickForTest?.key == repairCand.key;
        AIBrain.RunCompletePrepForTest(w, p, 73f, MakePrep(new List<AICandidate>(), new AIBrain.MaintBuildBox { PostedWaiting = true }, 73f));
        AIBrain.RunMaintenanceApplyForTest(w, p, 73.1f);
        int endedBefore = AIMaintenance.OnGoalEndedCalls;
        AIGoals.ClearGoal(new GoalEnd("cancelled", "cancelled", ""));
        bool clearGoalOk = AIBrain.RetryAtForTest == 0f && AIMaintenance.OnGoalEndedCalls == endedBefore + 1;
        check(retryBeforeCombat && combatClearedRetry && resumedAction && clearGoalOk,
            $"maint boundary combat return & ClearGoal: retryBefore={retryBeforeCombat}, combatCleared={combatClearedRetry}, resumed={resumedAction}, clearGoal={clearGoalOk}");

        // 8. DestApproachOn -> the maintenance frame keeps the approach active and MoveScript handles the build.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#7", null, -1, 4, "repair");
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "maintenance",
            OwnsGoal = () => AIBrain.MaintenanceScriptGoal,
        });
        var req = new DestApproachProbe
        {
            Eligible = true,
            DirectNamed = false,
            HasAlternative = false,
            CanActNow = false,
            RouteSteps = -1,
            X = 30,
            Y = -10,
            Prefix = "정비 시설 접근",
            TargetLabel = "station:SalvageAndRepairStation@30,-10",
            TargetKey = "station:SalvageAndRepairStation@30,-10",
            StationId = "SalvageAndRepairStation",
            WalkOnly = false,
        };
        bool reqOn = AIBrain.RequestDestApproach(w, p, "maintenance", in req, triggerRebuild: false);
        AIBrain.RunMaintenanceFrameForTest(w, p, 80f, running: false);
        bool handedToMove = reqOn && AIBrain.DestApproachOn && !AIBrain.MaintenanceScriptInCharge && AIBrain.MoveScriptInCharge;
        var movePrep = MakePrep(new List<AICandidate>
        {
            new AICandidate { value = "1", kind = "dig", key = "dig:30,-10", tile = new Unity.Mathematics.int2(30, -10), progress = true },
            new AICandidate { value = "2", kind = "wait", key = "wait" },
        }, null, 81f);
        AIBrain.RunCompletePrepForTest(w, p, 81f, movePrep);
        bool movePicked = AIBrain.MoveScriptInCharge && AIBrain.MoveLastDecisionForTest != null && AIBrain.HasPendingChoices;
        check(handedToMove && movePicked,
            $"maintenance approach transfers the decision to movement (approach={handedToMove}, move={movePicked})");

        // 9. InventoryChoiceSurface retains direct maintain rows under MaintenanceScriptInCharge.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#8", null, -1, 4, "repair");
        var ordinary = new List<AICandidate>
        {
            new AICandidate { kind = "maintain", key = "maintain:repair:1" },
            new AICandidate { kind = "dig", key = "dig:5,5" },
        };
        var surfaced = AIBrain.Surface(w, p, new AIObservation(), ordinary);
        check(surfaced.Exists(c => c.key == "maintain:repair:1") && surfaced.Exists(c => c.key == "dig:5,5"),
            "maint boundary InventoryChoiceSurface: keeps direct maintain/dig rows");

        // 10. Real AIGoals.SetGoal + AIGoalText + SameAim with slots order sensitivity and all flag (Goal.count stays 1).
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#9", null, -1, -1, "repair", slots: new[] { 4, 51 }, all: false);
        string textSlots = AIGoals.Goal.Text;
        bool countStaysOne = AIGoals.Goal.count == 1 && AIGoals.Goal.slots != null && AIGoals.Goal.slots.Length == 2 && !AIGoals.Goal.all;
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#10", null, -1, -1, "repair", slots: new[] { 51, 4 }, all: false);
        bool reversedNotSameAim = AIPlanner.LastEndForTest != null && !AIPlanner.LastEndForTest.SameAgain;
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#11", null, -1, -1, "repair", slots: new[] { 51, 4 }, all: false);
        bool identicalIsSameAim = AIPlanner.LastEndForTest != null && AIPlanner.LastEndForTest.SameAgain;
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#12", null, -1, -1, "repair", slots: null, all: true);
        string textAll = AIGoals.Goal.Text;
        bool allDiffAim = AIPlanner.LastEndForTest != null && !AIPlanner.LastEndForTest.SameAgain && AIGoals.Goal.all && AIGoals.Goal.count == 1;
        check(countStaysOne && textSlots == "장비 정비 repair 2개 · slots=4,51" && reversedNotSameAim && identicalIsSameAim && textAll == "장비 정비 repair 전체" && allDiffAim,
            $"maint boundary batch SetGoal/Text/SameAim: count1={countStaysOne}, textSlots='{textSlots}', revDiff={reversedNotSameAim}, sameOk={identicalIsSameAim}, textAll='{textAll}', allDiff={allDiffAim}");

        // 11. Running maintenance skill with PostedWaiting: <15s keeps continue, >=15s preempts continue and blocks with StepWhy.Stalled.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.IronPick, "철 곡괭이", 1, "llm:m#13", null, -1, 4, "repair");
        var runningSkill = new MaintenanceStationSkill("maintain:repair:s4") { Status = SkillStatus.Running };
        AIBody.Current = runningSkill;
        var contCand = new AICandidate { value = "1", kind = "continue", key = runningSkill.Key };
        var postedBox = new AIBrain.MaintBuildBox { PostedWaiting = true };
        AIBrain.RunCompletePrepForTest(w, p, 100f, MakePrep(new List<AICandidate> { contCand }, postedBox, 100f));
        bool runContUnder15 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Action
            && AIBrain.MaintLastDecisionForTest.Rule == "M-진행중계속";
        AIBrain.RunCompletePrepForTest(w, p, 115.5f, MakePrep(new List<AICandidate> { contCand }, postedBox, 115.5f));
        bool runBlocksAt15 = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Block
            && AIBrain.MaintLastDecisionForTest.Rule == "M-게시처리초과"
            && AIBrain.MaintLastDecisionForTest.BlockedKind == StepWhy.Stalled;
        AIBody.Current = null;
        check(runContUnder15 && runBlocksAt15,
            $"maint boundary running skill posted-wait cap: <15s continue ({runContUnder15}), >=15s Block(Stalled) ({runBlocksAt15})");

        // 12. Candidate ownership during approach and combat differs from host control.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#14", null, -1, -1, "repair", slots: null, all: true);
        AIBrain.RegisterDestApproachArea(new DestApproachArea { Id = "maintenance", OwnsGoal = () => AIBrain.MaintenanceScriptGoal });
        bool ownsNormal = AIBrain.MaintenanceScriptOwnsCandidates && AIBrain.MaintenanceScriptInCharge;
        AIBrain.RequestDestApproach(w, p, "maintenance", in req, triggerRebuild: false);
        bool ownsDuringApproach = AIBrain.DestApproachOn && !AIBrain.MaintenanceScriptInCharge && AIBrain.MaintenanceScriptOwnsCandidates;
        AIBrain.DestApproachClear();
        AIBrain.SetCombatForTest(true);
        bool ownsDuringCombat = !AIBrain.MaintenanceScriptInCharge && AIBrain.MaintenanceScriptOwnsCandidates;
        AIBrain.SetCombatForTest(false);
        AITestControl.Held = true;
        check(ownsNormal && ownsDuringApproach && ownsDuringCombat && !AIBrain.MaintenanceScriptOwnsCandidates
            && !AIBrain.MaintenanceScriptInCharge, "maintenance retains its rows during approach or combat and releases them for host control");

        // 13. Block apply prepends PartialDoneSummary when missing, without duplicating if already present.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#15", null, -1, -1, "repair", slots: new[] { 4, 51 }, all: false);
        AIMaintenance.PartialDoneSummaryResult = "1개 수리 완료(슬롯 4 IronPick)";
        var partialBlockBox = new AIBrain.MaintBuildBox { BlockedNow = true, BlockedKind = StepWhy.Stalled, BlockedWhy = "수리대 접근 불가" };
        AIBrain.RunCompletePrepForTest(w, p, 130f, MakePrep(new List<AICandidate>(), partialBlockBox, 130f));
        AIBrain.RunMaintenanceApplyForTest(w, p, 130.1f);
        string whyWithPartial = AIPlanner.LastEndForTest != null ? AIStepResult.WhyEnded(AIPlanner.LastEndForTest, 1000) : "";
        bool prependedOnce = whyWithPartial.Contains("1개 수리 완료(슬롯 4 IronPick), 수리대 접근 불가");
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#16", null, -1, -1, "repair", slots: new[] { 4, 51 }, all: false);
        AIMaintenance.PartialDoneSummaryResult = "1개 수리 완료(슬롯 4 IronPick)";
        var alreadyPartialBox = new AIBrain.MaintBuildBox { BlockedNow = true, BlockedKind = StepWhy.Stalled, BlockedWhy = "1개 수리 완료(슬롯 4 IronPick), 재료 부족" };
        AIBrain.RunCompletePrepForTest(w, p, 135f, MakePrep(new List<AICandidate>(), alreadyPartialBox, 135f));
        AIBrain.RunMaintenanceApplyForTest(w, p, 135.1f);
        string whyNoDup = AIPlanner.LastEndForTest != null ? AIStepResult.WhyEnded(AIPlanner.LastEndForTest, 1000) : "";
        int firstIdx = whyNoDup.IndexOf("1개 수리 완료(슬롯 4 IronPick)", StringComparison.Ordinal);
        bool notDuplicated = firstIdx >= 0 && whyNoDup.IndexOf("1개 수리 완료(슬롯 4 IronPick)", firstIdx + 1, StringComparison.Ordinal) < 0;
        check(prependedOnce && notDuplicated,
            $"maint boundary partial summary on Block: prepended={prependedOnce} ('{whyWithPartial}'), noDup={notDuplicated} ('{whyNoDup}')");

        foreach (var block in new[] { new ChestBlock(StepWhy.BagNoRoom, "가방 자리 없음"), new ChestBlock(StepWhy.ChestNoWay, "상자 길 막힘", true) })
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#17", null, -1, -1, "repair", slots: new[] { 4, 51 }, all: false);
            AIMaintenance.PartialDoneSummaryResult = "1개 수리 완료(슬롯 4 IronPick)";
            var failedFetch = new AIBrain.MaintBuildBox {
                BlockedNow = true, BlockedKind = block.Kind, MoveBlocked = block.MoveBlocked,
                BlockedWhy = "ScrapPart 1개 부족(main 0/1) · 공용 상자 8개 · " + block.Words
            };
            AIBrain.RunCompletePrepForTest(w, p, 140f, MakePrep(new List<AICandidate>(), failedFetch, 140f));
            AIBrain.RunMaintenanceApplyForTest(w, p, 140.1f);
            var end = AIPlanner.LastEndForTest;
            string report = end == null ? "" : AIStepResult.WhyEnded(end, 1000);
            check(end != null && end.Cls == (block.MoveBlocked ? "chest_no_way" : "bag_no_room")
                && end.MoveBlocked == block.MoveBlocked && !end.HasFacilityAccessBlock
                && report.Contains("1개 수리 완료") && report.Contains("main 0/1") && report.Contains(block.Words),
                "maintenance keeps prior repairs and separates chest access from station access — " + report);
        }
        // 14. The chest errand for a reinforcement's material is maintenance work while it runs; a take of another item is not.
        foreach (bool own in new[] { true, false })
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperSword, "구리 검", 1, "llm:m#18", null, -1, 4, "reinforce");
            if (own) AIMaintenance.FetchItems.Add(ObjectID.CopperBar);
            AIBody.Current = new InventorySkill(new AIInventoryMove { mode = "errand_take", key = "inventory:errand_take:1", errandItem = ObjectID.CopperBar }) { Status = SkillStatus.Running };
            var errandCont = new AICandidate { value = "1", kind = "continue", key = AIBody.Current.Key };
            AIBrain.RunCompletePrepForTest(w, p, 150f, MakePrep(new List<AICandidate> { errandCont }, new AIBrain.MaintBuildBox(), 150f));
            bool kept = AIBrain.MaintLastDecisionForTest.Kind == MaintPickKind.Action && AIBrain.MaintLastDecisionForTest.Rule == "M-진행중계속";
            AIBody.Current = null;
            check(kept == own, $"maintenance keeps its own material errand running (own={own}, kept={kept})");
        }

        // 15. A block for others' share in the bag asks for its deposit first; only when none can start the step ends blocked.
        foreach (bool deposits in new[] { true, false })
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperSword, "구리 검", 1, "llm:m#19", null, -1, 4, "reinforce");
            AIPlanner.DepositFirstRecheckResult = deposits;
            var owedBox = new AIBrain.MaintBuildBox { BlockedNow = true, BlockedKind = StepWhy.ShareShort, BlockedWhy = "가방의 CopperBar 3개는 남의 몫" };
            AIBrain.RunCompletePrepForTest(w, p, 160f, MakePrep(new List<AICandidate>(), owedBox, 160f));
            AIBrain.RunMaintenanceApplyForTest(w, p, 160.1f);
            bool stillSet = AIGoals.Goal.IsReal && AIGoals.Goal.mode == "reinforce";
            check(AIPlanner.DepositFirstRecheckCalls == 1 && stillSet == deposits, $"maintenance deposits others' share before it ends blocked (deposits={deposits}, goal kept={stillSet})");
        }
        MaintenanceThreePointN6Tests(w, p, check);
    }

    static (List<string> events, string maintObs) ParseMaintReportBody(string bodyJson)
    {
        var events = new List<string>();
        string maintObs = "";
        if (string.IsNullOrEmpty(bodyJson)) return (events, maintObs);
        using (var doc = JsonDocument.Parse(bodyJson))
        {
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("report", out var repEl))
            {
                if (repEl.ValueKind == JsonValueKind.Object) root = repEl;
                else if (repEl.ValueKind == JsonValueKind.String) root = JsonDocument.Parse(repEl.GetString()).RootElement;
            }
            events.AddRange(TestExecInputs.TimelineEventTexts(root));
            var maintRes = TestExecInputs.TimelineTexts(root, "maintenance_result");
            var work = TestExecInputs.WorkOf(root);
            string ongoing = work.TryGetProperty("maintenance", out var moEl) ? (moEl.GetString() ?? "") : "";
            maintObs = maintRes.Count > 0
                ? (string.IsNullOrEmpty(ongoing) ? maintRes[0] : ongoing + " / " + maintRes[0])
                : ongoing;
        }
        return (events, maintObs);
    }

    static void MaintenanceThreePointN6Tests(World w, Entity p, Action<bool, string> check)
    {
        var wornPick = new ContainedObjectsBuffer
        {
            objectID = ObjectID.CopperMiningPick, variation = 0, amount = 10, maxDurability = 90, role = GearRole.Pick, quantity = 1
        };

        // 14a. N6' AutoAbandonLost: running/LostFresh guards + immediate report events & gear + blocking goal 0 replan + in-flight/PendingFree=false
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#2");
            var req = new MaintenanceRequest { Mode = "upgrade", Where = "station:UpgradeForge@2,1", SourceSlot = 12, BeforeItem = wornPick, PendingRun = 11 };

            // Running MaintenanceSkill guard
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 11, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            AIBody.Current = new MaintenanceSkill { Status = SkillStatus.Running };
            bool guardSkill = !AIMaintenance.AutoAbandonLost(w, p, out _, out _, out _) && AIMaintenance.HasPendingForTest;
            AIBody.Current = null;

            // LostFresh == false guard
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 11, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = false
            });
            bool guardNotFresh = !AIMaintenance.AutoAbandonLost(w, p, out _, out _, out _) && AIMaintenance.HasPendingForTest;

            // Non-blocking immediate report
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 11, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            bool hookFired = false, preStateOk = false;
            AIPlanner.BeforeBuildReportHook = _ =>
            {
                hookFired = true;
                var rf = AIMaintenance.LastResultFactForTest;
                var pendingEvs = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.MaintenanceLost);
                preStateOk = !AIMaintenance.HasPendingForTest
                    && rf != null
                    && rf.Kind == MaintenanceResultKind.Outcome
                    && rf.DetailKind == MaintenanceResultDetailKind.PendingLost
                    && rf.Lost != null && rf.Lost.Auto && rf.Lost.PendingRun == 11
                    && rf.RunId == 0 && rf.SlotKind == MaintenanceSlotKind.Pending
                    && pendingEvs.Count == 1 && !pendingEvs[0].Subject.Flag;
            };
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            bool ran = AIMaintenance.AutoAbandonLost(w, p, out string autoFact, out bool autoBlocks, out string autoItem);
            AIPlanner.BeforeBuildReportHook = null;

            const string expectedLostBody = "자기 pending 장비 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)(원래 슬롯 12, 투입 확인, 레벨 변화 미확인)를 station:UpgradeForge@2,1에서 돌려받을 수 없음: 자기 업그레이드 칸이 비어 있음(직접 보고 확인). 자기 업그레이드 칸은 이 캐릭터의 칸이라 다른 플레이어가 꺼낼 수 없음; 어디로 갔는지는 확인 못 함";
            const string expectedEvent = "정비 장비를 잃음 — 회수 불가로 기록을 자동 포기함: " + expectedLostBody;
            const string expectedGear = "회수 불가 자기 pending 자동 포기(장비 미회수): " + expectedLostBody;
            var (sentEvents, sentGear) = ParseMaintReportBody(AIPlanner.LastRequestBody);
            bool sentOk = ran && !autoBlocks && autoFact == expectedLostBody && autoItem == "CopperMiningPick"
                && hookFired && preStateOk && AIPlanner.Replans == 1
                && sentEvents.FindAll(e => e == expectedEvent).Count == 1
                && sentGear == expectedGear
                && sentEvents[0].Contains("곧 부서짐") && sentGear.Contains("곧 부서짐");

            // Blocking goal (recover and same upgrade) -> 0 replans, outcome still recorded
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "구리 곡괭이", 1, "llm:n6#2b", null, -1, 12, "recover");
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 12, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            bool blockRecover = AIMaintenance.AutoAbandonLost(w, p, out _, out bool bRec, out _)
                && bRec && !AIMaintenance.HasPendingForTest && AIMaintenance.LastResultFactForTest != null
                && AIPlanner.Replans == 0 && AIPlanner.LastRequestBody == null && AIPlanner.PendingEventRecordsForTest().Count == 0;

            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "구리 곡괭이", 1, "llm:n6#2c", null, -1, 12, "upgrade");
            AIMaintenance.SameOriginalGoalResult = true;
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 13, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            bool blockUpgrade = AIMaintenance.AutoAbandonLost(w, p, out _, out bool bUpg, out _)
                && bUpg && !AIMaintenance.HasPendingForTest && AIMaintenance.LastResultFactForTest != null
                && AIPlanner.Replans == 0 && AIPlanner.LastRequestBody == null && AIPlanner.PendingEventRecordsForTest().Count == 0;

            // In-flight & PendingFree=false for AutoAbandonLost
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#2d");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 14, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            bool autoInFlight = AIMaintenance.AutoAbandonLost(w, p, out _, out bool autoIfBlk, out _)
                && !autoIfBlk && !AIMaintenance.HasPendingForTest && AIPlanner.LastRequestBody == null
                && AIPlanner.PendingTriggerForTest == ReplanWait.Trigger
                && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.MaintenanceLost).Count == 1;

            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#2e");
            AIPlanner.SetPendingTriggerForTest("host_said");
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedPendingForTest(w, p, new AIMaintenance.Pending
            {
                Run = 15, Request = req, Current = wornPick, PutConfirmed = true, PostedRev = AIGoals.GoalRevision, Lost = "자기 업그레이드 칸이 비어 있음", LostFresh = true
            });
            bool autoPendingBlocked = AIMaintenance.AutoAbandonLost(w, p, out _, out bool autoPbBlk, out _)
                && !autoPbBlk && !AIMaintenance.HasPendingForTest && AIPlanner.LastRequestBody == null
                && AIPlanner.PendingTriggerForTest == "host_said" && AIPlanner.Replans == 0
                && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.MaintenanceLost).Count == 1;

            check(guardSkill && guardNotFresh && sentOk && blockRecover && blockUpgrade && autoInFlight && autoPendingBlocked,
                $"9b-A10 N6' AutoAbandonLost: guards={guardSkill && guardNotFresh}, immediate(pre={preStateOk},gear={sentGear == expectedGear}), blockRecover={blockRecover}, blockUpgrade={blockUpgrade}, inFlight={autoInFlight}, pendingFreeFalse={autoPendingBlocked}");
        }

        // 14c. N6' CheckSalvageStationGone (AIMaintenance.Salvage:657-694): running guard + hold release -> SettledResult -> Salvage=null -> RequestReplan + blocking goal 0 replan + in-flight/PendingFree=false
        {
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#3");
            var req = new MaintenanceRequest
            {
                Mode = "salvage", Where = "station:SalvageAndRepairStation@3,4", SourceSlot = 12, InputSlot = 0,
                Station = Entity.Null, Tile = new int2(3, 4), BeforeItem = wornPick, PendingRun = 21
            };

            // Running SalvageSkill / SalvageReturnSkill guards
            AIMaintenance.SeedSalvageForTest(w, p, new AIMaintenance.Pending
            {
                Run = 21, Request = req, Current = wornPick, PutConfirmed = true, Posted = false, PostedKind = "put", PostedRev = AIGoals.GoalRevision
            });
            AIBody.Current = new SalvageSkill { Status = SkillStatus.Running };
            bool guardSalv = !AIMaintenance.CheckSalvageStationGone(w, p, out _, out _) && AIMaintenance.HasSalvageForTest;
            AIBody.Current = new SalvageReturnSkill { Status = SkillStatus.Running };
            bool guardRet = !AIMaintenance.CheckSalvageStationGone(w, p, out _, out _) && AIMaintenance.HasSalvageForTest;
            AIBody.Current = null;

            // Non-blocking immediate report
            AIBaseStockReader.Reset();
            bool hookFired = false, preStateOk = false;
            AIPlanner.BeforeBuildReportHook = _ =>
            {
                hookFired = true;
                var rf = AIMaintenance.LastResultFactForTest;
                var pendingEvs = AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.SalvageStationGone);
                bool holdReleased = AIBaseStockReader.MoveHeldCalls.Count >= 2 && !AIBaseStockReader.MoveHeldCalls[AIBaseStockReader.MoveHeldCalls.Count - 1].cond;
                preStateOk = holdReleased
                    && !AIMaintenance.HasSalvageForTest
                    && rf != null
                    && rf.Kind == MaintenanceResultKind.Outcome
                    && rf.DetailKind == MaintenanceResultDetailKind.SalvageStationGone
                    && rf.StationWhere == "station:SalvageAndRepairStation@3,4"
                    && rf.Item != null && rf.Item.ItemId == "CopperMiningPick"
                    && rf.RunId == 0 && rf.SlotKind == MaintenanceSlotKind.Salvage
                    && pendingEvs.Count == 1 && !pendingEvs[0].Subject.Flag;
            };
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            bool ran = AIMaintenance.CheckSalvageStationGone(w, p, out string goneFact, out bool goneBlocks);
            AIPlanner.BeforeBuildReportHook = null;

            const string expectedGoneBody = "분해대 station:SalvageAndRepairStation@3,4가 자리에서 사라져 넣어 둔 CopperMiningPick(변형 0, 닳음(내구도 10/90, 11%) — 곧 부서짐, 개수 1)을(를) 확인하지 못해 회수 기록을 마침";
            const string expectedEvent = "분해대 소실 — " + expectedGoneBody;
            const string expectedGear = expectedGoneBody;
            var (sentEvents, sentGear) = ParseMaintReportBody(AIPlanner.LastRequestBody);
            bool sentOk = ran && !goneBlocks && goneFact == expectedGoneBody
                && hookFired && preStateOk && AIPlanner.Replans == 1
                && sentEvents.FindAll(e => e == expectedEvent).Count == 1
                && sentGear == expectedGear;

            // Blocking goal (ResumesIt=true): 0 replan request, Salvage cleared, outcome recorded
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.CopperMiningPick, "구리 곡괭이", 1, "llm:n6#3b", null, -1, 12, "salvage");
            AIMaintenance.ResumesItResult = true;
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedSalvageForTest(w, p, new AIMaintenance.Pending
            {
                Run = 22, Request = req, Current = wornPick, PutConfirmed = true, Posted = false, PostedKind = "put", PostedRev = AIGoals.GoalRevision
            });
            bool blockOk = AIMaintenance.CheckSalvageStationGone(w, p, out _, out bool blk)
                && blk && !AIMaintenance.HasSalvageForTest && AIMaintenance.LastResultFactForTest != null
                && AIPlanner.Replans == 0 && AIPlanner.LastRequestBody == null && AIPlanner.PendingEventRecordsForTest().Count == 0;

            // In-flight & PendingFree=false
            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#3c0");
            AIPlanner.ReportForTest(w, p, "periodic");
            AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedSalvageForTest(w, p, new AIMaintenance.Pending
            {
                Run = 23, Request = req, Current = wornPick, PutConfirmed = true, Posted = false, PostedKind = "put", PostedRev = AIGoals.GoalRevision
            });
            bool salvInFlight = AIMaintenance.CheckSalvageStationGone(w, p, out _, out bool blkIf)
                && !blkIf && !AIMaintenance.HasSalvageForTest && AIPlanner.LastRequestBody == null
                && AIPlanner.PendingTriggerForTest == ReplanWait.Trigger
                && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.SalvageStationGone).Count == 1;

            Harness.Reset();
            AIPlanner.Auto = true;
            AIGoals.SetGoal(w, p, GoalKind.Gather, ObjectID.CopperOre, "구리", 5, "llm:n6#3c");
            AIPlanner.SetPendingTriggerForTest("host_said");
            AIPlanner.Cur.Delivery = null; AIPlanner.LastRequestBody = null;
            AIMaintenance.SeedSalvageForTest(w, p, new AIMaintenance.Pending
            {
                Run = 24, Request = req, Current = wornPick, PutConfirmed = true, Posted = false, PostedKind = "put", PostedRev = AIGoals.GoalRevision
            });
            bool pendingBlockedOk = AIMaintenance.CheckSalvageStationGone(w, p, out _, out bool blk2)
                && !blk2 && !AIMaintenance.HasSalvageForTest && AIPlanner.PendingTriggerForTest == "host_said"
                && AIPlanner.Replans == 0 && AIPlanner.LastRequestBody == null
                && AIPlanner.PendingEventRecordsForTest().FindAll(e => e.Kind == EventKind.ReplanRequest && e.SubKind == (int)ReplanKind.SalvageStationGone).Count == 1;

            check(guardSalv && guardRet && sentOk && blockOk && salvInFlight && pendingBlockedOk,
                $"9b-A10 N6' CheckSalvageStationGone: guards={guardSalv && guardRet}, immediate(pre={preStateOk},gear={sentGear == expectedGear}), blocked={blockOk}, inFlight={salvInFlight}, pendingFreeFalse={pendingBlockedOk}");
        }
    }
}
