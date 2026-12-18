// Stage 1 merge-search checks: BeginBodyPlan pooled batch release/reuse (normal, phase 9 Changed, Abandon)
// and FrontierJob.Step(n, maxMs) time-budget slicing equivalence.
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Tiles = AITunnel.PlanBatch.TileScratch;
using FScratch = AITunnel.FrontierJob.FrontierScratch;

public static class PerfStage1Check
{
    static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }

    static void ResetSim(float viewRadius = 8f)
    {
        Sim.Map = new Dictionary<int2, SimCell>();
        Sim.Gen = null;
        Sim.BeforeRead = null;
        Sim.OnTileRead = null;
        Sim.Breakables = new Dictionary<int2, (int, int, ObjectID, int, int)>();
        Sim.Walls = new Dictionary<int, (bool, int, int, ObjectID)>
        {
            [1] = (true, 20, 0, ObjectID.DirtWall),
            [2] = (true, 20, 0, ObjectID.BombWall),
            [9] = (false, 0, 0, ObjectID.None),
        };
        Sim.Roots = new Dictionary<int, (bool, int, int, ObjectID)>();
        Sim.Explosive = new HashSet<ObjectID> { ObjectID.BombWall };
        Sim.HostDoors = new HashSet<int2>();
        Sim.Pos = new float3(0f, 0f, 0f);
        Sim.ViewRadius = viewRadius;
        Sim.HalfExtents = new float2(15f, 8.5f);
        Sim.EdgeActive = false;
        Sim.EdgeVersion = 0;
        Sim.Effect = 0;
        Sim.ThrowAt = null;
        Sim.ThrowAlways = false;
        Sim.Reads.Clear();
        Sim.EdgeAsks.Clear();
        Sim.PlaceLog.Clear();
        Sim.Grid = null;
        AITravel.TestOnlyNothingNew = false;
        AITunnel.PlanBatch.FillCapsFor = null;
        AITunnel.PlanBatch.WindowOff = false;
        AIObjects.FrameBlocked = null;
        AIObjects.FrameBreakables = null;
    }

    static void SetFloor(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk, Why = AIMapWhy.Walk };

    static void SetWall(int x, int y, int tileset = 1)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Wall, Tileset = tileset, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Wall, HasMemTileset = true, MemTileset = (byte)tileset };

    static void BuildCorridor(int length)
    {
        ResetSim(viewRadius: 8f);
        for (int x = -1; x <= length + 1; x++)
        {
            SetFloor(x, 0);
            SetWall(x, 1);
            SetWall(x, -1);
        }
        SetWall(-2, 0);
        SetWall(length + 2, 0);
    }

    static void CheckPoolCaps()
    {
        Require(Tiles.KeepMaxTiles == (1 << 14), $"TileScratch.KeepMaxTiles expected {1 << 14}, got {Tiles.KeepMaxTiles}");
        Require(FScratch.KeepMaxNodes == (1 << 17), $"FrontierScratch.KeepMaxNodes expected {1 << 17}, got {FScratch.KeepMaxNodes}");
    }

    static void CheckBeginBodyPlanReleaseAndReuse()
    {
        BuildCorridor(12);
        Tiles.ClearPool();
        long reused0 = Tiles.Reused;

        var job1 = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(10, 0));
        Require(job1.Batch.Pooled && !job1.Batch.Released, "BeginBodyPlan must start with a pooled, unreleased batch");
        job1.RunUntilDone();
        Require(job1.IsCompleted && job1.Batch.Released && job1.ValidationCompleted && !job1.Changed && job1.Result != null,
            "BeginBodyPlan normal completion must release its pooled batch and preserve result/validation state");
        Require(Tiles.Pooled >= 1, "completed BeginBodyPlan must return TileScratch to pool");

        var job2 = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(10, 0));
        job2.RunUntilDone();
        Require(Tiles.Reused > reused0 && job2.Batch.Released && job2.Result != null,
            "second BeginBodyPlan must reuse pooled TileScratch and release on completion");

        // Synchronous AITunnel.Plan also uses pooled batch and returns it.
        long reusedBeforeSync = Tiles.Reused;
        var syncPlan = AITunnel.Plan(Program.Server, Program.Player, new int2(10, 0), out _);
        Require(syncPlan != null && Tiles.Reused > reusedBeforeSync && Tiles.Pooled >= 1,
            "AITunnel.Plan must reuse and release pooled TileScratch");
    }

    static void CheckPhase9ChangedReleasesAndPreservesReason()
    {
        BuildCorridor(12);
        Tiles.ClearPool();
        var watchTile = new int2(1, 0);
        int readsOfTile = 0;
        Sim.BeforeRead = t =>
        {
            if (math.all(t == watchTile) && ++readsOfTile == 2)
                SetWall(watchTile.x, watchTile.y, 1);
        };

        var job = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(10, 0));
        job.RunUntilDone();
        Sim.BeforeRead = null;

        Require(job.IsCompleted, "phase 9 changed job must complete");
        Require(job.Batch.Released, "phase 9 changed BeginBodyPlan must release owned batch");
        Require(job.Changed, "phase 9 changed BeginBodyPlan must preserve Changed=true after batch release");
        Require(!string.IsNullOrEmpty(job.Reason) && !string.IsNullOrEmpty(job.ReasonShape),
            $"phase 9 changed BeginBodyPlan must preserve Reason/ReasonShape after batch release (reason='{job.Reason}')");
        Require(job.Result == null, "phase 9 changed BeginBodyPlan must expose null Result");
        Require(Tiles.Pooled >= 1, "phase 9 changed BeginBodyPlan must return TileScratch to pool");
    }

    static void CheckAbandonReleasesDuringSearchAndValidation()
    {
        // 1) Abandon mid-search (before case 8 sets jobReleased=true)
        BuildCorridor(24);
        Tiles.ClearPool();
        var midSearch = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(22, 0));
        bool doneSearch = midSearch.Step(2);
        Require(!doneSearch && !midSearch.Batch.Released, "mid-search job should still be running after 2 units");
        midSearch.Abandon();
        midSearch.Abandon();
        Require(midSearch.Batch.Released && Tiles.Pooled == 1, "Abandon mid-search (including double Abandon) must return exactly 1 batch to pool");
        midSearch.Step(1);
        midSearch.BeginValidation();
        Require(midSearch.StepValidation(1), "post-Abandon Step/BeginValidation/StepValidation must not throw NRE");

        // 2) Abandon mid-validation (after case 8 sets jobReleased=true, on >32 read tiles so validation takes >1 step)
        BuildCorridor(40);
        Tiles.ClearPool();
        var midVal = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(38, 0));
        int guard = 0;
        while (!midVal.IsCompleted && midVal.LastValidationWork == 0 && ++guard < 20000)
            midVal.Step(1);
        Require(!midVal.IsCompleted && midVal.LastValidationWork > 0 && !midVal.Batch.Released,
            $"expected job paused mid-validation (done={midVal.IsCompleted}, valWork={midVal.LastValidationWork}, released={midVal.Batch.Released})");
        midVal.Abandon();
        midVal.Abandon();
        Require(midVal.Batch.Released && Tiles.Pooled == 1,
            "Abandon mid-validation (after jobReleased=true, including double Abandon) must return exactly 1 batch to pool");
        midVal.Step(1);
        midVal.BeginValidation();
        Require(midVal.StepValidation(1), "post-Abandon mid-validation calls must not throw NRE");
    }

    static void CheckExceptionPathReleasesPool()
    {
        // 1) Synchronous AITunnel.Plan exception path releases pooled batch via finally { job.Abandon(); }.
        BuildCorridor(12);
        Tiles.ClearPool();
        Sim.ThrowAt = new int2(3, 0);
        Sim.ThrowAlways = true;
        bool syncThrew = false;
        try { AITunnel.Plan(Program.Server, Program.Player, new int2(10, 0), out _); }
        catch (InvalidOperationException) { syncThrew = true; }
        finally { Sim.ThrowAt = null; Sim.ThrowAlways = false; }
        Require(syncThrew && Tiles.Pooled == 1, $"AITunnel.Plan exception path must release pooled batch (threw={syncThrew}, pooled={Tiles.Pooled})");

        // 2) BeginBodyPlan exception path releases pooled batch when caller calls Abandon() (as AIBodyPlans.Run does).
        BuildCorridor(12);
        Tiles.ClearPool();
        Sim.ThrowAt = new int2(3, 0);
        Sim.ThrowAlways = true;
        var bodyJob = AITunnel.BeginBodyPlan(Program.Server, Program.Player, Sim.Pos, new int2(10, 0));
        bool bodyThrew = false;
        try { bodyJob.RunUntilDone(); }
        catch (InvalidOperationException) { bodyThrew = true; bodyJob.Abandon(); }
        finally { Sim.ThrowAt = null; Sim.ThrowAlways = false; }
        Require(bodyThrew && bodyJob.Batch.Released && Tiles.Pooled == 1,
            $"BeginBodyPlan exception path must release pooled batch on Abandon (threw={bodyThrew}, released={bodyJob.Batch.Released}, pooled={Tiles.Pooled})");
    }

    static void CheckClearPools()
    {
        Require(Tiles.Pooled >= 1 && FScratch.Pooled >= 1,
            $"expected both pools populated before ClearPools (tiles={Tiles.Pooled}, frontier={FScratch.Pooled})");
        AITunnel.ClearPools();
        Require(Tiles.Pooled == 0 && FScratch.Pooled == 0,
            $"AITunnel.ClearPools must empty both pools (tiles={Tiles.Pooled}, frontier={FScratch.Pooled})");
    }

    static void CheckFrontierTimeBudgetEquivalence()
    {
        ResetSim(viewRadius: 4f);
        // Build a 31x31 observed grid surrounded by unknown tiles on the east/north/south so both walk BFS and Dijkstra run meaningfully.
        for (int x = -15; x <= 15; x++)
        {
            for (int y = -15; y <= 15; y++)
            {
                if (x == 6 && y >= -10 && y <= 10) SetWall(x, y, 1);
                else if (y == 8 && x >= -10 && x <= 4) SetWall(x, y, 1);
                else if (x == -15 || y == -15) SetWall(x, y, 1);
                else SetFloor(x, y);
            }
        }
        Sim.SyncGrid();

        var full = new AITunnel.FrontierJob(Program.Server, Program.Player, null, allowEdge: false);
        while (!full.Step(100000, 0)) { }

        var sliced = new AITunnel.FrontierJob(Program.Server, Program.Player, null, allowEdge: false);
        int slices = 0;
        while (!sliced.Step(100000, 0.0001))
        {
            slices++;
            Require(slices < 200000, "FrontierJob.Step with tiny maxMs failed to make forward progress");
        }

        Require(slices > 1, $"expected maxMs budget to split FrontierJob across multiple calls (slices={slices})");
        Require(full.Done && sliced.Done, "both FrontierJob runs must finish");
        Require(full.Expanded == sliced.Expanded && full.WalkComplete == sliced.WalkComplete,
            $"FrontierJob stats differ: full=({full.Expanded},{full.WalkComplete}) sliced=({sliced.Expanded},{sliced.WalkComplete})");
        Require(full.Blocked.Explosive == sliced.Blocked.Explosive
                && full.Blocked.BaseEdge == sliced.Blocked.BaseEdge
                && full.Blocked.Placed == sliced.Blocked.Placed
                && full.Blocked.FillLimit == sliced.Blocked.FillLimit
                && full.Blocked.FillShort == sliced.Blocked.FillShort,
            "FrontierJob Blocked counts differ between full and maxMs-sliced runs");
        Require(full.Result != null && sliced.Result != null && full.Result.Count == sliced.Result.Count && full.Result.Count > 0,
            $"FrontierJob Result count differs (full={full.Result?.Count}, sliced={sliced.Result?.Count})");
        for (int i = 0; i < full.Result.Count; i++)
        {
            var a = full.Result[i];
            var b = sliced.Result[i];
            Require(math.all(a.t == b.t) && a.dir == b.dir && a.novelty == b.novelty && a.cost == b.cost && a.deep == b.deep && a.walkReachable == b.walkReachable,
                $"FrontierJob Result[{i}] differs between full and maxMs-sliced runs");
        }
        Console.WriteLine($"perf-s1 frontier ms-budget: {slices} slices, {full.Expanded} expanded, {full.Result.Count} ends identical");
    }

    public static int Run()
    {
        try
        {
            CheckPoolCaps();
            CheckBeginBodyPlanReleaseAndReuse();
            CheckPhase9ChangedReleasesAndPreservesReason();
            CheckAbandonReleasesDuringSearchAndValidation();
            CheckExceptionPathReleasesPool();
            CheckFrontierTimeBudgetEquivalence();
            CheckClearPools();
            Console.WriteLine("PERF STAGE 1 CHECKS OK");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"PERF STAGE 1 CHECKS FAILED: {e}");
            return 1;
        }
        finally
        {
            ResetSim();
        }
    }
}
