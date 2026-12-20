// Stage 3A merge-search checks: same-frame PlanBatch fast reuse, incremental StepValidation,
// frame-change full-validation fallback, invalidation guards, and FrontierJob Manhattan-160 range cap.
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Tiles = AITunnel.PlanBatch.TileScratch;

public static class PerfStage3ACheck
{
    static void Require(bool ok, string msg)
    {
        if (!ok) throw new InvalidOperationException(msg);
    }

    static void ResetSim(float viewRadius = 12f)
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
        AITravel.MapRev = 0;
        AITravel.TestOnlyNothingNew = false;
        AITunnel.PlanBatch.FrameClock = null;
        AITunnel.PlanBatch.FillCapsFor = null;
        AITunnel.PlanBatch.AvoidZonesFor = null;
        AITunnel.PlanBatch.WindowOff = false;
        AITunnel.PlanBatch.MergeOff = false;
        AIObjects.FrameBlocked = null;
        AIObjects.FrameOccupied = null;
        AIObjects.FrameBreakables = null;
    }

    static void SetFloor(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk, Why = AIMapWhy.Walk };

    static void SetWall(int x, int y, int tileset = 1)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Wall, Tileset = tileset, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Wall, HasMemTileset = true, MemTileset = (byte)tileset };

    static void BuildCorridor(int xMax)
    {
        for (int x = -1; x <= xMax; x++)
        {
            SetFloor(x, 0);
            SetWall(x, -1, tileset: 9);
            SetWall(x, 1, tileset: 9);
        }
        SetWall(-2, 0, tileset: 9);
        SetWall(xMax + 1, 0, tileset: 9);
    }

    static void CaptureFrameObjects()
    {
        AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>();
        AIObjects.FrameBlocked = AIObjects.BlockedInViewAt(Program.Server, Program.Player, Sim.Pos, AIObjects.FrameBreakables);
        AIObjects.FrameOccupied = new HashSet<int2>(AIObjects.FrameBlocked);
    }

    static void CheckSameFrameFastReuseAndIncrementalValidation()
    {
        ResetSim(viewRadius: 12f);
        BuildCorridor(30);
        CaptureFrameObjects();
        AITunnel.ClearPools();

        int frame = 100;
        AITunnel.PlanBatch.FrameClock = () => frame;
        try
        {
            using (var mp = new AITunnel.MaterialPlans())
            {
                long taken0 = Tiles.Taken;
                Sim.Reads.Clear();
                var j1 = mp.Run(Program.Server, Program.Player, new int2(8, 0));
                int reads1 = Sim.Reads.Count;
                int cap1 = j1.Batch.CapturedTileCount;
                Require(j1.Result != null && j1.ValidationCompleted && !j1.Changed
                    && Tiles.Taken == taken0 + 1 && reads1 == 2 * cap1,
                    $"first run must capture once and validate all tiles (taken={Tiles.Taken - taken0}, reads={reads1}, cap={cap1})");

                // Second target on the same frame: fast reuse skips StepCapture and validates only newly read tiles
                long takenBefore2 = Tiles.Taken;
                Sim.Reads.Clear();
                var j2 = mp.Run(Program.Server, Program.Player, new int2(20, 0));
                long takenAfter2 = Tiles.Taken;
                int reads2 = Sim.Reads.Count;
                int cap2 = j2.Batch.CapturedTileCount;
                int newTiles2 = cap2 - cap1;
                var stand2 = AITunnel.Plan(Program.Server, Program.Player, new int2(20, 0), out _);
                Require(j2.Result != null && stand2 != null && j2.Result.path.Count == stand2.path.Count
                    && j2.Batch == j1.Batch && j2.ValidationCompleted && !j2.Changed
                    && takenAfter2 == takenBefore2
                    && newTiles2 > 0 && reads2 == 2 * newTiles2 && reads2 < newTiles2 + cap2,
                    $"same-frame second run must skip StepCapture and validate only newly read tiles (takenDelta={takenAfter2 - takenBefore2}, reads2={reads2}, newTiles2={newTiles2}, cap2={cap2})");

                // Third call on the same frame to an already-expanded target: 0 new tiles, 0 validation tile reads
                long takenBefore3 = Tiles.Taken;
                Sim.Reads.Clear();
                var j3 = mp.Run(Program.Server, Program.Player, new int2(14, 0));
                int reads3 = Sim.Reads.Count;
                Require(j3.Result != null && j3.Batch == j1.Batch && j3.ValidationCompleted && !j3.Changed
                    && Tiles.Taken == takenBefore3 && reads3 == 0,
                    $"same-frame hit on already-validated expansion must do 0 tile reads (takenDelta={Tiles.Taken - takenBefore3}, reads3={reads3})");

                // Frame advance: CanFastReuseSameFrame must be false and StepValidation must revalidate all readTiles
                frame = 101;
                long takenBefore4 = Tiles.Taken;
                Sim.Reads.Clear();
                var j4 = mp.Run(Program.Server, Program.Player, new int2(26, 0));
                int reads4 = Sim.Reads.Count;
                int cap4 = j4.Batch.CapturedTileCount;
                int newTiles4 = cap4 - cap2;
                Require(j4.Result != null && j4.Batch == j1.Batch && j4.ValidationCompleted && !j4.Changed
                    && Tiles.Taken == takenBefore4 + 1
                    && reads4 == newTiles4 + cap4,
                    $"frame-change run must re-capture and run full validation over all readTiles (takenDelta={Tiles.Taken - takenBefore4}, reads4={reads4}, expected={newTiles4 + cap4})");
            }
        }
        finally
        {
            AITunnel.PlanBatch.FrameClock = null;
        }
    }

    static void CheckFastReuseInvalidationGuards()
    {
        ResetSim(viewRadius: 12f);
        BuildCorridor(24);
        CaptureFrameObjects();

        int frame = 200;
        AITunnel.PlanBatch.FrameClock = () => frame;
        try
        {
            AITunnel.PlanBatch MakeValidatedBatch()
            {
                var b = new AITunnel.PlanBatch(Program.Server, Program.Player, null, checkMovement: true, pooled: true);
                while (!b.StepCapture(4096)) { }
                var j = new AITunnel.PlanJob(b, new int2(10, 0), -1, false, validateOnCompletion: true, useShared: false, material: true);
                j.RunUntilDone();
                Require(j.Result != null && b.ValidationCompleted && !b.Changed, "guard setup batch must validate cleanly");
                return b;
            }

            // Baseline: all invariants hold
            var b0 = MakeValidatedBatch();
            try
            {
                Require(b0.CanFastReuseSameFrame(Program.Server, Program.Player), "baseline same-frame batch must allow fast reuse");

                // FrameClock negative or null disables fast reuse
                frame = -1;
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "negative FrameClock must disable fast reuse");
                AITunnel.PlanBatch.FrameClock = null;
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "null FrameClock must disable fast reuse");
                frame = 200;
                AITunnel.PlanBatch.FrameClock = () => frame;
                Require(b0.CanFastReuseSameFrame(Program.Server, Program.Player), "restored FrameClock must allow fast reuse");

                // MapRev mutation invalidates fast reuse
                AITravel.MapRev++;
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "MapRev change must invalidate fast reuse");
                AITravel.MapRev--;

                // Position mutation invalidates fast reuse
                Sim.Pos = new float3(1f, 0f, 0f);
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "Position change must invalidate fast reuse");
                Sim.Pos = new float3(0f, 0f, 0f);

                // EdgeVersion mutation invalidates fast reuse
                Sim.EdgeVersion++;
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "EdgeVersion change must invalidate fast reuse");
                Sim.EdgeVersion--;

                // FillCapsFor delegate change invalidates fast reuse
                AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => new FillCaps();
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "FillCapsFor change must invalidate fast reuse");
                AITunnel.PlanBatch.FillCapsFor = null;

                // AvoidZonesFor delegate change invalidates fast reuse
                AITunnel.PlanBatch.AvoidZonesFor = () => new[] { (5, 0, 2) };
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "AvoidZonesFor change must invalidate fast reuse");
                AITunnel.PlanBatch.AvoidZonesFor = null;

                // AIObjects cache miss / new reference invalidates fast reuse
                var prevBlocked = AIObjects.FrameBlocked;
                AIObjects.FrameBlocked = new HashSet<int2>(prevBlocked);
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "AIObjects BlockedInView ref change must invalidate fast reuse");
                AIObjects.FrameBlocked = prevBlocked;

                // PlannedDamage scalar change invalidates fast reuse
                Sim.Effect++;
                Require(!b0.CanFastReuseSameFrame(Program.Server, Program.Player), "PlannedDamage change must invalidate fast reuse");
                Sim.Effect--;

                Require(b0.CanFastReuseSameFrame(Program.Server, Program.Player), "restored invariants must allow fast reuse again");
            }
            finally { b0.Release(); }
        }
        finally
        {
            AITunnel.PlanBatch.FrameClock = null;
        }
    }

    static void CheckFrontierRadiusCapAndRangeCap()
    {
        // Case 1: Known corridor along y=2 extending to x=190 (unknown at x=191) -> stopped at x=160, 0 ends, Blocked.RangeCap == 1
        ResetSim(viewRadius: 4f);
        Sim.Pos = new float3(0f, 0f, 2f);
        for (int x = 0; x <= 190; x++)
        {
            SetFloor(x, 2);
            SetWall(x, 1, tileset: 9);
            SetWall(x, 3, tileset: 9);
        }
        SetWall(-1, 2, tileset: 9);
        Sim.SyncGrid();

        var job1 = new AITunnel.FrontierJob(Program.Server, Program.Player, null, allowEdge: false);
        while (!job1.Step(256)) { }
        Require(job1.Done && job1.Result.Count == 0 && job1.Expanded <= MoveBlindRules.FrontierMaxManhattan + 2
            && job1.Blocked.RangeCap == 1,
            $"long known corridor must cap at 160 with 0 ends and RangeCap=1 (expanded={job1.Expanded}, res={job1.Result.Count}, rangeCap={job1.Blocked.RangeCap})");

        var rejects = new MoveBlindRules.BlindRejectCounts { OutOfRange = job1.Blocked.RangeCap };
        string note = MoveBlindRules.NoOfferNote(job1.Result.Count, ranOut: true, in rejects);
        Require(note.Contains("거리 초과 1곳"), $"RangeCap rejection must surface in NoOfferNote (got '{note}')");

        // Case 2: Corridor ends at (160,2) with all neighbors past Manhattan 160 unknown -> direct end at (160,2) and RangeCap == 0
        ResetSim(viewRadius: 4f);
        Sim.Pos = new float3(0f, 0f, 2f);
        for (int x = 0; x <= 159; x++)
        {
            SetFloor(x, 2);
            SetWall(x, 1, tileset: 9);
            SetWall(x, 3, tileset: 9);
        }
        SetFloor(160, 2);
        SetWall(-1, 2, tileset: 9);
        Sim.SyncGrid();

        var job2 = new AITunnel.FrontierJob(Program.Server, Program.Player, null, allowEdge: false);
        while (!job2.Step(256)) { }
        bool foundAt160 = job2.Result.Exists(r => !r.deep && r.t.x == 160 && r.t.y == 2);
        Require(job2.Done && foundAt160 && job2.Blocked.RangeCap == 0,
            $"unknown boundary past Manhattan 160 must produce direct end at (160,2) with RangeCap=0 (found={foundAt160}, rangeCap={job2.Blocked.RangeCap})");
    }

    public static int Run()
    {
        try
        {
            CheckSameFrameFastReuseAndIncrementalValidation();
            CheckFastReuseInvalidationGuards();
            CheckFrontierRadiusCapAndRangeCap();
            Console.WriteLine("PERF STAGE 3A CHECKS OK");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"PERF STAGE 3A CHECKS FAILED: {e}");
            return 1;
        }
        finally
        {
            ResetSim();
        }
    }
}
