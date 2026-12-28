// merge-search-tests `pool` / `check`: the single search's pooled tables (AITunnelSearch.FindJob.Scratch, PlanJob.JobScratch) on the
// real AITunnel plans. Built only when the tree has PlanJob.JobScratch.
//   S1  four members' body plans stepped alternately on used tables, with one plan abandoned and one batch released mid-way = each
//       plan alone on new tables
//   S2  the tables go back once whichever comes first (the end, a changed world, Abandon, the batch's Release, an exception), also a
//       plan's own no-fill plan's; a read after it throws; the pools stay bounded
//   S3  a whole window's plan allocates at most 50 KB from the second on
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Mathematics;
using Job = AITunnel.PlanJob;
using Random = System.Random;
using Sets = AITunnel.PlanJob.JobScratch;
using Tables = AITunnelSearch.FindJob.Scratch;

public static class SearchPoolCheck
{
    const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly PropertyInfo ChildProp = typeof(Job).GetProperty("noFillJob", Hidden);
    static readonly FieldInfo SearchField = typeof(Job).GetField("search", Hidden);
    static Job Child(Job job) => (Job)ChildProp.GetValue(job);
    static readonly FillItem Dirt2 = new FillItem(1, 2, false, true, true, false);

    static int failures;
    static void Check(bool ok, string what) { if (!ok) failures++; Console.WriteLine((ok ? "  [OK] " : "  [FAIL] ") + what); }
    static bool Throws(Action a) { try { a(); return false; } catch (Exception) { return true; } }
    static void ClearPools() { Tables.ClearPool(); Sets.ClearPool(); }
    static bool Pooled(int tables, int sets) => Tables.Pooled == tables && Sets.Pooled == sets;
    static string Counts() => $"{Tables.Pooled}/{Sets.Pooled}";

    // walls, water, unseen ground and edge walls; a water band across the whole map that the two blocks in the bag cannot fill
    static void Cave(Random r)
    {
        AllocBench.ResetSim();
        Program.Open(r, 90, 0.08 + 0.15 * r.NextDouble());
        Sim.EdgeActive = r.Next(4) > 0;
        Sim.ViewRadius = 8 + r.Next(40);
        for (int x = 0; x < 90; x++)
            for (int y = 0; y < 90; y++)
            {
                var t = new int2(x, y); var c = Sim.Map[t]; double p = r.NextDouble();
                if (x >= 50 && x < 54 || p < 0.03) c.Kind = K.Water;
                c.Map = AITravel.MapWalk;
                c = p > 0.96 ? new SimCell { Kind = c.Kind, Tileset = c.Tileset, Map = AITravel.MapUnknown } : Sim.Observe(c);
                c.Edge = c.Kind == K.Wall && r.Next(4) == 0;
                Sim.Map[t] = c;
            }
    }

    static Job Member(int k, float3 at, int2 target) =>
        k == 0 ? AITunnel.BeginBodyPlan(Program.Server, Program.Player, at, target, closeWall: (t, o) => o == ObjectID.IronWall)
        : k == 1 ? AITunnel.BeginBodyPlan(Program.Server, Program.Player, at, target, maxFills: 3)
        : k == 2 ? AITunnel.BeginBodyPlan(Program.Server, Program.Player, at, target, walkOnly: true, closeWall: BodyPlanBench.CloseNone)
        : AITunnel.BeginBodyPlan(Program.Server, Program.Player, at, target, banFill: (t, kind) => t.y % 7 == 0);

