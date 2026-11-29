using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public static partial class AIBrain
{
    static int _slowLogged;   // scene replay S0 formal run: SCENE-SLOW lines so far (at most 20 per process)
    // One scheduler budget is shared by all characters in this Unity frame. Each yielded
    // unit includes at most 32 search expansions; a route is never reported as absent
    // merely because its allotted work ended.
    // 모드성능 S1 (설계 3-①): the budget follows the screen's frame period T (AIFrameProf.Period, the median of the last 120
    // frames): clamp(0.15·T, 0.8, 3.0) ms — 120 Hz 1.25, 60 Hz 2.5, a window held at 30 fps 3.0; the old fixed 3.0 ms
    // until a frame period is known. The turns (combat first with 2·budget, the starve guard) are AIPrepQueue's.
    internal static double PreparationBudgetMs => AIPrepBudget.Prep(AIFrameProf.Period.MedianMs);
    private static readonly AIPrepQueue _prepQueue = new AIPrepQueue();
    // 모드성능 S3: the path worker's combat lane borrowed ms of this frame's preparation share (it ran before the members' ticks)
    internal static void PrepBorrow(int frame, double ms) => _prepQueue.Borrow(frame, ms);
    // 6-끊김수정.md (검수 F2): at most this many targets and this much search work are prewarmed per build, and a target
    // is prewarmed only when the last two finished builds of the character both searched it whole in one step (a route to
    // a moving enemy changes its tile every build and is never prewarmed). 모드성능 S1: prewarm steps take the same frame
    // budget as every other step (the separate 8 ms PrewarmFrameMs is gone: it alone missed the next vsync at 120 Hz).
    private const int MaxPrewarm = 4, MaxAsked = 16;
    private const double MaxPrewarmWorkMs = 60.0;
    // 모드성능2 R2 (impl-7-r2.md): a split point inside a step that was one synchronous block (yield return R2Split); the budget is checked there
    // 모드성능2 R2: like at any other step end; a combat preparation runs on through it in the same slice (its frames as before: 전투 준비 먼저)
    internal const int R2Split = 2;   // 모드성능2 R2
    // 모드성능2 R2 검수 M2: a preparation runs on through its split points while it is a combat one or the combat mode is on (a field
    // 모드성능2 R2 검수 M2: preparation kept through a fight's start is that fight's first decision: no more frames than before R2)
    private static bool R2Through(Preparation job) => job.Combat || S._cmOn;   // 모드성능2 R2
    // 모드성능2 R2 (검수 성능 의견): a field preparation does not start the piece after a split point when that piece (its last size at the
    // 모드성능2 R2: same point of this member's builds) would take the slice past its allowance + R2FitSlackMs (the over1 line); it starts
    // 모드성능2 R2: it at the next frame's slice instead (a slice always runs its first step). Only when the pieces run, not what they do.
    internal const double R2FitSlackMs = 1.0;   // 모드성능2 R2
    private static readonly Dictionary<object, Dictionary<string, double>> _r2Est = new Dictionary<object, Dictionary<string, double>>();   // 모드성능2 R2: per member, the last ms of the piece after each split point
    private static double R2Estimate(string key) => key != null && _r2Est.TryGetValue(S, out var d) && d.TryGetValue(key, out double ms) ? ms : -1;   // 모드성능2 R2
    private static void R2Learn(string key, double ms) { if (key == null) return; if (!_r2Est.TryGetValue(S, out var d)) _r2Est[S] = d = new Dictionary<string, double>(StringComparer.Ordinal); if (d.Count < 256 || d.ContainsKey(key)) d[key] = ms; }   // 모드성능2 R2
    private const long DetourBit = 0x2000000000000000L;   // Prewarmed key: a target's plain and detour searches apart (검수 S4)
    private const long NoExplosiveAheadBit = 0x1000000000000000L;   // 모드성능 S2: the no-explosive search of a target, apart too
    private sealed class PrewarmMemory
    {
        public (int2 t, bool detour, bool walkOnly)[] LastAsked = new (int2, bool, bool)[0];
        public (int2 t, bool detour, bool walkOnly)[] Stable = new (int2, bool, bool)[0];
    }
    // each character's memory (keyed by its State), and the preparation whose context is being built (PlanC and
    // PreparePlan read its prewarmed plans)
    private static readonly Dictionary<object, PrewarmMemory> _prewarmMemory = new Dictionary<object, PrewarmMemory>();
    private static Preparation _buildingJob;
    // 검수 F1 / S6: a failed build or a reset forgets the character's prewarm targets (the next build plans as before)
    private static void ForgetPrewarm() { if (S != null) { _prewarmMemory.Remove(S); _prewarmMemory.Remove(new PrewarmKeyTrim(S)); } }
    // 전투 판단지연 ① 검수 S3: a trimmed combat build asks other searches than a full one, so each kind keeps its own memory
    // (the full builds' targets outlive a fight; a fight's first build does not prewarm the field targets it will not ask)
    private static PrewarmMemory PrewarmFor(bool trimmed, bool create)
    {
        object key = trimmed ? (object)new PrewarmKeyTrim(S) : S;
        if (!_prewarmMemory.TryGetValue(key, out var m) && create) _prewarmMemory[key] = m = new PrewarmMemory();
        return m;
    }
    private sealed class PrewarmKeyTrim
    {
        readonly object s; public PrewarmKeyTrim(object s) { this.s = s; }
        public override bool Equals(object o) => o is PrewarmKeyTrim k && ReferenceEquals(k.s, s);
        public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(s) ^ 0x5bd1e995;
    }
    private static void RememberPrewarm(Preparation job)
    {
        var m = PrewarmFor(S._cmTrimmed, true);
        var stable = new List<(int2 t, bool detour, bool walkOnly)>();
        foreach (var x in job.SyncAsked)
        {
            if (stable.Count >= MaxPrewarm) break;
            if (Array.Exists(m.LastAsked, y => SameAsk(x, y))) stable.Add(x);
        }
        m.Stable = stable.ToArray();
        m.LastAsked = job.SyncAsked.ToArray();
    }
    private static bool SameAsk((int2 t, bool detour, bool walkOnly) a, (int2 t, bool detour, bool walkOnly) b)
        => a.t.x == b.t.x && a.t.y == b.t.y && a.detour == b.detour && a.walkOnly == b.walkOnly;
    private static long PrewarmKey(int2 t, bool detour, bool walkOnly, bool noExplosive = false)
    {
        if (noExplosive) return (((long)t.x << 32) ^ (uint)t.y) ^ NoExplosiveAheadBit;
        long k = ((long)t.x << 32) ^ (uint)t.y;
        return walkOnly ? WalkOnlyKey(k) : detour ? k ^ DetourBit : k;
    }

    private sealed class Preparation : IDisposable
    {
        public readonly World World;
        public readonly Entity Player;
        public readonly string Key;
        public string Trigger;   // D1: a change kept while preparing (AIPrepRestart) puts the latest emergency reason here
        public readonly bool Prefetch, Breach, Combat;
        public bool Emergency;
        public readonly bool Urgent;   // D1: the urgent re-ask for a charge anticipation; no change of danger drops it
        public readonly string NeedReason;
        public int KeptChanges;   // D1: one bit per PrepChange kept (each logged once); any bit asks the next decision at once
        public readonly int GoalRevision, ExecutionRevision;
        public readonly AISkill Running;   // 사실 수정 2026-11-09: the running action the choices are built around ("계속하기", "지금 하는 …과 같음")
        public readonly float Started;
        public readonly BuildContext Context = new BuildContext();
        public readonly Stopwatch Work = new Stopwatch();
        public AIObservation Observation;   // 모드성능 S2: set at the 4th observe stage, with Threats (a reader of one sees both)
        // 모드성능 S2 (설계 3-② 2): start:observe in four frames — 0 memory, 1 the observation, 2 the read window, 3 guidance,
        // threats and the steps; what stage 1 took waits here until stage 3 publishes it
        public int ObserveStage;
        public AIObservation Observed;
        public double ObserveHookMs; public int ObserveGc0, ObserveGc2;
        public readonly HashSet<Entity> Threats = new HashSet<Entity>();
        public List<AICandidate> Candidates;
        public IEnumerator<int> Steps;
        public int Frames;
        public double MaxSliceMs;
        public int SearchCount, CapturedTiles;
        public int WindowR, FarPlans;   // 모드성능 S4: the batch's decision window radius (0: off) and its first legs (PREP window= far=)
        public long Expanded;
        public string Merge = "0/0/0/0";   // mergesearch: AITunnel.PlanBatch.MergeSummary (PREP merge=)
        public float LastProgressLogAt;
        public bool Finished;
        public bool PrefetchCompleted;
        internal bool Disposed;
        internal int LastTickFrame;
        // 3-지연.md: where the time between an answer and the next request goes
        public float AnswerGap = -1f;   // the last answer -> this preparation's start (s); -1 when it did not follow an answer
        public int BudgetWaits;         // frames this preparation waited for the shared frame budget (no step ran)
        public readonly Dictionary<string, double> PhaseMs = new Dictionary<string, double>(StringComparer.Ordinal);
        public int SlowSteps;           // single steps over SlowStepMs (each one is a frame-profiler note)
        public string Phase;   // 모드성능2 R2: the phase its last slice ended in (AIFrameProf.Phase is one for all members: another member's slice set it since)
        public long R2Sig = long.MinValue;   // 모드성능2 R2 검수 M1: R2Sig when its last slice ended at a split point (MinValue: it did not)
        public string R2Next; public int R2Index;   // 모드성능2 R2: the key of the piece after the split point it stands at (phase #n), n since the last plain step
        // 6-끊김수정.md: the single-search routes PlanC computed whole inside one step of the last finished build of this
        // character (one 15-25 ms search each, 3-4 per build in the retest2 run) are searched again here in sliced steps
        // before the candidates; PlanC then takes the finished plan instead of running the same search in one frame.
        public (int2 t, bool detour, bool walkOnly)[] PrewarmTargets;
        public readonly List<(int2 t, bool detour, bool walkOnly)> SyncAsked = new List<(int2, bool, bool)>();
        // 모드성능 S2: also the routes measured ahead (AheadPlan); shared: a shared-tree query (else a single search) — taken
        // only by an ask of the same kind; ahead: measured ahead (else prewarmed)
        public readonly Dictionary<long, (TunnelPlan plan, string why, int red, bool shared, bool ahead)> Prewarmed = new Dictionary<long, (TunnelPlan, string, int, bool, bool)>();
        public int AheadHits, AheadRuns, AheadFailed;   // 모드성능 S2 (PREP ahead=hits/runs)
        public double AheadMs;
        public bool HasPrewarmed(int2 t, bool detour, bool walkOnly, bool noExplosive, bool shared)
            => Prewarmed.TryGetValue(PrewarmKey(t, detour, walkOnly, noExplosive), out var pw) && pw.shared == shared;
        public int PrewarmHits, PrewarmMisses, PrewarmRuns;
        public double PrewarmWorkMs;
        // 모드성능 S0: the whole route searches PlanC ran inside one step of this build, by call site (PREP-MISS, PREP syncMs=),
        // and the largest frame allowance its slices ran under (PREP budget=)
        public readonly AISiteTally Misses = new AISiteTally();
        public double BudgetMs;
        public bool Prewarming;   // the prewarm steps run (모드성능 S1: under the same budget as the others)
        internal AIPrepQueue.Entry Turn;   // 모드성능 S1: this preparation's place in the frame's turns
        public void NoteSyncAsk(int2 t, bool detour, bool walkOnly)
        {
            if (SyncAsked.Count >= MaxAsked) return;
            foreach (var x in SyncAsked) if (SameAsk(x, (t, detour, walkOnly))) return;
            SyncAsked.Add((t, detour, walkOnly));
        }
        // the prewarmed plan for exactly this search, taken out (one use)
        public bool TakePrewarmed(int2 t, bool detour, bool walkOnly, out (TunnelPlan plan, string why, int red, bool shared, bool ahead) pw)
            => TakePrewarmed(t, detour, walkOnly, false, false, out pw);
        public bool TakePrewarmed(int2 t, bool detour, bool walkOnly, bool noExplosive, bool shared, out (TunnelPlan plan, string why, int red, bool shared, bool ahead) pw)
        {
            long pk = PrewarmKey(t, detour, walkOnly, noExplosive);
            if (!Prewarmed.TryGetValue(pk, out pw) || pw.shared != shared) return false;
            Prewarmed.Remove(pk);
            if (pw.ahead) AheadHits++; else PrewarmHits++;
            return true;
        }
        public string Timeline(float now)
        {
            var top = new List<KeyValuePair<string, double>>(PhaseMs);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            var parts = new List<string>();
            for (int i = 0; i < top.Count && i < 5; i++) parts.Add($"{top[i].Key} {top[i].Value:F1}");
            float wall = now - Started;
            return $"timeline[answer->prep {(AnswerGap >= 0f ? $"{AnswerGap * 1000f:F0}ms" : "-")}, prep wall {wall * 1000f:F0}ms, answer->send {(AnswerGap >= 0f ? $"{(AnswerGap + wall) * 1000f:F0}ms" : "-")}, frames {Frames}, budget waits {BudgetWaits}, work {Work.Elapsed.TotalMilliseconds:F1}ms, max step slice {MaxSliceMs:F1}ms, slow steps {SlowSteps}, phases {string.Join(" ", parts)}, planner {(AIPlanner.OnTheWay ? "on-the-way" : "none")}]";
        }
        public Preparation(World world, Entity player, float now, string trigger, bool prefetch, bool emergency, bool breach, string key)
        {
            World = world; Player = player; Started = now; LastProgressLogAt = now; Trigger = trigger; Key = key;
            Prefetch = prefetch; Emergency = emergency; Breach = breach;
            GoalRevision = Revision; ExecutionRevision = S.ExecutionRevision; Combat = _inCombat; NeedReason = _needReason;
            Running = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
            Urgent = S._reqUrgentNext && !prefetch;
            Turn = _prepQueue.Add(Combat, Time.frameCount);
        }
        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            _prepQueue.Remove(Turn);
            Steps?.Dispose();
            Steps = null;
            Context.Plans.Clear();
            Context.PlanToolRed.Clear();
            Prewarmed.Clear();
            if (Context.Batch != null)
            {
                SearchCount = Context.Batch.SearchCount;
                CapturedTiles = Context.Batch.CapturedTileCount;
                WindowR = Context.Batch.WindowRadius; FarPlans = Context.Batch.FarPlans;
                Expanded = Context.Batch.ExpandedTotal;
                Merge = Context.Batch.MergeSummary();
                Context.Batch.Release();   // 할당줄이기 alloc1 (impl-5.md A1·A2): its tile tables and expansions back to their pools
            }
            Context.Batch = null;
            Context.Query = null;
        }
    }

    // The danger check of a live preparation (AIBrain.Loop; AIPrepRestart.Danger: a fight starting or ending, a health drop).
    // 재검수 1b N1: a fight starting or ending (CombatFlip) drops it whatever it has observed so far — also one that got no slice yet,
    // created behind another member's combat preparation (it waits there StarveFrames frames before its first observe stage):
    // nothing done is lost, and before the split the observation ran in the frame the preparation was created. (검수 1 M1 read it
    // from the first observe stage on, which still missed that case for 30 frames.) A health drop needs an observation's health:
    // the one taken at stage 1 (published at stage 3) — healthDropped is false until then (DangerObservation null).
    private static PrepChange DangerChange(Preparation p, bool urgentCharge, bool needBreach, bool inCombat, bool healthDropped, bool needEmergency, bool reasonChanged)
        => AIPrepRestart.Danger(urgentCharge, needBreach, p.Breach, true, p.Combat, inCombat, healthDropped, needEmergency, reasonChanged);
    private static AIObservation DangerObservation(Preparation p) => p.Observation ?? p.Observed;

    private static void CancelPreparation(string why)
    {
        var job = S.Preparation;
        if (job == null) return;
        S.Preparation = null;
        job.Dispose();
        _needCall = true;
        AIPlayerSpikeMod.Log($"BRAIN: preparation cancelled ({why}), frames {job.Frames}, work {job.Work.Elapsed.TotalMilliseconds:F1}ms");
        // scene replay (설계 3판 5절 restart): after the agent's last scene; the next scene starts a new pinned window
        SceneEvent("restart", AIScene.F("why", why), AIScene.F("frames", job.Frames));
    }

    // D1: a change seen while preparing drops the preparation only where AIPrepRestart allows it (none for an urgent
    // re-ask or for the changes of the same fight, at most MaxRestarts others between two requests). Otherwise the
    // preparation goes on: an emergency reason becomes its trigger and the next decision is asked right after this one.
    // True when the preparation was dropped (a later tick starts it again).
    private static bool PrepChanged(PrepChange change, string why, float now)
    {
        var job = S.Preparation;
        if (job == null || change == PrepChange.None) return false;
        if (AIPrepRestart.Restart(change, job.Urgent, job.Combat, S.PrepRestarts))
        {
            if (change != PrepChange.Charge && change != PrepChange.Breach) S.PrepRestarts++;
            CancelPreparation($"{why}: {change}, restarts since the last request {S.PrepRestarts}");
            return true;
        }
        if (S._needEmergency && !job.Prefetch) { job.Trigger = _needReason; job.Emergency = true; }
        _needCall = true;
        int bit = 1 << (int)change;
        if ((job.KeptChanges & bit) == 0)
            AIPlayerSpikeMod.Log($"BRAIN: preparation kept ({why}: {change}; {(job.Urgent ? "urgent re-ask" : job.Combat ? "same fight" : $"{S.PrepRestarts} restarts since the last request")}), frames {job.Frames}, age {now - job.Started:F2}s, trigger '{job.Trigger}'; the next decision follows this one");
        job.KeptChanges |= bit;
        return false;
    }

    private static void StepPreparation(World server, Entity player, float now)
    {
        var job = S.Preparation;
        if (job == null) return;
        job.LastTickFrame = Time.frameCount;
        if (job.World != server || job.Player != player || job.GoalRevision != Revision || job.ExecutionRevision != S.ExecutionRevision)
        { CancelPreparation("world, goal or execution changed"); return; }
        // 사실 수정 2026-11-09 (재실기 #411): another action started while preparing (a held answer applied at the boundary,
        // retreat -> follow): the choices said "계속하기 — 물러나기" while the input said "지금 하는 일: 따라가기 0초째". The
        // build starts again around the new action (an action that only ends keeps the build: a prefetch is made for that).
        var running = AIBody.Current != null && AIBody.Current.Status == SkillStatus.Running ? AIBody.Current : null;
        if (running != null && !ReferenceEquals(running, job.Running))
        { CancelPreparation($"running action changed while preparing: {job.Running?.Key ?? "none"} -> {running.Key}"); return; }
        // 모드성능2 R2 검수 M1: one step of the old code ran in one frame; split, its pieces must read the same combat mode, script in charge and
        // 모드성능2 R2 검수 M1: open lists (R2Sig) — changed between two of its pieces, the build would mix what no old build could: built again
        if (job.R2Sig != long.MinValue && R2Sig(job) != job.R2Sig) { CancelPreparation("combat mode, script in charge or open list changed between two pieces of one step (모드성능2 R2 M1)"); _retryAt = now; return; }   // 모드성능2 R2
        // An AI denied the previous frame gets the first turn this frame. Skip a
        // departed owner after a frame so a stopped/disconnected AI cannot hold the queue.
        // 모드성능 S1: AIPrepQueue — a combat preparation first (its own 2·budget), the others share the budget, the one denied
        // last frame first among them, and one that waited StarveFrames gets half the budget at once
        double budget = PreparationBudgetMs;
        if (!_prepQueue.Allow(job.Turn, Time.frameCount, budget, out double frameLeft, out double sliceCap, out var turnWhy))
        {
            job.BudgetWaits++; AIFrameProf.Budget.Wait(turnWhy == AIPrepQueue.Why.CombatFirst);
            return;
        }
        if (turnWhy == AIPrepQueue.Why.Starved) AIFrameProf.Budget.Starved();
        var slice = Stopwatch.StartNew();
        // scene replay S0 code review F1: the recording's own main-thread work at the observation (the wide capture and the
        // memory hooks) does not count against the preparation budget, so a decision takes the same frames as without it
        // (the frame is longer by that time instead; SCENE-STATS prepTotalMs / hookMs say how much)
        double recordingMs = 0;
        var previous = _building; var previousJob = _buildingJob;
        var previousWindow = AILiveWorld.Active;
        _building = job.Context; _buildingJob = job;
        AILiveWorld.Active = job.Context.World;
        job.Work.Start();
        job.Frames++;
        try
        {
            // 모드성능 S2 (설계 3-② 2): the observation before the build in four frames (each one stage, then the slice ends):
            // 0 AIMemory.Observe, 1 AIObservation.Take, 2 ObserveWindow (the scene record), 3 guidance, threats and the steps.
            // The build's position is the observation's (stage 1); a terrain change between the stages is the validation's.
            bool resumed = job.Steps != null;   // 모드성능2 R2: this slice goes on with the build (not an observe stage)
            bool observeStage = job.Steps == null;
            if (observeStage)
            {
                long ts = Stopwatch.GetTimestamp();
                switch (job.ObserveStage)
                {
                    case 0:
                    {
                        AIFrameProf.Phase = "start:memory";
                        double hook0 = AIWState.HookMs;
                        job.ObserveGc0 = GC.CollectionCount(0); job.ObserveGc2 = GC.CollectionCount(GC.MaxGeneration);
                        try { AIMemory.Observe(server, player, now, true); }
                        catch (Exception e) { AIPlayerSpikeMod.LogError("memory: observe before decision failed", e); }
                        job.ObserveHookMs = AIWState.HookMs - hook0;
                        recordingMs = job.ObserveHookMs;
                        StepTimed(job, "start:memory", ts);
                        break;
                    }
                    case 1:
                        AIFrameProf.Phase = "start:take";
                        job.Observed = AIObservation.Take(server, player, true, AISceneLog.On);   // S0w: with the view grid while scenes are recorded
                        StepTimed(job, "start:take", ts);
                        break;
                    case 2:
                    {
                        AIFrameProf.Phase = "start:window";
                        double hookMs = job.ObserveHookMs;
                        // scene replay S0b (설계 3판 2.4, 결정 5): the read window's snapshot keys are pinned at this observation
                        try { job.Context.World = ObserveWindow(server, player, job.Prefetch, job.Observed.time, job.Observed); }
                        catch (Exception e) { AIPlayerSpikeMod.LogError("window: observe failed", e); }
                        var wide = job.Context.World?.Capture;
                        if (wide != null) wide.HookMs = hookMs;
                        recordingMs = wide?.Ms ?? 0;   // (the hooks' time was left out of stage 0's slice)
                        // re-check N4: counted at every observation, also one whose preparation is cancelled before a send
                        if (AISceneLog.On) AISceneLog.ObservationCost(AIAgent.Cur?.Id, hookMs + recordingMs + (job.Context.World?.SnapMs ?? 0));
                        // S0 formal run: an observation whose recording took more than 5 ms says where (the 62.8 ms max had no detail)
                        double obsMs = hookMs + recordingMs + (job.Context.World?.SnapMs ?? 0);
                        if (AISceneLog.On && obsMs > 5 && ++_slowLogged <= 20)
                            AIPlayerSpikeMod.Log("SCENE-SLOW observation " + AIFmt.F(obsMs, 2) + " ms: snap " + AIFmt.F(job.Context.World?.SnapMs ?? 0, 2)
                                + " state " + AIFmt.F(wide?.StateMs ?? 0, 2) + " mem " + AIFmt.F(wide?.MemMs ?? 0, 2) + " tile " + AIFmt.F(wide?.TileMs ?? 0, 2)
                                + " hooks " + AIFmt.F(hookMs, 2) + " reset " + (wide?.Frame?.Reset == true ? "yes" : "no")
                                + " gc0 +" + (GC.CollectionCount(0) - job.ObserveGc0) + " gcMax +" + (GC.CollectionCount(GC.MaxGeneration) - job.ObserveGc2));
                        StepTimed(job, "start:window", ts);
                        break;
                    }
                    default:
                    {
                        AIFrameProf.Phase = "start:observe";
                        AILiveWorld.Active = job.Context.World;
                        AIGoals.RefreshGuidance(server, player);   // 검수 F3: the current item/menu relation for this judgment
                        foreach (var enemy in job.Observed.enemies)
                            if (enemy.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(enemy.entity)) job.Threats.Add(enemy.entity);
                        job.Observation = job.Observed;
                        bool breach = job.Breach || AIEdge.PlanActive && AIEdge.BreachPending;
                        // 6-끊김수정.md; 검수 S3: the memory of the kind this build will likely be (the combat mode on: trimmed)
                        job.PrewarmTargets = PrewarmFor(S._cmOn && !AITestSwitches.TrimOff, false)?.Stable;
                        job.Steps = PreparationSteps(job, breach).GetEnumerator();
                        StepTimed(job, "start:observe", ts);
                        break;
                    }
                }
                job.ObserveStage++;
                // 검수 1 M4: the last stage only makes the steps (light): the same slice goes on into the build while the
                // allowance lasts (only stages 0-2 end their slice), so the first build step is in the 4th frame, not the 5th
                if (job.Steps != null) observeStage = false;
            }
            // scene replay S0 F1: the recording's own time at the observation is not counted against the budget
            // (모드성능 S1: prewarm steps under the same allowance as the others)
            if (resumed && job.Phase != null) AIFrameProf.Phase = job.Phase;   // 모드성능2 R2: a step is named by its own build's phase
            while (!observeStage && slice.Elapsed.TotalMilliseconds - recordingMs < frameLeft && slice.Elapsed.TotalMilliseconds - recordingMs < sliceCap)
            {
                // 3-지연.md: each step is timed under the phase it started in (a slow one is a frame-profiler note)
                string phase = AIFrameProf.Phase; long t0 = Stopwatch.GetTimestamp();
                bool more = job.Steps.MoveNext();
                bool through = false;   // 모드성능2 R2
                while (more && R2Through(job) && job.Steps.Current == R2Split) { through = true; more = job.Steps.MoveNext(); }   // 모드성능2 R2 검수 M3: the run through is the one step timed below
                StepTimed(job, phase == AIFrameProf.Phase ? phase : phase + ">" + AIFrameProf.Phase, t0);
                if (!through) R2Learn(job.R2Next, (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);   // 모드성능2 R2
                bool atSplit = more && job.Steps.Current == R2Split;   // 모드성능2 R2
                job.R2Index = atSplit ? job.R2Index + 1 : 0; job.R2Next = atSplit ? AIFrameProf.Phase + "#" + job.R2Index : null;   // 모드성능2 R2
                if (atSplit) { double est = R2Estimate(job.R2Next), used = slice.Elapsed.TotalMilliseconds - recordingMs; if (est > 0 && used + est > Math.Min(frameLeft, sliceCap) + R2FitSlackMs) break; }   // 모드성능2 R2: the next piece in the next frame
                if (more) continue;
                // The request still belongs to the original goal/execution. Actual actions
                // retain their existing live target/resource/route checks when selected.
                job.Finished = true;
                RememberPrewarm(job);   // 6-끊김수정.md: targets searched whole in this build and the last one are prewarmed next
                S.Preparation = null;
                job.Dispose();
                BuildFinished();   // N1: the run of failed builds ends (AIBuildFallback)
                break;
            }
        }
        catch (PreparationChanged e)
        {
            CancelPreparation(e.Message);
            _retryAt = now;
        }
        catch (Exception e)
        {
            CancelPreparation("preparation failed");
            ForgetPrewarm();   // 검수 F1: the next build (or the N1 minimal set) runs without prewarm
            AIPlayerSpikeMod.LogError("brain: incremental preparation failed", e);
            _retryAt = now + Settings().waitSeconds;
            BuildFailed(e, now);   // N1: counted; from the 2nd in a row the next build is the minimal set (AIBuildFallback)
        }
        finally
        {
            job.Work.Stop();
            job.Phase = AIFrameProf.Phase;   // 모드성능2 R2
            job.R2Sig = S.Preparation == job && !job.Finished && job.Steps != null && job.Steps.Current == R2Split ? R2Sig(job) : long.MinValue;   // 모드성능2 R2 검수 M1
            _building = previous; _buildingJob = previousJob;
            AILiveWorld.Active = previousWindow;
            double sliceMs = slice.Elapsed.TotalMilliseconds;
            _prepQueue.Used(job.Turn, Time.frameCount, Math.Max(0, sliceMs - recordingMs));
            job.MaxSliceMs = Math.Max(job.MaxSliceMs, sliceMs);
            double cap = job.Combat ? AIPrepBudget.Combat(budget) : budget;
            if (cap > job.BudgetMs) job.BudgetMs = cap;
            AIFrameProf.Budget.Slice(Math.Max(0, sliceMs - recordingMs), cap, job.Combat);
            if (job.Finished || (S.Preparation == job && now - job.LastProgressLogAt >= 2f))
            {
                job.LastProgressLogAt = now;
                if (job.Context.Batch != null)
                {
                    job.SearchCount = job.Context.Batch.SearchCount;
                    job.CapturedTiles = job.Context.Batch.CapturedTileCount;
                    job.WindowR = job.Context.Batch.WindowRadius; job.FarPlans = job.Context.Batch.FarPlans;
                    job.Expanded = job.Context.Batch.ExpandedTotal;
                    job.Merge = job.Context.Batch.MergeSummary();
                }
                AIPlayerSpikeMod.Log($"PREP {(job.Finished ? "finished" : "progress")}: rev={job.GoalRevision} frames={job.Frames} plans={job.Context._nPlans} cached={job.Context._nPlansCached} work={job.Work.Elapsed.TotalMilliseconds:F1}ms maxSlice={job.MaxSliceMs:F2}ms trees={job.SearchCount} expanded={job.Expanded} merge={job.Merge} tiles={job.CapturedTiles} budgetWaits={job.BudgetWaits} slowSteps={job.SlowSteps} prewarm={job.PrewarmHits}/{job.PrewarmRuns}/{job.PrewarmTargets?.Length ?? 0} prewarmWork={job.PrewarmWorkMs:F1}ms unsliced={job.PrewarmMisses} budget={job.BudgetMs:F2}ms window={job.WindowR} far={job.FarPlans} coarseMs=0.0 syncMs={job.Misses.Ms:F1} ahead={job.AheadHits}/{job.AheadRuns} aheadMs={job.AheadMs:F1} aheadFail={job.AheadFailed}{(job.Combat ? " combat" : "")}");   // 재검수 1b N4: ahead searches given up on an exception (PlanC then ran them whole)
                // 모드성능 S0 (설계 3-② 1): the call sites of the whole searches inside a step of this build, once at its end
                if (job.Finished && job.Misses.N > 0) AIPlayerSpikeMod.Log($"PREP-MISS rev={job.GoalRevision} {job.Misses.Line()}");
            }
        }
    }

    // 3-지연.md: one preparation step longer than this is said in the frame profiler (it alone can make a frame long)
    // 모드성능 S0 (설계 3-①): 8 -> 2 ms, so the big steps left inside a 1.25 ms budget (120 Hz) are found by their phase
    private const double SlowStepMs = 2.0;
    private static void StepTimed(Preparation job, string phase, long t0)
    {
        double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
        job.PhaseMs.TryGetValue(phase, out double sum); job.PhaseMs[phase] = sum + ms;
        AIFrameProf.Steps.Add(phase, ms);   // 모드성능2 R0 P7: the step size bands of the BUDGET line
        if (ms < SlowStepMs) return;
        job.SlowSteps++;
        AIFrameProf.Note($"prep step {ms:F1}ms at {phase}");
    }

    private static IEnumerable<int> PreparationSteps(Preparation job, bool breach)
    {
        AIFrameProf.Phase = "capture";
        job.Context.Batch = AITunnel.BeginBatch(job.World, job.Player, job.Observation.pos);
        while (!job.Context.Batch.StepCapture(32)) yield return 1;
        if (job.Context.Batch.Changed) throw new PreparationChanged(job.Context.Batch.Reason);
        yield return R2Split;   // 모드성능2 R2: the capture | the build's head (cands:sync: CandBuild, Prep)
        if (job.PrewarmTargets != null && job.PrewarmTargets.Length > 0)
        {
            AIFrameProf.Phase = "prewarm";
            foreach (var step in PrewarmPlans(job)) yield return step;
        }
        AIFrameProf.Phase = "cands";
        foreach (var step in BuildCandidateSteps(job.World, job.Player, job.Observation, job.Prefetch, breach, value => job.Candidates = value)) yield return step;
        AIFrameProf.Phase = "complete";
        foreach (var step in CompletePreparationSteps(job.World, job.Player, Time.realtimeSinceStartup, job)) yield return step;
    }

    // 6-끊김수정.md: the same single search PlanC would run (BeginSinglePlan with the same detour / walk-only flags, on the
    // same captured batch), stepped 32 units at a time so no frame runs a whole search. Kept aside (not in Plans) until
    // PlanC asks for that target, so the build's plan count and cache reads go exactly as before; unused ones are dropped.
    // 검수 F1: an exception in a prewarm search drops the character's prewarm targets and this prewarm (one log line); the
    // build goes on to the candidates as if nothing was prewarmed. 검수 F2: MaxPrewarm targets, MaxPrewarmWorkMs of search.
    private static IEnumerable<int> PrewarmPlans(Preparation job)
    {
        var batch = job.Context.Batch;
        job.Prewarming = true;
        try
        {
            foreach (var (t, detour, walkOnly) in job.PrewarmTargets)
            {
                if (batch.SearchesReady || job.PrewarmWorkMs >= MaxPrewarmWorkMs) yield break;   // shared trees: PlanC would not search singly
                long pk = PrewarmKey(t, detour, walkOnly), k = walkOnly ? PrewarmKey(t, false, true) : PrewarmKey(t, false, false);
                if (job.Context.Plans.ContainsKey(k) || job.Prewarmed.ContainsKey(pk)) continue;
                AITunnel.PlanJob pj = null; string failed = null; bool done = false;
                long t0 = Stopwatch.GetTimestamp();
                try { pj = walkOnly ? batch.BeginSinglePlan(t, -1, false, false, true) : batch.BeginSinglePlan(t, -1, false, detour); }
                catch (Exception e) { failed = e.GetType().Name + ": " + e.Message; }
                job.PrewarmRuns++;
                while (failed == null)
                {
                    try { done = pj.Step(32); }
                    catch (Exception e) { failed = e.GetType().Name + ": " + e.Message; break; }
                    job.PrewarmWorkMs += (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                    if (done) break;
                    yield return 1;
                    t0 = Stopwatch.GetTimestamp();
                }
                if (failed != null)
                {
                    try { pj?.Abandon(); } catch (Exception) { }
                    job.Prewarmed.Clear();
                    ForgetPrewarm();
                    AIPlayerSpikeMod.Log($"BRAIN: prewarm of ({t.x},{t.y}) failed ({failed}); prewarm targets dropped, the build goes on without them");
                    yield break;
                }
                if (pj.Changed) throw new PreparationChanged(pj.Reason);
                job.Prewarmed[pk] = (pj.Result, pj.Reason, AITunnel.LastToolShortRed, false, false);
                yield return 1;
            }
        }
        finally { job.Prewarming = false; }
    }

    private sealed class PreparationChanged : Exception
    {
        public PreparationChanged(string reason) : base(reason) { }
    }

    private static IEnumerable<int> ValidatePreparation(Preparation job)
    {
        var batch = job.Context.Batch;
        batch.BeginValidation();
        while (!batch.StepValidation(32)) yield return 1;
        if (batch.Changed) throw new PreparationChanged(batch.Reason);
    }

    // The expensive candidate loops warm their route before consuming it. The second
    // call (description / filtering / risk facts) uses the exact same completed plan.
    private static IEnumerable<int> PreparePlan(World server, Entity player, int2 target, bool detour = false)
    {
        if (_building == null) { PlanC(server, player, target, out _, detour); yield break; }
        long key = ((long)target.x << 32) ^ (uint)target.y;
        var plans = _building.Plans;
        if (plans.TryGetValue(key, out var old) && (!detour || old.seen == 1)) { yield return 0; yield break; }
        var batch = _building.Batch;
        // Small queries keep a local search. Once a build requests many distinct routes,
        // finish the two shared trees cooperatively and reuse them for every later target.
        if (batch != null && !batch.SearchesReady && (_building.Plans.Count >= 8 || _building.RouteCountHint >= 8))
            while (!batch.StepSearches(32)) yield return 1;
        // 6-끊김수정.md (검수 S3): the single search below was already run by this build's prewarm — take it (same result)
        var owner = _buildingJob != null && ReferenceEquals(_buildingJob.Context, _building) ? _buildingJob : null;
        if (batch != null && !batch.SearchesReady && owner != null && owner.TakePrewarmed(target, detour, false, out var pw))
        {
            plans[key] = (Time.realtimeSinceStartup, batch.Start, detour ? 1 : 0, pw.plan, pw.why);
            AITunnel.LastToolShortRed = pw.red; _building.PlanToolRed[key] = pw.red;
            _nPlans++;
            yield return 1;
            yield break;
        }
        var job = batch == null ? AITunnel.BeginPlan(server, player, target, -1, false, detour)
            : batch.SearchesReady ? batch.BeginPlan(target, -1, false, detour)
            : batch.BeginSinglePlan(target, -1, false, detour);
        int2 from = batch != null ? batch.Start : AIEdge.StandTile(server, AIBody.Pos(server, player));
        var sw = new Stopwatch();
        while (true)
        {
            sw.Start();
            bool done = job.Step(32);
            sw.Stop();
            if (done) break;
            yield return 1;
        }
        if (job.Changed) throw new PreparationChanged(job.Reason);
        plans[key] = (Time.realtimeSinceStartup, from, detour ? 1 : 0, job.Result, job.Reason);
        _building.PlanToolRed[key] = AITunnel.LastToolShortRed;
        _nPlans++;
        _msPlans += sw.Elapsed.TotalMilliseconds;
        yield return 1;
    }

    // 2026-11-08 검수 F1: the open known route to the target (nothing to mine or break), or null. The dig plan (PlanC) may
    // go through a jar or a root object when that is cheaper than a longer open detour (AIPathBreak); "walls 0" of that
    // plan is then no answer to "is there an open way". The dig plan is read first (the build already has it): with no
    // wall on it, it is the open route; else one walk-only plan (open tiles only) answers.
    internal static TunnelPlan OpenPlanC(World server, Entity player, int2 target, out string why, [CallerFilePath] string callerFile = "", [CallerLineNumber] int callerLine = 0)
    {
        var dig = PlanC(server, player, target, out why, callerFile: callerFile, callerLine: callerLine);
        if (dig == null || dig.Open) return dig;   // 검수 I1: a way that fills water is no open way either
        return PlanC(server, player, target, out why, false, true, callerFile: callerFile, callerLine: callerLine);
    }
    // the dig plan breaks an obstacle while an open known route also reaches the target (검수 F1: the dig options that
    // stood for "no open way" — the old plan had no obstacle to break and so no wall on that route). 검수 작은 것 11
    // (review-smelting.md): not when that open route is much longer than the dig way (AIMoveEstimate.OpenWayFarLonger) —
    // the dig option then stays and says the detour (OpenWayNote).
    internal static bool BreaksBesideOpenWay(World server, Entity player, int2 target, TunnelPlan dig, [CallerFilePath] string callerFile = "", [CallerLineNumber] int callerLine = 0)
    {
        if (dig == null || dig.breaks.Count == 0) return false;
        var open = OpenPlanC(server, player, target, out _, callerFile, callerLine);
        return open != null && !AIMoveEstimate.OpenWayFarLonger(open.path.Count, dig.path.Count, dig.totalHits);
    }
    // The words of a dig option kept beside a much longer open route (검수 작은 것 11); "" when there is no open route.
    internal static string OpenWayNote(World server, Entity player, int2 target, TunnelPlan dig, [CallerFilePath] string callerFile = "", [CallerLineNumber] int callerLine = 0)
    {
        if (dig == null || dig.breaks.Count == 0) return "";
        var open = OpenPlanC(server, player, target, out _, callerFile, callerLine);
        if (open == null || ReferenceEquals(open, dig)) return "";
        return $" 열린 우회로도 있으나 {open.path.Count}칸·약 {AIMoveEstimate.Seconds(open.path.Count):F0}초로 이 길(약 {AIMoveEstimate.Seconds(dig.path.Count, dig.totalHits):F0}초)보다 훨씬 김.";
    }

    // ---- 모드성능 S2 (설계 3-② 1): routes measured ahead
    // A candidate site that asks PlanC (or OpenPlanC) inside a build step ran the search whole in that step when the build had
    // no plan for it (plan.unsliced, one 15-110 ms step). AheadPlan runs exactly the job PlanC would begin for that ask — on the
    // same batch, of the same kind (a single search: plain, detour, walk-only or no-explosive) — in steps of 32 units before
    // the site, and keeps it aside with the prewarmed ones; PlanC then takes it: the same
    // plan, reason and tool-short reduction, and the build's Plans, plan counts and cache reads go as without it (the result
    // enters Plans only through PlanC, at the same point as before). Single searches give the same plan whatever their order
    // and slices (merge-search-tests slice). A shared-tree query is not measured ahead: once the trees are ready it is a short
    // walk back through them, and its facts (tool-short walls / unknown cells seen) count the trees' cells read by the queries
    // before it, so it must run in the build's order. An ask whose kind changed in between (the shared trees started) or that
    // the build already answers is not taken / not measured. A failed or changed ahead search keeps nothing:
    // PlanC then runs it as before (its own failure handling at the site). Outside a build these do nothing.
    // 검수1 L1: an exception inside an ahead search leaves no half-done state for PlanC: the job is abandoned (its batch
    // registration released), a merged expansion it was continuing marks itself Broken and the group starts a new one
    // (AITunnelMerge.Expansion.Step, MergeGroup.Get), and a tile whose read threw was never recorded. So PlanC searches clean:
    // a read that keeps failing throws at PlanC's site exactly as before (the same plans before it, the same exception);
    // one that failed once gives the plan of a run with no failure (merge-search-tests slice, L1).
    private static Preparation AheadOwner() => _building?.Batch != null && _buildingJob != null && ReferenceEquals(_buildingJob.Context, _building) ? _buildingJob : null;
    private static void AheadNormalize(ref bool detour, ref bool walkOnly, bool noExplosive)
    {
        if (walkOnly) detour = false;
        if (noExplosive) { detour = false; walkOnly = false; }
    }
    // the plan PlanC would give this ask now without searching (the build's plans, or one measured ahead / prewarmed of the
    // ask's kind); false: PlanC would search
    internal static bool AheadPeek(int2 target, bool detour, bool walkOnly, bool noExplosive, out TunnelPlan plan)
    {
        plan = null;
        var owner = AheadOwner(); if (owner == null) return false;
        AheadNormalize(ref detour, ref walkOnly, noExplosive);
        long k = ((long)target.x << 32) ^ (uint)target.y;
        long ck = noExplosive ? NoExplosiveKey(k) : walkOnly ? WalkOnlyKey(k) : k;
        if (_building.Plans.TryGetValue(ck, out var c) && (!detour || c.seen == 1)) { plan = c.plan; return true; }
        bool shared = !walkOnly && !noExplosive && _building.Batch.SearchesReady;
        if (owner.Prewarmed.TryGetValue(PrewarmKey(target, detour, walkOnly, noExplosive), out var pw) && pw.shared == shared) { plan = pw.plan; return true; }
        return false;
    }
    internal static IEnumerable<int> AheadPlan(int2 target, bool detour = false, bool walkOnly = false, bool noExplosive = false)
    {
        var owner = AheadOwner(); if (owner == null) yield break;
        var build = _building; var batch = build.Batch;
        AheadNormalize(ref detour, ref walkOnly, noExplosive);
        if (AheadPeek(target, detour, walkOnly, noExplosive, out _)) yield break;   // PlanC answers it without a search
        bool shared = !walkOnly && !noExplosive && batch.SearchesReady;
        if (shared) yield break;   // a shared-tree query runs in the build's order (above)
        AITunnel.PlanJob job = null; bool failed = false, done = false;
        int red0 = AITunnel.LastToolShortRed;
        long t0 = Stopwatch.GetTimestamp();
        try
        {
            job = noExplosive ? batch.BeginSinglePlan(target, -1, false, false, false, true)
                : walkOnly ? batch.BeginSinglePlan(target, -1, false, false, true)
                : batch.BeginSinglePlan(target, -1, false, detour);
        }
        catch (Exception) { failed = true; }
        owner.AheadRuns++;
        while (!failed)
        {
            try { done = job.Step(32); }
            catch (Exception) { failed = true; break; }
            owner.AheadMs += (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            if (done) break;
            yield return 1;
            t0 = Stopwatch.GetTimestamp();
        }
        if (failed || job.Changed)
        {
            if (failed) { try { job?.Abandon(); } catch (Exception) { } }
            owner.AheadFailed++;
            AITunnel.LastToolShortRed = red0;
            yield break;
        }
        // kept only while the build and its kind are the same (a cancelled build drops it with the rest)
        if (ReferenceEquals(_building, build))
            owner.Prewarmed[PrewarmKey(target, detour, walkOnly, noExplosive)] = (job.Result, job.Reason, AITunnel.LastToolShortRed, shared, true);
        AITunnel.LastToolShortRed = red0;   // the ask reads its reduction when PlanC takes the plan
        yield return 1;
    }
    // OpenPlanC's searches: the dig plan, then (when it has a wall) the walk-only plan
    internal static IEnumerable<int> AheadOpen(int2 target)
    {
        foreach (var step in AheadPlan(target)) yield return step;
        if (!AheadPeek(target, false, false, false, out var dig) || dig == null || dig.Open) yield break;   // 검수 I1
        foreach (var step in AheadPlan(target, walkOnly: true)) yield return step;
    }
    // crossfill2 검수5 I1: the retreat option's searches — OpenPlanC's, then the walk-only plan when the open dig plan is a pocket's leg whose old
    // edge leg does not walk open (TunnelPlan.RetreatWalk asks it then; far leg off never)
    internal static IEnumerable<int> AheadRetreat(int2 target)
    {
        foreach (var step in AheadOpen(target)) yield return step;
        if (!AheadPeek(target, false, false, false, out var dig) || dig == null || !dig.Open || !TunnelPlan.RetreatWantsWalk(dig)) yield break;
        foreach (var step in AheadPlan(target, walkOnly: true)) yield return step;
    }
    // BreaksBesideOpenWay / OpenWayNote's search for this dig plan (none when it breaks nothing)
    internal static IEnumerable<int> AheadBesides(int2 target, TunnelPlan dig)
    {
        if (dig == null || dig.breaks.Count == 0) yield break;
        foreach (var step in AheadOpen(target)) yield return step;
    }
    // a step group under a frame-profiler section (each MoveNext timed, not the frames between)
    internal static IEnumerable<int> TimedSteps(IEnumerable<int> steps, string section)
    {
        using (var e = steps.GetEnumerator())
            while (true)
            {
                bool more;
                using (AIFrameProf.S(section)) more = e.MoveNext();
                if (!more) yield break;
                yield return e.Current;
            }
    }


    internal static long WalkOnlyKey(long k) => k ^ unchecked((long)0x4000000000000000L);   // 검수 F1: its own cache slot

    internal static long NoExplosiveKey(long k) => k ^ unchecked((long)0x2000000000000000L);   // 폭발 벽 2차 C4: its own cache slot

    // 모드성능 S0: callerFile / callerLine name the call site of a whole search inside a build (PREP-MISS) or outside one (PLAN-SYNC)
    internal static TunnelPlan PlanC(World server, Entity player, int2 target, out string why, bool detour = false, bool walkOnly = false, bool noExplosive = false,
        [CallerFilePath] string callerFile = "", [CallerLineNumber] int callerLine = 0)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        float now = Time.realtimeSinceStartup;
        int2 me = AIEdge.StandTile(server, AIBody.Pos(server, player));   // 재실측 결함 2
        long k = ((long)target.x << 32) ^ (uint)target.y;
        if (walkOnly) { k = WalkOnlyKey(k); detour = false; }
        if (noExplosive) { k = NoExplosiveKey(k); detour = false; walkOnly = false; }
        var plans = _building != null ? _building.Plans : S._plans;
        TunnelPlan plan;
        // tolerance grows with the route (a 90-tile retreat route is the same route one or two steps later).
        // Out of a fight a plan is kept 5 s (2 s in a fight): with four AIs the peaceful decisions every ~3 s missed the
        // 2 s cache and recomputed 8-10 plans (~16 ms each), 200-250 ms in one frame (2026-11-04 넷이 함께 플레이, Claude
        // gathering TinOre). The walk/dig skill plans its route again when it starts, so a 5 s old count only describes.
        // Chest, base and remembered-station routes (AIBase, craft) also come through here now (they were uncached).
        // A plan that found no way (tool-short walls all round, unseen tiles) searched every known tile in its box
        // (up to 120000 steps, 20-30 ms) and was kept only while the AI stayed within 2 tiles: in a fight Claude moved,
        // and two remembered TinOre spots behind temple walls were searched again on every 0.3 s call (10 plans,
        // 110-190 ms per decision, 2026-11-04 넷이 함께 플레이 2차 t=429-930). "No way" does not change by moving a few
        // tiles: kept 10 s and within an eighth of the distance to the target (at least 6 tiles).
        bool okC = plans.TryGetValue(k, out var c) && (!detour || c.seen == 1);
        if (_building != null && okC)
        {
            _nPlansCached++;
            AITunnel.LastToolShortRed = _building.PlanToolRed.TryGetValue(k, out int red) ? red : c.plan?.toolShortRed ?? 0;
            why = c.why;
            return c.plan;
        }
        if (okC && c.plan == null && now - c.at < 10f && math.cmax(math.abs(c.from - me)) <= math.max(6, (int)(math.distance((float2)me, (float2)target) / 8f)))
        {
            plan = null; why = c.why; _nPlansCached++;
        }
        else if (okC && now - c.at < (_inCombat ? 2f : 5f) &&math.cmax(math.abs(c.from - me)) <= math.max(2, (c.plan != null ? c.plan.path.Count : 0) / 10))
        {
            plan = c.plan; why = c.why; _nPlansCached++;
        }
        else
        {
            if (_building?.Batch != null)
            {
                // 6-끊김수정.md: a single search (no shared trees yet) is remembered for the next build's prewarm, and taken
                // from this build's prewarm when it was searched there (the same search, sliced)
                // 모드성능 S2: or measured ahead in sliced steps before this ask (AheadPlan: the same job of the same kind)
                bool single = walkOnly || noExplosive || !_building.Batch.SearchesReady;
                var owner = _buildingJob != null && ReferenceEquals(_buildingJob.Context, _building) ? _buildingJob : null;
                (TunnelPlan plan, string why, int red, bool shared, bool ahead) pw = default;
                bool took = owner != null && owner.TakePrewarmed(target, detour, walkOnly, noExplosive, !single, out pw);
                // (an ask the build measured ahead is no prewarm target of the next build: it is measured ahead there too)
                if (single && owner != null && !noExplosive && !(took && pw.ahead)) owner.NoteSyncAsk(target, detour, walkOnly);
                if (took)
                {
                    plan = pw.plan; why = pw.why; AITunnel.LastToolShortRed = pw.red;
                }
                else
                {
                    if (single && owner != null) owner.PrewarmMisses++;
                    var batchJob = noExplosive ? _building.Batch.BeginSinglePlan(target, -1, false, false, false, true)
                        : walkOnly ? _building.Batch.BeginSinglePlan(target, -1, false, false, true)
                        : _building.Batch.SearchesReady
                        ? _building.Batch.BeginPlan(target, -1, false, detour)
                        : _building.Batch.BeginSinglePlan(target, -1, false, detour);
                    long u0 = Stopwatch.GetTimestamp();
                    using (AIFrameProf.S("plan.unsliced")) batchJob.RunUntilDone();   // 3-지연.md: a whole route search inside one preparation step
                    owner?.Misses.Add(AISiteTally.SiteOf(callerFile, callerLine), (Stopwatch.GetTimestamp() - u0) * 1000.0 / Stopwatch.Frequency);   // 모드성능 S0: PREP-MISS
                    if (batchJob.Changed) throw new PreparationChanged(batchJob.Reason);
                    plan = batchJob.Result;
                    why = batchJob.Reason;
                }
            }
            else plan = AITunnel.Plan(server, player, target, out why, -1, false, detour, walkOnly, noExplosive, callerFile: callerFile, callerLine: callerLine);
            if (_building == null) PrunePlans(plans);
            plans[k] = (now, me, detour ? 1 : 0, plan, why);
            if (_building != null) _building.PlanToolRed[k] = AITunnel.LastToolShortRed;
            _nPlans++;
        }
        _msPlans += sw.Elapsed.TotalMilliseconds;
        return plan;
    }

    // Long-lived hints use bounded oldest-entry eviction rather than flushing every
    // useful plan at once. Build-local results have the lifetime of that preparation.
    private static void PrunePlans(Dictionary<long, (float at, int2 from, int seen, TunnelPlan plan, string why)> plans)
    {
        if (plans.Count < 256) return;
        long oldest = 0; float at = float.MaxValue;
        foreach (var pair in plans) if (pair.Value.at < at) { at = pair.Value.at; oldest = pair.Key; }
        plans.Remove(oldest);
    }
}
