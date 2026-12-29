using System;
using System.Collections.Generic;
using System.IO;

// 모드성능 S4·S5 (work/2026-11/2026-11-23-모드성능-설계/design.md 2-A, 5-1, 5-2; 사용자 결정 Q1·Q2·Q3): Core/AIWindowLeg.cs (the decision
// window's gate: the least g + h of the edge tiles, the last direction kept unless 20% better, taboo +64 within 8 tiles) and
// Core/AITrip.cs (legs, the stop rule: +16 tiles past the closest or 4 legs without 16 tiles closer), and the wiring of S4 / S5
// (the real AITunnel searches against the old unbounded ones: Tools/merge-search-tests window).
public static class WindowTripTests
{
    static AIWindowLeg.Dist Map(Dictionary<(int, int), long> d) => (int x, int y, out long g) => d.TryGetValue((x, y), out g);
    public static void Run()
    {
        var start = (0, 0);
        var lo = AIWindowLeg.Lo(start, 2); var hi = AIWindowLeg.Hi(start, 2);
        // ---------------------------------------------------------------- WT1 the edge and the plain gate
        {
            var edge = new List<(int x, int y)>(AIWindowLeg.Edge(lo, hi));
            var set = new HashSet<(int, int)>(edge);
            bool ring = edge.Count == 16 && set.Count == 16;
            foreach (var e in edge) ring &= Math.Max(Math.Abs(e.x), Math.Abs(e.y)) == 2;
            var d = new Dictionary<(int, int), long> { [(2, 0)] = 2, [(2, 2)] = 9, [(-2, 0)] = 2, [(0, 2)] = 3 };
            var g = AIWindowLeg.Pick(start, lo, hi, (10, 0), Map(d));
            var none = AIWindowLeg.Pick(start, lo, hi, (10, 0), Map(new Dictionary<(int, int), long>()));
            Program.Check(ring && g.Found && g.Tile == (2, 0) && g.Score == 2 + 8 && g.Settled == 4 && !g.Turned && !none.Found && none.Settled == 0
                && AIWindowLeg.MaxTiles == 81 * 81 && AIWindowLeg.Radius == 40,
                $"WT1. the window's edge is its ring of 4·2R tiles once each; the gate is the settled edge tile with the least g + straight h ({g.Tile} score {g.Score}); none settled: no gate (the start's area is inside); R 40, ≤ 81² tiles");
        }
        // ---------------------------------------------------------------- WT2 the last direction kept unless more than 20% better; taboo
        {
            var d = new Dictionary<(int, int), long> { [(2, 0)] = 30, [(-2, 0)] = 2 };
            var hint = new AILegHint { LastDir = (1, 0) };
            var keep = AIWindowLeg.Pick(start, lo, hi, (0, 40), Map(d), hint);     // east 30+40=72... west 2+42=44: 44 < 0.8·72 → turn
            var d2 = new Dictionary<(int, int), long> { [(2, 0)] = 10, [(-2, 0)] = 2 };
            var stay = AIWindowLeg.Pick(start, lo, hi, (0, 40), Map(d2), hint);    // east 10+40=50, west 44: not 20% better → east
            var noHint = AIWindowLeg.Pick(start, lo, hi, (0, 40), Map(d2));
            var taboo = new AILegHint(); taboo.Taboo.Add((-9, 0));
            var away = AIWindowLeg.Pick(start, lo, hi, (0, 40), Map(d2), taboo);   // west + 64
            Program.Check(keep.Tile == (-2, 0) && keep.Turned && stay.Tile == (2, 0) && !stay.Turned && noHint.Tile == (-2, 0) && !noHint.Turned
                && away.Tile == (2, 0) && away.Tabooed == 1 && AIWindowLeg.Penalty(taboo, (-3, 8)) == 64 && AIWindowLeg.Penalty(taboo, (4, 0)) == 0,
                "WT2. a walk's leg keeps the last direction (±90°) unless another gate scores more than 20% less (then turned); a gate within 8 tiles of a place it backed out of carries +64");
        }
        // ---------------------------------------------------------------- WT3 the route back through the parents
        {
            var parent = new Dictionary<(int, int), (int, int)> { [(1, 0)] = (0, 0), [(2, 0)] = (1, 0), [(2, 1)] = (2, 0) };
            var r = AIWindowLeg.Route((0, 0), (2, 1), t => parent[t]);
            Program.Check(r != null && r.Count == 3 && r[0] == (1, 0) && r[2] == (2, 1), "WT3. the leg is the search's own route from the start (left out) to the gate");
        }
        // ---------------------------------------------------------------- WT4 the trip: legs, no gain, drift
        {
            var t = new AITrip((200, 0));
            bool l1 = t.Leg((0, 0), (40, 0), false);
            t.Moved((20, 0), true);
            bool same = !t.Leg((20, 0), (44, 3), false);   // a replan on the way: the gate within 8 tiles — the same leg
            t.Moved((36, 0), true); t.Reached();
            bool l2 = t.Leg((36, 0), (76, 0), false);
            int legs = t.Legs; double best = t.Best;
            // drift: back 17 tiles past the closest on a leg
            string driftStop = t.Moved((19, 0), true);
            var u = new AITrip((200, 0));
            u.Leg((0, 0), (40, 0), false);
            // four legs that wander north / south without getting 16 tiles closer (each a leg's way walked: ≥ LegTiles)
            string noGain = null;
            var at = new[] { (0, 40), (0, -40), (5, 40), (5, -40) };
            for (int i = 0; i < at.Length && noGain == null; i++) { u.Moved(at[i], false); u.Leg(at[i], (at[i].Item1 + 1, at[i].Item2 + (i % 2 == 0 ? 40 : -40)), true); noGain = u.Stop; }
            var v = new AITrip((200, 0)); v.Leg((0, 0), (40, 0), false); string offLeg = v.Moved((0, 0), false) ?? v.Moved((-30, 0), false);
            Program.Check(l1 && same && l2 && legs == 2 && best == 164 && driftStop != null && driftStop.Contains("17칸 멀어져") && noGain != null && noGain.Contains("4구간 동안") && u.Turns >= 3 && u.Hint.Taboo.Count >= 3 && offLeg == null
                && t.Line("dig:200,0", "stopped").StartsWith("TUNNEL-TRIP trip=dig:200,0 target=(200,0) segs=2"),
                $"WT4. a trip: a plan after {AITrip.LegTiles} tiles walked is a new leg (a replan on the way is not); +16 tiles past the closest on a leg stops it ({driftStop}); 4 legs without 16 tiles closer stop it ({noGain}); a turned leg puts the gate it leaves on the taboo list; off a leg (a target in the window) no drift stop");
        }
        // ---------------------------------------------------------------- WT6 검수 3 M1: legs by the way made, drift by straight-line distance
        {
            // (a) a dig that replans after every wall: the body 2 tiles on per wall, the gate jumping 12 tiles sideways each time
            //     (the window recentred on newly seen tiles) — the old count (a gate 8+ tiles away = a leg) stopped it after 4 walls
            var dig = new AITrip((200, 0));
            int x = 0; dig.Leg((0, 0), (40, 0), false);
            int newLegs = 0;
            for (int w = 1; w <= 40 && dig.Stop == null; w++)
            {
                for (int s = 0; s < 2 && dig.Stop == null; s++) { x++; dig.Moved((x, 0), true); }
                if (dig.Leg((x, 0), (x + 40, w % 2 == 0 ? 12 : -12), w % 2 == 1)) newLegs++;
            }
            // (b) an exact first leg round water: 20 tiles north, then east (target 100 tiles east) — 20 tiles off the straight line
            //     by the 4-way count, about 2 by the straight line
            var water = new AITrip((100, 0));
            water.Leg((0, 0), (40, 20), false);
            string wet = null;
            for (int y = 1; y <= 20 && wet == null; y++) wet = water.Moved((0, y), true);
            for (int e = 1; e <= 40 && wet == null; e++) wet = water.Moved((e, 20), true);
            // (c) a target that is truly blocked: a wall at x = 11 the body walks along — north until it drifts, or up and down
            var north = new AITrip((200, 0));
            north.Leg((0, 0), (40, 0), false);
            string far = null; int legsN = 0;
            for (int e = 1; e <= 10; e++) north.Moved((e, 0), true);
            for (int y = 1; y <= 160 && far == null; y++) { far = north.Moved((10, y), true); if (far == null && y % 40 == 0 && north.Leg((10, y), (50, y + 40), true)) legsN++; }
            var pace = new AITrip((200, 0));
            pace.Leg((0, 0), (40, 0), false);
            for (int e = 1; e <= 10; e++) pace.Moved((e, 0), true);
            string stuck = null; int py = 0, dir = 1, turnsAt = 0;
            for (int k = 0; k < 600 && stuck == null; k++)
            {
                py += dir; stuck = pace.Moved((10, py), true);
                if (stuck == null && Math.Abs(py) == 30) { dir = -dir; turnsAt++; pace.Leg((10, py), (50, -py), true); stuck = pace.Stop; }
            }
            Program.Check(dig.Stop == null && newLegs >= 1 && newLegs <= 80 / AITrip.LegTiles && dig.Legs == 1 + newLegs && dig.Turns >= 15
                && wet == null && water.MaxDrift < 3 && water.Legs == 1
                && far != null && far.Contains("멀어져 멈춤") && far.Contains("직선 거리 190칸") && north.At.y > 70 && north.At.y < 90
                && stuck != null && stuck.Contains("4구간 동안") && pace.Legs == 1 + AITrip.NoGainLegs && pace.MaxDrift < 3,
                $"WT6 (검수 3 M1). a dig replanning after each of 40 walls (2 tiles on per wall, the gate jumping 12 tiles sideways) does not stop: {dig.Legs} legs by the way walked ({AITrip.LegTiles} tiles each), not one per gate; an exact first leg 20 tiles round water drifts {water.MaxDrift:F1} tiles by the straight line (no stop); a truly blocked target still stops — walking on along the wall ({far}) or pacing it up and down ({stuck})");
        }
        // ---------------------------------------------------------------- WT7 검수 3 M2: the rest of a leg walked on is read again
        {
            // the rest: open, open, wall, open, a root to break, open
            var kinds = new[] { AITrip.RestTile.Open, AITrip.RestTile.Open, AITrip.RestTile.Wall, AITrip.RestTile.Open, AITrip.RestTile.Break, AITrip.RestTile.Open };
            var walk = new[] { true, true, false, true, false, true };
            var wall = new[] { false, false, true, false, false, false };
            Func<int, AITrip.RestTile> k = i => kinds[i];
            int same = AITrip.RestChanged(6, k, i => walk[i], i => wall[i]);
            walk[3] = false; int critter = AITrip.RestChanged(6, k, i => walk[i], i => wall[i]);   // a critter / an object on the 4th tile
            walk[3] = true; wall[2] = false; int dug = AITrip.RestChanged(6, k, i => walk[i], i => wall[i]);   // the wall dug by someone else
            string tun = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITunnelSkill.cs")).Replace("\r\n", "\n");
            int cl = tun.IndexOf("private bool ContinueLeg(", StringComparison.Ordinal), clEnd = tun.IndexOf("private bool TripLeg(", StringComparison.Ordinal);
            string cont = cl > 0 && clEnd > cl ? tun.Substring(cl, clEnd - cl) : "";
            bool wired = cont.Contains("int bad = AITrip.RestChanged(p.path.Count,") && cont.IndexOf("if (bad >= 0)", StringComparison.Ordinal) < cont.IndexOf("rest = p;", StringComparison.Ordinal)
                && cont.Contains("AITravel.KnownWalkable(p.path[i]) || AIEdge.PassDoorTile(p.path[i]) && !AIEdge.IsWalkDoorTile(p.path[i])") && cont.Contains("_lastWalkDone = false;")
                && tun.Contains("if (ContinueLeg(server, player, out var rest)) { plan = rest; walkedOn = true; }\n            else\n            {\n                if (!TryPlan(server, player, out plan, out string why)) return true;")
                && tun.Contains("bool shut = AITravel.MapState(at) == AITravel.MapBlocked;") && tun.Contains("이 지금 막힌 칸으로 관측됨(계획한 뒤 바뀜;");
            Program.Check(same == -1 && critter == 3 && dug == 2 && wired,
                $"WT7 (검수 3 M2). the rest of a leg walked on holds while each tile is as planned (all: {same}); a tile blocked since (a critter, an object: {critter}) or a wall gone ({dug}) — ContinueLeg gives no rest and the walk plans again from where it stands (TryPlan); a plan/walk mismatch on a tile seen blocked says so, not 'no memory of walking it' ({wired})");
        }
        // ---------------------------------------------------------------- WT7b walkfix A1: the rest of a leg begins after the walk's end
        {
            // the live cases' routes (조사 investigate-mismatch.md A-1), rebuilt to their logged numbers: the plan's path (the start tile not in it),
            // the walk's end and where the body stood; the old rule is 9c466a9f ContinueLeg's loop (AITunnel.cs:2117) as it was
            int OldAt(List<(int x, int y)> p, (int x, int y) me) { for (int i = p.Count - 1; i >= 0; i--) if (Math.Max(Math.Abs(p[i].x - me.x), Math.Abs(p[i].y - me.y)) <= 1) return i; return -1; }
            int NewAt(List<(int x, int y)> p, (int x, int y) end, (int x, int y) me) => AITrip.RestStart(p.Count, i => p[i], end, me);
            // live-3 t 1680 (L3B:30753-30768): from (114,46), path 18, wall WallDirtBlock (118,46); walk to (117,46) before it; then "route 13 tiles, open"
            var w = new List<(int x, int y)> { (115, 46), (116, 46), (117, 46), (118, 46) };
            for (int y = 47; y <= 58; y++) w.Add((118, y));
            w.Add((117, 58)); w.Add((116, 58));
            int wOld = OldAt(w, (117, 46)), wNew = NewAt(w, (117, 46), (117, 46));
            int wOldRest = w.Count - 1 - wOld, wNewRest = w.Count - 1 - wNew;
            bool wallFirst = wNew >= 0 && w[wNew + 1] == (118, 46);   // the rest's first tile: the wall (carried: mined next, NextStep idx 0)
            // B′ t 454.8 (B2:7806-7834): from (56,-88), path 26, walls 0; walk cut at (56,-91): (57,-91) not observed walkable; then "route 22 tiles, open"
            var c = new List<(int x, int y)> { (56, -89), (56, -90), (56, -91) };
            for (int x = 57; x <= 71; x++) c.Add((x, -91));
            for (int y = -92; y >= -99; y--) c.Add((71, y));
            int cOld = OldAt(c, (56, -91)), cNew = NewAt(c, (56, -91), (56, -91));
            int cOldRest = c.Count - 1 - cOld, cNewRest = c.Count - 1 - cNew;
            // the new rest read again (ContinueLeg's RestChanged): its first tile (57,-91) is still not observed walkable → planned again here
            var cRest = c.GetRange(cNew + 1, cNewRest);
            int cBad = AITrip.RestChanged(cRest.Count, i => AITrip.RestTile.Open, i => cRest[i] != (57, -91), i => false);
            var cOldRestL = c.GetRange(cOld + 1, cOldRest);
            int cOldBad = AITrip.RestChanged(cOldRestL.Count, i => AITrip.RestTile.Open, i => cOldRestL[i] != (57, -91), i => false);
            // E4B3 t 265.9 (9c466a9f 기본 켬, E4B3:3240-3291): walk to (57,42) before fill tile Water (58,42); then "route 7 tiles, open" to (65,42)
            var f = new List<(int x, int y)>();
            for (int x = 51; x <= 65; x++) f.Add((x, 42));
            int fOld = OldAt(f, (57, 42)), fNew = NewAt(f, (57, 42), (57, 42));
            bool fOldHasFill = f.GetRange(fOld + 1, f.Count - 1 - fOld).Contains((58, 42)), fNewHasFill = f.GetRange(fNew + 1, f.Count - 1 - fNew).Contains((58, 42));   // a fill in the rest: ContinueLeg plans again
            // an open segment's end (path[10]): the rest begins at path[11] (the old rule began one or two tiles on); the body off its end, or an end
            // not on the route: no rest (planned again)
            int seg = NewAt(w, w[10], w[10]), segOld = OldAt(w, w[10]), off = NewAt(w, (117, 46), (115, 46)), notOn = NewAt(w, (100, 100), (100, 100)), near = NewAt(w, (117, 46), (116, 47));
            string tun = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITunnelSkill.cs")).Replace("\r\n", "\n");
            int cl = tun.IndexOf("private bool ContinueLeg(", StringComparison.Ordinal), clEnd = tun.IndexOf("private bool TripLeg(", StringComparison.Ordinal);
            string cont = cl > 0 && clEnd > cl ? tun.Substring(cl, clEnd - cl) : "";
            bool wired = cont.Contains("int at = AITrip.RestStart(path0.Count, i => (path0[i].x, path0[i].y), (end0.x, end0.y), (me.x, me.y));") && cont.Contains("int2 end0 = _childTarget;")
                && !cont.Contains("math.cmax(math.abs(_plan.path[i] - me)) <= 1");
            Program.Check(wOld == 4 && wOldRest == 13 && wNew == 2 && wNewRest == 15 && wallFirst
                && cOld == 3 && cOldRest == 22 && cOldBad == -1 && cNew == 2 && cNewRest == 23 && cBad == 0
                && fOld == 7 && !fOldHasFill && fNew == 6 && fNewHasFill
                && seg == 10 && segOld > 10 && off == -1 && notOn == -1 && near == 2 && wired,
                $"WT7b (walkfix A1). the rest of a leg walked on begins after the walk's end tile: live-3 t 1680 path 18 — old rule rest {wOldRest} (the log's 13: the wall (118,46) left out), new {wNewRest} with the wall first ({wallFirst}); B′ t 454.8 path 26 — old {cOldRest} (the log's 22, read open: {cOldBad}), new {cNewRest} whose first tile (57,-91) is still unseen → planned again ({cBad}); E4B3 t 265.9 — old rest without the water (58,42) ({!fOldHasFill}), new with it → planned again ({fNewHasFill}); an open segment's end {seg} (old {segOld}); body off the end {off}, end not on the route {notOn}, body diagonal to the end {near}; ContinueLeg wired ({wired})");
        }
        // ---------------------------------------------------------------- WT7c walkfix B 로그: what blocks a walk is logged; the walk's end unchanged
        // (critterpass C 2026-11-26: a critter-only first blocked tile waits and plans again — CP10; fardest 3: an object plans again at once, capped — FDS6; any other block ends as before)
        {
            string S(string fn) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", fn)).Replace("\r\n", "\n");
            string tun = S("AITunnelSkill.cs"), nav = S("AIWalkStep.cs"), obj = S("AIObjects.cs");
            int wf = tun.IndexOf("private bool WalkSegmentFailed(", StringComparison.Ordinal);
            int lg = tun.IndexOf("if (res.FailEnd == SkillEnd.NoPath)\n        {\n            AIPlayerSpikeMod.Log($\"SKILL 파들어가기: step {_steps}: the walk to ({_childTarget.x},{_childTarget.y}) found no way — {RouteBlockWords(server, player, out int2? blockedAt)}\");\n            if (blockedAt.HasValue && CritterRetry(server, player, now, \"the walk found no way\", blockedAt.Value)) return true;\n            if (blockedAt.HasValue && ObjectRetry(server, player, now, \"the walk found no way\", blockedAt.Value)) return true;\n        }\n        int2 k = _childTarget;", wf, StringComparison.Ordinal);
            // the failure goes on to the same Finish; the ways out in between are the critter retry and (fardest 3, FDS6) the object retry
            int fin = tun.IndexOf("Finish(SkillStatus.Failed, NoteWalk(WalkFailWords.Carry(res.FailWords, reason, lead, tail, leadShape, tailShape, $\"({at.x},{at.y})\")), res.FailEnd);", wf, StringComparison.Ordinal);
            string between = lg > 0 && fin > lg ? tun.Substring(lg, fin - lg) : "";
            bool tunWired = wf > 0 && lg > wf && fin > lg && !between.Contains("NextStep(") && between.Split("return ").Length == 3
                && tun.Contains("blockedAt = t;\n            return $\"route tile ({t.x},{t.y}) blocked: {AIObjects.BlockWhat(player, t, ob)}\";");
            bool navWired = nav.Contains("replanning — {AIObjects.BlockWhat(player, _path[i], ob)}") && obj.Contains("public static string BlockWhat(Entity player, int2 t, HashSet<int2> blocked)");
            Program.Check(tunWired && navWired,
                $"WT7c (walkfix B 로그). a dig's walk child that found no way logs the first route tile blocked now and what holds it, then ends as before unless that tile is held only by a critter (critterpass C: {tunWired}); the navigator's 'object now in view' says what it is ({navWired})");
        }
        // ---------------------------------------------------------------- WT8 검수 3 M3: the move rules' round jobs are bounded
        {
            string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
            string bp = S("AIBodyPlans.cs"), ms = S("AIBrain.MoveScript.cs");
            bool table = bp.Contains("internal const float NamedMaxSeconds = 10f; internal const int NamedMax = 32;")
                && bp.Contains("internal static Ticket Named(string name) { var s = S; Sweep(s, false);") && bp.Contains("Sweep(s, s.Named.Count > NamedMax);")
                && bp.Contains("now - kv.Value.AskedAt > NamedMaxSeconds") && bp.Contains("while (s.Named.Count > NamedMax)") && bp.Contains("internal static void DropNamedAll(string prefix)")
                && bp.Contains("t.AskedAt = Time.realtimeSinceStartup; return t; }") && bp.Contains("if (old == null) break;   // all still running");
            bool round = ms.Contains("private static void MoveRoundsClear() { _msRounds.Clear(); AIBodyPlans.DropNamedAll(\"round:\"); }")
                && !ms.Contains("_msRounds.Clear();\n") && ms.Split("MoveRoundsClear();").Length == 2
                && ms.Contains("bool old = rd != null && now - rd.At > (rd.Plan != null ? 5f : 10f) + MoveRoundWaitSeconds;")
                && ms.Contains("|| old && !tk.Done)) { AIBodyPlans.Cancel(tk);") && ms.Contains("if (rd != null && !old && !tk.Done) return rd;");
            Program.Check(table && round,
                $"WT8 (검수 3 M3). the body jobs kept by name stay bounded: one not asked for in 10 s goes (cancelled if it runs), past 32 per member the finished ones go ({table}); the move rules' verdict cache cleared takes every member's round jobs with it, and a verdict no longer kept answers only 5 s past its keep time — then this tile's verdict is searched at once as before S5 ({round})");
        }
        // ---------------------------------------------------------------- WT9′ a stopped trip is the member's failure memory (TripStop: Core/AIWayMemory.Targets.cs, WM15); the numbers said
        {
            var me = new WayMemoryTests.Me { B = (0, 0) }; var a = new AIWayMemory(); var b = new AIWayMemory();   // two members
            a.NoteTripStop(me, (200, 0), (12, 5), (29, 0), 171, "먼 목표 (200,0)까지 구간 4개를 갔으나 …", "dig:200,0");
            me.T = 60f; string note = a.TripNote(me, 200, 0), other = b.TripNote(me, 200, 0);
            string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
            string tun = S("AITunnel.cs") + "\n" + S("AITunnel.Batch.cs") + "\n" + S("AITunnel.Job.cs"), tsk = S("AITunnelSkill.cs"), cand = S("AIBrain.Candidates.cs"), comb = S("AIBrain.Candidates.Combat.cs"), exp = S("AIBrain.Candidates.Explore.cs");
            bool wired = !tun.Contains("AITripMemory") && !tsk.Contains("AITripMemory") && tsk.Contains("AIWayLayer.Memory.NoteTripStop(_target, _trip.At, _trip.BestAt, _trip.Best, stop, Key);")
                && tsk.Contains("internal static string TripMemoryNote(World server, int2 target) => AIWayLayer.Memory.TripNote(target);")
                && tsk.Contains("if (result == \"done\") AIWayLayer.Memory.Arrived(_target);")
                && !cand.Contains("plan?.FarNote()") && cand.Contains("TunnelSkill.TripMemoryNote(server, c.tile);") && !cand.Contains("c.desc += TunnelSkill.TripMemoryNote(")
                && !tun.Contains("직선 거리로 어림") && !tsk.Contains("직선 거리로 어림")
                && !comb.Contains("rp.path.Count / AIBody.WalkSpeed")
                && exp.Split("float secs = plan.ConfirmedSeconds;").Length == 2 && !exp.Contains("plan.path.Count / WalkTilesPerSecond");
            bool whole = tun.Contains("public float EstimatedSeconds => AIMoveEstimate.Seconds(path.Count + (partial ? estRestTiles : 0) + fills.Count * (AIFillCross.FillCost - 1), totalHits);")
                && tun.Contains("public float ConfirmedSeconds => AIMoveEstimate.Seconds(path.Count + fills.Count * (AIFillCross.FillCost - 1), totalHits);");
            Program.Check(note.Contains("1분 전 (12,5)에서 멈춤 — 먼 목표 (200,0)까지") && note.Contains("(29,0)") && !note.Contains("멤버 공용") && other == "" && whole && wired,
                $"WT9′ a trip stopped by the stop rule is the member's own (TripStop; {note.Trim()}) — another member does not know it ('{other}'); TunnelSkill notes it, says it on the target's option (still offered) and lets it go when reached in one line each, AITripMemory gone; a far retreat / explore end says the whole trip's time (the first leg + the estimated rest: EstimatedSeconds); the rest is 'tiles across and up', not 'straight-line' ({wired})");
        }
        // ---------------------------------------------------------------- WT5 wiring (S4 / S5)
        {
            string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
            string tun = S("AITunnel.cs") + "\n" + S("AITunnel.Batch.cs") + "\n" + S("AITunnel.Job.cs"), tsk = S("AITunnelSkill.cs"), cand = S("AIBrain.Candidates.cs"), home = S("AIHomePath.cs"), flee = S("AICombatScriptSkill.Flee.cs"), dec = S("AIDecisions.cs"), prep = S("AIBrain.Preparation.cs");
            bool window = tun.Contains("batch.WinLo, batch.WinHi, Cost,") && tun.Contains("(batch.Start.x, batch.Start.y), batch.WinLo, batch.WinHi,") && tun.Contains("new AITunnelSearch.FindAvoidingEdgeJob((batch.Start.x, batch.Start.y), (target.x, target.y),\n                batch.WinLo, batch.WinHi,")
                && !tun.Contains("(int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), Cost") && !tsk.Contains("(int.MinValue, int.MinValue), (int.MaxValue, int.MaxValue), Cost") && tun.Contains("if (found == null && batch.WindowRadius > 0 && WindowLeg()) { phase = 11; break; }");   // farleg F0: the front scan stepped
            bool texts = !cand.Contains("plan?.FarNote()") && tsk.Contains("if (_openIsEnough && !plan.partial)") && prep.Contains("window={job.WindowR} far={job.FarPlans}") && !dec.Contains("\"window.off\"");
            bool worker = home.Contains("Run(AIPathLane.Combat, _combat, server, ref over);\n        Run(AIPathLane.Walk, _walk, server, ref over);\n        Run(AIPathLane.Background, _bg, server, ref over);")
                && tsk.Contains("if (!TryPlan(server, player, out plan, out string why)) return true;")                && tsk.Contains("if (!walkedOn && !TripLeg(server, player, plan)) return TripStop(server, player);") && tsk.Contains("MaybeAhead(server, player);")
                && flee.Contains("AIPrepBudget.Combat(AIBrain.PreparationBudgetMs)") && !flee.Contains("AITunnel.Plan(server, player, rp,");
            Program.Check(window && texts && worker,
                "WT5. wiring: the shared trees, the merged expansions and the single searches are bounded to the batch's window (no unbounded bounds left) and a far target gets WindowLeg; the dig options say FarNote; an open first leg is no open way; PREP window= far=; no window.off file (WindowOff only for the test tool); the path worker runs combat, walk, background in that order; the dig walk plans on it (TryPlan), takes legs through AITrip, measures ahead; the flight's last way is bounded by the combat share");
        }
        // ---------------------------------------------------------------- WT19 AllDrifted diagnosis, full-route drift guard, confirmed detour, and active-trip drift watch
        {
            // AllDrifted: candidates exist closer to target, but every candidate's path drifts past DriftTiles
            var open = new HashSet<(int, int)>();
            for (int x = -18; x <= 0; x++) open.Add((x, 0));
            for (int y = 0; y <= 18; y++) open.Add((-18, y));
            for (int x = -18; x <= 20; x++) open.Add((x, 18));
            for (int y = 0; y <= 18; y++) open.Add((20, y));
            var loD = AIWindowLeg.Lo((0, 0), AIWindowLeg.Radius);
            var hiD = AIWindowLeg.Hi((0, 0), AIWindowLeg.Radius);
            var find = new AITunnelSearch.FindJob((0, 0), (100, 0), loD, hiD, (x, y) => open.Contains((x, y)) ? 1 : -1);
            while (!find.Step(int.MaxValue)) { }
            var fj = new AIWindowLeg.FrontJob((0, 0), loD, hiD, (100, 0), find.TryDistance, find.ParentOf, null, (x, y) => AIWindowLeg.Block.Water);
            while (!fj.Step(int.MaxValue)) { }
            string words = AIWindowLeg.BlockWords(fj.Facts, 0, "", -1, fj.Result.AllDrifted);
            string seg = AIWindowLeg.SegWords(false, 100.0, 20.0, 120, fj.Result, fj.Facts);
            bool allDriftedOk = !fj.Result.Found && fj.Result.Candidates > 0 && fj.Result.AllDrifted
                && words.Contains("헤맴 상한(+16칸)") && !words.Contains("아직 못 본 땅") && seg.Contains("allDrifted=1");

            // JudgeFullRoute: within DriftTiles -> Accept; > DriftTiles with fog -> RejectFog; > DriftTiles with zero fog -> ConfirmedDetour; no active hint -> Accept
            var hint = new AILegHint { Best = 30.0 };
            var shortRoute = new List<(int x, int y)> { (1, 0), (2, 0), (30, 0) };
            var uTurnRoute = new List<(int x, int y)> { (-20, 0), (-20, 5), (30, 0) };   // distance from (-20,0) to (30,0) is 50 -> drift +20 > 16
            var vShort = AIWindowLeg.JudgeFullRoute(shortRoute, (30, 0), hint, (0, 0), 5, out double dShort);
            var vFog = AIWindowLeg.JudgeFullRoute(uTurnRoute, (30, 0), hint, (0, 0), 3, out double dFog);
            var vDetour = AIWindowLeg.JudgeFullRoute(uTurnRoute, (30, 0), hint, (0, 0), 0, out double dDetour);
            var vNoHint = AIWindowLeg.JudgeFullRoute(uTurnRoute, (30, 0), null, (0, 0), 5, out _);
            var vNanHint = AIWindowLeg.JudgeFullRoute(uTurnRoute, (30, 0), new AILegHint(), (0, 0), 5, out _);
            bool fullJudgeOk = vShort == AIWindowLeg.FullRouteVerdict.Accept && dShort <= AIWindowLeg.DriftTiles
                && vFog == AIWindowLeg.FullRouteVerdict.RejectFog && dFog > AIWindowLeg.DriftTiles
                && vDetour == AIWindowLeg.FullRouteVerdict.ConfirmedDetour && dDetour > AIWindowLeg.DriftTiles
                && vNoHint == AIWindowLeg.FullRouteVerdict.Accept && vNanHint == AIWindowLeg.FullRouteVerdict.Accept;

            // Active trip drift watch stays on when partial=false, including on an approved confirmed detour (bounded by ApprovedDrift)
            bool watchOk = AITrip.ShouldWatchDrift(true, true, true, false)
                && AITrip.ShouldWatchDrift(true, false, true, false)
                && AITrip.ShouldWatchDrift(true, false, true, true)
                && !AITrip.ShouldWatchDrift(true, false, false, false)
                && !AITrip.ShouldWatchDrift(false, false, true, false);

            // Trip stop reason matching
            var trp = new AITrip((100, 0));
            string noCloserMsg = trp.NoCloser((0, 0), "목표 쪽은 아직 못 본 땅(경계 4칸)");
            bool reasonOk = AITrip.IsTripStopReason(noCloserMsg) && !AITrip.IsTripStopReason("도구 부족") && !AITrip.IsTripStopReason("");

            // Wiring checks
            string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
            string job = S("AITunnel.Job.cs"), tsk = S("AITunnelSkill.cs");
            bool wired = job.Contains("if (found != null && batch.WindowRadius > 0 && CheckFullRouteDrift()) { phase = 11; break; }")
                && job.Contains("AIWindowLeg.JudgeFullRoute(")
                && job.Contains("plan.front.ConfirmedDetour = true;")
                && job.Contains("fj.Result.AllDrifted")
                && tsk.Contains("AITrip.ShouldWatchDrift(")
                && tsk.Contains("bool confirmed = _plan != null && !_plan.partial && _plan.front.ConfirmedDetour;")
                && tsk.Contains("if (_plan.front.ConfirmedDetour) return;");
            Program.Check(allDriftedOk && fullJudgeOk && watchOk && reasonOk && wired,
                $"WT19. AllDrifted diagnosis ({allDriftedOk}), JudgeFullRoute fog vs confirmed U-turn ({fullJudgeOk}), active-trip drift watch ({watchOk}), trip-stop reason ({reasonOk}), wiring ({wired})");
        }
        // ---------------------------------------------------------------- WT20 succeeded FindJob / FindAvoidingEdgeJob -> FrontJob (3 full-route drift branches)
        {
            var start20 = (0, 0);
            var target20 = (20, 0);
            var lo20 = AIWindowLeg.Lo(start20, AIWindowLeg.Radius);
            var hi20 = AIWindowLeg.Hi(start20, AIWindowLeg.Radius);
            var hint = new AILegHint { Best = 20.0 };

            // Helper: U-turn path from (0,0) -> (-20,0) -> (-20,10) -> (20,10) -> (20,0) (length 80, drift +20 > 16)
            HashSet<(int, int)> MakeUTurn()
            {
                var u = new HashSet<(int, int)>();
                for (int x = -20; x <= 0; x++) u.Add((x, 0));
                for (int y = 0; y <= 10; y++) u.Add((-20, y));
                for (int x = -20; x <= 20; x++) u.Add((x, 10));
                for (int y = 0; y <= 10; y++) u.Add((20, y));
                return u;
            }

            // (1) Fog ahead + eligible unseen gate, even when an internal non-unseen tile has a strictly lower score
            var open1 = MakeUTurn();
            for (int x = 0; x <= 12; x++) open1.Add((x, 0));
            open1.Add((11, 1)); open1.Add((11, -1));            // makes (11,0) an internal tier-0 tile (score 38, Unseen=false)
            for (int y = -5; y <= 0; y++) open1.Add((0, y));
            for (int x = 0; x <= 6; x++) open1.Add((x, -5));    // side branch ending at (6,-5) (score 68, next to fog (7,-5))
            var expensiveUnsettled = (12, 1);                   // pushed with cost > 80 so never popped before target
            var find1 = new AITunnelSearch.FindJob(start20, target20, lo20, hi20,
                (x, y) => (x, y) == expensiveUnsettled ? 200 : open1.Contains((x, y)) ? 1 : -1);
            while (!find1.Step(int.MaxValue)) { }
            bool settledApiOk = find1.Result != null
                && !find1.TryDistance(11, 0, out _)
                && find1.TrySettledDistance(11, 0, out long g11) && g11 == 11
                && find1.TrySettledDistance(6, -5, out long g6) && g6 == 11
                && !find1.TrySettledDistance(expensiveUnsettled.Item1, expensiveUnsettled.Item2, out _);
            var fj1 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20, find1.TrySettledDistance, find1.ParentOf, hint,
                (x, y) => (x, y) == (7, -5) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj1.Step(int.MaxValue)) { }
            var v1 = AIWindowLeg.JudgeFullRoute(find1.Result, target20, hint, start20, fj1.Facts.Unknown, out double d1);
            bool branch1Ok = settledApiOk
                && v1 == AIWindowLeg.FullRouteVerdict.RejectFog && d1 > AIWindowLeg.DriftTiles
                && fj1.Result.Settled > 0 && fj1.Facts.Unknown == 1
                && fj1.Result.Found && fj1.Result.Tile == (11, 0) && !fj1.Result.Unseen
                && fj1.Result.UnseenFound && fj1.Result.UnseenTile == (6, -5)
                && fj1.UnseenRoute != null && fj1.UnseenRoute.Count == 11 && fj1.UnseenRoute[fj1.UnseenRoute.Count - 1] == (6, -5)
                && fj1.Result.UnseenPlanDrift <= AIWindowLeg.DriftTiles;

            // (2) Fog ahead + NO eligible unseen gate -> RejectFog with UnseenFound=false (noCloser stop)
            var open2 = MakeUTurn();
            for (int x = 0; x <= 3; x++) open2.Add((x, 0));     // (3,0) is only 3 tiles closer (< ProgressMin=4), next to fog (4,0)
            var find2 = new AITunnelSearch.FindJob(start20, target20, lo20, hi20, (x, y) => open2.Contains((x, y)) ? 1 : -1);
            while (!find2.Step(int.MaxValue)) { }
            var fj2 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20, find2.TrySettledDistance, find2.ParentOf, hint,
                (x, y) => (x, y) == (4, 0) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj2.Step(int.MaxValue)) { }
            var v2 = AIWindowLeg.JudgeFullRoute(find2.Result, target20, hint, start20, fj2.Facts.Unknown, out _);
            bool branch2Ok = find2.Result != null && v2 == AIWindowLeg.FullRouteVerdict.RejectFog
                && fj2.Facts.Unknown == 1 && !fj2.Result.UnseenFound && fj2.UnseenRoute == null;

