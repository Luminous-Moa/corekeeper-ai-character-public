using System;
using System.Collections.Generic;
using Unity.Mathematics;

public static class DestGlobalPathTests
{
    public static void Run()
    {
        Dgp1DirectUDetourAndDoor();
        Dgp2DirectStandsAndHomeBaseStand();
        Dgp3FrontierClosestLoopGuardAndRouteFrom();
        Dgp4ZoneShutAndNoteEndExempt();
        Dgp5MoveRunRulesWalkLeftAndProgress();
        Dgp6GuardsCooldownsAndCacheInvariants();
        WalkRevisions();
        BoundedSearchAndArrival();
    }

    private static void WalkRevisions()
    {
        bool Invalid(DestGlobalKind kind, float now, int opened = 0, int changed = 0, int seen = 0,
            int zones = 0, int move = 0, bool near = false, int target = 100)
            => DestGlobalRules.ShouldInvalidateCache(1, 1, 100, 0, target, 0, false, 0, zones, false, false,
                true, true, false, near, 0, 0, move, 0, 100, 100 + seen, kind, 10, now, 0, opened, 0, changed);
        int gain = DestGlobalRules.NewSeenTiles + 1;
        foreach (var kind in new[] { DestGlobalKind.NoWay, DestGlobalKind.ZoneShut })
            Program.Check(!Invalid(kind, 20) && !Invalid(kind, 20, changed: 1)
                && !Invalid(kind, 12.99f, 2, 3) && Invalid(kind, 13, 2, 3)
                && !Invalid(kind, 12, seen: gain) && Invalid(kind, 13, seen: gain)
                && Invalid(kind, 10, seen: -1) && Invalid(kind, 10, zones: 1)
                && Invalid(kind, 10, near: true) && Invalid(kind, 10, target: 104)
                && Invalid(kind, 10, move: DestGlobalRules.MoveTiles + 1),
                $"DGP {kind} coalesces openings and discovery only");
        foreach (var kind in new[] { DestGlobalKind.Direct, DestGlobalKind.Frontier })
            Program.Check(!Invalid(kind, 11) && Invalid(kind, 10, changed: 1)
                && Invalid(kind, 10, 1, 1) && Invalid(kind, 10, seen: gain), $"DGP {kind} reacts to walk changes immediately");
    }

