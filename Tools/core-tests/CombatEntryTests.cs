// CE — combat entry (2026-11-08 user decision "그렇게 하고 추가로 적이 날 공격대상으로 인식했을 경우로 해"; 2026-11-09 "전투 진입도
// 맞춰"): an enemy within range makes combat only when it noticed the AI — it targets the AI and can get at it (a KNOWN way
// or a hit across within hit reach), or the AI was hurt and it could be the one hitting (AIFirstStrike.MayHaveHurt)
// (AIBaseGuard.IsCombatThreat); the attack option's own-reach fact and the stuck attack's progress text.
using System;
using System.Collections.Generic;
using System.IO;

public static class CombatEntryTests
{
    static GuardGrid Grid(string[] rows, out Dictionary<char, (int x, int y)> marks)
    {
        int h = rows.Length, w = 0; foreach (var r in rows) w = Math.Max(w, r.Length);
        int n = Math.Max(h, w);
        var g = GuardGrid.Make(0, 0, n, GuardCell.Closed);
        marks = new Dictionary<char, (int, int)>();
        for (int r = 0; r < h; r++)
            for (int x = 0; x < rows[r].Length; x++)
            {
                int y = h - 1 - r; char c = rows[r][x];
                GuardCell v = c == '#' ? GuardCell.Closed : c == 'D' ? GuardCell.OwnDoor : c == '?' ? GuardCell.Unknown : c == '~' ? GuardCell.Low : GuardCell.Open;
                g.cell[g.Idx(x, y)] = v;
                if (c != '#' && c != 'D' && c != '?' && c != '~' && c != '.') marks[c] = (x, y);
            }
        return g;
    }