            // (3) 1-pass zero-fog -> ConfirmedDetour (also verifies unasked target neighbor (21,0) does not register as fog)
            var open3 = MakeUTurn();
            open3.Add((21, 0));
            var askedPass1 = new HashSet<(int, int)>();
            var find3 = new AITunnelSearch.FindJob(start20, target20, lo20, hi20,
                (x, y) => { askedPass1.Add((x, y)); return open3.Contains((x, y)) ? 1 : -1; });
            while (!find3.Step(int.MaxValue)) { }
            var fj3p1 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20,
                find3.TrySettledDistance, find3.ParentOf, hint,
                (x, y) => !askedPass1.Contains((x, y)) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj3p1.Step(int.MaxValue)) { }
            var v3p1 = AIWindowLeg.JudgeFullRoute(find3.Result, target20, hint, start20, fj3p1.Facts.Unknown, out double d3p1);
            bool p1Branch3Ok = find3.Result != null && fj3p1.Result.Settled > 0 && fj3p1.Facts.Unknown == 0
                && v3p1 == AIWindowLeg.FullRouteVerdict.ConfirmedDetour && d3p1 > AIWindowLeg.DriftTiles;

            // (4) 2-pass FindAvoidingEdgeJob: fog + unseen gate
            var edge1 = new AITunnelSearch.FindAvoidingEdgeJob(start20, target20, lo20, hi20,
                (x, y) => open1.Contains((x, y)) ? 1 : -1,
                (x, y) => (x, y) == (-1, 0));
            while (!edge1.Step(int.MaxValue)) { }
            var fj2p1 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20,
                edge1.SecondSearch.TrySettledDistance, edge1.SecondSearch.ParentOf, hint,
                (x, y) => (x, y) == (7, -5) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj2p1.Step(int.MaxValue)) { }
            var v2p1 = AIWindowLeg.JudgeFullRoute(edge1.Result, target20, hint, start20, fj2p1.Facts.Unknown, out double d2p1);
            bool p2Branch1Ok = edge1.UsedEdge && edge1.Passes == 2 && edge1.Result != null
                && v2p1 == AIWindowLeg.FullRouteVerdict.RejectFog && d2p1 > AIWindowLeg.DriftTiles
                && fj2p1.Facts.Unknown == 1 && fj2p1.Result.UnseenFound && fj2p1.Result.UnseenTile == (6, -5);

            // (5) 2-pass FindAvoidingEdgeJob: fog + no eligible unseen gate
            var edge2 = new AITunnelSearch.FindAvoidingEdgeJob(start20, target20, lo20, hi20,
                (x, y) => open2.Contains((x, y)) ? 1 : -1,
                (x, y) => (x, y) == (-1, 0));
            while (!edge2.Step(int.MaxValue)) { }
            var fj2p2 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20,
                edge2.SecondSearch.TrySettledDistance, edge2.SecondSearch.ParentOf, hint,
                (x, y) => (x, y) == (4, 0) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj2p2.Step(int.MaxValue)) { }
            var v2p2 = AIWindowLeg.JudgeFullRoute(edge2.Result, target20, hint, start20, fj2p2.Facts.Unknown, out _);
            bool p2Branch2Ok = edge2.UsedEdge && edge2.Passes == 2 && edge2.Result != null
                && v2p2 == AIWindowLeg.FullRouteVerdict.RejectFog && fj2p2.Facts.Unknown == 1
                && !fj2p2.Result.UnseenFound && fj2p2.UnseenRoute == null;

            // (6) 2-pass FindAvoidingEdgeJob: zero fog ahead -> ConfirmedDetour
            var askedPass2 = new HashSet<(int, int)>();
            var edgeJob = new AITunnelSearch.FindAvoidingEdgeJob(start20, target20, lo20, hi20,
                (x, y) => { askedPass2.Add((x, y)); return open3.Contains((x, y)) ? 1 : -1; },
                (x, y) => (x, y) == (-1, 0));
            while (!edgeJob.Step(int.MaxValue)) { }
            var fj3 = new AIWindowLeg.FrontJob(start20, lo20, hi20, target20,
                edgeJob.SecondSearch.TrySettledDistance, edgeJob.SecondSearch.ParentOf, hint,
                (x, y) => !askedPass2.Contains((x, y)) ? AIWindowLeg.Block.Unknown : AIWindowLeg.Block.Water, wantUnseen: true);
            while (!fj3.Step(int.MaxValue)) { }
            var v3 = AIWindowLeg.JudgeFullRoute(edgeJob.Result, target20, hint, start20, fj3.Facts.Unknown, out double d3);
            bool branch3Ok = edgeJob.UsedEdge && edgeJob.Passes == 2 && edgeJob.Result != null
                && fj3.Result.Settled > 0 && fj3.Facts.Unknown == 0
                && v3 == AIWindowLeg.FullRouteVerdict.ConfirmedDetour && d3 > AIWindowLeg.DriftTiles;

            string jobSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITunnel.Job.cs")).Replace("\r\n", "\n");
            bool jobWired = jobSrc.Contains("TrySettledDistance")
                && jobSrc.Contains("wantUnseen: true")
                && jobSrc.Contains("fj.Result.UnseenFound && fj.UnseenRoute != null && fj.UnseenRoute.Count > 0")
                && jobSrc.Contains("(legHint == null || double.IsNaN(legHint.Best))");

            Program.Check(branch1Ok && branch2Ok && p1Branch3Ok && p2Branch1Ok && p2Branch2Ok && branch3Ok && jobWired,
                $"WT20. succeeded search -> FrontJob 1p/2p 3-branch: p1({branch1Ok}/{branch2Ok}/{p1Branch3Ok}), p2({p2Branch1Ok}/{p2Branch2Ok}/{branch3Ok}), Job wiring ({jobWired})");
        }
        // ---------------------------------------------------------------- WT21 ConfirmedDetour drift/no-gain bounds, PlanWay legHint, ContinueLeg FillKind
        {
            // (1) ConfirmedDetour drift stops when exceeding ApprovedDrift (planDrift + margin), while allowing within it
            var td = new AITrip((30, 0));
            td.Leg((0, 0), (40, 0), false);
            td.ApproveDetour(20.0);   // ApprovedDrift = 24.0
            string withinCap = td.Moved((-23, 0), true, onConfirmedDetour: true);   // dist 53, drift 23 <= 24
            string overCap = td.Moved((-25, 0), true, onConfirmedDetour: true);     // dist 55, drift 25 > 24
            bool detourDriftOk = td.ApprovedDrift == 24.0 && withinCap == null
                && overCap != null && td.StopWhy == AITrip.StopKind.Drift && overCap.Contains("헤맴 상한 +24칸");

            // (1b) Approach-first U-turn route: RouteDrift uses running best so following the approved route completes without false Drift stop
            var utRoute = new List<(int x, int y)>();
            for (int x = 1; x <= 10; x++) utRoute.Add((x, 0));
            for (int x = 9; x >= -20; x--) utRoute.Add((x, 0));
            for (int y = 1; y <= 4; y++) utRoute.Add((-20, y));
            for (int x = -19; x <= 30; x++) utRoute.Add((x, 4));
            for (int y = 3; y >= 0; y--) utRoute.Add((30, y));
            var utHint = new AILegHint { Best = 30.0 };
            var utVerdict = AIWindowLeg.JudgeFullRoute(utRoute, (30, 0), utHint, (0, 0), 0, out double utDrift);
            var tUt = new AITrip((30, 0));
            tUt.Leg((0, 0), (40, 0), false);
            tUt.ApproveDetour(utDrift);
            string utStop = null;
            foreach (var stepTile in utRoute)
            {
                utStop = tUt.Moved(stepTile, true, onConfirmedDetour: true);
                if (utStop != null) break;
            }
            bool approachFirstUTurnOk = utVerdict == AIWindowLeg.FullRouteVerdict.ConfirmedDetour
                && utDrift > 30.0   // dist((-20,4),(30,0)) - best(20) = 50.16 - 20 = 30.16 (old fixed-best was only 20.16)
                && utStop == null;

            // (2) ConfirmedDetour 4-leg no-gain stop without Leg() calls
            var tng = new AITrip((100, 0));
            tng.Leg((0, 0), (40, 0), false);
            tng.ApproveDetour(20.0);
            string noGainStop = null;
            int py = 0, dir = 1;
            for (int step = 0; step < AITrip.LegTiles * (AITrip.NoGainLegs + 2) && noGainStop == null; step++)
            {
                py += dir;
                if (py == 10 || py == 0) dir = -dir;
                noGainStop = tng.Moved((0, py), true, onConfirmedDetour: true);
            }
            bool detourNoGainOk = noGainStop != null && tng.StopWhy == AITrip.StopKind.NoGain && tng.LegsNoGain == AITrip.NoGainLegs;

            // (3) In-window full route (non-detour) also stops after 4 no-gain legs via trackNoGain
            var tFull = new AITrip((100, 0));
            tFull.Leg((0, 0), (40, 0), false);
            string fullNoGainStop = null;
            py = 0; dir = 1;
            for (int step = 0; step < AITrip.LegTiles * (AITrip.NoGainLegs + 2) && fullNoGainStop == null; step++)
            {
                py += dir;
                if (py == 10 || py == 0) dir = -dir;
                fullNoGainStop = tFull.Moved((0, py), true, onConfirmedDetour: false, trackNoGain: true);
            }
            bool fullNoGainOk = fullNoGainStop != null && tFull.StopWhy == AITrip.StopKind.NoGain;

            // (4) FillKind discrimination + AITunnelSkill wiring (PlanWay legHint both calls, ContinueLeg FillThere, Tick trackNoGain)
            bool fillKindOk = AIFillCross.KindOf(true, 0, false) == FillKind.Water
                && AIFillCross.KindOf(true, AIFillCross.LavaTileset, false) == FillKind.Lava
                && AIFillCross.KindOf(false, 0, true) == FillKind.Pit
                && AIFillCross.KindOf(false, 0, false) == FillKind.None
                && AIMapWhy.FillKindFromWhy(AIMapWhy.Water) == FillKind.Water
                && AIMapWhy.FillKindFromWhy(AIMapWhy.Pit) == FillKind.Pit
                && AIMapWhy.FillKindFromWhy(AIMapWhy.Lava) == FillKind.Lava
                && AIMapWhy.FillKindFromWhy(AIMapWhy.Wall) == FillKind.None;

            string tskSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITunnelSkill.cs")).Replace("\r\n", "\n");
            int pwStart = tskSrc.IndexOf("private TunnelPlan PlanWay(", StringComparison.Ordinal);
            int pwEnd = tskSrc.IndexOf("private AIBodyPlans.Ticket _pending", StringComparison.Ordinal);
            string pwBody = pwStart > 0 && pwEnd > pwStart ? tskSrc.Substring(pwStart, pwEnd - pwStart) : "";
            int pwLegHints = pwBody.Split(new[] { "legHint: _trip?.Hint ?? _walkHint" }, StringSplitOptions.None).Length - 1;
            int clStart = tskSrc.IndexOf("private bool ContinueLeg(", StringComparison.Ordinal);
            int clEnd = tskSrc.IndexOf("private bool TripLeg(", StringComparison.Ordinal);
            string clBody = clStart > 0 && clEnd > clStart ? tskSrc.Substring(clStart, clEnd - clStart) : "";
            bool tskWired = pwLegHints == 2
                && clBody.Contains("FillThere(tr, pos, p.path[i], fk, fillOccupied)")
                && clBody.Contains("AIObjects.OccupiedInView(server, player)")
                && clBody.Contains("if (occupiedInView != null && occupiedInView.Contains(tile)) return false;")
                && clBody.Contains("!cell.Walkable && !cell.HasWall && !cell.HasRoot")
                && clBody.Contains("AIMapWhy.FillKindFromWhy(AITravel.MapWhy(tile)) == expected")
                && tskSrc.Contains("_lastFacts = plan.frontRun ? plan.frontFacts : default;")
                && tskSrc.Contains("_trip.ApproveDetour(plan.planDrift)")
                && tskSrc.Contains("_trip.Moved((st.x, st.y), watchDrift, confirmed, trackNoGain)");

            Program.Check(detourDriftOk && approachFirstUTurnOk && detourNoGainOk && fullNoGainOk && fillKindOk && tskWired,
                $"WT21. ConfirmedDetour drift bound ({detourDriftOk}), approach-first U-turn ({approachFirstUTurnOk}), detour 4-leg no-gain ({detourNoGainOk}), full-route 4-leg no-gain ({fullNoGainOk}), FillKind ({fillKindOk}), PlanWay/ContinueLeg/TripLeg wiring ({tskWired})");
        }
    }
}