    private static void BoundedSearchAndArrival()
    {
        var map = new AIHomeMap((x, y) => 1);
        map.Begin((0, 0), (10, 0));
        map.Step(1);
        Program.Check(!map.Final(0, 1) && map.Final(1, 0)
            && map.Leg((0, 1), 4, null, out _, out _) == AIHomeMap.Answer.NotReady,
            "DGP A* does not settle off-axis g below the f frontier");
        map.Begin((0, 0));
        map.Step(1);
        Program.Check(map.Final(0, 1) && map.Leg((0, 1), 4, null, out _, out _) == AIHomeMap.Answer.Ready,
            "DGP single-source Begin restores Dijkstra");
        map.Release();

        var multi = new DestGlobalLook((0, 0), (10, 0), new[] { (0, 3) }, (x, y) => true,
            (x, y) => 1, null, null);
        while (!multi.Step(1)) { }
        Program.Check(multi.Kind == DestGlobalKind.Direct && multi.EndTile.Equals((0, 3))
            && multi.Steps == 3 && multi.Route(0, 3)?.Count == 3, "DGP shortest stand can lie off the axis toward the center");
        multi.Release();

        var capped = new DestGlobalLook((0, 0), (20, 0), null, (x, y) => true,
            (x, y) => x == 20 && y == 0 ? -1 : 1, null, new[] { (0, 10, 2) }, blockingFledSpot: (x, y) => 17);
        while (!capped.Step(128)) { }
        Program.Check(capped.Capped && !capped.ZoneShut && capped.ZoneShutSpotId == -1 && capped.Kind == DestGlobalKind.NoWay,
            "DGP reaching the cap beside a zone does not prove that the zone blocks the route");
        capped.Release();

        var corridor = new DestGlobalLook((0, 0), (300, 0), null, (x, y) => true,
            (x, y) => ((x == 0 || x == 300) && y >= 0 && y <= 192 || y == 192 && x >= 0 && x <= 300) ? 1 : -1,
            null, null);
        while (!corridor.Step(31)) { }
        Program.Check(corridor.Kind == DestGlobalKind.Direct && corridor.Steps == 684
            && corridor.Route(300, 0)?.Count == 684 && !corridor.Capped, "DGP long walk around a blocked target corridor");
        corridor.Release();
        var diagonal = new DestGlobalLook((0, 0), (300, 300), null, (x, y) => true, (x, y) => 1, null, null);
        while (!diagonal.Step(64)) { }
        Program.Check(diagonal.Kind == DestGlobalKind.Direct && diagonal.Steps == 600 && !diagonal.Capped
            && diagonal.Route(300, 300)?.Count == 600, "DGP equal A* priorities do not exhaust the cap on open ground");
        diagonal.Release();
        Program.Check(DestGlobalRules.BoxPadFor(20) == 79 && DestGlobalRules.BoxPadFor(300) == 256
            && DestGlobalRules.MaxTilesFor(20) == 10592 && DestGlobalRules.MaxTilesFor(500) == 49152,
            "DGP distance limits");
        foreach (int distance in new[] { 20, 500 })
        {
            var open = new DestGlobalLook((0, 0), (distance, 0), null, (x, y) => true,
                (x, y) => x == distance && y == 0 ? -1 : 1, null, null);
            while (!open.Step(128)) { }
            Program.Check(open.Kind == DestGlobalKind.NoWay && open.Capped && open.Tiles == DestGlobalRules.MaxTilesFor(distance),
                $"DGP caps open ground at distance {distance}");
            open.Release();
        }
        var edge = new DestGlobalLook((0, 0), (100, 0), null, (x, y) => x <= 60, (x, y) => 1, null, null);
        while (!edge.Step(128)) { }
        Program.Check(edge.Capped && edge.Tiles == DestGlobalRules.MaxTilesFor(100) && edge.Kind == DestGlobalKind.Frontier
            && edge.EndTile.Equals((60, 0)) && edge.Route(60, 0)?.Count == 60, "DGP preserves a real frontier at the tile cap");
        edge.Release();

        bool beyond = false;
        var box = new DestGlobalLook((0, 0), (20, 0), null,
            (x, y) => { if (x < -79 || x > 99 || Math.Abs(y) > 79) beyond = true; return true; },
            (x, y) => x == 0 ? 1 : -1, null, null);
        while (!box.Step(16)) { }
        Program.Check(!beyond && !box.Capped && box.Kind == DestGlobalKind.NoWay && box.Tiles == 159,
            "DGP clips before reading the map and does not add unseen cells at the box edge");
        box.Release();

        var stands = new[] { (0, 0), (2, 0) };
        var look = new DestGlobalLook((0, 0), (3, 0), stands, (x, y) => true, (x, y) => 1, null, null);
        while (!look.Step(1)) { }
        Program.Check(DestGlobalRules.AlreadyAtStand(new int2(0, 0), stands)
            && !DestGlobalRules.AlreadyAtStand(new int2(1, 0), stands)
            && look.Kind == DestGlobalKind.Direct && look.Steps == 2 && look.Route(2, 0)?.Count == 2,
            "DGP ignores zero-length stands even if the caller searches");
        look.Release();
        Program.Check(MoveRunState.DestWalkMatchesTarget("dig:10,0", GoalKind.Home, false, 16, 0)
            && MoveRunState.DestWalkMatchesTarget("dig:10,0", GoalKind.Follow, false, 17, 0)
            && !MoveRunState.DestWalkMatchesTarget("dig:10,0", GoalKind.Follow, true, 17, 0)
            && !MoveRunState.DestWalkMatchesTarget("dig:10,0", GoalKind.Follow, false, 18, 0)
            && !MoveRunState.DestWalkMatchesTarget("dig:60,0", GoalKind.Home, false, 10, 0)
            && !MoveRunState.DestWalkMatchesTarget("destfar:10,0", GoalKind.Home, false, 10, 0),
            "DGP dig takeover requires a matching destination");
    }

