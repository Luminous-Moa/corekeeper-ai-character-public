using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

// Offline execution verification for automatic full-bag sort (§4.8 / §5.2 A1, A2, A4, A5, A6).
static class AutoBagTidyTests
{
    private static void FinishCurrentSkill(float now, SkillStatus status = SkillStatus.Done, string reason = "완료")
    {
        var cur = AIBody.Current;
        if (cur == null) return;
        cur.Status = status;
        cur.Reason = reason;
        AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, now);
    }

    private static List<AICandidate> GatherTargetCands(int x = 3, int y = 0)
        => new List<AICandidate>
        {
            new AICandidate { kind = "mine", key = $"mine:{x},{y}", tile = new int2(x, y), progress = true, itemId = ObjectID.CopperOre },
        };

    private static List<AICandidate> GatherWaitOnlyCands()
        => new List<AICandidate>
        {
            new AICandidate { kind = "wait", key = "wait" },
        };

    private static void PickGather(List<AICandidate> cands, float now, AIObservation obs = null)
    {
        var prep = new AIBrain.Preparation { Candidates = cands, Observation = obs ?? new AIObservation { health = 100, maxHealth = 100, hunger = 100 } };
        AIBrain.RunCompletePrepForTest(Harness.World, Harness.Player, now, prep);
    }

    public static void Run(Action<bool, string> check)
    {
        RunA1(check);
        RunA2(check);
        RunA4(check);
        RunA5PreconditionAndReobserve(check);
        RunA5PickThenLastSlotFilled(check);
        RunA5TravelStandsForExit(check);
        RunA6(check);
    }

    // A1: 1->0->0->0->1->0, goal change / keep / time / unknown observation / multi-member independence / first-obs full.
    private static void RunA1(Action<bool, string> check)
    {
        Harness.Reset();
        var member1 = AIAgent.Cur;
        member1.Id = "m1";
        var member2 = new AIAgent { Id = "m2" };
        var bagState = new Dictionary<string, bool?>(StringComparer.Ordinal) { ["m1"] = false, ["m2"] = false };
        AIInventory.CarriedBagFullHook = (w, p) => bagState.TryGetValue(AIAgent.Cur.Id, out var v) ? v : false;

        int Starts(string id) => BagTidySkill.AutoStartsByMember.TryGetValue(id, out int n) ? n : 0;

        // 1 empty slot -> 0 starts
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a1#1");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        check(Starts("m1") == 0 && !AIBrain.AutoTidyTriedForTest, "A1-1: empty slot -> 0 auto starts");

        // 0 empty slots -> 1st start
        bagState["m1"] = true;
        bool active1 = AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        check(active1 && Starts("m1") == 1 && AIBody.Current is BagTidySkill bt1 && bt1.IsAuto
            && bt1.Name == "자동 가방 정렬" && !bt1.Key.StartsWith(MoveRunState.TidyKeyHead, StringComparison.Ordinal)
            && AIBrain.AutoTidyTriedForTest && AIBrain.BagTidyRunningForTest,
            "A1-2: first full bag starts auto BagTidySkill once with non-grave name/key and sets both flags");
        FinishCurrentSkill(3f);
        check(!AIBrain.BagTidyRunningForTest && AIBrain.AutoTidyTriedForTest, "A1-3: finish clears running only and keeps tried");

        // Still 0 empty slots across goal change, keep/time elapsed, and unknown observation -> still 1
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 5, "llm:a1#2");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(10f);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(300f);
        bagState["m1"] = null;   // unknown read must neither start nor clear tried
        AIBrain.RunAutoTidyAndStepBoundaryForTest(301f);
        bool triedAfterUnknown = AIBrain.AutoTidyTriedForTest;
        bagState["m1"] = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(302f);
        check(Starts("m1") == 1 && triedAfterUnknown && AIBrain.AutoTidyTriedForTest,
            "A1-4: still full over goal change, 300s, and unknown read stays at 1 start and preserves tried");

        // Member 2 independently gets 1 start while member 1 is already tried
        AIAgent.Cur = member2;
        bagState["m2"] = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(303f);
        check(Starts("m2") == 1 && Starts("m1") == 1, "A1-5: second member independently starts auto tidy once");
        FinishCurrentSkill(304f);

        // Back to member 1: 1 empty slot clears tried -> then 0 empty slots triggers 2nd start
        AIAgent.Cur = member1;
        bagState["m1"] = false;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(305f);
        bool clearedOnEmpty = !AIBrain.AutoTidyTriedForTest;
        bagState["m1"] = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(306f);
        FinishCurrentSkill(307f);
        check(clearedOnEmpty && Starts("m1") == 2, "A1-6: empty slot resets tried and next full triggers 2nd auto start (0->1->1->1->1->2)");

        // First valid observation already full -> 1 start; unknown from start -> 0 starts
        Harness.Reset();
        bool? initState = null;
        AIInventory.CarriedBagFullHook = (w, p) => initState;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        int startsAfterUnknown = BagTidySkill.AutoStarts;
        initState = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        FinishCurrentSkill(3f);
        check(startsAfterUnknown == 0 && BagTidySkill.AutoStarts == 1,
            "A1-7: unknown from start gives 0 starts; first valid full observation gives 1 start");
    }

    // A2: combat / self-defence / hazard / blast wait / detonate lock / other skill / safety retreat / takeover / /ai stop HostStopRev.
    private static void RunA2(Action<bool, string> check)
    {
        Harness.Reset();
        bool? full = true;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 5, "llm:a2#1");

        // Running skill blocks start without cancelling it
        var work = new ProbeSkill("mine:1,1");
        AIBody.StartSkill(Harness.World, Harness.Player, work, 1f);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        bool blockedBySkill = BagTidySkill.AutoStarts == 0 && AIBody.Current == work && AIBody.Stops == 0 && !AIBrain.AutoTidyTriedForTest;
        FinishCurrentSkill(3f);

        // Combat, self-defence, emergency, blastWait, detonate lock, test hold all block without spending tried
        AICombatChoices.On = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(4f); AICombatChoices.On = false;
        AIBrain.SetInCombatForTest(true); AIBrain.RunAutoTidyAndStepBoundaryForTest(5f); AIBrain.SetInCombatForTest(false);
        AIBrain._sd = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(6f); AIBrain._sd = false;
        AIBrain.RetainedNeedEmergency = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(7f); AIBrain.RetainedNeedEmergency = false;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(8f, blastWait: true);
        AIDetonate.Waiting = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(9f); AIDetonate.Waiting = false;
        AIDetonate.Locked = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(10f); AIDetonate.Locked = false;
        AITestControl.Held = true; AIBrain.RunAutoTidyAndStepBoundaryForTest(11f); AITestControl.Held = false;
        bool blockedByHazards = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest;

        // If bag frees before becoming safe, no start once safe
        full = false;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(12f);
        bool freedBeforeSafe = BagTidySkill.AutoStarts == 0;

        // Safety retreat pick applies first before auto-tidy
        full = true;
        var retreatCands = new List<AICandidate>
        {
            new AICandidate { kind = "retreat", key = "retreat:0,0", tile = new int2(0, 0) },
            new AICandidate { kind = "mine", key = "mine:2,2", tile = new int2(2, 2), progress = true },
        };
        var dangerObs = new AIObservation { health = 20, maxHealth = 100, hunger = 100 };
        dangerObs.enemies.Add(new SeenEnemy { entity = new Entity { Index = 99 }, id = ObjectID.CopperOre, dist = 3f });
        PickGather(retreatCands, 13f, dangerObs);
        bool safetyQueued = AIBrain.GatherRuleForTest != null && AIBrain.GatherRuleForTest.StartsWith("R1", StringComparison.Ordinal);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(14f);
        bool retreatAppliedFirst = safetyQueued && BagTidySkill.AutoStarts == 0 && AIBody.Current != null && AIBody.Current.Key == "retreat:0,0";
        FinishCurrentSkill(15f);

        // Pre-tidy pending choice is dropped, and immediate-finish auto-tidy still skips StepScriptApply on the start tick
        AIBrain.SeedPending();
        BagTidySkill.FinishImmediatelyInStart = true;
        PickGather(GatherTargetCands(4, 0), 16f);
        bool hadPendingBefore = AIBrain.HasPendingChoices;
        int startCallsBefore = AIBody.StartSkillCalls;
        bool activeStartTick = AIBrain.RunAutoTidyAndStepBoundaryForTest(17f);
        bool droppedAndSkipped = hadPendingBefore && activeStartTick && BagTidySkill.AutoStarts == 1
            && !AIBrain.HasPendingChoices && AIBody.Current == null && AIBody.StartSkillCalls == startCallsBefore + 1;
        BagTidySkill.FinishImmediatelyInStart = false;

        check(blockedBySkill && blockedByHazards && freedBeforeSafe && retreatAppliedFirst && droppedAndSkipped,
            $"A2-1: risk/busy defer, safety retreat first, drop pending & skip apply on start tick (skill={blockedBySkill} haz={blockedByHazards} freed={freedBeforeSafe} ret={retreatAppliedFirst} drop={droppedAndSkipped})");

        // Takeover mid-auto-tidy cleans up running flag and does not re-start under same fullness
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a2#2");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        bool runningAuto = AIBody.Current is BagTidySkill && AIBrain.BagTidyRunningForTest && AIBrain.AutoTidyTriedForTest;
        AIBody.Stop(Harness.World, Harness.Player, 2f, "전투 인수");
        bool afterCut = AIBody.Current == null && !AIBrain.BagTidyRunningForTest && AIBrain.AutoTidyTriedForTest;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(3f);
        check(runningAuto && afterCut && BagTidySkill.AutoStarts == 1,
            "A2-2: takeover cancels auto-tidy, clears running, keeps tried, 0 extra starts under same fullness");

        // /ai stop HostStopRev blocks start and preserves untried across ticks until a new goal revision
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 5, "llm:a2#3");
        AIBrain.ClearGoal(new GoalEnd("/ai stop", "cancelled") { By = EndBy.Host });
        AIBrain.SalvTakeHostStop();
        for (int t = 1; t <= 5; t++) AIBrain.RunAutoTidyAndStepBoundaryForTest(t);
        bool heldAfterStop = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a2#4");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(6f);
        FinishCurrentSkill(7f);
        check(heldAfterStop && BagTidySkill.AutoStarts == 1,
            "A2-3: /ai stop HostStopRev blocks auto-tidy without spending tried; new goal revision allows 1 start");
    }

    // A4: temporary empty during restore, grave overlap, first-try post-recovery hold & repeated CheckDone, timeout.
    private static void RunA4(Action<bool, string> check)
    {
        // Temporary empty slot while running must NOT reset tried or trigger a second start
        Harness.Reset();
        bool? full = true;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a4#1");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        full = false;   // hotbar temporarily emptied mid-sort
        AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        bool keptDuringTempEmpty = AIBrain.BagTidyRunningForTest && AIBrain.AutoTidyTriedForTest && BagTidySkill.AutoStarts == 1;
        full = true;    // refilled by restore
        FinishCurrentSkill(3f);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(4f);
        check(keptDuringTempEmpty && BagTidySkill.AutoStarts == 1 && AIBrain.AutoTidyTriedForTest,
            "A4-1: temporary empty hotbar during sort/restore never resets tried or re-triggers auto-tidy");

        // Grave goal with full bag: auto-tidy defers; grave BagTidySkill starting while full consumes auto-tidy tried
        Harness.Reset();
        full = true;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Grave, ObjectID.None, "", 0, "llm:a4#2");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        bool deferredUnderGrave = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest;
        AIBody.StartSkill(Harness.World, Harness.Player, new BagTidySkill(AIGoals.GoalRevision), 2f);
        FinishCurrentSkill(3f);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a4#3");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(4f);
        check(deferredUnderGrave && BagTidySkill.GraveStarts == 1 && BagTidySkill.AutoStarts == 0 && AIBrain.AutoTidyTriedForTest,
            "A4-2: grave tidy started while full prevents extra auto-tidy for same fullness");

        // Grave tidy started with an empty slot preserves the next full-bag auto-tidy opportunity
        Harness.Reset();
        full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Grave, ObjectID.None, "", 0, "llm:a4#4");
        AIBody.StartSkill(Harness.World, Harness.Player, new BagTidySkill(AIGoals.GoalRevision), 1f);
        FinishCurrentSkill(2f);
        bool notTriedAfterNonFullGrave = !AIBrain.AutoTidyTriedForTest;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a4#5");
        full = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(3f);
        FinishCurrentSkill(4f);
        check(notTriedAfterNonFullGrave && BagTidySkill.GraveStarts == 1 && BagTidySkill.AutoStarts == 1,
            "A4-3: grave tidy with empty slot preserves next full-bag auto-tidy opportunity");

        // Auto-tidy ran first; then new grave goal still allows grave's own tidy
        Harness.Reset();
        full = true;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:a4#6");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        FinishCurrentSkill(2f);
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Grave, ObjectID.None, "", 0, "llm:a4#7");
        AIGoalFeatures.Done = true;
        UnityEngine.Time.realtimeSinceStartup = 3f;
        bool holdsAfterAuto = !AIGoals.CheckDone(Harness.World, Harness.Player, 3f) && AIBrain.MoveTidyOwedForTest;
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Tidy = true, Rule = "M-무덤뒤정리" }, new AIObservation(), false, false);
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 4f);
        check(holdsAfterAuto && BagTidySkill.AutoStarts == 1 && BagTidySkill.GraveStarts == 1,
            "A4-4: prior auto-tidy does not block subsequent grave goal's own BagTidySkill");

        // A4 first-try post-recovery: repeated CheckDone within 20s keeps GoalDone false, never sets TidyDoneRev or stops early
        Harness.Reset();
        full = true;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Grave, ObjectID.None, "", 0, "llm:a4#8");
        int graveRev = AIGoals.GoalRevision;
        AIGoalFeatures.Done = true;
        UnityEngine.Time.realtimeSinceStartup = 1f;
        bool held0 = !AIGoals.CheckDone(Harness.World, Harness.Player, 1f) && AIBrain.MoveTidyRevForTest == graveRev && AIBrain.MoveTidyDoneRevForTest != graveRev;
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Tidy = true, Rule = "M-무덤뒤정리" }, new AIObservation(), false, false);
        bool autoActiveDuringGraveStart = AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        bool graveStarted = !autoActiveDuringGraveStart && BagTidySkill.GraveStarts == 1 && BagTidySkill.AutoStarts == 0
            && AIBody.Current is BagTidySkill gbt && !gbt.IsAuto && AIBrain.BagTidyRunningForTest && AIBrain.AutoTidyTriedForTest;
        bool heldAcrossChecks = true;
        foreach (float t in new[] { 4f, 8f, 12f, 16f })
        {
            UnityEngine.Time.realtimeSinceStartup = t;
            bool done = AIGoals.CheckDone(Harness.World, Harness.Player, t);
            if (done || AIBrain.MoveTidyDoneRevForTest == graveRev || AIBody.Stops != 0 || BagTidySkill.AutoStarts != 0) heldAcrossChecks = false;
        }
        FinishCurrentSkill(17f);
        UnityEngine.Time.realtimeSinceStartup = 18f;
        bool doneAfterGraveTidy = AIGoals.CheckDone(Harness.World, Harness.Player, 18f);
        check(held0 && graveStarted && heldAcrossChecks && doneAfterGraveTidy
            && AIGoals.Goal.kind == GoalKind.None && AIPlanner.EndReports == 1
            && BagTidySkill.GraveStarts == 1 && BagTidySkill.AutoStarts == 0 && AIBody.Stops == 0,
            $"A4-5: post-recovery first-try grave tidy holds across repeated CheckDone and completes once (h0={held0} gs={graveStarted} hc={heldAcrossChecks} done={doneAfterGraveTidy})");

        // Grave hold timeout (>20s after cancelled tidy) finishes cleanly by existing grave rule
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Grave, ObjectID.None, "", 0, "llm:a4#9");
        AIGoalFeatures.Done = true;
        UnityEngine.Time.realtimeSinceStartup = 1f;
        AIGoals.CheckDone(Harness.World, Harness.Player, 1f);
        AIBrain.PrepareMoveApplyForTest(new MoveRunPick { Tidy = true, Rule = "M-무덤뒤정리" }, new AIObservation(), false, false);
        AIBrain.RunMoveApplyForTest(Harness.World, Harness.Player, 2f);
        AIBody.Stop(Harness.World, Harness.Player, 3f, "전투로 끊김");   // cancelled: TidyDoneRev not set
        UnityEngine.Time.realtimeSinceStartup = 10f;
        bool stillHeldAt10 = !AIGoals.CheckDone(Harness.World, Harness.Player, 10f);
        UnityEngine.Time.realtimeSinceStartup = 22f;
        bool doneAtTimeout = AIGoals.CheckDone(Harness.World, Harness.Player, 22f);
        check(stillHeldAt10 && doneAtTimeout && AIGoals.Goal.kind == GoalKind.None,
            "A4-6: cancelled post-recovery tidy stays owed until 20s GraveTidyHoldSeconds then ends normally");
    }

    // A5: R5 precondition & control, re-observation after sort, RootPull/pouch/More/Hand comparisons.
    private static void RunA5PreconditionAndReobserve(Action<bool, string> check)
    {
        // (1) Untried full bag vs tried control group on identical JD5T94-style inputs
        bool RunR5Case(bool preTried, out bool sawBagFull, out bool sawMore, out string rule, out bool pickReplan,
            out float lastReplanAt, out int stateReplans, out int plannerReplans, out bool globalPending)
        {
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIBody.BagHasRoomForHook = (w, p, item) => false;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5#1");
            if (preTried)
            {
                AIBrain.NoteBagTidyStart(Harness.World, Harness.Player);
                AIBrain.NoteBagTidyEnd();
            }
            // Another skill running while split preparation finishes
            AIBody.StartSkill(Harness.World, Harness.Player, new ProbeSkill("mine:5,5"), 190f);
            bool bf = false, more = true;
            AIBrain.GatherMoreAfterHook = (st, d, f) => { bf = f.BagFull; more = f.More; };
            PickGather(GatherTargetCands(5, 5), 200f);
            sawBagFull = bf; sawMore = more;
            rule = AIBrain.GatherRuleForTest;
            pickReplan = AIBrain.GatherDecisionForTest != null && AIBrain.GatherDecisionForTest.Replan;
            lastReplanAt = AIBrain.GatherStateForTest.LastReplanAt;
            stateReplans = AIBrain.GatherStateForTest.Replans;
            globalPending = AIPlanner.ReplanPending;
            AIBrain.ApplyPicksForTest(201f);
            plannerReplans = AIPlanner.Replans;
            return true;
        }

        RunR5Case(false, out bool uBf, out bool uMore, out string uRule, out bool uRep, out float uAt, out int uStRep, out int uPlanRep, out bool uGlob);
        RunR5Case(true, out bool cBf, out bool cMore, out string cRule, out bool cRep, out float cAt, out int cStRep, out int cPlanRep, out bool cGlob);
        check(uBf && !uMore && uRule == "R5-가방가득" && cBf && !cMore && cRule == "R5-가방가득",
            $"A5-1 pre-assertion: both groups hit real f.BagFull && !f.More && Rule=='R5-가방가득' (u={uBf}/{uMore}/{uRule}, c={cBf}/{cMore}/{cRule})");
        check(!uRep && uAt < -900f && uStRep == 0 && uPlanRep == 0 && !uGlob
            && cRep && cAt == 200f && cStRep == 1 && cPlanRep == 1 && AIBrain.GatherUpperCallsForTest == 1,
            $"A5-2: untried defers R5 (0 replan, clock/count untouched, global ReplanPending=false) vs control sends 1 replan (uRep={uRep} uPlan={uPlanRep} cRep={cRep} cPlan={cPlanRep})");

        // (2) After auto-tidy: room opens -> resumes mining (0 replans); still blocked -> 1st permitted R5 fires once
        Harness.Reset();
        bool? full = true;
        bool hasRoom = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIBody.BagHasRoomForHook = (w, p, item) => hasRoom;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5#2");
        AIBrain.RunAutoTidyAndStepBoundaryForTest(10f);
        full = false; hasRoom = true;   // sort freed space
        FinishCurrentSkill(11f);
        AIBrain.ObserveBagFullForTest();
        PickGather(GatherTargetCands(3, 0), 12f);
        AIBrain.ApplyPicksForTest(13f);
        bool resumedMining = AIBrain.GatherRuleForTest == "R6a-보이는대상" && AIPlanner.Replans == 0 && AIBody.Current != null && AIBody.Current.Key == "mine:3,0";

        // Now fills again, sort leaves no room -> next R5 sends 1 replan, real keep settles report (ReplanPending==false), immediate repeat blocked by 120s gap
        FinishCurrentSkill(14f);
        full = true; hasRoom = false;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(200f);
        FinishCurrentSkill(201f);   // still full, tried remains true
        AIPlanner.Auto = true;
        int repIdBefore = AIPlanner.Cur._reportId;
        ReportSendGuardTests.QueueJson($"{{\"answer\":{{\"decision\":\"keep\",\"for\":{{\"report\":{repIdBefore + 1},\"goal_rev\":{AIGoals.GoalRevision}}},\"say\":\"\",\"why\":\"keep\"}}}}");
        PickGather(GatherTargetCands(3, 0), 202f);
        AIBrain.ApplyPicksForTest(203f);
        int replansFirst = AIPlanner.Replans;
        bool pendingDuringSend = AIPlanner.ReplanPending;
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 204f);
        bool settledAfterKeep = !AIPlanner.ReplanPending && AIGoals.Goal.kind == GoalKind.Gather;
        // Same goal, ReplanPending == false, 120s gap not elapsed -> 0 duplicate replan
        PickGather(GatherTargetCands(3, 0), 210f);
        AIBrain.ApplyPicksForTest(211f);
        check(resumedMining && replansFirst == 1 && pendingDuringSend && settledAfterKeep && AIPlanner.Replans == 1,
            $"A5-3: sort freeing room resumes mining (0 replans); still full sends 1 R5 replan and 0 duplicate after real keep settled (resumed={resumedMining} r1={replansFirst} pend={pendingDuringSend} settled={settledAfterKeep} r2={AIPlanner.Replans})");

        // (3) RootPull-only full, pouch-empty (CarriedBagFull=false, BagHasRoomFor=false), f.More=true, Hand rule deferred
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => false;   // pouch or slot empty
        AIBody.BagHasRoomForHook = (w, p, item) => true;
        RootPull.GoalBagFullHook = (w, p, item) => item == ObjectID.Wood;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.Wood, "나무", 10, "llm:a5#3");
        PickGather(GatherTargetCands(2, 0), 200f);
        AIBrain.ApplyPicksForTest(201f);
        bool rootPullR5 = AIBrain.GatherRuleForTest == "R5-가방가득" && AIPlanner.Replans == 1 && BagTidySkill.AutoStarts == 0;

        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => false;   // pouch has empty slot
        AIBody.BagHasRoomForHook = (w, p, item) => false;   // main bag full for non-pouch item
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5#4");
        PickGather(GatherTargetCands(2, 0), 200f);
        AIBrain.ApplyPicksForTest(201f);
        bool pouchEmptyR5 = AIBrain.GatherRuleForTest == "R5-가방가득" && AIPlanner.Replans == 1 && BagTidySkill.AutoStarts == 0;

        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIBody.BagHasRoomForHook = (w, p, item) => false;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5#5");
        AIBrain.GatherMoreFillHook = (w, p, job, o, cands, rows, f) => { f.More = true; };
        PickGather(GatherWaitOnlyCands(), 200f);
        bool moreRule = AIBrain.GatherRuleForTest == "M-이어캐기끝" && AIPlanner.Replans == 0;

        // Hand rule request deferred during untried full + f.BagFull && !f.More (step < AwaySeconds so AskAt ages past 60s)
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => false;
        AIBody.BagHasRoomForHook = (w, p, item) => true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5#6");
        var remOre = new List<AICandidate>
        {
            new AICandidate { kind = "dig", key = "dig:20,0", tile = new int2(20, 0), progress = true, targetLabel = AIFieldChoices.RememberedOreLabel + " 구리" },
            new AICandidate { kind = "explore", key = "exp:1,0", tile = new int2(1, 0), exploreExit = AIExploreJudge.ExitNew },
        };
        AIBrain.GatherHandFillHook = (w, p, job, o, cands, rows, f) =>
        {
            f.PickDur = 1;
            foreach (var r in rows)
            {
                if (r.Remembered) { r.Walk = 50; r.Walls = 10; r.Hits = 20; }
                if (r.Kind == "explore") { r.ExitMark = AIExploreJudge.ExitNew; r.Path = 5; }
            }
        };
        for (float t = 100f; t <= 150f; t += 10f) { PickGather(remOre, t); AIBrain.ApplyPicksForTest(t + 1f); FinishCurrentSkill(t + 2f); }
        // Now bag fills (untried) + BagHasRoomFor=false at t=162 (62s >= HandAskSeconds=60s)
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIBody.BagHasRoomForHook = (w, p, item) => false;
        PickGather(remOre, 162f);
        bool handDeferred = AIBrain.GatherDecisionForTest != null && !AIBrain.GatherDecisionForTest.Replan
            && AIBrain.GatherStateForTest.Replans == 0 && AIBrain.GatherStateForTest.LastReplanAt < -900f;
        // Control: once tried, hand rule / R5 is no longer deferred
        AIBrain.StepScriptDropPicks("drop");
        AIBrain.NoteBagTidyStart(Harness.World, Harness.Player);
        AIBrain.NoteBagTidyEnd();
        AIBody.BagHasRoomForHook = (w, p, item) => true;
        PickGather(remOre, 165f);
        bool handFiresWhenNotDeferred = AIBrain.GatherDecisionForTest != null && AIBrain.GatherDecisionForTest.Replan
            && AIBrain.GatherDecisionForTest.ReplanReason.Contains("손 규칙");

        check(rootPullR5 && pouchEmptyR5 && moreRule && handDeferred && handFiresWhenNotDeferred,
            $"A5-4: RootPull-only R5, pouch-empty R5, f.More->M-이어캐기끝, hand rule deferred while untried full (rp={rootPullR5} pe={pouchEmptyR5} m={moreRule} hd={handDeferred} hf={handFiresWhenNotDeferred})");
    }

    // A5 (B13): the bag fills while a travel stands for an exit choice.
    private static void RunA5TravelStandsForExit(Action<bool, string> check)
    {
        TravelSkill Travel(bool waiting, string goal)
        {
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIBody.BagHasRoomForHook = (w, p, item) => false;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, goal);
            var t = new TravelSkill { WaitingForExit = waiting };
            AIBody.StartSkill(Harness.World, Harness.Player, t, 199f);
            return t;
        }

        // standing for the exit: ended at once, the sort starts, and a bag still full asks upward
        var stood = Travel(true, "llm:b13#1");
        PickGather(GatherTargetCands(5, 5), 200f);
        AIBrain.ApplyPicksForTest(200.1f);
        bool ended = stood.Status == SkillStatus.Cancelled && AIBody.Current == null && AIPlanner.Replans == 0;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(200.2f);
        bool sorted = AIBody.Current is BagTidySkill && BagTidySkill.AutoStarts == 1;
        FinishCurrentSkill(200.5f);
        PickGather(GatherTargetCands(5, 5), 201f);
        AIBrain.ApplyPicksForTest(201.1f);
        check(ended && sorted && AIPlanner.Replans == 1,
            $"A5-10 B13: a travel standing for an exit ends, the sort starts, still full asks upward once (ended={ended} sorted={sorted} replans={AIPlanner.Replans})");

        // on its way: left alone and nothing asked upward however long it takes; it ends, then the sort starts
        var walking = Travel(false, "llm:b13#2");
        for (float t = 200f; t <= 230f; t += 5f) { PickGather(GatherTargetCands(5, 5), t); AIBrain.ApplyPicksForTest(t + 0.1f); }
        bool left = AIBody.Current == walking && walking.Status == SkillStatus.Running && AIPlanner.Replans == 0;
        FinishCurrentSkill(231f);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(231.1f);
        check(left && AIBody.Current is BagTidySkill && AIPlanner.Replans == 0,
            $"A5-11 B13: a travel on its way is left running with nothing asked upward, and the sort starts when it ends (left={left} replans={AIPlanner.Replans})");

        // nothing at work and the sort does not start: the request upward goes after GatherTidyWaitSeconds
        Travel(false, "llm:b13#3");
        FinishCurrentSkill(199.5f);
        PickGather(GatherTargetCands(5, 5), 200f);
        AIBrain.ApplyPicksForTest(200.1f);
        PickGather(GatherTargetCands(5, 5), 199f + AIBrain.GatherTidyWaitSeconds);
        AIBrain.ApplyPicksForTest(199.1f + AIBrain.GatherTidyWaitSeconds);
        int before = AIPlanner.Replans;
        PickGather(GatherTargetCands(5, 5), 200f + AIBrain.GatherTidyWaitSeconds);
        AIBrain.ApplyPicksForTest(200.1f + AIBrain.GatherTidyWaitSeconds);
        check(before == 0 && AIPlanner.Replans == 1,
            $"A5-12 B13: the sort not started in {AIBrain.GatherTidyWaitSeconds:F0}s with nothing at work lets the request upward go (before={before} replans={AIPlanner.Replans})");
    }

    // A5 (J6-3): Pick with Replan=true -> last slot fills before Apply -> auto-tidy drops pick -> restore LastReplanAt/Replans/AskSent.
    private static void RunA5PickThenLastSlotFilled(Action<bool, string> check)
    {
        // (1) R5-할일없음 (Pick == null): restored and re-fires within 120s if still needed; 0 if need resolves
        Harness.Reset();
        bool? full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#1");
        PickGather(new List<AICandidate>(), 200f);
        var st1 = AIBrain.GatherStateForTest;
        bool pre1 = AIBrain.GatherPendingForTest && AIBrain.GatherDecisionForTest != null && AIBrain.GatherDecisionForTest.Replan
            && AIBrain.GatherDecisionForTest.Rule == "R5-할일없음" && st1.LastReplanAt == 200f && st1.Replans == 1 && AIPlanner.Replans == 0;
        full = true;   // last slot filled before Apply
        AIBrain.RunAutoTidyAndStepBoundaryForTest(201f);
        bool restored1 = !AIBrain.GatherPendingForTest && st1.LastReplanAt < -900f && st1.Replans == 0
            && AIPlanner.Replans == 0 && BagTidySkill.AutoStarts == 1;
        FinishCurrentSkill(202f);
        // Room opens after sort, still nothing to do -> fires at t=210 (well inside 120s)
        full = false;
        AIBrain.ObserveBagFullForTest();
        PickGather(new List<AICandidate>(), 210f);
        AIBrain.ApplyPicksForTest(211f);
        bool refired1 = AIPlanner.Replans == 1 && st1.Replans == 1 && st1.LastReplanAt == 210f;
        check(pre1 && restored1 && refired1,
            $"A5-5 J6-3 R5-할일없음: restored on drop & refired within 120s (pre={pre1} res={restored1} ref={refired1})");

        // When need resolves after sort (target appears), 0 replans
        Harness.Reset();
        full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#1b");
        PickGather(new List<AICandidate>(), 200f);
        full = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(201f);
        FinishCurrentSkill(202f);
        full = false;
        AIBrain.ObserveBagFullForTest();
        PickGather(GatherTargetCands(2, 0), 210f);
        AIBrain.ApplyPicksForTest(211f);
        check(AIPlanner.Replans == 0 && AIBrain.GatherStateForTest.Replans == 0 && AIBrain.GatherRuleForTest == "R6a-보이는대상",
            "A5-5b J6-3: when need resolves after sort, 0 replans");

        // (2) Hand rule standalone request (no R5 Nothing): LastReplanAt, Replans, AND AskSent restored
        Harness.Reset();
        full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#2");
        var handCands = new List<AICandidate>
        {
            new AICandidate { kind = "dig", key = "dig:20,0", tile = new int2(20, 0), progress = true, targetLabel = AIFieldChoices.RememberedOreLabel + " 구리" },
            new AICandidate { kind = "explore", key = "exp:1,0", tile = new int2(1, 0), exploreExit = AIExploreJudge.ExitNew },
        };
        AIBrain.GatherHandFillHook = (w, p, job, o, cands, rows, f) =>
        {
            f.PickDur = 1;
            foreach (var r in rows)
            {
                if (r.Remembered) { r.Walk = 50; r.Walls = 10; r.Hits = 20; }
                if (r.Kind == "explore") { r.ExitMark = AIExploreJudge.ExitNew; r.Path = 5; }
            }
        };
        for (float t = 100f; t <= 150f; t += 10f) { PickGather(handCands, t); AIBrain.ApplyPicksForTest(t + 1f); FinishCurrentSkill(t + 2f); }
        // At t=162 (62s >= 60s HandAskSeconds, step < AwaySeconds), explore is available so R5 Nothing=false, HandDecide triggers standalone Replan
        PickGather(handCands, 162f);
        var st2 = AIBrain.GatherStateForTest;
        bool pre2 = AIBrain.GatherPendingForTest && AIBrain.GatherDecisionForTest != null && AIBrain.GatherDecisionForTest.Replan
            && !AIBrain.GatherDecisionForTest.Nothing && AIBrain.GatherDecisionForTest.ReplanReason.Contains("손 규칙")
            && st2.LastReplanAt == 162f && st2.Replans == 1 && AIPlanner.Replans == 0;
        full = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(163f);
        bool restored2 = !AIBrain.GatherPendingForTest && st2.LastReplanAt < -900f && st2.Replans == 0 && AIPlanner.Replans == 0;
        FinishCurrentSkill(164f);
        full = false;
        AIBrain.ObserveBagFullForTest();
        // Because AskSent was restored to false on the same bundle, t=166 fires the hand replan once
        PickGather(handCands, 166f);
        AIBrain.ApplyPicksForTest(167f);
        bool refired2 = AIPlanner.Replans == 1 && st2.Replans == 1 && st2.LastReplanAt == 166f;
        check(pre2 && restored2 && refired2,
            $"A5-6 J6-3 hand standalone: LastReplanAt/Replans/AskSent restored and refired within 120s (pre={pre2} res={restored2} ref={refired2})");

        // (3) Combined R5 + Hand bundle: restored together (AskSent + LastReplanAt + Replans)
        Harness.Reset();
        full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#3");
        AIBrain.GatherHandFillHook = (w, p, job, o, cands, rows, f) =>
        {
            f.PickDur = 1;
            foreach (var r in rows)
            {
                if (r.Remembered) { r.Walk = 50; r.Walls = 10; r.Hits = 20; }
                if (r.Kind == "explore") { r.ExitMark = AIExploreJudge.ExitNew; r.Path = 5; }
            }
        };
        for (float t = 100f; t <= 150f; t += 10f) { PickGather(handCands, t); AIBrain.ApplyPicksForTest(t + 1f); FinishCurrentSkill(t + 2f); }
        // At t=162, only the blocked remembered ore (no explore) -> R5 Nothing=true AND Hand AskAt due -> combined 1 replan
        var remOnly = new List<AICandidate> { handCands[0] };
        PickGather(remOnly, 162f);
        var st3 = AIBrain.GatherStateForTest;
        bool pre3 = AIBrain.GatherPendingForTest && AIBrain.GatherDecisionForTest != null && AIBrain.GatherDecisionForTest.Replan
            && AIBrain.GatherDecisionForTest.Nothing && st3.LastReplanAt == 162f && st3.Replans == 1 && AIPlanner.Replans == 0;
        full = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(163f);
        bool restored3 = !AIBrain.GatherPendingForTest && st3.LastReplanAt < -900f && st3.Replans == 0 && AIPlanner.Replans == 0;
        FinishCurrentSkill(164f);
        full = false;
        AIBrain.ObserveBagFullForTest();
        // Now explore exists again so R5 Nothing=false; only restored Hand AskSent==false can trigger the replan at t=166!
        PickGather(handCands, 166f);
        AIBrain.ApplyPicksForTest(167f);
        bool refired3 = AIPlanner.Replans == 1 && st3.Replans == 1 && st3.LastReplanAt == 166f
            && AIBrain.GatherDecisionForTest.ReplanReason.Contains("손 규칙");
        check(pre3 && restored3 && refired3,
            $"A5-7 J6-3 combined R5+hand: restores AskSent/LastReplanAt/Replans together (pre={pre3} res={restored3} ref={refired3})");

        // (4) Control: already-applied replan is NOT restored by a subsequent DropPicks
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => false;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#4");
        PickGather(new List<AICandidate>(), 200f);
        var st4 = AIBrain.GatherStateForTest;
        AIBrain.ApplyPicksForTest(201f);
        AIBrain.StepScriptDropPicks("post-apply");
        // (5) JD6-5: Way.TakeSay() deferred until actual R5 dispatch — survives unapplied drop and fires once on real send
        Harness.Reset();
        full = false;
        AIInventory.CarriedBagFullHook = (w, p) => full;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Gather, ObjectID.CopperOre, "구리 광석", 10, "llm:a5j63#5");
        // Seed a second combat flight on the gather WayMemory so Way.HasSay == true
        PickGather(GatherTargetCands(2, 0), 100f);
        AIBrain.ApplyPicksForTest(101f);
        FinishCurrentSkill(102f);
        var st5 = AIBrain.GatherStateForTest;
        st5.Way.NoteFlight(5f, 0f, CombatFleeCause.Health, 150f, FightSpotParams.Default);
        st5.Way.NoteFlight(5f, 0f, CombatFleeCause.Health, 180f, FightSpotParams.Default);
        bool hadSayBeforePick = st5.Way.HasSay;
        PickGather(new List<AICandidate>(), 200f);   // R5-할일없음 pending (not applied yet)
        bool sayKeptBeforeApply = st5.Way.HasSay && AIBrain.GatherDecisionForTest.Replan && !AIBrain.GatherDecisionForTest.ReplanReason.Contains("두 번째 물러남");
        full = true;   // last slot fills -> auto-tidy drops pending R5 pick
        AIBrain.RunAutoTidyAndStepBoundaryForTest(201f);
        bool sayKeptAfterDrop = st5.Way.HasSay && !AIBrain.GatherPendingForTest && AIPlanner.Replans == 0;
        FinishCurrentSkill(202f);
        full = false;
        AIBrain.ObserveBagFullForTest();
        PickGather(new List<AICandidate>(), 210f);
        AIPlanner.Auto = true;
        int rep5 = AIPlanner.Cur._reportId + 1;
        ReportSendGuardTests.QueueJson($"{{\"answer\":{{\"decision\":\"keep\",\"for\":{{\"report\":{rep5},\"goal_rev\":{AIGoals.GoalRevision}}},\"say\":\"\",\"why\":\"keep\"}}}}");
        AIBrain.ApplyPicksForTest(211f);   // actual R5 dispatch consumes Way.TakeSay() once
        bool saySentOnce = !st5.Way.HasSay && AIPlanner.Replans == 1
            && AIBrain.GatherDecisionForTest.ReplanReason.Contains("두 번째 물러남");
        AIPlanner.FinishAnswerForTest(Harness.World, Harness.Player, 212f);
        // Subsequent R5 after 120s gap must NOT repeat the consumed flight note
        PickGather(new List<AICandidate>(), 350f);
        AIBrain.ApplyPicksForTest(351f);
        bool sayNotRepeated = AIPlanner.Replans == 2 && !AIBrain.GatherDecisionForTest.ReplanReason.Contains("두 번째 물러남");
        check(hadSayBeforePick && sayKeptBeforeApply && sayKeptAfterDrop && saySentOnce && sayNotRepeated,
            $"A5-9 JD6-5 J6-3 Way.TakeSay deferred to R5 dispatch (had={hadSayBeforePick} keptPre={sayKeptBeforeApply} keptDrop={sayKeptAfterDrop} sent={saySentOnce} noRep={sayNotRepeated})");
    }

    // A6: explicit slot use(slot=3) & use(slot=0) defer from accept to end, take partial/full, no-goal idle.
    private static void RunA6(Action<bool, string> check)
    {
        foreach (int slot in new[] { 3, 0 })
        {
            // Case A: stack remains (still full after goal ends) -> 0 during goal, 1 on first safe boundary after end
            Harness.Reset();
            bool? full = true;
            AIInventory.CarriedBagFullHook = (w, p) => full;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "치유 물약", 1, "llm:a6#s" + slot, "", -1, slot: slot);
            // Tick 1: right after accept (Current == null, no candidates yet)
            AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
            // Tick 2: during prep / pending
            var useMove = new AIInventoryMove { mode = "use", key = $"inventory:use:{slot}", from = slot, to = slot, goal = AIGoals.Goal };
            var useRow = new AICandidate { kind = "inventory", key = useMove.key, inventory = useMove, itemId = ObjectID.HealingPotion, progress = true };
            AIBrain.PickCraftDirectForTest(2f, new List<AICandidate> { useRow });
            AIBrain.RunAutoTidyAndStepBoundaryForTest(3f);   // applies direct use skill, does NOT auto-tidy
            bool ranDirectUse = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest && AIBody.Current is InventorySkill;
            // Direct use completes (consumes 1 from stack, bag still full) -> settled by CheckDone
            var invSkill = (InventorySkill)AIBody.Current;
            invSkill.UseInputSent = true;
            invSkill.ConfirmedWork = 1;
            FinishCurrentSkill(4f, SkillStatus.Done, "사용 확인");
            // Unsettled direct run still defers auto-tidy even before CheckDone clears it
            bool deferredWhileUnsettled = AIBrain.CraftScriptDirectBusy() && !AIBrain.TryStartAutoBagTidyForTest(4.1f);
            // CheckDone settles use goal -> Goal.kind == None, still full -> next boundary starts auto-tidy 1x
            AIBrain.RunAutoTidyAndStepBoundaryForTest(5f);   // CheckDone settles goal and returns
            bool settledGoal = AIGoals.Goal.kind == GoalKind.None && BagTidySkill.AutoStarts == 0;
            AIBrain.RunAutoTidyAndStepBoundaryForTest(6f);   // first safe boundary after goal end
            FinishCurrentSkill(7f);
            check(ranDirectUse && deferredWhileUnsettled && settledGoal && BagTidySkill.AutoStarts == 1,
                $"A6-1 (slot={slot}, stack remains): 0 auto-tidy through accept/prep/run/unsettled, 1 after end (use={ranDirectUse} uns={deferredWhileUnsettled} set={settledGoal} starts={BagTidySkill.AutoStarts})");

            // Case B: last item consumed (empty slot after goal ends) -> 0 auto-tidy even after end
            Harness.Reset();
            full = true;
            AIInventory.CarriedBagFullHook = (w, p) => full;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Use, ObjectID.HealingPotion, "치유 물약", 1, "llm:a6#last" + slot, "", -1, slot: slot);
            AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
            AIBrain.ClearGoal(new GoalEnd("사용 완료", "done"));
            full = false;   // last item consumed left empty slot
            AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
            check(BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest,
                $"A6-2 (slot={slot}, last item consumed): empty slot after goal end -> 0 auto-tidy");
        }

        // take fills last slot: real receipt progression 4 -> 6 -> 10 (JD6-8 #4)
        Harness.Reset();
        bool? takeFull = true;
        AIInventory.CarriedBagFullHook = (w, p) => takeFull;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Take, ObjectID.Wood, "나무", 10, "llm:a6#take1");
        AIInventory.RecordTakeReceiptForTest(4);   // 4/10 received
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
        FinishCurrentSkill(2f);
        bool partialTidy = BagTidySkill.AutoStarts == 1 && AIGoals.Goal.kind == GoalKind.Take
            && AIInventory.MovedForGoal(AIGoals.Goal) == 4 && !AIInventory.GoalDone(Harness.World, Harness.Player, out _);
        // 2 more received -> 6/10 still incomplete
        AIInventory.RecordTakeReceiptForTest(2);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(2.5f);
        bool midStillRunning = AIGoals.Goal.kind == GoalKind.Take && AIInventory.MovedForGoal(AIGoals.Goal) == 6
            && AIPlanner.EndReports == 0 && BagTidySkill.AutoStarts == 1;
        // Final 4 received -> 10/10 completes take once
        AIInventory.RecordTakeReceiptForTest(4);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(3f);
        check(partialTidy && midStillRunning && AIGoals.Goal.kind == GoalKind.None && AIPlanner.EndReports == 1 && BagTidySkill.AutoStarts == 1,
            $"A6-3 JD6-8: partial take 4->6->10 allows 1 auto-tidy without disturbing receipt and completes at 10 (p={partialTidy} mid={midStillRunning})");

        // JD6-1: Maintenance goals with pinned slot or slots (upgrade, repair slot, repair slots) defer auto-tidy until goal end
        foreach (var mc in new (string tag, string mode, int slot, int[] slots)[]
        {
            ("upgrade-slot", "upgrade", 5, null),
            ("repair-slot", "repair", 4, null),
            ("repair-slots", "repair", -1, new[] { 4, 12 }),
        })
        {
            // Still full after goal end -> 0 during goal, 1 after end
            Harness.Reset();
            bool? mFull = true;
            AIInventory.CarriedBagFullHook = (w, p) => mFull;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Maintenance, ObjectID.CopperSword, "구리 검", 1, "llm:jd61#" + mc.tag, "", -1, slot: mc.slot, mode: mc.mode, slots: mc.slots);
            AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
            bool deferredDuring = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest;
            AIBrain.ClearGoal(new GoalEnd("정비 완료", "done"));
            AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
            FinishCurrentSkill(3f);
            bool startedAfter = BagTidySkill.AutoStarts == 1;

            // Empty slot after goal end -> 0 even after end
            Harness.Reset();
            mFull = true;
            AIInventory.CarriedBagFullHook = (w, p) => mFull;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Maintenance, ObjectID.CopperSword, "구리 검", 1, "llm:jd61e#" + mc.tag, "", -1, slot: mc.slot, mode: mc.mode, slots: mc.slots);
            AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
            AIBrain.ClearGoal(new GoalEnd("정비 완료", "done"));
            mFull = false;
            AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
            bool noneWhenEmpty = BagTidySkill.AutoStarts == 0 && !AIBrain.AutoTidyTriedForTest;
            check(deferredDuring && startedAfter && noneWhenEmpty,
                $"JD6-1 ({mc.tag}): defers auto-tidy while pinned maintenance active, 1 after end if full, 0 if empty (def={deferredDuring} after={startedAfter} empty={noneWhenEmpty})");
        }

        // JD6-1: a salvage follows its pieces: the bag is sorted under the goal
        foreach (var slots in new[] { null, new[] { 6, 12 } })
        {
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Maintenance, slots == null ? ObjectID.CopperSword : ObjectID.None, "", 1, "llm:jd61s#salvage", "", -1, slot: slots == null ? 6 : -1, mode: "salvage", slots: slots);
            AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);
            check(BagTidySkill.AutoStarts == 1 && AIGoals.Goal.kind == GoalKind.Maintenance,
                $"JD6-1 (salvage-{(slots == null ? "slot" : "slots")}): auto-tidy starts under the salvage goal (starts={BagTidySkill.AutoStarts})");
        }

        // JD6-5: BagTidySkill Start/Tick/Cleanup exceptions -> Auto records 0 failures & clears running, Grave keeps 1 failure & clears running
        foreach (bool isAuto in new[] { true, false })
        {
            // (a) Start exception
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:jd65#s");
            BagTidySkill.ThrowInStart = true;
            AIBody.StartSkill(Harness.World, Harness.Player, isAuto ? BagTidySkill.Auto(true) : new BagTidySkill(AIGoals.GoalRevision), 1f);
            BagTidySkill.ThrowInStart = false;
            bool startOk = !AIBrain.BagTidyRunningForTest && AIPlanner.Cur.Failures.PendingGroupCount == (isAuto ? 0 : 1);

            // (b) Tick exception (simulated via AIBody failing the skill on exception and calling CompleteCurrentForTest)
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:jd65#t");
            AIBody.StartSkill(Harness.World, Harness.Player, isAuto ? BagTidySkill.Auto(true) : new BagTidySkill(AIGoals.GoalRevision), 1f);
            BagTidySkill.ThrowInTick = true;
            bool threwTick = false;
            try { AIBody.Current.Tick(Harness.World, Harness.Player, 2f); }
            catch (InvalidOperationException e)
            {
                threwTick = true;
                AIBody.Current.Status = SkillStatus.Failed;
                AIBody.Current.Reason = "오류: " + e.GetType().Name;
                AIBody.CompleteCurrentForTest(Harness.World, Harness.Player, 2f);
            }
            BagTidySkill.ThrowInTick = false;
            bool tickOk = threwTick && !AIBrain.BagTidyRunningForTest && AIPlanner.Cur.Failures.PendingGroupCount == (isAuto ? 0 : 1);

            // (c) Sub Cleanup exception still clears BagTidyRunning in finally
            Harness.Reset();
            AIInventory.CarriedBagFullHook = (w, p) => true;
            AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Explore, ObjectID.None, "", 0, "llm:jd65#c");
            var cleanSkill = isAuto ? BagTidySkill.Auto(true) : new BagTidySkill(AIGoals.GoalRevision);
            AIBody.StartSkill(Harness.World, Harness.Player, cleanSkill, 1f);
            bool runningBefore = AIBrain.BagTidyRunningForTest;
            BagTidySkill.ThrowInCleanup = true;
            bool threwClean = false;
            try { cleanSkill.Cleanup(Harness.World); } catch (InvalidOperationException) { threwClean = true; }
            BagTidySkill.ThrowInCleanup = false;
            bool cleanOk = runningBefore && threwClean && !AIBrain.BagTidyRunningForTest;

            check(startOk && tickOk && cleanOk,
                $"JD6-5 (auto={isAuto}): Start/Tick/Cleanup exception keeps failures={(isAuto ? 0 : 1)} and clears running (s={startOk} t={tickOk} c={cleanOk})");
        }

        // take full receipt on first check: CheckDone completes take before auto-tidy
        Harness.Reset();
        AIInventory.CarriedBagFullHook = (w, p) => true;
        AIGoals.SetGoal(Harness.World, Harness.Player, GoalKind.Take, ObjectID.Wood, "나무", 5, "llm:a6#take2");
        AIInventory.Observed = true;
        AIBrain.RunAutoTidyAndStepBoundaryForTest(1f);   // CheckDone completes goal first and returns
        bool completedFirst = AIGoals.Goal.kind == GoalKind.None && AIPlanner.EndReports == 1 && BagTidySkill.AutoStarts == 0;
        // No-goal idle while full -> 1 auto-tidy, then stays idle
        AIBrain.RunAutoTidyAndStepBoundaryForTest(2f);
        FinishCurrentSkill(3f);
        AIBrain.RunAutoTidyAndStepBoundaryForTest(4f);
        check(completedFirst && BagTidySkill.AutoStarts == 1,
            "A6-4: completed take settles before auto-tidy; no-goal idle sorts once then waits");
    }
}
