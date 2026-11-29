// The read window of the choice build (scene replay 설계 3판 2.4, S0 pilot): the live readers of the common controls'
// keys (AIWorldKeys.Common) and the window of the build being made (BuildContext.World, captured at the observation).
// K owns this file (8.2); an area adds its readers here in its own region when it is wired to the window (W1).
using Unity.Entities;
using UnityEngine;
using K = AIWorldKeys.Common;

public static partial class AIBrain
{
    static bool _windowReady;

    static AISkill RunningSkill() => AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;

    static void WindowProviders()
    {
        if (_windowReady) return;
        _windowReady = true;
        // ---- common controls (S0 pilot)
        AILiveWorld.Provide(K.Prefetch, c => AIW.Text(c.Prefetch));
        AILiveWorld.Provide(K.TimeObs, c => AIW.Text(Time.realtimeSinceStartup), AILiveWorld.FloatSize);   // captured as o.time (Observe)
        AILiveWorld.Provide(K.SkillOn, c => AIW.Text(RunningSkill() != null));
        AILiveWorld.Provide(K.SkillRun, c => AIW.Text(RunningSkill()?.Run ?? 0));
        AILiveWorld.Provide(K.SkillKey, c => RunningSkill()?.Key ?? "");
        AILiveWorld.Provide(K.SkillName, c => RunningSkill()?.Name ?? "");
        AILiveWorld.Provide(K.SkillTag, c => RunningSkill()?.Tag ?? "");
        AILiveWorld.Provide(K.SkillStart, c => AIW.Text(RunningSkill()?.StartTime ?? 0f), AILiveWorld.FloatSize);
        AILiveWorld.Provide(K.SkillProgress, c =>
        {
            var cur = RunningSkill();
            if (cur == null || c.Prefetch) return "";   // the old code asked only then
            try { return cur.Progress(c.Server, c.Player) ?? ""; } catch { return ""; }
        });
        AILiveWorld.Provide(K.SkillTravelWaitExit, c => AIW.Text(RunningSkill() is TravelSkill t && t.WaitingForExit));
        AILiveWorld.Provide(K.SkillTravelHalted, c => AIW.Text(RunningSkill() is TravelSkill t && t.Halted));
        AILiveWorld.Provide(K.SkillStep, c => AIW.Text(RunningSkill() is StepSkill));
        AILiveWorld.Provide(K.SkillStill, c => AIW.Text(RunningSkill() is StepSkill s ? s.StillSeconds : 0f), AILiveWorld.FloatSize);
        AILiveWorld.Provide(K.MotionAtBoundary, c => AIW.Text(AIMotion.AtBoundary));
        AILiveWorld.Provide(K.MotionMid, c => AIMotion.Mid ?? "");
        AILiveWorld.Provide(K.DoorStepNote, c => AIBody.DoorStepNote ?? "");
        AILiveWorld.Provide(K.RunKey, c => S._runKey ?? "");
        AILiveWorld.Provide(K.RunProgress, c => AIW.Text(S._runProgress));
        AILiveWorld.Provide(K.GoalReal, c => AIW.Text(Goal.IsReal));
        AILiveWorld.Provide(K.ReplanPending, c => AIW.Text(AITestRules.ReplanWithheld(AIPlanner.ReplanPending, AITestControl.UpperOff)));   // 가방상자 실기2: no request_plan while the upper LLM is off (TEST ONLY switch)
        AILiveWorld.Provide(K.BuildFails, c => AIW.Text(S._buildFails));
        AILiveWorld.Provide(K.BuildFailWhy, c => S._buildFailWhy ?? "");
        AILiveWorld.Provide(K.WaitSeconds, c => AIW.Text(Settings().waitSeconds), AILiveWorld.FloatSize);
    }

    /// <summary>An event line after this agent's last scene (설계 3판 5절); nothing when no scene was recorded.</summary>
    static void SceneEvent(string kind, params System.Collections.Generic.KeyValuePair<string, object>[] fields)
    {
        try { AISceneLog.Event(kind, AISceneLog.LastId(AIAgent.Cur.Id), fields); }
        catch (System.Exception e) { AIPlayerSpikeMod.LogError("scenes: event " + kind + " failed", e); }
    }

    /// <summary>The window of a preparation, captured at its observation (o.time is the snapshot's clock). S0w: with the
    /// observation (a decision preparation's), the wide snapshot too (AIWCapture: state, memory journal, view tiles).</summary>
    static AILiveWorld ObserveWindow(World server, Entity player, bool prefetch, float tObs, AIObservation o = null)
    {
        WindowProviders();
        var w = AILiveWorld.Observe(server, player, prefetch, tObs);
        if (w.Record.Obs.ContainsKey(K.TimeObs)) w.Record.Obs[K.TimeObs] = AIW.Text(tObs);
        w.Agent = AIAgent.Cur;
        if (o != null && AISceneLog.On) w.Capture = AIWCapture.Take(server, player, o);
        return w;
    }

    /// <summary>The window of the build being made (the preparation's; a build outside one observes now).</summary>
    static AILiveWorld Window(World server, Entity player, bool prefetch)
    {
        if (_building != null)
        {
            if (_building.World == null) _building.World = ObserveWindow(server, player, prefetch, Time.realtimeSinceStartup);
            return _building.World;
        }
        return ObserveWindow(server, player, prefetch, Time.realtimeSinceStartup);
    }
}