    private static void Dgp1DirectUDetourAndDoor()
    {
        // U-shaped corridor detouring 55 tiles around a wall outside the 40-tile window, passing a door tile.
        var open = new HashSet<(int x, int y)>();
        var doors = new HashSet<(int x, int y)>();
        for (int y = 0; y <= 55; y++) open.Add((0, y));
        for (int x = 0; x <= 20; x++) open.Add((x, 55));
        for (int y = 0; y <= 55; y++) open.Add((20, y));
        doors.Add((10, 55));

        var pool = new AIHomeMap.BlockPool();
        var look = new DestGlobalLook(
            (0, 0), (20, 0), null,
            seen: (x, y) => open.Contains((x, y)) || (x >= -1 && x <= 61 && Math.Abs(y) <= 1),
            cost: (x, y) => !open.Contains((x, y)) ? -1 : doors.Contains((x, y)) ? 2 : 1,
            door: (x, y) => doors.Contains((x, y)),
            zones: null,
            noInWindowRoute: true,
            pool: pool);

        int rounds = 0;
        while (!look.Step(64) && rounds < 200) rounds++;
        var route = look.Route(look.EndTile.x, look.EndTile.y);
        bool routeContiguous = route != null && route.Count > 100 && route[route.Count - 1].Equals(new int2(20, 0));
        if (routeContiguous)
        {
            int2 prev = new int2(0, 0);
            for (int i = 0; i < route.Count; i++)
            {
                int step = Math.Abs(route[i].x - prev.x) + Math.Abs(route[i].y - prev.y);
                if (step != 1) { routeContiguous = false; break; }
                prev = route[i];
            }
        }
        look.Release();

        Program.Check(look.Done && look.Kind == DestGlobalKind.Direct && look.EndTile.Equals((20, 0))
            && look.Steps > 100 && routeContiguous && pool.Returned > 0,
            $"DGP-1 direct U-detour & door: kind={look.Kind} end={look.EndTile} steps={look.Steps} routeLen={(route != null ? route.Count : -1)} contiguous={routeContiguous} returned={pool.Returned}");
    }

    private static void Dgp2DirectStandsAndHomeBaseStand()
    {
        // Target tile (60,0) is blocked (e.g. Core), but a BaseStand tile 5 tiles away (55,0) is reachable.
        var open = new HashSet<(int x, int y)>();
        for (int x = 0; x <= 55; x++) open.Add((x, 0));

        var stands = new List<(int x, int y)> { (55, 0) };
        var look = new DestGlobalLook(
            (0, 0), (60, 0), stands,
            seen: (x, y) => open.Contains((x, y)) || (x == 60 && y == 0),
            cost: (x, y) => open.Contains((x, y)) ? 1 : -1,
            door: (x, y) => false,
            zones: null);

        while (!look.Step(64)) { }
        var route = look.Route(look.EndTile.x, look.EndTile.y);
        look.Release();

        Program.Check(look.Done && look.Kind == DestGlobalKind.Direct && look.EndTile.Equals((55, 0))
            && route != null && route.Count == 55 && route[route.Count - 1].Equals(new int2(55, 0)),
            $"DGP-2 stands & BaseStand: kind={look.Kind} end={look.EndTile} len={(route != null ? route.Count : -1)}");
    }

