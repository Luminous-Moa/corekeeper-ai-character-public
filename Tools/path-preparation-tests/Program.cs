using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// The scheduler passes the current build's chest observations to the decision code.
public sealed class ChestBlocks { }

public static class Program
{
    private static int failures, checks;
    internal static void Check(bool ok, string message)
    {
        checks++; if (!ok) failures++;
        Console.WriteLine($"[{(ok ? "OK" : "FAIL")}] {message}");
    }
    public static int Main()
    {
        AIBrain.RunSchedulerChecks();
        Check(PlanBatchReleases(out string rel), rel);   // alloc1: the batch is given back when its preparation is disposed
        FrameProfChecks();   // 모드성능2 R0: the sections' bytes and their 30 s window (the real AIFrameProf)
        Console.WriteLine(failures == 0 ? $"ALL SCHEDULER CHECKS OK ({checks})" : $"FAILED {failures} of {checks}");
        return failures;
    }

    // 모드성능2 R0 (design-2.md 4절 R0 "구역 중첩 합"): nested sections are inclusive in ms and in bytes (the outer holds the inner's
    // allocation), the SECTIONS line names both with the counter picked (on .NET the main thread's own: thread), GCSTAT is written
    static bool PlanBatchReleases(out string msg)
    {
        int r = AITunnel.PlanBatch.Releases, d = AITunnel.PlanBatch.DoubleReleases, a = AITunnel.PlanBatch.ReadAfterRelease;
        msg = $"alloc1 A1: the disposed preparations gave their batches back {r} times, twice 0 ({d}), the PREP counts read before it (after: {a})";
        return r > 0 && d == 0 && a == 0;
    }

    static void FrameProfChecks()
    {
        bool ok = false; string line = "", gc = "";
        for (int attempt = 0; attempt < 3 && !ok; attempt++)
        {
            Time.frameCount++; AIFrameProf.FrameEnd(Time.realtimeSinceStartup, 8f);
            AIFrameProf.SectionsLineAndReset(30); AIFrameProf.GcLineAndReset(30);
            int g = GC.CollectionCount(0);
            using (AIFrameProf.S("t.outer"))
            {
                var a = new byte[20000];
                using (AIFrameProf.S("t.inner")) { var b = new byte[50000]; GC.KeepAlive(b); }
                GC.KeepAlive(a);
            }
            Time.frameCount++; Time.realtimeSinceStartup += .008f; AIFrameProf.FrameEnd(Time.realtimeSinceStartup, 8f);
            line = AIFrameProf.SectionsLineAndReset(30); gc = AIFrameProf.GcLineAndReset(30);
            if (GC.CollectionCount(0) != g) continue;   // a collection inside makes the bytes not countable (AIAllocMeter.Delta): again
            var mo = System.Text.RegularExpressions.Regex.Match(line, @"t\.outer ([\d.]+)MB"); var mi = System.Text.RegularExpressions.Regex.Match(line, @"t\.inner ([\d.]+)MB");
            var to = System.Text.RegularExpressions.Regex.Match(line, @"t\.outer ([\d.]+)\(n 1"); var ti = System.Text.RegularExpressions.Regex.Match(line, @"t\.inner ([\d.]+)\(n 1");
            ok = mo.Success && mi.Success && to.Success && ti.Success && double.Parse(mi.Groups[1].Value) >= 0.04 && double.Parse(mo.Groups[1].Value) >= double.Parse(mi.Groups[1].Value) + 0.01
                && double.Parse(to.Groups[1].Value) >= double.Parse(ti.Groups[1].Value) && line.EndsWith("(thread)") && AIFrameProf.AllocSource == "thread" && gc.StartsWith("GCSTAT 30s: n=");
        }
        Check(ok, $"R0 sections: nested scopes are inclusive in ms and bytes (inner 50000 B, outer 20000 B more), counter {AIFrameProf.AllocSource}: {line} / {gc}");
        // the ALLOC line, only with the switch: a parent's own bytes are without both children, a grandchild counts once
        bool offNull = AIFrameProf.AllocLine(30) == null, okA = false; string al = "";
        var was = AIFrameProf.ScopeHeapCheck; AIFrameProf.ScopeHeapCheck = () => true; AIFrameProf.PickAlloc(true);
        for (int attempt = 0; attempt < 3 && !okA; attempt++)
        {
            Time.frameCount++; AIFrameProf.FrameEnd(Time.realtimeSinceStartup, 8f); AIFrameProf.SectionsLineAndReset(30);
            GC.Collect();
            using (AIFrameProf.S("a.root"))
            {
                using (AIFrameProf.S("a.one")) { GC.KeepAlive(new byte[52429]); using (AIFrameProf.S("a.deep")) GC.KeepAlive(new byte[104858]); }
                using (AIFrameProf.S("a.two")) GC.KeepAlive(new byte[157286]);
                GC.KeepAlive(new byte[209715]);
            }
            Time.frameCount++; AIFrameProf.FrameEnd(Time.realtimeSinceStartup, 8f);
            al = AIFrameProf.AllocLine(30) ?? "null"; AIFrameProf.SectionsLineAndReset(30);
            okA = al == "ALLOC 30s: mod=0.50MB | self/all: a.root 0.20/0.50(n 1), a.two 0.15/0.15(n 1), a.deep 0.10/0.10(n 1), a.one 0.05/0.15(n 1) (thread)";
        }
        AIFrameProf.ScopeHeapCheck = was; AIFrameProf.PickAlloc(true);
        Check(offNull && okA && !AIFrameProf.AllocDetail, $"J1 ALLOC line: off without the switch; own bytes without the nested sections, the sum counts each byte once: {al}");
    }
}

// This partial supplies the surrounding game dependencies. Scheduling, context switching, cancellation,
// disposal, completion ordering and the global stopwatch budget execute from AIBrain.Preparation.cs.
internal static class AICombatChoices
{
    internal static bool On => AIBrain.CmOnStub;
}

public static partial class AIBrain
{
    private sealed class State
    {
        public Preparation Preparation;
        public readonly Dictionary<long, (float at, int2 from, TunnelPlan plan, string why, int mapRev)> _plans = new Dictionary<long, (float, int2, TunnelPlan, string, int)>();
        public readonly Dictionary<long, bool> _planUnseen = new Dictionary<long, bool>();
        public int Revision = 1, ExecutionRevision = 1, Moves, Completions, Disposals;
        public bool NeedCall, Throw, ThrowPrepChanged, ChangeTerrain, ContextCorrect = true;
        // 6-끊김수정.md: targets the candidate step plans synchronously (PlanC inside one step), and what PlanC returned
        public List<int2> SyncTargets;
        public List<(int2 t, bool walkOnly)> SyncAsks;   // flags per ask (walk-only)
        public bool WarmFirst;   // the candidate step warms each target with PreparePlan before PlanC (as the real loops do)
        public int WarmCalls;    // searches PreparePlan ran
        public readonly List<(int path, string why, int callsDuring, int plansAfter, int nPlansAfter)> SyncSeen = new List<(int, string, int, int, int)>();
        public bool _needEmergency;
        public int _issueSeq;
        public int PrepRestarts;                       // D1: preparations dropped since the last pick
        public int BuildFails, BuildDone;              // N1: the calls of the fallback hooks (real ones in AIBrain.Loop.cs)
        public int Windows;                            // scene replay S0b: windows observed (one per started preparation)
        public bool _cmOn;   // R2Through reads the live combat mode even on a field preparation.
        public double UnitMs = 5.0; public int Units = 2;   // 모드성능 S1: the candidate step's units (ms each, how many)
        // 모드성능 S2: each ask measured ahead (AheadPlan) before PlanC; the shared trees started between the two; no-explosive
        // asks; an OpenPlanC ask measured with AheadOpen
        public bool AheadFirst, FlipTreesAfterAhead, TreesFirst; public List<int2> NoExpTargets, OpenTargets;
        public readonly List<int> MoveFrames = new List<int>();   // 모드성능 S1: the frame of each unit
        // 모드성능2 R2: each unit as Pieces pieces with an R2Split between them (the unit's work cut into equal parts), the frame of each piece,
        // and a phase per unit named by this state (each member's step names must be its own)
        public int Pieces = 1; public bool NamePhases; public readonly List<(int unit, int frame)> PieceFrames = new List<(int, int)>();
        public long Sig; public readonly List<(int unit, long sig)> PieceSigs = new List<(int, long)>();   // 모드성능2 R2 검수 M1: what R2Sig reads (the mode, the lists, the scripts), as each piece saw it
        public readonly int Id;
        public State(int id) { Id = id; }
    }
    private sealed class BuildContext
    {
        public AITunnel.PlanBatch Batch;
        public int _nPlans, _nPlansCached, RouteCountHint;
        public object Query;
        public readonly Dictionary<long, (float at, int2 from, TunnelPlan plan, string why, int mapRev)> Plans = new Dictionary<long, (float, int2, TunnelPlan, string, int)>();
        public readonly Dictionary<long, int> PlanToolRed = new Dictionary<long, int>();
        public readonly Dictionary<long, AITunnelSearch.PlanBlockKind> PlanBlock = new Dictionary<long, AITunnelSearch.PlanBlockKind>();
        public readonly Dictionary<long, bool> PlanUnseen = new Dictionary<long, bool>();
        public AILiveWorld World;   // scene replay S0b: the read window (the real one is captured at the observation)
    }
    // scene replay S0b: the real one captures the read window at the observation (AIBrain.Window.cs)
    private static AILiveWorld ObserveWindow(World world, Entity player, float tObs, AIObservation o = null) { S.Windows++; return new AILiveWorld(); }
    private sealed class Options { public float waitSeconds = 2f, combatRange = 8f; }
    private static State S;
    internal static bool ChangeTerrainAtCapture => S.ChangeTerrain;
    internal static bool CmOnStub => S != null && S._cmOn;
    private static int Revision => S.Revision;
    private static bool _needCall { get => S.NeedCall; set => S.NeedCall = value; }
    private static bool _inCombat = false;
    private static string _needReason = "test";
    private static float _retryAt;
    private static int _nPlans, _nPlansCached;
    private static double _msPlans;
    private static BuildContext _building;
    private static Options Settings() => new Options();
    private static void BuildFailed(World server, Entity player, Exception e) { S.BuildFails++; }
    private static void BuildFinished() { S.BuildDone++; }
    internal static bool IsDestApproachWorkSkill(AISkill skill) => false;
    private static void WorkUnit()
    {
        // Deliberately exceed one scheduler allowance so each call must yield before the next unit.
        // A real Step cannot be interrupted mid-callback either; this also exposes that boundary.
        var work = Stopwatch.StartNew();
        double ms = S != null ? S.UnitMs : 5.0;
        while (work.Elapsed.TotalMilliseconds < ms) { }
    }
    private static long R2Sig(Preparation job) => S.Sig;   // 모드성능2 R2 검수 M1: the real one reads the combat mode, the open lists and the scripts in charge (AIBrain.Loop.cs)
    private static void WorkMs(double ms) { var work = Stopwatch.StartNew(); while (work.Elapsed.TotalMilliseconds < ms) { } }
    private static IEnumerable<int> BuildCandidateSteps(World world, Entity player, AIObservation observation,
        bool breach, Action<List<AICandidate>> accept)
    {
        var owner = S;
        var context = _building;
        try
        {
            var asks = owner.SyncAsks ?? owner.SyncTargets?.ConvertAll(t => (t, false));
            if (owner.TreesFirst) context.Batch.SearchesReady = true;
            if (asks != null)
            {
                foreach (var (t, walkOnly) in asks)
                {
                    if (owner.WarmFirst && !walkOnly)
                    {
                        int w0 = AITunnel.Calls;
                        foreach (var unit in PreparePlan(world, player, t)) yield return unit;
                        owner.WarmCalls += AITunnel.Calls - w0;
                    }
                    if (owner.AheadFirst) foreach (var unit in AheadPlan(t, walkOnly)) yield return unit;
                    if (owner.FlipTreesAfterAhead) context.Batch.SearchesReady = true;
                    int before = AITunnel.Calls;
                    var plan = PlanC(world, player, t, out string why, walkOnly);
                    owner.SyncSeen.Add((plan == null ? -1 : plan.walkOnly ? 1000 + plan.path.Count : plan.path.Count, why, AITunnel.Calls - before, context.Plans.Count, _nPlans));
                }
            }
            if (owner.NoExpTargets != null)
                foreach (var t in owner.NoExpTargets)
                {
                    if (owner.AheadFirst) foreach (var unit in AheadPlan(t, noExplosive: true)) yield return unit;
                    int before = AITunnel.Calls;
                    var plan = PlanC(world, player, t, out string why, noExplosive: true);
                    owner.SyncSeen.Add((plan == null ? -1 : plan.path.Count, why, AITunnel.Calls - before, context.Plans.Count, _nPlans));
                }
            if (owner.OpenTargets != null)
            {
                foreach (var t in owner.OpenTargets)
                {
                    if (owner.AheadFirst) foreach (var unit in AheadOpen(t)) yield return unit;
                    int before = AITunnel.Calls;
                    var plan = OpenPlanC(world, player, t, out string why);
                    owner.SyncSeen.Add((plan == null ? -1 : plan.walkOnly ? 1000 + plan.path.Count : plan.path.Count, why, AITunnel.Calls - before, context.Plans.Count, _nPlans));
                }
            }
            for (int i = 0; i < owner.Units; i++)
            {
                if (owner.ThrowPrepChanged) throw new PreparationChanged("dest approach reentry exhausted");
                if (owner.Throw) throw new InvalidOperationException("injected candidate failure");
                owner.ContextCorrect &= ReferenceEquals(owner, S) && ReferenceEquals(context, _building);
                owner.ContextCorrect &= context.Plans.Count == 0 || context.Plans.ContainsKey(owner.Id);
                context.Plans[owner.Id] = (0, default, new TunnelPlan(), "owner " + owner.Id, AITravel.MapRev);
                owner.Moves++; owner.MoveFrames.Add(Time.frameCount);
                if (owner.NamePhases) AIFrameProf.Phase = "fake:" + owner.Id + ":" + i;
                if (owner.Pieces <= 1) WorkUnit();
                else for (int p = 0; p < owner.Pieces; p++)
                {
                    owner.PieceFrames.Add((i, Time.frameCount)); owner.PieceSigs.Add((i, owner.Sig)); WorkMs(owner.UnitMs / owner.Pieces);
                    if (p < owner.Pieces - 1) { owner.ContextCorrect &= ReferenceEquals(owner, S) && ReferenceEquals(context, _building); yield return R2Split; }
                }
                yield return 1;
            }
            accept(new List<AICandidate> { new AICandidate() });
        }
        finally { owner.Disposals++; }
    }
    private static IEnumerable<int> CompletePreparationSteps(World world, Entity player, float now, Preparation job)
    {
        Program.Check(job.Candidates != null && S.Moves == S.Units && ReferenceEquals(_building, job.Context),
            "completion runs after candidate generation in its own build context");
        WorkUnit(); yield return 1;
        S.Completions++;
    }

