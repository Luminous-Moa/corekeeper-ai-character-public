using System;
using System.Collections.Generic;
using System.IO;

public static class WayCellReachTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);
    static string Src(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    public static void Run()
    {
        Wcr1_CellPureRules();
        Wcr2_ReachAndBoundaries();
        Wcr3_WiringAndStaticInvariants();
    }

    static void Wcr1_CellPureRules()
    {
        // IsCellKnown: all combinations of (seen, mapped, seenTile)
        bool knownOk = true;
        byte[] mapStates = { AIWayRules.MapUnknown, AIWayRules.MapWalk, AIWayRules.MapBlocked };
        foreach (bool seen in new[] { false, true })
            foreach (byte mapped in mapStates)
                foreach (bool seenTile in new[] { false, true })
                {
                    bool want = seen || mapped != AIWayRules.MapUnknown || seenTile;
                    if (AIWayRules.IsCellKnown(seen, mapped, seenTile) != want) knownOk = false;
                }
        Check(knownOk && !AIWayRules.IsCellKnown(false, AIWayRules.MapUnknown, false)
              && AIWayRules.IsCellKnown(true, AIWayRules.MapUnknown, false)
              && AIWayRules.IsCellKnown(false, AIWayRules.MapWalk, false)
              && AIWayRules.IsCellKnown(false, AIWayRules.MapBlocked, false)
              && AIWayRules.IsCellKnown(false, AIWayRules.MapUnknown, true),
            "WCR1 IsCellKnown: matches seen || mapped != MapUnknown || seenTile across all combinations");

        // OutOfViewWalkAllowed
        Check(AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapWalk, false, false)
              && AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapWalk, true, true)
              && AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapBlocked, true, false)
              && !AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapBlocked, true, true)
              && !AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapBlocked, false, false)
              && AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapUnknown, true, false)
              && !AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapUnknown, true, true)
              && !AIWayRules.OutOfViewWalkAllowed(AIWayRules.MapUnknown, false, false),
            "WCR1 OutOfViewWalkAllowed: MapWalk or non-own passable door allowed; blocked own door or non-door refused");

        // DoorCost & WalkSurfaceCost parity with AITunnelSearch.DoorTileCost
        bool doorParity = true;
        foreach (bool seen in new[] { false, true })
            foreach (bool blocked in new[] { false, true })
                foreach (bool doorThere in new[] { false, true })
                {
                    int want = AITunnelSearch.DoorTileCost(seen, blocked, doorThere);
                    if (AIWayRules.DoorCost(seen, blocked, doorThere) != want) doorParity = false;
                    if (AIWayRules.WalkSurfaceCost(seen, true, blocked, doorThere) != want) doorParity = false;
                }
        Check(doorParity
              && AIWayRules.DoorCost(false, false, false) == 2
              && AIWayRules.DoorCost(false, true, false) == 2
              && AIWayRules.DoorCost(true, true, true) == 2
              && AIWayRules.DoorCost(true, false, false) == 1
              && AIWayRules.DoorCost(true, true, false) == -1
              && AIWayRules.WalkSurfaceCost(true, false, false, false) == 1
              && AIWayRules.WalkSurfaceCost(true, false, true, false) == -1
              && AIWayRules.WalkSurfaceCost(false, false, false, false) == 1,
            "WCR1 DoorCost & WalkSurfaceCost: 1:1 parity with AITunnelSearch.DoorTileCost; open ground/rail is 1, blocked non-door is -1");

        // TryStaleOpen
        var capsOut = new FillCaps { StaleWhy = true, InBase = (x, y) => x == 0 && y == 0 };
        var capsOff = new FillCaps { StaleWhy = false };
        byte[] opens = { AIMapWhy.Critter, AIMapWhy.Wall, AIMapWhy.Root, AIMapWhy.Lava, AIMapWhy.Water, AIMapWhy.Pit };
        bool openOk = true;
        foreach (byte code in opens)
        {
            if (!AIWayRules.TryStaleOpen(code, capsOut, 5, 5, out int c) || c != AIFillCross.StaleCost) openOk = false;
            if (AIWayRules.TryStaleOpen(code, capsOut, 0, 0, out int cb) || cb != -1) openOk = false;
            if (AIWayRules.TryStaleOpen(code, capsOff, 5, 5, out int coff) || coff != -1) openOk = false;
            if (AIWayRules.TryStaleOpen(code, null, 5, 5, out int cn) || cn != -1) openOk = false;
        }
        bool shutOk = !AIWayRules.TryStaleOpen(AIMapWhy.Object, capsOut, 5, 5, out int co) && co == -1
                      && !AIWayRules.TryStaleOpen(AIMapWhy.Unknown, capsOut, 5, 5, out int cu) && cu == -1
                      && !AIWayRules.TryStaleOpen(AIMapWhy.Other, capsOut, 5, 5, out int ct) && ct == -1;
        Check(openOk && shutOk && AIFillCross.StaleCost == 4,
            "WCR1 TryStaleOpen: 6 OpensStale codes open at StaleCost(4) outside base; in-base, Object/Unknown/Other, StaleWhy=false, caps=null stay shut");

        // BreakCost parity with AIPathBreak
        int wallCost = AIWayRules.BreakCost(PathBreak.None, true, 100, 20, 1, 60, 60, 40, 30);
        int rootCost = AIWayRules.BreakCost(PathBreak.RootTile, true, 100, 10, 1, 60, 60, 40, 30);
        int obj1Cost = AIWayRules.BreakCost(PathBreak.Object, true, 100, 10, 1, 60, 60, 40, 40);
        int obj2Cost = AIWayRules.BreakCost(PathBreak.Object, true, 100, 10, 2, 60, 60, 40, 40);
        int shortCost = AIWayRules.BreakCost(PathBreak.None, true, 100, 60, 1, 60, 60, 40, 30);
        int unknownCost = AIWayRules.BreakCost(PathBreak.None, false, 100, 0, 1, 60, 60, 40, 30);
        Check(wallCost == AIPathBreak.Cost(true, 100, 20, 60)
              && rootCost == AIPathBreak.Cost(true, 100, 10, 40)
              && obj1Cost == AIPathBreak.ObjectTileCost(true, 100, 10, 40, 1)
              && obj2Cost == AIPathBreak.ObjectTileCost(true, 100, 10, 40, 2)
              && shortCost == -1 && unknownCost == -1,
            $"WCR1 BreakCost: wall({wallCost}), root({rootCost}), object span 1({obj1Cost})/2({obj2Cost}), tool-short({shortCost}), unknown({unknownCost}) match AIPathBreak");
    }

    static void Wcr2_ReachAndBoundaries()
    {
        // Generic Reach<TCell> single HashSet + dist map
        var reached = new HashSet<(int x, int y)>();
        var dist = new Dictionary<(int x, int y), int>();
        var stats = AIWayRules.Reach<(int x, int y)>(
            (0, 0),
            (p, dx, dy) => (p.x + dx, p.y + dy),
            n => n.x >= 0 && n.x <= 2 && n.y >= 0 && n.y <= 1 ? WayReachStep.Pass : WayReachStep.Block,
            reached,
            dist,
            maxDequeue: 100);
        Check(reached.Count == 6 && dist.Count == 6 && dist[(0, 0)] == 0 && dist[(2, 1)] == 3
              && stats.Dequeued == 6 && !stats.HitEdge && !stats.HitExit,
            $"WCR2 generic Reach<TCell>: writes caller HashSet and dist map (count={reached.Count}, dist(2,1)={dist[(2, 1)]})");

        // ClosedByWalk maxCells boundary: 11-cell room with maxCells=10 -> false, reached=11; 10-cell room -> true, reached=10; maxCells<=0 -> false, reached=1
        bool closed11 = AITravelRules.ClosedByWalk(new AITravelRules.Cell(0, 0), c => c.Y == 0 && c.X >= 0 && c.X < 11 ? 1 : 0, 10, out int r11);
        bool closed10 = AITravelRules.ClosedByWalk(new AITravelRules.Cell(0, 0), c => c.Y == 0 && c.X >= 0 && c.X < 10 ? 1 : 0, 10, out int r10);
        bool closed0 = AITravelRules.ClosedByWalk(new AITravelRules.Cell(0, 0), c => 0, 0, out int r0);
        bool closedNeg = AITravelRules.ClosedByWalk(new AITravelRules.Cell(0, 0), c => 0, -1, out int rNeg);
        Check(!closed11 && r11 == 11 && closed10 && r10 == 10 && !closed0 && r0 == 1 && !closedNeg && rNeg == 1,
            $"WCR2 ClosedByWalk maxCells boundary: 11/10=>({closed11},{r11}), 10/10=>({closed10},{r10}), 0=>({closed0},{r0}), -1=>({closedNeg},{rNeg})");

        // ClosedByWalk unobserved start boundary: state(start) < 0 with 1 walkable neighbor -> false; surrounded by walls -> true (reached=1)
        var s0 = new AITravelRules.Cell(0, 0);
        bool unobsWithNbr = AITravelRules.ClosedByWalk(s0, c => c.Equals(s0) ? -1 : c.X == 1 && c.Y == 0 ? 1 : 0, 50, out int rUn1);
        int startReads = 0;
        bool unobsAllWall = AITravelRules.ClosedByWalk(s0, c => { if (c.Equals(s0)) startReads++; return c.Equals(s0) ? -1 : 0; }, 50, out int rUn0);
        Check(!unobsWithNbr && unobsAllWall && rUn0 == 1 && startReads == 0,
            $"WCR2 ClosedByWalk unobserved start: with neighbor=>({unobsWithNbr},r={rUn1}), all walls=>({unobsAllWall},r={rUn0},startReads={startReads})");

        // ReachableInView guard=3000 boundary parity on an infinite open grid
        var refSeen = new HashSet<(int x, int y)> { (0, 0) };
        var refDist = new Dictionary<(int x, int y), int> { [(0, 0)] = 0 };
        var refQ = new Queue<(int x, int y)>();
        refQ.Enqueue((0, 0));
        int guard = 0;
        (int dx, int dy)[] dirs = { (1, 0), (-1, 0), (0, 1), (0, -1) };
        while (refQ.Count > 0 && guard++ < 3000)
        {
            var p = refQ.Dequeue();
            foreach (var d in dirs)
            {
                var n = (p.x + d.dx, p.y + d.dy);
                if (refSeen.Contains(n)) continue;
                refSeen.Add(n);
                refDist[n] = refDist[p] + 1;
                refQ.Enqueue(n);
            }
        }
        var newReach = AIWayRules.Reach((0, 0), (x, y) => WayReachStep.Pass, AIWayRules.DefaultMaxDequeue, collectDist: true);
        bool distMatch = newReach.Reached.SetEquals(refSeen) && newReach.Dist.Count == refDist.Count;
        if (distMatch)
            foreach (var kv in refDist)
                if (!newReach.Dist.TryGetValue(kv.Key, out int d) || d != kv.Value) { distMatch = false; break; }
        Check(distMatch && newReach.Dequeued == 3000 && newReach.HitEdge && !newReach.HitExit,
            $"WCR2 Reach guard=3000 parity: reached={newReach.Reached.Count} (ref={refSeen.Count}), dequeued={newReach.Dequeued}, hitEdge={newReach.HitEdge}");

        // 3-value reach pattern: stopOnExit=true, stopOnEdge=false finds Exit even after hitting Edge in another direction
        var edgeAndExit = AIWayRules.Reach(
            (0, 0),
            (x, y) => x == 1 && y == 0 ? WayReachStep.Edge : x == -1 && y == 0 ? WayReachStep.Exit : WayReachStep.Block,
            maxDequeue: 100,
            stopOnExit: true,
            stopOnEdge: false);
        var edgeOnly = AIWayRules.Reach(
            (0, 0),
            (x, y) => x == 1 && y == 0 ? WayReachStep.Edge : WayReachStep.Block,
            maxDequeue: 100,
            stopOnExit: true,
            stopOnEdge: false);
        Check(edgeAndExit.HitEdge && edgeAndExit.HitExit && edgeAndExit.ExitCell == (-1, 0)
              && edgeOnly.HitEdge && !edgeOnly.HitExit,
            "WCR2 Edge/Exit pattern: stopOnEdge=false continues to find Exit after hitting Edge; edge-only yields HitEdge && !HitExit");

        // AIDoorPass.ReachThroughDoors regression parity
        var doorReached = AIDoorPass.ReachThroughDoors(
            (0, 0),
            t => t.y == 0 && (t.x == 0 || t.x == 2 || t.x == 3),
            t => t == (1, 0));
        Check(doorReached.SetEquals(new[] { (0, 0), (1, 0), (2, 0), (3, 0) }),
            $"WCR2 AIDoorPass.ReachThroughDoors: crosses passable door and reaches cells beyond (count={doorReached.Count})");
    }

    static void Wcr3_WiringAndStaticInvariants()
    {
        string tsk = Src("AITunnelSkill.cs");
        Check(!tsk.Contains("CloseWallFor") && !tsk.Contains("BaseCloseFor") && !tsk.Contains("TrappedEdgeFor")
              && !tsk.Contains("WidenSealWalls") && !tsk.Contains("OthersFillFor")
              && tsk.Contains("public static readonly Func<int2, ObjectID, bool> WallsClosed")
              && tsk.Contains("AIWayLayer.WalkPolicy("),
            "WCR3 AITunnelSkill.cs: 0 removed static policy hooks, WallsClosed sentinel and AIWayLayer.WalkPolicy preserved");

        string pol = Src("AIWayLayer.Policy.cs"), cell = Src("AIWayLayer.Cell.cs");
        var polFields = WFieldsTests.Parse(pol, "AIWayLayer.Policy.cs");
        var cellFields = WFieldsTests.Parse(cell, "AIWayLayer.Cell.cs");
        Check(polFields.Count == 0 && cellFields.Count == 0,
            $"WCR3 AIWayLayer.Policy.cs / AIWayLayer.Cell.cs: 0 mutable static fields (pol={polFields.Count}, cell={cellFields.Count})");

        string tn = Src("AITunnel.cs"), tnBatch = Src("AITunnel.Batch.cs"), tnJob = Src("AITunnel.Job.cs"), hc = Src("AIHomeCost.cs");
        Check(!tn.Contains("AIWayLayer") && !tnBatch.Contains("AIWayLayer") && !tnJob.Contains("AIWayLayer") && !hc.Contains("AIWayLayer"),
            "WCR3 AITunnel.cs / AITunnel.Batch.cs / AITunnel.Job.cs / AIHomeCost.cs: 0 AIWayLayer references (MergeSearchTests pure Core boundary preserved)");
    }
}