    private static void Dgp3FrontierClosestLoopGuardAndRouteFrom()
    {
        // Seen corridor extends from (0,0) to (30,0) and (0,20); target is unseen (100,0).
        // Tile (31,0) is unseen, so (30,0) is the closest walkable frontier to (100,0).
        var open = new HashSet<(int x, int y)>();
        for (int x = 0; x <= 30; x++) open.Add((x, 0));
        for (int y = 0; y <= 20; y++) open.Add((0, y));
        bool Seen(int x, int y) => open.Contains((x, y))
            || (x >= -1 && x <= 30 && Math.Abs(y) <= 1)
            || (Math.Abs(x) <= 1 && y >= -1 && y <= 20);

        var look = new DestGlobalLook(
            (0, 0), (100, 0), null,
            seen: Seen,
            cost: (x, y) => open.Contains((x, y)) ? 1 : -1,
            door: (x, y) => false,
            zones: null,
            noInWindowRoute: true);
        while (!look.Step(64)) { }
        var route = look.Route(look.EndTile.x, look.EndTile.y);
        look.Release();

        // Cooling (30,0) leaves only (0,20) which is farther than start (100) -> rejected by loop/gain guard -> NoWay.
        var lookCooled = new DestGlobalLook(
            (0, 0), (100, 0), null,
            seen: Seen,
            cost: (x, y) => open.Contains((x, y)) ? 1 : -1,
            door: (x, y) => false,
            zones: null,
            noInWindowRoute: true,
            isFrontierCooling: (x, y) => x >= 25 && y == 0);
        while (!lookCooled.Step(64)) { }
        lookCooled.Release();

        // RouteFrom reuses FarExploreRules.RouteFrom with RejoinTiles (8).
        var rejoinNear = DestGlobalRules.RouteFrom(route, new int2(15, 3));
        var rejoinFar = DestGlobalRules.RouteFrom(route, new int2(15, 20));

        Program.Check(look.Kind == DestGlobalKind.Frontier && look.EndTile.Equals((30, 0))
            && look.FrontierDist < 70.5f && route != null && route.Count == 30
            && lookCooled.Kind == DestGlobalKind.NoWay
            && rejoinNear != null && rejoinNear[0].Equals(new int2(15, 0))
            && rejoinFar == null,
            $"DGP-3 frontier/guard/RouteFrom: kind={look.Kind} end={look.EndTile} cooled={lookCooled.Kind} rejoinNear={(rejoinNear != null ? rejoinNear.Count : -1)} rejoinFarNull={rejoinFar == null}");
    }

