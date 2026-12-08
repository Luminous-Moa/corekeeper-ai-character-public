// AIBrain candidate generator, combat: Enemies, CombatOptions, the charging-enemy close fight (moved unchanged from AIBrain.Candidates.cs by the scene-replay S0 split, 설계 3판 8.2).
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
    private sealed partial class State
    {
        public readonly Dictionary<ObjectID, float> _fightLog = new Dictionary<ObjectID, float>();
    }

    private sealed partial class CandBuild
    {
        // combat entry 2026-11-08 (user: "돌아가야만 닿을 수 있으면 나도 마찬가지잖아"): the AI's own way to the enemy as a fact on
        // the attack option — this build's in-view walk flood (_reachDist: known walkable tiles in view), else the known-tile
        // reach the threat check computed (EnemyReach: open over seen / remembered tiles, or through an own door); with
        // neither, the only joining way is through never-seen tiles behind walls. No new path search.
        string OwnReach(int2 et, EnemyReach er, float dist)
        {
            int best = int.MaxValue;
            foreach (var d in new[] { int2.zero, new int2(1, 0), new int2(-1, 0), new int2(0, 1), new int2(0, -1) })
                if (_reachDist.TryGetValue(et + d, out int st)) best = math.min(best, st + (d.Equals(int2.zero) ? 0 : 1));
            return AIBaseGuard.OwnReachText(best < int.MaxValue ? best : -1, er, dist);
        }

        // 모드성능 S2 (설계 3-② 1): steps — the routes it asks (the running retreat's open way, the dig toward an enemy with no
        // open path and its open-way check) are measured ahead in steps right before the asks (AheadOpen / AheadPlan /
        // AheadBesides), so PlanC takes them instead of searching whole inside one step
        public IEnumerable<int> EnemiesSteps()
        {
            // prefetch for an attack: it ends when the target dies, so "after it" the target is not an option (a queued
            // "keep away from that enemy" was dropped as "대상 적이 없음" in ai2)
            if (prefetch && cur is AttackSkill && curKey.StartsWith("attack:")) o.enemies.RemoveAll(x => "attack:" + x.entity.Index == curKey);

            weapon = AIBody.FindWeapon(server, player, out bool wBroken); _weaponBroken = wBroken;
            FindBrute();
            weaponNote = weapon != ObjectID.None ? $"무기 {weapon}를 손에 들고 근접 공격(가방에 있으면 손 칸으로 옮김).{(wBroken ? $" 이 {weapon}는 내구도 0(부서짐, 다른 쓸 수 있는 무기 없음): 게임에서 부서진 무기는 피해가 크게 줄어듦." : "")}" : "무기가 없어 맨손으로 근접 공격(약 10 피해/0.4초, 빈 손 칸이 있어야 함).";
            // enemies (max 3 reachable-or-not as attack; the attack skill reports no path itself) + one dig toward an
            // enemy that has no open path
            // target of a running tunnel (dig:x,y), to avoid re-offering the same ore cluster as a new tunnel
            curDig = null;
            if (cur is TunnelSkill && curKey.StartsWith("dig:"))
            {
                var sp = curKey.Substring(curKey.IndexOf(':') + 1).Split(',');
                if (sp.Length == 2 && int.TryParse(sp[0], out int dx) && int.TryParse(sp[1], out int dy)) curDig = new int2(dx, dy);
            }
            // other players on this character's own screen (host, other AI characters); never attack options
            mates = AITeammates.Visible(server, player, o.enemies);
            _curMoveName = cur?.Name; _curMoveTo = null;
            if (!prefetch && cur is RetreatSkill rsAhead) foreach (var step in AheadOpen(rsAhead.Point)) yield return step;   // 모드성능 S2
            if (!prefetch && cur != null)
            {
                if (cur is KeepAwaySkill ka) _curMoveTo = ka.To;
                else if (cur is RetreatSkill rs) { var rp0 = TunnelPlan.RetreatWalk(OpenPlanC(server, player, rs.Point, out _), null);   /* 검수5 I1: a pocket's old edge leg, as the walk */ _curMoveTo = rp0 != null && rp0.path.Count > 0 ? rp0.path[math.min(AIPostExit.HeadAt, rp0.path.Count - 1)] : rs.Point; }   // 검수 F1: the open route it walks; one heading basis: its 5th tile (F7, running text)
                else if (cur is FollowSkill && curKey.StartsWith("follow:")) { var mt = mates.Find(p => "follow:" + p.entity.Index == curKey); if (mt != null) _curMoveTo = AIBody.TileOf(mt.pos); }
                else if ((cur is GotoSkill || cur is TunnelSkill) && (curKey.StartsWith("goto:") || curKey.StartsWith("dig:")))
                {
                    var sp = curKey.Substring(curKey.IndexOf(':') + 1).Split(',');
                    if (sp.Length == 2 && int.TryParse(sp[0], out int mx) && int.TryParse(sp[1], out int my)) _curMoveTo = new int2(mx, my);
                }
            }
            // Every observed enemy, listed in a stable order (entity index) so the same enemy
            // keeps its place in the list between the ~0.3 s combat calls (the order by distance flipped as they moved).
            near3 = new List<SeenEnemy>(o.enemies);
            near3.Sort((a, b) => a.entity.Index.CompareTo(b.entity.Index));
            string doorBlocked = null;   // 재검수 R2b: read once per build
            foreach (var e in near3)
            {
                yield return R2Split;   // 모드성능2 R2: one enemy a piece (its facts read and its options made together)
                string k = "attack:" + e.entity.Index;
                int2 et = AIEdge.EnemyTile(server, e.pos);   // 검수 F8: the one reading of an enemy's tile (facts, attack, its walk, PlanC)
                bool open = Reachable(et) || StandReachable(et);
                string mate = AITeammates.NearEnemyNote(e.pos);
                // 단계 3: the way to it (open / through an own door / unseen / behind a wall), its side of the base, its kind.
                // No walk reaches it and it is out of hit reach: an attack cannot be done — not offered, said in the notes
                // (단계 1 M4c: 'keep attacking' an enemy behind a fence, 287 calls in 100 s)
                string kf = ""; EnemyReach er = new EnemyReach { kind = ReachKind.Unseen, comes = true };
                try { kf = AIEdge.KillFacts(server, player, e, out er); } catch (Exception ex) { AIPlayerSpikeMod.LogError("brain: kill facts failed", ex); }
                bool cannot = er.kind == ReachKind.None && !(e.dist <= AIBaseGuard.HitReach && er.touch);   // 재실측 N-g: not through a wall / shut door
                if (cannot && k != curKey) blocks.Add($"공격 — 적 {e.id} ({et.x},{et.y}) {e.dist:F1}칸: {kf}");
                // the full fight facts of each enemy kind, once per 20 s (the SEND line shows only the first 120 characters)
                if (!S._fightLog.TryGetValue(e.id, out float fl) || Time.realtimeSinceStartup - fl >= 20f)
                {
                    S._fightLog[e.id] = Time.realtimeSinceStartup;
                    AIPlayerSpikeMod.Log($"BRAIN: fight facts {e.id} hp {e.health}/{e.maxHealth} at {e.dist:F1} tiles, my hp {o.health}: {FightNote(weapon, e, o.health, AIVitals.Defense(server, player), o.maxHealth)}{mate}");
                }
                // D2 (user decision 2026-11-09): no first strike on an enemy that has not noticed this AI (AIFirstStrike)
                string mateNote = ""; bool forMe = false;
                bool unaware = k != curKey && !cannot && !AICombatOptions.MayOpenFight(server, player, e, out mateNote, out forMe, er);
                // FINAL2 F_threat: the enemies that noticed this AI (the attack options' set without the ones offered only for
                // the host / a teammate), the one fought now included
                if (k == curKey && !cannot) { try { AICombatOptions.MayOpenFight(server, player, e, out _, out forMe, er); } catch (Exception ex) { AIPlayerSpikeMod.LogError("brain: noticed check failed", ex); } }
                if (!cannot && forMe) Aware.Add((e.id.ToString(), e.dist));
                if (unaware) held.Add($"{e.id} {e.dist:F1}칸");   // 검수 작은 것 8: its own input line (AIFirstStrike.HeldLine)
                if (k != curKey && !cannot && !unaware)
                {
                    // combat stage 2: against the charging enemy of a close fight, the attack option says what an attack
                    // does now (damage limit, time, the charge) instead of this character's fight history (step-1 part)
                    bool isBrute = brute != null && e.entity == brute.entity; string bpred = "";
                    lEnemy.Add(new AICandidate { kind = "attack", key = k, entity = e.entity, tile = et, targetLabel = e.id.ToString(),
                        desc = isBrute ? BruteAttackDesc(e, open, mate, out bpred) + (kf != "" ? " " + kf : "") : $"{(er.kind == ReachKind.Door ? "문으로 나가서 치기" : "공격")} — 적 {e.id} ({e.pos.x:F0},{e.pos.z:F0}) {e.dist:F1}칸, 적 체력 {e.health}/{e.maxHealth}. 내 체력 {o.health}/{o.maxHealth}. {weaponNote} {FightNote(weapon, e, o.health, AIVitals.Defense(server, player), o.maxHealth)}{mate} 처치·대상 소실 또는 직접 중단·전환을 고를 때까지 계속.{(kf != "" ? " " + kf : open ? "" : " 지금 보이는 열린 길로는 닿지 않음.")}{(er.kind == ReachKind.Door ? " " + AIDoorPass.NoSwingNote : "")} {OwnReach(et, er, e.dist)}", pred = bpred });
                    if (mateNote != "") lEnemy[lEnemy.Count - 1].desc += " " + mateNote;   // D2: offered because it targets the host / a teammate
                }
                // 재검수 R2b: the running attack on this enemy waits for its door step's close and the close is blocked (an
                // enemy's body in the door or on the press spot, or hit since the door opened): the code does not end the
                // wait — "hit now" is an option of its own (choosing the same attack would only continue the wait)
                if (k == curKey && cur is AttackSkill ak && !ak.NoDoorWait)
                {
                    if (doorBlocked == null)
                    {
                        var pos = new List<(float x, float y)>(); foreach (var x in o.enemies) pos.Add((x.pos.x, x.pos.z));
                        doorBlocked = AIBody.DoorBlockedNote(pos, o.health);
                    }
                    if (doorBlocked != "")
                        lEnemy.Add(new AICandidate { kind = "attacknow", key = "attacknow:" + e.entity.Index, entity = e.entity, tile = et, targetLabel = e.id.ToString(),
                            desc = $"지금 치기(문 열린 채) — 적 {e.id} {e.dist:F1}칸, 적 체력 {e.health}/{e.maxHealth}, 내 체력 {o.health}/{o.maxHealth}. {doorBlocked} 지금 하는 공격은 닫기를 먼저 마치려고 치지 않고 기다리는 중. 이것을 고르면 문 지나기를 멈추고 닿는 대로 바로 침; 문은 열린 채 남음(열린 문은 적도 지나감; 나중에 문 닫기 후보로 닫을 수 있음).{(er.touch ? " 사이에 막힌 것 없음." : " 지금은 사이가 막혀 있어 닿으면 침.")}" });
                }
                if (!open)
                {
                    if (er.kind == ReachKind.Open || er.kind == ReachKind.Door) continue;
                    // a tunnel already running toward this enemy is the "continue" option (the enemy's tile changes as it
                    // moves, which made a new dig key every call)
                    if (cur is TunnelSkill && curDig.HasValue && math.cmax(math.abs(curDig.Value - et)) <= 4) continue;
                    // N10 (재실기 2026-11-09, #311 t1010.6 dug toward an unaware enemy 12.7 tiles away): digging toward an
                    // enemy opens a fight, so it follows D2 like the attack — not toward one that has not noticed this AI
                    // (unaware: in the held line; one that cannot be reached is asked here, its note is in the blocked targets)
                    if (unaware || cannot && k != curKey && !AICombatOptions.MayOpenFight(server, player, e, er)) continue;
                    foreach (var step in AheadOpen(et)) yield return step;
                    var openWay = OpenPlanC(server, player, et, out _);
                    if (openWay != null && !openWay.partial && openWay.Open) continue;
                    bool hasOpenNeighbor = false;
                    foreach (var dlt in new[] { new int2(0, 1), new int2(0, -1), new int2(1, 0), new int2(-1, 0) })
                    {
                        int2 nt = et + dlt;
                        if (!tr.Walkable(nt) || tr.HasWall(nt, out _, out _, out _) || (objB != null && objB.Contains(nt))) continue;
                        foreach (var step in AheadOpen(nt)) yield return step;
                        var nw = OpenPlanC(server, player, nt, out _);
                        if (nw != null && !nw.partial && nw.Open) { hasOpenNeighbor = true; break; }
                    }
                    if (hasOpenNeighbor) continue;
                    var plan = PlanC(server, player, et, out string why);
                    if (plan != null && plan.walls.Count > 0)
                    {
                        var edgeW = AIPlaceGoal.DigEdge(plan);
                        lDig.Add(new AICandidate { kind = "dig", key = $"dig:{et.x},{et.y}", tile = et, entity = e.entity, digOpenEnough = true, digCombat = true, targetLabel = $"적 {e.id}",
                            digEdgeOk = edgeW.ConvertAll(q => new int2(q.t.x, q.t.y)),
                            desc = $"파 들어가기 — 적 {e.id} ({et.x},{et.y}) 쪽으로 {plan.BlockSummary()} 뚫어 길 열기, 추정 타격 {plan.totalHits}회. 길이 열리면 끝(공격은 따로).{AIPlaceGoal.EdgeText(plan, edgeW)}" });
                    }
                }
            }
        }

        // 전투-근접결함 retreat wording: the enemies near the route's first tiles and the nearest enemy after me with the speeds —
        // the same facts on the normal and the combat surface (the combat menu no longer adds its straight-line ones to it)
        // 전투-근접결함 retreat / keep-away wording: the enemies near the walk's first tiles (its own way, not the straight
        // line) and the nearest enemy after me with the speeds — the same facts on the normal and the combat surface (the
        // combat menu no longer adds straight-line ones). `pts`: the way's points after my position (null: no way known).
        string WayFacts(List<(float x, float y)> pts)
        {
            var sb = new StringBuilder();
            if (pts != null && pts.Count > 0)
            {
                var path = new List<(float x, float y)> { (o.pos.x, o.pos.z) }; path.AddRange(pts);
                var foes = new List<(float x, float y)>(); foreach (var e in o.enemies) foes.Add((e.pos.x, e.pos.z));
                var parts = new List<string>();
                foreach (var (fi, off) in AIHeading.NearPath(path, foes)) parts.Add($"{o.enemies[fi].id} {o.enemies[fi].dist:F1}칸(길에서 {off:F1}칸)");
                sb.Append(AIHeading.WayEnemies(string.Join(", ", parts)));
            }
            SeenEnemy aware = null;
            foreach (var a in Aware) { var e = o.enemies.Find(x => x.id.ToString() == a.id && math.abs(x.dist - a.dist) < 0.05f); if (e != null && (aware == null || e.dist < aware.dist)) aware = e; }
            if (aware != null) sb.Append(' ').Append(AICombatMode.Speeds(aware.id.ToString(), AIEnemyTell.SpeedOf(aware), AIBody.WalkSpeed));
            return sb.ToString();
        }
        // the way of a walk option of this build (its points after my position) by key: the keep-away BFS way, the retreat
        // route — the combat menu's half-second point and the F7 facts read the same way
        readonly Dictionary<string, List<(float x, float y)>> _ways = new Dictionary<string, List<(float x, float y)>>();
        public List<(float x, float y)> WayOf(string key) => key != null && _ways.TryGetValue(key, out var w) ? w : null;
        static List<(float x, float y)> WayPoints(List<(int x, int y)> bfsWay)
        {
            if (bfsWay == null || bfsWay.Count < 2) return null;
            var l = new List<(float x, float y)>(); for (int i = 1; i < bfsWay.Count; i++) l.Add((bfsWay[i].x, bfsWay[i].y)); return l;
        }
        static List<(float x, float y)> RoutePoints(TunnelPlan route)
        {
            if (route == null || route.path.Count == 0) return null;
            var l = new List<(float x, float y)>(); foreach (var t in route.path) l.Add((t.x, t.y)); return l;
        }
        // crossfill2 검수5 M2: the walking retreat kept open by the home map (a pocket's leg, no old edge leg) — the home map's way, the one the walk
        // takes (RetreatSkill.NextLeg), as the option's route: its tiles, its time; null: the map answers no way now
        static TunnelPlan HomeWayPlan(int2 me, int2 spawn)
        {
            var way = AIHomePath.ReadyWay(me, spawn, 4096, out int total, out bool reached);
            if (way == null || way.Count == 0) return null;
            var p = new TunnelPlan { walkOnly = true, partial = !reached, estRestTiles = reached ? 0 : math.max(0, total - way.Count) };
            foreach (var t in way) p.path.Add(new int2(t.x, t.y));
            return p;
        }

        // 모드성능 S2 (설계 3-② 1): the retreat option's route searches (CombatOptions: OpenPlanC to the retreat point), measured
        // ahead in steps right before it — the same point and condition read the same way (a point that moved by then is
        // searched there as before)
        public IEnumerable<int> CombatRetreatAhead()
        {
            if (o.enemies.Count == 0) yield break;
            int2 spawn = AIBaseInside.RetreatPoint(server, player, out _, out _);
            bool baseIn = AIBaseInside.InShape(spawn);
            bool meIn = baseIn && AIBaseInside.InShape(me);
            if ((math.distance(o.pos.xz, (float2)spawn) > 4f || baseIn && !meIn) && $"retreat:{spawn.x},{spawn.y}" != curKey)
                foreach (var step in AheadRetreat(spawn)) yield return step;   // (검수5 I1: OpenPlanC's, and the walk-only plan when the option asks it)
        }

        // At low health (the step rules' R1 line) with no retreat and no near keep-away offered, an enemy with a way here within
        // the R1 stop (DangerEndTiles) — targeting or not — gets a far keep-away: away from every enemy in view until the nearest is
        // DangerEndTiles off (KeepAwaySkill.FarKey). R1 takes it when the way to the retreat point is shut.
        static readonly StepScriptParams _stepP = new StepScriptParams();
        void CombatAwayFar()
        {
            if (o.enemies.Count == 0 || o.maxHealth <= 0 || o.health > o.maxHealth * _stepP.FleeHpStart) return;
            if (lCombat.Exists(c => c.kind == "retreat" || c.kind == "away") || curKey == KeepAwaySkill.FarKey) return;
            SeenEnemy near = null;
            foreach (var x in o.enemies)
                if (x.dist <= _stepP.DangerEndTiles && !AIEdge.LastAssessedNoWay(x.entity) && !AIApproachRules.IsPassing(x.entity) && (near == null || x.dist < near.dist)) near = x;
            if (near == null) return;
            if (!KeepAwaySkill.PickTile(server, player, KeepAwaySkill.FarDist, out int2 to, out float gain, out var away)) return;
            var pts = WayPoints(away);
            if (pts != null) _ways[KeepAwaySkill.FarKey] = pts;
            lCombat.Add(new AICandidate { kind = "away", key = KeepAwaySkill.FarKey, tile = to,
                desc = $"멀리 벗어나기(물러날 곳으로 가는 열린 길이 없을 때) — 보이는 적 모두에게서 {KeepAwaySkill.FarDist:F0}칸 넘게 떨어질 때까지 열린 칸 ({to.x},{to.y}) 쪽으로 감(가장 가까운 적 {near.id} {near.dist:F1}칸; 약 {gain:F1}칸 더 멀어짐). 그동안 공격 안 함. {KeepAwaySkill.FarSeconds:F0}초가 지나거나 더 멀어질 칸이 없으면 끝.{WayFacts(pts)}" });
        }

        public void CombatOptions()
        {
            // combat options (v2 §4): keep distance from the nearest enemy, retreat to the base (AIBaseInside.RetreatPoint), eat a healing
            // item. Offered whenever an enemy is in view (or health is not full, for eating); the model chooses. The running
            // one is offered only as "continue" (no second copy under its own name), and each says what it is good for so
            // the short step-away and the leave-the-fight retreat are not two names for the same move.
            using (AIFrameProf.S("cand.combat.threat")) inCombat = AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange);   // 단계 3: only enemies that can come (or can hit now)   // 모드성능2 R0: the sub-sections of cand.combat
            // one keep-away option for the whole fight (away from every enemy in view), whichever enemy is nearest
            if (o.enemies.Count > 0 && o.enemies[0].dist < 4.5f)
            {
                var e = o.enemies[0];
                string k = KeepAwaySkill.NearKey;
                int close = o.enemies.FindAll(x => x.dist < 5f).Count;
                string apred = "";
                if (k != curKey && KeepAwaySkill.PickTile(server, player, 5f, out int2 to, out float gain, out var away))
                {
                    // re-review 3: the option reads the BFS way the skill walks (heading = its 5th tile, the enemies near it)
                    var awayPts = WayPoints(away);
                    int2 awayHead = away != null && away.Count > 1 ? new int2(away[math.min(AIPostExit.HeadAt + 1, away.Count - 1)].x, away[math.min(AIPostExit.HeadAt + 1, away.Count - 1)].y) : to;
                    if (awayPts != null) _ways[k] = awayPts;
                    lCombat.Add(new AICandidate { kind = "away", key = k, tile = to,
                        desc = brute != null ? $"거리 벌리기(짧게, 싸움터에 남음) — 3초 동안 보이는 적 모두에게서 5칸 이상 떨어져 있기: 먼저 열린 칸 ({to.x},{to.y})로 감(가장 가까운 적 {e.id} {e.dist:F1}칸; 약 {gain:F1}칸 더 멀어짐), 적이 다시 다가오면 다른 열린 칸으로. 그동안 공격 안 함. 3초가 지나거나 {Settings().combatRange:F0}칸 안에 적이 없어지거나 더 멀어질 칸이 없으면 끝(언제든 다른 행동으로 바꿀 수 있음).{Toward(o, awayHead)}{WayFacts(awayPts)} {BruteFacts(new V2(to.x, to.y), -1f, "첫 칸까지", out apred)}" : $"거리 벌리기(짧게, 싸움터에 남음) — 3초 동안 보이는 적 모두에게서 5칸 이상 떨어져 있기: 먼저 열린 칸 ({to.x},{to.y})로 감(지금 가장 가까운 적 {e.id} {e.dist:F1}칸{(close > 1 ? $", 5칸 안 적 {close}마리" : "")}; 가장 가까운 적이 약 {gain:F1}칸 더 멀어짐), 적이 다시 다가오면 다른 열린 칸으로. 그동안 공격 안 함. 3초가 지나거나 {Settings().combatRange:F0}칸 안에 적이 없어지거나 더 멀어질 칸이 없으면 끝(언제든 다른 행동으로 바꿀 수 있음). {AIVitals.AwayNote(e.id)} {TakenNote(e.id, AIVitals.Defense(server, player), o.maxHealth)}{Toward(o, awayHead)}{WayFacts(awayPts)}" });
                }
                if (apred != "" && lCombat.Count > 0 && lCombat[lCombat.Count - 1].kind == "away") lCombat[lCombat.Count - 1].pred = apred;
            }
            if (o.enemies.Count > 0)
            {
                // the retreat point is a walkable tile (AIBaseInside.RetreatPoint) — with the main base's range, inside it (through a
                // door when the AI is outside); without, the Chebyshev-2 ring round the base point (its (0,-2) first). The spawn pad tiles
                // (round the core) are never the point: the game's path search does not reach them.
                int2 spawn; string rlabel; EnemyReach rhow;
                using (AIFrameProf.S("cand.combat.retreat")) spawn = AIBaseInside.RetreatPoint(server, player, out rlabel, out rhow);
                bool baseIn = AIBaseInside.InShape(spawn);
                bool meIn = baseIn && AIBaseInside.InShape(me);
                string k = $"retreat:{spawn.x},{spawn.y}";
                if ((math.distance(o.pos.xz, (float2)spawn) > 4f || baseIn && !meIn) && k != curKey)
                {
                    // 검수 F1: the retreat only walks — the open known route (nothing to mine or break), even when breaking a
                    // jar or a root object on the way would be shorter; the dig plan only tells what blocks when there is none
                    var rp = OpenPlanC(server, player, spawn, out string rwhy);
                    // crossfill2 검수5 I1 (HEAD 결정 2026-11-25): a leg into a pocket (ShutLeg: the known ground ends at water / walls) goes
                    // back to the old edge gate's leg (the dig plan's when it walks open, else the walk-only plan's); the walk takes the
                    // same (RetreatSkill.OldLeg, TunnelPlan.RetreatWalk)
                    if (rp != null && rp.ShutLeg) rp = TunnelPlan.RetreatWalk(rp, () => PlanC(server, player, spawn, out _, walkOnly: true));
                    // crossfill2 F1 (실기 3 P1:2410→2416): a pocket's leg with no old edge leg is no open way unless the home map, which the retreat
                    // walks, has one (else the walk failed at once: "길 없음")
                    var walk = rp;   // the pocket's end is used in the blocked note
                    var homeRoute = rp != null && rp.ShutLeg ? HomeWayPlan(me, spawn) : null;
                    bool homeWay = homeRoute != null;
                    if (homeWay) rp = homeRoute;
                    bool hasOpenPlan = TunnelPlan.WalkOpen(rp, false) && rp.Open && rp.path.Count > 0;
                    bool needsWaypoint = RetreatSkill.NeedsKnownFirstLeg(o.pos, spawn);
                    bool openWay = hasOpenPlan && (!rp.partial && !needsWaypoint
                        || RetreatSkill.TryKnownWaypoint(server, tr, o.pos, objB, me, (me, rp.path), out _));
                    if (!openWay) rp = PlanC(server, player, spawn, out rwhy);
                    bool doorWay = !openWay && !needsWaypoint && baseIn && !meIn && rhow.kind == ReachKind.Door;
                    string where = baseIn ? (meIn ? $"{rlabel} ({spawn.x},{spawn.y})" : $"기지 안으로 돌아가기 — 안쪽 칸 ({spawn.x},{spawn.y})") : $"{rlabel} ({spawn.x},{spawn.y})";
                    if (openWay && RoutePoints(rp) is List<(float x, float y)> rpts) _ways[k] = rpts;   // re-review: the menu and F7 read the route
                    if (openWay || doorWay)
                        lCombat.Add(new AICandidate { kind = "retreat", key = k, tile = spawn, targetLabel = rlabel, retreatInside = baseIn, retreatRoute = (me, openWay ? rp.path : null), progress = AIBaseGuard.CountsAsGoalProgress("retreat"),
                            // 전투-근접결함 retreat wording (scope handed over 2026-11-10): what it does and when it stops, then the
                            // facts at the end — the heading and the enemies near the route's first tiles (the route itself, not
                            // the straight line to the spawn), the nearest enemy after me with the speeds. Out: the use advice
                            // ("이 싸움을 이기기 어려워 벗어날 때", T7) and "적이 따라오는지는 모름" (the speeds say what is known).
                            desc = $"물러나기(싸움을 떠남) — {where}까지 {(openWay ? $"{(rp.partial ? "열린 아는 첫 구간" : "열린 아는 길")} {rp.path.Count}칸, 예상 약 {rp.EstimatedSeconds:F0}초{(rp.partial ? "(어림한 나머지 포함)" : "")}" : $"{AIBaseGuard.ReachText(rhow, false)}, 예상 약 {math.max(1, rhow.steps) / AIBody.WalkSpeed:F0}초")}. 가는 동안 공격·목표 일 안 함. {(baseIn ? "기지 안쪽에 들어간 뒤 " : "")}10칸 안에 보이는 적이 2초 없으면(4칸 이상 움직인 뒤) 또는 도착하면 멈춤.{Toward(o, openWay && rp.path.Count > 0 ? rp.path[math.min(AIPostExit.HeadAt, rp.path.Count - 1)] : spawn)}{WayFacts(openWay ? RoutePoints(rp) : null)}{(openWay ? rp.FarNote(false) : "")}{(homeWay && !ReferenceEquals(rp, walk) ? $" 목표 쪽 아는 땅 끝 ({walk.gate.x},{walk.gate.y})은 막다른 곳({walk.frontWords})이라 위 길은 집 거리 지도의 열린 길(물러나기가 실제로 걷는 길)." : "")}" });   // 모드성능 S4: a far retreat point — the first leg here (the walk itself reads the home map)
                    if (openWay && brute != null && rp.path.Count > 0)
                    {
                        var rc = lCombat[lCombat.Count - 1]; int2 r3 = rp.path[math.min(2, rp.path.Count - 1)];
                        rc.desc += " " + BruteFacts(new V2(r3.x, r3.y), -1f, "처음 몇 칸까지", out string rpred); rc.pred = rpred;
                    }
                    else if (!openWay && !doorWay) blocks.Add($"{(baseIn ? "기지 안으로 물러나기" : "코어로 물러나기")} ({spawn.x},{spawn.y}): {(walk != null && walk.ShutLeg ? $"열린 길 없음(아는 땅 끝 ({walk.gate.x},{walk.gate.y})에서 막힘: {walk.frontWords})" : hasOpenPlan ? "지금 걸음을 시작할 아는 구간 없음" : rp == null ? rwhy : $"열린 길 없음({rp.BlockCount()})")}{(baseIn ? $"; {AIBaseGuard.ReachText(rhow, false)}" : "")}");
                    // crossfill2 (사용자 결정 2026-11-25 "물러나기 할때도 필요하면 메우면서 가는게 빠르면 그렇게"): the retreat that fills
                    // water / pits (no wall mined, nothing broken: digFillOnly) when that way's time (the fills counted: EstimatedSeconds) is shorter than
                    // the open way round, or there is none; the blocks checked as any fill plan (PlanJob: too few → the plan without fills, no fill tile)
                    if (!doorWay && !(cur is TunnelSkill rft && rft.FillRetreat && rft.Key == $"dig:{spawn.x},{spawn.y}"))   // crossfill2 F3: running, it is the "continue" (CombatChoices), no second copy
                    {
                        // crossfill2 검수5 M3: the same rule — a pocket's leg goes back to its old edge leg when that mines and breaks nothing
                        // (the fill walk takes the same: TunnelSkill.NextStep); none: the pocket's leg stays (it fills on to the known ground's end and
                        // looks again there — the facts said, FarNote). Far leg off: the plan as before
                        var fp = (openWay ? PlanC(server, player, spawn, out _) : rp)?.RetreatLeg;
                        if (TunnelPlan.FillRetreat(fp, openWay ? rp : null))   // (crossfill2 F2: the same rule, run by merge-search crossfill C10)
                        {
                            string fk = $"dig:{spawn.x},{spawn.y}";
                            if (RoutePoints(fp) is List<(float x, float y)> fpts) _ways[fk] = fpts;   // 재검수 S-a: its way for the menu's half-second point
                                lCombat.Add(new AICandidate { kind = "dig", key = $"dig:{spawn.x},{spawn.y}", tile = spawn, targetLabel = rlabel, digFillOnly = true, progress = AIBaseGuard.CountsAsGoalProgress("retreat"),
                                    desc = $"{AICombatMode.FillRetreatName} — {where}까지 길 {fp.path.Count}칸, 예상 약 {fp.EstimatedSeconds:F0}초(메우는 시간 포함){(openWay ? $" — 걸어서 돌아가는 열린 길 {rp.path.Count}칸·약 {rp.EstimatedSeconds:F0}초보다 빠름" : " — 걸어서 가는 열린 길 없음")}. 물러날 곳에 닿을 때까지 걷고 메움(다른 행동을 고르면 멈춤). 메울 칸마다 그 앞에서 멈춰 서서 놓음(한 칸 약 0.5초).{(fp.ShutLeg || fp.shutEdge ? fp.FarNote(false) : "")}" });
                            if (brute != null && fp.path.Count > 0)   // 재검수 S-a: the enemies near its first tiles, as the walking retreat says them
                            {
                                var fc = lCombat[lCombat.Count - 1]; int2 f3 = fp.path[math.min(2, fp.path.Count - 1)];
                                fc.desc += " " + BruteFacts(new V2(f3.x, f3.y), -1f, "처음 몇 칸까지", out string fpred); fc.pred = fpred;
                            }
                        }
                    }
                }
            }
            CombatAwayFar();
            if (o.health < o.maxHealth)
            {
                var runningFx = AIItems.RunningConditions(server, player);   // 사실 수정 2026-11-09: the game's running food effect, else the old "ate N s ago"
                foreach (var hi in AIItems.HealingInInventory(server, player))
                {
                    string k = $"eat:{hi.id}";
                    if (k == curKey) continue;
                    lCombat.Add(new AICandidate { kind = "eat", key = k, itemId = hi.id, itemVariation = hi.variation, combatHeal = true,
                        desc = $"먹기 — {hi.id}({hi.info}), 가방에 {hi.count}개. 손에 들고 먹는 데 약 0.5~1초, 그동안 공격 안 함. 내 체력 {o.health}/{o.maxHealth}.",
                        // FINAL2: the running effect is the last sentence (after ChoiceTails' health / enemy facts)
                        factTail = AIItems.RunningTail(server, player, hi.id, hi.variation, runningFx) is string rt && rt != "" ? rt : AIVitals.AteRecently(hi.id, Time.realtimeSinceStartup, out float ago) && ago < 25f ? $" 같은 것을 {ago:F0}초 전에 먹었음(효과가 아직 이어지는 중일 수 있고, 겹쳐지는지는 모름)." : "" });
                    if (brute != null)
                    {
                        var ec = lCombat[lCombat.Count - 1];
                        ec.desc += " " + BruteFacts(new V2(o.pos.x, o.pos.z), bDelay + 1.0f, "먹는 동안 제자리", out string epred); ec.pred = epred;
                    }
                }
            }
            _inCombat = inCombat;
        }

        // ---- combat stage 2: the close fight with a charging enemy (now: MushroomBrute) within combat range
        // (work/2026-11/2026-11-05-전투-적용-계획.md). Only then: the charge observation, the knowledge line and the short
        // options (one swing / walk into reach / hold / enemy-relative moves of 1 tile in 8 directions and 2-3 tiles), each
        // with the same facts: time to its end, the vulnerability left then and the distance then, and the predicted charge
        // outcome with its assumptions. Options are left out only when the way is blocked or the end point is the enemy's
        // body or another option's end point; never for being dangerous. The program does not dodge by itself.
        void FindBrute()
        {
            brute = null; bv = null; BC._bruteObs = "";
            var e = o.enemies.Find(x => AIChargeWatch.IsCharger(x.id) && x.dist <= Settings().combatRange);
            if (e == null) return;
            bv = AIChargeWatch.View(e.entity, player, out bChargeN);
            if (bv == null) return;
            brute = e;
            float lat = Latencies.Count > 0 ? Pct(0.5f) : 0.27f;
            bDelay = lat + AIChargeMath.StartDelay;
            var trr = tr; var ob = objB; var memo = new Dictionary<int2, bool>();   // the predictions read the same tiles many times
            blockedV = p =>
            {
                var t = new int2((int)math.round(p.x), (int)math.round(p.y));
                if (!memo.TryGetValue(t, out bool bl)) { bl = !trr.Walkable(t) || (ob != null && ob.Contains(t)); memo[t] = bl; }
                return bl;
            };
            // the charge prediction: the same set without tiles held only by critters (fireflies: R3 run, a YellowFirefly in front
            // of the brute made the prediction stop after 0.6 tiles); walking keeps them (blockedV)
            var pl = player; var cmemo = new Dictionary<int2, bool>();
            chargeBlockedV = p =>
            {
                var t = new int2((int)math.round(p.x), (int)math.round(p.y));
                if (!cmemo.TryGetValue(t, out bool bl)) { bl = blockedV(p) && !(trr.Walkable(t) && AIObjects.CritterOnly(pl, t)); cmemo[t] = bl; }
                return bl;
            };
        }

        // Review F2: what a predicted charge runs into at p (the same blocked set: a non-walkable tile or a tile of an object
        // with a collider, or a tile where a walk got stuck), for the sentence and the code.
        AIChargeMath.StopWhat StopAt(V2 p)
        {
            var t = new int2((int)math.round(p.x), (int)math.round(p.y));
            if (objB != null && objB.Contains(t))
                return AIObjects.ObjectAt(player, t, out ObjectID id) ? new AIChargeMath.StopWhat(AIChargeMath.StopKind.Object, id.ToString()) : new AIChargeMath.StopWhat(AIChargeMath.StopKind.Stuck);
            if (tr.HasWall(t, out _, out _, out _)) return new AIChargeMath.StopWhat(AIChargeMath.StopKind.Wall);
            if (!tr.Walkable(t)) return new AIChargeMath.StopWhat(AIChargeMath.StopKind.Tile, tr.Top(t).tileType.ToString());
            return new AIChargeMath.StopWhat(AIChargeMath.StopKind.Unknown);
        }

        // TEST ONLY: a predicted stop within a tile of the brute (S2 ② R2 #1: predicted 0.0-0.1 tiles, it ran 4.7) — what
        // was there, once per charge and tile, to find out what the prediction counts as a stop.
        static readonly HashSet<string> _nearStops = new HashSet<string>();
        void NoteNearStop(ChargePrediction r, AIChargeMath.StopWhat w)
        {
            if (!AITestSwitches.Test || !r.stops || r.stopsAtMe || r.runTiles >= 1f) return;
            var t = new int2((int)math.round(r.stopAt.x), (int)math.round(r.stopAt.y));
            string k = $"{brute.entity.Index}:{bChargeN}:{t.x},{t.y}";
            if (_nearStops.Count > 500) _nearStops.Clear();
            if (!_nearStops.Add(k)) return;
            AIPlayerSpikeMod.Log($"TEST-ONLY charge stop predicted near the brute: e={brute.entity.Index} #{bChargeN} brute ({bv.pos.x:F2},{bv.pos.y:F2}) run {r.runTiles:F2} at ({r.stopAt.x:F2},{r.stopAt.y:F2}) tile ({t.x},{t.y}) what={w.kind}:{w.name ?? "-"} walkable={tr.Walkable(t)} top={tr.Top(t).tileType} object={(objB != null && objB.Contains(t))} critterOnly={AIObjects.CritterOnly(player, t)}");
        }

        static string DirOf(V2 v) => math.abs(v.x) >= math.abs(v.y) ? (v.x >= 0 ? "동" : "서") : (v.y >= 0 ? "북" : "남");

        bool ClearWay(V2 a, V2 b)
        {
            float len = (b - a).Len;
            if (len < 1e-3f) return true;
            for (float s = 0.25f; s < len + 0.13f; s += 0.25f) { var p = a + (b - a) * (math.min(s, len) / len); if (blockedV(p)) return false; }
            return true;
        }

        // "돌진선: … 시간: … 예상: …" for an option that ends at `dest` (seconds < 0: walk time from now incl. the delay).
        string BruteFacts(V2 dest, float seconds, string label, out string code, float delay = -1f, bool chase = false)
        {
            code = "";
            if (brute == null) return "";
            if (delay < 0f) delay = bDelay;
            V2 me = new V2(o.pos.x, o.pos.z), bp = bv.pos;
            if (seconds < 0f) seconds = delay + (dest - me).Len / AIChargeMath.Walk;
            var sb = new StringBuilder();
            if (bv.phase == ChargePhase.Anticipation || bv.phase == ChargePhase.Charging)
            {
                float gNow = AIChargeMath.LineGap(bv, me, out _), gDest = AIChargeMath.LineGap(bv, dest, out bool ahead);
                sb.Append($"돌진선(지금 방향 기준): 지금 선 중심에서 {AIChargeMath.F1(gNow)}칸 → {label} {AIChargeMath.F1(gDest)}칸{(ahead ? "" : "(야수 뒤쪽)")}. ");
            }
            sb.Append(AIChargeMath.TimeText(seconds, bv, (dest - bp).Len, HitOnceSkill.Reach));
            if (bv.phase == ChargePhase.Anticipation || bv.phase == ChargePhase.Charging)
            {
                // an action that follows the enemy (the continuing attack) is predicted along its own path (③ fix)
                var r = chase ? AIChargeMath.PredictChase(bv, me, delay, HitOnceSkill.Reach, chargeBlockedV) : AIChargeMath.Predict(bv, me, dest, delay, chargeBlockedV);
                bool follows = bv.phase == ChargePhase.Anticipation && bv.aimAtMe && AIChargeMath.LockIn(bv) > 0f;
                var what = r.stops && !r.stopsAtMe ? StopAt(r.stopAt) : default;
                NoteNearStop(r, what);
                sb.Append(' ').Append(AIChargeMath.OutcomeText(r, delay, follows, true, chase ? $"공격은 적을 따라 걸어 {HitOnceSkill.Reach:F1}칸 안에서 휘두름" : null, what));
                code = AIChargeMath.Code(r, what);
            }
            else if (bv.phase == ChargePhase.Ready || bv.phase == ChargePhase.Recover)
            {
                V2 d = (dest - bp).Len > 0.3f ? (dest - bp).Norm : (me - bp).Norm;
                float open = AIChargeMath.OpenBehind(dest, d, 8f, chargeBlockedV);
                var what = open > 8f ? default : StopAt(dest + d * open);
                sb.Append(' ').Append(AIChargeMath.NextChargeText(open, 8f, true, what));
                code = open > 8f ? "next:none" : $"next:{AIChargeMath.StopCode(what)}{AIChargeMath.F1(open)}";
            }
            else code = bv.phase == ChargePhase.Vulnerable ? $"vuln{AIChargeMath.F1(bv.vulnLeft - seconds)}" : "other";
            return sb.ToString();
        }

        // Along the straight move me -> dst after `delay`: when the body is first farther than the hit reach from the charge
        // line as it points now (anticipation / charging only).
        string ExitText(V2 me, V2 dst, float delay)
        {
            if (bv.phase != ChargePhase.Anticipation && bv.phase != ChargePhase.Charging) return "";
            float len = (dst - me).Len;
            if (AIChargeMath.LineGap(bv, me, out _) > AIChargeMath.HitReach) return "지금 이미 돌진선(지금 방향 기준) 밖.";
            for (float sDist = 0.05f; sDist <= len + 1e-3f; sDist += 0.05f)
            {
                var p = me + (dst - me) * (sDist / math.max(len, 1e-3f));
                if (AIChargeMath.LineGap(bv, p, out _) > AIChargeMath.HitReach) return $"약 {delay + sDist / AIChargeMath.Walk:F2}초 뒤 지금 돌진선(지금 방향 기준)에서 {AIChargeMath.HitReach:F2}칸 밖으로 나감.";
            }
            return "도착해도 지금 돌진선(지금 방향 기준) 안.";
        }

        string BruteDmgText()
        {
            if (bv.phase != ChargePhase.Vulnerable) return "1(취약 아님: 한 번에 최대 1)";
            if (weapon != ObjectID.None && AIVitals.WeaponData(server, weapon, out int dmg, out _)) return $"약 {dmg}(취약 중: 제한 없음, {weapon} 게임 자료 기본 피해{(_weaponBroken ? ", 부서진 무기라 크게 줄어듦" : "")})";
            return "취약 중이라 제한 없음(무기 피해 모름)";
        }

        string BruteAttackDesc(SeenEnemy e, bool open, string mate, out string code)
        {
            V2 me = new V2(o.pos.x, o.pos.z), bp = new V2(e.pos.x, e.pos.z);
            V2 dest = e.dist <= HitOnceSkill.Reach ? me : bp + (me - bp).Norm * 1.1f;
            float swing = AIMotion.CooldownOf(weapon) > 0f ? AIMotion.CooldownOf(weapon) : 0.4f;
            float first = bDelay + (dest - me).Len / AIChargeMath.Walk + AIMotion.SwingLeft + swing;
            return $"공격(계속) — 적 {e.id} ({e.pos.x:F0},{e.pos.z:F0}) {e.dist:F1}칸, 적 체력 {e.health}/{e.maxHealth}. 내 체력 {o.health}/{o.maxHealth}. {weaponNote} 휘두르는 거리 밖이면 다가가고 안이면 계속 휘두름(돌진이 와도 계속), 처치·대상 소실 또는 직접 중단·전환을 고를 때까지 계속. 한 타 예상 피해: 지금 {BruteDmgText()}.{mate}{(open ? "" : " 지금 보이는 열린 길로는 닿지 않음.")} {BruteFacts(dest, first, e.dist <= HitOnceSkill.Reach ? "제자리(첫 휘두르기 끝까지)" : "다가간 자리(첫 휘두르기 끝까지)", out code, -1f, true)}";
        }

        // N4 (user decision 가, 2026-11-09): an enemy that passed the combat entry rule in this build — CombatOptions assessed
        // every enemy within combat range just before (AIEdge.ObserveAnyThreat; a non-threat is remembered as cannot-come),
        // the same reading as the call's enemy set and the preparation's threat set
        bool CombatThreat(SeenEnemy x) => x.dist <= Settings().combatRange && !AIEdge.LastAssessedCannotCome(x.entity);

        public void Brute()
        {
            lBrute = new List<AICandidate>();
            lBrute.AddRange(AICombatOptions.Candidates(server, player, o, curKey, CombatThreat));
            if (brute == null) return;
            var e = brute;
            V2 me = new V2(o.pos.x, o.pos.z), bp = new V2(e.pos.x, e.pos.z);
            V2 fwd = (bp - me).Norm; if (fwd.Len < 0.5f) fwd = new V2(1f, 0f);
            V2 left = fwd.Left;
            // a running short action keeps its place (as "continue") in the fixed order
            string ck = curKey.Contains(":") ? curKey.Substring(0, curKey.IndexOf(':')) : curKey;
            AICandidate cont = lCont.Count == 1 && AIRunGate.IsShort(ck) ? lCont[0] : null;
            if (cont != null) lCont.Clear();
            bool placed = false;
            // D2: the brute's hit / approach / composite hits only when it has noticed this AI or a combo on it runs
            string bruteNote = ""; bool bruteFight = curKey.StartsWith("combo:") || AICombatOptions.MayOpenFight(server, player, e, out bruteNote);
            bool bruteThreat = CombatThreat(e);
            void Put(AICandidate c)
            {
                if (cont != null && c.key == curKey) { if (!placed) { lBrute.Add(cont); placed = true; } return; }
                if (c.key == curKey) return;
                if (!bruteFight && AIFirstStrike.OpensFight(c.kind)) return;
                if (c.kind == "step" && !bruteThreat) return;   // N4: enemy-relative moves only around a combat threat
                if (bruteNote != "" && AIFirstStrike.OpensFight(c.kind)) c.desc += " " + bruteNote;
                lBrute.Add(c);
            }
            string wname = weapon == ObjectID.None ? "맨손" : weapon.ToString();
            if (e.dist <= HitOnceSkill.Reach)
            {
                float swing = AIMotion.CooldownOf(weapon) > 0f ? AIMotion.CooldownOf(weapon) : 0.4f, sl = AIMotion.SwingLeft;
                var c = new AICandidate { kind = "hit", key = "hit:" + e.entity.Index, entity = e.entity, tile = AIBody.TileOf(e.pos), obsAt = o.time };
                // 사실 수정 2026-11-09 (재실기 #162): the damage is the one at the landing time (answer delay + swing left + land 0.07 s,
                // as the composite hit says it), not the vulnerability now — "약 33" was said for a hit landing after the window
                c.desc = $"한 번 치기 — 버섯 야수 {e.dist:F1}칸에게 {wname} 휘두르기 1회(맞든 빗나가든 1회로 끝나고 바로 다시 판단). 휘두르기 {swing:F2}초{(sl > 0.01f ? $", 앞 휘두르기가 {sl:F2}초 남아 그 뒤 시작" : "")}. 맞는 때 약 {bDelay + sl + 0.07f:F2}초, 이번 타격 예상 피해: {DmgAt(bDelay + sl + 0.07f)}. 그동안 제자리. {BruteFacts(me, bDelay + sl + swing, "제자리", out string p)}";
                c.pred = p; Put(c);
            }
            else
            {
                V2 dest = bp - fwd * 1.1f;
                if (ClearWay(me, dest))
                {
                    var c = new AICandidate { kind = "approach", key = "approach:" + e.entity.Index, entity = e.entity, tile = AIBody.TileOf(e.pos), dest = new float2(dest.x, dest.y), obsAt = o.time };
                    c.desc = $"사거리까지 접근 — 버섯 야수 쪽으로 약 {(dest - me).Len:F1}칸 걸어 휘두르는 거리({HitOnceSkill.Reach:F1}칸) 안에 들어가면 끝(치기는 따로 고름). 그동안 공격 안 함. {BruteFacts(dest, -1f, "도착지", out string p)}";
                    c.pred = p; Put(c);
                }
            }
            {
                var c = new AICandidate { kind = "hold", key = "hold", obsAt = o.time };
                c.desc = $"제자리 유지 — 서서 다음 판단까지 기다림(최대 {HoldSkill.Seconds:F0}초). 공격 안 함. {BruteFacts(me, bDelay + 0.3f, "제자리", out string p)}";
                c.pred = p; Put(c);
            }
            // enemy-relative moves: fixed order and keys (left before right, always)
            var dirs = new List<(string k, string name, V2 d, int n)>
            {
                ("toward", "적 쪽(다가가기)", fwd, 1), ("away", "뒤(멀어지기)", fwd * -1f, 1), ("left", "왼쪽", left, 1), ("right", "오른쪽", left * -1f, 1),
                ("frontleft", "왼쪽 앞(대각)", (fwd + left).Norm, 1), ("frontright", "오른쪽 앞(대각)", (fwd - left).Norm, 1),
                ("backleft", "왼쪽 뒤(대각)", (left - fwd).Norm, 1), ("backright", "오른쪽 뒤(대각)", (left * -1f - fwd).Norm, 1),
                ("left", "왼쪽", left, 2), ("right", "오른쪽", left * -1f, 2), ("left", "왼쪽", left, 3), ("right", "오른쪽", left * -1f, 3),
                ("away", "뒤(멀어지기)", fwd * -1f, 2), ("away", "뒤(멀어지기)", fwd * -1f, 3),
                ("backleft", "왼쪽 뒤(대각)", (left - fwd).Norm, 2), ("backright", "오른쪽 뒤(대각)", (left * -1f - fwd).Norm, 2),
            };
            var ends = new List<V2>();
            var stepOk = new Dictionary<string, (V2 dest, string name, int n)>();
            foreach (var d in dirs)
            {
                V2 dest = me + d.d * d.n;
                string key = $"step:{d.k}:{d.n}";
                if ((dest - bp).Len < 0.9f) continue;                       // the enemy's body
                if (!ClearWay(me, dest)) continue;                           // blocked on the way or at the end
                if (ends.Exists(x => (x - dest).Len < 0.01f)) continue;      // the same move as another option (same start, straight, same end)
                ends.Add(dest);
                float secs = bDelay + d.n / AIChargeMath.Walk;
                var c = new AICandidate { kind = "step", key = key, dest = new float2(dest.x, dest.y), tile = new int2((int)math.round(dest.x), (int)math.round(dest.y)), targetLabel = $"적 기준 {d.name} {d.n}칸", entity = e.entity, obsAt = o.time };
                c.desc = $"{(d.n == 1 ? "짧은 이동" : "긴 이동")}: 적 기준 {d.name} {d.n}칸 — ({dest.x:F1},{dest.y:F1})로 감({DirOf(d.d)}쪽). 걷기 약 {d.n / AIChargeMath.Walk:F2}초. 적과 거리 {e.dist:F1}→{(dest - bp).Len:F1}칸(적이 제자리일 때). {BruteFacts(dest, secs, "도착지", out string p)} 도착하거나 막히면 끝나고 바로 다시 판단(가는 중에도 바꿀 수 있음). 그동안 공격 안 함.";
                c.pred = p; Put(c);
                stepOk[key] = (dest, d.name, d.n);
            }
            Combos(e, me, bp, stepOk, Put);
            if (cont != null && !placed) lBrute.Insert(0, cont);
            // an action that ends before this request's answer comes: say so (its "continue" answer would then be dropped and
            // the body stands until the next answer — 50 times in the S2 run). A fact; the model chooses.
            bool endsFirst = false;
            if (cont != null && cur != null)
            {
                float rem = -1f; try { rem = cur.RemainingSeconds(server, player); } catch { }
                float ans = math.max(0.05f, bDelay - AIChargeMath.StartDelay);
                // 2026-11-06 계속하기 경고 문구: an action that ends first gets its own text (warning first, no "이어 하기" or
                // switching cost); the others keep the old remaining-time sentence
                // 2026-11-08 목표 계층 2단계 (user: remove the no-effect choices): an action that ends before this answer comes
                // is not offered as "continue" at all — that answer would be dropped and the body would stand.
                if (AIContinueText.EndsFirst(rem, ans)) { lBrute.Remove(cont); cont = null; }
                else if (rem >= 0f) cont.desc += AIContinueText.RemainingNote(rem, ans);
            }
            if (cont != null && cur is StepSkill st)
            {
                V2 dst = new V2(st.Dest.x, st.Dest.y), from = new V2(st.From.x, st.From.y);
                float leftT = (dst - me).Len / AIChargeMath.Walk;
                cont.desc += $" 진행: 지금까지 {(me - from).Len:F1}칸 옴, 남은 {(dst - me).Len:F1}칸(약 {leftT:F2}초).{(endsFirst ? AIContinueText.ForecastLabelEndsFirst : AIContinueText.ForecastLabel)}{ExitText(me, dst, 0f)} {BruteFacts(dst, leftT, "도착지", out string cp, 0f)}";
                cont.pred = cp;
            }
            if (cur is HitOnceSkill && curKey == "hit:" + e.entity.Index && e.dist <= HitOnceSkill.Reach)
            {
                float swing = AIMotion.CooldownOf(weapon) > 0f ? AIMotion.CooldownOf(weapon) : 0.4f, sl = AIMotion.SwingLeft;
                var c = new AICandidate { kind = "hit", key = AIRunGate.HitAgainPrefix + e.entity.Index, entity = e.entity, tile = AIBody.TileOf(e.pos), obsAt = o.time };
                c.desc = $"한 번 더 치기 — 지금 휘두르기(실행 #{cur.Run})가 끝나면 바로 이어 {wname} 휘두르기 1회(새 실행, 끝나면 바로 다시 판단). 지금 휘두르기 남은 약 {sl:F2}초, 다음 휘두르기 {swing:F2}초. 다음 타격 예상 피해: {BruteDmgText()}(지금 기준). 그동안 제자리. {BruteFacts(me, sl + swing, "제자리", out string hp2, 0f)}";
                c.pred = hp2;
                int at = lBrute.IndexOf(cont); lBrute.Insert(at >= 0 ? at + 1 : 0, c);
            }
            BruteObs(me, bp, fwd, left);
        }

        // Expected damage of a swing that lands `t` seconds from now (vulnerability as it is now).
        string DmgAt(float t)
        {
            if (bv.phase == ChargePhase.Vulnerable && bv.vulnLeft > t) return BruteDmgText();
            return bv.phase == ChargePhase.Vulnerable ? "1(그때는 취약이 끝남: 한 번에 최대 1)" : "1(취약 아님: 한 번에 최대 1)";
        }

        // Composite actions (user decision 2026-11-05: "때리고 이동, 이동 후 때리기"): fixed stages, no wait between them, no
        // condition inside. The facts cover the whole order in the same format as a single action: when each stage ends,
        // whether the swing reaches (distance, vulnerability, expected damage), and the move's predicted charge outcome
        // (the trajectory, with the move starting after the swing). Only meaningful ones: hit then the sideways / back
        // moves; walk into reach then hit; a 1-tile move whose end is in reach then hit.
        void Combos(SeenEnemy e, V2 me, V2 bp, Dictionary<string, (V2 dest, string name, int n)> stepOk, Action<AICandidate> put)
        {
            string wname = weapon == ObjectID.None ? "맨손" : weapon.ToString();
            float swing = AIMotion.CooldownOf(weapon) > 0f ? AIMotion.CooldownOf(weapon) : 0.4f, sl = AIMotion.SwingLeft;
            const float land = 0.07f;
            string tail = " 단계 사이에 판단을 기다리지 않고 바로 다음 단계로 감. 순서는 고정(돌진이 와도 스스로 바꾸지 않음), 중간에 다른 선택으로 언제든 바꿀 수 있음. 끝나면 바로 다시 판단.";
            if (e.dist <= HitOnceSkill.Reach)
            {
                foreach (var k in new[] { "step:left:2", "step:right:2", "step:left:3", "step:right:3", "step:away:2" })
                {
                    if (!stepOk.TryGetValue(k, out var sd)) continue;
                    float tSwing = bDelay + sl, tMove = tSwing + AIActions.ComboHitEnd, tEnd = tMove + sd.n / AIChargeMath.Walk;
                    var c = new AICandidate { kind = "combo", combo = "hit-move", key = "combo:hit-" + k.Substring(5), entity = e.entity, dest = new float2(sd.dest.x, sd.dest.y), tile = AIBody.TileOf(e.pos), targetLabel = $"치고 {sd.name} {sd.n}칸", obsAt = o.time };
                    c.desc = $"복합(치고 이동): 1) {wname} 휘두르기 1회 — 휘두르기 시작 약 {tSwing:F2}초, 맞는 때 약 {tSwing + land:F2}초, 적과 {e.dist:F1}칸(휘두르는 거리 안, 적이 제자리일 때), 예상 피해 {DmgAt(tSwing + land)}. 2) 휘두르기가 시작되고 {AIActions.ComboHitEnd:F2}초 뒤 바로 적 기준 {sd.name} {sd.n}칸 ({sd.dest.x:F1},{sd.dest.y:F1})로 감(도착 약 {tEnd:F2}초).{tail} {BruteFacts(sd.dest, tEnd, "2단계 도착지", out string p, tMove)}";
                    c.pred = p; put(c);
                }
            }
            else
            {
                V2 fwd = (bp - me).Norm, dest = bp - fwd * 1.1f;
                if (ClearWay(me, dest))
                {
                    float tArr = bDelay + (dest - me).Len / AIChargeMath.Walk, tEnd = tArr + swing;
                    var c = new AICandidate { kind = "combo", combo = "approach-hit", key = "combo:approach-hit", entity = e.entity, dest = new float2(dest.x, dest.y), tile = AIBody.TileOf(e.pos), targetLabel = "접근 후 치기", obsAt = o.time };
                    c.desc = $"복합(접근 후 치기): 1) 버섯 야수 쪽으로 약 {(dest - me).Len:F1}칸 걸어 휘두르는 거리 안으로(도착 약 {tArr:F2}초). 2) 도착하면 바로 {wname} 휘두르기 1회 — 맞는 때 약 {tArr + land:F2}초, 예상 피해 {DmgAt(tArr + land)}(그때 적이 휘두르는 거리 밖이면 2단계는 못 하고 끝남).{tail} {BruteFacts(dest, tEnd, "1단계 도착지", out string p)}";
                    c.pred = p; put(c);
                }
            }
            foreach (var kv in stepOk)
            {
                if (kv.Value.n != 1 || (kv.Value.dest - bp).Len > HitOnceSkill.Reach - 0.1f) continue;   // only a 1-tile move that ends in reach
                float tArr = bDelay + 1f / AIChargeMath.Walk, tEnd = tArr + swing;
                var sd = kv.Value;
                var c = new AICandidate { kind = "combo", combo = "move-hit", key = "combo:" + kv.Key.Substring(5) + "-hit", entity = e.entity, dest = new float2(sd.dest.x, sd.dest.y), tile = AIBody.TileOf(e.pos), targetLabel = $"{sd.name} 1칸 뒤 치기", obsAt = o.time };
                c.desc = $"복합(이동 후 치기): 1) 적 기준 {sd.name} 1칸 ({sd.dest.x:F1},{sd.dest.y:F1})로 감(도착 약 {tArr:F2}초, 그때 적과 {(sd.dest - bp).Len:F1}칸, 적이 제자리일 때). 2) 도착하면 바로 {wname} 휘두르기 1회 — 맞는 때 약 {tArr + land:F2}초, 예상 피해 {DmgAt(tArr + land)}(그때 적이 휘두르는 거리 밖이면 2단계는 못 하고 끝남).{tail} {BruteFacts(sd.dest, tEnd, "1단계 도착지", out string p)}";
                c.pred = p; put(c);
            }
        }

        void BruteObs(V2 me, V2 bp, V2 fwd, V2 left)
        {
            var e = brute; var v = bv;
            var sb = new StringBuilder();
            string phase;
            switch (v.phase)
            {
                case ChargePhase.Ready: phase = "평소(돌아다님, 돌진 아님)"; break;
                case ChargePhase.Anticipation: phase = $"돌진 준비(전조) {v.phaseElapsed:F2}초째 — 조준 고정까지 {AIChargeMath.LockIn(v):F2}초, 출발까지 {AIChargeMath.GoIn(v):F2}초"; break;
                case ChargePhase.Charging: phase = $"돌진 중 {v.phaseElapsed:F2}초째(약 {AIChargeMath.Speed:F0}칸/초 직선, 방향 고정)"; break;
                case ChargePhase.Vulnerable: phase = "부딪힌 뒤 취약 중"; break;
                case ChargePhase.Recover: phase = $"헛돌진 뒤 회복 중(취약 아님), 남은 약 {v.recoverLeft:F1}초"; break;
                default: phase = "그 밖(돌진 단계 모름)"; break;
            }
            bool active = v.phase == ChargePhase.Anticipation || v.phase == ChargePhase.Charging;
            string aim = !active ? "없음(돌진 중 아님)" : v.aimAtMe ? "나" : v.targetKnown ? "다른 대상" : "모름";
            float gap = AIChargeMath.LineGap(v, me, out bool ahead);
            string line = !active ? "돌진선: 해당 없음" : gap <= AIChargeMath.HitReach && ahead ? $"나는 돌진선 위(선 중심에서 {gap:F1}칸, 맞는 폭 선 양옆 약 {AIChargeMath.HitReach:F2}칸)" : $"나는 돌진선 밖(선 중심에서 {gap:F1}칸{(ahead ? "" : ", 야수 뒤쪽")})";
            var stay = active ? AIChargeMath.Predict(v, me, me, 0f, chargeBlockedV) : default;
            string arr = !active ? "해당 없음" : stay.hitsMe ? $"지금 자리에 그대로 있으면 약 {stay.tHit:F2}초 뒤 나에게 닿음"
                // review F2: on the line but predicted to stop first — say what it stops at and what if it does not
                : stay.shortOfMe && stay.stops ? $"지금 자리에 그대로 있으면 돌진선 위지만 돌진이 약 {AIChargeMath.F1(stay.runTiles)}칸 가서 {AIChargeMath.StopText(StopAt(stay.stopAt))}에 먼저 부딪혀 멈춘다고 봄{(stay.elseTHit >= 0f ? $"(멈추지 않으면 약 {stay.elseTHit:F2}초 뒤 나에게 닿음)" : "")}"
                : "지금 자리에 그대로 있으면 닿지 않음(지금 방향 기준)";
            string vul = v.phase == ChargePhase.Vulnerable ? $"취약 중, 남은 약 {v.vulnLeft:F1}초(피해 제한 없음)" : "아님(한 번에 최대 1 피해)";
            string next = v.phase == ChargePhase.Ready ? (v.cooldownLeft > 0f ? $"약 {v.cooldownLeft:F1}초 뒤부터 가능(대상이 보이면 곧 시작)" : v.cooldownLeft == 0f ? "지금 가능(대상이 보이면 곧 시작)" : "모름")
                : active ? "지금 진행 중" : v.phase == ChargePhase.Vulnerable ? $"약 {v.vulnLeft + AIChargeMath.CooldownAfter:F1}초 뒤부터(취약 끝나고 약 {AIChargeMath.CooldownAfter:F2}초)"
                : v.phase == ChargePhase.Recover ? $"약 {v.recoverLeft + AIChargeMath.CooldownAfter:F1}초 뒤부터" : "모름";
            if (KillIntent) sb.Append("이번 교전 목표: 이 버섯 야수 처치(호스트 지시).\n");   // test switch: /ai arena spawn … kill
            sb.Append($"적 관측(서버 상태, 이 요청을 만들 때): 버섯 야수 MushroomBrute {DirOf(bp - me)}쪽 {e.dist:F1}칸 ({e.pos.x:F1},{e.pos.z:F1}), 체력 {e.health}/{e.maxHealth}. 돌진 단계: {phase}. 겨누는 대상: {aim}. 돌진 방향: {(v.dir.Len > 0.5f ? DirOf(v.dir) + "쪽" : "모름")}. {line}. 돌진 도착 예상: {arr}. 취약: {vul}. 다음 돌진: {next}.\n");
            float swing = AIMotion.CooldownOf(weapon) > 0f ? AIMotion.CooldownOf(weapon) : 0.4f;
            int toDown = (int)math.ceil(o.health / AIChargeMath.Damage);
            sb.Append($"나: 체력 {o.health}/{o.maxHealth}, 무기 {(weapon == ObjectID.None ? "맨손" : weapon.ToString())}(휘두르는 거리 {HitOnceSkill.Reach:F1}칸, 휘두르기 {swing:F2}초, {(AIMotion.SwingLeft > 0.01f ? $"앞 휘두르기 {AIMotion.SwingLeft:F2}초 남음" : "지금 휘두를 수 있음")}), 걷기 약 {AIChargeMath.Walk:F1}칸/초, 지금 동작: {(cur == null ? "서 있음" : AIMotion.AtBoundary ? cur.Name + "(끊기 좋은 때)" : AIMotion.Mid)}. 돌진에 한 번 맞으면 피해 약 {AIChargeMath.Damage:F0}(게임 값) → 지금 체력이면 {toDown}번 맞으면 쓰러짐.\n");
            string Open(V2 d) { float f = AIChargeMath.OpenBehind(me, d, 8f, blockedV); return f > 8f ? "8칸 넘게" : $"{math.max(0f, f - 0.5f):F1}칸"; }
            float back = AIChargeMath.OpenBehind(me, fwd * -1f, 8f, chargeBlockedV);
            sb.Append($"주변(적 기준 방향별, 내 자리에서 막히기 전까지): 왼쪽({DirOf(left)}) {Open(left)}, 오른쪽({DirOf(left * -1f)}) {Open(left * -1f)}, 뒤({DirOf(fwd * -1f)}) {Open(fwd * -1f)}, 왼쪽 뒤 {Open((left - fwd).Norm)}, 오른쪽 뒤 {Open((left * -1f - fwd).Norm)}. 내 뒤(적 반대쪽) 벽: {(back > 8f ? "8칸 넘게 열림" : $"약 {back:F1}칸 다음 벽·물체")}.\n");
            if (cur is StepSkill rs)
            {
                V2 dst = new V2(rs.Dest.x, rs.Dest.y), from = new V2(rs.From.x, rs.From.y);
                sb.Append($"진행 중 이동: {rs.Key}(실행 #{rs.Run}) 지금까지 {(me - from).Len:F1}칸 옴, 남은 {(dst - me).Len:F1}칸(약 {(dst - me).Len / AIChargeMath.Walk:F2}초). 계속하면: {(ExitText(me, dst, 0f) == "" ? "돌진 중 아님." : ExitText(me, dst, 0f))}\n");
            }
            sb.Append($"시간 값은 지금부터 잰다: 이 요청의 답이 오고 몸이 움직이기 시작하기까지 약 {bDelay:F2}초(최근 판단 지연 중앙값 {bDelay - AIChargeMath.StartDelay:F2}초 + 출발 약 {AIChargeMath.StartDelay:F2}초)를 넣었다.\n");
            sb.Append("알려진 사실(버섯 야수, 게임에서 잰 값): 취약 밖에서는 한 번에 1 피해만 받는다. 돌진이 무엇에든(벽·물체·플레이어) 부딪히면 3.6초 동안 취약(피해 제한 없음)하고, 부딪힌 둘레 벽은 부서진다. 마지막으로 피해를 받고 약 12초 동안 더 받지 않으면 최대 체력의 절반을 회복한다(그 뒤 5초마다).\n");
            BC._bruteObs = sb.ToString();
        }
    }
}
