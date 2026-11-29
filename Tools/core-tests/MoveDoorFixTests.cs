// 이동 문 고침 (movefix-m1-20261116; work/2026-11/2026-11-16-이동문고침/impl.md) — the three defects of the 채집·이동 합본 실기
// (live-result.md 6절, m1-investigation.md):
//   MDF1 (M1)  a walk through a closed door the planner passes (PassDoorTile) 13-14 tiles off: the NearDoor guess finds none, the
//              walk's one more tile search with those doors passable hands the first closed one to the door step
//              (AIDoorPass.WayDoorWanted / WalkTile / DoorOpenToo / WayDoor, AITravelRules.KnownPath openToo; AINavigator wiring)
//   MDF2 (M1b) a root behind a closed door the walk may pass is offered (AIDoorPass.ReachThroughDoors, AIBrain DoorReachable: the
//              root choices only; the shared in-view reach as it was)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using C = AITravelRules.Cell;

public static class MoveDoorFixTests
{
    static void Check(bool ok, string what) => Program.Check(ok, what);
    public static string Bench = "";   // review-1 R2: the cost numbers of the last MDF1 run (also in its check line)
    public static int FarCells = -1;   // review-2 N2: the cells the search toward the target took in the 120-tile scene
    static string Src(string rel) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");

    // ------------------------------------------------------------------ the scenes
    // A ring of walls (lo..hi, the border cells blocked) in an open field; one door on the border. kind: the door's kind as the walk
    // sees it — "own" (an own edge door / my door: written walkable in the stored map, IsWalkDoorTile), "team" (another member's door,
    // TeamDoorTile), "host" (the host-door book, ExtraWalkDoor), "none" (a door nobody lets this walk through)
    sealed class Scene
    {
        public readonly Dictionary<C, bool> Map = new Dictionary<C, bool>();
        public readonly HashSet<(int x, int y)> Obj = new HashSet<(int x, int y)>();   // object footprints in view now (_objBlockedNow)
        public readonly HashSet<(int x, int y)> Own = new HashSet<(int x, int y)>(), Team = new HashSet<(int x, int y)>(), Host = new HashSet<(int x, int y)>();
        public (int x, int y) At, Target; public float Tol;
        // AIEdge.Place.cs:60 PassDoorTile = IsWalkDoorTile || TeamDoorTile || ExtraWalkDoor (the source check below holds the line)
        public bool Pass((int x, int y) t) => Own.Contains(t) || Team.Contains(t) || Host.Contains(t);
        public readonly HashSet<(int x, int y)> Present = new HashSet<(int x, int y)>();   // a door object at the tile now (AIDoorFacts, review-1 R3)
        // review-1 R2 · R3: the doors the search reads, taken once (AINavigator.TakeDoorsNow): present now and PassDoorTile
        public HashSet<(int x, int y)> Now => AIDoorPass.DoorsNow(Present, Pass);
        public bool Known((int x, int y) t) => Map.TryGetValue(new C(t.x, t.y), out bool w) && w;
        // AINavigator's `allowed` (doors: _doorsPassable; knownOnly false) and the way door's search (doors true)
        public Func<C, bool> Allowed(bool doors) { var now = Now; return c => { var t = (c.X, c.Y); return AIDoorPass.WalkTile(Known(t), now.Contains(t), Own.Contains(t), doors, true, t == Target, Obj.Contains(t)); }; }
        public Func<C, bool> OpenToo { get { var now = Now; return c => { var t = (c.X, c.Y); return AIDoorPass.DoorOpenToo(true, now.Contains(t), Own.Contains(t)); }; } }
        public List<(int x, int y)> Path(bool doors, (int x, int y) to, float tol)
            => AITravelRules.KnownPathToward(new C(At.x, At.y), new C(to.x, to.y), Map, Allowed(doors), tol, doors ? OpenToo : null, AIDoorPass.WayDoorMaxCells, out _, out _)?.Select(c => (c.X, c.Y)).ToList();
    }
    static Scene Ring(int x0, int y0, int x1, int y1, (int x, int y) door, string kind, (int x, int y) at, (int x, int y) target, float tol = 0f)
    {
        var s = new Scene { At = at, Target = target, Tol = tol };
        for (int x = x0 - 12; x <= x1 + 12; x++) for (int y = y0 - 12; y <= y1 + 12; y++)
        {
            bool border = x >= x0 && x <= x1 && y >= y0 && y <= y1 && (x == x0 || x == x1 || y == y0 || y == y1);
            s.Map[new C(x, y)] = !border;
        }
        // the door tile: an own door is written walkable (AITravel.ObserveView: IsWalkDoorTile), any other closed door blocked (K6)
        s.Map[new C(door.x, door.y)] = kind == "own";
        s.Obj.Add(door); s.Present.Add(door);   // closed: its collider (BASE-PROBE collider=Collide aiBlocked=True); a door object stands there
        if (kind == "own") s.Own.Add(door); else if (kind == "team") s.Team.Add(door); else if (kind == "host") s.Host.Add(door);
        return s;
    }
    static float D((int x, int y) a, (int x, int y) b) => (float)Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

    // What AINavigator does on a walk start: the first tile A* (no doors), then NoPathRetry — NearDoor (OwnDoorToward's my-door list:
    // host and team doors join it), NoPathNext, and with this fix the way door; then the tile A* to the door (_segGoal, tolerance 0)
    sealed class WalkOut { public bool firstPath, nearDoor, wayWanted, searched, wayDoor, toDoor, doorStep; public AIDoorPass.NoPathStep next; public (int x, int y) door; public int toDoorLen; }
    static WalkOut Walk(Scene s, bool fixOn = true)
    {
        var w = new WalkOut();
        w.firstPath = s.Path(false, s.Target, s.Tol) != null;
        if (w.firstPath) return w;
        var my = new List<(int x, int y)>(); foreach (var d in s.Team.Concat(s.Host)) my.Add(d); foreach (var d in s.Own) my.Add(d);
        w.nearDoor = AIPlaces.NearDoor(s.At, s.Target, new List<(int x, int y)>(), my, out _);
        bool shortNear = D(s.At, s.Target) <= 3f;
        w.next = AIDoorPass.NoPathNext(w.nearDoor, false, false, false, shortNear, false, false, false);
        w.wayWanted = fixOn && AIDoorPass.WayDoorWanted(w.next, false, false, false);
        if (!w.wayWanted) return w;
        var now = s.Now; Func<(int x, int y), bool> blocked = t => !s.Known(t) || s.Obj.Contains(t);
        w.searched = AIDoorPass.WaySearchWanted(now, blocked, new HashSet<(int x, int y)>());   // review-1 R2: no closed passable door there now: no search
        if (!w.searched) return w;
        var way = s.Path(true, s.Target, s.Tol);
        w.wayDoor = AIDoorPass.WayDoor(way, now.Contains, blocked, new HashSet<(int x, int y)>(), out w.door);
        if (!w.wayDoor) return w;
        var toDoor = s.Path(true, w.door, 0f);
        w.toDoor = toDoor != null && toDoor.Count > 0 && toDoor[toDoor.Count - 1] == w.door;
        w.toDoorLen = toDoor?.Count ?? -1;
        // the door step (AINavigator.DoorStep) takes a PassDoorTile tile of the path within 1.6 of the body: the walk's last step is the door
        w.doorStep = w.toDoor && s.Pass(w.door) && (toDoor.Count < 2 || D(toDoor[toDoor.Count - 2], w.door) <= 1.6f);
        return w;
    }