    private static Preparation Begin(State state, World world, Entity player)
    {
        S = state;
        return state.Preparation = new Preparation(world, player, Time.realtimeSinceStartup, "test", false, false);
    }
    private static void Tick(State state, World world, Entity player, bool newFrame = true)
    {
        if (newFrame) { Time.frameCount++; Time.realtimeSinceStartup += .016f; }
        S = state;
        StepPreparation(world, player, Time.realtimeSinceStartup);
    }
    public static void RunSchedulerChecks()
    {
        var world = new World(); var player = new Entity(1);
        _building = new BuildContext(); var outer = _building;
        // Warm JIT/initialization so budget checks below test actual work rather than compilation startup.
        var warm = new State(99); Begin(warm, world, player);
        while (warm.Preparation != null) Tick(warm, world, player);
        var a = new State(1); var b = new State(2);
        var ja = Begin(a, world, player); var jb = Begin(b, world, new Entity(2));
        while (a.Moves == 0) Tick(a, world, player);
        int aMoves = a.Moves;
        Tick(b, world, new Entity(2), false);
        Program.Check(b.Moves == 0 && jb.Frames == 0 && aMoves == 1, "two AIs share one frame allowance; second AI cannot claim a fresh budget");
        Program.Check(ReferenceEquals(outer, _building), "previous build context restored after yielding");
        // 모드성능 S2: the observation takes four frames (one stage each), then the next frame's slice reaches the first unit
        for (int i = 0; i < 5 && b.Moves == 0; i++) Tick(b, world, new Entity(2));
        Program.Check(b.Moves == 1 && a.Moves == 1 && ja.Context.Plans.ContainsKey(1) && jb.Context.Plans.ContainsKey(2),
            "next frames resume second AI with its own context and progress");
        while (a.Preparation != null || b.Preparation != null)
        {
            if (a.Preparation != null) Tick(a, world, player);
            if (b.Preparation != null) Tick(b, world, new Entity(2));
        }
        Program.Check(a.ContextCorrect && b.ContextCorrect && a.Completions == 1 && b.Completions == 1 && a.Moves == 2 && b.Moves == 2,
            "interleaved jobs complete once without losing or mixing work");
        Program.Check(a.Disposals == 1 && b.Disposals == 1 && ja.Context.Plans.Count == 0 && jb.Context.Plans.Count == 0,
            "completed iterators disposed and build-local plans released");

        var fixedA = new State(51); var fixedB = new State(52);
        Begin(fixedA, world, player); Begin(fixedB, world, new Entity(2));
        for (int frame = 0; frame < 12; frame++)   // 모드성능 S2: 8 frames as before + the 4 observe stages (both in the same frames)
        {
            Tick(fixedA, world, player);
            Tick(fixedB, world, new Entity(2), false);
        }
        Program.Check(fixedA.Completions == 1 && fixedB.Completions == 1 && fixedA.Moves == 2 && fixedB.Moves == 2,
            "fixed a-then-b frame order gives both AIs progress despite indivisible 5ms units");

        foreach (string change in new[] { "world", "player", "goal", "execution" })
        {
            var state = new State(10); var job = Begin(state, world, player);
            while (state.Moves == 0) Tick(state, world, player);
            int before = state.Moves;
            if (change == "goal") state.Revision++;
            if (change == "execution") state.ExecutionRevision++;
            Tick(state, change == "world" ? new World() : world, change == "player" ? new Entity(100) : player, false);
            Program.Check(state.Preparation == null && state.NeedCall && state.Moves == before && state.Completions == 0 && state.Disposals == 1 && job.Context.Plans.Count == 0,
                change + " change cancels before advancing even when frame budget is already exhausted");
            Program.Check(ReferenceEquals(outer, _building), change + " cancellation preserves outer context");
        }

        int released = AITunnel.PlanBatch.Releases;
        var changedTerrain = new State(61) { ChangeTerrain = true }; Begin(changedTerrain, world, player);
        while (changedTerrain.Preparation != null) Tick(changedTerrain, world, player);
        Program.Check(changedTerrain.Completions == 0 && changedTerrain.NeedCall && changedTerrain.Moves == 0 && changedTerrain.BuildFails == 0 && AITunnel.PlanBatch.Releases == released + 1,
            "changed terrain at capture cancels preparation and releases the batch before generating any candidates");

        var broken = new State(30) { Throw = true }; Begin(broken, world, player);
        while (broken.Preparation != null) Tick(broken, world, player);
        Program.Check(broken.NeedCall && broken.Disposals == 1 && broken.Completions == 0 && _retryAt >= Time.realtimeSinceStartup + Settings().waitSeconds && ReferenceEquals(outer, _building),
            "candidate exception disposes job, restores context and schedules retry without completion");
        Program.Check(AIPlayerSpikeMod.Errors == 1, "injected failure is reported exactly once");
        Program.Check(broken.BuildFails == 1 && broken.BuildDone == 0, "N1: a failed build is counted once for the fallback (AIBuildFallback), not as a finished one");
        Program.Check(a.BuildFails == 0 && a.BuildDone == 1 && fixedA.BuildDone == 1, "N1: a finished preparation ends the run of failed builds");
        foreach (int targets in new[] { 357, 2179 })
        {
            S = new State(80);
            _building = new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) };
            AITunnel.Calls = 0; _nPlans = 0; _nPlansCached = 0;
            for (int i = 0; i < targets; i++)
            {
                var target = new int2(i, i % 41);
                foreach (var unit in PreparePlan(world, player, target)) { Time.realtimeSinceStartup += .016f; }
                PlanC(world, player, target, out _);
            }
            int afterGeneration = AITunnel.Calls;
            Time.realtimeSinceStartup += 60f;
            int revisit = targets == 357 ? 350 : targets;
            for (int i = 0; i < revisit; i++) PlanC(world, player, new int2(i, i % 41), out _);
            Program.Check(afterGeneration == targets && AITunnel.Calls == targets && _nPlans == targets && _building.Plans.Count == targets,
                $"production PreparePlan→PlanC keeps {targets} routes through TTL and {revisit} annotation requests without recomputation");
            Console.WriteLine($"CACHE targets={targets} annotation={revisit} actualPlans={AITunnel.Calls} cacheReads={_nPlansCached}");
            _building = outer;
        }
        BudgetChecks(world, player);
        ObserveStageChecks(world, player);
        DangerDuringObserveChecks(world, player);
        QueueReviewChecks(world, player);
        StarveShareChecks(world, player);
        PrewarmChecks(world, player);
        AheadChecks(world, player);
        OpenRouteChecks(world, player, outer);
        PolicyCacheChecks(world, player, outer);
        PlanCUnseenNonPollutionChecks(world, player, outer);
        Delta1R2AndN1Checks(world, player, outer);
        R2Checks(world, player);   // 모드성능2 R2
        MaterialCacheChecks(world, player, outer);
        Console.WriteLine("Production scheduler source: Assets/AIPlayerSpike/Scripts/AIBrain.Preparation.cs (direct Compile link)");
    }

    // 모드성능 S1 (설계 3-①, 4-2 6): the budget follows the frame period (0.15·T in 0.8..3.0 ms), prewarm steps take the same
    // budget (no 8 ms), a combat preparation goes first with 2·budget while the others wait, and one that waited 30 frames
    // gets half the budget. Units are busy waits: on a loaded machine a unit only takes longer, so "at most N units in a
    // frame" holds whatever the load.
    private static int MostSplitPiecesInAFrame(State st) { var n = new Dictionary<(int, int), int>(); int most = 0; foreach (var p in st.PieceFrames) { n.TryGetValue((p.frame, p.unit), out int c); n[(p.frame, p.unit)] = ++c; most = Math.Max(most, c); } return most; }   // pieces of one unit (split points between them) in one frame
    private static int MostPiecesInAFrame(State st) { var n = new Dictionary<int, int>(); int most = 0; foreach (var p in st.PieceFrames) { n.TryGetValue(p.frame, out int c); n[p.frame] = ++c; most = Math.Max(most, c); } return most; }
    private static int MostUnitsInAFrame(State st) { var n = new Dictionary<int, int>(); int most = 0; foreach (int f in st.MoveFrames) { n.TryGetValue(f, out int c); n[f] = ++c; most = Math.Max(most, c); } return most; }
    private static void Period(float ms) { AIFrameProf.Period.Clear(); for (int i = 0; i < AIFramePeriod.Frames; i++) AIFrameProf.Period.Add(ms); }
    private static void TickBoth(State a, Entity pa, State b, Entity pb, World world)
    {
        Time.frameCount++; Time.realtimeSinceStartup += .008f;
        if (a.Preparation != null) Tick(a, world, pa, false);
        if (b.Preparation != null) Tick(b, world, pb, false);
    }
    // 모드성능 S2 (설계 3-② 2): start:observe in four frames — memory, the observation, the read window, then guidance /
    // threats / the steps; the observation is published with its threats (a reader of Observation sees both)
    private static void ObserveStageChecks(World world, Entity player)
    {
        var st = new State(301);
        var job = Begin(st, world, player);
        int w0 = st.Windows;
        var seen = new List<(bool obs, int windows, bool steps, int stage)>();
        for (int i = 0; i < 4; i++) { Tick(st, world, player); seen.Add((job.Observation != null, st.Windows - w0, job.Steps != null, job.ObserveStage)); }
        bool order = !seen[0].obs && !seen[1].obs && !seen[2].obs && seen[3].obs
            && seen[0].windows == 0 && seen[1].windows == 0 && seen[2].windows == 1 && seen[3].windows == 1
            && !seen[2].steps && seen[3].steps && seen[3].stage == 4 && st.Moves == 1 && job.Frames == 4;   // 검수 1 M4: the 4th frame goes on into the build
        Program.Check(order && job.PhaseMs.ContainsKey("start:memory") && job.PhaseMs.ContainsKey("start:take") && job.PhaseMs.ContainsKey("start:window") && job.PhaseMs.ContainsKey("start:observe"),
            "S2 observe: four frames, one stage each (memory, observation, window, then threats / steps); stages 0-2 end their slice, the 4th goes on into the build in the same slice (검수 1 M4)");
        while (st.Preparation != null) Tick(st, world, player);
        Program.Check(st.Completions == 1, "S2 observe: the split preparation completes");
    }

    // 검수 1 M1: a fight starting while a field preparation is in its observe stages (another member's combat preparation alive,
    // so the field one waits there) is a CombatFlip on the next tick and drops the preparation, as before the split; the
    // health drop reads the stage-1 observation
    private static void DangerDuringObserveChecks(World world, Entity player)
    {
        var field = new State(501) { UnitMs = 0.3, Units = 4 };
        var jf = Begin(field, world, player);
        Tick(field, world, player);   // stage 0 (memory) ran
        var fight = new State(502) { UnitMs = 0.3, Units = 400 };
        _inCombat = true; var jc = Begin(fight, world, new Entity(2)); _inCombat = false;
        Tick(fight, world, new Entity(2));
        bool stuck = jf.ObserveStage == 1 && jf.Observation == null;
        // the field member's next tick: its own fight started (_inCombat on) — what AIBrain.Loop asks before stepping
        S = field;
        var change = DangerChange(jf, false, true, false, false, false);
        bool oldWouldMiss = AIPrepRestart.Danger(false, jf.Breach, jf.Observation != null, jf.Combat, true, false, false, false) == PrepChange.None;
        bool dropped = PrepChanged(change, "test: fight started while observing", Time.realtimeSinceStartup);
        Program.Check(stuck && oldWouldMiss && change == PrepChange.CombatFlip && dropped && field.Preparation == null && field.NeedCall,
            "M1: a fight starting during the observe stages (stage 1, behind another member's combat preparation) is a CombatFlip on the next tick and drops the preparation (the published-observation reading saw nothing)");
        S = fight; while (fight.Preparation != null) Tick(fight, world, new Entity(2));
        // the health of the stage-1 observation, before it is published at stage 3
        var h = new State(503) { UnitMs = 0.3, Units = 2 };
        var jh = Begin(h, world, player);
        Tick(h, world, player); Tick(h, world, player);   // stages 0 and 1
        Program.Check(jh.ObserveStage == 2 && jh.Observation == null && ReferenceEquals(DangerObservation(jh), jh.Observed) && jh.Observed != null,
            "M1: between stage 1 and 3 the danger check reads the observation taken at stage 1 (its health)");
        while (h.Preparation != null) Tick(h, world, player);
        // 재검수 1b N1: the order of the report — another member's combat preparation exists first, then a field preparation is created
        // (its first ask is denied: CombatFirst, so not even stage 0 runs), then the field member's fight starts on the next tick
        var fight2 = new State(511) { UnitMs = 0.3, Units = 400 };
        _inCombat = true; Begin(fight2, world, new Entity(2)); _inCombat = false;
        Tick(fight2, world, new Entity(2));
        var field2 = new State(512) { UnitMs = 0.3, Units = 4 };
        var jn = Begin(field2, world, player);
        Tick(field2, world, player, false);   // the frame it was made in (AIBrain.BeginPreparation steps it at once): denied behind the combat preparation
        Tick(fight2, world, new Entity(2));
        bool none = jn.ObserveStage == 0 && jn.Observation == null && jn.Frames == 0 && jn.BudgetWaits >= 1;
        bool m1Missed = AIPrepRestart.Danger(false, jn.Breach, jn.ObserveStage > 0 || jn.Observation != null, jn.Combat, true, false, false, false) == PrepChange.None;   // 검수 1 M1's reading
        S = field2;
        var n1 = DangerChange(jn, false, true, DangerObservation(jn) != null, false, false);
        bool n1Dropped = PrepChanged(n1, "test: fight started before the first observe stage", Time.realtimeSinceStartup);
        Program.Check(none && m1Missed && n1 == PrepChange.CombatFlip && n1Dropped && field2.Preparation == null && field2.NeedCall && DangerObservation(jn) == null,
            "재검수 1b N1: a field preparation made while another member's combat preparation runs (no observe stage yet) — the member's fight starting on the next tick is a CombatFlip and drops it (검수 1 M1's reading saw nothing for 30 frames); no health drop without an observation");
        S = fight2; while (fight2.Preparation != null) Tick(fight2, world, new Entity(2));
    }

    // 검수 1 M2: two members in a fight — their combat preparations take turns when one's steps use up the combat pool
    // (3 ms units > 2.5 ms at 120 Hz); the one that ticks second is not held until the first is done
    // 검수 1 M3: a field member behind a long fight waits StarveFrames frames, then gets half the budget every frame (not one
    // slice per 30 frames) and its preparation completes while the fight's preparation still runs
    private static void QueueReviewChecks(World world, Entity player)
    {
        Period(1000f / 120);
        var a = new State(601) { UnitMs = 3.0, Units = 6 };
        var b = new State(602) { UnitMs = 3.0, Units = 6 };
        _inCombat = true; Begin(a, world, player); Begin(b, world, new Entity(2)); _inCombat = false;
        int frames = 0, worstGap = 0, aDoneFrame = -1;
        while ((a.Preparation != null || b.Preparation != null) && frames++ < 400)
        {
            TickBoth(a, player, b, new Entity(2), world);
            if (aDoneFrame < 0 && a.Preparation == null) aDoneFrame = Time.frameCount;
        }
        for (int i = 1; i < b.MoveFrames.Count; i++) worstGap = Math.Max(worstGap, b.MoveFrames[i] - b.MoveFrames[i - 1]);
        bool bDuring = b.MoveFrames.Count > 0 && aDoneFrame > 0 && b.MoveFrames[0] < aDoneFrame;
        Program.Check(a.Completions == 1 && b.Completions == 1 && bDuring && worstGap <= 2,
            $"M2: two combat preparations with 3 ms steps (over the 2.5 ms combat pool) take turns: the second (tick order) steps before the first is done (first unit frame {(b.MoveFrames.Count > 0 ? b.MoveFrames[0] : -1)}, first done {aDoneFrame}), at most {worstGap} frames between its units");

        // M3: the fight's preparation runs ~100 frames (900 units of 0.3 ms at 2.5 ms a frame); the field one (40 units of 0.3 ms
        // = 12 ms of work, 10 frames alone at 1.25 ms) waits 30 frames, then takes 0.625 ms every frame
        var field = new State(603) { UnitMs = 0.3, Units = 40 };
        var fight = new State(604) { UnitMs = 0.3, Units = 900 };
        int start = Time.frameCount + 1;
        var jf = Begin(field, world, player);
        _inCombat = true; Begin(fight, world, new Entity(2)); _inCombat = false;
        int fieldDone = -1, fightDone = -1; frames = 0;
        while ((field.Preparation != null || fight.Preparation != null) && frames++ < 3000)
        {
            TickBoth(field, player, fight, new Entity(2), world);
            if (fieldDone < 0 && field.Preparation == null) fieldDone = Time.frameCount;
            if (fightDone < 0 && fight.Preparation == null) fightDone = Time.frameCount;
        }
        int took = fieldDone - start + 1;
        // 검수 1 M4: a combat build's prewarm steps run in the combat pool (2 x budget, 2.5 ms at 120 Hz), as its other steps
        var savedPlanner = AITunnel.Planner;
        AITunnel.Planner = (t, walkOnly) => { var p = new TunnelPlan(); for (int i = 0; i < t.x; i++) p.path.Add(new int2(i, 0)); return p; };
        var cw = new State(605) { SyncTargets = new List<int2> { new int2(7, 1), new int2(12, 2) }, UnitMs = 0.3 };
        _inCombat = true; Build(cw, world, player); Build(cw, world, player); var cw3 = Build(cw, world, player); _inCombat = false;
        AITunnel.Planner = savedPlanner;
        Program.Check(cw3.job.Combat && cw3.job.PrewarmRuns == 2 && cw3.job.PrewarmHits == 2 && Math.Abs(cw3.job.BudgetMs - 2.5) < 1e-3,
            $"M4: a combat build's prewarm runs under the combat pool (prewarm {cw3.job.PrewarmHits}/{cw3.job.PrewarmRuns}, budget= {cw3.job.BudgetMs:F2} ms)");
        // bound: StarveFrames waiting + 4 observe frames (each a starve slice) + 40 units at >= 1 unit a frame + the completion's unit
        int bound = AIPrepBudget.StarveFrames + 4 + 40 + 2;
        Program.Check(field.Completions == 1 && fight.Completions == 1 && fieldDone > 0 && fieldDone < fightDone && took <= bound,
            $"M3: behind a long combat preparation (done frame {fightDone - start + 1}) the field preparation completes in {took} frames (≤ {bound}: {AIPrepBudget.StarveFrames} waiting, then half the budget every frame); one slice per 30 frames would take ~{(AIPrepBudget.StarveFrames + 1) * (4 + 40 / 2 + 1)} frames");
        AIFrameProf.Period.Clear();
    }

    // 재검수 1b N2 (HEAD decision): three field members starving behind a fight whose combat preparation never ends (it keeps its 2.5 ms
    // pool at 120 Hz). One starve slice of B/2 a frame for all of them, in turn: each gets 0.625 ms every third frame, so a frame's
    // preparation work stays within 2B + B/2. The worst case: StarveFrames waiting, then 3 x the slices one preparation needs.
    private static void StarveShareChecks(World world, Entity player)
    {
        Period(1000f / 120);
        var fight = new State(701) { UnitMs = 0.3, Units = 100000 };
        _inCombat = true; Begin(fight, world, new Entity(9)); _inCombat = false;
        var f = new[] { new State(702) { UnitMs = 0.3, Units = 40 }, new State(703) { UnitMs = 0.3, Units = 40 }, new State(704) { UnitMs = 0.3, Units = 40 } };
        var ents = new[] { player, new Entity(2), new Entity(3) };
        int start = Time.frameCount + 1;
        for (int i = 0; i < 3; i++) Begin(f[i], world, ents[i]);
        var done = new int[3]; int frames = 0;
        while ((f[0].Preparation != null || f[1].Preparation != null || f[2].Preparation != null) && frames++ < 3000)
        {
            Time.frameCount++; Time.realtimeSinceStartup += .008f;
            Tick(fight, world, new Entity(9), false);
            for (int i = 0; i < 3; i++) if (f[i].Preparation != null) { Tick(f[i], world, ents[i], false); if (f[i].Preparation == null) done[i] = Time.frameCount - start + 1; }
        }
        // units of the three in one frame: a starve slice is one member's (at most 3 units of 0.3 ms make 0.625 ms; never two members)
        var perFrame = new Dictionary<int, HashSet<int>>();
        for (int i = 0; i < 3; i++) foreach (int fr in f[i].MoveFrames) { if (!perFrame.TryGetValue(fr, out var set)) perFrame[fr] = set = new HashSet<int>(); set.Add(i); }
        int most = 0; foreach (var kv in perFrame) most = Math.Max(most, kv.Value.Count);
        int last = Math.Max(done[0], Math.Max(done[1], done[2]));
        int bound = AIPrepBudget.StarveFrames + 3 * (4 + 40 + 1) + 3;
        Program.Check(done[0] > 0 && done[1] > 0 && done[2] > 0 && most == 1 && last <= bound && fight.Preparation != null,
            $"재검수 1b N2: three field preparations (12 ms of work each) behind a never-ending combat preparation complete in {done[0]} / {done[1]} / {done[2]} frames (≤ {bound}: {AIPrepBudget.StarveFrames} waiting, then one B/2 slice a frame in turn); at most {most} member's units in a frame");
        S = fight; fight.Preparation.Dispose(); fight.Preparation = null;   // (its queue entry goes)
        AIFrameProf.Period.Clear();
    }

    // 모드성능2 R2 (impl-7-r2.md): split points (R2Split) inside a step. A field preparation ends its slice at one when the frame's budget is
    // used (S1 rules as they are); a combat preparation runs on through them in the same slice, so its frames are those of the one block
    // before (전투 준비 먼저: no later combat decision). Each member's steps are named by its own phases.
    private static void R2Checks(World world, Entity player)
    {
        Period(1000f / 60);   // budget 2.5 ms, a combat preparation 5.0 ms
        // R2a: the same combat work as one block a unit (the old code) and as 4 pieces a unit with split points
        var oldC = new State(701) { UnitMs = 4.0, Units = 5 };
        _inCombat = true; var joc = Begin(oldC, world, player); _inCombat = false;
        int f0 = Time.frameCount, frames = 0; while (oldC.Preparation != null && frames++ < 400) Tick(oldC, world, player);
        var newC = new State(702) { UnitMs = 4.0, Units = 5, Pieces = 4 };
        _inCombat = true; var jnc = Begin(newC, world, player); _inCombat = false;
        int f1 = Time.frameCount; frames = 0; while (newC.Preparation != null && frames++ < 400) Tick(newC, world, player);
        bool sameFrames = oldC.MoveFrames.Count == newC.MoveFrames.Count && joc.Frames == jnc.Frames;
        for (int i = 0; sameFrames && i < oldC.MoveFrames.Count; i++) sameFrames = oldC.MoveFrames[i] - f0 == newC.MoveFrames[i] - f1;
        bool unitWhole = newC.PieceFrames.Count == 20 && newC.PieceFrames.TrueForAll(p => p.frame == newC.MoveFrames[p.unit]);
        Program.Check(jnc.Combat && oldC.Completions == 1 && newC.Completions == 1 && newC.ContextCorrect && sameFrames && unitWhole,
            $"R2a: a combat preparation runs through its split points: each unit's 4 pieces in one frame ({unitWhole}), the units in the frames of the same work with no split points (old {string.Join(",", oldC.MoveFrames.ConvertAll(x => x - f0))} / new {string.Join(",", newC.MoveFrames.ConvertAll(x => x - f1))}, frames {joc.Frames}/{jnc.Frames})");

        // R2b: a field preparation stops at a split point once the budget is used: an 8 ms block becomes 2 ms pieces, at most 2 a frame
        var oldN = new State(703) { UnitMs = 8.0, Units = 2 };
        var jon = Begin(oldN, world, player); frames = 0; while (oldN.Preparation != null && frames++ < 400) Tick(oldN, world, player);
        var newN = new State(704) { UnitMs = 8.0, Units = 2, Pieces = 4 };
        var jnn = Begin(newN, world, player); frames = 0; while (newN.Preparation != null && frames++ < 400) Tick(newN, world, player);
        var perFrame = new Dictionary<int, int>(); int most = 0;
        foreach (var p in newN.PieceFrames) { perFrame.TryGetValue(p.frame, out int c); perFrame[p.frame] = ++c; most = Math.Max(most, c); }
        Program.Check(!jnn.Combat && oldN.Completions == 1 && newN.Completions == 1 && newN.ContextCorrect && newN.Moves == oldN.Moves && most <= 2 && jnn.Frames > jon.Frames,
            $"R2b: a field preparation ends its slice at a split point when the budget is used: at most {most} pieces of 2 ms a frame (one block: 8 ms in one slice), frames {jon.Frames} -> {jnn.Frames}, the same units done");

        // R2c: combat first holds with split points: the field one (ticked first) waits while the combat one is alive
        var field = new State(705) { UnitMs = 2.0, Units = 3, Pieces = 2 };
        var fight = new State(706) { UnitMs = 2.0, Units = 6, Pieces = 2 };
        var jf = Begin(field, world, player);
        _inCombat = true; var jc = Begin(fight, world, new Entity(2)); _inCombat = false;
        frames = 0; while ((field.Preparation != null || fight.Preparation != null) && frames++ < 400) TickBoth(field, player, fight, new Entity(2), world);
        int lastFight = fight.PieceFrames.Count > 0 ? fight.PieceFrames[fight.PieceFrames.Count - 1].frame : int.MaxValue;
        Program.Check(field.Completions == 1 && fight.Completions == 1 && field.PieceFrames.Count > 0 && field.PieceFrames[0].frame >= lastFight && jf.BudgetWaits > 0
            && fight.PieceFrames.TrueForAll(p => p.frame == fight.MoveFrames[p.unit]),
            $"R2c: combat first with split points: the field preparation's first piece (frame {(field.PieceFrames.Count > 0 ? field.PieceFrames[0].frame : -1)}) after the combat one's last ({lastFight}), the combat units whole");

        // R2d: two members' preparations in turn: each step is named by its own build's phases (AIFrameProf.Phase is one for all;
        // before R2 a step after another member's slice took that member's last phase as its start)
        var a = new State(707) { UnitMs = 1.5, Units = 6, NamePhases = true };
        var b = new State(708) { UnitMs = 1.5, Units = 6, NamePhases = true };
        var ja = Begin(a, world, player); var jb = Begin(b, world, new Entity(2));
        frames = 0; while ((a.Preparation != null || b.Preparation != null) && frames++ < 400) TickBoth(a, player, b, new Entity(2), world);
        // R2e (검수 M1): the old code ran a step's pieces in one frame, so they read one combat mode / open list / script in charge (R2Sig). A
        // change while a field preparation stands between two pieces of one step drops it (asked again at once: nothing mixed is sent); a
        // change at a plain step end goes on as before. The one block (old code) and the split build give each unit one value.
        var oldS = new State(709) { UnitMs = 4.0, Units = 3 };
        Begin(oldS, world, player); frames = 0;
        while (oldS.Preparation != null && frames++ < 400) { Tick(oldS, world, player); if (oldS.Moves == 1) oldS.Sig = 1; }
        var mixS = new State(710) { UnitMs = 8.0, Units = 3, Pieces = 4 };
        var jm = Begin(mixS, world, player); frames = 0;
        while (mixS.Preparation != null && jm.R2Sig == long.MinValue && frames++ < 400) Tick(mixS, world, player);   // stands at a split point
        bool stood = mixS.Preparation != null && jm.R2Sig != long.MinValue;
        mixS.Sig = 1; mixS.NeedCall = false; Tick(mixS, world, player);
        bool dropped = mixS.Preparation == null && mixS.Completions == 0 && mixS.NeedCall && _retryAt <= Time.realtimeSinceStartup;
        mixS.PieceSigs.Clear(); mixS.Moves = 0;
        Begin(mixS, world, player); frames = 0; while (mixS.Preparation != null && frames++ < 400) Tick(mixS, world, player);
        var plain = new State(711) { UnitMs = 8.0, Units = 3, Pieces = 4 };
        var jp = Begin(plain, world, player); frames = 0; bool flipped = false;
        while (plain.Preparation != null && frames++ < 400)
        {
            Tick(plain, world, player);
            if (!flipped && plain.Moves == 1 && plain.Preparation != null && jp.R2Sig == long.MinValue && plain.PieceSigs.Count == 4) { plain.Sig = 7; flipped = true; }   // after unit 0's last piece: a plain step end
        }
        bool OneEach(State s) { var d = new Dictionary<int, long>(); foreach (var p in s.PieceSigs) { if (d.TryGetValue(p.unit, out long v) && v != p.sig) return false; d[p.unit] = p.sig; } return true; }
        Program.Check(oldS.Completions == 1 && stood && dropped && mixS.Completions == 1 && OneEach(mixS) && flipped && plain.Completions == 1 && OneEach(plain)
            && plain.PieceSigs.Exists(p => p.sig == 7) && plain.PieceSigs.Exists(p => p.sig == 0),
            $"R2e (검수 M1): a change of the combat mode / lists / script in charge between two pieces of one step drops the field preparation ({dropped}; asked again at once) and the next build reads one value per unit ({OneEach(mixS)}); a change at a plain step end goes on as in the old code (units {string.Join(",", plain.PieceSigs.ConvertAll(p => p.unit + ":" + p.sig))})");

        // R2f (검수 M2): a field preparation the combat mode came on for (kept through a fight's start) runs on through its split points: its
        // units in the frames of the one block, as a combat one
        var keptOld = new State(712) { UnitMs = 4.0, Units = 5 };
        var jko = Begin(keptOld, world, player); keptOld._cmOn = true; int k0 = Time.frameCount; frames = 0; while (keptOld.Preparation != null && frames++ < 400) Tick(keptOld, world, player);
        var kept = new State(713) { UnitMs = 4.0, Units = 5, Pieces = 4 };
        var jk = Begin(kept, world, player); kept._cmOn = true; int k1 = Time.frameCount; frames = 0; while (kept.Preparation != null && frames++ < 400) Tick(kept, world, player);
        bool keptSame = keptOld.MoveFrames.Count == kept.MoveFrames.Count && jko.Frames == jk.Frames;
        for (int i = 0; keptSame && i < kept.MoveFrames.Count; i++) keptSame = keptOld.MoveFrames[i] - k0 == kept.MoveFrames[i] - k1;
        Program.Check(!jk.Combat && kept.Completions == 1 && keptSame && kept.PieceFrames.TrueForAll(p => p.frame == kept.MoveFrames[p.unit]),
            $"R2f (검수 M2): a field preparation with the combat mode on runs through its split points: frames as the one block ({jko.Frames}/{jk.Frames}), each unit in one frame");

        // R2g (검수 M3): a run through is one timed step — the 4 ms units of R2a are 4 ms steps (slow steps), not 1 ms pieces
        Program.Check(jnc.SlowSteps >= 5 && jnc.PhaseMs.Count > 0,
            $"R2g (검수 M3): the combat preparation's run-through pieces are timed as one step each unit (slow steps {jnc.SlowSteps} ≥ 5 units of 4 ms)");

        // R2h (검수 성능 의견): once a member's piece sizes are known, a field preparation does not start a piece that would take the slice past
        // budget + 1 ms (over1): 2 ms pieces at a 2.5 ms budget go one a frame (the first build, with none known, two); the same units done
        var fit = new State(714) { UnitMs = 8.0, Units = 3, Pieces = 4 };
        Build(fit, world, player); int first = MostSplitPiecesInAFrame(fit);
        fit.PieceFrames.Clear(); fit.MoveFrames.Clear(); fit.PieceSigs.Clear();
        var fb = Build(fit, world, player); int second = MostSplitPiecesInAFrame(fit);
        var small = new State(715) { UnitMs = 2.0, Units = 3, Pieces = 4 };
        Build(small, world, player); small.PieceFrames.Clear(); small.MoveFrames.Clear(); Build(small, world, player);
        Program.Check(first == 2 && second == 1 && fit.Moves == 3 && fit.Completions == 2 && MostPiecesInAFrame(small) >= 3,
            $"R2h (검수 성능): with the pieces' sizes known a 2 ms piece is not started past 2.5 + 1 ms (pieces of one unit in a frame: first build {first}, next {second}; a plain step end keeps the old rule); 0.5 ms pieces still go several a frame ({MostPiecesInAFrame(small)})");

        bool Own(Preparation j, int id) { foreach (var k in j.PhaseMs.Keys) foreach (var part in k.Split('>')) if (part.StartsWith("fake:") && !part.StartsWith("fake:" + id + ":")) return false; return true; }
        var names = new List<string>(ja.PhaseMs.Keys); names.AddRange(jb.PhaseMs.Keys);
        Program.Check(a.Completions == 1 && b.Completions == 1 && Own(ja, 707) && Own(jb, 708) && names.Exists(k => k.Contains("fake:")),
            $"R2d: each member's steps are named by its own phases ({string.Join(" | ", names.FindAll(k => k.Contains("fake:")))})");
        AIFrameProf.Period.Clear();
    }

    private static void BudgetChecks(World world, Entity player)
    {
        AIFrameProf.Period.Clear();
        bool fixedFirst = Math.Abs(PreparationBudgetMs - 3.0) < 1e-9;
        Period(1000f / 60); bool hz60 = Math.Abs(PreparationBudgetMs - 2.5) < 1e-3;
        Period(1000f / 30); bool fps30 = Math.Abs(PreparationBudgetMs - 3.0) < 1e-9;
        Period(1000f / 120); bool hz120 = Math.Abs(PreparationBudgetMs - 1.25) < 1e-3;
        Program.Check(fixedFirst && hz60 && fps30 && hz120, "S1: the preparation budget follows the frame period: none yet 3.0 ms (as before), 60 Hz 2.5, 30 fps 3.0, 120 Hz 1.25");

        // 120 Hz: 0.3 ms units, at most 5 in a frame (4 make 1.2 < 1.25 ms, the 5th crosses it; a step is never cut)
        var one = new State(201) { UnitMs = 0.3, Units = 30 };
        var j1 = Begin(one, world, player);
        int frames = 0; while (one.Preparation != null && frames++ < 400) Tick(one, world, player);
        Program.Check(one.Completions == 1 && MostUnitsInAFrame(one) <= 5 && MostUnitsInAFrame(one) >= 1 && Math.Abs(j1.BudgetMs - 1.25) < 1e-3,
            $"S1 120 Hz: one preparation steps at most 5 units of 0.3 ms a frame (most {MostUnitsInAFrame(one)}), PREP budget= {j1.BudgetMs:F2} ms");
        Period(1000f / 60);
        var sixty = new State(202) { UnitMs = 0.3, Units = 30 };
        Begin(sixty, world, player); frames = 0; while (sixty.Preparation != null && frames++ < 400) Tick(sixty, world, player);
        Program.Check(sixty.Completions == 1 && MostUnitsInAFrame(sixty) <= 9, $"S1 60 Hz: at most 9 units of 0.3 ms a frame under 2.5 ms (most {MostUnitsInAFrame(sixty)})");
        Period(1000f / 120);

        // combat first: the field preparation ticks first in the frame but waits while the combat one is alive; the combat one
        // takes up to 2 x 1.25 = 2.5 ms a frame (at most 9 units of 0.3 ms)
        var field = new State(203) { UnitMs = 0.3, Units = 4 };
        var fight = new State(204) { UnitMs = 0.3, Units = 20 };
        var jf = Begin(field, world, player);
        _inCombat = true; var jc = Begin(fight, world, new Entity(2)); _inCombat = false;
        frames = 0;
        while ((field.Preparation != null || fight.Preparation != null) && frames++ < 400) TickBoth(field, player, fight, new Entity(2), world);
        int lastFight = fight.MoveFrames.Count > 0 ? fight.MoveFrames[fight.MoveFrames.Count - 1] : int.MaxValue;
        bool fieldAfter = field.MoveFrames.Count > 0 && field.MoveFrames[0] >= lastFight;
        Program.Check(jc.Combat && !jf.Combat && field.Completions == 1 && fight.Completions == 1 && fieldAfter && jf.BudgetWaits > 0
            && MostUnitsInAFrame(fight) <= 9 && Math.Abs(jc.BudgetMs - 2.5) < 1e-3,
            $"S1 combat first: the field preparation (first in the tick order) waits {jf.BudgetWaits} frames while the combat one runs with 2 x budget (most {MostUnitsInAFrame(fight)} units a frame, budget= {jc.BudgetMs:F2}); its first unit (frame {(field.MoveFrames.Count > 0 ? field.MoveFrames[0] : -1)}) comes after the combat one's last ({lastFight})");

        // the starve guard: a long combat preparation (400 units of 0.3 ms, ~48 frames at 2.5 ms) lets the field one wait 30
        // frames, then gives it half the budget (one 0.3 ms unit fits) on its next ask, while the combat one is still alive
        var field2 = new State(205) { UnitMs = 0.3, Units = 3 };
        var fight2 = new State(206) { UnitMs = 0.3, Units = 400 };
        int start = Time.frameCount + 1;
        var jf2 = Begin(field2, world, player);
        _inCombat = true; Begin(fight2, world, new Entity(2)); _inCombat = false;
        frames = 0; int firstField = -1;
        while ((field2.Preparation != null || fight2.Preparation != null) && frames++ < 2000)
        {
            TickBoth(field2, player, fight2, new Entity(2), world);
            if (firstField < 0 && jf2.Frames > 0) firstField = Time.frameCount;   // its first turn (an observe stage: 모드성능 S2)
        }
        bool duringFight = firstField > 0 && fight2.MoveFrames.Exists(x => x > firstField);
        Program.Check(field2.Completions == 1 && fight2.Completions == 1 && duringFight && firstField - start >= AIPrepBudget.StarveFrames,
            $"S1 starve guard: the field preparation got its first turn after waiting {firstField - start} frames (>= {AIPrepBudget.StarveFrames}) while the combat preparation was still running");

        // a combat preparation whose owner stopped asking (gone) holds no priority after a frame
        var gone = new State(207) { UnitMs = 0.3, Units = 4 };
        var field3 = new State(208) { UnitMs = 0.3, Units = 2 };
        _inCombat = true; var jg = Begin(gone, world, new Entity(3)); _inCombat = false;
        Begin(field3, world, player);
        frames = 0; while (field3.Preparation != null && frames++ < 50) Tick(field3, world, player);
        Program.Check(field3.Completions == 1 && frames <= 12, $"S1: a combat preparation whose owner stopped asking does not hold the field one (done in {frames} frames)");
        S = gone; jg.Dispose(); gone.Preparation = null;
        AIFrameProf.Period.Clear();
    }

    // 6-끊김수정.md: a single search PlanC ran whole in the candidate step of two builds in a row is searched in sliced
    // steps (prewarm) by the next build of the same character, and PlanC (or PreparePlan) then takes that plan: the same
    // plan and reason, no search inside the candidate step, the same plan count. 검수 F1: a failing prewarm search lets the
    // build go on and forgets the targets. 검수 F2: a target that moves every build is never prewarmed; at most MaxPrewarm.
    private static (List<(int path, string why, int callsDuring, int plansAfter, int nPlansAfter)> seen, Preparation job) Build(State st, World world, Entity player)
    {
        st.SyncSeen.Clear(); st.Moves = 0; st.WarmCalls = 0;
        var job = Begin(st, world, player);
        while (st.Preparation != null) Tick(st, world, player);
        return (new List<(int, string, int, int, int)>(st.SyncSeen), job);
    }
    private static void PrewarmChecks(World world, Entity player)
    {
        var saved = AITunnel.Planner;
        AITunnel.Planner = (t, walkOnly) => { var p = new TunnelPlan(); for (int i = 0; i < t.x; i++) p.path.Add(new int2(i, 0)); return p; };
        var targets = new List<int2> { new int2(7, 1), new int2(12, 2), new int2(3, 3) };
        var st = new State(70) { SyncTargets = targets };
        var b1 = Build(st, world, player);
        var b2 = Build(st, world, player);
        int callsBefore = AITunnel.Calls, nBefore = _nPlans;
        var b3 = Build(st, world, player);
        bool same = b1.seen.Count == 3 && b3.seen.Count == 3;
        for (int i = 0; same && i < 3; i++)
            same &= b1.seen[i].path == b3.seen[i].path && b1.seen[i].why == b3.seen[i].why && b1.seen[i].plansAfter == b3.seen[i].plansAfter
                && b1.seen[i].nPlansAfter - b1.seen[0].nPlansAfter == b3.seen[i].nPlansAfter - b3.seen[0].nPlansAfter;
        Program.Check(same, "prewarm: the prewarmed build's PlanC gives the same plans, reasons and plan counts as the whole search did");
        Program.Check(b1.seen.TrueForAll(x => x.callsDuring == 1) && b2.seen.TrueForAll(x => x.callsDuring == 1) && b2.job.PrewarmRuns == 0
            && b3.seen.TrueForAll(x => x.callsDuring == 0) && b3.job.PrewarmRuns == 3 && b3.job.PrewarmHits == 3,
            "prewarm: only a target searched whole in two builds in a row is prewarmed (builds 1-2 search in the step, build 3 none there)");
        Program.Check(AITunnel.Calls - callsBefore == 3 && _nPlans - nBefore == 3, "prewarm: the prewarmed build ran the same three searches and counted three plans");
        // a target asked no more: its prewarm is dropped and never enters Plans
        st.SyncTargets = new List<int2> { new int2(7, 1) };
        var b4 = Build(st, world, player);
        Program.Check(b4.seen.Count == 1 && b4.seen[0].plansAfter == 1 && b4.seen[0].callsDuring == 0 && b4.seen[0].path == 7 && b4.job.PrewarmRuns == 3,
            "prewarm: unused prewarmed routes do not enter the build's Plans (count 1 after the one asked target)");
        var b5 = Build(st, world, player);
        Program.Check(b5.job.PrewarmRuns == 1 && b5.job.PrewarmHits == 1, "prewarm: the two targets not asked in build 4 are not prewarmed again (검수 F2)");

        // 검수 F2: an enemy tile that changes every build is never prewarmed (no searches before the candidates)
        var mover = new State(71);
        int moverRuns = 0, moverInline = 0;
        for (int i = 0; i < 4; i++)
        {
            mover.SyncAsks = new List<(int2, bool)> { (new int2(20 + i, 5), false), (new int2(30 + i, 5), false) };
            var bm = Build(mover, world, player);
            moverRuns += bm.job.PrewarmRuns; moverInline += bm.seen.FindAll(x => x.callsDuring == 1).Count;
        }
        Program.Check(moverRuns == 0 && moverInline == 8, "prewarm: moving targets (a new enemy tile each build) are never prewarmed — no added work before the request");
        // at most MaxPrewarm targets per build
        var many = new State(72) { SyncTargets = new List<int2>() };
        for (int i = 0; i < 9; i++) many.SyncTargets.Add(new int2(4 + i, 40 + i));
        Build(many, world, player); Build(many, world, player);
        var bmany = Build(many, world, player);
        Program.Check(bmany.job.PrewarmRuns == MaxPrewarm && bmany.seen.FindAll(x => x.callsDuring == 0).Count == MaxPrewarm,
            $"prewarm: at most {MaxPrewarm} targets are prewarmed in one build; the rest search as before");

        // plain and walk-only searches of one tile are prewarmed and taken apart; a prewarm of the plain search is not used for a walk-only ask
        var flags = new State(73) { SyncAsks = new List<(int2, bool)> { (new int2(9, 9), false), (new int2(5, 9), true) } };
        var f1 = Build(flags, world, player); Build(flags, world, player);
        var f3 = Build(flags, world, player);
        bool f1All = f1.seen.TrueForAll(x => x.callsDuring == 1);
        Program.Check(f1All && f3.job.PrewarmRuns == 2 && f3.job.PrewarmHits == 2 && f3.seen.TrueForAll(x => x.callsDuring == 0)
            && f3.seen[0].path == f1.seen[0].path && f3.seen[1].path == f1.seen[1].path && f1.seen[1].path >= 1000,
            "prewarm: plain and walk-only searches are prewarmed apart and each taken by its own ask (the same plans)");
        var plain = new State(76) { SyncAsks = new List<(int2, bool)> { (new int2(9, 9), false) } };
        Build(plain, world, player); Build(plain, world, player);
        plain.SyncAsks = new List<(int2, bool)> { (new int2(9, 9), true) };
        var p3 = Build(plain, world, player);
        Program.Check(p3.job.PrewarmRuns == 1 && p3.job.PrewarmHits == 0 && p3.seen[0].callsDuring == 1 && p3.seen[0].path >= 1000,
            "prewarm: a prewarm of the plain search is not taken by a walk-only ask (walk-only searches whole)");

        // 검수 S3: PreparePlan takes the prewarmed search instead of searching it again
        var warm = new State(74) { SyncTargets = new List<int2> { new int2(6, 6) }, WarmFirst = true };
        Build(warm, world, player);
        warm.WarmFirst = false; Build(warm, world, player); Build(warm, world, player);
        warm.WarmFirst = true;
        var w4 = Build(warm, world, player);
        Program.Check(w4.job.PrewarmRuns == 1 && w4.job.PrewarmHits == 1 && warm.WarmCalls == 0 && w4.seen[0].callsDuring == 0 && w4.seen[0].path == 6,
            "prewarm: PreparePlan takes the prewarmed search (no second search of the same target)");

        // 검수 F1: a prewarm search that throws drops the targets and the build goes on (completes, no failed build)
        var bad = new State(75) { SyncTargets = new List<int2> { new int2(8, 8), new int2(11, 8) } };
        Build(bad, world, player); Build(bad, world, player);
        int abandoned = AITunnel.Abandoned, completions = bad.Completions, fails = bad.BuildFails;
        AITunnel.ThrowOnStep = t => t.x == 8 && t.y == 8;
        var x3 = Build(bad, world, player);
        AITunnel.ThrowOnStep = null;
        Program.Check(bad.Completions == completions + 1 && bad.BuildFails == fails && x3.seen.Count == 2 && x3.seen.TrueForAll(x => x.callsDuring == 1)
            && AITunnel.Abandoned == abandoned + 1 && x3.seen[0].path == 8,
            "prewarm: a failing prewarm search is abandoned, the build goes on and plans as before (no failed build)");
        var x4 = Build(bad, world, player);
        Program.Check(x4.job.PrewarmRuns == 0, "prewarm: after a failed prewarm the character's targets are forgotten (no prewarm next build)");
        AITunnel.Planner = saved;
    }

    // 모드성능 S2 (설계 3-② 1): a route measured ahead in sliced steps (AheadPlan / AheadOpen) is the job PlanC would run whole
    // in its step: PlanC takes it — the same plans, reasons, build plan counts and cache reads as the whole search, no search
    // inside the asking step, no unsliced search (PREP unsliced= / PREP-MISS). Of another kind (the shared trees started in
    // between) it is not taken; a failing ahead search keeps nothing and PlanC searches as before.
    private static bool SameSeen(List<(int path, string why, int callsDuring, int plansAfter, int nPlansAfter)> a, List<(int path, string why, int callsDuring, int plansAfter, int nPlansAfter)> b)
    {
        if (a.Count != b.Count || a.Count == 0) return false;
        for (int i = 0; i < a.Count; i++)
            if (a[i].path != b[i].path || a[i].why != b[i].why || a[i].plansAfter != b[i].plansAfter || a[i].nPlansAfter - a[0].nPlansAfter != b[i].nPlansAfter - b[0].nPlansAfter) return false;
        return true;
    }
    private static void AheadChecks(World world, Entity player)
    {
        var saved = AITunnel.Planner;
        AITunnel.Planner = (t, walkOnly) => { var p = new TunnelPlan(); for (int i = 0; i < t.x + (walkOnly ? 3 : 0); i++) p.path.Add(new int2(i, 0)); return p; };
        var asks = new List<(int2, bool)> { (new int2(7, 1), false), (new int2(12, 2), false), (new int2(5, 9), true), (new int2(9, 4), false) };
        var whole = new State(401) { SyncAsks = asks, NoExpTargets = new List<int2> { new int2(6, 6) } };
        var ahead = new State(402) { SyncAsks = asks, NoExpTargets = new List<int2> { new int2(6, 6) }, AheadFirst = true };
        var w = Build(whole, world, player);
        var a = Build(ahead, world, player);
        Program.Check(SameSeen(w.seen, a.seen) && w.seen.TrueForAll(x => x.callsDuring == 1) && a.seen.TrueForAll(x => x.callsDuring == 0),
            "S2 ahead: plain, walk-only and no-explosive asks measured ahead give PlanC the same plans, reasons and build plan counts, with no search inside the asking step");
        Program.Check(w.job.PrewarmMisses == 5 && w.job.Misses.N == 5 && a.job.PrewarmMisses == 0 && a.job.Misses.N == 0 && a.job.AheadRuns == 5 && a.job.AheadHits == 5 && a.job.AheadFailed == 0,
            $"S2 ahead: the whole build had 5 whole searches in a step (unsliced {w.job.PrewarmMisses} single, PREP-MISS {w.job.Misses.N}); measured ahead none (ahead {a.job.AheadHits}/{a.job.AheadRuns})");
        Build(ahead, world, player); var a3 = Build(ahead, world, player);
        Program.Check(a3.job.PrewarmRuns == 0 && a3.job.AheadHits == 5, "S2 ahead: asks measured ahead are no prewarm targets of the next builds (measured ahead there again, no prewarm search)");

        // the shared trees started between the ahead search and the ask: a plain ask now reads the trees (not the single search
        // measured ahead); a walk-only ask is a single search either way and is taken
        var flip = new State(403) { SyncAsks = new List<(int2, bool)> { (new int2(8, 3), false), (new int2(4, 3), true) }, AheadFirst = true, FlipTreesAfterAhead = true };
        var f1 = Build(flip, world, player);
        Program.Check(f1.seen.Count == 2 && f1.seen[0].callsDuring == 1 && f1.seen[0].path == 8 && f1.seen[1].callsDuring == 0 && f1.seen[1].path == 1007 && f1.job.AheadHits == 1,
            "S2 ahead: a single search measured ahead is not taken by an ask that reads the shared trees (started in between); the walk-only one is");

        // the shared trees ready before the ask: a plain ask is a shared-tree query (in the build's order), never measured ahead
        var trees = new State(407) { SyncAsks = new List<(int2, bool)> { (new int2(8, 3), false), (new int2(4, 3), true) }, AheadFirst = true, TreesFirst = true };
        var t1 = Build(trees, world, player);
        Program.Check(t1.seen.Count == 2 && t1.seen[0].callsDuring == 1 && t1.seen[1].callsDuring == 0 && t1.job.AheadRuns == 1 && t1.job.AheadHits == 1,
            "S2 ahead: with the shared trees ready a plain ask is not measured ahead (its query runs at the ask, in order); the walk-only one is");

        // OpenPlanC: the dig plan breaks a jar, so the walk-only plan is asked too — both measured ahead
        var jar = new int2(3, 0);
        AITunnel.Planner = (t, walkOnly) => { var p = new TunnelPlan(); for (int i = 1; i <= (walkOnly ? 9 : 5); i++) p.path.Add(new int2(i, 0)); if (!walkOnly) { p.walls.Add(jar); p.breaks[jar] = 2; } return p; };
        var openWhole = new State(404) { OpenTargets = new List<int2> { new int2(20, 0) } };
        var openAhead = new State(405) { OpenTargets = new List<int2> { new int2(20, 0) }, AheadFirst = true };
        var ow = Build(openWhole, world, player); var oa = Build(openAhead, world, player);
        Program.Check(SameSeen(ow.seen, oa.seen) && ow.seen[0].callsDuring == 2 && oa.seen[0].callsDuring == 0 && oa.seen[0].path == 1009 && oa.job.AheadRuns == 2,
            "S2 ahead: OpenPlanC's dig and walk-only searches measured ahead (AheadOpen): the same open route, no search in the asking step");

        // a failing ahead search keeps nothing; PlanC searches as before and the build completes (no failed build)
        AITunnel.Planner = (t, walkOnly) => { var p = new TunnelPlan(); for (int i = 0; i < t.x; i++) p.path.Add(new int2(i, 0)); return p; };
        var bad = new State(406) { SyncTargets = new List<int2> { new int2(8, 8), new int2(11, 8) }, AheadFirst = true };
        int abandoned = AITunnel.Abandoned;
        AITunnel.ThrowOnStep = t => t.x == 8 && t.y == 8;
        var x = Build(bad, world, player);
        AITunnel.ThrowOnStep = null;
        Program.Check(bad.Completions == 1 && bad.BuildFails == 0 && x.seen.Count == 2 && x.seen[0].callsDuring == 1 && x.seen[0].path == 8 && x.seen[1].callsDuring == 0
            && x.job.AheadFailed == 1 && AITunnel.Abandoned == abandoned + 1,
            "S2 ahead: a failing ahead search is abandoned and keeps nothing; PlanC searches that ask as before, the build completes");
        AITunnel.Planner = saved;
    }


    // 2026-11-08 검수 F1: the retreat and the "is there an open way" checks take the open known route even when the dig
    // plan breaks a jar on a shorter way (production OpenPlanC / BreaksBesideOpenWay / PlanC walk-only cache)
    private static void OpenRouteChecks(World world, Entity player, BuildContext outer)
    {
        var jar = new int2(3, 0);
        TunnelPlan Dig(int n, bool breakJar)
        {
            var p = new TunnelPlan(); for (int i = 1; i <= n; i++) p.path.Add(new int2(i, 0));
            if (breakJar) { p.walls.Add(jar); p.breaks[jar] = 2; }
            return p;
        }
        bool openDetour = true;
        AITunnel.Planner = (t, walkOnly) => walkOnly ? (openDetour ? Dig(9, false) : null) : Dig(5, true);
        foreach (bool batch in new[] { true, false })
        {
            S = new State(90); _building = batch ? new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) } : null;
            Time.realtimeSinceStartup += 60f;
            openDetour = true; AITunnel.WalkOnlyCalls = 0;
            var target = new int2(20, 0);
            var dig = PlanC(world, player, target, out _);
            var open = OpenPlanC(world, player, target, out _);
            string how = batch ? "in a build" : "outside a build";
            Program.Check(dig != null && dig.walls.Count == 1 && open != null && open.walls.Count == 0 && open.walkOnly && open.path.Count == 9,
                $"F1 {how}: the dig plan breaks a jar on a 5-tile way; the open route is the 9-tile walk-only detour");
            Program.Check(BreaksBesideOpenWay(world, player, target, dig), $"F1 {how}: a dig plan that only breaks beside an open way is not a 'no open way' dig");
            Program.Check(ReferenceEquals(PlanC(world, player, target, out _), dig), $"F1 {how}: the walk-only plan has its own cache slot (the dig plan stays)");
            int walkCalls = AITunnel.WalkOnlyCalls;
            OpenPlanC(world, player, target, out _);
            Program.Check(AITunnel.WalkOnlyCalls == walkCalls, $"F1 {how}: the walk-only plan is cached like the dig plan");

            openDetour = false; var walled = new int2(30, 0);
            Program.Check(OpenPlanC(world, player, walled, out _) == null && !BreaksBesideOpenWay(world, player, walled, PlanC(world, player, walled, out _)),
                $"F1 {how}: no open route — no retreat route, and the dig option stays");

            AITunnel.Planner = (t, walkOnly) => Dig(4, false);
            var plain = new int2(40, 0); walkCalls = AITunnel.WalkOnlyCalls;
            var op = OpenPlanC(world, player, plain, out _);
            Program.Check(op != null && !op.walkOnly && AITunnel.WalkOnlyCalls == walkCalls, $"F1 {how}: a dig plan with nothing to break is the open route itself (no second plan)");
            AITunnel.Planner = (t, walkOnly) => walkOnly ? (openDetour ? Dig(9, false) : null) : Dig(5, true);
            Program.Check(OpenWayNote(world, player, target, dig) != "" && !AIMoveEstimate.OpenWayFarLonger(9, 5, 0),
                $"small 11 {how}: a 9-tile open route beside a 5-tile jar way is not much longer (the dig stays left out; the note would name it)");

            // 검수 작은 것 11 (review-smelting.md): 3 tiles and a jar (2 hits) against an 80-tile open detour keeps the dig option
            AITunnel.Planner = (t, walkOnly) => { if (walkOnly) return Dig(80, false); var p = Dig(3, true); p.totalHits = 2; return p; };
            var longWay = new int2(50, 0);
            var dl = PlanC(world, player, longWay, out _);
            string note = OpenWayNote(world, player, longWay, dl);
            Program.Check(dl.totalHits == 2 && !BreaksBesideOpenWay(world, player, longWay, dl) && note.Contains("열린 우회로도 있으나 80칸") && note.Contains("훨씬 김"),
                $"small 11 {how}: an open route much longer than the dig way (80 tiles ~14 s against 3 tiles + 2 hits ~1.5 s) keeps the dig option, which says the detour: {note}");
            Program.Check(OpenPlanC(world, player, longWay, out _).path.Count == 80, $"small 11 {how}: the retreat still takes the open route");
            AITunnel.Planner = (t, walkOnly) => walkOnly ? (openDetour ? Dig(9, false) : null) : Dig(5, true);
        }
        AITunnel.Planner = null; _building = outer;
    }

    private static void PolicyCacheChecks(World world, Entity player, BuildContext outer)
    {
        TunnelPlan MakeLen(int n)
        {
            var p = new TunnelPlan();
            for (int i = 1; i <= n; i++) p.path.Add(new int2(i, 0));
            return p;
        }
        Func<int2, ObjectID, bool> placedCloser = (t, id) => false;
        var target = new int2(15, 7);
        foreach (bool inBuild in new[] { true, false })
        {
            string how = inBuild ? "in a build" : "outside a build";
            // Three distinct non-null plans for the same target under three policies, queried in forward and reverse order
            foreach (bool reverse in new[] { false, true })
            {
                S = new State(95);
                _building = inBuild ? new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) } : null;
                Time.realtimeSinceStartup += 60f;
                AITunnel.Calls = 0;
                AITunnel.PolicyPlanner = (t, walkOnly, noExp, allowEdge, closeWall, strictEdge, maxFills) =>
                {
                    if (strictEdge || closeWall != null) return MakeLen(maxFills >= 0 ? 7 + maxFills : 7);
                    if (allowEdge && noExp) return MakeLen(maxFills >= 0 ? 11 + maxFills : 11);
                    if (noExp) return MakeLen(3);
                    return MakeLen(1);
                };
                TunnelPlan pNoExp, pBlindNorm, pBlindTrap, pBlindNormCap;
                if (!reverse)
                {
                    pNoExp = PlanC(world, player, target, out _, noExplosive: true);
                    pBlindNorm = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true);
                    pBlindTrap = PlanC(world, player, target, out _, noExplosive: true, allowEdge: true, closeWall: null, strictEdge: false);
                    pBlindNormCap = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true, maxFills: 4);
                }
                else
                {
                    pBlindNormCap = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true, maxFills: 4);
                    pBlindTrap = PlanC(world, player, target, out _, noExplosive: true, allowEdge: true, closeWall: null, strictEdge: false);
                    pBlindNorm = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true);
                    pNoExp = PlanC(world, player, target, out _, noExplosive: true);
                }
                int callsAfter4 = AITunnel.Calls;
                var pNoExp2 = PlanC(world, player, target, out _, noExplosive: true);
                var pBlindNorm2 = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true);
                var pBlindTrap2 = PlanC(world, player, target, out _, noExplosive: true, allowEdge: true, closeWall: null, strictEdge: false);
                var pBlindNormCap2 = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true, maxFills: 4);
                var plans = inBuild ? _building.Plans : S._plans;
                bool gotNorm = TryBlindCachedPlan(plans, target, false, out var cNorm);
                bool gotNormCap = TryBlindCachedPlan(plans, target, false, out var cNormCap, maxFills: 4);
                bool gotTrap = TryBlindCachedPlan(plans, target, true, out var cTrap);
                Program.Check(callsAfter4 == 4 && AITunnel.Calls == 4
                    && pNoExp != null && pNoExp.path.Count == 3 && ReferenceEquals(pNoExp, pNoExp2)
                    && pBlindNorm != null && pBlindNorm.path.Count == 7 && ReferenceEquals(pBlindNorm, pBlindNorm2)
                    && pBlindNormCap != null && pBlindNormCap.path.Count == 11 && ReferenceEquals(pBlindNormCap, pBlindNormCap2)
                    && pBlindTrap != null && pBlindTrap.path.Count == 11 && ReferenceEquals(pBlindTrap, pBlindTrap2)
                    && gotNorm && ReferenceEquals(cNorm, pBlindNorm) && gotNormCap && ReferenceEquals(cNormCap, pBlindNormCap) && gotTrap && ReferenceEquals(cTrap, pBlindTrap),
                    $"policy cache {how} ({(reverse ? "reverse" : "forward")}): NoExplosive(3), BlindNormal(7), BlindNormalCap4(11), BlindTrapped(11) stay separated and cached without cross-hit");
            }

            // Null isolation: BlindNormal failure must not poison NoExplosive or BlindTrapped, and vice versa
            S = new State(96);
            _building = inBuild ? new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) } : null;
            Time.realtimeSinceStartup += 60f;
            AITunnel.Calls = 0;
            AITunnel.PolicyPlanner = (t, walkOnly, noExp, allowEdge, closeWall, strictEdge, maxFills) =>
            {
                if (strictEdge || closeWall != null) return null;
                if (allowEdge && noExp) return MakeLen(9);
                if (noExp) return MakeLen(4);
                return MakeLen(2);
            };
            var okPlain = PlanC(world, player, target, out _);
            var nullNorm = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true);
            var okNoExp = PlanC(world, player, target, out _, noExplosive: true);
            var okTrap = PlanC(world, player, target, out _, noExplosive: true, allowEdge: true);
            var nullNormAgain = PlanC(world, player, target, out _, noExplosive: true, allowEdge: false, closeWall: placedCloser, strictEdge: true);
            var plansNull = inBuild ? _building.Plans : S._plans;
            bool blindHitWhenNull = TryBlindCachedPlan(plansNull, target, false, out var blindOut);
            Program.Check(okPlain != null && okPlain.path.Count == 2
                && nullNorm == null && nullNormAgain == null && !blindHitWhenNull && blindOut == null
                && okNoExp != null && okNoExp.path.Count == 4
                && okTrap != null && okTrap.path.Count == 9 && AITunnel.Calls == 4,
                $"policy cache null isolation {how}: plain(2) + BlindNormal null keeps TryBlindCachedPlan false without poisoning NoExplosive(4) or BlindTrapped(9)");
        }
        AITunnel.PolicyPlanner = null;
        AITunnel.Planner = null;
        _building = outer;
    }

    private static void MaterialCacheChecks(World world, Entity player, BuildContext outer)
    {
        _building = null;
        S = new State(105);
        AITunnel.Calls = _nPlans = _nPlansCached = 0;
        Time.realtimeSinceStartup = 1000f;
        var plans = new AITunnel.MaterialPlans();
        var far = new int2(41, 0);
        var ordinary = PlanC(world, player, far, out _);
        Time.realtimeSinceStartup += 4.9f;
        AITunnel.LastToolShortRed = 7;
        AITunnel.LastBlockKind = AITunnelSearch.PlanBlockKind.Other;
        var hit = PlanC(world, player, far, out string cachedWhy, materialPlans: plans);
        Program.Check(ordinary != null && ReferenceEquals(hit, ordinary) && cachedWhy == "stub" && plans.Calls == 0
            && AITunnel.LastToolShortRed == 7 && AITunnel.LastBlockKind == AITunnelSearch.PlanBlockKind.Other,
            "material: a plain cache hit returns the original plan and leaves tool/block diagnostics alone");
        Time.realtimeSinceStartup = 1005f;
        var fresh = PlanC(world, player, far, out _, callerFile: "AIApproach.cs", callerLine: 11, materialPlans: plans);
        var again = PlanC(world, player, far, out _);
        Program.Check(fresh != null && !ReferenceEquals(ordinary, fresh) && ReferenceEquals(again, fresh)
            && plans.Calls == 1 && plans.Site == ("AIApproach.cs", 11) && AITunnel.Calls == 2 && _nPlans == 2 && _nPlansCached == 2,
            "material: at five seconds the same stand is searched once, attributed to its caller and cached for ordinary reads");

        var blocked = new int2(0, -41);
        AITunnel.Planner = (t, walkOnly) => null;
        AITunnel.UnseenByTarget = t => true;
        var miss = PlanC(world, player, blocked, out _, materialPlans: plans);
        AITunnel.Planner = null;
        AITunnel.UnseenByTarget = null;
        AITunnel.LastUnseenBlocked = false;
        Time.realtimeSinceStartup += 9.9f;
        var failedHit = PlanCWithUnseen(world, player, blocked, out _, out bool unseen);
        var failedAgain = PlanC(world, player, blocked, out _, materialPlans: plans);
        bool kept = AITunnel.LastUnseenBlocked;
        Time.realtimeSinceStartup = 1015f;
        var recovered = PlanC(world, player, blocked, out _, materialPlans: plans);
        Program.Check(miss == null && failedHit == null && failedAgain == null && unseen && kept && recovered != null
            && !AITunnel.LastUnseenBlocked && !S._planUnseen[PlanKey(blocked, PlanPolicy.Plain)]
            && plans.Calls == 3 && AITunnel.Calls == 4 && _nPlans == 4 && _nPlansCached == 4,
            "material: both callers reuse the unseen failure until ten seconds, then a fresh success clears it");

        PlanC(world, player, new int2(40, -40), out _, materialPlans: plans);
        PlanC(world, player, new int2(42, 0), out _, allowEdge: true, materialPlans: plans);
        PlanC(world, player, new int2(43, 0), out _, maxFills: 0, materialPlans: plans);
        PlanC(world, player, new int2(44, 0), out _, walkOnly: true, materialPlans: plans);
        PlanC(world, player, new int2(45, 0), out _, noExplosive: true, materialPlans: plans);
        PlanC(world, player, new int2(46, 0), out _, strictEdge: true, materialPlans: plans);
        PlanC(world, player, new int2(47, 0), out _, closeWall: (p, id) => true, materialPlans: plans);
        AITunnel.PlanBatch.WindowOff = true;
        PlanC(world, player, new int2(48, 0), out _, materialPlans: plans);
        AITunnel.PlanBatch.WindowOff = false;
        AITunnel.PlanBatch.MergeOff = true;
        PlanC(world, player, new int2(49, 0), out _, materialPlans: plans);
        AITunnel.PlanBatch.MergeOff = false;
        Program.Check(plans.Calls == 4 && AITunnel.Calls == 13,
            "material: window-inside target shares materialPlans; non-default policy or fill limit, window off and merge off use ordinary plans");

        foreach (bool batch in new[] { false, true })
        {
            _building = new BuildContext { Batch = batch ? AITunnel.BeginBatch(world, player, default) : null };
            int calls = AITunnel.Calls, direct = AITunnel.DirectCalls;
            var built = PlanC(world, player, far, out _, materialPlans: plans);
            var repeated = PlanC(world, player, far, out _, materialPlans: plans);
            Program.Check(built != null && !ReferenceEquals(fresh, built) && ReferenceEquals(built, repeated)
                && _building.Plans.Count == 1 && AITunnel.Calls == calls + 1 && AITunnel.DirectCalls == direct + (batch ? 0 : 1) && plans.Calls == 4,
                $"material: preparation owns its search and cache even with an owner supplied (batch={batch})");
            _building.Batch?.Release();
        }
        _building = null;
        plans.Dispose();
        PlanC(world, player, new int2(50, 0), out _, materialPlans: plans);
        Program.Check(plans.Calls == 4 && AITunnel.Calls == 16, "material: a disposed owner cannot be reopened on a fresh miss");

        // MapRev invalidation: incrementing AITravel.MapRev invalidates both cached found plans and cached no-way plans (<10s)
        {
            AITunnel.Calls = 0;
            AITravel.MapRev = 10;
            var revTarget = new int2(55, 0);
            var p1 = PlanC(world, player, revTarget, out _);
            Time.realtimeSinceStartup += 1.0f;
            var p2 = PlanC(world, player, revTarget, out _);
            AITravel.MapRev++;
            var p3 = PlanC(world, player, revTarget, out _);
            Program.Check(p1 != null && ReferenceEquals(p1, p2) && p3 != null && !ReferenceEquals(p1, p3) && AITunnel.Calls == 2,
                "mapRev: incrementing AITravel.MapRev invalidates cached found plan immediately");

            var revNoWay = new int2(56, 0);
            int callsBeforeNull = AITunnel.Calls;
            AITunnel.Planner = (t, walkOnly) => null;
            var n1 = PlanC(world, player, revNoWay, out _);
            Time.realtimeSinceStartup += 1.0f;
            var n2 = PlanC(world, player, revNoWay, out _);
            AITunnel.Planner = null;
            AITravel.MapRev++;
            var n3 = PlanC(world, player, revNoWay, out _);
            Program.Check(n1 == null && n2 == null && n3 != null && AITunnel.Calls == callsBeforeNull + 2,
                "mapRev: incrementing AITravel.MapRev invalidates cached no-way plan within 10s immediately");
        }
        _building = outer;
    }

    private static void PlanCUnseenNonPollutionChecks(World world, Entity player, BuildContext outer)
    {
        var targetA = new int2(41, 13);
        var targetB = new int2(42, 13);
        AITunnel.Planner = (t, walkOnly) => null;
        AITunnel.UnseenByTarget = t => t.x == targetA.x && t.y == targetA.y;

        foreach (var mode in new[] { "in-build-batch", "in-build-direct", "out-of-build-direct" })
        {
            S = new State(97);
            _building = mode == "in-build-batch"
                ? new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) }
                : mode == "in-build-direct"
                    ? new BuildContext { Batch = null }
                    : null;
            Time.realtimeSinceStartup += 60f;
            AITunnel.Calls = 0;

            var pA1 = PlanCWithUnseen(world, player, targetA, out _, out bool uA1);
            var pB1 = PlanCWithUnseen(world, player, targetB, out _, out bool uB1);
            // Clobber static LastUnseenBlocked to verify cache hit restores per-key value without static pollution.
            AITunnel.LastUnseenBlocked = false;
            var pA2 = PlanCWithUnseen(world, player, targetA, out _, out bool uA2);
            bool lastAfterA2 = AITunnel.LastUnseenBlocked;
            AITunnel.LastUnseenBlocked = true;
            var pB2 = PlanCWithUnseen(world, player, targetB, out _, out bool uB2);
            bool lastAfterB2 = AITunnel.LastUnseenBlocked;

            Program.Check(pA1 == null && pB1 == null && pA2 == null && pB2 == null
                && uA1 && !uB1 && uA2 && lastAfterA2 && !uB2 && !lastAfterB2
                && AITunnel.Calls == 2,
                $"PlanCWithUnseen non-pollution ({mode}): A(unseen=true) -> B(unseen=false) -> A(cache hit => true, last={lastAfterA2}) -> B(cache hit => false, last={lastAfterB2}), calls={AITunnel.Calls}");
        }

        AITunnel.UnseenByTarget = null;
        AITunnel.Planner = null;
        _building = outer;
    }

    // Delta-1 R2 (AheadPlan(true, true) & PrewarmKey(true, true) match WalkOnly across ahead-hit, unsliced, and direct)
    // and N1 (PreparationChanged thrown mid-build cancels cleanly with 0 BuildFails, 0 LogError, and 0 disposed-Steps access).
    private static void Delta1R2AndN1Checks(World world, Entity player, BuildContext outer)
    {
        var target = new int2(33, 9);
        long pkBoth = PrewarmKey(target, walkOnly: true, noExplosive: true);
        long pkWalkOnly = PrewarmKey(target, walkOnly: true, noExplosive: false);
        long pkPolicyWalkOnly = PrewarmKey(target, PlanPolicy.WalkOnly);
        long pkNoExp = PrewarmKey(target, PlanPolicy.NoExplosive);
        Program.Check(pkBoth == pkWalkOnly && pkBoth == pkPolicyWalkOnly && pkBoth != pkNoExp,
            $"Delta-1 R2 PrewarmKey(true,true) matches WalkOnly key (not NoExplosive): both={pkBoth} wo={pkWalkOnly} noExp={pkNoExp}");

        TunnelPlan MakeLen(int n, bool wo)
        {
            var p = new TunnelPlan { walkOnly = wo };
            for (int i = 1; i <= n; i++) p.path.Add(new int2(i, 0));
            return p;
        }

        // Case A: Wall-blocked target (walkOnly==true returns null, non-walkOnly noExplosive returns a wall-breaking 3-tile plan).
        // AheadPlan(true, true) MUST run walk-only (null) and store under WalkOnly key so ahead-hit, unsliced, and direct ALL return null!
        AITunnel.PolicyPlanner = (t, walkOnly, noExp, allowEdge, closeWall, strictEdge, maxFills) =>
            walkOnly ? null : MakeLen(3, false);

        // 1) Ahead-hit inside a build
        S = new State(98);
        var prepA = new Preparation(world, player, Time.realtimeSinceStartup, "r2a", false, false);
        prepA.Context.Batch = AITunnel.BeginBatch(world, player, default);
        S.Preparation = prepA;
        _building = prepA.Context;
        _buildingJob = prepA;
        Time.realtimeSinceStartup += 60f;
        AITunnel.Calls = 0;
        foreach (var _ in AheadPlan(target, walkOnly: true, noExplosive: true)) { }
        int callsAfterAheadNull = AITunnel.Calls;
        var aheadHitBothNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);
        var aheadHitWoNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: false);
        int callsAfterHitNull = AITunnel.Calls;
        prepA.Dispose();
        S.Preparation = null; _buildingJob = null;

        // 2) Unsliced in-build (no AheadPlan)
        S = new State(99);
        _building = new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) };
        Time.realtimeSinceStartup += 60f;
        var unslicedBothNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);
        var unslicedWoNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: false);

        // 3) Direct out-of-build
        S = new State(100);
        _building = null;
        Time.realtimeSinceStartup += 60f;
        var directBothNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);
        var directWoNull = PlanC(world, player, target, out _, walkOnly: true, noExplosive: false);

        bool r2BlockedParity = callsAfterAheadNull == 1 && callsAfterHitNull == 1
            && aheadHitBothNull == null && aheadHitWoNull == null
            && unslicedBothNull == null && unslicedWoNull == null
            && directBothNull == null && directWoNull == null;

        // Case B: Walk-only detour exists (len 9) while wall-breaking noExplosive is shorter (len 3).
        // AheadPlan(true, true), unsliced, and direct ALL return the 9-tile walk-only detour!
        AITunnel.PolicyPlanner = (t, walkOnly, noExp, allowEdge, closeWall, strictEdge, maxFills) =>
            walkOnly ? MakeLen(9, true) : MakeLen(3, false);

        S = new State(101);
        var prepB = new Preparation(world, player, Time.realtimeSinceStartup, "r2b", false, false);
        prepB.Context.Batch = AITunnel.BeginBatch(world, player, default);
        S.Preparation = prepB;
        _building = prepB.Context;
        _buildingJob = prepB;
        Time.realtimeSinceStartup += 60f;
        AITunnel.Calls = 0;
        foreach (var _ in AheadPlan(target, walkOnly: true, noExplosive: true)) { }
        var aheadHitBothDetour = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);
        var aheadHitWoDetour = PlanC(world, player, target, out _, walkOnly: true, noExplosive: false);
        int callsDetour = AITunnel.Calls;
        prepB.Dispose();
        S.Preparation = null; _buildingJob = null;

        S = new State(102);
        _building = new BuildContext { Batch = AITunnel.BeginBatch(world, player, default) };
        Time.realtimeSinceStartup += 60f;
        var unslicedDetour = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);

        S = new State(103);
        _building = null;
        Time.realtimeSinceStartup += 60f;
        var directDetour = PlanC(world, player, target, out _, walkOnly: true, noExplosive: true);

        bool r2DetourParity = callsDetour == 1
            && aheadHitBothDetour != null && aheadHitBothDetour.walkOnly && aheadHitBothDetour.path.Count == 9
            && ReferenceEquals(aheadHitBothDetour, aheadHitWoDetour)
            && unslicedDetour != null && unslicedDetour.walkOnly && unslicedDetour.path.Count == 9
            && directDetour != null && directDetour.walkOnly && directDetour.path.Count == 9;

        Program.Check(r2BlockedParity && r2DetourParity,
            $"Delta-1 R2 AheadPlan(true,true) matches WalkOnly across ahead-hit, unsliced, and direct (blocked={r2BlockedParity} detour={r2DetourParity})");

        // Delta-1 N1 scheduler check: PreparationChanged thrown inside BuildCandidateSteps cancels preparation with BuildFails==0, Errors==0, and 0 disposed-enumerator crashes.
        AITunnel.PolicyPlanner = null;
        AITunnel.Planner = null;
        _building = null;
        _buildingJob = null;
        int err0 = AIPlayerSpikeMod.Errors;
        var prepChgState = new State(104) { ThrowPrepChanged = true, Units = 1, UnitMs = 0.5 };
        Begin(prepChgState, world, player);
        for (int i = 0; i < 10 && prepChgState.Preparation != null; i++)
            Tick(prepChgState, world, player);
        Program.Check(prepChgState.Preparation == null && prepChgState.BuildFails == 0 && prepChgState.Disposals >= 1 && AIPlayerSpikeMod.Errors == err0,
            $"Delta-1 N1 StepPreparation handles PreparationChanged cleanly without BuildFailed or LogError (prepNull={prepChgState.Preparation == null} fails={prepChgState.BuildFails} disposals={prepChgState.Disposals} errs={AIPlayerSpikeMod.Errors - err0})");

        _building = outer;
    }
}

