// Host, teammate and enemy observations shared by follow and food choices.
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
    internal struct FollowHostState
    {
        public bool Known, Visible, Alive, Near;
        public Entity Entity;
        public string Key, Label;
        public float X, Y, Dist;
    }

    // Resolves the current human host once per candidate build from visible teammates or off-screen host lookup.
    internal static FollowHostState ResolveFollowHost(World server, Entity player, List<SeenPlayer> mates)
    {
        if (mates != null)
        {
            SeenPlayer downHuman = null;
            foreach (var p in mates)
            {
                if (p.isAi) continue;
                if (p.maxHealth <= 0 || p.health > 0)
                {
                    return new FollowHostState
                    {
                        Known = true,
                        Visible = true,
                        Alive = true,
                        Near = AIRunGate.HostWatch(Goal.kind == GoalKind.Follow, true, p.dist),
                        Entity = p.entity,
                        Key = "follow:" + p.entity.Index,
                        Label = p.name ?? "",
                        X = p.pos.x,
                        Y = p.pos.z,
                        Dist = p.dist,
                    };
                }
                if (downHuman == null) downHuman = p;
            }
            if (downHuman != null)
            {
                return new FollowHostState
                {
                    Known = false,
                    Visible = true,
                    Alive = false,
                    Near = false,
                    Entity = downHuman.entity,
                    Key = "follow:" + downHuman.entity.Index,
                    Label = downHuman.name ?? "",
                    X = downHuman.pos.x,
                    Y = downHuman.pos.z,
                    Dist = downHuman.dist,
                };
            }
        }
        if (!AITeammates.Host(server, player, out Entity he, out float3 hpos, out string hname, out bool _, out float _))
            return new FollowHostState { Known = false, Visible = false, Alive = true };
        var em = server.EntityManager;
        if (he != Entity.Null && em.Exists(he) && em.HasComponent<HealthCD>(he) && em.GetComponentData<HealthCD>(he).health <= 0)
        {
            return new FollowHostState
            {
                Known = false,
                Visible = false,
                Alive = false,
                Near = false,
                Entity = he,
                Key = "follow:" + he.Index,
                Label = hname ?? "",
                X = hpos.x,
                Y = hpos.z,
            };
        }
        var mePos = AIBody.Pos(server, player);
        return new FollowHostState
        {
            Known = true,
            Visible = false,
            Alive = true,
            Near = false,
            Entity = he,
            Key = "follow:" + he.Index,
            Label = hname ?? "",
            X = hpos.x,
            Y = hpos.z,
            Dist = math.distance(mePos.xz, hpos.xz),
        };
    }

    private sealed partial class CandBuild
    {
        public IEnumerable<int> EnemiesSteps()
        {
            // other players on this character's own screen (host, other AI characters)
            mates = AITeammates.Visible(server, player, o.enemies);
            _followHost = Goal.kind == GoalKind.Follow ? ResolveFollowHost(server, player, mates) : default;
            if (_buildingJob != null) _buildingJob.FollowHost = _followHost;
            _curMoveName = cur?.Name; _curMoveTo = null;
            if (cur is RetreatSkill rsAhead) foreach (var step in AheadOpen(rsAhead.Point)) yield return step;
            if (cur != null)
            {
                if (cur is KeepAwaySkill ka) _curMoveTo = ka.To;
                else if (cur is RetreatSkill rs) { var rp0 = TunnelPlan.RetreatWalk(OpenPlanC(server, player, rs.Point, out _), null); _curMoveTo = rp0 != null && rp0.path.Count > 0 ? rp0.path[math.min(AIHeading.HeadAt, rp0.path.Count - 1)] : rs.Point; }
                else if (cur is FollowSkill && curKey.StartsWith("follow:")) { var mt = mates.Find(p => "follow:" + p.entity.Index == curKey); if (mt != null) _curMoveTo = AIBody.TileOf(mt.pos); }
                else if (cur is TunnelSkill && (curKey.StartsWith("goto:") || curKey.StartsWith("dig:")))
                {
                    var sp = curKey.Substring(curKey.IndexOf(':') + 1).Split(',');
                    if (sp.Length == 2 && int.TryParse(sp[0], out int mx) && int.TryParse(sp[1], out int my)) _curMoveTo = new int2(mx, my);
                }
            }
            var near = new List<SeenEnemy>(o.enemies);
            near.Sort((a, b) => a.entity.Index.CompareTo(b.entity.Index));
            float now = Time.realtimeSinceStartup;
            bool hurtNow = AIVitals.HurtRecently(AIBaseGuard.HurtSeconds, now) && !CombatScriptSuppressesHurt(now);
            foreach (var e in near)
            {
                yield return R2Split;
                ObserveEnemyAwareness(e, hurtNow);
            }
        }

        // Enemy awareness for the threat summary on food and retreat choices.
        void ObserveEnemyAwareness(SeenEnemy e, bool hurtNow)
        {
            EnemyReach er = new EnemyReach { kind = ReachKind.Unseen, comes = true };
            try { er = AIEdge.ReachOf(server, player, AIEdge.EnemyTile(server, e.pos), e.id, e.entity); }
            catch (Exception ex) { AIPlayerSpikeMod.LogError("brain: enemy reach failed", ex); }
            bool cannot = er.kind == ReachKind.None && !(e.dist <= AIBaseGuard.HitReach && er.touch);
            bool targetsMe = false;
            try { targetsMe = AIEdge.TargetsMe(server, e.entity, player); } catch (Exception) { }
            bool hurtByIt = AIFirstStrike.MayHaveHurt(hurtNow, er, e.dist);
            bool forMe = AIFirstStrike.MayOpen(targetsMe, hurtByIt);
            bool mayOpen = forMe;
            if (!mayOpen)
            {
                var mate = MateTarget.None;
                try { mate = AIEdge.TargetsMate(server, e.entity, player); } catch (Exception) { }
                bool inView = mate != MateTarget.None && AIVision.CanSee(AIBody.Pos(server, player), e.pos.xz);
                mayOpen = AIFirstStrike.MayOpen(false, false, mate, inView);
            }
            if (!cannot && forMe) Aware.Add((e.id.ToString(), e.dist));
            if (!cannot && !mayOpen) held.Add($"{e.id} {AIFmt.F(e.dist, 1)}칸");
        }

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
                // Records walls along a failed host-follow route so mine/break/root choices mark them as path blockers.
                if (Goal.kind == GoalKind.Follow && !p.isAi && AIWayLayer.Choices.WayLost(k))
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
                    desc = $"{(p.isAi ? "동료" : "호스트")} 따라가기 — {p.role} {p.name} ({p.pos.x:F0},{p.pos.z:F0}) {p.dir}쪽 {p.dist:F1}칸, {p.doing}. 움직이면 따라 방향을 바꾸며 걸어가 2.5칸 안에 들면 끝(최대 30초). 열린 길로 먼저 가고, 막히면 평소 규칙대로 벽 파기·좁은 물 메우기를 시도한 뒤 4초간 다가가지 못하면 길 막힘으로 보고.{(Goal.kind == GoalKind.Explore ? " 함께 다니면 새로 보는 곳은 그쪽 화면과 겹칠 수 있음." : "")}{Toward(o, AIBody.TileOf(p.pos))}" });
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
                    if (AIWayLayer.Choices.WayLost(k))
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
    }
}
