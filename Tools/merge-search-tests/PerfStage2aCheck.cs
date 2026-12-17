// Stage 2a merge-search checks: unmanaged pooled structs (TileFact, FrontierScratch Best/DeepBest),
// explosive RiskText preservation, 3-stand shared PlanInBatch parity + merge reuse, and Changed recovery.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Mathematics;
using Tiles = AITunnel.PlanBatch.TileScratch;
using FScratch = AITunnel.FrontierJob.FrontierScratch;

public static class PerfStage2aCheck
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

    static bool HasReferences(Type t)
    {
        var mi = typeof(RuntimeHelpers).GetMethod(nameof(RuntimeHelpers.IsReferenceOrContainsReferences), BindingFlags.Public | BindingFlags.Static);
        return (bool)mi.MakeGenericMethod(t).Invoke(null, null);
    }

    static void CheckUnmanagedPooledTypes()
    {
        Require(!RuntimeHelpers.IsReferenceOrContainsReferences<AITunnel.PlanBatch.TileFact>(),
            "TileFact must contain zero managed references (Boehm GC atomic)");

        var bestField = typeof(FScratch).GetField("Best", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        var deepField = typeof(FScratch).GetField("DeepBest", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Require(bestField != null && deepField != null, "FrontierScratch.Best/DeepBest fields must exist");
        Type bestVal = bestField.FieldType.GetGenericArguments()[1];
        Type deepVal = deepField.FieldType.GetGenericArguments()[1];
        Require(!HasReferences(bestVal) && !HasReferences(deepVal),
            $"FrontierScratch Best/DeepBest values must contain zero managed references (best={bestVal}, deep={deepVal})");
    }

    static void CheckExplosiveRiskText()
    {
        ResetSim(viewRadius: 12f);
        for (int x = -1; x <= 9; x++)
        {
            SetFloor(x, 0);
            SetWall(x, 1, tileset: 9);
            SetWall(x, -1, tileset: 9);
        }
        SetWall(-2, 0, tileset: 9);
        SetWall(10, 0, tileset: 9);
        SetWall(4, 0, tileset: 2); // BombWall

        var expPlan = AITunnel.Plan(Program.Server, Program.Player, new int2(6, 0), out string expWhy);
        Require(expPlan != null && expPlan.RiskText(Program.Server) == " (폭발 벽)",
            $"explosive wall route must preserve RiskText (plan={expPlan != null}, risk='{expPlan?.RiskText(Program.Server)}', why='{expWhy}')");
    }

    static void CheckThreeStandSharedBatchAndMergeReuse()
    {
        ResetSim(viewRadius: 15f);
        // Main corridor along y=0 up to x=8, upper corridor y=2 from x=0..10 connected at (2,1).
        // Stands 0=(10,0) and 1=(11,0) are sealed inside impassable tileset=9 walls; stand 2=(9,2) is reachable.
        for (int x = -1; x <= 8; x++)
        {
            SetFloor(x, 0);
            SetWall(x, -1, tileset: 9);
            SetWall(x, 1, tileset: 9);
        }
        SetWall(-2, 0, tileset: 9);
        SetWall(9, 0, tileset: 9);
        for (int x = 9; x <= 12; x++)
        {
            SetWall(x, -1, tileset: 9);
            SetWall(x, 1, tileset: 9);
        }
        SetFloor(10, 0);
        SetFloor(11, 0);
        SetWall(12, 0, tileset: 9);

        for (int x = 0; x <= 10; x++)
        {
            SetFloor(x, 2);
            SetWall(x, 3, tileset: 9);
        }
        SetWall(-1, 2, tileset: 9);
        SetWall(11, 2, tileset: 9);
        SetFloor(2, 1);

        var stands = new[] { new int2(10, 0), new int2(11, 0), new int2(9, 2) };
        var refs = new (TunnelPlan plan, string why, bool unseen, AITunnelSearch.PlanBlockKind block)[stands.Length];
        for (int i = 0; i < stands.Length; i++)
        {
            var p = AITunnel.Plan(Program.Server, Program.Player, stands[i], out string w);
            refs[i] = (p, w, AITunnel.LastUnseenBlocked, AITunnel.LastBlockKind);
        }
        Require(refs[0].plan == null && refs[1].plan == null && refs[2].plan != null,
            $"test fixture precondition failed: expected first two stands unreachable and third reachable (ok={refs[0].plan != null},{refs[1].plan != null},{refs[2].plan != null})");

        Tiles.ClearPool();
        long takenBefore = Tiles.Taken;
        var batch = AITunnel.BeginSyncBatch(Program.Server, Program.Player);
        int reqs = 0, exps = 0, fromExisting = 0, fallbacks = 0;
        try
        {
            for (int i = 0; i < stands.Length; i++)
            {
                var p = AITunnel.PlanInBatch(ref batch, Program.Server, Program.Player, stands[i], out string w);
                var r = refs[i];
                Require((p != null) == (r.plan != null) && w == r.why && AITunnel.LastUnseenBlocked == r.unseen && AITunnel.LastBlockKind == r.block,
                    $"PlanInBatch stand[{i}] diverged: ok={p != null}/{r.plan != null}, why='{w}'/'{r.why}', unseen={AITunnel.LastUnseenBlocked}/{r.unseen}, block={AITunnel.LastBlockKind}/{r.block}");
                if (p != null)
                {
                    Require(p.path.Count == r.plan.path.Count, $"stand[{i}] path len {p.path.Count} != {r.plan.path.Count}");
                    for (int k = 0; k < p.path.Count; k++)
                        Require(math.all(p.path[k] == r.plan.path[k]), $"stand[{i}] path[{k}] {p.path[k]} != {r.plan.path[k]}");
                }
            }
            Require(batch != null && !batch.Changed, "clean 3-stand shared batch must remain valid");
            reqs = batch.MergeRequests;
            exps = batch.MergeExpansions;
            fromExisting = batch.MergeFromExisting;
            fallbacks = batch.MergeFallbacks;
        }
        finally
        {
            batch?.Release();
        }
        Require(reqs == 3 && exps == 1 && fromExisting == 2 && fallbacks == 0,
            $"expected Merge 3/1/2/0 across 3 stands, got {reqs}/{exps}/{fromExisting}/{fallbacks}");
        Require(Tiles.Taken - takenBefore == 1 && Tiles.Pooled == 1,
            $"3-stand PlanInBatch must take 1 pooled scratch and release it (taken={Tiles.Taken - takenBefore}, pooled={Tiles.Pooled})");
    }

    static void CheckChangedValidationRecovery()
    {
        ResetSim(viewRadius: 12f);
        for (int x = -1; x <= 10; x++)
        {
            SetFloor(x, 0);
            SetWall(x, -1, tileset: 9);
            SetWall(x, 1, tileset: 9);
        }
        SetWall(-2, 0, tileset: 9);
        SetWall(11, 0, tileset: 9);

        // Mutate (2,0) to impassable wall on the 2nd read (during Phase 9 validation), proving PlanInBatch
        // detects Changed, releases the poisoned batch, and recovers via standalone AITunnel.Plan.
        Tiles.ClearPool();
        int readsOfWatch = 0;
        var watch = new int2(2, 0);
        Sim.BeforeRead = t =>
        {
            if (math.all(t == watch) && ++readsOfWatch == 2)
                SetWall(watch.x, watch.y, tileset: 9);
        };

        var batch = AITunnel.BeginSyncBatch(Program.Server, Program.Player);
        TunnelPlan recovered;
        string why;
        try
        {
            recovered = AITunnel.PlanInBatch(ref batch, Program.Server, Program.Player, new int2(8, 0), out why);
        }
        finally
        {
            Sim.BeforeRead = null;
            batch?.Release();
        }
        Require(batch == null, "PlanInBatch must release and null out batch after Phase 9 Changed detection");
        Require(recovered == null, "recovered standalone plan after impassable wall mutation must not return stale route");
        Require(Tiles.Pooled == 1, $"changed recovery must return pooled scratch cleanly (pooled={Tiles.Pooled})");
    }

    public static int Run()
    {
        try
        {
            CheckUnmanagedPooledTypes();
            CheckExplosiveRiskText();
            CheckThreeStandSharedBatchAndMergeReuse();
            CheckChangedValidationRecovery();
            Console.WriteLine("PERF STAGE 2A CHECKS OK");
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine($"PERF STAGE 2A CHECKS FAILED: {e}");
            return 1;
        }
        finally
        {
            ResetSim();
        }
    }
}
