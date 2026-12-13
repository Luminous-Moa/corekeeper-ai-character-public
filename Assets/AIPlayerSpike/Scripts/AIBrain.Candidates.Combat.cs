// Retreat choices for the shared non-combat R1 interrupt.
using System.Collections.Generic;
using Unity.Mathematics;

public static partial class AIBrain
{
    private sealed partial class CandBuild
    {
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

        // 모드성능 S2 (설계 3-② 1): the retreat option's route searches (RetreatOptions: OpenPlanC to the retreat point), measured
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
            if (!KeepAwaySkill.PickTile(server, player, KeepAwaySkill.FarDist, out int2 to, out float gain, out _)) return;
            lCombat.Add(new AICandidate { kind = "away", key = KeepAwaySkill.FarKey, tile = to,
                desc = $"멀리 벗어나기(물러날 곳으로 가는 열린 길이 없을 때) — 보이는 적 모두에게서 {KeepAwaySkill.FarDist:F0}칸 넘게 떨어질 때까지 열린 칸 ({to.x},{to.y}) 쪽으로 감(가장 가까운 적 {near.id} {near.dist:F1}칸; 약 {gain:F1}칸 더 멀어짐). 그동안 공격 안 함. {KeepAwaySkill.FarSeconds:F0}초가 지나거나 더 멀어질 칸이 없으면 끝." });
        }

