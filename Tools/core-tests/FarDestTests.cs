using System;
using System.Collections.Generic;
using System.IO;
using Cell = AITravelRules.Cell;

// fardest (2026-11-26 범위도착, Core/AIFarDest; 사용자 "범위를 넓게 지정해서 그 내에 도달하면 완료로", "중복구현하지 말고", "1~3만"): a far goto tile
// whose tile and sides have no walk goes into a range around it (AreaGo / AIPlaces.AreaGoStands on the tiles the AI knows, AIPlaces.ArrivedAt);
// a walk segment's end an object holds moves to the nearest standable tile in range (AIFollowFar.AimTile) and an intermediate segment
// arrives by the dig's tolerance; a dig's walk stopped by an object plans again (AICritterWalk.Retry with no wait). Off: as before.
public static class FarDestTests
{
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");

    // B4 Grok t=204.9: TheCore 5x5 at (-2,2) covers x -2..2, y 2..6
    static bool Core(int x, int y) => x >= -2 && x <= 2 && y >= 2 && y <= 6;

    public static void Run()
    {
        bool was = AIFarDest.On;
        try { Body(); } finally { AIFarDest.On = was; }
    }

    static void Body()
    {
        // FDS1 one radius: the range is AIFollowFar.AimRadius (6), the tolerance of an intermediate segment the dig's own TunnelArrive (no new value)
        AIFarDest.On = true;
        Program.Check(AIFarDest.Radius == AIFollowFar.AimRadius && AIFarDest.Radius == 6 && AIFarDest.SegmentTolerance(true) == AIPlaces.TunnelArrive
            && AIFarDest.SegmentTolerance(false) == 0.5f && AIFarDest.MaxRetries == AICritterWalk.MaxRetries && AIFarDest.RetryWait == 0f && AIFarDest.DefaultOn,
            $"FDS1. one radius {AIFarDest.Radius} (= AimTile's), segment tolerance {AIFarDest.SegmentTolerance(true)} (= TunnelArrive), the target walk 0.5, the retry cap = the critter's");

        // FDS2 the B4 case: the route (planned with the core out of view) runs west along y=4 from (30,4), north up x=2 into the core and on
        // west along y=6; its 30th tile is (2,6), a core tile. Known ground: the route's tiles (the core's ground reads walkable); (3,6) and
        // (2,7) never seen. The walk to (2,6) once the core is in view: no way (the navigator's allowed rule: known, no object but the target)
        {
            var path = new List<(int x, int y)>();
            for (int x = 29; x >= 2; x--) path.Add((x, 4));
            path.Add((2, 5)); path.Add((2, 6));
            for (int x = 1; x >= -30; x--) path.Add((x, 6));
            var end = path[29];
            var known = new Dictionary<Cell, bool> { [new Cell(30, 4)] = true };
            foreach (var p in path) known[new Cell(p.x, p.y)] = true;
            Func<int, int, bool> standable = (x, y) => known.ContainsKey(new Cell(x, y)) && !Core(x, y);
            Func<Cell, bool> Allowed(Cell target) => n => known.ContainsKey(n) && (n.Equals(target) || !Core(n.X, n.Y));
            var me = (x: 30, y: 4);
            var oldWay = AITravelRules.KnownPath(new Cell(10, 4), new Cell(end.x, end.y), known, Allowed(new Cell(end.x, end.y)), 0.5f);
            var at = AIFarDest.SegmentEnd(end, me, standable, out bool moved);
            var newWay = AITravelRules.KnownPath(new Cell(10, 4), new Cell(at.x, at.y), known, Allowed(new Cell(at.x, at.y)), AIFarDest.SegmentTolerance(true));
            int cheb = Math.Max(Math.Abs(at.x - end.x), Math.Abs(at.y - end.y));
            Program.Check(end == (2, 6) && oldWay == null && moved && at == (3, 4) && cheb <= AIFarDest.Radius && !Core(at.x, at.y) && newWay != null,
                $"FDS2. B4: the 30th route tile {end} is a core tile, the walk there has no way ({oldWay == null}); in range it ends at {at} ({cheb} tiles off, outside the core) and that walk has a way ({newWay?.Count} tiles)");

            // the same end with the switch off: (2,6) as before (the walk fails as it did)
            AIFarDest.On = false;
            var off = AIFarDest.SegmentEnd(end, me, standable, out bool movedOff);
            AIFarDest.On = true;
            // a standable end is kept; nothing standable in range and the line back reaching only the AI's next tile: kept (no walk of no progress)
            var keep = AIFarDest.SegmentEnd((10, 4), me, standable, out bool movedKeep);
            var none = AIFarDest.SegmentEnd((0, 4), (3, 4), (x, y) => x == 4 && y == 4, out bool movedNone);
            Program.Check(off == end && !movedOff && keep == (10, 4) && !movedKeep && none == (0, 4) && !movedNone && AIFarDest.SegmentTolerance(true) == AIPlaces.TunnelArrive,
                $"FDS2b. off: the end {off} as before; a standable end kept {keep}; only the AI's own next tile standable: kept {none}");
            AIFarDest.On = false;
            Program.Check(AIFarDest.SegmentTolerance(true) == 0.5f, "FDS2c. off: every segment walk arrives by GotoSkill's 0.5 as before");
            AIFarDest.On = true;
        }

        // FDS3 the dig's walk stopped by an object: planned again at once (no wait), at most 3 a dig, then the dig ends as before; a tile not held
        // by an object counts nothing
        {
            var r = new AICritterWalk.Retry(AIFarDest.RetryWait);
            var o0 = r.Take(false, 1f);
            var o1 = r.Take(true, 2f); bool noWait = !r.Waiting(2f);
            var o2 = r.Take(true, 3f); var o3 = r.Take(true, 4f); var o4 = r.Take(true, 5f);
            var c = new AICritterWalk.Retry();   // the critter's as before
            c.Take(true, 10f);
            string rl = AIFarDest.RetryLine(3, "the walk found no way", 2, 5, "object TheCore", 1);
            string sl = AIFarDest.SpentLine(3, "the walk found no way", 2, 5, "object TheCore");
            Program.Check(o0 == AICritterWalk.Outcome.NotCritter && o1 == AICritterWalk.Outcome.Retry && noWait && o2 == AICritterWalk.Outcome.Retry && o3 == AICritterWalk.Outcome.Retry
                && o4 == AICritterWalk.Outcome.Spent && r.Count == 3 && c.Waiting(10.5f) && !c.Waiting(10f + AICritterWalk.WaitSeconds)
                && rl == "SKILL 파들어가기: step 3: object retry 1/3 — the walk found no way at (2,5), held in view by object TheCore; the plan and the next leg dropped, planned again now"
                && sl == "SKILL 파들어가기: step 3: object retries spent (3/3) — the walk found no way at (2,5), held in view by object TheCore; the dig ends as before",
                $"FDS3. object retry: {o0}, {o1} (no wait {noWait}), {o2}, {o3}, then {o4}; the critter's still waits {AICritterWalk.WaitSeconds}s — {rl} / {sl}");
        }

        // FDS4 a goto tile in an unbreakable wall: the tile (50,50) and its sides are wall; the AI at (50,20) knows a corridor up x=50 to (50,45) and
        // a pocket (53,47)·(54,47) off it seen through a gap; the game's ground has (50,49) open but this AI never saw it. The range (AreaGoStands over
        // Radius on the known tiles): stands within 6, the corridor's end first by the AI; the unseen (50,49) is no stand. Arrived at (50,44): 6.0
        // tiles from the centre — in range (ArrivedAt rangeR 6), not by the point's 1.5
        {
            var knownSet = new HashSet<(int, int)>();
            for (int y = 20; y <= 45; y++) knownSet.Add((50, y));
            knownSet.Add((53, 47)); knownSet.Add((54, 47));
            var game = new HashSet<(int, int)>(knownSet) { (50, 49), (50, 46), (50, 47), (50, 48) };   // the game's walkable ground (more than known)
            Func<int, int, bool> knownFree = (x, y) => knownSet.Contains((x, y));
            Func<int, int, bool> gameFree = (x, y) => game.Contains((x, y));
            var stands = AIPlaces.AreaGoStands((50, 20), 50f, 20f, (50, 50), AIFarDest.Radius, knownFree, knownFree, out int freeTiles, out _, out bool fallback, out _);
            var leaky = AIPlaces.AreaGoStands((50, 20), 50f, 20f, (50, 50), AIFarDest.Radius, gameFree, gameFree, out _, out _, out _, out _);
            bool allIn = stands.TrueForAll(p => Math.Sqrt((p.x - 50) * (p.x - 50) + (p.y - 50) * (p.y - 50)) <= AIFarDest.Radius);
            bool arrived = AIPlaces.ArrivedAt(6f, 1.5f, float.MaxValue, AIFarDest.RangeR(true));
            bool notOld = !AIPlaces.ArrivedAt(6f, 1.5f, float.MaxValue) && !AIPlaces.ArrivedAt(6f, 1.5f, float.MaxValue, AIFarDest.RangeR(false));
            bool outside = !AIPlaces.ArrivedAt(6.5f, 1.5f, float.MaxValue, AIFarDest.RangeR(true));
            AIFarDest.On = false;
            bool offOld = !AIPlaces.ArrivedAt(6f, 1.5f, float.MaxValue, AIFarDest.RangeR(true)) && AIFarDest.RangeR(true) == 0f && !AIFarDest.RangeGoto(true, true);
            AIFarDest.On = true;
            Program.Check(stands.Count == 2 && stands[0] == (50, 44) && stands[1] == (50, 45) && !fallback && allIn && !stands.Contains((50, 49)) && leaky.Contains((50, 49))
                && arrived && notOld && outside && offOld,
                $"FDS4. unbreakable-wall goto: range stands [{string.Join(" ", stands)}] within {AIFarDest.Radius} (known tiles only: the unseen (50,49) out, the game's tiles would give it: {leaky.Contains((50, 49))}); arrived at 6.0 in range ({arrived}), not by the old rule ({notOld}), not at 6.5 ({outside}); off: as before ({offOld})");

            // FDS7 (검수 중요 1) the same ground, the walk into the range: from (50,20) to the first stand (50,44) — the dig walk to a stand stops up to
            // StandArrive short of it (GotoSkill 0.5, the stand rule 0.7): the body at (50,43.5) and (50,43.35), 6.5 / 6.65 from the centre, past Radius.
            // The goal's arrive rule (AIFarDest.RangeArrivedAt, as AIPlaceGoal.Arrived calls it with AreaGo's stands): there. Without the range's
            // stands (the rule before the fix): not there — the stall. Far from every stand: not there; switched off: not there
            float Cd(float x, float y) => (float)Math.Sqrt((x - 50) * (x - 50) + (y - 50) * (y - 50));
            bool at05 = AIFarDest.RangeArrivedAt(Cd(50f, 43.5f), 1.5f, float.MaxValue, 50f, 43.5f, stands);
            bool at065 = AIFarDest.RangeArrivedAt(Cd(50f, 43.35f), 1.5f, float.MaxValue, 50f, 43.35f, stands);
            bool before = AIPlaces.ArrivedAt(Cd(50f, 43.5f), 1.5f, float.MaxValue, AIFarDest.RangeR(true));
            bool far = AIFarDest.RangeArrivedAt(Cd(50f, 40f), 1.5f, float.MaxValue, 50f, 40f, stands);
            bool inside = AIFarDest.RangeArrivedAt(Cd(50f, 45f), 1.5f, float.MaxValue, 50f, 45f, new List<(int x, int y)>());
            AIFarDest.On = false;
            bool off = AIFarDest.RangeArrivedAt(Cd(50f, 43.5f), 1.5f, float.MaxValue, 50f, 43.5f, stands);
            AIFarDest.On = true;
            Program.Check(at05 && at065 && !before && !far && inside && !off,
                $"FDS7 (검수 중요 1). the walk to the edge stand (50,44) stopping 0.5 / 0.65 short at {Cd(50f, 43.5f):F2} / {Cd(50f, 43.35f):F2} from the centre: arrived ({at05}, {at065}); by distance alone it was not ({!before}); 10 from the centre not ({!far}); within the radius with no stand known yes ({inside}); off not ({!off})");
        }

        // FDS8 (검수 중요 2) the reason with no range walk either, build after build: the point's reason of that build and the range's, written anew —
        // its length stays (before: each build appended the range's reason again)
        {
            string P = "칸 (50,50) 둘레에 아는 걸을 수 있는 칸 없음, 파서 다가갈 길도 없음(도구 부족 벽 12개)", N = "칸 (50,50) 둘레 반경 6 안에 비어 있는 걸을 수 있는 칸이 없음(물건으로 찬 칸 0개)";
            string last = P; var lens = new List<int>();
            for (int i = 0; i < 5; i++) { string pointWhy = P; last = AIFarDest.NoWayWhy(pointWhy, N); lens.Add(last.Length); }
            string pl = S("AIPlaces.cs");
            bool wired = pl.Contains("s.RangeWhy = s.LastWhy;   // 검수 중요 2") && pl.Contains("s.LastWhy = \"\"; int before2 = res.Count;")
                && pl.Contains("s.LastWhy = res.Count == before2 && !string.IsNullOrEmpty(s.LastWhy) ? AIFarDest.NoWayWhy(s.RangeWhy, s.LastWhy) : why0;")
                && pl.Contains("string why0 = s.LastWhy; s.LastWhy = null;")
                && !pl.Contains("pointWhy + \"; \" + s.LastWhy");
            Program.Check(lens.TrueForAll(n => n == lens[0]) && last == P + "; " + N && AIFarDest.NoWayWhy("", N) == N && wired,
                $"FDS8 (검수 중요 2). five builds with no range walk: the reason's length {string.Join(",", lens)} (the same); the point's reason taken from this build, the range's set anew, never appended ({wired})");
        }

        // FDS5 the range is a goto tile's only, after its tile and sides gave no walk; chests, stations, ores, water, the base keep one point
        {
            Program.Check(AIFarDest.RangeGoto(true, true) && !AIFarDest.RangeGoto(true, false) && !AIFarDest.RangeGoto(false, true),
                "FDS5. the range: a goto tile with no walk to its tile / sides only (a way there: the point as before; another kind: as before)");
            string pl = S("AIPlaces.cs");
            int cn = pl.IndexOf("private static List<AICandidate> CandidatesNow(", StringComparison.Ordinal);
            int gt = pl.IndexOf("if (g.kind == GoalKind.Goto)", cn, StringComparison.Ordinal);
            int pk = pl.IndexOf("if (g.kind != GoalKind.Place) return res;", gt, StringComparison.Ordinal);
            string gotoPart = cn > 0 && gt > cn && pk > gt ? pl.Substring(gt, pk - gt) : "";
            bool wired = gotoPart.Contains("if (!AIFarDest.RangeGoto(t.Ref.Kind == \"tile\", noWay)) return res;")
                && gotoPart.Contains("var point = ranged ? new List<AICandidate>() : res; int before = point.Count;")
                && gotoPart.Contains("RouteKey = ranged ? \"route-point\" : \"route\";\n            try { Go(server, player, curKey, t, \"목표 — 그곳으로 가기\", point); } finally { RouteKey = \"route\"; }")   // 재검수 사소 B
                && pl.Split("LogChanged(\"route\",").Length == 1 && pl.Split("LogChanged(RouteKey,").Length == 5
                // 검수 사소 3: the range taken, the point tried again (PlanC's cache); a way there lets the range go
                && gotoPart.Contains("s.RangeRef = null; s.RangeWhy = \"\"; s.RangeStands.Clear();\n                LogChanged(\"range\", AIFarDest.RangeReleasedLine(t.Label));\n                res.AddRange(point);")
                && pl.Contains("if (knownOnly) { S.RangeStands.Clear(); S.RangeStands.AddRange(reached); }")
                && gotoPart.Contains("AreaGo(server, player, curKey, range, \"목표 — 그 둘레(범위)로 가기\", res, false, out _, out _, true);")
                && gotoPart.Contains("AreaR = AIFarDest.Radius")
                && pl.Split("out _, out _, true);").Length == 3   // knownOnly: the goto range only (its probe and its walk); the place goals' AreaGo as before
                && pl.Contains("bool Ground(int2 p) => knownOnly ? AITravel.KnownWalkable(p) && (big == null || !big.Has(p.x, p.y)) : tr.Walkable(p) && !AIFarm.IsWater(tr, p);")
                && pl.Contains("return InRange(t) ? AIFarDest.RangeArrivedAt(dist, t.ArriveR, sd, me.x, me.z, S.RangeStands) : AIPlaces.ArrivedAt(dist, t.ArriveR, sd);")
                && pl.Contains("private static bool InRange(PlaceTarget t) => AIFarDest.On && t?.Ref != null && ReferenceEquals(S.RangeRef, t.Ref);")
                && pl.Contains("s.BaseRef = null; s.RangeRef = null; s.RangeStands.Clear(); s.RangeWhy = \"\";");
            // the exact-point places are untouched: the station / chest / pot stands (StandTilesFor), the tile goal's own stands (SideStands)
            bool exact = pl.Contains("foreach (var s in AICraft.StandTilesFor(server, player, new AIMemory.Station { id = id, tile = at })) if (t.Stands.Count < 3) t.Stands.Add(s);")
                && pl.Contains("t.Label = $\"칸 ({r.X},{r.Y})\"; t.Center = new int2(r.X, r.Y); t.ArriveR = 1.5f; t.AreaR = 3f;")
                && !pl.Substring(pl.IndexOf("public static string Resolve(", StringComparison.Ordinal), pl.IndexOf("private static void SideStands(", StringComparison.Ordinal) - pl.IndexOf("public static string Resolve(", StringComparison.Ordinal)).Contains("AIFarDest");
            Program.Check(wired && exact,
                $"FDS5b. wiring: the goto branch tries the point (Go) first, the range (AreaGo over Radius, known tiles only) when it gave no way ({wired}); Resolve (chests, stations, the tile's stands) untouched ({exact})");
        }

        // FDS9 (실기 반영 live-result.md, 사용자 "가로 하자") a far goto in land not seen yet: the range is taken only when it has a stand. The goal
        // (160,31): its tile and sides give no walk; the AI at (60,30) knows the ground only up to x=100 — no known tile within 6 of it: AreaGoStands
        // gives none, the range is not taken (no range line, the point's no-way as before). Walked on and seen to x=156: stands, taken. The game
        // side: AreaGo is asked into a probe list first, RangeRef / the range line only after TakeRange, the no-stand line not for the goto range
        {
            var known = new HashSet<(int, int)>();
            for (int x = 60; x <= 100; x++) known.Add((x, 30));
            Func<int, int, bool> free = (x, y) => known.Contains((x, y));
            var none = AIPlaces.AreaGoStands((60, 30), 60f, 30f, (160, 31), AIFarDest.Radius, free, free, out _, out _, out _, out _);
            bool notTaken = !AIFarDest.TakeRange(true, true, none.Count);
            for (int x = 101; x <= 156; x++) known.Add((x, 30));
            var seen = AIPlaces.AreaGoStands((100, 30), 100f, 30f, (160, 31), AIFarDest.Radius, free, free, out _, out _, out _, out _);
            bool taken = AIFarDest.TakeRange(true, true, seen.Count);
            bool rules = !AIFarDest.TakeRange(true, false, 5) && !AIFarDest.TakeRange(false, true, 5);
            AIFarDest.On = false; bool off = !AIFarDest.TakeRange(true, true, 5); AIFarDest.On = true;
            string pl = S("AIPlaces.cs");
            int pr = pl.IndexOf("var probe = new List<AICandidate>();", StringComparison.Ordinal), tk = pl.IndexOf("if (!AIFarDest.TakeRange(t.Ref.Kind == \"tile\", noWay, s.RangeStands.Count)) { s.RangeStands.Clear(); s.LastWhy = pointWhy; return res; }", StringComparison.Ordinal);
            int rr = pl.IndexOf("s.RangeRef = t.Ref; s.RangeWhy = pointWhy;", StringComparison.Ordinal), rl = pl.IndexOf("LogChanged(\"range\", AIFarDest.RangeLine(t.Label, pointWhy));", StringComparison.Ordinal);
            bool wired = pr > 0 && tk > pr && rr > tk && rl > rr && pl.Split("s.RangeRef = t.Ref;").Length == 2
                && pl.Contains("if (!knownOnly) LogChanged(RouteKey, \"PLACEGOAL: no stand in \" + t.Label + \": \" + S.LastWhy);");
            Program.Check(none.Count == 0 && notTaken && seen.Count > 0 && taken && rules && off && wired,
                $"FDS9 (실기 반영). unseen land: range stands {none.Count} → not taken ({notTaken}, no range line, the point's no-way as before); the ground seen: stands {seen.Count} → taken ({taken}); no way to the point needed / a tile goal only ({rules}); off ({off}); wiring: probe first, RangeRef and the line after TakeRange, no 'no stand in' line for the goto range ({wired})");
        }

        // FDS6 wiring of the walk segments (one rule: GotoSkill.RangeEnd for TunnelSkill and RetreatSkill) and the object retry
        {
            string tun = S("AITunnel.cs"), gs = S("AIGotoSkill.cs"), cb = S("AICombat.cs"), dec = S("AIDecisions.cs");
            bool gotoOk = gs.Contains("public GotoSkill(int2 target, string what, float tolerance = AIFarDest.OldTolerance)") && gs.Contains("_nav.Start(server, player, _target, _tolerance, now);")
                && gs.Contains("var at = AIFarDest.SegmentEnd((end.x, end.y), (me.x, me.y), Standable, out moved);")
                && gs.Contains("if (inView == null) try { inView = AIObjects.BlockedInView(server, player, out _); } catch { }")
                && gs.Contains("AIPlayerSpikeMod.Log(AIFarDest.SegmentEndLine(who, end.x, end.y, held, at.x, at.y));")
                && gs.Contains("return AITravel.KnownWalkable(p) && (inView == null || !inView.Contains(p)) && (big == null || !big.Has(x, y));")
                && gs.Contains("if (!AIFarDest.On) return end;");
            // one function for the four (검수 사소 8: no SegEnd / LegEnd copies); the dig's tolerance only for a 30-tile cut or a moved end (검수 사소 4)
            bool tunSeg = tun.Contains("if (!math.all(wpt == _target)) wpt = GotoSkill.RangeEnd(this, $\"SKILL 파들어가기: step {_steps}\", server, player, wpt, null, out moved);")
                && tun.Contains("wpt = plan.path[reach]; cut30 = reach == last && plan.path.Count > MaxWalkSegment;")
                && tun.Contains("_child = new GotoSkill(wpt, seg ? _what + \" 경유\" : _what, AIFarDest.SegmentTolerance(seg && (cut30 || moved)));")
                && tun.Contains("bool cut30 = seg && idx - 1 > MaxWalkSegment - 1 && math.all(before == plan.path[MaxWalkSegment - 1]);")
                && tun.Contains("if (seg) before = GotoSkill.RangeEnd(this, $\"SKILL 파들어가기: step {_steps}\", server, player, before, null, out moved);")
                && tun.Contains("_child = new GotoSkill(before, \"굴 입구\", AIFarDest.SegmentTolerance(cut30 || moved))")
                && !tun.Contains("SegEnd(") && !cb.Contains("LegEnd(");
            bool retreat = cb.Contains("wp = GotoSkill.RangeEnd(this, $\"SKILL {Name}: {Key}\", server, player, new int2(t.x, t.y), blocked, out _);")
                && cb.Contains("plan.path[AIRetreatWaypoint.LegTiles - 1], null, out _) : _point;")
                && cb.Contains("return StartWalk(server, player, now, pos, wp, last, !last);")
                && cb.Contains("return StartWalk(server, player, now, opos, wp, last, !last && segment);")
                && cb.Contains("float tolerance = AIFarDest.SegmentTolerance(segment);")
                && cb.Contains("new GotoSkill(wp, _label, tolerance)");
            int ce = tun.IndexOf("private bool ChildEnded(", StringComparison.Ordinal);
            int cr = tun.IndexOf("if (blockedAt.HasValue && CritterRetry(server, player, now, \"the walk found no way\", blockedAt.Value)) return true;", ce, StringComparison.Ordinal);
            int orr = tun.IndexOf("if (blockedAt.HasValue && ObjectRetry(server, player, now, \"the walk found no way\", blockedAt.Value)) return true;", ce, StringComparison.Ordinal);
            int fin = tun.IndexOf("Finish(SkillStatus.Failed, Summary(server, player, $\"{where} 실행 실패: {c.Reason}\"), c.End);", ce, StringComparison.Ordinal);
            int ob = tun.IndexOf("private bool ObjectRetry(", StringComparison.Ordinal), ch = tun.IndexOf("private static bool CritterHeld(", StringComparison.Ordinal);
            int rb = tun.IndexOf("private bool Retried(", StringComparison.Ordinal), rbe = tun.IndexOf("// fardest 3 (Core/AIFarDest;", StringComparison.Ordinal);
            string obody = (ob > 0 && ch > ob ? tun.Substring(ob, ch - ob) : "") + (rb > 0 && rbe > rb ? tun.Substring(rb, rbe - rb) : "");
            bool retry = ce > 0 && cr > ce && orr > cr && fin > orr && obody.Contains("if (!AIFarDest.On) return false;")
                && obody.Contains("held = ob != null && ob.Contains(t) && !AIObjects.CritterOnly(player, t);")
                && obody.Contains("_plan = null; _lastWalkDone = false;\n        DropTicket(ref _ahead, _aheadAsk0); DropTicket(ref _pending, _pendingAsk0);\n        return true;")
                && !obody.Contains("ForgetPlan") && !obody.Contains("Finish(")
                && tun.Contains("private readonly AICritterWalk.Retry _objectRetry = new AICritterWalk.Retry(AIFarDest.RetryWait);")
                && obody.Contains("return Retried(player, _objectRetry, held, now, t, ob,");
            bool sw = dec.Contains("bool fdOn = MoveStepRules.SwitchOn(AIFarDest.DefaultOn, fdOnFile, fdOldFile);") && dec.Contains("fdOnFile = File.Exists(Path.Combine(Dir, \"fardest.on\")); fdOldFile = File.Exists(Path.Combine(Dir, \"fardest.old\"));")
                && dec.Contains("AIFarDest.On = fdOn;");
            // no other walk takes the tolerance: every other `new GotoSkill(` keeps two arguments (the 0.5 as before)
            int three = 0;
            foreach (var f in Directory.GetFiles(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts"), "*.cs", SearchOption.AllDirectories))
                foreach (var part in File.ReadAllText(f).Split("new GotoSkill(")[1..]) { int depth = 0, commas = 0; foreach (char ch2 in part) { if (ch2 == '(') depth++; else if (ch2 == ')') { if (depth == 0) break; depth--; } else if (ch2 == ',' && depth == 0) commas++; } if (commas >= 2) three++; }
            Program.Check(gotoOk && tunSeg && retreat && retry && sw && three == 3,
                $"FDS6. wiring: GotoSkill's tolerance and RangeEnd ({gotoOk}); the dig's open and before-wall segments ({tunSeg}); the retreat's two legs ({retreat}); the object retry after the critter's, before the old Finish, dropping the plan, no ForgetPlan / Finish ({retry}); the switch fardest.on / fardest.old ({sw}); walks with a tolerance {three} (two dig calls and the shared retreat call)");
        }
    }
}
