// Stage 2-b1 merge-search checks: separated TileScratch frontier pool & caps,
// MaterialPlans inside-window + outside-window batch sharing, SameMaterialInputs invalidation,
// Changed recovery, and PlanInBatch unseenBlocked preservation.
using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Tiles = AITunnel.PlanBatch.TileScratch;
using FScratch = AITunnel.FrontierJob.FrontierScratch;

public static class PerfStage2b1Check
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
        AITravel.TestOnlyNothingNew = false;
        AITunnel.PlanBatch.FillCapsFor = null;
        AITunnel.PlanBatch.WindowOff = false;
        AITunnel.PlanBatch.MergeOff = false;
        AIObjects.FrameBlocked = null;
        AIObjects.FrameBreakables = null;
    }

    static void SetFloor(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk, Why = AIMapWhy.Walk };

    static void SetWall(int x, int y, int tileset = 1)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Wall, Tileset = tileset, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Wall, HasMemTileset = true, MemTileset = (byte)tileset };

    static void CheckSeparatedPoolsAndCaps()
    {
        Require(Tiles.PoolMax == 4 && Tiles.KeepMaxTiles == (1 << 14),
            $"windowed TileScratch caps expected (4, {1 << 14}), got ({Tiles.PoolMax}, {Tiles.KeepMaxTiles})");
        Require(Tiles.FrontierPoolMax == 4 && Tiles.FrontierKeepMaxTiles == (1 << 17),
            $"frontier TileScratch caps expected (4, {1 << 17}), got ({Tiles.FrontierPoolMax}, {Tiles.FrontierKeepMaxTiles})");
        Require(FScratch.PoolMax == 4 && FScratch.KeepMaxNodes == (1 << 17),
            $"FrontierScratch caps expected (4, {1 << 17}), got ({FScratch.PoolMax}, {FScratch.KeepMaxNodes})");

        ResetSim();
        for (int x = -2; x <= 10; x++)
        {
            SetFloor(x, 0);
            SetWall(x, 1, tileset: 9);
            SetWall(x, -1, tileset: 9);
        }
        AITunnel.ClearPools();
        Require(Tiles.Pooled == 0 && Tiles.FrontierPooled == 0, "ClearPools must clear both windowed and frontier pools");

        long fTaken0 = Tiles.FrontierTaken, fReused0 = Tiles.FrontierReused;
        long wTaken0 = Tiles.Taken;
        var fb1 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        var fb2 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        var fb3 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        var fb4 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        var fb5 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        Require(Tiles.FrontierTaken == fTaken0 + 5 && Tiles.Taken == wTaken0,
            "PlanBatch.ForFrontier must take from frontier pool, not windowed pool");
        fb1.Release();
        fb2.Release();
        fb3.Release();
        fb4.Release();
        fb5.Release();
        Require(Tiles.FrontierPooled == Tiles.FrontierPoolMax && Tiles.Pooled == 0,
            $"ForFrontier release must return to frontier pool capped at {Tiles.FrontierPoolMax} without touching windowed pool (frontier={Tiles.FrontierPooled}, window={Tiles.Pooled})");

        var fb6 = AITunnel.PlanBatch.ForFrontier(Program.Server, Program.Player, allowEdge: false);
        Require(Tiles.FrontierReused == fReused0 + 1, "subsequent ForFrontier must reuse frontier pool slot");
        fb6.Release();

        var wb = AITunnel.BeginBatch(Program.Server, Program.Player, Sim.Pos);
        wb.Release();
        Require(Tiles.Pooled == 1 && Tiles.FrontierPooled == Tiles.FrontierPoolMax,
            "regular BeginBatch must return only to windowed pool");

        AITunnel.ClearPools();
        Require(Tiles.Pooled == 0 && Tiles.FrontierPooled == 0 && FScratch.Pooled == 0,
            "ClearPools must empty windowed, frontier, and FrontierScratch pools");
    }

    static void CheckMaterialPlansInsideAndOutsideWindow()
    {
        ResetSim(viewRadius: 12f);
        // Open hub with inside-window chests (<=40) and one outside-window chest (>40)
        for (int x = -2; x <= 48; x++)
        {
            SetFloor(x, 0);
            SetFloor(x, 1);
            SetWall(x, -1, tileset: 9);
            SetWall(x, 2, tileset: 9);
        }
        SetWall(-3, 0, tileset: 9);
        SetWall(-3, 1, tileset: 9);
        SetWall(49, 0, tileset: 9);
        SetWall(49, 1, tileset: 9);
        AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>();
        AIObjects.FrameBlocked = AIObjects.BlockedInViewAt(Program.Server, Program.Player, Sim.Pos, AIObjects.FrameBreakables);

        var targets = new[] { new int2(10, 0), new int2(20, 1), new int2(35, 0), new int2(46, 0) };
        var expectedLen = new int[targets.Length];
        int singleReads = 0;
        for (int i = 0; i < targets.Length; i++)
        {
            Sim.Reads.Clear();
            var p = AITunnel.Plan(Program.Server, Program.Player, targets[i], out _);
            Require(p != null && p.path.Count > 0, $"standalone plan for {targets[i]} must succeed");
            expectedLen[i] = p.path.Count;
            singleReads += Sim.Reads.Count;
        }

        int sharedReads = 0;
        using (var mp = new AITunnel.MaterialPlans())
        {
            for (int i = 0; i < targets.Length; i++)
            {
                Sim.Reads.Clear();
                var p = AITunnel.PlanMaterial(Program.Server, Program.Player, targets[i], out _, mp, "test", 1);
                Require(p != null && p.path.Count == expectedLen[i],
                    $"MaterialPlans route for {targets[i]} must match standalone (expected {expectedLen[i]}, got {p?.path.Count ?? -1})");
                sharedReads += Sim.Reads.Count;
            }

            // Input change (edge version change) must discard cached batch via SameMaterialInputs and still match standalone
            Sim.EdgeActive = true;
            Sim.EdgeVersion = 7;
            var afterEdge = AITunnel.PlanMaterial(Program.Server, Program.Player, new int2(15, 0), out _, mp, "test", 2);
            var standEdge = AITunnel.Plan(Program.Server, Program.Player, new int2(15, 0), out _);
            Require(afterEdge != null && standEdge != null && afterEdge.path.Count == standEdge.path.Count,
                "MaterialPlans must rebuild cleanly when SameMaterialInputs sees an input change");
        }
        Require(sharedReads < singleReads,
            $"MaterialPlans sharing across inside/outside targets should reduce tile reads (shared={sharedReads}, standalone={singleReads})");

        // Phase 9 Changed recovery in MaterialPlans
        ResetSim(viewRadius: 12f);
        for (int x = -1; x <= 14; x++)
        {
            SetFloor(x, 0);
            SetWall(x, 1, tileset: 9);
            SetWall(x, -1, tileset: 9);
        }
        SetWall(-2, 0, tileset: 9);
        SetWall(15, 0, tileset: 9);
        AIObjects.FrameBreakables = new Dictionary<int2, AIObjects.Breakable>();
        AIObjects.FrameBlocked = AIObjects.BlockedInViewAt(Program.Server, Program.Player, Sim.Pos, AIObjects.FrameBreakables);
        using (var mp = new AITunnel.MaterialPlans())
        {
            var first = AITunnel.PlanMaterial(Program.Server, Program.Player, new int2(8, 0), out _, mp, "test", 3);
            Require(first != null, "first MaterialPlans call must succeed");
            int seenTargetReads = 0;
            Sim.BeforeRead = t =>
            {
                if (t.x == 5 && t.y == 0 && ++seenTargetReads == 1)
                    SetWall(5, 0, tileset: 1); // Mutate mid-search/validation to trigger Changed
            };
            var recovered = AITunnel.PlanMaterial(Program.Server, Program.Player, new int2(10, 0), out _, mp, "test", 4);
            Sim.BeforeRead = null;
            var stand = AITunnel.Plan(Program.Server, Program.Player, new int2(10, 0), out _);
            Require(recovered != null && stand != null && recovered.walls.Count == stand.walls.Count && recovered.path.Count == stand.path.Count && mp.Closed,
                "MaterialPlans Phase 9 Changed recovery must dispose stale batch and match standalone result");
        }
    }

    static void CheckPlanInBatchUnseenBlockedPreservation()
    {
        ResetSim(viewRadius: 0f);
        // Sealed corridor at y=0 with start (0,0) known open and (1,0) completely unseen (default),
        // so the search cannot advance closer and must return null with LastUnseenBlocked=true.
        for (int x = -1; x <= 12; x++)
        {
            SetWall(x, -1, tileset: 9);
            SetWall(x, 1, tileset: 9);
        }
        SetWall(-1, 0, tileset: 9);
        SetFloor(0, 0);
        Sim.Map[new int2(1, 0)] = default;
        var stands = new[] { new int2(6, 0), new int2(8, 0), new int2(10, 0) };

        var standUnseen = new bool[stands.Length];
        for (int i = 0; i < stands.Length; i++)
        {
            AITunnel.LastUnseenBlocked = false;
            var p = AITunnel.Plan(Program.Server, Program.Player, stands[i], out _);
            Require(p == null, $"standalone unseen stand {stands[i]} should be unreachable");
            standUnseen[i] = AITunnel.LastUnseenBlocked;
        }
        Require(standUnseen[0] && standUnseen[1] && standUnseen[2], "standalone stands blocked by unseen tiles must report LastUnseenBlocked=true");

        var batch = AITunnel.BeginSyncBatch(Program.Server, Program.Player);
        try
        {
            for (int i = 0; i < stands.Length; i++)
            {
                AITunnel.LastUnseenBlocked = false;
                var p = AITunnel.PlanInBatch(ref batch, Program.Server, Program.Player, stands[i], out _);
                Require(p == null && AITunnel.LastUnseenBlocked == standUnseen[i],
                    $"PlanInBatch must preserve LastUnseenBlocked={standUnseen[i]} for stand {stands[i]} (got plan={p != null}, unseen={AITunnel.LastUnseenBlocked})");
            }
        }
        finally { batch?.Release(); }
    }

    public static int Run()
    {
        try
        {
            CheckSeparatedPoolsAndCaps();
            CheckMaterialPlansInsideAndOutsideWindow();
            CheckPlanInBatchUnseenBlockedPreservation();
            Console.WriteLine("PERF STAGE 2B1 CHECKS OK");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"PERF STAGE 2B1 CHECKS FAILED: {e}");
            return 1;
        }
        finally
        {
            ResetSim();
        }
    }
}