    static void Members(int seed, int n)
    {
        int same = 0, total = 0, children = 0, twoPass = 0;
        for (int s = 0; s < n; s++)
        {
            var r = new Random(seed * 31 + s);
            Cave(r);
            AITunnel.PlanBatch.FillCapsFor = (w, p, pos) => { var c = new FillCaps(); c.Items.Add(Dirt2); return c; };
            var at = Enumerable.Range(0, 4).Select(k => new float3(30 + r.Next(18), 0, 25 + r.Next(40))).ToArray();
            var targets = Enumerable.Range(0, 4).Select(k => new int2(5 + r.Next(80), 5 + r.Next(80))).ToArray();
            if (s % 2 == 0) Program.Box(targets[0], 3);

            var alone = new string[4];
            for (int k = 0; k < 4; k++)
            {
                ClearPools();
                var job = Member(k, at[k], targets[k]); job.RunUntilDone();
                alone[k] = BodyPlanBench.Line(job);
                if (Child(job) != null) children++;
                if (Program.InnerPlan(job).passes == 2) twoPass++;
            }

            for (int k = 0; k < 3; k++) Member(k, at[3 - k], targets[k]).RunUntilDone();
            var jobs = Enumerable.Range(0, 4).Select(k => Member(k, at[k], targets[k])).ToArray();
            var abandoned = Member(0, at[1], targets[2]);
            var batch = AITunnel.BeginBatch(Program.Server, Program.Player, at[2]); while (!batch.StepCapture(32)) { }
            var dropped = batch.BeginSinglePlan(targets[3], closeWall: BodyPlanBench.CloseNone);
            abandoned.Step(1 + r.Next(600)); dropped.Step(1 + r.Next(600));
            var live = Enumerable.Range(0, 4).ToList();
            int turn = 0;
            while (live.Count > 0)
            {
                int i = r.Next(live.Count);
                if (jobs[live[i]].Step(1 + r.Next(40))) live.RemoveAt(i);
                turn++;
                if (turn == 20) abandoned.Abandon();
                if (turn == 40) batch.Release();
            }
            abandoned.Abandon(); batch.Release();
            for (int k = 0; k < 4; k++)
            {
                total++;
                string mixed = BodyPlanBench.Line(jobs[k]);
                if (mixed == alone[k]) same++;
                else if (total - same <= 3) { Console.WriteLine($"  scenario {s} member {k}\n    alone: {alone[k]}\n    mixed: {mixed}"); }
            }
        }
        AITunnel.PlanBatch.FillCapsFor = null;
        Check(same == total && children > 0 && twoPass > 0, $"S1 four members' plans stepped alternately on used tables = each alone on new ones ({same}/{total}; with a no-fill plan {children}, two passes {twoPass})");
    }

    static void Returns()
    {
        // the end, then Abandon
        var target = BodyPlanBench.Build(true, true);
        ClearPools();
        var job = BodyPlanBench.Begin(target); job.RunUntilDone();
        var search = (AITunnelSearch.FindAvoidingEdgeJob)SearchField.GetValue(job);
        bool end = Pooled(2, 1); string endN = Counts();
        job.Abandon(); job.Abandon();
        Check(end && Pooled(2, 1), $"S2a a finished two-pass plan gives its tables back once, also with Abandon after it ({endN}, then {Counts()})");
        Check(Throws(() => _ = job.Visited) && Throws(() => search.FirstSearch.ParentOf((61, 60))) && Throws(() => search.SecondSearch.ParentOf((61, 60))) && search.EdgeClosed > 0,
            "S2b its asked tiles, distances and parents throw after that; the closed edge walls' count stays");

        // Abandon mid-search
        ClearPools();
        job = BodyPlanBench.Begin(target); job.Step(300);
        bool held = Pooled(0, 0) && job.Visited.Count > 0;
        job.Abandon(); bool back = Pooled(1, 1); job.Abandon();
        Check(held && back && Pooled(1, 1) && Throws(() => _ = job.Visited), $"S2c a plan abandoned mid-search gives them back once ({Counts()})");

        // the batch's Release alone, with one plan finished and one dropped
        ClearPools();
        var batch = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos); while (!batch.StepCapture(32)) { }
        batch.BeginSinglePlan(target, closeWall: BodyPlanBench.CloseNone).RunUntilDone();
        bool done = Pooled(2, 1);
        var dropped = batch.BeginSinglePlan(new int2(30, 90), closeWall: BodyPlanBench.CloseNone); dropped.Step(300);
        bool taken = Pooled(1, 0);
        batch.Release(); bool released = Pooled(2, 1);
        dropped.Abandon(); batch.Release();
        Check(done && taken && released && Pooled(2, 1) && Throws(() => _ = dropped.Visited), $"S2d a plan dropped without Abandon gives them back at the batch's Release, once ({done}, {taken}, {released}, {Counts()})");

        // an exception in the search, then Abandon
        target = BodyPlanBench.Build(false, false);
        ClearPools();
        Sim.ThrowAt = new int2(63, 60);
        job = BodyPlanBench.Begin(target);
        bool threw = Throws(() => job.RunUntilDone()); Sim.ThrowAt = null;
        job.Abandon();
        Check(threw && Pooled(1, 1), $"S2e a plan whose read threw gives them back at Abandon ({threw}, {Counts()})");

