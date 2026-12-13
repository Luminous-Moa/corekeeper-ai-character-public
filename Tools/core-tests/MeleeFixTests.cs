// 전투-근접결함 (user decisions 2026-11-10 "f2 가", "나머지는 권고대로"; session 코어키퍼-AI-캐릭터,
// work/2026-11/2026-11-10-전투근접결함/agreement.md): F1 keep-away pick, F2 wall-breaker hold, F3 option facts.
using System;
using System.Collections.Generic;
using System.IO;

public static class MeleeFixTests
{
    static Func<int, int, bool> Box(int x0, int y0, int x1, int y1, HashSet<(int, int)> walls = null)
        => (x, y) => x >= x0 && x <= x1 && y >= y0 && y <= y1 && (walls == null || !walls.Contains((x, y)));

    // the tiles x -40..-20, y 31 (first row) .. 20 of scene req 575 (melee live run t1695.3), '.' walkable ('@' the AI)
    static readonly string[] T1695Rows = {
        ".........####..######",
        "...#.....###..#######",
        ".......#..##...######",
        ".........###.#.####..",
        "......########.##....",
        "..#####@.............",
        "#####................",
        "####..#.....##...#...",
        "##########.###.#.####",
        "#####.#...###....####",
        "#####.#######.....#..",
        ".############........" };
    static Func<int, int, bool> Grid(string[] rows, int x0, int yTop)
        => (x, y) => { int r = yTop - y, c = x - x0; return r >= 0 && r < rows.Length && c >= 0 && c < rows[r].Length && rows[r][c] != '#'; };

