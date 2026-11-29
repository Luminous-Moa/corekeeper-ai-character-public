// The common controls in Core (scene replay 설계 3판 8.3-7, the S0 pilot area): "continue" of the running action
// (AIBrain.CandBuild.Continue), stop / re-plan (AIBrain.AddCommonControls) and the minimal set's own continue and wait
// (AIBrain.MinimalCandidates). Same decisions as the game functions, read through the window (AIWorld.Common.cs keys);
// the words are AIRender.Common.cs. The game functions still send (shadow, 3.2) until S6 switches them.
using K = AIWorldKeys.Common;

public static partial class AIGen
{
    public const string CommonContinue = "common.continue", CommonControls = "common.controls",
        CommonMinContinue = "common.minContinue", CommonMinWait = "common.minWait";

    /// <summary>AIBrain.CandBuild.Continue: the running action's "continue" with how long it ran, its progress and the switch cost.</summary>
    public static AIGenResult Continue(IAIWorld w)
    {
        var r = new AIGenResult();
        // 2026-11-08 user decision: a run standing for its exit answer offers no "continue"; a halted run neither
        if (w.B(K.SkillTravelWaitExit)) { r.Branch = "skip:waitExit"; return r; }
        if (w.B(K.SkillTravelHalted)) { r.Branch = "skip:halted"; return r; }
        // FINAL2 R_stallCont: a short step that has not moved for StallDropSeconds offers no "continue"
        if (w.B(K.SkillStep) && AIChoiceTails.DropStalledContinue(w.F(K.SkillStill))) { r.Branch = "skip:stalled"; return r; }
        if (!w.B(K.SkillOn)) { r.Branch = "skip:none"; return r; }
        if (w.B(K.Prefetch)) { r.Branch = "skip:prefetch"; return r; }   // a prefetch asks what comes after the running action
        string key = w.S(K.SkillKey), tag = w.S(K.SkillTag), prog = w.S(K.SkillProgress);
        float ran = w.F(K.TimeObs) - w.F(K.SkillStart);
        bool atBoundary = w.B(K.MotionAtBoundary);
        var f = new ChoiceFacts { Kind = "continue", Key = key }
            .Set("run", w.I(K.SkillRun))
            .Set("progress", w.S(K.RunKey) != key || w.B(K.RunProgress))
            .Set("ran", ran).Set("name", w.S(K.SkillName)).Set("tag", tag).Set("prog", prog)
            .Set("atBoundary", atBoundary).Set("mid", w.S(K.MotionMid)).Set("doorNote", w.S(K.DoorStepNote));
        r.Choices.Add(f);
        r.Branch = "offer" + (ran < 1f ? ":just" : ":long") + (ExploreTag(tag) ? ":explore" : "") + (prog != "" ? ":prog" : "") + (atBoundary ? "" : ":mid");
        return r;
    }

    internal static bool ExploreTag(string tag) => tag != null && tag.StartsWith("explore:", System.StringComparison.Ordinal);

    /// <summary>AIBrain.AddCommonControls: stop the running action; re-plan under a real goal, else stop (says whether anything runs).</summary>
    /// <param name="listHasStop">the list it is added to already has a stop_action (from code not moved yet)</param>
    public static AIGenResult Controls(IAIWorld w, bool listHasStop)
    {
        var r = new AIGenResult();
        bool prefetch = w.B(K.Prefetch), running = w.B(K.SkillOn);
        bool stop = false;
        if (!prefetch && running)
        {
            int run = w.I(K.SkillRun);
            r.Choices.Add(new ChoiceFacts { Kind = "stop_action", Key = "control:stop:" + AIW.Text(run) }.Set("run", run).Set("value", "stop_action").Set("running", true));
            stop = true; r.Branch = "stopRun";
        }
        if (w.B(K.GoalReal))
        {
            // 2026-11-08: the field model never completes a step; under a real goal the upper LLM is asked to re-plan
            if (!w.B(K.ReplanPending)) { r.Choices.Add(new ChoiceFacts { Kind = "request_plan", Key = "control:plan" }.Set("value", "request_plan")); r.Branch += "+plan"; }
            else r.Branch += "+planPending";
        }
        else if (!listHasStop && !stop)
        {
            r.Choices.Add(new ChoiceFacts { Kind = "stop_action", Key = "control:stop" }.Set("value", "stop_action").Set("running", running));
            r.Branch += "+stop" + (running ? "Running" : "Idle");
        }
        if (r.Branch == "") r.Branch = "none";
        return r;
    }

    /// <summary>AIBrain.MinimalCandidates' "continue" (after failed builds): the running action, kept short.</summary>
    public static AIGenResult MinContinue(IAIWorld w)
    {
        var r = new AIGenResult();
        if (w.B(K.Prefetch)) { r.Branch = "skip:prefetch"; return r; }
        if (!w.B(K.SkillOn)) { r.Branch = "skip:none"; return r; }
        string key = w.S(K.SkillKey);
        r.Choices.Add(new ChoiceFacts { Kind = "continue", Key = key }
            .Set("run", w.I(K.SkillRun)).Set("progress", w.S(K.RunKey) != key || w.B(K.RunProgress)).Set("name", w.S(K.SkillName)));
        r.Branch = "offer";
        return r;
    }

    /// <summary>AIBrain.MinimalCandidates' wait with the failed-build fact.</summary>
    public static AIGenResult MinWait(IAIWorld w)
    {
        var r = new AIGenResult();
        if (w.B(K.Prefetch)) { r.Branch = "skip:prefetch"; return r; }
        r.Choices.Add(new ChoiceFacts { Kind = "wait", Key = "wait" }
            .Set("waitSeconds", w.F(K.WaitSeconds)).Set("fails", w.I(K.BuildFails)).Set("failWhy", w.S(K.BuildFailWhy)));
        r.Branch = "offer";
        return r;
    }
}
