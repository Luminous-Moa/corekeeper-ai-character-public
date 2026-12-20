using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// critterpass (2026-11-26, work/2026-11/2026-11-25-걷기불일치-고침 critter-investigate.md; 사용자 "그런 사소한 이유로 가던 길이 그냥 중단되면
// 결함"): Core/AICritterWalk — A: a critter's tile is open for walking when no solid leaf of its collider collides with a solid leaf of the
// player's (the real filters; fallback by the CritterCollider layer when the player's is not read); the footprint into the blocked tiles;
// C: a dig stopped by a critter-only tile waits and plans again, at most MaxRetries; and the wiring (AIObjects, AITunnel, AITravel).
public static class CritterPassTests
{
    static string S(string f) => File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", f)).Replace("\r\n", "\n");
    static AICritterWalk.Leaf L(uint b, uint c, bool solid = true, int g = 0) => new AICritterWalk.Leaf { BelongsTo = b, CollidesWith = c, Solid = solid, Group = g };

    // the game's layers (Pug.Base PhysicsLayerID): PlayerTrigger 2, PlayerCollider 4, EnemyTrigger 8, EnemyCollider 16, CritterCollider 0x8000;
    // AllBlocking 131935 (no CritterCollider). The live run's ShotStops lines: CritterWorm belongsTo=0x8000, YellowFirefly belongsTo=0x18
    const uint AllBlocking = 131935;

