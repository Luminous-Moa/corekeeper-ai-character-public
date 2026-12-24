using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

internal static class WalkStage5aExecutionTests
{
    public static void Run(Action<bool, string> check)
    {
        TestWhereExplicitAndByCode(check);
        TestDestApproachRegistryAndConsumers(check);
        TestMoveScriptApplyExhaustionAndNoCloser(check);
        TestReentryExhaustionDispatchesExactProbeTarget(check);
        TestRequestRejectPreservesActiveBAndHandbackAndUnregistered(check);
        TestRealUF4UnseenHandoffAndCraftWorkSkillGuard(check);
        TestCraftScriptBlockFromApproachSixKindsAndRechecks(check);
        TestDelta1N1DeferredReentryAndElapsedBestDist(check);
        TestDelta1N3C1WalkOnlyForBodyCombatHostReturn(check);
        TestHostUserCommandClockAndApplyPause(check);
        TestDelta1C3ReplanPendingReentryAndPickApplyFlip(check);
        TestReplanPendingCraftBlockGuardAndUnseenHandback(check);
        TestDelta1C11ChestPinSurfaceLoadAndC6Selection(check);
        TestDelta1R1NormalDestMismatchAndR7AreaLostLog(check);
        TestCraftHandbackDigReleaseAndFarmPartial(check);
        TestMidBuildWorkSkillFailAndIntegratedHandoff(check);
    }