        public void RetreatOptions()
        {
            using (AIFrameProf.S("cand.combat.threat")) AIEdge.ObserveAnyThreat(server, player, o.enemies, Settings().combatRange);
            inCombat = AICombatChoices.On;
            // one keep-away option for the whole fight (away from every enemy in view), whichever enemy is nearest
            if (o.enemies.Count > 0 && o.enemies[0].dist < 4.5f)
            {
                var e = o.enemies[0];
                string k = KeepAwaySkill.NearKey;
                int close = o.enemies.FindAll(x => x.dist < 5f).Count;
                if (k != curKey && KeepAwaySkill.PickTile(server, player, 5f, out int2 to, out float gain, out var away))
                {
                    int2 awayHead = away != null && away.Count > 1 ? new int2(away[math.min(AIHeading.HeadAt + 1, away.Count - 1)].x, away[math.min(AIHeading.HeadAt + 1, away.Count - 1)].y) : to;
                    lCombat.Add(new AICandidate { kind = "away", key = k, tile = to,
                        desc = $"거리 벌리기(짧게, 싸움터에 남음) — 3초 동안 보이는 적 모두에게서 5칸 이상 떨어져 있기: 먼저 열린 칸 ({to.x},{to.y})로 감(지금 가장 가까운 적 {e.id} {e.dist:F1}칸{(close > 1 ? $", 5칸 안 적 {close}마리" : "")}; 가장 가까운 적이 약 {gain:F1}칸 더 멀어짐), 적이 다시 다가오면 다른 열린 칸으로. 그동안 공격 안 함. 3초가 지나거나 {Settings().combatRange:F0}칸 안에 적이 없어지거나 더 멀어질 칸이 없으면 끝(언제든 다른 행동으로 바꿀 수 있음). {AIVitals.AwayNote(e.id)} {TakenNote(e.id, AIVitals.Defense(server, player), o.maxHealth)}{Toward(o, awayHead)}" });
                }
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
                    if (openWay || doorWay)
                        lCombat.Add(new AICandidate { kind = "retreat", key = k, tile = spawn, targetLabel = rlabel, retreatInside = baseIn, retreatRoute = (me, openWay ? rp.path : null), progress = AIBaseGuard.CountsAsGoalProgress("retreat"),
                            desc = $"물러나기(싸움을 떠남) — {where}까지 {(openWay ? $"{(rp.partial ? "열린 아는 첫 구간" : "열린 아는 길")} {rp.path.Count}칸, 예상 약 {rp.EstimatedSeconds:F0}초{(rp.partial ? "(어림한 나머지 포함)" : "")}" : $"{AIBaseGuard.ReachText(rhow, false)}, 예상 약 {math.max(1, rhow.steps) / AIBody.WalkSpeed:F0}초")}. 가는 동안 공격·목표 일 안 함. {(baseIn ? "기지 안쪽에 들어간 뒤 " : "")}10칸 안에 보이는 적이 2초 없으면(4칸 이상 움직인 뒤) 또는 도착하면 멈춤.{Toward(o, openWay && rp.path.Count > 0 ? rp.path[math.min(AIHeading.HeadAt, rp.path.Count - 1)] : spawn)}{(openWay ? rp.FarNote(false) : "")}{(homeWay && !ReferenceEquals(rp, walk) ? $" 목표 쪽 아는 땅 끝 ({walk.gate.x},{walk.gate.y})은 막다른 곳({walk.frontWords})이라 위 길은 집 거리 지도의 열린 길(물러나기가 실제로 걷는 길)." : "")}" });   // 모드성능 S4: a far retreat point — the first leg here (the walk itself reads the home map)
                    else blocks.Add($"{(baseIn ? "기지 안으로 물러나기" : "코어로 물러나기")} ({spawn.x},{spawn.y}): {(walk != null && walk.ShutLeg ? $"열린 길 없음(아는 땅 끝 ({walk.gate.x},{walk.gate.y})에서 막힘: {walk.frontWords})" : hasOpenPlan ? "지금 걸음을 시작할 아는 구간 없음" : rp == null ? rwhy : $"열린 길 없음({rp.BlockCount()})")}{(baseIn ? $"; {AIBaseGuard.ReachText(rhow, false)}" : "")}");
                    // crossfill2 (사용자 결정 2026-11-25 "물러나기 할때도 필요하면 메우면서 가는게 빠르면 그렇게"): the retreat that fills
                    // water / pits (no wall mined, nothing broken: digFillOnly) when that way's time (the fills counted: EstimatedSeconds) is shorter than
                    // the open way round, or there is none; the blocks checked as any fill plan (PlanJob: too few → the plan without fills, no fill tile)
                    if (!doorWay && !(cur is TunnelSkill rft && !rft.IsFastWalk && rft.FillRetreat && rft.Key == $"dig:{spawn.x},{spawn.y}"))   // crossfill2 F3: running, it is the "continue" (CombatChoices), no second copy
                    {
                        // crossfill2 검수5 M3: the same rule — a pocket's leg goes back to its old edge leg when that mines and breaks nothing
                        // (the fill walk takes the same: TunnelSkill.NextStep); none: the pocket's leg stays (it fills on to the known ground's end and
                        // looks again there — the facts said, FarNote). Far leg off: the plan as before
                        var fp = (openWay ? PlanC(server, player, spawn, out _) : rp)?.RetreatLeg;
                        if (TunnelPlan.FillRetreat(fp, openWay ? rp : null))   // (crossfill2 F2: the same rule, run by merge-search crossfill C10)
                        {
                            lCombat.Add(new AICandidate { kind = "dig", key = $"dig:{spawn.x},{spawn.y}", tile = spawn, targetLabel = rlabel, digFillOnly = true, progress = AIBaseGuard.CountsAsGoalProgress("retreat"),
                                desc = $"{AICombatMode.FillRetreatName} — {where}까지 길 {fp.path.Count}칸, 예상 약 {fp.EstimatedSeconds:F0}초(메우는 시간 포함){(openWay ? $" — 걸어서 돌아가는 열린 길 {rp.path.Count}칸·약 {rp.EstimatedSeconds:F0}초보다 빠름" : " — 걸어서 가는 열린 길 없음")}. 물러날 곳에 닿을 때까지 걷고 메움(다른 행동을 고르면 멈춤). 메울 칸마다 그 앞에서 멈춰 서서 놓음(한 칸 약 0.5초).{(fp.ShutLeg || fp.shutEdge ? fp.FarNote(false) : "")}" });
                        }
                    }
                }
            }
            CombatAwayFar();
        }
    }
}
