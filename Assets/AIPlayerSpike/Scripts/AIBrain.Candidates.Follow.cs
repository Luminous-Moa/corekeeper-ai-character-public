// AIBrain candidate generator, follow and help (moved unchanged from AIBrain.Candidates.cs by the scene-replay S0 split, 설계 3판 8.2).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Networking;

public static partial class AIBrain
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<State, FollowRetryGuard> _followGuards = new System.Runtime.CompilerServices.ConditionalWeakTable<State, FollowRetryGuard>();

    // Paces rapid consecutive host-follow failures out of combat and notifies the planner once per goal revision.
    private static void FollowRetryEnded(AISkill s, float now)
    {
        if (Goal.kind != GoalKind.Follow || !(s is FollowSkill)) return;
        var g = _followGuards.GetOrCreateValue(S);
        if (s.Status == SkillStatus.Done) { g.Reset(); return; }
        if (s.Status != SkillStatus.Failed || s.End == SkillEnd.Down) return;
        var (backoff, replan, count) = g.NoteFailed(AIGoals.GoalRevision, now - s.StartTime);
        if (backoff && !_inCombat) _retryAt = math.max(_retryAt, now + Settings().waitSeconds);
        if (replan && AIGoalCountSources.Current(out var server, out var player))
            AIPlanner.RequestReplan(server, player, $"호스트 따라가기 실패 {count}회: {s.Reason}");
    }

    private sealed partial class CandBuild
    {
        public IEnumerable<int> FollowSteps()
        {
            S._pathBlockers.Clear(); S._pathBlockerGoal = "";
            // follow: the host (follow goal) or a teammate on screen (explore goal: exploring together). One stable key per
            // player ("follow:<entity>"; the walk re-aims as they move, so choosing it again continues it).
            foreach (var p in mates)
            {
                if (p.maxHealth > 0 && p.health <= 0) continue;
                if (p.dist <= 3f) continue;
                string k = "follow:" + p.entity.Index;
                if (k == curKey) continue;
                // D16: the follow goal's walk to the host failed for want of a way (its end said no way, the failure memory): the cells the
                // dig planner's route to the host would mine or break are the cells blocking it (MarkPathBlockers)
                // (전투 판단지연 ①: not in a trimmed combat build — the blocked cells mark mine / break / root choices, dropped in combat)
                if (!trim && Goal.kind == GoalKind.Follow && !p.isAi && AIWayLayer.Choices.WayLost(k))
                {
                    int2 ht = AIBody.TileOf(p.pos);
                    foreach (var step in PreparePlan(server, player, ht)) yield return step;
                    var bp = PlanC(server, player, ht, out _);
                    if (bp != null) foreach (var w in bp.walls) if (!S._pathBlockers.Contains((w.p.x, w.p.y))) S._pathBlockers.Add((w.p.x, w.p.y));
                    S._pathBlockerGoal = "따라가기";
                    AIPlayerSpikeMod.Log($"BRAIN: follow way to ({ht.x},{ht.y}) failed; blocked cells on the dig route: {(bp == null ? "no route" : bp.walls.Count.ToString())}");
                }
                lFollow.Add(new AICandidate { kind = "follow", key = k, entity = p.entity, tile = AIBody.TileOf(p.pos), targetLabel = p.name, progress = Goal.kind == GoalKind.Follow && !p.isAi,
                    offScreen = Goal.kind == GoalKind.Follow && !p.isAi,   // N2: the follow goal's walk to the host goes on when the host leaves the screen
                    desc = $"{(p.isAi ? "동료" : "호스트")} 따라가기 — {p.role} {p.name} ({p.pos.x:F0},{p.pos.z:F0}) {p.dir}쪽 {p.dist:F1}칸, {p.doing}. 움직이면 따라 방향을 바꾸며 걸어가 2.5칸 안에 들면 끝(최대 30초).{(Goal.kind == GoalKind.Explore ? " 함께 다니면 새로 보는 곳은 그쪽 화면과 겹칠 수 있음." : "")}{Toward(o, AIBody.TileOf(p.pos))}" });
            }
            // N2 (재실기 2026-11-09): the follow goal's host off this AI's screen — the way toward the position the game holds
            // (else the last seen one, said so), walked by the same follow (AIFollowFar); the same D16 blocked-cell facts
            if (Goal.kind == GoalKind.Follow && !mates.Exists(p => !p.isAi) && AITeammates.Host(server, player, out Entity he, out float3 hp, out string hn, out bool live, out float seenAt))
            {
                string k = "follow:" + he.Index;
                float hd = math.distance(o.pos.xz, hp.xz);
                int2 ht = AIBody.TileOf(hp);
                if (k != curKey && hd > 3f)
                {
                    if (!trim && AIWayLayer.Choices.WayLost(k))
                    {
                        foreach (var step in PreparePlan(server, player, ht)) yield return step;
                        var bp = PlanC(server, player, ht, out _);
                        if (bp != null) foreach (var w in bp.walls) if (!S._pathBlockers.Contains((w.p.x, w.p.y))) S._pathBlockers.Add((w.p.x, w.p.y));
                        S._pathBlockerGoal = "따라가기";
                        AIPlayerSpikeMod.Log($"BRAIN: follow way to the off-screen host ({ht.x},{ht.y}) failed; blocked cells on the dig route: {(bp == null ? "no route" : bp.walls.Count.ToString())}");
                    }
                    lFollow.Add(new AICandidate { kind = "follow", key = k, entity = he, tile = ht, targetLabel = hn, progress = true, offScreen = true, lastKnown = live ? (float3?)null : hp,
                        desc = AIFollowFar.Desc(hn, ht.x, ht.y, hd, DirName(hp.xz - o.pos.xz), live, Time.realtimeSinceStartup - seenAt) + Toward(o, ht) });
                }
            }
            yield return 0;
        }

        public void Help()
        {
            // help a teammate: an enemy next to a visible teammate that is not among the three nearest attack options
            if (Goal.kind != GoalKind.None || _sd)
            {
                foreach (var p in mates)
                {
                    if (p.maxHealth > 0 && p.health <= 0) continue;
                    SeenEnemy ne = null; float nd = 3f;
                    foreach (var en in o.enemies) { float dd = math.distance(en.pos.xz, p.pos.xz); if (dd <= nd) { nd = dd; ne = en; } }
                    if (ne == null || near3.Contains(ne) || "attack:" + ne.entity.Index == curKey) continue;
                    if (!AICombatOptions.MayOpenFight(server, player, ne, out string helpNote)) continue;   // D2: not an enemy that has not noticed this AI (one that targets the host / a teammate in view has)
                    lEnemy.Add(new AICandidate { kind = "attack", key = "attack:" + ne.entity.Index, entity = ne.entity, tile = AIEdge.EnemyTile(server, ne.pos), targetLabel = ne.id.ToString(),
                        desc = $"동료 돕기(공격) — {p.role} {p.name}({p.dist:F1}칸, 체력 바 {p.health}/{p.maxHealth}) 옆 {nd:F1}칸의 적 {ne.id}, 나와 {ne.dist:F1}칸, 적 체력 {ne.health}/{ne.maxHealth}. {weaponNote} {FightNote(weapon, ne, o.health, AIVitals.Defense(server, player), o.maxHealth)} 처치·대상 소실·45초까지 계속.{(helpNote != "" ? " " + helpNote : "")}" });
                    break;
                }
            }
        }
    }
}
