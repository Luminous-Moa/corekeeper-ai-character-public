// The read window's keys of the common controls (scene replay 설계 3판 8.3-7, the S0 pilot area): the running action,
// the clock, the body's motion, the goal and plan state, the failed-build counters and the wait setting. All but
// skill.progress are snapshot keys (2.3: 나 / 진행 상태 / 목표·계획 / 시간 / 설정): pinned at the observation;
// skill.progress is pinned at its first read (RegisterCommon). The game fills them in
// AILiveWorld.Common.cs; Core reads them in AIGen.Common.cs.
public static partial class AIWorldKeys
{
    public static class Common
    {
        public const string
            Prefetch = "prep.prefetch",          // bool: this preparation asks what comes after the running action
            TimeObs = "time.obs",                // float: Time.realtimeSinceStartup at the observation
            SkillOn = "skill.on",                // bool: an action is running (AIBody.Current, Status Running)
            SkillRun = "skill.run",              // int: its run number
            SkillKey = "skill.key",              // text: its key
            SkillName = "skill.name",            // text: its name (the chosen option's label, F5: a previous-scene reference from S1)
            SkillTag = "skill.tag",              // text: its candidate group tag ("explore:동", …)
            SkillStart = "skill.start",          // float: its start time
            SkillProgress = "skill.progress",    // text: its Progress() sentence (prose: made by the skill, S4 moves it)
            SkillTravelWaitExit = "skill.travel.waitExit", // bool: a travel run standing for its exit answer
            SkillTravelHalted = "skill.travel.halted",     // bool: a halted travel run
            SkillStep = "skill.step",            // bool: a short step (StepSkill)
            SkillStill = "skill.step.still",     // float: the short step's seconds without moving
            MotionAtBoundary = "motion.atBoundary", // bool: the body is at a motion boundary
            MotionMid = "motion.mid",            // text: the motion in progress (AIMotion.Mid)
            DoorStepNote = "door.stepNote",      // text: the door step note (prose: AIBody)
            RunKey = "run.key",                  // text: S._runKey (the key the running action was chosen for)
            RunProgress = "run.progress",        // bool: S._runProgress (it was a goal step)
            GoalReal = "goal.real",              // bool: Goal.IsReal
            ReplanPending = "plan.replanPending",// bool: AIPlanner.ReplanPending, or the TEST ONLY upper off (AITestRules.ReplanWithheld)
            BuildFails = "build.fails",          // int: S._buildFails
            BuildFailWhy = "build.failWhy",      // text: S._buildFailWhy
            WaitSeconds = "set.waitSeconds";     // float: Settings().waitSeconds

        public static readonly string[] All =
        {
            Prefetch, TimeObs, SkillOn, SkillRun, SkillKey, SkillName, SkillTag, SkillStart, SkillProgress, SkillTravelWaitExit,
            SkillTravelHalted, SkillStep, SkillStill, MotionAtBoundary, MotionMid, DoorStepNote, RunKey, RunProgress, GoalReal,
            ReplanPending, BuildFails, BuildFailWhy, WaitSeconds,
        };
    }

    static void RegisterCommon()
    {
        foreach (var k in Common.All) Add(k, AIWorldKeyKind.Snapshot);
        // S0 user play (S0-사용자플레이분석.md): the running action's Progress() is a whole route search for a dig run
        // (AITunnel.Plan: 5–21 ms, 17 of the play's 20 SCENE-SLOW lines). As a snapshot key it ran at every observation,
        // also where no "continue" is offered (a halted / waiting run, a prefetch's), and again for a pin-diff sample.
        // It is read when first asked instead (pinned at that read, recorded in W.reads): only where the old code asked
        // it (Continue, not a prefetch), at the same point of the build as before S0. The replay answers it from W.reads
        // (a scene recorded before this keeps it in W.obs, read first).
        Add(Common.SkillProgress, AIWorldKeyKind.Ecs);
    }
}