    // Real AIGoals.SetGoal, AIGoals.HandleGoalCommand, and AIPlanner.ApplyStepExtras checks for whereExplicit and byCode.
    private static void TestWhereExplicitAndByCode(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) where omitted -> whereExplicit == false
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "구리 주괴", 3, "llm:a#1", where: null, keep: -1, slot: -1, mode: "put");
        bool omittedFalse = !AIGoals.Goal.whereExplicit && !AIGoals.Goal.byCode;

        // 2) where == "null" -> AILifeGoalForm.Text("null") is null -> whereExplicit == false
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "구리 주괴", 3, "llm:a#2", where: "null", keep: -1, slot: -1, mode: "put");
        bool literalNullFalse = !AIGoals.Goal.whereExplicit;

        // 3) explicit where -> whereExplicit == true across Smelt / Craft / Store / Place
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "구리 주괴", 3, "llm:a#3", where: "station:Furnace@10,20", keep: -1, slot: -1, mode: "put");
        bool explicitSmeltTrue = AIGoals.Goal.whereExplicit;
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:a#4", where: "chest:5,6");
        bool explicitStoreTrue = AIGoals.Goal.whereExplicit;

        // 4) Host /ai goal place Wood (omits where -> defaults to "base" with explicitWhere:false)
        //    vs /ai goal place Wood base (explicitly passes "base" -> whereExplicit == true)
        Harness.Reset();
        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "place", "Wood" });
        bool hostPlaceDefault = AIGoals.Goal.kind == GoalKind.Place && AIGoals.Goal.where == "base" && !AIGoals.Goal.whereExplicit;
        Harness.Reset();
        AIGoals.HandleGoalCommand(w, p, new[] { "/ai", "goal", "place", "Wood", "base" });
        bool hostPlaceExplicit = AIGoals.Goal.kind == GoalKind.Place && AIGoals.Goal.where == "base" && AIGoals.Goal.whereExplicit;

        // 5) Code-inserted step sets Goal.byCode == true via AIPlanner.ApplyStepExtras
        Harness.Reset();
        var step = new PlanStep("smelt", "CopperBar", 3, "station:Furnace@10,20", mode: "put");
        AIPlanner.Cur.Plan.Set("llm:a#5", new List<PlanStep> { step });
        AIPlanner.Cur.Plan.ByCode.Add(step);
        AIGoals.SetGoal(w, p, GoalKind.Smelt, ObjectID.CopperBar, "구리 주괴", 3, "llm:a#5", where: step.Where, keep: -1, slot: -1, mode: step.Mode);
        AIPlanner.ApplyStepExtras(step);
        bool codeStepByCode = AIGoals.Goal.byCode && AIGoals.Goal.whereExplicit;

        check(omittedFalse && literalNullFalse && explicitSmeltTrue && explicitStoreTrue && hostPlaceDefault && hostPlaceExplicit && codeStepByCode,
            $"W5a-6 exec: SetGoal whereExplicit 4 cases + ApplyStepExtras byCode (omit={omittedFalse} null={literalNullFalse} exp={explicitSmeltTrue && explicitStoreTrue} hostDef={hostPlaceDefault} hostExp={hostPlaceExplicit} byCode={codeStepByCode})");
    }

    // Real AIBrain.DestApproach.cs lazy registration ("craft") + virtual "maintenance" & "farm" consumer lifecycles + Frame/Away.
    private static void TestDestApproachRegistryAndConsumers(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };

        Harness.Reset();
        bool hasCraftBuiltin = AIBrain.HasDestApproachArea("craft");

        // 1) Virtual "maintenance" consumer full lifecycle:
        //    RequestDestApproach -> OnEnter -> UpdateDestApproach handback -> OnHandback -> NotifyDestApproachProgress -> exhaust -> OnBlocked -> IsDestApproachExhausted.
        int maintEnter = 0, maintHandback = 0, maintBlocked = 0;
        DestApproachBlock lastMaintBlock = default;
        bool maintOwns = true;
        int maintProbeSteps = -1;
        int maintProbeCalls = 0;
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "maintenance",
            OwnsGoal = () => maintOwns,
            Probe = (_, __, ___, sticky) =>
            {
                maintProbeCalls++;
                return new DestApproachProbe
                {
                    Eligible = true,
                    DirectNamed = false,
                    HasAlternative = false,
                    CanActNow = false,
                    RouteSteps = maintProbeSteps,
                    X = 25,
                    Y = -10,
                    Prefix = "정비 시설 접근",
                    TargetLabel = "정비 시설 (25,-10)",
                    TargetKey = string.IsNullOrEmpty(sticky) ? "station:Repair@25,-10" : sticky,
                    StationId = "SalvageAndRepairStation",
                };
            },
            OnEnter = (_, __, ___) => maintEnter++,
            OnHandback = (_, __, ___) => maintHandback++,
            OnBlocked = (_, __, ___, blk) => { maintBlocked++; lastMaintBlock = blk; },
        });

        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:m#1");
        AIBody.PosValue = float3.zero;
        var mReq = new DestApproachProbe
        {
            X = 25,
            Y = -10,
            Prefix = "정비 시설 접근",
            TargetLabel = "정비 시설 (25,-10)",
            TargetKey = "station:Repair@25,-10",
            StationId = "SalvageAndRepairStation",
        };
        bool reqOn = AIBrain.RequestDestApproach(w, p, "maintenance", in mReq);
        bool afterReq = reqOn && AIBrain.DestApproachOn && maintEnter == 1;

        // A newly reachable station is handed back on the first observation.
        int beforeProbe = maintProbeCalls;
        maintProbeSteps = 5;
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool handedBack = maintProbeCalls == beforeProbe + 1 && !AIBrain.DestApproachOn && maintHandback == 1;

        // DestApproachFrame ticking & DestApproachAway combat pause.
        maintProbeSteps = -1;
        AIBrain.NotifyDestApproachProgress("station:Repair@25,-10");
        bool reReq = AIBrain.RequestDestApproach(w, p, "maintenance", in mReq);
        AIBrain.DestApproachFrame(w, p, 100f);
        AIBrain.DestApproachFrame(w, p, 100.5f);
        AIBrain.DestApproachFrame(w, p, 101.0f);
        float elapsedBeforeAway = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
        AIBrain.DestApproachAway(AIAgent.Cur.Id);
        AIBrain.DestApproachFrame(w, p, 220.0f); // 119s combat jump -> dt=0, elapsed preserved
        float elapsedAfterAway = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
        bool frameAwayOk = reReq && Math.Abs(elapsedBeforeAway - 1.0f) < 0.01f && Math.Abs(elapsedAfterAway - 1.0f) < 0.01f;

        // Exhaustion via real MoveScriptApply (not helper bypass) + OnBlocked dispatch + subsequent request blocked.
        AIBrain.SetBlockNoteForTest("문 (5,-3)");
        for (float t = 220.5f; t <= 310.5f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-탐색", Replan = false, WorkWay = (99, 25, -10) }, new AIObservation { pos = float3.zero }, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(w, p, 311f);
        bool maintExhaustOk = AIBrain.IsDestApproachExhausted("station:Repair@25,-10")
            && maintBlocked == 1
            && AIPlanner.Replans == 0
            && lastMaintBlock.Cause == DestApproachCause.NoCloser && lastMaintBlock.WorkWay == default
            && lastMaintBlock.Why.Contains("90초 동안 더 다가가지 못함")
            && !AIBrain.RequestDestApproach(w, p, "maintenance", in mReq);

        // 2) Virtual "farm" consumer: A -> handback -> exhaust A via real MoveScriptApply -> switch to B -> A re-entry blocked without clobbering B.
        maintOwns = false;
        int farmBlocked = 0;
        DestApproachBlock lastFarmBlock = default;
        bool farmCanAct = false;
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "farm",
            OwnsGoal = () => true,
            Probe = (_, __, ___, sticky) => new DestApproachProbe
            {
                Eligible = !string.IsNullOrEmpty(sticky),
                DirectNamed = false,
                CanActNow = farmCanAct,
                RouteSteps = -1,
                X = sticky == "farm:B" ? -15 : 15,
                Y = 5,
                Prefix = "농사 자리 접근",
                TargetLabel = sticky,
                TargetKey = sticky,
            },
            OnBlocked = (_, __, ___, blk) => { farmBlocked++; lastFarmBlock = blk; },
        });
        AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.None, "", 0, "llm:f#1");
        var farmA = new DestApproachProbe { X = 15, Y = 5, Prefix = "농사 자리 접근", TargetLabel = "밭 A", TargetKey = "farm:A" };
        var farmB = new DestApproachProbe { X = -15, Y = 5, Prefix = "농사 자리 접근", TargetLabel = "밭 B", TargetKey = "farm:B" };
        bool fReqA = AIBrain.RequestDestApproach(w, p, "farm", in farmA);
        farmCanAct = true;
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool fHbA = !AIBrain.DestApproachOn;
        farmCanAct = false;
        bool fReA = AIBrain.RequestDestApproach(w, p, "farm", in farmA);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음", WorkWay = (42, 15, 5) },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(w, p, 320f);
        check(farmBlocked == 1 && lastFarmBlock.TargetKey == farmA.TargetKey && lastFarmBlock.WorkWay == (42, 15, 5),
            "MoveScriptApply passes the exhausted path identity to OnBlocked");
        bool fReqB = AIBrain.RequestDestApproach(w, p, "farm", in farmB) && AIBrain.DestApproachOn;
        bool fBlockA = !AIBrain.RequestDestApproach(w, p, "farm", in farmA)
            && AIBrain.IsDestApproachExhausted("farm:A")
            && AIBrain.DestApproachOn
            && AIBrain.ActiveDestApproachForTest()?.TargetKey == "farm:B";
        bool farmOk = fReqA && fHbA && fReA && farmBlocked == 1 && AIPlanner.Replans == 0 && fReqB && fBlockA;

        check(hasCraftBuiltin && afterReq && handedBack && frameAwayOk && maintExhaustOk && farmOk,
            $"W5a-8 exec: DestApproach registry/consumers (craft={hasCraftBuiltin} req={afterReq} hb={handedBack} frameAway={frameAwayOk} maintEx={maintExhaustOk} farm={farmOk})");
    }

    // Real MoveScriptApply + SnapshotDestApproachForRun + DestApproachFrame 90s _needCall + ReplanPending/AIDetonate.Waiting protection + target mismatch drop + away/resume logs.
    private static void TestMoveScriptApplyExhaustionAndNoCloser(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        int blockedCalls = 0;
        DestApproachBlock lastBlk = default;
        var logs = new List<string>();
        AIPlayerSpikeMod.OnLog = msg => logs.Add(msg);
        try
        {
            AIBrain.RegisterDestApproachArea(new DestApproachArea
            {
                Id = "maint-wire",
                OwnsGoal = () => true,
                OnBlocked = (_, __, ___, blk) => { blockedCalls++; lastBlk = blk; },
            });
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:mw#1");
            AIBody.PosValue = float3.zero;
            AIBrain.SetBlockNoteForTest("벽 (10,0)");

            var reqA = new DestApproachProbe { X = 30, Y = 0, Prefix = "정비 시설 접근", TargetLabel = "정비대 A", TargetKey = "station:A" };
            var reqB = new DestApproachProbe { X = -30, Y = 0, Prefix = "정비 시설 접근", TargetLabel = "정비대 B", TargetKey = "station:B" };
            bool entered = AIBrain.RequestDestApproach(w, p, "maint-wire", in reqA, triggerRebuild: false);

            // Advance 50s in 0.5s frame ticks, then simulate detonation wait for 45s -> elapsed must NOT advance during AIDetonate.Waiting and return tick must be dt=0.
            AIBrain.NeedCallForTest = false;
            for (float t = 100f; t <= 150f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
            float beforeDet = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
            bool needCallBefore90 = AIBrain.NeedCallForTest;
            AIDetonate.Waiting = true;
            AIBrain.DestApproachFrame(w, p, 151f); // away
            AIBrain.DestApproachFrame(w, p, 195f); // still waiting
            float duringDet = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
            AIDetonate.Waiting = false;
            AIBrain.DestApproachFrame(w, p, 196f); // return tick: dt=0, resume log
            float afterDetReturn = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
            bool detPauseOk = Math.Abs(beforeDet - 50f) < 0.01f
                && Math.Abs(duringDet - 50f) < 0.01f
                && Math.Abs(afterDetReturn - 50f) < 0.01f
                && !needCallBefore90;
            bool awayResumeLogsOk = logs.Exists(l => l.Contains("DEST-APPROACH away elapsed=50.0s"))
                && logs.Exists(l => l.Contains("DEST-APPROACH resume elapsed=50.0s"));

            // Advance remaining 40s in 0.5s frame ticks to reach 90s -> DestApproachFrame MUST set _needCall = true!
            for (float t = 196.5f; t <= 236.5f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
            bool needCallAt90 = AIBrain.NeedCallForTest;

            // ReplanPending == true MUST suppress ApproachNoCloser and prevent exhaustion/OnBlocked.
            AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-재계획대기", Replan = false }, new AIObservation { pos = float3.zero }, partial: false, replanPending: true);
            bool suppressedByReplanPending = !AIBrain.LastMoveApproachNoCloserForTest;
            AIBrain.RunMoveScriptApplyForTest(w, p, 237f);
            bool replanPendingNoDispatch = blockedCalls == 0 && !AIBrain.IsDestApproachExhausted("station:A") && AIBrain.DestApproachOn;

            // Target-key mismatch between Snapshot (A) and Apply (after switching to B) MUST drop without exhausting B.
            AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-접근", Replan = false }, new AIObservation { pos = float3.zero }, partial: false, replanPending: false);
            bool snapAExhausted = AIBrain.LastMoveApproachNoCloserForTest;
            AIBrain.RequestDestApproach(w, p, "maint-wire", in reqB, triggerRebuild: false);
            AIBrain.NeedCallForTest = false;
            AIBrain.RunMoveScriptApplyForTest(w, p, 238f);
            bool mismatchDropped = blockedCalls == 0
                && !AIBrain.IsDestApproachExhausted("station:B")
                && AIBrain.DestApproachOn
                && AIBrain.ActiveDestApproachForTest()?.TargetKey == "station:B"
                && AIBrain.NeedCallForTest;

            // Switch back to A (still at 90s elapsed in KeyClocks), snapshot with Replan=false -> real MoveScriptApply MUST exhaust A via || run.ApproachNoCloser,
            // call OnBlocked once with FormatNoCloserReason, and return before AIPlanner.RequestReplan (0 replans).
            AIBrain.RequestDestApproach(w, p, "maint-wire", in reqA, triggerRebuild: false);
            AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-계속", Replan = false, ReplanReason = "다른사유" }, new AIObservation { pos = float3.zero }, partial: false, replanPending: false);
            AIBrain.RunMoveScriptApplyForTest(w, p, 239f);
            bool noCloserApplyOk = blockedCalls == 1
                && AIBrain.IsDestApproachExhausted("station:A")
                && !AIBrain.DestApproachOn
                && AIPlanner.Replans == 0
                && AIBrain.LastMoveUpperCallsForTest == 0
                && lastBlk.Cause == DestApproachCause.NoCloser
                && lastBlk.TargetKey == "station:A"
                && lastBlk.Why.Contains("90초 동안 더 다가가지 못함")
                && lastBlk.Why.Contains("갈 수 없는 곳: 벽 (10,0)")
                && !lastBlk.Why.Contains("다른사유");

            check(entered && detPauseOk && awayResumeLogsOk && needCallAt90 && suppressedByReplanPending && replanPendingNoDispatch && snapAExhausted && mismatchDropped && noCloserApplyOk,
                $"W5a-14a exec: real MoveScriptApply 90s/ReplanPending/detonate/mismatch/logs (det={detPauseOk} logs={awayResumeLogsOk} needCall90={needCallAt90} rpProt={suppressedByReplanPending && replanPendingNoDispatch} mismatch={mismatchDropped} apply={noCloserApplyOk})");
        }
        finally { AIPlayerSpikeMod.OnLog = null; }
    }

    // 4th no-progress reentry exhaustion MUST dispatch OnBlocked once with the exhausted probe's exact key/coords/label even after A/B alternation.
    private static void TestReentryExhaustionDispatchesExactProbeTarget(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        var logs = new List<string>();
        AIPlayerSpikeMod.OnLog = msg => logs.Add(msg);
        try
        {
            int blockedCalls = 0;
            DestApproachBlock blk = default;
            DestApproachProbe nextProbe = default;
            AIBrain.RegisterDestApproachArea(new DestApproachArea
            {
                Id = "reentry-probe",
                OwnsGoal = () => true,
                Probe = (_, __, ___, ____) => nextProbe,
                OnBlocked = (_, __, ___, b) => { blockedCalls++; blk = b; },
            });
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:re#1");
            AIBody.PosValue = float3.zero;
            var obs = new AIObservation { pos = float3.zero };

            DestApproachProbe ProbeA(int steps) => new DestApproachProbe
            {
                Eligible = true, RouteSteps = steps, X = 21, Y = -7,
                Prefix = "작업 접근", TargetLabel = "대상 A (21,-7)", TargetKey = "target:A", StationId = "Furnace",
            };
            DestApproachProbe ProbeB(int steps) => new DestApproachProbe
            {
                Eligible = true, RouteSteps = steps, X = -44, Y = 33,
                Prefix = "작업 접근", TargetLabel = "대상 B (-44,33)", TargetKey = "target:B", StationId = "Kiln",
            };

            // Initial entry + 3 reentries without progress (Reentries reaches 3, each followed by handback).
            for (int i = 0; i < 4; i++)
            {
                nextProbe = ProbeA(-1);
                AIBrain.UpdateDestApproach(w, p, obs);
                nextProbe = ProbeA(3);
                AIBrain.UpdateDestApproach(w, p, obs);
            }
            bool noneBefore4th = blockedCalls == 0;

            // Activate B right before A's 4th reentry so B is the last active target.
            nextProbe = ProbeB(-1);
            AIBrain.UpdateDestApproach(w, p, obs);
            bool bWasActive = AIBrain.DestApproachOn && AIBrain.ActiveDestApproachForTest()?.TargetKey == "target:B";

            // 4th reentry on A -> MUST exhaust A and dispatch OnBlocked once with A's coords/key/label (NOT B's!).
            nextProbe = ProbeA(-1);
            AIBrain.UpdateDestApproach(w, p, obs);

            bool logOk = logs.Exists(l => l.Contains("DEST-APPROACH-BLOCKED:") && l.Contains("cause=reentry") && l.Contains("target=target:A"));
            bool dispatchOk = blockedCalls == 1
                && blk.Cause == DestApproachCause.Reentry
                && blk.TargetKey == "target:A"
                && blk.X == 21 && blk.Y == -7
                && blk.TargetLabel == "대상 A (21,-7)"
                && blk.StationId == "Furnace"
                && blk.Why.Contains("(21,-7)")
                && !blk.Why.Contains("(-44,33)")
                && AIBrain.IsDestApproachExhausted("target:A")
                && !AIBrain.IsDestApproachExhausted("target:B");

            check(noneBefore4th && bWasActive && logOk && dispatchOk,
                $"W5a-reentry exec: 4th reentry dispatches exact exhausted probe A after active B (pre={noneBefore4th} bActive={bWasActive} log={logOk} dispatch={dispatchOk})");
        }
        finally { AIPlayerSpikeMod.OnLog = null; }
    }

    // Rejecting an exhausted request A must leave active B's Active/TargetKey/KeyClocks untouched; HandbackDestApproach preserves ExhaustedKeys; unregistered area returns false + error log.
    private static void TestRequestRejectPreservesActiveBAndHandbackAndUnregistered(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "req-only",
            OwnsGoal = () => true,
            Probe = null,
            OnBlocked = (_, __, ___, ____) => { },
        });
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:ro#1");
        AIBody.PosValue = float3.zero;

        var reqA = new DestApproachProbe { X = 12, Y = 0, Prefix = "정비 접근", TargetLabel = "A", TargetKey = "req:A" };
        var reqB = new DestApproachProbe { X = -18, Y = 4, Prefix = "정비 접근", TargetLabel = "B", TargetKey = "req:B" };

        // Exhaust A via real MoveScriptApply.
        bool onA = AIBrain.RequestDestApproach(w, p, "req-only", in reqA, triggerRebuild: false);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(w, p, 10f);
        bool exhaustedA = AIBrain.IsDestApproachExhausted("req:A");

        // Activate B and accrue 12s on B's clock in 0.5s frame ticks.
        bool onB = AIBrain.RequestDestApproach(w, p, "req-only", in reqB, triggerRebuild: false);
        for (float t = 20f; t <= 32f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
        float bClockBefore = AIBrain.ActiveDestApproachForTest()?.KeyClocks["req:B"].NoCloserElapsed ?? -1f;

        // Re-request exhausted A -> MUST return false AND leave B active with exact key & clock!
        bool rejectA = !AIBrain.RequestDestApproach(w, p, "req-only", in reqA, triggerRebuild: false);
        var stAfterReject = AIBrain.ActiveDestApproachForTest();
        bool bPreserved = stAfterReject != null
            && stAfterReject.Active
            && stAfterReject.TargetKey == "req:B"
            && stAfterReject.KeyClocks.TryGetValue("req:B", out var bClockAfter)
            && Math.Abs(bClockAfter.NoCloserElapsed - bClockBefore) < 0.01f
            && Math.Abs(bClockBefore - 12f) < 0.01f;

        // Explicit handback for request-only area turns Active off while preserving ExhaustedKeys(A).
        bool hbOk = AIBrain.HandbackDestApproach("req-only", "req:B")
            && !AIBrain.DestApproachOn
            && AIBrain.IsDestApproachExhausted("req:A")
            && !AIBrain.RequestDestApproach(w, p, "req-only", in reqA, triggerRebuild: false);

        // Unregistered areaId returns false and logs error for both Request and Handback.
        int traceBefore = Harness.Trace.Count;
        bool unregReq = !AIBrain.RequestDestApproach(w, p, "no-such-area", in reqB, triggerRebuild: false);
        bool unregHb = !AIBrain.HandbackDestApproach("no-such-area");
        bool unregLogged = Harness.Trace.Count >= traceBefore + 2
            && Harness.Trace[traceBefore].Contains("unregistered area 'no-such-area'");

        check(onA && exhaustedA && onB && rejectA && bPreserved && hbOk && unregReq && unregHb && unregLogged,
            $"W5a-req exec: reject A keeps B active/clock, Handback preserves ExhaustedKeys, unregistered false+log (exA={exhaustedA} bPres={bPreserved} hb={hbOk} unreg={unregReq && unregHb && unregLogged})");
    }

    // Real CraftDestApproachOnEnter, ConsumeReadyUnseenErrandFail, ReleaseUnseenErrandFailForAlternative, AllowChestForApproach, and IsRunningCraftWorkSkill.
    private static void TestRealUF4UnseenHandoffAndCraftWorkSkillGuard(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        var tileA = new int2(20, 4);
        const string keyA = "inventory:errand_store:20,4:2:0:1:5";
        const string keyOther = "inventory:errand_store:9,9:2:0:1:5";

        // 1) Enter unseen-fail chest -> real CraftDestApproachOnEnter clears ErrandFailedFor and releases only keyA's FailRest.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:u#1");
        int rev = AIGoals.GoalRevision;
        var cs = AIBrain.EnsureCraftStateForTest(rev);
        cs.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
            new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "u1", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
        cs.NoteEnd(keyA, 1, "길 막힘", false, 12f, CraftScriptParams.Default);
        cs.Leave(keyOther, 45f, "다른 상자 보류", 12f);
        AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
        bool allowUnseenTrue = AIBrain.AllowChestForApproachForTest(tileA);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, RouteSteps = -1, X = tileA.x, Y = tileA.y,
            Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool enterReleased = AIBrain.DestApproachOn
            && !AIBase.ErrandFailedFor(AIGoals.Goal)
            && !cs.Excluded(keyA, 13f)
            && cs.Excluded(keyOther, 13f);

        // 2) Ready handback (RouteSteps >= 0 directly after unseen fail) -> real ConsumeReadyUnseenErrandFail clears ErrandFail, releases FailRest, AND pins tileA!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.Wood, "Wood", 5, "llm:u#2");
        rev = AIGoals.GoalRevision;
        cs = AIBrain.EnsureCraftStateForTest(rev);
        cs.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
            new CraftFacts { Now = 10f, Step = GoalKind.Take, StepKey = "u2", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
        cs.NoteEnd(keyA, 1, "길 막힘", false, 12f, CraftScriptParams.Default);
        AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, RouteSteps = 6, X = tileA.x, Y = tileA.y,
            Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool hasPin = AIBrain.PeekDestApproachChestPin(rev, out var pinned);
        AIBrain.ClearDestApproachChestPin();
        bool readyReleasedAndPinned = !AIBrain.DestApproachOn
            && !AIBase.ErrandFailedFor(AIGoals.Goal)
            && !cs.Excluded(keyA, 13f)
            && hasPin && pinned.x == tileA.x && pinned.y == tileA.y;

        // 3) Store alternative handback (DirectNamed=false, HasAlternative=true, RouteSteps=-1) -> real ReleaseUnseenErrandFailForAlternative clears ErrandFail!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:u#3");
        rev = AIGoals.GoalRevision;
        cs = AIBrain.EnsureCraftStateForTest(rev);
        cs.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
            new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "u3", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
        cs.NoteEnd(keyA, 1, "길 막힘", false, 12f, CraftScriptParams.Default);
        AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = false, HasAlternative = true, RouteSteps = -1, X = tileA.x, Y = tileA.y,
            Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool altReleased = !AIBrain.DestApproachOn && !AIBase.ErrandFailedFor(AIGoals.Goal) && !cs.Excluded(keyA, 13f);

        // 4) Non-unseen fail (unseen=false or ChestFull) MUST NOT be allowed or released.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:u#4");
        AIBase.ErrandEnded(tileA, "상자 가득 참", AIGoals.Goal, failed: true, kind: ErrandFailKind.ChestFull, errandKey: keyA, unseen: true);
        bool chestFullBlocked = !AIBase.ErrandFailUnseen && !AIBrain.AllowChestForApproachForTest(tileA);
        AIBase.ErrandEnded(tileA, "관측된 벽 막힘", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: false);
        bool nonUnseenBlocked = !AIBase.ErrandFailUnseen && !AIBrain.AllowChestForApproachForTest(tileA);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, RouteSteps = 4, X = tileA.x, Y = tileA.y,
            Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
        bool nonUnseenKept = AIBase.ErrandFailedFor(AIGoals.Goal);

        // 5) Real IsRunningCraftWorkSkill guards craft/inventory/smelt/place/cook + smeltwait/cookwait WaitSkill, NOT generic WaitSkill.
        AIBody.Current = new WaitSkill { Key = "smeltwait:Furnace@1,2", Status = SkillStatus.Running };
        bool smeltWaitTrue = AIBrain.IsRunningCraftWorkSkillForTest();
        AIBody.Current = new WaitSkill { Key = "cookwait:Pot@1,2", Status = SkillStatus.Running };
        bool cookWaitTrue = AIBrain.IsRunningCraftWorkSkillForTest();
        AIBody.Current = new WaitSkill { Key = "idle:wait", Status = SkillStatus.Running };
        bool genericWaitFalse = !AIBrain.IsRunningCraftWorkSkillForTest();
        AIBody.Current = new SmeltSkill { Key = "smelt:1,2", Status = SkillStatus.Running };
        bool smeltSkillTrue = AIBrain.IsRunningCraftWorkSkillForTest();
        AIBody.Current = null;
        bool workGuardOk = smeltWaitTrue && cookWaitTrue && genericWaitFalse && smeltSkillTrue;

        check(allowUnseenTrue && enterReleased && readyReleasedAndPinned && altReleased && chestFullBlocked && nonUnseenBlocked && nonUnseenKept && workGuardOk,
            $"W5a-14b exec: real UF-4 enter/ready+pin/alt/non-unseen + IsRunningCraftWorkSkill (enter={enterReleased} readyPin={readyReleasedAndPinned} alt={altReleased} keepNonUnseen={chestFullBlocked && nonUnseenBlocked && nonUnseenKept} workGuard={workGuardOk})");
    }

    // Real CraftScriptBlockFromApproach -> CraftScriptApply across all 6 kinds + 4 standard recheck gates vs fallthrough EndBlocked.
    private static void TestCraftScriptBlockFromApproachSixKindsAndRechecks(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = Harness.Player;

        // 1) All 6 activity kinds verify StepWhy, MoveBlocked=true, Rule, Tier, RelatedItems, domain alternative facts, and 1 EndBlocked.
        bool VerifyKind(GoalKind kind, ObjectID item, string mode, string where, string stationId, StepWhy wantWhy, string wantRelated, string wantFactFragment)
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, kind, item, item.ToString(), 2, "llm:c#1", where: where, keep: -1, slot: -1, mode: mode);
            AIBrain.OthersWordsForTest = ". 다른 상자: (1,1)";
            AIBrain.TakeOthersWordsForTest = ". 다른 상자: (2,2)";
            AIBrain.CraftStationNoteForTest = "제작대 대안 사실";
            AISmelt.ApproachBlockFactForTest = "시설 대안 사실";
            AIPlaceGoal.ApproachBlockFactForTest = "놓기 대안 사실";
            AICook.CookNoteForTest = "솥 대안 사실";

            AIBrain.CraftScriptBlockFromApproach(w, p, 50f, new DestApproachBlock
            {
                AreaId = "craft",
                Cause = DestApproachCause.NoCloser,
                Why = "목적지 접근: 90초 동안 더 다가가지 못함 갈 수 없는 곳: 문 (5,-3)",
                X = 20,
                Y = 0,
                TargetKey = "target:20,0",
                TargetLabel = "대상 (20,0)",
                StationId = stationId,
                ElapsedSeconds = 90f,
                BestDist = 18f,
            });

            var dec = AIBrain.LastCraftDecisionForTest;
            var end = AIPlanner.LastEndForTest;
            bool relOk = string.IsNullOrEmpty(wantRelated)
                ? (dec.RelatedItems == null || dec.RelatedItems.Count == 0)
                : (dec.RelatedItems != null && dec.RelatedItems.Count == 1 && dec.RelatedItems[0] == wantRelated
                   && end.RelatedItems != null && end.RelatedItems.Count == 1 && end.RelatedItems[0] == wantRelated);

            return dec != null && dec.Blocked && dec.MoveBlocked
                && dec.Rule == "C6-목적지접근막힘"
                && dec.Tier == "dest-approach"
                && dec.BlockedKind == wantWhy
                && dec.BlockedWhy.Contains(wantFactFragment)
                && dec.BlockedWhy.Contains("갈 수 없는 곳: 문 (5,-3)")
                && AIPlanner.EndReports == 1
                && !AIGoals.Goal.IsReal
                && end != null && end.Outcome == "blocked" && end.MoveBlocked
                && relOk;
        }

        bool kStore = VerifyKind(GoalKind.Store, ObjectID.Wood, "", "", "", StepWhy.ChestNoWay, "", "다른 상자: (1,1)");
        bool kTake = VerifyKind(GoalKind.Take, ObjectID.Wood, "", "", "", StepWhy.ChestNoWay, "", "다른 상자: (2,2)");
        bool kCraft = VerifyKind(GoalKind.Craft, ObjectID.Torch, "", "station:CopperWorkbench@20,0", "CopperWorkbench", StepWhy.NothingToDo, "CopperWorkbench", "제작대 대안 사실");
        bool kSmelt = VerifyKind(GoalKind.Smelt, ObjectID.CopperBar, "put", "station:Furnace@20,0", "Furnace", StepWhy.NothingToDo, "Furnace", "시설 대안 사실");
        bool kPlace = VerifyKind(GoalKind.Place, ObjectID.Torch, "", "tile:20,0", "", StepWhy.NoSpot, "", "놓기 대안 사실");
        bool kCook = VerifyKind(GoalKind.Cook, ObjectID.None, "put", "pot:CookingPot@20,0", "", StepWhy.NothingToDo, "CookingPot", "솥 대안 사실");
        bool sixKindsOk = kStore && kTake && kCraft && kSmelt && kPlace && kCook;

        // Approach failure preserves the path diagnosis even with a picked base.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 2, "llm:sb#1", where: "base:tile:10,20");
        AIBrain.CraftScriptBlockFromApproach(w, p, 51f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.NoCloser, Why = "상자 접근: 90초", X = 10, Y = 20, TargetKey = "chest:10,20" });
        string expectedNoWay = AIBasePick.StoreWhy(false, 10, 20, AIBasePick.StoreBlock.NoWay);
        string unexpectedNoRoom = AIBasePick.StoreWhy(false, 10, 20, AIBasePick.StoreBlock.NoRoom);
        bool storeBaseActualReason = AIBrain.LastCraftDecisionForTest?.BlockedKind == StepWhy.ChestNoWay
            && AIBrain.LastCraftDecisionForTest.BlockedWhy.Contains(expectedNoWay)
            && !AIBrain.LastCraftDecisionForTest.BlockedWhy.Contains(unexpectedNoRoom);

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:cb#1", where: "");
        AIBrain.CraftStationNoteForTest = "소진 제작대 설명";
        AIBrain.CraftScriptBlockFromApproach(w, p, 52f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음", X = 25, Y = -4, TargetKey = "station:CopperWorkbench@25,-4", StationId = "CopperWorkbench" });
        bool craftExhaustedKeyForwarded = AIBrain.LastCraftExhaustedKeyForTest == "station:CopperWorkbench@25,-4"
            && AIBrain.LastCraftDecisionForTest != null
            && AIBrain.LastCraftDecisionForTest.BlockedWhy.Contains("소진 제작대 설명");

        // on the way to a facility on the ground: the drop's own reason, not the place's label with the drop's tile
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Place, ObjectID.Torch, "Torch", 1, "llm:pd#1", where: "tile:20,0");
        AIPlaceGoal.ApproachBlockFactForTest = "놓기 대안 사실"; AIPlaceGoal.NoChoiceTextValue = "바닥의 Torch (17,-3)(으)로 갈 길 없음";
        AIBrain.CraftScriptBlockFromApproach(w, p, 52f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.NoCloser, Why = "놓기 자리 접근: 90초", X = 17, Y = -3, TargetKey = "place:drop:17,-3" });
        string dropWhy = AIBrain.LastCraftDecisionForTest?.BlockedWhy ?? "";
        check(dropWhy == "놓기 자리 접근: 90초. 바닥의 Torch (17,-3)(으)로 갈 길 없음" && AIPlanner.LastEndForTest?.Outcome == "blocked" && !AIGoals.Goal.IsReal,
            $"the approach to a facility on the ground used up: the goal ends blocked with that drop's reason ({dropWhy})");

        foreach (var (why, tried) in new[] { (StepWhy.BagNoRoom, false), (StepWhy.ChestNoWay, false),
            (StepWhy.NotInChest, false), (StepWhy.ChestUnknown, false), (StepWhy.ShareShort, true), (StepWhy.ShareShort, false) })
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.Wood, "Wood", 6, "llm:take#3");
            AIInventory.MovedForTake = 1;
            if (tried) AIBase.ErrandEnded(new int2(3, 0), "몫 변동", AIGoals.Goal, true, ErrandFailKind.ShareShort);
            AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 58f, new CraftPick {
                Blocked = true, BlockedKind = why, BlockedWhy = "1/6", MoveBlocked = why == StepWhy.ChestNoWay });
            bool completed = why == StepWhy.ShareShort && !tried;
            check(AIPlanner.LastEndForTest?.Outcome == (completed ? "completed" : "blocked"),
                $"partial take 1/6: {why} tried={tried}, completed only for remaining share shortage");
        }

        // 2) Standard CraftScriptApply recheck pipeline gates:
        //    (a) CheckDone holds -> completed instead of EndBlocked!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:r#1");
        AIBody.Bag[ObjectID.Torch] = 2;
        AIBrain.CraftScriptBlockFromApproach(w, p, 60f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음" });
        bool gateCheckDone = !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1 && AIPlanner.LastEndForTest?.Outcome == "completed"
            && AIPlanner.DepositFirstRecheckCalls == 0;

        //    (a2) a place goal whose chest is down, the walk to its contents blocked -> their pickup is ended first: completed, not blocked;
        //    and with that left alone no stall is told of it
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Place, ObjectID.Torch, "Torch", 1, "llm:r#1", where: "tile:20,0");
        AIPlaceGoal.PlacingDone = true; AIGoals.CheckAfterBuild(w, p, 59f, new GoalBuildFacts()); bool noStall = AIGoals.PeekObs().Blocked.IsEmpty;
        AIPlaceGoal.PlacingDone = false; AIGoals.CheckAfterBuild(w, p, 59.5f, new GoalBuildFacts()); bool stallElse = !AIGoals.PeekObs().Blocked.IsEmpty;
        AIPlaceGoal.OnEndContents = () => AIGoalFeatures.Done = true;
        AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 60f, new CraftPick { Blocked = true, BlockedKind = StepWhy.Stalled, BlockedWhy = "진척 없음" });
        check(noStall && stallElse && !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1 && AIPlanner.LastEndForTest?.Outcome == "completed",
            $"L5 a placed chest's contents not picked up: the step is completed, not blocked, and no stall told ({noStall}/{stallElse}/{AIPlanner.LastEndForTest?.Outcome})");

        //    (b) DepositFirstRecheck == true -> 0 EndBlocked!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:r#2");
        AIPlanner.DepositFirstRecheckResult = true;
        AIBrain.CraftScriptBlockFromApproach(w, p, 61f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음" });
        bool gateDepositFirst = AIGoals.Goal.IsReal && AIPlanner.EndReports == 0 && AIPlanner.DepositFirstRecheckCalls == 1 && AIPlanner.EmptyTakeRecheckCalls == 0;

        //    (c) EmptyTakeRecheck == true -> 0 EndBlocked!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.Wood, "Wood", 2, "llm:r#3");
        AIPlanner.EmptyTakeRecheckResult = true;
        AIBrain.CraftScriptBlockFromApproach(w, p, 62f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "상자 접근: 길 없음" });
        bool gateEmptyTake = AIGoals.Goal.IsReal && AIPlanner.EndReports == 0 && AIPlanner.EmptyTakeRecheckCalls == 1 && AIPlanner.BlockedRecheckCalls == 0;

        //    (d) BlockedRecheck == true -> 0 EndBlocked!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:r#4");
        AIPlanner.BlockedRecheckResult = true;
        AIBrain.CraftScriptBlockFromApproach(w, p, 63f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.Nothing, Why = "제작대 접근: 길 없음" });
        bool gateBlockedRecheck = AIGoals.Goal.IsReal && AIPlanner.EndReports == 0 && AIPlanner.BlockedRecheckCalls == 1;

        //    (e) Fallthrough (all 4 gates false) -> EndBlocked called exactly once!
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "Torch", 2, "llm:r#5");
        AIBrain.CraftScriptBlockFromApproach(w, p, 64f, new DestApproachBlock { AreaId = "craft", Cause = DestApproachCause.NoCloser, Why = "제작대 접근: 90초 동안 더 다가가지 못함", StationId = "CopperWorkbench" });
        bool gateFallthrough = !AIGoals.Goal.IsReal && AIPlanner.EndReports == 1
            && AIPlanner.DepositFirstRecheckCalls == 1 && AIPlanner.EmptyTakeRecheckCalls == 1 && AIPlanner.BlockedRecheckCalls == 1
            && AIPlanner.LastEndForTest?.Outcome == "blocked" && AIPlanner.LastEndForTest.MoveBlocked;

        check(sixKindsOk && storeBaseActualReason && craftExhaustedKeyForwarded && gateCheckDone && gateDepositFirst && gateEmptyTake && gateBlockedRecheck && gateFallthrough,
            $"W5a-9 exec: CraftScriptBlockFromApproach 6 kinds, picked-base/exhausted-key facts & 5 recheck gates (6kinds={sixKindsOk} baseReason={storeBaseActualReason} craftKey={craftExhaustedKeyForwarded} done={gateCheckDone} dep={gateDepositFirst} empty={gateEmptyTake} recheck={gateBlockedRecheck} endBlocked={gateFallthrough})");
    }

    private sealed class DestructiveBodySkill : AISkill
    {
        private readonly bool _canDig;
        private readonly bool _walkOnly;
        public DestructiveBodySkill(string key, bool canDig, bool walkOnly = false, bool userCommand = false)
        {
            Key = key;
            Name = key;
            _canDig = canDig;
            _walkOnly = walkOnly;
            UserCommand = userCommand;
        }
        public override bool CanDigOrFill => _canDig;
        public override bool IsWalkOnly => _walkOnly;
        public override bool Start(World server, Entity player, float now) => true;
        public override BodyInput Tick(World server, Entity player, float now) => BodyInput.Idle;
    }

    private sealed class TrackingStepsEnumerable : IEnumerable<int>
    {
        private readonly IEnumerable<int> _inner;
        public int DisposedAccessCount;
        public TrackingStepsEnumerable(IEnumerable<int> inner) { _inner = inner; }
        public IEnumerator<int> GetEnumerator() => new TrackingEnumerator(_inner.GetEnumerator(), this);
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

        private sealed class TrackingEnumerator : IEnumerator<int>
        {
            private readonly IEnumerator<int> _e;
            private readonly TrackingStepsEnumerable _owner;
            private bool _disposed;
            public TrackingEnumerator(IEnumerator<int> e, TrackingStepsEnumerable owner) { _e = e; _owner = owner; }
            public int Current { get { if (_disposed) _owner.DisposedAccessCount++; return _e.Current; } }
            object System.Collections.IEnumerator.Current => Current;
            public bool MoveNext() { if (_disposed) { _owner.DisposedAccessCount++; return false; } return _e.MoveNext(); }
            public void Reset() => _e.Reset();
            public void Dispose() { _disposed = true; _e.Dispose(); }
        }
    }

    // Real StepPreparation + real UpdateDestApproach + real FlushPendingDestApproachBlock + real builtin craft consumer
    // (CraftScriptBlockFromApproach -> CraftScriptApply -> AIGoals.EndBlocked -> ClearGoal -> CancelPreparation -> job.Dispose).
    private static void TestDelta1N1DeferredReentryAndElapsedBestDist(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        var logs = new List<string>();
        AIPlayerSpikeMod.OnLog = msg => logs.Add(msg);
        try
        {
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:n1real#1", where: "chest:21,-7");

            DestApproachProbe ProbeA(int steps) => new DestApproachProbe
            {
                Eligible = true, DirectNamed = true, RouteSteps = steps, X = 21, Y = -7,
                Prefix = "상자 접근", TargetLabel = "상자 (21,-7)", TargetKey = "chest:21,-7",
            };
            DestApproachProbe ProbeB(int steps) => new DestApproachProbe
            {
                Eligible = true, DirectNamed = true, RouteSteps = steps, X = -44, Y = 33,
                Prefix = "상자 접근", TargetLabel = "상자 (-44,33)", TargetKey = "chest:-44,33",
            };

            // 1) Enter A at dist=14 (player at (7,-7) -> dist to (21,-7) == 14.0), accumulate 25s on A's clock.
            AIBody.PosValue = new float3(7f, 0f, -7f);
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeA(-1);
            AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = AIBody.PosValue });
            for (float t = 100f; t <= 125f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
            // Handback A then 3 more no-progress reentries + handbacks (Reentries reaches 3, A keeps Elapsed=25s, BestDist=14).
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeA(4);
            AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = AIBody.PosValue });
            for (int i = 0; i < 3; i++)
            {
                AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeA(-1);
                AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = AIBody.PosValue });
                AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeA(4);
                AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = AIBody.PosValue });
            }

            // 2) Activate B at dist=20 (player at (-24,33) -> dist to (-44,33) == 20.0), accumulate 8s on B's clock.
            AIBody.PosValue = new float3(-24f, 0f, 33f);
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeB(-1);
            AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = AIBody.PosValue });
            for (float t = 200f; t <= 208f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);

            // 3) Run 4th reentry on A INSIDE real StepPreparation (nested PreparationSteps -> BuildCandidateSteps, matching AIBrain.Preparation.cs:474)
            //    using real builtin craft area: UpdateDestApproach queues PendingBlock & throws PreparationChanged -> StepPreparation cancels cleanly
            //    with 0 BuildFailed, 0 LogError, 0 disposed enumerator access, and 0 EndBlocked during build!
            AIBody.PosValue = new float3(7f, 0f, -7f);
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => ProbeA(-1);
            TrackingStepsEnumerable tracked = null;
            IEnumerable<int> RealBuildSteps(AIBrain.Preparation j)
            {
                AIBrain.UpdateDestApproach(j.World, j.Player, j.Observation);
                yield return AIBrain.R2Split;
                yield return 1;
            }
            IEnumerable<int> NestedPrepSteps(AIBrain.Preparation j)
            {
                foreach (var step in RealBuildSteps(j)) yield return step;
            }
            var job1 = AIBrain.StartPreparationForTest(w, p, 210f, (j, _) => tracked = new TrackingStepsEnumerable(NestedPrepSteps(j)));
            for (int f = 0; f < 10 && AIBrain.HasActivePreparationForTest; f++)
            {
                UnityEngine.Time.frameCount++;
                UnityEngine.Time.realtimeSinceStartup = 210f + f * 0.016f;
                AIBrain.RunStepPreparationForTest(w, p, UnityEngine.Time.realtimeSinceStartup);
            }

            bool deferredDuringBuild = !AIBrain.HasActivePreparationForTest
                && job1.Disposed && job1.Steps == null
                && tracked != null && tracked.DisposedAccessCount == 0
                && AIBrain.BuildFailedCount == 0 && AIBrain.LastBuildException == null
                && AIPlayerSpikeMod.ErrorCount == 0
                && AIPlanner.EndReports == 0
                && AIGoals.Goal.IsReal
                && AIBrain.IsDestApproachExhausted("chest:21,-7");

            // 4) Outside build: FlushPendingDestApproachBlock dispatches through real craft consumer
            //    (CraftScriptBlockFromApproach -> CraftScriptApply -> AIGoals.EndBlocked -> ClearGoal) ONCE with A's 25s / 14.0!
            bool flushed1 = AIBrain.FlushPendingDestApproachBlock(w, p, 212f);
            bool flushed2 = AIBrain.FlushPendingDestApproachBlock(w, p, 213f);
            var dec1 = AIBrain.LastCraftDecisionForTest;
            var end1 = AIPlanner.LastEndForTest;
            bool logAElapsedBest = logs.Exists(l => l.Contains("DEST-APPROACH-BLOCKED:") && l.Contains("cause=reentry")
                && l.Contains("elapsed=25.0s") && l.Contains("best=14.0") && l.Contains("target=chest:21,-7"));
            bool aMetricsAndCraftOk = flushed1 && !flushed2
                && AIPlanner.EndReports == 1
                && !AIGoals.Goal.IsReal
                && end1 != null && end1.Outcome == "blocked" && end1.MoveBlocked
                && dec1 != null && dec1.Blocked && dec1.Rule == "C6-목적지접근막힘"
                && dec1.BlockedWhy.Contains("(21,-7)") && !dec1.BlockedWhy.Contains("(-44,33)")
                && dec1.BlockedWhy.Contains("가장 가까웠던 14칸") && !dec1.BlockedWhy.Contains("가장 가까웠던 20칸")
                && logAElapsedBest;

            // 5) Non-vacuity control: calling real CraftScriptBlockFromApproach directly inside nested PreparationSteps -> BuildCandidateSteps
            //    (the pre-fix synchronous dispatch) still raises NullReferenceException after goal cancellation. It cannot count against a new goal.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:n1old#1", where: "chest:21,-7");
            IEnumerable<int> DirectOldInnerSteps(AIBrain.Preparation j)
            {
                AIBrain.CraftScriptBlockFromApproach(j.World, j.Player, 215f, new DestApproachBlock
                {
                    AreaId = "craft", Cause = DestApproachCause.Reentry,
                    Why = "상자 접근: 상자 (21,-7) 쪽으로 진척 없이 재진입 4회", X = 21, Y = -7,
                    TargetKey = "chest:21,-7", TargetLabel = "상자 (21,-7)", ElapsedSeconds = 25f, BestDist = 14f,
                });
                yield return AIBrain.R2Split;
            }
            IEnumerable<int> DirectOldOuterSteps(AIBrain.Preparation j)
            {
                foreach (var step in DirectOldInnerSteps(j)) yield return step;
            }
            AIBrain.StartPreparationForTest(w, p, 215f, (j, _) => DirectOldOuterSteps(j));
            for (int f = 0; f < 10 && AIBrain.HasActivePreparationForTest; f++)
            {
                UnityEngine.Time.frameCount++;
                UnityEngine.Time.realtimeSinceStartup = 215f + f * 0.016f;
                AIBrain.RunStepPreparationForTest(w, p, UnityEngine.Time.realtimeSinceStartup);
            }
            bool oldBehaviorReproducesCrash = AIBrain.BuildFailedCount == 0
                && AIBrain.LastBuildException is NullReferenceException
                && AIPlayerSpikeMod.ErrorCount == 1;

            // 6) Direct top-level mid-step cancellation guard: StepPreparation checks job.Disposed / job.Steps == null
            //    before reading job.Steps.Current, avoiding disposed enumerator access.
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:n1real#2", where: "chest:21,-7");
            TrackingStepsEnumerable tracked2 = null;
            IEnumerable<int> MidStepCancelSteps(AIBrain.Preparation j)
            {
                AIBrain.CraftScriptBlockFromApproach(j.World, j.Player, 220f, new DestApproachBlock
                {
                    AreaId = "craft", Cause = DestApproachCause.Reentry,
                    Why = "상자 접근: 상자 (21,-7) 쪽으로 진척 없이 재진입 4회", X = 21, Y = -7,
                    TargetKey = "chest:21,-7", TargetLabel = "상자 (21,-7)", ElapsedSeconds = 25f, BestDist = 14f,
                });
                yield return AIBrain.R2Split;
            }
            var job2 = AIBrain.StartPreparationForTest(w, p, 220f, (j, _) => tracked2 = new TrackingStepsEnumerable(MidStepCancelSteps(j)));
            for (int f = 0; f < 10 && AIBrain.HasActivePreparationForTest; f++)
            {
                UnityEngine.Time.frameCount++;
                UnityEngine.Time.realtimeSinceStartup = 220f + f * 0.016f;
                AIBrain.RunStepPreparationForTest(w, p, UnityEngine.Time.realtimeSinceStartup);
            }
            bool directCancelGuarded = !AIBrain.HasActivePreparationForTest
                && job2.Disposed && job2.Steps == null
                && tracked2 != null && tracked2.DisposedAccessCount == 0
                && AIBrain.BuildFailedCount == 0 && AIBrain.LastBuildException == null
                && AIPlayerSpikeMod.ErrorCount == 0
                && AIPlanner.EndReports == 1
                && !AIGoals.Goal.IsReal;

            check(deferredDuringBuild && aMetricsAndCraftOk && oldBehaviorReproducesCrash && directCancelGuarded,
                $"W5a-N1 exec: real StepPreparation + real craft EndBlocked/ClearGoal/CancelPreparation integration (defer={deferredDuringBuild} flushCraft={aMetricsAndCraftOk} oldNreControl={oldBehaviorReproducesCrash} directGuard={directCancelGuarded})");
        }
        finally { AIPlayerSpikeMod.OnLog = null; }
    }

    // Delta-1 N3 & C1: DestApproachWalkOnlyForBody stops dig:/follow:/gather:mine when move script owns body,
    // stays false under combat control or host UserCommand=true, and re-applies on the very first DestApproachFrame after returning.
    private static void TestDelta1N3C1WalkOnlyForBodyCombatHostReturn(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        AIBrain.RegisterDestApproachArea(new DestApproachArea { Id = "wo-body", OwnsGoal = () => true });
        AIGoals.SetGoal(w, p, GoalKind.Place, ObjectID.CopperWorkbench, "CopperWorkbench", 1, "llm:wo#1");
        AIBody.PosValue = float3.zero;
        AIBrain.SetCombatForTest(false);
        AIDetonate.Waiting = false;

        var woReq = new DestApproachProbe
        {
            X = 18, Y = 0, WalkOnly = true,
            Prefix = "놓기 자리 접근", TargetLabel = "기지 계획 자리 (18,0)", TargetKey = "plan:s1@18,0",
        };
        bool onWo = AIBrain.RequestDestApproach(w, p, "wo-body", in woReq, triggerRebuild: false);
        bool bodyGuardOn = onWo && AIBrain.DestApproachWalkOnly && AIBrain.DestApproachWalkOnlyForBody;

        // 1) Under combat control (StepScriptBlockedByCombat / S._inCombat), !MoveScriptInCharge, or AIDetonate.Waiting:
        //    DestApproachWalkOnlyForBody MUST be false (combat fill retreat is allowed).
        AIBrain.SetCombatForTest(true);
        var combatRetreat = new DestructiveBodySkill("dig:5,0", canDig: true, walkOnly: false, userCommand: false);
        AIBody.Current = combatRetreat;
        bool combatAllows = AIBrain.DestApproachWalkOnly && !AIBrain.DestApproachWalkOnlyForBody;
        AIBrain.DestApproachFrame(w, p, 10f);
        bool combatNotStopped = AIBody.Current == combatRetreat && combatRetreat.Status == SkillStatus.Running;
        AIBrain.SetCombatForTest(false);

        AITestControl.Held = true;
        bool notInChargeAllows = !AIBrain.MoveScriptInCharge && AIBrain.DestApproachWalkOnly && !AIBrain.DestApproachWalkOnlyForBody;
        AITestControl.Held = false;

        AIDetonate.Waiting = true;
        bool detonateAllows = AIBrain.DestApproachWalkOnly && !AIBrain.DestApproachWalkOnlyForBody;
        AIDetonate.Waiting = false;

        // 2) Host direct dig command (UserCommand=true): DestApproachWalkOnlyForBody MUST be false and NOT stopped on frame!
        var hostDig = new DestructiveBodySkill("dig:8,0", canDig: true, walkOnly: false, userCommand: true);
        AIBody.Current = hostDig;
        bool hostAllows = AIBrain.DestApproachWalkOnly && !AIBrain.DestApproachWalkOnlyForBody;
        AIBrain.DestApproachFrame(w, p, 11f);
        bool hostNotStopped = AIBody.Current == hostDig && hostDig.Status == SkillStatus.Running;

        // 3) Return from combat/host: very first DestApproachFrame tick MUST re-apply WalkOnlyForBody and stop dig:, follow:, and gather:mine!
        bool StopKindOnFirstFrame(string key, bool canDig, float t)
        {
            var sk = new DestructiveBodySkill(key, canDig: canDig, walkOnly: false, userCommand: false);
            AIBody.Current = sk;
            bool guardTrue = AIBrain.DestApproachWalkOnlyForBody;
            AIBrain.DestApproachFrame(w, p, t);
            return guardTrue && AIBody.Current == null && sk.Status == SkillStatus.Cancelled;
        }
        bool stoppedDig = StopKindOnFirstFrame("dig:5,0", canDig: true, 12f);
        bool stoppedFollow = StopKindOnFirstFrame("follow:1", canDig: false, 13f);
        bool stoppedGatherMine = StopKindOnFirstFrame("gather:mine:1,2", canDig: true, 14f);

        AIBody.Current = null;
        check(bodyGuardOn && combatAllows && combatNotStopped && notInChargeAllows && detonateAllows && hostAllows && hostNotStopped && stoppedDig && stoppedFollow && stoppedGatherMine,
            $"W5a-N3/C1 exec: DestApproachWalkOnlyForBody combat/host allowance & first-tick return re-apply (on={bodyGuardOn} combat={combatAllows && combatNotStopped} notInCharge={notInChargeAllows} det={detonateAllows} host={hostAllows && hostNotStopped} stopDig={stoppedDig} stopFollow={stoppedFollow} stopGather={stoppedGatherMine})");
    }

    // Host direct command (UserCommand=true) suspends approach clock for >100s, pauses MoveScriptApply exhaustion/apply
    // without _needCall churn, and re-applies WalkOnly protection & clock on the first frame after command ends.
    private static void TestHostUserCommandClockAndApplyPause(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        int blockedCalls = 0;
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "host-cmd-area",
            OwnsGoal = () => true,
            OnBlocked = (_, __, ___, ____) => blockedCalls++,
        });
        AIGoals.SetGoal(w, p, GoalKind.Place, ObjectID.CopperWorkbench, "CopperWorkbench", 1, "llm:hc#1");
        AIBody.PosValue = float3.zero;
        AIBrain.SetCombatForTest(false);
        AIDetonate.Waiting = false;

        var req = new DestApproachProbe
        {
            X = 24, Y = 0, WalkOnly = true,
            Prefix = "놓기 자리 접근", TargetLabel = "기지 계획 자리 (24,0)", TargetKey = "plan:hc@24,0",
        };
        bool reqOn = AIBrain.RequestDestApproach(w, p, "host-cmd-area", in req, triggerRebuild: false);
        var hostSkill = new DestructiveBodySkill("dig:8,0", canDig: true, walkOnly: false, userCommand: true);
        AIBody.Current = hostSkill;
        AIBrain.NeedCallForTest = false;

        // Run DestApproachFrame for >100s while host UserCommand is running -> elapsed stays 0, _needCall stays false, host skill kept running.
        for (float t = 10f; t <= 120f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
        var stDuring = AIBrain.ActiveDestApproachForTest();
        bool clockFrozen = stDuring != null
            && Math.Abs(stDuring.NoCloserElapsed) < 0.001f
            && !AIBrain.NeedCallForTest
            && AIBody.Current == hostSkill && hostSkill.Status == SkillStatus.Running;

        // MoveScriptApply pauses exhaustion/apply while UserCommand is running (0 OnBlocked, 0 ExhaustedKeys, 0 ApplyPick, _needCall stays false).
        var normalPick = new AICandidate { kind = "dig", key = "dig:24,0", tile = new int2(24, 0), progress = true };
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-막힘", Replan = true, WorkCause = DestApproachCause.Nothing, ReplanReason = "길 없음" },
            new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: normalPick);
        AIBrain.RunMoveScriptApplyForTest(w, p, 121f);
        bool applyPaused = blockedCalls == 0
            && !AIBrain.IsDestApproachExhausted("plan:hc@24,0")
            && AIBody.Current == hostSkill && !AIBrain.HasPendingChoices
            && !AIBrain.NeedCallForTest
            && AIBrain.DestApproachOn;

        // Host command ends; first body tick with a non-walk-only skill immediately re-applies WalkOnly protection and resumes clock.
        hostSkill.Status = SkillStatus.Done;
        var strayDig = new DestructiveBodySkill("dig:5,0", canDig: true, walkOnly: false, userCommand: false);
        AIBody.Current = strayDig;
        AIBrain.DestApproachFrame(w, p, 122f); // return tick: stops strayDig immediately, dt=0
        bool reappliedOnFirstTick = AIBrain.DestApproachWalkOnlyForBody
            && AIBody.Current == null && strayDig.Status == SkillStatus.Cancelled
            && Math.Abs((AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f)) < 0.001f;
        AIBrain.DestApproachFrame(w, p, 122.5f);
        AIBrain.DestApproachFrame(w, p, 123.0f);
        float resumedElapsed = AIBrain.ActiveDestApproachForTest()?.NoCloserElapsed ?? -1f;
        bool clockResumed = Math.Abs(resumedElapsed - 1.0f) < 0.01f;

        check(reqOn && clockFrozen && applyPaused && reappliedOnFirstTick && clockResumed,
            $"W5a-hostcmd exec: UserCommand freezes clock >100s & pauses MoveScriptApply, first return tick re-applies WalkOnly & resumes clock (frozen={clockFrozen} paused={applyPaused} reapply={reappliedOnFirstTick} resumed={clockResumed}:{resumedElapsed:F1}s)");
    }

    // Delta-1 C3: (1) 4th reentry while ReplanPending=true adds 0 ExhaustedKeys & 0 OnBlocked, then exhausts once after clear;
    //             (2) 90s Pick -> ReplanPending becomes true before MoveScriptApply -> 0 ExhaustedKeys & 0 OnBlocked, then exhausts once after clear.
    private static void TestDelta1C3ReplanPendingReentryAndPickApplyFlip(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };

        // Part 1: 4th reentry held while AIPlanner.ReplanPending == true.
        Harness.Reset();
        int reBlocked = 0;
        DestApproachProbe nextProbe = default;
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "c3-reentry",
            OwnsGoal = () => true,
            Probe = (_, __, ___, ____) => nextProbe,
            OnBlocked = (_, __, ___, ____) => reBlocked++,
        });
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:c3#1");
        AIBody.PosValue = float3.zero;
        var obs = new AIObservation { pos = float3.zero };
        var pBlock = new DestApproachProbe { Eligible = true, RouteSteps = -1, X = 15, Y = 0, Prefix = "접근", TargetLabel = "A", TargetKey = "c3:A" };
        var pOpen = new DestApproachProbe { Eligible = true, RouteSteps = 4, X = 15, Y = 0, Prefix = "접근", TargetLabel = "A", TargetKey = "c3:A" };
        for (int i = 0; i < 4; i++)
        {
            nextProbe = pBlock;
            AIBrain.UpdateDestApproach(w, p, obs);
            nextProbe = pOpen;
            AIBrain.UpdateDestApproach(w, p, obs);
        }
        AIPlanner.SetReplanPendingForTest(true);
        nextProbe = pBlock;
        AIBrain.UpdateDestApproach(w, p, obs);
        bool reentryHeld = reBlocked == 0 && !AIBrain.IsDestApproachExhausted("c3:A");
        AIPlanner.SetReplanPendingForTest(false);
        AIBrain.UpdateDestApproach(w, p, obs);
        bool reentryFiredAfterClear = reBlocked == 1 && AIBrain.IsDestApproachExhausted("c3:A");

        // Part 2: 90s Pick with ReplanPending=false (ApproachNoCloser=true), THEN ReplanPending flips true before MoveScriptApply ->
        //         Apply MUST defer with 0 ExhaustedKeys and 0 OnBlocked; after ReplanPending clears, re-pick+apply exhausts once!
        Harness.Reset();
        int ncBlocked = 0;
        AIBrain.RegisterDestApproachArea(new DestApproachArea
        {
            Id = "c3-90s",
            OwnsGoal = () => true,
            OnBlocked = (_, __, ___, ____) => ncBlocked++,
        });
        AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:c3#2");
        AIBody.PosValue = float3.zero;
        var req90 = new DestApproachProbe { X = 25, Y = 0, Prefix = "접근", TargetLabel = "B", TargetKey = "c3:B" };
        AIBrain.RequestDestApproach(w, p, "c3-90s", in req90, triggerRebuild: false);
        for (float t = 10f; t <= 100.5f; t += 0.5f) AIBrain.DestApproachFrame(w, p, t);
        AIPlanner.SetReplanPendingForTest(false);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-탐색", Replan = false }, obs, partial: false, replanPending: false);
        bool pickSawExhausted = AIBrain.LastMoveApproachNoCloserForTest;
        // ReplanPending starts between Pick and Apply!
        AIPlanner.SetReplanPendingForTest(true);
        AIBrain.NeedCallForTest = false;
        AIBrain.RunMoveScriptApplyForTest(w, p, 101f);
        bool applyDeferredOnFlip = ncBlocked == 0
            && !AIBrain.IsDestApproachExhausted("c3:B")
            && AIBrain.DestApproachOn
            && AIBrain.NeedCallForTest;
        // Clear ReplanPending -> still blocked -> exhausts cleanly once.
        AIPlanner.SetReplanPendingForTest(false);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-탐색", Replan = false }, obs, partial: false, replanPending: false);
        AIBrain.RunMoveScriptApplyForTest(w, p, 102f);
        bool applyFiredAfterClear = ncBlocked == 1
            && AIBrain.IsDestApproachExhausted("c3:B")
            && !AIBrain.DestApproachOn;

        check(reentryHeld && reentryFiredAfterClear && pickSawExhausted && applyDeferredOnFlip && applyFiredAfterClear,
            $"W5a-C3 exec: ReplanPending holds 4th reentry & Pick->Apply 90s flip, fires once after clear (reHold={reentryHeld} reFire={reentryFiredAfterClear} flipHold={pickSawExhausted && applyDeferredOnFlip} flipFire={applyFiredAfterClear})");
    }

    // While ReplanPending=true: (1) 4th reentry hold (Active=false) followed by same-build CraftScriptState.Decide produces
    // 0 OnBlocked, 0 ExhaustedKeys, and 0 craft EndBlocked; (2) ConsumeReadyUnseenErrandFail skips key exhaustion and craft
    // does not EndBlocked; (3) after ReplanPending clears, the still-blocked target is processed exactly once.
    private static void TestReplanPendingCraftBlockGuardAndUnseenHandback(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        var obs = new AIObservation { pos = float3.zero };

        // Part 1: Builtin craft area 4th reentry held while ReplanPending=true -> same-build CraftScriptState.Decide yields Block=false & EndBlocked=0.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:rp#1", where: "chest:15,0");
        var pBlock = new DestApproachProbe { Eligible = true, DirectNamed = true, RouteSteps = -1, X = 15, Y = 0, Prefix = "상자 접근", TargetLabel = "상자 (15,0)", TargetKey = "chest:15,0" };
        var pOpen = new DestApproachProbe { Eligible = true, DirectNamed = true, RouteSteps = 4, X = 15, Y = 0, Prefix = "상자 접근", TargetLabel = "상자 (15,0)", TargetKey = "chest:15,0" };
        for (int i = 0; i < 4; i++)
        {
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => pBlock;
            AIBrain.UpdateDestApproach(w, p, obs);
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => pOpen;
            AIBrain.UpdateDestApproach(w, p, obs);
        }

        AIPlanner.SetReplanPendingForTest(true);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => pBlock;
        AIBrain.UpdateDestApproach(w, p, obs);
        var cs1 = AIBrain.EnsureCraftStateForTest(AIGoals.GoalRevision);
        var dec1 = cs1.Decide(Array.Empty<CraftRow>(), new CraftFacts
        {
            Now = 20f, Step = GoalKind.Store, StepKey = "rp1", Hp = 100, MaxHp = 100,
            ReplanPending = AIPlanner.ReplanPending,
        }, CraftScriptParams.Default);
        AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 20f, dec1);
        bool heldNoCraftBlock = !AIBrain.DestApproachOn
            && !AIBrain.IsDestApproachExhausted("chest:15,0")
            && !dec1.Blocked && dec1.Rule == "C-재계획대기"
            && AIPlanner.EndReports == 0
            && AIGoals.Goal.IsReal;

        // Clear ReplanPending -> next build re-evaluates and processes the still-blocked target cleanly once.
        AIPlanner.SetReplanPendingForTest(false);
        AIBrain.UpdateDestApproach(w, p, obs);
        bool clearProcessedOnce = AIPlanner.EndReports == 1
            && !AIGoals.Goal.IsReal
            && AIPlanner.LastEndForTest?.Outcome == "blocked"
            && AIBrain.LastCraftDecisionForTest != null
            && AIBrain.LastCraftDecisionForTest.Rule == "C6-목적지접근막힘";

        // Part 2: ConsumeReadyUnseenErrandFail during ReplanPending=true skips ExhaustedKeys and craft does not EndBlocked;
        //         after ReplanPending clears, exhausts key and ends blocked cleanly once.
        Harness.Reset();
        var tileU = new int2(20, 4);
        const string keyU = "inventory:errand_store:20,4:2:0:1:5";
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "Wood", 5, "llm:rp#2", where: "chest:20,4");
        var probeReady = new DestApproachProbe { Eligible = true, DirectNamed = true, RouteSteps = 5, X = tileU.x, Y = tileU.y, Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4" };
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => probeReady;
        for (int i = 0; i < AIDestApproachRules.MaxNoProgressReentries; i++)
        {
            AIBase.ErrandEnded(tileU, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyU, unseen: true);
            AIBrain.UpdateDestApproach(w, p, obs);
        }

        // 4th unseen-fail ready handback while ReplanPending=true -> 0 ExhaustedKeys, 0 craft EndBlocked.
        AIBase.ErrandEnded(tileU, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyU, unseen: true);
        AIPlanner.SetReplanPendingForTest(true);
        AIBrain.UpdateDestApproach(w, p, obs);
        var cs2 = AIBrain.EnsureCraftStateForTest(AIGoals.GoalRevision);
        var dec2Pending = cs2.Decide(Array.Empty<CraftRow>(), new CraftFacts
        {
            Now = 30f, Step = GoalKind.Store, StepKey = "rp2", Hp = 100, MaxHp = 100,
            ErrandFailed = AIBase.ErrandFailedFor(AIGoals.Goal),
            ReplanPending = AIPlanner.ReplanPending,
        }, CraftScriptParams.Default);
        AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 30f, dec2Pending);
        bool unseenHeld = !AIBrain.IsDestApproachExhausted("chest:20,4")
            && !dec2Pending.Blocked && dec2Pending.Rule == "C-재계획대기"
            && AIPlanner.EndReports == 0
            && AIGoals.Goal.IsReal;

        // Clear ReplanPending -> next build exhausts key and ends blocked cleanly once.
        AIPlanner.SetReplanPendingForTest(false);
        AIBrain.UpdateDestApproach(w, p, obs);
        bool unseenExhaustedBeforeEnd = AIBrain.IsDestApproachExhausted("chest:20,4");
        var dec2Clear = cs2.Decide(Array.Empty<CraftRow>(), new CraftFacts
        {
            Now = 32f, Step = GoalKind.Store, StepKey = "rp2", Hp = 100, MaxHp = 100,
            ErrandFailed = AIBase.ErrandFailedFor(AIGoals.Goal),
            ReplanPending = AIPlanner.ReplanPending,
        }, CraftScriptParams.Default);
        AIBrain.QueueAndApplyCraftDecisionForTest(w, p, 32f, dec2Clear);
        bool unseenClearedOnce = unseenExhaustedBeforeEnd
            && dec2Clear.Blocked
            && AIPlanner.EndReports == 1
            && !AIGoals.Goal.IsReal;

        check(heldNoCraftBlock && clearProcessedOnce && unseenHeld && unseenClearedOnce,
            $"W5a-replan-craft exec: ReplanPending holds 4th reentry & unseen handback with 0 craft EndBlocked, fires once after clear (reHold={heldNoCraftBlock} reClear={clearProcessedOnce} unseenHold={unseenHeld} unseenClear={unseenClearedOnce})");
    }

    // Delta-1 C11: Both same-build open AND next-build open pass UpdateDestApproach -> real InventoryChoiceSurface -> CraftScriptLoad -> ClearDestApproachChestPin -> C6 selection
    // and choose tile A first (even when closer B exists), while the following normal build reverts to default order (closer B)!
    private static void TestDelta1C11ChestPinSurfaceLoadAndC6Selection(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        var tileA = new int2(20, 0);
        var tileB = new int2(3, 0);
        const string keyA = "inventory:errand_take:20,0:2:0:1:5";
        const string keyB = "inventory:errand_take:3,0:2:0:1:5";

        AICandidate MakeChestCand(int2 t, string k) => new AICandidate
        {
            kind = "inventory", key = k, tile = t, progress = true,
            inventory = new AIInventoryMove { mode = "errand_take", errandTile = t },
        };

        // Simulates real ComposeCandidateMenus -> C6 pick order:
        // InventoryChoiceSurface (real, extracted into InventoryChoiceSurface.cs; peeks pin & sets NextPreferredChest) -> CraftScriptLoad (takes pin) -> ClearDestApproachChestPin -> C6 CraftScriptState.Decide.
        int RunBuildAndPickChestX(AIObservation obs, int rev)
        {
            var cands = AIBrain.Surface(w, p, obs, new List<AICandidate>());
            // CraftScriptLoad peeks pin & adds only if not already in cands (matching AIBrain.CraftScript.cs:243-260).
            bool hasLoadPin = AIBrain.PeekDestApproachChestPin(rev, out var loadPin);
            var loadCand = hasLoadPin && loadPin.x == tileA.x && loadPin.y == tileA.y
                ? MakeChestCand(tileA, keyA)
                : MakeChestCand(tileB, keyB);
            if (!cands.Exists(x => x.key == loadCand.key)) cands.Add(loadCand);
            AIBrain.ClearDestApproachChestPin();

            var rows = new List<CraftRow>();
            foreach (var c in cands)
                rows.Add(new CraftRow { Kind = c.kind, Key = c.key, ExKey = c.key, Role = CraftRole.Chest });
            var cs = new CraftScriptState(1);
            var dec = cs.Decide(rows, new CraftFacts { Now = 50f, Step = GoalKind.Take, StepKey = "c11", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
            return dec.Index >= 0 ? cands[dec.Index].tile.x : -1;
        }

        bool RunScenario(bool sameBuildOpen)
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, GoalKind.Take, ObjectID.Wood, "Wood", 3, sameBuildOpen ? "llm:c11#same" : "llm:c11#next");
            int rev = AIGoals.GoalRevision;
            var obs = new AIObservation { pos = float3.zero };

            AIInventoryMenu.ChestErrandHook = (_, __, ___, ____) =>
            {
                // The first chest errand takes the preferred chest if SetNextPreferredChest was set by real InventoryChoiceSurface, otherwise closer B!
                var pref = AIInventoryMenu.NextPreferredChest;
                return pref.HasValue && pref.Value.x == tileA.x && pref.Value.y == tileA.y
                    ? MakeChestCand(tileA, keyA)
                    : MakeChestCand(tileB, keyB);
            };

            if (sameBuildOpen)
            {
                // Same build: unseen fail on A -> route opens in this same build -> ConsumeReadyUnseenErrandFail pins A!
                AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
                AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
                {
                    Eligible = true, RouteSteps = 5, X = tileA.x, Y = tileA.y,
                    Prefix = "상자 접근", TargetLabel = "상자 (20,0)", TargetKey = "chest:20,0",
                };
                AIBrain.UpdateDestApproach(w, p, obs);
            }
            else
            {
                // Next build: build 1 enters approach on A (RouteSteps=-1); build 2 opens sticky A (RouteSteps=5) -> handback pins A!
                AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
                AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
                {
                    Eligible = true, RouteSteps = -1, X = tileA.x, Y = tileA.y,
                    Prefix = "상자 접근", TargetLabel = "상자 (20,0)", TargetKey = "chest:20,0",
                };
                AIBrain.UpdateDestApproach(w, p, obs);
                if (!AIBrain.DestApproachOn) return false;
                AIBrain.CraftProbeHookForTest = (_, __, ___, sticky) => new DestApproachProbe
                {
                    Eligible = true, RouteSteps = 5,
                    X = sticky == "chest:20,0" ? tileA.x : tileB.x,
                    Y = 0,
                    Prefix = "상자 접근",
                    TargetLabel = sticky == "chest:20,0" ? "상자 (20,0)" : "상자 (3,0)",
                    TargetKey = sticky == "chest:20,0" ? "chest:20,0" : "chest:3,0",
                };
                AIBrain.UpdateDestApproach(w, p, obs);
            }

            bool pinPeekedBeforeSurface = AIBrain.PeekDestApproachChestPin(rev, out int2 peeked) && peeked.x == tileA.x && peeked.y == tileA.y;
            int firstPickX = RunBuildAndPickChestX(obs, rev);
            bool pinClearedAfterBuild = !AIBrain.PeekDestApproachChestPin(rev, out _);
            int nextBuildPickX = RunBuildAndPickChestX(obs, rev);
            return pinPeekedBeforeSurface && firstPickX == tileA.x && pinClearedAfterBuild && nextBuildPickX == tileB.x;
        }

        bool sameOk = RunScenario(sameBuildOpen: true);
        bool nextOk = RunScenario(sameBuildOpen: false);
        check(sameOk && nextOk,
            $"W5a-C11 exec: same-build & next-build open pick pinned A via real InventoryChoiceSurface -> Load -> C6, then B on next build (same={sameOk} next={nextOk})");
    }

    // Delta-1 R1 (normal dest row Pick(A) -> Request(B) -> Apply drops A and requests re-pick) & R7 (area-lost logs DEST-APPROACH off: reason=area-lost).
    private static void TestDelta1R1NormalDestMismatchAndR7AreaLostLog(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        Harness.Reset();

        var logs = new List<string>();
        AIPlayerSpikeMod.OnLog = msg => logs.Add(msg);
        try
        {
            bool ownsArea = true;
            AIBrain.RegisterDestApproachArea(new DestApproachArea
            {
                Id = "r1r7-area",
                OwnsGoal = () => ownsArea,
                Probe = null,
            });
            AIGoals.SetGoal(w, p, GoalKind.Maintenance, ObjectID.None, "", 1, "llm:r1r7#1");
            AIBody.PosValue = float3.zero;

            var reqA = new DestApproachProbe { X = 20, Y = 0, Prefix = "접근", TargetLabel = "A", TargetKey = "r1:A" };
            var reqB = new DestApproachProbe { X = -20, Y = 0, Prefix = "접근", TargetLabel = "B", TargetKey = "r1:B" };

            // R1: Pick normal destination row while A is active (Replan=false, ApproachNoCloser=false), switch to B before Apply ->
            //     Apply MUST drop A's pick and set _needCall = true!
            AIBrain.RequestDestApproach(w, p, "r1r7-area", in reqA, triggerRebuild: false);
            var normalDestPick = new AICandidate { kind = "dig", key = "dig:20,0", tile = new int2(20, 0), progress = true };
            AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Rule = "M-목적지", Replan = false }, new AIObservation { pos = float3.zero }, partial: false, replanPending: false, pick: normalDestPick);
            bool notExhaustedAtPick = !AIBrain.LastMoveApproachNoCloserForTest;
            AIBrain.RequestDestApproach(w, p, "r1r7-area", in reqB, triggerRebuild: false);
            AIBrain.NeedCallForTest = false;
            AIBrain.RunMoveScriptApplyForTest(w, p, 30f);
            bool r1Ok = notExhaustedAtPick
                && AIBody.Current == null && !AIBrain.HasPendingChoices
                && AIBrain.NeedCallForTest
                && AIBrain.DestApproachOn
                && AIBrain.ActiveDestApproachForTest()?.TargetKey == "r1:B";

            // R7: Owning area disappears (area == null) while B is active -> UpdateDestApproach turns off and logs reason=area-lost once with target=r1:B!
            logs.Clear();
            ownsArea = false;
            AIBrain.UpdateDestApproach(w, p, new AIObservation { pos = float3.zero });
            int areaLostLogs = 0;
            foreach (var l in logs)
                if (l.Contains("DEST-APPROACH off: reason=area-lost") && l.Contains("area=r1r7-area") && l.Contains("target=r1:B"))
                    areaLostLogs++;
            bool r7Ok = !AIBrain.DestApproachOn && areaLostLogs == 1;

            check(r1Ok && r7Ok,
                $"W5a-R1/R7 exec: normal dest mismatch drops A & requests repick (r1={r1Ok}); area-lost logs off once (r7={r7Ok}, logs={areaLostLogs})");
        }
        finally { AIPlayerSpikeMod.OnLog = null; }
    }

    private static void TestCraftHandbackDigReleaseAndFarmPartial(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };

        // 1a) Craft handback-route fallback (no StationId): releases Chebyshev radius 2 (including corners ±2,±2)
        //     while preserving radius 3 (±3), non-dig: keys, and Stale exclusions.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Place, ObjectID.Torch, "횃불", 1, "llm:hb#1", where: "tile:20,4");
        int rev = AIGoals.GoalRevision;
        var cs = AIBrain.EnsureCraftStateForTest(rev);
        var cp = CraftScriptParams.Default;

        void FailKey(CraftScriptState st, string key, float t)
        {
            var row = new CraftRow { Kind = "dig", Key = key, ExKey = key, Role = CraftRole.StationWalk };
            st.Decide(new[] { row }, new CraftFacts { Now = t, Step = GoalKind.Place, StepKey = "hb1", Hp = 100, MaxHp = 100 }, cp);
            st.NoteEnd(key, 1, "길 막힘", false, t + 1f, cp);
        }

        FailKey(cs, "dig:20,4", 10f);
        FailKey(cs, "dig:18,2", 11f);  // corner (-2,-2)
        FailKey(cs, "dig:22,6", 12f);  // corner (+2,+2)
        FailKey(cs, "dig:18,6", 13f);  // corner (-2,+2)
        FailKey(cs, "dig:22,2", 14f);  // corner (+2,-2)
        FailKey(cs, "dig:23,4", 15f);  // radius 3 (+3,0) -> must stay excluded
        FailKey(cs, "dig:20,1", 16f);  // radius 3 (0,-3) -> must stay excluded
        FailKey(cs, "place:20,4", 17f);
        cs.Leave("dig:20,5", 45f, "재확인 탈락", 18f); // DeferKind.Stale -> must stay excluded

        bool preExcluded = cs.Excluded("dig:20,4", 19f) && cs.Excluded("dig:18,2", 19f) && cs.Excluded("dig:22,6", 19f)
            && cs.Excluded("dig:18,6", 19f) && cs.Excluded("dig:22,2", 19f)
            && cs.Excluded("dig:23,4", 19f) && cs.Excluded("dig:20,1", 19f)
            && cs.Excluded("place:20,4", 19f) && cs.Excluded("dig:20,5", 19f);

        var obs = new AIObservation { pos = float3.zero };
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = -1, X = 20, Y = 4,
            Prefix = "놓기 자리 접근", TargetLabel = "자리 (20,4)", TargetKey = "place:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, obs);
        bool entered = AIBrain.DestApproachOn;

        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = 5, X = 20, Y = 4,
            Prefix = "놓기 자리 접근", TargetLabel = "자리 (20,4)", TargetKey = "place:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, obs);
        AIBrain.CraftProbeHookForTest = null;

        bool craftHandbackFallbackOk = preExcluded && entered && !AIBrain.DestApproachOn
            && !cs.Excluded("dig:20,4", 19f) && !cs.Excluded("dig:18,2", 19f) && !cs.Excluded("dig:22,6", 19f)
            && !cs.Excluded("dig:18,6", 19f) && !cs.Excluded("dig:22,2", 19f)
            && cs.Excluded("dig:23,4", 19f) && cs.Excluded("dig:20,1", 19f)
            && cs.Excluded("place:20,4", 19f) && cs.Excluded("dig:20,5", 19f);

        // 1b) Large-station CraftDestApproachOnHandback uses AICraft.StandTilesFor when StationId parses to an ObjectID,
        //     releasing stands at distance >= 3 while preserving non-stand dig:, non-dig:, and Stale exclusions.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Craft, ObjectID.Torch, "횃불", 1, "llm:hb#2", where: "station:CopperWorkbench@20,4");
        int rev2 = AIGoals.GoalRevision;
        var cs2 = AIBrain.EnsureCraftStateForTest(rev2);
        FailKey(cs2, "dig:23,4", 10f);  // large-station stand at dist 3
        FailKey(cs2, "dig:20,7", 11f);  // large-station stand at dist 3
        FailKey(cs2, "dig:24,4", 12f);  // outside stands -> kept
        FailKey(cs2, "place:20,4", 13f);
        cs2.Leave("dig:23,5", 45f, "재확인 탈락", 14f); // Stale -> kept

        AICraft.StandTilesForHook = _ => new List<int2> { new int2(23, 4), new int2(20, 7) };
        try
        {
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
            {
                Eligible = true, DirectNamed = true, RouteSteps = -1, X = 20, Y = 4,
                Prefix = "제작대 접근", TargetLabel = "제작대 (20,4)", TargetKey = "station:CopperWorkbench@20,4",
                StationId = ObjectID.CopperWorkbench.ToString(),
            };
            AIBrain.UpdateDestApproach(w, p, obs);
            AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
            {
                Eligible = true, DirectNamed = true, RouteSteps = 5, X = 20, Y = 4,
                Prefix = "제작대 접근", TargetLabel = "제작대 (20,4)", TargetKey = "station:CopperWorkbench@20,4",
                StationId = ObjectID.CopperWorkbench.ToString(),
            };
            AIBrain.UpdateDestApproach(w, p, obs);
            AIBrain.CraftProbeHookForTest = null;
        }
        finally { AICraft.StandTilesForHook = null; }

        bool largeStationHandbackOk = !AIBrain.DestApproachOn
            && !cs2.Excluded("dig:23,4", 15f) && !cs2.Excluded("dig:20,7", 15f)
            && cs2.Excluded("dig:24,4", 15f) && cs2.Excluded("place:20,4", 15f) && cs2.Excluded("dig:23,5", 15f);
        bool craftHandbackOk = craftHandbackFallbackOk && largeStationHandbackOk;

        // 2) Farm probe rejects unusable partial plans (ShutLeg / noCloser / !FrontAtEdge / nearFront) and skips WayPlanSays.Found on valid edge partial handback.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.None, "", 1, "llm:farmhb#1");
        AIBody.PosValue = float3.zero;
        var farmTile = new int2(30, 0);
        AIFarm.CollectGoStandsHook = (_, __) => new List<int2> { new int2(29, 0) };
        try
        {
            var req = new DestApproachProbe
            {
                Eligible = true, RouteSteps = -1, X = farmTile.x, Y = farmTile.y,
                Prefix = "농사 자리 접근", TargetLabel = "농사 (30,0)", TargetKey = "farm:tile@30,0",
            };
            AIBrain.RequestDestApproach(w, p, "farm", in req, triggerRebuild: false);
            AIWayLayer.Memory.NotePlanNone(farmTile, "벽 막힘", "farm:go:30,0", true);

            // Unusable partial (noCloser) stays active (RouteSteps = -1).
            AIApproach.FirstCachedHook = _ =>
            {
                var tp = new TunnelPlan { partial = true, noCloser = true, FrontAtEdge = true };
                tp.path.Add(new int2(29, 0));
                return tp;
            };
            var badProbe = AIBrain.RunFarmDestApproachProbeForTest(w, p, obs, "farm:tile@30,0");
            AIBrain.UpdateDestApproach(w, p, obs);
            bool badStaysOn = badProbe.RouteSteps == -1 && AIBrain.DestApproachOn;

            // Valid edge partial hands back with RoutePartial=true and does NOT clear PlanNone via WayPlanSays.Found.
            AIApproach.FirstCachedHook = _ =>
            {
                var tp = new TunnelPlan { partial = true, FrontAtEdge = true };
                tp.path.Add(new int2(29, 0));
                return tp;
            };
            var edgeProbe = AIBrain.RunFarmDestApproachProbeForTest(w, p, obs, "farm:tile@30,0");
            AIBrain.UpdateDestApproach(w, p, obs);
            bool edgeHandbackKeepsPlanNone = edgeProbe.RouteSteps == 1 && edgeProbe.RoutePartial
                && !AIBrain.DestApproachOn
                && AIWayLayer.Memory.Of().PlanNoneFact(AIWayLayer.Memory.NowFor((0, 0), 0, UnityEngine.Time.realtimeSinceStartup), farmTile.x, farmTile.y, false) != null;

            check(craftHandbackOk && badStaysOn && edgeHandbackKeepsPlanNone,
                $"W5a-approach-route exec: craft handback releases nearby dig FailRest only ({craftHandbackOk}); farm rejects bad partial ({badStaysOn}) and edge partial skips WayPlanSays.Found ({edgeHandbackKeepsPlanNone})");
        }
        finally
        {
            AIFarm.CollectGoStandsHook = null;
            AIApproach.FirstCachedHook = null;
        }
    }

    private static void TestMidBuildWorkSkillFailAndIntegratedHandoff(Action<bool, string> check)
    {
        var w = Harness.World;
        var p = new Entity { Index = 1 };
        var obs = new AIObservation { pos = float3.zero, health = 100, maxHealth = 100 };

        IEnumerable<int> LongSteps(AIBrain.Preparation _)
        {
            yield return 1;
            yield return 1;
        }

        // 1a) Continuous integrated flow (enter): Store InventorySkill fails mid-build on unseen terrain -> StepPreparation cancels once
        //     -> rebuild sees job.Running==null (no loop) -> UpdateDestApproach enters approach and consumes unseen-handoff enter.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:flow#enter", where: "chest:20,4");
        int revEnter = AIGoals.GoalRevision;
        var csEnter = AIBrain.EnsureCraftStateForTest(revEnter);
        var tileA = new int2(20, 4);
        const string keyA = "inventory:errand_store:20,4:2:0:1:5";
        csEnter.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
            new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "fe1", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
        var invSkill = new InventorySkill(new AIInventoryMove { mode = "errand_store", key = keyA }) { Status = SkillStatus.Running };
        AIBody.Current = invSkill;
        var jobEnter = AIBrain.StartPreparationForTest(w, p, 100f, (j, _) => LongSteps(j));

        invSkill.Status = SkillStatus.Failed;
        csEnter.NoteEnd(keyA, 1, "상자 길 없음", false, 101f, CraftScriptParams.Default);
        AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
        AIBrain.NeedCallForTest = false;
        AIBrain.RetryAtForTest = 999f;
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 102f);
        bool enterCanceledOnce = !AIBrain.HasActivePreparationForTest && jobEnter.Disposed
            && AIBrain.NeedCallForTest && Math.Abs(AIBrain.RetryAtForTest - 102f) < 0.001f;

        var jobEnterNext = AIBrain.StartPreparationForTest(w, p, 102f, (j, _) => LongSteps(j));
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 102.5f);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = -1, X = tileA.x, Y = tileA.y,
            Prefix = "지목 상자 접근", TargetLabel = "지목 상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, obs);
        AIBrain.CraftProbeHookForTest = null;
        bool enterFlowOk = enterCanceledOnce && jobEnterNext.Running == null && !jobEnterNext.Disposed
            && AIBrain.DestApproachOn && !AIBase.ErrandFailedFor(AIGoals.Goal) && !csEnter.Excluded(keyA, 103f);

        // 1b) Continuous integrated flow (ready): Store InventorySkill fails mid-build on unseen terrain, route is already ready on rebuild
        //     -> StepPreparation cancels once -> UpdateDestApproach consumes unseen-handoff ready and pins chest.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:flow#ready", where: "chest:20,4");
        int revReady = AIGoals.GoalRevision;
        var csReady = AIBrain.EnsureCraftStateForTest(revReady);
        csReady.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
            new CraftFacts { Now = 10f, Step = GoalKind.Store, StepKey = "fr1", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
        var invReady = new InventorySkill(new AIInventoryMove { mode = "errand_store", key = keyA }) { Status = SkillStatus.Running };
        AIBody.Current = invReady;
        var jobReady = AIBrain.StartPreparationForTest(w, p, 105f, (j, _) => LongSteps(j));
        invReady.Status = SkillStatus.Failed;
        csReady.NoteEnd(keyA, 1, "상자 길 없음", false, 106f, CraftScriptParams.Default);
        AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
        AIBrain.NeedCallForTest = false;
        AIBrain.RetryAtForTest = 999f;
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 107f);
        var jobReadyNext = AIBrain.StartPreparationForTest(w, p, 107f, (j, _) => LongSteps(j));
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 107.5f);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = 5, X = tileA.x, Y = tileA.y,
            Prefix = "지목 상자 접근", TargetLabel = "지목 상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, obs);
        AIBrain.CraftProbeHookForTest = null;
        bool hasPin = AIBrain.PeekDestApproachChestPin(revReady, out int2 pinTile);
        bool readyFlowOk = jobReady.Disposed && jobReadyNext.Running == null && !jobReadyNext.Disposed
            && !AIBrain.DestApproachOn && !AIBase.ErrandFailedFor(AIGoals.Goal) && !csReady.Excluded(keyA, 108f)
            && hasPin && pinTile.x == tileA.x && pinTile.y == tileA.y;

        // 2) Contrast unseen=0 (unseen=false): errand fail is NOT consumed by unseen-handoff or allowed for approach.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:flow#seen", where: "chest:20,4");
        var invSeen = new InventorySkill(new AIInventoryMove { mode = "errand_store", key = keyA }) { Status = SkillStatus.Running };
        AIBody.Current = invSeen;
        var jobSeen = AIBrain.StartPreparationForTest(w, p, 110f, (j, _) => LongSteps(j));
        invSeen.Status = SkillStatus.Failed;
        AIBase.ErrandEnded(tileA, "관측된 벽 막힘", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: false);
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 111f);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = true, RouteSteps = 4, X = tileA.x, Y = tileA.y,
            Prefix = "지목 상자 접근", TargetLabel = "지목 상자 (20,4)", TargetKey = "chest:20,4",
        };
        AIBrain.UpdateDestApproach(w, p, obs);
        AIBrain.CraftProbeHookForTest = null;
        bool unseenZeroContrastOk = jobSeen.Disposed && !AIBrain.AllowChestForApproachForTest(tileA) && AIBase.ErrandFailedFor(AIGoals.Goal);

        // 3) Maintenance and Farm work skills (MaintenanceStationSkill, FarmSkill, GroundFixSkill, TakeSkill):
        //    Failed mid-build cancels once (no loop on rebuild); Done completion keeps preparation.
        bool CheckWorkSkillCancel(GoalKind kind, AISkill skill, float t0)
        {
            Harness.Reset();
            AIGoals.SetGoal(w, p, kind, ObjectID.None, "", 1, $"llm:ws#{kind}#{t0}");
            skill.Status = SkillStatus.Running;
            AIBody.Current = skill;
            var job1 = AIBrain.StartPreparationForTest(w, p, t0, (j, _) => LongSteps(j));
            skill.Status = SkillStatus.Failed;
            AIBrain.NeedCallForTest = false;
            AIBrain.RetryAtForTest = 999f;
            UnityEngine.Time.frameCount++;
            AIBrain.RunStepPreparationForTest(w, p, t0 + 1f);
            bool canceled = !AIBrain.HasActivePreparationForTest && job1.Disposed
                && AIBrain.NeedCallForTest && Math.Abs(AIBrain.RetryAtForTest - (t0 + 1f)) < 0.001f;
            var job2 = AIBrain.StartPreparationForTest(w, p, t0 + 1f, (j, _) => LongSteps(j));
            UnityEngine.Time.frameCount++;
            AIBrain.RunStepPreparationForTest(w, p, t0 + 1.5f);
            return canceled && job2.Running == null && !job2.Disposed;
        }

        bool maintCancelOk = CheckWorkSkillCancel(GoalKind.Maintenance, new MaintenanceStationSkill("maintain:repair:s1"), 120f);
        bool farmCancelOk = CheckWorkSkillCancel(GoalKind.Farm, new FarmSkill("farm:hoe:1,1"), 130f)
            && CheckWorkSkillCancel(GoalKind.Farm, new GroundFixSkill("groundfix:1,1"), 140f)
            && CheckWorkSkillCancel(GoalKind.Farm, new TakeSkill("take:1,1"), 150f);

        // Done completion (craft + farm) and non-work skill (WaitSkill) failure keep preparation alive.
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:prepfail#done");
        var doneInv = new InventorySkill(new AIInventoryMove { mode = "errand_store", key = keyA }) { Status = SkillStatus.Running };
        AIBody.Current = doneInv;
        var jobDoneInv = AIBrain.StartPreparationForTest(w, p, 160f, (j, _) => LongSteps(j));
        doneInv.Status = SkillStatus.Done;
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 161f);
        bool doneInvKept = AIBrain.HasActivePreparationForTest && !jobDoneInv.Disposed;

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Farm, ObjectID.None, "", 1, "llm:prepfail#farmdone");
        var doneFarm = new FarmSkill("farm:hoe:2,2") { Status = SkillStatus.Running };
        AIBody.Current = doneFarm;
        var jobDoneFarm = AIBrain.StartPreparationForTest(w, p, 165f, (j, _) => LongSteps(j));
        doneFarm.Status = SkillStatus.Done;
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 166f);
        bool doneFarmKept = AIBrain.HasActivePreparationForTest && !jobDoneFarm.Disposed;

        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:prepfail#wait");
        var waitSkill = new WaitSkill { Key = "idle:wait", Status = SkillStatus.Running };
        AIBody.Current = waitSkill;
        var jobWait = AIBrain.StartPreparationForTest(w, p, 170f, (j, _) => LongSteps(j));
        waitSkill.Status = SkillStatus.Failed;
        UnityEngine.Time.frameCount++;
        AIBrain.RunStepPreparationForTest(w, p, 171f);
        bool nonWorkKeptOk = AIBrain.HasActivePreparationForTest && !jobWait.Disposed;

        // 4) Non-named Store ReleaseUnseenErrandFailForAlternative uses bounded RecordUnseenHandback cap:
        //    clears up to MaxNoProgressReentries times then exhausts chest:20,4 and stops clearing (prevents ping-pong).
        Harness.Reset();
        AIGoals.SetGoal(w, p, GoalKind.Store, ObjectID.Wood, "나무", 5, "llm:altcap#1");
        int revAlt = AIGoals.GoalRevision;
        var csAlt = AIBrain.EnsureCraftStateForTest(revAlt);
        AIBrain.CraftProbeHookForTest = (_, __, ___, ____) => new DestApproachProbe
        {
            Eligible = true, DirectNamed = false, HasAlternative = true, RouteSteps = -1, X = tileA.x, Y = tileA.y,
            Prefix = "상자 접근", TargetLabel = "상자 (20,4)", TargetKey = "chest:20,4",
        };
        int clearedCount = 0;
        for (int attempt = 0; attempt < AIDestApproachRules.MaxNoProgressReentries + 1; attempt++)
        {
            csAlt.Decide(new[] { new CraftRow { Kind = "inventory", Key = keyA, ExKey = keyA, Role = CraftRole.Chest } },
                new CraftFacts { Now = 180f + attempt * 2f, Step = GoalKind.Store, StepKey = "ac", Hp = 100, MaxHp = 100 }, CraftScriptParams.Default);
            csAlt.NoteEnd(keyA, 1, "상자 길 없음", false, 181f + attempt * 2f, CraftScriptParams.Default);
            AIBase.ErrandEnded(tileA, "상자 길 없음", AIGoals.Goal, failed: true, kind: ErrandFailKind.WalkBlocked, errandKey: keyA, unseen: true);
            AIBrain.UpdateDestApproach(w, p, obs);
            if (!AIBase.ErrandFailedFor(AIGoals.Goal)) clearedCount++;
        }
        AIBrain.CraftProbeHookForTest = null;
        bool altBoundedCapOk = clearedCount == AIDestApproachRules.MaxNoProgressReentries
            && AIBrain.IsDestApproachExhausted("chest:20,4")
            && AIBase.ErrandFailedFor(AIGoals.Goal);

        check(enterFlowOk && readyFlowOk && unseenZeroContrastOk && maintCancelOk && farmCancelOk && doneInvKept && doneFarmKept && nonWorkKeptOk && altBoundedCapOk,
            $"W5a-prep-race exec: enterFlow={enterFlowOk} readyFlow={readyFlowOk} unseen0={unseenZeroContrastOk} maintCancel={maintCancelOk} farmCancel={farmCancelOk} doneKept={doneInvKept && doneFarmKept} nonWorkKept={nonWorkKeptOk} altCap={altBoundedCapOk}");
    }
}