    public static void RunWayDoor()
    {
        // B3 mc-door: Gemini (29,-12), plan step 'walk to (17,-12)' inside the ring 15..25 × -17..-7, the host door (15,-12) 14 tiles off
        foreach (var kind in new[] { "host", "team", "own" })
        {
            var s = Ring(15, -17, 25, -7, (15, -12), kind, (29, -12), (17, -12));
            var w = Walk(s);
            Check(!w.firstPath && !w.nearDoor && w.next == AIDoorPass.NoPathStep.Fail && D(s.At, (15, -12)) > AIPlaces.NearDoorR,
                $"MDF1 B3 {kind} door 14 tiles off: the first tile A* finds no way, NearDoor (12 tiles) refuses the door, NoPathNext says Fail (as the live run)");
            Check(w.wayWanted && w.wayDoor && w.door == (15, -12) && w.toDoor && w.doorStep,
                $"MDF1 B3 {kind} door: the way door search finds ({w.door.x},{w.door.y}), the tile A* to it reaches the door ({w.toDoorLen} tiles), the door step takes it");
            var off = Walk(s, false);
            Check(!off.wayWanted && !off.wayDoor, $"MDF1 B3 {kind} door: without the way door (the walk before the fix) nothing tries the door — '길 없음'");
        }
        // B4 mc-drop: a plain pickup goto (no plan) to (22,-12) with the same host door; the detour is also over straight + 12 (21 > 19)
        {
            var s = Ring(15, -17, 25, -7, (15, -12), "host", (29, -12), (22, -12), 1.0f);
            float detour = D(s.At, (15, -12)) + D((15, -12), s.Target);
            var w = Walk(s);
            Check(detour > D(s.At, s.Target) + AIPlaces.NearDoorExtra && !w.nearDoor && w.wayDoor && w.door == (15, -12) && w.toDoor && w.doorStep,
                $"MDF1 B4 pickup walk without a plan (tolerance 1): the detour {detour:F0} > straight + 12, NearDoor refuses; the way door (15,-12) is taken");
        }
        // R1-3 g5-host-door: Gemini (41,44) to the base (50,44), Claude's door (53,49) — a team door for Gemini, 13.0 tiles off
        {
            var s = Ring(45, 39, 55, 49, (53, 49), "team", (41, 44), (50, 44));
            var w = Walk(s);
            Check(Math.Abs(D(s.At, (53, 49)) - 13f) < 0.01f && !w.nearDoor && w.wayDoor && w.door == (53, 49) && w.toDoor && w.doorStep,
                "MDF1 R1-3 team door 13 tiles off: NearDoor refuses, the way door (53,49) is taken and reached");
        }
        // a door nobody lets this walk through (not own, not a team door, not in the host book): no way door, the walk fails as before
        {
            var s = Ring(15, -17, 25, -7, (15, -12), "none", (29, -12), (17, -12));
            var w = Walk(s);
            Check(w.wayWanted && !w.searched && !w.wayDoor, "MDF1 a closed door the walk may not pass: no way door search at all (review-1 R2: no closed passable door there), the walk fails '길 없음' as before");
        }
        // near doors keep the NearDoor guess first (the 12-tile try): a host door 4 tiles off — OwnDoor, no way door search
        {
            var s = Ring(15, -17, 25, -7, (15, -12), "host", (11, -12), (19, -12));
            var w = Walk(s);
            Check(w.nearDoor && w.next == AIDoorPass.NoPathStep.OwnDoor && !w.wayWanted, "MDF1 a door 4 tiles off: the NearDoor guess comes first (OwnDoor), the way door search does not run");
            // and its A* to the door now reaches a host door (K6 left it blocked in the stored map: the near try failed there too)
            var to = s.Path(true, (15, -12), 0f);
            Check(to != null && to[to.Count - 1] == (15, -12) && s.Path(false, (15, -12), 0f) == null,
                "MDF1 the tile A* to a host door with doors passable reaches it (KnownPath openToo); without doors it does not");
        }
        // the gate: once per walk, never with doors passable already, never past a door, only after Fail
        Check(AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, false, false)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, false, false, true)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.Fail, true, false, false)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.FailAfterDoor, false, true, false)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.OwnDoor, false, false, false)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.ShortHop, false, false, false)
            && !AIDoorPass.WayDoorWanted(AIDoorPass.NoPathStep.PadHop, false, false, false),
            "MDF1 WayDoorWanted: only after Fail, once per walk, not while a door is walked to, not past a door");
        // WayDoor: the first closed passable door not used; an open passable door on the way (no collider, map walkable) is skipped
        {
            var way = new List<(int x, int y)> { (1, 0), (2, 0), (3, 0), (4, 0), (5, 0) };
            var pass = new HashSet<(int x, int y)> { (2, 0), (4, 0), (5, 0) }; var blocked = new HashSet<(int x, int y)> { (4, 0), (5, 0) };
            bool a = AIDoorPass.WayDoor(way, pass.Contains, blocked.Contains, null, out var d1);
            bool b = AIDoorPass.WayDoor(way, pass.Contains, blocked.Contains, new HashSet<(int x, int y)> { (4, 0) }, out var d2);
            bool c = AIDoorPass.WayDoor(way, pass.Contains, blocked.Contains, new HashSet<(int x, int y)> { (4, 0), (5, 0) }, out _);
            Check(a && d1 == (4, 0) && b && d2 == (5, 0) && !c && !AIDoorPass.WayDoor(null, pass.Contains, blocked.Contains, null, out _),
                "MDF1 WayDoor: the first closed door the walk may pass (an open one is walked), not one used, none on no way");
        }
        // walks that end in a path: KnownPath with openToo null is the search as before (a copy of the old one, random maps and rules)
        {
            var rnd = new Random(1116); int same = 0, n = 0, found = 0;
            for (int k = 0; k < 300; k++)
            {
                var map = new Dictionary<C, bool>();
                for (int x = 0; x < 14; x++) for (int y = 0; y < 14; y++) if (rnd.NextDouble() < 0.92) map[new C(x, y)] = rnd.NextDouble() < 0.72;
                var bad = new HashSet<C>(); for (int i = 0; i < 6; i++) bad.Add(new C(rnd.Next(14), rnd.Next(14)));
                var st = new C(rnd.Next(14), rnd.Next(14)); var go = new C(rnd.Next(14), rnd.Next(14)); float tol = rnd.Next(3) * 0.75f;
                Func<C, bool> al = c => !bad.Contains(c);
                var p0 = OldKnownPath(st, go, map, al, tol); var p1 = AITravelRules.KnownPath(st, go, map, al, tol); var p2 = AITravelRules.KnownPath(st, go, map, al, tol, null);
                n++; if (p0 != null) found++;
                if (Same(p0, p1) && Same(p0, p2)) same++;
            }
            Check(same == n && found > 30, $"MDF1 KnownPath without openToo = the old search on {n} random maps ({same} the same, {found} with a way)");
        }
        // review-1 R3: a door remembered (Gemini's State, the host book) but gone since — no door object at the tile now
        {
            var s = Ring(15, -17, 25, -7, (15, -12), "team", (29, -12), (17, -12));
            s.Present.Clear(); s.Obj.Clear();   // broken: the tile reads as a wall now (stored map blocked), no collider, no door object
            var w = Walk(s);
            Check(w.wayWanted && !w.searched && !w.wayDoor && s.Path(true, (15, -12), 0f) == null,
                "MDF1 review-1 R3: a team door remembered but removed is no passable door — no way door search, and the A* with doors passable does not plan onto its tile");
            Check(AIDoorPass.StaleSegDoor(true, true, false, 1.0f, false) && !AIDoorPass.StaleSegDoor(true, true, false, 1.0f, true) && !AIDoorPass.StaleSegDoor(true, true, false, 2.5f, false)
                && !AIDoorPass.StaleSegDoor(false, true, false, 1.0f, false) && !AIDoorPass.StaleSegDoor(true, false, false, 1.0f, false) && !AIDoorPass.StaleSegDoor(true, true, true, 1.0f, false),
                "MDF1 review-1 R3: StaleSegDoor — by the door walked to (≤ 1.6) with no door there: the door marked used; not with the door there, far off, without doors passable or a door goal, nor in a door step");
        }
        // review-2 N2: a far target past a near door — Gemini (0,0) in open known ground west of a long wall (x = 10, y -130..130) with a
        // team door (10,0) 10 tiles off, the target (120,0) 120 tiles off east in open known ground. The BFS spreads both ways and stops
        // at the ceiling; the search toward the target (KnownPathToward) finds the door's way within it
        {
            var s = new Scene { At = (0, 0), Target = (120, 0), Tol = 0f };
            for (int x = -130; x <= 140; x++) for (int y = -130; y <= 130; y++) s.Map[new C(x, y)] = x != 10;
            s.Team.Add((10, 0)); s.Obj.Add((10, 0)); s.Present.Add((10, 0));
            var bfs = AITravelRules.KnownPathCapped(new C(0, 0), new C(120, 0), s.Map, s.Allowed(true), 0f, s.OpenToo, AIDoorPass.WayDoorMaxCells, out bool bfsCap, out int bfsCells);
            var way = AITravelRules.KnownPathToward(new C(0, 0), new C(120, 0), s.Map, s.Allowed(true), 0f, s.OpenToo, AIDoorPass.WayDoorMaxCells, out bool cap, out int cells);
            var bfsAll = AITravelRules.KnownPathCapped(new C(0, 0), new C(120, 0), s.Map, s.Allowed(true), 0f, s.OpenToo, int.MaxValue, out _, out _);
            FarCells = cells;
            bool wd = AIDoorPass.WayDoor(way?.Select(c => (c.X, c.Y)).ToList(), s.Now.Contains, t => !s.Known(t) || s.Obj.Contains(t), null, out var wdoor);
            Check(bfs == null && bfsCap && way != null && !cap && cells < AIDoorPass.WayDoorMaxCells && way.Count == bfsAll.Count && wd && wdoor == (10, 0),
                $"MDF1 review-2 N2: door 10 tiles off, target 120 tiles off — the BFS stops at the {AIDoorPass.WayDoorMaxCells}-cell cap ({bfsCells} cells), the search toward the target finds the door's way ({way?.Count} tiles, as short as the full BFS's) in {cells} cells; the way door (10,0) is taken");
        }
        // KnownPathToward finds a way exactly when KnownPath does, as short (random maps, tolerances)
        {
            var rnd = new Random(1117); int same = 0, n = 0, found = 0;
            for (int k = 0; k < 300; k++)
            {
                var map = new Dictionary<C, bool>();
                for (int x = 0; x < 14; x++) for (int y = 0; y < 14; y++) if (rnd.NextDouble() < 0.92) map[new C(x, y)] = rnd.NextDouble() < 0.72;
                var st = new C(rnd.Next(14), rnd.Next(14)); var go = new C(rnd.Next(14), rnd.Next(14)); float tol = rnd.Next(3) * 0.75f;
                var p0 = AITravelRules.KnownPath(st, go, map, null, tol);
                var p1 = AITravelRules.KnownPathToward(st, go, map, null, tol, null, int.MaxValue, out _, out _);
                n++; if (p0 != null) found++;
                if (p0 == null ? p1 == null : p1 != null && p1.Count == p0.Count && (p1.Count == 0 || AITravelRules.Approach(p1[p1.Count - 1], go, tol, map, null))) same++;
            }
            Check(same == n && found > 30, $"MDF1 review-2 N2: KnownPathToward finds a way exactly where KnownPath does, as short, on {n} random maps ({same} agree, {found} with a way)");
        }
        // review-1 R2: the cost of one failing walk on a big known map (300 × 300 open cells, the target walled in)
        {
            var map = new Dictionary<C, bool>();
            for (int x = 0; x < 300; x++) for (int y = 0; y < 300; y++) map[new C(x, y)] = true;
            var goal = (200, 200); foreach (var d in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }) map[new C(goal.Item1 + d.Item1, goal.Item2 + d.Item2)] = false;
            int calls = 0;
            Func<(int x, int y), bool> passPerCell = t => { calls++; return false; };   // PassDoorTile asked per cell (the members' States, the book)
            // before (44700050): no gate, no cap, PassDoorTile per neighbour in `allowed` and `openToo`
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var p0 = AITravelRules.KnownPathCapped(new C(10, 10), new C(goal.Item1, goal.Item2), map, c => { var t = (c.X, c.Y); return AIDoorPass.WalkTile(true, passPerCell(t), false, true, true, t == goal, false); }, 0f,
                c => AIDoorPass.DoorOpenToo(true, passPerCell((c.X, c.Y)), false), int.MaxValue, out bool cap0, out int cells0);
            double ms0 = sw.Elapsed.TotalMilliseconds;
            // after, no closed passable door there now: WaySearchWanted says no — no search
            var none = new HashSet<(int x, int y)>();
            bool want1 = AIDoorPass.WaySearchWanted(none, t => true, null);
            // after, one closed passable door present (somewhere else): the set, the cap
            var doors = new HashSet<(int x, int y)> { (50, 50) }; map[new C(50, 50)] = false;
            bool want2 = AIDoorPass.WaySearchWanted(doors, t => true, null);
            AITravelRules.KnownPathToward(new C(10, 10), new C(12, 10), map, null, 0f, null, 100, out _, out _);   // warm the search up (its first call is a JIT compile)
            sw.Restart();
            var p2 = AITravelRules.KnownPathToward(new C(10, 10), new C(goal.Item1, goal.Item2), map, c => { var t = (c.X, c.Y); return AIDoorPass.WalkTile(true, doors.Contains(t), false, true, true, t == goal, false); }, 0f,
                c => AIDoorPass.DoorOpenToo(true, doors.Contains((c.X, c.Y)), false), AIDoorPass.WayDoorMaxCells, out bool cap2, out int cells2);
            double ms2 = sw.Elapsed.TotalMilliseconds;
            Bench = $"before: {cells0} cells, {calls} PassDoorTile asks, {ms0:F1} ms; after: no closed door near — no search (0 cells); a closed door near — {cells2} cells (capped {cap2}), 0 PassDoorTile asks, {ms2:F1} ms";
            Check(p0 == null && !cap0 && cells0 > 80000 && calls > cells0 && !want1 && want2 && p2 == null && cap2 && cells2 == AIDoorPass.WayDoorMaxCells,
                "MDF1 review-1 R2 cost of one failing walk — " + Bench);
        }
        // the wiring (the walk is a game class: source)
        string nav = Src("AINavigator.cs");
        Check(nav.Contains("var next = AIDoorPass.NoPathNext(doorNear, _doorsPassable, DoorsCapped, _shortHopTried, shortNear, _knownPathAtStart, _padHop, padExit, doorAhead);")
            && nav.Contains("if (AIDoorPass.WayDoorWanted(next, _doorsPassable, DoorsCapped, _wayDoorTried))")
            && nav.Contains("_wayDoorTried = true;\n            if (WayDoorToward(server, pos, at, out var wd))\n            {\n                _doorsPassable = true; _segGoal = wd; _noPathRetry = true;")
            && nav.Contains("switch (next)") && nav.Contains("_doorStep = null; _wayDoorTried = false;") && nav.Contains("_doorsPassed++; _wayDoorTried = false;"),
            "MDF1 AINavigator.NoPathRetry: after NoPathNext, the way door once per walk leg (reset at a walk's start and, 호스트 문 모든 걸음 검수 1 중2, past each door up to AIDoorPass.MaxDoorsPerWalk) — then the door step as the near own door");
        Check(nav.Contains("TakeDoorsNow(server, pos);\n        var used = new HashSet<(int x, int y)>(); foreach (var d in _doorsUsed) used.Add((d.x, d.y));")
            && nav.Contains("if (!AIDoorPass.WaySearchWanted(now, blocked, used)) {")
            && nav.Contains("Func<int2, bool> allowedDoors = n => AIDoorPass.WalkTile(AITravel.KnownWalkable(n), _doorsNow.Contains(n), _ownDoorsNow.Contains(n), true, true, math.all(n == Target), _objBlockedNow.Contains(n));")
            && nav.Contains("var way = AITravel.KnownPathToward(at, Target, allowedDoors, Tolerance, DoorOpenToo, AIDoorPass.WayDoorMaxCells, out bool capped, out int cells);")
            && nav.Contains("if (!AIDoorPass.WayDoor(ts, t => _doorsNow.Contains(new int2(t.x, t.y)), blocked, used, out var wd)) return false;")
            && nav.Contains("private bool DoorOpenToo(int2 n) => AIDoorPass.DoorOpenToo(true, _doorsNow.Contains(n), _ownDoorsNow.Contains(n));")
            && nav.Contains("win = AIDoorFacts.InWindowLastByTile(server, AIBody.TileOf(pos), AIDoorPass.WayDoorRange);")
            && nav.Contains("foreach (var t in AIDoorPass.DoorsNow(present, p => AIEdge.PassDoorTile(new int2(p.x, p.y))))")
            && nav.Contains("if (_doorsPassable) TakeDoorsNow(server, pos);")
            && nav.Contains("_path = AITravel.KnownPath(from, _segGoal ?? Target, allowed, _segGoal.HasValue ? 0f : Tolerance, _doorsPassable ? (Func<int2, bool>)DoorOpenToo : null);")
            && System.Text.RegularExpressions.Regex.Matches(Between(nav, "private bool WayDoorToward(", "// The next try after"), @"PassDoorTile\(").Count == 0,
            "MDF1 AINavigator (review-1 R2 · R3): the way door search reads the doors present now within WayDoorRange (one set, no PassDoorTile per cell), runs only with a closed one there, is capped at WayDoorMaxCells; the A* with doors passable reads the same set");
        Check(nav.Contains("if (_doorsPassable && _segGoal.HasValue && _doorStep == null && math.distance(pos.xz, (float2)_segGoal.Value) <= AIDoorPass.DoorBeside")
            && nav.Contains("AIDoorPass.StaleSegDoor(_doorsPassable, true, false, math.distance(pos.xz, (float2)_segGoal.Value), AIEdge.DoorAt(server, _segGoal.Value, pos) != null))")
            && nav.Contains("_doorsUsed.Add(gone); _doorsPassable = false; _segGoal = null; _path = null;")
            && nav.IndexOf("AIDoorPass.StaleSegDoor(", StringComparison.Ordinal) < nav.IndexOf("if (_doorsPassable && DoorStep(server, player, pos, now, out move, out NavStatus ds)) return ds;", StringComparison.Ordinal),
            "MDF1 AINavigator (review-1 R3): by the door it walks to, with no door there now: that door marked used, the next try (before the door step)");
        // the walk's own `allowed` is unchanged and is the formula of AIDoorPass.WalkTile (doors = _doorsPassable, knownOk = !_knownOnly || KnownAtStart)
        Check(nav.Contains("Func<int2, bool> allowed = n => (AITravel.KnownWalkable(n) || _doorsPassable && AIEdge.PassDoorTile(n) && !AIEdge.IsWalkDoorTile(n)) && (!_knownOnly || KnownAtStart(n)) && (math.all(n == Target) || (_doorsPassable && AIEdge.PassDoorTile(n)) || !_objBlockedNow.Contains(n));")
            && Src("Core/AIDoorPass.cs").Contains("=> (knownWalkable || doors && passDoor && !ownDoor) && knownOk && (isTarget || doors && passDoor || !objBlocked);"),
            "MDF1 the walk's `allowed` line is as before and WalkTile is its formula");
        Check(Src("AIEdge.Place.cs").Contains("public static bool PassDoorTile(int2 t) => IsWalkDoorTile(t) || TeamDoorTile(t) || ExtraWalkDoor != null && ExtraWalkDoor(t);")
            && Src("AITravel.cs").Contains("tr.Read(p, out var cell);") && Src("AITravel.cs").Contains("bool walk = cell.Walkable && (!objects.Contains(p) || AIEdge.IsWalkDoorTile(p));")   // (mapwhy: the same rule on one read of the tile)
            && nav.Contains("if (!AIEdge.PassDoorTile(t) || math.distance(pos.xz, (float2)t) > 1.6f) continue;"),
            "MDF1 the doors: PassDoorTile = own · team · host book (as the scenes), the stored map still writes own doors only (K6), the door step takes any PassDoorTile door");
    }

    // ------------------------------------------------------------------ MDF2 (M1b, R1-3b)
    // R1-3b g5-gather-door: Gemini (11,-12), the ring 15..25 × -17..-7, a closed host door (15,-12) in the book, the big roots
    // (19..21, -13..-11) inside. A root tile is not walkable (the flood stands beside it: StandReachable / ReachedOrBeside)
    static HashSet<(int x, int y)> GatherDoorFlood(string kind, bool doors, out List<(int x, int y)> roots)
    {
        var walls = new HashSet<(int x, int y)>(); roots = new List<(int x, int y)>();
        for (int x = 15; x <= 25; x++) for (int y = -17; y <= -7; y++) if (x == 15 || x == 25 || y == -17 || y == -7) walls.Add((x, y));
        var door = (15, -12); walls.Remove(door);
        for (int x = 19; x <= 21; x++) for (int y = -13; y <= -11; y++) roots.Add((x, y));
        var rootSet = new HashSet<(int x, int y)>(roots);
        var obj = new HashSet<(int x, int y)> { door };   // the closed door's collider
        var pass = new HashSet<(int x, int y)>(); if (kind != "none") pass.Add(door);
        Func<(int x, int y), bool> view = t => Math.Abs(t.x - 11) <= 16 && Math.Abs(t.y + 12) <= 10;   // the screen around the AI
        Func<(int x, int y), bool> walk = t => !walls.Contains(t) && !rootSet.Contains(t);
        // the shared flood (ReachableInView) is this with no door; DoorReachable's flood passes PassDoorTile doors
        return AIDoorPass.ReachThroughDoors((11, -12), t => view(t) && walk(t) && !obj.Contains(t), t => doors && view(t) && walk(t) && obj.Contains(t) && pass.Contains(t));
    }
    public static void RunRootDoor()
    {
        var shared = GatherDoorFlood("host", false, out var roots);
        var host = GatherDoorFlood("host", true, out _);
        var none = GatherDoorFlood("none", true, out _);
        bool Offered(HashSet<(int x, int y)> reachShared, HashSet<(int x, int y)> reachDoors, (int x, int y) r)
            => AIDoorPass.ReachedOrBeside(reachShared, r.x, r.y) || AIDoorPass.ReachedOrBeside(reachDoors, r.x, r.y);   // Reachable || StandReachable || DoorReachable
        int sharedN = roots.Count(r => AIDoorPass.ReachedOrBeside(shared, r.x, r.y));
        int hostN = roots.Count(r => Offered(shared, host, r)), noneN = roots.Count(r => Offered(shared, none, r));
        Check(sharedN == 0 && !shared.Contains((16, -12)), $"MDF2 R1-3b: the shared in-view flood stops at the closed door (15,-12) — no root of the ring offered ({sharedN}/9, as the live run)");
        Check(hostN == 8 && host.Contains((15, -12)) && host.Contains((18, -12)), $"MDF2 a root behind a closed door the walk may pass (host book) is offered ({hostN}/9: all but the middle one, which no free tile touches)");
        Check(noneN == 0 && !none.Contains((15, -12)), $"MDF2 a root behind a closed door the walk may not pass is not offered ({noneN}/9)");
        // the flood's limits: the same 3000 dequeues as ReachableInView; an open tile out of view is not entered
        var big = AIDoorPass.ReachThroughDoors((0, 0), t => true, t => false, 3000);
        Check(big.Count > 3000 && big.Count < 3000 * 4 + 2 && !AIDoorPass.ReachThroughDoors((0, 0), t => t.x >= 0 && t.x <= 2 && t.y == 0, t => false).Contains((3, 0)),
            $"MDF2 ReachThroughDoors: at most 3000 dequeues ({big.Count} tiles), only tiles its rule enters");
        Check(AIDoorPass.ReachedOrBeside(new HashSet<(int x, int y)> { (1, 0) }, 0, 0) && AIDoorPass.ReachedOrBeside(new HashSet<(int x, int y)> { (0, 0) }, 0, 0)
            && !AIDoorPass.ReachedOrBeside(new HashSet<(int x, int y)> { (1, 1) }, 0, 0) && !AIDoorPass.ReachedOrBeside(null, 0, 0), "MDF2 ReachedOrBeside: the tile or a 4-neighbour (StandReachable's form), not a diagonal");
        // the wiring: the root choices ask DoorReachable after the shared reach; the shared flood (and its walk lengths) is as before
        string g = Src("AIBrain.Candidates.Gather.cs"), c = Src("AIBrain.Candidates.cs"), lp = Src("AIBrain.Loop.cs");
        Check(g.Contains("if (k == curKey || !(Reachable(r.t) || StandReachable(r.t) || DoorReachable(r.t))) continue;") && System.Text.RegularExpressions.Regex.Matches(g + c, @"DoorReachable\(").Count == 2,
            "MDF2 Roots: a root is offered when the shared reach or DoorReachable reaches it — DoorReachable is asked only there");
        Check(c.Contains("bool DoorReachable(int2 t) { if (doorReach == null) doorReach = ReachableInViewDoors(tr, o, me, objB); return AIDoorPass.ReachedOrBeside(doorReach, t.x, t.y); }")
            && c.Contains("reach = ReachableInView(tr, o, me, objBlocked);\n            doorReach = null;"),
            "MDF2 DoorReachable: made once per build on its first ask (dropped where the shared reach is made), from the same tile, view and objects");
        Check(lp.Contains("if (seen.Contains(n) || !AIVision.CanSee(o.pos, n) || !tr.Walkable(n) || objBlocked.Contains(n)) continue;")
            && lp.Contains("t => { var n = new int2(t.x, t.y); return AIVision.CanSee(o.pos, n) && tr.Walkable(n) && !objBlocked.Contains(n); },")
            && lp.Contains("t => { var n = new int2(t.x, t.y); return AIVision.CanSee(o.pos, n) && tr.Walkable(n) && objBlocked.Contains(n) && AIEdge.PassDoorTile(n); });")
            && !Between(lp, "private static HashSet<(int x, int y)> ReachableInViewDoors", "private static string BuildInput").Contains("_reachDist"),
            "MDF2 the shared flood ReachableInView is unchanged; the door flood is its rule plus PassDoorTile doors and writes no walk lengths");
    }
    // ------------------------------------------------------------------ MDF3 (G15)
    // G15 k3w-hand: Claude at (-82,31) inside Gemini's room (inside -87..-77 × 26..36) behind a double dirt ring (inner at
    // x -88 / -76, y 25 / 37; outer one further out) — natural-looking dirt, no wall item anyone made (MoveScriptOthersWall: no).
    // Around it open ground seen, past that never observed (new ground). The verdict's hit rule as JudgeDigs: a wall the pick
    // breaks is 1, the plan filter (moveOthers on) makes another member's perimeter cell 0
    static readonly (int x0, int y0, int x1, int y1) Room = (-87, 26, -77, 36);
    static bool InRoom(int x, int y) => x >= Room.x0 && x <= Room.x1 && y >= Room.y0 && y <= Room.y1;
    static int Ring(int x, int y) { int dx = Math.Max(Room.x0 - x, x - Room.x1), dy = Math.Max(Room.y0 - y, y - Room.y1); int d = Math.Max(dx, dy); return InRoom(x, y) ? 0 : d; }
    static AIExploreJudge.Look G15Look(AITravelRules.Cell at)
        => AIExploreJudge.LookFrom(at, c => { int r = Ring(c.X, c.Y); return r == 0 ? 1 : r <= 2 ? 0 : r <= 12 ? 1 : -1; }, 24);
    static BasePlanMap GeminiPlan(string who = "gemini", bool placedRing = false)
    {
        var ins = new List<(int x, int y)>(); var walls = new List<(int x, int y)>();
        for (int x = Room.x0; x <= Room.x1; x++) for (int y = Room.y0; y <= Room.y1; y++) ins.Add((x, y));
        if (placedRing) for (int x = Room.x0 - 1; x <= Room.x1 + 1; x++) { walls.Add((x, Room.y0 - 1)); walls.Add((x, Room.y1 + 1)); }
        return BasePlanMap.From(ins, null, walls, null, who);
    }
    static Func<AITravelRules.Cell, int> G15Hits(List<BasePlanMap> plans, string me, Func<bool> planFilter)
        => c => planFilter() && MoveStepRules.OthersPlanWall(plans, me, c.X, c.Y) ? 0 : 1;
    // ------------------------------------------------------------------ MTO (이동 갇힘 파나감, 2026-11-16)
    // 사용자 결정 "기지에서 나갈 길이 벽뿐인 경우 … 그냥 파고 나가야지": in Gemini's room with no way out on foot (JudgeOthersNoWay) the
    // verdict offers the digs of the look without the perimeter filter (MoveStepRules.JudgeDigsOffered → AIExploreJudge.Pick, as JudgeDigs),
    // and puts no way-out mark; a door out / new ground on foot: the filtered digs as before (none); the watch's way out keeps its ends
    // only while trapped (MoveStepRules.DigOutKeep), else leaves them out and marks as before (GroupTally)
    public static void RunTrapped()
    {
        var plans = new List<BasePlanMap> { GeminiPlan() };
        var at = new AITravelRules.Cell(-82, 31);
        // JudgeDigs' form: the filtered look (built: a wall someone else made — MoveScriptOthersWall, 0 while moveOthers; then the
        // perimeter filter), the trapped look with both let go (이동 갇힘 파나감 2), the trapped verdict, the digs offered, Pick
        (int with, int without, bool trapped, List<AIExploreJudge.Dig> picked) Judge(AIExploreJudge.Look lk, List<BasePlanMap> ps, List<(int x, int y)> doors, Func<int, int, bool> built = null)
        {
            bool fl = true, mo = true;
            Func<AITravelRules.Cell, int> hits = c => mo && built != null && built(c.X, c.Y) ? 0 : fl && MoveStepRules.OthersPlanWall(ps, "claude", c.X, c.Y) ? 0 : 1;
            var w1 = lk.Digs(hits, MoveStepRules.JudgeKeyOthers(1, ps, "claude", true));
            bool trapped = false; var digs = w1; int w0n = 0;
            if (w1.Count == 0 && !lk.Walk.New && MoveStepRules.AtOthersPlan(ps, "claude", at.X, at.Y))
            {
                fl = false; mo = false;
                var w0 = lk.Digs(hits, MoveStepRules.JudgeKeyTrapped(1)); w0n = w0.Count;
                bool doorOut = w0n > 0 && MoveStepRules.DoorOutOfOthersPlan(ps, "claude", doors, c => lk.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => lk.State(new AITravelRules.Cell(c.x, c.y)) == 1);
                trapped = MoveStepRules.JudgeOthersNoWay(w1.Count, w0n, true, lk.Walk.New, doorOut) && MoveStepRules.WalkStaysIn(ps, "claude", lk);
                if (trapped) digs = MoveStepRules.JudgeDigsOffered(digs, w0, trapped);
            }
            return (w1.Count, w0n, trapped, AIExploreJudge.Pick(digs, false, lk.Walk.New));
        }
        Func<AITravelRules.Cell, int> doorState = c => (c.X, c.Y) == (-82, 25) ? 0 : (c.X, c.Y) == (-82, 24) ? 1 : Ring(c.X, c.Y) == 0 ? 1 : Ring(c.X, c.Y) <= 2 ? 0 : Ring(c.X, c.Y) <= 12 ? 1 : -1;
        // 1 trapped: the double dirt ring, no door — digs offered (the fewest walls first: through both rings), no mark
        var tr = Judge(G15Look(at), plans, new List<(int x, int y)>());
        Check(tr.trapped && tr.with == 0 && tr.without > 0 && tr.picked.Count > 0 && tr.picked[0].Walls == 2 && tr.picked.All(d => d.New),
            $"MTO trapped in Gemini's room (no way out on foot): the digs without the perimeter filter are offered ({tr.picked.Count} of {tr.without}, the first breaks {(tr.picked.Count > 0 ? tr.picked[0].Walls : -1)} walls)");
        Check(MoveStepRules.JudgeDigsOffered(new List<int>(), new List<int> { 1, 2 }, true).Count == 2 && MoveStepRules.JudgeDigsOffered(new List<int>(), new List<int> { 1, 2 }, false).Count == 0
            && MoveStepRules.JudgeDigsOffered(new List<int> { 3 }, null, true).Count == 1,
            "MTO JudgeDigsOffered: trapped — the look without the filter; not trapped — the filtered one");
        // 2 a team door out on the perimeter (the outer ring open in front of it): not trapped — the filtered digs (none), as before
        var dps = new List<BasePlanMap> { BasePlanMap.From(GeminiPlan().Inside, null, null, (-82, 25), "gemini") };
        var dr = Judge(AIExploreJudge.LookFrom(at, doorState, 24), dps, new List<(int x, int y)> { (-82, 25) });
        var dn = Judge(AIExploreJudge.LookFrom(at, doorState, 24), dps, new List<(int x, int y)>());
        Check(!dr.trapped && dr.with == 0 && dr.without > 0 && dr.picked.Count == 0 && dn.trapped && dn.picked.Count > 0,
            $"MTO a door the walk may pass out of that base: not trapped, nothing offered past the perimeter (as before; {dr.picked.Count}); the same base without that door: trapped, {dn.picked.Count} offered");
        // 3 new ground on foot inside the room: not trapped — the walk explores, the filtered digs (none)
        var nlook = AIExploreJudge.LookFrom(at, c => c.X >= -78 && c.X <= -77 && c.Y >= 34 && c.Y <= 36 ? -1 : Ring(c.X, c.Y) == 0 ? 1 : Ring(c.X, c.Y) <= 2 ? 0 : Ring(c.X, c.Y) <= 12 ? 1 : -1, 24);
        var nr = Judge(nlook, plans, new List<(int x, int y)>());
        Check(nlook.Walk.New && !nr.trapped && nr.with == 0 && nr.picked.Count == 0,
            $"MTO new ground on foot in the room: not trapped, nothing past the perimeter offered ({nr.picked.Count})");
        // 5 (이동 갇힘 파나감 2) a base walled with built walls only (both rings someone else's wood walls, Gemini's plan, no door):
        // the look without the perimeter filter alone has none (G15's form gave no dig and no mark: stuck); both let go — trapped, offered
        {
            Func<int, int, bool> wood = (x, y) => { int r = Ring(x, y); return r >= 1 && r <= 2; };
            var bl = G15Look(at);
            bool fl = false, mo = true;
            int planOnly = bl.Digs(c => mo && wood(c.X, c.Y) ? 0 : fl && MoveStepRules.OthersPlanWall(plans, "claude", c.X, c.Y) ? 0 : 1, MoveStepRules.JudgeKeyOthers(1, plans, "claude", false)).Count;
            var bw = Judge(G15Look(at), plans, new List<(int x, int y)>(), wood);
            Check(planOnly == 0 && bw.trapped && bw.with == 0 && bw.without > 0 && bw.picked.Count > 0 && bw.picked[0].Walls == 2,
                $"MTO 2 trapped behind built walls only: the perimeter-only look has {planOnly} digs; both filters let go — trapped, {bw.picked.Count} offered through {(bw.picked.Count > 0 ? bw.picked[0].Walls : -1)} walls");
            // not trapped (a door out on the perimeter): the built-wall filter and the perimeter filter stay — nothing past them
            var bd = Judge(AIExploreJudge.LookFrom(at, doorState, 24), dps, new List<(int x, int y)> { (-82, 25) }, wood);
            Check(!bd.trapped && bd.with == 0 && bd.picked.Count == 0, $"MTO 2 built walls with a door out: not trapped, the filters as before ({bd.picked.Count} offered)");
            Check(MoveStepRules.JudgeKeyTrapped(1) != MoveStepRules.JudgeKeyOthers(1, plans, "claude", false) && MoveStepRules.JudgeKeyTrapped(1) != MoveStepRules.JudgeKeyOthers(1, plans, "claude", true) && MoveStepRules.JudgeKeyTrapped(1) != 1,
                "MTO 2 JudgeKeyTrapped: the trapped look keeps its own result (Look.Digs keeps one per key)");
        }
        // 6 (검수 1 중1) a way out on foot that is no door: a gap in Gemini's perimeter ((-82,25) and (-82,24) open), past it seen ground
        // closed far off by natural rock (ring 9 on), and a pocket of seen ground behind someone else's wood walls out there — the only
        // dig any look finds. Before: no dig filtered, one without the filters, no door, no new ground — trapped. Now: the walk reaches
        // ground outside that base (WalkStaysIn) — not trapped, nothing past the filters. The same ground open to the window's edge:
        // the walk leaves the window — not trapped either
        {
            Func<int, int, bool> pocketIn = (x, y) => x >= -72 && x <= -69 && y >= 28 && y <= 34;
            Func<int, int, bool> pocketWall = (x, y) => !pocketIn(x, y) && x >= -73 && x <= -68 && y >= 27 && y <= 35;
            Func<AITravelRules.Cell, int> Gap(bool far) => c =>
            {
                if (pocketIn(c.X, c.Y)) return 1;
                if (pocketWall(c.X, c.Y)) return 0;
                if ((c.X, c.Y) == (-82, 25) || (c.X, c.Y) == (-82, 24)) return 1;
                int r = Ring(c.X, c.Y); return r == 0 ? 1 : r <= 2 ? 0 : r <= 8 || far ? 1 : 0;
            };
            var gl = AIExploreJudge.LookFrom(at, Gap(false), 24);
            var gr = Judge(gl, plans, new List<(int x, int y)>(), pocketWall);
            bool before = MoveStepRules.JudgeOthersNoWay(gr.with, gr.without, true, gl.Walk.New, false);
            Check(before && gl.WalkComplete && !gl.Walk.New && gl.WalkSteps(new AITravelRules.Cell(-82, 20)) >= 0 && !MoveStepRules.WalkStaysIn(plans, "claude", gl) && !gr.trapped && gr.picked.Count == 0,
                $"MTO 검수 1 중1: a gap in the perimeter with seen ground past it — the old five conditions said trapped ({gr.with} / {gr.without} digs); the walk reaches ground out of the base: not trapped, {gr.picked.Count} offered");
            var fl2 = AIExploreJudge.LookFrom(at, Gap(true), 24);
            var fr = Judge(fl2, plans, new List<(int x, int y)>(), pocketWall);
            Check(!fl2.WalkComplete && !fl2.Walk.New && !MoveStepRules.WalkStaysIn(plans, "claude", fl2) && !fr.trapped && fr.picked.Count == 0,
                $"MTO 검수 1 중1: the walk out of the gap leaves the judged window — not trapped ({fr.picked.Count} offered)");
            var cl = G15Look(at);
            Check(cl.WalkComplete && MoveStepRules.WalkStaysIn(plans, "claude", cl) && !MoveStepRules.WalkStaysIn(null, "claude", cl) && !MoveStepRules.WalkStaysIn(plans, "gemini", cl),
                "MTO 검수 1 중1 WalkStaysIn: the closed room — every reached cell in or next to Gemini's base, the walk inside the window; no plans, or the AI's own base: no");
            // a base wider than the window, all open: every reached cell is in it, but the walk leaves the window — not trapped
            var big = new List<(int x, int y)>(); for (int x = -140; x <= -20; x++) for (int y = -30; y <= 90; y++) big.Add((x, y));
            var bigPlans = new List<BasePlanMap> { BasePlanMap.From(big, null, null, null, "gemini") };
            var bigLook = AIExploreJudge.LookFrom(at, c => 1, 24);
            Check(!bigLook.WalkComplete && bigLook.ReachedAll(c => bigPlans[0].Near(c.X, c.Y)) && !MoveStepRules.WalkStaysIn(bigPlans, "claude", bigLook),
                "MTO 검수 1 중1 WalkStaysIn: a walk that leaves the judged window is no proof of being shut in, even inside a base wider than the window");
        }
        // 4 the watch's way out: trapped keeps the end (no group mark); not trapped — left out and marked as before
        Check(MoveStepRules.DigOutKeep(MoveStepRules.NoWayDigOut, true) && !MoveStepRules.DigOutKeep(MoveStepRules.NoWayDigOut, false)
            && !MoveStepRules.DigOutKeep(null, true) && !MoveStepRules.DigOutKeep("dig:1,2", true),
            "MTO DigOutKeep: only the watch's way-out group, only while trapped");
        {
            // MoveCommonDigWay's form for one end past walls someone else made with no closed way: kept (trapped) or left out and noted
            Dictionary<string, string> Watch(bool trapped)
            {
                var tally = new GroupTally(); var noWay = new Dictionary<string, string>();
                if (!MoveStepRules.DigOutKeep(MoveStepRules.NoWayDigOut, trapped) && tally.Note(MoveStepRules.NoWayOthersWall, false)) noWay[MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall;
                return noWay;
            }
            var notTrapped = Watch(false); var trappedW = Watch(true);
            Check(notTrapped.TryGetValue("digout", out var wm) && wm == "othersWall" && trappedW.Count == 0,
                "MTO the watch's way out: not trapped — the end left out, NoWay[digout] = othersWall as before; trapped — kept, no mark (the gather side no longer reads the mark since G-1 고침 3)");
        }
        // the wiring (a game class: source)
        string ex = Src("AIBrain.Candidates.Explore.cs"), ms = Src("AIBrain.MoveScript.cs"), br = Src("AIBrain.cs");
        string jd = Between(ex, "private void JudgeDigs(bool wayOut)", "public IEnumerable<int> ExploreSteps()");
        int ti = jd.IndexOf("trapped = without > 0 && (BasePlanMap.Trapped(baseOut, false) || AIBrain.MoveBaseStopHeld(server, player, baseOut));", StringComparison.Ordinal),   // 이동기지벽: the gather side's definition (MBW)
            oi = jd.IndexOf("if (trapped)\n                {\n                    digs = MoveStepRules.JudgeDigsOffered(digs, withoutDigs, trapped);", StringComparison.Ordinal),
            si = jd.IndexOf("AIBrain.MoveCommonJudgeTrapped(trapped, judged: true);", StringComparison.Ordinal),
            pi = jd.IndexOf("var picked = AIExploreJudge.Pick(digs, wayOut, look.Walk.New, d =>", StringComparison.Ordinal);
        Check(jd.Length > 0 && ti > 0 && oi > ti && si > oi && pi > si && jd.Contains("planFilter = false; moveOthers = false;") && jd.Contains("var withoutDigs = look.Digs(hits, MoveStepRules.JudgeKeyTrapped(digKey)); int without = withoutDigs.Count;")
            && jd.Contains("if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;")
            && jd.Contains("no way out on foot — dig ways past the base perimeter offered (trapped")
            && !ex.Contains("MoveCommonJudgeNoWay(") && !ms.Contains("MoveCommonJudgeNoWay("),
            "MTO JudgeDigs: trapped is judged before Pick, its digs go through Pick (failure memory, the fewest fact), the build is told; no way-out mark any more");
        int ri = ex.IndexOf("AIBrain.MoveCommonJudgeTrapped(false);", StringComparison.Ordinal), di = ex.IndexOf("if (AIExploreJudge.DigsOffered(Goal.kind == GoalKind.Explore, digOutWhy != null))", StringComparison.Ordinal),
            wi = ex.IndexOf("foreach (var step in DigOutSteps(digOutWhy ?? blindWhy", StringComparison.Ordinal);
        Check(ri > 0 && di > ri && wi > di && ms.Contains("internal static void MoveCommonJudgeTrapped(bool trapped, bool judged = false) { if (_building != null) _building.Trapped = trapped;")
            && br.Contains("public bool Trapped;"),
            "MTO the build's trapped: reset before the verdict, the verdict before the watch's way out (DigOutSteps) in the same build");
        string dw = Between(ms, "internal static TunnelPlan MoveCommonDigWay(", "internal static bool MoveCommonLater(");
        Check(dw.Contains("var ctx = _building;\n        if (MoveStepRules.DigOutKeep(group, ctx != null && ctx.Trapped)) return plan;")
            && dw.IndexOf("if (MoveStepRules.DigOutKeep(", StringComparison.Ordinal) < dw.IndexOf("MoveCommonGroupNote(", StringComparison.Ordinal),
            "MTO MoveCommonDigWay: trapped — the watch's end handed back as planned before any mark; else as before");
        // 이동 갇힘 파나감 2: the trapped digs (the verdict's and the watch's) walk with no wall closed; any other walk as before
        string cw = Between(ms, "private static Func<int2, ObjectID, bool> MoveScriptCloseWall(", "internal static TunnelPlan MoveCommonDigWay(");
        Check(cw.Contains("if (!MoveRulesWalk) return null;\n        if (sk != null && _mcTrapped.Open(AIAgent.Cur?.Id, sk.Key, Time.realtimeSinceStartup)) return null;")
            && ms.Contains("internal static void MoveCommonTrappedMark(AICandidate c) { if (c != null && _building != null && _building.Trapped) _mcTrapped.Mark(AIAgent.Cur?.Id, c.key, Time.realtimeSinceStartup); }")
            && ms.Contains("if (judged) _mcTrapped.Judged(AIAgent.Cur?.Id, Time.realtimeSinceStartup); }")
            && System.Text.RegularExpressions.Regex.Matches(ex, @"AIBrain\.MoveCommonTrappedMark\(lDigExplore\[lDigExplore\.Count - 1\]\);").Count == 2
            && jd.IndexOf("AIBrain.MoveCommonTrappedMark(", StringComparison.Ordinal) > pi && System.Text.RegularExpressions.Regex.Matches(ms, @"_mcTrapped\.(Open|Mark|Judged)\(").Count == 3,
            "MTO 2 the walk wiring: the digs of a trapped build are noted by key (the verdict's, the watch's), a judging build starts afresh, MoveScriptCloseWall gives a noted walk no closer; any other walk as before");
        {
            var td = new TrappedDigs();
            td.Judged("claude", 0f); td.Mark("claude", "dig:1,2", 1f);
            bool open = td.Open("claude", "dig:1,2", 5f), other = td.Open("claude", "dig:3,4", 5f), gem = td.Open("gemini", "dig:1,2", 5f), late = td.Open("claude", "dig:1,2", 1f + TrappedDigs.Seconds + 0.1f);
            td.Judged("claude", 6f); bool after = td.Open("claude", "dig:1,2", 7f);
            Check(open && !other && !gem && !late && !after && !new TrappedDigs().Open("claude", "dig:1,2", 0f) && !td.Open("claude", null, 7f),
                "MTO 2 TrappedDigs: a noted key opens its walk (this character, within Seconds); another key, another character, later, after a new judging build, never noted: closed as before");
        }
    }

    public static void RunOthersPlan()
    {
        var plans = new List<BasePlanMap> { GeminiPlan() };
        Check(MoveStepRules.OthersPlanWall(plans, "claude", -82, 25) && !MoveStepRules.OthersPlanWall(plans, "claude", -82, 24) && MoveStepRules.OthersPlanWall(plans, "claude", -88, 31)
            && !MoveStepRules.OthersPlanWall(plans, "claude", -82, 31) && !MoveStepRules.OthersPlanWall(plans, "claude", -88, 25) && !MoveStepRules.OthersPlanWall(plans, "claude", -60, 31),
            "MDF3 OthersPlanWall: the ring next to Gemini's inside ((-82,25), (-88,31)) is its perimeter; the outer ring (-82,24), the corner (-88,25), the inside and a far cell are not");
        Check(MoveStepRules.OthersPlanWall(new List<BasePlanMap> { GeminiPlan("gemini", true) }, "claude", -88, 25)
            && !MoveStepRules.OthersPlanWall(plans, "gemini", -82, 25) && !MoveStepRules.OthersPlanWall(new List<BasePlanMap> { GeminiPlan("gemini(저장)") }, "gemini", -82, 25)
            && MoveStepRules.OthersPlanWall(new List<BasePlanMap> { GeminiPlan("gemini(저장)") }, "claude", -82, 25)
            && !MoveStepRules.OthersPlanWall(null, "claude", -82, 25) && !MoveStepRules.OthersPlanWall(new List<BasePlanMap> { BasePlanMap.From(null, null, null, null, "x") }, "claude", -82, 25),
            "MDF3 OthersPlanWall: a placed wall of the plan (its Edge) wherever it is; not the AI's own plan (live or saved '(저장)': the own-edge rule's); no plans, an empty plan: none");
        // the verdict from inside Gemini's room (G15: Claude at (-82,31))
        var at = new AITravelRules.Cell(-82, 31);
        bool filter = false;
        var offLook = G15Look(at); var off = offLook.Digs(G15Hits(plans, "claude", () => filter), 1);
        Check(off.Count > 0 && off[0].Walls == 2 && off[0].New, $"MDF3 moveOthers off: the verdict digs out through the double ring as G15 did ({off.Count} digs, the first breaks {(off.Count > 0 ? off[0].Walls : -1)} walls)");
        filter = true;
        var onLook = G15Look(at); var on = onLook.Digs(G15Hits(plans, "claude", () => filter), MoveStepRules.JudgeKeyOthers(1, plans, "claude", true));
        Check(on.Count == 0, $"MDF3 moveOthers on: no dig crosses Gemini's perimeter ({on.Count} digs)");
        // the no-way verdict (이동 갇힘 파나감: trapped — dug out, MTO; was the way-out mark): one more look without the filter, and the AI at that base
        filter = false;
        int without = onLook.Digs(G15Hits(plans, "claude", () => filter), MoveStepRules.JudgeKeyOthers(1, plans, "claude", false)).Count;
        bool atOthers = MoveStepRules.AtOthersPlan(plans, "claude", at.X, at.Y);
        bool doorOut0 = MoveStepRules.DoorOutOfOthersPlan(plans, "claude", new List<(int x, int y)>(), c => onLook.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => onLook.State(new AITravelRules.Cell(c.x, c.y)) == 1);
        Check(without == off.Count && atOthers && !onLook.Walk.New && !doorOut0 && MoveStepRules.JudgeOthersNoWay(on.Count, without, atOthers, onLook.Walk.New, doorOut0),
            $"MDF3 the way out only through another member's perimeter: the look without the filter has {without} digs, the AI is at Gemini's base, no new ground on foot, no passable door — no way out on foot (trapped: MTO digs out)");
        // review-1 R1 (a): Gemini's plan has its door (-82,25) in the inner ring — for Claude a team door (PassDoorTile), the outer ring open
        // in front of it. The stored map holds the closed team door blocked (K6), so the look walks not through it and the digs still break
        // the perimeter — but the door is the way out on foot: no mark
        {
            // far: what lies past the door (-82,24) — "open" (the outer ring opened in front of it, open ground beyond), "dirt" (a door
            // onto natural dirt: the outer ring cell stays a wall), "base" (a second member's closed base right behind it, review-2 N1)
            (AIExploreJudge.Look look, List<BasePlanMap> plans, int with, int without) DoorScene(string far)
            {
                var ps = new List<BasePlanMap> { BasePlanMap.From(GeminiPlan().Inside, null, null, (-82, 25), "gemini") };
                var baseB = new HashSet<(int x, int y)> { (-82, 24), (-82, 23), (-82, 22) };
                if (far == "base") ps.Add(BasePlanMap.From(baseB, null, null, null, "gpt"));
                Func<AITravelRules.Cell, int> st = c =>
                {
                    var t = (c.X, c.Y);
                    if (t == (-82, 25)) return 0;                                   // the closed team door (blocked in the stored map, K6)
                    if (far == "open" && t == (-82, 24)) return 1;
                    if (far == "base") { if (baseB.Contains(t)) return 1; if (t.Item1 >= -83 && t.Item1 <= -81 && t.Item2 >= 21 && t.Item2 <= 24) return 0; }
                    int r = Ring(c.X, c.Y); return r == 0 ? 1 : r <= 2 ? 0 : r <= 12 ? 1 : -1;
                };
                var lk = AIExploreJudge.LookFrom(at, st, 24);
                bool fl = true;
                int w1 = lk.Digs(G15Hits(ps, "claude", () => fl), MoveStepRules.JudgeKeyOthers(1, ps, "claude", true)).Count;
                fl = false;
                int w0 = lk.Digs(G15Hits(ps, "claude", () => fl), MoveStepRules.JudgeKeyOthers(1, ps, "claude", false)).Count;
                return (lk, ps, w1, w0);
            }
            bool DoorOut((AIExploreJudge.Look look, List<BasePlanMap> plans, int with, int without) sc, List<(int x, int y)> doors)
                => MoveStepRules.DoorOutOfOthersPlan(sc.plans, "claude", doors, c => sc.look.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => sc.look.State(new AITravelRules.Cell(c.x, c.y)) == 1);
            var door = new List<(int x, int y)> { (-82, 25) };
            var so = DoorScene("open");
            bool doorOut = DoorOut(so, door), noDoor = DoorOut(so, new List<(int x, int y)>());
            Check(so.with == 0 && so.without > 0 && !so.look.Walk.New && doorOut && !MoveStepRules.JudgeOthersNoWay(so.with, so.without, true, so.look.Walk.New, doorOut)
                && !noDoor && MoveStepRules.JudgeOthersNoWay(so.with, so.without, true, so.look.Walk.New, noDoor),
                $"MDF3 review-1 R1: Gemini's base with a team door on its edge leading out on foot — not trapped (digs {so.with} / {so.without} without the filter); the same base whose door Claude may not pass: the mark");
            var sd = DoorScene("dirt");
            Check(sd.with == 0 && sd.without > 0 && !DoorOut(sd, door) && MoveStepRules.JudgeOthersNoWay(sd.with, sd.without, true, sd.look.Walk.New, DoorOut(sd, door)),
                $"MDF3 review-2 N1: a team door onto natural dirt is no way out — still no way out on foot (digs {sd.with} / {sd.without})");
            var sb = DoorScene("base");
            Check(sb.with == 0 && sb.without > 0 && !DoorOut(sb, door) && MoveStepRules.JudgeOthersNoWay(sb.with, sb.without, true, sb.look.Walk.New, DoorOut(sb, door)),
                $"MDF3 review-2 N1: a team door into a second member's closed base is no way out — still no way out on foot (digs {sb.with} / {sb.without})");
            // a passable door away from that base's perimeter, one whose sides are both reached or neither, is no way out of it
            Check(!MoveStepRules.DoorOutOfOthersPlan(so.plans, "claude", new List<(int x, int y)> { (-60, 31) }, c => c.y >= 25, c => true)
                && !MoveStepRules.DoorOutOfOthersPlan(so.plans, "claude", door, c => true, c => true)
                && !MoveStepRules.DoorOutOfOthersPlan(so.plans, "claude", door, c => false, c => true)
                && MoveStepRules.DoorOutOfOthersPlan(so.plans, "claude", door, c => c.y >= 26, c => true),
                "MDF3 review-1 R1 / review-2 N1: DoorOutOfOthersPlan — only a door on that perimeter, one side reached and the far side not");
        }
        // review-1 R1 (b): new ground on foot inside the room (cells never observed at its east end): the walk explores — no mark
        {
            var nlook = AIExploreJudge.LookFrom(at, c => c.X >= -78 && c.X <= -77 && c.Y >= 34 && c.Y <= 36 ? -1 : Ring(c.X, c.Y) == 0 ? 1 : Ring(c.X, c.Y) <= 2 ? 0 : Ring(c.X, c.Y) <= 12 ? 1 : -1, 24);
            bool f3 = true;
            int nWith = nlook.Digs(G15Hits(plans, "claude", () => f3), MoveStepRules.JudgeKeyOthers(1, plans, "claude", true)).Count;
            Check(nlook.Walk.New && nWith == 0 && !MoveStepRules.JudgeOthersNoWay(nWith, 1, true, nlook.Walk.New, false),
                "MDF3 review-1 R1: new ground on foot inside Gemini's room (Look.Walk.New) — not trapped");
        }
        // the mark as the watch's dig-out one: the build's group (GroupTally) says all others, NoWay["digout"] = othersWall, the gather side reads it
        var tally = new GroupTally(); var noWay = new Dictionary<string, string>();
        if (tally.Note(MoveStepRules.NoWayOthersWall, false)) noWay[MoveStepRules.NoWayDigOut] = MoveStepRules.NoWayOthersWall;
        var read = GatherNoWay.Of(noWay, null, k => false);
        Check(noWay.TryGetValue("digout", out var mark) && mark == "othersWall" && read.OthersOres.Count == 0 && read.LaterOres == 0, "MDF3 the watch's way-out mark (not trapped; the verdict sets none since 이동 갇힘 파나감): NoWay[\"digout\"] = othersWall (MoveCommonGroupNote's group); the gather side no longer reads it (G-1 고침 3, 2026-11-16: no request upward — trapped in a base the member digs out)");
        // not marked: the AI's own base (the filter does not apply), outside the base with no dig, the cache key off = as before
        filter = true;
        var own = G15Look(at).Digs(G15Hits(plans, "gemini", () => filter), MoveStepRules.JudgeKeyOthers(1, plans, "gemini", true));
        Check(own.Count > 0 && !MoveStepRules.AtOthersPlan(plans, "gemini", at.X, at.Y), "MDF3 Gemini in its own room: the filter leaves its own plan to the own-edge rule (digs as before), no mark");
        Check(!MoveStepRules.AtOthersPlan(plans, "claude", -60, 31) && !MoveStepRules.JudgeOthersNoWay(0, 3, false, false, false) && !MoveStepRules.JudgeOthersNoWay(1, 3, true, false, false) && !MoveStepRules.JudgeOthersNoWay(0, 0, true, false, false) && MoveStepRules.JudgeOthersNoWay(0, 3, true, false, false) && !MoveStepRules.JudgeOthersNoWay(0, 3, true, true, false) && !MoveStepRules.JudgeOthersNoWay(0, 3, true, false, true),
            "MDF3 JudgeOthersNoWay: only with no dig, a dig without the filter, the AI at that base, no new ground on foot and no passable door out (review-1 R1)");
        Check(MoveStepRules.JudgeKeyOthers(7, plans, "claude", true) != MoveStepRules.JudgeKeyOthers(7, plans, "claude", false)
            && MoveStepRules.JudgeKeyOthers(7, plans, "claude", true) != MoveStepRules.JudgeKeyOthers(7, new List<BasePlanMap> { GeminiPlan() }, "claude", true)
            && MoveStepRules.JudgeKeyOthers(7, plans, "claude", true) == MoveStepRules.JudgeKeyOthers(7, plans, "claude", true),
            "MDF3 JudgeKeyOthers: the filtered look, the unfiltered one and a new plan snapshot are kept apart (Look.Digs keeps one result per key)");
        // the wiring (a game class: source)
        string ex = Src("AIBrain.Candidates.Explore.cs"), ms = Src("AIBrain.MoveScript.cs");
        // 이동기지벽 (2026-11-17): the filter is the gather side's band of every plan (own too) and trapped its way-out read (core-tests MBW)
        Check(ex.Contains("bool moveOthers = AIBrain.MoveRulesWalk;")
            && ex.Contains("if (AIBrain.WalkBandOn) { try { basePlans = AIEdge.BasePlans(); if (basePlans.Count > 0) bandWall = AIBrain.MoveWallReader(server); }")
            && ex.Contains("if (moveOthers && AIBrain.MoveScriptOthersWall(server, player, t, w.tileset)) return 0;   // 이동탐험 커밋 5 사용자 결정 3: the move rules break no wall someone else made\n                if (planFilter && !DigFillRules.On && BasePlanMap.InAnyBaseWall(basePlans, t.x, t.y, bandWall)) return 0;")
            && ex.Contains("int digKey = dmg * 4096 + rootDmg;\n            var digs = look.Digs(hits, planFilter ? MoveStepRules.JudgeKeyOthers(digKey, basePlans, \"\", true) : digKey);")
            && ex.Contains("if (planFilter && digs.Count == 0 && BasePlanMap.InAnyReach(basePlans, me.x, me.y))")
            && ex.Contains("foreach (var dt in AIDoorFacts.InWindowLastByTile(server, me, AIExploreJudge.Radius).Keys) if (AIEdge.PassDoorTile(dt)) doorsNear.Add((dt.x, dt.y));")
            && ex.Contains("baseOut = BasePlanMap.WayOut(basePlans, me.x, me.y, look.Walk.New, c => look.WalkSteps(new AITravelRules.Cell(c.x, c.y)) >= 0, c => look.State(new AITravelRules.Cell(c.x, c.y)) == 1, doorsNear, bandWall);")
            && ex.Contains("trapped = without > 0 && (BasePlanMap.Trapped(baseOut, false) || AIBrain.MoveBaseStopHeld(server, player, baseOut));") && !ex.Contains("OthersPlanWall(") && !ex.Contains("AtOthersPlan("),
            "MDF3 JudgeDigs: the plans read only under moveOthers (off: no read, the same key, the verdict as before), the filter after the someone-else's-wall rule, its no-way judged as before (이동 갇힘 파나감: then offered — MTO)");
        Check(ms.Contains("if (ctx.DigOut.Note(tag, offered)) ctx.NoWay[group] = MoveStepRules.NoWayOthersWall; else ctx.NoWay.Remove(group);")
            && Src("AIBrain.GatherNoWay.cs").Contains("f.NoWay = GatherNoWay.Of(ctx.NoWay, ctx.Later, goalOre);"),
            "MDF3 the watch's way-out group mark (MoveCommonGroupNote: NoWay[digout], not trapped only — the verdict sets none since 이동 갇힘 파나감) and the gather side reads the build's NoWay unchanged");
    }

    static string Between(string s, string a, string b) { int i = s.IndexOf(a), j = i < 0 ? -1 : s.IndexOf(b, i); return i < 0 || j < 0 ? "" : s.Substring(i, j - i); }

    static bool Same(List<C> a, List<C> b) => a == null ? b == null : b != null && a.SequenceEqual(b);
    // AITravelRules.KnownPath as it was before 이동 문 고침 (c853a38c)
    static List<C> OldKnownPath(C start, C goal, IDictionary<C, bool> observed, Func<C, bool> allowed = null, float tolerance = 0f)
    {
        var queue = new Queue<C>(); var previous = new Dictionary<C, C>(); var seen = new HashSet<C> { start };
        queue.Enqueue(start);
        while (queue.Count != 0)
        {
            var at = queue.Dequeue();
            if (AITravelRules.Approach(at, goal, tolerance, observed, allowed))
            {
                var path = new List<C>();
                while (!at.Equals(start)) { path.Add(at); at = previous[at]; }
                path.Reverse(); return path;
            }
            foreach (var d in new[] { new C(1, 0), new C(-1, 0), new C(0, 1), new C(0, -1) })
            {
                var n = new C(at.X + d.X, at.Y + d.Y);
                if (!(observed.TryGetValue(n, out bool open) && open && (allowed == null || allowed(n)))) continue;
                if (seen.Add(n)) { previous[n] = at; queue.Enqueue(n); }
            }
        }
        return null;
    }
}