    private static void Dgp4ZoneShutAndNoteEndExempt()
    {
        var open = new HashSet<(int x, int y)>();
        for (int x = 0; x <= 60; x++) open.Add((x, 0));
        var zones = new[] { (30, 0, 5) };

        var look = new DestGlobalLook(
            (0, 0), (60, 0), null,
            seen: (x, y) => open.Contains((x, y)) || (x >= -1 && x <= 61 && Math.Abs(y) <= 1),
            cost: (x, y) => open.Contains((x, y)) ? 1 : -1,
            door: (x, y) => false,
            zones: zones,
            noInWindowRoute: true, blockingFledSpot: (x, y) => x >= 25 && x <= 35 && y == 0 ? 17 : -1);
        while (!look.Step(64)) { }
        look.Release();

        // Frontier destfar: commit is exempt from 45s NoteEnd defer AND TryGetDestInfo returns false (frontier != final destination).
        var P = MoveRunParams.Default;
        var stFr = new MoveRunState(404);
        var frRow = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:40,0", ExKey = "destfar:40,0", X = 40, Y = 0, Progress = true, DestFar = true, DestFarFrontier = true, DestFarGoalX = 60, DestFarGoalY = 0, DestSteps = 40 };
        var fFr = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 60f, DestY = 0f, DestLabel = "먼 곳",
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Frontier, IsFrontier = true, EndX = 40, EndY = 0, Steps = 40, FrontierDist = 20f, StartDist = 60f },
        };
        var pFr = stFr.Decide(new List<MoveRow> { frRow }, fFr, P);
        bool frontierDestInfoFalse = !stFr.TryGetDestInfo("destfar:40,0", out _, out _, out _);
        stFr.NoteEnd("destfar:40,0", 1, "길 막힘", 2f, P);
        bool frontierNotExcluded = !stFr.Excluded("destfar:40,0", 3f);

        // Direct destfar: commit defers for DirectFailCooldownSeconds (30s) on failure and TryGetDestInfo returns true.
        var stDir = new MoveRunState(405);
        var dirRow = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:60,0", ExKey = "destfar:60,0", X = 60, Y = 0, Progress = true, DestFar = true, DestFarFrontier = false, DestFarGoalX = 60, DestFarGoalY = 0, DestSteps = 60 };
        var fDir = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 60f, DestY = 0f, DestLabel = "먼 곳",
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Direct, EndX = 60, EndY = 0, Steps = 60, StartDist = 60f },
        };
        var pDir = stDir.Decide(new List<MoveRow> { dirRow }, fDir, P);
        bool directDestInfoTrue = stDir.TryGetDestInfo("destfar:60,0", out int dx, out int dy, out _) && dx == 60 && dy == 0;
        stDir.NoteEnd("destfar:60,0", 1, "문 막힘", 2f, P);
        bool directExcludedDuring30s = stDir.Excluded("destfar:60,0", 10f);
        bool directReleasedAfter30s = !stDir.Excluded("destfar:60,0", 33f);

        // Direct cooling skips cooling stands in DestGlobalLook.
        var lookDirectCool = new DestGlobalLook(
            (0, 0), (60, 0), null,
            seen: (x, y) => open.Contains((x, y)) || (x >= -1 && x <= 61 && Math.Abs(y) <= 1),
            cost: (x, y) => open.Contains((x, y)) ? 1 : -1,
            door: (x, y) => false,
            zones: null,
            noInWindowRoute: true,
            isDirectCooling: (x, y) => x == 60 && y == 0);
        while (!lookDirectCool.Step(64)) { }
        lookDirectCool.Release();

        Program.Check(look.Kind == DestGlobalKind.ZoneShut && look.ZoneShut && look.ZoneShutSpotId == 17
            && pFr.Rule == "M-먼목적지경계로" && frontierDestInfoFalse && frontierNotExcluded
            && pDir.Rule == "M-먼목적지로" && directDestInfoTrue && directExcludedDuring30s && directReleasedAfter30s
            && lookDirectCool.Kind == DestGlobalKind.NoWay,
            $"DGP-4 zoneShut, Frontier exempt vs Direct 30s cooldown: kind={look.Kind} fr={pFr.Rule}(info={frontierDestInfoFalse},ex={!frontierNotExcluded}) dir={pDir.Rule}(info={directDestInfoTrue},ex10={directExcludedDuring30s},ex33={!directReleasedAfter30s}) coolKind={lookDirectCool.Kind}");
    }

    private static void Dgp5MoveRunRulesWalkLeftAndProgress()
    {
        var P = MoveRunParams.Default;

        // 1. Standing while Searching -> M-먼목적지탐색중 (DestFarWaiting=true), after 3.0s falls back to exploration.
        var stWait = new MoveRunState(501);
        var exitRow = new MoveRunRow { Kind = "explore", Key = "travel:area:1:5,0", ExKey = "exit:5,0", X = 5, Y = 0, ExitMark = AIExploreJudge.ExitNew, Path = 5, HasFrontier = true, FX = 15, FY = 0 };
        var waitCtl = new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var fSearch1 = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 100f, DestY = 0f, DestLabel = "먼 곳",
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 1.0f, StartDist = 100f },
        };
        var pWait = stWait.Decide(new List<MoveRow> { exitRow, waitCtl }, fSearch1, P);
        var fSearchOver = new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 4f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 100f, DestY = 0f, DestLabel = "먼 곳",
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 3.5f, StartDist = 100f },
        };
        var pFallback = stWait.Decide(new List<MoveRow> { exitRow, waitCtl }, fSearchOver, P);

        // 2. Running exploration is NOT interrupted by DestGlobalKind.Searching.
        var stKeep = new MoveRunState(502);
        stKeep.Decide(new List<MoveRow> { exitRow, waitCtl }, new MoveRunFacts { Step = GoalKind.Goto, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100, HasDest = true, DestX = 100f, DestY = 0f }, P);
        var contEx = new MoveRunRow { Kind = "continue", Key = exitRow.Key, ExKey = "continue" };
        var pKeep = stKeep.Decide(new List<MoveRow> { contEx, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 5f, X = 2f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = exitRow.Key, HasDest = true, DestX = 100f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 0.5f, StartDist = 98f },
        }, P);

        // 3. DestFarWalk WalkLeft progress prevents 30s StallSeconds during U-detour; target shift >= 8 tiles on Hunt/Follow switches.
        var stWalk = new MoveRunState(503);
        var dfRow = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:100,0", ExKey = "destfar:100,0", X = 100, Y = 0, Progress = true, DestFar = true, DestSteps = 120 };
        stWalk.Decide(new List<MoveRow> { dfRow, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 100f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Direct, EndX = 100, EndY = 0, Steps = 120 },
        }, P);
        var contDf = new MoveRunRow { Kind = "continue", Key = "destfar:100,0", ExKey = "continue", Progress = true };
        var stopCtl = new MoveRunRow { Kind = "stop_action", Key = "stop_action", ExKey = "stop_action" };
        MoveRunPick pU = null;
        for (float t = 5f; t <= 45f; t += 5f)
        {
            pU = stWalk.Decide(new List<MoveRow> { contDf, stopCtl, waitCtl }, new MoveRunFacts
            {
                Step = GoalKind.Hunt, Now = t, X = 0f, Y = t, Hp = 100, MaxHp = 100, Hunger = 100,
                RunningKey = "destfar:100,0", HasDest = true, DestX = 100f, DestY = 0f,
                WalkLeft = 120 - (int)(t * 2f), WalkWallsLeft = 0, WallsMined = 0,
                DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Direct, EndX = 100, EndY = 0, Steps = 120 },
            }, P);
        }
        var pShifted = stWalk.Decide(new List<MoveRow> { contDf, stopCtl, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 50f, X = 0f, Y = 45f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "destfar:100,0", HasDest = true, DestX = 115f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Direct, EndX = 115, EndY = 0, Steps = 135 },
        }, P);

        // 4. IsStallOrWaitRule classifies active move/search rules as false and stall/wait/danger-wait rules as true.
        bool ruleCheck = !MoveRunState.IsStallOrWaitRule("M-먼목적지로")
            && !MoveRunState.IsStallOrWaitRule("M-먼목적지경계로")
            && !MoveRunState.IsStallOrWaitRule("M-먼목적지탐색중")
            && !MoveRunState.IsStallOrWaitRule("M-목적지쪽탐험")
            && !MoveRunState.IsStallOrWaitRule("M-목적지쪽파기")
            && !MoveRunState.IsStallOrWaitRule("M-못본곳파기")
            && MoveRunState.IsStallOrWaitRule("M-기다림")
            && MoveRunState.IsStallOrWaitRule("M-할일없음")
            && MoveRunState.IsStallOrWaitRule("M-탐색멈춤")
            && MoveRunState.IsStallOrWaitRule(MoveRunState.RuleDangerWait)
            && MoveRunState.IsStallOrWaitRule("M-따라가기위험대기");

        Program.Check(pWait.Rule == "M-먼목적지탐색중" && pWait.DestFarWaiting && !pWait.Nothing
            && pFallback.Rule == "M-목적지쪽탐험"
            && (pKeep.Rule == "M-탐험계속" || pKeep.Rule == "M-최소유지")
            && pU.Rule == "M-가던길계속" && stWalk.StallSteps == 0
            && pShifted.Rule == "M-탐색멈춤"
            && ruleCheck,
            $"DGP-5 MoveRun rules: wait={pWait.Rule}({pWait.DestFarWaiting}) fb={pFallback.Rule} keep={pKeep.Rule} uDetour={pU.Rule}(stall={stWalk.StallSteps}) shifted={pShifted.Rule} ruleCheck={ruleCheck}");
    }

    private static void Dgp6GuardsCooldownsAndCacheInvariants()
    {
        var P = MoveRunParams.Default;
        var waitCtl = new MoveRunRow { Kind = "wait", Key = "wait", ExKey = "wait" };
        var stopCtl = new MoveRunRow { Kind = "stop_action", Key = "stop_action", ExKey = "stop_action" };

        // 1. Moving TargetMoved uses Euclidean distance >= 8 (diagonal (6,6) dist ~8.49 triggers; (5,5) dist ~7.07 does not).
        bool diagMoved = DestGlobalRules.TargetMoved(0, 0, 6, 6, movingTarget: true);
        bool diagNear = !DestGlobalRules.TargetMoved(0, 0, 5, 5, movingTarget: true);
        bool staticSame = !DestGlobalRules.TargetMoved(0, 0, 2, 2, movingTarget: false);
        bool staticMoved = DestGlobalRules.TargetMoved(0, 0, 3, 0, movingTarget: false);

        // 2. Non-owned takeover does NOT treat Searching as matching; committed Frontier switches when moving target shifts >= 8 tiles.
        var stTakeover = new MoveRunState(601);
        var contForeign = new MoveRunRow { Kind = "continue", Key = "destfar:40,0", ExKey = "continue", Progress = true };
        var pForeignSearch = stTakeover.Decide(new List<MoveRow> { contForeign, stopCtl, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 1f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "destfar:40,0", HasDest = true, DestX = 100f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 0.5f, StartDist = 100f },
        }, P);

        var stFrShift = new MoveRunState(602);
        var frRow = new MoveRunRow { Kind = "destfarwalk", Key = "destfar:40,0", ExKey = "destfar:40,0", X = 40, Y = 0, Progress = true, DestFar = true, DestFarFrontier = true, DestFarGoalX = 100, DestFarGoalY = 0, DestSteps = 40 };
        stFrShift.Decide(new List<MoveRow> { frRow, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 0f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 100f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Frontier, IsFrontier = true, EndX = 40, EndY = 0, Steps = 40, FrontierDist = 60f, StartDist = 100f },
        }, P);
        var contFr = new MoveRunRow { Kind = "continue", Key = "destfar:40,0", ExKey = "continue", Progress = true };
        // Active committed Frontier keeps walking even if re-search reports NoWay while target hasn't shifted.
        var pFrKeepNoWay = stFrShift.Decide(new List<MoveRow> { contFr, stopCtl, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 10f, X = 20f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "destfar:40,0", HasDest = true, DestX = 102f, DestY = 0f, WalkLeft = 20,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.NoWay, StartDist = 82f },
        }, P);
        // Once moving target shifts >= 8 tiles from committed goal (100,0) -> (110,0), Frontier stops even during Searching.
        var pFrShifted = stFrShift.Decide(new List<MoveRow> { contFr, stopCtl, waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Hunt, Now = 15f, X = 25f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            RunningKey = "destfar:40,0", HasDest = true, DestX = 110f, DestY = 0f, WalkLeft = 15,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 0.5f, StartDist = 85f },
        }, P);

        // 3. WaitStartAt persists across search restarts within same GoalRev and resets on GoalRev change;
        //    pick.Nothing stays false while DestFar is Searching even past 3s wait when no fallback exists.
        float waitStart = -99f;
        int waitGoalRev = -1;
        float e0 = DestGlobalRules.AdvanceWaitStart(ref waitStart, ref waitGoalRev, goalRev: 7, now: 10f);
        float e1 = DestGlobalRules.AdvanceWaitStart(ref waitStart, ref waitGoalRev, goalRev: 7, now: 12.5f);
        float e2 = DestGlobalRules.AdvanceWaitStart(ref waitStart, ref waitGoalRev, goalRev: 8, now: 13f);
        var stNothing = new MoveRunState(603);
        var pSearchNothing = stNothing.Decide(new List<MoveRow> { waitCtl }, new MoveRunFacts
        {
            Step = GoalKind.Goto, Now = 20f, X = 0f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
            HasDest = true, DestX = 100f, DestY = 0f,
            DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Searching, SearchElapsed = 3.5f, StartDist = 100f },
        }, P);

        bool activeFrKeeps = !DestGlobalRules.ShouldInvalidateCache(
            1, 1, 100, 0, 100, 0, false, 0, 0, false, false, true, true, false, false,
            0, 0, 40, 0, 100, 105, DestGlobalKind.Frontier, 10, 11, 50, 50, 55, 55, checkMoveDistance: false);
        bool walkOpensWall = DestGlobalRules.ShouldInvalidateCache(
            1, 1, 100, 0, 100, 0, false, 0, 0, false, false, true, true, false, false,
            0, 0, 0, 0, 100, 100, DestGlobalKind.NoWay, 10, 13, 50, 51, 55, 56);
        bool errCoolActive = DestGlobalRules.IsErrorCooling(10f, 15f);
        bool errCoolExpired = !DestGlobalRules.IsErrorCooling(10f, 20f);
        float nextExp = DestGlobalRules.EarliestExpiry(
            10f,
            new Dictionary<long, float> { [1L] = 8f, [2L] = 45f },
            new Dictionary<long, float> { [3L] = 32f });
        float noExp = DestGlobalRules.EarliestExpiry(
            50f,
            new Dictionary<long, float> { [1L] = 8f, [2L] = 45f },
            new Dictionary<long, float> { [3L] = 32f });

        MoveRunPick HomeFrontier(int spotX)
        {
            var state = new MoveRunState(604);
            state.Way.InMain = (x, y) => x * x + y * y <= 25f;
            state.Way.InMainWithin = (x, y, m) => x * x + y * y <= (5 + m) * (5 + m);
            for (int i = 0; i < 2; i++) state.Way.NoteFlight(spotX, 0, CombatFleeCause.Health, i, FightSpotParams.Default);
            var row = new MoveRunRow
            {
                Kind = "destfarwalk", Key = "destfar:7,0", ExKey = "destfar:7,0",
                X = 7, Y = 0, Progress = true, DestFar = true, DestFarFrontier = true,
                DestFarGoalX = 0, DestFarGoalY = 0, DestSteps = 53,
                Route = new List<int2> { new int2(50, 0), new int2(30, 0), new int2(10, 0), new int2(7, 0) },
            };
            return state.Decide(new List<MoveRow> { row, waitCtl }, new MoveRunFacts
            {
                Step = GoalKind.Home, Now = 5f, X = 60f, Y = 0f, Hp = 100, MaxHp = 100, Hunger = 100,
                HasDest = true, DestX = 0f, DestY = 0f, DestLabel = "기지",
                DestFar = new DestGlobalFacts { Kind = DestGlobalKind.Frontier, IsFrontier = true, EndX = 7, EndY = 0, Steps = 53, FrontierDist = 7f, StartDist = 60f },
            }, P);
        }
        var pHomeFr = HomeFrontier(10);
        var pFarFr = HomeFrontier(30);
        Program.Check(pFarFr.Rule == "H-위험구역대기", $"DGP distant flight blocks home frontier: {pFarFr.Rule}");

        // 6. Wiring checks for IsMoveFledGuardActive, sync DestApproach loop removal, GraveHazard invalidation, and narrowed Follow global check.
        string dgpSrc = NoProgressTests.Src("AIDestGlobalPath.cs");
        string msSrc = NoProgressTests.Src("AIBrain.MoveScript.cs");
        bool wiringOk = dgpSrc.Contains("AIBrain.IsMoveFledGuardActive(destTile, fledSig, now)")
            && dgpSrc.Contains("slot.FailedDirects")
            && dgpSrc.Contains("slot.NextCooldownExpiry")
            && msSrc.Contains("internal static bool IsMoveFledGuardActive(")
            && !msSrc.Contains("move rules: approach direct row failed")
            && msSrc.Contains("moveStep == GoalKind.Grave && !DestApproachOn")
            && msSrc.Contains("st.FollowVisibleNeedsDest(");

        Program.Check(diagMoved && diagNear && staticSame && staticMoved
            && pForeignSearch.Rule == "M-탐색멈춤"
            && pFrKeepNoWay.Rule == "M-가던길계속"
            && pFrShifted.Rule == "M-탐색멈춤"
            && Math.Abs(e0) < 1e-4f && Math.Abs(e1 - 2.5f) < 1e-4f && Math.Abs(e2) < 1e-4f
            && !pSearchNothing.Nothing
            && activeFrKeeps && walkOpensWall && errCoolActive && errCoolExpired
            && Math.Abs(nextExp - 32f) < 1e-4f && noExp == float.MaxValue
            && pHomeFr.Rule == "M-먼목적지경계로"
            && wiringOk,
            $"DGP-6 invariants: moved=({diagMoved},{diagNear}) foreign={pForeignSearch.Rule} frKeep={pFrKeepNoWay.Rule} frShift={pFrShifted.Rule} wait=({e0:F1},{e1:F1},{e2:F1}) nothing={pSearchNothing.Nothing} cache=({activeFrKeeps},{walkOpensWall}) err=({errCoolActive},{errCoolExpired}) exp=({nextExp:F1},{noExp == float.MaxValue}) homeFr={pHomeFr.Rule} wiring={wiringOk}");
    }
}
