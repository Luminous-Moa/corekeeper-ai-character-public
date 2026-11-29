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
        Program.Check(AIBaseGuard.CombatStateName("Chase") && AIBaseGuard.CombatStateName("MeleeAttack") && AIBaseGuard.CombatStateName("Charge") && !AIBaseGuard.CombatStateName("Idle") && !AIBaseGuard.CombatStateName("RandomWalking"),
            "CE8. the enemy's target counts only in its combat states (Chase / attacks), not idle or wandering");
        Program.Check(AIBaseGuard.CombatStateName("TookDamage") && AIBaseGuard.CombatStateName("ScarabBossCharge") && AIBaseGuard.CombatStateName("SnakeBossMove")
            && !AIBaseGuard.CombatStateName("Stunned") && !AIBaseGuard.CombatStateName("Sleep") && !AIBaseGuard.CombatStateName("ScarabBossBuried"),
            "CE8b (검수 작은 것 4). the hit flinch (TookDamage) and the bosses' attack / move states count; stunned, asleep or buried do not");
        // the attack option's own reach and the stuck attack text
        Program.Check(AIBaseGuard.OwnReachText(-1, rW, 5.5f) == AIBaseGuard.NoKnownWay && AIBaseGuard.OwnReachText(7, rW, 5.5f) == "내가 갈 아는 길 7칸."
            && AIBaseGuard.OwnReachText(-1, rK, 5.5f).StartsWith("내가 갈 아는 길 "), "CE9. attack option: '아는 길 N칸' with a known way, the no-known-way sentence without");
        string stuck = AIBaseGuard.AttackStuckText("MushroomEnemy", 105, 105, 5.5f, 12, 24f, 105);
        Program.Check(stuck.Contains("길 찾기 12번 실패(24초째)") && stuck.Contains("대상 체력 변화 없음") && !stuck.Contains("타("), "CE10. stuck attack: fails, seconds, no health change, no hits-left estimate");
        string kf = AIBaseGuard.KillFacts(null, mw['b'], rW, "MushroomEnemy");
        Program.Check(kf.Contains(AIBaseGuard.UnseenOnlyNote), "CE11. the enemy facts say its way is only through never-seen tiles (kept as a fact)");
        // wiring: the production entry uses the combat rule and the enemy's target
        string reach = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIEdge.Reach.cs"));
        string cand = Repo.Read(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBrain.Candidates.cs"));
        string atk = File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIAttackSkill.cs"));
        Program.Check(reach.Contains("AIBaseGuard.IsCombatThreat(r, dist, range, hurt, mine)") && reach.Contains("isTarget(em.GetComponentData<ChaseStateCD>(e).targetEntity)") && reach.Contains("TargetsMe(World server, Entity e, Entity player) => Targets(server, e, t => t == player)")
            && reach.Contains("isTarget(em.GetComponentData<MeleeAttackStateCD>(e).aimingAtEntity)") && cand.Contains("{OwnReach(et, er, e.dist)}")
            && atk.Contains("if (_pathFails >= 2)") && atk.Contains("AIBaseGuard.AttackStuckText("),
            "CE12. wiring: threat entry = IsCombatThreat + TargetsMe (ChaseStateCD / MeleeAttackStateCD / ...), attack option own reach, stuck attack text");
    }
}