    public static void Run()
    {
        // ---- F1: the melee live run t1695.3 — the real tiles of scene req 575 (evidence-melee scenes, tile rev 211; walkable as
        // the 11-10 simulation's replica: '#' = wall / root / unknown). The AI at (-33,26): (-34,26) and (-33,27) dirt walls,
        // (-34,24) a wood root; the Caveling 1.8 tiles east at (-31.2,25.8). The old score picked (-26,26) on its far side.
        var open = Grid(T1695Rows, -40, 31);
        var cav = new List<KeepAwayFoe> { new KeepAwayFoe(-31.2f, 25.8f, AIKeepAwayPick.ZoneRadius(true, 1.5f, 0f)) };
        Program.Check(!open(-34, 26) && !open(-33, 27) && !open(-34, 24) && open(-34, 25) && open(-33, 25) && open(-26, 26), "MF0. the scene grid: (-34,26)/(-33,27) walls, (-34,24) root, (-34,25)/(-33,25)/(-26,26) open");
        bool ok = AIKeepAwayPick.Pick((-33, 26), -32.97f, 26.12f, open, cav, 5f, out var to, out float gain);
        Program.Check(!ok, $"MF1. the real t1695 spot: every way out passes the Caveling's zone ((-33,25) and (-32,26) are in it), so no keep-away — not (-34,25) and not (-26,26) (got {(ok ? $"({to.x},{to.y})" : "none")})");
        // the same tiles with the old rule (no zone): the far side wins — the live defect
        // (the live pick was (-26,26); this replica has no objects-in-view / visibility, so the old rule's tile here differs —
        // what matters is that its way leads through the Caveling's zone)
        bool oldOk = AIKeepAwayPick.Pick((-33, 26), -32.97f, 26.12f, open, new List<KeepAwayFoe> { new KeepAwayFoe(-31.2f, 25.8f, 0f) }, 5f, out var oldTo, out _, out var oldWay);
        Program.Check(oldOk && AIKeepAwayPick.PathCrossesZone(oldWay, 1, cav), $"MF2. without the zone (the old rule) a tile is picked ({oldTo.x},{oldTo.y}) whose way passes the Caveling's zone — the case MF1 removes");
        // the 2-wide passage variant (no wall north of the AI): the near tile (-34,25) is reachable around the zone
        var passage = Box(-34, 25, -20, 26);
        Program.Check(AIKeepAwayPick.Pick((-33, 26), -32.97f, 26.12f, passage, cav, 5f, out var tp, out _) && tp == (-34, 25), $"MF1b. a passage where the west tile is reachable without the zone: (-34,25) ({tp.x},{tp.y})");
        // every reachable tile avoids the zone, the start tile excepted
        var reach = AIKeepAwayPick.Reachable((-33, 26), open, cav);
        bool none = true; foreach (var kv in reach) if (kv.Key != (-33, 26) && AIKeepAwayPick.InZone(kv.Key.x, kv.Key.y, cav)) none = false;
        Program.Check(none, "MF3. the walk never enters an enemy's attack zone (reach + body margin)");

        // open ground, the enemy east: a tile to the west (away) is picked
        var field = Box(-20, -20, 20, 20);
        var e1 = new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, AIKeepAwayPick.ZoneRadius(true, 1.5f, 0f)) };
        Program.Check(AIKeepAwayPick.Pick((0, 0), 0f, 0f, field, e1, 5f, out var t1, out float g1) && t1.x < 0 && g1 > 0.5f,
            $"MF4. open ground: the tile is away from the enemy ({t1.x},{t1.y}), gain {g1:F1}");
        // a corridor (1 tile wide, x from -10 to 10 at y = 0) with the enemy at x = 2: only the west part is reachable
        var corridor = Box(-10, 0, 10, 0);
        Program.Check(AIKeepAwayPick.Pick((0, 0), 0f, 0f, corridor, e1, 5f, out var t2, out _) && t2.x < 0,
            $"MF5. corridor: the tile is on the AI's side of the enemy ({t2.x},{t2.y})");
        // a dead end: walls on three sides, the enemy at the only way out — no tile, the keep-away ends
        var deadEnd = Box(0, 0, 4, 0);
        var atMouth = new List<KeepAwayFoe> { new KeepAwayFoe(1.2f, 0f, AIKeepAwayPick.ZoneRadius(true, 1.5f, 0f)) };
        Program.Check(!AIKeepAwayPick.Pick((0, 0), 0f, 0f, deadEnd, atMouth, 5f, out _, out _), "MF6. no tile that does not pass the enemy: no keep-away (it ends, the model chooses again)");
        Program.Check(AIKeepAwayPick.NoTileReason.Contains("적 옆을 지나야"), "MF6b. the end says why");
        // the option's tile is kept while valid; a stale one (now behind the enemy) is replaced
        Program.Check(AIKeepAwayPick.Pick((0, 0), 0f, 0f, field, e1, 5f, out var t3, out _, (-3, 1)) && t3 == (-3, 1),
            "MF7. the option's tile, still reachable and farther, is the start's tile (the option says where the body goes)");
        Program.Check(AIKeepAwayPick.Pick((0, 0), 0f, 0f, field, e1, 5f, out var t4, out _, (5, 0)) && t4 != (5, 0),
            "MF8. the option's tile now past the enemy is not used: a valid tile is picked again");
        // zone radius
        Program.Check(Math.Abs(AIKeepAwayPick.ZoneRadius(true, 1.5f, 0f) - 2.0f) < 1e-4 && Math.Abs(AIKeepAwayPick.ZoneRadius(false, 12f, 0f) - 2.0f) < 1e-4
            && Math.Abs(AIKeepAwayPick.ZoneRadius(true, 9f, 0f) - 3.5f) < 1e-4 && Math.Abs(AIKeepAwayPick.ZoneRadius(false, 0f, 2.2f) - 2.7f) < 1e-4,
            "MF9. zone: melee range (Caveling 1.5 → 2.0), a shooter's range is not a zone (default 1.5), clamped at 3, touch radius");

        // heading words: one phrase for the options and the running walks (review 고칠 것 3, the options' Toward form)
        var one1 = new List<(float x, float y)> { (2f, 0f) };
        Program.Check(AIHeading.Toward(0, 0, -3, 0, one1) == " 가는 쪽: 적(동쪽) 반대쪽으로 감." && AIHeading.Toward(0, 0, 4, 0, one1) == " 가는 쪽: 적(동쪽) 쪽으로 감."
            && AIHeading.Toward(0, 0, 0, 3, one1) == " 가는 쪽: 적(동쪽)의 옆쪽(북쪽)." && AIHeading.Toward(0, 0, 0.2f, 0, one1) == "" && AIHeading.Toward(0, 0, -3, 0, new List<(float x, float y)>()) == "",
            "MF10. heading: away / toward / side / too short / no enemy in the fight — no '적 기준 적 쪽' doubling");
        Program.Check(AIHeading.Toward(0, 0, 0, 3, new List<(float x, float y)> { (3f, 0f), (-3f, 0f) }).Contains("적들이 여러 쪽에 있음"),
            "MF11. enemies on two sides use the multi-direction heading");

        // ---- F2 taken out (user decision 2026-11-10 "그러면 그냥 기존대로 하자. 생각해보면 벽을 미친듯이 파서 없애고 나한테 오는
        // 경우는 거의 드물어."): no wall-breaker hold — the threat and end rules are the official 14608e24 ones
        string reachSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.Reach.cs"));
        Program.Check(!reachSrc.Contains("WallBreakerHold") && !reachSrc.Contains("HoldWhy") && !reachSrc.Contains("heldOnly")
            && reachSrc.Contains("if (dist > range && !keepingGuard) return null;")
            && !File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.cs")).Contains("heldOnly"),
            "MF12. no wall-breaker hold in the threat assessment (the official rule, F2 taken out)");
        // a foe after this AI 6.9 tiles behind a wall (no known way, no hit across): no threat, so the mode ends by the 3 s rule
        bool on = false; float last = 0f;
        AICombatMode.Step(ref on, ref last, true, false, 0f, false);
        bool behindWall = AIBaseGuard.IsCombatThreat(new EnemyReach { known = false }, 6.9f, 8f, false, true);
        AICombatMode.Step(ref on, ref last, behindWall, false, 1f, false);
        var ev = AICombatMode.Step(ref on, ref last, behindWall, false, 3.5f, false);
        Program.Check(!behindWall && !on && ev == CombatModeEvent.Exited, "MF13. the t1030.8 case stays as the official rule: not a threat behind the wall, the mode ends after 3 s");

        // ---- F3: option facts
        // F3b (F4/F5 optimization sim): the one-hit sentence says the result, the record in brackets, no "셈하지 않음"
        string one = AITakenFacts.Words(2, 1f, 103, 100, out int h);
        Program.Check(h == -1 && one == " 이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상), 내 체력 지금 100"
            && !one.Contains("모름") && !one.Contains("셈하지 않음"),
            $"MF22. a one-hit down with few observations: the result sentence, no '피해량 모름' next to it ('{one}')");
        string oneMany = AITakenFacts.Words(4, 95f, 103, 100, out int hm);
        Program.Check(hm == -1 && oneMany.Contains("한 번에 103 이상, 맞고 버틴 관찰 4번 평균 약 95/번)") && !oneMany.Contains("셈하지 않음"),
            $"MF23. enough observations: the average inside the brackets' end, no hits-until-down ('{oneMany}')");
        string sh = AITakenFacts.Short(true, 2, 1f, 103);
        Program.Check(sh == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상)." && AITakenFacts.Short(true, 2, 1f).Contains("아직 적게 봄"),
            $"MF24. the short form ('{sh}'); without a one-hit down it is unchanged");

        // ---- wiring (source reads)
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string combat = File.ReadAllText(Path.Combine(dir, "AICombat.cs")), actions = File.ReadAllText(Path.Combine(dir, "AIActions.cs"));
        string edge = File.ReadAllText(Path.Combine(dir, "AIEdge.Reach.cs"));
        string loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.Build.cs"));
        Program.Check(combat.Contains("AIKeepAwayPick.Pick(") && combat.Contains("PickTile(server, player, _minDist, out _to, out float gain, out _way, _offered)") && actions.Contains("new KeepAwaySkill(5f, 3f, c.tile)"),
            "MF27. the keep-away skill and its option use the new pick; the start keeps the option's tile and its way");
        Program.Check(loop.Contains("return AIHeading.Toward(o.pos.x, o.pos.z, target.x, target.y, fight);") && loop.Contains("string h = Heading(o, (float2)target);"),
            "MF28. retreat heading uses AIHeading.Toward");
        Program.Check(!edge.Contains("WallBreakerHold") && !edge.Contains("heldOnly") && !edge.Contains("HoldWhy") && edge.Contains("if (!t && GuardThreat(server, player, e, id, pos, dist, r)) { comes = AIBaseGuard.GuardComes(r); return true; }"),
            "MF29. the threat assessment is the official one (no hold path, F2 taken out)");
        Program.Check(loop.Contains("AITakenFacts.Short(known, n, per, lethal, LethalCtxOf(enemy, defNow, maxNow))")
            && File.ReadAllText(Path.Combine(dir, "AIBrain.Candidates.Combat.cs")).Contains("TakenNote(e.id, AIVitals.Defense(server, player), o.maxHealth)"),
            "MF30. the keep-away choice records one-hit risk with current defense and health");

        // ---- review fixes (2026-11-10 independent review of 4c6575f8)
        // fix 4: the keep-away walk is the BFS way (zone-free), checked again while walking
        Program.Check(AIKeepAwayPick.Pick((0, 0), 0f, 0f, Box(-20, -20, 20, 20), new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, 2f) }, 5f, out var pt, out _, out var way)
            && way != null && way[0] == (0, 0) && way[way.Count - 1] == pt && Steps4(way) && !AIKeepAwayPick.PathCrossesZone(way, 1, new List<KeepAwayFoe> { new KeepAwayFoe(2f, 0f, 2f) }),
            "MF37. the pick gives the zone-free way it chose (start → tile, 4-neighbour steps)");
        var lway = new List<(int x, int y)> { (0, 0), (-1, 0), (-2, 0), (-3, 0), (-3, 1), (-3, 2) };
        Program.Check(AIKeepAwayPick.PathCrossesZone(lway, 1, new List<KeepAwayFoe> { new KeepAwayFoe(-3f, 1.5f, 2f) }) && !AIKeepAwayPick.PathCrossesZone(lway, 4, new List<KeepAwayFoe> { new KeepAwayFoe(-1f, -2f, 1.5f) })
            && !AIKeepAwayPick.PathCrossesZone(null, 0, new List<KeepAwayFoe>()),
            "MF38. an enemy that came onto the rest of the way: crossing; one beside the part already walked: not");
        Program.Check(AIKeepAwayPick.NextWaypoint(6, 0) == 2 && AIKeepAwayPick.NextWaypoint(6, 4) == 5, "MF39. the body walks the way in hops of two tiles, the end at most");
        Program.Check(combat.Contains("crossed = AIKeepAwayPick.PathCrossesZone(_way, _wayIdx + 1, Foes(server, player));") && combat.Contains("_walk.Start(server, player, new int2(_way[hop].x, _way[hop].y)")
            && combat.Contains("AIEnemyTell.ZoneRadius(em, e, id)") && !combat.Contains("var t = AIEnemyTell.Read(server, player, e);"),
            "MF40. the skill walks the way by hops, re-checks the zones every 0.25 s (re-pick or end), and reads only kind/reach for the zones (fix 8)");
        // re-review 1: a navigator restart only per hop, not per tile
        int starts = 0, hopNow = -1;
        for (int idx = 0; idx < 8; idx++) { int hp = AIKeepAwayPick.HopFor(8, idx, hopNow); if (hp != hopNow) { starts++; hopNow = hp; } }
        Program.Check(starts == 4 && AIKeepAwayPick.HopFor(8, 1, 2) == 2 && AIKeepAwayPick.HopFor(8, 2, 2) == 4 && AIKeepAwayPick.HopFor(8, 0, -1) == 2 && AIKeepAwayPick.HopFor(8, 7, 7) == 7,
            $"MF50. walking 8 tiles one by one starts the navigator {starts} times (at tiles 0, 2, 4, 6), not once per tile; the hop holds until reached");
        Program.Check(combat.Contains("int hop = AIKeepAwayPick.HopFor(_way.Count, _wayIdx, _hop);") && !combat.Contains("int hop = AIKeepAwayPick.NextWaypoint(_way.Count, _wayIdx);"),
            "MF51. wired: the skill takes its hop from HopFor (the navigator restarts only when the hop changes)");
        // re-review 3: the one-hit record with its defense / max health
        string ctxUp = AITakenFacts.Short(true, 2, 1f, 103, new LethalCtx(0, 107, 46, 160));
        string ctxOld = AITakenFacts.Short(true, 2, 1f, 103, new LethalCtx(-1, 0, 46, 160));
        string ctxSame = AITakenFacts.Short(true, 2, 1f, 103, new LethalCtx(0, 107, 0, 107));
        Program.Check(ctxUp == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 방어력 0·체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상, 지금 방어력 46, 지금 최대 체력 160(기록 때 107))."
            && ctxOld.Contains("기록 때 방어력 모름·지금 방어력 46") && !ctxOld.Contains("방어력 0")
            && ctxSame == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 방어력 0·체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상)."
            && AITakenFacts.Short(true, 2, 1f, 103) == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상).",
            $"MF52. the one-hit sentence keeps the record's defense / max health and says the higher ones now, inside the brackets; default = nothing known ('{ctxUp}' / '{ctxOld}' / '{ctxSame}')");
        Program.Check(combat.Contains("l.Add(kv.Value.hp); l.Add(kv.Value.def + 1); l.Add(kv.Value.max);") && combat.Contains("S._lethal[id] = (a[i + 2], a[i + 3] - 1, a[i + 4]);")
            && combat.Contains("S._lethal[who] = (_prevHp, Defense(server, player), h.maxHealth);") && combat.Contains("EntityUtility.GetConditionEffectValue(ConditionEffect.Armor, player, server)")
            && loop.Contains("LethalCtxOf(enemy, defNow, maxNow)"),
            "MF53. wired: the record keeps defense and max health in memory");
    }

    // R1 retreat and keep-away use a heading along the walkable path.
    public static void RunF7()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string cand = File.ReadAllText(Path.Combine(dir, "AIBrain.Candidates.Combat.cs"));
        Program.Check(AIHeading.Side(0.6f) == 1 && AIHeading.Side(-0.6f) == -1 && AIHeading.Side(0.2f) == 0,
            "MF67. toward, away and side use the same 60 degree threshold");
        var bend = new List<(float x, float y)> { (0, 0), (1, 0), (2, 0), (2, 1), (2, 2), (2, 3), (2, 4), (2, 5) };
        var head = bend[AIHeading.HeadAt + 1];
        var enemy = new List<(float x, float y)> { (0, 5) };
        Program.Check(head == (2f, 3f) && AIHeading.Toward(0, 0, head.x, head.y, enemy) == " 가는 쪽: 적(북쪽) 쪽으로 감."
            && AIHeading.Toward(0, 0, bend[1].x, bend[1].y, enemy) == " 가는 쪽: 적(북쪽)의 옆쪽(동쪽).",
            "MF74. a bend changes the heading measured at the fifth tile");
        Program.Check(cand.Contains("또는 도착하면 멈춤.{Toward(o, openWay && rp.path.Count > 0 ? rp.path[math.min(AIHeading.HeadAt, rp.path.Count - 1)] : spawn)}")
            && cand.Contains("retreatRoute = (me, openWay ? rp.path : null)")
            && !cand.Contains("멈춤 — 이 싸움을 이기기 어려워 벗어날 때"),
            "MF71. retreat keeps its route, destination and stopping conditions");
        Program.Check(cand.Contains("KeepAwaySkill.PickTile(server, player, 5f, out int2 to, out float gain, out var away)")
            && cand.Contains("away[math.min(AIHeading.HeadAt + 1, away.Count - 1)]") && cand.Contains("{Toward(o, awayHead)}")
            && !cand.Contains("{Toward(o, to)}") && !cand.Contains("— 잠깐 틈을 만들어 다시 싸우거나 먹을 때"),
            "MF78. keep-away reads the heading from the chosen BFS route, skipping the current tile");
    }

    static bool Steps4(List<(int x, int y)> w)
    {
        for (int i = 1; i < w.Count; i++) if (Math.Abs(w[i].x - w[i - 1].x) + Math.Abs(w[i].y - w[i - 1].y) != 1) return false;
        return true;
    }
}