namespace Unity.Entities
{
    public sealed class World { }
    public readonly struct Entity
    {
        public readonly int Index;
        public Entity(int index) { Index = index; }
        public static bool operator ==(Entity a, Entity b) => a.Index == b.Index;
        public static bool operator !=(Entity a, Entity b) => !(a == b);
        public override bool Equals(object obj) => obj is Entity other && this == other;
        public override int GetHashCode() => Index;
    }
}
namespace Unity.Mathematics
{
    public struct int2 { public int x,y; public int2(int x,int y) {this.x=x;this.y=y;} public static int2 operator -(int2 a,int2 b)=>new int2(a.x-b.x,a.y-b.y); }
    public struct float2 { public float x,y; public static explicit operator float2(int2 a)=>new float2{x=a.x,y=a.y}; }
    public static class math { public static int cmax(int2 v)=>Math.Max(v.x,v.y); public static int2 abs(int2 v)=>new int2(Math.Abs(v.x),Math.Abs(v.y)); public static int max(int a,int b)=>Math.Max(a,b); public static float distance(float2 a,float2 b)=>(float)Math.Sqrt((a.x-b.x)*(a.x-b.x)+(a.y-b.y)*(a.y-b.y)); }
}
namespace UnityEngine { public static class Time { public static int frameCount; public static float realtimeSinceStartup; } }
public enum ObjectID { None = 0 }
public sealed class TunnelPlan
{
    public int toolShortRed, totalHits; public bool walkOnly; public readonly List<int2> path = new List<int2>();
    public readonly List<int2> walls = new List<int2>(); public readonly Dictionary<int2, int> breaks = new Dictionary<int2, int>();
    public bool Open => walls.Count == 0;   // crossfill 검수 I1: the real one is walls 0 and fills 0 (no fill tile here)
    public static bool RetreatWantsWalk(TunnelPlan dig) => dig != null && !dig.Open;   // crossfill2 검수5 I1: the real one adds a far-leg pocket (no far leg here)
}
public sealed class AICandidate { }
public sealed class AIObservation
{
    public int2 pos;
    public int health;   // 검수 1 M1: the health the danger check compares
    public float time;
    public readonly List<SeenEnemy> enemies = new List<SeenEnemy>();
    public static AIObservation Take(World world, Entity player, bool force, bool grid = false) => new AIObservation();
}
public sealed class SeenEnemy { public Entity entity; public float dist; }
public static class AIMemory { public static void Observe(World world, Entity player, float now, bool force) { } }
public static class AITravel { public static int MapRev; public static void ObserveView(World world, Entity player, bool force = false) { } }
// 3-지연.md / 6-끊김수정.md: the frame profiler is the real one (linked in the csproj since the live3 merge into scene-s0).
public static class AIGoals { }
public static class AIEdge
{
    public static bool PlanActive, BreachPending;
    public static bool LastAssessedCannotCome(Entity entity) => false;
    public static int2 StandTile(World world, int2 pos) => pos;
}
public static class AIBody { public static int2 Pos(World world, Entity player) => default; public static AISkill Current; }   // 사실 수정 2026-11-09: the running action a preparation is built around
public enum SkillStatus { Running, Done, Failed }
public class AISkill { public SkillStatus Status; public string Key = ""; }
public static class AITunnel
{
    public static int LastToolShortRed, Calls, DirectCalls;
    public static AITunnelSearch.PlanBlockKind LastBlockKind;
    public static bool LastUnseenBlocked;
    internal sealed class MaterialPlans : IDisposable
    {
        internal bool Closed;
        internal int Calls;
        internal (string file, int line) Site;
        public void Dispose() => Closed = true;
    }
    internal static TunnelPlan PlanMaterial(World world, Entity player, int2 target, out string why, MaterialPlans materialPlans, string callerFile, int callerLine)
    {
        materialPlans.Calls++;
        materialPlans.Site = (callerFile, callerLine);
        return Plan(world, player, target, out why, callerFile: callerFile, callerLine: callerLine);
    }
    public sealed class PlanBatch
    {
        public static bool WindowOff, MergeOff;
        public bool Changed;
        public int SearchCount, CapturedTileCount;
        public int WindowRadius = 40, FarPlans;   // 모드성능 S4: PREP window= far= (the real one: AITunnel.PlanBatch)
        public long ExpandedTotal;
        public string Reason => "terrain changed";
        public int2 Start => default;
        public bool StepCapture(int budget) => true;
        public bool SearchesReady;
        public bool StepSearches(int budget) { SearchesReady = true; return true; }
        public PlanJob BeginSinglePlan(int2 target, int damage = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, bool strictEdge = false, int maxFills = -1) { Calls++; if (walkOnly) WalkOnlyCalls++; var p = Make(target, walkOnly, noExplosive, allowEdge, closeWall, strictEdge, maxFills); return new PlanJob(p, p == null && UnseenByTarget != null && UnseenByTarget(target)) { Throws = ThrowOnStep != null && ThrowOnStep(target) }; }
        public PlanJob BeginPlan(int2 target, int damage = -1, bool allowEdge = false) { Calls++; var p = Make(target, false); return new PlanJob(p, p == null && UnseenByTarget != null && UnseenByTarget(target)); }
        public string MergeSummary() { if (released) ReadAfterRelease++; return "0/0/0/0"; }   // mergesearch: the PREP merge= field (the real one: AITunnel.PlanBatch)
        // alloc1 (impl-5.md A1·A2): the preparation gives its batch back once, after the PREP counts were read
        bool released; public static int Releases, DoubleReleases, ReadAfterRelease;
        public void Release() { if (released) DoubleReleases++; released = true; Releases++; }
    }
    public static PlanBatch BeginBatch(World world, Entity player, int2 pos) => new PlanBatch { Changed = AIBrain.ChangeTerrainAtCapture };
    public static PlanBatch BeginSyncBatch(World world, Entity player) => new PlanBatch();
    public static TunnelPlan PlanInBatch(ref PlanBatch batch, World world, Entity player, int2 target, out string why, bool walkOnly = false, string callerFile = "", int callerLine = 0)
        => Plan(world, player, target, out why, walkOnly: walkOnly, callerFile: callerFile, callerLine: callerLine);
    // 검수 F1 checks: the route a target gets (dig plan or walk-only plan); default an open route
    public static Func<int2, bool, TunnelPlan> Planner;
    public static Func<int2, bool> UnseenByTarget;
    public static Func<int2, bool, bool, bool, Func<int2, ObjectID, bool>, bool, int, TunnelPlan> PolicyPlanner;
    public static int WalkOnlyCalls;
    private static TunnelPlan Make(int2 target, bool walkOnly, bool noExplosive = false, bool allowEdge = false, Func<int2, ObjectID, bool> closeWall = null, bool strictEdge = false, int maxFills = -1)
    {
        var p = PolicyPlanner != null ? PolicyPlanner(target, walkOnly, noExplosive, allowEdge, closeWall, strictEdge, maxFills)
            : Planner != null ? Planner(target, walkOnly) : new TunnelPlan();
        if (p != null) p.walkOnly = walkOnly;
        return p;
    }
    public sealed class PlanJob
    {
        private readonly TunnelPlan result;
        private readonly bool unseenBlocked;
        public PlanJob() { result = new TunnelPlan(); }
        public PlanJob(TunnelPlan result, bool unseenBlocked = false) { this.result = result; this.unseenBlocked = unseenBlocked; }
        public bool Changed => false;
        public TunnelPlan Result => result;
        public string Reason => "stub";
        public AITunnelSearch.PlanBlockKind BlockKind => result == null ? AITunnelSearch.PlanBlockKind.Other : AITunnelSearch.PlanBlockKind.None;
        public bool UnseenBlocked => unseenBlocked;
        public bool Throws;   // 6-끊김수정.md: a stepped search that fails (prewarm exception case)
        public bool Step(int budget) { if (Throws) throw new InvalidOperationException("injected search failure"); return true; }
        public void RunUntilDone() { }
        public void Abandon() { Abandoned++; }
    }
    public static Func<int2, bool> ThrowOnStep;
    public static int Abandoned;
    public static TunnelPlan Plan(World world, Entity player, int2 target, out string why, int damage = -1, bool allowEdge = false, bool walkOnly = false, bool noExplosive = false, Func<int2, ObjectID, bool> closeWall = null, bool strictEdge = false, int maxFills = -1, string callerFile = "", int callerLine = 0) { Calls++; DirectCalls++; if (walkOnly) WalkOnlyCalls++; why="stub"; var p = Make(target, walkOnly, noExplosive, allowEdge, closeWall, strictEdge, maxFills); LastUnseenBlocked = p == null && UnseenByTarget != null && UnseenByTarget(target); return p; }
    public static PlanJob BeginPlan(World world, Entity player, int2 target, int damage = -1, bool allowEdge = false) => new PlanJob();
}
public sealed class MoveRunParams
{
    public const int DefaultDigBlindMaxWalls = 16, DefaultDigBlindMaxFills = 16, DefaultDigBlindMaxWalkTiles = 200;
    public float DriftTiles = 10f, BlindRoundTimeoutSeconds = 90f;
    public int DigBlindMaxWalls = DefaultDigBlindMaxWalls, DigBlindMaxFills = DefaultDigBlindMaxFills, DigBlindMaxWalkTiles = DefaultDigBlindMaxWalkTiles;
    public bool DigBlindUnlimitedWalls;
    public float DigPendingWaitSeconds = 2f;
    public MoveRunParams Clone() => (MoveRunParams)MemberwiseClone();
    public static readonly MoveRunParams Default = new MoveRunParams();
}
public static class WayMemoryParams { public const float DefaultBlindNearSeconds = 300f; }
// scene replay S0b: the window and the scene events the scheduler touches (the real ones: AILiveWorld.cs, AISceneLog.cs)
public sealed class AILiveWorld { public static AILiveWorld Active; public AIWCapture Capture; public double SnapMs; }
// S0 code review F1: the wide capture and the hooks' time the scheduler leaves out of its budget, and the event wrapper
public sealed class AIWCapture { public double Ms, HookMs, StateMs, MemMs, TileMs; public AIWState.Frame Frame; }
public static class AIWState { public static double HookMs; public sealed class Frame { public bool Reset; } }
public static partial class AIBrain { internal sealed class FarmBuildBox { } internal sealed class MaintBuildBox { } internal struct FollowHostState { } }
public static class AISceneLog { public static bool On = true; public static void ObservationCost(double ms) { } }
public static class AIPlayerSpikeMod
{
    public static int Errors;
    public static void Log(string text) { }
    public static void LogError(string text, Exception error) { Errors++; }
}