    public static void Run()
    {
        const float range = 8f;
        // live case 22:43: the AI's room and the enemy's room are split by a wall; the only joining way goes through
        // never-seen tiles ('?') round the wall
        string[] rowsW =
        {
            "##########",
            "#...#...?#",
            "#.A.#.b.?#",
            "#...####?#",
            "#...?????#",
            "##########",
        };
        // the same with that way seen (open)
        string[] rowsK =
        {
            "##########",
            "#...#....#",
            "#.A.#.b..#",
            "#...####.#",
            "#........#",
            "##########",
        };
        var gW = Grid(rowsW, out var mw); var rW = AIBaseGuard.ReachOf(AIBaseGuard.Reach(gW, mw['A']), mw['b']);
        var gK = Grid(rowsK, out var mk); var rK = AIBaseGuard.ReachOf(AIBaseGuard.Reach(gK, mk['A']), mk['b']);
        Program.Check(rW.comes && !rW.known, $"CE1. behind a wall, joined only through never-seen tiles: it may come (conservative) but has no known way ({rW.kind})");
        Program.Check(!AIBaseGuard.IsCombatThreat(rW, 5.5f, range, false, false) && AIBaseGuard.IsThreat(rW, 5.5f, range),
            "CE2. that enemy at 5.5 tiles is no combat (the conservative IsThreat would have made it one — live run 22:43)");
        // 2026-11-09 "전투 진입도 맞춰": combat only for an enemy that noticed the AI (targets it, or hit it), and then only
        // with a known way or a hit across (2026-11-08)
        Program.Check(!AIBaseGuard.IsCombatThreat(rW, 5.5f, range, false, true),
            "CE3 (11-09). the same enemy targeting the AI but with no known way and out of hit reach: no combat (it noticed the AI, yet cannot get at it)");
        Program.Check(rK.known && !AIBaseGuard.IsCombatThreat(rK, 5.5f, range, false, false),
            "CE4 (11-09). a known open way round the wall but the enemy has not noticed the AI: no combat (no first strike, no combat entry)");
        Program.Check(AIBaseGuard.IsCombatThreat(rK, 5.5f, range, false, true), "CE4b (11-09). it noticed the AI (targets it) and has a known way: combat");
        Program.Check(AIBaseGuard.IsCombatThreat(rW, 1.2f, range, false, true) == (rW.touch || rW.breaker) && !AIBaseGuard.IsCombatThreat(rW, 1.2f, range, false, false),
            "CE4c (11-09). within hit reach: combat only when it targets the AI and hits across");
        rW.flyReach = true;
        Program.Check(!AIBaseGuard.IsCombatThreat(rW, 5.5f, range, true, false),
            "CE5 (11-09). hurt, but this walker 5.5 tiles off could not be the one hitting (beyond HitReach, not ranged): no combat");
        var rHit = rW; rHit.touch = true;
        Program.Check(AIBaseGuard.IsCombatThreat(rHit, 1.2f, range, true, false), "CE5b (11-09). hurt with an enemy within hit reach and nothing between: combat (it hit the AI)");
        var rShot = rW; rShot.move = EnemyMove.Ranged;
        Program.Check(AIBaseGuard.IsCombatThreat(rShot, 5.5f, range, true, false) && !AIBaseGuard.IsCombatThreat(rShot, 5.5f, range, false, false),
            "CE5c (11-09). hurt with a ranged enemy whose tile joins the AI's: combat; not hurt and not targeting: none");
        Program.Check(!AIBaseGuard.IsCombatThreat(rK, 9f, range, true, true), "CE6. out of combat range: never combat");
        // a flier over a known fence counts; over never-seen tiles only it does not
        string[] rowsF = { "#######", "#A.~.b#", "#######" };
        var gF = Grid(rowsF, out var mf); var rF = AIBaseGuard.ReachOf(AIBaseGuard.Reach(gF, mf['A']), mf['b'], EnemyMove.Fly);
        Program.Check(rF.known && AIBaseGuard.IsCombatThreat(rF, 4f, range, false, true) && !AIBaseGuard.IsCombatThreat(rF, 4f, range, false, false),
            "CE7 (11-09). a flier over a known fence: a known way — combat when it targets the AI, none when it has not noticed it");
        string kf = AIBaseGuard.KillFacts(null, mw['b'], rW, "MushroomEnemy");
        Program.Check(kf.Contains(AIBaseGuard.UnseenOnlyNote), "CE11. the enemy facts say its way is only through never-seen tiles (kept as a fact)");
        // wiring: the production entry uses the combat rule and unified state-gated target reader
        string scriptsDir = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string reach = File.ReadAllText(Path.Combine(scriptsDir, "AIEdge.Reach.cs"));
        string jumpRead = File.ReadAllText(Path.Combine(scriptsDir, "AIJumpRead.cs"));
        string bossRead = File.ReadAllText(Path.Combine(scriptsDir, "AICombatBossRead.cs"));
        string chargeWatch = File.ReadAllText(Path.Combine(scriptsDir, "AIChargeWatch.cs"));
        string sense = File.ReadAllText(Path.Combine(scriptsDir, "AICombatSense.cs"));
        string approach = File.ReadAllText(Path.Combine(scriptsDir, "AIApproachRules.cs"));
        int tryReadAt = reach.IndexOf("public static bool TryReadTarget(", StringComparison.Ordinal);
        int atkCallAt = tryReadAt > 0 ? reach.IndexOf("TryReadAttackStateTarget(em, e, state, out target, out bool hadDedicated)", tryReadAt, StringComparison.Ordinal) : -1;
        int snakeAt = tryReadAt > 0 ? reach.IndexOf("em.HasComponent<SnakeMovementStateCD>(e)", tryReadAt, StringComparison.Ordinal) : -1;
        Program.Check(reach.Contains("AIBaseGuard.IsCombatThreat(r, dist, range, hurt, mine)")
            && reach.Contains("public static bool TryReadTarget(EntityManager em, Entity e, out Entity target, out StateID state, bool? bossInCombat = null)")
            && reach.Contains("TryResolveTarget(em, em.GetComponentData<ChaseStateCD>(e).targetEntity, out target)")
            && reach.Contains("TryResolveTarget(em, em.GetComponentData<MeleeAttackStateCD>(e).aimingAtEntity, out target)")
            && reach.Contains("TargetsMe(World server, Entity e, Entity player)")
            && reach.Contains("TryReadTarget(server.EntityManager, e, out var t, out _) && t == player")
            && reach.Contains("AITargetEnd.How("),
            "CE12. wiring: threat entry = IsCombatThreat + unified TryReadTarget/TargetsMe (ChaseStateCD / MeleeAttackStateCD / ...), target-end confirmation");
        Program.Check(jumpRead.Contains("p != Entity.Null && em.Exists(p)") && jumpRead.Contains("m != Entity.Null && em.Exists(m)")
            && reach.Contains("if (hasBeam && TryResolveTarget(em, em.GetComponentData<BeamAttackStateCD>(e).targetEntity, out target))")
            && atkCallAt > 0 && snakeAt > atkCallAt
            && reach.Contains("state == StateID.Idle && IsCombatState(si.previousState)")
            && reach.Contains("snake.headRef == e || snake.headRef == Entity.Null")
            && reach.Contains("public static bool BossTargetsEntity(EntityManager em, Entity boss, Entity target, bool bossInCombat)")
            && bossRead.Contains("=> AIEdge.BossTargetsEntity(em, boss, target, bossInCombat);")
            && chargeWatch.Contains("var curTgt = AIJumpRead.Resolve(em, c.targetEntity);")
            && chargeWatch.Contains("b.target = AIJumpRead.Resolve(em, c.targetEntity);")
            && chargeWatch.Contains("var logTgt = AIJumpRead.Resolve(em, c.targetEntity);"),
            "CE13. wiring: Resolve checks em.Exists, TryReadTarget resolves BeamAttackStateCD.targetEntity and checks active attack state before SnakeMovementStateCD, handles Idle-1tick/snake-head, BossTargetsEntity delegates to AIEdge, AIChargeWatch resolves targetEntity");
        Program.Check(sense.Contains("hasTarget = AIEdge.TryReadTarget(em, e, out tgt, out curState);")
            && sense.Contains("f.RangedAttackingMe = readTarget && AIEdge.IsRangedAttackState(em, e, curState);")
            && sense.Contains("else if (hasTarget && tgt != player) f.RangedAttackAt = -999f;")
            && sense.Contains("(!wasRanged && f.RangedAttackingMe)")
            && !sense.Contains("if (m.aimingAtEntity == player && !f.TargetsMe)")
            && approach.Contains("AIEdge.RecordRangedOpenThreat(f.E, f.Id, f.Dist);")
            && approach.Contains("enter(\"sense-ranged\");")
            && approach.Contains("Ranged = k != null && (k.Range || k.Beam || k.Mortar || k.RangeMax > 0f),"),
            "CE14. wiring: AICombatSense reads target every frame, clears ranged memory on target switch, and refreshes Blocked on RangedAttackingMe rising edge; AIApproachRules enters sense-ranged via RecordRangedOpenThreat and counts Beam/Mortar in JudgePass");
    }
}