        // the world changed before the validation
        ClearPools();
        int reads = 0; var watch = new int2(61, 60);
        Sim.BeforeRead = t =>
        {
            if (!math.all(t == watch) || ++reads != 2) return;
            var c = Sim.Map[t]; c.Kind = c.Kind == K.Wall ? K.Open : K.Wall; c.Tileset = 1; Sim.Map[t] = c;
        };
        job = BodyPlanBench.Begin(target); job.RunUntilDone(); Sim.BeforeRead = null;
        Check(job.Changed && Pooled(1, 1), $"S2f a plan ended by a changed tile gives them back ({job.Changed}, {Counts()})");

        // a plan and its own no-fill plan
        BodyPlanBench.Build(false, false);
        for (int x = 70; x < 74; x++) for (int y = 0; y < 120; y++) Sim.Map[new int2(x, y)] = Sim.Observe(new SimCell { Kind = K.Water, Mem = true, Map = AITravel.MapWalk });
        BodyPlanBench.Open(new int2(80, 60));
        AITunnel.PlanBatch.FillCapsFor = (w, p, pos) => { var c = new FillCaps(); c.Items.Add(Dirt2); return c; };
        ClearPools();
        job = BodyPlanBench.Begin(new int2(80, 60));
        while (!job.IsCompleted && (Child(job) == null || Child(job).Visited.Count == 0)) job.Step(1);
        bool apart = !job.IsCompleted && !ReferenceEquals(job.Visited, Child(job).Visited) && Pooled(0, 0);
        job.Abandon(); bool both = Pooled(2, 2); job.Abandon();
        Check(apart && both && Pooled(2, 2), $"S2g a plan and its no-fill plan hold tables of their own, both back at Abandon ({apart}, {Counts()})");
        ClearPools();
        job = BodyPlanBench.Begin(new int2(80, 60)); job.RunUntilDone();
        Check(Child(job) != null && Pooled(2, 2), $"S2h both back at the end ({Counts()})");
        AITunnel.PlanBatch.FillCapsFor = null;

        // the bound, and leaving the world
        ClearPools();
        var many = new List<Job>();
        for (int i = 0; i < 12; i++) { var j = BodyPlanBench.Begin(new int2(100, 100)); j.Step(200); many.Add(j); }
        foreach (var j in many) j.Abandon();
        bool bounded = Pooled(Tables.PoolMax, Sets.PoolMax);
        AITunnel.ClearPools();
        Check(bounded && Pooled(0, 0), $"S2i 12 live plans leave at most {Tables.PoolMax} tables and {Sets.PoolMax} sets; ClearPools empties both");
    }

    static void Bytes()
    {
        foreach (var (name, walledIn, edge) in BodyPlanBench.Cases)
        {
            var target = BodyPlanBench.Build(walledIn, edge);
            ClearPools();
            long first = BodyPlanBench.Bytes(target, out var job), worst = 0;
            for (int i = 0; i < 5; i++) worst = Math.Max(worst, BodyPlanBench.Bytes(target, out job));
            int tiles = job.Batch.CapturedTileCount, least = walledIn ? 6400 : 5000;
            Check(worst <= 50 * 1024 && tiles >= least && Program.InnerPlan(job).passes == (edge ? 2 : 1),
                $"S3 {name}: {tiles} tiles, first {first} B, then at most {worst} B (limit {50 * 1024})");
        }
    }

    public static int Run(int seed, int n)
    {
        failures = 0;
        AIObjects.FrameBlocked = null; AIObjects.FrameOccupied = null; AIObjects.FrameBreakables = null;
        AITunnel.PlanBatch.FrameClock = null; AITunnel.PlanBatch.FillCapsFor = null;
        Sim.BeforeRead = null; Sim.ThrowAt = null; Sim.ThrowAlways = false; Sim.Gen = null; Sim.HostDoors.Clear(); AIBody.PlanTool = null;
        Program.KeepVisited(false);
        try { Members(seed, n); Returns(); Bytes(); }
        catch (Exception e) { failures++; Console.WriteLine("  [FAIL] " + e); }
        finally
        {
            Program.KeepVisited(true);
            AITunnel.PlanBatch.FillCapsFor = null; Sim.BeforeRead = null; Sim.ThrowAt = null;
            AllocBench.ResetSim(); ClearPools();
        }
        Console.WriteLine(failures == 0 ? "SEARCH POOL CHECKS OK" : $"SEARCH POOL CHECKS FAILED ({failures})");
        return failures;
    }
}