    public static void Run()
    {
        // CP1 FilterEnabled is Unity.Physics CollisionFilter.IsCollisionEnabled's rule: both ways a layer the other collides with; groups first
        Program.Check(AICritterWalk.FilterEnabled(L(4, 16), L(16, 4)) && !AICritterWalk.FilterEnabled(L(4, 16), L(16, 1)) && !AICritterWalk.FilterEnabled(L(4, 1), L(16, 4))
            && AICritterWalk.FilterEnabled(L(4, 0, true, 3), L(16, 0, true, 3)) && !AICritterWalk.FilterEnabled(L(4, 16, true, -2), L(16, 4, true, -2))
            && AICritterWalk.FilterEnabled(L(4, 16, true, 2), L(16, 4, true, 5)),
            "CP1. the filter rule: each belongs to a layer the other collides with; a shared positive group always, a shared negative group never");

        // CP2 opened when the filters say no collision: a crawling critter (CritterCollider layer) against a player whose collider does not
        // collide with that layer — walk=open, both filters in the line
        var player = new List<AICritterWalk.Leaf> { L(4, AllBlocking), L(2, 0xFFFFFFFF, false) };   // the body, and a trigger leaf that collides with all
        var worm = new List<AICritterWalk.Leaf> { L(0x8000, 0xFFFFFFFF) };
        var vw = AICritterWalk.Decide("CritterWorm", player, worm);
        Program.Check(vw.Open && !vw.Fallback && vw.Line.Contains("kind=CritterWorm walk=open") && vw.Line.Contains("belongsTo=0x4 collidesWith=0x2035F")
            && vw.Line.Contains("belongsTo=0x8000 collidesWith=0xFFFFFFFF") && vw.Line.Contains("(+1 trigger/none leaves)") && vw.Line.Contains("no leaf pair collides")
            && vw.Line.Contains("once per kind"),
            $"CP2. a critter whose leaves the player's solid leaves do not collide with: its tile open (the player's trigger leaf does not count) — {vw.Line}");

        // CP3 kept blocked when they collide: a firefly on EnemyTrigger|EnemyCollider that collides with the player layer, the player
        // colliding with enemies — blocked; the same firefly against a player that does not collide with enemies — open (data, no list)
        var firefly = new List<AICritterWalk.Leaf> { L(0x18, 0x5) };
        var vf = AICritterWalk.Decide("YellowFirefly", player, firefly);
        var vf2 = AICritterWalk.Decide("YellowFirefly", new List<AICritterWalk.Leaf> { L(4, 1) }, firefly);
        var vf3 = AICritterWalk.Decide("YellowFirefly", player, new List<AICritterWalk.Leaf> { L(0x18, 0x1) });   // it does not collide with the player
        Program.Check(!vf.Open && !vf.Fallback && vf.Line.Contains("walk=blocked") && vf.Line.Contains("a leaf pair collides") && vf2.Open && vf3.Open,
            $"CP3. a critter whose solid leaf collides with the player's both ways stays blocked ({vf.Line}); open when either side's filter leaves the other out ({vf2.Open}, {vf3.Open})");

        // CP4 a critter with no solid leaf (trigger / none only) is open; a compound critter with one solid colliding leaf is blocked
        var vt = AICritterWalk.Decide("CritterX", player, new List<AICritterWalk.Leaf> { L(16, 0xFFFFFFFF, false) });
        var vc = AICritterWalk.Decide("CritterY", player, new List<AICritterWalk.Leaf> { L(0x8000, 0xFFFFFFFF), L(16, 4) });
        Program.Check(vt.Open && !vt.Fallback && vt.Line.Contains("no leaf answers contacts") && !vc.Open,
            $"CP4. no solid leaf: open ({vt.Line}); a compound with one colliding solid leaf: blocked ({vc.Open})");

        // CP5 the real IsCollisionEnabled is what decides (the game passes it): the delegate is used for every pair
        int calls = 0;
        var vd = AICritterWalk.Decide("CritterWorm", player, worm, (a, b) => { calls++; return true; });
        Program.Check(!vd.Open && calls == 1, $"CP5. the collision rule passed in decides (pairs of solid leaves only: {calls})");

        // CP6 fallback: the player's filter not read (null, or no solid leaf) — CritterCollider-layer critters open, others blocked as before;
        // the critter not read — blocked; each says fallback (read again later, not kept)
        var fw = AICritterWalk.Decide("CritterWorm", null, worm);
        var ff = AICritterWalk.Decide("YellowFirefly", null, firefly);
        var fn = AICritterWalk.Decide("CritterWorm", new List<AICritterWalk.Leaf> { L(2, 0xFFFFFFFF, false) }, worm);
        var fm = AICritterWalk.Decide("CritterZ", null, new List<AICritterWalk.Leaf> { L(0x8010, 0xFFFFFFFF) });
        var fc = AICritterWalk.Decide("CritterWorm", player, null);
        Program.Check(fw.Open && fw.Fallback && fw.Line.Contains("fallback: the player's collider filter not read") && fw.Line.Contains("CritterCollider-layer (0x8000) critters open, others blocked as before")
            && !ff.Open && ff.Fallback && ff.Line.Contains("walk=blocked") && fn.Open && fn.Fallback && fn.Line.Contains("(no leaf answers contacts)")
            && !fm.Open && !fc.Open && fc.Fallback && fc.Line.Contains("the critter's collider not read"),
            $"CP6. fallback: worm open ({fw.Line}), firefly blocked ({ff.Line}), a layer beside CritterCollider blocked, the critter not read blocked");

        // CP7 the footprint (AIObjects.Compute's loop): an open critter's tile is named, not blocked; a blocked critter's is both; a solid
        // object over a critter's tile blocks and names it (no longer critter-only); a critter after a solid object marks nothing
        {
            var res = new HashSet<int2>(); var crit = new HashSet<int2>(); var solid = new HashSet<int2>(); var what = new Dictionary<int2, string>();
            AICritterWalk.Footprint(new int2(60, -33), new int2(1, 1), true, true, "YellowFirefly", res, crit, solid, what);
            bool openNamed = !res.Contains(new int2(60, -33)) && crit.Contains(new int2(60, -33)) && what[new int2(60, -33)] == "YellowFirefly";
            AICritterWalk.Footprint(new int2(61, -33), new int2(1, 1), true, false, "YellowFirefly", res, crit, solid, what);
            bool blockedNamed = res.Contains(new int2(61, -33)) && crit.Contains(new int2(61, -33));
            AICritterWalk.Footprint(new int2(60, -33), new int2(2, 1), false, false, "SlimeBossStatue", res, crit, solid, what);   // over both
            bool solidWins = res.Contains(new int2(60, -33)) && res.Contains(new int2(61, -33)) && !crit.Contains(new int2(60, -33)) && !crit.Contains(new int2(61, -33)) && what[new int2(60, -33)] == "SlimeBossStatue";
            AICritterWalk.Footprint(new int2(60, -33), new int2(1, 1), true, true, "CritterWorm", res, crit, solid, what);
            bool afterSolid = res.Contains(new int2(60, -33)) && !crit.Contains(new int2(60, -33)) && what[new int2(60, -33)] == "SlimeBossStatue";
            Program.Check(openNamed && blockedNamed && solidWins && afterSolid,
                $"CP7. footprint: open critter named not blocked ({openNamed}), blocked critter both ({blockedNamed}), a solid object over them blocks and names ({solidWins}), a critter after it marks nothing ({afterSolid})");
        }

        // CP8 non-critter blocks unchanged: random objects (sizes, overlaps, critters kept blocked) give the same sets as ec013579's loop
        {
            var rnd = new System.Random(26);
            bool same = true; int runs = 0;
            for (int run = 0; run < 200; run++)
            {
                var (r1, c1, s1, w1) = (new HashSet<int2>(), new HashSet<int2>(), new HashSet<int2>(), new Dictionary<int2, int>());
                var (r2, c2, s2, w2) = (new HashSet<int2>(), new HashSet<int2>(), new HashSet<int2>(), new Dictionary<int2, int>());
                for (int o = 0; o < 12; o++)
                {
                    var b = new int2(rnd.Next(0, 6), rnd.Next(0, 6)); var sz = new int2(rnd.Next(1, 4), rnd.Next(1, 4)); bool critter = rnd.Next(3) == 0; int id = rnd.Next(1, 50);
                    AICritterWalk.Footprint(b, sz, critter, false, id, r1, c1, s1, w1);
                    OldLoop(b, sz, critter, id, r2, c2, s2, w2);
                }
                same &= r1.SetEquals(r2) && c1.SetEquals(c2) && s1.SetEquals(s2) && w1.Count == w2.Count;
                foreach (var kv in w2) same &= w1.TryGetValue(kv.Key, out int v) && v == kv.Value;
                runs++;
            }
            Program.Check(same && runs == 200, $"CP8. objects and critters that collide: the blocked tiles, critter-only tiles and names are ec013579's ({runs} random scenes)");
        }

        // CP9 C, the retry rule: a tile not held only by a critter ends the dig as before (nothing counted); a critter-only tile: waited and
        // planned again, MaxRetries times a dig, then Spent (ends as before)
        {
            var r = new AICritterWalk.Retry();
            var o0 = r.Take(false, 10f);
            var o1 = r.Take(true, 10f); bool w1 = r.Waiting(10.5f) && !r.Waiting(10f + AICritterWalk.WaitSeconds);
            var o2 = r.Take(true, 12f); var o3 = r.Take(true, 14f); var o4 = r.Take(true, 16f); var o5 = r.Take(false, 17f);
            Program.Check(o0 == AICritterWalk.Outcome.NotCritter && o1 == AICritterWalk.Outcome.Retry && w1 && o2 == AICritterWalk.Outcome.Retry && o3 == AICritterWalk.Outcome.Retry
                && o4 == AICritterWalk.Outcome.Spent && o5 == AICritterWalk.Outcome.NotCritter && r.Count == 3 && r.Spent && !r.Waiting(16f)
                && AICritterWalk.MaxRetries == 3 && AICritterWalk.WaitSeconds >= 0.5f && AICritterWalk.WaitSeconds <= 1f,
                $"CP9. retry: not a critter {o0}; critter {o1}, {o2}, {o3}, then {o4} (cap {AICritterWalk.MaxRetries}, wait {AICritterWalk.WaitSeconds}s)");
            string rl = AICritterWalk.RetryLine(4, "the walk found no way", 60, -33, "object YellowFirefly (critter)", 1);
            string sl = AICritterWalk.SpentLine(4, "plan/walk mismatch", 60, -33, "object YellowFirefly (critter)");
            Program.Check(rl == "SKILL 파들어가기: step 4: critter retry 1/3 — the walk found no way at (60,-33), held only by a critter (object YellowFirefly (critter)); the plan and the next leg dropped, planned again in 0.75s"
                && sl == "SKILL 파들어가기: step 4: critter retries spent (3/3) — plan/walk mismatch at (60,-33), held only by a critter (object YellowFirefly (critter)); the dig ends as before",
                $"CP9. the lines: {rl} / {sl}");
        }

        // CP10 wiring. A: Compute opens a critter's tiles by CritterOpen (per kind, the real IsCollisionEnabled over the leaves of both
        // colliders; one line a kind, a fallback said once and read again later) through the Core footprint; the travel map writes a tile
        // walkable when it is not in the blocked tiles (so an opened critter's tile is saved walkable). C: WalkMismatch and a walk's "no way"
        // go through CritterRetry first; CritterRetry drops the plan, the next leg and the pending plan; Tick waits; CritterHeld is a blocked,
        // critter-only tile over walkable ground
        {
            string obj = S("AIObjects.cs"), tun = S("AITunnelSkill.cs"), trv = S("AITravel.cs");
            bool a = obj.Contains("bool critterOpen = critter && CritterOpen(em, player, e, od.objectID);")
                && obj.Contains("AICritterWalk.Footprint(baseT, size, critter, critterOpen, od.objectID, res, critters, solid, what);")
                && !obj.Contains("res.Add(tt); if (critter)")
                && obj.Contains("(a, b) => Unity.Physics.CollisionFilter.IsCollisionEnabled(Filter(a), Filter(b))")
                && obj.Contains("pc.Value.Value.GetLeaves(ref keys);") && obj.Contains("var f = pc.Value.Value.GetCollisionFilter(key);") && obj.Contains("var r = pc.Value.Value.GetCollisionResponse(key);")
                && obj.Contains("v = AICritterWalk.Decide(kind.ToString(), Leaves(em, player), Leaves(em, e),")
                && obj.Contains("if (_critterOpenKind.TryGetValue(kind, out var k) && (!k.fallback || now < k.until)) return k.open;")
                && obj.Contains("if (!v.Fallback || _critterFallbackSaid.Add(kind)) AIPlayerSpikeMod.Log(v.Line);");
            int obs0 = trv.IndexOf("internal static void ObserveView(", StringComparison.Ordinal);
            int obs1 = obs0 >= 0 ? trv.IndexOf("private static void Save(State s)", obs0, StringComparison.Ordinal) : -1;
            string obs = obs0 >= 0 && obs1 > obs0 ? trv.Substring(obs0, obs1 - obs0) : "";
            bool map = obs.Contains("var tr = new AITileReader(server); var objects = AIObjects.BlockedStaticInView(server, player);")
                && !obs.Contains("AIObjects.BlockedInView(")
                && obs.Contains("bool blockedObj = objects.Contains(p) && !AIEdge.IsWalkDoorTile(p) && !AIObjects.CritterOnly(player, p);")
                && obs.Contains("bool walk = cell.Walkable && !blockedObj;");
            int wm = tun.IndexOf("private bool WalkMismatch(World server, Entity player, int2 at, float now)\n    {\n        if (CritterRetry(server, player, now, \"plan/walk mismatch\", at)) return true;", StringComparison.Ordinal);
            bool callsOk = wm > 0 && tun.Contains("if (reach < 0) return WalkMismatch(server, player, plan.path[0], now);")
                && tun.Contains("return WalkMismatch(server, player, plan.path[reach + 1], now);") && tun.Split("WalkMismatch(server, player, ").Length == 3
                && tun.Contains("if (blockedAt.HasValue && CritterRetry(server, player, now, \"the walk found no way\", blockedAt.Value)) return true;");
            // (fardest 검수 사소 8: the critter's and the object's retries share one body, Retried)
            bool retry = tun.Contains("return Retried(player, _critterRetry, CritterHeld(server, player, t, ob), now, t, ob,\n            (what, n) => AICritterWalk.RetryLine(_steps, where, t.x, t.y, what, n), what => AICritterWalk.SpentLine(_steps, where, t.x, t.y, what),")
                && tun.Contains("var o = r.Take(held, now);\n        if (o == AICritterWalk.Outcome.NotCritter) return false;")
                && tun.Contains("if (o == AICritterWalk.Outcome.Spent) { AIPlayerSpikeMod.Log(spentLine(what)); return false; }")
                && tun.Contains("AIPlayerSpikeMod.Log(retryLine(what, r.Count));")
                && tun.Contains("_plan = null; _lastWalkDone = false;\n        DropTicket(ref _ahead, _aheadAsk0); DropTicket(ref _pending, _pendingAsk0);\n        return true;")
                && tun.Contains("try { return ob != null && ob.Contains(t) && AIObjects.CritterOnly(player, t) && new AITileReader(server).Walkable(t); }")
                && tun.Contains("if (!HasRunningStep && _critterRetry.Waiting(now)) return BodyInput.Idle;")
                && tun.Contains("private readonly AICritterWalk.Retry _critterRetry = new AICritterWalk.Retry();");
            // the retry is no AIBrain.ForgetPlan (the target's plan is kept: the dig goes on)
            int cr = tun.IndexOf("private bool CritterRetry(", StringComparison.Ordinal), ch = tun.IndexOf("private static bool CritterHeld(", StringComparison.Ordinal);   // (Retried and ObjectRetry lie between: neither may forget or finish)
            bool keeps = cr > 0 && ch > cr && !tun.Substring(cr, ch - cr).Contains("ForgetPlan") && !tun.Substring(cr, ch - cr).Contains("Finish(");
            Program.Check(a && map && callsOk && retry && keeps,
                $"CP10. wiring: A in Compute by the real filters, once a kind ({a}); the travel map saves a tile not blocked as walkable ({map}); C on the mismatch and on a walk's no way ({callsOk}), the retry drops the plan / next leg and waits ({retry}), keeps the target's plan and does not finish ({keeps})");
        }
    }

    // ec013579 AIObjects.Compute's footprint loop, as it was (CP8)
    static void OldLoop<T>(int2 baseT, int2 size, bool critter, T id, HashSet<int2> res, HashSet<int2> critters, HashSet<int2> solid, Dictionary<int2, T> what)
    {
        for (int x = 0; x < size.x; x++) for (int y = 0; y < size.y; y++) { var tt = baseT + new int2(x, y); res.Add(tt); if (critter) { if (!solid.Contains(tt)) { critters.Add(tt); if (!what.ContainsKey(tt)) what[tt] = id; } } else { solid.Add(tt); critters.Remove(tt); what[tt] = id; } }
    }
}
