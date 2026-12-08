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
        Program.Check(AIHeading.Toward(0, 0, 0, 3, new List<(float x, float y)> { (3f, 0f), (-3f, 0f) }).Contains("적들이 여러 쪽에 있음")
            && AIHeading.WayEnemies("Caveling 1.8칸(길에서 0.2칸)") == " 가는 쪽 적: Caveling 1.8칸(길에서 0.2칸)." && AIHeading.WayEnemies("") == "",
            "MF11. enemies on two sides; the on-way sentence only when there are enemies on the way (the same on options and running walks)");

        // ---- F2 taken out (user decision 2026-11-10 "그러면 그냥 기존대로 하자. 생각해보면 벽을 미친듯이 파서 없애고 나한테 오는
        // 경우는 거의 드물어."): no wall-breaker hold — the threat and end rules are the official 14608e24 ones
        string reachSrc = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.Reach.cs"));
        Program.Check(!reachSrc.Contains("WallBreakerHold") && !reachSrc.Contains("HoldWhy") && !reachSrc.Contains("heldOnly")
            && reachSrc.Contains("if (dist > range) return GuardThreat(server, player, e, id, pos, dist) ? true : (bool?)null;")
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
        Program.Check(AIWeaponWords.AttackWith("CopperSword", false, false).StartsWith("CopperSword(근접, 고른 무기 — 칠 때 다시 손에 듦)")
            && AIWeaponWords.AttackWith("IronSword", false, true) == "손에 든 IronSword(근접)로 공격." && AIWeaponWords.AttackWith("Slingshot", true, true).Contains("(원거리)"),
            "MF21. the attack names the weapon that swings (a pick in the hand is never '근접')");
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
        // review fix 6: the whole fight-note tail, one period per sentence
        string tailOne = AITakenFacts.FightTail(true, 2, 1f, 103, 103, -1f, 1, -1f);
        string tailNone = AITakenFacts.FightTail(false, 0, 0f, 103, 100, -1f, 0, -1f);
        string tailMany = AITakenFacts.FightTail(true, 5, 30f, 0, 102, 0.8f, 2, 3.2f);
        Program.Check(!tailOne.Contains("..") && tailOne.Contains("내 체력 지금 103. 이 종류가 근처에 있을 때 쓰러진 기록 1번(내 기록).") && tailNone.EndsWith("내 체력 지금 100.")
            && !tailMany.Contains("..") && tailMany.Contains("약 4번 맞으면 쓰러짐, 연달아 맞을 때 간격 약 0.8초(관찰) → 붙어 있으면 약 3.2초.") && tailMany.Contains("처치까지 약 3.2초 vs 내가 쓰러지기까지 약 3.2초."),
            $"MF36. the fight note's tail is whole sentences, one period each ('{tailOne}' / '{tailNone}' / '{tailMany}')");
        string kill = AIWeaponWords.KillEstimate("CopperSword", false, 52f, 0.9f, 0.4f, 10);
        Program.Check(kill.Contains("휘두르기 간격 0.4초(게임 자료)") && kill.Contains("맞힌 타격 사이 관찰 약 0.9초(빗나감·붙는 시간 포함)") && kill.Contains("약 10타, 붙어서 계속 치면 약 4.0초"),
            $"MF25. the kill estimate says the game's swing interval apart from the observed landed-hit gap ('{kill}')");
        Program.Check(!AIWeaponWords.KillEstimate("X", false, 50f, 0.6f, 0f, 3).Contains("게임 자료"), "MF26. no game interval known: the observed gap only, said as such");

        // ---- wiring (source reads)
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string combat = File.ReadAllText(Path.Combine(dir, "AICombat.cs")), actions = File.ReadAllText(Path.Combine(dir, "AIActions.cs"));
        string choices = File.ReadAllText(Path.Combine(dir, "AIBrain.CombatChoices.cs")), edge = File.ReadAllText(Path.Combine(dir, "AIEdge.Reach.cs"));
        string loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs"));
        Program.Check(combat.Contains("AIKeepAwayPick.Pick(") && combat.Contains("PickTile(server, player, _minDist, out _to, out float gain, out _way, _offered)") && actions.Contains("new KeepAwaySkill(5f, 3f, c.tile)"),
            "MF27. the keep-away skill and its option use the new pick; the start keeps the option's tile and its way");
        Program.Check(choices.Contains("AICombatMode.Current(name, prog) + RunningHeading()") && choices.Contains("return AIBrain.Heading(o, to) + AIHeading.WayEnemies(")
            && loop.Contains("return AIHeading.Toward(o.pos.x, o.pos.z, target.x, target.y, fight);") && loop.Contains("string h = Heading(o, (float2)target);")
            && File.ReadAllText(Path.Combine(dir, "AIBrain.Candidates.Combat.cs")).Contains("sb.Append(AIHeading.WayEnemies(string.Join(\", \", parts)));"),
            "MF28. one heading phrase: the options' Toward and the running walks' text both go through AIHeading.Toward, the on-way sentence through WayEnemies");
        Program.Check(!edge.Contains("WallBreakerHold") && !edge.Contains("heldOnly") && !edge.Contains("HoldWhy") && edge.Contains("if (!t && GuardThreat(server, player, e, id, pos, dist)) { comes = AIBaseGuard.GuardComes(r); return true; }"),
            "MF29. the threat assessment is the official one (no hold path, F2 taken out)");
        Program.Check(choices.Contains("AIWeaponWords.AttackWith(held.id.ToString()") && loop.Contains("AIWeaponWords.KillEstimate(") && !loop.Contains("에서 한 번 맞고 바로 쓰러진 적 있음(한 번에"),
            "MF30. the attack weapon words, the kill estimate and the single one-hit sentence are wired");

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
        Program.Check(combat.Contains("crossed = AIKeepAwayPick.PathCrossesZone(_way, _wayIdx + 1, Foes(server, player));") && combat.Contains("_nav.Start(server, player, new int2(_way[hop].x, _way[hop].y)")
            && combat.Contains("AIEnemyTell.ZoneRadius(em, e, id)") && !combat.Contains("var t = AIEnemyTell.Read(server, player, e);"),
            "MF40. the skill walks the way by hops, re-checks the zones every 0.25 s (re-pick or end), and reads only kind/reach for the zones (fix 8)");
        // fix 1: the direction walk's own reference enemy
        Program.Check(AIHeading.RefIndex(7, new List<int> { 3, 7, 9 }, -1) == 1 && AIHeading.RefIndex(5, new List<int> { 3, 7 }, -1) == -1,
            "MF41. the direction walk's heading uses its own reference enemy while in view, the fallback only when it is gone");
        Program.Check(choices.Contains("AIHeading.RefIndex(md.Reference.Index,") && choices.Contains("math.normalizesafe(refE.pos.xz - me, md.Forward) : md.Forward"),
            "MF42. wired: the running direction walk reads md.Reference / md.Forward, not the nearest enemy");
        // fix 2: retreat / keep-away heading along the path
        var bend = new List<(float x, float y)> { (0, 0), (1, 0), (2, 0), (2, 1), (2, 2), (2, 3), (2, 4), (2, 5) };
        var near = AIHeading.NearPath(bend, new List<(float x, float y)> { (3f, 3f), (5f, 0f) });
        Program.Check(AIHeading.PathHead(bend).Equals((2f, 3f)) && near.Count == 1 && near[0].foe == 0 && Math.Abs(near[0].off - 1f) < 1e-3,
            "MF43. the head is the path tile 5 in; the enemies on the way are measured along the bent path (one beside the bend, not one ahead on the straight line)");
        Program.Check(choices.Contains("var rp = TunnelPlan.RetreatWalk(AIBrain.OpenPlanC(server, player, rs.Point, out _), null);") && choices.Contains("OnWayPath(way)") && choices.Contains("ka.Way != null"),
            "MF44. wired: the running retreat uses its open route, the keep-away its BFS way");
        // fix 3: the escape walk's running text
        Program.Check(AIHeading.KeyTile("travel:explore:-27,18:-27,19", out int kx, out int ky) && kx == -27 && ky == 19 && !AIHeading.KeyTile("follow:123", out _, out _)
            && choices.Contains("AICombatMode.Current(AICombatMode.EscapeHead + $\" — {cur.Name}\", prog) + EscapeHeading()"),
            "MF45. the running '목표 쪽 빠져나가기' gets the same heading facts (its head from the running walk's tile or its key)");
        // fix 5: the mode line
        string ml = AICombatMode.ModeLine("Caveling 2.2칸: 나를 노림, 아는 길로 올 수 있음", "MushroomEnemy 3.1칸: 나를 노림, 아는 길로 올 수 있음", 0.4f, false, "지금 손 IronSword(근접무기), 공격에 쓰는 무기 손에 든 IronSword(근접)", "");
        string mq = AICombatMode.ModeLine("Caveling 2.2칸: 나를 노림", "", 1.5f, false, "h", "");
        Program.Check(ml.StartsWith("전투 모드(지금: MushroomEnemy 3.1칸: 나를 노림, 아는 길로 올 수 있음; 들어온 이유: Caveling 2.2칸") && ml.Contains("모두 처치하면 바로")
            && ml.Contains($"{AICombatMode.QuietSeconds:F0}초 이어지면") && mq.Contains("위협으로 보는 적 없음, 조용한 지 1.5초") && AICombatMode.ModeLine("x", "", 0f, true, "h", "").Contains("지금: 방금 맞음")
            && !ml.Contains("벽을 부수는 종류"),
            $"MF46. the mode line says the reason now, the quiet seconds, and the official end rule — no wall-breaker hold in the threat definition ('{ml}')");
        Program.Check(choices.Contains("AICombatMode.ModeLine(S.Why, AIEdge.ThreatWhyNow(1f), tNow - S.Last,"),
            "MF47. wired: the mode line reads the current reasons (ThreatWhyNow, official)");
        // re-review 2: the same reason now and at entry once; the threat definition has the hit-just-now case
        string same = AICombatMode.ModeLine("Caveling 2.2칸: 나를 노림, 아는 길로 올 수 있음", "Caveling 2.2칸: 나를 노림, 아는 길로 올 수 있음", 0f, false, "h", "");
        Program.Check(same.StartsWith("전투 모드(Caveling 2.2칸: 나를 노림, 아는 길로 올 수 있음): ") && !same.Contains("들어온 이유") && same.Contains("방금 맞았을 때 때렸을 수 있는 적"),
            $"MF49. the mode line says one reason when now and entry are the same; the threat definition includes 'hit just now' ('{same}')");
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
        string ctxLong = AITakenFacts.FightTail(true, 2, 1f, 103, 160, -1f, 0, -1f, new LethalCtx(0, 107, 46, 160));
        Program.Check(ctxUp == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 방어력 0·체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상, 지금 방어력 46, 지금 최대 체력 160(기록 때 107))."
            && ctxOld.Contains("기록 때 방어력 모름·지금 방어력 46") && !ctxOld.Contains("방어력 0")
            && ctxSame == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 방어력 0·체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상)."
            && ctxLong == " 이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 방어력 0·체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상, 지금 방어력 46, 지금 최대 체력 160(기록 때 107)), 내 체력 지금 160."
            && AITakenFacts.Short(true, 2, 1f, 103) == "이 종류에게 한 번 맞으면 쓰러질 수 있음(기록: 체력 103에서 한 방에 쓰러짐 — 한 번에 103 이상).",
            $"MF52. the one-hit sentence keeps the record's defense / max health and says the higher ones now, inside the brackets; default = nothing known ('{ctxUp}' / '{ctxOld}' / '{ctxLong}')");
        Program.Check(combat.Contains("l.Add(kv.Value.hp); l.Add(kv.Value.def + 1); l.Add(kv.Value.max);") && combat.Contains("S._lethal[id] = (a[i + 2], a[i + 3] - 1, a[i + 4]);")
            && combat.Contains("S._lethal[who] = (_prevHp, Defense(server, player), h.maxHealth);") /* 아군 화살 오인 2026-11-12: who = AIDownCause.LethalKind */ && combat.Contains("EntityUtility.GetConditionEffectValue(ConditionEffect.Armor, player, server)")
            && loop.Contains("LethalCtxOf(e.id, defNow, maxNow)") && File.ReadAllText(Path.Combine(dir, "AIBrain.Candidates.Combat.cs")).Contains("FightNote(weapon, e, o.health, AIVitals.Defense(server, player), o.maxHealth)"),
            "MF53. wired: the record keeps the defense (+1, 0 = an old record) and max health in memory; the options pass the defense / max now");
        // re-review 4: the new direction-walk options carry the same on-way sentence as the running walk
        Program.Check(choices.Contains("sb.Append(AIHeading.WayEnemies(OnWay(me + v * 3f)));") && choices.Contains("return AIBrain.Heading(o, to) + AIHeading.WayEnemies("),
            "MF54. the new direction walks carry the on-way enemies like the running ones (the name says the direction)");
        // fix 9: one weapon phrase
        Program.Check(AIWeaponWords.AttackWith("CopperSword", false, false) == AIWeaponWords.WeaponPhrase("CopperSword", false, false) + "로 공격."
            && File.ReadAllText(Path.Combine(dir, "AIFightSkill.cs")).Contains("AIWeaponWords.WeaponPhrase(h.id.ToString(), h.ranged, h.id == h.hand)"),
            "MF48. the attack options and the mode line's hand text use the same weapon phrase");
    }

    // 전투-근접결함 F7 (user decision 2026-11-10, sim P2): the post-combat facts
    public static void RunF7()
    {
        string dir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        // the window: 15 s after the end, never in the mode (so never in a trimmed combat build)
        Program.Check(AIPostExit.Active(false, 105f, 100f) && AIPostExit.Active(false, 115f, 100f) && !AIPostExit.Active(false, 115.1f, 100f)
            && !AIPostExit.Active(true, 101f, 100f) && !AIPostExit.Active(false, 101f, -99f),
            "MF60. the facts run for 15 s after a mode ends, not in a mode, not before any mode ended");
        var cav = new PostFoe { name = "Caveling", x = 3f, y = 4f, d = 5f, since = 2.0f, targetsMe = false, breaker = true, walkWay = true, steps = 6 };
        var slime = new PostFoe { name = "AggressiveSlimeBlob", x = -6f, y = 0f, d = 6f, since = 2.0f, targetsMe = true, breaker = false, walkWay = false };
        string line = AIPostExit.Line(new List<PostFoe> { cav, slime }, 0f, 0f);
        Program.Check(line == "방금까지 싸운 적: Caveling 5.0칸(북동쪽) — 2.0초 전까지 전투 모드에서 나를 노렸던 적, 지금은 나를 인식하지 않음. 벽을 부수는 종류(게임 데이터·실측 규칙). 아는 칸으로 걸어서 나에게 오는 길: 있음(약 6칸). / AggressiveSlimeBlob 6.0칸(서쪽) — 2.0초 전까지 전투 모드에서 나를 노렸던 적, 지금은 나를 노림. 벽을 부순다는 기록 없는 종류. 아는 칸으로 걸어서 나에게 오는 길: 없음.",
            $"MF61. the input line, two foes joined by ' / ' ('{line}')");
        Program.Check(AIPostExit.Line(new List<PostFoe> { cav, slime, cav }, 0f, 0f).Split(new[] { " / " }, StringSplitOptions.None).Length == 2 && AIPostExit.Line(new List<PostFoe>(), 0f, 0f) == "",
            "MF62. at most the two nearest; none → no line");
        // option facts: toward / away / side, the closest point of the first 8 tiles of the way
        var toward = AIPostExit.StraightWay(0f, 0f, 6f, 8f);   // straight at the Caveling and past it
        var away = AIPostExit.StraightWay(0f, 0f, -6f, -8f);
        var side = AIPostExit.StraightWay(0f, 0f, 8f, -6f);
        string ft = AIPostExit.OptionFacts(toward, 0f, 0f, new List<PostFoe> { cav });
        Program.Check(ft == " 가는 쪽: Caveling 쪽으로 감, 처음 몇 칸에서 Caveling와 가장 가까울 때 0.0칸(지금 5.0칸)." && AIPostExit.OptionFacts(away, 0f, 0f, new List<PostFoe> { cav }).Contains("Caveling 반대쪽으로 감, 처음 몇 칸에서 Caveling와 가장 가까울 때 5.0칸")
            && AIPostExit.OptionFacts(side, 0f, 0f, new List<PostFoe> { cav }).Contains("Caveling 옆으로 감"),
            $"MF63. the per-foe fact: toward / away / side and the closest distance on the first tiles ('{ft}')");
        string two = AIPostExit.OptionFacts(away, 0f, 0f, new List<PostFoe> { cav, slime });
        Program.Check(two.Split(new[] { " 가는 쪽: " }, StringSplitOptions.RemoveEmptyEntries).Length == 2 && AIPostExit.OptionFacts(new List<(float x, float y)>(), 0f, 0f, new List<PostFoe> { cav }) == "",
            "MF64. one fact per foe; no way → no fact (a way not known says nothing)");
        // the same kind gets the same facts: two explore options, both; a non-walk (eat) none
        Program.Check(AIPostExit.WalkKind("explore") && AIPostExit.WalkKind("continue") && AIPostExit.WalkKind("retreat") && AIPostExit.WalkKind("away") && !AIPostExit.WalkKind("eat") && !AIPostExit.WalkKind("wait") && !AIPostExit.WalkKind("attack"),
            "MF65. every walk kind (continue included) gets the facts, the others not");
        // one heading phrase: the general Toward sentence gives way to the per-foe facts; the on-way sentence stays
        string desc = "탐험 이동(걷기) — 북쪽 열린 길 (3,9). 길 9칸. 가는 쪽: 적(북동쪽) 쪽으로 감. 지금 하는 탐험과(와) 처음 가는 쪽이 같음(북쪽): x. 가는 쪽 적: Caveling 5.0칸(길에서 1.0칸).";
        string w = AIPostExit.WithoutToward(desc);
        Program.Check(!w.Contains("가는 쪽: 적(") && w.Contains("가는 쪽 적: Caveling 5.0칸") && w.Contains("처음 가는 쪽이 같음") && AIPostExit.WithoutToward(" 가는 쪽: 북쪽(적들이 여러 쪽에 있음). 끝") == " 끝",
            $"MF66. the per-foe facts replace the general heading sentence; the on-way and same-way sentences stay ('{w}')");
        Program.Check(AIHeading.Side(0.6f) == 1 && AIHeading.Side(-0.6f) == -1 && AIHeading.Side(0.2f) == 0, "MF67. one toward / away / side rule (60°) for Toward and the post-combat facts");
        // wiring: killed foes out, the mode's aware set, the input line place, no new path search
        string choices = File.ReadAllText(Path.Combine(dir, "AIBrain.CombatChoices.cs")), loop = Repo.Read(Path.Combine(dir, "AIBrain.Loop.cs"));
        Program.Check(choices.Contains("foreach (var e in s.Aware) if (!s.Killed.Contains(e)) s.PostFoes.Add(e);") && choices.Contains("if (e != null) S.Aware.Add(e.entity);")
            && choices.Contains("s.Aware.Clear(); s.PostFoes.Clear(); s.PostAt = -99f;") && choices.Contains("PostExitBegin(Time.realtimeSinceStartup);"),
            "MF68. the foes that targeted this AI in the mode (seen dead left out) carry over at every mode end; a new mode clears them");
        Program.Check(choices.Contains("if (!AIPostExit.Active(S.On, now, S.PostAt) || S.PostFoes.Count == 0) return candidates;") && choices.Contains("e.health <= 0")
            && choices.Contains("AIEdge.ReachOf(server, player, AIEdge.EnemyTile(server, e.pos), e.id, e.entity)") && choices.Contains("AIEdge.TargetsMe(server, e.entity, player)")
            && choices.Contains("b.WayOf(c.key) is List<(float x, float y)> bw ? bw : CachedWay(me, head.Value);") && choices.Contains("if (straight) way = AIPostExit.StraightWay(") && !choices.Substring(choices.IndexOf("private static List<(float x, float y)> CachedWay")).Split(new[] { "// ---- the surface" }, StringSplitOptions.None)[0].Contains("PlanC("),
            "MF69. wired: only after a mode, alive foes in view, the game's reach and TargetsMe, the cached plan or the straight line (no new path search)");
        Program.Check(loop.Contains("candidates = AICombatChoices.PostExitFacts(server, player, o, candidates, b);") && loop.Contains("if (!string.IsNullOrEmpty(BC._postExitLine) && !AICombatChoices.On) sb.Append(BC._postExitLine)")
            && loop.IndexOf("BC._postExitLine) && !AICombatChoices.On") > loop.IndexOf("sb.Append($\"전투 상황: "),
            "MF70. the stage runs after the combat surface; the line goes right after '전투 상황:'");

        // retreat wording (scope handed over 2026-11-10): no use advice, no "따라오는지 모름"; route-based facts on both surfaces
        string cand = File.ReadAllText(Path.Combine(dir, "AIBrain.Candidates.Combat.cs"));
        Program.Check(!cand.Contains("멈춤 — 이 싸움을 이기기 어려워 벗어날 때") && !cand.Contains("적이 따라오는지는 모름.{Toward") && cand.Contains("또는 도착하면 멈춤.{Toward(o, openWay && rp.path.Count > 0 ? rp.path[math.min(AIPostExit.HeadAt, rp.path.Count - 1)] : spawn)}{WayFacts(openWay ? RoutePoints(rp) : null)}"),
            "MF71. the retreat text: what it does and when it stops, then the facts (no persuasion T7, no 'unknown' filler)");
        Program.Check(cand.Contains("foreach (var (fi, off) in AIHeading.NearPath(path, foes))") && cand.Contains("AICombatMode.Speeds(aware.id.ToString(), AIEnemyTell.SpeedOf(aware), AIBody.WalkSpeed)")
            && choices.Contains("if (c.kind == \"away\" || c.kind == \"retreat\" || c.kind == \"dig\" && c.digFillOnly)") /* crossfill2 재검수 S-a: the retreat that fills too */ && choices.Contains("var w = b.WayOf(c.key);") && choices.Contains("var h = AIHeading.Along(pts, AIBody.WalkSpeed * 0.5f);"),
            "MF72. the route's on-way enemies and the speeds come from the builder on both surfaces; the combat menu adds only the half-second point on the route");
        var route = new List<(float x, float y)> { (0, 0), (1, 0), (2, 0), (2, 1), (2, 2) };
        var a1 = AIHeading.Along(route, 2.85f); var a2 = AIHeading.Along(route, 99f); var a3 = AIHeading.Along(route, 0.5f);
        Program.Check(Math.Abs(a1.x - 2f) < 1e-4 && Math.Abs(a1.y - 0.85f) < 1e-4 && a2.Equals((2f, 2f)) && Math.Abs(a3.x - 0.5f) < 1e-4 && Math.Abs(a3.y) < 1e-4,
            "MF73. the half-second point is measured along the route (it bends), its end when the route is shorter");
        // one heading basis for a route (coordinator 2026-11-10): its 5th tile — the retreat option (Toward), the running text
        // (PathHead over me + the route) and the F7 facts (OptionFacts over the route) read the same point
        var r6 = new List<(float x, float y)> { (1, 0), (2, 0), (3, 0), (3, 1), (3, 2), (3, 3), (3, 4) };
        var withMe = new List<(float x, float y)> { (0, 0) }; withMe.AddRange(r6);
        Program.Check(AIHeading.PathHead(withMe).Equals(r6[AIPostExit.HeadAt]) && cand.Contains("rp.path[math.min(AIPostExit.HeadAt, rp.path.Count - 1)] : spawn)}") && cand.Contains("rp0.path[math.min(AIPostExit.HeadAt, rp0.path.Count - 1)]"),
            "MF74. one heading basis: the route's 5th tile for the retreat option, the running retreat and the F7 facts");
        // ---- final re-review (2a1caba3..c34972fa)
        // blocker: the F7 head must be known — an expedition resume walks its suspended option; no tile and no entity → no fact
        Program.Check(choices.Contains("var t = AIExpedition.Resolve(c) ?? c;") && choices.Contains("else if (!t.tile.Equals(default(int2))) head = (float2)t.tile;")
            && choices.Contains("if (!head.HasValue || math.distance(me, head.Value) <= AIPostExit.InPlace) continue;") && !choices.Contains("else head = (float2)c.tile;"),
            "MF75. F7 head: the resume's own option, the entity, else a set tile — an unknown head (no tile, no entity) or work in place gives no fact");
        // the straight-line fallback says so; a decimal does not end the general heading sentence
        Program.Check(AIPostExit.OptionFacts(AIPostExit.StraightWay(0f, 0f, -6f, -8f), 0f, 0f, new List<PostFoe> { new PostFoe { name = "Caveling", x = 3f, y = 4f, d = 5f } }, true).EndsWith("(지금 5.0칸, 직선 기준).")
            && AIPostExit.WithoutToward("A. 가는 쪽: 적 1.5칸 쪽(테스트). B.") == "A. B." && AIPostExit.SentenceEnd("1.8칸.", 0) == 4,
            "MF76. a straight-line way is marked '직선 기준'; '1.8' is not a sentence end (WithoutToward is decimal-safe)");
        // fix 2: every candidate kind with a tile or an entity is a walk kind or left out with a reason
        var withHead = KindsWithHead(dir);
        var missing = new List<string>(); foreach (var k in withHead) if (!AIPostExit.WalkKind(k) && !AIPostExit.NotWalkKinds.Contains(k)) missing.Add(k);
        bool reviewerKinds = true; foreach (var k in new[] { "store", "sleep", "grave", "craft", "smelt", "cook", "place", "farm", "take", "edgerepair", "edgefill", "edgepickup", "spawnpad" }) reviewerKinds &= AIPostExit.WalkKind(k);
        Program.Check(withHead.Count > 20 && missing.Count == 0 && reviewerKinds, $"MF77. the walk kinds cover every candidate kind with a tile / entity ({withHead.Count} found; not covered: {string.Join(",", missing)}); the excluded ones have a reason");
        // fix 3: the new keep-away option reads the BFS way it walks; no use advice
        Program.Check(cand.Contains("KeepAwaySkill.PickTile(server, player, 5f, out int2 to, out float gain, out var away)") && cand.Contains("{Toward(o, awayHead)}{WayFacts(awayPts)}")
            && !cand.Contains("{Toward(o, to)}") && !cand.Contains("— 잠깐 틈을 만들어 다시 싸우거나 먹을 때") && cand.Contains("if (awayPts != null) _ways[k] = awayPts;"),
            "MF78. the keep-away option: heading and on-way enemies along its BFS way (as the running one), stored for the menu / F7; no use advice");
    }

    // the candidate kinds whose initializer sets a tile or an entity (new AICandidate { kind = "x", … tile = / entity = … })
    static HashSet<string> KindsWithHead(string dir)
    {
        var res = new HashSet<string>();
        foreach (var f in Directory.GetFiles(dir, "*.cs"))
        {
            string s = File.ReadAllText(f); int i = 0;
            while ((i = s.IndexOf("new AICandidate", i, StringComparison.Ordinal)) >= 0)
            {
                int j = s.IndexOf('{', i); if (j < 0 || j - i > 20) { i++; continue; }
                int d = 0, k = j; for (; k < s.Length; k++) { if (s[k] == '{') d++; else if (s[k] == '}') { d--; if (d == 0) break; } }
                string body = s.Substring(j, Math.Min(k, s.Length - 1) - j + 1);
                var m = System.Text.RegularExpressions.Regex.Match(body, "\\bkind = \"([a-z_]+)\"");
                if (m.Success && System.Text.RegularExpressions.Regex.IsMatch(body, "\\b(tile|entity) =")) res.Add(m.Groups[1].Value);
                i = k;
            }
        }
        return res;
    }

    static bool Steps4(List<(int x, int y)> w)
    {
        for (int i = 1; i < w.Count; i++) if (Math.Abs(w[i].x - w[i - 1].x) + Math.Abs(w[i].y - w[i - 1].y) != 1) return false;
        return true;
    }
}
