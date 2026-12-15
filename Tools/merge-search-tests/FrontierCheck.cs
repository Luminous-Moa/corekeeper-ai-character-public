using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

// Real AITunnel.FrontierJob, PlanJob, and MoveBlindRules grid checks against synthetic maps.
public static class FrontierCheck
{
    static readonly MoveRunParams DefaultP = MoveRunParams.Default;
    static int fails;

    static void Check(bool cond, string msg)
    {
        if (cond) Console.WriteLine("  [OK] " + msg);
        else { fails++; Console.WriteLine("  [FAIL] " + msg); }
    }

    static void Reset(float3 pos, float viewRadius = 4f, float2? halfExtents = null)
    {
        Sim.Map = new Dictionary<int2, SimCell>();
        Sim.Gen = null;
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
        Sim.Pos = pos;
        Sim.ViewRadius = viewRadius;
        Sim.HalfExtents = halfExtents ?? new float2(15f, 8.5f);
        Sim.EdgeActive = false;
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
    }

    static void SetFloor(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapWalk, Why = AIMapWhy.Walk };

    static void SetWall(int x, int y, int tileset = 1, bool edge = false)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Wall, Tileset = tileset, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Wall, HasMemTileset = true, MemTileset = (byte)tileset, Edge = edge };

    static void SetHostDoor(int x, int y)
    {
        var t = new int2(x, y);
        Sim.Map[t] = new SimCell { Kind = K.Open, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Object, DoorThere = true, DoorBlocked = true };
        Sim.HostDoors.Add(t);
    }

    static void SetWaterGround(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.WaterGround, Mem = true, Map = AITravel.MapWalk, Why = AIMapWhy.Walk, OverGround = true };

    static AITunnel.FrontierJob RunJobFull(Func<int2, ObjectID, bool> closeWall = null, bool allowEdge = false, bool unlimitedWalls = false, FillCaps existingFillCaps = null)
    {
        Sim.SyncGrid();
        Sim.TileReads = 0;
        Sim.OnTileRead = p =>
        {
            if (!Sim.IsInView(Sim.Pos, p))
                throw new InvalidOperationException($"FrontierJob out-of-view tr.Read at ({p.x},{p.y})");
        };
        try
        {
            var job = new AITunnel.FrontierJob(Program.Server, Program.Player, closeWall, allowEdge, existingFillCaps: existingFillCaps, unlimitedWalls: unlimitedWalls);
            while (!job.Step(256)) { }
            return job;
        }
        finally { Sim.OnTileRead = null; }
    }

    static List<(int2 t, string dir, int novelty, int cost, bool deep, bool walkReachable)> RunJob(Func<int2, ObjectID, bool> closeWall = null, bool allowEdge = false, bool unlimitedWalls = false)
        => RunJobFull(closeWall, allowEdge, unlimitedWalls).Result;

    static HashSet<int2> ComputeWalkReach(int2 start)
    {
        var reach = new HashSet<int2> { start };
        var q = new Queue<int2>();
        q.Enqueue(start);
        var dirs = new[] { new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) };
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var d in dirs)
            {
                var nb = c + d;
                if (reach.Contains(nb)) continue;
                if (!Sim.Cell(nb, out var sc) || sc.Map == AITravel.MapUnknown) continue;
                bool pass = (sc.Kind == K.Open && sc.Map == AITravel.MapWalk) || AIEdge.PassDoorTile(nb);
                if (!pass) continue;
                reach.Add(nb);
                q.Enqueue(nb);
            }
        }
        return reach;
    }

    static int WalkNeighbors4(HashSet<int2> reach, int2 c)
    {
        int n = 0;
        if (reach.Contains(new int2(c.x + 1, c.y))) n++;
        if (reach.Contains(new int2(c.x - 1, c.y))) n++;
        if (reach.Contains(new int2(c.x, c.y + 1))) n++;
        if (reach.Contains(new int2(c.x, c.y - 1))) n++;
        return n;
    }

    // 1. Open boundary positive control + EvalCost blocking + explosive wall band zero-offer note
    static void OpenBoundaryAndEval()
    {
        Reset(new float3(0f, 0f, 0f), viewRadius: 3f);
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                SetFloor(x, y);
        for (int y = -3; y <= 3; y++) SetWall(-3, y);
        for (int x = -3; x <= 2; x++) { SetWall(x, 3); SetWall(x, -3); }
        SetWaterGround(2, 1);
        SetWall(2, -1, tileset: 2);
        var res = RunJob();
        bool hasOpenEast = res.Any(r => !r.deep && r.walkReachable && r.t.x == 2 && r.t.y == 0 && r.novelty > 0);
        bool blockedWaterGround = !res.Any(r => r.t.x == 2 && r.t.y == 1);
        bool blockedExplosive = !res.Any(r => r.t.x == 2 && r.t.y == -1);

        AITravel.TestOnlyNothingNew = true;
        var resNoNew = RunJob();
        AITravel.TestOnlyNothingNew = false;

        // Edge and closeWall blocking + Blocked counts
        Reset(new float3(0f, 0f, 0f), viewRadius: 2f);
        SetFloor(0, 0);
        SetWall(1, 0, tileset: 1, edge: true);
        SetWall(-1, 0, tileset: 1, edge: false);
        SetWall(0, 1, tileset: 9); SetWall(0, -1, tileset: 9);
        Sim.EdgeActive = true;
        var closedJob = RunJobFull(closeWall: (t, o) => t.x == -1 && t.y == 0, allowEdge: false);
        var openJob = RunJobFull(closeWall: null, allowEdge: true);

        // Explosive wall ring: frontier produces 0 ends, Blocked.Explosive > 0, NoOfferNote reports explosive walls
        Reset(new float3(0f, 0f, 0f), viewRadius: 3f);
        SetFloor(0, 0);
        SetWall(1, 0, tileset: 2);
        SetWall(-1, 0, tileset: 2);
        SetWall(0, 1, tileset: 2);
        SetWall(0, -1, tileset: 2);
        var expJob = RunJobFull();
        var expRejects = new MoveBlindRules.BlindRejectCounts
        {
            Explosive = expJob.Blocked.Explosive,
            BaseEdge = expJob.Blocked.BaseEdge,
            PlacedWall = expJob.Blocked.Placed,
        };
        string expNote = MoveBlindRules.NoOfferNote(expJob.Result.Count, ranOut: true, in expRejects);

        Check(hasOpenEast && blockedWaterGround && blockedExplosive && resNoNew.Count == 0
            && !closedJob.Result.Any(r => r.t.x == 1 || r.t.x == -1)
            && closedJob.Blocked.BaseEdge == 1 && closedJob.Blocked.Placed == 1
            && openJob.Result.Any(r => r.t.x == 1 && r.t.y == 0 && !r.walkReachable)
            && openJob.Result.Any(r => r.t.x == -1 && r.t.y == 0 && !r.walkReachable)
            && expJob.Result.Count == 0 && expJob.Blocked.Explosive == 4
            && expNote == "안 본 땅으로 파 나갈 길 없음(살핀 4곳: 폭발 벽 4곳)",
            $"1. Open boundary, EvalCost blocks, and explosive-ring NoOfferNote (open={hasOpenEast}, expBlocked={expJob.Blocked.Explosive}, note='{expNote}')");
    }

    // 2. Behind-wall 50 vs 500 unknown score and rank invariance (no wall-bleed into direct novelty)
    static void BehindWallInvariance()
    {
        (int nov1, int nov2, int2 firstInOrder, int roomFalse) RunCase(int northUnknownSpan)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 3f);
            for (int x = -1; x <= 3; x++)
                for (int y = -1; y <= 2; y++)
                    SetWall(x, y, tileset: 9);
            for (int x = 0; x <= 2; x++)
                for (int y = 0; y <= 1; y++)
                    SetFloor(x, y);
            // (2,0) touches 1 isolated unknown cell at (3,0)
            Sim.Map.Remove(new int2(3, 0));
            SetWall(4, 0, tileset: 9); SetWall(3, -1, tileset: 9);
            SetWall(3, 1, tileset: 9);
            SetWall(2, 2, tileset: 9);
            // West opening at (0,0) touches 2 isolated unknown cells at (-1,0) and (-2,0)
            Sim.Map.Remove(new int2(-1, 0));
            Sim.Map.Remove(new int2(-2, 0));
            SetWall(-3, 0, tileset: 9); SetWall(-1, 1, tileset: 9); SetWall(-1, -1, tileset: 9);
            SetWall(-2, 1, tileset: 9); SetWall(-2, -1, tileset: 9);
            // North walls undiggable; leave northUnknownSpan cells unknown behind north wall
            for (int x = -30; x <= 30; x++)
                for (int y = 2; y <= 25; y++)
                    SetWall(x, y, tileset: 9);
            int removed = 0;
            for (int y = 3; y <= 24 && removed < northUnknownSpan; y++)
                for (int x = -25; x <= 25 && removed < northUnknownSpan; x++)
                {
                    Sim.Map.Remove(new int2(x, y));
                    removed++;
                }
            var res = RunJob();
            var direct = res.Where(r => !r.deep).ToList();
            var east = direct.FirstOrDefault(r => r.t.x == 2 && r.t.y == 0);
            var west = direct.FirstOrDefault(r => r.t.x == 0 && r.t.y == 0);
            var order = MoveBlindRules.Order(direct.ConvertAll(r => (r.t.x, r.t.y, r.novelty, r.cost)), false, 0f, 0f);
            int2 top = order.Count > 0 ? direct[order[0]].t : new int2(999, 999);
            int falseFloor = res.Count(r => (r.t.x == 1 && (r.t.y == 0 || r.t.y == 1)) || (r.t.x == 0 && r.t.y == 1) || (r.t.x == 2 && r.t.y == 1));
            return (east.novelty, west.novelty, top, falseFloor);
        }

        var c50 = RunCase(50);
        var c500 = RunCase(500);
        Check(c50.nov1 == 1 && c500.nov1 == 1
            && c50.nov2 == 2 && c500.nov2 == 2
            && c50.firstInOrder.Equals(new int2(0, 0)) && c500.firstInOrder.Equals(new int2(0, 0))
            && c50.roomFalse == 0 && c500.roomFalse == 0,
            $"2. Behind-wall 50 vs 500 score & rank invariance: east={c50.nov1}/{c500.nov1}, west={c50.nov2}/{c500.nov2}, top={c50.firstInOrder}/{c500.firstInOrder}, false={c50.roomFalse}/{c500.roomFalse}");
    }

    // 3. Closed room with host-door detour cheaper / equal / dearer than internal wall: verify actual costs first, then 0 floor candidates
    static void DoorDetourThreeCosts()
    {
        // Two host doors on the detour at (2,4) and (3,4) make detour cost odd (13), matching wall cost (3 + 2*hits) cleanly at hits=1 (5 < 13), hits=5 (13 == 13), hits=10 (23 > 13).
        var cases = new (int hp, int expectCmp)[] { (20, -1), (100, 0), (200, 1) };
        bool allOk = true;
        var summary = new List<string>();
        foreach (var (hp, expectCmp) in cases)
        {
            void BuildRoom(bool blockDoors, bool blockWall)
            {
                Reset(new float3(1f, 0f, 0f), viewRadius: 2f);
                for (int x = -20; x <= 22; x++)
                    for (int y = -20; y <= 20; y++)
                        SetWall(x, y, tileset: 9);
                Sim.Walls[1] = (true, hp, 0, ObjectID.DirtWall);
                // Left sub-room x=0..1, y=0..4; right sub-room x=3..4, y=0..4 (except x=3,y=4 is 2nd door)
                for (int y = 0; y <= 4; y++) { SetFloor(0, y); SetFloor(1, y); SetFloor(4, y); }
                for (int y = 0; y <= 3; y++) SetFloor(3, y);
                for (int y = 0; y <= 3; y++) SetWall(2, y, tileset: blockWall ? 9 : 1);
                if (blockDoors) { SetWall(2, 4, tileset: 9); SetWall(3, 4, tileset: 9); }
                else { SetHostDoor(2, 4); SetHostDoor(3, 4); }
                for (int x = 5; x <= 22; x++) SetWall(x, 0, tileset: 1);
                Sim.SyncGrid();
            }

            BuildRoom(blockDoors: true, blockWall: false);
            var wallJob = AITunnel.BeginPlan(Program.Server, Program.Player, new int2(4, 0));
            wallJob.RunUntilDone();
            long wallCost = wallJob.PathCost;

            BuildRoom(blockDoors: false, blockWall: true);
            var doorJob = AITunnel.BeginPlan(Program.Server, Program.Player, new int2(4, 0));
            doorJob.RunUntilDone();
            long doorCost = doorJob.PathCost;

            BuildRoom(blockDoors: false, blockWall: false);
            var res = RunJob();
            int floorHits = res.Count(r => ((r.t.x == 0 || r.t.x == 1 || r.t.x == 4) && r.t.y >= 0 && r.t.y <= 4)
                || (r.t.x == 3 && r.t.y >= 0 && r.t.y <= 3));
            int actualCmp = Math.Sign(wallCost - doorCost);
            bool caseOk = wallCost > 0 && doorCost > 0 && actualCmp == expectCmp && floorHits == 0;
            if (!caseOk) allOk = false;
            summary.Add($"hp{hp}(wall={wallCost},door={doorCost},floor={floorHits})");
        }
        Check(allOk, $"3. Host-door detour cheaper/equal/dearer cost preconditions & 0 closed-room floor hits: {string.Join(", ", summary)}");
    }

    // 4. Partition tips with 1 and 2 walkable neighbors (including undiggable front + diagonal isolated unknown) == 0; real outer wall > 0
    static void PartitionVsOuterWall()
    {
        Reset(new float3(0f, 0f, 0f), viewRadius: 3f);
        for (int x = -40; x <= 24; x++)
            for (int y = -35; y <= 35; y++)
                SetWall(x, y, tileset: 9);
        for (int x = -4; x <= 4; x++)
            for (int y = -4; y <= 4; y++)
                SetFloor(x, y);

        // 2-walkable-neighbor partition tile p2 = (0, -4): walkable ONLY at (-1,-4) and (1,-4); walls at (0,-5) and (0,-3)
        SetWall(0, -4, tileset: 1);
        SetWall(0, -3, tileset: 9);
        // 1-walkable-neighbor partition tile p1Diag = (-2, 1): walkable ONLY at (-3, 1), undiggable front at (-1, 1), diagonal isolated unknown at (-1, 6) outside 45-deg cone
        SetWall(-2, 1, tileset: 1);
        SetWall(-1, 1, tileset: 9);
        SetWall(-2, 2, tileset: 9); SetWall(-2, 0, tileset: 9);
        Sim.Map.Remove(new int2(-1, 6));
        // 1-walkable-neighbor partition tile p1FrontBlocked = (-5, -2): walkable ONLY at (-4, -2), undiggable front at (-6, -2), unknown at (-7, -2) inside forward cone
        SetWall(-5, -2, tileset: 1);
        SetWall(-6, -2, tileset: 9);
        Sim.Map.Remove(new int2(-7, -2));
        // Real east outer wall of thickness 20 (x=5..24, y=0)
        for (int x = 5; x <= 24; x++) SetWall(x, 0, tileset: 1);

        Sim.SyncGrid();
        var reach = ComputeWalkReach(new int2(0, 0));
        var p1Diag = new int2(-2, 1);
        var p1Front = new int2(-5, -2);
        var p2 = new int2(0, -4);
        bool precond = WalkNeighbors4(reach, p1Diag) == 1 && AITravel.Novelty(p1Diag) > 0
            && WalkNeighbors4(reach, p1Front) == 1 && AITravel.Novelty(p1Front) > 0
            && WalkNeighbors4(reach, p2) == 2 && AITravel.Novelty(p2) > 0;

        var res = RunJob();
        bool part1DiagZero = !res.Any(r => r.t.Equals(p1Diag));
        bool part1FrontZero = !res.Any(r => r.t.Equals(p1Front));
        bool part2Zero = !res.Any(r => r.t.Equals(p2));
        bool outerPos = res.Any(r => r.deep && r.t.x >= 5 && r.t.x <= 20 && r.t.y == 0);

        Check(precond && part1DiagZero && part1FrontZero && part2Zero && outerPos,
            $"4. Partition preconditions (nb1={WalkNeighbors4(reach, p1Diag)}/{WalkNeighbors4(reach, p1Front)}, nb2={WalkNeighbors4(reach, p2)}, nov>0={precond}) & rejections (diag={part1DiagZero}, front={part1FrontZero}, nb2={part2Zero}, outer={outerPos})");
    }

    // 5. Wall-thickness boundary (default 28 vs 29, wide 33 vs 34) + thickness 10 (tier 1)
    static void WallThicknessBoundary()
    {
        List<(int2 t, string dir, int novelty, int cost, bool deep, bool walkReachable)> RunLinear(int thickness, float2 half)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 2f, halfExtents: half);
            int pad = 42;
            for (int x = -pad; x <= thickness; x++)
                for (int y = -pad; y <= pad; y++)
                    SetWall(x, y, tileset: 9);
            SetFloor(0, 0);
            for (int x = 1; x <= thickness; x++) SetWall(x, 0, tileset: 1);
            return RunJob();
        }

        var defHalf = new float2(15f, 8.5f);
        var wideHalf = new float2(20.75f, 11.7f);
        int maxW = DefaultP.DigBlindMaxWalls;

        var r10 = RunLinear(10, defHalf);
        bool t10Direct = r10.Any(r => !r.deep && r.t.x == 10 && r.t.y == 0);

        var r28 = RunLinear(28, defHalf);
        bool t28Deep = r28.Any(r => r.deep && r.t.x <= maxW && r.t.y == 0);
        var r29 = RunLinear(29, defHalf);
        bool t29Zero = !r29.Any(r => r.t.x <= maxW && r.t.y == 0);

        var r33 = RunLinear(33, wideHalf);
        bool t33Deep = r33.Any(r => r.deep && r.t.x <= maxW && r.t.y == 0);
        var r34 = RunLinear(34, wideHalf);
        bool t34Zero = !r34.Any(r => r.t.x <= maxW && r.t.y == 0);

        Check(t10Direct && t28Deep && t29Zero && t33Deep && t34Zero,
            $"5. Wall-thickness boundary: w10-direct={t10Direct}, default w28={t28Deep}/w29-zero={t29Zero}, wide w33={t33Deep}/w34-zero={t34Zero}");
    }

    // 6. Product consumer path: real FrontierJob -> MoveBlindRules.BuildQueue -> AITunnel.Plan -> MoveBlindRules.WayNo -> branch-B/A avoid isolation -> strictEdge/explosive PlanBlockKind
    static void TierFallbackConnected()
    {
        (bool hasDirect, bool hasDeep, List<string> rejects, int2? picked, int plansUsed) RunProductPipeline(
            bool withIsolatedZeroWall, bool fromWatch, List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)> blindAvoid, float now,
            bool hasOpenWalk = false, IList<int2> layer2aEnds = null, int fillAvail = 0, int maxFills = MoveRunParams.DefaultDigBlindMaxFills)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 2f, halfExtents: new float2(15f, 8.5f));
            for (int x = -35; x <= 20; x++)
                for (int y = -30; y <= 30; y++)
                    SetWall(x, y, tileset: 9);
            SetFloor(0, 0);
            for (int x = 1; x <= 20; x++) SetWall(x, 0, tileset: 1);
            if (withIsolatedZeroWall)
            {
                SetFloor(-1, 0);
                SetFloor(-2, 0);
                Sim.Map.Remove(new int2(-3, 0));
            }

            var job = RunJobFull();
            var res = job.Result;
            bool walkComplete = job.WalkComplete;
            bool excludeWalk = fromWatch || hasOpenWalk;
            var direct = new List<(int2 t, string dir, int novelty, int cost, bool deep, bool walkReachable)>();
            var deep = new List<(int2 t, string dir, int novelty, int cost, bool deep, bool walkReachable)>();
            foreach (var e in res)
            {
                if (e.deep) deep.Add(e);
                else if (!excludeWalk || !e.walkReachable) direct.Add(e);
            }

            var p = MoveBlindRules.EffectiveParams(DefaultP, fromWatch);
            var avoid = blindAvoid.ConvertAll(a => (a.x, a.y, a.r));
            var rejects = new List<string>();
            int2? picked = null;
            int plansUsed = 0;

            var tried = new List<(int x, int y, int r)>();
            if (layer2aEnds != null)
                foreach (var c in layer2aEnds) tried.Add((c.x, c.y, MoveBlindRules.ClusterTiles));

            for (int tier = 0; tier < 2 && !picked.HasValue; tier++)
            {
                var pool = tier == 0 ? direct : deep;
                if (pool.Count == 0) continue;
                var bq = MoveBlindRules.BuildQueue(pool.ConvertAll(e => (e.t.x, e.t.y, e.novelty, e.cost)), 0, 0, p, avoid, false, 0f, 0f, -1f, fillAvail);
                int tries = 0;
                while (tries < 4 && !picked.HasValue)
                {
                    int qi = bq.Next();
                    if (qi < 0) break;
                    var f = pool[qi];
                    if (excludeWalk && f.walkReachable) continue;
                    if (MoveBlindRules.Covered(f.t.x, f.t.y, tried)) continue;
                    tries++;
                    plansUsed++;
                    bq.Planned();
                    var plan = AITunnel.Plan(Program.Server, Program.Player, f.t, out string why, noExplosive: true, allowEdge: false, strictEdge: true, maxFills: maxFills);
                    if (plan == null)
                    {
                        var rk = MoveBlindRules.FromPlanBlock(AITunnel.LastBlockKind);
                        rejects.Add($"({f.t.x},{f.t.y}):{rk}");
                        int r = MoveBlindRules.RefuseRadius(true);
                        tried.Add((f.t.x, f.t.y, r));
                        blindAvoid.Add((f.t.x, f.t.y, now + MoveBlindRules.RefusedSeconds, r, rk));
                        continue;
                    }
                    if (MoveBlindRules.RejectZeroWalkEnd(excludeWalk, plan.walls.Count, plan.fills.Count, plan.partial, walkComplete))
                    {
                        rejects.Add($"({f.t.x},{f.t.y}):ZeroWalls");
                        tried.Add((f.t.x, f.t.y, MoveBlindRules.RefuseRadius(false)));
                        continue;
                    }
                    string no = MoveBlindRules.WayNo(plan.walls.Count, plan.fills.Count, plan.path.Count, p);
                    if (no != null)
                    {
                        var rk = plan.walls.Count > Math.Max(0, p.DigBlindMaxWalls) ? MoveBlindRules.BlindRejectKind.WallLimit
                            : plan.fills.Count > Math.Max(0, p.DigBlindMaxFills) ? MoveBlindRules.BlindRejectKind.FillLimit
                            : MoveBlindRules.BlindRejectKind.WalkLimit;
                        rejects.Add($"({f.t.x},{f.t.y}):{rk}:{plan.walls.Count}");
                        int r = MoveBlindRules.RefuseRadius(false);
                        tried.Add((f.t.x, f.t.y, r));
                        blindAvoid.Add((f.t.x, f.t.y, now + MoveBlindRules.RefusedSeconds, r, rk));
                        continue;
                    }
                    picked = f.t;
                }
            }
            return (res.Any(r => !r.deep), res.Any(r => r.deep), rejects, picked, plansUsed);
        }

        // 6a: 20-wall linear grid through real MoveBlindRules.BuildQueue + WayNo: rejects (20,0), prunes 17+ wall deep tiles, and picks (16,0) on turn 0
        var avoidA = new List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)>();
        var a = RunProductPipeline(withIsolatedZeroWall: false, fromWatch: true, avoidA, now: 10f);
        bool okA = a.hasDirect && a.hasDeep
            && a.rejects.Contains("(20,0):WallLimit:20")
            && !a.rejects.Contains("(19,0):WallLimit:19")
            && a.picked.HasValue && a.picked.Value.Equals(new int2(16, 0));

        // 6b: 20-wall + walkable isolated 0-wall end (-2,0): watch branch skips (-2,0) before spending plan budget and leaves blindAvoid clean so branch A immediately picks (-2,0)
        var sharedAvoid = new List<(int x, int y, float until, int r, MoveBlindRules.BlindRejectKind kind)>();
        var bWatch = RunProductPipeline(withIsolatedZeroWall: true, fromWatch: true, sharedAvoid, now: 20f);
        bool avoidHasZeroWall = sharedAvoid.Any(x => x.x == -2 && x.y == 0);
        var bBlind = RunProductPipeline(withIsolatedZeroWall: true, fromWatch: false, sharedAvoid, now: 21f);
        bool okB = bWatch.hasDirect && bWatch.hasDeep
            && bWatch.rejects.Contains("(20,0):WallLimit:20")
            && !bWatch.rejects.Contains("(19,0):WallLimit:19")
            && bWatch.picked.HasValue && bWatch.picked.Value.Equals(new int2(16, 0))
            && !avoidHasZeroWall
            && bBlind.picked.HasValue && bBlind.picked.Value.Equals(new int2(-2, 0));

        // 6c: strictEdge -> PlanBlockKind.BaseEdge and noExplosive -> PlanBlockKind.Explosive
        Reset(new float3(0f, 0f, 0f), viewRadius: 6f);
        for (int x = -2; x <= 4; x++)
            for (int y = -2; y <= 2; y++)
                SetFloor(x, y);
        for (int y = -2; y <= 2; y++) SetWall(2, y, tileset: 1, edge: true);
        Sim.EdgeActive = true;
        var pTwoPass = AITunnel.Plan(Program.Server, Program.Player, new int2(4, 0), out _, allowEdge: false, noExplosive: true, strictEdge: false);
        var pStrict = AITunnel.Plan(Program.Server, Program.Player, new int2(4, 0), out _, allowEdge: false, noExplosive: true, strictEdge: true);
        var strictBlock = AITunnel.LastBlockKind;
        var pTrapped = AITunnel.Plan(Program.Server, Program.Player, new int2(4, 0), out _, allowEdge: true, noExplosive: true, strictEdge: false);
        var trappedBlock = AITunnel.LastBlockKind;

        // Explosive wall barrier -> PlanBlockKind.Explosive
        Reset(new float3(0f, 0f, 0f), viewRadius: 6f);
        for (int x = -2; x <= 4; x++)
            for (int y = -2; y <= 2; y++)
                SetFloor(x, y);
        for (int y = -2; y <= 2; y++) SetWall(2, y, tileset: 2);
        var pExp = AITunnel.Plan(Program.Server, Program.Player, new int2(4, 0), out _, allowEdge: false, noExplosive: true, strictEdge: true);
        var expBlock = AITunnel.LastBlockKind;

        bool okStrict = pTwoPass != null && pTwoPass.edgeRoute
            && pStrict == null && strictBlock == AITunnelSearch.PlanBlockKind.BaseEdge
            && pTrapped != null && !pTrapped.edgeRoute && trappedBlock == AITunnelSearch.PlanBlockKind.None
            && pExp == null && expBlock == AITunnelSearch.PlanBlockKind.Explosive;

        // 6d: open-walk excludeWalk skips (-2,0) and picks (16,0); layer-2a tried pre-seed within ClusterTiles skips nearby (16,0)
        var dOpen = RunProductPipeline(withIsolatedZeroWall: true, fromWatch: false, new List<(int, int, float, int, MoveBlindRules.BlindRejectKind)>(), now: 30f, hasOpenWalk: true);
        var dSeeded = RunProductPipeline(withIsolatedZeroWall: false, fromWatch: true, new List<(int, int, float, int, MoveBlindRules.BlindRejectKind)>(), now: 31f, layer2aEnds: new[] { new int2(14, 0) });
        bool okD = dOpen.picked.HasValue && dOpen.picked.Value.Equals(new int2(16, 0))
            && (!dSeeded.picked.HasValue || Math.Max(Math.Abs(dSeeded.picked.Value.x - 14), Math.Abs(dSeeded.picked.Value.y)) > MoveBlindRules.ClusterTiles);

        Check(okA && okB && okStrict && okD,
            $"6. Product BuildQueue+WayNo fallback & BlockKind: 6a={a.picked} ({string.Join(";", a.rejects)}), 6b-watch={bWatch.picked}/6b-blind={bBlind.picked}/avoidZero={avoidHasZeroWall}, 6d-open={dOpen.picked}/seeded={dSeeded.picked}, strict={strictBlock}/exp={expBlock}");
    }

    // 7. DeepMaxWalls=16, DeepMaxManhattan=120 bounds, and idempotent FrontierJob.Dispose
    static void DeepBoundsAndDispose()
    {
        // 7a: 20-wall linear grid caps deep candidates at Walls<=16 while keeping (8,0)..(16,0) and direct (20,0)
        Reset(new float3(0f, 0f, 0f), viewRadius: 2f, halfExtents: new float2(15f, 8.5f));
        for (int x = -35; x <= 20; x++)
            for (int y = -30; y <= 30; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        for (int x = 1; x <= 20; x++) SetWall(x, 0, tileset: 1);
        var job20 = RunJobFull();
        job20.Dispose();
        job20.Dispose();
        bool wallCapOk = job20.Done
            && job20.Result.Any(r => r.deep && r.t.Equals(new int2(8, 0)))
            && job20.Result.Any(r => r.deep && r.t.Equals(new int2(16, 0)))
            && !job20.Result.Any(r => r.deep && r.t.x > 16)
            && job20.Result.Any(r => !r.deep && r.t.Equals(new int2(20, 0)));

        // 7b: DeepMaxManhattan=120 accepts (119,0) and (120,0), skips deep scan at (121,0), and keeps direct (130,0)
        Reset(new float3(0f, 0f, 0f), viewRadius: 2f, halfExtents: new float2(15f, 8.5f));
        for (int x = -1; x <= 130; x++) { SetWall(x, -1, tileset: 9); SetWall(x, 1, tileset: 9); }
        SetWall(-1, 0, tileset: 9);
        for (int x = 100; x <= 130; x++)
            for (int y = -10; y <= 10; y++)
                SetWall(x, y, tileset: 9);
        for (int x = 0; x <= 118; x++) SetFloor(x, 0);
        for (int x = 119; x <= 130; x++) SetWall(x, 0, tileset: 1);
        var resMan = RunJob();
        bool manCapOk = resMan.Any(r => r.deep && r.t.Equals(new int2(119, 0)))
            && resMan.Any(r => r.deep && r.t.Equals(new int2(120, 0)))
            && !resMan.Any(r => r.deep && r.t.x > 120)
            && resMan.Any(r => !r.deep && r.t.Equals(new int2(130, 0)));

        // 7c: Mid-flight Dispose called twice does not throw
        Sim.SyncGrid();
        var partialJob = new AITunnel.FrontierJob(Program.Server, Program.Player, null, false);
        partialJob.Step(4);
        partialJob.Dispose();
        partialJob.Dispose();

        Check(wallCapOk && manCapOk && !partialJob.Done,
            $"7. Deep bounds & idempotent Dispose: wallCap16={wallCapOk}, manCap120={manCapOk}, partialDisposed={!partialJob.Done}");
    }

    static void SetWater(int x, int y)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = K.Water, Mem = true, Map = AITravel.MapBlocked, Why = AIMapWhy.Water };

    static void SetOovFillMemory(int x, int y, byte why, K liveKind = K.Open)
        => Sim.Map[new int2(x, y)] = new SimCell { Kind = liveKind, Mem = true, Map = AITravel.MapBlocked, Why = why };

    static FillCaps MakeCaps(Func<int, int, bool> inBase, params FillItem[] items)
    {
        var c = new FillCaps { InBase = inBase };
        c.Items.AddRange(items);
        return c;
    }

    // 8. Fill-explore cases: 8-tile river -> land, endless ocean (2 jobs = 0 ends), in-base water, 0 blocks, short/over-cap blocks + PlanBlockKind.FillLimit
    static void FillExploreCases()
    {
        var dirt200 = new FillItem(1, 200, false, true, true, false);
        var dirt50 = new FillItem(1, 50, false, true, true, false);
        var dirt5 = new FillItem(1, 5, false, true, true, false);

        void BuildRiver(int width, bool landBeyond)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 30f);
            for (int x = -2; x <= width + 2; x++)
                for (int y = -2; y <= 2; y++)
                    SetWall(x, y, tileset: 9);
            SetFloor(0, 0);
            for (int x = 1; x <= width; x++) SetWater(x, 0);
            if (landBeyond)
            {
                SetFloor(width + 1, 0);
                Sim.Map.Remove(new int2(width + 2, 0));
            }
            else
            {
                Sim.Map.Remove(new int2(width + 1, 0));
                Sim.Map.Remove(new int2(width + 2, 0));
            }
        }

        // Case A: 8-tile river with observed land beyond -> frontier picks (9,0) direct & !walkReachable, Plan(maxFills=16) succeeds with 0 walls + 8 fills, Plan(maxFills=4) fails with FillLimit
        BuildRiver(8, landBeyond: true);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt50);
        var jRiver = RunJobFull();
        bool riverEnd = jRiver.Result.Any(r => !r.deep && !r.walkReachable && r.t.Equals(new int2(9, 0)));
        var plan16 = AITunnel.Plan(Program.Server, Program.Player, new int2(9, 0), out _, noExplosive: true, allowEdge: false, strictEdge: true, maxFills: 16);
        var plan4 = AITunnel.Plan(Program.Server, Program.Player, new int2(9, 0), out _, noExplosive: true, allowEdge: false, strictEdge: true, maxFills: 4);
        var plan4Block = AITunnel.LastBlockKind;
        bool caseRiver = riverEnd && plan16 != null && plan16.walls.Count == 0 && plan16.fills.Count == 8
            && plan4 == null && plan4Block == AITunnelSearch.PlanBlockKind.FillLimit;

        // Case B: endless ocean (no observed land beyond, 200 blocks) -> 2 consecutive FrontierJobs produce 0 ends
        BuildRiver(14, landBeyond: false);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt200);
        var jOcean1 = RunJobFull();
        var jOcean2 = RunJobFull();
        bool caseOcean = jOcean1.Result.Count == 0 && jOcean2.Result.Count == 0;

        // Case C: in-base water -> 0 ends, 0 fillShort, 0 fillLimit
        BuildRiver(4, landBeyond: true);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps((x, y) => x >= 1 && x <= 4 && y == 0, dirt50);
        var jBase = RunJobFull();
        bool caseBase = jBase.Result.Count == 0 && jBase.Blocked.FillShort == 0 && jBase.Blocked.FillLimit == 0;

        // Case D: 0 blocks -> 0 ends, Blocked.FillShort > 0, NoOfferNote reports 메우기 블록 부족
        BuildRiver(4, landBeyond: true);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null);
        var jZero = RunJobFull();
        var zeroRej = new MoveBlindRules.BlindRejectCounts { FillShort = jZero.Blocked.FillShort, FillLimit = jZero.Blocked.FillLimit };
        string zeroNote = MoveBlindRules.NoOfferNote(jZero.Result.Count, true, in zeroRej);
        bool caseZero = jZero.Result.Count == 0 && jZero.Blocked.FillShort > 0 && zeroNote.Contains("메우기 블록 부족");

        // Case E: insufficient blocks (5 blocks for 8-tile river) and over fill cap (50 blocks for 18-tile river, maxFills=16)
        BuildRiver(8, landBeyond: true);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt5);
        var jShort = RunJobFull();
        var shortRej = new MoveBlindRules.BlindRejectCounts { FillShort = jShort.Blocked.FillShort, FillLimit = jShort.Blocked.FillLimit };
        string shortNote = MoveBlindRules.NoOfferNote(jShort.Result.Count, true, in shortRej);

        BuildRiver(18, landBeyond: true);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt50);
        var jOver = RunJobFull();
        var overRej = new MoveBlindRules.BlindRejectCounts { FillShort = jOver.Blocked.FillShort, FillLimit = jOver.Blocked.FillLimit };
        string overNote = MoveBlindRules.NoOfferNote(jOver.Result.Count, true, in overRej);

        AITunnel.PlanBatch.FillCapsFor = null;
        bool caseShortAndOver = jShort.Result.Count == 0 && jShort.Blocked.FillShort > 0 && shortNote.Contains("메우기 블록 부족")
            && jOver.Result.Count == 0 && jOver.Blocked.FillLimit > 0 && overNote.Contains("메우기 한도 초과");

        Check(caseRiver && caseOcean && caseBase && caseZero && caseShortAndOver,
            $"8. Fill explore 5 cases: river8={caseRiver}(fills={plan16?.fills.Count},cap4={plan4Block}), ocean2={caseOcean}, base={caseBase}, zeroBag={caseZero}, short/over={caseShortAndOver}");
    }

    // 9. Dead-end fill cluster counts, ocean/ray guard discrimination, and maxFills=0 planning
    static void FillDeadEndAndRayGuards()
    {
        var dirt2 = new FillItem(1, 2, false, true, true, false);
        var dirt16 = new FillItem(1, 16, false, true, true, false);
        var dirt200 = new FillItem(1, 200, false, true, true, false);

        void BuildWaterDeadEnd(int waterLen)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 30f);
            for (int x = -2; x <= waterLen + 2; x++)
                for (int y = -2; y <= 2; y++)
                    SetWall(x, y, tileset: 9);
            SetFloor(0, 0);
            for (int x = 1; x <= waterLen; x++) SetWater(x, 0);
        }

        // B4-1: 2-tile water dead-end with 2 blocks -> FillShort==0, FillLimit==0 (returning edge must not count)
        BuildWaterDeadEnd(2);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt2);
        var jDead2 = RunJobFull();
        bool dead2Ok = jDead2.Blocked.FillShort == 0 && jDead2.Blocked.FillLimit == 0;

        // B4-2: 16-tile water dead-end with 16 blocks -> FillLimit==0, FillShort==0
        BuildWaterDeadEnd(16);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt16);
        var jDead16 = RunJobFull();
        bool dead16Ok = jDead16.Blocked.FillLimit == 0 && jDead16.Blocked.FillShort == 0;

        // B4-3: Control — 3-tile water dead-end with 2 blocks -> genuinely 1 block short (FillShort == 1, FillLimit == 0)
        BuildWaterDeadEnd(3);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt2);
        var jDead3Short = RunJobFull();
        bool dead3ShortOk = jDead3Short.Blocked.FillShort == 1 && jDead3Short.Blocked.FillLimit == 0;

        // B8-ray-1: Wide observed ocean cut off at observation boundary (x=1..14 water, x=15 unseen, y=-4..4 water) -> 0 direct & 0 deep ends
        Reset(new float3(0f, 0f, 0f), viewRadius: 30f, halfExtents: new float2(15f, 8.5f));
        for (int x = -2; x <= 14; x++)
            for (int y = -5; y <= 5; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        for (int x = 1; x <= 14; x++)
            for (int y = -4; y <= 4; y++)
                SetWater(x, y);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt200);
        var jOceanEdge = RunJobFull();
        bool oceanEdgeOk = jOceanEdge.Result.Count == 0;

        // B8-ray-2: 8-tile river followed by thick observed diggable wall (x=9..18 wall, x=19 unseen) -> tier-2 deep positive
        Reset(new float3(0f, 0f, 0f), viewRadius: 30f, halfExtents: new float2(15f, 8.5f));
        for (int x = -2; x <= 18; x++)
            for (int y = -2; y <= 2; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        for (int x = 1; x <= 8; x++) SetWater(x, 0);
        for (int x = 9; x <= 18; x++) SetWall(x, 0, tileset: 1);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt200);
        var jRiverWall = RunJobFull();
        bool riverWallDeepOk = jRiverWall.Result.Any(r => r.deep && r.t.x >= 9 && r.t.y == 0);

        // B8-ray-3: Wall whose forward ray enters water before unseen ground -> tier-2 ray guard rejects (0 deep ends, 0 total ends)
        Reset(new float3(0f, 0f, 0f), viewRadius: 30f, halfExtents: new float2(15f, 8.5f));
        for (int x = -2; x <= 12; x++)
            for (int y = -2; y <= 2; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        SetWall(1, 0, tileset: 1);
        for (int x = 2; x <= 12; x++) SetWater(x, 0);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt200);
        var jWallWaterRay = RunJobFull();
        bool wallWaterRayOk = jWallWaterRay.Result.Count == 0;

        // B8-cap0: PlanJob with maxFills=0 uses land detour (0 fills) when available, and fails with FillLimit when river is the only way
        Reset(new float3(0f, 0f, 0f), viewRadius: 30f);
        for (int x = -2; x <= 6; x++)
            for (int y = -3; y <= 3; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0); SetWater(1, 0); SetWater(2, 0); SetFloor(3, 0);
        // Add open detour via y=1..2
        SetFloor(0, 1); SetFloor(0, 2); SetFloor(1, 2); SetFloor(2, 2); SetFloor(3, 2); SetFloor(3, 1);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt200);
        var pDetour = AITunnel.Plan(Program.Server, Program.Player, new int2(3, 0), out _, noExplosive: true, maxFills: 0);
        // Remove detour -> river only -> maxFills=0 returns null + FillLimit
        SetWall(1, 2, tileset: 9);
        var pBlocked0 = AITunnel.Plan(Program.Server, Program.Player, new int2(3, 0), out _, noExplosive: true, maxFills: 0);
        var block0Kind = AITunnel.LastBlockKind;
        bool cap0Ok = pDetour != null && pDetour.fills.Count == 0 && pBlocked0 == null && block0Kind == AITunnelSearch.PlanBlockKind.FillLimit;

        AITunnel.PlanBatch.FillCapsFor = null;
        Check(dead2Ok && dead16Ok && dead3ShortOk && oceanEdgeOk && riverWallDeepOk && wallWaterRayOk && cap0Ok,
            $"9. Dead-end fill counts, ray guards & maxFills=0: dead2={dead2Ok}({jDead2.Blocked.FillShort}/{jDead2.Blocked.FillLimit}), dead16={dead16Ok}({jDead16.Blocked.FillShort}/{jDead16.Blocked.FillLimit}), dead3Short={dead3ShortOk}({jDead3Short.Blocked.FillShort}/{jDead3Short.Blocked.FillLimit}), oceanEdge={oceanEdgeOk}({jOceanEdge.Result.Count}), riverWallDeep={riverWallDeepOk}, wallWaterRay={wallWaterRayOk}({jWallWaterRay.Result.Count}), cap0={cap0Ok}");
    }

    // 10. FrontierScratch pooling: reusing a disposed job's scratch leaves zero stale nodes/blocked clusters and preserves prior Result
    static void FrontierScratchPooling()
    {
        AITunnel.FrontierJob.FrontierScratch.ClearPool();
        long reused0 = AITunnel.FrontierJob.FrontierScratch.Reused;

        // Job A: populates explosive, edge, fillShort, direct & deep ends
        Reset(new float3(0f, 0f, 0f), viewRadius: 10f);
        for (int x = -3; x <= 6; x++)
            for (int y = -3; y <= 3; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        SetWall(1, 0, tileset: 2); // explosive
        SetWall(-1, 0, tileset: 1, edge: true); // base edge
        Sim.EdgeActive = true;
        SetWater(0, 1); SetWater(0, 2); // 2-tile water with 0 blocks -> FillShort
        SetFloor(0, -1); Sim.Map.Remove(new int2(0, -2)); // direct end at (0,-1)
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null);
        var jobA = RunJobFull();
        var snapA = jobA.Result.ConvertAll(r => r);
        jobA.Dispose();
        bool pooledAfterA = AITunnel.FrontierJob.FrontierScratch.Pooled == 1;

        // Job B: completely different clean corridor on east side (no explosive, no edge, no water)
        Reset(new float3(50f, 0f, 50f), viewRadius: 10f);
        for (int x = 47; x <= 56; x++)
            for (int y = 47; y <= 53; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(50, 50); SetFloor(51, 50); SetFloor(52, 50);
        Sim.Map.Remove(new int2(53, 50));
        AITunnel.PlanBatch.FillCapsFor = null;
        var jobB = RunJobFull();
        bool reusedNow = AITunnel.FrontierJob.FrontierScratch.Reused > reused0;
        bool cleanBlocked = jobB.Blocked.Explosive == 0 && jobB.Blocked.BaseEdge == 0
            && jobB.Blocked.Placed == 0 && jobB.Blocked.FillLimit == 0 && jobB.Blocked.FillShort == 0;
        bool jobAIntact = jobA.Result.Count == snapA.Count
            && Enumerable.Range(0, snapA.Count).All(i => jobA.Result[i].t.Equals(snapA[i].t) && jobA.Result[i].cost == snapA[i].cost);
        jobB.Dispose();

        // Reference unpooled Job B2 on identical map
        AITunnel.FrontierJob.FrontierScratch.ClearPool();
        var jobB2 = RunJobFull();
        bool exactMatch = jobB.Result.Count == jobB2.Result.Count
            && jobB.Result.Count == 1 && jobB.Result[0].t.Equals(new int2(52, 50))
            && jobB.Result[0].t.Equals(jobB2.Result[0].t) && jobB.Result[0].cost == jobB2.Result[0].cost;
        jobB2.Dispose();

        Check(pooledAfterA && reusedNow && cleanBlocked && jobAIntact && exactMatch,
            $"10. FrontierScratch pooling: pooled={pooledAfterA}, reused={reusedNow}, cleanBlocked={cleanBlocked}, jobAIntact={jobAIntact}, exactMatch={exactMatch}");
    }

    // 11. Dig-explore mode (unlimitedWalls=true): generates deep ends past 16 walls and passes WayNo(pureWallEnd: true), while normal mode rejects them
    static void DigExploreUnlimitedWalls()
    {
        Reset(new float3(0f, 0f, 0f), viewRadius: 2f, halfExtents: new float2(15f, 8.5f));
        int pad = 42;
        for (int x = -pad; x <= 29; x++)
            for (int y = -pad; y <= pad; y++)
                SetWall(x, y, tileset: 9);
        SetFloor(0, 0);
        for (int x = 1; x <= 29; x++) SetWall(x, 0, tileset: 1);

        var normalRes = RunJob(unlimitedWalls: false);
        var digRes = RunJob(unlimitedWalls: true);

        bool normalHasDeepBeyond16 = normalRes.Any(r => r.deep && r.t.x > DefaultP.DigBlindMaxWalls && r.t.y == 0);
        var digBeyond16 = digRes.FirstOrDefault(r => r.deep && r.t.x > DefaultP.DigBlindMaxWalls && r.t.y == 0);
        bool digFoundBeyond16 = digBeyond16.t.x > DefaultP.DigBlindMaxWalls;

        bool planAndWayOk = false;
        if (digFoundBeyond16)
        {
            var plan = AITunnel.Plan(Program.Server, Program.Player, digBeyond16.t, out _, noExplosive: true, allowEdge: false, strictEdge: true);
            var digP = MoveBlindRules.EffectiveParams(DefaultP, false, unlimitedWalls: true);
            planAndWayOk = plan != null
                && plan.walls.Count > DefaultP.DigBlindMaxWalls
                && plan.fills.Count == 0
                && MoveBlindRules.WayNo(plan.walls.Count, plan.fills.Count, plan.path.Count, digP, pureWallEnd: true) == null
                && MoveBlindRules.WayNo(plan.walls.Count, plan.fills.Count, plan.path.Count, DefaultP, pureWallEnd: true) != null;
        }

        Check(!normalHasDeepBeyond16 && digFoundBeyond16 && planAndWayOk,
            $"11. Dig-explore unlimited walls: normalBeyond16={normalHasDeepBeyond16}, digFoundBeyond16={digFoundBeyond16}({digBeyond16.t.x},{digBeyond16.t.y}), planAndWayOk={planAndWayOk}");
    }

    // 12. Out-of-view (viewRadius=2) water/pit/lava fill explore with FillCapsFor capture vs existingFillCaps reuse, 0 out-of-view reads, and in-view live positive control
    static void OutOfViewFillExplore()
    {
        var dirt50 = new FillItem(1, 50, false, true, true, false);
        var lava50 = new FillItem(4, 50, false, false, false, true);

        void BuildOovBand(byte why)
        {
            Reset(new float3(0f, 0f, 0f), viewRadius: 2f);
            for (int x = -2; x <= 11; x++)
                for (int y = -2; y <= 2; y++)
                    SetWall(x, y, tileset: 9);
            for (int x = 0; x <= 4; x++) SetFloor(x, 0);
            for (int x = 5; x <= 8; x++) SetOovFillMemory(x, 0, why, liveKind: K.Open);
            SetFloor(9, 0);
            Sim.Map.Remove(new int2(10, 0));
        }

        bool capturedAllOk = true, reusedAllOk = true;
        foreach (var (why, item) in new[] { (AIMapWhy.Water, dirt50), (AIMapWhy.Pit, dirt50), (AIMapWhy.Lava, lava50) })
        {
            BuildOovBand(why);
            AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, item);
            var jCap = RunJobFull();
            capturedAllOk &= jCap.Result.Any(r => !r.deep && !r.walkReachable && r.t.Equals(new int2(9, 0)));
            jCap.Dispose();

            BuildOovBand(why);
            AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => throw new InvalidOperationException("FillCapsFor should not run when existingFillCaps is provided");
            var jReuse = RunJobFull(existingFillCaps: MakeCaps(null, item));
            reusedAllOk &= jReuse.Result.Any(r => !r.deep && !r.walkReachable && r.t.Equals(new int2(9, 0)));
            jReuse.Dispose();
        }

        // Negative control: out-of-view lava with dirt-only blocks cannot fill
        BuildOovBand(AIMapWhy.Lava);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null, dirt50);
        var jLavaShort = RunJobFull();
        bool lavaBlockedOk = jLavaShort.Result.Count == 0 && jLavaShort.Blocked.FillShort > 0;
        jLavaShort.Dispose();

        // In-view positive control: live open terrain inside viewRadius=2 overrides remembered Water memory and reads live tiles
        BuildOovBand(AIMapWhy.Water);
        Sim.Pos = new float3(4f, 0f, 0f);
        AITunnel.PlanBatch.FillCapsFor = (s, p, pos) => MakeCaps(null);
        var jInView = RunJobFull();
        bool inViewReadsLive = Sim.TileReads > 0 && jInView.Result.Count == 0;
        // Open x=5..8 all in view -> reachable on foot without fill blocks
        Sim.ViewRadius = 6f;
        var jInViewWalk = RunJobFull();
        bool inViewWalkOk = Sim.TileReads > 0 && jInViewWalk.Result.Any(r => !r.deep && r.walkReachable && r.t.Equals(new int2(9, 0)));
        jInView.Dispose();
        jInViewWalk.Dispose();

        AITunnel.PlanBatch.FillCapsFor = null;
        Check(capturedAllOk && reusedAllOk && lavaBlockedOk && inViewReadsLive && inViewWalkOk,
            $"12. Out-of-view fill explore (viewRadius=2, 0 oov reads): captured={capturedAllOk}, existingFillCaps={reusedAllOk}, lavaDirtBlocked={lavaBlockedOk}, inViewPositive={inViewReadsLive && inViewWalkOk}");
    }

    public static int Run()
    {
        fails = 0;
        OpenBoundaryAndEval();
        BehindWallInvariance();
        DoorDetourThreeCosts();
        PartitionVsOuterWall();
        WallThicknessBoundary();
        TierFallbackConnected();
        DeepBoundsAndDispose();
        FillExploreCases();
        FillDeadEndAndRayGuards();
        FrontierScratchPooling();
        DigExploreUnlimitedWalls();
        OutOfViewFillExplore();
        Console.WriteLine(fails == 0 ? "FRONTIER CHECKS OK" : $"FRONTIER CHECKS FAILED ({fails})");
        return fails;
    }
}
