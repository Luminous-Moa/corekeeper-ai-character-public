// PB — breakable natural obstacles on a planned route (Core/AIPathBreak, 2026-11-08 "그것도 고치고": a big root in a corridor
// made "길 없음"). The tunnel planner prices a root / natural object like a wall; anything placed stays impassable.
using System;
using System.Collections.Generic;
using System.IO;

public static class PathBreakTests
{
    public static void Run()
    {
        // classification: natural root / destructible with health -> breakable; anything placed or used -> not
        Program.Check(AIPathBreak.NaturalBreakable(false, false, false, false, false, true, 30), "PB1. a natural root / destructible with health may be planned through");
        Program.Check(!AIPathBreak.NaturalBreakable(true, false, false, false, false, true, 30) && !AIPathBreak.NaturalBreakable(false, true, false, false, false, true, 30)
            && !AIPathBreak.NaturalBreakable(false, false, true, false, false, true, 30) && !AIPathBreak.NaturalBreakable(false, false, false, true, false, true, 30)
            && !AIPathBreak.NaturalBreakable(false, false, false, false, true, true, 30) && !AIPathBreak.NaturalBreakable(false, false, false, false, false, false, 30)
            && !AIPathBreak.NaturalBreakable(false, false, false, false, false, true, 0),
            "PB2. a placed object (PlaceablePrefab), a door, a gate, a station, a critter, a non-natural object or a dead one is never planned through");
        // cost like a wall: 1 + 2 x hits; not breakable with the planned damage -> -1
        Program.Check(AIPathBreak.Cost(true, 100, 0, 20) == 11 && AIPathBreak.Hits(true, 100, 0, 20) == 5 && AIPathBreak.Cost(true, 100, 25, 20) == -1 && AIPathBreak.Cost(false, 100, 0, 20) == -1,
            "PB3. a breakable obstacle costs like a wall (1 + 2 x hits), -1 when the damage cannot break it");
        // a 1-wide corridor (y = 0, x = 0..6) closed all round; a root at (3,0)
        Func<int, int, int> Corridor(int rootCost) => (x, y) => y != 0 || x < 0 || x > 6 ? -1 : x == 3 ? rootCost : 1;
        int rc = AIPathBreak.Cost(true, 100, 0, 20);
        var path = AITunnelSearch.Find((0, 0), (6, 0), (-1, -1), (7, 1), Corridor(rc));
        Program.Check(path != null && path.Contains((3, 0)) && path[path.Count - 1] == (6, 0), "PB4. a root in a 1-wide corridor: the plan goes through it (breaks it)");
        var none = AITunnelSearch.Find((0, 0), (6, 0), (-1, -1), (7, 1), Corridor(-1));
        Program.Check(none == null, "PB5. a placed object in the same corridor (cost -1): still no way");
        // wiring: the planner reads root tiles and natural objects; execution breaks them; the object reader keeps placed ones out
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string tun = File.ReadAllText(Path.Combine(scripts, "AITunnel.cs")) + "\n"
            + File.ReadAllText(Path.Combine(scripts, "AITunnel.Batch.cs")) + "\n"
            + File.ReadAllText(Path.Combine(scripts, "AITunnel.Job.cs"));
        string tunSkill = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AITunnelSkill.cs"));
        string obj = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIObjects.cs"));
        Program.Check(tun.Contains("f.Break = PathBreak.RootTile;") && tun.Contains("f.Break = PathBreak.Object;") && tun.Contains("value = batch.CostOf(f, damage);")
            && tun.Contains("int cost = batch.CostOf(f, plan.damage);") && tun.Contains("to.breaks[t] = (f.Break,")
            && tunSkill.Contains("bk.kind == PathBreak.RootTile ? (AISkill)new RootSkill(w.p) : new BreakSkill(bk.e)")
            && obj.Contains("AIPathBreak.NaturalBreakable(info != null && info.objectType == ObjectType.PlaceablePrefab, em.HasComponent<DoorCD>(e), em.HasComponent<GateCD>(e)"),
            "PB6. wiring: planner prices root tiles / natural objects, the route carries them, TunnelSkill breaks them (RootSkill / BreakSkill), placed objects are excluded");

        // 검수 F1 (2026-11-08): the retreat walks the open known route even when breaking a jar is shorter. A corridor y=0
        // x=0..6 with a jar at (3,0) (one hit: cost 3) and an open detour over y=1..2 (x=0..6, 2 tiles longer).
        Func<int, int, int> WithDetour(bool walkOnly) => (x, y) =>
        {
            if (x < 0 || x > 6 || y < 0 || y > 2) return -1;
            if (y == 0) return x == 3 ? (walkOnly ? -1 : AIPathBreak.Cost(true, 10, 0, 20)) : 1;
            if (y == 1) return x == 0 || x == 6 ? 1 : -1;
            return 1;
        };
        var dig = AITunnelSearch.Find((0, 0), (6, 0), (-1, -1), (7, 3), WithDetour(false));
        var walk = AITunnelSearch.Find((0, 0), (6, 0), (-1, -1), (7, 3), WithDetour(true));
        Program.Check(dig != null && dig.Contains((3, 0)) && walk != null && !walk.Contains((3, 0)) && walk.Count > dig.Count,
            $"PB7. a jar on the short way: the dig plan breaks it ({dig?.Count} tiles), the walk-only plan (open tiles only) takes the open detour ({walk?.Count} tiles)");
        string cand = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        string combat = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AICombat.cs"));
        string prep = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Preparation.cs"));
        Program.Check(tun.Contains("if (walkOnly) { if (visited.Add(t) && !f.Known) unknown++; return f.Solid || f.StaleOpen ? -1 : f.Cost; }")
            && combat.Contains("AITunnel.BeginBodyPlan(server, player, opos, _point, walkOnly: true)") && combat.Contains("if (plan != null && !plan.Open && _oldOpen?.Result != null) plan = _oldOpen.Result;")   /* crossfill 검수 I1: Open = walls 0 and fills 0 */   // 모드성능 S5: the walk-only plan on the path worker
            && cand.Contains("var rp = OpenPlanC(server, player, spawn, out string rwhy);") && cand.Contains("var homeRoute = rp != null && rp.ShutLeg ? HomeWayPlan(me, spawn) : null;") && cand.Contains("bool hasOpenPlan = TunnelPlan.WalkOpen(rp, false) && rp.Open && rp.path.Count > 0;")   /* crossfill2 F1: far leg on, a pocket's leg is no open way (merge-search crossfill C10); 검수5 I1: after its old edge leg (RetreatWalk) */
            && cand.Contains("var rp0 = TunnelPlan.RetreatWalk(OpenPlanC(server, player, rs.Point, out _), null);")
            && cand.Contains("if (openWay != null && !openWay.partial && openWay.Open) continue;")
            && cand.Contains("plan.Open || BreaksBesideOpenWay(server, player, t, plan)) continue;")   /* crossfill2: Open = walls 0 and fills 0 (off: as before) */
            && cand.Contains("BreaksBesideOpenWay(server, player, s, pl)) continue;")
            && prep.Contains("return PlanC(server, player, target, out why, walkOnly: true, callerFile: callerFile, callerLine: callerLine);"),
            "PB8. wiring (검수 F1): the planner has a walk-only mode; the retreat skill and the retreat option walk the open route; the enemy / item / object digs are not offered beside an open way (path-preparation-tests run OpenPlanC itself)");

        // 검수 작은 것 6: a 2x2 object's tiles share its break (a way through it crosses 2 tiles: about one break, not two)
        int one = AIPathBreak.ObjectTileCost(true, 100, 0, 20, 1), half = AIPathBreak.ObjectTileCost(true, 100, 0, 20, 2);
        Program.Check(one == AIPathBreak.Cost(true, 100, 0, 20) && one == 11 && half == 6 && 2 * half <= one + 1 && AIPathBreak.ObjectTileCost(true, 100, 25, 20, 2) == -1,
            $"PB9. object tile cost: one-tile object {one} (as a wall), each tile of a 2-wide object {half} (two tiles ~ one break), -1 when it cannot be broken");
        Program.Check(tun.Contains("if (b.kind == PathBreak.Object && b.e.Index == f.BreakIndex && b.e.Version == f.BreakVersion) return true;")
            && obj.Contains("span = span };"),
            "PB10. wiring: the route lists a multi-tile object once (its hits counted once); the object reader keeps its smaller side");
        // 검수 작은 것 7: objects are broken with the attack weapon (BreakSkill: WeaponSlotForAttack), walls with the pick
        Program.Check(AIPathBreak.ObjectDamage(25, 40, true) == 40 && AIPathBreak.ObjectDamage(25, 40, false) == 25 && AIPathBreak.ObjectDamage(25, 0, true) == 25
            && tun.Contains("int d = AIPathBreak.TileDamage(f.Break, damage, Damage, RootDamage, BreakDamage);") && tun.Contains("BreakDamage = PlannedBreakDamage(server, player, RootDamage, out BreakNote);")
            && tun.Contains("RootDamage = PlannedDamage(server, player, out _, out RootNote, wall: false);"),
            "PB11. a natural object's hits use the working melee weapon's damage (else the pick's mining damage); walls keep the mining damage, big roots the pick's (가방상자 실기결함 1: a beam weapon mines walls only)");
        // 검수 작은 것 9: a plant (a crop of the host or of this AI) is never broken on the way
        Program.Check(!AIPathBreak.NaturalBreakable(false, false, false, false, false, true, 30, true) && AIPathBreak.NaturalBreakable(false, false, false, false, false, true, 30, false)
            && obj.Contains("em.HasComponent<PlantCD>(e) || em.HasComponent<GrowingCD>(e)))"),
            "PB12. a plant (PlantCD / GrowingCD) with destructible health is not planned through");
        // 검수 작은 것 8: the walk options name roots and objects, not walls
        string bas = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBase.cs"));
        string places = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIPlaces.cs"));
        Program.Check(tun.Contains("var groups = new[] { (PathBreak.None, \"벽\"), (PathBreak.RootTile, \"뿌리\"), (PathBreak.Object, \"물체\") };")
            && bas.Contains(", 부술 {plan.BlockSummary()}") && places.Contains(", 부술 {plan.BlockSummary()}") && !bas.Contains("부술 벽 {plan.walls.Count}개") && !places.Contains("부술 벽 {plan.walls.Count}개"),
            "PB13. wording: walk options say '부술 벽 n개(..)·뿌리 n개(..)·물체 n개(..)' by kind (TunnelPlan.BlockSummary)");
    }
}
